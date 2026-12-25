using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class OfflineRecentServiceTests : ServiceTestBase
    {
        private OfflineRecentService CrearServicio(
            IConfiguration? configuration = null,
            IUserContext? userContext = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new OfflineRecentService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                Mock.Of<ILogger<OfflineRecentService>>(),
                userContext ?? GetService<IUserContext>(),
                configuration);
        }

        private static readonly DateTime Hoy = TimeHelper.GetArgentinaTime().Date;

        private async Task SembrarLoteAsync(int id = 1, int idLicencia = 1, string nombre = "Lote Norte")
        {
            await AddTestDataAsync(new Lote
            {
                Id = id,
                Nombre = nombre,
                IdLicencia = idLicencia,
                IdCampania = 1
            });
        }

        [Fact]
        public async Task ObtenerRecientesAsync_MapeaCincoTiposConCamposEspecificosEIdAdjunto()
        {
            await SembrarLoteAsync();
            await AddTestDataAsync(new Siembra
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddHours(10),
                Observacion = "Siembra observada",
                Costo = 100m,
                IdMoneda = (int)Monedas.DolarOficial,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdLote = 1,
                IdCultivo = 5,
                IdCicloCultivo = 7,
                Superficie = 12.5m,
                IdUnidadSuperficie = 6,
                Densidad = 80m,
                IdUnidadDensidad = 1,
                IdMetodoSiembra = 30,
                IdProductoStock = 41,
                CantidadProductoStock = 12.75m,
                IdDepositoStock = 42
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 11,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddHours(9),
                Observacion = "Pulverización observada",
                Costo = 50m,
                IdMoneda = (int)Monedas.Peso,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                IdLote = 1,
                IdCicloCultivo = 8,
                Volumen = 10m,
                IdUnidadVolumen = 3,
                Dosis = 2m,
                IdUnidadDosis = 3,
                IdProductoAgroquimico = 22,
                CondicionesClimaticas = "Viento leve",
                IdProductoStock = 51,
                CantidadProductoStock = 3.5m,
                IdDepositoStock = 52
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 12,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddHours(8),
                Observacion = "Fertilización observada",
                Costo = 70m,
                IdMoneda = (int)Monedas.DolarOficial,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                IdLote = 1,
                IdCicloCultivo = 9,
                Cantidad = 5m,
                IdUnidadCantidad = 2,
                Dosis = 1.5m,
                IdUnidadDosis = 1,
                IdNutriente = 21,
                IdTipoFertilizante = 20,
                IdMetodoAplicacion = 32,
                IdProductoStock = 61,
                CantidadProductoStock = 8.25m,
                IdDepositoStock = 62
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 13,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddHours(7),
                Observacion = "Cosecha observada",
                Costo = 90m,
                IdMoneda = (int)Monedas.Peso,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                IdLote = 1,
                IdCicloCultivo = 10,
                IdCultivo = 6,
                Rendimiento = 3.2m,
                IdUnidadRendimiento = 7,
                HumedadGrano = 14.5m,
                SuperficieCosechada = 20m,
                IdUnidadSuperficieCosechada = 6
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 14,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(Hoy.AddDays(-1)),
                TipoGasto = TipoGastoEnum.Combustible,
                Observacion = "Nafta",
                Costo = 25m,
                IdMoneda = (int)Monedas.DolarOficial
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 100,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 10,
                NombreArchivo = "siembra.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 101,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Gasto,
                IdEntidad = 14,
                NombreArchivo = "gasto.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(5, result.Data!.Count);

            var fechaSiembra = Hoy.ToString("yyyy-MM-dd");
            var siembra = result.Data.Single(o => o.Tipo == TiposAdjuntoOperacion.Siembra);
            Assert.Equal(10, siembra.Id);
            Assert.Equal((int)TipoActividadEnum.Siembra, siembra.IdTipoActividad);
            Assert.Equal($"Siembra · Lote Norte · {fechaSiembra}", siembra.Etiqueta);
            Assert.Equal(fechaSiembra, siembra.Fecha);
            Assert.Equal(100m, siembra.Costo);
            Assert.True(siembra.EsDolar);
            Assert.Equal("Siembra observada", siembra.Observacion);
            Assert.Equal(1, siembra.IdLote);
            Assert.Equal(5, siembra.IdCultivo);
            Assert.Equal(7, siembra.IdCicloCultivo);
            Assert.Null(siembra.TipoGasto);
            Assert.Equal(100, siembra.IdAdjunto);
            Assert.Equal(100m, siembra.DatosEspecificos.Costo);
            Assert.True(siembra.DatosEspecificos.EsDolar);
            Assert.Equal(5, siembra.DatosEspecificos.IdCultivo);
            Assert.Equal(12.5m, siembra.DatosEspecificos.Superficie);
            Assert.Equal(6, siembra.DatosEspecificos.IdUnidadSuperficie);
            Assert.Equal(80m, siembra.DatosEspecificos.Densidad);
            Assert.Equal(1, siembra.DatosEspecificos.IdUnidadDensidad);
            Assert.Equal(30, siembra.DatosEspecificos.IdMetodoSiembra);
            Assert.Equal(41, siembra.DatosEspecificos.IdProductoStock);
            Assert.Equal(12.75m, siembra.DatosEspecificos.CantidadProductoStock);
            Assert.Equal(42, siembra.DatosEspecificos.IdDepositoStock);

            var pulverizacion = result.Data.Single(o => o.Tipo == TiposAdjuntoOperacion.Pulverizacion);
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, pulverizacion.IdTipoActividad);
            Assert.Equal($"Pulverización · Lote Norte · {fechaSiembra}", pulverizacion.Etiqueta);
            Assert.False(pulverizacion.EsDolar);
            Assert.Null(pulverizacion.IdCultivo);
            Assert.Equal(8, pulverizacion.IdCicloCultivo);
            Assert.Null(pulverizacion.IdAdjunto);
            Assert.Equal(10m, pulverizacion.DatosEspecificos.Volumen);
            Assert.Equal(3, pulverizacion.DatosEspecificos.IdUnidadVolumen);
            Assert.Equal(2m, pulverizacion.DatosEspecificos.Dosis);
            Assert.Equal(3, pulverizacion.DatosEspecificos.IdUnidadDosis);
            Assert.Equal(22, pulverizacion.DatosEspecificos.IdProductoAgroquimico);
            Assert.Equal("Viento leve", pulverizacion.DatosEspecificos.CondicionesClimaticas);
            Assert.Equal(51, pulverizacion.DatosEspecificos.IdProductoStock);
            Assert.Equal(3.5m, pulverizacion.DatosEspecificos.CantidadProductoStock);
            Assert.Equal(52, pulverizacion.DatosEspecificos.IdDepositoStock);

            var fertilizacion = result.Data.Single(o => o.Tipo == TiposAdjuntoOperacion.Fertilizacion);
            Assert.Equal((int)TipoActividadEnum.Fertilizado, fertilizacion.IdTipoActividad);
            Assert.Equal($"Fertilización · Lote Norte · {fechaSiembra}", fertilizacion.Etiqueta);
            Assert.True(fertilizacion.EsDolar);
            Assert.Equal(9, fertilizacion.IdCicloCultivo);
            Assert.Equal(5m, fertilizacion.DatosEspecificos.Cantidad);
            Assert.Equal(2, fertilizacion.DatosEspecificos.IdUnidadCantidad);
            Assert.Equal(1.5m, fertilizacion.DatosEspecificos.Dosis);
            Assert.Equal(1, fertilizacion.DatosEspecificos.IdUnidadDosis);
            Assert.Equal(21, fertilizacion.DatosEspecificos.IdNutriente);
            Assert.Equal(20, fertilizacion.DatosEspecificos.IdTipoFertilizante);
            Assert.Equal(32, fertilizacion.DatosEspecificos.IdMetodoAplicacion);
            Assert.Equal(61, fertilizacion.DatosEspecificos.IdProductoStock);
            Assert.Equal(8.25m, fertilizacion.DatosEspecificos.CantidadProductoStock);
            Assert.Equal(62, fertilizacion.DatosEspecificos.IdDepositoStock);

            var cosecha = result.Data.Single(o => o.Tipo == TiposAdjuntoOperacion.Cosecha);
            Assert.Equal((int)TipoActividadEnum.Cosecha, cosecha.IdTipoActividad);
            Assert.Equal($"Cosecha · Lote Norte · {fechaSiembra}", cosecha.Etiqueta);
            Assert.Equal(6, cosecha.IdCultivo);
            Assert.Equal(10, cosecha.IdCicloCultivo);
            Assert.Equal(3.2m, cosecha.DatosEspecificos.Rendimiento);
            Assert.Equal(7, cosecha.DatosEspecificos.IdUnidadRendimiento);
            Assert.Equal(14.5m, cosecha.DatosEspecificos.HumedadGrano);
            Assert.Equal(20m, cosecha.DatosEspecificos.SuperficieCosechada);
            Assert.Equal(6, cosecha.DatosEspecificos.IdUnidadSuperficieCosechada);
            Assert.Equal(6, cosecha.DatosEspecificos.IdCultivo);

            var gasto = result.Data.Single(o => o.Tipo == TiposAdjuntoOperacion.Gasto);
            Assert.Equal(14, gasto.Id);
            Assert.Null(gasto.IdTipoActividad);
            Assert.Equal($"Gasto · Combustible · {Hoy.AddDays(-1):yyyy-MM-dd}", gasto.Etiqueta);
            Assert.Equal((int)TipoGastoEnum.Combustible, gasto.TipoGasto);
            Assert.Null(gasto.IdLote);
            Assert.Null(gasto.IdCultivo);
            Assert.Null(gasto.IdCicloCultivo);
            Assert.True(gasto.EsDolar);
            Assert.Equal("Nafta", gasto.Observacion);
            Assert.Equal(101, gasto.IdAdjunto);
            Assert.Equal(25m, gasto.DatosEspecificos.Costo);
            Assert.True(gasto.DatosEspecificos.EsDolar);
            Assert.Null(gasto.DatosEspecificos.Superficie);

            // Orden global por fecha descendente: las labores de hoy antes que el gasto de ayer.
            Assert.Equal(TiposAdjuntoOperacion.Siembra, result.Data[0].Tipo);
            Assert.Equal(TiposAdjuntoOperacion.Gasto, result.Data[^1].Tipo);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_AislaPorLicenciaYCampaniaYExcluyeAdjuntoAjeno()
        {
            await SembrarLoteAsync();
            await AddTestDataAsync(new Siembra
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                Fecha = Hoy.AddHours(10)
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 20,
                IdLicencia = 2,
                IdCampania = 1,
                Fecha = Hoy.AddHours(10)
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 21,
                IdLicencia = 1,
                IdCampania = 2,
                IdLote = 1,
                Fecha = Hoy.AddHours(10)
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 90,
                IdLicencia = 2,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 10,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            var item = Assert.Single(result.Data!);
            Assert.Equal(10, item.Id);
            Assert.Null(item.IdAdjunto);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_SinLote_UsaEtiquetaSinNombreDeLote()
        {
            await AddTestDataAsync(new Cosecha
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 999,
                Fecha = Hoy,
                Observacion = "Sin lote"
            });

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            var item = Assert.Single(result.Data!);
            Assert.Equal($"Cosecha ·  · {Hoy:yyyy-MM-dd}", item.Etiqueta);
            Assert.Equal("Sin lote", item.Observacion);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_LimiteExactoDe7Dias_IncluyeLimiteYExcluyeAnterior()
        {
            var corte = Hoy.AddDays(-7);
            await AddTestDataAsync(new Siembra
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = corte
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 11,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = corte.AddTicks(-1)
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 12,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(corte),
                TipoGasto = TipoGastoEnum.Otros
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 13,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(corte).AddDays(-1),
                TipoGasto = TipoGastoEnum.Otros
            });

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Count);
            Assert.Contains(result.Data, o => o.Tipo == TiposAdjuntoOperacion.Siembra && o.Id == 10);
            Assert.Contains(result.Data, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == 12);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_ConfiguracionMaxPorTipo_AplicaTopePorCadaTipo()
        {
            for (var i = 1; i <= 3; i++)
            {
                await AddTestDataAsync(new Siembra
                {
                    Id = i,
                    IdLicencia = 1,
                    IdCampania = 1,
                    Fecha = Hoy.AddHours(i)
                });
                await AddTestDataAsync(new Gasto
                {
                    Id = 100 + i,
                    IdLicencia = 1,
                    IdCampania = 1,
                    Fecha = DateOnly.FromDateTime(Hoy),
                    TipoGasto = TipoGastoEnum.Otros
                });
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [OfflineRecentService.ClaveConfigMaxPorTipo] = "2"
                })
                .Build();

            var result = await CrearServicio(configuration).ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Count(o => o.Tipo == TiposAdjuntoOperacion.Siembra));
            Assert.Equal(2, result.Data.Count(o => o.Tipo == TiposAdjuntoOperacion.Gasto));
            Assert.Contains(result.Data, o => o.Tipo == TiposAdjuntoOperacion.Siembra && o.Id == 3);
            Assert.DoesNotContain(result.Data, o => o.Tipo == TiposAdjuntoOperacion.Siembra && o.Id == 1);
            Assert.Contains(result.Data, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == 103);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_DefaultMax50PorTipo_CortaElExcedente()
        {
            for (var i = 1; i <= 51; i++)
            {
                await AddTestDataAsync(new Siembra
                {
                    Id = i,
                    IdLicencia = 1,
                    IdCampania = 1,
                    Fecha = Hoy.AddMinutes(i)
                });
            }

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            Assert.Equal(50, result.Data!.Count);
            Assert.Equal(51, result.Data[0].Id);
            Assert.DoesNotContain(result.Data, o => o.Id == 1);
        }

        [Theory]
        [InlineData("abc")]
        [InlineData("0")]
        [InlineData("-3")]
        public async Task ObtenerRecientesAsync_ConfiguracionInvalida_UsaDefaults(string invalido)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [OfflineRecentService.ClaveConfigDias] = invalido,
                    [OfflineRecentService.ClaveConfigMaxPorTipo] = invalido
                })
                .Build();
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddDays(-7)
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddDays(-8)
            });

            var result = await CrearServicio(configuration).ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            Assert.Equal(1, Assert.Single(result.Data!).Id);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_ConfiguracionDiasValida_RespetaValor()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [OfflineRecentService.ClaveConfigDias] = "2"
                })
                .Build();
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddDays(-2)
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = Hoy.AddDays(-3)
            });

            var result = await CrearServicio(configuration).ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            Assert.Equal(1, Assert.Single(result.Data!).Id);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_SinLicenciaOSinCampaniaOMalCampaniaOFueraDeRango_DevuelveVacio()
        {
            var sinLicencia = new Mock<IUserContext>();
            sinLicencia.SetupGet(u => u.IdLicencia).Returns((int?)null);
            sinLicencia.SetupGet(u => u.IdCampaña).Returns(1);

            var sinCampania = new Mock<IUserContext>();
            sinCampania.SetupGet(u => u.IdLicencia).Returns(1);
            sinCampania.SetupGet(u => u.IdCampaña).Returns((int?)null);

            var otraCampania = new Mock<IUserContext>();
            otraCampania.SetupGet(u => u.IdLicencia).Returns(1);
            otraCampania.SetupGet(u => u.IdCampaña).Returns(2);

            var servicioSinLicencia = CrearServicio(userContext: sinLicencia.Object);
            var servicioSinCampania = CrearServicio(userContext: sinCampania.Object);
            var servicioOtraCampania = CrearServicio(userContext: otraCampania.Object);
            var servicioNormal = CrearServicio();

            DbContext.Dispose();

            Assert.Empty((await servicioSinLicencia.ObtenerRecientesAsync(1)).Data!);
            Assert.Empty((await servicioSinCampania.ObtenerRecientesAsync(1)).Data!);
            Assert.Empty((await servicioOtraCampania.ObtenerRecientesAsync(1)).Data!);
            Assert.Empty((await servicioNormal.ObtenerRecientesAsync(0)).Data!);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_SoloGastos_NoConsultaLotes()
        {
            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(Hoy),
                TipoGasto = TipoGastoEnum.Sueldo
            });

            var result = await CrearServicio().ObtenerRecientesAsync(1);

            Assert.True(result.Success);
            var item = Assert.Single(result.Data!);
            Assert.Equal(TiposAdjuntoOperacion.Gasto, item.Tipo);
            Assert.Equal($"Gasto · Sueldo · {Hoy:yyyy-MM-dd}", item.Etiqueta);
        }

        [Fact]
        public async Task ObtenerRecientesAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            await SembrarLoteAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var result = await servicio.ObtenerRecientesAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
