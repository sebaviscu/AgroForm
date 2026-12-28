using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ActividadServiceCoberturaExtraTests : ServiceTestBase
    {
        private readonly IActividadService _service;

        public ActividadServiceCoberturaExtraTests()
        {
            _service = GetService<IActividadService>();
        }

        private sealed class LaborNoSoportada : ILabor
        {
            public int Id { get; set; }
            public DateTime? RegistrationDate { get; set; }
            public string? RegistrationUser { get; set; }
            public DateTime? ModificationDate { get; set; }
            public string? ModificationUser { get; set; }
            public DateTime Fecha { get; set; }
            public string Observacion { get; set; } = string.Empty;
            public decimal? Costo { get; set; }
            public decimal? CostoARS { get; set; }
            public decimal? CostoUSD { get; set; }
            public int IdMoneda { get; set; }
            public Moneda Moneda { get; set; } = null!;
            public int IdLote { get; set; }
            public Lote? Lote { get; set; }
            public int IdTipoActividad { get; set; }
            public TipoActividad? TipoActividad { get; set; }
            public Campania? Campania { get; set; }
            public int IdCampania { get; set; }
            public int? IdUsuario { get; set; }
            public int? IdLicencia { get; set; }
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote ajeno",
                IdCampo = 1,
                IdCampania = 2,
                IdLicencia = 2
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 101
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 20,
                IdLicencia = 2,
                IdCampania = 2,
                IdLote = 2,
                IdCultivo = 199
            });
            await AddTestDataAsync(new Cultivo { Id = 101, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 199, Nombre = "Ajeno", IdLicencia = 2 });
            await AddTestDataAsync(new Catalogo
            {
                Id = 201,
                Nombre = "Catálogo propio",
                Tipo = TipoCatalogoEnum.MetodoSiembra,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 299,
                Nombre = "Catálogo ajeno",
                Tipo = TipoCatalogoEnum.MetodoSiembra,
                IdLicencia = 2
            });
            await AddTestDataAsync(new EstadoFenologico
            {
                Id = 301,
                IdCultivo = 101,
                Codigo = "V",
                Nombre = "Vegetativo",
                IdLicencia = 1
            });
            await AddTestDataAsync(new EstadoFenologico
            {
                Id = 399,
                IdCultivo = 199,
                Codigo = "X",
                Nombre = "Ajeno",
                IdLicencia = 2
            });
            await AddTestDataAsync(new TipoActividad
            {
                Id = 1,
                Nombre = "Labor",
                Icono = "l",
                ColorIcono = "#000"
            });
            for (var i = 2; i <= 9; i++)
            {
                await AddTestDataAsync(new TipoActividad
                {
                    Id = i,
                    Nombre = $"Labor {i}",
                    Icono = "l",
                    ColorIcono = "#000"
                });
            }
        }

        private static Siembra CrearSiembra(int idCultivo = 101, int? idMetodoSiembra = 201)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                IdCultivo = idCultivo,
                IdMetodoSiembra = idMetodoSiembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Siembra",
                Superficie = 10
            };

        private static Cosecha CrearCosecha(int idCultivo = 101)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                IdMoneda = 1,
                IdCultivo = idCultivo,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Cosecha"
            };

        private static Acopio CrearAcopio(int idCultivo = 101)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Acopio,
                IdMoneda = 1,
                IdCultivo = idCultivo,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Acopio"
            };

        private static Fertilizacion CrearFertilizacion(
            int? idNutriente = 201,
            int? idTipoFertilizante = 201,
            int? idMetodoAplicacion = 201)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                IdMoneda = 1,
                IdNutriente = idNutriente,
                IdTipoFertilizante = idTipoFertilizante,
                IdMetodoAplicacion = idMetodoAplicacion,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Fertilización"
            };

        private static Pulverizacion CrearPulverizacion(int? idProducto = 201)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                IdMoneda = 1,
                IdProductoAgroquimico = idProducto,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Pulverización"
            };

        private static Monitoreo CrearMonitoreo(int? idTipoMonitoreo = 201, int? idEstadoFenologico = 301)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Monitoreo,
                IdMoneda = 1,
                IdTipoMonitoreo = idTipoMonitoreo,
                IdEstadoFenologico = idEstadoFenologico,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Monitoreo"
            };

        private static Riego CrearRiego(int? idMetodoRiego = 201, int? idFuenteAgua = 201)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Riego,
                IdMoneda = 1,
                IdMetodoRiego = idMetodoRiego,
                IdFuenteAgua = idFuenteAgua,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Riego"
            };

        private static AnalisisSuelo CrearAnalisisSuelo(int? idLaboratorio = 201)
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo,
                IdMoneda = 1,
                IdLaboratorio = idLaboratorio,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Análisis"
            };

        private static OtraLabor CrearOtraLabor()
            => new()
            {
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.OtrasLabores,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Otra"
            };

        private async Task<int> ContarLaboresAsync()
            => await DbContext.Siembras.CountAsync()
               + await DbContext.Cosechas.CountAsync()
               + await DbContext.Acopios.CountAsync()
               + await DbContext.Fertilizaciones.CountAsync()
               + await DbContext.Pulverizaciones.CountAsync()
               + await DbContext.Monitoreos.CountAsync()
               + await DbContext.Riegos.CountAsync()
               + await DbContext.AnalisisSuelos.CountAsync()
               + await DbContext.OtrasLabores.CountAsync();

        [Fact]
        public async Task SaveActividadAsync_TodasLasLaboresValidas_GuardaCadaTablaConLicenciaDelScope()
        {
            await SembrarBaseAsync();
            var labores = new List<ILabor>
            {
                CrearSiembra(),
                CrearCosecha(),
                CrearAcopio(),
                CrearFertilizacion(),
                CrearPulverizacion(),
                CrearMonitoreo(),
                CrearRiego(),
                CrearAnalisisSuelo(),
                CrearOtraLabor()
            };

            var result = await _service.SaveActividadAsync(labores);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data);
            Assert.Equal(9, await ContarLaboresAsync());
            Assert.Equal(1, (await DbContext.Siembras.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Cosechas.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Acopios.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Fertilizaciones.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Pulverizaciones.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Monitoreos.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.Riegos.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.AnalisisSuelos.AsNoTracking().SingleAsync()).IdLicencia);
            Assert.Equal(1, (await DbContext.OtrasLabores.AsNoTracking().SingleAsync()).IdLicencia);
        }

        [Theory]
        [InlineData("siembra-cultivo", "El cultivo no existe o no pertenece a su licencia.")]
        [InlineData("siembra-metodo", "El método de siembra no existe o no pertenece a su licencia.")]
        [InlineData("cosecha-cultivo", "El cultivo no existe o no pertenece a su licencia.")]
        [InlineData("acopio-cultivo", "El cultivo no existe o no pertenece a su licencia.")]
        [InlineData("fertilizacion-nutriente", "El nutriente no existe o no pertenece a su licencia.")]
        [InlineData("fertilizacion-tipo", "El tipo de fertilizante no existe o no pertenece a su licencia.")]
        [InlineData("fertilizacion-metodo", "El método de aplicación no existe o no pertenece a su licencia.")]
        [InlineData("pulverizacion-producto", "El producto agroquímico no existe o no pertenece a su licencia.")]
        [InlineData("monitoreo-tipo", "El tipo de monitoreo no existe o no pertenece a su licencia.")]
        [InlineData("monitoreo-estado", "El estado fenológico no existe o no pertenece a su licencia.")]
        [InlineData("riego-metodo", "El método de riego no existe o no pertenece a su licencia.")]
        [InlineData("riego-fuente", "La fuente de agua no existe o no pertenece a su licencia.")]
        [InlineData("analisis-laboratorio", "El laboratorio no existe o no pertenece a su licencia.")]
        public async Task SaveActividadAsync_ReferenciaDeOtraLicencia_DevuelveValidationErrorSinPersistir(
            string escenario,
            string mensajeEsperado)
        {
            await SembrarBaseAsync();
            ILabor labor = escenario switch
            {
                "siembra-cultivo" => CrearSiembra(idCultivo: 199),
                "siembra-metodo" => CrearSiembra(idMetodoSiembra: 299),
                "cosecha-cultivo" => CrearCosecha(idCultivo: 199),
                "acopio-cultivo" => CrearAcopio(idCultivo: 199),
                "fertilizacion-nutriente" => CrearFertilizacion(idNutriente: 299),
                "fertilizacion-tipo" => CrearFertilizacion(idTipoFertilizante: 299),
                "fertilizacion-metodo" => CrearFertilizacion(idMetodoAplicacion: 299),
                "pulverizacion-producto" => CrearPulverizacion(idProducto: 299),
                "monitoreo-tipo" => CrearMonitoreo(idTipoMonitoreo: 299),
                "monitoreo-estado" => CrearMonitoreo(idEstadoFenologico: 399),
                "riego-metodo" => CrearRiego(idMetodoRiego: 299),
                "riego-fuente" => CrearRiego(idFuenteAgua: 299),
                "analisis-laboratorio" => CrearAnalisisSuelo(idLaboratorio: 299),
                _ => throw new ArgumentOutOfRangeException(nameof(escenario))
            };

            var result = await _service.SaveActividadAsync(new List<ILabor> { labor });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(mensajeEsperado, result.ErrorMessage);
            Assert.Equal(0, await ContarLaboresAsync());
        }

        [Fact]
        public async Task GetLaboresByAsync_PorTipo_DevuelveEntidadEsperadaYCubreTiposSoportados()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            async Task Agregar<T>(T labor) where T : class, ILabor
            {
                labor.Id = 1;
                await AddTestDataAsync(labor);
            }
            await Agregar(CrearSiembra());
            await Agregar(CrearRiego());
            await Agregar(CrearFertilizacion());
            await Agregar(CrearPulverizacion());
            await Agregar(CrearMonitoreo());
            await Agregar(CrearCosecha());
            await Agregar(CrearAnalisisSuelo());
            await Agregar(CrearOtraLabor());
            await Agregar(CrearAcopio());

            Assert.IsType<Siembra>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Siembra));
            Assert.IsType<Riego>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Riego));
            Assert.IsType<Fertilizacion>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Fertilizado));
            Assert.IsType<Pulverizacion>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Pulverizacion));
            Assert.IsType<Monitoreo>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Monitoreo));
            Assert.IsType<Cosecha>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Cosecha));
            Assert.IsType<AnalisisSuelo>(await _service.GetLaboresByAsync(1, TipoActividadEnum.AnalisisSuelo));
            Assert.IsType<OtraLabor>(await _service.GetLaboresByAsync(1, TipoActividadEnum.OtrasLabores));
            Assert.IsType<Acopio>(await _service.GetLaboresByAsync(1, TipoActividadEnum.Acopio));
            Assert.Null(await _service.GetLaboresByAsync(1, (TipoActividadEnum)999));
        }

        [Fact]
        public async Task GetLaboresByAsync_PorTipoConContextoDispuesto_DevuelveNull()
        {
            DbContext.Dispose();

            var resultado = await _service.GetLaboresByAsync(1, TipoActividadEnum.Siembra);

            Assert.Null(resultado);
        }

        [Fact]
        public async Task GetLaboresByAsync_SpSinCampaniaActiva_DevuelveListaVacia()
        {
            var userMock = new Mock<IUserContext>();
            userMock.SetupGet(u => u.IdCampaña).Returns((int?)null);
            userMock.SetupGet(u => u.IdLicencia).Returns(1);
            userMock.SetupGet(u => u.User).Returns(TestUserAuth);
            var service = new ActividadService(
                NullLogger<ActividadService>.Instance,
                userMock.Object,
                GetService<IUnitOfWork>(),
                DbContext,
                GetService<IStockService>());

            var result = await service.GetLaboresByAsync();

            Assert.True(result.Success);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task GetLaboresByAsync_SpEnInMemory_DevuelveDatabaseError()
        {
            var result = await _service.GetLaboresByAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Contains("labores", result.ErrorMessage);
        }

        [Fact]
        public async Task GetSiembrasYAcopiosAsync_SinCampaniaActiva_DevuelvenListaVacia()
        {
            var userMock = new Mock<IUserContext>();
            userMock.SetupGet(u => u.IdCampaña).Returns((int?)null);
            var service = new ActividadService(
                NullLogger<ActividadService>.Instance,
                userMock.Object,
                GetService<IUnitOfWork>(),
                DbContext,
                GetService<IStockService>());

            var siembras = await service.GetSiembrasAsync();
            var acopios = await service.GetAcopiosAsync();

            Assert.True(siembras.Success);
            Assert.Empty(siembras.Data!);
            Assert.True(acopios.Success);
            Assert.Empty(acopios.Data!);
        }

        [Fact]
        public async Task GetSiembrasYAcopiosAsync_ConContextoDispuesto_DevuelvenDatabaseError()
        {
            var service = _service;
            DbContext.Dispose();

            var siembras = await service.GetSiembrasAsync();
            var acopios = await service.GetAcopiosAsync();

            Assert.False(siembras.Success);
            Assert.Equal("DATABASE_ERROR", siembras.ErrorCode);
            Assert.False(acopios.Success);
            Assert.Equal("DATABASE_ERROR", acopios.ErrorCode);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_ConContextoDispuesto_DevuelveListaVacia()
        {
            DbContext.Dispose();

            var result = await _service.GetLaboresByAsyncLegacy();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task UpdateActividadAsync_SinIdONull_DevuelveNotFound()
        {
            var nula = await _service.UpdateActividadAsync(null!);
            var sinId = await _service.UpdateActividadAsync(new Siembra { Id = 0 });

            Assert.False(nula.Success);
            Assert.Equal("NOT_FOUND", nula.ErrorCode);
            Assert.False(sinId.Success);
            Assert.Equal("NOT_FOUND", sinId.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_TipoNoSoportado_DevuelveUnsupportedType()
        {
            var result = await _service.UpdateActividadAsync(new LaborNoSoportada { Id = 1 });

            Assert.False(result.Success);
            Assert.Equal("UNSUPPORTED_TYPE", result.ErrorCode);
            Assert.Contains(nameof(LaborNoSoportada), result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateActividadAsync_CuandoRepositorioDevuelveFalse_DevuelveNotFoundYNoGuarda()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Siembra
            {
                Id = 5,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                IdCultivo = 101,
                IdMetodoSiembra = 201,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Original",
                Superficie = 10
            });

            var uowMock = new Mock<IUnitOfWork>();
            void Delegar<T>() where T : class
                => uowMock.Setup(u => u.Repository<T>()).Returns(new GenericRepository<T>(DbContext));
            Delegar<Lote>();
            Delegar<Campania>();
            Delegar<CicloCultivo>();
            Delegar<Cultivo>();
            Delegar<Catalogo>();
            var siembraRepo = new Mock<IGenericRepository<Siembra>>();
            siembraRepo.Setup(r => r.UpdateAsync(It.IsAny<Siembra>())).ReturnsAsync(false);
            uowMock.Setup(u => u.Repository<Siembra>()).Returns(siembraRepo.Object);

            var service = new ActividadService(
                NullLogger<ActividadService>.Instance,
                GetService<IUserContext>(),
                uowMock.Object,
                DbContext,
                GetService<IStockService>());
            var payload = new Siembra
            {
                Id = 5,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                IdCultivo = 101,
                IdMetodoSiembra = 201,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Cambio",
                Superficie = 20
            };

            var result = await service.UpdateActividadAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var persistida = await DbContext.Siembras.AsNoTracking().SingleAsync(s => s.Id == 5);
            Assert.Equal("Original", persistida.Observacion);
            Assert.Equal(10, persistida.Superficie);
        }
    }
}
