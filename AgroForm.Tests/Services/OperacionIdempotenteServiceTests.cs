using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class OperacionIdempotenteServiceTests : ServiceTestBase
    {
        private const string TipoLabor = TiposOperacionIdempotente.Labor;
        private const string TipoGasto = TiposOperacionIdempotente.Gasto;

        private OperacionIdempotenteService CrearServicio(IUnitOfWork? unitOfWork = null)
        {
            return new OperacionIdempotenteService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                Mock.Of<ILogger<OperacionIdempotenteService>>(),
                GetService<IUserContext>());
        }

        private static OperacionIdempotente CrearRegistro(
            int id,
            int idLicencia,
            string clave,
            string tipo = TipoLabor,
            int? idResultado = null)
        {
            return new OperacionIdempotente
            {
                Id = id,
                IdLicencia = idLicencia,
                ClaveIdempotencia = clave,
                Tipo = tipo,
                IdResultado = idResultado,
                Fecha = TimeHelper.GetArgentinaTime(),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        // ============================================================
        // NormalizarClave / validaciones
        // ============================================================

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void NormalizarClave_VaciaONula_DevuelveValidationError(string? clave)
        {
            var result = CrearServicio().NormalizarClave(clave);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public void NormalizarClave_MasDe64Caracteres_DevuelveValidationError()
        {
            var result = CrearServicio().NormalizarClave(new string('a', 65));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("64", result.ErrorMessage);
        }

        [Fact]
        public void NormalizarClave_RecortaEspaciosYConservaHasta64()
        {
            var clave64 = new string('b', 64);

            var conEspacios = CrearServicio().NormalizarClave("  clave-1  ");
            var exacta = CrearServicio().NormalizarClave(clave64);

            Assert.True(conEspacios.Success);
            Assert.Equal("clave-1", conEspacios.Data);
            Assert.True(exacta.Success);
            Assert.Equal(clave64, exacta.Data);
        }

        [Fact]
        public async Task BuscarAsync_ClaveInvalida_DevuelveValidationError()
        {
            var result = await CrearServicio().BuscarAsync(new string('x', 65), TipoLabor);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Otro")]
        [InlineData("labor")]
        public async Task BuscarAsync_TipoInvalido_DevuelveValidationError(string tipo)
        {
            var result = await CrearServicio().BuscarAsync("clave-1", tipo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData(TiposOperacionIdempotente.LaborActualizar)]
        [InlineData(TiposOperacionIdempotente.GastoActualizar)]
        [InlineData(TiposOperacionIdempotente.LaborEliminar)]
        [InlineData(TiposOperacionIdempotente.GastoEliminar)]
        public async Task RegistrarAsync_TiposV2Permitidos_RegistraYBusca(string tipo)
        {
            var servicio = CrearServicio();

            var registro = await servicio.RegistrarAsync("clave-v2", tipo, 9);
            var busqueda = await servicio.BuscarAsync("clave-v2", tipo);

            Assert.True(registro.Success, registro.ErrorMessage);
            Assert.Equal(tipo, registro.Data!.Tipo);
            Assert.True(busqueda.Success);
            Assert.NotNull(busqueda.Data);
            Assert.Equal(9, busqueda.Data!.IdResultado);
        }

        [Fact]
        public async Task RegistrarAsync_ClaveInvalida_DevuelveValidationError()
        {
            var result = await CrearServicio().RegistrarAsync("   ", TipoLabor);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAsync_TipoInvalido_DevuelveValidationError()
        {
            var result = await CrearServicio().RegistrarAsync("clave-1", "Otro");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        // ============================================================
        // BuscarAsync
        // ============================================================

        [Fact]
        public async Task BuscarAsync_SinRegistro_DevuelveNull()
        {
            var result = await CrearServicio().BuscarAsync("clave-inexistente", TipoLabor);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task BuscarAsync_ConRegistroPropio_MapeaDto()
        {
            var fecha = new DateTime(2026, 12, 22, 10, 30, 0);
            await AddTestDataAsync(new OperacionIdempotente
            {
                Id = 1,
                IdLicencia = 1,
                ClaveIdempotencia = "clave-propia",
                Tipo = TipoGasto,
                IdResultado = 42,
                Fecha = fecha,
                RegistrationDate = fecha,
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await CrearServicio().BuscarAsync("clave-propia", TipoGasto);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data!.Id);
            Assert.Equal("clave-propia", result.Data.ClaveIdempotencia);
            Assert.Equal(TipoGasto, result.Data.Tipo);
            Assert.Equal(42, result.Data.IdResultado);
            Assert.Equal(fecha, result.Data.Fecha);
        }

        [Fact]
        public async Task BuscarAsync_MismaClaveOtroTipo_NoDevuelveRegistro()
        {
            await AddTestDataAsync(CrearRegistro(1, 1, "clave-compartida", TipoGasto));

            var comoLabor = await CrearServicio().BuscarAsync("clave-compartida", TipoLabor);
            var comoGasto = await CrearServicio().BuscarAsync("clave-compartida", TipoGasto);

            Assert.True(comoLabor.Success);
            Assert.Null(comoLabor.Data);
            Assert.True(comoGasto.Success);
            Assert.NotNull(comoGasto.Data);
        }

        [Fact]
        public async Task BuscarAsync_NoDevuelveRegistroDeOtraLicencia()
        {
            await AddTestDataAsync(CrearRegistro(1, 2, "clave-ajena"));

            var result = await CrearServicio().BuscarAsync("clave-ajena", TipoLabor);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task BuscarAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var service = CrearServicio();
            DbContext.Dispose();

            var result = await service.BuscarAsync("clave-1", TipoLabor);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // RegistrarAsync
        // ============================================================

        [Fact]
        public async Task RegistrarAsync_Alta_AsignaLicenciaAuditoriaYFecha()
        {
            var antes = TimeHelper.GetArgentinaTime();

            var result = await CrearServicio().RegistrarAsync("  clave-nueva  ", TipoGasto, 77);

            var despues = TimeHelper.GetArgentinaTime();
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal("clave-nueva", result.Data.ClaveIdempotencia);
            Assert.Equal(TipoGasto, result.Data.Tipo);
            Assert.Equal(77, result.Data.IdResultado);
            Assert.InRange(result.Data.Fecha, antes.AddSeconds(-1), despues.AddSeconds(1));

            var guardado = await DbContext.OperacionesIdempotentes.SingleAsync(o => o.Id == result.Data.Id);
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal("testuser", guardado.RegistrationUser);
            Assert.NotNull(guardado.RegistrationDate);
        }

        [Fact]
        public async Task RegistrarAsync_DuplicadoEnMismaLicenciaYTipo_DevuelveDuplicate()
        {
            var service = CrearServicio();

            var primero = await service.RegistrarAsync("clave-dup", TipoLabor);
            var segundo = await service.RegistrarAsync("clave-dup", TipoLabor);

            Assert.True(primero.Success);
            Assert.False(segundo.Success);
            Assert.Equal("DUPLICATE", segundo.ErrorCode);
            Assert.Equal(1, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task RegistrarAsync_MismaClaveDistintoTipoEsPermitida()
        {
            var service = CrearServicio();

            var labor = await service.RegistrarAsync("clave-unica", TipoLabor);
            var gasto = await service.RegistrarAsync("clave-unica", TipoGasto);

            Assert.True(labor.Success);
            Assert.True(gasto.Success);
            Assert.Equal(2, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task RegistrarAsync_MismaClaveEnOtraLicencia_EsPermitidaYAislada()
        {
            await AddTestDataAsync(CrearRegistro(1, 2, "clave-compartida"));

            var service = CrearServicio();
            var buscar = await service.BuscarAsync("clave-compartida", TipoLabor);
            var registrar = await service.RegistrarAsync("clave-compartida", TipoLabor);

            Assert.True(buscar.Success);
            Assert.Null(buscar.Data);
            Assert.True(registrar.Success);
            Assert.Equal("clave-compartida", registrar.Data!.ClaveIdempotencia);

            using (TenantAccessor.BeginSystemScope("verificar aislamiento de idempotencia"))
            {
                Assert.Equal(2, await DbContext.OperacionesIdempotentes
                    .CountAsync(o => o.ClaveIdempotencia == "clave-compartida"));
            }
        }

        [Theory]
        [InlineData("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia")]
        [InlineData("UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia")]
        [InlineData("Cannot insert duplicate key row in object 'dbo.OperacionesIdempotentes'")]
        [InlineData("UNIQUE constraint failed: OperacionesIdempotentes.ClaveIdempotencia")]
        public async Task RegistrarAsync_ColisionDeIndiceUnico_DevuelveDuplicate(string mensaje)
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException("error al guardar", new Exception(mensaje)));

            var result = await CrearServicio(uow).RegistrarAsync("clave-race", TipoGasto);

            Assert.False(result.Success);
            Assert.Equal("DUPLICATE", result.ErrorCode);
            Assert.Empty(DbContext.ChangeTracker.Entries<OperacionIdempotente>());
        }

        [Fact]
        public async Task RegistrarAsync_DbUpdateExceptionSinInnerConMensajeDuplicado_DevuelveDuplicate()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException("duplicate key row in OperacionIdempotente"));

            var result = await CrearServicio(uow).RegistrarAsync("clave-race-2", TipoGasto);

            Assert.False(result.Success);
            Assert.Equal("DUPLICATE", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAsync_DbUpdateExceptionNoUnica_DevuelveDatabaseError()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException(
                    "error al guardar",
                    new Exception("The INSERT statement conflicted with the FOREIGN KEY constraint FK_OperacionesIdempotentes_Licencias")));

            var result = await CrearServicio(uow).RegistrarAsync("clave-error", TipoGasto);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAsync_ExcepcionInesperada_DevuelveDatabaseError()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new InvalidOperationException("fallo inesperado"));

            var result = await CrearServicio(uow).RegistrarAsync("clave-error-2", TipoGasto);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // EjecutarConIdempotenciaAsync (atómico)
        // ============================================================

        [Fact]
        public async Task Ejecutar_ClaveInvalida_DevuelveValidationSinInvoke()
        {
            var invocada = false;

            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "   ",
                TipoLabor,
                () => { invocada = true; return Task.FromResult(OperationResult<bool>.SuccessResult(true)); });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.False(invocada);
        }

        [Fact]
        public async Task Ejecutar_TipoInvalido_DevuelveValidationSinInvoke()
        {
            var invocada = false;

            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-1",
                "Otro",
                () => { invocada = true; return Task.FromResult(OperationResult<bool>.SuccessResult(true)); });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.False(invocada);
        }

        [Fact]
        public async Task Ejecutar_ClaveExistenteMismoTipo_DevuelveYaSincronizadaConIdResultado()
        {
            await AddTestDataAsync(CrearRegistro(1, 1, "clave-existente", TipoLabor, idResultado: 33));
            var invocada = false;

            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-existente",
                TipoLabor,
                () => { invocada = true; return Task.FromResult(OperationResult<bool>.SuccessResult(true)); });

            Assert.True(result.Success);
            Assert.True(result.Data!.YaSincronizada);
            Assert.Equal(33, result.Data.IdResultado);
            Assert.False(invocada);
            Assert.Equal(1, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Ejecutar_MismaClaveOtroTipo_EjecutaYRegistraAmbosTipos()
        {
            await AddTestDataAsync(CrearRegistro(1, 1, "clave-compartida-tipo", TipoGasto));
            var invocada = false;

            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-compartida-tipo",
                TipoLabor,
                () =>
                {
                    invocada = true;
                    return Task.FromResult(OperationResult<bool>.SuccessResult(true));
                });

            Assert.True(result.Success);
            Assert.False(result.Data!.YaSincronizada);
            Assert.True(invocada);
            Assert.Equal(2, await DbContext.OperacionesIdempotentes
                .CountAsync(o => o.ClaveIdempotencia == "clave-compartida-tipo"));
        }

        [Fact]
        public async Task Ejecutar_OperacionExitosa_RegistraClaveConIdResultado()
        {
            var called = 0;

            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-ok",
                TipoGasto,
                () => { called++; return Task.FromResult(OperationResult<int>.SuccessResult(42)); },
                data => data);

            Assert.True(result.Success);
            Assert.False(result.Data!.YaSincronizada);
            Assert.Equal(42, result.Data.Data);
            Assert.Equal(42, result.Data.IdResultado);
            Assert.Equal(1, called);

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal("clave-ok", registro.ClaveIdempotencia);
            Assert.Equal(TipoGasto, registro.Tipo);
            Assert.Equal(42, registro.IdResultado);
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal("testuser", registro.RegistrationUser);
        }

        [Fact]
        public async Task Ejecutar_OperacionExitosaSinIdResultado_RegistraClaveConNull()
        {
            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-sin-id",
                TipoLabor,
                () => Task.FromResult(OperationResult<bool>.SuccessResult(true)));

            Assert.True(result.Success);
            Assert.False(result.Data!.YaSincronizada);
            Assert.Null(result.Data.IdResultado);
            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Null(registro.IdResultado);
        }

        [Fact]
        public async Task Ejecutar_OperacionFalla_RevierteReclamoYDevuelveError()
        {
            var result = await CrearServicio().EjecutarConIdempotenciaAsync(
                "clave-falla",
                TipoGasto,
                () => Task.FromResult(OperationResult<bool>.Failure("Error de negocio", "VALIDATION_ERROR")));

            Assert.False(result.Success);
            Assert.Equal("Error de negocio", result.ErrorMessage);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Ejecutar_OperacionLanzaExcepcion_DevuelveDatabaseErrorYSinClave()
        {
            var result = await CrearServicio().EjecutarConIdempotenciaAsync<bool>(
                "clave-excepcion",
                TipoGasto,
                () => throw new InvalidOperationException("fallo inesperado"));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Ejecutar_ColisionUnicaEnReclamo_DevuelveYaSincronizadaSinOperacion()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new DbUpdateException("error", new Exception("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia")));
            var invocada = false;

            var result = await CrearServicio(uow).EjecutarConIdempotenciaAsync(
                "clave-colision",
                TipoGasto,
                () => { invocada = true; return Task.FromResult(OperationResult<bool>.SuccessResult(true)); });

            Assert.True(result.Success);
            Assert.True(result.Data!.YaSincronizada);
            Assert.False(invocada);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Ejecutar_ErrorAlGuardarReclamoNoDuplicado_DevuelveDatabaseError()
        {
            var uow = new UnitOfWorkQueFallaSave(
                GetService<IUnitOfWork>(),
                new InvalidOperationException("sin conexión"));

            var result = await CrearServicio(uow).EjecutarConIdempotenciaAsync(
                "clave-error-claim",
                TipoGasto,
                () => Task.FromResult(OperationResult<bool>.SuccessResult(true)));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Ejecutar_ErrorAlActualizarIdResultado_RevierteTodoYDevuelveError()
        {
            var uow = new UnitOfWorkQueFallaDespuesDeUnSave(
                GetService<IUnitOfWork>(),
                new InvalidOperationException("fallo al actualizar id"));
            var invocada = 0;

            var result = await CrearServicio(uow).EjecutarConIdempotenciaAsync(
                "clave-error-update",
                TipoGasto,
                () => { invocada++; return Task.FromResult(OperationResult<int>.SuccessResult(9)); },
                data => data);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(1, invocada);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        private sealed class UnitOfWorkQueFallaSave : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Exception _excepcion;

            public UnitOfWorkQueFallaSave(IUnitOfWork inner, Exception excepcion)
            {
                _inner = inner;
                _excepcion = excepcion;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => Task.FromException<int>(_excepcion);
        }

        private sealed class UnitOfWorkQueFallaDespuesDeUnSave : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Exception _excepcion;
            private int _llamadas;

            public UnitOfWorkQueFallaDespuesDeUnSave(IUnitOfWork inner, Exception excepcion)
            {
                _inner = inner;
                _excepcion = excepcion;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_llamadas == 2)
                    return Task.FromException<int>(_excepcion);
                return _inner.SaveAsync();
            }
        }
    }
}
