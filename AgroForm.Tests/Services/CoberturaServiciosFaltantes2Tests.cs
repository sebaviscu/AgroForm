using System.Reflection;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using iText.Layout.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PdfServiceCoberturaFaltanteTests
    {
        private readonly PdfService _pdfService = new();

        private static ReporteCierreCampania CrearReporteBase() => new()
        {
            IdLicencia = 1,
            IdCampania = 1,
            NombreCampania = "Campaña 2026",
            FechaInicio = new DateTime(2026, 1, 1),
            FechaFin = new DateTime(2026, 6, 30),
            FechaCreacion = new DateTime(2026, 6, 30),
            GastosPorCategoriaJson = "[]",
            ResumenPorCultivoJson = "[]",
            ResumenPorCampoJson = "[]",
            ResumenPorLoteJson = "[]",
            ResumenAcopioJson = "[]"
        };

        private static string ExtraerTexto(byte[] pdfBytes)
        {
            using var reader = new PdfReaderPlaceholder();
            return reader.Extract(pdfBytes);
        }

        private sealed class PdfReaderPlaceholder : IDisposable
        {
            public void Dispose() { }

            public string Extract(byte[] bytes)
            {
                using var reader = new iText.Kernel.Pdf.PdfReader(new MemoryStream(bytes));
                using var pdf = new iText.Kernel.Pdf.PdfDocument(reader);
                var texto = new StringBuilder();
                for (int pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
                {
                    texto.AppendLine(iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
                }
                return texto.ToString();
            }
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_LluviasVacioJSON_GeneraSinError()
        {
            var campos = new List<ResumenCampo>
            {
                new()
                {
                    IdCampo = 1,
                    NombreCampo = "Campo Sin Lluvias",
                    SuperficieHa = 10,
                    Lotes = new List<ResumenLote>()
                }
            };
            var reporte = CrearReporteBase();
            reporte.ResumenPorCampoJson = JsonSerializer.Serialize(campos);
            reporte.LluviasPorMesJson = string.Empty;

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTexto(result.Data!);
            Assert.Contains("CAMPO SIN LLUVIAS", texto);
            Assert.DoesNotContain("PRECIPITACIÓN MENSUAL", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_AcopiosConOverflowEnSuma_CapturaErrorSinRomperPdf()
        {
            var acopios = new List<ResumenAcopio>
            {
                new()
                {
                    TipoAcopio = "Silo",
                    Cultivo = "Trigo",
                    CantidadActualTn = 10,
                    CapacidadTotalTn = 20,
                    CostoARS = decimal.MaxValue,
                    CostoUSD = 0
                },
                new()
                {
                    TipoAcopio = "Silo",
                    Cultivo = "Trigo",
                    CantidadActualTn = 10,
                    CapacidadTotalTn = 20,
                    CostoARS = decimal.MaxValue,
                    CostoUSD = 0
                }
            };
            var reporte = CrearReporteBase();
            reporte.ResumenAcopioJson = JsonSerializer.Serialize(acopios);

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_LogoCorruptoConCabeceraValida_NoRompeElPdf()
        {
            var pngCorrupto = new byte[24];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(pngCorrupto, 0);
            pngCorrupto[8] = 0;
            pngCorrupto[9] = 0;
            pngCorrupto[10] = 0;
            pngCorrupto[11] = 13;
            pngCorrupto[12] = (byte)'I';
            pngCorrupto[13] = (byte)'H';
            pngCorrupto[14] = (byte)'D';
            pngCorrupto[15] = (byte)'R';
            pngCorrupto[19] = 1;
            pngCorrupto[23] = 1;

            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Logo Roto",
                LogoContenido = pngCorrupto
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporteBase(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
        }

        [Fact]
        public void HelpersPrivadosYClasesAuxiliares_SeEjecutanYSonAccesibles()
        {
            var tipo = typeof(PdfService);
            var instancia = new PdfService();

            var crearTarjeta = tipo.GetMethod("CrearTarjetaMetrica", BindingFlags.Instance | BindingFlags.NonPublic);
            var crearHeaderClima = tipo.GetMethod("CrearCeldaHeaderClima", BindingFlags.Instance | BindingFlags.NonPublic);
            var crearDatosClima = tipo.GetMethod("CrearCeldaDatosClima", BindingFlags.Instance | BindingFlags.NonPublic);
            var crearLluviaMensual = tipo.GetMethod("CrearCeldaLluviaMensual", BindingFlags.Instance | BindingFlags.NonPublic);
            var obtenerNombreMes = tipo.GetMethod("ObtenerNombreMes", BindingFlags.Instance | BindingFlags.NonPublic);
            var parsearColor = tipo.GetMethod("ParsearColorHex", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(crearTarjeta);
            Assert.NotNull(crearHeaderClima);
            Assert.NotNull(crearDatosClima);
            Assert.NotNull(crearLluviaMensual);
            Assert.NotNull(obtenerNombreMes);
            Assert.NotNull(parsearColor);

            Assert.NotNull(crearTarjeta!.Invoke(instancia, new object[] { "Título", "Valor" }));
            Assert.NotNull(crearHeaderClima!.Invoke(instancia, new object[] { "Ene" }));
            Assert.NotNull(crearDatosClima!.Invoke(instancia, new object[] { "10", TextAlignment.RIGHT }));
            Assert.NotNull(crearLluviaMensual!.Invoke(instancia, new object[] { "10", TextAlignment.LEFT }));

            Assert.Equal("Ene 2026", obtenerNombreMes!.Invoke(instancia, new object[] { "1-2026" }));
            Assert.Equal("x", obtenerNombreMes.Invoke(instancia, new object[] { "x" }));

            Assert.NotNull(parsearColor!.Invoke(null, new object?[] { "#112233" }));
            Assert.Null(parsearColor.Invoke(null, new object?[] { "#GGGGGG" }));

            var lluviaMes = new LluviaMes { Mes = "Ene-2026", Lluvia = 10.5m };
            Assert.Equal("Ene-2026", lluviaMes.Mes);
            Assert.Equal(10.5m, lluviaMes.Lluvia);

            var gastoCategoria = new GastoCategoria { Categoria = "Insumos", CostoArs = 100m, CostoUsd = 5m };
            Assert.Equal("Insumos", gastoCategoria.Categoria);
            Assert.Equal(100m, gastoCategoria.CostoArs);
            Assert.Equal(5m, gastoCategoria.CostoUsd);
        }
    }

    public class ReportServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private IUnitOfWork Uow => GetService<IUnitOfWork>();
        private IUserContext Contexto => GetService<IUserContext>();
        private IReportService ServicioReportes => GetService<IReportService>();

        private ReportService CrearReporte(
            IUserContext? userContext = null,
            IOpenMeteoService? openMeteo = null,
            ISateliteService? satelite = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new ReportService(
                unitOfWork ?? Uow,
                NullLogger<ReportService>.Instance,
                userContext ?? Contexto,
                openMeteo ?? GetService<IOpenMeteoService>(),
                satelite ?? Mock.Of<ISateliteService>());
        }

        private static IUserContext CrearUsuario(
            Roles rol = Roles.Administrador,
            int? idCampania = 1,
            int? idClienteAsesor = null,
            int? idLicencia = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = idCampania,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampania);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private sealed class UowQueFalla : IUnitOfWork
        {
            private readonly Type _tipoQueFalla;

            public UowQueFalla(Type tipoQueFalla) => _tipoQueFalla = tipoQueFalla;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) != _tipoQueFalla)
                    throw new InvalidOperationException($"Repositorio no configurado para {typeof(T).Name}");

                var repo = new Mock<IGenericRepository<T>>();
                repo.Setup(r => r.Query()).Throws(new InvalidOperationException("fallo simulado"));
                return repo.Object;
            }

            public Task<int> SaveAsync() => Task.FromResult(0);

            public Microsoft.EntityFrameworkCore.DbContext Context =>
                throw new InvalidOperationException("Context no configurado en test");
        }

        private async Task SembrarCampoSimpleAsync(DateTime ahora, bool conSiembraYCosecha = false)
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                IdLicencia = 1,
                Latitud = -31.4,
                Longitud = -64.2,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            if (conSiembraYCosecha)
            {
                await AddTestDataAsync(new Siembra
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = 1,
                    IdCicloCultivo = 1,
                    IdCultivo = 1,
                    IdTipoActividad = (int)TipoActividadEnum.Siembra,
                    IdMoneda = 1,
                    Fecha = ahora.AddDays(-60),
                    Superficie = 10,
                    CostoARS = 100,
                    CostoUSD = 10,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new Cosecha
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = 1,
                    IdCicloCultivo = 1,
                    IdCultivo = 1,
                    IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                    IdMoneda = 1,
                    Fecha = ahora.AddDays(-5),
                    Rendimiento = 5,
                    SuperficieCosechada = 10,
                    HumedadGrano = 14,
                    CostoARS = 50,
                    CostoUSD = 5,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
            }
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = new ReportService(
                new UowQueFalla(typeof(Campo)),
                NullLogger<ReportService>.Instance,
                Contexto,
                Mock.Of<IOpenMeteoService>(),
                Mock.Of<ISateliteService>());

            var result = await service.GetReporteCampoIntegralAsync(1, 1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_RendimientoMenorA2YSueloSinParametros_CalculaScoreYUnidades()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);

            await AddTestDataAsync(new Cosecha
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                IdMoneda = 1,
                Fecha = ahora.AddDays(-5),
                Rendimiento = 1m,
                SuperficieCosechada = 10m,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.AnalisisSuelo,
                IdMoneda = 1,
                Fecha = ahora.AddDays(-10),
                Textura = "Franco",
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(30, result.Data!.ResumenEjecutivo.ScoreProductividad);
            Assert.Null(result.Data.AnalisisSuelo.MateriaOrganica!.Valor);
            Assert.Equal("%", result.Data.AnalisisSuelo.MateriaOrganica.Unidad);
            Assert.Null(result.Data.AnalisisSuelo.Nitrogeno!.Valor);
            Assert.Equal("ppm", result.Data.AnalisisSuelo.Nitrogeno.Unidad);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_DosCampaniasConSiembras_CalculaComparativaNdvi()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Actual",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña Anterior",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-14),
                FechaFin = ahora.AddMonths(-6),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 2,
                IdLote = 1,
                IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-14),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = ahora.AddDays(-10),
                Superficie = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 2,
                IdLote = 1,
                IdCicloCultivo = 2,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = ahora.AddDays(-60),
                Superficie = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await ServicioReportes.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var comparativa = result.Data!.EvolucionCultivo.Comparativa;
            Assert.NotNull(comparativa);
            Assert.True(comparativa!.NDVIPromedioActual.HasValue);
            Assert.True(comparativa.NDVIPromedioAnterior.HasValue);
            Assert.NotEmpty(result.Data.EvolucionCultivo.Evolucion);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_TodosLosOrdenamientos_DevuelveReporte()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora, conSiembraYCosecha: true);

            var propiedades = new[]
            {
                "Cultivo", "Campania", "RendimientoTonHa", "ProduccionTotalTon",
                "SuperficieCosechadaHa", "HumedadGrano", "FechaCosecha", "CostoARS",
                "CostoUSD", "PropiedadDesconocida"
            };

            foreach (var propiedad in propiedades)
            {
                var result = await ServicioReportes.GetRendimientoCosechaAsync(
                    idCampania: 1, ordenarPor: propiedad, ordenDireccion: "asc");

                Assert.True(result.Success, $"{propiedad}: {result.ErrorMessage}");
                Assert.Single(result.Data!.DatosLotes);
            }
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_CultivosVariados_AsignaColorConsistente()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 7, Nombre = "Cosecha" });

            var cultivos = new (string Nombre, string Color)[]
            {
                ("Soja", "#4CAF50"),
                ("Maiz", "#FF9800"),
                ("Trigo", "#2196F3"),
                ("Girasol", "#FFC107"),
                ("Sorgo", "#9C27B0"),
                ("Cebada", "#00BCD4"),
                ("Avena", "#795548"),
                ("Colza", "#607D8B"),
                ("Alpiste", "#8BC34A"),
                ("Centeno", "#E91E63"),
                ("Otro", "#4CAF50")
            };

            for (var i = 0; i < cultivos.Length; i++)
            {
                var id = i + 1;
                await AddTestDataAsync(new Cultivo { Id = id, Nombre = cultivos[i].Nombre, IdLicencia = 1 });
                await AddTestDataAsync(new Lote
                {
                    Id = id,
                    Nombre = $"Lote {id}",
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdCampo = 1,
                    SuperficieHectareas = 10,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new CicloCultivo
                {
                    Id = id,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = id,
                    IdCultivo = id,
                    FechaInicio = ahora.AddMonths(-4),
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
                await AddTestDataAsync(new Cosecha
                {
                    Id = id,
                    IdLicencia = 1,
                    IdCampania = 1,
                    IdLote = id,
                    IdCicloCultivo = id,
                    IdCultivo = id,
                    IdTipoActividad = 7,
                    IdMoneda = 1,
                    Fecha = ahora.AddDays(-id),
                    Rendimiento = 5,
                    SuperficieCosechada = 10,
                    HumedadGrano = 14,
                    CostoARS = 100,
                    CostoUSD = 10,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
            }

            var result = await ServicioReportes.GetRendimientoCosechaAsync(idCampania: 1, tamanoPagina: 20);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(cultivos.Length, result.Data!.RendimientoPorCultivo.Count);
            foreach (var (nombre, color) in cultivos)
            {
                var item = result.Data.RendimientoPorCultivo.Single(x => x.Cultivo == nombre);
                Assert.Equal(color, item.Color);
            }
        }

        [Fact]
        public void GenerarIndicadoresInteligentes_RendimientoSuperiorEInferior_GeneraIndicadores()
        {
            var metodo = typeof(ReportService).GetMethod(
                "GenerarIndicadoresInteligentes",
                BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(metodo);

            var superior = metodo!.Invoke(null, new object[]
            {
                new RendimientoCosechaKpiDto { RendimientoPromedioTonHa = 12m },
                new List<Cosecha>(),
                5m
            });
            var indicadoresSuperior = Assert.IsType<List<IndicadorInteligenteDto>>(superior);
            Assert.Contains(indicadoresSuperior, i => i.Tipo == "Rendimiento superior");

            var inferior = metodo.Invoke(null, new object[]
            {
                new RendimientoCosechaKpiDto { RendimientoPromedioTonHa = 2m },
                new List<Cosecha>(),
                5m
            });
            var indicadoresInferior = Assert.IsType<List<IndicadorInteligenteDto>>(inferior);
            Assert.Contains(indicadoresInferior, i => i.Tipo == "Rendimiento inferior");
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_TodosLosCodigosWmo_MapeanDescripcionEIcono()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await SembrarCampoSimpleAsync(ahora);

            var casos = new (int Codigo, string Descripcion, string Icono)[]
            {
                (0, "Cielo despejado", "ph-sun"),
                (1, "Mayormente despejado", "ph-sun-dim"),
                (2, "Parcialmente nublado", "ph-cloud-sun"),
                (3, "Nublado", "ph-cloud"),
                (45, "Niebla", "ph-cloud-fog"),
                (48, "Niebla con escarcha", "ph-cloud-fog"),
                (51, "Llovizna ligera", "ph-cloud-drizzle"),
                (53, "Llovizna moderada", "ph-cloud-drizzle"),
                (55, "Llovizna densa", "ph-cloud-drizzle"),
                (56, "Llovizna helada ligera", "ph-cloud-drizzle"),
                (57, "Llovizna helada densa", "ph-cloud-drizzle"),
                (61, "Lluvia ligera", "ph-cloud-rain"),
                (63, "Lluvia moderada", "ph-cloud-rain"),
                (65, "Lluvia fuerte", "ph-cloud-rain"),
                (66, "Lluvia helada ligera", "ph-cloud-rain"),
                (67, "Lluvia helada fuerte", "ph-cloud-rain"),
                (71, "Nevada ligera", "ph-snowflake"),
                (73, "Nevada moderada", "ph-snowflake"),
                (75, "Nevada fuerte", "ph-snowflake"),
                (77, "Granizos de nieve", "ph-snowflake"),
                (80, "Chubascos ligeros", "ph-cloud-showers-heavy"),
                (81, "Chubascos moderados", "ph-cloud-showers-heavy"),
                (82, "Chubascos violentos", "ph-cloud-showers-heavy"),
                (85, "Chubascos de nieve ligeros", "ph-snowflake"),
                (86, "Chubascos de nieve fuertes", "ph-snowflake"),
                (95, "Tormenta eléctrica", "ph-cloud-lightning"),
                (96, "Tormenta con granizo ligero", "ph-cloud-lightning"),
                (99, "Tormenta con granizo fuerte", "ph-cloud-lightning"),
                (123, "Condición no disponible", "ph-question")
            };

            foreach (var (codigo, descripcion, icono) in casos)
            {
                var openMeteo = new Mock<IOpenMeteoService>();
                openMeteo
                    .Setup(o => o.ObtenerPronosticoAsync(It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new OpenMeteoResponse
                    {
                        Current = new OpenMeteoCurrent { WeatherCode = codigo }
                    });

                var result = await CrearReporte(openMeteo: openMeteo.Object)
                    .GetReporteCampoIntegralAsync(1, 1);

                Assert.True(result.Success, $"{codigo}: {result.ErrorMessage}");
                Assert.Equal(descripcion, result.Data!.AnalisisClimatico.DescripcionClima);
                Assert.Equal(icono, result.Data.AnalisisClimatico.IconoClima);
            }
        }

        [Fact]
        public async Task GetAplicacionesAsync_TodosLosOrdenamientos_DevuelveReporte()
        {
            var ahora = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-4),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 10,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 3, Nombre = "Pulverizacion" });
            await AddTestDataAsync(new Catalogo
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoCatalogoEnum.ProductoAgroquimico,
                Activo = true
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                FechaInicio = ahora.AddMonths(-3),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 3,
                IdMoneda = 1,
                IdProductoAgroquimico = 10,
                Fecha = ahora.AddDays(-1),
                Volumen = 2,
                Dosis = 1,
                CostoARS = 100,
                CostoUSD = 10,
                Observacion = "Aplicación",
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            var propiedades = new[]
            {
                "Campania", "Cultivo", "ProductoAplicado", "Dosis", "CantidadTotal",
                "CostoARS", "CostoUSD", "CostoPorHa", "SuperficieHa", "Responsable"
            };

            foreach (var propiedad in propiedades)
            {
                var result = await ServicioReportes.GetAplicacionesAsync(
                    idCampania: 1, ordenarPor: propiedad, ordenDireccion: "asc");

                Assert.True(result.Success, $"{propiedad}: {result.ErrorMessage}");
                Assert.Single(result.Data!.DatosAplicaciones);
            }
        }
    }
}
