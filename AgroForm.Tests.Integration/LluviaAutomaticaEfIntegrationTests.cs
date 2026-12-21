using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class LluviaAutomaticaEfIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public LluviaAutomaticaEfIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task MapeoEf_RegistrosClimaYNotificacion_QueryFilterRlsYWriteGuard()
    {
        var marca = $"ef-lluvia-{Guid.NewGuid():N}";
        var claveExterna = marca;
        var fecha = FechaUnica();
        var fechaNotificacion = FechaUnica();

        try
        {
            int idRegistro;
            int idNotificacion;

            // Alta en licencia 1: el write guard completa IdLicencia en ambas entidades.
            var accessorAlta = new TenantScopeAccessor();
            using (accessorAlta.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAlta);
                var registro = new RegistroClima
                {
                    IdCampo = 1,
                    IdCampania = null,
                    Fecha = fecha,
                    Milimetros = 5.5m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Automatico,
                    Fuente = "Open-Meteo",
                    ClaveExterna = claveExterna,
                    Confirmado = false,
                    Observaciones = marca
                };
                var notificacion = new Notificacion
                {
                    IdUsuario = 1,
                    Tipo = TipoNotificacion.LluviaAutomatica,
                    FechaReferencia = fechaNotificacion,
                    Mensaje = marca,
                    Leida = false
                };
                context.RegistrosClima.Add(registro);
                context.Notificaciones.Add(notificacion);

                await context.SaveChangesAsync();

                Assert.Equal(1, registro.IdLicencia);
                Assert.Equal(1, notificacion.IdLicencia);
                Assert.True(registro.Id > 0);
                Assert.True(notificacion.Id > 0);
                idRegistro = registro.Id;
                idNotificacion = notificacion.Id;
            }

            // Round-trip EF en contexto nuevo con licencia 1 y mapeo real en SQL Server.
            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);

                var registro = await context.RegistrosClima.SingleAsync(r => r.Id == idRegistro);
                Assert.Equal(1, registro.IdLicencia);
                Assert.Null(registro.IdCampania);
                Assert.Equal(fecha, registro.Fecha);
                Assert.Equal(5.5m, registro.Milimetros);
                Assert.Equal(TipoClima.Lluvia, registro.TipoClima);
                Assert.Equal(OrigenRegistroClima.Automatico, registro.Origen);
                Assert.Equal("Open-Meteo", registro.Fuente);
                Assert.Equal(claveExterna, registro.ClaveExterna);
                Assert.False(registro.Confirmado);

                var origenSql = await context.Database
                    .SqlQueryRaw<int>(
                        "SELECT CAST(Origen AS INT) AS Value FROM dbo.RegistrosClima WHERE Id = {0}",
                        idRegistro)
                    .SingleAsync();
                var confirmadoSql = await context.Database
                    .SqlQueryRaw<int>(
                        "SELECT CAST(Confirmado AS INT) AS Value FROM dbo.RegistrosClima WHERE Id = {0}",
                        idRegistro)
                    .SingleAsync();
                var tipoSql = await context.Database
                    .SqlQueryRaw<int>(
                        "SELECT TipoClima AS Value FROM dbo.RegistrosClima WHERE Id = {0}",
                        idRegistro)
                    .SingleAsync();

                Assert.Equal((int)OrigenRegistroClima.Automatico, origenSql);
                Assert.Equal(0, confirmadoSql);
                Assert.Equal((int)TipoClima.Lluvia, tipoSql);

                var notificacion = await context.Notificaciones.SingleAsync(n => n.Id == idNotificacion);
                Assert.Equal(1, notificacion.IdLicencia);
                Assert.Equal(1, notificacion.IdUsuario);
                Assert.Equal(TipoNotificacion.LluviaAutomatica, notificacion.Tipo);
                Assert.Equal(fechaNotificacion, notificacion.FechaReferencia);
                Assert.Equal(marca, notificacion.Mensaje);
                Assert.False(notificacion.Leida);
            }

            // Scope licencia 2: ni query filter ni RLS devuelven filas de licencia 1.
            var accessorOtraLicencia = new TenantScopeAccessor();
            using (accessorOtraLicencia.BeginScope(new TenantScope(2, 2, 2, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorOtraLicencia);
                Assert.Null(await context.RegistrosClima.SingleOrDefaultAsync(r => r.Id == idRegistro));
                Assert.Null(await context.Notificaciones.SingleOrDefaultAsync(n => n.Id == idNotificacion));
            }

            // Alta cruzada desde licencia 1: el write guard la rechaza.
            var accessorCruzado = new TenantScopeAccessor();
            using (accessorCruzado.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorCruzado);
                context.Notificaciones.Add(new Notificacion
                {
                    IdLicencia = 2,
                    IdUsuario = 2,
                    Tipo = TipoNotificacion.LluviaAutomatica,
                    FechaReferencia = FechaUnica(),
                    Mensaje = marca + "-ajena"
                });
                await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
            }

            // Fila de licencia 2 creada en system scope para probar update/delete cruzados.
            int idAjeno;
            var accessorSistema = new TenantScopeAccessor();
            using (accessorSistema.BeginSystemScope("crear fila licencia 2"))
            {
                await using var context = CrearContexto(accessorSistema);
                var ajeno = new RegistroClima
                {
                    IdLicencia = 2,
                    IdCampo = 2,
                    IdCampania = null,
                    Fecha = fecha.AddDays(1),
                    Milimetros = 1m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Manual,
                    Confirmado = true,
                    ClaveExterna = null,
                    Observaciones = marca + "-ajena"
                };
                context.RegistrosClima.Add(ajeno);
                await context.SaveChangesAsync();
                idAjeno = ajeno.Id;
            }

            var accessorAjeno = new TenantScopeAccessor();
            using (accessorAjeno.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using (var context = CrearContexto(accessorAjeno))
                {
                    Assert.Null(await context.RegistrosClima.SingleOrDefaultAsync(r => r.Id == idAjeno));
                }

                await using (var context = CrearContexto(accessorAjeno))
                {
                    var ajeno = new RegistroClima
                    {
                        Id = idAjeno,
                        IdLicencia = 2,
                        IdCampo = 2,
                        Fecha = fecha.AddDays(1),
                        Milimetros = 50m,
                        TipoClima = TipoClima.Lluvia,
                        Origen = OrigenRegistroClima.Manual,
                        Confirmado = true
                    };
                    context.RegistrosClima.Attach(ajeno);
                    context.Entry(ajeno).State = EntityState.Modified;
                    await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
                }

                await using (var context = CrearContexto(accessorAjeno))
                {
                    var ajeno = new RegistroClima
                    {
                        Id = idAjeno,
                        IdLicencia = 2,
                        IdCampo = 2,
                        Fecha = fecha.AddDays(1),
                        Milimetros = 1m,
                        TipoClima = TipoClima.Lluvia,
                        Origen = OrigenRegistroClima.Manual,
                        Confirmado = true
                    };
                    context.RegistrosClima.Attach(ajeno);
                    context.Entry(ajeno).State = EntityState.Deleted;
                    await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
                }
            }

            // System scope ve todo; la fila ajena quedó intacta y la notificación cruzada no se creó.
            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginSystemScope("verificar datos de prueba"))
            {
                await using var context = CrearContexto(accessorVerificacion);
                Assert.True(await context.RegistrosClima.AnyAsync(r => r.Id == idRegistro));
                Assert.True(await context.Notificaciones.AnyAsync(n => n.Id == idNotificacion));
                Assert.False(await context.Notificaciones.AnyAsync(n => n.Mensaje == marca + "-ajena"));

                var ajeno = await context.RegistrosClima.SingleAsync(r => r.Id == idAjeno);
                Assert.Equal(2, ajeno.IdLicencia);
                Assert.Equal(1m, ajeno.Milimetros);
                Assert.Equal(OrigenRegistroClima.Manual, ajeno.Origen);
                Assert.True(ajeno.Confirmado);
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    [Fact]
    public async Task IndiceUnicoClaveExterna_ConEf_LanzaDbUpdateExceptionYPermiteManualesNull()
    {
        var marca = $"ef-lluvia-{Guid.NewGuid():N}";
        var clave = marca;
        var fecha = FechaUnica();

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);

                context.RegistrosClima.Add(new RegistroClima
                {
                    IdCampo = 1,
                    IdCampania = null,
                    Fecha = fecha,
                    Milimetros = 1.1m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Automatico,
                    Fuente = "Open-Meteo",
                    ClaveExterna = clave,
                    Confirmado = false,
                    Observaciones = marca
                });
                await context.SaveChangesAsync();

                context.RegistrosClima.Add(new RegistroClima
                {
                    IdCampo = 1,
                    IdCampania = null,
                    Fecha = fecha,
                    Milimetros = 2.2m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Automatico,
                    Fuente = "Open-Meteo",
                    ClaveExterna = clave,
                    Confirmado = false,
                    Observaciones = marca
                });
                var exDuplicado = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
                Assert.Contains(
                    "UX_RegistrosClima_ClaveExterna",
                    exDuplicado.InnerException?.Message ?? string.Empty,
                    StringComparison.Ordinal);

                context.ChangeTracker.Clear();
                Assert.Equal(1, await context.RegistrosClima.CountAsync(r => r.ClaveExterna == clave));

                // Dos manuales con ClaveExterna NULL están permitidos por el índice filtrado.
                var marcaManual = marca + "-manual";
                context.RegistrosClima.AddRange(
                    new RegistroClima
                    {
                        IdCampo = 1,
                        IdCampania = null,
                        Fecha = fecha,
                        Milimetros = 3.3m,
                        TipoClima = TipoClima.Lluvia,
                        Origen = OrigenRegistroClima.Manual,
                        Fuente = null,
                        ClaveExterna = null,
                        Confirmado = true,
                        Observaciones = marcaManual
                    },
                    new RegistroClima
                    {
                        IdCampo = 1,
                        IdCampania = null,
                        Fecha = fecha,
                        Milimetros = 4.4m,
                        TipoClima = TipoClima.Lluvia,
                        Origen = OrigenRegistroClima.Manual,
                        Fuente = null,
                        ClaveExterna = null,
                        Confirmado = true,
                        Observaciones = marcaManual
                    });
                await context.SaveChangesAsync();
                Assert.Equal(2, await context.RegistrosClima.CountAsync(r => r.Observaciones == marcaManual));
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    [Fact]
    public async Task ConcurrenciaReal_TokensOrigenConfirmado_ImpidenQueElJobPiseOBorreUnRegistroConfirmado()
    {
        var marca = $"ef-lluvia-{Guid.NewGuid():N}";
        var fecha = FechaUnica();

        try
        {
            int idUpdate;
            int idDelete;

            // Dos registros automáticos en licencia 1: uno para update y otro para delete del job.
            var accessorSeed = new TenantScopeAccessor();
            using (accessorSeed.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorSeed);
                var registroUpdate = new RegistroClima
                {
                    IdCampo = 1,
                    IdCampania = null,
                    Fecha = fecha,
                    Milimetros = 4.0m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Automatico,
                    Fuente = "Open-Meteo",
                    ClaveExterna = marca + "-update",
                    Confirmado = false,
                    Observaciones = marca + "-update"
                };
                var registroDelete = new RegistroClima
                {
                    IdCampo = 1,
                    IdCampania = null,
                    Fecha = fecha.AddDays(1),
                    Milimetros = 6.0m,
                    TipoClima = TipoClima.Lluvia,
                    Origen = OrigenRegistroClima.Automatico,
                    Fuente = "Open-Meteo",
                    ClaveExterna = marca + "-delete",
                    Confirmado = false,
                    Observaciones = marca + "-delete"
                };
                context.RegistrosClima.AddRange(registroUpdate, registroDelete);
                await context.SaveChangesAsync();
                idUpdate = registroUpdate.Id;
                idDelete = registroDelete.Id;
            }

            // Caso 1: el administrador convierte a manual/confirmado y el job intenta pisar milímetros.
            var accessorJobUpdate = new TenantScopeAccessor();
            var accessorAdminUpdate = new TenantScopeAccessor();
            using (accessorJobUpdate.BeginScope(new TenantScope(1, 1, 1, "job", esSuperAdmin: false)))
            using (accessorAdminUpdate.BeginScope(new TenantScope(1, 1, 1, "admin", esSuperAdmin: false)))
            {
                await using var contextJob = CrearContexto(accessorJobUpdate);
                await using var contextAdmin = CrearContexto(accessorAdminUpdate);

                var job = await contextJob.RegistrosClima.SingleAsync(r => r.Id == idUpdate);
                Assert.Equal(OrigenRegistroClima.Automatico, job.Origen);
                Assert.False(job.Confirmado);

                var admin = await contextAdmin.RegistrosClima.SingleAsync(r => r.Id == idUpdate);
                admin.Origen = OrigenRegistroClima.Manual;
                admin.Confirmado = true;
                admin.Milimetros = 99m;
                admin.Fuente = null;
                admin.ClaveExterna = null;
                await contextAdmin.SaveChangesAsync();

                job.Milimetros = 7m;
                await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contextJob.SaveChangesAsync());
            }

            var accessorVerifUpdate = new TenantScopeAccessor();
            using (accessorVerifUpdate.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorVerifUpdate);
                var fila = await context.RegistrosClima.SingleAsync(r => r.Id == idUpdate);
                Assert.Equal(OrigenRegistroClima.Manual, fila.Origen);
                Assert.True(fila.Confirmado);
                Assert.Equal(99m, fila.Milimetros);
                Assert.Null(fila.Fuente);
                Assert.Null(fila.ClaveExterna);
            }

            // Caso 2: el administrador confirma y el job intenta eliminar el registro.
            var accessorJobDelete = new TenantScopeAccessor();
            var accessorAdminDelete = new TenantScopeAccessor();
            using (accessorJobDelete.BeginScope(new TenantScope(1, 1, 1, "job", esSuperAdmin: false)))
            using (accessorAdminDelete.BeginScope(new TenantScope(1, 1, 1, "admin", esSuperAdmin: false)))
            {
                await using var contextJob = CrearContexto(accessorJobDelete);
                await using var contextAdmin = CrearContexto(accessorAdminDelete);

                var job = await contextJob.RegistrosClima.SingleAsync(r => r.Id == idDelete);
                Assert.Equal(OrigenRegistroClima.Automatico, job.Origen);
                Assert.False(job.Confirmado);

                var admin = await contextAdmin.RegistrosClima.SingleAsync(r => r.Id == idDelete);
                admin.Origen = OrigenRegistroClima.Manual;
                admin.Confirmado = true;
                admin.Milimetros = 88m;
                admin.Fuente = null;
                admin.ClaveExterna = null;
                await contextAdmin.SaveChangesAsync();

                contextJob.RegistrosClima.Remove(job);
                await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contextJob.SaveChangesAsync());
            }

            var accessorVerifDelete = new TenantScopeAccessor();
            using (accessorVerifDelete.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorVerifDelete);
                var fila = await context.RegistrosClima.SingleAsync(r => r.Id == idDelete);
                Assert.Equal(OrigenRegistroClima.Manual, fila.Origen);
                Assert.True(fila.Confirmado);
                Assert.Equal(88m, fila.Milimetros);
                Assert.Null(fila.Fuente);
                Assert.Null(fila.ClaveExterna);
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private async Task LimpiarDatosAsync(string marca)
    {
        // Limpieza por SQL con login de sistema para no depender del mapeo EF de
        // RegistroClima si un test falla antes de tiempo.
        await using var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
DELETE FROM dbo.RegistrosClima
WHERE (ClaveExterna IS NOT NULL AND ClaveExterna LIKE @Patron)
   OR (Observaciones IS NOT NULL AND Observaciones LIKE @Patron);
DELETE FROM dbo.Notificaciones
WHERE Mensaje IS NOT NULL AND Mensaje LIKE @Patron;
""";
        command.Parameters.AddWithValue("@Patron", marca + "%");
        await command.ExecuteNonQueryAsync();
    }

    private static DateTime FechaUnica()
    {
        return new DateTime(2000, 1, 1)
            .AddDays(Random.Shared.Next(0, 30000))
            .AddSeconds(Random.Shared.Next(0, 86400));
    }
}
