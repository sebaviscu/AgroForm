using AgroForm.Business.Services;
using AgroForm.Data.DBContext;

namespace AgroForm.Tests.Services
{
    public class PlanLicenciaLockCoberturaExtraTests : ServiceTestBase
    {
        [Fact]
        public async Task AdquirirRecursoAsync_MientrasEspera_MantieneDosReferenciasHastaLiberar()
        {
            const string recurso = "plan-licencia:9601";

            var primero = await PlanLicenciaLock.AdquirirRecursoAsync(null, recurso);
            try
            {
                var segundoTask = PlanLicenciaLock.AdquirirRecursoAsync(null, recurso);

                Assert.False(segundoTask.IsCompleted);
                Assert.Equal(2, PlanLicenciaLock.ReferenciasRecurso(recurso));

                primero.Dispose();

                await using var segundo = await segundoTask.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso(recurso));
            }
            finally
            {
                primero.Dispose();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso(recurso));
        }

        [Fact]
        public async Task AdquirirRecursoAsync_CanceladoMientrasEspera_DevuelveCancelacionYLiberaSoloSuReferencia()
        {
            const string recurso = "plan-licencia:9602";

            var primero = await PlanLicenciaLock.AdquirirRecursoAsync(null, recurso);
            try
            {
                using var cts = new CancellationTokenSource();
                var esperaTask = PlanLicenciaLock.AdquirirRecursoAsync(
                    null,
                    recurso,
                    cts.Token,
                    timeoutMilisegundos: 5000);

                Assert.False(esperaTask.IsCompleted);
                Assert.Equal(2, PlanLicenciaLock.ReferenciasRecurso(recurso));

                cts.Cancel();

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => esperaTask.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso(recurso));
            }
            finally
            {
                primero.Dispose();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso(recurso));
        }

        [Fact]
        public async Task EjecutarAsync_ConInMemoryYOperacionQueLanza_PropagaExcepcionYLiberaRecurso()
        {
            const string recurso = "plan-licencia:9603";
            var unitOfWork = GetService<IUnitOfWork>();

            var handle = await PlanLicenciaLock.AdquirirRecursoAsync(unitOfWork, recurso);
            try
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    handle.EjecutarAsync<int>(
                        () => Task.FromException<OperationResult<int>>(
                            new InvalidOperationException("boom"))));

                Assert.Equal(1, PlanLicenciaLock.ReferenciasRecurso(recurso));
            }
            finally
            {
                await handle.DisposeAsync();
            }

            Assert.Equal(0, PlanLicenciaLock.ReferenciasRecurso(recurso));
        }
    }
}
