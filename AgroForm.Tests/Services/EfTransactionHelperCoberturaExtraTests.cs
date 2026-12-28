using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Tests.Services
{
    public class EfTransactionHelperCoberturaExtraTests : ServiceTestBase
    {
        private void AgregarEntidadRastreada()
        {
            DbContext.Set<TipoActividad>().Add(new TipoActividad
            {
                Id = 900,
                Nombre = "Pendiente",
                Icono = "x",
                ColorIcono = "#000"
            });
        }

        [Fact]
        public async Task ExecuteAsyncGenerico_InMemoryExitosa_EjecutaOperacionYDevuelveResultado()
        {
            var llamadas = 0;

            var resultado = await EfTransactionHelper.ExecuteAsync(
                DbContext,
                () =>
                {
                    llamadas++;
                    return Task.FromResult(OperationResult<int>.SuccessResult(42));
                });

            Assert.True(resultado.Success);
            Assert.Equal(42, resultado.Data);
            Assert.Equal(1, llamadas);
        }

        [Fact]
        public async Task ExecuteAsyncGenerico_InMemoryFalla_DevuelveFallaYNoLimpiaTracker()
        {
            AgregarEntidadRastreada();

            var resultado = await EfTransactionHelper.ExecuteAsync(
                DbContext,
                () => Task.FromResult(OperationResult<int>.Failure("regla", "VALIDATION_ERROR")));

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Equal("regla", resultado.ErrorMessage);
            Assert.Equal(
                EntityState.Added,
                DbContext.Entry(DbContext.Set<TipoActividad>().Local.Single(t => t.Id == 900)).State);
        }

        [Fact]
        public async Task ExecuteAsyncGenerico_InMemoryExcepcion_PropagaYNoLimpiaTracker()
        {
            AgregarEntidadRastreada();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                EfTransactionHelper.ExecuteAsync<int>(
                    DbContext,
                    () => Task.FromException<OperationResult<int>>(new InvalidOperationException("boom"))));

            Assert.Equal(
                EntityState.Added,
                DbContext.Entry(DbContext.Set<TipoActividad>().Local.Single(t => t.Id == 900)).State);
        }

        [Fact]
        public async Task ExecuteAsyncNoGenerico_InMemoryExitosa_EjecutaOperacionYUDevuelveResultado()
        {
            var llamadas = 0;

            var resultado = await EfTransactionHelper.ExecuteAsync(
                DbContext,
                () =>
                {
                    llamadas++;
                    return Task.FromResult(OperationResult.SuccessResult());
                });

            Assert.True(resultado.Success);
            Assert.Equal(1, llamadas);
        }

        [Fact]
        public async Task ExecuteAsyncNoGenerico_InMemoryFalla_DevuelveFallaYNoLimpiaTracker()
        {
            AgregarEntidadRastreada();

            var resultado = await EfTransactionHelper.ExecuteAsync(
                DbContext,
                () => Task.FromResult(OperationResult.Failure("no se pudo", "SAVE_FAILED")));

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Equal("no se pudo", resultado.ErrorMessage);
            Assert.Equal(
                EntityState.Added,
                DbContext.Entry(DbContext.Set<TipoActividad>().Local.Single(t => t.Id == 900)).State);
        }

        [Fact]
        public async Task ExecuteAsyncNoGenerico_InMemoryExcepcion_PropagaYNoLimpiaTracker()
        {
            AgregarEntidadRastreada();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                EfTransactionHelper.ExecuteAsync(
                    DbContext,
                    () => Task.FromException<OperationResult>(new InvalidOperationException("boom"))));

            Assert.Equal(
                EntityState.Added,
                DbContext.Entry(DbContext.Set<TipoActividad>().Local.Single(t => t.Id == 900)).State);
        }
    }
}
