using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Matriz de autorización de lecturas sensibles de licencia: Operador no
    /// accede a Index ni GetMyLicencia; Administrador y SuperAdmin sí.
    /// </summary>
    public class ReadAuthorizationMatrixTests
    {
        private static LicenciaController Crear(ILicenciaService? service = null) =>
            new(
                Mock.Of<ILogger<LicenciaController>>(),
                service ?? new Mock<ILicenciaService>(MockBehavior.Strict).Object);

        private static void Configurar(Controller controller, Roles rol, string? licenciaClaim = "1")
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new(ClaimTypes.Role, ((int)rol).ToString())
            };
            if (licenciaClaim != null)
                claims.Add(new Claim("Licencia", licenciaClaim));

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        private static GenericResponse<LicenciaVM> LeerRespuesta(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
        }

        [Fact]
        public void Licencia_Index_ConOperador_EsRechazado()
        {
            var controller = Crear();
            Configurar(controller, Roles.Operador);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task Licencia_GetMyLicencia_ConOperador_EsRechazado()
        {
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = Crear(service.Object);
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetMyLicencia());
            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public void Licencia_Index_ConRolAutorizado_DevuelveVista(Roles rol)
        {
            var controller = Crear();
            Configurar(controller, rol);

            var result = controller.Index();

            Assert.IsType<ViewResult>(result);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Licencia_GetMyLicencia_ConRolAutorizado_DevuelveLicenciaPropia(Roles rol)
        {
            var service = new Mock<ILicenciaService>();
            service
                .Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 1,
                    RazonSocial = "Licencia Test",
                    Activo = true
                }));
            var controller = Crear(service.Object);
            Configurar(controller, rol);

            var response = LeerRespuesta(await controller.GetMyLicencia());

            Assert.True(response.Success);
            Assert.NotNull(response.Object);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Licencia Test", response.Object.RazonSocial);
            service.Verify(s => s.GetByIdAsync(1), Times.Once);
        }

        [Fact]
        public async Task Licencia_GetMyLicencia_SinClaimDeLicencia_DevuelveErrorDeNegocio()
        {
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = Crear(service.Object);
            Configurar(controller, Roles.Administrador, licenciaClaim: null);

            var response = LeerRespuesta(await controller.GetMyLicencia());

            Assert.False(response.Success);
            Assert.Contains("No se encontró una licencia", response.Message);
            Assert.Null(response.Object);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Licencia_GetMyLicencia_ConErrorDeServicio_PropagaMensaje()
        {
            var service = new Mock<ILicenciaService>();
            service
                .Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.Failure("Licencia inexistente", "NOT_FOUND"));
            var controller = Crear(service.Object);
            Configurar(controller, Roles.Administrador);

            var response = LeerRespuesta(await controller.GetMyLicencia());

            Assert.False(response.Success);
            Assert.Equal("Licencia inexistente", response.Message);
            Assert.Null(response.Object);
            service.Verify(s => s.GetByIdAsync(1), Times.Once);
        }

        [Fact]
        public async Task Licencia_GetMyLicencia_ConExcepcionInesperada_DevuelveError500()
        {
            var service = new Mock<ILicenciaService>();
            service
                .Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = Crear(service.Object);
            Configurar(controller, Roles.Administrador);

            var result = await controller.GetMyLicencia();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("detalle interno", response.Message);
            service.Verify(s => s.GetByIdAsync(1), Times.Once);
        }
    }
}
