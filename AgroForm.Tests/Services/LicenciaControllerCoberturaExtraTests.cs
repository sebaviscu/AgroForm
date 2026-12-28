using System.Security.Claims;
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
    public class LicenciaControllerCoberturaExtraTests
    {
        private static LicenciaController CrearController(
            ILicenciaService service,
            Roles rol = Roles.SuperAdmin,
            bool autenticado = true,
            ILogger<LicenciaController>? logger = null)
        {
            var controller = new LicenciaController(
                logger ?? Mock.Of<ILogger<LicenciaController>>(),
                service);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "super"),
                new("Licencia", "1")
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
                    ControllerName = nameof(LicenciaController),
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

        private static Licencia LicenciaEjemplo(int id = 1) => new()
        {
            Id = id,
            RazonSocial = "Empresa Test",
            NombreContacto = "Contacto",
            Activo = true
        };

        [Fact]
        public async Task GetAllDataTable_ExitoYFallo_RetornaJsonOBadRequest()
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
            Assert.Equal("Empresa Test", data[0].RazonSocial);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.Failure("Error licencias", "DATABASE_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAllDataTable();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            Assert.Equal("Error licencias", bad.Value);
        }

        [Fact]
        public async Task GetAll_ExitoYFallo_MapeaListaODevuelveError()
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
            Assert.Equal("Datos obtenidos correctamente", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Licencia>>.Failure("Sin acceso", "FORBIDDEN"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAll();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Sin acceso", failResponse.Message);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitoYFallo_MapeaListaODevuelveError()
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
            Assert.Equal("Empresa Test", response.ListObject![0].RazonSocial);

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
        public async Task GetById_ExitoYNoEncontrada_RetornaOkONotFound()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.GetByIdAsync(3))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(LicenciaEjemplo(3)));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetById(3);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(3, response.Object!.Id);
            Assert.Equal("Registro encontrado", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.GetByIdAsync(3))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetById(3);

            // Assert fallo
            var notFound = Assert.IsType<NotFoundObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(notFound.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No se encontró la licencia", failResponse.Message);
        }

        [Fact]
        public async Task Create_ExitoYFallo_UsaBaseYRetornaRespuestaMapeada()
        {
            // Arrange exito
            Licencia? capturada = null;
            int? idRecibido = null;
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.CreateAsync(It.IsAny<Licencia>()))
                .Callback<Licencia>(l =>
                {
                    capturada = l;
                    idRecibido = l.Id;
                })
                .ReturnsAsync((Licencia l) =>
                {
                    l.Id = 10;
                    return OperationResult<Licencia>.SuccessResult(l);
                });
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.Create(new LicenciaVM
            {
                Id = 99,
                RazonSocial = "Nueva",
                Activo = true,
                IdPlan = 2
            });

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(10, response.Object!.Id);
            Assert.Equal("Nueva", response.Object.RazonSocial);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(capturada);
            Assert.Equal(0, idRecibido);
            Assert.Equal("Nueva", capturada!.RazonSocial);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.CreateAsync(It.IsAny<Licencia>()))
                .ReturnsAsync(OperationResult<Licencia>.Failure("El plan no existe", "VALIDATION_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.Create(new LicenciaVM { RazonSocial = "Mala" });

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("El plan no existe", failResponse.Message);
        }

        [Fact]
        public async Task Update_ExitoYFallo_MapeaYDevuelveError()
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
                Id = 3,
                RazonSocial = "Editada",
                Activo = true
            });

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturada);
            Assert.Equal(3, capturada!.Id);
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
        public async Task Delete_ExitoYFallo_RetornaOkOBadRequest()
        {
            // Arrange exito
            var serviceOk = new Mock<ILicenciaService>();
            serviceOk.Setup(s => s.DeleteAsync(3)).ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.Delete(3);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);

            // Arrange fallo
            var serviceFail = new Mock<ILicenciaService>();
            serviceFail.Setup(s => s.DeleteAsync(3))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.Delete(3);

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("No existe", failResponse.Message);
        }

        [Fact]
        public async Task CreateWithAdmin_UsuarioNulo_RetornaBadRequest()
        {
            // Arrange
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreateWithAdmin(new LicenciaConUsuarioVM
            {
                RazonSocial = "Nueva",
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
        public async Task CreateWithAdmin_RequestNulo_RetornaBadRequest()
        {
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            var result = await controller.CreateWithAdmin(null!);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Los datos de la licencia son obligatorios", response.Message);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CreateWithAdmin_DatosObligatoriosFaltantes_RetornaBadRequest()
        {
            // Arrange
            var casos = new[]
            {
                new UsuarioCreacionVM { Nombre = null, Email = "admin@test.local", Password = "Password123", RepetirPassword = "Password123" },
                new UsuarioCreacionVM { Nombre = "Admin", Email = null, Password = "Password123", RepetirPassword = "Password123" },
                new UsuarioCreacionVM { Nombre = "Admin", Email = "admin@test.local", Password = null, RepetirPassword = null }
            };

            foreach (var usuario in casos)
            {
                var service = new Mock<ILicenciaService>(MockBehavior.Strict);
                var controller = CrearController(service.Object);

                // Act
                var result = await controller.CreateWithAdmin(new LicenciaConUsuarioVM
                {
                    RazonSocial = "Nueva",
                    Usuario = usuario
                });

                // Assert
                var bad = Assert.IsType<BadRequestObjectResult>(result);
                var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
                Assert.False(response.Success);
                Assert.Equal("Nombre, email y contraseña del administrador son obligatorios", response.Message);
                service.VerifyNoOtherCalls();
            }
        }

        [Fact]
        public async Task CreateWithAdmin_PasswordsNoCoinciden_RetornaBadRequest()
        {
            // Arrange
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreateWithAdmin(new LicenciaConUsuarioVM
            {
                RazonSocial = "Nueva",
                Usuario = new UsuarioCreacionVM
                {
                    Nombre = "Admin",
                    Email = "admin@test.local",
                    Password = "Password123",
                    RepetirPassword = "Password456"
                }
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Las contraseñas no coinciden", response.Message);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CreateWithAdmin_Exito_MapeaYFuerzaActivoYRetornaLicencia()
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
                    l.Id = 20;
                    return OperationResult<Licencia>.SuccessResult(l);
                });

            var controller = CrearController(service.Object);
            var fechaFinPrueba = new DateTime(2027, 1, 31);
            var request = new LicenciaConUsuarioVM
            {
                RazonSocial = "Nueva Empresa",
                NombreContacto = "Contacto",
                NumeroContacto = "3410000000",
                TipoLicencia = TipoLicenciaEnum.Premium,
                EsPrueba = true,
                FechaFinPrueba = fechaFinPrueba,
                IdPlan = 5,
                Activo = false,
                Usuario = new UsuarioCreacionVM
                {
                    Nombre = "Admin Nuevo",
                    Email = "admin@nueva.com",
                    Password = "Password123",
                    RepetirPassword = "Password123"
                }
            };

            // Act
            var result = await controller.CreateWithAdmin(request);

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(20, response.Object!.Id);
            Assert.Equal("Nueva Empresa", response.Object.RazonSocial);
            Assert.Equal("Licencia y usuario administrador creados correctamente", response.Message);

            Assert.NotNull(capturada);
            Assert.Equal("Nueva Empresa", capturada!.RazonSocial);
            Assert.Equal("Contacto", capturada.NombreContacto);
            Assert.Equal("3410000000", capturada.NumeroContacto);
            Assert.Equal(TipoLicenciaEnum.Premium, capturada.TipoLicencia);
            Assert.True(capturada.EsPrueba);
            Assert.Equal(fechaFinPrueba, capturada.FechaFinPrueba);
            Assert.Equal(5, capturada.IdPlan);
            Assert.True(capturada.Activo);
            Assert.Equal("Admin Nuevo", nombreCapturado);
            Assert.Equal("admin@nueva.com", emailCapturado);
            Assert.Equal("Password123", passwordCapturado);
        }

        [Fact]
        public async Task CreateWithAdmin_CuandoServicioFalla_RetornaBadRequestConMensaje()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreateLicenseWithAdminAsync(
                    It.IsAny<Licencia>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(OperationResult<Licencia>.Failure(
                    "El email del administrador ya está en uso.", "EMAIL_ALREADY_EXISTS"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreateWithAdmin(new LicenciaConUsuarioVM
            {
                RazonSocial = "Nueva",
                Usuario = new UsuarioCreacionVM
                {
                    Nombre = "Admin",
                    Email = "dup@test.local",
                    Password = "Password123",
                    RepetirPassword = "Password123"
                }
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El email del administrador ya está en uso.", response.Message);
        }

        [Fact]
        public async Task CreateWithAdmin_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreateLicenseWithAdminAsync(
                    It.IsAny<Licencia>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreateWithAdmin(new LicenciaConUsuarioVM
            {
                RazonSocial = "Nueva",
                Usuario = new UsuarioCreacionVM
                {
                    Nombre = "Admin",
                    Email = "admin@test.local",
                    Password = "Password123",
                    RepetirPassword = "Password123"
                }
            });

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al crear licencia con administrador", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task CreatePagoLicencia_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.CreatePagoLicencia(new PagoLicenciaVM
            {
                IdLicencia = 1,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            });

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al agregar pago de licencia", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task DeletePagoLicencia_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.DeletePagoLicencia(7))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.DeletePagoLicencia(7);

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al eliminar pago de licencia", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetByIdWithPagos_Exito_MapeaLicenciaConPagos()
        {
            // Arrange
            var licencia = LicenciaEjemplo(5);
            licencia.PagoLicencias = new List<PagoLicencia>
            {
                new()
                {
                    Id = 1,
                    IdLicencia = 5,
                    TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                    Precio = 29900m,
                    Fecha = TimeHelper.GetArgentinaTime()
                }
            };
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetByIdWithPagos(5);

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Empresa Test", response.Object.RazonSocial);
            Assert.Equal("Licencia encontrada con pagos", response.Message);
            Assert.NotNull(response.Object.PagoLicencias);
            var pago = Assert.Single(response.Object.PagoLicencias!);
            Assert.Equal(29900m, pago.Precio);
            Assert.Equal(TipoPagoLicenciaEnum.Mantenimiento, pago.TipoPagoLicencia);
        }

        [Fact]
        public async Task GetByIdWithPagos_NoEncontrada_RetornaNotFound()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetByIdWithPagos(99);

            // Assert
            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró la licencia", response.Message);
        }

        [Fact]
        public async Task GetByIdWithPagos_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var service = new Mock<ILicenciaService>();
            service.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetByIdWithPagos(5);

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener licencia con pagos", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetByIdWithPagos_ConOperador_LanzaAccessViolationException()
        {
            // Arrange
            var service = new Mock<ILicenciaService>(MockBehavior.Strict);
            var controller = CrearController(service.Object, rol: Roles.Operador);

            // Act & Assert
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetByIdWithPagos(5));
            service.VerifyNoOtherCalls();
        }
    }
}
