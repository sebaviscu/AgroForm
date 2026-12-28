using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class RegistroServiceTests : ServiceTestBase
    {
        private readonly Mock<IEmailService> _emailService = new();
        private readonly RegistroService _service;

        public RegistroServiceTests()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Registro:TokenHorasVigencia"] = "24"
                })
                .Build();

            _service = new RegistroService(
                GetService<IUnitOfWork>(),
                NullLogger<RegistroService>.Instance,
                TenantAccessor,
                _emailService.Object,
                configuration);
        }

        private static RegistroUsuarioRequest RequestValido(string email = "juan@example.com") => new()
        {
            Nombre = "Juan Pérez",
            Email = email,
            Password = "Password123!",
            RazonSocial = "Estancia La Esperanza",
            Telefono = "+5493410000000",
            AceptaTerminos = true
        };

        private void CapturarMail(out Func<string?> url, out Func<string?> destino, out Func<int> llamadas)
        {
            string? ultimaUrl = null;
            string? ultimoDestino = null;
            var total = 0;

            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Callback<string, string, string, int, string?, MarcaEmailDto?>((d, _, u, _, _, _) =>
                {
                    ultimoDestino = d;
                    ultimaUrl = u;
                    total++;
                })
                .Returns(Task.CompletedTask);

            url = () => ultimaUrl;
            destino = () => ultimoDestino;
            llamadas = () => total;
        }

        private static string ExtraerToken(string url)
            => Uri.UnescapeDataString(url.Split("token=", StringSplitOptions.None)[1]);

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        [Fact]
        public async Task RegistrarAsync_DatosValidos_CreaLicenciaGratuitaUsuarioTokenYEnviaMail()
        {
            await AddTestDataAsync(new Cultivo { Id = 10, Nombre = "Soja global", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new Catalogo
            {
                Id = 10, Tipo = TipoCatalogoEnum.Otro, Nombre = "Catálogo global", IdLicencia = null, Activo = true
            });

            CapturarMail(out var url, out var destino, out var llamadas);

            var result = await _service.RegistrarAsync(RequestValido("  Juan@Example.COM "));

            Assert.True(result.Success);
            Assert.Equal(1, llamadas());
            Assert.Equal("juan@example.com", destino());
            Assert.NotNull(url());
            Assert.StartsWith("https://app.agroform.test/Access/Activar?token=", url());

            var token = ExtraerToken(url()!);

            using (TenantAccessor.BeginSystemScope("assert registro"))
            {
                var licencia = await DbContext.Licencias.SingleAsync();
                var usuario = await DbContext.Usuarios.SingleAsync();
                var tokenDb = await DbContext.TokensUsuario.SingleAsync();

                Assert.True(licencia.Activo);
                Assert.False(licencia.EsPrueba);
                Assert.Null(licencia.FechaFinPrueba);
                Assert.True(licencia.EsPlanGratuito);
                Assert.Equal(TipoLicenciaEnum.Basica, licencia.TipoLicencia);
                Assert.Equal("Estancia La Esperanza", licencia.RazonSocial);
                Assert.Equal("Juan Pérez", licencia.NombreContacto);

                Assert.Equal("juan@example.com", usuario.Email);
                Assert.Equal(licencia.Id, usuario.IdLicencia);
                Assert.Equal(Roles.Administrador, usuario.Rol);
                Assert.True(usuario.Activo);
                Assert.False(usuario.EmailConfirmed);
                Assert.False(usuario.SuperAdmin);
                Assert.Equal((int)Monedas.DolarOficial, usuario.IdMonedaReferencia);

                Assert.Equal(usuario.Id, tokenDb.IdUsuario);
                Assert.Equal(licencia.Id, tokenDb.IdLicencia);
                Assert.Equal(TipoTokenUsuario.ActivacionCuenta, tokenDb.Tipo);
                Assert.Equal(HashToken(token), tokenDb.TokenHash);
                Assert.Null(tokenDb.FechaUso);
                Assert.True(tokenDb.FechaExpiracion > tokenDb.FechaCreacion);

                Assert.Equal(1, await DbContext.LicenciasCultivos.CountAsync());
                Assert.Equal(1, await DbContext.LicenciasCatalogos.CountAsync());
            }
        }

        [Fact]
        public async Task RegistrarAsync_EmailDuplicado_NoCreaLicenciaNiEnviaMail()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1, Nombre = "Existente", Email = "juan@example.com", Activo = true, EmailConfirmed = true
            });
            CapturarMail(out _, out _, out var llamadas);

            var result = await _service.RegistrarAsync(RequestValido("juan@example.com"));

            Assert.False(result.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
            Assert.Equal(0, llamadas());
            using (TenantAccessor.BeginSystemScope("assert duplicado"))
            {
                Assert.Equal(0, await DbContext.Licencias.CountAsync());
            }
        }

        [Theory]
        [InlineData("", "Password123!", true)]
        [InlineData("no-es-email", "Password123!", true)]
        [InlineData("juan@example.com", "corta", true)]
        [InlineData("juan@example.com", "        ", true)]
        [InlineData("juan@example.com", "Password123!", false)]
        public async Task RegistrarAsync_DatosInvalidos_RetornaValidationErrorSinEnviar(string email, string password, bool acepta)
        {
            CapturarMail(out _, out _, out var llamadas);
            var request = RequestValido(email);
            request.Password = password;
            request.AceptaTerminos = acepta;

            var result = await _service.RegistrarAsync(request);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, llamadas());
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenValido_ActivaUsuarioYConsumeToken()
        {
            CapturarMail(out var url, out _, out _);
            await _service.RegistrarAsync(RequestValido());
            var token = ExtraerToken(url()!);

            var result = await _service.ActivarCuentaAsync(token);

            Assert.True(result.Success);
            using (TenantAccessor.BeginSystemScope("assert activación"))
            {
                var usuario = await DbContext.Usuarios.SingleAsync();
                var tokenDb = await DbContext.TokensUsuario.SingleAsync();
                Assert.True(usuario.EmailConfirmed);
                Assert.NotNull(tokenDb.FechaUso);
            }

            var segundoIntento = await _service.ActivarCuentaAsync(token);
            Assert.False(segundoIntento.Success);
            Assert.Equal("INVALID_TOKEN", segundoIntento.ErrorCode);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenVencido_NoActivaUsuario()
        {
            const string rawToken = "token-vencido-de-prueba";
            var ahora = TimeHelper.GetArgentinaTime();

            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Test", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Pendiente", Email = "pendiente@example.com",
                Activo = true, EmailConfirmed = false
            });
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1, IdLicencia = 1, IdUsuario = 1, Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken(rawToken), FechaCreacion = ahora.AddDays(-2),
                FechaExpiracion = ahora.AddHours(-1)
            });

            var result = await _service.ActivarCuentaAsync(rawToken);

            Assert.False(result.Success);
            Assert.Equal("EXPIRED_TOKEN", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("assert vencido"))
            {
                Assert.False((await DbContext.Usuarios.SingleAsync()).EmailConfirmed);
            }
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenInexistente_RetornaInvalidToken()
        {
            var result = await _service.ActivarCuentaAsync("token-que-no-existe");

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioPendiente_InvalidaTokenAnteriorYEnviaNuevo()
        {
            CapturarMail(out var url1, out _, out var llamadas1);
            await _service.RegistrarAsync(RequestValido());
            var token1 = ExtraerToken(url1()!);
            Assert.Equal(1, llamadas1());

            string? url2 = null;
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Callback<string, string, string, int, string?, MarcaEmailDto?>((_, _, u, _, _, _) => url2 = u)
                .Returns(Task.CompletedTask);

            var result = await _service.ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            Assert.NotNull(url2);
            var token2 = ExtraerToken(url2!);
            Assert.NotEqual(token1, token2);

            using (TenantAccessor.BeginSystemScope("assert reenvío"))
            {
                var tokens = await DbContext.TokensUsuario.OrderBy(t => t.Id).ToListAsync();
                Assert.Equal(2, tokens.Count);
                Assert.NotNull(tokens[0].FechaUso);
                Assert.Null(tokens[1].FechaUso);
                Assert.Equal(HashToken(token2), tokens[1].TokenHash);
            }
        }

        [Fact]
        public async Task ReenviarActivacionAsync_EmailInexistente_DevuelveExitoGenericoSinEnviar()
        {
            CapturarMail(out _, out _, out var llamadas);

            var result = await _service.ReenviarActivacionAsync("noexiste@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, llamadas());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioYaConfirmado_NoEnvia()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Test", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Confirmado", Email = "confirmado@example.com",
                Activo = true, EmailConfirmed = true
            });
            CapturarMail(out _, out _, out var llamadas);

            var result = await _service.ReenviarActivacionAsync("confirmado@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, llamadas());
        }
    }
}
