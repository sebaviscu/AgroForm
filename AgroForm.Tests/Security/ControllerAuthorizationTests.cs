using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Los controladores que administran datos globales o de licencia deben
    /// rechazar a un usuario autenticado con rol insuficiente antes de tocar
    /// el servicio.
    /// </summary>
    public class ControllerAuthorizationTests
    {
        private static void Configurar(Controller controller, Roles rol)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "1"),
                        new Claim(ClaimTypes.Name, "tester"),
                        new Claim(ClaimTypes.Role, ((int)rol).ToString()),
                        new Claim("Licencia", "1")
                    },
                    "AgroFormAuth"));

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

        [Fact]
        public async Task TipoActividad_Create_ConOperador_EsRechazado()
        {
            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                Mock.Of<ITipoActividadService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new TipoActividadVM()));
        }

        [Fact]
        public async Task Moneda_Create_ConOperador_EsRechazado()
        {
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                Mock.Of<IMonedaService>(),
                Mock.Of<IDolarApiService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new MonedaVM()));
        }

        [Fact]
        public async Task Usuario_GetAll_ConOperador_EsRechazado()
        {
            var controller = new UsuarioController(
                Mock.Of<ILogger<UsuarioController>>(),
                Mock.Of<IUsuarioService>(),
                Mock.Of<IMonedaService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.GetAll());
        }

        [Fact]
        public async Task Licencia_GetAll_ConAdministrador_EsRechazado()
        {
            var controller = new LicenciaController(
                Mock.Of<ILogger<LicenciaController>>(),
                Mock.Of<ILicenciaService>());
            Configurar(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.GetAll());
        }

        [Fact]
        public void Configuracion_Index_ConOperador_EsRechazado()
        {
            var controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                Mock.Of<ICultivoService>(),
                Mock.Of<IEstadoFenologicoService>(),
                Mock.Of<ICatalogoService>());
            Configurar(controller, Roles.Operador);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public void Moneda_ActualizarCotizacion_EsPost()
        {
            var metodo = typeof(MonedaController).GetMethod(nameof(MonedaController.ActualizarCotizacion));
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
        }

        [Fact]
        public async Task Catalogo_Create_ConOperador_EsRechazado()
        {
            var controller = new CatalogoController(
                Mock.Of<ILogger<CatalogoController>>(),
                Mock.Of<ICatalogoService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CatalogoVM()));
        }

        [Fact]
        public async Task Cultivo_Create_ConOperador_EsRechazado()
        {
            var controller = new CultivoController(
                Mock.Of<ILogger<CultivoController>>(),
                Mock.Of<ICultivoService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CultivoVM()));
        }

        [Fact]
        public async Task EstadoFenologico_Create_ConOperador_EsRechazado()
        {
            var controller = new EstadoFenologicoController(
                Mock.Of<ILogger<EstadoFenologicoController>>(),
                Mock.Of<IEstadoFenologicoService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new EstadoFenologicoVM()));
        }

        [Fact]
        public async Task Campo_Delete_ConOperador_EsRechazado()
        {
            var controller = new CampoController(
                Mock.Of<ILogger<CampoController>>(),
                Mock.Of<ICampoService>(),
                Mock.Of<IActividadService>(),
                Mock.Of<IUserContext>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Delete(1));
        }

        [Fact]
        public async Task Lote_Delete_ConOperador_EsRechazado()
        {
            var controller = new LoteController(
                Mock.Of<ILogger<LoteController>>(),
                Mock.Of<ILoteService>());
            Configurar(controller, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Delete(1));
        }

        // UpdateClaimAsync reemite la cookie de autenticación: con la ruta
        // [controller]/[action] una acción pública permitía a cualquier
        // autenticado cambiar su propio NameIdentifier. Debe ser un método
        // interno ([NonAction] + no público), no un endpoint.
        [Fact]
        public void BaseController_UpdateClaimAsync_NoEsUnaAccionHttp()
        {
            var metodo = typeof(BaseController<Usuario, UsuarioVM, IUsuarioService>).GetMethod(
                "UpdateClaimAsync",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

            Assert.NotNull(metodo);
            Assert.False(metodo!.IsPublic);
            Assert.True(metodo.IsFamily || metodo.IsFamilyAndAssembly);
            Assert.NotNull(metodo.GetCustomAttribute<NonActionAttribute>());

            // Ningún controller derivado debe volver a exponerlo como público.
            var expuestoPorUnController = typeof(UsuarioController)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Any(m => m.Name == "UpdateClaimAsync");

            Assert.False(expuestoPorUnController);
        }

        [Fact]
        public async Task Administrador_Index_ConAdministrador_EsRechazado()
        {
            var controller = new AdministradorController(
                Mock.Of<ILogger<CampaniaController>>(),
                Mock.Of<ILicenciaService>(),
                Mock.Of<IUsuarioService>());
            Configurar(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task Administrador_GetAll_ConAdministrador_EsRechazado()
        {
            var controller = new AdministradorController(
                Mock.Of<ILogger<CampaniaController>>(),
                Mock.Of<ILicenciaService>(),
                Mock.Of<IUsuarioService>());
            Configurar(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.GetAll());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Update")]
        [InlineData("Delete")]
        public async Task Moneda_EscrituraConAdministradorDeLicencia_EsRechazada(string accion)
        {
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                new Mock<IMonedaService>(MockBehavior.Strict).Object,
                Mock.Of<IDolarApiService>());
            Configurar(controller, Roles.Administrador);

            Func<Task<IActionResult>> ejecutar = accion switch
            {
                "Create" => () => controller.Create(new MonedaVM()),
                "Update" => () => controller.Update(new MonedaVM()),
                _ => () => controller.Delete(1)
            };

            await Assert.ThrowsAsync<AccessViolationException>(ejecutar);
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Update")]
        [InlineData("Delete")]
        public async Task TipoActividad_EscrituraConAdministradorDeLicencia_EsRechazada(string accion)
        {
            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                new Mock<ITipoActividadService>(MockBehavior.Strict).Object);
            Configurar(controller, Roles.Administrador);

            Func<Task<IActionResult>> ejecutar = accion switch
            {
                "Create" => () => controller.Create(new TipoActividadVM()),
                "Update" => () => controller.Update(new TipoActividadVM()),
                _ => () => controller.Delete(1)
            };

            await Assert.ThrowsAsync<AccessViolationException>(ejecutar);
        }

        [Fact]
        public async Task Moneda_UpdateYDeleteConSuperAdmin_LleganAlServicio()
        {
            var service = new Mock<IMonedaService>();
            service.Setup(s => s.UpdateAsync(It.IsAny<Moneda>()))
                .ReturnsAsync(OperationResult<Moneda>.SuccessResult(new Moneda { Id = 1 }));
            service.Setup(s => s.DeleteAsync(1))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                service.Object,
                Mock.Of<IDolarApiService>());
            Configurar(controller, Roles.SuperAdmin);

            var updateResult = Assert.IsType<OkObjectResult>(await controller.Update(new MonedaVM { Id = 1 }));
            var updateResponse = Assert.IsType<GenericResponse<MonedaVM>>(updateResult.Value);
            Assert.True(updateResponse.Success);
            Assert.Equal("Registro actualizado correctamente", updateResponse.Message);
            Assert.NotNull(updateResponse.Object);
            Assert.Equal(1, updateResponse.Object!.Id);

            var deleteResult = Assert.IsType<OkObjectResult>(await controller.Delete(1));
            var deleteResponse = Assert.IsType<GenericResponse<MonedaVM>>(deleteResult.Value);
            Assert.True(deleteResponse.Success);
            Assert.Equal("Registro eliminado correctamente", deleteResponse.Message);

            service.Verify(s => s.UpdateAsync(It.IsAny<Moneda>()), Times.Once);
            service.Verify(s => s.DeleteAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task TipoActividad_UpdateYDeleteConSuperAdmin_LleganAlServicio()
        {
            var service = new Mock<ITipoActividadService>();
            service.Setup(s => s.UpdateAsync(It.IsAny<TipoActividad>()))
                .ReturnsAsync(OperationResult<TipoActividad>.SuccessResult(new TipoActividad { Id = 1 }));
            service.Setup(s => s.DeleteAsync(1))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                service.Object);
            Configurar(controller, Roles.SuperAdmin);

            var updateResult = Assert.IsType<OkObjectResult>(await controller.Update(new TipoActividadVM { Id = 1 }));
            var updateResponse = Assert.IsType<GenericResponse<TipoActividadVM>>(updateResult.Value);
            Assert.True(updateResponse.Success);
            Assert.Equal("Registro actualizado correctamente", updateResponse.Message);
            Assert.NotNull(updateResponse.Object);
            Assert.Equal(1, updateResponse.Object!.Id);

            var deleteResult = Assert.IsType<OkObjectResult>(await controller.Delete(1));
            var deleteResponse = Assert.IsType<GenericResponse<TipoActividadVM>>(deleteResult.Value);
            Assert.True(deleteResponse.Success);
            Assert.Equal("Registro eliminado correctamente", deleteResponse.Message);

            service.Verify(s => s.UpdateAsync(It.IsAny<TipoActividad>()), Times.Once);
            service.Verify(s => s.DeleteAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("GetAllDataTable")]
        [InlineData("GetAllWithDetailsAsync")]
        [InlineData("GetById")]
        [InlineData("Create")]
        [InlineData("Update")]
        [InlineData("Delete")]
        [InlineData("CreateWithAdmin")]
        [InlineData("CreatePagoLicencia")]
        [InlineData("DeletePagoLicencia")]
        [InlineData("GetByIdWithPagos")]
        public async Task Licencia_AccionSuperAdmin_ConAdministradorDeLicencia_EsRechazada(string accion)
        {
            var controller = new LicenciaController(
                Mock.Of<ILogger<LicenciaController>>(),
                new Mock<ILicenciaService>(MockBehavior.Strict).Object);
            Configurar(controller, Roles.Administrador);

            Func<Task<IActionResult>> ejecutar = accion switch
            {
                "GetAllDataTable" => () => controller.GetAllDataTable(),
                "GetAllWithDetailsAsync" => () => controller.GetAllWithDetailsAsync(),
                "GetById" => () => controller.GetById(1),
                "Create" => () => controller.Create(new LicenciaVM()),
                "Update" => () => controller.Update(new LicenciaVM()),
                "Delete" => () => controller.Delete(1),
                "CreateWithAdmin" => () => controller.CreateWithAdmin(new LicenciaConUsuarioVM()),
                "CreatePagoLicencia" => () => controller.CreatePagoLicencia(new PagoLicenciaVM()),
                "DeletePagoLicencia" => () => controller.DeletePagoLicencia(1),
                _ => () => controller.GetByIdWithPagos(1)
            };

            await Assert.ThrowsAsync<AccessViolationException>(ejecutar);
        }
    }
}
