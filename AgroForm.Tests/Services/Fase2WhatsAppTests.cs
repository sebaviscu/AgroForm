using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    internal sealed class FakeWhatsAppCloudClient : IWhatsAppCloudClient
    {
        public OperationResult<WhatsAppMediaDescarga>? DescargaResultado { get; set; }
        public OperationResult EnvioResultado { get; set; } = OperationResult.SuccessResult();
        public List<(string Telefono, string Mensaje)> Enviados { get; } = new();
        public List<(string MediaId, bool EsAudio)> Descargas { get; } = new();

        public Task<OperationResult<WhatsAppMediaDescarga>> DescargarMediaAsync(
            string mediaId, bool esAudio, CancellationToken cancellationToken = default)
        {
            Descargas.Add((mediaId, esAudio));
            return Task.FromResult(DescargaResultado ?? OperationResult<WhatsAppMediaDescarga>.SuccessResult(
                new WhatsAppMediaDescarga { Contenido = new byte[] { 1, 2, 3 }, ContentType = esAudio ? "audio/ogg" : "image/jpeg" }));
        }

        public Task<OperationResult> EnviarTextoAsync(
            string telefonoNormalizado, string mensaje, CancellationToken cancellationToken = default)
        {
            Enviados.Add((telefonoNormalizado, mensaje));
            return Task.FromResult(EnvioResultado);
        }
    }

    internal sealed class FakeTranscripcion : ITranscripcionAudioService
    {
        public OperationResult<ResultadoTranscripcion> Resultado { get; set; } =
            OperationResult<ResultadoTranscripcion>.SuccessResult(new ResultadoTranscripcion
            {
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                TokensEntrada = 11,
                TokensSalida = 7,
                CostoEstimadoUsd = 0.01m
            });
        public int Llamadas { get; private set; }
        public string? UltimoContentType { get; private set; }

        public Task<OperationResult<ResultadoTranscripcion>> TranscribirAsync(
            byte[] audio, string contentType, CancellationToken cancellationToken = default)
        {
            Llamadas++;
            UltimoContentType = contentType;
            return Task.FromResult(Resultado);
        }
    }

    internal sealed class FakeExtractor : IExtraccionLaborIAService
    {
        public Func<ExtraccionLaborRequest, OperationResult<ResultadoExtraccionIA>> Handler { get; set; }
            = req => OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
            {
                Borrador = ReglasExtraccionLabor.Extraer(req),
                TokensEntrada = 20,
                TokensSalida = 10,
                CostoEstimadoUsd = 0.02m,
                Proveedor = "Fake"
            });
        public List<ExtraccionLaborRequest> Pedidos { get; } = new();

        public Task<OperationResult<ResultadoExtraccionIA>> ExtraerAsync(
            ExtraccionLaborRequest request, CancellationToken cancellationToken = default)
        {
            Pedidos.Add(request);
            return Task.FromResult(Handler(request));
        }
    }

    internal sealed class FakeUserContext : IUserContext
    {
        public int? IdLicencia { get; set; } = 1;
        public int? IdCampaña { get; set; } = 1;
        public int IdUsuario { get; set; } = 1;
        public string UserName { get; set; } = "testuser";
        public bool IsAuthenticated { get; set; } = true;
        public bool IsSuperAdmin { get; set; }
        public bool IsSimulating { get; set; }
        public UserAuth User { get; set; } = new()
        {
            UserName = "testuser",
            IdLicencia = 1,
            IdCampaña = 1,
            IdUsuario = 1,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        };
        public void SetSimulatedLicencia(int? licenciaId) { }
        public void SetSimulatedCampania(int? campaniaId) { }
        public void SetCampaniaActiva(int? campaniaId) { }
        public void ClearSimulation() { }
        public void SetLoginProcess(bool isInLogin) { }
    }

    public abstract class Fase2TestBase : ServiceTestBase
    {
        protected IUnitOfWork Uow => GetService<IUnitOfWork>();
        protected IUserContext Contexto => GetService<IUserContext>();

        protected static IConfiguration CrearConfig(params (string Clave, string? Valor)[] pares)
        {
            var dict = new Dictionary<string, string?>();
            foreach (var par in pares)
                dict[par.Clave] = par.Valor;
            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        protected static IConfiguration ConfigWhatsAppHabilitado(
            bool permiteIA = true,
            int maxMensajes = 60,
            int codigoMinutos = 10,
            int expiracionHoras = 24,
            string appSecret = "secret-test",
            string verifyToken = "verify-test")
        {
            return CrearConfig(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:PhoneNumberId", "123456"),
                ("WhatsApp:AccessToken", "token-test"),
                ("WhatsApp:AppSecret", appSecret),
                ("WhatsApp:VerifyToken", verifyToken),
                ("WhatsApp:TimeoutSeconds", "5"),
                ("WhatsApp:MaxAudioBytes", "1000"),
                ("WhatsApp:MaxImagenBytes", "1000"),
                ("WhatsApp:MaxMensajesPorMinuto", maxMensajes.ToString()),
                ("WhatsApp:CodigoExpiracionMinutos", codigoMinutos.ToString()),
                ("WhatsApp:ExpiracionCapturaHoras", expiracionHoras.ToString()),
                ("IA:Habilitado", permiteIA ? "true" : "false"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "ia-key"),
                ("IA:Modelo", "modelo"),
                ("IA:TranscripcionModelo", "transcripcion"));
        }

        protected ConsumoServicioService CrearConsumoServicio(IUserContext? userContext = null)
            => new(Uow, NullLogger<ConsumoServicioService>.Instance, userContext ?? Contexto);

        protected WhatsAppService CrearWhatsAppService(
            IConfiguration? config = null,
            IWhatsAppCloudClient? client = null,
            ITranscripcionAudioService? transcripcion = null,
            IExtraccionLaborIAService? extractor = null,
            IConsumoServicioService? consumo = null,
            IUserContext? userContext = null,
            ITenantScopeAccessor? accessor = null)
        {
            return new WhatsAppService(
                Uow,
                NullLogger<WhatsAppService>.Instance,
                userContext ?? Contexto,
                accessor ?? TenantAccessor,
                config ?? ConfigWhatsAppHabilitado(),
                client ?? new FakeWhatsAppCloudClient(),
                transcripcion ?? new FakeTranscripcion(),
                extractor ?? new FakeExtractor(),
                consumo ?? CrearConsumoServicio(userContext));
        }

        protected CapturaService CrearCapturaService(
            IConfiguration? config = null,
            IConsumoServicioService? consumo = null,
            IOperacionIdempotenteService? idempotente = null,
            IActividadService? actividad = null,
            IMonedaService? moneda = null,
            IUserContext? userContext = null)
        {
            return new CapturaService(
                Uow,
                NullLogger<CapturaService>.Instance,
                userContext ?? Contexto,
                consumo ?? CrearConsumoServicio(userContext),
                idempotente ?? GetService<IOperacionIdempotenteService>(),
                actividad ?? GetService<IActividadService>(),
                moneda ?? GetService<IMonedaService>(),
                config ?? CrearConfig());
        }

        protected async Task SembrarNucleoAsync(
            bool permiteWhatsApp = true,
            bool permiteIA = true,
            int? cupoWhatsApp = 30,
            int? cupoIA = 30,
            bool crearCiclo = true,
            bool crearCampania = true,
            bool campaniaEnCurso = true,
            int? idPlan = 1)
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PermiteWhatsApp = permiteWhatsApp,
                PermiteIA = permiteIA,
                CupoWhatsAppMes = cupoWhatsApp,
                CupoIAMes = cupoIA,
                Activo = true,
                Orden = 1
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = idPlan
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Test",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true,
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>()
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Operador Test",
                Email = "operador@test.local",
                Rol = Roles.Operador,
                Activo = true,
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>()
            });

            if (crearCampania)
            {
                await AddTestDataAsync(new Campania
                {
                    Id = 1,
                    IdLicencia = 1,
                    Nombre = "Campaña 2026/27",
                    EstadosCampania = campaniaEnCurso ? EstadosCamapaña.EnCurso : EstadosCamapaña.Finalizada,
                    FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-1)
                });
                await AddTestDataAsync(new Campo
                {
                    Id = 1,
                    IdLicencia = 1,
                    Nombre = "Campo 1"
                });
                await AddTestDataAsync(new Lote
                {
                    Id = 1,
                    IdLicencia = 1,
                    Nombre = "Lote 3",
                    IdCampo = 1,
                    IdCampania = 1,
                    SuperficieHectareas = 10m
                });
            }

            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Soja",
                Activo = true
            });
            if (crearCiclo)
            {
                await AddTestDataAsync(new CicloCultivo
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdLote = 1,
                    IdCultivo = 1,
                    IdCampania = 1,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                });
            }

            await AddTestDataAsync(new Catalogo
            {
                Id = 1,
                IdLicencia = 1,
                Tipo = TipoCatalogoEnum.ProductoAgroquimico,
                Nombre = "Glifosato",
                Activo = true
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 2,
                IdLicencia = 1,
                Tipo = TipoCatalogoEnum.Nutriente,
                Nombre = "Urea",
                Activo = true
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 3,
                IdLicencia = 1,
                Tipo = TipoCatalogoEnum.TipoFertilizante,
                Nombre = "Granulado",
                Activo = true
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 4,
                IdLicencia = 1,
                Tipo = TipoCatalogoEnum.MetodoAplicacion,
                Nombre = "Terrestre",
                Activo = true
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 5,
                IdLicencia = 1,
                Tipo = TipoCatalogoEnum.MetodoSiembra,
                Nombre = "Directa",
                Activo = true
            });

            await AddTestDataAsync(new UnidadMedida { Id = 1, Nombre = "Kilogramo por Hectárea", Sigla = "Kg/Ha", Categoria = CategoriaUnidad.PesoPorSuperficie, DimensionBase = DimensionBase.MasaPorArea, FactorConversion = 1, Activo = true });
            await AddTestDataAsync(new UnidadMedida { Id = 2, Nombre = "Kilogramo", Sigla = "Kg", Categoria = CategoriaUnidad.Peso, DimensionBase = DimensionBase.Masa, FactorConversion = 1, Activo = true });
            await AddTestDataAsync(new UnidadMedida { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha", Categoria = CategoriaUnidad.VolumenPorSuperficie, DimensionBase = DimensionBase.VolumenPorArea, FactorConversion = 1, Activo = true });
            await AddTestDataAsync(new UnidadMedida { Id = 4, Nombre = "Litro", Sigla = "Lt", Categoria = CategoriaUnidad.Volumen, DimensionBase = DimensionBase.Volumen, FactorConversion = 1, Activo = true });
            await AddTestDataAsync(new UnidadMedida { Id = 5, Nombre = "Hectárea", Sigla = "Ha", Categoria = CategoriaUnidad.Superficie, DimensionBase = DimensionBase.Area, FactorConversion = 1, Activo = true });

            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso Argentino", Simbolo = "$", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Moneda { Id = 2, Codigo = "USD", Nombre = "Dólar", Simbolo = "U$S", TipoCambioReferencia = 1000m });

            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito principal",
                Activo = true,
                EsPredeterminado = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Activo = true,
                IdCatalogo = 1,
                IdUnidadMedida = 4
            });
        }

        protected async Task<VinculoWhatsApp> AgregarVinculoAsync(
            int id,
            int idLicencia,
            int idUsuario,
            string telefono,
            EstadoVinculoWhatsApp estado = EstadoVinculoWhatsApp.Verificado,
            bool activo = true,
            string? hash = null,
            DateTime? expira = null,
            DateTime? verificacion = null)
        {
            var vinculo = new VinculoWhatsApp
            {
                Id = id,
                IdLicencia = idLicencia,
                IdUsuario = idUsuario,
                TelefonoNormalizado = telefono,
                Estado = estado,
                Activo = activo,
                CodigoVerificacionHash = hash,
                CodigoExpira = expira,
                FechaVerificacion = verificacion
            };
            await AddTestDataAsync(vinculo);
            return vinculo;
        }

        protected async Task<CapturaEntrante> AgregarCapturaAsync(
            int id,
            int idLicencia,
            int idUsuario,
            string proveedorMessageId,
            EstadoCaptura estado = EstadoCaptura.PendienteConfirmacion,
            TipoMensajeCaptura tipo = TipoMensajeCaptura.Texto,
            string? texto = null,
            BorradorCapturaDto? borrador = null,
            DateTime? fechaExpira = null,
            string? error = null,
            int? idOperacionResultado = null)
        {
            var captura = new CapturaEntrante
            {
                Id = id,
                IdLicencia = idLicencia,
                IdUsuario = idUsuario,
                Canal = CanalCaptura.WhatsApp,
                ProveedorMessageId = proveedorMessageId,
                TipoMensaje = tipo,
                Texto = texto,
                Transcripcion = null,
                BorradorJson = borrador != null ? CapturaBorradorJson.Serializar(borrador) : null,
                Estado = estado,
                FechaExpira = fechaExpira,
                Error = error,
                IdOperacionResultado = idOperacionResultado
            };
            await AddTestDataAsync(captura);
            return captura;
        }

        protected BorradorCapturaDto BorradorPulverizacion(bool consumoRegistrado = false) => new()
        {
            Tipo = "Labor",
            TipoLabor = "Pulverizacion",
            Lote = "Lote 3",
            Producto = "Glifosato",
            Dosis = 2m,
            Unidad = "l/ha",
            Observacion = "Pulvericé el lote 3 con glifosato 2 l/ha",
            Fecha = TimeHelper.GetArgentinaTime().Date,
            ConsumoRegistrado = consumoRegistrado
        };

        protected string PayloadTexto(string id, string from, string texto)
        {
            return JsonSerializer.Serialize(new
            {
                @object = "whatsapp_business_account",
                entry = new[]
                {
                    new
                    {
                        changes = new[]
                        {
                            new
                            {
                                value = new
                                {
                                    messages = new object[]
                                    {
                                        new
                                        {
                                            id,
                                            from,
                                            type = "text",
                                            text = new { body = texto }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            });
        }

        protected string PayloadAudio(string id, string from, string mediaId)
        {
            return JsonSerializer.Serialize(new
            {
                entry = new[]
                {
                    new
                    {
                        changes = new[]
                        {
                            new
                            {
                                value = new
                                {
                                    messages = new object[]
                                    {
                                        new
                                        {
                                            id,
                                            from,
                                            type = "audio",
                                            audio = new { id = mediaId, mime_type = "audio/ogg" }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            });
        }

        protected string PayloadImagen(string id, string from, string mediaId, string? caption)
        {
            return JsonSerializer.Serialize(new
            {
                entry = new[]
                {
                    new
                    {
                        changes = new[]
                        {
                            new
                            {
                                value = new
                                {
                                    messages = new object[]
                                    {
                                        new
                                        {
                                            id,
                                            from,
                                            type = "image",
                                            image = new { id = mediaId, mime_type = "image/jpeg", caption }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            });
        }
    }

    public class Fase2WhatsAppTests : Fase2TestBase
    {
        private const string Telefono = "5491155551234";
        private static readonly DateTime Ahora = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Unspecified);

        private static string FirmarHex(byte[] body, string secret)
            => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();

        // ============================================================
        // Utilidades, settings, firma y reglas
        // ============================================================

        [Theory]
        [InlineData("+54 9 11 5555-1234", "5491155551234")]
        [InlineData("0054 9 11 5555-1234", "5491155551234")]
        [InlineData(" 5491155551234 ", "5491155551234")]
        public void NormalizarTelefono_DeveNormalizarDigitos(string entrada, string esperado)
        {
            Assert.Equal(esperado, WhatsAppService.NormalizarTelefono(entrada));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("123")]
        [InlineData("1234567890123456")]
        [InlineData("abc")]
        public void NormalizarTelefono_Invalido_DevuelveNull(string? entrada)
        {
            Assert.Null(WhatsAppService.NormalizarTelefono(entrada));
        }

        [Fact]
        public void HashCodigo_EsSha256HexYNoExponeCodigo()
        {
            var hash = WhatsAppService.HashCodigo("ABC12345");
            Assert.Equal(64, hash.Length);
            Assert.NotEqual("ABC12345", hash);
            Assert.Equal(WhatsAppService.HashCodigo(" ABC12345 "), hash);
        }

        [Fact]
        public void WhatsAppSettings_LeeValoresPorDefectoYPersonalizados()
        {
            var porDefecto = WhatsAppSettings.From(null);
            Assert.Equal(WhatsAppSettings.BaseUrlPorDefecto, porDefecto.BaseUrl);
            Assert.False(porDefecto.Habilitado);
            Assert.Equal(15, porDefecto.TimeoutSeconds);
            Assert.Equal(60, porDefecto.MaxMensajesPorMinuto);
            Assert.Equal(10, porDefecto.CodigoExpiracionMinutos);
            Assert.Equal(24, porDefecto.ExpiracionCapturaHoras);
            Assert.False(porDefecto.Configurado);

            var config = CrearConfig(
                ("WhatsApp:BaseUrl", "https://wa.test"),
                ("WhatsApp:PhoneNumberId", " 99 "),
                ("WhatsApp:AccessToken", " tok "),
                ("WhatsApp:AppSecret", " sec "),
                ("WhatsApp:VerifyToken", " ver "),
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:TimeoutSeconds", "7"),
                ("WhatsApp:MaxAudioBytes", "12345"),
                ("WhatsApp:MaxImagenBytes", "54321"),
                ("WhatsApp:MaxMensajesPorMinuto", "15"),
                ("WhatsApp:CodigoExpiracionMinutos", "5"),
                ("WhatsApp:ExpiracionCapturaHoras", "12"));
            var custom = WhatsAppSettings.From(config);
            Assert.Equal("https://wa.test", custom.BaseUrl);
            Assert.Equal("99", custom.PhoneNumberId);
            Assert.Equal("tok", custom.AccessToken);
            Assert.Equal("sec", custom.AppSecret);
            Assert.Equal("ver", custom.VerifyToken);
            Assert.True(custom.Habilitado);
            Assert.True(custom.Configurado);
            Assert.Equal(7, custom.TimeoutSeconds);
            Assert.Equal(12345, custom.MaxAudioBytes);
            Assert.Equal(54321, custom.MaxImagenBytes);
            Assert.Equal(15, custom.MaxMensajesPorMinuto);
            Assert.Equal(5, custom.CodigoExpiracionMinutos);
            Assert.Equal(12, custom.ExpiracionCapturaHoras);

            var soloUno = WhatsAppSettings.From(CrearConfig(("WhatsApp:Habilitado", "1")));
            Assert.True(soloUno.Habilitado);
            Assert.False(soloUno.Configurado);

            Assert.Equal("https://wa.test/x", WhatsAppSettings.CombinarUrl("https://wa.test/", "/x"));
            Assert.Equal("https://graph.facebook.com/v20.0/y", WhatsAppSettings.CombinarUrl("", "y"));
        }

        [Fact]
        public void WhatsAppWebhookSignature_ValidaFirmaYChallenge()
        {
            var body = Encoding.UTF8.GetBytes("{\"a\":1}");
            var hex = FirmarHex(body, "secreto");
            Assert.True(WhatsAppWebhookSignature.ValidarFirma("sha256=" + hex, body, "secreto"));
            Assert.True(WhatsAppWebhookSignature.ValidarFirma("sha256=" + hex.ToUpperInvariant(), body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=" + new string('a', 64), body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma(null, body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha1=" + hex, body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=zz", body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=" + hex, body, ""));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=" + hex, null, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=" + new string('a', 63), body, "secreto"));
            Assert.False(WhatsAppWebhookSignature.ValidarFirma("sha256=" + new string('z', 64), body, "secreto"));

            Assert.True(WhatsAppWebhookSignature.ValidarChallenge("subscribe", "tok", "tok"));
            Assert.False(WhatsAppWebhookSignature.ValidarChallenge("SUBSCRIBE", "tok", "tok"));
            Assert.False(WhatsAppWebhookSignature.ValidarChallenge("other", "tok", "tok"));
            Assert.False(WhatsAppWebhookSignature.ValidarChallenge("subscribe", "", "tok"));
            Assert.False(WhatsAppWebhookSignature.ValidarChallenge("subscribe", "tok", ""));
            Assert.False(WhatsAppWebhookSignature.ValidarChallenge("subscribe", "tok1", "tok2"));
        }

        [Fact]
        public void IASettings_LeeConfiguracionYUrls()
        {
            var vacio = IASettings.From(null);
            Assert.False(vacio.Habilitado);
            Assert.False(vacio.Configurado);
            Assert.False(vacio.ExtraccionConfigurada);
            Assert.False(vacio.TranscripcionConfigurada);

            var config = CrearConfig(
                ("IA:Proveedor", "OpenAI"),
                ("IA:BaseUrl", "https://ia.test/v1/"),
                ("IA:ApiKey", "key"),
                ("IA:Modelo", "m"),
                ("IA:TranscripcionModelo", "tm"),
                ("IA:TimeoutSeconds", "12"),
                ("IA:MaxTokens", "300"),
                ("IA:Habilitado", "1"));
            var custom = IASettings.From(config);
            Assert.Equal("OpenAI", custom.Proveedor);
            Assert.True(custom.Configurado);
            Assert.True(custom.ExtraccionConfigurada);
            Assert.True(custom.TranscripcionConfigurada);
            Assert.Equal(12, custom.TimeoutSeconds);
            Assert.Equal(300, custom.MaxTokens);
            Assert.Equal("https://ia.test/v1/chat", IASettings.CombinarUrl(custom.BaseUrl, "/chat"));

            var sinModelo = IASettings.From(CrearConfig(("IA:Habilitado", "true"), ("IA:BaseUrl", "x"), ("IA:ApiKey", "k")));
            Assert.True(sinModelo.Configurado);
            Assert.False(sinModelo.ExtraccionConfigurada);
            Assert.False(sinModelo.TranscripcionConfigurada);

            var boolInvalido = IASettings.From(CrearConfig(("IA:Habilitado", "si")));
            Assert.False(boolInvalido.Habilitado);
        }

        [Fact]
        public void ReglasExtraccionLabor_InterpretaPulverizacionFertilizacionSiembraGastoYVacio()
        {
            var catalogos = new CatalogosIA
            {
                Lotes = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Lote 3" }, new() { Id = 2, Nombre = "La Esperanza" } },
                Cultivos = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Soja" } },
                ProductosAgroquimicos = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Glifosato" } },
                Nutrientes = new List<ItemCatalogoIA> { new() { Id = 2, Nombre = "Urea" } },
                Unidades = new List<ItemCatalogoIA>(),
                ProductosStock = new List<ItemCatalogoIA>()
            };

            var pulv = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Ayer pulvericé el lote 3 con glifosato 2 l/ha costo $5000",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal("Labor", pulv.Tipo);
            Assert.Equal("Pulverizacion", pulv.TipoLabor);
            Assert.Equal("Lote 3", pulv.Lote);
            Assert.Equal("Glifosato", pulv.Producto);
            Assert.Equal(2m, pulv.Dosis);
            Assert.Equal("l/ha", pulv.Unidad);
            Assert.Equal(5000m, pulv.Costo);
            Assert.Equal(Ahora.Date.AddDays(-1), pulv.Fecha);

            var fert = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Fertilicé el lote La Esperanza con urea 100 kg/ha",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal("Fertilizacion", fert.TipoLabor);
            Assert.Equal("La Esperanza", fert.Lote);
            Assert.Equal("Urea", fert.Producto);
            Assert.Equal(100m, fert.Dosis);
            Assert.Equal("kg/ha", fert.Unidad);

            var siembra = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Sembré el lote 3 con soja 50 kg/ha sobre 12 ha anteayer",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal("Siembra", siembra.TipoLabor);
            Assert.Equal("Soja", siembra.Cultivo);
            Assert.Equal(50m, siembra.Densidad);
            Assert.Equal(12m, siembra.Superficie);
            Assert.Equal(Ahora.Date.AddDays(-2), siembra.Fecha);

            var gasto = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Gasté 50000 en combustible usd",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal("Gasto", gasto.Tipo);
            Assert.Equal("Combustible", gasto.TipoGasto);
            Assert.Equal(50000m, gasto.Costo);
            Assert.True(gasto.EsDolar);

            foreach (var (texto, esperado) in new[]
                     {
                         ("Pagué 1500 de sueldo", "Sueldo"),
                         ("Gasté 200 en mantenimiento", "Mantenimiento"),
                         ("Gasté 300 de impuestos", "Impuestos"),
                         ("Gasté 400 en insumos", "Insumos"),
                         ("Gasté 500 en otra cosa", "Otros")
                     })
            {
                var g = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest { Texto = texto, FechaReferencia = Ahora });
                Assert.Equal(esperado, g.TipoGasto);
            }

            var laborOtra = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Hice una labor en el lote 3",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal("OtrasLabores", laborOtra.TipoLabor);

            var imagenVacia = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = null,
                Imagen = new byte[] { 1 },
                FechaReferencia = Ahora
            });
            Assert.Contains(imagenVacia.Ambiguedades!, a => a.Contains("imagen", StringComparison.OrdinalIgnoreCase));

            var dosLotes = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Pulvericé lote 3 y La Esperanza con glifosato 2 l/ha",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Contains(dosLotes.Ambiguedades!, a => a.Contains("lote", StringComparison.OrdinalIgnoreCase));

            var dosProductos = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Fertilicé lote 3 con urea y glifosato 2 l/ha",
                FechaReferencia = Ahora,
                Catalogos = new CatalogosIA
                {
                    Lotes = catalogos.Lotes,
                    Nutrientes = catalogos.Nutrientes,
                    TiposFertilizante = new List<ItemCatalogoIA> { new() { Id = 3, Nombre = "Glifosato" } }
                }
            });
            Assert.Contains(dosProductos.Ambiguedades!, a => a.Contains("producto", StringComparison.OrdinalIgnoreCase));

            var cantidadSiembra = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "Sembré lote 3 con soja 20 kg",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Equal(20m, cantidadSiembra.Cantidad);

            var confusa = ReglasExtraccionLabor.Extraer(new ExtraccionLaborRequest
            {
                Texto = "hola que tal",
                FechaReferencia = Ahora,
                Catalogos = catalogos
            });
            Assert.Null(confusa.TipoLabor);
            Assert.Null(confusa.TipoGasto);
        }

        // ============================================================
        // Cliente HTTP WhatsApp
        // ============================================================

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
            public List<HttpRequestMessage> Requests { get; } = new();
            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
                => _handler = handler;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                return _handler(request, cancellationToken);
            }
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json)
            => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        private WhatsAppCloudClient CrearClienteWhatsApp(
            StubHandler handler,
            IConfiguration? config = null)
        {
            var http = new HttpClient(handler);
            return new WhatsAppCloudClient(http, config ?? ConfigWhatsAppHabilitado(), NullLogger<WhatsAppCloudClient>.Instance);
        }

        [Fact]
        public async Task WhatsAppCloudClient_DescargarMedia_ExitosoYAplicaHeaders()
        {
            var handler = new StubHandler((req, ct) =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("/media-1"))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/file","mime_type":"audio/ogg","file_size":3}"""));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[] { 9, 8, 7 })
                });
            });
            var client = CrearClienteWhatsApp(handler);

            var result = await client.DescargarMediaAsync("media-1", esAudio: true);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 9, 8, 7 }, result.Data.Contenido);
            Assert.Equal("audio/ogg", result.Data.ContentType);
            Assert.Equal(2, handler.Requests.Count);
            Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
            Assert.Equal("token-test", handler.Requests[0].Headers.Authorization!.Parameter);
        }

        [Fact]
        public async Task WhatsAppCloudClient_DescargarMedia_SinConfigurarOIdInvalido()
        {
            var sinConfig = CrearClienteWhatsApp(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"))),
                CrearConfig(("WhatsApp:Habilitado", "false")));
            Assert.Equal("WHATSAPP_NOT_CONFIGURED", (await sinConfig.DescargarMediaAsync("m", true)).ErrorCode);

            var client = CrearClienteWhatsApp(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"))));
            Assert.Equal("VALIDATION_ERROR", (await client.DescargarMediaAsync(" ", true)).ErrorCode);
        }

        [Fact]
        public async Task WhatsAppCloudClient_DescargarMedia_ErroresTipados()
        {
            // HTTP metadata no exitosa
            var httpError = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, "{}"))));
            Assert.Equal("WHATSAPP_HTTP_ERROR", (await httpError.DescargarMediaAsync("m", true)).ErrorCode);

            // JSON inválido
            var badJson = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK, "no-json"))));
            Assert.Equal("WHATSAPP_MEDIA_ERROR", (await badJson.DescargarMediaAsync("m", true)).ErrorCode);

            // Raíz no objeto
            var rootArray = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK, "[]"))));
            Assert.Equal("WHATSAPP_MEDIA_ERROR", (await rootArray.DescargarMediaAsync("m", true)).ErrorCode);

            // Sin URL
            var sinUrl = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"mime_type":"audio/ogg"}"""))));
            Assert.Equal("WHATSAPP_MEDIA_ERROR", (await sinUrl.DescargarMediaAsync("m", true)).ErrorCode);

            // MIME inválido
            var mime = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f","mime_type":"image/png"}"""))));
            Assert.Equal("INVALID_MEDIA_TYPE", (await mime.DescargarMediaAsync("m", esAudio: true)).ErrorCode);

            // file_size excede
            var size = CrearClienteWhatsApp(new StubHandler((_, _) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f","mime_type":"image/png","file_size":"9999"}"""))));
            Assert.Equal("MEDIA_TOO_LARGE", (await size.DescargarMediaAsync("m", esAudio: false)).ErrorCode);

            // Descarga HTTP no exitosa
            var descargaError = CrearClienteWhatsApp(new StubHandler((req, _) =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("/m"))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f","mime_type":"audio/ogg"}"""));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }));
            Assert.Equal("WHATSAPP_HTTP_ERROR", (await descargaError.DescargarMediaAsync("m", true)).ErrorCode);

            // Descarga vacía
            var vacia = CrearClienteWhatsApp(new StubHandler((req, _) =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("/m"))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f","mime_type":"audio/ogg"}"""));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Array.Empty<byte>()) });
            }));
            Assert.Equal("MEDIA_EMPTY", (await vacia.DescargarMediaAsync("m", true)).ErrorCode);

            // Descarga con stream > límite (sin file_size)
            var grande = CrearClienteWhatsApp(new StubHandler((req, _) =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("/m"))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f","mime_type":"audio/ogg"}"""));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1001]) });
            }), CrearConfig(("WhatsApp:Habilitado", "true"), ("WhatsApp:PhoneNumberId", "1"), ("WhatsApp:AccessToken", "t"), ("WhatsApp:MaxAudioBytes", "1000")));
            Assert.Equal("MEDIA_TOO_LARGE", (await grande.DescargarMediaAsync("m", true)).ErrorCode);

            // Timeout simulado por HttpClient
            var timeout = CrearClienteWhatsApp(new StubHandler((_, _) =>
                throw new TaskCanceledException()));
            Assert.Equal("TIMEOUT", (await timeout.DescargarMediaAsync("m", true)).ErrorCode);

            // Error de red
            var red = CrearClienteWhatsApp(new StubHandler((_, _) =>
                throw new HttpRequestException("boom")));
            Assert.Equal("HTTP_ERROR", (await red.DescargarMediaAsync("m", true)).ErrorCode);

            // Error inesperado
            var inesperado = CrearClienteWhatsApp(new StubHandler((_, _) =>
                throw new InvalidOperationException("boom")));
            Assert.Equal("WHATSAPP_ERROR", (await inesperado.DescargarMediaAsync("m", true)).ErrorCode);

            // Sin mime en metadata usa content-type de la descarga o fallback
            var sinMime = CrearClienteWhatsApp(new StubHandler((req, _) =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("/m"))
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"url":"https://cdn.test/f"}"""));
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1 }) };
                resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                return Task.FromResult(resp);
            }));
            var sinMimeResult = await sinMime.DescargarMediaAsync("m", esAudio: false);
            Assert.True(sinMimeResult.Success);
            Assert.Equal("image/jpeg", sinMimeResult.Data.ContentType);
        }

        [Fact]
        public async Task WhatsAppCloudClient_EnviarTexto_ExitosoYErrores()
        {
            string? capturedBody = null;
            var handler = new StubHandler((req, ct) =>
            {
                capturedBody = req.Content!.ReadAsStringAsync(ct).Result;
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"));
            });
            var client = CrearClienteWhatsApp(handler);

            var ok = await client.EnviarTextoAsync("5491155551234", new string('x', 5000));
            Assert.True(ok.Success);
            Assert.Contains("\"to\":\"5491155551234\"", capturedBody);
            Assert.Contains("\"type\":\"text\"", capturedBody);
            Assert.Equal(4000, JsonDocument.Parse(capturedBody!).RootElement.GetProperty("text").GetProperty("body").GetString()!.Length);

            var otra = CrearClienteWhatsApp(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest))));
            Assert.Equal("WHATSAPP_HTTP_ERROR", (await otra.EnviarTextoAsync("5491155551234", "hola")).ErrorCode);

            var timeout = CrearClienteWhatsApp(new StubHandler((_, _) => throw new TaskCanceledException()));
            Assert.Equal("TIMEOUT", (await timeout.EnviarTextoAsync("5491155551234", "hola")).ErrorCode);

            var red = CrearClienteWhatsApp(new StubHandler((_, _) => throw new HttpRequestException("x")));
            Assert.Equal("HTTP_ERROR", (await red.EnviarTextoAsync("5491155551234", "hola")).ErrorCode);

            var inesperado = CrearClienteWhatsApp(new StubHandler((_, _) => throw new InvalidOperationException("x")));
            Assert.Equal("WHATSAPP_ERROR", (await inesperado.EnviarTextoAsync("5491155551234", "hola")).ErrorCode);

            Assert.Equal("VALIDATION_ERROR", (await client.EnviarTextoAsync("", "hola")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await client.EnviarTextoAsync("5491155551234", " ")).ErrorCode);

            var sinConfig = CrearClienteWhatsApp(handler, CrearConfig(("WhatsApp:Habilitado", "false")));
            Assert.Equal("WHATSAPP_NOT_CONFIGURED", (await sinConfig.EnviarTextoAsync("5491155551234", "hola")).ErrorCode);
        }

        // ============================================================
        // Vinculación de teléfono
        // ============================================================

        [Fact]
        public async Task GenerarCodigo_Exitoso_GuardaHashYEnviaPorWhatsApp()
        {
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var result = await service.GenerarCodigoAsync("+54 9 11 5555-1234");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(Telefono, result.Data.TelefonoNormalizado);
            Assert.True(result.Data.Expira > TimeHelper.GetArgentinaTime());
            Assert.True(result.Data.Expira <= TimeHelper.GetArgentinaTime().AddMinutes(11));
            var enviado = Assert.Single(client.Enviados);
            Assert.Equal(Telefono, enviado.Telefono);
            Assert.Contains("código", enviado.Mensaje, StringComparison.OrdinalIgnoreCase);

            DbContext.ChangeTracker.Clear();
            var vinculo = await DbContext.VinculosWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoVinculoWhatsApp.Pendiente, vinculo.Estado);
            Assert.True(vinculo.Activo);
            Assert.Equal(1, vinculo.IdLicencia);
            Assert.Equal(1, vinculo.IdUsuario);
            Assert.False(string.IsNullOrWhiteSpace(vinculo.CodigoVerificacionHash));
            Assert.Equal(64, vinculo.CodigoVerificacionHash!.Length);
            Assert.DoesNotContain(vinculo.CodigoVerificacionHash, enviado.Mensaje);
        }

        [Fact]
        public async Task GenerarCodigo_ReutilizaPendienteDelMismoUsuarioYRechazaConflictos()
        {
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var primero = await service.GenerarCodigoAsync(Telefono);
            Assert.True(primero.Success);
            var hash1 = (await DbContext.VinculosWhatsApp.AsNoTracking().SingleAsync()).CodigoVerificacionHash;

            var segundo = await service.GenerarCodigoAsync(Telefono);
            Assert.True(segundo.Success, segundo.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var vinculos = await DbContext.VinculosWhatsApp.AsNoTracking().ToListAsync();
            Assert.Single(vinculos);
            Assert.NotEqual(hash1, vinculos[0].CodigoVerificacionHash);

            // Otro usuario de la misma licencia no puede usar el mismo teléfono.
            await AgregarVinculoAsync(10, 1, 2, "5491155559999", EstadoVinculoWhatsApp.Pendiente);
            var conflictoMismoUsuario = await service.GenerarCodigoAsync("5491155559999");
            Assert.False(conflictoMismoUsuario.Success);
            Assert.Equal("PHONE_IN_USE", conflictoMismoUsuario.ErrorCode);

            // Otra licencia con el teléfono activo colisiona.
            await AgregarVinculoAsync(11, 2, 99, "5491155558888", EstadoVinculoWhatsApp.Verificado);
            var conflictoOtraLicencia = await service.GenerarCodigoAsync("5491155558888");
            Assert.False(conflictoOtraLicencia.Success);
            Assert.Equal("PHONE_IN_USE", conflictoOtraLicencia.ErrorCode);
        }

        [Fact]
        public async Task GenerarCodigo_ValidacionesPlanTelefonoSinLicenciaYEnvioFallido()
        {
            await SembrarNucleoAsync(permiteWhatsApp: false);
            FakeUserContext user = new();
            var servicePlan = CrearWhatsAppService(userContext: user, client: new FakeWhatsAppCloudClient());
            Assert.Equal("VALIDATION_ERROR", (await servicePlan.GenerarCodigoAsync("123")).ErrorCode);
            Assert.Equal("PLAN_NOT_ALLOWED", (await servicePlan.GenerarCodigoAsync(Telefono)).ErrorCode);

            user.IdLicencia = null;
            Assert.Equal("NO_LICENSE", (await servicePlan.GenerarCodigoAsync(Telefono)).ErrorCode);

            await ClearDatabaseAsync();
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient { EnvioResultado = OperationResult.Failure("caido", "HTTP_ERROR") };
            var service = CrearWhatsAppService(client: client);
            var fallo = await service.GenerarCodigoAsync(Telefono);
            Assert.False(fallo.Success);
            Assert.Equal("WHATSAPP_SEND_FAILED", fallo.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var vinculo = await DbContext.VinculosWhatsApp.AsNoTracking().SingleAsync();
            Assert.False(vinculo.Activo);
            Assert.Equal(EstadoVinculoWhatsApp.Revocado, vinculo.Estado);
        }

        [Fact]
        public async Task VerificarCodigo_ExitosoRechazaReusoExpiradoEInvalido()
        {
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);
            var gen = await service.GenerarCodigoAsync(Telefono);
            Assert.True(gen.Success);
            var mensaje = client.Enviados.Last().Mensaje;
            var codigo = mensaje.Split(" es ")[1].Split('.')[0].Trim();

            var invalido = await service.VerificarCodigoAsync(Telefono, "ZZZZZZZZ");
            Assert.False(invalido.Success);
            Assert.Equal("INVALID_CODE", invalido.ErrorCode);

            var ok = await service.VerificarCodigoAsync(Telefono, codigo);
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal("Verificado", ok.Data.Estado);
            Assert.NotNull(ok.Data.FechaVerificacion);

            var reuso = await service.VerificarCodigoAsync(Telefono, codigo);
            Assert.False(reuso.Success);
            Assert.Equal("CODE_USED", reuso.ErrorCode);

            var noExiste = await service.VerificarCodigoAsync("5491100000000", "ABC");
            Assert.Equal("NOT_FOUND", noExiste.ErrorCode);

            // Expirado
            await AgregarVinculoAsync(20, 1, 1, "5491155557777", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("COD12345"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(-1));
            var expirado = await service.VerificarCodigoAsync("5491155557777", "COD12345");
            Assert.False(expirado.Success);
            Assert.Equal("CODE_EXPIRED", expirado.ErrorCode);

            // Estado revocado (activo true)
            await AgregarVinculoAsync(21, 1, 1, "5491155556666", EstadoVinculoWhatsApp.Revocado,
                hash: WhatsAppService.HashCodigo("COD99999"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            var revocado = await service.VerificarCodigoAsync("5491155556666", "COD99999");
            Assert.False(revocado.Success);
            Assert.Equal("INVALID_STATE", revocado.ErrorCode);

            Assert.Equal("VALIDATION_ERROR", (await service.VerificarCodigoAsync("123", "x")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.VerificarCodigoAsync(Telefono, " ")).ErrorCode);
        }

        [Fact]
        public async Task VerificarCodigo_AdministradorPuedeVerificarVinculoDeOtroUsuarioYColision()
        {
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(30, 1, 2, "5491155554444", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("ABCD1234"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            var admin = new FakeUserContext { User = new UserAuth { UserName = "admin", IdLicencia = 1, IdCampaña = 1, IdUsuario = 1, IdRol = Roles.Administrador, Moneda = Monedas.Peso } };
            var serviceAdmin = CrearWhatsAppService(userContext: admin);
            var ok = await serviceAdmin.VerificarCodigoAsync("5491155554444", "ABCD1234");
            Assert.True(ok.Success, ok.ErrorMessage);

            // Operador no puede verificar el vínculo de otro usuario.
            await AgregarVinculoAsync(31, 1, 2, "5491155553333", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("EFGH1234"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            var operador = new FakeUserContext { User = new UserAuth { UserName = "op", IdLicencia = 1, IdCampaña = 1, IdUsuario = 1, IdRol = Roles.Operador, Moneda = Monedas.Peso } };
            var serviceOp = CrearWhatsAppService(userContext: operador);
            Assert.Equal("NOT_FOUND", (await serviceOp.VerificarCodigoAsync("5491155553333", "EFGH1234")).ErrorCode);

            // Colisión cross-license al verificar (otra licencia ganó el teléfono).
            await AgregarVinculoAsync(32, 1, 1, "5491155552222", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("IJKL1234"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            await AgregarVinculoAsync(33, 2, 99, "5491155552222", EstadoVinculoWhatsApp.Verificado);
            var colision = await serviceAdmin.VerificarCodigoAsync("5491155552222", "IJKL1234");
            Assert.False(colision.Success);
            Assert.Equal("PHONE_IN_USE", colision.ErrorCode);

            var sinLicencia = new FakeUserContext { IdLicencia = null };
            Assert.Equal("NO_LICENSE", (await CrearWhatsAppService(userContext: sinLicencia).VerificarCodigoAsync("5491155552222", "x")).ErrorCode);
        }

        [Fact]
        public async Task Desvincular_PorIdYTelefono_RespetaRolEIdempotencia()
        {
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(40, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            var service = CrearWhatsAppService();

            var ok = await service.DesvincularAsync(null, Telefono);
            Assert.True(ok.Success, ok.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var v = await DbContext.VinculosWhatsApp.AsNoTracking().SingleAsync(x => x.Id == 40);
            Assert.False(v.Activo);
            Assert.Equal(EstadoVinculoWhatsApp.Revocado, v.Estado);

            // Idempotente por id.
            Assert.True((await service.DesvincularAsync(40, null)).Success);

            Assert.Equal("VALIDATION_ERROR", (await service.DesvincularAsync(null, null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.DesvincularAsync(null, "123")).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.DesvincularAsync(999, null)).ErrorCode);

            // Otro usuario no puede desvincular vínculo ajeno como Operador.
            await AgregarVinculoAsync(41, 1, 2, "5491155551111", EstadoVinculoWhatsApp.Verificado);
            var operador = new FakeUserContext { User = new UserAuth { UserName = "op", IdLicencia = 1, IdCampaña = 1, IdUsuario = 1, IdRol = Roles.Operador, Moneda = Monedas.Peso } };
            var serviceOp = CrearWhatsAppService(userContext: operador);
            Assert.Equal("NOT_FOUND", (await serviceOp.DesvincularAsync(41, null)).ErrorCode);

            var admin = new FakeUserContext { User = new UserAuth { UserName = "ad", IdLicencia = 1, IdCampaña = 1, IdUsuario = 1, IdRol = Roles.Administrador, Moneda = Monedas.Peso } };
            var serviceAdmin = CrearWhatsAppService(userContext: admin);
            Assert.True((await serviceAdmin.DesvincularAsync(41, null)).Success);

            var sinLicencia = new FakeUserContext { IdLicencia = null };
            Assert.Equal("NO_LICENSE", (await CrearWhatsAppService(userContext: sinLicencia).DesvincularAsync(40, null)).ErrorCode);
        }

        [Fact]
        public async Task ObtenerEstado_DevuelveVinculoCuposYConsumos()
        {
            await SembrarNucleoAsync(cupoWhatsApp: 30, cupoIA: 100);
            await AgregarVinculoAsync(50, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado,
                verificacion: Ahora);
            var consumo = CrearConsumoServicio();
            await consumo.RegistrarAsync("WhatsApp", 2, fecha: Ahora);
            await consumo.RegistrarAsync("IA", 3, 100, 50, 0.5m, Ahora);

            var service = CrearWhatsAppService();
            var estado = await service.ObtenerEstadoAsync();
            Assert.True(estado.Success, estado.ErrorMessage);
            Assert.True(estado.Data.Vinculado);
            Assert.Equal(Telefono, estado.Data.TelefonoNormalizado);
            Assert.Equal("Verificado", estado.Data.Estado);
            Assert.True(estado.Data.Activo);
            Assert.Equal(30, estado.Data.CupoWhatsAppMes);
            Assert.Equal(100, estado.Data.CupoIAMes);
            Assert.Equal(2, estado.Data.ConsumoWhatsAppMes);
            Assert.Equal(3, estado.Data.ConsumoIAMes);
            Assert.True(estado.Data.Configurado);
            Assert.True(estado.Data.PermiteWhatsApp);
            Assert.True(estado.Data.PermiteIA);
            Assert.Equal(ConsumoServicioService.ObtenerPeriodo(TimeHelper.GetArgentinaTime()), estado.Data.Periodo);

            // Sin vínculo
            await ClearDatabaseAsync();
            await SembrarNucleoAsync();
            var sin = await CrearWhatsAppService().ObtenerEstadoAsync();
            Assert.False(sin.Data.Vinculado);
            Assert.Equal("SinVinculo", sin.Data.Estado);

            var sinLicencia = new FakeUserContext { IdLicencia = null };
            Assert.Equal("NO_LICENSE", (await CrearWhatsAppService(userContext: sinLicencia).ObtenerEstadoAsync()).ErrorCode);
        }

        // ============================================================
        // Consumo y JSON del borrador
        // ============================================================

        [Fact]
        public async Task ConsumoServicio_RegistraUpsertYValidaEntradas()
        {
            var service = CrearConsumoServicio();
            var fecha = new DateTime(2026, 12, 26);
            var r1 = await service.RegistrarAsync("WhatsApp", 1, fecha: fecha);
            Assert.True(r1.Success, r1.ErrorMessage);
            var r2 = await service.RegistrarAsync("WhatsApp", 2, 10, 5, 0.25m, fecha);
            Assert.True(r2.Success, r2.ErrorMessage);
            Assert.Equal(3, r2.Data.Cantidad);
            Assert.Equal(10, r2.Data.TokensEntrada);
            Assert.Equal(5, r2.Data.TokensSalida);
            Assert.Equal(0.25m, r2.Data.CostoEstimadoUsd);

            var resumen = await service.ObtenerConsumoAsync("WhatsApp", fecha);
            Assert.Equal("202612", resumen.Data.Periodo);
            Assert.Equal(3, resumen.Data.Cantidad);

            var vacio = await service.ObtenerConsumoAsync("IA", fecha);
            Assert.Equal(0, vacio.Data.Cantidad);

            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("", 1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("IA", -1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("IA", 0, 0, 0, 0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("IA", 1, -1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("IA", 1, 0, -1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.RegistrarAsync("IA", 1, 0, 0, -1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ObtenerConsumoAsync("")).ErrorCode);
        }

        [Fact]
        public void CapturaBorradorJson_SerializaDeserializaYValidaEsquema()
        {
            var dto = BorradorPulverizacion();
            dto.Faltantes = new List<string> { "dosis" };
            var json = CapturaBorradorJson.Serializar(dto);
            Assert.Contains("\"tipoLabor\":\"Pulverizacion\"", json);

            var leido = CapturaBorradorJson.Deserializar(json);
            Assert.NotNull(leido);
            Assert.Equal("Glifosato", leido!.Producto);
            Assert.Null(CapturaBorradorJson.Deserializar(null));
            Assert.Null(CapturaBorradorJson.Deserializar(""));
            Assert.Null(CapturaBorradorJson.Deserializar("no-json"));
            Assert.Null(CapturaBorradorJson.Deserializar("null"));
            Assert.Null(CapturaBorradorJson.Deserializar("""{"dosis":-1}"""));
            Assert.Null(CapturaBorradorJson.Deserializar("""{"faltantes":[""]}"""));
            Assert.Null(CapturaBorradorJson.Deserializar("""{"ambiguedades":[""]}"""));

            Assert.False(CapturaBorradorJson.EsEsquemaValido(null!));
            var negativo = new BorradorCapturaDto { Volumen = -1 };
            Assert.False(CapturaBorradorJson.EsEsquemaValido(negativo));
            Assert.False(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto { Cantidad = -1 }));
            Assert.False(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto { Superficie = -1 }));
            Assert.False(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto { Densidad = -1 }));
            Assert.False(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto { Costo = -1 }));
            Assert.False(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto { CantidadProductoStock = -1 }));
            Assert.True(CapturaBorradorJson.EsEsquemaValido(new BorradorCapturaDto()));
        }

        // ============================================================
        // Proveedor IA (transcripción y extracción HTTP con fallback)
        // ============================================================

        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler);
        }

        [Fact]
        public async Task TranscripcionAudioService_ValidaConfiguracionYErrores()
        {
            var sinConfig = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}")))),
                CrearConfig(("IA:Habilitado", "false")),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("VALIDATION_ERROR", (await sinConfig.TranscribirAsync(Array.Empty<byte>(), "audio/ogg")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await sinConfig.TranscribirAsync(new byte[] { 1 }, "image/png")).ErrorCode);
            Assert.Equal("IA_NOT_CONFIGURED", (await sinConfig.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var ok = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((req, _) =>
                {
                    Assert.Contains("audio/transcriptions", req.RequestUri!.AbsoluteUri);
                    Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"text":" hola mundo "}"""));
                })),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            var r = await ok.TranscribirAsync(new byte[] { 1, 2 }, "audio/wav");
            Assert.True(r.Success, r.ErrorMessage);
            Assert.Equal("hola mundo", r.Data.Texto);

            var mp3 = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"text":"x"}""")))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.True((await mp3.TranscribirAsync(new byte[] { 1 }, "audio/mpeg")).Success);

            var httpError = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_ERROR", (await httpError.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var sinTexto = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"text":" "}""")))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_ERROR", (await sinTexto.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var badJson = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "no-json")))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_ERROR", (await badJson.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var timeout = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => throw new TaskCanceledException())),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("TIMEOUT", (await timeout.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var red = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => throw new HttpRequestException("x"))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_ERROR", (await red.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);

            var inesperado = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler((_, _) => throw new InvalidOperationException("x"))),
                ConfigWhatsAppHabilitado(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_ERROR", (await inesperado.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);
        }

        [Fact]
        public async Task ExtraccionLaborIAService_UsaProveedorHttpOFallbackPorReglas()
        {
            var request = new ExtraccionLaborRequest
            {
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                FechaReferencia = Ahora,
                Catalogos = new CatalogosIA
                {
                    Lotes = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Lote 3" } },
                    ProductosAgroquimicos = new List<ItemCatalogoIA> { new() { Id = 1, Nombre = "Glifosato" } }
                }
            };

            // Sin configurar -> reglas.
            var sinConfig = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler((_, _) => throw new Exception("no se debe llamar"))),
                CrearConfig(("IA:Habilitado", "false")),
                NullLogger<ExtraccionLaborIAService>.Instance);
            var fallback = await sinConfig.ExtraerAsync(request);
            Assert.True(fallback.Success);
            Assert.Equal("Reglas", fallback.Data.Proveedor);
            Assert.Equal("Pulverizacion", fallback.Data.Borrador.TipoLabor);

            // Proveedor exitoso con JSON envuelto en fence.
            var okJson = """
                {"choices":[{"message":{"content":"```json\n{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\",\"lote\":\"Lote 3\",\"producto\":\"Glifosato\",\"dosis\":2}\n```"}}],"usage":{"prompt_tokens":12,"completion_tokens":8}}
                """;
            var ok = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler((req, _) =>
                {
                    Assert.Contains("chat/completions", req.RequestUri!.AbsoluteUri);
                    Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
                    Assert.Contains("modelo", req.Content!.ReadAsStringAsync().Result);
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK, okJson));
                })),
                ConfigWhatsAppHabilitado(),
                NullLogger<ExtraccionLaborIAService>.Instance);
            var okResult = await ok.ExtraerAsync(new ExtraccionLaborRequest
            {
                Texto = "texto",
                Imagen = new byte[] { 1, 2 },
                ImagenContentType = "image/png",
                FechaReferencia = Ahora,
                Catalogos = request.Catalogos
            });
            Assert.True(okResult.Success);
            Assert.Equal("IA", okResult.Data.Proveedor);
            Assert.Equal(12, okResult.Data.TokensEntrada);
            Assert.Equal(8, okResult.Data.TokensSalida);
            Assert.Equal(2m, okResult.Data.Borrador.Dosis);

            // Imagen sin content type -> default image/jpeg en prompt; respuesta HTTP con mal estado -> reglas.
            var httpError = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)))),
                ConfigWhatsAppHabilitado(),
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rError = await httpError.ExtraerAsync(new ExtraccionLaborRequest
            {
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Imagen = new byte[] { 1 },
                FechaReferencia = Ahora,
                Catalogos = request.Catalogos
            });
            Assert.True(rError.Success);
            Assert.Equal("Reglas", rError.Data.Proveedor);

            // Contenido vacío -> fallback con tokens.
            var vacio = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"usage":{"prompt_tokens":5,"completion_tokens":1}}""")))),
                ConfigWhatsAppHabilitado(),
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rVacio = await vacio.ExtraerAsync(request);
            Assert.Equal("Reglas", rVacio.Data.Proveedor);
            Assert.Equal(5, rVacio.Data.TokensEntrada);

            // JSON inválido -> fallback.
            var badJson = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"choices":[{"message":{"content":"no-json"}}],"usage":{"prompt_tokens":"3","completion_tokens":"x"}}""")))),
                ConfigWhatsAppHabilitado(),
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rBad = await badJson.ExtraerAsync(request);
            Assert.Equal("Reglas", rBad.Data.Proveedor);
            Assert.Equal(3, rBad.Data.TokensEntrada);

            // Timeout / red / respuesta inválida / excepción -> fallback.
            foreach (var handler in new HttpMessageHandler[]
                     {
                         new StubHandler((_, _) => throw new TaskCanceledException()),
                         new StubHandler((_, _) => throw new HttpRequestException("x")),
                         new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "no-json"))),
                         new StubHandler((_, _) => throw new InvalidOperationException("x"))
                     })
            {
                var svc = new ExtraccionLaborIAService(
                    new StubHttpClientFactory(handler),
                    ConfigWhatsAppHabilitado(),
                    NullLogger<ExtraccionLaborIAService>.Instance);
                var res = await svc.ExtraerAsync(request);
                Assert.True(res.Success);
                Assert.Equal("Reglas", res.Data.Proveedor);
            }

            // choices no array / sin content / content no string.
            foreach (var json in new[]
                     {
                         """{"choices":[]}""",
                         """{"choices":[{"message":{"content":5}}]}""",
                         """{"choices":"x"}""",
                         "[]"
                     })
            {
                var svc = new ExtraccionLaborIAService(
                    new StubHttpClientFactory(new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, json)))),
                    ConfigWhatsAppHabilitado(),
                    NullLogger<ExtraccionLaborIAService>.Instance);
                var res = await svc.ExtraerAsync(request);
                Assert.Equal("Reglas", res.Data.Proveedor);
            }
        }
    }
}
