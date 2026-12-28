using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola T5 de ReportService: secciones del reporte integral, cálculo
    /// de costos/márgenes, alertas, suelos, clima, filtros de cosecha/aplicaciones
    /// y ramas de error de base de datos.
    /// </summary>
    public class ReportServiceCoberturaExtraTests : ServiceTestBase
    {
        private IUnitOfWork Uow => GetService<IUnitOfWork>();
        private IUserContext Contexto => GetService<IUserContext>();
        private IReportService ServicioReportes => GetService<IReportService>();

        private ReportService CrearReporte(
            IUserContext? userContext = null,
            IOpenMeteoService? openMeteo = null,
            ISateliteService? satelite = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new ReportService(
                unitOfWork ?? Uow,
                NullLogger<ReportService>.Instance,
                userContext ?? Contexto,
                openMeteo ?? GetService<IOpenMeteoService>(),
                satelite ?? Mock.Of<ISateliteService>());
        }

        private static IUserContext CrearUsuario(
            Roles rol = Roles.Administrador,
            int? idCampania = 1,
            int? idClienteAsesor = null,
            int? idLicencia = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = idCampania,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampania);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private static ReportService CrearReporteConUowQueFalla<TEntity>(
            IUserContext userContext) where TEntity : class
        {
            return new ReportService(
                new UowQueFalla(typeof(TEntity)),
                NullLogger<ReportService>.Instance,
                userContext,
                Mock.Of<IOpenMeteoService>(),
                Mock.Of<ISateliteService>());
        }

        private sealed class UowQueFalla : IUnitOfWork
        {
            private readonly Type _tipoQueFalla;

            public UowQueFalla(Type tipoQueFalla)
            {
                _tipoQueFalla = tipoQueFalla;
            }

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) != _tipoQueFalla)
                    throw new InvalidOperationException($"Repositorio no configurado para {typeof(T).Name}");

                var repo = new Mock<IGenericRepository<T>>();
                repo.Setup(r => r.Query()).Throws(new InvalidOperationException("fallo simulado"));
                return repo.Object;
            }

            public Task<int> SaveAsync() => Task.FromResult(0);

            public Microsoft.EntityFrameworkCore.DbContext Context =>
                throw new InvalidOperationException("Context no configurado en test");
        }

        private async Task SembrarCampoSimpleAsync(DateTime ahora, bool conSiembraYCosecha = false)
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                IdLicencia = 1,
                Latitud = -31.4,
                Longitud = -64.2,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Moneda
            {
                Id = 1,
                Nombre = "Peso",
                Codigo = "ARS"
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            if (conSiembraYCosecha)
            {
                await AddTestDataAsync(new Siembra
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = 1,
                    IdCicloCultivo = 1,
                    IdCultivo = 1,
                    IdTipoActividad = (int)TipoActividadEnum.Siembra,
                    IdMoneda = 1,
                    Fecha = ahora.AddDays(-60),
                    Superficie = 10,
                    CostoARS = 100,
                    CostoUSD = 10,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new Cosecha
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = 1,
                    IdCicloCultivo = 1,
                    IdCultivo = 1,
                    IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                    IdMoneda = 1,
                    Fecha = ahora.AddDays(-5),
                    Rendimiento = 5,
                    SuperficieCosechada = 10,
                    HumedadGrano = 14,
                    CostoARS = 50,
                    CostoUSD = 5,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
            }
        }

        private async Task SembrarBaseAplicacionesAsync(DateTime ahora)
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña 2",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-10),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                Nombre = "Campo 2",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdLicencia = 1,
                IdCampo = 2,
                IdCampania = 1,
                SuperficieHectareas = 5,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 3,
                Nombre = "Lote 3",
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = null,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Maiz",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 2,
                IdCultivo = 2,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 3,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 3,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 3, Nombre = "Pulverizacion" });
            await AddTestDataAsync(new TipoActividad { Id = 4, Nombre = "Fertilizacion" });
            await AddTestDataAsync(new Catalogo { Id = 10, IdLicencia = 1, Nombre = "Glifosato", Tipo = TipoCatalogoEnum.ProductoAgroquimico, Activo = true });
            await AddTestDataAsync(new Catalogo { Id = 20, IdLicencia = 1, Nombre = "Nitrogeno", Tipo = TipoCatalogoEnum.Nutriente, Activo = true });
            await AddTestDataAsync(new Catalogo { Id = 30, IdLicencia = 1, Nombre = "Urea", Tipo = TipoCatalogoEnum.TipoFertilizante, Activo = true });
        }

        private async Task AgregarPulverizacionAsync(
            int id,
            int idLote,
            int idCiclo,
            int idCampania,
            int? idProducto,
            DateTime fecha,
            decimal costoArs,
            decimal volumen,
            decimal costoUsd = 0,
            string observacion = "")
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Pulverizacion
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdLote = idLote,
                IdCicloCultivo = idCiclo,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                IdMoneda = 1,
                IdProductoAgroquimico = idProducto,
                Fecha = fecha,
                Volumen = volumen,
                Dosis = 1,
                CostoARS = costoArs,
                CostoUSD = costoUsd,
                Observacion = observacion,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private async Task AgregarFertilizacionAsync(
            int id,
            int idLote,
            int idCiclo,
            int idCampania,
            int? idNutriente,
            int? idTipoFertilizante,
            DateTime fecha,
            decimal costoArs,
            decimal cantidad,
            decimal costoUsd = 0)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Fertilizacion
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdLote = idLote,
                IdCicloCultivo = idCiclo,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                IdMoneda = 1,
                IdNutriente = idNutriente,
                IdTipoFertilizante = idTipoFertilizante,
                Fecha = fecha,
                Cantidad = cantidad,
                Dosis = cantidad,
                CostoARS = costoArs,
                CostoUSD = costoUsd,
                Observacion = "Fertilizacion",
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
        }

        [Fact]
        public async Task GetComparativaCamposAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = CrearReporteConUowQueFalla<Lote>(Contexto);

            var result = await service.GetComparativaCamposAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Error al generar reporte.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetComparativaCamposIntegralAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = CrearReporteConUowQueFalla<Campo>(Contexto);

            var result = await service.GetComparativaCamposIntegralAsync(1, null);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Error al generar comparativa.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetAplicacionesAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = CrearReporteConUowQueFalla<Pulverizacion>(Contexto);

            var result = await service.GetAplicacionesAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Error al generar reporte de aplicaciones.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = CrearReporteConUowQueFalla<Cosecha>(Contexto);

            var result = await service.GetRendimientoCosechaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Error al generar reporte de rendimiento.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetComparativaCamposIntegralAsync_ConTodasLasLabores_CalculaDesgloseAlertasYEstado()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Completo",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Maiz",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddDays(-200),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 2,
                IdTipoActividad = (int)TipoActividadEnum.Siembra, IdMoneda = 1,
                Fecha = ahora.AddDays(-200), CostoARS = 1000, CostoUSD = 100,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado, IdMoneda = 1,
                Fecha = ahora.AddDays(-190), CostoARS = 200, CostoUSD = 20, Cantidad = 20,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion, IdMoneda = 1,
                Fecha = ahora.AddDays(-180), CostoARS = 300, CostoUSD = 30, Volumen = 2,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Riego
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Riego, IdMoneda = 1,
                Fecha = ahora.AddDays(-170), CostoARS = 400, CostoUSD = 40, VolumenAgua = 100,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Monitoreo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Monitoreo, IdMoneda = 1,
                Fecha = ahora.AddDays(-160), CostoARS = 500, CostoUSD = 50, Observacion = "Sano",
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo, IdMoneda = 1,
                Fecha = ahora.AddDays(-150), CostoARS = 600, CostoUSD = 60,
                PH = 5m, Nitrogeno = 10m, Fosforo = 5m, MateriaOrganica = 1.5m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-30), Rendimiento = 5m, SuperficieCosechada = 10m,
                CostoARS = 700, CostoUSD = 70,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new OtraLabor
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.OtrasLabores, IdMoneda = 1,
                Fecha = ahora.AddDays(-120), CostoARS = 800, CostoUSD = 80, Observacion = "Caminos",
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Acopio, IdMoneda = 1,
                Fecha = ahora.AddDays(-20), CostoARS = 900, CostoUSD = 90,
                Codigo = "SB-1", CapacidadTotalTn = 100, TipoAcopio = TipoAcopio.SiloBolsa,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            DbContext.ChangeTracker.Clear();
            var result = await ServicioReportes.GetComparativaCamposIntegralAsync(1, null, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var campo = result.Data!.CampoPrincipal;
            Assert.Equal("Campo Completo", campo.Nombre);
            Assert.Equal(10m, campo.SuperficieHa);
            Assert.Equal("Maiz", campo.CultivoPrincipal);
            Assert.Equal(5400m, campo.CostoTotalARS);
            Assert.Equal(540m, campo.CostoPorHaARS);
            Assert.Equal(9, campo.CantidadLabores);
            Assert.Equal(3, campo.CantidadAlertas);
            Assert.Equal("Finalizado", campo.EstadoGeneral);
            Assert.Equal(5m, campo.RendimientoTonHa);
            Assert.Equal(1000m, campo.DesgloseCostos.SiembraARS);
            Assert.Equal(200m, campo.DesgloseCostos.FertilizacionARS);
            Assert.Equal(300m, campo.DesgloseCostos.PulverizacionARS);
            Assert.Equal(400m, campo.DesgloseCostos.RiegoARS);
            Assert.Equal(700m, campo.DesgloseCostos.CosechaARS);
            Assert.Equal(500m, campo.DesgloseCostos.MonitoreoARS);
            Assert.Equal(600m, campo.DesgloseCostos.AnalisisSueloARS);
            Assert.Equal(800m, campo.DesgloseCostos.OtrasLaboresARS);
            Assert.Equal(900m, campo.DesgloseCostos.AcopiosARS);
            Assert.Equal(100m, campo.DesgloseCostos.SiembraUSD);
            Assert.Equal(20m, campo.DesgloseCostos.FertilizacionUSD);
            Assert.Equal(30m, campo.DesgloseCostos.PulverizacionUSD);
            Assert.Equal(40m, campo.DesgloseCostos.RiegoUSD);
            Assert.Equal(70m, campo.DesgloseCostos.CosechaUSD);
            Assert.Equal(50m, campo.DesgloseCostos.MonitoreoUSD);
            Assert.Equal(60m, campo.DesgloseCostos.AnalisisSueloUSD);
            Assert.Equal(80m, campo.DesgloseCostos.OtrasLaboresUSD);
            Assert.Equal(90m, campo.DesgloseCostos.AcopiosUSD);
            var historico = Assert.Single(campo.RendimientoHistorico);
            Assert.Equal("Campaña 1", historico.Campania);
            Assert.Equal("Soja", historico.Cultivo);
            Assert.Equal(5m, historico.RendimientoTonHa);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConTodasLasSeccionesYLabores_CalculaTotalesMargenYAlertas()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            var fechaSiembra = ahora.AddDays(-120);
            var fechaCosecha = ahora.AddDays(-10);
            var fechaAnalisis = ahora.AddDays(-70);
            var fechaLluvia = ahora.AddDays(-5);

            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "ico-siembra", ColorIcono = "#111111" });
            await AddTestDataAsync(new TipoActividad { Id = 2, Nombre = "Análisis de Suelo", Icono = "ico-suelo", ColorIcono = "#222222" });
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Campaña 1", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, Nombre = "Campaña 2", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-14), FechaFin = ahora.AddMonths(-6),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1, Nombre = "Campo Norte", IdLicencia = 1, Latitud = -31.4, Longitud = -64.2,
                CoordenadasPoligono = "[]", RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1, IdCampo = 1,
                SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maiz", IdLicencia = 1, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1,
                Epoca = EpocaSiembra.primera, FechaInicio = fechaSiembra,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCultivo = 2,
                Epoca = EpocaSiembra.primera, FechaInicio = ahora.AddDays(-400),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra, IdMoneda = 1,
                Fecha = fechaSiembra, Superficie = 10, CostoARS = 1000, CostoUSD = 100,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado, IdMoneda = 1,
                Fecha = ahora.AddDays(-110), Cantidad = 20, CostoARS = 200, CostoUSD = 20,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion, IdMoneda = 1,
                Fecha = ahora.AddDays(-100), Volumen = 2, CostoARS = 300, CostoUSD = 30,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Riego
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Riego, IdMoneda = 1,
                Fecha = ahora.AddDays(-90), VolumenAgua = 100, CostoARS = 400, CostoUSD = 40,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Monitoreo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Monitoreo, IdMoneda = 1,
                Fecha = ahora.AddDays(-80), Observacion = "Monitoreo sano", CostoARS = 500, CostoUSD = 50,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo, IdMoneda = 1,
                Fecha = fechaAnalisis, CostoARS = 600, CostoUSD = 60,
                PH = 5m, MateriaOrganica = 1.5m, Nitrogeno = 10m, Fosforo = 5m,
                Potasio = 0.2m, ConductividadElectrica = 0.4m, CIC = 8m,
                ProfundidadCm = 30, Textura = "Franco",
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = fechaCosecha, Rendimiento = 5, SuperficieCosechada = 10, HumedadGrano = 13,
                CostoARS = 700, CostoUSD = 70,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new OtraLabor
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.OtrasLabores, IdMoneda = 1,
                Fecha = ahora.AddDays(-60), Observacion = "Caminos", CostoARS = 800, CostoUSD = 80,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Acopio, IdMoneda = 1,
                Fecha = ahora.AddDays(-50), Codigo = "SB-1", CapacidadTotalTn = 100, CantidadActualTn = 80,
                TipoAcopio = TipoAcopio.SiloBolsa, CostoARS = 900, CostoUSD = 90,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            await AddTestDataAsync(new Siembra
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 2,
                IdTipoActividad = (int)TipoActividadEnum.Siembra, IdMoneda = 1,
                Fecha = ahora.AddDays(-400), CostoARS = 100, CostoUSD = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 2,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-210), Rendimiento = 3, SuperficieCosechada = 10,
                CostoARS = 50, CostoUSD = 5,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            await AddTestDataAsync(new PrecioGrano
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdMoneda = 1,
                PrecioTonelada = 100000, PrecioToneladaARS = 100000, PrecioToneladaUSD = 100,
                FechaVigencia = DateOnly.FromDateTime(ahora),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdMoneda = 1, TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto campaña 1", Fecha = DateOnly.FromDateTime(ahora),
                CostoARS = 1000, CostoUSD = 100,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdMoneda = 1, TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto campaña 2", Fecha = DateOnly.FromDateTime(ahora.AddMonths(-6)),
                CostoARS = 500, CostoUSD = 50,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                Fecha = fechaLluvia, Milimetros = 20, TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual, Confirmado = true,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;

            // Resumen ejecutivo
            var resumen = reporte.ResumenEjecutivo;
            Assert.Equal("Campo Norte", resumen.Campo);
            Assert.Equal("Lote 1", resumen.Lote);
            Assert.Equal(10m, resumen.SuperficieHa);
            Assert.Equal("Campaña 1", resumen.Campania);
            Assert.Equal(fechaSiembra, resumen.FechaSiembra);
            Assert.Equal(120, resumen.DiasDesdeSiembra);
            Assert.Equal("Hace 5 días (20mm)", resumen.UltimaLluvia);
            Assert.Equal(0.65m, resumen.NDVIPromedio);
            Assert.Equal("Bueno", resumen.EstadoGeneral);
            Assert.Equal(70, resumen.ScoreSaludCultivo);
            Assert.Equal("Bajo", resumen.RiesgoActual);
            Assert.Equal(70, resumen.ScoreRiesgo);
            Assert.Equal(95, resumen.ScoreProductividad);
            Assert.Equal(95, resumen.ScoreHumedad);
            Assert.Equal(30, resumen.ScoreHidrico);
            var cultivoResumen = Assert.Single(resumen.Cultivos);
            Assert.Equal("Lote 1", cultivoResumen.Lote);
            Assert.Equal("Soja", cultivoResumen.Nombre);
            Assert.True(cultivoResumen.IsActivo);
            Assert.Equal(0, cultivoResumen.CantidadInactivos);

            // Timeline con catálogo de íconos y análisis de suelo
            Assert.Equal(9, reporte.Timeline.Count);
            var evSiembra = Assert.Single(reporte.Timeline, e => e.TipoActividad == "Siembra");
            Assert.Equal("ico-siembra", evSiembra.Icono);
            Assert.Equal("#111111", evSiembra.Color);
            var evSuelo = Assert.Single(reporte.Timeline, e => e.TipoActividad == "Análisis de Suelo");
            Assert.Equal("ico-suelo", evSuelo.Icono);
            Assert.Contains("Análisis de Suelo - pH:", evSuelo.Descripcion);
            Assert.Contains("MO:", evSuelo.Descripcion);

            // Evolución y comparativa entre campañas
            var evolucion = reporte.EvolucionCultivo;
            Assert.NotEmpty(evolucion.Evolucion);
            Assert.Equal(fechaSiembra, evolucion.Evolucion.First().Fecha);
            Assert.Equal(0.2m, evolucion.Evolucion.First().NDVI);
            Assert.NotNull(evolucion.Comparativa);
            Assert.Equal("Campaña 2", evolucion.Comparativa!.CampaniaAnterior);
            Assert.Equal(0.65m, evolucion.Comparativa.NDVIPromedioActual);
            Assert.Equal(0.4m, evolucion.Comparativa.NDVIPromedioAnterior);
            Assert.Equal(5m, evolucion.Comparativa.RendimientoActual);
            Assert.Equal(3m, evolucion.Comparativa.RendimientoAnterior);

            // Clima
            var clima = reporte.AnalisisClimatico;
            Assert.False(clima.EsHistorico);
            Assert.Equal(20m, clima.LluviaAcumulada);
            Assert.Equal(20m, clima.LluviaTotalCampania);
            Assert.Equal(5, clima.DiasSinLluvia);
            Assert.Equal("Moderado", clima.BalanceHidrico);
            Assert.Equal("Medio", clima.EstresHidrico);
            Assert.Equal(0, clima.CantidadHeladas);
            var registro = Assert.Single(clima.Registros);
            Assert.Equal("Lluvia", registro.TipoClima);
            Assert.Equal(20m, registro.Precipitacion);

            // Suelo
            var suelo = reporte.AnalisisSuelo;
            Assert.Equal(fechaAnalisis, suelo.FechaAnalisis);
            Assert.Equal(30m, suelo.ProfundidadCm);
            Assert.Equal("Franco", suelo.Textura);
            Assert.Equal("Ácido", suelo.PH!.Interpretacion);
            Assert.Equal("Bajo", suelo.PH.Nivel);
            Assert.Equal(5m, suelo.PH.Valor);
            Assert.Equal("Bajo", suelo.MateriaOrganica!.Interpretacion);
            Assert.Equal("Bajo", suelo.Nitrogeno!.Nivel);
            Assert.Equal("Bajo", suelo.Fosforo!.Nivel);
            Assert.Equal("Bajo", suelo.Potasio!.Nivel);
            Assert.Equal("Muy baja", suelo.ConductividadElectrica!.Interpretacion);
            Assert.Equal("Baja", suelo.CIC!.Interpretacion);
            Assert.Equal(7, suelo.Recomendaciones.Count);
            Assert.Contains(suelo.Recomendaciones, r => r.StartsWith("pH:"));

            // Costos, ventas y margen
            var costos = reporte.CostosRentabilidad;
            Assert.Equal(6400m, costos.CostoTotalARS);
            Assert.Equal(640m, costos.CostoTotalUSD);
            Assert.Equal(640m, costos.CostoPorHaARS);
            Assert.Equal(64m, costos.CostoPorHaUSD);
            Assert.Equal(1000m, costos.Desglose.SiembraARS);
            Assert.Equal(200m, costos.Desglose.FertilizacionARS);
            Assert.Equal(300m, costos.Desglose.PulverizacionARS);
            Assert.Equal(400m, costos.Desglose.RiegoARS);
            Assert.Equal(700m, costos.Desglose.CosechaARS);
            Assert.Equal(500m, costos.Desglose.MonitoreoARS);
            Assert.Equal(600m, costos.Desglose.AnalisisSueloARS);
            Assert.Equal(800m, costos.Desglose.OtrasLaboresARS);
            Assert.Equal(900m, costos.Desglose.AcopiosARS);
            Assert.False(costos.VentasDisponibles);
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            Assert.Null(costos.MensajeMargen);
            Assert.Equal(5_000_000m - 6400m, costos.MargenEstimadoARS);
            Assert.Equal(5_000m - 640m, costos.MargenEstimadoUSD);
            Assert.Equal(Math.Round((5_000_000m - 6400m) / 6400m * 100m, 1), costos.RentabilidadProyectada);

            // Rendimiento y historial
            var rendimiento = reporte.RendimientoCosecha;
            Assert.Equal(5m, rendimiento.RendimientoTonHa);
            Assert.Equal(50m, rendimiento.ProduccionTotalTon);
            Assert.Equal(13m, rendimiento.HumedadCosecha);
            Assert.Equal(10m, rendimiento.SuperficieCosechadaHa);
            Assert.Equal(fechaCosecha, rendimiento.FechaCosecha);
            Assert.Equal(2, rendimiento.Historico.Count);
            Assert.Contains(rendimiento.Historico, h => h.Campania == "Campaña 1" && h.RendimientoTonHa == 5m);
            Assert.Contains(rendimiento.Historico, h => h.Campania == "Campaña 2" && h.RendimientoTonHa == 3m);

            // Alertas de suelo
            Assert.Equal(3, reporte.Alertas.Count);
            Assert.Contains(reporte.Alertas, a => a.Tipo == "Suelo ácido");
            Assert.Contains(reporte.Alertas, a => a.Tipo == "Deficiencia de Nitrógeno");
            Assert.Contains(reporte.Alertas, a => a.Tipo == "Deficiencia de Fósforo");
            Assert.All(reporte.Alertas, a => Assert.Equal(fechaAnalisis, a.Fecha));

            // Historial multi-campaña
            Assert.Equal(2, reporte.HistorialMultiCampania.Count);
            var historial1 = Assert.Single(reporte.HistorialMultiCampania, h => h.IdCampania == 1);
            Assert.Equal(9, historial1.CantidadLabores);
            Assert.Equal(5m, historial1.RendimientoTonHa);
            Assert.Equal(5400m, historial1.CostoTotalARS);
            Assert.Equal(540m, historial1.CostoTotalUSD);
            var historial2 = Assert.Single(reporte.HistorialMultiCampania, h => h.IdCampania == 2);
            Assert.Equal(2, historial2.CantidadLabores);
            Assert.Equal(150m, historial2.CostoTotalARS);
            Assert.Equal(15m, historial2.CostoTotalUSD);

            Assert.Equal(1, reporte.IdCampaniaSeleccionada);
            Assert.Equal("Campaña 1", reporte.NombreCampaniaSeleccionada);
            Assert.True(reporte.EsCampaniaActual);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConSateliteSerieTemporal_ReemplazaEvolucionYActualizaResumen()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora, conSiembraYCosecha: true);

            var satelite = new Mock<ISateliteService>();
            satelite.Setup(s => s.GetIndicesCampoAsync(1, 1))
                .ReturnsAsync(new IndicesSatelitalesLoteDto
                {
                    EsSatelital = true,
                    NDVIPromedio = 0.82m,
                    NDWIPromedio = 0.41m,
                    SerieTemporal = new List<DatoIndiceSatelitalDto>
                    {
                        new() { Fecha = ahora.AddDays(-20), NDVI = 0.5m, NDWI = 0.2m },
                        new() { Fecha = ahora.AddDays(-5), NDVI = 0.9m, NDWI = 0.5m }
                    }
                });

            var result = await CrearReporte(satelite: satelite.Object)
                .GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.True(reporte.ResumenEjecutivo.EsSatelital);
            Assert.Equal(0.82m, reporte.ResumenEjecutivo.NDVIPromedio);
            Assert.Equal(0.41m, reporte.ResumenEjecutivo.NDWIPromedio);
            Assert.Equal(2, reporte.EvolucionCultivo.Evolucion.Count);
            Assert.All(reporte.EvolucionCultivo.Evolucion, e => Assert.True(e.EsSatelital));
            Assert.Equal(ahora.AddDays(-20), reporte.EvolucionCultivo.Evolucion.First().Fecha);
            Assert.Equal(0.5m, reporte.EvolucionCultivo.Evolucion.First().NDVI);
            Assert.Equal(0.2m, reporte.EvolucionCultivo.Evolucion.First().NDWI);
            Assert.Null(reporte.EvolucionCultivo.Evolucion.First().Humedad);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConSateliteUnPunto_FusionaEvolucionYActualizaComparativa()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora, conSiembraYCosecha: true);
            await AddTestDataAsync(new Campania
            {
                Id = 2, Nombre = "Campaña 2", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-14), FechaFin = ahora.AddMonths(-6),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCultivo = 1,
                Epoca = EpocaSiembra.primera, FechaInicio = ahora.AddDays(-400),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra, IdMoneda = 1,
                Fecha = ahora.AddDays(-400), CostoARS = 100, CostoUSD = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-210), Rendimiento = 3, SuperficieCosechada = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var fechaSiembra = ahora.AddDays(-60);
            var satelite = new Mock<ISateliteService>();
            satelite.Setup(s => s.GetIndicesCampoAsync(1, 1))
                .ReturnsAsync(new IndicesSatelitalesLoteDto
                {
                    EsSatelital = true,
                    NDVIPromedio = 0.7m,
                    NDWIPromedio = 0.3m,
                    SerieTemporal = new List<DatoIndiceSatelitalDto>
                    {
                        new() { Fecha = fechaSiembra, NDVI = 0.66m, NDWI = 0.28m }
                    }
                });

            var result = await CrearReporte(satelite: satelite.Object)
                .GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            var puntoSiembra = Assert.Single(reporte.EvolucionCultivo.Evolucion, e => e.Fecha.Date == fechaSiembra);
            Assert.Equal(0.66m, puntoSiembra.NDVI);
            Assert.Equal(0.28m, puntoSiembra.NDWI);
            Assert.True(puntoSiembra.EsSatelital);
            Assert.Contains(reporte.EvolucionCultivo.Evolucion, e => !e.EsSatelital);
            Assert.NotNull(reporte.EvolucionCultivo.Comparativa);
            Assert.Equal(0.7m, reporte.EvolucionCultivo.Comparativa!.NDVIPromedioActual);
            Assert.Equal(0.3m, reporte.EvolucionCultivo.Comparativa.NDWIPromedioActual);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConSateliteQueFalla_MantieneReporteSimulado()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora, conSiembraYCosecha: true);
            var satelite = new Mock<ISateliteService>();
            satelite.Setup(s => s.GetIndicesCampoAsync(It.IsAny<int>(), It.IsAny<int?>()))
                .ThrowsAsync(new InvalidOperationException("satelite caido"));

            var result = await CrearReporte(satelite: satelite.Object)
                .GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.ResumenEjecutivo.EsSatelital);
            Assert.NotEmpty(result.Data.EvolucionCultivo.Evolucion);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConOpenMeteo_MapeaCondicionYPronostico()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(o => o.ObtenerPronosticoAsync(It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OpenMeteoResponse
                {
                    Current = new OpenMeteoCurrent
                    {
                        Temperature2m = 25.5,
                        RelativeHumidity2m = 60,
                        ApparentTemperature = 27.5,
                        WeatherCode = 61
                    },
                    Daily = new OpenMeteoDaily
                    {
                        Temperature2mMax = new List<double> { 30 },
                        Temperature2mMin = new List<double> { 15 },
                        PrecipitationProbabilityMax = new List<double> { 70 }
                    }
                });

            var result = await CrearReporte(openMeteo: openMeteo.Object)
                .GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var clima = result.Data!.AnalisisClimatico;
            Assert.Equal(25.5m, clima.TempPromedio);
            Assert.Equal(60m, clima.HumedadRelativa);
            Assert.Equal(27.5m, clima.SensacionTermica);
            Assert.Equal("Lluvia ligera", clima.DescripcionClima);
            Assert.Equal("ph-cloud-rain", clima.IconoClima);
            Assert.Equal(30m, clima.TempMaxima);
            Assert.Equal(15m, clima.TempMinima);
            Assert.Equal(70m, clima.ProbabilidadLluvia);
            Assert.Equal("Normal", clima.BalanceHidrico);
        }

        [Theory]
        [InlineData(0, "Cielo despejado", "ph-sun")]
        [InlineData(3, "Nublado", "ph-cloud")]
        [InlineData(45, "Niebla", "ph-cloud-fog")]
        [InlineData(51, "Llovizna ligera", "ph-cloud-drizzle")]
        [InlineData(71, "Nevada ligera", "ph-snowflake")]
        [InlineData(80, "Chubascos ligeros", "ph-cloud-showers-heavy")]
        [InlineData(85, "Chubascos de nieve ligeros", "ph-snowflake")]
        [InlineData(95, "Tormenta eléctrica", "ph-cloud-lightning")]
        [InlineData(123, "Condición no disponible", "ph-question")]
        public async Task GetReporteCampoIntegralAsync_CodigoWmo_MapeaDescripcionEIcono(
            int codigoWmo,
            string descripcionEsperada,
            string iconoEsperado)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(o => o.ObtenerPronosticoAsync(It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OpenMeteoResponse
                {
                    Current = new OpenMeteoCurrent { WeatherCode = codigoWmo }
                });

            var result = await CrearReporte(openMeteo: openMeteo.Object)
                .GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(descripcionEsperada, result.Data!.AnalisisClimatico.DescripcionClima);
            Assert.Equal(iconoEsperado, result.Data.AnalisisClimatico.IconoClima);
        }

        [Theory]
        [InlineData(10, 0.33, "Regular", 50, "Medio")]
        [InlineData(45, 0.65, "Bueno", 70, "Bajo")]
        [InlineData(100, 0.75, "Excelente", 90, "Bajo")]
        [InlineData(160, 0.3, "Regular", 50, "Medio")]
        [InlineData(0, 0.2, "Crítico", 25, "Alto")]
        public async Task GetReporteCampoIntegralAsync_DiasDesdeSiembra_CalculaNdviEstadoYSalud(
            int diasDesdeSiembra,
            double ndviEsperado,
            string estadoEsperado,
            int scoreEsperado,
            string riesgoEsperado)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra, IdMoneda = 1,
                Fecha = ahora.AddDays(-diasDesdeSiembra), Superficie = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var resumen = result.Data!.ResumenEjecutivo;
            Assert.Equal(Math.Round((decimal)ndviEsperado, 2), resumen.NDVIPromedio);
            Assert.Equal(estadoEsperado, resumen.EstadoGeneral);
            Assert.Equal(scoreEsperado, resumen.ScoreSaludCultivo);
            Assert.Equal(riesgoEsperado, resumen.RiesgoActual);
            Assert.Equal(scoreEsperado, resumen.ScoreRiesgo);
            if (estadoEsperado == "Crítico")
                Assert.Contains(result.Data.Alertas, a => a.Tipo == "NDVI crítico");
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_RendimientoEntre2Y3Punto5_CalculaScoreProductividad60()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora, conSiembraYCosecha: false);
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-5), Rendimiento = 3m, SuperficieCosechada = 10m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(60, result.Data!.ResumenEjecutivo.ScoreProductividad);
        }

        [Theory]
        [InlineData(80, 90)]
        [InlineData(50, 70)]
        [InlineData(30, 50)]
        [InlineData(15, 30)]
        [InlineData(5, 15)]
        public async Task GetReporteCampoIntegralAsync_LluviaReciente_CalculaScoreHidricoActivo(
            decimal milimetros,
            int scoreEsperado)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                Fecha = ahora, Milimetros = milimetros, TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual, Confirmado = true,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(scoreEsperado, result.Data!.ResumenEjecutivo.ScoreHidrico);
            Assert.Equal("Hoy", result.Data.ResumenEjecutivo.UltimaLluvia);
        }

        [Theory]
        [InlineData(400, 90)]
        [InlineData(250, 70)]
        [InlineData(150, 50)]
        [InlineData(80, 30)]
        [InlineData(40, 15)]
        public async Task GetReporteCampoIntegralAsync_LluviaCampaniaHistorica_CalculaScoreHidrico(
            decimal milimetros,
            int scoreEsperado)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Campaña Histórica", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddDays(-200), FechaFin = ahora.AddDays(-30),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1, Nombre = "Campo 1", IdLicencia = 1, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                Fecha = ahora.AddDays(-190), Milimetros = milimetros, TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual, Confirmado = true,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(scoreEsperado, result.Data!.ResumenEjecutivo.ScoreHidrico);
            Assert.True(result.Data.AnalisisClimatico.EsHistorico);
            Assert.Equal(milimetros, result.Data.AnalisisClimatico.LluviaAcumulada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConLluviaMayorA100_GeneraAlertaExcesoHidrico()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                Fecha = ahora, Milimetros = 120m, TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual, Confirmado = true,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(120m, result.Data!.AnalisisClimatico.LluviaAcumulada);
            Assert.Equal("Exceso hídrico", result.Data.AnalisisClimatico.BalanceHidrico);
            Assert.Equal("Alto", result.Data.AnalisisClimatico.EstresHidrico);
            Assert.Equal(90, result.Data.ResumenEjecutivo.ScoreHidrico);
            Assert.Contains(result.Data.Alertas, a => a.Tipo == "Exceso hídrico");
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConRendimientoBajoVsHistorico_GeneraAlertaBajoRendimiento()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Campaña 1", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, Nombre = "Campaña 2", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-14), FechaFin = ahora.AddMonths(-6),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1, IdCampo = 1,
                SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-14), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-10), Rendimiento = 2m, SuperficieCosechada = 10m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha, IdMoneda = 1,
                Fecha = ahora.AddDays(-200), Rendimiento = 10m, SuperficieCosechada = 10m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.RendimientoCosecha.Historico.Count);
            Assert.Contains(result.Data.Alertas, a => a.Tipo == "Bajo rendimiento");
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConSueloEnRangosOptimos_InterpretaParametrosSinRecomendaciones()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo, IdMoneda = 1,
                Fecha = ahora.AddDays(-20),
                PH = 6.5m, MateriaOrganica = 3m, Nitrogeno = 20m, Fosforo = 15m,
                Potasio = 0.5m, ConductividadElectrica = 1m, CIC = 20m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var suelo = result.Data!.AnalisisSuelo;
            Assert.Equal("Óptimo", suelo.PH!.Interpretacion);
            Assert.Equal("Óptimo", suelo.PH.Nivel);
            Assert.Equal("Medio", suelo.MateriaOrganica!.Interpretacion);
            Assert.Equal("Medio", suelo.MateriaOrganica.Nivel);
            Assert.Equal("Óptimo", suelo.Nitrogeno!.Interpretacion);
            Assert.Equal("Óptimo", suelo.Nitrogeno.Nivel);
            Assert.Equal("Óptimo", suelo.Fosforo!.Interpretacion);
            Assert.Equal("Óptimo", suelo.Fosforo.Nivel);
            Assert.Equal("Óptimo", suelo.Potasio!.Interpretacion);
            Assert.Equal("Óptimo", suelo.Potasio.Nivel);
            Assert.Equal("Normal", suelo.ConductividadElectrica!.Interpretacion);
            Assert.Equal("Óptimo", suelo.ConductividadElectrica.Nivel);
            Assert.Equal("Media", suelo.CIC!.Interpretacion);
            Assert.Equal("Medio", suelo.CIC.Nivel);
            Assert.Empty(suelo.Recomendaciones);
            Assert.DoesNotContain(result.Data.Alertas, a => a.Tipo.StartsWith("Suelo") || a.Tipo.StartsWith("Deficiencia"));
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConSueloAlto_InterpretaParametrosAltos()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo, IdMoneda = 1,
                Fecha = ahora.AddDays(-20),
                PH = 8m, MateriaOrganica = 6m, Nitrogeno = 40m, Fosforo = 25m,
                Potasio = 1m, ConductividadElectrica = 2m, CIC = 30m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var suelo = result.Data!.AnalisisSuelo;
            Assert.Equal("Alcalino", suelo.PH!.Interpretacion);
            Assert.Equal("Alto", suelo.PH.Nivel);
            Assert.Equal("Alto", suelo.MateriaOrganica!.Interpretacion);
            Assert.Equal("Alto", suelo.MateriaOrganica.Nivel);
            Assert.Equal("Alto", suelo.Nitrogeno!.Interpretacion);
            Assert.Equal("Alto", suelo.Nitrogeno.Nivel);
            Assert.Equal("Alto", suelo.Fosforo!.Interpretacion);
            Assert.Equal("Alto", suelo.Fosforo.Nivel);
            Assert.Equal("Alto", suelo.Potasio!.Interpretacion);
            Assert.Equal("Alto", suelo.Potasio.Nivel);
            Assert.Equal("Alta", suelo.ConductividadElectrica!.Interpretacion);
            Assert.Equal("Alto", suelo.ConductividadElectrica.Nivel);
            Assert.Equal("Alta", suelo.CIC!.Interpretacion);
            Assert.Equal("Alto", suelo.CIC.Nivel);
            Assert.Empty(suelo.Recomendaciones);
        }

        private async Task SembrarCosechasBaseRendimientoAsync(DateTime ahora)
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Campaña 1", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo 2", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampo = 2, IdCampania = 1,
                SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maiz", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 7, Nombre = "Cosecha" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdLote = 2, IdCultivo = 2,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_ConFiltrosYOrden_DevuelveSoloCoincidentesOrdenados()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCosechasBaseRendimientoAsync(ahora);
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-10),
                Rendimiento = 5m, SuperficieCosechada = 10m, HumedadGrano = 14m,
                CostoARS = 1000m, CostoUSD = 100m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdLote = 2, IdCicloCultivo = 2, IdCultivo = 2,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-20),
                Rendimiento = 4m, SuperficieCosechada = 8m, HumedadGrano = 15m,
                CostoARS = 800m, CostoUSD = 80m,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var porCampo = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, idCampo: 1);
            Assert.True(porCampo.Success, porCampo.ErrorMessage);
            Assert.Equal(1, Assert.Single(porCampo.Data!.DatosLotes).IdCosecha);

            var porLote = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, idLote: 2);
            Assert.True(porLote.Success, porLote.ErrorMessage);
            Assert.Equal(2, Assert.Single(porLote.Data!.DatosLotes).IdCosecha);

            var porCultivo = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, idCultivo: 2);
            Assert.True(porCultivo.Success, porCultivo.ErrorMessage);
            Assert.Equal(2, Assert.Single(porCultivo.Data!.DatosLotes).IdCosecha);

            var desde = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, fechaDesde: ahora.AddDays(-15));
            Assert.True(desde.Success, desde.ErrorMessage);
            Assert.Equal(1, Assert.Single(desde.Data!.DatosLotes).IdCosecha);

            var hasta = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, fechaHasta: ahora.AddDays(-15));
            Assert.True(hasta.Success, hasta.ErrorMessage);
            Assert.Equal(2, Assert.Single(hasta.Data!.DatosLotes).IdCosecha);

            var porLoteAsc = await ServicioReportes.GetRendimientoCosechaAsync(
                idCampania: 1, ordenarPor: "Lote", ordenDireccion: "asc");
            Assert.True(porLoteAsc.Success, porLoteAsc.ErrorMessage);
            Assert.Equal(1, porLoteAsc.Data!.DatosLotes.First().IdCosecha);

            var porCampoDesc = await ServicioReportes.GetRendimientoCosechaAsync(
                idCampania: 1, ordenarPor: "Campo", ordenDireccion: "desc");
            Assert.True(porCampoDesc.Success, porCampoDesc.ErrorMessage);
            Assert.Equal(2, porCampoDesc.Data!.DatosLotes.First().IdCosecha);
        }

        [Theory]
        [InlineData(6, 2, "Mejora interanual", 200)]
        [InlineData(1, 2, "caída interanual", -50)]
        public async Task GetRendimientoCosechaAsync_DosCampanias_CalculaVariacionYGeneraIndicador(
            int rendimientoActual,
            int rendimientoAnterior,
            string tipoIndicadorEsperado,
            int variacionEsperada)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "2025/26", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, Nombre = "2024/25", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-14), FechaFin = ahora.AddMonths(-6),
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-14), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdCultivo = 1,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-10),
                Rendimiento = rendimientoActual, SuperficieCosechada = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, IdLote = 1, IdCicloCultivo = 2, IdCultivo = 1,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-200),
                Rendimiento = rendimientoAnterior, SuperficieCosechada = 10,
                RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });

            var service = CrearReporte(CrearUsuario(Roles.Administrador, idCampania: null));
            var result = await service.GetRendimientoCosechaAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("2025/26", result.Data!.Kpis.CampaniaActual);
            Assert.Equal("2024/25", result.Data.Kpis.CampaniaAnterior);
            Assert.Equal((decimal)variacionEsperada, result.Data.Kpis.VariacionVsCampaniaAnterior);
            Assert.Contains(result.Data.Indicadores, i => i.Tipo == tipoIndicadorEsperado);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_ConVariosLotesYHumedadAlta_GeneraIndicadoresYEstableceTendencia()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Campaña 1", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            for (int i = 1; i <= 4; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i, Nombre = $"Lote {i}", IdLicencia = 1, IdCampo = 1, IdCampania = 1,
                    SuperficieHectareas = 10, RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new CicloCultivo
                {
                    Id = i, IdLicencia = 1, IdCampania = 1, IdLote = i, IdCultivo = 1,
                    FechaInicio = ahora.AddMonths(-4), RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new Cosecha
                {
                    Id = i, IdLicencia = 1, IdCampania = 1, IdLote = i, IdCicloCultivo = i, IdCultivo = 1,
                    IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-i),
                    Rendimiento = i switch { 1 => (decimal?)10m, 2 => (decimal?)2m, _ => null },
                    SuperficieCosechada = i switch { 1 => (decimal?)5m, 2 => (decimal?)3m, _ => 0m },
                    HumedadGrano = i <= 2 ? 20m : (decimal?)null,
                    CostoARS = i switch { 1 => (decimal?)500m, 2 => (decimal?)300m, _ => 0m },
                    RegistrationDate = ahora, RegistrationUser = TestUserAuth.UserName
                });
            }

            var result = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.Equal(4, reporte.Kpis.TotalLotes);
            Assert.Equal(2, reporte.Kpis.LotesConRendimiento);
            Assert.Equal(8m, reporte.Kpis.SuperficieTotalCosechadaHa);
            Assert.Equal(20m, reporte.Kpis.HumedadPromedio);
            Assert.Equal(100m, reporte.Kpis.CostoPromedioPorHa);
            Assert.Equal(4, reporte.DatosLotes.Count);
            Assert.Equal("estable", Assert.Single(reporte.DatosLotes, d => d.IdCosecha == 3).Tendencia);
            Assert.Contains(reporte.Indicadores, i => i.Tipo == "Humedad elevada");
            Assert.Contains(reporte.Indicadores, i => i.Tipo == "Superficie reducida");
            Assert.Contains(reporte.Indicadores, i => i.Tipo == "Brecha alta entre lotes");
            Assert.Contains(reporte.Indicadores, i => i.Tipo == "Baja cobertura de datos");
            Assert.DoesNotContain(reporte.Indicadores, i => i.Tipo == "Rendimiento superior" || i.Tipo == "Rendimiento inferior");
        }

        [Fact]
        public async Task GetAplicacionesAsync_ConFiltrosYProductos_DevuelveAplicacionesCorrespondientes()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarBaseAplicacionesAsync(ahora);
            await AgregarPulverizacionAsync(
                id: 1, idLote: 1, idCiclo: 1, idCampania: 1, idProducto: 10,
                fecha: ahora.AddDays(-10), costoArs: 100, volumen: 2, costoUsd: 1,
                observacion: new string('x', 80));
            await AgregarPulverizacionAsync(
                id: 2, idLote: 2, idCiclo: 2, idCampania: 1, idProducto: null,
                fecha: ahora.AddDays(-20), costoArs: 50, volumen: 1);
            await AgregarFertilizacionAsync(
                id: 1, idLote: 1, idCiclo: 1, idCampania: 1, idNutriente: 20, idTipoFertilizante: null,
                fecha: ahora.AddDays(-15), costoArs: 200, cantidad: 5);
            await AgregarFertilizacionAsync(
                id: 2, idLote: 1, idCiclo: 1, idCampania: 1, idNutriente: null, idTipoFertilizante: 30,
                fecha: ahora.AddDays(-18), costoArs: 300, cantidad: 4);
            await AgregarFertilizacionAsync(
                id: 3, idLote: 1, idCiclo: 1, idCampania: 2, idNutriente: 20, idTipoFertilizante: null,
                fecha: ahora.AddDays(-12), costoArs: 500, cantidad: 6);

            var campania1 = await ServicioReportes.GetAplicacionesAsync(idCampania: 1);
            Assert.True(campania1.Success, campania1.ErrorMessage);
            Assert.Equal(4, campania1.Data!.Kpis.TotalAplicaciones);
            Assert.Equal(2, campania1.Data.Kpis.TotalPulverizaciones);
            Assert.Equal(2, campania1.Data.Kpis.TotalFertilizaciones);
            var p1 = Assert.Single(campania1.Data.DatosAplicaciones, a => a.IdTipoActividad == 3 && a.Id == 1);
            Assert.Equal("Glifosato", p1.ProductoAplicado);
            Assert.Equal("Agroquímico", p1.TipoProducto);
            Assert.Equal(20m, p1.CantidadTotal);
            Assert.Equal(10m, p1.CostoPorHa);
            Assert.Equal(73, p1.ObservacionCortada!.Length);
            Assert.EndsWith("...", p1.ObservacionCortada);

            var porCampo = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idCampo: 1);
            Assert.True(porCampo.Success, porCampo.ErrorMessage);
            Assert.Equal(3, porCampo.Data!.Kpis.TotalAplicaciones);
            Assert.DoesNotContain(porCampo.Data.DatosAplicaciones, a => a.IdTipoActividad == 3 && a.Id == 2);

            var porLote = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idLote: 2);
            Assert.True(porLote.Success, porLote.ErrorMessage);
            Assert.Equal(2, Assert.Single(porLote.Data!.DatosAplicaciones).Id);

            var porCultivo = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idCultivo: 2);
            Assert.True(porCultivo.Success, porCultivo.ErrorMessage);
            var filaCultivo = Assert.Single(porCultivo.Data!.DatosAplicaciones);
            Assert.Equal(2, filaCultivo.Id);
            Assert.Equal(2, filaCultivo.IdLote);

            var desde = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, fechaDesde: ahora.AddDays(-12));
            Assert.True(desde.Success, desde.ErrorMessage);
            var filaDesde = Assert.Single(desde.Data!.DatosAplicaciones);
            Assert.Equal(3, filaDesde.IdTipoActividad);
            Assert.Equal(1, filaDesde.Id);

            var hasta = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, fechaHasta: ahora.AddDays(-15));
            Assert.True(hasta.Success, hasta.ErrorMessage);
            Assert.Equal(3, hasta.Data!.Kpis.TotalAplicaciones);

            var soloPulv = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idTipoAplicacion: 3);
            Assert.True(soloPulv.Success, soloPulv.ErrorMessage);
            Assert.Equal(2, soloPulv.Data!.Kpis.TotalAplicaciones);
            Assert.All(soloPulv.Data.DatosAplicaciones, a => Assert.Equal(3, a.IdTipoActividad));

            var soloFert = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idTipoAplicacion: 4);
            Assert.True(soloFert.Success, soloFert.ErrorMessage);
            Assert.Equal(2, soloFert.Data!.Kpis.TotalAplicaciones);
            Assert.All(soloFert.Data.DatosAplicaciones, a => Assert.Equal(4, a.IdTipoActividad));

            var prodAgro = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idProducto: 10);
            Assert.True(prodAgro.Success, prodAgro.ErrorMessage);
            var agro = Assert.Single(prodAgro.Data!.DatosAplicaciones);
            Assert.Equal(3, agro.IdTipoActividad);
            Assert.Equal(1, agro.Id);

            var prodNitri = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idProducto: 20);
            Assert.True(prodNitri.Success, prodNitri.ErrorMessage);
            var nutri = Assert.Single(prodNitri.Data!.DatosAplicaciones);
            Assert.Equal(4, nutri.IdTipoActividad);
            Assert.Equal(1, nutri.Id);
            Assert.Equal("Nitrogeno", nutri.ProductoAplicado);
            Assert.Equal("Fertilizante", nutri.TipoProducto);

            var prodTipoFert = await ServicioReportes.GetAplicacionesAsync(idCampania: 1, idProducto: 30);
            Assert.True(prodTipoFert.Success, prodTipoFert.ErrorMessage);
            var tipoFert = Assert.Single(prodTipoFert.Data!.DatosAplicaciones);
            Assert.Equal(4, tipoFert.IdTipoActividad);
            Assert.Equal(2, tipoFert.Id);
            Assert.Equal("Urea", tipoFert.ProductoAplicado);

            var campania2 = await ServicioReportes.GetAplicacionesAsync(idCampania: 2);
            Assert.True(campania2.Success, campania2.ErrorMessage);
            Assert.Single(campania2.Data!.DatosAplicaciones);
            Assert.Equal(3, campania2.Data.DatosAplicaciones[0].Id);
        }

        [Theory]
        [InlineData("TipoActividad", "asc", 4)]
        [InlineData("Lote", "asc", 3)]
        [InlineData("Lote", "desc", 4)]
        [InlineData("Campo", "desc", 4)]
        [InlineData("NoExiste", "desc", 3)]
        public async Task GetAplicacionesAsync_OrdenamientoPorPropiedad_DevuelvePrimeroEsperado(
            string ordenarPor,
            string direccion,
            int tipoActividadEsperado)
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarBaseAplicacionesAsync(ahora);
            await AgregarPulverizacionAsync(
                id: 1, idLote: 1, idCiclo: 1, idCampania: 1, idProducto: 10,
                fecha: ahora.AddDays(-1), costoArs: 100, volumen: 2);
            await AgregarFertilizacionAsync(
                id: 1, idLote: 2, idCiclo: 2, idCampania: 1, idNutriente: 20, idTipoFertilizante: null,
                fecha: ahora.AddDays(-2), costoArs: 200, cantidad: 5);

            var result = await ServicioReportes.GetAplicacionesAsync(
                idCampania: 1, ordenarPor: ordenarPor, ordenDireccion: direccion);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(tipoActividadEsperado, result.Data!.DatosAplicaciones.First().IdTipoActividad);
        }

        [Fact]
        public async Task GetAplicacionesAsync_ConVariasFertilizacionesYCostoAlto_GeneraIndicadores()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarBaseAplicacionesAsync(ahora);
            await AgregarPulverizacionAsync(
                id: 1, idLote: 3, idCiclo: 3, idCampania: 1, idProducto: 10,
                fecha: ahora.AddDays(-1), costoArs: 1000, volumen: 2);
            for (int i = 1; i <= 5; i++)
            {
                await AgregarFertilizacionAsync(
                    id: i, idLote: 1, idCiclo: 1, idCampania: 1, idNutriente: 20, idTipoFertilizante: null,
                    fecha: ahora.AddDays(-i), costoArs: 200000, cantidad: 5);
            }
            await AgregarFertilizacionAsync(
                id: 6, idLote: 2, idCiclo: 2, idCampania: 1, idNutriente: null, idTipoFertilizante: 30,
                fecha: ahora.AddDays(-7), costoArs: 200000, cantidad: 4);

            var result = await ServicioReportes.GetAplicacionesAsync(idCampania: 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(7, result.Data!.Kpis.TotalAplicaciones);
            Assert.Equal(6, result.Data.Kpis.TotalFertilizaciones);
            Assert.Equal(1, result.Data.Kpis.TotalPulverizaciones);
            Assert.Equal(1201000m, result.Data.Kpis.CostoTotalARS);
            Assert.Equal(15m, result.Data.Kpis.SuperficieTotalTratadaHa);
            Assert.Contains(result.Data.Indicadores, i => i.Tipo == "Predominio de fertilizaciones");
            Assert.Contains(result.Data.Indicadores, i => i.Tipo == "Costo elevado");
            Assert.Contains(result.Data.Indicadores, i => i.Tipo == "Lote con alta intensidad");
            Assert.DoesNotContain(result.Data.Indicadores, i => i.Tipo == "Sin superficie registrada");
        }

        [Fact]
        public async Task GetAplicacionesAsync_SinSuperficieEnLotes_GeneraIndicadorSinSuperficie()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarBaseAplicacionesAsync(ahora);
            await AgregarFertilizacionAsync(
                id: 1, idLote: 3, idCiclo: 3, idCampania: 1, idNutriente: 20, idTipoFertilizante: null,
                fecha: ahora.AddDays(-1), costoArs: 100, cantidad: 5);

            var result = await ServicioReportes.GetAplicacionesAsync(idCampania: 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0m, result.Data!.Kpis.SuperficieTotalTratadaHa);
            Assert.Null(result.Data.Kpis.CostoPromedioPorHaARS);
            Assert.Contains(result.Data.Indicadores, i => i.Tipo == "Sin superficie registrada");
        }
    }
}
