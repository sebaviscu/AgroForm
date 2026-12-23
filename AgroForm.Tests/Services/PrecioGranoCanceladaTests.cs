using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PrecioGranoCanceladaTests : ServiceTestBase
    {
        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 5,
                Nombre = "Campaña cancelada",
                EstadosCampania = EstadosCamapaña.Cancelada,
                FechaInicio = TimeHelper.GetArgentinaTime().AddYears(-1),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private PrecioGrano CrearPrecio(int id = 0, int idCampania = 5, int idCultivo = 1) => new()
        {
            Id = id,
            IdCampania = idCampania,
            IdCultivo = idCultivo,
            IdMoneda = (int)Monedas.Peso,
            PrecioTonelada = 250000m,
            PrecioToneladaARS = 250000m,
            PrecioToneladaUSD = 250m,
            FechaVigencia = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
            IdLicencia = 1,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = TestUserAuth.UserName
        };

        private PrecioGranoService CrearServicioConCampaniaActiva(int idCampania)
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns(idCampania);
            user.SetupGet(u => u.IdLicencia).Returns(1);
            user.SetupGet(u => u.IsSuperAdmin).Returns(false);

            return new PrecioGranoService(
                GetService<AgroForm.Data.DBContext.IUnitOfWork>(),
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                user.Object);
        }

        [Fact]
        public async Task CreateAsync_EnCampaniaCancelada_DebeRechazar()
        {
            await SembrarBaseAsync();
            var service = CrearServicioConCampaniaActiva(5);

            var result = await service.CreateAsync(CrearPrecio());

            Assert.False(result.Success);
            Assert.Contains("cancelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DbContext.PreciosGrano);
        }

        [Fact]
        public async Task ValidateAsync_EnCampaniaCancelada_DebeRechazar()
        {
            await SembrarBaseAsync();
            var service = CrearServicioConCampaniaActiva(1);

            var result = await service.ValidateAsync(CrearPrecio());

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cancelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task UpdateAsync_EnCampaniaCancelada_DebeRechazar()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecio(id: 10));
            var service = CrearServicioConCampaniaActiva(1);
            var editado = CrearPrecio(id: 10);
            editado.PrecioTonelada = 300000m;
            editado.PrecioToneladaARS = 300000m;
            editado.PrecioToneladaUSD = 300m;

            var result = await service.UpdateAsync(editado);

            Assert.False(result.Success);
            Assert.Contains("cancelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.PreciosGrano.AsNoTracking().SingleAsync(p => p.Id == 10);
            Assert.Equal(250000m, fila.PrecioTonelada);
        }

        [Fact]
        public async Task DeleteAsync_EnCampaniaCancelada_DebeRechazar()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecio(id: 10));
            var service = CrearServicioConCampaniaActiva(1);

            var result = await service.DeleteAsync(10);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cancelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.True(await DbContext.PreciosGrano.AsNoTracking().AnyAsync(p => p.Id == 10));
        }
    }
}
