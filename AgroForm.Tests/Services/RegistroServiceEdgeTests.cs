using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class RegistroServiceEdgeTests : ServiceTestBase
    {
        private readonly Mock<IEmailService> _emailService = new();
        private readonly IConfiguration _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24"
            })
            .Build();

        private RegistroService CrearServicio(IUnitOfWork? unitOfWork = null)
            => new(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<RegistroService>.Instance,
                TenantAccessor,
                _emailService.Object,
                _configuration);

        private static RegistroUsuarioRequest RequestValido() => new()
        {
            Nombre = "Juan Pérez",
            Email = "juan@example.com",
            Password = "Password123!",
            RazonSocial = "Estancia La Esperanza",
            AceptaTerminos = true
        };

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private sealed class UnitOfWorkQueFallaSave : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Exception _error;

            public UnitOfWorkQueFallaSave(IUnitOfWork inner, Exception error)
            {
                _inner = inner;
                _error = error;
            }

            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
            public Task<int> SaveAsync() => Task.FromException<int>(_error);
        }

        private sealed class UnitOfWorkQueFallaEnSaveNumero : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly int _fallarEn;
            private int _llamadas;

            public UnitOfWorkQueFallaEnSaveNumero(IUnitOfWork inner, int fallarEn)
            {
                _inner = inner;
                _fallarEn = fallarEn;
            }

            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_llamadas == _fallarEn)
                    return Task.FromException<int>(new InvalidOperationException("falla al invalidar tokens"));

                return _inner.SaveAsync();
            }
        }

        [Fact]
        public async Task ActivarCuentaAsync_TokenSinUsuarioAsociado_RetornaInvalidToken()
        {
            const string rawToken = "token-sin-usuario";
            var ahora = TimeHelper.GetArgentinaTime();

            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Test", Activo = true });
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 99999,
                Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken(rawToken),
                FechaCreacion = ahora,
                FechaExpiracion = ahora.AddHours(1)
            });

            var result = await CrearServicio().ActivarCuentaAsync(rawToken);

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
        }

        [Theory]
        [InlineData("IX_Usuarios_Email")]
        [InlineData("Cannot insert duplicate key row in object 'dbo.Usuarios'")]
        [InlineData("UNIQUE constraint failed: Usuarios.Email")]
        public async Task RegistrarAsync_DbUpdateExceptionDeEmailDuplicado_RetornaEmailAlreadyExists(string mensaje)
        {
            var inner = new InvalidOperationException(mensaje);
            var uow = new UnitOfWorkQueFallaSave(GetService<IUnitOfWork>(), new DbUpdateException("error", inner));

            var result = await CrearServicio(uow).RegistrarAsync(RequestValido());

            Assert.False(result.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
            _emailService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task RegistrarAsync_DbUpdateExceptionSinInnerExceptionConMensajeDuplicado_RetornaEmailAlreadyExists()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException("duplicate key row in IX_Usuarios_Email"));

            var result = await CrearServicio(uow).RegistrarAsync(RequestValido());

            Assert.False(result.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
            _emailService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task RegistrarAsync_AlEnviarElMail_ElSystemScopeYaEstaCerrado()
        {
            bool? scopeSistemaDuranteEnvio = null;
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Callback(() => scopeSistemaDuranteEnvio = TenantAccessor.Current?.EsScopeSistema)
                .Returns(Task.CompletedTask);

            var result = await CrearServicio().RegistrarAsync(RequestValido());

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(scopeSistemaDuranteEnvio);
        }

        [Fact]
        public async Task ReenviarActivacionAsync_AlEnviarElMail_ElSystemScopeYaEstaCerrado()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Juan Pérez", Email = "juan@example.com",
                Activo = true, EmailConfirmed = false
            });
            bool? scopeSistemaDuranteEnvio = null;
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Callback(() => scopeSistemaDuranteEnvio = TenantAccessor.Current?.EsScopeSistema)
                .Returns(Task.CompletedTask);

            var result = await CrearServicio().ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(scopeSistemaDuranteEnvio);
        }

        [Fact]
        public async Task ActivarCuentaAsync_UsuarioInactivo_RetornaInvalidTokenSinConsumirlo()
        {
            const string rawToken = "token-usuario-inactivo";
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Inactivo", Email = "inactivo@example.com",
                Activo = false, EmailConfirmed = false
            });
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1, IdLicencia = 1, IdUsuario = 1, Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken(rawToken), FechaCreacion = ahora, FechaExpiracion = ahora.AddHours(1)
            });

            var result = await CrearServicio().ActivarCuentaAsync(rawToken);

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            using var _ = TenantAccessor.BeginSystemScope("assert inactivo");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.False(usuario.EmailConfirmed);
            Assert.Null(token.FechaUso);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ActivarCuentaAsync_LicenciaInexistenteOInactiva_RetornaInvalidTokenSinConsumirlo(bool existe)
        {
            const string rawToken = "token-licencia-inactiva";
            var ahora = TimeHelper.GetArgentinaTime();
            if (existe)
                await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = false });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Pendiente", Email = "pendiente@example.com",
                Activo = true, EmailConfirmed = false
            });
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1, IdLicencia = 1, IdUsuario = 1, Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken(rawToken), FechaCreacion = ahora, FechaExpiracion = ahora.AddHours(1)
            });

            var result = await CrearServicio().ActivarCuentaAsync(rawToken);

            Assert.False(result.Success);
            Assert.Equal("INVALID_TOKEN", result.ErrorCode);
            using var _ = TenantAccessor.BeginSystemScope("assert licencia");
            var usuario = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            var token = await DbContext.TokensUsuario.AsNoTracking().SingleAsync();
            Assert.False(usuario.EmailConfirmed);
            Assert.Null(token.FechaUso);
        }

        [Fact]
        public async Task ReenviarActivacionAsync_LicenciaInactiva_DevuelveExitoGenericoSinEnviarNiCrearToken()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = false });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Pendiente", Email = "pendiente@example.com",
                Activo = true, EmailConfirmed = false
            });

            var result = await CrearServicio().ReenviarActivacionAsync("pendiente@example.com");

            Assert.True(result.Success);
            _emailService.VerifyNoOtherCalls();
            using var _ = TenantAccessor.BeginSystemScope("assert licencia inactiva");
            Assert.Equal(0, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_SinTokensPrevios_EnviaMailSinInvalidarNada()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Juan Pérez", Email = "juan@example.com",
                Activo = true, EmailConfirmed = false
            });
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);

            var result = await CrearServicio().ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            _emailService.Verify(e => e.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan Pérez", It.IsAny<string>(), 24, "Licencia:1;Usuario:1"), Times.Once);
            using var _ = TenantAccessor.BeginSystemScope("assert sin previos");
            Assert.Equal(1, await DbContext.TokensUsuario.CountAsync());
        }

        [Fact]
        public async Task ReenviarActivacionAsync_FallaInvalidarTokensPrevios_DevuelveExitoYDejaAnteriorVigente()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Juan Pérez", Email = "juan@example.com",
                Activo = true, EmailConfirmed = false
            });
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1, IdLicencia = 1, IdUsuario = 1, Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken("token-previo"), FechaCreacion = ahora, FechaExpiracion = ahora.AddHours(1)
            });
            _emailService
                .Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);

            var uow = new UnitOfWorkQueFallaEnSaveNumero(GetService<IUnitOfWork>(), fallarEn: 2);
            var result = await CrearServicio(uow).ReenviarActivacionAsync("juan@example.com");

            Assert.True(result.Success);
            _emailService.Verify(e => e.EnviarActivacionCuentaAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int>(), It.IsAny<string?>()), Times.Once);

            DbContext.ChangeTracker.Clear();
            using var _ = TenantAccessor.BeginSystemScope("assert falla invalidación");
            var tokens = await DbContext.TokensUsuario.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.Null(tokens[0].FechaUso);
            Assert.Null(tokens[1].FechaUso);
        }

        [Fact]
        public async Task RegistrarAsync_DbUpdateExceptionSinDetalleDeDuplicado_RetornaDatabaseError()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException("fallo de base", new InvalidOperationException("otro error")));

            var result = await CrearServicio(uow).RegistrarAsync(RequestValido());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            _emailService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task RegistrarAsync_ExcepcionInesperada_RetornaDatabaseError()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new InvalidOperationException("conexión caída"));

            var result = await CrearServicio(uow).RegistrarAsync(RequestValido());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            _emailService.VerifyNoOtherCalls();
        }
    }
}
