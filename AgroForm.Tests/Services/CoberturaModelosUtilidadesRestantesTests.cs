using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using iText.Kernel.Colors;
using iText.Kernel.Pdf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CoberturaLaborDTOIndiceSatelitalTests
    {
        [Fact]
        public void ObservacionCortada_VaciaCortaYEnElLimite()
        {
            Assert.Equal(string.Empty, new LaborDTO().ObservacionCortada);
            Assert.Equal(string.Empty, new LaborDTO { Observacion = string.Empty }.ObservacionCortada);

            var exacta = new string('a', 70);
            Assert.Equal(exacta, new LaborDTO { Observacion = exacta }.ObservacionCortada);

            var larga = new string('b', 80);
            Assert.Equal(new string('b', 70) + "...", new LaborDTO { Observacion = larga }.ObservacionCortada);
        }

        [Fact]
        public void FechaRelativa_RecorreTodosLosRangos()
        {
            var ahora = TimeHelper.GetArgentinaTime();

            Assert.Equal("(Hace 1 minuto)", new LaborDTO { RegistrationDate = ahora.AddSeconds(-30) }.FechaRelativa);
            Assert.Equal("(Hace unos minutos)", new LaborDTO { RegistrationDate = ahora.AddMinutes(-3) }.FechaRelativa);
            Assert.Equal("(Hace 15 minutos)", new LaborDTO { RegistrationDate = ahora.AddMinutes(-15) }.FechaRelativa);
            Assert.Equal("(Hace 1 hora)", new LaborDTO { RegistrationDate = ahora.AddMinutes(-70) }.FechaRelativa);
            Assert.Equal("(Hace 3 horas)", new LaborDTO { RegistrationDate = ahora.AddHours(-3) }.FechaRelativa);
            Assert.Equal("(Hace 1 día)", new LaborDTO { RegistrationDate = ahora.AddHours(-30) }.FechaRelativa);
            Assert.Equal("(Hace 3 días)", new LaborDTO { RegistrationDate = ahora.AddDays(-3) }.FechaRelativa);

            var fechaVieja = new DateTime(2025, 1, 15, 10, 0, 0);
            Assert.Equal(fechaVieja.ToString("dd/MM/yyyy"),
                new LaborDTO { RegistrationDate = fechaVieja }.FechaRelativa);
            Assert.Equal(default(DateTime).ToString("dd/MM/yyyy"), new LaborDTO().FechaRelativa);
        }

        [Fact]
        public void FiltroTiempo_DistingueTodayWeekOlderYNull()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var dtoHoy = new LaborDTO { RegistrationDate = ahora };
            var filtroHoy = dtoHoy.FiltroTiempo;
            if (TimeHelper.GetArgentinaTime().Date != ahora.Date)
            {
                // Evita el cruce de medianoche entre el setup y el getter.
                ahora = TimeHelper.GetArgentinaTime();
                dtoHoy.RegistrationDate = ahora;
                filtroHoy = dtoHoy.FiltroTiempo;
            }
            Assert.Equal("today", filtroHoy);

            Assert.Equal("week",
                new LaborDTO { RegistrationDate = TimeHelper.GetArgentinaTime().AddDays(-2) }.FiltroTiempo);
            Assert.Equal("older",
                new LaborDTO { RegistrationDate = TimeHelper.GetArgentinaTime().AddDays(-10) }.FiltroTiempo);
            Assert.Equal("older", new LaborDTO().FiltroTiempo);
        }

        [Fact]
        public void ModelosLabor_EsDolar_CalculaSegunMoneda()
        {
            Assert.True(new OtraLabor { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new OtraLabor { Moneda = new Moneda { Id = 1 } }.EsDolar);
            Assert.False(new OtraLabor { Moneda = null! }.EsDolar);

            Assert.True(new Monitoreo { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Monitoreo { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Riego { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Riego { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new AnalisisSuelo { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new AnalisisSuelo { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Cosecha { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Cosecha { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Pulverizacion { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Pulverizacion { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Siembra { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Siembra { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Fertilizacion { Moneda = new Moneda { Id = 2 } }.EsDolar);
            Assert.False(new Fertilizacion { Moneda = new Moneda { Id = 1 } }.EsDolar);

            Assert.True(new Acopio { IdMoneda = 2 }.EsDolar);
            Assert.False(new Acopio { IdMoneda = 1 }.EsDolar);
        }

        [Fact]
        public void ILabor_EsDolarPorDefecto_EsTrue()
        {
            ILabor labor = new LaborMinima();

            Assert.True(labor.EsDolar);
        }

        [Fact]
        public void IndiceSatelital_EviNdreSaviGndvi_SeAsignanYLeen()
        {
            var indice = new IndiceSatelital
            {
                EVI = 0.15m,
                NDRE = 0.25m,
                SAVI = 0.35m,
                GNDVI = 0.45m
            };

            Assert.Equal(0.15m, indice.EVI!.Value);
            Assert.Equal(0.25m, indice.NDRE!.Value);
            Assert.Equal(0.35m, indice.SAVI!.Value);
            Assert.Equal(0.45m, indice.GNDVI!.Value);

            var vacio = new IndiceSatelital();
            Assert.Null(vacio.EVI);
            Assert.Null(vacio.NDRE);
            Assert.Null(vacio.SAVI);
            Assert.Null(vacio.GNDVI);
        }

        private sealed class LaborMinima : ILabor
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
    }

    public class CoberturaIAPreciosTests
    {
        [Fact]
        public void IAPreciosSettings_ClavesVaciasDeModeloSeIgnoran()
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["IA:Precios:   :EntradaUsdPor1K"] = "1",
                    ["IA:Precios:Modelos:   :EntradaUsdPor1K"] = "2",
                    ["IA:Precios:Modelos:ok:EntradaUsdPor1K"] = "3"
                })
                .Build();

            var precios = IAPreciosSettings.From(config);

            Assert.Single(precios.Modelos);
            Assert.DoesNotContain(precios.Modelos.Keys, k => string.IsNullOrWhiteSpace(k));
            Assert.Equal(3m, precios.ParaModelo("ok").EntradaUsdPor1K);
        }
    }

    public class CoberturaReglasExtraccionLaborTests
    {
        [Fact]
        public void ReglasExtraccionLabor_DosCultivos_AgregaAmbiguedad()
        {
            var resultado = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Sembre el lote 3 con soja y maiz 50 kg/ha",
                FechaReferencia = new DateTime(2026, 12, 20),
                Catalogos = new CatalogosIA
                {
                    Lotes = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Lote 3" } },
                    Cultivos = new List<ItemCatalogoIA>
                    {
                        new() { Id = 1, Nombre = "Soja" },
                        new() { Id = 2, Nombre = "Maiz" }
                    }
                }
            });

            Assert.Equal("Siembra", resultado.TipoLabor);
            Assert.Contains(resultado.Ambiguedades!, a => a.Contains("cultivo", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void ReglasExtraccionLabor_CostoSinSignoPesos_ExtraeCosto()
        {
            var resultado = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Pulverice el lote 3 con glifosato 2 l/ha costo 5000",
                FechaReferencia = new DateTime(2026, 12, 20),
                Catalogos = new CatalogosIA
                {
                    Lotes = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Lote 3" } },
                    ProductosAgroquimicos = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Glifosato" } }
                }
            });

            Assert.Equal(5000m, resultado.Costo);
            Assert.False(resultado.EsDolar);
        }

        [Fact]
        public void ReglasExtraccionLabor_LotesNuloYNombreVacio_NoFalla()
        {
            var sinCatalogo = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Hice una labor en el lote 3",
                FechaReferencia = new DateTime(2026, 12, 20),
                Catalogos = new CatalogosIA { Lotes = null! }
            });
            Assert.Equal("OtrasLabores", sinCatalogo.TipoLabor);
            Assert.Equal("3", sinCatalogo.Lote);

            var conNombreVacio = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Hice una labor en el lote 3",
                FechaReferencia = new DateTime(2026, 12, 20),
                Catalogos = new CatalogosIA
                {
                    Lotes = new List<ItemCatalogoIA>
                    {
                        new() { Id = 1, Nombre = "   " },
                        new() { Id = 2, Nombre = "Lote 3" }
                    }
                }
            });
            Assert.Equal("Lote 3", conNombreVacio.Lote);
        }
    }

    public class CoberturaUtilidadServiceRestanteTests
    {
        private static ClaimsPrincipal CrearPrincipal(
            string? rol = "Operador",
            string? licencia = "1",
            string? clienteAsesor = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };
            if (rol != null) claims.Add(new Claim(ClaimTypes.Role, rol));
            if (licencia != null) claims.Add(new Claim("Licencia", licencia));
            if (clienteAsesor != null) claims.Add(new Claim("ClienteAsesor", clienteAsesor));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        [Fact]
        public async Task ValidarSesionAsync_PrincipalNoAutenticado_DevuelveFalse()
        {
            var resultado = await UtilidadService.ValidarSesionAsync(
                new ClaimsPrincipal(),
                new Mock<IUsuarioService>().Object,
                new Mock<ILicenciaService>().Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance);

            Assert.False(resultado);
        }

        [Fact]
        public async Task ValidarSesionAsync_UsuarioNullEnResultadoExitoso_DevuelveFalseYLogueaWarning()
        {
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(null!));
            var logger = new Mock<ILogger>();

            var resultado = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(),
                usuarioService.Object,
                new Mock<ILicenciaService>().Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                logger.Object);

            Assert.False(resultado);
            logger.Verify(l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("no existe")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task ValidarSesionAsync_ClienteAsesorCambiado_DevuelveFalseYLogueaWarning()
        {
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 1,
                    Nombre = "Productor",
                    Rol = Roles.Productor,
                    Activo = true,
                    IdLicencia = 1,
                    IdClienteAsesor = 10
                }));
            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));
            var logger = new Mock<ILogger>();

            var resultado = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(rol: "Productor", licencia: "1", clienteAsesor: "99"),
                usuarioService.Object,
                licenciaService.Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                logger.Object);

            Assert.False(resultado);
            logger.Verify(l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("cliente asignado")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task ValidarSesionAsync_ExcepcionAlLeerUsuario_DevuelveFalseYLogueaError()
        {
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("base caida"));
            var logger = new Mock<ILogger>();

            var resultado = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(),
                usuarioService.Object,
                new Mock<ILicenciaService>().Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                logger.Object);

            Assert.False(resultado);
            logger.Verify(l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("Error al revalidar")),
                It.Is<Exception>(e => e is InvalidOperationException),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }
    }

    public class CoberturaWebPushSenderServiceRestanteTests
    {
        private static IConfiguration Config(params (string Key, string? Value)[] pares)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(pares.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value)))
                .Build();

        [Fact]
        public async Task WebPush_ClavesReceptorInvalidas_DevuelveErrorSinHttp()
        {
            var factory = new Mock<IHttpClientFactory>();
            var servicio = new WebPushSenderService(
                factory.Object,
                Config(
                    ("WebPush:Habilitado", "true"),
                    ("WebPush:PublicKey", "pub"),
                    ("WebPush:PrivateKey", "priv"),
                    ("WebPush:Subject", "mailto:test@test.local")),
                Mock.Of<ILogger<WebPushSenderService>>());

            var resultado = await servicio.EnviarAsync(new SuscripcionPush
            {
                Endpoint = "https://push.test/x",
                P256dh = WebPushSenderService.CodificarBase64Url(new byte[10]),
                Auth = WebPushSenderService.CodificarBase64Url(new byte[16])
            }, "titulo", "mensaje");

            Assert.False(resultado.Exito);
            Assert.False(resultado.Omitido);
            Assert.Contains("no son válidas", resultado.Error);
            factory.Verify(f => f.CreateClient(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void WebPush_Ajustar32_RellenaConCerosALaIzquierda()
        {
            var metodo = typeof(WebPushSenderService).GetMethod(
                "Ajustar32", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            var resultado = (byte[])metodo!.Invoke(null, new object[] { new byte[] { 1, 2, 3, 4 } })!;

            Assert.Equal(32, resultado.Length);
            Assert.All(resultado.Take(28), b => Assert.Equal(0, b));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, resultado.Skip(28).ToArray());
        }

        [Fact]
        public void WebPush_CifrarAes128GcmConPuntoInvalido_LanzaFormatException()
        {
            var asPublic = new byte[65];
            asPublic[0] = 0x04;
            var asPrivate = new byte[32];
            var auth = new byte[] { 1 };

            Assert.Throws<FormatException>(() =>
                WebPushSenderService.CifrarAes128Gcm("payload", new byte[10], auth, asPublic, asPrivate));

            var puntoConPrefijoIncorrecto = new byte[65];
            Assert.Throws<FormatException>(() =>
                WebPushSenderService.CifrarAes128Gcm("payload", puntoConPrefijoIncorrecto, auth, asPublic, asPrivate));
        }
    }

    public class CoberturaOrdenTrabajoPdfWriterRestanteTests
    {
        [Fact]
        public void CrearImagenLogo_DataUriInvalida_DevuelveNull()
        {
            var metodo = typeof(OrdenTrabajoPdfWriter).GetMethod(
                "CrearImagenLogo", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            object? Invocar(string? dataUri)
                => metodo!.Invoke(null, new object?[]
                {
                    new MarcaAsesorPublicaDto { LogoDataUri = dataUri }
                });

            Assert.Null(Invocar("data:image/png;base64"));
            Assert.Null(Invocar("data:image/png;base64,"));
            Assert.Null(Invocar("data:image/png;base64,@@@"));
        }

        [Fact]
        public void CrearFormularioPoligono_EscalaNoFinita_DevuelveNull()
        {
            var metodo = typeof(OrdenTrabajoPdfWriter).GetMethod(
                "CrearFormularioPoligono", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            using var stream = new MemoryStream();
            using var pdf = new PdfDocument(new PdfWriter(stream));
            var puntos = new List<(double Lat, double Lng)>
            {
                (0d, 0d),
                (double.Epsilon, double.Epsilon),
                (0d, double.Epsilon)
            };

            var resultado = metodo!.Invoke(
                null,
                new object[] { puntos, pdf, new DeviceRgb(0, 0, 0) });

            Assert.Null(resultado);
        }
    }

    public class CoberturaClienteAsesorRestriccionesTests : ServiceTestBase
    {
        private ClienteAsesorService CrearServicio()
        {
            var auth = new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = 1,
                IdCampaña = 1,
                IdRol = Roles.Productor,
                IdClienteAsesor = 10,
                UserName = "productor",
                Moneda = Monedas.Peso
            };
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.User).Returns(auth);
            user.SetupGet(u => u.IsAuthenticated).Returns(true);
            user.SetupGet(u => u.IdLicencia).Returns(1);

            return new ClienteAsesorService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ClienteAsesor>>.Instance,
                user.Object);
        }

        [Fact]
        public async Task UpdateAsync_UsuarioAcotado_DevuelveForbidden()
        {
            var resultado = await CrearServicio().UpdateAsync(new ClienteAsesor { Id = 1, Nombre = "Cliente" });

            Assert.False(resultado.Success);
            Assert.Equal("FORBIDDEN", resultado.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_UsuarioAcotado_DevuelveForbidden()
        {
            var resultado = await CrearServicio().DeleteAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("FORBIDDEN", resultado.ErrorCode);
        }

        [Fact]
        public async Task AsignarCampoAsync_UsuarioAcotado_DevuelveForbidden()
        {
            var resultado = await CrearServicio().AsignarCampoAsync(1, 1);

            Assert.False(resultado.Success);
            Assert.Equal("FORBIDDEN", resultado.ErrorCode);
        }

        [Fact]
        public async Task QuitarCampoAsync_UsuarioAcotado_DevuelveForbidden()
        {
            var resultado = await CrearServicio().QuitarCampoAsync(1, 1);

            Assert.False(resultado.Success);
            Assert.Equal("FORBIDDEN", resultado.ErrorCode);
        }
    }

    public class CoberturaCierreCampaniaRestanteTests : Fase2TestBase
    {
        private sealed class UnitOfWorkSaveOverride : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<IUnitOfWork, Task<int>> _save;

            public UnitOfWorkSaveOverride(IUnitOfWork inner, Func<IUnitOfWork, Task<int>> save)
            {
                _inner = inner;
                _save = save;
            }

            public Microsoft.EntityFrameworkCore.DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
            public Task<int> SaveAsync() => _save(_inner);
        }

        private static IPlanLicenciaService PlanOk()
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarPdfCierreCampaniaAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return plan.Object;
        }

        private CierreCampaniaService CrearCierre(IUnitOfWork? unitOfWork = null, IUserContext? user = null)
            => new(
                unitOfWork ?? Uow,
                NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                user ?? Contexto,
                PdfServiceMock.Object,
                PlanOk());

        private static IUserContext CrearUsuario(Roles rol, int? idClienteAsesor, int? idLicencia)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_CuandoFallaBorradoDeReporteAnterior_DevuelveError()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-1)
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = ahora.AddMonths(-1),
                FechaFin = ahora,
                FechaCreacion = ahora
            });
            DbContext.ChangeTracker.Clear();

            var uow = new UnitOfWorkSaveOverride(Uow, async inner =>
            {
                if (inner.Context.ChangeTracker.Entries<ReporteCierreCampania>()
                    .Any(e => e.State == EntityState.Deleted))
                {
                    throw new InvalidOperationException("fallo al borrar reporte");
                }
                return await inner.SaveAsync();
            });

            var resultado = await CrearCierre(uow).GenerarReporteCierreAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            Assert.Contains("No se pudieron eliminar", resultado.ErrorMessage);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_CuandoCreateAsyncFalla_DevuelveError()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-1)
            });
            DbContext.ChangeTracker.Clear();

            var uow = new UnitOfWorkSaveOverride(Uow, async inner =>
            {
                if (inner.Context.ChangeTracker.Entries<ReporteCierreCampania>()
                    .Any(e => e.State == EntityState.Added))
                {
                    return 0;
                }
                return await inner.SaveAsync();
            });

            var resultado = await CrearCierre(uow).GenerarReporteCierreAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo insertar", resultado.ErrorMessage);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_LoteSinCiclos_UsaResumenFallback()
        {
            await SembrarNucleoAsync(crearCiclo: false);
            await AddTestDataAsync(new Cosecha
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Cosecha",
                Rendimiento = 2m,
                SuperficieCosechada = 5m,
                Costo = 100m,
                CostoARS = 100m,
                CostoUSD = 10m
            });
            DbContext.ChangeTracker.Clear();

            var resultado = await CrearCierre().GenerarReporteCierreAsync(1);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var campos = JsonSerializer.Deserialize<List<ResumenCampo>>(resultado.Data!.ResumenPorCampoJson)!;
            var campo = Assert.Single(campos);
            var lote = Assert.Single(campo.Lotes);
            Assert.Equal("Lote 3", lote.NombreLote);
            Assert.Equal(10m, lote.ToneladasProducidas);
            Assert.Equal(1m, lote.RendimientoHa);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PorId_AcotadoConLicenciaDistinta_DevuelveNotFound()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = ahora.AddMonths(-1),
                FechaFin = ahora,
                FechaCreacion = ahora
            });
            DbContext.ChangeTracker.Clear();

            var service = CrearCierre(user: CrearUsuario(Roles.Productor, idClienteAsesor: 10, idLicencia: 2));

            var resultado = await service.GenerarPdfReporteAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
        }
    }

    public class CoberturaCapturaServiceRestanteTests : Fase2TestBase
    {
        [Fact]
        public async Task ConfirmarLaborAsync_TipoLaborInvalido_DevuelveValidacion()
        {
            var service = CrearCapturaService();
            var metodo = typeof(CapturaService).GetMethod(
                "ConfirmarLaborAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            var tarea = (Task<OperationResult<int>>)metodo!.Invoke(service, new object[]
            {
                new CapturaEntrante { Id = 1 },
                new BorradorCapturaDto { Tipo = "Labor", TipoLabor = "invalido" },
                new CatalogoLicenciaSnapshot()
            })!;

            var resultado = await tarea;

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("tipo de labor", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ConfirmarLaborAsync_SinCicloCultivoEnOtrasLabores_DevuelveValidacion()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-ref-sin-ciclo", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "OtrasLabores",
                Lote = "Lote 3",
                Observacion = "Trabajo"
            });
            DbContext.ChangeTracker.Clear();

            var campania = await DbContext.Campanias.AsNoTracking().FirstAsync(c => c.Id == 1);
            var service = CrearCapturaService();
            var metodo = typeof(CapturaService).GetMethod(
                "ConfirmarLaborAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            var tarea = (Task<OperationResult<int>>)metodo!.Invoke(service, new object[]
            {
                new CapturaEntrante { Id = 1 },
                new BorradorCapturaDto { Tipo = "Labor", TipoLabor = "OtrasLabores", Lote = "Lote 3" },
                new CatalogoLicenciaSnapshot { Campania = campania }
            })!;

            var resultado = await tarea;

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("ciclo de cultivo", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }
    }

    public class CoberturaPdfServiceRestanteTests
    {
        [Fact]
        public void ObtenerNombreMes_FormatoInvalidoOCorrupto_DevuelveLaEntrada()
        {
            var metodo = typeof(PdfService).GetMethod(
                "ObtenerNombreMes", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(metodo);
            var service = new PdfService();

            Assert.Equal("x-2026", metodo!.Invoke(service, new object[] { "x-2026" }));
            Assert.Equal("13-2026", metodo.Invoke(service, new object[] { "13-2026" }));
            Assert.Equal("Ene 2026", metodo.Invoke(service, new object[] { "1-2026" }));
        }
    }

    public class CoberturaBackgroundServicesRestanteTests
    {
        private sealed class WhatsAppTestable : WhatsAppWebhookBackgroundService
        {
            public WhatsAppTestable(
                IServiceScopeFactory scopeFactory,
                IConfiguration configuration,
                ILogger<WhatsAppWebhookBackgroundService> logger)
                : base(scopeFactory, configuration, logger)
            {
            }

            public Task EjecutarAsync(CancellationToken cancellationToken)
                => ExecuteAsync(cancellationToken);
        }

        private sealed class AlertasTestable : AlertasBackgroundService
        {
            public AlertasTestable(
                IServiceScopeFactory scopeFactory,
                IConfiguration configuration,
                ILogger<AlertasBackgroundService> logger,
                ITenantScopeAccessor tenantAccessor)
                : base(scopeFactory, configuration, logger, tenantAccessor)
            {
            }

            public Task EjecutarAsync(CancellationToken cancellationToken)
                => ExecuteAsync(cancellationToken);
        }

        [Fact]
        public async Task WhatsAppWebhookBackgroundService_CancelacionDentroDelCiclo_SaleLimpiamente()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<IWhatsAppService>();
            servicio.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .Returns((int _, CancellationToken __) =>
                {
                    cts.Cancel();
                    return Task.FromException<OperationResult<ResultadoWebhookDto>>(
                        new OperationCanceledException());
                });

            var services = new ServiceCollection();
            services.AddSingleton(servicio.Object);
            using var provider = services.BuildServiceProvider();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["WhatsApp:Habilitado"] = "true",
                    ["WhatsApp:WebhookJobSegundos"] = "60"
                })
                .Build();
            var job = new WhatsAppTestable(
                provider.GetRequiredService<IServiceScopeFactory>(),
                config,
                Mock.Of<ILogger<WhatsAppWebhookBackgroundService>>());

            await job.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AlertasBackgroundService_CancelacionEnListadoYZonaInvalida_SaleLimpiamente()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken _) =>
                {
                    cts.Cancel();
                    return Task.FromException<OperationResult<List<int>>>(
                        new OperationCanceledException());
                });

            var services = new ServiceCollection();
            services.AddSingleton(servicio.Object);
            using var provider = services.BuildServiceProvider();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Alertas:Habilitado"] = "true",
                    ["Alertas:CheckMinutos"] = "60",
                    ["Alertas:Timezone"] = "Zona/QueNoExiste"
                })
                .Build();
            var job = new AlertasTestable(
                provider.GetRequiredService<IServiceScopeFactory>(),
                config,
                Mock.Of<ILogger<AlertasBackgroundService>>(),
                new TenantScopeAccessor());

            await job.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
