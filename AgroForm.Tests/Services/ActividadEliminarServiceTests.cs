using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ActividadEliminarServiceTests : ServiceTestBase
    {
        private readonly IActividadService _service;

        public ActividadEliminarServiceTests()
        {
            _service = GetService<IActividadService>();
        }

        private async Task SembrarSiembraAsync(int id = 1, int idLicencia = 1)
        {
            await AddTestDataAsync(new Siembra
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
        }

        [Fact]
        public async Task EliminarActividadAsync_TipoNoSoportado_DevuelveValidationError()
        {
            var result = await _service.EliminarActividadAsync(1, (TipoActividadEnum)999);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData(TipoActividadEnum.AnalisisSuelo, null)]
        [InlineData(TipoActividadEnum.Siembra, TiposAdjuntoOperacion.Siembra)]
        [InlineData(TipoActividadEnum.Pulverizacion, TiposAdjuntoOperacion.Pulverizacion)]
        [InlineData(TipoActividadEnum.Fertilizado, TiposAdjuntoOperacion.Fertilizacion)]
        [InlineData(TipoActividadEnum.Riego, null)]
        [InlineData(TipoActividadEnum.Monitoreo, null)]
        [InlineData(TipoActividadEnum.Cosecha, TiposAdjuntoOperacion.Cosecha)]
        [InlineData(TipoActividadEnum.OtrasLabores, null)]
        [InlineData(TipoActividadEnum.Acopio, null)]
        public void TiposAdjuntoOperacion_DesdeTipoActividad_MapeaTiposSoportados(
            TipoActividadEnum tipoActividad,
            string? esperado)
        {
            Assert.Equal(esperado, TiposAdjuntoOperacion.DesdeTipoActividad(tipoActividad));
        }

        [Fact]
        public async Task EliminarActividadAsync_ConAdjunto_EliminaAdjuntoPropioYRespetaLicenciaYTipo()
        {
            await SembrarSiembraAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 10,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 1,
                NombreArchivo = "propia.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF }
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 11,
                IdLicencia = 2,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 1,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF }
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 12,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Gasto,
                IdEntidad = 1,
                NombreArchivo = "otro-tipo.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF }
            });

            var result = await _service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.True(result.Success, result.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("verificar adjuntos tras eliminar labor"))
            {
                var ids = await DbContext.AdjuntosOperacion.Select(a => a.Id).ToListAsync();
                Assert.DoesNotContain(10, ids);
                Assert.Contains(11, ids);
                Assert.Contains(12, ids);
            }
        }

        [Fact]
        public async Task EliminarActividadAsync_SiReversionFalla_NoEliminaAdjunto()
        {
            await SembrarSiembraAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 10,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 1,
                NombreArchivo = "propia.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF }
            });
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RevertirConsumoLaborAsync(1, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("No reversible", "VALIDATION_ERROR"));
            var service = new ActividadService(
                Mock.Of<ILogger<ActividadService>>(),
                GetService<IUserContext>(),
                GetService<IUnitOfWork>(),
                DbContext,
                stockMock.Object);

            var result = await service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal(1, await DbContext.AdjuntosOperacion.CountAsync(a => a.Id == 10));
        }

        [Fact]
        public async Task EliminarActividadAsync_TipoSinAdjunto_EliminaLabor()
        {
            await AddTestDataAsync(new OtraLabor
            {
                Id = 5,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.OtrasLabores,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.EliminarActividadAsync(5, TipoActividadEnum.OtrasLabores);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0, await DbContext.OtrasLabores.CountAsync());
        }

        [Fact]
        public async Task EliminarActividadAsync_NoExiste_DevuelveNotFound()
        {
            var result = await _service.EliminarActividadAsync(999, TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task EliminarActividadAsync_DeOtraLicencia_DevuelveNotFoundYNoElimina()
        {
            await SembrarSiembraAsync(1, idLicencia: 2);

            var result = await _service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar labor ajena"))
            {
                Assert.Equal(1, await DbContext.Siembras.CountAsync());
            }
        }

        [Fact]
        public async Task EliminarActividadAsync_Existe_SinConsumo_EliminaYDevuelveSuccess()
        {
            await SembrarSiembraAsync();

            var result = await _service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.Siembras.CountAsync());
        }

        [Fact]
        public async Task EliminarActividadAsync_SiReversionFalla_DevuelveErrorYNoElimina()
        {
            await SembrarSiembraAsync();
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RevertirConsumoLaborAsync(1, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("No reversible", "VALIDATION_ERROR"));
            var service = new ActividadService(
                Mock.Of<ILogger<ActividadService>>(),
                GetService<IUserContext>(),
                GetService<IUnitOfWork>(),
                DbContext,
                stockMock.Object);

            var result = await service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("No reversible", result.ErrorMessage);
            stockMock.Verify(s => s.RevertirConsumoLaborAsync(1, (int)TipoActividadEnum.Siembra), Times.Once);
            Assert.Equal(1, await DbContext.Siembras.CountAsync());
        }

        [Fact]
        public async Task EliminarActividadAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = GetService<IActividadService>();
            DbContext.Dispose();

            var result = await service.EliminarActividadAsync(1, TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
