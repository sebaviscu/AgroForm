using System.Net;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2RevisorFixesTests : Fase2TestBase
    {
        private sealed class FakeProveedorAsistente : IDocumentoIAProviderService, IDocumentoIAProviderConUso
        {
            public bool Habilitado => true;
            public bool ProveedorRemotoConfigurado { get; set; } = true;
            public int MaxBytes => 5 * 1024 * 1024;
            public int TimeoutSeconds => 30;
            public string Intencion { get; set; } = "BorrarTodo";
            public bool Exito { get; set; } = true;
            public UsoIAServicio Uso { get; set; } = new()
            {
                TokensEntrada = 10,
                TokensSalida = 5,
                CostoEstimadoUsd = 0.12m
            };

            public Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
                string pregunta, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                    new ClasificacionAsistenteDto { Intencion = Intencion }));

            public Task<OperationResult<ResultadoClasificacionConUso>> ClasificarIntencionConUsoAsync(
                string pregunta, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoClasificacionConUso>.SuccessResult(
                    new ResultadoClasificacionConUso
                    {
                        Clasificacion = new ClasificacionAsistenteDto { Intencion = Intencion },
                        Uso = Uso,
                        Exito = Exito,
                        ErrorMessage = Exito ? null : "La respuesta del proveedor de IA es inválida.",
                        ErrorCode = Exito ? null : "RESPUESTA_IA_INVALIDA"
                    }));

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerConUsoAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoConUso>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerDesdeTextoConUsoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoConUso>.Failure("no", "PROVEEDOR_ERROR"));
        }

        private sealed class StubFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(_handler(request));
        }

        private static IUserContext UsuarioAdmin()
        {
            var mock = new Mock<IUserContext>();
            var auth = new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = 1,
                IdCampaña = 1,
                IdRol = Roles.Administrador,
                UserName = "admin",
                Moneda = Monedas.Peso
            };
            mock.SetupGet(x => x.IdLicencia).Returns(1);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(1);
            mock.SetupGet(x => x.UserName).Returns("admin");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(false);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private async Task SembrarLicenciaParaAsistenteAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = "Premium",
                Nombre = "Premium",
                PermiteIA = true,
                CupoIAMes = 30,
                Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 1
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 1",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-1)
            });
        }

        private static string EnvelopeChat(string contenido, string usageJson)
            => $$"""
            {
              "choices": [{ "message": { "content": {{JsonSerializer.Serialize(contenido)}} } }],
              "usage": {{usageJson}}
            }
            """;

        [Fact]
        public async Task Asistente_ProveedorRemotoConIntencionInvalida_RegistraConsumoAntesDelRetorno()
        {
            await SembrarLicenciaParaAsistenteAsync();
            var provider = new FakeProveedorAsistente { Intencion = "BorrarTodo" };
            var service = new AsistenteIAService(
                Uow,
                NullLogger<AsistenteIAService>.Instance,
                Contexto,
                CrearConfig(("AsistenteIA:Habilitado", "true")),
                provider,
                TenantAccessor);

            var result = await service.ConsultarAsync(new ConsultaAsistenteRequest { Pregunta = "hola" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Desconocida", result.Data!.Intencion);
            DbContext.ChangeTracker.Clear();
            var consumo = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(1, consumo.Cantidad);
            Assert.Equal(10, consumo.TokensEntrada);
            Assert.Equal(5, consumo.TokensSalida);
            Assert.Equal(0.12m, consumo.CostoEstimadoUsd);
        }

        [Fact]
        public async Task Asistente_ProveedorRemotoConExitoFalse_PreservaUsoYLoRegistra()
        {
            await SembrarLicenciaParaAsistenteAsync();
            var provider = new FakeProveedorAsistente { Exito = false };
            var service = new AsistenteIAService(
                Uow,
                NullLogger<AsistenteIAService>.Instance,
                Contexto,
                CrearConfig(("AsistenteIA:Habilitado", "true")),
                provider,
                TenantAccessor);

            var result = await service.ConsultarAsync(new ConsultaAsistenteRequest { Pregunta = "hola" });

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var consumo = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(1, consumo.Cantidad);
            Assert.Equal(10, consumo.TokensEntrada);
            Assert.Equal(0.12m, consumo.CostoEstimadoUsd);
        }

        [Fact]
        public async Task DocumentoIAProvider_ParseoInvalidoConUsage_PreservaUsoYPermiteRegistrarlo()
        {
            var config = CrearConfig(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-x"),
                ("IA:Precios:EntradaUsdPor1K", "0.1"),
                ("IA:Precios:SalidaUsdPor1K", "0.2"));
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    EnvelopeChat("no-json", """{"prompt_tokens":200,"completion_tokens":100}"""),
                    Encoding.UTF8,
                    "application/json")
            });
            var provider = new DocumentoIAProviderService(
                config,
                new StubFactory(handler),
                NullLogger<DocumentoIAProviderService>.Instance);

            var conUso = await provider.ExtraerConUsoAsync("remito.pdf", "application/pdf", new byte[] { 1 }, null);

            Assert.True(conUso.Success, conUso.ErrorMessage);
            Assert.False(conUso.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", conUso.Data.ErrorCode);
            Assert.Equal(200, conUso.Data.Uso.TokensEntrada);
            Assert.Equal(100, conUso.Data.Uso.TokensSalida);
            Assert.Equal(0.04m, conUso.Data.Uso.CostoEstimadoUsd);

            var contrato = await provider.ExtraerAsync("remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(contrato.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", contrato.ErrorCode);

            var clasificacion = await provider.ClasificarIntencionConUsoAsync("stock bajo");
            Assert.True(clasificacion.Success, clasificacion.ErrorMessage);
            Assert.False(clasificacion.Data!.Exito);
            Assert.Equal(200, clasificacion.Data.Uso.TokensEntrada);
            Assert.Equal("RESPUESTA_IA_INVALIDA", clasificacion.Data.ErrorCode);
        }

        [Fact]
        public async Task WhatsApp_AudioTranscritoConExtraccionFallida_RegistraTokensDeTranscripcion()
        {
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(1, 1, 1, "5491155551234", EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var transcripcion = new FakeTranscripcion();
            var extractor = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.Failure("proveedor caído")
            };
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client, transcripcion: transcripcion, extractor: extractor);
            var payload = """
            {"entry":[{"changes":[{"value":{"messages":[{"id":"audio-fix-1","from":"5491155551234","type":"audio","audio":{"id":"media-1","mime_type":"audio/ogg"}}]}}]}]}
            """;

            var result = await service.ProcesarWebhookAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
            Assert.Equal(1, consumos.Single(c => c.Servicio == "WhatsApp").Cantidad);
            var ia = consumos.Single(c => c.Servicio == "IA");
            Assert.Equal(1, ia.Cantidad);
            Assert.Equal(11, ia.TokensEntrada);
            Assert.Equal(7, ia.TokensSalida);
            Assert.Equal(0.01m, ia.CostoEstimadoUsd);
            Assert.Equal(EstadoCaptura.Error, (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync()).Estado);
        }

        [Fact]
        public async Task UsuarioService_UpdateRangeYPapelDeRol_PersistenClienteEInvalidanSesion()
        {
            await AddTestDataAsync(new ClienteAsesor { Id = 10, IdLicencia = 1, Nombre = "A", Activo = true });
            await AddTestDataAsync(new ClienteAsesor { Id = 11, IdLicencia = 1, Nombre = "B", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 5,
                IdLicencia = 1,
                Nombre = "Productor",
                Email = "productor@test.com",
                Rol = Roles.Productor,
                IdClienteAsesor = 10,
                Activo = true,
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>()
            });
            DbContext.ChangeTracker.Clear();

            var invalidacion = new Mock<ISesionInvalidacionService>();
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCreacionUsuarioAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var service = new UsuarioService(
                Uow,
                NullLogger<ServiceBase<Usuario>>.Instance,
                UsuarioAdmin(),
                TenantAccessor,
                plan.Object,
                invalidacion.Object);

            var rango = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 5,
                    IdLicencia = 1,
                    Nombre = "Productor",
                    Email = "productor@test.com",
                    Rol = Roles.Productor,
                    IdClienteAsesor = 11,
                    Activo = true,
                    PasswordHash = "hash",
                    PasswordSalt = Array.Empty<byte>()
                }
            });

            Assert.True(rango.Success, rango.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(11, (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(5), Times.Once);

            var cambioRol = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                IdLicencia = 1,
                Nombre = "Productor",
                Email = "productor@test.com",
                Rol = Roles.Administrador,
                Activo = true,
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>()
            });

            Assert.True(cambioRol.Success, cambioRol.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null((await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(5), Times.AtLeast(2));
        }

        [Fact]
        public async Task DocumentoIAProvider_ChoicesSinMessageConUsage_PreservaUsoEnFallo()
        {
            var config = CrearConfig(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-x"),
                ("IA:Precios:EntradaUsdPor1K", "0.1"),
                ("IA:Precios:SalidaUsdPor1K", "0.2"));
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {"choices":[{"finish_reason":"content_filter"}],"usage":{"prompt_tokens":120,"completion_tokens":30}}
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
            var provider = new DocumentoIAProviderService(
                config,
                new StubFactory(handler),
                NullLogger<DocumentoIAProviderService>.Instance);

            var conUso = await provider.ExtraerConUsoAsync(
                "remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(conUso.Success, conUso.ErrorMessage);
            Assert.False(conUso.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", conUso.Data.ErrorCode);
            Assert.Equal(120, conUso.Data.Uso.TokensEntrada);
            Assert.Equal(30, conUso.Data.Uso.TokensSalida);
            Assert.Equal(0.018m, conUso.Data.Uso.CostoEstimadoUsd);

            var contrato = await provider.ExtraerAsync("remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(contrato.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", contrato.ErrorCode);
        }

        [Fact]
        public async Task Transcripcion_SinTextoConUsage_ExponeUsoEnData()
        {
            var config = CrearConfig(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:TranscripcionModelo", "whisper-1"),
                ("IA:TimeoutSeconds", "5"));
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"usage":{"prompt_tokens":150,"completion_tokens":0}}""",
                    Encoding.UTF8,
                    "application/json")
            });
            var service = new TranscripcionAudioService(
                new StubFactory(handler),
                config,
                NullLogger<TranscripcionAudioService>.Instance);

            var resultado = await service.TranscribirAsync(new byte[] { 1, 2, 3 }, "audio/ogg");

            Assert.False(resultado.Success);
            Assert.Equal("IA_ERROR", resultado.ErrorCode);
            Assert.NotNull(resultado.Data);
            Assert.Equal(150, resultado.Data.TokensEntrada);
            Assert.Equal(0, resultado.Data.TokensSalida);
        }

        [Fact]
        public async Task WhatsApp_AudioTranscripcionFallidaConUso_RegistraConsumoIA()
        {
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(1, 1, 1, "5491155551234", EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var transcripcion = new FakeTranscripcion
            {
                Resultado = new OperationResult<ResultadoTranscripcion>
                {
                    Success = false,
                    ErrorCode = "IA_ERROR",
                    ErrorMessage = "sin texto",
                    Data = new ResultadoTranscripcion
                    {
                        TokensEntrada = 40,
                        TokensSalida = 0,
                        CostoEstimadoUsd = 0.03m
                    }
                }
            };
            var extractor = new FakeExtractor();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client, transcripcion: transcripcion, extractor: extractor);
            var payload = """
            {"entry":[{"changes":[{"value":{"messages":[{"id":"audio-fix-2","from":"5491155551234","type":"audio","audio":{"id":"media-2","mime_type":"audio/ogg"}}]}}]}]}
            """;

            var result = await service.ProcesarWebhookAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Empty(extractor.Pedidos);
            DbContext.ChangeTracker.Clear();
            var ia = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(1, ia.Cantidad);
            Assert.Equal(40, ia.TokensEntrada);
            Assert.Equal(0.03m, ia.CostoEstimadoUsd);
            Assert.Equal(EstadoCaptura.Error, (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync()).Estado);
        }

        [Fact]
        public async Task WhatsApp_AudioTranscritoYSinCampaniaActiva_RegistraConsumoAntesDeFallar()
        {
            await SembrarNucleoAsync(crearCampania: false);
            await AgregarVinculoAsync(1, 1, 1, "5491155551234", EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var transcripcion = new FakeTranscripcion();
            var extractor = new FakeExtractor();
            var service = CrearWhatsAppService(
                client: new FakeWhatsAppCloudClient(), transcripcion: transcripcion, extractor: extractor);
            var payload = """
            {"entry":[{"changes":[{"value":{"messages":[{"id":"audio-fix-3","from":"5491155551234","type":"audio","audio":{"id":"media-3","mime_type":"audio/ogg"}}]}}]}]}
            """;

            var result = await service.ProcesarWebhookAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Empty(extractor.Pedidos);
            DbContext.ChangeTracker.Clear();
            var ia = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(1, ia.Cantidad);
            Assert.Equal(11, ia.TokensEntrada);
            Assert.Equal(7, ia.TokensSalida);
            Assert.Equal(0.01m, ia.CostoEstimadoUsd);
            Assert.Equal(EstadoCaptura.Error, (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync()).Estado);
        }
    }
}
