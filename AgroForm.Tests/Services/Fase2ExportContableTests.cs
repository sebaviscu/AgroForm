using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ExportContableTests : ServiceTestBase
    {
        private ExportContableService CrearServicio(IUserContext? userContext = null, IUnitOfWork? unitOfWork = null)
        {
            return new ExportContableService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ExportContableService>.Instance,
                userContext ?? GetService<IUserContext>());
        }

        private static string LeerCsv(ExportContableArchivoDto archivo)
        {
            return Encoding.UTF8.GetString(archivo.Contenido, 3, archivo.Contenido.Length - 3);
        }

        private static Dictionary<string, string> LeerXlsx(ExportContableArchivoDto archivo)
        {
            var entradas = new Dictionary<string, string>(StringComparer.Ordinal);
            using var memoria = new MemoryStream(archivo.Contenido);
            using var zip = new ZipArchive(memoria, ZipArchiveMode.Read);
            foreach (var entrada in zip.Entries)
            {
                using var stream = entrada.Open();
                using var reader = new StreamReader(stream, Encoding.UTF8);
                entradas[entrada.FullName] = reader.ReadToEnd();
            }
            return entradas;
        }

        private static decimal LeerCeldaNumerica(string xmlHoja, string referencia)
        {
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var hoja = XDocument.Parse(xmlHoja);
            var celda = hoja.Descendants(ns + "c")
                .FirstOrDefault(c => (string?)c.Attribute("r") == referencia);
            Assert.NotNull(celda);
            Assert.Null(celda!.Attribute("t"));
            var valor = celda.Element(ns + "v");
            Assert.NotNull(valor);
            return decimal.Parse(valor!.Value, NumberStyles.Number, CultureInfo.InvariantCulture);
        }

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
                Nombre = "Otra campaña",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });

            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });
            await AddTestDataAsync(new Campo { Id = 3, Nombre = "Campo Sur", IdLicencia = 1 });

            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdCampania = 1, IdLicencia = 1, SuperficieHectareas = 10 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, IdCampania = 1, IdLicencia = 1, SuperficieHectareas = 5 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote Ajeno", IdCampo = 2, IdCampania = 2, IdLicencia = 2 });
            await AddTestDataAsync(new Lote { Id = 4, Nombre = "Lote Sur", IdCampo = 3, IdCampania = 1, IdLicencia = 1 });

            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maíz", IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 1, IdLote = 1, IdCultivo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 2, IdLote = 2, IdCultivo = 2, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 3, IdLote = 4, IdCultivo = 1, IdCampania = 1, IdLicencia = 1 });
        }

        private async Task SembrarDatosCompletosAsync()
        {
            await SembrarBaseAsync();

            var fecha = new DateTime(2026, 12, 20);
            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                TipoGasto = TipoGastoEnum.Insumos,
                Observacion = "Obs; con \"comillas\"",
                Fecha = new DateOnly(2026, 12, 1),
                CostoARS = 1500.50m,
                CostoUSD = 1.50m,
                IdMoneda = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto de otra campaña",
                Fecha = new DateOnly(2026, 11, 1),
                CostoARS = 999m,
                CostoUSD = 1m,
                IdMoneda = 1,
                IdCampania = 3,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 3,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto AJENO licencia",
                Fecha = new DateOnly(2026, 12, 1),
                CostoARS = 888m,
                CostoUSD = 1m,
                IdMoneda = 1,
                IdCampania = 2,
                IdLicencia = 2
            });

            await AddTestDataAsync(new Producto
            {
                Id = 10,
                Nombre = "Glifosato 62%",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "SENASA-12345",
                PrincipioActivo = "Glifosato",
                CarenciaDias = 7,
                PeriodoReingresoHoras = 24,
                IdLicencia = 1
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 20,
                Fecha = new DateOnly(2026, 12, 2),
                Proveedor = "AgroProveedor",
                NumeroComprobante = "A-0001",
                NumeroRemito = "REM-777",
                FechaRemito = new DateOnly(2026, 12, 3),
                Total = 1000m,
                TotalARS = 1000m,
                TotalUSD = 1m,
                IdMoneda = 1,
                IdCampania = 1,
                IdDeposito = 1,
                IdGasto = 1,
                IdLicencia = 1,
                Detalles = new List<CompraProductoDetalle>
                {
                    new()
                    {
                        Id = 30,
                        IdProducto = 10,
                        Cantidad = 2m,
                        PrecioUnitario = 500m,
                        Subtotal = 1000m,
                        IdLicencia = 1
                    }
                }
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 21,
                Fecha = new DateOnly(2026, 12, 4),
                Proveedor = "Sin detalle",
                Total = 50m,
                TotalARS = 50m,
                TotalUSD = 0.05m,
                IdMoneda = 1,
                IdCampania = 1,
                IdDeposito = 1,
                IdLicencia = 1
            });

            await AddTestDataAsync(new VentaGrano
            {
                Id = 40,
                Fecha = new DateOnly(2026, 12, 10),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = 1,
                Cantidad = 10m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 10m,
                PrecioTonelada = 100m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m,
                TotalARS = 1000m,
                TotalUSD = 100m,
                IdMoneda = 1,
                Comprador = "Comprador Soja",
                Observacion = "Venta principal",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 41,
                Fecha = new DateOnly(2026, 12, 11),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = null,
                Cantidad = 5m,
                Unidad = UnidadVentaGrano.Kilogramo,
                CantidadToneladas = 5m,
                PrecioTonelada = 50m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 50000m,
                PrecioToneladaUSD = 50m,
                TotalARS = 500m,
                TotalUSD = 50m,
                IdMoneda = 2,
                Comprador = "Venta campaña",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 42,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = 1,
                Cantidad = 99m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 99m,
                PrecioTonelada = 100m,
                PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m,
                TotalARS = 99999m,
                TotalUSD = 99999m,
                IdMoneda = 1,
                Comprador = "ANULADA",
                Anulada = true,
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 43,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 3,
                IdCultivo = 1,
                IdLote = null,
                Cantidad = 7m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 7m,
                PrecioTonelada = 10m,
                PrecioToneladaARS = 10000m,
                PrecioToneladaUSD = 10m,
                TotalARS = 7000m,
                TotalUSD = 70m,
                IdMoneda = 1,
                Comprador = "OTRA CAMPANA",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 44,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 2,
                IdCultivo = 1,
                IdLote = 3,
                Cantidad = 1m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 1m,
                PrecioTonelada = 10m,
                PrecioToneladaARS = 10000m,
                PrecioToneladaUSD = 10m,
                TotalARS = 10000m,
                TotalUSD = 100m,
                IdMoneda = 1,
                Comprador = "AJENA LICENCIA",
                IdLicencia = 2
            });

            await AddTestDataAsync(new Siembra
            {
                Id = 50,
                Fecha = fecha,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                Costo = 100m,
                CostoARS = 1000m,
                CostoUSD = 1m,
                Observacion = "Siembra directa",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Riego
            {
                Id = 51,
                Fecha = fecha.AddDays(1),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 200m,
                CostoUSD = 0.2m,
                Observacion = "Riego 1",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 52,
                Fecha = fecha.AddDays(2),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 300m,
                CostoUSD = 0.3m,
                Observacion = "Urea",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 53,
                Fecha = fecha.AddDays(3),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 2,
                CostoARS = 400m,
                CostoUSD = 0.4m,
                Observacion = "Pulverización",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Monitoreo
            {
                Id = 54,
                Fecha = fecha.AddDays(4),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 50m,
                CostoUSD = 0.05m,
                Observacion = "Monitoreo",
                IdLicencia = 1
            });
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 55,
                Fecha = fecha.AddDays(5),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 60m,
                CostoUSD = 0.06m,
                Observacion = "Análisis",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 56,
                Fecha = fecha.AddDays(6),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 70m,
                CostoUSD = 0.07m,
                Observacion = "Cosecha",
                IdLicencia = 1
            });
            await AddTestDataAsync(new OtraLabor
            {
                Id = 57,
                Fecha = fecha.AddDays(7),
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 80m,
                CostoUSD = 0.08m,
                Observacion = "Otra",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 58,
                Fecha = fecha.AddDays(8),
                IdCampania = 1,
                IdLote = 2,
                IdCicloCultivo = 2,
                IdMoneda = 1,
                CostoARS = 90m,
                CostoUSD = 0.09m,
                Observacion = "Acopio",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 59,
                Fecha = fecha.AddDays(9),
                IdCampania = 1,
                IdLote = 4,
                IdCicloCultivo = 3,
                IdMoneda = 1,
                CostoARS = 5000m,
                CostoUSD = 5m,
                Observacion = "Lote Sur",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 60,
                Fecha = fecha.AddDays(10),
                IdCampania = 1,
                IdLote = 3,
                IdCicloCultivo = 1,
                IdMoneda = 1,
                CostoARS = 8888m,
                CostoUSD = 8m,
                Observacion = "AJENA",
                IdLicencia = 2
            });
        }

        [Fact]
        public async Task GenerarCsvAsync_SinLicencia_DevuelveNoLicense()
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var service = CrearServicio(user.Object);

            var result = await service.GenerarCsvAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        [Fact]
        public async Task GenerarCsvAsync_ValidacionesDeFiltros_DevuelveErrores()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var campaniaInvalida = await service.GenerarCsvAsync(0);
            Assert.False(campaniaInvalida.Success);
            Assert.Equal("VALIDATION_ERROR", campaniaInvalida.ErrorCode);

            var campoInvalido = await service.GenerarCsvAsync(1, 0);
            Assert.Equal("VALIDATION_ERROR", campoInvalido.ErrorCode);

            var loteInvalido = await service.GenerarCsvAsync(1, null, 0);
            Assert.Equal("VALIDATION_ERROR", loteInvalido.ErrorCode);

            var campaniaInexistente = await service.GenerarCsvAsync(999);
            Assert.False(campaniaInexistente.Success);
            Assert.Equal("NOT_FOUND", campaniaInexistente.ErrorCode);
            Assert.Contains("campaña", campaniaInexistente.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            var campaniaAjena = await service.GenerarCsvAsync(2);
            Assert.False(campaniaAjena.Success);
            Assert.Equal("NOT_FOUND", campaniaAjena.ErrorCode);

            var campoInexistente = await service.GenerarCsvAsync(1, 999);
            Assert.Equal("NOT_FOUND", campoInexistente.ErrorCode);

            var campoAjeno = await service.GenerarCsvAsync(1, 2);
            Assert.Equal("NOT_FOUND", campoAjeno.ErrorCode);

            var loteInexistente = await service.GenerarCsvAsync(1, null, 999);
            Assert.Equal("NOT_FOUND", loteInexistente.ErrorCode);

            var loteDeOtraCampania = await service.GenerarCsvAsync(1, null, 3);
            Assert.Equal("NOT_FOUND", loteDeOtraCampania.ErrorCode);
            Assert.Contains("campaña", loteDeOtraCampania.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            var loteDeOtroCampo = await service.GenerarCsvAsync(1, 1, 4);
            Assert.False(loteDeOtroCampo.Success);
            Assert.Equal("NOT_FOUND", loteDeOtroCampo.ErrorCode);
            Assert.Contains("campo", loteDeOtroCampo.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarCsvAsync_CampaniaCompleta_IncluyeSeccionesYConciliaTotales()
        {
            await SembrarDatosCompletosAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var archivo = result.Data!;
            Assert.Equal(0xEF, archivo.Contenido[0]);
            Assert.Equal(0xBB, archivo.Contenido[1]);
            Assert.Equal(0xBF, archivo.Contenido[2]);
            Assert.StartsWith("exportacion_contable_2026_27_", archivo.NombreArchivo);
            Assert.EndsWith(".csv", archivo.NombreArchivo);
            Assert.Equal("text/csv; charset=utf-8", archivo.ContentType);

            var csv = LeerCsv(archivo);
            Assert.Contains("Campaña;2026/27", csv);
            Assert.Contains("Campo;Todos", csv);
            Assert.Contains("Lote;Todos", csv);
            Assert.Contains("Alcance gastos y compras;Campaña completa (no se imputan por campo/lote)", csv);
            Assert.Contains("Alcance labores y ventas;Campaña completa", csv);
            Assert.Contains("Nota: los gastos y compras corresponden a la campaña completa y no se imputan por campo/lote.", csv);
            Assert.DoesNotContain("Nota: las labores y ventas listadas están filtradas", csv);
            Assert.Contains("GASTOS", csv);
            Assert.Contains("COMPRAS", csv);
            Assert.Contains("VENTAS DE GRANOS", csv);
            Assert.Contains("LABORES", csv);
            Assert.Contains("TOTALES", csv);
            Assert.Contains("TOTALES POR CULTIVO", csv);

            // Escape de comillas y punto y coma.
            Assert.Contains("\"Obs; con \"\"comillas\"\"\"", csv);
            // Remito y datos SENASA de compras.
            Assert.Contains("REM-777", csv);
            Assert.Contains("03/12/2026", csv);
            Assert.Contains("Glifosato 62%", csv);
            Assert.Contains("SENASA-12345", csv);
            Assert.Contains("Glifosato", csv);
            Assert.Contains("CarenciaDias", csv);
            Assert.Contains("Sin detalle", csv);
            // Ventas: no anuladas, incluye campaña sin lote y excluye otras campañas/licencias.
            Assert.Contains("Comprador Soja", csv);
            Assert.Contains("Venta campaña", csv);
            Assert.DoesNotContain("ANULADA", csv);
            Assert.DoesNotContain("OTRA CAMPANA", csv);
            Assert.DoesNotContain("AJENA LICENCIA", csv);
            Assert.DoesNotContain("Gasto AJENO", csv);
            Assert.DoesNotContain("Lote Ajeno", csv);
            // Labores de todos los tipos.
            foreach (var tipo in new[]
            {
                "Siembra", "Riego", "Fertilización", "Pulverización",
                "Monitoreo", "Análisis de suelo", "Cosecha", "Otras labores", "Acopio"
            })
            {
                Assert.Contains(tipo, csv);
            }

            // Totales: labores 1000+200+300+400+50+60+70+80+90+5000 = 7250
            // gastos 1500,50; compras informativas 1050,00; ingresos 1500,00;
            // costos 8750,50; margen real -7250,50.
            Assert.Contains("Total labores;7250,00;", csv);
            Assert.Contains("Total gastos;1500,50;", csv);
            Assert.Contains("Total compras (informativo, ya incluidas en gastos);1050,00;", csv);
            Assert.Contains("Total costos (labores + gastos);8750,50;", csv);
            Assert.Contains("Total ingresos;1500,00;", csv);
            Assert.Contains("Margen real;-7250,50;", csv);
            Assert.Contains("Cantidad de ventas;2", csv);
            Assert.Contains("Toneladas vendidas;15,00", csv);
            Assert.Contains("Soja;", csv);
            Assert.Contains("Maíz;", csv);
            Assert.Contains("General (gastos);", csv);
        }

        [Fact]
        public async Task GenerarCsvAsync_FiltroCampo_AcotaLaboresYVentasAlCampo()
        {
            await SembrarDatosCompletosAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(1, idCampo: 1);

            Assert.True(result.Success, result.ErrorMessage);
            var csv = LeerCsv(result.Data!);
            Assert.Contains("Campo;Campo Norte", csv);
            Assert.Contains("Lote 1", csv);
            Assert.Contains("Lote 2", csv);
            Assert.Contains("Alcance labores y ventas;Filtrados por campo/lote seleccionado (ventas sin lote excluidas)", csv);
            Assert.Contains("Nota: las labores y ventas listadas están filtradas por campo/lote; las ventas sin lote se excluyen.", csv);
            Assert.DoesNotContain("Lote Sur", csv);
            // La venta sin lote es de nivel campaña y no se imputa al campo.
            Assert.Contains("Comprador Soja", csv);
            Assert.DoesNotContain("Venta campaña", csv);
            // Gastos y compras siguen siendo de campaña.
            Assert.Contains("Obs; con \"\"comillas\"\"\"", csv);
            Assert.Contains("REM-777", csv);
            // Labores: excluye Lote Sur (5000) => 2250.
            Assert.Contains("Total labores;2250,00;", csv);
            Assert.Contains("Total ingresos;1000,00;", csv);
        }

        [Fact]
        public async Task GenerarCsvAsync_FiltroLote_AcotaALoteSeleccionado()
        {
            await SembrarDatosCompletosAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(1, idCampo: 1, idLote: 1);

            Assert.True(result.Success, result.ErrorMessage);
            var csv = LeerCsv(result.Data!);
            Assert.Contains("Campo;Campo Norte", csv);
            Assert.Contains("Lote;Lote 1", csv);
            Assert.Contains("Lote 1", csv);
            Assert.DoesNotContain("Lote 2", csv);
            Assert.DoesNotContain("Lote Sur", csv);
            Assert.Contains("Comprador Soja", csv);
            Assert.DoesNotContain("Venta campaña", csv);
            // Labores del lote 1: 1000+200+300+400+50+60+70+80 = 2160
            Assert.Contains("Total labores;2160,00;", csv);
            Assert.Contains("Total ingresos;1000,00;", csv);
        }

        [Fact]
        public async Task GenerarCsvAsync_CampaniaSinDatos_GeneraCsvConCeros()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(3);

            Assert.True(result.Success, result.ErrorMessage);
            var csv = LeerCsv(result.Data!);
            Assert.Contains("Campaña;Otra campaña", csv);
            Assert.Contains("Total labores;0,00;0,00", csv);
            Assert.Contains("Total gastos;0,00;0,00", csv);
            Assert.Contains("Total ingresos;0,00;0,00", csv);
            Assert.Contains("Margen real;0,00;0,00", csv);
            Assert.DoesNotContain("General (gastos)", csv);
            Assert.DoesNotContain("Soja;", csv);
        }

        [Fact]
        public async Task GenerarCsvAsync_CampoConLotesEnOtraCampania_NoExponeDatosAjenos()
        {
            await SembrarDatosCompletosAsync();
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(1, idCampo: 3);

            Assert.True(result.Success, result.ErrorMessage);
            var csv = LeerCsv(result.Data!);
            Assert.Contains("Campo;Campo Sur", csv);
            Assert.Contains("Lote Sur", csv);
            Assert.DoesNotContain("Lote 1", csv);
            Assert.DoesNotContain("Lote 2", csv);
            Assert.DoesNotContain("AJENA", csv);
        }

        [Fact]
        public async Task GenerarCsvAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Campania>())
                .Throws(new InvalidOperationException("boom"));
            var service = CrearServicio(unitOfWork: unitOfWork.Object);

            var result = await service.GenerarCsvAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GenerarCsvAsync_Cancelacion_SePropaga()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Campania>())
                .Throws(new OperationCanceledException());
            var service = CrearServicio(unitOfWork: unitOfWork.Object);

            await Assert.ThrowsAsync<OperationCanceledException>(() => service.GenerarCsvAsync(1));
        }

        [Fact]
        public async Task GenerarXlsxAsync_CampaniaCompleta_GeneraOoxmlConHojasYValoresNumericos()
        {
            await SembrarDatosCompletosAsync();
            var service = CrearServicio();

            var result = await service.GenerarXlsxAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var archivo = result.Data!;
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", archivo.ContentType);
            Assert.StartsWith("exportacion_contable_2026_27_", archivo.NombreArchivo);
            Assert.EndsWith(".xlsx", archivo.NombreArchivo);

            var entradas = LeerXlsx(archivo);
            Assert.Contains("[Content_Types].xml", entradas.Keys);
            Assert.Contains("_rels/.rels", entradas.Keys);
            Assert.Contains("xl/workbook.xml", entradas.Keys);
            Assert.Contains("xl/_rels/workbook.xml.rels", entradas.Keys);
            Assert.Contains("xl/styles.xml", entradas.Keys);
            Assert.Equal(8, entradas.Keys.Count(k => k.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)));
            foreach (var xml in entradas.Values)
            {
                Assert.NotNull(XDocument.Parse(xml));
            }

            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var workbook = XDocument.Parse(entradas["xl/workbook.xml"]);
            var nombres = workbook.Descendants(ns + "sheet")
                .Select(e => (string)e.Attribute("name")!)
                .ToList();
            Assert.Equal(new[]
            {
                "Metadatos", "Gastos", "Compras", "Ventas", "Labores", "Totales", "Resultados", "TotalesPorCultivo"
            }, nombres);
            Assert.All(nombres, nombre =>
            {
                Assert.InRange(nombre.Length, 1, 31);
                Assert.DoesNotContain(":", nombre);
                Assert.DoesNotContain("/", nombre);
                Assert.DoesNotContain("\\", nombre);
                Assert.DoesNotContain("?", nombre);
                Assert.DoesNotContain("*", nombre);
                Assert.DoesNotContain("[", nombre);
                Assert.DoesNotContain("]", nombre);
            });

            var metadatosXml = entradas["xl/worksheets/sheet1.xml"];
            Assert.Contains("2026/27", metadatosXml);
            Assert.Contains("Campaña completa (no se imputan por campo/lote)", metadatosXml);
            Assert.Contains("Las compras se listan como detalle informativo", metadatosXml);

            var gastosXml = entradas["xl/worksheets/sheet2.xml"];
            Assert.Contains("t=\"inlineStr\"", gastosXml);
            Assert.Contains("Obs; con &quot;comillas&quot;", gastosXml);
            Assert.DoesNotContain("<f>", gastosXml);
            Assert.DoesNotContain("<f ", gastosXml);
            Assert.Equal(1500.50m, LeerCeldaNumerica(gastosXml, "F2"));

            var comprasXml = entradas["xl/worksheets/sheet3.xml"];
            Assert.Contains("REM-777", comprasXml);
            Assert.Contains("SENASA-12345", comprasXml);
            Assert.Contains("Sin detalle", comprasXml);

            var ventasXml = entradas["xl/worksheets/sheet4.xml"];
            Assert.Contains("Comprador Soja", ventasXml);
            Assert.Contains("Venta campaña", ventasXml);
            Assert.DoesNotContain("ANULADA", ventasXml);

            var laboresXml = entradas["xl/worksheets/sheet5.xml"];
            Assert.Contains("Siembra", laboresXml);
            Assert.Contains("Acopio", laboresXml);
            Assert.Contains("Lote Sur", laboresXml);

            var totalesXml = entradas["xl/worksheets/sheet6.xml"];
            Assert.Equal(7250m, LeerCeldaNumerica(totalesXml, "B2"));
            Assert.Equal(1500.50m, LeerCeldaNumerica(totalesXml, "B3"));
            Assert.Equal(1050m, LeerCeldaNumerica(totalesXml, "B4"));
            Assert.Equal(8750.50m, LeerCeldaNumerica(totalesXml, "B5"));
            Assert.Equal(1500m, LeerCeldaNumerica(totalesXml, "B6"));
            Assert.Equal(-7250.50m, LeerCeldaNumerica(totalesXml, "B7"));
            Assert.Contains("Campaña completa (no se imputa por campo/lote)", totalesXml);
            Assert.Contains("compras no se suman dos veces", totalesXml);

            var resultadosXml = entradas["xl/worksheets/sheet7.xml"];
            Assert.Equal(2, (int)LeerCeldaNumerica(resultadosXml, "B2"));
            Assert.Equal(15m, LeerCeldaNumerica(resultadosXml, "B3"));

            var cultivoXml = entradas["xl/worksheets/sheet8.xml"];
            Assert.Contains("Soja", cultivoXml);
            Assert.Contains("Maíz", cultivoXml);
            Assert.Contains("General (gastos)", cultivoXml);
        }

        [Fact]
        public async Task GenerarXlsxAsync_TextoConFormula_QuedaComoTextoYNoComoFormula()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Gasto
            {
                Id = 90,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "=SUMA(A1:A2)",
                Fecha = new DateOnly(2026, 12, 1),
                CostoARS = 1m,
                CostoUSD = 0.01m,
                IdMoneda = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await CrearServicio().GenerarXlsxAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var gastosXml = LeerXlsx(result.Data!)["xl/worksheets/sheet2.xml"];
            Assert.Contains("t=\"inlineStr\"", gastosXml);
            Assert.Contains("=SUMA(A1:A2)", gastosXml);
            Assert.DoesNotContain("<f>", gastosXml);
            Assert.DoesNotContain("<f ", gastosXml);
        }

        [Fact]
        public async Task GenerarXlsxAsync_SinDatos_GeneraHojasConCeros()
        {
            await SembrarBaseAsync();
            var result = await CrearServicio().GenerarXlsxAsync(3);

            Assert.True(result.Success, result.ErrorMessage);
            var entradas = LeerXlsx(result.Data!);
            Assert.Equal(8, entradas.Keys.Count(k => k.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)));
            var totalesXml = entradas["xl/worksheets/sheet6.xml"];
            Assert.Equal(0m, LeerCeldaNumerica(totalesXml, "B2"));
            Assert.Equal(0m, LeerCeldaNumerica(totalesXml, "B3"));
            Assert.Equal(0m, LeerCeldaNumerica(totalesXml, "B6"));
            Assert.Equal(0m, LeerCeldaNumerica(totalesXml, "B7"));
            Assert.Contains("Otra campaña", entradas["xl/worksheets/sheet1.xml"]);
            Assert.DoesNotContain("Soja", entradas["xl/worksheets/sheet8.xml"]);
        }

        [Fact]
        public async Task GenerarPdfAsync_CampaniaCompleta_GeneraPdfValido()
        {
            await SembrarDatosCompletosAsync();
            var result = await CrearServicio().GenerarPdfAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            var archivo = result.Data!;
            Assert.Equal("application/pdf", archivo.ContentType);
            Assert.StartsWith("exportacion_contable_2026_27_", archivo.NombreArchivo);
            Assert.EndsWith(".pdf", archivo.NombreArchivo);
            Assert.True(archivo.Contenido.Length > 1000);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(archivo.Contenido, 0, 5));
        }

        [Fact]
        public async Task GenerarPdfAsync_SinDatosYSanitizaTextos_GeneraPdfValido()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Campania
            {
                Id = 4,
                Nombre = "Campaña <Soja> & \"2026\" – ñ",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });

            var result = await CrearServicio().GenerarPdfAsync(4);

            Assert.True(result.Success, result.ErrorMessage);
            var archivo = result.Data!;
            Assert.Equal("application/pdf", archivo.ContentType);
            Assert.EndsWith(".pdf", archivo.NombreArchivo);
            Assert.True(archivo.Contenido.Length > 500);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(archivo.Contenido, 0, 5));
        }

        [Fact]
        public async Task GenerarXlsxYPdfAsync_ErrorDeBaseYCancelacion_SePropaga()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Campania>())
                .Throws(new InvalidOperationException("boom"));
            var service = CrearServicio(unitOfWork: unitOfWork.Object);

            var xlsx = await service.GenerarXlsxAsync(1);
            Assert.False(xlsx.Success);
            Assert.Equal("DATABASE_ERROR", xlsx.ErrorCode);
            var pdf = await service.GenerarPdfAsync(1);
            Assert.False(pdf.Success);
            Assert.Equal("DATABASE_ERROR", pdf.ErrorCode);

            var canceled = new Mock<IUnitOfWork>();
            canceled.Setup(u => u.Repository<Campania>())
                .Throws(new OperationCanceledException());
            var serviceCancelado = CrearServicio(unitOfWork: canceled.Object);

            await Assert.ThrowsAsync<OperationCanceledException>(() => serviceCancelado.GenerarXlsxAsync(1));
            await Assert.ThrowsAsync<OperationCanceledException>(() => serviceCancelado.GenerarPdfAsync(1));
        }
    }
}
