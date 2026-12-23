using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class DepositoServiceTests : ServiceTestBase
    {
        private readonly IDepositoService _service;

        public DepositoServiceTests()
        {
            _service = GetService<IDepositoService>();
        }

        private DepositoService CrearServicioConContexto(IUserContext userContext)
        {
            return new DepositoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Deposito>>.Instance,
                userContext);
        }

        private static Deposito CrearDeposito(int id = 0, string nombre = "Galpón", bool esPredeterminado = false)
            => new()
            {
                Id = id,
                Nombre = nombre,
                Direccion = "Ruta 1",
                Observacion = "Depósito de prueba",
                Activo = true,
                EsPredeterminado = esPredeterminado
            };

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_SinDepositos_CreaDepositoPrincipal()
        {
            var result = await _service.ObtenerDepositoPredeterminadoAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal("Depósito principal", result.Data.Nombre);
            Assert.True(result.Data.EsPredeterminado);
            Assert.True(result.Data.Activo);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_ConActivoNoPredeterminado_MarcaPredeterminado()
        {
            await AddTestDataAsync(CrearDeposito(1, "Galpón existente"));

            var result = await _service.ObtenerDepositoPredeterminadoAsync();

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Id);
            Assert.True(result.Data.EsPredeterminado);
            Assert.Equal(1, await DbContext.Depositos.CountAsync());
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_ConPredeterminadoExistente_DevuelveElMismo()
        {
            await AddTestDataAsync(CrearDeposito(1, "Principal", esPredeterminado: true));

            var result = await _service.ObtenerDepositoPredeterminadoAsync();

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Id);
            Assert.Equal(1, await DbContext.Depositos.CountAsync());
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_SinLicencia_DevuelveValidacion()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var service = CrearServicioConContexto(userContext.Object);

            var result = await service.ObtenerDepositoPredeterminadoAsync();

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData("UX_Depositos_IdLicencia_Predeterminado")]
        [InlineData("duplicate key")]
        [InlineData("UNIQUE constraint")]
        [InlineData("otro error")]
        public async Task ObtenerDepositoPredeterminadoAsync_ColisionSinExistente_DevuelveDatabaseError(string mensaje)
        {
            var repo = new Mock<IGenericRepository<Deposito>>();
            repo.Setup(r => r.Query()).Returns(DbContext.Depositos.Where(d => false));
            repo.Setup(r => r.AddAsync(It.IsAny<Deposito>())).ReturnsAsync((Deposito d) => d);
            var uow = new Mock<IUnitOfWork>();
            uow.SetupGet(u => u.Context).Returns(DbContext);
            uow.Setup(u => u.Repository<Deposito>()).Returns(repo.Object);
            uow.Setup(u => u.SaveAsync()).ThrowsAsync(new DbUpdateException("error", new Exception(mensaje)));
            var service = new DepositoService(
                uow.Object,
                NullLogger<ServiceBase<Deposito>>.Instance,
                GetService<IUserContext>());

            var result = await service.ObtenerDepositoPredeterminadoAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_ColisionSinInnerException_UsaMensajeExterno()
        {
            var repo = new Mock<IGenericRepository<Deposito>>();
            repo.Setup(r => r.Query()).Returns(DbContext.Depositos.Where(d => false));
            repo.Setup(r => r.AddAsync(It.IsAny<Deposito>())).ReturnsAsync((Deposito d) => d);
            var uow = new Mock<IUnitOfWork>();
            uow.SetupGet(u => u.Context).Returns(DbContext);
            uow.Setup(u => u.Repository<Deposito>()).Returns(repo.Object);
            uow.Setup(u => u.SaveAsync()).ThrowsAsync(new DbUpdateException("UX_Depositos_IdLicencia_Predeterminado"));
            var service = new DepositoService(
                uow.Object,
                NullLogger<ServiceBase<Deposito>>.Instance,
                GetService<IUserContext>());

            var result = await service.ObtenerDepositoPredeterminadoAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_ColisionConCreadoConcurrente_DevuelveElExistente()
        {
            await AddTestDataAsync(CrearDeposito(5, "Creado por otro request", esPredeterminado: true));
            var consultas = 0;
            var repo = new Mock<IGenericRepository<Deposito>>();
            repo.Setup(r => r.Query()).Returns(() =>
            {
                consultas++;
                return consultas <= 2
                    ? DbContext.Depositos.Where(d => false)
                    : DbContext.Depositos.AsQueryable();
            });
            repo.Setup(r => r.AddAsync(It.IsAny<Deposito>())).ReturnsAsync((Deposito d) => d);
            var uow = new Mock<IUnitOfWork>();
            uow.SetupGet(u => u.Context).Returns(DbContext);
            uow.Setup(u => u.Repository<Deposito>()).Returns(repo.Object);
            uow.Setup(u => u.SaveAsync()).ThrowsAsync(new DbUpdateException(
                "error", new Exception("UX_Depositos_IdLicencia_Predeterminado")));
            var service = new DepositoService(
                uow.Object,
                NullLogger<ServiceBase<Deposito>>.Instance,
                GetService<IUserContext>());

            var result = await service.ObtenerDepositoPredeterminadoAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(5, result.Data!.Id);
        }

        [Fact]
        public async Task ObtenerDepositoPredeterminadoAsync_CuandoContextoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ObtenerDepositoPredeterminadoAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_DepositoPredeterminado_QuitaPredeterminadoAnterior()
        {
            await AddTestDataAsync(CrearDeposito(1, "Anterior", esPredeterminado: true));

            var result = await _service.CreateAsync(CrearDeposito(0, "Nuevo", esPredeterminado: true));

            Assert.True(result.Success);
            Assert.True(result.Data!.EsPredeterminado);
            Assert.Equal(1, result.Data.IdLicencia);
            var anterior = await DbContext.Depositos.FirstAsync(d => d.Id == 1);
            Assert.False(anterior.EsPredeterminado);
        }

        [Fact]
        public async Task CreateAsync_NoPredeterminado_NoQuitaElPredeterminadoExistente()
        {
            await AddTestDataAsync(CrearDeposito(1, "Anterior", esPredeterminado: true));

            var result = await _service.CreateAsync(CrearDeposito(0, "Secundario"));

            Assert.True(result.Success);
            var anterior = await DbContext.Depositos.FirstAsync(d => d.Id == 1);
            Assert.True(anterior.EsPredeterminado);
        }

        [Fact]
        public async Task CreateAsync_Nulo_DevuelveValidacion()
        {
            var result = await _service.CreateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_NombreEnBlanco_DevuelveValidacion()
        {
            var resultado = await _service.CreateAsync(CrearDeposito(0, " "));

            Assert.False(resultado.Success);
            Assert.Contains("nombre", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Depositos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_NombreDemasiadoLargo_DevuelveValidacion()
        {
            var resultado = await _service.CreateAsync(CrearDeposito(0, new string('a', 151)));

            Assert.False(resultado.Success);
            Assert.Contains("150", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Depositos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_DireccionYObservacionLargas_DevuelvenValidacion()
        {
            var direccion = CrearDeposito(0, "Válido");
            direccion.Direccion = new string('d', 251);
            var resultadoDireccion = await _service.CreateAsync(direccion);
            Assert.False(resultadoDireccion.Success);
            Assert.Contains("dirección", resultadoDireccion.ErrorMessage);

            var observacion = CrearDeposito(0, "Válido");
            observacion.Observacion = new string('o', 501);
            var resultadoObservacion = await _service.CreateAsync(observacion);
            Assert.False(resultadoObservacion.Success);
            Assert.Contains("observación", resultadoObservacion.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_CuandoConsultaFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.CreateAsync(CrearDeposito(0, "Nuevo", esPredeterminado: true));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_CambiaDatosYQuitaPredeterminadoAnterior()
        {
            await AddTestDataAsync(CrearDeposito(1, "Uno", esPredeterminado: true));
            await AddTestDataAsync(CrearDeposito(2, "Dos"));

            var cambios = CrearDeposito(2, "Dos actualizado", esPredeterminado: true);
            cambios.Direccion = "Nueva dirección";

            var result = await _service.UpdateAsync(cambios);

            Assert.True(result.Success);
            Assert.Equal("Dos actualizado", result.Data!.Nombre);
            Assert.True(result.Data.EsPredeterminado);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(2, result.Data.Id);
            var uno = await DbContext.Depositos.FirstAsync(d => d.Id == 1);
            Assert.False(uno.EsPredeterminado);
        }

        [Fact]
        public async Task ValidateAsync_Nulo_DevuelveValidacion()
        {
            var result = await _service.ValidateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_SinDireccionNiObservacion_EsValido()
        {
            var deposito = new Deposito { Nombre = "Galpón", Activo = true };

            var result = await _service.CreateAsync(deposito);

            Assert.True(result.Success);
            Assert.Null(result.Data!.Direccion);
            Assert.Null(result.Data.Observacion);
        }

        [Fact]
        public async Task UpdateAsync_NuloODeOtraLicencia_DevuelveError()
        {
            var nulo = await _service.UpdateAsync(null!);
            Assert.False(nulo.Success);
            Assert.Equal("VALIDATION_ERROR", nulo.ErrorCode);

            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });

            var ajeno = await _service.UpdateAsync(CrearDeposito(2, "Intento"));
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_CuandoConsultaFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.UpdateAsync(CrearDeposito(1, "Nuevo", esPredeterminado: true));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_SinReferencias_BorraFisicamente()
        {
            await AddTestDataAsync(CrearDeposito(1, "Temporal"));

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.Depositos.CountAsync());
        }

        [Fact]
        public async Task DeleteAsync_ConMovimiento_DesactivaLogicamente()
        {
            await AddTestDataAsync(CrearDeposito(1, "Con movimiento", esPredeterminado: true));
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 1,
                IdLicencia = 1,
                IdProducto = 1,
                IdDeposito = 1,
                Tipo = TipoMovimientoStockEnum.Ajuste,
                Cantidad = 1,
                IdMoneda = (int)Monedas.Peso,
                IdCampania = 1,
                Fecha = new DateOnly(2026, 12, 23)
            });

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            var deposito = await DbContext.Depositos.FirstOrDefaultAsync(d => d.Id == 1);
            Assert.NotNull(deposito);
            Assert.False(deposito!.Activo);
            Assert.False(deposito.EsPredeterminado);
        }

        [Fact]
        public async Task DeleteAsync_ConStock_DesactivaLogicamente()
        {
            await AddTestDataAsync(CrearDeposito(1, "Con stock"));
            await AddTestDataAsync(new StockProductoDeposito
            {
                Id = 1,
                IdLicencia = 1,
                IdProducto = 1,
                IdDeposito = 1,
                Cantidad = 0
            });

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            var deposito = await DbContext.Depositos.FirstOrDefaultAsync(d => d.Id == 1);
            Assert.NotNull(deposito);
            Assert.False(deposito!.Activo);
        }

        [Fact]
        public async Task DeleteAsync_InexistenteODeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });

            var inexistente = await _service.DeleteAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var ajeno = await _service.DeleteAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar deposito ajeno"))
            {
                Assert.Equal(1, await DbContext.Depositos.CountAsync());
            }
        }

        [Fact]
        public async Task DeleteAsync_CuandoContextoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllAsync_DebeAislarPorLicencia()
        {
            await AddTestDataAsync(CrearDeposito(1, "Propio"));
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });

            var result = await _service.GetAllAsync();

            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
        }
    }
}
