using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

namespace AgroForm.Tests.Services
{
    public class Fase2PushTests : ServiceTestBase
    {
        private readonly IUnitOfWork _uow;

        public Fase2PushTests()
        {
            _uow = GetService<IUnitOfWork>();
        }

        private static IConfiguration Config(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        private static IUserContext UserContext(int idUsuario = 1, int? idLicencia = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdUsuario).Returns(idUsuario);
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            return mock.Object;
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Licencia 2", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Uno",
                Email = "u1@test.local",
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Dos",
                Email = "u2@test.local",
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                Activo = true
            });
        }

        private SuscripcionPushService CrearServicio(IConfiguration? config = null, IUserContext? user = null)
            => new(
                _uow,
                Mock.Of<ILogger<ServiceBase<SuscripcionPush>>>(),
                user ?? UserContext(),
                config ?? Config(new Dictionary<string, string?> { ["WebPush:PublicKey"] = "clave-publica" }));

        // ============================================================
        // SuscripcionPushService
        // ============================================================

        [Fact]
        public async Task VapidPublicKey_DevuelveConfiguradaOVacia()
        {
            var servicio = CrearServicio(Config(new Dictionary<string, string?> { ["WebPush:PublicKey"] = "  abc  " }));
            var result = await servicio.ObtenerVapidPublicKeyAsync();
            Assert.True(result.Success);
            Assert.Equal("abc", result.Data);

            var vacio = CrearServicio(Config(new Dictionary<string, string?>()));
            var resultVacio = await vacio.ObtenerVapidPublicKeyAsync();
            Assert.True(resultVacio.Success);
            Assert.Equal(string.Empty, resultVacio.Data);
        }

        [Fact]
        public async Task Suscribir_RequestInvalido_ValidaCamposYLongitudes()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "ftp://push.test/a",
                P256dh = "p",
                Auth = "a"
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/" + new string('a', 2040),
                P256dh = "p",
                Auth = "a"
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "",
                Auth = "a"
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = new string('p', 513),
                Auth = "a"
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = ""
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = new string('a', 257)
            })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = "a"
            }, new string('u', 301))).ErrorCode);

            var sinUsuario = CrearServicio(user: UserContext(idUsuario: 0));
            Assert.Equal("VALIDATION_ERROR", (await sinUsuario.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = "a"
            })).ErrorCode);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("/relativo")]
        [InlineData("ftp://push.test/a")]
        [InlineData("http://push.test/a")]
        [InlineData("https://localhost/a")]
        [InlineData("https://127.0.0.1/a")]
        [InlineData("https://10.0.0.1/a")]
        [InlineData("https://169.254.169.254/latest/meta-data/")]
        [InlineData("https://[::1]/a")]
        [InlineData("https://interno.local/a")]
        [InlineData("https://push.test/con espacio")]
        [InlineData("https://push.test/control\u0001")]
        public void EsEndpointValido_Invalido(string? endpoint)
        {
            Assert.False(SuscripcionPushService.EsEndpointValido(endpoint));
        }

        [Fact]
        public async Task Suscribir_CreaConHashSha256YUsuarioDeSesion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var endpoint = "https://push.test/sub-1";

            var result = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "  " + endpoint + "  ",
                P256dh = " p256dh ",
                Auth = " auth "
            }, "Mozilla/5.0");

            Assert.True(result.Success);
            Assert.True(result.Data!.Activa);
            Assert.Null(result.Data.FechaBaja);
            Assert.Equal("Mozilla/5.0", result.Data.UserAgent);
            Assert.NotNull(result.Data.FechaAlta);

            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Set<SuscripcionPush>().FirstAsync(s => s.IdLicencia == 1);
            var hashEsperado = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint))).ToLowerInvariant();
            Assert.Equal(hashEsperado, guardada.EndpointHash);
            Assert.Equal(64, guardada.EndpointHash.Length);
            Assert.Equal(1, guardada.IdUsuario);
            Assert.Equal("p256dh", guardada.P256dh);
        }

        [Fact]
        public async Task Suscribir_EndpointDuplicadoActualizaReactivaCambiaUsuario()
        {
            await SembrarBaseAsync();
            var endpoint = "https://push.test/sub-1";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 2,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "viejo",
                Auth = "viejo",
                Activa = false,
                FechaBaja = new DateTime(2026, 1, 1)
            });

            var servicio = CrearServicio(user: UserContext(1));
            var result = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = endpoint,
                P256dh = "nuevo",
                Auth = "nuevo"
            });

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Id);
            Assert.True(result.Data.Activa);
            Assert.Null(result.Data.FechaBaja);

            DbContext.ChangeTracker.Clear();
            var filas = await DbContext.Set<SuscripcionPush>().Where(s => s.IdLicencia == 1).ToListAsync();
            var unica = Assert.Single(filas);
            Assert.Equal(1, unica.IdUsuario);
            Assert.Equal("nuevo", unica.P256dh);
            Assert.True(unica.Activa);
        }

        [Fact]
        public async Task Suscribir_MismoEndpointEnOtraLicencia_SePermite()
        {
            await SembrarBaseAsync();
            var endpoint = "https://push.test/compartido";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 2,
                IdUsuario = 3,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "ajena",
                Auth = "ajena",
                Activa = true
            });

            var servicio = CrearServicio();
            var result = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = endpoint,
                P256dh = "propia",
                Auth = "propia"
            });

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var filas = await DbContext.Set<SuscripcionPush>().Where(s => s.EndpointHash == SuscripcionPushService.CalcularHashEndpoint(endpoint)).ToListAsync();
                Assert.Equal(2, filas.Count);
                Assert.Equal("propia", filas.Single(s => s.IdLicencia == 1).P256dh);
                Assert.Equal("ajena", filas.Single(s => s.IdLicencia == 2).P256dh);
            }
        }

        [Fact]
        public async Task Desuscribir_InvalidaNoEncontradaYAjeno()
        {
            await SembrarBaseAsync();
            var endpoint = "https://push.test/ajena";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 2,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p",
                Auth = "a",
                Activa = true
            });
            var servicio = CrearServicio(user: UserContext(1));

            Assert.Equal("VALIDATION_ERROR", (await servicio.DesuscribirAsync(null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = "bad" })).ErrorCode);
            Assert.Equal("NOT_FOUND", (await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = "https://push.test/no-existe" })).ErrorCode);

            // Endpoint de otro usuario: se deniega como no encontrado y no se desactiva.
            var ajena = await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = endpoint });
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Set<SuscripcionPush>().FirstAsync(s => s.Id == 1)).Activa);
        }

        [Fact]
        public async Task Desuscribir_PropiaMarcaBajaYEsIdempotente()
        {
            await SembrarBaseAsync();
            var endpoint = "https://push.test/propia";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p",
                Auth = "a",
                Activa = true
            });
            var servicio = CrearServicio(user: UserContext(1));

            var ok = await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = endpoint });
            Assert.True(ok.Success);

            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Set<SuscripcionPush>().FirstAsync(s => s.Id == 1);
            Assert.False(guardada.Activa);
            Assert.NotNull(guardada.FechaBaja);

            var segunda = await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = endpoint });
            Assert.True(segunda.Success);
        }

        [Fact]
        public async Task Listar_DevuelveSoloDelUsuarioActual()
        {
            await SembrarBaseAsync();
            for (var i = 1; i <= 3; i++)
            {
                var endpoint = $"https://push.test/{i}";
                await AddTestDataAsync(new SuscripcionPush
                {
                    Id = i,
                    IdLicencia = 1,
                    IdUsuario = i == 3 ? 2 : 1,
                    Endpoint = endpoint,
                    EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                    P256dh = "p",
                    Auth = "a",
                    Activa = i != 2
                });
            }
            var servicio = CrearServicio(user: UserContext(1));
            var result = await servicio.ListarAsync();
            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Count);
            Assert.All(result.Data!, s => Assert.True(s.Id == 1 || s.Id == 2));
        }

        // ============================================================
        // WebPushSenderService
        // ============================================================

        private sealed class CapturaHttp
        {
            public string Method { get; set; } = string.Empty;
            public string Uri { get; set; } = string.Empty;
            public Dictionary<string, string> Headers { get; set; } = new();
            public Dictionary<string, string> ContentHeaders { get; set; } = new();
            public byte[] Body { get; set; } = Array.Empty<byte>();
        }

        private sealed class HandlerFake : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public List<CapturaHttp> Capturas { get; } = new();

            public HandlerFake(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var captura = new CapturaHttp
                {
                    Method = request.Method.Method,
                    Uri = request.RequestUri!.ToString()
                };
                foreach (var h in request.Headers)
                    captura.Headers[h.Key] = string.Join(",", h.Value);
                if (request.Content != null)
                {
                    foreach (var h in request.Content.Headers)
                        captura.ContentHeaders[h.Key] = string.Join(",", h.Value);
                    captura.Body = await request.Content.ReadAsByteArrayAsync(cancellationToken);
                }
                Capturas.Add(captura);
                return _responder(request);
            }
        }

        private sealed class FactoryFake : IHttpClientFactory
        {
            private readonly HandlerFake _handler;
            public FactoryFake(HandlerFake handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed record ClavesRaw(string PublicKey, string PrivateKey, byte[] PublicRaw, byte[] PrivateRaw, ECParameters Parameters);

        private static ClavesRaw GenerarParP256()
        {
            using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var p = ecdh.ExportParameters(true);
            var raw = new byte[65];
            raw[0] = 0x04;
            Buffer.BlockCopy(p.Q.X!, 0, raw, 1, 32);
            Buffer.BlockCopy(p.Q.Y!, 0, raw, 33, 32);
            var priv = p.D!;
            return new ClavesRaw(
                WebPushSenderService.CodificarBase64Url(raw),
                WebPushSenderService.CodificarBase64Url(priv),
                raw,
                priv,
                new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = priv, Q = p.Q });
        }

        private static (WebPushSenderService Servicio, HandlerFake Handler, ClavesRaw Vapid, ClavesRaw Receptor, byte[] Auth)
            CrearSender(Func<HttpRequestMessage, HttpResponseMessage>? responder = null, bool habilitado = true)
        {
            var vapid = GenerarParP256();
            var receptor = GenerarParP256();
            var auth = RandomNumberGenerator.GetBytes(16);
            var handler = new HandlerFake(responder ?? (_ => new HttpResponseMessage(HttpStatusCode.Created)));
            var config = Config(new Dictionary<string, string?>
            {
                ["WebPush:Habilitado"] = habilitado ? "true" : "false",
                ["WebPush:PublicKey"] = vapid.PublicKey,
                ["WebPush:PrivateKey"] = vapid.PrivateKey,
                ["WebPush:Subject"] = "mailto:alertas@rindecampo.test",
                ["WebPush:TimeoutSeconds"] = "5",
                ["WebPush:TTL"] = "3600"
            });
            var servicio = new WebPushSenderService(
                new FactoryFake(handler),
                config,
                Mock.Of<ILogger<WebPushSenderService>>());
            return (servicio, handler, vapid, receptor, auth);
        }

        private static SuscripcionPush SuscripcionCon(ClavesRaw receptor, byte[] auth)
            => new()
            {
                Id = 1,
                Endpoint = "https://push.example.test/send/abc",
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint("https://push.example.test/send/abc"),
                P256dh = receptor.PublicKey,
                Auth = WebPushSenderService.CodificarBase64Url(auth),
                Activa = true
            };

        [Fact]
        public async Task WebPush_EnviaCifradoAes128GcmYVapidFirmado()
        {
            var (servicio, handler, vapid, receptor, auth) = CrearSender();

            var result = await servicio.EnviarAsync(
                SuscripcionCon(receptor, auth),
                "Alerta de helada",
                "Mínima -2 °C en Campo Norte",
                "/Alertas/Index");

            Assert.True(result.Exito);
            Assert.Equal(201, result.StatusCode);
            var captura = Assert.Single(handler.Capturas);
            Assert.Equal("POST", captura.Method);
            Assert.Equal("https://push.example.test/send/abc", captura.Uri);
            Assert.StartsWith("vapid t=", captura.Headers["Authorization"]);
            Assert.Contains(", k=" + vapid.PublicKey, captura.Headers["Authorization"]);
            Assert.Equal("3600", captura.Headers["TTL"]);
            Assert.Equal("normal", captura.Headers["Urgency"]);
            Assert.Equal("application/octet-stream", captura.ContentHeaders["Content-Type"]);
            Assert.Contains("aes128gcm", captura.ContentHeaders["Content-Encoding"]);

            var body = captura.Body;
            Assert.True(body.Length > 16 + 4 + 1 + 65 + 16);
            var salt = body[..16];
            var rs = (body[16] << 24) | (body[17] << 16) | (body[18] << 8) | body[19];
            Assert.Equal(4096, rs);
            Assert.Equal(65, body[20]);
            var asPublic = body[21..86];
            var ciphertext = body[86..^16];
            var tag = body[^16..];

            // Descifra con la clave privada del receptor para validar RFC 8291.
            var parametrosReceptor = new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = receptor.PrivateRaw,
                Q = new ECPoint
                {
                    X = receptor.PublicRaw[1..33],
                    Y = receptor.PublicRaw[33..65]
                }
            };
            using var receptorEcdh = ECDiffieHellman.Create(parametrosReceptor);
            using var emisorPub = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = asPublic[1..33], Y = asPublic[33..65] }
            });
            var ecdh = receptorEcdh.DeriveRawSecretAgreement(emisorPub.PublicKey);
            var prkKey = HKDF.Extract(HashAlgorithmName.SHA256, ecdh, auth);
            var keyInfo = new byte[14 + 65 + 65];
            Encoding.ASCII.GetBytes("WebPush: info\0").CopyTo(keyInfo, 0);
            Buffer.BlockCopy(receptor.PublicRaw, 0, keyInfo, 14, 65);
            Buffer.BlockCopy(asPublic, 0, keyInfo, 14 + 65, 65);
            var ikm = HKDF.Expand(HashAlgorithmName.SHA256, prkKey, 32, keyInfo);
            var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
            var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
            var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
            var plaintext = new byte[ciphertext.Length];
            using (var aes = new AesGcm(cek, 16))
                aes.Decrypt(nonce, ciphertext, tag, plaintext, body[..86]);
            Assert.Equal(0x02, plaintext[^1]);
            var json = Encoding.UTF8.GetString(plaintext[..^1]);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal("Alerta de helada", doc.RootElement.GetProperty("title").GetString());
            Assert.Equal("Mínima -2 °C en Campo Norte", doc.RootElement.GetProperty("body").GetString());
            Assert.Equal("/Alertas/Index", doc.RootElement.GetProperty("url").GetString());

            // El JWT VAPID tiene header ES256 y aud del origen del endpoint.
            var jwt = captura.Headers["Authorization"].Split("t=")[1].Split(',')[0].Trim();
            var partes = jwt.Split('.');
            Assert.Equal(3, partes.Length);
            var headerJson = Encoding.UTF8.GetString(WebPushSenderService.DecodificarBase64Url(partes[0]));
            Assert.Contains("ES256", headerJson);
            var claimsJson = Encoding.UTF8.GetString(WebPushSenderService.DecodificarBase64Url(partes[1]));
            Assert.Contains("https://push.example.test", claimsJson);
            Assert.Contains("mailto:alertas@rindecampo.test", claimsJson);
        }

        [Fact]
        public async Task WebPush_DeshabilitadoOMalConfigurado_OmiteSinHttp()
        {
            var (deshabilitado, handler, _, receptor, auth) = CrearSender(habilitado: false);
            var omitido = await deshabilitado.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.True(omitido.Omitido);
            Assert.False(omitido.Exito);
            Assert.Empty(handler.Capturas);

            var handler2 = new HandlerFake(_ => new HttpResponseMessage(HttpStatusCode.Created));
            var sinConfig = new WebPushSenderService(
                new FactoryFake(handler2),
                Config(new Dictionary<string, string?> { ["WebPush:Habilitado"] = "true" }),
                Mock.Of<ILogger<WebPushSenderService>>());
            var sinConfigResult = await sinConfig.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.True(sinConfigResult.Omitido);
            Assert.Empty(handler2.Capturas);

            var handler3 = new HandlerFake(_ => new HttpResponseMessage(HttpStatusCode.Created));
            var clavesInvalidas = new WebPushSenderService(
                new FactoryFake(handler3),
                Config(new Dictionary<string, string?>
                {
                    ["WebPush:Habilitado"] = "true",
                    ["WebPush:PublicKey"] = "no-valida",
                    ["WebPush:PrivateKey"] = "no-valida",
                    ["WebPush:Subject"] = "mailto:x@test.local"
                }),
                Mock.Of<ILogger<WebPushSenderService>>());
            var invalidaResult = await clavesInvalidas.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.True(invalidaResult.Omitido);
            Assert.Empty(handler3.Capturas);
        }

        [Fact]
        public async Task WebPush_SuscripcionInvalida_RetornaErrorSinHttp()
        {
            var (servicio, handler, _, receptor, auth) = CrearSender();
            var nula = await servicio.EnviarAsync(null!, "t", "m");
            Assert.False(nula.Exito);
            Assert.False(nula.Omitido);

            var endpointMalo = await servicio.EnviarAsync(new SuscripcionPush
            {
                Endpoint = "ftp://x",
                P256dh = receptor.PublicKey,
                Auth = WebPushSenderService.CodificarBase64Url(auth)
            }, "t", "m");
            Assert.False(endpointMalo.Exito);

            var clavesMalas = await servicio.EnviarAsync(new SuscripcionPush
            {
                Endpoint = "https://push.test/x",
                P256dh = "corta",
                Auth = "auth"
            }, "t", "m");
            Assert.False(clavesMalas.Exito);
            Assert.Empty(handler.Capturas);
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound)]
        [InlineData(HttpStatusCode.Gone)]
        public async Task WebPush_404Y410_MarcaSuscripcionExpirada(HttpStatusCode status)
        {
            var (servicio, _, _, receptor, auth) = CrearSender(_ => new HttpResponseMessage(status));
            var result = await servicio.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.False(result.Exito);
            Assert.True(result.SuscripcionExpirada);
            Assert.Equal((int)status, result.StatusCode);
            Assert.Contains("expir", result.Error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task WebPush_ErroresHttpExcepcionYTimeout_RetornanError()
        {
            var (servicio500, _, _, receptor, auth) = CrearSender(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            var r500 = await servicio500.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.False(r500.Exito);
            Assert.False(r500.Omitido);
            Assert.Equal(500, r500.StatusCode);

            var handlerExcepcion = new HandlerFake(_ => throw new HttpRequestException("red caida"));
            var vapid = GenerarParP256();
            var servicioExcepcion = new WebPushSenderService(
                new FactoryFake(handlerExcepcion),
                Config(new Dictionary<string, string?>
                {
                    ["WebPush:Habilitado"] = "true",
                    ["WebPush:PublicKey"] = vapid.PublicKey,
                    ["WebPush:PrivateKey"] = vapid.PrivateKey,
                    ["WebPush:Subject"] = "mailto:alertas@rindecampo.test",
                    ["WebPush:TimeoutSeconds"] = "no-numero",
                    ["WebPush:TTL"] = "no-numero"
                }),
                Mock.Of<ILogger<WebPushSenderService>>());
            var rEx = await servicioExcepcion.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.False(rEx.Exito);
            Assert.Contains("No se pudo enviar", rEx.Error);

            var handlerCancel = new HandlerFake(_ => throw new OperationCanceledException());
            var servicioCancel = new WebPushSenderService(
                new FactoryFake(handlerCancel),
                Config(new Dictionary<string, string?>
                {
                    ["WebPush:Habilitado"] = "true",
                    ["WebPush:PublicKey"] = vapid.PublicKey,
                    ["WebPush:PrivateKey"] = vapid.PrivateKey,
                    ["WebPush:Subject"] = "mailto:alertas@rindecampo.test"
                }),
                Mock.Of<ILogger<WebPushSenderService>>());
            var rTimeout = await servicioCancel.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m");
            Assert.False(rTimeout.Exito);
            Assert.Contains("Tiempo de espera", rTimeout.Error);
        }

        [Fact]
        public async Task WebPush_CancelacionDelCaller_Propaga()
        {
            var (servicio, _, _, receptor, auth) = CrearSender(_ => throw new OperationCanceledException());
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                servicio.EnviarAsync(SuscripcionCon(receptor, auth), "t", "m", null, cts.Token));
        }

        [Fact]
        public void WebPush_PayloadYUrls_ValidanYRecortan()
        {
            var payload = WebPushSenderService.ConstruirPayload(new string('a', 200), new string('b', 600), "https://externo.test/x");
            using var doc = JsonDocument.Parse(payload);
            Assert.Equal(120, doc.RootElement.GetProperty("title").GetString()!.Length);
            Assert.Equal(500, doc.RootElement.GetProperty("body").GetString()!.Length);
            Assert.Equal("/Alertas/Index", doc.RootElement.GetProperty("url").GetString());

            Assert.True(WebPushSenderService.EsUrlInternaValida("/Alertas/Index"));
            Assert.False(WebPushSenderService.EsUrlInternaValida(""));
            Assert.False(WebPushSenderService.EsUrlInternaValida("//externo.test"));
            Assert.False(WebPushSenderService.EsUrlInternaValida("/con espacio"));

            var sinTitulo = WebPushSenderService.ConstruirPayload(null, null, null);
            Assert.Contains("Alerta RindeCampo", sinTitulo);
            var conTag = WebPushSenderService.ConstruirPayload("t", "m", "/Alertas/Index");
            Assert.Contains("\"tag\":\"alerta\"", conTag);
        }

        [Fact]
        public void WebPush_Base64Url_ValidaYDecodifica()
        {
            var bytes = new byte[] { 1, 2, 3, 4 };
            var codificado = WebPushSenderService.CodificarBase64Url(bytes);
            Assert.Equal(bytes, WebPushSenderService.DecodificarBase64Url(codificado));
            Assert.Empty(WebPushSenderService.DecodificarBase64Url(null));
            Assert.Empty(WebPushSenderService.DecodificarBase64Url(" "));
            Assert.Throws<FormatException>(() => WebPushSenderService.DecodificarBase64Url("a"));
        }
    }
}
