using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CultivoControllerTests
    {
        private readonly Mock<ICultivoService> _service = new();

        private CultivoController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null,
            string? licenciaClaim = "1")
        {
            var controller = new CultivoController(
                Mock.Of<ILogger<CultivoController>>(),
                _service.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (licenciaClaim != null)
                    claims.Add(new Claim("Licencia", licenciaClaim));
                if (rolClaim != null)
                    claims.Add(new Claim(ClaimTypes.Role, rolClaim));
                else if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(CultivoController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static Cultivo CrearCultivo(
            int id = 1,
            string nombre = "Trigo",
            int? orden = 1,
            int? idLicencia = 1)
            => new()
            {
                Id = id,
                Nombre = nombre,
                Descripcion = "Descripción",
                Orden = orden,
                Color = "#FFFFFF",
                Activo = true,
                IdLicencia = idLicencia
            };

        private static (bool Success, string? Message) LeerJsonSimple(JsonResult result)
        {
            var json = JsonSerializer.Serialize(result.Value);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return (
                root.GetProperty("success").GetBoolean(),
                root.TryGetProperty("message", out var message) ? message.GetString() : null);
        }

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(CultivoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();

            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        // ============================================================
        // GetAll / GetAllDataTable / GetAllWithDetailsAsync / GetById
        // ============================================================

        [Fact]
        public async Task GetAll_ConAdministrador_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    CrearCultivo(1, "Trigo", 1, 1),
                    CrearCultivo(2, "Soja Global", 2, null)
                }));

            var result = await CrearController().GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Trigo", response.ListObject[0].Nombre);
            Assert.Equal(1, response.ListObject[0].Orden);
            Assert.Equal("#FFFFFF", response.ListObject[0].Color);
            Assert.Equal(1, response.ListObject[0].IdLicencia);
            Assert.Null(response.ListObject[1].IdLicencia);
            Assert.Equal("Soja Global", response.ListObject[1].Nombre);
        }

        [Fact]
        public async Task GetAll_ConOperador_EsPermitido()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>()));

            var result = await CrearController(rol: Roles.Operador).GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
            _service.Verify(s => s.GetAllAsync(), Times.Once);
        }

        [Fact]
        public async Task GetAll_SinRolValido_LanzaAccessViolation()
        {
            var controller = CrearController(rol: null, rolClaim: "99");

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAll());
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetAll_SinAutenticacion_LanzaUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.GetAll());
            _service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("NOT_FOUND")]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("PLAN_LIMIT")]
        [InlineData("DATABASE_ERROR")]
        public async Task GetAll_CuandoServicioFalla_DevuelveBadRequestConMensaje(string errorCode)
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Error de lectura", errorCode));

            var result = await CrearController().GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de lectura", response.Message);
        }

        [Fact]
        public async Task GetAllDataTable_Exitoso_DevuelveJsonConData()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    CrearCultivo(1, "Trigo")
                }));

            var result = await CrearController().GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            var serialized = JsonSerializer.Serialize(json.Value);
            using var doc = JsonDocument.Parse(serialized);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(1, doc.RootElement.GetProperty("data").GetArrayLength());
        }

        [Fact]
        public async Task GetAllDataTable_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Sin cultivos", "DATABASE_ERROR"));

            var result = await CrearController().GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Sin cultivos", bad.Value);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitosoYFalla()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    CrearCultivo(3, "Maíz")
                }));

            var ok = Assert.IsType<OkObjectResult>(await CrearController().GetAllWithDetailsAsync());
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("Maíz", response.ListObject![0].Nombre);

            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("No se pudo", "DATABASE_ERROR"));

            var bad = Assert.IsType<BadRequestObjectResult>(await CrearController().GetAllWithDetailsAsync());
            Assert.Equal("No se pudo", ((GenericResponse<CultivoVM>)bad.Value!).Message);
        }

        [Fact]
        public async Task GetById_Existente_DevuelveOkConMapeo()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(CrearCultivo(1, "Trigo", 3, null)));

            var result = await CrearController().GetById(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro encontrado", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Trigo", response.Object.Nombre);
            Assert.Equal(3, response.Object.Orden);
            Assert.Null(response.Object.IdLicencia);
        }

        [Fact]
        public async Task GetById_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No se encontró el registro", "NOT_FOUND"));

            var result = await CrearController().GetById(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        // ============================================================
        // Create / Update / Delete
        // ============================================================

        [Fact]
        public async Task Create_ComoAdministrador_MapeaDtoYDescartaLicenciaAuditoriaYAnidados()
        {
            Cultivo? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Cultivo>()))
                .Callback<Cultivo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(CrearCultivo(10, "Nuevo", 4, 1)));

            var result = await CrearController().Create(new CultivoVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Nuevo",
                Descripcion = "Descripción nueva",
                Orden = 4,
                Color = "#00FF00",
                Activo = false,
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationUser = "atacante",
                EstadosFenologicos = new List<EstadoFenologicoVM>
                {
                    new()
                    {
                        Id = 55,
                        IdCultivo = 88,
                        Codigo = "E",
                        Nombre = "Emergencia",
                        Activo = true,
                        RegistrationDate = new DateTime(2000, 1, 1),
                        RegistrationUser = "atacante"
                    }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(10, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal("Nuevo", capturado.Nombre);
            Assert.Equal(4, capturado.Orden);
            Assert.Equal("#00FF00", capturado.Color);
            Assert.False(capturado.Activo);

            var estado = Assert.Single(capturado.EstadosFenologicos);
            Assert.Equal(0, estado.Id);
            Assert.Null(estado.RegistrationDate);
            Assert.Null(estado.RegistrationUser);
            Assert.Null(estado.ModificationUser);
            Assert.Equal("E", estado.Codigo);
            Assert.Equal("Emergencia", estado.Nombre);
        }

        [Theory]
        [InlineData("NOT_FOUND")]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("PLAN_LIMIT")]
        [InlineData("DATABASE_ERROR")]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest(string errorCode)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("Fallo al crear", errorCode));

            var result = await CrearController().Create(new CultivoVM { Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Fallo al crear", response.Message);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Create_ConRolAdministrativo_EsPermitido(Roles rol)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(CrearCultivo(1, "Creado")));

            var result = await CrearController(rol: rol).Create(new CultivoVM { Nombre = "Creado" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Creado", response.Object.Nombre);
            _service.Verify(s => s.CreateAsync(It.IsAny<Cultivo>()), Times.Once);
        }

        [Fact]
        public async Task Create_ConOperador_EsRechazadoAntesDelServicio()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CultivoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_SinAutenticacion_LanzaUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => controller.Create(new CultivoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_ComoAdministrador_MapeaDtoYDescartaLicenciaYAuditoria()
        {
            Cultivo? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<Cultivo>()))
                .Callback<Cultivo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(CrearCultivo(5, "Editado", 2, 1)));

            var result = await CrearController().Update(new CultivoVM
            {
                Id = 5,
                IdLicencia = 88,
                Nombre = "Editado",
                Descripcion = "Nueva",
                Orden = 2,
                Color = "#123456",
                Activo = true,
                RegistrationUser = "atacante",
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal("Editado", capturado.Nombre);
            Assert.Equal(2, capturado.Orden);
            Assert.Equal("#123456", capturado.Color);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No editable", "VALIDATION_ERROR"));

            var result = await CrearController().Update(new CultivoVM { Id = 5, Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No editable", response.Message);
        }

        [Fact]
        public async Task UpdateYDelete_SinAdministrador_LanzanAccessViolation()
        {
            var operador = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => operador.Update(new CultivoVM { Id = 1, Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Delete(1));

            var sinRol = CrearController(rol: null);
            await Assert.ThrowsAsync<AccessViolationException>(
                () => sinRol.Update(new CultivoVM { Id = 1, Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => sinRol.Delete(1));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Delete_ComoAdministrador_ExitosoYErrorMapeadoABadRequest()
        {
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            _service.Setup(s => s.DeleteAsync(2))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            var ok = Assert.IsType<OkObjectResult>(await CrearController().Delete(1));
            var okResponse = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(okResponse.Success);
            Assert.Equal("Registro eliminado correctamente", okResponse.Message);

            var bad = Assert.IsType<BadRequestObjectResult>(await CrearController().Delete(2));
            var badResponse = Assert.IsType<GenericResponse<CultivoVM>>(bad.Value);
            Assert.False(badResponse.Success);
            Assert.Equal("No existe", badResponse.Message);
        }

        // ============================================================
        // GetVisible / SetVisibility
        // ============================================================

        [Fact]
        public async Task GetVisible_Exitoso_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    CrearCultivo(1, "Trigo", 1, 1),
                    CrearCultivo(2, "Soja", 2, null)
                }));

            var result = await CrearController().GetVisible();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Trigo", response.ListObject[0].Nombre);
            Assert.Equal(1, response.ListObject[0].Orden);
            Assert.Null(response.ListObject[1].IdLicencia);
        }

        [Fact]
        public async Task GetVisible_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("No se pudieron obtener", "DATABASE_ERROR"));

            var result = await CrearController().GetVisible();

            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerJsonSimple(json);
            Assert.False(success);
            Assert.Equal("No se pudieron obtener", message);
        }

        [Fact]
        public async Task GetVisible_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().GetVisible();

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.Equal("Error al obtener cultivos visibles", response.Message);
        }

        [Fact]
        public async Task GetVisible_AccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().GetVisible());
        }

        [Theory]
        [InlineData(Roles.Administrador, true)]
        [InlineData(Roles.Administrador, false)]
        [InlineData(Roles.SuperAdmin, false)]
        public async Task SetVisibility_ConRolAutorizado_ActualizaVisibilidad(Roles rol, bool visible)
        {
            _service.Setup(s => s.SetVisibilityAsync(5, visible)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController(rol: rol).SetVisibility(5, visible);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _service.Verify(s => s.SetVisibilityAsync(5, visible), Times.Once);
        }

        [Fact]
        public async Task SetVisibility_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.SetVisibilityAsync(5, false))
                .ReturnsAsync(OperationResult.Failure("El cultivo global no existe.", "NOT_FOUND"));

            var result = await CrearController().SetVisibility(5, false);

            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerJsonSimple(json);
            Assert.False(success);
            Assert.Equal("El cultivo global no existe.", message);
        }

        [Fact]
        public async Task SetVisibility_ConOperador_LanzaAccessViolation()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.SetVisibility(5, true));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SetVisibility_SinAutenticacion_RedirigeAlLogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.SetVisibility(5, true);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SetVisibility_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.SetVisibilityAsync(5, true))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().SetVisibility(5, true);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.Equal("Error al establecer visibilidad del cultivo", response.Message);
            Assert.DoesNotContain("detalle", response.Message);
        }

        [Fact]
        public async Task SetVisibility_AccessViolationDelServicio_SePropaga()
        {
            _service.Setup(s => s.SetVisibilityAsync(5, true))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().SetVisibility(5, true));
        }
    }
}
