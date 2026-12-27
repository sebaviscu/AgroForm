using System.Text;
using AgroForm.Business.Services;
using AgroForm.Model;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PdfServiceMarcaAsesorTests
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private readonly PdfService _pdfService = new();

        private static string ExtraerTextoCompleto(byte[] pdfBytes)
        {
            using var reader = new PdfReader(new MemoryStream(pdfBytes));
            using var pdf = new PdfDocument(reader);
            var texto = new StringBuilder();
            for (int pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
            {
                texto.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
            }
            return texto.ToString();
        }

        private static ReporteCierreCampania CrearReporte() => new()
        {
            IdLicencia = 1,
            IdCampania = 1,
            NombreCampania = "Campaña 2025/26",
            FechaInicio = new DateTime(2026, 7, 1),
            FechaFin = new DateTime(2026, 12, 20),
            FechaCreacion = new DateTime(2026, 12, 20),
            SuperficieTotalHa = 100m,
            ToneladasProducidas = 350m,
            RendimientoPromedioHa = 3.5m,
            CostoPorHaArs = 2000m,
            CostoPorToneladaArs = 571.43m,
            CostoPorHaUsd = 2m,
            CostoPorToneladaUsd = 0.57m,
            GastosPorCategoriaJson = "[]",
            ResumenPorCultivoJson = "[]",
            ResumenPorCampoJson = "[]",
            ResumenPorLoteJson = "[]",
            ResumenAcopioJson = "[]"
        };

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaCompleta_IncluyeMarcaYFooterRindeCampo()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Agro",
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("Asesor Agro", texto);
            Assert.Contains("asesor@test.local", texto);
            Assert.Contains("+54 11 5555-1234", texto);
            Assert.Contains("CAMPAÑA 2025/26", texto, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Generado por el Sistema de Gestión RindeCampo", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaSinLogo_IncluyeNombreYContacto()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Sin Logo",
                EmailContacto = "sinlogo@test.local",
                TelefonoContacto = null
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("Asesor Sin Logo", texto);
            Assert.Contains("sinlogo@test.local", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaSoloNombre_IncluyeNombre()
        {
            var marca = new MarcaAsesor { NombreComercial = "Solo Nombre" };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("Solo Nombre", ExtraerTextoCompleto(result.Data!));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaSoloContacto_IncluyeContacto()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "   ",
                EmailContacto = "contacto@test.local",
                TelefonoContacto = "+54 11 4444-0000"
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("contacto@test.local", texto);
            Assert.Contains("+54 11 4444-0000", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaSoloLogo_GeneraPdfConLogo()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = string.Empty,
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Length > 0);
            Assert.Contains("CAMPAÑA 2025/26", ExtraerTextoCompleto(result.Data), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMarcaVacia_NoAgregaMarcaYGeneraPdf()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "  ",
                EmailContacto = " ",
                TelefonoContacto = null
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("CAMPAÑA 2025/26", ExtraerTextoCompleto(result.Data!), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConLogoInvalido_GeneraPdfSinLogo()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Logo Roto",
                LogoContenido = new byte[] { 1, 2, 3, 4 },
                LogoContentType = "image/png"
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("Asesor Logo Roto", texto);
            Assert.Contains("CAMPAÑA 2025/26", texto, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConColoresYTextoPie_AplicaMarcaEnPdf()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Con Marca",
                ColorPrimario = "#0d6efd",
                ColorSecundario = "#369",
                TextoPie = "  Cierre confidencial de Asesor Con Marca  "
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("Cierre confidencial de Asesor Con Marca", texto);
            Assert.Contains("Generado por el Sistema de Gestión RindeCampo", texto);

            var (primario, secundario) = PdfService.ResolverColoresHexMarca(marca);
            Assert.Equal("#0D6EFD", primario);
            Assert.Equal("#336699", secundario);

            var colorPrimario = PdfService.ParsearColorHex("#0D6EFD");
            Assert.NotNull(colorPrimario);
            var canales = colorPrimario!.GetColorValue();
            Assert.Equal(13f / 255f, canales[0], 3);
            Assert.Equal(110f / 255f, canales[1], 3);
            Assert.Equal(253f / 255f, canales[2], 3);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConColoresInvalidosYLogoInvalido_UsaFallbackYGeneraPdf()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Fallback",
                ColorPrimario = "rojo; background:url(x)",
                ColorSecundario = "#FFFF00",
                TextoPie = "Pie de respaldo",
                LogoContenido = new byte[] { 1, 2, 3, 4 },
                LogoContentType = "image/png"
            };

            var (primario, secundario) = PdfService.ResolverColoresHexMarca(marca);
            Assert.Equal("#2C3E50", primario);
            Assert.Equal("#34495E", secundario);
            Assert.Null(PdfService.ParsearColorHex("no-es-color"));
            Assert.Null(PdfService.ParsearColorHex("javascript:alert(1)"));
            Assert.Null(PdfService.ParsearColorHex("#FFFF00"));

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("Asesor Fallback", texto);
            Assert.Contains("Pie de respaldo", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_SinMarcaMantieneColoresPorDefecto()
        {
            var (primario, secundario) = PdfService.ResolverColoresHexMarca(null);
            Assert.Equal("#2C3E50", primario);
            Assert.Equal("#34495E", secundario);

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte());

            Assert.True(result.Success, result.ErrorMessage);
            Assert.DoesNotContain("Cierre confidencial", ExtraerTextoCompleto(result.Data!));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMargenDisponible_MuestraMargenYRentabilidad()
        {
            var reporte = CrearReporte();
            reporte.MargenDisponible = true;
            reporte.PrecioConfigurado = true;
            reporte.MargenBrutoARS = 1234567.89m;
            reporte.MargenBrutoUSD = 1234.56m;
            reporte.RentabilidadProyectada = 45.6m;

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("MARGEN Y RENTABILIDAD", texto);
            Assert.Contains("Margen Bruto ARS", texto);
            Assert.Contains("Margen Bruto USD", texto);
            Assert.Contains("Rentabilidad", texto);
            Assert.Contains(reporte.MargenBrutoARS.Value.ToString("N0"), texto);
            Assert.Contains(reporte.MargenBrutoUSD.Value.ToString("N2"), texto);
            Assert.Contains(reporte.RentabilidadProyectada.Value.ToString("N1"), texto);
            Assert.DoesNotContain("Margen no disponible", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_SinMargenConMensaje_MuestraAviso()
        {
            var reporte = CrearReporte();
            reporte.MargenDisponible = false;
            reporte.MensajeMargen = "Falta configurar el precio de grano para la campaña y cultivo del reporte.";

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("MARGEN Y RENTABILIDAD", texto);
            Assert.Contains("Margen no disponible", texto);
            Assert.Contains("Falta configurar el precio de grano", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_SinMargenNiMensaje_MuestraMensajePorDefecto()
        {
            var reporte = CrearReporte();
            reporte.MargenDisponible = false;
            reporte.MensajeMargen = "   ";

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("Sin precio configurado para calcular el margen.",
                ExtraerTextoCompleto(result.Data!));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConMargenYRentabilidadNula_MuestraNoCalculada()
        {
            var reporte = CrearReporte();
            reporte.MargenDisponible = true;
            reporte.PrecioConfigurado = true;
            reporte.MargenBrutoARS = 5000m;
            reporte.MargenBrutoUSD = 5m;
            reporte.RentabilidadProyectada = null;

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("No calculada (costo cero)", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_FooterUsaHoraArgentina()
        {
            var antes = TimeHelper.GetArgentinaTime();
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporte());
            var despues = TimeHelper.GetArgentinaTime();

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            var fechaAntes = antes.ToString("dd/MM/yyyy");
            var fechaDespues = despues.ToString("dd/MM/yyyy");
            Assert.True(texto.Contains($"el {fechaAntes}") || texto.Contains($"el {fechaDespues}"));
        }
    }
}
