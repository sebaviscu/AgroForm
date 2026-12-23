using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class VentaGranoServiceTests : ServiceTestBase
    {
        private sealed class UnitOfWorkFalso : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            public bool DevolverCero { get; set; }

            public UnitOfWorkFalso(IUnitOfWork inner) => _inner = inner;
            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
            public async Task<int> SaveAsync() => DevolverCero ? 0 : await _inner.SaveAsync();
        }

        private VentaGranoService CrearServicio(IUserContext? userContext = null, IUnitOfWork? unitOfWork = null)
        {
            return new VentaGranoService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<VentaGrano>>.Instance,
                userContext ?? GetService<IUserContext>());
        }

        private static IUserContext CrearUserContext(int? idLicencia = 1, int? idCampania = 1, Monedas moneda = Monedas.Peso)
        {
            var mock = new Mock<IUserContext>();
            var user = new UserAuth
            {
                IdLicencia = idLicencia,
                IdCampaña = idCampania,
                IdUsuario = 1,
                UserName = "testuser",
                Moneda = moneda
            };
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.User).Returns(user);
            return mock.Object;
        }

        private async Task SeedBaseAsync()
        {
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1m });
            await AddTestDataAsync(new Moneda { Id = 2, Codigo = "USD", Nombre = "Oficial", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Campania
            {
                Id = 1, IdLicencia = 1, Nombre = "2026/27", EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, IdLicencia = 2, Nombre = "Otra licencia", EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3, IdLicencia = 1, Nombre = "Cancelada", EstadosCampania = EstadosCamapaña.Cancelada,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = null });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maíz", IdLicencia = null });
            await AddTestDataAsync(new Cultivo { Id = 3, Nombre = "Trigo", IdLicencia = 2 });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo 1" });
            await AddTestDataAsync(new Lote
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "Lote 1", SuperficieHectareas = 50
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdCampo = 1, Nombre = "Lote otra campaña", SuperficieHectareas = 20
            });
            await AddTestDataAsync(new Lote
            {
                Id = 3, IdLicencia = 2, IdCampania = 2, IdCampo = 1, Nombre = "Lote ajeno", SuperficieHectareas = 20
            });
        }

        private static VentaGrano VentaValida(int idCultivo = 1, int? idLote = null)
        {
            return new VentaGrano
            {
                Fecha = new DateOnly(2026, 12, 22),
                IdCultivo = idCultivo,
                IdLote = idLote,
                Cantidad = 10m,
                Unidad = UnidadVentaGrano.Tonelada,
                PrecioTonelada = 300000m,
                IdMoneda = (int)Monedas.Peso,
                Comprador = "  Acopio Sur  ",
                Observacion = "  Venta parcial  "
            };
        }

        [Fact]
        public async Task Create_EnPesosCalculaImportesYUsaCampaniaActiva()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            var entity = VentaValida(idLote: 1);
            entity.IdCampania = 2; // se ignora: sale de IUserContext
            entity.IdLicencia = 2;
            entity.Anulada = true;
            entity.MotivoAnulacion = "no debe persistir";

            var result = await service.CreateAsync(entity);

            Assert.True(result.Success, result.ErrorMessage);
            var venta = result.Data!;
            Assert.True(venta.Id > 0);
            Assert.Equal(1, venta.IdLicencia);
            Assert.Equal(1, venta.IdCampania);
            Assert.Equal(10m, venta.CantidadToneladas);
            Assert.Equal(1000m, venta.TipoCambio);
            Assert.Equal(300000m, venta.PrecioToneladaARS);
            Assert.Equal(300m, venta.PrecioToneladaUSD);
            Assert.Equal(3_000_000m, venta.TotalARS);
            Assert.Equal(3000m, venta.TotalUSD);
            Assert.Equal("Acopio Sur", venta.Comprador);
            Assert.Equal("Venta parcial", venta.Observacion);
            Assert.False(venta.Anulada);
            Assert.Null(venta.FechaAnulacion);
            Assert.Null(venta.MotivoAnulacion);

            var guardada = await DbContext.Set<VentaGrano>().AsNoTracking().SingleAsync(v => v.Id == venta.Id);
            Assert.Equal(1, guardada.IdCampania);
            Assert.Equal(1, guardada.IdLicencia);
            Assert.False(guardada.Anulada);
        }

        [Fact]
        public async Task Create_EnDolaresConKilogramosConvierteAToneladasYMonedaPorDefecto()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            var entity = VentaValida();
            entity.Unidad = UnidadVentaGrano.Kilogramo;
            entity.Cantidad = 5000m;
            entity.PrecioTonelada = 350m;
            entity.IdMoneda = (int)Monedas.DolarOficial;
            entity.Comprador = "   ";
            entity.Observacion = null;

            var result = await service.CreateAsync(entity);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(5m, result.Data!.CantidadToneladas);
            Assert.Equal(350000m, result.Data.PrecioToneladaARS);
            Assert.Equal(350m, result.Data.PrecioToneladaUSD);
            Assert.Equal(1_750_000m, result.Data.TotalARS);
            Assert.Equal(1750m, result.Data.TotalUSD);
            Assert.Equal((int)Monedas.DolarOficial, result.Data.IdMoneda);
            Assert.Null(result.Data.Comprador);
            Assert.Null(result.Data.Observacion);

            // Con moneda 0 usa la moneda del usuario (Dólar).
            var userDolar = CrearUserContext(moneda: Monedas.DolarOficial);
            var serviceDolar = CrearServicio(userDolar);
            var entity2 = VentaValida();
            entity2.IdMoneda = 0;
            entity2.PrecioTonelada = 100m;
            var r2 = await serviceDolar.CreateAsync(entity2);
            Assert.True(r2.Success, r2.ErrorMessage);
            Assert.Equal((int)Monedas.DolarOficial, r2.Data!.IdMoneda);
            Assert.Equal(100000m, r2.Data.PrecioToneladaARS);
            Assert.Equal(1_000_000m, r2.Data.TotalARS);
        }

        [Fact]
        public async Task Create_ValidaDatosYReferencias()
        {
            await SeedBaseAsync();
            var service = CrearServicio();

            Assert.Equal("VALIDATION_ERROR", (await service.CreateAsync(null!)).ErrorCode);

            var sinCampania = CrearServicio(CrearUserContext(idCampania: null));
            var rSinCampania = await sinCampania.CreateAsync(VentaValida());
            Assert.Equal("NO_CAMPAIGN", rSinCampania.ErrorCode);

            var sinFecha = VentaValida();
            sinFecha.Fecha = default;
            Assert.Equal("La fecha de la venta es obligatoria.", (await service.ValidateAsync(sinFecha)).ErrorMessage);

            var campaniaCero = VentaValida();
            campaniaCero.IdCampania = 0;
            Assert.Equal("VALIDATION_ERROR", (await service.ValidateAsync(campaniaCero)).ErrorCode);

            var campaniaAjena = VentaValida();
            campaniaAjena.IdCampania = 2;
            Assert.Contains("campaña", (await service.ValidateAsync(campaniaAjena)).ErrorMessage);

            var cancelada = VentaValida();
            cancelada.IdCampania = 3;
            Assert.Contains("cancelada", (await service.ValidateAsync(cancelada)).ErrorMessage);

            var cultivoAjeno = VentaValida(idCultivo: 3);
            cultivoAjeno.IdCampania = 1;
            Assert.Contains("cultivo", (await service.ValidateAsync(cultivoAjeno)).ErrorMessage);

            var loteCero = VentaValida(idLote: 0);
            loteCero.IdCampania = 1;
            Assert.Contains("lote", (await service.ValidateAsync(loteCero)).ErrorMessage);

            var loteInexistente = VentaValida(idLote: 999);
            loteInexistente.IdCampania = 1;
            Assert.Contains("lote", (await service.ValidateAsync(loteInexistente)).ErrorMessage);

            var loteOtraCampania = VentaValida(idLote: 2);
            loteOtraCampania.IdCampania = 1;
            Assert.Contains("campaña de la venta", (await service.ValidateAsync(loteOtraCampania)).ErrorMessage);

            var cantidadCero = VentaValida();
            cantidadCero.IdCampania = 1;
            cantidadCero.Cantidad = 0m;
            Assert.Contains("cantidad", (await service.ValidateAsync(cantidadCero)).ErrorMessage);

            var unidadInvalida = VentaValida();
            unidadInvalida.IdCampania = 1;
            unidadInvalida.Unidad = (UnidadVentaGrano)99;
            Assert.Contains("unidad", (await service.ValidateAsync(unidadInvalida)).ErrorMessage);

            var precioCero = VentaValida();
            precioCero.IdCampania = 1;
            precioCero.PrecioTonelada = 0m;
            Assert.Contains("precio", (await service.ValidateAsync(precioCero)).ErrorMessage);

            var monedaInvalida = VentaValida();
            monedaInvalida.IdCampania = 1;
            monedaInvalida.IdMoneda = 99;
            Assert.Contains("moneda", (await service.ValidateAsync(monedaInvalida)).ErrorMessage);

            var compradorLargo = VentaValida();
            compradorLargo.IdCampania = 1;
            compradorLargo.Comprador = new string('x', 201);
            Assert.Contains("comprador", (await service.ValidateAsync(compradorLargo)).ErrorMessage);

            var observacionLarga = VentaValida();
            observacionLarga.IdCampania = 1;
            observacionLarga.Observacion = new string('x', 501);
            Assert.Contains("observación", (await service.ValidateAsync(observacionLarga)).ErrorMessage);

            // Sin cotización del dólar no se puede convertir.
            var dolar = await DbContext.Set<Moneda>().FirstAsync(m => m.Id == 2);
            DbContext.Set<Moneda>().Remove(dolar);
            await DbContext.SaveChangesAsync();
            var sinCotizacion = VentaValida();
            sinCotizacion.IdCampania = 1;
            var rSinCotizacion = await service.ValidateAsync(sinCotizacion);
            Assert.Contains("cotización", rSinCotizacion.ErrorMessage);
        }

        [Fact]
        public async Task Create_DevuelveSaveFailedYErrorDeBase()
        {
            await SeedBaseAsync();
            var uow = new UnitOfWorkFalso(GetService<IUnitOfWork>());
            var service = CrearServicio(unitOfWork: uow);

            uow.DevolverCero = true;
            var saveFailed = await service.CreateAsync(VentaValida());
            Assert.False(saveFailed.Success);
            Assert.Equal("SAVE_FAILED", saveFailed.ErrorCode);

            uow.DevolverCero = false;
            DbContext.Dispose();
            var dbError = await service.CreateAsync(VentaValida());
            Assert.False(dbError.Success);
            Assert.Equal("DATABASE_ERROR", dbError.ErrorCode);
        }

        [Fact]
        public async Task ListarYGetById_FiltranPorCampaniaYLicencia()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            var v1 = await service.CreateAsync(VentaValida(idLote: 1));
            Assert.True(v1.Success);
            await AddTestDataAsync(new VentaGrano
            {
                Id = 50, IdLicencia = 2, IdCampania = 2, IdCultivo = 3, Fecha = new DateOnly(2026, 12, 20),
                Cantidad = 1, CantidadToneladas = 1, PrecioTonelada = 1, IdMoneda = 2
            });

            var listado = await service.ListarAsync();
            Assert.True(listado.Success);
            Assert.Single(listado.Data!);
            Assert.Equal(1, listado.Data![0].Cultivo!.Id);
            Assert.Equal("Soja", listado.Data[0].Cultivo!.Nombre);
            Assert.Equal("Lote 1", listado.Data[0].Lote!.Nombre);
            Assert.Equal("ARS", listado.Data[0].Moneda!.Codigo);

            var listadoExplicito = await service.ListarAsync(1);
            Assert.True(listadoExplicito.Success);
            Assert.Single(listadoExplicito.Data!);

            var delDataTable = await service.GetAllByCamapniaAsync();
            Assert.True(delDataTable.Success);
            Assert.Single(delDataTable.Data!);

            var porId = await service.GetByIdAsync(v1.Data!.Id);
            Assert.True(porId.Success);
            Assert.Equal("Soja", porId.Data!.Cultivo!.Nombre);

            var ajeno = await service.GetByIdAsync(50);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var campaniaCero = await service.ListarAsync(0);
            Assert.Equal("NOT_FOUND", campaniaCero.ErrorCode);
            var campaniaAjena = await service.ListarAsync(2);
            Assert.Equal("NOT_FOUND", campaniaAjena.ErrorCode);

            var sinCampania = CrearServicio(CrearUserContext(idCampania: null));
            var rSin = await sinCampania.ListarAsync();
            Assert.Equal("NO_CAMPAIGN", rSin.ErrorCode);
            var rSinGetAll = await sinCampania.GetAllByCamapniaAsync();
            Assert.Equal("NO_CAMPAIGN", rSinGetAll.ErrorCode);
            var rSinResumen = await sinCampania.ObtenerResumenAsync();
            Assert.Equal("NO_CAMPAIGN", rSinResumen.ErrorCode);

            var campaniaInexistente = CrearServicio(CrearUserContext(idCampania: 99));
            var rInexistente = await campaniaInexistente.ListarAsync();
            Assert.Equal("VALIDATION_ERROR", rInexistente.ErrorCode);
        }

        [Fact]
        public async Task ListarGetByIdYGetAll_CubrenErroresDeBase()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            DbContext.Dispose();

            Assert.Equal("DATABASE_ERROR", (await service.ListarAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.GetByIdAsync(1)).ErrorCode);
        }

        [Fact]
        public async Task Update_ActualizaCamposCalculaYRespetaMonedaYCampania()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            var creada = await service.CreateAsync(VentaValida(idLote: 1));
            Assert.True(creada.Success);

            var update = new VentaGrano
            {
                Id = creada.Data!.Id,
                IdCampania = 2, // no debe mover la venta de campaña
                Fecha = new DateOnly(2026, 12, 23),
                IdCultivo = 2,
                IdLote = null,
                Cantidad = 2000m,
                Unidad = UnidadVentaGrano.Kilogramo,
                PrecioTonelada = 400000m,
                IdMoneda = 0, // conserva la moneda original (ARS)
                Comprador = "  Nuevo  ",
                Observacion = "  Editada  "
            };

            var result = await service.UpdateAsync(update);

            Assert.True(result.Success, result.ErrorMessage);
            var venta = result.Data!;
            Assert.Equal(1, venta.IdCampania);
            Assert.Equal(new DateOnly(2026, 12, 23), venta.Fecha);
            Assert.Equal(2, venta.IdCultivo);
            Assert.Null(venta.IdLote);
            Assert.Equal(2m, venta.CantidadToneladas);
            Assert.Equal((int)Monedas.Peso, venta.IdMoneda);
            Assert.Equal(400000m, venta.PrecioToneladaARS);
            Assert.Equal(800_000m, venta.TotalARS);
            Assert.Equal(800m, venta.TotalUSD);
            Assert.Equal("Nuevo", venta.Comprador);
            Assert.Equal("Editada", venta.Observacion);

            var noExiste = await service.UpdateAsync(new VentaGrano { Id = 999 });
            Assert.Equal("NOT_FOUND", noExiste.ErrorCode);
            var nullDto = await service.UpdateAsync(null!);
            Assert.Equal("VALIDATION_ERROR", nullDto.ErrorCode);

            var invalida = new VentaGrano { Id = creada.Data.Id, Fecha = new DateOnly(2026, 12, 23), IdCultivo = 1, Cantidad = 0, PrecioTonelada = 1, Unidad = UnidadVentaGrano.Tonelada };
            var rInvalida = await service.UpdateAsync(invalida);
            Assert.Equal("VALIDATION_ERROR", rInvalida.ErrorCode);
        }

        [Fact]
        public async Task Update_AnuladaSaveFailedYErrorDeBase()
        {
            await SeedBaseAsync();
            var uow = new UnitOfWorkFalso(GetService<IUnitOfWork>());
            var service = CrearServicio(unitOfWork: uow);
            var creada = await service.CreateAsync(VentaValida());
            Assert.True(creada.Success);

            uow.DevolverCero = true;
            var update = VentaValida();
            update.Id = creada.Data!.Id;
            var saveFailed = await service.UpdateAsync(update);
            Assert.Equal("SAVE_FAILED", saveFailed.ErrorCode);
            uow.DevolverCero = false;

            Assert.True((await service.AnularAsync(creada.Data.Id, "Error de carga")).Success);
            var anulada = await service.UpdateAsync(update);
            Assert.Equal("VALIDATION_ERROR", anulada.ErrorCode);

            DbContext.Dispose();
            var dbError = await service.UpdateAsync(update);
            Assert.Equal("DATABASE_ERROR", dbError.ErrorCode);
        }

        [Fact]
        public async Task Anular_ValidaMotivoYEstado()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            var creada = await service.CreateAsync(VentaValida());
            var id = creada.Data!.Id;

            Assert.Equal("VALIDATION_ERROR", (await service.AnularAsync(id, " ")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.AnularAsync(id, new string('x', 301))).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.AnularAsync(999, "Motivo")).ErrorCode);

            var ok = await service.AnularAsync(id, "  Error de carga  ");
            Assert.True(ok.Success);
            var anulada = await DbContext.Set<VentaGrano>().AsNoTracking().SingleAsync(v => v.Id == id);
            Assert.True(anulada.Anulada);
            Assert.NotNull(anulada.FechaAnulacion);
            Assert.Equal("Error de carga", anulada.MotivoAnulacion);

            var repetida = await service.AnularAsync(id, "Otra vez");
            Assert.Equal("VALIDATION_ERROR", repetida.ErrorCode);
        }

        [Fact]
        public async Task Anular_ErrorDeBaseDevuelveDatabaseError()
        {
            await SeedBaseAsync();
            var service = CrearServicio();
            DbContext.Dispose();
            var r = await service.AnularAsync(1, "Motivo");
            Assert.Equal("DATABASE_ERROR", r.ErrorCode);
        }

        [Fact]
        public async Task Resumen_AgrupaPorCultivoYLoteExcluyendoAnuladas()
        {
            await SeedBaseAsync();
            var service = CrearServicio();

            var v1 = VentaValida(idCultivo: 1, idLote: 1);
            v1.Cantidad = 10m;
            v1.PrecioTonelada = 300000m;
            Assert.True((await service.CreateAsync(v1)).Success);

            var v2 = VentaValida(idCultivo: 2, idLote: null);
            v2.Cantidad = 5m;
            v2.PrecioTonelada = 200m;
            v2.IdMoneda = (int)Monedas.DolarOficial;
            Assert.True((await service.CreateAsync(v2)).Success);

            var v3 = VentaValida(idCultivo: 1, idLote: 1);
            v3.Cantidad = 2m;
            v3.PrecioTonelada = 310000m;
            Assert.True((await service.CreateAsync(v3)).Success);

            var v4 = VentaValida(idCultivo: 1, idLote: 1);
            v4.Cantidad = 10m;
            var creadaV4 = await service.CreateAsync(v4);
            Assert.True((await service.AnularAsync(creadaV4.Data!.Id, "Error")).Success);

            var resumen = await service.ObtenerResumenAsync();

            Assert.True(resumen.Success, resumen.ErrorMessage);
            var data = resumen.Data!;
            Assert.Equal(1, data.IdCampania);
            Assert.Equal("2026/27", data.NombreCampania);
            Assert.Equal(3, data.CantidadVentas);
            Assert.Equal(17m, data.ToneladasVendidas);
            Assert.Equal(4_620_000m, data.IngresoTotalARS);
            Assert.Equal(4620m, data.IngresoTotalUSD);

            Assert.Equal(2, data.PorCultivo.Count);
            var soja = data.PorCultivo[0];
            Assert.Equal("Soja", soja.Cultivo);
            Assert.Equal(12m, soja.Toneladas);
            Assert.Equal(3_620_000m, soja.TotalARS);
            Assert.Equal(3620m, soja.TotalUSD);
            Assert.Equal(301666.67m, soja.PrecioPromedioARS);
            Assert.Equal(301.67m, soja.PrecioPromedioUSD);
            Assert.Equal(2, soja.CantidadVentas);
            var maiz = data.PorCultivo[1];
            Assert.Equal("Maíz", maiz.Cultivo);
            Assert.Equal(5m, maiz.Toneladas);
            Assert.Equal(1_000_000m, maiz.TotalARS);
            Assert.Equal(1000m, maiz.TotalUSD);
            Assert.Equal(200000m, maiz.PrecioPromedioARS);
            Assert.Equal(200m, maiz.PrecioPromedioUSD);

            Assert.Equal(2, data.PorLote.Count);
            Assert.Equal("Lote 1", data.PorLote[0].Lote);
            Assert.Equal(12m, data.PorLote[0].Toneladas);
            Assert.Equal("Sin lote", data.PorLote[1].Lote);
            Assert.Equal(5m, data.PorLote[1].Toneladas);

            var explicito = await service.ObtenerResumenAsync(1);
            Assert.True(explicito.Success);
            Assert.Equal(3, explicito.Data!.CantidadVentas);
        }

        [Fact]
        public async Task Create_InvalidaDevuelveValidacionYValidateNull()
        {
            await SeedBaseAsync();
            var service = CrearServicio();

            var invalida = VentaValida();
            invalida.Cantidad = 0m;
            var r = await service.CreateAsync(invalida);
            Assert.False(r.Success);
            Assert.Equal("VALIDATION_ERROR", r.ErrorCode);

            var nula = await service.ValidateAsync(null!);
            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);
        }

        [Fact]
        public async Task Resumen_SinVentasOConToneladasCeroYErrores()
        {
            await SeedBaseAsync();
            var service = CrearServicio();

            var vacio = await service.ObtenerResumenAsync();
            Assert.True(vacio.Success);
            Assert.Equal(0, vacio.Data!.CantidadVentas);
            Assert.Equal(0m, vacio.Data.ToneladasVendidas);
            Assert.Empty(vacio.Data.PorCultivo);
            Assert.Empty(vacio.Data.PorLote);

            await AddTestDataAsync(new VentaGrano
            {
                Id = 77, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, Fecha = new DateOnly(2026, 12, 20),
                Cantidad = 0, CantidadToneladas = 0, PrecioTonelada = 0, TotalARS = 0, TotalUSD = 0, IdMoneda = 1
            });
            var conCero = await service.ObtenerResumenAsync();
            Assert.True(conCero.Success);
            Assert.Equal(1, conCero.Data!.CantidadVentas);
            Assert.Equal(0m, conCero.Data.PorCultivo[0].PrecioPromedioARS);
            Assert.Equal(0m, conCero.Data.PorCultivo[0].PrecioPromedioUSD);

            Assert.Equal("NOT_FOUND", (await service.ObtenerResumenAsync(0)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ObtenerResumenAsync(2)).ErrorCode);

            DbContext.Dispose();
            var error = await service.ObtenerResumenAsync();
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
        }
    }
}
