using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Moq;
using System.Text.Json;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class CierreCampaniaServiceTests : ServiceTestBase
    {
        private readonly ICierreCampaniaService _cierreCampaniaService;

        public CierreCampaniaServiceTests()
        {
            _cierreCampaniaService = GetService<ICierreCampaniaService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var reporte1 = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 1,
                IdCampania = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var reporte2 = new ReporteCierreCampania 
            { 
                Id = 2, 
                NombreCampania = "Campaña 2023",
                FechaCreacion = DateTime.Now,
                IdLicencia = 1,
                IdCampania = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var reporteOtraLicencia = new ReporteCierreCampania 
            { 
                Id = 3, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 2,
                IdCampania = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(reporte1);
            await AddTestDataAsync(reporte2);
            await AddTestDataAsync(reporteOtraLicencia);

            // Act
            var result = await _cierreCampaniaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Solo los de licencia 1
            Assert.All(result.Data, r => Assert.Equal(1, r.IdLicencia));
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _cierreCampaniaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var reporte1 = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 1,
                IdCampania = 1
            };
            var reporteOtraLicencia = new ReporteCierreCampania 
            { 
                Id = 2, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 2,
                IdCampania = 1
            };

            await AddTestDataAsync(reporte1);
            await AddTestDataAsync(reporteOtraLicencia);

            // Act
            var result = await _cierreCampaniaService.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data); // Solo el de licencia 1
            Assert.Equal(1, result.Data[0].IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var reporte = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña Test",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(reporte);

            // Act
            var result = await _cierreCampaniaService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Campaña Test", result.Data.NombreCampania);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _cierreCampaniaService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró el registro", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var reporteOtraLicencia = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(reporteOtraLicencia);

            // Act
            var result = await _cierreCampaniaService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var reporte = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña Test",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(reporte);

            // Act
            var result = await _cierreCampaniaService.GetByIdWithDetailsAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_DebeAsignarLicenciaYCampania()
        {
            // Arrange
            var nuevoReporte = new ReporteCierreCampania 
            { 
                NombreCampania = "Nueva Campaña",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                // No asignar IdLicencia ni IdCampania
            };

            // Act
            var result = await _cierreCampaniaService.CreateAsync(nuevoReporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia); // Asignado automáticamente
            Assert.Equal(1, result.Data.IdCampania); // Asignado automáticamente
        }

        [Fact]
        public async Task UpdateAsync_DebePreservarDatosOriginales()
        {
            // Arrange
            var reporteOriginal = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña Original",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(reporteOriginal);

            var reporteActualizado = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña Actualizada",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };

            // Act
            var result = await _cierreCampaniaService.UpdateAsync(reporteActualizado);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Campaña Actualizada", result.Data.NombreCampania);
            Assert.Equal(1, result.Data.IdLicencia); // Preservado
            Assert.Equal(1, result.Data.IdCampania); // Preservado
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            var reporteInexistente = new ReporteCierreCampania 
            { 
                Id = 999, 
                NombreCampania = "Campaña Inexistente",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };

            // Act
            var result = await _cierreCampaniaService.UpdateAsync(reporteInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var reporteMismaLicencia = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };
            var reporteOtraLicencia = new ReporteCierreCampania 
            { 
                Id = 2, 
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(reporteMismaLicencia);
            await AddTestDataAsync(reporteOtraLicencia);

            // Clear change tracker to avoid EF tracking conflict
            DbContext.ChangeTracker.Clear();

            // Act
            var result = await _cierreCampaniaService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta (consultando directo en BD porque GetByIdAsync filtra por licencia)
            var reporteRestante = await DbContext.Set<ReporteCierreCampania>().IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == 2);
            Assert.NotNull(reporteRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var reporteOtraLicencia = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(reporteOtraLicencia);

            // Act
            var result = await _cierreCampaniaService.DeleteAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoNoExiste()
        {
            // Act
            var result = await _cierreCampaniaService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var reporte = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña Test",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now.AddMonths(6),
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(reporte);

            // Act
            var exists = await _cierreCampaniaService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _cierreCampaniaService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var reporte1 = new ReporteCierreCampania 
            { 
                Id = 1, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 1,
                IdCampania = 1
            };
            var reporte2 = new ReporteCierreCampania 
            { 
                Id = 2, 
                NombreCampania = "Campaña 2024",
                FechaCreacion = DateTime.Now,
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(reporte1);
            await AddTestDataAsync(reporte2);

            // Act
            var query = _cierreCampaniaService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye solo los de la licencia actual
            var resultados = await query.ToListAsync();
            Assert.Single(resultados); // Solo el de licencia 1
            Assert.Equal(1, resultados[0].IdLicencia);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_DebeCrearReporteYFinalizarCampania()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote
            {
                Id = 1,
                Nombre = "Lote Test",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10
            };
            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                TipoGasto = EnumClass.TipoGastoEnum.Otros,
                Observacion = "Gasto de cierre",
                Costo = 100,
                CostoARS = 100,
                CostoUSD = 10,
                Fecha = DateOnly.FromDateTime(ahora)
            });

            // Act
            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdCampania);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal("Campaña 2025/26", result.Data.NombreCampania);
            Assert.NotEqual(default, result.Data.FechaFin);
            Assert.Equal(100m, result.Data.GastosTotalesArs);
            Assert.Equal(10m, result.Data.GastosTotalesUsd);
            Assert.False(string.IsNullOrWhiteSpace(result.Data.GastosPorCategoriaJson));

            var campaniaFinalizada = await DbContext.Campanias.IgnoreQueryFilters().SingleAsync(c => c.Id == 1);
            Assert.Equal(EnumClass.EstadosCamapaña.Finalizada, campaniaFinalizada.EstadosCampania);
            Assert.NotNull(campaniaFinalizada.FechaFin);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_GastosConCostoNull_NoRompeYSumaCero()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña con gastos sin costo",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                TipoGasto = EnumClass.TipoGastoEnum.Otros,
                Observacion = "Gasto legacy sin costo",
                Costo = null,
                CostoARS = null,
                CostoUSD = null,
                Fecha = DateOnly.FromDateTime(ahora)
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                TipoGasto = EnumClass.TipoGastoEnum.Insumos,
                Observacion = "Gasto con costo",
                Costo = 100m,
                CostoARS = 100m,
                CostoUSD = 10m,
                Fecha = DateOnly.FromDateTime(ahora)
            });

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.Equal(100m, result.Data.GastosTotalesArs);
            Assert.Equal(10m, result.Data.GastosTotalesUsd);
            using var doc = System.Text.Json.JsonDocument.Parse(result.Data.GastosPorCategoriaJson);
            var categorias = doc.RootElement.EnumerateArray().ToList();
            Assert.Equal(2, categorias.Count);
            var sinCosto = categorias.Single(c => c.GetProperty("Categoria").GetString() == "Otros");
            Assert.Equal(0m, sinCosto.GetProperty("CostoArs").GetDecimal());
            Assert.Equal(0m, sinCosto.GetProperty("CostoUsd").GetDecimal());

            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EnumClass.EstadosCamapaña.Finalizada, campania.EstadosCampania);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_SoloReemplazaReporteDeLaCampaniaActual()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            };
            await AddTestDataAsync(campania);

            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = ahora.AddMonths(-6),
                FechaFin = ahora,
                FechaCreacion = ahora
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2,
                NombreCampania = "Campaña 2024/25",
                IdLicencia = 1,
                IdCampania = 2,
                FechaInicio = ahora.AddMonths(-18),
                FechaFin = ahora.AddMonths(-6),
                FechaCreacion = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 3,
                NombreCampania = "Campaña 2024/25",
                IdLicencia = 2,
                IdCampania = 2,
                FechaInicio = ahora.AddMonths(-18),
                FechaFin = ahora.AddMonths(-6),
                FechaCreacion = ahora.AddMonths(-6)
            });

            // Act
            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            // Assert
            Assert.True(result.Success);
            var reportes = await DbContext.ReportesCierreCampania
                .IgnoreQueryFilters()
                .OrderBy(r => r.Id)
                .ToListAsync();

            // El reporte anterior de la campaña 1 fue reemplazado por uno nuevo
            Assert.DoesNotContain(reportes, r => r.Id == 1);
            Assert.Single(reportes, r => r.IdLicencia == 1 && r.IdCampania == 1);

            // Los reportes de otras campañas (misma licencia y otra licencia) se conservan
            Assert.Contains(reportes, r => r.Id == 2 && r.IdLicencia == 1 && r.IdCampania == 2);
            Assert.Contains(reportes, r => r.Id == 3 && r.IdLicencia == 2 && r.IdCampania == 2);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_IncluyeResumenDeAcopios()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            var fechaIngreso = ahora.AddDays(-5);
            var fechaEmbolsado = ahora.AddDays(-10);

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maíz", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Acopio" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EnumClass.EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3)
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EnumClass.EpocaSiembra.segunda,
                FechaInicio = ahora.AddMonths(-3)
            });

            await AddTestDataAsync(new Acopio
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                TipoAcopio = EnumClass.TipoAcopio.SiloBolsa,
                Codigo = "SB-01",
                Fecha = ahora.AddDays(-1),
                FechaIngreso = fechaIngreso,
                IdCultivo = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                CantidadActualTn = 100m,
                CapacidadTotalTn = 120m,
                HumedadGrano = 13.5m,
                Estado = "Lleno",
                Ubicacion = "Galpón 1",
                Observacion = "Bolsa principal",
                CostoARS = 1500m,
                CostoUSD = 2m,
                Longitud = 60m,
                Diametro = 2.7m,
                FechaEmbolsado = fechaEmbolsado,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                TipoAcopio = EnumClass.TipoAcopio.Silo,
                Codigo = "SI-01",
                Fecha = ahora.AddDays(-2),
                FechaIngreso = ahora.AddDays(-6),
                IdCultivo = 2,
                IdLote = 1,
                IdCicloCultivo = 2,
                IdTipoActividad = 1,
                IdMoneda = 1,
                CantidadActualTn = 200m,
                CapacidadTotalTn = 300m,
                HumedadGrano = 14.2m,
                Estado = "Activo",
                Ubicacion = "Planta",
                Observacion = "Silo chato",
                CostoARS = 2500m,
                CostoUSD = 3m,
                TipoSilo = "Chato",
                Aireacion = true,
                TemperaturaGrano = 18.5m,
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);

            var resumen = JsonSerializer.Deserialize<List<ResumenAcopio>>(result.Data.ResumenAcopioJson);
            Assert.NotNull(resumen);
            Assert.Equal(2, resumen.Count);

            var siloBolsa = resumen[0];
            Assert.Equal("Silo Bolsa", siloBolsa.TipoAcopio);
            Assert.Equal("SB-01", siloBolsa.Codigo);
            Assert.Equal("Soja", siloBolsa.Cultivo);
            Assert.Equal("Lote 1", siloBolsa.Lote);
            Assert.Equal("Campo Norte", siloBolsa.Campo);
            Assert.Equal("1ra", siloBolsa.Epoca);
            Assert.Equal(ahora.AddDays(-1), siloBolsa.Fecha);
            Assert.Equal(fechaIngreso, siloBolsa.FechaIngreso);
            Assert.Equal(100m, siloBolsa.CantidadActualTn);
            Assert.Equal(120m, siloBolsa.CapacidadTotalTn);
            Assert.Equal(13.5m, siloBolsa.HumedadGrano);
            Assert.Equal("Lleno", siloBolsa.Estado);
            Assert.Equal("Galpón 1", siloBolsa.Ubicacion);
            Assert.Equal("Bolsa principal", siloBolsa.Observacion);
            Assert.Equal(1500m, siloBolsa.CostoARS);
            Assert.Equal(2m, siloBolsa.CostoUSD);
            Assert.Equal(60m, siloBolsa.Longitud);
            Assert.Equal(2.7m, siloBolsa.Diametro);
            Assert.Equal(fechaEmbolsado, siloBolsa.FechaEmbolsado);

            var silo = resumen[1];
            Assert.Equal("Silo", silo.TipoAcopio);
            Assert.Equal("SI-01", silo.Codigo);
            Assert.Equal("Maíz", silo.Cultivo);
            Assert.Equal("Lote 1", silo.Lote);
            Assert.Equal("Campo Norte", silo.Campo);
            Assert.Equal("2da", silo.Epoca);
            Assert.Equal(200m, silo.CantidadActualTn);
            Assert.Equal(300m, silo.CapacidadTotalTn);
            Assert.Equal(14.2m, silo.HumedadGrano);
            Assert.Equal("Activo", silo.Estado);
            Assert.Equal("Planta", silo.Ubicacion);
            Assert.Equal("Silo chato", silo.Observacion);
            Assert.Equal(2500m, silo.CostoARS);
            Assert.Equal(3m, silo.CostoUSD);
            Assert.Equal("Chato", silo.TipoSilo);
            Assert.True(silo.Aireacion);
            Assert.Equal(18.5m, silo.TemperaturaGrano);

            // Los costos de acopio no se duplican en los totales de campaña
            Assert.Equal(4000m, result.Data.CostoAcopiosArs);
            Assert.Equal(5m, result.Data.CostoAcopiosUsd);
            Assert.Equal(4000m, result.Data.CostoTotalArs);
            Assert.Equal(5m, result.Data.CostoTotalUsd);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_SinAcopios_DebeGuardarListaVacia()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });

            // Act
            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("[]", result.Data.ResumenAcopioJson);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_NoIncluyeAcopiosDeOtraLicenciaOOtraCampania()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña 2024/25",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-18)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Acopio" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EnumClass.EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3)
            });

            // Acopio de la campaña y licencia actuales (debe incluirse)
            await AddTestDataAsync(new Acopio
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                TipoAcopio = EnumClass.TipoAcopio.SiloBolsa,
                Codigo = "PROPIO",
                Fecha = ahora,
                IdCultivo = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                CantidadActualTn = 50m,
                CostoARS = 100m,
                RegistrationUser = TestUserAuth.UserName
            });
            // Acopio de otra licencia
            await AddTestDataAsync(new Acopio
            {
                Id = 2,
                IdLicencia = 2,
                IdCampania = 1,
                TipoAcopio = EnumClass.TipoAcopio.Silo,
                Codigo = "OTRA-LICENCIA",
                Fecha = ahora,
                IdCultivo = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                CantidadActualTn = 75m,
                CostoARS = 200m,
                RegistrationUser = "otro_usuario"
            });
            // Acopio de otra campaña
            await AddTestDataAsync(new Acopio
            {
                Id = 3,
                IdLicencia = 1,
                IdCampania = 2,
                TipoAcopio = EnumClass.TipoAcopio.PlantaExterna,
                Codigo = "OTRA-CAMPANIA",
                Fecha = ahora,
                IdCultivo = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                CantidadActualTn = 90m,
                CostoARS = 300m,
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);

            var resumen = JsonSerializer.Deserialize<List<ResumenAcopio>>(result.Data.ResumenAcopioJson);
            Assert.NotNull(resumen);
            Assert.Single(resumen);
            Assert.Equal("PROPIO", resumen[0].Codigo);
        }

        [Fact]
        public async Task GetByIdCampania_DebeRetornarReporte_CuandoExiste()
        {
            // Arrange
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = 1,
                IdCampania = 7,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            });

            // Act
            var result = await _cierreCampaniaService.GetByIdCampania(7);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(7, result.Data.IdCampania);
        }

        [Fact]
        public async Task GetByIdCampania_DebeRetornarNotFound_CuandoNoExiste()
        {
            var result = await _cierreCampaniaService.GetByIdCampania(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_DosVecesMismaCampania_MantieneUnSoloReporte()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote Test",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10
            });

            var primero = await _cierreCampaniaService.GenerarReporteCierreAsync(1);
            DbContext.ChangeTracker.Clear();
            var segundo = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(primero.Success, primero.ErrorMessage);
            Assert.True(segundo.Success, segundo.ErrorMessage);
            var reportes = await DbContext.ReportesCierreCampania
                .IgnoreQueryFilters()
                .Where(r => r.IdCampania == 1)
                .ToListAsync();
            Assert.Single(reportes);
            Assert.Equal(segundo.Data!.Id, reportes[0].Id);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_DebeDelegarEnPdfService()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            // Act
            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.NotEmpty(result.Data);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_SinLicenciaEnReporteNiEnContexto_NoAplicaMarca()
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarPdfCierreCampaniaAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            MarcaAsesor? marcaCapturada = new MarcaAsesor();
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));

            var service = new CierreCampaniaService(
                GetService<IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                user.Object,
                PdfServiceMock.Object,
                plan.Object);
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = null,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await service.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PorIdInexistente_LanzaExcepcion()
        {
            await Assert.ThrowsAsync<Exception>(() =>
                _cierreCampaniaService.GenerarPdfReporteAsync(999));
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_ConMarcaAsesor_EnviaMarcaDeLaLicenciaAlPdf()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia paga",
                Activo = true,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Propio",
                EmailContacto = "propio@test.local"
            });
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 2,
                NombreComercial = "Asesor Ajeno"
            });

            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = ahora.AddMonths(-6),
                FechaFin = ahora
            };

            MarcaAsesor? marcaCapturada = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1, 2, 3 }));

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success);
            Assert.NotNull(marcaCapturada);
            Assert.Equal("Asesor Propio", marcaCapturada!.NombreComercial);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PorId_ConMarcaAsesor_EnviaMarcaYReporteAlPdf()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia paga",
                Activo = true,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                FechaInicio = ahora.AddMonths(-6)
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 10,
                NombreCampania = "Campaña 2025/26",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = ahora.AddMonths(-6),
                FechaFin = ahora
            });
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Propio"
            });

            ReporteCierreCampania? reporteCapturado = null;
            MarcaAsesor? marcaCapturada = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((reporte, marca) =>
                {
                    reporteCapturado = reporte;
                    marcaCapturada = marca;
                })
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 4, 5, 6 }));

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(10);

            Assert.True(result.Success);
            Assert.Equal(new byte[] { 4, 5, 6 }, result.Data);
            Assert.NotNull(reporteCapturado);
            Assert.Equal(10, reporteCapturado!.Id);
            Assert.NotNull(marcaCapturada);
            Assert.Equal("Asesor Propio", marcaCapturada!.NombreComercial);
        }

        // ============================================================
        // Límites del Plan Gratuito en cierre/PDF
        // ============================================================

        private Task SembrarLicenciaAsync(bool esPlanGratuito = true)
            => AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        private Task SembrarCampaniaAsync(int id = 1, int idLicencia = 1)
            => AddTestDataAsync(new Campania
            {
                Id = id,
                Nombre = $"Campaña {id}",
                IdLicencia = idLicencia,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });

        [Fact]
        public async Task GenerarReporteCierreAsync_PlanGratuito_PermiteGenerarYRegenerarUnSoloReporte()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();

            var primero = await _cierreCampaniaService.GenerarReporteCierreAsync(1);
            DbContext.ChangeTracker.Clear();
            var segundo = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(primero.Success, primero.ErrorMessage);
            Assert.True(segundo.Success, segundo.ErrorMessage);
            var reportes = await DbContext.ReportesCierreCampania
                .IgnoreQueryFilters()
                .Where(r => r.IdCampania == 1)
                .ToListAsync();
            Assert.Single(reportes);
            Assert.Equal(segundo.Data!.Id, reportes[0].Id);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_PlanGratuitoConDosReportesHistoricos_RechazaSinBorrar()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var reportes = await DbContext.ReportesCierreCampania
                .IgnoreQueryFilters()
                .Where(r => r.IdCampania == 1)
                .ToListAsync();
            Assert.Equal(2, reportes.Count);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_CampaniaDeOtraLicencia_DevuelveNotFound()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(id: 2, idLicencia: 2);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(2);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Contains("campaña", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.ReportesCierreCampania.IgnoreQueryFilters().CountAsync());
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_PlanNoGratuito_PermiteGenerar()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await SembrarCampaniaAsync();

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PlanGratuito_PermiteUnPdf()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotEmpty(result.Data);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PlanGratuitoCampaniaDeOtraLicencia_DevuelveNotFound()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(id: 2, idLicencia: 2);
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña ajena",
                IdLicencia = 1,
                IdCampania = 2,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            PdfServiceMock.Verify(p => p.GenerarPdfCierreCampaniaAsync(
                It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()), Times.Never);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PorId_CampaniaDeOtraLicencia_DevuelveNotFound()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(id: 2, idLicencia: 2);
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 10,
                NombreCampania = "Campaña ajena",
                IdLicencia = 1,
                IdCampania = 2,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            });

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(10);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PlanNoGratuito_Permite()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await SembrarCampaniaAsync();
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
        }

        // ============================================================
        // Margen/rentabilidad del cierre y marca por plan
        // ============================================================

        [Fact]
        public async Task GenerarReporteCierreAsync_ConPrecioConfiguradoYVariosCultivos_CalculaMargenYRentabilidad()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja",
                superficieLote: 10m, rendimiento: 5m, superficieCosechada: 10m,
                costoArs: 1000m, costoUsd: 100m);
            await AgregarCicloConCosechaAsync(
                idLote: 2, idCiclo: 2, idCosecha: 2, idCultivo: 2, nombreCultivo: "Maiz",
                superficieLote: 5m, rendimiento: 4m, superficieCosechada: null,
                costoArs: 500m, costoUsd: 50m);
            await AgregarGastoAsync(id: 1, idCampania: 1, ars: 500m, usd: 5m);
            await AgregarPrecioAsync(id: 1, idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);
            await AgregarPrecioAsync(id: 2, idCampania: 1, idCultivo: 2, ars: 200000m, usd: 200m);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.True(reporte.PrecioConfigurado);
            Assert.True(reporte.MargenDisponible);
            Assert.Null(reporte.MensajeMargen);
            // Producción: 5*10=50 t a 100.000 = 5.000.000 ARS / 5.000 USD
            //            4*5=20 t a 200.000 = 4.000.000 ARS / 4.000 USD
            // Costos: labores 1.500 ARS / 150 USD + gastos 500 ARS / 5 USD
            Assert.Equal(9000000m - 2000m, reporte.MargenBrutoARS);
            Assert.Equal(9000m - 155m, reporte.MargenBrutoUSD);
            Assert.Equal(Math.Round((9000000m - 2000m) / 2000m * 100m, 1), reporte.RentabilidadProyectada);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_SinPrecioConfigurado_NoInventaMargenYMuestraMensaje()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja");

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.False(reporte.PrecioConfigurado);
            Assert.False(reporte.MargenDisponible);
            Assert.Null(reporte.MargenBrutoARS);
            Assert.Null(reporte.MargenBrutoUSD);
            Assert.Null(reporte.RentabilidadProyectada);
            Assert.Equal("Falta configurar el precio de grano para la campaña y cultivo del reporte.", reporte.MensajeMargen);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_SinCosechasConRendimiento_NoCalculaMargen()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja",
                rendimiento: null, superficieCosechada: 10m);
            await AgregarCicloConCosechaAsync(
                idLote: 2, idCiclo: 2, idCosecha: 2, idCultivo: 2, nombreCultivo: "Maiz",
                superficieLote: null, rendimiento: 5m, superficieCosechada: null);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.False(reporte.PrecioConfigurado);
            Assert.False(reporte.MargenDisponible);
            Assert.Null(reporte.MargenBrutoARS);
            Assert.Null(reporte.MargenBrutoUSD);
            Assert.Null(reporte.RentabilidadProyectada);
            Assert.Equal("Sin cosechas con rendimiento para calcular el margen.", reporte.MensajeMargen);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_ConCostoCero_CalculaMargenSinRentabilidad()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja",
                superficieLote: 10m, rendimiento: 5m, superficieCosechada: 10m,
                costoArs: 0m, costoUsd: 0m);
            await AgregarPrecioAsync(id: 1, idCampania: 1, idCultivo: 1, ars: 40000m, usd: 40m);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.True(reporte.PrecioConfigurado);
            Assert.True(reporte.MargenDisponible);
            Assert.Equal(50m * 40000m, reporte.MargenBrutoARS);
            Assert.Equal(50m * 40m, reporte.MargenBrutoUSD);
            Assert.Null(reporte.RentabilidadProyectada);
            Assert.Null(reporte.MensajeMargen);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_CampaniaHistorica_UsaPrecioDeEsaCampania()
        {
            await SembrarBaseCierreAsync(idCampania: 1, nombre: "Campaña 2025/26");
            await SembrarBaseCierreAsync(idCampania: 2, nombre: "Campaña 2024/25", crearCampo: false);
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, idCampania: 2,
                nombreCultivo: "Soja", superficieLote: 10m, rendimiento: 5m, superficieCosechada: 10m,
                costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(id: 1, idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);
            await AgregarPrecioAsync(id: 2, idCampania: 2, idCultivo: 1, ars: 300000m, usd: 300m);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(2);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.True(reporte.MargenDisponible);
            Assert.Equal(50m * 300000m - 1000m, reporte.MargenBrutoARS);
            Assert.Equal(50m * 300m - 100m, reporte.MargenBrutoUSD);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PlanGratuito_IgnoraMarcaAsesor()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await SembrarCampaniaAsync();
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Pro"
            });

            MarcaAsesor? marcaCapturada = new MarcaAsesor();
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_PlanNoGratuito_EnviaMarcaAsesor()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await SembrarCampaniaAsync();
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Pro"
            });

            MarcaAsesor? marcaCapturada = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = 1,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(marcaCapturada);
            Assert.Equal("Asesor Pro", marcaCapturada!.NombreComercial);
        }

        [Fact]
        public async Task GenerarPdfReporteAsync_ReporteSinLicencia_UsaLaDelContextoParaGateDeMarca()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await SembrarCampaniaAsync();
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Pro"
            });

            MarcaAsesor? marcaCapturada = new MarcaAsesor();
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var reporte = new ReporteCierreCampania
            {
                Id = 1,
                NombreCampania = "Campaña 1",
                IdLicencia = null,
                IdCampania = 1,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6),
                FechaFin = TimeHelper.GetArgentinaTime()
            };

            var result = await _cierreCampaniaService.GenerarPdfReporteAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(marcaCapturada);
        }

        private async Task SembrarBaseCierreAsync(int idCampania = 1, string nombre = "Campaña 2025/26", bool crearCampo = true)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            if (crearCampo)
            {
                await AddTestDataAsync(new Campo
                {
                    Id = 1,
                    Nombre = "Campo Test",
                    IdLicencia = 1
                });
            }
            await AddTestDataAsync(new Campania
            {
                Id = idCampania,
                Nombre = nombre,
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-6)
            });
        }

        private async Task AgregarCicloConCosechaAsync(
            int idLote,
            int idCiclo,
            int idCosecha,
            int idCultivo,
            int idCampania = 1,
            string nombreCultivo = "Soja",
            decimal? superficieLote = 10m,
            decimal? rendimiento = 5m,
            decimal? superficieCosechada = 10m,
            decimal costoArs = 1000m,
            decimal costoUsd = 100m)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Cultivo
            {
                Id = idCultivo,
                Nombre = nombreCultivo,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = idLote,
                Nombre = $"Lote {idLote}",
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = idCampania,
                SuperficieHectareas = superficieLote
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = idCiclo,
                IdLicencia = 1,
                IdLote = idLote,
                IdCultivo = idCultivo,
                IdCampania = idCampania,
                FechaInicio = ahora.AddDays(-90)
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = idCosecha,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdLote = idLote,
                IdCultivo = idCultivo,
                IdCicloCultivo = idCiclo,
                IdTipoActividad = (int)EnumClass.TipoActividadEnum.Cosecha,
                IdMoneda = 1,
                Fecha = ahora.AddDays(-1),
                Rendimiento = rendimiento,
                SuperficieCosechada = superficieCosechada,
                CostoARS = costoArs,
                CostoUSD = costoUsd
            });
        }

        private Task AgregarGastoAsync(int id, int idCampania, decimal ars, decimal usd)
            => AddTestDataAsync(new Gasto
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = idCampania,
                TipoGasto = EnumClass.TipoGastoEnum.Otros,
                Observacion = "Gasto de cierre",
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = ars,
                CostoARS = ars,
                CostoUSD = usd,
                IdMoneda = 1
            });

        [Fact]
        public async Task GenerarReporteCierreAsync_ConVentasReales_CalculaIngresosMargenRealSinDobleConteo()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja",
                superficieLote: 10m, rendimiento: 5m, superficieCosechada: 10m,
                costoArs: 1000m, costoUsd: 100m);
            await AgregarGastoAsync(id: 1, idCampania: 1, ars: 500m, usd: 5m);
            await AgregarPrecioAsync(id: 1, idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);
            await AgregarVentaAsync(id: 1, idCampania: 1, idCultivo: 1, toneladas: 10m, totalArs: 2_500_000m, totalUsd: 2500m);
            await AgregarVentaAsync(id: 2, idCampania: 1, idCultivo: 1, toneladas: 99m, totalArs: 9_000_000m, totalUsd: 9000m, anulada: true);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            // Costos: cosecha 1.000 ARS / 100 USD + gasto 500 ARS / 5 USD (sin sumar dos veces).
            Assert.Equal(1, reporte.CantidadVentas);
            Assert.Equal(10m, reporte.ToneladasVendidas);
            Assert.Equal(2_500_000m, reporte.IngresoRealARS);
            Assert.Equal(2500m, reporte.IngresoRealUSD);
            Assert.Equal(2_498_500m, reporte.MargenRealARS);
            Assert.Equal(2395m, reporte.MargenRealUSD);
            Assert.Equal(Math.Round((2_500_000m - 1500m) / 1500m * 100m, 1), reporte.RentabilidadReal);
            // El margen estimado con precio configurado sigue disponible.
            Assert.True(reporte.MargenDisponible);
            Assert.Equal(5_000_000m - 1500m, reporte.MargenBrutoARS);
        }

        [Fact]
        public async Task GenerarReporteCierreAsync_ConVentasRealesYCostoCero_NoCalculaRentabilidadReal()
        {
            await SembrarBaseCierreAsync();
            await AgregarCicloConCosechaAsync(
                idLote: 1, idCiclo: 1, idCosecha: 1, idCultivo: 1, nombreCultivo: "Soja",
                superficieLote: 10m, rendimiento: 5m, superficieCosechada: 10m,
                costoArs: 0m, costoUsd: 0m);
            await AgregarVentaAsync(id: 1, idCampania: 1, idCultivo: 1, toneladas: 10m, totalArs: 1_000_000m, totalUsd: 1000m);

            var result = await _cierreCampaniaService.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var reporte = result.Data!;
            Assert.Equal(1_000_000m, reporte.IngresoRealARS);
            Assert.Equal(1_000_000m, reporte.MargenRealARS);
            Assert.Equal(1000m, reporte.MargenRealUSD);
            Assert.Null(reporte.RentabilidadReal);
            Assert.False(reporte.MargenDisponible);
        }

        private Task AgregarVentaAsync(
            int id,
            int idCampania,
            int idCultivo,
            decimal toneladas,
            decimal totalArs,
            decimal totalUsd,
            bool anulada = false)
            => AddTestDataAsync(new VentaGrano
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdCultivo = idCultivo,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Cantidad = toneladas,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = toneladas,
                PrecioTonelada = toneladas > 0 ? totalArs / toneladas : 0m,
                PrecioToneladaARS = toneladas > 0 ? totalArs / toneladas : 0m,
                PrecioToneladaUSD = toneladas > 0 ? totalUsd / toneladas : 0m,
                TotalARS = totalArs,
                TotalUSD = totalUsd,
                IdMoneda = 1,
                Anulada = anulada
            });

        private Task AgregarPrecioAsync(int id, int idCampania, int idCultivo, decimal ars, decimal usd)
            => AddTestDataAsync(new PrecioGrano
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdCultivo = idCultivo,
                IdMoneda = 1,
                PrecioTonelada = ars,
                PrecioToneladaARS = ars,
                PrecioToneladaUSD = usd,
                FechaVigencia = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime())
            });
    }
}
