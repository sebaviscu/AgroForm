using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Las escrituras de Licencias (tabla global) deben usar el login de
    /// sistema sólo cuando las invoca un SuperAdmin; los overrides de
    /// LicenciaService abren el scope explícito correspondiente.
    /// </summary>
    public class LicenciaServiceSystemScopeTests : ServiceTestBase
    {
        private LicenciaService CrearServicio(bool superAdmin, RecordingUnitOfWork unitOfWork)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            userContext.SetupGet(u => u.UserName).Returns("tester");

            return new LicenciaService(
                unitOfWork,
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext.Object,
                TenantAccessor);
        }

        private async Task<List<bool>> EjecutarTodasLasEscriturasAsync(bool superAdmin)
        {
            var recording = new RecordingUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = CrearServicio(superAdmin, recording);

            var creada = await service.CreateAsync(new Licencia { RazonSocial = "L1", Activo = true });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id1 = creada.Data!.Id;

            var actualizada = await service.UpdateAsync(new Licencia
            {
                Id = id1,
                RazonSocial = "L1 actualizada",
                Activo = true
            });
            Assert.True(actualizada.Success, actualizada.ErrorMessage);

            var rango = await service.CreateRangeAsync(new List<Licencia>
            {
                new() { RazonSocial = "L2", Activo = true },
                new() { RazonSocial = "L3", Activo = true }
            });
            Assert.True(rango.Success, rango.ErrorMessage);
            var idsRango = rango.Data!.Select(l => l.Id).ToList();

            var rangoActualizado = await service.UpdateRangeAsync(new List<Licencia>
            {
                new() { Id = idsRango[0], RazonSocial = "L2 actualizada", Activo = true }
            });
            Assert.True(rangoActualizado.Success, rangoActualizado.ErrorMessage);

            var eliminada = await service.DeleteAsync(id1);
            Assert.True(eliminada.Success, eliminada.ErrorMessage);

            var rangoEliminado = await service.DeleteRangeAsync(new List<int> { idsRango[1] });
            Assert.True(rangoEliminado.Success, rangoEliminado.ErrorMessage);

            return recording.ScopeEsSistemaAlGuardar;
        }

        [Fact]
        public async Task SuperAdmin_EscriturasDeLicencia_SeGuardanEnSystemScope()
        {
            var flags = await EjecutarTodasLasEscriturasAsync(superAdmin: true);

            Assert.True(flags.Count >= 6);
            Assert.All(flags, flag => Assert.True(flag));
        }

        [Fact]
        public async Task NoSuperAdmin_EscriturasDeLicencia_NoAbrenSystemScope()
        {
            var flags = await EjecutarTodasLasEscriturasAsync(superAdmin: false);

            Assert.True(flags.Count >= 6);
            Assert.All(flags, flag => Assert.False(flag));
        }

        private sealed class RecordingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly ITenantScopeAccessor _accessor;

            public RecordingUnitOfWork(IUnitOfWork inner, ITenantScopeAccessor accessor)
            {
                _inner = inner;
                _accessor = accessor;
            }

            public List<bool> ScopeEsSistemaAlGuardar { get; } = new();

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
                => _inner.Repository<T>();

            public async Task<int> SaveAsync()
            {
                ScopeEsSistemaAlGuardar.Add(_accessor.Current?.EsScopeSistema == true);
                return await _inner.SaveAsync();
            }
        }
    }
}
