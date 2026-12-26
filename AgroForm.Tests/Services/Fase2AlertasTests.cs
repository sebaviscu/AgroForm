using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2AlertasTests : ServiceTestBase
    {
        private readonly IUnitOfWork _uow;
        private readonly IUserContext _userContext;
        private readonly Mock<IOpenMeteoService> _openMeteo = new();
        private readonly Mock<IEmailService> _email = new();
        private readonly Mock<IWebPushSenderService> _webPush = new();
        private readonly Mock<IAlertaWhatsAppSender> _whatsApp = new();

        public Fase2AlertasTests()
        {
            _uow = GetService<IUnitOfWork>();
            _userContext = GetService<IUserContext>();
            _whatsApp.Setup(s => s.EnviarAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = true, StatusCode = 201 });
        }

        // ============================================================
        // Helpers
        // ============================================================

        private AlertasService CrearServicio(
            IOpenMeteoService? openMeteo = null,
            IEmailService? email = null,
            IWebPushSenderService? push = null,
            IAlertaWhatsAppSender? whatsApp = null,
            IUserContext? userContext = null,
            IConfiguration? configuration = null)
            => new(
                _uow,
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                userContext ?? _userContext,
                TenantAccessor,
                openMeteo ?? _openMeteo.Object,
                email ?? _email.Object,
                push ?? _webPush.Object,
                whatsApp ?? _whatsApp.Object,
                configuration ?? new ConfigurationBuilder().Build());

        private async Task SembrarPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 10,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 30,
                CupoIAMes = 30,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 11,
                Codigo = PlanLicencia.CodigoGratuito,
                Nombre = "Gratuito",
                PermiteWhatsApp = false,
                CupoWhatsAppMes = 0,
                CupoIAMes = 0,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 12,
                Codigo = "SinCupo",
                Nombre = "Sin cupo",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 0,
                CupoIAMes = 0,
                Activo = true
            });
        }

        private async Task SembrarBaseAsync(bool conCoordenadas = true, int? idPlan = null)
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = idPlan ?? 11,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                IdPlan = 11,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campo Norte",
                Latitud = conCoordenadas ? -34.6 : null,
                Longitud = conCoordenadas ? -58.4 : null
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Campo Ajeno",
                Latitud = -31.4,
                Longitud = -64.2
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Nombre = "Lote 1"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                IdLicencia = 2,
                IdCampo = 2,
                IdCampania = 2,
                Nombre = "Lote Ajeno"
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Uno",
                Email = "admin@test.local",
                PhoneNumber = "+5491111111111",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new VinculoWhatsApp
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                TelefonoNormalizado = "+5491111111111",
                Estado = EstadoVinculoWhatsApp.Verificado,
                Activo = true,
                FechaVerificacion = new DateTime(2026, 1, 1, 8, 0, 0)
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Operador",
                Email = "op@test.local",
                PhoneNumber = "+5491122222222",
                Rol = Roles.Operador,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 3,
                IdLicencia = 2,
                Nombre = "Ajeno",
                Email = "ajeno@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Producto Ajeno",
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito Central",
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Depósito Ajeno",
                Activo = true
            });
        }

        private async Task SembrarReglaAsync(
            int id,
            TipoAlerta tipo,
            string parametrosJson,
            string canales = "app",
            int? idCampo = 1,
            int? idLote = null,
            int idCreador = 1,
            bool activa = true,
            int idLicencia = 1)
        {
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampo = idCampo,
                IdLote = idLote,
                Tipo = tipo,
                ParametrosJson = parametrosJson,
                Canales = canales,
                IdUsuarioCreador = idCreador,
                Activa = activa,
                Descripcion = $"Regla {id}"
            });
        }

        private static OpenMeteoResponse Pronostico(
            DateTime[] dias,
            double[]? tmin = null,
            double[]? precip = null,
            double[]? prob = null,
            double[]? viento = null,
            OpenMeteoHourly? hourly = null)
            => new()
            {
                Daily = new OpenMeteoDaily
                {
                    Time = dias.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList(),
                    Temperature2mMin = tmin?.ToList(),
                    PrecipitationSum = precip?.ToList(),
                    PrecipitationProbabilityMax = prob?.ToList(),
                    WindSpeed10mMax = viento?.ToList()
                },
                Hourly = hourly
            };

        private static OpenMeteoHourly Horario(DateTime dia, double temp, double rh)
            => new()
            {
                Time = new List<string> { dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T12:00" },
                Temperature2m = new List<double?> { temp },
                RelativeHumidity2m = new List<double?> { rh }
            };

        private async Task<List<AlertaEnviada>> AlertasAsync()
        {
            DbContext.ChangeTracker.Clear();
            return await DbContext.Set<AlertaEnviada>().Where(a => a.IdLicencia == 1).OrderBy(a => a.Id).ToListAsync();
        }

        // ============================================================
        // Reglas: validación y CRUD
        // ============================================================

        [Fact]
        public async Task CrearRegla_HeladaValida_CompletaCreadorLicenciaYNormalizaCanales()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Descripcion = "  Helada lote  ",
                Tipo = TipoAlerta.Helada,
                IdLote = 1,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = " App , EMAIL,app "
            });

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.IdUsuarioCreador);
            Assert.Equal(1, result.Data.IdCampo); // derivado del lote
            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Set<ReglaAlerta>().FirstAsync(r => r.Id == result.Data.Id);
            Assert.Equal(1, guardada.IdLicencia);
            Assert.Equal("app,email", result.Data.Canales);
            Assert.Equal("Helada lote", result.Data.Descripcion);
            Assert.True(result.Data.Activa);
            Assert.NotNull(result.Data.FechaAlta);
        }

        [Fact]
        public async Task CrearRegla_RequestNuloOTipoInvalido_RetornaValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var nula = await servicio.CrearReglaAsync(null);
            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);

            var tipo = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = (TipoAlerta)99,
                ParametrosJson = "{}",
                Canales = "app"
            });
            Assert.False(tipo.Success);
            Assert.Equal("VALIDATION_ERROR", tipo.ErrorCode);
        }

        [Fact]
        public async Task CrearRegla_DescripcionLarga_RetornaValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Descripcion = new string('x', 301),
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearRegla_CampoLoteInvalidosOAjenos_RetornaNotFoundOValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var campoCero = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                IdCampo = 0,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.Equal("VALIDATION_ERROR", campoCero.ErrorCode);

            var loteCero = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                IdLote = -1,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.Equal("VALIDATION_ERROR", loteCero.ErrorCode);

            var campoAjeno = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                IdCampo = 2,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.Equal("NOT_FOUND", campoAjeno.ErrorCode);

            var loteAjeno = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                IdLote = 2,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.Equal("NOT_FOUND", loteAjeno.ErrorCode);

            // Lote de licencia 1 pero no corresponde al campo 2? Sembramos otro campo en licencia 1.
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = 1, Nombre = "Campo Sur" });
            var loteNoPertenece = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                IdCampo = 3,
                IdLote = 1,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.Equal("VALIDATION_ERROR", loteNoPertenece.ErrorCode);
        }

        [Theory]
        [InlineData(TipoAlerta.Helada, "")]
        [InlineData(TipoAlerta.Helada, "no-es-json")]
        [InlineData(TipoAlerta.Helada, "[]")]
        [InlineData(TipoAlerta.Helada, "{}")]
        [InlineData(TipoAlerta.Helada, "{\"TemperaturaMinimaC\":51}")]
        [InlineData(TipoAlerta.Helada, "{\"TemperaturaMinimaC\":\"-2\"}")]
        [InlineData(TipoAlerta.Helada, "{\"TemperaturaMinimaC\":-2,\"Otro\":1}")]
        [InlineData(TipoAlerta.Lluvia, "{}")]
        [InlineData(TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":501}")]
        [InlineData(TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":101}")]
        [InlineData(TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":-1}")]
        [InlineData(TipoAlerta.VentanaAplicacion, "{\"VientoMaxKmH\":10,\"DeltaTMin\":5,\"DeltaTMax\":3,\"LluviaMaxMm\":1}")]
        [InlineData(TipoAlerta.VentanaAplicacion, "{\"VientoMaxKmH\":201,\"DeltaTMin\":0,\"DeltaTMax\":3,\"LluviaMaxMm\":1}")]
        [InlineData(TipoAlerta.VentanaAplicacion, "{\"VientoMaxKmH\":10,\"DeltaTMin\":0,\"DeltaTMax\":3}")]
        [InlineData(TipoAlerta.Recordatorio, "{\"FechaHora\":\"no\"}")]
        [InlineData(TipoAlerta.Recordatorio, "{\"FechaHora\":\"2026-12-31T09:00\"}")]
        [InlineData(TipoAlerta.Recordatorio, "{\"FechaHora\":\"2026-12-31T09:00\",\"Mensaje\":\"   \"}")]
        [InlineData(TipoAlerta.StockMinimo, "{}")]
        [InlineData(TipoAlerta.StockMinimo, "{\"IdProducto\":0,\"Umbral\":1}")]
        [InlineData(TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":-1}")]
        [InlineData(TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":1,\"IdDeposito\":0}")]
        public async Task CrearRegla_ParametrosInvalidos_RetornaValidacion(TipoAlerta tipo, string json)
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = tipo,
                ParametrosJson = json,
                Canales = "app"
            });
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ParsearParametros_ClaveDuplicadaJson_EsRechazada()
        {
            var result = AlertasService.ParsearParametros(TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0,\"temperaturaminimac\":1}");
            Assert.False(result.Success);
        }

        [Fact]
        public async Task CrearRegla_LluviaVentanaRecordatorioStockValidos_GuardanCorrectamente()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var casos = new[]
            {
                (TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":20}"),
                (TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":70}"),
                (TipoAlerta.VentanaAplicacion, "{\"VientoMaxKmH\":15,\"DeltaTMin\":2,\"DeltaTMax\":8,\"LluviaMaxMm\":0.5}"),
                (TipoAlerta.Recordatorio, "{\"FechaHora\":\"2026-12-31T09:00\",\"Mensaje\":\"Revisar lote\"}"),
                (TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":10,\"IdDeposito\":1}")
            };

            foreach (var (tipo, json) in casos)
            {
                var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
                {
                    Tipo = tipo,
                    ParametrosJson = json,
                    Canales = "app"
                });
                Assert.True(result.Success, $"{tipo}: {result.ErrorMessage}");
            }
        }

        [Fact]
        public async Task CrearRegla_StockProductoODepositoAjeno_RetornaNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var prod = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.StockMinimo,
                ParametrosJson = "{\"IdProducto\":2,\"Umbral\":1}",
                Canales = "app"
            });
            Assert.Equal("NOT_FOUND", prod.ErrorCode);

            var dep = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.StockMinimo,
                ParametrosJson = "{\"IdProducto\":1,\"Umbral\":1,\"IdDeposito\":2}",
                Canales = "app"
            });
            Assert.Equal("NOT_FOUND", dep.ErrorCode);
        }

        [Theory]
        [InlineData("")]
        [InlineData("app,foo")]
        [InlineData("   ")]
        public async Task CrearRegla_CanalesInvalidos_RetornaValidacion(string canales)
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = canales
            });
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearRegla_CanalesLargos_RetornaValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = new string('a', 101)
            });
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearRegla_WhatsApp_RequierePlanYCupo()
        {
            await SembrarBaseAsync(idPlan: 11);
            var servicio = CrearServicio();
            var gratis = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app,whatsapp"
            });
            Assert.False(gratis.Success);
            Assert.Equal("VALIDATION_ERROR", gratis.ErrorCode);

            // Licencia con plan sin cupo (0).
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Sin cupo", Activo = true, IdPlan = 12 });
            var userSinCupo = new Mock<IUserContext>();
            userSinCupo.SetupGet(u => u.IdLicencia).Returns(3);
            userSinCupo.SetupGet(u => u.IdUsuario).Returns(1);
            userSinCupo.SetupGet(u => u.UserName).Returns("testuser");
            userSinCupo.SetupGet(u => u.IsSuperAdmin).Returns(false);
            using (TenantAccessor.BeginScope(new TenantScope(3, 1, 1, "testuser", false)))
            {
                // Ajustamos Default para que el query filter y write guard apunten a la licencia 3.
                var anterior = TenantAccessor.Default;
                TenantAccessor.Default = new TenantScope(3, 1, 1, "testuser", false);
                try
                {
                    var servicio3 = CrearServicio(userContext: userSinCupo.Object);
                    var sinCupo = await servicio3.CrearReglaAsync(new ReglaAlertaRequest
                    {
                        Tipo = TipoAlerta.Helada,
                        ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                        Canales = "whatsapp"
                    });
                    Assert.False(sinCupo.Success);
                    Assert.Equal("VALIDATION_ERROR", sinCupo.ErrorCode);
                }
                finally
                {
                    TenantAccessor.Default = anterior;
                }
            }

            // Premium con cupo: permitido.
            var premium = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Lluvia,
                ParametrosJson = "{\"LluviaAcumuladaMm\":10}",
                Canales = "app,whatsapp"
            });
            Assert.False(premium.Success); // licencia 1 sigue en plan gratuito

            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "Premium", Activo = true, IdPlan = 10 });
            var userPremium = new Mock<IUserContext>();
            userPremium.SetupGet(u => u.IdLicencia).Returns(4);
            userPremium.SetupGet(u => u.IdUsuario).Returns(1);
            userPremium.SetupGet(u => u.UserName).Returns("testuser");
            userPremium.SetupGet(u => u.IsSuperAdmin).Returns(false);
            var anterior2 = TenantAccessor.Default;
            TenantAccessor.Default = new TenantScope(4, 1, 1, "testuser", false);
            var servicio4 = CrearServicio(userContext: userPremium.Object);
            var ok = await servicio4.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Lluvia,
                ParametrosJson = "{\"LluviaAcumuladaMm\":10}",
                Canales = "app,whatsapp"
            });
            TenantAccessor.Default = anterior2;
            Assert.True(ok.Success, ok.ErrorMessage);
        }

        [Fact]
        public async Task CrearRegla_SinLicenciaEnContexto_RetornaValidacion()
        {
            await SembrarBaseAsync();
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            var servicio = CrearServicio(userContext: user.Object);
            var result = await servicio.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ActualizarYEliminarRegla_ValidaExistenciaLicenciaYCreador()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app", idCreador: 2);
            await SembrarReglaAsync(10, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app", idLicencia: 2, idCampo: 2, idCreador: 3);
            var servicio = CrearServicio();

            var listado = await servicio.ListarReglasAsync();
            Assert.True(listado.Success);
            Assert.Single(listado.Data!);
            Assert.Equal(1, listado.Data![0].Id);

            var ajena = await servicio.ObtenerReglaAsync(10);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var noExiste = await servicio.ActualizarReglaAsync(99, new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":1}",
                Canales = "app"
            });
            Assert.Equal("NOT_FOUND", noExiste.ErrorCode);

            var mismatch = await servicio.ActualizarReglaAsync(1, new ReglaAlertaRequest
            {
                Id = 2,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":1}",
                Canales = "app"
            });
            Assert.Equal("VALIDATION_ERROR", mismatch.ErrorCode);

            var invalida = await servicio.ActualizarReglaAsync(1, new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{}",
                Canales = "app"
            });
            Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);

            var ok = await servicio.ActualizarReglaAsync(1, new ReglaAlertaRequest
            {
                Id = 1,
                Descripcion = "Actualizada",
                Tipo = TipoAlerta.Lluvia,
                ParametrosJson = "{\"LluviaAcumuladaMm\":15}",
                Canales = "email,push",
                Activa = false,
                IdCampo = 1
            });
            Assert.True(ok.Success);
            Assert.Equal(2, ok.Data!.IdUsuarioCreador); // no cambia el creador
            Assert.Equal("email,push", ok.Data.Canales);
            Assert.False(ok.Data.Activa);

            var eliminarAjena = await servicio.EliminarReglaAsync(10);
            Assert.Equal("NOT_FOUND", eliminarAjena.ErrorCode);
            var eliminarInvalida = await servicio.EliminarReglaAsync(0);
            Assert.Equal("VALIDATION_ERROR", eliminarInvalida.ErrorCode);
            var eliminarOk = await servicio.EliminarReglaAsync(1);
            Assert.True(eliminarOk.Success);
            var yaNo = await servicio.ObtenerReglaAsync(1);
            Assert.Equal("NOT_FOUND", yaNo.ErrorCode);
        }

        [Fact]
        public async Task CreateUpdateValidateDeleteGenericos_DeleganEnLogicaValidada()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var invalido = await servicio.ValidateAsync(new ReglaAlerta { Tipo = TipoAlerta.Helada, ParametrosJson = "{}", Canales = "app" });
            Assert.False(invalido.Success);

            var creado = await servicio.CreateAsync(new ReglaAlerta
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app",
                Descripcion = "gen"
            });
            Assert.True(creado.Success);
            Assert.Equal(1, creado.Data!.IdUsuarioCreador);

            creado.Data.ParametrosJson = "{\"TemperaturaMinimaC\":-1}";
            var actualizado = await servicio.UpdateAsync(creado.Data);
            Assert.True(actualizado.Success);

            var nulo = await servicio.UpdateAsync(null!);
            Assert.False(nulo.Success);

            var borrado = await servicio.DeleteAsync(creado.Data.Id);
            Assert.True(borrado.Success);
        }

        // ============================================================
        // Preferencias e historial
        // ============================================================

        [Fact]
        public async Task Preferencias_GuardarListarYValidar()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var invalida = await servicio.GuardarPreferenciaAsync(null);
            Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);

            var canalMalo = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest { Canal = "sms" });
            Assert.Equal("VALIDATION_ERROR", canalMalo.ErrorCode);

            var horasParciales = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest { Canal = "email", HoraSilencioDesde = 22 });
            Assert.Equal("VALIDATION_ERROR", horasParciales.ErrorCode);

            var horasInvalidas = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = "email",
                HoraSilencioDesde = 24,
                HoraSilencioHasta = 7
            });
            Assert.Equal("VALIDATION_ERROR", horasInvalidas.ErrorCode);

            var creada = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = " Email ",
                Activo = false,
                HoraSilencioDesde = 22,
                HoraSilencioHasta = 7
            });
            Assert.True(creada.Success);
            Assert.Equal("email", creada.Data!.Canal);
            Assert.False(creada.Data.Activo);

            var actualizada = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = "email",
                Activo = true,
                HoraSilencioDesde = 23,
                HoraSilencioHasta = 6
            });
            Assert.True(actualizada.Success);
            Assert.Equal(creada.Data.Id, actualizada.Data!.Id);

            await AddTestDataAsync(new PreferenciaAlertaUsuario
            {
                Id = 50,
                IdLicencia = 1,
                IdUsuario = 2,
                Canal = "app",
                Activo = false
            });

            var lista = await servicio.ListarPreferenciasAsync();
            Assert.True(lista.Success);
            var pref = Assert.Single(lista.Data!);
            Assert.Equal("email", pref.Canal);
        }

        [Fact]
        public async Task Historial_FiltraOrdenaTopeYAislaPorLicencia()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new AlertaEnviada
            {
                Id = 1,
                IdLicencia = 1,
                IdRegla = 1,
                Tipo = TipoAlerta.Helada,
                ClaveDedupe = "a",
                Canal = "app",
                Estado = EstadoAlertaEnviada.Enviada,
                Mensaje = "uno"
            });
            await AddTestDataAsync(new AlertaEnviada
            {
                Id = 2,
                IdLicencia = 1,
                IdRegla = 2,
                Tipo = TipoAlerta.Lluvia,
                ClaveDedupe = "b",
                Canal = "email",
                Estado = EstadoAlertaEnviada.Error,
                Error = "falla"
            });
            await AddTestDataAsync(new AlertaEnviada
            {
                Id = 3,
                IdLicencia = 2,
                IdRegla = 3,
                Tipo = TipoAlerta.Helada,
                ClaveDedupe = "c",
                Canal = "app",
                Estado = EstadoAlertaEnviada.Enviada,
                Mensaje = "ajena"
            });

            var servicio = CrearServicio();
            var todas = await servicio.ListarHistorialAsync();
            Assert.True(todas.Success);
            Assert.Equal(2, todas.Data!.Count);
            Assert.Equal(2, todas.Data![0].Id);
            Assert.Equal(2, todas.Data[0].IdRegla);

            var filtrada = await servicio.ListarHistorialAsync(1, 0);
            var una = Assert.Single(filtrada.Data!);
            Assert.Equal(1, una.Id);
        }

        [Fact]
        public async Task Opciones_DevuelveSoloDatosDeLaLicencia()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var result = await servicio.ObtenerOpcionesAsync();
            Assert.True(result.Success);
            Assert.Single(result.Data!.Campos);
            Assert.Equal("Campo Norte", result.Data.Campos[0].Nombre);
            Assert.Single(result.Data.Lotes);
            Assert.Single(result.Data.Productos);
            Assert.Single(result.Data.Depositos);
        }

        // ============================================================
        // Evaluación: helada / lluvia / ventana / recordatorio / stock
        // ============================================================

        [Fact]
        public async Task Evaluacion_HeladaDisparaCanalesUnaSolaVezYDedupe()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app,email,push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = "https://push.test/sub-1",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/sub-1"),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -2.5 }));

            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.ReglasEvaluadas);
            Assert.Equal(1, result.Data.EventosDetectados);
            Assert.Equal(3, result.Data.AlertasEnviadas);
            Assert.Equal(0, result.Data.Duplicadas);

            var alertas = await AlertasAsync();
            Assert.Equal(3, alertas.Count);
            Assert.All(alertas, a => Assert.Equal(EstadoAlertaEnviada.Enviada, a.Estado));
            Assert.All(alertas, a => Assert.Contains("helada", a.ClaveDedupe));
            Assert.Contains(alertas, a => a.Canal == "app" && a.IdNotificacion.HasValue);
            Assert.Contains(alertas, a => a.Canal == "email");
            Assert.Contains(alertas, a => a.Canal == "push");

            var notificacion = await DbContext.Set<Notificacion>().FirstAsync(n => n.IdLicencia == 1);
            Assert.Equal(TipoNotificacion.Alerta, notificacion.Tipo);
            Assert.Equal(1, notificacion.IdUsuario);
            Assert.Contains("Helada prevista", notificacion.Mensaje);
            Assert.Contains("Campo Norte", notificacion.Mensaje);

            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin@test.local",
                "Admin Uno",
                "Alerta de helada",
                It.Is<string>(m => m.Contains("Helada prevista")),
                It.Is<string>(r => r.StartsWith("Alerta:1:regla:1:helada:"))), Times.Once);
            _webPush.Verify(p => p.EnviarAsync(
                It.Is<SuscripcionPush>(s => s.Id == 1),
                "Alerta de helada",
                It.IsAny<string>(),
                "/Alertas/Index",
                It.IsAny<CancellationToken>()), Times.Once);

            // Segunda corrida: dedupe no reenvía.
            var segunda = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(segunda.Success);
            Assert.Equal(0, segunda.Data!.AlertasEnviadas);
            Assert.Equal(3, segunda.Data.Duplicadas);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
            _webPush.Verify(p => p.EnviarAsync(
                It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(3, (await AlertasAsync()).Count);
        }

        [Fact]
        public async Task Evaluacion_HeladaBordeIgualDisparaYMayorNo()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { 0.0 }));
            var servicio = CrearServicio();
            var dispara = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, dispara.Data!.AlertasEnviadas);

            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { 0.5 }));
            var servicio2 = CrearServicio();
            var noDispara = await servicio2.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(0, noDispara.Data!.AlertasEnviadas);
            Assert.Equal(0, noDispara.Data.EventosDetectados);
        }

        [Fact]
        public async Task Evaluacion_LluviaPorMmYPorProbabilidad()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":20}");
            await SembrarReglaAsync(2, TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":75}");
            await SembrarReglaAsync(3, TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":30,\"ProbabilidadMinima\":90}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, precip: new[] { 20.0 }, prob: new[] { 80.0 }));

            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.EventosDetectados);
            Assert.Equal(2, result.Data.AlertasEnviadas);
            var alertas = await AlertasAsync();
            Assert.Contains(alertas, a => a.IdRegla == 1 && a.Canal == "app");
            Assert.Contains(alertas, a => a.IdRegla == 2 && a.Canal == "app");
            Assert.DoesNotContain(alertas, a => a.IdRegla == 3);
        }

        [Fact]
        public async Task Evaluacion_LluviaSinDatosONoSuperaUmbral_NoDispara()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":100,\"ProbabilidadMinima\":100}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, precip: new[] { 1.0 }, prob: new[] { 10.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(0, result.Data!.AlertasEnviadas);
            Assert.Equal(0, result.Data.EventosDetectados);
        }

        [Fact]
        public async Task Evaluacion_VentanaAplicacionCondicionesYHoras()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":30,\"LluviaMaxMm\":1}");
            await SembrarReglaAsync(2, TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":0.01,\"LluviaMaxMm\":1}");
            await SembrarReglaAsync(3, TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":30,\"LluviaMaxMm\":1}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            var hoy = ahora.Date;
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { hoy }, precip: new[] { 0.2 }, viento: new[] { 10.0 }, hourly: Horario(hoy, 25, 50)));

            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.EventosDetectados);
            var alertas = await AlertasAsync();
            Assert.Equal(2, alertas.Count);
            Assert.Contains(alertas, a => a.IdRegla == 1 && a.Mensaje!.Contains("Ventana de aplicación favorable"));
            Assert.Contains(alertas, a => a.IdRegla == 3);
            Assert.DoesNotContain(alertas, a => a.IdRegla == 2);
        }

        [Fact]
        public async Task Evaluacion_VentanaSinHorarioOPrecipitacionAlta_NoDispara()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":30,\"LluviaMaxMm\":1}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, precip: new[] { 0.2 }, viento: new[] { 10.0 }, hourly: Horario(ahora.Date.AddDays(1), 25, 50)));
            var servicio = CrearServicio();
            var sinHorario = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(0, sinHorario.Data!.EventosDetectados);

            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, precip: new[] { 5.0 }, viento: new[] { 10.0 }, hourly: Horario(ahora.Date, 25, 50)));
            var servicio2 = CrearServicio();
            var lluviaAlta = await servicio2.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(0, lluviaAlta.Data!.EventosDetectados);
        }

        [Fact]
        public async Task Evaluacion_RecordatorioFechaPasadaDisparaYFuturaNo()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-07-10T09:00\",\"Mensaje\":\"Aplicar fertilizante\"}", idLote: 1);
            await SembrarReglaAsync(2, TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-07-12T09:00\",\"Mensaje\":\"Futuro\"}");

            var servicio = CrearServicio();
            var antes = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 8, 59, 0));
            Assert.Equal(0, antes.Data!.EventosDetectados);

            var despues = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 9, 0, 0));
            Assert.Equal(1, despues.Data!.EventosDetectados);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(1, alerta.IdRegla);
            Assert.Contains("Aplicar fertilizante", alerta.Mensaje);
            Assert.Contains("Campo Norte / Lote 1", alerta.Mensaje);
            Assert.Contains("recordatorio:202607100900", alerta.ClaveDedupe);
        }

        [Fact]
        public async Task Evaluacion_StockMinimoBordeDepositoYProducto()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new StockProductoDeposito { Id = 1, IdLicencia = 1, IdProducto = 1, IdDeposito = 1, Cantidad = 5m });
            await SembrarReglaAsync(1, TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":5}");
            await SembrarReglaAsync(2, TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":4}");
            await SembrarReglaAsync(3, TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":5,\"IdDeposito\":1}");

            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.EventosDetectados);
            var alertas = await AlertasAsync();
            Assert.Equal(2, alertas.Count);
            Assert.Contains(alertas, a => a.IdRegla == 1 && a.Mensaje!.Contains("Stock bajo") && a.Mensaje.Contains("Glifosato"));
            Assert.Contains(alertas, a => a.IdRegla == 3);
        }

        [Fact]
        public async Task Evaluacion_StockSinFilas_SumaCeroYProductoEliminadoNoDispara()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.StockMinimo, "{\"IdProducto\":1,\"Umbral\":0}");
            await SembrarReglaAsync(2, TipoAlerta.StockMinimo, "{\"IdProducto\":2,\"Umbral\":100}");
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));
            Assert.True(result.Success);
            // Regla 1: sin filas de stock => 0 <= 0 dispara. Regla 2: producto ajeno no visible => no evento.
            Assert.Equal(1, result.Data!.EventosDetectados);
        }

        [Fact]
        public async Task Evaluacion_FalloOpenMeteoSinCoordenadasOmitidasSinAlertasFalsas()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app,email,push");
            var servicio = CrearServicio();
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync((OpenMeteoResponse?)null);

            var fallo = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));
            Assert.True(fallo.Success);
            Assert.Equal(0, fallo.Data!.AlertasEnviadas);
            Assert.Equal(1, fallo.Data.OmitidasPorClima);
            Assert.Empty(await AlertasAsync());
            _email.VerifyNoOtherCalls();
            _webPush.VerifyNoOtherCalls();

            await ClearDatabaseAsync();
            await SembrarBaseAsync(conCoordenadas: false);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}");
            var servicio2 = CrearServicio();
            var sinCoords = await servicio2.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));
            Assert.Equal(1, sinCoords.Data!.OmitidasPorClima);
            _openMeteo.Verify(m => m.ObtenerPronosticoAlertasAsync(It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Evaluacion_OpenMeteoLanzaExcepcion_SeOmitenAlertasClimaticas()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":1}");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));
            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.OmitidasPorClima);
        }

        [Fact]
        public async Task Evaluacion_DosReglasMismoCampo_LlamaOpenMeteoUnaVezPorCampo()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}");
            await SembrarReglaAsync(2, TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":10}");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { 1.0 }, precip: new[] { 1.0 }));
            var servicio = CrearServicio();
            await servicio.EvaluarLicenciaAsync(1, ahora);
            _openMeteo.Verify(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Evaluacion_ParametrosOCanalesInvalidosGuardados_SeRegistranErrores()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{}");
            await SembrarReglaAsync(2, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "canal-invalido");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Errores.Count);
            Assert.Equal(0, result.Data.AlertasEnviadas);
        }

        [Fact]
        public async Task Evaluacion_ReglaInactivaYLicenciaInactivaNoSeEvaluan()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", activa: false);
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));
            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.ReglasEvaluadas);

            var invalida = await servicio.EvaluarLicenciaAsync(0);
            Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);
            var inexistente = await servicio.EvaluarLicenciaAsync(999);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task EvaluarMiLicencia_SinLicenciaEnContexto_RetornaValidacion()
        {
            await SembrarBaseAsync();
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            var servicio = CrearServicio(userContext: user.Object);
            var result = await servicio.EvaluarMiLicenciaAsync();
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Preferencias de canal, destinatarios y fallos de envío
        // ============================================================

        [Fact]
        public async Task Evaluacion_OptOutYHorarioSilencioso_MarcanOmitida()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            await AddTestDataAsync(new PreferenciaAlertaUsuario
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Canal = "email",
                Activo = false
            });
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));

            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result.Data!.Omitidas);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Omitida, alerta.Estado);
            Assert.Contains("deshabilitaron", alerta.Error);
            _email.VerifyNoOtherCalls();

            // Horario silencioso nocturno: 23 está dentro de 22..7.
            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            await AddTestDataAsync(new PreferenciaAlertaUsuario
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Canal = "email",
                Activo = true,
                HoraSilencioDesde = 22,
                HoraSilencioHasta = 7
            });
            var noche = new DateTime(2026, 7, 10, 23, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { noche.Date }, tmin: new[] { -1.0 }));
            var servicio2 = CrearServicio();
            var rNoche = await servicio2.EvaluarLicenciaAsync(1, noche);
            Assert.Equal(1, rNoche.Data!.Omitidas);
            _email.VerifyNoOtherCalls();
        }

        [Fact]
        public void EnHorarioSilencio_CubreRangosNormalesNocturnosEInvalidos()
        {
            var basePref = new PreferenciaAlertaUsuario { HoraSilencioDesde = 22, HoraSilencioHasta = 7 };
            Assert.True(AlertasService.EnHorarioSilencio(basePref, 22));
            Assert.True(AlertasService.EnHorarioSilencio(basePref, 23));
            Assert.True(AlertasService.EnHorarioSilencio(basePref, 6));
            Assert.False(AlertasService.EnHorarioSilencio(basePref, 7));
            Assert.False(AlertasService.EnHorarioSilencio(basePref, 12));

            var diurno = new PreferenciaAlertaUsuario { HoraSilencioDesde = 9, HoraSilencioHasta = 17 };
            Assert.True(AlertasService.EnHorarioSilencio(diurno, 10));
            Assert.False(AlertasService.EnHorarioSilencio(diurno, 17));
            Assert.False(AlertasService.EnHorarioSilencio(new PreferenciaAlertaUsuario { HoraSilencioDesde = 5, HoraSilencioHasta = 5 }, 5));
            Assert.False(AlertasService.EnHorarioSilencio(new PreferenciaAlertaUsuario(), 5));
        }

        [Fact]
        public async Task Evaluacion_CreadorInactivoSinAdministradores_RegistraOmitidaSinDestinatarios()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app", idCreador: 99);
            // Desactivamos ambos administradores visibles de la licencia 1.
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var admins = await DbContext.Set<Usuario>().Where(u => u.IdLicencia == 1).ToListAsync();
                foreach (var u in admins) u.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result.Data!.Omitidas);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Omitida, alerta.Estado);
            Assert.Contains("destinatarios", alerta.Error);
        }

        [Fact]
        public async Task Evaluacion_CreadorInactivo_UsaAdministradoresActivos()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Usuario
            {
                Id = 4,
                IdLicencia = 1,
                Nombre = "Admin Dos",
                Email = "admin2@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app", idCreador: 2); // Operador no es admin pero está activo
            await SembrarReglaAsync(2, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app", idCreador: 999);
            // Regla 1 creador activo (operador) -> recibe él. Regla 2 sin creador -> admins 1 y 4.
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(2, result.Data!.AlertasEnviadas);
            DbContext.ChangeTracker.Clear();
            var notifs = await DbContext.Set<Notificacion>().Where(n => n.Tipo == TipoNotificacion.Alerta).ToListAsync();
            Assert.Contains(notifs, n => n.IdUsuario == 2);
            Assert.Contains(notifs, n => n.IdUsuario == 1);
            Assert.Contains(notifs, n => n.IdUsuario == 4);
        }

        [Fact]
        public async Task Evaluacion_EmailErrorOMultiple_RegistraErrorOEnviada()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
                .ThrowsAsync(new Exception("smtp caido"));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(0, result.Data!.AlertasEnviadas);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alerta.Estado);
            Assert.Contains("smtp caido", alerta.Error);

            // Segundo con dos destinatarios: uno falla, otro envía => Enviada.
            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email", idCreador: 999);
            // Dejamos un solo admin para simplicidad: desactivamos operador no afecta.
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync("admin@test.local", "Admin Uno", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);
            var servicio2 = CrearServicio();
            var result2 = await servicio2.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result2.Data!.AlertasEnviadas);
        }

        [Fact]
        public async Task Evaluacion_SinEmailConfiguradoOMockNulo_RegistraOmitida()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = new AlertasService(
                _uow, Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(), _userContext, TenantAccessor,
                _openMeteo.Object, emailService: null, webPushSender: _webPush.Object, whatsAppSender: null, configuration: null);
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result.Data!.Omitidas);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Contains("email", alerta.Error);
        }

        [Fact]
        public async Task Evaluacion_EmailDestinatarioSinEmail_RegistraOmitida()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var u = await DbContext.Set<Usuario>().FirstAsync(x => x.Id == 1);
                u.Email = "";
                await DbContext.SaveChangesAsync();
            }
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result.Data!.Omitidas);
            _email.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Evaluacion_PushExpiradaDesactivaSuscripcionYRegistraError()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = "https://push.test/sub-1",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/sub-1"),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _webPush.Setup(p => p.EnviarAsync(It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { SuscripcionExpirada = true, StatusCode = 410, Error = "Gone" });
            var servicio = CrearServicio();

            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(result.Success);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alerta.Estado);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.Set<SuscripcionPush>().FirstAsync(s => s.Id == 1);
            Assert.False(suscripcion.Activa);
            Assert.Equal(ahora, suscripcion.FechaBaja);
        }

        [Theory]
        [InlineData(404)]
        [InlineData(410)]
        public async Task Evaluacion_PushExpirada404Y410_DesactivaSuscripcion(int status)
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = "https://push.test/sub-1",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/sub-1"),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _webPush.Setup(p => p.EnviarAsync(It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { SuscripcionExpirada = true, StatusCode = status });
            var servicio = CrearServicio();
            await servicio.EvaluarLicenciaAsync(1, ahora);
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Set<SuscripcionPush>().FirstAsync(s => s.Id == 1)).Activa);
        }

        [Fact]
        public async Task Evaluacion_PushSinSuscripcionesOMockNuloOError_RegistraEstados()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var sinSubs = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, sinSubs.Data!.Omitidas);
            var alertaSin = Assert.Single(await AlertasAsync());
            Assert.Contains("suscripciones", alertaSin.Error);

            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = "https://push.test/sub-1",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/sub-1"),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _webPush.Setup(p => p.EnviarAsync(It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = false, Omitido = true, Error = "deshabilitado" });
            var servicioOmitida = CrearServicio();
            var omitida = await servicioOmitida.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, omitida.Data!.Omitidas);

            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = "https://push.test/sub-1",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/sub-1"),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _webPush.Setup(p => p.EnviarAsync(It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = false, Error = "500" });
            var servicioError = CrearServicio();
            var error = await servicioError.EvaluarLicenciaAsync(1, ahora);
            Assert.True(error.Success);
            var alertaError = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alertaError.Estado);
        }

        [Fact]
        public async Task Evaluacion_PushMultiplesSuscripcionesUnaExito_ResultaEnviada()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            for (var i = 1; i <= 2; i++)
            {
                var endpoint = $"https://push.test/sub-{i}";
                await AddTestDataAsync(new SuscripcionPush
                {
                    Id = i,
                    IdLicencia = 1,
                    IdUsuario = 1,
                    Endpoint = endpoint,
                    EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                    P256dh = "p256dh",
                    Auth = "auth",
                    Activa = true
                });
            }
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _webPush.SetupSequence(p => p.EnviarAsync(It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = true, StatusCode = 201 })
                .ReturnsAsync(new WebPushResultDto { Exito = false, Error = "error" });
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Enviada, alerta.Estado);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
        }

        [Fact]
        public async Task Evaluacion_PushSenderNulo_RegistraOmitida()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = new AlertasService(
                _uow, Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(), _userContext, TenantAccessor,
                _openMeteo.Object, emailService: _email.Object, webPushSender: null, whatsAppSender: null, configuration: null);
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, result.Data!.Omitidas);
        }

        [Fact]
        public async Task Evaluacion_WhatsAppPlanCupoSenderTelefonoYErrores()
        {
            await SembrarBaseAsync(idPlan: 11);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var planNo = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, planNo.Data!.Omitidas);
            _whatsApp.VerifyNoOtherCalls();

            // Plan premium con cupo.
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio2 = CrearServicio();
            var ok = await servicio2.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, ok.Data!.AlertasEnviadas);
            _whatsApp.Verify(w => w.EnviarAsync("+5491111111111", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

            // Cupo agotado.
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            await AddTestDataAsync(new ConsumoServicio
            {
                Id = 1,
                IdLicencia = 1,
                Servicio = "WhatsApp",
                Periodo = ahora.ToString("yyyyMM", CultureInfo.InvariantCulture),
                Cantidad = 30
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio3 = CrearServicio();
            var agotado = await servicio3.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, agotado.Data!.Omitidas);
            var alertaAgotado = Assert.Single(await AlertasAsync());
            Assert.Contains("Cupo", alertaAgotado.Error);

            // Sin sender.
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicioSin = new AlertasService(
                _uow, Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(), _userContext, TenantAccessor,
                _openMeteo.Object, _email.Object, _webPush.Object, whatsAppSender: null, configuration: null);
            var sinSender = await servicioSin.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, sinSender.Data!.Omitidas);

            // Sender falla y sin teléfono.
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _whatsApp.Setup(w => w.EnviarAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("error wa"));
            var servicio4 = CrearServicio();
            var falla = await servicio4.EvaluarLicenciaAsync(1, ahora);
            var alertaFalla = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alertaFalla.Estado);
            Assert.Contains("error wa", alertaFalla.Error);

            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var v = await DbContext.Set<VinculoWhatsApp>().FirstAsync(x => x.Id == 1);
                v.Activo = false;
                v.Estado = EstadoVinculoWhatsApp.Revocado;
                await DbContext.SaveChangesAsync();
            }
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            _whatsApp.Setup(w => w.EnviarAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var servicio5 = CrearServicio();
            var sinTel = await servicio5.EvaluarLicenciaAsync(1, ahora);
            Assert.Equal(1, sinTel.Data!.Omitidas);
            var alertaSinTel = await DbContext.Set<AlertaEnviada>().OrderByDescending(a => a.Id).FirstAsync();
            Assert.Equal(EstadoAlertaEnviada.Omitida, alertaSinTel.Estado);
        }

        [Fact]
        public async Task Evaluacion_AppColisionDb_RegistraErrorSinRomper()
        {
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { ahora.Date }, tmin: new[] { -1.0 }));
            var servicio = CrearServicio();
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);
            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
        }

        [Fact]
        public void CalculoDeltaT_YParseoFechaHora()
        {
            var delta = AlertasService.CalcularDeltaT(25, 50);
            Assert.InRange(delta, 1, 15);
            Assert.Equal(0, AlertasService.CalcularDeltaT(25, 100));
            Assert.True(AlertasService.CalcularDeltaT(25, -10) > 0); // clamp de humedad

            var local = AlertasService.ParsearFechaHoraArgentina("2026-12-31T09:00");
            Assert.Equal(new DateTime(2026, 12, 31, 9, 0, 0), local);
            var utc = AlertasService.ParsearFechaHoraArgentina("2026-12-31T12:00:00Z");
            Assert.Equal(new DateTime(2026, 12, 31, 9, 0, 0), utc!.Value);
            Assert.Equal(new DateTime(2026, 12, 31, 9, 0, 0), AlertasService.ParsearFechaHoraArgentina("2026-12-31T09:00:00-03:00"));
            Assert.Null(AlertasService.ParsearFechaHoraArgentina(""));
            Assert.Null(AlertasService.ParsearFechaHoraArgentina("2026-99-99"));
        }

        [Fact]
        public void EvaluarAsync_DelegaEnEvaluarLicencia()
        {
            // Cubre el alias EvaluarAsync con licencia inválida (sin tocar la base).
            var servicio = CrearServicio();
            var result = servicio.EvaluarAsync(0).GetAwaiter().GetResult();
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }
    }

}
