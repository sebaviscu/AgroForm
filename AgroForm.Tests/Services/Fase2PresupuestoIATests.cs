using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class Fase2PresupuestoIATests : Fase2TestBase
    {
        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(_handler(request));
        }

        private sealed class FakeProveedorDocumento : IDocumentoIAProviderService, IDocumentoIAProviderConUso
        {
            public int LlamadasExtraer { get; private set; }
            public int LlamadasClasificar { get; private set; }
            public bool Habilitado => true;
            public bool ProveedorRemotoConfigurado { get; set; } = true;
            public int MaxBytes => 5 * 1024 * 1024;
            public int TimeoutSeconds => 30;

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
            {
                LlamadasExtraer++;
                return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("no", "PROVEEDOR_ERROR"));
            }

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
                string pregunta, CancellationToken cancellationToken = default)
            {
                LlamadasClasificar++;
                return Task.FromResult(OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                    new ClasificacionAsistenteDto { Intencion = "StockBajo" }));
            }

            public Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerConUsoAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
            {
                LlamadasExtraer++;
                return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoConUso>.Failure("no", "PROVEEDOR_ERROR"));
            }

            public Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerDesdeTextoConUsoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoConUso>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ResultadoClasificacionConUso>> ClasificarIntencionConUsoAsync(
                string pregunta, CancellationToken cancellationToken = default)
            {
                LlamadasClasificar++;
                return Task.FromResult(OperationResult<ResultadoClasificacionConUso>.SuccessResult(
                    new ResultadoClasificacionConUso
                    {
                        Clasificacion = new ClasificacionAsistenteDto { Intencion = "StockBajo" },
                        Uso = new UsoIAServicio()
                    }));
            }
        }

        private static string PeriodoActual()
            => TimeHelper.GetArgentinaTime().ToString("yyyyMM", CultureInfo.InvariantCulture);

        private static IConfiguration Config(params (string Clave, string? Valor)[] pares)
            => CrearConfig(pares);

        private static IConfiguration ConfigProveedor(params (string Clave, string? Valor)[] extra)
        {
            var pares = new List<(string Clave, string? Valor)>
            {
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-x"),
                ("IA:TranscripcionModelo", "whisper-1"),
                ("IA:TimeoutSeconds", "5")
            };
            pares.AddRange(extra);
            return CrearConfig(pares.ToArray());
        }

        private static HttpResponseMessage JsonResponse(string json)
            => new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        private async Task AgregarLicenciaAsync(int idLicencia, int idPlan = 1)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = idLicencia,
                RazonSocial = "Licencia " + idLicencia,
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = idPlan
            });
        }

        private async Task AgregarConsumoAsync(
            int id,
            int idLicencia,
            string servicio,
            int cantidad,
            long tokensEntrada = 0,
            long tokensSalida = 0,
            decimal costo = 0m)
        {
            await AddTestDataAsync(new ConsumoServicio
            {
                Id = id,
                IdLicencia = idLicencia,
                Servicio = servicio,
                Periodo = PeriodoActual(),
                Cantidad = cantidad,
                TokensEntrada = tokensEntrada,
                TokensSalida = tokensSalida,
                CostoEstimadoUsd = costo
            });
        }

        [Fact]
        public async Task PresupuestoGlobal_AgotadoCortaSinLlamarProveedores()
        {
            await SembrarNucleoAsync(cupoIA: null);
            await AgregarLicenciaAsync(2);
            await AgregarConsumoAsync(1, 1, "IA", 1, costo: 0.6m);
            await AgregarConsumoAsync(2, 2, "DocumentoIA", 1, costo: 0.5m);

            var config = ConfigProveedor(("IA:PresupuestoMensualUsdGlobal", "1.0"));
            var periodo = PeriodoActual();

            var validacion = await PresupuestoIAHelper.ValidarDisponibleAsync(
                Uow, config, TenantAccessor, periodo, 1);
            Assert.False(validacion.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", validacion.ErrorCode);
            Assert.False(TenantAccessor.Current?.EsScopeSistema ?? false);

            var llamadasHttp = 0;
            HttpMessageHandler Handler() => new StubHandler(_ =>
            {
                llamadasHttp++;
                return JsonResponse("""{"choices":[{"message":{"content":"{}"}}]}""");
            });

            var extraccion = new ExtraccionLaborIAService(
                new StubHttpClientFactory(Handler()),
                config,
                NullLogger<ExtraccionLaborIAService>.Instance,
                Uow,
                TenantAccessor,
                Contexto);
            var rExtraccion = await extraccion.ExtraerAsync(new ExtraccionLaborRequest
            {
                Texto = "Pulvericé el lote 3",
                FechaReferencia = TimeHelper.GetArgentinaTime()
            });
            Assert.False(rExtraccion.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", rExtraccion.ErrorCode);

            var transcripcion = new TranscripcionAudioService(
                new StubHttpClientFactory(Handler()),
                config,
                NullLogger<TranscripcionAudioService>.Instance,
                Uow,
                TenantAccessor,
                Contexto);
            var rTranscripcion = await transcripcion.TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.False(rTranscripcion.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", rTranscripcion.ErrorCode);

            var documentoProvider = new DocumentoIAProviderService(
                config,
                new StubHttpClientFactory(Handler()),
                NullLogger<DocumentoIAProviderService>.Instance,
                Uow,
                TenantAccessor,
                Contexto);
            var rDocumentoProvider = await documentoProvider.ExtraerAsync(
                "r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(rDocumentoProvider.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", rDocumentoProvider.ErrorCode);

            Assert.Equal(0, llamadasHttp);

            var asistenteProvider = new FakeProveedorDocumento { ProveedorRemotoConfigurado = true };
            var asistente = new AsistenteIAService(
                Uow,
                NullLogger<AsistenteIAService>.Instance,
                Contexto,
                Config(
                    ("AsistenteIA:Habilitado", "true"),
                    ("AsistenteIA:TimeoutSeconds", "5"),
                    ("IA:PresupuestoMensualUsdGlobal", "1.0")),
                asistenteProvider,
                TenantAccessor);
            var rAsistente = await asistente.ConsultarAsync(
                new ConsultaAsistenteRequest { Pregunta = "stock bajo" });
            Assert.False(rAsistente.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", rAsistente.ErrorCode);
            Assert.Equal(0, asistenteProvider.LlamadasClasificar);

            var documentoService = new DocumentoExtraidoService(
                Uow,
                NullLogger<DocumentoExtraidoService>.Instance,
                Contexto,
                config,
                new FakeProveedorDocumento(),
                GetService<IActividadService>(),
                GetService<ICicloCultivoService>(),
                GetService<ICompraProductoService>(),
                TenantAccessor);
            var rSubida = await documentoService.SubirYProcesarAsync(
                "analisis.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6,5"), null);
            Assert.False(rSubida.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", rSubida.ErrorCode);
            Assert.Empty(await DbContext.DocumentosExtraidos.AsNoTracking().ToListAsync());
        }

        [Fact]
        public async Task PresupuestoPorLicencia_SoloCortaLaLicenciaAgotada()
        {
            await SembrarNucleoAsync(cupoIA: null);
            await AgregarLicenciaAsync(2);
            await AgregarConsumoAsync(1, 1, "IA", 1, costo: 1.0m);
            await AgregarConsumoAsync(2, 2, "IA", 1, costo: 0.1m);

            var config = Config(("IA:PresupuestoMensualUsdPorLicencia", "1.0"));
            var periodo = PeriodoActual();

            var licencia1 = await PresupuestoIAHelper.ValidarDisponibleAsync(
                Uow, config, TenantAccessor, periodo, 1);
            Assert.False(licencia1.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", licencia1.ErrorCode);

            using (TenantAccessor.BeginScope(new TenantScope(2, 1, 2, "user2", esSuperAdmin: false)))
            {
                var licencia2 = await PresupuestoIAHelper.ValidarDisponibleAsync(
                    Uow, config, TenantAccessor, periodo, 2);
                Assert.True(licencia2.Success, licencia2.ErrorMessage);
            }

            // El presupuesto global vacío/0 no limita.
            var ilimitado = await PresupuestoIAHelper.ValidarDisponibleAsync(
                Uow, Config(("IA:PresupuestoMensualUsdGlobal", "0")), TenantAccessor, periodo, 1);
            Assert.True(ilimitado.Success);

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert consumo por licencia"))
            {
                var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
                Assert.Equal(2, consumos.Count);
            }
        }

        [Fact]
        public async Task AlertasConsumo_Cupo_LogWarning80YError100SinBloquearConsumo()
        {
            await SembrarNucleoAsync(cupoIA: 10);
            await AgregarConsumoAsync(1, 1, "IA", 7);

            var logger = new ListLogger<ConsumoServicioService>();
            var servicio = new ConsumoServicioService(
                Uow,
                logger,
                Contexto,
                Config(),
                TenantAccessor);

            var r1 = await servicio.RegistrarAsync("IA", 1, fecha: TimeHelper.GetArgentinaTime());
            Assert.True(r1.Success, r1.ErrorMessage);
            Assert.Equal(8, r1.Data!.Cantidad);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == Microsoft.Extensions.Logging.LogLevel.Warning
                && e.Mensaje.Contains("80%", StringComparison.Ordinal)
                && e.Mensaje.Contains("cupo", StringComparison.Ordinal));
            Assert.DoesNotContain(logger.Entradas, e => e.Nivel == Microsoft.Extensions.Logging.LogLevel.Error);

            logger.Entradas.Clear();
            var r2 = await servicio.RegistrarAsync("IA", 1, fecha: TimeHelper.GetArgentinaTime());
            Assert.True(r2.Success);
            Assert.Equal(9, r2.Data!.Cantidad);

            logger.Entradas.Clear();
            var r3 = await servicio.RegistrarAsync("IA", 1, fecha: TimeHelper.GetArgentinaTime());
            Assert.True(r3.Success, r3.ErrorMessage);
            Assert.Equal(10, r3.Data!.Cantidad);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == Microsoft.Extensions.Logging.LogLevel.Error
                && e.Mensaje.Contains("100%", StringComparison.Ordinal)
                && e.Mensaje.Contains("cupo", StringComparison.Ordinal));

            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(10, fila.Cantidad);
        }

        [Fact]
        public async Task AlertasPresupuesto_PorLicenciaYGlobal_Log80Y100()
        {
            await SembrarNucleoAsync(cupoIA: null);
            await AgregarLicenciaAsync(2);
            await AgregarConsumoAsync(1, 1, "IA", 1, costo: 0.7m);

            var logger = new ListLogger<ConsumoServicioService>();
            var servicio = new ConsumoServicioService(
                Uow,
                logger,
                Contexto,
                Config(("IA:PresupuestoMensualUsdPorLicencia", "1.0")),
                TenantAccessor);

            var r80 = await servicio.RegistrarAsync("IA", 1, 0, 0, 0.1m, TimeHelper.GetArgentinaTime());
            Assert.True(r80.Success, r80.ErrorMessage);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == Microsoft.Extensions.Logging.LogLevel.Warning
                && e.Mensaje.Contains("80%", StringComparison.Ordinal)
                && e.Mensaje.Contains("presupuesto mensual de IA por licencia", StringComparison.Ordinal));

            logger.Entradas.Clear();
            var r100 = await servicio.RegistrarAsync("IA", 1, 0, 0, 0.2m, TimeHelper.GetArgentinaTime());
            Assert.True(r100.Success, r100.ErrorMessage);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == Microsoft.Extensions.Logging.LogLevel.Error
                && e.Mensaje.Contains("100%", StringComparison.Ordinal)
                && e.Mensaje.Contains("presupuesto mensual de IA por licencia", StringComparison.Ordinal));
            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(1.0m, fila.CostoEstimadoUsd);
        }

        [Fact]
        public async Task AlertasPresupuesto_GlobalSumaOtrasLicenciasSinExponerMontos()
        {
            await SembrarNucleoAsync(cupoIA: null);
            await AgregarLicenciaAsync(2);
            await AgregarConsumoAsync(1, 1, "IA", 1, costo: 0.5m);
            await AgregarConsumoAsync(2, 2, "DocumentoIA", 1, costo: 0.4m);

            var logger = new ListLogger<ConsumoServicioService>();
            var servicio = new ConsumoServicioService(
                Uow,
                logger,
                Contexto,
                Config(("IA:PresupuestoMensualUsdGlobal", "1.0")),
                TenantAccessor);

            var r = await servicio.RegistrarAsync("IA", 1, 0, 0, 0.1m, TimeHelper.GetArgentinaTime());
            Assert.True(r.Success, r.ErrorMessage);
            var error = logger.Entradas.Single(e =>
                e.Nivel == Microsoft.Extensions.Logging.LogLevel.Error
                && e.Mensaje.Contains("100%", StringComparison.Ordinal)
                && e.Mensaje.Contains("presupuesto global mensual de IA", StringComparison.Ordinal));
            Assert.DoesNotContain("0.4", error.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("0,4", error.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("0.5", error.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("0,5", error.Mensaje, StringComparison.Ordinal);
            Assert.False(TenantAccessor.Current?.EsScopeSistema ?? false);
        }

        [Fact]
        public async Task ObtenerEstadoPresupuesto_ExponeCupoYPorcentajes()
        {
            await SembrarNucleoAsync(cupoIA: 10);
            await AgregarLicenciaAsync(2);
            await AgregarConsumoAsync(1, 1, "IA", 8, tokensEntrada: 100, tokensSalida: 20, costo: 0.8m);
            await AddTestDataAsync(new ConsumoServicio
            {
                Id = 2,
                IdLicencia = 1,
                Servicio = "DocumentoIA",
                Periodo = PeriodoActual(),
                Cantidad = 1,
                TokensEntrada = 30,
                TokensSalida = 5,
                CostoEstimadoUsd = 0.1m
            });
            await AgregarConsumoAsync(3, 2, "IA", 2, costo: 0.3m);

            var servicio = new ConsumoServicioService(
                Uow,
                NullLogger<ConsumoServicioService>.Instance,
                Contexto,
                Config(
                    ("IA:PresupuestoMensualUsdPorLicencia", "1.0"),
                    ("IA:PresupuestoMensualUsdGlobal", "2.0")),
                TenantAccessor);

            var estado = await servicio.ObtenerEstadoPresupuestoAsync("IA", TimeHelper.GetArgentinaTime());
            Assert.True(estado.Success, estado.ErrorMessage);
            var d = estado.Data!;
            Assert.Equal("IA", d.Servicio);
            Assert.Equal(PeriodoActual(), d.Periodo);
            Assert.Equal(8, d.Cantidad);
            Assert.Equal(100, d.TokensEntrada);
            Assert.Equal(20, d.TokensSalida);
            Assert.Equal(0.8m, d.CostoEstimadoUsd);
            Assert.Equal(10, d.CupoMes);
            Assert.Equal(9, d.ConsumoMes);
            Assert.Equal(0.9m, d.PorcentajeCupo);
            Assert.Equal("Alerta80", d.EstadoCupo);
            Assert.Equal(1.0m, d.PresupuestoMensualUsdPorLicencia);
            Assert.Equal(0.9m, d.PorcentajePresupuestoPorLicencia);
            Assert.Equal("Alerta80", d.EstadoPresupuestoPorLicencia);
            Assert.Equal(2.0m, d.PresupuestoMensualUsdGlobal);
            Assert.Equal(0.6m, d.PorcentajePresupuestoGlobal);
            Assert.Equal("Normal", d.EstadoPresupuestoGlobal);

            var invalido = await servicio.ObtenerEstadoPresupuestoAsync(" ");
            Assert.Equal("VALIDATION_ERROR", invalido.ErrorCode);
        }
    }
}
