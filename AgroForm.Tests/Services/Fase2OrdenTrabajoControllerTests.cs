using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2OrdenTrabajoControllerTests
    {
        private readonly Mock<IOrdenTrabajoService> _service = new();
        private readonly Mock<IOrdenTrabajoAdjuntoService> _adjuntoService = new();
        private readonly Mock<ILogger<OrdenTrabajoController>> _logger = new();
        private readonly OrdenTrabajoController _controller;

        public Fase2OrdenTrabajoControllerTests()
        {
            _controller = new OrdenTrabajoController(_logger.Object, _service.Object, _adjuntoService.Object);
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
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost", 7001);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(OrdenTrabajoController),
                    ActionName = "Test"
                }
            };
        }

        private static OrdenTrabajoDto CrearOrdenDto(int id = 5) => new()
        {
            Id = id,
            IdCampania = 1,
            CampaniaNombre = "Campaña 2026/27",
            IdCampo = 1,
            CampoNombre = "Campo Norte",
            IdLote = 1,
            LoteNombre = "Lote 1",
            TipoLabor = TipoActividadEnum.Pulverizacion,
            TipoLaborNombre = "Pulverizacion",
            FechaPlanificada = new DateOnly(2026, 12, 26),
            Estado = EstadoOrdenTrabajo.Borrador,
            EstadoNombre = "Borrador"
        };

        private static OrdenTrabajoPublicoDto CrearPublicoDto() => new()
        {
            Token = "token123",
            IdOrdenTrabajo = 5,
            IdCampania = 1,
            NombreCampania = "Campaña 2026/27",
            NombreCampo = "Campo Norte",
            NombreLote = "Lote 1",
            TipoLabor = TipoActividadEnum.Pulverizacion,
            TipoLaborNombre = "Pulverizacion",
            FechaPlanificada = new DateOnly(2026, 12, 26),
            Estado = EstadoOrdenTrabajo.Enviada,
            EstadoNombre = "Enviada",
            PermiteConfirmar = true,
            PuedeConfirmar = true,
            FechaExpiracion = new DateTime(2027, 1, 5, 10, 0, 0),
            FechaActual = new DateOnly(2026, 12, 26),
            Detalles = new List<OrdenTrabajoDetallePublicoDto>
            {
                new() { Producto = "Glifosato", Dosis = 2.5m, Unidad = "L", RegistroSENASA = "SENASA-123", PrincipioActivo = "Glifosato", CarenciaDias = 14, PeriodoReingresoHoras = 24 }
            }
        };

        // ============================================================
        // Atributos, verbos y seguridad
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(OrdenTrabajoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();
            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
            Assert.Equal("[controller]/[action]", typeof(OrdenTrabajoController)
                .GetCustomAttribute<RouteAttribute>()!.Template);
        }

        [Theory]
        [InlineData(nameof(OrdenTrabajoController.Ver), "Ver")]
        [InlineData(nameof(OrdenTrabajoController.Confirmar), "Confirmar")]
        public void AccionesPublicas_TienenAllowAnonymousTokenYRateLimit(string accion, string verbo)
        {
            var metodo = typeof(OrdenTrabajoController).GetMethod(accion);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<AllowAnonymousAttribute>());
            var http = verbo == "Ver"
                ? (object?)metodo.GetCustomAttribute<HttpGetAttribute>()
                : metodo.GetCustomAttribute<HttpPostAttribute>();
            Assert.NotNull(http);
            var template = verbo == "Ver"
                ? ((HttpGetAttribute)http!).Template
                : ((HttpPostAttribute)http!).Template;
            Assert.Equal("{token}", template);
            var rateLimit = metodo.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.NotNull(rateLimit);
            Assert.Equal(RateLimitPolicies.Reportes, rateLimit!.PolicyName);
        }

        [Fact]
        public void Confirmar_TieneValidateAntiForgeryToken()
        {
            var metodo = typeof(OrdenTrabajoController).GetMethod(nameof(OrdenTrabajoController.Confirmar));
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Theory]
        [InlineData(nameof(OrdenTrabajoController.Crear), "POST")]
        [InlineData(nameof(OrdenTrabajoController.Editar), "PUT")]
        [InlineData(nameof(OrdenTrabajoController.Enviar), "POST")]
        [InlineData(nameof(OrdenTrabajoController.Cancelar), "POST")]
        [InlineData(nameof(OrdenTrabajoController.CrearEnlace), "POST")]
        [InlineData(nameof(OrdenTrabajoController.RevocarEnlace), "POST")]
        public void Escrituras_TienenAntiforgeryYVerboCorrecto(string accion, string verbo)
        {
            var metodo = typeof(OrdenTrabajoController).GetMethod(accion);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            if (verbo == "PUT")
                Assert.NotNull(metodo.GetCustomAttribute<HttpPutAttribute>());
            else
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
        }

        [Theory]
        [InlineData(nameof(OrdenTrabajoController.Index))]
        [InlineData(nameof(OrdenTrabajoController.Listar))]
        [InlineData(nameof(OrdenTrabajoController.Obtener))]
        [InlineData(nameof(OrdenTrabajoController.ListarEnlaces))]
        [InlineData(nameof(OrdenTrabajoController.ExportarTrazabilidad))]
        [InlineData(nameof(OrdenTrabajoController.Pdf))]
        [InlineData(nameof(OrdenTrabajoController.ListarAdjuntos))]
        [InlineData(nameof(OrdenTrabajoController.DescargarAdjunto))]
        public void Lecturas_SonHttpGet(string accion)
        {
            var metodo = typeof(OrdenTrabajoController).GetMethod(accion);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpGetAttribute>());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_ConRolAutorizado_DevuelveVista(Roles rol)
        {
            ConfigurarUsuario(rol);
            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Theory]
        [InlineData(null)]
        public void Index_SinRolValido_LanzaAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);
            Assert.Throws<AccessViolationException>(() => _controller.Index());
        }

        [Fact]
        public void Index_SinHttpContext_RedirigeAlLogin()
        {
            _controller.ControllerContext = new ControllerContext();
            var result = _controller.Index();
            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        public async Task Operaciones_ConRolesOperativosPermitidosLleganAlServicio(Roles rol)
        {
            ConfigurarUsuario(rol);
            _service.Setup(s => s.ListarAsync())
                .ReturnsAsync(OperationResult<List<OrdenTrabajoDto>>.SuccessResult(new List<OrdenTrabajoDto>()));
            _service.Setup(s => s.ObtenerAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.SuccessResult(CrearOrdenDto(1)));
            _service.Setup(s => s.CrearAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.SuccessResult(CrearOrdenDto()));
            _service.Setup(s => s.EditarAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.SuccessResult(CrearOrdenDto()));
            _service.Setup(s => s.EnviarAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.SuccessResult(CrearOrdenDto(1)));
            _service.Setup(s => s.CancelarAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.SuccessResult(CrearOrdenDto(1)));
            _service.Setup(s => s.ListarEnlacesAsync(1))
                .ReturnsAsync(OperationResult<List<EnlaceOrdenTrabajoItemDto>>.SuccessResult(new List<EnlaceOrdenTrabajoItemDto>()));
            _service.Setup(s => s.CrearEnlaceAsync(1, true, 10))
                .ReturnsAsync(OperationResult<CrearEnlaceOrdenTrabajoDto>.SuccessResult(new CrearEnlaceOrdenTrabajoDto
                {
                    Id = 3,
                    IdOrdenTrabajo = 1,
                    Url = "https://app.test/OrdenTrabajo/Ver/token",
                    Token = "token",
                    DiasVigencia = 10,
                    PermiteConfirmar = true
                }));
            _service.Setup(s => s.RevocarEnlaceAsync(3)).ReturnsAsync(OperationResult.SuccessResult());

            var okListar = Assert.IsType<OkObjectResult>(await _controller.Listar());
            var responseListar = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okListar.Value);
            Assert.True(responseListar.Success);
            Assert.Equal("Órdenes de trabajo obtenidas correctamente.", responseListar.Message);
            Assert.NotNull(responseListar.ListObject);
            Assert.Empty(responseListar.ListObject!);

            var okObtener = Assert.IsType<OkObjectResult>(await _controller.Obtener(1));
            var responseObtener = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okObtener.Value);
            Assert.True(responseObtener.Success);
            Assert.Equal("Orden de trabajo encontrada.", responseObtener.Message);
            Assert.Equal(1, responseObtener.Object!.Id);

            var okCrear = Assert.IsType<OkObjectResult>(await _controller.Crear(CrearDto()));
            var responseCrear = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okCrear.Value);
            Assert.True(responseCrear.Success);
            Assert.Equal("Orden de trabajo creada correctamente.", responseCrear.Message);
            Assert.Equal(5, responseCrear.Object!.Id);

            var okEditar = Assert.IsType<OkObjectResult>(await _controller.Editar(CrearDto()));
            var responseEditar = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okEditar.Value);
            Assert.True(responseEditar.Success);
            Assert.Equal("Orden de trabajo actualizada correctamente.", responseEditar.Message);
            Assert.Equal(5, responseEditar.Object!.Id);

            var okEnviar = Assert.IsType<OkObjectResult>(
                await _controller.Enviar(new OrdenTrabajoAccionRequest { Id = 1 }));
            var responseEnviar = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okEnviar.Value);
            Assert.True(responseEnviar.Success);
            Assert.Equal("Orden de trabajo enviada correctamente.", responseEnviar.Message);
            Assert.Equal(1, responseEnviar.Object!.Id);

            var okCancelar = Assert.IsType<OkObjectResult>(
                await _controller.Cancelar(new OrdenTrabajoAccionRequest { Id = 1 }));
            var responseCancelar = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okCancelar.Value);
            Assert.True(responseCancelar.Success);
            Assert.Equal("Orden de trabajo cancelada correctamente.", responseCancelar.Message);
            Assert.Equal(1, responseCancelar.Object!.Id);

            var okEnlaces = Assert.IsType<OkObjectResult>(await _controller.ListarEnlaces(1));
            var responseEnlaces = Assert.IsType<GenericResponse<EnlaceOrdenTrabajoItemDto>>(okEnlaces.Value);
            Assert.True(responseEnlaces.Success);
            Assert.Equal("Enlaces de la orden obtenidos correctamente.", responseEnlaces.Message);
            Assert.NotNull(responseEnlaces.ListObject);
            Assert.Empty(responseEnlaces.ListObject!);

            var okCrearEnlace = Assert.IsType<OkObjectResult>(await _controller.CrearEnlace(new CrearEnlaceOrdenTrabajoRequest
            {
                IdOrdenTrabajo = 1,
                PermiteConfirmar = true,
                DiasVigencia = 10
            }));
            var responseCrearEnlace = Assert.IsType<GenericResponse<CrearEnlaceOrdenTrabajoDto>>(okCrearEnlace.Value);
            Assert.True(responseCrearEnlace.Success);
            Assert.Equal("Enlace de la orden de trabajo creado correctamente.", responseCrearEnlace.Message);
            Assert.Equal(3, responseCrearEnlace.Object!.Id);
            Assert.Equal("token", responseCrearEnlace.Object.Token);
            Assert.True(responseCrearEnlace.Object.PermiteConfirmar);

            var okRevocar = Assert.IsType<OkObjectResult>(
                await _controller.RevocarEnlace(new RevocarEnlaceOrdenTrabajoRequest { Id = 3 }));
            var responseRevocar = Assert.IsType<GenericResponse<object>>(okRevocar.Value);
            Assert.True(responseRevocar.Success);
            Assert.Equal("Enlace revocado correctamente.", responseRevocar.Message);

            _service.Verify(s => s.ListarAsync(), Times.Once);
            _service.Verify(s => s.ObtenerAsync(1), Times.Once);
            _service.Verify(s => s.CrearAsync(It.IsAny<OrdenTrabajoInputDto>()), Times.Once);
            _service.Verify(s => s.EditarAsync(It.IsAny<OrdenTrabajoInputDto>()), Times.Once);
            _service.Verify(s => s.EnviarAsync(1), Times.Once);
            _service.Verify(s => s.CancelarAsync(1), Times.Once);
            _service.Verify(s => s.ListarEnlacesAsync(1), Times.Once);
            _service.Verify(s => s.CrearEnlaceAsync(1, true, 10), Times.Once);
            _service.Verify(s => s.RevocarEnlaceAsync(3), Times.Once);
        }

        [Fact]
        public async Task Operador_SinRolValido_EsRechazadoEnTodasLasAcciones()
        {
            ConfigurarUsuario(null);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar());
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Obtener(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Crear(CrearDto()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Editar(CrearDto()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Enviar(new OrdenTrabajoAccionRequest { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Cancelar(new OrdenTrabajoAccionRequest { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.CrearEnlace(new CrearEnlaceOrdenTrabajoRequest { IdOrdenTrabajo = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ListarEnlaces(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.RevocarEnlace(new RevocarEnlaceOrdenTrabajoRequest { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ExportarTrazabilidad());
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Pdf(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.SubirAdjunto(null, 1, "croquis"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ListarAdjuntos(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.DescargarAdjunto(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.EliminarAdjunto(1));
            _service.VerifyNoOtherCalls();
            _adjuntoService.VerifyNoOtherCalls();
        }

        private static OrdenTrabajoInputDto CrearDto() => new()
        {
            Id = 5,
            IdCampo = 1,
            IdLote = 1,
            TipoLabor = TipoActividadEnum.Pulverizacion,
            FechaPlanificada = new DateOnly(2026, 12, 26),
            Detalles = new List<OrdenTrabajoDetalleDto>
            {
                new() { IdProducto = 1, Dosis = 2.5m, IdDeposito = 1 }
            }
        };

        // ============================================================
        // Errores y respuestas de acciones autenticadas
        // ============================================================

        [Fact]
        public async Task ListarYListarEnlaces_MapeanRespuestasYErrores()
        {
            _service.Setup(s => s.ListarAsync())
                .ReturnsAsync(OperationResult<List<OrdenTrabajoDto>>.SuccessResult(new List<OrdenTrabajoDto> { CrearOrdenDto() }));
            var ok = Assert.IsType<OkObjectResult>(await _controller.Listar());
            var response = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());

            _service.Setup(s => s.ListarAsync())
                .ReturnsAsync(OperationResult<List<OrdenTrabajoDto>>.Failure("Error", "DATABASE_ERROR"));
            var bad = Assert.IsType<BadRequestObjectResult>(await _controller.Listar());
            Assert.False(((GenericResponse<OrdenTrabajoDto>)bad.Value!).Success);

            _service.Setup(s => s.ListarAsync()).ThrowsAsync(new InvalidOperationException("secreto"));
            var error = Assert.IsType<ObjectResult>(await _controller.Listar());
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)error.Value!).Message);

            _service.Setup(s => s.ListarAsync()).ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var redirect = Assert.IsType<RedirectToActionResult>(await _controller.Listar());
            Assert.Equal("Login", redirect.ActionName);

            _service.Setup(s => s.ListarAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar());

            _service.Setup(s => s.ListarEnlacesAsync(1))
                .ReturnsAsync(OperationResult<List<EnlaceOrdenTrabajoItemDto>>.SuccessResult(new List<EnlaceOrdenTrabajoItemDto>
                {
                    new() { Id = 1, IdOrdenTrabajo = 1, Estado = "Activo", PermiteConfirmar = true }
                }));
            var okEnlaces = Assert.IsType<OkObjectResult>(await _controller.ListarEnlaces(1));
            var responseEnlaces = Assert.IsType<GenericResponse<EnlaceOrdenTrabajoItemDto>>(okEnlaces.Value);
            Assert.Single(responseEnlaces.ListObject!);

            _service.Setup(s => s.ListarEnlacesAsync(1))
                .ReturnsAsync(OperationResult<List<EnlaceOrdenTrabajoItemDto>>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.ListarEnlaces(1));

            _service.Setup(s => s.ListarEnlacesAsync(1))
                .ReturnsAsync(OperationResult<List<EnlaceOrdenTrabajoItemDto>>.Failure("Mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.ListarEnlaces(1));

            _service.Setup(s => s.ListarEnlacesAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));
            var errorEnlaces = Assert.IsType<ObjectResult>(await _controller.ListarEnlaces(1));
            Assert.Equal(StatusCodes.Status500InternalServerError, errorEnlaces.StatusCode);
        }

        [Fact]
        public async Task ObtenerYEscrituras_MapeanNotFoundConfiguracionValidacionYExcepciones()
        {
            _service.Setup(s => s.ObtenerAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Obtener(1));

            _service.Setup(s => s.ObtenerAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("Mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Obtener(1));

            _service.Setup(s => s.ObtenerAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.IsType<ObjectResult>(await _controller.Obtener(1));

            _service.Setup(s => s.CrearAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("Config", "CONFIGURATION_ERROR"));
            var config = Assert.IsType<ObjectResult>(await _controller.Crear(CrearDto()));
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, config.StatusCode);

            _service.Setup(s => s.EditarAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Editar(CrearDto()));

            _service.Setup(s => s.EnviarAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("Mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Enviar(new OrdenTrabajoAccionRequest { Id = 1 }));

            _service.Setup(s => s.CancelarAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Cancelar(new OrdenTrabajoAccionRequest { Id = 1 }));

            _service.Setup(s => s.CrearEnlaceAsync(1, false, null))
                .ReturnsAsync(OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure("Mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.CrearEnlace(new CrearEnlaceOrdenTrabajoRequest
            {
                IdOrdenTrabajo = 1,
                PermiteConfirmar = false
            }));

            _service.Setup(s => s.RevocarEnlaceAsync(1))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.RevocarEnlace(new RevocarEnlaceOrdenTrabajoRequest { Id = 1 }));

            _service.Setup(s => s.CrearAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ThrowsAsync(new InvalidOperationException("secreto"));
            var errorCrear = Assert.IsType<ObjectResult>(await _controller.Crear(CrearDto()));
            Assert.Equal(StatusCodes.Status500InternalServerError, errorCrear.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)errorCrear.Value!).Message);

            _service.Setup(s => s.CrearAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Crear(CrearDto()));
        }

        [Fact]
        public async Task Escrituras_ConRequestNulo_DevuelvenBadRequestSinLlamarAlServicio()
        {
            Assert.IsType<BadRequestObjectResult>(await _controller.Crear(null));
            Assert.IsType<BadRequestObjectResult>(await _controller.Editar(null));
            Assert.IsType<BadRequestObjectResult>(await _controller.Enviar(null));
            Assert.IsType<BadRequestObjectResult>(await _controller.Cancelar(null));
            Assert.IsType<BadRequestObjectResult>(await _controller.CrearEnlace(null));
            Assert.IsType<BadRequestObjectResult>(await _controller.RevocarEnlace(null));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ExportarTrazabilidad_DevuelveCsvYAplicaHeaders()
        {
            _service.Setup(s => s.ExportarTrazabilidadCsvAsync())
                .ReturnsAsync(OperationResult<string>.SuccessResult("Campania;Campo\nA;B\n"));

            var result = await _controller.ExportarTrazabilidad();

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
            Assert.Equal("trazabilidad-aplicaciones-senasa.csv", file.FileDownloadName);
            Assert.Contains("Campania;Campo", System.Text.Encoding.UTF8.GetString(file.FileContents));
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
        }

        [Fact]
        public async Task ExportarTrazabilidad_ErroresYExcepciones()
        {
            _service.Setup(s => s.ExportarTrazabilidadCsvAsync())
                .ReturnsAsync(OperationResult<string>.Failure("Error", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.ExportarTrazabilidad());

            _service.Setup(s => s.ExportarTrazabilidadCsvAsync())
                .ThrowsAsync(new InvalidOperationException("secreto"));
            var error = Assert.IsType<ObjectResult>(await _controller.ExportarTrazabilidad());
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)error.Value!).Message);

            _service.Setup(s => s.ExportarTrazabilidadCsvAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ExportarTrazabilidad());
        }

        [Fact]
        public void ObtenerSinAutenticacion_RedirigeAlLogin()
        {
            ConfigurarUsuario(null, autenticado: false);
            var result = _controller.Index();
            Assert.IsType<RedirectToActionResult>(result);
        }

        // ============================================================
        // Acciones públicas
        // ============================================================

        [Fact]
        public async Task Ver_ConTokenValido_DevuelveVistaYHeaders()
        {
            _service.Setup(s => s.ObtenerPublicoAsync("token123"))
                .ReturnsAsync(OperationResult<OrdenTrabajoPublicoDto>.SuccessResult(CrearPublicoDto()));

            var result = await _controller.Ver("token123");

            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsType<OrdenTrabajoPublicoDto>(view.Model);
            Assert.Equal("token123", model.Token);
            Assert.Equal("Campaña 2026/27", model.NombreCampania);
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("no-referrer", _controller.Response.Headers["Referrer-Policy"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
        }

        [Fact]
        public async Task Ver_TokenInvalidoDevuelveNotFoundGenericoYSinHeadersDeDatos()
        {
            _service.Setup(s => s.ObtenerPublicoAsync("malo"))
                .ReturnsAsync(OperationResult<OrdenTrabajoPublicoDto>.Failure("El enlace no existe o ya no está disponible.", "NOT_FOUND"));

            var result = await _controller.Ver("malo");

            Assert.IsType<NotFoundResult>(result);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Ver_ErrorInesperadoOExcepcion_Devuelve500SinDetalles()
        {
            _service.Setup(s => s.ObtenerPublicoAsync("token"))
                .ReturnsAsync(OperationResult<OrdenTrabajoPublicoDto>.Failure("detalle", "DATABASE_ERROR"));
            var objectResult = Assert.IsType<ObjectResult>(await _controller.Ver("token"));
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            Assert.DoesNotContain("detalle", ((GenericResponse<object>)objectResult.Value!).Message);

            ConfigurarUsuario(null);
            _service.Setup(s => s.ObtenerPublicoAsync("token"))
                .ThrowsAsync(new InvalidOperationException("secreto"));
            var error = Assert.IsType<ObjectResult>(await _controller.Ver("token"));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)error.Value!).Message);

            _service.Setup(s => s.ObtenerPublicoAsync("token"))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Ver("token"));
        }

        [Fact]
        public async Task Confirmar_Exitoso_DevuelveConfirmacion()
        {
            var dto = new ConfirmarOrdenTrabajoDto
            {
                IdOrdenTrabajo = 5,
                Estado = EstadoOrdenTrabajo.Confirmada,
                EstadoNombre = "Confirmada",
                IdLaborGenerada = 33,
                YaConfirmada = false,
                Mensaje = "Orden confirmada"
            };
            _service.Setup(s => s.ConfirmarAsync("token123", It.IsAny<ConfirmarOrdenTrabajoRequest?>()))
                .ReturnsAsync(OperationResult<ConfirmarOrdenTrabajoDto>.SuccessResult(dto));

            var result = await _controller.Confirmar("token123", new ConfirmarOrdenTrabajoRequest
            {
                FechaReal = new DateOnly(2026, 12, 26),
                Observaciones = "Ok"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ConfirmarOrdenTrabajoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(33, response.Object!.IdLaborGenerada);
            Assert.Equal("Orden confirmada", response.Message);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("no-referrer", _controller.Response.Headers["Referrer-Policy"].ToString());
        }

        [Fact]
        public async Task Confirmar_Errores_MapeanNotFoundValidacionY500()
        {
            _service.Setup(s => s.ConfirmarAsync("malo", null))
                .ReturnsAsync(OperationResult<ConfirmarOrdenTrabajoDto>.Failure("El enlace no existe o ya no está disponible.", "NOT_FOUND"));
            var notFound = Assert.IsType<NotFoundObjectResult>(await _controller.Confirmar("malo", null));
            Assert.False(((GenericResponse<ConfirmarOrdenTrabajoDto>)notFound.Value!).Success);

            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ReturnsAsync(OperationResult<ConfirmarOrdenTrabajoDto>.Failure("Campaña cerrada", "VALIDATION_ERROR"));
            var bad = Assert.IsType<BadRequestObjectResult>(await _controller.Confirmar("token", null));
            Assert.Equal("Campaña cerrada", ((GenericResponse<ConfirmarOrdenTrabajoDto>)bad.Value!).Message);

            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ReturnsAsync(OperationResult<ConfirmarOrdenTrabajoDto>.Failure("Error base", "DATABASE_ERROR"));
            var error = Assert.IsType<ObjectResult>(await _controller.Confirmar("token", null));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.False(((GenericResponse<ConfirmarOrdenTrabajoDto>)error.Value!).Success);

            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ThrowsAsync(new InvalidOperationException("secreto"));
            var exception = Assert.IsType<ObjectResult>(await _controller.Confirmar("token", null));
            Assert.Equal(StatusCodes.Status500InternalServerError, exception.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)exception.Value!).Message);

            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Confirmar("token", null));
        }

        [Fact]
        public async Task Confirmar_SinAutenticacionNoRedirige_DevuelveRespuestaPublica()
        {
            ConfigurarUsuario(null, autenticado: false);
            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ReturnsAsync(OperationResult<ConfirmarOrdenTrabajoDto>.Failure("No disponible", "NOT_FOUND"));

            var result = await _controller.Confirmar("token", null);

            Assert.IsType<NotFoundObjectResult>(result);
        }

        [Fact]
        public async Task Confirmar_ServicioLanzaUnauthorized_RedirigeAlLogin()
        {
            _service.Setup(s => s.ConfirmarAsync("token", null))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));

            var result = await _controller.Confirmar("token", null);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
        }

        // ============================================================
        // PDF y adjuntos
        // ============================================================

        private static IFormFile CrearArchivo(
            byte[] contenido,
            string nombre = "croquis.jpg",
            string contentType = "image/jpeg")
        {
            var mock = new Mock<IFormFile>();
            mock.SetupGet(f => f.Length).Returns(contenido.Length);
            mock.SetupGet(f => f.FileName).Returns(nombre);
            mock.SetupGet(f => f.ContentType).Returns(contentType);
            mock.Setup(f => f.OpenReadStream()).Returns(() => new MemoryStream(contenido));
            return mock.Object;
        }

        private static OrdenTrabajoAdjuntoDto CrearAdjuntoDto(int id = 9) => new()
        {
            Id = id,
            IdOrdenTrabajo = 5,
            Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
            NombreArchivo = "croquis.jpg",
            ContentType = "image/jpeg",
            TamanoBytes = 10
        };

        [Fact]
        public void PdfYAdjuntos_TienenAutorizacionVerbosYLimitesEsperados()
        {
            var tipo = typeof(OrdenTrabajoController);

            var pdf = tipo.GetMethod(nameof(OrdenTrabajoController.Pdf))!;
            Assert.NotNull(pdf.GetCustomAttribute<HttpGetAttribute>());

            var subir = tipo.GetMethod(nameof(OrdenTrabajoController.SubirAdjunto))!;
            Assert.NotNull(subir.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(subir.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            var sizeLimit = subir.GetCustomAttribute<RequestSizeLimitAttribute>();
            Assert.NotNull(sizeLimit);
            Assert.Equal(
                OrdenTrabajoAdjuntoService.LimiteBytesSolicitud,
                ((Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata)sizeLimit!).MaxRequestBodySize);
            var formLimits = subir.GetCustomAttribute<RequestFormLimitsAttribute>();
            Assert.NotNull(formLimits);
            Assert.Equal(OrdenTrabajoAdjuntoService.LimiteBytesSolicitud, formLimits!.MultipartBodyLengthLimit);

            var listar = tipo.GetMethod(nameof(OrdenTrabajoController.ListarAdjuntos))!;
            Assert.NotNull(listar.GetCustomAttribute<HttpGetAttribute>());

            var descargar = tipo.GetMethod(nameof(OrdenTrabajoController.DescargarAdjunto))!;
            Assert.NotNull(descargar.GetCustomAttribute<HttpGetAttribute>());

            var eliminar = tipo.GetMethod(nameof(OrdenTrabajoController.EliminarAdjunto))!;
            Assert.NotNull(eliminar.GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(eliminar.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        public async Task Pdf_ConRolesOperativos_DevuelveArchivoYHeaders(Roles rol)
        {
            ConfigurarUsuario(rol);
            var bytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
            _service.Setup(s => s.GenerarPdfAsync(5))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(bytes));

            var result = await _controller.Pdf(5);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("orden-trabajo-5.pdf", file.FileDownloadName);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
        }

        [Fact]
        public async Task Pdf_ErroresYExcepciones_MapeanRespuesta()
        {
            _service.Setup(s => s.GenerarPdfAsync(5))
                .ReturnsAsync(OperationResult<byte[]>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Pdf(5));

            _service.Setup(s => s.GenerarPdfAsync(5))
                .ReturnsAsync(OperationResult<byte[]>.Failure("Error PDF", "PDF_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Pdf(5));

            _service.Setup(s => s.GenerarPdfAsync(5))
                .ThrowsAsync(new InvalidOperationException("secreto"));
            var error = Assert.IsType<ObjectResult>(await _controller.Pdf(5));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("secreto", ((GenericResponse<object>)error.Value!).Message);

            _service.Setup(s => s.GenerarPdfAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Pdf(5));
        }

        [Fact]
        public async Task SubirAdjunto_SinArchivo_DevuelveBadRequestSinLlamarAlServicio()
        {
            var result = await _controller.SubirAdjunto(null, 5, "croquis");
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<GenericResponse<OrdenTrabajoAdjuntoDto>>(bad.Value);
            Assert.False(body.Success);
            _adjuntoService.VerifyNoOtherCalls();

            var vacio = await _controller.SubirAdjunto(CrearArchivo(Array.Empty<byte>()), 5, "croquis");
            Assert.IsType<BadRequestObjectResult>(vacio);
            _adjuntoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SubirAdjunto_Exitosa_DevuelveOkConDto()
        {
            var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0x00 };
            _adjuntoService.Setup(s => s.SubirAsync(
                    5, "croquis", "croquis.jpg", "image/jpeg",
                    It.IsAny<Stream>(), bytes.Length, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoAdjuntoDto>.SuccessResult(CrearAdjuntoDto()));

            var result = await _controller.SubirAdjunto(CrearArchivo(bytes), 5, "croquis");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<OrdenTrabajoAdjuntoDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal(9, body.Object!.Id);
            Assert.Equal("Adjunto subido correctamente.", body.Message);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("SAVE_FAILED", StatusCodes.Status503ServiceUnavailable)]
        public async Task SubirAdjunto_ErroresDelServicio_MapeanEstado(string errorCode, int status)
        {
            _adjuntoService.Setup(s => s.SubirAsync(
                    It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<Stream>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoAdjuntoDto>.Failure("Error adjunto", errorCode));

            var result = await _controller.SubirAdjunto(CrearArchivo(new byte[] { 1, 2, 3 }), 5, "croquis");

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var body = Assert.IsType<GenericResponse<OrdenTrabajoAdjuntoDto>>(objectResult.Value);
            Assert.False(body.Success);
            Assert.Equal("Error adjunto", body.Message);
        }

        [Fact]
        public async Task SubirAdjunto_Excepcion_Devuelve500SinDetalle()
        {
            _adjuntoService.Setup(s => s.SubirAsync(
                    It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<Stream>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle-secreto"));

            var result = await _controller.SubirAdjunto(CrearArchivo(new byte[] { 1, 2, 3 }), 5, "croquis");

            var body = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, body.StatusCode);
            Assert.DoesNotContain("detalle-secreto", ((GenericResponse<object>)body.Value!).Message);
        }

        [Fact]
        public async Task ListarAdjuntos_ExitosaYErrores()
        {
            _adjuntoService.Setup(s => s.ListarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.SuccessResult(
                    new List<OrdenTrabajoAdjuntoDto> { CrearAdjuntoDto() }));

            var ok = Assert.IsType<OkObjectResult>(await _controller.ListarAdjuntos(5));
            var body = Assert.IsType<GenericResponse<OrdenTrabajoAdjuntoDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Single(body.ListObject!);

            _adjuntoService.Setup(s => s.ListarAsync(6, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.ListarAdjuntos(6));

            _adjuntoService.Setup(s => s.ListarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ListarAdjuntos(7));
        }

        [Fact]
        public async Task DescargarAdjunto_ExitosaAplicaHeadersYErrores()
        {
            var bytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
            _adjuntoService.Setup(s => s.DescargarAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoAdjuntoDescargaDto>.SuccessResult(
                    new OrdenTrabajoAdjuntoDescargaDto
                    {
                        Id = 9,
                        IdOrdenTrabajo = 5,
                        Tipo = TiposAdjuntoOrdenTrabajo.Remito,
                        NombreArchivo = "remito.pdf",
                        ContentType = "application/pdf",
                        TamanoBytes = bytes.Length,
                        Contenido = bytes
                    }));

            var result = await _controller.DescargarAdjunto(9);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("remito.pdf", file.FileDownloadName);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());

            _adjuntoService.Setup(s => s.DescargarAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoAdjuntoDescargaDto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.DescargarAdjunto(10));

            _adjuntoService.Setup(s => s.DescargarAsync(11, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var error = Assert.IsType<ObjectResult>(await _controller.DescargarAdjunto(11));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("detalle", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task EliminarAdjunto_ExitosaYErrores()
        {
            _adjuntoService.Setup(s => s.EliminarAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var ok = Assert.IsType<OkObjectResult>(await _controller.EliminarAdjunto(9));
            var body = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal(9, body.Object);
            Assert.Equal("Adjunto eliminado correctamente.", body.Message);

            _adjuntoService.Setup(s => s.EliminarAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.EliminarAdjunto(10));

            _adjuntoService.Setup(s => s.EliminarAsync(11, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("Falla base", "DATABASE_ERROR"));
            var serviceError = Assert.IsAssignableFrom<ObjectResult>(await _controller.EliminarAdjunto(11));
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, serviceError.StatusCode);

            _adjuntoService.Setup(s => s.EliminarAsync(12, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var exception = Assert.IsType<ObjectResult>(await _controller.EliminarAdjunto(12));
            Assert.Equal(StatusCodes.Status500InternalServerError, exception.StatusCode);
            Assert.DoesNotContain("detalle", ((GenericResponse<object>)exception.Value!).Message);
        }
    }
}
