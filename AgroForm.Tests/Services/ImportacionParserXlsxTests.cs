using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ImportacionParserXlsxTests : ServiceTestBase
    {
        private ImportacionService CrearServicio(
            ICampoService? campo = null,
            ILoteService? lote = null,
            IUserContext? user = null,
            IConfiguration? config = null)
        {
            return new ImportacionService(
                GetService<IUnitOfWork>(),
                campo ?? GetService<ICampoService>(),
                lote ?? GetService<ILoteService>(),
                GetService<IPlanLicenciaService>(),
                user ?? GetService<IUserContext>(),
                config ?? GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
        }

        private static IConfiguration CrearConfig(Dictionary<string, string?> valores)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores)
                .Build();
        }

        private async Task SeedCampaniaAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private static byte[] CrearXlsx(params (string Nombre, string Contenido)[] entradas)
        {
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (nombre, contenido) in entradas)
                {
                    var entrada = zip.CreateEntry(nombre);
                    using var stream = entrada.Open();
                    var bytes = Encoding.UTF8.GetBytes(contenido);
                    stream.Write(bytes, 0, bytes.Length);
                }
            }

            return memoria.ToArray();
        }

        private const string Cabecera =
            "<row r=\"1\">" +
            "<c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c>" +
            "<c r=\"B1\" t=\"inlineStr\"><is><t>Lote</t></is></c>" +
            "<c r=\"C1\" t=\"inlineStr\"><is><t>Superficie</t></is></c>" +
            "<c r=\"D1\" t=\"inlineStr\"><is><t>Ubicacion</t></is></c>" +
            "<c r=\"E1\" t=\"inlineStr\"><is><t>Latitud</t></is></c>" +
            "<c r=\"F1\" t=\"inlineStr\"><is><t>Longitud</t></is></c>" +
            "</row>";

        private const string HojaMinima =
            "<worksheet><sheetData>" + Cabecera +
            "<row r=\"2\">" +
            "<c r=\"A2\" t=\"inlineStr\"><is><t>Campo X</t></is></c>" +
            "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote X</t></is></c>" +
            "<c r=\"C2\"><v>1</v></c>" +
            "<c r=\"E2\"><v>-34.5</v></c>" +
            "<c r=\"F2\"><v>-58.4</v></c>" +
            "</row></sheetData></worksheet>";

        private const string StylesXlsx =
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"14\">" +
            "<numFmt numFmtId=\"abc\" formatCode=\"yyyy-mm-dd\"/>" +
            "<numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd\"/>" +
            "<numFmt numFmtId=\"165\" formatCode=\"yyyy-mm-dd hh:mm\"/>" +
            "<numFmt numFmtId=\"166\" formatCode=\"hh:mm\"/>" +
            "<numFmt numFmtId=\"167\" formatCode=\"dd/mm/yyyy\"/>" +
            "<numFmt numFmtId=\"168\" formatCode=\"ss\"/>" +
            "<numFmt numFmtId=\"169\" formatCode=\"&quot;Día&quot; 0.00\"/>" +
            "<numFmt numFmtId=\"170\" formatCode=\"0.00\\y\"/>" +
            "<numFmt numFmtId=\"171\" formatCode=\"[Red]0.00\"/>" +
            "<numFmt numFmtId=\"172\" formatCode=\"[Red 0.00\"/>" +
            "<numFmt numFmtId=\"173\" formatCode=\"0.00_);(0.00)\"/>" +
            "<numFmt numFmtId=\"174\" formatCode=\"* #,##0\"/>" +
            "<numFmt numFmtId=\"175\" formatCode=\"General\"/>" +
            "<numFmt numFmtId=\"176\"/>" +
            "<numFmt numFmtId=\"177\" formatCode=\"mm\"/>" +
            "</numFmts>" +
            "<cellXfs count=\"21\">" +
            "<xf numFmtId=\"0\"/>" +
            "<xf numFmtId=\"14\"/>" +
            "<xf numFmtId=\"164\"/>" +
            "<xf numFmtId=\"165\"/>" +
            "<xf numFmtId=\"166\"/>" +
            "<xf numFmtId=\"167\"/>" +
            "<xf numFmtId=\"168\"/>" +
            "<xf numFmtId=\"169\"/>" +
            "<xf numFmtId=\"170\"/>" +
            "<xf numFmtId=\"171\"/>" +
            "<xf numFmtId=\"172\"/>" +
            "<xf numFmtId=\"173\"/>" +
            "<xf numFmtId=\"174\"/>" +
            "<xf numFmtId=\"175\"/>" +
            "<xf numFmtId=\"176\"/>" +
            "<xf numFmtId=\"45\"/>" +
            "<xf numFmtId=\"22\"/>" +
            "<xf numFmtId=\"abc\"/>" +
            "<xf/>" +
            "<xf numFmtId=\"999\"/>" +
            "<xf numFmtId=\"177\"/>" +
            "</cellXfs>" +
            "</styleSheet>";

        private const string WorkbookDosHojasVisibles =
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets>" +
            "<sheet name=\"Oculta\" sheetId=\"1\" state=\"hidden\" r:id=\"rId1\"/>" +
            "<sheet name=\"MuyOculta\" sheetId=\"2\" state=\"veryHidden\" r:id=\"rId2\"/> " +
            "<sheet name=\"Visible\" sheetId=\"3\" state=\"visible\" r:id=\"rId3\"/>" +
            "</sheets></workbook>";

        private const string RelsTresHojas =
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/>" +
            "<Relationship Id=\"rId2\" Target=\"worksheets/sheet2.xml\"/>" +
            "<Relationship Id=\"rId3\" Target=\"worksheets/sheet3.xml\"/>" +
            "</Relationships>";

        private static string HojaConCampo(string campo)
        {
            return "<worksheet><sheetData>" + Cabecera +
                "<row r=\"2\">" +
                $"<c r=\"A2\" t=\"inlineStr\"><is><t>{campo}</t></is></c>" +
                "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote 1</t></is></c>" +
                "<c r=\"C2\"><v>1</v></c>" +
                "<c r=\"E2\"><v>-34.5</v></c>" +
                "<c r=\"F2\"><v>-58.4</v></c>" +
                "</row></sheetData></worksheet>";
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxConHojasOcultas_UsaPrimeraVisible()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var bytes = CrearXlsx(
                ("xl/workbook.xml", WorkbookDosHojasVisibles),
                ("xl/_rels/workbook.xml.rels", RelsTresHojas),
                ("xl/worksheets/sheet1.xml", HojaConCampo("Campo Oculto")),
                ("xl/worksheets/sheet2.xml", HojaConCampo("Campo Muy Oculto")),
                ("xl/worksheets/sheet3.xml", HojaConCampo("Campo Visible")));

            var result = await servicio.PrevisualizarAsync("libro.xlsx", bytes);

            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!.Filas);
            Assert.Equal("Campo Visible", fila.CampoNombre);
            Assert.Equal("Valida", fila.Estado);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxTodasLasHojasOcultas_UsaPrimeraComoFallback()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string workbook =
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                "<sheets>" +
                "<sheet name=\"Oculta 1\" sheetId=\"1\" state=\"hidden\" r:id=\"rId1\"/>" +
                "<sheet name=\"Oculta 2\" sheetId=\"2\" state=\"hidden\" r:id=\"rId2\"/>" +
                "</sheets></workbook>";
            const string rels =
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/>" +
                "<Relationship Id=\"rId2\" Target=\"worksheets/sheet2.xml\"/>" +
                "</Relationships>";

            var bytes = CrearXlsx(
                ("xl/workbook.xml", workbook),
                ("xl/_rels/workbook.xml.rels", rels),
                ("xl/worksheets/sheet1.xml", HojaConCampo("Campo Fallback")),
                ("xl/worksheets/sheet2.xml", HojaConCampo("Campo Segunda")));

            var result = await servicio.PrevisualizarAsync("libro.xlsx", bytes);

            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!.Filas);
            Assert.Equal("Campo Fallback", fila.CampoNombre);
        }

        private static string CrearFilaFecha(
            int numero,
            string lote,
            string superficie,
            string ubicacionCelda)
        {
            return $"<row r=\"{numero}\">" +
                $"<c r=\"A{numero}\" t=\"inlineStr\"><is><t>Campo Fechas</t></is></c>" +
                $"<c r=\"B{numero}\" t=\"inlineStr\"><is><t>{lote}</t></is></c>" +
                $"<c r=\"C{numero}\"><v>{superficie}</v></c>" +
                ubicacionCelda +
                $"<c r=\"E{numero}\"><v>-34.5</v></c>" +
                $"<c r=\"F{numero}\"><v>-58.4</v></c>" +
                "</row>";
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxFechasSeriales_ConvierteSegunEstiloYLimites()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var filas = new StringBuilder();
            filas.Append(CrearFilaFecha(2, "Lote 1", "8.5", "<c r=\"D2\" s=\"1\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(3, "Lote 2", "9.5", "<c r=\"D3\" s=\"3\"><v>45000.5</v></c>"));
            filas.Append(CrearFilaFecha(4, "Lote 3", "10.5", "<c r=\"D4\" s=\"4\"><v>0.5</v></c>"));
            filas.Append(CrearFilaFecha(5, "Lote 4", "11.5", "<c r=\"D5\" s=\"1\"><v>1</v></c>"));
            filas.Append(CrearFilaFecha(6, "Lote 5", "12.5", "<c r=\"D6\" s=\"1\"><v>59</v></c>"));
            filas.Append(CrearFilaFecha(7, "Lote 6", "13.5", "<c r=\"D7\" s=\"1\"><v>60</v></c>"));
            filas.Append(CrearFilaFecha(8, "Lote 7", "14.5", "<c r=\"D8\" s=\"1\"><v>61</v></c>"));
            filas.Append(CrearFilaFecha(9, "Lote 8", "15.5", "<c r=\"D9\" s=\"1\"><v>-1</v></c>"));
            filas.Append(CrearFilaFecha(10, "Lote 9", "16.5", "<c r=\"D10\" s=\"1\"><v>3000000</v></c>"));
            filas.Append(CrearFilaFecha(11, "Lote 10", "17.5", "<c r=\"D11\" s=\"1\"><v>2958465.999999</v></c>"));
            filas.Append(CrearFilaFecha(12, "Lote 11", "18.5", "<c r=\"D12\" s=\"1\"><v>abc</v></c>"));
            filas.Append(CrearFilaFecha(13, "Lote 12", "19.5", "<c r=\"D13\" s=\"1\"><v></v></c>"));
            filas.Append(CrearFilaFecha(14, "Lote 13", "20.5", "<c r=\"D14\" s=\"2\" t=\"n\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(15, "Lote 14", "21.5", "<c r=\"D15\" s=\"2\" t=\"str\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(16, "Lote 15", "22.5", "<c r=\"D16\" s=\"99\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(17, "Lote 16", "23.5", "<c r=\"D17\" s=\"x\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(18, "Lote 17", "24.5", "<c r=\"D18\" s=\"-1\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(19, "Lote 18", "25.5", "<c r=\"D19\" s=\"5\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(20, "Lote 19", "26.5", "<c r=\"D20\" s=\"6\"><v>0.5</v></c>"));
            filas.Append(CrearFilaFecha(21, "Lote 20", "27.5", "<c r=\"D21\" s=\"15\"><v>0.25</v></c>"));
            filas.Append(CrearFilaFecha(22, "Lote 21", "28.5", "<c r=\"D22\" s=\"16\"><v>45000.75</v></c>"));
            filas.Append(CrearFilaFecha(23, "Lote 22", "29.5", "<c r=\"D23\" s=\"0\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(24, "Lote 23", "30.5", "<c r=\"D24\" s=\"17\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(25, "Lote 24", "31.5", "<c r=\"D25\" s=\"18\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(26, "Lote 25", "32.5", "<c r=\"D26\" s=\"19\"><v>45000</v></c>"));
            filas.Append(CrearFilaFecha(27, "Lote 26", "33.5", "<c r=\"D27\" s=\"1\"><v>45000.99999</v></c>"));
            filas.Append(CrearFilaFecha(28, "Lote 27", "34.5", "<c r=\"D28\" s=\"20\"><v>0.5</v></c>"));

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";
            var bytes = CrearXlsx(
                ("xl/worksheets/sheet1.xml", hoja),
                ("xl/styles.xml", StylesXlsx));

            var result = await servicio.PrevisualizarAsync("fechas.xlsx", bytes);

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(27, preview.TotalFilas);
            Assert.All(preview.Filas, f => Assert.Equal("Valida", f.Estado));

            Assert.Equal(8.5m, preview.Filas[0].SuperficieHectareas);
            Assert.Equal("2023-03-15", preview.Filas[0].Ubicacion);
            Assert.Equal("2023-03-15 12:00", preview.Filas[1].Ubicacion);
            Assert.Equal("12:00", preview.Filas[2].Ubicacion);
            Assert.Equal("1900-01-01", preview.Filas[3].Ubicacion);
            Assert.Equal("1900-02-28", preview.Filas[4].Ubicacion);
            Assert.Equal("60", preview.Filas[5].Ubicacion);
            Assert.Equal("1900-03-01", preview.Filas[6].Ubicacion);
            Assert.Equal("-1", preview.Filas[7].Ubicacion);
            Assert.Equal("3000000", preview.Filas[8].Ubicacion);
            Assert.Equal("2958465.999999", preview.Filas[9].Ubicacion);
            Assert.Equal("abc", preview.Filas[10].Ubicacion);
            Assert.Null(preview.Filas[11].Ubicacion);
            Assert.Equal("2023-03-15", preview.Filas[12].Ubicacion);
            Assert.Equal("45000", preview.Filas[13].Ubicacion);
            Assert.Equal("45000", preview.Filas[14].Ubicacion);
            Assert.Equal("45000", preview.Filas[15].Ubicacion);
            Assert.Equal("45000", preview.Filas[16].Ubicacion);
            Assert.Equal("2023-03-15", preview.Filas[17].Ubicacion);
            Assert.Equal("12:00", preview.Filas[18].Ubicacion);
            Assert.Equal("06:00", preview.Filas[19].Ubicacion);
            Assert.Equal("2023-03-15 18:00", preview.Filas[20].Ubicacion);
            Assert.Equal("45000", preview.Filas[21].Ubicacion);
            Assert.Equal("45000", preview.Filas[22].Ubicacion);
            Assert.Equal("45000", preview.Filas[23].Ubicacion);
            Assert.Equal("45000", preview.Filas[24].Ubicacion);
            Assert.Equal("2023-03-16", preview.Filas[25].Ubicacion);
            Assert.Equal("12:00", preview.Filas[26].Ubicacion);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxFormatosPersonalizadosNoFecha_NoConvierteNumeros()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var estilosNoFecha = new[] { 7, 8, 9, 10, 11, 12, 13, 14, 17, 18, 19 };
            var filas = new StringBuilder();

            for (var i = 0; i < estilosNoFecha.Length; i++)
            {
                var numero = i + 2;
                var valor = (i + 1) * 1.5;
                var valorTexto = valor.ToString(CultureInfo.InvariantCulture);
                filas.Append(CrearFilaFecha(
                    numero,
                    $"Lote {i + 1}",
                    valorTexto,
                    $"<c r=\"D{numero}\" s=\"{estilosNoFecha[i]}\"><v>{valorTexto}</v></c>"));
            }

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";
            var bytes = CrearXlsx(
                ("xl/worksheets/sheet1.xml", hoja),
                ("xl/styles.xml", StylesXlsx));

            var result = await servicio.PrevisualizarAsync("numeros.xlsx", bytes);

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(estilosNoFecha.Length, preview.TotalFilas);
            for (var i = 0; i < estilosNoFecha.Length; i++)
            {
                var fila = preview.Filas[i];
                Assert.Equal("Valida", fila.Estado);
                Assert.Equal((i + 1) * 1.5m, fila.SuperficieHectareas);
                Assert.Equal(((i + 1) * 1.5).ToString(CultureInfo.InvariantCulture), fila.Ubicacion);
            }
        }

        private const string RelsUnaHoja =
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/></Relationships>";

        private static string WorkbookConFecha1904(string valor)
        {
            return "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                $"<workbookPr date1904=\"{valor}\"/>" +
                "<sheets><sheet name=\"Hoja\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxDate1904_ConvierteSerialesYLimitaRango()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var serial2023 = (new DateTime(2023, 3, 15) - new DateTime(1904, 1, 1)).Days
                .ToString(CultureInfo.InvariantCulture);

            var filas = new StringBuilder();
            filas.Append(CrearFilaFecha(2, "Lote 1", "1", $"<c r=\"D2\" s=\"1\"><v>{serial2023}</v></c>"));
            filas.Append(CrearFilaFecha(3, "Lote 2", "2", "<c r=\"D3\" s=\"1\"><v>0</v></c>"));
            filas.Append(CrearFilaFecha(4, "Lote 3", "3", "<c r=\"D4\" s=\"1\"><v>0.5</v></c>"));
            filas.Append(CrearFilaFecha(5, "Lote 4", "4", "<c r=\"D5\" s=\"1\"><v>2958465</v></c>"));

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";

            var result = await servicio.PrevisualizarAsync(
                "fechas1904.xlsx",
                CrearXlsx(
                    ("xl/workbook.xml", WorkbookConFecha1904("1")),
                    ("xl/_rels/workbook.xml.rels", RelsUnaHoja),
                    ("xl/worksheets/sheet1.xml", hoja),
                    ("xl/styles.xml", StylesXlsx)));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.All(preview.Filas, f => Assert.Equal("Valida", f.Estado));
            Assert.Equal("2023-03-15", preview.Filas[0].Ubicacion);
            Assert.Equal("1904-01-01", preview.Filas[1].Ubicacion);
            Assert.Equal("1904-01-01 12:00", preview.Filas[2].Ubicacion);
            Assert.Equal("2958465", preview.Filas[3].Ubicacion);

            var resultTrue = await servicio.PrevisualizarAsync(
                "fechas1904true.xlsx",
                CrearXlsx(
                    ("xl/workbook.xml", WorkbookConFecha1904("true")),
                    ("xl/_rels/workbook.xml.rels", RelsUnaHoja),
                    ("xl/worksheets/sheet1.xml", HojaConCampo("Campo True")),
                    ("xl/styles.xml", StylesXlsx)));

            Assert.True(resultTrue.Success, resultTrue.ErrorMessage);
            Assert.Equal("Campo True", Assert.Single(resultTrue.Data!.Filas).CampoNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxStylesInvalidosOSinCellXfs_ManejaErroresYLimites()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var hoja = HojaConCampo("Campo Styles");

            var stylesMalo = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsx(
                    ("xl/worksheets/sheet1.xml", hoja),
                    ("xl/styles.xml", "<styleSheet>")));
            Assert.False(stylesMalo.Success);
            Assert.Equal("FORMATO_INVALIDO", stylesMalo.ErrorCode);

            var stylesDtd = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsx(
                    ("xl/worksheets/sheet1.xml", hoja),
                    ("xl/styles.xml", "<!DOCTYPE styleSheet [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]><styleSheet>&xxe;</styleSheet>")));
            Assert.False(stylesDtd.Success);
            Assert.Equal("FORMATO_INVALIDO", stylesDtd.ErrorCode);

            var stylesSinCellXfs =
                "<styleSheet><numFmts><numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd\"/></numFmts></styleSheet>";
            var hojaConNumeroFecha =
                "<worksheet><sheetData>" + Cabecera +
                "<row r=\"2\">" +
                "<c r=\"A2\" t=\"inlineStr\"><is><t>Campo Sin Xfs</t></is></c>" +
                "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote 1</t></is></c>" +
                "<c r=\"C2\"><v>1</v></c>" +
                "<c r=\"D2\" s=\"0\"><v>45000</v></c>" +
                "<c r=\"E2\"><v>-34.5</v></c>" +
                "<c r=\"F2\"><v>-58.4</v></c>" +
                "</row></sheetData></worksheet>";
            var sinXfs = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsx(
                    ("xl/worksheets/sheet1.xml", hojaConNumeroFecha),
                    ("xl/styles.xml", stylesSinCellXfs)));
            Assert.True(sinXfs.Success, sinXfs.ErrorMessage);
            Assert.Equal("45000", Assert.Single(sinXfs.Data!.Filas).Ubicacion);

            var configChica = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024"
            });
            var limitado = CrearServicio(config: configChica);
            var stylesGigante = "<styleSheet><numFmts>" +
                string.Concat(Enumerable.Repeat(
                    "<numFmt numFmtId=\"164\" formatCode=\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"/>", 500)) +
                "</numFmts></styleSheet>";
            var excedido = await limitado.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsx(
                    ("xl/worksheets/sheet1.xml", hoja),
                    ("xl/styles.xml", stylesGigante)));
            Assert.False(excedido.Success);
            Assert.Equal("LIMITE_EXCEDIDO", excedido.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxFormulasConValorCacheado_UsaValorYFechas()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string sharedStrings =
                "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<si><t>Campo Formula</t></si>" +
                "<si><t>Lote 1</t></si>" +
                "</sst>";

            var filas =
                "<row r=\"2\">" +
                "<c r=\"A2\" t=\"s\"><v>0</v></c>" +
                "<c r=\"B2\" t=\"s\"><v>1</v></c>" +
                "<c r=\"C2\"><f>10+2.5</f><v>12.5</v></c>" +
                "<c r=\"D2\" s=\"2\"><f>DATE(2023,3,15)</f><v>45000</v></c>" +
                "<c r=\"E2\"><f>-30-4.5</f><v>-34.5</v></c>" +
                "<c r=\"F2\"><f>-58.4</f><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"3\">" +
                "<c r=\"A3\" t=\"str\"><f>\"Campo\"&amp;\" Formula\"</f><v>Campo Formula</v></c>" +
                "<c r=\"B3\" t=\"inlineStr\"><is><t>Lote 2</t></is></c>" +
                "<c r=\"C3\"><f>2+3</f><v>5</v></c>" +
                "<c r=\"D3\" t=\"b\"><f>TRUE()</f><v>1</v></c>" +
                "<c r=\"E3\"><f>-34.6</f><v>-34.6</v></c>" +
                "<c r=\"F3\"><f>-58.5</f><v>-58.5</v></c>" +
                "</row>";

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";
            var result = await servicio.PrevisualizarAsync(
                "formulas.xlsx",
                CrearXlsx(
                    ("xl/worksheets/sheet1.xml", hoja),
                    ("xl/sharedStrings.xml", sharedStrings),
                    ("xl/styles.xml", StylesXlsx)));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(2, preview.TotalFilas);
            Assert.All(preview.Filas, f => Assert.Equal("Valida", f.Estado));
            Assert.Equal("Campo Formula", preview.Filas[0].CampoNombre);
            Assert.Equal("Lote 1", preview.Filas[0].LoteNombre);
            Assert.Equal(12.5m, preview.Filas[0].SuperficieHectareas);
            Assert.Equal("2023-03-15", preview.Filas[0].Ubicacion);
            Assert.Equal(-34.5, preview.Filas[0].Latitud);
            Assert.Equal("Campo Formula", preview.Filas[1].CampoNombre);
            Assert.Equal("Lote 2", preview.Filas[1].LoteNombre);
            Assert.Equal(5m, preview.Filas[1].SuperficieHectareas);
            Assert.Equal("VERDADERO", preview.Filas[1].Ubicacion);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxFormulaSinValorCacheado_MarcaFilaEnErrorYSigue()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var filas =
                "<row r=\"2\">" +
                "<c r=\"A2\" t=\"inlineStr\"><is><t>Campo Valido</t></is></c>" +
                "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote 1</t></is></c>" +
                "<c r=\"C2\"><v>1</v></c>" +
                "<c r=\"E2\"><v>-34.5</v></c>" +
                "<c r=\"F2\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"3\">" +
                "<c r=\"A3\"><f>1+1</f></c>" +
                "<c r=\"B3\" t=\"inlineStr\"><is><t>Lote 2</t></is></c>" +
                "<c r=\"C3\"><v>2</v></c>" +
                "<c r=\"E3\"><v>-34.5</v></c>" +
                "<c r=\"F3\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"4\">" +
                "<c r=\"A4\" t=\"inlineStr\"><is><t>Campo Valido</t></is></c>" +
                "<c r=\"B4\" t=\"inlineStr\"><is><t>Lote 3</t></is></c>" +
                "<c r=\"C4\"><v>3</v></c>" +
                "<c r=\"E4\"><v>-34.5</v></c>" +
                "<c r=\"F4\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"5\">" +
                "<c r=\"B5\"><f>1+1</f></c>" +
                "</row>" +
                "<row r=\"6\">" +
                "<c t=\"str\"><f>1+1</f></c>" +
                "</row>";

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";
            var result = await servicio.PrevisualizarAsync(
                "formulasincache.xlsx",
                CrearXlsx(("xl/worksheets/sheet1.xml", hoja)));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(5, preview.TotalFilas);
            Assert.Equal("Valida", preview.Filas[0].Estado);
            Assert.Equal("Error", preview.Filas[1].Estado);
            Assert.Contains("A3", preview.Filas[1].Mensaje);
            Assert.Contains("fórmula sin valor calculado", preview.Filas[1].Mensaje);
            Assert.Equal("Valida", preview.Filas[2].Estado);
            Assert.Equal("Error", preview.Filas[3].Estado);
            Assert.Contains("B5", preview.Filas[3].Mensaje);
            Assert.Contains("fórmula sin valor calculado", preview.Filas[3].Mensaje);
            Assert.Equal("Error", preview.Filas[4].Estado);
            Assert.Contains("La hoja contiene una fórmula sin valor calculado", preview.Filas[4].Mensaje);
            Assert.Equal(2, preview.FilasValidas);
            Assert.Equal(3, preview.FilasConError);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxBooleanosYErrores_ManejaDeFormaSegura()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var filas =
                "<row r=\"2\">" +
                "<c r=\"A2\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote 1</t></is></c>" +
                "<c r=\"C2\"><v>1</v></c>" +
                "<c r=\"D2\" t=\"b\"><v>1</v></c>" +
                "<c r=\"E2\"><v>-34.5</v></c>" +
                "<c r=\"F2\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"3\">" +
                "<c r=\"A3\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B3\" t=\"inlineStr\"><is><t>Lote 2</t></is></c>" +
                "<c r=\"C3\"><v>2</v></c>" +
                "<c r=\"D3\" t=\"b\"><v>0</v></c>" +
                "<c r=\"E3\"><v>-34.5</v></c>" +
                "<c r=\"F3\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"4\">" +
                "<c r=\"A4\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B4\" t=\"inlineStr\"><is><t>Lote 3</t></is></c>" +
                "<c r=\"C4\"><v>3</v></c>" +
                "<c r=\"D4\" t=\"b\"><v>2</v></c>" +
                "<c r=\"E4\"><v>-34.5</v></c>" +
                "<c r=\"F4\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"5\">" +
                "<c r=\"A5\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B5\" t=\"inlineStr\"><is><t>Lote 4</t></is></c>" +
                "<c r=\"C5\"><v>4</v></c>" +
                "<c r=\"D5\" t=\"b\"/>" +
                "<c r=\"E5\"><v>-34.5</v></c>" +
                "<c r=\"F5\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"6\">" +
                "<c r=\"A6\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B6\" t=\"inlineStr\"><is><t>Lote 5</t></is></c>" +
                "<c r=\"C6\"><v>5</v></c>" +
                "<c r=\"D6\" t=\"e\"><v>#DIV/0!</v></c>" +
                "<c r=\"E6\"><v>-34.5</v></c>" +
                "<c r=\"F6\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"7\">" +
                "<c r=\"A7\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B7\" t=\"inlineStr\"><is><t>Lote 6</t></is></c>" +
                "<c r=\"C7\"><v>6</v></c>" +
                "<c r=\"D7\" t=\"e\"/>" +
                "<c r=\"E7\"><v>-34.5</v></c>" +
                "<c r=\"F7\"><v>-58.4</v></c>" +
                "</row>" +
                "<row r=\"8\">" +
                "<c r=\"A8\" t=\"inlineStr\"><is><t>Campo Bool</t></is></c>" +
                "<c r=\"B8\" t=\"inlineStr\"><is><t>Lote 7</t></is></c>" +
                "<c r=\"C8\" t=\"b\"><v>1</v></c>" +
                "<c r=\"E8\"><v>-34.5</v></c>" +
                "<c r=\"F8\"><v>-58.4</v></c>" +
                "</row>";

            var hoja = "<worksheet><sheetData>" + Cabecera + filas + "</sheetData></worksheet>";
            var result = await servicio.PrevisualizarAsync(
                "boolerrores.xlsx",
                CrearXlsx(("xl/worksheets/sheet1.xml", hoja)));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(7, preview.TotalFilas);
            Assert.Equal("Valida", preview.Filas[0].Estado);
            Assert.Equal("VERDADERO", preview.Filas[0].Ubicacion);
            Assert.Equal("Valida", preview.Filas[1].Estado);
            Assert.Equal("FALSO", preview.Filas[1].Ubicacion);
            Assert.Equal("Valida", preview.Filas[2].Estado);
            Assert.Equal("2", preview.Filas[2].Ubicacion);
            Assert.Equal("Valida", preview.Filas[3].Estado);
            Assert.Null(preview.Filas[3].Ubicacion);
            Assert.Equal("Error", preview.Filas[4].Estado);
            Assert.Contains("D6", preview.Filas[4].Mensaje);
            Assert.Contains("#DIV/0!", preview.Filas[4].Mensaje);
            Assert.Contains("error de Excel", preview.Filas[4].Mensaje);
            Assert.Equal("Error", preview.Filas[5].Estado);
            Assert.Contains("D7", preview.Filas[5].Mensaje);
            Assert.Contains("error de Excel", preview.Filas[5].Mensaje);
            Assert.Equal("Error", preview.Filas[6].Estado);
            Assert.Contains("superficie no es un número válido", preview.Filas[6].Mensaje);
        }
    }
}
