using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ReporteCompartidoServiceTests : ServiceTestBase
    {
        private const string TokenValido = "token-de-prueba-seguro-123456";

        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private ReporteCompartidoService CrearServicio(IConfiguration? configuration = null, IPdfService? pdfService = null)
        {
            configuration ??= CrearConfig(("App:PublicBaseUrl", "https://app.test"));
            return new ReporteCompartidoService(
                new UnitOfWork(DbContext),
                NullLogger<ServiceBase<ReporteCompartido>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                configuration,
                pdfService ?? PdfServiceMock.Object);
        }

        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();
        }

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private async Task SembrarCampaniaAsync(int id, int idLicencia, string nombre = "Campaña 2025/26")
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = id,
                IdLicencia = idLicencia,
                Nombre = nombre,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddMonths(-6),
                FechaFin = ahora
            });
        }

        private async Task<ReporteCierreCampania> SembrarReporteAsync(
            int id,
            int idLicencia,
            int idCampania,
            string nombreCampania = "Campaña 2025/26",
            string? cultivosJson = null,
            string? camposJson = null,
            decimal? margenBrutoARS = null,
            decimal? margenBrutoUSD = null,
            decimal? rentabilidadProyectada = null,
            bool precioConfigurado = false,
            bool margenDisponible = false,
            string? mensajeMargen = null,
            int cantidadVentas = 0,
            decimal toneladasVendidas = 0m,
            decimal? ingresoRealARS = null,
            decimal? ingresoRealUSD = null,
            decimal? margenRealARS = null,
            decimal? margenRealUSD = null,
            decimal? rentabilidadReal = null)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var reporte = new ReporteCierreCampania
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                NombreCampania = nombreCampania,
                FechaInicio = ahora.AddMonths(-6),
                FechaFin = ahora,
                FechaCreacion = ahora,
                SuperficieTotalHa = 120.5m,
                ToneladasProducidas = 600.25m,
                RendimientoPromedioHa = 4.98m,
                CostoSiembrasArs = 1000m,
                CostoSiembrasUsd = 1m,
                CostoCosechasArs = 500m,
                CostoCosechasUsd = 0.5m,
                CostoPorHaArs = 12.44m,
                CostoPorHaUsd = 0.01m,
                CostoPorToneladaArs = 2.5m,
                CostoPorToneladaUsd = 0.002m,
                MargenBrutoARS = margenBrutoARS,
                MargenBrutoUSD = margenBrutoUSD,
                RentabilidadProyectada = rentabilidadProyectada,
                PrecioConfigurado = precioConfigurado,
                MargenDisponible = margenDisponible,
                MensajeMargen = mensajeMargen,
                CantidadVentas = cantidadVentas,
                ToneladasVendidas = toneladasVendidas,
                IngresoRealARS = ingresoRealARS,
                IngresoRealUSD = ingresoRealUSD,
                MargenRealARS = margenRealARS,
                MargenRealUSD = margenRealUSD,
                RentabilidadReal = rentabilidadReal,
                ResumenPorCultivoJson = cultivosJson ?? "[]",
                ResumenPorCampoJson = camposJson ?? "[]",
                ResumenPorLoteJson = "[]",
                ResumenAcopioJson = "[]",
                GastosPorCategoriaJson = "[]"
            };
            await AddTestDataAsync(reporte);
            return reporte;
        }

        private async Task SembrarMarcaAsync(
            int idLicencia,
            string nombre = "Asesor Agro",
            byte[]? logo = null,
            string? logoContentType = null,
            string? colorPrimario = null,
            string? colorSecundario = null,
            string? textoPie = null)
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = idLicencia,
                NombreComercial = nombre,
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                ColorPrimario = colorPrimario,
                ColorSecundario = colorSecundario,
                TextoPie = textoPie,
                LogoContenido = logo,
                LogoContentType = logoContentType,
                LogoVersion = logo != null ? "v1" : null
            });
        }

        private async Task SembrarEnlaceAsync(
            int id,
            int idLicencia,
            int idCampania,
            string token,
            DateTime? fechaCreacion = null,
            DateTime? fechaExpiracion = null,
            bool revocado = false)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new ReporteCompartido
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                TokenHash = HashToken(token),
                FechaCreacion = fechaCreacion ?? ahora,
                FechaExpiracion = fechaExpiracion ?? ahora.AddDays(30),
                DiasVigencia = 30,
                Revocado = revocado,
                FechaRevocacion = revocado ? ahora : null
            });
        }

        private async Task SembrarEscenarioPublicoAsync(
            int idLicencia = 1,
            int idCampania = 1,
            string nombreCampania = "Campaña 2025/26",
            string? cultivosJson = null,
            string? camposJson = null,
            bool conMarca = true,
            byte[]? logo = null,
            string? logoContentType = null,
            string token = TokenValido,
            decimal? margenBrutoARS = null,
            decimal? margenBrutoUSD = null,
            decimal? rentabilidadProyectada = null,
            bool precioConfigurado = false,
            bool margenDisponible = false,
            string? mensajeMargen = null,
            int cantidadVentas = 0,
            decimal toneladasVendidas = 0m,
            decimal? ingresoRealARS = null,
            decimal? ingresoRealUSD = null,
            decimal? margenRealARS = null,
            decimal? margenRealUSD = null,
            decimal? rentabilidadReal = null)
        {
            if (!await DbContext.Licencias.AnyAsync(l => l.Id == idLicencia))
            {
                await AddTestDataAsync(new Licencia
                {
                    Id = idLicencia,
                    RazonSocial = $"Licencia {idLicencia}",
                    Activo = true,
                    EsPlanGratuito = false
                });
            }
            await SembrarCampaniaAsync(idCampania, idLicencia, nombreCampania);
            await SembrarReporteAsync(
                idLicencia + 10,
                idLicencia,
                idCampania,
                nombreCampania,
                cultivosJson,
                camposJson,
                margenBrutoARS,
                margenBrutoUSD,
                rentabilidadProyectada,
                precioConfigurado,
                margenDisponible,
                mensajeMargen,
                cantidadVentas,
                toneladasVendidas,
                ingresoRealARS,
                ingresoRealUSD,
                margenRealARS,
                margenRealUSD,
                rentabilidadReal);
            if (conMarca)
                await SembrarMarcaAsync(idLicencia, "Asesor Agro", logo, logoContentType,
                    colorPrimario: "#0d6efd", colorSecundario: "#369", textoPie: "Pie del asesor");
            await SembrarEnlaceAsync(1, idLicencia, idCampania, token);
        }

        // ============================================================
        // Crear
        // ============================================================

        [Fact]
        public async Task CrearAsync_ConDatosValidos_GeneraTokenHasheadoYUrl()
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var servicio = CrearServicio();

            var antes = TimeHelper.GetArgentinaTime();
            var result = await servicio.CrearAsync(1, null, "https://app.test/");
            var despues = TimeHelper.GetArgentinaTime();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal(30, result.Data.DiasVigencia);
            Assert.Equal($"https://app.test/ReporteCompartido/Ver/{result.Data.Token}", result.Data.Url);
            Assert.False(string.IsNullOrWhiteSpace(result.Data.Token));
            Assert.InRange(result.Data.FechaExpiracion, antes.AddDays(30).AddSeconds(-5), despues.AddDays(30).AddSeconds(5));

            DbContext.ChangeTracker.Clear();
            var enlace = await DbContext.ReportesCompartidos.AsNoTracking().SingleAsync(r => r.Id == result.Data.Id);
            Assert.Equal(1, enlace.IdLicencia);
            Assert.Equal(1, enlace.IdCampania);
            Assert.Equal(30, enlace.DiasVigencia);
            Assert.False(enlace.Revocado);
            Assert.Equal(HashToken(result.Data.Token), enlace.TokenHash);
            Assert.NotEqual(result.Data.Token, enlace.TokenHash);
            Assert.Equal(64, enlace.TokenHash.Length);
            Assert.Equal("testuser", enlace.RegistrationUser);
        }

        [Fact]
        public void ReporteCompartido_ExponeCampaniaComoNavegacion()
        {
            var enlace = new ReporteCompartido();
            var campania = new Campania { Id = 1 };

            enlace.Campania = campania;

            Assert.Same(campania, enlace.Campania);
        }

        [Fact]
        public async Task CrearAsync_UsaConfiguracionDeUrlYVigencia()
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var config = CrearConfig(
                ("App:PublicBaseUrl", "https://rindecampo.test/"),
                ("ReporteCompartido:ExpiracionDias", "15"));
            var servicio = CrearServicio(config);

            var porDefecto = await servicio.CrearAsync(1, null, "https://request.test");
            Assert.True(porDefecto.Success, porDefecto.ErrorMessage);
            Assert.Equal(15, porDefecto.Data!.DiasVigencia);
            Assert.StartsWith("https://rindecampo.test/ReporteCompartido/Ver/", porDefecto.Data.Url);

            var personalizada = await servicio.CrearAsync(1, 7, "https://request.test");
            Assert.True(personalizada.Success, personalizada.ErrorMessage);
            Assert.Equal(7, personalizada.Data!.DiasVigencia);
        }

        [Fact]
        public async Task CrearAsync_SinConfiguracionUrl_DevuelveErrorYNoGuardaEnlace()
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var servicio = CrearServicio(CrearConfig());

            var result = await servicio.CrearAsync(1, null, null);

            Assert.False(result.Success);
            Assert.Equal("CONFIGURATION_ERROR", result.ErrorCode);
            Assert.Contains("URL pública", result.ErrorMessage);
            Assert.Equal(0, await DbContext.ReportesCompartidos.CountAsync());
        }

        [Theory]
        [InlineData("   ")]
        [InlineData("no-es-url")]
        [InlineData("ftp://rindecampo.test")]
        public async Task CrearAsync_ConfiguracionUrlInvalida_DevuelveError(string urlConfigurada)
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var config = CrearConfig(("App:PublicBaseUrl", urlConfigurada));
            var servicio = CrearServicio(config);

            var result = await servicio.CrearAsync(1, null, null);

            Assert.False(result.Success);
            Assert.Equal("CONFIGURATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.ReportesCompartidos.CountAsync());
        }

        [Fact]
        public async Task CrearAsync_ConUrlHttpValida_GeneraEnlace()
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var config = CrearConfig(("App:PublicBaseUrl", "http://rindecampo.test/"));
            var servicio = CrearServicio(config);

            var result = await servicio.CrearAsync(1, null, null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.StartsWith("http://rindecampo.test/ReporteCompartido/Ver/", result.Data!.Url);
        }

        [Theory]
        [InlineData("abc")]
        [InlineData("")]
        [InlineData("0")]
        [InlineData("366")]
        public async Task CrearAsync_ConfigVigenciaInvalida_UsaTreintaDias(string configurado)
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var config = CrearConfig(
                ("App:PublicBaseUrl", "https://rindecampo.test"),
                ("ReporteCompartido:ExpiracionDias", configurado));
            var servicio = CrearServicio(config);

            var result = await servicio.CrearAsync(1, null, null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(30, result.Data!.DiasVigencia);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(366)]
        [InlineData(-1)]
        public async Task CrearAsync_DiasVigenciaFueraDeRango_DevuelveError(int dias)
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarReporteAsync(1, 1, 1);
            var servicio = CrearServicio();

            var result = await servicio.CrearAsync(1, dias, "https://app.test");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("entre 1 y 365", result.ErrorMessage);
            Assert.Equal(0, await DbContext.ReportesCompartidos.CountAsync());
        }

        [Fact]
        public async Task CrearAsync_CampaniaInexistenteODeOtraLicencia_DevuelveError()
        {
            await SembrarCampaniaAsync(2, 2, "Campaña ajena");
            var servicio = CrearServicio();

            var inexistente = await servicio.CrearAsync(99, null, "https://app.test");
            var ajena = await servicio.CrearAsync(2, null, "https://app.test");

            Assert.False(inexistente.Success);
            Assert.Equal("VALIDATION_ERROR", inexistente.ErrorCode);
            Assert.Contains("no pertenece a su licencia", inexistente.ErrorMessage);
            Assert.False(ajena.Success);
            Assert.Equal("VALIDATION_ERROR", ajena.ErrorCode);
            Assert.Equal(0, await DbContext.ReportesCompartidos.CountAsync());
        }

        [Fact]
        public async Task CrearAsync_CampaniaSinReporteDeCierre_DevuelveError()
        {
            await SembrarCampaniaAsync(1, 1);
            var servicio = CrearServicio();

            var result = await servicio.CrearAsync(1, null, "https://app.test");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("reporte de cierre", result.ErrorMessage);
        }

        [Fact]
        public async Task CrearAsync_CuandoFallaLaBase_DevuelveErrorControlado()
        {
            DbContext.Dispose();
            var servicio = CrearServicio();

            var result = await servicio.CrearAsync(1, null, "https://app.test");

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Listar
        // ============================================================

        [Fact]
        public async Task ListarAsync_DevuelveSoloLosEnlacesDeLaCampaniaYLicenciaConEstado()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarCampaniaAsync(1, 1);
            await SembrarCampaniaAsync(2, 1, "Campaña 2024/25");
            await SembrarCampaniaAsync(3, 2, "Campaña ajena");

            await SembrarEnlaceAsync(1, 1, 1, "token-activo", ahora.AddHours(-1), ahora.AddDays(10));
            await SembrarEnlaceAsync(2, 1, 1, "token-expirado", ahora.AddHours(-2), ahora.AddHours(-1));
            await SembrarEnlaceAsync(3, 1, 1, "token-revocado", ahora.AddHours(-3), ahora.AddDays(10), revocado: true);
            await SembrarEnlaceAsync(4, 1, 2, "token-otra-campania", ahora, ahora.AddDays(10));
            await SembrarEnlaceAsync(5, 2, 3, "token-otra-licencia", ahora, ahora.AddDays(10));

            var servicio = CrearServicio();
            var result = await servicio.ListarAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(3, result.Data!.Count);
            Assert.Equal(new[] { 1, 2, 3 }, result.Data.Select(i => i.Id).ToArray());
            Assert.Equal("Activo", result.Data[0].Estado);
            Assert.False(result.Data[0].Revocado);
            Assert.Equal("Expirado", result.Data[1].Estado);
            Assert.False(result.Data[1].Revocado);
            Assert.Equal("Revocado", result.Data[2].Estado);
            Assert.True(result.Data[2].Revocado);
            Assert.All(result.Data, i => Assert.True(i.FechaCreacion != default && i.FechaExpiracion != default));

            TenantAccessor.Default = new TenantScope(2, 2, 2, "otro", esSuperAdmin: false);
            DbContext.ChangeTracker.Clear();
            var ajena = await servicio.ListarAsync(3);
            Assert.True(ajena.Success);
            Assert.Single(ajena.Data!);
            Assert.Equal(5, ajena.Data![0].Id);
        }

        [Fact]
        public async Task ListarAsync_CuandoFallaLaBase_DevuelveErrorControlado()
        {
            DbContext.Dispose();
            var servicio = CrearServicio();

            var result = await servicio.ListarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Revocar
        // ============================================================

        [Fact]
        public async Task RevocarAsync_EnlacePropio_RevocaYEsIdempotente()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarEnlaceAsync(1, 1, 1, "token-revocar", ahora, ahora.AddDays(10));
            var servicio = CrearServicio();

            var primera = await servicio.RevocarAsync(1);
            Assert.True(primera.Success);

            DbContext.ChangeTracker.Clear();
            var enlace = await DbContext.ReportesCompartidos.AsNoTracking().SingleAsync(r => r.Id == 1);
            Assert.True(enlace.Revocado);
            Assert.NotNull(enlace.FechaRevocacion);
            var fechaRevocacion = enlace.FechaRevocacion;

            var segunda = await servicio.RevocarAsync(1);
            Assert.True(segunda.Success);

            DbContext.ChangeTracker.Clear();
            var enlaceReleido = await DbContext.ReportesCompartidos.AsNoTracking().SingleAsync(r => r.Id == 1);
            Assert.Equal(fechaRevocacion, enlaceReleido.FechaRevocacion);
        }

        [Fact]
        public async Task RevocarAsync_EnlaceInexistenteODeOtraLicencia_DevuelveNotFound()
        {
            await SembrarEnlaceAsync(1, 2, 1, "token-ajeno");
            var servicio = CrearServicio();

            var inexistente = await servicio.RevocarAsync(99);
            var ajeno = await servicio.RevocarAsync(1);

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
        }

        [Fact]
        public async Task RevocarAsync_CuandoFallaLaBase_DevuelveErrorControlado()
        {
            DbContext.Dispose();
            var servicio = CrearServicio();

            var result = await servicio.RevocarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Acceso público: Ver / PDF
        // ============================================================

        [Fact]
        public async Task ObtenerParaVerAsync_TokenInvalidoOVacio_DevuelveNotFoundGenerico()
        {
            var servicio = CrearServicio();

            var nulo = await servicio.ObtenerParaVerAsync(null);
            var vacio = await servicio.ObtenerParaVerAsync("   ");
            var inexistente = await servicio.ObtenerParaVerAsync("token-inexistente");

            Assert.False(nulo.Success);
            Assert.False(vacio.Success);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", nulo.ErrorCode);
            Assert.Equal("NOT_FOUND", vacio.ErrorCode);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.Equal(nulo.ErrorMessage, inexistente.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_EnlacesInvalidosOSinReporte_DevuelveMismoNotFound()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarEnlaceAsync(1, 1, 1, "token-expirado", ahora.AddDays(-2), ahora.AddDays(-1));
            await SembrarEnlaceAsync(2, 1, 1, "token-revocado", ahora.AddDays(-2), ahora.AddDays(10), revocado: true);
            await SembrarEnlaceAsync(3, 1, 1, "token-sin-reporte", ahora, ahora.AddDays(10));
            var servicio = CrearServicio();

            var expirado = await servicio.ObtenerParaVerAsync("token-expirado");
            var revocado = await servicio.ObtenerParaVerAsync("token-revocado");
            var sinReporte = await servicio.ObtenerParaVerAsync("token-sin-reporte");

            Assert.False(expirado.Success);
            Assert.False(revocado.Success);
            Assert.False(sinReporte.Success);
            Assert.Equal("NOT_FOUND", expirado.ErrorCode);
            Assert.Equal("NOT_FOUND", revocado.ErrorCode);
            Assert.Equal("NOT_FOUND", sinReporte.ErrorCode);
            Assert.Equal(expirado.ErrorMessage, revocado.ErrorMessage);
            Assert.Equal(expirado.ErrorMessage, sinReporte.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_Valido_DevuelveDatosYMarcaDeSuLicencia()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Plan Pro",
                Activo = true,
                EsPlanGratuito = false
            });
            var cultivos = new List<ResumenCultivo>
            {
                new()
                {
                    NombreCultivo = "Cultivo Soja",
                    SuperficieHa = 100m,
                    ToneladasProducidas = 350m,
                    RendimientoHa = 3.5m,
                    CostoTotalArs = 2000m,
                    CostoTotalUsd = 2m
                }
            };
            var campos = new List<ResumenCampo>
            {
                new()
                {
                    IdCampo = 1,
                    NombreCampo = "Campo Norte",
                    SuperficieHa = 100m,
                    ToneladasProducidas = 350m,
                    CostoTotalArs = 2000m,
                    CostoTotalUsd = 2m,
                    Lotes = new List<ResumenLote>
                    {
                        new()
                        {
                            NombreLote = "Lote 1",
                            Cultivo = "Soja",
                            Epoca = "1ra",
                            SuperficieHa = 100m,
                            ToneladasProducidas = 350m,
                            RendimientoHa = 3.5m,
                            CostoTotalArs = 2000m,
                            CostoTotalUsd = 2m
                        }
                    }
                }
            };

            await SembrarEscenarioPublicoAsync(
                idLicencia: 1,
                idCampania: 1,
                nombreCampania: "Campaña 2025/26",
                cultivosJson: JsonSerializer.Serialize(cultivos),
                camposJson: JsonSerializer.Serialize(campos),
                conMarca: true,
                logo: PngValido,
                logoContentType: "image/png",
                token: TokenValido,
                margenBrutoARS: 123456.78m,
                margenBrutoUSD: 789.01m,
                rentabilidadProyectada: 12.3m,
                precioConfigurado: true,
                margenDisponible: true,
                cantidadVentas: 2,
                toneladasVendidas: 25.5m,
                ingresoRealARS: 500000m,
                ingresoRealUSD: 500m,
                margenRealARS: 490000m,
                margenRealUSD: 490m,
                rentabilidadReal: 15.5m);
            await SembrarCampaniaAsync(5, 2, "Campaña ajena");
            await SembrarReporteAsync(50, 2, 5, "Campaña ajena", "[]", "[]");
            await SembrarMarcaAsync(2, "Asesor Ajeno", PngValido, "image/png");

            // Sin tenant activo (request anónimo): el token resuelve su licencia.
            TenantAccessor.Default = null;
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync("  " + TokenValido + "  ");

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal(TokenValido, dto.Token);
            Assert.Equal("Campaña 2025/26", dto.NombreCampania);
            Assert.Equal(120.5m, dto.SuperficieTotalHa);
            Assert.Equal(600.25m, dto.ToneladasProducidas);
            Assert.Equal(4.98m, dto.RendimientoPromedioHa);
            Assert.Equal(1500m, dto.CostoTotalArs);
            Assert.Equal(1.5m, dto.CostoTotalUsd);
            Assert.Equal(12.44m, dto.CostoPorHaArs);
            Assert.Equal(0.01m, dto.CostoPorHaUsd);
            Assert.Equal(2.5m, dto.CostoPorToneladaArs);
            Assert.Equal(0.002m, dto.CostoPorToneladaUsd);
            Assert.Equal(123456.78m, dto.MargenBrutoARS);
            Assert.Equal(789.01m, dto.MargenBrutoUSD);
            Assert.Equal(12.3m, dto.RentabilidadProyectada);
            Assert.True(dto.PrecioConfigurado);
            Assert.True(dto.MargenDisponible);
            Assert.Null(dto.MensajeMargen);
            Assert.True(dto.VentasDisponibles);
            Assert.Equal(2, dto.CantidadVentas);
            Assert.Equal(25.5m, dto.ToneladasVendidas);
            Assert.Equal(500000m, dto.IngresoRealARS);
            Assert.Equal(500m, dto.IngresoRealUSD);
            Assert.Equal(490000m, dto.MargenRealARS);
            Assert.Equal(490m, dto.MargenRealUSD);
            Assert.Equal(15.5m, dto.RentabilidadReal);
            Assert.Equal("Asesor Agro", dto.Marca.NombreComercial);
            Assert.Equal("asesor@test.local", dto.Marca.EmailContacto);
            Assert.Equal("+54 11 5555-1234", dto.Marca.TelefonoContacto);
            Assert.Equal("#0D6EFD", dto.Marca.ColorPrimario);
            Assert.Equal("#336699", dto.Marca.ColorSecundario);
            Assert.Equal("Pie del asesor", dto.Marca.TextoPie);
            Assert.StartsWith("data:image/png;base64,", dto.Marca.LogoDataUri);
            Assert.Single(dto.Cultivos);
            Assert.Equal("Cultivo Soja", dto.Cultivos[0].NombreCultivo);
            Assert.Single(dto.Campos);
            Assert.Equal("Campo Norte", dto.Campos[0].NombreCampo);
            Assert.Single(dto.Campos[0].Lotes);
            Assert.Equal("Lote 1", dto.Campos[0].Lotes[0].NombreLote);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_SinMarca_DevuelveMarcaVaciaYMensajeDeMargen()
        {
            await SembrarEscenarioPublicoAsync(
                conMarca: false,
                margenDisponible: false,
                mensajeMargen: "Falta configurar el precio de grano para la campaña y cultivo del reporte.");
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync(TokenValido);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.Marca.NombreComercial);
            Assert.Null(result.Data.Marca.EmailContacto);
            Assert.Null(result.Data.Marca.TelefonoContacto);
            Assert.Null(result.Data.Marca.LogoDataUri);
            Assert.Null(result.Data.Marca.ColorPrimario);
            Assert.Null(result.Data.Marca.ColorSecundario);
            Assert.Null(result.Data.Marca.TextoPie);
            Assert.False(result.Data.PrecioConfigurado);
            Assert.False(result.Data.MargenDisponible);
            Assert.Null(result.Data.MargenBrutoARS);
            Assert.Null(result.Data.MargenBrutoUSD);
            Assert.Null(result.Data.RentabilidadProyectada);
            Assert.Equal(
                "Falta configurar el precio de grano para la campaña y cultivo del reporte.",
                result.Data.MensajeMargen);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_MarcaSegunPlanConfigurable()
        {
            await AddTestDataAsync(new PlanLicencia { Id = 1, Codigo = "Gratuito", Nombre = "Gratuito", PermiteMarcaAsesor = false });
            await AddTestDataAsync(new PlanLicencia { Id = 2, Codigo = "Premium", Nombre = "Premium", PermiteMarcaAsesor = true });
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Plan permite", Activo = true, IdPlan = 2, EsPlanGratuito = false });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Plan no permite", Activo = true, IdPlan = 1, EsPlanGratuito = false });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Plan inexistente", Activo = true, IdPlan = 999, EsPlanGratuito = false });
            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "Legacy gratis", Activo = true, IdPlan = null, EsPlanGratuito = true });

            for (var id = 1; id <= 4; id++)
            {
                await SembrarCampaniaAsync(id, id, $"Campaña {id}");
                await SembrarReporteAsync(id + 10, id, id, $"Campaña {id}");
                await SembrarMarcaAsync(
                    id,
                    $"Marca {id}",
                    colorPrimario: "#0d6efd",
                    colorSecundario: "#369",
                    textoPie: $"Pie marca {id}");
                await SembrarEnlaceAsync(id, id, id, $"token-plan-{id}");
            }
            var servicio = CrearServicio();

            var permitida = (await servicio.ObtenerParaVerAsync("token-plan-1")).Data!;
            Assert.Equal("Marca 1", permitida.Marca.NombreComercial);
            Assert.Equal("#0D6EFD", permitida.Marca.ColorPrimario);
            Assert.Equal("#336699", permitida.Marca.ColorSecundario);
            Assert.Equal("Pie marca 1", permitida.Marca.TextoPie);

            foreach (var token in new[] { "token-plan-2", "token-plan-3", "token-plan-4" })
            {
                var marca = (await servicio.ObtenerParaVerAsync(token)).Data!.Marca;
                Assert.Null(marca.NombreComercial);
                Assert.Null(marca.ColorPrimario);
                Assert.Null(marca.ColorSecundario);
                Assert.Null(marca.TextoPie);
            }
        }

        [Fact]
        public async Task ObtenerParaVerAsync_MarcaConColoresInvalidos_DescartaValoresSinRomper()
        {
            await SembrarEscenarioPublicoAsync(conMarca: false);
            await SembrarMarcaAsync(
                1,
                "Asesor inválido",
                colorPrimario: "red;position:fixed",
                colorSecundario: "#FFFFFF",
                textoPie: "   ");
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync(TokenValido);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Asesor inválido", result.Data!.Marca.NombreComercial);
            Assert.Null(result.Data.Marca.ColorPrimario);
            Assert.Null(result.Data.Marca.ColorSecundario);
            Assert.Null(result.Data.Marca.TextoPie);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_LicenciaPlanGratuito_IgnoraMarcaConfigurada()
        {
            await SembrarEscenarioPublicoAsync(
                conMarca: true,
                logo: PngValido,
                logoContentType: "image/png");
            var licencia = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
            licencia.RazonSocial = "Plan Gratuito";
            licencia.EsPlanGratuito = true;
            await DbContext.SaveChangesAsync();

            MarcaAsesor? marcaCapturada = new MarcaAsesor();
            var pdfMock = new Mock<IPdfService>();
            pdfMock.Setup(s => s.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var servicio = CrearServicio(pdfService: pdfMock.Object);

            var ver = await servicio.ObtenerParaVerAsync(TokenValido);
            Assert.True(ver.Success, ver.ErrorMessage);
            Assert.Null(ver.Data!.Marca.NombreComercial);
            Assert.Null(ver.Data.Marca.EmailContacto);
            Assert.Null(ver.Data.Marca.TelefonoContacto);
            Assert.Null(ver.Data.Marca.LogoDataUri);
            Assert.Null(ver.Data.Marca.ColorPrimario);
            Assert.Null(ver.Data.Marca.ColorSecundario);
            Assert.Null(ver.Data.Marca.TextoPie);

            var pdf = await servicio.ObtenerPdfAsync(TokenValido);
            Assert.True(pdf.Success, pdf.ErrorMessage);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_MarcaSinLogoYLogoInvalido_NoDevuelveDataUri()
        {
            await SembrarEscenarioPublicoAsync(conMarca: false);
            await SembrarMarcaAsync(1, "Asesor sin logo");
            var servicio = CrearServicio();

            var sinLogo = await servicio.ObtenerParaVerAsync(TokenValido);
            Assert.True(sinLogo.Success);
            Assert.Equal("Asesor sin logo", sinLogo.Data!.Marca.NombreComercial);
            Assert.Null(sinLogo.Data.Marca.LogoDataUri);

            DbContext.ChangeTracker.Clear();
            TenantAccessor.Default = new TenantScope(1, 1, 1, "testuser", esSuperAdmin: false);
            var marca = await DbContext.MarcasAsesor.SingleAsync();
            marca.LogoContenido = new byte[] { 1, 2, 3 };
            marca.LogoContentType = "image/png";
            await DbContext.SaveChangesAsync();

            var invalido = await servicio.ObtenerParaVerAsync(TokenValido);
            Assert.True(invalido.Success);
            Assert.Null(invalido.Data!.Marca.LogoDataUri);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("[null]")]
        [InlineData("{invalido")]
        public async Task ObtenerParaVerAsync_JsonDeResumenVacioONulo_Invalido_DevuelveListasVacias(string? json)
        {
            await SembrarEscenarioPublicoAsync(
                cultivosJson: json,
                camposJson: json);
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync(TokenValido);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Empty(result.Data!.Cultivos);
            Assert.Empty(result.Data.Campos);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_NoMezclaReporteDeOtraLicencia()
        {
            await SembrarCampaniaAsync(1, 1);
            await SembrarEnlaceAsync(1, 1, 1, TokenValido);
            // Reporte con el mismo IdCampania pero de otra licencia: no debe servir.
            await SembrarReporteAsync(2, 2, 1, "Reporte ajeno");
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync(TokenValido);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerParaVerAsync_CuandoFallaLaBase_DevuelveNotFoundGenerico()
        {
            DbContext.Dispose();
            var servicio = CrearServicio();

            var result = await servicio.ObtenerParaVerAsync(TokenValido);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("El enlace no existe o ya no está disponible.", result.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerPdfAsync_Valido_DelegaEnPdfConReporteYMarca()
        {
            await SembrarEscenarioPublicoAsync(
                conMarca: true,
                logo: PngValido,
                logoContentType: "image/png");
            ReporteCierreCampania? reporteCapturado = null;
            MarcaAsesor? marcaCapturada = null;
            var pdfMock = new Mock<IPdfService>();
            pdfMock.Setup(s => s.GenerarPdfCierreCampaniaAsync(It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((reporte, marca) =>
                {
                    reporteCapturado = reporte;
                    marcaCapturada = marca;
                })
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));
            var servicio = CrearServicio(pdfService: pdfMock.Object);

            var result = await servicio.ObtenerPdfAsync(TokenValido);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data);
            Assert.NotNull(reporteCapturado);
            Assert.Equal("Campaña 2025/26", reporteCapturado!.NombreCampania);
            Assert.NotNull(marcaCapturada);
            Assert.Equal("Asesor Agro", marcaCapturada!.NombreComercial);
            Assert.Equal(PngValido, marcaCapturada.LogoContenido);
        }

        [Fact]
        public async Task ObtenerPdfAsync_TokenInvalido_NoLlamaAlPdf()
        {
            var pdfMock = new Mock<IPdfService>(MockBehavior.Strict);
            var servicio = CrearServicio(pdfService: pdfMock.Object);

            var result = await servicio.ObtenerPdfAsync("token-inexistente");

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            pdfMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ObtenerPdfAsync_SinMarca_DelegaMarcaNula()
        {
            await SembrarEscenarioPublicoAsync(conMarca: false);
            MarcaAsesor? marcaCapturada = new MarcaAsesor();
            var pdfMock = new Mock<IPdfService>();
            pdfMock.Setup(s => s.GenerarPdfCierreCampaniaAsync(It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var servicio = CrearServicio(pdfService: pdfMock.Object);

            var result = await servicio.ObtenerPdfAsync(TokenValido);

            Assert.True(result.Success);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task ObtenerPdfAsync_CuandoPdfFalla_PropagaError()
        {
            await SembrarEscenarioPublicoAsync(conMarca: false);
            var pdfMock = new Mock<IPdfService>();
            pdfMock.Setup(s => s.GenerarPdfCierreCampaniaAsync(It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .ReturnsAsync(OperationResult<byte[]>.Failure("No se pudo generar el PDF.", "PDF_ERROR"));
            var servicio = CrearServicio(pdfService: pdfMock.Object);

            var result = await servicio.ObtenerPdfAsync(TokenValido);

            Assert.False(result.Success);
            Assert.Equal("PDF_ERROR", result.ErrorCode);
        }
    }
}

