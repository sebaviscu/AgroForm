using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CoberturaSeguridadLecturaTests
    {
        private static ClaimsPrincipal CrearPrincipal(bool autenticado, Roles? rol, string? rolClaim = null)
        {
            if (!autenticado)
                return new ClaimsPrincipal(new ClaimsIdentity());

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Usuario"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rolClaim != null)
                claims.Add(new Claim(ClaimTypes.Role, rolClaim));
            else if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));
        }

        private static ControllerContext Contexto(string controllerName, bool autenticado, Roles? rol, string? rolClaim = null)
            => new()
            {
                HttpContext = new DefaultHttpContext { User = CrearPrincipal(autenticado, rol, rolClaim) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controllerName,
                    ActionName = "Test"
                }
            };

        [Theory]
        [InlineData("byTipo")]
        [InlineData("active")]
        [InlineData("visible")]
        public async Task Catalogo_Lecturas_SinRolValido_LanzanAccessViolation(string accion)
        {
            var service = new Mock<ICatalogoService>(MockBehavior.Strict);
            var controller = new CatalogoController(Mock.Of<ILogger<CatalogoController>>(), service.Object)
            {
                ControllerContext = Contexto(nameof(CatalogoController), true, null, "99")
            };

            await Assert.ThrowsAsync<AccessViolationException>(async () =>
            {
                _ = accion switch
                {
                    "byTipo" => await controller.GetByTipo(TipoCatalogoEnum.Plaga),
                    "active" => await controller.GetAllActive(),
                    _ => await controller.GetVisible()
                };
            });
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Catalogo_Lecturas_ConRolValido_PermitenLectura()
        {
            var service = new Mock<ICatalogoService>();
            service.Setup(s => s.GetByType(TipoCatalogoEnum.Plaga))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));
            service.Setup(s => s.GetAllActive())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));
            service.Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));
            var controller = new CatalogoController(Mock.Of<ILogger<CatalogoController>>(), service.Object);
            controller.ControllerContext = Contexto(nameof(CatalogoController), true, Roles.Operador);

            var byTipo = Assert.IsType<OkObjectResult>(await controller.GetByTipo(TipoCatalogoEnum.Plaga));
            var byTipoResponse = Assert.IsType<GenericResponse<CatalogoVM>>(byTipo.Value);
            Assert.True(byTipoResponse.Success);
            Assert.Equal("Datos obtenidos correctamente", byTipoResponse.Message);
            Assert.NotNull(byTipoResponse.ListObject);
            Assert.Empty(byTipoResponse.ListObject!);

            var activos = Assert.IsType<OkObjectResult>(await controller.GetAllActive());
            var activosResponse = Assert.IsType<GenericResponse<CatalogoVM>>(activos.Value);
            Assert.True(activosResponse.Success);
            Assert.Equal("Datos obtenidos correctamente", activosResponse.Message);
            Assert.NotNull(activosResponse.ListObject);
            Assert.Empty(activosResponse.ListObject!);

            var visibles = Assert.IsType<OkObjectResult>(await controller.GetVisible());
            var visiblesResponse = Assert.IsType<GenericResponse<CatalogoVM>>(visibles.Value);
            Assert.True(visiblesResponse.Success);
            Assert.Equal("Datos obtenidos correctamente", visiblesResponse.Message);
            Assert.NotNull(visiblesResponse.ListObject);
            Assert.Empty(visiblesResponse.ListObject!);

            service.Verify(s => s.GetByType(TipoCatalogoEnum.Plaga), Times.Once);
            service.Verify(s => s.GetAllActive(), Times.Once);
            service.Verify(s => s.GetVisibleByLicenseAsync(), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Cultivo_GetVisible_SinAutenticacionOMalaRol_ValidaAutorizacion()
        {
            var service = new Mock<ICultivoService>(MockBehavior.Strict);
            var controller = new CultivoController(Mock.Of<ILogger<CultivoController>>(), service.Object);

            controller.ControllerContext = Contexto(nameof(CultivoController), false, null);
            var redirect = Assert.IsType<RedirectToActionResult>(await controller.GetVisible());
            Assert.Equal("Login", redirect.ActionName);

            controller.ControllerContext = Contexto(nameof(CultivoController), true, null, "99");
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetVisible());
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EstadoFenologico_GetByCultivo_SinRolValido_LanzaAccessViolation()
        {
            var service = new Mock<IEstadoFenologicoService>(MockBehavior.Strict);
            var controller = new EstadoFenologicoController(
                Mock.Of<ILogger<EstadoFenologicoController>>(), service.Object)
            {
                ControllerContext = Contexto(nameof(EstadoFenologicoController), true, null, "99")
            };

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetByCultivo(1));
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Configuracion_GetEstadosFenologicos_ConOperador_LanzaAccessViolation()
        {
            var estadoService = new Mock<IEstadoFenologicoService>(MockBehavior.Strict);
            var controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                new Mock<ICultivoService>().Object,
                estadoService.Object,
                new Mock<ICatalogoService>().Object)
            {
                ControllerContext = Contexto(nameof(ConfiguracionController), true, Roles.Operador)
            };

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetEstadosFenologicos(1));
            estadoService.VerifyNoOtherCalls();
        }
    }
}
