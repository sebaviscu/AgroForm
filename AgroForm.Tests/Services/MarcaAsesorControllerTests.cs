using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class MarcaAsesorControllerTests
    {
        private sealed class StubFormFile : IFormFile
        {
            public string ContentType { get; set; } = "image/png";
            public string ContentDisposition { get; set; } = string.Empty;
            public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
            public long Length { get; set; }
            public string Name { get; set; } = "logo";
            public string FileName { get; set; } = "logo.png";
            public Stream Stream { get; set; } = new MemoryStream();
            public void CopyTo(Stream target) => Stream.CopyTo(target);
            public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
                => Stream.CopyToAsync(target, cancellationToken);
            public Stream OpenReadStream() => Stream;
        }

        private sealed class StreamQueFalla : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new IOException("stream roto");
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private readonly Mock<IMarcaAsesorService> _service = new();
        private readonly Mock<ILogger<MarcaAsesorController>> _logger = new();
        private readonly MarcaAsesorController _controller;

        public MarcaAsesorControllerTests()
        {
            _controller = new MarcaAsesorController(_logger.Object, _service.Object);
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
                    ControllerName = nameof(MarcaAsesorController),
                    ActionName = "Test"
                }
            };
        }

        private static MarcaAsesorDto CrearDto() => new()
        {
            NombreComercial = "Agro Asesorías",
            EmailContacto = "asesor@test.local",
            TelefonoContacto = "+54 11 5555-1234",
            ColorPrimario = "#0D6EFD",
            ColorSecundario = "#6C757D",
            TextoPie = "Pie del informe",
            TieneLogo = true,
            LogoVersion = "abc123"
        };

        private static StubFormFile CrearArchivo(byte[]? contenido = null, string contentType = "image/png", string fileName = "logo.png", long? length = null)
        {
            var bytes = contenido ?? new byte[] { 1, 2, 3, 4 };
            return new StubFormFile
            {
                ContentType = contentType,
                FileName = fileName,
                Length = length ?? bytes.Length,
                Stream = new MemoryStream(bytes)
            };
        }

        // ============================================================
        // Index / Get
        // ============================================================

        [Fact]
        public void Index_DevuelveVista()
        {
            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Fact]
        public void Index_ConSuperAdmin_DevuelveVista()
        {
            ConfigurarUsuario(Roles.SuperAdmin);

            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public void Index_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            Assert.Throws<AccessViolationException>(() => _controller.Index());
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Get_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Get());
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Get_ConSuperAdmin_Permite()
        {
            ConfigurarUsuario(Roles.SuperAdmin);
            _service.Setup(s => s.ObtenerMarcaAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto()));

            var result = await _controller.Get();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Marca del asesor obtenida correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal("Agro Asesorías", response.Object!.NombreComercial);
            _service.Verify(s => s.ObtenerMarcaAsync(), Times.Once);
        }

        [Fact]
        public async Task Get_Exitoso_DevuelveGenericResponseConMarca()
        {
            _service.Setup(s => s.ObtenerMarcaAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto()));

            var result = await _controller.Get();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.IsType<MarcaAsesorVM>(response.Object);
            Assert.Equal("Agro Asesorías", vm.NombreComercial);
            Assert.Equal("asesor@test.local", vm.EmailContacto);
            Assert.Equal("+54 11 5555-1234", vm.TelefonoContacto);
            Assert.Equal("#0D6EFD", vm.ColorPrimario);
            Assert.Equal("#6C757D", vm.ColorSecundario);
            Assert.Equal("Pie del informe", vm.TextoPie);
            Assert.True(vm.TieneLogo);
            Assert.Equal("abc123", vm.LogoVersion);
        }

        [Fact]
        public async Task Get_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ObtenerMarcaAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure("Error de prueba", "DATABASE_ERROR"));

            var result = await _controller.Get();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de prueba", response.Message);
        }

        [Fact]
        public async Task Get_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.ObtenerMarcaAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Get();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Get_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerMarcaAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Get());
        }

        // ============================================================
        // Guardar
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Guardar_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" }));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Guardar_SinAutenticacion_RedirigeALogin()
        {
            ConfigurarUsuario(null, autenticado: false);

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Guardar_SinHttpContext_RedirigeALogin()
        {
            _controller.ControllerContext = new ControllerContext();

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Guardar_ConUsuarioNulo_RedirigeALogin()
        {
            var httpContext = new Mock<HttpContext>();
            httpContext.SetupGet(h => h.User).Returns((ClaimsPrincipal)null!);
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext.Object,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(MarcaAsesorController),
                    ActionName = "Test"
                }
            };

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Guardar_ConIdentityNula_RedirigeALogin()
        {
            _controller.HttpContext.User = new ClaimsPrincipal();

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Guardar_SinClaimDeNombre_UsaUserNameVacio()
        {
            ConfigurarUsuario(Roles.Administrador, incluirNombre: false);
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>()))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto()));

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Marca del asesor guardada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal("Agro Asesorías", response.Object!.NombreComercial);
            _service.Verify(s => s.GuardarAsync(
                It.Is<MarcaAsesorDto?>(d => d != null && d.NombreComercial == "Asesor"), null), Times.Once);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Guardar_ConRolPermitido_GuardaYDevuelveVm(Roles rol)
        {
            ConfigurarUsuario(rol);
            MarcaAsesorDto? capturado = null;
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>(), It.IsAny<int?>()))
                .Callback<MarcaAsesorDto?, int?>((dto, _) => capturado = dto)
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto()));

            var result = await _controller.Guardar(new MarcaAsesorVM
            {
                NombreComercial = "Agro Asesorías",
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                ColorPrimario = "#0D6EFD",
                ColorSecundario = "#6C757D",
                TextoPie = "Pie del informe"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturado);
            Assert.Equal("Agro Asesorías", capturado!.NombreComercial);
            Assert.Equal("asesor@test.local", capturado.EmailContacto);
            Assert.Equal("+54 11 5555-1234", capturado.TelefonoContacto);
            Assert.Equal("#0D6EFD", capturado.ColorPrimario);
            Assert.Equal("#6C757D", capturado.ColorSecundario);
            Assert.Equal("Pie del informe", capturado.TextoPie);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.IsType<MarcaAsesorVM>(response.Object);
            Assert.Equal("Agro Asesorías", vm.NombreComercial);
            Assert.Equal("#0D6EFD", vm.ColorPrimario);
            Assert.Equal("#6C757D", vm.ColorSecundario);
            Assert.Equal("Pie del informe", vm.TextoPie);
        }

        [Fact]
        public async Task Guardar_ConDtoNulo_DevuelveBadRequest()
        {
            var result = await _controller.Guardar(null);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.False(response.Success);
            _service.Verify(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>()), Times.Never);
        }

        [Fact]
        public async Task Guardar_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>()))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure("Nombre inválido", "VALIDATION_ERROR"));

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Nombre inválido", response.Message);
        }

        [Fact]
        public async Task Guardar_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Guardar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.Guardar(new MarcaAsesorVM { NombreComercial = "Asesor" }));
        }

        [Fact]
        public void MarcaAsesorVM_NoExponeIdLicenciaNiAuditoria()
        {
            Assert.Null(typeof(MarcaAsesorVM).GetProperty("IdLicencia"));
            Assert.Null(typeof(MarcaAsesorVM).GetProperty("RegistrationUser"));
            Assert.Null(typeof(MarcaAsesorVM).GetProperty("Id"));
        }

        // ============================================================
        // SubirLogo
        // ============================================================

        [Fact]
        public async Task SubirLogo_SinRolAdministrador_EsRechazado()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.SubirLogo(CrearArchivo()));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SubirLogo_ConArchivoNuloOVacio_DevuelveBadRequest()
        {
            var nulo = await _controller.SubirLogo(null);
            var vacio = await _controller.SubirLogo(CrearArchivo(Array.Empty<byte>()));

            Assert.IsType<BadRequestObjectResult>(nulo);
            Assert.IsType<BadRequestObjectResult>(vacio);
            _service.Verify(s => s.GuardarLogoAsync(It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
        }

        [Fact]
        public async Task SubirLogo_ConTamanoExcedido_DevuelveBadRequestSinLlamarAlServicio()
        {
            var archivo = CrearArchivo(new byte[] { 1 }, length: MarcaAsesorService.TamanoMaximoLogoBytes + 1);

            var result = await _controller.SubirLogo(archivo);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("KB", response.Message);
            _service.Verify(s => s.GuardarLogoAsync(It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
        }

        [Fact]
        public async Task SubirLogo_Exitoso_LeeBytesYDelegaEnServicio()
        {
            var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
            byte[]? contenidoCapturado = null;
            string? contentTypeCapturado = null;
            string? nombreCapturado = null;
            _service.Setup(s => s.GuardarLogoAsync(It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>()))
                .Callback<byte[]?, string?, string?, int?>((contenido, contentType, nombre, _) =>
                {
                    contenidoCapturado = contenido;
                    contentTypeCapturado = contentType;
                    nombreCapturado = nombre;
                })
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto()));

            var result = await _controller.SubirLogo(CrearArchivo(bytes, "image/png", "logo.png"));

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.Equal(bytes, contenidoCapturado);
            Assert.Equal("image/png", contentTypeCapturado);
            Assert.Equal("logo.png", nombreCapturado);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.True(Assert.IsType<MarcaAsesorVM>(response.Object).TieneLogo);
        }

        [Fact]
        public async Task SubirLogo_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GuardarLogoAsync(It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure("Logo inválido", "VALIDATION_ERROR"));

            var result = await _controller.SubirLogo(CrearArchivo());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.Equal("Logo inválido", response.Message);
        }

        [Fact]
        public async Task SubirLogo_CuandoLecturaFalla_Devuelve500ConMensajeFuncional()
        {
            var archivo = new StubFormFile
            {
                Length = 10,
                Stream = new StreamQueFalla()
            };

            var result = await _controller.SubirLogo(archivo);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("stream roto", response.Message);
        }

        [Fact]
        public async Task SubirLogo_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GuardarLogoAsync(It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.SubirLogo(CrearArchivo()));
        }

        // ============================================================
        // EliminarLogo
        // ============================================================

        [Fact]
        public async Task EliminarLogo_SinRolAdministrador_EsRechazado()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.EliminarLogo());

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EliminarLogo_Exitoso_DevuelveVmSinLogo()
        {
            var dto = CrearDto();
            dto.TieneLogo = false;
            dto.LogoVersion = null;
            _service.Setup(s => s.EliminarLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(dto));

            var result = await _controller.EliminarLogo();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.IsType<MarcaAsesorVM>(response.Object);
            Assert.False(vm.TieneLogo);
            Assert.Null(vm.LogoVersion);
        }

        [Fact]
        public async Task EliminarLogo_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.EliminarLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure("No se pudo", "DATABASE_ERROR"));

            var result = await _controller.EliminarLogo();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(bad.Value);
            Assert.False(response.Success);
        }

        [Fact]
        public async Task EliminarLogo_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.EliminarLogoAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.EliminarLogo();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task EliminarLogo_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.EliminarLogoAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.EliminarLogo());
        }

        // ============================================================
        // Logo
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Logo_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Logo());
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Logo_ConSuperAdmin_Permite()
        {
            ConfigurarUsuario(Roles.SuperAdmin);
            var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
            _service.Setup(s => s.ObtenerLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.SuccessResult(new MarcaAsesorLogoDto
                {
                    Contenido = bytes,
                    ContentType = "image/png"
                }));

            var result = await _controller.Logo();

            Assert.IsType<FileContentResult>(result);
        }

        [Fact]
        public async Task Logo_ConLogo_DevuelveArchivoConHeadersDeSeguridad()
        {
            var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
            _service.Setup(s => s.ObtenerLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.SuccessResult(new MarcaAsesorLogoDto
                {
                    Contenido = bytes,
                    ContentType = "image/png"
                }));

            var result = await _controller.Logo();

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("image/png", file.ContentType);
            Assert.Equal("no-store", _controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("noindex, nofollow", _controller.Response.Headers["X-Robots-Tag"].ToString());
        }

        [Fact]
        public async Task Logo_CuandoNoHayLogo_DevuelveNotFound()
        {
            _service.Setup(s => s.ObtenerLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.Failure("No hay un logo", "NOT_FOUND"));

            var result = await _controller.Logo();

            Assert.IsType<NotFoundResult>(result);
        }

        [Fact]
        public async Task Logo_CuandoServicioDevuelveDataNula_DevuelveNotFound()
        {
            _service.Setup(s => s.ObtenerLogoAsync())
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.SuccessResult(null!));

            var result = await _controller.Logo();

            Assert.IsType<NotFoundResult>(result);
        }

        [Fact]
        public async Task Logo_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.ObtenerLogoAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Logo();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Logo_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerLogoAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Logo());
        }

        // ============================================================
        // Atributos de seguridad / routing
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(MarcaAsesorController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();

            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        [Theory]
        [InlineData(nameof(MarcaAsesorController.Guardar))]
        [InlineData(nameof(MarcaAsesorController.SubirLogo))]
        [InlineData(nameof(MarcaAsesorController.EliminarLogo))]
        public void Escrituras_TienenValidateAntiForgeryToken(string nombreAccion)
        {
            var metodo = typeof(MarcaAsesorController).GetMethod(nombreAccion);

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Fact]
        public void Escrituras_ConservanVerbosHttpYAtsDeTamano()
        {
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.Guardar))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.SubirLogo))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.SubirLogo))!
                .GetCustomAttribute<RequestSizeLimitAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.EliminarLogo))!
                .GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.Get))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(MarcaAsesorController).GetMethod(nameof(MarcaAsesorController.Logo))!
                .GetCustomAttribute<HttpGetAttribute>());
        }
    }
}
