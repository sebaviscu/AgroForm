using System.Data.Common;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class RegistroActivacionConcurrenteIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RegistroActivacionConcurrenteIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private sealed class EmailCaptura : IEmailService
    {
        public string? UltimaUrl { get; private set; }

        public Task EnviarActivacionCuentaAsync(string emailDestino, string nombre, string urlActivacion,
            int horasVigencia, string? referencia = null, MarcaEmailDto? marca = null)
        {
            UltimaUrl = urlActivacion;
            return Task.CompletedTask;
        }

        public Task EnviarAvisoSuscripcionAsync(string emailDestino, string nombre, string asunto,
            string mensaje, string? referencia = null, MarcaEmailDto? marca = null)
            => Task.CompletedTask;
    }

    /// <summary>
    /// Simula determinísticamente que otro request consume el token justo antes de que
    /// EF ejecute el UPDATE condicional de activación: la fila ya no cumple
    /// FechaUso IS NULL y el UPDATE debe afectar 0 filas.
    /// </summary>
    private sealed class ConsumirTokenAntesDeUpdateInterceptor : DbCommandInterceptor
    {
        private readonly string _adminConnectionString;
        private readonly string _tokenHash;

        public ConsumirTokenAntesDeUpdateInterceptor(string adminConnectionString, string tokenHash)
        {
            _adminConnectionString = adminConnectionString;
            _tokenHash = tokenHash;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("TokensUsuario", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                await using var admin = new SqlConnection(_adminConnectionString);
                await admin.OpenAsync(cancellationToken);
                await using var update = admin.CreateCommand();
                update.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
UPDATE dbo.TokensUsuario SET FechaUso = SYSUTCDATETIME() WHERE TokenHash = @Hash;
""";
                update.Parameters.AddWithValue("@Hash", _tokenHash);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }

    private static string ExtraerToken(string url)
        => Uri.UnescapeDataString(url.Split("token=", StringSplitOptions.None)[1]);

    private static string HashToken(string token)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    [Fact]
    public async Task ActivarCuentaAsync_SiElUpdateCondicionalAfectaCeroFilas_RetornaInvalidTokenYNoConfirma()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"cond-{sufijo}@test.local";
        var razonSocial = $"Campo Cond {sufijo}";
        var accessor = new TenantScopeAccessor();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24"
            })
            .Build();

        var appOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var emailCaptura = new EmailCaptura();
        await using var admin = new SqlConnection(_fixture.AdminConnectionString);
        await admin.OpenAsync();
        await using (var ctx = admin.CreateCommand())
        {
            ctx.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""";
            await ctx.ExecuteNonQueryAsync();
        }

        try
        {
            await using (var context = new AppDbContext(appOptions, NullLogger<AppDbContext>.Instance, accessor))
            {
                var uow = new UnitOfWork(context);
                var registro = new RegistroService(
                    uow,
                    NullLogger<RegistroService>.Instance,
                    accessor,
                    emailCaptura,
                    config);

                var alta = await registro.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = "Juan Cond",
                    Email = email,
                    Password = "Password123!",
                    RazonSocial = razonSocial,
                    AceptaTerminos = true
                });
                Assert.True(alta.Success, alta.ErrorMessage);
            }

            Assert.NotNull(emailCaptura.UltimaUrl);
            var rawToken = ExtraerToken(emailCaptura.UltimaUrl!);
            var hash = HashToken(rawToken);

            var opcionesConInterceptors = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(_fixture.AppConnectionString)
                .AddInterceptors(
                    new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString),
                    new ConsumirTokenAntesDeUpdateInterceptor(_fixture.AdminConnectionString, hash))
                .Options;

            await using (var context = new AppDbContext(opcionesConInterceptors, NullLogger<AppDbContext>.Instance, accessor))
            {
                var uow = new UnitOfWork(context);
                var registro = new RegistroService(
                    uow,
                    NullLogger<RegistroService>.Instance,
                    accessor,
                    emailCaptura,
                    config);

                var activacion = await registro.ActivarCuentaAsync(rawToken);

                Assert.False(activacion.Success);
                Assert.Equal("INVALID_TOKEN", activacion.ErrorCode);
            }

            await using var verificar = admin.CreateCommand();
            verificar.CommandText = "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = @Email;";
            verificar.Parameters.AddWithValue("@Email", email);
            var confirmado = Convert.ToBoolean(await verificar.ExecuteScalarAsync());
            Assert.False(confirmado);
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = """
DECLARE @IdUsuario INT = (SELECT TOP 1 Id FROM dbo.Usuarios WHERE Email = @Email);
DECLARE @IdLicencia INT = (SELECT IdLicencia FROM dbo.Usuarios WHERE Id = @IdUsuario);
IF @IdUsuario IS NOT NULL
BEGIN
    DELETE FROM dbo.TokensUsuario WHERE IdUsuario = @IdUsuario;
    DELETE FROM dbo.LicenciasCultivos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.LicenciasCatalogos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.Usuarios WHERE Id = @IdUsuario;
    DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
END
""";
            cleanup.Parameters.AddWithValue("@Email", email);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
