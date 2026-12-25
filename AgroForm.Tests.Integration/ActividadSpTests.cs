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

        [Fact]
        public async Task GetLaboresByAsync_ConDosLicencias_AppSoloVeSuLicenciaYNoLeeLaAjena()
        {
            await using var admin = await OpenAdminAsync();
            var semilla = await SembrarLaboresDosLicenciasAsync(admin);
            try
            {
                var accessor = new TenantScopeAccessor();
                using var scope = accessor.BeginScope(
                    new TenantScope(1, semilla.IdCampania1, 1, "test", esSuperAdmin: false));
                await using var context = CrearContexto(accessor);

                var propios = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        1, semilla.IdCampania1)
                    .ToListAsync();
                var laborPropia = Assert.Single(propios);
                Assert.Equal(semilla.IdSiembra1, laborPropia.Id);
                Assert.Equal(semilla.IdLote1, laborPropia.IdLote);

                // Con contexto de licencia 1, pedir la licencia 2 no devuelve filas
                // (el SP filtra por @IdLicencia y además RLS oculta las filas ajenas).
                var ajenos = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        2, semilla.IdCampania2)
                    .ToListAsync();
                Assert.Empty(ajenos);

                var todosVisibles = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0",
                        1)
                    .ToListAsync();
                Assert.Contains(todosVisibles, l => l.Id == semilla.IdSiembra1);
                Assert.DoesNotContain(todosVisibles, l => l.Id == semilla.IdSiembra2);
            }
            finally
            {
                await LimpiarLaboresAsync(admin, semilla);
            }
        }

        [Fact]
        public async Task GetLaboresByAsync_ConSystemScope_SpFiltraPorIdLicenciaAunqueVeaAmbas()
        {
            await using var admin = await OpenAdminAsync();
            var semilla = await SembrarLaboresDosLicenciasAsync(admin);
            try
            {
                var accessor = new TenantScopeAccessor();
                using var scope = accessor.BeginSystemScope("test sp system scope");
                await using var context = CrearContexto(accessor);

                // System scope (login agroform_system, EsSistema=1) ve ambas licencias
                // en las tablas, pero el SP debe respetar @IdLicencia.
                var licencia2 = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        2, semilla.IdCampania2)
                    .ToListAsync();
                var labor2 = Assert.Single(licencia2);
                Assert.Equal(semilla.IdSiembra2, labor2.Id);
                Assert.Equal(semilla.IdLote2, labor2.IdLote);

                // La campaña de licencia 2 con @IdLicencia=1 no debe devolver nada:
                // demuestra que el filtro @IdLicencia del SP actúa más allá de RLS.
                var cruzado = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        1, semilla.IdCampania2)
                    .ToListAsync();
                Assert.Empty(cruzado);

                var licencia1 = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        1, semilla.IdCampania1)
                    .ToListAsync();
                var labor1 = Assert.Single(licencia1);
                Assert.Equal(semilla.IdSiembra1, labor1.Id);
                Assert.Equal(semilla.IdLote1, labor1.IdLote);

                var cruzado2 = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1",
                        2, semilla.IdCampania1)
                    .ToListAsync();
                Assert.Empty(cruzado2);

                var todasLicencia2 = await context.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0",
                        2)
                    .ToListAsync();
                Assert.Contains(todasLicencia2, l => l.Id == semilla.IdSiembra2);
                Assert.DoesNotContain(todasLicencia2, l => l.Id == semilla.IdSiembra1);
            }
            finally
            {
                await LimpiarLaboresAsync(admin, semilla);
            }
        }

        private sealed record DatosLicenciaLabor(
            int IdCampo, int IdCampania, int IdLote, int IdCultivo, int IdCiclo, int IdSiembra);

        private sealed record SemillaLabores(
            int IdTipoActividad,
            int IdMoneda,
            DatosLicenciaLabor Licencia1,
            DatosLicenciaLabor Licencia2)
        {
            public int IdCampania1 => Licencia1.IdCampania;
            public int IdLote1 => Licencia1.IdLote;
            public int IdSiembra1 => Licencia1.IdSiembra;
            public int IdCampania2 => Licencia2.IdCampania;
            public int IdLote2 => Licencia2.IdLote;
            public int IdSiembra2 => Licencia2.IdSiembra;
        }

        private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(_fixture.AppConnectionString)
                .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
                .Options;

            return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        }

        private async Task<SqlConnection> OpenAdminAsync()
        {
            var connection = new SqlConnection(_fixture.AdminConnectionString);
            await connection.OpenAsync();
            await using var context = connection.CreateCommand();
            context.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""";
            await context.ExecuteNonQueryAsync();
            return connection;
        }

        private static async Task<int> InsertScalarAsync(SqlConnection connection, string sql,
            params (string Nombre, object? Valor)[] parametros)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 60;
            foreach (var (nombre, valor) in parametros)
                command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }

        private async Task<SemillaLabores> SembrarLaboresDosLicenciasAsync(SqlConnection admin)
        {
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var idTipoActividad = await InsertScalarAsync(admin, """
INSERT INTO dbo.TiposActividad (Nombre, Icono, ColorIcono)
OUTPUT INSERTED.Id
VALUES (@Nombre, N'seeding', N'#198754');
""", ("@Nombre", $"Siembra SP {sufijo}"));

            var idMoneda = await InsertScalarAsync(admin, """
INSERT INTO dbo.Monedas (Codigo, Nombre, Simbolo)
OUTPUT INSERTED.Id
VALUES (@Codigo, @Nombre, N'$');
""", ("@Codigo", $"S{sufijo}"), ("@Nombre", $"Moneda SP {sufijo}"));

            async Task<DatosLicenciaLabor> CrearPorLicenciaAsync(int idLicencia)
            {
                var idCampo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 0, 0);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Campo SP {sufijo}-{idLicencia}"));

                var idCampania = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Campania SP {sufijo}-{idLicencia}"));

                var idLote = await InsertScalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, @IdCampo, @IdCampania);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Lote SP {sufijo}-{idLicencia}"),
                    ("@IdCampo", idCampo), ("@IdCampania", idCampania));

                var idCultivo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Cultivos (Nombre, IdLicencia, Activo)
OUTPUT INSERTED.Id
VALUES (@Nombre, @IdLicencia, 1);
""", ("@Nombre", $"Cultivo SP {sufijo}-{idLicencia}"), ("@IdLicencia", idLicencia));

                var idCiclo = await InsertScalarAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, Epoca, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @IdLote, @IdCultivo, @IdCampania, 1, GETDATE());
""", ("@IdLicencia", idLicencia), ("@IdLote", idLote), ("@IdCultivo", idCultivo),
                    ("@IdCampania", idCampania));

                var idSiembra = await InsertScalarAsync(admin, """
INSERT INTO dbo.Siembras
    (IdCampania, IdLicencia, Fecha, IdLote, IdTipoActividad, Superficie, Densidad,
     Costo, CostoARS, CostoUSD, IdCultivo, IdMoneda, IdCicloCultivo,
     RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdCampania, @IdLicencia, GETDATE(), @IdLote, @IdTipoActividad, 10, 80,
     100, 100, 10, @IdCultivo, @IdMoneda, @IdCicloCultivo, GETDATE(), @Responsable);
""", ("@IdCampania", idCampania), ("@IdLicencia", idLicencia), ("@IdLote", idLote),
                    ("@IdTipoActividad", idTipoActividad), ("@IdCultivo", idCultivo),
                    ("@IdMoneda", idMoneda), ("@IdCicloCultivo", idCiclo),
                    ("@Responsable", $"sp-{sufijo}"));

                return new DatosLicenciaLabor(idCampo, idCampania, idLote, idCultivo, idCiclo, idSiembra);
            }

            var l1 = await CrearPorLicenciaAsync(1);
            var l2 = await CrearPorLicenciaAsync(2);
            return new SemillaLabores(idTipoActividad, idMoneda, l1, l2);
        }

        private static async Task LimpiarLaboresAsync(SqlConnection admin, SemillaLabores s)
        {
            await using var command = admin.CreateCommand();
            command.CommandText = """
DELETE FROM dbo.Siembras WHERE Id IN (@S1, @S2);
DELETE FROM dbo.CicloCultivos WHERE Id IN (@CC1, @CC2);
DELETE FROM dbo.Lotes WHERE Id IN (@L1, @L2);
DELETE FROM dbo.Campos WHERE Id IN (@C1, @C2);
DELETE FROM dbo.Campanias WHERE Id IN (@K1, @K2);
DELETE FROM dbo.Cultivos WHERE Id IN (@Cu1, @Cu2);
DELETE FROM dbo.Monedas WHERE Id = @Moneda;
DELETE FROM dbo.TiposActividad WHERE Id = @Tipo;
""";
            command.Parameters.AddWithValue("@S1", s.Licencia1.IdSiembra);
            command.Parameters.AddWithValue("@S2", s.Licencia2.IdSiembra);
            command.Parameters.AddWithValue("@CC1", s.Licencia1.IdCiclo);
            command.Parameters.AddWithValue("@CC2", s.Licencia2.IdCiclo);
            command.Parameters.AddWithValue("@L1", s.Licencia1.IdLote);
            command.Parameters.AddWithValue("@L2", s.Licencia2.IdLote);
            command.Parameters.AddWithValue("@C1", s.Licencia1.IdCampo);
            command.Parameters.AddWithValue("@C2", s.Licencia2.IdCampo);
            command.Parameters.AddWithValue("@K1", s.Licencia1.IdCampania);
            command.Parameters.AddWithValue("@K2", s.Licencia2.IdCampania);
            command.Parameters.AddWithValue("@Cu1", s.Licencia1.IdCultivo);
            command.Parameters.AddWithValue("@Cu2", s.Licencia2.IdCultivo);
            command.Parameters.AddWithValue("@Moneda", s.IdMoneda);
            command.Parameters.AddWithValue("@Tipo", s.IdTipoActividad);
            command.CommandTimeout = 60;
            await command.ExecuteNonQueryAsync();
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
