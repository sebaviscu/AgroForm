using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class ReporteCompartidoControllerTests
    {
        private readonly Mock<IReporteCompartidoService> _service = new();
        private readonly Mock<ILogger<ReporteCompartidoController>> _logger = new();
        private readonly ReporteCompartidoController _controller;

        public ReporteCompartidoControllerTests()
        {
            _controller = new ReporteCompartidoController(_logger.Object, _service.Object);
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
                    ControllerName = nameof(ReporteCompartidoController),
                    ActionName = "Test"
                }
            };
        }

        private static CrearReporteCompartidoDto CrearDto() => new()
        {
            Id = 5,
            Url = "https://localhost:7001/ReporteCompartido/Ver/token123",
            Token = "token123",
            FechaExpiracion = new DateTime(2027, 1, 21, 10, 0, 0),
            DiasVigencia = 30
        };

        private static ReporteCompartidoPublicoDto CrearPublicoDto() => new()
        {
            Token = "token123",
            NombreCampania = "Campaña 2025/26",
            FechaInicio = new DateTime(2026, 7, 1),
            FechaFin = new DateTime(2026, 12, 20),
            FechaExpiracion = new DateTime(2027, 1, 21),
            Marca = new MarcaAsesorPublicaDto
            {
                NombreComercial = "Asesor Agro",
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                LogoDataUri = "data:image/png;base64,AAAA"
            },
            SuperficieTotalHa = 100m,
            ToneladasProducidas = 350m,
            RendimientoPromedioHa = 3.5m,
            CostoTotalArs = 200000m,
            CostoTotalUsd = 200m,
            CostoPorHaArs = 2000m,
            CostoPorHaUsd = 2m,
            CostoPorToneladaArs = 571.43m,
            CostoPorToneladaUsd = 0.57m,
            MargenBrutoARS = 150000m,
            MargenBrutoUSD = 150m,
            RentabilidadProyectada = 75.5m,
            PrecioConfigurado = true,
            MargenDisponible = true,
            MensajeMargen = null,
            Cultivos = new List<ResumenCultivo>
            {
                new() { NombreCultivo = "Cultivo Soja", SuperficieHa = 100m, ToneladasProducidas = 350m, RendimientoHa = 3.5m, CostoTotalArs = 200000m, CostoTotalUsd = 200m }
            },
            Campos = new List<ResumenCampo>
            {
                new()
                {
                    IdCampo = 1,
                    NombreCampo = "Campo Norte",
                    SuperficieHa = 100m,
                    ToneladasProducidas = 350m,
                    CostoTotalArs = 200000m,
                    CostoTotalUsd = 200m,
                    Lotes = new List<ResumenLote>
                    {
                        new() { NombreLote = "Lote 1", Cultivo = "Soja", SuperficieHa = 100m, ToneladasProducidas = 350m, RendimientoHa = 3.5m, CostoTotalArs = 200000m, CostoTotalUsd = 200m }
                    }
                }
            }
        };

        // ============================================================
        // Crear
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Crear_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 }));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_SinHttpContext_RedirigeALogin()
        {
            _controller.ControllerContext = new ControllerContext();

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_ConUsuarioNulo_RedirigeALogin()
        {
            var httpContext = new Mock<HttpContext>();
            httpContext.SetupGet(h => h.User).Returns((ClaimsPrincipal)null!);
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext.Object,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ReporteCompartidoController),
                    ActionName = "Test"
                }
            };

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_ConIdentityNula_RedirigeALogin()
        {
            _controller.HttpContext.User = new ClaimsPrincipal();

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_SinClaimDeNombre_UsaUserNameVacio()
        {
            ConfigurarUsuario(Roles.Administrador, incluirNombre: false);
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<CrearReporteCompartidoDto>.SuccessResult(CrearDto()));

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CrearReporteCompartidoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Enlace de cierre creado correctamente.", response.Message);
            var vm = Assert.IsType<CrearReporteCompartidoVM>(response.Object);
            Assert.Equal(5, vm.Id);
            Assert.Equal("token123", vm.Token);
            Assert.Equal("https://localhost:7001/ReporteCompartido/Ver/token123", vm.Url);
            Assert.Equal(30, vm.DiasVigencia);
            _service.Verify(s => s.CrearAsync(1, (int?)null, (string?)null), Times.Once);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Crear_ConRolPermitido_UsaIdCampaniaYDiasYNoUsaHostDelRequest(Roles rol)
        {
            ConfigurarUsuario(rol);
            _controller.HttpContext.Request.Host = new HostString("host-malicioso.example");
            int? campaniaCapturada = null;
            int? diasCapturados = null;
            string? urlBaseCapturada = null;
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()))
                .Callback<int, int?, string?>((idCampania, dias, urlBase) =>
                {
                    campaniaCapturada = idCampania;
                    diasCapturados = dias;
                    urlBaseCapturada = urlBase;
                })
                .ReturnsAsync(OperationResult<CrearReporteCompartidoDto>.SuccessResult(CrearDto()));

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1, DiasVigencia = 15 });

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.Equal(1, campaniaCapturada);
            Assert.Equal(15, diasCapturados);
            Assert.Null(urlBaseCapturada);
            var response = Assert.IsType<GenericResponse<CrearReporteCompartidoVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.IsType<CrearReporteCompartidoVM>(response.Object);
            Assert.Equal(5, vm.Id);
            Assert.Equal("token123", vm.Token);
            Assert.Equal("https://localhost:7001/ReporteCompartido/Ver/token123", vm.Url);
            Assert.Equal(30, vm.DiasVigencia);
            Assert.Equal(new DateTime(2027, 1, 21, 10, 0, 0), vm.FechaExpiracion);
        }

        [Fact]
        public async Task Crear_ConRequestNulo_DevuelveBadRequest()
        {
            var result = await _controller.Crear(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CrearReporteCompartidoVM>>(bad.Value);
            Assert.False(response.Success);
            _service.Verify(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()), Times.Never);
        }

        [Fact]
        public async Task Crear_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<CrearReporteCompartidoDto>.Failure("Campaña sin reporte", "VALIDATION_ERROR"));

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CrearReporteCompartidoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Campaña sin reporte", response.Message);
        }

        [Fact]
        public async Task Crear_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Crear_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<string?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Crear(new CrearReporteCompartidoRequest { IdCampania = 1 }));
        }

        // ============================================================
        // Listar
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Listar_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar(1));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Listar_Exitoso_DevuelveItemsMapeados()
        {
            var items = new List<ReporteCompartidoItemDto>
            {
                new() { Id = 1, FechaCreacion = new DateTime(2026, 12, 1), FechaExpiracion = new DateTime(2026, 12, 31), Revocado = false, Estado = "Activo" },
                new() { Id = 2, FechaCreacion = new DateTime(2026, 11, 1), FechaExpiracion = new DateTime(2026, 11, 30), Revocado = true, Estado = "Revocado" }
            };
            _service.Setup(s => s.ListarAsync(1))
                .ReturnsAsync(OperationResult<List<ReporteCompartidoItemDto>>.SuccessResult(items));

            var result = await _controller.Listar(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<ReporteCompartidoItemVM>>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Count);
            Assert.Equal(1, response.Object[0].Id);
            Assert.Equal("Activo", response.Object[0].Estado);
            Assert.True(response.Object[1].Revocado);
            Assert.Equal("Revocado", response.Object[1].Estado);
        }

        [Fact]
        public async Task Listar_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ListarAsync(1))
                .ReturnsAsync(OperationResult<List<ReporteCompartidoItemDto>>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.Listar(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<ReporteCompartidoItemVM>>>(bad.Value);
            Assert.False(response.Success);
        }

        [Fact]
        public async Task Listar_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.ListarAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Listar(1);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Listar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ListarAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Listar(1));
        }

        // ============================================================
        // Revocar
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Revocar_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 }));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Revocar_Exitoso_DevuelveMensaje()
        {
            _service.Setup(s => s.RevocarAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.Contains("revocado", response.Message!, StringComparison.OrdinalIgnoreCase);
            _service.Verify(s => s.RevocarAsync(1), Times.Once);
        }

        [Fact]
        public async Task Revocar_ConRequestNulo_DevuelveBadRequest()
        {
            var result = await _controller.Revocar(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(bad.Value);
            Assert.False(response.Success);
            _service.Verify(s => s.RevocarAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Revocar_CuandoNoExiste_DevuelveNotFound()
        {
            _service.Setup(s => s.RevocarAsync(1))
                .ReturnsAsync(OperationResult.Failure("El enlace no existe o no pertenece a su licencia.", "NOT_FOUND"));

            var result = await _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 });

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(notFound.Value);
            Assert.False(response.Success);
        }

        [Fact]
        public async Task Revocar_CuandoServicioDevuelveOtroError_DevuelveBadRequest()
        {
            _service.Setup(s => s.RevocarAsync(1))
                .ReturnsAsync(OperationResult.Failure("Error de base", "DATABASE_ERROR"));

            var result = await _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(bad.Value);
            Assert.False(response.Success);
        }

        [Fact]
        public async Task Revocar_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.RevocarAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Revocar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.RevocarAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Revocar(new RevocarReporteCompartidoRequest { Id = 1 }));
        }

        // ============================================================
        // Ver (público)
        // ============================================================

        [Fact]
        public async Task Ver_ConTokenValido_DevuelveVistaConVmYHeaders()
        {
            _service.Setup(s => s.ObtenerParaVerAsync("token123"))
                .ReturnsAsync(OperationResult<ReporteCompartidoPublicoDto>.SuccessResult(CrearPublicoDto()));

            var result = await _controller.Ver("token123");

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ReporteCompartidoVerVM>(view.Model);
            Assert.Equal("token123", vm.Token);
            Assert.Equal("Campaña 2025/26", vm.NombreCampania);
            Assert.Equal("Asesor Agro", vm.Marca.NombreComercial);
            Assert.Equal("data:image/png;base64,AAAA", vm.Marca.LogoDataUri);
            Assert.Equal(100m, vm.SuperficieTotalHa);
            Assert.Equal(350m, vm.ToneladasProducidas);
            Assert.Equal(200000m, vm.CostoTotalArs);
            Assert.Equal(150000m, vm.MargenBrutoARS);
            Assert.Equal(150m, vm.MargenBrutoUSD);
            Assert.Equal(75.5m, vm.RentabilidadProyectada);
            Assert.True(vm.PrecioConfigurado);
            Assert.True(vm.MargenDisponible);
            Assert.Null(vm.MensajeMargen);
            Assert.Single(vm.Cultivos);
            Assert.Single(vm.Campos);
            Assert.Single(vm.Campos[0].Lotes);
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Ver_ConTokenInvalido_DevuelveNotFoundGenericoConHeaders()
        {
            _service.Setup(s => s.ObtenerParaVerAsync("token-malo"))
                .ReturnsAsync(OperationResult<ReporteCompartidoPublicoDto>.Failure("El enlace no existe o ya no está disponible.", "NOT_FOUND"));

            var result = await _controller.Ver("token-malo");

            Assert.IsType<NotFoundResult>(result);
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Ver_CuandoServicioDevuelveErrorInesperado_Devuelve500Generico()
        {
            _service.Setup(s => s.ObtenerParaVerAsync("token123"))
                .ReturnsAsync(OperationResult<ReporteCompartidoPublicoDto>.Failure("El enlace no existe o ya no está disponible.", "DATABASE_ERROR"));

            var result = await _controller.Ver("token123");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("enlace", response.Message!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Ver_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.ObtenerParaVerAsync("token123"))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Ver("token123");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Ver_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerParaVerAsync("token123"))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Ver("token123"));
        }

        // ============================================================
        // Descargar (público)
        // ============================================================

        [Fact]
        public async Task Descargar_ConTokenValido_DevuelvePdfConHeaders()
        {
            var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
            _service.Setup(s => s.ObtenerPdfAsync("token123"))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(pdf));

            var result = await _controller.Descargar("token123");

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal(pdf, file.FileContents);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("cierre-campania.pdf", file.FileDownloadName);
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
        }

        [Fact]
        public async Task Descargar_ConTokenInvalido_DevuelveNotFoundGenerico()
        {
            _service.Setup(s => s.ObtenerPdfAsync("token-malo"))
                .ReturnsAsync(OperationResult<byte[]>.Failure("El enlace no existe o ya no está disponible.", "NOT_FOUND"));

            var result = await _controller.Descargar("token-malo");

            Assert.IsType<NotFoundResult>(result);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Descargar_CuandoPdfFalla_Devuelve500Generico()
        {
            _service.Setup(s => s.ObtenerPdfAsync("token123"))
                .ReturnsAsync(OperationResult<byte[]>.Failure("No se pudo generar el PDF.", "PDF_ERROR"));

            var result = await _controller.Descargar("token123");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("PDF", response.Message!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Descargar_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.ObtenerPdfAsync("token123"))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Descargar("token123");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Descargar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerPdfAsync("token123"))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Descargar("token123"));
        }

        // ============================================================
        // Atributos de seguridad / routing
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(ReporteCompartidoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();

            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        [Theory]
        [InlineData(nameof(ReporteCompartidoController.Ver))]
        [InlineData(nameof(ReporteCompartidoController.Descargar))]
        public void AccionesPublicas_TienenAllowAnonymousYHttpGetConToken(string nombreAccion)
        {
            var metodo = typeof(ReporteCompartidoController).GetMethod(nombreAccion);

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<AllowAnonymousAttribute>());
            var httpGet = metodo.GetCustomAttribute<HttpGetAttribute>();
            Assert.NotNull(httpGet);
            Assert.Equal("{token}", httpGet!.Template);
            var rateLimit = metodo.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.NotNull(rateLimit);
            Assert.Equal(RateLimitPolicies.Reportes, rateLimit!.PolicyName);
        }

        [Theory]
        [InlineData(nameof(ReporteCompartidoController.Crear))]
        [InlineData(nameof(ReporteCompartidoController.Revocar))]
        public void Escrituras_TienenValidateAntiForgeryTokenYPost(string nombreAccion)
        {
            var metodo = typeof(ReporteCompartidoController).GetMethod(nombreAccion);

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
        }

        [Fact]
        public void Listar_EsHttpGet()
        {
            var metodo = typeof(ReporteCompartidoController).GetMethod(nameof(ReporteCompartidoController.Listar));

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpGetAttribute>());
        }
    }
}
