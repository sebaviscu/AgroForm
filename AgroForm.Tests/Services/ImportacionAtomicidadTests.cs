using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    [Collection("ImportacionServiceSerial")]
    public class ImportacionAtomicidadTests : ServiceTestBase
    {
        private async Task SeedCampaniaAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        [Fact]
        public async Task ConfirmarAsync_CancelacionEnFila_PropagaAlManejoExternoYLiberaLock()
        {
            await SeedCampaniaAsync();
            var campoMock = new Mock<ICampoService>();
            campoMock
                .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ThrowsAsync(new OperationCanceledException("cancelado"));
            var loteMock = new Mock<ILoteService>();
            var servicio = new ImportacionService(
                GetService<IUnitOfWork>(),
                campoMock.Object,
                loteMock.Object,
                GetService<IPlanLicenciaService>(),
                GetService<IUserContext>(),
                GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
            var csv = "Campo,Lote,Latitud,Longitud\nCampo Cancelado,Lote 1,-34,-58\n";

            var resultado = await servicio.ConfirmarAsync("a.csv", Encoding.UTF8.GetBytes(csv));

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            Assert.Equal("No se pudo importar el archivo.", resultado.ErrorMessage);
            loteMock.Verify(s => s.CreateAsync(It.IsAny<Lote>()), Times.Never);
            Assert.Equal(0, ImportacionService.ConfirmacionesActivas);
            Assert.Equal(0, ImportacionService.ReferenciasConfirmacion("1:1"));
        }
    }
}
