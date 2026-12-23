using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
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
    public class VentaGranoControllerTests
    {
        private readonly Mock<IVentaGranoService> _service = new();

        private VentaGranoController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new VentaGranoController(Mock.Of<ILogger<VentaGranoController>>(), _service.Object);
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            var identity = autenticado ? new ClaimsIdentity(claims, "AgroFormAuth") : new ClaimsIdentity();
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(VentaGranoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static VentaGrano VentaEntidad(int id = 5) => new()
        {
            Id = id,
            IdLicencia = 1,
            IdCampania = 1,
            Fecha = new DateOnly(2026, 12, 22),
            IdCultivo = 1,
            Cantidad = 10m,
            CantidadToneladas = 10m,
            PrecioTonelada = 300000m,
            IdMoneda = 1,
            TotalARS = 3_000_000m,
            TotalUSD = 3000m,
            Cultivo = new Cultivo { Id = 1, Nombre = "Soja" },
            Lote = new Lote { Id = 1, Nombre = "Lote 1" },
            Moneda = new Moneda { Id = 1, Codigo = "ARS" }
        };

        private static VentaGranoVM VentaVm() => new()
        {
            Id = 5,
            IdLicencia = 99,
            Fecha = new DateOnly(2026, 12, 22),
            IdCultivo = 1,
            IdLote = 1,
            Cantidad = 10m,
            Unidad = UnidadVentaGrano.Tonelada,
            PrecioTonelada = 300000m,
            IdMoneda = 1,
            EsDolar = false,
            Comprador = "Comprador",
            Observacion = "Obs"
        };

        [Fact]
        public void Controller_TieneAtributosDeSeguridadYVerbos()
        {
            var authorize = typeof(VentaGranoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>().ToList();
            Assert.NotEmpty(authorize);
            Assert.All(authorize, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
            var routes = typeof(VentaGranoController).GetCustomAttributes(typeof(RouteAttribute), inherit: true).Cast<RouteAttribute>().ToList();
            Assert.Contains(routes, r => r.Template == "[controller]/[action]");

            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Listar))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Resumen))!
                .GetCustomAttribute<HttpGetAttribute>());

            foreach (var accion in new[] { nameof(VentaGranoController.Create), nameof(VentaGranoController.Anular) })
            {
                var metodo = typeof(VentaGranoController).GetMethod(accion)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Update))!
                .GetCustomAttribute<HttpPutAttribute>());
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Update))!
                .GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Delete))!
                .GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(typeof(VentaGranoController).GetMethod(nameof(VentaGranoController.Delete))!
                .GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        private static int StatusDe(IActionResult result) => result switch
        {
            NotFoundObjectResult n => n.StatusCode ?? 404,
            BadRequestObjectResult b => b.StatusCode ?? 400,
            ObjectResult o => o.StatusCode ?? 0,
            _ => -1
        };

        [Fact]
        public void Index_DevuelveVista()
        {
            Assert.IsType<ViewResult>(CrearController().Index());
        }

        [Fact]
        public async Task GetAllYDataTable_ExitoErrorYExcepcion()
        {
            _service.Setup(s => s.ListarAsync(null)).ReturnsAsync(
                OperationResult<List<VentaGrano>>.SuccessResult(new List<VentaGrano> { VentaEntidad() }));
            var controller = CrearController();

            var all = await controller.GetAll();
            var allBody = Assert.IsType<GenericResponse<VentaGranoVM>>(Assert.IsType<OkObjectResult>(all).Value);
            Assert.True(allBody.Success);
            Assert.Single(allBody.ListObject!);
            Assert.Equal("Soja", allBody.ListObject![0].CultivoNombre);
            Assert.Equal("Lote 1", allBody.ListObject[0].LoteNombre);
            Assert.Equal("ARS", allBody.ListObject[0].MonedaCodigo);

            var dt = await controller.GetAllDataTable();
            var dtJson = Assert.IsType<JsonResult>(dt);
            Assert.True((bool)dtJson.Value!.GetType().GetProperty("success")!.GetValue(dtJson.Value)!);

            _service.Setup(s => s.ListarAsync(null))
                .ReturnsAsync(OperationResult<List<VentaGrano>>.Failure("Error", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.GetAll());
            Assert.IsType<BadRequestObjectResult>(await controller.GetAllDataTable());

            _service.Setup(s => s.ListarAsync(null)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.GetAll()));
            Assert.Equal(500, StatusDe(await controller.GetAllDataTable()));
        }

        [Fact]
        public async Task ListarYGetById_MapeanErrores()
        {
            _service.Setup(s => s.ListarAsync(2)).ReturnsAsync(
                OperationResult<List<VentaGrano>>.SuccessResult(new List<VentaGrano>()));
            var controller = CrearController();
            Assert.IsType<OkObjectResult>(await controller.Listar(2));

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("NO_CAMPAIGN", 400), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.ListarAsync(3))
                    .ReturnsAsync(OperationResult<List<VentaGrano>>.Failure("Error", code));
                Assert.Equal(expected, StatusDe(await controller.Listar(3)));
            }
            _service.Setup(s => s.ListarAsync(4)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Listar(4)));

            _service.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(OperationResult<VentaGrano>.SuccessResult(VentaEntidad()));
            Assert.IsType<OkObjectResult>(await controller.GetById(5));

            _service.Setup(s => s.GetByIdAsync(6)).ReturnsAsync(OperationResult<VentaGrano>.Failure("No", "NOT_FOUND"));
            Assert.Equal(404, StatusDe(await controller.GetById(6)));

            _service.Setup(s => s.GetByIdAsync(7)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.GetById(7)));
        }

        [Fact]
        public async Task Create_MapeaMonedaMassAssignmentYErrores()
        {
            VentaGrano? capturada = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<VentaGrano>()))
                .Callback<VentaGrano>(v => capturada = v)
                .ReturnsAsync(() => OperationResult<VentaGrano>.SuccessResult(VentaEntidad()));
            var controller = CrearController();

            var dto = VentaVm();
            dto.EsDolar = true;
            dto.IdMoneda = 1;
            dto.Anulada = true;
            dto.RegistrationUser = "hacker";
            var ok = await controller.Create(dto);

            Assert.IsType<OkObjectResult>(ok);
            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Null(capturada.RegistrationUser);
            Assert.Equal((int)Monedas.DolarOficial, capturada.IdMoneda);

            // EsDolar false e IdMoneda 0 -> Peso; IdMoneda 2 -> Dólar.
            var dtoPeso = VentaVm();
            dtoPeso.IdMoneda = 0;
            await controller.Create(dtoPeso);
            Assert.Equal((int)Monedas.Peso, capturada!.IdMoneda);

            var dtoDolar = VentaVm();
            dtoDolar.IdMoneda = (int)Monedas.DolarOficial;
            await controller.Create(dtoDolar);
            Assert.Equal((int)Monedas.DolarOficial, capturada!.IdMoneda);

            Assert.IsType<BadRequestObjectResult>(await controller.Create(null!));

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("NO_CAMPAIGN", 400), ("VALIDATION_ERROR", 400), ("SAVE_FAILED", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.CreateAsync(It.IsAny<VentaGrano>()))
                    .ReturnsAsync(OperationResult<VentaGrano>.Failure("Error", code));
                Assert.Equal(expected, StatusDe(await controller.Create(VentaVm())));
            }

            _service.Setup(s => s.CreateAsync(It.IsAny<VentaGrano>())).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Create(VentaVm())));

            var operador = CrearController(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Create(VentaVm()));
        }

        [Fact]
        public async Task Update_ExitoErroresYRol()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<VentaGrano>()))
                .ReturnsAsync(OperationResult<VentaGrano>.SuccessResult(VentaEntidad()));
            var controller = CrearController();
            Assert.IsType<OkObjectResult>(await controller.Update(VentaVm()));

            Assert.IsType<BadRequestObjectResult>(await controller.Update(null!));

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.UpdateAsync(It.IsAny<VentaGrano>()))
                    .ReturnsAsync(OperationResult<VentaGrano>.Failure("Error", code));
                Assert.Equal(expected, StatusDe(await controller.Update(VentaVm())));
            }

            _service.Setup(s => s.UpdateAsync(It.IsAny<VentaGrano>())).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Update(VentaVm())));

            var operador = CrearController(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Update(VentaVm()));
        }

        [Fact]
        public async Task Anular_ExitoErroresYRol()
        {
            _service.Setup(s => s.AnularAsync(5, "Motivo")).ReturnsAsync(OperationResult.SuccessResult());
            var controller = CrearController();
            Assert.IsType<OkObjectResult>(await controller.Anular(new AnularVentaGranoRequest { Id = 5, Motivo = "Motivo" }));

            Assert.IsType<BadRequestObjectResult>(await controller.Anular(null));

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.AnularAsync(It.IsAny<int>(), It.IsAny<string?>()))
                    .ReturnsAsync(OperationResult.Failure("Error", code));
                Assert.Equal(expected, StatusDe(await controller.Anular(new AnularVentaGranoRequest { Id = 6, Motivo = "M" })));
            }

            _service.Setup(s => s.AnularAsync(It.IsAny<int>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Anular(new AnularVentaGranoRequest { Id = 7, Motivo = "M" })));

            var operador = CrearController(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Anular(new AnularVentaGranoRequest { Id = 5, Motivo = "M" }));
        }

        [Fact]
        public async Task Resumen_ExitoErroresYExcepcion()
        {
            _service.Setup(s => s.ObtenerResumenAsync(1))
                .ReturnsAsync(OperationResult<VentaGranoResumenDto>.SuccessResult(new VentaGranoResumenDto { IdCampania = 1 }));
            var controller = CrearController();
            Assert.IsType<OkObjectResult>(await controller.Resumen(1));

            _service.Setup(s => s.ObtenerResumenAsync(2))
                .ReturnsAsync(OperationResult<VentaGranoResumenDto>.Failure("No", "NOT_FOUND"));
            Assert.Equal(404, StatusDe(await controller.Resumen(2)));

            _service.Setup(s => s.ObtenerResumenAsync(3))
                .ReturnsAsync(OperationResult<VentaGranoResumenDto>.Failure("Error", "OTRO"));
            Assert.Equal(500, StatusDe(await controller.Resumen(3)));

            _service.Setup(s => s.ObtenerResumenAsync(4)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Resumen(4)));
        }

        [Fact]
        public async Task Acciones_PropaganAccessViolationYMensajeNuloUsaDefault()
        {
            _service.Setup(s => s.ListarAsync(null)).ThrowsAsync(new AccessViolationException("denegado"));
            var controller = CrearController();
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAll());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllDataTable());

            _service.Setup(s => s.ListarAsync(9)).ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Listar(9));

            _service.Setup(s => s.GetByIdAsync(9)).ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetById(9));

            _service.Setup(s => s.ObtenerResumenAsync(9)).ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Resumen(9));

            _service.Setup(s => s.ListarAsync(8))
                .ReturnsAsync(OperationResult<List<VentaGrano>>.Failure(null!, "VALIDATION_ERROR"));
            var r = await controller.Listar(8);
            var body = Assert.IsType<GenericResponse<VentaGranoVM>>(
                Assert.IsType<BadRequestObjectResult>(r).Value);
            Assert.Equal("Error en la venta de grano.", body.Message);
        }

        [Fact]
        public async Task Delete_NoEliminaFisicamenteYExigeAdministrador()
        {
            var controller = CrearController();
            var result = await controller.Delete(5);
            Assert.IsType<BadRequestObjectResult>(result);

            var operador = CrearController(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Delete(5));
        }
    }
}

