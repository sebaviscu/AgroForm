using System.Linq.Expressions;
using System.Net;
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

namespace AgroForm.Tests.Services
{
    public class SuscripcionPushServiceCoberturaExtraTests : ServiceTestBase
    {
        private readonly IUnitOfWork _uow;

        public SuscripcionPushServiceCoberturaExtraTests()
        {
            _uow = GetService<IUnitOfWork>();
        }

        private static IUserContext UserContext(int idUsuario = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdUsuario).Returns(idUsuario);
            mock.SetupGet(u => u.IdLicencia).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            return mock.Object;
        }

        private SuscripcionPushService CrearServicio(IUnitOfWork? uow = null, IUserContext? user = null)
            => new(
                uow ?? _uow,
                Mock.Of<ILogger<ServiceBase<SuscripcionPush>>>(),
                user ?? UserContext(),
                new ConfigurationBuilder().Build());

        private sealed class QueryFailingRepository<T> : IGenericRepository<T> where T : class
        {
            private readonly IGenericRepository<T> _inner;

            public QueryFailingRepository(IGenericRepository<T> inner)
            {
                _inner = inner;
            }

            public Task<T?> GetAsync(Expression<Func<T, bool>> filtro) => _inner.GetAsync(filtro);
            public Task<List<T>> GetAllAsync(Expression<Func<T, bool>>? filtro = null) => _inner.GetAllAsync(filtro);
            public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);
            public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);
            public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);
            public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);
            public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);
            public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);
            public IQueryable<T> Query() => throw new InvalidOperationException("Query falla");
            public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);
            public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
        }

        private sealed class QueryFailingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public QueryFailingUnitOfWork(IUnitOfWork inner)
            {
                _inner = inner;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                var repo = _inner.Repository<T>();
                return typeof(T) == typeof(SuscripcionPush)
                    ? (IGenericRepository<T>)(object)new QueryFailingRepository<SuscripcionPush>(
                        (IGenericRepository<SuscripcionPush>)(object)repo)
                    : repo;
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class SaveFailingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Exception _exception;

            public SaveFailingUnitOfWork(IUnitOfWork inner, Exception exception)
            {
                _inner = inner;
                _exception = exception;
            }

            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => Task.FromException<int>(_exception);
        }

        [Fact]
        public async Task SuscribirAsync_CamposNulos_ValidaYNoGuarda()
        {
            // Arrange
            var servicio = CrearServicio();

            // Act
            var sinEndpoint = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = null,
                P256dh = "p",
                Auth = "a"
            });
            var sinP256dh = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = null,
                Auth = "a"
            });
            var sinAuth = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = null
            });

            // Assert
            Assert.False(sinEndpoint.Success);
            Assert.Equal("VALIDATION_ERROR", sinEndpoint.ErrorCode);
            Assert.False(sinP256dh.Success);
            Assert.Equal("VALIDATION_ERROR", sinP256dh.ErrorCode);
            Assert.Contains("P256dh", sinP256dh.ErrorMessage);
            Assert.False(sinAuth.Success);
            Assert.Equal("VALIDATION_ERROR", sinAuth.ErrorCode);
            Assert.Contains("Auth", sinAuth.ErrorMessage);
        }

        [Fact]
        public async Task SuscribirAsync_SaveLanzaTenantViolation_DevuelveValidationError()
        {
            // Arrange
            var uow = new SaveFailingUnitOfWork(_uow, new TenantViolationException("licencia ajena"));
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = "a"
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo guardar la suscripción.", result.ErrorMessage);
        }

        [Fact]
        public async Task SuscribirAsync_SaveLanzaExcepcionGenerica_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new SaveFailingUnitOfWork(_uow, new InvalidOperationException("db caida"));
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.SuscribirAsync(new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = "a"
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo guardar la suscripción push.", result.ErrorMessage);
        }

        [Fact]
        public async Task DesuscribirAsync_SaveLanzaExcepcion_DevuelveDatabaseError()
        {
            // Arrange
            var endpoint = "https://push.test/desuscribir";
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
            DbContext.ChangeTracker.Clear();
            var uow = new SaveFailingUnitOfWork(_uow, new InvalidOperationException("db caida"));
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.DesuscribirAsync(new DesuscribirPushRequest { Endpoint = endpoint });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo dar de baja la suscripción push.", result.ErrorMessage);
        }

        [Fact]
        public async Task ListarAsync_QueryLanzaExcepcion_DevuelveDatabaseError()
        {
            // Arrange
            var servicio = CrearServicio(uow: new QueryFailingUnitOfWork(_uow));

            // Act
            var result = await servicio.ListarAsync();

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudieron obtener las suscripciones push.", result.ErrorMessage);
        }

        [Theory]
        [InlineData("https://[fc00::1]/a")]
        [InlineData("https://[fe80::1]/a")]
        [InlineData("https://[fec0::1]/a")]
        [InlineData("https://[ff02::1]/a")]
        [InlineData("https://[::]/a")]
        [InlineData("https://[::ffff:10.0.0.1]/a")]
        [InlineData("https://172.16.0.1/a")]
        [InlineData("https://172.31.255.1/a")]
        [InlineData("https://192.168.1.1/a")]
        [InlineData("https://169.254.1.1/a")]
        [InlineData("https://0.0.0.0/a")]
        [InlineData("https://127.0.0.1/a")]
        public void EsEndpointValido_RedIPv4OIPv6Privada_EsFalse(string endpoint)
        {
            Assert.False(SuscripcionPushService.EsEndpointValido(endpoint));
        }

        [Theory]
        [InlineData("https://172.32.0.1/a")]
        [InlineData("https://8.8.8.8/a")]
        [InlineData("https://[2001:4860:4860::8888]/a")]
        [InlineData("https://push.example.test/a")]
        public void EsEndpointValido_HostPublicoHttpS_EsTrue(string endpoint)
        {
            Assert.True(SuscripcionPushService.EsEndpointValido(endpoint));
        }

        [Theory]
        [InlineData("::ffff:10.0.0.1", true)]
        [InlineData("::ffff:8.8.8.8", false)]
        [InlineData("fe80::1", true)]
        [InlineData("fc00::1", true)]
        [InlineData("ff02::1", true)]
        [InlineData("::1", true)]
        [InlineData("::", true)]
        [InlineData("2001:4860:4860::8888", false)]
        [InlineData("10.0.0.1", true)]
        [InlineData("172.16.0.1", true)]
        [InlineData("172.31.0.1", true)]
        [InlineData("172.32.0.1", false)]
        [InlineData("192.168.1.1", true)]
        [InlineData("169.254.1.1", true)]
        [InlineData("0.0.0.0", true)]
        [InlineData("127.0.0.1", true)]
        [InlineData("8.8.8.8", false)]
        public void EsIpPrivadaOLinkLocal_ClasificaIPv4MappedEIPv6(string direccion, bool esperado)
        {
            var resultado = SuscripcionPushService.EsIpPrivadaOLinkLocal(IPAddress.Parse(direccion));

            Assert.Equal(esperado, resultado);
        }
    }
}
