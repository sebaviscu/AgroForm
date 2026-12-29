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
            var okListar = Assert.IsType<OkObjectResult>(await controller.Listar(2));
            var listarBody = Assert.IsType<GenericResponse<VentaGranoVM>>(okListar.Value);
            Assert.True(listarBody.Success);
            Assert.Equal("Ventas de grano obtenidas correctamente.", listarBody.Message);
            Assert.NotNull(listarBody.ListObject);
            Assert.Empty(listarBody.ListObject!);
            _service.Verify(s => s.ListarAsync(2), Times.Once);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("NO_CAMPAIGN", 400), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.ListarAsync(3))
                    .ReturnsAsync(OperationResult<List<VentaGrano>>.Failure("Error", code));
                var errorResult = await controller.Listar(3);
                Assert.Equal(expected, StatusDe(errorResult));
                var errorBody = Assert.IsType<GenericResponse<VentaGranoVM>>(
                    Assert.IsAssignableFrom<ObjectResult>(errorResult).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
            }
            _service.Setup(s => s.ListarAsync(4)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Listar(4)));

            _service.Setup(s => s.GetByIdAsync(5)).ReturnsAsync(OperationResult<VentaGrano>.SuccessResult(VentaEntidad()));
            var okGetById = Assert.IsType<OkObjectResult>(await controller.GetById(5));
            var getByIdBody = Assert.IsType<GenericResponse<VentaGranoVM>>(okGetById.Value);
            Assert.True(getByIdBody.Success);
            Assert.Equal("Venta de grano encontrada.", getByIdBody.Message);
            Assert.NotNull(getByIdBody.Object);
            Assert.Equal(5, getByIdBody.Object!.Id);
            Assert.Equal("Soja", getByIdBody.Object.CultivoNombre);
            Assert.Equal("Lote 1", getByIdBody.Object.LoteNombre);
            Assert.Equal("ARS", getByIdBody.Object.MonedaCodigo);
            _service.Verify(s => s.GetByIdAsync(5), Times.Once);

            _service.Setup(s => s.GetByIdAsync(6)).ReturnsAsync(OperationResult<VentaGrano>.Failure("No", "NOT_FOUND"));
            var notFoundGetById = await controller.GetById(6);
            Assert.Equal(404, StatusDe(notFoundGetById));
            var notFoundBody = Assert.IsType<GenericResponse<VentaGranoVM>>(
                Assert.IsAssignableFrom<ObjectResult>(notFoundGetById).Value);
            Assert.False(notFoundBody.Success);
            Assert.Equal("No", notFoundBody.Message);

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

            var okObject = Assert.IsType<OkObjectResult>(ok);
            var response = Assert.IsType<GenericResponse<VentaGranoVM>>(okObject.Value);
            Assert.True(response.Success);
            Assert.Equal("Venta de grano registrada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Soja", response.Object.CultivoNombre);
            Assert.Equal("Lote 1", response.Object.LoteNombre);
            Assert.Equal("ARS", response.Object.MonedaCodigo);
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

            var nullCreate = Assert.IsType<BadRequestObjectResult>(await controller.Create(null!));
            var nullBody = Assert.IsType<GenericResponse<VentaGranoVM>>(nullCreate.Value);
            Assert.False(nullBody.Success);
            Assert.Equal("Los datos de la venta son inválidos.", nullBody.Message);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("NO_CAMPAIGN", 400), ("VALIDATION_ERROR", 400), ("SAVE_FAILED", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.CreateAsync(It.IsAny<VentaGrano>()))
                    .ReturnsAsync(OperationResult<VentaGrano>.Failure("Error", code));
                var errorResult = await controller.Create(VentaVm());
                Assert.Equal(expected, StatusDe(errorResult));
                var errorBody = Assert.IsType<GenericResponse<VentaGranoVM>>(
                    Assert.IsAssignableFrom<ObjectResult>(errorResult).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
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
            var okUpdate = Assert.IsType<OkObjectResult>(await controller.Update(VentaVm()));
            var updateBody = Assert.IsType<GenericResponse<VentaGranoVM>>(okUpdate.Value);
            Assert.True(updateBody.Success);
            Assert.Equal("Venta de grano actualizada correctamente.", updateBody.Message);
            Assert.NotNull(updateBody.Object);
            Assert.Equal(5, updateBody.Object!.Id);
            Assert.Equal("Soja", updateBody.Object.CultivoNombre);
            _service.Verify(s => s.UpdateAsync(It.IsAny<VentaGrano>()), Times.Once);

            var nullUpdate = Assert.IsType<BadRequestObjectResult>(await controller.Update(null!));
            var nullUpdateBody = Assert.IsType<GenericResponse<VentaGranoVM>>(nullUpdate.Value);
            Assert.False(nullUpdateBody.Success);
            Assert.Equal("Los datos de la venta son inválidos.", nullUpdateBody.Message);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.UpdateAsync(It.IsAny<VentaGrano>()))
                    .ReturnsAsync(OperationResult<VentaGrano>.Failure("Error", code));
                var errorResult = await controller.Update(VentaVm());
                Assert.Equal(expected, StatusDe(errorResult));
                var errorBody = Assert.IsType<GenericResponse<VentaGranoVM>>(
                    Assert.IsAssignableFrom<ObjectResult>(errorResult).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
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
            var okAnular = Assert.IsType<OkObjectResult>(
                await controller.Anular(new AnularVentaGranoRequest { Id = 5, Motivo = "Motivo" }));
            var anularBody = Assert.IsType<GenericResponse<object>>(okAnular.Value);
            Assert.True(anularBody.Success);
            Assert.Equal("Venta de grano anulada correctamente.", anularBody.Message);
            Assert.Null(anularBody.Object);
            _service.Verify(s => s.AnularAsync(5, "Motivo"), Times.Once);

            var nullAnular = Assert.IsType<BadRequestObjectResult>(await controller.Anular(null));
            var nullAnularBody = Assert.IsType<GenericResponse<object>>(nullAnular.Value);
            Assert.False(nullAnularBody.Success);
            Assert.Equal("Los datos de anulación son inválidos.", nullAnularBody.Message);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("OTRO", 500)
            })
            {
                _service.Setup(s => s.AnularAsync(It.IsAny<int>(), It.IsAny<string?>()))
                    .ReturnsAsync(OperationResult.Failure("Error", code));
                var errorResult = await controller.Anular(new AnularVentaGranoRequest { Id = 6, Motivo = "M" });
                Assert.Equal(expected, StatusDe(errorResult));
                var errorBody = Assert.IsType<GenericResponse<object>>(
                    Assert.IsAssignableFrom<ObjectResult>(errorResult).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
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
            var okResumen = Assert.IsType<OkObjectResult>(await controller.Resumen(1));
            var resumenBody = Assert.IsType<GenericResponse<VentaGranoResumenDto>>(okResumen.Value);
            Assert.True(resumenBody.Success);
            Assert.Equal("Resumen de ventas obtenido correctamente.", resumenBody.Message);
            Assert.NotNull(resumenBody.Object);
            Assert.Equal(1, resumenBody.Object!.IdCampania);
            _service.Verify(s => s.ObtenerResumenAsync(1), Times.Once);

            _service.Setup(s => s.ObtenerResumenAsync(2))
                .ReturnsAsync(OperationResult<VentaGranoResumenDto>.Failure("No", "NOT_FOUND"));
            var notFoundResumen = await controller.Resumen(2);
            Assert.Equal(404, StatusDe(notFoundResumen));
            var notFoundResumenBody = Assert.IsType<GenericResponse<VentaGranoResumenDto>>(
                Assert.IsAssignableFrom<ObjectResult>(notFoundResumen).Value);
            Assert.False(notFoundResumenBody.Success);
            Assert.Equal("No", notFoundResumenBody.Message);

            _service.Setup(s => s.ObtenerResumenAsync(3))
                .ReturnsAsync(OperationResult<VentaGranoResumenDto>.Failure("Error", "OTRO"));
            var errorResumen = await controller.Resumen(3);
            Assert.Equal(500, StatusDe(errorResumen));
            var errorResumenBody = Assert.IsType<GenericResponse<VentaGranoResumenDto>>(
                Assert.IsAssignableFrom<ObjectResult>(errorResumen).Value);
            Assert.False(errorResumenBody.Success);
            Assert.Equal("Error", errorResumenBody.Message);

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

