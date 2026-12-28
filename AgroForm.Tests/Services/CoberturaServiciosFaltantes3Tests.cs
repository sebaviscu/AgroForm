using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ImportacionMapaParserCoberturaFaltanteTests : ServiceTestBase
    {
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
        }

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
        {
            var contenido = new byte[44 + 4 + 5 * 16];
            EscribirInt32LE(contenido, 0, 5);
            EscribirInt32LE(contenido, 36, 1);
            EscribirInt32LE(contenido, 40, 5);
            EscribirInt32LE(contenido, 44, 0);
            for (var i = 0; i < 5; i++)
            {
                var x = i == 4 ? 0 : (double)i;
                var y = i == 4 ? 0 : (double)i;
                EscribirDoubleLE(contenido, 48 + i * 16, x);
                EscribirDoubleLE(contenido, 48 + i * 16 + 8, y);
            }
            return CrearShpConContenidos(5, contenido);
        }

        [Fact]
        public async Task ProcesarAsync_XmlUtf16ConEspaciosIniciales_DetectaEImporta()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var xml = "  \r\n<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"5\"/></ISO11783_TaskData>";

            var le = await service.ProcesarAsync("espacios-le.xml", Utf16LeConBom(xml));
            var be = await service.ProcesarAsync("espacios-be.xml", Utf16BeConBom(xml));

            Assert.True(le.Success, le.ErrorMessage);
            Assert.Equal(1, le.Data!.Importadas);
            Assert.True(be.Success, be.ErrorMessage);
            Assert.Equal(1, be.Data!.Importadas);
        }

        [Fact]
        public async Task ProcesarAsync_ShpMuyCorto_RechazaComoFormatoInvalido()
        {
            await SembrarBaseAsync();
            var result = await CrearServicio().ProcesarAsync(
                "shpcorto.zip",
                CrearZip(("mapa.shp", new byte[50]), ("mapa.dbf", DbfSimple())));

            Assert.False(result.Success);
            Assert.Equal("FORMATO_INVALIDO", result.ErrorCode);
            Assert.Contains(".shp no es válido", result.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarAsync_ShpMultipuntoValido_Importa()
        {
            await SembrarBaseAsync();
            var contenido = new byte[40 + 2 * 16];
            EscribirInt32LE(contenido, 0, 8);
            EscribirInt32LE(contenido, 36, 2);
            EscribirDoubleLE(contenido, 40, 1);
            EscribirDoubleLE(contenido, 48, 2);
            EscribirDoubleLE(contenido, 56, 3);
            EscribirDoubleLE(contenido, 64, 4);
            var shp = CrearShpConContenidos(8, contenido);

            var result = await CrearServicio().ProcesarAsync(
                "multipunto.zip",
                CrearZip(("mapa.shp", shp), ("mapa.dbf", DbfSimple())));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Importadas);
        }

        [Fact]
        public async Task ProcesarAsync_DbfConDemasiadosCampos_Rechaza()
        {
            await SembrarBaseAsync();
            var nombres = Enumerable.Range(0, 65).Select(i => i == 0 ? "LOTE" : $"C{i}").ToArray();
            var tipos = nombres.Select(_ => 'C').ToArray();
            var longitudes = nombres.Select(_ => 4).ToArray();
            var fila = nombres.Select(n => n == "LOTE" ? "L1  " : "X   ").ToArray();
            var dbf = CrearDbf(nombres, tipos, longitudes, new[] { fila });

            var result = await CrearServicio().ProcesarAsync(
                "muchoscampos.zip",
                CrearZip(("mapa.shp", ShpPoligonoValido()), ("mapa.dbf", dbf)));

            Assert.False(result.Success);
            Assert.Equal("FORMATO_INVALIDO", result.ErrorCode);
            Assert.Contains("demasiados campos", result.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarAsync_XmlSoloDeclaracion_NoImporta()
        {
            await SembrarBaseAsync();
            var result = await CrearServicio().ProcesarAsync(
                "solo-decl.xml",
                Utf8("<?xml version=\"1.0\"?>"));

            Assert.False(result.Success);
        }
    }

    public class CapturaBorradorValidadorCoberturaFaltanteTests
    {
        private static CatalogoLicenciaSnapshot SnapshotCompleto(
            List<Lote>? lotes = null,
            List<Cultivo>? cultivos = null,
            List<CicloCultivo>? ciclos = null,
            List<Catalogo>? productos = null,
            List<Catalogo>? nutrientes = null,
            List<Producto>? productosStock = null,
            List<Deposito>? depositos = null,
            List<UnidadMedida>? unidades = null)
        {
            return new CatalogoLicenciaSnapshot
            {
                Campania = new Campania { Id = 1, IdLicencia = 1, Nombre = "C", EstadosCampania = EstadosCamapaña.EnCurso },
                Lotes = lotes ?? new List<Lote>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Lote 3", IdCampania = 1, SuperficieHectareas = 10m }
                },
                Cultivos = cultivos ?? new List<Cultivo> { new() { Id = 1, IdLicencia = 1, Nombre = "Soja", Activo = true } },
                CiclosActivos = ciclos ?? new List<CicloCultivo>
                {
                    new() { Id = 1, IdLicencia = 1, IdLote = 1, IdCultivo = 1, IdCampania = 1 }
                },
                ProductosAgroquimicos = productos ?? new List<Catalogo>
                {
                    new() { Id = 1, IdLicencia = 1, Tipo = TipoCatalogoEnum.ProductoAgroquimico, Nombre = "Glifosato", Activo = true }
                },
                Nutrientes = nutrientes ?? new List<Catalogo>
                {
                    new() { Id = 2, IdLicencia = 1, Tipo = TipoCatalogoEnum.Nutriente, Nombre = "Urea", Activo = true }
                },
                ProductosStock = productosStock ?? new List<Producto>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Glifosato", Activo = true, IdCatalogo = 1 }
                },
                Depositos = depositos ?? new List<Deposito>
                {
                    new() { Id = 1, IdLicencia = 1, Nombre = "Principal", Activo = true, EsPredeterminado = true }
                },
                Unidades = unidades ?? new List<UnidadMedida>
                {
                    new() { Id = 1, Nombre = "Kilogramo por Hectárea", Sigla = "Kg/Ha", Categoria = CategoriaUnidad.PesoPorSuperficie, DimensionBase = DimensionBase.MasaPorArea, FactorConversion = 1 },
                    new() { Id = 2, Nombre = "Kilogramo", Sigla = "Kg", Categoria = CategoriaUnidad.Peso, DimensionBase = DimensionBase.Masa, FactorConversion = 1 },
                    new() { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha", Categoria = CategoriaUnidad.VolumenPorSuperficie, DimensionBase = DimensionBase.VolumenPorArea, FactorConversion = 1 },
                    new() { Id = 4, Nombre = "Litro", Sigla = "Lt", Categoria = CategoriaUnidad.Volumen, DimensionBase = DimensionBase.Volumen, FactorConversion = 1 },
                    new() { Id = 5, Nombre = "Hectárea", Sigla = "Ha", Categoria = CategoriaUnidad.Superficie, DimensionBase = DimensionBase.Area, FactorConversion = 1 }
                }
            };
        }

        [Theory]
        [InlineData("Sueldo", "Sueldo")]
        [InlineData("combustibles", "Combustible")]
        [InlineData("Mantenimiento", "Mantenimiento")]
        [InlineData("Impuestos", "Impuestos")]
        [InlineData("otro", "Otros")]
        [InlineData("Insumos", "Insumos")]
        public void Validador_TiposDeGasto_SeNormalizanYValidan(string entrada, string esperado)
        {
            var result = CapturaBorradorValidador.Validar(
                new BorradorCapturaDto { Tipo = "Gasto", TipoGasto = entrada, Costo = 100m },
                SnapshotCompleto());

            Assert.True(result.Valido, result.Mensaje);
            Assert.Equal(esperado, result.Borrador.TipoGasto);
        }

        [Fact]
        public void Validador_GastoConTipoDesconocido_DevuelveInvalido()
        {
            var result = CapturaBorradorValidador.Validar(
                new BorradorCapturaDto { Tipo = "Gasto", TipoGasto = "Viaje", Costo = 100m },
                SnapshotCompleto());

            Assert.False(result.Valido);
            Assert.Contains("No reconocimos el tipo de gasto", result.Mensaje);
        }

        [Fact]
        public void Validador_SiembraConUnidadesDeDistintaCategoria_ResuelveUnidadesPorDefecto()
        {
            var result = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Densidad = 50,
                Superficie = 10,
                Cantidad = 100,
                Unidad = "l/ha"
            }, SnapshotCompleto());

            Assert.True(result.Valido, result.Mensaje);
            Assert.Equal(1, result.Borrador.IdUnidadDensidad);
            Assert.Equal(5, result.Borrador.IdUnidadSuperficie);
            Assert.Equal(2, result.Borrador.IdUnidadCantidad);
            Assert.Equal("Lt/Ha", result.Borrador.Unidad);

            var conPeso = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Densidad = 50,
                Cantidad = 100,
                Unidad = "kg"
            }, SnapshotCompleto());

            Assert.True(conPeso.Valido, conPeso.Mensaje);
            Assert.Equal(1, conPeso.Borrador.IdUnidadDensidad);
            Assert.Equal(2, conPeso.Borrador.IdUnidadCantidad);
        }

        [Fact]
        public void Validador_SiembraSinUnidadYUnidadDesconocida_UsaFallbackYAvisa()
        {
            var sinUnidad = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Densidad = 50,
                Cantidad = 10,
                Superficie = 10
            }, SnapshotCompleto());

            Assert.True(sinUnidad.Valido, sinUnidad.Mensaje);
            Assert.Equal(1, sinUnidad.Borrador.IdUnidadDensidad);
            Assert.Equal(2, sinUnidad.Borrador.IdUnidadCantidad);
            Assert.Equal(5, sinUnidad.Borrador.IdUnidadSuperficie);

            var desconocida = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Densidad = 50,
                Unidad = "barriles"
            }, SnapshotCompleto());

            Assert.False(desconocida.Valido);
            Assert.Contains("No reconocimos la unidad 'barriles'", desconocida.Mensaje);
            Assert.Equal(1, desconocida.Borrador.IdUnidadDensidad);
        }

        [Fact]
        public void Validador_UnidadesPorToken_ResuelvePesoYSuperficie()
        {
            var conKg = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                Producto = "Glifosato",
                Dosis = 1,
                Unidad = "kg bolsa",
                CantidadProductoStock = 10
            }, SnapshotCompleto());

            Assert.True(conKg.Valido, conKg.Mensaje);
            Assert.Equal(2, conKg.Borrador.IdUnidadDosis);

            var conHectareas = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                Producto = "Glifosato",
                Dosis = 1,
                Unidad = "hectareas",
                CantidadProductoStock = 10
            }, SnapshotCompleto());

            Assert.True(conHectareas.Valido, conHectareas.Mensaje);
            Assert.Equal(5, conHectareas.Borrador.IdUnidadDosis);
        }

        [Fact]
        public void Validador_CultivoPorIdYProductosInvalidos_ResuelveOVacíaIds()
        {
            var porIdCultivo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                IdCultivo = 1
            }, SnapshotCompleto());

            Assert.True(porIdCultivo.Valido, porIdCultivo.Mensaje);
            Assert.Equal(1, porIdCultivo.Borrador.IdCultivo);
            Assert.Equal("Soja", porIdCultivo.Borrador.Cultivo);

            var fertDesconocido = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Fertilizacion",
                Lote = "Lote 3",
                Producto = "Inexistente",
                Dosis = 1
            }, SnapshotCompleto());

            Assert.False(fertDesconocido.Valido);
            Assert.Null(fertDesconocido.Borrador.IdProducto);

            var pulvIdInexistente = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                IdProducto = 99,
                Dosis = 1
            }, SnapshotCompleto());

            Assert.False(pulvIdInexistente.Valido);
            Assert.Null(pulvIdInexistente.Borrador.IdProducto);
        }

        [Fact]
        public void Validador_ProductoDuplicadoYStockSinCatalogo_InformaAmbiguedad()
        {
            var snapDuplicado = SnapshotCompleto(productos: new List<Catalogo>
            {
                new() { Id = 1, Nombre = "Glifosato" },
                new() { Id = 2, Nombre = "GLIFOSATO" }
            });
            var duplicado = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                Producto = "Glifosato",
                Dosis = 1
            }, snapDuplicado);

            Assert.False(duplicado.Valido);
            Assert.Contains("más de un producto", duplicado.Mensaje);

            var snapSinCatalogo = SnapshotCompleto(
                productos: new List<Catalogo>(),
                productosStock: new List<Producto>
                {
                    new() { Id = 3, Nombre = "Glifosato", IdCatalogo = 7, Activo = true }
                });
            var stockSinCatalogo = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Pulverizacion",
                Lote = "Lote 3",
                Producto = "Glifosato",
                Dosis = 1
            }, snapSinCatalogo);

            Assert.False(stockSinCatalogo.Valido);
            Assert.Contains("No encontramos el producto", stockSinCatalogo.Mensaje);
        }

        [Fact]
        public void Validador_MensajesPreviosEnBlanco_SeIgnoranYSiguenValidos()
        {
            var result = CapturaBorradorValidador.Validar(new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = "Otros",
                Costo = 10m,
                Faltantes = new List<string> { "   " },
                Ambiguedades = new List<string> { "" }
            }, SnapshotCompleto());

            Assert.True(result.Valido, result.Mensaje);
            Assert.Empty(result.Borrador.Faltantes);
            Assert.Empty(result.Borrador.Ambiguedades);
        }
    }
}
