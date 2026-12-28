using System.Reflection;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Filters;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola T5 de ReporteController: acciones de vistas, endpoints de
    /// datos, mapeo de filtros al servicio, respuestas GenericResponse y
    /// errores/invariantes de autorización y routing.
    /// </summary>
    public class ReporteControllerCoberturaExtraTests
    {
        private readonly Mock<ILogger<ReporteController>> _logger = new();
        private readonly Mock<ICierreCampaniaService> _cierreService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IReportService> _reportService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICultivoService> _cultivoService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICatalogoService> _catalogoService = new();
        private readonly Mock<IPlanLicenciaService> _planLicenciaService = new();
        private readonly ReporteController _controller;

        public ReporteControllerCoberturaExtraTests()
        {
            _controller = new ReporteController(
                _logger.Object,
                _cierreService.Object,
                _campoService.Object,
                _reportService.Object,
                _campaniaService.Object,
                _cultivoService.Object,
                _loteService.Object,
                _catalogoService.Object,
                _planLicenciaService.Object);
        }

        private static JsonElement ToJson(object? value)
            => JsonSerializer.SerializeToElement(value);

        private static Campo CrearCampoConCiclos()
        {
            var campania1 = new Campania { Id = 1, Nombre = "2025/26" };
            var campania2 = new Campania { Id = 2, Nombre = "2024/25" };
            return new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                Lotes = new List<Lote>
                {
                    new()
                    {
                        Id = 1,
                        Nombre = "Lote 1",
                        CicloCultivos = new List<CicloCultivo>
                        {
                            new() { Id = 1, IdCampania = 1, Campania = campania1 },
                            new() { Id = 2, IdCampania = 1, Campania = campania1 },
                            new() { Id = 3, IdCampania = 2, Campania = campania2 },
                            new() { Id = 4, IdCampania = 3, Campania = null! }
                        }
                    }
                }
            };
        }

        private void SetupServiciosVistaExitosos()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, Nombre = "Campo 1" }
                }));
            _campaniaService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new() { Id = 2, Nombre = "Campaña 2025/26" }
                }));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 3, Nombre = "Soja" }
                }));
        }

        // ============================================================
        // GetCampaniasByCampo / GetLotesByCampo
        // ============================================================

        [Fact]
        public async Task GetCampaniasByCampo_CuandoCampoExiste_DevuelveCampaniasDistintasOrdenadasDesc()
        {
            _campoService.Setup(s => s.GetHistorialByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo?>.SuccessResult(CrearCampoConCiclos()));

            var result = await _controller.GetCampaniasByCampo(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = ToJson(ok.Value);
            Assert.True(json.GetProperty("Success").GetBoolean());
            var data = json.GetProperty("Data");
            Assert.Equal(2, data.GetArrayLength());
            Assert.Equal(1, data[0].GetProperty("Id").GetInt32());
            Assert.Equal("2025/26", data[0].GetProperty("Nombre").GetString());
            Assert.Equal(2, data[1].GetProperty("Id").GetInt32());
            Assert.Equal("2024/25", data[1].GetProperty("Nombre").GetString());
        }

        [Fact]
        public async Task GetCampaniasByCampo_CuandoCampoNoExiste_DevuelveNotFound()
        {
            _campoService.Setup(s => s.GetHistorialByIdAsync(99))
                .ReturnsAsync(OperationResult<Campo?>.SuccessResult(null));

            var result = await _controller.GetCampaniasByCampo(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var json = ToJson(notFound.Value);
            Assert.False(json.GetProperty("Success").GetBoolean());
            Assert.Equal("Campo no encontrado", json.GetProperty("Message").GetString());
        }

        [Fact]
        public async Task GetCampaniasByCampo_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _campoService.Setup(s => s.GetHistorialByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetCampaniasByCampo(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var json = ToJson(bad.Value);
            Assert.False(json.GetProperty("Success").GetBoolean());
            var message = json.GetProperty("Message").GetString();
            Assert.Contains("error", message!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secreto", message);
        }

        [Fact]
        public async Task GetLotesByCampo_CuandoCampoExiste_DevuelveLotesOrdenadosPorNombre()
        {
            _campoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo
                {
                    Id = 1,
                    Nombre = "Campo 1",
                    Lotes = new List<Lote>
                    {
                        new() { Id = 2, Nombre = "Lote B" },
                        new() { Id = 1, Nombre = "Lote A" }
                    }
                }));

            var result = await _controller.GetLotesByCampo(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = ToJson(ok.Value);
            Assert.True(json.GetProperty("Success").GetBoolean());
            var data = json.GetProperty("Data");
            Assert.Equal(2, data.GetArrayLength());
            Assert.Equal(1, data[0].GetProperty("Id").GetInt32());
            Assert.Equal("Lote A", data[0].GetProperty("Nombre").GetString());
            Assert.Equal(2, data[1].GetProperty("Id").GetInt32());
        }

        [Fact]
        public async Task GetLotesByCampo_CuandoCampoNoExiste_DevuelveNotFound()
        {
            _campoService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campo>.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.GetLotesByCampo(5);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var json = ToJson(notFound.Value);
            Assert.False(json.GetProperty("Success").GetBoolean());
            Assert.Equal("Campo no encontrado", json.GetProperty("Message").GetString());
        }

        [Fact]
        public async Task GetLotesByCampo_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _campoService.Setup(s => s.GetByIdAsync(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetLotesByCampo(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var json = ToJson(bad.Value);
            Assert.False(json.GetProperty("Success").GetBoolean());
            Assert.DoesNotContain("secreto", json.GetProperty("Message").GetString());
        }

        // ============================================================
        // Vistas ComparativaCampos, Cosecha y Aplicaciones
        // ============================================================

        [Fact]
        public async Task ComparativaCampos_CuandoServiciosResponden_MapeaCamposYCultivosDistintos()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, Nombre = "Campo 1" },
                    new() { Id = 2, Nombre = "Campo 2" }
                }));
            _reportService.Setup(s => s.GetComparativaCamposAsync())
                .ReturnsAsync(OperationResult<List<ReporteComparativaCampoDto>>.SuccessResult(new List<ReporteComparativaCampoDto>
                {
                    new() { IdCampo = 1, IdLote = 1, IdCultivo = 1, Cultivo = "Soja" },
                    new() { IdCampo = 1, IdLote = 2, IdCultivo = 1, Cultivo = "Soja duplicado" },
                    new() { IdCampo = 2, IdLote = 3, IdCultivo = null, Cultivo = "Sin cultivo" },
                    new() { IdCampo = 2, IdLote = 4, IdCultivo = 2, Cultivo = null }
                }));

            var result = await _controller.ComparativaCampos();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ReporteComparativaVM>(view.Model);
            Assert.Equal(2, vm.Campos.Count);
            Assert.Equal("Campo 2", vm.Campos[1].Nombre);
            Assert.Equal(2, vm.Cultivos.Count);
            Assert.Equal(1, vm.Cultivos[0].Id);
            Assert.Equal("Soja", vm.Cultivos[0].Nombre);
            Assert.Equal(2, vm.Cultivos[1].Id);
            Assert.Equal("Sin nombre", vm.Cultivos[1].Nombre);
        }

        [Fact]
        public async Task ComparativaCampos_CuandoServiciosFallan_DevuelveListasVacias()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error", "DATABASE_ERROR"));
            _reportService.Setup(s => s.GetComparativaCamposAsync())
                .ReturnsAsync(OperationResult<List<ReporteComparativaCampoDto>>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.ComparativaCampos();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ReporteComparativaVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Cultivos);
        }

        [Fact]
        public async Task ComparativaCampos_CuandoServicioLanza_DevuelveVistaVacia()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.ComparativaCampos();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ReporteComparativaVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Cultivos);
        }

        [Fact]
        public async Task ComparativaCampos_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.ComparativaCampos());
        }

        [Fact]
        public async Task Cosecha_CuandoServiciosResponden_MapeaFiltrosConFallbacks()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, Nombre = "Campo 1" }
                }));
            _campaniaService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new() { Id = 2, Nombre = "Campaña 2025/26" },
                    new() { Id = 3, Nombre = null! }
                }));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 4, Nombre = null! }
                }));

            var result = await _controller.Cosecha();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RendimientoCosechaVM>(view.Model);
            Assert.Single(vm.Campos);
            Assert.Equal("Campo 1", vm.Campos[0].Nombre);
            Assert.Equal(2, vm.Campanias.Count);
            Assert.Equal("Campaña 2025/26", vm.Campanias[0].Nombre);
            Assert.Equal("N/A", vm.Campanias[1].Nombre);
            Assert.Single(vm.Cultivos);
            Assert.Equal("Sin nombre", vm.Cultivos[0].Nombre);
        }

        [Fact]
        public async Task Cosecha_CuandoServiciosFallan_DevuelveListasVacias()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error", "DATABASE_ERROR"));
            _campaniaService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.Failure("Error", "DATABASE_ERROR"));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.Cosecha();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RendimientoCosechaVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Cultivos);
        }

        [Fact]
        public async Task Cosecha_CuandoServicioLanza_DevuelveVistaVacia()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Cosecha();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RendimientoCosechaVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Cultivos);
        }

        [Fact]
        public async Task Aplicaciones_CuandoServiciosResponden_CombinaCatalogosActivosOrdenados()
        {
            SetupServiciosVistaExitosos();
            _catalogoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    new() { Id = 1, Nombre = "Zeta", Tipo = TipoCatalogoEnum.ProductoAgroquimico, Activo = true },
                    new() { Id = 2, Nombre = "Alfa", Tipo = TipoCatalogoEnum.ProductoAgroquimico, Activo = true },
                    new() { Id = 3, Nombre = "Inactivo", Tipo = TipoCatalogoEnum.ProductoAgroquimico, Activo = false },
                    new() { Id = 4, Nombre = "Beta", Tipo = TipoCatalogoEnum.Nutriente, Activo = true },
                    new() { Id = 5, Nombre = "Gamma", Tipo = TipoCatalogoEnum.TipoFertilizante, Activo = true },
                    new() { Id = 6, Nombre = "Otro", Tipo = TipoCatalogoEnum.Otro, Activo = true },
                    new() { Id = 7, Nombre = "InactivoNut", Tipo = TipoCatalogoEnum.Nutriente, Activo = false }
                }));

            var result = await _controller.Aplicaciones();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<AplicacionesVM>(view.Model);
            Assert.Single(vm.Campos);
            Assert.Single(vm.Campanias);
            Assert.Single(vm.Cultivos);
            Assert.Equal(new[] { "Alfa", "Beta", "Gamma", "Zeta" }, vm.Productos.Select(p => p.Nombre).ToArray());
            Assert.Equal(new[] { 2, 4, 5, 1 }, vm.Productos.Select(p => p.Id).ToArray());
        }

        [Fact]
        public async Task Aplicaciones_CuandoCatalogosFallan_DevuelveProductosVaciosYListasVacias()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error", "DATABASE_ERROR"));
            _campaniaService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.Failure("Error", "DATABASE_ERROR"));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Error", "DATABASE_ERROR"));
            _catalogoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Error", "DATABASE_ERROR"));

            var result = await _controller.Aplicaciones();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<AplicacionesVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Cultivos);
            Assert.Empty(vm.Productos);
        }

        [Fact]
        public async Task Aplicaciones_CuandoServicioLanza_DevuelveVistaVacia()
        {
            _campoService.Setup(s => s.GetAllAsync())
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.Aplicaciones();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<AplicacionesVM>(view.Model);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Cultivos);
            Assert.Empty(vm.Productos);
        }

        // ============================================================
        // Reporte integral / cierre / comparativas
        // ============================================================

        [Fact]
        public async Task GetReporteCampoIntegral_Exitoso_DevuelveObjetoYMensaje()
        {
            var dto = new ReporteCampoIntegralDto();
            dto.ResumenEjecutivo.Campo = "Campo X";
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(1, 2))
                .ReturnsAsync(OperationResult<ReporteCampoIntegralDto>.SuccessResult(dto));

            var result = await _controller.GetReporteCampoIntegral(new ReporteCampoRequest
            {
                IdCampo = 1,
                IdCampania = 2
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ReporteCampoIntegralDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Reporte generado correctamente", response.Message);
            Assert.Same(dto, response.Object);
            Assert.Equal("Campo X", response.Object!.ResumenEjecutivo.Campo);
            _reportService.Verify(s => s.GetReporteCampoIntegralAsync(1, 2), Times.Once);
        }

        [Fact]
        public async Task GetReporteCampoIntegral_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(9, null))
                .ReturnsAsync(OperationResult<ReporteCampoIntegralDto>.Failure(
                    "Campo no encontrado", "NOT_FOUND"));

            var result = await _controller.GetReporteCampoIntegral(new ReporteCampoRequest { IdCampo = 9 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ReporteCampoIntegralDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Campo no encontrado", response.Message);
            Assert.Null(response.Object);
        }

        [Fact]
        public async Task GetReporteCampoIntegral_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(1, null))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetReporteCampoIntegral(new ReporteCampoRequest { IdCampo = 1 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ReporteCampoIntegralDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al generar el reporte", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task GetReporteCampoIntegral_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(1, null))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                _controller.GetReporteCampoIntegral(new ReporteCampoRequest { IdCampo = 1 }));
        }

        [Fact]
        public async Task CierreCampania_Exitoso_DevuelvePdfYMensaje()
        {
            var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46, 1, 2 };
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.SuccessResult(new ReporteCierreCampania
                {
                    Id = 4,
                    IdCampania = 1,
                    IdLicencia = 1
                }));
            _cierreService.Setup(s => s.GenerarPdfReporteAsync(It.IsAny<ReporteCierreCampania>()))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(pdf));

            var result = await _controller.CierreCampania(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<byte[]>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Reporte creado", response.Message);
            Assert.Equal(pdf, response.Object);
        }

        [Fact]
        public async Task CierreCampania_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.CierreCampania(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<byte[]>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task CierreCampania_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.CierreCampania(1));
        }

        [Fact]
        public async Task GetComparativaCamposData_MapeaFiltrosYRespuesta()
        {
            var lista = new List<ReporteComparativaCampoDto>
            {
                new() { IdCampo = 2, IdLote = 3, Campo = "Campo 2", Lote = "Lote 3" }
            };
            _reportService.Setup(s => s.GetComparativaCamposAsync(1, 2, 3, 4))
                .ReturnsAsync(OperationResult<List<ReporteComparativaCampoDto>>.SuccessResult(lista));

            var result = await _controller.GetComparativaCamposData(new ReporteComparativaRequest
            {
                IdCampania = 1,
                IdCampo = 2,
                IdLote = 3,
                IdCultivo = 4
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<ReporteComparativaCampoDto>>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos comparativos obtenidos correctamente", response.Message);
            Assert.Same(lista, response.Object);
            _reportService.Verify(s => s.GetComparativaCamposAsync(1, 2, 3, 4), Times.Once);
        }

        [Fact]
        public async Task GetComparativaCamposData_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _reportService.Setup(s => s.GetComparativaCamposAsync(null, null, null, null))
                .ReturnsAsync(OperationResult<List<ReporteComparativaCampoDto>>.Failure(
                    "Error al generar reporte.", "DATABASE_ERROR"));

            var result = await _controller.GetComparativaCamposData(new ReporteComparativaRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<ReporteComparativaCampoDto>>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al generar reporte.", response.Message);
        }

        [Fact]
        public async Task GetComparativaCamposData_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _reportService.Setup(s => s.GetComparativaCamposAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetComparativaCamposData(new ReporteComparativaRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<ReporteComparativaCampoDto>>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al obtener los datos comparativos", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task GetComparativa_MapeaFiltrosYRespuesta()
        {
            var dto = new ComparativaCamposDto
            {
                CampoPrincipal = new CampoComparativaDto { IdCampo = 1, Nombre = "Principal" },
                CampoSecundario = new CampoComparativaDto { IdCampo = 2, Nombre = "Secundario" }
            };
            _reportService.Setup(s => s.GetComparativaCamposIntegralAsync(1, 2, 3))
                .ReturnsAsync(OperationResult<ComparativaCamposDto>.SuccessResult(dto));

            var result = await _controller.GetComparativa(new ComparativaRequest
            {
                IdCampoPrincipal = 1,
                IdCampoSecundario = 2,
                IdCampania = 3
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ComparativaCamposDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Comparativa generada correctamente", response.Message);
            Assert.Same(dto, response.Object);
            _reportService.Verify(s => s.GetComparativaCamposIntegralAsync(1, 2, 3), Times.Once);
        }

        [Fact]
        public async Task GetComparativa_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _reportService.Setup(s => s.GetComparativaCamposIntegralAsync(1, null, null))
                .ReturnsAsync(OperationResult<ComparativaCamposDto>.Failure(
                    "Campo principal no encontrado", "NOT_FOUND"));

            var result = await _controller.GetComparativa(new ComparativaRequest { IdCampoPrincipal = 1 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ComparativaCamposDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Campo principal no encontrado", response.Message);
        }

        [Fact]
        public async Task GetComparativa_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _reportService.Setup(s => s.GetComparativaCamposIntegralAsync(1, null, null))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetComparativa(new ComparativaRequest { IdCampoPrincipal = 1 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ComparativaCamposDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al generar la comparativa", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        // ============================================================
        // Endpoints AJAX de cosecha y aplicaciones
        // ============================================================

        [Fact]
        public async Task GetRendimientoCosechaData_MapeaTodosLosParametrosYRespuesta()
        {
            var desde = new DateTime(2026, 1, 1);
            var hasta = new DateTime(2026, 2, 1);
            var dto = new RendimientoCosechaReporteDto();
            dto.Kpis.RendimientoPromedioTonHa = 5.5m;
            _reportService.Setup(s => s.GetRendimientoCosechaAsync(
                    1, 2, 3, 4, desde, hasta, "Lote", "asc", 2, 10))
                .ReturnsAsync(OperationResult<RendimientoCosechaReporteDto>.SuccessResult(dto));

            var result = await _controller.GetRendimientoCosechaData(new RendimientoCosechaRequest
            {
                IdCampania = 1,
                IdCampo = 2,
                IdLote = 3,
                IdCultivo = 4,
                FechaDesde = desde,
                FechaHasta = hasta,
                OrdenarPor = "Lote",
                OrdenDireccion = "asc",
                Pagina = 2,
                TamanoPagina = 10
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RendimientoCosechaReporteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Reporte de rendimiento generado correctamente", response.Message);
            Assert.Same(dto, response.Object);
            Assert.Equal(5.5m, response.Object!.Kpis.RendimientoPromedioTonHa);
            _reportService.Verify(s => s.GetRendimientoCosechaAsync(
                1, 2, 3, 4, desde, hasta, "Lote", "asc", 2, 10), Times.Once);
        }

        [Fact]
        public async Task GetRendimientoCosechaData_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _reportService.Setup(s => s.GetRendimientoCosechaAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(),
                    It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync(OperationResult<RendimientoCosechaReporteDto>.Failure(
                    "No se encontró el registro", "NOT_FOUND"));

            var result = await _controller.GetRendimientoCosechaData(new RendimientoCosechaRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RendimientoCosechaReporteDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
        }

        [Fact]
        public async Task GetRendimientoCosechaData_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _reportService.Setup(s => s.GetRendimientoCosechaAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(),
                    It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetRendimientoCosechaData(new RendimientoCosechaRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RendimientoCosechaReporteDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al generar el reporte de rendimiento", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task GetAplicacionesData_MapeaTodosLosParametrosYRespuesta()
        {
            var desde = new DateTime(2026, 3, 1);
            var hasta = new DateTime(2026, 3, 31);
            var dto = new AplicacionReporteDto();
            dto.Kpis.TotalAplicaciones = 3;
            _reportService.Setup(s => s.GetAplicacionesAsync(
                    1, 2, 3, 4, 5, 6, desde, hasta, "CostoARS", "asc", 3, 15))
                .ReturnsAsync(OperationResult<AplicacionReporteDto>.SuccessResult(dto));

            var result = await _controller.GetAplicacionesData(new AplicacionRequest
            {
                IdCampania = 1,
                IdCampo = 2,
                IdLote = 3,
                IdCultivo = 4,
                IdTipoAplicacion = 5,
                IdProducto = 6,
                FechaDesde = desde,
                FechaHasta = hasta,
                OrdenarPor = "CostoARS",
                OrdenDireccion = "asc",
                Pagina = 3,
                TamanoPagina = 15
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AplicacionReporteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Reporte de aplicaciones generado correctamente", response.Message);
            Assert.Same(dto, response.Object);
            Assert.Equal(3, response.Object!.Kpis.TotalAplicaciones);
            _reportService.Verify(s => s.GetAplicacionesAsync(
                1, 2, 3, 4, 5, 6, desde, hasta, "CostoARS", "asc", 3, 15), Times.Once);
        }

        [Fact]
        public async Task GetAplicacionesData_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _reportService.Setup(s => s.GetAplicacionesAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(),
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync(OperationResult<AplicacionReporteDto>.Failure(
                    "Error al generar reporte de aplicaciones.", "DATABASE_ERROR"));

            var result = await _controller.GetAplicacionesData(new AplicacionRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AplicacionReporteDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al generar reporte de aplicaciones.", response.Message);
        }

        [Fact]
        public async Task GetAplicacionesData_CuandoServicioLanza_DevuelveBadRequestSinDetalle()
        {
            _reportService.Setup(s => s.GetAplicacionesAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(),
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));

            var result = await _controller.GetAplicacionesData(new AplicacionRequest());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AplicacionReporteDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al generar el reporte de aplicaciones", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        // ============================================================
        // Contratos de autorización / rate limit / routing
        // ============================================================

        [Fact]
        public void ReporteController_TieneAuthorizeRateLimitYLecturaAcotada()
        {
            var tipo = typeof(ReporteController);
            var authorize = Assert.Single(tipo.GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>());
            Assert.Equal("AgroFormAuth", authorize.AuthenticationSchemes);

            var rateLimit = tipo.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.NotNull(rateLimit);
            Assert.Equal(RateLimitPolicies.Reportes, rateLimit!.PolicyName);

            Assert.NotNull(tipo.GetCustomAttribute<PermiteLecturaAcotadaAttribute>());
            var route = tipo.GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("[controller]", route!.Template);
        }

        [Theory]
        [InlineData(nameof(ReporteController.Campo))]
        [InlineData(nameof(ReporteController.ComparativaCampos))]
        [InlineData(nameof(ReporteController.Cosecha))]
        [InlineData(nameof(ReporteController.Aplicaciones))]
        [InlineData(nameof(ReporteController.GetCampaniasByCampo))]
        [InlineData(nameof(ReporteController.GetLotesByCampo))]
        public void AccionesGet_TienenHttpGet(string nombreAccion)
        {
            var metodo = typeof(ReporteController).GetMethod(nombreAccion);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpGetAttribute>());
        }

        [Theory]
        [InlineData(nameof(ReporteController.CierreCampania), "CierreCampania/{idCampania}")]
        [InlineData(nameof(ReporteController.GetCampaniasByCampo), "GetCampaniasByCampo/{idCampo}")]
        [InlineData(nameof(ReporteController.GetLotesByCampo), "GetLotesByCampo/{idCampo}")]
        public void AccionesGetConRuta_TienenTemplateEsperado(string nombreAccion, string templateEsperado)
        {
            var metodo = typeof(ReporteController).GetMethod(nombreAccion);
            Assert.NotNull(metodo);
            var httpGet = metodo!.GetCustomAttribute<HttpGetAttribute>();
            Assert.NotNull(httpGet);
            Assert.Equal(templateEsperado, httpGet!.Template);
        }

        [Theory]
        [InlineData(nameof(ReporteController.GetReporteCampoIntegral))]
        [InlineData(nameof(ReporteController.GetComparativaCamposData))]
        [InlineData(nameof(ReporteController.GetComparativa))]
        [InlineData(nameof(ReporteController.GetRendimientoCosechaData))]
        [InlineData(nameof(ReporteController.GetAplicacionesData))]
        public void AccionesPost_TienenHttpPost(string nombreAccion)
        {
            var metodo = typeof(ReporteController).GetMethod(nombreAccion);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
            Assert.Null(metodo.GetCustomAttribute<AllowAnonymousAttribute>());
        }
    }
}
