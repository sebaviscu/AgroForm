using System.Text.RegularExpressions;
using AgroForm.Model;
using Microsoft.Data.SqlClient;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class LluviaAutomaticaSqlTests
{
    private readonly SqlServerFixture _fixture;

    public LluviaAutomaticaSqlTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Esquema_RegistrosClima_ColumnasLluviaAutomatica()
    {
        await using var connection = await OpenAdminAsync();
        var columnas = await ReadColumnasAsync(connection, "RegistrosClima");

        AssertColumna(columnas, "IdCampania", "int", nullable: true);
        AssertColumna(columnas, "Origen", "tinyint", nullable: false);
        AssertColumna(columnas, "Fuente", "nvarchar", nullable: true, maxLength: 50);
        AssertColumna(columnas, "ClaveExterna", "nvarchar", nullable: true, maxLength: 100);
        AssertColumna(columnas, "Confirmado", "bit", nullable: false);
    }

    [Fact]
    public async Task Esquema_Notificaciones_ColumnasYFksDeTenant()
    {
        await using var connection = await OpenAdminAsync();

        var existeTabla = await ScalarLongAsync(connection, null, """
SELECT CASE WHEN OBJECT_ID(N'dbo.Notificaciones', N'U') IS NULL THEN 0 ELSE 1 END;
""");
        Assert.Equal(1, existeTabla);

        var columnas = await ReadColumnasAsync(connection, "Notificaciones");
        AssertColumna(columnas, "Id", "int", nullable: false);
        AssertColumna(columnas, "IdLicencia", "int", nullable: false);
        AssertColumna(columnas, "IdUsuario", "int", nullable: false);
        AssertColumna(columnas, "Tipo", "int", nullable: false);
        AssertColumna(columnas, "FechaReferencia", "datetime", nullable: false);
        AssertColumna(columnas, "Mensaje", "nvarchar", nullable: true, maxLength: 500);
        AssertColumna(columnas, "Leida", "bit", nullable: false);
        AssertColumna(columnas, "FechaLeida", "datetime", nullable: true);
        AssertColumna(columnas, "RegistrationDate", "datetime", nullable: true);
        AssertColumna(columnas, "RegistrationUser", "nvarchar", nullable: true, maxLength: 150);
        AssertColumna(columnas, "ModificationDate", "datetime", nullable: true);
        AssertColumna(columnas, "ModificationUser", "nvarchar", nullable: true, maxLength: 150);

        var fks = await ReadFksAsync(connection, "Notificaciones");

        Assert.True(fks.TryGetValue("FK_Notificaciones_Licencias", out var fkLicencias),
            "Falta FK_Notificaciones_Licencias.");
        Assert.Equal("Licencias", fkLicencias!.TablaReferenciada);
        Assert.Equal("CASCADE", fkLicencias.AccionBorrado);

        Assert.True(fks.TryGetValue("FK_Notificaciones_Usuarios", out var fkUsuarios),
            "Falta FK_Notificaciones_Usuarios.");
        Assert.Equal("Usuarios", fkUsuarios!.TablaReferenciada);
        Assert.Equal("NO_ACTION", fkUsuarios.AccionBorrado);
    }

    [Fact]
    public async Task Esquema_IndicesLluviaAutomatica_YFksCompuestas()
    {
        await using var connection = await OpenAdminAsync();

        var indicesRegistros = await ReadIndicesAsync(connection, "RegistrosClima");
        Assert.True(indicesRegistros.TryGetValue("UX_RegistrosClima_ClaveExterna", out var uxClaveExterna),
            "Falta UX_RegistrosClima_ClaveExterna.");
        Assert.True(uxClaveExterna!.Unico);
        Assert.True(uxClaveExterna.TieneFiltro);
        Assert.True(indicesRegistros.ContainsKey("IX_RegistrosClima_IdCampo_Fecha"));
        Assert.True(indicesRegistros.ContainsKey("IX_RegistrosClima_IdLicencia"));

        var indicesNotificaciones = await ReadIndicesAsync(connection, "Notificaciones");
        Assert.True(
            indicesNotificaciones.TryGetValue("UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia", out var uxNotificaciones),
            "Falta UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia.");
        Assert.True(uxNotificaciones!.Unico);
        Assert.False(uxNotificaciones.TieneFiltro);
        Assert.True(indicesNotificaciones.ContainsKey("IX_Notificaciones_IdLicencia"));
        Assert.True(indicesNotificaciones.ContainsKey("IX_Notificaciones_IdUsuario_Leida"));

        var fksRegistros = await ReadFksAsync(connection, "RegistrosClima");
        Assert.True(fksRegistros.ContainsKey("FK_RegistrosClima_Campos_Tenant"));
        Assert.True(fksRegistros.ContainsKey("FK_RegistrosClima_Campanias_Tenant"));
    }

    [Fact]
    public async Task MigracionIncremental_SePuedeReaplicarSinErrores()
    {
        var script = ReadScript("migracion_2026_12.sql");
        var builder = new SqlConnectionStringBuilder(_fixture.AdminConnectionString);
        script = script.Replace("AgroForm", builder.InitialCatalog, StringComparison.Ordinal);

        await using var connection = await OpenAdminAsync();
        await ExecuteScriptAsync(connection, script);

        var idCampaniaNullable = await ScalarLongAsync(connection, null, """
SELECT CAST(is_nullable AS INT)
FROM sys.columns
WHERE object_id = OBJECT_ID(N'dbo.RegistrosClima') AND name = N'IdCampania';
""");
        Assert.Equal(1, idCampaniaNullable);
    }

    [Fact]
    public async Task MigracionIncremental_DesdeEsquemaPrevio_ActualizaRegistrosClimaYCreaNotificaciones()
    {
        var dbName = "AgroForm_MigLluvia_" + Guid.NewGuid().ToString("N")[..8];
        var masterConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;
        var tempConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = dbName
        }.ConnectionString;

        try
        {
            await using (var master = new SqlConnection(masterConnectionString))
            {
                await master.OpenAsync();
                await ExecuteAsync(master, null, $"CREATE DATABASE [{dbName}];");
            }

            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();

                // Esquema anterior a la lluvia automática: RegistrosClima con
                // IdCampania NOT NULL y sin columnas nuevas; no existe Notificaciones.
                await ExecuteAsync(connection, null, """
CREATE TABLE dbo.Licencias (
    Id INT NOT NULL PRIMARY KEY
);
CREATE TABLE dbo.Usuarios (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NULL,
    Email NVARCHAR(256) NOT NULL,
    EmailConfirmed BIT NOT NULL CONSTRAINT DF_Usuarios_EmailConfirmed DEFAULT 0
);
CREATE TABLE dbo.Cultivos (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NULL
);
CREATE TABLE dbo.EstadosFenologicos (
    Id INT NOT NULL PRIMARY KEY,
    IdCultivo INT NOT NULL
);
CREATE TABLE dbo.Lotes (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL
);
CREATE TABLE dbo.LotesGeometria (
    Id INT NOT NULL PRIMARY KEY,
    IdLote INT NOT NULL
);
-- La migración agrega ResumenAcopioJson (sección 6); la tabla debe existir en el esquema previo.
CREATE TABLE dbo.ReporteCierreCampania (
    Id INT NOT NULL PRIMARY KEY
);
CREATE TABLE dbo.RegistrosClima (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL,
    IdCampania INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Milimetros DECIMAL(10,2) NOT NULL,
    IdCampo INT NOT NULL,
    TipoClima INT NOT NULL,
    Observaciones NVARCHAR(MAX) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);
INSERT INTO dbo.Licencias (Id) VALUES (1);
INSERT INTO dbo.Usuarios (IdLicencia, Email) VALUES (1, N'legacy@test.local');
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima, RegistrationDate, RegistrationUser)
VALUES
    (1, 1, '2026-12-20', 12.4, 1, 0, GETDATE(), N'legacy');
""");

                var script = ReadScript("migracion_2026_12.sql")
                    .Replace("AgroForm", dbName, StringComparison.Ordinal);

                await ExecuteScriptAsync(connection, script);
                // La migración deja NOCOUNT ON en la sesión; restaurarlo para medir filas afectadas.
                await ExecuteAsync(connection, null, "SET NOCOUNT OFF; SET XACT_ABORT OFF;");

                var columnas = await ReadColumnasAsync(connection, "RegistrosClima");
                AssertColumna(columnas, "IdCampania", "int", nullable: true);
                AssertColumna(columnas, "Origen", "tinyint", nullable: false);
                AssertColumna(columnas, "Fuente", "nvarchar", nullable: true, maxLength: 50);
                AssertColumna(columnas, "ClaveExterna", "nvarchar", nullable: true, maxLength: 100);
                AssertColumna(columnas, "Confirmado", "bit", nullable: false);

                var defaultsOrigenConfirmado = await ScalarLongAsync(connection, null, """
SELECT COUNT(*)
FROM sys.default_constraints dc
INNER JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'dbo.RegistrosClima')
  AND ((c.name = N'Origen' AND dc.name = N'DF_RegistrosClima_Origen')
    OR (c.name = N'Confirmado' AND dc.name = N'DF_RegistrosClima_Confirmado'));
""");
                Assert.Equal(2, defaultsOrigenConfirmado);

                // La fila existente conservó sus datos y recibió los defaults de las columnas nuevas.
                var filaLegacy = await ScalarLongAsync(connection, null, """
SELECT COUNT(*)
FROM dbo.RegistrosClima
WHERE IdLicencia = 1 AND IdCampania = 1 AND Fecha = '2026-12-20'
  AND Milimetros = 12.4 AND IdCampo = 1 AND TipoClima = 0
  AND Origen = 0 AND Confirmado = 0
  AND Fuente IS NULL AND ClaveExterna IS NULL;
""");
                Assert.Equal(1, filaLegacy);

                var existeNotificaciones = await ScalarLongAsync(connection, null, """
SELECT CASE WHEN OBJECT_ID(N'dbo.Notificaciones', N'U') IS NULL THEN 0 ELSE 1 END;
""");
                Assert.Equal(1, existeNotificaciones);

                var columnasNotificaciones = await ReadColumnasAsync(connection, "Notificaciones");
                AssertColumna(columnasNotificaciones, "IdLicencia", "int", nullable: false);
                AssertColumna(columnasNotificaciones, "IdUsuario", "int", nullable: false);
                AssertColumna(columnasNotificaciones, "Tipo", "int", nullable: false);
                AssertColumna(columnasNotificaciones, "FechaReferencia", "datetime", nullable: false);
                AssertColumna(columnasNotificaciones, "Mensaje", "nvarchar", nullable: true, maxLength: 500);
                AssertColumna(columnasNotificaciones, "Leida", "bit", nullable: false);
                AssertColumna(columnasNotificaciones, "FechaLeida", "datetime", nullable: true);

                var fksNotificaciones = await ReadFksAsync(connection, "Notificaciones");
                Assert.True(fksNotificaciones.TryGetValue("FK_Notificaciones_Licencias", out var fkLicencias),
                    "Falta FK_Notificaciones_Licencias en la migración.");
                Assert.Equal("Licencias", fkLicencias!.TablaReferenciada);
                Assert.Equal("CASCADE", fkLicencias.AccionBorrado);
                Assert.True(fksNotificaciones.TryGetValue("FK_Notificaciones_Usuarios", out var fkUsuarios),
                    "Falta FK_Notificaciones_Usuarios en la migración.");
                Assert.Equal("Usuarios", fkUsuarios!.TablaReferenciada);
                Assert.Equal("NO_ACTION", fkUsuarios.AccionBorrado);

                // Tras migrar, IdCampania admite NULL y las nuevas columnas/avisos operan.
                var insertados = await ExecuteAsync(connection, null, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima, Origen, Fuente, ClaveExterna, Confirmado)
VALUES
    (1, NULL, '2026-12-21', 3.2, 1, 0, 1, N'Open-Meteo', N'openmeteo:test:mig:2026-12-21', 0);
INSERT INTO dbo.Notificaciones (IdLicencia, IdUsuario, Tipo, FechaReferencia, Mensaje)
VALUES (1, 1, 1, '2026-12-20', N'Aviso migrado');
""");
                Assert.Equal(2, insertados);

                var filaNueva = await ScalarLongAsync(connection, null, """
SELECT COUNT(*)
FROM dbo.RegistrosClima
WHERE IdLicencia = 1 AND IdCampania IS NULL AND Fecha = '2026-12-21'
  AND ClaveExterna = N'openmeteo:test:mig:2026-12-21' AND Origen = 1 AND Confirmado = 0;
""");
                Assert.Equal(1, filaNueva);

                // Reaplicar la migración sobre el esquema ya migrado no falla ni duplica datos.
                await ExecuteScriptAsync(connection, script);

                Assert.Equal(2, await ScalarLongAsync(connection, null,
                    "SELECT COUNT(*) FROM dbo.RegistrosClima;"));
                Assert.Equal(1, await ScalarLongAsync(connection, null, """
SELECT CAST(is_nullable AS INT)
FROM sys.columns
WHERE object_id = OBJECT_ID(N'dbo.RegistrosClima') AND name = N'IdCampania';
"""));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            try
            {
                await using var master = new SqlConnection(masterConnectionString);
                await master.OpenAsync();
                await ExecuteAsync(master, null, $"""
IF DB_ID(N'{dbName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{dbName}];
END
""");
            }
            catch
            {
                // La limpieza no debe ocultar el resultado del test.
            }
        }
    }

    [Fact]
    public async Task RegistrosClima_PermiteIdCampaniaNullYAplicaLasRestriccionesDeClaveExterna()
    {
        var claveExterna = $"openmeteo:test:{Guid.NewGuid():N}:2026-12-20";
        var fecha = new DateTime(2026, 12, 20);
        var fechaAuditoria = TimeHelper.GetArgentinaTime();

        await using var connection = await OpenAppAsync(1);
        var transaction = connection.BeginTransaction();
        try
        {
            var insertados = await ExecuteAsync(connection, transaction, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima, Observaciones,
     Origen, Fuente, ClaveExterna, Confirmado, RegistrationDate, RegistrationUser)
VALUES
    (1, NULL, @Fecha, 12.4, 1, @TipoClima, NULL,
     @Origen, N'Open-Meteo', @ClaveExterna, @Confirmado, @Auditoria, N'test-lluvia');
""",
                ("@Fecha", fecha),
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@Origen", (int)OrigenRegistroClima.Automatico),
                ("@ClaveExterna", claveExterna),
                ("@Confirmado", false),
                ("@Auditoria", fechaAuditoria));
            Assert.Equal(1, insertados);

            var encontrados = await ScalarLongAsync(connection, transaction, """
SELECT COUNT(*)
FROM dbo.RegistrosClima
WHERE ClaveExterna = @ClaveExterna
  AND IdLicencia = 1
  AND IdCampo = 1
  AND IdCampania IS NULL
  AND Fecha = @Fecha
  AND Milimetros = 12.4
  AND TipoClima = @TipoClima
  AND Origen = @Origen
  AND Fuente = N'Open-Meteo'
  AND Confirmado = 0;
""",
                ("@ClaveExterna", claveExterna),
                ("@Fecha", fecha),
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@Origen", (int)OrigenRegistroClima.Automatico));
            Assert.Equal(1, encontrados);

            // Múltiples manuales con ClaveExterna NULL están permitidos por el índice filtrado.
            var manuales = await ExecuteAsync(connection, transaction, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima,
     Origen, Fuente, ClaveExterna, Confirmado)
VALUES
    (1, NULL, @Fecha, 4.0, 1, @TipoClima, @OrigenManual, NULL, NULL, 1),
    (1, NULL, @Fecha, 5.0, 1, @TipoClima, @OrigenManual, NULL, NULL, 1);
""",
                ("@Fecha", fecha),
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@OrigenManual", (int)OrigenRegistroClima.Manual));
            Assert.Equal(2, manuales);

            var nulos = await ScalarLongAsync(connection, transaction, """
SELECT COUNT(*)
FROM dbo.RegistrosClima
WHERE IdLicencia = 1 AND IdCampo = 1 AND Fecha = @Fecha
  AND ClaveExterna IS NULL AND Origen = @OrigenManual;
""",
                ("@Fecha", fecha),
                ("@OrigenManual", (int)OrigenRegistroClima.Manual));
            Assert.Equal(2, nulos);

            // El índice único filtrado rechaza un ClaveExterna repetido (no nulo).
            var ex = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(connection, transaction, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima,
     Origen, Fuente, ClaveExterna, Confirmado)
VALUES
    (1, NULL, @Fecha, 3.0, 1, @TipoClima, @Origen, N'Open-Meteo', @ClaveExterna, 0);
""",
                ("@Fecha", fecha),
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@Origen", (int)OrigenRegistroClima.Automatico),
                ("@ClaveExterna", claveExterna)));
            Assert.Contains("UX_RegistrosClima_ClaveExterna", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            transaction.Rollback();
        }
    }

    [Fact]
    public async Task RegistrosClima_RechazaCampaniaDeOtraLicenciaPorFkCompuesta()
    {
        await using var connection = await OpenAppAsync(1);
        var transaction = connection.BeginTransaction();
        try
        {
            // Una campaña de la misma licencia sí es válida con IdCampania no nulo.
            var valido = await ExecuteAsync(connection, transaction, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima, Origen, Confirmado)
VALUES (1, 1, '2026-12-19', 2.0, 1, @TipoClima, @Origen, 1);
""",
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@Origen", (int)OrigenRegistroClima.Manual));
            Assert.Equal(1, valido);

            // IdCampania=2 pertenece a la licencia 2: la FK compuesta (IdCampania, IdLicencia) la rechaza.
            var ex = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(connection, transaction, """
INSERT INTO dbo.RegistrosClima
    (IdLicencia, IdCampania, Fecha, Milimetros, IdCampo, TipoClima, Origen, Confirmado)
VALUES (1, 2, '2026-12-19', 2.0, 1, @TipoClima, @Origen, 1);
""",
                ("@TipoClima", (int)TipoClima.Lluvia),
                ("@Origen", (int)OrigenRegistroClima.Manual)));
            Assert.Contains("FK_RegistrosClima_Campanias_Tenant", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            transaction.Rollback();
        }
    }

    [Fact]
    public async Task Notificaciones_IndiceUnicoRechazaDuplicadoYPermiteOtrasCombinaciones()
    {
        var marca = NuevaMarca();
        var fecha = FechaUnica();
        var fechaOtra = fecha.AddDays(1);

        await using var connection = await OpenSystemAsync();
        var transaction = connection.BeginTransaction();
        try
        {
            Assert.Equal(1, await InsertNotificacionAsync(connection, transaction, 1, 1, marca + "-a", fecha));
            // Misma licencia/usuario y otra fecha.
            Assert.Equal(1, await InsertNotificacionAsync(connection, transaction, 1, 1, marca + "-b", fechaOtra));
            // Misma licencia/fecha pero otro usuario (SuperAdmin global ya sembrado por el fixture).
            Assert.Equal(1, await InsertNotificacionAsync(connection, transaction, 1, 3, marca + "-c", fecha));

            // Duplicado exacto de (IdLicencia, IdUsuario, Tipo, FechaReferencia).
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                InsertNotificacionAsync(connection, transaction, 1, 1, marca + "-dup", fecha));
            Assert.Contains(
                "UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia",
                ex.Message,
                StringComparison.Ordinal);
        }
        finally
        {
            transaction.Rollback();
        }
    }

    [Fact]
    public async Task Notificaciones_Rls_FiltraPorLicenciaYRespetaSystemScope()
    {
        var marca = NuevaMarca();
        var mensajePropio = marca + "-lic1";
        var mensajeAjeno = marca + "-lic2";
        var fecha = FechaUnica();

        try
        {
            await using (var system = await OpenSystemAsync())
            {
                await InsertNotificacionAsync(system, null, 1, 1, mensajePropio, fecha);
                await InsertNotificacionAsync(system, null, 2, 2, mensajeAjeno, fecha);
            }

            // Contexto de licencia 1: solo ve su notificación.
            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje LIKE @Patron;",
                    ("@Patron", marca + "%")));
                Assert.Equal(1, await ScalarLongAsync(app, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", mensajePropio)));
                Assert.Equal(0, await ScalarLongAsync(app, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", mensajeAjeno)));
            }

            // Sin contexto activo: fail-closed.
            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }

            // El login de aplicación no puede saltar RLS solo con EsSistema = 1.
            await using (var app = await OpenAppAsync(1, sistema: true))
            {
                Assert.Equal(1, await ScalarLongAsync(app, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }

            // System scope ve las dos licencias.
            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(2, await ScalarLongAsync(system, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }
        }
        finally
        {
            await LimpiarNotificacionesAsync(marca);
        }
    }

    [Fact]
    public async Task Notificaciones_Rls_RechazaInsertEnOtraLicencia()
    {
        var marca = NuevaMarca();
        var fecha = FechaUnica();

        try
        {
            await using (var app = await OpenAppAsync(1))
            {
                // IdLicencia=2 es válida para las FKs pero no para el BLOCK predicate de la sesión (licencia 1).
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertNotificacionAsync(app, null, 2, 2, marca, fecha));
            }

            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(0, await ScalarLongAsync(system, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", marca)));
            }
        }
        finally
        {
            await LimpiarNotificacionesAsync(marca);
        }
    }

    [Fact]
    public async Task Notificaciones_Rls_NoModificaNiBorraFilasDeOtraLicencia()
    {
        var marca = NuevaMarca();
        var mensajePropio = marca + "-lic1";
        var mensajeAjeno = marca + "-lic2";
        var mensajeModificado = marca + "-modificado";
        var fecha = FechaUnica();

        try
        {
            await using (var system = await OpenSystemAsync())
            {
                await InsertNotificacionAsync(system, null, 1, 1, mensajePropio, fecha);
                await InsertNotificacionAsync(system, null, 2, 2, mensajeAjeno, fecha);
            }

            await using (var app = await OpenAppAsync(1))
            {
                // UPDATE de fila ajena: el FILTER la oculta (0 filas) o el BLOCK la rechaza.
                try
                {
                    var actualizadas = await ExecuteAsync(app, null,
                        "UPDATE dbo.Notificaciones SET Mensaje = @Nuevo WHERE Mensaje = @Mensaje;",
                        ("@Nuevo", mensajeModificado), ("@Mensaje", mensajeAjeno));
                    Assert.Equal(0, actualizadas);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }

                // DELETE de fila ajena: el FILTER la oculta (0 filas) o el BLOCK la rechaza.
                try
                {
                    var borradas = await ExecuteAsync(app, null,
                        "DELETE FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                        ("@Mensaje", mensajeAjeno));
                    Assert.Equal(0, borradas);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }
            }

            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(1, await ScalarLongAsync(system, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje AND IdLicencia = 2;",
                    ("@Mensaje", mensajeAjeno)));
                Assert.Equal(0, await ScalarLongAsync(system, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", mensajeModificado)));
            }
        }
        finally
        {
            await LimpiarNotificacionesAsync(marca);
        }
    }

    [Fact]
    public async Task Notificaciones_Rls_PermiteBorrarLaPropia()
    {
        var marca = NuevaMarca();
        var fecha = FechaUnica();

        try
        {
            await using (var system = await OpenSystemAsync())
            {
                await InsertNotificacionAsync(system, null, 1, 1, marca, fecha);
            }

            await using (var app = await OpenAppAsync(1))
            {
                var borradas = await ExecuteAsync(app, null,
                    "DELETE FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", marca));
                Assert.Equal(1, borradas);
            }

            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(0, await ScalarLongAsync(system, null,
                    "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                    ("@Mensaje", marca)));
            }
        }
        finally
        {
            await LimpiarNotificacionesAsync(marca);
        }
    }

    [Fact]
    public async Task Notificaciones_RechazaUsuarioInexistentePorFk()
    {
        var marca = NuevaMarca();
        var fecha = FechaUnica();

        try
        {
            await using var system = await OpenSystemAsync();
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                InsertNotificacionAsync(system, null, 1, 999_999, marca, fecha));
            Assert.Contains("FK_Notificaciones_Usuarios", ex.Message, StringComparison.Ordinal);

            Assert.Equal(0, await ScalarLongAsync(system, null,
                "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Mensaje = @Mensaje;",
                ("@Mensaje", marca)));
        }
        finally
        {
            await LimpiarNotificacionesAsync(marca);
        }
    }

    private async Task<SqlConnection> OpenSystemAsync()
    {
        var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private async Task<SqlConnection> OpenAppAsync(int? idLicencia, bool sistema = false)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia, sistema);
        return connection;
    }

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        // La cuenta administradora también pasa por RLS: abrimos scope de sistema.
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private static async Task SetContextAsync(SqlConnection connection, int? idLicencia, bool sistema = false)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;
""";
        command.Parameters.AddWithValue("@IdLicencia", (object?)idLicencia ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSistema", sistema ? 1 : 0);
        await command.ExecuteNonQueryAsync();
    }

    private async Task LimpiarNotificacionesAsync(string marca)
    {
        await using var connection = await OpenSystemAsync();
        await ExecuteAsync(connection, null,
            "DELETE FROM dbo.Notificaciones WHERE Mensaje LIKE @Patron;",
            ("@Patron", marca + "%"));
    }

    private static Task<int> InsertNotificacionAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        int idLicencia,
        int idUsuario,
        string mensaje,
        DateTime fechaReferencia)
    {
        return ExecuteAsync(connection, transaction, """
INSERT INTO dbo.Notificaciones
    (IdLicencia, IdUsuario, Tipo, FechaReferencia, Mensaje, Leida, FechaLeida,
     RegistrationDate, RegistrationUser)
VALUES
    (@IdLicencia, @IdUsuario, @Tipo, @FechaReferencia, @Mensaje, 0, NULL,
     @RegistrationDate, N'test-lluvia');
""",
            ("@IdLicencia", idLicencia),
            ("@IdUsuario", idUsuario),
            ("@Tipo", (int)TipoNotificacion.LluviaAutomatica),
            ("@FechaReferencia", fechaReferencia),
            ("@Mensaje", mensaje),
            ("@RegistrationDate", TimeHelper.GetArgentinaTime()));
    }

    private static string NuevaMarca() => "test-lluvia-" + Guid.NewGuid().ToString("N");

    private static DateTime FechaUnica()
    {
        // Fecha aleatoria dentro del rango DATETIME para evitar colisiones con el
        // índice único (IdLicencia, IdUsuario, Tipo, FechaReferencia) entre tests.
        return new DateTime(2000, 1, 1)
            .AddDays(Random.Shared.Next(0, 30000))
            .AddSeconds(Random.Shared.Next(0, 86400));
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, transaction, sql, parametros);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, transaction, sql, parametros);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private static SqlCommand CrearComando(
        SqlConnection connection,
        SqlTransaction? transaction,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return command;
    }

    private static async Task<Dictionary<string, ColumnaEsquema>> ReadColumnasAsync(
        SqlConnection connection,
        string tabla)
    {
        var columnas = new Dictionary<string, ColumnaEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME = @Tabla;
""";
        command.Parameters.AddWithValue("@Tabla", tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            var tipo = reader.GetString(1);
            var nullable = string.Equals(reader.GetString(2).Trim(), "YES", StringComparison.OrdinalIgnoreCase);
            var maxLength = reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3));
            columnas[nombre] = new ColumnaEsquema(tipo, nullable, maxLength);
        }
        return columnas;
    }

    private static async Task<Dictionary<string, FkEsquema>> ReadFksAsync(
        SqlConnection connection,
        string tabla)
    {
        var fks = new Dictionary<string, FkEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT fk.name, OBJECT_NAME(fk.referenced_object_id), fk.delete_referential_action_desc
FROM sys.foreign_keys fk
WHERE fk.parent_object_id = OBJECT_ID(@Tabla);
""";
        command.Parameters.AddWithValue("@Tabla", "dbo." + tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            fks[nombre] = new FkEsquema(nombre, reader.GetString(1), reader.GetString(2));
        }
        return fks;
    }

    private static async Task<Dictionary<string, IndiceEsquema>> ReadIndicesAsync(
        SqlConnection connection,
        string tabla)
    {
        var indices = new Dictionary<string, IndiceEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT i.name, i.is_unique, i.has_filter
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(@Tabla) AND i.name IS NOT NULL;
""";
        command.Parameters.AddWithValue("@Tabla", "dbo." + tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            indices[nombre] = new IndiceEsquema(nombre, reader.GetBoolean(1), reader.GetBoolean(2));
        }
        return indices;
    }

    private static void AssertColumna(
        Dictionary<string, ColumnaEsquema> columnas,
        string nombre,
        string tipo,
        bool nullable,
        int? maxLength = null)
    {
        Assert.True(columnas.TryGetValue(nombre, out var columna), $"Falta la columna {nombre}.");
        Assert.Equal(tipo, columna!.Tipo);
        Assert.Equal(nullable, columna.Nullable);
        if (maxLength.HasValue)
            Assert.Equal(maxLength.Value, columna.MaxLength);
    }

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

    private static async Task ExecuteScriptAsync(SqlConnection connection, string script)
    {
        var batches = Regex.Split(script, @"(?im)^\s*GO\s*$")
            .Where(b => !string.IsNullOrWhiteSpace(b));

        foreach (var batch in batches)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed record ColumnaEsquema(string Tipo, bool Nullable, int MaxLength);

    private sealed record FkEsquema(string Nombre, string TablaReferenciada, string AccionBorrado);

    private sealed record IndiceEsquema(string Nombre, bool Unico, bool TieneFiltro);
}
