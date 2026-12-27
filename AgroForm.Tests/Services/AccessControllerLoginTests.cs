using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace AgroForm.Tests.Services
{
    public class AccessControllerLoginTests
    {
        private readonly Mock<ILogger<AccessController>> _mockLogger;
        private readonly Mock<IUsuarioService> _mockUserService;
        private readonly Mock<ICampaniaService> _mockCampaniaService;
        private readonly Mock<ILicenciaService> _mockLicenciaService;
        private readonly Mock<IUserContext> _mockUserContext;
        private readonly Mock<IWebHostEnvironment> _mockWebHostEnv;
        private readonly IMemoryCache _cache;
        private readonly AgroForm.Model.Tenancy.TenantScopeAccessor _tenantAccessor = new();

        private readonly AccessController _controller;
        private InMemorySession _session = null!;
        private ClaimsPrincipal? _ultimoPrincipal;

        public AccessControllerLoginTests()
        {
            _mockLogger = new Mock<ILogger<AccessController>>();
            _mockUserService = new Mock<IUsuarioService>();
            _mockCampaniaService = new Mock<ICampaniaService>();
            _mockLicenciaService = new Mock<ILicenciaService>();
            _mockUserContext = new Mock<IUserContext>();
            _mockWebHostEnv = new Mock<IWebHostEnvironment>();

            // Caché real compartida entre controllers del mismo test: el
            // lockout ya no vive en la sesión.
            _cache = new MemoryCache(new MemoryCacheOptions());

            _controller = CrearController();
        }

        private AccessController CrearController(ISuscripcionVigenciaService? suscripcionVigenciaService = null)
        {
            return new AccessController(
                _mockLogger.Object,
                _mockUserService.Object,
                _mockCampaniaService.Object,
                _mockLicenciaService.Object,
                _mockUserContext.Object,
                _mockWebHostEnv.Object,
                _cache,
                _tenantAccessor,
                suscripcionVigenciaService
            );
        }

        private void SetupHttpContextForLogin()
        {
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

            var authServiceMock = new Mock<IAuthenticationService>();
            authServiceMock
                .Setup(_ => _.SignInAsync(It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<AuthenticationProperties>()))
                .Callback<HttpContext, string, ClaimsPrincipal, AuthenticationProperties>((_, _, principal, _) => _ultimoPrincipal = principal)
                .Returns(Task.CompletedTask);

            services.AddSingleton<IAuthenticationService>(authServiceMock.Object);
            services.AddLogging();
            services.AddMvc();
            services.AddSingleton<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory, Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionaryFactory>();
            
            var serviceProvider = services.BuildServiceProvider();

            var httpContext = new DefaultHttpContext();
            httpContext.RequestServices = serviceProvider;

            _session = new InMemorySession();
            httpContext.Session = _session;

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
            
            var urlHelperMock = new Mock<Microsoft.AspNetCore.Mvc.IUrlHelper>();
            _controller.Url = urlHelperMock.Object;

            // Validar contraseña por defecto (exitoso para la mayoría de tests)
            _mockUserService.Setup(x => x.ValidateUserAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        }

        private void SetupHttpContextForClaims(params Claim[] claims)
        {
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddSingleton(Mock.Of<IAuthenticationService>());
            services.AddLogging();
            services.AddMvc();
            services.AddSingleton<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory, Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionaryFactory>();

            var httpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider()
            };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));

            _session = new InMemorySession();
            httpContext.Session = _session;

            _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            _controller.Url = new Mock<IUrlHelper>().Object;
        }

        [Fact]
        public async Task Login_PasswordIncorrecta_RetornaErrorGenerico()
        {
            SetupHttpContextForLogin();
            var email = "test@example.com";
            var password = "password-incorrecta";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Test User", IdLicencia = 1, SuperAdmin = false, Activo = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockUserService
                .Setup(x => x.ValidateUserAsync(email, password))
                .ReturnsAsync(false);

            var result = await _controller.Login(email, password, false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", viewResult.ViewData["Error"]);
            Assert.False(_controller.ControllerContext.HttpContext.Response.Headers.ContainsKey("Clear-Site-Data"));
            Assert.Null(_tenantAccessor.Current);
            _mockLicenciaService.Verify(s => s.ObtenerParaLoginAsync(It.IsAny<int>()), Times.Never);
            _mockCampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Login_UsuarioInactivo_RetornaErrorGenerico()
        {
            SetupHttpContextForLogin();
            var email = "inactivo@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Inactivo", IdLicencia = 1, SuperAdmin = false, Activo = false
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);

            var result = await _controller.Login(email, password, false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task Login_UsuarioConLicenciaInactiva_RetornaError()
        {
            SetupHttpContextForLogin();
            var email = "test@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Test User", IdLicencia = 1, SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaInactiva = new Licencia { Id = 1, Activo = false };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaInactiva));

            var result = await _controller.Login(email, password, false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.True(viewResult.ViewData.ContainsKey("Error"));
            Assert.Equal("Su licencia está deshabilitada. Contacte al administrador.", viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task Login_SuperAdminConLicenciaInactiva_PermiteAcceso()
        {
            SetupHttpContextForLogin();
            var email = "admin@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Admin User", IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin, SuperAdmin = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña"));

            var result = await _controller.Login(email, password, false);

            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirectResult.ActionName);
            Assert.Equal("Administrador", redirectResult.ControllerName);
        }

        [Fact]
        public async Task Login_UsuarioConLicenciaActiva_PermiteAcceso()
        {
            SetupHttpContextForLogin();
            var email = "test@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Test User", IdLicencia = 1, SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaActiva = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaActiva));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña"));

            var result = await _controller.Login(email, password, false);

            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirectResult.ActionName);
            Assert.Equal("Home", redirectResult.ControllerName);
            Assert.False(_controller.ControllerContext.HttpContext.Response.Headers.ContainsKey("Clear-Site-Data"));
        }

        [Fact]
        public async Task Login_ConLicenciaActiva_ValidaLicenciaYCampaniaEnScopeDeLaLicenciaYLoCierra()
        {
            SetupHttpContextForLogin();
            var email = "scope@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Scope", IdLicencia = 7,
                SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaActiva = new Licencia { Id = 7, Activo = true };
            int? licenciaEnValidacion = null;
            int? licenciaEnCampania = null;

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(7))
                .Callback<int>(_ => licenciaEnValidacion = _tenantAccessor.Current?.IdLicencia)
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaActiva));
            _mockCampaniaService
                .Setup(x => x.GetCurrentByLicencia(7))
                .Callback<int?>(_ => licenciaEnCampania = _tenantAccessor.Current?.IdLicencia)
                .ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña"));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal(7, licenciaEnValidacion);
            Assert.Equal(7, licenciaEnCampania);
            Assert.Null(_tenantAccessor.Current);
        }

        [Fact]
        public async Task Login_LicenciaInactiva_CierraElScopeAlSalirYNoBuscaCampania()
        {
            SetupHttpContextForLogin();
            var email = "inactiva@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Licencia Inactiva", IdLicencia = 5,
                SuperAdmin = false, EmailConfirmed = true
            };
            int? licenciaEnValidacion = null;

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(5))
                .Callback<int>(_ => licenciaEnValidacion = _tenantAccessor.Current?.IdLicencia)
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = false }));

            var result = await _controller.Login(email, "password123", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Su licencia está deshabilitada. Contacte al administrador.", viewResult.ViewData["Error"]);
            Assert.Equal(5, licenciaEnValidacion);
            Assert.Null(_tenantAccessor.Current);
            _mockCampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Login_PruebaVencida_CierraElScopeAlSalirYNoBuscaCampania()
        {
            SetupHttpContextForLogin();
            var email = "prueba-scope@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Prueba", IdLicencia = 5,
                SuperAdmin = false, EmailConfirmed = true
            };
            int? licenciaEnValidacion = null;

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(5))
                .Callback<int>(_ => licenciaEnValidacion = _tenantAccessor.Current?.IdLicencia)
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 5,
                    Activo = true,
                    EsPrueba = true,
                    FechaFinPrueba = TimeHelper.GetArgentinaTime().AddDays(-1)
                }));

            var result = await _controller.Login(email, "password123", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Su licencia de prueba ha expirado. Contacte al administrador.", viewResult.ViewData["Error"]);
            Assert.Equal(5, licenciaEnValidacion);
            Assert.Null(_tenantAccessor.Current);
            _mockCampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Login_SuscripcionSuspendeLicencia_RechazaYCierraElScope()
        {
            SetupHttpContextForLogin();
            var email = "suspendida@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Suspendida", IdLicencia = 5,
                SuperAdmin = false, EmailConfirmed = true
            };
            var vigencia = new Mock<ISuscripcionVigenciaService>();
            int? licenciaEnVigencia = null;
            vigencia
                .Setup(v => v.EvaluarLicenciaAsync(5, It.IsAny<CancellationToken>()))
                .Callback<int, CancellationToken>((_, _) => licenciaEnVigencia = _tenantAccessor.Current?.IdLicencia)
                .ReturnsAsync(true);

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 5, Activo = false }));

            var controller = CrearController(vigencia.Object);
            controller.ControllerContext = _controller.ControllerContext;
            controller.Url = _controller.Url;
            var result = await controller.Login(email, "password123", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Su licencia está deshabilitada. Contacte al administrador.", viewResult.ViewData["Error"]);
            Assert.Equal(5, licenciaEnVigencia);
            Assert.Null(_tenantAccessor.Current);
            vigencia.Verify(v => v.EvaluarLicenciaAsync(5, It.IsAny<CancellationToken>()), Times.Once);
            _mockCampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Login_ExitosoConCampania_EmiteClaimsDeSuLicenciaYCampaniaYReseteaCampaniaActiva()
        {
            SetupHttpContextForLogin();
            var email = "claims@example.com";
            var user = new Usuario
            {
                Id = 3,
                Email = email,
                Nombre = "Claims",
                IdLicencia = 7,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                SuperAdmin = false,
                Activo = true,
                EmailConfirmed = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(7))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 7, Activo = true }));
            _mockCampaniaService
                .Setup(x => x.GetCurrentByLicencia(7))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania { Id = 9, Nombre = "2026/27", IdLicencia = 7 }));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.NotNull(_ultimoPrincipal);
            Assert.Equal("3", _ultimoPrincipal!.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            Assert.Equal("7", _ultimoPrincipal.FindFirst("Licencia")?.Value);
            Assert.Equal("9", _ultimoPrincipal.FindFirst("Campania")?.Value);
            Assert.Equal(((int)AgroForm.Model.EnumClass.Roles.Operador).ToString(),
                _ultimoPrincipal.FindFirst(ClaimTypes.Role)?.Value);
            _mockUserContext.Verify(u => u.SetCampaniaActiva(null), Times.Once);
            Assert.Null(_tenantAccessor.Current);
            var setCookie = _controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=7.3.9", setCookie);
        }

        [Fact]
        public async Task Login_SinCampania_EmiteClaimDeCampaniaVacia()
        {
            SetupHttpContextForLogin();
            var email = "sincampania@example.com";
            var user = new Usuario
            {
                Id = 3,
                Email = email,
                Nombre = "Sin Campaña",
                IdLicencia = 7,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                SuperAdmin = false,
                Activo = true,
                EmailConfirmed = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(7))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 7, Activo = true }));
            _mockCampaniaService
                .Setup(x => x.GetCurrentByLicencia(7))
                .ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña", "NOT_FOUND"));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.NotNull(_ultimoPrincipal);
            Assert.Equal("7", _ultimoPrincipal!.FindFirst("Licencia")?.Value);
            Assert.Equal("", _ultimoPrincipal.FindFirst("Campania")?.Value);
        }

        [Fact]
        public async Task Login_Exitoso_NoAgregaClearSiteDataParaConservarLaColaOffline()
        {
            SetupHttpContextForLogin();
            var email = "offline@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Offline", IdLicencia = 1, SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaActiva = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaActiva));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña"));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.False(_controller.ControllerContext.HttpContext.Response.Headers.ContainsKey("Clear-Site-Data"));
        }

        [Fact]
        public async Task Login_Exitoso_EscribeCookieIdentidadOfflineConLicenciaUsuarioYCampania()
        {
            SetupHttpContextForLogin();
            var email = "offline@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Offline", IdLicencia = 1, SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaActiva = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaActiva));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(
                OperationResult<Campania>.SuccessResult(new Campania { Id = 7, Nombre = "2026/27", IdLicencia = 1 }));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            var setCookie = _controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=1.1.7", setCookie);
            Assert.DoesNotContain("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.False(_controller.ControllerContext.HttpContext.Response.Headers.ContainsKey("Clear-Site-Data"));
        }

        [Fact]
        public async Task Login_Exitoso_SinCampania_EliminaCookieIdentidadOfflineAnterior()
        {
            SetupHttpContextForLogin();
            var email = "offline@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Offline", IdLicencia = 1, SuperAdmin = false, EmailConfirmed = true
            };
            var licenciaActiva = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licenciaActiva));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("No hay campaña"));

            var result = await _controller.Login(email, "password123", false);

            Assert.IsType<RedirectToActionResult>(result);
            var setCookie = _controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Login_UsuarioNoConfirmado_NoPermiteAccesoYMuestraReenvio()
        {
            SetupHttpContextForLogin();
            var email = "pendiente@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Pendiente", IdLicencia = 1, SuperAdmin = false,
                Activo = true, EmailConfirmed = false
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);

            var result = await _controller.Login(email, password, false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Contains("no está activada", viewResult.ViewData["Error"]?.ToString());
            Assert.Equal(true, viewResult.ViewData["MostrarReenviar"]);
            Assert.Equal(email, viewResult.ViewData["EmailNoConfirmado"]);
        }

        [Fact]
        public async Task Login_UsuarioSinLicencia_RetornaError()
        {
            SetupHttpContextForLogin();
            var email = "test@example.com";
            var password = "password123";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Test User", IdLicencia = null, SuperAdmin = false, EmailConfirmed = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);

            var result = await _controller.Login(email, password, false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.True(viewResult.ViewData.ContainsKey("Error"));
            Assert.Equal("Usuario sin licencia asignada. Contacte al administrador.", viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task Login_TresIntentosFallidos_BloqueaQuinceMinutos()
        {
            SetupHttpContextForLogin();
            var email = "bloqueo@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Bloqueo", IdLicencia = 1, SuperAdmin = false, Activo = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "mal")).ReturnsAsync(false);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "bien")).ReturnsAsync(true);

            for (var i = 0; i < 3; i++)
            {
                var intento = await _controller.Login(email, "mal", false);
                Assert.IsType<ViewResult>(intento);
            }

            var bloqueado = await _controller.Login(email, "bien", false);

            var viewResult = Assert.IsType<ViewResult>(bloqueado);
            Assert.Contains("Demasiados intentos fallidos", viewResult.ViewData["Error"]?.ToString());
        }

        [Fact]
        public async Task Login_Exitoso_LimpiaLosIntentosFallidos()
        {
            SetupHttpContextForLogin();
            var email = "limpia@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Limpia", IdLicencia = 1, SuperAdmin = false, Activo = true, EmailConfirmed = true
            };
            var licencia = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "mal")).ReturnsAsync(false);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "bien")).ReturnsAsync(true);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña"));

            await _controller.Login(email, "mal", false);
            await _controller.Login(email, "mal", false);
            var result = await _controller.Login(email, "bien", false);

            Assert.IsType<RedirectToActionResult>(result);

            // Si el contador no se hubiera limpiado, estos dos fallos alcanzarían
            // el umbral de 3 y el siguiente login válido quedaría bloqueado.
            await _controller.Login(email, "mal", false);
            await _controller.Login(email, "mal", false);
            var segundoLogin = await _controller.Login(email, "bien", false);

            Assert.IsType<RedirectToActionResult>(segundoLogin);
        }

        [Fact]
        public async Task Login_LockoutPersisteAunqueSeBorreLaSesion()
        {
            SetupHttpContextForLogin();
            var email = "sesion-nueva@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Sesión Nueva", IdLicencia = 1, SuperAdmin = false, Activo = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "mal")).ReturnsAsync(false);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "bien")).ReturnsAsync(true);

            for (var i = 0; i < 3; i++)
                Assert.IsType<ViewResult>(await _controller.Login(email, "mal", false));

            // Otro controller (otra cookie/sesión) pero misma caché en proceso.
            var otroController = CrearController();
            var otroContexto = new DefaultHttpContext
            {
                RequestServices = _controller.HttpContext.RequestServices,
                Session = new InMemorySession()
            };
            otroController.ControllerContext = new ControllerContext { HttpContext = otroContexto };
            otroController.Url = new Mock<IUrlHelper>().Object;

            var result = await otroController.Login(email, "bien", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Contains("Demasiados intentos fallidos", viewResult.ViewData["Error"]?.ToString());
        }

        [Fact]
        public async Task Login_BloqueoExpirado_ReiniciaElContadorDeIntentos()
        {
            SetupHttpContextForLogin();
            var email = "expirado@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Expirado", IdLicencia = 1, SuperAdmin = false, Activo = true, EmailConfirmed = true
            };
            var licencia = new Licencia { Id = 1, Activo = true };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "mal")).ReturnsAsync(false);
            _mockUserService.Setup(x => x.ValidateUserAsync(email, "bien")).ReturnsAsync(true);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña"));

            // Bloqueo ya vencido y dos intentos viejos que no deben arrastrarse.
            _cache.Set($"LoginLockout_{email}", DateTimeOffset.UtcNow.AddMinutes(-1), TimeSpan.FromMinutes(1));
            _cache.Set($"LoginAttempts_{email}", 2, TimeSpan.FromMinutes(1));

            // Un solo fallo nuevo no debe volver a bloquear la cuenta.
            var fallo = await _controller.Login(email, "mal", false);
            var falloView = Assert.IsType<ViewResult>(fallo);
            Assert.Equal("Email o contraseña incorrectos.", falloView.ViewData["Error"]);
            Assert.True(_cache.TryGetValue($"LoginAttempts_{email}", out int intentos));
            Assert.Equal(1, intentos);

            var exitoso = await _controller.Login(email, "bien", false);

            Assert.IsType<RedirectToActionResult>(exitoso);
        }

        [Fact]
        public async Task Login_LicenciaDePruebaVencida_RetornaError()
        {
            SetupHttpContextForLogin();
            var email = "prueba@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Prueba", IdLicencia = 1, SuperAdmin = false, Activo = true, EmailConfirmed = true
            };
            var licencia = new Licencia
            {
                Id = 1,
                Activo = true,
                EsPrueba = true,
                FechaFinPrueba = TimeHelper.GetArgentinaTime().AddDays(-1)
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService.Setup(x => x.ObtenerParaLoginAsync(1)).ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));

            var result = await _controller.Login(email, "password123", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Su licencia de prueba ha expirado. Contacte al administrador.", viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task Login_SuperAdminConSimulacionActiva_RedirigeAHome()
        {
            SetupHttpContextForLogin();
            var email = "super@example.com";
            var user = new Usuario
            {
                Id = 1, Email = email, Nombre = "Super", IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin, SuperAdmin = true, Activo = true
            };

            _session.SetString("SimulacionLicenciaId", "1");
            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockCampaniaService.Setup(x => x.GetCurrentByLicencia(1)).ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña"));

            var result = await _controller.Login(email, "password123", false);

            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Home", redirectResult.ControllerName);
        }

        [Fact]
        public async Task GetUserProfile_SesionSinRol_RedirigeALogin()
        {
            SetupHttpContextForClaims(
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "sinrol"),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"));

            var result = await _controller.GetUserProfile(1);

            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirectResult.ActionName);
            Assert.Equal("Access", redirectResult.ControllerName);
        }

        [Fact]
        public async Task GetUserProfile_RolInvalido_RedirigeALogin()
        {
            SetupHttpContextForClaims(
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "rolinvalido"),
                new Claim(ClaimTypes.Role, "99"),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"));

            var result = await _controller.GetUserProfile(1);

            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirectResult.ActionName);
            Assert.Equal("Access", redirectResult.ControllerName);
        }

        [Theory]
        [InlineData(AgroForm.Model.EnumClass.Roles.Productor)]
        [InlineData(AgroForm.Model.EnumClass.Roles.Lectura)]
        [InlineData(AgroForm.Model.EnumClass.Roles.Contador)]
        public async Task Login_RolesNuevos_EmiteClaimDeRolYRedirigeAlHome(AgroForm.Model.EnumClass.Roles rol)
        {
            SetupHttpContextForLogin();
            var email = $"rol-{rol.ToString().ToLowerInvariant()}@example.com";
            var user = new Usuario
            {
                Id = 3,
                Email = email,
                Nombre = "Rol Nuevo",
                IdLicencia = 7,
                Rol = rol,
                IdClienteAsesor = rol is AgroForm.Model.EnumClass.Roles.Productor or AgroForm.Model.EnumClass.Roles.Lectura
                    ? 42
                    : null,
                SuperAdmin = false,
                Activo = true,
                EmailConfirmed = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);
            _mockLicenciaService
                .Setup(x => x.ObtenerParaLoginAsync(7))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 7, Activo = true }));
            _mockCampaniaService
                .Setup(x => x.GetCurrentByLicencia(7))
                .ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña"));

            var result = await _controller.Login(email, "password123", false);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Home", redirect.ControllerName);
            Assert.NotNull(_ultimoPrincipal);
            Assert.Equal(((int)rol).ToString(), _ultimoPrincipal!.FindFirst(ClaimTypes.Role)?.Value);
            Assert.Equal(rol, AgroForm.Business.Services.UtilidadService.GetRol(_ultimoPrincipal));
            Assert.Equal(
                rol,
                AgroForm.Business.Services.UtilidadService.GetClaimValue<AgroForm.Model.EnumClass.Roles?>(
                    _ultimoPrincipal,
                    ClaimTypes.Role));
            var clienteClaim = _ultimoPrincipal!.FindFirst("ClienteAsesor")?.Value;
            if (rol is AgroForm.Model.EnumClass.Roles.Productor or AgroForm.Model.EnumClass.Roles.Lectura)
                Assert.Equal("42", clienteClaim);
            else
                Assert.Null(clienteClaim);
        }

        [Fact]
        public async Task Login_RolIndefinidoEnBase_NoEmiteCookie()
        {
            SetupHttpContextForLogin();
            var email = "rolraro@example.com";
            var user = new Usuario
            {
                Id = 4,
                Email = email,
                Nombre = "Rol Raro",
                IdLicencia = 7,
                Rol = (AgroForm.Model.EnumClass.Roles)99,
                SuperAdmin = false,
                Activo = true,
                EmailConfirmed = true
            };

            _mockUserService.Setup(x => x.GetUserByEmailAsync(email)).ReturnsAsync(user);

            var result = await _controller.Login(email, "password123", false);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", viewResult.ViewData["Error"]);
            Assert.Null(_ultimoPrincipal);
            _mockLicenciaService.Verify(s => s.ObtenerParaLoginAsync(It.IsAny<int>()), Times.Never);
            _mockCampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Logout_LimpiaSesionYAgregaClearSiteData()
        {
            var authService = new Mock<IAuthenticationService>();
            authService
                .Setup(a => a.SignOutAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string?>(),
                    It.IsAny<AuthenticationProperties?>()))
                .Returns(Task.CompletedTask);
            var services = new ServiceCollection();
            services.AddSingleton(authService.Object);

            var httpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider()
            };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "admin")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            _controller.Url = new Mock<IUrlHelper>().Object;

            var result = await _controller.Logout();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            Assert.Equal("\"cache\", \"storage\"", httpContext.Response.Headers["Clear-Site-Data"].ToString());
            var setCookie = httpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
            _mockUserContext.Verify(c => c.ClearSimulation(), Times.Once);
            _mockUserContext.Verify(c => c.SetCampaniaActiva(null), Times.Once);
            authService.Verify(a => a.SignOutAsync(httpContext, "AgroFormAuth", It.IsAny<AuthenticationProperties?>()), Times.Once);
        }
    }
}
