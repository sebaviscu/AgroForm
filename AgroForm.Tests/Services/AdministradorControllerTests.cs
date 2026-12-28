using System.Security.Claims;
using System.Text.Json;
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
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class AdministradorControllerTests
    {
        private static AdministradorController CrearController(
            ILicenciaService service,
            Roles rol = Roles.SuperAdmin,
            bool autenticado = true,
            ILogger<CampaniaController>? logger = null)
        {
            var controller = new AdministradorController(
                logger ?? Mock.Of<ILogger<CampaniaController>>(),
                service,
                Mock.Of<IUsuarioService>());

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "super"),
                new("Licencia", "1"),
                new("Campania", "1")
            };
            if (autenticado)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol).ToString()));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity();

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(AdministradorController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static T LeerPropiedadJson<T>(JsonResult result, string nombre)
        {
            var value = result.Value!;
            var prop = value.GetType().GetProperty(nombre);
            Assert.NotNull(prop);
            return Assert.IsType<T>(prop!.GetValue(value));
        }

        private static (bool Success, string Message) LeerRespuestaJson(JsonResult result)
        {
            var json = JsonSerializer.Serialize(result.Value);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return (
                root.GetProperty("success").GetBoolean(),
                root.GetProperty("message").GetString() ?? string.Empty);
        }

        private static Licencia LicenciaEjemplo(int id = 1) => new()
        {
            Id = id,
            RazonSocial = "Empresa Admin",
            NombreContacto = "Contacto",
            Activo = true
        };

        private static async Task<IActionResult> EjecutarAccionAsync(
            AdministradorController controller,
            string accion)
        {
            switch (accion)
            {
                case "Index": return await controller.Index();
                case "GetAllDataTable": return await controller.GetAllDataTable();
                case "GetAll": return await controller.GetAll();
                case "GetAllWithDetailsAsync": return await controller.GetAllWithDetailsAsync();
                case "GetById": return await controller.GetById(1);
                case "Update": return await controller.Update(new LicenciaVM { Id = 1 });
                case "Delete": return await controller.Delete(1);
                case "GetLicenciaById": return await controller.GetLicenciaById(1);
                case "Create": return await controller.Create(new LicenciaVM());
                case "CreatePagoLicencia": return await controller.CreatePagoLicencia(new PagoLicenciaVM());
                case "DeletePagoLicencia": return await controller.DeletePagoLicencia(1);
                default: throw new ArgumentOutOfRangeException(nameof(accion));
            }
        }

        [Theory]
        [InlineData("Index")]
        [InlineData("GetAllDataTable")]
        [InlineData("GetAll")]
        [InlineData("GetAllWithDetailsAsync")]
        [InlineData("GetById")]
        [InlineData("Update")]
        [InlineData("Delete")]
        [InlineData("GetLicenciaById")]
        [InlineData("Create")]
        [InlineData("CreatePagoLicencia")]
        [InlineData("DeletePagoLicencia")]
        public async Task Acciones_ConAdministradorDeLicencia_LanzanAccessViolationException(string accion)
        {
            // Arrange
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object, rol: Roles.Administrador);

            // Act & Assert
            await Assert.ThrowsAsync<AccessViolationException>(
                () => EjecutarAccionAsync(controller, accion));
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Index_SuperAdmin_RetornaVista()
        {
            // Arrange
            var controller = CrearController(new Mock<ILicenciaService>().Object);

            // Act
            var result = await controller.Index();

            // Assert
            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task GetAllDataTable_SuperAdmin_ExitoYError()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.SuccessResult(new List<Licencia>
                {
                    LicenciaEjemplo(1)
                }));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetAllDataTable();

            // Assert exito
            var json = Assert.IsType<JsonResult>(okResult);
            Assert.True(LeerPropiedadJson<bool>(json, "success"));
            var data = LeerPropiedadJson<List<LicenciaVM>>(json, "data");
            Assert.Single(data);
            Assert.Equal("Empresa Admin", data[0].RazonSocial);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.Failure("Error admin", "DATABASE_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAllDataTable();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            Assert.Equal("Error admin", bad.Value);
        }

        [Fact]
        public async Task GetAll_SuperAdmin_ExitoYError()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.SuccessResult(new List<Licencia>
                {
                    LicenciaEjemplo(1),
                    LicenciaEjemplo(2)
                }));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetAll();

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.Failure("Sin permiso", "FORBIDDEN"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAll();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Sin permiso", failResponse.Message);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_SuperAdmin_ExitoYError()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.SuccessResult(new List<Licencia>
                {
                    LicenciaEjemplo(1)
                }));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetAllWithDetailsAsync();

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.Failure("Error detalle", "DATABASE_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAllWithDetailsAsync();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Error detalle", failResponse.Message);
        }

        [Fact]
        public async Task GetById_SuperAdmin_ExitoYNoEncontrada()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(LicenciaEjemplo(1)));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetById(1);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Registro encontrado", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetById(1);

            // Assert fallo
            var notFound = Assert.IsType<NotFoundObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(notFound.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No se encontró la licencia", failResponse.Message);
        }

        [Fact]
        public async Task Update_SuperAdmin_ExitoYError()
        {
            // Arrange exito
            Licencia? capturada = null;
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.UpdateAsync(It.IsAny<Licencia>()))
                .Callback<Licencia>(l => capturada = l)
                .ReturnsAsync((Licencia l) => OperationResult<Licencia>.SuccessResult(l));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.Update(new LicenciaVM
            {
                Id = 1,
                RazonSocial = "Editada",
                Activo = true
            });

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturada);
            Assert.Equal(1, capturada!.Id);
            Assert.Equal("Editada", capturada.RazonSocial);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.UpdateAsync(It.IsAny<Licencia>()))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No existe", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.Update(new LicenciaVM { Id = 99 });

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No existe", failResponse.Message);
        }

        [Fact]
        public async Task Delete_SuperAdmin_ExitoYError()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.Delete(1);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.DeleteAsync(1))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.Delete(1);

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No existe", failResponse.Message);
        }

        [Fact]
        public async Task GetLicenciaById_SuperAdmin_Exito_RetornaLicenciaMapeada()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(LicenciaEjemplo(2)));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetLicenciaById(2);

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal("Empresa Admin", response.Object.RazonSocial);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
        }

        [Fact]
        public async Task GetLicenciaById_ExcepcionInesperada_RetornaBadRequestSinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(2))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetLicenciaById(2);

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task Create_SuperAdmin_Exito_MapeaYDelegaCreateLicenseWithAdmin()
        {
            // Arrange
            Licencia? capturada = null;
            string? nombreCapturado = null;
            string? emailCapturado = null;
            string? passwordCapturado = null;
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreateLicenseWithAdminAsync(
                    It.IsAny<Licencia>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Callback<Licencia, string, string, string>((l, n, e, p) =>
                {
                    capturada = l;
                    nombreCapturado = n;
                    emailCapturado = e;
                    passwordCapturado = p;
                })
                .ReturnsAsync((Licencia l, string n, string e, string p) =>
                {
                    l.Id = 30;
                    return OperationResult<Licencia>.SuccessResult(l);
                });
            var controller = CrearController(service.Object);
            var fechaFinPrueba = new DateTime(2027, 2, 1);

            // Act
            var result = await controller.Create(new LicenciaVM
            {
                RazonSocial = "Empresa Nueva",
                NombreContacto = "Contacto",
                NumeroContacto = "3411111111",
                TipoLicencia = TipoLicenciaEnum.Premium,
                EsPrueba = true,
                FechaFinPrueba = fechaFinPrueba,
                IdPlan = 2,
                Activo = true,
                Usuario = new UsuarioVM
                {
                    Nombre = "Admin Nuevo",
                    Email = "admin@nueva.com",
                    Password = "Password123"
                }
            });

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(30, response.Object!.Id);
            Assert.Equal("Empresa Nueva", response.Object.RazonSocial);
            Assert.Equal("Licencia y usuario administrador creados correctamente", response.Message);

            Assert.NotNull(capturada);
            Assert.Equal("Empresa Nueva", capturada!.RazonSocial);
            Assert.Equal("Contacto", capturada.NombreContacto);
            Assert.Equal("3411111111", capturada.NumeroContacto);
            Assert.Equal(TipoLicenciaEnum.Premium, capturada.TipoLicencia);
            Assert.True(capturada.EsPrueba);
            Assert.Equal(fechaFinPrueba, capturada.FechaFinPrueba);
            Assert.Equal(2, capturada.IdPlan);
            Assert.True(capturada.Activo);
            Assert.Equal("Admin Nuevo", nombreCapturado);
            Assert.Equal("admin@nueva.com", emailCapturado);
            Assert.Equal("Password123", passwordCapturado);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_RetornaBadRequestConMensaje()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreateLicenseWithAdminAsync(
                    It.IsAny<Licencia>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(OperationResult<Licencia>.Failure("Plan inactivo", "VALIDATION_ERROR"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new LicenciaVM
            {
                RazonSocial = "Empresa",
                Usuario = new UsuarioVM
                {
                    Nombre = "Admin",
                    Email = "admin@test.local",
                    Password = "Password123"
                }
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Plan inactivo", response.Message);
        }

        [Fact]
        public async Task Create_UsuarioNulo_RetornaBadRequestSinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new LicenciaVM
            {
                RazonSocial = "Empresa",
                Usuario = null
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Los datos del usuario administrador son obligatorios", response.Message);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_RequestNuloYUsuarioIncompleto_RetornaBadRequestValidacion()
        {
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            var nulo = await controller.Create(null!);
            var badNulo = Assert.IsType<BadRequestObjectResult>(nulo);
            var responseNulo = Assert.IsType<GenericResponse<LicenciaVM>>(badNulo.Value);
            Assert.False(responseNulo.Success);
            Assert.Equal("Los datos de la licencia son obligatorios", responseNulo.Message);

            var incompleto = await controller.Create(new LicenciaVM
            {
                RazonSocial = "Empresa",
                Usuario = new UsuarioVM { Nombre = "", Email = "admin@test.local", Password = "Password123" }
            });
            var badIncompleto = Assert.IsType<BadRequestObjectResult>(incompleto);
            var responseIncompleto = Assert.IsType<GenericResponse<LicenciaVM>>(badIncompleto.Value);
            Assert.False(responseIncompleto.Success);
            Assert.Equal("Nombre, email y contraseña del administrador son obligatorios", responseIncompleto.Message);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetLicenciaById_NoEncontrada_RetornaNotFoundConMensaje()
        {
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND"));
            var controller = CrearController(service.Object);

            var result = await controller.GetLicenciaById(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró la licencia", response.Message);
        }

        [Fact]
        public async Task GetLicenciaById_ErrorFuncional_RetornaBadRequest()
        {
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Licencia>.Failure("Error de licencia", "DATABASE_ERROR"));
            var controller = CrearController(service.Object);

            var result = await controller.GetLicenciaById(99);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de licencia", response.Message);
        }

        [Fact]
        public async Task Create_ExcepcionDelServicio_RetornaBadRequestSinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreateLicenseWithAdminAsync(
                    It.IsAny<Licencia>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new LicenciaVM
            {
                RazonSocial = "Empresa",
                Usuario = new UsuarioVM
                {
                    Nombre = "Admin",
                    Email = "admin@test.local",
                    Password = "Password123"
                }
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error inesperado", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task CreatePagoLicencia_SuperAdmin_ExitoYFallo_RetornaJson()
        {
            // Arrange exito
            PagoLicencia? capturado = null;
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .Callback<PagoLicencia>(p => capturado = p)
                .ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearController(serviceOk.Object);
            var fecha = TimeHelper.GetArgentinaTime();

            // Act exito
            var okResult = await controllerOk.CreatePagoLicencia(new PagoLicenciaVM
            {
                IdLicencia = 2,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 1500m,
                Fecha = fecha
            });

            // Assert exito
            var okJson = Assert.IsType<JsonResult>(okResult);
            var (okSuccess, okMessage) = LeerRespuestaJson(okJson);
            Assert.True(okSuccess);
            Assert.Equal("Pago agregado correctamente", okMessage);
            Assert.NotNull(capturado);
            Assert.Equal(2, capturado!.IdLicencia);
            Assert.Equal(1500m, capturado.Precio);
            Assert.Equal(fecha, capturado.Fecha);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .ReturnsAsync(OperationResult.Failure("No se pudo registrar", "DATABASE_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.CreatePagoLicencia(new PagoLicenciaVM());

            // Assert fallo
            var failJson = Assert.IsType<JsonResult>(failResult);
            var (failSuccess, failMessage) = LeerRespuestaJson(failJson);
            Assert.False(failSuccess);
            Assert.Equal("No se pudo registrar", failMessage);
        }

        [Fact]
        public async Task CreatePagoLicencia_ExcepcionInesperada_RetornaJsonDeError()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreatePagoLicencia(new PagoLicenciaVM());

            // Assert
            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerRespuestaJson(json);
            Assert.False(success);
            Assert.Equal("Ha ocurrido un error al registrar el pago.", message);
            Assert.DoesNotContain("detalle interno", message);
        }

        [Fact]
        public async Task DeletePagoLicencia_SuperAdmin_ExitoYFallo_RetornaJson()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.DeletePagoLicencia(7)).ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.DeletePagoLicencia(7);

            // Assert exito
            var okJson = Assert.IsType<JsonResult>(okResult);
            var (okSuccess, okMessage) = LeerRespuestaJson(okJson);
            Assert.True(okSuccess);
            Assert.Equal("Pago eliminado correctamente", okMessage);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.DeletePagoLicencia(7))
                .ReturnsAsync(OperationResult.Failure("El pago no existe.", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.DeletePagoLicencia(7);

            // Assert fallo
            var failJson = Assert.IsType<JsonResult>(failResult);
            var (failSuccess, failMessage) = LeerRespuestaJson(failJson);
            Assert.False(failSuccess);
            Assert.Equal("El pago no existe.", failMessage);
        }

        [Fact]
        public async Task DeletePagoLicencia_ExcepcionInesperada_RetornaJsonDeError()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.DeletePagoLicencia(7))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.DeletePagoLicencia(7);

            // Assert
            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerRespuestaJson(json);
            Assert.False(success);
            Assert.Equal("Ha ocurrido un error al eliminar el pago.", message);
            Assert.DoesNotContain("detalle interno", message);
        }
    }
}
