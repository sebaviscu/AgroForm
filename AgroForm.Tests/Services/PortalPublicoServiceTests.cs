using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PortalPublicoServiceTests : ServiceTestBase
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private PortalPublicoService CrearServicio(IConfiguration? configuration = null)
        {
            configuration ??= new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.test",
                    ["PortalPublico:ExpiracionDias"] = "30"
                })
                .Build();

            return new PortalPublicoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                configuration,
                PdfServiceMock.Object);
        }

        private static IConfiguration Config(params (string Key, string? Value)[] pares)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(pares.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value)))
                .Build();

        private static string Hash(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private async Task SembrarBaseAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1m });
            await AddTestDataAsync(new PlanLicencia { Id = 1, Codigo = "Gratuito", Nombre = "Gratuito", PermiteMarcaAsesor = false });
            await AddTestDataAsync(new PlanLicencia { Id = 2, Codigo = "Premium", Nombre = "Premium", PermiteMarcaAsesor = true });
            await AddTestDataAsync(new PlanLicencia { Id = 3, Codigo = "AsesorEmpresa", Nombre = "Asesor/Empresa", PermiteMarcaAsesor = false });

            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia Premium", IdPlan = 2, EsPlanGratuito = false, Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Licencia Gratis", IdPlan = 1, EsPlanGratuito = true, Activo = true });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Legacy Paga", IdPlan = null, EsPlanGratuito = false, Activo = true });
            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "Legacy Gratis", IdPlan = null, EsPlanGratuito = true, Activo = true });
            await AddTestDataAsync(new Licencia { Id = 5, RazonSocial = "Plan Sin Marca", IdPlan = 3, EsPlanGratuito = false, Activo = true });
            await AddTestDataAsync(new Licencia { Id = 6, RazonSocial = "Plan Inexistente", IdPlan = 999, EsPlanGratuito = false, Activo = true });

            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = 1, Nombre = "Campaña 2026/27", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora.AddMonths(-4), FechaFin = ahora.AddMonths(2) });
            await AddTestDataAsync(new Campania { Id = 2, IdLicencia = 1, Nombre = "Campaña vieja", EstadosCampania = EstadosCamapaña.Finalizada, FechaInicio = ahora.AddYears(-2), FechaFin = ahora.AddYears(-1) });
            await AddTestDataAsync(new Campania { Id = 3, IdLicencia = 2, Nombre = "Campaña gratis", EstadosCampania = EstadosCamapaña.Planificada, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 10, IdLicencia = 3, Nombre = "Campaña legacy paga", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 11, IdLicencia = 4, Nombre = "Campaña legacy gratis", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 12, IdLicencia = 5, Nombre = "Campaña sin marca", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 13, IdLicencia = 6, Nombre = "Campaña plan inexistente", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });

            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 1, Nombre = "Campo Sur" });
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = 2, Nombre = "Campo Gratis" });
            await AddTestDataAsync(new Campo { Id = 4, IdLicencia = 1, Nombre = "Campo sin lote" });

            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "Lote 1", SuperficieHectareas = 50 });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, IdCampania = 1, IdCampo = 2, Nombre = "Lote 2", SuperficieHectareas = 30 });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 1, IdCampania = 2, IdCampo = 1, Nombre = "Lote viejo", SuperficieHectareas = 10 });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = 2, IdCampania = 3, IdCampo = 3, Nombre = "Lote gratis", SuperficieHectareas = 5 });

            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = null });
            await AddTestDataAsync(new UnidadMedida { Id = 1, Nombre = "Litros", Sigla = "L" });
            await AddTestDataAsync(new Producto { Id = 1, IdLicencia = 1, Nombre = "Glifosato", IdUnidadMedida = 1, Tipo = TipoProductoStockEnum.Agroquimico });
            await AddTestDataAsync(new Producto { Id = 2, IdLicencia = 1, Nombre = "Urea", IdUnidadMedida = null, Tipo = TipoProductoStockEnum.Fertilizante });
        }

        private async Task SembrarEnlaceAsync(int idLicencia, int idCampania, string token, int? idCampo = null, bool revocado = false, DateTime? expiracion = null)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new EnlacePortalPublico
            {
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                IdCampo = idCampo,
                TokenHash = Hash(token),
                FechaCreacion = ahora.AddDays(-1),
                FechaExpiracion = expiracion ?? ahora.AddDays(30),
                DiasVigencia = 30,
                Revocado = revocado,
                RegistrationUser = "tester"
            });
        }

        [Fact]
        public async Task Crear_GeneraTokenHasheadoUrlYVigencia()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(1, null, null);

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.True(dto.Id > 0);
            Assert.Equal(30, dto.DiasVigencia);
            Assert.StartsWith("https://app.test/Portal/Ver/", dto.Url);
            Assert.Contains(Uri.EscapeDataString(dto.Token), dto.Url);
            Assert.True(dto.Token.Length >= 40);
            Assert.True(dto.FechaExpiracion > TimeHelper.GetArgentinaTime());

            var enlace = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync(e => e.Id == dto.Id);
            Assert.Equal(Hash(dto.Token), enlace.TokenHash);
            Assert.NotEqual(dto.Token, enlace.TokenHash);
            Assert.Equal(1, enlace.IdCampania);
            Assert.Null(enlace.IdCampo);
            Assert.Equal(30, enlace.DiasVigencia);
            Assert.False(enlace.Revocado);
            Assert.Null(enlace.FechaRevocacion);
            Assert.Equal(1, enlace.IdLicencia);

            var conCampo = await service.CrearAsync(1, 1, 7);
            Assert.True(conCampo.Success, conCampo.ErrorMessage);
            Assert.Equal(7, conCampo.Data!.DiasVigencia);
            var enlaceCampo = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync(e => e.Id == conCampo.Data.Id);
            Assert.Equal(1, enlaceCampo.IdCampo);

            var configDias = CrearServicio(Config(
                ("App:PublicBaseUrl", "https://app.test/"),
                ("PortalPublico:ExpiracionDias", "15")));
            var rConfig = await configDias.CrearAsync(1, null, null);
            Assert.Equal(15, rConfig.Data!.DiasVigencia);

            var configInvalida = CrearServicio(Config(
                ("App:PublicBaseUrl", "http://app.test"),
                ("PortalPublico:ExpiracionDias", "no-es-numero")));
            var rInvalida = await configInvalida.CrearAsync(1, null, null);
            Assert.True(rInvalida.Success);
            Assert.Equal(30, rInvalida.Data!.DiasVigencia);
        }

        [Fact]
        public async Task Crear_ValidaCampaniaCampoDiasYUrl()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            Assert.Equal("VALIDATION_ERROR", (await service.CrearAsync(0, null, null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearAsync(999, null, null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearAsync(3, null, null)).ErrorCode);

            Assert.Contains("campo", (await service.CrearAsync(1, 0, null)).ErrorMessage);
            Assert.Contains("campo", (await service.CrearAsync(1, 999, null)).ErrorMessage);
            Assert.Contains("campaña", (await service.CrearAsync(1, 4, null)).ErrorMessage);

            Assert.Contains("vigencia", (await service.CrearAsync(1, null, 0)).ErrorMessage);
            Assert.Contains("vigencia", (await service.CrearAsync(1, null, 366)).ErrorMessage);

            var sinUrl = CrearServicio(Config(("App:PublicBaseUrl", "")));
            Assert.Equal("CONFIGURATION_ERROR", (await sinUrl.CrearAsync(1, null, null)).ErrorCode);
            var urlRelativa = CrearServicio(Config(("App:PublicBaseUrl", "/relativa")));
            Assert.Equal("CONFIGURATION_ERROR", (await urlRelativa.CrearAsync(1, null, null)).ErrorCode);
            var urlFtp = CrearServicio(Config(("App:PublicBaseUrl", "ftp://app.test")));
            Assert.Equal("CONFIGURATION_ERROR", (await urlFtp.CrearAsync(1, null, null)).ErrorCode);

            DbContext.Dispose();
            var dbError = await service.CrearAsync(1, null, null);
            Assert.Equal("DATABASE_ERROR", dbError.ErrorCode);
        }

        [Fact]
        public async Task Listar_DevuelveEstadosYNombresYFiltraPorCampania()
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarEnlaceAsync(1, 1, "activo", idCampo: 1);
            await SembrarEnlaceAsync(1, 1, "revocado", revocado: true);
            await SembrarEnlaceAsync(1, 2, "expirado", expiracion: ahora.AddDays(-1));
            var service = CrearServicio();

            var todos = await service.ListarAsync();
            Assert.True(todos.Success);
            Assert.Equal(3, todos.Data!.Count);
            var activo = todos.Data.Single(x => x.Estado == "Activo");
            Assert.Equal("Campaña 2026/27", activo.NombreCampania);
            Assert.Equal("Campo Norte", activo.NombreCampo);
            Assert.Equal("tester", activo.CreadoPor);
            Assert.Equal("Revocado", todos.Data.Single(x => x.Estado == "Revocado").Estado);
            Assert.Equal("Expirado", todos.Data.Single(x => x.Estado == "Expirado").Estado);

            var filtrado = await service.ListarAsync(2);
            Assert.Single(filtrado.Data!);
            Assert.Equal("Expirado", filtrado.Data![0].Estado);

            DbContext.Dispose();
            Assert.Equal("DATABASE_ERROR", (await service.ListarAsync()).ErrorCode);
        }

        [Fact]
        public async Task Revocar_MarcaRevocadoEsIdempotenteYValidaExistencia()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-revocar");
            var enlace = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync();
            var service = CrearServicio();

            Assert.Equal("NOT_FOUND", (await service.RevocarAsync(999)).ErrorCode);

            Assert.True((await service.RevocarAsync(enlace.Id)).Success);
            var revocado = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync(e => e.Id == enlace.Id);
            Assert.True(revocado.Revocado);
            Assert.NotNull(revocado.FechaRevocacion);

            var fecha = revocado.FechaRevocacion;
            Assert.True((await service.RevocarAsync(enlace.Id)).Success);
            var revocado2 = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync(e => e.Id == enlace.Id);
            Assert.Equal(fecha, revocado2.FechaRevocacion);

            DbContext.Dispose();
            Assert.Equal("DATABASE_ERROR", (await service.RevocarAsync(1)).ErrorCode);
        }

        [Fact]
        public async Task Crear_NoAceptaCampoDeOtraLicencia()
        {
            await SembrarBaseAsync();

            var result = await CrearServicio().CrearAsync(1, 3, null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("campo", result.ErrorMessage);
        }

        [Fact]
        public async Task ListarYRevocar_EnlacesDeOtraLicencia_NoSeExponenNiSeModifican()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "propio");
            await SembrarEnlaceAsync(2, 3, "ajeno");
            var service = CrearServicio();

            var listado = await service.ListarAsync();
            Assert.True(listado.Success);
            var propio = Assert.Single(listado.Data!);
            Assert.Equal(1, propio.IdCampania);

            var ajeno = await DbContext.Set<EnlacePortalPublico>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(e => e.IdCampania == 3);

            var revocar = await service.RevocarAsync(ajeno.Id);
            Assert.False(revocar.Success);
            Assert.Equal("NOT_FOUND", revocar.ErrorCode);
            var sigue = await DbContext.Set<EnlacePortalPublico>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(e => e.Id == ajeno.Id);
            Assert.False(sigue.Revocado);
            Assert.Null(sigue.FechaRevocacion);
        }

        [Fact]
        public async Task ObtenerPublico_TokenInvalidoExpiradoRevocadoOCampaniaInexistente_DevuelveNotFoundGenerico()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "expirado", expiracion: TimeHelper.GetArgentinaTime().AddDays(-1));
            await SembrarEnlaceAsync(1, 1, "revocado", revocado: true);
            await SembrarEnlaceAsync(1, 999, "sin-campania");
            var service = CrearServicio();

            foreach (var token in new[] { null, "", "  ", "inexistente", "expirado", "revocado", "sin-campania" })
            {
                var r = await service.ObtenerPublicoAsync(token);
                Assert.False(r.Success, token ?? "null");
                Assert.Equal("NOT_FOUND", r.ErrorCode);
                Assert.Equal("El enlace no existe o ya no está disponible.", r.ErrorMessage);
            }
        }

        [Fact]
        public async Task ObtenerPublico_CampaniaCompleta_DevuelveResumenLaboresComprasConsumosVentasYCierre()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-campania");
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1, IdLicencia = 1, NombreComercial = "Asesor Agro", EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234", LogoContenido = PngValido
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdTipoActividad = 7, IdMoneda = 1,
                Fecha = ahora.AddDays(-2), Rendimiento = 5m, SuperficieCosechada = null, CostoARS = 100m, CostoUSD = 10m
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdLote = 2, IdCultivo = 1, IdTipoActividad = 7, IdMoneda = 1,
                Fecha = ahora.AddDays(-1), Rendimiento = 4m, SuperficieCosechada = 30m, CostoARS = 50m, CostoUSD = 5m
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdTipoActividad = 2, IdMoneda = 1,
                Fecha = ahora.AddDays(-30), CostoARS = 1000m, CostoUSD = 100m
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 2, IdTipoActividad = 4, IdMoneda = 1,
                Fecha = ahora.AddDays(-20), CostoARS = 500m, CostoUSD = 50m
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, TipoGasto = TipoGastoEnum.Insumos, Observacion = "Gasto",
                Fecha = DateOnly.FromDateTime(ahora), Costo = 200m, CostoARS = 200m, CostoUSD = 20m, IdMoneda = 1
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdDeposito = 1, Fecha = DateOnly.FromDateTime(ahora),
                Total = 300m, TotalARS = 300m, TotalUSD = 30m, IdMoneda = 1, Proveedor = "Proveedor"
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 1, IdLicencia = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -5m, CostoUnitario = 10m, CostoTotal = 50m, IdMoneda = 1, IdCampania = 1,
                IdLabor = 1, IdTipoActividad = 2,
                Fecha = DateOnly.FromDateTime(ahora)
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 2, IdLicencia = 1, IdProducto = 2, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -2m, CostoUnitario = null, CostoTotal = null, IdMoneda = 1, IdCampania = 1,
                IdLabor = 1, IdTipoActividad = 2,
                Fecha = DateOnly.FromDateTime(ahora)
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdLote = 1, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 10m, CantidadToneladas = 10m, PrecioTonelada = 100000m, PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m, TotalARS = 1_000_000m, TotalUSD = 1000m, IdMoneda = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdLote = null, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 5m, CantidadToneladas = 5m, PrecioTonelada = 100000m, PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m, TotalARS = 500_000m, TotalUSD = 500m, IdMoneda = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 3, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdLote = 1, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 99m, CantidadToneladas = 99m, PrecioTonelada = 1m, PrecioToneladaARS = 1m, PrecioToneladaUSD = 1m,
                TotalARS = 99m, TotalUSD = 1m, IdMoneda = 1, Anulada = true
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 4, IdLicencia = 1, IdCampania = 2, IdCultivo = 1, IdLote = 3, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 7m, CantidadToneladas = 7m, PrecioTonelada = 1m, PrecioToneladaARS = 1m, PrecioToneladaUSD = 1m,
                TotalARS = 7m, TotalUSD = 1m, IdMoneda = 1
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, NombreCampania = "Campaña 2026/27",
                FechaInicio = ahora.AddMonths(-4), FechaFin = ahora, FechaCreacion = ahora,
                CostoSiembrasArs = 1500m, CostoSiembrasUsd = 150m, GastosTotalesArs = 200m, GastosTotalesUsd = 20m,
                IngresoRealARS = 1_500_000m, IngresoRealUSD = 1500m, MargenBrutoARS = 1_000_000m, MargenBrutoUSD = 1000m,
                MargenRealARS = 1_499_800m, MargenRealUSD = 1498m, RentabilidadReal = 88m,
                ResumenPorCultivoJson = "[]", ResumenPorCampoJson = "[]", ResumenPorLoteJson = "[]", ResumenAcopioJson = "[]"
            });
            var service = CrearServicio();

            var result = await service.ObtenerPublicoAsync("token-campania");

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal("token-campania", dto.Token);
            Assert.Equal("Campaña 2026/27", dto.NombreCampania);
            Assert.Null(dto.NombreCampo);
            Assert.Equal("En Curso", dto.EstadoCampania);
            Assert.Equal(80m, dto.SuperficieTotalHa);
            Assert.Equal(2, dto.CantidadLotes);
            Assert.Equal(2, dto.CantidadCampos);
            Assert.Equal(370m, dto.ToneladasProducidas);
            Assert.Equal(Math.Round(370m / 80m, 2), dto.RendimientoPromedioHa);
            Assert.Equal(2, dto.Lotes.Count);
            Assert.Equal("Campo Norte", dto.Lotes.Single(l => l.Id == 1).Campo);
            Assert.Equal("Soja", dto.Lotes.Single(l => l.Id == 1).Cultivo);
            Assert.Equal(4, dto.Labores.Count);
            Assert.Equal(1650m, dto.CostoLaboresARS);
            Assert.Equal(165m, dto.CostoLaboresUSD);
            Assert.Equal(200m, dto.GastosTotalesARS);
            Assert.Equal(20m, dto.GastosTotalesUSD);
            Assert.Equal(1850m, dto.CostoTotalARS);
            Assert.Equal(185m, dto.CostoTotalUSD);
            Assert.Equal("Asesor Agro", dto.Marca.NombreComercial);
            Assert.Equal("asesor@test.local", dto.Marca.EmailContacto);
            Assert.Equal("+54 11 5555-1234", dto.Marca.TelefonoContacto);
            Assert.StartsWith("data:image/png;base64,", dto.Marca.LogoDataUri);
            Assert.Equal(1, dto.Compras.Cantidad);
            Assert.Equal(300m, dto.Compras.TotalARS);
            Assert.Equal(30m, dto.Compras.TotalUSD);
            Assert.Equal(2, dto.Consumos.Count);
            var consumo = dto.Consumos.Single(c => c.Producto == "Glifosato");
            Assert.Equal(5m, consumo.Cantidad);
            Assert.Equal("Litros", consumo.Unidad);
            Assert.Equal(50m, consumo.CostoTotal);
            Assert.Equal("ARS", consumo.Moneda);
            var consumoUrea = dto.Consumos.Single(c => c.Producto == "Urea");
            Assert.Equal(string.Empty, consumoUrea.Unidad);
            Assert.Equal(0m, consumoUrea.CostoTotal);
            Assert.Equal(2, dto.Ventas.Cantidad);
            Assert.Equal(15m, dto.Ventas.ToneladasVendidas);
            Assert.Equal(1_500_000m, dto.Ventas.TotalARS);
            Assert.Equal(1500m, dto.Ventas.TotalUSD);
            Assert.Equal(2, dto.Ventas.Detalle.Count);
            Assert.True(dto.Cierre.TieneReporte);
            Assert.True(dto.Cierre.PdfDisponible);
            Assert.Equal(1_500_000m, dto.Cierre.IngresoRealARS);
            Assert.Equal(1_499_800m, dto.Cierre.MargenRealARS);
            Assert.Equal(88m, dto.Cierre.RentabilidadReal);
            Assert.Equal(1500m, dto.Cierre.CostoTotalARS);

            var enlace = await DbContext.Set<EnlacePortalPublico>().AsNoTracking().SingleAsync();
            Assert.NotNull(enlace.UltimoAcceso);
        }

        [Fact]
        public async Task ObtenerPublico_LinkDeCampo_FiltraLotesLaboresVentasYOcultaCierreYCompras()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-campo", idCampo: 1);
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdTipoActividad = 2, IdMoneda = 1,
                Fecha = ahora.AddDays(-10), CostoARS = 100m, CostoUSD = 10m
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdLote = 1, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 10m, CantidadToneladas = 10m, PrecioTonelada = 1m, PrecioToneladaARS = 1m, PrecioToneladaUSD = 1m,
                TotalARS = 1000m, TotalUSD = 100m, IdMoneda = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdCultivo = 1, IdLote = null, Fecha = DateOnly.FromDateTime(ahora),
                Cantidad = 5m, CantidadToneladas = 5m, PrecioTonelada = 1m, PrecioToneladaARS = 1m, PrecioToneladaUSD = 1m,
                TotalARS = 500m, TotalUSD = 50m, IdMoneda = 1
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdDeposito = 1, Fecha = DateOnly.FromDateTime(ahora),
                Total = 1m, TotalARS = 1m, TotalUSD = 1m, IdMoneda = 1
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, NombreCampania = "Campaña", FechaInicio = ahora, FechaFin = ahora,
                FechaCreacion = ahora, ResumenPorCultivoJson = "[]", ResumenPorCampoJson = "[]",
                ResumenPorLoteJson = "[]", ResumenAcopioJson = "[]"
            });
            var service = CrearServicio();

            var result = await service.ObtenerPublicoAsync("token-campo");

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal("Campo Norte", dto.NombreCampo);
            Assert.Single(dto.Lotes);
            Assert.Equal(1, dto.CantidadCampos);
            Assert.Equal(50m, dto.SuperficieTotalHa);
            Assert.Single(dto.Labores);
            Assert.Equal(1, dto.Ventas.Cantidad);
            Assert.Equal(1000m, dto.Ventas.TotalARS);
            Assert.Equal(0, dto.Compras.Cantidad);
            Assert.Empty(dto.Consumos);
            Assert.False(dto.Cierre.TieneReporte);
            Assert.False(dto.Cierre.PdfDisponible);
        }

        [Fact]
        public async Task ObtenerPublico_SinLotesNiCosechasNiVentas_DevuelveCeros()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(2, 3, "token-gratis", idCampo: 3);
            var service = CrearServicio();

            var result = await service.ObtenerPublicoAsync("token-gratis");

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal(0m, dto.ToneladasProducidas);
            Assert.Equal(0m, dto.RendimientoPromedioHa);
            Assert.Equal(0m, dto.CostoTotalARS);
            Assert.Equal(0, dto.Ventas.Cantidad);
            Assert.Equal("Planificada", dto.EstadoCampania);
            Assert.Null(dto.Marca.NombreComercial);
        }

        [Fact]
        public async Task ObtenerPublico_MarcaSegunPlanYLogoInvalido()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "premium");
            await SembrarEnlaceAsync(2, 3, "gratis");
            await SembrarEnlaceAsync(3, 10, "legacy-paga");
            await SembrarEnlaceAsync(4, 11, "legacy-gratis");
            await SembrarEnlaceAsync(5, 12, "sin-marca");
            await SembrarEnlaceAsync(6, 13, "plan-inexistente");
            await AddTestDataAsync(new MarcaAsesor { Id = 1, IdLicencia = 1, NombreComercial = "Premium" });
            await AddTestDataAsync(new MarcaAsesor { Id = 2, IdLicencia = 2, NombreComercial = "Gratis" });
            await AddTestDataAsync(new MarcaAsesor { Id = 3, IdLicencia = 3, NombreComercial = "Legacy paga", LogoContenido = new byte[] { 1, 2, 3 } });
            await AddTestDataAsync(new MarcaAsesor { Id = 4, IdLicencia = 4, NombreComercial = "Legacy gratis" });
            await AddTestDataAsync(new MarcaAsesor { Id = 5, IdLicencia = 5, NombreComercial = "Sin marca" });
            await AddTestDataAsync(new MarcaAsesor { Id = 6, IdLicencia = 6, NombreComercial = "Inexistente" });
            var service = CrearServicio();

            Assert.Equal("Premium", (await service.ObtenerPublicoAsync("premium")).Data!.Marca.NombreComercial);
            Assert.Null((await service.ObtenerPublicoAsync("gratis")).Data!.Marca.NombreComercial);
            var legacyPaga = await service.ObtenerPublicoAsync("legacy-paga");
            Assert.Equal("Legacy paga", legacyPaga.Data!.Marca.NombreComercial);
            Assert.Null(legacyPaga.Data.Marca.LogoDataUri);
            Assert.Null((await service.ObtenerPublicoAsync("legacy-gratis")).Data!.Marca.NombreComercial);
            Assert.Null((await service.ObtenerPublicoAsync("sin-marca")).Data!.Marca.NombreComercial);
            Assert.Null((await service.ObtenerPublicoAsync("plan-inexistente")).Data!.Marca.NombreComercial);
        }

        [Fact]
        public async Task ObtenerPublico_MarcaConColoresYTextoPie_MapeaNormalizadoYRespetaPlan()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "premium-brand");
            await SembrarEnlaceAsync(2, 3, "gratis-brand");
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1, IdLicencia = 1, NombreComercial = "Premium",
                ColorPrimario = "#0d6efd", ColorSecundario = "#369",
                TextoPie = "  Pie de campaña del asesor  "
            });
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 2, IdLicencia = 2, NombreComercial = "Gratis",
                ColorPrimario = "#0d6efd", ColorSecundario = "#369",
                TextoPie = "Pie que no debe filtrarse"
            });
            var service = CrearServicio();

            var premium = (await service.ObtenerPublicoAsync("premium-brand")).Data!;
            Assert.Equal("#0D6EFD", premium.Marca.ColorPrimario);
            Assert.Equal("#336699", premium.Marca.ColorSecundario);
            Assert.Equal("Pie de campaña del asesor", premium.Marca.TextoPie);

            var gratis = (await service.ObtenerPublicoAsync("gratis-brand")).Data!;
            Assert.Null(gratis.Marca.NombreComercial);
            Assert.Null(gratis.Marca.ColorPrimario);
            Assert.Null(gratis.Marca.ColorSecundario);
            Assert.Null(gratis.Marca.TextoPie);
        }

        [Fact]
        public async Task ObtenerPublico_MarcaConColoresInvalidos_DescartaValoresSinRomper()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(3, 10, "legacy-invalid");
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 3, IdLicencia = 3, NombreComercial = "Legacy inválida",
                ColorPrimario = "#12345", ColorSecundario = "#FFFF00",
                TextoPie = "  "
            });
            var service = CrearServicio();

            var dto = (await service.ObtenerPublicoAsync("legacy-invalid")).Data!;

            Assert.Equal("Legacy inválida", dto.Marca.NombreComercial);
            Assert.Null(dto.Marca.ColorPrimario);
            Assert.Null(dto.Marca.ColorSecundario);
            Assert.Null(dto.Marca.TextoPie);
        }

        [Fact]
        public async Task ObtenerPublico_ErrorDeBaseDevuelveErrorControlado()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-error");
            var service = CrearServicio();
            DbContext.Dispose();

            var r = await service.ObtenerPublicoAsync("token-error");
            Assert.False(r.Success);
            Assert.Equal("DATABASE_ERROR", r.ErrorCode);
        }

        [Fact]
        public async Task ObtenerPublico_ErrorEnCargaDeDatosDevuelveErrorControlado()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-error");
            var uow = new UnitOfWorkFalla(GetService<IUnitOfWork>(), typeof(Campania));
            var service = new PortalPublicoService(
                uow,
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                Config(("App:PublicBaseUrl", "https://app.test")),
                PdfServiceMock.Object);

            var r = await service.ObtenerPublicoAsync("token-error");

            Assert.False(r.Success);
            Assert.Equal("DATABASE_ERROR", r.ErrorCode);
        }

        private sealed class UnitOfWorkFalla : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Type _tipoQueFalla;

            public UnitOfWorkFalla(IUnitOfWork inner, Type tipoQueFalla)
            {
                _inner = inner;
                _tipoQueFalla = tipoQueFalla;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == _tipoQueFalla)
                    throw new InvalidOperationException("falla simulada");
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        [Fact]
        public async Task ObtenerPdf_GeneraPdfSoloParaPortalDeCampaniaConReporte()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-pdf");
            await SembrarEnlaceAsync(1, 1, "token-campo", idCampo: 1);
            await SembrarEnlaceAsync(1, 2, "token-sin-reporte");
            var service = CrearServicio();

            Assert.Equal("NOT_FOUND", (await service.ObtenerPdfAsync(null)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ObtenerPdfAsync("inexistente")).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ObtenerPdfAsync("token-campo")).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ObtenerPdfAsync("token-sin-reporte")).ErrorCode);

            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, NombreCampania = "Campaña", FechaInicio = ahora, FechaFin = ahora,
                FechaCreacion = ahora, ResumenPorCultivoJson = "[]", ResumenPorCampoJson = "[]",
                ResumenPorLoteJson = "[]", ResumenAcopioJson = "[]"
            });

            var ok = await service.ObtenerPdfAsync("token-pdf");
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal(15000, ok.Data!.Length);
            PdfServiceMock.Verify(p => p.GenerarPdfCierreCampaniaAsync(
                It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()), Times.Once);
        }

        [Fact]
        public async Task ObtenerPdf_ErrorDeBaseDevuelveErrorControlado()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-pdf");
            var service = CrearServicio();
            DbContext.Dispose();
            var r = await service.ObtenerPdfAsync("token-pdf");
            Assert.Equal("DATABASE_ERROR", r.ErrorCode);
        }

        [Fact]
        public async Task Listar_EnlaceSinCampaniaYCampo_DevuelveDatosDisponibles()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Campania { Id = 999, IdLicencia = 1, Nombre = "Campaña huérfana", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = TimeHelper.GetArgentinaTime() });
            await SembrarEnlaceAsync(1, 999, "token-huerfano");
            var service = CrearServicio();

            var r = await service.ListarAsync();

            Assert.True(r.Success);
            var item = Assert.Single(r.Data!);
            Assert.Equal("Campaña huérfana", item.NombreCampania);
            Assert.Null(item.NombreCampo);
        }

        [Fact]
        public async Task ObtenerPublico_CampoInexistenteEnCampaniaYLicenciaInexistente()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 2, "token-sin-lote", idCampo: 2);
            await AddTestDataAsync(new Campania { Id = 30, IdLicencia = 999, Nombre = "Campaña huérfana", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = TimeHelper.GetArgentinaTime() });
            await SembrarEnlaceAsync(999, 30, "token-licencia-inexistente");
            var service = CrearServicio();

            var sinLote = await service.ObtenerPublicoAsync("token-sin-lote");
            Assert.True(sinLote.Success, sinLote.ErrorMessage);
            Assert.Null(sinLote.Data!.NombreCampo);
            Assert.Empty(sinLote.Data.Lotes);
            Assert.Equal(0, sinLote.Data.CantidadCampos);
            Assert.Equal(0m, sinLote.Data.SuperficieTotalHa);
            Assert.Equal(0m, sinLote.Data.RendimientoPromedioHa);
            Assert.Equal(0, sinLote.Data.Ventas.Cantidad);
            Assert.Equal(0m, sinLote.Data.CostoTotalARS);

            var sinLicencia = await service.ObtenerPublicoAsync("token-licencia-inexistente");
            Assert.True(sinLicencia.Success, sinLicencia.ErrorMessage);
            Assert.Null(sinLicencia.Data!.Marca.NombreComercial);
            Assert.Empty(sinLicencia.Data.Lotes);
        }

        [Fact]
        public async Task ObtenerPublico_LoteSinSuperficieCultivoPorCicloYCampoNulo()
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania { Id = 20, IdLicencia = 1, Nombre = "Campaña 20", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campo { Id = 999, IdLicencia = 1, Nombre = "Campo 999" });
            await AddTestDataAsync(new Lote { Id = 20, IdLicencia = 1, IdCampania = 20, IdCampo = 2, Nombre = "Lote sin sup", SuperficieHectareas = null });
            await AddTestDataAsync(new Lote { Id = 21, IdLicencia = 1, IdCampania = 20, IdCampo = 999, Nombre = "Lote sin campo", SuperficieHectareas = 5 });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 20, IdLicencia = 1, IdLote = 20, IdCultivo = 1, IdCampania = 20, FechaInicio = ahora.AddDays(-30)
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 20, IdLicencia = 1, IdCampania = 20, IdCultivo = 1, IdLote = 20,
                Fecha = DateOnly.FromDateTime(ahora), Cantidad = 1m, CantidadToneladas = 1m,
                PrecioTonelada = 100m, PrecioToneladaARS = 100m, PrecioToneladaUSD = 1m,
                TotalARS = 100m, TotalUSD = 1m, IdMoneda = 1
            });
            await SembrarEnlaceAsync(1, 20, "token-campo20", idCampo: 2);
            await SembrarEnlaceAsync(1, 20, "token-campo20-todos");
            await SembrarEnlaceAsync(1, 20, "token-campo999", idCampo: 999);
            var service = CrearServicio();

            var campo = await service.ObtenerPublicoAsync("token-campo20");
            Assert.True(campo.Success, campo.ErrorMessage);
            var lote = Assert.Single(campo.Data!.Lotes);
            Assert.Equal("Soja", lote.Cultivo);
            Assert.Equal(0m, campo.Data.SuperficieTotalHa);
            Assert.Equal(0m, campo.Data.RendimientoPromedioHa);
            Assert.Equal(0m, campo.Data.ToneladasProducidas);
            Assert.Equal("Soja", campo.Data.Ventas.Detalle.Single().Cultivo);

            var todos = await service.ObtenerPublicoAsync("token-campo20-todos");
            Assert.True(todos.Success, todos.ErrorMessage);
            Assert.Equal(2, todos.Data!.Lotes.Count);
            var sinCampo = todos.Data.Lotes.Single(l => l.Id == 21);
            Assert.Equal("Campo 999", sinCampo.Campo);
            Assert.Equal(2, todos.Data.CantidadCampos);
            Assert.Equal(5m, todos.Data.SuperficieTotalHa);

            var campo999 = await service.ObtenerPublicoAsync("token-campo999");
            Assert.True(campo999.Success, campo999.ErrorMessage);
            Assert.Equal("Campo 999", campo999.Data!.NombreCampo);
            Assert.Single(campo999.Data.Lotes);
        }

        [Fact]
        public async Task ObtenerPdf_ErrorEnCargaDeReporteDevuelveErrorControlado()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-pdf");
            var uow = new UnitOfWorkFalla(GetService<IUnitOfWork>(), typeof(ReporteCierreCampania));
            var service = new PortalPublicoService(
                uow,
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                Config(("App:PublicBaseUrl", "https://app.test")),
                PdfServiceMock.Object);

            var r = await service.ObtenerPdfAsync("token-pdf");

            Assert.Equal("DATABASE_ERROR", r.ErrorCode);
        }

        [Fact]
        public async Task ObtenerPublico_PortalDeCampo_NoIncluyeGastosDeCampania()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-campo", idCampo: 1);
            await SembrarEnlaceAsync(1, 1, "token-campania");
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdTipoActividad = 2, IdMoneda = 1,
                Fecha = ahora.AddDays(-5), CostoARS = 100m, CostoUSD = 10m
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, TipoGasto = TipoGastoEnum.Insumos, Observacion = "Gasto campaña",
                Fecha = DateOnly.FromDateTime(ahora), Costo = 200m, CostoARS = 200m, CostoUSD = 20m, IdMoneda = 1
            });
            var service = CrearServicio();

            var campo = (await service.ObtenerPublicoAsync("token-campo")).Data!;
            Assert.False(campo.GastosDisponibles);
            Assert.Equal(0m, campo.GastosTotalesARS);
            Assert.Equal(0m, campo.GastosTotalesUSD);
            Assert.Equal(100m, campo.CostoLaboresARS);
            Assert.Equal(10m, campo.CostoLaboresUSD);
            Assert.Equal(100m, campo.CostoTotalARS);
            Assert.Equal(10m, campo.CostoTotalUSD);

            var campania = (await service.ObtenerPublicoAsync("token-campania")).Data!;
            Assert.True(campania.GastosDisponibles);
            Assert.Equal(200m, campania.GastosTotalesARS);
            Assert.Equal(20m, campania.GastosTotalesUSD);
            Assert.Equal(300m, campania.CostoTotalARS);
            Assert.Equal(30m, campania.CostoTotalUSD);
        }

        [Fact]
        public async Task ObtenerPublico_PortalDeCampo_IncluyeConsumosSoloDeLaboresDelCampo()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-campo", idCampo: 1);
            await SembrarEnlaceAsync(1, 1, "token-campania");
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 10, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdTipoActividad = 3, IdMoneda = 1,
                Fecha = ahora.AddDays(-3), CostoARS = 100m, CostoUSD = 10m
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 11, IdLicencia = 1, IdCampania = 1, IdLote = 2, IdTipoActividad = 3, IdMoneda = 1,
                Fecha = ahora.AddDays(-2), CostoARS = 50m, CostoUSD = 5m
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -5m, CostoUnitario = 10m, CostoTotal = 50m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -7m, CostoUnitario = 10m, CostoTotal = 70m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 11, IdTipoActividad = 3
            });
            var service = CrearServicio();

            var campo = (await service.ObtenerPublicoAsync("token-campo")).Data!;
            var consumoCampo = Assert.Single(campo.Consumos);
            Assert.Equal("Glifosato", consumoCampo.Producto);
            Assert.Equal(5m, consumoCampo.Cantidad);
            Assert.Equal(50m, consumoCampo.CostoTotal);

            var campania = (await service.ObtenerPublicoAsync("token-campania")).Data!;
            var consumoCampania = Assert.Single(campania.Consumos);
            Assert.Equal(12m, consumoCampania.Cantidad);
            Assert.Equal(120m, consumoCampania.CostoTotal);
        }

        [Fact]
        public async Task ObtenerPublico_ConsumosNetos_IncluyeAjustesYDevolucionesDeLaboresYExcluyeDevolucionesDeCompra()
        {
            await SembrarBaseAsync();
            await SembrarEnlaceAsync(1, 1, "token-campo", idCampo: 1);
            await SembrarEnlaceAsync(1, 1, "token-campania");
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Producto
            {
                Id = 3, IdLicencia = 1, Nombre = "Fertilizante", IdUnidadMedida = 1, Tipo = TipoProductoStockEnum.Fertilizante
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 10, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdTipoActividad = 3, IdMoneda = 1,
                Fecha = ahora.AddDays(-3), CostoARS = 100m, CostoUSD = 10m
            });

            // Glifosato: consumo -10 + ajuste +4 + devolución de labor +2 => neto 4 (costo 40).
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -10m, CostoUnitario = 10m, CostoTotal = 100m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 2, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Ajuste,
                Cantidad = 4m, CostoUnitario = 10m, CostoTotal = 40m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 3, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Devolucion,
                Cantidad = 2m, CostoUnitario = 10m, CostoTotal = 20m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });
            // Devolución de compra (IdCompraProducto != null): no debe mezclarse.
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 4, IdLicencia = 1, IdCampania = 1, IdProducto = 1, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Devolucion,
                Cantidad = -3m, CostoUnitario = 10m, CostoTotal = 30m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdCompraProducto = 1, IdCompraProductoDetalle = 1
            });
            // Urea con consumo de labor (unidad nula): se incluye en ambos portales.
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 5, IdLicencia = 1, IdCampania = 1, IdProducto = 2, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -2m, CostoUnitario = 10m, CostoTotal = 20m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 11, IdTipoActividad = 3
            });
            // Ajuste manual sin labor (IdLabor nulo): no es consumo de labor y se excluye.
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 8, IdLicencia = 1, IdCampania = 1, IdProducto = 2, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Ajuste,
                Cantidad = -5m, CostoUnitario = 10m, CostoTotal = 50m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora)
            });
            // Reversión de compra eliminada (sin IdCompraProducto tras desvincular, IdLabor nulo): se excluye.
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 9, IdLicencia = 1, IdCampania = 1, IdProducto = 2, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Devolucion,
                Cantidad = -3m, CostoUnitario = 10m, CostoTotal = 30m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora)
            });
            // Fertilizante con labor eliminada (neto 0): se omite.
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 6, IdLicencia = 1, IdCampania = 1, IdProducto = 3, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Consumo,
                Cantidad = -5m, CostoUnitario = 10m, CostoTotal = 50m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 7, IdLicencia = 1, IdCampania = 1, IdProducto = 3, IdDeposito = 1, Tipo = TipoMovimientoStockEnum.Devolucion,
                Cantidad = 5m, CostoUnitario = 10m, CostoTotal = 50m, IdMoneda = 1, Fecha = DateOnly.FromDateTime(ahora),
                IdLabor = 10, IdTipoActividad = 3
            });

            var service = CrearServicio();

            var campo = (await service.ObtenerPublicoAsync("token-campo")).Data!;
            var consumoCampo = Assert.Single(campo.Consumos);
            Assert.Equal("Glifosato", consumoCampo.Producto);
            Assert.Equal(4m, consumoCampo.Cantidad);
            Assert.Equal(40m, consumoCampo.CostoTotal);
            Assert.Equal("ARS", consumoCampo.Moneda);

            var campania = (await service.ObtenerPublicoAsync("token-campania")).Data!;
            Assert.Equal(2, campania.Consumos.Count);
            var glifosato = campania.Consumos.Single(c => c.Producto == "Glifosato");
            Assert.Equal(4m, glifosato.Cantidad);
            Assert.Equal(40m, glifosato.CostoTotal);
            var urea = campania.Consumos.Single(c => c.Producto == "Urea");
            Assert.Equal(2m, urea.Cantidad);
            Assert.Equal(20m, urea.CostoTotal);
            Assert.DoesNotContain(campania.Consumos, c => c.Producto == "Fertilizante");
        }
    }
}
