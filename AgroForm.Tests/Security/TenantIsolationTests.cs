using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Verifica las cuatro capas de aislamiento multi-licencia:
    /// query filter de lectura, guard de escritura, scope de sistema explícito
    /// y clasificación de entidades.
    /// </summary>
    public class TenantIsolationTests : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly TenantScopeAccessor _accessor;

        public TenantIsolationTests()
        {
            _accessor = new TenantScopeAccessor();
            _context = CreateContext(_accessor, Guid.NewGuid().ToString());
            _context.Database.EnsureCreated();
        }

        private static AppDbContext CreateContext(ITenantScopeAccessor accessor, string databaseName)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName)
                .Options;

            var logger = Mock.Of<ILogger<AppDbContext>>();

            return new AppDbContext(options, logger, accessor);
        }

        private static ITenantScope Scope(int idLicencia) =>
            new TenantScope(idLicencia, idCampania: 1, idUsuario: 1, userName: "tester", esSuperAdmin: false);

        private async Task SeedAsSystemAsync(params object[] entities)
        {
            using (_accessor.BeginSystemScope("seed de test"))
            {
                _context.AddRange(entities);
                await _context.SaveChangesAsync();
            }

            _context.ChangeTracker.Clear();
        }

        // ============================================================
        // Lectura: query filters
        // ============================================================

        [Fact]
        public async Task EntidadEstricta_SoloDevuelveFilasDeLaLicenciaActiva()
        {
            await SeedAsSystemAsync(
                new Campo { Id = 1, Nombre = "Propio", IdLicencia = 1 },
                new Campo { Id = 2, Nombre = "Ajeno", IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var campos = await _context.Campos.ToListAsync();

                Assert.Single(campos);
                Assert.Equal(1, campos[0].Id);
            }
        }

        [Fact]
        public async Task EntidadEstricta_SinScopeActivo_NoDevuelveFilas()
        {
            await SeedAsSystemAsync(new Campo { Id = 1, Nombre = "Propio", IdLicencia = 1 });

            // Sin licencia activa el filtro es fail-closed.
            var campos = await _context.Campos.ToListAsync();

            Assert.Empty(campos);
        }

        [Fact]
        public async Task ScopeDeSistema_VeTodasLasLicencias()
        {
            await SeedAsSystemAsync(
                new Campo { Id = 1, Nombre = "Uno", IdLicencia = 1 },
                new Campo { Id = 2, Nombre = "Dos", IdLicencia = 2 });

            using (_accessor.BeginSystemScope("consulta de sistema"))
            {
                var campos = await _context.Campos.ToListAsync();
                Assert.Equal(2, campos.Count);
            }
        }

        [Fact]
        public async Task EntidadOpcional_IncluyeGlobalesYPropias_PeroNoAjenas()
        {
            await SeedAsSystemAsync(
                new Catalogo { Id = 1, Nombre = "Global", Tipo = EnumClass.TipoCatalogoEnum.Plaga },
                new Catalogo { Id = 2, Nombre = "Propio", Tipo = EnumClass.TipoCatalogoEnum.Plaga, IdLicencia = 1 },
                new Catalogo { Id = 3, Nombre = "Ajeno", Tipo = EnumClass.TipoCatalogoEnum.Plaga, IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var catalogos = await _context.Catalogos.ToListAsync();

                Assert.Equal(2, catalogos.Count);
                Assert.Contains(catalogos, c => c.Id == 1);
                Assert.Contains(catalogos, c => c.Id == 2);
                Assert.DoesNotContain(catalogos, c => c.Id == 3);
            }
        }

        [Fact]
        public async Task EntidadGlobal_NoSeFiltra()
        {
            await SeedAsSystemAsync(
                new Licencia { Id = 1, RazonSocial = "Uno" },
                new Licencia { Id = 2, RazonSocial = "Dos" });

            using (_accessor.BeginScope(Scope(1)))
            {
                var licencias = await _context.Licencias.ToListAsync();
                Assert.Equal(2, licencias.Count);
            }
        }

        // ============================================================
        // Escritura: write guard
        // ============================================================

        [Fact]
        public async Task WriteGuard_CompletaLicenciaEnAlta()
        {
            using (_accessor.BeginScope(Scope(1)))
            {
                _context.Campos.Add(new Campo { Id = 10, Nombre = "Nuevo" });
                await _context.SaveChangesAsync();
            }

            _context.ChangeTracker.Clear();

            var guardado = await _context.Campos.IgnoreQueryFilters().SingleAsync(c => c.Id == 10);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task WriteGuard_RechazaAltaDeOtraLicencia()
        {
            using (_accessor.BeginScope(Scope(1)))
            {
                _context.Campos.Add(new Campo { Id = 11, Nombre = "Ajeno", IdLicencia = 2 });

                await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
            }
        }

        [Fact]
        public async Task WriteGuard_RechazaModificacionDeOtraLicencia()
        {
            await SeedAsSystemAsync(new Campo { Id = 12, Nombre = "Ajeno", IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var ajeno = await _context.Campos.IgnoreQueryFilters().SingleAsync(c => c.Id == 12);
                ajeno.Nombre = "Modificado";

                await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
            }
        }

        [Fact]
        public async Task WriteGuard_RechazaBajaDeOtraLicencia()
        {
            await SeedAsSystemAsync(new Campo { Id = 13, Nombre = "Ajeno", IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var ajeno = await _context.Campos.IgnoreQueryFilters().SingleAsync(c => c.Id == 13);
                _context.Campos.Remove(ajeno);

                await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
            }
        }

        [Fact]
        public async Task WriteGuard_NoSeAplicaEnScopeDeSistema()
        {
            using (_accessor.BeginSystemScope("alta cross-tenant"))
            {
                _context.Campos.Add(new Campo { Id = 14, Nombre = "Otra licencia", IdLicencia = 2 });
                await _context.SaveChangesAsync();
            }

            _context.ChangeTracker.Clear();

            var guardado = await _context.Campos.IgnoreQueryFilters().SingleAsync(c => c.Id == 14);
            Assert.Equal(2, guardado.IdLicencia);
        }

        [Fact]
        public async Task WriteGuard_AsignaLaLicenciaPropiaACatalogoSinLicencia()
        {
            // Un usuario de licencia no puede crear registros globales.
            using (_accessor.BeginScope(Scope(1)))
            {
                _context.Catalogos.Add(new Catalogo
                {
                    Id = 15,
                    Nombre = "Nuevo catálogo",
                    Tipo = EnumClass.TipoCatalogoEnum.Plaga
                });
                await _context.SaveChangesAsync();
            }

            _context.ChangeTracker.Clear();

            var guardado = await _context.Catalogos.IgnoreQueryFilters().SingleAsync(c => c.Id == 15);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task WriteGuard_RechazaModificarCatalogoGlobal()
        {
            await SeedAsSystemAsync(new Catalogo
            {
                Id = 16,
                Nombre = "Global",
                Tipo = EnumClass.TipoCatalogoEnum.Plaga
            });

            using (_accessor.BeginScope(Scope(1)))
            {
                var global = await _context.Catalogos.SingleAsync(c => c.Id == 16);
                global.Nombre = "Global modificado";

                await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
            }
        }

        [Fact]
        public async Task WriteGuard_RechazaEliminarCatalogoGlobal()
        {
            await SeedAsSystemAsync(new Catalogo
            {
                Id = 17,
                Nombre = "Global",
                Tipo = EnumClass.TipoCatalogoEnum.Plaga
            });

            using (_accessor.BeginScope(Scope(1)))
            {
                var global = await _context.Catalogos.SingleAsync(c => c.Id == 17);
                _context.Catalogos.Remove(global);

                await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
            }
        }

        // ============================================================
        // Repositorio: updates detached no pueden cruzar licencias
        // ============================================================

        [Fact]
        public async Task Repositorio_UpdateDetachedDeOtraLicencia_DevuelveFalse()
        {
            await SeedAsSystemAsync(new Campo { Id = 20, Nombre = "Ajeno", IdLicencia = 2 });

            var repo = new AgroForm.Data.Repository.GenericRepository<Campo>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                // Payload del cliente intentando hacerse pasar por la licencia 1.
                var payload = new Campo { Id = 20, Nombre = "Hackeado", IdLicencia = 1 };
                var actualizado = await repo.UpdateAsync(payload);

                Assert.False(actualizado);
            }
        }

        [Fact]
        public async Task Repositorio_UpdateDetachedConservaLaLicenciaReal()
        {
            await SeedAsSystemAsync(new Campo { Id = 21, Nombre = "Propio", IdLicencia = 1 });

            var repo = new AgroForm.Data.Repository.GenericRepository<Campo>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                var payload = new Campo { Id = 21, Nombre = "Editado", IdLicencia = 2 };
                var actualizado = await repo.UpdateAsync(payload);
                Assert.True(actualizado);

                await _context.SaveChangesAsync();
            }

            _context.ChangeTracker.Clear();

            var guardado = await _context.Campos.IgnoreQueryFilters().SingleAsync(c => c.Id == 21);
            Assert.Equal("Editado", guardado.Nombre);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task Repositorio_DeleteDetachedDeOtraLicencia_DevuelveFalse()
        {
            await SeedAsSystemAsync(new Campo { Id = 22, Nombre = "Ajeno", IdLicencia = 2 });

            var repo = new AgroForm.Data.Repository.GenericRepository<Campo>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                var payload = new Campo { Id = 22, IdLicencia = 1 };
                var eliminado = await repo.DeleteAsync(payload);

                Assert.False(eliminado);
            }
        }

        [Fact]
        public async Task Repositorio_UpdateRangeConUnaEntidadAjena_DevuelveFalse()
        {
            await SeedAsSystemAsync(
                new Campo { Id = 23, Nombre = "Propio", IdLicencia = 1 },
                new Campo { Id = 24, Nombre = "Ajeno", IdLicencia = 2 });

            var repo = new AgroForm.Data.Repository.GenericRepository<Campo>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                var actualizados = await repo.UpdateRangeAsync(new[]
                {
                    new Campo { Id = 23, Nombre = "Editado", IdLicencia = 1 },
                    new Campo { Id = 24, Nombre = "Hackeado", IdLicencia = 1 }
                });

                Assert.False(actualizados);
            }
        }

        [Fact]
        public async Task Repositorio_DeleteRangeConUnaEntidadAjena_DevuelveFalse()
        {
            await SeedAsSystemAsync(
                new Campo { Id = 25, Nombre = "Propio", IdLicencia = 1 },
                new Campo { Id = 26, Nombre = "Ajeno", IdLicencia = 2 });

            var repo = new AgroForm.Data.Repository.GenericRepository<Campo>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                var eliminados = await repo.DeleteRangeAsync(new[]
                {
                    new Campo { Id = 25, IdLicencia = 1 },
                    new Campo { Id = 26, IdLicencia = 1 }
                });

                Assert.False(eliminados);
            }
        }

        [Fact]
        public async Task Repositorio_GetByIdLong_RespetaElQueryFilter()
        {
            await SeedAsSystemAsync(new LogConsultaSatelital
            {
                Id = 70,
                IdLicencia = 2,
                TipoConsulta = "TILE",
                IndiceSolicitado = "NDVI"
            });

            var repo = new AgroForm.Data.Repository.GenericRepository<LogConsultaSatelital>(_context);

            using (_accessor.BeginScope(Scope(1)))
            {
                Assert.Null(await repo.GetByIdAsync(70L));
            }

            using (_accessor.BeginScope(Scope(2)))
            {
                var encontrado = await repo.GetByIdAsync(70L);
                Assert.NotNull(encontrado);
                Assert.Equal(70L, encontrado!.Id);
            }
        }

        [Fact]
        public async Task WriteGuard_SinScopeActivo_RechazaEscriturasDeTenant()
        {
            _context.Campos.Add(new Campo { Id = 30, Nombre = "Sin scope" });

            await Assert.ThrowsAsync<TenantViolationException>(() => _context.SaveChangesAsync());
        }

        [Fact]
        public async Task EstadosFenologicos_PropiosYGlobales_NoSeCruzanEntreLicencias()
        {
            await SeedAsSystemAsync(
                new EstadoFenologico { Id = 40, IdCultivo = 1, Codigo = "G", Nombre = "Global" },
                new EstadoFenologico { Id = 41, IdCultivo = 1, Codigo = "P", Nombre = "Propio", IdLicencia = 1 },
                new EstadoFenologico { Id = 42, IdCultivo = 2, Codigo = "A", Nombre = "Ajeno", IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var estados = await _context.EstadosFenologicos.ToListAsync();

                Assert.Equal(2, estados.Count);
                Assert.Contains(estados, e => e.Id == 40);
                Assert.Contains(estados, e => e.Id == 41);
                Assert.DoesNotContain(estados, e => e.Id == 42);
            }

            using (_accessor.BeginScope(Scope(2)))
            {
                var estados = await _context.EstadosFenologicos.ToListAsync();

                Assert.Equal(2, estados.Count);
                Assert.Contains(estados, e => e.Id == 40);
                Assert.Contains(estados, e => e.Id == 42);
                Assert.DoesNotContain(estados, e => e.Id == 41);
            }
        }

        [Fact]
        public async Task QueryFilter_UsaElScopeAmbientalDeCadaConsulta()
        {
            var dbName = Guid.NewGuid().ToString();
            var accessorA = new TenantScopeAccessor();
            var accessorB = new TenantScopeAccessor();

            using var contextoA = CreateContext(accessorA, dbName);
            using var contextoB = CreateContext(accessorB, dbName);
            contextoA.Database.EnsureCreated();

            using (accessorA.BeginSystemScope("seed de dos contextos"))
            {
                contextoA.Campos.AddRange(
                    new Campo { Id = 50, Nombre = "Licencia 1", IdLicencia = 1 },
                    new Campo { Id = 51, Nombre = "Licencia 2", IdLicencia = 2 });
                await contextoA.SaveChangesAsync();
            }

            contextoA.ChangeTracker.Clear();
            contextoB.ChangeTracker.Clear();

            // El scope es ambiental (AsyncLocal): cada consulta debe leer el
            // tenant vigente, no el de la instancia que construyó el modelo.
            using (accessorA.BeginScope(Scope(1)))
            {
                var deA = await contextoA.Campos.ToListAsync();
                Assert.Single(deA);
                Assert.Equal(50, deA[0].Id);
            }

            using (accessorB.BeginScope(Scope(2)))
            {
                var deB = await contextoB.Campos.ToListAsync();
                Assert.Single(deB);
                Assert.Equal(51, deB[0].Id);
            }
        }

        [Fact]
        public async Task QueryFilter_ReevaluaElScopeEnElMismoContexto()
        {
            await SeedAsSystemAsync(
                new Campo { Id = 52, Nombre = "Licencia 1", IdLicencia = 1 },
                new Campo { Id = 53, Nombre = "Licencia 2", IdLicencia = 2 });

            using (_accessor.BeginScope(Scope(1)))
            {
                var campos = await _context.Campos.ToListAsync();
                Assert.Single(campos);
                Assert.Equal(52, campos[0].Id);
            }

            using (_accessor.BeginScope(Scope(2)))
            {
                var campos = await _context.Campos.ToListAsync();
                Assert.Single(campos);
                Assert.Equal(53, campos[0].Id);
            }
        }

        public void Dispose()
        {
            _context.Database.EnsureDeleted();
            _context.Dispose();
        }
    }
}
