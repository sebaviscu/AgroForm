using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class AdjuntoOperacionServiceTests : ServiceTestBase
    {
        private static byte[] JpegBytes(int extraBytes = 0, int width = 16, int height = 16)
        {
            var baseBytes = new byte[]
            {
                0xFF, 0xD8,
                0xFF, 0xC0, 0x00, 0x11, 0x08,
                (byte)(height >> 8), (byte)(height & 0xFF),
                (byte)(width >> 8), (byte)(width & 0xFF),
                0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
                0xFF, 0xD9
            };

            if (extraBytes <= 0)
                return baseBytes;

            var bytes = new byte[baseBytes.Length + extraBytes];
            Buffer.BlockCopy(baseBytes, 0, bytes, 0, baseBytes.Length);
            return bytes;
        }

        private static byte[] BytesLiteral(params byte[] bytes) => bytes;

        private AdjuntoOperacionService CrearServicio(
            IConfiguration? configuration = null,
            IUserContext? userContext = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new AdjuntoOperacionService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                Mock.Of<ILogger<AdjuntoOperacionService>>(),
                userContext ?? GetService<IUserContext>(),
                configuration);
        }

        private async Task SembrarOperacionesAsync()
        {
            await AddTestDataAsync(new Siembra
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 11,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 12,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 13,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 14,
                IdLicencia = 1,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime())
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 20,
                IdLicencia = 2,
                IdCampania = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 21,
                IdLicencia = 1,
                IdCampania = 2,
                Fecha = TimeHelper.GetArgentinaTime()
            });
        }

        [Theory]
        [InlineData(TiposAdjuntoOperacion.Siembra, 10)]
        [InlineData(TiposAdjuntoOperacion.Pulverizacion, 11)]
        [InlineData(TiposAdjuntoOperacion.Fertilizacion, 12)]
        [InlineData(TiposAdjuntoOperacion.Cosecha, 13)]
        [InlineData(TiposAdjuntoOperacion.Gasto, 14)]
        public async Task SubirAsync_TodosLosTiposValidos_CreaAdjunto(string tipo, int idEntidad)
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();

            var result = await servicio.SubirAsync(
                tipo.ToUpperInvariant(), idEntidad, "foto.jpg", "IMAGE/JPEG; charset=utf-8",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal(tipo, result.Data.TipoEntidad);
            Assert.Equal(idEntidad, result.Data.IdEntidad);
            Assert.Equal("foto.jpg", result.Data.NombreArchivo);
            Assert.Equal(AdjuntoOperacionService.ContentTypeJpeg, result.Data.ContentType);
            Assert.Equal(bytes.Length, result.Data.TamanoBytes);

            var guardado = await DbContext.AdjuntosOperacion.SingleAsync();
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal(1, guardado.RegistrationDate.HasValue ? 1 : 0);
            Assert.Equal(TestUserAuth.UserName, guardado.RegistrationUser);
            Assert.Equal(bytes, guardado.Contenido);
        }

        [Fact]
        public async Task SubirAsync_MismaOperacionDosVeces_ReemplazaMismoRegistro()
        {
            await SembrarOperacionesAsync();
            var servicio = CrearServicio();
            var primero = JpegBytes(8);
            var segundo = JpegBytes(12);

            var inicial = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "uno.jpg", "image/jpeg",
                new MemoryStream(primero), primero.Length);
            var reemplazo = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "dos.jpg", "image/jpeg",
                new MemoryStream(segundo), segundo.Length);

            Assert.True(inicial.Success);
            Assert.True(reemplazo.Success, reemplazo.ErrorMessage);
            Assert.Equal(inicial.Data!.Id, reemplazo.Data!.Id);
            Assert.Equal("dos.jpg", reemplazo.Data.NombreArchivo);
            Assert.Equal(segundo.Length, reemplazo.Data.TamanoBytes);
            Assert.Equal(1, await DbContext.AdjuntosOperacion.CountAsync());
            var guardado = await DbContext.AdjuntosOperacion.SingleAsync();
            Assert.Equal(segundo, guardado.Contenido);
            Assert.Equal("dos.jpg", guardado.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_ConAdjuntoDeOtraLicencia_CreaUnoPropioSinTocarElAjeno()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 99,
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
            var bytes = JpegBytes();
            var servicio = CrearServicio();

            var result = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "propia.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotEqual(99, result.Data!.Id);
            using (TenantAccessor.BeginSystemScope("verificar aislamiento de adjuntos"))
            {
                var todos = await DbContext.AdjuntosOperacion.ToListAsync();
                Assert.Equal(2, todos.Count);
                var ajena = todos.Single(a => a.Id == 99);
                Assert.Equal("ajena.jpg", ajena.NombreArchivo);
                Assert.Equal(2, ajena.IdLicencia);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("riego")]
        public async Task SubirAsync_TipoInvalido_DevuelveValidationError(string? tipo)
        {
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                tipo!, 10, "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("tipo de operación", result.ErrorMessage);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task SubirAsync_IdEntidadInvalido_DevuelveValidationError(int idEntidad)
        {
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, idEntidad, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task SubirAsync_TamanoNoPositivo_DevuelveValidationError(long tamanoBytes)
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(JpegBytes()), tamanoBytes);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("vacío", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_TamanoExcedido_DevuelveValidationErrorConLimite()
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(JpegBytes()), AdjuntoOperacionService.LimiteBytesPorDefecto + 1);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("300 KB", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_LimiteConfiguradoSeRespetaYSeInformaEnBytes()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Adjuntos:MaxBytesPorOperacion"] = "10"
                })
                .Build();
            var bytes = JpegBytes(12);
            var result = await CrearServicio(configuration).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("10 bytes", result.ErrorMessage);
        }

        [Theory]
        [InlineData("invalido")]
        [InlineData("-1")]
        [InlineData("0")]
        public async Task SubirAsync_LimiteConfiguradoInvalido_UsaDefault(string configurado)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Adjuntos:MaxBytesPorOperacion"] = configurado
                })
                .Build();
            var bytes = JpegBytes();
            var servicio = CrearServicio(configuration);
            await SembrarOperacionesAsync();

            var aceptado = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);
            var excedido = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), AdjuntoOperacionService.LimiteBytesPorDefecto + 1);

            Assert.True(aceptado.Success, aceptado.ErrorMessage);
            Assert.False(excedido.Success);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("image/png")]
        [InlineData("application/octet-stream")]
        public async Task SubirAsync_ContentTypeNoJpeg_DevuelveValidationError(string? contentType)
        {
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", contentType!,
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("JPEG", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_StreamNulo_DevuelveValidationError()
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                null!, 8);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_StreamIncompleto_DevuelveValidationError()
        {
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length + 1);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("incompleto", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_StreamConMasBytesQueElTamanoDeclarado_DevuelveValidationError()
        {
            var bytes = JpegBytes(10);
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), 8);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("no coincide", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_StreamQueFallaAlLeer_DevuelveValidationError()
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new StreamQueFalla(), 8);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("leer", result.ErrorMessage);
        }

        [Theory]
        [InlineData(new byte[] { 0xFF, 0xD8, 0x00, 0x00 })]
        [InlineData(new byte[] { 0xFF, 0xD8 })]
        [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
        public async Task SubirAsync_FirmaJpegInvalida_DevuelveValidationError(byte[] bytes)
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("JPEG", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_ConDimensionesEnElMaximo_Acepta()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes(width: 1280, height: 720);

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Theory]
        [InlineData(1281, 16)]
        [InlineData(2000, 16)]
        [InlineData(16, 1281)]
        [InlineData(2000, 2000)]
        public async Task SubirAsync_ConDimensionMayorAlMaximo_DevuelveValidationError(int width, int height)
        {
            var bytes = JpegBytes(width: width, height: height);

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("1280 px", result.ErrorMessage);
        }

        [Theory]
        [InlineData("abc", 1281, 16, "1280 px")]
        [InlineData("500", 501, 16, "500 px")]
        [InlineData("0", 16, 16, "1 px")]
        [InlineData("99999", 4097, 16, "4096 px")]
        public async Task SubirAsync_MaxDimensionConfigurable_RespetaValorYClamp(
            string configurado,
            int width,
            int height,
            string mensajeEsperado)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [AdjuntoOperacionService.ClaveConfigMaxDimensionLado] = configurado
                })
                .Build();
            var bytes = JpegBytes(width: width, height: height);

            var result = await CrearServicio(configuration).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains(mensajeEsperado, result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_MaxDimensionConfiguradoValido_PermiteDimensionPermitida()
        {
            await SembrarOperacionesAsync();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [AdjuntoOperacionService.ClaveConfigMaxDimensionLado] = "500"
                })
                .Build();
            var bytes = JpegBytes(width: 500, height: 500);

            var result = await CrearServicio(configuration).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_ConAppYMarcadoresAntesDelSof_Acepta()
        {
            await SembrarOperacionesAsync();
            var bytes = BytesLiteral(
                0xFF, 0xD8,
                0xFF, 0x00,
                0xFF, 0x01,
                0xFF, 0xD0,
                0xFF, 0xD7,
                0xFF, 0xFF, 0xC4, 0x00, 0x02,
                0xFF, 0xC8, 0x00, 0x02,
                0xFF, 0xCC, 0x00, 0x02,
                0xFF, 0xE0, 0x00, 0x04, 0x01, 0x02,
                0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10,
                0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
                0xFF, 0xD9);

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Theory]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xFF })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x01 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x00 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x02, 0x00, 0x00 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x02 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x05, 0x08, 0x00, 0x10 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x00, 0x00, 0x10, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01 })]
        [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x00, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01 })]
        public async Task SubirAsync_JpegSinSofValido_DevuelveValidationError(byte[] bytes)
        {
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("JPEG", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_LimiteConfiguradoMayorAlMaximo_SeAcota()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [AdjuntoOperacionService.ClaveConfigLimite] = "9999999"
                })
                .Build();

            var result = await CrearServicio(configuration).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(JpegBytes()),
                AdjuntoOperacionService.LimiteBytesMaximoConfigurable + 1);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("1024 KB", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_OperacionInexistente_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 999, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_OperacionDeOtraLicencia_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 20, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_OperacionDeOtraCampania_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 21, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_UsuarioSinLicencia_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            var bytes = JpegBytes();

            var result = await CrearServicio(userContext: userContext.Object).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_UsuarioSinCampania_ValidaSoloPorLicencia()
        {
            await SembrarOperacionesAsync();
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns((int?)null);
            var bytes = JpegBytes();

            var result = await CrearServicio(userContext: userContext.Object).SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_NombreConRutaCaracteresInvalidosYControl_SeSanea()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, @"C:\fotos\sub\mi""foto" + "\u0001" + ".jpg",
                "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("mifoto.jpg", result.Data!.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_NombreNulo_UsaNombrePorDefecto()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, null!, "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("foto.jpg", result.Data!.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_NombreVacioOBlancos_UsaNombrePorDefecto()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "  /  ", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("foto.jpg", result.Data!.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_NombreMayorA255_SeTrunca()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();

            var result = await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, new string('x', 400) + ".jpg",
                "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(255, result.Data!.NombreArchivo.Length);
        }

        [Fact]
        public async Task SubirAsync_ErrorAlValidarOperacion_DevuelveDatabaseError()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var result = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_CuandoGuardarDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var uow = new UnitOfWorkPersonalizado(GetService<IUnitOfWork>(), (_, _) => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);

            var result = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_ColisionDbUpdate_DevuelveConcurrencyError()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var uow = new UnitOfWorkPersonalizado(
                GetService<IUnitOfWork>(),
                (_, _) => Task.FromException<int>(new DbUpdateException("clave duplicada")));
            var servicio = CrearServicio(unitOfWork: uow);

            var result = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("CONCURRENCY_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_ErrorInesperadoAlGuardar_DevuelveDatabaseError()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var uow = new UnitOfWorkPersonalizado(
                GetService<IUnitOfWork>(),
                (_, _) => Task.FromException<int>(new InvalidOperationException("boom")));
            var servicio = CrearServicio(unitOfWork: uow);

            var result = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_Existente_DevuelveMetadata()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();
            var subido = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Gasto, 14, "gasto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            var result = await servicio.ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Gasto, 14);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(subido.Data!.Id, result.Data!.Id);
            Assert.Equal("gasto.jpg", result.Data.NombreArchivo);
            Assert.Equal(bytes.Length, result.Data.TamanoBytes);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_Inexistente_DevuelveNull()
        {
            await SembrarOperacionesAsync();

            var result = await CrearServicio().ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Gasto, 14);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_AdjuntoHuerfano_DevuelveNull()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 98,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 999,
                NombreArchivo = "huerfana.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await CrearServicio().ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Siembra, 999);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_AdjuntoDeOtraLicencia_DevuelveNull()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 97,
                IdLicencia = 2,
                TipoEntidad = TiposAdjuntoOperacion.Gasto,
                IdEntidad = 14,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await CrearServicio().ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Gasto, 14);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_PropioApuntandoAOperacionAjena_DevuelveNull()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new Siembra
            {
                Id = 50,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 98,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 50,
                NombreArchivo = "cruzado.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await CrearServicio().ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Siembra, 50);

            Assert.True(result.Success);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_OperacionDeCampaniaAnterior_DevuelveMetadata()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 96,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 21,
                NombreArchivo = "anterior.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await CrearServicio().ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Siembra, 21);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(96, result.Data!.Id);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_TipoInvalido_DevuelveValidationError()
        {
            var result = await CrearServicio().ObtenerPorOperacionAsync("otro", 1);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerPorOperacionAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var servicio = CrearServicio();
            DbContext.Dispose();

            var result = await servicio.ObtenerPorOperacionAsync(TiposAdjuntoOperacion.Siembra, 10);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task DescargarAsync_Existente_DevuelveContenidoYMetadata()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();
            var subido = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Cosecha, 13, "cosecha.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            var result = await servicio.DescargarAsync(subido.Data!.Id);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("cosecha.jpg", result.Data!.NombreArchivo);
            Assert.Equal("image/jpeg", result.Data.ContentType);
            Assert.Equal(bytes, result.Data.Contenido);
            Assert.Equal(13, result.Data.IdEntidad);
        }

        [Fact]
        public async Task DescargarAsync_InexistenteODeOtraLicencia_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 99,
                IdLicencia = 2,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 20,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var inexistente = await CrearServicio().DescargarAsync(999);
            var ajena = await CrearServicio().DescargarAsync(99);

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);
        }

        [Fact]
        public async Task DescargarAsync_AdjuntoHuerfano_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 97,
                IdLicencia = 1,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 888,
                NombreArchivo = "huerfana.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            var result = await CrearServicio().DescargarAsync(97);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task DescargarAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var servicio = CrearServicio();
            DbContext.Dispose();

            var result = await servicio.DescargarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task EliminarAsync_Existente_EliminaElAdjunto()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();
            var subido = await servicio.SubirAsync(
                TiposAdjuntoOperacion.Pulverizacion, 11, "pulv.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);

            var result = await servicio.EliminarAsync(subido.Data!.Id);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.AdjuntosOperacion.CountAsync());
        }

        [Fact]
        public async Task EliminarAsync_InexistenteODeOtraLicencia_DevuelveNotFound()
        {
            await SembrarOperacionesAsync();
            await AddTestDataAsync(new AdjuntoOperacion
            {
                Id = 99,
                IdLicencia = 2,
                TipoEntidad = TiposAdjuntoOperacion.Siembra,
                IdEntidad = 20,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 3,
                Contenido = new byte[] { 0xFF, 0xD8, 0xFF },
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var inexistente = await CrearServicio().EliminarAsync(999);
            var ajena = await CrearServicio().EliminarAsync(99);

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);
        }

        [Fact]
        public async Task EliminarAsync_CuandoGuardarDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarOperacionesAsync();
            var bytes = JpegBytes();
            var baseUow = GetService<IUnitOfWork>();
            await CrearServicio().SubirAsync(
                TiposAdjuntoOperacion.Siembra, 10, "foto.jpg", "image/jpeg",
                new MemoryStream(bytes), bytes.Length);
            var uow = new UnitOfWorkPersonalizado(baseUow, (_, _) => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);

            var result = await servicio.EliminarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task EliminarAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            var servicio = CrearServicio();
            DbContext.Dispose();

            var result = await servicio.EliminarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        private sealed class StreamQueFalla : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => 0;
            public override long Position { get; set; }

            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count)
                => throw new IOException("fallo simulado");
            public override Task<int> ReadAsync(
                byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                => throw new IOException("fallo simulado");
            public override ValueTask<int> ReadAsync(
                Memory<byte> buffer, CancellationToken cancellationToken = default)
                => throw new IOException("fallo simulado");
            public override long Seek(long offset, SeekOrigin origin) => 0;
            public override void SetLength(long value) { }
            public override void Write(byte[] buffer, int offset, int count) { }
        }

        private sealed class UnitOfWorkPersonalizado : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<int, int, Task<int>> _save;

            public UnitOfWorkPersonalizado(IUnitOfWork inner, Func<int, int, Task<int>> save)
            {
                _inner = inner;
                _save = save;
            }

            private int _llamadas;

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                return _save(_llamadas, 0);
            }
        }
    }
}
