using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de IAPrecios, IACostosHelper, PresupuestoIAHelper,
    /// AlertasConsumoIA y ramas de error/retry de ConsumoServicioService.
    /// </summary>
    public class Fase2CoberturaCostosIAYConsumoTests : Fase2TestBase
    {
        private sealed class UnitOfWorkFallaRepo : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Type _tipoFalla;
            private readonly Exception _excepcion;

            public UnitOfWorkFallaRepo(IUnitOfWork inner, Type tipoFalla, Exception excepcion)
            {
                _inner = inner;
                _tipoFalla = tipoFalla;
                _excepcion = excepcion;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == _tipoFalla)
                    throw _excepcion;
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class UnitOfWorkSaveCustom : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<Task<int>> _save;

            public UnitOfWorkSaveCustom(IUnitOfWork inner, Func<Task<int>> save)
            {
                _inner = inner;
                _save = save;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => _save();
        }

        private sealed class ThrowingLogger : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
                => throw new InvalidOperationException("logger roto");
        }

        private static string PeriodoActual()
            => ConsumoServicioService.ObtenerPeriodo(TimeHelper.GetArgentinaTime());

        // ============================================================
        // IAPrecios / IACostosHelper
        // ============================================================

        [Fact]
        public void IAPrecios_ModeloCompletoAudioEInvalidoUsaDefaultsYCaseInsensitive()
        {
            var config = CrearConfig(
                ("IA:Precios:EntradaUsdPor1K", "0.1"),
                ("IA:Precios:SalidaUsdPor1K", "0.2"),
                ("IA:Precios:AudioUsdPorMinuto", "0.3"),
                ("IA:Precios:Modelos:modelo-full:EntradaUsdPor1K", "1"),
                ("IA:Precios:Modelos:modelo-full:SalidaUsdPor1K", "2"),
                ("IA:Precios:Modelos:modelo-full:AudioUsdPorMinuto", "3"),
                ("IA:Precios:Modelos:modelo-vacio:EntradaUsdPor1K", "  "),
                ("IA:Precios:Modelos:modelo-vacio:SalidaUsdPor1K", "4"));
            var precios = IAPreciosSettings.From(config);

            var full = precios.ParaModelo("  MODELO-FULL  ");
            Assert.Equal(1m, full.EntradaUsdPor1K);
            Assert.Equal(2m, full.SalidaUsdPor1K);
            Assert.Equal(3m, full.AudioUsdPorMinuto);

            var vacio = precios.ParaModelo("modelo-vacio");
            Assert.Equal(0.1m, vacio.EntradaUsdPor1K);
            Assert.Equal(4m, vacio.SalidaUsdPor1K);
            Assert.Equal(0.3m, vacio.AudioUsdPorMinuto);

            var nulo = IAPreciosSettings.From(null);
            Assert.Equal(0m, nulo.EntradaUsdPor1K);
            Assert.Equal(0m, nulo.PresupuestoMensualUsdGlobal);
            Assert.Equal(0m, nulo.PorDefecto.CalcularCosto(1000, 1000, 60));
        }

        [Fact]
        public void IACostosHelper_PropiedadesMayusculasDecimalesYValoresRaros()
        {
            UsoIA Parse(string json)
            {
                using var doc = JsonDocument.Parse(json);
                return IACostosHelper.ParsearUso(doc.RootElement);
            }

            var mayusculas = Parse("""{"USAGE":{"PROMPT_TOKENS":12,"COMPLETION_TOKENS":8,"SECONDS":3.5}}""");
            Assert.Equal(12, mayusculas.TokensEntrada);
            Assert.Equal(8, mayusculas.TokensSalida);
            Assert.Equal(3.5m, mayusculas.SegundosAudio);

            var decimales = Parse("""{"usage":{"prompt_tokens":12.9,"input_tokens":99,"completion_tokens":8.1,"seconds":12.75}}""");
            Assert.Equal(12, decimales.TokensEntrada);
            Assert.Equal(8, decimales.TokensSalida);
            Assert.Equal(12.75m, decimales.SegundosAudio);

            var textoDecimal = Parse("""{"usage":{"prompt_tokens":"12.9","completion_tokens":"8","seconds":"  4.5  "}}""");
            Assert.Equal(12, textoDecimal.TokensEntrada);
            Assert.Equal(8, textoDecimal.TokensSalida);
            Assert.Equal(4.5m, textoDecimal.SegundosAudio);

            var cadenasVacias = Parse("""{"usage":{"prompt_tokens":"  ","completion_tokens":"0","seconds":"","duration":"-3","audio_seconds":true}}""");
            Assert.Equal(0, cadenasVacias.TokensEntrada);
            Assert.Equal(0, cadenasVacias.TokensSalida);
            Assert.Equal(0m, cadenasVacias.SegundosAudio);

            var fueraDeRango = Parse("""{"usage":{"prompt_tokens":1e30,"completion_tokens":{"a":1},"seconds":null}}""");
            Assert.Equal(0, fueraDeRango.TokensEntrada);
            Assert.Equal(0, fueraDeRango.TokensSalida);
            Assert.Equal(0m, fueraDeRango.SegundosAudio);

            Assert.Equal(0m, IACostosHelper.CalcularCosto(null, new UsoIA { TokensEntrada = 1 }));
            Assert.Equal(0m, IACostosHelper.CalcularCosto(new IAPreciosModelo(), null));
            Assert.Equal(0m, IACostosHelper.CalcularCosto(new IAPreciosModelo(), new UsoIA()));

            var precio = new IAPreciosModelo { EntradaUsdPor1K = 0.1m, SalidaUsdPor1K = 0.2m, AudioUsdPorMinuto = 0.3m };
            Assert.Equal(0.001m + 0.002m + 0.003m,
                IACostosHelper.CalcularCosto(precio, new UsoIA { TokensEntrada = 10, TokensSalida = 10, SegundosAudio = 0.6m }));
        }

        // ============================================================
        // PresupuestoIAHelper / AlertasConsumoIA
        // ============================================================

        [Fact]
        public async Task Presupuesto_SinPresupuestoConfiguradoConPresupuestoYFallbackNoVerificable()
        {
            var sinConfig = await PresupuestoIAHelper.ValidarDisponibleAsync(Uow, CrearConfig(), TenantAccessor, "202612", 1);
            Assert.True(sinConfig.Success);

            // Presupuesto global configurado sin tenantAccessor y sin presupuesto por licencia: no aplica.
            var sinAccessor = await PresupuestoIAHelper.ValidarDisponibleAsync(
                Uow, CrearConfig(("IA:PresupuestoMensualUsdGlobal", "10")), null, "202612", 1);
            Assert.True(sinAccessor.Success);

            // Si la lectura del consumo falla, el presupuesto no se puede verificar y falla cerrado.
            var uowFalla = new UnitOfWorkFallaRepo(
                Uow, typeof(ConsumoServicio), new InvalidOperationException("db caida"));
            var porLicencia = await PresupuestoIAHelper.ValidarDisponibleAsync(
                uowFalla,
                CrearConfig(("IA:PresupuestoMensualUsdPorLicencia", "1")),
                TenantAccessor,
                "202612",
                1);
            Assert.False(porLicencia.Success);
            Assert.Equal("PRESUPUESTO_NO_VERIFICABLE", porLicencia.ErrorCode);

            var global = await PresupuestoIAHelper.ValidarDisponibleAsync(
                uowFalla,
                CrearConfig(("IA:PresupuestoMensualUsdGlobal", "1")),
                TenantAccessor,
                "202612",
                1);
            Assert.False(global.Success);
            Assert.Equal("PRESUPUESTO_NO_VERIFICABLE", global.ErrorCode);

            // Cancelacion solicitada por el llamador se propaga.
            var uowCancela = new UnitOfWorkFallaRepo(
                Uow, typeof(ConsumoServicio), new OperationCanceledException());
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                PresupuestoIAHelper.ValidarDisponibleAsync(
                    uowCancela,
                    CrearConfig(("IA:PresupuestoMensualUsdPorLicencia", "1")),
                    TenantAccessor,
                    "202612",
                    1,
                    cts.Token));
        }

        [Fact]
        public void ClasificarEstado_CubreLosCuatroRangos()
        {
            Assert.Equal("SinLimite", AlertasConsumoIA.ClasificarEstado(null));
            Assert.Equal("Normal", AlertasConsumoIA.ClasificarEstado(0.79m));
            Assert.Equal("Alerta80", AlertasConsumoIA.ClasificarEstado(0.8m));
            Assert.Equal("Alerta80", AlertasConsumoIA.ClasificarEstado(0.99m));
            Assert.Equal("Agotado", AlertasConsumoIA.ClasificarEstado(1m));
            Assert.Equal("Agotado", AlertasConsumoIA.ClasificarEstado(1.5m));
        }

        [Fact]
        public async Task AlertasConsumoIA_SinLoggerSinLicenciaSinAlertasYErrorNoLanza()
        {
            var logger = new ListLogger<object>();
            await AlertasConsumoIA.EvaluarAsync(null, Uow, 1, "IA", PeriodoActual(), CrearConfig(), TenantAccessor);
            await AlertasConsumoIA.EvaluarAsync(logger, Uow, null, "IA", PeriodoActual(), CrearConfig(), TenantAccessor);
            Assert.Empty(logger.Entradas);

            // Licencia inexistente, sin presupuestos: no hay alertas que emitir.
            await AlertasConsumoIA.EvaluarAsync(logger, Uow, 99, "OtroServicio", PeriodoActual(), CrearConfig(), TenantAccessor);
            Assert.Empty(logger.Entradas);

            // Licencia existente sin cupo para el servicio desconocido.
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia", Activo = true, EsPlanGratuito = true
            });
            await AlertasConsumoIA.EvaluarAsync(logger, Uow, 1, "OtroServicio", PeriodoActual(), CrearConfig(), TenantAccessor);
            Assert.Empty(logger.Entradas);

            // Error durante la evaluacion: se registra warning y nunca se propaga.
            var uowFalla = new UnitOfWorkFallaRepo(
                Uow, typeof(Licencia), new InvalidOperationException("falla"));
            await AlertasConsumoIA.EvaluarAsync(logger, uowFalla, 1, "IA", PeriodoActual(), CrearConfig(), TenantAccessor);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Warning
                && e.Mensaje.Contains("No se pudo evaluar alertas", StringComparison.Ordinal));

            // Si el logger tambien falla, el error se absorbe.
            await AlertasConsumoIA.EvaluarAsync(
                new ThrowingLogger(), uowFalla, 1, "IA", PeriodoActual(), CrearConfig(), TenantAccessor);
        }

        // ============================================================
        // ConsumoServicioService
        // ============================================================

        [Fact]
        public async Task Consumo_ValidaNombresLargosYRegistrarErrorDeBaseYSaveFailedYColision()
        {
            var largo = new string('a', 51);
            var servicio = new ConsumoServicioService(Uow, NullLogger<ConsumoServicioService>.Instance, Contexto);

            Assert.Equal("VALIDATION_ERROR", (await servicio.ObtenerConsumoAsync(largo)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.RegistrarAsync(largo, 1)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await servicio.ObtenerEstadoPresupuestoAsync(largo)).ErrorCode);

            var uowError = new UnitOfWorkSaveCustom(Uow, () => throw new InvalidOperationException("db caida"));
            var servicioError = new ConsumoServicioService(
                uowError, NullLogger<ConsumoServicioService>.Instance, Contexto);
            var rError = await servicioError.RegistrarAsync("IA", 1);
            Assert.False(rError.Success);
            Assert.Equal("DATABASE_ERROR", rError.ErrorCode);
            Assert.Equal("No se pudo registrar el consumo del servicio.", rError.ErrorMessage);

            var uowCero = new UnitOfWorkSaveCustom(Uow, () => Task.FromResult(0));
            var servicioCero = new ConsumoServicioService(
                uowCero, NullLogger<ConsumoServicioService>.Instance, Contexto);
            var rCero = await servicioCero.RegistrarAsync("IA", 1);
            Assert.False(rCero.Success);
            Assert.Equal("SAVE_FAILED", rCero.ErrorCode);

            // Primera escritura colisiona por indice unico; el segundo intento persiste.
            var llamadas = 0;
            var uowColision = new UnitOfWorkSaveCustom(Uow, () =>
            {
                llamadas++;
                if (llamadas == 1)
                {
                    throw new DbUpdateException(
                        "duplicate key",
                        new InvalidOperationException("Violation of UNIQUE KEY UX_ConsumosServicio"));
                }
                return Uow.SaveAsync();
            });
            var servicioColision = new ConsumoServicioService(
                uowColision, NullLogger<ConsumoServicioService>.Instance, Contexto);
            var rColision = await servicioColision.RegistrarAsync("IA", 2, 10, 5, 0.25m);
            Assert.True(rColision.Success, rColision.ErrorMessage);
            Assert.Equal(2, llamadas);
            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(2, fila.Cantidad);
            Assert.Equal(10, fila.TokensEntrada);
            Assert.Equal(5, fila.TokensSalida);
            Assert.Equal(0.25m, fila.CostoEstimadoUsd);
        }

        [Fact]
        public async Task Consumo_ObtenerConsumoErrorDeBase_devuelveDatabaseError()
        {
            var servicio = new ConsumoServicioService(Uow, NullLogger<ConsumoServicioService>.Instance, Contexto);
            DbContext.Dispose();

            var resultado = await servicio.ObtenerConsumoAsync("IA");

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task Consumo_EstadoPresupuesto_WhatsAppSinLicenciaYErrorDeBase()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1, Codigo = "Premium", Nombre = "Premium", Activo = true,
                PermiteWhatsApp = true, PermiteIA = true, CupoWhatsAppMes = 100, CupoIAMes = 50
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia", Activo = true, EsPlanGratuito = false, IdPlan = 1
            });
            await AddTestDataAsync(new ConsumoServicio
            {
                Id = 1, IdLicencia = 1, Servicio = "WhatsApp", Periodo = PeriodoActual(), Cantidad = 10
            });

            var config = CrearConfig(
                ("IA:PresupuestoMensualUsdPorLicencia", "1"),
                ("IA:PresupuestoMensualUsdGlobal", "2"));
            var servicio = new ConsumoServicioService(
                Uow, NullLogger<ConsumoServicioService>.Instance, Contexto, config, TenantAccessor);

            var estado = await servicio.ObtenerEstadoPresupuestoAsync("WhatsApp", TimeHelper.GetArgentinaTime());
            Assert.True(estado.Success, estado.ErrorMessage);
            Assert.Equal(100, estado.Data!.CupoMes);
            Assert.Equal(10, estado.Data.ConsumoMes);
            Assert.Equal(0.1m, estado.Data.PorcentajeCupo);
            Assert.Equal("Normal", estado.Data.EstadoCupo);
            Assert.Equal(1m, estado.Data.PresupuestoMensualUsdPorLicencia);
            Assert.Equal(2m, estado.Data.PresupuestoMensualUsdGlobal);

            // Sin licencia en el contexto ni en el tenant: devuelve el resumen sin cupo.
            var sinLicencia = new Mock<IUserContext>();
            sinLicencia.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var servicioSinLicencia = new ConsumoServicioService(
                Uow, NullLogger<ConsumoServicioService>.Instance, sinLicencia.Object, null, null);
            var estadoSin = await servicioSinLicencia.ObtenerEstadoPresupuestoAsync("WhatsApp");
            Assert.True(estadoSin.Success);
            Assert.Null(estadoSin.Data!.CupoMes);
            Assert.Equal(0m, estadoSin.Data.PresupuestoMensualUsdPorLicencia);

            // Error de base: mensaje controlado.
            DbContext.Dispose();
            var error = await servicio.ObtenerEstadoPresupuestoAsync("WhatsApp");
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
        }

        [Fact]
        public async Task Consumo_EstadoPresupuesto_CancelacionSePropaga()
        {
            var servicio = new ConsumoServicioService(
                Uow, NullLogger<ConsumoServicioService>.Instance, Contexto,
                CrearConfig(("IA:PresupuestoMensualUsdGlobal", "1")), TenantAccessor);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                servicio.ObtenerEstadoPresupuestoAsync("IA", null, cts.Token));
        }
    }
}
