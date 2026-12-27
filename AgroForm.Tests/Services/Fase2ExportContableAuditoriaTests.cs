using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ExportContableAuditoriaTests : ServiceTestBase
    {
        private ExportContableService CrearServicio()
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ExportContableService>.Instance,
                GetService<IUserContext>());

        private async Task SembrarAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Nombre = "Lote 1",
                SuperficieHectareas = 10m
            });
        }

        [Fact]
        public async Task ExportCsvXlsxPdf_RegistraAuditoriaPersistenteConLicenciaUsuarioYFiltros()
        {
            await SembrarAsync();
            var service = CrearServicio();

            var csv = await service.GenerarCsvAsync(1);
            var xlsx = await service.GenerarXlsxAsync(1, 1, 1);
            var pdf = await service.GenerarPdfAsync(1);

            Assert.True(csv.Success, csv.ErrorMessage);
            Assert.True(xlsx.Success, xlsx.ErrorMessage);
            Assert.True(pdf.Success, pdf.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var auditorias = await DbContext.AuditoriasExportacion
                .AsNoTracking()
                .OrderBy(a => a.Id)
                .ToListAsync();

            Assert.Equal(3, auditorias.Count);

            var aCsv = auditorias[0];
            Assert.Equal(1, aCsv.IdLicencia);
            Assert.Equal(1, aCsv.IdCampania);
            Assert.Null(aCsv.IdCampo);
            Assert.Null(aCsv.IdLote);
            Assert.Equal("csv", aCsv.Formato);
            Assert.Equal(csv.Data!.NombreArchivo, aCsv.NombreArchivo);
            Assert.Null(aCsv.FiltrosJson);
            Assert.Equal(1, aCsv.IdUsuario);
            Assert.NotNull(aCsv.RegistrationDate);

            var aXlsx = auditorias[1];
            Assert.Equal("xlsx", aXlsx.Formato);
            Assert.Equal(1, aXlsx.IdCampo);
            Assert.Equal(1, aXlsx.IdLote);
            Assert.Contains("\"idCampo\":1", aXlsx.FiltrosJson);
            Assert.Contains("\"idLote\":1", aXlsx.FiltrosJson);

            var aPdf = auditorias[2];
            Assert.Equal("pdf", aPdf.Formato);
            Assert.Equal(pdf.Data!.NombreArchivo, aPdf.NombreArchivo);
            Assert.Equal(1, aPdf.IdLicencia);
        }

        [Fact]
        public async Task Export_ErrorDeCampaniaNoRegistraAuditoria()
        {
            await SembrarAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal(0, await DbContext.AuditoriasExportacion.CountAsync());
        }
    }
}
