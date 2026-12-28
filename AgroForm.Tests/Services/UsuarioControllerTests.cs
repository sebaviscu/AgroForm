using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class UsuarioControllerTests
    {
        private static UsuarioController CrearController(
            IUsuarioService service,
            IMonedaService? monedaService = null,
            Roles rol = Roles.Administrador,
            int idUsuario = 7,
            bool autenticado = true,
            IAuthenticationService? authService = null,
            ILogger<UsuarioController>? logger = null)
        {
            var controller = new UsuarioController(
                logger ?? Mock.Of<ILogger<UsuarioController>>(),
                service,
                monedaService ?? new Mock<IMonedaService>().Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, idUsuario.ToString()),
                new(ClaimTypes.Name, "admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", "1")
            };
            if (autenticado)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol).ToString()));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity();

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            };

            if (authService != null)
            {
                var services = new ServiceCollection();
                services.AddSingleton(authService);
                httpContext.RequestServices = services.BuildServiceProvider();
            }

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(UsuarioController),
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

        private static Usuario UsuarioAdmin(int id = 7) => new()
        {
            Id = id,
            IdLicencia = 1,
            Nombre = "Admin",
            Email = "admin@test.local",
            Rol = Roles.Administrador,
            Activo = true,
            IdMonedaReferencia = 1
        };

        [Fact]
        public async Task GetAllDataTable_Exito_RetornaJsonConDatosMapeados()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.SuccessResult(new List<Usuario>
                {
                    new()
                    {
                        Id = 1,
                        IdLicencia = 1,
                        Nombre = "Ana",
                        Email = "ana@test.local",
                        Rol = Roles.Operador,
                        Activo = true
                    }
                }));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetAllDataTable();

            // Assert
            var json = Assert.IsType<JsonResult>(result);
            Assert.True(LeerPropiedadJson<bool>(json, "success"));
            var data = LeerPropiedadJson<List<UsuarioVM>>(json, "data");
            Assert.Single(data);
            Assert.Equal("Ana", data[0].Nombre);
            Assert.Equal("ana@test.local", data[0].Email);
            service.Verify(s => s.GetAllAsync(), Times.Once);
        }

        [Fact]
        public async Task GetAllDataTable_CuandoServicioFalla_RetornaBadRequestConMensaje()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.Failure("Error de lectura", "DATABASE_ERROR"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetAllDataTable();

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error de lectura", bad.Value);
        }

        [Fact]
        public async Task GetAll_Exito_RetornaListaMapeadaEnGenericResponse()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.SuccessResult(new List<Usuario>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Uno", Email = "uno@test.local", Rol = Roles.Operador, Activo = true },
                    new() { Id = 2, IdLicencia = 1, Nombre = "Dos", Email = "dos@test.local", Rol = Roles.Lectura, Activo = true }
                }));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetAll();

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Uno", response.ListObject[0].Nombre);
        }

        [Fact]
        public async Task GetAll_CuandoServicioFalla_RetornaBadRequestEnGenericResponse()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.Failure("No se pudieron leer", "DATABASE_ERROR"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetAll();

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudieron leer", response.Message);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitoYFallo_MapeaListaYDevuelveError()
        {
            // Arrange exito
            var serviceOk = new Mock<IUsuarioService>();
            serviceOk.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.SuccessResult(new List<Usuario>
                {
                    new() { Id = 5, IdLicencia = 1, Nombre = "Detalle", Email = "detalle@test.local", Rol = Roles.Administrador, Activo = true }
                }));
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.GetAllWithDetailsAsync();

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var okResponse = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(okResponse.Success);
            Assert.Single(okResponse.ListObject!);
            Assert.Equal("Detalle", okResponse.ListObject![0].Nombre);

            // Arrange fallo
            var serviceFail = new Mock<IUsuarioService>();
            serviceFail.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Usuario>>.Failure("Fallo detalle", "DATABASE_ERROR"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.GetAllWithDetailsAsync();

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("Fallo detalle", failResponse.Message);
        }

        [Fact]
        public async Task GetById_Exito_RetornaUsuarioMapeado()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 5,
                    IdLicencia = 1,
                    Nombre = "Cinco",
                    Email = "cinco@test.local",
                    Rol = Roles.Operador,
                    Activo = true
                }));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetById(5);

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Cinco", response.Object.Nombre);
            Assert.Equal("Registro encontrado", response.Message);
        }

        [Fact]
        public async Task GetById_CuandoNoExiste_RetornaNotFoundConMensaje()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.GetByIdAsync(999))
                .ReturnsAsync(OperationResult<Usuario>.Failure("No se encontró el registro", "NOT_FOUND"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.GetById(999);

            // Assert
            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        [Fact]
        public async Task GetAll_SinAutenticacion_LanzaUnauthorizedAccessException()
        {
            // Arrange
            var service = new Mock<IUsuarioService>(MockBehavior.Strict);
            var controller = CrearController(service.Object, autenticado: false);

            // Act & Assert
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.GetAll());
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_PasswordVaciaOMenorAlMinimo_RetornaBadRequestSinLlamarAlServicio()
        {
            // Arrange
            var passwordInvalidas = new[] { null, "", "   ", "1234567" };

            foreach (var password in passwordInvalidas)
            {
                var service = new Mock<IUsuarioService>(MockBehavior.Strict);
                var controller = CrearController(service.Object);

                // Act
                var result = await controller.Create(new UsuarioVM
                {
                    Nombre = "Nuevo",
                    Email = "nuevo@test.local",
                    Rol = Roles.Operador,
                    Password = password
                });

                // Assert
                var bad = Assert.IsType<BadRequestObjectResult>(result);
                var response = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
                Assert.False(response.Success);
                Assert.Contains("al menos 8 caracteres", response.Message);
                service.VerifyNoOtherCalls();
            }
        }

        [Fact]
        public async Task Create_PasswordExcedeMaximo_RetornaBadRequestConMensajeDeLongitud()
        {
            // Arrange
            var service = new Mock<IUsuarioService>(MockBehavior.Strict);
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new UsuarioVM
            {
                Nombre = "Nuevo",
                Email = "nuevo@test.local",
                Rol = Roles.Operador,
                Password = new string('a', UsuarioService.MaxPasswordLength + 1)
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains(UsuarioService.MaxPasswordLength.ToString(), response.Message);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_Exito_HasheaPasswordDescartaTenantYAuditoriaYRetornaOk()
        {
            // Arrange
            Usuario? capturado = null;
            int? idRecibido = null;
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.CreateAsync(It.IsAny<Usuario>()))
                .ReturnsAsync((Usuario u) =>
                {
                    capturado = u;
                    idRecibido = u.Id;
                    u.Id = 10;
                    return OperationResult<Usuario>.SuccessResult(u);
                });
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new UsuarioVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Nuevo",
                Email = "nuevo@test.local",
                Rol = Roles.Operador,
                Activo = true,
                Password = "Password123",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            });

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(10, response.Object!.Id);
            Assert.Equal("Nuevo", response.Object.Nombre);
            Assert.Equal("Registro creado correctamente", response.Message);

            Assert.NotNull(capturado);
            Assert.Equal(0, idRecibido);
            Assert.Null(capturado!.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            Assert.False(string.IsNullOrEmpty(capturado.PasswordHash));
            Assert.NotEqual("Password123", capturado.PasswordHash);
            Assert.Empty(capturado.PasswordSalt);
            service.Verify(s => s.CreateAsync(It.IsAny<Usuario>()), Times.Once);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_RetornaBadRequestConMensaje()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.CreateAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult<Usuario>.Failure("El email ingresado, ya existe"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Create(new UsuarioVM
            {
                Nombre = "Duplicado",
                Email = "dup@test.local",
                Rol = Roles.Operador,
                Password = "Password123"
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El email ingresado, ya existe", response.Message);
        }

        [Fact]
        public async Task Update_Exito_DescartaTenantYAuditoriaYRetornaOk()
        {
            // Arrange
            Usuario? capturado = null;
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.UpdateAsync(It.IsAny<Usuario>()))
                .Callback<Usuario>(u => capturado = u)
                .ReturnsAsync((Usuario u) => OperationResult<Usuario>.SuccessResult(u));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Update(new UsuarioVM
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Editado",
                Email = "editado@test.local",
                Rol = Roles.Operador,
                Activo = true,
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante"
            });

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Editado", capturado.Nombre);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_RetornaBadRequestConMensaje()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.UpdateAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult<Usuario>.Failure("No se encontró el registro", "NOT_FOUND"));
            var controller = CrearController(service.Object);

            // Act
            var result = await controller.Update(new UsuarioVM
            {
                Id = 99,
                Nombre = "Inexistente",
                Email = "no@test.local",
                Rol = Roles.Operador
            });

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        [Fact]
        public async Task Delete_ExitoYFallo_RetornaOkOBadRequest()
        {
            // Arrange exito
            var serviceOk = new Mock<IUsuarioService>();
            serviceOk.Setup(s => s.DeleteAsync(5)).ReturnsAsync(OperationResult.SuccessResult());
            var controllerOk = CrearController(serviceOk.Object);

            // Act exito
            var okResult = await controllerOk.Delete(5);

            // Assert exito
            var ok = Assert.IsType<OkObjectResult>(okResult);
            var okResponse = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(okResponse.Success);
            Assert.Equal("Registro eliminado correctamente", okResponse.Message);

            // Arrange fallo
            var serviceFail = new Mock<IUsuarioService>();
            serviceFail.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("El registro no existe", "NOT_FOUND"));
            var controllerFail = CrearController(serviceFail.Object);

            // Act fallo
            var failResult = await controllerFail.Delete(5);

            // Assert fallo
            var bad = Assert.IsType<BadRequestObjectResult>(failResult);
            var failResponse = Assert.IsType<GenericResponse<UsuarioVM>>(bad.Value);
            Assert.False(failResponse.Success);
            Assert.Equal("El registro no existe", failResponse.Message);
        }

        [Fact]
        public void Index_Administrador_RetornaVista()
        {
            // Arrange
            var controller = CrearController(new Mock<IUsuarioService>().Object);

            // Act
            var result = controller.Index();

            // Assert
            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task AsignarClienteAsesor_SuperAdmin_PermiteAsignarYDevuelveUsuarioMapeado()
        {
            // Arrange
            var service = new Mock<IUsuarioService>();
            service.Setup(s => s.AsignarClienteAsesorAsync(5, 10))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 5,
                    IdLicencia = 1,
                    Nombre = "Productor",
                    Email = "prod@test.local",
                    Rol = Roles.Productor,
                    Activo = true,
                    IdClienteAsesor = 10
                }));
            var controller = CrearController(service.Object, rol: Roles.SuperAdmin);

            // Act
            var result = await controller.AsignarClienteAsesor(new AsignarClienteAsesorRequest
            {
                IdUsuario = 5,
                IdClienteAsesor = 10
            });

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal(10, response.Object.IdClienteAsesor);
            Assert.Equal("Cliente del asesor asignado correctamente.", response.Message);
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_Exito_ActualizaUsuarioEmiteClaimsYRetornaOk()
        {
            // Arrange
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 1, Codigo = "ARS", Nombre = "Peso" },
                    new() { Id = 2, Codigo = "USD", Nombre = "Dólar" }
                }));

            Usuario? actualizado = null;
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioAdmin()));
            usuarioService.Setup(s => s.UpdateAsync(It.IsAny<Usuario>()))
                .Callback<Usuario>(u => actualizado = u)
                .ReturnsAsync((Usuario u) => OperationResult<Usuario>.SuccessResult(u));

            ClaimsPrincipal? principalReemitido = null;
            AuthenticationProperties? propiedades = null;
            var authService = new Mock<IAuthenticationService>();
            authService.Setup(a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string?>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties?>()))
                .Callback<HttpContext, string?, ClaimsPrincipal, AuthenticationProperties?>((_, _, p, props) =>
                {
                    principalReemitido = p;
                    propiedades = props;
                })
                .Returns(Task.CompletedTask);

            var controller = CrearController(
                usuarioService.Object,
                monedaService.Object,
                rol: Roles.Administrador,
                idUsuario: 7,
                authService: authService.Object);
            controller.HttpContext.Request.Headers["Cookie"] = "AgroFormAuth=cookie-test";

            // Act
            var result = await controller.ActualizarMonedaReferencia(2);

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Configuración de moneda actualizada correctamente", response.Message);

            Assert.NotNull(actualizado);
            Assert.Equal(2, actualizado!.IdMonedaReferencia);
            usuarioService.Verify(s => s.GetByIdAsync(7), Times.Once);
            usuarioService.Verify(s => s.UpdateAsync(It.IsAny<Usuario>()), Times.Once);

            Assert.NotNull(principalReemitido);
            Assert.NotNull(propiedades);
            Assert.Equal("2", principalReemitido!.FindFirst("Moneda")!.Value);
            Assert.Equal("2", principalReemitido.FindFirst("IdMonedaReferencia")!.Value);
            Assert.Single(principalReemitido.FindAll("Moneda"));
            Assert.Equal("2", controller.HttpContext.User.FindFirst("Moneda")!.Value);
            authService.Verify(a => a.SignInAsync(
                controller.HttpContext,
                "AgroFormAuth",
                It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()), Times.Once);
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_MonedaInexistenteOServicioFalla_RetornaBadRequest()
        {
            // Arrange: servicio de monedas falla
            var monedaFall = new Mock<IMonedaService>();
            monedaFall.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.Failure("caída", "DATABASE_ERROR"));
            var usuarioStrict = new Mock<IUsuarioService>(MockBehavior.Strict);
            var controllerFall = CrearController(usuarioStrict.Object, monedaFall.Object);

            // Act
            var fallResult = await controllerFall.ActualizarMonedaReferencia(2);

            // Assert
            var badFall = Assert.IsType<BadRequestObjectResult>(fallResult);
            var fallResponse = Assert.IsType<GenericResponse<object>>(badFall.Value);
            Assert.False(fallResponse.Success);
            Assert.Equal("No se pudieron obtener las monedas", fallResponse.Message);

            // Arrange: moneda no está en la lista
            var monedaSinId = new Mock<IMonedaService>();
            monedaSinId.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 1, Codigo = "ARS", Nombre = "Peso" }
                }));
            var controllerSinId = CrearController(usuarioStrict.Object, monedaSinId.Object);

            // Act
            var sinIdResult = await controllerSinId.ActualizarMonedaReferencia(99);

            // Assert
            var badSinId = Assert.IsType<BadRequestObjectResult>(sinIdResult);
            var sinIdResponse = Assert.IsType<GenericResponse<object>>(badSinId.Value);
            Assert.False(sinIdResponse.Success);
            Assert.Equal("La moneda especificada no existe", sinIdResponse.Message);
            usuarioStrict.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_UsuarioNoEncontrado_RetornaNotFound()
        {
            // Arrange
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 2, Codigo = "USD", Nombre = "Dólar" }
                }));
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.Failure("No se encontró el registro", "NOT_FOUND"));
            var controller = CrearController(usuarioService.Object, monedaService.Object, idUsuario: 7);

            // Act
            var result = await controller.ActualizarMonedaReferencia(2);

            // Assert
            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Usuario no encontrado", response.Message);
            usuarioService.Verify(s => s.UpdateAsync(It.IsAny<Usuario>()), Times.Never);
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_CuandoUpdateFalla_RetornaBadRequestConDetalle()
        {
            // Arrange
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 2, Codigo = "USD", Nombre = "Dólar" }
                }));
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioAdmin()));
            usuarioService.Setup(s => s.UpdateAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult<Usuario>.Failure("fuera de plan", "VALIDATION_ERROR"));
            var controller = CrearController(usuarioService.Object, monedaService.Object, idUsuario: 7);

            // Act
            var result = await controller.ActualizarMonedaReferencia(2);

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al actualizar configuración: fuera de plan", response.Message);
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_ConRolNoAutorizado_LanzaAccessViolationException()
        {
            // Arrange
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 2, Codigo = "USD", Nombre = "Dólar" }
                }));
            var usuarioService = new Mock<IUsuarioService>(MockBehavior.Strict);
            var controller = CrearController(usuarioService.Object, monedaService.Object, rol: Roles.Operador);

            // Act & Assert
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.ActualizarMonedaReferencia(2));
            usuarioService.VerifyNoOtherCalls();
            monedaService.Verify(m => m.GetAllAsync(), Times.Never);
        }

        [Fact]
        public async Task ActualizarMonedaReferencia_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(new Mock<IUsuarioService>().Object, monedaService.Object);

            // Act
            var result = await controller.ActualizarMonedaReferencia(2);

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error interno del servidor", response.Message);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task GetConfiguracionMoneda_Exito_MapeaUsuarioYMonedas(Roles rol)
        {
            // Arrange
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioAdmin()));
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>
                {
                    new() { Id = 1, Codigo = "ARS", Nombre = "Peso Argentino", Simbolo = "$" },
                    new() { Id = 2, Codigo = "USD", Nombre = "Dólar Estadounidense", Simbolo = "U$S" }
                }));
            var controller = CrearController(usuarioService.Object, monedaService.Object, rol: rol, idUsuario: 7);

            // Act
            var result = await controller.GetConfiguracionMoneda();

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfiguracionMonedaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Configuración obtenida correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(1, response.Object!.IdMonedaReferencia);
            Assert.Equal(2, response.Object.MonedasDisponibles.Count);
            Assert.Contains(response.Object.MonedasDisponibles, m => m.Codigo == "USD");
        }

        [Fact]
        public async Task GetConfiguracionMoneda_SinMonedaReferencia_UsaCero()
        {
            // Arrange
            var usuario = UsuarioAdmin();
            usuario.IdMonedaReferencia = null;
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(usuario));
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.SuccessResult(new List<Moneda>()));
            var controller = CrearController(usuarioService.Object, monedaService.Object, idUsuario: 7);

            // Act
            var result = await controller.GetConfiguracionMoneda();

            // Assert
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfiguracionMonedaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(0, response.Object!.IdMonedaReferencia);
            Assert.Empty(response.Object.MonedasDisponibles);
        }

        [Fact]
        public async Task GetConfiguracionMoneda_UsuarioNoEncontrado_RetornaNotFound()
        {
            // Arrange
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.Failure("No encontrado", "NOT_FOUND"));
            var monedaService = new Mock<IMonedaService>(MockBehavior.Strict);
            var controller = CrearController(usuarioService.Object, monedaService.Object, idUsuario: 7);

            // Act
            var result = await controller.GetConfiguracionMoneda();

            // Assert
            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfiguracionMonedaVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Usuario no encontrado", response.Message);
            monedaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetConfiguracionMoneda_CuandoMonedasFallan_RetornaBadRequest()
        {
            // Arrange
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(UsuarioAdmin()));
            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(m => m.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Moneda>>.Failure("caída", "DATABASE_ERROR"));
            var controller = CrearController(usuarioService.Object, monedaService.Object, idUsuario: 7);

            // Act
            var result = await controller.GetConfiguracionMoneda();

            // Assert
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfiguracionMonedaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener las monedas disponibles", response.Message);
        }

        [Fact]
        public async Task GetConfiguracionMoneda_ExcepcionInesperada_Retorna500SinDetalle()
        {
            // Arrange
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(7))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearController(usuarioService.Object, idUsuario: 7);

            // Act
            var result = await controller.GetConfiguracionMoneda();

            // Assert
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var response = Assert.IsType<GenericResponse<ConfiguracionMonedaVM>>(obj.Value);
            Assert.False(response.Success);
            Assert.Equal("Error interno del servidor", response.Message);
        }

        [Fact]
        public async Task GetConfiguracionMoneda_RolNoAutorizado_LanzaAccessViolationException()
        {
            // Arrange
            var usuarioService = new Mock<IUsuarioService>(MockBehavior.Strict);
            var controller = CrearController(usuarioService.Object, rol: Roles.Contador);

            // Act & Assert
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetConfiguracionMoneda());
            usuarioService.VerifyNoOtherCalls();
        }
    }
}
