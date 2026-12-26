using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Crea una base descartable en SQL Server, ejecuta los scripts reales y deja
/// un login de aplicación sin ownership para probar RLS.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string DefaultAdminConnection =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True;Encrypt=False";

    private readonly string _adminConnectionString =
        Environment.GetEnvironmentVariable("AGROFORM_SQL_ADMIN_CONNECTION") ?? DefaultAdminConnection;

    private readonly string _databaseName = "AgroForm_Test_" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _loginName = "agroform_app_test_" + Guid.NewGuid().ToString("N")[..8];
    // Claves aleatorias y sin relación con el nombre de la cuenta: con
    // CHECK_POLICY = ON la política de SQL Server rechaza claves que
    // contengan el nombre del login.
    private readonly string _loginPassword = Guid.NewGuid().ToString("N") + "Aa1!";
    private readonly string _systemLogin = "agroform_system_test_" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _systemPassword = Guid.NewGuid().ToString("N") + "Bb2!";

    private string ServerName => new SqlConnectionStringBuilder(_adminConnectionString).DataSource;

    public string LoginName => _loginName;

    /// <summary>
    /// Nombre del rol de aplicación; el script RLS lo deriva del login
    /// reemplazado (agroform_app_role → &lt;login&gt;_role).
    /// </summary>
    public string AppRoleName => _loginName + "_role";

    private string MasterConnectionString =>
        new SqlConnectionStringBuilder(_adminConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;

    public string AppConnectionString =>
        new SqlConnectionStringBuilder
        {
            DataSource = ServerName,
            InitialCatalog = _databaseName,
            UserID = _loginName,
            Password = _loginPassword,
            TrustServerCertificate = true,
            Encrypt = false
        }.ConnectionString;

    public string AdminConnectionString =>
        new SqlConnectionStringBuilder(MasterConnectionString)
        {
            InitialCatalog = _databaseName
        }.ConnectionString;

    public string SystemConnectionString =>
        new SqlConnectionStringBuilder
        {
            DataSource = ServerName,
            InitialCatalog = _databaseName,
            UserID = _systemLogin,
            Password = _systemPassword,
            TrustServerCertificate = true,
            Encrypt = false
        }.ConnectionString;

    public async Task InitializeAsync()
    {
        await ExecuteOnMasterAsync($"CREATE DATABASE [{_databaseName}];");

        var baseScript = ReadScript("base_datos.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal);

        await ExecuteScriptAsync(_adminConnectionString, baseScript);

        var migrationScript = ReadScript("migracion_2026_12.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal);
        await ExecuteScriptAsync(_adminConnectionString, migrationScript);

        // Fase 2: aplicar la migración incremental también en la base descartable
        // para validar sintaxis/idempotencia junto al esquema base actualizado.
        var migrationFase2 = ReadScript("migracion_2027_04.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal);
        await ExecuteScriptAsync(_adminConnectionString, migrationFase2);

        var appLoginExists = await LoginExistsAsync(_loginName);
        var systemLoginExists = await LoginExistsAsync(_systemLogin);

        await ExecuteScriptAsync(_adminConnectionString, ConstruirScriptRls());

        // El script RLS crea ambos logins con CHECK_POLICY = ON y las claves
        // aleatorias de esta corrida. Si el login quedó de una ejecución
        // anterior, el script no rota la clave: la fijamos acá y lo
        // habilitamos. DisposeAsync elimina ambos logins.
        if (appLoginExists)
        {
            await ExecuteOnMasterAsync($"""
ALTER LOGIN [{_loginName}] WITH PASSWORD = N'{_loginPassword}', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
ALTER LOGIN [{_loginName}] ENABLE;
""");
        }

        if (systemLoginExists)
        {
            await ExecuteOnMasterAsync($"""
ALTER LOGIN [{_systemLogin}] WITH PASSWORD = N'{_systemPassword}', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
ALTER LOGIN [{_systemLogin}] ENABLE;
""");
        }

        var fkScript = ReadScript("fks_compuestas.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal);
        await ExecuteScriptAsync(_adminConnectionString, fkScript);

        var indexScript = ReadScript("IX_indices.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal);
        await ExecuteScriptAsync(_adminConnectionString, indexScript);

        var spScript = ReadScript("sp_labores.sql");
        await ExecuteScriptAsync(AdminConnectionString, spScript);

        await SeedAsync();
    }

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();

        try
        {
            await ExecuteOnMasterAsync($@"
IF DB_ID(N'{_databaseName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{_databaseName}];
END");

            await ExecuteOnMasterAsync($@"
IF SUSER_ID(N'{_loginName}') IS NOT NULL
    DROP LOGIN [{_loginName}];
IF SUSER_ID(N'{_systemLogin}') IS NOT NULL
    DROP LOGIN [{_systemLogin}];");
        }
        catch
        {
            // La limpieza no debe ocultar el resultado del test.
        }
    }

    private async Task SeedAsync()
    {
        const string sql = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
SET IDENTITY_INSERT Licencias ON;
INSERT INTO Licencias (Id, RazonSocial, Activo) VALUES (1, 'Licencia 1', 1), (2, 'Licencia 2', 1);
SET IDENTITY_INSERT Licencias OFF;

SET IDENTITY_INSERT Campanias ON;
INSERT INTO Campanias (Id, IdLicencia, EstadosCampania, Nombre, FechaInicio)
VALUES (1, 1, 1, 'Campaña 1', GETDATE()), (2, 2, 1, 'Campaña 2', GETDATE());
SET IDENTITY_INSERT Campanias OFF;

SET IDENTITY_INSERT Campos ON;
INSERT INTO Campos (Id, IdLicencia, Nombre, Latitud, Longitud)
VALUES (1, 1, 'Campo propio', 0, 0), (2, 2, 'Campo ajeno', 0, 0);
SET IDENTITY_INSERT Campos OFF;

INSERT INTO Catalogos (Tipo, Nombre, IdLicencia, Activo)
VALUES (1, 'Catálogo global', NULL, 1), (1, 'Catálogo propio', 1, 1), (1, 'Catálogo ajeno', 2, 1);

INSERT INTO Cultivos (Nombre, IdLicencia, Activo)
VALUES ('Cultivo global', NULL, 1), ('Cultivo propio', 1, 1), ('Cultivo ajeno', 2, 1);

INSERT INTO Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
VALUES
    (1, 'Usuario 1', 'u1@test.local', 2, 1, 'hash', 0x00, 0),
    (2, 'Usuario 2', 'u2@test.local', 2, 1, 'hash', 0x00, 0),
    (NULL, 'SuperAdmin', 'root@test.local', 1, 1, 'hash', 0x00, 1);

INSERT INTO Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
VALUES (1, 'Lote propio', 1, 1), (2, 'Lote ajeno', 2, 2);
""";

        await ExecuteScriptAsync(AdminConnectionString, sql);
    }

    /// <summary>
    /// Reejecuta el script real de RLS sobre la base descartable del fixture
    /// para verificar que sigue siendo idempotente.
    /// </summary>
    public async Task ReaplicarRlsMultitenancyAsync()
        => await ExecuteScriptAsync(_adminConnectionString, ConstruirScriptRls());

    private string ConstruirScriptRls()
        => ReadScript("rls_multitenancy.sql")
            .Replace("AgroForm", _databaseName, StringComparison.Ordinal)
            .Replace("agroform_app", _loginName, StringComparison.Ordinal)
            .Replace("N'agroform_system'", $"N'{_systemLogin}'", StringComparison.Ordinal)
            .Replace("CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR", _loginPassword, StringComparison.Ordinal)
            .Replace("CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR", _systemPassword, StringComparison.Ordinal);

    private static string ReadScript(string fileName)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null)
        {
            var candidate = Path.Combine(root.FullName, "Script SQL", fileName);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            root = root.Parent;
        }

        throw new FileNotFoundException($"No se encontró Script SQL/{fileName}");
    }

    private async Task<bool> LoginExistsAsync(string login)
    {
        await using var connection = new SqlConnection(MasterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT CASE WHEN SUSER_ID(@login) IS NULL THEN 0 ELSE 1 END;
""";
        command.Parameters.AddWithValue("@login", login);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
    }

    private async Task ExecuteOnMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(MasterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task ExecuteScriptAsync(string connectionString, string script)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var batches = Regex.Split(script, @"(?im)^\s*GO\s*$")
            .Where(b => !string.IsNullOrWhiteSpace(b));

        foreach (var batch in batches)
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = batch;
                command.CommandTimeout = 120;
                await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Falló un batch del script ({batch.Trim()[..Math.Min(200, batch.Trim().Length)]}...).",
                    ex);
            }
        }
    }
}

[CollectionDefinition("SqlServer")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;

// Fase 2: base descartable propia para no contaminar la semilla de la suite histórica.
[CollectionDefinition("SqlServerFase2")]
public sealed class SqlServerFase2Collection : ICollectionFixture<SqlServerFixture>;
