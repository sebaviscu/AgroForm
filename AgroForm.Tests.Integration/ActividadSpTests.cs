using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration
{
    [Collection("SqlServer")]
    public sealed class ActividadSpTests
    {
        private readonly SqlServerFixture _fixture;

        public ActividadSpTests(SqlServerFixture fixture) => _fixture = fixture;

        [Fact]
        public async Task GetLaboresByAsync_SpDevuelveLaSiembraDeLaLicencia()
        {
            await SeedSiembraAsync();

            var accessor = new TenantScopeAccessor();
            using var scope = accessor.BeginScope(
                new TenantScope(1, 1, 1, "test", esSuperAdmin: false));

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(_fixture.AppConnectionString)
                .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
                .Options;

            using var context = new AppDbContext(
                options,
                NullLogger<AppDbContext>.Instance,
                accessor);

            var directo = await context.Database
                .SqlQueryRaw<LaborDTO>("EXEC GetLaboresByAsync @p0, @p1, @p2, @p3", 1, 1, null, null)
                .ToListAsync();
            Assert.Single(directo);

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("test");

            var service = new ActividadService(
                NullLogger<ActividadService>.Instance,
                userContext.Object,
                new UnitOfWork(context),
                context,
                Mock.Of<IStockService>());

            var result = await service.GetLaboresByAsync();

            Assert.True(result.Success);
            var labor = Assert.Single(result.Data);
            Assert.Equal("Siembra", labor.TipoActividad);
            Assert.Contains("Cultivo propio", labor.Detalle);
            Assert.Equal("Lote propio", labor.Lote);
        }

        [Fact]
        public async Task GetLaboresByAsync_ConLoteInexistente_DevuelveVacio()
        {
            await SeedSiembraAsync();

            var accessor = new TenantScopeAccessor();
            using var scope = accessor.BeginScope(
                new TenantScope(1, 1, 1, "test", esSuperAdmin: false));

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(_fixture.AppConnectionString)
                .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
                .Options;

            using var context = new AppDbContext(
                options,
                NullLogger<AppDbContext>.Instance,
                accessor);

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("test");

            var service = new ActividadService(
                NullLogger<ActividadService>.Instance,
                userContext.Object,
                new UnitOfWork(context),
                context,
                Mock.Of<IStockService>());

            var result = await service.GetLaboresByAsync(idLote: 999);

            Assert.True(result.Success);
            Assert.Empty(result.Data);
        }

        private async Task SeedSiembraAsync()
        {
            const string sql = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
IF NOT EXISTS (SELECT 1 FROM Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT Monedas ON;
    INSERT INTO Monedas (Id, Codigo, Nombre, Simbolo) VALUES (1, 'ARS', 'Peso', '$');
    SET IDENTITY_INSERT Monedas OFF;
END

IF NOT EXISTS (SELECT 1 FROM TiposActividad WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT TiposActividad ON;
    INSERT INTO TiposActividad (Id, Nombre, Icono, ColorIcono)
    VALUES (1, 'Siembra', 'seeding', '#198754');
    SET IDENTITY_INSERT TiposActividad OFF;
END

IF NOT EXISTS (SELECT 1 FROM CicloCultivos WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT CicloCultivos ON;
    INSERT INTO CicloCultivos (Id, IdLicencia, IdLote, IdCultivo, IdCampania, Epoca, FechaInicio)
    VALUES (1, 1, 1, 2, 1, 1, GETDATE());
    SET IDENTITY_INSERT CicloCultivos OFF;
END

IF NOT EXISTS (SELECT 1 FROM Siembras WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT Siembras ON;
    INSERT INTO Siembras
        (Id, IdCampania, IdLicencia, Fecha, IdLote, IdTipoActividad, Superficie, Densidad,
         Costo, CostoARS, CostoUSD, IdCultivo, IdMoneda, IdCicloCultivo, RegistrationDate, RegistrationUser)
    VALUES
        (1, 1, 1, GETDATE(), 1, 1, 10, 80, 100, 100, 10, 2, 1, 1, GETDATE(), 'test');
    SET IDENTITY_INSERT Siembras OFF;
END
""";

            await using var connection = new SqlConnection(_fixture.AdminConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync();
        }
    }
}
