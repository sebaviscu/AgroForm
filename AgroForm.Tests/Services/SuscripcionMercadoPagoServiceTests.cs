using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SuscripcionMercadoPagoServiceTests : SuscripcionMercadoPagoTestBase
    {
        private static MercadoPagoPreapprovalDto PreapprovalDto(
            string id = "pre-1",
            string estado = "pending",
            string? externalReference = "licencia-1-abc",
            string? preapprovalPlanId = null,
            string? payerEmail = null,
            string? initPoint = "https://mp.test/init",
            string? sandboxInitPoint = "https://sandbox.mp.test/init",
            decimal monto = 29900m,
            string moneda = "ARS",
            int frecuencia = 1,
            string? statusDetail = null)
        {
            return new MercadoPagoPreapprovalDto
            {
                Id = id,
                Estado = estado,
                ExternalReference = externalReference,
                PreapprovalPlanId = preapprovalPlanId,
                PayerEmail = payerEmail,
                InitPoint = initPoint,
                SandboxInitPoint = sandboxInitPoint,
                Monto = monto,
                Moneda = moneda,
                FrecuenciaMeses = frecuencia,
                StatusDetail = statusDetail
            };
        }

        private async Task SembrarPlanesBaseAsync()
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2, "mp-plan-2", maxCampos: null,
                permiteSatelite: true, permiteIA: true);
            await AgregarPlanAsync(3, PlanLicencia.CodigoAsesorEmpresa, "Asesor/Empresa", 59900m, 1, true, 3,
                permiteSatelite: true, permiteIA: true);
        }

        // ============================================================
        // Checkout
        // ============================================================

        [Fact]
        public async Task CrearCheckout_PorIdPlan_SandboxYBackUrlConfigurada_CreaSuscripcionPendiente()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            MercadoPagoPreapprovalRequest? capturado = null;
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .Callback<MercadoPagoPreapprovalRequest, CancellationToken>((r, _) => capturado = r)
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-checkout-1",
                    estado: "",
                    externalReference: "",
                    preapprovalPlanId: "",
                    payerEmail: "pagador@test.local",
                    initPoint: "https://mp.test/init",
                    sandboxInitPoint: "https://sandbox.mp.test/init",
                    monto: 0,
                    moneda: "",
                    frecuencia: 0,
                    statusDetail: "detalle"));

            var service = CrearServicio(
                CrearUserContext(1),
                CrearConfig(useSandbox: true, backUrl: "https://app.test/retorno"));

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(capturado);
            Assert.StartsWith("licencia-1-", capturado!.ExternalReference);
            Assert.Equal("https://app.test/retorno", capturado.BackUrl);
            Assert.Equal("pending", capturado.Status);
            Assert.Equal(29900m, capturado.Monto);
            Assert.Equal("ARS", capturado.Moneda);
            Assert.Equal(1, capturado.FrecuenciaMeses);
            Assert.NotNull(capturado.FechaInicio);

            var dto = result.Data!;
            Assert.True(dto.IdSuscripcion > 0);
            Assert.Equal("pre-checkout-1", dto.PreapprovalId);
            Assert.Equal("pending", dto.Estado);
            Assert.Equal(2, dto.IdPlan);
            Assert.Equal("Premium", dto.PlanNombre);
            Assert.Equal(29900m, dto.Monto);
            Assert.Equal("ARS", dto.Moneda);
            Assert.Equal(1, dto.FrecuenciaMeses);
            Assert.Equal("https://sandbox.mp.test/init", dto.UrlCheckout);
            Assert.Equal("https://mp.test/init", dto.InitPoint);
            Assert.Equal("https://sandbox.mp.test/init", dto.SandboxInitPoint);
            Assert.StartsWith("licencia-1-", dto.ExternalReference);

            var guardada = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(1, guardada.IdLicencia);
            Assert.Equal(2, guardada.IdPlan);
            Assert.Equal("mp-plan-2", guardada.PreapprovalPlanId);
            Assert.Equal("pre-checkout-1", guardada.PreapprovalId);
            Assert.Equal("pending", guardada.Estado);
            Assert.Equal("pagador@test.local", guardada.PayerEmail);
            Assert.Equal("detalle", guardada.Motivo);
            Assert.Equal(29900m, guardada.Monto);
        }

        [Fact]
        public async Task CrearCheckout_PorCodigo_SinSandboxPoint_UsaInitYPublicBaseUrl()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-2",
                    estado: "pending",
                    externalReference: "ext-mp",
                    preapprovalPlanId: "mp-plan-2",
                    payerEmail: null,
                    initPoint: "https://mp.test/init-only",
                    sandboxInitPoint: null,
                    monto: 12345m,
                    moneda: "usd",
                    frecuencia: 2,
                    statusDetail: null));

            var service = CrearServicio(
                CrearUserContext(1),
                CrearConfig(useSandbox: true, publicBaseUrl: "https://app.test/"));

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { CodigoPlan = " premium " });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("https://mp.test/init-only", result.Data!.UrlCheckout);
            Assert.Equal("ext-mp", result.Data.ExternalReference);
            Assert.Equal(12345m, result.Data.Monto);
            Assert.Equal("USD", result.Data.Moneda);
            Assert.Equal(2, result.Data.FrecuenciaMeses);

            var guardada = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal("ext-mp", guardada.ExternalReference);
            Assert.Equal("USD", guardada.Moneda);
            Assert.Equal(2, guardada.FrecuenciaMeses);
            Assert.Equal("mp-plan-2", guardada.PreapprovalPlanId);
        }

        [Fact]
        public async Task CrearCheckout_SandboxFalseYFallbackDePuntosYBackUrl()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-3",
                    estado: "pending",
                    externalReference: "licencia-1-fijo",
                    preapprovalPlanId: null,
                    initPoint: null,
                    sandboxInitPoint: "https://sandbox.mp.test/only",
                    monto: 59900m,
                    moneda: "ARS",
                    frecuencia: 1));

            var service = CrearServicio(
                CrearUserContext(1),
                CrearConfig(useSandbox: false));

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 3 });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("https://sandbox.mp.test/only", result.Data!.UrlCheckout);
            Assert.Equal("licencia-1-fijo", result.Data.ExternalReference);
            Assert.Equal(3, result.Data.IdPlan);
            MpClient.Verify(c => c.CrearPreapprovalAsync(
                It.Is<MercadoPagoPreapprovalRequest>(r => r.BackUrl == "https://localhost:7001/Suscripcion/Estado"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CrearCheckout_SandboxFalseConInitPointYPlanAsesor()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-4",
                    initPoint: "https://mp.test/live",
                    sandboxInitPoint: "https://sandbox.mp.test/live"));

            var service = CrearServicio(CrearUserContext(1), CrearConfig(useSandbox: false));

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 3 });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("https://mp.test/live", result.Data!.UrlCheckout);
        }

        [Fact]
        public async Task CrearCheckout_SinEnlaceDePago_DevuelveErrorControlado()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-sin-url", initPoint: null, sandboxInitPoint: null));

            var service = CrearServicio(CrearUserContext(1), CrearConfig(useSandbox: true));

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            Assert.False(result.Success);
            Assert.Equal("MERCADO_PAGO_ERROR", result.ErrorCode);
            Assert.Contains("enlace", result.ErrorMessage);
            Assert.Equal(0, await DbContext.SuscripcionesMercadoPago.CountAsync());
        }

        [Fact]
        public async Task CrearCheckout_ValidacionesPreviasAlCliente()
        {
            await SembrarPlanesBaseAsync();
            await AgregarPlanAsync(4, "Viejo", "Viejo", 100m, 1, activo: false);
            await AgregarPlanAsync(5, "Cero", "Cero", 0m, 1, activo: true);
            await AgregarPlanAsync(6, "SinFrecuencia", "SinFrecuencia", 100m, 0, activo: true);
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: false);
            await AgregarLicenciaAsync(3, activo: true);

            var service = CrearServicio(CrearUserContext(1), CrearConfig());

            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(null!)).ErrorCode);
            Assert.Equal("NO_LICENSE", (await CrearServicio(CrearUserContext(null)).CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 0 })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest())).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { CodigoPlan = "  " })).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 999 })).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { CodigoPlan = "Inexistente" })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 4 })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 1 })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 5 })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 6 })).ErrorCode);

            var serviceLicenciaInexistente = CrearServicio(CrearUserContext(99), CrearConfig());
            Assert.Equal("NOT_FOUND", (await serviceLicenciaInexistente.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);

            ConfigurarTenant(2);
            var serviceLicenciaInactiva = CrearServicio(CrearUserContext(2), CrearConfig());
            Assert.Equal("LICENCIA_INACTIVA", (await serviceLicenciaInactiva.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);

            ConfigurarTenant(1);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-activa", estado: "authorized"));
            var serviceConActiva = CrearServicio(CrearUserContext(1), CrearConfig());
            Assert.Equal("SUSCRIPCION_ACTIVA", (await serviceConActiva.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);
            // Con una suscripción activa tampoco se puede iniciar checkout de otro plan.
            Assert.Equal("SUSCRIPCION_ACTIVA", (await serviceConActiva.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 3 })).ErrorCode);

            using (TenantAccessor.BeginSystemScope("test"))
            {
                await AddTestDataAsync(new SuscripcionMercadoPago
                {
                    Id = 11, IdLicencia = 3, IdPlan = 3, PreapprovalId = "pre-pendiente", ExternalReference = "licencia-3-pend",
                    Estado = "pending", Monto = 59900m, Moneda = "ARS", FrecuenciaMeses = 1
                });
            }
            ConfigurarTenant(3);
            var serviceConPendiente = CrearServicio(CrearUserContext(3), CrearConfig());
            Assert.Equal("SUSCRIPCION_ACTIVA", (await serviceConPendiente.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);

            using (TenantAccessor.BeginSystemScope("test"))
            {
                await AddTestDataAsync(new SuscripcionMercadoPago
                {
                    Id = 12, IdLicencia = 3, IdPlan = 3, PreapprovalId = "pre-pausada", ExternalReference = "licencia-3-pausa",
                    Estado = "paused", Monto = 59900m, Moneda = "ARS", FrecuenciaMeses = 1
                });
                var pendiente = await DbContext.SuscripcionesMercadoPago.SingleAsync(s => s.Id == 11);
                pendiente.Estado = "cancelled";
                await DbContext.SaveChangesAsync();
            }
            Assert.Equal("SUSCRIPCION_ACTIVA", (await serviceConPendiente.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 })).ErrorCode);

            MpClient.Verify(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("CONFIGURATION_ERROR")]
        [InlineData("MERCADO_PAGO_TIMEOUT")]
        [InlineData("MERCADO_PAGO_HTTP_ERROR")]
        public async Task CrearCheckout_ErrorDelCliente_SeMapeaSinFiltrarDetalle(string errorCode)
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("detalle interno token=no-mostrar", errorCode));

            var service = CrearServicio(CrearUserContext(1), CrearConfig());

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            Assert.False(result.Success);
            Assert.Equal(
                errorCode == "CONFIGURATION_ERROR" ? "CONFIGURATION_ERROR" : "MERCADO_PAGO_ERROR",
                result.ErrorCode);
            Assert.DoesNotContain("token", result.ErrorMessage);
            if (errorCode == "CONFIGURATION_ERROR")
                Assert.Equal(SuscripcionMercadoPagoService.MensajeConfiguracionMercadoPago, result.ErrorMessage);
            else if (errorCode == "MERCADO_PAGO_TIMEOUT")
                Assert.Contains("no respondió a tiempo", result.ErrorMessage);
            else
                Assert.Contains("No se pudo completar", result.ErrorMessage);
            Assert.Equal(0, await DbContext.SuscripcionesMercadoPago.CountAsync());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task CrearCheckout_ClienteDevuelveRespuestaNulaOSinId_DevuelveError(bool devuelveNull)
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(devuelveNull ? null! : PreapprovalDto(id: ""));

            var service = CrearServicio(CrearUserContext(1), CrearConfig());

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            Assert.False(result.Success);
            Assert.Equal("MERCADO_PAGO_ERROR", result.ErrorCode);
            Assert.Contains("identificador", result.ErrorMessage);
        }

        [Fact]
        public async Task CrearCheckout_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto());

            var uow = new InterceptingUnitOfWork(GetService<IUnitOfWork>(), lanzarAlGuardar: true);
            var service = CrearServicio(CrearUserContext(1), CrearConfig(), uow);

            var result = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Estado
        // ============================================================

        [Fact]
        public async Task ObtenerEstado_DevuelvePlanActualPlanesActivosUltimaSuscripcionYPago()
        {
            await SembrarPlanesBaseAsync();
            await AgregarPlanAsync(4, "Inactivo", "Inactivo", 100m, 1, activo: false, orden: 4);
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 5, idLicencia: 1, idPlan: 1, preapprovalId: "pre-vieja", estado: "cancelled"));
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-actual", estado: "authorized",
                monto: 29900m, frecuencia: 1));
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 15, IdLicencia = 1, IdSuscripcion = 5, MpPaymentId = "pay-viejo",
                Estado = "approved", Importe = 1m, Moneda = "ARS"
            });
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 20, IdLicencia = 1, IdSuscripcion = 10, MpPaymentId = "pay-actual",
                PreapprovalId = "pre-actual", ExternalReference = "licencia-1-abc",
                Estado = "approved", Importe = 29900m, Neto = 28255.50m, Comision = 1644.50m,
                Moneda = "ARS", FechaPago = TimeHelper.GetArgentinaTime(),
                FechaAcreditacion = TimeHelper.GetArgentinaTime(),
                PeriodoDesde = TimeHelper.GetArgentinaTime(),
                PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1),
                Motivo = "acreditado"
            });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());

            var result = await service.ObtenerEstadoAsync();

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal(1, dto.IdLicencia);
            Assert.True(dto.LicenciaActiva);
            Assert.False(dto.EsPlanGratuito);
            Assert.Equal(2, dto.IdPlanActual);
            Assert.Equal("Premium", dto.PlanActualCodigo);
            Assert.Equal("Premium", dto.PlanActualNombre);
            Assert.Equal(29900m, dto.PrecioMensual);
            Assert.Equal(1, dto.PeriodicidadMeses);
            Assert.Equal(3, dto.PlanesDisponibles.Count);
            Assert.DoesNotContain(dto.PlanesDisponibles, p => p.Id == 4);
            var gratuito = dto.PlanesDisponibles.Single(p => p.Id == 1);
            Assert.False(gratuito.PermiteSatelite);
            Assert.False(gratuito.PermiteIA);
            var premium = dto.PlanesDisponibles.Single(p => p.Id == 2);
            Assert.True(premium.PermiteSatelite);
            Assert.True(premium.PermiteIA);
            Assert.Equal(10, dto.SuscripcionActual!.Id);
            Assert.Equal("authorized", dto.SuscripcionActual.Estado);
            Assert.Equal("Premium", dto.SuscripcionActual.PlanCodigo);
            Assert.Equal("Premium", dto.SuscripcionActual.PlanNombre);
            Assert.Equal(20, dto.UltimoPago!.Id);
            Assert.Equal("pay-actual", dto.UltimoPago.MpPaymentId);
            Assert.Equal(28255.50m, dto.UltimoPago.Neto);
        }

        [Fact]
        public async Task ObtenerEstado_PlanGratuitoLegacy_ResuelvePlanPorCodigo()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true, idPlan: null);

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.ObtenerEstadoAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.EsPlanGratuito);
            Assert.Equal(1, result.Data.IdPlanActual);
            Assert.Equal(PlanLicencia.CodigoGratuito, result.Data.PlanActualCodigo);
            Assert.Null(result.Data.SuscripcionActual);
            Assert.Null(result.Data.UltimoPago);
        }

        [Fact]
        public async Task ObtenerEstado_SinPlanYSuscripcionSinPlan_DevuelveNulosControlados()
        {
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m);
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: false, idPlan: null);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 999, preapprovalId: "pre-x", estado: "pending"));
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 21, IdLicencia = 1, IdSuscripcion = 10, MpPaymentId = "pay-x",
                Estado = "pending", Importe = 10m, Moneda = "ARS"
            });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.ObtenerEstadoAsync();

            Assert.True(result.Success);
            Assert.Null(result.Data!.IdPlanActual);
            Assert.Null(result.Data.PlanActualCodigo);
            Assert.Null(result.Data.SuscripcionActual!.PlanCodigo);
            Assert.NotNull(result.Data.UltimoPago);
        }

        [Fact]
        public async Task ObtenerEstado_SinLicenciaOLicenciaInexistente_DevuelveError()
        {
            Assert.Equal("NO_LICENSE", (await CrearServicio(CrearUserContext(null)).ObtenerEstadoAsync()).ErrorCode);
            Assert.Equal("NOT_FOUND", (await CrearServicio(CrearUserContext(99)).ObtenerEstadoAsync()).ErrorCode);
        }

        [Fact]
        public async Task ObtenerEstado_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            var uow = new InterceptingUnitOfWork(
                GetService<IUnitOfWork>(),
                lanzarEnRepositorio: tipo => tipo == typeof(Licencia));
            var service = CrearServicio(CrearUserContext(1), CrearConfig(), uow);

            var result = await service.ObtenerEstadoAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Cancelar / Pausar
        // ============================================================

        [Fact]
        public async Task Cancelar_SuscripcionPropia_ActualizaEnMercadoPagoYMantieneAcceso()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-abc",
                Estado = "authorized",
                Monto = 0m,
                Moneda = "",
                FrecuenciaMeses = 0,
                FechaFinPeriodo = null
            });

            string? estadoEnviado = null;
            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-1", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .Callback<string, MercadoPagoPreapprovalUpdateRequest, CancellationToken>((_, r, _) => estadoEnviado = r.Status)
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-1",
                    estado: "cancelled",
                    externalReference: "",
                    preapprovalPlanId: "",
                    monto: 0,
                    statusDetail: "motivo"));

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.CancelarAsync(10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("cancelled", estadoEnviado);
            Assert.Equal("cancelled", result.Data!.Estado);
            Assert.NotNull(result.Data.FechaCancelacion);
            Assert.Equal(29900m, result.Data.Monto);
            Assert.Equal("ARS", result.Data.Moneda);
            Assert.Equal(1, result.Data.FrecuenciaMeses);
            Assert.Equal("mp-plan-2", result.Data.PreapprovalPlanId);
            Assert.Equal("motivo", result.Data.Motivo);

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
        }

        [Fact]
        public async Task Cancelar_PeriodoVencido_DesactivaLicenciaYConservaDatos()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            var inicio = TimeHelper.GetArgentinaTime().AddMonths(-2);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                PreapprovalPlanId = "plan-previo",
                ExternalReference = "licencia-1-abc",
                Estado = "authorized",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 2,
                FechaInicio = inicio,
                FechaProximoPago = TimeHelper.GetArgentinaTime().AddDays(5),
                PayerEmail = "viejo@test.local",
                Motivo = "motivo previo",
                FechaFinPeriodo = TimeHelper.GetArgentinaTime().AddDays(-1)
            });
            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-1", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto { Id = "", Estado = "", Monto = 0, Moneda = "", FrecuenciaMeses = 0 });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.CancelarAsync(10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("cancelled", result.Data!.Estado);
            Assert.Equal(29900m, result.Data.Monto);
            Assert.Equal("ARS", result.Data.Moneda);
            Assert.Equal(2, result.Data.FrecuenciaMeses);
            Assert.Equal("plan-previo", result.Data.PreapprovalPlanId);
            Assert.Equal("viejo@test.local", result.Data.PayerEmail);
            Assert.Equal("motivo previo", result.Data.Motivo);
            Assert.Equal(inicio, result.Data.FechaInicio);

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.False(licencia.Activo);
        }

        [Fact]
        public async Task Pausar_ActualizaYEsIdempotenteSinVolverALlamarAlCliente()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 11, idLicencia: 1, idPlan: 2, preapprovalId: "pre-2", estado: "authorized"));
            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-2", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-2",
                    Estado = "paused",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1
                });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var primera = await service.PausarAsync(11);
            var segunda = await service.PausarAsync(11);

            Assert.True(primera.Success, primera.ErrorMessage);
            Assert.Equal("paused", primera.Data!.Estado);
            Assert.NotNull(primera.Data.FechaPausa);
            Assert.Equal("Premium", primera.Data.PlanNombre);
            Assert.True(segunda.Success);
            Assert.Equal("paused", segunda.Data!.Estado);
            MpClient.Verify(c => c.ActualizarPreapprovalAsync("pre-2", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()), Times.Once);

            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 12, idLicencia: 1, idPlan: null, preapprovalId: "pre-12", estado: "paused"));
            var tercera = await service.PausarAsync(12);
            Assert.True(tercera.Success);
            Assert.Null(tercera.Data!.PlanNombre);
        }

        [Fact]
        public async Task CancelarYPausar_ValidacionesYAislamiento()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 20, idLicencia: 2, idPlan: 2, preapprovalId: "pre-ajena", estado: "authorized"));

            var service = CrearServicio(CrearUserContext(1), CrearConfig());

            Assert.Equal("VALIDATION_ERROR", (await service.CancelarAsync(0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.PausarAsync(0)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.CancelarAsync(20)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.PausarAsync(999)).ErrorCode);
            MpClient.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("CONFIGURATION_ERROR")]
        [InlineData("MERCADO_PAGO_TIMEOUT")]
        [InlineData("MERCADO_PAGO_HTTP_ERROR")]
        public async Task Cancelar_ErrorDelCliente_DevuelveErrorControlado(string errorCode)
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 30, idLicencia: 1, idPlan: 2, preapprovalId: "pre-30", estado: "authorized"));
            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("detalle", errorCode));

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.CancelarAsync(30);

            Assert.False(result.Success);
            Assert.Equal(errorCode == "CONFIGURATION_ERROR" ? "CONFIGURATION_ERROR" : "MERCADO_PAGO_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task Cancelar_RespuestaNulaOInvalida_DevuelveError()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 30, idLicencia: 1, idPlan: 2, preapprovalId: "pre-30", estado: "authorized"));

            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((MercadoPagoPreapprovalDto)null!);

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var nula = await service.CancelarAsync(30);
            Assert.Equal("MERCADO_PAGO_ERROR", nula.ErrorCode);

            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto { Id = "pre-nuevo", Estado = "cancelled", ExternalReference = "sin-formato" });
            var sinLicencia = await CrearServicio(CrearUserContext(1), CrearConfig()).CancelarAsync(30);
            Assert.Equal("NOT_FOUND", sinLicencia.ErrorCode);
        }

        [Fact]
        public async Task Cancelar_RespuestaApuntaAOtraLicencia_EsRechazada()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 30, idLicencia: 1, idPlan: 2, preapprovalId: "pre-30", estado: "authorized"));
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 31, idLicencia: 2, idPlan: 2, preapprovalId: "pre-31", estado: "authorized"));

            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto { Id = "pre-31", Estado = "cancelled" });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.CancelarAsync(30);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar suscripcion ajena"))
            {
                var ajena = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.Id == 31);
                Assert.Equal("authorized", ajena.Estado);
            }
        }

        [Fact]
        public async Task Cancelar_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 30, idLicencia: 1, idPlan: 2, preapprovalId: "pre-30", estado: "authorized"));
            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-30", estado: "cancelled"));

            var uow = new InterceptingUnitOfWork(GetService<IUnitOfWork>(), lanzarAlGuardar: true);
            var service = CrearServicio(CrearUserContext(1), CrearConfig(), uow);

            var result = await service.CancelarAsync(30);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Listados SuperAdmin
        // ============================================================

        [Fact]
        public async Task Listar_PermisosValidacionesFiltrosYPlan()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: true);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 100, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-alpha",
                ExternalReference = "licencia-1-aaa", Estado = "authorized",
                Monto = 29900m, Moneda = "ARS", PayerEmail = "alpha@test.local", Motivo = "motivo-uno"
            });
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 101, IdLicencia = 2, IdPlan = 999, PreapprovalId = "pre-beta",
                ExternalReference = "licencia-2-bbb", Estado = "pending",
                Monto = 100m, Moneda = "ARS", PayerEmail = null, Motivo = null
            });
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 102, IdLicencia = 1, IdPlan = null, PreapprovalId = "pre-gamma",
                ExternalReference = "licencia-1-ccc", Estado = "cancelled",
                Monto = 50m, Moneda = "ARS", PayerEmail = "gamma@test.local", Motivo = "motivo-gamma"
            });

            Assert.Equal("FORBIDDEN", (await CrearServicio(CrearUserContext(1)).ListarAsync(null, null, null)).ErrorCode);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            Assert.Equal("VALIDATION_ERROR", (await service.ListarAsync(0, null, null)).ErrorCode);

            var todos = await service.ListarAsync(null, null, null);
            Assert.True(todos.Success, todos.ErrorMessage);
            Assert.Equal(3, todos.Data!.Count);
            Assert.Equal("Premium", todos.Data.Single(s => s.Id == 100).PlanNombre);
            Assert.Null(todos.Data.Single(s => s.Id == 101).PlanNombre);
            Assert.Null(todos.Data.Single(s => s.Id == 102).PlanNombre);

            var propias = await service.ListarAsync(1, null, null);
            Assert.Equal(2, propias.Data!.Count);
            Assert.Contains(propias.Data, s => s.Id == 100);
            Assert.Contains(propias.Data, s => s.Id == 102);
            Assert.Equal(100, (await service.ListarAsync(null, " AUTHORIZED ", null)).Data!.Single().Id);
            Assert.Equal(100, (await service.ListarAsync(null, null, "pre-alpha")).Data!.Single().Id);
            Assert.Equal(101, (await service.ListarAsync(null, null, "licencia-2")).Data!.Single().Id);
            Assert.Equal(100, (await service.ListarAsync(null, null, "alpha@")).Data!.Single().Id);
            Assert.Equal(102, (await service.ListarAsync(null, null, "motivo-gamma")).Data!.Single().Id);
            Assert.Empty((await service.ListarAsync(null, null, "inexistente")).Data!);

            var uow = new InterceptingUnitOfWork(
                GetService<IUnitOfWork>(),
                lanzarEnRepositorio: tipo => tipo == typeof(PlanLicencia));
            var serviceError = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(), uow);
            Assert.Equal("DATABASE_ERROR", (await serviceError.ListarAsync(null, null, null)).ErrorCode);
        }

        [Fact]
        public async Task ListarPagos_PermisosValidacionesFiltros()
        {
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: true);
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 200, IdLicencia = 1, IdSuscripcion = 100, MpPaymentId = "pay-1",
                PreapprovalId = "pre-alpha", ExternalReference = "licencia-1-aaa",
                Estado = "approved", Importe = 29900m, Moneda = "ARS", Motivo = "ok-uno"
            });
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 201, IdLicencia = 2, IdSuscripcion = 101, MpPaymentId = "pay-2",
                PreapprovalId = null, ExternalReference = null,
                Estado = "rejected", Importe = 100m, Moneda = "ARS", Motivo = null
            });

            Assert.Equal("FORBIDDEN", (await CrearServicio(CrearUserContext(1)).ListarPagosAsync(null, null, null, null)).ErrorCode);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            Assert.Equal("VALIDATION_ERROR", (await service.ListarPagosAsync(0, null, null, null)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ListarPagosAsync(null, 0, null, null)).ErrorCode);

            Assert.Equal(2, (await service.ListarPagosAsync(null, null, null, null)).Data!.Count);
            Assert.Equal(200, (await service.ListarPagosAsync(1, null, null, null)).Data!.Single().Id);
            Assert.Equal(201, (await service.ListarPagosAsync(null, 101, null, null)).Data!.Single().Id);
            Assert.Equal(200, (await service.ListarPagosAsync(null, null, " APPROVED ", null)).Data!.Single().Id);
            Assert.Equal(201, (await service.ListarPagosAsync(null, null, null, "pay-2")).Data!.Single().Id);
            Assert.Equal(200, (await service.ListarPagosAsync(null, null, null, "pre-alpha")).Data!.Single().Id);
            Assert.Equal(200, (await service.ListarPagosAsync(null, null, null, "licencia-1")).Data!.Single().Id);
            Assert.Equal(200, (await service.ListarPagosAsync(null, null, null, "ok-uno")).Data!.Single().Id);
            Assert.Empty((await service.ListarPagosAsync(null, null, null, "nada")).Data!);

            var uow = new InterceptingUnitOfWork(
                GetService<IUnitOfWork>(),
                lanzarEnRepositorio: tipo => tipo == typeof(PagoSuscripcion));
            var serviceError = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(), uow);
            Assert.Equal("DATABASE_ERROR", (await serviceError.ListarPagosAsync(null, null, null, null)).ErrorCode);
        }

        // ============================================================
        // Reconciliación
        // ============================================================

        [Fact]
        public async Task Reconciliar_ValidacionesYErrores()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            Assert.Equal("FORBIDDEN", (await CrearServicio(CrearUserContext(1)).ReconciliarAsync(new ReconciliarSuscripcionRequest { IdSuscripcion = 1 })).ErrorCode);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            Assert.Equal("VALIDATION_ERROR", (await service.ReconciliarAsync(null!)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { IdSuscripcion = 0, PreapprovalId = " " })).ErrorCode);

            var inexistente = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { IdSuscripcion = 999 });
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-error", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("detalle", "CONFIGURATION_ERROR"));
            Assert.Equal("CONFIGURATION_ERROR", (await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-error" })).ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-timeout", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("detalle", "MERCADO_PAGO_TIMEOUT"));
            Assert.Equal("MERCADO_PAGO_ERROR", (await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-timeout" })).ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-invalida", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-invalida", externalReference: "sin-formato"));
            var aplicacionFallida = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-invalida" });
            Assert.Equal("NOT_FOUND", aplicacionFallida.ErrorCode);
        }

        [Fact]
        public async Task Reconciliar_PorIdSuscripcion_AplicaPreapprovalYDevuelveResultado()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-40",
                    estado: "authorized",
                    externalReference: "licencia-1-abc",
                    payerEmail: "p@test.local"));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { IdSuscripcion = 40 });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Procesado);
            Assert.False(result.Data.Duplicado);
            Assert.Equal("authorized", result.Data.Suscripcion!.Estado);
            Assert.Equal("Premium", result.Data.Suscripcion.PlanNombre);
            Assert.Null(result.Data.Pago);

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal(2, licencia.IdPlan);
            Assert.False(licencia.EsPlanGratuito);
            Assert.True(licencia.Activo);
        }

        [Fact]
        public async Task Reconciliar_PorPreapprovalIdLocalYCrearDesdeMercadoPago()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "pending"));

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-40", estado: "authorized", externalReference: "licencia-1-abc"));
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var local = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-40" });
            Assert.True(local.Success, local.ErrorMessage);
            Assert.Equal(40, local.Data!.Suscripcion!.Id);

            await AgregarLicenciaAsync(2, activo: true);
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-nueva", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-nueva",
                    estado: "authorized",
                    externalReference: "licencia-2-nueva",
                    monto: 59900m,
                    frecuencia: 1));
            var nueva = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-nueva" });

            Assert.True(nueva.Success, nueva.ErrorMessage);
            Assert.Equal(2, nueva.Data!.Suscripcion!.IdLicencia);
            Assert.Equal(3, nueva.Data.Suscripcion.IdPlan);
            var licencia2 = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 2);
            Assert.Equal(3, licencia2.IdPlan);
            Assert.True(licencia2.Activo);
        }

        [Fact]
        public async Task Reconciliar_PorExternalReference_BuscaEnMercadoPago()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            MpClient.Setup(c => c.BuscarPreapprovalsAsync("licencia-1-ext", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MercadoPagoPreapprovalDto>());
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var vacia = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { ExternalReference = "licencia-1-ext" });
            Assert.Equal("NOT_FOUND", vacia.ErrorCode);

            MpClient.Setup(c => c.BuscarPreapprovalsAsync("licencia-1-ext", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MercadoPagoPreapprovalDto>
                {
                    PreapprovalDto(id: "pre-ext", estado: "authorized", externalReference: "licencia-1-ext")
                });
            var creada = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { ExternalReference = "licencia-1-ext" });
            Assert.True(creada.Success, creada.ErrorMessage);
            Assert.Equal("pre-ext", creada.Data!.Suscripcion!.PreapprovalId);
        }

        [Fact]
        public async Task Reconciliar_PorPago_AplicaPagoYDuplicado()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));

            var pago = new MercadoPagoPagoDto
            {
                Id = "pay-40",
                PreapprovalId = "pre-40",
                ExternalReference = "licencia-1-abc",
                Estado = "approved",
                Importe = 29900m,
                Neto = 28255.5m,
                Moneda = "ars",
                FechaPago = TimeHelper.GetArgentinaTime(),
                PeriodoDesde = TimeHelper.GetArgentinaTime(),
                PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1),
                ProximoPago = TimeHelper.GetArgentinaTime().AddMonths(1)
            };
            MpClient.Setup(c => c.ObtenerPagoAsync("pay-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var primera = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "pay-40" });
            var segunda = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "pay-40" });

            Assert.True(primera.Success, primera.ErrorMessage);
            Assert.False(primera.Data!.Duplicado);
            Assert.Equal("pay-40", primera.Data.Pago!.MpPaymentId);
            Assert.Equal(28255.5m, primera.Data.Pago.Neto);
            Assert.True(segunda.Success);
            Assert.True(segunda.Data!.Duplicado);
            Assert.Equal(1, await DbContext.PagosSuscripcion.CountAsync());

            MpClient.Setup(c => c.ObtenerPagoAsync("pay-sin-susc", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto { Id = "pay-sin-susc", Estado = "approved" });
            var sinSuscripcion = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "pay-sin-susc" });
            Assert.Equal("NOT_FOUND", sinSuscripcion.ErrorCode);
            MpClient.Verify(c => c.ObtenerPagoAutorizadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Reconciliar_PagoConIdAnidadoDistinto_ConsultaPaymentsYResuelveSuscripcionLocal()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 500, IdLicencia = 1, IdSuscripcion = 40, PreapprovalId = "pre-40",
                MpPaymentId = "987654321", ExternalReference = "licencia-1-abc",
                Estado = "pending", Importe = 29900m, Moneda = "ARS"
            });
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-40", estado: "authorized", externalReference: "licencia-1-abc"));
            var pago = new MercadoPagoPagoDto
            {
                Id = "987654321",
                Estado = "approved",
                Importe = 29900m,
                Moneda = "ARS",
                FechaPago = TimeHelper.GetArgentinaTime(),
                PeriodoDesde = TimeHelper.GetArgentinaTime(),
                PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
            };
            MpClient.Setup(c => c.ObtenerPagoAsync("987654321", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "987654321" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Duplicado);
            Assert.Equal("987654321", result.Data.Pago!.MpPaymentId);
            Assert.Equal(40, result.Data.Suscripcion!.Id);
            MpClient.Verify(c => c.ObtenerPagoAsync("987654321", It.IsAny<CancellationToken>()), Times.Once);
            MpClient.Verify(c => c.ObtenerPagoAutorizadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Reconciliar_PagoLocalSinIdSuscripcion_ResuelvePorPreapprovalId()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 501, IdLicencia = 1, IdSuscripcion = null, PreapprovalId = "pre-40",
                MpPaymentId = "pay-local-2", ExternalReference = "licencia-1-abc",
                Estado = "pending", Importe = 29900m, Moneda = "ARS"
            });
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-40", estado: "authorized", externalReference: "licencia-1-abc"));
            MpClient.Setup(c => c.ObtenerPagoAsync("pay-local-2", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-local-2", Estado = "approved", Importe = 29900m, Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "pay-local-2" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(40, result.Data!.Suscripcion!.Id);
            Assert.Equal("pay-local-2", result.Data.Pago!.MpPaymentId);
        }

        [Fact]
        public async Task Reconciliar_PagoLocalSinSuscripcionNiPreapproval_NoEncuentraSuscripcion()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 502, IdLicencia = 1, IdSuscripcion = null, PreapprovalId = null,
                MpPaymentId = "pay-huerfano", Estado = "pending", Importe = 1m, Moneda = "ARS"
            });
            MpClient.Setup(c => c.ObtenerPagoAsync("pay-huerfano", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto { Id = "pay-huerfano", Estado = "approved" });
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "pay-huerfano" });

            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task Reconciliar_IdRaizAuthorizedPayment_FallbackYGuardaPaymentIdAnidado()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));
            MpClient.Setup(c => c.ObtenerPagoAsync("555", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("not found", "MERCADO_PAGO_HTTP_ERROR", 404));
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("555", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "987654321",
                    AuthorizedPaymentId = "555",
                    PreapprovalId = "pre-40",
                    ExternalReference = "licencia-1-abc",
                    Estado = "approved",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "555" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("987654321", result.Data!.Pago!.MpPaymentId);
            MpClient.Verify(c => c.ObtenerPagoAsync("555", It.IsAny<CancellationToken>()), Times.Once);
            MpClient.Verify(c => c.ObtenerPagoAutorizadoAsync("555", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Reconciliar_ErrorDePaymentsDistintoDe404_NoHaceFallback()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.ObtenerPagoAsync("777", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("server", "MERCADO_PAGO_HTTP_ERROR", 500));
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { MpPaymentId = "777" });

            Assert.False(result.Success);
            Assert.Equal("MERCADO_PAGO_ERROR", result.ErrorCode);
            MpClient.Verify(c => c.ObtenerPagoAutorizadoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Reconciliar_PagoConSuscripcionConocidaYReferenciasCompletas_NoSobrescribe()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-40", estado: "authorized", externalReference: "licencia-1-abc"));
            MpClient.Setup(c => c.ObtenerPagoAsync("pay-completo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-completo",
                    PreapprovalId = "pre-40",
                    ExternalReference = "licencia-1-abc",
                    Estado = "approved",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(
                new ReconciliarSuscripcionRequest { IdSuscripcion = 40, MpPaymentId = "pay-completo" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("pre-40", result.Data!.Suscripcion!.PreapprovalId);
            Assert.Equal("pay-completo", result.Data.Pago!.MpPaymentId);
        }

        [Fact]
        public async Task Reconciliar_PagoNuloDeMercadoPago_DevuelveValidacion()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, esPlanGratuito: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "authorized"));
            MpClient.Setup(c => c.ObtenerPagoAsync("pay-nulo", It.IsAny<CancellationToken>()))
                .ReturnsAsync((MercadoPagoPagoDto)null!);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var result = await service.ReconciliarAsync(
                new ReconciliarSuscripcionRequest { IdSuscripcion = 40, MpPaymentId = "pay-nulo" });

            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task Reconciliar_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 40, idLicencia: 1, idPlan: 2, preapprovalId: "pre-40", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-40", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-40", estado: "authorized", externalReference: "licencia-1-abc"));
            var uow = new InterceptingUnitOfWork(GetService<IUnitOfWork>(), lanzarAlGuardar: true);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(), uow);

            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { IdSuscripcion = 40 });

            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task Constructor_ConfiguracionNulaOInvalida_UsaDefaults()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            MpClient.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(id: "pre-sin-config", initPoint: "https://mp.test/init"));

            var serviceSinConfig = new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SuscripcionMercadoPagoService>.Instance,
                CrearUserContext(1),
                TenantAccessor,
                MpClient.Object,
                configuration: null);

            var result = await serviceSinConfig.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest { IdPlan = 2 });
            Assert.True(result.Success, result.ErrorMessage);

            var configInvalida = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:UseSandbox"] = "no-es-bool",
                    ["MercadoPago:GraciaDias"] = "-1"
                })
                .Build();
            var serviceInvalido = new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SuscripcionMercadoPagoService>.Instance,
                CrearUserContext(1),
                TenantAccessor,
                MpClient.Object,
                configInvalida);
            Assert.NotNull(serviceInvalido);
        }

        [Fact]
        public async Task Cancelar_RespuestaNuevaDeOtraLicencia_EsRechazada()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            await AgregarLicenciaAsync(2, activo: true);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 30, idLicencia: 1, idPlan: 2, preapprovalId: "pre-30", estado: "authorized"));

            MpClient.Setup(c => c.ActualizarPreapprovalAsync("pre-30", It.IsAny<MercadoPagoPreapprovalUpdateRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-nuevo",
                    Estado = "cancelled",
                    ExternalReference = "licencia-2-x"
                });

            var service = CrearServicio(CrearUserContext(1), CrearConfig());
            var result = await service.CancelarAsync(30);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar sin alta cruzada"))
            {
                Assert.Equal(1, await DbContext.SuscripcionesMercadoPago.CountAsync());
            }
        }

        [Fact]
        public async Task Reconciliar_CreaSuscripcionSinPlanCoincidenteYDevuelvePlanNulo()
        {
            await SembrarPlanesBaseAsync();
            await AgregarLicenciaAsync(3, activo: false, esPlanGratuito: true);
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-sin-plan-rec", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-sin-plan-rec",
                    estado: "authorized",
                    externalReference: "licencia-3-x",
                    monto: 9999m,
                    frecuencia: 1));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ReconciliarAsync(new ReconciliarSuscripcionRequest { PreapprovalId = "pre-sin-plan-rec" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.Suscripcion!.IdPlan);
            Assert.Null(result.Data.Suscripcion.PlanNombre);
            Assert.Equal(3, result.Data.Suscripcion.IdLicencia);

            using (TenantAccessor.BeginSystemScope("verificar licencia 3"))
            {
                var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 3);
                Assert.True(licencia.Activo);
                Assert.True(licencia.EsPlanGratuito);
                Assert.Null(licencia.IdPlan);
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("otra-1-abc", null)]
        [InlineData("licencia-x", null)]
        [InlineData("licencia-0-abc", null)]
        [InlineData("licencia", null)]
        [InlineData("licencia-5-abc", 5)]
        [InlineData("LICENCIA-7", 7)]
        public void ExtraerIdLicencia_ParseaFormatoEsperado(string? externalReference, int? esperado)
        {
            Assert.Equal(esperado, SuscripcionMercadoPagoService.ExtraerIdLicencia(externalReference));
        }
    }
}
