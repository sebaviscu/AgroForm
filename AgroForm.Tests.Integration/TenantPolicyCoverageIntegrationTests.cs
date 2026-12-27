using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Contrato estructural entre el modelo EF y la política RLS de SQL Server:
/// toda entidad de tenancy (estricta, opcional o de visibilidad) y las globales
/// sensibles (Licencias/EmailEnviado) deben tener FILTER + BLOCK de
/// INSERT/UPDATE/DELETE en TenantPolicy, y los grants del rol de aplicación
/// deben seguir siendo mínimos. La idempotencia de la reaplicación del script
/// está cubierta por RlsGlobalesSensiblesIntegrationTests
/// (ReaplicarRlsMultitenancy_EsIdempotenteYMantienePoliticas).
/// </summary>
[Collection("SqlServer")]
public sealed class TenantPolicyCoverageIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public TenantPolicyCoverageIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static readonly Type[] Exclusiones =
    {
        typeof(UserAuth),
        typeof(TenantScope)
    };

    // Globales sensibles que este plan protege con RLS (además de las
    // entidades de tenancy estrictas/opcionales/de visibilidad).
    private static readonly HashSet<string> GlobalesSensiblesConRls =
        new(StringComparer.OrdinalIgnoreCase) { "Licencias", "EmailEnviado", "MensajesWebhookWhatsApp" };

    // Allowlist explícita de entidades IGlobalEntity que legítimamente NO
    // tienen RLS. Cualquier tabla global nueva (o un cambio de categoría)
    // debe revisarse y justificarse acá de forma deliberada.
    private static readonly Dictionary<string, string> GlobalesSinRlsPermitidas =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["PlanesLicencia"] = "catálogo global de planes compartido por todas las licencias",
            ["Monedas"] = "catálogo global compartido (monedas)",
            ["TiposActividad"] = "catálogo global compartido (tipos de actividad)",
            ["UnidadesMedida"] = "catálogo global compartido (unidades de medida)",
            ["CamposLaborUnidad"] = "catálogo global compartido (compatibilidad labor/unidad)",
            ["CamposLaborUnidadPermitida"] = "catálogo global compartido (compatibilidad labor/unidad)",
            ["PreciosMercadoGrano"] = "catálogo global compartido (precios de mercado)",
            ["EventosWebhookMercadoPago"] = "global sensible fuera del alcance de la Ola 1; se mantiene explícito para futura política",
            ["AuditoriaAdmin"] = "global sensible fuera del alcance de la Ola 1; se mantiene explícito para futura política"
        };

    private static AppDbContext CreateModelContext()
    {
        // El proyecto de integración sólo referencia el provider SqlServer; no
        // se abre ninguna conexión para construir el modelo EF.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=AgroForm_ModelOnly;Integrated Security=True;TrustServerCertificate=True;Encrypt=False")
            .Options;

        return new AppDbContext(
            options,
            NullLogger<AppDbContext>.Instance,
            new TenantScopeAccessor());
    }

    private static bool EsEntidadPersistida(IReadOnlyEntityType tipo)
        => !tipo.IsOwned()
           && tipo.FindPrimaryKey() != null
           && tipo.ClrType.IsClass
           && !tipo.ClrType.IsAbstract
           && !Exclusiones.Contains(tipo.ClrType);

    private static HashSet<string> TablasDelModelo<TContrato>()
    {
        using var context = CreateModelContext();
        return context.Model.GetEntityTypes()
            .Where(EsEntidadPersistida)
            .Where(t => typeof(TContrato).IsAssignableFrom(t.ClrType))
            .Select(t => t.GetTableName())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static HashSet<string> TablasDeTenancyDelModelo()
    {
        var tablas = TablasDelModelo<ITenantEntity>();
        tablas.UnionWith(TablasDelModelo<IOptionalTenantEntity>());
        tablas.UnionWith(TablasDelModelo<ILicenciaVisibility>());
        return tablas;
    }

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private sealed record Predicado(
        string Tabla,
        int Tipo,
        int Operacion,
        string Definicion);

    private static async Task<List<Predicado>> LeerPredicadosAsync(SqlConnection connection)
    {
        var predicados = new List<Predicado>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT OBJECT_NAME(p.target_object_id),
       CAST(p.predicate_type AS INT),
       CAST(ISNULL(p.operation, 0) AS INT),
       p.predicate_definition
FROM sys.security_predicates p
INNER JOIN sys.security_policies pol ON pol.object_id = p.object_id
WHERE pol.name = N'TenantPolicy'
  AND pol.is_enabled = 1;
""";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            predicados.Add(new Predicado(
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.IsDBNull(3) ? string.Empty : reader.GetString(3)));
        }
        return predicados;
    }

    [Fact]
    public async Task TenantPolicy_ExisteHabilitadaYCubreTodasLasTablasDeTenancyYGlobalesSensibles()
    {
        var tablasEsperadas = TablasDeTenancyDelModelo();
        tablasEsperadas.UnionWith(GlobalesSensiblesConRls);
        Assert.NotEmpty(tablasEsperadas);

        await using var admin = await OpenAdminAsync();

        await using (var policyCommand = admin.CreateCommand())
        {
            policyCommand.CommandText = """
SELECT COUNT(*)
FROM sys.security_policies
WHERE name = N'TenantPolicy' AND is_enabled = 1;
""";
            Assert.Equal(1L, Convert.ToInt64(await policyCommand.ExecuteScalarAsync()));
        }

        var predicados = await LeerPredicadosAsync(admin);
        var porTabla = predicados
            .GroupBy(p => p.Tabla, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var faltantes = new List<string>();
        foreach (var tabla in tablasEsperadas.OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
        {
            if (!porTabla.TryGetValue(tabla, out var lista))
            {
                faltantes.Add($"{tabla}: sin predicados en TenantPolicy");
                continue;
            }

            var filtros = lista.Where(p => p.Tipo == 0).ToList();
            var blocks = lista.Where(p => p.Tipo == 1).ToList();

            if (filtros.Count == 0)
                faltantes.Add($"{tabla}: sin FILTER predicate");
            if (filtros.Count > 1)
                faltantes.Add($"{tabla}: {filtros.Count} FILTER predicates (se esperaba 1)");

            var operaciones = blocks.Select(b => b.Operacion).OrderBy(o => o).ToList();
            if (!operaciones.SequenceEqual(new[] { 1, 2, 4 }))
            {
                faltantes.Add(
                    $"{tabla}: BLOCK operations [{string.Join(",", operaciones)}], se esperaba [1,2,4] (INSERT/UPDATE/DELETE)");
            }

            // Predicados con la función equivocada también son una regresión:
            // Licencias debe usar lectura/write de licencia y EmailEnviado sólo sistema.
            if (tabla.Equals("Licencias", StringComparison.OrdinalIgnoreCase))
            {
                if (filtros.Any(f => !f.Definicion.Contains("fn_LicenciaReadPredicate", StringComparison.OrdinalIgnoreCase)))
                    faltantes.Add("Licencias: FILTER no usa fn_LicenciaReadPredicate");
                if (blocks.Any(b => !b.Definicion.Contains("fn_LicenciaWritePredicate", StringComparison.OrdinalIgnoreCase)))
                    faltantes.Add("Licencias: BLOCK no usa fn_LicenciaWritePredicate");
            }
            else if (tabla.Equals("EmailEnviado", StringComparison.OrdinalIgnoreCase)
                || tabla.Equals("MensajesWebhookWhatsApp", StringComparison.OrdinalIgnoreCase))
            {
                if (filtros.Any(f => !f.Definicion.Contains("fn_SystemOnlyPredicate", StringComparison.OrdinalIgnoreCase)))
                    faltantes.Add($"{tabla}: FILTER no usa fn_SystemOnlyPredicate");
                if (blocks.Any(b => !b.Definicion.Contains("fn_SystemOnlyPredicate", StringComparison.OrdinalIgnoreCase)))
                    faltantes.Add($"{tabla}: BLOCK no usa fn_SystemOnlyPredicate");
            }
        }

        Assert.True(faltantes.Count == 0,
            "Cobertura RLS incompleta en TenantPolicy:" + Environment.NewLine + string.Join(Environment.NewLine, faltantes));
    }

    [Fact]
    public async Task GlobalesSinRls_CoincidenConLaAllowlistJustificadaYNoTienenPredicados()
    {
        var globales = TablasDelModelo<IGlobalEntity>();
        var globalesNoCubiertas = globales
            .Where(t => !GlobalesSensiblesConRls.Contains(t))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var noPermitidas = globalesNoCubiertas
            .Where(t => !GlobalesSinRlsPermitidas.ContainsKey(t))
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.True(noPermitidas.Count == 0,
            "Estas entidades globales no tienen RLS ni están en la allowlist justificada: "
            + string.Join(", ", noPermitidas));

        var obsoletas = GlobalesSinRlsPermitidas.Keys
            .Where(t => !globalesNoCubiertas.Contains(t))
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.True(obsoletas.Count == 0,
            "La allowlist de globales sin RLS tiene entradas obsoletas: "
            + string.Join(", ", obsoletas));

        await using var admin = await OpenAdminAsync();
        var predicados = await LeerPredicadosAsync(admin);
        var conPredicado = predicados
            .Select(p => p.Tabla)
            .Where(tabla => globalesNoCubiertas.Contains(tabla))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.True(conPredicado.Count == 0,
            "Estas globales están en la allowlist sin RLS pero TenantPolicy las filtra: "
            + string.Join(", ", conPredicado));
    }

    [Fact]
    public async Task Grants_AppRole_MinimosYSinDmlEnGlobalesSensibles()
    {
        // La matriz efectiva del login de aplicación ya está cubierta por
        // ApiKeyIntegrationTests.Grants_T2_4_AppSoloTieneDmlEnTablasDeTenantYLecturaDeCatalogos.
        // Acá se inspeccionan los permisos directos del ROL para detectar
        // grants/denies residuales que la verificación efectiva podría ocultar.
        await using var admin = await OpenAdminAsync();

        async Task<long> CountPermissionAsync(string sql, params (string Nombre, object Valor)[] parametros)
        {
            await using var command = admin.CreateCommand();
            command.CommandText = sql;
            foreach (var (nombre, valor) in parametros)
                command.Parameters.AddWithValue(nombre, valor);
            var value = await command.ExecuteScalarAsync();
            return value is null or DBNull ? 0 : Convert.ToInt64(value);
        }

        const string basePermisos = """
SELECT COUNT(*)
FROM sys.database_permissions dp
INNER JOIN sys.database_principals pr ON pr.principal_id = dp.grantee_principal_id
WHERE pr.name = @Rol
  AND {0}
""";

        // Sin DML a nivel de esquema dbo (sólo EXECUTE está permitido).
        foreach (var permiso in new[] { "SELECT", "INSERT", "UPDATE", "DELETE" })
        {
            Assert.Equal(0, await CountPermissionAsync(
                string.Format(basePermisos, "dp.class = 3 AND dp.major_id = SCHEMA_ID(N'dbo') AND dp.permission_name = @Permiso AND dp.state IN (N'G', N'W')"),
                ("@Rol", _fixture.AppRoleName), ("@Permiso", permiso)));
        }

        // Licencias: SELECT otorgado; nada de INSERT/UPDATE/DELETE.
        foreach (var permiso in new[] { "INSERT", "UPDATE", "DELETE" })
        {
            Assert.Equal(0, await CountPermissionAsync(
                string.Format(basePermisos, "dp.class = 1 AND dp.major_id = OBJECT_ID(N'dbo.Licencias') AND dp.permission_name = @Permiso AND dp.state IN (N'G', N'W')"),
                ("@Rol", _fixture.AppRoleName), ("@Permiso", permiso)));
        }
        Assert.Equal(1, await CountPermissionAsync(
            string.Format(basePermisos, "dp.class = 1 AND dp.major_id = OBJECT_ID(N'dbo.Licencias') AND dp.permission_name = N'SELECT' AND dp.state = N'G'"),
            ("@Rol", _fixture.AppRoleName)));

        // EmailEnviado: sin ningún permiso directo para el rol de aplicación.
        Assert.Equal(0, await CountPermissionAsync(
            string.Format(basePermisos, "dp.class = 1 AND dp.major_id = OBJECT_ID(N'dbo.EmailEnviado')"),
            ("@Rol", _fixture.AppRoleName)));

        // Metadata necesaria para que la guardia runtime lea sys.security_policies.
        Assert.Equal(1, await CountPermissionAsync(
            string.Format(basePermisos, "dp.class = 0 AND dp.permission_name = N'VIEW DEFINITION' AND dp.state = N'G'"),
            ("@Rol", _fixture.AppRoleName)));
    }
}
