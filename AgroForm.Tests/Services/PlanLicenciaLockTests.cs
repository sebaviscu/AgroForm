using AgroForm.Business.Services;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PlanLicenciaLockTests
    {
        [Fact]
        public async Task AdquirirAsync_MismaLicencia_SerializaYLiberaReferencias()
        {
            var primero = await PlanLicenciaLock.AdquirirAsync(9001);
            var segundoTask = PlanLicenciaLock.AdquirirAsync(9001);

            Assert.False(segundoTask.IsCompleted);

            primero.Dispose();
            primero.Dispose(); // idempotente

            var segundo = await segundoTask;
            segundo.Dispose();

            // Luego de liberar todo, la licencia se puede volver a adquirir.
            var tercero = await PlanLicenciaLock.AdquirirAsync(9001);
            tercero.Dispose();
        }

        [Fact]
        public async Task AdquirirAsync_LicenciasDistintas_NoSeBloquean()
        {
            var primero = await PlanLicenciaLock.AdquirirAsync(9002);
            var segundo = await PlanLicenciaLock.AdquirirAsync(9003);

            primero.Dispose();
            segundo.Dispose();
        }
    }
}
