using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServerFase2")]
public sealed class Fase2DocumentosIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2DocumentosIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private sealed class FakeIAProvider : IDocumentoIAProviderService
    {
        public bool Habilitado => true;
        public bool ProveedorRemotoConfigurado => false;
        public int MaxBytes => 5 * 1024 * 1024;
        public int TimeoutSeconds => 30;

        public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
            string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(
                new ResultadoExtraccionDocumentoDto
                {
                    TipoDocumento = "AnalisisSuelo",
                    TextoExtraido = "pH: 6,5\nMateria orgánica: 2,1\nTextura: Franco",
                    Borrador = new DocumentoBorradorDto
                    {
                        TipoDocumento = "AnalisisSuelo",
                        PH = 6.5m,
                        MateriaOrganica = 2.1m,
                        Textura = "Franco",
                        LoteNombre = "Lote IT",
                        Fecha = new DateOnly(2026, 12, 1),
                        Confianza = 0.9m
                    }
                }));
        }

        public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
            string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
            => ExtraerAsync("doc.txt", "text/plain", Encoding.UTF8.GetBytes(texto), tipoDocumento, cancellationToken);

        public Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
            string pregunta, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult<ClasificacionAsistenteDto>.Failure("no", "PROVEEDOR_NO_CONFIGURADO"));
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int licencia, int campania, int usuario = 1)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(licencia);
        mock.SetupGet(u => u.IdCampaña).Returns(campania);
        mock.SetupGet(u => u.IdUsuario).Returns(usuario);
        mock.SetupGet(u => u.UserName).Returns("integration");
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsSimulating).Returns(false);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            UserName = "integration",
            IdLicencia = licencia,
            IdCampaña = campania,
            IdUsuario = usuario,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private static DocumentoExtraidoService CrearServicio(
        AppDbContext context,
        IUserContext userContext,
        IDocumentoIAProviderService? provider = null,
        bool conActividadReal = true)
    {
        var unitOfWork = new UnitOfWork(context);
        var config = new ConfigurationBuilder().Build();
        provider ??= new FakeIAProvider();

        if (!conActividadReal)
        {
            return new DocumentoExtraidoService(
                unitOfWork,
                NullLogger<DocumentoExtraidoService>.Instance,
                userContext,
                config,
                provider,
                Mock.Of<IActividadService>(),
                Mock.Of<ICicloCultivoService>(),
                Mock.Of<ICompraProductoService>());
        }

        var depositoService = new DepositoService(
            unitOfWork, NullLogger<ServiceBase<Deposito>>.Instance, userContext);
        var stockService = new StockService(
            unitOfWork, NullLogger<ServiceBase<MovimientoStock>>.Instance, userContext, depositoService);
        var actividadService = new ActividadService(
            NullLogger<ActividadService>.Instance, userContext, unitOfWork, context, stockService);
        var cicloService = new CicloCultivoService(
            unitOfWork, NullLogger<CicloCultivoService>.Instance, userContext);

        return new DocumentoExtraidoService(
            unitOfWork,
            NullLogger<DocumentoExtraidoService>.Instance,
            userContext,
            config,
            provider,
            actividadService,
            cicloService,
            Mock.Of<ICompraProductoService>());
    }

    private async Task EjecutarAdminAsync(string sql, params (string Nombre, object? Valor)[] parametros)
    {
        await using var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> EjecutarAdminEscalarAsync(string sql, params (string Nombre, object? Valor)[] parametros)
    {
        await using var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var resultado = await command.ExecuteScalarAsync();
        return Convert.ToInt32(resultado);
    }

    private async Task AsegurarSemillasGlobalesAsync()
    {
        await EjecutarAdminAsync("""
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia, RegistrationDate, RegistrationUser)
    VALUES (1, N'ARS', N'Peso', N'$', 1000, GETDATE(), N'it');
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
IF NOT EXISTS (SELECT 1 FROM dbo.TiposActividad WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.TiposActividad ON;
    INSERT INTO dbo.TiposActividad (Id, Nombre, Icono, ColorIcono, RegistrationDate, RegistrationUser)
    VALUES (1, N'Analisis de suelo', N'ph-flask', N'#000000', GETDATE(), N'it');
    SET IDENTITY_INSERT dbo.TiposActividad OFF;
END
""");
    }

    private async Task<(int IdLicencia, int IdCampania, int IdLote)> CrearLicenciaConDatosAsync(string sufijo)
    {
        await AsegurarSemillasGlobalesAsync();

        var idLicencia = await EjecutarAdminEscalarAsync("""
DECLARE @IdPlan INT = (SELECT TOP 1 Id FROM dbo.PlanesLicencia WHERE Codigo = N'Premium');
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito, IdPlan)
OUTPUT INSERTED.Id
VALUES (@RazonSocial, 1, 0, 0, @IdPlan);
""", ("@RazonSocial", "IT Fase2 " + sufijo));

        var idCampania = await EjecutarAdminEscalarAsync("""
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", "Campaña IT " + sufijo));

        var idCampo = await EjecutarAdminEscalarAsync("""
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 0, 0);
""", ("@IdLicencia", idLicencia), ("@Nombre", "Campo IT " + sufijo));

        var idLote = await EjecutarAdminEscalarAsync("""
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, @IdCampo, @IdCampania);
""", ("@IdLicencia", idLicencia), ("@Nombre", "Lote IT " + sufijo),
            ("@IdCampo", idCampo), ("@IdCampania", idCampania));

        await EjecutarAdminAsync("""
DECLARE @IdCultivo INT = (SELECT TOP 1 Id FROM dbo.Cultivos WHERE Nombre = N'Cultivo global');
IF @IdCultivo IS NULL
    SET @IdCultivo = (SELECT TOP 1 Id FROM dbo.Cultivos);
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio, RegistrationDate, RegistrationUser)
VALUES (@IdLicencia, @IdLote, @IdCultivo, @IdCampania, GETDATE(), GETDATE(), N'it');
""", ("@IdLicencia", idLicencia), ("@IdLote", idLote), ("@IdCampania", idCampania));

        return (idLicencia, idCampania, idLote);
    }

    private async Task LimpiarLicenciaAsync(int idLicencia)
    {
        await EjecutarAdminAsync("""
DELETE FROM dbo.AnalisisSuelos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.DocumentosExtraidos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.ConsumosServicio WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.CompraProductoDetalle WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.ComprasProducto WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Gastos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.CicloCultivos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Lotes WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Campos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Campanias WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
""", ("@IdLicencia", idLicencia));
    }

    [Fact]
    public async Task DocumentosExtraidos_Rls_AislaLecturaYBloqueaEscrituraEntreLicencias()
    {
        int idDocumento;
        await using (var connection = new SqlConnection(_fixture.AppConnectionString))
        {
            await connection.OpenAsync();
            await using var contextCommand = connection.CreateCommand();
            contextCommand.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 1, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
""";
            await contextCommand.ExecuteNonQueryAsync();

            await using var insert = connection.CreateCommand();
            insert.CommandText = """
INSERT INTO dbo.DocumentosExtraidos
    (IdLicencia, IdUsuario, NombreArchivo, TipoContenido, TamanoBytes, TipoDocumento, Estado, RegistrationDate, RegistrationUser)
VALUES (1, 1, N'rls-doc.txt', N'text/plain', 10, N'AnalisisSuelo', 2, GETDATE(), N'it');
SELECT CONVERT(INT, SCOPE_IDENTITY());
""";
            idDocumento = Convert.ToInt32(await insert.ExecuteScalarAsync());

            // Con la sesión de licencia 1 el documento se ve.
            await using var select1 = connection.CreateCommand();
            select1.CommandText = "SELECT COUNT(*) FROM dbo.DocumentosExtraidos WHERE Id = @Id";
            select1.Parameters.AddWithValue("@Id", idDocumento);
            Assert.Equal(1L, Convert.ToInt64(await select1.ExecuteScalarAsync()));

            // Insertar en otra licencia es bloqueado por RLS.
            await using var insertAjena = connection.CreateCommand();
            insertAjena.CommandText = """
INSERT INTO dbo.DocumentosExtraidos
    (IdLicencia, IdUsuario, NombreArchivo, TipoContenido, TamanoBytes, TipoDocumento, Estado, RegistrationDate, RegistrationUser)
VALUES (2, 2, N'rls-ajena.txt', N'text/plain', 10, N'AnalisisSuelo', 2, GETDATE(), N'it');
""";
            await Assert.ThrowsAsync<SqlException>(() => insertAjena.ExecuteNonQueryAsync());

            // Licencia 2 no lo ve.
            await using var context2 = connection.CreateCommand();
            context2.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 2, @read_only = 0;
""";
            await context2.ExecuteNonQueryAsync();
            await using var select2 = connection.CreateCommand();
            select2.CommandText = "SELECT COUNT(*) FROM dbo.DocumentosExtraidos WHERE Id = @Id";
            select2.Parameters.AddWithValue("@Id", idDocumento);
            Assert.Equal(0L, Convert.ToInt64(await select2.ExecuteScalarAsync()));

            // Índices creados por los scripts.
            await using var indexes = connection.CreateCommand();
            indexes.CommandText = """
SELECT COUNT(*) FROM sys.indexes
WHERE name IN (N'IX_DocumentosExtraidos_IdLicencia',
               N'UX_ConsumosServicio_IdLicencia_Servicio_Periodo');
""";
            Assert.Equal(2L, Convert.ToInt64(await indexes.ExecuteScalarAsync()));
        }

        await EjecutarAdminAsync("DELETE FROM dbo.DocumentosExtraidos WHERE Id = @Id;", ("@Id", idDocumento));
    }

    [Fact]
    public async Task FlujoReal_ProveedorFake_ProcesaConfirmaAnalisisYRespetaAislamiento()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var (idLicencia, idCampania, idLote) = await CrearLicenciaConDatosAsync(sufijo);

        try
        {
            int idDocumento;
            int idAnalisis;

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "integration", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var user = CrearUserContext(idLicencia, idCampania, usuario: 0);
                var servicio = CrearServicio(context, user);

                var subida = await servicio.SubirYProcesarAsync(
                    "analisis.txt",
                    "text/plain",
                    Encoding.UTF8.GetBytes("pH: 6,5\nMateria orgánica: 2,1\nTextura: Franco\nLote: Lote IT " + sufijo),
                    "AnalisisSuelo");

                Assert.True(subida.Success, subida.ErrorMessage);
                Assert.Equal("Procesado", subida.Data!.Estado);
                Assert.Equal("AnalisisSuelo", subida.Data.TipoDocumento);
                Assert.Equal(6.5m, subida.Data.Borrador!.PH);
                idDocumento = subida.Data.Id;

                // Sin confirmación no existe ninguna entidad de negocio.
                Assert.Equal(0, await context.AnalisisSuelos.CountAsync(a => a.IdLicencia == idLicencia));

                var consumo = await context.ConsumosServicio.SingleAsync(c => c.Servicio == "DocumentoIA");
                Assert.Equal(idLicencia, consumo.IdLicencia);
                Assert.Equal(1, consumo.Cantidad);

                var confirmacion = await servicio.ConfirmarAsync(idDocumento, new DocumentoBorradorDto
                {
                    TipoDocumento = "AnalisisSuelo",
                    IdLote = idLote,
                    PH = 6.8m,
                    MateriaOrganica = 2.1m,
                    Textura = "Franco",
                    Fecha = new DateOnly(2026, 12, 1)
                });

                Assert.True(confirmacion.Success, confirmacion.ErrorMessage);
                Assert.Equal("Confirmado", confirmacion.Data!.Estado);
                idAnalisis = confirmacion.Data.IdEntidadResultado!.Value;

                var analisis = await context.AnalisisSuelos.AsNoTracking().SingleAsync(a => a.Id == idAnalisis);
                Assert.Equal(idLicencia, analisis.IdLicencia);
                Assert.Equal(idCampania, analisis.IdCampania);
                Assert.Equal(idLote, analisis.IdLote);
                Assert.Equal(6.8m, analisis.PH);
                Assert.Equal(2.1m, analisis.MateriaOrganica);
                Assert.Equal("Franco", analisis.Textura);
                Assert.Null(analisis.IdUsuario);
                Assert.Equal((int)Monedas.Peso, analisis.IdMoneda);

                var doc = await context.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == idDocumento);
                Assert.Equal(EstadoDocumentoExtraido.Confirmado, doc.Estado);
                Assert.Equal(idAnalisis, doc.IdEntidadResultado);
            }

            // Otra licencia no ve ni el documento ni el análisis (RLS + query filters).
            var accessorAjena = new TenantScopeAccessor();
            using (accessorAjena.BeginScope(new TenantScope(2, 2, 2, "ajena", esSuperAdmin: false)))
            {
                await using var contextAjena = CrearContexto(accessorAjena);
                Assert.False(await contextAjena.DocumentosExtraidos.AnyAsync(d => d.Id == idDocumento));
                Assert.False(await contextAjena.AnalisisSuelos.AnyAsync(a => a.Id == idAnalisis));
                var userAjena = CrearUserContext(2, 2, 2);
                var servicioAjena = CrearServicio(contextAjena, userAjena, conActividadReal: false);
                var obtener = await servicioAjena.ObtenerAsync(idDocumento);
                Assert.False(obtener.Success);
                Assert.Equal("NOT_FOUND", obtener.ErrorCode);
                var lista = await servicioAjena.ListarAsync();
                Assert.True(lista.Success);
                Assert.DoesNotContain(lista.Data!, d => d.Id == idDocumento);
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(idLicencia);
        }
    }
}
