using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CampoServiceCoberturaTests : ServiceTestBase
    {
        private readonly ICampoService _campoService;

        public CampoServiceCoberturaTests()
        {
            _campoService = GetService<ICampoService>();
        }

        private static IUserContext CrearUsuarioAcotado()
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = 1,
                IdCampaña = 1,
                IdRol = Roles.Productor,
                IdClienteAsesor = 10,
                UserName = "productor",
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(1);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("productor");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(false);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private CampoService CrearCampoService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campo>>.Instance,
                user,
                new Mock<IPlanLicenciaService>().Object);

        private static Campo CrearCampo(int id, int idLicencia = 1, string nombre = "Campo") => new()
        {
            Id = id,
            Nombre = nombre,
            SuperficieHectareas = 100,
            IdLicencia = idLicencia,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private static Lote CrearLote(int id, int idCampo = 1, int idCampania = 1, int idLicencia = 1) => new()
        {
            Id = id,
            Nombre = $"Lote {id}",
            SuperficieHectareas = 10,
            IdCampo = idCampo,
            IdCampania = idCampania,
            IdLicencia = idLicencia,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        [Fact]
        public async Task OperacionesEscritura_UsuarioAcotado_DevuelvenForbidden()
        {
            await AddTestDataAsync(CrearCampo(1, nombre: "Original"));
            var service = CrearCampoService(CrearUsuarioAcotado());

            var create = await service.CreateAsync(new Campo { Nombre = "Nuevo" });
            var update = await service.UpdateAsync(new Campo { Id = 1, Nombre = "Hackeado" });
            var createRange = await service.CreateRangeAsync(new List<Campo> { new() { Nombre = "Rango" } });
            var updateRange = await service.UpdateRangeAsync(new List<Campo> { new() { Id = 1, Nombre = "Rango hackeado" } });
            var delete = await service.DeleteAsync(1);
            var deleteRange = await service.DeleteRangeAsync(new List<int> { 1 });

            Assert.False(create.Success);
            Assert.Equal("FORBIDDEN", create.ErrorCode);
            Assert.False(update.Success);
            Assert.Equal("FORBIDDEN", update.ErrorCode);
            Assert.False(createRange.Success);
            Assert.Equal("FORBIDDEN", createRange.ErrorCode);
            Assert.False(updateRange.Success);
            Assert.Equal("FORBIDDEN", updateRange.ErrorCode);
            Assert.False(delete.Success);
            Assert.Equal("FORBIDDEN", delete.ErrorCode);
            Assert.False(deleteRange.Success);
            Assert.Equal("FORBIDDEN", deleteRange.ErrorCode);

            var guardado = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Original", guardado.Nombre);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task DeleteRangeAsync_DebeEliminarSoloCamposDeLaLicenciaActual()
        {
            await AddTestDataAsync(CrearCampo(1, nombre: "Propio 1"));
            await AddTestDataAsync(CrearCampo(2, nombre: "Propio 2"));
            await AddTestDataAsync(CrearCampo(3, idLicencia: 2, nombre: "Ajeno"));

            var result = await _campoService.DeleteRangeAsync(new List<int> { 1, 3 });

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            Assert.Null(await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1));
            Assert.NotNull(await DbContext.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 2));
            Assert.NotNull(await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 3));
        }

        [Fact]
        public async Task DeleteRangeAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _campoService.DeleteRangeAsync(new List<int> { 1 });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_InexistenteYDeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCampo(1, idLicencia: 2, nombre: "Ajeno"));

            var deOtraLicencia = await _campoService.GetByIdWithDetailsAsync(1);
            var inexistente = await _campoService.GetByIdWithDetailsAsync(999);

            Assert.False(deOtraLicencia.Success);
            Assert.Equal("NOT_FOUND", deOtraLicencia.ErrorCode);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_SoloIncluyeLotesDeLaCampaniaActiva()
        {
            await AddTestDataAsync(CrearCampo(1));
            await AddTestDataAsync(CrearLote(1, idCampo: 1, idCampania: 1));
            await AddTestDataAsync(CrearLote(2, idCampo: 1, idCampania: 2));

            var result = await _campoService.GetByIdWithDetailsAsync(1);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            var lote = Assert.Single(result.Data.Lotes);
            Assert.Equal(1, lote.Id);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _campoService.GetByIdWithDetailsAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ExcluyeCamposSinLotesEnLaCampaniaActiva()
        {
            await AddTestDataAsync(CrearCampo(1, nombre: "Con lote actual"));
            await AddTestDataAsync(CrearCampo(2, nombre: "Solo lote de otra campaña"));
            await AddTestDataAsync(CrearCampo(3, idLicencia: 2, nombre: "Ajeno"));
            await AddTestDataAsync(CrearLote(1, idCampo: 1, idCampania: 1));
            await AddTestDataAsync(CrearLote(2, idCampo: 2, idCampania: 2));
            await AddTestDataAsync(CrearLote(3, idCampo: 3, idCampania: 1, idLicencia: 2));

            var result = await _campoService.GetAllWithDetailsAsync();

            Assert.True(result.Success);
            var campo = Assert.Single(result.Data!);
            Assert.Equal(1, campo.Id);
            Assert.Single(campo.Lotes);
            Assert.Equal(1, campo.Lotes[0].Id);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _campoService.GetAllWithDetailsAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetHistorialByIdAsync_DeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCampo(1, idLicencia: 2, nombre: "Ajeno"));

            var result = await _campoService.GetHistorialByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetHistorialByIdAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _campoService.GetHistorialByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
