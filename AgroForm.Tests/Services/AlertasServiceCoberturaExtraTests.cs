using System.Globalization;
using System.Linq.Expressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;
using EfDbContext = Microsoft.EntityFrameworkCore.DbContext;

namespace AgroForm.Tests.Services
{
    public class AlertasServiceCoberturaExtraTests : ServiceTestBase
    {
        private static readonly DateTime FechaBase = new(2026, 7, 10, 7, 0, 0);

        private readonly IUnitOfWork _uow;
        private readonly IUserContext _userContext;
        private readonly Mock<IOpenMeteoService> _openMeteo = new();
        private readonly Mock<IEmailService> _email = new();
        private readonly Mock<IWebPushSenderService> _webPush = new();
        private readonly Mock<IAlertaWhatsAppSender> _whatsApp = new();

        public AlertasServiceCoberturaExtraTests()
        {
            _uow = GetService<IUnitOfWork>();
            _userContext = GetService<IUserContext>();

            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Returns(Task.CompletedTask);
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = true, StatusCode = 201 });
            _whatsApp.Setup(w => w.EnviarAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());
        }

        private sealed class QueryThrowingRepository<T> : IGenericRepository<T> where T : class
        {
            private readonly IGenericRepository<T> _inner;
            private readonly Func<Exception?> _queryException;

            public QueryThrowingRepository(IGenericRepository<T> inner, Func<Exception?> queryException)
            {
                _inner = inner;
                _queryException = queryException;
            }

            public Task<T?> GetAsync(Expression<Func<T, bool>> filtro) => _inner.GetAsync(filtro);
            public Task<List<T>> GetAllAsync(Expression<Func<T, bool>>? filtro = null) => _inner.GetAllAsync(filtro);
            public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);
            public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);
            public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);
            public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);
            public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);
            public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);

            public IQueryable<T> Query()
            {
                var exception = _queryException();
                return exception == null ? _inner.Query() : throw exception;
            }

            public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);
            public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
        }

        private sealed class AlertasTestUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Dictionary<Type, int> _queryCalls = new();
            private readonly Func<Type, int, Exception?>? _queryException;
            private readonly Func<EfDbContext, Exception?>? _saveException;

            public AlertasTestUnitOfWork(
                IUnitOfWork inner,
                Func<Type, int, Exception?>? queryException = null,
                Func<EfDbContext, Exception?>? saveException = null)
            {
                _inner = inner;
                _queryException = queryException;
                _saveException = saveException;
            }

            public EfDbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                var repo = _inner.Repository<T>();
                if (_queryException == null)
                    return repo;

                return new QueryThrowingRepository<T>(repo, () =>
                {
                    var type = typeof(T);
                    var count = _queryCalls.TryGetValue(type, out var actual) ? actual + 1 : 1;
                    _queryCalls[type] = count;
                    return _queryException(type, count);
                });
            }

            public Task<int> SaveAsync()
            {
                if (_saveException != null)
                {
                    var exception = _saveException(_inner.Context);
                    if (exception != null)
                        throw exception;
                }

                return _inner.SaveAsync();
            }
        }

        private sealed class NullMessageException : Exception
        {
            public override string Message => null!;
        }

        private sealed class CancelingOpenMeteoService : IOpenMeteoService
        {
            private readonly CancellationTokenSource _cts;

            public CancelingOpenMeteoService(CancellationTokenSource cts)
            {
                _cts = cts;
            }

            public Task<OpenMeteoResponse?> ObtenerPronosticoAsync(
                double? latitud, double? longitud, CancellationToken cancellationToken = default)
                => Task.FromResult<OpenMeteoResponse?>(null);

            public Task<OperationResult<List<PrecipitacionDiariaDto>>> ObtenerPrecipitacionDiariaAsync(
                double latitud, double longitud, DateTime desde, DateTime hasta,
                CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    new List<PrecipitacionDiariaDto>()));

            public Task<OpenMeteoResponse?> ObtenerPronosticoAlertasAsync(
                double? latitud, double? longitud, CancellationToken cancellationToken = default)
            {
                _cts.Cancel();
                return Task.FromException<OpenMeteoResponse?>(new OperationCanceledException());
            }
        }

        private AlertasService CrearServicio(
            IUnitOfWork? uow = null,
            IOpenMeteoService? openMeteo = null,
            IEmailService? email = null,
            IWebPushSenderService? push = null,
            IAlertaWhatsAppSender? whatsApp = null,
            IUserContext? user = null,
            IConfiguration? configuration = null,
            IConsumoServicioService? consumo = null)
        {
            return new AlertasService(
                uow ?? _uow,
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                user ?? _userContext,
                TenantAccessor,
                openMeteo ?? _openMeteo.Object,
                email ?? _email.Object,
                push ?? _webPush.Object,
                whatsApp ?? _whatsApp.Object,
                configuration,
                consumo);
        }

        private async Task SembrarPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 10,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 30,
                CupoIAMes = 30,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 11,
                Codigo = PlanLicencia.CodigoGratuito,
                Nombre = "Gratuito",
                PermiteWhatsApp = false,
                CupoWhatsAppMes = 0,
                CupoIAMes = 0,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 12,
                Codigo = "SinCupo",
                Nombre = "Sin cupo",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 0,
                CupoIAMes = 30,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 13,
                Codigo = "SinLimite",
                Nombre = "Sin límite",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = null,
                CupoIAMes = 30,
                Activo = true
            });
        }

        private async Task SembrarBaseAsync(bool conCoordenadas = true, int? idPlan = null)
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = idPlan ?? 11,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                IdPlan = 11,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campo Norte",
                Latitud = conCoordenadas ? -34.6 : null,
                Longitud = conCoordenadas ? -58.4 : null
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Campo Ajeno",
                Latitud = -31.4,
                Longitud = -64.2
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Nombre = "Lote 1"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                IdLicencia = 2,
                IdCampo = 2,
                IdCampania = 2,
                Nombre = "Lote Ajeno"
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Uno",
                Email = "admin@test.local",
                PhoneNumber = "+5491111111111",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new VinculoWhatsApp
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                TelefonoNormalizado = "+5491111111111",
                Estado = EstadoVinculoWhatsApp.Verificado,
                Activo = true,
                FechaVerificacion = new DateTime(2026, 1, 1, 8, 0, 0)
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Operador",
                Email = "op@test.local",
                PhoneNumber = "+5491122222222",
                Rol = Roles.Operador,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 3,
                IdLicencia = 2,
                Nombre = "Ajeno",
                Email = "ajeno@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Producto Ajeno",
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito Central",
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Depósito Ajeno",
                Activo = true
            });
        }

        private async Task SembrarReglaAsync(
            int id,
            TipoAlerta tipo,
            string parametrosJson,
            string canales = "app",
            int? idCampo = 1,
            int? idLote = null,
            int idCreador = 1,
            bool activa = true,
            int idLicencia = 1)
        {
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampo = idCampo,
                IdLote = idLote,
                Tipo = tipo,
                ParametrosJson = parametrosJson,
                Canales = canales,
                IdUsuarioCreador = idCreador,
                Activa = activa,
                Descripcion = $"Regla {id}"
            });
        }

        private static OpenMeteoResponse Pronostico(
            DateTime[] dias,
            double[]? tmin = null,
            double[]? precip = null,
            double[]? prob = null,
            double[]? viento = null,
            OpenMeteoHourly? hourly = null)
        {
            return new OpenMeteoResponse
            {
                Daily = new OpenMeteoDaily
                {
                    Time = dias.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList(),
                    Temperature2mMin = tmin?.ToList(),
                    PrecipitationSum = precip?.ToList(),
                    PrecipitationProbabilityMax = prob?.ToList(),
                    WindSpeed10mMax = viento?.ToList()
                },
                Hourly = hourly
            };
        }

        private static OpenMeteoHourly Horario(DateTime dia, double temp, double rh)
        {
            return new OpenMeteoHourly
            {
                Time = new List<string> { dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T12:00" },
                Temperature2m = new List<double?> { temp },
                RelativeHumidity2m = new List<double?> { rh }
            };
        }

        private async Task<List<AlertaEnviada>> AlertasAsync()
        {
            DbContext.ChangeTracker.Clear();
            return await DbContext.Set<AlertaEnviada>()
                .Where(a => a.IdLicencia == 1)
                .OrderBy(a => a.Id)
                .ToListAsync();
        }

        private static ReglaAlertaRequest RequestHeladaValida() => new()
        {
            Tipo = TipoAlerta.Helada,
            IdCampo = 1,
            ParametrosJson = "{\"TemperaturaMinimaC\":0}",
            Canales = "app"
        };

        // ============================================================
        // Reglas: CRUD, errores y métodos genéricos
        // ============================================================

        [Fact]
        public async Task ListarReglasYObtenerRegla_ExitoYErroresDeBase()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            DbContext.ChangeTracker.Clear();
            var normal = CrearServicio();

            // Act
            var listado = await normal.ListarReglasAsync();
            var regla = await normal.ObtenerReglaAsync(1);

            // Assert
            Assert.True(listado.Success);
            Assert.Single(listado.Data!);
            Assert.True(regla.Success);
            Assert.Equal(1, regla.Data!.Id);

            // Arrange error
            var uow = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(ReglaAlerta)
                    ? new InvalidOperationException("db caida")
                    : null);
            var fallido = CrearServicio(uow: uow);

            // Act error
            var listadoError = await fallido.ListarReglasAsync();
            var reglaError = await fallido.ObtenerReglaAsync(1);

            // Assert error
            Assert.False(listadoError.Success);
            Assert.Equal("DATABASE_ERROR", listadoError.ErrorCode);
            Assert.Equal("No se pudieron obtener las reglas de alerta.", listadoError.ErrorMessage);
            Assert.False(reglaError.Success);
            Assert.Equal("DATABASE_ERROR", reglaError.ErrorCode);
            Assert.Equal("No se pudo obtener la regla de alerta.", reglaError.ErrorMessage);
        }

        [Fact]
        public async Task ActualizarYEliminarRegla_ErroresDeBaseYIdInvalido()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            DbContext.ChangeTracker.Clear();
            var normal = CrearServicio();
            var idInvalido = await normal.ActualizarReglaAsync(0, RequestHeladaValida());
            Assert.False(idInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", idInvalido.ErrorCode);

            var uow = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<ReglaAlerta>()
                    .Any(e => e.State == EntityState.Modified || e.State == EntityState.Deleted)
                    ? new InvalidOperationException("db caida")
                    : null);
            var fallido = CrearServicio(uow: uow);

            // Act
            var actualizar = await fallido.ActualizarReglaAsync(1, new ReglaAlertaRequest
            {
                Id = 1,
                Tipo = TipoAlerta.Lluvia,
                IdCampo = 1,
                ParametrosJson = "{\"LluviaAcumuladaMm\":10}",
                Canales = "app"
            });
            DbContext.ChangeTracker.Clear();
            var eliminar = await fallido.EliminarReglaAsync(1);

            // Assert
            Assert.False(actualizar.Success);
            Assert.Equal("DATABASE_ERROR", actualizar.ErrorCode);
            Assert.Equal("No se pudo guardar la regla de alerta.", actualizar.ErrorMessage);
            Assert.False(eliminar.Success);
            Assert.Equal("DATABASE_ERROR", eliminar.ErrorCode);
            Assert.Equal("No se pudo eliminar la regla de alerta.", eliminar.ErrorMessage);
        }

        [Fact]
        public async Task CrearRegla_ErroresDeBaseYTenantViolation_DevuelvenError()
        {
            // Arrange
            await SembrarBaseAsync();
            var uowTenant = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<ReglaAlerta>()
                    .Any(e => e.State == EntityState.Added)
                    ? new TenantViolationException("licencia")
                    : null);
            var servicioTenant = CrearServicio(uow: uowTenant);

            // Act
            var tenant = await servicioTenant.CrearReglaAsync(RequestHeladaValida());

            // Assert
            Assert.False(tenant.Success);
            Assert.Equal("VALIDATION_ERROR", tenant.ErrorCode);
            Assert.Equal("No se pudo guardar la regla de alerta.", tenant.ErrorMessage);

            // Arrange
            DbContext.ChangeTracker.Clear();
            var uowDb = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<ReglaAlerta>()
                    .Any(e => e.State == EntityState.Added)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioDb = CrearServicio(uow: uowDb);

            // Act
            var db = await servicioDb.CrearReglaAsync(RequestHeladaValida());

            // Assert
            Assert.False(db.Success);
            Assert.Equal("DATABASE_ERROR", db.ErrorCode);
            Assert.Equal("No se pudo guardar la regla de alerta.", db.ErrorMessage);
        }

        [Fact]
        public async Task MetodosGenericos_CreateAsyncUpdateAsyncValidateAsync_Ramas()
        {
            // Arrange
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            // Act
            var crearInvalido = await servicio.CreateAsync(new ReglaAlerta
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{}",
                Canales = "app"
            });
            var actualizarNoExiste = await servicio.UpdateAsync(new ReglaAlerta
            {
                Id = 999,
                IdCampo = 1,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });
            var validarNulo = await servicio.ValidateAsync(null!);
            var validarValido = await servicio.ValidateAsync(new ReglaAlerta
            {
                IdCampo = 1,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            });

            // Assert
            Assert.False(crearInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", crearInvalido.ErrorCode);
            Assert.False(actualizarNoExiste.Success);
            Assert.Equal("NOT_FOUND", actualizarNoExiste.ErrorCode);
            Assert.False(validarNulo.Success);
            Assert.Equal("VALIDATION_ERROR", validarNulo.ErrorCode);
            Assert.True(validarValido.Success);
        }

        [Fact]
        public async Task CrearRegla_WhatsAppSinLicenciaYPlanSinLimite_Comportamiento()
        {
            // Arrange: licencia inexistente
            await SembrarBaseAsync();
            var usuarioSinLicencia = new Mock<IUserContext>();
            usuarioSinLicencia.SetupGet(u => u.IdLicencia).Returns(3);
            usuarioSinLicencia.SetupGet(u => u.IdUsuario).Returns(1);
            usuarioSinLicencia.SetupGet(u => u.UserName).Returns("testuser");
            usuarioSinLicencia.SetupGet(u => u.IsSuperAdmin).Returns(false);
            var servicioSinLicencia = CrearServicio(user: usuarioSinLicencia.Object);

            // Act
            var sinLicencia = await servicioSinLicencia.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "whatsapp"
            });

            // Assert
            Assert.False(sinLicencia.Success);
            Assert.Equal("NOT_FOUND", sinLicencia.ErrorCode);
            Assert.Equal("No se encontró la licencia activa.", sinLicencia.ErrorMessage);

            // Arrange: plan con WhatsApp y cupo sin límite (null)
            await AddTestDataAsync(new Licencia
            {
                Id = 14,
                RazonSocial = "Sin límite",
                Activo = true,
                IdPlan = 13,
                EsPlanGratuito = false
            });
            var usuarioPlan = new Mock<IUserContext>();
            usuarioPlan.SetupGet(u => u.IdLicencia).Returns(14);
            usuarioPlan.SetupGet(u => u.IdUsuario).Returns(1);
            usuarioPlan.SetupGet(u => u.UserName).Returns("testuser");
            usuarioPlan.SetupGet(u => u.IsSuperAdmin).Returns(false);
            var servicioPlan = CrearServicio(user: usuarioPlan.Object);
            using var scope = TenantAccessor.BeginScope(new TenantScope(14, 1, 1, "testuser", false));

            // Act
            var planSinLimite = await servicioPlan.CrearReglaAsync(new ReglaAlertaRequest
            {
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "whatsapp"
            });

            // Assert
            Assert.True(planSinLimite.Success, planSinLimite.ErrorMessage);
            Assert.Equal("whatsapp", planSinLimite.Data!.Canales);
        }

        // ============================================================
        // Parsers y helpers puros
        // ============================================================

        [Fact]
        public void ParsearParametros_RamasDeValidacionNoCubiertas_DevuelvenErrorOExito()
        {
            // Helada
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Helada, new string('x', 2001)).Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Helada, null).Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Helada, "{\" \":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Helada, "{\"TemperaturaMinimaC\":1e400}").Success);

            var tipoInvalido = AlertasService.ParsearParametros((TipoAlerta)99, "{\"TemperaturaMinimaC\":0}");
            Assert.False(tipoInvalido.Success);
            Assert.Equal("El tipo de alerta no es válido.", tipoInvalido.ErrorMessage);

            // Lluvia
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"Otro\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":-1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":\"10\"}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":\"50\"}").Success);
            Assert.True(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":0}").Success);
            Assert.True(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":500}").Success);
            Assert.True(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":0}").Success);
            Assert.True(AlertasService.ParsearParametros(TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":100}").Success);

            // Ventana
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion, "{\"Otro\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":\"10\",\"DeltaTMin\":0,\"DeltaTMax\":5,\"LluviaMaxMm\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":-1,\"DeltaTMin\":0,\"DeltaTMax\":5,\"LluviaMaxMm\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":10,\"DeltaTMin\":-11,\"DeltaTMax\":5,\"LluviaMaxMm\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":10,\"DeltaTMin\":\"0\",\"DeltaTMax\":5,\"LluviaMaxMm\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":10,\"DeltaTMin\":0,\"DeltaTMax\":31,\"LluviaMaxMm\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":10,\"DeltaTMin\":0,\"DeltaTMax\":\"5\",\"LluviaMaxMm\":1}").Success);
            Assert.True(AlertasService.ParsearParametros(TipoAlerta.VentanaAplicacion,
                "{\"VientoMaxKmH\":0,\"DeltaTMin\":-10,\"DeltaTMax\":30,\"LluviaMaxMm\":0}").Success);

            // Recordatorio
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-12-31T09:00\",\"Mensaje\":\"x\",\"Otro\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Recordatorio,
                "{\"Mensaje\":\"x\"}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.Recordatorio,
                "{\"FechaHora\":123,\"Mensaje\":\"x\"}").Success);

            // Stock
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.StockMinimo,
                "{\"IdProducto\":1,\"Umbral\":1,\"Otro\":1}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.StockMinimo,
                "{\"IdProducto\":1,\"Umbral\":\"1\"}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.StockMinimo,
                "{\"IdProducto\":1,\"Umbral\":1,\"IdDeposito\":\"1\"}").Success);
            Assert.False(AlertasService.ParsearParametros(TipoAlerta.StockMinimo,
                "{\"IdProducto\":\"1\",\"Umbral\":1}").Success);

            // Fecha y canales
            Assert.Null(AlertasService.ParsearFechaHoraArgentina("2026-99-99T09:00Z"));
            Assert.False(AlertasService.NormalizarCanales(null).Success);
            Assert.False(AlertasService.NormalizarCanales(",").Success);
            var canales = AlertasService.NormalizarCanales(" APP, email, app ");
            Assert.True(canales.Success);
            Assert.Equal(new List<string> { "app", "email" }, canales.Data!);
        }

        [Fact]
        public void CalcularDeltaTDiario_RamasIncompletasYValoresInvalidos()
        {
            // Componentes nulos
            Assert.Null(AlertasService.CalcularDeltaTDiario(null, FechaBase.Date));
            Assert.Null(AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = null,
                Temperature2m = new List<double?> { 25 },
                RelativeHumidity2m = new List<double?> { 50 }
            }, FechaBase.Date));
            Assert.Null(AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = new List<string>(),
                Temperature2m = null,
                RelativeHumidity2m = new List<double?> { 50 }
            }, FechaBase.Date));

            // Arrays desfasados y fecha inválida
            var desfasado = AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = new List<string> { "2026-07-10T07:00", "2026-07-10T08:00" },
                Temperature2m = new List<double?> { 25 },
                RelativeHumidity2m = new List<double?> { 50, 50 }
            }, FechaBase.Date);
            Assert.True(desfasado.HasValue);

            Assert.Null(AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = new List<string> { "fecha-invalida" },
                Temperature2m = new List<double?> { 25 },
                RelativeHumidity2m = new List<double?> { 50 }
            }, FechaBase.Date));

            // Valores nulos/no finitos y día/hora fuera de rango
            var conValoresInvalidos = AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = new List<string>
                {
                    "2026-07-09T12:00",
                    "2026-07-10T05:00",
                    "2026-07-10T21:00",
                    "2026-07-10T07:00",
                    "2026-07-10T08:00",
                    "2026-07-10T09:00",
                    "2026-07-10T10:00",
                    "2026-07-10T11:00"
                },
                Temperature2m = new List<double?> { 25, 25, 25, null, 25, double.NaN, double.PositiveInfinity, 26 },
                RelativeHumidity2m = new List<double?> { 50, 50, 50, 50, null, 50, 50, double.PositiveInfinity }
            }, FechaBase.Date);
            Assert.Null(conValoresInvalidos);

            // Cálculo válido con un solo tramo
            var valido = AlertasService.CalcularDeltaTDiario(new OpenMeteoHourly
            {
                Time = new List<string> { "2026-07-10T07:00" },
                Temperature2m = new List<double?> { 25 },
                RelativeHumidity2m = new List<double?> { 50 }
            }, FechaBase.Date);
            Assert.True(valido.HasValue);
            Assert.True(valido!.Value > 0);

            // ΔT no finito cae a cero
            Assert.Equal(0d, AlertasService.CalcularDeltaT(double.NaN, 50));
        }

        // ============================================================
        // Preferencias, historial y opciones
        // ============================================================

        [Fact]
        public async Task Preferencias_ValidacionesYErroresDeBase()
        {
            // Arrange
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            // Act
            var canalNulo = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest { Canal = null });
            var horaNegativa = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = "app",
                HoraSilencioDesde = -1,
                HoraSilencioHasta = 5
            });
            var bordeValido = await servicio.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = "app",
                HoraSilencioDesde = 0,
                HoraSilencioHasta = 23
            });

            // Assert
            Assert.False(canalNulo.Success);
            Assert.Equal("VALIDATION_ERROR", canalNulo.ErrorCode);
            Assert.False(horaNegativa.Success);
            Assert.Equal("VALIDATION_ERROR", horaNegativa.ErrorCode);
            Assert.True(bordeValido.Success, bordeValido.ErrorMessage);

            // Arrange error de guardado
            DbContext.ChangeTracker.Clear();
            var uowSave = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<PreferenciaAlertaUsuario>()
                    .Any(e => e.State == EntityState.Added || e.State == EntityState.Modified)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioSave = CrearServicio(uow: uowSave);

            // Act
            var guardarError = await servicioSave.GuardarPreferenciaAsync(new PreferenciaAlertaRequest
            {
                Canal = "email",
                Activo = true
            });

            // Assert
            Assert.False(guardarError.Success);
            Assert.Equal("DATABASE_ERROR", guardarError.ErrorCode);
            Assert.Equal("No se pudo guardar la preferencia de alertas.", guardarError.ErrorMessage);

            // Arrange error de listado
            DbContext.ChangeTracker.Clear();
            var uowQuery = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(PreferenciaAlertaUsuario)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioQuery = CrearServicio(uow: uowQuery);

            // Act
            var listarError = await servicioQuery.ListarPreferenciasAsync();

            // Assert
            Assert.False(listarError.Success);
            Assert.Equal("DATABASE_ERROR", listarError.ErrorCode);
            Assert.Equal("No se pudieron obtener las preferencias de alertas.", listarError.ErrorMessage);
        }

        [Fact]
        public async Task HistorialYOpciones_ErroresDeBase()
        {
            // Arrange
            var uowHistorial = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(AlertaEnviada)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioHistorial = CrearServicio(uow: uowHistorial);

            // Act
            var historial = await servicioHistorial.ListarHistorialAsync();

            // Assert
            Assert.False(historial.Success);
            Assert.Equal("DATABASE_ERROR", historial.ErrorCode);
            Assert.Equal("No se pudo obtener el historial de alertas.", historial.ErrorMessage);

            // Arrange
            var uowOpciones = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(Campo)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioOpciones = CrearServicio(uow: uowOpciones);

            // Act
            var opciones = await servicioOpciones.ObtenerOpcionesAsync();

            // Assert
            Assert.False(opciones.Success);
            Assert.Equal("DATABASE_ERROR", opciones.ErrorCode);
            Assert.Equal("No se pudieron obtener las opciones de alertas.", opciones.ErrorMessage);
        }

        // ============================================================
        // Evaluación: licencias, clima y ubicaciones
        // ============================================================

        [Fact]
        public async Task EvaluarLicencia_MiLicenciaYLicenciaInactiva()
        {
            // Arrange
            await SembrarBaseAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 9,
                RazonSocial = "Licencia inactiva",
                Activo = false,
                IdPlan = 11,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = 50,
                IdLicencia = 9,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app",
                IdUsuarioCreador = 1,
                Activa = true
            });
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            // Act
            var miLicencia = await servicio.EvaluarMiLicenciaAsync();
            var inactiva = await servicio.EvaluarLicenciaAsync(9, FechaBase);

            // Assert
            Assert.True(miLicencia.Success);
            Assert.Equal(1, miLicencia.Data!.IdLicencia);
            Assert.True(inactiva.Success);
            Assert.Equal(0, inactiva.Data!.ReglasEvaluadas);
            Assert.Equal(0, inactiva.Data.AlertasEnviadas);
            _openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EvaluarLicencia_OpenMeteoNuloYRespuestasIncompletas_OmitePorClima()
        {
            // Arrange: sin servicio Open-Meteo
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            DbContext.ChangeTracker.Clear();
            var servicioSinMeteo = new AlertasService(
                _uow,
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                _userContext,
                TenantAccessor,
                openMeteo: null,
                emailService: _email.Object,
                webPushSender: _webPush.Object,
                whatsAppSender: _whatsApp.Object,
                configuration: null);

            // Act
            var sinMeteo = await servicioSinMeteo.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(sinMeteo.Success);
            Assert.Equal(1, sinMeteo.Data!.OmitidasPorClima);
            Assert.Equal(0, sinMeteo.Data.EventosDetectados);

            var fecha = FechaBase.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var scenarios = new (TipoAlerta Tipo, string Param, OpenMeteoResponse Resp)[]
            {
                (TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", new OpenMeteoResponse { Daily = null }),
                (TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily { Time = new List<string>(), Temperature2mMin = new List<double> { -1 } }
                }),
                (TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily { Time = new List<string> { fecha }, Temperature2mMin = null }
                }),
                (TipoAlerta.Lluvia, "{\"LluviaAcumuladaMm\":10}", new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily
                    {
                        Time = new List<string> { fecha },
                        PrecipitationSum = null,
                        PrecipitationProbabilityMax = null
                    }
                }),
                (TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":10,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { fecha },
                            WindSpeed10mMax = null,
                            PrecipitationSum = new List<double> { 0 }
                        },
                        Hourly = Horario(FechaBase.Date, 25, 50)
                    }),
                (TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":10,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { fecha },
                            WindSpeed10mMax = new List<double> { 5 },
                            PrecipitationSum = null
                        },
                        Hourly = Horario(FechaBase.Date, 25, 50)
                    }),
                (TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":10,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { fecha },
                            WindSpeed10mMax = new List<double> { 5 },
                            PrecipitationSum = new List<double> { 0 }
                        },
                        Hourly = null
                    })
            };

            foreach (var scenario in scenarios)
            {
                await ClearDatabaseAsync();
                await SembrarBaseAsync();
                await SembrarReglaAsync(1, scenario.Tipo, scenario.Param, "app");
                _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                        -34.6, -58.4, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(scenario.Resp);
                var servicio = CrearServicio();

                var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal(1, result.Data!.OmitidasPorClima);
                Assert.Equal(0, result.Data.EventosDetectados);
            }
        }

        [Fact]
        public async Task EvaluarLicencia_ClimaFechasArraysYValoresInvalidos_SeFiltran()
        {
            var hoy = FechaBase.Date;
            var manana = hoy.AddDays(1);
            var pasado = hoy.AddDays(2);
            var hoyTexto = hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var mananaTexto = manana.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var pasadoTexto = pasado.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var scenarios = new (string Nombre, TipoAlerta Tipo, string Param, OpenMeteoResponse Resp,
                int EventosEsperados, string? TextoEsperado)[]
            {
                ("helada-fechas-invalidas", TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { "fecha-invalida", mananaTexto, hoyTexto },
                            Temperature2mMin = new List<double> { -5, 5, double.NaN }
                        }
                    }, 0, null),
                ("helada-array-corto", TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { hoyTexto, mananaTexto },
                            Temperature2mMin = new List<double> { -5 }
                        }
                    }, 1, "Helada prevista"),
                ("lluvia-prob-sin-mm", TipoAlerta.Lluvia, "{\"ProbabilidadMinima\":80}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { hoyTexto },
                            PrecipitationSum = null,
                            PrecipitationProbabilityMax = new List<double> { 90 }
                        }
                    }, 1, "% de probabilidad"),
                ("ventana-array-corto-no-finito", TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":30,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { hoyTexto, mananaTexto, pasadoTexto },
                            WindSpeed10mMax = new List<double> { 10, double.PositiveInfinity },
                            PrecipitationSum = new List<double> { 0, 0, 0 }
                        },
                        Hourly = Horario(hoy, 25, 50)
                    }, 1, "Ventana de aplicación favorable"),
                ("ventana-umbral-superado", TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":0,\"DeltaTMax\":30,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { hoyTexto },
                            WindSpeed10mMax = new List<double> { 20 },
                            PrecipitationSum = new List<double> { 5 }
                        },
                        Hourly = Horario(hoy, 25, 50)
                    }, 0, null),
                ("ventana-deltat-menor-min", TipoAlerta.VentanaAplicacion,
                    "{\"VientoMaxKmH\":15,\"DeltaTMin\":25,\"DeltaTMax\":30,\"LluviaMaxMm\":1}",
                    new OpenMeteoResponse
                    {
                        Daily = new OpenMeteoDaily
                        {
                            Time = new List<string> { hoyTexto },
                            WindSpeed10mMax = new List<double> { 10 },
                            PrecipitationSum = new List<double> { 0 }
                        },
                        Hourly = Horario(hoy, 25, 50)
                    }, 0, null)
            };

            foreach (var scenario in scenarios)
            {
                await ClearDatabaseAsync();
                await SembrarBaseAsync();
                await SembrarReglaAsync(1, scenario.Tipo, scenario.Param, "app");
                _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                        -34.6, -58.4, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(scenario.Resp);
                var servicio = CrearServicio();

                var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

                Assert.True(result.Success, $"{scenario.Nombre}: {result.ErrorMessage}");
                Assert.Equal(scenario.EventosEsperados, result.Data!.EventosDetectados);
                if (scenario.EventosEsperados > 0)
                {
                    var alertas = await AlertasAsync();
                    Assert.Single(alertas);
                    if (scenario.TextoEsperado != null)
                        Assert.Contains(scenario.TextoEsperado, alertas[0].Mensaje);
                }
                else
                {
                    Assert.Empty(await AlertasAsync());
                }
            }
        }

        [Fact]
        public async Task EvaluarLicencia_RecordatorioUbicacionesYResolverCampoPorLote()
        {
            // Arrange
            await SembrarBaseAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 5,
                IdLicencia = 1,
                IdCampo = 99,
                IdCampania = 1,
                Nombre = "Lote Huerfano",
                SuperficieHectareas = 1m
            });
            await SembrarReglaAsync(1, TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-07-10T09:00\",\"Mensaje\":\"Sin ubicacion\"}",
                "app", idCampo: null, idLote: null);
            await SembrarReglaAsync(2, TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-07-10T09:00\",\"Mensaje\":\"Solo campo\"}",
                "app", idCampo: 1, idLote: null);
            await SembrarReglaAsync(3, TipoAlerta.Recordatorio,
                "{\"FechaHora\":\"2026-07-10T09:00\",\"Mensaje\":\"Solo lote\"}",
                "app", idCampo: null, idLote: 5);
            await SembrarReglaAsync(4, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}",
                "app", idCampo: null, idLote: 1);
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();
            var ahora = new DateTime(2026, 7, 10, 10, 0, 0);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, ahora);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(4, result.Data!.EventosDetectados);
            var alertas = await AlertasAsync();
            Assert.Equal(4, alertas.Count);
            Assert.Contains("tu licencia", alertas.Single(a => a.IdRegla == 1).Mensaje);
            Assert.Contains("(Campo Norte)", alertas.Single(a => a.IdRegla == 2).Mensaje);
            Assert.Contains("(Lote Huerfano)", alertas.Single(a => a.IdRegla == 3).Mensaje);
            Assert.Contains("Campo Norte / Lote 1", alertas.Single(a => a.IdRegla == 4).Mensaje);
        }

        [Fact]
        public async Task Evaluacion_DedupePrevioEnError_ReintentaYEnvia()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            await AddTestDataAsync(new AlertaEnviada
            {
                Id = 1,
                IdLicencia = 1,
                IdRegla = 1,
                Tipo = TipoAlerta.Helada,
                ClaveDedupe = "regla:1:helada:20260710",
                Canal = "app",
                Estado = EstadoAlertaEnviada.Error,
                Mensaje = "intento previo",
                FechaEvento = FechaBase.Date,
                Error = "falla previa"
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var servicio = CrearServicio();

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            Assert.Equal(0, result.Data.Duplicadas);
            var alertas = await AlertasAsync();
            var alerta = Assert.Single(alertas);
            Assert.Equal(EstadoAlertaEnviada.Enviada, alerta.Estado);
            Assert.DoesNotContain("intento previo", alerta.Mensaje ?? string.Empty);
        }

        // ============================================================
        // Evaluación: canales, dedupe, errores y marcadores
        // ============================================================

        [Fact]
        public async Task EvaluarLicencia_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            await SembrarBaseAsync();
            var uow = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(Licencia)
                    ? new InvalidOperationException("db caida")
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudieron evaluar las alertas.", result.ErrorMessage);
        }

        [Theory]
        [InlineData("UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal")]
        [InlineData("duplicate key row")]
        [InlineData("UNIQUE constraint failed")]
        [InlineData("")]
        public async Task EvaluarLicencia_RegistrarAlertaColisionDedupe_SumaDuplicada(string mensaje)
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var uow = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<AlertaEnviada>()
                    .Any(e => e.State == EntityState.Added)
                    ? (string.IsNullOrEmpty(mensaje)
                        ? new DbUpdateException("duplicate key direct")
                        : new DbUpdateException("colision", new InvalidOperationException(mensaje)))
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Duplicadas);
            Assert.Empty(await AlertasAsync());
        }

        [Fact]
        public async Task EvaluarLicencia_RegistrarAlertaExcepcionGenerica_AgregaErrorYDescarta()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var uow = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<AlertaEnviada>()
                    .Any(e => e.State == EntityState.Added)
                    ? new InvalidOperationException("boom")
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains(result.Data!.Errores, e => e.Contains("No se pudo registrar la alerta"));
            Assert.Empty(await AlertasAsync());
        }

        [Fact]
        public async Task EvaluarLicencia_RegistrarAlertaConContextoDescartado_NoRompe()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var uow = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx =>
                {
                    if (!ctx.ChangeTracker.Entries<AlertaEnviada>().Any(e => e.State == EntityState.Added))
                        return null;

                    ctx.Dispose();
                    return new InvalidOperationException("contexto descartado");
                });
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains(result.Data!.Errores, e => e.Contains("No se pudo registrar la alerta"));
        }

        [Fact]
        public async Task EvaluarLicencia_AppDbUpdateYExcepcionGenerica_RegistranErrorSinRomper()
        {
            // Arrange: DbUpdateException al guardar notificación
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var uowDb = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<Notificacion>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("colision", new InvalidOperationException("duplicate key notificacion"))
                    : null);
            var servicioDb = CrearServicio(uow: uowDb);

            // Act
            var rDb = await servicioDb.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(rDb.Success, rDb.ErrorMessage);
            var alertas = await AlertasAsync();
            var alerta = Assert.Single(alertas);
            Assert.Equal(EstadoAlertaEnviada.Error, alerta.Estado);
            Assert.Equal("No se pudo crear la notificación in-app.", alerta.Error);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<Notificacion>().CountAsync());

            // Arrange: excepción genérica al guardar notificación
            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var uowGen = new AlertasTestUnitOfWork(
                _uow,
                saveException: ctx => ctx.ChangeTracker.Entries<Notificacion>()
                    .Any(e => e.State == EntityState.Added)
                    ? new InvalidOperationException("boom")
                    : null);
            var servicioGen = CrearServicio(uow: uowGen);

            // Act
            var rGen = await servicioGen.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(rGen.Success, rGen.ErrorMessage);
            Assert.Contains(rGen.Data!.Errores, e => e.Contains("No se pudo registrar la alerta"));
            Assert.Empty(await AlertasAsync());
        }

        [Fact]
        public async Task EvaluarLicencia_EmailNullMessageYErrorLargo_UsaFallbackYRecorta()
        {
            // Arrange: excepción sin mensaje
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .ThrowsAsync(new NullMessageException());
            var servicio = CrearServicio();

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alerta.Estado);
            Assert.Equal("No se pudo enviar el email de la alerta.", alerta.Error);

            // Arrange: excepción con mensaje largo
            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .ThrowsAsync(new Exception(new string('e', 1500)));
            var servicioLargo = CrearServicio();

            // Act
            var resultLargo = await servicioLargo.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(resultLargo.Success, resultLargo.ErrorMessage);
            var alertaLargo = Assert.Single(await AlertasAsync());
            Assert.NotNull(alertaLargo.Error);
            Assert.Equal(1000, alertaLargo.Error!.Length);
        }

        [Fact]
        public async Task EvaluarLicencia_ResolverMarcaEmail_LicenciaEliminadaUsaNull()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push,email");
            var endpoint = "https://push.test/sub-1";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p256dh",
                Auth = "auth",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            MarcaEmailDto? marcaCapturada = null;
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) => marcaCapturada = marca)
                .Returns(Task.CompletedTask);
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    DbContext.ChangeTracker.Clear();
                    var licencia = DbContext.Licencias.FirstOrDefault(l => l.Id == 1);
                    if (licencia != null)
                    {
                        DbContext.Licencias.Remove(licencia);
                        DbContext.SaveChanges();
                    }
                    return Task.FromResult(new WebPushResultDto { Exito = true, StatusCode = 201 });
                });
            var servicio = CrearServicio();

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.AlertasEnviadas);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task EvaluarLicencia_ResolverMarcaEmail_ExcepcionUsaFallback()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            MarcaEmailDto? marcaCapturada = null;
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) => marcaCapturada = marca)
                .Returns(Task.CompletedTask);
            var uow = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, call) => t == typeof(Licencia) && call == 2
                    ? new InvalidOperationException("db marca")
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            Assert.Null(marcaCapturada);
        }

        [Fact]
        public async Task EvaluarLicencia_ResolverMarcaEmail_CancelacionSePropaga()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "email");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            using var cts = new CancellationTokenSource();
            var uow = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, call) =>
                {
                    if (t == typeof(Licencia) && call == 2)
                    {
                        cts.Cancel();
                        return new OperationCanceledException();
                    }
                    return null;
                });
            var servicio = CrearServicio(uow: uow);

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                servicio.EvaluarLicenciaAsync(1, FechaBase, cts.Token));
        }

        [Fact]
        public async Task EvaluarLicencia_OpenMeteoCancelacion_SePropaga()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "app");
            using var cts = new CancellationTokenSource();
            var openMeteo = new CancelingOpenMeteoService(cts);
            var servicio = new AlertasService(
                _uow,
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                _userContext,
                TenantAccessor,
                openMeteo,
                _email.Object,
                _webPush.Object,
                _whatsApp.Object,
                configuration: null);

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                servicio.EvaluarLicenciaAsync(1, FechaBase, cts.Token));
        }

        [Fact]
        public async Task EvaluarLicencia_PushLanzaExcepcion_RegistraErrorPorRegla()
        {
            // Arrange
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            var endpoint = "https://push.test/sub-1";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p",
                Auth = "a",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("push boom"));
            var servicio = CrearServicio();

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("Regla 1: error de evaluación.", result.Data!.Errores);
            Assert.Empty(await AlertasAsync());
        }

        [Fact]
        public async Task EvaluarLicencia_PushErroresSinMensaje_UsaFallbacks()
        {
            // Arrange: error sin mensaje
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            var endpoint = "https://push.test/sub-1";
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p",
                Auth = "a",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = false, Omitido = false, Error = null });
            var servicio = CrearServicio();

            // Act
            var result = await servicio.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var alerta = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alerta.Estado);
            Assert.Equal("No se pudo enviar la notificación push.", alerta.Error);

            // Arrange: omitido sin mensaje
            await ClearDatabaseAsync();
            await SembrarBaseAsync();
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "push");
            await AddTestDataAsync(new SuscripcionPush
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Endpoint = endpoint,
                EndpointHash = SuscripcionPushService.CalcularHashEndpoint(endpoint),
                P256dh = "p",
                Auth = "a",
                Activa = true
            });
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _webPush.Setup(p => p.EnviarAsync(
                    It.IsAny<SuscripcionPush>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebPushResultDto { Exito = false, Omitido = true, Error = null });
            var servicioOmitido = CrearServicio();

            // Act
            var resultOmitido = await servicioOmitido.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(resultOmitido.Success, resultOmitido.ErrorMessage);
            var alertaOmitida = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Omitida, alertaOmitida.Estado);
            Assert.Equal("Web Push omitido.", alertaOmitida.Error);
        }

        [Fact]
        public async Task EvaluarLicencia_WhatsAppCupoCeroExitoYErrores()
        {
            // Arrange: plan sin cupo (0)
            await SembrarBaseAsync(idPlan: 12);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var servicioCupoCero = CrearServicio();

            // Act
            var cupoCero = await servicioCupoCero.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(cupoCero.Success, cupoCero.ErrorMessage);
            Assert.Equal(1, cupoCero.Data!.Omitidas);
            var alertaCupo = Assert.Single(await AlertasAsync());
            Assert.Contains("no tiene cupo", alertaCupo.Error, StringComparison.OrdinalIgnoreCase);

            // Arrange: envío exitoso con registro de consumo
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.RegistrarAsync(
                    "WhatsApp", 1, 0, 0, 0m, FechaBase))
                .ReturnsAsync(OperationResult<ConsumoServicio>.SuccessResult(new ConsumoServicio
                {
                    Id = 1,
                    Servicio = "WhatsApp",
                    Cantidad = 1
                }));
            var servicioOk = CrearServicio(consumo: consumo.Object);

            // Act
            var ok = await servicioOk.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal(1, ok.Data!.AlertasEnviadas);
            consumo.Verify(c => c.RegistrarAsync("WhatsApp", 1, 0, 0, 0m, FechaBase), Times.Once);

            // Arrange: sender lanza excepción
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _whatsApp.Setup(w => w.EnviarAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("wa boom"));
            var servicioEx = CrearServicio();

            // Act
            var excepcion = await servicioEx.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(excepcion.Success, excepcion.ErrorMessage);
            var alertaEx = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alertaEx.Estado);
            Assert.Contains("wa boom", alertaEx.Error);

            // Arrange: sender lanza excepción sin mensaje
            await ClearDatabaseAsync();
            await SembrarBaseAsync(idPlan: 10);
            await SembrarReglaAsync(1, TipoAlerta.Helada, "{\"TemperaturaMinimaC\":0}", "whatsapp");
            _openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Pronostico(new[] { FechaBase.Date }, tmin: new[] { -2.0 }));
            _whatsApp.Setup(w => w.EnviarAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new NullMessageException());
            var servicioExNull = CrearServicio();

            // Act
            var excepcionNull = await servicioExNull.EvaluarLicenciaAsync(1, FechaBase);

            // Assert
            Assert.True(excepcionNull.Success, excepcionNull.ErrorMessage);
            var alertaExNull = Assert.Single(await AlertasAsync());
            Assert.Equal(EstadoAlertaEnviada.Error, alertaExNull.Estado);
            Assert.Equal("No se pudo enviar el WhatsApp de la alerta.", alertaExNull.Error);
        }

        [Fact]
        public async Task ListarLicenciasActivasAsync_OrdenaFiltraYErrorDeBase()
        {
            // Arrange
            await SembrarBaseAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 9,
                RazonSocial = "Inactiva",
                Activo = false,
                IdPlan = 11,
                EsPlanGratuito = false
            });
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            // Act
            var result = await servicio.ListarLicenciasActivasAsync();

            // Assert
            Assert.True(result.Success);
            Assert.Equal(new List<int> { 1, 2 }, result.Data!);

            // Arrange error
            var uow = new AlertasTestUnitOfWork(
                _uow,
                queryException: (t, _) => t == typeof(Licencia)
                    ? new InvalidOperationException("db")
                    : null);
            var servicioError = CrearServicio(uow: uow);

            // Act
            var error = await servicioError.ListarLicenciasActivasAsync();

            // Assert
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
            Assert.Equal("No se pudieron obtener las licencias activas.", error.ErrorMessage);
        }
    }
}
