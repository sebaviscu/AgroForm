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
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ImportacionMapaFormatosTests : ServiceTestBase
    {
        private sealed class UnitOfWorkQueFalla : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly HashSet<int> _fallas;
            private int _llamadas;

            public UnitOfWorkQueFalla(IUnitOfWork inner, params int[] fallas)
            {
                _inner = inner;
                _fallas = new HashSet<int>(fallas);
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_fallas.Contains(_llamadas))
                    throw new InvalidOperationException("Falla simulada de guardado.");

                return _inner.SaveAsync();
            }
        }

        private static IConfiguration CrearConfig(Dictionary<string, string?>? valores = null)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores ?? new Dictionary<string, string?>())
                .Build();
        }

        private ImportacionMapaService CrearServicio(
            IUserContext? user = null,
            IConfiguration? config = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new ImportacionMapaService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                user ?? GetService<IUserContext>(),
                config ?? CrearConfig(),
                NullLogger<ImportacionMapaService>.Instance);
        }

        private static IUserContext CrearUser(
            int? licencia = 1,
            int? campania = 1,
            int idUsuario = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(idUsuario);
            mock.SetupGet(u => u.UserName).Returns("importador");
            return mock.Object;
        }

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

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
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                Nombre = "Otra",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });

            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });

            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote Ajeno", IdCampo = 2, IdCampania = 2, IdLicencia = 2 });
            await AddTestDataAsync(new Lote { Id = 4, Nombre = "Lote Otra Campaña", IdCampo = 1, IdCampania = 3, IdLicencia = 1 });
        }

        // ============================================================
        // Fixtures de Shapefile / DBF / ZIP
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

        private static byte[] CrearShpPoligono(bool anilloCerrado = true, int fileCode = 9994, int version = 1000)
        {
            const int contenidoBytes = 128;
            var shp = new byte[100 + 8 + contenidoBytes];
            EscribirInt32BE(shp, 0, fileCode);
            EscribirInt32BE(shp, 24, shp.Length / 2);
            EscribirInt32LE(shp, 28, version);
            EscribirInt32LE(shp, 32, 5); // Polygon
            EscribirDoubleLE(shp, 36, 0);
            EscribirDoubleLE(shp, 44, 0);
            EscribirDoubleLE(shp, 52, 10);
            EscribirDoubleLE(shp, 60, 10);

            EscribirInt32BE(shp, 100, 1);
            EscribirInt32BE(shp, 104, contenidoBytes / 2);

            var inicio = 108;
            EscribirInt32LE(shp, inicio, 5);
            EscribirDoubleLE(shp, inicio + 4, 0);
            EscribirDoubleLE(shp, inicio + 12, 0);
            EscribirDoubleLE(shp, inicio + 20, 10);
            EscribirDoubleLE(shp, inicio + 28, 10);
            EscribirInt32LE(shp, inicio + 36, 1);
            EscribirInt32LE(shp, inicio + 40, 5);
            EscribirInt32LE(shp, inicio + 44, 0);

            var puntos = new (double X, double Y)[]
            {
                (0, 0), (0, 10), (10, 10), (10, 0), anilloCerrado ? (0, 0) : (1, 1)
            };
            for (var i = 0; i < puntos.Length; i++)
            {
                EscribirDoubleLE(shp, inicio + 48 + i * 16, puntos[i].X);
                EscribirDoubleLE(shp, inicio + 48 + i * 16 + 8, puntos[i].Y);
            }

            return shp;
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

        private const string PrjWgs84 = "GEOGCS[\"WGS 84\",DATUM[\"WGS_1984\",SPHEROID[\"WGS 84\",6378137,298.257223563]],PRIMEM[\"Greenwich\",0],UNIT[\"degree\",0.0174532925199433]]";

        private static byte[] CrearZipShapefileValido()
        {
            var dbf = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO", "SUPERFICIE", "CULTIVO", "FECHA", "OBSERVACION" },
                new[] { 'C', 'N', 'N', 'C', 'D', 'C' },
                new[] { 20, 10, 10, 15, 8, 40 },
                new[]
                {
                    new[] { "Lote 1", "8.5", "12.5", "Soja", "20261220", "Shapefile ok" },
                    new[] { "Lote 2", "7.25", "10", "Maíz", "20261221", "" }
                });

            return CrearZip(
                ("mapa.shp", CrearShpPoligono()),
                ("mapa.dbf", dbf),
                ("mapa.prj", Encoding.ASCII.GetBytes(PrjWgs84)),
                ("mapa.shx", new byte[100]));
        }

        // ============================================================
        // ISOXML / XML
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_XmlIsoXmlValido_ImportaYResuelveLotesPorNombre()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xml = """
                <?xml version="1.0" encoding="utf-8"?>
                <ISO11783_TaskData VersionMajor="4" VersionMinor="0">
                  <PFD A="PFD1">
                    <TSK A="1" Lote="Lote 1" Rendimiento="8,5" Superficie="12,5" Cultivo="Soja" Fecha="2026-12-20" Observacion="ISOXML ok"/>
                    <TSK A="2" Lote="Lote 2" Rinde="7.25" Superficie="10" Cultivo="Maíz" Fecha="2026-12-21"/>
                  </PFD>
                </ISO11783_TaskData>
                """;

            var result = await service.ProcesarAsync("mapa.xml", Utf8(xml));

            Assert.True(result.Success, result.ErrorMessage);
            var resumen = result.Data!;
            Assert.Equal("Listo", resumen.Estado);
            Assert.Equal("ISOXML", resumen.Formato);
            Assert.Equal(2, resumen.FilasProcesadas);
            Assert.Equal(2, resumen.Importadas);
            Assert.Equal(0, resumen.Omitidas);
            Assert.Equal(0, resumen.Errores);
            Assert.Equal(2, resumen.Resumenes.Count);
            Assert.Equal("Lote 1", resumen.Resumenes[0].Lote);
            Assert.Equal(8.5m, resumen.Resumenes[0].RendimientoPorHa);
            Assert.Equal(12.5m, resumen.Resumenes[0].Superficie);
            Assert.Equal("Soja", resumen.Resumenes[0].Cultivo);
            Assert.Equal(new DateOnly(2026, 12, 20), resumen.Resumenes[0].Fecha);
            Assert.Equal("ISOXML ok", resumen.Resumenes[0].Observacion);
            Assert.Equal("Lote 2", resumen.Resumenes[1].Lote);
            Assert.Equal(7.25m, resumen.Resumenes[1].RendimientoPorHa);

            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal("ISOXML", importacion.Formato);
            Assert.Equal("Listo", importacion.Estado);
            Assert.Equal(1, importacion.IdLicencia);
            Assert.Equal(1, importacion.IdCampania);
            Assert.Equal(1, importacion.IdUsuario);
            Assert.Equal("mapa.xml", importacion.NombreArchivo);

            var resumenes = await DbContext.MapasLoteResumen.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, resumenes.Count);
            Assert.All(resumenes, r => Assert.Equal(1, r.IdLicencia));
            Assert.Equal(1, resumenes[0].IdLote);
            Assert.Equal(2, resumenes[1].IdLote);
        }

        [Fact]
        public async Task ProcesarAsync_XmlDeMapasConElementosHijos_Importa()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xml = """
                <MapaRinde>
                  <Registro>
                    <Lote>Lote 1</Lote>
                    <Rendimiento>6,5</Rendimiento>
                    <Superficie>5</Superficie>
                    <Cultivo>Trigo</Cultivo>
                    <Fecha>2026-12-22</Fecha>
                    <Observacion>hijo</Observacion>
                  </Registro>
                  <Lote Nombre="Lote 2" Yield="4.5" Area="3" Crop="Soja" Date="21/12/2026" Note="atributos"/>
                </MapaRinde>
                """;

            var result = await service.ProcesarAsync("mapa.xml", Utf8(xml));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("ISOXML", result.Data!.Formato);
            Assert.Equal(2, result.Data.Importadas);
            Assert.Equal(6.5m, result.Data.Resumenes[0].RendimientoPorHa);
            Assert.Equal("Trigo", result.Data.Resumenes[0].Cultivo);
            Assert.Equal(4.5m, result.Data.Resumenes[1].RendimientoPorHa);
            Assert.Equal(new DateOnly(2026, 12, 21), result.Data.Resumenes[1].Fecha);
        }

        [Fact]
        public async Task ProcesarAsync_XmlInvalidoXXEYFaltaLote_RechazaConMensajeClaro()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var invalido = await service.ProcesarAsync("roto.xml", Utf8("<ISO11783_TaskData><TSK Lote=\"Lote 1\""));
            Assert.False(invalido.Success);
            Assert.Equal("FORMATO_INVALIDO", invalido.ErrorCode);
            Assert.Contains("XML no es válido", invalido.ErrorMessage);

            var xxe = await service.ProcesarAsync(
                "xxe.xml",
                Utf8("<!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]>" +
                     "<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"&xxe;\"/></ISO11783_TaskData>"));
            Assert.False(xxe.Success);
            Assert.Equal("FORMATO_INVALIDO", xxe.ErrorCode);
            Assert.Contains("XML no es válido", xxe.ErrorMessage);
            Assert.DoesNotContain("fonts", xxe.ErrorMessage ?? string.Empty);

            var sinRegistros = await service.ProcesarAsync("vacio.xml", Utf8("<ISO11783_TaskData><PFD/></ISO11783_TaskData>"));
            Assert.False(sinRegistros.Success);
            Assert.Equal("FORMATO_INVALIDO", sinRegistros.ErrorCode);
            Assert.Contains("no contiene registros de lote", sinRegistros.ErrorMessage);

            var raizDesconocida = await service.ProcesarAsync("otro.xml", Utf8("<Otro><Dato>1</Dato></Otro>"));
            Assert.False(raizDesconocida.Success);
            Assert.Equal("FORMATO_INVALIDO", raizDesconocida.ErrorCode);
            Assert.Contains("no corresponde a ISOXML", raizDesconocida.ErrorMessage);

            var sinLote = await service.ProcesarAsync("sinlote.xml", Utf8("<MapaRinde><Lote Rendimiento=\"8\"/></MapaRinde>"));
            Assert.False(sinLote.Success);
            Assert.Equal("FORMATO_INVALIDO", sinLote.ErrorCode);
            Assert.Contains("Falta el nombre de lote", sinLote.ErrorMessage);

            var noXml = await service.ProcesarAsync("mapa.xml", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(noXml.Success);
            Assert.Equal("FORMATO_INVALIDO", noXml.ErrorCode);
            Assert.Contains("no es un XML válido", noXml.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var errores = await DbContext.ImportacionesMapa.AsNoTracking().OrderBy(i => i.Id).ToListAsync();
            Assert.Equal(6, errores.Count);
            Assert.All(errores, e =>
            {
                Assert.Equal("Error", e.Estado);
                Assert.Equal("ISOXML", e.Formato);
                Assert.Equal(1, e.IdCampania);
                Assert.Equal(1, e.IdLicencia);
            });
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
        }

        [Fact]
        public async Task ProcesarAsync_XmlLimiteFilasYFilasOmitidas()
        {
            await SembrarBaseAsync();
            var serviceLimite = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxFilas"] = "1"
            }));
            var xmlDos = """
                <ISO11783_TaskData>
                  <TSK Lote="Lote 1" Rendimiento="8"/>
                  <TSK Lote="Lote 2" Rendimiento="7"/>
                </ISO11783_TaskData>
                """;

            var limite = await serviceLimite.ProcesarAsync("mapa.xml", Utf8(xmlDos));
            Assert.False(limite.Success);
            Assert.Equal("LIMITE_FILAS", limite.ErrorCode);

            var service = CrearServicio();
            var xmlOmitidas = """
                <ISO11783_TaskData>
                  <TSK Lote="NoExiste" Rendimiento="8"/>
                  <TSK Lote="Lote Ajeno" Rendimiento="7"/>
                  <TSK Lote="Lote Otra Campaña" Rendimiento="6"/>
                </ISO11783_TaskData>
                """;
            var omitidas = await service.ProcesarAsync("omitidas.xml", Utf8(xmlOmitidas));
            Assert.True(omitidas.Success);
            Assert.Equal("Error", omitidas.Data!.Estado);
            Assert.Equal(0, omitidas.Data.Importadas);
            Assert.Equal(3, omitidas.Data.Omitidas);
            Assert.Contains("Omitidas: 3", omitidas.Data.MensajeError);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
        }

        // ============================================================
        // Shapefile (ZIP .shp + .dbf)
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_ZipShapefileValido_ImportaAtributosDbfYValidaGeometria()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var zip = CrearZipShapefileValido();

            var result = await service.ProcesarAsync("mapa.zip", zip);

            Assert.True(result.Success, result.ErrorMessage);
            var resumen = result.Data!;
            Assert.Equal("Listo", resumen.Estado);
            Assert.Equal("Shapefile", resumen.Formato);
            Assert.Equal(2, resumen.FilasProcesadas);
            Assert.Equal(2, resumen.Importadas);
            Assert.Equal(0, resumen.Omitidas);
            Assert.Equal(0, resumen.Errores);
            Assert.Equal("Lote 1", resumen.Resumenes[0].Lote);
            Assert.Equal(8.5m, resumen.Resumenes[0].RendimientoPorHa);
            Assert.Equal(12.5m, resumen.Resumenes[0].Superficie);
            Assert.Equal("Soja", resumen.Resumenes[0].Cultivo);
            Assert.Equal(new DateOnly(2026, 12, 20), resumen.Resumenes[0].Fecha);
            Assert.Equal("Shapefile ok", resumen.Resumenes[0].Observacion);
            Assert.Equal("Lote 2", resumen.Resumenes[1].Lote);
            Assert.Equal("Maíz", resumen.Resumenes[1].Cultivo);

            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal("Shapefile", importacion.Formato);
            Assert.Equal(1, importacion.IdLicencia);
            Assert.Equal(1, importacion.IdCampania);
            Assert.Equal("mapa.zip", importacion.NombreArchivo);

            var resumenes = await DbContext.MapasLoteResumen.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, resumenes.Count);
            Assert.Equal(1, resumenes[0].IdLote);
            Assert.Equal(2, resumenes[1].IdLote);
        }

        [Fact]
        public async Task ProcesarAsync_ZipShapefileDbfCp850YFallback_DecodificaLoteAcentuado()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 5,
                Nombre = "Lote Ñandú",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var cp850 = Encoding.GetEncoding(850);
            var dbfCp850 = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[] { new[] { "Lote Ñandú", "8.5" } },
                languageDriver: 0x02,
                encoding: cp850);
            var zipCp850 = CrearZip(("mapa.shp", CrearShpPoligono()), ("mapa.dbf", dbfCp850));

            var service = CrearServicio();
            var result = await service.ProcesarAsync("cp850.zip", zipCp850);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Shapefile", result.Data!.Formato);
            Assert.Equal(1, result.Data.Importadas);
            Assert.Equal(0, result.Data.Omitidas);
            Assert.Equal("Lote Ñandú", result.Data.Resumenes[0].Lote);
            Assert.Equal(8.5m, result.Data.Resumenes[0].RendimientoPorHa);

            DbContext.ChangeTracker.Clear();

            // LDID desconocido: conserva el fallback UTF-8/Latin1.
            var dbfLatin1 = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[] { new[] { "Lote Ñandú", "7.5" } },
                languageDriver: 0x00,
                encoding: Encoding.Latin1);
            var zipLatin1 = CrearZip(("mapa.shp", CrearShpPoligono()), ("mapa.dbf", dbfLatin1));

            var fallback = await service.ProcesarAsync("fallback.zip", zipLatin1);

            Assert.True(fallback.Success, fallback.ErrorMessage);
            Assert.Equal(1, fallback.Data!.Importadas);
            Assert.Equal("Lote Ñandú", fallback.Data.Resumenes[0].Lote);
        }

        [Fact]
        public async Task ProcesarAsync_ZipConTaskdataXml_ImportaComoIsoXml()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xml = Utf8("<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"9\"/></ISO11783_TaskData>");
            var zip = CrearZip(("TASKDATA.XML", xml));

            var result = await service.ProcesarAsync("isoxml.zip", zip);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("ISOXML", result.Data!.Formato);
            Assert.Equal(1, result.Data.Importadas);
            DbContext.ChangeTracker.Clear();
            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal("ISOXML", importacion.Formato);
        }

        [Fact]
        public async Task ProcesarAsync_ZipInvalidoMaliciosoYLimites_Rechaza()
        {
            await SembrarBaseAsync();

            var noZip = await CrearServicio().ProcesarAsync("mapa.zip", Utf8("no es un zip"));
            Assert.False(noZip.Success);
            Assert.Equal("FORMATO_INVALIDO", noZip.ErrorCode);

            var zipVacioContenido = CrearZip(("notas.txt", Utf8("hola")));
            var sinShape = await CrearServicio().ProcesarAsync("mapa.zip", zipVacioContenido);
            Assert.False(sinShape.Success);
            Assert.Equal("FORMATO_INVALIDO", sinShape.ErrorCode);
            Assert.Contains("no contiene un Shapefile", sinShape.ErrorMessage);

            var traversal = CrearZip(("../evil.txt", Utf8("x")), ("mapa.shp", CrearShpPoligono()));
            var rutaMala = await CrearServicio().ProcesarAsync("mapa.zip", traversal);
            Assert.False(rutaMala.Success);
            Assert.Equal("FORMATO_INVALIDO", rutaMala.ErrorCode);
            Assert.Contains("rutas no permitidas", rutaMala.ErrorMessage);

            var entradas = Enumerable.Range(0, 65)
                .Select(i => ($"e{i}.txt", Utf8("x")))
                .ToArray();
            var muchas = await CrearServicio().ProcesarAsync("muchas.zip", CrearZip(entradas));
            Assert.False(muchas.Success);
            Assert.Equal("LIMITE_EXCEDIDO", muchas.ErrorCode);
            Assert.Contains("demasiadas entradas", muchas.ErrorMessage);

            // ZIP bomba: 128 KB de ceros comprimidos que superan MaxBytes*20 con MaxBytes=1024.
            var bomba = CrearZip(("mapa.shp", new byte[128 * 1024]));
            var limiteDescomprimido = await CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxBytes"] = "1024"
            })).ProcesarAsync("bomba.zip", bomba);
            Assert.False(limiteDescomprimido.Success);
            Assert.Equal("LIMITE_EXCEDIDO", limiteDescomprimido.ErrorCode);
            Assert.Contains("descomprimido", limiteDescomprimido.ErrorMessage);

            var soloShp = await CrearServicio().ProcesarAsync(
                "incompleto.zip", CrearZip(("mapa.shp", CrearShpPoligono())));
            Assert.False(soloShp.Success);
            Assert.Equal("FORMATO_INVALIDO", soloShp.ErrorCode);
            Assert.Contains("único .shp y un único .dbf", soloShp.ErrorMessage);

            var nombresDistintos = await CrearServicio().ProcesarAsync(
                "distintos.zip",
                CrearZip(
                    ("mapa.shp", CrearShpPoligono()),
                    ("otro.dbf", CrearDbf(new[] { "LOTE" }, new[] { 'C' }, new[] { 10 }, new[] { new[] { "Lote 1" } }))));
            Assert.False(nombresDistintos.Success);
            Assert.Equal("FORMATO_INVALIDO", nombresDistintos.ErrorCode);
            Assert.Contains("mismo Shapefile", nombresDistintos.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarAsync_ZipGeometriaCrsYDbfInvalidos_Rechaza()
        {
            await SembrarBaseAsync();
            var dbfValido = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[] { new[] { "Lote 1", "8.5" } });

            var shpInvalido = await CrearServicio().ProcesarAsync(
                "geometria.zip",
                CrearZip(("mapa.shp", CrearShpPoligono(fileCode: 1234)), ("mapa.dbf", dbfValido)));
            Assert.False(shpInvalido.Success);
            Assert.Equal("FORMATO_INVALIDO", shpInvalido.ErrorCode);
            Assert.Contains(".shp", shpInvalido.ErrorMessage);

            var shpVersion = await CrearServicio().ProcesarAsync(
                "version.zip",
                CrearZip(("mapa.shp", CrearShpPoligono(version: 1)), ("mapa.dbf", dbfValido)));
            Assert.False(shpVersion.Success);
            Assert.Equal("FORMATO_INVALIDO", shpVersion.ErrorCode);

            var anilloAbierto = await CrearServicio().ProcesarAsync(
                "abierto.zip",
                CrearZip(("mapa.shp", CrearShpPoligono(anilloCerrado: false)), ("mapa.dbf", dbfValido)));
            Assert.False(anilloAbierto.Success);
            Assert.Equal("FORMATO_INVALIDO", anilloAbierto.ErrorCode);
            Assert.Contains("geometría inválida", anilloAbierto.ErrorMessage);

            var shpTruncado = CrearShpPoligono().Take(120).ToArray();
            var truncado = await CrearServicio().ProcesarAsync(
                "truncado.zip",
                CrearZip(("mapa.shp", shpTruncado), ("mapa.dbf", dbfValido)));
            Assert.False(truncado.Success);
            Assert.Equal("FORMATO_INVALIDO", truncado.ErrorCode);

            var prjInvalido = await CrearServicio().ProcesarAsync(
                "prj.zip",
                CrearZip(
                    ("mapa.shp", CrearShpPoligono()),
                    ("mapa.dbf", dbfValido),
                    ("mapa.prj", Utf8("esto no es un CRS"))));
            Assert.False(prjInvalido.Success);
            Assert.Equal("FORMATO_INVALIDO", prjInvalido.ErrorCode);
            Assert.Contains(".prj", prjInvalido.ErrorMessage);

            var dbfSinLote = CrearDbf(
                new[] { "RENDIMIENTO" },
                new[] { 'N' },
                new[] { 10 },
                new[] { new[] { "8.5" } });
            var sinLote = await CrearServicio().ProcesarAsync(
                "sinlote.zip",
                CrearZip(("mapa.shp", CrearShpPoligono()), ("mapa.dbf", dbfSinLote)));
            Assert.False(sinLote.Success);
            Assert.Equal("FORMATO_INVALIDO", sinLote.ErrorCode);
            Assert.Contains("columna lote", sinLote.ErrorMessage);

            var dbfDosFilas = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO" },
                new[] { 'C', 'N' },
                new[] { 20, 10 },
                new[]
                {
                    new[] { "Lote 1", "8.5" },
                    new[] { "Lote 2", "7.25" }
                });
            var limite = await CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxFilas"] = "1"
            })).ProcesarAsync(
                "limite.zip",
                CrearZip(("mapa.shp", CrearShpPoligono()), ("mapa.dbf", dbfDosFilas)));
            Assert.False(limite.Success);
            Assert.Equal("LIMITE_FILAS", limite.ErrorCode);
        }

        // ============================================================
        // Detección de formato, CSV sin regresión y transacción
        // ============================================================

        [Fact]
        public async Task ProcesarAsync_CsvYFormatosNoSoportados_MantieneCompatibilidad()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var csv = await service.ProcesarAsync(
                "mapa.csv",
                Utf8("lote;rendimiento;superficie;cultivo;fecha;observacion\nLote 1;8,5;12;Soja;20/12/2026;csv"));
            Assert.True(csv.Success, csv.ErrorMessage);
            Assert.Equal("CSV", csv.Data!.Formato);
            Assert.Equal("Listo", csv.Data.Estado);
            Assert.Equal(1, csv.Data.Importadas);
            Assert.Equal("Lote 1", csv.Data.Resumenes[0].Lote);

            var csvConXml = await service.ProcesarAsync("mapa.csv", Utf8("<ISO11783_TaskData/>"));
            Assert.False(csvConXml.Success);
            Assert.Equal("FORMATO_INVALIDO", csvConXml.ErrorCode);
            Assert.Contains("no coincide con un CSV", csvConXml.ErrorMessage);

            var csvConZip = await service.ProcesarAsync("mapa.csv", new byte[] { 0x50, 0x4B, 0x03, 0x04, 0, 0 });
            Assert.False(csvConZip.Success);
            Assert.Equal("FORMATO_INVALIDO", csvConZip.ErrorCode);

            var shpDirecto = await service.ProcesarAsync("mapa.shp", CrearShpPoligono());
            Assert.False(shpDirecto.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", shpDirecto.ErrorCode);
            Assert.Contains("ZIP", shpDirecto.ErrorMessage);

            var extendido = await service.ProcesarAsync("mapa.xlsx", Utf8("cualquiera"));
            Assert.False(extendido.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", extendido.ErrorCode);
            Assert.Contains("CSV, XML (ISOXML) o ZIP", extendido.ErrorMessage);

            var sinExtension = await service.ProcesarAsync(
                "mapa",
                Utf8("<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"5\"/></ISO11783_TaskData>"));
            Assert.True(sinExtension.Success, sinExtension.ErrorMessage);
            Assert.Equal("ISOXML", sinExtension.Data!.Formato);

            DbContext.ChangeTracker.Clear();
            var errores = await DbContext.ImportacionesMapa.AsNoTracking().OrderBy(i => i.Id).ToListAsync();
            Assert.Contains(errores, e => e.Formato == "DESCONOCIDO" && e.Estado == "Error");
            Assert.Contains(errores, e => e.Formato == "Shapefile" && e.Estado == "Error");
        }

        [Fact]
        public async Task ProcesarAsync_FallaDeGuardado_RevierteSinPersistir()
        {
            await SembrarBaseAsync();
            var unitOfWork = new UnitOfWorkQueFalla(GetService<IUnitOfWork>(), 1);
            var service = CrearServicio(unitOfWork: unitOfWork);
            var xml = Utf8("<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"8\"/></ISO11783_TaskData>");

            var result = await service.ProcesarAsync("mapa.xml", xml);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.ImportacionesMapa.CountAsync());
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
        }

        [Fact]
        public async Task ProcesarAsync_AislamientoDeLicenciaYCampania_NoImportaLotesAjenos()
        {
            await SembrarBaseAsync();
            var xml = "<ISO11783_TaskData>" +
                      "<TSK Lote=\"Lote Ajeno\" Rendimiento=\"8\"/>" +
                      "<TSK Lote=\"Lote Otra Campaña\" Rendimiento=\"7\"/>" +
                      "<TSK Lote=\"3\" Rendimiento=\"6\"/>" +
                      "</ISO11783_TaskData>";

            var service = CrearServicio(user: CrearUser(licencia: 1, campania: 1));
            var result = await service.ProcesarAsync("ajenos.xml", Utf8(xml));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.Importadas);
            Assert.Equal(3, result.Data.Omitidas);
            Assert.Equal("Error", result.Data.Estado);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal(1, importacion.IdLicencia);
            Assert.Equal(1, importacion.IdCampania);

            var sinLicencia = await CrearServicio(user: CrearUser(licencia: null))
                .ProcesarAsync("mapa.xml", Utf8(xml));
            Assert.Equal("NO_LICENSE", sinLicencia.ErrorCode);

            var sinCampania = await CrearServicio(user: CrearUser(campania: null))
                .ProcesarAsync("mapa.xml", Utf8(xml));
            Assert.Equal("NO_CAMPAIGN", sinCampania.ErrorCode);

            var campaniaAjena = await CrearServicio(user: CrearUser(licencia: 1, campania: 2))
                .ProcesarAsync("mapa.xml", Utf8(xml));
            Assert.Equal("NO_CAMPAIGN", campaniaAjena.ErrorCode);
        }

        [Fact]
        public async Task ProcesarAsync_ShapefileConFilaInvalidaYDeletada_ManejaResumen()
        {
            await SembrarBaseAsync();
            var dbf = CrearDbf(
                new[] { "LOTE", "RENDIMIENTO", "CULTIVO", "FECHA" },
                new[] { 'C', 'N', 'C', 'D' },
                new[] { 20, 10, 15, 8 },
                new[]
                {
                    new[] { "Lote 1", "-5", "Soja", "20261220" },
                    new[] { "Lote 2", "7", "Soja", "20261221" },
                    new[] { "Inexistente", "8", "Soja", "20261221" }
                });
            var zip = CrearZip(
                ("mapa.shp", CrearShpPoligono()),
                ("mapa.dbf", dbf));

            var result = await CrearServicio().ProcesarAsync("mapa.zip", zip);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Listo", result.Data!.Estado);
            Assert.Equal(3, result.Data.FilasProcesadas);
            Assert.Equal(1, result.Data.Importadas);
            Assert.Equal(1, result.Data.Omitidas);
            Assert.Equal(1, result.Data.Errores);
            Assert.Contains(result.Data.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("rendimiento no puede ser negativo"));
            Assert.Contains(result.Data.Filas, f => f.Estado == "Omitida" && f.Lote == "Inexistente");
        }
    }
}
