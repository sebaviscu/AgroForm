using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Matriz de autorización de roles de Fase 2 - B2:
    /// Administrador/Operador preservados, Productor/Lectura solo lectura,
    /// Contador lectura + exportación contable, SuperAdmin con bypass.
    /// </summary>
    public class Fase2RolesMatrixTests
    {
        private sealed class BaseProbeController : BaseController<Campo, CampoVM, ICampoService>
        {
            public BaseProbeController(ICampoService service)
                : base(Mock.Of<ILogger>(), service)
            {
            }
        }

        private static void Configurar(Controller controller, Roles rol)
            => ConfigurarConRol(controller, ((int)rol).ToString());

        private static void ConfigurarConRol(Controller controller, string? rolClaim)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new("Licencia", "1")
            };

            if (rolClaim != null)
                claims.Add(new Claim(ClaimTypes.Role, rolClaim));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        private static BaseProbeController CrearProbe(out Mock<ICampoService> service)
        {
            service = new Mock<ICampoService>();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>()));
            service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>()));
            service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo { Id = 1 }));
            return new BaseProbeController(service.Object);
        }

        private static UsuarioController CrearUsuarioController(out Mock<IUsuarioService> service)
        {
            service = new Mock<IUsuarioService>(MockBehavior.Strict);
            return new UsuarioController(
                Mock.Of<ILogger<UsuarioController>>(),
                service.Object,
                new Mock<IMonedaService>(MockBehavior.Strict).Object);
        }

        [Fact]
        public void MatrizPermisos_DefineLosSeisRoles()
        {
            Assert.True(PermisosRol.PuedeLeer(Roles.Administrador));
            Assert.True(PermisosRol.PuedeLeer(Roles.Operador));
            Assert.True(PermisosRol.PuedeLeer(Roles.Productor));
            Assert.True(PermisosRol.PuedeLeer(Roles.Lectura));
            Assert.True(PermisosRol.PuedeLeer(Roles.Contador));
            Assert.True(PermisosRol.PuedeLeer(Roles.SuperAdmin));
            Assert.False(PermisosRol.PuedeLeer(null));
            Assert.False(PermisosRol.PuedeLeer((Roles)99));

            Assert.True(PermisosRol.PuedeOperar(Roles.Administrador));
            Assert.True(PermisosRol.PuedeOperar(Roles.Operador));
            Assert.True(PermisosRol.PuedeOperar(Roles.SuperAdmin));
            Assert.False(PermisosRol.PuedeOperar(Roles.Productor));
            Assert.False(PermisosRol.PuedeOperar(Roles.Lectura));
            Assert.False(PermisosRol.PuedeOperar(Roles.Contador));

            Assert.True(PermisosRol.PuedeAdministrar(Roles.Administrador));
            Assert.True(PermisosRol.PuedeAdministrar(Roles.SuperAdmin));
            Assert.False(PermisosRol.PuedeAdministrar(Roles.Operador));
            Assert.False(PermisosRol.PuedeAdministrar(Roles.Productor));
            Assert.False(PermisosRol.PuedeAdministrar(Roles.Lectura));
            Assert.False(PermisosRol.PuedeAdministrar(Roles.Contador));

            Assert.True(PermisosRol.PuedeExportarContable(Roles.Administrador));
            Assert.True(PermisosRol.PuedeExportarContable(Roles.SuperAdmin));
            Assert.True(PermisosRol.PuedeExportarContable(Roles.Contador));
            Assert.False(PermisosRol.PuedeExportarContable(Roles.Operador));
            Assert.False(PermisosRol.PuedeExportarContable(Roles.Productor));
            Assert.False(PermisosRol.PuedeExportarContable(Roles.Lectura));

            Assert.True(PermisosRol.EsSoloLectura(Roles.Productor));
            Assert.True(PermisosRol.EsSoloLectura(Roles.Lectura));
            Assert.False(PermisosRol.EsSoloLectura(Roles.Contador));

            Assert.DoesNotContain(Roles.SuperAdmin, PermisosRol.AsignablesPorLicencia);
            Assert.Equal(5, PermisosRol.AsignablesPorLicencia.Length);
            Assert.True(PermisosRol.EsRolAsignablePorLicencia(Roles.Productor));
            Assert.False(PermisosRol.EsRolAsignablePorLicencia(Roles.SuperAdmin));
            Assert.False(PermisosRol.EsRolAsignablePorLicencia((Roles)99));
            Assert.False(PermisosRol.EsRolDefinido(null));
            Assert.False(PermisosRol.EsRolDefinido((Roles)99));
        }

        [Theory]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public void UtilidadService_ReconoceRolesNuevosEnClaims(Roles rol)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, ((int)rol).ToString())
            }, "AgroFormAuth"));

            Assert.Equal(rol, UtilidadService.GetRol(principal));
            Assert.Equal(rol, UtilidadService.GetClaimValue<Roles?>(principal, ClaimTypes.Role));
        }

        [Theory]
        [InlineData("99")]
        [InlineData("NoExiste")]
        public void UtilidadService_RolInvalidoEnClaim_DevuelveNull(string valor)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, valor)
            }, "AgroFormAuth"));

            Assert.Null(UtilidadService.GetRol(principal));
            Assert.Null(UtilidadService.GetClaimValue<Roles?>(principal, ClaimTypes.Role));
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public async Task BaseController_EscrituraGenerica_RechazaRolesNoAdministradores(Roles rol)
        {
            var controller = CrearProbe(out var service);
            Configurar(controller, rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new CampoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Update(new CampoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(1));

            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task BaseController_EscrituraGenerica_PermiteAdministradorYSuperAdmin(Roles rol)
        {
            var service = new Mock<ICampoService>();
            service.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo { Id = 1 }));
            service.Setup(s => s.UpdateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo { Id = 1 }));
            service.Setup(s => s.DeleteAsync(1))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new BaseProbeController(service.Object);
            Configurar(controller, rol);

            var createResult = Assert.IsType<OkObjectResult>(await controller.Create(new CampoVM()));
            var createResponse = Assert.IsType<GenericResponse<CampoVM>>(createResult.Value);
            Assert.True(createResponse.Success);
            Assert.Equal("Registro creado correctamente", createResponse.Message);
            Assert.NotNull(createResponse.Object);
            Assert.Equal(1, createResponse.Object!.Id);

            var updateResult = Assert.IsType<OkObjectResult>(await controller.Update(new CampoVM { Id = 1 }));
            var updateResponse = Assert.IsType<GenericResponse<CampoVM>>(updateResult.Value);
            Assert.True(updateResponse.Success);
            Assert.Equal("Registro actualizado correctamente", updateResponse.Message);
            Assert.NotNull(updateResponse.Object);
            Assert.Equal(1, updateResponse.Object!.Id);

            var deleteResult = Assert.IsType<OkObjectResult>(await controller.Delete(1));
            var deleteResponse = Assert.IsType<GenericResponse<CampoVM>>(deleteResult.Value);
            Assert.True(deleteResponse.Success);
            Assert.Equal("Registro eliminado correctamente", deleteResponse.Message);

            service.Verify(s => s.CreateAsync(It.IsAny<Campo>()), Times.Once);
            service.Verify(s => s.UpdateAsync(It.IsAny<Campo>()), Times.Once);
            service.Verify(s => s.DeleteAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task BaseController_Lectura_PermiteTodosLosRolesValidos(Roles rol)
        {
            var controller = CrearProbe(out var service);
            Configurar(controller, rol);

            Assert.IsType<JsonResult>(await controller.GetAllDataTable());

            var getAllResult = Assert.IsType<OkObjectResult>(await controller.GetAll());
            var getAllResponse = Assert.IsType<GenericResponse<CampoVM>>(getAllResult.Value);
            Assert.True(getAllResponse.Success);
            Assert.Equal("Datos obtenidos correctamente", getAllResponse.Message);
            Assert.NotNull(getAllResponse.ListObject);
            Assert.Empty(getAllResponse.ListObject!);

            var detailsResult = Assert.IsType<OkObjectResult>(await controller.GetAllWithDetailsAsync());
            var detailsResponse = Assert.IsType<GenericResponse<CampoVM>>(detailsResult.Value);
            Assert.True(detailsResponse.Success);
            Assert.Equal("Datos obtenidos correctamente", detailsResponse.Message);
            Assert.NotNull(detailsResponse.ListObject);
            Assert.Empty(detailsResponse.ListObject!);

            var getByIdResult = Assert.IsType<OkObjectResult>(await controller.GetById(1));
            var getByIdResponse = Assert.IsType<GenericResponse<CampoVM>>(getByIdResult.Value);
            Assert.True(getByIdResponse.Success);
            Assert.Equal("Registro encontrado", getByIdResponse.Message);
            Assert.NotNull(getByIdResponse.Object);
            Assert.Equal(1, getByIdResponse.Object!.Id);

            service.Verify(s => s.GetAllAsync(), Times.Exactly(2));
            service.Verify(s => s.GetAllWithDetailsAsync(), Times.Once);
            service.Verify(s => s.GetByIdAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("NoExiste")]
        [InlineData("99")]
        public async Task BaseController_Lectura_SinRolValido_FallaCerrado(string? rolClaim)
        {
            var controller = CrearProbe(out var service);
            ConfigurarConRol(controller, rolClaim);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllDataTable());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAll());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllWithDetailsAsync());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetById(1));

            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public async Task UsuarioController_GestionDeUsuarios_RechazaRolesNoAdministradores(Roles rol)
        {
            var controller = CrearUsuarioController(out var service);
            Configurar(controller, rol);

            Assert.Throws<AccessViolationException>(() => controller.Index());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllDataTable());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAll());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllWithDetailsAsync());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetById(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new UsuarioVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Update(new UsuarioVM { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(1));

            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UsuarioController_AdministradorYSuperAdmin_PuedenGestionar()
        {
            foreach (var rol in new[] { Roles.Administrador, Roles.SuperAdmin })
            {
                var service = new Mock<IUsuarioService>();
                service.Setup(s => s.GetAllAsync())
                    .ReturnsAsync(OperationResult<List<Usuario>>.SuccessResult(new List<Usuario>()));
                var controller = new UsuarioController(
                    Mock.Of<ILogger<UsuarioController>>(),
                    service.Object,
                    new Mock<IMonedaService>(MockBehavior.Strict).Object);
                Configurar(controller, rol);

                Assert.IsType<ViewResult>(controller.Index());
                var ok = Assert.IsType<OkObjectResult>(await controller.GetAll());
                var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
                Assert.True(response.Success);
                Assert.Equal("Datos obtenidos correctamente", response.Message);
                Assert.NotNull(response.ListObject);
                Assert.Empty(response.ListObject!);
                service.Verify(s => s.GetAllAsync(), Times.Once);
                service.VerifyNoOtherCalls();
            }
        }
    }
}
