using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2CapturaTests : Fase2TestBase
    {
        // ============================================================
        // Confirmación
        // ============================================================

        [Fact]
        public async Task ConfirmarPulverizacion_CreaLaborConsumeStockYEsIdempotente()
        {
            await SembrarNucleoAsync();
            var draft = BorradorPulverizacion();
            await AgregarCapturaAsync(1, 1, 1, "wamid-1", borrador: draft);
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            var result = await service.ConfirmarAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var idLabor = result.Data;
            Assert.True(idLabor > 0);

            DbContext.ChangeTracker.Clear();
            var pulverizacion = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Equal(idLabor, pulverizacion.Id);
            Assert.Equal(1, pulverizacion.IdLicencia);
            Assert.Equal(1, pulverizacion.IdCampania);
            Assert.Equal(1, pulverizacion.IdLote);
            Assert.Equal(1, pulverizacion.IdCicloCultivo);
            Assert.Equal(1, pulverizacion.IdProductoAgroquimico);
            Assert.Equal(2m, pulverizacion.Dosis);
            Assert.Equal(3, pulverizacion.IdUnidadDosis);
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, pulverizacion.IdTipoActividad);
            Assert.Equal(1, pulverizacion.IdProductoStock);
            Assert.Equal(20m, pulverizacion.CantidadProductoStock);
            Assert.Equal(1, pulverizacion.IdDepositoStock);
            Assert.Equal("Pulvericé el lote 3 con glifosato 2 l/ha", pulverizacion.Observacion);
            Assert.Equal((int)Monedas.Peso, pulverizacion.IdMoneda);
            Assert.NotNull(pulverizacion.RegistrationDate);

            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.Confirmada, captura.Estado);
            Assert.Equal(idLabor, captura.IdOperacionResultado);
            Assert.Null(captura.Error);

            var movimiento = await DbContext.MovimientosStock.AsNoTracking().SingleAsync();
            Assert.Equal(-20m, movimiento.Cantidad);
            Assert.Equal(idLabor, movimiento.IdLabor);
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, movimiento.IdTipoActividad);
            var stock = await DbContext.StocksProductoDeposito.AsNoTracking().SingleAsync();
            Assert.Equal(-20m, stock.Cantidad);

            var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
            Assert.Equal(2, consumos.Count);
            Assert.Contains(consumos, c => c.Servicio == "WhatsApp" && c.Cantidad == 1);
            Assert.Contains(consumos, c => c.Servicio == "IA" && c.Cantidad == 1);
            Assert.All(consumos, c => Assert.Equal(1, c.IdLicencia));

            Assert.Single(await DbContext.OperacionesIdempotentes.AsNoTracking().ToListAsync());

            // Segundo intento: idempotente, no duplica nada.
            DbContext.ChangeTracker.Clear();
            var segundo = await CrearCapturaService().ConfirmarAsync(1);
            Assert.True(segundo.Success, segundo.ErrorMessage);
            Assert.Equal(idLabor, segundo.Data);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(1, await DbContext.MovimientosStock.CountAsync());
            Assert.Equal(2, await DbContext.ConsumosServicio.CountAsync());
            Assert.Equal(1, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task ConfirmarPulverizacion_ConConsumoYaRegistrado_NoSumaConsumos()
        {
            await SembrarNucleoAsync();
            var draft = BorradorPulverizacion(consumoRegistrado: true);
            await AgregarCapturaAsync(1, 1, 1, "wamid-cons", borrador: draft);
            DbContext.ChangeTracker.Clear();

            var result = await CrearCapturaService().ConfirmarAsync(1);
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0, await DbContext.ConsumosServicio.CountAsync());
        }

        [Fact]
        public async Task ConfirmarGasto_CreaGastoEnPesosYEnDolaresConConsumos()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "wamid-g1", borrador: new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Combustible",
                Costo = 50000m,
                EsDolar = false,
                Observacion = "Gasté 50000 en combustible",
                Fecha = new DateTime(2026, 12, 20)
            });
            await AgregarCapturaAsync(2, 1, 1, "wamid-g2", borrador: new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Otros",
                Costo = 100m,
                EsDolar = true,
                Observacion = "Gasto en dólares",
                Fecha = new DateTime(2026, 12, 21)
            });
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            var r1 = await service.ConfirmarAsync(1);
            Assert.True(r1.Success, r1.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var g1 = await DbContext.Gastos.AsNoTracking().SingleAsync(g => g.Id == r1.Data);
            Assert.Equal(TipoGastoEnum.Combustible, g1.TipoGasto);
            Assert.Equal(50000m, g1.Costo);
            Assert.Equal(50000m, g1.CostoARS);
            Assert.Equal(50m, g1.CostoUSD);
            Assert.Equal((int)Monedas.Peso, g1.IdMoneda);
            Assert.Equal(1, g1.IdCampania);
            Assert.Equal(1, g1.IdLicencia);
            Assert.Equal(new DateOnly(2026, 12, 20), g1.Fecha);
            Assert.Equal("Gasté 50000 en combustible", g1.Observacion);
            var captura1 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.Confirmada, captura1.Estado);
            Assert.Equal(r1.Data, captura1.IdOperacionResultado);

            DbContext.ChangeTracker.Clear();
            var r2 = await CrearCapturaService().ConfirmarAsync(2);
            Assert.True(r2.Success, r2.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var g2 = await DbContext.Gastos.AsNoTracking().SingleAsync(g => g.Id == r2.Data);
            Assert.Equal((int)Monedas.DolarOficial, g2.IdMoneda);
            Assert.Equal(100m, g2.Costo);
            Assert.Equal(100000m, g2.CostoARS);
            Assert.Equal(100m, g2.CostoUSD);
            Assert.Equal(2, await DbContext.ConsumosServicio.CountAsync());
        }

        [Fact]
        public async Task ConfirmarSiembra_SinCicloActivo_CreaCicloYSiembraConCanonicos()
        {
            await SembrarNucleoAsync(crearCiclo: false);
            await AgregarCapturaAsync(1, 1, 1, "wamid-s1", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Superficie = 12m,
                Densidad = 50m,
                Unidad = "kg/ha",
                Observacion = "Sembré el lote 3 con soja"
            });
            DbContext.ChangeTracker.Clear();

            var result = await CrearCapturaService().ConfirmarAsync(1);
            Assert.True(result.Success, result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var ciclo = await DbContext.CicloCultivos.AsNoTracking().SingleAsync();
            Assert.Equal(1, ciclo.IdLote);
            Assert.Equal(1, ciclo.IdCultivo);
            Assert.Equal(1, ciclo.IdCampania);
            Assert.Equal(1, ciclo.IdLicencia);
            var siembra = await DbContext.Siembras.AsNoTracking().SingleAsync();
            Assert.Equal(ciclo.Id, siembra.IdCicloCultivo);
            Assert.Equal(1, siembra.IdCultivo);
            Assert.Equal(12m, siembra.Superficie);
            Assert.Equal(12m, siembra.SuperficieHa);
            Assert.Equal(50m, siembra.Densidad);
            Assert.Equal(50m, siembra.DensidadSemillaKgHa);
            Assert.Equal(5, siembra.IdUnidadSuperficie);
            Assert.Equal(1, siembra.IdUnidadDensidad);
            Assert.Equal((int)TipoActividadEnum.Siembra, siembra.IdTipoActividad);
            Assert.Equal(1, siembra.IdLicencia);
        }

        [Fact]
        public async Task ConfirmarFertilizacionYUsoDeCicloExistente_CreaFertilizacionConCanonicos()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "wamid-f1", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Fertilizacion",
                Lote = "Lote 3",
                Producto = "Urea",
                Dosis = 100m,
                Cantidad = 500m,
                Unidad = "kg/ha",
                Observacion = "Fertilicé el lote 3 con urea 100 kg/ha"
            });
            DbContext.ChangeTracker.Clear();

            var result = await CrearCapturaService().ConfirmarAsync(1);
            Assert.True(result.Success, result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var fert = await DbContext.Fertilizaciones.AsNoTracking().SingleAsync();
            Assert.Equal(2, fert.IdNutriente);
            Assert.Equal(100m, fert.Dosis);
            Assert.Equal(1, fert.IdUnidadDosis);
            Assert.Equal(100m, fert.DosisKgHa);
            Assert.Equal(500m, fert.Cantidad);
            Assert.Equal(2, fert.IdUnidadCantidad);
            Assert.Equal(500m, fert.CantidadKgHa);
            Assert.Equal(1, fert.IdCicloCultivo);
            Assert.Equal((int)TipoActividadEnum.Fertilizado, fert.IdTipoActividad);
        }

        [Fact]
        public async Task ConfirmarOtraLabor_RequiereDescripcionYCreaRegistro()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "wamid-o1", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "OtrasLabores",
                Lote = "Lote 3",
                Observacion = ""
            });
            DbContext.ChangeTracker.Clear();

            var sinDescripcion = await CrearCapturaService().ConfirmarAsync(1);
            Assert.False(sinDescripcion.Success);
            Assert.Equal("VALIDATION_ERROR", sinDescripcion.ErrorCode);

            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.SingleAsync(c => c.Id == 1);
            captura.BorradorJson = CapturaBorradorJson.Serializar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "OtrasLabores",
                Lote = "Lote 3",
                Observacion = "Limpieza de alambrado"
            });
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var ok = await CrearCapturaService().ConfirmarAsync(1);
            Assert.True(ok.Success, ok.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var otra = await DbContext.OtrasLabores.AsNoTracking().SingleAsync();
            Assert.Equal("Limpieza de alambrado", otra.Observacion);
            Assert.Equal((int)TipoActividadEnum.OtrasLabores, otra.IdTipoActividad);
            Assert.Equal(1, otra.IdCicloCultivo);
        }

        [Fact]
        public async Task Confirmar_EstadosInvalidosExpiracionYErrores()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-cancelada", EstadoCaptura.Cancelada);
            await AgregarCapturaAsync(2, 1, 1, "w-expirada", EstadoCaptura.Expirada);
            await AgregarCapturaAsync(3, 1, 1, "w-vencida", EstadoCaptura.PendienteConfirmacion,
                borrador: BorradorPulverizacion(), fechaExpira: TimeHelper.GetArgentinaTime().AddMinutes(-5));
            await AgregarCapturaAsync(4, 1, 1, "w-error", EstadoCaptura.Error, error: "Fallo de IA");
            await AgregarCapturaAsync(5, 1, 1, "w-json", EstadoCaptura.PendienteConfirmacion, borrador: null);
            await AgregarCapturaAsync(6, 1, 1, "w-invalido", EstadoCaptura.PendienteConfirmacion,
                borrador: new BorradorCapturaDto { Tipo = "Labor", TipoLabor = "Pulverizacion" });
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            Assert.Equal("NOT_FOUND", (await service.ConfirmarAsync(999)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ConfirmarAsync(1)).ErrorCode);
            Assert.Equal("EXPIRED", (await service.ConfirmarAsync(2)).ErrorCode);
            Assert.Equal("EXPIRED", (await service.ConfirmarAsync(3)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ConfirmarAsync(4)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ConfirmarAsync(5)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ConfirmarAsync(6)).ErrorCode);

            DbContext.ChangeTracker.Clear();
            var vencida = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 3);
            Assert.Equal(EstadoCaptura.Expirada, vencida.Estado);

            var sinLicencia = new FakeUserContext { IdLicencia = null };
            Assert.Equal("NO_LICENSE", (await CrearCapturaService(userContext: sinLicencia).ConfirmarAsync(6)).ErrorCode);
        }

        [Fact]
        public async Task Confirmar_SinCampaniaActiva_FallaConNoCampaign()
        {
            await SembrarNucleoAsync(campaniaEnCurso: false);
            await AgregarCapturaAsync(1, 1, 1, "w-sincampania", borrador: new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Otros",
                Costo = 100m
            });
            DbContext.ChangeTracker.Clear();

            var result = await CrearCapturaService().ConfirmarAsync(1);
            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        // ============================================================
        // Editar / cancelar / listar
        // ============================================================

        [Fact]
        public async Task Editar_CorrigeBorradorPreservaConsumoYRenuevaExpiracion()
        {
            await SembrarNucleoAsync();
            var original = BorradorPulverizacion(consumoRegistrado: true);
            original.TurnosAclaracion = 1;
            original.Faltantes = new List<string> { "lote" };
            original.PreguntaAclaracion = "Falta el lote";
            await AgregarCapturaAsync(1, 1, 1, "w-edit", borrador: original);
            DbContext.ChangeTracker.Clear();

            var editado = new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                Producto = "Glifosato",
                Dosis = 3m,
                Unidad = "l/ha",
                Observacion = "Corregido",
                ConsumoRegistrado = false,
                Faltantes = new List<string> { "dato viejo" },
                PreguntaAclaracion = "Pregunta vieja"
            };
            var result = await CrearCapturaService().EditarAsync(1, editado);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(3m, result.Data!.Borrador!.Dosis);
            Assert.Equal("PendienteConfirmacion", result.Data.Estado);
            Assert.True(result.Data.FechaExpira > TimeHelper.GetArgentinaTime());
            Assert.True(result.Data.Borrador!.ConsumoRegistrado);
            Assert.Equal(1, result.Data.Borrador.TurnosAclaracion);

            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Contains("\"dosis\":3", captura.BorradorJson);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
        }

        [Fact]
        public async Task Editar_ValidaEntradaEstadosYExpiracion()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-ed1", borrador: BorradorPulverizacion());
            await AgregarCapturaAsync(2, 1, 1, "w-ed2", EstadoCaptura.Confirmada);
            await AgregarCapturaAsync(3, 1, 1, "w-ed3", EstadoCaptura.Cancelada);
            await AgregarCapturaAsync(4, 1, 1, "w-ed4", EstadoCaptura.Expirada);
            await AgregarCapturaAsync(5, 1, 1, "w-ed5", EstadoCaptura.PendienteConfirmacion,
                borrador: BorradorPulverizacion(), fechaExpira: TimeHelper.GetArgentinaTime().AddMinutes(-1));
            await AgregarCapturaAsync(6, 1, 1, "w-ed6", EstadoCaptura.Error, error: "Reintentar");
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            Assert.Equal("VALIDATION_ERROR", (await service.EditarAsync(1, null)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.EditarAsync(999, new BorradorCapturaDto())).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.EditarAsync(2, new BorradorCapturaDto())).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.EditarAsync(3, new BorradorCapturaDto())).ErrorCode);
            Assert.Equal("EXPIRED", (await service.EditarAsync(4, new BorradorCapturaDto())).ErrorCode);
            Assert.Equal("EXPIRED", (await service.EditarAsync(5, new BorradorCapturaDto())).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.EditarAsync(1, new BorradorCapturaDto { Tipo = "Labor" })).ErrorCode);

            // Una captura en Error se puede recuperar editando un borrador válido.
            var recuperada = await service.EditarAsync(6, BorradorPulverizacion());
            Assert.True(recuperada.Success, recuperada.ErrorMessage);
            Assert.Equal("PendienteConfirmacion", recuperada.Data!.Estado);
        }

        [Fact]
        public async Task Editar_SinCampaniaActiva_FallaNoCampaign()
        {
            await SembrarNucleoAsync(campaniaEnCurso: false);
            await AgregarCapturaAsync(1, 1, 1, "w-edsc", EstadoCaptura.Error, borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var result = await CrearCapturaService().EditarAsync(1, BorradorPulverizacion());
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        [Fact]
        public async Task Cancelar_CasosYEstados()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-c1", borrador: BorradorPulverizacion());
            await AgregarCapturaAsync(2, 1, 1, "w-c2", EstadoCaptura.Confirmada);
            await AgregarCapturaAsync(3, 1, 1, "w-c3", EstadoCaptura.Cancelada);
            await AgregarCapturaAsync(4, 1, 1, "w-c4", EstadoCaptura.Expirada);
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            Assert.True((await service.CancelarAsync(1)).Success);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.Cancelada,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);

            Assert.Equal("INVALID_STATE", (await service.CancelarAsync(2)).ErrorCode);
            Assert.True((await service.CancelarAsync(3)).Success);
            Assert.True((await service.CancelarAsync(4)).Success);
            Assert.Equal("NOT_FOUND", (await service.CancelarAsync(999)).ErrorCode);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
        }

        [Fact]
        public async Task ListarYDetalle_FiltranYDevuelvenBorradorYUsuario()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l1", EstadoCaptura.PendienteConfirmacion,
                TipoMensajeCaptura.Texto, texto: "uno", borrador: BorradorPulverizacion());
            await AgregarCapturaAsync(2, 1, 2, "w-l2", EstadoCaptura.Error,
                TipoMensajeCaptura.Audio, texto: "dos", borrador: null, error: "Error de audio");
            await AgregarCapturaAsync(3, 2, 99, "w-l3", EstadoCaptura.PendienteConfirmacion,
                TipoMensajeCaptura.Texto, texto: "ajeno");
            DbContext.ChangeTracker.Clear();

            var service = CrearCapturaService();
            var todas = await service.ListarAsync();
            Assert.True(todas.Success);
            Assert.Equal(2, todas.Data.Count);
            Assert.Equal("Admin Test", todas.Data.Single(c => c.Id == 1).UsuarioNombre);
            Assert.Equal("Operador Test", todas.Data.Single(c => c.Id == 2).UsuarioNombre);

            var porEstado = await service.ListarAsync(EstadoCaptura.Error);
            Assert.Single(porEstado.Data);
            Assert.Equal(2, porEstado.Data[0].Id);

            var porTipo = await service.ListarAsync(tipoMensaje: TipoMensajeCaptura.Audio);
            Assert.Single(porTipo.Data);

            var detalle = await service.ObtenerDetalleAsync(1);
            Assert.True(detalle.Success);
            Assert.Equal("Pulverizacion", detalle.Data!.Borrador!.TipoLabor);
            Assert.Equal("Admin Test", detalle.Data.UsuarioNombre);

            var detalleAjeno = await service.ObtenerDetalleAsync(3);
            Assert.Equal("NOT_FOUND", detalleAjeno.ErrorCode);

            var detalleSinBorrador = await service.ObtenerDetalleAsync(2);
            Assert.True(detalleSinBorrador.Success);
            Assert.Null(detalleSinBorrador.Data!.Borrador);
            Assert.Equal("Error de audio", detalleSinBorrador.Data.Error);

            Assert.Equal("NOT_FOUND", (await service.ObtenerDetalleAsync(999)).ErrorCode);
        }

        // ============================================================
        // Validador de borrador (puro, con snapshot armado)
        // ============================================================

        private static CatalogoLicenciaSnapshot SnapshotCompleto(
            List<Lote>? lotes = null,
            List<Cultivo>? cultivos = null,
            List<CicloCultivo>? ciclos = null,
            List<Catalogo>? productos = null,
            List<Catalogo>? nutrientes = null,
            List<Producto>? productosStock = null,
            List<Deposito>? depositos = null,
            List<UnidadMedida>? unidades = null)
        {
            return new CatalogoLicenciaSnapshot
            {
                Campania = new Campania { Id = 1, IdLicencia = 1, Nombre = "C", EstadosCampania = EstadosCamapaña.EnCurso },
                Lotes = lotes ?? new List<Lote>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Lote 3", IdCampania = 1, SuperficieHectareas = 10m }
                },
                Cultivos = cultivos ?? new List<Cultivo> { new() { Id = 1, IdLicencia = 1, Nombre = "Soja", Activo = true } },
                CiclosActivos = ciclos ?? new List<CicloCultivo>
                {
                    new() { Id = 1, IdLicencia = 1, IdLote = 1, IdCultivo = 1, IdCampania = 1 }
                },
                ProductosAgroquimicos = productos ?? new List<Catalogo>
                {
                    new() { Id = 1, IdLicencia = 1, Tipo = TipoCatalogoEnum.ProductoAgroquimico, Nombre = "Glifosato", Activo = true }
                },
                Nutrientes = nutrientes ?? new List<Catalogo>
                {
                    new() { Id = 2, IdLicencia = 1, Tipo = TipoCatalogoEnum.Nutriente, Nombre = "Urea", Activo = true }
                },
                ProductosStock = productosStock ?? new List<Producto>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Glifosato", Activo = true, IdCatalogo = 1 }
                },
                Depositos = depositos ?? new List<Deposito>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Principal", Activo = true, EsPredeterminado = true }
                },
                Unidades = unidades ?? new List<UnidadMedida>
                {
                    new() { Id = 1, Nombre = "Kilogramo por Hectárea", Sigla = "Kg/Ha", Categoria = CategoriaUnidad.PesoPorSuperficie, DimensionBase = DimensionBase.MasaPorArea, FactorConversion = 1 },
                    new() { Id = 2, Nombre = "Kilogramo", Sigla = "Kg", Categoria = CategoriaUnidad.Peso, DimensionBase = DimensionBase.Masa, FactorConversion = 1 },
                    new() { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha", Categoria = CategoriaUnidad.VolumenPorSuperficie, DimensionBase = DimensionBase.VolumenPorArea, FactorConversion = 1 },
                    new() { Id = 4, Nombre = "Litro", Sigla = "Lt", Categoria = CategoriaUnidad.Volumen, DimensionBase = DimensionBase.Volumen, FactorConversion = 1 },
                    new() { Id = 5, Nombre = "Hectárea", Sigla = "Ha", Categoria = CategoriaUnidad.Superficie, DimensionBase = DimensionBase.Area, FactorConversion = 1 }
                }
            };
        }

        [Fact]
        public void Validador_ClasificaTipoYValidaGasto()
        {
            var snap = SnapshotCompleto();

            var vacio = CapturaBorradorValidador.Validar(new BorradorCapturaDto(), snap);
            Assert.False(vacio.Valido);
            Assert.Contains("tipo", vacio.Mensaje!, StringComparison.OrdinalIgnoreCase);

            var tipoLabInvalido = CapturaBorradorValidador.Validar(new BorradorCapturaDto { TipoLabor = "Riego" }, snap);
            Assert.False(tipoLabInvalido.Valido);
            Assert.Contains("tipo de labor", tipoLabInvalido.Borrador.PreguntaAclaracion!, StringComparison.OrdinalIgnoreCase);

            var tipoGastoInvalido = CapturaBorradorValidador.Validar(new BorradorCapturaDto { TipoGasto = "Viaje" }, snap);
            Assert.False(tipoGastoInvalido.Valido);

            var ambos = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                TipoLabor = "Pulverizacion",
                TipoGasto = "Otros"
            }, snap);
            Assert.False(ambos.Valido);
            Assert.Contains("labor y un gasto", ambos.Borrador.PreguntaAclaracion!, StringComparison.OrdinalIgnoreCase);

            var gastoSinTipo = CapturaBorradorValidador.Validar(new BorradorCapturaDto { Tipo = "Gasto", Costo = 100m }, snap);
            Assert.False(gastoSinTipo.Valido);
            var gastoSinCosto = CapturaBorradorValidador.Validar(new BorradorCapturaDto { Tipo = "Gasto", TipoGasto = "Otros" }, snap);
            Assert.False(gastoSinCosto.Valido);
            var gastoNegativo = CapturaBorradorValidador.Validar(new BorradorCapturaDto { Tipo = "Gasto", TipoGasto = "Otros", Costo = -5m }, snap);
            Assert.False(gastoNegativo.Valido);
            var gastoFechaInvalida = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Combustible",
                Costo = 100m,
                Fecha = new DateTime(1990, 1, 1)
            }, snap);
            Assert.False(gastoFechaInvalida.Valido);

            var gastoOk = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Combustible",
                Costo = 5000m,
                Observacion = " nafta "
            }, snap);
            Assert.True(gastoOk.Valido, gastoOk.Mensaje);
            Assert.Contains("Combustible", gastoOk.Borrador.Resumen!, StringComparison.Ordinal);
            Assert.Equal("nafta", gastoOk.Borrador.Observacion);

            var gastoDefaultObs = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Otros",
                Costo = 10m
            }, snap);
            Assert.True(gastoDefaultObs.Valido);
            Assert.Equal("Gasto capturado", gastoDefaultObs.Borrador.Observacion);

            var gastoConFecha = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Otros",
                Costo = 10m,
                Fecha = TimeHelper.GetArgentinaTime().Date
            }, snap);
            Assert.True(gastoConFecha.Valido);
        }

        [Fact]
        public void Validador_LoteCultivoProductoYAmbiguedades()
        {
            var snap = SnapshotCompleto();

            // Lote por nombre con/sin prefijo y por id.
            var porNombre = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "3", Observacion = "x"
            }, snap);
            Assert.True(porNombre.Valido, porNombre.Mensaje);
            Assert.Equal(1, porNombre.Borrador.IdLote);

            var porId = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", IdLote = 1, Observacion = "x"
            }, snap);
            Assert.True(porId.Valido, porId.Mensaje);

            var loteDesconocido = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "Lote 99", Observacion = "x"
            }, snap);
            Assert.False(loteDesconocido.Valido);
            Assert.Contains("No encontramos el lote", loteDesconocido.Mensaje!, StringComparison.OrdinalIgnoreCase);

            var loteIdDesconocido = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", IdLote = 99, Observacion = "x"
            }, snap);
            Assert.False(loteIdDesconocido.Valido);

            var snapDosLotes = SnapshotCompleto(lotes: new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 3" },
                new() { Id = 2, Nombre = "3" }
            });
            var ambiguo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "3", Observacion = "x"
            }, snapDosLotes);
            Assert.False(ambiguo.Valido);
            Assert.Contains("más de un lote", ambiguo.Mensaje!, StringComparison.OrdinalIgnoreCase);

            // Producto exacto, parcial, ambiguo, stock fallback y faltante.
            var pulv = CapturaBorradorValidador.Validar(BorradorPulverizacion(), snap);
            Assert.True(pulv.Valido, pulv.Mensaje);
            Assert.Equal(1, pulv.Borrador.IdProductoAgroquimico);
            Assert.Equal(3, pulv.Borrador.IdUnidadDosis);
            Assert.Equal("Lt/Ha", pulv.Borrador.Unidad);
            Assert.Equal(1, pulv.Borrador.IdProductoStock);
            Assert.Equal(20m, pulv.Borrador.CantidadProductoStock);
            Assert.Equal(1, pulv.Borrador.IdDepositoStock);
            Assert.Contains("Pulverización", pulv.Borrador.Resumen!, StringComparison.Ordinal);

            var parcial = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "glifo", Dosis = 1, Unidad = "l/ha"
            }, snap);
            Assert.True(parcial.Valido, parcial.Mensaje);
            Assert.Equal(1, parcial.Borrador.IdProductoAgroquimico);

            var sinProducto = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Dosis = 1, Unidad = "l/ha"
            }, snap);
            Assert.False(sinProducto.Valido);
            Assert.Contains("producto", sinProducto.Mensaje!, StringComparison.OrdinalIgnoreCase);

            var productoDesconocido = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Atrazina", Dosis = 1, Unidad = "l/ha"
            }, snap);
            Assert.False(productoDesconocido.Valido);

            var dosProductos = SnapshotCompleto(productos: new List<Catalogo>
            {
                new() { Id = 1, Nombre = "Glifosato 62" },
                new() { Id = 2, Nombre = "Glifosato Premium" }
            });
            var prodAmbiguo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "glifosato", Dosis = 1, Unidad = "l/ha"
            }, dosProductos);
            Assert.False(prodAmbiguo.Valido);

            // Producto resuelto por stock vinculado a catálogo.
            var snapStockCatalogo = SnapshotCompleto(
                productos: new List<Catalogo> { new() { Id = 7, Nombre = "Producto Catálogo" } },
                productosStock: new List<Producto> { new() { Id = 3, Nombre = "Glifosato", IdCatalogo = 7 } });
            var porStock = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato", Dosis = 1, Unidad = "l/ha"
            }, snapStockCatalogo);
            Assert.True(porStock.Valido, porStock.Mensaje);
            Assert.Equal(7, porStock.Borrador.IdProductoAgroquimico);

            // Id de producto candidato válido/inválido sin nombre.
            var porIdProducto = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", IdProducto = 1, Dosis = 1
            }, snap);
            Assert.True(porIdProducto.Valido, porIdProducto.Mensaje);

            // Unidades: inválida, default por categoría, fertilización y siembra.
            var unidadInvalida = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato", Dosis = 1, Unidad = "barriles"
            }, snap);
            Assert.False(unidadInvalida.Valido);

            var sinUnidad = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato", Dosis = 1, Volumen = 50
            }, snap);
            Assert.True(sinUnidad.Valido, sinUnidad.Mensaje);
            Assert.Equal(3, sinUnidad.Borrador.IdUnidadDosis);
            Assert.Equal(3, sinUnidad.Borrador.IdUnidadVolumen);

            var fert = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Fertilizacion", Lote = "Lote 3", Producto = "Urea",
                Dosis = 100, Cantidad = 500, Unidad = "kg"
            }, snap);
            Assert.True(fert.Valido, fert.Mensaje);
            Assert.Equal(2, fert.Borrador.IdUnidadCantidad);
            Assert.Equal(2, fert.Borrador.IdNutriente);
            Assert.Contains("Fertilización", fert.Borrador.Resumen!, StringComparison.Ordinal);

            var fertDosisFaltante = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Fertilizacion", Lote = "Lote 3", Producto = "Urea"
            }, snap);
            Assert.False(fertDosisFaltante.Valido);

            var pulvDosisFaltante = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato"
            }, snap);
            Assert.False(pulvDosisFaltante.Valido);
        }

        [Fact]
        public void Validador_SiembraCiclosStockFechasYMensajesPrevios()
        {
            var snap = SnapshotCompleto();

            var siembra = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3", Cultivo = "Soja",
                Superficie = 10, Densidad = 50, Unidad = "kg/ha"
            }, snap);
            Assert.True(siembra.Valido, siembra.Mensaje);
            Assert.Equal(1, siembra.Borrador.IdCultivo);
            Assert.Equal(1, siembra.Borrador.IdCicloCultivo);
            Assert.Equal(5, siembra.Borrador.IdUnidadSuperficie);
            Assert.Equal(1, siembra.Borrador.IdUnidadDensidad);
            Assert.Contains("Siembra", siembra.Borrador.Resumen!, StringComparison.Ordinal);

            var sinCultivo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3"
            }, snap);
            Assert.False(sinCultivo.Valido);

            var cultivoDesconocido = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3", Cultivo = "Maíz"
            }, snap);
            Assert.False(cultivoDesconocido.Valido);

            var dosCultivos = SnapshotCompleto(cultivos: new List<Cultivo>
            {
                new() { Id = 1, Nombre = "Soja" },
                new() { Id = 2, Nombre = "Soja" }
            });
            var cultivoAmbiguo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3", Cultivo = "Soja"
            }, dosCultivos);
            Assert.False(cultivoAmbiguo.Valido);

            var sinCiclos = SnapshotCompleto(ciclos: new List<CicloCultivo>());
            var pulvSinCiclo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato", Dosis = 1
            }, sinCiclos);
            Assert.False(pulvSinCiclo.Valido);
            Assert.Contains("ciclo de cultivo activo", pulvSinCiclo.Mensaje!, StringComparison.OrdinalIgnoreCase);

            // Siembra sin ciclo activo es válida (se crea al confirmar).
            var siembraSinCiclo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3", Cultivo = "Soja"
            }, sinCiclos);
            Assert.True(siembraSinCiclo.Valido, siembraSinCiclo.Mensaje);
            Assert.Null(siembraSinCiclo.Borrador.IdCicloCultivo);

            // Varios ciclos activos -> ambiguo.
            var dosCiclos = SnapshotCompleto(ciclos: new List<CicloCultivo>
            {
                new() { Id = 1, IdLote = 1, IdCampania = 1 },
                new() { Id = 2, IdLote = 1, IdCampania = 1 }
            });
            var pulvDosCiclos = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato", Dosis = 1
            }, dosCiclos);
            Assert.False(pulvDosCiclos.Valido);
            Assert.Contains("más de un ciclo", pulvDosCiclos.Mensaje!, StringComparison.OrdinalIgnoreCase);
            var siembraDosCiclos = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Siembra", Lote = "Lote 3", Cultivo = "Soja", IdCicloCultivo = 99
            }, dosCiclos);
            Assert.False(siembraDosCiclos.Valido);

            // Stock: producto inexistente, depósito inexistente, cantidad faltante y auto-match.
            var stockInexistente = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato",
                Dosis = 2, IdProductoStock = 99
            }, snap);
            Assert.False(stockInexistente.Valido);

            var depositoInexistente = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato",
                Dosis = 2, IdProductoStock = 1, CantidadProductoStock = 5, IdDepositoStock = 99
            }, snap);
            Assert.False(depositoInexistente.Valido);

            var snapSinSuperficie = SnapshotCompleto(lotes: new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 3", IdCampania = 1, SuperficieHectareas = null }
            });
            var stockSinCantidad = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato",
                Dosis = 2, IdProductoStock = 1
            }, snapSinSuperficie);
            Assert.False(stockSinCantidad.Valido);
            Assert.Contains("cantidad de stock", stockSinCantidad.Mensaje!, StringComparison.OrdinalIgnoreCase);

            var snapSinDepositos = SnapshotCompleto(depositos: new List<Deposito>());
            var stockSinDeposito = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "Pulverizacion", Lote = "Lote 3", Producto = "Glifosato",
                Dosis = 2, IdProductoStock = 1, CantidadProductoStock = 5
            }, snapSinDepositos);
            Assert.True(stockSinDeposito.Valido, stockSinDeposito.Mensaje);
            Assert.Null(stockSinDeposito.Borrador.IdDepositoStock);

            // Fecha inválida y preservación de mensajes previos.
            var fechaInvalida = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "Lote 3", Observacion = "x",
                Fecha = new DateTime(1999, 12, 31),
                Faltantes = new List<string> { "dato previo" },
                Ambiguedades = new List<string> { "ambigüedad previa" }
            }, snap);
            Assert.False(fechaInvalida.Valido);
            Assert.Contains("dato previo", fechaInvalida.Mensaje!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ambigüedad previa", fechaInvalida.Mensaje!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("fecha", fechaInvalida.Mensaje!, StringComparison.OrdinalIgnoreCase);

            // Observación se trunca a 500 y resumen de OtrasLabores.
            var otra = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "Lote 3",
                Observacion = new string('x', 600)
            }, snap);
            Assert.True(otra.Valido, otra.Mensaje);
            Assert.Equal(500, otra.Borrador.Observacion!.Length);
            Assert.Contains("Labor en Lote 3", otra.Borrador.Resumen!, StringComparison.Ordinal);

            var otraSinObs = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "Lote 3"
            }, snap);
            Assert.False(otraSinObs.Valido);
        }

        [Fact]
        public async Task CatalogoHelper_CargaCatalogosDeLaCampaniaActivaYVisibilidad()
        {
            await SembrarNucleoAsync();
            var helper = await CapturaCatalogoHelper.CargarAsync(Uow, null);

            Assert.True(helper.Success, helper.ErrorMessage);
            var snap = helper.Data!;
            Assert.Equal(1, snap.Campania!.Id);
            Assert.Single(snap.Lotes);
            Assert.Single(snap.CiclosActivos);
            Assert.Single(snap.ProductosAgroquimicos);
            Assert.Single(snap.Nutrientes);
            Assert.Single(snap.TiposFertilizante);
            Assert.Single(snap.MetodosAplicacion);
            Assert.Single(snap.MetodosSiembra);
            Assert.Single(snap.ProductosStock);
            Assert.Single(snap.Depositos);
            Assert.Equal(5, snap.Unidades.Count);
            var catalogosIA = snap.AExtraccionCatalogos();
            Assert.Equal(1, catalogosIA.IdCampaniaActiva);
            Assert.Single(catalogosIA.Lotes);
            Assert.Contains("Lt/Ha", catalogosIA.Unidades.Single(u => u.Id == 3).Nombre);

            // Campaña preferida inexistente cae a la activa.
            var conPreferida = await CapturaCatalogoHelper.CargarAsync(Uow, 999);
            Assert.True(conPreferida.Success);
            Assert.Equal(1, conPreferida.Data!.Campania!.Id);

            // Cultivo/catálogo global oculto por tabla de visibilidad no aparece.
            await AddTestDataAsync(new Cultivo { Id = 50, IdLicencia = null, Nombre = "Global oculto", Activo = true });
            await AddTestDataAsync(new LicenciasCultivos { Id = 1, IdLicencia = 1, IdCultivo = 50, Activo = false });
            await AddTestDataAsync(new Catalogo { Id = 60, IdLicencia = null, Tipo = TipoCatalogoEnum.Nutriente, Nombre = "Global oculto", Activo = true });
            await AddTestDataAsync(new LicenciasCatalogos { Id = 1, IdLicencia = 1, IdCatalogo = 60, Activo = false });
            DbContext.ChangeTracker.Clear();

            var conOcultos = await CapturaCatalogoHelper.CargarAsync(Uow, null);
            Assert.DoesNotContain(conOcultos.Data!.Cultivos, c => c.Id == 50);
            Assert.DoesNotContain(conOcultos.Data!.Nutrientes, c => c.Id == 60);
        }

        [Fact]
        public async Task CatalogoHelper_SinCampaniaOFinalizada_DevuelveNoCampaign()
        {
            await SembrarNucleoAsync(crearCampania: false);
            var sin = await CapturaCatalogoHelper.CargarAsync(Uow, null);
            Assert.False(sin.Success);
            Assert.Equal("NO_CAMPAIGN", sin.ErrorCode);

            await ClearDatabaseAsync();
            await SembrarNucleoAsync(campaniaEnCurso: false);
            var finalizada = await CapturaCatalogoHelper.CargarAsync(Uow, 1);
            Assert.False(finalizada.Success);
            Assert.Equal("NO_CAMPAIGN", finalizada.ErrorCode);
        }
    }
}
