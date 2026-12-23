using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuscripcionVigenciaServiceTests : ServiceTestBase
    {
        private readonly Mock<IEmailService> _email = new();

        private SuscripcionVigenciaService CrearServicio(
            int? graciaDias = null,
            IUnitOfWork? unitOfWork = null,
            IEmailService? email = null)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:GraciaDias"] = graciaDias?.ToString()
                })
                .Build();

            return new SuscripcionVigenciaService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                email ?? _email.Object,
                config);
        }

        private async Task SembrarLicenciaAsync(
            int id = 1,
            bool activo = true,
            string estado = "authorized",
            DateTime? fechaFinPeriodo = null,
            DateTime? graciaHasta = null,
            bool conAdmin = true)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = id,
                RazonSocial = $"Licencia {id}",
                Activo = activo,
                EsPlanGratuito = false,
                IdPlan = 2
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = id,
                IdLicencia = id,
                IdPlan = 2,
                PreapprovalId = $"pre-{id}",
                ExternalReference = $"licencia-{id}-ref",
                Estado = estado,
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFinPeriodo = fechaFinPeriodo,
                GraciaHasta = graciaHasta
            });
            if (conAdmin)
            {
                await AddTestDataAsync(new Usuario
                {
                    Id = id * 10,
                    IdLicencia = id,
                    Nombre = $"Admin {id}",
                    Email = $"admin{id}@test.local",
                    Rol = Roles.Administrador,
                    Activo = true,
                    EmailConfirmed = true
                });
            }
        }

        [Fact]
        public async Task EvaluarAsync_AuthorizedConPeriodoVencido_PasaAGraciaYNotificaUnaVez()
        {
            var ahora = new DateTime(2026, 12, 23, 10, 0, 0);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1));

            var servicio = CrearServicio(graciaDias: 5);
            var cambios = await servicio.EvaluarAsync(ahora);

            Assert.Equal(1, cambios);
            DbContext.ChangeTracker.Clear();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(ahora.AddDays(-1).AddDays(5), suscripcion.GraciaHasta);
            Assert.Equal("vigencia-suscripcion", suscripcion.ModificationUser);

            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Suscripción en período de gracia", auditoria.Accion);
            Assert.Equal(1, auditoria.IdLicenciaAfectada);
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.Equal(TipoNotificacion.Suscripcion, notificacion.Tipo);
            Assert.Equal(10, notificacion.IdUsuario);
            Assert.Contains("renovación", notificacion.Mensaje);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin1@test.local", "Admin 1", "Aviso de tu suscripción en RindeCampo",
                It.Is<string>(m => m.Contains("renovación")), "Licencia:1"), Times.Once);

            // Reevaluar en la misma fecha no vuelve a notificar ni duplicar.
            var cambios2 = await servicio.EvaluarAsync(ahora);
            Assert.Equal(0, cambios2);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task EvaluarAsync_AuthorizedConGraciaVencida_SuspendeYReutilizaNotificacionDelDia()
        {
            var ahora = new DateTime(2026, 12, 23, 10, 0, 0);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-10));

            var servicio = CrearServicio(graciaDias: 5);
            // Primera evaluación: período vencido hace 10 días con gracia 5 -> vence directo.
            var cambios = await servicio.EvaluarAsync(ahora);

            Assert.Equal(1, cambios);
            DbContext.ChangeTracker.Clear();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.False(licencia.Activo);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Suscripción vencida", auditoria.Accion);
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.Contains("suspendido", notificacion.Mensaje);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin1@test.local", "Admin 1", It.IsAny<string>(),
                It.Is<string>(m => m.Contains("suspendido")), "Licencia:1"), Times.Once);

            // Licencia ya inactiva: no se procesa nuevamente.
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
        }

        [Fact]
        public async Task EvaluarAsync_GraciaConfiguradaEnCero_SuspendeEnLaPrimeraEvaluacion()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddMinutes(-1));

            var cambios = await CrearServicio(graciaDias: 0).EvaluarAsync(ahora);

            Assert.Equal(1, cambios);
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
            Assert.Equal("Suscripción vencida", (await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync()).Accion);
        }

        [Fact]
        public async Task EvaluarAsync_Cancelada_MantieneAccesoHastaFinDePeriodoYLuegoSuspende()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(estado: "cancelled", fechaFinPeriodo: ahora.AddDays(10));

            var servicio = CrearServicio();
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);

            var despues = ahora.AddDays(11);
            Assert.Equal(1, await servicio.EvaluarAsync(despues));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Suscripción cancelada finalizada", auditoria.Accion);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.Is<string>(m => m.Contains("cancelada")), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task EvaluarAsync_ExpiradaSinFechaFinPeriodoNoObtienePeriodoFuturoYSuspende()
        {
            var ahora = new DateTime(2026, 12, 23);
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Expirada reciente", Activo = true,
                EsPlanGratuito = false, IdPlan = 2
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref", Estado = "expired",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora, FechaFinPeriodo = null
            });

            Assert.Equal(1, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(ahora, suscripcion.FechaFinPeriodo);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Suscripción expirada finalizada", auditoria.Accion);
        }

        [Fact]
        public async Task EvaluarAsync_PausadaConPeriodoVencido_PasaAGraciaYLuegoSuspende()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(estado: "paused", fechaFinPeriodo: ahora.AddDays(-1));
            var servicio = CrearServicio(graciaDias: 5);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(ahora.AddDays(-1).AddDays(5), suscripcion.GraciaHasta);
            Assert.Equal("Suscripción pausada en período de gracia",
                (await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync()).Accion);

            // Aún dentro de la gracia no cambia.
            Assert.Equal(0, await servicio.EvaluarAsync(ahora.AddDays(2)));

            Assert.Equal(1, await servicio.EvaluarAsync(ahora.AddDays(5)));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
            var auditorias = await DbContext.AuditoriasAdmin.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
            Assert.Equal("Suscripción pausada vencida", auditorias.Last().Accion);
            // Evaluaciones en fechas distintas generan avisos por cada transición.
            Assert.Equal(2, (await DbContext.Notificaciones.AsNoTracking().ToListAsync()).Count);
        }

        [Fact]
        public async Task EvaluarAsync_MismaFecha_ActualizaNotificacionSinDuplicarla()
        {
            var ahora = new DateTime(2026, 12, 23, 10, 0, 0);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1));
            var servicio = CrearServicio(graciaDias: 5);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("preparar"))
            {
                var suscripcion = await DbContext.SuscripcionesMercadoPago.FirstAsync();
                suscripcion.GraciaHasta = ahora.AddHours(-1);
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();

            Assert.Equal(1, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.Contains("suspendido", notificacion.Mensaje);
            Assert.Equal(2, await DbContext.AuditoriasAdmin.CountAsync());
        }

        [Fact]
        public async Task EvaluarAsync_PendienteYSinSuscripcion_NoCambian_AutorizadaSinFechasEntraEnGracia()
        {
            await SembrarLicenciaAsync(estado: "pending");
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Sin suscripción", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 3, PreapprovalId = "pre-3", ExternalReference = "licencia-3-ref",
                Estado = "authorized", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1
            });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Sin fechas", Activo = true });

            Assert.Equal(1, await CrearServicio(graciaDias: 5).EvaluarAsync(new DateTime(2026, 12, 23)));
            DbContext.ChangeTracker.Clear();
            Assert.Equal(3, await DbContext.Licencias.CountAsync(l => l.Activo));
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.IdLicencia == 3);
                Assert.Equal(new DateTime(2026, 12, 28), suscripcion.GraciaHasta);
            }
            _email.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EvaluarAsync_SinAdministradores_NoNotificaEmail()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1), conAdmin: false);

            Assert.Equal(1, await CrearServicio(graciaDias: 5).EvaluarAsync(ahora));
            _email.VerifyNoOtherCalls();
            Assert.Empty(await DbContext.Notificaciones.AsNoTracking().ToListAsync());
        }

        [Fact]
        public async Task EvaluarLicenciaAsync_SoloEvaluaLaLicenciaIndicadaYValidaId()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarLicenciaAsync(id: 1, fechaFinPeriodo: ahora.AddDays(-1));
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Otra", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 2, PreapprovalId = "pre-2", ExternalReference = "licencia-2-ref",
                Estado = "authorized", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-1)
            });

            var servicio = CrearServicio(graciaDias: 5);
            Assert.False(await servicio.EvaluarLicenciaAsync(0));
            Assert.True(await servicio.EvaluarLicenciaAsync(1));

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.NotNull((await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.IdLicencia == 1)).GraciaHasta);
                Assert.Null((await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.IdLicencia == 2)).GraciaHasta);
            }
        }

        [Fact]
        public async Task EvaluarAsync_ErroresDeEmailYRepositorio_NoRompenLaEvaluacion()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1));
            _email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("SMTP caído"));

            var servicio = CrearServicio(graciaDias: 5);
            Assert.Equal(1, await servicio.EvaluarAsync(ahora));

            // UnitOfWork que falla al consultar usuarios para emails: se registra warning y no falla.
            var uowMock = new Mock<IUnitOfWork>();
            uowMock.Setup(u => u.Repository<Usuario>()).Throws(new InvalidOperationException("repo caído"));
            var servicioEmailRoto = CrearServicio(graciaDias: 5, unitOfWork: uowMock.Object, email: _email.Object);
            // No hay licencias en el UoW mock -> retorna 0 sin tocar repositorio de usuarios.
            Assert.Equal(0, await servicioEmailRoto.EvaluarAsync(ahora));

            DbContext.Dispose();
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
        }

        [Fact]
        public async Task EvaluarAsync_RamasDeEstadosSinCambiosYExpirada()
        {
            var ahora = new DateTime(2026, 12, 23);
            // authorized con período futuro: sin cambios.
            await SembrarLicenciaAsync(id: 1, fechaFinPeriodo: ahora.AddDays(10));
            // paused con período futuro: sin cambios.
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Pausada futura", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 3, IdLicencia = 3, PreapprovalId = "pre-3", ExternalReference = "licencia-3-ref",
                Estado = "paused", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(10)
            });

            Assert.Equal(0, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.Equal(2, await DbContext.Licencias.CountAsync(l => l.Activo));

            // Expirada con período vencido: suspende y usa el texto de expirada.
            await AddTestDataAsync(new Licencia { Id = 5, RazonSocial = "Expirada", Activo = true });
            await AddTestDataAsync(new Usuario
            {
                Id = 50, IdLicencia = 5, Nombre = "Admin 5", Email = "admin5@test.local",
                Rol = Roles.Administrador, Activo = true, EmailConfirmed = true
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 5, IdLicencia = 5, PreapprovalId = "pre-5", ExternalReference = "licencia-5-ref",
                Estado = "expired", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-1)
            });
            Assert.Equal(1, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 5)).Activo);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync(a => a.IdLicenciaAfectada == 5);
            Assert.Equal("Suscripción expirada finalizada", auditoria.Accion);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.Is<string>(m => m.Contains("expiró")), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task EvaluarAsync_PausadaConPeriodoMuyViejo_SuspendeDirectoYCubreGraciaInvalida()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "paused", fechaFinPeriodo: ahora.AddDays(-10));
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Authorized gracia vencida", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 2, PreapprovalId = "pre-2", ExternalReference = "licencia-2-ref",
                Estado = "authorized", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-10),
                GraciaHasta = ahora.AddDays(-1)
            });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Authorized gracia futura", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 3, IdLicencia = 3, PreapprovalId = "pre-3", ExternalReference = "licencia-3-ref",
                Estado = "authorized", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                GraciaHasta = ahora.AddDays(2)
            });
            await AddTestDataAsync(new Licencia { Id = 4, RazonSocial = "Gracia default", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 4, IdLicencia = 4, PreapprovalId = "pre-4", ExternalReference = "licencia-4-ref",
                Estado = "authorized", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-1)
            });

            var servicio = CrearServicio(graciaDias: -1);
            Assert.Equal(3, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 2)).Activo);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 3)).Activo);
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var graciaDefault = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.IdLicencia == 4);
                Assert.Equal(ahora.AddDays(-1).AddDays(SuscripcionVigenciaService.DefaultGraciaDias), graciaDefault.GraciaHasta);
            }
        }

        [Fact]
        public async Task EvaluarAsync_ConfigGraciaInvalida_UsaDefault()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, fechaFinPeriodo: ahora.AddDays(-1));

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:GraciaDias"] = "no-es-numero"
                })
                .Build();
            var servicio = new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                _email.Object,
                config);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.IdLicencia == 1);
                Assert.Equal(ahora.AddDays(-1).AddDays(SuscripcionVigenciaService.DefaultGraciaDias), suscripcion.GraciaHasta);
            }
        }

        private sealed class UsuarioFallaSegundaConsultaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private int _consultasUsuario;

            public UsuarioFallaSegundaConsultaUnitOfWork(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(Usuario))
                {
                    _consultasUsuario++;
                    if (_consultasUsuario >= 2)
                        throw new InvalidOperationException("usuarios caídos");
                }
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        [Fact]
        public async Task EvaluarAsync_FallaAlCargarUsuariosParaEmail_RegistraAvisoYNoRompe()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1));
            var uow = new UsuarioFallaSegundaConsultaUnitOfWork(GetService<IUnitOfWork>());

            var cambios = await CrearServicio(graciaDias: 5, unitOfWork: uow).EvaluarAsync(ahora);

            Assert.Equal(1, cambios);
            _email.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EvaluarAsync_PausadaSinFechaFinPeriodo_UsaFechaProximoPagoYEntraEnGracia()
        {
            var ahora = new DateTime(2026, 12, 23);
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Pausada sin fin", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, PreapprovalId = "pre-1", ExternalReference = "licencia-1-ref",
                Estado = "paused", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora.AddMonths(-2),
                FechaProximoPago = ahora.AddDays(-1),
                FechaFinPeriodo = null
            });

            Assert.Equal(1, await CrearServicio(graciaDias: 5).EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(ahora.AddDays(-1), suscripcion.FechaFinPeriodo);
            Assert.Equal(ahora.AddDays(4), suscripcion.GraciaHasta);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_GraciaAnteriorAlFinDePeriodo_SeRenuevaDesdeFinDePeriodo()
        {
            var ahora = new DateTime(2026, 12, 23);
            var finPeriodo = ahora.AddDays(-1);
            await SembrarLicenciaAsync(fechaFinPeriodo: finPeriodo, graciaHasta: ahora.AddDays(-2));

            Assert.Equal(1, await CrearServicio(graciaDias: 5).EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(finPeriodo.AddDays(5), suscripcion.GraciaHasta);
            Assert.Equal("Suscripción en período de gracia",
                (await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync()).Accion);
        }

        [Fact]
        public async Task EvaluarAsync_EstadoDesconocidoYConfiguracionNula_NoCambia()
        {
            var ahora = new DateTime(2026, 12, 23);
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Estado desconocido", Activo = true });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, PreapprovalId = "pre-1", ExternalReference = "licencia-1-ref",
                Estado = "desconocido", Monto = 1, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-10)
            });

            var servicio = new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                _email.Object,
                configuration: null);

            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_SinLicencias_DevuelveCero()
        {
            Assert.Equal(0, await CrearServicio().EvaluarAsync(new DateTime(2026, 12, 23)));
            Assert.Equal(0, await CrearServicio().EvaluarVencimientosAsync());
        }

        [Fact]
        public async Task EvaluarAsync_CanceladaVencidaConPendingMasNueva_SuspendeLicencia()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "cancelled", fechaFinPeriodo: ahora.AddDays(-1));
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-pending",
                ExternalReference = "licencia-1-pending", Estado = "pending",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora, FechaFinPeriodo = null
            });

            Assert.Equal(1, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Suscripción cancelada finalizada", auditoria.Accion);
        }

        [Fact]
        public async Task EvaluarAsync_CanceladaConPeriodoFuturoYPendingMasNueva_MantieneAccesoHastaFinDePeriodo()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "cancelled", fechaFinPeriodo: ahora.AddDays(5));
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-pending",
                ExternalReference = "licencia-1-pending", Estado = "pending",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora, FechaFinPeriodo = null
            });

            var servicio = CrearServicio();
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora.AddDays(6)));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_CanceladaNuncaPagadaMasNuevaNoOpacaPagadaAnteriorVigente()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "cancelled", fechaFinPeriodo: ahora.AddDays(5));
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-nunca-pagada",
                ExternalReference = "licencia-1-nunca", Estado = "cancelled",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora, FechaFinPeriodo = null
            });

            var servicio = CrearServicio();
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora.AddDays(6)));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_CanceladaSinPeriodoYSinOtras_Suspende()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "cancelled", fechaFinPeriodo: null);

            Assert.Equal(1, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_LicenciaEnPruebaConCanceladaNuncaPagada_MantieneAccesoHastaFinPrueba()
        {
            var ahora = new DateTime(2026, 12, 23);
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Prueba", Activo = true, EsPrueba = true,
                FechaFinPrueba = ahora.AddDays(5), IdPlan = 2
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref", Estado = "cancelled",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora, FechaFinPeriodo = null
            });

            var servicio = CrearServicio();
            Assert.Equal(0, await servicio.EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);

            Assert.Equal(1, await servicio.EvaluarAsync(ahora.AddDays(6)));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_LicenciaGratuitaConCanceladaVencida_MantieneActivo()
        {
            var ahora = new DateTime(2026, 12, 23);
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Gratuita", Activo = true, EsPlanGratuito = true, IdPlan = 1
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref", Estado = "cancelled",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora.AddMonths(-2), FechaFinPeriodo = ahora.AddDays(-1)
            });

            Assert.Equal(0, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarAsync_AuthorizedSinFechaFinPeriodoConGraciaVencida_SuspendeYCompletaPeriodo()
        {
            var ahora = new DateTime(2026, 12, 23);
            var inicio = ahora.AddMonths(-3);
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Sin fin de período", Activo = true, IdPlan = 2 });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref", Estado = "authorized",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = inicio, FechaFinPeriodo = null, GraciaHasta = null
            });

            Assert.Equal(1, await CrearServicio(graciaDias: 0).EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(inicio.AddMonths(1), suscripcion.FechaFinPeriodo);
            Assert.Equal("Suscripción vencida",
                (await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync()).Accion);
        }

        [Fact]
        public async Task EvaluarAsync_AuthorizedVigenteMasNuevaQueCanceladaVencida_NoSuspende()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaAsync(id: 1, estado: "cancelled", fechaFinPeriodo: ahora.AddDays(-1));
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 2, IdLicencia = 1, IdPlan = 2, PreapprovalId = "pre-vigente",
                ExternalReference = "licencia-1-vigente", Estado = "authorized",
                Monto = 29900m, Moneda = "ARS", FrecuenciaMeses = 1,
                FechaInicio = ahora.AddDays(-10), FechaFinPeriodo = ahora.AddDays(10)
            });

            Assert.Equal(0, await CrearServicio().EvaluarAsync(ahora));
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task EvaluarVencimientosAsync_UsaFechaActual()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarLicenciaAsync(fechaFinPeriodo: ahora.AddDays(-1));

            var cambios = await CrearServicio(graciaDias: 5).EvaluarVencimientosAsync();

            Assert.Equal(1, cambios);
        }
    }
}
