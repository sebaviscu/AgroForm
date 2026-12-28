using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class LoteServiceCoberturaTests : ServiceTestBase
    {
        private readonly ILoteService _loteService;

        public LoteServiceCoberturaTests()
        {
            _loteService = GetService<ILoteService>();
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

        private LoteService CrearLoteService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<LoteService>.Instance,
                user,
                new Mock<IPlanLicenciaService>().Object);

        private static Lote CrearLote(int id, int idCampo = 1, int idCampania = 1, int idLicencia = 1, string nombre = "Lote") => new()
        {
            Id = id,
            Nombre = nombre,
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
            await AddTestDataAsync(CrearLote(1, nombre: "Original"));
            var service = CrearLoteService(CrearUsuarioAcotado());

            var create = await service.CreateAsync(new Lote { Nombre = "Nuevo", IdCampo = 1 });
            var update = await service.UpdateAsync(new Lote { Id = 1, Nombre = "Hackeado", IdCampo = 1 });
            var createRange = await service.CreateRangeAsync(new List<Lote> { new() { Nombre = "Rango", IdCampo = 1 } });
            var updateRange = await service.UpdateRangeAsync(new List<Lote> { new() { Id = 1, Nombre = "Rango hackeado", IdCampo = 1 } });
            var delete = await service.DeleteAsync(1);
            var deleteRange = await service.DeleteRangeAsync(new List<int> { 1 });
            var createForCampania = await service.CreateRangeForCampaniaAsync(
                new List<Lote> { new() { Nombre = "Nuevo", IdCampo = 1 } }, 1);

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
            Assert.False(createForCampania.Success);
            Assert.Equal("FORBIDDEN", createForCampania.ErrorCode);

            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Original", guardado.Nombre);
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task DeleteRangeAsync_DebeEliminarSoloLotesDeLaLicenciaActual()
        {
            await AddTestDataAsync(CrearLote(1, nombre: "Propio 1"));
            await AddTestDataAsync(CrearLote(2, nombre: "Propio 2"));
            await AddTestDataAsync(CrearLote(3, idLicencia: 2, nombre: "Ajeno"));

            var result = await _loteService.DeleteRangeAsync(new List<int> { 1, 3 });

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            Assert.Null(await DbContext.Lotes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(l => l.Id == 1));
            Assert.NotNull(await DbContext.Lotes.AsNoTracking().FirstOrDefaultAsync(l => l.Id == 2));
            Assert.NotNull(await DbContext.Lotes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(l => l.Id == 3));
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _loteService.GetAllWithDetailsAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_FiltraPorCampaniaYLicenciaActual()
        {
            await AddTestDataAsync(CrearLote(1, idCampania: 1, idLicencia: 1));
            await AddTestDataAsync(CrearLote(2, idCampania: 2, idLicencia: 1));
            await AddTestDataAsync(CrearLote(3, idCampania: 1, idLicencia: 2));

            var result = await _loteService.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            var lote = Assert.Single(result.Data!);
            Assert.Equal(1, lote.Id);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_SinCampaniaActiva_DevuelveResultadoVacio()
        {
            await AddTestDataAsync(CrearLote(1, idCampania: 1, idLicencia: 1));
            var service = CrearLoteService(CrearUsuarioAdministrador(idCampaña: null));

            var result = await service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _loteService.GetAllByCamapniaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdCampoAsync_SoloDevuelveLotesDeLaLicenciaActual()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(CrearLote(1, idCampo: 1, idCampania: 1, idLicencia: 2));
            await AddTestDataAsync(CrearLote(2, idCampo: 1, idCampania: 1, idLicencia: 1));

            var result = await _loteService.GetByIdCampoAsync(1);

            Assert.True(result.Success);
            var lote = Assert.Single(result.Data!);
            Assert.Equal(2, lote.Id);
        }

        [Fact]
        public async Task GetByIds_ExcluyeLotesDeOtraLicenciaYDeOtraCampania()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(CrearLote(1, idCampania: 1, idLicencia: 1));
            await AddTestDataAsync(CrearLote(2, idCampania: 2, idLicencia: 1));
            await AddTestDataAsync(CrearLote(3, idCampania: 1, idLicencia: 2));

            var result = await _loteService.GetByIds(new List<int> { 1, 2, 3 });

            Assert.True(result.Success);
            var lote = Assert.Single(result.Data!);
            Assert.Equal(1, lote.Id);
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            var loteRepo = new Mock<IGenericRepository<Lote>>();
            var campaniaRepo = new Mock<IGenericRepository<Campania>>();
            campaniaRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Campania, bool>>>()))
                .ThrowsAsync(new InvalidOperationException("base caida"));
            var campoRepo = new Mock<IGenericRepository<Campo>>();

            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Lote>()).Returns(loteRepo.Object);
            unitOfWork.Setup(u => u.Repository<Campania>()).Returns(campaniaRepo.Object);
            unitOfWork.Setup(u => u.Repository<Campo>()).Returns(campoRepo.Object);

            var service = new LoteService(
                unitOfWork.Object,
                NullLogger<LoteService>.Instance,
                CrearUsuarioAdministrador(),
                new Mock<IPlanLicenciaService>().Object);

            var result = await service.CreateRangeForCampaniaAsync(
                new List<Lote> { new() { Nombre = "Lote", IdCampo = 1 } }, 2);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            loteRepo.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Lote>>()), Times.Never);
        }
    }
}
