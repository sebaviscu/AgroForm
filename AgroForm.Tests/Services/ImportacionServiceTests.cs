using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Satelital;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    [Collection("ImportacionServiceSerial")]
    public class ImportacionServiceTests : ServiceTestBase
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

            public Microsoft.EntityFrameworkCore.DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_fallas.Contains(_llamadas))
                    throw new InvalidOperationException("Falla simulada de guardado.");

                return _inner.SaveAsync();
            }
        }

        private ImportacionService CrearServicio(
            ICampoService? campo = null,
            ILoteService? lote = null,
            IPlanLicenciaService? plan = null,
            IUserContext? user = null,
            IConfiguration? config = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new ImportacionService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                campo ?? GetService<ICampoService>(),
                lote ?? GetService<ILoteService>(),
                plan ?? GetService<IPlanLicenciaService>(),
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

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private static byte[] Utf8ConBom(string texto)
            => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(texto)).ToArray();

        private static Mock<IUserContext> MockUser(int? licencia, int? campania)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            return mock;
        }

        private async Task SeedCampaniaAsync(
            int id = 1,
            int licencia = 1,
            string nombre = "Campaña 1",
            EstadosCamapaña estado = EstadosCamapaña.EnCurso)
        {
            await AddTestDataAsync(new Campania
            {
                Id = id,
                Nombre = nombre,
                IdLicencia = licencia,
                EstadosCampania = estado,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private static Campo CrearCampo(int id, int licencia, string nombre) => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = licencia,
            Latitud = 0,
            Longitud = 0,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private static Lote CrearLote(int id, int licencia, int idCampo, int idCampania, string nombre) => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = licencia,
            IdCampo = idCampo,
            IdCampania = idCampania,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private static byte[] CrearZipXlsx(params (string Nombre, string Contenido)[] entradas)
        {
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (nombre, contenido) in entradas)
                    AgregarEntrada(zip, nombre, contenido);
            }

            return memoria.ToArray();
        }

        private static byte[] CrearZipConTamanoDeclaradoFalso(
            string nombreEntrada,
            string contenidoReal,
            params (string Nombre, string Contenido)[] otrasEntradas)
        {
            var bytes = CrearZipXlsx(new[] { (nombreEntrada, contenidoReal) }
                .Concat(otrasEntradas)
                .ToArray());

            var eocd = -1;
            for (var i = bytes.Length - 22; i >= 0; i--)
            {
                if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x05 && bytes[i + 3] == 0x06)
                {
                    eocd = i;
                    break;
                }
            }

            if (eocd < 0)
                throw new InvalidOperationException("ZIP sin EOCD.");

            var posicion = (int)BitConverter.ToUInt32(bytes, eocd + 16);
            while (posicion + 46 <= bytes.Length)
            {
                if (!(bytes[posicion] == 0x50 && bytes[posicion + 1] == 0x4B
                      && bytes[posicion + 2] == 0x01 && bytes[posicion + 3] == 0x02))
                {
                    break;
                }

                var largoNombre = BitConverter.ToUInt16(bytes, posicion + 28);
                var largoExtra = BitConverter.ToUInt16(bytes, posicion + 30);
                var largoComentario = BitConverter.ToUInt16(bytes, posicion + 32);
                var offsetLocal = (int)BitConverter.ToUInt32(bytes, posicion + 42);
                var nombre = Encoding.UTF8.GetString(bytes, posicion + 46, largoNombre);

                if (nombre == nombreEntrada)
                {
                    var falso = BitConverter.GetBytes(16u);
                    Array.Copy(falso, 0, bytes, posicion + 24, 4);
                    Array.Copy(falso, 0, bytes, offsetLocal + 22, 4);
                    return bytes;
                }

                posicion += 46 + largoNombre + largoExtra + largoComentario;
            }

            throw new InvalidOperationException("No se encontró la entrada ZIP solicitada.");
        }

        private static byte[] CrearXlsxBytes(string sheetXml, string? sharedStringsXml = null)
        {
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                AgregarEntrada(zip, "xl/worksheets/sheet1.xml", sheetXml);
                if (sharedStringsXml != null)
                    AgregarEntrada(zip, "xl/sharedStrings.xml", sharedStringsXml);
            }

            return memoria.ToArray();
        }

        private static void AgregarEntrada(ZipArchive zip, string nombre, string contenido)
        {
            var entrada = zip.CreateEntry(nombre);
            using var stream = entrada.Open();
            var bytes = Encoding.UTF8.GetBytes(contenido);
            stream.Write(bytes, 0, bytes.Length);
        }

        private const string SharedStringsBasico =
            "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<si><t>Campo</t></si>" +
            "<si><t>Lote</t></si>" +
            "<si><t>Superficie (Ha)</t></si>" +
            "<si><t>Ubicacion</t></si>" +
            "<si><r><t>Campo</t></r><r><t> X</t></r></si>" +
            "<si><t>Lote 1</t></si>" +
            "<si><t>Ruta 8</t></si>" +
            "<si></si>" +
            "</sst>";

        private const string SheetXlsxValido =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
            "<row r=\"1\">" +
            "<c r=\"A1\" t=\"s\"><v>0</v></c>" +
            "<c r=\"B1\" t=\"s\"><v>1</v></c>" +
            "<c r=\"C1\" t=\"s\"><v>2</v></c>" +
            "<c r=\"D1\" t=\"s\"><v>3</v></c>" +
            "<c r=\"E1\" t=\"inlineStr\"><is><t>Latitud</t></is></c>" +
            "<c r=\"F1\" t=\"inlineStr\"><is><t>Longitud</t></is></c>" +
            "</row>" +
            "<row r=\"2\">" +
            "<c r=\"A2\" t=\"s\"><v>4</v></c>" +
            "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote 1</t></is></c>" +
            "<c r=\"C2\"><v>8.5</v></c>" +
            "<c r=\"D2\" t=\"s\"><v>6</v></c>" +
            "<c r=\"E2\"><v>-34.5</v></c>" +
            "<c r=\"F2\"><v>-58.4</v></c>" +
            "</row>" +
            "<row r=\"3\">" +
            "<c t=\"inlineStr\"><is><t>Campo Y</t></is></c>" +
            "<c t=\"inlineStr\"><is><t>Lote 2</t></is></c>" +
            "<c r=\"C3\"><v>6</v></c>" +
            "<c r=\"D3\" t=\"str\"><v>Ruta 9</v></c>" +
            "<c r=\"E3\"><v>-34.6</v></c>" +
            "<c r=\"F3\"><v>-58.5</v></c>" +
            "</row>" +
            "<row r=\"4\"/>" +
            "</sheetData></worksheet>";

        // ============================================================
        // CSV / TSV
        // ============================================================

        [Fact]
        public async Task PrevisualizarAsync_CsvComaConBomYComillas_DebeParsearFilas()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var csv = "\uFEFFCampo,Lote,Superficie (Ha),Latitud,Longitud,Ubicacion\r\n" +
                      "\"Campaña \"\"Norte\"\"\",Lote 1,\"1.234,5\",-34.6037,-58.3816,\"Ruta 8, km 2\"\r\n" +
                      "\r\n" +
                      "Campo Sur,,50,-34.7,-58.5,\r\n";

            var result = await servicio.PrevisualizarAsync("campos.csv", Utf8(csv));

            Assert.True(result.Success);
            var preview = result.Data!;
            Assert.Equal("CSV", preview.Formato);
            Assert.Equal(2, preview.TotalFilas);
            Assert.Equal(2, preview.FilasValidas);
            Assert.Equal(0, preview.FilasOmitidas);
            Assert.Equal(0, preview.FilasConError);

            var primera = preview.Filas[0];
            Assert.Equal(2, primera.NumeroFila);
            Assert.Equal("Campaña \"Norte\"", primera.CampoNombre);
            Assert.Equal("Lote 1", primera.LoteNombre);
            Assert.Equal(1234.5m, primera.SuperficieHectareas);
            Assert.Equal(-34.6037, primera.Latitud);
            Assert.Equal(-58.3816, primera.Longitud);
            Assert.Equal("Ruta 8, km 2", primera.Ubicacion);
            Assert.Equal("Valida", primera.Estado);
            Assert.False(primera.TienePoligono);

            var segunda = preview.Filas[1];
            Assert.Equal(3, segunda.NumeroFila);
            Assert.Equal("Campo Sur", segunda.CampoNombre);
            Assert.Null(segunda.LoteNombre);
            Assert.Equal(50m, segunda.SuperficieHectareas);
            Assert.Equal(-34.7, segunda.Latitud);
            Assert.Equal(-58.5, segunda.Longitud);
        }

        [Theory]
        [InlineData("campos.csv", "Campo;Lote;Superficie (Ha);Latitud;Longitud;Ubicacion\r\nCampo A;Lote 1;12,5;-34,6;-58,4;Ruta", "CSV")]
        [InlineData("campos.tsv", "Campo\tLote\tSuperficie (Ha)\tUbicacion\tLatitud\tLongitud\r\nCampo B\tLote 2\t8\tLugar\t-34,6\t-58,4", "TSV")]
        [InlineData("mixto.csv", "Campo\tLote\tSuperficie\tLatitud\tLongitud\r\nCampo C\tLote 3\t9\t-34,6\t-58,4", "CSV")]
        public async Task PrevisualizarAsync_SeparadoresPuntoYComaYTab_DebeDetectarlos(
            string nombreArchivo, string contenido, string formatoEsperado)
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.PrevisualizarAsync(nombreArchivo, Utf8(contenido));

            Assert.True(result.Success);
            Assert.Equal(formatoEsperado, result.Data!.Formato);
            var fila = Assert.Single(result.Data.Filas);
            Assert.Equal("Valida", fila.Estado);
            Assert.NotNull(fila.LoteNombre);
            Assert.NotNull(fila.SuperficieHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_AliasesDeEncabezadoYSeparadorConComillas_ReconoceColumnas()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var csv = "\"Campo\";\"Lote\";\"Superficie; Ha\";\"Latitud\";\"Longitud\";\"Ubicación\";Extra;\r\n" +
                      "Campo Aliado;Lote Alias;7;1;2;Allá;dato;";

            var result = await servicio.PrevisualizarAsync("alias.csv", Utf8(csv));

            Assert.True(result.Success);
            var fila = Assert.Single(result.Data!.Filas);
            Assert.Equal("Campo Aliado", fila.CampoNombre);
            Assert.Equal("Lote Alias", fila.LoteNombre);
            Assert.Equal(7m, fila.SuperficieHectareas);
            Assert.Equal(1, fila.Latitud);
            Assert.Equal(2, fila.Longitud);
            Assert.Equal("Allá", fila.Ubicacion);
        }

        [Fact]
        public async Task PrevisualizarAsync_EncabezadosInvalidosOSEspaciosVacios_DevuelveErrorDeFormato()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var sinColumnas = await servicio.PrevisualizarAsync("x.csv", Utf8("Superficie,Latitud,Longitud\n10,1,2"));
            Assert.False(sinColumnas.Success);
            Assert.Equal("ENCABEZADO_INVALIDO", sinColumnas.ErrorCode);
            Assert.Contains("Campo o Lote", sinColumnas.ErrorMessage);

            var duplicado = await servicio.PrevisualizarAsync("x.csv", Utf8("Campo,Lote,Campo\nA,B,C"));
            Assert.False(duplicado.Success);
            Assert.Equal("ENCABEZADO_INVALIDO", duplicado.ErrorCode);
            Assert.Contains("repetida", duplicado.ErrorMessage);

            var soloEspacios = await servicio.PrevisualizarAsync("x.csv", Utf8("   \n\n  "));
            Assert.False(soloEspacios.Success);
            Assert.Equal("ARCHIVO_VACIO", soloEspacios.ErrorCode);

            var soloEncabezado = await servicio.PrevisualizarAsync("x.csv", Utf8("Campo,Lote\n\n  \n"));
            Assert.False(soloEncabezado.Success);
            Assert.Equal("ARCHIVO_VACIO", soloEncabezado.ErrorCode);
            Assert.Contains("no contiene filas", soloEncabezado.ErrorMessage);
        }

        [Fact]
        public async Task PrevisualizarAsync_ComillasSinCerrarYArchivoVacio_DevuelveError()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var sinCerrar = await servicio.PrevisualizarAsync("x.csv", Utf8("Campo,Lote\n\"Campo A,Lote 1"));
            Assert.False(sinCerrar.Success);
            Assert.Equal("FORMATO_INVALIDO", sinCerrar.ErrorCode);
            Assert.Contains("comillas sin cerrar", sinCerrar.ErrorMessage);

            var cierreAlFinal = await servicio.PrevisualizarAsync(
                "x.csv",
                Utf8("Campo,Lote\n\"Campo A\",\"Lote 1\""));
            Assert.True(cierreAlFinal.Success);
            Assert.Equal("Lote 1", cierreAlFinal.Data!.Filas[0].LoteNombre);

            var vacio = await servicio.PrevisualizarAsync("x.csv", Array.Empty<byte>());
            Assert.False(vacio.Success);
            Assert.Equal("ARCHIVO_VACIO", vacio.ErrorCode);

            var nulo = await servicio.PrevisualizarAsync("x.csv", null!);
            Assert.False(nulo.Success);
            Assert.Equal("ARCHIVO_VACIO", nulo.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarAsync_CsvLatin1_FallbackDecodificaAcentos()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var texto = "Campo,Lote,Ubicación,Latitud,Longitud\nCampo Ñandú,Lote 1,Allá,-34.6,-58.4";
            var result = await servicio.PrevisualizarAsync("latin1.csv", Encoding.Latin1.GetBytes(texto));

            Assert.True(result.Success);
            var fila = Assert.Single(result.Data!.Filas);
            Assert.Equal("Campo Ñandú", fila.CampoNombre);
            Assert.Equal("Allá", fila.Ubicacion);
        }

        [Fact]
        public async Task PrevisualizarAsync_SaltosDeLineaDentroDeComillasYCRSimple_DebeParsear()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var csv = "Campo,Lote,Ubicacion,Latitud,Longitud\rCampo A,\"Lote\r\n1\",\"Ruta\n8\",-34.6,-58.4\rCampo B,Lote 2,Ruta 9,-34.7,-58.5,";
            var result = await servicio.PrevisualizarAsync("multilinea.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Filas.Count);
            Assert.Equal("Lote\r\n1", result.Data.Filas[0].LoteNombre);
            Assert.Equal("Ruta\n8", result.Data.Filas[0].Ubicacion);
            Assert.Equal("Campo B", result.Data.Filas[1].CampoNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_ValoresInvalidosYLimites_MarcaErroresPorFila()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var largo = new string('x', 151);
            var ubicacionLarga = new string('y', 251);

            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud,Ubicacion\n" +
                      ",Lote sin campo,10,,,\n" +
                      $"{largo},{largo},,,,{ubicacionLarga}\n" +
                      "Campo 3,Lote 3,abc,x,y,\n" +
                      "Campo 4,Lote 4,0,,,\n" +
                      "Campo 5,Lote 5,-5,,,\n" +
                      "Campo 6,Lote 6,\"0,001\",,,\n" +
                      "Campo 7,Lote 7,100000000,,,\n" +
                      "Campo 8,Lote 8,10,5,,\n" +
                      "Campo 9,Lote 9,10,,5,\n" +
                      "Campo 10,Lote 10,10,95,-181,\n" +
                      "Campo 11,Lote 11,10,-91,181,\n" +
                      "Campo 12,Lote 12,\"1.234,56\",-34.5,-58.4,\n" +
                      "Campo 13,Lote 13,\"1,234.56\",-34.5,-58.4,\n" +
                      "Campo 14,Lote 14,1.234.567,-34.5,-58.4,\n" +
                      "Campo 15,Lote 15,\"1,2,3\",,,\n" +
                      "Campo 16,Lote 16,−5,,,\n" +
                      "Campo 17,Lote 17,\" 12,345 \",1,2,\n";

            var result = await servicio.PrevisualizarAsync("errores.csv", Utf8(csv));

            Assert.True(result.Success);
            var preview = result.Data!;

            Assert.Equal(17, preview.TotalFilas);
            Assert.Contains("nombre del campo es obligatorio", preview.Filas[0].Mensaje);
            Assert.Contains("campo no puede superar los 150", preview.Filas[1].Mensaje);
            Assert.Contains("lote no puede superar los 150", preview.Filas[1].Mensaje);
            Assert.Contains("ubicación no puede superar los 250", preview.Filas[1].Mensaje);
            Assert.Contains("superficie no es un número válido", preview.Filas[2].Mensaje);
            Assert.Contains("latitud no es un número válido", preview.Filas[2].Mensaje);
            Assert.Contains("longitud no es un número válido", preview.Filas[2].Mensaje);
            Assert.Contains("superficie debe ser mayor a 0", preview.Filas[3].Mensaje);
            Assert.Contains("superficie debe ser mayor a 0", preview.Filas[4].Mensaje);
            Assert.Contains("superficie debe ser mayor a 0", preview.Filas[5].Mensaje);
            Assert.Contains("superficie supera el máximo", preview.Filas[6].Mensaje);
            Assert.Contains("Latitud y longitud deben informarse juntas", preview.Filas[7].Mensaje);
            Assert.Contains("Latitud y longitud deben informarse juntas", preview.Filas[8].Mensaje);
            Assert.Contains("latitud debe estar entre -90 y 90", preview.Filas[9].Mensaje);
            Assert.Contains("longitud debe estar entre -180 y 180", preview.Filas[9].Mensaje);
            Assert.Contains("latitud debe estar entre -90 y 90", preview.Filas[10].Mensaje);
            Assert.Contains("longitud debe estar entre -180 y 180", preview.Filas[10].Mensaje);

            Assert.Equal("Valida", preview.Filas[11].Estado);
            Assert.Equal(1234.56m, preview.Filas[11].SuperficieHectareas);
            Assert.Equal("Valida", preview.Filas[12].Estado);
            Assert.Equal(1234.56m, preview.Filas[12].SuperficieHectareas);
            Assert.Equal("Valida", preview.Filas[13].Estado);
            Assert.Equal(1234567m, preview.Filas[13].SuperficieHectareas);
            Assert.Contains("superficie no es un número válido", preview.Filas[14].Mensaje);
            Assert.Contains("superficie debe ser mayor a 0", preview.Filas[15].Mensaje);
            Assert.Equal("Valida", preview.Filas[16].Estado);
            Assert.Equal(12.35m, preview.Filas[16].SuperficieHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_ComaComoMilesYFilaCorta_DevuelveErrorSuperficie()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo 1,Lote 1,\"1,2,3\",-34,-58\n" +
                      "Campo 2";

            var result = await servicio.PrevisualizarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Contains("superficie no es un número válido", result.Data!.Filas[0].Mensaje);
            Assert.Equal("Campo 2", result.Data.Filas[1].CampoNombre);
            Assert.Equal("Error", result.Data.Filas[1].Estado);
            Assert.Contains("latitud y longitud", result.Data.Filas[1].Mensaje);
        }

        // ============================================================
        // Vista previa contra datos existentes / duplicados
        // ============================================================

        [Fact]
        public async Task PrevisualizarAsync_DuplicadosEnArchivoYExistentes_DebeMarcarOmitidasYErrores()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Norte"));
            await AddTestDataAsync(CrearLote(11, 1, 10, 1, "Lote 1"));
            await AddTestDataAsync(CrearLote(12, 1, 10, 1, "Lote 2"));
            await AddTestDataAsync(CrearCampo(13, 1, "Campo Otro"));
            await AddTestDataAsync(CrearCampo(20, 2, "Campo Ajeno"));
            await AddTestDataAsync(CrearLote(21, 2, 20, 2, "Lote 1"));

            var servicio = CrearServicio();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Norte,Lote 1,10,,\n" +
                      "Campo Norte,Lote Nuevo,5,,\n" +
                      "Campo Norte,,10,,\n" +
                      "Campo Otro,Lote 9,2,,\n" +
                      "Campo Ajeno,Lote 1,3,-34,-58\n" +
                      "Campo Nuevo,,4,-34,-58\n" +
                      "Campo Nuevo,,5,-34,-58\n" +
                      "Campo Nuevo,Lote A,1,-34,-58\n" +
                      "Campo Nuevo,Lote A,2,-34,-58\n" +
                      "campo norte,lote 1,3,,\n";

            var result = await servicio.PrevisualizarAsync("duplicados.csv", Utf8(csv));

            Assert.True(result.Success);
            var preview = result.Data!;
            Assert.Equal(10, preview.TotalFilas);
            Assert.Equal("Omitida", preview.Filas[0].Estado);
            Assert.Contains("lote ya existe", preview.Filas[0].Mensaje);
            Assert.Equal("Valida", preview.Filas[1].Estado);
            Assert.Contains("campo existente", preview.Filas[1].Mensaje);
            Assert.Equal("Omitida", preview.Filas[2].Estado);
            Assert.Contains("campo ya existe", preview.Filas[2].Mensaje);
            Assert.Equal("Valida", preview.Filas[3].Estado);
            Assert.Equal("Valida", preview.Filas[4].Estado);
            Assert.Contains("campo y el lote", preview.Filas[4].Mensaje);
            Assert.Equal("Valida", preview.Filas[5].Estado);
            Assert.Contains("Se creará el campo", preview.Filas[5].Mensaje);
            Assert.Equal("Error", preview.Filas[6].Estado);
            Assert.Contains("campo está repetido en el archivo", preview.Filas[6].Mensaje);
            Assert.Equal("Valida", preview.Filas[7].Estado);
            Assert.Equal("Error", preview.Filas[8].Estado);
            Assert.Contains("lote está repetido en el archivo", preview.Filas[8].Mensaje);
            Assert.Equal("Error", preview.Filas[9].Estado);

            Assert.Equal(5, preview.FilasValidas);
            Assert.Equal(2, preview.FilasOmitidas);
            Assert.Equal(3, preview.FilasConError);

            // La vista previa no debe persistir nada.
            DbContext.ChangeTracker.Clear();
            Assert.Equal(2, await DbContext.Campos.AsNoTracking().CountAsync());
            Assert.Equal(2, await DbContext.Lotes.AsNoTracking().CountAsync());
        }

        // ============================================================
        // Confirmación
        // ============================================================

        [Fact]
        public async Task ConfirmarAsync_Csv_CreaCamposLotesYRespetaLicenciaCampania()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Existente"));
            await AddTestDataAsync(CrearLote(11, 1, 10, 1, "Lote Existente"));

            var servicio = CrearServicio();
            var csv = "Campo;Lote;Superficie (Ha);Latitud;Longitud;Ubicacion\n" +
                      "Campo Existente;Lote Nuevo;12,345;-34,6;-58,4;Ruta 1\n" +
                      "Campo Nuevo;Lote A;5,5;-34,5;-58,4;\n" +
                      "Campo Nuevo;Lote B;6;;;\n" +
                      "Campo Solo;;50;10;20;Ubic\n" +
                      "Campo Nuevo;;70;;;\n" +
                      "Campo Existente;;\n" +
                      ";Lote sin campo;5;;;\n";

            var result = await servicio.ConfirmarAsync("importar.csv", Utf8(csv));

            Assert.True(result.Success);
            var resumen = result.Data!;
            Assert.Equal("CSV", resumen.Formato);
            Assert.Equal(7, resumen.TotalFilas);
            Assert.Equal(2, resumen.CamposCreados);
            Assert.Equal(3, resumen.LotesCreados);
            Assert.Equal(2, resumen.Omitidos);
            Assert.Equal(1, resumen.Errores);

            Assert.Equal("Creada", resumen.Filas[0].Estado);
            Assert.Equal(10, resumen.Filas[0].CampoId);
            Assert.NotNull(resumen.Filas[0].LoteId);
            Assert.Equal(12.35m, resumen.Filas[0].SuperficieHectareas);
            Assert.Equal("Lote creado.", resumen.Filas[0].Mensaje);

            Assert.Equal("Creada", resumen.Filas[1].Estado);
            Assert.NotNull(resumen.Filas[1].CampoId);
            Assert.NotNull(resumen.Filas[1].LoteId);
            Assert.Equal("Lote creado.", resumen.Filas[1].Mensaje);

            Assert.Equal("Creada", resumen.Filas[2].Estado);
            Assert.Equal(resumen.Filas[1].CampoId, resumen.Filas[2].CampoId);

            Assert.Equal("Creada", resumen.Filas[3].Estado);
            Assert.Equal("Campo creado.", resumen.Filas[3].Mensaje);

            Assert.Equal("Omitida", resumen.Filas[4].Estado);
            Assert.Contains("ya fue creado en esta importación", resumen.Filas[4].Mensaje);
            Assert.Equal("Omitida", resumen.Filas[5].Estado);
            Assert.Equal("Error", resumen.Filas[6].Estado);

            DbContext.ChangeTracker.Clear();
            var campos = await DbContext.Campos.AsNoTracking().ToListAsync();
            var lotes = await DbContext.Lotes.AsNoTracking().ToListAsync();

            Assert.Equal(3, campos.Count);
            var campoNuevo = Assert.Single(campos, c => c.Nombre == "Campo Nuevo");
            Assert.Equal(1, campoNuevo.IdLicencia);
            Assert.Null(campoNuevo.SuperficieHectareas);
            Assert.Equal(-34.5, campoNuevo.Latitud);
            Assert.Equal(-58.4, campoNuevo.Longitud);
            Assert.Null(campoNuevo.CoordenadasPoligono);
            Assert.NotNull(campoNuevo.RegistrationDate);
            Assert.Equal("testuser", campoNuevo.RegistrationUser);
            Assert.Null(campoNuevo.ModificationDate);

            var campoSolo = Assert.Single(campos, c => c.Nombre == "Campo Solo");
            Assert.Equal(1, campoSolo.IdLicencia);
            Assert.Equal(50m, campoSolo.SuperficieHectareas);
            Assert.Equal(10, campoSolo.Latitud);
            Assert.Equal(20, campoSolo.Longitud);
            Assert.Equal("Ubic", campoSolo.Ubicacion);
            Assert.Null(campoSolo.CoordenadasPoligono);

            Assert.Equal(4, lotes.Count);
            var loteNuevo = Assert.Single(lotes, l => l.Nombre == "Lote Nuevo");
            Assert.Equal(1, loteNuevo.IdLicencia);
            Assert.Equal(1, loteNuevo.IdCampania);
            Assert.Equal(10, loteNuevo.IdCampo);
            Assert.Equal(12.35m, loteNuevo.SuperficieHectareas);
            Assert.NotNull(loteNuevo.RegistrationDate);
            Assert.Equal("testuser", loteNuevo.RegistrationUser);

            var loteA = Assert.Single(lotes, l => l.Nombre == "Lote A");
            Assert.Equal(1, loteA.IdCampania);
            Assert.Equal(campoNuevo.Id, loteA.IdCampo);
            Assert.Equal(campoNuevo.IdLicencia, loteA.IdLicencia);

            Assert.DoesNotContain(lotes, l => l.Nombre == "Lote sin campo");
        }

        [Fact]
        public async Task ConfirmarAsync_SinLicenciaOSinCampania_DevuelveError()
        {
            var csv = "Campo,Lote\nCampo A,Lote 1";

            var sinLicencia = CrearServicio(user: MockUser(null, 1).Object);
            var r1 = await sinLicencia.ConfirmarAsync("x.csv", Utf8(csv));
            Assert.False(r1.Success);
            Assert.Equal("NO_LICENSE", r1.ErrorCode);
            var p1 = await sinLicencia.PrevisualizarAsync("x.csv", Utf8(csv));
            Assert.False(p1.Success);
            Assert.Equal("NO_LICENSE", p1.ErrorCode);

            var sinCampania = CrearServicio(user: MockUser(1, null).Object);
            var r2 = await sinCampania.ConfirmarAsync("x.csv", Utf8(csv));
            Assert.False(r2.Success);
            Assert.Equal("NO_CAMPAIGN", r2.ErrorCode);
            var p2 = await sinCampania.PrevisualizarAsync("x.csv", Utf8(csv));
            Assert.False(p2.Success);
            Assert.Equal("NO_CAMPAIGN", p2.ErrorCode);

            var campaniaInexistente = CrearServicio(user: MockUser(1, 1).Object);
            var r3 = await campaniaInexistente.ConfirmarAsync("x.csv", Utf8(csv));
            Assert.False(r3.Success);
            Assert.Equal("NO_CAMPAIGN", r3.ErrorCode);
            Assert.Contains("no existe", r3.ErrorMessage);

            await SeedCampaniaAsync(2, 2, "Campaña ajena");
            var campaniaAjena = CrearServicio(user: MockUser(1, 2).Object);
            var r4 = await campaniaAjena.PrevisualizarAsync("x.csv", Utf8(csv));
            Assert.False(r4.Success);
            Assert.Equal("NO_CAMPAIGN", r4.ErrorCode);
            var r5 = await campaniaAjena.ConfirmarAsync("x.csv", Utf8(csv));
            Assert.False(r5.Success);
            Assert.Equal("NO_CAMPAIGN", r5.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.IgnoreQueryFilters().CountAsync());
            Assert.Equal(0, await DbContext.Lotes.IgnoreQueryFilters().CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_CampoConMismoNombreEnOtraLicencia_CreaCampoPropio()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(20, 2, "Campo Compartido"));

            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Compartido,Lote Nuevo,5,-34,-58\n";

            var result = await CrearServicio().ConfirmarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.CamposCreados);
            Assert.Equal(1, result.Data.LotesCreados);

            DbContext.ChangeTracker.Clear();
            var campos = await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().ToListAsync();
            Assert.Equal(2, campos.Count);
            var propio = Assert.Single(campos, c => c.IdLicencia == 1);
            Assert.Equal("Campo Compartido", propio.Nombre);
            var ajeno = Assert.Single(campos, c => c.IdLicencia == 2);
            Assert.Equal(20, ajeno.Id);
        }

        [Fact]
        public async Task PrevisualizarAsync_FormatoNoSoportadoLimitesYConfiguracion()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var pdf = await servicio.PrevisualizarAsync("archivo.pdf", Utf8("hola"));
            Assert.False(pdf.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", pdf.ErrorCode);

            var sinNombre = await servicio.PrevisualizarAsync(null!, Utf8("hola"));
            Assert.False(sinNombre.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", sinNombre.ErrorCode);

            var mayusculas = await servicio.PrevisualizarAsync("CAMPOS.CSV", Utf8("Campo,Lote\nCampo A,Lote 1"));
            Assert.True(mayusculas.Success);

            var configBytes = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024",
                ["Importacion:MaxFilas"] = "2"
            });
            var limitado = CrearServicio(config: configBytes);
            Assert.Equal(1024, limitado.MaxBytes);
            Assert.Equal(2, limitado.MaxFilas);

            var grande = await limitado.PrevisualizarAsync("x.csv", new byte[1025]);
            Assert.False(grande.Success);
            Assert.Equal("LIMITE_EXCEDIDO", grande.ErrorCode);

            var tresFilas = await limitado.PrevisualizarAsync(
                "x.csv",
                Utf8("Campo,Lote\nCampo A,Lote 1\nCampo B,Lote 2\nCampo C,Lote 3"));
            Assert.False(tresFilas.Success);
            Assert.Equal("LIMITE_FILAS", tresFilas.ErrorCode);
        }

        [Theory]
        [InlineData(null, null, ImportacionService.MaxBytesPorDefecto, ImportacionService.MaxFilasPorDefecto)]
        [InlineData("abc", "xyz", ImportacionService.MaxBytesPorDefecto, ImportacionService.MaxFilasPorDefecto)]
        [InlineData("1000", "0", ImportacionService.MaxBytesPorDefecto, ImportacionService.MaxFilasPorDefecto)]
        [InlineData("10485761", "5001", ImportacionService.MaxBytesPorDefecto, ImportacionService.MaxFilasPorDefecto)]
        [InlineData("2048", "10", 2048, 10)]
        public async Task Constructor_LeeLimitesConfiguradosConFallback(
            string? maxBytes, string? maxFilas, int bytesEsperados, int filasEsperadas)
        {
            await Task.CompletedTask;
            var valores = new Dictionary<string, string?>();
            if (maxBytes != null)
                valores["Importacion:MaxBytes"] = maxBytes;
            if (maxFilas != null)
                valores["Importacion:MaxFilas"] = maxFilas;

            var servicio = CrearServicio(config: CrearConfig(valores));

            Assert.Equal(bytesEsperados, servicio.MaxBytes);
            Assert.Equal(filasEsperadas, servicio.MaxFilas);
        }

        [Fact]
        public async Task ConfirmarAsync_ErroresDeServiciosYManejoPorFila()
        {
            await SeedCampaniaAsync();
            var campoMock = new Mock<ICampoService>();
            var loteMock = new Mock<ILoteService>();
            var siguienteCampoId = 500;

            campoMock
                .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync((Campo c) =>
                {
                    if (c.Nombre == "Campo Fallido")
                        return OperationResult<Campo>.Failure("Campo inválido", "VALIDATION_ERROR");
                    siguienteCampoId++;
                    c.Id = siguienteCampoId;
                    return OperationResult<Campo>.SuccessResult(c);
                });

            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync((Lote l) =>
                {
                    if (l.Nombre == "Lote Fallido")
                        return OperationResult<Lote>.Failure("Lote inválido", "VALIDATION_ERROR");
                    l.Id = 700;
                    return OperationResult<Lote>.SuccessResult(l);
                });

            var servicio = CrearServicio(campo: campoMock.Object, lote: loteMock.Object);
            var csv = "Campo,Lote,Latitud,Longitud\n" +
                      "Campo Fallido,Lote 1,-34,-58\n" +
                      "Campo OK,Lote Fallido,-34,-58\n" +
                      "Campo OK,Lote OK,-34,-58\n";

            var result = await servicio.ConfirmarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success);
            var resumen = result.Data!;
            Assert.Equal(1, resumen.CamposCreados);
            Assert.Equal(1, resumen.LotesCreados);
            Assert.Equal(2, resumen.Errores);
            Assert.Equal("Error", resumen.Filas[0].Estado);
            Assert.Equal("Campo inválido", resumen.Filas[0].Mensaje);
            Assert.Null(resumen.Filas[0].CampoId);
            Assert.Equal("Error", resumen.Filas[1].Estado);
            Assert.Equal("Lote inválido", resumen.Filas[1].Mensaje);
            Assert.Null(resumen.Filas[1].CampoId);
            Assert.Equal("Creada", resumen.Filas[2].Estado);
            Assert.Equal(700, resumen.Filas[2].LoteId);
        }

        [Fact]
        public async Task ConfirmarAsync_ExcepcionInesperadaDeServicio_AbortaImportacionYDevuelveDatabaseError()
        {
            await SeedCampaniaAsync();
            var loteMock = new Mock<ILoteService>();
            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ThrowsAsync(new InvalidOperationException("boom lote"));
            var servicio = CrearServicio(lote: loteMock.Object);
            var csv = "Campo,Lote,Latitud,Longitud\nCampo Excepcion,Lote 1,-34,-58\n";

            var result = await servicio.ConfirmarAsync("x.csv", Utf8(csv));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Excepcion"));
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
            Assert.Equal(0, ImportacionService.ReferenciasConfirmacion("1:1"));
        }

        [Fact]
        public async Task PrevisualizarYConfirmar_ConErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork
                .Setup(u => u.Repository<Campania>())
                .Throws(new InvalidOperationException("boom db"));

            var servicio = CrearServicio(unitOfWork: unitOfWork.Object);

            var preview = await servicio.PrevisualizarAsync("x.csv", Utf8("Campo,Lote\nA,B"));
            Assert.False(preview.Success);
            Assert.Equal("DATABASE_ERROR", preview.ErrorCode);
            Assert.Equal("No se pudo analizar el archivo.", preview.ErrorMessage);

            var confirm = await servicio.ConfirmarAsync("x.csv", Utf8("Campo,Lote\nA,B"));
            Assert.False(confirm.Success);
            Assert.Equal("DATABASE_ERROR", confirm.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", confirm.ErrorMessage);
        }

        // ============================================================
        // KML
        // ============================================================

        private const string KmlValido =
        """
        <kml xmlns="http://www.opengis.net/kml/2.2">
          <Document>
            <name>Campo Documento</name>
            <Placemark>
              <name>Lote Norte</name>
              <Polygon>
                <outerBoundaryIs><LinearRing><coordinates>
                  -58.4,-34.6,0 -58.3,-34.6,0 -58.3,-34.5,0 -58.4,-34.5,0 -58.4,-34.6,0
                </coordinates></LinearRing></outerBoundaryIs>
              </Polygon>
            </Placemark>
            <Placemark>
              <name>Lote Sur</name>
              <Polygon>
                <outerBoundaryIs><LinearRing><coordinates>-58.5,-34.7 -58.4,-34.7 -58.4,-34.6</coordinates></LinearRing></outerBoundaryIs>
              </Polygon>
            </Placemark>
          </Document>
        </kml>
        """;

        private const string KmlSinDocumento =
        """
        <kml>
          <Placemark>
            <name>Lote Único</name>
            <Polygon>
              <outerBoundaryIs><LinearRing><coordinates>0,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs>
            </Polygon>
          </Placemark>
        </kml>
        """;

        [Fact]
        public async Task PrevisualizarAsync_KmlValido_DebeParsearPoligonosYArea()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.PrevisualizarAsync("lotes.kml", Utf8(KmlValido));

            Assert.True(result.Success);
            var preview = result.Data!;
            Assert.Equal("KML", preview.Formato);
            Assert.Equal(2, preview.TotalFilas);
            Assert.Equal(2, preview.FilasValidas);
            var primera = preview.Filas[0];
            Assert.Equal("Campo Documento", primera.CampoNombre);
            Assert.Equal("Lote Norte", primera.LoteNombre);
            Assert.True(primera.TienePoligono);
            Assert.NotNull(primera.SuperficieHectareas);
            Assert.True(primera.SuperficieHectareas > 1000m);
            Assert.Equal("Valida", primera.Estado);
            Assert.Equal("Se creará el campo y el lote.", primera.Mensaje);
            Assert.Equal(-34.55, primera.Latitud!.Value, 3);
            Assert.Equal(-58.35, primera.Longitud!.Value, 3);

            var conDefault = await servicio.PrevisualizarAsync("lotes.kml", Utf8(KmlValido), "Campo Default");
            Assert.True(conDefault.Success);
            Assert.Equal("Campo Default", conDefault.Data!.Filas[0].CampoNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_KmlSinDocumento_UsaCampoPorDefectoOErrorSiFalta()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var sinDefault = await servicio.PrevisualizarAsync("lotes.kml", Utf8(KmlSinDocumento));
            Assert.True(sinDefault.Success);
            Assert.Contains("nombre del campo es obligatorio", sinDefault.Data!.Filas[0].Mensaje);

            var conDefaultKml = await servicio.PrevisualizarAsync("lotes.kml", Utf8(KmlSinDocumento), "Campo Default");
            Assert.True(conDefaultKml.Success);
            Assert.Equal("Campo Default", conDefaultKml.Data!.Filas[0].CampoNombre);
            Assert.Equal("Valida", conDefaultKml.Data.Filas[0].Estado);

            const string kmlDocumentoSinNombre =
                "<kml><Document><Style/></Document><Placemark><name>Lote Doc</name>" +
                "<Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0,1 1,1</coordinates>" +
                "</LinearRing></outerBoundaryIs></Polygon></Placemark></kml>";
            var docSinNombre = await servicio.PrevisualizarAsync(
                "lotes.kml", Utf8(kmlDocumentoSinNombre), "Campo Default");
            Assert.True(docSinNombre.Success);
            Assert.Equal("Campo Default", docSinNombre.Data!.Filas[0].CampoNombre);
            Assert.Equal("Valida", docSinNombre.Data.Filas[0].Estado);
        }

        [Fact]
        public async Task PrevisualizarAsync_KmlConPlacemarksInvalidos_ManejaErroresYLimites()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var malXml = await servicio.PrevisualizarAsync("x.kml", Utf8("<kml><Placemark>"));
            Assert.False(malXml.Success);
            Assert.Equal("FORMATO_INVALIDO", malXml.ErrorCode);

            var vacio = await servicio.PrevisualizarAsync("x.kml", Utf8("<kml><Document><name>Doc</name></Document></kml>"));
            Assert.False(vacio.Success);
            Assert.Equal("ARCHIVO_VACIO", vacio.ErrorCode);

            var kmlErrores =
            """
            <kml>
              <Document><name>  </name></Document>
              <Placemark><Polygon/></Placemark>
              <Placemark>
                <name>Sin polígono</name>
              </Placemark>
              <Placemark>
                <name>Sin coordenadas</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>   </coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Sin outer</name>
                <Polygon><LinearRing><coordinates>0,0 0,1 1,1</coordinates></LinearRing></Polygon>
              </Placemark>
              <Placemark>
                <name>Outer sin coordinates</name>
                <Polygon><outerBoundaryIs></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Token malo</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Numero malo</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,abc 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>NaN</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>NaN,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Infinito</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>Infinity,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Lon menor</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>-181,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Lon mayor</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>181,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Lat menor</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,-91 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Lat mayor</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,91 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Un punto</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Colineal</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0,1 0,2</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Mismo lon distinta lat</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 1,1 0,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
              <Placemark>
                <name>Chico</name>
                <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0.000001,0 0,0.000001</coordinates></LinearRing></outerBoundaryIs></Polygon>
              </Placemark>
            </kml>
            """;

            var errores = await servicio.PrevisualizarAsync("errores.kml", Utf8(kmlErrores), "Campo KML");
            Assert.True(errores.Success);
            var filas = errores.Data!.Filas;
            Assert.Equal(17, filas.Count);
            Assert.All(filas.Take(15), f => Assert.Equal("Error", f.Estado));
            Assert.Contains("nombre del lote es obligatorio", filas[0].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[0].Mensaje);
            Assert.Contains("no tiene un polígono", filas[1].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[2].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[3].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[4].Mensaje);
            Assert.Contains("no son válidas", filas[5].Mensaje);
            Assert.Contains("no son válidas", filas[6].Mensaje);
            Assert.Contains("no son válidas", filas[7].Mensaje);
            Assert.Contains("no son válidas", filas[8].Mensaje);
            Assert.Contains("fuera de rango", filas[9].Mensaje);
            Assert.Contains("fuera de rango", filas[10].Mensaje);
            Assert.Contains("fuera de rango", filas[11].Mensaje);
            Assert.Contains("fuera de rango", filas[12].Mensaje);
            Assert.Contains("al menos 3 puntos", filas[13].Mensaje);
            Assert.Contains("superficie válida", filas[14].Mensaje);
            Assert.Equal("Valida", filas[15].Estado);
            Assert.Contains("superficie válida", filas[16].Mensaje);

            var limite = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxFilas"] = "1"
            }));
            var exceso = await limite.PrevisualizarAsync("lotes.kml", Utf8(KmlValido));
            Assert.False(exceso.Success);
            Assert.Equal("LIMITE_FILAS", exceso.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarAsync_Kml_CreaLoteYGeometriaCompatible()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.ConfirmarAsync("lotes.kml", Utf8(KmlValido));

            Assert.True(result.Success);
            var resumen = result.Data!;
            Assert.Equal(1, resumen.CamposCreados);
            Assert.Equal(2, resumen.LotesCreados);
            Assert.Equal(0, resumen.Errores);
            Assert.All(resumen.Filas, f =>
            {
                Assert.Equal("Creada", f.Estado);
                Assert.True(f.TienePoligono);
                Assert.Equal("Lote creado con geometría.", f.Mensaje);
            });

            DbContext.ChangeTracker.Clear();
            var geometrias = await DbContext.LotesGeometria.AsNoTracking().ToListAsync();
            Assert.Equal(2, geometrias.Count);

            var geometria = geometrias[0];
            Assert.Equal(1, geometria.IdLicencia);
            Assert.True(geometria.IdLote > 0);
            Assert.Contains("\"type\":\"Polygon\"", geometria.GeometriaOriginal);
            Assert.Equal(geometria.GeometriaOriginal, geometria.GeometriaSimplificada);
            Assert.NotNull(geometria.AreaHa);
            Assert.True(geometria.AreaHa > 0);
            Assert.NotEqual(0, geometria.CentroLat);
            Assert.NotEqual(0, geometria.CentroLng);
            Assert.Contains("minLat", geometria.BoundsJson);
            Assert.Contains("maxLon", geometria.BoundsJson);
            Assert.True(geometria.FechaCalculo > new DateTime(2000, 1, 1));

            var lote = await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == geometria.IdLote);
            Assert.Equal(1, lote.IdLicencia);
            Assert.Equal(1, lote.IdCampania);
            Assert.Equal(Math.Round(geometria.AreaHa!.Value, 2, MidpointRounding.AwayFromZero), lote.SuperficieHectareas);

            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == lote.IdCampo);
            Assert.Equal(-34.55, campo.Latitud!.Value, 6);
            Assert.Equal(-58.35, campo.Longitud!.Value, 6);
            Assert.False(string.IsNullOrWhiteSpace(campo.CoordenadasPoligono));
            using var poligonoCampo = JsonDocument.Parse(campo.CoordenadasPoligono!);
            Assert.Equal(JsonValueKind.Array, poligonoCampo.RootElement.ValueKind);
            Assert.Equal(4, poligonoCampo.RootElement.GetArrayLength());
            Assert.Equal(-34.6, poligonoCampo.RootElement[0].GetProperty("lat").GetDouble(), 6);
            Assert.Equal(-58.4, poligonoCampo.RootElement[0].GetProperty("lng").GetDouble(), 6);
        }

        // ============================================================
        // GeoJSON
        // ============================================================

        private const string GeoJsonValido =
        """
        {
          "type": "FeatureCollection",
          "name": "Campo Geo",
          "features": [
            {
              "type": "Feature",
              "properties": {
                "Nombre": "Lote Geo 1",
                "Campo": "Campo Geo",
                "superficie": "12,5",
                "ubicacion": "Ruta 1"
              },
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[-58.4,-34.6],[-58.3,-34.6],[-58.3,-34.5],[-58.4,-34.5],[-58.4,-34.6]]]
              }
            },
            {
              "type": "Feature",
              "properties": {
                "name": "Lote Geo 2",
                "superficie": 7
              },
              "geometry": {
                "type": "MultiPolygon",
                "coordinates": [[[[-58.5,-34.7],[-58.4,-34.7],[-58.4,-34.6]]]]
              }
            },
            {
              "type": "Feature",
              "properties": {
                "nombre": "Lote Geo 3"
              },
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[-58.2,-34.2],[-58.1,-34.2],[-58.1,-34.1]]]
              }
            }
          ]
        }
        """;

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonValido_DebeParsearPropiedadesYGeometrias()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.PrevisualizarAsync("lotes.geojson", Utf8(GeoJsonValido));

            Assert.True(result.Success);
            var preview = result.Data!;
            Assert.Equal("GeoJSON", preview.Formato);
            Assert.Equal(3, preview.TotalFilas);
            Assert.Equal(3, preview.FilasValidas);

            Assert.Equal("Campo Geo", preview.Filas[0].CampoNombre);
            Assert.Equal("Lote Geo 1", preview.Filas[0].LoteNombre);
            Assert.Equal(12.5m, preview.Filas[0].SuperficieHectareas);
            Assert.Equal("Ruta 1", preview.Filas[0].Ubicacion);
            Assert.True(preview.Filas[0].TienePoligono);
            Assert.Equal(-34.55, preview.Filas[0].Latitud!.Value, 3);
            Assert.Equal(-58.35, preview.Filas[0].Longitud!.Value, 3);

            Assert.Equal("Campo Geo", preview.Filas[1].CampoNombre);
            Assert.Equal("Lote Geo 2", preview.Filas[1].LoteNombre);
            Assert.Equal(7m, preview.Filas[1].SuperficieHectareas);
            Assert.True(preview.Filas[1].TienePoligono);

            Assert.Equal("Campo Geo", preview.Filas[2].CampoNombre);
            Assert.Equal("Lote Geo 3", preview.Filas[2].LoteNombre);
            Assert.NotNull(preview.Filas[2].SuperficieHectareas);
            Assert.True(preview.Filas[2].SuperficieHectareas > 0);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonFeatureIndividualYNombre_UsaCampoArchivo()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var feature = """
            {
              "type": "Feature",
              "name": "Campo Root",
              "properties": { "nombre": "Lote Root" },
              "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] }
            }
            """;

            var result = await servicio.PrevisualizarAsync("lote.json", Utf8(feature));

            Assert.True(result.Success);
            var fila = Assert.Single(result.Data!.Filas);
            Assert.Equal("Campo Root", fila.CampoNombre);
            Assert.Equal("Lote Root", fila.LoteNombre);
            Assert.True(fila.TienePoligono);

            var sinNombreRaiz = await servicio.PrevisualizarAsync(
                "lote.json",
                Utf8(feature.Replace("\"name\": \"Campo Root\",", "\"name\": 123,")),
                "Campo Default");
            Assert.True(sinNombreRaiz.Success);
            Assert.Equal("Campo Default", sinNombreRaiz.Data!.Filas[0].CampoNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonErroresDeEstructura_DevuelveFormatoInvalido()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var jsonInvalido = await servicio.PrevisualizarAsync("x.geojson", Utf8("{"));
            Assert.False(jsonInvalido.Success);
            Assert.Equal("FORMATO_INVALIDO", jsonInvalido.ErrorCode);

            var raizArray = await servicio.PrevisualizarAsync("x.geojson", Utf8("[]"));
            Assert.False(raizArray.Success);
            Assert.Equal("FORMATO_INVALIDO", raizArray.ErrorCode);

            var sinTipo = await servicio.PrevisualizarAsync("x.geojson", Utf8("{\"features\":[]}"));
            Assert.False(sinTipo.Success);
            Assert.Equal("FORMATO_INVALIDO", sinTipo.ErrorCode);

            var tipoDesconocido = await servicio.PrevisualizarAsync("x.geojson", Utf8("{\"type\":\"Point\"}"));
            Assert.False(tipoDesconocido.Success);
            Assert.Equal("FORMATO_INVALIDO", tipoDesconocido.ErrorCode);

            var fcSinFeatures = await servicio.PrevisualizarAsync("x.geojson", Utf8("{\"type\":\"FeatureCollection\"}"));
            Assert.False(fcSinFeatures.Success);
            Assert.Equal("FORMATO_INVALIDO", fcSinFeatures.ErrorCode);

            var fcFeaturesNoArray = await servicio.PrevisualizarAsync("x.geojson", Utf8("{\"type\":\"FeatureCollection\",\"features\":{}}"));
            Assert.False(fcFeaturesNoArray.Success);
            Assert.Equal("FORMATO_INVALIDO", fcFeaturesNoArray.ErrorCode);

            var fcVacio = await servicio.PrevisualizarAsync("x.geojson", Utf8("{\"type\":\"FeatureCollection\",\"features\":[]}"));
            Assert.False(fcVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", fcVacio.ErrorCode);

            var limite = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxFilas"] = "1"
            }));
            var exceso = await limite.PrevisualizarAsync("lotes.geojson", Utf8(GeoJsonValido));
            Assert.False(exceso.Success);
            Assert.Equal("LIMITE_FILAS", exceso.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonErroresPorFeature_ManejaErroresPorFila()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

        var geojson = """
            {
              "type": "FeatureCollection",
              "features": [
                1,
                { "type": "Feature" },
                { "type": "Feature", "properties": { "nombre": 12 } },
                { "type": "Feature", "properties": { "nombre": "Sin geometria" } },
                { "type": "Feature", "properties": { "nombre": "Point" }, "geometry": { "type": "Point", "coordinates": [0,0] } },
                { "type": "Feature", "properties": { "nombre": "Sin coordinates" }, "geometry": { "type": "Polygon" } },
                { "type": "Feature", "properties": { "nombre": "Coords no array" }, "geometry": { "type": "Polygon", "coordinates": {} } },
                { "type": "Feature", "properties": { "nombre": "Coords vacias" }, "geometry": { "type": "Polygon", "coordinates": [] } },
                { "type": "Feature", "properties": { "nombre": "Anillo no array" }, "geometry": { "type": "Polygon", "coordinates": [{}] } },
                { "type": "Feature", "properties": { "nombre": "Multi malo" }, "geometry": { "type": "MultiPolygon", "coordinates": [{}] } },
                { "type": "Feature", "properties": { "nombre": "Multi vacio" }, "geometry": { "type": "MultiPolygon", "coordinates": [[]] } },
                { "type": "Feature", "properties": { "nombre": "Multi anillo malo" }, "geometry": { "type": "MultiPolygon", "coordinates": [[{}]] } },
                { "type": "Feature", "properties": { "nombre": "Punto no array" }, "geometry": { "type": "Polygon", "coordinates": [[1]] } },
                { "type": "Feature", "properties": { "nombre": "Punto corto" }, "geometry": { "type": "Polygon", "coordinates": [[[1]]] } },
                { "type": "Feature", "properties": { "nombre": "Punto no numero" }, "geometry": { "type": "Polygon", "coordinates": [[["a",1],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Punto overflow" }, "geometry": { "type": "Polygon", "coordinates": [[[1e400,1],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Lon menor" }, "geometry": { "type": "Polygon", "coordinates": [[[-181,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Lon mayor" }, "geometry": { "type": "Polygon", "coordinates": [[[181,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Lat menor" }, "geometry": { "type": "Polygon", "coordinates": [[[0,-91],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Lat mayor" }, "geometry": { "type": "Polygon", "coordinates": [[[0,91],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Dos puntos" }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Colineal" }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[0,2]]] } },
                { "type": "Feature", "properties": { "nombre": "Superficie invalida", "superficie": "   " }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Superficie overflow", "superficie": 1e100 }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Superficie bool", "superficie": true }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": "no objeto", "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } }
              ]
            }
            """;

            var result = await servicio.PrevisualizarAsync("errores.geojson", Utf8(geojson));

            Assert.True(result.Success);
            var filas = result.Data!.Filas;
            Assert.Equal(26, filas.Count);
            Assert.All(filas, f => Assert.Equal("Error", f.Estado));
            Assert.Contains("Feature válido", filas[0].Mensaje);
            Assert.Contains("nombre del lote es obligatorio", filas[1].Mensaje);
            Assert.Contains("no tiene un polígono", filas[1].Mensaje);
            Assert.Contains("nombre del lote es obligatorio", filas[2].Mensaje);
            Assert.Contains("no tiene un polígono", filas[3].Mensaje);
            Assert.Contains("no es un polígono", filas[4].Mensaje);
            Assert.Contains("no son válidas", filas[5].Mensaje);
            Assert.Contains("no son válidas", filas[6].Mensaje);
            Assert.Contains("no son válidas", filas[7].Mensaje);
            Assert.Contains("no son válidas", filas[8].Mensaje);
            Assert.Contains("no son válidas", filas[9].Mensaje);
            Assert.Contains("no son válidas", filas[10].Mensaje);
            Assert.Contains("no son válidas", filas[11].Mensaje);
            Assert.Contains("no son válidas", filas[12].Mensaje);
            Assert.Contains("no son válidas", filas[13].Mensaje);
            Assert.Contains("no son válidas", filas[14].Mensaje);
            Assert.Contains("no son válidas", filas[15].Mensaje);
            Assert.Contains("fuera de rango", filas[16].Mensaje);
            Assert.Contains("fuera de rango", filas[17].Mensaje);
            Assert.Contains("fuera de rango", filas[18].Mensaje);
            Assert.Contains("fuera de rango", filas[19].Mensaje);
            Assert.Contains("al menos 3 puntos", filas[20].Mensaje);
            Assert.Contains("superficie válida", filas[21].Mensaje);
            Assert.Contains("superficie no es un número válido", filas[22].Mensaje);
            Assert.Contains("superficie no es un número válido", filas[23].Mensaje);
            Assert.Contains("superficie no es un número válido", filas[24].Mensaje);
            Assert.Contains("nombre del lote es obligatorio", filas[25].Mensaje);
            Assert.Contains("nombre del campo es obligatorio", filas[25].Mensaje);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonSuperficieNumberYString_ValidaValores()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var geojson = """
            {
              "type": "FeatureCollection",
              "features": [
                { "type": "Feature", "properties": { "nombre": "Num", "superficie": 12.5 }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Str", "superficie": "12,75" }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } },
                { "type": "Feature", "properties": { "nombre": "Cero", "superficie": 0 }, "geometry": { "type": "Polygon", "coordinates": [[[0,0],[0,1],[1,1]]] } }
              ]
            }
            """;

            var result = await servicio.PrevisualizarAsync("sup.geojson", Utf8(geojson));

            Assert.True(result.Success);
            Assert.Equal(12.5m, result.Data!.Filas[0].SuperficieHectareas);
            Assert.Equal(12.75m, result.Data.Filas[1].SuperficieHectareas);
            Assert.Contains("superficie debe ser mayor a 0", result.Data.Filas[2].Mensaje);
        }

        [Fact]
        public async Task ConfirmarAsync_GeoJson_CreaLotesYGeometria()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var geojsonConCampo = GeoJsonValido.Replace("\"Campo\": \"Campo Geo\",", "");
            var result = await servicio.ConfirmarAsync("lotes.geojson", Utf8(geojsonConCampo), "Campo Default Geo");

            Assert.True(result.Success);
            var resumen = result.Data!;
            Assert.Equal(1, resumen.CamposCreados);
            Assert.Equal(3, resumen.LotesCreados);
            Assert.Equal(0, resumen.Errores);
            Assert.All(resumen.Filas, f => Assert.Equal("Campo Default Geo", f.CampoNombre));

            DbContext.ChangeTracker.Clear();
            var lotes = await DbContext.Lotes.AsNoTracking().ToListAsync();
            Assert.Equal(3, lotes.Count);
            Assert.All(lotes, l => Assert.Equal(1, l.IdCampania));
            var geometrias = await DbContext.LotesGeometria.AsNoTracking().ToListAsync();
            Assert.Equal(3, geometrias.Count);
            Assert.All(geometrias, g => Assert.Equal(1, g.IdLicencia));

            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Nombre == "Campo Default Geo");
            Assert.Equal(-34.55, campo.Latitud!.Value, 6);
            Assert.Equal(-58.35, campo.Longitud!.Value, 6);
            Assert.False(string.IsNullOrWhiteSpace(campo.CoordenadasPoligono));
            using var poligonoCampo = JsonDocument.Parse(campo.CoordenadasPoligono!);
            Assert.Equal(JsonValueKind.Array, poligonoCampo.RootElement.ValueKind);
            Assert.Equal(4, poligonoCampo.RootElement.GetArrayLength());
            Assert.Equal(-34.6, poligonoCampo.RootElement[0].GetProperty("lat").GetDouble(), 6);
            Assert.Equal(-58.4, poligonoCampo.RootElement[0].GetProperty("lng").GetDouble(), 6);
        }

        // ============================================================
        // XLSX
        // ============================================================

        [Fact]
        public async Task PrevisualizarAsync_XlsxValido_DebeParsearCeldasCompartidasInlineYNumericas()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var bytes = CrearXlsxBytes(SheetXlsxValido, SharedStringsBasico);
            var result = await servicio.PrevisualizarAsync("campos.xlsx", bytes);

            Assert.True(result.Success);
            var preview = result.Data!;
            Assert.Equal("XLSX", preview.Formato);
            Assert.Equal(2, preview.TotalFilas);
            Assert.Equal(2, preview.FilasValidas);

            Assert.Equal("Campo X", preview.Filas[0].CampoNombre);
            Assert.Equal("Lote 1", preview.Filas[0].LoteNombre);
            Assert.Equal(8.5m, preview.Filas[0].SuperficieHectareas);
            Assert.Equal("Ruta 8", preview.Filas[0].Ubicacion);

            Assert.Equal("Campo Y", preview.Filas[1].CampoNombre);
            Assert.Equal("Lote 2", preview.Filas[1].LoteNombre);
            Assert.Equal("Ruta 9", preview.Filas[1].Ubicacion);
            Assert.Equal(-34.5, preview.Filas[0].Latitud);
            Assert.Equal(-58.4, preview.Filas[0].Longitud);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxSinSharedStringsYReferenciasEspeciales_Funciona()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var sheet =
                "<worksheet><sheetData>" +
                "<row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Lote</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>Superficie</t></is></c><c r=\"D1\" t=\"inlineStr\"><is><t>Ubicacion</t></is></c><c r=\"E1\" t=\"inlineStr\"><is><t>Latitud</t></is></c><c r=\"F1\" t=\"inlineStr\"><is><t>Longitud</t></is></c></row>" +
                "<row><c r=\"A2\" t=\"inlineStr\"><is><t>Campo A</t></is></c><c r=\"B2\" t=\"inlineStr\"><is><t>Lote A</t></is></c><c r=\"E2\"><v>-34.5</v></c><c r=\"F2\"><v>-58.4</v></c><c r=\"AA2\"><v>3.5</v></c><c r=\"D2\" t=\"inlineStr\"/></row>" +
                "<row><c t=\"inlineStr\"><is><t>Campo Sin R</t></is></c><c t=\"inlineStr\"><is><t>Lote sin R</t></is></c><c><v>5</v></c><c r=\"D3\"/><c><v>-34.6</v></c><c><v>-58.5</v></c></row>" +
                "<row/>" +
                "</sheetData></worksheet>";

            var result = await servicio.PrevisualizarAsync("especial.xlsx", CrearXlsxBytes(sheet));

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.TotalFilas);
            Assert.Equal("Campo A", result.Data.Filas[0].CampoNombre);
            Assert.Null(result.Data.Filas[0].SuperficieHectareas);
            Assert.Equal("Campo Sin R", result.Data.Filas[1].CampoNombre);
            Assert.Equal("Lote sin R", result.Data.Filas[1].LoteNombre);
            Assert.Equal(5m, result.Data.Filas[1].SuperficieHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxErrores_DevuelveFormatoInvalidoOLimite()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var noZip = await servicio.PrevisualizarAsync("x.xlsx", Utf8("no es zip"));
            Assert.False(noZip.Success);
            Assert.Equal("FORMATO_INVALIDO", noZip.ErrorCode);

            using (var memoria = new MemoryStream())
            {
                using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
                    AgregarEntrada(zip, "xl/sharedStrings.xml", "<sst/>");

                var sinHoja = await servicio.PrevisualizarAsync("x.xlsx", memoria.ToArray());
                Assert.False(sinHoja.Success);
                Assert.Equal("FORMATO_INVALIDO", sinHoja.ErrorCode);
            }

            var xmlMalo = await servicio.PrevisualizarAsync("x.xlsx", CrearXlsxBytes("<worksheet><sheetData>"));
            Assert.False(xmlMalo.Success);
            Assert.Equal("FORMATO_INVALIDO", xmlMalo.ErrorCode);

            var sharedMalo = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsxBytes("<worksheet/>", "<sst><si>"));
            Assert.False(sharedMalo.Success);
            Assert.Equal("FORMATO_INVALIDO", sharedMalo.ErrorCode);

            var sharedFueraDeRango = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsxBytes(
                    "<worksheet><sheetData><row><c r=\"A1\" t=\"s\"><v>99</v></c></row></sheetData></worksheet>",
                    "<sst><si><t>Campo</t></si></sst>"));
            Assert.False(sharedFueraDeRango.Success);
            Assert.Equal("FORMATO_INVALIDO", sharedFueraDeRango.ErrorCode);

            var sharedNoEntero = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsxBytes(
                    "<worksheet><sheetData><row><c r=\"A1\" t=\"s\"><v>abc</v></c></row></sheetData></worksheet>",
                    "<sst><si><t>Campo</t></si></sst>"));
            Assert.False(sharedNoEntero.Success);
            Assert.Equal("FORMATO_INVALIDO", sharedNoEntero.ErrorCode);

            var sharedSinValor = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsxBytes(
                    "<worksheet><sheetData><row><c r=\"A1\" t=\"s\"/></row></sheetData></worksheet>",
                    "<sst><si><t>Campo</t></si></sst>"));
            Assert.False(sharedSinValor.Success);
            Assert.Equal("FORMATO_INVALIDO", sharedSinValor.ErrorCode);

            foreach (var referencia in new[] { "ZZZZZZ", "XFE1", "A1048577", "", "1", "A0" })
            {
                var refInvalida = await servicio.PrevisualizarAsync(
                    "x.xlsx",
                    CrearXlsxBytes(
                        $"<worksheet><sheetData><row><c r=\"{referencia}\" t=\"inlineStr\"><is><t>Campo</t></is></c></row></sheetData></worksheet>"));
                Assert.False(refInvalida.Success, $"referencia {referencia}");
                Assert.Equal("FORMATO_INVALIDO", refInvalida.ErrorCode);
            }

            var sheetVacio = await servicio.PrevisualizarAsync("x.xlsx", CrearXlsxBytes("<worksheet><sheetData/></worksheet>"));
            Assert.False(sheetVacio.Success);
            Assert.Equal("ARCHIVO_VACIO", sheetVacio.ErrorCode);

            // Límite de tamaño descomprimido con MaxBytes chico: zip liviano, XML grande.
            var configChica = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024"
            });
            var limitado = CrearServicio(config: configChica);
            var sharedGigante = "<sst>" + string.Concat(Enumerable.Repeat("<si><t>aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa</t></si>", 700)) + "</sst>";
            var hojaChica = "<worksheet><sheetData><row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c></row></sheetData></worksheet>";

            var xlsxGrande = await limitado.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(hojaChica, sharedGigante));
            Assert.False(xlsxGrande.Success);
            Assert.Equal("LIMITE_EXCEDIDO", xlsxGrande.ErrorCode);

            var hojaGigante = "<worksheet><sheetData>" + string.Concat(Enumerable.Repeat("<row><c r=\"A1\" t=\"inlineStr\"><is><t>aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa</t></is></c></row>", 700)) + "</sheetData></worksheet>";
            var xlsxHojaGrande = await limitado.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(hojaGigante));
            Assert.False(xlsxHojaGrande.Success);
            Assert.Equal("LIMITE_EXCEDIDO", xlsxHojaGrande.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarAsync_Xlsx_CreaCamposYLotes()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.ConfirmarAsync("campos.xlsx", CrearXlsxBytes(SheetXlsxValido, SharedStringsBasico));

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.CamposCreados);
            Assert.Equal(2, result.Data.LotesCreados);
            Assert.Equal(0, result.Data.Errores);

            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Nombre == "Campo X");
            Assert.Equal(-34.5, campo.Latitud);
            Assert.Equal(-58.4, campo.Longitud);
        }

        // ============================================================
        // Coordenadas obligatorias, centroide, idempotencia y atomicidad
        // ============================================================

        [Fact]
        public async Task PrevisualizarAsync_CsvCampoNuevoSinCoordenadas_Rechaza()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Existente"));
            var servicio = CrearServicio();
            var csv = "Campo,Lote\n" +
                      "Campo Nuevo,Lote 1\n" +
                      "Campo Existente,Lote 2\n" +
                      "Campo Solo,,\n";

            var result = await servicio.PrevisualizarAsync("sincoords.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal("Error", result.Data!.Filas[0].Estado);
            Assert.Contains("latitud y longitud", result.Data.Filas[0].Mensaje);
            Assert.Equal("Valida", result.Data.Filas[1].Estado);
            Assert.Contains("campo existente", result.Data.Filas[1].Mensaje);
            Assert.Equal("Error", result.Data.Filas[2].Estado);
            Assert.Contains("latitud y longitud", result.Data.Filas[2].Mensaje);
        }

        [Fact]
        public async Task ConfirmarAsync_DosVecesSeguidas_SegundaTodoOmitidaSinDuplicados()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Unico,Lote Unico,10,-34,-58\n";

            var primero = await servicio.ConfirmarAsync("a.csv", Utf8(csv));
            Assert.True(primero.Success);
            Assert.Equal(1, primero.Data!.CamposCreados);
            Assert.Equal(1, primero.Data.LotesCreados);
            Assert.Equal(0, primero.Data.Omitidos);

            var segundo = await servicio.ConfirmarAsync("a.csv", Utf8(csv));
            Assert.True(segundo.Success);
            Assert.Equal(0, segundo.Data!.CamposCreados);
            Assert.Equal(0, segundo.Data.LotesCreados);
            Assert.Equal(1, segundo.Data.Omitidos);
            Assert.Equal(0, segundo.Data.Errores);
            Assert.Equal("Omitida", segundo.Data.Filas[0].Estado);
            Assert.Contains("lote ya existe", segundo.Data.Filas[0].Mensaje);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Unico"));
            Assert.Equal(1, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote Unico"));
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
            Assert.Equal(0, ImportacionService.ReferenciasConfirmacion("1:1"));
        }

        [Fact]
        public async Task ConfirmarAsync_FalloLoteCompensaCampoYNoCuenta()
        {
            await SeedCampaniaAsync();
            var loteMock = new Mock<ILoteService>();
            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync(OperationResult<Lote>.Failure("Lote inválido", "VALIDATION_ERROR"));
            var servicio = CrearServicio(lote: loteMock.Object);
            var csv = "Campo,Lote,Latitud,Longitud\nCampo Huerfano,Lote 1,-34,-58\n";

            var result = await servicio.ConfirmarAsync("a.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.CamposCreados);
            Assert.Equal(0, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal("Error", result.Data.Filas[0].Estado);
            Assert.Equal("Lote inválido", result.Data.Filas[0].Mensaje);
            Assert.Null(result.Data.Filas[0].CampoId);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Huerfano"));
            Assert.Equal(0, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote 1"));
        }

        [Fact]
        public async Task ConfirmarAsync_ConCampoExistenteFalloLoteNoBorraCampoNiCuenta()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Existente"));
            var loteMock = new Mock<ILoteService>();
            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync(OperationResult<Lote>.Failure("Lote inválido", "VALIDATION_ERROR"));
            var servicio = CrearServicio(lote: loteMock.Object);
            var csv = "Campo,Lote\nCampo Existente,Lote 1\n";

            var result = await servicio.ConfirmarAsync("a.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.CamposCreados);
            Assert.Equal(0, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Existente"));
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_FalloGeometriaCompensaLoteYCampoYNoCuenta()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 3);
            var planLicenciaService = new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);
            var campoService = new CampoService(uow, NullLogger<ServiceBase<Campo>>.Instance, user, planLicenciaService);
            var loteService = new LoteService(uow, NullLogger<LoteService>.Instance, user, planLicenciaService);
            var servicio = new ImportacionService(
                uow, campoService, loteService, planLicenciaService, user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);

            const string kml =
                "<kml><Document><name>Campo GeoFalla</name></Document>" +
                "<Placemark><name>Lote GeoFalla</name><Polygon><outerBoundaryIs><LinearRing>" +
                "<coordinates>-58.4,-34.6 -58.3,-34.6 -58.3,-34.5</coordinates>" +
                "</LinearRing></outerBoundaryIs></Polygon></Placemark></kml>";

            var result = await servicio.ConfirmarAsync("a.kml", Utf8(kml));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
            Assert.Equal(0, await DbContext.LotesGeometria.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_FalloCompensacion_DevuelveDatabaseError()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 3, 4);
            var planLicenciaService = new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);
            var campoService = new CampoService(uow, NullLogger<ServiceBase<Campo>>.Instance, user, planLicenciaService);
            var loteService = new LoteService(uow, NullLogger<LoteService>.Instance, user, planLicenciaService);
            var servicio = new ImportacionService(
                uow, campoService, loteService, planLicenciaService, user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);

            const string kml =
                "<kml><Document><name>Campo GeoFalla2</name></Document>" +
                "<Placemark><name>Lote GeoFalla2</name><Polygon><outerBoundaryIs><LinearRing>" +
                "<coordinates>-58.4,-34.6 -58.3,-34.6 -58.3,-34.5</coordinates>" +
                "</LinearRing></outerBoundaryIs></Polygon></Placemark></kml>";

            var result = await servicio.ConfirmarAsync("a.kml", Utf8(kml));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_FalloLoteYFalloCompensacion_DevuelveDatabaseError()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 2);
            var planLicenciaService = new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);
            var campoService = new CampoService(uow, NullLogger<ServiceBase<Campo>>.Instance, user, planLicenciaService);
            var loteMock = new Mock<ILoteService>();
            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync(OperationResult<Lote>.Failure("Lote inválido", "VALIDATION_ERROR"));
            var servicio = new ImportacionService(
                uow, campoService, loteMock.Object, planLicenciaService, user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
            var csv = "Campo,Lote,Latitud,Longitud\nCampo CompFalla,Lote 1,-34,-58\n";

            var result = await servicio.ConfirmarAsync("a.csv", Utf8(csv));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_FalloGeometriaConEntidadesNoPersistidas_NoEncuentraNada()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 1);
            var campoMock = new Mock<ICampoService>();
            campoMock
                .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync((Campo c) =>
                {
                    c.Id = 501;
                    return OperationResult<Campo>.SuccessResult(c);
                });
            var loteMock = new Mock<ILoteService>();
            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync((Lote l) =>
                {
                    l.Id = 701;
                    return OperationResult<Lote>.SuccessResult(l);
                });
            var servicio = new ImportacionService(
                uow, campoMock.Object, loteMock.Object,
                new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user),
                user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);

            const string kml =
                "<kml><Document><name>Campo Mock</name></Document>" +
                "<Placemark><name>Lote Mock</name><Polygon><outerBoundaryIs><LinearRing>" +
                "<coordinates>-58.4,-34.6 -58.3,-34.6 -58.3,-34.5</coordinates>" +
                "</LinearRing></outerBoundaryIs></Polygon></Placemark></kml>";

            var result = await servicio.ConfirmarAsync("a.kml", Utf8(kml));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);
        }

        [Fact]
        public async Task PrevisualizarAsync_KmlMultipoligonoYHuecos_AceptaValidosYRechazaAreaMaximaYXXE()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string kml =
                """
                <kml>
                  <Placemark>
                    <name>Multi</name>
                    <MultiGeometry>
                      <Polygon><outerBoundaryIs><LinearRing><coordinates>-58.4,-34.6 -58.39,-34.6 -58.39,-34.59</coordinates></LinearRing></outerBoundaryIs></Polygon>
                      <Polygon><outerBoundaryIs><LinearRing><coordinates>-58.38,-34.6 -58.37,-34.6 -58.37,-34.59</coordinates></LinearRing></outerBoundaryIs></Polygon>
                    </MultiGeometry>
                  </Placemark>
                  <Placemark>
                    <name>Hueco</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>-58.4,-34.6 -58.38,-34.6 -58.38,-34.58 -58.4,-34.58 -58.4,-34.6</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>-58.395,-34.595 -58.385,-34.595 -58.385,-34.585 -58.395,-34.585 -58.395,-34.595</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Grande</name>
                    <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs></Polygon>
                  </Placemark>
                </kml>
                """;

            var result = await servicio.PrevisualizarAsync("x.kml", Utf8(kml), "Campo KML");

            Assert.True(result.Success);
            Assert.Equal(3, result.Data!.Filas.Count);
            Assert.Equal("Valida", result.Data.Filas[0].Estado);
            Assert.True(result.Data.Filas[0].TienePoligono);
            Assert.True(result.Data.Filas[0].SuperficieHectareas > 0);
            Assert.Equal("Valida", result.Data.Filas[1].Estado);
            Assert.True(result.Data.Filas[1].TienePoligono);
            Assert.True(result.Data.Filas[1].SuperficieHectareas > 0);
            Assert.True(result.Data.Filas[0].SuperficieHectareas < result.Data.Filas[1].SuperficieHectareas);
            Assert.Equal("Error", result.Data.Filas[2].Estado);
            Assert.Contains("superficie máxima", result.Data.Filas[2].Mensaje);

            const string xxe =
                "<!DOCTYPE kml [<!ENTITY xxe SYSTEM \"file:///C:/Windows/win.ini\">]>" +
                "<kml><Placemark><name>&xxe;</name></Placemark></kml>";
            var xxeResult = await servicio.PrevisualizarAsync("x.kml", Utf8(xxe));
            Assert.False(xxeResult.Success);
            Assert.Equal("FORMATO_INVALIDO", xxeResult.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonMultipoligonoYHuecos_AceptaValidosYRechazaAreaMaxima()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string geojson =
                """
                {
                  "type": "FeatureCollection",
                  "features": [
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Multi" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [
                          [[[-58.4,-34.6],[-58.39,-34.6],[-58.39,-34.59]]],
                          [[[-58.38,-34.6],[-58.37,-34.6],[-58.37,-34.59]]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]],
                          [[-58.395,-34.595],[-58.385,-34.595],[-58.385,-34.585],[-58.395,-34.585],[-58.395,-34.595]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "MultiHueco" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [[
                          [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]],
                          [[-58.395,-34.595],[-58.385,-34.595],[-58.385,-34.585],[-58.395,-34.585],[-58.395,-34.595]]
                        ]]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Grande" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [[[0,0],[0,2],[2,2],[2,0],[0,0]]]
                      }
                    }
                  ]
                }
                """;

            var result = await servicio.PrevisualizarAsync("x.geojson", Utf8(geojson), "Campo Geo");

            Assert.True(result.Success);
            Assert.Equal(4, result.Data!.Filas.Count);
            Assert.All(result.Data.Filas.Take(3), f =>
            {
                Assert.Equal("Valida", f.Estado);
                Assert.True(f.TienePoligono);
                Assert.True(f.SuperficieHectareas > 0);
            });
            Assert.True(result.Data.Filas[0].SuperficieHectareas < result.Data.Filas[1].SuperficieHectareas);
            Assert.Equal(result.Data.Filas[1].SuperficieHectareas, result.Data.Filas[2].SuperficieHectareas);
            Assert.Equal("Error", result.Data.Filas[3].Estado);
            Assert.Contains("superficie máxima", result.Data.Filas[3].Mensaje);
        }

        // ============================================================
        // XLSX: workbook/rels y límites
        // ============================================================

        private const string WorkbookXlsxMiHoja =
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"MiHoja\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";

        private const string RelsXlsxMiHoja =
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" " +
            "Target=\"worksheets/miHoja.xml\"/></Relationships>";

        private const string HojaXlsxMinimaValida =
            "<worksheet><sheetData>" +
            "<row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c>" +
            "<c r=\"B1\" t=\"inlineStr\"><is><t>Lote</t></is></c>" +
            "<c r=\"C1\" t=\"inlineStr\"><is><t>Latitud</t></is></c>" +
            "<c r=\"D1\" t=\"inlineStr\"><is><t>Longitud</t></is></c></row>" +
            "<row><c r=\"A2\" t=\"inlineStr\"><is><t>Campo Hoja</t></is></c>" +
            "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote Hoja</t></is></c>" +
            "<c r=\"C2\"><v>-34.5</v></c><c r=\"D2\"><v>-58.4</v></c></row>" +
            "</sheetData></worksheet>";

        [Fact]
        public async Task PrevisualizarAsync_XlsxConWorkbookYHojaNoEstandar_DebeResolverPrimeraHoja()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var bytes = CrearZipXlsx(
                ("xl/workbook.xml", WorkbookXlsxMiHoja),
                ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja),
                ("xl/worksheets/miHoja.xml", HojaXlsxMinimaValida));

            var result = await servicio.PrevisualizarAsync("libro.xlsx", bytes);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.TotalFilas);
            Assert.Equal("Campo Hoja", result.Data.Filas[0].CampoNombre);
            Assert.Equal(-34.5, result.Data.Filas[0].Latitud);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxWorkbookRelsInvalidos_DevuelveFormatoInvalido()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var hojaEntry = ("xl/worksheets/sheet1.xml", HojaXlsxMinimaValida);

            var casos = new List<(string Nombre, (string, string)[] Entradas)>
            {
                ("workbook xml malo", new[] { ("xl/workbook.xml", "<workbook>"), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja), hojaEntry }),
                ("workbook sin hojas", new[] { ("xl/workbook.xml", "<workbook/>"), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja), hojaEntry }),
                ("hoja sin r:id", new[] { ("xl/workbook.xml", "<workbook><sheets><sheet name=\"X\" sheetId=\"1\"/></sheets></workbook>"), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja), hojaEntry }),
                ("hoja con r:id vacío", new[] { ("xl/workbook.xml", "<workbook xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"X\" sheetId=\"1\" r:id=\"  \"/></sheets></workbook>"), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja), hojaEntry }),
                ("workbook sin rels", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), hojaEntry }),
                ("rels xml malo", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships>"), hojaEntry }),
                ("relacion inexistente", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships/>"), hojaEntry }),
                ("rels con otro nodo e id distinto", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Other/><Relationship Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Target=\"worksheets/sheet1.xml\"/></Relationships>"), hojaEntry }),
                ("relacion sin target", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\"/></Relationships>"), hojaEntry }),
                ("target externo", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"http://evil/x.xml\" TargetMode=\"External\"/></Relationships>"), hojaEntry }),
                ("target con esquema", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"http://evil/x.xml\"/></Relationships>"), hojaEntry }),
                ("target traversal", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"../secret.xml\"/></Relationships>"), hojaEntry }),
                ("target punto", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"./worksheets/sheet1.xml\"/></Relationships>"), hojaEntry }),
                ("target absoluto fuera de xl", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"/hoja.xml\"/></Relationships>"), hojaEntry }),
                ("target raiz", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"/\"/></Relationships>"), hojaEntry }),
                ("target vacio", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id=\"rId1\" Target=\"\"/></Relationships>"), hojaEntry }),
                ("hoja inexistente", new[] { ("xl/workbook.xml", WorkbookXlsxMiHoja), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja) }),
                ("workbook con dtd", new[] { ("xl/workbook.xml", "<!DOCTYPE workbook [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]><workbook>&xxe;</workbook>"), ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja), hojaEntry })
            };

            foreach (var (nombre, entradas) in casos)
            {
                var result = await servicio.PrevisualizarAsync("x.xlsx", CrearZipXlsx(entradas));
                Assert.False(result.Success, nombre);
                Assert.Equal("FORMATO_INVALIDO", result.ErrorCode);
            }
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxLimitesWorkbookRelsYFilas()
        {
            await SeedCampaniaAsync();
            var configChica = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024"
            });
            var limitado = CrearServicio(config: configChica);

            var workbookGigante = "<workbook>" +
                string.Concat(Enumerable.Repeat("<sheet name=\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"/>", 700)) +
                "</workbook>";
            var primero = await limitado.PrevisualizarAsync(
                "x.xlsx",
                CrearZipXlsx(
                    ("xl/workbook.xml", workbookGigante),
                    ("xl/_rels/workbook.xml.rels", RelsXlsxMiHoja),
                    ("xl/worksheets/miHoja.xml", HojaXlsxMinimaValida)));
            Assert.False(primero.Success);
            Assert.Equal("LIMITE_EXCEDIDO", primero.ErrorCode);

            var relsGigante = "<Relationships>" +
                string.Concat(Enumerable.Repeat("<Relationship Id=\"rIdX\" Target=\"worksheets/sheet1.xml\"/>", 500)) +
                "</Relationships>";
            var segundo = await limitado.PrevisualizarAsync(
                "x.xlsx",
                CrearZipXlsx(
                    ("xl/workbook.xml", WorkbookXlsxMiHoja),
                    ("xl/_rels/workbook.xml.rels", relsGigante),
                    ("xl/worksheets/sheet1.xml", HojaXlsxMinimaValida)));
            Assert.False(segundo.Success);
            Assert.Equal("LIMITE_EXCEDIDO", segundo.ErrorCode);

            var configFilas = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxFilas"] = "2"
            });
            var limitadoFilas = CrearServicio(config: configFilas);
            var hojaTresFilas =
                "<worksheet><sheetData>" +
                "<row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Latitud</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>Longitud</t></is></c></row>" +
                "<row><c r=\"A2\" t=\"inlineStr\"><is><t>C1</t></is></c><c r=\"B2\"><v>-34</v></c><c r=\"C2\"><v>-58</v></c></row>" +
                "<row><c r=\"A3\" t=\"inlineStr\"><is><t>C2</t></is></c><c r=\"B3\"><v>-34</v></c><c r=\"C3\"><v>-58</v></c></row>" +
                "<row><c r=\"A4\" t=\"inlineStr\"><is><t>C3</t></is></c><c r=\"B4\"><v>-34</v></c><c r=\"C4\"><v>-58</v></c></row>" +
                "</sheetData></worksheet>";
            var tercero = await limitadoFilas.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(hojaTresFilas));
            Assert.False(tercero.Success);
            Assert.Equal("LIMITE_FILAS", tercero.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxMuchasFilasVaciasYCeldasDispersas_Rechaza()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var filasVacias = "<worksheet><sheetData>" +
                string.Concat(Enumerable.Repeat("<row/>", 502)) +
                "</sheetData></worksheet>";
            var porVacias = await servicio.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(filasVacias));
            Assert.False(porVacias.Success);
            Assert.Equal("LIMITE_FILAS", porVacias.ErrorCode);

            var xfd = await servicio.PrevisualizarAsync(
                "x.xlsx",
                CrearXlsxBytes(
                    "<worksheet><sheetData><row><c r=\"XFD1\"/></row></sheetData></worksheet>"));
            Assert.False(xfd.Success);
            Assert.Equal("FORMATO_INVALIDO", xfd.ErrorCode);

            var muchasCeldas = "<worksheet><sheetData><row>" +
                string.Concat(Enumerable.Repeat("<c r=\"A1\"/>", 65)) +
                "</row></sheetData></worksheet>";
            var porCeldas = await servicio.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(muchasCeldas));
            Assert.False(porCeldas.Success);
            Assert.Equal("FORMATO_INVALIDO", porCeldas.ErrorCode);

            var hojaConVacias =
                "<worksheet><sheetData>" +
                "<row/><row/>" +
                "<row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c>" +
                "<c r=\"B1\" t=\"inlineStr\"><is><t>Lote</t></is></c>" +
                "<c r=\"C1\" t=\"inlineStr\"><is><t>Latitud</t></is></c>" +
                "<c r=\"D1\" t=\"inlineStr\"><is><t>Longitud</t></is></c></row>" +
                "<row/>" +
                "<row><c r=\"A2\" t=\"inlineStr\"><is><t>Campo V</t></is></c>" +
                "<c r=\"B2\" t=\"inlineStr\"><is><t>Lote V</t></is></c>" +
                "<c r=\"C2\"><v>-34.5</v></c><c r=\"D2\"><v>-58.4</v></c></row>" +
                "<row/>" +
                "</sheetData></worksheet>";
            var conVacias = await servicio.PrevisualizarAsync("x.xlsx", CrearXlsxBytes(hojaConVacias));
            Assert.True(conVacias.Success, conVacias.ErrorMessage);
            Assert.Equal(1, conVacias.Data!.TotalFilas);
            Assert.Equal("Campo V", conVacias.Data.Filas[0].CampoNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_CsvMuchasLineasVaciasYColumnasExcedidas_Rechaza()
        {
            await SeedCampaniaAsync();

            var limitado = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxFilas"] = "2"
            }));
            var vacias = await limitado.PrevisualizarAsync("x.csv", Utf8("\n\n\n\nCampo,Lote\n"));
            Assert.False(vacias.Success);
            Assert.Equal("LIMITE_FILAS", vacias.ErrorCode);

            var servicio = CrearServicio();
            var conVacias = await servicio.PrevisualizarAsync(
                "x.csv",
                Utf8("\nCampo,Lote,Latitud,Longitud\n\nCampo A,Lote 1,-34,-58\n\n"));
            Assert.True(conVacias.Success, conVacias.ErrorMessage);
            Assert.Equal(1, conVacias.Data!.TotalFilas);
            Assert.Equal("Campo A", conVacias.Data.Filas[0].CampoNombre);

            var columnas = "Campo,Lote" + string.Concat(Enumerable.Repeat(",x", 63)) + "\nA,B\n";
            var porColumnas = await servicio.PrevisualizarAsync("x.csv", Utf8(columnas));
            Assert.False(porColumnas.Success);
            Assert.Equal("FORMATO_INVALIDO", porColumnas.ErrorCode);
        }

        [Fact]
        public async Task PrevisualizarYConfirmar_CampaniaFinalizada_RechazaYPlanificadaPermite()
        {
            await SeedCampaniaAsync(estado: EstadosCamapaña.Finalizada);
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Latitud,Longitud\nCampo A,Lote 1,-34,-58\n";

            var preview = await servicio.PrevisualizarAsync("a.csv", Utf8(csv));
            Assert.False(preview.Success);
            Assert.Equal("CAMPAIGN_FINALIZED", preview.ErrorCode);
            Assert.Contains("finalizada", preview.ErrorMessage);

            var confirm = await servicio.ConfirmarAsync("a.csv", Utf8(csv));
            Assert.False(confirm.Success);
            Assert.Equal("CAMPAIGN_FINALIZED", confirm.ErrorCode);
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);

            await ClearDatabaseAsync();
            await SeedCampaniaAsync(estado: EstadosCamapaña.Planificada);
            var planificada = CrearServicio();
            var previewPlanificada = await planificada.PrevisualizarAsync("a.csv", Utf8(csv));
            Assert.True(previewPlanificada.Success, previewPlanificada.ErrorMessage);
            var confirmPlanificada = await planificada.ConfirmarAsync("a.csv", Utf8(csv));
            Assert.True(confirmPlanificada.Success, confirmPlanificada.ErrorMessage);
            Assert.Equal(1, confirmPlanificada.Data!.CamposCreados);
            Assert.Equal(1, confirmPlanificada.Data.LotesCreados);
        }

        [Fact]
        public async Task ConfirmarAsync_FalloGuardarCampo_NoDejaEntidadEnTrackerYSiguienteFilaGuarda()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 1);
            var planLicenciaService = new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);
            var campoService = new CampoService(uow, NullLogger<ServiceBase<Campo>>.Instance, user, planLicenciaService);
            var loteService = new LoteService(uow, NullLogger<LoteService>.Instance, user, planLicenciaService);
            var servicio = new ImportacionService(
                uow, campoService, loteService, planLicenciaService, user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
            var csv = "Campo,Lote,Latitud,Longitud\n" +
                      "Campo Fallido,Lote 1,-34,-58\n" +
                      "Campo Valido,Lote 2,-34,-58\n";

            var result = await servicio.ConfirmarAsync("a.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.CamposCreados);
            Assert.Equal(1, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal("Error", result.Data.Filas[0].Estado);
            Assert.Equal("Creada", result.Data.Filas[1].Estado);

            Assert.Empty(DbContext.ChangeTracker.Entries());
            Assert.Equal(0, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Fallido"));
            Assert.Equal(0, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote 1"));
            Assert.Equal(1, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Valido"));
            Assert.Equal(1, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote 2"));
        }

        [Fact]
        public async Task ConfirmarAsync_FalloGuardarLote_CompensaYNoDejaEntidadEnTracker()
        {
            await SeedCampaniaAsync();
            var inner = GetService<IUnitOfWork>();
            var user = GetService<IUserContext>();
            var uow = new UnitOfWorkQueFalla(inner, 2);
            var planLicenciaService = new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);
            var campoService = new CampoService(uow, NullLogger<ServiceBase<Campo>>.Instance, user, planLicenciaService);
            var loteService = new LoteService(uow, NullLogger<LoteService>.Instance, user, planLicenciaService);
            var servicio = new ImportacionService(
                uow, campoService, loteService, planLicenciaService, user, GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
            var csv = "Campo,Lote,Latitud,Longitud\n" +
                      "Campo Fallido,Lote 1,-34,-58\n" +
                      "Campo Valido,Lote 2,-34,-58\n";

            var result = await servicio.ConfirmarAsync("a.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.CamposCreados);
            Assert.Equal(1, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal("Error", result.Data.Filas[0].Estado);
            Assert.Equal("Creada", result.Data.Filas[1].Estado);

            Assert.Empty(DbContext.ChangeTracker.Entries());
            Assert.Equal(0, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Fallido"));
            Assert.Equal(0, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote 1"));
            Assert.Equal(1, await DbContext.Campos.CountAsync(c => c.Nombre == "Campo Valido"));
            Assert.Equal(1, await DbContext.Lotes.CountAsync(l => l.Nombre == "Lote 2"));
        }

        [Fact]
        public async Task ConfirmarAsync_Cancelado_LimpiaEntradaDeSemaforo()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var result = await servicio.ConfirmarAsync(
                "a.csv", Utf8("Campo,Lote\nA,B"), null, cts.Token);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
            Assert.Equal(0, ImportacionService.ReferenciasConfirmacion("1:1"));
        }

        [Fact]
        public async Task ConfirmarAsync_EnParalelo_ComparteLockYLiberaEntrada()
        {
            await SeedCampaniaAsync();
            var campoMock = new Mock<ICampoService>();
            var loteMock = new Mock<ILoteService>();
            var entrada = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var liberar = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var llamadasCampo = 0;

            campoMock
                .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .Returns(async (Campo c) =>
                {
                    var llamada = Interlocked.Increment(ref llamadasCampo);
                    if (llamada == 1)
                    {
                        entrada.TrySetResult(true);
                        await liberar.Task;
                    }

                    c.Id = 100 + llamada;
                    return OperationResult<Campo>.SuccessResult(c);
                });

            loteMock
                .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .Returns((Lote l) =>
                {
                    l.Id = 700;
                    return Task.FromResult(OperationResult<Lote>.SuccessResult(l));
                });

            var servicio = CrearServicio(campo: campoMock.Object, lote: loteMock.Object);
            var csv = "Campo,Lote,Latitud,Longitud\nCampo Lock,Lote Lock,-34,-58\n";

            var primero = servicio.ConfirmarAsync("a.csv", Utf8(csv));
            await entrada.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var segundo = servicio.ConfirmarAsync("a.csv", Utf8(csv));

            var limite = DateTime.UtcNow.AddSeconds(5);
            while (ImportacionService.ReferenciasConfirmacion("1:1") < 2 && DateTime.UtcNow < limite)
                await Task.Delay(5);

            Assert.Equal(2, ImportacionService.ReferenciasConfirmacion("1:1"));
            Assert.Equal(1, ImportacionService.ConfirmacionesActivas);

            liberar.TrySetResult(true);
            var resultados = await Task.WhenAll(primero, segundo).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
            Assert.Equal(0, ImportacionService.ReferenciasConfirmacion("1:1"));
        }

        [Fact]
        public async Task ConfirmarAsync_PlanGratuito_RespetaLimiteDeUnCampo()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratis",
                Activo = true,
                EsPlanGratuito = true
            });
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Latitud,Longitud\n" +
                      "Campo A,Lote A,-34,-58\n" +
                      "Campo B,Lote B,-34,-58\n";

            var result = await servicio.ConfirmarAsync("gratis.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.CamposCreados);
            Assert.Equal(1, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal("Error", result.Data.Filas[1].Estado);
            Assert.Contains("1 campo", result.Data.Filas[1].Mensaje);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_PlanGratuito_RespetaLimiteDeDiezLotes()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratis",
                Activo = true,
                EsPlanGratuito = true
            });
            await SeedCampaniaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Existente", IdLicencia = 1, Latitud = 0, Longitud = 0 });
            var servicio = CrearServicio();
            var csv = "Campo,Lote\n" +
                      string.Join("\n", Enumerable.Range(1, 11).Select(i => $"Campo Existente,Lote {i}")) +
                      "\n";

            var result = await servicio.ConfirmarAsync("gratis-lotes.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.CamposCreados);
            Assert.Equal(10, result.Data.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Contains("10 lotes", result.Data.Filas[10].Mensaje);
            Assert.Equal(10, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_PlanGratuito_RespetaLimiteDeSuperficie()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratis",
                Activo = true,
                EsPlanGratuito = true
            });
            await SeedCampaniaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Existente", IdLicencia = 1, Latitud = 0, Longitud = 0 });
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Superficie (Ha)\n" +
                      "Campo Existente,Lote 1,150\n" +
                      "Campo Existente,Lote 2,60\n";

            var result = await servicio.ConfirmarAsync("gratis-ha.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.LotesCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Contains("200 ha", result.Data.Filas[1].Mensaje);
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_SuperficieNegativaOCero_MarcaErrorSinCrear()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo N,Lote N,-5,-34,-58\n" +
                      "Campo Z,Lote Z,0,-34,-58\n";

            var result = await servicio.ConfirmarAsync("superficies.csv", Utf8(csv));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.CamposCreados);
            Assert.Equal(0, result.Data.LotesCreados);
            Assert.Equal(2, result.Data.Errores);
            Assert.All(result.Data.Filas, f =>
                Assert.Contains("superficie debe ser mayor a 0", f.Mensaje));
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxConTamanoDeclaradoFalso_RechazaSinExpandirMemoria()
        {
            await SeedCampaniaAsync();
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024"
            });
            var servicio = CrearServicio(config: config);

            var contenidoGrande =
                "<worksheet><sheetData><row><c r=\"A1\" t=\"inlineStr\"><is><t>" +
                new string('a', 30000) +
                "</t></is></c></row></sheetData></worksheet>";
            var zipFalso = CrearZipConTamanoDeclaradoFalso("xl/worksheets/sheet1.xml", contenidoGrande);

            Assert.True(zipFalso.Length <= 1024, $"El ZIP debe entrar en el límite de archivo (era {zipFalso.Length}).");

            var result = await servicio.PrevisualizarAsync("falso.xlsx", zipFalso);

            Assert.False(result.Success);
            Assert.True(
                result.ErrorCode == "LIMITE_EXCEDIDO" || result.ErrorCode == "FORMATO_INVALIDO",
                $"Código inesperado: {result.ErrorCode}");
        }

        [Fact]
        public async Task PrevisualizarAsync_XlsxConSharedStringsDeTamanoDeclaradoFalso_Rechaza()
        {
            await SeedCampaniaAsync();
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Importacion:MaxBytes"] = "1024"
            });
            var servicio = CrearServicio(config: config);

            var sharedGigante =
                "<sst><si><t>" + new string('b', 30000) + "</t></si></sst>";
            var hojaChica =
                "<worksheet><sheetData><row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c></row></sheetData></worksheet>";
            var zipFalso = CrearZipConTamanoDeclaradoFalso(
                "xl/sharedStrings.xml",
                sharedGigante,
                ("xl/worksheets/sheet1.xml", hojaChica));

            Assert.True(zipFalso.Length <= 1024, $"El ZIP debe entrar en el límite de archivo (era {zipFalso.Length}).");

            var result = await servicio.PrevisualizarAsync("falso.xlsx", zipFalso);

            Assert.False(result.Success);
            Assert.True(
                result.ErrorCode == "LIMITE_EXCEDIDO" || result.ErrorCode == "FORMATO_INVALIDO",
                $"Código inesperado: {result.ErrorCode}");
        }

        [Fact]
        public async Task PrevisualizarYConfirmar_CampaniaCancelada_Rechaza()
        {
            await SeedCampaniaAsync(estado: EstadosCamapaña.Cancelada);
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Latitud,Longitud\nCampo A,Lote 1,-34,-58\n";

            var preview = await servicio.PrevisualizarAsync("a.csv", Utf8(csv));
            Assert.False(preview.Success);
            Assert.Equal("CAMPAIGN_CANCELLED", preview.ErrorCode);
            Assert.Contains("cancelada", preview.ErrorMessage);

            var confirm = await servicio.ConfirmarAsync("a.csv", Utf8(csv));
            Assert.False(confirm.Success);
            Assert.Equal("CAMPAIGN_CANCELLED", confirm.ErrorCode);
            Assert.Contains("cancelada", confirm.ErrorMessage);
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
        }
    }
}
