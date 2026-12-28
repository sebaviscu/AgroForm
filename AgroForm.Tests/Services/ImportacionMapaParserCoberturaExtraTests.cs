using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ImportacionMapaParserCoberturaExtraTests : ServiceTestBase
    {
        private sealed class UnitOfWorkSaveCero : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public UnitOfWorkSaveCero(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => Task.FromResult(0);
        }

        private static IConfiguration CrearConfig(Dictionary<string, string?>? valores = null)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores ?? new Dictionary<string, string?>())
                .Build();

        private static IUserContext CrearUser(int? licencia = 1, int? campania = 1, int idUsuario = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(idUsuario);
            mock.SetupGet(u => u.UserName).Returns("importador");
            return mock.Object;
        }

        private ImportacionMapaService CrearServicio(
            IUserContext? user = null,
            IConfiguration? config = null,
            IUnitOfWork? unitOfWork = null)
            => new(
                unitOfWork ?? GetService<IUnitOfWork>(),
                user ?? GetService<IUserContext>(),
                config ?? CrearConfig(),
                NullLogger<ImportacionMapaService>.Instance);

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private static byte[] Utf8ConBom(string texto)
            => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(texto)).ToArray();

        private static byte[] Utf16LeConBom(string texto)
            => Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(texto)).ToArray();

        private static byte[] Utf16BeConBom(string texto)
            => Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(texto)).ToArray();

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
        }

        // ============================================================
        // Helpers binarios Shapefile / DBF / ZIP
        // ============================================================

        private static void EscribirInt32BE(byte[] datos, int offset, int valor)
        {
            datos[offset] = (byte)(valor >> 24);
            datos[offset + 1] = (byte)(valor >> 16);
            datos[offset + 2] = (byte)(valor >> 8);
            datos[offset + 3] = (byte)valor;
        }

        private static void EscribirInt32LE(byte[] datos, int offset, int valor)
        {
            datos[offset] = (byte)valor;
            datos[offset + 1] = (byte)(valor >> 8);
            datos[offset + 2] = (byte)(valor >> 16);
            datos[offset + 3] = (byte)(valor >> 24);
        }

        private static void EscribirUInt16LE(byte[] datos, int offset, int valor)
        {
            datos[offset] = (byte)valor;
            datos[offset + 1] = (byte)(valor >> 8);
        }

        private static void EscribirDoubleLE(byte[] datos, int offset, double valor)
            => BinaryPrimitives.WriteDoubleLittleEndian(datos.AsSpan(offset, 8), valor);

        private static byte[] CrearShpConContenidos(int tipoHeader, params byte[][] contenidos)
        {
            var total = 100 + contenidos.Sum(c => 8 + c.Length);
            var shp = new byte[total];
            EscribirInt32BE(shp, 0, 9994);
            EscribirInt32BE(shp, 24, total / 2);
            EscribirInt32LE(shp, 28, 1000);
            EscribirInt32LE(shp, 32, tipoHeader);
            EscribirDoubleLE(shp, 36, 0);
            EscribirDoubleLE(shp, 44, 0);
            EscribirDoubleLE(shp, 52, 10);
            EscribirDoubleLE(shp, 60, 10);

            var posicion = 100;
            for (var i = 0; i < contenidos.Length; i++)
            {
                EscribirInt32BE(shp, posicion, i + 1);
                EscribirInt32BE(shp, posicion + 4, contenidos[i].Length / 2);
                Array.Copy(contenidos[i], 0, shp, posicion + 8, contenidos[i].Length);
                posicion += 8 + contenidos[i].Length;
            }

            return shp;
        }

        private static byte[] ContenidoTipo(int tipo, int totalBytes)
        {
            var contenido = new byte[totalBytes];
            EscribirInt32LE(contenido, 0, tipo);
            return contenido;
        }

        private static byte[] CrearContenidoUnaParte(int tipo, int numPuntos)
        {
            var contenido = new byte[44 + 4 + numPuntos * 16];
            EscribirInt32LE(contenido, 0, tipo);
            EscribirInt32LE(contenido, 36, 1);
            EscribirInt32LE(contenido, 40, numPuntos);
            EscribirInt32LE(contenido, 44, 0);
            for (var i = 0; i < numPuntos; i++)
            {
                var x = (double)i;
                var y = (double)i;
                if (tipo == 5 && i == numPuntos - 1)
                {
                    x = 0;
                    y = 0;
                }
                EscribirDoubleLE(contenido, 48 + i * 16, x);
                EscribirDoubleLE(contenido, 48 + i * 16 + 8, y);
            }
            return contenido;
        }

        private static byte[] CrearDbf(
            string[] nombres,
            char[] tipos,
            int[] longitudes,
            string[][] filas,
            byte languageDriver = 0,
            Encoding? encoding = null)
        {
            var cantidadCampos = nombres.Length;
            var longitudRegistro = 1 + longitudes.Sum();
            var longitudCabecera = 32 + cantidadCampos * 32 + 1;
            var dbf = new byte[longitudCabecera + filas.Length * longitudRegistro + 1];

            dbf[0] = 0x03;
            dbf[1] = 126;
            dbf[2] = 12;
            dbf[3] = 27;
            dbf[29] = languageDriver;
            EscribirInt32LE(dbf, 4, filas.Length);
            EscribirUInt16LE(dbf, 8, longitudCabecera);
            EscribirUInt16LE(dbf, 10, longitudRegistro);

            for (var i = 0; i < cantidadCampos; i++)
            {
                var descriptor = 32 + i * 32;
                var nombreBytes = Encoding.ASCII.GetBytes(nombres[i]);
                Array.Copy(nombreBytes, 0, dbf, descriptor, Math.Min(11, nombreBytes.Length));
                dbf[descriptor + 11] = (byte)tipos[i];
                dbf[descriptor + 16] = (byte)longitudes[i];
            }

            dbf[32 + cantidadCampos * 32] = 0x0D;

            for (var r = 0; r < filas.Length; r++)
            {
                var inicioRegistro = longitudCabecera + r * longitudRegistro;
                dbf[inicioRegistro] = 0x20;
                var inicioCampo = inicioRegistro + 1;
                for (var c = 0; c < cantidadCampos; c++)
                {
                    var valor = c < filas[r].Length ? filas[r][c] : string.Empty;
                    var bytes = (encoding ?? Encoding.Latin1).GetBytes(valor);
                    if (tipos[c] == 'N' || tipos[c] == 'F')
                    {
                        var recortado = valor.PadLeft(longitudes[c]).Substring(0, longitudes[c]);
                        Array.Copy(Encoding.ASCII.GetBytes(recortado), 0, dbf, inicioCampo, longitudes[c]);
                    }
                    else
                    {
                        var cantidad = Math.Min(bytes.Length, longitudes[c]);
                        Array.Copy(bytes, 0, dbf, inicioCampo, cantidad);
                        for (var k = cantidad; k < longitudes[c]; k++)
                            dbf[inicioCampo + k] = (byte)' ';
                    }

                    inicioCampo += longitudes[c];
                }
            }

            dbf[^1] = 0x1A;
            return dbf;
        }

        private static byte[] CrearZip(params (string Nombre, byte[] Contenido)[] entradas)
        {
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (nombre, contenido) in entradas)
                {
                    var entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
                    using var stream = entrada.Open();
                    stream.Write(contenido, 0, contenido.Length);
                }
            }
            return memoria.ToArray();
        }

        private static byte[] DbfSimple()
            => CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[] { new[] { "Lote 1", "8.5" } });

        private static byte[] ShpPoligonoValido()
            => CrearShpConContenidos(5, CrearContenidoUnaParte(5, 5));

        private static byte[] AgregarPaddingCabecera(byte[] dbf, int bytesExtra)
        {
            var cabeceraOriginal = dbf[8] | (dbf[9] << 8);
            var nuevo = new byte[dbf.Length + bytesExtra];
            Array.Copy(dbf, 0, nuevo, 0, cabeceraOriginal);
            Array.Copy(dbf, cabeceraOriginal, nuevo, cabeceraOriginal + bytesExtra, dbf.Length - cabeceraOriginal);
            EscribirUInt16LE(nuevo, 8, cabeceraOriginal + bytesExtra);
            return nuevo;
        }

        // ============================================================
        // CSV
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_CsvConBomLatin1EncabezadosYComillas_ImportaCorrectamente()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 10,
                Nombre = "Lote Ñandú",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            var service = CrearServicio();

            var conBom = await service.ProcesarCsvAsync(
                "bom.csv",
                Utf8ConBom("lote;rendimiento;superficie;cultivo;fecha;observacion\nLote 1;8,5;12;Soja;20/12/2026;ok\n"));
            Assert.True(conBom.Success, conBom.ErrorMessage);
            Assert.Equal(1, conBom.Data!.Importadas);

            var latin1 = await service.ProcesarCsvAsync(
                "latin1.csv",
                Encoding.Latin1.GetBytes("lote;rendimiento\nLote Ñandú;8,5\n"));
            Assert.True(latin1.Success, latin1.ErrorMessage);
            Assert.Equal(1, latin1.Data!.Importadas);
            Assert.Equal("Lote Ñandú", latin1.Data.Resumenes[0].Lote);

            var encabezados = await service.ProcesarCsvAsync(
                "encabezados.csv",
                Utf8("lote;;Observación; Superficie (ha) ;rendimiento\nLote 1;ignorado;texto libre;12;8,5\n"));
            Assert.True(encabezados.Success, encabezados.ErrorMessage);
            Assert.Equal(1, encabezados.Data!.Importadas);
            Assert.Equal("texto libre", encabezados.Data.Resumenes[0].Observacion);
            Assert.Equal(12m, encabezados.Data.Resumenes[0].Superficie);
            Assert.Equal(8.5m, encabezados.Data.Resumenes[0].RendimientoPorHa);

            var conComillas = await service.ProcesarCsvAsync(
                "comillas.csv",
                Utf8("\"lote\";\"rendimiento\";\"observacion\"\n\"Lote 1\";\"1.234,56\";\"dice \"\"hola\"\"; y coma, ok\"\n"));
            Assert.True(conComillas.Success, conComillas.ErrorMessage);
            Assert.Equal(1, conComillas.Data!.Importadas);
            Assert.Equal(1234.56m, conComillas.Data.Resumenes[0].RendimientoPorHa);
            Assert.Equal("dice \"hola\"; y coma, ok", conComillas.Data.Resumenes[0].Observacion);
        }

        [Fact]
        public async Task ProcesarCsvAsync_DecimalesConDistintosSeparadores_ImportaYRechazaInvalidos()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var csv = string.Join("\n", new[]
            {
                "lote;rendimiento;superficie",
                "Lote 1;1.234,56;1,234.56",
                "Lote 2;1.234.567;1.234",
                "Lote 1;1,2,3;10"
            }) + "\n";

            var result = await service.ProcesarCsvAsync("decimales.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Importadas);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(1234.56m, result.Data.Resumenes[0].RendimientoPorHa);
            Assert.Equal(1234.56m, result.Data.Resumenes[0].Superficie);
            Assert.Equal(1234567m, result.Data.Resumenes[1].RendimientoPorHa);
            Assert.Equal(1.234m, result.Data.Resumenes[1].Superficie);
            Assert.Contains(result.Data.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("rendimiento no es un número válido"));
        }

        [Fact]
        public async Task ProcesarCsvAsync_ColumnasYFilasExcedidas_DevuelveFormatoOLimite()
        {
            await SembrarBaseAsync();

            var demasiadasColumnas = await CrearServicio().ProcesarCsvAsync(
                "columnas.csv",
                Utf8(string.Join(",", Enumerable.Repeat("x", 33)) + "\n"));
            Assert.False(demasiadasColumnas.Success);
            Assert.Equal("FORMATO_INVALIDO", demasiadasColumnas.ErrorCode);
            Assert.Contains("máximo de columnas", demasiadasColumnas.ErrorMessage);

            var serviceLimite = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxFilas"] = "1"
            }));
            var dosFilas = await serviceLimite.ProcesarCsvAsync(
                "dosfilas.csv",
                Utf8("Lote 1,8,10\nLote 2,7,10\n"));
            Assert.False(dosFilas.Success);
            Assert.Equal("LIMITE_FILAS", dosFilas.ErrorCode);

            var tresFilas = await serviceLimite.ProcesarCsvAsync(
                "tresfilas.csv",
                Utf8("Lote 1,8,10\nLote 1,8,10\nLote 1,8,10\n"));
            Assert.False(tresFilas.Success);
            Assert.Equal("LIMITE_FILAS", tresFilas.ErrorCode);
        }

        // ============================================================
        // XML / ISOXML
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_XmlConBomUtf8YUtf16Le_ImportaCorrectamente()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xmlUtf8 = "<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"5\"/></ISO11783_TaskData>";
            var xmlUtf16 = "<?xml version=\"1.0\" encoding=\"utf-16\"?><ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"6\"/></ISO11783_TaskData>";

            var conBomUtf8 = await service.ProcesarAsync("bom.xml", Utf8ConBom(xmlUtf8));
            var conBomUtf16Le = await service.ProcesarAsync("utf16le.xml", Utf16LeConBom(xmlUtf16));

            Assert.True(conBomUtf8.Success, conBomUtf8.ErrorMessage);
            Assert.Equal(1, conBomUtf8.Data!.Importadas);
            Assert.True(conBomUtf16Le.Success, conBomUtf16Le.ErrorMessage);
            Assert.Equal(1, conBomUtf16Le.Data!.Importadas);
        }

        [Fact]
        public async Task ProcesarAsync_XmlConBomUtf16Be_DirectoYEnZip_ImportaCorrectamente()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?><ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"7\"/></ISO11783_TaskData>";
            var bytes = Utf16BeConBom(xml);

            var directo = await service.ProcesarAsync("utf16be.xml", bytes);
            var enZip = await service.ProcesarAsync("utf16be.zip", CrearZip(("TASKDATA.XML", bytes)));

            Assert.True(directo.Success, directo.ErrorMessage);
            Assert.Equal(1, directo.Data!.Importadas);
            Assert.True(enZip.Success, enZip.ErrorMessage);
            Assert.Equal(1, enZip.Data!.Importadas);
            Assert.Equal("Lote 1", enZip.Data.Resumenes[0].Lote);
        }

        [Fact]
        public async Task ProcesarAsync_XmlConNamespaceYElementoAnidado_Importa()
        {
            await SembrarBaseAsync();
            var xml = """
                <ISO11783_TaskData xmlns="urn:test" Lote="Lote raiz">
                  <TSK xmlns="urn:test" Lote="Lote 1" Rendimiento="6">
                    <Extra><X>1</X></Extra>
                  </TSK>
                </ISO11783_TaskData>
                """;

            var result = await CrearServicio().ProcesarAsync("namespace.xml", Utf8(xml));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Importadas);
            Assert.Equal("Lote 1", result.Data.Resumenes[0].Lote);
        }

        // ============================================================
        // ZIP
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_ZipEntradasVaciasPrjYXml_RechazaConMensajesClaros()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var shp = ShpPoligonoValido();
            var dbf = DbfSimple();

            var shpVacio = await service.ProcesarAsync(
                "shpvacio.zip",
                CrearZip(("mapa.shp", Array.Empty<byte>()), ("mapa.dbf", dbf)));
            Assert.False(shpVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", shpVacio.ErrorCode);

            var dbfVacio = await service.ProcesarAsync(
                "dbfvacio.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", Array.Empty<byte>())));
            Assert.False(dbfVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", dbfVacio.ErrorCode);

            var prjVacio = await service.ProcesarAsync(
                "prjvacio.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", dbf), ("mapa.prj", Array.Empty<byte>())));
            Assert.False(prjVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", prjVacio.ErrorCode);

            var prjGrande = await service.ProcesarAsync(
                "prjgrande.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", dbf), ("mapa.prj", new byte[17 * 1024])));
            Assert.False(prjGrande.Success);
            Assert.Equal("LIMITE_EXCEDIDO", prjGrande.ErrorCode);

            var dosPrj = await service.ProcesarAsync(
                "dosprj.zip",
                CrearZip(
                    ("mapa.shp", shp),
                    ("mapa.dbf", dbf),
                    ("a.prj", Utf8("GEOGCS[\"WGS 84\"]")),
                    ("b.prj", Utf8("GEOGCS[\"WGS 84\"]"))));
            Assert.False(dosPrj.Success);
            Assert.Equal("FORMATO_INVALIDO", dosPrj.ErrorCode);
            Assert.Contains("más de un archivo .prj", dosPrj.ErrorMessage);

            var prjBlanco = await service.ProcesarAsync(
                "prjblanco.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", dbf), ("mapa.prj", Utf8("   "))));
            Assert.False(prjBlanco.Success);
            Assert.Equal("FORMATO_INVALIDO", prjBlanco.ErrorCode);
            Assert.Contains(".prj", prjBlanco.ErrorMessage);

            var xmlVacio = await service.ProcesarAsync(
                "xmlvacio.zip",
                CrearZip(("TASKDATA.XML", Array.Empty<byte>())));
            Assert.False(xmlVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", xmlVacio.ErrorCode);

            var xmlInvalido = await service.ProcesarAsync(
                "xmlinvalido.zip",
                CrearZip(("mapa.xml", Utf8("no es xml"))));
            Assert.False(xmlInvalido.Success);
            Assert.Equal("FORMATO_INVALIDO", xmlInvalido.ErrorCode);
            Assert.Contains("archivo XML del ZIP no es válido", xmlInvalido.ErrorMessage);

            var rutaConDosPuntos = await service.ProcesarAsync(
                "rutados.zip",
                CrearZip(("C:/evil.txt", Utf8("x")), ("mapa.shp", shp), ("mapa.dbf", dbf)));
            Assert.False(rutaConDosPuntos.Success);
            Assert.Equal("FORMATO_INVALIDO", rutaConDosPuntos.ErrorCode);
            Assert.Contains("rutas no permitidas", rutaConDosPuntos.ErrorMessage);

            var rutaBlanca = await service.ProcesarAsync(
                "rutablanca.zip",
                CrearZip((" ", Utf8("x")), ("mapa.shp", shp), ("mapa.dbf", dbf)));
            Assert.False(rutaBlanca.Success);
            Assert.Equal("FORMATO_INVALIDO", rutaBlanca.ErrorCode);
            Assert.Contains("rutas no permitidas", rutaBlanca.ErrorMessage);

            var zipCorrupto = await service.ProcesarAsync(
                "corrupto.zip",
                new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00 });
            Assert.False(zipCorrupto.Success);
            Assert.Equal("FORMATO_INVALIDO", zipCorrupto.ErrorCode);
            Assert.Contains("ZIP no es válido", zipCorrupto.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarAsync_SinExtensionZip_DetectaZipEImporta()
        {
            await SembrarBaseAsync();
            var zip = CrearZip(("mapa.shp", ShpPoligonoValido()), ("mapa.dbf", DbfSimple()));

            var result = await CrearServicio().ProcesarAsync("mapa", zip);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Shapefile", result.Data!.Formato);
            Assert.Equal(1, result.Data.Importadas);
        }

        // ============================================================
        // Shapefile (.shp)
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_ShapefileGeometriaInvalida_RechazaCadaVariante()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var dbf = DbfSimple();

            var casos = new List<(string Nombre, byte[] Shp, string Fragmento)>();

            var headerLongitudInvalida = CrearShpConContenidos(5);
            EscribirInt32BE(headerLongitudInvalida, 24, 40);
            casos.Add(("longitud", headerLongitudInvalida, ".shp no es válido"));

            casos.Add(("tipoheader", CrearShpConContenidos(99), "tipo de geometría"));

            var boundsNan = CrearShpConContenidos(5);
            EscribirDoubleLE(boundsNan, 36, double.NaN);
            casos.Add(("boundsnan", boundsNan, "encuadre"));

            var boundsX = CrearShpConContenidos(5);
            EscribirDoubleLE(boundsX, 36, 10);
            EscribirDoubleLE(boundsX, 52, 0);
            casos.Add(("boundsx", boundsX, "encuadre"));

            var boundsY = CrearShpConContenidos(5);
            EscribirDoubleLE(boundsY, 44, 10);
            EscribirDoubleLE(boundsY, 60, 0);
            casos.Add(("boundsy", boundsY, "encuadre"));

            var truncadoHeader = CrearShpConContenidos(5);
            Array.Resize(ref truncadoHeader, 104);
            EscribirInt32BE(truncadoHeader, 24, 52);
            casos.Add(("truncadohdr", truncadoHeader, "truncado"));

            var contenidoCorto = CrearShpConContenidos(5);
            Array.Resize(ref contenidoCorto, 110);
            EscribirInt32BE(contenidoCorto, 24, 55);
            EscribirInt32BE(contenidoCorto, 104, 1);
            casos.Add(("contenidocorto", contenidoCorto, "registro inválido"));

            var contenidoExcedido = CrearShpConContenidos(5);
            Array.Resize(ref contenidoExcedido, 110);
            EscribirInt32BE(contenidoExcedido, 24, 55);
            EscribirInt32BE(contenidoExcedido, 104, 100);
            casos.Add(("contenidoexcedido", contenidoExcedido, "truncado"));

            casos.Add(("tiporegistro", CrearShpConContenidos(1, ContenidoTipo(99, 20)), ".shp"));
            casos.Add(("inconsistente", CrearShpConContenidos(5, ContenidoTipo(1, 20)), "geometría inconsistente"));
            casos.Add(("nulolargo", CrearShpConContenidos(0, ContenidoTipo(0, 8)), "geometría inválida"));
            casos.Add(("puntocorto", CrearShpConContenidos(1, ContenidoTipo(1, 4)), "geometría inválida"));

            casos.Add(("multipuntocorto", CrearShpConContenidos(8, ContenidoTipo(8, 4)), "geometría inválida"));
            var multipuntoGrande = ContenidoTipo(8, 40);
            EscribirInt32LE(multipuntoGrande, 36, 100);
            casos.Add(("multipuntogrande", CrearShpConContenidos(8, multipuntoGrande), "geometría inválida"));
            var multipuntoNegativo = ContenidoTipo(8, 40);
            EscribirInt32LE(multipuntoNegativo, 36, -1);
            casos.Add(("multipuntoneg", CrearShpConContenidos(8, multipuntoNegativo), "geometría inválida"));

            casos.Add(("poligonocorto", CrearShpConContenidos(5, ContenidoTipo(5, 8)), "geometría inválida"));
            casos.Add(("poligonopartescero", CrearShpConContenidos(5, ContenidoTipo(5, 44)), "geometría inválida"));

            var poligonoPartesExcedidas = ContenidoTipo(5, 44);
            EscribirInt32LE(poligonoPartesExcedidas, 36, 100);
            casos.Add(("poligonopartesexcedidas", CrearShpConContenidos(5, poligonoPartesExcedidas), "geometría inválida"));

            var poligonoPuntosCero = ContenidoTipo(5, 44);
            EscribirInt32LE(poligonoPuntosCero, 36, 1);
            EscribirInt32LE(poligonoPuntosCero, 40, 0);
            casos.Add(("poligonopuntoscero", CrearShpConContenidos(5, poligonoPuntosCero), "geometría inválida"));

            var poligonoPuntosExcedidos = ContenidoTipo(5, 44);
            EscribirInt32LE(poligonoPuntosExcedidos, 36, 1);
            EscribirInt32LE(poligonoPuntosExcedidos, 40, 10);
            casos.Add(("poligonopuntosexcedidos", CrearShpConContenidos(5, poligonoPuntosExcedidos), "geometría inválida"));

            var poligonoMinimoMayor = ContenidoTipo(5, 48);
            EscribirInt32LE(poligonoMinimoMayor, 36, 1);
            EscribirInt32LE(poligonoMinimoMayor, 40, 1);
            casos.Add(("poligonominimomayor", CrearShpConContenidos(5, poligonoMinimoMayor), "geometría inválida"));

            var poligonoLargoExtra = ContenidoTipo(5, 132);
            EscribirInt32LE(poligonoLargoExtra, 36, 1);
            EscribirInt32LE(poligonoLargoExtra, 40, 5);
            casos.Add(("poligonoextra", CrearShpConContenidos(5, poligonoLargoExtra), "geometría inválida"));

            var poligonoIndiceFuera = CrearContenidoUnaParte(5, 5);
            EscribirInt32LE(poligonoIndiceFuera, 44, 5);
            casos.Add(("poligonoindicefuera", CrearShpConContenidos(5, poligonoIndiceFuera), "geometría inválida"));

            var poligonoIndiceNegativo = CrearContenidoUnaParte(5, 5);
            EscribirInt32LE(poligonoIndiceNegativo, 44, -1);
            casos.Add(("poligonoindiceg", CrearShpConContenidos(5, poligonoIndiceNegativo), "geometría inválida"));

            var poligonoPrimerIndice = CrearContenidoUnaParte(5, 5);
            EscribirInt32LE(poligonoPrimerIndice, 44, 1);
            casos.Add(("poligonoprimerindice", CrearShpConContenidos(5, poligonoPrimerIndice), "geometría inválida"));

            var poligonoDosPartes = new byte[180];
            EscribirInt32LE(poligonoDosPartes, 0, 5);
            EscribirInt32LE(poligonoDosPartes, 36, 2);
            EscribirInt32LE(poligonoDosPartes, 40, 8);
            EscribirInt32LE(poligonoDosPartes, 44, 0);
            EscribirInt32LE(poligonoDosPartes, 48, 0);
            casos.Add(("poligonopartesdesordenadas", CrearShpConContenidos(5, poligonoDosPartes), "geometría inválida"));

            casos.Add(("poligonoanillocorto", CrearShpConContenidos(5, CrearContenidoUnaParte(5, 3)), "geometría inválida"));

            var poligonoNoFinito = CrearContenidoUnaParte(5, 5);
            EscribirDoubleLE(poligonoNoFinito, 48, double.NaN);
            casos.Add(("poligononofinito", CrearShpConContenidos(5, poligonoNoFinito), "geometría inválida"));

            foreach (var (nombre, shp, fragmento) in casos)
            {
                var result = await service.ProcesarAsync(
                    $"{nombre}.zip",
                    CrearZip(("mapa.shp", shp), ("mapa.dbf", dbf)));

                Assert.False(result.Success, $"Caso {nombre} debía fallar.");
                Assert.Equal("FORMATO_INVALIDO", result.ErrorCode);
                Assert.Contains(fragmento, result.ErrorMessage);
            }

            var sinRegistros = CrearShpConContenidos(5);
            var resultSinRegistros = await service.ProcesarAsync(
                "sinregistros.zip",
                CrearZip(("mapa.shp", sinRegistros), ("mapa.dbf", dbf)));
            Assert.False(resultSinRegistros.Success);
            Assert.Equal("FORMATO_INVALIDO", resultSinRegistros.ErrorCode);
            Assert.Contains("no contiene geometrías", resultSinRegistros.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarAsync_ShapefileConMuchosRegistros_RespetaLimiteShp()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxFilas"] = "1"
            }));
            var shp = CrearShpConContenidos(
                5,
                CrearContenidoUnaParte(5, 5),
                CrearContenidoUnaParte(5, 5));

            var result = await service.ProcesarAsync(
                "limiteshp.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", DbfSimple())));

            Assert.False(result.Success);
            Assert.Equal("LIMITE_FILAS", result.ErrorCode);
        }

        [Fact]
        public async Task ProcesarAsync_ShapefilePolylineaValida_Importa()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var dbf = DbfSimple();

            var conCincoPuntos = await service.ProcesarAsync(
                "poly5.zip",
                CrearZip(("mapa.shp", CrearShpConContenidos(3, CrearContenidoUnaParte(3, 5))), ("mapa.dbf", dbf)));
            var conTresPuntos = await service.ProcesarAsync(
                "poly3.zip",
                CrearZip(("mapa.shp", CrearShpConContenidos(3, CrearContenidoUnaParte(3, 3))), ("mapa.dbf", dbf)));

            Assert.True(conCincoPuntos.Success, conCincoPuntos.ErrorMessage);
            Assert.Equal(1, conCincoPuntos.Data!.Importadas);
            Assert.True(conTresPuntos.Success, conTresPuntos.ErrorMessage);
            Assert.Equal(1, conTresPuntos.Data!.Importadas);
        }

        // ============================================================
        // DBF
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_DbfEstructuraInvalida_RechazaCadaVariante()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var shp = ShpPoligonoValido();
            var dbfValido = DbfSimple();

            var casos = new List<(string Nombre, byte[] Dbf, string Codigo, string Fragmento)>();

            casos.Add(("dbfcorto", new byte[10], "FORMATO_INVALIDO", ".dbf no es válido"));

            var versionInvalida = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            versionInvalida[0] = 0x99;
            casos.Add(("version", versionInvalida, "FORMATO_INVALIDO", ".dbf no es válido"));

            var cabeceraInvalida = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            EscribirUInt16LE(cabeceraInvalida, 8, 20);
            casos.Add(("cabecera", cabeceraInvalida, "FORMATO_INVALIDO", ".dbf no es válido"));

            var registroInvalido = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            EscribirUInt16LE(registroInvalido, 10, 0);
            casos.Add(("registrocero", registroInvalido, "FORMATO_INVALIDO", ".dbf no es válido"));

            var nombreVacio = CrearDbf(new[] { "" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "x" } });
            casos.Add(("nombrevacio", nombreVacio, "FORMATO_INVALIDO", ".dbf no es válido"));

            var longitudCero = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 0 }, new[] { new[] { "x" } });
            casos.Add(("longitudcero", longitudCero, "FORMATO_INVALIDO", ".dbf no es válido"));

            var sinTerminador = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            sinTerminador[64] = 0x20;
            EscribirUInt16LE(sinTerminador, 8, 64);
            casos.Add(("sinterminador", sinTerminador, "FORMATO_INVALIDO", ".dbf no es válido"));

            var registroMenor = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            EscribirUInt16LE(registroMenor, 10, 5);
            casos.Add(("registromenor", registroMenor, "FORMATO_INVALIDO", ".dbf no es válido"));

            var sinRegistros = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, Array.Empty<string[]>());
            casos.Add(("sinregistros", sinRegistros, "ARCHIVO_VACIO", "no contiene registros"));

            var truncado = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            EscribirInt32LE(truncado, 4, 5);
            casos.Add(("truncado", truncado, "FORMATO_INVALIDO", "está truncado"));

            var borrado = CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } });
            var cabeceraBorrado = borrado[8] | (borrado[9] << 8);
            borrado[cabeceraBorrado] = 0x2A;
            casos.Add(("borrado", borrado, "ARCHIVO_VACIO", "no contiene registros"));

            foreach (var (nombre, dbf, codigo, fragmento) in casos)
            {
                var result = await service.ProcesarAsync(
                    $"{nombre}.zip",
                    CrearZip(("mapa.shp", shp), ("mapa.dbf", dbf)));

                Assert.False(result.Success, $"Caso {nombre} debía fallar.");
                Assert.Equal(codigo, result.ErrorCode);
                Assert.Contains(fragmento, result.ErrorMessage);
            }

            var conPadding = AgregarPaddingCabecera(dbfValido, 32);
            var resultPadding = await service.ProcesarAsync(
                "padding.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", conPadding)));
            Assert.True(resultPadding.Success, resultPadding.ErrorMessage);
            Assert.Equal(1, resultPadding.Data!.Importadas);
            Assert.Equal(8.5m, resultPadding.Data.Resumenes[0].RendimientoPorHa);
        }

        [Theory]
        [InlineData(0x01)]
        [InlineData(0x02)]
        [InlineData(0x03)]
        [InlineData(0x57)]
        [InlineData(0x58)]
        [InlineData(0x59)]
        [InlineData(0x64)]
        [InlineData(0x65)]
        [InlineData(0x66)]
        [InlineData(0x67)]
        [InlineData(0x6A)]
        [InlineData(0x6B)]
        [InlineData(0xC8)]
        [InlineData(0xC9)]
        [InlineData(0xCA)]
        [InlineData(0xCB)]
        [InlineData(0xCC)]
        [InlineData(0xAA)]
        public async Task ProcesarAsync_DbfConDistintoLanguageDriver_Importa(int languageDriver)
        {
            await SembrarBaseAsync();
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var dbf = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[] { new[] { "Lote 1", "8.5" } },
                languageDriver: (byte)languageDriver);

            var result = await CrearServicio().ProcesarAsync(
                $"ldid-{languageDriver}.zip",
                CrearZip(("mapa.shp", ShpPoligonoValido()), ("mapa.dbf", dbf)));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Importadas);
            Assert.Equal("Lote 1", result.Data.Resumenes[0].Lote);
        }

        [Fact]
        public async Task ProcesarAsync_DbfConCampoLogicoYFechaInvalida_ReflejaValoresYErrores()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var dbfLogico = CrearDbf(
                new[] { "LOTE" },
                new[] { 'L' },
                new[] { 5 },
                new[]
                {
                    new[] { "T" },
                    new[] { "F" },
                    new[] { "Y" },
                    new[] { "N" },
                    new[] { "X" }
                });

            var resultLogico = await service.ProcesarAsync(
                "logico.zip",
                CrearZip(("mapa.shp", ShpPoligonoValido()), ("mapa.dbf", dbfLogico)));

            Assert.True(resultLogico.Success, resultLogico.ErrorMessage);
            Assert.Equal(5, resultLogico.Data!.FilasProcesadas);
            Assert.Equal("true", resultLogico.Data.Filas[0].Lote);
            Assert.Equal("false", resultLogico.Data.Filas[1].Lote);
            Assert.Equal("true", resultLogico.Data.Filas[2].Lote);
            Assert.Equal("false", resultLogico.Data.Filas[3].Lote);
            Assert.Equal("X", resultLogico.Data.Filas[4].Lote);

            var dbfFechaInvalida = CrearDbf(
                new[] { "LOTE", "FECHA" },
                new[] { 'C', 'D' },
                new[] { 20, 8 },
                new[] { new[] { "Lote 1", "202612" } });

            var resultFecha = await service.ProcesarAsync(
                "fechainvalida.zip",
                CrearZip(("mapa.shp", ShpPoligonoValido()), ("mapa.dbf", dbfFechaInvalida)));

            Assert.True(resultFecha.Success, resultFecha.ErrorMessage);
            Assert.Equal(1, resultFecha.Data!.Errores);
            Assert.Contains("fecha no es válida", resultFecha.Data.Filas[0].Mensaje);
        }

        // ============================================================
        // Persistencia con SaveAsync en cero
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_SaveDevuelveCero_DevuelveSaveFailedEnImportacionValidaYEnError()
        {
            await SembrarBaseAsync();
            var uow = new UnitOfWorkSaveCero(GetService<IUnitOfWork>());
            var service = CrearServicio(unitOfWork: uow);

            var valida = await service.ProcesarAsync(
                "valida.xml",
                Utf8("<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"8\"/></ISO11783_TaskData>"));
            Assert.False(valida.Success);
            Assert.Equal("SAVE_FAILED", valida.ErrorCode);
            DbContext.ChangeTracker.Clear();

            var sinImportadas = await service.ProcesarAsync(
                "omitida.xml",
                Utf8("<ISO11783_TaskData><TSK Lote=\"NoExiste\" Rendimiento=\"8\"/></ISO11783_TaskData>"));
            Assert.False(sinImportadas.Success);
            Assert.Equal("SAVE_FAILED", sinImportadas.ErrorCode);
        }
    }
}
