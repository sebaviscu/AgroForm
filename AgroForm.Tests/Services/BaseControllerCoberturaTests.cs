using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class BaseControllerCoberturaTests
    {
        private sealed class BaseProbeController : BaseController<Campo, CampoVM, ICampoService>
        {
            public BaseProbeController(ILogger<BaseProbeController> logger, ICampoService service)
                : base(logger, service)
            {
            }

            public string ExponerCurrentUser() => CurrentUser;

            public UserAuth ExponerValidarAutorizacion(Roles[]? rolesPermitidos = null)
                => ValidarAutorizacion(rolesPermitidos);

            public Task ExponerUpdateClaimAsync(string claimType, string? newValue = null)
                => UpdateClaimAsync(claimType, newValue);

            public IActionResult ExponerHandleException(
                Exception? ex,
                string errorMessage,
                string endpoint = "",
                object? model = null,
                params (string Key, object Value)[] additionalData)
                => HandleException(ex, errorMessage, endpoint, model, additionalData);

            public TDest ExponerMap<TSource, TDest>(TSource source) => Map<TSource, TDest>(source);

            public Campo ExponerMapEntradaSegura(CampoVM dto, bool esAlta)
                => MapEntradaSegura(dto, esAlta);

            public IActionResult? EjecutarOnActionExecuting(ActionExecutingContext context)
            {
                OnActionExecuting(context);
                return context.Result;
            }
        }

        private sealed class CapturingLogger<T> : ILogger<T>
        {
            public List<string> Entradas { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Entradas.Add(formatter(state, exception));
            }
        }

        private sealed class ModeloQueFallaAlSerializar
        {
            public string Nombre => "Valor";

            public string Falla
            {
                get => throw new InvalidOperationException("falla de serialización");
            }
        }

        private static BaseProbeController CrearProbe(
            Mock<ICampoService>? service = null,
            Roles? rol = Roles.Administrador,
            bool autenticado = true,
            ILogger<BaseProbeController>? logger = null)
        {
            var controller = new BaseProbeController(
                logger ?? new CapturingLogger<BaseProbeController>(),
                (service ?? new Mock<ICampoService>()).Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "9"));
                claims.Add(new Claim(ClaimTypes.Name, "tester"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "3"));
                claims.Add(new Claim("ClienteAsesor", "10"));
                claims.Add(new Claim("Moneda", "1"));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity();

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = "BaseProbe",
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static T LeerPropiedadJson<T>(JsonResult result, string nombre)
        {
            var value = result.Value!;
            var prop = value.GetType().GetProperty(nombre);
            Assert.NotNull(prop);
            return Assert.IsType<T>(prop!.GetValue(value));
        }

        private static ActionExecutingContext CrearContextoAccion(HttpContext httpContext)
        {
            var actionContext = new ActionContext(
                httpContext,
                new RouteData(),
                new ControllerActionDescriptor());
            return new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?>(),
                new object());
        }

        [Fact]
        public void ValidarAutorizacion_SinAutenticar_LanzaUnauthorizedAccessException()
        {
            // Arrange
            var controller = CrearProbe(autenticado: false);

            // Act & Assert
            Assert.Throws<UnauthorizedAccessException>(
                () => controller.ExponerValidarAutorizacion(new[] { Roles.Administrador }));
        }

        [Fact]
        public void ValidarAutorizacion_SinRolesExplicitos_UsaLecturaYMapeaClaims()
        {
            // Arrange
            var controller = CrearProbe(rol: Roles.Contador);

            // Act
            var user = controller.ExponerValidarAutorizacion();

            // Assert
            Assert.True(user.Result);
            Assert.Equal(Roles.Contador, user.IdRol);
            Assert.Equal("tester", user.UserName);
            Assert.Equal(9, user.IdUsuario);
            Assert.Equal(1, user.IdLicencia);
            Assert.Equal(3, user.IdCampaña);
            Assert.Equal(10, user.IdClienteAsesor);
            Assert.Equal(Monedas.Peso, user.Moneda);
        }

        [Fact]
        public void ValidarAutorizacion_RolAusente_LanzaAccessViolationException()
        {
            // Arrange
            var controller = CrearProbe(rol: null);

            // Act & Assert
            Assert.Throws<AccessViolationException>(
                () => controller.ExponerValidarAutorizacion(new[] { Roles.Administrador }));
        }

        [Fact]
        public void ValidarAutorizacion_SuperAdmin_PasaAunqueNoEsteEnLaLista()
        {
            // Arrange
            var controller = CrearProbe(rol: Roles.SuperAdmin);

            // Act
            var user = controller.ExponerValidarAutorizacion(new[] { Roles.Administrador });

            // Assert
            Assert.True(user.Result);
            Assert.Equal(Roles.SuperAdmin, user.IdRol);
        }

        [Fact]
        public async Task GetAllDataTable_ExitoYFallo_RetornaJsonOBadRequest()
        {
            // Arrange exito
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Campo A" }
                }));
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.GetAllDataTable();

            // Assert exito
            var json = Assert.IsType<JsonResult>(okResult);
            Assert.True(LeerPropiedadJson<bool>(json, "success"));
            var data = LeerPropiedadJson<List<CampoVM>>(json, "data");
            Assert.Single(data);
            Assert.Equal("Campo A", data[0].Nombre);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error de lectura", "DATABASE_ERROR"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.GetAllDataTable();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            Assert.Equal("Error de lectura", bad.Value);
        }

        [Fact]
        public async Task GetAll_ExitoYFallo_RetornaListaOError()
        {
            // Arrange exito
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Campo A" }
                }));
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.GetAll();

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Single(response.ListObject!);
            Assert.Equal("Campo A", response.ListObject![0].Nombre);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error lista", "DATABASE_ERROR"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.GetAll();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Error lista", failResponse.Message);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitoYFallo_RetornaListaOError()
        {
            // Arrange exito
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 2, IdLicencia = 1, Nombre = "Campo Detalle" }
                }));
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.GetAllWithDetailsAsync();

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("Campo Detalle", response.ListObject![0].Nombre);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error detalle", "DATABASE_ERROR"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.GetAllWithDetailsAsync();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Error detalle", failResponse.Message);
        }

        [Fact]
        public async Task GetById_ExitoYNoEncontrado_RetornaOkONotFound()
        {
            // Arrange exito
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo
                {
                    Id = 5,
                    IdLicencia = 1,
                    Nombre = "Campo Cinco"
                }));
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.GetById(5);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Campo Cinco", response.Object.Nombre);
            Assert.Equal("Registro encontrado", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campo>.Failure("No se encontró el registro", "NOT_FOUND"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.GetById(5);

            // Assert fallo
            var notFound = Assert.IsType<NotFoundObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(notFound.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No se encontró el registro", failResponse.Message);
        }

        [Fact]
        public async Task Create_ExitoYFallo_DescartaDatosDelServidorYDevuelveRespuesta()
        {
            // Arrange exito
            Campo? capturado = null;
            int? idRecibido = null;
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .Callback<Campo>(c =>
                {
                    capturado = c;
                    idRecibido = c.Id;
                })
                .ReturnsAsync((Campo c) =>
                {
                    c.Id = 10;
                    return OperationResult<Campo>.SuccessResult(c);
                });
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.Create(new CampoVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Campo Nuevo",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante"
            });

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(10, response.Object!.Id);
            Assert.Equal("Campo Nuevo", response.Object.Nombre);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(0, idRecibido);
            Assert.Null(capturado!.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.Failure("Validación fallida", "VALIDATION_ERROR"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.Create(new CampoVM { Nombre = "Campo" });

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Validación fallida", failResponse.Message);
        }

        [Fact]
        public async Task Update_ExitoYFallo_MapeaYDevuelveError()
        {
            // Arrange exito
            Campo? capturado = null;
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.UpdateAsync(It.IsAny<Campo>()))
                .Callback<Campo>(c => capturado = c)
                .ReturnsAsync((Campo c) => OperationResult<Campo>.SuccessResult(c));
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.Update(new CampoVM
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Campo Editado",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante"
            });

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Campo Editado", capturado.Nombre);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.UpdateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.Failure("No existe", "NOT_FOUND"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.Update(new CampoVM { Id = 99 });

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No existe", failResponse.Message);
        }

        [Fact]
        public async Task Delete_ExitoYFallo_RetornaOkOBadRequest()
        {
            // Arrange exito
            var serviceOk = new Mock<ICampoService>();
            serviceOk.Setup(s => s.DeleteAsync(5)).ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearProbe(serviceOk);

            // Act exito
            var okResult = await controllerOk.Delete(5);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            serviceOk.Verify(s => s.DeleteAsync(5), Times.Once);

            // Arrange fallo
            var serviceFail = new Mock<ICampoService>();
            serviceFail.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            var controllerFail = CrearProbe(serviceFail);

            // Act fallo
            var failResult = await controllerFail.Delete(5);

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No existe", failResponse.Message);
        }

        [Fact]
        public void HandleException_UnauthorizedAccess_RedirigeALogin()
        {
            // Arrange
            var controller = CrearProbe();

            // Act
            var result = controller.ExponerHandleException(
                new UnauthorizedAccessException("sin sesión"), "Error de autorización");

            // Assert
            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public void HandleException_AccessViolation_Retorna403ConMensajeFuncional()
        {
            // Arrange
            var controller = CrearProbe();

            // Act
            var result = controller.ExponerHandleException(
                new AccessViolationException("detalle interno"), "No tiene permisos");

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("No tiene permisos", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public void HandleException_ConModeloAnidadoYAdditionalData_Retorna500YRedactaSecretos()
        {
            // Arrange
            var logger = new CapturingLogger<BaseProbeController>();
            var controller = CrearProbe(logger: logger);
            var model = new
            {
                Nombre = "Juan",
                Email = "juan@test.com",
                Password = "S3creto-uno",
                RepetirPassword = (string?)null,
                ApiKey = "api-secreta",
                Token = "token-secreto",
                ConnectionString = "Server=secreto",
                Items = new[]
                {
                    new { Password = "secret-array", Token = "token-array" }
                }
            };

            // Act
            var result = controller.ExponerHandleException(
                new InvalidOperationException("detalle interno"),
                "Error funcional",
                "EndpointX",
                model,
                ("IdLicencia", 1),
                ("Extra", "valor"));

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error funcional", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);

            var log = string.Join("\n", logger.Entradas);
            Assert.Contains("juan@test.com", log);
            Assert.Contains("***REDACTED***", log);
            Assert.Contains("IdLicencia", log);
            Assert.Contains("Extra", log);
            foreach (var secreto in new[]
                     {
                         "S3creto-uno", "api-secreta", "token-secreto",
                         "Server=secreto", "secret-array", "token-array"
                     })
            {
                Assert.DoesNotContain(secreto, log);
            }
        }

        [Fact]
        public void HandleException_ErrorAlSerializarModelo_LoRegistraYRetorna500()
        {
            // Arrange
            var logger = new CapturingLogger<BaseProbeController>();
            var controller = CrearProbe(logger: logger);

            // Act
            var result = controller.ExponerHandleException(
                new InvalidOperationException("boom"),
                "Error funcional",
                "Endpoint",
                new ModeloQueFallaAlSerializar());

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error funcional", response.Message);
            var log = string.Join("\n", logger.Entradas);
            Assert.Contains("Error al serializar model", log);
        }

        [Fact]
        public void HandleException_SinModeloNiDatosAdicionales_Usa500YNoIncluyeModelRequest()
        {
            // Arrange
            var logger = new CapturingLogger<BaseProbeController>();
            var controller = CrearProbe(logger: logger);

            // Act
            var result = controller.ExponerHandleException(
                new InvalidOperationException("boom"),
                "Error simple",
                "Endpoint",
                null,
                null!);

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var log = string.Join("\n", logger.Entradas);
            Assert.DoesNotContain("ModelRequest", log);
        }

        [Fact]
        public async Task UpdateClaimAsync_Autenticado_ReemplazaClaimReemiteCookieYActualizaUser()
        {
            // Arrange
            var controller = CrearProbe();
            controller.HttpContext.Request.Headers["Cookie"] = "AgroFormAuth=cookie-test";

            ClaimsPrincipal? principalReemitido = null;
            AuthenticationProperties? propiedades = null;
            var authService = new Mock<IAuthenticationService>();
            authService.Setup(a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string?>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties?>()))
                .Callback<HttpContext, string?, ClaimsPrincipal, AuthenticationProperties?>((_, _, p, props) =>
                {
                    principalReemitido = p;
                    propiedades = props;
                })
                .Returns(Task.CompletedTask);

            var services = new ServiceCollection();
            services.AddSingleton(authService.Object);
            using var provider = services.BuildServiceProvider();
            controller.HttpContext.RequestServices = provider;

            // Act
            await controller.ExponerUpdateClaimAsync("Moneda", "2");

            // Assert
            Assert.NotNull(principalReemitido);
            Assert.NotNull(propiedades);
            Assert.Single(principalReemitido!.FindAll("Moneda"));
            Assert.Equal("2", principalReemitido.FindFirst("Moneda")!.Value);
            Assert.Equal("2", controller.HttpContext.User.FindFirst("Moneda")!.Value);
            Assert.Equal("tester", controller.HttpContext.User.Identity!.Name);
            authService.Verify(a => a.SignInAsync(
                controller.HttpContext,
                "AgroFormAuth",
                It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()), Times.Once);
        }

        [Fact]
        public async Task UpdateClaimAsync_SinNuevoValor_EliminaElClaimYReemiteCookie()
        {
            // Arrange
            var controller = CrearProbe();
            ClaimsPrincipal? principalReemitido = null;
            var authService = new Mock<IAuthenticationService>();
            authService.Setup(a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string?>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties?>()))
                .Callback<HttpContext, string?, ClaimsPrincipal, AuthenticationProperties?>((_, _, p, _) =>
                    principalReemitido = p)
                .Returns(Task.CompletedTask);

            var services = new ServiceCollection();
            services.AddSingleton(authService.Object);
            using var provider = services.BuildServiceProvider();
            controller.HttpContext.RequestServices = provider;

            // Act
            await controller.ExponerUpdateClaimAsync("Moneda", null);

            // Assert
            Assert.NotNull(principalReemitido);
            Assert.Empty(principalReemitido!.FindAll("Moneda"));
            Assert.Empty(controller.HttpContext.User.FindAll("Moneda"));
            authService.Verify(a => a.SignInAsync(
                It.IsAny<HttpContext>(),
                "AgroFormAuth",
                It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()), Times.Once);
        }

        [Fact]
        public async Task UpdateClaimAsync_SinAutenticacion_LanzaUnauthorizedAccessException()
        {
            // Arrange
            var controller = CrearProbe(autenticado: false);

            // Act & Assert
            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => controller.ExponerUpdateClaimAsync("Moneda", "2"));
        }

        [Fact]
        public void OnActionExecuting_SinAutenticarSinAjax_RedirigeALogin()
        {
            // Arrange
            var controller = CrearProbe(autenticado: false);
            var context = CrearContextoAccion(controller.HttpContext);

            // Act
            var result = controller.EjecutarOnActionExecuting(context);

            // Assert
            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public void OnActionExecuting_SinAutenticarAjaxXRequestedWith_RetornaUnAuthorized()
        {
            // Arrange
            var controller = CrearProbe(autenticado: false);
            controller.HttpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
            var context = CrearContextoAccion(controller.HttpContext);

            // Act
            var result = controller.EjecutarOnActionExecuting(context);

            // Assert
            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public void OnActionExecuting_SinAutenticarAcceptJson_RetornaUnAuthorized()
        {
            // Arrange
            var controller = CrearProbe(autenticado: false);
            controller.HttpContext.Request.Headers["Accept"] = "application/json";
            var context = CrearContextoAccion(controller.HttpContext);

            // Act
            var result = controller.EjecutarOnActionExecuting(context);

            // Assert
            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public void OnActionExecuting_Autenticado_NoInterceptaLaAccion()
        {
            // Arrange
            var controller = CrearProbe();
            var context = CrearContextoAccion(controller.HttpContext);

            // Act
            var result = controller.EjecutarOnActionExecuting(context);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public void CurrentUser_ConClaimDeNombre_RetornaNombreYAnonimoSinUsuario()
        {
            // Arrange
            var autenticado = CrearProbe();
            var anonimo = CrearProbe(autenticado: false);

            // Assert
            Assert.Equal("tester", autenticado.ExponerCurrentUser());
            Assert.Equal("Anonimo", anonimo.ExponerCurrentUser());
        }
    }
}
