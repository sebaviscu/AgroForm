using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2OrdenTrabajoPdfTests : ServiceTestBase
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private OrdenTrabajoService CrearServicio()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new[]
                {
                    new KeyValuePair<string, string?>("App:PublicBaseUrl", "https://app.test"),
                    new KeyValuePair<string, string?>("OrdenTrabajo:ExpiracionDias", "15")
                })
                .Build();

            return new OrdenTrabajoService(
                new UnitOfWork(DbContext),
                NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                configuration,
                GetService<IActividadService>());
        }

        private async Task SembrarBaseAsync(
            bool esPlanGratuito = false,
            string? coordenadas = null,
            double? lat = -34.6,
            double? lng = -58.4,
            int? idClienteAsesor = null)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                EsPlanGratuito = true
            });
            await AddTestDataAsync(new Moneda
            {
                Id = 1,
                Codigo = "ARS",
                Nombre = "Peso",
                TipoCambioReferencia = 1000m
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Campaña ajena",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campo Norte",
                Latitud = lat,
                Longitud = lng,
                CoordenadasPoligono = coordenadas,
                IdClienteAsesor = idClienteAsesor
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Campo Ajeno"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 100m
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Lote Ajeno",
                IdCampo = 2,
                IdCampania = 2
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
                RegistroSENASA = "SENASA-123",
                PrincipioActivo = "Glifosato sal potásica",
                CarenciaDias = 14,
                PeriodoReingresoHoras = 24,
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito principal",
                Activo = true,
                EsPredeterminado = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
        }

        private async Task SembrarMarcaAsync()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = 1,
                NombreComercial = "Asesor Agro",
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                ColorPrimario = "#1A5276",
                ColorSecundario = "#2C3E50",
                TextoPie = "Pie del asesor",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v1"
            });
        }

        private async Task<int> SembrarOrdenAsync(
            int id = 100,
            int idLicencia = 1,
            int idCampania = 1,
            int idCampo = 1,
            int? idLote = 1,
            string? observaciones = "Aplicar temprano",
            string? condiciones = "Viento < 10 km/h")
        {
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                IdCampo = idCampo,
                IdLote = idLote,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Estado = EstadoOrdenTrabajo.Enviada,
                Observaciones = observaciones,
                CondicionesTecnicas = condiciones,
                IdUsuarioResponsable = 1,
                FechaConfirmacion = idLicencia == 1 ? new DateTime(2026, 12, 27, 10, 30, 0) : null,
                ObservacionesConfirmacion = idLicencia == 1 ? "Confirmada completa" : null,
                IdLaborGenerada = idLicencia == 1 ? 55 : null
            });
            await AddTestDataAsync(new OrdenTrabajoDetalle
            {
                Id = id * 10 + 1,
                IdLicencia = idLicencia,
                IdOrdenTrabajo = id,
                IdProducto = idLicencia == 1 ? 1 : null,
                ProductoTexto = idLicencia == 1 ? null : "Producto ajeno",
                Dosis = 2.5m,
                Unidad = "L",
                IdDeposito = idLicencia == 1 ? 1 : null,
                Observacion = "Detalle"
            });
            return id;
        }

        private static void AssertPdfValido(OperationResult<byte[]> resultado)
        {
            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.NotNull(resultado.Data);
            Assert.True(resultado.Data!.Length > 800);
            Assert.Equal(
                new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D },
                resultado.Data.Take(5).ToArray());
        }

        [Fact]
        public async Task GenerarPdfAsync_OrdenPropiaConMarca_GeneraPdfValido()
        {
            await SembrarBaseAsync();
            await SembrarMarcaAsync();
            var id = await SembrarOrdenAsync();

            var resultado = await CrearServicio().GenerarPdfAsync(id);

            AssertPdfValido(resultado);
        }

        [Fact]
        public async Task GenerarPdfAsync_PlanGratuito_UsaFallbackSinRomper()
        {
            await SembrarBaseAsync(esPlanGratuito: true);
            await SembrarMarcaAsync();
            var id = await SembrarOrdenAsync();

            var resultado = await CrearServicio().GenerarPdfAsync(id);

            AssertPdfValido(resultado);
        }

        [Fact]
        public async Task GenerarPdfAsync_MarcaClienteExclusivo_GeneraPdfValido()
        {
            await SembrarBaseAsync(idClienteAsesor: 10);
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Cliente Exclusivo",
                Activo = true
            });
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 1,
                IdLicencia = 1,
                IdClienteAsesor = 10,
                NombreComercial = "Marca Cliente",
                ColorPrimario = "#0D6EFD",
                TextoPie = "Pie cliente",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v1"
            });
            await SembrarMarcaAsync();
            var id = await SembrarOrdenAsync();

            var resultado = await CrearServicio().GenerarPdfAsync(id);

            AssertPdfValido(resultado);
        }

        [Fact]
        public async Task GenerarPdfAsync_OrdenAjenaOInexistente_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await SembrarOrdenAsync(id: 200, idLicencia: 2, idCampania: 2, idCampo: 2, idLote: 2);
            var servicio = CrearServicio();

            var ajena = await servicio.GenerarPdfAsync(200);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var inexistente = await servicio.GenerarPdfAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var invalida = await servicio.GenerarPdfAsync(0);
            Assert.False(invalida.Success);
            Assert.Equal("NOT_FOUND", invalida.ErrorCode);
        }

        [Fact]
        public async Task GenerarPdfAsync_CroquisAdjuntoPng_SeIncrustaYValida()
        {
            await SembrarBaseAsync();
            var id = await SembrarOrdenAsync();
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 500,
                IdLicencia = 1,
                IdOrdenTrabajo = id,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "croquis.png",
                ContentType = "image/png",
                TamanoBytes = PngValido.Length,
                Contenido = PngValido
            });

            var resultado = await CrearServicio().GenerarPdfAsync(id);

            AssertPdfValido(resultado);
        }

        [Fact]
        public async Task GenerarPdfAsync_CroquisAdjuntoInvalido_NoRompe()
        {
            await SembrarBaseAsync();
            var id = await SembrarOrdenAsync();
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 501,
                IdLicencia = 1,
                IdOrdenTrabajo = id,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "roto.png",
                ContentType = "image/png",
                TamanoBytes = 4,
                Contenido = new byte[] { 1, 2, 3, 4 }
            });

            var resultado = await CrearServicio().GenerarPdfAsync(id);

            AssertPdfValido(resultado);
        }

        [Fact]
        public async Task GenerarPdfAsync_PoligonoValidoEInvalido_NoRompe()
        {
            const string poligonoValido =
                "[{\"lat\":-34.6,\"lng\":-58.4},{\"lat\":-34.7,\"lng\":-58.5},{\"lat\":-34.8,\"lng\":-58.4}]";
            var puntos = OrdenTrabajoPdfWriter.ParsearPoligono(poligonoValido);
            Assert.NotNull(puntos);
            Assert.Equal(3, puntos!.Count);

            await SembrarBaseAsync(coordenadas: poligonoValido);
            var id = await SembrarOrdenAsync();
            var servicio = CrearServicio();

            AssertPdfValido(await servicio.GenerarPdfAsync(id));

            var campo = await DbContext.Campos.FirstAsync(c => c.Id == 1);
            campo.CoordenadasPoligono = "no-es-json";
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            AssertPdfValido(await servicio.GenerarPdfAsync(id));

            campo = await DbContext.Campos.FirstAsync(c => c.Id == 1);
            campo.CoordenadasPoligono = "[{\"lat\":1,\"lng\":2},{\"lat\":3,\"lng\":4}]";
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            AssertPdfValido(await servicio.GenerarPdfAsync(id));
        }

        [Fact]
        public async Task GenerarPdfAsync_PoligonoConDemasiadosPuntos_NoSeDibujaYNoRompe()
        {
            var puntos = string.Join(",",
                Enumerable.Repeat("{\"lat\":-34,\"lng\":-58}", OrdenTrabajoPdfWriter.MaxPuntosPoligono + 1));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(puntos));

            await SembrarBaseAsync(coordenadas: puntos);
            var id = await SembrarOrdenAsync();

            AssertPdfValido(await CrearServicio().GenerarPdfAsync(id));
        }

        [Theory]
        [InlineData("[{\"lat\":90.1,\"lng\":0},{\"lat\":0,\"lng\":0},{\"lat\":1,\"lng\":1}]")]
        [InlineData("[{\"lat\":-90.1,\"lng\":0},{\"lat\":0,\"lng\":0},{\"lat\":1,\"lng\":1}]")]
        [InlineData("[{\"lat\":0,\"lng\":180.1},{\"lat\":0,\"lng\":0},{\"lat\":1,\"lng\":1}]")]
        [InlineData("[{\"lat\":0,\"lng\":-180.1},{\"lat\":0,\"lng\":0},{\"lat\":1,\"lng\":1}]")]
        public async Task GenerarPdfAsync_PoligonoFueraDeRango_NoSeDibujaYNoRompe(string coordenadas)
        {
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(coordenadas));

            await SembrarBaseAsync(coordenadas: coordenadas);
            var id = await SembrarOrdenAsync();

            AssertPdfValido(await CrearServicio().GenerarPdfAsync(id));
        }

        [Fact]
        public async Task GenerarPdfAsync_TextosConControlesYSanitizacion_NoRompe()
        {
            var sucio = "Línea\u0001\u0007\r\n<img src=x>\u2014fin";
            var limpio = OrdenTrabajoPdfWriter.Sanitizar(sucio);
            Assert.False(limpio.Contains('\u0001'));
            Assert.False(limpio.Contains('\u0007'));
            Assert.False(limpio.Contains('\r'));
            Assert.False(limpio.Contains('\n'));
            Assert.Contains("<img src=x>", limpio);
            Assert.Contains("-", limpio);

            await SembrarBaseAsync();
            var id = await SembrarOrdenAsync(observaciones: sucio, condiciones: sucio);

            AssertPdfValido(await CrearServicio().GenerarPdfAsync(id));
        }
    }
}
