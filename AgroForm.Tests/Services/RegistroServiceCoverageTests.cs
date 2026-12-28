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
    public class RegistroServiceCoverageTests : ServiceTestBase
    {
        private readonly Mock<IEmailService> _emailService = new();
        private readonly RegistroService _service;
        private RegistroServiceCoverageTests.MailCapturado? _ultimoMail;
        private int _llamadasMail;

        private sealed record MailCapturado(
            string Destino,
            string Nombre,
            string Url,
            int Horas,
            string? Referencia);

        public RegistroServiceCoverageTests()
        {
            _service = CrearServicio();
        }

        private static Dictionary<string, string?> ConfiguracionBase() => new()
        {
            ["App:PublicBaseUrl"] = "https://app.agroform.test",
            ["Registro:TokenHorasVigencia"] = "24"
        };

        private RegistroService CrearServicio(
            Dictionary<string, string?>? configuracion = null,
            IEmailService? emailService = null,
            IUnitOfWork? unitOfWork = null)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(configuracion ?? ConfiguracionBase())
                .Build();

            return new RegistroService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<RegistroService>.Instance,
                TenantAccessor,
                emailService ?? _emailService.Object,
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

        private void ConfigurarCapturaEmail(bool fallar = false)
        {
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Callback<string, string, string, int, string?, MarcaEmailDto?>((destino, nombre, url, horas, referencia, _) =>
                {
                    _ultimoMail = new MailCapturado(destino, nombre, url, horas, referencia);
                    _llamadasMail++;
                })
                .Returns(() => fallar
                    ? Task.FromException(new InvalidOperationException("SMTP caído"))
                    : Task.CompletedTask);
        }

        private static string ExtraerToken(string url)
            => Uri.UnescapeDataString(url.Split("token=", StringSplitOptions.None)[1]);

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private async Task AssertSinDatosAsync()
        {
            using (TenantAccessor.BeginSystemScope("assert sin datos"))
            {
                Assert.Equal(0, await DbContext.Licencias.CountAsync());
                Assert.Equal(0, await DbContext.Usuarios.CountAsync());
                Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
                Assert.Equal(0, await DbContext.EmailsEnviados.CountAsync());
            }
        }

        private async Task AssertValidationFailureAsync(RegistroUsuarioRequest? request)
        {
            var result = await _service.RegistrarAsync(request!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
            Assert.Equal(0, _llamadasMail);
            await AssertSinDatosAsync();
        }

        private async Task SembrarUsuarioAsync(
            int idLicencia = 1,
            int idUsuario = 1,
            string email = "juan@example.com",
            bool activo = true,
            bool confirmado = false)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = idLicencia,
                RazonSocial = $"Licencia {idLicencia}",
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = idUsuario,
                IdLicencia = idLicencia,
                Nombre = "Juan Pérez",
                Email = email,
                Activo = activo,
                EmailConfirmed = confirmado,
                Rol = Roles.Administrador
            });
        }

        private Task AgregarTokenAsync(
            int id,
            int idLicencia,
            int idUsuario,
            string rawToken,
            string tipo = TipoTokenUsuario.ActivacionCuenta,
            DateTime? fechaExpiracion = null,
            DateTime? fechaUso = null)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            return AddTestDataAsync(new TokenUsuario
            {
                Id = id,
                IdLicencia = idLicencia,
                IdUsuario = idUsuario,
                Tipo = tipo,
                TokenHash = HashToken(rawToken),
                FechaCreacion = ahora,
                FechaExpiracion = fechaExpiracion ?? ahora.AddHours(24),
                FechaUso = fechaUso
            });
        }

        private async Task<(OperationResult Resultado, MailCapturado? Mail, int LicenciaId, int UsuarioId)> RegistrarConConfigAsync(
            Dictionary<string, string?> configuracion)
        {
            ConfigurarCapturaEmail();
            var service = CrearServicio(configuracion);

            var result = await service.RegistrarAsync(RequestValido());

            using var _ = TenantAccessor.BeginSystemScope("captura ids registro");
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            return (result, _ultimoMail, licencia.Id, usuario.Id);
        }

        [Fact]
        public async Task RegistrarAsync_DatosValidos_CreaRegistroCompletoYEnviaMailConArgumentosCorrectos()
        {
            // Arrange
            await AddTestDataAsync(new Cultivo { Id = 10, Nombre = "Soja global", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new Catalogo
            {
                Id = 10,
                Tipo = TipoCatalogoEnum.Otro,
                Nombre = "Catálogo global",
                IdLicencia = null,
                Activo = true
            });
            ConfigurarCapturaEmail();
            var request = RequestValido("  Juan@Example.COM  ");
            request.Nombre = "  Juan Pérez  ";
            request.RazonSocial = "  Estancia La Esperanza  ";
            request.Telefono = "  +5493410000000  ";

            // Act
            var result = await _service.RegistrarAsync(request);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, _llamadasMail);
            Assert.NotNull(_ultimoMail);
            Assert.Equal("juan@example.com", _ultimoMail!.Destino);
            Assert.Equal("Juan Pérez", _ultimoMail.Nombre);
            Assert.Equal(24, _ultimoMail.Horas);
            Assert.StartsWith("https://app.agroform.test/Access/Activar?token=", _ultimoMail.Url);

            var token = ExtraerToken(_ultimoMail.Url);
            Assert.False(string.IsNullOrWhiteSpace(token));

            using (TenantAccessor.BeginSystemScope("assert registro"))
            {
                var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
                var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
                var tokenDb = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();

                Assert.Equal(_ultimoMail.Referencia, $"Licencia:{licencia.Id};Usuario:{usuario.Id}");
                Assert.True(licencia.Activo);
                Assert.False(licencia.EsPrueba);
                Assert.Null(licencia.FechaFinPrueba);
                Assert.True(licencia.EsPlanGratuito);
                Assert.Equal(TipoLicenciaEnum.Basica, licencia.TipoLicencia);
                Assert.Equal("Estancia La Esperanza", licencia.RazonSocial);
                Assert.Equal("Juan Pérez", licencia.NombreContacto);
                Assert.Equal("+5493410000000", licencia.NumeroContacto);
                Assert.Equal("registro-web", licencia.RegistrationUser);
                Assert.NotNull(licencia.RegistrationDate);

                Assert.Equal(licencia.Id, usuario.IdLicencia);
                Assert.Equal("Juan Pérez", usuario.Nombre);
                Assert.Equal("juan@example.com", usuario.Email);
                Assert.Equal("+5493410000000", usuario.PhoneNumber);
                Assert.Equal(Roles.Administrador, usuario.Rol);
                Assert.True(usuario.Activo);
                Assert.False(usuario.EmailConfirmed);
                Assert.False(usuario.SuperAdmin);
                Assert.Equal((int)Monedas.DolarOficial, usuario.IdMonedaReferencia);
                Assert.False(string.IsNullOrWhiteSpace(usuario.PasswordHash));
                Assert.NotEqual(request.Password, usuario.PasswordHash);
                Assert.Empty(usuario.PasswordSalt);
                Assert.Equal("registro-web", usuario.RegistrationUser);

                Assert.Equal(usuario.Id, tokenDb.IdUsuario);
                Assert.Equal(licencia.Id, tokenDb.IdLicencia);
                Assert.Equal(TipoTokenUsuario.ActivacionCuenta, tokenDb.Tipo);
                Assert.Equal(HashToken(token), tokenDb.TokenHash);
                Assert.Null(tokenDb.FechaUso);
                Assert.Equal(24, (tokenDb.FechaExpiracion - tokenDb.FechaCreacion).TotalHours, 6);
                Assert.Equal("registro-web", tokenDb.RegistrationUser);

                var licenciaCultivo = await DbContext.LicenciasCultivos.AsNoTracking().SingleAsync();
                Assert.Equal(licencia.Id, licenciaCultivo.IdLicencia);
                Assert.Equal(10, licenciaCultivo.IdCultivo);
                Assert.True(licenciaCultivo.Activo);

                var licenciaCatalogo = await DbContext.LicenciasCatalogos.AsNoTracking().SingleAsync();
                Assert.Equal(licencia.Id, licenciaCatalogo.IdLicencia);
                Assert.Equal(10, licenciaCatalogo.IdCatalogo);
                Assert.True(licenciaCatalogo.Activo);
            }
        }

        [Fact]
        public async Task RegistrarAsync_RequestNull_RetornaValidationError()
        {
            await AssertValidationFailureAsync(null);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task RegistrarAsync_NombreVacio_RetornaValidationError(string? nombre)
        {
            var request = RequestValido();
            request.Nombre = nombre!;

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_NombreMayorA150_RetornaValidationError()
        {
            var request = RequestValido();
            request.Nombre = new string('a', 151);

            await AssertValidationFailureAsync(request);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("no-es-email")]
        [InlineData("juan perez@example.com")]
        [InlineData("Juan <juan@example.com>")]
        public async Task RegistrarAsync_EmailInvalido_RetornaValidationError(string? email)
        {
            var request = RequestValido();
            request.Email = email!;

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_EmailMayorA256_RetornaValidationError()
        {
            var request = RequestValido();
            request.Email = new string('a', 250) + "@example.com";

            await AssertValidationFailureAsync(request);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("1234567")]
        [InlineData("corta")]
        public async Task RegistrarAsync_PasswordCortaOVacia_RetornaValidationError(string? password)
        {
            var request = RequestValido();
            request.Password = password!;

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_PasswordSoloEspacios_RetornaValidationError()
        {
            var request = RequestValido();
            request.Password = new string(' ', 8);

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_PasswordMayorA128_RetornaValidationError()
        {
            var request = RequestValido();
            request.Password = new string('a', 129);

            await AssertValidationFailureAsync(request);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task RegistrarAsync_RazonSocialVacia_RetornaValidationError(string? razonSocial)
        {
            var request = RequestValido();
            request.RazonSocial = razonSocial!;

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_RazonSocialMayorA200_RetornaValidationError()
        {
            var request = RequestValido();
            request.RazonSocial = new string('a', 201);

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_TelefonoMayorA50_RetornaValidationError()
        {
            var request = RequestValido();
            request.Telefono = new string('1', 51);

            await AssertValidationFailureAsync(request);
        }

        [Fact]
        public async Task RegistrarAsync_TerminosNoAceptados_RetornaValidationError()
        {
            var request = RequestValido();
            request.AceptaTerminos = false;

            await AssertValidationFailureAsync(request);
        }

        [Theory]
        [InlineData("juan@example.com")]
        [InlineData("  JUAN@Example.COM  ")]
        public async Task RegistrarAsync_EmailDuplicado_RetornaEmailAlreadyExistsSinCrearDatosNiEnviar(string emailSolicitado)
        {
            // Arrange
            await SembrarUsuarioAsync(email: "juan@example.com");
            ConfigurarCapturaEmail();

            // Act
            var result = await _service.RegistrarAsync(RequestValido(emailSolicitado));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
            Assert.Equal("El email ya está registrado.", result.ErrorMessage);
            Assert.Equal(0, _llamadasMail);

            using var _ = TenantAccessor.BeginSystemScope("assert duplicado");
            Assert.Equal(1, await DbContext.Licencias.CountAsync());
            Assert.Equal(1, await DbContext.Usuarios.CountAsync());
            Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task RegistrarAsync_FalloDelEmailService_DevuelveExitoYElAltaPersiste()
        {
            // Arrange
            ConfigurarCapturaEmail(fallar: true);

            // Act
            var result = await _service.RegistrarAsync(RequestValido());

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, _llamadasMail);
            Assert.NotNull(_ultimoMail);

            var token = ExtraerToken(_ultimoMail!.Url);
            using var _ = TenantAccessor.BeginSystemScope("assert alta con mail fallido");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var tokenDb = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();

            Assert.False(usuario.EmailConfirmed);
            Assert.Equal(licencia.Id, usuario.IdLicencia);
            Assert.Equal(HashToken(token), tokenDb.TokenHash);
            Assert.Null(tokenDb.FechaUso);
        }

        [Fact]
        public async Task RegistrarAsync_TelefonoSoloEspacios_GuardaNullYSinGlobalesNoSiembraVisibilidades()
        {
            // Arrange
            ConfigurarCapturaEmail();
            var request = RequestValido();
            request.Telefono = "   ";

            // Act
            var result = await _service.RegistrarAsync(request);

            // Assert
            Assert.True(result.Success);
            using var _ = TenantAccessor.BeginSystemScope("assert teléfono vacío");
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();

            Assert.Null(licencia.NumeroContacto);
            Assert.Null(usuario.PhoneNumber);
            Assert.Equal(0, await DbContext.LicenciasCultivos.CountAsync());
            Assert.Equal(0, await DbContext.LicenciasCatalogos.CountAsync());
        }

        [Theory]
        [InlineData("1", 1)]
        [InlineData("48", 48)]
        [InlineData("168", 168)]
        public async Task RegistrarAsync_TokenHorasVigenciaValidas_UsaElValorConfigurado(string horasConfiguradas, int esperadas)
        {
            var configuracion = ConfiguracionBase();
            configuracion["Registro:TokenHorasVigencia"] = horasConfiguradas;

            var (result, mail, _, _) = await RegistrarConConfigAsync(configuracion);

            Assert.True(result.Success);
            Assert.NotNull(mail);
            Assert.Equal(esperadas, mail!.Horas);

            using var _ = TenantAccessor.BeginSystemScope("assert horas válidas");
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.Equal(esperadas, (token.FechaExpiracion - token.FechaCreacion).TotalHours, 6);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("169")]
        [InlineData("abc")]
        public async Task RegistrarAsync_TokenHorasVigenciaInvalidas_UsaDefault24(string? horasConfiguradas)
        {
            var configuracion = ConfiguracionBase();
            configuracion["Registro:TokenHorasVigencia"] = horasConfiguradas;

            var (result, mail, _, _) = await RegistrarConConfigAsync(configuracion);

            Assert.True(result.Success);
            Assert.NotNull(mail);
            Assert.Equal(24, mail!.Horas);

            using var _ = TenantAccessor.BeginSystemScope("assert horas default");
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.Equal(24, (token.FechaExpiracion - token.FechaCreacion).TotalHours, 6);
        }

        [Fact]
        public async Task RegistrarAsync_SinPublicBaseUrl_UsaFallbackLocalhost()
        {
            var configuracion = ConfiguracionBase();
            configuracion.Remove("App:PublicBaseUrl");

            var (result, mail, _, _) = await RegistrarConConfigAsync(configuracion);

            Assert.True(result.Success);
            Assert.NotNull(mail);
            Assert.StartsWith("https://localhost:7001/Access/Activar?token=", mail!.Url);
        }

        [Fact]
        public async Task RegistrarAsync_PublicBaseUrlConBarraFinal_GeneraUrlSinDobleBarra()
        {
            var configuracion = ConfiguracionBase();
            configuracion["App:PublicBaseUrl"] = "  https://app.agroform.test/  ";

            var (result, mail, _, _) = await RegistrarConConfigAsync(configuracion);

            Assert.True(result.Success);
            Assert.NotNull(mail);
            Assert.StartsWith("https://app.agroform.test/Access/Activar?token=", mail!.Url);
            Assert.DoesNotContain("agroform.test//Access", mail.Url);
        }

        [Fact]
        public async Task RegistrarAsync_ErrorDeBaseDeDatos_RetornaDatabaseErrorSinEnviar()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork
                .Setup(u => u.Repository<Usuario>())
                .Throws(new InvalidOperationException("base caída"));
            var service = CrearServicio(unitOfWork: unitOfWork.Object);
            ConfigurarCapturaEmail();

            var result = await service.RegistrarAsync(RequestValido());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo completar la operación. Intentá nuevamente más tarde.", result.ErrorMessage);
            Assert.Equal(0, _llamadasMail);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ActivarCuentaAsync_TokenNuloVacioOEspacios_RetornaInvalidToken(string? token)
        {
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync(token);

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenInexistente_RetornaInvalidToken()
        {
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-que-no-existe");

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenVencido_RetornaExpiredToken()
        {
            await SembrarUsuarioAsync();
            await AgregarTokenAsync(100, 1, 1, "token-vencido",
                fechaExpiracion: TimeHelper.GetArgentinaTime().AddHours(-1));
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-vencido");

            Assert.False(result.Success);
            Assert.Equal("EXPIRED_TOKEN", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert vencido");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.False(usuario.EmailConfirmed);
            Assert.Null(token.FechaUso);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenYaUsado_RetornaInvalidToken()
        {
            var fechaUso = TimeHelper.GetArgentinaTime().AddMinutes(-10);
            await SembrarUsuarioAsync();
            await AgregarTokenAsync(100, 1, 1, "token-usado", fechaUso: fechaUso);
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-usado");

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert usado");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.False(usuario.EmailConfirmed);
            Assert.Equal(fechaUso, token.FechaUso);
        }

        [Fact]
        public async Task ActivarCuentaAsync_UsuarioYaConfirmadoConTokenPendiente_RetornaAlreadyConfirmed()
        {
            await SembrarUsuarioAsync(confirmado: true);
            await AgregarTokenAsync(100, 1, 1, "token-pendiente-usuario-confirmado");
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-pendiente-usuario-confirmado");

            Assert.False(result.Success);
            Assert.Equal("ALREADY_CONFIRMED", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert confirmado");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.True(usuario.EmailConfirmed);
            Assert.Null(token.FechaUso);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenSinUsuario_RetornaInvalidToken()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AgregarTokenAsync(100, 1, 999, "token-sin-usuario");
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-sin-usuario");

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert sin usuario");
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.Null(token.FechaUso);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenDeOtroTipo_RetornaInvalidToken()
        {
            await SembrarUsuarioAsync();
            await AgregarTokenAsync(100, 1, 1, "token-recuperacion", tipo: "RecuperacionPassword");
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync("token-recuperacion");

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            using var _ = TenantAccessor.BeginSystemScope("assert tipo distinto");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.False(usuario.EmailConfirmed);
            Assert.Null(token.FechaUso);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenValidoInvalidaOtrosPendientesDelUsuarioYNoTocaOtrosUsuarios()
        {
            await SembrarUsuarioAsync(1, 1, "u1@example.com");
            await SembrarUsuarioAsync(2, 2, "u2@example.com");
            const string rawA = "token-a";
            const string rawB = "token-b";
            const string rawC = "token-c";
            const string rawD = "token-d-otro-tipo";
            await AgregarTokenAsync(100, 1, 1, rawA);
            await AgregarTokenAsync(101, 1, 1, rawB);
            await AgregarTokenAsync(102, 2, 2, rawC);
            await AgregarTokenAsync(103, 1, 1, rawD, tipo: "RecuperacionPassword");
            ConfigurarCapturaEmail();

            var result = await _service.ActivarCuentaAsync(rawA);

            Assert.True(result.Success);
            Assert.Equal(0, _llamadasMail);

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert activación válida"))
            {
                var usuario1 = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
                var usuario2 = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 2);
                var tokenA = await DbContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.TokenHash == HashToken(rawA));
                var tokenB = await DbContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.TokenHash == HashToken(rawB));
                var tokenC = await DbContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.TokenHash == HashToken(rawC));
                var tokenD = await DbContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.TokenHash == HashToken(rawD));

                Assert.True(usuario1.EmailConfirmed);
                Assert.Equal("registro-web", usuario1.ModificationUser);
                Assert.NotNull(usuario1.ModificationDate);
                Assert.False(usuario2.EmailConfirmed);

                Assert.NotNull(tokenA.FechaUso);
                Assert.Equal("registro-web", tokenA.ModificationUser);
                Assert.NotNull(tokenA.ModificationDate);
                Assert.NotNull(tokenB.FechaUso);
                Assert.Equal("registro-web", tokenB.ModificationUser);
                Assert.Null(tokenC.FechaUso);
                Assert.Null(tokenD.FechaUso);
            }

            var segundoUso = await _service.ActivarCuentaAsync(rawA);
            Assert.False(segundoUso.Success);
            Assert.Equal("INVALID_TOKEN", segundoUso.ErrorCode);

            var tokenInvalidado = await _service.ActivarCuentaAsync(rawB);
            Assert.False(tokenInvalidado.Success);
            Assert.Equal("INVALID_TOKEN", tokenInvalidado.ErrorCode);
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenConEspaciosAlrededor_LoRecortaYActiva()
        {
            await SembrarUsuarioAsync();
            await AgregarTokenAsync(100, 1, 1, "token-con-espacios");

            var result = await _service.ActivarCuentaAsync("   token-con-espacios   ");

            Assert.True(result.Success);
            using var _ = TenantAccessor.BeginSystemScope("assert token recortado");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            Assert.True(usuario.EmailConfirmed);
        }

        [Fact]
        public async Task ActivarCuentaAsync_ErrorDeBaseDeDatos_RetornaDatabaseError()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.SetupGet(u => u.Context).Throws(new InvalidOperationException("base caída"));
            var service = CrearServicio(unitOfWork: unitOfWork.Object);

            var result = await service.ActivarCuentaAsync("token-valido");

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo completar la operación. Intentá nuevamente más tarde.", result.ErrorMessage);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("no-es-email")]
        [InlineData("juan perez@example.com")]
        public async Task ReenviarActivacionAsync_EmailNuloVacioOInvalido_RetornaValidationError(string? email)
        {
            ConfigurarCapturaEmail();
            var result = await _service.ReenviarActivacionAsync(email);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, _llamadasMail);
            await AssertSinDatosAsync();
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioInexistente_DevuelveExitoGenericoSinEnviar()
        {
            ConfigurarCapturaEmail();

            var result = await _service.ReenviarActivacionAsync("noexiste@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, _llamadasMail);
            await AssertSinDatosAsync();
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioInactivo_DevuelveExitoGenericoSinEnviar()
        {
            await SembrarUsuarioAsync(activo: false, confirmado: false);
            ConfigurarCapturaEmail();

            var result = await _service.ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert usuario inactivo");
            Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioConfirmado_DevuelveExitoGenericoSinEnviar()
        {
            await SembrarUsuarioAsync(confirmado: true);
            ConfigurarCapturaEmail();

            var result = await _service.ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert confirmado");
            Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioSinLicencia_DevuelveExitoGenericoSinEnviar()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = null,
                Nombre = "Global",
                Email = "global@example.com",
                Activo = true,
                EmailConfirmed = false,
                Rol = Roles.Administrador
            });
            ConfigurarCapturaEmail();

            var result = await _service.ReenviarActivacionAsync("global@example.com");

            Assert.True(result.Success);
            Assert.Equal(0, _llamadasMail);
            using var _ = TenantAccessor.BeginSystemScope("assert sin licencia");
            Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_UsuarioPendiente_InvalidaTokensPreviosYEnviaNuevoConArgumentos()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarUsuarioAsync();
            const string raw1 = "token-previo-1";
            const string raw2 = "token-previo-2";
            const string raw3 = "token-ya-usado";
            const string raw4 = "token-otro-tipo";
            var fechaUsoPrevia = ahora.AddDays(-1);
            await AgregarTokenAsync(100, 1, 1, raw1);
            await AgregarTokenAsync(101, 1, 1, raw2);
            await AgregarTokenAsync(102, 1, 1, raw3, fechaUso: fechaUsoPrevia);
            await AgregarTokenAsync(103, 1, 1, raw4, tipo: "RecuperacionPassword");
            ConfigurarCapturaEmail();

            var result = await _service.ReenviarActivacionAsync("  JUAN@Example.COM  ");

            Assert.True(result.Success);
            Assert.Equal(1, _llamadasMail);
            Assert.NotNull(_ultimoMail);
            Assert.Equal("juan@example.com", _ultimoMail!.Destino);
            Assert.Equal("Juan Pérez", _ultimoMail.Nombre);
            Assert.Equal(24, _ultimoMail.Horas);
            Assert.Equal("Licencia:1;Usuario:1", _ultimoMail.Referencia);
            Assert.StartsWith("https://app.agroform.test/Access/Activar?token=", _ultimoMail.Url);

            var rawNuevo = ExtraerToken(_ultimoMail.Url);
            Assert.NotEqual(raw1, rawNuevo);
            Assert.NotEqual(raw2, rawNuevo);

            DbContext.ChangeTracker.Clear();
            using var _ = TenantAccessor.BeginSystemScope("assert reenvío");
            var tokens = await DbContext.TokensUsuario.AsNoTracking().ToListAsync();
            Assert.Equal(5, tokens.Count);

            var token1 = tokens.Single(t => t.TokenHash == HashToken(raw1));
            var token2 = tokens.Single(t => t.TokenHash == HashToken(raw2));
            var token3 = tokens.Single(t => t.TokenHash == HashToken(raw3));
            var token4 = tokens.Single(t => t.TokenHash == HashToken(raw4));
            var tokenNuevo = tokens.Single(t => t.TokenHash == HashToken(rawNuevo));

            Assert.NotNull(token1.FechaUso);
            Assert.Equal("registro-web", token1.ModificationUser);
            Assert.NotNull(token1.ModificationDate);
            Assert.NotNull(token2.FechaUso);
            Assert.Equal("registro-web", token2.ModificationUser);
            Assert.Equal(fechaUsoPrevia, token3.FechaUso);
            Assert.Null(token4.FechaUso);

            Assert.Equal(1, tokenNuevo.IdUsuario);
            Assert.Equal(1, tokenNuevo.IdLicencia);
            Assert.Equal(TipoTokenUsuario.ActivacionCuenta, tokenNuevo.Tipo);
            Assert.Null(tokenNuevo.FechaUso);
            Assert.Equal(24, (tokenNuevo.FechaExpiracion - tokenNuevo.FechaCreacion).TotalHours, 6);
            Assert.Equal("registro-web", tokenNuevo.RegistrationUser);
        }

        [Fact]
        public async Task ReenviarActivacionAsync_FalloDelMail_DevuelveExitoYConservaTokenAnteriorYNuevo()
        {
            await SembrarUsuarioAsync();
            await AgregarTokenAsync(100, 1, 1, "token-previo");
            ConfigurarCapturaEmail(fallar: true);

            var result = await _service.ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            Assert.Equal(1, _llamadasMail);
            Assert.NotNull(_ultimoMail);
            var rawNuevo = ExtraerToken(_ultimoMail!.Url);

            DbContext.ChangeTracker.Clear();
            using var _ = TenantAccessor.BeginSystemScope("assert reenvío con mail fallido");
            var tokens = await DbContext.TokensUsuario.AsNoTracking().ToListAsync();
            Assert.Equal(2, tokens.Count);
            // Si el mail nuevo falla, el enlace anterior sigue siendo válido.
            Assert.Null(tokens.Single(t => t.TokenHash == HashToken("token-previo")).FechaUso);
            var tokenNuevo = tokens.Single(t => t.TokenHash == HashToken(rawNuevo));
            Assert.Null(tokenNuevo.FechaUso);
        }

        [Fact]
        public async Task ReenviarActivacionAsync_ErrorDeBaseDeDatos_RetornaDatabaseErrorSinEnviar()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork
                .Setup(u => u.Repository<Usuario>())
                .Throws(new InvalidOperationException("base caída"));
            var service = CrearServicio(unitOfWork: unitOfWork.Object);
            ConfigurarCapturaEmail();

            var result = await service.ReenviarActivacionAsync("juan@example.com");

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo completar la operación. Intentá nuevamente más tarde.", result.ErrorMessage);
            Assert.Equal(0, _llamadasMail);
        }
    }
}
