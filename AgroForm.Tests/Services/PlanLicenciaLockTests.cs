using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PlanLicenciaLockTests : ServiceTestBase
    {
        [Fact]
        public async Task AdquirirAsync_MismaLicencia_SerializaYLiberaReferencias()
        {
            var primero = await PlanLicenciaLock.AdquirirAsync(null, 9001);
            var segundoTask = PlanLicenciaLock.AdquirirAsync(null, 9001);

            Assert.False(segundoTask.IsCompleted);

            primero.Dispose();
            primero.Dispose(); // idempotente

            var segundo = await segundoTask.WaitAsync(TimeSpan.FromSeconds(10));
            segundo.Dispose();

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9001"));

            // Luego de liberar todo, la licencia se puede volver a adquirir.
            var tercero = await PlanLicenciaLock.AdquirirAsync(null, 9001)
                .WaitAsync(TimeSpan.FromSeconds(10));
            tercero.Dispose();
            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9001"));
        }

        [Fact]
        public async Task AdquirirAsync_LicenciasDistintas_NoSeBloquean()
        {
            var primero = await PlanLicenciaLock.AdquirirAsync(null, 9002);
            // Si compartieran el semáforo, el timeout interno de 5 s devolvería
            // un handle no adquirido y las aserciones siguientes fallarían; el
            // WaitAsync de 10 s evita además un cuelgue indefinido del test.
            var segundo = await PlanLicenciaLock.AdquirirAsync(null, 9003)
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9002"));
            Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9003"));

            primero.Dispose();
            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9002"));
            Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9003"));

            segundo.Dispose();
            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9003"));
        }

        [Fact]
        public async Task AdquirirAsync_Cancelado_LimpiaReferencias()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => PlanLicenciaLock.AdquirirAsync(null, 9004, cts.Token));

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9004"));
        }

        [Fact]
        public async Task ReferenciasRecurso_Y_ContarRecursosActivos_ReflejanEstado()
        {
            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9007"));
            Assert.Equal(0, PlanLicenciaLock.ContarRecursosActivos("plan-licencia:9007"));

            await using var handle = await PlanLicenciaLock.AdquirirRecursoAsync(null, "plan-licencia:9007");

            Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9007"));
            Assert.Equal(1, PlanLicenciaLock.ContarRecursosActivos("plan-licencia:9007"));
        }

        [Fact]
        public async Task DisposeAsync_EsIdempotenteYLiberaReferencias()
        {
            var handle = await PlanLicenciaLock.AdquirirAsync(null, 9006);
            Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9006"));

            handle.Dispose();
            handle.Dispose();
            await handle.DisposeAsync();

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9006"));
        }

        [Fact]
        public async Task EjecutarAsync_SinContexto_EjecutaOperacionYLiberaLock()
        {
            var handle = await PlanLicenciaLock.AdquirirAsync(null, 9008);
            try
            {
                var resultado = await handle.EjecutarAsync(
                    () => Task.FromResult(OperationResult<int>.SuccessResult(42)));

                Assert.True(resultado.Success);
                Assert.Equal(42, resultado.Data);
            }
            finally
            {
                await handle.DisposeAsync();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9008"));
        }

        [Fact]
        public async Task EjecutarAsync_ConInMemory_EjecutaOperacionYLiberaLock()
        {
            var unitOfWork = GetService<IUnitOfWork>();
            var handle = await PlanLicenciaLock.AdquirirAsync(unitOfWork, 9009);
            try
            {
                var resultado = await handle.EjecutarAsync(
                    () => Task.FromResult(OperationResult<string>.SuccessResult("ok")));

                Assert.True(resultado.Success);
                Assert.Equal("ok", resultado.Data);
            }
            finally
            {
                await handle.DisposeAsync();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9009"));
        }

        [Fact]
        public async Task EjecutarAsync_CuandoOperacionDevuelveFalla_RetornaFallaYLiberaLock()
        {
            var handle = await PlanLicenciaLock.AdquirirAsync(null, 9010);
            try
            {
                var resultado = await handle.EjecutarAsync(
                    () => Task.FromResult(OperationResult<int>.Failure("falló", "VALIDATION_ERROR")));

                Assert.False(resultado.Success);
                Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
                Assert.Equal("falló", resultado.ErrorMessage);
            }
            finally
            {
                await handle.DisposeAsync();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9010"));
        }

        [Fact]
        public async Task EjecutarAsync_CuandoOperacionLanza_PropagaYLiberaLock()
        {
            var handle = await PlanLicenciaLock.AdquirirAsync(null, 9011);
            try
            {
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => handle.EjecutarAsync<int>(
                        () => Task.FromException<OperationResult<int>>(new InvalidOperationException("boom"))));
            }
            finally
            {
                await handle.DisposeAsync();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9011"));
        }

        [Theory]
        [InlineData(null, 5000)]
        [InlineData(5000, 5000)]
        [InlineData(6000, 6000)]
        [InlineData(10000, 10000)]
        [InlineData(100, 5000)]
        [InlineData(99999, 10000)]
        public void ConfigurarTimeoutMs_RespetaRangoYDefault(int? valor, int esperado)
        {
            try
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(valor);

                Assert.Equal(esperado, PlanLicenciaLock.TimeoutAppLockMs);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }

        [Fact]
        public async Task AdquirirRecursoAsync_UsaTimeoutConfiguradoYPermiteOverride()
        {
            try
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(7000);
                await using var handle = await PlanLicenciaLock.AdquirirRecursoAsync(
                    null, "plan-licencia:9020");
                Assert.Equal(7000, handle.TimeoutMilisegundos);

                await using var overrideHandle = await PlanLicenciaLock.AdquirirRecursoAsync(
                    null, "plan-licencia:9021", timeoutMilisegundos: 6000);
                Assert.Equal(6000, overrideHandle.TimeoutMilisegundos);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }

        [Fact]
        public void AddApplicationServices_SinConfiguracion_UsaTimeoutDefault()
        {
            try
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(9000);
                var services = new ServiceCollection();

                services.AddApplicationServices();

                Assert.Equal(5000, PlanLicenciaLock.TimeoutAppLockMs);
                Assert.NotEmpty(services);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("abc")]
        [InlineData("0")]
        public void AddApplicationServices_ConTimeoutInvalido_UsaTimeoutDefault(string? valor)
        {
            try
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PlanLicencia:LockTimeoutMs"] = valor
                    })
                    .Build();
                var services = new ServiceCollection();

                services.AddApplicationServices(configuration);

                Assert.Equal(5000, PlanLicenciaLock.TimeoutAppLockMs);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }

        [Fact]
        public async Task AdquirirRecursoAsync_TimeoutSemaforo_DevuelveHandleNoAdquiridoYLiberaReferencias()
        {
            var primero = await PlanLicenciaLock.AdquirirRecursoAsync(null, "plan-licencia:9030");
            try
            {
                var segundo = await PlanLicenciaLock.AdquirirRecursoAsync(
                    null, "plan-licencia:9030", timeoutMilisegundos: 50);
                var ejecutada = false;

                var resultado = await segundo.EjecutarAsync(() =>
                {
                    ejecutada = true;
                    return Task.FromResult(OperationResult<int>.SuccessResult(1));
                });

                Assert.False(resultado.Success);
                Assert.Equal(PlanLicenciaLock.CodigoConcurrencia, resultado.ErrorCode);
                Assert.Equal(PlanLicenciaLock.MensajeConcurrencia, resultado.ErrorMessage);
                Assert.False(ejecutada);
                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9030"));

                segundo.Dispose();
                segundo.Dispose();
                await segundo.DisposeAsync();
                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9030"));
            }
            finally
            {
                primero.Dispose();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9030"));
            await using (var tercero = await PlanLicenciaLock.AdquirirRecursoAsync(
                             null, "plan-licencia:9030", timeoutMilisegundos: 100))
            {
                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9030"));
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso("plan-licencia:9030"));
        }

        [Fact]
        public async Task AdquirirRecursoAsync_TimeoutNoPositivo_UsaTimeoutConfigurado()
        {
            try
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(6000);
                await using var handle = await PlanLicenciaLock.AdquirirRecursoAsync(
                    null, "plan-licencia:9031", timeoutMilisegundos: 0);

                Assert.Equal(6000, handle.TimeoutMilisegundos);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }

        [Fact]
        public void AddApplicationServices_ConTimeoutValido_ConfiguraTimeout()
        {
            try
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PlanLicencia:LockTimeoutMs"] = "6500"
                    })
                    .Build();
                var services = new ServiceCollection();

                services.AddApplicationServices(configuration);

                Assert.Equal(6500, PlanLicenciaLock.TimeoutAppLockMs);
                Assert.NotEmpty(services);
            }
            finally
            {
                PlanLicenciaLock.ConfigurarTimeoutMs(null);
            }
        }
    }
}
