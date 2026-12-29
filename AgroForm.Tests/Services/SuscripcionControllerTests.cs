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
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuscripcionControllerTests
    {
        private readonly Mock<ISuscripcionMercadoPagoService> _service = new();

        private SuscripcionController CrearController(
            Roles? rol = Roles.Administrador,
            bool autenticado = true,
            string? licenciaClaim = "1")
        {
            var controller = new SuscripcionController(
                Mock.Of<ILogger<SuscripcionController>>(),
                _service.Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            if (licenciaClaim != null)
                claims.Add(new Claim("Licencia", licenciaClaim));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(Array.Empty<Claim>());

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            };

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(SuscripcionController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static EstadoSuscripcionDto EstadoDto() => new()
        {
            IdLicencia = 1,
            LicenciaActiva = true,
            PlanActualCodigo = PlanLicencia.CodigoPremium,
            PlanActualNombre = "Premium",
            IdPlanActual = 2,
            PlanesDisponibles = new List<PlanComercialDto>
            {
                new() { Id = 2, Codigo = PlanLicencia.CodigoPremium, Nombre = "Premium", PrecioMensual = 29900m }
            }
        };

        private static CheckoutSuscripcionDto CheckoutDto() => new()
        {
            IdSuscripcion = 5,
            PreapprovalId = "pre-5",
            ExternalReference = "licencia-1-abc",
            Estado = "pending",
            IdPlan = 2,
            Monto = 29900m,
            UrlCheckout = "https://mp.test/checkout"
        };

        private static SuscripcionMercadoPagoDto SuscripcionDto() => new()
        {
            Id = 5,
            IdLicencia = 1,
            IdPlan = 2,
            PreapprovalId = "pre-5",
            Estado = "authorized",
            Monto = 29900m,
            Moneda = "ARS"
        };

        private static PagoSuscripcionDto PagoDto() => new()
        {
            Id = 7,
            IdLicencia = 1,
            IdSuscripcion = 5,
            MpPaymentId = "pay-7",
            Estado = "approved",
            Importe = 29900m,
            Moneda = "ARS"
        };

        private static ReconciliarSuscripcionDto ReconciliarDto() => new()
        {
            Suscripcion = SuscripcionDto(),
            Pago = PagoDto(),
            Procesado = true
        };

        // ============================================================
        // Atributos y autorización
        // ============================================================

        [Fact]
        public void Controller_TieneAtributosDeSeguridadYRuta()
        {
            var authorize = typeof(SuscripcionController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();
            Assert.NotEmpty(authorize);
            Assert.All(authorize, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));

            var route = typeof(SuscripcionController).GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("[controller]/[action]", route!.Template);
            Assert.True(StartupPolicy.EsRutaAdminPermitida(new PathString("/Suscripcion/Listar")));
            Assert.False(StartupPolicy.EsRutaAdminPermitida(new PathString("/SuscripcionOtra")));
        }

        [Fact]
        public void Acciones_TienenVerbosHttpYAntiforgeryEnEscrituras()
        {
            Assert.NotNull(typeof(SuscripcionController).GetMethod(nameof(SuscripcionController.Estado))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(SuscripcionController).GetMethod(nameof(SuscripcionController.Listar))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(SuscripcionController).GetMethod(nameof(SuscripcionController.Pagos))!
                .GetCustomAttribute<HttpGetAttribute>());

            foreach (var accion in new[]
            {
                nameof(SuscripcionController.CrearCheckout),
                nameof(SuscripcionController.Cancelar),
                nameof(SuscripcionController.Pausar),
                nameof(SuscripcionController.Reconciliar)
            })
            {
                var metodo = typeof(SuscripcionController).GetMethod(accion);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }

        [Fact]
        public async Task Acciones_SinAutenticacion_LanzanUnauthorized()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.Estado());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Pausar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.Listar());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.Pagos());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                controller.Reconciliar(new ReconciliarSuscripcionRequest { IdSuscripcion = 1 }));
            _service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task AccionesAdmin_SinRolAdministradorSonRechazadas(Roles? rol)
        {
            var controller = CrearController(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Estado());
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 }));
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Pausar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            _service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task AccionesSuperAdmin_SinRolSuperAdminSonRechazadas(Roles? rol)
        {
            var controller = CrearController(rol, licenciaClaim: null);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Listar());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Pagos());
            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.Reconciliar(new ReconciliarSuscripcionRequest { IdSuscripcion = 1 }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Estado_ContextosNulos_DevuelveUnauthorized()
        {
            var sinHttpContext = CrearController();
            sinHttpContext.ControllerContext = new ControllerContext { HttpContext = null! };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sinHttpContext.Estado());

            var sinUser = CrearController();
            var httpSinUser = new Mock<HttpContext>();
            httpSinUser.SetupGet(h => h.User).Returns((ClaimsPrincipal)null!);
            sinUser.ControllerContext = new ControllerContext
            {
                HttpContext = httpSinUser.Object,
                ActionDescriptor = new ControllerActionDescriptor { ControllerName = nameof(SuscripcionController), ActionName = "Test" }
            };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sinUser.Estado());

            var sinIdentity = CrearController();
            sinIdentity.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() },
                ActionDescriptor = new ControllerActionDescriptor { ControllerName = nameof(SuscripcionController), ActionName = "Test" }
            };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sinIdentity.Estado());
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Estado_SinClaimDeNombre_UsaNombreVacio()
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<EstadoSuscripcionDto>.SuccessResult(EstadoDto()));
            var controller = CrearController();
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth");
            controller.HttpContext.User = new ClaimsPrincipal(identity);

            var result = await controller.Estado();

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<EstadoSuscripcionDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Estado de la suscripción obtenido correctamente.", body.Message);
            Assert.Equal(1, body.Object!.IdLicencia!.Value);
            Assert.True(body.Object.LicenciaActiva);
            Assert.Equal("Premium", body.Object.PlanActualNombre);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            _service.Verify(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()), Times.Once);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SuperAdmin_PasaValidacionAunqueNoTengaRolDeAdministrador()
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<EstadoSuscripcionDto>.SuccessResult(EstadoDto()));
            _service.Setup(s => s.CrearCheckoutAsync(It.IsAny<CrearCheckoutSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<CheckoutSuscripcionDto>.SuccessResult(CheckoutDto()));
            _service.Setup(s => s.CancelarAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(SuscripcionDto()));
            _service.Setup(s => s.PausarAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(SuscripcionDto()));
            _service.Setup(s => s.ListarAsync(null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionMercadoPagoDto>>.SuccessResult(new List<SuscripcionMercadoPagoDto>()));
            _service.Setup(s => s.ListarPagosAsync(null, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PagoSuscripcionDto>>.SuccessResult(new List<PagoSuscripcionDto>()));
            _service.Setup(s => s.ReconciliarAsync(It.IsAny<ReconciliarSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReconciliarSuscripcionDto>.SuccessResult(ReconciliarDto()));

            var controller = CrearController(Roles.SuperAdmin, licenciaClaim: null);

            var estadoOk = Assert.IsType<OkObjectResult>(await controller.Estado());
            var estadoBody = Assert.IsType<GenericResponse<EstadoSuscripcionDto>>(estadoOk.Value);
            Assert.True(estadoBody.Success);
            Assert.Equal("Premium", estadoBody.Object!.PlanActualNombre);
            _service.Verify(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()), Times.Once);

            var checkoutOk = Assert.IsType<OkObjectResult>(
                await controller.CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 }));
            var checkoutBody = Assert.IsType<GenericResponse<CheckoutSuscripcionDto>>(checkoutOk.Value);
            Assert.True(checkoutBody.Success);
            Assert.Equal("pre-5", checkoutBody.Object!.PreapprovalId);
            _service.Verify(s => s.CrearCheckoutAsync(
                It.Is<CrearCheckoutSuscripcionRequest>(r => r.IdPlan == 2 && r.CodigoPlan == null),
                It.IsAny<CancellationToken>()), Times.Once);

            var cancelarOk = Assert.IsType<OkObjectResult>(
                await controller.Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            var cancelarBody = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(cancelarOk.Value);
            Assert.True(cancelarBody.Success);
            Assert.Equal(5, cancelarBody.Object!.Id);
            Assert.Contains("cancelada", cancelarBody.Message);
            _service.Verify(s => s.CancelarAsync(1, It.IsAny<CancellationToken>()), Times.Once);

            var pausarOk = Assert.IsType<OkObjectResult>(
                await controller.Pausar(new AccionSuscripcionRequest { IdSuscripcion = 1 }));
            var pausarBody = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(pausarOk.Value);
            Assert.True(pausarBody.Success);
            Assert.Equal(5, pausarBody.Object!.Id);
            Assert.Contains("pausada", pausarBody.Message);
            _service.Verify(s => s.PausarAsync(1, It.IsAny<CancellationToken>()), Times.Once);

            var listarOk = Assert.IsType<OkObjectResult>(await controller.Listar());
            var listarBody = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(listarOk.Value);
            Assert.True(listarBody.Success);
            Assert.NotNull(listarBody.ListObject);
            Assert.Empty(listarBody.ListObject);
            _service.Verify(s => s.ListarAsync(null, null, null, It.IsAny<CancellationToken>()), Times.Once);

            var pagosOk = Assert.IsType<OkObjectResult>(await controller.Pagos());
            var pagosBody = Assert.IsType<GenericResponse<PagoSuscripcionDto>>(pagosOk.Value);
            Assert.True(pagosBody.Success);
            Assert.NotNull(pagosBody.ListObject);
            Assert.Empty(pagosBody.ListObject);
            _service.Verify(s => s.ListarPagosAsync(null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);

            var reconciliarOk = Assert.IsType<OkObjectResult>(
                await controller.Reconciliar(new ReconciliarSuscripcionRequest { IdSuscripcion = 1 }));
            var reconciliarBody = Assert.IsType<GenericResponse<ReconciliarSuscripcionDto>>(reconciliarOk.Value);
            Assert.True(reconciliarBody.Success);
            Assert.True(reconciliarBody.Object!.Procesado);
            Assert.Equal(7, reconciliarBody.Object.Pago!.Id);
            _service.Verify(s => s.ReconciliarAsync(
                It.Is<ReconciliarSuscripcionRequest>(r => r.IdSuscripcion == 1),
                It.IsAny<CancellationToken>()), Times.Once);

            _service.VerifyNoOtherCalls();
        }

        // ============================================================
        // Estado
        // ============================================================

        [Fact]
        public async Task Estado_Exitoso_DevuelveDtoSinCache()
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<EstadoSuscripcionDto>.SuccessResult(EstadoDto()));
            var controller = CrearController();

            var result = await controller.Estado();

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<EstadoSuscripcionDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Premium", body.Object!.PlanActualNombre);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Theory]
        [InlineData("NOT_FOUND", 404)]
        [InlineData("FORBIDDEN", 403)]
        [InlineData("NO_LICENSE", 403)]
        [InlineData("VALIDATION_ERROR", 400)]
        [InlineData("LICENCIA_INACTIVA", 409)]
        [InlineData("SUSCRIPCION_ACTIVA", 409)]
        [InlineData("CONFIGURATION_ERROR", 503)]
        [InlineData("MERCADO_PAGO_ERROR", 502)]
        [InlineData("DATABASE_ERROR", 500)]
        [InlineData("DESCONOCIDO", 500)]
        public async Task Estado_ErroresDelServicio_MapeanCodigoHttp(string errorCode, int statusEsperado)
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<EstadoSuscripcionDto>.Failure("mensaje", errorCode));
            var controller = CrearController();

            var result = await controller.Estado();

            int status;
            GenericResponse<EstadoSuscripcionDto> body;
            if (result is ObjectResult objectResult)
            {
                status = objectResult.StatusCode ?? 0;
                body = Assert.IsType<GenericResponse<EstadoSuscripcionDto>>(objectResult.Value);
            }
            else
            {
                var bad = Assert.IsType<BadRequestObjectResult>(result);
                status = bad.StatusCode ?? 0;
                body = Assert.IsType<GenericResponse<EstadoSuscripcionDto>>(bad.Value);
            }
            Assert.Equal(statusEsperado, status);
            Assert.False(body.Success);
            Assert.Equal("mensaje", body.Message);
        }

        [Fact]
        public async Task Estado_ExcepcionesInesperadas_Devuelven500SinDetalle()
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle-privado"));
            var controller = CrearController();

            var result = await controller.Estado();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var body = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(body.Success);
            Assert.DoesNotContain("detalle-privado", body.Message);
        }

        [Fact]
        public async Task Estado_ExcepcionesDeSeguridad_SePropagan()
        {
            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().Estado());

            _service.Setup(s => s.ObtenerEstadoAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("sin sesión"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CrearController().Estado());
        }

        // ============================================================
        // CrearCheckout
        // ============================================================

        [Fact]
        public async Task CrearCheckout_RequestNulo_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await CrearController().CrearCheckout(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<GenericResponse<CheckoutSuscripcionDto>>(bad.Value);
            Assert.False(body.Success);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CrearCheckout_Exitoso_DevuelveCheckoutSinCache()
        {
            _service.Setup(s => s.CrearCheckoutAsync(
                    It.Is<CrearCheckoutSuscripcionRequest>(r => r.IdPlan == 2 && r.CodigoPlan == null),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<CheckoutSuscripcionDto>.SuccessResult(CheckoutDto()));
            var controller = CrearController();

            var result = await controller.CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<CheckoutSuscripcionDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("pre-5", body.Object!.PreapprovalId);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task CrearCheckout_ErrorYExcepcion_MapeanRespuesta()
        {
            _service.Setup(s => s.CrearCheckoutAsync(It.IsAny<CrearCheckoutSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<CheckoutSuscripcionDto>.Failure("Sin configurar", "CONFIGURATION_ERROR"));
            var error = await CrearController().CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });
            var objectResult = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);

            _service.Setup(s => s.CrearCheckoutAsync(It.IsAny<CrearCheckoutSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var excepcion = await CrearController().CrearCheckout(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });
            var objectEx = Assert.IsType<ObjectResult>(excepcion);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectEx.StatusCode);
            Assert.IsType<GenericResponse<object>>(objectEx.Value);
        }

        // ============================================================
        // Cancelar / Pausar
        // ============================================================

        [Fact]
        public async Task CancelarYPausar_RequestsInvalidos_DevuelvenBadRequestSinLlamarServicio()
        {
            var controller = CrearController();
            Assert.IsType<BadRequestObjectResult>(await controller.Cancelar(null));
            Assert.IsType<BadRequestObjectResult>(await controller.Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 0 }));
            Assert.IsType<BadRequestObjectResult>(await controller.Pausar(null));
            Assert.IsType<BadRequestObjectResult>(await controller.Pausar(new AccionSuscripcionRequest { IdSuscripcion = -1 }));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CancelarYPausar_Exitosos_DevuelvenMensajesDistintos()
        {
            _service.Setup(s => s.CancelarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(SuscripcionDto()));
            _service.Setup(s => s.PausarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(SuscripcionDto()));
            var controller = CrearController();

            var cancelar = await controller.Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 5 });
            var pausar = await controller.Pausar(new AccionSuscripcionRequest { IdSuscripcion = 5 });

            var cancelarBody = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(
                Assert.IsType<OkObjectResult>(cancelar).Value);
            var pausarBody = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(
                Assert.IsType<OkObjectResult>(pausar).Value);
            Assert.Contains("cancelada", cancelarBody.Message);
            Assert.Contains("pausada", pausarBody.Message);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task CancelarYPausar_ErroresYExcepciones()
        {
            _service.Setup(s => s.CancelarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.Failure("No existe", "NOT_FOUND"));
            var cancelarError = await CrearController().Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 5 });
            Assert.IsType<NotFoundObjectResult>(cancelarError);

            _service.Setup(s => s.PausarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionMercadoPagoDto>.Failure("No se pudo", "MERCADO_PAGO_ERROR"));
            var pausarError = await CrearController().Pausar(new AccionSuscripcionRequest { IdSuscripcion = 5 });
            var pausarObj = Assert.IsType<ObjectResult>(pausarError);
            Assert.Equal(StatusCodes.Status502BadGateway, pausarObj.StatusCode);

            _service.Setup(s => s.CancelarAsync(5, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            _service.Setup(s => s.PausarAsync(5, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            Assert.Equal(StatusCodes.Status500InternalServerError,
                Assert.IsType<ObjectResult>(await CrearController().Cancelar(new AccionSuscripcionRequest { IdSuscripcion = 5 })).StatusCode);
            Assert.Equal(StatusCodes.Status500InternalServerError,
                Assert.IsType<ObjectResult>(await CrearController().Pausar(new AccionSuscripcionRequest { IdSuscripcion = 5 })).StatusCode);
        }

        // ============================================================
        // Listar / Pagos
        // ============================================================

        [Fact]
        public async Task Listar_ExitosoYListaVacia_DevuelveListObjectSinCache()
        {
            _service.Setup(s => s.ListarAsync(1, "authorized", "texto", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionMercadoPagoDto>>.SuccessResult(
                    new List<SuscripcionMercadoPagoDto> { SuscripcionDto() }));
            var controller = CrearController(Roles.SuperAdmin);

            var result = await controller.Listar(1, "authorized", "texto");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Single(body.ListObject!);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());

            _service.Setup(s => s.ListarAsync(null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionMercadoPagoDto>>.SuccessResult(null!));
            var vacia = await CrearController(Roles.SuperAdmin).Listar();
            var bodyVacia = Assert.IsType<GenericResponse<SuscripcionMercadoPagoDto>>(
                Assert.IsType<OkObjectResult>(vacia).Value);
            Assert.NotNull(bodyVacia.ListObject);
            Assert.Empty(bodyVacia.ListObject);
        }

        [Fact]
        public async Task Listar_ErrorYExcepcion()
        {
            _service.Setup(s => s.ListarAsync(null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionMercadoPagoDto>>.Failure("No permitido", "FORBIDDEN"));
            var error = await CrearController(Roles.SuperAdmin).Listar();
            Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(error).StatusCode);

            _service.Setup(s => s.ListarAsync(null, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var ex = await CrearController(Roles.SuperAdmin).Listar();
            Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<ObjectResult>(ex).StatusCode);
        }

        [Fact]
        public async Task Pagos_ExitosoVacioErrorYExcepcion()
        {
            _service.Setup(s => s.ListarPagosAsync(1, 5, "approved", "texto", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PagoSuscripcionDto>>.SuccessResult(
                    new List<PagoSuscripcionDto> { PagoDto() }));
            var controller = CrearController(Roles.SuperAdmin);

            var result = await controller.Pagos(1, 5, "approved", "texto");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<PagoSuscripcionDto>>(ok.Value);
            Assert.Single(body.ListObject!);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());

            _service.Setup(s => s.ListarPagosAsync(null, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PagoSuscripcionDto>>.SuccessResult(null!));
            var vacia = await CrearController(Roles.SuperAdmin).Pagos();
            Assert.Empty(Assert.IsType<GenericResponse<PagoSuscripcionDto>>(
                Assert.IsType<OkObjectResult>(vacia).Value).ListObject!);

            _service.Setup(s => s.ListarPagosAsync(null, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PagoSuscripcionDto>>.Failure("Inválido", "VALIDATION_ERROR"));
            var error = await CrearController(Roles.SuperAdmin).Pagos();
            Assert.IsType<BadRequestObjectResult>(error);

            _service.Setup(s => s.ListarPagosAsync(null, null, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var ex = await CrearController(Roles.SuperAdmin).Pagos();
            Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<ObjectResult>(ex).StatusCode);
        }

        // ============================================================
        // Reconciliar
        // ============================================================

        [Fact]
        public async Task Reconciliar_RequestNulo_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await CrearController(Roles.SuperAdmin).Reconciliar(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ReconciliarSuscripcionDto>>(bad.Value);
            Assert.False(body.Success);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Reconciliar_ExitosoErrorYExcepcion()
        {
            _service.Setup(s => s.ReconciliarAsync(
                    It.Is<ReconciliarSuscripcionRequest>(r => r.PreapprovalId == "pre-5"),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReconciliarSuscripcionDto>.SuccessResult(ReconciliarDto()));
            var controller = CrearController(Roles.SuperAdmin);

            var result = await controller.Reconciliar(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-5" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ReconciliarSuscripcionDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.True(body.Object!.Procesado);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());

            _service.Setup(s => s.ReconciliarAsync(It.IsAny<ReconciliarSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReconciliarSuscripcionDto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(
                await CrearController(Roles.SuperAdmin).Reconciliar(new ReconciliarSuscripcionRequest { IdSuscripcion = 9 }));

            _service.Setup(s => s.ReconciliarAsync(It.IsAny<ReconciliarSuscripcionRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var ex = await CrearController(Roles.SuperAdmin).Reconciliar(new ReconciliarSuscripcionRequest { IdSuscripcion = 9 });
            Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<ObjectResult>(ex).StatusCode);
        }
    }
}
