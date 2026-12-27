using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Globalization;
using System.Text;
using System.Text.Json;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2DocumentoExtraidoTests : ServiceTestBase
    {
        private sealed class FakeIAProvider : IDocumentoIAProviderService, IDocumentoIAProviderConUso
        {
            public bool Habilitado { get; set; } = true;
            public bool ProveedorRemotoConfigurado { get; set; }
            public int MaxBytes { get; set; } = 5 * 1024 * 1024;
            public int TimeoutSeconds { get; set; } = 30;
            public UsoIAServicio UsoExtraccion { get; set; } = new();

            public Func<string, string, byte[], string?, CancellationToken, Task<OperationResult<ResultadoExtraccionDocumentoDto>>>? Extraer { get; set; }
            public Func<string, string?, CancellationToken, Task<OperationResult<ResultadoExtraccionDocumentoDto>>>? ExtraerTexto { get; set; }
            public int LlamadasExtraer { get; private set; }
            public int LlamadasExtraerTexto { get; private set; }

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
            {
                LlamadasExtraer++;
                if (Extraer != null) return Extraer(nombreArchivo, tipoContenido, contenido, tipoDocumento, cancellationToken);
                return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("sin proveedor", "PROVEEDOR_ERROR"));
            }

            public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
            {
                LlamadasExtraerTexto++;
                if (ExtraerTexto != null) return ExtraerTexto(texto, tipoDocumento, cancellationToken);
                return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure("sin proveedor", "PROVEEDOR_ERROR"));
            }

            public async Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerConUsoAsync(
                string nombreArchivo, string tipoContenido, byte[] contenido, string? tipoDocumento,
                CancellationToken cancellationToken = default)
            {
                var resultado = await ExtraerAsync(nombreArchivo, tipoContenido, contenido, tipoDocumento, cancellationToken);
                return resultado.Success && resultado.Data != null
                    ? OperationResult<ResultadoExtraccionDocumentoConUso>.SuccessResult(
                        new ResultadoExtraccionDocumentoConUso { Resultado = resultado.Data, Uso = UsoExtraccion })
                    : OperationResult<ResultadoExtraccionDocumentoConUso>.Failure(resultado.ErrorMessage, resultado.ErrorCode);
            }

            public async Task<OperationResult<ResultadoExtraccionDocumentoConUso>> ExtraerDesdeTextoConUsoAsync(
                string texto, string? tipoDocumento, CancellationToken cancellationToken = default)
            {
                var resultado = await ExtraerDesdeTextoAsync(texto, tipoDocumento, cancellationToken);
                return resultado.Success && resultado.Data != null
                    ? OperationResult<ResultadoExtraccionDocumentoConUso>.SuccessResult(
                        new ResultadoExtraccionDocumentoConUso { Resultado = resultado.Data, Uso = UsoExtraccion })
                    : OperationResult<ResultadoExtraccionDocumentoConUso>.Failure(resultado.ErrorMessage, resultado.ErrorCode);
            }

            public Task<OperationResult<ResultadoClasificacionConUso>> ClasificarIntencionConUsoAsync(
                string pregunta, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ResultadoClasificacionConUso>.Failure("no", "PROVEEDOR_ERROR"));

            public Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
                string pregunta, CancellationToken cancellationToken = default)
                => Task.FromResult(OperationResult<ClasificacionAsistenteDto>.Failure("no", "PROVEEDOR_ERROR"));
        }

        private static IConfiguration Config(params (string Clave, string? Valor)[] valores)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Clave, v.Valor)))
                .Build();
        }

        private static IUserContext CrearUserContext(int? licencia, int? campania, int usuario = 1,
            Monedas moneda = Monedas.Peso)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(usuario);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            mock.SetupGet(u => u.IsSimulating).Returns(false);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "testuser",
                IdLicencia = licencia,
                IdCampaña = campania,
                IdUsuario = usuario,
                IdRol = Roles.Administrador,
                Moneda = moneda
            });
            return mock.Object;
        }

        private DocumentoExtraidoService CrearServicio(
            IConfiguration? configuration = null,
            FakeIAProvider? provider = null,
            IUserContext? userContext = null,
            ITenantScopeAccessor? tenantAccessor = null)
        {
            return new DocumentoExtraidoService(
                GetService<IUnitOfWork>(),
                NullLogger<DocumentoExtraidoService>.Instance,
                userContext ?? GetService<IUserContext>(),
                configuration ?? Config(),
                provider ?? new FakeIAProvider(),
                GetService<IActividadService>(),
                GetService<ICicloCultivoService>(),
                GetService<ICompraProductoService>(),
                tenantAccessor);
        }

        private async Task SembrarPlanYLicenciaAsync(
            int idLicencia = 1,
            int idPlan = 1,
            bool permiteIA = true,
            int? cupoIAMes = null)
        {
            if (!DbContext.PlanesLicencia.Any(p => p.Id == idPlan))
            {
                await AddTestDataAsync(new PlanLicencia
                {
                    Id = idPlan,
                    Codigo = "PlanDoc" + idPlan,
                    Nombre = "Plan Doc " + idPlan,
                    PermiteIA = permiteIA,
                    CupoIAMes = cupoIAMes,
                    Activo = true
                });
            }

            if (!DbContext.Licencias.Any(l => l.Id == idLicencia))
            {
                await AddTestDataAsync(new Licencia
                {
                    Id = idLicencia,
                    RazonSocial = "Licencia " + idLicencia,
                    Activo = true,
                    EsPlanGratuito = false,
                    IdPlan = idPlan
                });
            }
        }

        private async Task SembrarBaseAsync(
            EstadosCamapaña estadoCampania = EstadosCamapaña.EnCurso,
            bool seedTipoActividad = true,
            bool seedCiclo = true)
        {
            await SembrarPlanYLicenciaAsync();
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "2026/27",
                EstadosCampania = estadoCampania
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Cultivo { Id = 1, IdLicencia = null, Nombre = "Trigo", Activo = true });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, Nombre = "Lote 3", IdCampo = 1, IdCampania = 1 });
            if (seedTipoActividad)
            {
                await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Analisis de suelo", Icono = "", ColorIcono = "" });
            }
            if (seedCiclo)
            {
                await AddTestDataAsync(new CicloCultivo
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdLote = 1,
                    IdCampania = 1,
                    IdCultivo = 1,
                    FechaFin = null
                });
            }
            await AddTestDataAsync(new Catalogo
            {
                Id = 1,
                IdLicencia = null,
                Tipo = TipoCatalogoEnum.Laboratorio,
                Nombre = "Lab Norte",
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Principal",
                EsPredeterminado = true,
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                Activo = true
            });
        }

        private static ResultadoExtraccionDocumentoDto ExtraccionAnalisis(decimal ph = 6.5m)
        {
            return new ResultadoExtraccionDocumentoDto
            {
                TipoDocumento = "AnalisisSuelo",
                TextoExtraido = "pH: 6,5\nMateria orgánica: 2,1",
                Borrador = new DocumentoBorradorDto
                {
                    TipoDocumento = "AnalisisSuelo",
                    PH = ph,
                    MateriaOrganica = 2.1m,
                    Textura = "Franco",
                    Fecha = new DateOnly(2026, 12, 1),
                    LoteNombre = "Lote 3",
                    Laboratorio = "Lab Norte",
                    Confianza = 0.9m
                }
            };
        }

        private static ResultadoExtraccionDocumentoDto ExtraccionRemito(decimal? precio = 100m)
        {
            return new ResultadoExtraccionDocumentoDto
            {
                TipoDocumento = "Remito",
                TextoExtraido = "Proveedor: Agro\nProducto: Glifosato",
                Borrador = new DocumentoBorradorDto
                {
                    TipoDocumento = "Remito",
                    Proveedor = "Agro",
                    NumeroRemito = "R-1",
                    Fecha = new DateOnly(2026, 12, 10),
                    ProductoTexto = "Glifosato",
                    Cantidad = 10m,
                    PrecioUnitario = precio,
                    Moneda = "ARS",
                    Confianza = 0.8m
                }
            };
        }

        private async Task<DocumentoExtraido> CrearDocumentoAsync(
            EstadoDocumentoExtraido estado,
            string tipoDocumento = "AnalisisSuelo",
            DocumentoBorradorDto? borrador = null,
            string? textoExtraido = "pH: 6,5",
            string? error = null,
            DateTime? registrationDate = null,
            int idLicencia = 1,
            string nombreArchivo = "doc.txt",
            string tipoContenido = "text/plain")
        {
            var entity = new DocumentoExtraido
            {
                IdLicencia = idLicencia,
                IdUsuario = 1,
                NombreArchivo = nombreArchivo,
                TipoContenido = tipoContenido,
                TamanoBytes = 10,
                TipoDocumento = tipoDocumento,
                Estado = estado,
                TextoExtraido = textoExtraido,
                BorradorJson = borrador != null ? JsonSerializer.Serialize(borrador) : null,
                Error = error,
                RegistrationDate = registrationDate
            };
            await AddTestDataAsync(entity);
            return entity;
        }

        private static byte[] TextoBytes(string texto) => Encoding.UTF8.GetBytes(texto);
        private static byte[] PdfValido() => Encoding.ASCII.GetBytes("%PDF-1.4 contenido");
        private static byte[] PngValido() => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
        private static byte[] JpgValido() => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00 };
        private static byte[] WebpValido() => Encoding.ASCII.GetBytes("RIFF0000WEBPxxxx");

        // ============================================================
        // Subida: validaciones, procesamiento y consumo
        // ============================================================

        [Fact]
        public async Task Subir_ValidacionesDeArchivoYPlan()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider { Extraer = (_, _, _, _, _) => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis())) };
            var servicio = CrearServicio(provider: provider);

            var deshabilitadoProvider = new FakeIAProvider { Habilitado = false };
            var deshabilitado = CrearServicio(provider: deshabilitadoProvider);
            var rDesh = await deshabilitado.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), null);
            Assert.False(rDesh.Success);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO", rDesh.ErrorCode);

            var sinLicencia = CrearServicio(provider: provider, userContext: CrearUserContext(null, 1));
            var rSinLic = await sinLicencia.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), null);
            Assert.False(rSinLic.Success);
            Assert.Equal("NO_LICENSE", rSinLic.ErrorCode);

            var vacio = await servicio.SubirYProcesarAsync("a.txt", "text/plain", Array.Empty<byte>(), null);
            Assert.Equal("ARCHIVO_VACIO", vacio.ErrorCode);

            var chico = new FakeIAProvider { MaxBytes = 4, Extraer = provider.Extraer };
            var rChico = await CrearServicio(provider: chico).SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("12345"), null);
            Assert.Equal("LIMITE_EXCEDIDO", rChico.ErrorCode);
            Assert.Contains("tamaño máximo", rChico.ErrorMessage);

            var nombreLargo = await servicio.SubirYProcesarAsync(new string('a', 301) + ".txt", "text/plain", TextoBytes("ph: 6"), null);
            Assert.Equal("VALIDATION_ERROR", nombreLargo.ErrorCode);
            Assert.Contains("300", nombreLargo.ErrorMessage);

            var extension = await servicio.SubirYProcesarAsync("a.exe", "text/plain", TextoBytes("ph: 6"), null);
            Assert.Equal("FORMATO_NO_SOPORTADO", extension.ErrorCode);

            var mime = await servicio.SubirYProcesarAsync("a.pdf", "image/png", PdfValido(), null);
            Assert.Equal("FORMATO_NO_SOPORTADO", mime.ErrorCode);

            var firmaPdf = await servicio.SubirYProcesarAsync("a.pdf", "application/pdf", TextoBytes("no pdf"), null);
            Assert.Equal("FORMATO_INVALIDO", firmaPdf.ErrorCode);
            var firmaPng = await servicio.SubirYProcesarAsync("a.png", "image/png", TextoBytes("no png"), null);
            Assert.Equal("FORMATO_INVALIDO", firmaPng.ErrorCode);
            var firmaJpg = await servicio.SubirYProcesarAsync("a.jpg", "image/jpeg", TextoBytes("no jpg"), null);
            Assert.Equal("FORMATO_INVALIDO", firmaJpg.ErrorCode);
            var firmaWebp = await servicio.SubirYProcesarAsync("a.webp", "image/webp", TextoBytes("no webp"), null);
            Assert.Equal("FORMATO_INVALIDO", firmaWebp.ErrorCode);
            var textoNulo = await servicio.SubirYProcesarAsync("a.txt", "text/plain", new byte[] { 0x41, 0x00 }, null);
            Assert.Equal("FORMATO_INVALIDO", textoNulo.ErrorCode);

            var utf8Invalido = await servicio.SubirYProcesarAsync("a.txt", "text/plain", new byte[] { 0xFF, 0xFE }, null);
            Assert.Equal("ARCHIVO_INVALIDO", utf8Invalido.ErrorCode);

            var tipoInvalido = await servicio.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), "Otro");
            Assert.Equal("VALIDATION_ERROR", tipoInvalido.ErrorCode);

            // Plan sin IA / cupo agotado.
            var planGratis = new FakeIAProvider
            {
                Extraer = provider.Extraer
            };
            DbContext.ChangeTracker.Clear();
            DbContext.PlanesLicencia.Update(new PlanLicencia { Id = 1, Codigo = "PlanDoc1", Nombre = "Plan Doc 1", PermiteIA = false, Activo = true });
            await DbContext.SaveChangesAsync();
            var rPlan = await CrearServicio(provider: planGratis).SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), null);
            Assert.Equal("PLAN_LIMIT", rPlan.ErrorCode);

            // Archivos válidos (pdf/png/jpg/webp/txt/csv) llegan al proveedor.
            var llamadas = 0;
            var espia = new FakeIAProvider
            {
                Extraer = (nombre, mimeRecibido, _, _, _) =>
                {
                    llamadas++;
                    if (nombre == "a.txt" || nombre == "a.csv") Assert.StartsWith("text/", mimeRecibido);
                    return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()));
                }
            };
            // Restaurar plan permitido.
            DbContext.ChangeTracker.Clear();
            DbContext.PlanesLicencia.Update(new PlanLicencia { Id = 1, Codigo = "PlanDoc1", Nombre = "Plan Doc 1", PermiteIA = true, Activo = true });
            await DbContext.SaveChangesAsync();
            var servicioFinal = CrearServicio(provider: espia);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.pdf", "application/pdf", PdfValido(), "AnalisisSuelo")).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.png", "image/png", PngValido(), null)).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.jpg", "image/jpeg", JpgValido(), null)).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.webp", "image/webp", WebpValido(), null)).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.csv", "text/csv", TextoBytes("ph;6,5\nmo;2,1"), "AnalisisSuelo")).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("a.txt", "application/octet-stream", TextoBytes("ph: 6,5"), null)).Success);
            Assert.True((await servicioFinal.SubirYProcesarAsync("sin-extension-valida.txt", null!, TextoBytes("ph: 6,5"), null)).Success);
            Assert.Equal(7, llamadas);
        }

        [Fact]
        public async Task Subir_Exitoso_GuardaProcesadoYBorradorSinCrearEntidadesNiConsumirDeMas()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
            };
            var servicio = CrearServicio(provider: provider);

            var result = await servicio.SubirYProcesarAsync("analisis.txt", "text/plain", TextoBytes("pH: 6,5\nMO: 2,1"), "auto");

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal("Procesado", dto.Estado);
            Assert.Equal("AnalisisSuelo", dto.TipoDocumento);
            Assert.NotNull(dto.Borrador);
            Assert.Equal(6.5m, dto.Borrador!.PH);
            Assert.NotNull(dto.TextoExtraido);
            Assert.Null(dto.IdEntidadResultado);
            Assert.Null(dto.Error);

            DbContext.ChangeTracker.Clear();
            var doc = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoDocumentoExtraido.Procesado, doc.Estado);
            Assert.Equal(1, doc.IdLicencia);
            Assert.InRange(doc.NombreArchivo.Length, 1, 300);
            Assert.Contains("\"PH\":6.5", doc.BorradorJson);
            var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
            Assert.Single(consumos);
            Assert.Equal("DocumentoIA", consumos[0].Servicio);
            Assert.Equal(PeriodoActual(), consumos[0].Periodo);
            Assert.Equal(1, consumos[0].Cantidad);
            Assert.Empty(await DbContext.AnalisisSuelos.AsNoTracking().ToListAsync());
            Assert.Empty(await DbContext.ComprasProducto.AsNoTracking().ToListAsync());
            Assert.Empty(await DbContext.Gastos.AsNoTracking().ToListAsync());
        }

        private static string PeriodoActual()
            => TimeHelper.GetArgentinaTime().ToString("yyyyMM", CultureInfo.InvariantCulture);

        [Fact]
        public async Task Subir_ProveedorConUso_RegistraTokensYCostoEnConsumo()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis())),
                UsoExtraccion = new UsoIAServicio
                {
                    TokensEntrada = 200,
                    TokensSalida = 100,
                    CostoEstimadoUsd = 0.075m
                }
            };
            var servicio = CrearServicio(provider: provider);

            var result = await servicio.SubirYProcesarAsync(
                "analisis.txt", "text/plain", TextoBytes("pH: 6,5"), null);

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var consumo = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync();
            Assert.Equal("DocumentoIA", consumo.Servicio);
            Assert.Equal(1, consumo.Cantidad);
            Assert.Equal(200, consumo.TokensEntrada);
            Assert.Equal(100, consumo.TokensSalida);
            Assert.Equal(0.075m, consumo.CostoEstimadoUsd);
            Assert.Equal(1, consumo.IdLicencia);
        }

        [Fact]
        public async Task SubirYProcesar_PresupuestoGlobalAgotado_CortaSinLlamarProveedor()
        {
            await SembrarBaseAsync();
            await SembrarPlanYLicenciaAsync(2, 2, permiteIA: true, cupoIAMes: null);
            await AddTestDataAsync(new ConsumoServicio
            {
                IdLicencia = 2,
                Servicio = "IA",
                Periodo = PeriodoActual(),
                Cantidad = 1,
                CostoEstimadoUsd = 1.0m
            });

            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
            };
            var config = Config(("IA:PresupuestoMensualUsdGlobal", "1.0"));
            var servicio = CrearServicio(config, provider, tenantAccessor: TenantAccessor);

            var subida = await servicio.SubirYProcesarAsync(
                "analisis.txt", "text/plain", TextoBytes("pH: 6,5"), null);
            Assert.False(subida.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", subida.ErrorCode);
            Assert.Equal(0, provider.LlamadasExtraer);
            Assert.Empty(await DbContext.DocumentosExtraidos.AsNoTracking().ToListAsync());

            var documento = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, textoExtraido: "pH: 6,5");
            var procesar = await servicio.ProcesarAsync(documento.Id);
            Assert.False(procesar.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", procesar.ErrorCode);
            Assert.Equal(0, provider.LlamadasExtraer);
            Assert.Equal(0, provider.LlamadasExtraerTexto);

            var documentoError = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Error, textoExtraido: "pH: 6,5", error: "falló");
            var reintento = await servicio.ReintentarAsync(documentoError.Id);
            Assert.False(reintento.Success);
            Assert.Equal("PRESUPUESTO_AGOTADO", reintento.ErrorCode);
            Assert.Equal(0, provider.LlamadasExtraerTexto);
        }

        [Fact]
        public async Task Subir_ProveedorFallaOExcepcion_GuardaErrorConTextoParaReintento()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.Failure("El proveedor falló.", "PROVEEDOR_ERROR"))
            };
            var servicio = CrearServicio(provider: provider);

            var result = await servicio.SubirYProcesarAsync("analisis.txt", "text/plain", TextoBytes("pH: 6,5"), null);

            Assert.True(result.Success);
            Assert.Equal("Error", result.Data!.Estado);
            Assert.Equal("El proveedor falló.", result.Data.Error);
            Assert.Equal("pH: 6,5", result.Data.TextoExtraido);

            DbContext.ChangeTracker.Clear();
            var doc = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoDocumentoExtraido.Error, doc.Estado);
            Assert.Empty(await DbContext.ConsumosServicio.AsNoTracking().ToListAsync());

            provider.Extraer = (_, _, _, _, _) => Task.FromException<OperationResult<ResultadoExtraccionDocumentoDto>>(
                new InvalidOperationException("boom"));
            var excepcion = await servicio.SubirYProcesarAsync("otro.txt", "text/plain", TextoBytes("pH: 6"), null);
            Assert.True(excepcion.Success);
            Assert.Equal("Error", excepcion.Data!.Estado);
            Assert.Contains("falló al procesar", excepcion.Data.Error);

            // Fallo sin mensaje / sin código usa defaults.
            provider.Extraer = (_, _, _, _, _) => Task.FromResult(
                new OperationResult<ResultadoExtraccionDocumentoDto> { Success = false, ErrorMessage = "", ErrorCode = "" });
            var sinMensaje = await servicio.SubirYProcesarAsync("tercero.txt", "text/plain", TextoBytes("pH: 6"), null);
            Assert.Equal("Error", sinMensaje.Data!.Estado);
            Assert.Contains("No se pudo procesar", sinMensaje.Data.Error);
        }

        [Fact]
        public async Task Subir_RespuestaProveedorSinTipoOSinDatos_GuardaErrorControlado()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(new ResultadoExtraccionDocumentoDto
                    {
                        TipoDocumento = "Otro",
                        Borrador = new DocumentoBorradorDto()
                    }))
            };
            var servicio = CrearServicio(provider: provider);

            var sinTipo = await servicio.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("pH: 6"), null);
            Assert.Equal("Error", sinTipo.Data!.Estado);
            Assert.Contains("tipo de documento válido", sinTipo.Data.Error);

            provider.Extraer = (_, _, _, _, _) => Task.FromResult(
                OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(new ResultadoExtraccionDocumentoDto
                {
                    TipoDocumento = "AnalisisSuelo",
                    Borrador = new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo" }
                }));
            var sinDatos = await servicio.SubirYProcesarAsync("b.txt", "text/plain", TextoBytes("pH: 6"), null);
            Assert.Equal("Error", sinDatos.Data!.Estado);
            Assert.Contains("campos reconocidos", sinDatos.Data.Error);
        }

        // ============================================================
        // Procesar / reintentar / expiración / listar / obtener
        // ============================================================

        [Fact]
        public async Task ReintentarYProcesar_FlujosYValidaciones()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                ExtraerTexto = (_, _, _) =>
                    Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis(6.8m)))
            };
            var servicio = CrearServicio(provider: provider);

            var docError = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, error: "falló");
            var reintento = await servicio.ReintentarAsync(docError.Id);
            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.Equal("Procesado", reintento.Data!.Estado);
            Assert.Equal(6.8m, reintento.Data.Borrador!.PH);
            Assert.Null(reintento.Data.Error);
            Assert.Equal(1, provider.LlamadasExtraerTexto);
            DbContext.ChangeTracker.Clear();
            var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
            Assert.Single(consumos);
            Assert.Equal("DocumentoIA", consumos[0].Servicio);

            var docErrorFalla = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, textoExtraido: "texto");
            provider.ExtraerTexto = (_, _, _) => Task.FromResult(
                OperationResult<ResultadoExtraccionDocumentoDto>.Failure("Proveedor caído", "PROVEEDOR_ERROR"));
            var falla = await servicio.ReintentarAsync(docErrorFalla.Id);
            Assert.False(falla.Success);
            Assert.Equal("PROVEEDOR_ERROR", falla.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoDocumentoExtraido.Error, (await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == docErrorFalla.Id)).Estado);

            provider.ExtraerTexto = (_, _, _) => Task.FromException<OperationResult<ResultadoExtraccionDocumentoDto>>(
                new InvalidOperationException("boom"));
            var excepcion = await servicio.ReintentarAsync(docErrorFalla.Id);
            Assert.False(excepcion.Success);
            Assert.Equal("PROVEEDOR_ERROR", excepcion.ErrorCode);

            var docErrorSinTexto = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, textoExtraido: null);
            var sinTexto = await servicio.ReintentarAsync(docErrorSinTexto.Id);
            Assert.False(sinTexto.Success);
            Assert.Equal("SIN_TEXTO", sinTexto.ErrorCode);

            var docProcesado = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var reintentoProcesado = await servicio.ReintentarAsync(docProcesado.Id);
            Assert.False(reintentoProcesado.Success);
            Assert.Equal("VALIDATION_ERROR", reintentoProcesado.ErrorCode);

            // Procesar acepta Pendiente y Error, no Procesado.
            provider.ExtraerTexto = (_, _, _) =>
                Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()));
            var docPendiente = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, textoExtraido: "texto");
            var procesarPendiente = await servicio.ProcesarAsync(docPendiente.Id);
            Assert.True(procesarPendiente.Success, procesarPendiente.ErrorMessage);
            Assert.Equal("Procesado", procesarPendiente.Data!.Estado);

            var docError2 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, textoExtraido: "texto");
            var procesarError = await servicio.ProcesarAsync(docError2.Id);
            Assert.True(procesarError.Success);

            var procesarProcesado = await servicio.ProcesarAsync(docProcesado.Id);
            Assert.False(procesarProcesado.Success);
            Assert.Equal("VALIDATION_ERROR", procesarProcesado.ErrorCode);

            var noEncontrado = await servicio.ProcesarAsync(9999);
            Assert.Equal("NOT_FOUND", noEncontrado.ErrorCode);
            var reintentoNoEncontrado = await servicio.ReintentarAsync(9999);
            Assert.Equal("NOT_FOUND", reintentoNoEncontrado.ErrorCode);

            var deshabilitado = new FakeIAProvider { Habilitado = false };
            var servicioDesh = CrearServicio(provider: deshabilitado);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO", (await servicioDesh.ProcesarAsync(docPendiente.Id)).ErrorCode);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO", (await servicioDesh.ReintentarAsync(docError2.Id)).ErrorCode);

            var docSinTextoPendiente = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, textoExtraido: null);
            var procesarSinTexto = await servicio.ProcesarAsync(docSinTextoPendiente.Id);
            Assert.Equal("SIN_TEXTO", procesarSinTexto.ErrorCode);
        }

        [Fact]
        public async Task Expiracion_MarcaErrorEnObtenerListarProcesarReintentarYConfirmar()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider();
            var servicio = CrearServicio(provider: provider);
            var vieja = TimeHelper.GetArgentinaTime().AddHours(-48);

            var docOld = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: vieja, textoExtraido: "texto");
            var obtener = await servicio.ObtenerAsync(docOld.Id);
            Assert.True(obtener.Success);
            Assert.Equal("Error", obtener.Data!.Estado);
            Assert.Contains("expiró", obtener.Data.Error);

            var docOld2 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: vieja, textoExtraido: "texto");
            var listar = await servicio.ListarAsync();
            Assert.True(listar.Success);
            Assert.Contains(listar.Data!, d => d.Id == docOld2.Id && d.Estado == "Error");

            var docOld3 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: vieja, textoExtraido: "texto");
            var procesar = await servicio.ProcesarAsync(docOld3.Id);
            Assert.Equal("DOCUMENTO_EXPIRADO", procesar.ErrorCode);

            var docOld4 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: vieja, textoExtraido: "texto");
            var reintentar = await servicio.ReintentarAsync(docOld4.Id);
            Assert.Equal("DOCUMENTO_EXPIRADO", reintentar.ErrorCode);

            var docOld5 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: vieja, textoExtraido: "texto");
            var confirmar = await servicio.ConfirmarAsync(docOld5.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m, IdLote = 1 });
            Assert.Equal("DOCUMENTO_EXPIRADO", confirmar.ErrorCode);

            // Un pendiente reciente no expira.
            var docNuevo = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente,
                registrationDate: TimeHelper.GetArgentinaTime(), textoExtraido: "texto");
            var obtenerNuevo = await servicio.ObtenerAsync(docNuevo.Id);
            Assert.Equal("Pendiente", obtenerNuevo.Data!.Estado);

            // Configuración inválida de expiración usa 24 h.
            var configInvalida = CrearServicio(configuration: Config(("DocumentoIA:ExpiracionHoras", "abc")));
            var doc24 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente, registrationDate: TimeHelper.GetArgentinaTime().AddHours(-25));
            var r24 = await configInvalida.ObtenerAsync(doc24.Id);
            Assert.Equal("Error", r24.Data!.Estado);
        }

        [Fact]
        public async Task ListarYObtener_ConBorradorJsonInvalidoYNoEncontrado()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            DbContext.ChangeTracker.Clear();
            var tracked = await DbContext.DocumentosExtraidos.SingleAsync(d => d.Id == doc.Id);
            tracked.BorradorJson = "{no-es-json";
            await DbContext.SaveChangesAsync();

            var servicio = CrearServicio();
            var obtener = await servicio.ObtenerAsync(doc.Id);
            Assert.True(obtener.Success);
            Assert.Null(obtener.Data!.Borrador);

            var noEncontrado = await servicio.ObtenerAsync(9999);
            Assert.Equal("NOT_FOUND", noEncontrado.ErrorCode);
            var listar = await servicio.ListarAsync();
            Assert.True(listar.Success);
            Assert.Single(listar.Data!);
        }

        // ============================================================
        // Aislamiento entre licencias
        // ============================================================

        [Fact]
        public async Task ListarObtenerYOperaciones_AisladasPorLicencia()
        {
            await SembrarBaseAsync();
            await SembrarPlanYLicenciaAsync(2, 2, permiteIA: true, cupoIAMes: null);
            var doc1 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var doc2 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, idLicencia: 2);
            await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, idLicencia: 2);

            var servicio1 = CrearServicio();
            var lista1 = await servicio1.ListarAsync();
            Assert.Single(lista1.Data!);
            Assert.Equal(doc1.Id, lista1.Data![0].Id);

            using (TenantAccessor.BeginScope(new TenantScope(2, 2, 2, "user2", esSuperAdmin: false)))
            {
                var servicio2 = CrearServicio(userContext: CrearUserContext(2, 2, 2));
                var lista2 = await servicio2.ListarAsync();
                Assert.Equal(2, lista2.Data!.Count);
                Assert.DoesNotContain(lista2.Data!, d => d.Id == doc1.Id);
                Assert.Equal("NOT_FOUND", (await servicio2.ObtenerAsync(doc1.Id)).ErrorCode);
                Assert.Equal("NOT_FOUND", (await servicio2.ConfirmarAsync(doc1.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m })).ErrorCode);
                Assert.Equal("NOT_FOUND", (await servicio2.CancelarAsync(doc1.Id)).ErrorCode);
                Assert.Equal("NOT_FOUND", (await servicio2.ReintentarAsync(doc1.Id)).ErrorCode);
                Assert.Equal("NOT_FOUND", (await servicio2.ProcesarAsync(doc1.Id)).ErrorCode);

                // Subida en licencia 2 asigna su IdLicencia.
                var provider = new FakeIAProvider
                {
                    Extraer = (_, _, _, _, _) => Task.FromResult(
                        OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
                };
                var servicio2Upload = CrearServicio(provider: provider, userContext: CrearUserContext(2, 2, 2));
                var upload2 = await servicio2Upload.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), null);
                Assert.True(upload2.Success, upload2.ErrorMessage);

                using (TenantAccessor.BeginSystemScope("assert doc licencia"))
                {
                    var docLic2 = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == upload2.Data!.Id);
                    Assert.Equal(2, docLic2.IdLicencia);
                }
            }

            var docOtro = doc2.Id;
            Assert.True(docOtro > 0);
        }

        // ============================================================
        // Cancelar
        // ============================================================

        [Fact]
        public async Task Cancelar_EstadosYNoEncontrado()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var procesado = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var cancelado = await servicio.CancelarAsync(procesado.Id);
            Assert.True(cancelado.Success, cancelado.ErrorMessage);
            Assert.Equal("Cancelado", cancelado.Data!.Estado);
            Assert.Null(cancelado.Data.Error);
            DbContext.ChangeTracker.Clear();
            var doc = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == procesado.Id);
            Assert.Equal(EstadoDocumentoExtraido.Cancelado, doc.Estado);

            var yaCancelado = await servicio.CancelarAsync(procesado.Id);
            Assert.False(yaCancelado.Success);
            Assert.Equal("VALIDATION_ERROR", yaCancelado.ErrorCode);

            var confirmado = await CrearDocumentoAsync(EstadoDocumentoExtraido.Confirmado);
            var cancelarConfirmado = await servicio.CancelarAsync(confirmado.Id);
            Assert.False(cancelarConfirmado.Success);
            Assert.Contains("confirmado", cancelarConfirmado.ErrorMessage);

            var error = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, error: "fallo");
            var cancelarError = await servicio.CancelarAsync(error.Id);
            Assert.True(cancelarError.Success);
            Assert.Equal("Cancelado", cancelarError.Data!.Estado);

            var noEncontrado = await servicio.CancelarAsync(9999);
            Assert.Equal("NOT_FOUND", noEncontrado.ErrorCode);
        }

        // ============================================================
        // Confirmar: análisis de suelo
        // ============================================================

        [Fact]
        public async Task Confirmar_AnalisisSuelo_CreaEntidadYMarcaConfirmado()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var servicio = CrearServicio();

            var borradorEditado = ExtraccionAnalisis(6.8m).Borrador;
            borradorEditado.IdLote = null;
            borradorEditado.LoteNombre = "Lote 3";
            borradorEditado.Laboratorio = "Lab Norte";

            var result = await servicio.ConfirmarAsync(doc.Id, borradorEditado);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Confirmado", result.Data!.Estado);
            Assert.Equal("AnalisisSuelo", result.Data.TipoDocumento);
            Assert.Equal(doc.Id, result.Data.IdDocumento);
            Assert.NotNull(result.Data.IdEntidadResultado);
            Assert.True(result.Data.IdEntidadResultado!.Value > 0);
            Assert.Null(result.Data.IdGasto);

            var analisis = await DbContext.AnalisisSuelos.AsNoTracking()
                .SingleAsync(a => a.Id == result.Data.IdEntidadResultado.Value);
            Assert.Equal(6.8m, analisis.PH);
            Assert.Equal(2.1m, analisis.MateriaOrganica);
            Assert.Equal("Franco", analisis.Textura);
            Assert.Equal(1, analisis.IdLote);
            Assert.Equal(1, analisis.IdCampania);
            Assert.Equal(1, analisis.IdTipoActividad);
            Assert.Equal(1, analisis.IdCicloCultivo);
            Assert.Equal(1, analisis.IdLaboratorio);
            Assert.Equal((int)Monedas.Peso, analisis.IdMoneda);
            Assert.Equal(1, analisis.IdUsuario);
            Assert.Equal(1, analisis.IdLicencia);
            Assert.Equal(new DateTime(2026, 12, 1), analisis.Fecha);

            DbContext.ChangeTracker.Clear();
            var docGuardado = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
            Assert.Equal(EstadoDocumentoExtraido.Confirmado, docGuardado.Estado);
            Assert.Equal(analisis.Id, docGuardado.IdEntidadResultado);
            Assert.Contains("6.8", docGuardado.BorradorJson);
            Assert.Null(docGuardado.Error);
            Assert.Empty(await DbContext.ComprasProducto.AsNoTracking().ToListAsync());
        }

        [Fact]
        public async Task Confirmar_AnalisisSuelo_LaboratorioDesconocidoYMonedaDolarSinUsuarioYFechaNull()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var servicio = CrearServicio(userContext: CrearUserContext(1, 1, usuario: 0, moneda: Monedas.DolarOficial));

            var borrador = new DocumentoBorradorDto
            {
                TipoDocumento = "AnalisisSuelo",
                IdLote = 1,
                PH = 6m,
                Laboratorio = "Lab Desconocido",
                Fecha = null,
                Observacion = "Obs"
            };

            var result = await servicio.ConfirmarAsync(doc.Id, borrador);

            Assert.True(result.Success, result.ErrorMessage);
            var analisis = await DbContext.AnalisisSuelos.AsNoTracking().SingleAsync();
            Assert.Null(analisis.IdLaboratorio);
            Assert.Contains("Laboratorio: Lab Desconocido - Obs", analisis.Observacion);
            Assert.Equal((int)Monedas.DolarOficial, analisis.IdMoneda);
            Assert.Null(analisis.IdUsuario);
            Assert.True((TimeHelper.GetArgentinaTime() - analisis.Fecha).Duration() < TimeSpan.FromMinutes(5));
        }

        [Fact]
        public async Task Confirmar_AnalisisSuelo_ValidacionesDeCamposYLote()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, Nombre = "Lote 3", IdCampo = 1, IdCampania = 1 });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 1, Nombre = "Lote Sin Ciclo", IdCampo = 1, IdCampania = 1 });
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var servicio = CrearServicio();

            var nulo = await servicio.ConfirmarAsync(doc.Id, null!);
            Assert.Equal("VALIDATION_ERROR", nulo.ErrorCode);

            var tipoInvalido = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "Otro", PH = 6m });
            Assert.Equal("VALIDATION_ERROR", tipoInvalido.ErrorCode);
            Assert.Contains("tipo de documento", tipoInvalido.ErrorMessage);

            var sinDatos = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1 });
            Assert.Equal("VALIDATION_ERROR", sinDatos.ErrorCode);
            Assert.Contains("al menos un parámetro", sinDatos.ErrorMessage);

            var phAlto = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 15m });
            Assert.Equal("VALIDATION_ERROR", phAlto.ErrorCode);
            Assert.Contains("pH", phAlto.ErrorMessage);

            var negativo = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m, MateriaOrganica = -1m });
            Assert.Equal("VALIDATION_ERROR", negativo.ErrorCode);
            Assert.Contains("negativos", negativo.ErrorMessage);

            var texturaLarga = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m, Textura = new string('x', 51) });
            Assert.Equal("VALIDATION_ERROR", texturaLarga.ErrorCode);
            Assert.Contains("textura", texturaLarga.ErrorMessage);

            var obsLarga = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m, Observacion = new string('o', 4001) });
            Assert.Equal("VALIDATION_ERROR", obsLarga.ErrorCode);
            Assert.Contains("observación", obsLarga.ErrorMessage);

            var sinLote = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Equal("VALIDATION_ERROR", sinLote.ErrorCode);
            Assert.Contains("Seleccioná un lote", sinLote.ErrorMessage);

            var loteInexistente = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 999, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", loteInexistente.ErrorCode);
            Assert.Contains("no existe", loteInexistente.ErrorMessage);

            var nombreNoEncontrado = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", LoteNombre = "No existe", PH = 6m });
            Assert.Equal("VALIDATION_ERROR", nombreNoEncontrado.ErrorCode);

            var nombreAmbig = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", LoteNombre = "Lote 3", PH = 6m });
            Assert.Equal("VALIDATION_ERROR", nombreAmbig.ErrorCode);
            Assert.Contains("más de un lote", nombreAmbig.ErrorMessage);

            var sinCiclo = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 3, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", sinCiclo.ErrorCode);
            Assert.Contains("ciclo de cultivo activo", sinCiclo.ErrorMessage);

            // El documento sigue Procesado tras los intentos fallidos.
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoDocumentoExtraido.Procesado, (await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == doc.Id)).Estado);
            // Resolución por nombre único funciona.
            DbContext.ChangeTracker.Clear();
            DbContext.Lotes.RemoveRange(DbContext.Lotes.Where(l => l.Id == 2));
            await DbContext.SaveChangesAsync();
            var porNombre = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", LoteNombre = "lote 3", PH = 6m });
            Assert.True(porNombre.Success, porNombre.ErrorMessage);
        }

        [Fact]
        public async Task Confirmar_AnalisisSuelo_CampaniaFinalizadaOSinTipoActividadYSinCiclo()
        {
            await SembrarBaseAsync(estadoCampania: EstadosCamapaña.Finalizada);
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var servicio = CrearServicio();

            var finalizada = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", finalizada.ErrorCode);
            Assert.Contains("finalizada o cancelada", finalizada.ErrorMessage);

            await AddTestDataAsync(new Campania
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Otra",
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            var servicioOtraCampania = CrearServicio(userContext: CrearUserContext(1, 2));
            var sinCiclo = await servicioOtraCampania.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", sinCiclo.ErrorCode);

            // Sin campaña activa.
            var servicioSinCampania = CrearServicio(userContext: CrearUserContext(1, null));
            var sinCampania = await servicioSinCampania.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", sinCampania.ErrorCode);
            Assert.Contains("campaña activa", sinCampania.ErrorMessage);

            // Campaña activa inexistente en la licencia.
            var servicioCampaniaInexistente = CrearServicio(userContext: CrearUserContext(1, 99));
            var campaniaInexistente = await servicioCampaniaInexistente.ConfirmarAsync(doc.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });
            Assert.Equal("VALIDATION_ERROR", campaniaInexistente.ErrorCode);
            Assert.Contains("no existe", campaniaInexistente.ErrorMessage);
        }

        [Fact]
        public async Task Confirmar_AnalisisSuelo_SinTipoActividadConfigurado()
        {
            await SembrarBaseAsync(seedTipoActividad: false);
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            var servicio = CrearServicio();

            var result = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto
            {
                TipoDocumento = "AnalisisSuelo",
                IdLote = 1,
                PH = 6m
            });

            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("tipo de actividad", result.ErrorMessage);
        }

        // ============================================================
        // Confirmar: remito
        // ============================================================

        [Fact]
        public async Task Confirmar_Remito_CreaCompraGastoYStockYMarcaConfirmado()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, tipoDocumento: "Remito",
                borrador: ExtraccionRemito().Borrador);
            var servicio = CrearServicio();

            var borrador = new DocumentoBorradorDto
            {
                TipoDocumento = "Remito",
                Proveedor = "Agro",
                NumeroRemito = "R-1",
                Fecha = new DateOnly(2026, 12, 10),
                ProductoTexto = "Glifosato",
                Cantidad = 10m,
                PrecioUnitario = null,
                Total = 1200m,
                Moneda = "ARS",
                Observacion = "Compra remito"
            };

            var result = await servicio.ConfirmarAsync(doc.Id, borrador);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Confirmado", result.Data!.Estado);
            Assert.Equal("Remito", result.Data.TipoDocumento);
            Assert.NotNull(result.Data.IdEntidadResultado);
            Assert.NotNull(result.Data.IdGasto);

            var compra = await DbContext.ComprasProducto
                .Include(c => c.Detalles)
                .AsNoTracking()
                .SingleAsync(c => c.Id == result.Data.IdEntidadResultado!.Value);
            Assert.Equal(1, compra.IdLicencia);
            Assert.Equal(1, compra.IdCampania);
            Assert.Equal(1, compra.IdDeposito);
            Assert.Equal("Agro", compra.Proveedor);
            Assert.Equal("R-1", compra.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 10), compra.Fecha);
            Assert.Equal(new DateOnly(2026, 12, 10), compra.FechaRemito);
            Assert.Equal(120m, compra.Detalles.Single().PrecioUnitario);
            Assert.Equal(1200m, compra.Total);
            Assert.Equal(result.Data.IdGasto, compra.IdGasto);

            var gasto = await DbContext.Gastos.AsNoTracking().SingleAsync(g => g.Id == result.Data.IdGasto!.Value);
            Assert.Equal(TipoGastoEnum.Insumos, gasto.TipoGasto);
            Assert.Equal(1200m, gasto.Costo);

            var stock = await DbContext.StocksProductoDeposito.AsNoTracking().SingleAsync(s => s.IdProducto == 1 && s.IdDeposito == 1);
            Assert.Equal(10m, stock.Cantidad);
            Assert.True(await DbContext.MovimientosStock.AsNoTracking().AnyAsync(m => m.IdProducto == 1));

            DbContext.ChangeTracker.Clear();
            var docGuardado = await DbContext.DocumentosExtraidos.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
            Assert.Equal(EstadoDocumentoExtraido.Confirmado, docGuardado.Estado);
            Assert.Equal(compra.Id, docGuardado.IdEntidadResultado);
        }

        [Fact]
        public async Task Confirmar_Remito_ResuelvePorIdYDepositoUnicoYMonedaUsdYFechaNull()
        {
            await SembrarBaseAsync();
            // Segundo depósito sin predeterminado: se elimina el predeterminado y queda uno solo.
            DbContext.ChangeTracker.Clear();
            DbContext.Depositos.RemoveRange(DbContext.Depositos);
            await DbContext.SaveChangesAsync();
            await AddTestDataAsync(new Deposito
            {
                Id = 5,
                IdLicencia = 1,
                Nombre = "Único",
                EsPredeterminado = false,
                Activo = true
            });
            // Segundo producto con nombre distinto.
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Urea",
                Tipo = TipoProductoStockEnum.Fertilizante,
                Activo = true
            });

            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, tipoDocumento: "Remito",
                borrador: ExtraccionRemito().Borrador);
            var servicio = CrearServicio();

            var result = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto
            {
                TipoDocumento = "",
                IdProducto = 2,
                Cantidad = 5m,
                PrecioUnitario = 200m,
                Moneda = "USD",
                Proveedor = "",
                NumeroRemito = "",
                NumeroComprobante = "",
                Observacion = "",
                Fecha = null
            });

            Assert.True(result.Success, result.ErrorMessage);
            var compra = await DbContext.ComprasProducto
                .Include(c => c.Detalles)
                .AsNoTracking()
                .SingleAsync(c => c.Id == result.Data!.IdEntidadResultado!.Value);
            Assert.Equal(5, compra.IdDeposito);
            Assert.Equal((int)Monedas.DolarOficial, compra.IdMoneda);
            Assert.Null(compra.Proveedor);
            Assert.Null(compra.NumeroRemito);
            Assert.Null(compra.FechaRemito);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), compra.Fecha);
            Assert.Equal(2, compra.Detalles.Single().IdProducto);
        }

        [Fact]
        public async Task Confirmar_Remito_ValidacionesDeCamposProductoDepositoYMoneda()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, tipoDocumento: "Remito",
                borrador: ExtraccionRemito().Borrador);
            var servicio = CrearServicio();

            DocumentoBorradorDto Base() => new()
            {
                TipoDocumento = "Remito",
                IdProducto = 1,
                Cantidad = 1m,
                PrecioUnitario = 10m,
                Moneda = "ARS",
                IdDeposito = 1
            };

            var sinProducto = await servicio.ConfirmarAsync(doc.Id, Base() with { IdProducto = null });
            Assert.Equal("VALIDATION_ERROR", sinProducto.ErrorCode);
            Assert.Contains("Seleccioná un producto", sinProducto.ErrorMessage);

            var productoInexistente = await servicio.ConfirmarAsync(doc.Id, Base() with { IdProducto = 999 });
            Assert.Equal("VALIDATION_ERROR", productoInexistente.ErrorCode);
            Assert.Contains("no existe", productoInexistente.ErrorMessage);

            var textoNoEncontrado = await servicio.ConfirmarAsync(doc.Id, Base() with { IdProducto = null, ProductoTexto = "Inexistente" });
            Assert.Equal("VALIDATION_ERROR", textoNoEncontrado.ErrorCode);
            Assert.Contains("No se encontró el producto", textoNoEncontrado.ErrorMessage);

            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Glifosato Plus",
                Tipo = TipoProductoStockEnum.Agroquimico,
                Activo = true
            });
            var textoAmbig = await servicio.ConfirmarAsync(doc.Id, Base() with { IdProducto = null, ProductoTexto = "Glifosato" });
            Assert.Equal("VALIDATION_ERROR", textoAmbig.ErrorCode);
            Assert.Contains("varios productos", textoAmbig.ErrorMessage);

            var cantidadCero = await servicio.ConfirmarAsync(doc.Id, Base() with { Cantidad = 0m });
            Assert.Equal("VALIDATION_ERROR", cantidadCero.ErrorCode);
            Assert.Contains("cantidad", cantidadCero.ErrorMessage);

            var precioNegativo = await servicio.ConfirmarAsync(doc.Id, Base() with { PrecioUnitario = -1m });
            Assert.Equal("VALIDATION_ERROR", precioNegativo.ErrorCode);
            Assert.Contains("precio unitario", precioNegativo.ErrorMessage);

            var sinPrecio = await servicio.ConfirmarAsync(doc.Id, Base() with { PrecioUnitario = null, Total = null });
            Assert.Equal("VALIDATION_ERROR", sinPrecio.ErrorCode);
            Assert.Contains("precio unitario", sinPrecio.ErrorMessage);

            var monedaInvalida = await servicio.ConfirmarAsync(doc.Id, Base() with { Moneda = "EUR" });
            Assert.Equal("VALIDATION_ERROR", monedaInvalida.ErrorCode);
            Assert.Contains("moneda", monedaInvalida.ErrorMessage);

            var depositoInexistente = await servicio.ConfirmarAsync(doc.Id, Base() with { IdDeposito = 999 });
            Assert.Equal("VALIDATION_ERROR", depositoInexistente.ErrorCode);
            Assert.Contains("depósito", depositoInexistente.ErrorMessage);

            var proveedorLargo = await servicio.ConfirmarAsync(doc.Id, Base() with { Proveedor = new string('p', 201) });
            Assert.Equal("VALIDATION_ERROR", proveedorLargo.ErrorCode);
            Assert.Contains("proveedor", proveedorLargo.ErrorMessage);

            var remitoLargo = await servicio.ConfirmarAsync(doc.Id, Base() with { NumeroRemito = new string('r', 101) });
            Assert.Equal("VALIDATION_ERROR", remitoLargo.ErrorCode);
            Assert.Contains("remito", remitoLargo.ErrorMessage);

            var comprobanteLargo = await servicio.ConfirmarAsync(doc.Id, Base() with { NumeroComprobante = new string('c', 101) });
            Assert.Equal("VALIDATION_ERROR", comprobanteLargo.ErrorCode);
            Assert.Contains("comprobante", comprobanteLargo.ErrorMessage);

            var obsLarga = await servicio.ConfirmarAsync(doc.Id, Base() with { Observacion = new string('o', 501) });
            Assert.Equal("VALIDATION_ERROR", obsLarga.ErrorCode);
            Assert.Contains("observación", obsLarga.ErrorMessage);

            // Depósito sin predeterminado y múltiples opciones.
            await AddTestDataAsync(new Deposito { Id = 2, IdLicencia = 1, Nombre = "Otro", Activo = true, EsPredeterminado = false });
            DbContext.ChangeTracker.Clear();
            var depositoDefault = await DbContext.Depositos.SingleAsync(d => d.Id == 1);
            depositoDefault.EsPredeterminado = false;
            await DbContext.SaveChangesAsync();
            var sinDepositoDefault = await servicio.ConfirmarAsync(doc.Id, Base() with { IdDeposito = null });
            Assert.Equal("VALIDATION_ERROR", sinDepositoDefault.ErrorCode);
            Assert.Contains("Seleccioná un depósito", sinDepositoDefault.ErrorMessage);

            // La compra falla si la campaña está finalizada.
            var doc2 = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, tipoDocumento: "Remito",
                borrador: ExtraccionRemito().Borrador);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.SingleAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            await DbContext.SaveChangesAsync();
            var campaniaFinalizada = await servicio.ConfirmarAsync(doc2.Id, Base() with { IdDeposito = 1 });
            Assert.False(campaniaFinalizada.Success);
            Assert.Contains("finalizada o cancelada", campaniaFinalizada.ErrorMessage);
        }

        // ============================================================
        // Confirmar: estados inválidos
        // ============================================================

        [Fact]
        public async Task Confirmar_EstadosNoProcesadosYNoEncontrado()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var pendiente = await CrearDocumentoAsync(EstadoDocumentoExtraido.Pendiente,
                registrationDate: TimeHelper.GetArgentinaTime());
            var rPendiente = await servicio.ConfirmarAsync(pendiente.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Equal("VALIDATION_ERROR", rPendiente.ErrorCode);
            Assert.Contains("todavía no fue procesado", rPendiente.ErrorMessage);

            var confirmado = await CrearDocumentoAsync(EstadoDocumentoExtraido.Confirmado);
            var rConfirmado = await servicio.ConfirmarAsync(confirmado.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Contains("ya fue confirmado", rConfirmado.ErrorMessage);

            var cancelado = await CrearDocumentoAsync(EstadoDocumentoExtraido.Cancelado);
            var rCancelado = await servicio.ConfirmarAsync(cancelado.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Contains("cancelado", rCancelado.ErrorMessage);

            var error = await CrearDocumentoAsync(EstadoDocumentoExtraido.Error, error: "fallo");
            var rError = await servicio.ConfirmarAsync(error.Id, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Contains("error de extracción", rError.ErrorMessage);

            var noEncontrado = await servicio.ConfirmarAsync(9999, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m });
            Assert.Equal("NOT_FOUND", noEncontrado.ErrorCode);

            // Tipo de documento inválido cuando tampoco el documento tiene tipo válido.
            var sinTipo = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, tipoDocumento: "Otro");
            var rSinTipo = await servicio.ConfirmarAsync(sinTipo.Id, new DocumentoBorradorDto { TipoDocumento = "" });
            Assert.Equal("VALIDATION_ERROR", rSinTipo.ErrorCode);
            Assert.Contains("tipo de documento", rSinTipo.ErrorMessage);
        }

        [Fact]
        public async Task Confirmar_ErrorDeNegocioDeActividad_PropagaMensaje()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(EstadoDocumentoExtraido.Procesado, borrador: ExtraccionAnalisis().Borrador);
            // Lote de otra licencia no visible.
            await AddTestDataAsync(new Lote { Id = 50, IdLicencia = 2, Nombre = "Ajeno", IdCampo = 99, IdCampania = 99 });
            var servicio = CrearServicio();

            var result = await servicio.ConfirmarAsync(doc.Id, new DocumentoBorradorDto
            {
                TipoDocumento = "AnalisisSuelo",
                IdLote = 50,
                PH = 6m
            });

            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Errores de base de datos
        // ============================================================

        [Fact]
        public async Task Operaciones_CuandoFallaBase_DevuelvenDatabaseError()
        {
            await SembrarBaseAsync();
            var provider = new FakeIAProvider
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis())),
                ExtraerTexto = (_, _, _) => Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
            };
            var servicio = CrearServicio(provider: provider);
            DbContext.Dispose();

            Assert.Equal("DATABASE_ERROR", (await servicio.ListarAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.ObtenerAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.ProcesarAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.ReintentarAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.CancelarAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.ConfirmarAsync(1, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m })).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.SubirYProcesarAsync("a.txt", "text/plain", TextoBytes("ph: 6"), null)).ErrorCode);
        }
    }

    public class Fase2DocumentoIAProviderTests
    {
        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
            public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;
            public HttpRequestMessage? UltimoRequest { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                UltimoRequest = request;
                return Task.FromResult(_handler(request));
            }
        }

        private sealed class StubHttpFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubHttpFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new HttpClient(_handler, disposeHandler: false);
        }

        private static IConfiguration Config(params (string Clave, string? Valor)[] valores)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Clave, v.Valor)))
                .Build();
        }

        private static DocumentoIAProviderService CrearServicio(
            IConfiguration? config = null,
            HttpMessageHandler? handler = null)
        {
            return new DocumentoIAProviderService(
                config ?? Config(),
                new StubHttpFactory(handler ?? new StubHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK))),
                NullLogger<DocumentoIAProviderService>.Instance);
        }

        private static HttpResponseMessage RespuestaChat(string content)
        {
            var json = JsonSerializer.Serialize(new
            {
                choices = new[] { new { message = new { content } } }
            });
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private static string ContenidoExtraccion(string tipoDocumento, object borrador)
        {
            return JsonSerializer.Serialize(new
            {
                tipoDocumento,
                textoExtraido = "texto extraído",
                borrador
            });
        }

        [Fact]
        public void ConfiguracionYPropiedades_DefaultsYValoresPersonalizados()
        {
            var porDefecto = CrearServicio();
            Assert.True(porDefecto.Habilitado);
            Assert.False(porDefecto.ProveedorRemotoConfigurado);
            Assert.Equal(5 * 1024 * 1024, porDefecto.MaxBytes);
            Assert.Equal(30, porDefecto.TimeoutSeconds);

            var personalizado = CrearServicio(Config(
                ("DocumentoIA:Habilitado", "false"),
                ("DocumentoIA:MaxBytes", "2048"),
                ("IA:Habilitado", "true"),
                ("IA:TimeoutSeconds", "12"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "secreta"),
                ("IA:Modelo", "modelo-x")
            ));
            Assert.False(personalizado.Habilitado);
            Assert.True(personalizado.ProveedorRemotoConfigurado);
            Assert.Equal(2048, personalizado.MaxBytes);
            Assert.Equal(12, personalizado.TimeoutSeconds);

            var iaDeshabilitada = CrearServicio(Config(
                ("IA:Habilitado", "false"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "secreta")
            ));
            Assert.False(iaDeshabilitada.ProveedorRemotoConfigurado);
            var sinApiKey = CrearServicio(Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1")
            ));
            Assert.False(sinApiKey.ProveedorRemotoConfigurado);

            var invalido = CrearServicio(Config(
                ("DocumentoIA:MaxBytes", "abc"),
                ("IA:TimeoutSeconds", "-5"),
                ("IA:BaseUrl", "   "),
                ("IA:Modelo", " ")
            ));
            Assert.Equal(5 * 1024 * 1024, invalido.MaxBytes);
            Assert.Equal(30, invalido.TimeoutSeconds);
            Assert.False(invalido.ProveedorRemotoConfigurado);
        }

        [Fact]
        public async Task ExtraerLocal_AnalisisSueloYRemitoYAutoDeteccion()
        {
            var servicio = CrearServicio();
            var textoAnalisis =
                "pH: 6,5\nMateria orgánica: 2,1%\nN: 12\nP: 15\nK: 120\nCE: 0,8\nCIC: 18\n" +
                "Textura: Franco\nLaboratorio: Lab Norte\nFecha: 10/12/2026\nLote: Lote 3\nProfundidad: 20 cm";
            var analisis = await servicio.ExtraerAsync("analisis.txt", "text/plain", Encoding.UTF8.GetBytes(textoAnalisis), null);

            Assert.True(analisis.Success, analisis.ErrorMessage);
            Assert.Equal("AnalisisSuelo", analisis.Data!.TipoDocumento);
            Assert.Equal(6.5m, analisis.Data.Borrador.PH);
            Assert.Equal(2.1m, analisis.Data.Borrador.MateriaOrganica);
            Assert.Equal(12m, analisis.Data.Borrador.Nitrogeno);
            Assert.Equal(15m, analisis.Data.Borrador.Fosforo);
            Assert.Equal(120m, analisis.Data.Borrador.Potasio);
            Assert.Equal(0.8m, analisis.Data.Borrador.ConductividadElectrica);
            Assert.Equal(18m, analisis.Data.Borrador.CIC);
            Assert.Equal("Franco", analisis.Data.Borrador.Textura);
            Assert.Equal("Lab Norte", analisis.Data.Borrador.Laboratorio);
            Assert.Equal(new DateOnly(2026, 12, 10), analisis.Data.Borrador.Fecha);
            Assert.Equal("Lote 3", analisis.Data.Borrador.LoteNombre);
            Assert.Equal(20m, analisis.Data.Borrador.ProfundidadCm);
            Assert.Equal(1m, analisis.Data.Borrador.Confianza);
            Assert.Empty(analisis.Data.Borrador.Advertencias);
            Assert.Equal(textoAnalisis, analisis.Data.TextoExtraido);

            var textoRemito =
                "Proveedor: Agro Sur\nRemito N°: 0001-123\nFecha: 2026-12-11\nProducto: Urea\n" +
                "Cantidad: 20\nPrecio unitario: 150,50\nTotal: 3.010,00\nMoneda: usd\nObservación: entregado";
            var remito = await servicio.ExtraerAsync("remito.txt", "text/plain", Encoding.UTF8.GetBytes(textoRemito), null);

            Assert.True(remito.Success, remito.ErrorMessage);
            Assert.Equal("Remito", remito.Data!.TipoDocumento);
            Assert.Equal("Agro Sur", remito.Data.Borrador.Proveedor);
            Assert.Equal("0001-123", remito.Data.Borrador.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 11), remito.Data.Borrador.Fecha);
            Assert.Equal("Urea", remito.Data.Borrador.ProductoTexto);
            Assert.Equal(20m, remito.Data.Borrador.Cantidad);
            Assert.Equal(150.5m, remito.Data.Borrador.PrecioUnitario);
            Assert.Equal(3010m, remito.Data.Borrador.Total);
            Assert.Equal("USD", remito.Data.Borrador.Moneda);
            Assert.Equal("entregado", remito.Data.Borrador.Observacion);
            Assert.Equal(1m, remito.Data.Borrador.Confianza);

            // Auto-detección por factura y por suelo; CSV con separador punto y coma.
            var factura = await servicio.ExtraerAsync("f.csv", "text/csv",
                Encoding.UTF8.GetBytes("Factura;Proveedor: X;Producto: Y;Cantidad: 2;Precio: 10"), null);
            Assert.True(factura.Success, factura.ErrorMessage);
            Assert.Equal("Remito", factura.Data!.TipoDocumento);

            var csv = await servicio.ExtraerAsync("a.csv", "text/csv",
                Encoding.UTF8.GetBytes("ph;6,5\nmo;2,1"), null);
            Assert.True(csv.Success, csv.ErrorMessage);
            Assert.Equal("AnalisisSuelo", csv.Data!.TipoDocumento);
            Assert.Equal(6.5m, csv.Data.Borrador.PH);
            Assert.Equal(2.1m, csv.Data.Borrador.MateriaOrganica);

            // Fechas con guiones y número con formato inglés.
            var variantes = await servicio.ExtraerAsync("v.txt", "text/plain",
                Encoding.UTF8.GetBytes("pH: 1234.56\nFecha: 11-12-2026\nMateria organica: alto\nNo colon\nN: 1.234,5\nP: -2\nK: abc"),
                "AnalisisSuelo");
            Assert.True(variantes.Success, variantes.ErrorMessage);
            Assert.Equal(1234.56m, variantes.Data!.Borrador.PH);
            Assert.Equal(new DateOnly(2026, 12, 11), variantes.Data.Borrador.Fecha);
            Assert.Null(variantes.Data.Borrador.MateriaOrganica);
            Assert.Equal(1234.5m, variantes.Data.Borrador.Nitrogeno);
            Assert.Equal(-2m, variantes.Data.Borrador.Fosforo);
            Assert.Null(variantes.Data.Borrador.Potasio);
        }

        [Fact]
        public async Task ExtraerLocal_ErroresYRamificaciones()
        {
            var servicio = CrearServicio();

            var pdf = await servicio.ExtraerAsync("a.pdf", "application/pdf", new byte[] { 0x25, 0x50, 0x44, 0x46 }, null);
            Assert.Equal("PROVEEDOR_NO_CONFIGURADO", pdf.ErrorCode);

            var sinTipo = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("hola mundo"), null);
            Assert.Equal("TIPO_DOCUMENTO_NO_RECONOCIDO", sinTipo.ErrorCode);

            var sinDatos = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("pH:\nTextura:"), "AnalisisSuelo");
            Assert.Equal("EXTRACCION_SIN_DATOS", sinDatos.ErrorCode);

            var tipoInvalido = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6"), "Otro");
            Assert.Equal("VALIDATION_ERROR", tipoInvalido.ErrorCode);

            var utf8 = await servicio.ExtraerAsync("a.txt", "text/plain", new byte[] { 0xFF, 0xFE }, null);
            Assert.Equal("ARCHIVO_INVALIDO", utf8.ErrorCode);

            var hash = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6\nlote: #3"), "AnalisisSuelo");
            Assert.True(hash.Success, hash.ErrorMessage);
            Assert.Equal("#3", hash.Data!.Borrador.LoteNombre);

            // Detección por extensión aunque contentType venga vacío.
            var porExtension = await servicio.ExtraerAsync("a.csv", "", Encoding.UTF8.GetBytes("Proveedor: Uno\nTotal: 10\nARS"), null);
            Assert.True(porExtension.Success, porExtension.ErrorMessage);
            Assert.Equal("ARS", porExtension.Data!.Borrador.Moneda);

            // USD detectado sin etiqueta de moneda.
            var usd = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("Remito: R1\nProducto: Y\nPrecio: 10 u$s"), null);
            Assert.True(usd.Success, usd.ErrorMessage);
            Assert.Equal("USD", usd.Data!.Borrador.Moneda);

            // Etiqueta de moneda alternativa EUR queda en mayúsculas.
            var eur = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("Remito: R1\nProducto: Y\nMoneda: eur"), null);
            Assert.True(eur.Success, eur.ErrorMessage);
            Assert.Equal("EUR", eur.Data!.Borrador.Moneda);

            // Sin moneda detectada.
            var sinMoneda = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("Remito: R1\nProducto: Y"), null);
            Assert.True(sinMoneda.Success);
            Assert.Null(sinMoneda.Data!.Borrador.Moneda);

            // Texto demasiado largo se acota a 10000.
            var largo = "pH: 6\n" + new string('x', 12000);
            var acotado = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes(largo), "AnalisisSuelo");
            Assert.True(acotado.Success);
            Assert.Equal(10000, acotado.Data!.TextoExtraido.Length);

            // Limpieza de espacios y truncado de textos de 200.
            var textos = await servicio.ExtraerAsync("a.txt", "text/plain",
                Encoding.UTF8.GetBytes("pH: 6\nLote:   Lote   3   \nTextura: " + new string('t', 250)), "AnalisisSuelo");
            Assert.True(textos.Success);
            Assert.Equal("Lote 3", textos.Data!.Borrador.LoteNombre);
            Assert.Equal(200, textos.Data.Borrador.Textura!.Length);

            // Advertencias cuando faltan campos.
            var incompleto = await servicio.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6"), "AnalisisSuelo");
            Assert.True(incompleto.Success);
            Assert.Contains(incompleto.Data!.Borrador.Advertencias, a => a.Contains("materia orgánica"));
            Assert.Contains(incompleto.Data.Borrador.Advertencias, a => a.Contains("lote"));
            var remitoIncompleto = await servicio.ExtraerAsync("r.txt", "text/plain", Encoding.UTF8.GetBytes("Remito: 1"), "Remito");
            Assert.True(remitoIncompleto.Success);
            Assert.Contains(remitoIncompleto.Data!.Borrador.Advertencias, a => a.Contains("producto"));

            // Deshabilitado.
            var deshabilitado = CrearServicio(Config(("DocumentoIA:Habilitado", "false")));
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO",
                (await deshabilitado.ExtraerAsync("a.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6"), null)).ErrorCode);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO",
                (await deshabilitado.ExtraerDesdeTextoAsync("pH: 6", null)).ErrorCode);
        }

        [Fact]
        public async Task ExtraerDesdeTexto_ValidaTextoYTipo()
        {
            var servicio = CrearServicio();
            var vacio = await servicio.ExtraerDesdeTextoAsync("   ", null);
            Assert.Equal("SIN_TEXTO", vacio.ErrorCode);

            var tipoInvalido = await servicio.ExtraerDesdeTextoAsync("pH: 6", "Otro");
            Assert.Equal("VALIDATION_ERROR", tipoInvalido.ErrorCode);

            var ok = await servicio.ExtraerDesdeTextoAsync("pH: 6\nTextura: Franco", null);
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal(6m, ok.Data!.Borrador.PH);
        }

        [Fact]
        public async Task ExtraerRemoto_ExitosoFencedYPeticionCorrecta()
        {
            var contenido = "```json" + ContenidoExtraccion("AnalisisSuelo", new
            {
                ph = 7.1,
                materiaOrganica = 3.2,
                textura = "Arcilloso",
                fecha = "2026-12-05",
                loteNombre = "Lote 9"
            }) + "```";
            string? metodo = null;
            string? uri = null;
            string? authScheme = null;
            string? authParam = null;
            string? body = null;
            var handler = new StubHttpMessageHandler(request =>
            {
                metodo = request.Method.Method;
                uri = request.RequestUri!.AbsoluteUri;
                authScheme = request.Headers.Authorization?.Scheme;
                authParam = request.Headers.Authorization?.Parameter;
                body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return RespuestaChat(contenido);
            });
            var provider = CrearServicio(Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1/"),
                ("IA:ApiKey", "clave-secreta"),
                ("IA:Modelo", "modelo-x"),
                ("IA:TimeoutSeconds", "5")
            ), handler);

            var result = await provider.ExtraerAsync("analisis.pdf", "application/pdf", new byte[] { 1, 2, 3 }, null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("AnalisisSuelo", result.Data!.TipoDocumento);
            Assert.Equal(7.1m, result.Data.Borrador.PH);
            Assert.Equal("texto extraído", result.Data.TextoExtraido);
            Assert.Equal("POST", metodo);
            Assert.EndsWith("/chat/completions", uri);
            Assert.Equal("Bearer", authScheme);
            Assert.Equal("clave-secreta", authParam);
            Assert.Contains("modelo-x", body);
            Assert.Contains("response_format", body);
        }

        [Fact]
        public async Task ExtraerRemoto_RespuestasInvalidasYErrores()
        {
            IConfiguration ConfigRemota() => Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "test-key"));

            var borradorValido = new
            {
                proveedor = "Agro",
                productoTexto = "Urea",
                cantidad = 2
            };

            // Respuesta con tipo ausente pero tipo solicitado presente.
            var peticionTipo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat(JsonSerializer.Serialize(new { textoExtraido = "t", borrador = borradorValido }))));
            var sinTipo = await peticionTipo.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, "Remito");
            Assert.True(sinTipo.Success, sinTipo.ErrorMessage);
            Assert.Equal("Remito", sinTipo.Data!.TipoDocumento);
            Assert.Equal("t", sinTipo.Data.TextoExtraido);

            // Tipo y solicitado ausentes → inválida.
            var peticionSinTipo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat(JsonSerializer.Serialize(new { borrador = borradorValido }))));
            var sinTipoNinguno = await peticionSinTipo.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("RESPUESTA_IA_INVALIDA", sinTipoNinguno.ErrorCode);

            // Tipo inválido en respuesta.
            var peticionTipoMalo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat(ContenidoExtraccion("Otro", borradorValido))));
            Assert.Equal("RESPUESTA_IA_INVALIDA",
                (await peticionTipoMalo.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, "Remito")).ErrorCode);

            // JSON de contenido inválido.
            var peticionJsonMalo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => RespuestaChat("{no-json")));
            Assert.Equal("RESPUESTA_IA_INVALIDA",
                (await peticionJsonMalo.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, "Remito")).ErrorCode);

            // Borrador nulo / sin datos.
            var peticionSinDatos = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat(JsonSerializer.Serialize(new { tipoDocumento = "Remito", borrador = new { } }))));
            var sinDatos = await peticionSinDatos.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("EXTRACCION_SIN_DATOS", sinDatos.ErrorCode);

            var peticionBorradorNulo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat(JsonSerializer.Serialize(new { tipoDocumento = "Remito" }))));
            Assert.Equal("EXTRACCION_SIN_DATOS",
                (await peticionBorradorNulo.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null)).ErrorCode);

            // JSON raíz inválido.
            var peticionRaizMala = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => RespuestaChat("no-json")));
            Assert.Equal("RESPUESTA_IA_INVALIDA",
                (await peticionRaizMala.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null)).ErrorCode);

            // Envelope sin choices, choices vacío, sin content y content vacío.
            foreach (var envelope in new[]
            {
                "{}",
                "{\"choices\":[]}",
                "{\"choices\":[{\"message\":{}}]}",
                "{\"choices\":[{\"message\":{\"content\":\"   \"}}]}",
                "no-json"
            })
            {
                var provider = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(envelope, Encoding.UTF8, "application/json")
                }));
                var r = await provider.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
                Assert.Equal("RESPUESTA_IA_INVALIDA", r.ErrorCode);
            }

            // HTTP no exitoso.
            var http500 = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)));
            var r500 = await http500.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_ERROR", r500.ErrorCode);
            Assert.Contains("500", r500.ErrorMessage);

            // Excepción de conexión.
            var conexion = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                throw new HttpRequestException("sin red")));
            var rConexion = await conexion.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_ERROR", rConexion.ErrorCode);
            Assert.Contains("conectar", rConexion.ErrorMessage);

            // Timeout/cancelación.
            var timeout = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                throw new TaskCanceledException("timeout")));
            var rTimeout = await timeout.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_TIMEOUT", rTimeout.ErrorCode);

            // Excepción inesperada.
            var inesperada = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                throw new InvalidOperationException("raro")));
            var rInesperada = await inesperada.ExtraerAsync("r.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_ERROR", rInesperada.ErrorCode);
        }

        [Fact]
        public async Task ClasificarIntencion_RemotaYErrores()
        {
            var local = CrearServicio();
            var noConfigurado = await local.ClasificarIntencionAsync("stock bajo");
            Assert.Equal("PROVEEDOR_NO_CONFIGURADO", noConfigurado.ErrorCode);

            IConfiguration ConfigRemota() => Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "test-key"));
            var ok = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat("{\"intencion\":\"StockBajo\",\"loteReferencia\":\" Lote 3 \"}")));
            var rOk = await ok.ClasificarIntencionAsync("stock?");
            Assert.True(rOk.Success, rOk.ErrorMessage);
            Assert.Equal("StockBajo", rOk.Data!.Intencion);
            Assert.Equal("Lote 3", rOk.Data.LoteReferencia);

            var sinReferencia = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                RespuestaChat("{\"intencion\":\"Desconocida\",\"loteReferencia\":\"  \"}")));
            var rSinRef = await sinReferencia.ClasificarIntencionAsync("hola");
            Assert.True(rSinRef.Success);
            Assert.Null(rSinRef.Data!.LoteReferencia);

            var invalido = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => RespuestaChat("{no-json")));
            Assert.Equal("RESPUESTA_IA_INVALIDA", (await invalido.ClasificarIntencionAsync("x")).ErrorCode);

            var sinIntencion = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => RespuestaChat("{}")));
            Assert.Equal("RESPUESTA_IA_INVALIDA", (await sinIntencion.ClasificarIntencionAsync("x")).ErrorCode);

            var nulo = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ => RespuestaChat("null")));
            Assert.Equal("RESPUESTA_IA_INVALIDA", (await nulo.ClasificarIntencionAsync("x")).ErrorCode);

            var errorHttp = CrearServicio(ConfigRemota(), new StubHttpMessageHandler(_ =>
                new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway)));
            Assert.Equal("PROVEEDOR_ERROR", (await errorHttp.ClasificarIntencionAsync("x")).ErrorCode);
        }
    }
}
