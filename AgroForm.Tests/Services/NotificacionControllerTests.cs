using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class NotificacionControllerTests
    {
        private const string MensajeSinPermisos = "No tiene permisos para acceder a las notificaciones.";

        private readonly Mock<INotificacionService> _service = new();
        private readonly NotificacionController _controller;
        private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

        public NotificacionControllerTests()
        {
            _controller = CrearControllerConPrincipal(
                _service.Object,
                new ClaimsPrincipal(new ClaimsIdentity(
                    CrearClaims(((int)Roles.Administrador).ToString()),
                    "AgroFormAuth")));
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static List<Claim> CrearClaims(string? rolClaim)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new("Licencia", "1"),
                new("Campania", "1")
            };

            if (rolClaim != null)
                claims.Add(new Claim(ClaimTypes.Role, rolClaim));

            return claims;
        }

        private static NotificacionController CrearControllerConPrincipal(
            INotificacionService service,
            ClaimsPrincipal? principal)
        {
            var controller = new NotificacionController(
                Mock.Of<ILogger<NotificacionController>>(),
                service);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = principal == null ? null! : new DefaultHttpContext { User = principal },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(NotificacionController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static void AssertForbidden<T>(IActionResult result)
        {
            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(403, status.StatusCode);
            var response = Assert.IsType<GenericResponse<T>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal(MensajeSinPermisos, response.Message);
        }

        // ============================================================
        // GetPendientes
        // ============================================================

        [Fact]
        public async Task GetPendientes_Success_RetornaOkConListObjectYJsonCamelCase()
        {
            var fecha = new DateTime(2026, 12, 20);
            _service.Setup(s => s.GetPendientesAsync(default))
                .ReturnsAsync(OperationResult<List<NotificacionPendienteDto>>.SuccessResult(
                    new List<NotificacionPendienteDto>
                    {
                        new()
                        {
                            Id = 5,
                            FechaReferencia = fecha,
                            Mensaje = "Aviso",
                            CantidadCampos = 3
                        }
                    }));

            var result = await _controller.GetPendientes();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Avisos pendientes obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            var item = Assert.Single(response.ListObject!);
            Assert.Equal(5, item.Id);
            Assert.Equal(fecha, item.FechaReferencia);
            Assert.Equal("Aviso", item.Mensaje);
            Assert.Equal(3, item.CantidadCampos);

            var json = JsonSerializer.Serialize(ok.Value, JsonWeb);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"listObject\":[", json);
            Assert.Contains("\"fechaReferencia\":", json);
            Assert.Contains("\"cantidadCampos\":3", json);
            Assert.DoesNotContain("\"ListObject\"", json);
        }

        [Fact]
        public async Task GetPendientes_ListaVacia_RetornaOkConListObjectVacia()
        {
            _service.Setup(s => s.GetPendientesAsync(default))
                .ReturnsAsync(OperationResult<List<NotificacionPendienteDto>>.SuccessResult(
                    new List<NotificacionPendienteDto>()));

            var result = await _controller.GetPendientes();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
        }

        [Fact]
        public async Task GetPendientes_Validacion_RetornaBadRequest()
        {
            _service.Setup(s => s.GetPendientesAsync(default))
                .ReturnsAsync(OperationResult<List<NotificacionPendienteDto>>.Failure(
                    "Error de validación", "VALIDATION_ERROR"));

            var result = await _controller.GetPendientes();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, bad.StatusCode);
            var response = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de validación", response.Message);
        }

        [Fact]
        public async Task GetPendientes_DatabaseError_Retorna500()
        {
            _service.Setup(s => s.GetPendientesAsync(default))
                .ReturnsAsync(OperationResult<List<NotificacionPendienteDto>>.Failure(
                    "Error de base", "DATABASE_ERROR"));

            var result = await _controller.GetPendientes();

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de base", response.Message);
        }

        [Fact]
        public async Task GetPendientes_Exception_Retorna500()
        {
            _service.Setup(s => s.GetPendientesAsync(default))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetPendientes();

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Ocurrió un problema al obtener los avisos pendientes.", response.Message);
        }

        // ============================================================
        // GetAvisoLluvia
        // ============================================================

        [Fact]
        public async Task GetAvisoLluvia_Success_RetornaOkConObjectYJsonCamelCase()
        {
            var fecha = new DateTime(2026, 12, 20);
            _service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ReturnsAsync(OperationResult<AvisoLluviaDto>.SuccessResult(new AvisoLluviaDto
                {
                    Id = 7,
                    IdNotificacion = 7,
                    FechaReferencia = fecha,
                    Mensaje = "Aviso",
                    Items = new List<AvisoLluviaItemDto>
                    {
                        new()
                        {
                            IdRegistroClima = 20,
                            IdCampo = 3,
                            CampoNombre = "Campo Norte",
                            Fecha = fecha,
                            Milimetros = 12.5m,
                            Confirmado = true,
                            HuboGranizo = true
                        }
                    }
                }));

            var result = await _controller.GetAvisoLluvia(7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AvisoLluviaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Aviso de lluvia obtenido correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(7, response.Object!.Id);
            Assert.Equal(7, response.Object.IdNotificacion);
            Assert.Equal(fecha, response.Object.FechaReferencia);
            Assert.Equal("Aviso", response.Object.Mensaje);
            var item = Assert.Single(response.Object.Items);
            Assert.Equal(20, item.IdRegistroClima);
            Assert.Equal(3, item.IdCampo);
            Assert.Equal("Campo Norte", item.CampoNombre);
            Assert.Equal(fecha, item.Fecha);
            Assert.Equal(12.5m, item.Milimetros);
            Assert.True(item.Confirmado);
            Assert.True(item.HuboGranizo);

            var json = JsonSerializer.Serialize(ok.Value, JsonWeb);
            Assert.Contains("\"idNotificacion\":7", json);
            Assert.Contains("\"items\":[", json);
            Assert.Contains("\"idRegistroClima\":20", json);
            Assert.Contains("\"campoNombre\":\"Campo Norte\"", json);
            Assert.Contains("\"huboGranizo\":true", json);
        }

        [Fact]
        public async Task GetAvisoLluvia_NotFound_RetornaNotFound()
        {
            _service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ReturnsAsync(OperationResult<AvisoLluviaDto>.Failure("No se encontró el aviso.", "NOT_FOUND"));

            var result = await _controller.GetAvisoLluvia(7);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(404, notFound.StatusCode);
            var response = Assert.IsType<GenericResponse<AvisoLluviaVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el aviso.", response.Message);
        }

        [Fact]
        public async Task GetAvisoLluvia_Validacion_RetornaBadRequest()
        {
            _service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ReturnsAsync(OperationResult<AvisoLluviaDto>.Failure("Aviso inválido", "VALIDATION_ERROR"));

            var result = await _controller.GetAvisoLluvia(7);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, bad.StatusCode);
            var response = Assert.IsType<GenericResponse<AvisoLluviaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Aviso inválido", response.Message);
        }

        [Fact]
        public async Task GetAvisoLluvia_DatabaseError_Retorna500()
        {
            _service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ReturnsAsync(OperationResult<AvisoLluviaDto>.Failure("Error de base", "DATABASE_ERROR"));

            var result = await _controller.GetAvisoLluvia(7);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<AvisoLluviaVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de base", response.Message);
        }

        [Fact]
        public async Task GetAvisoLluvia_Exception_Retorna500()
        {
            _service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetAvisoLluvia(7);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<AvisoLluviaVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Ocurrió un problema al obtener el aviso de lluvia.", response.Message);
        }

        // ============================================================
        // ConfirmarLluvia
        // ============================================================

        [Fact]
        public async Task ConfirmarLluvia_Success_RetornaOkMensajeYJsonCamelCase()
        {
            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 9,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 12.5m, HuboGranizo = true }
                }
            };
            _service.Setup(s => s.ConfirmarLluviaAsync(request, default))
                .ReturnsAsync(OperationResult<ConfirmarLluviaResultadoDto>.SuccessResult(
                    new ConfirmarLluviaResultadoDto
                    {
                        RegistrosConfirmados = 2,
                        RegistrosModificados = 1,
                        GranizoCreado = 1,
                        GranizoEliminado = 2
                    }));

            var result = await _controller.ConfirmarLluvia(request);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos de lluvia confirmados correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.RegistrosConfirmados);
            Assert.Equal(1, response.Object.RegistrosModificados);
            Assert.Equal(1, response.Object.GranizoCreado);
            Assert.Equal(2, response.Object.GranizoEliminado);
            _service.Verify(s => s.ConfirmarLluviaAsync(request, default), Times.Once);

            var json = JsonSerializer.Serialize(ok.Value, JsonWeb);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"registrosConfirmados\":2", json);
            Assert.Contains("\"registrosModificados\":1", json);
            Assert.Contains("\"granizoCreado\":1", json);
            Assert.Contains("\"granizoEliminado\":2", json);
        }

        [Fact]
        public async Task ConfirmarLluvia_NotFound_RetornaNotFound()
        {
            var request = new ConfirmarLluviaRequestDto { IdNotificacion = 9 };
            _service.Setup(s => s.ConfirmarLluviaAsync(request, default))
                .ReturnsAsync(OperationResult<ConfirmarLluviaResultadoDto>.Failure("No se encontró el aviso.", "NOT_FOUND"));

            var result = await _controller.ConfirmarLluvia(request);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(404, notFound.StatusCode);
            var response = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el aviso.", response.Message);
        }

        [Fact]
        public async Task ConfirmarLluvia_Validacion_RetornaBadRequest()
        {
            var request = new ConfirmarLluviaRequestDto { IdNotificacion = 9 };
            _service.Setup(s => s.ConfirmarLluviaAsync(request, default))
                .ReturnsAsync(OperationResult<ConfirmarLluviaResultadoDto>.Failure("Debe indicar al menos un registro de lluvia.", "VALIDATION_ERROR"));

            var result = await _controller.ConfirmarLluvia(request);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, bad.StatusCode);
            var response = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Debe indicar al menos un registro de lluvia.", response.Message);
        }

        [Fact]
        public async Task ConfirmarLluvia_DatabaseError_Retorna500()
        {
            var request = new ConfirmarLluviaRequestDto { IdNotificacion = 9 };
            _service.Setup(s => s.ConfirmarLluviaAsync(request, default))
                .ReturnsAsync(OperationResult<ConfirmarLluviaResultadoDto>.Failure("Error de base", "DATABASE_ERROR"));

            var result = await _controller.ConfirmarLluvia(request);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de base", response.Message);
        }

        [Fact]
        public async Task ConfirmarLluvia_Exception_Retorna500()
        {
            var request = new ConfirmarLluviaRequestDto { IdNotificacion = 9 };
            _service.Setup(s => s.ConfirmarLluviaAsync(request, default))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.ConfirmarLluvia(request);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Ocurrió un problema al confirmar los datos de lluvia.", response.Message);
        }

        // ============================================================
        // MarcarLeida
        // ============================================================

        [Fact]
        public async Task MarcarLeida_Success_RetornaOk()
        {
            _service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.MarcarLeida(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<bool>>(ok.Value);
            Assert.True(response.Success);
            Assert.True(response.Object);
            Assert.Equal("Aviso marcado como leído correctamente", response.Message);

            var json = JsonSerializer.Serialize(ok.Value, JsonWeb);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"object\":true", json);
        }

        [Fact]
        public async Task MarcarLeida_NotFound_RetornaNotFound()
        {
            _service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ReturnsAsync(OperationResult.Failure("No se encontró el aviso.", "NOT_FOUND"));

            var result = await _controller.MarcarLeida(5);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(404, notFound.StatusCode);
            var response = Assert.IsType<GenericResponse<bool>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el aviso.", response.Message);
        }

        [Fact]
        public async Task MarcarLeida_DatabaseError_Retorna500()
        {
            _service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ReturnsAsync(OperationResult.Failure("Error de base", "DATABASE_ERROR"));

            var result = await _controller.MarcarLeida(5);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<bool>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de base", response.Message);
        }

        [Fact]
        public async Task MarcarLeida_Validacion_RetornaBadRequest()
        {
            _service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ReturnsAsync(OperationResult.Failure("Aviso inválido", "VALIDATION_ERROR"));

            var result = await _controller.MarcarLeida(5);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, bad.StatusCode);
            var response = Assert.IsType<GenericResponse<bool>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Aviso inválido", response.Message);
        }

        [Fact]
        public async Task MarcarLeida_Exception_Retorna500()
        {
            _service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.MarcarLeida(5);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, status.StatusCode);
            var response = Assert.IsType<GenericResponse<bool>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("Ocurrió un problema al marcar el aviso como leído.", response.Message);
        }

        // ============================================================
        // Autorización por rol
        // ============================================================

        [Theory]
        [InlineData("1")] // Operador
        [InlineData(null)] // rol ausente
        [InlineData("")] // rol vacío
        [InlineData("Invalido")] // rol no parseable
        [InlineData("99")] // rol fuera del enum
        public async Task Acciones_ConRolNoAutorizado_Retornan403SinLlamarAlServicio(string? rolClaim)
        {
            var service = new Mock<INotificacionService>(MockBehavior.Strict);
            var controller = CrearControllerConPrincipal(
                service.Object,
                new ClaimsPrincipal(new ClaimsIdentity(CrearClaims(rolClaim), "AgroFormAuth")));

            AssertForbidden<NotificacionPendienteVM>(await controller.GetPendientes());
            AssertForbidden<AvisoLluviaVM>(await controller.GetAvisoLluvia(7));
            AssertForbidden<ConfirmarLluviaResultadoVM>(
                await controller.ConfirmarLluvia(new ConfirmarLluviaRequestDto { IdNotificacion = 9 }));
            AssertForbidden<bool>(await controller.MarcarLeida(5));

            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Acciones_SinUsuarioAutenticado_Retornan403SinLlamarAlServicio()
        {
            var service = new Mock<INotificacionService>(MockBehavior.Strict);

            var sinContexto = CrearControllerConPrincipal(service.Object, principal: null);
            AssertForbidden<NotificacionPendienteVM>(await sinContexto.GetPendientes());

            var sinIdentidad = CrearControllerConPrincipal(service.Object, new ClaimsPrincipal());
            AssertForbidden<NotificacionPendienteVM>(await sinIdentidad.GetPendientes());

            var noAutenticado = CrearControllerConPrincipal(
                service.Object,
                new ClaimsPrincipal(new ClaimsIdentity()));
            AssertForbidden<NotificacionPendienteVM>(await noAutenticado.GetPendientes());

            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Acciones_ConSuperAdmin_LleganAlServicioYRetornanOk()
        {
            var service = new Mock<INotificacionService>();
            service.Setup(s => s.GetPendientesAsync(default))
                .ReturnsAsync(OperationResult<List<NotificacionPendienteDto>>.SuccessResult(
                    new List<NotificacionPendienteDto>()));
            service.Setup(s => s.GetAvisoLluviaAsync(7, default))
                .ReturnsAsync(OperationResult<AvisoLluviaDto>.SuccessResult(new AvisoLluviaDto
                {
                    Id = 7,
                    IdNotificacion = 7,
                    FechaReferencia = new DateTime(2026, 12, 20)
                }));
            service.Setup(s => s.ConfirmarLluviaAsync(It.IsAny<ConfirmarLluviaRequestDto>(), default))
                .ReturnsAsync(OperationResult<ConfirmarLluviaResultadoDto>.SuccessResult(
                    new ConfirmarLluviaResultadoDto { RegistrosConfirmados = 1 }));
            service.Setup(s => s.MarcarLeidaAsync(5, default))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = CrearControllerConPrincipal(
                service.Object,
                new ClaimsPrincipal(new ClaimsIdentity(
                    CrearClaims(((int)Roles.SuperAdmin).ToString()),
                    "AgroFormAuth")));

            var okPendientes = Assert.IsType<OkObjectResult>(await controller.GetPendientes());
            var responsePendientes = Assert.IsType<GenericResponse<NotificacionPendienteVM>>(okPendientes.Value);
            Assert.True(responsePendientes.Success);
            Assert.Equal("Avisos pendientes obtenidos correctamente", responsePendientes.Message);
            Assert.NotNull(responsePendientes.ListObject);
            Assert.Empty(responsePendientes.ListObject!);

            var okAviso = Assert.IsType<OkObjectResult>(await controller.GetAvisoLluvia(7));
            var responseAviso = Assert.IsType<GenericResponse<AvisoLluviaVM>>(okAviso.Value);
            Assert.True(responseAviso.Success);
            Assert.Equal("Aviso de lluvia obtenido correctamente", responseAviso.Message);
            Assert.Equal(7, responseAviso.Object!.Id);
            Assert.Equal(7, responseAviso.Object.IdNotificacion);

            var okConfirmar = Assert.IsType<OkObjectResult>(
                await controller.ConfirmarLluvia(new ConfirmarLluviaRequestDto { IdNotificacion = 9 }));
            var responseConfirmar = Assert.IsType<GenericResponse<ConfirmarLluviaResultadoVM>>(okConfirmar.Value);
            Assert.True(responseConfirmar.Success);
            Assert.Equal("Datos de lluvia confirmados correctamente", responseConfirmar.Message);
            Assert.Equal(1, responseConfirmar.Object!.RegistrosConfirmados);

            var okMarcar = Assert.IsType<OkObjectResult>(await controller.MarcarLeida(5));
            var responseMarcar = Assert.IsType<GenericResponse<bool>>(okMarcar.Value);
            Assert.True(responseMarcar.Success);
            Assert.Equal("Aviso marcado como leído correctamente", responseMarcar.Message);
            Assert.True(responseMarcar.Object);

            service.Verify(s => s.GetPendientesAsync(default), Times.Once);
            service.Verify(s => s.GetAvisoLluviaAsync(7, default), Times.Once);
            service.Verify(s => s.ConfirmarLluviaAsync(It.IsAny<ConfirmarLluviaRequestDto>(), default), Times.Once);
            service.Verify(s => s.MarcarLeidaAsync(5, default), Times.Once);
        }

        // ============================================================
        // Seguridad / atributos
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeRouteYAntiforgeryEnEscrituras()
        {
            var tipo = typeof(NotificacionController);

            var authorize = tipo.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(authorize);
            Assert.Equal("AgroFormAuth", authorize!.AuthenticationSchemes);

            var route = tipo.GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("[controller]/[action]", route!.Template);

            var getPendientes = tipo.GetMethod(nameof(NotificacionController.GetPendientes))!;
            Assert.NotNull(getPendientes.GetCustomAttribute<HttpGetAttribute>());
            var getAviso = tipo.GetMethod(nameof(NotificacionController.GetAvisoLluvia))!;
            Assert.NotNull(getAviso.GetCustomAttribute<HttpGetAttribute>());

            foreach (var nombre in new[]
            {
                nameof(NotificacionController.ConfirmarLluvia),
                nameof(NotificacionController.MarcarLeida)
            })
            {
                var metodo = tipo.GetMethod(nombre)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
                Assert.Null(metodo.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>());
            }
        }
    }
}
