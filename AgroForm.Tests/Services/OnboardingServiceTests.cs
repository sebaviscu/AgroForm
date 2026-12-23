using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class OnboardingServiceTests : ServiceTestBase
    {
        private readonly IOnboardingService _service;

        public OnboardingServiceTests()
        {
            _service = GetService<IOnboardingService>();
        }

        private Task SembrarLicenciaAsync(int id = 1, bool esPlanGratuito = true)
            => AddTestDataAsync(new Licencia
            {
                Id = id,
                RazonSocial = $"Licencia {id}",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        private Task SembrarCampaniaAsync(int id = 1, int idLicencia = 1)
            => AddTestDataAsync(new Campania
            {
                Id = id,
                Nombre = $"Campaña {id}",
                IdLicencia = idLicencia,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

        private Task SembrarLoteAsync(int id = 1, int idCampania = 1, int idLicencia = 1)
            => AddTestDataAsync(new Lote
            {
                Id = id,
                Nombre = $"Lote {id}",
                IdCampo = 1,
                IdCampania = idCampania,
                IdLicencia = idLicencia,
                SuperficieHectareas = 10
            });

        private Task SembrarSiembraAsync(int id = 1, int idCampania = 1, int idLicencia = 1)
            => AddTestDataAsync(new Siembra
            {
                Id = id,
                IdCampania = idCampania,
                IdLicencia = idLicencia,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });

        private Task SembrarReporteAsync(int id = 1, int idCampania = 1, int idLicencia = 1)
            => AddTestDataAsync(new ReporteCierreCampania
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                NombreCampania = $"Campaña {idCampania}",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime(),
                FechaCreacion = TimeHelper.GetArgentinaTime()
            });

        private OnboardingService CrearServicio(
            int? idLicencia,
            int? idCampania,
            IUnitOfWork? unitOfWork = null,
            IPlanLicenciaService? planLicenciaService = null)
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            user.SetupGet(u => u.IdCampaña).Returns(idCampania);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            user.SetupGet(u => u.UserName).Returns("testuser");
            user.SetupGet(u => u.IsSuperAdmin).Returns(false);

            var uow = unitOfWork ?? GetService<IUnitOfWork>();
            var plan = planLicenciaService
                ?? new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user.Object);

            return new OnboardingService(
                uow,
                NullLogger<OnboardingService>.Instance,
                user.Object,
                plan);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_SinDatos_DevuelveCeroPasosYPlanGratuito()
        {
            await SembrarLicenciaAsync();

            var result = await _service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            var dto = result.Data!;
            Assert.True(dto.EsPlanGratuito);
            Assert.False(dto.TieneCampo);
            Assert.False(dto.TieneLote);
            Assert.False(dto.TieneCampania);
            Assert.False(dto.TieneLabor);
            Assert.False(dto.TieneCierreCampania);
            Assert.Equal(0, dto.PasosCompletados);
            Assert.Equal(5, dto.TotalPasos);
            Assert.Equal(0, dto.Porcentaje);
            Assert.False(dto.Completado);
            Assert.Equal(PlanLicenciaService.MaxCampos, dto.MaxCampos);
            Assert.Equal(PlanLicenciaService.MaxLotes, dto.MaxLotes);
            Assert.Equal(PlanLicenciaService.MaxHectareas, dto.MaxHectareas);
            Assert.Equal(PlanLicenciaService.MaxUsuarios, dto.MaxUsuarios);
            Assert.Equal(PlanLicenciaService.MaxPdfPorCampania, dto.MaxPdfPorCampania);
            Assert.Equal(0, dto.CamposActuales);
            Assert.Equal(0, dto.LotesActuales);
            Assert.Equal(0, dto.HectareasActuales);
            Assert.Equal(0, dto.UsuariosActuales);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_ConTodosLosPasos_DevuelveCompletado()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await SembrarLoteAsync();
            await SembrarSiembraAsync();
            await SembrarReporteAsync();

            var result = await _service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            var dto = result.Data!;
            Assert.True(dto.TieneCampo);
            Assert.True(dto.TieneLote);
            Assert.True(dto.TieneCampania);
            Assert.True(dto.TieneLabor);
            Assert.True(dto.TieneCierreCampania);
            Assert.Equal(5, dto.PasosCompletados);
            Assert.Equal(5, dto.TotalPasos);
            Assert.Equal(100, dto.Porcentaje);
            Assert.True(dto.Completado);
            Assert.Equal(1, dto.CamposActuales);
            Assert.Equal(1, dto.LotesActuales);
            Assert.Equal(10m, dto.HectareasActuales);
        }

        [Theory]
        [InlineData("Siembra")]
        [InlineData("Riego")]
        [InlineData("Fertilizacion")]
        [InlineData("Pulverizacion")]
        [InlineData("Monitoreo")]
        [InlineData("AnalisisSuelo")]
        [InlineData("Cosecha")]
        [InlineData("OtraLabor")]
        [InlineData("Acopio")]
        public async Task ObtenerOnboardingAsync_ConCadaTipoDeLabor_DevuelveTieneLabor(string tipo)
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            await SembrarLaborAsync(tipo);

            var result = await _service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.TieneLabor);
            Assert.True(result.Data.TieneCampania);
            Assert.Equal(2, result.Data.PasosCompletados);
            Assert.Equal(40, result.Data.Porcentaje);
        }

        private Task SembrarLaborAsync(string tipo)
        {
            var fecha = TimeHelper.GetArgentinaTime();
            if (tipo == nameof(Siembra))
            {
                return AddTestDataAsync(new Siembra
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdCultivo = 1,
                    IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(Riego))
            {
                return AddTestDataAsync(new Riego
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(Fertilizacion))
            {
                return AddTestDataAsync(new Fertilizacion
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(Pulverizacion))
            {
                return AddTestDataAsync(new Pulverizacion
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(Monitoreo))
            {
                return AddTestDataAsync(new Monitoreo
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(AnalisisSuelo))
            {
                return AddTestDataAsync(new AnalisisSuelo
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(Cosecha))
            {
                return AddTestDataAsync(new Cosecha
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1,
                    IdCultivo = 1, Fecha = fecha
                });
            }

            if (tipo == nameof(OtraLabor))
            {
                return AddTestDataAsync(new OtraLabor
                {
                    Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1, Fecha = fecha
                });
            }

            return AddTestDataAsync(new Acopio
            {
                Id = 1, IdCampania = 1, IdLicencia = 1, IdLote = 1, IdTipoActividad = 1,
                IdCultivo = 1, Fecha = fecha, TipoAcopio = EnumClass.TipoAcopio.SiloBolsa, Codigo = "A1"
            });
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_ConDatosDeOtraLicencia_NoLosCuenta()
        {
            await SembrarLicenciaAsync(1);
            await SembrarLicenciaAsync(2);
            await SembrarCampaniaAsync(2, idLicencia: 2);
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });
            await SembrarLoteAsync(2, idCampania: 2, idLicencia: 2);
            await SembrarSiembraAsync(2, idCampania: 2, idLicencia: 2);
            await SembrarReporteAsync(2, idCampania: 2, idLicencia: 2);

            var result = await _service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            Assert.False(result.Data!.TieneCampo);
            Assert.False(result.Data.TieneLote);
            Assert.False(result.Data.TieneCampania);
            Assert.False(result.Data.TieneLabor);
            Assert.False(result.Data.TieneCierreCampania);
            Assert.Equal(0, result.Data.PasosCompletados);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_ConCampaniaActiva_FiltraLoteLaborYCierrePorCampania()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(1);
            await SembrarCampaniaAsync(2);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await SembrarLoteAsync(1, idCampania: 2);
            await SembrarSiembraAsync(1, idCampania: 2);
            await SembrarReporteAsync(1, idCampania: 2);

            var result = await _service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            var dto = result.Data!;
            Assert.True(dto.TieneCampo);
            Assert.True(dto.TieneCampania);
            Assert.False(dto.TieneLote);
            Assert.False(dto.TieneLabor);
            Assert.False(dto.TieneCierreCampania);
            Assert.Equal(2, dto.PasosCompletados);
            Assert.Equal(40, dto.Porcentaje);
            Assert.False(dto.Completado);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_SinCampaniaActiva_EvaluaLoteLaborYCierreEnLaLicencia()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(2);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await SembrarLoteAsync(1, idCampania: 2);
            await SembrarSiembraAsync(1, idCampania: 2);
            await SembrarReporteAsync(1, idCampania: 2);
            var service = CrearServicio(idLicencia: 1, idCampania: null);

            var result = await service.ObtenerOnboardingAsync();

            Assert.True(result.Success);
            var dto = result.Data!;
            Assert.True(dto.TieneCampo);
            Assert.True(dto.TieneLote);
            Assert.True(dto.TieneCampania);
            Assert.True(dto.TieneLabor);
            Assert.True(dto.TieneCierreCampania);
            Assert.Equal(5, dto.PasosCompletados);
            Assert.True(dto.Completado);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_SinLicenciaActiva_DevuelveNoLicense()
        {
            var service = CrearServicio(idLicencia: null, idCampania: 1);

            var result = await service.ObtenerOnboardingAsync();

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerOnboardingAsync_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ObtenerInfoPlanAsync())
                .ReturnsAsync(OperationResult<PlanLicenciaDto>.SuccessResult(new PlanLicenciaDto
                {
                    EsPlanGratuito = true,
                    MaxCampos = 1,
                    MaxLotes = 10,
                    MaxHectareas = 200,
                    MaxUsuarios = 1
                }));

            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>()).Throws(new InvalidOperationException("base caída"));
            var service = CrearServicio(1, 1, uow.Object, plan.Object);

            var result = await service.ObtenerOnboardingAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
