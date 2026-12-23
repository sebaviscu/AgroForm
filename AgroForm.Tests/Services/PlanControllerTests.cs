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

namespace AgroForm.Tests.Services
{
    public class PlanControllerTests
    {
        private readonly Mock<IPlanLicenciaService> _service = new();
        private readonly Mock<ILogger<PlanController>> _logger = new();
        private readonly PlanController _controller;

        public PlanControllerTests()
        {
            _controller = new PlanController(_service.Object, _logger.Object);
            ConfigurarUsuario(Roles.SuperAdmin);
        }

        private void ConfigurarUsuario(Roles? rol)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(PlanController),
                    ActionName = "Test"
                }
            };
        }

        private static PlanLicencia Plan(int id = 1)
            => new()
            {
                Id = id,
                Codigo = "Premium",
                Nombre = "Premium",
                PrecioMensual = 29900,
                PeriodicidadMeses = 1,
                Activo = true,
                MaxCampos = 1,
                MaxHectareas = 200,
                MaxLotes = 10,
                MaxUsuarios = 1,
                MaxCampanias = 1,
                MaxPdfPorCampania = 1
            };

        [Fact]
        public void Index_SuperAdmin_DevuelveVista()
        {
            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Fact]
        public void Index_RolNoSuperAdmin_EsRechazado()
        {
            ConfigurarUsuario(Roles.Administrador);
            Assert.Throws<AccessViolationException>(() => _controller.Index());
        }

        [Fact]
        public void MiPlan_AdministradorYSuperAdmin_PermitenVistaYOperadorEsRechazado()
        {
            Assert.IsType<ViewResult>(_controller.MiPlan());

            ConfigurarUsuario(Roles.Administrador);
            Assert.IsType<ViewResult>(_controller.MiPlan());

            ConfigurarUsuario(Roles.Operador);
            Assert.Throws<AccessViolationException>(() => _controller.MiPlan());
        }

        [Fact]
        public async Task GetAll_DevuelveListaYErrorControlado()
        {
            _service.Setup(s => s.GetAllPlanesAsync())
                .ReturnsAsync(OperationResult<List<PlanLicencia>>.SuccessResult(new List<PlanLicencia> { Plan() }));

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetAll());
            var response = Assert.IsType<GenericResponse<PlanLicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);

            _service.Setup(s => s.GetAllPlanesAsync())
                .ReturnsAsync(OperationResult<List<PlanLicencia>>.Failure("Error DB", "DATABASE_ERROR"));
            var fail = Assert.IsType<BadRequestObjectResult>(await _controller.GetAll());
            Assert.False(((GenericResponse<PlanLicenciaVM>)fail.Value!).Success);

            _service.Setup(s => s.GetAllPlanesAsync()).ThrowsAsync(new Exception("boom"));
            var exception = Assert.IsType<BadRequestObjectResult>(await _controller.GetAll());
            Assert.False(((GenericResponse<PlanLicenciaVM>)exception.Value!).Success);
        }

        [Fact]
        public async Task GetById_DevuelvePlanONotFound()
        {
            _service.Setup(s => s.GetPlanByIdAsync(1)).ReturnsAsync(OperationResult<PlanLicencia>.SuccessResult(Plan()));
            var ok = Assert.IsType<OkObjectResult>(await _controller.GetById(1));
            Assert.True(((GenericResponse<PlanLicenciaVM>)ok.Value!).Success);

            _service.Setup(s => s.GetPlanByIdAsync(99)).ReturnsAsync(OperationResult<PlanLicencia>.Failure("No existe", "NOT_FOUND"));
            var notFound = Assert.IsType<NotFoundObjectResult>(await _controller.GetById(99));
            Assert.False(((GenericResponse<PlanLicenciaVM>)notFound.Value!).Success);

            _service.Setup(s => s.GetPlanByIdAsync(100)).ThrowsAsync(new Exception("boom"));
            Assert.IsType<BadRequestObjectResult>(await _controller.GetById(100));
        }

        [Fact]
        public async Task Create_ValidaYDevuelveResultado()
        {
            var vm = new PlanLicenciaVM { Codigo = "Premium", Nombre = "Premium", PrecioMensual = 100, Activo = true };
            _service.Setup(s => s.CreatePlanAsync(It.IsAny<PlanLicencia>()))
                .ReturnsAsync(OperationResult<PlanLicencia>.SuccessResult(Plan(5)));
            var ok = Assert.IsType<OkObjectResult>(await _controller.Create(vm));
            Assert.True(((GenericResponse<PlanLicenciaVM>)ok.Value!).Success);

            _service.Setup(s => s.CreatePlanAsync(It.IsAny<PlanLicencia>()))
                .ReturnsAsync(OperationResult<PlanLicencia>.Failure("Duplicado", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Create(vm));
            Assert.IsType<BadRequestObjectResult>(await _controller.Create(null!));

            _service.Setup(s => s.CreatePlanAsync(It.IsAny<PlanLicencia>())).ThrowsAsync(new Exception("boom"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Create(vm));
        }

        [Fact]
        public async Task Update_ValidaYDevuelveResultado()
        {
            var vm = new PlanLicenciaVM { Id = 1, Nombre = "Premium", PrecioMensual = 100, Activo = true };
            _service.Setup(s => s.UpdatePlanAsync(It.IsAny<PlanLicencia>()))
                .ReturnsAsync(OperationResult<PlanLicencia>.SuccessResult(Plan()));
            var ok = Assert.IsType<OkObjectResult>(await _controller.Update(vm));
            Assert.True(((GenericResponse<PlanLicenciaVM>)ok.Value!).Success);

            _service.Setup(s => s.UpdatePlanAsync(It.IsAny<PlanLicencia>()))
                .ReturnsAsync(OperationResult<PlanLicencia>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(vm));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(null!));

            _service.Setup(s => s.UpdatePlanAsync(It.IsAny<PlanLicencia>())).ThrowsAsync(new Exception("boom"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(vm));
        }

        [Fact]
        public async Task Deactivate_ValidaYDevuelveResultado()
        {
            _service.Setup(s => s.DeactivatePlanAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await _controller.Deactivate(1));

            _service.Setup(s => s.DeactivatePlanAsync(2)).ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Deactivate(2));

            _service.Setup(s => s.DeactivatePlanAsync(3)).ThrowsAsync(new Exception("boom"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Deactivate(3));
        }

        [Fact]
        public async Task CambiarPlan_ValidaYDevuelveResultado()
        {
            var vm = new CambiarPlanLicenciaVM { IdLicencia = 1, IdPlan = 2 };
            _service.Setup(s => s.CambiarPlanLicenciaAsync(1, 2)).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await _controller.CambiarPlan(vm));

            Assert.IsType<BadRequestObjectResult>(await _controller.CambiarPlan(null!));
            Assert.IsType<BadRequestObjectResult>(await _controller.CambiarPlan(new CambiarPlanLicenciaVM()));

            _service.Setup(s => s.CambiarPlanLicenciaAsync(1, 9)).ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<BadRequestObjectResult>(await _controller.CambiarPlan(new CambiarPlanLicenciaVM { IdLicencia = 1, IdPlan = 9 }));

            _service.Setup(s => s.CambiarPlanLicenciaAsync(1, 2)).ThrowsAsync(new Exception("boom"));
            Assert.IsType<BadRequestObjectResult>(await _controller.CambiarPlan(vm));
        }

        [Fact]
        public async Task Endpoints_RechazanRolNoSuperAdmin()
        {
            ConfigurarUsuario(Roles.Administrador);
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(new PlanLicenciaVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(new PlanLicenciaVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Deactivate(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.CambiarPlan(new CambiarPlanLicenciaVM()));
        }
    }
}
