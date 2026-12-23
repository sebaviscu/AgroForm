using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PlanLicenciaServiceTests : ServiceTestBase
    {
        private readonly IPlanLicenciaService _service;

        public PlanLicenciaServiceTests()
        {
            _service = GetService<IPlanLicenciaService>();
        }

        private Task SembrarLicenciaAsync(int id = 1, bool esPlanGratuito = true)
            => AddTestDataAsync(new Licencia
            {
                Id = id,
                RazonSocial = $"Licencia {id}",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        private PlanLicenciaService CrearServicio(
            int? idLicencia,
            int? idCampania = 1,
            IUnitOfWork? unitOfWork = null)
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            user.SetupGet(u => u.IdCampaña).Returns(idCampania);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            user.SetupGet(u => u.UserName).Returns("testuser");
            user.SetupGet(u => u.IsSuperAdmin).Returns(false);

            return new PlanLicenciaService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<PlanLicenciaService>.Instance,
                user.Object);
        }

        private static Campo Campo(int id = 0, decimal? superficie = null) => new()
        {
            Id = id,
            Nombre = $"Campo {id}",
            SuperficieHectareas = superficie,
            IdLicencia = 1
        };

        private static Lote Lote(int id = 0, decimal? superficie = null) => new()
        {
            Id = id,
            Nombre = $"Lote {id}",
            SuperficieHectareas = superficie,
            IdCampo = 1,
            IdCampania = 1,
            IdLicencia = 1
        };

        // ============================================================
        // Campos
        // ============================================================

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanGratuitoPrimero_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 100));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanGratuitoSegundoCampo_RechazaConPlanLimit()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 50));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal("El Plan Gratuito permite 1 campo. Actualizá tu plan para agregar más.", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanGratuitoSuperficieMayorA200_Rechaza()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 200.01m));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanGratuitoSuperficieExacta200_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 200m));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionCamposAsync_PlanGratuitoDosEnLote_Rechaza()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCamposAsync(new[]
            {
                Campo(superficie: 10),
                Campo(superficie: 10)
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionCamposAsync_PlanGratuitoUnoEnLote_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCamposAsync(new[] { Campo(superficie: 10) });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionCampoAsync_PlanGratuitoMismoCampo_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarActualizacionCampoAsync(Campo(1, 200));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionCampoAsync_PlanGratuitoSuperficieMayorA200_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarActualizacionCampoAsync(Campo(1, 201));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarActualizacionCampoAsync_PlanGratuitoCampoInexistente_PermiteParaQueBaseDevuelvaNotFound()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarActualizacionCampoAsync(Campo(999, 50));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionCampoAsync_PlanGratuitoConOtroCampoLegacy_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 50));
            await AddTestDataAsync(Campo(2, 50));

            var result = await _service.ValidarActualizacionCampoAsync(Campo(1, 60));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("1 campo", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_PlanNoGratuito_PermiteAunqueExistaCampo()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(Campo(1, 500));

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 1000));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_LicenciaInexistente_Permite()
        {
            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: 1000));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionCampoAsync_SinLicenciaActiva_DevuelveNoLicense()
        {
            var service = CrearServicio(idLicencia: null);

            var result = await service.ValidarCreacionCampoAsync(Campo());

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        // ============================================================
        // Lotes
        // ============================================================

        [Fact]
        public async Task ValidarCreacionLoteAsync_PlanGratuitoDiezLotes_PermiteYElOnceavoRechaza()
        {
            await SembrarLicenciaAsync();
            for (var i = 1; i <= 9; i++)
                await AddTestDataAsync(Lote(i));

            var decimo = await _service.ValidarCreacionLoteAsync(Lote());
            Assert.True(decimo.Success);

            await AddTestDataAsync(Lote(10));
            var onceavo = await _service.ValidarCreacionLoteAsync(Lote());

            Assert.False(onceavo.Success);
            Assert.Equal("PLAN_LIMIT", onceavo.ErrorCode);
            Assert.Equal("El Plan Gratuito permite hasta 10 lotes. Actualizá tu plan para agregar más.", onceavo.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionLoteAsync_PlanGratuitoSumaSuperficiesMayorA200_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 150));

            var result = await _service.ValidarCreacionLoteAsync(Lote(superficie: 60));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionLoteAsync_PlanGratuitoSumaSuperficiesExacta200_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 150));

            var result = await _service.ValidarCreacionLoteAsync(Lote(superficie: 50));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionLotesAsync_PlanGratuitoBatchExcedeCantidad_Rechaza()
        {
            await SembrarLicenciaAsync();
            for (var i = 1; i <= 9; i++)
                await AddTestDataAsync(Lote(i));

            var result = await _service.ValidarCreacionLotesAsync(new[] { Lote(), Lote() });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionLotesAsync_PlanGratuitoBatchExcedeSuperficie_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));

            var result = await _service.ValidarCreacionLotesAsync(new[]
            {
                Lote(superficie: 60),
                Lote(superficie: 50)
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionLotesAsync_PlanGratuitoBatchValido_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionLotesAsync(new[]
            {
                Lote(superficie: 100),
                Lote(superficie: 100)
            });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionLoteAsync_PlanGratuitoMismoLote_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));

            var result = await _service.ValidarActualizacionLoteAsync(Lote(1, 200));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionLoteAsync_PlanGratuitoSuperficieExcedida_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));
            await AddTestDataAsync(Lote(2, 100));

            var result = await _service.ValidarActualizacionLoteAsync(Lote(1, 150));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarActualizacionLoteAsync_PlanGratuitoLoteInexistente_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarActualizacionLoteAsync(Lote(999, 500));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionLoteAsync_PlanGratuitoLegacyMasDeDiezLotes_Rechaza()
        {
            await SembrarLicenciaAsync();
            for (var i = 1; i <= 11; i++)
                await AddTestDataAsync(Lote(i));

            var result = await _service.ValidarActualizacionLoteAsync(Lote(1));

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
        }

        // ============================================================
        // Usuarios
        // ============================================================

        [Fact]
        public async Task ValidarCreacionUsuarioAsync_PlanGratuitoPrimero_PermiteYSegundoRechaza()
        {
            await SembrarLicenciaAsync();

            var primero = await _service.ValidarCreacionUsuarioAsync(new Usuario
            {
                Nombre = "Uno",
                Email = "uno@test.local",
                IdLicencia = 1
            });
            Assert.True(primero.Success);

            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Uno",
                Email = "uno@test.local",
                Activo = false,
                IdLicencia = 1
            });

            var segundo = await _service.ValidarCreacionUsuarioAsync(new Usuario
            {
                Nombre = "Dos",
                Email = "dos@test.local",
                IdLicencia = 1
            });

            Assert.False(segundo.Success);
            Assert.Equal("PLAN_LIMIT", segundo.ErrorCode);
            Assert.Equal("El Plan Gratuito permite 1 usuario. Actualizá tu plan para agregar más.", segundo.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionUsuarioAsync_PlanNoGratuito_Permite()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Uno",
                Email = "uno@test.local",
                IdLicencia = 1
            });

            var result = await _service.ValidarCreacionUsuarioAsync(new Usuario
            {
                Nombre = "Dos",
                Email = "dos@test.local",
                IdLicencia = 1
            });

            Assert.True(result.Success);
        }

        // ============================================================
        // PDF de cierre
        // ============================================================

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_PlanGratuitoUnReporte_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 1",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.ValidarPdfCierreCampaniaAsync(1);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_PlanGratuitoDosReportesHistoricos_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 1",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 1",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.ValidarPdfCierreCampaniaAsync(1);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("PDF de cierre", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_CampaniaDeOtraLicencia_DevuelveNotFound()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña ajena",
                IdLicencia = 2,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.ValidarPdfCierreCampaniaAsync(2);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_LicenciaInexistente_Permite()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.ValidarPdfCierreCampaniaAsync(1);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_PlanNoGratuito_Permite()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var result = await _service.ValidarPdfCierreCampaniaAsync(1);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarPdfCierreCampaniaAsync_SinLicenciaActiva_DevuelveNoLicense()
        {
            var service = CrearServicio(idLicencia: null);

            var result = await service.ValidarPdfCierreCampaniaAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        // ============================================================
        // Información del plan y aislamiento
        // ============================================================

        [Fact]
        public async Task ObtenerInfoPlanAsync_PlanGratuito_DevuelveLimitesYUsoDeLaLicencia()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));
            await AddTestDataAsync(Lote(1, 10.5m));
            await AddTestDataAsync(Lote(2, 20m));
            await AddTestDataAsync(Lote(3, null));
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Uno",
                Email = "uno@test.local",
                IdLicencia = 1
            });
            // Datos de otra licencia no deben sumar al uso.
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Ajeno", IdLicencia = 2, SuperficieHectareas = 50 });
            await AddTestDataAsync(new Lote { Id = 4, Nombre = "Lote ajeno", IdLicencia = 2, IdCampo = 1, IdCampania = 1, SuperficieHectareas = 50 });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                Nombre = "Ajeno",
                Email = "ajeno@test.local",
                IdLicencia = 2
            });

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            var plan = result.Data;
            Assert.True(plan.EsPlanGratuito);
            Assert.Equal(PlanLicenciaService.MaxCampos, plan.MaxCampos);
            Assert.Equal(PlanLicenciaService.MaxLotes, plan.MaxLotes);
            Assert.Equal(PlanLicenciaService.MaxHectareas, plan.MaxHectareas);
            Assert.Equal(PlanLicenciaService.MaxUsuarios, plan.MaxUsuarios);
            Assert.Equal(PlanLicenciaService.MaxPdfPorCampania, plan.MaxPdfPorCampania);
            Assert.Equal(1, plan.CamposActuales);
            Assert.Equal(3, plan.LotesActuales);
            Assert.Equal(30.5m, plan.HectareasActuales);
            Assert.Equal(1, plan.UsuariosActuales);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_PlanNoGratuito_DevuelveEsPlanGratuitoFalse()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.False(result.Data!.EsPlanGratuito);
            Assert.Equal(0, result.Data.CamposActuales);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_LicenciaInexistente_DevuelvePlanNoGratuito()
        {
            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.False(result.Data!.EsPlanGratuito);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_SinLicenciaActiva_DevuelveNoLicense()
        {
            var service = CrearServicio(idLicencia: null);

            var result = await service.ObtenerInfoPlanAsync();

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        [Fact]
        public async Task PlanGratuito_AislamientoEntreLicencias_NoCuentaDatosDeOtraLicencia()
        {
            await SembrarLicenciaAsync(1);
            await SembrarLicenciaAsync(2);
            await AddTestDataAsync(Campo(1, 100));

            var anterior = TenantAccessor.Default;
            try
            {
                TenantAccessor.Default = new TenantScope(2, 1, 2, "usuario2", esSuperAdmin: false);
                var service = CrearServicio(idLicencia: 2);

                var info = await service.ObtenerInfoPlanAsync();
                Assert.True(info.Success);
                Assert.Equal(0, info.Data!.CamposActuales);

                var crear = await service.ValidarCreacionCampoAsync(new Campo
                {
                    Nombre = "Campo licencia 2",
                    SuperficieHectareas = 100,
                    IdLicencia = 2
                });
                Assert.True(crear.Success);
            }
            finally
            {
                TenantAccessor.Default = anterior;
            }
        }

        // ============================================================
        // Superficies inválidas y validaciones de rangos
        // ============================================================

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task ValidarCreacionCampoAsync_SuperficieCeroONegativa_RechazaAunEnPlanNoGratuito(decimal superficie)
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);

            var result = await _service.ValidarCreacionCampoAsync(Campo(superficie: superficie));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("mayor a cero", result.ErrorMessage);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task ValidarCreacionLoteAsync_SuperficieCeroONegativa_Rechaza(decimal superficie)
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionLoteAsync(Lote(superficie: superficie));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("mayor a cero", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarCreacionLotesAsync_ConNegativoEnBatch_Rechaza()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionLotesAsync(new[]
            {
                Lote(superficie: 10),
                Lote(superficie: -1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionCamposAsync_ConNegativoEnBatch_Rechaza()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarCreacionCamposAsync(new[]
            {
                Campo(superficie: 10),
                Campo(superficie: 0)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionCampoAsync_SuperficieCeroONegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarActualizacionCampoAsync(Campo(1, -1));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionLoteAsync_SuperficieCeroONegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));

            var result = await _service.ValidarActualizacionLoteAsync(Lote(1, 0));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionCamposAsync_PlanGratuitoMismoCampo_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarActualizacionCamposAsync(new[] { Campo(1, 200) });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionCamposAsync_PlanGratuitoConOtroCampoLegacy_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));
            await AddTestDataAsync(Campo(2, 100));

            var result = await _service.ValidarActualizacionCamposAsync(new[] { Campo(1, 50) });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionCamposAsync_SuperficieNegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarActualizacionCamposAsync(new[] { Campo(1, -10) });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionLotesAsync_PlanGratuitoMismoLote_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));

            var result = await _service.ValidarActualizacionLotesAsync(new[] { Lote(1, 200) });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionLotesAsync_PlanGratuitoSuperficieExcedida_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));
            await AddTestDataAsync(Lote(2, 100));

            var result = await _service.ValidarActualizacionLotesAsync(new[] { Lote(1, 150) });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidarActualizacionLotesAsync_PlanGratuitoLegacyMasDeDiezLotes_Rechaza()
        {
            await SembrarLicenciaAsync();
            for (var i = 1; i <= 11; i++)
                await AddTestDataAsync(Lote(i));

            var result = await _service.ValidarActualizacionLotesAsync(new[] { Lote(1) });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionLotesAsync_PlanGratuitoLoteInexistente_Permite()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ValidarActualizacionLotesAsync(new[] { Lote(999, 500) });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarActualizacionLotesAsync_SuperficieNegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(Lote(1, 100));

            var result = await _service.ValidarActualizacionLotesAsync(new[] { Lote(1, -1) });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionUsuariosAsync_PlanGratuito_PermiteUnoYRechazaDos()
        {
            await SembrarLicenciaAsync();
            var usuarios = new[]
            {
                new Usuario { Nombre = "Uno", Email = "uno@test.local", IdLicencia = 1 },
                new Usuario { Nombre = "Dos", Email = "dos@test.local", IdLicencia = 1 }
            };

            var dos = await _service.ValidarCreacionUsuariosAsync(usuarios);
            var uno = await _service.ValidarCreacionUsuariosAsync(new[] { usuarios[0] });

            Assert.False(dos.Success);
            Assert.Equal("PLAN_LIMIT", dos.ErrorCode);
            Assert.True(uno.Success);
        }

        [Fact]
        public async Task ValidarCreacionUsuariosAsync_PlanNoGratuito_PermiteVarios()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);

            var result = await _service.ValidarCreacionUsuariosAsync(new[]
            {
                new Usuario { Nombre = "Uno", Email = "uno@test.local", IdLicencia = 1 },
                new Usuario { Nombre = "Dos", Email = "dos@test.local", IdLicencia = 1 }
            });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCreacionCamposAsync_ConNull_DevuelveValidationError()
        {
            var coleccionNula = await _service.ValidarCreacionCamposAsync(null!);
            var elementoNulo = await _service.ValidarCreacionCampoAsync(null!);
            var listaConNulo = await _service.ValidarCreacionCamposAsync(new Campo[] { null! });

            Assert.False(coleccionNula.Success);
            Assert.Equal("VALIDATION_ERROR", coleccionNula.ErrorCode);
            Assert.False(elementoNulo.Success);
            Assert.Equal("VALIDATION_ERROR", elementoNulo.ErrorCode);
            Assert.False(listaConNulo.Success);
            Assert.Equal("VALIDATION_ERROR", listaConNulo.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionLotesAsync_ConNull_DevuelveValidationError()
        {
            var coleccionNula = await _service.ValidarCreacionLotesAsync(null!);
            var elementoNulo = await _service.ValidarCreacionLoteAsync(null!);
            var listaConNulo = await _service.ValidarCreacionLotesAsync(new Lote[] { null! });

            Assert.False(coleccionNula.Success);
            Assert.Equal("VALIDATION_ERROR", coleccionNula.ErrorCode);
            Assert.False(elementoNulo.Success);
            Assert.Equal("VALIDATION_ERROR", elementoNulo.ErrorCode);
            Assert.False(listaConNulo.Success);
            Assert.Equal("VALIDATION_ERROR", listaConNulo.ErrorCode);
        }

        [Fact]
        public async Task ValidarActualizacionCamposYLotesAsync_ConNull_DevuelveValidationError()
        {
            var campos = await _service.ValidarActualizacionCamposAsync(null!);
            var lotes = await _service.ValidarActualizacionLotesAsync(null!);

            Assert.False(campos.Success);
            Assert.Equal("VALIDATION_ERROR", campos.ErrorCode);
            Assert.False(lotes.Success);
            Assert.Equal("VALIDATION_ERROR", lotes.ErrorCode);
        }

        [Fact]
        public async Task ValidarCreacionUsuariosAsync_ConNull_DevuelveValidationError()
        {
            var coleccionNula = await _service.ValidarCreacionUsuariosAsync(null!);
            var elementoNulo = await _service.ValidarCreacionUsuarioAsync(null!);
            var listaConNulo = await _service.ValidarCreacionUsuariosAsync(new Usuario[] { null! });

            Assert.False(coleccionNula.Success);
            Assert.Equal("VALIDATION_ERROR", coleccionNula.ErrorCode);
            Assert.False(elementoNulo.Success);
            Assert.Equal("VALIDATION_ERROR", elementoNulo.ErrorCode);
            Assert.False(listaConNulo.Success);
            Assert.Equal("VALIDATION_ERROR", listaConNulo.ErrorCode);
        }

        [Fact]
        public async Task ValidarCamposDeLotesAsync_CampoValido_Permite()
        {
            await AddTestDataAsync(Campo(1, 100));

            var result = await _service.ValidarCamposDeLotesAsync(new[] { Lote(1, 10) });

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidarCamposDeLotesAsync_CampoInexistenteODeOtraLicencia_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Ajeno", IdLicencia = 2 });

            var ajeno = await _service.ValidarCamposDeLotesAsync(new[] { Lote(1, 10) });
            var idInvalido = await _service.ValidarCamposDeLotesAsync(new[]
            {
                new Lote { IdCampo = 0, IdCampania = 1, IdLicencia = 1 }
            });

            Assert.False(ajeno.Success);
            Assert.Equal("VALIDATION_ERROR", ajeno.ErrorCode);
            Assert.False(idInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", idInvalido.ErrorCode);
        }

        [Fact]
        public async Task ValidarCamposDeLotesAsync_ConNull_DevuelveValidationError()
        {
            var coleccionNula = await _service.ValidarCamposDeLotesAsync(null!);
            var elementoNulo = await _service.ValidarCamposDeLotesAsync(new Lote[] { null! });

            Assert.False(coleccionNula.Success);
            Assert.Equal("VALIDATION_ERROR", coleccionNula.ErrorCode);
            Assert.False(elementoNulo.Success);
            Assert.Equal("VALIDATION_ERROR", elementoNulo.ErrorCode);
        }

        [Fact]
        public async Task ValidarCamposDeLotesAsync_SinLicenciaActiva_DevuelveNoLicense()
        {
            var service = CrearServicio(idLicencia: null);

            var result = await service.ValidarCamposDeLotesAsync(new[] { Lote(1, 10) });

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        // ============================================================
        // Errores de base de datos
        // ============================================================

        [Fact]
        public async Task Validaciones_ErrorDeBaseDeDatos_DevuelvenDatabaseError()
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Licencia>()).Throws(new InvalidOperationException("base caída"));
            uow.Setup(u => u.Repository<Campo>()).Throws(new InvalidOperationException("base caída"));
            var service = CrearServicio(idLicencia: 1, unitOfWork: uow.Object);

            var validacion = await service.ValidarCreacionCampoAsync(Campo());
            var pdf = await service.ValidarPdfCierreCampaniaAsync(1);
            var info = await service.ObtenerInfoPlanAsync();
            var referencias = await service.ValidarCamposDeLotesAsync(new[] { Lote(1, 10) });

            Assert.False(validacion.Success);
            Assert.Equal("DATABASE_ERROR", validacion.ErrorCode);
            Assert.False(pdf.Success);
            Assert.Equal("DATABASE_ERROR", pdf.ErrorCode);
            Assert.False(info.Success);
            Assert.Equal("DATABASE_ERROR", info.ErrorCode);
            Assert.False(referencias.Success);
            Assert.Equal("DATABASE_ERROR", referencias.ErrorCode);
        }
    }
}
