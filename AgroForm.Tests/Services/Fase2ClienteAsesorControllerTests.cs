using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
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
    public class Fase2ClienteAsesorControllerTests
    {
        private readonly Mock<IClienteAsesorService> _service = new();
        private readonly Mock<ILogger<ClienteAsesorController>> _logger = new();
        private readonly ClienteAsesorController _controller;

        public Fase2ClienteAsesorControllerTests()
        {
            _controller = new ClienteAsesorController(_logger.Object, _service.Object);
            ConfigurarUsuario(Roles.Administrador);
        }

        private void ConfigurarUsuario(Roles? rol, bool autenticado = true, bool incluirNombre = true)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                if (incluirNombre)
                    claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identidad)
            };

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ClienteAsesorController),
                    ActionName = "Test"
                }
            };
        }

        private static ClienteAsesorDto CrearDto(int id = 0) => new()
        {
            Id = id,
            Nombre = "Establecimiento La Esperanza",
            CUIT = "20-12345678-9",
            Contacto = "Juan Pérez",
            Email = "juan@campo.com",
            Telefono = "+54 11 5555-5555",
            Activo = true,
            Observacion = "Observación",
            CantidadCampos = 1,
            SuperficieTotalHectareas = 12m,
            Campos = new List<CampoAsignadoDto>
            {
                new() { Id = 10, Nombre = "Campo Uno", SuperficieHectareas = 12m }
            }
        };

        private static ClienteAsesor CrearEntidad(int id = 1) => new()
        {
            Id = id,
            IdLicencia = 1,
            Nombre = "Establecimiento La Esperanza",
            Activo = true
        };

        // ============================================================
        // Index y lecturas
        // ============================================================

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_ConRolPermitido_DevuelveVista(Roles rol)
        {
            ConfigurarUsuario(rol);

            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Fact]
        public void Index_SinRol_EsRechazado()
        {
            ConfigurarUsuario(null);

            Assert.Throws<AccessViolationException>(() => _controller.Index());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Listar_ConRolDeLectura_DevuelveListado(Roles rol)
        {
            ConfigurarUsuario(rol);
            _service.Setup(s => s.ListarAsync(It.IsAny<bool?>()))
                .ReturnsAsync(OperationResult<List<ClienteAsesorDto>>.SuccessResult(new List<ClienteAsesorDto> { CrearDto(1) }));

            var result = await _controller.Listar(true);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            _service.Verify(s => s.ListarAsync(true), Times.Once);
        }

        [Theory]
        [InlineData(null)]
        public async Task Listar_SinRol_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar(null));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Listar_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ListarAsync(It.IsAny<bool?>()))
                .ReturnsAsync(OperationResult<List<ClienteAsesorDto>>.Failure("Error de prueba", "DATABASE_ERROR"));

            var result = await _controller.Listar(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de prueba", response.Message);
        }

        [Fact]
        public async Task Listar_CuandoServicioLanza_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.ListarAsync(It.IsAny<bool?>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Listar(null);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Listar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ListarAsync(It.IsAny<bool?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar(null));
        }

        [Fact]
        public async Task GetAll_ConOperador_DevuelveListado()
        {
            ConfigurarUsuario(Roles.Operador);
            _service.Setup(s => s.ListarAsync(null))
                .ReturnsAsync(OperationResult<List<ClienteAsesorDto>>.SuccessResult(new List<ClienteAsesorDto> { CrearDto(1) }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
        }

        [Fact]
        public async Task GetAll_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ListarAsync(null))
                .ReturnsAsync(OperationResult<List<ClienteAsesorDto>>.Failure("Error", "DATABASE_ERROR"));

            Assert.IsType<BadRequestObjectResult>(await _controller.GetAll());
        }

        [Fact]
        public async Task GetAll_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.ListarAsync(null))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetAll();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetAll_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ListarAsync(null))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());
        }

        [Fact]
        public async Task GetById_Exitoso_DevuelveCliente()
        {
            _service.Setup(s => s.ObtenerAsync(5))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.SuccessResult(CrearDto(5)));

            var result = await _controller.GetById(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal(12m, response.Object.SuperficieTotalHectareas);
        }

        [Fact]
        public async Task GetById_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.ObtenerAsync(5))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("No existe", "NOT_FOUND"));

            Assert.IsType<NotFoundObjectResult>(await _controller.GetById(5));
        }

        [Fact]
        public async Task GetById_OtroError_DevuelveBadRequest()
        {
            _service.Setup(s => s.ObtenerAsync(5))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("Error", "DATABASE_ERROR"));

            Assert.IsType<BadRequestObjectResult>(await _controller.GetById(5));
        }

        [Fact]
        public async Task GetById_SinRol_EsRechazado()
        {
            ConfigurarUsuario(null);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(5));
        }

        [Fact]
        public async Task GetById_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.ObtenerAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetById(5);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetById_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(5));
        }

        [Fact]
        public async Task ObtenerCampos_Exitoso_DevuelveListado()
        {
            _service.Setup(s => s.ObtenerCamposDisponiblesAsync())
                .ReturnsAsync(OperationResult<List<CampoAsignadoDto>>.SuccessResult(new List<CampoAsignadoDto>
                {
                    new() { Id = 10, Nombre = "Campo Uno", SuperficieHectareas = 12m }
                }));

            var result = await _controller.ObtenerCampos();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoAsignadoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
        }

        [Fact]
        public async Task ObtenerCampos_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ObtenerCamposDisponiblesAsync())
                .ReturnsAsync(OperationResult<List<CampoAsignadoDto>>.Failure("Error", "DATABASE_ERROR"));

            Assert.IsType<BadRequestObjectResult>(await _controller.ObtenerCampos());
        }

        [Fact]
        public async Task ObtenerCampos_SinRol_EsRechazado()
        {
            ConfigurarUsuario(null);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ObtenerCampos());
        }

        [Fact]
        public async Task ObtenerCampos_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.ObtenerCamposDisponiblesAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.ObtenerCampos();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task ObtenerCampos_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerCamposDisponiblesAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ObtenerCampos());
        }

        // ============================================================
        // Create
        // ============================================================

        [Fact]
        public async Task Create_SinRolAdministrador_EsRechazado()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearDto()));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);

            var result = await _controller.Create(CrearDto());

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Create_ConRolPermitido_SaneaLaEntidadYDevuelveResumen(Roles rol)
        {
            ConfigurarUsuario(rol);
            ClienteAsesor? capturada = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<ClienteAsesor>()))
                .Callback<ClienteAsesor>(c => capturada = c)
                .ReturnsAsync(OperationResult<ClienteAsesor>.SuccessResult(CrearEntidad(7)));
            _service.Setup(s => s.ObtenerAsync(7))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.SuccessResult(CrearDto(7)));

            var result = await _controller.Create(CrearDto());

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Null(capturada.RegistrationDate);
            Assert.Null(capturada.RegistrationUser);
            Assert.Equal("Establecimiento La Esperanza", capturada.Nombre);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(7, response.Object!.Id);
        }

        [Fact]
        public async Task Create_ConDtoNulo_DevuelveBadRequest()
        {
            var result = await _controller.Create(null!);

            Assert.IsType<BadRequestObjectResult>(result);
            _service.Verify(s => s.CreateAsync(It.IsAny<ClienteAsesor>()), Times.Never);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<ClienteAsesor>()))
                .ReturnsAsync(OperationResult<ClienteAsesor>.Failure("Nombre inválido", "VALIDATION_ERROR"));

            var result = await _controller.Create(CrearDto());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Nombre inválido", response.Message);
        }

        [Fact]
        public async Task Create_CuandoResumenFalla_UsaMapeoDirecto()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<ClienteAsesor>()))
                .ReturnsAsync(OperationResult<ClienteAsesor>.SuccessResult(CrearEntidad(7)));
            _service.Setup(s => s.ObtenerAsync(7))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.Create(CrearDto());

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Establecimiento La Esperanza", response.Object!.Nombre);
        }

        [Fact]
        public async Task Create_CuandoServicioLanza_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<ClienteAsesor>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Create(CrearDto());

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Create_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<ClienteAsesor>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearDto()));
        }

        // ============================================================
        // Update
        // ============================================================

        [Fact]
        public async Task Update_SinRolAdministrador_EsRechazado()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(CrearDto(5)));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);

            Assert.IsType<RedirectToActionResult>(await _controller.Update(CrearDto(5)));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_Exitoso_ActualizaYDevuelveResumen()
        {
            ClienteAsesor? capturada = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .Callback<ClienteAsesor>(c => capturada = c)
                .ReturnsAsync(OperationResult<ClienteAsesor>.SuccessResult(CrearEntidad(5)));
            _service.Setup(s => s.ObtenerAsync(5))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.SuccessResult(CrearDto(5)));

            var result = await _controller.Update(CrearDto(5));

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturada);
            Assert.Equal(5, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(5, response.Object!.Id);
        }

        [Fact]
        public async Task Update_CuandoResumenFalla_UsaMapeoDirecto()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .ReturnsAsync(OperationResult<ClienteAsesor>.SuccessResult(CrearEntidad(5)));
            _service.Setup(s => s.ObtenerAsync(5))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.Update(CrearDto(5));

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.Equal("Establecimiento La Esperanza", response.Object!.Nombre);
        }

        [Fact]
        public async Task Update_DtoNuloOIdInvalido_DevuelveBadRequest()
        {
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(null!));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(CrearDto(0)));
            _service.Verify(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()), Times.Never);
        }

        [Fact]
        public async Task Update_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .ReturnsAsync(OperationResult<ClienteAsesor>.Failure("No existe", "NOT_FOUND"));

            Assert.IsType<NotFoundObjectResult>(await _controller.Update(CrearDto(5)));
        }

        [Fact]
        public async Task Update_ErrorDeValidacion_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .ReturnsAsync(OperationResult<ClienteAsesor>.Failure("Inválido", "VALIDATION_ERROR"));

            Assert.IsType<BadRequestObjectResult>(await _controller.Update(CrearDto(5)));
        }

        [Fact]
        public async Task Update_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Update(CrearDto(5));

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task Update_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<ClienteAsesor>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(CrearDto(5)));
        }

        // ============================================================
        // Delete
        // ============================================================

        [Fact]
        public async Task Delete_SinRolAdministrador_EsRechazado()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(5));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Delete_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);

            Assert.IsType<RedirectToActionResult>(await _controller.Delete(5));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Delete_Exitoso_DevuelveOk()
        {
            _service.Setup(s => s.DeleteAsync(5)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.Delete(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
        }

        [Fact]
        public async Task Delete_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            Assert.IsType<NotFoundObjectResult>(await _controller.Delete(5));
        }

        [Fact]
        public async Task Delete_OtroError_DevuelveBadRequest()
        {
            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("Error", "DATABASE_ERROR"));

            Assert.IsType<BadRequestObjectResult>(await _controller.Delete(5));
        }

        [Fact]
        public async Task Delete_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.DeleteAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Delete(5);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task Delete_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.DeleteAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(5));
        }

        // ============================================================
        // AsignarCampo / QuitarCampo
        // ============================================================

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Asignacion_SinRolAdministrador_EsRechazada(bool asignar)
        {
            ConfigurarUsuario(Roles.Operador);
            var dto = new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 };

            if (asignar)
                await Assert.ThrowsAsync<AccessViolationException>(() => _controller.AsignarCampo(dto));
            else
                await Assert.ThrowsAsync<AccessViolationException>(() => _controller.QuitarCampo(dto));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task AsignarCampo_Exitoso_DevuelveResumen()
        {
            _service.Setup(s => s.AsignarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.SuccessResult(CrearDto(1)));

            var result = await _controller.AsignarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(1, response.Object!.CantidadCampos);
        }

        [Fact]
        public async Task QuitarCampo_Exitoso_DevuelveResumen()
        {
            _service.Setup(s => s.QuitarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.SuccessResult(CrearDto(1)));

            var result = await _controller.QuitarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
        }

        [Fact]
        public async Task Asignacion_DtoNulo_DevuelveBadRequest()
        {
            Assert.IsType<BadRequestObjectResult>(await _controller.AsignarCampo(null!));
            Assert.IsType<BadRequestObjectResult>(await _controller.QuitarCampo(null!));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task AsignarCampo_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.AsignarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("No existe", "NOT_FOUND"));

            Assert.IsType<NotFoundObjectResult>(
                await _controller.AsignarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task QuitarCampo_Validacion_DevuelveBadRequest()
        {
            _service.Setup(s => s.QuitarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("No asignado", "VALIDATION_ERROR"));

            Assert.IsType<BadRequestObjectResult>(
                await _controller.QuitarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task AsignarCampo_Validacion_DevuelveBadRequest()
        {
            _service.Setup(s => s.AsignarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("Ids inválidos", "VALIDATION_ERROR"));

            Assert.IsType<BadRequestObjectResult>(
                await _controller.AsignarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task QuitarCampo_NoEncontrado_DevuelveNotFound()
        {
            _service.Setup(s => s.QuitarCampoAsync(1, 10))
                .ReturnsAsync(OperationResult<ClienteAsesorDto>.Failure("No existe", "NOT_FOUND"));

            Assert.IsType<NotFoundObjectResult>(
                await _controller.QuitarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task AsignarCampo_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.AsignarCampoAsync(1, 10))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.AsignarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task QuitarCampo_CuandoServicioLanza_Devuelve500()
        {
            _service.Setup(s => s.QuitarCampoAsync(1, 10))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.QuitarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        }

        [Fact]
        public async Task AsignarCampo_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.AsignarCampoAsync(1, 10))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.AsignarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task QuitarCampo_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.QuitarCampoAsync(1, 10))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.QuitarCampo(new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 }));
        }

        [Fact]
        public async Task AsignarYQuitarCampo_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);
            var dto = new AsignacionCampoDto { IdCliente = 1, IdCampo = 10 };

            Assert.IsType<RedirectToActionResult>(await _controller.AsignarCampo(dto));
            Assert.IsType<RedirectToActionResult>(await _controller.QuitarCampo(dto));
            _service.VerifyNoOtherCalls();
        }

        // ============================================================
        // Atributos de seguridad / routing / DTO
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(ClienteAsesorController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();

            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        [Theory]
        [InlineData(nameof(ClienteAsesorController.Create))]
        [InlineData(nameof(ClienteAsesorController.Update))]
        [InlineData(nameof(ClienteAsesorController.Delete))]
        [InlineData(nameof(ClienteAsesorController.AsignarCampo))]
        [InlineData(nameof(ClienteAsesorController.QuitarCampo))]
        public void Escrituras_TienenValidateAntiForgeryToken(string nombreAccion)
        {
            var metodo = typeof(ClienteAsesorController).GetMethod(nombreAccion);

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Fact]
        public void Acciones_ConservanVerbosHttp()
        {
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.Listar))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.ObtenerCampos))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.GetAll))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.GetById))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.Create))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.Update))!
                .GetCustomAttribute<HttpPutAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.Delete))!
                .GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.AsignarCampo))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(ClienteAsesorController).GetMethod(nameof(ClienteAsesorController.QuitarCampo))!
                .GetCustomAttribute<HttpPostAttribute>());
        }

        [Fact]
        public void Dtos_NoExponenIdLicenciaNiAuditoria()
        {
            Assert.Null(typeof(ClienteAsesorDto).GetProperty("IdLicencia"));
            Assert.Null(typeof(ClienteAsesorDto).GetProperty("RegistrationUser"));
            Assert.Null(typeof(ClienteAsesorDto).GetProperty("RegistrationDate"));
            Assert.Null(typeof(AsignacionCampoDto).GetProperty("IdLicencia"));
        }
    }
}
