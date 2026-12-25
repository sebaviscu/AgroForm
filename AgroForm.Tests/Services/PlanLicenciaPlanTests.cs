using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PlanLicenciaPlanTests : ServiceTestBase
    {
        private readonly IPlanLicenciaService _service;

        public PlanLicenciaPlanTests()
        {
            _service = GetService<IPlanLicenciaService>();
        }

        private static PlanLicencia Plan(
            int id = 1,
            string codigo = PlanLicencia.CodigoGratuito,
            string nombre = "Gratuito",
            decimal precio = 0,
            int? maxCampos = 1,
            decimal? maxHectareas = 200,
            int? maxLotes = 10,
            int? maxUsuarios = 1,
            int? maxCampanias = 1,
            int? maxPdf = 1,
            bool permiteMarca = false,
            bool permiteSatelite = false,
            bool permiteIA = false,
            bool activo = true)
            => new()
            {
                Id = id,
                Codigo = codigo,
                Nombre = nombre,
                Descripcion = "Plan de prueba",
                PrecioMensual = precio,
                PeriodicidadMeses = 1,
                DiasPrueba = 0,
                MaxCampos = maxCampos,
                MaxHectareas = maxHectareas,
                MaxLotes = maxLotes,
                MaxUsuarios = maxUsuarios,
                MaxCampanias = maxCampanias,
                MaxPdfPorCampania = maxPdf,
                PermiteMarcaAsesor = permiteMarca,
                PermiteSatelite = permiteSatelite,
                PermiteIA = permiteIA,
                Activo = activo,
                Orden = id
            };

        private async Task SembrarLicenciaConPlanAsync(PlanLicencia plan, bool esPlanGratuito = false)
        {
            await AddTestDataAsync(plan);
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito,
                IdPlan = plan.Id
            });
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_ConPlanCatalogo_DevuelvePrecioYLimitesConfigurados()
        {
            await SembrarLicenciaConPlanAsync(Plan(precio: 29900, maxCampos: 5, maxHectareas: 1000, maxLotes: 50,
                maxUsuarios: 10, maxCampanias: 8, maxPdf: 20, permiteMarca: true));

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.Equal("Gratuito", result.Data!.PlanCodigo);
            Assert.Equal("Gratuito", result.Data.PlanNombre);
            Assert.Equal(29900, result.Data.PrecioMensual);
            Assert.Equal(5, result.Data.MaxCampos);
            Assert.Equal(1000, result.Data.MaxHectareas);
            Assert.Equal(50, result.Data.MaxLotes);
            Assert.Equal(10, result.Data.MaxUsuarios);
            Assert.Equal(8, result.Data.MaxCampanias);
            Assert.Equal(20, result.Data.MaxPdfPorCampania);
            Assert.True(result.Data.PermiteMarcaAsesor);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_ExponeFlagsSateliteEIA()
        {
            await SembrarLicenciaConPlanAsync(Plan(
                codigo: PlanLicencia.CodigoPremium, nombre: "Premium", precio: 29900,
                permiteMarca: true, permiteSatelite: true, permiteIA: true));

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.PermiteSatelite);
            Assert.True(result.Data.PermiteIA);
        }

        [Fact]
        public async Task Planes_AltaYEdicion_GuardanFlagsSateliteEIAYAuditan()
        {
            var creado = await _service.CreatePlanAsync(Plan(
                id: 0, codigo: "SateliteIA", nombre: "Satelite IA", precio: 1000,
                permiteSatelite: true, permiteIA: true));

            Assert.True(creado.Success, creado.ErrorMessage);
            Assert.True(creado.Data!.PermiteSatelite);
            Assert.True(creado.Data.PermiteIA);
            var auditoriaAlta = await DbContext.AuditoriasAdmin.AsNoTracking()
                .OrderByDescending(a => a.Id).FirstAsync();
            Assert.Contains("satelite=True", auditoriaAlta.Detalle);
            Assert.Contains("ia=True", auditoriaAlta.Detalle);

            var actualizado = await _service.UpdatePlanAsync(new PlanLicencia
            {
                Id = creado.Data.Id,
                Nombre = "Satelite IA editado",
                PrecioMensual = 2000,
                PermiteSatelite = false,
                PermiteIA = true,
                Activo = true
            });

            Assert.True(actualizado.Success, actualizado.ErrorMessage);
            Assert.False(actualizado.Data!.PermiteSatelite);
            Assert.True(actualizado.Data.PermiteIA);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.PlanesLicencia.AsNoTracking()
                .SingleAsync(p => p.Id == creado.Data.Id);
            Assert.False(guardado.PermiteSatelite);
            Assert.True(guardado.PermiteIA);
            var auditoriaEdicion = await DbContext.AuditoriasAdmin.AsNoTracking()
                .OrderByDescending(a => a.Id).FirstAsync();
            Assert.Contains("satelite=False", auditoriaEdicion.Detalle);
            Assert.Contains("ia=True", auditoriaEdicion.Detalle);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanCatalogoConDosCampos_PermiteHastaElLimite()
        {
            await SembrarLicenciaConPlanAsync(Plan(maxCampos: 2, maxHectareas: 500));
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Uno", IdLicencia = 1, SuperficieHectareas = 100 });

            var segundo = await _service.ValidarCreacionCampoAsync(new Campo { Nombre = "Dos", SuperficieHectareas = 400 });
            Assert.True(segundo.Success);

            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Dos", IdLicencia = 1, SuperficieHectareas = 400 });
            var tercero = await _service.ValidarCreacionCampoAsync(new Campo { Nombre = "Tres", SuperficieHectareas = 1 });
            Assert.False(tercero.Success);
            Assert.Equal("PLAN_LIMIT", tercero.ErrorCode);
        }

        [Fact]
        public async Task PlanSinLimites_PermiteMultiplesCamposYCampanias()
        {
            await SembrarLicenciaConPlanAsync(Plan(
                codigo: PlanLicencia.CodigoPremium, nombre: "Premium", precio: 29900,
                maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null,
                maxCampanias: null, maxPdf: null, permiteMarca: true));

            var campo = await _service.ValidarCreacionCampoAsync(new Campo { Nombre = "Campo", SuperficieHectareas = 5000 });
            var campania = await _service.ValidarCreacionCampaniaAsync(new Campania { Nombre = "Campaña" });
            var usuarios = await _service.ValidarCreacionUsuariosAsync(new[]
            {
                new Usuario { Nombre = "U1", Email = "u1@test.local" },
                new Usuario { Nombre = "U2", Email = "u2@test.local" }
            });

            Assert.True(campo.Success);
            Assert.True(campania.Success);
            Assert.True(usuarios.Success);
        }

        [Fact]
        public async Task ValidarCreacionCampaniaAsync_PlanGratuitoPermiteUnaYRechazaSegunda()
        {
            await SembrarLicenciaConPlanAsync(Plan(maxCampanias: 1), esPlanGratuito: true);

            var primera = await _service.ValidarCreacionCampaniaAsync(new Campania { Nombre = "Campaña 1" });
            Assert.True(primera.Success);

            await AddTestDataAsync(new Campania { Id = 1, Nombre = "Campaña 1", IdLicencia = 1 });
            var segunda = await _service.ValidarCreacionCampaniaAsync(new Campania { Nombre = "Campaña 2" });
            Assert.False(segunda.Success);
            Assert.Equal("PLAN_LIMIT", segunda.ErrorCode);
            Assert.Contains("1 campaña", segunda.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionCampaniasAsync_BatchExcedeLimite_Rechaza()
        {
            await SembrarLicenciaConPlanAsync(Plan(maxCampanias: 1), esPlanGratuito: true);

            var result = await _service.ValidarCreacionCampaniasAsync(new[]
            {
                new Campania { Nombre = "Campaña 1" },
                new Campania { Nombre = "Campaña 2" }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionCampaniasAsync_ListaInvalida_DevuelveValidationError()
        {
            await SembrarLicenciaConPlanAsync(Plan(maxCampanias: 1), esPlanGratuito: true);

            var nula = await _service.ValidarCreacionCampaniasAsync(null!);
            var conNulo = await _service.ValidarCreacionCampaniasAsync(new Campania[] { null! });

            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);
            Assert.False(conNulo.Success);
            Assert.Equal("VALIDATION_ERROR", conNulo.ErrorCode);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_PlanIdInexistente_CaeAFallbackEsPlanGratuito()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Fallback",
                Activo = true,
                EsPlanGratuito = true,
                IdPlan = 999
            });

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.EsPlanGratuito);
            Assert.Equal(1, result.Data.MaxCampos);
            Assert.Equal(200, result.Data.MaxHectareas);
            Assert.Equal(1, result.Data.MaxCampanias);
        }

        [Fact]
        public async Task AdministracionPlanes_CrudYAislamientoDeLicencia()
        {
            var creado = await _service.CreatePlanAsync(Plan(id: 0, codigo: "Nuevo", nombre: "Nuevo plan",
                precio: 1000, maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null,
                maxCampanias: null, maxPdf: null, permiteMarca: true));
            Assert.True(creado.Success, creado.ErrorMessage);
            var planId = creado.Data!.Id;

            var todos = await _service.GetAllPlanesAsync();
            Assert.Contains(todos.Data!, p => p.Id == planId);
            Assert.True((await _service.GetPlanByIdAsync(planId)).Success);
            Assert.False((await _service.GetPlanByIdAsync(9999)).Success);

            var duplicado = await _service.CreatePlanAsync(Plan(id: 0, codigo: "Nuevo", nombre: "Otro"));
            Assert.False(duplicado.Success);
            var invalido = await _service.CreatePlanAsync(Plan(id: 0, codigo: "", nombre: ""));
            Assert.False(invalido.Success);
            var precioNegativo = await _service.CreatePlanAsync(Plan(id: 0, codigo: "Neg", nombre: "Neg", precio: -1));
            Assert.False(precioNegativo.Success);
            var nulo = await _service.CreatePlanAsync(null!);
            Assert.False(nulo.Success);

            var actualizado = await _service.UpdatePlanAsync(new PlanLicencia
            {
                Id = planId,
                Codigo = "Nuevo",
                Nombre = "Nuevo actualizado",
                PrecioMensual = 2500,
                PeriodicidadMeses = 0,
                DiasPrueba = -2,
                Activo = true
            });
            Assert.True(actualizado.Success, actualizado.ErrorMessage);
            Assert.Equal("Nuevo actualizado", actualizado.Data!.Nombre);
            Assert.Equal(1, actualizado.Data.PeriodicidadMeses);
            Assert.Equal(0, actualizado.Data.DiasPrueba);
            Assert.False((await _service.UpdatePlanAsync(new PlanLicencia { Id = 9999, Nombre = "X" })).Success);
            Assert.False((await _service.UpdatePlanAsync(new PlanLicencia { Id = planId, Nombre = "" })).Success);
            Assert.False((await _service.UpdatePlanAsync(null!)).Success);

            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia",
                Activo = true,
                EsPlanGratuito = true
            });
            Assert.True((await _service.CambiarPlanLicenciaAsync(1, planId)).Success);
            var planLicencia = await _service.ObtenerPlanLicenciaAsync(1);
            Assert.True(planLicencia.Success);
            Assert.Equal(planId, planLicencia.Data!.Id);
            Assert.False((await _service.CambiarPlanLicenciaAsync(1, 9999)).Success);
            Assert.False((await _service.CambiarPlanLicenciaAsync(9999, planId)).Success);
            Assert.False((await _service.ObtenerPlanLicenciaAsync(9999)).Success);

            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Gratis",
                Activo = true,
                EsPlanGratuito = false
            });
            var planGratuito = await _service.CreatePlanAsync(Plan(id: 0, codigo: PlanLicencia.CodigoGratuito,
                nombre: "Gratuito", maxCampos: 1, maxHectareas: 200, maxLotes: 10, maxUsuarios: 1,
                maxCampanias: 1, maxPdf: 1));
            Assert.True(planGratuito.Success, planGratuito.ErrorMessage);
            Assert.True((await _service.CambiarPlanLicenciaAsync(2, planGratuito.Data!.Id)).Success);
            var licenciaGratis = await DbContext.Licencias.AsNoTracking().FirstAsync(l => l.Id == 2);
            Assert.True(licenciaGratis.EsPlanGratuito);
            Assert.Equal(planGratuito.Data.Id, licenciaGratis.IdPlan);

            var baja = await _service.DeactivatePlanAsync(planId);
            Assert.True(baja.Success);
            Assert.False((await _service.GetPlanByIdAsync(planId)).Data!.Activo);
            Assert.False((await _service.DeactivatePlanAsync(9999)).Success);
            var bajaGratuito = await _service.DeactivatePlanAsync(planGratuito.Data.Id);
            Assert.False(bajaGratuito.Success);
            Assert.Equal("VALIDATION_ERROR", bajaGratuito.ErrorCode);
        }

        [Fact]
        public async Task Planes_ValidaNullsPeriodicidadPruebaYAccessorNulo()
        {
            Assert.False((await _service.CreatePlanAsync(Plan(id: 0, codigo: null!, nombre: "N"))).Success);
            Assert.False((await _service.CreatePlanAsync(Plan(id: 0, codigo: "C", nombre: null!))).Success);
            var creado = await _service.CreatePlanAsync(Plan(id: 0, codigo: "Cero", nombre: "Cero"));
            Assert.True(creado.Success);
            var conCero = await _service.CreatePlanAsync(new PlanLicencia
            {
                Codigo = "CeroDias", Nombre = "Cero días", PeriodicidadMeses = 0, DiasPrueba = -3
            });
            Assert.True(conCero.Success);
            Assert.Equal(1, conCero.Data!.PeriodicidadMeses);
            Assert.Equal(0, conCero.Data.DiasPrueba);
            Assert.False((await _service.UpdatePlanAsync(new PlanLicencia { Id = creado.Data.Id, Nombre = null! })).Success);

            var superSinAccessor = new Mock<IUserContext>();
            superSinAccessor.SetupGet(u => u.IsSuperAdmin).Returns(true);
            superSinAccessor.SetupGet(u => u.UserName).Returns("superadmin");
            var sinAccessor = new PlanLicenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<PlanLicenciaService>.Instance,
                superSinAccessor.Object,
                tenantAccessor: null);
            Assert.True((await sinAccessor.CreatePlanAsync(Plan(id: 0, codigo: "SinAcc", nombre: "Sin accessor"))).Success);
            Assert.True((await sinAccessor.UpdatePlanAsync(new PlanLicencia { Id = creado.Data.Id, Nombre = "Edit", Activo = true })).Success);
            Assert.True((await sinAccessor.DeactivatePlanAsync(creado.Data.Id)).Success);
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "L", Activo = true });
            Assert.True((await sinAccessor.CambiarPlanLicenciaAsync(1, conCero.Data.Id)).Success);
        }

        [Fact]
        public async Task ValidacionesActualizacion_ConLimitesParcialesYCamposNulos()
        {
            await AddTestDataAsync(Plan(
                id: 6, codigo: "Parcial", nombre: "Parcial", maxCampos: 1,
                maxHectareas: 200, maxLotes: 10, maxUsuarios: null, maxCampanias: null, maxPdf: null));
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "L", Activo = true, IdPlan = 6 });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "C1", SuperficieHectareas = 100 });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1, Nombre = "L1", SuperficieHectareas = 50 });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, IdCampo = 1, IdCampania = 1, Nombre = "L2", SuperficieHectareas = 50 });

            Assert.True((await _service.ValidarActualizacionCampoAsync(new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = null })).Success);
            Assert.True((await _service.ValidarActualizacionCampoAsync(new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = 50 })).Success);
            Assert.Equal("PLAN_LIMIT", (await _service.ValidarActualizacionCampoAsync(new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = 300 })).ErrorCode);
            Assert.True((await _service.ValidarActualizacionCamposAsync(new[] { new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = null } })).Success);
            Assert.True((await _service.ValidarActualizacionCamposAsync(new[] { new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = 50 } })).Success);
            Assert.Equal("PLAN_LIMIT", (await _service.ValidarActualizacionCamposAsync(new[] { new Campo { Id = 1, Nombre = "C1", SuperficieHectareas = 300 } })).ErrorCode);

            Assert.True((await _service.ValidarActualizacionLoteAsync(new Lote { Id = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 50 })).Success);
            Assert.True((await _service.ValidarActualizacionLoteAsync(new Lote { Id = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 100 })).Success);
            Assert.Equal("PLAN_LIMIT", (await _service.ValidarActualizacionLoteAsync(new Lote { Id = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 200 })).ErrorCode);
            Assert.True((await _service.ValidarActualizacionLotesAsync(new[] { new Lote { Id = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 100 } })).Success);
            Assert.Equal("PLAN_LIMIT", (await _service.ValidarActualizacionLotesAsync(new[] { new Lote { Id = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 200 } })).ErrorCode);

            Assert.True((await _service.ValidarCreacionLotesAsync(new[] { new Lote { Nombre = "Nuevo", SuperficieHectareas = 10 } })).Success);
            Assert.Equal("PLAN_LIMIT", (await _service.ValidarCreacionLotesAsync(Enumerable.Range(0, 9).Select(i => new Lote { Nombre = $"N{i}", SuperficieHectareas = 1 }).ToList())).ErrorCode);

            // Plan con maxLotes/maxHectareas nulos pero otros límites activos.
            await AddTestDataAsync(Plan(id: 7, codigo: "SinLotes", nombre: "Sin lotes", maxCampos: 5, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, maxPdf: null));
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "L2", Activo = true, IdPlan = 7 });
            var user2 = new Mock<IUserContext>();
            user2.SetupGet(u => u.IdLicencia).Returns(2);
            var service2 = new PlanLicenciaService(GetService<IUnitOfWork>(), NullLogger<PlanLicenciaService>.Instance, user2.Object, TenantAccessor);
            using (TenantAccessor.BeginScope(new AgroForm.Model.Tenancy.TenantScope(2, null, 1, "test", false)))
            {
                Assert.True((await service2.ValidarCreacionLotesAsync(new[] { new Lote { Nombre = "N", SuperficieHectareas = 5000 } })).Success);
                Assert.True((await service2.ValidarActualizacionCampoAsync(new Campo { Id = 99, Nombre = "Ajeno", SuperficieHectareas = 5000 })).Success);
                Assert.True((await service2.ValidarActualizacionCamposAsync(new[] { new Campo { Id = 99, Nombre = "Ajeno", SuperficieHectareas = 5000 } })).Success);
                Assert.True((await service2.ValidarActualizacionLoteAsync(new Lote { Id = 99, IdCampo = 1, Nombre = "Ajeno", SuperficieHectareas = 5000 })).Success);
                await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 2, IdCampo = 1, IdCampania = 1, Nombre = "L3", SuperficieHectareas = 10 });
                Assert.True((await service2.ValidarActualizacionLoteAsync(new Lote { Id = 3, IdCampo = 1, Nombre = "L3", SuperficieHectareas = 5000 })).Success);
                Assert.True((await service2.ValidarActualizacionLotesAsync(new[] { new Lote { Id = 99, IdCampo = 1, Nombre = "Ajeno", SuperficieHectareas = 5000 } })).Success);
            }

            await AddTestDataAsync(Plan(id: 8, codigo: "UnLote", nombre: "Un lote", maxCampos: 5, maxHectareas: null, maxLotes: 1, maxUsuarios: null, maxCampanias: null, maxPdf: null));
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "L3", Activo = true, IdPlan = 8 });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = 3, IdCampo = 1, IdCampania = 1, Nombre = "L4", SuperficieHectareas = 10 });
            await AddTestDataAsync(new Lote { Id = 5, IdLicencia = 3, IdCampo = 1, IdCampania = 1, Nombre = "L5", SuperficieHectareas = 10 });
            var user3 = new Mock<IUserContext>();
            user3.SetupGet(u => u.IdLicencia).Returns(3);
            var service3 = new PlanLicenciaService(GetService<IUnitOfWork>(), NullLogger<PlanLicenciaService>.Instance, user3.Object, TenantAccessor);
            using (TenantAccessor.BeginScope(new AgroForm.Model.Tenancy.TenantScope(3, null, 1, "test", false)))
            {
                Assert.Equal("PLAN_LIMIT", (await service3.ValidarActualizacionLoteAsync(new Lote { Id = 4, IdCampo = 1, Nombre = "L4", SuperficieHectareas = 10 })).ErrorCode);
            }
        }

        [Fact]
        public async Task AdministracionPlanes_ValidaCamposYSuperAdmin()
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IsSuperAdmin).Returns(true);
            user.SetupGet(u => u.UserName).Returns("superadmin");
            var service = new PlanLicenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<PlanLicenciaService>.Instance,
                user.Object,
                TenantAccessor);

            Assert.False((await service.CreatePlanAsync(Plan(id: 0, codigo: "", nombre: "Nombre"))).Success);
            Assert.False((await service.CreatePlanAsync(Plan(id: 0, codigo: "Codigo", nombre: ""))).Success);
            Assert.False((await service.CreatePlanAsync(Plan(id: 0, codigo: "Neg", nombre: "Neg", precio: -1))).Success);
            var creado = await service.CreatePlanAsync(Plan(id: 0, codigo: "Super", nombre: "Super plan", precio: 10));
            Assert.True(creado.Success, creado.ErrorMessage);
            Assert.Equal("superadmin", creado.Data!.RegistrationUser);

            Assert.False((await service.UpdatePlanAsync(new PlanLicencia { Id = creado.Data.Id, Nombre = "X", PrecioMensual = -1 })).Success);
            var actualizado = await service.UpdatePlanAsync(new PlanLicencia
            {
                Id = creado.Data.Id, Nombre = "Super editado", PrecioMensual = 20, Activo = true
            });
            Assert.True(actualizado.Success, actualizado.ErrorMessage);
            Assert.Equal("superadmin", actualizado.Data!.ModificationUser);

            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Lic", Activo = true, EsPlanGratuito = false });
            Assert.True((await service.CambiarPlanLicenciaAsync(1, creado.Data.Id)).Success);
            Assert.True((await service.DeactivatePlanAsync(creado.Data.Id)).Success);
            Assert.Equal("superadmin", (await DbContext.PlanesLicencia.AsNoTracking().SingleAsync(p => p.Id == creado.Data.Id)).ModificationUser);
        }

        [Fact]
        public async Task ValidacionesConLimitesParcialesYCatchDeBase()
        {
            await AddTestDataAsync(Plan(
                id: 5, codigo: "Parcial", nombre: "Parcial", precio: 100,
                maxCampos: 1, maxHectareas: null, maxLotes: null, maxUsuarios: null,
                maxCampanias: null, maxPdf: null, permiteMarca: true));
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Parcial", Activo = true, IdPlan = 5
            });
            var service = _service;
            Assert.True((await service.ValidarCreacionUsuariosAsync(new[] { new Usuario { Nombre = "U", Email = "u@test.local" } })).Success);
            Assert.True((await service.ValidarCreacionCampaniasAsync(new[] { new Campania { Nombre = "C" } })).Success);

            DbContext.Dispose();
            var superAdmin = new Mock<IUserContext>();
            superAdmin.SetupGet(u => u.IsSuperAdmin).Returns(true);
            superAdmin.SetupGet(u => u.UserName).Returns("superadmin");
            var serviceRoto = new PlanLicenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<PlanLicenciaService>.Instance,
                superAdmin.Object,
                TenantAccessor);

            Assert.Equal("DATABASE_ERROR", (await serviceRoto.GetAllPlanesAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.GetPlanByIdAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.CreatePlanAsync(Plan(id: 0, codigo: "X", nombre: "X"))).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.UpdatePlanAsync(new PlanLicencia { Id = 1, Nombre = "X" })).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.DeactivatePlanAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.CambiarPlanLicenciaAsync(1, 1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await serviceRoto.ObtenerPlanLicenciaAsync(1)).ErrorCode);
        }
    }
}
