using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ImportacionPreviewLimitesTests : ServiceTestBase
    {
        private ImportacionService CrearServicio(
            ICampoService? campo = null,
            ILoteService? lote = null,
            IPlanLicenciaService? plan = null,
            IUserContext? user = null)
        {
            return new ImportacionService(
                GetService<IUnitOfWork>(),
                campo ?? GetService<ICampoService>(),
                lote ?? GetService<ILoteService>(),
                plan ?? GetService<IPlanLicenciaService>(),
                user ?? GetService<IUserContext>(),
                GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
        }

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private static PlanLicencia PlanGratuito() => new()
        {
            Id = 1,
            Codigo = PlanLicencia.CodigoGratuito,
            Nombre = "Gratuito",
            Descripcion = "Plan gratuito Campo Único",
            PrecioMensual = 0,
            PeriodicidadMeses = 1,
            DiasPrueba = 0,
            MaxCampos = 1,
            MaxHectareas = 200,
            MaxLotes = 10,
            MaxUsuarios = 1,
            MaxCampanias = 1,
            MaxPdfPorCampania = 1,
            PermiteMarcaAsesor = false,
            PermiteSatelite = false,
            PermiteIA = false,
            Activo = true,
            Orden = 1
        };

        private async Task SembrarPlanGratuitoAsync()
        {
            await AddTestDataAsync(PlanGratuito());
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia Gratuito",
                Activo = true,
                EsPlanGratuito = true,
                IdPlan = 1
            });
        }

        private async Task SeedCampaniaAsync(int id = 1, int licencia = 1)
        {
            await AddTestDataAsync(new Campania
            {
                Id = id,
                Nombre = $"Campaña {id}",
                IdLicencia = licencia,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private static Campo CrearCampo(int id, int licencia, string nombre) => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = licencia,
            Latitud = -34,
            Longitud = -58,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private static Lote CrearLote(
            int id,
            int licencia,
            int idCampo,
            int idCampania,
            string nombre,
            decimal? superficie = null) => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = licencia,
            IdCampo = idCampo,
            IdCampania = idCampania,
            SuperficieHectareas = superficie,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private static string CsvQueExcedeGratuito()
        {
            var lotes = Enumerable.Range(1, 11)
                .Select(i => $"Campo A,Lote {i},20,-34,-58");
            return "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                   string.Join("\n", lotes) + "\n" +
                   "Campo B,,30,-34,-58\n";
        }

        [Fact]
        public async Task PrevisualizarAsync_PlanGratuitoArchivoExcedido_AdvierteSinPersistir()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var result = await servicio.PrevisualizarAsync("excedido.csv", Utf8(CsvQueExcedeGratuito()));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.True(preview.ExcedeLimites);
            Assert.Equal(
                "El archivo supera los límites de tu plan Gratuito: campos 2/1, lotes 11/10, superficie 250/200 ha. " +
                "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.",
                preview.AdvertenciaPlan);
            Assert.Equal("Gratuito", preview.PlanCodigo);
            Assert.Equal(12, preview.TotalFilas);
            Assert.Equal(12, preview.FilasValidas);

            var uso = preview.UsoProyectado;
            Assert.Equal(0, uso.CamposActuales);
            Assert.Equal(2, uso.CamposNuevos);
            Assert.Equal(2, uso.CamposProyectados);
            Assert.Equal(1, uso.MaxCampos);
            Assert.Equal(0, uso.LotesActuales);
            Assert.Equal(11, uso.LotesNuevos);
            Assert.Equal(11, uso.LotesProyectados);
            Assert.Equal(10, uso.MaxLotes);
            Assert.Equal(0m, uso.HectareasActuales);
            Assert.Equal(250m, uso.HectareasNuevas);
            Assert.Equal(250m, uso.HectareasProyectadas);
            Assert.Equal(200m, uso.MaxHectareas);
            Assert.True(uso.EsPlanGratuito);
            Assert.Equal("Gratuito", uso.PlanNombre);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task PrevisualizarAsync_ArchivoDentroDeLimites_NoAdvierteYProyectaUso()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            var servicio = CrearServicio();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo A,Lote 1,60,-34,-58\n" +
                      "Campo A,Lote 2,40,-34,-58\n" +
                      "Campo Error,Lote 3,10,,\n";

            var result = await servicio.PrevisualizarAsync("valido.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.False(preview.ExcedeLimites);
            Assert.Null(preview.AdvertenciaPlan);
            Assert.Equal("Gratuito", preview.PlanCodigo);
            Assert.Equal(3, preview.TotalFilas);
            Assert.Equal(2, preview.FilasValidas);
            Assert.Equal(1, preview.FilasConError);

            var uso = preview.UsoProyectado;
            Assert.Equal(0, uso.CamposActuales);
            Assert.Equal(1, uso.CamposNuevos);
            Assert.Equal(1, uso.CamposProyectados);
            Assert.Equal(1, uso.MaxCampos);
            Assert.Equal(0, uso.LotesActuales);
            Assert.Equal(2, uso.LotesNuevos);
            Assert.Equal(2, uso.LotesProyectados);
            Assert.Equal(10, uso.MaxLotes);
            Assert.Equal(0m, uso.HectareasActuales);
            Assert.Equal(100m, uso.HectareasNuevas);
            Assert.Equal(100m, uso.HectareasProyectadas);
            Assert.Equal(200m, uso.MaxHectareas);
            Assert.True(uso.EsPlanGratuito);
        }

        [Fact]
        public async Task PrevisualizarAsync_UsoExistenteSeSumaYExcedeLimites()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Existente"));
            for (var i = 1; i <= 9; i++)
            {
                await AddTestDataAsync(CrearLote(100 + i, 1, 10, 1, $"Lote Existente {i}", 20m));
            }

            var csv = "Campo,Lote,Superficie (Ha)\n" +
                      "Campo Existente,Lote Nuevo 1,10\n" +
                      "Campo Existente,Lote Nuevo 2,15\n" +
                      "Campo Existente,,5\n";

            var result = await CrearServicio().PrevisualizarAsync("existentes.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(2, preview.FilasValidas);
            Assert.Equal(1, preview.FilasOmitidas);
            Assert.True(preview.ExcedeLimites);
            Assert.Equal(
                "El archivo supera los límites de tu plan Gratuito: lotes 11/10, superficie 205/200 ha. " +
                "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.",
                preview.AdvertenciaPlan);

            var uso = preview.UsoProyectado;
            Assert.Equal(1, uso.CamposActuales);
            Assert.Equal(0, uso.CamposNuevos);
            Assert.Equal(1, uso.CamposProyectados);
            Assert.Equal(1, uso.MaxCampos);
            Assert.Equal(9, uso.LotesActuales);
            Assert.Equal(2, uso.LotesNuevos);
            Assert.Equal(11, uso.LotesProyectados);
            Assert.Equal(10, uso.MaxLotes);
            Assert.Equal(180m, uso.HectareasActuales);
            Assert.Equal(25m, uso.HectareasNuevas);
            Assert.Equal(205m, uso.HectareasProyectadas);
            Assert.Equal(200m, uso.MaxHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_PlanPagoSinLimites_NoAdvierteYExponeMaximosNulos()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                Descripcion = "Plan pago sin límites",
                PrecioMensual = 29900,
                PeriodicidadMeses = 1,
                DiasPrueba = 30,
                MaxCampos = null,
                MaxHectareas = null,
                MaxLotes = null,
                MaxUsuarios = null,
                MaxCampanias = null,
                MaxPdfPorCampania = null,
                PermiteMarcaAsesor = true,
                PermiteSatelite = true,
                PermiteIA = true,
                Activo = true,
                Orden = 2
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia Premium",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 2
            });
            await SeedCampaniaAsync();

            var result = await CrearServicio().PrevisualizarAsync("premium.csv", Utf8(CsvQueExcedeGratuito()));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.False(preview.ExcedeLimites);
            Assert.Null(preview.AdvertenciaPlan);
            Assert.Equal("Premium", preview.PlanCodigo);
            var uso = preview.UsoProyectado;
            Assert.Equal(0, uso.CamposActuales);
            Assert.Equal(2, uso.CamposNuevos);
            Assert.Equal(2, uso.CamposProyectados);
            Assert.Null(uso.MaxCampos);
            Assert.Equal(0, uso.LotesActuales);
            Assert.Equal(11, uso.LotesNuevos);
            Assert.Equal(11, uso.LotesProyectados);
            Assert.Null(uso.MaxLotes);
            Assert.Equal(0m, uso.HectareasActuales);
            Assert.Equal(250m, uso.HectareasNuevas);
            Assert.Equal(250m, uso.HectareasProyectadas);
            Assert.Null(uso.MaxHectareas);
            Assert.False(uso.EsPlanGratuito);
            Assert.Equal("Premium", uso.PlanNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_SoloExcedeLotes_AdvertenciaMencionaSoloEseLimite()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      string.Join("\n", Enumerable.Range(1, 11).Select(i => $"Campo A,Lote {i},1,-34,-58")) + "\n";

            var result = await CrearServicio().PrevisualizarAsync("lotes.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.True(preview.ExcedeLimites);
            Assert.Equal(
                "El archivo supera los límites de tu plan Gratuito: lotes 11/10. " +
                "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.",
                preview.AdvertenciaPlan);
            Assert.DoesNotContain("campos", preview.AdvertenciaPlan!);
            Assert.DoesNotContain("superficie", preview.AdvertenciaPlan!);
            Assert.Equal(11, preview.UsoProyectado.LotesProyectados);
            Assert.Equal(10, preview.UsoProyectado.MaxLotes);
        }

        [Fact]
        public async Task PrevisualizarAsync_PlanFalla_DevuelvePreviewSinAdvertencia()
        {
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(10, 1, "Campo Existente"));
            await AddTestDataAsync(CrearLote(11, 1, 10, 1, "Lote Existente", 50m));
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Nuevo,Lote Nuevo,10,-34,-58\n";

            var planFalla = new Mock<IPlanLicenciaService>();
            planFalla
                .Setup(p => p.ObtenerInfoPlanAsync())
                .ReturnsAsync(OperationResult<PlanLicenciaDto>.Failure(
                    "No se pudo obtener la información del plan.", "DATABASE_ERROR"));

            var result = await CrearServicio(plan: planFalla.Object).PrevisualizarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.False(preview.ExcedeLimites);
            Assert.Null(preview.AdvertenciaPlan);
            Assert.Null(preview.PlanCodigo);
            var uso = preview.UsoProyectado;
            Assert.Equal(0, uso.CamposActuales);
            Assert.Equal(1, uso.CamposNuevos);
            Assert.Equal(1, uso.CamposProyectados);
            Assert.Null(uso.MaxCampos);
            Assert.Equal(0, uso.LotesActuales);
            Assert.Equal(1, uso.LotesNuevos);
            Assert.Equal(1, uso.LotesProyectados);
            Assert.Null(uso.MaxLotes);
            Assert.Equal(0m, uso.HectareasActuales);
            Assert.Equal(10m, uso.HectareasNuevas);
            Assert.Equal(10m, uso.HectareasProyectadas);
            Assert.Null(uso.MaxHectareas);
            Assert.False(uso.EsPlanGratuito);
            Assert.Null(uso.PlanNombre);

            var planExcepcion = new Mock<IPlanLicenciaService>();
            planExcepcion
                .Setup(p => p.ObtenerInfoPlanAsync())
                .ThrowsAsync(new InvalidOperationException("boom plan"));

            var resultExcepcion = await CrearServicio(plan: planExcepcion.Object).PrevisualizarAsync("x.csv", Utf8(csv));

            Assert.True(resultExcepcion.Success, resultExcepcion.ErrorMessage);
            Assert.False(resultExcepcion.Data!.ExcedeLimites);
            Assert.Null(resultExcepcion.Data.AdvertenciaPlan);
            Assert.Equal(1, resultExcepcion.Data.UsoProyectado.CamposNuevos);
            Assert.Null(resultExcepcion.Data.UsoProyectado.MaxCampos);
        }

        [Fact]
        public async Task PrevisualizarAsync_DatosDeOtraLicencia_NoCuentanEnUsoNiCamposExistentes()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            await AddTestDataAsync(CrearCampo(20, 2, "Campo Ajeno"));
            for (var i = 1; i <= 3; i++)
            {
                await AddTestDataAsync(CrearLote(20 + i, 2, 20, 2, $"Lote Ajeno {i}", 100m));
            }

            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Ajeno,Lote Propio,50,-34,-58\n";

            var result = await CrearServicio().PrevisualizarAsync("ajeno.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.False(preview.ExcedeLimites);
            Assert.Null(preview.AdvertenciaPlan);
            Assert.Equal("Valida", preview.Filas[0].Estado);
            Assert.Equal("Se creará el campo y el lote.", preview.Filas[0].Mensaje);
            var uso = preview.UsoProyectado;
            Assert.Equal(0, uso.CamposActuales);
            Assert.Equal(1, uso.CamposNuevos);
            Assert.Equal(1, uso.CamposProyectados);
            Assert.Equal(0, uso.LotesActuales);
            Assert.Equal(1, uso.LotesNuevos);
            Assert.Equal(1, uso.LotesProyectados);
            Assert.Equal(0m, uso.HectareasActuales);
            Assert.Equal(50m, uso.HectareasNuevas);
            Assert.Equal(50m, uso.HectareasProyectadas);
            Assert.Equal(1, uso.MaxCampos);
            Assert.Equal(10, uso.MaxLotes);
            Assert.Equal(200m, uso.MaxHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_CampoNuevoConLoteYFilaSinLotePosterior_ReplicaSemanticaDeConfirmacion()
        {
            await SembrarPlanGratuitoAsync();
            await SeedCampaniaAsync();
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo Nuevo,Lote A,1,-34,-58\n" +
                      "Campo Nuevo,Lote B,,-34,-58\n" +
                      "Campo Nuevo,,5,-34,-58\n";

            var result = await CrearServicio().PrevisualizarAsync("orden.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.Equal(3, preview.FilasValidas);
            Assert.False(preview.ExcedeLimites);
            var uso = preview.UsoProyectado;
            Assert.Equal(1, uso.CamposNuevos);
            Assert.Equal(2, uso.LotesNuevos);
            Assert.Equal(1m, uso.HectareasNuevas);
            Assert.Equal(1m, uso.HectareasProyectadas);
        }

        [Fact]
        public async Task PrevisualizarAsync_PlanPersonalizadoConLimite_UsaCodigoSiFaltaNombre()
        {
            await SeedCampaniaAsync();
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ObtenerInfoPlanAsync()).ReturnsAsync(
                OperationResult<PlanLicenciaDto>.SuccessResult(new PlanLicenciaDto
                {
                    EsPlanGratuito = false,
                    PlanCodigo = "Personalizado",
                    PlanNombre = null,
                    MaxCampos = 1,
                    MaxLotes = 0,
                    MaxHectareas = 0,
                    CamposActuales = 0,
                    LotesActuales = 0,
                    HectareasActuales = 0
                }));
            var csv = "Campo,Lote,Latitud,Longitud\n" +
                      "Campo A,,-34,-58\n" +
                      "Campo B,,-34,-58\n";

            var result = await CrearServicio(plan: plan.Object).PrevisualizarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.True(preview.ExcedeLimites);
            Assert.Equal("Personalizado", preview.PlanCodigo);
            Assert.Equal(
                "El archivo supera los límites de tu plan Personalizado: campos 2/1. " +
                "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.",
                preview.AdvertenciaPlan);
            Assert.Equal(2, preview.UsoProyectado.CamposNuevos);
            Assert.Null(preview.UsoProyectado.MaxLotes);
            Assert.Null(preview.UsoProyectado.MaxHectareas);
            Assert.False(preview.UsoProyectado.EsPlanGratuito);
            Assert.Null(preview.UsoProyectado.PlanNombre);
        }

        [Fact]
        public async Task PrevisualizarAsync_PlanSinNombreNiCodigo_UsaPlanActualEnAdvertencia()
        {
            await SeedCampaniaAsync();
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ObtenerInfoPlanAsync()).ReturnsAsync(
                OperationResult<PlanLicenciaDto>.SuccessResult(new PlanLicenciaDto
                {
                    EsPlanGratuito = false,
                    PlanCodigo = null,
                    PlanNombre = null,
                    MaxCampos = 0,
                    MaxLotes = 1,
                    MaxHectareas = 0,
                    CamposActuales = 0,
                    LotesActuales = 0,
                    HectareasActuales = 0
                }));
            var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                      "Campo A,Lote 1,1,-34,-58\n" +
                      "Campo A,Lote 2,1,-34,-58\n";

            var result = await CrearServicio(plan: plan.Object).PrevisualizarAsync("x.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var preview = result.Data!;
            Assert.True(preview.ExcedeLimites);
            Assert.Null(preview.PlanCodigo);
            Assert.Equal(
                "El archivo supera los límites de tu plan actual: lotes 2/1. " +
                "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.",
                preview.AdvertenciaPlan);
            Assert.Null(preview.UsoProyectado.MaxCampos);
            Assert.Equal(1, preview.UsoProyectado.MaxLotes);
            Assert.Null(preview.UsoProyectado.MaxHectareas);
            Assert.Null(preview.UsoProyectado.PlanNombre);
        }
    }
}
