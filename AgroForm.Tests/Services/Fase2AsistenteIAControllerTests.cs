using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2AsistenteIAControllerTests
    {
        private readonly Mock<IAsistenteIAService> _service = new();

        public Fase2AsistenteIAControllerTests()
        {
            _service.SetupGet(s => s.Habilitado).Returns(true);
            _service.SetupGet(s => s.TimeoutSeconds).Returns(10);
        }

        private AsistenteIAController CrearControlador(Roles? rol = Roles.Administrador, bool autenticado = true, string? rolClaim = null)
        {
            var controller = new AsistenteIAController(
                Mock.Of<ILogger<AsistenteIAController>>(),
                _service.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", "1"));
                var claimRol = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (claimRol != null) claims.Add(new Claim(ClaimTypes.Role, claimRol));
            }

            var identity = autenticado ? new ClaimsIdentity(claims, "AgroFormAuth") : new ClaimsIdentity(claims);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(AsistenteIAController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static GenericResponse<T> LeerRespuesta<T>(IActionResult result, int status)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_RolesPermitidos_DevuelveConfiguracion(Roles rol)
        {
            var controller = CrearControlador(rol);

            var result = controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<AsistenteIAIndexDto>(view.Model);
            Assert.True(vm.Habilitado);
            Assert.Equal(10, vm.TimeoutSeconds);
            Assert.Equal(5, vm.PreguntasEjemplo.Count);
        }

        [Fact]
        public void Index_SinAutenticacionOConRolInsuficiente_EsRechazado()
        {
            Assert.Throws<UnauthorizedAccessException>(() => CrearControlador(autenticado: false).Index());
            Assert.Throws<AccessViolationException>(() => CrearControlador(Roles.Operador, rolClaim: "NoExiste").Index());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        public async Task Consultar_RolesPermitidos_DevuelveOk(Roles rol)
        {
            var respuesta = new RespuestaAsistenteDto
            {
                Intencion = "StockBajo",
                Respuesta = "Hay stock bajo"
            };
            _service.Setup(s => s.ConsultarAsync(It.IsAny<ConsultaAsistenteRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<RespuestaAsistenteDto>.SuccessResult(respuesta));
            var controller = CrearControlador(rol);

            var result = await controller.Consultar(new ConsultaAsistenteRequest { Pregunta = "stock bajo" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RespuestaAsistenteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Same(respuesta, response.Object);
            Assert.Equal("Consulta respondida.", response.Message);
        }

        [Fact]
        public async Task Consultar_RequestNulo_UsaRequestVacio()
        {
            var respuesta = new RespuestaAsistenteDto();
            _service.Setup(s => s.ConsultarAsync(It.Is<ConsultaAsistenteRequest>(r => r != null && r.Pregunta == null), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<RespuestaAsistenteDto>.SuccessResult(respuesta));
            var controller = CrearControlador();

            var result = await controller.Consultar(null);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RespuestaAsistenteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Same(respuesta, response.Object);
            Assert.Equal("Consulta respondida.", response.Message);
            _service.Verify(
                s => s.ConsultarAsync(It.Is<ConsultaAsistenteRequest>(r => r != null && r.Pregunta == null), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Theory]
        [InlineData("PLAN_LIMIT", StatusCodes.Status400BadRequest)]
        [InlineData("ASISTENTE_DESHABILITADO", StatusCodes.Status400BadRequest)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("NO_LICENSE", StatusCodes.Status400BadRequest)]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status500InternalServerError)]
        public async Task Consultar_FallosDeServicio_MapeaCodigoHttp(string errorCode, int status)
        {
            _service.Setup(s => s.ConsultarAsync(It.IsAny<ConsultaAsistenteRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<RespuestaAsistenteDto>.Failure("Error controlado", errorCode));
            var controller = CrearControlador();

            var result = await controller.Consultar(new ConsultaAsistenteRequest { Pregunta = "x" });

            var response = LeerRespuesta<RespuestaAsistenteDto>(result, status);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
        }

        [Fact]
        public async Task Consultar_Excepciones_Maneja500RedirectYPropagaAccessViolation()
        {
            _service.Setup(s => s.ConsultarAsync(It.IsAny<ConsultaAsistenteRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var r500 = await CrearControlador().Consultar(new ConsultaAsistenteRequest { Pregunta = "x" });
            var response = LeerRespuesta<object>(r500, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo procesar la consulta.", response.Message);
            Assert.DoesNotContain("detalle", response.Message);

            _service.Setup(s => s.ConsultarAsync(It.IsAny<ConsultaAsistenteRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var redirect = await CrearControlador().Consultar(new ConsultaAsistenteRequest { Pregunta = "x" });
            Assert.IsType<RedirectToActionResult>(redirect);

            _service.Setup(s => s.ConsultarAsync(It.IsAny<ConsultaAsistenteRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador().Consultar(new ConsultaAsistenteRequest { Pregunta = "x" }));
        }

        [Fact]
        public async Task Consultar_SinAutenticacionOOperadorConRolInvalido_EsRechazado()
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => CrearControlador(autenticado: false).Consultar(new ConsultaAsistenteRequest { Pregunta = "x" }));
            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador(Roles.Administrador, rolClaim: "NoExiste").Consultar(new ConsultaAsistenteRequest { Pregunta = "x" }));
        }

        [Fact]
        public void Consultar_DeclaraPostAntiforgeryYAuthorize()
        {
            var tipo = typeof(AsistenteIAController);
            Assert.NotNull(tipo.GetCustomAttribute<AuthorizeAttribute>());
            var metodo = tipo.GetMethod(nameof(AsistenteIAController.Consultar));
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
    }
}
