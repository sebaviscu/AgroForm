using System.Reflection;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class MonedaServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private sealed class SaveFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public SaveFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
            public Task<int> SaveAsync() => throw new InvalidOperationException("fallo simulado al guardar");
        }

        [Fact]
        public async Task ObtenerTipoCambioActualAsync_UsuarioDolarConPreferencia_DevuelveMonedaConfigurada()
        {
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS", Simbolo = "$" });
            await AddTestDataAsync(new Moneda { Id = 2, Nombre = "Dolar Oficial", Codigo = "USD", Simbolo = "US$" });
            await AddTestDataAsync(new Moneda { Id = 5, Nombre = "Dolar MEP", Codigo = "USD", Simbolo = "US$" });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.User).Returns(new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = 1,
                IdRol = Roles.Administrador,
                UserName = "testuser",
                Moneda = Monedas.DolarOficial,
                IdMonedaReferencia = 5
            });

            var service = new MonedaService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ServiceBase<Moneda>>>(),
                userContext.Object,
                TenantAccessor);

            var moneda = await service.ObtenerTipoCambioActualAsync();

            Assert.Equal(5, moneda.Id);
            Assert.Equal("Dolar MEP", moneda.Nombre);
        }

        [Fact]
        public async Task ActualizarMonedasCotizacionAsync_ErrorAlCrearMoneda_DevuelveFalse()
        {
            var service = new MonedaService(
                new SaveFallaUnitOfWork(GetService<IUnitOfWork>()),
                Mock.Of<ILogger<ServiceBase<Moneda>>>(),
                GetService<IUserContext>(),
                TenantAccessor);

            var resultado = await service.ActualizarMonedasCotizacionAsync(new List<DolarInfo>
            {
                new()
                {
                    Nombre = "Dolar Test",
                    Venta = 100m,
                    Compra = 90m,
                    FechaActualizacion = TimeHelper.GetArgentinaTime()
                }
            });

            Assert.False(resultado);
        }
    }

    public class CierreCampaniaServiceCoberturaFaltanteTests : ServiceTestBase
    {
        [Fact]
        public async Task GenerarReporteCierreAsync_LoteSinCiclosYClima_CalculaFallbackYResumenClimatico()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2026",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-2)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote Sin Ciclo",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = ahora.AddDays(-20),
                Milimetros = 50,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = ahora.AddDays(-15),
                Milimetros = 30,
                TipoClima = TipoClima.Granizo,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            var service = GetService<ICierreCampaniaService>();
            var result = await service.GenerarReporteCierreAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("Lote Sin Ciclo", result.Data!.ResumenPorCampoJson);
            Assert.Contains("Granizo", result.Data.EventosExtremosJson);
            Assert.Contains("\"Lluvia\":80", result.Data.LluviasPorMesJson);
        }
    }

    public class ExportContableServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private ExportContableService CrearServicio()
            => new(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ExportContableService>>(),
                GetService<IUserContext>());

        private async Task SembrarAsync(string nombreCampania = "2026/27")
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = nombreCampania,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Nombre = "Lote 1",
                SuperficieHectareas = 10m
            });
        }

        private static Func<T, byte[]> CrearRendererQueFalla<T>() => _ => throw new InvalidOperationException("boom");

        [Fact]
        public async Task GenerarCsvAsync_CampaniaConNombreLargo_RecortaSlugA40Caracteres()
        {
            var nombreLargo = new string('A', 60);
            await SembrarAsync(nombreLargo);
            var service = CrearServicio();

            var result = await service.GenerarCsvAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains(new string('A', 40), result.Data!.NombreArchivo);
            Assert.DoesNotContain(new string('A', 41), result.Data.NombreArchivo);
        }

        [Fact]
        public async Task GenerarAsync_CuandoElRendererFalla_DevuelveGenerationError()
        {
            await SembrarAsync();
            var service = CrearServicio();
            var tipoDataset = typeof(ExportContableService).Assembly
                .GetType("AgroForm.Business.Services.ExportContableDataset");
            Assert.NotNull(tipoDataset);

            var crearRenderer = typeof(ExportContableServiceCoberturaFaltanteTests)
                .GetMethod(nameof(CrearRendererQueFalla), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(tipoDataset!);
            var renderer = crearRenderer.Invoke(null, null);
            var generar = typeof(ExportContableService)
                .GetMethod("GenerarAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(generar);

            var task = (Task<OperationResult<ExportContableArchivoDto>>)generar!.Invoke(service, new object?[]
            {
                1, null, null, ".csv", "text/csv", renderer, CancellationToken.None
            })!;
            var result = await task;

            Assert.False(result.Success);
            Assert.Equal("GENERATION_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo generar la exportación contable.", result.ErrorMessage);
        }
    }
}
