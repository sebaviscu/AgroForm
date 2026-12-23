using AgroForm.Business.Contracts;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class LicenciaPlanAssignmentTests : ServiceTestBase
    {
        private readonly ILicenciaService _service;

        public LicenciaPlanAssignmentTests()
        {
            _service = GetService<ILicenciaService>();
        }

        private static PlanLicencia Plan(int id, string codigo, bool activo = true)
            => new()
            {
                Id = id,
                Codigo = codigo,
                Nombre = codigo,
                Activo = activo,
                PrecioMensual = codigo == PlanLicencia.CodigoGratuito ? 0 : 29900,
                PeriodicidadMeses = 1
            };

        [Fact]
        public async Task CreateAsync_ConPlanGratuito_AsignaEsPlanGratuito()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito));

            var result = await _service.CreateAsync(new Licencia
            {
                RazonSocial = "Nueva",
                Activo = true,
                IdPlan = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.EsPlanGratuito);
            Assert.Equal(1, result.Data.IdPlan);
        }

        [Fact]
        public async Task CreateAsync_ConPlanPago_AsignaEsPlanGratuitoFalse()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium));

            var result = await _service.CreateAsync(new Licencia
            {
                RazonSocial = "Nueva paga",
                Activo = true,
                EsPlanGratuito = true,
                IdPlan = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.EsPlanGratuito);
        }

        [Fact]
        public async Task CreateAsync_PlanInexistenteOInactivo_Rechaza()
        {
            await AddTestDataAsync(Plan(2, "Inactivo", activo: false));

            var inexistente = await _service.CreateAsync(new Licencia { RazonSocial = "X", IdPlan = 999 });
            var inactivo = await _service.CreateAsync(new Licencia { RazonSocial = "X", IdPlan = 2 });

            Assert.False(inexistente.Success);
            Assert.Equal("VALIDATION_ERROR", inexistente.ErrorCode);
            Assert.False(inactivo.Success);
            Assert.Equal("VALIDATION_ERROR", inactivo.ErrorCode);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_ConPlan_AsignaPlanYPermiteLogin()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium));

            var result = await _service.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Empresa", Activo = true, IdPlan = 1 },
                "Admin",
                "admin-plan@test.local",
                "Password123!");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.IdPlan);
            Assert.False(result.Data.EsPlanGratuito);
            var usuario = await DbContext.Usuarios.AsNoTracking()
                .SingleAsync(u => u.Email == "admin-plan@test.local");
            Assert.Equal(result.Data.Id, usuario.IdLicencia);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_SinPlanEsPlanGratuitoTrue_AsignaPlanGratuito()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito));

            var result = await _service.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Gratis", Activo = true, EsPlanGratuito = true },
                "Admin",
                "admin-gratis@test.local",
                "Password123!");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.IdPlan);
            Assert.True(result.Data.EsPlanGratuito);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_EmailDuplicado_Rechaza()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito));
            await AddTestDataAsync(new Usuario
            {
                Id = 1, IdLicencia = 1, Nombre = "Existente", Email = "dup@test.local",
                Rol = AgroForm.Model.EnumClass.Roles.Administrador, Activo = true,
                PasswordHash = "hash", PasswordSalt = Array.Empty<byte>()
            });

            var result = await _service.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Empresa", Activo = true },
                "Admin",
                "dup@test.local",
                "Password123!");

            Assert.False(result.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_ErrorDeBaseDevuelveDatabaseError()
        {
            var service = _service;
            DbContext.Dispose();
            var result = await service.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Empresa", Activo = true },
                "Admin",
                "error@test.local",
                "Password123!");
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ConEntidadNula_DevuelveErrorControlado()
        {
            var result = await _service.CreateAsync(null!);

            Assert.False(result.Success);
        }

        [Fact]
        public async Task CreateAsync_SinPlan_NoAsignaEsPlanGratuito()
        {
            var result = await _service.CreateAsync(new Licencia
            {
                RazonSocial = "Sin plan",
                Activo = true,
                EsPlanGratuito = false
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.EsPlanGratuito);
            Assert.Null(result.Data.IdPlan);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_PlanInexistente_Rechaza()
        {
            var result = await _service.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Empresa", Activo = true, IdPlan = 999 },
                "Admin",
                "admin-plan2@test.local",
                "Password123!");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Licencias.CountAsync());
        }
    }
}
