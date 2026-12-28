using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CicloCultivoServiceCoberturaTests : ServiceTestBase
    {
        private readonly ICicloCultivoService _service;

        public CicloCultivoServiceCoberturaTests()
        {
            _service = GetService<ICicloCultivoService>();
        }

        private static IUserContext CrearUsuarioAdministrador(int? idCampaña = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = 1,
                IdCampaña = idCampaña,
                IdRol = Roles.Administrador,
                UserName = "testuser",
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(1);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampaña);
            mock.SetupGet(x => x.IdUsuario).Returns(1);
            mock.SetupGet(x => x.UserName).Returns("testuser");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(false);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private CicloCultivoService CrearServicio(IUserContext user)
            => new(GetService<IUnitOfWork>(), NullLogger<CicloCultivoService>.Instance, user);

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña 2",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                SuperficieHectareas = 10,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Maíz",
                Activo = true,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
        }

        private static CicloCultivo CrearCiclo(int id, int idLote = 1, int idCultivo = 1, int idCampania = 1,
            int idLicencia = 1, EpocaSiembra epoca = EpocaSiembra.primera, DateTime? fechaFin = null, string? registrationUser = "testuser")
            => new()
            {
                Id = id,
                IdLote = idLote,
                IdCultivo = idCultivo,
                IdCampania = idCampania,
                IdLicencia = idLicencia,
                Epoca = epoca,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                FechaFin = fechaFin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = registrationUser ?? "testuser"
            };

        [Fact]
        public async Task CreateAsync_LoteInexistente_DevuelveValidationErrorYNoPersiste()
        {
            var result = await _service.CreateAsync(new CicloCultivo
            {
                IdLote = 999,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("lote", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.CicloCultivos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_LoteDeOtraLicencia_DevuelveValidationError()
        {
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote ajeno",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await _service.CreateAsync(new CicloCultivo
            {
                IdLote = 2,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("lote", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.CicloCultivos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_CultivoInexistente_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarBaseAsync();

            var result = await _service.CreateAsync(new CicloCultivo
            {
                IdLote = 1,
                IdCultivo = 999,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cultivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.CicloCultivos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_CultivoDeOtraLicencia_DevuelveValidationError()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Cultivo ajeno",
                Activo = true,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await _service.CreateAsync(new CicloCultivo
            {
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cultivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.CicloCultivos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.CreateAsync(new CicloCultivo
            {
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_SinCampaniaActiva_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUsuarioAdministrador(idCampaña: null));

            var result = await service.CreateAsync(new CicloCultivo
            {
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("campaña", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.CicloCultivos.CountAsync());
        }

        [Fact]
        public async Task UpdateAsync_LoteInexistente_DevuelveValidationErrorYNoModifica()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1));

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 999,
                IdCultivo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.segunda
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("lote", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.CicloCultivos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EpocaSiembra.primera, guardado.Epoca);
            Assert.Equal(1, guardado.IdLote);
        }

        [Fact]
        public async Task UpdateAsync_LoteDeOtraLicencia_DevuelveValidationError()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1));
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote ajeno",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 2,
                IdCultivo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.segunda
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("lote", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task UpdateAsync_CultivoInexistente_DevuelveValidationErrorYNoModifica()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1));

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 999,
                IdLicencia = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.segunda
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cultivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.CicloCultivos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EpocaSiembra.primera, guardado.Epoca);
            Assert.Equal(1, guardado.IdCultivo);
        }

        [Fact]
        public async Task UpdateAsync_CultivoDeOtraLicencia_DevuelveValidationError()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1));
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Cultivo ajeno",
                Activo = true,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 2,
                IdLicencia = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.segunda
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("cultivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task UpdateAsync_CicloHistorico_NoMueveCampaniaNiLicencia()
        {
            await SembrarBaseAsync();
            var fechaInicio = new DateTime(2026, 1, 10, 8, 0, 0);
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 2,
                IdLicencia = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = fechaInicio,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "usuario_original"
            });

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdLicencia = 99,
                IdCampania = 1,
                Epoca = EpocaSiembra.segunda,
                FechaInicio = fechaInicio,
                RegistrationUser = "atacante"
            });

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.CicloCultivos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(2, guardado.IdCampania);
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal("usuario_original", guardado.RegistrationUser);
            Assert.Equal(EpocaSiembra.segunda, guardado.Epoca);
        }

        [Fact]
        public async Task CerrarCicloAsync_CicloDeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCiclo(1, idLicencia: 2, fechaFin: null));

            var result = await _service.CerrarCicloAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardado = await DbContext.CicloCultivos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Null(guardado.FechaFin);
        }

        [Fact]
        public async Task CerrarCicloAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.CerrarCicloAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerCicloActivoAsync_ExcluyeOtraLicenciaYOtraCampania()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1, idCampania: 1, idLicencia: 2, fechaFin: null));
            await AddTestDataAsync(CrearCiclo(2, idCampania: 2, idLicencia: 1, fechaFin: null));
            await AddTestDataAsync(CrearCiclo(3, idCampania: 1, idLicencia: 1, fechaFin: null));

            var result = await _service.ObtenerCicloActivoAsync(1);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(3, result.Data!.Id);
        }

        [Fact]
        public async Task ObtenerCicloActivoAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ObtenerCicloActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerCiclosPorLoteAsync_SoloDevuelveDeLaCampaniaYLicenciaActuales()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1, idCampania: 1, idLicencia: 1));
            await AddTestDataAsync(CrearCiclo(2, idCampania: 2, idLicencia: 1));
            await AddTestDataAsync(CrearCiclo(3, idCampania: 1, idLicencia: 2));

            var result = await _service.ObtenerCiclosPorLoteAsync(1);

            Assert.True(result.Success);
            var ciclo = Assert.Single(result.Data!);
            Assert.Equal(1, ciclo.Id);
        }

        [Fact]
        public async Task ObtenerCiclosPorLoteAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ObtenerCiclosPorLoteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_SoloDevuelveDeLaCampaniaYLicenciaActuales()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCiclo(1, idCampania: 1, idLicencia: 1));
            await AddTestDataAsync(CrearCiclo(2, idCampania: 2, idLicencia: 1));
            await AddTestDataAsync(CrearCiclo(3, idCampania: 1, idLicencia: 2));

            var result = await _service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            var ciclo = Assert.Single(result.Data!);
            Assert.Equal(1, ciclo.Id);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllByCamapniaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetByIdWithDetailsAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.UpdateAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Contains("ciclo de cultivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteAsync_CicloDeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCiclo(1, idLicencia: 2));

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal(1, await DbContext.CicloCultivos.IgnoreQueryFilters().CountAsync(c => c.Id == 1));
        }
    }
}
