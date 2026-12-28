using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de ramas de sanitizacion/escape de los writers contables
    /// y del bloqueo por falla de auditoria en ExportContableService.
    /// </summary>
    public class Fase2CoberturaExportWritersTests
    {
        private static ExportContableDataset DatasetMinimo(bool filtrado = false) => new()
        {
            IdCampania = 1,
            IdCampo = filtrado ? 1 : null,
            CampaniaNombre = "2026/27",
            CampoNombre = filtrado ? "Campo Norte" : null,
            LoteNombre = null,
            Generado = new DateTime(2026, 12, 27, 10, 30, 0),
            Slug = "2026_27",
            Gastos = new List<ExportContableGastoFila>
            {
                new()
                {
                    Tipo = "Otros",
                    Fecha = new DateOnly(2026, 12, 1),
                    Observacion = "=CMD()\tlinea1\nlinea2\r",
                    Moneda = "ARS",
                    Costo = null,
                    CostoARS = 10.5m,
                    CostoUSD = null
                }
            },
            Compras = new List<ExportContableCompraFila>
            {
                new()
                {
                    Fecha = new DateOnly(2026, 12, 2),
                    Proveedor = "+1+1",
                    NumeroComprobante = "@SUM(A1)",
                    NumeroRemito = null,
                    FechaRemito = null,
                    Producto = "-2",
                    Cantidad = 2m,
                    PrecioUnitario = 5m,
                    Subtotal = 10m,
                    TotalARS = 10m,
                    TotalUSD = 0.01m,
                    Moneda = "ARS",
                    IdGasto = null
                }
            },
            Ventas = new List<ExportContableVentaFila>
            {
                new()
                {
                    Fecha = new DateOnly(2026, 12, 3),
                    Cultivo = "Soja",
                    Lote = null,
                    Campo = null,
                    Cantidad = 10m,
                    Unidad = "Tonelada",
                    CantidadToneladas = 10m,
                    PrecioTonelada = 100m,
                    Moneda = "ARS",
                    PrecioToneladaARS = 100m,
                    PrecioToneladaUSD = 1m,
                    TipoCambio = 100m,
                    TotalARS = 1000m,
                    TotalUSD = 10m,
                    Comprador = "=1+1",
                    Observacion = "Obs con ; y \"comillas\""
                }
            },
            Labores = new List<ExportContableLaborFila>
            {
                new()
                {
                    Tipo = "Siembra",
                    Fecha = new DateTime(2026, 12, 4),
                    Cultivo = null,
                    Lote = "Lote 1",
                    Campo = "Campo Norte",
                    Moneda = "ARS",
                    Costo = null,
                    CostoARS = null,
                    CostoUSD = null,
                    Observacion = "control\u0001fin"
                }
            },
            Totales = new ExportContableTotales
            {
                LaboresARS = 0m,
                GastosARS = 10.5m,
                CostosARS = 10.5m,
                IngresosARS = 1000m,
                MargenRealARS = 989.5m
            },
            Resultados = new ExportContableResultados
            {
                CantidadVentas = 1,
                ToneladasVendidas = 10m
            },
            TotalesPorCultivo = new List<ExportContableCultivoTotales>
            {
                new() { Cultivo = "Soja", IngresosARS = 1000m, GastosARS = 10m }
            }
        };

        [Fact]
        public void CsvWriter_EscapaFormulasComillasSaltosYConservaNegativosNumericos()
        {
            Assert.Equal(string.Empty, ExportContableCsvWriter.EscaparCsv(null));
            Assert.Equal(string.Empty, ExportContableCsvWriter.EscaparCsv(string.Empty));
            Assert.Equal("'=1+1", ExportContableCsvWriter.EscaparCsv("=1+1"));
            Assert.Equal("'+SUM(A1)", ExportContableCsvWriter.EscaparCsv("+SUM(A1)"));
            Assert.Equal("'@SUM(A1)", ExportContableCsvWriter.EscaparCsv("@SUM(A1)"));
            Assert.Equal("'=SUMA(A1:A2)", ExportContableCsvWriter.EscaparCsv("=SUMA(A1:A2)"));
            Assert.Equal("-5,50", ExportContableCsvWriter.EscaparCsv("-5,50"));
            Assert.Equal("-5.50", ExportContableCsvWriter.EscaparCsv("-5.50"));
            Assert.Equal("'@texto", ExportContableCsvWriter.EscaparCsv("@texto"));
            Assert.Equal("\"a;b\"", ExportContableCsvWriter.EscaparCsv("a;b"));
            Assert.Equal("\"a\"\"b\"", ExportContableCsvWriter.EscaparCsv("a\"b"));
            Assert.Equal("\"a\nb\"", ExportContableCsvWriter.EscaparCsv("a\nb"));
            Assert.Equal("\"a\rb\"", ExportContableCsvWriter.EscaparCsv("a\rb"));
            Assert.Equal("normal", ExportContableCsvWriter.EscaparCsv("normal"));
            Assert.Equal(string.Empty, ExportContableCsvWriter.Numero((decimal?)null));
            Assert.Equal("1234,50", ExportContableCsvWriter.Numero(1234.5m));
        }

        [Fact]
        public void CsvWriter_Filtrado_IncluyeNotaDeAlcanceYEscapaCamposNulos()
        {
            var csv = Encoding.UTF8.GetString(
                ExportContableCsvWriter.Generar(DatasetMinimo(filtrado: true)), 3,
                ExportContableCsvWriter.Generar(DatasetMinimo(filtrado: true)).Length - 3);

            Assert.Contains("Alcance labores y ventas;Filtrados por campo/lote seleccionado (ventas sin lote excluidas)", csv);
            Assert.Contains("Nota: las labores y ventas listadas están filtradas por campo/lote; las ventas sin lote se excluyen.", csv);
            Assert.Contains("Campo;Campo Norte", csv);
            Assert.Contains("Lote;Todos", csv);
            // Formulas neutralizadas y celdas nulas vacias.
            Assert.Contains("'+1+1", csv);
            Assert.Contains("'@SUM(A1)", csv);
            Assert.Contains(";'+1+1;'@SUM(A1);;;-2;", csv);
            Assert.Contains("'=1+1", csv);
            Assert.Contains("\"Obs con ; y \"\"comillas\"\"\"", csv);
            Assert.Contains("10,50;", csv);
            Assert.Contains("control fin", csv.Replace("\u0001", " "));
        }

        [Fact]
        public void XlsxWriter_SanitizaCaracteresDeControlYEscapaXml()
        {
            var data = new ExportContableDataset
            {
                CampaniaNombre = "Campaña <Soja> & \"2026\"",
                Generado = new DateTime(2026, 12, 27, 10, 30, 0),
                Gastos = new List<ExportContableGastoFila>
                {
                    new()
                    {
                        Tipo = "Otros",
                        Fecha = new DateOnly(2026, 12, 1),
                        Observacion = "a\tb\nc\rd\u0001e\uFFFEf\uFFFFg",
                        Moneda = "ARS",
                        CostoARS = 1m
                    }
                },
                Labores = new List<ExportContableLaborFila>
                {
                    new()
                    {
                        Tipo = "Siembra",
                        Fecha = new DateTime(2026, 12, 4),
                        Lote = "L1",
                        Campo = "C1",
                        Moneda = "ARS",
                        CostoARS = 2m,
                        Observacion = new string('x', 33000)
                    }
                }
            };

            var bytes = ExportContableXlsxWriter.Generar(data);
            using var memoria = new MemoryStream(bytes);
            using var zip = new ZipArchive(memoria, ZipArchiveMode.Read);
            var entradas = zip.Entries.ToDictionary(
                e => e.FullName,
                e =>
                {
                    using var stream = e.Open();
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    return reader.ReadToEnd();
                });

            foreach (var xml in entradas.Values)
                Assert.NotNull(XDocument.Parse(xml));

            var metadatos = entradas["xl/worksheets/sheet1.xml"];
            Assert.Contains("Campaña &lt;Soja&gt; &amp; &quot;2026&quot;", metadatos);

            var gastos = entradas["xl/worksheets/sheet2.xml"];
            Assert.Contains("a b c d", gastos);
            Assert.False(
                gastos.Any(c => char.IsControl(c)),
                "controles: " + string.Join(",", gastos.Where(c => char.IsControl(c)).Select(c => (int)c)));
            Assert.Contains("defg", gastos);

            var labores = entradas["xl/worksheets/sheet5.xml"];
            Assert.DoesNotContain(new string('x', 33000), labores);
            Assert.Contains(new string('x', 32767), labores);
        }

        [Fact]
        public void PdfWriter_Sanitizar_NormalizaUnicodeSaltosYControles()
        {
            Assert.Equal(string.Empty, ExportContablePdfWriter.Sanitizar(null));
            Assert.Equal(string.Empty, ExportContablePdfWriter.Sanitizar(string.Empty));
            Assert.Equal("a b c d", ExportContablePdfWriter.Sanitizar("a\tb\nc\rd"));
            Assert.Equal("a-b", ExportContablePdfWriter.Sanitizar("a\u2013b"));
            Assert.Equal("a-b", ExportContablePdfWriter.Sanitizar("a\u2014b"));
            Assert.Equal("'x'", ExportContablePdfWriter.Sanitizar("\u2018x\u2019"));
            Assert.Equal("\"x\"", ExportContablePdfWriter.Sanitizar("\u201Cx\u201D"));
            Assert.Equal("etc...", ExportContablePdfWriter.Sanitizar("etc\u2026"));
            Assert.Equal("a b", ExportContablePdfWriter.Sanitizar("a\u00A0b"));
            Assert.Equal("x?y", ExportContablePdfWriter.Sanitizar("x\u0001y"));
            Assert.Equal("x?y", ExportContablePdfWriter.Sanitizar("x\u0100y"));
            Assert.Equal("ñandú", ExportContablePdfWriter.Sanitizar("ñandú"));

            var filtrado = ExportContablePdfWriter.Generar(DatasetMinimo(filtrado: true));
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(filtrado, 0, 5));
            var sinDatos = ExportContablePdfWriter.Generar(new ExportContableDataset
            {
                CampaniaNombre = "Vacía",
                Generado = new DateTime(2026, 12, 27),
                TotalesPorCultivo = new List<ExportContableCultivoTotales>()
            });
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(sinDatos, 0, 5));
        }

        // ============================================================
        // ExportContableService: falla/cancelacion de auditoria
        // ============================================================

        private sealed class UnitOfWorkAuditoriaFalla : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<Task<int>> _save;

            public UnitOfWorkAuditoriaFalla(IUnitOfWork inner, Func<Task<int>> save)
            {
                _inner = inner;
                _save = save;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => _save();
        }

        private sealed class ServiceHarness : ServiceTestBase
        {
            public IUnitOfWork Uow => GetService<IUnitOfWork>();
            public IUserContext UserContext => GetService<IUserContext>();

            public async Task SembrarCampaniaAsync()
            {
                await AddTestDataAsync(new Campania
                {
                    Id = 1,
                    IdLicencia = 1,
                    Nombre = "2026/27",
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
                });
            }
        }

        [Fact]
        public async Task ExportContableService_FallaAuditoria_DevuelveAuditErrorYNoDevuelveArchivo()
        {
            using var test = new ServiceHarness();
            await test.SembrarCampaniaAsync();
            var uowFalla = new UnitOfWorkAuditoriaFalla(
                test.Uow,
                () => throw new InvalidOperationException("auditoria caida"));
            var service = new ExportContableService(
                uowFalla,
                NullLogger<ExportContableService>.Instance,
                test.UserContext);

            var resultado = await service.GenerarCsvAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("AUDIT_ERROR", resultado.ErrorCode);
            Assert.Null(resultado.Data);
            Assert.Equal("No se pudo registrar la auditoría de la exportación contable.", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ExportContableService_CancelacionEnAuditoria_SePropaga()
        {
            using var test = new ServiceHarness();
            await test.SembrarCampaniaAsync();
            var uowCancel = new UnitOfWorkAuditoriaFalla(
                test.Uow,
                () => throw new OperationCanceledException());
            var service = new ExportContableService(
                uowCancel,
                NullLogger<ExportContableService>.Instance,
                test.UserContext);

            await Assert.ThrowsAsync<OperationCanceledException>(() => service.GenerarXlsxAsync(1));
        }
    }
}
