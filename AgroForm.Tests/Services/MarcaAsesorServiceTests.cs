using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class MarcaAsesorServiceTests : ServiceTestBase
    {
        private readonly IMarcaAsesorService _service;

        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private static readonly byte[] JpegValido =
        {
            0xFF, 0xD8, // SOI
            0xFF, 0xC0, 0x00, 0x0B, 0x08, // SOF0, longitud, precisión
            0x00, 0x01, // alto = 1
            0x00, 0x01, // ancho = 1
            0x01, 0x01, 0x11, 0x00 // componentes mínimos
        };
        private static readonly byte[] WebpValido = CrearWebp(1, 1);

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

        public MarcaAsesorServiceTests()
        {
            // La licencia 1 existe por defecto como plan pago; los tests del
            // plan gratuito actualizan EsPlanGratuito con SembrarLicenciaAsync.
            AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = false
            }).GetAwaiter().GetResult();
            _service = GetService<IMarcaAsesorService>();
        }

        private static MarcaAsesor CrearMarca(int idLicencia = 1, string nombre = "Agro Asesorías") => new()
        {
            IdLicencia = idLicencia,
            NombreComercial = nombre,
            EmailContacto = "asesor@test.local",
            TelefonoContacto = "+54 11 5555-1234",
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        // ============================================================
        // Obtener / guardar marca
        // ============================================================

        [Fact]
        public async Task ObtenerMarcaAsync_SinMarca_DevuelveDtoVacio()
        {
            var result = await _service.ObtenerMarcaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(string.Empty, result.Data.NombreComercial);
            Assert.Null(result.Data.EmailContacto);
            Assert.Null(result.Data.TelefonoContacto);
            Assert.False(result.Data.TieneLogo);
            Assert.Null(result.Data.LogoVersion);
        }

        [Fact]
        public async Task ObtenerMarcaAsync_DevuelveSoloLaMarcaDeLaLicenciaActual()
        {
            await AddTestDataAsync(CrearMarca(1, "Asesor Licencia 1"));
            await AddTestDataAsync(CrearMarca(2, "Asesor Licencia 2"));

            var result = await _service.ObtenerMarcaAsync();

            Assert.True(result.Success);
            Assert.Equal("Asesor Licencia 1", result.Data!.NombreComercial);

            TenantAccessor.Default = new AgroForm.Model.Tenancy.TenantScope(2, 2, 2, "otro", esSuperAdmin: false);
            var resultLicencia2 = await _service.ObtenerMarcaAsync();
            Assert.True(resultLicencia2.Success);
            Assert.Equal("Asesor Licencia 2", resultLicencia2.Data!.NombreComercial);
        }

        [Fact]
        public async Task ObtenerMarcaAsync_SinScopeActivo_NoDevuelveFilas()
        {
            await AddTestDataAsync(CrearMarca(1));

            TenantAccessor.Default = null;
            DbContext.ChangeTracker.Clear();

            var result = await _service.ObtenerMarcaAsync();

            Assert.True(result.Success);
            Assert.False(result.Data!.TieneLogo);
            Assert.Equal(string.Empty, result.Data.NombreComercial);
        }

        [Fact]
        public async Task GuardarAsync_CreaMarcaConLicenciaYAuditoriaDelServidor()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "  Agro Asesorías  ",
                EmailContacto = "  contacto@asesor.com  ",
                TelefonoContacto = "  +54 11 5555-1234  "
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Agro Asesorías", result.Data!.NombreComercial);
            Assert.Equal("contacto@asesor.com", result.Data.EmailContacto);
            Assert.Equal("+54 11 5555-1234", result.Data.TelefonoContacto);
            Assert.False(result.Data.TieneLogo);

            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal(1, entidad.IdLicencia);
            Assert.Equal("testuser", entidad.RegistrationUser);
            Assert.NotNull(entidad.RegistrationDate);
        }

        [Fact]
        public async Task GuardarAsync_ActualizaMarcaExistenteYNoDuplica()
        {
            await AddTestDataAsync(CrearMarca(1, "Marca vieja"));

            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Marca nueva",
                EmailContacto = null,
                TelefonoContacto = ""
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Marca nueva", result.Data!.NombreComercial);
            Assert.Null(result.Data.EmailContacto);
            Assert.Null(result.Data.TelefonoContacto);

            var marcas = await DbContext.MarcasAsesor.AsNoTracking().ToListAsync();
            Assert.Single(marcas);
            Assert.Equal("Marca nueva", marcas[0].NombreComercial);
        }

        [Fact]
        public async Task GuardarAsync_NoAfectaLaMarcaDeOtraLicencia()
        {
            await AddTestDataAsync(CrearMarca(2, "Marca ajena"));

            var result = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Marca propia" });

            Assert.True(result.Success);
            var propia = await DbContext.MarcasAsesor.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.IdLicencia == 1);
            Assert.Equal("Marca propia", propia.NombreComercial);
            var ajena = await DbContext.MarcasAsesor.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.IdLicencia == 2);
            Assert.Equal("Marca ajena", ajena.NombreComercial);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task GuardarAsync_SinNombreComercial_DevuelveError(string? nombre)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = nombre! });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("nombre comercial", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarAsync_ConDtoNulo_DevuelveError()
        {
            var result = await _service.GuardarAsync(null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GuardarAsync_ConNombreDemasiadoLargo_DevuelveError()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = new string('a', MarcaAsesorService.MaxNombreComercial + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("superar", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("sin-arroba")]
        [InlineData("con espacio@test.com")]
        [InlineData("Nombre <a@b.com>")]
        public async Task GuardarAsync_ConEmailInvalido_DevuelveError(string email)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                EmailContacto = email
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("email", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarAsync_ConEmailDemasiadoLargo_DevuelveError()
        {
            var email = new string('a', 251) + "@b.com";
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                EmailContacto = email
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GuardarAsync_ConTelefonoDemasiadoLargo_DevuelveError()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TelefonoContacto = new string('9', MarcaAsesorService.MaxTelefonoContacto + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("teléfono", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarAsync_ConTelefonoConCaracteresDeControl_DevuelveError()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TelefonoContacto = "123\n456"
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Logo: formatos, validaciones y persistencia
        // ============================================================

        [Fact]
        public async Task GuardarLogoAsync_PngValido_CreaMarcaYGuardaLogo()
        {
            var result = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.TieneLogo);
            Assert.False(string.IsNullOrWhiteSpace(result.Data.LogoVersion));

            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal(1, entidad.IdLicencia);
            Assert.Equal(PngValido, entidad.LogoContenido);
            Assert.Equal("image/png", entidad.LogoContentType);
            Assert.Equal(64, entidad.LogoVersion!.Length);
        }

        [Fact]
        public async Task GuardarLogoAsync_JpegConAliasJpgYWebp_GuardanContentTypeCanonico()
        {
            var jpeg = await _service.GuardarLogoAsync(JpegValido, "image/jpg", "logo.JPEG");
            Assert.True(jpeg.Success, jpeg.ErrorMessage);
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("image/jpeg", entidad.LogoContentType);

            var webp = await _service.GuardarLogoAsync(WebpValido, "image/webp; charset=binary", "logo.webp");
            Assert.True(webp.Success, webp.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("image/webp", entidad.LogoContentType);
            Assert.Equal(WebpValido, entidad.LogoContenido);
        }

        [Fact]
        public async Task GuardarLogoAsync_ReemplazaLogoExistenteYActualizaVersion()
        {
            var primero = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");
            var segundo = await _service.GuardarLogoAsync(JpegValido, "image/jpeg", "logo.jpg");

            Assert.True(primero.Success);
            Assert.True(segundo.Success, segundo.ErrorMessage);
            Assert.NotEqual(primero.Data!.LogoVersion, segundo.Data!.LogoVersion);

            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("image/jpeg", entidad.LogoContentType);
            Assert.Equal(JpegValido, entidad.LogoContenido);
        }

        [Fact]
        public async Task GuardarLogoAsync_ConBytesVaciosONulos_DevuelveError()
        {
            var nulo = await _service.GuardarLogoAsync(null, "image/png", "logo.png");
            var vacio = await _service.GuardarLogoAsync(Array.Empty<byte>(), "image/png", "logo.png");

            Assert.False(nulo.Success);
            Assert.Equal("VALIDATION_ERROR", nulo.ErrorCode);
            Assert.False(vacio.Success);
            Assert.Equal("VALIDATION_ERROR", vacio.ErrorCode);
        }

        [Fact]
        public async Task GuardarLogoAsync_ConTamanoExcedido_DevuelveError()
        {
            var grande = new byte[MarcaAsesorService.TamanoMaximoLogoBytes + 1];
            Array.Copy(PngValido, grande, PngValido.Length);

            var result = await _service.GuardarLogoAsync(grande, "image/png", "logo.png");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("KB", result.ErrorMessage);
        }

        [Fact]
        public async Task GuardarLogoAsync_ConMagicBytesInvalidos_DevuelveError()
        {
            var result = await _service.GuardarLogoAsync(new byte[] { 1, 2, 3, 4, 5 }, "image/png", "logo.png");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("PNG, JPG o WebP", result.ErrorMessage);
        }

        [Theory]
        [InlineData("logo.gif")]
        [InlineData("logo")]
        public async Task GuardarLogoAsync_ConExtensionInvalida_DevuelveError(string nombre)
        {
            var result = await _service.GuardarLogoAsync(PngValido, "image/png", nombre);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("extensión", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarLogoAsync_ConExtensionNula_DevuelveError()
        {
            var result = await _service.GuardarLogoAsync(PngValido, "image/png", null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData("image/jpeg")]
        [InlineData("text/html")]
        [InlineData("")]
        public async Task GuardarLogoAsync_ConContentTypeQueNoCoincide_DevuelveError(string contentType)
        {
            var result = await _service.GuardarLogoAsync(PngValido, contentType, "logo.png");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("tipo de archivo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarLogoAsync_ConContentTypeNulo_DevuelveError()
        {
            var result = await _service.GuardarLogoAsync(PngValido, null, "logo.png");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public void TryDetectarFormatoImagen_CubreFormatosYRechazos()
        {
            Assert.False(MarcaAsesorService.TryDetectarFormatoImagen(null, out var tipoNulo, out var extNulo));
            Assert.Equal(string.Empty, tipoNulo);
            Assert.Empty(extNulo);

            Assert.False(MarcaAsesorService.TryDetectarFormatoImagen(new byte[] { 1, 2 }, out _, out _));
            Assert.False(MarcaAsesorService.TryDetectarFormatoImagen(new byte[] { 1, 2, 3, 4 }, out _, out _));
            Assert.False(MarcaAsesorService.TryDetectarFormatoImagen(new byte[8], out _, out _));
            Assert.False(MarcaAsesorService.TryDetectarFormatoImagen(Encoding.ASCII.GetBytes("RIFF1234XXXX"), out _, out _));

            Assert.True(MarcaAsesorService.TryDetectarFormatoImagen(PngValido, out var tipoPng, out var extPng));
            Assert.Equal("image/png", tipoPng);
            Assert.Equal(new[] { ".png" }, extPng);

            Assert.True(MarcaAsesorService.TryDetectarFormatoImagen(JpegValido, out var tipoJpeg, out var extJpeg));
            Assert.Equal("image/jpeg", tipoJpeg);
            Assert.Equal(new[] { ".jpg", ".jpeg" }, extJpeg);

            Assert.True(MarcaAsesorService.TryDetectarFormatoImagen(WebpValido, out var tipoWebp, out var extWebp));
            Assert.Equal("image/webp", tipoWebp);
            Assert.Equal(new[] { ".webp" }, extWebp);
        }

        // ============================================================
        // Eliminar / obtener logo
        // ============================================================

        [Fact]
        public async Task EliminarLogoAsync_ConLogo_LimpiaElLogo()
        {
            await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");

            var result = await _service.EliminarLogoAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.TieneLogo);
            Assert.Null(result.Data.LogoVersion);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Null(entidad.LogoContenido);
            Assert.Null(entidad.LogoContentType);
            Assert.Null(entidad.LogoVersion);
        }

        [Fact]
        public async Task EliminarLogoAsync_SinMarca_DevuelveDtoVacio()
        {
            var result = await _service.EliminarLogoAsync();

            Assert.True(result.Success);
            Assert.False(result.Data!.TieneLogo);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Fact]
        public async Task EliminarLogoAsync_MarcaSinLogo_DevuelveMarcaSinLogo()
        {
            await AddTestDataAsync(CrearMarca(1, "Asesor"));

            var result = await _service.EliminarLogoAsync();

            Assert.True(result.Success);
            Assert.Equal("Asesor", result.Data!.NombreComercial);
            Assert.False(result.Data.TieneLogo);
        }

        [Fact]
        public async Task ObtenerLogoAsync_ConLogoValido_DevuelveBytesYContentTypeCanonico()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = PngValido,
                LogoContentType = "text/html"
            });

            var result = await _service.ObtenerLogoAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(PngValido, result.Data!.Contenido);
            Assert.Equal("image/png", result.Data.ContentType);
        }

        [Fact]
        public async Task ObtenerLogoAsync_SinMarca_DevuelveNotFound()
        {
            var result = await _service.ObtenerLogoAsync();

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerLogoAsync_MarcaSinLogo_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearMarca(1));

            var result = await _service.ObtenerLogoAsync();

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerLogoAsync_ConBytesInvalidos_DevuelveNotFound()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = new byte[] { 1, 2, 3, 4 },
                LogoContentType = "image/png"
            });

            var result = await _service.ObtenerLogoAsync();

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        // ============================================================
        // Plan gratuito
        // ============================================================

        private async Task SembrarLicenciaAsync(bool esPlanGratuito)
        {
            var existente = await DbContext.Licencias.FirstOrDefaultAsync(l => l.Id == 1);
            if (existente == null)
            {
                await AddTestDataAsync(new Licencia
                {
                    Id = 1,
                    RazonSocial = "Licencia test",
                    Activo = true,
                    EsPlanGratuito = esPlanGratuito
                });
                return;
            }

            existente.EsPlanGratuito = esPlanGratuito;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task ObtenerMarcaAsync_PlanGratuito_DevuelveMarcaVaciaAunqueExistaFila()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await AddTestDataAsync(CrearMarca(1, "Marca configurada"));

            var result = await _service.ObtenerMarcaAsync();

            Assert.True(result.Success);
            Assert.Equal(string.Empty, result.Data!.NombreComercial);
            Assert.False(result.Data.TieneLogo);
        }

        [Fact]
        public async Task GuardarAsync_PlanGratuito_DevuelvePlanLimitYNoPersiste()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);

            var result = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Asesor" });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("plan", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Fact]
        public async Task GuardarLogoAsync_PlanGratuito_DevuelvePlanLimitYNoPersiste()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);

            var result = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Fact]
        public async Task EliminarLogoAsync_PlanGratuito_DevuelvePlanLimitYNoModifica()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            });

            var result = await _service.EliminarLogoAsync();

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var marca = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.NotNull(marca.LogoContenido);
        }

        [Fact]
        public async Task ObtenerLogoAsync_PlanGratuito_DevuelveNotFoundAunqueExistaLogo()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await AddTestDataAsync(new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            });

            var result = await _service.ObtenerLogoAsync();

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task PlanNoGratuito_PermiteLeerYGuardarMarca()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(CrearMarca(1, "Marca paga"));

            var obtener = await _service.ObtenerMarcaAsync();
            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Marca paga actualizada" });

            Assert.True(obtener.Success);
            Assert.Equal("Marca paga", obtener.Data!.NombreComercial);
            Assert.True(guardar.Success, guardar.ErrorMessage);
            Assert.Equal("Marca paga actualizada", guardar.Data!.NombreComercial);
        }

        [Fact]
        public async Task ObtenerMarcaAsync_SinIdLicenciaEnContexto_NoBloqueaPorPlan()
        {
            var user = new Moq.Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            user.SetupGet(u => u.IdCampaña).Returns(1);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            user.SetupGet(u => u.UserName).Returns("testuser");
            var service = new MarcaAsesorService(
                GetService<IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                user.Object);

            var result = await service.ObtenerMarcaAsync();

            Assert.True(result.Success);
            Assert.Equal(string.Empty, result.Data!.NombreComercial);
        }

        [Fact]
        public async Task LicenciaInexistente_FallaCerradoComoPlanGratuito()
        {
            DbContext.Licencias.RemoveRange(DbContext.Licencias);
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var obtener = await _service.ObtenerMarcaAsync();
            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Asesor" });

            Assert.True(obtener.Success);
            Assert.Equal(string.Empty, obtener.Data!.NombreComercial);
            Assert.False(guardar.Success);
            Assert.Equal("PLAN_LIMIT", guardar.ErrorCode);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        // ============================================================
        // Errores de base de datos
        // ============================================================

        [Fact]
        public async Task Metodos_CuandoFallaLaBase_DevuelvenErrorControlado()
        {
            DbContext.Dispose();

            var obtener = await _service.ObtenerMarcaAsync();
            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Asesor" });
            var guardarLogo = await _service.GuardarLogoAsync(PngValido, "image/png", "logo.png");
            var eliminarLogo = await _service.EliminarLogoAsync();
            var obtenerLogo = await _service.ObtenerLogoAsync();

            Assert.False(obtener.Success);
            Assert.Equal("DATABASE_ERROR", obtener.ErrorCode);
            Assert.False(guardar.Success);
            Assert.Equal("DATABASE_ERROR", guardar.ErrorCode);
            Assert.False(guardarLogo.Success);
            Assert.Equal("DATABASE_ERROR", guardarLogo.ErrorCode);
            Assert.False(eliminarLogo.Success);
            Assert.Equal("DATABASE_ERROR", eliminarLogo.ErrorCode);
            Assert.False(obtenerLogo.Success);
            Assert.Equal("DATABASE_ERROR", obtenerLogo.ErrorCode);
        }
    }
}
