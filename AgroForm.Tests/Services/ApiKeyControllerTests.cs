using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ApiKeyControllerTests
    {
        private readonly Mock<IApiKeyService> _service = new();

        private ApiKeyController CrearController(Roles? rol = Roles.SuperAdmin, bool autenticado = true)
        {
            var controller = new ApiKeyController(
                Mock.Of<ILogger<ApiKeyController>>(),
                _service.Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };

            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(Array.Empty<Claim>());
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            };

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ApiKeyController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static ApiKeyLicenciaDto Dto(int id = 1, int idLicencia = 1) => new()
        {
            Id = id,
            IdLicencia = idLicencia,
            Nombre = "Scheduler",
            Prefijo = "0123456789ABCDEF",
            Activo = true,
            FechaCreacion = TimeHelper.GetArgentinaTime(),
            CantidadUsos = 2
        };

        // ============================================================
        // Autorización y CSRF
        // ============================================================

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        public async Task AccionesAdmin_ConRolNoSuperAdmin_SonRechazadasAntesDelServicio(Roles rol)
        {
            var controller = CrearController(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Listar(1));
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Crear(new CrearApiKeyLicenciaRequest { IdLicencia = 1, Nombre = "x" }));
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Revocar(new RevocarApiKeyLicenciaRequest { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Rotar(new RotarApiKeyLicenciaRequest { Id = 1 }));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Listar_SinRol_EsRechazado()
        {
            var controller = CrearController(rol: null);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Listar(1));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Acciones_SinAutenticacion_LanzanUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.Listar(1));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Crear(new CrearApiKeyLicenciaRequest { IdLicencia = 1, Nombre = "x" }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Revocar(new RevocarApiKeyLicenciaRequest { Id = 1 }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Rotar(new RotarApiKeyLicenciaRequest { Id = 1 }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public void Controlador_YAccionesSensibles_TienenProteccionesDeclarativas()
        {
            Assert.NotNull(typeof(ApiKeyController).GetCustomAttribute<AuthorizeAttribute>());

            foreach (var accion in new[] { nameof(ApiKeyController.Crear), nameof(ApiKeyController.Revocar), nameof(ApiKeyController.Rotar) })
            {
                var metodo = typeof(ApiKeyController).GetMethod(accion);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }

        // ============================================================
        // Listar
        // ============================================================

        [Fact]
        public async Task Listar_SuperAdmin_DevuelveListaSinCache()
        {
            _service.Setup(s => s.ListarAsync(2)).ReturnsAsync(
                OperationResult<List<ApiKeyLicenciaDto>>.SuccessResult(new List<ApiKeyLicenciaDto> { Dto(1, 2) }));
            var controller = CrearController();

            var result = await controller.Listar(2);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ApiKeyLicenciaDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Single(body.ListObject!);
            Assert.Equal(2, body.ListObject![0].IdLicencia);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Listar_ErrorDelServicio_MapeaCodigoHttp()
        {
            _service.Setup(s => s.ListarAsync(999)).ReturnsAsync(
                OperationResult<List<ApiKeyLicenciaDto>>.Failure("La licencia indicada no existe.", "NOT_FOUND"));
            _service.Setup(s => s.ListarAsync(0)).ReturnsAsync(
                OperationResult<List<ApiKeyLicenciaDto>>.Failure("La licencia indicada no es válida.", "VALIDATION_ERROR"));

            var notFound = await CrearController().Listar(999);
            var badRequest = await CrearController().Listar(0);

            Assert.IsType<NotFoundObjectResult>(notFound);
            Assert.IsType<BadRequestObjectResult>(badRequest);
        }

        // ============================================================
        // Crear
        // ============================================================

        [Fact]
        public async Task Crear_RequestNulo_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await CrearController().Crear(null);

            Assert.IsType<BadRequestObjectResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_SuperAdmin_DevuelveClaveUnaVezYSinCache()
        {
            var fecha = new DateTime(2027, 1, 1);
            _service
                .Setup(s => s.CrearAsync(1, "Scheduler", fecha))
                .ReturnsAsync(OperationResult<ApiKeyLicenciaCreadaDto>.SuccessResult(new ApiKeyLicenciaCreadaDto
                {
                    Id = 5,
                    IdLicencia = 1,
                    Nombre = "Scheduler",
                    Prefijo = "0123456789ABCDEF",
                    FechaExpiracion = fecha,
                    ApiKey = "agf_0123456789ABCDEF_" + new string('a', 43)
                }));
            var controller = CrearController();

            var result = await controller.Crear(new CrearApiKeyLicenciaRequest
            {
                IdLicencia = 1,
                Nombre = "Scheduler",
                FechaExpiracion = fecha
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ApiKeyLicenciaCreadaDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.StartsWith("agf_", body.Object!.ApiKey);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Contains("no se volverá a mostrar", body.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("VALIDATION_ERROR", typeof(BadRequestObjectResult))]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("FORBIDDEN", typeof(ObjectResult))]
        [InlineData("DATABASE_ERROR", typeof(ObjectResult))]
        public async Task Crear_ErrorDelServicio_MapeaCodigoHttp(string errorCode, Type expectedType)
        {
            _service
                .Setup(s => s.CrearAsync(1, "Scheduler", null))
                .ReturnsAsync(OperationResult<ApiKeyLicenciaCreadaDto>.Failure("error", errorCode));
            var result = await CrearController().Crear(new CrearApiKeyLicenciaRequest
            {
                IdLicencia = 1,
                Nombre = "Scheduler"
            });

            Assert.IsType(expectedType, result);
            if (expectedType == typeof(ObjectResult) && errorCode == "FORBIDDEN")
                Assert.Equal(StatusCodes.Status403Forbidden, ((ObjectResult)result).StatusCode);
            if (expectedType == typeof(ObjectResult) && errorCode == "DATABASE_ERROR")
                Assert.Equal(StatusCodes.Status500InternalServerError, ((ObjectResult)result).StatusCode);
        }

        // ============================================================
        // Revocar
        // ============================================================

        [Fact]
        public async Task Revocar_RequestInvalido_DevuelveBadRequestSinLlamarServicio()
        {
            Assert.IsType<BadRequestObjectResult>(await CrearController().Revocar(null));
            Assert.IsType<BadRequestObjectResult>(await CrearController().Revocar(new RevocarApiKeyLicenciaRequest { Id = 0 }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Revocar_SuperAdmin_DevuelveOk()
        {
            _service.Setup(s => s.RevocarAsync(5, "Filtrada")).ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController().Revocar(new RevocarApiKeyLicenciaRequest { Id = 5, Motivo = "Filtrada" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(body.Success);
        }

        [Fact]
        public async Task Revocar_NotFound_DevuelveNotFound()
        {
            _service.Setup(s => s.RevocarAsync(999, null))
                .ReturnsAsync(OperationResult.Failure("La API key no existe.", "NOT_FOUND"));

            var result = await CrearController().Revocar(new RevocarApiKeyLicenciaRequest { Id = 999 });

            Assert.IsType<NotFoundObjectResult>(result);
        }

        // ============================================================
        // Rotar
        // ============================================================

        [Fact]
        public async Task Rotar_RequestInvalido_DevuelveBadRequestSinLlamarServicio()
        {
            Assert.IsType<BadRequestObjectResult>(await CrearController().Rotar(null));
            Assert.IsType<BadRequestObjectResult>(await CrearController().Rotar(new RotarApiKeyLicenciaRequest { Id = 0 }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Rotar_SuperAdmin_DevuelveNuevaClaveSinCache()
        {
            _service.Setup(s => s.RotarAsync(5)).ReturnsAsync(
                OperationResult<ApiKeyLicenciaCreadaDto>.SuccessResult(new ApiKeyLicenciaCreadaDto
                {
                    Id = 6,
                    IdLicencia = 1,
                    Nombre = "Scheduler",
                    Prefijo = "FEDCBA9876543210",
                    ApiKey = "agf_FEDCBA9876543210_" + new string('b', 43)
                }));
            var controller = CrearController();

            var result = await controller.Rotar(new RotarApiKeyLicenciaRequest { Id = 5 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ApiKeyLicenciaCreadaDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.StartsWith("agf_", body.Object!.ApiKey);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Rotar_ClaveRevocada_DevuelveConflict()
        {
            _service.Setup(s => s.RotarAsync(5)).ReturnsAsync(
                OperationResult<ApiKeyLicenciaCreadaDto>.Failure("La API key ya está revocada.", "API_KEY_REVOKED"));

            var result = await CrearController().Rotar(new RotarApiKeyLicenciaRequest { Id = 5 });

            var conflict = Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(StatusCodes.Status409Conflict, conflict.StatusCode);
        }

        [Theory]
        [InlineData("API_KEY_EXPIRED")]
        [InlineData("LICENCIA_INACTIVA")]
        public async Task Rotar_ErroresDeEstado_DevuelvenConflict(string errorCode)
        {
            _service.Setup(s => s.RotarAsync(5)).ReturnsAsync(
                OperationResult<ApiKeyLicenciaCreadaDto>.Failure("error", errorCode));

            var result = await CrearController().Rotar(new RotarApiKeyLicenciaRequest { Id = 5 });

            var conflict = Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(StatusCodes.Status409Conflict, conflict.StatusCode);
        }

        [Fact]
        public async Task Acciones_SiElServicioLanzaExcepcion_Devuelven500SinExponerDetalle()
        {
            var error = new InvalidOperationException("detalle interno SQL");
            _service.Setup(s => s.ListarAsync(1)).ThrowsAsync(error);
            _service.Setup(s => s.CrearAsync(1, "x", null)).ThrowsAsync(error);
            _service.Setup(s => s.RevocarAsync(1, null)).ThrowsAsync(error);
            _service.Setup(s => s.RotarAsync(1)).ThrowsAsync(error);

            var resultados = new IActionResult[]
            {
                await CrearController().Listar(1),
                await CrearController().Crear(new CrearApiKeyLicenciaRequest { IdLicencia = 1, Nombre = "x" }),
                await CrearController().Revocar(new RevocarApiKeyLicenciaRequest { Id = 1 }),
                await CrearController().Rotar(new RotarApiKeyLicenciaRequest { Id = 1 })
            };

            foreach (var resultado in resultados)
            {
                var objectResult = Assert.IsType<ObjectResult>(resultado);
                Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
                var body = Assert.IsType<GenericResponse<object>>(objectResult.Value);
                Assert.False(body.Success);
                var json = System.Text.Json.JsonSerializer.Serialize(body);
                Assert.DoesNotContain("detalle interno SQL", json, StringComparison.Ordinal);
            }
        }
    }
}
