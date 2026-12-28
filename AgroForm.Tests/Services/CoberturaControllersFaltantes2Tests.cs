using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Model.Unidades;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CoberturaControllersFaltantes2AccessControllerTests
    {
        private readonly Mock<ILogger<AccessController>> _logger = new();
        private readonly Mock<IUsuarioService> _userService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ILicenciaService> _licenciaService = new();
        private readonly Mock<IUserContext> _userContext = new();
        private readonly Mock<IWebHostEnvironment> _env = new();
        private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
        private readonly TenantScopeAccessor _tenantAccessor = new();
        private readonly AccessProbeController _controller;
        private ClaimsPrincipal? _ultimoPrincipal;

        public CoberturaControllersFaltantes2AccessControllerTests()
        {
            _controller = new AccessProbeController(
                _logger.Object,
                _userService.Object,
                _campaniaService.Object,
                _licenciaService.Object,
                _userContext.Object,
                _env.Object,
                _cache,
                _tenantAccessor);
            _controller.Url = Mock.Of<IUrlHelper>();
        }

        private sealed class AccessProbeController : AccessController
        {
            public AccessProbeController(
                ILogger<AccessController> logger,
                IUsuarioService userService,
                ICampaniaService campaniaService,
                ILicenciaService licenciaService,
                IUserContext userContext,
                IWebHostEnvironment env,
                IMemoryCache cache,
                ITenantScopeAccessor tenantAccessor)
                : base(logger, userService, campaniaService, licenciaService, userContext, env, cache, tenantAccessor)
            {
            }

            public Task<UserAuth> ExponerValidarAutorizacion(Roles[]? rolesPermitidos = null)
                => ValidarAutorizacion(rolesPermitidos);

            public IActionResult ExponerHandleException(
                Exception? ex,
                string errorMessage,
                string endpoint = "",
                object? model = null,
                params (string Key, object Value)[] additionalData)
                => HandleException(ex, errorMessage, endpoint, model!, additionalData);
        }

        private void ConfigurarHttpContext(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? licenciaClaim = "5",
            string? rolClaim = null,
            int idUsuario = 9,
            string nombre = "tester",
            string? query = null)
        {
            var services = new ServiceCollection();
            var authService = new Mock<IAuthenticationService>();
            authService
                .Setup(a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties>()))
                .Callback<HttpContext, string, ClaimsPrincipal, AuthenticationProperties>((_, _, principal, _) => _ultimoPrincipal = principal)
                .Returns(Task.CompletedTask);
            authService
                .Setup(a => a.SignOutAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string?>(),
                    It.IsAny<AuthenticationProperties?>()))
                .Returns(Task.CompletedTask);
            services.AddSingleton(authService.Object);
            services.AddLogging();
            services.AddMvc();
            services.AddSingleton<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory,
                Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionaryFactory>();

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, idUsuario.ToString()));
                claims.Add(new Claim(ClaimTypes.Name, nombre));
                if (rolClaim != null)
                    claims.Add(new Claim(ClaimTypes.Role, rolClaim));
                else if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
                if (licenciaClaim != null)
                    claims.Add(new Claim("Licencia", licenciaClaim));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
                User = new ClaimsPrincipal(identity)
            };
            if (query != null)
                httpContext.Request.QueryString = new QueryString(query);
            httpContext.Session = new InMemorySession();

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = "Access",
                    ActionName = "Test"
                }
            };
        }

        private static T LeerPropiedadJson<T>(JsonResult result, string nombre)
        {
            var value = result.Value!;
            var prop = value.GetType().GetProperty(nombre);
            Assert.NotNull(prop);
            return Assert.IsType<T>(prop!.GetValue(value));
        }

        private static JsonDocument ParsearJson(JsonResult result)
            => JsonDocument.Parse(JsonSerializer.Serialize(result.Value));

        // ============================================================
        // ValidarAutorizacion (protected, expuesto por subclase)
        // ============================================================

        [Fact]
        public async Task ValidarAutorizacion_SinAutenticacion_LanzaUnauthorizedAccessException()
        {
            ConfigurarHttpContext(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => _controller.ExponerValidarAutorizacion());
        }

        [Fact]
        public async Task ValidarAutorizacion_UsuarioSinLicencia_LanzaUnauthorizedAccessException()
        {
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: null);

            var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => _controller.ExponerValidarAutorizacion());

            Assert.Contains("sin licencia", ex.Message);
            _licenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ValidarAutorizacion_LicenciaInexistenteNulaOInactiva_LanzaUnauthorizedAccessException()
        {
            var escenarios = new[]
            {
                OperationResult<Licencia>.Failure("No existe", "NOT_FOUND"),
                OperationResult<Licencia>.SuccessResult(null!),
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = false })
            };

            foreach (var escenario in escenarios)
            {
                _licenciaService.Reset();
                _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(escenario);
                ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

                var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => _controller.ExponerValidarAutorizacion());

                Assert.Contains("licencia está deshabilitada", ex.Message);
            }
        }

        [Fact]
        public async Task ValidarAutorizacion_LicenciaDePruebaVencida_LanzaUnauthorizedAccessException()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = TimeHelper.GetArgentinaTime().Date
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => _controller.ExponerValidarAutorizacion());

            Assert.Contains("prueba ha expirado", ex.Message);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ValidarAutorizacion_LicenciaActivaONoPrueba_PermiteAcceso(bool esPrueba)
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = esPrueba,
                    FechaFinPrueba = esPrueba ? TimeHelper.GetArgentinaTime().Date.AddDays(3) : null
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var user = await _controller.ExponerValidarAutorizacion();

            Assert.Equal(9, user.IdUsuario);
            Assert.Equal(5, user.IdLicencia);
            Assert.Equal(Roles.Administrador, user.IdRol);
            Assert.Equal("tester", user.UserName);
        }

        [Fact]
        public async Task ValidarAutorizacion_RolPermitido_AsignaResultTrue()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var user = await _controller.ExponerValidarAutorizacion(new[] { Roles.Administrador });

            Assert.True(user.Result);
        }

        [Fact]
        public async Task ValidarAutorizacion_RolNoPermitido_LanzaAccessViolationException()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            ConfigurarHttpContext(rol: Roles.Operador, licenciaClaim: "5");

            var ex = await Assert.ThrowsAsync<AccessViolationException>(
                () => _controller.ExponerValidarAutorizacion(new[] { Roles.Administrador }));

            Assert.Contains("USUARIO CON PERMISOS INSUFICIENTES", ex.Message);
        }

        [Fact]
        public async Task ValidarAutorizacion_SuperAdminPasaSinRolPermitidoNiValidarLicencia()
        {
            ConfigurarHttpContext(rol: Roles.SuperAdmin, licenciaClaim: null);

            var user = await _controller.ExponerValidarAutorizacion(new[] { Roles.Administrador });

            Assert.True(user.Result);
            Assert.Equal(Roles.SuperAdmin, user.IdRol);
            _licenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        // ============================================================
        // HandleException (protected, expuesto por subclase)
        // ============================================================

        [Fact]
        public void HandleException_ExcepcionGenerica_Devuelve500ConMensajeFuncional()
        {
            ConfigurarHttpContext();

            var result = _controller.ExponerHandleException(
                new InvalidOperationException("detalle interno"),
                "Error funcional",
                "EndpointX",
                new { Dato = 1 },
                ("Clave", "Valor"));

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error funcional", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public void HandleException_SinExcepcion_Devuelve500YRegistraNull()
        {
            ConfigurarHttpContext();

            var result = _controller.ExponerHandleException(null, "Error sin excepción");

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.Equal("Error sin excepción", response.Message);
        }

        [Fact]
        public void HandleException_UnauthorizedAccess_RedirigeALogin()
        {
            ConfigurarHttpContext();

            var result = _controller.ExponerHandleException(
                new UnauthorizedAccessException("sin sesión"), "No autorizado");

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        // ============================================================
        // Login GET
        // ============================================================

        [Fact]
        public async Task LoginGet_UsuarioAutenticadoAdministrador_RedirigeAlHome()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.Login();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal("Home", redirect.ControllerName);
        }

        [Fact]
        public async Task LoginGet_SuperAdminAutenticado_RedirigeAlAdministrador()
        {
            ConfigurarHttpContext(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await _controller.Login();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal("Administrador", redirect.ControllerName);
            _licenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task LoginGet_QueryActivada_MuestraMensajeDeCuentaActivada()
        {
            ConfigurarHttpContext(autenticado: false, query: "?activada=1");

            var view = Assert.IsType<ViewResult>(await _controller.Login());

            Assert.Contains("Cuenta activada", view.ViewData["Success"]?.ToString());
        }

        [Fact]
        public async Task LoginGet_QueryReenviado_MuestraMensajeDeReenvio()
        {
            ConfigurarHttpContext(autenticado: false, query: "?reenviado=1");

            var view = Assert.IsType<ViewResult>(await _controller.Login());

            Assert.Contains("nuevo enlace", view.ViewData["Success"]?.ToString());
        }

        [Fact]
        public async Task LoginGet_ExcepcionGenerica_DevuelveVistaConError()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var view = Assert.IsType<ViewResult>(await _controller.Login());

            Assert.Contains("error al cargar", view.ViewData["Error"]?.ToString());
        }

        [Fact]
        public async Task LoginGet_AccessViolation_SePropaga()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Login());
        }

        // ============================================================
        // Login POST (ramas faltantes de rate limit y prueba)
        // ============================================================

        [Fact]
        public async Task LoginPost_LimiteDeSolicitudesPorCuenta_RechazaConMensaje()
        {
            ConfigurarHttpContext(autenticado: false);
            _userService.Setup(s => s.GetUserByEmailAsync(It.IsAny<string>())).ReturnsAsync((Usuario?)null);
            _userService.Setup(s => s.ValidateUserAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

            for (var i = 0; i < 10; i++)
            {
                var intento = await _controller.Login("limite@example.com", "x", false);
                Assert.IsType<ViewResult>(intento);
            }

            var bloqueado = await _controller.Login("limite@example.com", "x", false);

            var view = Assert.IsType<ViewResult>(bloqueado);
            Assert.Contains("Demasiadas solicitudes", view.ViewData["Error"]?.ToString());
            _userService.Verify(s => s.GetUserByEmailAsync("limite@example.com"), Times.Exactly(3));
        }

        [Fact]
        public async Task LoginPost_EmailVacio_OmiteVentanaDeSolicitudesYDevuelveErrorGenerico()
        {
            ConfigurarHttpContext(autenticado: false);
            _userService.Setup(s => s.GetUserByEmailAsync("")).ReturnsAsync((Usuario?)null);
            _userService.Setup(s => s.ValidateUserAsync("", It.IsAny<string>())).ReturnsAsync(true);

            var result = await _controller.Login("", "x", false);

            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", view.ViewData["Error"]);
        }

        [Fact]
        public async Task LoginPost_LicenciaDePruebaSinFechaFin_PermiteAcceso()
        {
            ConfigurarHttpContext(autenticado: false);
            const string email = "pruebasinfecha@example.com";
            var user = new Usuario
            {
                Id = 3,
                Email = email,
                Nombre = "Prueba",
                IdLicencia = 7,
                Rol = Roles.Operador,
                Activo = true,
                EmailConfirmed = true
            };
            _userService.Setup(s => s.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _userService.Setup(s => s.ValidateUserAsync(email, "pass")).ReturnsAsync(true);
            _licenciaService.Setup(s => s.ObtenerParaLoginAsync(7)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 7,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = null
                }));
            _campaniaService.Setup(s => s.GetCurrentByLicencia(7)).ReturnsAsync(
                OperationResult<Campania>.Failure("Sin campaña", "NOT_FOUND"));

            var result = await _controller.Login(email, "pass", false);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal("Home", redirect.ControllerName);
            Assert.NotNull(_ultimoPrincipal);
            Assert.Equal("7", _ultimoPrincipal!.FindFirst("Licencia")?.Value);
        }

        [Fact]
        public async Task LoginPost_LicenciaDePruebaVigente_PermiteAcceso()
        {
            ConfigurarHttpContext(autenticado: false);
            const string email = "pruebavigente@example.com";
            var user = new Usuario
            {
                Id = 3,
                Email = email,
                Nombre = "Prueba Vigente",
                IdLicencia = 7,
                Rol = Roles.Operador,
                Activo = true,
                EmailConfirmed = true
            };
            _userService.Setup(s => s.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _userService.Setup(s => s.ValidateUserAsync(email, "pass")).ReturnsAsync(true);
            _licenciaService.Setup(s => s.ObtenerParaLoginAsync(7)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 7,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = TimeHelper.GetArgentinaTime().Date.AddDays(4)
                }));
            _campaniaService.Setup(s => s.GetCurrentByLicencia(7)).ReturnsAsync(
                OperationResult<Campania>.Failure("Sin campaña", "NOT_FOUND"));

            var result = await _controller.Login(email, "pass", false);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Home", redirect.ControllerName);
        }

        // ============================================================
        // AccessDenied / GetUserProfile / UpdateUserProfile
        // ============================================================

        [Fact]
        public void AccessDenied_DevuelveVista()
        {
            ConfigurarHttpContext();

            Assert.IsType<ViewResult>(_controller.AccessDenied());
        }

        [Fact]
        public async Task GetUserProfile_PropioUsuario_DevuelvePerfil()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.GetByIdAsync(9)).ReturnsAsync(
                OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 9,
                    Nombre = "Ana",
                    Email = "ana@test.com",
                    PhoneNumber = "123"
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.GetUserProfile(9);

            var json = Assert.IsType<JsonResult>(result);
            Assert.True(LeerPropiedadJson<bool>(json, "success"));
            var perfil = LeerPropiedadJson<UserProfileVM>(json, "data");
            Assert.Equal(9, perfil.Id);
            Assert.Equal("Ana", perfil.Nombre);
            Assert.Equal("ana@test.com", perfil.Email);
            Assert.Equal("123", perfil.PhoneNumber);
        }

        [Fact]
        public async Task GetUserProfile_DeOtroUsuario_DevuelveErrorDePermiso()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.GetUserProfile(10);

            var json = Assert.IsType<JsonResult>(result);
            Assert.False(LeerPropiedadJson<bool>(json, "success"));
            Assert.Equal("No tienes permiso para ver este perfil.", LeerPropiedadJson<string>(json, "message"));
        }

        [Fact]
        public async Task GetUserProfile_UsuarioInexistente_DevuelveMensajeDeError()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.GetByIdAsync(9)).ReturnsAsync(
                OperationResult<Usuario>.Failure("Usuario no encontrado", "NOT_FOUND"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.GetUserProfile(9);

            var json = Assert.IsType<JsonResult>(result);
            Assert.False(LeerPropiedadJson<bool>(json, "success"));
            Assert.Equal("Usuario no encontrado", LeerPropiedadJson<string>(json, "message"));
        }

        [Fact]
        public async Task GetUserProfile_ExcepcionGenerica_Devuelve500()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.GetByIdAsync(9))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.GetUserProfile(9);

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener el perfil del usuario", response.Message);
        }

        [Fact]
        public async Task GetUserProfile_AccessViolation_SePropaga()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.GetByIdAsync(9))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetUserProfile(9));
        }

        [Fact]
        public async Task UpdateUserProfile_Exitoso_UsaIdDeSesionYDevuelveOk()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.UpdateUserProfileAsync(9, "Nuevo", "nuevo@test.com", "555"))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 9,
                    Nombre = "Nuevo",
                    Email = "nuevo@test.com"
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.UpdateUserProfile(new UserProfileVM
            {
                Id = 999,
                Nombre = "Nuevo",
                Email = "nuevo@test.com",
                PhoneNumber = "555"
            });

            var json = Assert.IsType<JsonResult>(result);
            Assert.True(LeerPropiedadJson<bool>(json, "success"));
            Assert.Equal("Perfil actualizado correctamente", LeerPropiedadJson<string>(json, "message"));
            _userService.Verify(s => s.UpdateUserProfileAsync(9, "Nuevo", "nuevo@test.com", "555"), Times.Once);
        }

        [Fact]
        public async Task UpdateUserProfile_CuandoServicioFalla_DevuelveJsonConError()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.UpdateUserProfileAsync(9, "Nuevo", "dup@test.com", ""))
                .ReturnsAsync(OperationResult<Usuario>.Failure("Email ya registrado", "VALIDATION_ERROR"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.UpdateUserProfile(new UserProfileVM
            {
                Nombre = "Nuevo",
                Email = "dup@test.com"
            });

            var json = Assert.IsType<JsonResult>(result);
            Assert.False(LeerPropiedadJson<bool>(json, "success"));
            Assert.Equal("Email ya registrado", LeerPropiedadJson<string>(json, "message"));
        }

        [Fact]
        public async Task UpdateUserProfile_ExcepcionGenerica_Devuelve500()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.UpdateUserProfileAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            var result = await _controller.UpdateUserProfile(new UserProfileVM
            {
                Nombre = "Nuevo",
                Email = "nuevo@test.com"
            });

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al actualizar el perfil del usuario", response.Message);
        }

        [Fact]
        public async Task UpdateUserProfile_AccessViolation_SePropaga()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }));
            _userService.Setup(s => s.UpdateUserProfileAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5", idUsuario: 9);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.UpdateUserProfile(new UserProfileVM
            {
                Nombre = "Nuevo",
                Email = "nuevo@test.com"
            }));
        }

        // ============================================================
        // GetTrialLicenseInfo
        // ============================================================

        [Fact]
        public async Task GetTrialLicenseInfo_SuperAdmin_DevuelveNoEsPrueba()
        {
            ConfigurarHttpContext(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("esPrueba").GetBoolean());
            _licenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetTrialLicenseInfo_LicenciaComun_DevuelveValoresSinPrueba()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true, EsPrueba = false }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("esPrueba").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("expirada").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("diasRestantes").GetInt32());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("fechaFinPrueba").ValueKind);
        }

        [Fact]
        public async Task GetTrialLicenseInfo_LicenciaPruebaVigente_CalculaDiasRestantes()
        {
            var fechaFin = TimeHelper.GetArgentinaTime().Date.AddDays(3);
            _licenciaService.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(
                OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = fechaFin
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("esPrueba").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("expirada").GetBoolean());
            Assert.Equal(3, doc.RootElement.GetProperty("diasRestantes").GetInt32());
            Assert.Equal(fechaFin.ToString("yyyy-MM-dd"), doc.RootElement.GetProperty("fechaFinPrueba").GetString());
        }

        [Fact]
        public async Task GetTrialLicenseInfo_LicenciaPruebaVencidaEnSegundaLectura_DevuelveExpirada()
        {
            _licenciaService.SetupSequence(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true, EsPrueba = false }))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = TimeHelper.GetArgentinaTime().Date.AddDays(-2)
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("expirada").GetBoolean());
            Assert.Equal(-2, doc.RootElement.GetProperty("diasRestantes").GetInt32());
        }

        [Fact]
        public async Task GetTrialLicenseInfo_PruebaVenceHoy_SeInformaExpiradaComoEnLogin()
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            _licenciaService.SetupSequence(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true, EsPrueba = false }))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = hoy
                }));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("esPrueba").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("expirada").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("diasRestantes").GetInt32());
        }

        [Fact]
        public async Task GetTrialLicenseInfo_LicenciaNoDisponibleEnSegundaLectura_DevuelveNoEsPrueba()
        {
            _licenciaService.SetupSequence(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No existe", "NOT_FOUND"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("esPrueba").GetBoolean());
        }

        [Fact]
        public async Task GetTrialLicenseInfo_LicenciaNulaEnSegundaLectura_DevuelveNoEsPrueba()
        {
            _licenciaService.SetupSequence(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = true }))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(null!));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = ParsearJson(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("esPrueba").GetBoolean());
        }

        [Fact]
        public async Task GetTrialLicenseInfo_ExcepcionGenerica_Devuelve500()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            var result = await _controller.GetTrialLicenseInfo();

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener información de licencia de prueba", response.Message);
            Assert.DoesNotContain("detalle", response.Message);
        }

        [Fact]
        public async Task GetTrialLicenseInfo_AccessViolationDelServicio_SePropaga()
        {
            _licenciaService.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            ConfigurarHttpContext(rol: Roles.Administrador, licenciaClaim: "5");

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetTrialLicenseInfo());
        }
    }

    public class CoberturaControllersFaltantes2ActividadControllerTests
    {
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICicloCultivoService> _cicloCultivoService = new();
        private readonly Mock<IUnidadMedidaService> _unidadMedidaService = new();
        private readonly Mock<IOperacionIdempotenteService> _idempotenciaService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly ActividadController _controller;

        public CoberturaControllersFaltantes2ActividadControllerTests()
        {
            _controller = CrearController();
        }

        private ActividadController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null)
        {
            var controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                _actividadService.Object,
                _campoService.Object,
                _monedaService.Object,
                _campaniaService.Object,
                _cicloCultivoService.Object,
                _unidadMedidaService.Object,
                _idempotenciaService.Object,
                _loteService.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (rolClaim != null)
                    claims.Add(new Claim(ClaimTypes.Role, rolClaim));
                else if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ActividadController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private sealed class ActividadProbeController : ActividadController
        {
            public ActividadProbeController(
                ILogger<ActividadController> logger,
                IActividadService service,
                ICampoService campoService,
                IMonedaService monedaService,
                ICampaniaService campaniaService,
                ICicloCultivoService cicloCultivoService,
                IUnidadMedidaService unidadMedidaService,
                IOperacionIdempotenteService operacionIdempotenteService,
                ILoteService loteService)
                : base(logger, service, campoService, monedaService, campaniaService,
                    cicloCultivoService, unidadMedidaService, operacionIdempotenteService, loteService)
            {
            }

            public string ExponerCurrentUser() => CurrentUser;
        }

        private static ActividadRapidaVM CrearVmEdicion(
            int tipoActividad,
            DatosEspecificosVM? datos,
            int? idCicloCultivo = null) => new()
            {
                IdLabor = 5,
                IdLote = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                LotesIds = new List<int> { 1 },
                TipoIdActividad = tipoActividad,
                DatosEspecificos = datos,
                IdCicloCultivo = idCicloCultivo
            };

        private async Task<ILabor> EditarYCapturarAsync(ActividadRapidaVM vm)
        {
            ILabor? capturada = null;
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _actividadService.Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .Callback<ILabor>(l => capturada = l)
                .ReturnsAsync((ILabor labor) => OperationResult<ILabor>.SuccessResult(labor));

            var result = await _controller.EditarLabor(vm);

            Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturada);
            return capturada!;
        }

        // ============================================================
        // Index / GetRecent / GetBy / CurrentUser
        // ============================================================

        [Fact]
        public async Task Index_CuandoServicioDeLaboresFalla_DevuelveBadRequest()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>()));
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.Failure("Error labores", "DATABASE_ERROR"));

            var result = await _controller.Index();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error labores", bad.Value);
        }

        [Fact]
        public async Task Index_CuandoCamposFallaConDataNoNula_DevuelveBadRequest()
        {
            var campos = new OperationResult<List<Campo>>
            {
                Success = false,
                Data = new List<Campo>(),
                ErrorMessage = "Error campos"
            };
            _campoService.Setup(s => s.GetAllAsync()).ReturnsAsync(campos);
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>()));

            var result = await _controller.Index();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error campos", bad.Value);
        }

        [Fact]
        public async Task Index_CuandoCamposFallaConDataNula_DevuelveBadRequestSinNre()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error campos sin data", "DATABASE_ERROR"));

            var result = await _controller.Index();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error campos sin data", bad.Value);
            _actividadService.Verify(s => s.GetLaboresByAsync(
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()), Times.Never);
        }

        [Fact]
        public async Task Index_SinAutenticacion_RedirigeAlLogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.Index();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public async Task GetRecent_CuandoServicioFalla_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.Failure("Falla recientes", "DATABASE_ERROR"));

            var result = await _controller.GetRecent();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LaborDTO>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Falla recientes", response.Message);
        }

        [Fact]
        public async Task GetBy_CuandoServicioLanzaExcepcion_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int>(), It.IsAny<TipoActividadEnum>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await _controller.GetBy(1, (int)TipoActividadEnum.Siembra);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ah ocurrido un error", response.Message);
        }

        [Fact]
        public async Task GetBy_AccessViolation_SePropaga()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int>(), It.IsAny<TipoActividadEnum>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => _controller.GetBy(1, (int)TipoActividadEnum.Siembra));
        }

        [Fact]
        public void CurrentUser_AutenticadoYAnonimo_DevuelveNombreOCadenaPorDefecto()
        {
            var probe = new ActividadProbeController(
                Mock.Of<ILogger<ActividadController>>(),
                Mock.Of<IActividadService>(),
                Mock.Of<ICampoService>(),
                Mock.Of<IMonedaService>(),
                Mock.Of<ICampaniaService>(),
                Mock.Of<ICicloCultivoService>(),
                Mock.Of<IUnidadMedidaService>(),
                Mock.Of<IOperacionIdempotenteService>(),
                Mock.Of<ILoteService>());
            probe.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.Name, "Admin") }, "AgroFormAuth"))
                }
            };

            Assert.Equal("Admin", probe.ExponerCurrentUser());

            probe.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            Assert.Equal("Anonimo", probe.ExponerCurrentUser());
        }

        // ============================================================
        // ArmarLabor por tipo de actividad (vía EditarLabor)
        // ============================================================

        [Fact]
        public async Task EditarLabor_Siembra_ConvierteSuperficieYDensidadYCargaEpoca()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(10))
                .ReturnsAsync(new UnidadMedida { Id = 10, Nombre = "Hectárea", Activo = true, FactorConversion = 1m });
            _unidadMedidaService.Setup(s => s.GetByIdAsync(20))
                .ReturnsAsync(new UnidadMedida { Id = 20, Nombre = "Kg", Activo = true, FactorConversion = 2m });
            _cicloCultivoService.Setup(s => s.GetByIdAsync(30))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 30,
                    IdLicencia = 1,
                    IdLote = 1,
                    IdCampania = 1,
                    Epoca = EpocaSiembra.segunda
                }));
            var vm = CrearVmEdicion((int)TipoActividadEnum.Siembra, new DatosEspecificosVM
            {
                IdCultivo = 1,
                Superficie = 5m,
                IdUnidadSuperficie = 10,
                Densidad = 3m,
                IdUnidadDensidad = 20,
                IdMetodoSiembra = 2,
                Costo = 100m
            }, idCicloCultivo: 30);

            var labor = await EditarYCapturarAsync(vm);

            var siembra = Assert.IsType<Siembra>(labor);
            Assert.Equal(5m, siembra.SuperficieHa);
            Assert.Equal(6m, siembra.DensidadSemillaKgHa);
            Assert.Equal(EpocaSiembra.segunda, siembra.Epoca);
            Assert.Equal(30, siembra.IdCicloCultivo);
            Assert.Equal(2, siembra.IdMetodoSiembra);
            Assert.Equal(5, siembra.Id);
        }

        [Fact]
        public async Task EditarLabor_SiembraSinUnidadesNiCiclo_DejaCanonicosNulos()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(10)).ReturnsAsync((UnidadMedida?)null);
            _unidadMedidaService.Setup(s => s.GetByIdAsync(20)).ReturnsAsync((UnidadMedida?)null);
            _cicloCultivoService.Setup(s => s.GetByIdAsync(30))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("Sin ciclo", "NOT_FOUND"));
            var vm = CrearVmEdicion((int)TipoActividadEnum.Siembra, new DatosEspecificosVM
            {
                IdCultivo = 1,
                Superficie = 5m,
                IdUnidadSuperficie = 10,
                Densidad = 3m,
                IdUnidadDensidad = 20
            }, idCicloCultivo: 30);

            var labor = await EditarYCapturarAsync(vm);

            var siembra = Assert.IsType<Siembra>(labor);
            Assert.Null(siembra.SuperficieHa);
            Assert.Null(siembra.DensidadSemillaKgHa);
            Assert.Null(siembra.Epoca);
        }

        [Fact]
        public async Task EditarLabor_Riego_ConvierteVolumenYCompletaCampos()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(40))
                .ReturnsAsync(new UnidadMedida { Id = 40, Nombre = "M3", Activo = true, FactorConversion = 2m });
            var vm = CrearVmEdicion((int)TipoActividadEnum.Riego, new DatosEspecificosVM
            {
                HorasRiego = 4m,
                VolumenAgua = 10m,
                IdUnidadVolumenAgua = 40,
                IdMetodoRiego = 2,
                IdFuenteAgua = 3
            });

            var labor = await EditarYCapturarAsync(vm);

            var riego = Assert.IsType<Riego>(labor);
            Assert.Equal(4m, riego.HorasRiego);
            Assert.Equal(20m, riego.VolumenAguaM3);
            Assert.Equal(2, riego.IdMetodoRiego);
            Assert.Equal(3, riego.IdFuenteAgua);
        }

        [Fact]
        public async Task EditarLabor_Fertilizacion_ConvierteCantidadYDosis()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(50))
                .ReturnsAsync(new UnidadMedida { Id = 50, Nombre = "Kg", Activo = true, FactorConversion = 2m });
            _unidadMedidaService.Setup(s => s.GetByIdAsync(60))
                .ReturnsAsync(new UnidadMedida { Id = 60, Nombre = "KgHa", Activo = true, FactorConversion = 0.5m });
            var vm = CrearVmEdicion((int)TipoActividadEnum.Fertilizado, new DatosEspecificosVM
            {
                Cantidad = 4m,
                IdUnidadCantidad = 50,
                Dosis = 10m,
                IdUnidadDosis = 60,
                IdNutriente = 1,
                IdTipoFertilizante = 2,
                IdMetodoAplicacion = 3
            });

            var labor = await EditarYCapturarAsync(vm);

            var fertilizacion = Assert.IsType<Fertilizacion>(labor);
            Assert.Equal(8m, fertilizacion.CantidadKgHa);
            Assert.Equal(5m, fertilizacion.DosisKgHa);
            Assert.Equal(1, fertilizacion.IdNutriente);
            Assert.Equal(2, fertilizacion.IdTipoFertilizante);
            Assert.Equal(3, fertilizacion.IdMetodoAplicacion);
        }

        [Fact]
        public async Task EditarLabor_Monitoreo_MapeaDatosEspecificos()
        {
            var vm = CrearVmEdicion((int)TipoActividadEnum.Monitoreo, new DatosEspecificosVM
            {
                IdTipoMonitoreo = 11,
                IdEstadoFenologico = 22,
                IdMonitoreo = IdMonitoreoEnum.Maleza
            });

            var labor = await EditarYCapturarAsync(vm);

            var monitoreo = Assert.IsType<Monitoreo>(labor);
            Assert.Equal(11, monitoreo.IdTipoMonitoreo);
            Assert.Equal(22, monitoreo.IdEstadoFenologico);
            Assert.Equal(IdMonitoreoEnum.Maleza, monitoreo.IdMonitoreo);
        }

        [Fact]
        public async Task EditarLabor_AnalisisSuelo_MapeaDatosYTextura()
        {
            var vm = CrearVmEdicion((int)TipoActividadEnum.AnalisisSuelo, new DatosEspecificosVM
            {
                ProfundidadCm = 30m,
                PH = 6.5m,
                MateriaOrganica = 2.1m,
                Nitrogeno = 1.2m,
                Fosforo = 3.4m,
                Potasio = 4.5m,
                ConductividadElectrica = 5.6m,
                CIC = 6.7m,
                Textura = null,
                IdLaboratorio = 7
            });

            var labor = await EditarYCapturarAsync(vm);

            var analisis = Assert.IsType<AnalisisSuelo>(labor);
            Assert.Equal(30m, analisis.ProfundidadCm);
            Assert.Equal(6.5m, analisis.PH);
            Assert.Equal(2.1m, analisis.MateriaOrganica);
            Assert.Equal(1.2m, analisis.Nitrogeno);
            Assert.Equal(3.4m, analisis.Fosforo);
            Assert.Equal(4.5m, analisis.Potasio);
            Assert.Equal(5.6m, analisis.ConductividadElectrica);
            Assert.Equal(6.7m, analisis.CIC);
            Assert.Equal(string.Empty, analisis.Textura);
            Assert.Equal(7, analisis.IdLaboratorio);

            var vmConTextura = CrearVmEdicion((int)TipoActividadEnum.AnalisisSuelo, new DatosEspecificosVM
            {
                Textura = "Franco"
            });
            var laborConTextura = await EditarYCapturarAsync(vmConTextura);
            Assert.Equal("Franco", Assert.IsType<AnalisisSuelo>(laborConTextura).Textura);
        }

        [Fact]
        public async Task EditarLabor_Cosecha_ConvierteRendimientoYSuperficie()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(70))
                .ReturnsAsync(new UnidadMedida { Id = 70, Nombre = "TonHa", Activo = true, FactorConversion = 2m });
            _unidadMedidaService.Setup(s => s.GetByIdAsync(80))
                .ReturnsAsync(new UnidadMedida { Id = 80, Nombre = "Ha", Activo = true, FactorConversion = 3m });
            var vm = CrearVmEdicion((int)TipoActividadEnum.Cosecha, new DatosEspecificosVM
            {
                IdCultivo = 5,
                Rendimiento = 4m,
                IdUnidadRendimiento = 70,
                HumedadGrano = 13.5m,
                SuperficieCosechada = 10m,
                IdUnidadSuperficieCosechada = 80
            });

            var labor = await EditarYCapturarAsync(vm);

            var cosecha = Assert.IsType<Cosecha>(labor);
            Assert.Equal(5, cosecha.IdCultivo);
            Assert.Equal(8m, cosecha.RendimientoTonHa);
            Assert.Equal(30m, cosecha.SuperficieCosechadaHa);
            Assert.Equal(13.5m, cosecha.HumedadGrano);
        }

        [Fact]
        public async Task EditarLabor_Acopio_MapeaTodosLosCampos()
        {
            var fechaIngreso = TimeHelper.GetArgentinaTime().AddDays(-1);
            var fechaEmbolsado = TimeHelper.GetArgentinaTime().AddDays(-2);
            var vm = CrearVmEdicion((int)TipoActividadEnum.Acopio, new DatosEspecificosVM
            {
                Codigo = "AC-1",
                TipoAcopio = TipoAcopio.Silo,
                IdCultivo = 2,
                FechaIngreso = fechaIngreso,
                CantidadActualTn = 100m,
                CapacidadTotalTn = 200m,
                HumedadGrano = 13m,
                Estado = "Activo",
                Ubicacion = "Sector 1",
                Longitud = 10m,
                Diametro = 2m,
                FechaEmbolsado = fechaEmbolsado,
                TipoSilo = "Silo 1",
                Aireacion = true,
                TemperaturaGrano = 20m,
                Empresa = "ACME",
                NumeroContrato = "C-9",
                TarifaAlmacenaje = 15m
            });

            var labor = await EditarYCapturarAsync(vm);

            var acopio = Assert.IsType<Acopio>(labor);
            Assert.Equal("AC-1", acopio.Codigo);
            Assert.Equal(TipoAcopio.Silo, acopio.TipoAcopio);
            Assert.Equal(2, acopio.IdCultivo);
            Assert.Equal((DateTime?)fechaIngreso, acopio.FechaIngreso);
            Assert.Equal(100m, acopio.CantidadActualTn);
            Assert.Equal(200m, acopio.CapacidadTotalTn);
            Assert.Equal(13m, acopio.HumedadGrano);
            Assert.Equal("Activo", acopio.Estado);
            Assert.Equal("Sector 1", acopio.Ubicacion);
            Assert.Equal(10m, acopio.Longitud);
            Assert.Equal(2m, acopio.Diametro);
            Assert.Equal((DateTime?)fechaEmbolsado, acopio.FechaEmbolsado);
            Assert.Equal("Silo 1", acopio.TipoSilo);
            Assert.Equal(true, acopio.Aireacion);
            Assert.Equal(20m, acopio.TemperaturaGrano);
            Assert.Equal("ACME", acopio.Empresa);
            Assert.Equal("C-9", acopio.NumeroContrato);
            Assert.Equal(15m, acopio.TarifaAlmacenaje);
        }

        [Fact]
        public async Task EditarLabor_AcopioSinDatos_UsaValoresPorDefecto()
        {
            var vm = CrearVmEdicion((int)TipoActividadEnum.Acopio, new DatosEspecificosVM());

            var labor = await EditarYCapturarAsync(vm);

            var acopio = Assert.IsType<Acopio>(labor);
            Assert.Equal(string.Empty, acopio.Codigo);
            Assert.Equal(TipoAcopio.SiloBolsa, acopio.TipoAcopio);
            Assert.Equal(0, acopio.IdCultivo);
            Assert.Equal(string.Empty, acopio.Estado);
            Assert.Equal(string.Empty, acopio.Ubicacion);
        }
    }

    public class CoberturaControllersFaltantes2UserContextTests
    {
        private sealed class TestSessionFeature : ISessionFeature
        {
            public ISession Session { get; set; } = null!;
        }

        private static IDataProtectionProvider CrearProveedor(bool lanzarAlDesproteger)
        {
            var protector = new Mock<IDataProtector>();
            protector.Setup(p => p.Protect(It.IsAny<byte[]>())).Returns<byte[]>(b => b);
            if (lanzarAlDesproteger)
                protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Throws(new CryptographicException("corrupto"));
            else
                protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Returns<byte[]>(b => b);

            var provider = new Mock<IDataProtectionProvider>();
            provider.Setup(p => p.CreateProtector(It.IsAny<string>())).Returns(protector.Object);
            return provider.Object;
        }

        private static (UserContext Context, InMemorySession Session, HttpContext? HttpContext) CrearContexto(
            Roles? rol = Roles.Operador,
            int? idLicencia = 1,
            int? idCampania = 1,
            int? idClienteAsesor = null,
            bool autenticado = true,
            bool conHttpContext = true,
            bool lanzarAlDesproteger = false,
            Action<InMemorySession>? prepararSesion = null)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "7"));
                claims.Add(new Claim(ClaimTypes.Name, "tester"));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
                if (idLicencia.HasValue)
                    claims.Add(new Claim("Licencia", idLicencia.Value.ToString()));
                if (idCampania.HasValue)
                    claims.Add(new Claim("Campania", idCampania.Value.ToString()));
                if (idClienteAsesor.HasValue)
                    claims.Add(new Claim("ClienteAsesor", idClienteAsesor.Value.ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            var session = new InMemorySession();

            HttpContext? httpContext = null;
            var accessor = new HttpContextAccessor();
            if (conHttpContext)
            {
                httpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                };
                httpContext.Features.Set<ISessionFeature>(new TestSessionFeature { Session = session });
                prepararSesion?.Invoke(session);
                accessor.HttpContext = httpContext;
            }

            var contexto = new UserContext(accessor, CrearProveedor(lanzarAlDesproteger));
            return (contexto, session, httpContext);
        }

        [Fact]
        public void SetLoginProcess_DuranteLogin_DevuelveLicenciaNulaYLuegoLaDelUsuario()
        {
            var (contexto, _, _) = CrearContexto(rol: Roles.Operador, idLicencia: 3, idCampania: 2);

            Assert.Equal(3, contexto.IdLicencia);

            contexto.SetLoginProcess(true);
            Assert.Null(contexto.IdLicencia);

            contexto.SetLoginProcess(false);
            Assert.Equal(3, contexto.IdLicencia);
        }

        [Fact]
        public void UsuarioAnonimo_SinHttpContext_DevuelveValoresPorDefecto()
        {
            var (contexto, _, _) = CrearContexto(conHttpContext: false);

            Assert.False(contexto.IsAuthenticated);
            Assert.Equal(0, contexto.IdUsuario);
            Assert.Null(contexto.UserName);
            Assert.Null(contexto.IdLicencia);
            Assert.Null(contexto.IdCampaña);
            Assert.Null(contexto.IdClienteAsesor);
            Assert.Null(contexto.User.IdRol);
        }

        [Fact]
        public void PrincipalSinIdentidad_UsuarioAnonimo_DevuelveValoresPorDefecto()
        {
            var (contexto, _, httpContext) = CrearContexto(autenticado: false);
            httpContext!.User = new ClaimsPrincipal();

            Assert.False(contexto.IsAuthenticated);
            Assert.Equal(0, contexto.IdUsuario);
            Assert.Null(contexto.UserName);
        }

        [Fact]
        public void ClaimsCompletos_ExponeClienteAsesorYAutenticacion()
        {
            var (contexto, _, _) = CrearContexto(
                rol: Roles.Productor, idLicencia: 4, idCampania: 6, idClienteAsesor: 42);

            Assert.True(contexto.IsAuthenticated);
            Assert.Equal(42, contexto.IdClienteAsesor);
            Assert.Equal(42, contexto.User.IdClienteAsesor);
            Assert.Equal("tester", contexto.UserName);
            Assert.Equal(4, contexto.IdLicencia);
            Assert.Equal(6, contexto.IdCampaña);
        }

        [Fact]
        public void SuperAdmin_SetSimulados_ModificaContextoYActivaSimulacion()
        {
            var (contexto, _, _) = CrearContexto(rol: Roles.SuperAdmin, idLicencia: 1, idCampania: 1);

            contexto.SetSimulatedLicencia(5);
            Assert.Equal(5, contexto.IdLicencia);
            Assert.True(contexto.IsSimulating);

            contexto.SetSimulatedCampania(9);
            Assert.Equal(9, contexto.IdCampaña);

            contexto.SetSimulatedLicencia(null);
            Assert.Equal(1, contexto.IdLicencia);
            Assert.Equal(9, contexto.IdCampaña);
        }

        [Fact]
        public void UsuarioNormal_SetSimulados_NoSeAplican()
        {
            var (contexto, _, _) = CrearContexto(rol: Roles.Operador, idLicencia: 1, idCampania: 2);

            contexto.SetSimulatedLicencia(5);
            contexto.SetSimulatedCampania(9);

            Assert.Equal(1, contexto.IdLicencia);
            Assert.Equal(2, contexto.IdCampaña);
            Assert.False(contexto.IsSimulating);
        }

        [Fact]
        public void CampaniaActivaEnSesion_DevuelveLaDeSesionSobreElClaim()
        {
            var (contexto, _, _) = CrearContexto(
                rol: Roles.Operador,
                idLicencia: 1,
                idCampania: 3,
                prepararSesion: s => s.SetString("CampaniaActiva",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes("7"))));

            Assert.Equal(7, contexto.IdCampaña);
        }

        [Fact]
        public void CampaniaActivaEnSesionCorrupta_SeEliminaYUsaClaim()
        {
            var (contexto, session, _) = CrearContexto(
                rol: Roles.Operador,
                idLicencia: 1,
                idCampania: 3,
                lanzarAlDesproteger: true,
                prepararSesion: s => s.SetString("CampaniaActiva", "corrupto"));

            Assert.Equal(3, contexto.IdCampaña);
            Assert.DoesNotContain("CampaniaActiva", session.Keys);
        }

        [Fact]
        public void SuperAdmin_SimulacionEnSesion_SeCargaDeSesion()
        {
            var (contexto, session, _) = CrearContexto(
                rol: Roles.SuperAdmin,
                idLicencia: 1,
                idCampania: 1,
                prepararSesion: s =>
                {
                    s.SetString("SimulacionLicenciaId",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes("5")));
                    s.SetString("SimulacionCampaniaId",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes("6")));
                });

            Assert.Equal(5, contexto.IdLicencia);
            Assert.Equal(6, contexto.IdCampaña);
            Assert.True(contexto.IsSimulating);
            Assert.Contains("SimulacionLicenciaId", session.Keys);
            Assert.Contains("SimulacionCampaniaId", session.Keys);
        }

        [Fact]
        public void SuperAdmin_SimulacionEnSesionCorrupta_SeEliminaYNoSimula()
        {
            var (contexto, session, _) = CrearContexto(
                rol: Roles.SuperAdmin,
                idLicencia: 1,
                idCampania: 1,
                lanzarAlDesproteger: true,
                prepararSesion: s =>
                {
                    s.SetString("SimulacionLicenciaId", "corrupta");
                    s.SetString("SimulacionCampaniaId", "corrupta");
                });

            Assert.Equal(1, contexto.IdLicencia);
            Assert.Equal(1, contexto.IdCampaña);
            Assert.False(contexto.IsSimulating);
            Assert.DoesNotContain("SimulacionLicenciaId", session.Keys);
            Assert.DoesNotContain("SimulacionCampaniaId", session.Keys);
        }
    }

    public class CoberturaControllersFaltantes2OrdenTrabajoControllerTests
    {
        private sealed class ExplosiveClaimsPrincipal : ClaimsPrincipal
        {
            public override System.Security.Principal.IIdentity? Identity
                => throw new InvalidOperationException("fallo simulado al leer la identidad");
        }

        [Fact]
        public void Index_CuandoFallaValidarAutorizacionConExcepcionGenerica_Devuelve500()
        {
            var controller = new OrdenTrabajoController(
                Mock.Of<ILogger<OrdenTrabajoController>>(),
                Mock.Of<IOrdenTrabajoService>(),
                Mock.Of<IOrdenTrabajoAdjuntoService>());
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ExplosiveClaimsPrincipal()
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(OrdenTrabajoController),
                    ActionName = nameof(OrdenTrabajoController.Index)
                }
            };

            var result = controller.Index();

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo abrir el listado de órdenes de trabajo.", response.Message);
            Assert.DoesNotContain("fallo simulado", response.Message);
        }
    }
}
