using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Tests.Services
{
    public class GenericRepositoryCoberturaExtraTests : ServiceTestBase
    {
        private async Task SembrarCamposBaseAsync()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Uno", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Dos", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 3, Nombre = "Ajeno", IdLicencia = 2 });
        }

        [Fact]
        public void Constructor_ContextoNulo_LanzaArgumentNullException()
        {
            var ex = Assert.Throws<ArgumentNullException>(() => new GenericRepository<Campo>(null!));

            Assert.Equal("context", ex.ParamName);
        }

        [Fact]
        public async Task GetAsync_Filtro_DevuelveEntidadPropiaSinTrackingYNullParaOtraLicencia()
        {
            await SembrarCamposBaseAsync();
            var repo = new GenericRepository<Campo>(DbContext);

            var propio = await repo.GetAsync(c => c.Nombre == "Uno");
            var ajeno = await repo.GetAsync(c => c.Nombre == "Ajeno");

            Assert.NotNull(propio);
            Assert.Equal(1, propio!.Id);
            Assert.Equal(EntityState.Detached, DbContext.Entry(propio).State);
            Assert.Null(ajeno);
        }

        [Fact]
        public async Task GetAllAsync_SinFiltroYConFiltro_RespetaLicenciaYDevuelveSinTracking()
        {
            await SembrarCamposBaseAsync();
            var repo = new GenericRepository<Campo>(DbContext);

            var todos = await repo.GetAllAsync();
            var filtrados = await repo.GetAllAsync(c => c.Nombre == "Dos");

            Assert.Equal(2, todos.Count);
            Assert.All(todos, c => Assert.Equal(1, c.IdLicencia));
            Assert.All(todos, c => Assert.Equal(EntityState.Detached, DbContext.Entry(c).State));
            var unico = Assert.Single(filtrados);
            Assert.Equal(2, unico.Id);
        }

        [Fact]
        public async Task Query_AplicaFiltroDeTenant()
        {
            await SembrarCamposBaseAsync();
            var repo = new GenericRepository<Campo>(DbContext);

            var visibles = await repo.Query().Select(c => c.Nombre).ToListAsync();

            Assert.Equal(new[] { "Dos", "Uno" }, visibles.OrderBy(n => n).ToArray());
        }

        [Fact]
        public async Task AddAsyncYAddRangeAsync_AsignanLicenciaYAuditoriaAlGuardar()
        {
            var repo = new GenericRepository<Campo>(DbContext);
            var primero = new Campo { Nombre = "Nuevo", IdLicencia = null };
            var segundo = new Campo { Nombre = "Rango", IdLicencia = null };
            var tercero = new Campo { Nombre = "Rango 2", IdLicencia = null };

            await repo.AddAsync(primero);
            await repo.AddRangeAsync(new[] { segundo, tercero });
            await DbContext.SaveChangesAsync();

            Assert.True(primero.Id > 0);
            Assert.Equal(1, primero.IdLicencia);
            Assert.Equal("testuser", primero.RegistrationUser);
            Assert.NotNull(primero.RegistrationDate);
            Assert.All(new[] { primero, segundo, tercero }, c => Assert.Equal(1, c.IdLicencia));
        }

        [Fact]
        public async Task GetByIdAsyncYDeleteByIdAsync_RespetaLicenciaYEliminaPropio()
        {
            await SembrarCamposBaseAsync();
            var repo = new GenericRepository<Campo>(DbContext);

            var propio = await repo.GetByIdAsync(1);
            var ajeno = await repo.GetByIdAsync(3);

            Assert.NotNull(propio);
            Assert.Null(ajeno);
            Assert.False(await repo.DeleteByIdAsync(99));
            Assert.True(await repo.DeleteByIdAsync(1));
            await DbContext.SaveChangesAsync();

            using (TenantAccessor.BeginSystemScope("verificar borrado"))
            {
                var ids = await DbContext.Campos.AsNoTracking().Select(c => c.Id).ToListAsync();
                Assert.DoesNotContain(1, ids);
                Assert.Contains(2, ids);
                Assert.Contains(3, ids);
            }
        }

        [Fact]
        public async Task UpdateAsync_EntidadRastreada_ActualizaYGuarda()
        {
            await AddTestDataAsync(new Campo { Id = 10, Nombre = "Original", IdLicencia = 1 });
            var repo = new GenericRepository<Campo>(DbContext);
            var rastreada = await DbContext.Campos.SingleAsync(c => c.Id == 10);

            rastreada.Nombre = "Actualizado";
            var actualizado = await repo.UpdateAsync(rastreada);
            await DbContext.SaveChangesAsync();

            Assert.True(actualizado);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 10);
            Assert.Equal("Actualizado", persistido.Nombre);
        }

        [Fact]
        public async Task UpdateRangeAsync_DetachedConLicenciaManipulada_ConservaLaLicenciaReal()
        {
            await AddTestDataAsync(new Campo { Id = 11, Nombre = "Original", IdLicencia = 1 });
            var repo = new GenericRepository<Campo>(DbContext);
            var payload = new Campo { Id = 11, Nombre = "Editado", IdLicencia = 2 };

            var actualizado = await repo.UpdateRangeAsync(new[] { payload });
            await DbContext.SaveChangesAsync();

            Assert.True(actualizado);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 11);
            Assert.Equal("Editado", persistido.Nombre);
            Assert.Equal(1, persistido.IdLicencia);
        }

        [Fact]
        public async Task UpdateAsync_EntidadGlobalSinPropiedadLicencia_Actualiza()
        {
            await AddTestDataAsync(new TipoActividad
            {
                Id = 100,
                Nombre = "Original",
                Icono = "a",
                ColorIcono = "#000"
            });
            var repo = new GenericRepository<TipoActividad>(DbContext);
            var payload = new TipoActividad
            {
                Id = 100,
                Nombre = "Editado",
                Icono = "b",
                ColorIcono = "#fff"
            };

            var actualizado = await repo.UpdateAsync(payload);
            await DbContext.SaveChangesAsync();

            Assert.True(actualizado);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.TiposActividad.AsNoTracking().SingleAsync(t => t.Id == 100);
            Assert.Equal("Editado", persistido.Nombre);
        }

        [Fact]
        public async Task DeleteAsync_DetachedSinInstanciaRastreada_AdjuntaYElimina()
        {
            await AddTestDataAsync(new Campo { Id = 12, Nombre = "Original", IdLicencia = 1 });
            var repo = new GenericRepository<Campo>(DbContext);
            var payload = new Campo { Id = 12, Nombre = "Otro", IdLicencia = 2 };

            var eliminado = await repo.DeleteAsync(payload);
            await DbContext.SaveChangesAsync();

            Assert.True(eliminado);
            using (TenantAccessor.BeginSystemScope("verificar borrado detached"))
            {
                Assert.False(await DbContext.Campos.AsNoTracking().AnyAsync(c => c.Id == 12));
            }
        }

        [Fact]
        public async Task DeleteAsync_DetachedConInstanciaRastreada_EliminaLaRastreada()
        {
            await AddTestDataAsync(new Campo { Id = 13, Nombre = "Original", IdLicencia = 1 });
            var repo = new GenericRepository<Campo>(DbContext);
            var rastreada = await DbContext.Campos.SingleAsync(c => c.Id == 13);
            var payload = new Campo { Id = 13, Nombre = "Otro", IdLicencia = 2 };

            var eliminado = await repo.DeleteAsync(payload);

            Assert.True(eliminado);
            Assert.Equal(EntityState.Deleted, DbContext.Entry(rastreada).State);
            await DbContext.SaveChangesAsync();
            using (TenantAccessor.BeginSystemScope("verificar borrado tracked"))
            {
                Assert.False(await DbContext.Campos.AsNoTracking().AnyAsync(c => c.Id == 13));
            }
        }

        [Fact]
        public async Task DeleteRangeAsync_EntidadesRastreadas_EliminaTodas()
        {
            await SembrarCamposBaseAsync();
            var repo = new GenericRepository<Campo>(DbContext);
            var propios = await DbContext.Campos.Where(c => c.IdLicencia == 1).ToListAsync();

            var eliminados = await repo.DeleteRangeAsync(propios);
            await DbContext.SaveChangesAsync();

            Assert.True(eliminados);
            using (TenantAccessor.BeginSystemScope("verificar borrado rango"))
            {
                var restantes = await DbContext.Campos.AsNoTracking().Select(c => c.Id).ToListAsync();
                Assert.Equal(new[] { 3 }, restantes.ToArray());
            }
        }

        [Fact]
        public async Task GetAllAsync_ContextoDispuesto_LanzaObjectDisposedException()
        {
            var repo = new GenericRepository<Campo>(DbContext);
            DbContext.Dispose();

            await Assert.ThrowsAnyAsync<ObjectDisposedException>(() => repo.GetAllAsync());
        }
    }
}
