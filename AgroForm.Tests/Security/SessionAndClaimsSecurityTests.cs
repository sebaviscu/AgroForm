using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Claims ausentes/inválidos no deben convertirse en valores por defecto
    /// peligrosos (Licencia/Campaña 0, rol Administrador) y la sesión debe
    /// revalidarse contra la base para poder revocarla.
    /// </summary>
    public class SessionAndClaimsSecurityTests
    {
        private static ClaimsPrincipal CrearPrincipal(
            string idUsuario = "1",
            string? rol = "1",
            string? licencia = "1")
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, idUsuario),
                new(ClaimTypes.Name, "tester")
            };

            if (rol is not null)
                claims.Add(new Claim(ClaimTypes.Role, rol));

            if (licencia is not null)
                claims.Add(new Claim("Licencia", licencia));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));
        }

        private static Usuario UsuarioValido(
            Roles rol = Roles.Operador,
            int? idLicencia = 1,
            bool activo = true,
            bool superAdmin = false) => new()
            {
                Id = 1,
                Nombre = "Tester",
                Email = "tester@example.com",
                Activo = activo,
                Rol = rol,
                IdLicencia = idLicencia,
                SuperAdmin = superAdmin
            };

        private static async Task<bool> ValidarAsync(
            Usuario? usuario,
            Licencia? licencia,
            ClaimsPrincipal principal,
            IMemoryCache? cache = null,
            TenantScopeAccessor? accessor = null,
            DateTime? ahora = null)
        {
            var usuarioService = new Mock<IUsuarioService>();
            if (usuario is null)
            {
                usuarioService.Setup(s => s.GetByIdAsync(It.IsAny<int>()))
                    .ReturnsAsync(OperationResult<Usuario>.Failure("No se encontró el registro", "NOT_FOUND"));
            }
            else
            {
                usuarioService.Setup(s => s.GetByIdAsync(It.IsAny<int>()))
                    .ReturnsAsync(OperationResult<Usuario>.SuccessResult(usuario));
            }

            var licenciaService = new Mock<ILicenciaService>();
            if (licencia is null)
            {
                licenciaService.Setup(s => s.ObtenerParaLoginAsync(It.IsAny<int>()))
                    .ReturnsAsync(OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND"));
            }
            else
            {
                licenciaService.Setup(s => s.ObtenerParaLoginAsync(It.IsAny<int>()))
                    .ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));
            }

            return await UtilidadService.ValidarSesionAsync(
                principal,
                usuarioService.Object,
                licenciaService.Object,
                accessor ?? new TenantScopeAccessor(),
                cache ?? new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance,
                ahora);
        }

        // ============================================================
        // GetRol / claims de UserContext
        // ============================================================

        [Theory]
        [InlineData("99")]
        [InlineData("Invalido")]
        [InlineData("")]
        public void GetRol_ValorInvalido_RetornaNull(string valor)
        {
            var principal = CrearPrincipal(rol: valor);

            Assert.Null(UtilidadService.GetRol(principal));
        }

        [Fact]
        public void GetRol_ClaimAusente_RetornaNull()
        {
            var principal = CrearPrincipal(rol: null);

            Assert.Null(UtilidadService.GetRol(principal));
        }

        [Theory]
        [InlineData("1", Roles.Operador)]
        [InlineData("0", Roles.Administrador)]
        [InlineData("2", Roles.SuperAdmin)]
        [InlineData("Operador", Roles.Operador)]
        public void GetRol_ValorValido_RetornaElRol(string valor, Roles esperado)
        {
            var principal = CrearPrincipal(rol: valor);

            Assert.Equal(esperado, UtilidadService.GetRol(principal));
        }

        private static UserContext CrearUserContext(ClaimsPrincipal principal)
        {
            var httpContext = new DefaultHttpContext
            {
                User = principal
            };

            var protectionProvider = new Mock<IDataProtectionProvider>();
            protectionProvider
                .Setup(p => p.CreateProtector(It.IsAny<string>()))
                .Returns(Mock.Of<IDataProtector>());

            return new UserContext(new HttpContextAccessor { HttpContext = httpContext }, protectionProvider.Object);
        }

        [Fact]
        public void UserContext_SinClaimLicenciaNiCampania_NoInventaCero()
        {
            var contexto = CrearUserContext(CrearPrincipal(rol: "1", licencia: null));

            Assert.Null(contexto.IdLicencia);
            Assert.Null(contexto.IdCampaña);
            Assert.Null(contexto.User.IdLicencia);
            Assert.Null(contexto.User.IdCampaña);
        }

        [Fact]
        public void UserContext_SinRol_NoEsAdministradorNiSuperAdmin()
        {
            var contexto = CrearUserContext(CrearPrincipal(rol: null));

            Assert.Null(contexto.User.IdRol);
            Assert.False(contexto.IsSuperAdmin);
        }

        [Fact]
        public void UserContext_RolInvalido_NoEsAdministrador()
        {
            var contexto = CrearUserContext(CrearPrincipal(rol: "99"));

            Assert.Null(contexto.User.IdRol);
            Assert.False(contexto.IsSuperAdmin);
        }

        // ============================================================
        // Revalidación de sesión (revocación)
        // ============================================================

        [Fact]
        public async Task Sesion_UsuarioActivoConLicenciaActiva_EsAceptada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal());

            Assert.True(valido);
        }

        [Fact]
        public async Task Sesion_SinRol_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal(rol: null));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_SinIdentificadorDeUsuario_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal(idUsuario: "no-es-un-id"));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_UsuarioInexistente_EsRechazada()
        {
            var valido = await ValidarAsync(
                usuario: null,
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal());

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_UsuarioInactivo_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(activo: false),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal());

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_RolCambiado_EsRechazada()
        {
            // La base dice Administrador; la cookie sigue con Operador.
            var valido = await ValidarAsync(
                UsuarioValido(rol: Roles.Administrador),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal(rol: "1"));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_LicenciaInactiva_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia { Id = 1, Activo = false },
                CrearPrincipal());

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_LicenciaInexistente_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                licencia: null,
                CrearPrincipal());

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_LicenciaDistintaALaDelClaim_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(idLicencia: 1),
                new Licencia { Id = 1, Activo = true },
                CrearPrincipal(licencia: "2"));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_PruebaVencida_EsRechazada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia
                {
                    Id = 1,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = new DateTime(2026, 12, 10)
                },
                CrearPrincipal(),
                ahora: new DateTime(2026, 12, 11));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_PruebaVigente_EsAceptada()
        {
            var valido = await ValidarAsync(
                UsuarioValido(),
                new Licencia
                {
                    Id = 1,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = new DateTime(2026, 12, 20)
                },
                CrearPrincipal(),
                ahora: new DateTime(2026, 12, 11));

            Assert.True(valido);
        }

        [Fact]
        public async Task Sesion_SuperAdminSinLicencia_EsAceptada()
        {
            var licenciaService = new Mock<ILicenciaService>();
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(
                    UsuarioValido(rol: Roles.SuperAdmin, idLicencia: null, superAdmin: true)));

            var valido = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(rol: "2", licencia: null),
                usuarioService.Object,
                licenciaService.Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance);

            Assert.True(valido);
            licenciaService.Verify(s => s.ObtenerParaLoginAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Sesion_UsuarioSinLicenciaNoSuperAdmin_EsRechazada()
        {
            var licenciaService = new Mock<ILicenciaService>();
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(
                    UsuarioValido(idLicencia: null)));

            var valido = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(rol: "1", licencia: null),
                usuarioService.Object,
                licenciaService.Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance);

            Assert.False(valido);
            licenciaService.Verify(s => s.ObtenerParaLoginAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Sesion_ConsultaLaBaseDentroDeUnScopeDeSistema()
        {
            var accessor = new TenantScopeAccessor();
            var consultoEnScopeSistema = false;

            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .Callback(() => consultoEnScopeSistema = accessor.Current?.EsScopeSistema == true)
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioValido()));

            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var valido = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(),
                usuarioService.Object,
                licenciaService.Object,
                accessor,
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance);

            Assert.True(valido);
            Assert.True(consultoEnScopeSistema);
            // El scope se cierra al terminar la validación.
            Assert.Null(accessor.Current);
        }

        [Fact]
        public async Task Sesion_LeeLaLicenciaDentroDeUnScopeExplicitoDeLaLicencia()
        {
            var accessor = new TenantScopeAccessor();
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioValido()));

            var licenciaService = new Mock<ILicenciaService>();
            int? licenciaEnScope = null;
            var scopeEraSistema = true;
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .Callback<int>(_ =>
                {
                    licenciaEnScope = accessor.Current?.IdLicencia;
                    scopeEraSistema = accessor.Current?.EsScopeSistema == true;
                })
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var valido = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(),
                usuarioService.Object,
                licenciaService.Object,
                accessor,
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance);

            Assert.True(valido);
            Assert.Equal(1, licenciaEnScope);
            Assert.False(scopeEraSistema);
            Assert.Null(accessor.Current);
        }

        [Fact]
        public async Task Sesion_EvaluaVigenciaDeSuscripcionAntesDeValidarLicencia()
        {
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioValido()));
            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));
            var vigencia = new Mock<ISuscripcionVigenciaService>();
            vigencia.Setup(v => v.EvaluarLicenciaAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var valido = await UtilidadService.ValidarSesionAsync(
                CrearPrincipal(),
                usuarioService.Object,
                licenciaService.Object,
                new TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger.Instance,
                suscripcionVigenciaService: vigencia.Object);

            Assert.True(valido);
            vigencia.Verify(v => v.EvaluarLicenciaAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Sesion_Valida_SeCacheaYNoConsultaLaBaseEnCadaRequest()
        {
            var cache = new MemoryCache(new MemoryCacheOptions());

            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioValido()));

            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var accessor = new TenantScopeAccessor();
            var principal = CrearPrincipal();

            var primero = await UtilidadService.ValidarSesionAsync(
                principal, usuarioService.Object, licenciaService.Object, accessor, cache, NullLogger.Instance);
            var segundo = await UtilidadService.ValidarSesionAsync(
                principal, usuarioService.Object, licenciaService.Object, accessor, cache, NullLogger.Instance);

            Assert.True(primero);
            Assert.True(segundo);
            usuarioService.Verify(s => s.GetByIdAsync(1), Times.Once);
            licenciaService.Verify(s => s.ObtenerParaLoginAsync(1), Times.Once);
        }
    }
}
