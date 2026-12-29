using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.Configuracion;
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
    public class ConfiguracionControllerCoberturaExtraTests
    {
        private readonly Mock<ICultivoService> _cultivoService = new();
        private readonly Mock<IEstadoFenologicoService> _estadoFenologicoService = new();
        private readonly Mock<ICatalogoService> _catalogoService = new();

        private ConfiguracionController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null,
            string? licenciaClaim = "1")
        {
            var controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                _cultivoService.Object,
                _estadoFenologicoService.Object,
                _catalogoService.Object);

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
                    ControllerName = nameof(ConfiguracionController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static T LeerOk<T>(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<T>(ok.Value);
        }

        private static T LeerBadRequest<T>(IActionResult result)
        {
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            return Assert.IsType<T>(bad.Value);
        }

        // ============================================================
        // Index / autorización
        // ============================================================

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_ConRolAdministrativo_DevuelveVista(Roles rol)
        {
            var controller = CrearController(rol: rol);

            Assert.IsType<ViewResult>(controller.Index());
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public void Index_ConRolNoAdministrativo_LanzaAccessViolation(Roles rol)
        {
            var controller = CrearController(rol: rol);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("99")]
        [InlineData("NoExiste")]
        public void Index_ConRolAusenteOInvalido_LanzaAccessViolation(string? rolClaim)
        {
            var controller = CrearController(rol: null, rolClaim: rolClaim);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public void Index_SinAutenticacion_LanzaUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            Assert.Throws<UnauthorizedAccessException>(() => controller.Index());
        }

        [Fact]
        public async Task GetCultivosConfig_ConOperador_LanzaAccessViolation()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetCultivosConfig());
            _cultivoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetCultivosConfig_SinAutenticacion_RedirigeAlLogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.GetCultivosConfig();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _cultivoService.VerifyNoOtherCalls();
        }

        // ============================================================
        // GetCultivosConfig
        // ============================================================

        [Fact]
        public async Task GetCultivosConfig_GlobalOcultoYPropio_DevuelveVisibilidadCorrecta()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 1, Nombre = "Propio", Descripcion = "p", Orden = 1, Activo = true, Color = "#111", IdLicencia = 1 },
                    new() { Id = 2, Nombre = "Global Visible", Descripcion = "g", Orden = 2, Activo = true, Color = "#222", IdLicencia = null },
                    new() { Id = 3, Nombre = "Global Oculto", Activo = true, IdLicencia = null }
                }));
            _cultivoService.Setup(s => s.CheckVisibilityAsync(2, 1)).ReturnsAsync(true);
            _cultivoService.Setup(s => s.CheckVisibilityAsync(3, 1)).ReturnsAsync(false);

            var result = await CrearController().GetCultivosConfig();

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Cultivos obtenidos correctamente", response.Message);
            Assert.Equal(3, response.ListObject!.Count);

            var propio = response.ListObject!.Single(c => c.Id == 1);
            Assert.False(propio.IsGlobal);
            Assert.True(propio.IsVisible);
            Assert.Equal("Propio", propio.Nombre);
            Assert.Equal(1, propio.Orden);
            Assert.Equal("#111", propio.Color);

            var globalVisible = response.ListObject!.Single(c => c.Id == 2);
            Assert.True(globalVisible.IsGlobal);
            Assert.True(globalVisible.IsVisible);

            var globalOculto = response.ListObject!.Single(c => c.Id == 3);
            Assert.True(globalOculto.IsGlobal);
            Assert.False(globalOculto.IsVisible);

            _cultivoService.Verify(s => s.CheckVisibilityAsync(2, 1), Times.Once);
            _cultivoService.Verify(s => s.CheckVisibilityAsync(3, 1), Times.Once);
            _cultivoService.Verify(s => s.CheckVisibilityAsync(1, It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetCultivosConfig_DataNula_DevuelveListaVacia()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(null!));

            var result = await CrearController().GetCultivosConfig();

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
        }

        [Fact]
        public async Task GetCultivosConfig_SuperAdminSinLicencia_NoConsultaVisibilidadGlobal()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 1, Nombre = "Global", Activo = true, IdLicencia = null }
                }));

            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);
            var result = await controller.GetCultivosConfig();

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            var global = Assert.Single(response.ListObject!);
            Assert.True(global.IsGlobal);
            Assert.True(global.IsVisible);
            _cultivoService.Verify(s => s.CheckVisibilityAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetCultivosConfig_CuandoServicioFalla_DevuelveBadRequest()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Error config", "DATABASE_ERROR"));

            var result = await CrearController().GetCultivosConfig();

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("Error config", response.Message);
        }

        [Fact]
        public async Task GetCultivosConfig_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await CrearController().GetCultivosConfig();

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener cultivos para configuración", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        // ============================================================
        // ToggleCultivoVisibilidad
        // ============================================================

        [Fact]
        public async Task ToggleCultivoVisibilidad_SinLicencia_DevuelveBadRequest()
        {
            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await controller.ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No hay licencia activa", response.Message);
            _cultivoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_CuandoCultivoNoExiste_DevuelveNotFound()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No existe", "NOT_FOUND"));

            var result = await CrearController().ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 9,
                Visible = true
            });

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Cultivo no encontrado", response.Message);
            _cultivoService.Verify(s => s.SetVisibilityAsync(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
            _cultivoService.Verify(s => s.ToggleActivoAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_CuandoTogglePropioFalla_DevuelveBadRequest()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 1,
                    Nombre = "Propio",
                    IdLicencia = 1,
                    Activo = true
                }));
            _cultivoService.Setup(s => s.ToggleActivoAsync(1))
                .ReturnsAsync(OperationResult.Failure("No se pudo alternar", "DATABASE_ERROR"));

            var result = await CrearController().ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = false
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No se pudo alternar", response.Message);
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al alternar visibilidad de cultivo", response.Message);
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_SinAutenticacion_RedirigeAlLogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        // ============================================================
        // CreateCultivo / GetCultivo / UpdateCultivo
        // ============================================================

        [Fact]
        public async Task CreateCultivo_SinLicencia_DevuelveBadRequest()
        {
            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await controller.CreateCultivo(new CultivoVM { Nombre = "Nuevo" });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No hay licencia activa", response.Message);
            _cultivoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CreateCultivo_ComoAdministrador_MapeaCamposYUsaLicenciaDelClaim()
        {
            Cultivo? capturado = null;
            _cultivoService.Setup(s => s.CreateWithOrderShiftAsync(It.IsAny<Cultivo>()))
                .Callback<Cultivo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 10,
                    Nombre = "Nuevo",
                    Descripcion = "Desc",
                    Orden = 3,
                    Color = "#ABC",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().CreateCultivo(new CultivoVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Nuevo",
                Descripcion = "Desc",
                Orden = 3,
                Color = "#ABC",
                Activo = false,
                RegistrationUser = "atacante"
            });

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Cultivo creado correctamente", response.Message);
            Assert.Equal(10, response.Object!.Id);
            Assert.Equal("Nuevo", response.Object.Nombre);
            Assert.Equal(3, response.Object.Orden);
            Assert.Equal("#ABC", response.Object.Color);
            Assert.False(response.Object.IsGlobal);
            Assert.True(response.Object.IsVisible);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Equal(1, capturado.IdLicencia);
            Assert.Equal("Nuevo", capturado.Nombre);
            Assert.Equal("Desc", capturado.Descripcion);
            Assert.Equal(3, capturado.Orden);
            Assert.Equal("#ABC", capturado.Color);
            Assert.True(capturado.Activo);
            Assert.Equal("Admin", capturado.RegistrationUser);
            Assert.NotNull(capturado.RegistrationDate);
        }

        [Fact]
        public async Task CreateCultivo_CuandoServicioFalla_DevuelveBadRequest()
        {
            _cultivoService.Setup(s => s.CreateWithOrderShiftAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("Nombre duplicado", "VALIDATION_ERROR"));

            var result = await CrearController().CreateCultivo(new CultivoVM { Nombre = "Nuevo" });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("Nombre duplicado", response.Message);
        }

        [Fact]
        public async Task CreateCultivo_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _cultivoService.Setup(s => s.CreateWithOrderShiftAsync(It.IsAny<Cultivo>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().CreateCultivo(new CultivoVM { Nombre = "Nuevo" });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al crear cultivo", response.Message);
        }

        [Fact]
        public async Task GetCultivo_Propio_DevuelveConfigSinConsultarVisibilidad()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 1,
                    Nombre = "Propio",
                    Descripcion = "d",
                    Orden = 2,
                    Color = "#ABC",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().GetCultivo(1);

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Cultivo obtenido correctamente", response.Message);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal("Propio", response.Object.Nombre);
            Assert.False(response.Object.IsGlobal);
            Assert.True(response.Object.IsVisible);
            _cultivoService.Verify(s => s.CheckVisibilityAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetCultivo_GlobalOculto_DevuelveConfigConVisibilidadFalse()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 2,
                    Nombre = "Global",
                    Activo = true,
                    IdLicencia = null
                }));
            _cultivoService.Setup(s => s.CheckVisibilityAsync(2, 1)).ReturnsAsync(false);

            var result = await CrearController().GetCultivo(2);

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.True(response.Object!.IsGlobal);
            Assert.False(response.Object.IsVisible);
            _cultivoService.Verify(s => s.CheckVisibilityAsync(2, 1), Times.Once);
        }

        [Fact]
        public async Task GetCultivo_CuandoServicioFalla_DevuelveNotFound()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No existe", "NOT_FOUND"));

            var result = await CrearController().GetCultivo(9);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Cultivo no encontrado", response.Message);
        }

        [Fact]
        public async Task GetCultivo_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().GetCultivo(1);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al obtener cultivo", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task UpdateCultivo_IdInvalido_DevuelveBadRequestSinLlamarAlServicio()
        {
            var result = await CrearController().UpdateCultivo(new CultivoVM { Id = 0, Nombre = "X" });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("ID de cultivo inválido", response.Message);
            _cultivoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UpdateCultivo_NoEncontrado_DevuelveNotFound()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No existe", "NOT_FOUND"));

            var result = await CrearController().UpdateCultivo(new CultivoVM { Id = 9, Nombre = "X" });

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Cultivo no encontrado", response.Message);
            _cultivoService.Verify(s => s.UpdateCultivoAsync(It.IsAny<Cultivo>()), Times.Never);
        }

        [Fact]
        public async Task UpdateCultivo_Global_DevuelveBadRequest()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 2,
                    Nombre = "Global",
                    IdLicencia = null
                }));

            var result = await CrearController().UpdateCultivo(new CultivoVM { Id = 2, Nombre = "Editado" });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No se puede editar un cultivo global", response.Message);
            _cultivoService.Verify(s => s.UpdateCultivoAsync(It.IsAny<Cultivo>()), Times.Never);
        }

        [Fact]
        public async Task UpdateCultivo_ComoAdministrador_ActualizaYUsaOrdenPorDefecto()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 5,
                    Nombre = "Original",
                    IdLicencia = 1
                }));
            Cultivo? capturado = null;
            _cultivoService.Setup(s => s.UpdateCultivoAsync(It.IsAny<Cultivo>()))
                .Callback<Cultivo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 5,
                    Nombre = "Editado",
                    Descripcion = "Nueva",
                    Orden = 1,
                    Color = "#FFF",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().UpdateCultivo(new CultivoVM
            {
                Id = 5,
                IdLicencia = 88,
                Nombre = "Editado",
                Descripcion = "Nueva",
                Orden = null,
                Color = "#FFF"
            });

            var response = LeerOk<GenericResponse<CultivoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Cultivo actualizado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Editado", response.Object.Nombre);
            Assert.Equal(1, response.Object.Orden);
            Assert.False(response.Object.IsGlobal);
            Assert.True(response.Object.IsVisible);

            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal("Editado", capturado.Nombre);
            Assert.Equal("Nueva", capturado.Descripcion);
            Assert.Equal(1, capturado.Orden);
            Assert.Equal("#FFF", capturado.Color);
        }

        [Fact]
        public async Task UpdateCultivo_CuandoServicioFalla_DevuelveBadRequest()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo { Id = 5, IdLicencia = 1 }));
            _cultivoService.Setup(s => s.UpdateCultivoAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.Failure("No se pudo actualizar", "DATABASE_ERROR"));

            var result = await CrearController().UpdateCultivo(new CultivoVM { Id = 5, Nombre = "Editado" });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No se pudo actualizar", response.Message);
        }

        [Fact]
        public async Task UpdateCultivo_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().UpdateCultivo(new CultivoVM { Id = 5, Nombre = "Editado" });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al actualizar cultivo", ((GenericResponse<object>)error.Value!).Message);
        }

        // ============================================================
        // Estados fenológicos
        // ============================================================

        [Fact]
        public async Task GetEstadosFenologicos_CuandoServicioFalla_DevuelveBadRequest()
        {
            _estadoFenologicoService.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.Failure("Error estados", "DATABASE_ERROR"));

            var result = await CrearController().GetEstadosFenologicos(1);

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("Error estados", response.Message);
        }

        [Fact]
        public async Task GetEstadosFenologicos_DataNula_DevuelveListaVacia()
        {
            _estadoFenologicoService.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(null!));

            var result = await CrearController().GetEstadosFenologicos(1);

            var response = LeerOk<GenericResponse<EstadoFenologicoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
        }

        [Fact]
        public async Task GetEstadosFenologicos_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _estadoFenologicoService.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().GetEstadosFenologicos(1);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener estados fenológicos", response.Message);
        }

        [Fact]
        public async Task ToggleEstadoFenologico_Exitoso_DevuelveOk()
        {
            _estadoFenologicoService.Setup(s => s.ToggleActivoAsync(5))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController().ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 5 });

            var response = LeerOk<GenericResponse<object>>(result);
            Assert.True(response.Success);
            Assert.Equal("Estado fenológico actualizado correctamente", response.Message);
            _estadoFenologicoService.Verify(s => s.ToggleActivoAsync(5), Times.Once);
        }

        [Fact]
        public async Task ToggleEstadoFenologico_CuandoServicioFalla_DevuelveBadRequest()
        {
            _estadoFenologicoService.Setup(s => s.ToggleActivoAsync(5))
                .ReturnsAsync(OperationResult.Failure("El estado no existe", "NOT_FOUND"));

            var result = await CrearController().ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 5 });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("El estado no existe", response.Message);
        }

        [Fact]
        public async Task ToggleEstadoFenologico_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _estadoFenologicoService.Setup(s => s.ToggleActivoAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 5 });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al alternar estado fenológico", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task ToggleEstadoFenologico_SinAutorizacion_LanzaExcepcion()
        {
            var operador = CrearController(rol: Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(
                () => operador.ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 5 }));

            var sinAutenticar = CrearController(autenticado: false);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => sinAutenticar.ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 5 }));

            _estadoFenologicoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CreateEstadoFenologico_ComoAdministrador_MapeaCamposYDescartaIdentidad()
        {
            EstadoFenologico? capturado = null;
            _estadoFenologicoService.Setup(s => s.CreateWithValidationAsync(It.IsAny<EstadoFenologico>()))
                .Callback<EstadoFenologico>(e => capturado = e)
                .ReturnsAsync(OperationResult<EstadoFenologico>.SuccessResult(new EstadoFenologico
                {
                    Id = 7,
                    IdCultivo = 2,
                    Codigo = "R1",
                    Nombre = "Reproductivo",
                    Descripcion = "Etapa",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().CreateEstadoFenologico(new EstadoFenologicoVM
            {
                Id = 99,
                IdCultivo = 2,
                Codigo = "R1",
                Nombre = "Reproductivo",
                Descripcion = "Etapa",
                Activo = false,
                RegistrationUser = "atacante"
            });

            var response = LeerOk<GenericResponse<EstadoFenologicoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Estado fenológico creado correctamente", response.Message);
            Assert.Equal(7, response.Object!.Id);
            Assert.Equal(2, response.Object.IdCultivo);
            Assert.Equal("R1", response.Object.Codigo);
            Assert.Equal("Reproductivo", response.Object.Nombre);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(2, capturado.IdCultivo);
            Assert.Equal("R1", capturado.Codigo);
            Assert.Equal("Reproductivo", capturado.Nombre);
            Assert.Equal("Etapa", capturado.Descripcion);
            Assert.True(capturado.Activo);
            Assert.Equal("Admin", capturado.RegistrationUser);
            Assert.NotNull(capturado.RegistrationDate);
        }

        [Fact]
        public async Task CreateEstadoFenologico_CuandoServicioFalla_DevuelveBadRequest()
        {
            _estadoFenologicoService.Setup(s => s.CreateWithValidationAsync(It.IsAny<EstadoFenologico>()))
                .ReturnsAsync(OperationResult<EstadoFenologico>.Failure("Cultivo inválido", "VALIDATION_ERROR"));

            var result = await CrearController().CreateEstadoFenologico(new EstadoFenologicoVM
            {
                IdCultivo = 99,
                Codigo = "X",
                Nombre = "X"
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("Cultivo inválido", response.Message);
        }

        [Fact]
        public async Task CreateEstadoFenologico_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _estadoFenologicoService.Setup(s => s.CreateWithValidationAsync(It.IsAny<EstadoFenologico>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().CreateEstadoFenologico(new EstadoFenologicoVM
            {
                IdCultivo = 2,
                Codigo = "R1",
                Nombre = "Reproductivo"
            });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al crear estado fenológico", ((GenericResponse<object>)error.Value!).Message);
        }

        // ============================================================
        // Catálogos
        // ============================================================

        [Fact]
        public async Task GetCatalogosConfig_GlobalOcultoYPropio_MapeaVisibilidad()
        {
            _catalogoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    new() { Id = 1, Tipo = TipoCatalogoEnum.Plaga, Nombre = "Propio", Descripcion = "p", Activo = true, IdLicencia = 1 },
                    new() { Id = 2, Tipo = TipoCatalogoEnum.Maleza, Nombre = "Global", Activo = true, IdLicencia = null },
                    new() { Id = 3, Tipo = TipoCatalogoEnum.Enfermedad, Nombre = "Oculto", Activo = true, IdLicencia = null }
                }));
            _catalogoService.Setup(s => s.CheckVisibilityAsync(2, 1)).ReturnsAsync(true);
            _catalogoService.Setup(s => s.CheckVisibilityAsync(3, 1)).ReturnsAsync(false);

            var result = await CrearController().GetCatalogosConfig();

            var response = LeerOk<GenericResponse<CatalogoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Catálogos obtenidos correctamente", response.Message);
            Assert.Equal(3, response.ListObject!.Count);

            var propio = response.ListObject!.Single(c => c.Id == 1);
            Assert.False(propio.IsGlobal);
            Assert.True(propio.IsVisible);
            Assert.Equal(TipoCatalogoEnum.Plaga, propio.Tipo);
            Assert.Equal("Propio", propio.Nombre);

            var global = response.ListObject!.Single(c => c.Id == 2);
            Assert.True(global.IsGlobal);
            Assert.True(global.IsVisible);
            Assert.Equal(TipoCatalogoEnum.Maleza, global.Tipo);

            var oculto = response.ListObject!.Single(c => c.Id == 3);
            Assert.True(oculto.IsGlobal);
            Assert.False(oculto.IsVisible);

            _catalogoService.Verify(s => s.CheckVisibilityAsync(2, 1), Times.Once);
            _catalogoService.Verify(s => s.CheckVisibilityAsync(3, 1), Times.Once);
            _catalogoService.Verify(s => s.CheckVisibilityAsync(1, It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetCatalogosConfig_DataNula_DevuelveListaVacia()
        {
            _catalogoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(null!));

            var result = await CrearController().GetCatalogosConfig();

            var response = LeerOk<GenericResponse<CatalogoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
        }

        [Fact]
        public async Task GetCatalogosConfig_SuperAdminSinLicencia_NoConsultaVisibilidadGlobal()
        {
            _catalogoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    new() { Id = 1, Tipo = TipoCatalogoEnum.Otro, Nombre = "Global", Activo = false, IdLicencia = null }
                }));

            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);
            var result = await controller.GetCatalogosConfig();

            var response = LeerOk<GenericResponse<CatalogoConfigVM>>(result);
            Assert.True(response.Success);
            var global = Assert.Single(response.ListObject!);
            Assert.True(global.IsGlobal);
            Assert.False(global.IsVisible);
            _catalogoService.Verify(s => s.CheckVisibilityAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetCatalogosConfig_CuandoServicioFalla_DevuelveBadRequest()
        {
            _catalogoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Error catálogos", "DATABASE_ERROR"));

            var result = await CrearController().GetCatalogosConfig();

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("Error catálogos", response.Message);
        }

        [Fact]
        public async Task GetCatalogosConfig_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _catalogoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().GetCatalogosConfig();

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al obtener catálogos para configuración", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_SinLicencia_DevuelveBadRequest()
        {
            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await controller.ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No hay licencia activa", response.Message);
            _catalogoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_CuandoCatalogoNoExiste_DevuelveNotFound()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No existe", "NOT_FOUND"));

            var result = await CrearController().ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 9,
                Visible = false
            });

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Catálogo no encontrado", response.Message);
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_Global_UsaSetVisibility()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 2,
                    Nombre = "Global",
                    IdLicencia = null
                }));
            _catalogoService.Setup(s => s.SetVisibilityAsync(2, false)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController().ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 2,
                Visible = false
            });

            var response = LeerOk<GenericResponse<object>>(result);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _catalogoService.Verify(s => s.SetVisibilityAsync(2, false), Times.Once);
            _catalogoService.Verify(s => s.ToggleActivoAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_Propio_UsaToggleActivo()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 1,
                    Nombre = "Propio",
                    IdLicencia = 1
                }));
            _catalogoService.Setup(s => s.ToggleActivoAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await CrearController().ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var response = LeerOk<GenericResponse<object>>(result);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _catalogoService.Verify(s => s.ToggleActivoAsync(1), Times.Once);
            _catalogoService.Verify(s => s.SetVisibilityAsync(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_CuandoServicioFalla_DevuelveBadRequest()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 1,
                    IdLicencia = 1
                }));
            _catalogoService.Setup(s => s.ToggleActivoAsync(1))
                .ReturnsAsync(OperationResult.Failure("No se pudo alternar", "DATABASE_ERROR"));

            var result = await CrearController().ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = false
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No se pudo alternar", response.Message);
        }

        [Fact]
        public async Task ToggleCatalogoVisibilidad_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await CrearController().ToggleCatalogoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = true
            });

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.Equal("Error al alternar visibilidad de catálogo", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task GetCatalogo_PropioYGlobal_DevuelveConfigConVisibilidad()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 1,
                    Tipo = TipoCatalogoEnum.Plaga,
                    Nombre = "Propio",
                    Descripcion = "d",
                    Activo = true,
                    IdLicencia = 1
                }));
            _catalogoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 2,
                    Tipo = TipoCatalogoEnum.Maleza,
                    Nombre = "Global",
                    Activo = true,
                    IdLicencia = null
                }));
            _catalogoService.Setup(s => s.CheckVisibilityAsync(2, 1)).ReturnsAsync(false);

            var propio = LeerOk<GenericResponse<CatalogoConfigVM>>(
                await CrearController().GetCatalogo(1));
            Assert.True(propio.Success);
            Assert.Equal("Catálogo obtenido correctamente", propio.Message);
            Assert.Equal(1, propio.Object!.Id);
            Assert.False(propio.Object.IsGlobal);
            Assert.True(propio.Object.IsVisible);
            Assert.Equal(TipoCatalogoEnum.Plaga, propio.Object.Tipo);

            var global = LeerOk<GenericResponse<CatalogoConfigVM>>(
                await CrearController().GetCatalogo(2));
            Assert.True(global.Object!.IsGlobal);
            Assert.False(global.Object.IsVisible);
            _catalogoService.Verify(s => s.CheckVisibilityAsync(1, It.IsAny<int>()), Times.Never);
            _catalogoService.Verify(s => s.CheckVisibilityAsync(2, 1), Times.Once);
        }

        [Fact]
        public async Task GetCatalogo_Errores_DevuelvenNotFoundY500()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No existe", "NOT_FOUND"));

            var notFound = await CrearController().GetCatalogo(9);
            var notFoundResponse = Assert.IsType<GenericResponse<object>>(
                ((NotFoundObjectResult)notFound).Value);
            Assert.Equal("Catálogo no encontrado", notFoundResponse.Message);

            _catalogoService.Setup(s => s.GetByIdAsync(10))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var error = await CrearController().GetCatalogo(10);
            var errorResult = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status500InternalServerError, errorResult.StatusCode);
            Assert.Equal("Error al obtener catálogo",
                ((GenericResponse<object>)errorResult.Value!).Message);
        }

        [Fact]
        public async Task UpdateCatalogo_Validaciones_DevuelvenBadRequestYNotFound()
        {
            var idInvalido = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 0,
                Nombre = "X",
                Tipo = TipoCatalogoEnum.Plaga
            });
            var responseId = LeerBadRequest<GenericResponse<object>>(idInvalido);
            Assert.False(responseId.Success);
            Assert.Equal("ID de catálogo inválido", responseId.Message);

            _catalogoService.Setup(s => s.GetByIdAsync(9))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No existe", "NOT_FOUND"));
            var noExiste = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 9,
                Nombre = "X",
                Tipo = TipoCatalogoEnum.Plaga
            });
            var notFound = Assert.IsType<NotFoundObjectResult>(noExiste);
            Assert.Equal("Catálogo no encontrado",
                ((GenericResponse<object>)notFound.Value!).Message);

            _catalogoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 2,
                    Nombre = "Global",
                    IdLicencia = null
                }));
            var global = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 2,
                Nombre = "Editado",
                Tipo = TipoCatalogoEnum.Plaga
            });
            var responseGlobal = LeerBadRequest<GenericResponse<object>>(global);
            Assert.False(responseGlobal.Success);
            Assert.Equal("No se puede editar un catálogo global", responseGlobal.Message);

            _catalogoService.Verify(s => s.UpdateAsync(It.IsAny<Catalogo>()), Times.Never);
        }

        [Fact]
        public async Task UpdateCatalogo_ComoAdministrador_ActualizaYDevuelveConfig()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 5,
                    Nombre = "Original",
                    IdLicencia = 1
                }));
            Catalogo? capturado = null;
            _catalogoService.Setup(s => s.UpdateAsync(It.IsAny<Catalogo>()))
                .Callback<Catalogo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 5,
                    Tipo = TipoCatalogoEnum.Maleza,
                    Nombre = "Editado",
                    Descripcion = "Nueva",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 5,
                IdLicencia = 88,
                Tipo = TipoCatalogoEnum.Maleza,
                Nombre = "Editado",
                Descripcion = "Nueva",
                Activo = false
            });

            var response = LeerOk<GenericResponse<CatalogoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Catálogo actualizado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal(TipoCatalogoEnum.Maleza, response.Object.Tipo);
            Assert.Equal("Editado", response.Object.Nombre);
            Assert.False(response.Object.IsGlobal);
            Assert.True(response.Object.IsVisible);

            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(TipoCatalogoEnum.Maleza, capturado.Tipo);
            Assert.Equal("Editado", capturado.Nombre);
            Assert.Equal("Nueva", capturado.Descripcion);
        }

        [Fact]
        public async Task UpdateCatalogo_CuandoServicioFallaOExcepcion_DevuelveBadRequestY500()
        {
            _catalogoService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 5,
                    Nombre = "Original",
                    IdLicencia = 1
                }));
            _catalogoService.Setup(s => s.UpdateAsync(It.IsAny<Catalogo>()))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("No editable", "VALIDATION_ERROR"));

            var bad = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 5,
                Nombre = "Editado",
                Tipo = TipoCatalogoEnum.Plaga
            });
            var badResponse = LeerBadRequest<GenericResponse<object>>(bad);
            Assert.False(badResponse.Success);
            Assert.Equal("No editable", badResponse.Message);

            _catalogoService.Setup(s => s.UpdateAsync(It.IsAny<Catalogo>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var error = await CrearController().UpdateCatalogo(new CatalogoVM
            {
                Id = 5,
                Nombre = "Editado",
                Tipo = TipoCatalogoEnum.Plaga
            });
            var errorResult = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status500InternalServerError, errorResult.StatusCode);
            Assert.Equal("Error al actualizar catálogo",
                ((GenericResponse<object>)errorResult.Value!).Message);
        }

        [Fact]
        public async Task CreateCatalogo_SinLicencia_DevuelveBadRequest()
        {
            var controller = CrearController(rol: Roles.SuperAdmin, licenciaClaim: null);

            var result = await controller.CreateCatalogo(new CatalogoVM
            {
                Tipo = TipoCatalogoEnum.Plaga,
                Nombre = "Nuevo"
            });

            var response = LeerBadRequest<GenericResponse<object>>(result);
            Assert.False(response.Success);
            Assert.Equal("No hay licencia activa", response.Message);
            _catalogoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CreateCatalogo_ComoAdministrador_MapeaCamposYUsaLicenciaDelClaim()
        {
            Catalogo? capturado = null;
            _catalogoService.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .Callback<Catalogo>(c => capturado = c)
                .ReturnsAsync(OperationResult<Catalogo>.SuccessResult(new Catalogo
                {
                    Id = 20,
                    Tipo = TipoCatalogoEnum.Maleza,
                    Nombre = "Nuevo",
                    Descripcion = "Desc",
                    Activo = true,
                    IdLicencia = 1
                }));

            var result = await CrearController().CreateCatalogo(new CatalogoVM
            {
                Id = 99,
                IdLicencia = 77,
                Tipo = TipoCatalogoEnum.Maleza,
                Nombre = "Nuevo",
                Descripcion = "Desc",
                Activo = false,
                RegistrationUser = "atacante"
            });

            var response = LeerOk<GenericResponse<CatalogoConfigVM>>(result);
            Assert.True(response.Success);
            Assert.Equal("Catálogo creado correctamente", response.Message);
            Assert.Equal(20, response.Object!.Id);
            Assert.Equal(TipoCatalogoEnum.Maleza, response.Object.Tipo);
            Assert.Equal("Nuevo", response.Object.Nombre);
            Assert.False(response.Object.IsGlobal);
            Assert.True(response.Object.IsVisible);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Equal(1, capturado.IdLicencia);
            Assert.Equal(TipoCatalogoEnum.Maleza, capturado.Tipo);
            Assert.Equal("Nuevo", capturado.Nombre);
            Assert.Equal("Desc", capturado.Descripcion);
            Assert.True(capturado.Activo);
            Assert.Equal("Admin", capturado.RegistrationUser);
            Assert.NotNull(capturado.RegistrationDate);
        }

        [Fact]
        public async Task CreateCatalogo_CuandoServicioFallaOExcepcion_DevuelveBadRequestY500()
        {
            _catalogoService.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .ReturnsAsync(OperationResult<Catalogo>.Failure("Duplicado", "VALIDATION_ERROR"));

            var bad = await CrearController().CreateCatalogo(new CatalogoVM
            {
                Tipo = TipoCatalogoEnum.Plaga,
                Nombre = "Nuevo"
            });
            var badResponse = LeerBadRequest<GenericResponse<object>>(bad);
            Assert.False(badResponse.Success);
            Assert.Equal("Duplicado", badResponse.Message);

            _catalogoService.Setup(s => s.CreateAsync(It.IsAny<Catalogo>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var error = await CrearController().CreateCatalogo(new CatalogoVM
            {
                Tipo = TipoCatalogoEnum.Plaga,
                Nombre = "Nuevo"
            });
            var errorResult = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status500InternalServerError, errorResult.StatusCode);
            Assert.Equal("Error al crear catálogo",
                ((GenericResponse<object>)errorResult.Value!).Message);
        }
    }
}
