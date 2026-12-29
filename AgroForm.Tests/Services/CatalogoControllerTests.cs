using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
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
    public class CatalogoControllerTests
    {
        private readonly Mock<ICatalogoService> _service = new();

        private CatalogoController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null,
            string? licenciaClaim = "1")
        {
            var controller = new CatalogoController(
                Mock.Of<ILogger<CatalogoController>>(),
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
                    ControllerName = nameof(CatalogoController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static Catalogo CrearCatalogo(
            int id = 1,
            string nombre = "Plaga",
            TipoCatalogoEnum tipo = TipoCatalogoEnum.Plaga,
            int? idLicencia = 1)
            => new()
            {
                Id = id,
                Nombre = nombre,
                Descripcion = "Descripción",
                Tipo = tipo,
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
            var authorizes = typeof(CatalogoController)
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
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(1, "Plaga", TipoCatalogoEnum.Plaga, 1),
                    CrearCatalogo(2, "Maleza Global", TipoCatalogoEnum.Maleza, null)
                }));

            var result = await CrearController().GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Plaga", response.ListObject[0].Nombre);
            Assert.Equal(TipoCatalogoEnum.Plaga, response.ListObject[0].Tipo);
            Assert.Equal(1, response.ListObject[0].IdLicencia);
            Assert.Null(response.ListObject[1].IdLicencia);
            Assert.Equal("Maleza Global", response.ListObject[1].Nombre);
        }

        [Fact]
        public async Task GetAll_ConOperador_EsPermitido()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));

            var result = await CrearController(rol: Roles.Operador).GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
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
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Error de lectura", errorCode));

            var result = await CrearController().GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de lectura", response.Message);
        }

        [Fact]
        public async Task GetAllDataTable_Exitoso_DevuelveJsonConData()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(1, "Plaga")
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
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Sin datos", "DATABASE_ERROR"));

            var result = await CrearController().GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Sin datos", bad.Value);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExitosoYMapeaLista()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(3, "Con detalles", TipoCatalogoEnum.Otro, null)
                }));

            var result = await CrearController().GetAllWithDetailsAsync();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("Con detalles", response.ListObject![0].Nombre);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("No se pudo", "DATABASE_ERROR"));

            var result = await CrearController().GetAllWithDetailsAsync();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo", response.Message);
        }

        [Fact]
        public async Task GetById_Existente_DevuelveOkConMapeo()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(CrearCatalogo(1, "Plaga", TipoCatalogoEnum.Plaga, null)));

            var result = await CrearController().GetById(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro encontrado", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Plaga", response.Object.Nombre);
            Assert.Null(response.Object.IdLicencia);
        }

        [Fact]
        public async Task GetById_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No se encontró el registro", "NOT_FOUND"));

            var result = await CrearController().GetById(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        // ============================================================
        // Create / Update / Delete
        // ============================================================

        [Fact]
        public async Task Create_ComoAdministrador_MapeaDtoYDescartaIdentidadLicenciaYAuditoria()
        {
            Catalogo? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .Callback<Catalogo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(CrearCatalogo(10, "Nuevo", TipoCatalogoEnum.Plaga, 1)));

            var result = await CrearController().Create(new CatalogoVM
            {
                Id = 99,
                IdLicencia = 77,
                Tipo = TipoCatalogoEnum.Plaga,
                Nombre = "Nuevo",
                Descripcion = "Descripción nueva",
                Activo = false,
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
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
            Assert.Equal(TipoCatalogoEnum.Plaga, capturado.Tipo);
            Assert.Equal("Nuevo", capturado.Nombre);
            Assert.Equal("Descripción nueva", capturado.Descripcion);
            Assert.False(capturado.Activo);
        }

        [Theory]
        [InlineData("NOT_FOUND")]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("PLAN_LIMIT")]
        [InlineData("DATABASE_ERROR")]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest(string errorCode)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("Fallo al crear", errorCode));

            var result = await CrearController().Create(new CatalogoVM { Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Fallo al crear", response.Message);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Create_ConRolAdministrativo_EsPermitido(Roles rol)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(CrearCatalogo(1, "Creado")));

            var result = await CrearController(rol: rol).Create(new CatalogoVM { Nombre = "Creado" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Creado", response.Object.Nombre);
            _service.Verify(s => s.CreateAsync(It.IsAny<Catalogo>()), Times.Once);
        }

        [Fact]
        public async Task Create_ConOperador_EsRechazadoAntesDelServicio()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CatalogoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_SinAutenticacion_LanzaUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => controller.Create(new CatalogoVM { Nombre = "X" }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_ComoAdministrador_MapeaDtoYDescartaLicenciaYAuditoria()
        {
            Catalogo? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<Catalogo>()))
                .Callback<Catalogo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(CrearCatalogo(5, "Editado", TipoCatalogoEnum.Maleza, 1)));

            var result = await CrearController().Update(new CatalogoVM
            {
                Id = 5,
                IdLicencia = 88,
                Tipo = TipoCatalogoEnum.Maleza,
                Nombre = "Editado",
                Descripcion = "Nueva",
                Activo = true,
                RegistrationUser = "atacante",
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal(TipoCatalogoEnum.Maleza, capturado.Tipo);
            Assert.Equal("Editado", capturado.Nombre);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Catalogo>()))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No editable", "VALIDATION_ERROR"));

            var result = await CrearController().Update(new CatalogoVM { Id = 5, Nombre = "X" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No editable", response.Message);
        }

        [Fact]
        public async Task UpdateYDelete_SinAdministrador_LanzanAccessViolation()
        {
            var operador = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => operador.Update(new CatalogoVM { Id = 1, Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Delete(1));

            var sinRol = CrearController(rol: null);
            await Assert.ThrowsAsync<AccessViolationException>(
                () => sinRol.Update(new CatalogoVM { Id = 1, Nombre = "X" }));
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
            var okResponse = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(okResponse.Success);
            Assert.Equal("Registro eliminado correctamente", okResponse.Message);

            var bad = Assert.IsType<BadRequestObjectResult>(await CrearController().Delete(2));
            var badResponse = Assert.IsType<GenericResponse<CatalogoVM>>(bad.Value);
            Assert.False(badResponse.Success);
            Assert.Equal("No existe", badResponse.Message);
        }

        // ============================================================
        // GetByTipo / GetAllActive / GetVisible
        // ============================================================

        [Fact]
        public async Task GetByTipo_Exitoso_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetByType(TipoCatalogoEnum.Plaga))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(1, "Pulga", TipoCatalogoEnum.Plaga, 1),
                    CrearCatalogo(2, "Roya", TipoCatalogoEnum.Plaga, null)
                }));

            var result = await CrearController().GetByTipo(TipoCatalogoEnum.Plaga);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Pulga", response.ListObject[0].Nombre);
            _service.Verify(s => s.GetByType(TipoCatalogoEnum.Plaga), Times.Once);
        }

        [Fact]
        public async Task GetByTipo_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.GetByType(TipoCatalogoEnum.Plaga))
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Catálogo por tipo no encontrado", "NOT_FOUND"));

            var result = await CrearController().GetByTipo(TipoCatalogoEnum.Plaga);

            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerJsonSimple(json);
            Assert.False(success);
            Assert.Equal("Catálogo por tipo no encontrado", message);
        }

        [Fact]
        public async Task GetByTipo_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.GetByType(It.IsAny<TipoCatalogoEnum>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await CrearController().GetByTipo(TipoCatalogoEnum.Plaga);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener catalogos por tipo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetByTipo_AccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetByType(It.IsAny<TipoCatalogoEnum>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().GetByTipo(TipoCatalogoEnum.Plaga));
        }

        [Fact]
        public async Task GetAllActive_Exitoso_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetAllActive())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(1, "Activo", TipoCatalogoEnum.Otro, 1)
                }));

            var result = await CrearController().GetAllActive();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("Activo", response.ListObject![0].Nombre);
        }

        [Fact]
        public async Task GetAllActive_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.GetAllActive())
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Catálogos activos no encontrados"));

            var result = await CrearController().GetAllActive();

            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerJsonSimple(json);
            Assert.False(success);
            Assert.Equal("Catálogos activos no encontrados", message);
        }

        [Fact]
        public async Task GetAllActive_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.GetAllActive())
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().GetAllActive();

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.Equal("Error al obtener catalogos activos", response.Message);
        }

        [Fact]
        public async Task GetAllActive_AccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetAllActive())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().GetAllActive());
        }

        [Fact]
        public async Task GetVisible_Exitoso_DevuelveListaMapeada()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CrearCatalogo(1, "Visible", TipoCatalogoEnum.Plaga, 1)
                }));

            var result = await CrearController().GetVisible();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.Single(response.ListObject!);
            Assert.Equal("Visible", response.ListObject![0].Nombre);
        }

        [Fact]
        public async Task GetVisible_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("No se pudieron obtener", "DATABASE_ERROR"));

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
            Assert.Equal("Error al obtener catálogos visibles", response.Message);
        }

        [Fact]
        public async Task GetVisible_AccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetVisibleByLicenseAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().GetVisible());
        }

        // ============================================================
        // SetVisibility
        // ============================================================

        [Theory]
        [InlineData(Roles.Administrador, true)]
        [InlineData(Roles.Administrador, false)]
        [InlineData(Roles.SuperAdmin, false)]
        public async Task SetVisibility_ConRolAutorizado_ActualizaVisibilidad(Roles rol, bool visible)
        {
            _service.Setup(s => s.SetVisibilityAsync(5, visible)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController(rol: rol).SetVisibility(5, visible);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CatalogoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _service.Verify(s => s.SetVisibilityAsync(5, visible), Times.Once);
        }

        [Fact]
        public async Task SetVisibility_CuandoServicioFalla_DevuelveJsonConError()
        {
            _service.Setup(s => s.SetVisibilityAsync(5, false))
                .ReturnsAsync(OperationResult.Failure("El catálogo global no existe.", "NOT_FOUND"));

            var result = await CrearController().SetVisibility(5, false);

            var json = Assert.IsType<JsonResult>(result);
            var (success, message) = LeerJsonSimple(json);
            Assert.False(success);
            Assert.Equal("El catálogo global no existe.", message);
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
            Assert.Equal("Error al establecer visibilidad del catálogo", response.Message);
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
