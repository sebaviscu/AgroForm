using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class CultivoServiceCoberturaTests : ServiceTestBase
    {
        private readonly ICultivoService _service;

        public CultivoServiceCoberturaTests()
        {
            _service = GetService<ICultivoService>();
        }

        private CultivoService CrearServicio(IUnitOfWork uow, IUserContext? userContext = null)
        {
            return new CultivoService(
                uow,
                Mock.Of<ILogger<ServiceBase<Cultivo>>>(),
                userContext ?? GetService<IUserContext>(),
                GetService<ITenantScopeAccessor>());
        }

        private static Mock<IUserContext> CrearUserContextSinLicencia()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userContext.SetupGet(u => u.UserName).Returns("testuser");
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            return userContext;
        }

        private async Task<AppDbContext> CrearContextoLecturaAsync()
            => await GetService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

        private static Cultivo CrearCultivo(
            int id,
            string nombre,
            int? orden,
            int? idLicencia = 1,
            bool activo = true)
            => new()
            {
                Id = id,
                Nombre = nombre,
                Descripcion = "Descripción",
                Orden = orden,
                Color = "#FFFFFF",
                Activo = activo,
                IdLicencia = idLicencia,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };

        // ============================================================
        // Consultas y orden
        // ============================================================

        [Fact]
        public async Task GetVisibleByLicenseAsync_DebeOrdenarPorOrdenYNombre()
        {
            await AddTestDataAsync(CrearCultivo(1, "Zeta", 2, 1));
            await AddTestDataAsync(CrearCultivo(2, "Alfa", 1, 1));
            await AddTestDataAsync(CrearCultivo(3, "Beta", null, null));
            await AddTestDataAsync(CrearCultivo(4, "Gamma", 2, 1));

            var result = await _service.GetVisibleByLicenseAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(new[] { 2, 4, 1, 3 }, result.Data.Select(c => c.Id).ToArray());
        }

        [Fact]
        public async Task GetVisibleByLicenseAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetVisibleByLicenseAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al obtener los cultivos visibles.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetAllForLicenseConfigAsync_DebeRetornarPropiosYGlobalesOrdenados()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global B", 2, null));
            await AddTestDataAsync(CrearCultivo(2, "Propio A", 1, 1));
            await AddTestDataAsync(CrearCultivo(3, "Propio B", 1, 1));
            await AddTestDataAsync(CrearCultivo(4, "Otra Licencia", 1, 2));

            var result = await _service.GetAllForLicenseConfigAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(new[] { 2, 3, 1 }, result.Data.Select(c => c.Id).ToArray());
            Assert.DoesNotContain(result.Data, c => c.Id == 4);
        }

        [Fact]
        public async Task GetAllForLicenseConfigAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllForLicenseConfigAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al obtener los cultivos.", result.ErrorMessage);
        }

        // ============================================================
        // ToggleActivoAsync
        // ============================================================

        [Fact]
        public async Task ToggleActivoAsync_CultivoPropio_DebeAlternarActivoYAuditar()
        {
            await AddTestDataAsync(CrearCultivo(1, "Propio", 1, 1, activo: true));

            var result = await _service.ToggleActivoAsync(1);

            Assert.True(result.Success);
            await using var context = await CrearContextoLecturaAsync();
            var guardado = await context.Cultivos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.False(guardado.Activo);
            Assert.NotNull(guardado.ModificationDate);
            Assert.Equal(TestUserAuth.UserName, guardado.ModificationUser);
        }

        [Fact]
        public async Task ToggleActivoAsync_CultivoGlobalODeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global", 1, null, activo: true));
            await AddTestDataAsync(CrearCultivo(2, "Otra", 1, 2, activo: true));

            var global = await _service.ToggleActivoAsync(1);
            var otra = await _service.ToggleActivoAsync(2);

            Assert.False(global.Success);
            Assert.Equal("NOT_FOUND", global.ErrorCode);
            Assert.False(otra.Success);
            Assert.Equal("NOT_FOUND", otra.ErrorCode);

            await using var context = await CrearContextoLecturaAsync();
            var filas = await context.Cultivos.IgnoreQueryFilters().AsNoTracking().ToListAsync();
            Assert.True(filas.Single(c => c.Id == 1).Activo);
            Assert.True(filas.Single(c => c.Id == 2).Activo);
        }

        [Fact]
        public async Task ToggleActivoAsync_SinLicencia_DevuelveNoLicense()
        {
            var service = CrearServicio(GetService<IUnitOfWork>(), CrearUserContextSinLicencia().Object);

            var result = await service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
            Assert.Equal("No hay una licencia activa.", result.ErrorMessage);
        }

        [Fact]
        public async Task ToggleActivoAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al alternar el estado.", result.ErrorMessage);
        }

        // ============================================================
        // CheckVisibilityAsync / SetVisibilityAsync
        // ============================================================

        [Fact]
        public async Task CheckVisibilityAsync_SinRegistro_DevuelveTrue()
        {
            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_ConRegistroActivo_DevuelveTrue()
        {
            await AddTestDataAsync(new LicenciasCultivos
            {
                Id = 1,
                IdLicencia = 1,
                IdCultivo = 1,
                Activo = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_ConRegistroOculto_DevuelveFalse()
        {
            await AddTestDataAsync(new LicenciasCultivos
            {
                Id = 1,
                IdLicencia = 1,
                IdCultivo = 1,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.False(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_RegistroDeOtraLicencia_NoAfectaVisibilidadPropia()
        {
            await AddTestDataAsync(new LicenciasCultivos
            {
                Id = 1,
                IdLicencia = 2,
                IdCultivo = 1,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_CuandoFallaConsulta_DevuelveTruePorDefecto()
        {
            DbContext.Dispose();

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task SetVisibilityAsync_SinLicencia_DevuelveNoLicense()
        {
            var service = CrearServicio(GetService<IUnitOfWork>(), CrearUserContextSinLicencia().Object);

            var result = await service.SetVisibilityAsync(1, true);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
            Assert.Equal("No hay una licencia activa.", result.ErrorMessage);
        }

        [Fact]
        public async Task SetVisibilityAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.SetVisibilityAsync(1, true);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al establecer la visibilidad.", result.ErrorMessage);
        }

        // ============================================================
        // CreateAsync (ramas de error y estados provistos)
        // ============================================================

        [Fact]
        public async Task CreateAsync_CuandoBaseFalla_DevuelveElFalloDeBase()
        {
            var repo = new Mock<IGenericRepository<Cultivo>>();
            repo.Setup(r => r.AddAsync(It.IsAny<Cultivo>())).ReturnsAsync((Cultivo c) => c);
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Cultivo>()).Returns(repo.Object);
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(0);
            var service = CrearServicio(uow.Object);

            var result = await service.CreateAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            Assert.Equal("No se pudo insertar el registro en la base de datos.", result.ErrorMessage);
            repo.Verify(r => r.AddAsync(It.IsAny<Cultivo>()), Times.Once);
            uow.Verify(u => u.SaveAsync(), Times.Once);
        }

        [Fact]
        public async Task CreateAsync_CuandoFallaCreacionDeEstados_DevuelveDatabaseError()
        {
            var repoCultivo = new Mock<IGenericRepository<Cultivo>>();
            repoCultivo.Setup(r => r.AddAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync((Cultivo c) =>
                {
                    c.Id = 1;
                    return c;
                });
            var repoEstado = new Mock<IGenericRepository<EstadoFenologico>>();
            repoEstado.Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<EstadoFenologico>>()))
                .Returns(Task.FromException(new InvalidOperationException("fallo estados")));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Cultivo>()).Returns(repoCultivo.Object);
            uow.Setup(u => u.Repository<EstadoFenologico>()).Returns(repoEstado.Object);
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(1);
            var service = CrearServicio(uow.Object);

            var result = await service.CreateAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al insertar el registro.", result.ErrorMessage);
            repoEstado.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<EstadoFenologico>>()), Times.Once);
        }

        [Fact]
        public async Task CreateAsync_ConEstadosFenologicosProvistos_NoAutoCreaDefaults()
        {
            var repoCultivo = new Mock<IGenericRepository<Cultivo>>();
            repoCultivo.Setup(r => r.AddAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync((Cultivo c) =>
                {
                    c.Id = 7;
                    return c;
                });
            var repoEstado = new Mock<IGenericRepository<EstadoFenologico>>();
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Cultivo>()).Returns(repoCultivo.Object);
            uow.Setup(u => u.Repository<EstadoFenologico>()).Returns(repoEstado.Object);
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(1);
            var service = CrearServicio(uow.Object);
            var cultivo = new Cultivo
            {
                Nombre = "Con estados",
                Orden = 1,
                Activo = true,
                EstadosFenologicos = new List<EstadoFenologico>
                {
                    new() { Codigo = "X", Nombre = "Estado propio", Activo = true }
                }
            };

            var result = await service.CreateAsync(cultivo);

            Assert.True(result.Success);
            Assert.Equal(1, cultivo.IdLicencia);
            uow.Verify(u => u.Repository<EstadoFenologico>(), Times.Never);
            repoEstado.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<EstadoFenologico>>()), Times.Never);
        }

        // ============================================================
        // CreateWithOrderShiftAsync
        // ============================================================

        [Fact]
        public async Task CreateWithOrderShiftAsync_DebeDesplazarPropiosYNoOtros()
        {
            await AddTestDataAsync(CrearCultivo(1, "A", 1, 1));
            await AddTestDataAsync(CrearCultivo(2, "B", 2, 1));
            await AddTestDataAsync(CrearCultivo(3, "C Otra Licencia", 1, 2));

            var result = await _service.CreateWithOrderShiftAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(1, result.Data.Orden);

            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert orden cultivos"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(2, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(3, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 3).Orden);
                Assert.Equal(2, filas.Single(c => c.Id == 3).IdLicencia);
                Assert.Equal(1, filas.Single(c => c.Id == result.Data.Id).Orden);
            }
        }

        [Fact]
        public async Task CreateWithOrderShiftAsync_ConGlobalExistente_NoModificaGlobalYDesplazaPropios()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global", 1, null));
            await AddTestDataAsync(CrearCultivo(2, "Propio", 1, 1));

            var result = await _service.CreateWithOrderShiftAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Orden);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert global cultivos"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(1, filas.Single(c => c.Id == 1).Orden);
                Assert.Null(filas.Single(c => c.Id == 1).IdLicencia);
                Assert.Equal(2, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == result.Data.Id).Orden);
            }
        }

        [Fact]
        public async Task UpdateCultivoAsync_CultivoGlobalConUsuarioDeLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global", 1, null));

            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Hackeado",
                Orden = 5,
                Activo = false
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert global intacto"))
            {
                var global = await context.Cultivos.AsNoTracking().SingleAsync(c => c.Id == 1);
                Assert.Equal("Global", global.Nombre);
                Assert.Equal(1, global.Orden);
                Assert.True(global.Activo);
                Assert.Null(global.IdLicencia);
            }
        }

        [Fact]
        public async Task UpdateCultivoAsync_ConGlobalEnRango_MuevePropiosSinTocarGlobal()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global", 1, null));
            await AddTestDataAsync(CrearCultivo(2, "Propio A", 2, 1));
            await AddTestDataAsync(CrearCultivo(3, "Propio B", 3, 1));

            var subir = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Propio A",
                Orden = 1,
                Activo = true
            });

            Assert.True(subir.Success, subir.ErrorMessage);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert mover arriba con global"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(1, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(3, filas.Single(c => c.Id == 3).Orden);
            }

            DbContext.ChangeTracker.Clear();
            var bajar = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Propio A",
                Orden = 3,
                Activo = true
            });

            Assert.True(bajar.Success, bajar.ErrorMessage);
            await using var context2 = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert mover abajo con global"))
            {
                var filas = await context2.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(1, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(3, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(2, filas.Single(c => c.Id == 3).Orden);
            }
        }

        [Fact]
        public async Task CreateWithOrderShiftAsync_CuandoBaseFalla_DevuelveFallo()
        {
            var repo = new Mock<IGenericRepository<Cultivo>>();
            repo.Setup(r => r.Query()).Returns(DbContext.Cultivos.Where(c => false));
            repo.Setup(r => r.UpdateRangeAsync(It.IsAny<IEnumerable<Cultivo>>())).ReturnsAsync(true);
            repo.Setup(r => r.AddAsync(It.IsAny<Cultivo>())).ReturnsAsync((Cultivo c) => c);
            var uow = new Mock<IUnitOfWork>();
            uow.SetupGet(u => u.Context).Returns(DbContext);
            uow.Setup(u => u.Repository<Cultivo>()).Returns(repo.Object);
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(0);
            var service = CrearServicio(uow.Object);

            var result = await service.CreateWithOrderShiftAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            repo.Verify(r => r.AddAsync(It.IsAny<Cultivo>()), Times.Once);
        }

        [Fact]
        public async Task CreateWithOrderShiftAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.CreateWithOrderShiftAsync(new Cultivo
            {
                Nombre = "Nuevo",
                Orden = 1,
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al crear el cultivo.", result.ErrorMessage);
        }

        // ============================================================
        // UpdateCultivoAsync
        // ============================================================

        [Fact]
        public async Task UpdateCultivoAsync_CuandoNoExiste_DevuelveNotFound()
        {
            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 999,
                Nombre = "Inexistente",
                Orden = 1
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("El cultivo no existe.", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateCultivoAsync_SinCambioDeOrden_DebeActualizarCamposYAuditar()
        {
            await AddTestDataAsync(CrearCultivo(1, "Original", 1, 1, activo: true));
            await AddTestDataAsync(CrearCultivo(2, "Otro", 2, 1, activo: true));

            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 1,
                IdLicencia = 99,
                Nombre = "Nuevo",
                Descripcion = "Nueva",
                Color = "#222222",
                Orden = 1,
                Activo = false
            });

            Assert.True(result.Success, result.ErrorMessage);
            var actualizado = result.Data!;
            Assert.Equal(1, actualizado.Id);
            Assert.Equal("Nuevo", actualizado.Nombre);
            Assert.Equal("Nueva", actualizado.Descripcion);
            Assert.Equal("#222222", actualizado.Color);
            Assert.Equal(1, actualizado.Orden);
            Assert.Equal(1, actualizado.IdLicencia);
            Assert.True(actualizado.Activo);
            Assert.NotNull(actualizado.ModificationDate);
            Assert.Equal(TestUserAuth.UserName, actualizado.ModificationUser);

            await using var context = await CrearContextoLecturaAsync();
            var filas = await context.Cultivos.AsNoTracking().ToListAsync();
            Assert.Equal(2, filas.Single(c => c.Id == 2).Orden);
        }

        [Fact]
        public async Task UpdateCultivoAsync_MoverArriba_DesplazaOtrosPropios()
        {
            await AddTestDataAsync(CrearCultivo(1, "A", 1, 1));
            await AddTestDataAsync(CrearCultivo(2, "B", 2, 1));
            await AddTestDataAsync(CrearCultivo(3, "C", 3, 1));
            await AddTestDataAsync(CrearCultivo(4, "D Otra", 1, 2));

            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 2,
                Nombre = "B editado",
                Descripcion = "d",
                Color = "#111111",
                Orden = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert mover arriba"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(2, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(3, filas.Single(c => c.Id == 3).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 4).Orden);
            }
        }

        [Fact]
        public async Task UpdateCultivoAsync_MoverAbajo_DesplazaOtrosPropios()
        {
            await AddTestDataAsync(CrearCultivo(1, "A", 1, 1));
            await AddTestDataAsync(CrearCultivo(2, "B", 2, 1));
            await AddTestDataAsync(CrearCultivo(3, "C", 3, 1));
            await AddTestDataAsync(CrearCultivo(4, "D Otra", 2, 2));

            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 1,
                Nombre = "A editado",
                Descripcion = "d",
                Color = "#111111",
                Orden = 3
            });

            Assert.True(result.Success, result.ErrorMessage);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert mover abajo"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(3, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(2, filas.Single(c => c.Id == 3).Orden);
                Assert.Equal(2, filas.Single(c => c.Id == 4).Orden);
            }
        }

        [Fact]
        public async Task UpdateCultivoAsync_SuperAdminConLicenciaSimuladaMueveGlobal_DesplazaOtrosGlobales()
        {
            await AddTestDataAsync(CrearCultivo(1, "Global A", 1, null));
            await AddTestDataAsync(CrearCultivo(2, "Global B", 2, null));
            await AddTestDataAsync(CrearCultivo(3, "Otra licencia", 3, 2));

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(5);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("superadmin");
            userContext.SetupGet(u => u.IsAuthenticated).Returns(true);
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            userContext.SetupGet(u => u.IsSimulating).Returns(true);
            var service = CrearServicio(GetService<IUnitOfWork>(), userContext.Object);
            var scopeAnterior = TenantAccessor.Default;
            TenantAccessor.Default = new AgroForm.Model.Tenancy.TenantScope(
                idLicencia: 5,
                idCampania: 1,
                idUsuario: 1,
                userName: "superadmin",
                esSuperAdmin: true);
            OperationResult<Cultivo> result;
            try
            {
                result = await service.UpdateCultivoAsync(new Cultivo
                {
                    Id = 2,
                    Nombre = "Global B editado",
                    Orden = 1,
                    Activo = true
                });
            }
            finally
            {
                TenantAccessor.Default = scopeAnterior;
            }

            Assert.True(result.Success, result.ErrorMessage);
            await using var context = await CrearContextoLecturaAsync();
            using (TenantAccessor.BeginSystemScope("assert globales superadmin"))
            {
                var filas = await context.Cultivos.AsNoTracking().ToListAsync();
                Assert.Equal(2, filas.Single(c => c.Id == 1).Orden);
                Assert.Equal(1, filas.Single(c => c.Id == 2).Orden);
                Assert.Equal(3, filas.Single(c => c.Id == 3).Orden);
            }
        }

        [Fact]
        public async Task UpdateCultivoAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.UpdateCultivoAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Nuevo",
                Orden = 1
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al actualizar el cultivo.", result.ErrorMessage);
        }
    }
}
