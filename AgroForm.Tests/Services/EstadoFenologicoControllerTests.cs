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
    public class EstadoFenologicoControllerTests
    {
        private readonly Mock<IEstadoFenologicoService> _service = new();

        private EstadoFenologicoController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null)
        {
            var controller = new EstadoFenologicoController(
                Mock.Of<ILogger<EstadoFenologicoController>>(),
                _service.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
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
                    ControllerName = nameof(EstadoFenologicoController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static EstadoFenologico CrearEstado(
            int id = 1,
            int idCultivo = 1,
            string codigo = "E",
            string nombre = "Emergencia",
            int? idLicencia = 1)
            => new()
            {
                Id = id,
                IdCultivo = idCultivo,
                Codigo = codigo,
                Nombre = nombre,
                Descripcion = "Descripción",
                Activo = true,
                IdLicencia = idLicencia
            };

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(EstadoFenologicoController)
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
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>
                {
                    CrearEstado(1, 1, "E", "Emergencia", 1),
                    CrearEstado(2, 1, "F", "Floración", null)
                }));

            var result = await CrearController().GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("E", response.ListObject[0].Codigo);
            Assert.Equal("Emergencia", response.ListObject[0].Nombre);
            Assert.Equal(1, response.ListObject[0].IdCultivo);
            Assert.Equal("Floración", response.ListObject[1].Nombre);
        }

        [Fact]
        public async Task GetAll_ConOperador_EsPermitido()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>()));

            var result = await CrearController(rol: Roles.Operador).GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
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
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.Failure("Error de lectura", errorCode));

            var result = await CrearController().GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de lectura", response.Message);
        }

        [Fact]
        public async Task GetAllDataTable_Exitoso_DevuelveJsonConData()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>
                {
                    CrearEstado(1)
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
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.Failure("Sin estados", "DATABASE_ERROR"));

            var result = await CrearController().GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Sin estados", bad.Value);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitosoYFalla()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>
                {
                    CrearEstado(3, 2, "R", "Reproductivo")
                }));

            var ok = Assert.IsType<OkObjectResult>(await CrearController().GetAllWithDetailsAsync());
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("Reproductivo", response.ListObject![0].Nombre);

            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.Failure("No se pudo", "DATABASE_ERROR"));

            var bad = Assert.IsType<BadRequestObjectResult>(await CrearController().GetAllWithDetailsAsync());
            Assert.Equal("No se pudo", ((GenericResponse<EstadoFenologicoVM>)bad.Value!).Message);
        }

        [Fact]
        public async Task GetById_Existente_DevuelveOkConMapeo()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(CrearEstado(1, 5, "M", "Madurez")));

            var result = await CrearController().GetById(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro encontrado", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal(5, response.Object.IdCultivo);
            Assert.Equal("M", response.Object.Codigo);
            Assert.Equal("Madurez", response.Object.Nombre);
        }

        [Fact]
        public async Task GetById_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<EstadoFenologico>.Failure("No se encontró el registro", "NOT_FOUND"));

            var result = await CrearController().GetById(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        // ============================================================
        // Create / Update / Delete
        // ============================================================

        [Fact]
        public async Task Create_ComoAdministrador_MapeaDtoYDescartaIdentidadLicenciaYAuditoria()
        {
            EstadoFenologico? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<EstadoFenologico>()))
                .Callback<EstadoFenologico>(e => capturado = e)
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(CrearEstado(7, 2, "R1", "Reproductivo")));

            var result = await CrearController().Create(new EstadoFenologicoVM
            {
                Id = 99,
                IdCultivo = 2,
                Codigo = "R1",
                Nombre = "Reproductivo",
                Descripcion = "Etapa reproductiva",
                Activo = false,
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(7, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal(2, capturado.IdCultivo);
            Assert.Equal("R1", capturado.Codigo);
            Assert.Equal("Reproductivo", capturado.Nombre);
            Assert.Equal("Etapa reproductiva", capturado.Descripcion);
            Assert.False(capturado.Activo);
        }

        [Fact]
        public async Task Create_ConCultivoAnidado_LimpiaIdentidadLicenciaYAuditoriaDelAnidado()
        {
            EstadoFenologico? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<EstadoFenologico>()))
                .Callback<EstadoFenologico>(e => capturado = e)
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(CrearEstado(7)));

            var result = await CrearController().Create(new EstadoFenologicoVM
            {
                IdCultivo = 2,
                Codigo = "R1",
                Nombre = "Reproductivo",
                Cultivo = new CultivoVM
                {
                    Id = 55,
                    IdLicencia = 77,
                    Nombre = "Cultivo anidado",
                    RegistrationDate = new DateTime(2000, 1, 1),
                    RegistrationUser = "atacante",
                    ModificationUser = "atacante"
                }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(7, response.Object!.Id);
            Assert.Equal("Emergencia", response.Object.Nombre);
            Assert.NotNull(capturado);
            Assert.NotNull(capturado!.Cultivo);
            Assert.Equal(0, capturado.Cultivo.Id);
            Assert.Null(capturado.Cultivo.IdLicencia);
            Assert.Null(capturado.Cultivo.RegistrationDate);
            Assert.Null(capturado.Cultivo.RegistrationUser);
            Assert.Null(capturado.Cultivo.ModificationUser);
            Assert.Equal("Cultivo anidado", capturado.Cultivo.Nombre);
            _service.Verify(s => s.CreateAsync(It.IsAny<EstadoFenologico>()), Times.Once);
        }

        [Theory]
        [InlineData("NOT_FOUND")]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("PLAN_LIMIT")]
        [InlineData("DATABASE_ERROR")]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest(string errorCode)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<EstadoFenologico>()))
                .ReturnsAsync(OperationResult<EstadoFenologico>.Failure("Fallo al crear", errorCode));

            var result = await CrearController().Create(new EstadoFenologicoVM { Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Fallo al crear", response.Message);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Create_ConRolAdministrativo_EsPermitido(Roles rol)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<EstadoFenologico>()))
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(CrearEstado(1)));

            var result = await CrearController(rol: rol).Create(new EstadoFenologicoVM { Nombre = "Nuevo" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Emergencia", response.Object.Nombre);
            _service.Verify(s => s.CreateAsync(It.IsAny<EstadoFenologico>()), Times.Once);
        }

        [Fact]
        public async Task Create_ConOperador_EsRechazadoAntesDelServicio()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new EstadoFenologicoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_SinAutenticacion_LanzaUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => controller.Create(new EstadoFenologicoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_ComoAdministrador_MapeaDtoYDescartaLicenciaYAuditoria()
        {
            EstadoFenologico? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<EstadoFenologico>()))
                .Callback<EstadoFenologico>(e => capturado = e)
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(CrearEstado(5, 3, "F", "Floración")));

            var result = await CrearController().Update(new EstadoFenologicoVM
            {
                Id = 5,
                IdCultivo = 3,
                Codigo = "F",
                Nombre = "Floración",
                Descripcion = "Nueva",
                Activo = true,
                RegistrationUser = "atacante",
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal("F", capturado.Codigo);
            Assert.Equal("Floración", capturado.Nombre);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<EstadoFenologico>()))
                .ReturnsAsync(OperationResult<EstadoFenologico>.Failure("No editable", "VALIDATION_ERROR"));

            var result = await CrearController().Update(new EstadoFenologicoVM { Id = 5, Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No editable", response.Message);
        }

        [Fact]
        public async Task UpdateYDelete_SinAdministrador_LanzanAccessViolation()
        {
            var operador = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => operador.Update(new EstadoFenologicoVM { Id = 1, Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Delete(1));

            var sinRol = CrearController(rol: null);
            await Assert.ThrowsAsync<AccessViolationException>(
                () => sinRol.Update(new EstadoFenologicoVM { Id = 1, Nombre = "X" }));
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
            var okResponse = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(okResponse.Success);
            Assert.Equal("Registro eliminado correctamente", okResponse.Message);

            var bad = Assert.IsType<BadRequestObjectResult>(await CrearController().Delete(2));
            var badResponse = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(bad.Value);
            Assert.False(badResponse.Success);
            Assert.Equal("No existe", badResponse.Message);
        }

        // ============================================================
        // GetByCultivo
        // ============================================================

        [Fact]
        public async Task GetByCultivo_Exitoso_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>
                {
                    CrearEstado(1, 1, "E", "Emergencia"),
                    CrearEstado(2, 1, "F", "Floración")
                }));

            var result = await CrearController().GetByCultivo(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Emergencia", response.ListObject[0].Nombre);
            Assert.Equal(1, response.ListObject[0].IdCultivo);
            _service.Verify(s => s.GetFenologicosByCultivoAsync(1), Times.Once);
        }

        [Fact]
        public async Task GetByCultivo_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetFenologicosByCultivoAsync(9))
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.Failure("Error al obtener", "DATABASE_ERROR"));

            var result = await CrearController().GetByCultivo(9);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener", response.Message);
        }

        [Fact]
        public async Task GetByCultivo_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await CrearController().GetByCultivo(1);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener Fenologicos por idCultivo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetByCultivo_AccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().GetByCultivo(1));
        }
    }
}
