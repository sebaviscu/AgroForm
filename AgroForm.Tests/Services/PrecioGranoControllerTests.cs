using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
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
    public class PrecioGranoControllerTests
    {
        private readonly Mock<IPrecioGranoService> _service = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ILogger<PrecioGranoController>> _logger = new();
        private readonly PrecioGranoController _controller;

        private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

        public PrecioGranoControllerTests()
        {
            _controller = new PrecioGranoController(_logger.Object, _service.Object, _monedaService.Object);
            ConfigurarUsuario(Roles.Administrador);
        }

        private void ConfigurarUsuario(Roles? rol)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };

            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(PrecioGranoController),
                    ActionName = "Test"
                }
            };
        }

        private static PrecioGrano CrearEntidad(int id = 0)
        {
            return new PrecioGrano
            {
                Id = id,
                IdCampania = 1,
                IdCultivo = 2,
                IdLicencia = 1,
                IdMoneda = (int)Monedas.Peso,
                PrecioTonelada = 250000m,
                PrecioToneladaARS = 250000m,
                PrecioToneladaUSD = 250m,
                FechaVigencia = new DateOnly(2026, 12, 22),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "Admin"
            };
        }

        private static PrecioGranoVM CrearVm(int id = 0)
        {
            return new PrecioGranoVM
            {
                Id = id,
                IdCultivo = 2,
                PrecioTonelada = 250m,
                EsDolar = true,
                FechaVigencia = new DateOnly(2026, 12, 22)
            };
        }

        // ============================================================
        // Index / listado
        // ============================================================

        [Fact]
        public void Index_DevuelveVista()
        {
            var result = _controller.Index();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task GetAllDataTable_ConDatos_MapeaCultivoCampaniaYMoneda()
        {
            var entidad = CrearEntidad(5);
            entidad.Cultivo = new Cultivo { Id = 2, Nombre = "Soja" };
            entidad.Campania = new Campania { Id = 1, Nombre = "Campana 2025/26" };
            entidad.IdMoneda = (int)Monedas.DolarOficial;
            entidad.PrecioTonelada = 250m;
            entidad.PrecioToneladaUSD = 250m;
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<PrecioGrano>>.SuccessResult(new List<PrecioGrano> { entidad }));

            var result = await _controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            var serializado = JsonSerializer.Serialize(json.Value, JsonWeb);
            using var documento = JsonDocument.Parse(serializado);
            Assert.True(documento.RootElement.GetProperty("success").GetBoolean());
            var item = documento.RootElement.GetProperty("data")[0];
            Assert.Equal(5, item.GetProperty("id").GetInt32());
            Assert.Equal("Soja", item.GetProperty("cultivoNombre").GetString());
            Assert.Equal("Campana 2025/26", item.GetProperty("campaniaNombre").GetString());
            Assert.True(item.GetProperty("esDolar").GetBoolean());
            Assert.Equal("USD", item.GetProperty("monedaCodigo").GetString());
            Assert.Equal(250m, item.GetProperty("precioToneladaUSD").GetDecimal());
            Assert.Equal("2026-12-22", item.GetProperty("fechaVigencia").GetString());
        }

        [Fact]
        public async Task GetAllDataTable_SinCultivoNiCampania_MapeaValoresNulos()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<PrecioGrano>>.SuccessResult(new List<PrecioGrano> { CrearEntidad(1) }));

            var result = await _controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            var serializado = JsonSerializer.Serialize(json.Value, JsonWeb);
            using var documento = JsonDocument.Parse(serializado);
            var item = documento.RootElement.GetProperty("data")[0];
            Assert.Equal(JsonValueKind.Null, item.GetProperty("cultivoNombre").ValueKind);
            Assert.Equal(JsonValueKind.Null, item.GetProperty("campaniaNombre").ValueKind);
            Assert.False(item.GetProperty("esDolar").GetBoolean());
            Assert.Equal("ARS", item.GetProperty("monedaCodigo").GetString());
        }

        [Fact]
        public async Task GetAllDataTable_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<PrecioGrano>>.Failure("Sin permiso", "DATABASE_ERROR"));

            var result = await _controller.GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Sin permiso", response.Message);
        }

        [Fact]
        public async Task GetAllDataTable_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetAllDataTable();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task GetAllDataTable_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAllDataTable());
        }

        [Fact]
        public void MapsterConfig_PrecioGrano_MapeaNombresYMoneda()
        {
            var conDatos = new PrecioGrano
            {
                IdMoneda = (int)Monedas.DolarOficial,
                Cultivo = new Cultivo { Nombre = "Soja" },
                Campania = new Campania { Nombre = "2025/26" }
            };
            var vmConDatos = conDatos.Adapt<PrecioGranoVM>();
            Assert.True(vmConDatos.EsDolar);
            Assert.Equal("Soja", vmConDatos.CultivoNombre);
            Assert.Equal("2025/26", vmConDatos.CampaniaNombre);

            var sinDatos = new PrecioGrano { IdMoneda = (int)Monedas.Peso };
            var vmSinDatos = sinDatos.Adapt<PrecioGranoVM>();
            Assert.False(vmSinDatos.EsDolar);
            Assert.Null(vmSinDatos.CultivoNombre);
            Assert.Null(vmSinDatos.CampaniaNombre);
        }

        // ============================================================
        // Create
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Create_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearVm()));

            _monedaService.VerifyNoOtherCalls();
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_ConDolares_CalculaImportesYIdMoneda()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Oficial", TipoCambioReferencia = 1000m });
            PrecioGrano? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) =>
                {
                    p.Id = 1;
                    return OperationResult<PrecioGrano>.SuccessResult(p);
                });

            var result = await _controller.Create(CrearVm());

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturado);
            Assert.Equal(250m, capturado!.PrecioTonelada);
            Assert.Equal(250000m, capturado.PrecioToneladaARS);
            Assert.Equal(250m, capturado.PrecioToneladaUSD);
            Assert.Equal((int)Monedas.DolarOficial, capturado.IdMoneda);
            Assert.Equal(2, capturado.IdCultivo);
            Assert.Equal(new DateOnly(2026, 12, 22), capturado.FechaVigencia);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal(0, capturado.IdCampania);
            var respuesta = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(respuesta.Object);
            Assert.True(vmRespuesta.EsDolar);
            Assert.Equal("USD", vmRespuesta.MonedaCodigo);
            Assert.Equal((int)Monedas.DolarOficial, vmRespuesta.IdMoneda);
            _service.Verify(s => s.CreateAsync(It.IsAny<PrecioGrano>()), Times.Once);
        }

        [Fact]
        public async Task Create_EnPesos_CalculaConversionAUSD()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, Nombre = "Peso", TipoCambioReferencia = 1000m });
            var vm = CrearVm();
            vm.PrecioTonelada = 250000m;
            vm.EsDolar = false;
            PrecioGrano? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) => OperationResult<PrecioGrano>.SuccessResult(p));

            var result = await _controller.Create(vm);

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturado);
            Assert.Equal(250000m, capturado!.PrecioToneladaARS);
            Assert.Equal(250m, capturado.PrecioToneladaUSD);
            Assert.Equal((int)Monedas.Peso, capturado.IdMoneda);
            Assert.Equal(0, capturado.IdCampania);
            var respuesta = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(respuesta.Object);
            Assert.False(vmRespuesta.EsDolar);
            Assert.Equal("ARS", vmRespuesta.MonedaCodigo);
            Assert.Equal((int)Monedas.Peso, vmRespuesta.IdMoneda);
        }

        [Fact]
        public async Task Create_DescartaIdLicenciaIdCampaniaYAuditoriaDelPayload()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            PrecioGrano? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) => OperationResult<PrecioGrano>.SuccessResult(p));
            var jsonConCampania = JsonSerializer.Serialize(new
            {
                id = 999,
                idLicencia = 77,
                idCampania = 99,
                idCultivo = 2,
                precioTonelada = 250m,
                esDolar = true,
                fechaVigencia = "2026-12-22",
                registrationUser = "atacante"
            }, JsonWeb);
            var payloadDesdeJson = JsonSerializer.Deserialize<PrecioGranoVM>(jsonConCampania, JsonWeb)!;

            var result = await _controller.Create(payloadDesdeJson);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(response.Object);
            Assert.Equal(0, vmRespuesta.Id);
            Assert.Equal(2, vmRespuesta.IdCultivo);
            Assert.True(vmRespuesta.EsDolar);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(0, capturado.IdCampania);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            _service.Verify(s => s.CreateAsync(It.IsAny<PrecioGrano>()), Times.Once);
        }

        [Fact]
        public async Task Create_CuandoCotizacionNoEsPositiva_DevuelveBadRequestYSinLlamarAlServicio()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 0m });

            var result = await _controller.Create(CrearVm());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("cotizaci", response.Message);
            _service.Verify(s => s.CreateAsync(It.IsAny<PrecioGrano>()), Times.Never);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<PrecioGrano>()))
                .ReturnsAsync(OperationResult<PrecioGrano>.Failure("Duplicado", "DUPLICATE"));

            var result = await _controller.Create(CrearVm());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Duplicado", response.Message);
        }

        [Fact]
        public async Task Create_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<PrecioGrano>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Create(CrearVm());

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        // ============================================================
        // Update
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Update_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(CrearVm(5)));

            _monedaService.VerifyNoOtherCalls();
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_ConAdministrador_CalculaYDelega()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            PrecioGrano? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) => OperationResult<PrecioGrano>.SuccessResult(p));

            var result = await _controller.Update(CrearVm(5));

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Equal(250000m, capturado.PrecioToneladaARS);
            Assert.Equal(250m, capturado.PrecioToneladaUSD);
            Assert.Equal((int)Monedas.DolarOficial, capturado.IdMoneda);
            Assert.Equal(0, capturado.IdCampania);
            Assert.Null(capturado.IdLicencia);
            var respuesta = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(respuesta.Object);
            Assert.True(vmRespuesta.EsDolar);
            Assert.Equal((int)Monedas.DolarOficial, vmRespuesta.IdMoneda);
            _service.Verify(s => s.UpdateAsync(It.IsAny<PrecioGrano>()), Times.Once);
        }

        [Fact]
        public async Task Update_EnPesos_CalculaConversionYIdMonedaPeso()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1000m });
            var vm = CrearVm(5);
            vm.PrecioTonelada = 300000m;
            vm.EsDolar = false;
            PrecioGrano? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) => OperationResult<PrecioGrano>.SuccessResult(p));

            var result = await _controller.Update(vm);

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(capturado);
            Assert.Equal(300000m, capturado!.PrecioToneladaARS);
            Assert.Equal(300m, capturado.PrecioToneladaUSD);
            Assert.Equal((int)Monedas.Peso, capturado.IdMoneda);
            var respuesta = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(respuesta.Object);
            Assert.False(vmRespuesta.EsDolar);
            Assert.Equal("ARS", vmRespuesta.MonedaCodigo);
        }

        [Fact]
        public async Task Update_DescartaIdLicenciaIdCampaniaYAuditoriaDelPayload()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            PrecioGrano? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<PrecioGrano>()))
                .Callback<PrecioGrano>(p => capturado = p)
                .ReturnsAsync((PrecioGrano p) => OperationResult<PrecioGrano>.SuccessResult(p));
            var payload = CrearVm(5);
            payload.IdLicencia = 77;
            payload.RegistrationDate = new DateTime(2000, 1, 1);
            payload.RegistrationUser = "atacante";
            payload.ModificationDate = new DateTime(2000, 1, 2);
            payload.ModificationUser = "atacante";

            var result = await _controller.Update(payload);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            var vmRespuesta = Assert.IsType<PrecioGranoVM>(response.Object);
            Assert.Equal(5, vmRespuesta.Id);
            Assert.Equal(2, vmRespuesta.IdCultivo);
            Assert.True(vmRespuesta.EsDolar);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(0, capturado.IdCampania);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            _service.Verify(s => s.UpdateAsync(It.IsAny<PrecioGrano>()), Times.Once);
        }

        [Fact]
        public async Task Update_CuandoCotizacionNoEsPositiva_DevuelveBadRequestYSinLlamarAlServicio()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = -1m });

            var result = await _controller.Update(CrearVm(5));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            _service.Verify(s => s.UpdateAsync(It.IsAny<PrecioGrano>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            _service.Setup(s => s.UpdateAsync(It.IsAny<PrecioGrano>()))
                .ReturnsAsync(OperationResult<PrecioGrano>.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.Update(CrearVm(5));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe", response.Message);
        }

        [Fact]
        public async Task Update_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, TipoCambioReferencia = 1000m });
            _service.Setup(s => s.UpdateAsync(It.IsAny<PrecioGrano>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Update(CrearVm(5));

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        // ============================================================
        // Delete
        // ============================================================

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Delete_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(1));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Delete_ConAdministrador_LlegaAlServicio()
        {
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.Delete(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            Assert.Null(response.Object);
            _service.Verify(s => s.DeleteAsync(1), Times.Once);
        }

        [Fact]
        public async Task Delete_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.DeleteAsync(1))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.Delete(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<PrecioGranoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe", response.Message);
        }

        [Fact]
        public async Task Delete_CuandoServicioLanza_Devuelve500ConMensajeFuncional()
        {
            _service.Setup(s => s.DeleteAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Delete(1);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("secreto", response.Message);
        }

        // ============================================================
        // Atributos de seguridad / routing
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(PrecioGranoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();

            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        [Theory]
        [InlineData(nameof(PrecioGranoController.Create))]
        [InlineData(nameof(PrecioGranoController.Update))]
        [InlineData(nameof(PrecioGranoController.Delete))]
        public void Escrituras_TienenValidateAntiForgeryToken(string nombreAccion)
        {
            var metodo = typeof(PrecioGranoController).GetMethod(nombreAccion);

            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Fact]
        public void Escrituras_ConservanVerbosHttp()
        {
            Assert.NotNull(typeof(PrecioGranoController).GetMethod(nameof(PrecioGranoController.Create))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(PrecioGranoController).GetMethod(nameof(PrecioGranoController.Update))!
                .GetCustomAttribute<HttpPutAttribute>());
            Assert.NotNull(typeof(PrecioGranoController).GetMethod(nameof(PrecioGranoController.Delete))!
                .GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(typeof(PrecioGranoController).GetMethod(nameof(PrecioGranoController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(PrecioGranoController).GetMethod(nameof(PrecioGranoController.GetAllDataTable))!
                .GetCustomAttribute<HttpGetAttribute>());
        }
    }
}
