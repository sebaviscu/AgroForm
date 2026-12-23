using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuperAdminPanelServiceTests : ServiceTestBase
    {
        private SuperAdminPanelService CrearServicio(bool superAdmin = true)
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            user.SetupGet(u => u.UserName).Returns("superadmin");
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            return new SuperAdminPanelService(
                GetService<IUnitOfWork>(),
                NullLogger<SuperAdminPanelService>.Instance,
                user.Object,
                TenantAccessor);
        }

        private async Task SeedPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia { Id = 1, Codigo = "Gratuito", Nombre = "Gratuito" });
            await AddTestDataAsync(new PlanLicencia { Id = 2, Codigo = "Premium", Nombre = "Premium", PrecioMensual = 29900m });
            await AddTestDataAsync(new PlanLicencia { Id = 3, Codigo = "AsesorEmpresa", Nombre = "Asesor/Empresa", PrecioMensual = 59900m });
        }

        private async Task SeedDashboardAsync()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Alpha", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-5)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2, RazonSocial = "Beta", IdPlan = 1, EsPlanGratuito = true, Activo = true, RegistrationDate = ahora.AddDays(-40)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 3, RazonSocial = "Gamma", IdPlan = 3, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(3), RegistrationDate = ahora.AddDays(-10)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 4, RazonSocial = "Delta", IdPlan = 2, Activo = false, RegistrationDate = ahora.AddDays(-100),
                ModificationDate = ahora.AddDays(-1)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 5, RazonSocial = "Epsilon", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });

            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1", ExternalReference = "ref-1",
                Estado = "authorized", Monto = 30000m, Moneda = "ARS", FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 3, IdPlan = 3, PreapprovalId = "pre-2", ExternalReference = "ref-2",
                Estado = "authorized", Monto = 60000m, Moneda = "ARS", FrecuenciaMeses = 2
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 3, IdLicencia = 4, IdPlan = 2, PreapprovalId = "pre-3", ExternalReference = "ref-3",
                Estado = "cancelled", Monto = 30000m, Moneda = "ARS", FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 4, IdLicencia = 5, IdPlan = 2, PreapprovalId = "pre-4", ExternalReference = "ref-4",
                Estado = "paused", Monto = 30000m, Moneda = "ARS", FrecuenciaMeses = 1, GraciaHasta = ahora.AddDays(2)
            });

            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 1, IdLicencia = 1, IdSuscripcion = 1, MpPaymentId = "pay-1", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora
            });
            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 2, IdLicencia = 1, IdSuscripcion = 1, MpPaymentId = "pay-2", Estado = "pending",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora
            });
            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 3, IdLicencia = 1, IdSuscripcion = 1, MpPaymentId = "pay-3", Estado = "approved",
                Importe = 1000m, Moneda = "ARS", FechaPago = ahora.AddMonths(-2)
            });
            await AddTestDataAsync(new PagoLicencia
            {
                Id = 1, IdLicencia = 1, Precio = 5000m, Fecha = ahora, TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento
            });

            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Alpha", SuperficieHectareas = 100 });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 3, Nombre = "Campo Gamma", SuperficieHectareas = 50 });
            await AddTestDataAsync(new Campania
            {
                Id = 1, IdLicencia = 1, Nombre = "C1", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, IdLicencia = 3, Nombre = "C3", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora
            });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 60 });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "L2", SuperficieHectareas = 40 });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 3, IdCampania = 2, IdCampo = 2, Nombre = "L3", SuperficieHectareas = 50 });
            await AddTestDataAsync(new Usuario { Id = 1, IdLicencia = 1, Nombre = "U1", Email = "u1@test.local" });
            await AddTestDataAsync(new Usuario { Id = 2, IdLicencia = 1, Nombre = "U2", Email = "u2@test.local" });
            await AddTestDataAsync(new Usuario { Id = 3, IdLicencia = 3, Nombre = "U3", Email = "u3@test.local" });
        }

        private async Task SeedRiesgoYClientesAsync()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Alpha", NombreContacto = "Ana", NumeroContacto = "111",
                IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20), ModificationDate = ahora.AddDays(-2)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2, RazonSocial = "Beta", IdPlan = 1, EsPlanGratuito = true, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 3, RazonSocial = "Gamma", IdPlan = 2, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(2), RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 4, RazonSocial = "Delta", IdPlan = 2, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(5), RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 5, RazonSocial = "Epsilon", IdPlan = 2, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(-1), RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 6, RazonSocial = "Zeta", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 7, RazonSocial = "Eta", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 8, RazonSocial = "Theta", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 9, RazonSocial = "Iota", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 10, RazonSocial = "Kappa", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 11, RazonSocial = "Lambda", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 12, RazonSocial = "Mu", IdPlan = 2, Activo = false, RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 13, RazonSocial = "Nu", IdPlan = 2, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(10), RegistrationDate = ahora.AddDays(-20)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 14, RazonSocial = "Xi", IdPlan = 2, Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(10), RegistrationDate = ahora.AddDays(-20)
            });

            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1", ExternalReference = "r1",
                Estado = "authorized", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 6, IdPlan = 2, PreapprovalId = "pre-6", ExternalReference = "r6",
                Estado = "paused", Monto = 29900m, FrecuenciaMeses = 1, GraciaHasta = ahora.AddDays(2)
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 3, IdLicencia = 7, IdPlan = 2, PreapprovalId = "pre-7", ExternalReference = "r7",
                Estado = "paused", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 4, IdLicencia = 8, IdPlan = 2, PreapprovalId = "pre-8", ExternalReference = "r8",
                Estado = "pending", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 5, IdLicencia = 9, IdPlan = 2, PreapprovalId = "pre-9", ExternalReference = "r9",
                Estado = "cancelled", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 6, IdLicencia = 10, IdPlan = 2, PreapprovalId = "pre-10", ExternalReference = "r10",
                Estado = "expired", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 7, IdLicencia = 13, IdPlan = 2, PreapprovalId = "pre-13", ExternalReference = "r13",
                Estado = "authorized", Monto = 29900m, FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 8, IdLicencia = 14, IdPlan = 2, PreapprovalId = "pre-14", ExternalReference = "r14",
                Estado = "otro", Monto = 29900m, FrecuenciaMeses = 1
            });

            await AddTestDataAsync(new NotaLicencia { Id = 1, IdLicencia = 1, Contenido = "Nota 1", RegistrationDate = ahora.AddHours(-2), RegistrationUser = "superadmin" });
            await AddTestDataAsync(new NotaLicencia { Id = 2, IdLicencia = 1, Contenido = "Nota 2", Importante = true, RegistrationDate = ahora.AddHours(-1), RegistrationUser = "superadmin" });
            await AddTestDataAsync(new NotaLicencia { Id = 3, IdLicencia = 3, Contenido = "Nota 3", RegistrationDate = ahora });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Alpha", SuperficieHectareas = 100 });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = 1, Nombre = "C1", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "L1", SuperficieHectareas = 100 });
            await AddTestDataAsync(new Usuario { Id = 1, IdLicencia = 1, Nombre = "U1", Email = "u1@test.local" });
            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 1, IdLicencia = 1, IdSuscripcion = 1, MpPaymentId = "pay-1", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora
            });
            await AddTestDataAsync(new AuditoriaAdmin
            {
                Id = 1, IdLicenciaAfectada = 1, Accion = "Prueba", Detalle = "detalle", Usuario = "superadmin", Fecha = ahora
            });
        }

        [Fact]
        public async Task Dashboard_CalculaKpisUsoYMrr()
        {
            await SeedDashboardAsync();
            var service = CrearServicio();

            var result = await service.ObtenerDashboardAsync();

            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal(4, dto.LicenciasActivas);
            Assert.Equal(1, dto.LicenciasSuspendidas);
            Assert.Equal(1, dto.LicenciasGratuitas);
            Assert.Equal(3, dto.LicenciasPremium);
            Assert.Equal(1, dto.LicenciasAsesorEmpresa);
            Assert.Equal(1, dto.LicenciasPruebaPorVencer);
            Assert.Equal(2, dto.SuscripcionesActivas);
            Assert.Equal(1, dto.SuscripcionesEnGracia);
            Assert.Equal(1, dto.SuscripcionesCanceladas);
            Assert.Equal(1, dto.PagosAConciliar);
            Assert.Equal(3, dto.AltasRecientes);
            Assert.Equal(29900m + 5000m, dto.IngresosMesARS);
            Assert.Equal(30000m + 30000m, dto.MRR);
            Assert.Equal(3, dto.UsoPorPlan.Count);
            var premium = dto.UsoPorPlan.Single(x => x.PlanCodigo == "Premium");
            Assert.Equal(3, premium.Licencias);
            Assert.Equal(Math.Round((1m + 0m + 0m) / 3m, 2), premium.PromedioCampos);
            Assert.Equal(Math.Round((100m + 0m + 0m) / 3m, 2), premium.PromedioHectareas);
            Assert.Equal(Math.Round((2m + 0m + 0m) / 3m, 2), premium.PromedioLotes);
            Assert.Equal(Math.Round((2m + 0m + 0m) / 3m, 2), premium.PromedioUsuarios);
            Assert.Equal(Math.Round((1m + 0m + 0m) / 3m, 2), premium.PromedioCampanias);
            var gratuito = dto.UsoPorPlan.Single(x => x.PlanCodigo == "Gratuito");
            Assert.Equal(1, gratuito.Licencias);
            var asesor = dto.UsoPorPlan.Single(x => x.PlanCodigo == "AsesorEmpresa");
            Assert.Equal(1, asesor.Licencias);
        }

        [Fact]
        public async Task Clientes_RiesgoYFiltros_CubrenTodosLosEstados()
        {
            await SeedRiesgoYClientesAsync();
            var service = CrearServicio();

            var todos = await service.ObtenerClientesAsync();
            Assert.True(todos.Success, todos.ErrorMessage);
            Assert.Equal(14, todos.Data!.Count);

            var alpha = todos.Data.Single(x => x.IdLicencia == 1);
            Assert.Equal("Premium", alpha.PlanCodigo);
            Assert.Equal("authorized", alpha.EstadoSuscripcion);
            Assert.Equal("Bajo", alpha.NivelRiesgo);
            Assert.Equal(1, alpha.Campos);
            Assert.Equal(100m, alpha.Hectareas);
            Assert.Equal(1, alpha.Lotes);
            Assert.Equal(1, alpha.Usuarios);
            Assert.Equal(1, alpha.Campanias);
            Assert.Equal(2, alpha.CantidadNotas);
            Assert.NotNull(alpha.UltimaActividad);
            Assert.True(alpha.UltimaActividad > TimeHelper.GetArgentinaTime().AddDays(-3));

            var riesgos = todos.Data.ToDictionary(x => x.IdLicencia, x => (x.NivelRiesgo, x.MotivoRiesgo));
            Assert.Equal(("Alto", "Prueba vence en 3 días o menos"), riesgos[3]);
            Assert.Equal(("Medio", "Prueba vence en 7 días o menos"), riesgos[4]);
            Assert.Equal(("Alto", "Prueba vencida"), riesgos[5]);
            Assert.Equal(("Medio", "Suscripción en período de gracia"), riesgos[6]);
            Assert.Equal(("Medio", "Suscripción pausada"), riesgos[7]);
            Assert.Equal(("Medio", "Pago pendiente"), riesgos[8]);
            Assert.Equal(("Alto", "Suscripción cancelada o vencida"), riesgos[9]);
            Assert.Equal(("Alto", "Suscripción cancelada o vencida"), riesgos[10]);
            Assert.Equal(("Medio", "Sin suscripción activa"), riesgos[11]);
            Assert.Equal(("Alto", "Licencia suspendida"), riesgos[12]);
            Assert.Equal(("Bajo", ""), riesgos[13]);
            Assert.Equal(("Bajo", ""), riesgos[14]);
            Assert.Equal(("Bajo", ""), riesgos[2]);

            Assert.Equal(13, (await service.ObtenerClientesAsync(estado: "activas")).Data!.Count);
            Assert.Equal(1, (await service.ObtenerClientesAsync(estado: "suspendidas")).Data!.Count);
            Assert.Equal(14, (await service.ObtenerClientesAsync(estado: "desconocido")).Data!.Count);
            Assert.Equal(13, (await service.ObtenerClientesAsync(plan: "Premium")).Data!.Count);
            Assert.Equal(1, (await service.ObtenerClientesAsync(plan: "Gratuito")).Data!.Count);
            Assert.Equal(5, (await service.ObtenerClientesAsync(riesgo: "Alto")).Data!.Count);
            Assert.Equal(5, (await service.ObtenerClientesAsync(riesgo: "Medio")).Data!.Count);
            Assert.Single((await service.ObtenerClientesAsync(texto: "Ana")).Data!);
            Assert.Single((await service.ObtenerClientesAsync(texto: "111")).Data!);
            Assert.Empty((await service.ObtenerClientesAsync(texto: "inexistente")).Data!);

            var riesgo = await service.ObtenerRiesgoAsync();
            Assert.True(riesgo.Success);
            Assert.Equal(10, riesgo.Data!.Count);
            Assert.All(riesgo.Data.Take(5), x => Assert.Equal("Alto", x.NivelRiesgo));
            var gamma = riesgo.Data.Single(x => x.IdLicencia == 3);
            Assert.Equal(1, gamma.CantidadNotas);
            Assert.Equal("Prueba vence en 3 días o menos", gamma.Motivo);
        }

        [Fact]
        public async Task Ficha_NotasAuditoriaPagosYAaccionesDeSoporte()
        {
            await SeedRiesgoYClientesAsync();
            var service = CrearServicio();

            var ficha = await service.ObtenerFichaAsync(1);
            Assert.True(ficha.Success, ficha.ErrorMessage);
            var dto = ficha.Data!;
            Assert.Equal("Alpha", dto.RazonSocial);
            Assert.Equal("Premium", dto.PlanNombre);
            Assert.Equal(2, dto.Notas.Count);
            Assert.Equal("Nota 2", dto.Notas[0].Contenido);
            Assert.True(dto.Notas[0].Importante);
            Assert.Single(dto.Auditoria);
            Assert.Single(dto.Pagos);
            Assert.Equal(29900m, dto.Pagos[0].Importe);
            Assert.Equal("NOT_FOUND", (await service.ObtenerFichaAsync(999)).ErrorCode);

            var notas = await service.ListarNotasAsync(1);
            Assert.True(notas.Success);
            Assert.Equal(2, notas.Data!.Count);
            Assert.Equal("NOT_FOUND", (await service.ListarNotasAsync(999)).ErrorCode);

            Assert.Equal("VALIDATION_ERROR", (await service.CrearNotaAsync(1, " ", false)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.CrearNotaAsync(1, new string('x', 2001), false)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.CrearNotaAsync(999, "Nota", false)).ErrorCode);
            var creada = await service.CrearNotaAsync(1, "  Nueva nota  ", true);
            Assert.True(creada.Success, creada.ErrorMessage);
            Assert.Equal("Nueva nota", creada.Data!.Contenido);
            Assert.True(creada.Data.Importante);
            Assert.Equal("superadmin", creada.Data.Usuario);
            var auditoria = await DbContext.Set<AuditoriaAdmin>().AsNoTracking()
                .Where(a => a.IdLicenciaAfectada == 1 && a.Accion == "Nota creada").ToListAsync();
            Assert.Single(auditoria);
            Assert.Equal("Nota interna importante", auditoria[0].Detalle);

            // Extender prueba: valida días, licencia y extiende desde hoy o desde la fecha futura.
            Assert.Equal("VALIDATION_ERROR", (await service.ExtenderPruebaAsync(1, 0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ExtenderPruebaAsync(1, 366)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ExtenderPruebaAsync(999, 5)).ErrorCode);
            Assert.True((await service.ExtenderPruebaAsync(1, 10)).Success);
            var l1 = await DbContext.Set<Licencia>().AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(l1.EsPrueba);
            Assert.True(l1.FechaFinPrueba > TimeHelper.GetArgentinaTime().AddDays(9));
            var finAntes = l1.FechaFinPrueba!.Value;
            Assert.True((await service.ExtenderPruebaAsync(1, 5)).Success);
            var l1b = await DbContext.Set<Licencia>().AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal(finAntes.AddDays(5), l1b.FechaFinPrueba);

            // Suspender / reactivar.
            Assert.Equal("NOT_FOUND", (await service.SuspenderAsync(999, "motivo")).ErrorCode);
            Assert.Equal("NOT_FOUND", (await service.ReactivarAsync(999, "motivo")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ReactivarAsync(1, "motivo")).ErrorCode);
            Assert.True((await service.SuspenderAsync(1, new string('x', 1500))).Success);
            var l1c = await DbContext.Set<Licencia>().AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.False(l1c.Activo);
            var auditSuspendida = await DbContext.Set<AuditoriaAdmin>().AsNoTracking()
                .SingleAsync(a => a.IdLicenciaAfectada == 1 && a.Accion == "Licencia suspendida");
            Assert.Equal(1000, auditSuspendida.Detalle.Length);
            Assert.Equal("VALIDATION_ERROR", (await service.SuspenderAsync(1, "otra")).ErrorCode);
            Assert.True((await service.ReactivarAsync(1, null)).Success);
            var l1d = await DbContext.Set<Licencia>().AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(l1d.Activo);
            Assert.Contains(await DbContext.Set<AuditoriaAdmin>().AsNoTracking().ToListAsync(),
                a => a.IdLicenciaAfectada == 1 && a.Accion == "Licencia reactivada");
        }

        [Fact]
        public async Task Nuevas_CalculaEtapasActivacionYValidaDias()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Completa", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-2) });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "SoloCampo", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-3) });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Vacia", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-4) });
            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "Vieja", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-40) });

            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "C1" });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = 1, Nombre = "Cam1", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "L1" });
            await AddTestDataAsync(new Siembra
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdTipoActividad = 2,
                IdMoneda = 1, Fecha = ahora
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, NombreCampania = "Cam1", FechaInicio = ahora,
                FechaFin = ahora, FechaCreacion = ahora, ResumenPorCultivoJson = "[]",
                ResumenPorCampoJson = "[]", ResumenPorLoteJson = "[]", ResumenAcopioJson = "[]"
            });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 2, Nombre = "C2" });

            var service = CrearServicio();
            Assert.Equal("VALIDATION_ERROR", (await service.ObtenerNuevasAsync(0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ObtenerNuevasAsync(366)).ErrorCode);

            var result = await service.ObtenerNuevasAsync(30);
            Assert.True(result.Success, result.ErrorMessage);
            var dto = result.Data!;
            Assert.Equal(30, dto.Dias);
            Assert.Equal(3, dto.TotalAltas);
            Assert.Equal(Math.Round((100m + 20m + 0m) / 3m, 1), dto.PorcentajeActivacionPromedio);
            var completa = dto.Licencias.Single(x => x.IdLicencia == 1);
            Assert.Equal("Activado", completa.EtapaActual);
            Assert.Equal(100, completa.PorcentajeActivacion);
            Assert.True(completa.TieneCampo && completa.TieneLotes && completa.TieneCampania && completa.TienePrimeraLabor && completa.TienePrimerPdf);
            var soloCampo = dto.Licencias.Single(x => x.IdLicencia == 2);
            Assert.Equal("Lotes", soloCampo.EtapaActual);
            Assert.Equal(20, soloCampo.PorcentajeActivacion);
            Assert.False(soloCampo.TieneLotes);
            var vacia = dto.Licencias.Single(x => x.IdLicencia == 3);
            Assert.Equal("Campo", vacia.EtapaActual);
            Assert.Equal(0, vacia.PorcentajeActivacion);

            var solo7 = await service.ObtenerNuevasAsync(7);
            Assert.Equal(3, solo7.Data!.TotalAltas);

            var sinAltas = await CrearServicio().ObtenerNuevasAsync(1);
            Assert.True(sinAltas.Success);
            Assert.Equal(0, sinAltas.Data!.PorcentajeActivacionPromedio);
        }

        [Fact]
        public async Task Nuevas_CubreEtapasIntermediasDeActivacion()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            for (var i = 1; i <= 4; i++)
                await AddTestDataAsync(new Licencia { Id = i, RazonSocial = $"L{i}", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-1) });

            // L1: campo + lote + campaña, sin labor => Primera labor
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "C1" });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = 1, Nombre = "Cam1", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampania = 1, IdCampo = 1, Nombre = "L1" });
            // L2: campo + lote, sin campaña => Campaña
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 2, Nombre = "C2" });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 2, IdCampania = 1, IdCampo = 2, Nombre = "L2" });
            // L3: campo + lote + campaña + labor, sin PDF => Primer PDF
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = 3, Nombre = "C3" });
            await AddTestDataAsync(new Campania { Id = 3, IdLicencia = 3, Nombre = "Cam3", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 3, IdCampania = 3, IdCampo = 3, Nombre = "L3" });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1, IdLicencia = 3, IdCampania = 3, IdLote = 3, IdTipoActividad = 4, IdMoneda = 1, Fecha = ahora
            });

            var result = await CrearServicio().ObtenerNuevasAsync(30);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Primera labor", result.Data!.Licencias.Single(x => x.IdLicencia == 1).EtapaActual);
            Assert.Equal("Campaña", result.Data.Licencias.Single(x => x.IdLicencia == 2).EtapaActual);
            Assert.Equal("Primer PDF", result.Data.Licencias.Single(x => x.IdLicencia == 3).EtapaActual);
            Assert.Equal("Campo", result.Data.Licencias.Single(x => x.IdLicencia == 4).EtapaActual);
        }

        [Fact]
        public async Task MetricasYExportacionCsv_CalculanSerieMensual()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            var inicioMes = new DateTime(ahora.Year, ahora.Month, 1);
            var mesAnterior = inicioMes.AddMonths(-1);
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Activa", IdPlan = 2, Activo = true, RegistrationDate = mesAnterior.AddDays(2) });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Nueva", IdPlan = 2, Activo = true, RegistrationDate = inicioMes.AddDays(1) });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Baja", IdPlan = 2, Activo = false, RegistrationDate = mesAnterior.AddDays(1), ModificationDate = inicioMes.AddDays(2) });
            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "BajaSinFecha", IdPlan = 2, Activo = false, RegistrationDate = inicioMes.AddMonths(-5), ModificationDate = null });
            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 1, IdLicencia = 1, MpPaymentId = "p1", Estado = "approved", Importe = 1000m, Moneda = "ARS",
                FechaPago = mesAnterior.AddDays(3)
            });
            await AddTestDataAsync(new PagoSuscripcion
            {
                Id = 2, IdLicencia = 1, MpPaymentId = "p2", Estado = "approved", Importe = 2000m, Moneda = "ARS",
                FechaPago = inicioMes.AddDays(3)
            });
            await AddTestDataAsync(new PagoLicencia
            {
                Id = 1, IdLicencia = 1, Precio = 500m, Fecha = inicioMes.AddDays(4), TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento
            });
            var service = CrearServicio();

            Assert.Equal("VALIDATION_ERROR", (await service.ObtenerMetricasAsync(0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ObtenerMetricasAsync(25)).ErrorCode);

            var result = await service.ObtenerMetricasAsync(2);
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Serie.Count);
            var primero = result.Data.Serie[0];
            var segundo = result.Data.Serie[1];
            Assert.Equal(mesAnterior.ToString("yyyy-MM"), primero.Periodo);
            Assert.Equal(inicioMes.ToString("yyyy-MM"), segundo.Periodo);
            Assert.Equal(2, primero.Altas); // activa + baja se registraron en mes anterior
            Assert.Equal(0, primero.Bajas);
            Assert.Equal(2, primero.Activos);
            Assert.Equal(1000m, primero.CobradoARS);
            Assert.Equal(1, primero.CantidadPagos);
            Assert.Equal(1000m, primero.TicketPromedioARS);
            Assert.Equal(0m, primero.ChurnPct);
            Assert.Equal(1, segundo.Altas);
            Assert.Equal(1, segundo.Bajas);
            Assert.Equal(2, segundo.Activos);
            Assert.Equal(2500m, segundo.CobradoARS);
            Assert.Equal(2, segundo.CantidadPagos);
            Assert.Equal(1250m, segundo.TicketPromedioARS);
            Assert.Equal(50m, segundo.ChurnPct);

            var csv = await service.ExportarMetricasCsvAsync(2);
            Assert.True(csv.Success, csv.ErrorMessage);
            Assert.Contains("Periodo;Altas;Bajas;Activos;CobradoARS;CantidadPagos;TicketPromedioARS;ChurnPct", csv.Data!);
            Assert.Contains($"{segundo.Periodo};1;1;2;2500;2;1250;50", csv.Data!);
            Assert.Equal("VALIDATION_ERROR", (await service.ExportarMetricasCsvAsync(0)).ErrorCode);

            var vacio = await service.ObtenerMetricasAsync(1);
            Assert.True(vacio.Success);
            Assert.Single(vacio.Data!.Serie);
        }

        [Fact]
        public async Task EventosWebhook_FiltraPorEstadoYTexto()
        {
            await AddTestDataAsync(new EventoWebhookMercadoPago
            {
                Id = 1, EventKey = "k1", Tipo = "subscription_preapproval", ResourceId = "pre-1",
                Procesado = true, FechaRecepcion = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new EventoWebhookMercadoPago
            {
                Id = 2, EventKey = "k2", Tipo = "payment", ResourceId = "pay-2", Error = "Firma inválida",
                Procesado = false, FechaRecepcion = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new EventoWebhookMercadoPago
            {
                Id = 3, EventKey = "k3", Tipo = "subscription_authorized_payment", ResourceId = "pay-3",
                Procesado = false, FechaRecepcion = TimeHelper.GetArgentinaTime()
            });
            var service = CrearServicio();

            Assert.Equal(3, (await service.ObtenerEventosWebhookAsync()).Data!.Count);
            Assert.Single((await service.ObtenerEventosWebhookAsync(estado: "procesado")).Data!);
            Assert.Single((await service.ObtenerEventosWebhookAsync(estado: "error")).Data!);
            Assert.Single((await service.ObtenerEventosWebhookAsync(estado: "pendiente")).Data!);
            Assert.Equal(3, (await service.ObtenerEventosWebhookAsync(estado: "otro")).Data!.Count);
            Assert.Single((await service.ObtenerEventosWebhookAsync(texto: "pre-1")).Data!);
            Assert.Single((await service.ObtenerEventosWebhookAsync(texto: "Firma")).Data!);
            Assert.Single((await service.ObtenerEventosWebhookAsync(texto: "subscription_authorized")).Data!);
        }

        [Fact]
        public async Task Metodos_ExigenSuperAdmin()
        {
            var service = CrearServicio(superAdmin: false);

            Assert.Equal("FORBIDDEN", (await service.ObtenerDashboardAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerClientesAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerNuevasAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerRiesgoAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerMetricasAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ExportarMetricasCsvAsync()).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerFichaAsync(1)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ListarNotasAsync(1)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.CrearNotaAsync(1, "x", false)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ExtenderPruebaAsync(1, 1)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.SuspenderAsync(1, null)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ReactivarAsync(1, null)).ErrorCode);
            Assert.Equal("FORBIDDEN", (await service.ObtenerEventosWebhookAsync()).ErrorCode);
        }

        [Fact]
        public async Task Clientes_LicenciasLegacySinPlan_ResuelvenPlan()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Legacy gratis", IdPlan = null, EsPlanGratuito = true, Activo = true, RegistrationDate = ahora.AddDays(-5) });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Legacy paga", IdPlan = null, EsPlanGratuito = false, Activo = true, RegistrationDate = null });
            var service = CrearServicio();

            var r = await service.ObtenerClientesAsync();

            Assert.True(r.Success, r.ErrorMessage);
            var gratis = r.Data!.Single(x => x.IdLicencia == 1);
            Assert.Equal("Gratuito", gratis.PlanCodigo);
            Assert.Equal("Gratuito", gratis.PlanNombre);
            Assert.True(gratis.EsPlanGratuito);
            Assert.Equal("Bajo", gratis.NivelRiesgo);
            var paga = r.Data.Single(x => x.IdLicencia == 2);
            Assert.Equal("SinPlan", paga.PlanCodigo);
            Assert.Equal("Sin plan", paga.PlanNombre);
            Assert.Equal("Medio", paga.NivelRiesgo);
            Assert.Equal("Sin suscripción activa", paga.MotivoRiesgo);
        }

        [Fact]
        public async Task DashboardYNuevas_ManejanLicenciaSinFechaAlta()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Sin fecha", IdPlan = 2, Activo = true, RegistrationDate = null });
            var licencia = await DbContext.Set<Licencia>().FirstAsync(l => l.Id == 1);
            licencia.RegistrationDate = null;
            await DbContext.SaveChangesAsync();
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-sin-fecha", ExternalReference = "r",
                Estado = "authorized", Monto = 29900m, FrecuenciaMeses = 1
            });
            var service = CrearServicio();

            var dashboard = await service.ObtenerDashboardAsync();
            Assert.True(dashboard.Success);
            Assert.Equal(0, dashboard.Data!.AltasRecientes);
            Assert.Equal(1, dashboard.Data.LicenciasActivas);

            var nuevas = await service.ObtenerNuevasAsync(30);
            Assert.True(nuevas.Success);
            Assert.Equal(0, nuevas.Data!.TotalAltas);

            var metricas = await service.ObtenerMetricasAsync(2);
            Assert.True(metricas.Success);
            Assert.All(metricas.Data!.Serie, m => Assert.Equal(0, m.Activos));
        }

        [Fact]
        public async Task Metricas_PagoLicenciaFueraDeRangoYUsuarioSinNombre()
        {
            await SeedPlanesAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Alpha", IdPlan = 2, Activo = true, RegistrationDate = ahora.AddDays(-10) });
            await AddTestDataAsync(new PagoLicencia
            {
                Id = 1, IdLicencia = 1, Precio = 999m, Fecha = ahora.AddMonths(-5), TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento
            });
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IsSuperAdmin).Returns(true);
            user.SetupGet(u => u.UserName).Returns((string)null!);
            var service = new SuperAdminPanelService(
                GetService<IUnitOfWork>(),
                NullLogger<SuperAdminPanelService>.Instance,
                user.Object,
                TenantAccessor);

            var metricas = await service.ObtenerMetricasAsync(2);
            Assert.True(metricas.Success);
            Assert.All(metricas.Data!.Serie, m => Assert.Equal(0m, m.CobradoARS));

            var nota = await service.CrearNotaAsync(1, "Nota sin usuario", false);
            Assert.True(nota.Success);
            Assert.Equal("sistema", nota.Data!.Usuario);
            var auditoriaNota = await DbContext.Set<AuditoriaAdmin>().AsNoTracking()
                .SingleAsync(a => a.Accion == "Nota creada");
            Assert.Equal("Nota interna", auditoriaNota.Detalle);
            Assert.Equal("sistema", auditoriaNota.Usuario);

            Assert.True((await service.ExtenderPruebaAsync(1, 5)).Success);
            var auditoriaPrueba = await DbContext.Set<AuditoriaAdmin>().AsNoTracking()
                .SingleAsync(a => a.Accion == "Prueba extendida");
            Assert.Equal("sistema", auditoriaPrueba.Usuario);

            Assert.True((await service.SuspenderAsync(1, "motivo")).Success);
            var auditoriaSusp = await DbContext.Set<AuditoriaAdmin>().AsNoTracking()
                .SingleAsync(a => a.Accion == "Licencia suspendida");
            Assert.Equal("sistema", auditoriaSusp.Usuario);
        }

        [Fact]
        public async Task Ficha_SinSuscripcionNiPagosNiNotas()
        {
            await SeedRiesgoYClientesAsync();
            var service = CrearServicio();

            var r = await service.ObtenerFichaAsync(2);

            Assert.True(r.Success, r.ErrorMessage);
            var ficha = r.Data!;
            Assert.Null(ficha.EstadoSuscripcion);
            Assert.Null(ficha.FechaProximoPago);
            Assert.Null(ficha.GraciaHasta);
            Assert.Empty(ficha.Pagos);
            Assert.Empty(ficha.Notas);
            Assert.Empty(ficha.Auditoria);
        }

        [Fact]
        public async Task Metodos_CubrenErroresDeBase()
        {
            await SeedRiesgoYClientesAsync();
            var service = CrearServicio();
            DbContext.Dispose();

            Assert.Equal("DATABASE_ERROR", (await service.ObtenerDashboardAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerClientesAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerNuevasAsync(30)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerRiesgoAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerMetricasAsync(2)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ExportarMetricasCsvAsync(2)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerFichaAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ListarNotasAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.CrearNotaAsync(1, "x", false)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ExtenderPruebaAsync(1, 1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.SuspenderAsync(1, null)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ReactivarAsync(1, null)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await service.ObtenerEventosWebhookAsync()).ErrorCode);
        }
    }
}
