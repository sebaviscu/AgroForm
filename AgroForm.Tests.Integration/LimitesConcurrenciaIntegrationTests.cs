using System.Security.Claims;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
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

[Collection("SqlServer")]
public sealed class LimitesConcurrenciaIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public LimitesConcurrenciaIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor, bool retryOnFailure = false)
    {
        var appConnectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
        {
            PersistSecurityInfo = true
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(appConnectionString, sql =>
            {
                if (retryOnFailure)
                    sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            })
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia, int idCampania)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-locks");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            IdLicencia = idLicencia,
            IdCampaña = idCampania,
            IdUsuario = 1,
            UserName = "it-locks",
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private static async Task<int> CrearLicenciaAsync(
        string connectionString,
        string razonSocial,
        bool esPlanGratuito)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@RazonSocial, 1, 0, @EsPlanGratuito);
""";
        command.Parameters.AddWithValue("@RazonSocial", razonSocial);
        command.Parameters.AddWithValue("@EsPlanGratuito", esPlanGratuito);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CrearCampaniaAsync(
        string connectionString,
        int idLicencia,
        string nombre,
        int estado = 1)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Estado, @Nombre, GETDATE());
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Estado", estado);
        command.Parameters.AddWithValue("@Nombre", nombre);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CrearCampoAsync(
        string connectionString,
        int idLicencia,
        string nombre,
        decimal? superficie = null)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Campos (IdLicencia, Nombre, SuperficieHectareas, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, @Superficie, -34, -58);
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Nombre", nombre);
        command.Parameters.AddWithValue("@Superficie", (object?)superficie ?? DBNull.Value);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task EjecutarAdminSistemaAsync(
        string connectionString,
        string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAdminSistemaAsync(
        string connectionString,
        string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        var valorScalar = await command.ExecuteScalarAsync();
        return valorScalar == null || valorScalar == DBNull.Value ? 0 : Convert.ToInt64(valorScalar);
    }

    private static async Task<(SqlConnection Conexion, SqlTransaction Transaccion)> TomarAppLockAsync(
        string connectionString,
        string recurso)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
DECLARE @resultado int;
EXEC @resultado = sys.sp_getapplock
    @Resource = @recurso,
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = 0;
SELECT @resultado;
""";
        command.Parameters.AddWithValue("@recurso", recurso);
        var resultado = Convert.ToInt32(await command.ExecuteScalarAsync());
        Assert.True(resultado >= 0, $"No se pudo tomar el applock de prueba (resultado {resultado}).");
        return (connection, transaction);
    }

    [Fact]
    public async Task PlanLicenciaLock_ConLockSqlTomadoPorOtraInstancia_DevuelveConcurrencyErrorYLiberaAlSoltar()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaAsync(
            _fixture.AdminConnectionString, $"IT Lock Plan {sufijo}", esPlanGratuito: false);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña lock plan {sufijo}");

        try
        {
            var (conexion, transaccion) = await TomarAppLockAsync(
                _fixture.AdminConnectionString, $"plan-licencia:{idLicencia}");
            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-locks", false)))
                {
                    await using var context = CrearContexto(accessor);
                    var unitOfWork = new UnitOfWork(context);
                    var user = CrearUserContext(idLicencia, idCampania);
                    var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                    var campoService = new CampoService(
                        unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);

                    var bloqueado = await campoService.CreateAsync(new Campo
                    {
                        Nombre = $"Campo bloqueado {sufijo}",
                        Latitud = -34,
                        Longitud = -58
                    });

                    Assert.False(bloqueado.Success);
                    Assert.Equal("CONCURRENCY_ERROR", bloqueado.ErrorCode);
                    Assert.Equal("Hay otra operación en curso para esta licencia. Intentá nuevamente.", bloqueado.ErrorMessage);
                }

                Assert.Equal(0, await ContarAdminSistemaAsync(
                    _fixture.AdminConnectionString,
                    "SELECT COUNT(*) FROM dbo.Campos WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
            }
            finally
            {
                await transaccion.RollbackAsync();
                await transaccion.DisposeAsync();
                await conexion.DisposeAsync();
            }

            // Al liberar el lock externo, la operación vuelve a funcionar.
            var accessorLibre = new TenantScopeAccessor();
            using (accessorLibre.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessorLibre);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);

                var creado = await campoService.CreateAsync(new Campo
                {
                    Nombre = $"Campo libre {sufijo}",
                    Latitud = -34,
                    Longitud = -58
                });

                Assert.True(creado.Success, creado.ErrorMessage);
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task PlanLicenciaLock_ConEnableRetryOnFailure_CreaCampoEnTransaccion()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var nombreCampo = $"Campo retry {sufijo}";

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessor, retryOnFailure: true);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(1, 1);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);

                var creado = await campoService.CreateAsync(new Campo
                {
                    Nombre = nombreCampo,
                    Latitud = -34,
                    Longitud = -58
                });

                Assert.True(creado.Success, creado.ErrorMessage);
            }

            Assert.Equal(1, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo));
        }
    }

    [Fact]
    public async Task PlanLicenciaLock_ConTransaccionAmbiente_ReutilizaYRespetaRollbackExterno()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var nombreCampo = $"Campo ambiente {sufijo}";

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(1, 1);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);

                await using var transaccion = await context.Database.BeginTransactionAsync();
                var creado = await campoService.CreateAsync(new Campo
                {
                    Nombre = nombreCampo,
                    Latitud = -34,
                    Longitud = -58
                });
                Assert.True(creado.Success, creado.ErrorMessage);
                Assert.Same(transaccion, context.Database.CurrentTransaction);

                await transaccion.RollbackAsync();
            }

            Assert.Equal(0, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo));
        }
    }

    [Fact]
    public async Task PlanLicenciaLock_ConTransaccionAmbienteYLockOcupado_DevuelveConcurrencyError()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var nombreCampo = $"Campo ambiente bloqueado {sufijo}";

        var (conexion, transaccionExterna) = await TomarAppLockAsync(
            _fixture.AdminConnectionString, "plan-licencia:1");
        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(1, 1);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);

                await using var transaccionAmbiente = await context.Database.BeginTransactionAsync();
                var resultado = await campoService.CreateAsync(new Campo
                {
                    Nombre = nombreCampo,
                    Latitud = -34,
                    Longitud = -58
                });

                Assert.False(resultado.Success);
                Assert.Equal("CONCURRENCY_ERROR", resultado.ErrorCode);
                Assert.Equal("Hay otra operación en curso para esta licencia. Intentá nuevamente.", resultado.ErrorMessage);
                await transaccionAmbiente.RollbackAsync();
            }
        }
        finally
        {
            await transaccionExterna.RollbackAsync();
            await transaccionExterna.DisposeAsync();
            await conexion.DisposeAsync();
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo));
        }

        Assert.Equal(0, await ContarAdminSistemaAsync(
            _fixture.AdminConnectionString,
            "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre = @Nombre;", ("@Nombre", nombreCampo)));
    }

    [Fact]
    public async Task ActualizarConLotes_Concurrente_NoExcedeLimiteNiDejaCampaniaHuerfana()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaAsync(
            _fixture.AdminConnectionString, $"IT Update Atomico {sufijo}", esPlanGratuito: true);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña atomica {sufijo}", estado: 0);
        var idCampo = await CrearCampoAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo atomico {sufijo}", 100);

        try
        {
            async Task<OperationResult<Campania>> ActualizarAsync(string nombre)
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-locks", false)))
                {
                    await using var context = CrearContexto(accessor);
                    var unitOfWork = new UnitOfWork(context);
                    var user = CrearUserContext(idLicencia, idCampania);
                    var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                    var service = new CampaniaService(
                        unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);

                    var entity = new Campania
                    {
                        Id = idCampania,
                        Nombre = nombre,
                        EstadosCampania = EstadosCamapaña.EnCurso,
                        FechaInicio = TimeHelper.GetArgentinaTime()
                    };
                    var lotes = Enumerable.Range(1, 6)
                        .Select(i => new Lote
                        {
                            Nombre = $"{nombre}-Lote {i}",
                            IdCampo = idCampo,
                            IdCampania = 999,
                            SuperficieHectareas = 10
                        })
                        .ToList();
                    return await service.ActualizarConLotesAsync(idCampania, entity, lotes);
                }
            }

            var resultados = await Task.WhenAll(
                ActualizarAsync($"Ganadora A {sufijo}"),
                ActualizarAsync($"Ganadora B {sufijo}"));

            Assert.Equal(1, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "PLAN_LIMIT"));
            Assert.Equal(6, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @Id;", ("@Id", idLicencia)));

            var ganador = resultados.Single(r => r.Success).Data!.Nombre;
            var nombreGuardado = await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campanias WHERE Id = @Id AND Nombre = @Nombre;",
                ("@Id", idCampania), ("@Nombre", ganador));
            Assert.Equal(1, nombreGuardado);
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task ActualizarConLotes_CuandoFallaAltaDeLotes_RevierteCampaniaCompleta()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var nombreOriginal = $"Campaña original {sufijo}";
        var idLicencia = await CrearLicenciaAsync(
            _fixture.AdminConnectionString, $"IT Update Rollback {sufijo}", esPlanGratuito: false);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, nombreOriginal, estado: 0);
        var idCampo = await CrearCampoAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo rollback {sufijo}", 100);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var planMock = new Mock<IPlanLicenciaService>();
                planMock
                    .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                    .ReturnsAsync(OperationResult.SuccessResult());
                planMock
                    .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                    .ReturnsAsync(OperationResult.SuccessResult());
                var service = new CampaniaService(
                    unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, planMock.Object);

                var entity = new Campania
                {
                    Id = idCampania,
                    Nombre = $"No debe quedar {sufijo}",
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                };
                var loteInvalido = new Lote
                {
                    Nombre = $"Lote invalido {sufijo}",
                    IdCampo = 999999,
                    SuperficieHectareas = 10
                };

                var resultado = await service.ActualizarConLotesAsync(
                    idCampania, entity, new List<Lote> { loteInvalido });

                Assert.False(resultado.Success);
                Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            }

            Assert.Equal(1, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campanias WHERE Id = @Id AND Nombre = @Nombre;",
                ("@Id", idCampania), ("@Nombre", nombreOriginal)));
            Assert.Equal(0, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
            Assert.Equal(1, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Id = @Id;", ("@Id", idCampo)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task ActualizarConLotes_CampoAjeno_RevierteTransaccionSinModificarCampania()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var nombreOriginal = $"Campaña original {sufijo}";
        var idLicencia = await CrearLicenciaAsync(
            _fixture.AdminConnectionString, $"IT Update Falla {sufijo}", esPlanGratuito: false);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, nombreOriginal, estado: 0);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-locks", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var service = new CampaniaService(
                    unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);

                var entity = new Campania
                {
                    Id = idCampania,
                    Nombre = $"No debe quedar {sufijo}",
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                };
                var resultado = await service.ActualizarConLotesAsync(
                    idCampania,
                    entity,
                    new List<Lote>
                    {
                        new() { Nombre = "Lote ajeno", IdCampo = 2, SuperficieHectareas = 10 }
                    });

                Assert.False(resultado.Success);
                Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            }

            Assert.Equal(1, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campanias WHERE Id = @Id AND Nombre = @Nombre;",
                ("@Id", idCampania), ("@Nombre", nombreOriginal)));
            Assert.Equal(0, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task Importacion_CancelacionEnFila_RevierteTodoLoPersistidoEnLaTransaccion()
    {
        var marca = $"impcancel-{Guid.NewGuid():N}"[..16];
        var nombreCampo1 = $"{marca}-Campo 1";
        var csv = "Campo,Lote,Latitud,Longitud\n" +
                  $"{nombreCampo1},{marca}-Lote 1,-34,-58\n" +
                  $"{marca}-Campo 2,{marca}-Lote 2,-34,-58\n";

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(1, 1);
                var llamadasCampo = 0;
                var campoMock = new Mock<ICampoService>();
                campoMock
                    .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                    .Returns(async (Campo campo) =>
                    {
                        if (Interlocked.Increment(ref llamadasCampo) == 1)
                        {
                            context.Campos.Add(campo);
                            await context.SaveChangesAsync();
                            return OperationResult<Campo>.SuccessResult(campo);
                        }

                        throw new OperationCanceledException("cancelado a mitad de importación");
                    });
                var loteMock = new Mock<ILoteService>();
                loteMock
                    .Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                    .Returns((Lote lote) =>
                    {
                        lote.Id = 777;
                        return Task.FromResult(OperationResult<Lote>.SuccessResult(lote));
                    });

                var plan = new PlanLicenciaService(
                    unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var servicio = new ImportacionService(
                    unitOfWork,
                    campoMock.Object,
                    loteMock.Object,
                    plan,
                    user,
                    Mock.Of<IConfiguration>(),
                    NullLogger<ImportacionService>.Instance);

                var resultado = await servicio.ConfirmarAsync(
                    "cancelada.csv", Encoding.UTF8.GetBytes(csv));

                Assert.False(resultado.Success);
                Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            }

            Assert.Equal(0, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%")));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Lotes WHERE Nombre LIKE @Patron; DELETE FROM dbo.Campos WHERE Nombre LIKE @Patron;",
                ("@Patron", marca + "%"));
        }
    }

    [Fact]
    public async Task Importacion_ConLockSqlTomadoPorOtraInstancia_DevuelveConcurrencyError()
    {
        var marca = $"implock-{Guid.NewGuid():N}"[..16];
        var csv = $"Campo,Lote,Latitud,Longitud\n{marca}-Campo,{marca}-Lote,-34,-58\n";

        var (conexion, transaccion) = await TomarAppLockAsync(
            _fixture.AdminConnectionString, "importacion:1:1");
        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(1, 1);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
                var loteService = new LoteService(
                    unitOfWork, NullLogger<LoteService>.Instance, user, plan);
                var servicio = new ImportacionService(
                    unitOfWork,
                    campoService,
                    loteService,
                    plan,
                    user,
                    Mock.Of<IConfiguration>(),
                    NullLogger<ImportacionService>.Instance);

                var resultado = await servicio.ConfirmarAsync(
                    "bloqueada.csv", Encoding.UTF8.GetBytes(csv));

                Assert.False(resultado.Success);
                Assert.Equal("CONCURRENCY_ERROR", resultado.ErrorCode);
                Assert.Equal("Hay otra operación en curso para esta licencia. Intentá nuevamente.", resultado.ErrorMessage);
            }

            Assert.Equal(0, await ContarAdminSistemaAsync(
                _fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%")));
        }
        finally
        {
            await transaccion.RollbackAsync();
            await transaccion.DisposeAsync();
            await conexion.DisposeAsync();
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Lotes WHERE Nombre LIKE @Patron; DELETE FROM dbo.Campos WHERE Nombre LIKE @Patron;",
                ("@Patron", marca + "%"));
        }
    }
}
