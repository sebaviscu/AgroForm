using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    internal sealed class UnitOfWorkSavePersonalizado : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;
        private readonly Func<Task<int>> _save;

        public UnitOfWorkSavePersonalizado(IUnitOfWork inner, Func<Task<int>> save)
        {
            _inner = inner;
            _save = save;
        }

        public DbContext Context => _inner.Context;
        public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
        public Task<int> SaveAsync() => _save();
    }

    internal sealed class ProveedorDocumentoPrueba : IDocumentoIAProviderService
    {
        public bool Habilitado { get; set; } = true;
        public bool ProveedorRemotoConfigurado { get; set; }
        public int MaxBytes { get; set; } = 5 * 1024 * 1024;
        public int TimeoutSeconds { get; set; } = 30;

        public Func<string, string, byte[], string?, CancellationToken, Task<OperationResult<ResultadoExtraccionDocumentoDto>>>? Extraer { get; set; }
        public Func<string, string?, CancellationToken, Task<OperationResult<ResultadoExtraccionDocumentoDto>>>? ExtraerTexto { get; set; }
        public Func<string, CancellationToken, Task<OperationResult<ClasificacionAsistenteDto>>>? Clasificar { get; set; }

        public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
            string nombreArchivo,
            string tipoContenido,
            byte[] contenido,
            string? tipoDocumento,
            CancellationToken cancellationToken = default)
        {
            if (Extraer != null)
                return Extraer(nombreArchivo, tipoContenido, contenido, tipoDocumento, cancellationToken);

            return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                "sin proveedor", "PROVEEDOR_ERROR"));
        }

        public Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
            string texto,
            string? tipoDocumento,
            CancellationToken cancellationToken = default)
        {
            if (ExtraerTexto != null)
                return ExtraerTexto(texto, tipoDocumento, cancellationToken);

            return Task.FromResult(OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                "sin proveedor", "PROVEEDOR_ERROR"));
        }

        public Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
            string pregunta,
            CancellationToken cancellationToken = default)
        {
            if (Clasificar != null)
                return Clasificar(pregunta, cancellationToken);

            return Task.FromResult(OperationResult<ClasificacionAsistenteDto>.Failure(
                "sin proveedor", "PROVEEDOR_ERROR"));
        }
    }

    public class DocumentoExtraidoServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private static IConfiguration Config(params (string Clave, string? Valor)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Clave, v.Valor)))
                .Build();

        private static IUserContext CrearUsuario(int? licencia = 1, int? campania = 1, Monedas moneda = Monedas.Peso)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "testuser",
                IdLicencia = licencia,
                IdCampaña = campania,
                IdUsuario = 1,
                IdRol = Roles.Administrador,
                Moneda = moneda
            });
            return mock.Object;
        }

        private DocumentoExtraidoService CrearServicio(
            IDocumentoIAProviderService? provider = null,
            IUserContext? userContext = null,
            IConfiguration? configuration = null,
            IActividadService? actividad = null,
            ICompraProductoService? compra = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new DocumentoExtraidoService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<DocumentoExtraidoService>.Instance,
                userContext ?? GetService<IUserContext>(),
                configuration ?? Config(),
                provider ?? new ProveedorDocumentoPrueba(),
                actividad ?? GetService<IActividadService>(),
                GetService<ICicloCultivoService>(),
                compra ?? GetService<ICompraProductoService>(),
                TenantAccessor);
        }

        private async Task SembrarPlanYLicenciaAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = "PlanDoc1",
                Nombre = "Plan Doc 1",
                PermiteIA = true,
                CupoIAMes = null,
                Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 1
            });
        }

        private async Task SembrarBaseAsync()
        {
            await SembrarPlanYLicenciaAsync();
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Cultivo { Id = 1, IdLicencia = null, Nombre = "Trigo", Activo = true });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, Nombre = "Lote 3", IdCampo = 1, IdCampania = 1 });
            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Analisis de suelo" });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdLote = 1,
                IdCampania = 1,
                IdCultivo = 1,
                FechaFin = null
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

        private async Task<DocumentoExtraido> CrearDocumentoAsync(
            EstadoDocumentoExtraido estado,
            string tipoDocumento = "AnalisisSuelo",
            DocumentoBorradorDto? borrador = null,
            string? textoExtraido = "pH: 6,5",
            DateTime? registrationDate = null,
            string? error = null)
        {
            var entity = new DocumentoExtraido
            {
                IdLicencia = 1,
                IdUsuario = 1,
                NombreArchivo = "doc.txt",
                TipoContenido = "text/plain",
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

        private static ResultadoExtraccionDocumentoDto ExtraccionAnalisis(decimal ph = 6.5m) => new()
        {
            TipoDocumento = "AnalisisSuelo",
            TextoExtraido = "pH: 6,5",
            Borrador = new DocumentoBorradorDto
            {
                TipoDocumento = "AnalisisSuelo",
                PH = ph,
                MateriaOrganica = 2.1m,
                Textura = "Franco",
                Fecha = new DateOnly(2026, 12, 1),
                LoteNombre = "Lote 3"
            }
        };

        private static DocumentoBorradorDto BorradorRemito() => new()
        {
            TipoDocumento = "Remito",
            IdProducto = 1,
            Cantidad = 1m,
            PrecioUnitario = 10m,
            Moneda = "ARS",
            IdDeposito = 1
        };

        private static ResultadoExtraccionDocumentoDto ExtraccionRemito() => new()
        {
            TipoDocumento = "Remito",
            TextoExtraido = "Proveedor: Agro\nProducto: Glifosato",
            Borrador = BorradorRemito()
        };

        [Fact]
        public void AcceptArchivo_IncluyeTodasLasExtensionesSoportadas()
        {
            var servicio = CrearServicio();

            Assert.Equal(".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv", servicio.AcceptArchivo);
        }

        [Fact]
        public async Task SubirYProcesarAsync_CuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarPlanYLicenciaAsync();
            var provider = new ProveedorDocumentoPrueba
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
            };
            var uow = new UnitOfWorkSavePersonalizado(GetService<IUnitOfWork>(), () => Task.FromResult(0));
            var servicio = CrearServicio(provider: provider, unitOfWork: uow);

            var result = await servicio.SubirYProcesarAsync(
                "analisis.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6"), null);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            Assert.Equal("No se pudo guardar el documento.", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirYProcesarAsync_NombreVacio_UsaNombrePorDefectoYRechazaExtension()
        {
            var servicio = CrearServicio();

            var result = await servicio.SubirYProcesarAsync(
                "   ", "text/plain", Encoding.UTF8.GetBytes("contenido"), null);

            Assert.False(result.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", result.ErrorCode);
        }

        [Fact]
        public async Task ProcesarAsync_SinLicenciaEnUsuario_DevuelveNoLicense()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Pendiente,
                registrationDate: TimeHelper.GetArgentinaTime(),
                textoExtraido: "pH: 6");
            var servicio = CrearServicio(userContext: CrearUsuario(licencia: null, campania: 1));

            var result = await servicio.ProcesarAsync(doc.Id);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
            Assert.Equal("No hay una licencia activa para operar.", result.ErrorMessage);
        }

        [Fact]
        public async Task SubirYReprocesar_ProveedorSinConUso_UsaRutaSimpleYCapturaExcepcion()
        {
            await SembrarBaseAsync();
            var provider = new ProveedorDocumentoPrueba
            {
                Extraer = (_, _, _, _, _) => Task.FromResult(
                    OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis()))
            };
            var servicio = CrearServicio(provider: provider);

            // Subir por la rama que no implementa IDocumentoIAProviderConUso.
            var subida = await servicio.SubirYProcesarAsync(
                "analisis.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6,5"), null);

            Assert.True(subida.Success, subida.ErrorMessage);
            Assert.Equal("Procesado", subida.Data!.Estado);

            // Excepción del proveedor en la misma rama.
            provider.Extraer = (_, _, _, _, _) =>
                Task.FromException<OperationResult<ResultadoExtraccionDocumentoDto>>(
                    new InvalidOperationException("proveedor caido"));
            var fallida = await servicio.SubirYProcesarAsync(
                "analisis2.txt", "text/plain", Encoding.UTF8.GetBytes("pH: 6,5"), null);

            Assert.True(fallida.Success);
            Assert.Equal("Error", fallida.Data!.Estado);
            Assert.Contains("proveedor de IA falló", fallida.Data.Error);

            // Reprocesar por la rama sin IDocumentoIAProviderConUso.
            provider.ExtraerTexto = (_, _, _) => Task.FromResult(
                OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(ExtraccionAnalisis(6.8m)));
            var docError = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Error,
                error: "fallo previo",
                registrationDate: TimeHelper.GetArgentinaTime(),
                textoExtraido: "pH: 6,8");

            var reintento = await servicio.ReintentarAsync(docError.Id);

            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.Equal("Procesado", reintento.Data!.Estado);
            Assert.Equal(6.8m, reintento.Data.Borrador!.PH);
        }

        [Fact]
        public async Task ConfirmarAnalisis_MonedaInvalida_UsaPeso()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Procesado,
                borrador: ExtraccionAnalisis().Borrador);
            AnalisisSuelo? analisisCreado = null;
            var actividad = new Mock<IActividadService>();
            actividad
                .Setup(a => a.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(labores =>
                {
                    analisisCreado = labores.OfType<AnalisisSuelo>().Single();
                    analisisCreado.Id = 42;
                })
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var servicio = CrearServicio(
                userContext: CrearUsuario(1, 1, (Monedas)999),
                actividad: actividad.Object);

            var result = await servicio.ConfirmarAsync(
                doc.Id,
                new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(analisisCreado);
            Assert.Equal((int)Monedas.Peso, analisisCreado!.IdMoneda);
        }

        [Fact]
        public async Task ConfirmarAnalisis_FallaActividadYSinId_DevuelveErrores()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Procesado,
                borrador: ExtraccionAnalisis().Borrador);
            var actividad = new Mock<IActividadService>();
            actividad
                .Setup(a => a.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("fallo actividad", "ACT_ERROR"));
            var servicio = CrearServicio(actividad: actividad.Object);

            var fallo = await servicio.ConfirmarAsync(
                doc.Id,
                new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });

            Assert.False(fallo.Success);
            Assert.Equal("ACT_ERROR", fallo.ErrorCode);
            Assert.Equal("fallo actividad", fallo.ErrorMessage);

            actividad
                .Setup(a => a.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            DbContext.ChangeTracker.Clear();

            var sinId = await servicio.ConfirmarAsync(
                doc.Id,
                new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", IdLote = 1, PH = 6m });

            Assert.False(sinId.Success);
            Assert.Equal("SAVE_FAILED", sinId.ErrorCode);
            Assert.Equal("No se pudo confirmar el análisis de suelo.", sinId.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarRemito_CompraSinDatosOConIdCero_DevuelveSaveFailed()
        {
            await SembrarBaseAsync();
            var doc = await CrearDocumentoAsync(
                EstadoDocumentoExtraido.Procesado,
                tipoDocumento: "Remito",
                borrador: BorradorRemito());
            var compra = new Mock<ICompraProductoService>();
            compra
                .Setup(c => c.CreateAsync(It.IsAny<CompraProducto>()))
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(null!));
            var servicio = CrearServicio(compra: compra.Object);

            var sinDatos = await servicio.ConfirmarAsync(doc.Id, BorradorRemito());

            Assert.False(sinDatos.Success);
            Assert.Equal("SAVE_FAILED", sinDatos.ErrorCode);
            Assert.Equal("No se pudo registrar la compra del remito.", sinDatos.ErrorMessage);

            compra
                .Setup(c => c.CreateAsync(It.IsAny<CompraProducto>()))
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(new CompraProducto()));
            DbContext.ChangeTracker.Clear();

            var sinId = await servicio.ConfirmarAsync(doc.Id, BorradorRemito());

            Assert.False(sinId.Success);
            Assert.Equal("SAVE_FAILED", sinId.ErrorCode);
        }

        [Fact]
        public async Task Subir_ArchivoMayorAMega_MuestraTamanoEnMb()
        {
            var maxBytes = 1024 * 1024;
            var provider = new ProveedorDocumentoPrueba { MaxBytes = maxBytes };
            var servicio = CrearServicio(provider: provider);

            var result = await servicio.SubirYProcesarAsync(
                "grande.pdf", "application/pdf", new byte[maxBytes + 1], null);

            Assert.False(result.Success);
            Assert.Equal("LIMITE_EXCEDIDO", result.ErrorCode);
            Assert.Contains("1 MB", result.ErrorMessage);
        }

        [Fact]
        public void Recortar_ValorNuloOConversionLarga_DevuelveVacioYRecorta()
        {
            var metodo = typeof(DocumentoExtraidoService)
                .GetMethod("Recortar", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(metodo);
            Assert.Equal(string.Empty, metodo!.Invoke(null, new object?[] { null, 10 }));
            Assert.Equal(string.Empty, metodo.Invoke(null, new object?[] { string.Empty, 10 }));
            Assert.Equal("abc", metodo.Invoke(null, new object?[] { "abcdef", 3 }));
        }
    }

    public class DocumentoIAProviderServiceCoberturaFaltanteTests : Fase2TestBase
    {
        private static HttpResponseMessage RespuestaJson(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        private static string Envelope(string content)
            => JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });

        private static IConfiguration ConfigRemota(params (string Clave, string? Valor)[] extra)
        {
            var pares = new List<(string Clave, string? Valor)>
            {
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-x"),
                ("IA:TimeoutSeconds", "5")
            };
            pares.AddRange(extra);
            return CrearConfig(pares.ToArray());
        }

        [Fact]
        public async Task ExtraerRemoto_ConUnitOfWorkSinPresupuesto_CompletaExtraccion()
        {
            var contenido = JsonSerializer.Serialize(new
            {
                tipoDocumento = "AnalisisSuelo",
                textoExtraido = "pH: 6,5",
                borrador = new { ph = 6.5, textura = "Franco" }
            });
            var factory = new StubHttpClientFactory((_, _) => RespuestaJson(Envelope(contenido)));
            var provider = new DocumentoIAProviderService(
                ConfigRemota(),
                factory,
                NullLogger<DocumentoIAProviderService>.Instance,
                Uow,
                TenantAccessor,
                Contexto);

            var result = await provider.ExtraerAsync(
                "analisis.pdf", "application/pdf", new byte[] { 1, 2 }, null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("AnalisisSuelo", result.Data!.TipoDocumento);
            Assert.Equal(6.5m, result.Data.Borrador.PH);
        }

        [Fact]
        public async Task ExtraerRemoto_RaizJsonNoObjeto_MantieneUsoYDevuelveInvalida()
        {
            var factory = new StubHttpClientFactory((_, _) => RespuestaJson("[]"));
            var provider = new DocumentoIAProviderService(
                ConfigRemota(),
                factory,
                NullLogger<DocumentoIAProviderService>.Instance);

            var result = await provider.ExtraerAsync(
                "analisis.pdf", "application/pdf", new byte[] { 1 }, null);

            Assert.False(result.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", result.ErrorCode);
        }

        [Fact]
        public async Task ExtraerRemoto_ContenidoNull_DevuelveRespuestaInvalida()
        {
            var factory = new StubHttpClientFactory((_, _) => RespuestaJson(Envelope("null")));
            var provider = new DocumentoIAProviderService(
                ConfigRemota(),
                factory,
                NullLogger<DocumentoIAProviderService>.Instance);

            var result = await provider.ExtraerAsync(
                "analisis.pdf", "application/pdf", new byte[] { 1 }, null);

            Assert.False(result.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", result.ErrorCode);
            Assert.Equal("La respuesta del proveedor de IA es inválida.", result.ErrorMessage);
        }

        [Fact]
        public async Task ExtraerLocal_EtiquetaVaciaYFechaSinPatron_DevuelveCamposNulos()
        {
            var provider = new DocumentoIAProviderService(
                CrearConfig(),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException("sin red")),
                NullLogger<DocumentoIAProviderService>.Instance);
            var texto = "pH:   \nTextura: Franco\nFecha: 2026";

            var result = await provider.ExtraerAsync(
                "analisis.txt", "text/plain", Encoding.UTF8.GetBytes(texto), null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.Borrador.PH);
            Assert.Equal("Franco", result.Data.Borrador.Textura);
            Assert.Null(result.Data.Borrador.Fecha);
        }

        [Fact]
        public async Task ExtraerRemoto_SinTextoExtraido_DevuelveTextoVacio()
        {
            var contenido = JsonSerializer.Serialize(new
            {
                tipoDocumento = "AnalisisSuelo",
                borrador = new { ph = 6 }
            });
            var factory = new StubHttpClientFactory((_, _) => RespuestaJson(Envelope(contenido)));
            var provider = new DocumentoIAProviderService(
                ConfigRemota(),
                factory,
                NullLogger<DocumentoIAProviderService>.Instance);

            var result = await provider.ExtraerAsync(
                "analisis.pdf", "application/pdf", new byte[] { 1 }, null);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(string.Empty, result.Data!.TextoExtraido);
        }
    }

    public class AsistenteIAServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private static IConfiguration Config(params (string Clave, string? Valor)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Clave, v.Valor)))
                .Build();

        private static IUserContext CrearUsuario(int? licencia = 1, int? campania = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "testuser",
                IdLicencia = licencia,
                IdCampaña = campania,
                IdUsuario = 1,
                IdRol = Roles.Administrador,
                Moneda = Monedas.Peso
            });
            return mock.Object;
        }

        private AsistenteIAService CrearServicio(
            IDocumentoIAProviderService? provider = null,
            IUserContext? userContext = null,
            IConfiguration? configuration = null)
        {
            return new AsistenteIAService(
                GetService<IUnitOfWork>(),
                NullLogger<AsistenteIAService>.Instance,
                userContext ?? GetService<IUserContext>(),
                configuration ?? Config(("AsistenteIA:Habilitado", "true")),
                provider ?? new ProveedorDocumentoPrueba(),
                TenantAccessor);
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = "Plan1",
                Nombre = "Plan 1",
                PermiteIA = true,
                CupoIAMes = null,
                Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 1
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 1",
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo 1" });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, Nombre = "Lote 3", IdCampo = 1, IdCampania = 1 });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, Nombre = "Lote Norte", IdCampo = 1, IdCampania = 1 });
        }

        [Fact]
        public async Task Consultar_ProveedorSinConUso_UsaClasificacionRemotaYFallback()
        {
            await SembrarBaseAsync();
            var provider = new ProveedorDocumentoPrueba
            {
                ProveedorRemotoConfigurado = true,
                Clasificar = (_, _) => Task.FromResult(
                    OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                        new ClasificacionAsistenteDto { Intencion = "StockBajo" }))
            };
            var servicio = CrearServicio(provider: provider);

            var remota = await servicio.ConsultarAsync(new ConsultaAsistenteRequest { Pregunta = "hola" });

            Assert.True(remota.Success, remota.ErrorMessage);
            Assert.Equal("StockBajo", remota.Data!.Intencion);

            provider.Clasificar = (_, _) => Task.FromResult(
                OperationResult<ClasificacionAsistenteDto>.Failure("caido", "PROVEEDOR_ERROR"));
            var fallback = await servicio.ConsultarAsync(new ConsultaAsistenteRequest { Pregunta = "hola" });

            Assert.True(fallback.Success);
            Assert.Equal("Desconocida", fallback.Data!.Intencion);
        }

        [Fact]
        public async Task Consultar_ClasificacionRemotaSinIntencion_DevuelveDesconocida()
        {
            await SembrarBaseAsync();
            var provider = new ProveedorDocumentoPrueba
            {
                ProveedorRemotoConfigurado = true,
                Clasificar = (_, _) => Task.FromResult(
                    OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                        new ClasificacionAsistenteDto { Intencion = "   " }))
            };
            var servicio = CrearServicio(provider: provider);

            var result = await servicio.ConsultarAsync(new ConsultaAsistenteRequest { Pregunta = "hola" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Desconocida", result.Data!.Intencion);
        }

        [Fact]
        public async Task Consultar_ReferenciaLoteConAlmohadillaYRemotaPorNombre_ResuelveLote()
        {
            await SembrarBaseAsync();
            var provider = new ProveedorDocumentoPrueba
            {
                ProveedorRemotoConfigurado = true,
                Clasificar = (_, _) => Task.FromResult(
                    OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                        new ClasificacionAsistenteDto { Intencion = "GastoPorLote" }))
            };
            var servicio = CrearServicio(provider: provider);

            var porAlmohadilla = await servicio.ConsultarAsync(
                new ConsultaAsistenteRequest { Pregunta = "gastos #1" });
            Assert.True(porAlmohadilla.Success, porAlmohadilla.ErrorMessage);
            Assert.Contains("Lote 3", porAlmohadilla.Data!.Respuesta);

            provider.Clasificar = (_, _) => Task.FromResult(
                OperationResult<ClasificacionAsistenteDto>.SuccessResult(
                    new ClasificacionAsistenteDto
                    {
                        Intencion = "GastoPorLote",
                        LoteReferencia = "Lote Norte"
                    }));
            var porNombreRemoto = await servicio.ConsultarAsync(
                new ConsultaAsistenteRequest { Pregunta = "cuanto gaste" });
            Assert.True(porNombreRemoto.Success, porNombreRemoto.ErrorMessage);
            Assert.Contains("Lote Norte", porNombreRemoto.Data!.Respuesta);
        }

        [Fact]
        public async Task Consultar_StockBajoConDosProductos_LosOrdenaPorNombre()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Activo = true,
                StockMinimo = 10m
            });
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = "Atrazina",
                Activo = true,
                StockMinimo = 5m
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito",
                Activo = true
            });
            await AddTestDataAsync(new StockProductoDeposito
            {
                Id = 1,
                IdLicencia = 1,
                IdProducto = 1,
                IdDeposito = 1,
                Cantidad = 1m
            });
            await AddTestDataAsync(new StockProductoDeposito
            {
                Id = 2,
                IdLicencia = 1,
                IdProducto = 2,
                IdDeposito = 1,
                Cantidad = 1m
            });
            var servicio = CrearServicio(provider: new ProveedorDocumentoPrueba
            {
                ProveedorRemotoConfigurado = false
            });

            var result = await servicio.ConsultarAsync(
                new ConsultaAsistenteRequest { Pregunta = "stock bajo" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Respuesta.IndexOf("Atrazina", StringComparison.Ordinal)
                        < result.Data.Respuesta.IndexOf("Glifosato", StringComparison.Ordinal));
        }
    }

    public class Fase2ConsumoIACoberturaFaltanteTests : ServiceTestBase
    {
        private const string Periodo = "202612";

        [Theory]
        [InlineData("UX_ConsumosServicio")]
        [InlineData("duplicate key")]
        [InlineData("UNIQUE constraint failed")]
        public async Task RegistrarAsync_ColisionReintentaYGuarda(string mensajeColision)
        {
            var llamadas = 0;
            var uow = new UnitOfWorkSavePersonalizado(GetService<IUnitOfWork>(), () =>
            {
                llamadas++;
                if (llamadas == 1)
                    throw new DbUpdateException("colision", new InvalidOperationException(mensajeColision));
                return GetService<IUnitOfWork>().SaveAsync();
            });

            var cantidad = await Fase2ConsumoIA.RegistrarAsync(
                uow, Fase2ConsumoIA.ServicioIA, Periodo);

            Assert.Equal(1, cantidad);
            Assert.Equal(2, llamadas);
        }

        [Fact]
        public async Task RegistrarAsync_DbUpdateNoColision_PropagaExcepcion()
        {
            var uow = new UnitOfWorkSavePersonalizado(GetService<IUnitOfWork>(), () =>
                throw new DbUpdateException("otro", new InvalidOperationException("otro")));

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                Fase2ConsumoIA.RegistrarAsync(uow, Fase2ConsumoIA.ServicioIA, Periodo));
        }

        [Fact]
        public async Task RegistrarAsync_SaveDevuelveCero_LanzaInvalidOperation()
        {
            var uow = new UnitOfWorkSavePersonalizado(GetService<IUnitOfWork>(), () => Task.FromResult(0));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Fase2ConsumoIA.RegistrarAsync(uow, Fase2ConsumoIA.ServicioIA, Periodo));

            Assert.Equal("No se pudo registrar el consumo.", ex.Message);
        }
    }

    public class CostosIAHelperCoberturaFaltanteTests : Fase2TestBase
    {
        private static readonly MethodInfo LeerLong = typeof(IACostosHelper)
            .GetMethod("LeerLong", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly MethodInfo LeerDecimalValor = typeof(IACostosHelper)
            .GetMethod("LeerDecimalValor", BindingFlags.Static | BindingFlags.NonPublic)!;

        [Fact]
        public void ParsearUsoYHelpers_CuandoJsonFueDesechado_DevuelvenVacios()
        {
            var documento = JsonDocument.Parse("""{"usage":{"prompt_tokens":12,"seconds":3}}""");
            var root = documento.RootElement.Clone();
            // Un elemento que conserva el documento original permite provocar el fallo del catch.
            var elemento = documento.RootElement;
            documento.Dispose();

            var uso = IACostosHelper.ParsearUso(elemento);
            var entero = LeerLong.Invoke(null, new object[] { elemento });
            var dec = LeerDecimalValor.Invoke(null, new object[] { elemento });

            Assert.Equal(0, uso.TokensEntrada);
            Assert.Equal(0L, Assert.IsType<long>(entero));
            Assert.Equal(0m, Assert.IsType<decimal>(dec));
            Assert.Equal(JsonValueKind.Object, root.ValueKind);
        }

        [Fact]
        public async Task ValidarDisponible_GlobalConfiguradoYNoAgotado_DevuelveExito()
        {
            await SembrarNucleoAsync(cupoIA: null);
            var config = CrearConfig(("IA:PresupuestoMensualUsdGlobal", "10"));
            var periodo = TimeHelper.GetArgentinaTime().ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture);

            var result = await PresupuestoIAHelper.ValidarDisponibleAsync(
                Uow, config, TenantAccessor, periodo, 1);

            Assert.True(result.Success, result.ErrorMessage);
        }
    }

    public class OrdenTrabajoServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();

        private OrdenTrabajoService CrearServicio(IUnitOfWork? unitOfWork = null)
        {
            return new OrdenTrabajoService(
                unitOfWork ?? new UnitOfWork(DbContext),
                NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                CrearConfig(
                    ("App:PublicBaseUrl", "https://app.test"),
                    ("OrdenTrabajo:ExpiracionDias", "15")),
                GetService<IActividadService>());
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true, EsPlanGratuito = false });
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 100m
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new Catalogo { Id = 1, Tipo = TipoCatalogoEnum.Plaga, Nombre = "Plaga", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 1,
                Nombre = "Litro",
                Sigla = "L",
                Categoria = CategoriaUnidad.Volumen,
                DimensionBase = DimensionBase.Volumen,
                FactorConversion = 1m,
                Activo = true
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = new DateTime(2026, 10, 1)
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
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
                Nombre = "Admin Test",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
        }

        [Fact]
        public async Task ConfirmarAsync_ConDetalleStockYLibre_GeneraObservacionConAmbos()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = new OrdenTrabajoInputDto
            {
                IdCampo = 1,
                IdLote = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Observaciones = "Aplicar temprano",
                CondicionesTecnicas = "Viento < 10 km/h",
                Detalles = new List<OrdenTrabajoDetalleDto>
                {
                    new()
                    {
                        IdProducto = 1,
                        Dosis = 2.5m,
                        Unidad = "L",
                        IdDeposito = 1,
                        Observacion = "Detalle stock"
                    },
                    new()
                    {
                        ProductoTexto = "Coadyuvante",
                        Observacion = "Detalle libre"
                    }
                }
            };
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);
            var enlace = await servicio.CrearEnlaceAsync(creada.Data!.Id, true, null);
            Assert.True(enlace.Success, enlace.ErrorMessage);

            var result = await servicio.ConfirmarAsync(enlace.Data!.Token, null);

            Assert.True(result.Success, result.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Contains("Glifosato", labor.Observacion);
            Assert.Contains("Coadyuvante", labor.Observacion);
        }

        [Fact]
        public void ConstruirObservacionLabor_ListaConNulo_IgnoraNulo()
        {
            var metodo = typeof(OrdenTrabajoService)
                .GetMethod("ConstruirObservacionLabor", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(metodo);

            var detalles = new List<OrdenTrabajoDetalle>
            {
                null!,
                new() { Id = 1, ProductoTexto = "Coadyuvante", Dosis = 1m, Unidad = "L" }
            };
            var resultado = metodo!.Invoke(null, new object?[]
            {
                new OrdenTrabajo { Id = 42, Observaciones = null },
                null,
                null,
                null,
                detalles,
                null
            });

            var texto = Assert.IsType<string>(resultado);
            Assert.Contains("Coadyuvante", texto);
            Assert.Contains("Orden de trabajo #42", texto);
        }
    }

    public class ImportacionMapaParserCoberturaFaltante5Tests : ServiceTestBase
    {
        private static IConfiguration CrearConfig(Dictionary<string, string?>? valores = null)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores ?? new Dictionary<string, string?>())
                .Build();

        private ImportacionMapaService CrearServicio(IConfiguration? config = null)
            => new(
                GetService<IUnitOfWork>(),
                GetService<IUserContext>(),
                config ?? CrearConfig(),
                NullLogger<ImportacionMapaService>.Instance);

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
        }

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private static byte[] Utf16LeConBom(string texto)
            => Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(texto)).ToArray();

        private static byte[] CrearZip(params (string Nombre, byte[] Contenido)[] entradas)
        {
            using var memoria = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(memoria, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (nombre, contenido) in entradas)
                {
                    var entrada = zip.CreateEntry(nombre, System.IO.Compression.CompressionLevel.Optimal);
                    using var stream = entrada.Open();
                    stream.Write(contenido, 0, contenido.Length);
                }
            }
            return memoria.ToArray();
        }

        [Fact]
        public async Task ProcesarAsync_ZipConXmlUtf16YEspaciosIniciales_DetectaPareceXml()
        {
            await SembrarBaseAsync();
            var xml = "  \r\n<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"5\"/></ISO11783_TaskData>";

            var result = await CrearServicio().ProcesarAsync(
                "utf16espacios.zip",
                CrearZip(("TASKDATA.XML", Utf16LeConBom(xml))));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Importadas);
        }

        [Fact]
        public async Task ProcesarAsync_ZipConXmlSoloComentario_NoImporta()
        {
            await SembrarBaseAsync();
            var xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><!-- solo comentario -->";

            var result = await CrearServicio().ProcesarAsync(
                "comentario.zip",
                CrearZip(("TASKDATA.XML", Utf8(xml))));

            Assert.False(result.Success);
        }

        [Fact]
        public void HelpersPrivados_ValidanRamasBorde()
        {
            var tipo = typeof(ImportacionMapaService);
            var esPrjValido = tipo.GetMethod("EsPrjValido", BindingFlags.Static | BindingFlags.NonPublic);
            var validarRegistro = tipo.GetMethod("ValidarRegistroShape", BindingFlags.Static | BindingFlags.NonPublic);
            var leerValor = tipo.GetMethod("LeerValorCampoDbf", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(esPrjValido);
            Assert.NotNull(validarRegistro);
            Assert.NotNull(leerValor);

            Assert.False((bool)esPrjValido!.Invoke(null, new object?[] { Array.Empty<byte>() })!);
            Assert.False((bool)validarRegistro!.Invoke(null, new object?[] { new byte[4], 0, 3, 0 })!);
            Assert.False((bool)validarRegistro.Invoke(null, new object?[] { new byte[4], 0, 4, 99 })!);

            var servicio = CrearServicio();
            var valor = Assert.IsType<string>(leerValor!.Invoke(servicio, new object?[] { new byte[1], 0, 2, 'C', null }));
            Assert.Equal(string.Empty, valor);
        }
    }

    public class AlertasServiceCoberturaFaltanteTests : ServiceTestBase
    {
        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 10,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 30,
                CupoIAMes = 30,
                Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = 10,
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
        }

        private AlertasService CrearServicio(IOpenMeteoService? openMeteo = null)
            => new(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                GetService<IUserContext>(),
                TenantAccessor,
                openMeteo,
                Mock.Of<IEmailService>(),
                Mock.Of<IWebPushSenderService>(),
                Mock.Of<IAlertaWhatsAppSender>());

        [Fact]
        public async Task EvaluarLicencia_EventoDeAyer_SeOmite()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app",
                IdUsuarioCreador = 1,
                Activa = true
            });
            var meteo = new Mock<IOpenMeteoService>();
            meteo.Setup(m => m.ObtenerPronosticoAlertasAsync(
                    -34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily
                    {
                        Time = new List<string> { "2026-07-09", "2026-07-11" },
                        Temperature2mMin = new List<double> { -5, -1 }
                    }
                });
            var servicio = CrearServicio(meteo.Object);

            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.EventosDetectados);
        }

        [Fact]
        public async Task EnviarPorCanalAsync_CanalNoSoportado_DevuelveOmitida()
        {
            var metodo = typeof(AlertasService)
                .GetMethod("EnviarPorCanalAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(metodo);
            var servicio = CrearServicio();

            var tarea = (Task)metodo!.Invoke(servicio, new object?[]
            {
                "sms",
                new ReglaAlerta { Id = 1 },
                new Licencia { Id = 1 },
                null,
                new List<Usuario>(),
                DateTime.Now,
                CancellationToken.None
            })!;
            await tarea;

            var resultado = tarea.GetType().GetProperty("Result")!.GetValue(tarea)!;
            var estado = resultado.GetType().GetProperty("Estado")!.GetValue(resultado)!.ToString();
            var error = resultado.GetType().GetProperty("Error")!.GetValue(resultado)!.ToString();
            Assert.Equal("Omitida", estado);
            Assert.Equal("Canal no soportado.", error);
        }
    }

    public class WhatsAppServiceCoberturaFaltanteTests : Fase2TestBase
    {
        [Fact]
        public async Task HelpersCola_RegistroInexistente_NoFallan()
        {
            var servicio = CrearWhatsAppService();
            var ahora = TimeHelper.GetArgentinaTime();
            var tipo = typeof(WhatsAppService);

            var tomar = tipo.GetMethod("TomarParaProcesarAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            var actualizar = tipo.GetMethod("ActualizarColaAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(tomar);
            Assert.NotNull(actualizar);

            var resultadoTomar = (Task<bool>)tomar!.Invoke(
                servicio, new object[] { 9999, ahora, CancellationToken.None })!;
            Assert.False(await resultadoTomar);

            var resultadoActualizar = (Task)actualizar!.Invoke(servicio, new object?[]
            {
                9999,
                EstadoMensajeWebhookWhatsApp.Procesado,
                1,
                null,
                null,
                null,
                null,
                CancellationToken.None
            })!;
            await resultadoActualizar;
        }
    }

    public class SateliteServiceCoberturaFaltante5Tests : ServiceTestBase
    {
        private static CopernicusConfig CrearConfig(string root) => new()
        {
            ClientId = "client-test",
            ClientSecret = "secret-test",
            BaseUrl = "https://sh.dataspace.copernicus.eu",
            AuthUrl = "https://identity.dataspace.copernicus.eu/auth/realms/CDSE/protocol/openid-connect/token",
            StacBaseUrl = "https://stac.dataspace.copernicus.eu",
            TileCacheRoot = root,
            TileCacheDias = 7
        };

        private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        private static StubHttpClientFactory CrearFactory(CopernicusConfig config, byte[] png)
            => new((request, _) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://sh.dataspace.copernicus.eu/api/v1/process")
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) };
                throw new InvalidOperationException($"URL inesperada: {url}");
            });

        private SateliteService CrearServicio(
            CopernicusConfig config,
            IHttpClientFactory factory,
            ILogger<SateliteService>? logger = null)
            => new(
                factory,
                new MemoryCache(new MemoryCacheOptions()),
                Options.Create(config),
                logger ?? Mock.Of<ILogger<SateliteService>>(),
                GetService<IUnitOfWork>(),
                GetService<IUserContext>());

        [Fact]
        public async Task GetTileAsync_CuotaImpideCachear_DevuelveTileYRegistraWarning()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-cuota-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            config.TileCacheMaxBytes = 1;
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };

            try
            {
                var result = await CrearServicio(config, CrearFactory(config, png))
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Equal(png, result);
                Assert.False(File.Exists(Path.Combine(root, "NDVI", "2024-01-15", "10", "1", "2.png")));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_LoggerFallaAlCachear_CapturaExcepcionYDevuelveNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-logger-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
            var logger = new LoggerQueFallaEnDebug();

            try
            {
                var result = await CrearServicio(config, CrearFactory(config, png), logger)
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Null(result);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        private sealed class LoggerQueFallaEnDebug : ILogger<SateliteService>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Debug
                    && formatter(state, exception).Contains("Tile cacheado", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("fallo de logger");
                }
            }
        }
    }
}
