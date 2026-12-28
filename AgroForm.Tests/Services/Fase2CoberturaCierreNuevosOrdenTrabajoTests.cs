using System.Text;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    internal sealed class CierreOrdenUnitOfWork : IUnitOfWork
    {
        private readonly UnitOfWork _inner;
        private Func<Task<int>> _saveHandler;

        public bool FallarContexto { get; set; }

        public CierreOrdenUnitOfWork(AppDbContext context, Func<Task<int>>? saveHandler = null)
        {
            _inner = new UnitOfWork(context);
            _saveHandler = saveHandler ?? (() => _inner.SaveAsync());
        }

        public Func<Task<int>> SaveHandler
        {
            get => _saveHandler;
            set => _saveHandler = value;
        }

        public DbContext Context => FallarContexto
            ? throw new InvalidOperationException("contexto no disponible")
            : _inner.Context;

        public Task<int> SaveAsync() => _saveHandler();

        public Task<int> SaveBaseAsync() => _inner.SaveAsync();

        public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
    }

    public class Fase2CoberturaCierreNuevosOrdenTrabajoTests : ServiceTestBase
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();

        private OrdenTrabajoService CrearServicio(
            IUnitOfWork? unitOfWork = null,
            IUserContext? userContext = null,
            IActividadService? actividadService = null,
            IConfiguration? configuration = null)
        {
            configuration ??= CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "15"));
            return new OrdenTrabajoService(
                unitOfWork ?? new UnitOfWork(DbContext),
                NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                userContext ?? GetService<IUserContext>(),
                TenantAccessor,
                configuration,
                actividadService ?? GetService<IActividadService>());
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
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 2,
                Nombre = "Kilogramo por hectárea",
                Sigla = "kg/ha",
                Categoria = CategoriaUnidad.PesoPorSuperficie,
                DimensionBase = DimensionBase.MasaPorArea,
                FactorConversion = 1m,
                Activo = true
            });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 3,
                Nombre = "Dosis por hectárea",
                Sigla = "dh",
                Categoria = CategoriaUnidad.PesoPorSuperficie,
                DimensionBase = DimensionBase.MasaPorArea,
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
                Nombre = "Admin Test",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
        }

        private static OrdenTrabajoInputDto CrearDto(
            int id = 0,
            int idCampo = 1,
            int? idLote = 1,
            TipoActividadEnum tipo = TipoActividadEnum.Pulverizacion,
            params OrdenTrabajoDetalleDto[] detalles)
        {
            return new OrdenTrabajoInputDto
            {
                Id = id,
                IdCampo = idCampo,
                IdLote = idLote,
                TipoLabor = tipo,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Observaciones = "Aplicar temprano",
                CondicionesTecnicas = "Viento < 10 km/h",
                Detalles = detalles.Length > 0
                    ? detalles.ToList()
                    : new List<OrdenTrabajoDetalleDto>
                    {
                        new()
                        {
                            IdProducto = 1,
                            Dosis = 2.5m,
                            Unidad = "L",
                            IdDeposito = 1,
                            Observacion = "Detalle"
                        }
                    }
            };
        }

        private async Task<(OrdenTrabajoDto Orden, string Token)> CrearOrdenConEnlaceAsync(
            OrdenTrabajoService servicio,
            OrdenTrabajoInputDto? dto = null,
            bool permiteConfirmar = true)
        {
            var creada = await servicio.CrearAsync(dto ?? CrearDto());
            Assert.True(creada.Success, creada.ErrorMessage);
            var enlace = await servicio.CrearEnlaceAsync(creada.Data!.Id, permiteConfirmar, null);
            Assert.True(enlace.Success, enlace.ErrorMessage);
            return (creada.Data, enlace.Data!.Token);
        }

        private async Task EliminarAsync<T>(IQueryable<T> query) where T : class
        {
            DbContext.ChangeTracker.Clear();
            using var _ = TenantAccessor.BeginSystemScope("limpieza de test");
            var items = await query.ToListAsync();
            DbContext.RemoveRange(items);
            await DbContext.SaveChangesAsync();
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

        private static string ExtraerTextoPdf(byte[] bytes)
        {
            using var reader = new PdfReader(new MemoryStream(bytes));
            using var pdf = new PdfDocument(reader);
            var texto = new StringBuilder();
            for (var pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
            {
                texto.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
            }
            return texto.ToString();
        }

        // ============================================================
        // Crear / Editar / Enlaces: ramas de guardado y campaña
        // ============================================================

        [Fact]
        public async Task CrearAsync_CuandoSaveDevuelveCero_DevuelveSaveFailedSinPersistir()
        {
            await SembrarBaseAsync();
            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);

            var resultado = await servicio.CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo insertar", resultado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.OrdenesTrabajo.CountAsync());
        }

        [Fact]
        public async Task CrearAsync_CuandoNoSePuedeRecargarLaOrden_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(1));
            var servicio = CrearServicio(unitOfWork: uow);

            var resultado = await servicio.CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            Assert.Contains("No se pudo leer la orden de trabajo creada", resultado.ErrorMessage);
        }

        [Fact]
        public async Task EditarAsync_CampaniaInexistente_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var creada = await servicio.CrearAsync(CrearDto());
            Assert.True(creada.Success, creada.ErrorMessage);
            await EliminarAsync(DbContext.Campanias.Where(c => c.Id == 1));

            var resultado = await servicio.EditarAsync(CrearDto(id: creada.Data!.Id));

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campaña de la orden no existe", resultado.ErrorMessage);
        }

        [Fact]
        public async Task EditarAsync_CuandoSaveDevuelveCero_DevuelveSaveFailedYNoPersisteCambios()
        {
            await SembrarBaseAsync();
            var servicioBase = CrearServicio();
            var creada = await servicioBase.CrearAsync(CrearDto());
            Assert.True(creada.Success, creada.ErrorMessage);
            var ordenId = creada.Data!.Id;
            await EliminarAsync(DbContext.OrdenesTrabajoDetalle.Where(d => d.IdOrdenTrabajo == ordenId));

            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);
            var edicion = CrearDto(id: ordenId);
            edicion.Observaciones = "No debe guardarse";

            var resultado = await servicio.EditarAsync(edicion);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo actualizar", resultado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var orden = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == ordenId);
            Assert.Equal("Aplicar temprano", orden.Observaciones);
            Assert.Equal(0, await DbContext.OrdenesTrabajoDetalle.CountAsync(d => d.IdOrdenTrabajo == ordenId));
        }

        [Fact]
        public async Task EditarAsync_DetallesNulos_ReemplazaLosDetallesPorVacio()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var creada = await servicio.CrearAsync(CrearDto());
            Assert.True(creada.Success, creada.ErrorMessage);
            var edicion = CrearDto(id: creada.Data!.Id);
            edicion.Observaciones = "Sin detalles";
            edicion.Detalles = null!;

            var resultado = await servicio.EditarAsync(edicion);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("Sin detalles", resultado.Data!.Observaciones);
            Assert.Empty(resultado.Data.Detalles);
            Assert.Equal(0, await DbContext.OrdenesTrabajoDetalle.CountAsync());
        }

        [Fact]
        public async Task CrearEnlaceAsync_CampaniaInexistente_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var creada = await servicio.CrearAsync(CrearDto());
            Assert.True(creada.Success, creada.ErrorMessage);
            await EliminarAsync(DbContext.Campanias.Where(c => c.Id == 1));

            var resultado = await servicio.CrearEnlaceAsync(creada.Data!.Id, true, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campaña de la orden no existe", resultado.ErrorMessage);
        }

        // ============================================================
        // Confirmar: ramas de fecha, moneda, usuario, campaña y guardado
        // ============================================================

        [Fact]
        public async Task ConfirmarAsync_FechaRealDefault_UsaFechaActual()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token) = await CrearOrdenConEnlaceAsync(servicio);
            var antes = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());

            var resultado = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                FechaReal = default(DateOnly)
            });

            var despues = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());
            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            var fechaLabor = DateOnly.FromDateTime(labor.Fecha);
            Assert.InRange(fechaLabor, antes, despues);
        }

        [Fact]
        public async Task ConfirmarAsync_MonedaInvalidaEnContexto_SeNormalizaAPeso()
        {
            await SembrarBaseAsync();
            var auth = new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = 1,
                IdCampaña = 1,
                UserName = "anon",
                Moneda = (Monedas)999
            };
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("anon");
            userContext.SetupGet(u => u.User).Returns(auth);
            var servicio = CrearServicio(userContext: userContext.Object);
            var (_, token) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(Monedas.Peso, auth.Moneda);
        }

        [Fact]
        public async Task ConfirmarAsync_ResponsableConNombreOEmailVacios_UsaFallbacksDeUsuario()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 1,
                Nombre = " ",
                Email = "resp@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = " ",
                Email = " ",
                Rol = Roles.Administrador,
                Activo = true
            });
            var servicio = CrearServicio();

            var primera = await servicio.CrearAsync(CrearDto());
            Assert.True(primera.Success, primera.ErrorMessage);
            var orden1 = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == primera.Data!.Id);
            orden1.IdUsuarioResponsable = 2;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var enlace1 = await servicio.CrearEnlaceAsync(primera.Data!.Id, true, null);
            var r1 = await servicio.ConfirmarAsync(enlace1.Data!.Token, null);
            Assert.True(r1.Success, r1.ErrorMessage);
            DbContext.ChangeTracker.Clear();

            var segunda = await servicio.CrearAsync(CrearDto());
            Assert.True(segunda.Success, segunda.ErrorMessage);
            var orden2 = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == segunda.Data!.Id);
            orden2.IdUsuarioResponsable = 3;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var enlace2 = await servicio.CrearEnlaceAsync(segunda.Data!.Id, true, null);
            var r2 = await servicio.ConfirmarAsync(enlace2.Data!.Token, null);
            Assert.True(r2.Success, r2.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_OrdenEliminadaConEnlaceVigente_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token) = await CrearOrdenConEnlaceAsync(servicio);
            await EliminarAsync(DbContext.OrdenesTrabajo.Where(o => o.Id == orden.Id));

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            Assert.Equal("El enlace no existe o ya no está disponible.", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_CampaniaEliminada_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token) = await CrearOrdenConEnlaceAsync(servicio);
            await EliminarAsync(DbContext.Campanias.Where(c => c.Id == 1));

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campaña de la orden no existe", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_CuandoSaveFinalDevuelveCero_DevuelveSaveFailedYNoConfirma()
        {
            await SembrarBaseAsync();
            var servicioBase = CrearServicio();
            var (orden, token) = await CrearOrdenConEnlaceAsync(servicioBase);

            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l => l[0].Id = 777)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow, actividadService: actividad.Object);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo guardar la confirmación", resultado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, entidad.Estado);
            Assert.Null(entidad.IdLaborGenerada);
        }

        [Fact]
        public async Task ConfirmarAsync_DetallesSinNombreYProductoInexistente_GeneraObservacionConFallbacks()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(
                tipo: TipoActividadEnum.Cosecha,
                detalles: new[]
                {
                    new OrdenTrabajoDetalleDto { ProductoTexto = "Detalle A" },
                    new OrdenTrabajoDetalleDto { ProductoTexto = "Detalle B" }
                });
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);

            var detalles = await DbContext.OrdenesTrabajoDetalle
                .Where(d => d.IdOrdenTrabajo == creada.Data!.Id)
                .OrderBy(d => d.Id)
                .ToListAsync();
            detalles[0].IdProducto = 999;
            detalles[0].ProductoTexto = null;
            detalles[0].Dosis = null;
            detalles[0].Unidad = null;
            detalles[1].IdProducto = null;
            detalles[1].ProductoTexto = null;
            detalles[1].Dosis = null;
            detalles[1].Unidad = null;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var enlace = await servicio.CrearEnlaceAsync(creada.Data!.Id, true, null);
            Assert.True(enlace.Success, enlace.ErrorMessage);

            var resultado = await servicio.ConfirmarAsync(enlace.Data!.Token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Cosechas.AsNoTracking().SingleAsync();
            Assert.Contains("Producto #999", labor.Observacion);
            Assert.Contains($"Orden de trabajo #{creada.Data.Id}", labor.Observacion);
        }

        [Fact]
        public async Task ConfirmarAsync_SinDetallesNiObservaciones_UsaTextoPorDefecto()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(tipo: TipoActividadEnum.Cosecha);
            dto.Observaciones = null;
            dto.Detalles = null!;
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);
            Assert.Empty(creada.Data!.Detalles);
            var enlace = await servicio.CrearEnlaceAsync(creada.Data.Id, true, null);
            Assert.True(enlace.Success, enlace.ErrorMessage);

            var resultado = await servicio.ConfirmarAsync(enlace.Data!.Token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Cosechas.AsNoTracking().SingleAsync();
            Assert.Equal($"Orden de trabajo #{creada.Data.Id}", labor.Observacion);
        }

        [Fact]
        public async Task ConfirmarAsync_ConsumoPorAreaSinSuperficie_DevuelveValidacionSinGenerarLabor()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 2m,
                Unidad = "kg/ha",
                IdDeposito = 1
            });
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);
            var enlace = await servicio.CrearEnlaceAsync(creada.Data!.Id, true, null);
            Assert.True(enlace.Success, enlace.ErrorMessage);
            var lote = await DbContext.Lotes.FirstAsync(l => l.Id == 1);
            lote.SuperficieHectareas = null;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var resultado = await servicio.ConfirmarAsync(enlace.Data!.Token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("no tiene superficie cargada", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_UnidadPorNombreHectareaYUnidadDesconocida_ResuelveConsumoYSinUnidad()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var porNombre = await CrearOrdenConEnlaceAsync(servicio, CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 2m,
                Unidad = "dh",
                IdDeposito = 1
            }));
            var r1 = await servicio.ConfirmarAsync(porNombre.Token, null);
            Assert.True(r1.Success, r1.ErrorMessage);
            var labor1 = await DbContext.Pulverizaciones.AsNoTracking().OrderBy(p => p.Id).FirstAsync();
            Assert.Equal(3, labor1.IdUnidadDosis);
            Assert.Equal(200m, labor1.CantidadProductoStock);
            DbContext.ChangeTracker.Clear();

            var desconocida = await CrearOrdenConEnlaceAsync(servicio, CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 3m,
                Unidad = "unidad-inexistente",
                IdDeposito = 1
            }));
            var r2 = await servicio.ConfirmarAsync(desconocida.Token, null);
            Assert.True(r2.Success, r2.ErrorMessage);
            var labor2 = await DbContext.Pulverizaciones.AsNoTracking().OrderByDescending(p => p.Id).FirstAsync();
            Assert.Null(labor2.IdUnidadDosis);
            Assert.Equal(3m, labor2.CantidadProductoStock);
        }

        // ============================================================
        // Público, PDF y export CSV: ramas de error y sanitización
        // ============================================================

        [Fact]
        public async Task ObtenerPublicoAsync_OrdenEliminada_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token) = await CrearOrdenConEnlaceAsync(servicio);
            await EliminarAsync(DbContext.OrdenesTrabajo.Where(o => o.Id == orden.Id));

            var resultado = await servicio.ObtenerPublicoAsync(token);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            Assert.Equal("El enlace no existe o ya no está disponible.", resultado.ErrorMessage);
        }

        [Fact]
        public async Task GenerarPdfAsync_CuandoFallaBase_DevuelvePdfError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.GenerarPdfAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("PDF_ERROR", resultado.ErrorCode);
            Assert.Equal("No se pudo generar el PDF de la orden de trabajo.", resultado.ErrorMessage);
        }

        [Fact]
        public async Task GenerarPdfAsync_OrdenSinDetalleDeCatalogoNiDepositoNiLote_GeneraPdfValido()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(idLote: null);
            dto.Detalles = new List<OrdenTrabajoDetalleDto>
            {
                new() { ProductoTexto = "Coadyuvante", Observacion = "Sin depósito" }
            };
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);

            var resultado = await servicio.GenerarPdfAsync(creada.Data!.Id);

            AssertPdfValido(resultado);
            var texto = ExtraerTextoPdf(resultado.Data!);
            Assert.Contains($"Orden de trabajo #{creada.Data.Id}", texto);
            Assert.Contains("Coadyuvante", texto);
        }

        [Fact]
        public async Task GenerarPdfAsync_CroquisConContentTypeNoCoincideOCorrupto_GeneraPdfValido()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 200,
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
                Id = 201,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Estado = EstadoOrdenTrabajo.Enviada,
                IdUsuarioResponsable = 1
            });
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 500,
                IdLicencia = 1,
                IdOrdenTrabajo = 200,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "croquis.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = PngValido.Length,
                Contenido = PngValido
            });
            var cabeceraPng = CrearPngCabecera(16, 16);
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 501,
                IdLicencia = 1,
                IdOrdenTrabajo = 201,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "croquis.png",
                ContentType = "image/png",
                TamanoBytes = cabeceraPng.Length,
                Contenido = cabeceraPng
            });
            var servicio = CrearServicio();

            AssertPdfValido(await servicio.GenerarPdfAsync(200));
            AssertPdfValido(await servicio.GenerarPdfAsync(201));
        }

        private static byte[] CrearPngCabecera(int ancho, int alto)
        {
            var bytes = new byte[33];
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
            bytes[24] = 8;
            return bytes;
        }

        [Fact]
        public async Task ExportarTrazabilidadCsv_CeldasConFormula_SeEscapanYNegativosNumericosNo()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new[]
            {
                new OrdenTrabajoDetalleDto { ProductoTexto = "=CMD", Observacion = "+SUM(1)" },
                new OrdenTrabajoDetalleDto { ProductoTexto = "@cmd", Observacion = "-cmd" },
                new OrdenTrabajoDetalleDto { ProductoTexto = "Normal", Observacion = "-5" }
            });
            var creada = await servicio.CrearAsync(dto);
            Assert.True(creada.Success, creada.ErrorMessage);

            var resultado = await servicio.ExportarTrazabilidadCsvAsync();

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Contains("'=CMD", resultado.Data);
            Assert.Contains("'+SUM(1)", resultado.Data);
            Assert.Contains("'@cmd", resultado.Data);
            Assert.Contains("'-cmd", resultado.Data);
            Assert.Contains(";-5;", resultado.Data);
            Assert.DoesNotContain("'-5", resultado.Data);
        }
    }

    public class Fase2CoberturaCierreNuevosOrdenTrabajoPdfWriterTests
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private static void AssertPdf(byte[] bytes)
        {
            Assert.NotNull(bytes);
            Assert.True(bytes.Length > 800);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, bytes.Take(5).ToArray());
        }

        private static string ExtraerTextoPdf(byte[] bytes)
        {
            using var reader = new PdfReader(new MemoryStream(bytes));
            using var pdf = new PdfDocument(reader);
            var texto = new StringBuilder();
            for (var pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
                texto.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
            return texto.ToString();
        }

        private static byte[] PngCabecera(int ancho, int alto)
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

        private static OrdenTrabajoPdfData DatosMinimos() => new()
        {
            Id = 42,
            EstadoNombre = "Enviada",
            CampaniaNombre = "Campaña",
            CampoNombre = "Campo",
            TipoLaborNombre = "Pulverizacion",
            FechaPlanificada = new DateOnly(2026, 12, 26)
        };

        [Fact]
        public void Generar_DataNula_LanzaArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => OrdenTrabajoPdfWriter.Generar(null!, null));
        }

        [Fact]
        public void Generar_DatosMinimosSinOpcionales_GeneraPdfValido()
        {
            var data = DatosMinimos();

            var bytes = OrdenTrabajoPdfWriter.Generar(data, null);

            AssertPdf(bytes);
            var texto = ExtraerTextoPdf(bytes);
            Assert.Contains("Orden de trabajo #42", texto);
            Assert.Contains("Estado: Enviada", texto);
            Assert.Contains("Sin productos detallados.", texto);
            Assert.Contains("Sin adjuntos.", texto);
            Assert.Contains("Sin croquis.", texto);
        }

        [Fact]
        public void Generar_MarcaSoloLogoNombreContactoOSinTexto_GeneraPdfValido()
        {
            var soloLogo = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "",
                LogoContenido = PngValido,
                LogoContentType = "image/png"
            };
            AssertPdf(OrdenTrabajoPdfWriter.Generar(DatosMinimos(), soloLogo));

            var soloNombre = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor Agro"
            };
            var bytesNombre = OrdenTrabajoPdfWriter.Generar(DatosMinimos(), soloNombre);
            AssertPdf(bytesNombre);
            Assert.Contains("Asesor Agro", ExtraerTextoPdf(bytesNombre));

            var soloContacto = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "   ",
                EmailContacto = "contacto@asesor.test"
            };
            var bytesContacto = OrdenTrabajoPdfWriter.Generar(DatosMinimos(), soloContacto);
            AssertPdf(bytesContacto);
            Assert.Contains("contacto@asesor.test", ExtraerTextoPdf(bytesContacto));

            var vacia = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "   "
            };
            AssertPdf(OrdenTrabajoPdfWriter.Generar(DatosMinimos(), vacia));
        }

        [Fact]
        public void Generar_LogoDimensionesBombaOCortado_IgnoraLogoYGeneraPdfValido()
        {
            var bomba = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = PngCabecera(3000, 3000)
            };
            AssertPdf(OrdenTrabajoPdfWriter.Generar(DatosMinimos(), bomba));

            var cortado = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }
            };
            AssertPdf(OrdenTrabajoPdfWriter.Generar(DatosMinimos(), cortado));

            var bytesInvalidos = new MarcaAsesor
            {
                IdLicencia = 1,
                NombreComercial = "Asesor",
                LogoContenido = new byte[] { 1, 2, 3 }
            };
            AssertPdf(OrdenTrabajoPdfWriter.Generar(DatosMinimos(), bytesInvalidos));
        }

        [Fact]
        public void Generar_CroquisConContentTypeNoPermitidoOContenidoInvalido_GeneraPdfValido()
        {
            var contentTypeInvalido = DatosMinimos();
            contentTypeInvalido.CroquisContenido = PngValido;
            contentTypeInvalido.CroquisContentType = "image/webp";
            AssertPdf(OrdenTrabajoPdfWriter.Generar(contentTypeInvalido, null));

            var contenidoInvalido = DatosMinimos();
            contenidoInvalido.CroquisContenido = PngCabecera(16, 16);
            contenidoInvalido.CroquisContentType = "image/png";
            AssertPdf(OrdenTrabajoPdfWriter.Generar(contenidoInvalido, null));
        }

        [Fact]
        public void Generar_DetallesSinDatosAdjuntosDeDistintosTamanoYPoligonoIdentico_GeneraPdfValido()
        {
            var data = DatosMinimos();
            data.Detalles = new List<OrdenTrabajoPdfDetalle>
            {
                new(),
                new()
                {
                    Producto = "Glifosato",
                    RegistroSENASA = "SENASA-1",
                    PrincipioActivo = "Glifosato",
                    CarenciaDias = 14,
                    PeriodoReingresoHoras = 24,
                    Dosis = 2.5m,
                    Unidad = "L",
                    Deposito = "Principal",
                    Observacion = "Ok"
                }
            };
            data.Adjuntos = new List<OrdenTrabajoPdfAdjunto>
            {
                new() { Id = 1, Tipo = "foto", NombreArchivo = "a.jpg", TamanoBytes = 500 },
                new() { Id = 2, Tipo = "foto", NombreArchivo = "b.jpg", TamanoBytes = 2048 },
                new() { Id = 3, Tipo = "remito", NombreArchivo = "c.pdf", TamanoBytes = 2 * 1024 * 1024 }
            };
            data.CoordenadasPoligono =
                "[{\"lat\":-34,\"lng\":-58},{\"lat\":-34,\"lng\":-58},{\"lat\":-34,\"lng\":-58}]";

            var bytes = OrdenTrabajoPdfWriter.Generar(data, null);

            AssertPdf(bytes);
            var texto = ExtraerTextoPdf(bytes);
            Assert.Contains("Glifosato", texto);
            Assert.Contains("SENASA-1", texto);
            Assert.Contains("Principal", texto);
            Assert.Contains("a.jpg", texto);
            Assert.Contains("c.pdf", texto);
        }

        [Fact]
        public void Generar_PoligonosLinealesVerticalYHorizontal_DibujaCroquisYGeneraPdf()
        {
            var vertical = DatosMinimos();
            vertical.CoordenadasPoligono =
                "[{\"lat\":-34,\"lng\":-58},{\"lat\":-35,\"lng\":-58},{\"lat\":-36,\"lng\":-58}]";
            AssertPdf(OrdenTrabajoPdfWriter.Generar(vertical, null));

            var horizontal = DatosMinimos();
            horizontal.CoordenadasPoligono =
                "[{\"lat\":-34,\"lng\":-58},{\"lat\":-34,\"lng\":-59},{\"lat\":-34,\"lng\":-60}]";
            AssertPdf(OrdenTrabajoPdfWriter.Generar(horizontal, null));
        }

        [Fact]
        public void ParsearPoligono_RamasInvalidasYClavesCaseInsensitive()
        {
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(null));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("   "));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("{}"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("123"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("\"texto\""));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("[1,2,3]"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("[{\"lat\":-34},{\"lat\":-35},{\"lat\":-36}]"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(
                "[{\"lat\":\"x\",\"lng\":-58},{\"lat\":-35,\"lng\":-58},{\"lat\":-36,\"lng\":-58}]"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(
                "[{\"lat\":-34,\"lng\":-58},{\"lat\":-35,\"lng\":-58}]"));
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono("["));

            var demasiados = "[" + string.Join(",",
                Enumerable.Repeat("{\"lat\":-34,\"lng\":-58}", OrdenTrabajoPdfWriter.MaxPuntosPoligono + 1)) + "]";
            Assert.Null(OrdenTrabajoPdfWriter.ParsearPoligono(demasiados));

            var mayusculas = OrdenTrabajoPdfWriter.ParsearPoligono(
                "[{\"LAT\":-34,\"LNG\":-58},{\"Lat\":-35,\"Lng\":-58},{\"LAT\":-36,\"LNG\":-58}]");
            Assert.NotNull(mayusculas);
            Assert.Equal(3, mayusculas!.Count);
            Assert.Equal(-34d, mayusculas[0].Lat);
            Assert.Equal(-58d, mayusculas[0].Lng);
        }
    }

    public class Fase2CoberturaCierreNuevosOrdenTrabajoAdjuntoTests : ServiceTestBase
    {
        private static byte[] PngBytes(int width = 16, int height = 16)
        {
            var bytes = new byte[33];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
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

        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();

        private OrdenTrabajoAdjuntoService CrearServicio(
            IUnitOfWork? unitOfWork = null,
            IConfiguration? configuration = null)
        {
            return new OrdenTrabajoAdjuntoService(
                unitOfWork ?? new UnitOfWork(DbContext),
                NullLogger<ServiceBase<AdjuntoOrdenTrabajo>>.Instance,
                GetService<IUserContext>(),
                configuration);
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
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
                Id = 3,
                IdLicencia = 1,
                Nombre = "Campaña vieja",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2025, 7, 1)
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo 1" });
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

        private sealed class ThrowingStream : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush() { }

            public override int Read(byte[] buffer, int offset, int count)
                => throw new IOException("fallo de lectura");

            public override long Seek(long offset, SeekOrigin origin)
                => throw new NotSupportedException();

            public override void SetLength(long value)
                => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
                => throw new NotSupportedException();
        }

        [Fact]
        public async Task SubirAsync_StreamQueFallaAlLeer_DevuelveValidacionYNoPersiste()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new ThrowingStream(), 24);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("No se pudo leer el archivo", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_SaveDevuelveCero_DevuelveSaveFailedYDesprendeEntidad()
        {
            await SembrarBaseAsync();
            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo guardar el adjunto", resultado.ErrorMessage);
            Assert.False(DbContext.ChangeTracker.Entries<AdjuntoOrdenTrabajo>().Any());
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_SaveLanzaExcepcion_DevuelveDatabaseErrorYDesprendeEntidad()
        {
            await SembrarBaseAsync();
            var uow = new CierreOrdenUnitOfWork(DbContext);
            uow.SaveHandler = () => throw new InvalidOperationException("fallo simulado");
            var servicio = CrearServicio(unitOfWork: uow);
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            Assert.Contains("No se pudo guardar el adjunto", resultado.ErrorMessage);
            Assert.False(DbContext.ChangeTracker.Entries<AdjuntoOrdenTrabajo>().Any());
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_SaveLanzaYContextoNoDisponible_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var uow = new CierreOrdenUnitOfWork(DbContext);
            uow.SaveHandler = () =>
            {
                uow.FallarContexto = true;
                throw new InvalidOperationException("contexto roto");
            };
            var servicio = CrearServicio(unitOfWork: uow);
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task SubirAsync_NombreLargoSinExtension_TruncaYRechazaExtension()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var bytes = JpegBytes();
            var nombre = new string('a', 300);

            var resultado = await servicio.SubirAsync(
                100, "foto", nombre, "image/jpeg", new MemoryStream(bytes), bytes.Length);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("extensión", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task SubirAsync_LimiteNoMultiploDe1024_FormateaEnBytes()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio(configuration: CrearConfig(("OrdenTrabajo:AdjuntoMaxBytes", "1500")));
            var bytes = JpegBytes();

            var resultado = await servicio.SubirAsync(
                100, "foto", "foto.jpg", "image/jpeg", new MemoryStream(bytes), 2000);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("1500 bytes", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.AdjuntosOrdenTrabajo.CountAsync());
        }

        [Fact]
        public async Task EliminarAsync_AdjuntoDeOrdenDeOtraCampania_DevuelveNotFoundYNoBorra()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 302,
                IdLicencia = 1,
                IdOrdenTrabajo = 101,
                Tipo = TiposAdjuntoOrdenTrabajo.Croquis,
                NombreArchivo = "vieja.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 4,
                Contenido = new byte[] { 1, 2, 3, 4 }
            });
            var servicio = CrearServicio();

            var resultado = await servicio.EliminarAsync(302);

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.AdjuntosOrdenTrabajo.CountAsync(a => a.Id == 302));
        }

        [Fact]
        public async Task EliminarAsync_SaveDevuelveCero_DevuelveSaveFailedYConservaFila()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new AdjuntoOrdenTrabajo
            {
                Id = 303,
                IdLicencia = 1,
                IdOrdenTrabajo = 100,
                Tipo = TiposAdjuntoOrdenTrabajo.Foto,
                NombreArchivo = "foto.jpg",
                ContentType = "image/jpeg",
                TamanoBytes = 2,
                Contenido = new byte[] { 1, 2 }
            });
            var uow = new CierreOrdenUnitOfWork(DbContext, () => Task.FromResult(0));
            var servicio = CrearServicio(unitOfWork: uow);

            var resultado = await servicio.EliminarAsync(303);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Contains("No se pudo eliminar", resultado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.AdjuntosOrdenTrabajo.CountAsync(a => a.Id == 303));
        }
    }
}
