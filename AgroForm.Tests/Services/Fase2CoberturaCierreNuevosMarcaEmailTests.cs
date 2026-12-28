using System.Globalization;
using System.Linq.Expressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Business.Utilities;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    internal sealed class CierreRepoConQuery<T> : IGenericRepository<T> where T : class
    {
        private readonly IGenericRepository<T> _inner;
        private readonly Func<IQueryable<T>> _query;

        public CierreRepoConQuery(IGenericRepository<T> inner, Func<IQueryable<T>> query)
        {
            _inner = inner;
            _query = query;
        }

        public Task<T?> GetAsync(Expression<Func<T, bool>> filtro) => _inner.GetAsync(filtro);
        public Task<List<T>> GetAllAsync(Expression<Func<T, bool>>? filtro = null) => _inner.GetAllAsync(filtro);
        public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);
        public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);
        public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);
        public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);
        public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);
        public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);
        public IQueryable<T> Query() => _query();
        public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);
        public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
    }

    internal sealed class CierreMarcaUnitOfWork : IUnitOfWork
    {
        private readonly UnitOfWork _inner;
        private readonly Dictionary<Type, object> _overrides = new();

        public CierreMarcaUnitOfWork(AppDbContext context)
        {
            _inner = new UnitOfWork(context);
        }

        public CierreMarcaUnitOfWork ConRepositorio<T>(IGenericRepository<T> repo) where T : class
        {
            _overrides[typeof(T)] = repo;
            return this;
        }

        public DbContext Context => _inner.Context;

        public Task<int> SaveAsync() => _inner.SaveAsync();

        public IGenericRepository<T> Repository<T>() where T : class
        {
            if (_overrides.TryGetValue(typeof(T), out var repo))
                return (IGenericRepository<T>)repo;
            return _inner.Repository<T>();
        }
    }

    public class Fase2CoberturaCierreNuevosImagenDimensionValidatorTests
    {
        private static byte[] CrearPng(int ancho, int alto)
        {
            var bytes = new byte[24];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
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

        private static byte[] JpegConSegmentoPrevio()
        {
            var bytes = new byte[27];
            bytes[0] = 0xFF;
            bytes[1] = 0xD8;
            bytes[2] = 0xFF;
            bytes[3] = 0xFE;
            bytes[4] = 0x00;
            bytes[5] = 0x04;
            bytes[8] = 0xFF;
            bytes[9] = 0xC0;
            bytes[10] = 0x00;
            bytes[11] = 0x0B;
            bytes[12] = 0x08;
            bytes[13] = 0x00;
            bytes[14] = 0x20;
            bytes[15] = 0x00;
            bytes[16] = 0x40;
            bytes[17] = 0x03;
            return bytes;
        }

        private static byte[] JpegConMarcadoresRellenoSinLongitud()
        {
            var bytes = new byte[19];
            bytes[0] = 0xFF;
            bytes[1] = 0xD8;
            bytes[2] = 0xFF;
            bytes[3] = 0x00;
            bytes[4] = 0xFF;
            bytes[5] = 0xD1;
            bytes[6] = 0xFF;
            bytes[7] = 0xC0;
            bytes[8] = 0x00;
            bytes[9] = 0x0B;
            bytes[10] = 0x08;
            bytes[11] = 0x00;
            bytes[12] = 0x14;
            bytes[13] = 0x00;
            bytes[14] = 0x1E;
            return bytes;
        }

        private static byte[] WebpCabecera(int longitud, string chunk)
        {
            var bytes = new byte[longitud];
            if (longitud >= 4) System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
            if (longitud >= 12) System.Text.Encoding.ASCII.GetBytes("WEBP").CopyTo(bytes, 8);
            if (longitud >= 16 && chunk.Length == 4)
                System.Text.Encoding.ASCII.GetBytes(chunk).CopyTo(bytes, 12);
            return bytes;
        }

        [Fact]
        public void TryValidarDimensiones_JpgAliasYParametrosInvalidos()
        {
            var jpeg = JpegConSegmentoPrevio();

            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                jpeg, " IMAGE/JPG ", 2048, out var ancho, out var alto));
            Assert.Equal(64, ancho);
            Assert.Equal(32, alto);

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(null, "image/png", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(jpeg, "image/jpeg", 0, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(jpeg, "image/gif", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(jpeg, null, 2048, out _, out _));
        }

        [Fact]
        public void NormalizarMaxDimension_InvalidoUsaDefectoYExcesivoSeCapea()
        {
            Assert.Equal(512, ImagenDimensionValidator.NormalizarMaxDimension(0, 512));
            Assert.Equal(512, ImagenDimensionValidator.NormalizarMaxDimension(-10, 512));
            Assert.Equal(ImagenDimensionValidator.MaxDimensionPorDefecto, ImagenDimensionValidator.NormalizarMaxDimension(-1));
            Assert.Equal(1024, ImagenDimensionValidator.NormalizarMaxDimension(1024));
            Assert.Equal(ImagenDimensionValidator.MaxDimensionConfigurable, ImagenDimensionValidator.NormalizarMaxDimension(999999));
        }

        [Fact]
        public void Png_TruncadoFirmaInvalidaOZeroEsRechazado()
        {
            var truncado = new byte[23];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(truncado, 0);
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(truncado, "image/png", 2048, out _, out _));

            var firmaInvalida = CrearPng(10, 10);
            firmaInvalida[0] = 0x00;
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(firmaInvalida, "image/png", 2048, out _, out _));

            var ihdrInvalido = CrearPng(10, 10);
            ihdrInvalido[12] = (byte)'X';
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(ihdrInvalido, "image/png", 2048, out _, out _));

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(CrearPng(0, 10), "image/png", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(CrearPng(10, 0), "image/png", 2048, out _, out _));
        }

        [Fact]
        public void Jpeg_SegmentosPreviosYRelleno_EsValido()
        {
            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                JpegConSegmentoPrevio(), "image/jpeg", 2048, out var ancho, out var alto));
            Assert.Equal(64, ancho);
            Assert.Equal(32, alto);

            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                JpegConMarcadoresRellenoSinLongitud(), "image/jpeg", 2048, out var ancho2, out var alto2));
            Assert.Equal(30, ancho2);
            Assert.Equal(20, alto2);
        }

        [Theory]
        [InlineData((byte)0xC0)]
        [InlineData((byte)0xC1)]
        [InlineData((byte)0xC2)]
        [InlineData((byte)0xC3)]
        [InlineData((byte)0xC5)]
        [InlineData((byte)0xC6)]
        [InlineData((byte)0xC7)]
        [InlineData((byte)0xC9)]
        [InlineData((byte)0xCA)]
        [InlineData((byte)0xCB)]
        [InlineData((byte)0xCD)]
        [InlineData((byte)0xCE)]
        [InlineData((byte)0xCF)]
        public void Jpeg_TodosLosMarcadoresSof_SeAceptan(byte marcador)
        {
            var bytes = new byte[20];
            bytes[0] = 0xFF;
            bytes[1] = 0xD8;
            bytes[2] = 0xFF;
            bytes[3] = marcador;
            bytes[4] = 0x00;
            bytes[5] = 0x0B;
            bytes[6] = 0x08;
            bytes[7] = 0x00;
            bytes[8] = 0x20;
            bytes[9] = 0x00;
            bytes[10] = 0x40;

            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                bytes, "image/jpeg", 2048, out var ancho, out var alto));
            Assert.Equal(64, ancho);
            Assert.Equal(32, alto);
        }

        [Fact]
        public void Jpeg_CabecerasInvalidasYTruncadas_SonRechazadas()
        {
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0x00, 0x00, 0x00, 0x00 }, "image/jpeg", 2048, out _, out _));

            // Byte no 0xFF al comienzo de un segmento.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0x00, 0x00 }, "image/jpeg", 2048, out _, out _));

            // Relleno de 0xFF hasta el final del arreglo.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xFF }, "image/jpeg", 2048, out _, out _));

            // Marcador EOI/SOS antes de un SOF.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, "image/jpeg", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xDA }, "image/jpeg", 2048, out _, out _));

            // Sin bytes suficientes para la longitud del segmento.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xC0 }, "image/jpeg", 2048, out _, out _));

            // Longitud menor a 2 o excediendo el arreglo.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x01 }, "image/jpeg", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0xFF, 0x00, 0x00 }, "image/jpeg", 2048, out _, out _));

            // SOF con longitud menor a 7.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x06, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00 },
                "image/jpeg", 2048, out _, out _));

            // Segmento válido pero sin SOF.
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00 },
                "image/jpeg", 2048, out _, out _));
        }

        [Fact]
        public void Webp_RamasInvalidasYValidas()
        {
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(15, "VP8 "), "image/webp", 2048, out _, out _));

            var firmaInvalida = WebpCabecera(16, "VP8X");
            firmaInvalida[0] = (byte)'X';
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                firmaInvalida, "image/webp", 2048, out _, out _));

            var webpInvalido = WebpCabecera(16, "VP8X");
            webpInvalido[8] = (byte)'X';
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                webpInvalido, "image/webp", 2048, out _, out _));

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(16, "VP8X"), "image/webp", 2048, out _, out _));

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(20, "VP8 "), "image/webp", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(30, "VP8 "), "image/webp", 2048, out _, out _));

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(16, "VP8L"), "image/webp", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(25, "VP8L"), "image/webp", 2048, out _, out _));

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                WebpCabecera(30, "VP9 "), "image/webp", 2048, out _, out _));

            // VP8X válido.
            var vp8x = WebpCabecera(30, "VP8X");
            vp8x[24] = 15;
            vp8x[27] = 7;
            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                vp8x, "image/webp", 2048, out var anchoX, out var altoX));
            Assert.Equal(16, anchoX);
            Assert.Equal(8, altoX);

            // VP8 válido.
            var vp8 = WebpCabecera(30, "VP8 ");
            vp8[23] = 0x9D;
            vp8[24] = 0x01;
            vp8[25] = 0x2A;
            vp8[26] = 16;
            vp8[28] = 8;
            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                vp8, "image/webp", 2048, out var ancho8, out var alto8));
            Assert.Equal(16, ancho8);
            Assert.Equal(8, alto8);
        }
    }

    public class Fase2CoberturaCierreNuevosMarcaAsesorTests : ServiceTestBase
    {
        private const int Licencia = 1;
        private const int ClienteA = 10;
        private const int ClienteB = 11;

        private readonly IMarcaAsesorService _service;

        public Fase2CoberturaCierreNuevosMarcaAsesorTests()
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
            AddTestDataAsync(new ClienteAsesor { Id = ClienteA, IdLicencia = Licencia, Nombre = "Cliente A", Activo = true }).GetAwaiter().GetResult();
            AddTestDataAsync(new ClienteAsesor { Id = ClienteB, IdLicencia = Licencia, Nombre = "Cliente B", Activo = true }).GetAwaiter().GetResult();

            _service = GetService<IMarcaAsesorService>();
        }

        [Fact]
        public async Task EliminarLogoAsync_ClienteSinFilaPreviaYLicenciaSinMarca_DevuelveDtoVacioSinCrearFilas()
        {
            var cliente = await _service.EliminarLogoAsync(ClienteB);

            Assert.True(cliente.Success, cliente.ErrorMessage);
            Assert.Equal(ClienteB, cliente.Data!.IdClienteAsesor);
            Assert.Equal(string.Empty, cliente.Data.NombreComercial);
            Assert.False(cliente.Data.TieneLogo);

            var licencia = await _service.EliminarLogoAsync();

            Assert.True(licencia.Success, licencia.ErrorMessage);
            Assert.Equal(string.Empty, licencia.Data!.NombreComercial);
            Assert.False(licencia.Data.TieneLogo);

            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
            Assert.Equal(0, await DbContext.MarcasClienteAsesor.CountAsync());
        }

        [Fact]
        public async Task MarcaAsesorResolucion_IdsInvalidosYUnitOfWorkNulo_DevuelveNull()
        {
            var uow = new UnitOfWork(DbContext);

            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, 0, 1));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, -1, 1));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 0));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, -1));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 1, 0));
            Assert.Null(await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(uow, Licencia, 1, -5));

            Assert.Null(await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(null!, new Licencia(), null));
            var marcaPublica = MarcaAsesorResolucion.MapearMarcaPublica(new MarcaAsesor
            {
                IdLicencia = Licencia,
                NombreComercial = "Asesor",
                LogoContenido = new byte[] { 1, 2, 3 }
            });
            Assert.Null(marcaPublica.LogoDataUri);
        }
    }

    public class Fase2CoberturaCierreNuevosEmailMarcaTests
    {
        private const string LogoPngDataUri =
            "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

        private static IConfiguration CrearConfig(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        private static MarcaEmailDto MarcaValida() => new()
        {
            NombreComercial = "Agro Norter",
            EmailContacto = "asesor@agronorter.test",
            TelefonoContacto = "+54 11 5555 0000",
            ColorPrimario = "#0d6efd",
            ColorSecundario = "#20c997",
            TextoPie = "Asesoría agronómica independiente",
            LogoDataUri = LogoPngDataUri
        };

        private static Mock<IEmailAuditoriaService> CrearAuditoria(out Func<EmailEnviado?> capturado)
        {
            EmailEnviado? ultimo = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => ultimo = e)
                .Returns(Task.CompletedTask);
            capturado = () => ultimo;
            return auditoria;
        }

        [Fact]
        public void EmailMarcaHelper_SanitizarDisplayNameYTexto_RespetanLimitesYVacios()
        {
            Assert.Equal(string.Empty, EmailMarcaHelper.SanitizarDisplayName(null));
            Assert.Equal(string.Empty, EmailMarcaHelper.SanitizarDisplayName("   "));

            var largo = EmailMarcaHelper.SanitizarDisplayName(new string('a', 200));
            Assert.Equal(EmailMarcaHelper.MaxNombre, largo.Length);
            Assert.All(largo, c => Assert.Equal('a', c));

            Assert.Equal("abc def", EmailMarcaHelper.SanitizarTexto("  abc   def  ", 0));
            Assert.Equal(10, EmailMarcaHelper.SanitizarTexto(new string('x', 50), 10).Length);
            Assert.Equal(string.Empty, EmailMarcaHelper.SanitizarTexto(null, 10));
        }

        [Fact]
        public void EmailMarcaHelper_SanitizarLogoDataUri_RechazaLargoEInvalido()
        {
            var largo = "data:image/png;base64," + new string('A', EmailMarcaHelper.MaxLogoDataUri);
            Assert.Null(EmailMarcaHelper.SanitizarLogoDataUri(largo));
            Assert.Null(EmailMarcaHelper.SanitizarLogoDataUri("javascript:alert(1)"));
            Assert.Equal(LogoPngDataUri, EmailMarcaHelper.SanitizarLogoDataUri(LogoPngDataUri));
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_ConMarcaValida_UsaRemitenteYHtmlDeMarca()
        {
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc", 24,
                null, MarcaValida());

            var mail = capturado();
            Assert.NotNull(mail);
            Assert.Equal("Agro Norter vía RindeCampo", mail!.Emisor);
            Assert.Contains("Agro Norter", mail.CuerpoHtml);
            Assert.Contains("vía RindeCampo", mail.CuerpoHtml);
            Assert.Contains(LogoPngDataUri, mail.CuerpoHtml);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_MarcaConNombreSoloComillas_CaeARemitenteConfigurado()
        {
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "Mi Campo"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Asunto", "Mensaje", "Licencia:1",
                new MarcaEmailDto { NombreComercial = "\"\"" });

            var mail = capturado();
            Assert.NotNull(mail);
            Assert.Equal("Mi Campo", mail!.Emisor);
        }

        [Fact]
        public void EmailService_PlantillasConMarca_MarcaInvalida_CaeAPlantillaBase()
        {
            var invalida = new MarcaEmailDto { NombreComercial = "   ", ColorPrimario = "red" };

            Assert.Equal(
                EmailService.ActivacionCuentaBody("Juan", "https://x", "https://x/logo.png", 24),
                EmailService.ActivacionCuentaBodyConMarca(
                    "Juan", "https://x", "https://x/logo.png", 24, invalida));

            Assert.Equal(
                EmailService.AvisoSuscripcionBody("Admin", "Asunto", "Mensaje", "https://x/logo.png"),
                EmailService.AvisoSuscripcionBodyConMarca(
                    "Admin", "Asunto", "Mensaje", "https://x/logo.png", invalida));

            Assert.Equal(
                EmailService.LayoutEmail("<p>Hola</p>", "https://x/logo.png"),
                EmailService.LayoutEmailConMarca("<p>Hola</p>", invalida, "https://x/logo.png"));
        }
    }

    public class Fase2CoberturaCierreNuevosAlertasSuscripcionTests : ServiceTestBase
    {
        private const int PlanConMarcaId = 40;
        private const int PlanSinMarcaId = 41;
        private static readonly DateTime AhoraEvaluacion = new(2026, 7, 10, 7, 0, 0);

        private async Task SembrarPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = PlanConMarcaId,
                Codigo = PlanLicencia.CodigoAsesorEmpresa,
                Nombre = "Asesor/Empresa",
                PermiteMarcaAsesor = true,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = PlanSinMarcaId,
                Codigo = PlanLicencia.CodigoGratuito,
                Nombre = "Gratuito",
                PermiteMarcaAsesor = false,
                Activo = true
            });
        }

        private static Mock<IEmailService> CrearEmailMockCapturandoMarca(out Func<MarcaEmailDto?> capturada)
        {
            MarcaEmailDto? ultima = null;
            var email = new Mock<IEmailService>();
            email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) => ultima = marca)
                .Returns(Task.CompletedTask);
            capturada = () => ultima;
            return email;
        }

        private async Task<AlertasService> CrearAlertasConReglaEmailAsync(
            Mock<IEmailService> email,
            IUnitOfWork? unitOfWork = null)
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = PlanConMarcaId,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campo Norte",
                Latitud = -34.6,
                Longitud = -58.4
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Uno",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "email",
                IdUsuarioCreador = 1,
                Activa = true,
                Descripcion = "Regla helada"
            });

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily
                    {
                        Time = new List<string> { AhoraEvaluacion.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                        Temperature2mMin = new List<double> { -1.0 }
                    }
                });

            return new AlertasService(
                unitOfWork ?? new UnitOfWork(DbContext),
                NullLogger<ServiceBase<ReglaAlerta>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                openMeteo.Object,
                email.Object,
                null,
                null,
                new ConfigurationBuilder().Build());
        }

        private CierreMarcaUnitOfWork CrearUowConLicencia(Func<IGenericRepository<Licencia>, int, IQueryable<Licencia>> query)
        {
            var real = new UnitOfWork(DbContext);
            var repoReal = real.Repository<Licencia>();
            var llamadas = 0;
            var repo = new CierreRepoConQuery<Licencia>(repoReal, () =>
            {
                llamadas++;
                return query(repoReal, llamadas);
            });
            return new CierreMarcaUnitOfWork(DbContext).ConRepositorio(repo);
        }

        [Fact]
        public async Task AlertasService_LicenciaInexistenteEnResolverMarca_CaeANullYEnviaEmailSinMarca()
        {
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);
            var uow = CrearUowConLicencia((repo, llamadas) =>
                llamadas >= 2 ? repo.Query().AsNoTracking().Where(_ => false) : repo.Query());
            var servicio = await CrearAlertasConReglaEmailAsync(email, uow);

            var result = await servicio.EvaluarLicenciaAsync(1, AhoraEvaluacion);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            Assert.Null(marcaCapturada());
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin Uno", "Alerta de helada",
                It.Is<string>(m => m.Contains("Helada prevista")),
                It.Is<string>(r => r.StartsWith("Alerta:1:regla:1:helada:")),
                null), Times.Once);
        }

        [Fact]
        public async Task AlertasService_ErrorEnResolverMarca_CaeANullYEnviaEmailSinMarca()
        {
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);
            var uow = CrearUowConLicencia((repo, llamadas) =>
            {
                if (llamadas >= 2)
                    throw new InvalidOperationException("fallo licencia");
                return repo.Query();
            });
            var servicio = await CrearAlertasConReglaEmailAsync(email, uow);

            var result = await servicio.EvaluarLicenciaAsync(1, AhoraEvaluacion);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            Assert.Null(marcaCapturada());
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin Uno", "Alerta de helada",
                It.IsAny<string>(), It.IsAny<string>(), null), Times.Once);
        }

        [Fact]
        public async Task AlertasService_CancelacionEnResolverMarca_PropagaCancelacion()
        {
            var email = CrearEmailMockCapturandoMarca(out _);
            using var cts = new CancellationTokenSource();
            var uow = CrearUowConLicencia((repo, llamadas) =>
            {
                if (llamadas >= 2)
                {
                    cts.Cancel();
                    throw new OperationCanceledException(cts.Token);
                }
                return repo.Query();
            });
            var servicio = await CrearAlertasConReglaEmailAsync(email, uow);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => servicio.EvaluarLicenciaAsync(1, AhoraEvaluacion, cts.Token));

            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()), Times.Never);
        }

        [Fact]
        public async Task SuscripcionAvisos_EnviarEmailsAsync_LicenciaInexistente_CaeANull()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 12,
                IdLicencia = 999,
                Nombre = "Admin 999",
                Email = "admin999@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);

            using (TenantAccessor.BeginSystemScope("test aviso suscripcion"))
            {
                await SuscripcionAvisos.EnviarEmailsAsync(
                    email.Object,
                    new UnitOfWork(DbContext),
                    NullLogger.Instance,
                    999,
                    "Asunto",
                    "Mensaje");
            }

            Assert.Null(marcaCapturada());
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin999@test.local", "Admin 999", "Asunto", "Mensaje", "Licencia:999", null), Times.Once);
        }

        [Fact]
        public async Task SuscripcionAvisos_EnviarEmailsAsync_ErrorEnResolverMarca_CaeANullYEnvia()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 13,
                IdLicencia = 1,
                Nombre = "Admin 13",
                Email = "admin13@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);
            var real = new UnitOfWork(DbContext);
            var repoFallador = new CierreRepoConQuery<Licencia>(
                real.Repository<Licencia>(), () => throw new InvalidOperationException("fallo licencia"));
            var uow = new CierreMarcaUnitOfWork(DbContext).ConRepositorio(repoFallador);

            using (TenantAccessor.BeginSystemScope("test aviso suscripcion error"))
            {
                await SuscripcionAvisos.EnviarEmailsAsync(
                    email.Object, uow, NullLogger.Instance, 1, "Asunto", "Mensaje");
            }

            Assert.Null(marcaCapturada());
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin13@test.local", "Admin 13", "Asunto", "Mensaje", "Licencia:1", null), Times.Once);
        }

        [Fact]
        public async Task SuscripcionAvisos_EnviarEmailsAsync_Cancelacion_NoEnviaEmail()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 14,
                IdLicencia = 1,
                Nombre = "Admin 14",
                Email = "admin14@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            var email = CrearEmailMockCapturandoMarca(out _);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var real = new UnitOfWork(DbContext);
            var repoCancelado = new CierreRepoConQuery<Licencia>(
                real.Repository<Licencia>(), () => throw new OperationCanceledException(cts.Token));
            var uow = new CierreMarcaUnitOfWork(DbContext).ConRepositorio(repoCancelado);

            using (TenantAccessor.BeginSystemScope("test aviso suscripcion cancelado"))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    SuscripcionAvisos.EnviarEmailsAsync(
                        email.Object, uow, NullLogger.Instance, 1, "Asunto", "Mensaje", cts.Token));
            }

            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()), Times.Never);
        }

        [Fact]
        public async Task SuscripcionAvisos_EnviarEmailsAsync_CancelacionDuranteEnvio_AbortaYNoEnviaAlSegundoAdmin()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 21,
                IdLicencia = 1,
                Nombre = "Admin 21",
                Email = "admin21@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 22,
                IdLicencia = 1,
                Nombre = "Admin 22",
                Email = "admin22@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            using var cts = new CancellationTokenSource();
            var enviados = new List<string>();
            var email = new Mock<IEmailService>();
            email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>((destinatario, _, _, _, _, _) =>
                {
                    enviados.Add(destinatario);
                    cts.Cancel();
                })
                .ThrowsAsync(new OperationCanceledException());

            using (TenantAccessor.BeginSystemScope("test aviso suscripcion cancelacion loop"))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    SuscripcionAvisos.EnviarEmailsAsync(
                        email.Object, new UnitOfWork(DbContext), NullLogger.Instance, 1, "Asunto", "Mensaje", cts.Token));
            }

            Assert.Single(enviados);
            Assert.Contains(enviados[0], new[] { "admin21@test.local", "admin22@test.local" });
        }
    }
}
