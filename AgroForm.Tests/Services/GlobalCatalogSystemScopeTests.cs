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
    /// Monedas y TiposActividad son tablas globales sin RLS: las escrituras
    /// SuperAdmin deben usar el scope de sistema (login de sistema) y el rol
    /// de aplicación queda sólo con SELECT.
    /// </summary>
    public class GlobalCatalogSystemScopeTests : ServiceTestBase
    {
        private MonedaService CrearMonedaService(bool superAdmin, RecordingUnitOfWork unitOfWork)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            userContext.SetupGet(u => u.UserName).Returns("tester");

            return new MonedaService(
                unitOfWork,
                NullLogger<ServiceBase<Moneda>>.Instance,
                userContext.Object,
                TenantAccessor);
        }

        private TipoActividadService CrearTipoActividadService(bool superAdmin, RecordingUnitOfWork unitOfWork)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            userContext.SetupGet(u => u.UserName).Returns("tester");

            return new TipoActividadService(
                unitOfWork,
                NullLogger<ServiceBase<TipoActividad>>.Instance,
                userContext.Object,
                TenantAccessor);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task MonedaService_TodasLasEscrituras_UsanSystemScopeSoloSuperAdmin(bool superAdmin)
        {
            var recording = new RecordingUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = CrearMonedaService(superAdmin, recording);

            var creada = await service.CreateAsync(new Moneda { Nombre = "Peso", Codigo = "ARS", Simbolo = "$" });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id = creada.Data!.Id;

            Assert.True((await service.UpdateAsync(new Moneda
            {
                Id = id,
                Nombre = "Peso actualizado",
                Codigo = "ARS",
                Simbolo = "$"
            })).Success);

            var rango = await service.CreateRangeAsync(new List<Moneda>
            {
                new() { Nombre = "Dólar", Codigo = "USD", Simbolo = "US$" },
                new() { Nombre = "Euro", Codigo = "EUR", Simbolo = "€" }
            });
            Assert.True(rango.Success, rango.ErrorMessage);
            var ids = rango.Data!.Select(m => m.Id).ToList();

            Assert.True((await service.UpdateRangeAsync(new List<Moneda>
            {
                new() { Id = ids[0], Nombre = "Dólar actualizado", Codigo = "USD", Simbolo = "US$" }
            })).Success);
            Assert.True((await service.DeleteAsync(id)).Success);
            Assert.True((await service.DeleteRangeAsync(new List<int> { ids[1] })).Success);

            Assert.True(recording.ScopeEsSistemaAlGuardar.Count >= 6);
            Assert.All(recording.ScopeEsSistemaAlGuardar, flag => Assert.Equal(superAdmin, flag));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task TipoActividadService_TodasLasEscrituras_UsanSystemScopeSoloSuperAdmin(bool superAdmin)
        {
            var recording = new RecordingUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = CrearTipoActividadService(superAdmin, recording);

            var creada = await service.CreateAsync(new TipoActividad
            {
                Nombre = "Siembra",
                Icono = "seed",
                ColorIcono = "#0f0"
            });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id = creada.Data!.Id;

            Assert.True((await service.UpdateAsync(new TipoActividad
            {
                Id = id,
                Nombre = "Siembra directa",
                Icono = "seed",
                ColorIcono = "#0f0"
            })).Success);

            var rango = await service.CreateRangeAsync(new List<TipoActividad>
            {
                new() { Nombre = "Cosecha", Icono = "harvest", ColorIcono = "#f90" },
                new() { Nombre = "Riego", Icono = "water", ColorIcono = "#09f" }
            });
            Assert.True(rango.Success, rango.ErrorMessage);
            var ids = rango.Data!.Select(t => t.Id).ToList();

            Assert.True((await service.UpdateRangeAsync(new List<TipoActividad>
            {
                new() { Id = ids[0], Nombre = "Cosecha actualizada", Icono = "harvest", ColorIcono = "#f90" }
            })).Success);
            Assert.True((await service.DeleteAsync(id)).Success);
            Assert.True((await service.DeleteRangeAsync(new List<int> { ids[1] })).Success);

            Assert.True(recording.ScopeEsSistemaAlGuardar.Count >= 6);
            Assert.All(recording.ScopeEsSistemaAlGuardar, flag => Assert.Equal(superAdmin, flag));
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

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public async Task<int> SaveAsync()
            {
                ScopeEsSistemaAlGuardar.Add(_accessor.Current?.EsScopeSistema == true);
                return await _inner.SaveAsync();
            }
        }
    }
}
