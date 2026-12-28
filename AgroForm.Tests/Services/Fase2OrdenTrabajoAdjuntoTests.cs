using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2OrdenTrabajoAdjuntoTests : ServiceTestBase
    {
        private static byte[] PngBytes(int width = 16, int height = 16)
        {
            var bytes = new byte[33];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
            bytes[8] = 0;
            bytes[9] = 0;
            bytes[10] = 0;
            bytes[11] = 13;
            bytes[12] = (byte)'I';
            bytes[13] = (byte)'H';
            bytes[14] = (byte)'D';
            bytes[15] = (byte)'R';
            bytes[16] = (byte)(width >> 24);
            bytes[17] = (byte)(width >> 16);
            bytes[18] = (byte)(width >> 8);
            bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24);
            bytes[21] = (byte)(height >> 16);
            bytes[22] = (byte)(height >> 8);
            bytes[23] = (byte)height;
            bytes[24] = 8;
            return bytes;
        }

        private static byte[] JpegBytes(int width = 16, int height = 16) => new byte[]
        {
            0xFF, 0xD8,
            0xFF, 0xC0, 0x00, 0x11, 0x08,
            (byte)(height >> 8), (byte)(height & 0xFF),
            (byte)(width >> 8), (byte)(width & 0xFF),
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xD9
        };

        private static byte[] WebpBytes(int width = 16, int height = 16)
        {
            var bytes = new byte[30];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
            Encoding.ASCII.GetBytes("WEBP").CopyTo(bytes, 8);
            Encoding.ASCII.GetBytes("VP8 ").CopyTo(bytes, 12);
            bytes[23] = 0x9D;
            bytes[24] = 0x01;
            bytes[25] = 0x2A;
            bytes[26] = (byte)(width & 0xFF);
            bytes[27] = (byte)((width >> 8) & 0xFF);
            bytes[28] = (byte)(height & 0xFF);
            bytes[29] = (byte)((height >> 8) & 0xFF);
            return bytes;
        }

        private static byte[] PdfBytes() => Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF");

        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();

        private OrdenTrabajoAdjuntoService CrearServicio(
            IConfiguration? configuration = null,
            IUserContext? userContext = null)
        {
            return new OrdenTrabajoAdjuntoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<AdjuntoOrdenTrabajo>>.Instance,
                userContext ?? GetService<IUserContext>(),
                configuration);
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Licencia 2", Activo = true });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 1",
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
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = "Campaña vieja",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2025, 7, 1)
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo 1" });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 2, Nombre = "Campo 2" });
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Estado = EstadoOrdenTrabajo.Enviada,
                IdUsuarioResponsable = 1
            });
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 200,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Estado = EstadoOrdenTrabajo.Enviada,
                IdUsuarioResponsable = 1
            });
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 101,
                IdLicencia = 1,
                IdCampania = 3,
                IdCampo = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Estado = EstadoOrdenTrabajo.Enviada,
                IdUsuarioResponsable = 1
            });
        }

        // ============================================================
        // Subir
        // ============================================================

        [Theory]
        [InlineData("croquis", "image/jpeg", "foto.jpg")]
        [InlineData("remito", "application/pdf", "remito.pdf")]
        [InlineData("foto", "image/png", "foto.png")]
        [InlineData("otro", "image/webp", "otro.webp")]
        public async Task SubirAsync_FormatosPermitidos_CreaAdjuntoConMetadata(
            string tipo, string contentType, string nombreArchivo)
        {
            await SembrarBaseAsync();
            var bytes = contentType switch
            {
                "image/jpeg" => JpegBytes(),
                "image/png" => PngBytes(),
                "image/webp" => WebpBytes(),
                _ => PdfBytes()
            };
            var servicio = CrearServicio();

            var resultado = await servicio.SubirAsync(
                100, tipo.ToUpperInvariant(), nombreArchivo, contentType.ToUpperInvariant(),
                new MemoryStream(bytes), bytes.Length);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var dto = resultado.Data!;
            Assert.True(dto.Id > 0);
            Assert.Equal(100, dto.IdOrdenTrabajo);
            Assert.Equal(tipo, dto.Tipo);
            Assert.Equal(nombreArchivo, dto.NombreArchivo);
            Assert.Equal(contentType, dto.ContentType);
            Assert.Equal(bytes.Length, dto.TamanoBytes);
            Assert.NotNull(dto.FechaCreacion);
            Assert.Equal(TestUserAuth.UserName, dto.CreadoPor);

            var guardado = await DbContext.AdjuntosOrdenTrabajo.AsNoTracking().SingleAsync();
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal(bytes, guardado.Contenido);
            Assert.Equal(TestUserAuth.UserName, guardado.RegistrationUser);
        }

        [Fact]
        public async Task SubirAsync_ImageJpgEsAliasDeJpegYNombreSeSanea()
        {
            await SembrarBaseAsync();
            var bytes = JpegBytes();
            var servicio = CrearServicio();

            var resultado = await servicio.SubirAsync(
                100, "croquis", "C:\\ruta\\..\\cro\u0001quis.JPG", "image/jpg; charset=utf-8",
                new MemoryStream(bytes), bytes.Length);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("image/jpeg", resultado.Data!.ContentType);
            Assert.Equal("croquis.JPG", resultado.Data.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_NombreVacioOSoloRuta_UsaNombreGeneradoSegunFormato()
        {
            await SembrarBaseAsync();
            var bytes = PngBytes();
            var servicio = CrearServicio();

            var resultado = await servicio.SubirAsync(
                100, "foto", "..\\..\\", "image/png", new MemoryStream(bytes), bytes.Length);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("adjunto.png", resultado.Data!.NombreArchivo);
        }

        [Fact]
        public async Task SubirAsync_TipoInvalido_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                100, "ejecutable", "a.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("tipo", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Theory]
        [InlineData(200)]
        [InlineData(101)]
        [InlineData(999)]
        [InlineData(0)]
        public async Task SubirAsync_OrdenAjenaDeOtraCampaniaONoEncontrada_DevuelveNotFound(int idOrden)
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                idOrden, "croquis", "a.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_ArchivoVacioOSinStream_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var vacio = await servicio.SubirAsync(
                100, "croquis", "a.jpg", "image/jpeg", new MemoryStream(), 0);
            Assert.False(vacio.Success);
            Assert.Equal("VALIDATION_ERROR", vacio.ErrorCode);
            Assert.Contains("vacío", vacio.ErrorMessage);

            var sinStream = await servicio.SubirAsync(
                100, "croquis", "a.jpg", "image/jpeg", null!, JpegBytes().Length);
            Assert.False(sinStream.Success);
            Assert.Equal("VALIDATION_ERROR", sinStream.ErrorCode);
            Assert.Contains("contenido", sinStream.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_ExcedeLimiteConfigurado_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var bytes = new byte[2048];
            Array.Copy(JpegBytes(), bytes, JpegBytes().Length);
            var servicio = CrearServicio(CrearConfig(("OrdenTrabajo:AdjuntoMaxBytes", "1024")));

            var resultado = await servicio.SubirAsync(
                100, "croquis", "grande.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("tamaño máximo", resultado.ErrorMessage);
            Assert.Contains("1 KB", resultado.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_LimiteMaximoConfiguradoSeCapeaA5MB()
        {
            await SembrarBaseAsync();
            // Configuración absurda: el servicio debe capear a 5 MB y rechazar 6 MB.
            var servicio = CrearServicio(CrearConfig(("OrdenTrabajo:AdjuntoMaxBytes", "999999999")));
            var bytes = new byte[1024];
            Array.Copy(JpegBytes(), bytes, JpegBytes().Length);

            var resultado = await servicio.SubirAsync(
                100, "croquis", "a.jpg", "image/jpeg", new MemoryStream(bytes), 6L * 1024 * 1024);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("5 MB", resultado.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_ContentTypeNoPermitidoOMismatchOExtensionInvalida_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var jpeg = JpegBytes();
            var pdf = PdfBytes();

            var tipoNoPermitido = await servicio.SubirAsync(
                100, "otro", "a.txt", "text/plain", new MemoryStream(jpeg), jpeg.Length);
            Assert.False(tipoNoPermitido.Success);
            Assert.Equal("VALIDATION_ERROR", tipoNoPermitido.ErrorCode);

            var firmaInvalida = await servicio.SubirAsync(
                100, "croquis", "a.png", "image/png", new MemoryStream(new byte[] { 1, 2, 3, 4 }), 4);
            Assert.False(firmaInvalida.Success);
            Assert.Equal("VALIDATION_ERROR", firmaInvalida.ErrorCode);

            var mismatch = await servicio.SubirAsync(
                100, "croquis", "a.png", "image/png", new MemoryStream(jpeg), jpeg.Length);
            Assert.False(mismatch.Success);
            Assert.Equal("VALIDATION_ERROR", mismatch.ErrorCode);
            Assert.Contains("no coincide", mismatch.ErrorMessage);

            var extensionPdf = await servicio.SubirAsync(
                100, "remito", "remito.jpg", "application/pdf", new MemoryStream(pdf), pdf.Length);
            Assert.False(extensionPdf.Success);
            Assert.Equal("VALIDATION_ERROR", extensionPdf.ErrorCode);
            Assert.Contains("extensión", extensionPdf.ErrorMessage);

            var pdfDeclaradoImagen = await servicio.SubirAsync(
                100, "remito", "remito.pdf", "image/png", new MemoryStream(pdf), pdf.Length);
            Assert.False(pdfDeclaradoImagen.Success);
            Assert.Equal("VALIDATION_ERROR", pdfDeclaradoImagen.ErrorCode);

            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_StreamIncompletoOConBytesExtra_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var jpeg = JpegBytes();

            var incompleto = await servicio.SubirAsync(
                100, "foto", "a.jpg", "image/jpeg", new MemoryStream(jpeg), jpeg.Length + 1);
            Assert.False(incompleto.Success);
            Assert.Equal("VALIDATION_ERROR", incompleto.ErrorCode);
            Assert.Contains("incompleto", incompleto.ErrorMessage);

            var extra = await servicio.SubirAsync(
                100, "foto", "a.jpg", "image/jpeg", new MemoryStream(jpeg), jpeg.Length - 1);
            Assert.False(extra.Success);
            Assert.Equal("VALIDATION_ERROR", extra.ErrorCode);
            Assert.Contains("no coincide", extra.ErrorMessage);
        }

        [Theory]
        [InlineData("image/png", "grande.png")]
        [InlineData("image/jpeg", "grande.jpg")]
        [InlineData("image/webp", "grande.webp")]
        public async Task SubirAsync_ImagenSuperaDimensionesPorDefecto_DevuelveValidacion(
            string contentType, string nombreArchivo)
        {
            await SembrarBaseAsync();
            var bytes = contentType switch
            {
                "image/png" => PngBytes(3000, 100),
                "image/jpeg" => JpegBytes(100, 3000),
                _ => WebpBytes(3000, 100)
            };
            var servicio = CrearServicio();

            var resultado = await servicio.SubirAsync(
                100, "foto", nombreArchivo, contentType, new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("2048 px por lado", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_DimensionesValidasYConfigCustom_SeAplicanYCapA4096()
        {
            await SembrarBaseAsync();
            var config = CrearConfig(("OrdenTrabajo:AdjuntoMaxDimensionLado", "64"));
            var servicio = CrearServicio(config);

            var valida = PngBytes(64, 64);
            var ok = await servicio.SubirAsync(
                100, "foto", "ok.png", "image/png", new MemoryStream(valida), valida.Length);
            Assert.True(ok.Success, ok.ErrorMessage);

            var excedida = PngBytes(65, 10);
            var fail = await servicio.SubirAsync(
                100, "foto", "grande.png", "image/png", new MemoryStream(excedida), excedida.Length);
            Assert.False(fail.Success);
            Assert.Equal("VALIDATION_ERROR", fail.ErrorCode);
            Assert.Contains("64 px por lado", fail.ErrorMessage);

            var configEnorme = CrearConfig(("OrdenTrabajo:AdjuntoMaxDimensionLado", "999999"));
            var servicioEnorme = CrearServicio(configEnorme);
            var excedeTope = PngBytes(4097, 1);
            var capped = await servicioEnorme.SubirAsync(
                100, "foto", "capped.png", "image/png", new MemoryStream(excedeTope), excedeTope.Length);
            Assert.False(capped.Success);
            Assert.Equal("VALIDATION_ERROR", capped.ErrorCode);
            Assert.Contains("4096 px por lado", capped.ErrorMessage);

            var cabeceraInvalida = PngBytes(10, 10);
            cabeceraInvalida[12] = (byte)'X';
            var invalidHeader = await servicioEnorme.SubirAsync(
                100, "foto", "rota.png", "image/png", new MemoryStream(cabeceraInvalida), cabeceraInvalida.Length);
            Assert.False(invalidHeader.Success);
            Assert.Equal("VALIDATION_ERROR", invalidHeader.ErrorCode);
            Assert.Contains("dimensiones", invalidHeader.ErrorMessage);
        }

        [Fact]
        public async Task SubirAsync_DosSubidasConcurrentesConMaximoUno_UnaOkYOtraValidacion()
        {
            await SembrarBaseAsync();
            var config = CrearConfig(("OrdenTrabajo:MaxAdjuntosPorOrden", "1"));
            var factory = GetService<IDbContextFactory<AppDbContext>>();
            var userContext = GetService<IUserContext>();
            var bytes = JpegBytes();

            async Task<OperationResult<OrdenTrabajoAdjuntoDto>> EjecutarAsync(string nombre)
            {
                await using var contexto = await factory.CreateDbContextAsync();
                var servicio = new OrdenTrabajoAdjuntoService(
                    new UnitOfWork(contexto),
                    NullLogger<ServiceBase<AdjuntoOrdenTrabajo>>.Instance,
                    userContext,
                    config);
                return await servicio.SubirAsync(
                    100, "foto", nombre, "image/jpeg", new MemoryStream(bytes), bytes.Length);
            }

            var resultados = await Task.WhenAll(
                EjecutarAsync("uno.jpg"),
                EjecutarAsync("dos.jpg"));

            Assert.Equal(1, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "VALIDATION_ERROR"));
            using (TenantAccessor.BeginSystemScope("verificacion"))
            {
                Assert.Equal(1, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
            }
        }

        [Fact]
        public async Task SubirAsync_LimiteCantidadPorOrden_RechazaCuandoAlcanzaMaximo()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio(CrearConfig(("OrdenTrabajo:MaxAdjuntosPorOrden", "1")));
            var bytes = JpegBytes();

            var primero = await servicio.SubirAsync(
                100, "croquis", "uno.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.True(primero.Success, primero.ErrorMessage);

            var segundo = await servicio.SubirAsync(
                100, "foto", "dos.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.False(segundo.Success);
            Assert.Equal("VALIDATION_ERROR", segundo.ErrorCode);
            Assert.Contains("máximo de 1", segundo.ErrorMessage);
            Assert.Equal(1, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_ConNombreLargo_SeTruncaA255()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            var nombre = new string('a', 300) + ".jpg";

            var resultado = await servicio.SubirAsync(
                100, "foto", nombre, "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(255, resultado.Data!.NombreArchivo.Length);
        }

        // ============================================================
        // Listar / Descargar / Eliminar / Aislamiento
        // ============================================================

        [Fact]
        public async Task ListarAsync_DevuelveSoloAdjuntosDeLaOrdenYAislaPorLicenciaYCampania()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            var creado1 = await servicio.SubirAsync(
                100, "croquis", "uno.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            var creado2 = await servicio.SubirAsync(
                100, "foto", "dos.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.True(creado1.Success && creado2.Success);

            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 300,
                IdLicencia = 2,
                IdOrdenTrabajo = 200,
                Tipo = TiposAdjuntoOrdenTrabajo.Remito,
                NombreArchivo = "ajeno.pdf",
                ContentType = "application/pdf",
                TamanoBytes = 4,
                Contenido = new byte[] { 1, 2, 3, 4 }
            });

            var lista = await servicio.ListarAsync(100);
            Assert.True(lista.Success, lista.ErrorMessage);
            Assert.Equal(2, lista.Data!.Count);
            Assert.Equal(new[] { "uno.jpg", "dos.jpg" }, lista.Data.Select(a => a.NombreArchivo).ToArray());
            Assert.All(lista.Data, a => Assert.Equal(100, a.IdOrdenTrabajo));

            var ajena = await servicio.ListarAsync(200);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var otraCampania = await servicio.ListarAsync(101);
            Assert.False(otraCampania.Success);
            Assert.Equal("NOT_FOUND", otraCampania.ErrorCode);
        }

        [Fact]
        public async Task DescargarAsync_PropioDevuelveContenidoYAjenaOInexistenteNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = PdfBytes();
            var creado = await servicio.SubirAsync(
                100, "remito", "remito.pdf", "application/pdf", new MemoryStream(bytes), bytes.Length);
            Assert.True(creado.Success, creado.ErrorMessage);

            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 300,
                IdLicencia = 2,
                IdOrdenTrabajo = 200,
                Tipo = TiposAdjuntoOrdenTrabajo.Remito,
                NombreArchivo = "ajeno.pdf",
                ContentType = "application/pdf",
                TamanoBytes = bytes.Length,
                Contenido = bytes
            });

            var descarga = await servicio.DescargarAsync(creado.Data!.Id);
            Assert.True(descarga.Success, descarga.ErrorMessage);
            Assert.Equal(bytes, descarga.Data!.Contenido);
            Assert.Equal("application/pdf", descarga.Data.ContentType);
            Assert.Equal("remito.pdf", descarga.Data.NombreArchivo);
            Assert.Equal(100, descarga.Data.IdOrdenTrabajo);

            var ajena = await servicio.DescargarAsync(300);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var inexistente = await servicio.DescargarAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task DescargarAsync_AdjuntoDeOrdenDeOtraCampania_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 301,
                IdLicencia = 1,
                IdOrdenTrabajo = 101,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "vieja.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 4,
                Contenido = new byte[] { 1, 2, 3, 4 }
            });

            var resultado = await CrearServicio().DescargarAsync(301);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
        }

        [Fact]
        public async Task EliminarAsync_PropioEliminaYAjenaOInexistenteNoBorra()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            var creado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.True(creado.Success);

            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 300,
                IdLicencia = 2,
                IdOrdenTrabajo = 200,
                Tipo = TiposAdjuntoOrdenTrabajo.Foto,
                NombreArchivo = "ajena.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = bytes.Length,
                Contenido = bytes
            });

            var ajena = await servicio.EliminarAsync(300);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificacion"))
            {
                Assert.Equal(1, await DbContext.AdjuntosOrdenTrabajo.CountAsync(a => a.Id == 300));
            }

            var inexistente = await servicio.EliminarAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var propia = await servicio.EliminarAsync(creado.Data!.Id);
            Assert.True(propia.Success, propia.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());

            var deNuevo = await servicio.EliminarAsync(creado.Data.Id);
            Assert.False(deNuevo.Success);
            Assert.Equal("NOT_FOUND", deNuevo.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_SinScopeActivo_DevuelveNotFoundFailClosed()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            TenantAccessor.Default = null;

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificacion"))
            {
                Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
            }
        }

        [Fact]
        public async Task Operaciones_CuandoFallaBase_DevuelvenDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            var creado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.True(creado.Success);
            DbContext.Dispose();

            var subir = await servicio.SubirAsync(
                100, "foto", "otra.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);
            Assert.False(subir.Success);
            Assert.Equal("DATABASE_ERROR", subir.ErrorCode);

            var listar = await servicio.ListarAsync(100);
            Assert.False(listar.Success);
            Assert.Equal("DATABASE_ERROR", listar.ErrorCode);

            var descargar = await servicio.DescargarAsync(creado.Data!.Id);
            Assert.False(descargar.Success);
            Assert.Equal("DATABASE_ERROR", descargar.ErrorCode);

            var eliminar = await servicio.EliminarAsync(creado.Data.Id);
            Assert.False(eliminar.Success);
            Assert.Equal("DATABASE_ERROR", eliminar.ErrorCode);
        }
    }
}
