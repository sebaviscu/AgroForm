using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2MarcaClienteAsesorTests : ServiceTestBase
    {
        private const int Licencia = 1;
        private const int OtraLicencia = 2;
        private const int ClienteA = 10;
        private const int ClienteB = 11;
        private const int ClienteOtraLicencia = 20;

        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private static byte[] CrearPng(int ancho, int alto)
        {
            var bytes = new byte[24];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
            bytes[11] = 13;
            bytes[12] = (byte)'I';
            bytes[13] = (byte)'H';
            bytes[14] = (byte)'D';
            bytes[15] = (byte)'R';
            bytes[16] = (byte)(ancho >> 24);
            bytes[17] = (byte)(ancho >> 16);
            bytes[18] = (byte)(ancho >> 8);
            bytes[19] = (byte)ancho;
            bytes[20] = (byte)(alto >> 24);
            bytes[21] = (byte)(alto >> 16);
            bytes[22] = (byte)(alto >> 8);
            bytes[23] = (byte)alto;
            return bytes;
        }

        private static byte[] CrearJpeg(int ancho, int alto)
        {
            return new byte[]
            {
                0xFF, 0xD8,
                0xFF, 0xC0, 0x00, 0x0B, 0x08,
                (byte)(alto >> 8), (byte)alto,
                (byte)(ancho >> 8), (byte)ancho,
                0x01, 0x01, 0x11, 0x00
            };
        }

        private static byte[] CrearWebp(int ancho, int alto)
        {
            var bytes = new byte[30];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
            Encoding.ASCII.GetBytes("WEBP").CopyTo(bytes, 8);
            Encoding.ASCII.GetBytes("VP8X").CopyTo(bytes, 12);
            var w = ancho - 1;
            var h = alto - 1;
            bytes[24] = (byte)(w & 0xFF);
            bytes[25] = (byte)((w >> 8) & 0xFF);
            bytes[26] = (byte)((w >> 16) & 0xFF);
            bytes[27] = (byte)(h & 0xFF);
            bytes[28] = (byte)((h >> 8) & 0xFF);
            bytes[29] = (byte)((h >> 16) & 0xFF);
            return bytes;
        }

        private static (byte[] Bytes, string FileName) CrearImagen(string contentType, int ancho, int alto)
        {
            return contentType switch
            {
                "image/png" => (CrearPng(ancho, alto), "logo.png"),
                "image/jpeg" => (CrearJpeg(ancho, alto), "logo.jpg"),
                "image/webp" => (CrearWebp(ancho, alto), "logo.webp"),
                _ => throw new ArgumentOutOfRangeException(nameof(contentType))
            };
        }

        private readonly IMarcaAsesorService _service;

        public Fase2MarcaClienteAsesorTests()
        {
            AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = "Gratuito",
                Nombre = "Gratuito",
                PermiteMarcaAsesor = false,
                Activo = true
            }).GetAwaiter().GetResult();
            AddTestDataAsync(new PlanLicencia
            {
                Id = 2,
                Codigo = "Premium",
                Nombre = "Premium",
                PermiteMarcaAsesor = true,
                Activo = true
            }).GetAwaiter().GetResult();
            AddTestDataAsync(new Licencia
            {
                Id = Licencia,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = 2,
                EsPlanGratuito = false
            }).GetAwaiter().GetResult();
            AddTestDataAsync(new Licencia
            {
                Id = OtraLicencia,
                RazonSocial = "Licencia 2",
                Activo = true,
                IdPlan = 2,
                EsPlanGratuito = false
            }).GetAwaiter().GetResult();
            AddTestDataAsync(new ClienteAsesor { Id = ClienteA, IdLicencia = Licencia, Nombre = "Cliente A", Activo = true }).GetAwaiter().GetResult();
            AddTestDataAsync(new ClienteAsesor { Id = ClienteB, IdLicencia = Licencia, Nombre = "Cliente B", Activo = true }).GetAwaiter().GetResult();
            AddTestDataAsync(new ClienteAsesor { Id = ClienteOtraLicencia, IdLicencia = OtraLicencia, Nombre = "Cliente Otra Licencia", Activo = true }).GetAwaiter().GetResult();

            _service = GetService<IMarcaAsesorService>();
        }

        private static MarcaAsesorDto CrearDto(string nombre = "Marca Cliente") => new()
        {
            NombreComercial = nombre,
            EmailContacto = "cliente@test.local",
            TelefonoContacto = "+54 11 5555-1234",
            ColorPrimario = "#0d6efd",
            ColorSecundario = "#369",
            TextoPie = "Pie del cliente"
        };

        private static MarcaAsesorDto CrearDtoLicencia(string nombre = "Marca Licencia") => new()
        {
            NombreComercial = nombre,
            ColorPrimario = "#198754",
            ColorSecundario = "#20C997",
            TextoPie = "Pie de licencia"
        };

        private static IUserContext CrearUsuario(Roles rol, int? idClienteAsesor, int idLicencia = Licencia)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario-prueba",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario-prueba");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private static IConfiguration CrearConfigPortal()
            => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.test",
                    ["PortalPublico:ExpiracionDias"] = "30",
                    ["ReporteCompartido:ExpiracionDias"] = "30"
                })
                .Build();

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private async Task SembrarEscenarioPortalAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = Licencia, Nombre = "Campo A", IdClienteAsesor = ClienteA });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = Licencia, Nombre = "Campo B", IdClienteAsesor = ClienteB });
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = Licencia, Nombre = "Campo Sin Cliente", IdClienteAsesor = null });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = Licencia, Nombre = "Compartida", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 2, IdLicencia = Licencia, Nombre = "Exclusiva A", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = Licencia, IdCampo = 1, IdCampania = 1, Nombre = "L1", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = Licencia, IdCampo = 2, IdCampania = 1, Nombre = "L2", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = Licencia, IdCampo = 1, IdCampania = 2, Nombre = "L3", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = Licencia, IdCampo = 3, IdCampania = 1, Nombre = "L4", SuperficieHectareas = 5m });
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = Licencia,
                NombreComercial = "Marca Licencia",
                EmailContacto = "licencia@test.local",
                ColorPrimario = "#198754",
                ColorSecundario = "#20C997",
                TextoPie = "Pie licencia"
            });
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "Marca Cliente A",
                EmailContacto = "clientea@test.local",
                ColorPrimario = "#0D6EFD",
                ColorSecundario = "#336699",
                TextoPie = "Pie cliente A",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v-cliente-a"
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 1,
                NombreCampania = "Compartida",
                FechaInicio = ahora,
                FechaFin = ahora,
                FechaCreacion = ahora
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2,
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "Exclusiva A",
                FechaInicio = ahora,
                FechaFin = ahora,
                FechaCreacion = ahora
            });
        }

        private async Task SembrarEnlacePortalAsync(int id, int idCampania, string token, int? idCampo = null)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new EnlacePortalPublico
            {
                Id = id,
                IdLicencia = Licencia,
                IdCampania = idCampania,
                IdCampo = idCampo,
                TokenHash = HashToken(token),
                FechaCreacion = ahora,
                FechaExpiracion = ahora.AddDays(30),
                DiasVigencia = 30,
                Revocado = false
            });
        }

        private async Task SembrarEnlaceReporteAsync(int id, int idCampania, string token)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new ReporteCompartido
            {
                Id = id,
                IdLicencia = Licencia,
                IdCampania = idCampania,
                TokenHash = HashToken(token),
                FechaCreacion = ahora,
                FechaExpiracion = ahora.AddDays(30),
                DiasVigencia = 30,
                Revocado = false
            });
        }

        private PortalPublicoService CrearPortalService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                user,
                TenantAccessor,
                CrearConfigPortal(),
                PdfServiceMock.Object);

        private ReporteCompartidoService CrearReporteCompartidoService(IPdfService? pdfService = null)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ReporteCompartido>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                CrearConfigPortal(),
                pdfService ?? PdfServiceMock.Object);

        private CierreCampaniaService CrearCierreService(IPdfService? pdfService = null, IUserContext? user = null)
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarPdfCierreCampaniaAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return new CierreCampaniaService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                user ?? GetService<IUserContext>(),
                pdfService ?? PdfServiceMock.Object,
                plan.Object);
        }

        // ============================================================
        // Marca por cliente en MarcaAsesorService
        // ============================================================

        [Fact]
        public async Task GuardarYObtenerMarcaCliente_UsaTablaClienteYNoAfectaMarcaDeLicencia()
        {
            var licencia = await _service.GuardarAsync(CrearDtoLicencia());
            Assert.True(licencia.Success, licencia.ErrorMessage);

            var guardado = await _service.GuardarAsync(CrearDto("Marca Cliente A"), ClienteA);

            Assert.True(guardado.Success, guardado.ErrorMessage);
            Assert.Equal(ClienteA, guardado.Data!.IdClienteAsesor);
            Assert.Equal("Marca Cliente A", guardado.Data.NombreComercial);
            Assert.Equal("#0D6EFD", guardado.Data.ColorPrimario);
            Assert.Equal("#336699", guardado.Data.ColorSecundario);

            var lecturaLicencia = await _service.ObtenerMarcaAsync();
            Assert.True(lecturaLicencia.Success);
            Assert.Equal("Marca Licencia", lecturaLicencia.Data!.NombreComercial);
            Assert.Null(lecturaLicencia.Data.IdClienteAsesor);

            var lecturaCliente = await _service.ObtenerMarcaAsync(ClienteA);
            Assert.True(lecturaCliente.Success);
            Assert.Equal(ClienteA, lecturaCliente.Data!.IdClienteAsesor);
            Assert.Equal("Marca Cliente A", lecturaCliente.Data.NombreComercial);

            var lecturaOtroCliente = await _service.ObtenerMarcaAsync(ClienteB);
            Assert.True(lecturaOtroCliente.Success);
            Assert.Equal(ClienteB, lecturaOtroCliente.Data!.IdClienteAsesor);
            Assert.Equal(string.Empty, lecturaOtroCliente.Data.NombreComercial);

            DbContext.ChangeTracker.Clear();
            var clientes = await DbContext.MarcasClienteAsesor.AsNoTracking().ToListAsync();
            Assert.Single(clientes);
            Assert.Equal(Licencia, clientes[0].IdLicencia);
            Assert.Equal(ClienteA, clientes[0].IdClienteAsesor);
            Assert.Single(await DbContext.MarcasAsesor.AsNoTracking().ToListAsync());
        }

        [Fact]
        public async Task GuardarAsync_ClienteMarcaExistente_ActualizaSinDuplicarFila()
        {
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 1,
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "Marca vieja",
                ColorPrimario = "#111111"
            });

            var result = await _service.GuardarAsync(CrearDto("Marca nueva"), ClienteA);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Marca nueva", result.Data!.NombreComercial);
            DbContext.ChangeTracker.Clear();
            var filas = await DbContext.MarcasClienteAsesor.AsNoTracking().ToListAsync();
            Assert.Single(filas);
            Assert.Equal("Marca nueva", filas[0].NombreComercial);
            Assert.Equal("#0D6EFD", filas[0].ColorPrimario);
        }

        [Fact]
        public async Task GuardarLogoYObtenerLogo_ClienteValidaMagicBytesYActualizaVersion()
        {
            var licenciaLogo = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");
            Assert.True(licenciaLogo.Success, licenciaLogo.ErrorMessage);

            var guardado = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png", ClienteA);
            Assert.True(guardado.Success, guardado.ErrorMessage);
            Assert.Equal(ClienteA, guardado.Data!.IdClienteAsesor);
            Assert.True(guardado.Data.TieneLogo);
            Assert.False(string.IsNullOrWhiteSpace(guardado.Data.LogoVersion));

            var logo = await _service.ObtenerLogoAsync(ClienteA);
            Assert.True(logo.Success, logo.ErrorMessage);
            Assert.Equal(PngValido, logo.Data!.Contenido);
            Assert.Equal("image/png", logo.Data.ContentType);

            var sinLogoOtroCliente = await _service.ObtenerLogoAsync(ClienteB);
            Assert.False(sinLogoOtroCliente.Success);
            Assert.Equal("NOT_FOUND", sinLogoOtroCliente.ErrorCode);

            var invalido = await _service.GuardarLogoAsync(new byte[] { 1, 2, 3, 4 }, "image/png", "logo.png", ClienteA);
            Assert.False(invalido.Success);
            Assert.Equal("VALIDATION_ERROR", invalido.ErrorCode);

            var extensionInvalida = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.gif", ClienteA);
            Assert.False(extensionInvalida.Success);
            Assert.Equal("VALIDATION_ERROR", extensionInvalida.ErrorCode);

            var eliminado = await _service.EliminarLogoAsync(ClienteA);
            Assert.True(eliminado.Success, eliminado.ErrorMessage);
            Assert.Equal(ClienteA, eliminado.Data!.IdClienteAsesor);
            Assert.False(eliminado.Data.TieneLogo);

            var logoEliminado = await _service.ObtenerLogoAsync(ClienteA);
            Assert.False(logoEliminado.Success);
            Assert.Equal("NOT_FOUND", logoEliminado.ErrorCode);

            // La marca y el logo de la licencia quedan intactos.
            var logooLicencia = await _service.ObtenerLogoAsync();
            Assert.True(logooLicencia.Success);
            Assert.Equal(PngValido, logooLicencia.Data!.Contenido);
        }

        [Theory]
        [InlineData("image/png")]
        [InlineData("image/jpeg")]
        [InlineData("image/webp")]
        public async Task GuardarLogoAsync_DimensionesBomba_RechazaLicenciaYCliente(string contentType)
        {
            var (bomba, nombre) = CrearImagen(contentType, 3000, 3000);

            var licencia = await _service.GuardarLogoAsync(bomba, contentType, nombre);
            var cliente = await _service.GuardarLogoAsync(bomba, contentType, nombre, ClienteA);

            foreach (var result in new[] { licencia, cliente })
            {
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
                Assert.Contains("dimensiones del logo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("2048", result.ErrorMessage);
            }

            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
            Assert.Equal(0, await DbContext.MarcasClienteAsesor.CountAsync());
        }

        [Theory]
        [InlineData("image/png")]
        [InlineData("image/jpeg")]
        [InlineData("image/webp")]
        public async Task GuardarLogoAsync_DimensionesValidas_GuardaEnLicenciaYCliente(string contentType)
        {
            var (imagen, nombre) = CrearImagen(contentType, 640, 480);

            var licencia = await _service.GuardarLogoAsync(imagen, contentType, nombre);
            Assert.True(licencia.Success, licencia.ErrorMessage);
            Assert.True(licencia.Data!.TieneLogo);

            var cliente = await _service.GuardarLogoAsync(imagen, contentType, nombre, ClienteA);
            Assert.True(cliente.Success, cliente.ErrorMessage);
            Assert.Equal(ClienteA, cliente.Data!.IdClienteAsesor);
            Assert.True(cliente.Data.TieneLogo);
        }

        [Fact]
        public async Task GuardarAsync_Cliente_ValidacionesDeCamposYLogo()
        {
            var invalidos = new[]
            {
                new MarcaAsesorDto { NombreComercial = "" },
                new MarcaAsesorDto { NombreComercial = new string('a', MarcaAsesorService.MaxNombreComercial + 1) },
                new MarcaAsesorDto { NombreComercial = "Cliente", EmailContacto = "sin-arroba" },
                new MarcaAsesorDto { NombreComercial = "Cliente", TelefonoContacto = "123\n456" },
                new MarcaAsesorDto { NombreComercial = "Cliente", ColorPrimario = "red" },
                new MarcaAsesorDto { NombreComercial = "Cliente", ColorSecundario = "#12" },
                new MarcaAsesorDto { NombreComercial = "Cliente", TextoPie = new string('x', MarcaAsesorService.MaxTextoPie + 1) },
                new MarcaAsesorDto { NombreComercial = "Cliente", TextoPie = "Pie\u0001control" }
            };

            foreach (var dto in invalidos)
            {
                var result = await _service.GuardarAsync(dto, ClienteA);
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            }

            Assert.Equal(0, await DbContext.MarcasClienteAsesor.CountAsync());
        }

        [Fact]
        public async Task GuardarAsync_DebeNormalizarColoresYTextoPieEnMarcaCliente()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "  Cliente  ",
                ColorPrimario = " #abc ",
                ColorSecundario = "#0d6efd",
                TextoPie = "  Pie cliente  "
            }, ClienteA);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Cliente", result.Data!.NombreComercial);
            Assert.Equal("#AABBCC", result.Data.ColorPrimario);
            Assert.Equal("#0D6EFD", result.Data.ColorSecundario);
            Assert.Equal("Pie cliente", result.Data.TextoPie);
        }

        [Fact]
        public async Task PlanGratuito_BloqueaMarcaDeClienteLecturaEscrituraYLogo()
        {
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 1,
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "Marca Cliente A",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            });

            var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == Licencia);
            licencia.IdPlan = 1;
            licencia.EsPlanGratuito = true;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var lectura = await _service.ObtenerMarcaAsync(ClienteA);
            Assert.True(lectura.Success);
            Assert.Equal(string.Empty, lectura.Data!.NombreComercial);
            Assert.False(lectura.Data.TieneLogo);

            var guardar = await _service.GuardarAsync(CrearDto(), ClienteA);
            Assert.False(guardar.Success);
            Assert.Equal("PLAN_LIMIT", guardar.ErrorCode);

            var guardarLogo = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png", ClienteA);
            Assert.Equal("PLAN_LIMIT", guardarLogo.ErrorCode);

            var eliminarLogo = await _service.EliminarLogoAsync(ClienteA);
            Assert.Equal("PLAN_LIMIT", eliminarLogo.ErrorCode);

            var obtenerLogo = await _service.ObtenerLogoAsync(ClienteA);
            Assert.Equal("NOT_FOUND", obtenerLogo.ErrorCode);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.MarcasClienteAsesor.CountAsync());
        }

        [Fact]
        public async Task Aislamiento_EntreClientesDeLaMismaLicencia()
        {
            await _service.GuardarAsync(CrearDto("Marca A"), ClienteA);
            await _service.GuardarLogoAsync(PngValido, "image/png", "a.png", ClienteA);

            var lecturaB = await _service.ObtenerMarcaAsync(ClienteB);
            Assert.True(lecturaB.Success);
            Assert.Equal(string.Empty, lecturaB.Data!.NombreComercial);
            Assert.False(lecturaB.Data.TieneLogo);

            await _service.GuardarAsync(CrearDto("Marca B"), ClienteB);
            var eliminadoA = await _service.EliminarLogoAsync(ClienteA);
            Assert.True(eliminadoA.Success);

            var logoB = await _service.ObtenerLogoAsync(ClienteB);
            Assert.False(logoB.Success);

            var lecturaA = await _service.ObtenerMarcaAsync(ClienteA);
            Assert.Equal("Marca A", lecturaA.Data!.NombreComercial);
            Assert.False(lecturaA.Data.TieneLogo);
        }

        [Fact]
        public async Task ClienteDeOtraLicencia_DevuelveNotFoundYNoLeeNiGuarda()
        {
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                IdLicencia = OtraLicencia,
                IdClienteAsesor = ClienteOtraLicencia,
                NombreComercial = "Marca Otra Licencia",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            });

            var obtener = await _service.ObtenerMarcaAsync(ClienteOtraLicencia);
            Assert.False(obtener.Success);
            Assert.Equal("NOT_FOUND", obtener.ErrorCode);

            var guardar = await _service.GuardarAsync(CrearDto(), ClienteOtraLicencia);
            Assert.False(guardar.Success);
            Assert.Equal("NOT_FOUND", guardar.ErrorCode);

            var logo = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png", ClienteOtraLicencia);
            Assert.Equal("NOT_FOUND", logo.ErrorCode);

            var eliminar = await _service.EliminarLogoAsync(ClienteOtraLicencia);
            Assert.Equal("NOT_FOUND", eliminar.ErrorCode);

            var obtenerLogo = await _service.ObtenerLogoAsync(ClienteOtraLicencia);
            Assert.Equal("NOT_FOUND", obtenerLogo.ErrorCode);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.MarcasClienteAsesor.IgnoreQueryFilters().CountAsync());
            Assert.Equal(0, await DbContext.MarcasClienteAsesor.IgnoreQueryFilters()
                .CountAsync(m => m.IdLicencia == Licencia));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task IdClienteInvalido_DevuelveValidationError(int idCliente)
        {
            Assert.Equal("VALIDATION_ERROR", (await _service.ObtenerMarcaAsync(idCliente)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await _service.GuardarAsync(CrearDto(), idCliente)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png", idCliente)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await _service.EliminarLogoAsync(idCliente)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await _service.ObtenerLogoAsync(idCliente)).ErrorCode);
        }

        // ============================================================
        // Helper de resolución: precedencia y exclusividad
        // ============================================================

        [Fact]
        public async Task ResolverMarcaEfectiva_PrecedenciaClienteLicenciaYFallback()
        {
            var uow = GetService<IUnitOfWork>();
            var licencia = await DbContext.Licencias.AsNoTracking().FirstAsync(l => l.Id == Licencia);

            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, null, ClienteA));
            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, null));

            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = Licencia,
                NombreComercial = "Marca Licencia",
                ColorPrimario = "#198754",
                TextoPie = "Pie licencia"
            });
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "Marca Cliente A",
                ColorPrimario = "#0D6EFD",
                TextoPie = "Pie cliente",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v-a"
            });

            var deLicencia = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, null);
            Assert.Equal("Marca Licencia", deLicencia!.NombreComercial);

            var fallbackSinMarcaCliente = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteB);
            Assert.Equal("Marca Licencia", fallbackSinMarcaCliente!.NombreComercial);

            var deCliente = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteA);
            Assert.NotNull(deCliente);
            Assert.Equal("Marca Cliente A", deCliente!.NombreComercial);
            Assert.Equal("#0D6EFD", deCliente.ColorPrimario);
            Assert.Equal("Pie cliente", deCliente.TextoPie);
            Assert.Equal(PngValido, deCliente.LogoContenido);
            Assert.Equal("image/png", deCliente.LogoContentType);
            Assert.Equal("v-a", deCliente.LogoVersion);
        }

        [Fact]
        public async Task ResolverMarcaEfectiva_MarcaClienteSinNombre_CaeALaLicenciaYFallbackNull()
        {
            var uow = GetService<IUnitOfWork>();
            var licencia = await DbContext.Licencias.AsNoTracking().FirstAsync(l => l.Id == Licencia);
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "   ",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            });

            // Sin nombre comercial la marca de cliente no debe tapar el fallback.
            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteA));

            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = Licencia,
                NombreComercial = "Marca Licencia"
            });

            var conLicencia = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteA);
            Assert.NotNull(conLicencia);
            Assert.Equal("Marca Licencia", conLicencia!.NombreComercial);
        }

        [Fact]
        public async Task ResolverMarcaEfectiva_SoloLogoCliente_LuegoNombre_PasaDeLicenciaACliente()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = Licencia,
                NombreComercial = "Marca Licencia"
            });

            var logo = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png", ClienteB);
            Assert.True(logo.Success, logo.ErrorMessage);
            Assert.Equal(string.Empty, logo.Data!.NombreComercial);

            var uow = GetService<IUnitOfWork>();
            var licencia = await DbContext.Licencias.AsNoTracking().FirstAsync(l => l.Id == Licencia);
            var antes = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteB);
            Assert.NotNull(antes);
            Assert.Equal("Marca Licencia", antes!.NombreComercial);

            var guardado = await _service.GuardarAsync(CrearDto("Marca Cliente B"), ClienteB);
            Assert.True(guardado.Success, guardado.ErrorMessage);

            var despues = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(uow, licencia, ClienteB);
            Assert.NotNull(despues);
            Assert.Equal("Marca Cliente B", despues!.NombreComercial);
        }

        [Fact]
        public async Task ResolverMarcaEfectiva_PlanNoPermite_DevuelveNullFailClosed()
        {
            var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == Licencia);
            licencia.IdPlan = 1;
            licencia.EsPlanGratuito = true;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            await AddTestDataAsync(new MarcaAsesor { IdLicencia = Licencia, NombreComercial = "Marca Licencia" });
            await AddTestDataAsync(new MarcaClienteAsesor { IdLicencia = Licencia, IdClienteAsesor = ClienteA, NombreComercial = "Marca Cliente" });

            var licenciaGratuita = await DbContext.Licencias.AsNoTracking().FirstAsync(l => l.Id == Licencia);
            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(GetService<IUnitOfWork>(), licenciaGratuita, null));
            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(GetService<IUnitOfWork>(), licenciaGratuita, ClienteA));
        }

        [Fact]
        public async Task ObtenerIdClienteExclusivoCampania_CampoExclusivoYMezclas()
        {
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = Licencia, Nombre = "Campo A", IdClienteAsesor = ClienteA });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = Licencia, Nombre = "Campo B", IdClienteAsesor = ClienteB });
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = Licencia, Nombre = "Campo sin cliente", IdClienteAsesor = null });

            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = Licencia, IdCampo = 1, IdCampania = 1, Nombre = "L1" });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = Licencia, IdCampo = 1, IdCampania = 1, Nombre = "L2" });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = Licencia, IdCampo = 1, IdCampania = 2, Nombre = "L3" });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = Licencia, IdCampo = 2, IdCampania = 2, Nombre = "L4" });
            await AddTestDataAsync(new Lote { Id = 5, IdLicencia = Licencia, IdCampo = 1, IdCampania = 3, Nombre = "L5" });
            await AddTestDataAsync(new Lote { Id = 6, IdLicencia = Licencia, IdCampo = 3, IdCampania = 3, Nombre = "L6" });

            var uow = GetService<IUnitOfWork>();

            Assert.Equal(ClienteA, await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 1));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 2));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 3));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 99));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, OtraLicencia, 1));

            // Campaña compartida pero campo exclusivo de un cliente.
            Assert.Equal(ClienteA, await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 2, 1));
            Assert.Equal(ClienteB, await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 2, 2));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 2, 99));
        }

        // ============================================================
        // Portal MiPortal / PDF
        // ============================================================

        [Fact]
        public async Task PortalProductor_CampaniaCompartidaUsaLicenciaYExclusivaUsaCliente()
        {
            await SembrarEscenarioPortalAsync();
            var productor = CrearPortalService(CrearUsuario(Roles.Productor, ClienteA));

            var compartida = await productor.ObtenerMiPortalAsync(1);
            Assert.True(compartida.Success, compartida.ErrorMessage);
            Assert.Equal("Marca Licencia", compartida.Data!.Marca.NombreComercial);
            Assert.Equal("#198754", compartida.Data.Marca.ColorPrimario);

            var exclusiva = await productor.ObtenerMiPortalAsync(2);
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.Equal("Marca Cliente A", exclusiva.Data!.Marca.NombreComercial);
            Assert.Equal("#0D6EFD", exclusiva.Data.Marca.ColorPrimario);
            Assert.Equal("Pie cliente A", exclusiva.Data.Marca.TextoPie);
            Assert.StartsWith("data:image/png;base64,", exclusiva.Data.Marca.LogoDataUri);

            MarcaAsesor? marcaPdf = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaPdf = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

            var pdf = await productor.ObtenerPdfMiPortalAsync(2);
            Assert.True(pdf.Success, pdf.ErrorMessage);
            Assert.NotNull(marcaPdf);
            Assert.Equal("Marca Cliente A", marcaPdf!.NombreComercial);
        }

        // ============================================================
        // Portal público y PDF
        // ============================================================

        [Fact]
        public async Task PortalPublico_UsaMarcaDeClienteSoloSiCampaniaOCampoEsExclusivo()
        {
            await SembrarEscenarioPortalAsync();
            await SembrarEnlacePortalAsync(1, 2, "token-exclusiva");
            await SembrarEnlacePortalAsync(2, 1, "token-compartida");
            await SembrarEnlacePortalAsync(3, 1, "token-campo-a", idCampo: 1);

            var service = CrearPortalService(GetService<IUserContext>());

            var exclusiva = await service.ObtenerPublicoAsync("token-exclusiva");
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.Equal("Marca Cliente A", exclusiva.Data!.Marca.NombreComercial);

            var compartida = await service.ObtenerPublicoAsync("token-compartida");
            Assert.True(compartida.Success, compartida.ErrorMessage);
            Assert.Equal("Marca Licencia", compartida.Data!.Marca.NombreComercial);

            var campoExclusivo = await service.ObtenerPublicoAsync("token-campo-a");
            Assert.True(campoExclusivo.Success, campoExclusivo.ErrorMessage);
            Assert.Equal("Marca Cliente A", campoExclusivo.Data!.Marca.NombreComercial);

            MarcaAsesor? marcaPdf = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaPdf = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

            var pdfExclusiva = await service.ObtenerPdfAsync("token-exclusiva");
            Assert.True(pdfExclusiva.Success, pdfExclusiva.ErrorMessage);
            Assert.Equal("Marca Cliente A", marcaPdf!.NombreComercial);

            var pdfCompartida = await service.ObtenerPdfAsync("token-compartida");
            Assert.True(pdfCompartida.Success, pdfCompartida.ErrorMessage);
            Assert.Equal("Marca Licencia", marcaPdf!.NombreComercial);
        }

        [Fact]
        public async Task PortalPublico_DebeSanitizarColoresLogoYTextoDeMarcaCliente()
        {
            await SembrarEscenarioPortalAsync();
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 99,
                IdLicencia = Licencia,
                IdClienteAsesor = ClienteA,
                NombreComercial = "<script>alert('xss')</script> Cliente",
                ColorPrimario = "red;position:fixed",
                ColorSecundario = "#FFFFFF",
                TextoPie = "Pie\u0001cliente",
                LogoContenido = new byte[] { 1, 2, 3 },
                LogoContentType = "image/png"
            });
            // Reemplaza la marca de cliente sembrada por el escenario.
            DbContext.ChangeTracker.Clear();
            var marcasCliente = await DbContext.MarcasClienteAsesor
                .Where(m => m.IdClienteAsesor == ClienteA && m.Id != 99)
                .ToListAsync();
            DbContext.MarcasClienteAsesor.RemoveRange(marcasCliente);
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            await SembrarEnlacePortalAsync(10, 2, "token-xss");
            var service = CrearPortalService(GetService<IUserContext>());

            var result = await service.ObtenerPublicoAsync("token-xss");

            Assert.True(result.Success, result.ErrorMessage);
            var marca = result.Data!.Marca;
            Assert.Equal("<script>alert('xss')</script> Cliente", marca.NombreComercial);
            Assert.Null(marca.ColorPrimario);
            Assert.Null(marca.ColorSecundario);
            Assert.Null(marca.LogoDataUri);
            Assert.Equal("Pie cliente", marca.TextoPie);
        }

        // ============================================================
        // Reporte compartido
        // ============================================================

        [Fact]
        public async Task ReporteCompartido_UsaMarcaDeClienteEnCampaniaExclusivaYLicenciaEnCompartida()
        {
            await SembrarEscenarioPortalAsync();
            await SembrarEnlaceReporteAsync(1, 2, "reporte-exclusiva");
            await SembrarEnlaceReporteAsync(2, 1, "reporte-compartida");

            var pdfMock = new Mock<IPdfService>();
            MarcaAsesor? marcaPdf = null;
            pdfMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaPdf = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));
            var service = CrearReporteCompartidoService(pdfMock.Object);

            var exclusiva = await service.ObtenerParaVerAsync("reporte-exclusiva");
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.Equal("Marca Cliente A", exclusiva.Data!.Marca.NombreComercial);
            Assert.StartsWith("data:image/png;base64,", exclusiva.Data.Marca.LogoDataUri);

            var compartida = await service.ObtenerParaVerAsync("reporte-compartida");
            Assert.True(compartida.Success, compartida.ErrorMessage);
            Assert.Equal("Marca Licencia", compartida.Data!.Marca.NombreComercial);

            var pdfExclusiva = await service.ObtenerPdfAsync("reporte-exclusiva");
            Assert.True(pdfExclusiva.Success, pdfExclusiva.ErrorMessage);
            Assert.Equal("Marca Cliente A", marcaPdf!.NombreComercial);

            var pdfCompartida = await service.ObtenerPdfAsync("reporte-compartida");
            Assert.True(pdfCompartida.Success, pdfCompartida.ErrorMessage);
            Assert.Equal("Marca Licencia", marcaPdf!.NombreComercial);
        }

        [Fact]
        public async Task ReporteCompartido_PlanNoPermite_NoExponeMarcaDeClienteNiLicencia()
        {
            await SembrarEscenarioPortalAsync();
            await SembrarEnlaceReporteAsync(1, 2, "reporte-plan");

            var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == Licencia);
            licencia.IdPlan = 1;
            licencia.EsPlanGratuito = true;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            MarcaAsesor? marcaPdf = new MarcaAsesor();
            var pdfMock = new Mock<IPdfService>();
            pdfMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaPdf = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1 }));
            var service = CrearReporteCompartidoService(pdfMock.Object);

            var ver = await service.ObtenerParaVerAsync("reporte-plan");
            Assert.True(ver.Success, ver.ErrorMessage);
            Assert.Null(ver.Data!.Marca.NombreComercial);

            var pdf = await service.ObtenerPdfAsync("reporte-plan");
            Assert.True(pdf.Success, pdf.ErrorMessage);
            Assert.Null(marcaPdf);
        }

        // ============================================================
        // Cierre de campaña / PDF
        // ============================================================

        [Fact]
        public async Task CierreCampania_PdfUsaMarcaDeClienteEnCampaniaExclusivaYLicenciaEnCompartida()
        {
            await SembrarEscenarioPortalAsync();
            var service = CrearCierreService();

            var reporteExclusivo = await DbContext.ReportesCierreCampania.AsNoTracking().FirstAsync(r => r.IdCampania == 2);
            var reporteCompartido = await DbContext.ReportesCierreCampania.AsNoTracking().FirstAsync(r => r.IdCampania == 1);

            MarcaAsesor? marcaCapturada = null;
            PdfServiceMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                    It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                .Callback<ReporteCierreCampania, MarcaAsesor?>((_, marca) => marcaCapturada = marca)
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

            var pdfExclusivo = await service.GenerarPdfReporteAsync(reporteExclusivo);
            Assert.True(pdfExclusivo.Success, pdfExclusivo.ErrorMessage);
            Assert.Equal("Marca Cliente A", marcaCapturada!.NombreComercial);

            var pdfCompartido = await service.GenerarPdfReporteAsync(reporteCompartido);
            Assert.True(pdfCompartido.Success, pdfCompartido.ErrorMessage);
            Assert.Equal("Marca Licencia", marcaCapturada!.NombreComercial);

            var pdfPorIdExclusivo = await service.GenerarPdfReporteAsync(reporteExclusivo.Id);
            Assert.True(pdfPorIdExclusivo.Success, pdfPorIdExclusivo.ErrorMessage);
            Assert.Equal("Marca Cliente A", marcaCapturada!.NombreComercial);
        }
    }
}
