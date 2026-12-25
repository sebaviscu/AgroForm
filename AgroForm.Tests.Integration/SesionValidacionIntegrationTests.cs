using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Revalidación de sesión contra SQL real con login de aplicación y RLS:
/// la lectura de la licencia propia ocurre en un TenantScope explícito y la
/// suspensión de la licencia invalida la cookie cacheada al instante.
/// </summary>
[Collection("SqlServer")]
public sealed class SesionValidacionIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public SesionValidacionIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-sesion");
        return mock.Object;
    }

    private static IUserContext CrearSuperAdmin()
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IsSuperAdmin).Returns(true);
        mock.SetupGet(u => u.IdLicencia).Returns((int?)null);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-admin");
        return mock.Object;
    }

    private async Task<(int IdLicencia, int IdUsuario, string RazonSocial)> CrearLicenciaYUsuarioAsync()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var razon = $"IT Sesion {sufijo}";
        var email = $"sesion-{sufijo}@test.local";

        await using var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;

DECLARE @IdLicencia INT, @IdUsuario INT;
DECLARE @Ids TABLE (Id INT);

INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id INTO @Ids
VALUES (@Razon, 1, 0, 0);
SELECT @IdLicencia = Id FROM @Ids;

DELETE FROM @Ids;

INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
OUTPUT INSERTED.Id INTO @Ids
VALUES (@IdLicencia, N'Usuario IT', @Email, 1, 1, N'hash', 0x00, 0);
SELECT @IdUsuario = Id FROM @Ids;

SELECT @IdLicencia AS IdLicencia, @IdUsuario AS IdUsuario;
""";
        command.Parameters.AddWithValue("@Razon", razon);
        command.Parameters.AddWithValue("@Email", email);
        await using var reader = await command.ExecuteReaderAsync();
        var idUsuario = 0;
        var idLicencia = 0;
        if (await reader.ReadAsync())
        {
            idLicencia = reader.GetInt32(0);
            idUsuario = reader.GetInt32(1);
        }

        return (idLicencia, idUsuario, razon);
    }

    private async Task EliminarLicenciaYUsuarioAsync(int idLicencia, int idUsuario)
    {
        await using var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
DELETE FROM dbo.Usuarios WHERE Id = @IdUsuario;
DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
""";
        command.Parameters.AddWithValue("@IdUsuario", idUsuario);
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task ValidarSesionAsync_ConRlsApp_LeeLicenciaEnScopePropioYRechazaAlSuspenderInmediatamente()
    {
        var (idLicencia, idUsuario, _) = await CrearLicenciaYUsuarioAsync();
        var accessor = new TenantScopeAccessor();

        try
        {
            await using var context = CrearContexto(accessor);
            var cache = new MemoryCache(new MemoryCacheOptions());
            var unitOfWork = new UnitOfWork(context);
            var invalidacion = new SesionInvalidacionService(
                unitOfWork,
                accessor,
                cache,
                NullLogger<SesionInvalidacionService>.Instance);

            var userContext = CrearUserContext(idLicencia);
            var planService = new PlanLicenciaService(
                unitOfWork,
                NullLogger<PlanLicenciaService>.Instance,
                userContext,
                accessor);
            var usuarioService = new UsuarioService(
                unitOfWork,
                NullLogger<ServiceBase<Usuario>>.Instance,
                userContext,
                accessor,
                planService,
                invalidacion);
            var licenciaService = new LicenciaService(
                unitOfWork,
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext,
                accessor,
                invalidacion);
            var adminLicenciaService = new LicenciaService(
                unitOfWork,
                NullLogger<ServiceBase<Licencia>>.Instance,
                CrearSuperAdmin(),
                accessor,
                invalidacion);

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, idUsuario.ToString()),
                new Claim(ClaimTypes.Name, "Usuario IT"),
                new Claim(ClaimTypes.Role, ((int)Roles.Operador).ToString()),
                new Claim("Licencia", idLicencia.ToString()),
                new Claim("Campania", "0")
            }, "AgroFormAuth"));

            var activa = await UtilidadService.ValidarSesionAsync(
                principal,
                usuarioService,
                licenciaService,
                accessor,
                cache,
                NullLogger.Instance);

            Assert.True(activa);
            Assert.Null(accessor.Current);
            Assert.True(cache.TryGetValue(
                UtilidadService.ObtenerClaveCacheSesion(idUsuario),
                out _));

            // Suspender la licencia desde la consola admin (system scope) debe
            // invalidar el cache y rechazar la cookie sin esperar los 60 s.
            var licencia = (await adminLicenciaService.GetByIdAsync(idLicencia)).Data!;
            licencia.Activo = false;
            var suspension = await adminLicenciaService.UpdateAsync(licencia);
            Assert.True(suspension.Success, suspension.ErrorMessage);

            Assert.False(cache.TryGetValue(
                UtilidadService.ObtenerClaveCacheSesion(idUsuario),
                out _));
            Assert.False(await UtilidadService.ValidarSesionAsync(
                principal,
                usuarioService,
                licenciaService,
                accessor,
                cache,
                NullLogger.Instance));

            // Reactivarla vuelve a habilitar la sesión.
            licencia = (await adminLicenciaService.GetByIdAsync(idLicencia)).Data!;
            licencia.Activo = true;
            var reactivacion = await adminLicenciaService.UpdateAsync(licencia);
            Assert.True(reactivacion.Success, reactivacion.ErrorMessage);
            Assert.False(cache.TryGetValue(
                UtilidadService.ObtenerClaveCacheSesion(idUsuario),
                out _));
            Assert.True((await adminLicenciaService.GetByIdAsync(idLicencia)).Data!.Activo);

            Assert.True(await UtilidadService.ValidarSesionAsync(
                principal,
                usuarioService,
                licenciaService,
                accessor,
                cache,
                NullLogger.Instance));
            Assert.Null(accessor.Current);
        }
        finally
        {
            await EliminarLicenciaYUsuarioAsync(idLicencia, idUsuario);
        }
    }
}
