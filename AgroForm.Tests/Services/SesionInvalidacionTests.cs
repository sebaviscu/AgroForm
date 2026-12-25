using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Invalidación inmediata del cache de revalidación de sesión (TTL 60 s)
    /// ante cambios de usuario o licencia que afectan la validez de la cookie.
    /// </summary>
    public class SesionInvalidacionTests : ServiceTestBase
    {
        private readonly IUsuarioService _usuarioService;
        private readonly ILicenciaService _licenciaService;
        private readonly ISesionInvalidacionService _invalidacion;
        private readonly IMemoryCache _cache;

        public SesionInvalidacionTests()
        {
            _usuarioService = GetService<IUsuarioService>();
            _licenciaService = GetService<ILicenciaService>();
            _invalidacion = GetService<ISesionInvalidacionService>();
            _cache = GetService<IMemoryCache>();
        }

        private static ClaimsPrincipal CrearPrincipal(
            Roles rol = Roles.Operador,
            int idUsuario = 1,
            int idLicencia = 1)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, idUsuario.ToString()),
                new(ClaimTypes.Name, "testuser"),
                new(ClaimTypes.Role, ((int)rol).ToString()),
                new("Licencia", idLicencia.ToString())
            };
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));
        }

        private Task<bool> ValidarAsync(
            ClaimsPrincipal principal,
            DateTime? ahora = null,
            ISuscripcionVigenciaService? suscripcionVigenciaService = null)
            => UtilidadService.ValidarSesionAsync(
                principal,
                _usuarioService,
                _licenciaService,
                TenantAccessor,
                _cache,
                NullLogger.Instance,
                ahora,
                suscripcionVigenciaService: suscripcionVigenciaService);

        private async Task SembrarLicenciaYUsuarioAsync(
            int idLicencia = 1,
            int idUsuario = 1,
            Roles rol = Roles.Operador,
            bool licenciaActiva = true,
            bool esPrueba = false,
            DateTime? fechaFinPrueba = null,
            bool emailConfirmed = true)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = idLicencia,
                RazonSocial = $"Licencia {idLicencia}",
                Activo = licenciaActiva,
                EsPrueba = esPrueba,
                FechaFinPrueba = fechaFinPrueba
            });
            await AddTestDataAsync(new Usuario
            {
                Id = idUsuario,
                IdLicencia = idLicencia,
                Nombre = "testuser",
                Email = $"u{idUsuario}@test.local",
                Rol = rol,
                Activo = true,
                EmailConfirmed = emailConfirmed,
                PasswordHash = "hash",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private SuperAdminPanelService CrearSuperAdminPanelService()
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IsSuperAdmin).Returns(true);
            user.SetupGet(u => u.UserName).Returns("superadmin");
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);

            return new SuperAdminPanelService(
                GetService<IUnitOfWork>(),
                NullLogger<SuperAdminPanelService>.Instance,
                user.Object,
                TenantAccessor,
                _invalidacion);
        }

        // ============================================================
        // SesionInvalidacionService
        // ============================================================

        [Fact]
        public void InvalidarUsuario_RemueveSoloLaClaveDeEseUsuario()
        {
            var clave1 = UtilidadService.ObtenerClaveCacheSesion(1);
            var clave2 = UtilidadService.ObtenerClaveCacheSesion(2);
            _cache.Set(clave1, "a");
            _cache.Set(clave2, "b");

            _invalidacion.InvalidarUsuario(1);

            Assert.False(_cache.TryGetValue(clave1, out _));
            Assert.True(_cache.TryGetValue(clave2, out _));
        }

        [Fact]
        public async Task InvalidarLicenciaAsync_SoloInvalidaUsuariosDeEsaLicencia()
        {
            await SembrarLicenciaYUsuarioAsync(idLicencia: 1, idUsuario: 1);
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "otro",
                Email = "u2@test.local",
                Rol = Roles.Operador,
                Activo = true,
                EmailConfirmed = true,
                PasswordHash = "hash"
            });
            var clave1 = UtilidadService.ObtenerClaveCacheSesion(1);
            var clave2 = UtilidadService.ObtenerClaveCacheSesion(2);
            _cache.Set(clave1, "a");
            _cache.Set(clave2, "b");

            await _invalidacion.InvalidarLicenciaAsync(1);

            Assert.False(_cache.TryGetValue(clave1, out _));
            Assert.True(_cache.TryGetValue(clave2, out _));

            // Una licencia sin usuarios no falla.
            await _invalidacion.InvalidarLicenciaAsync(99);
        }

        // ============================================================
        // UsuarioService.UpdateAsync / DeleteAsync
        // ============================================================

        [Fact]
        public async Task UpdateAsync_CambiaRol_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(rol: Roles.Operador);
            var principal = CrearPrincipal(Roles.Operador);
            Assert.True(await ValidarAsync(principal));

            var usuario = (await _usuarioService.GetByIdAsync(1)).Data!;
            usuario.Rol = Roles.Administrador;
            var result = await _usuarioService.UpdateAsync(usuario);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task UpdateAsync_DesactivaUsuario_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));

            var usuario = (await _usuarioService.GetByIdAsync(1)).Data!;
            usuario.Activo = false;
            var result = await _usuarioService.UpdateAsync(usuario);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task UpdateAsync_CambiaEmail_InvalidaLaEntradaCacheada()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            Assert.True(_cache.TryGetValue(clave, out _));

            var usuario = (await _usuarioService.GetByIdAsync(1)).Data!;
            usuario.Email = "nuevo@test.local";
            var result = await _usuarioService.UpdateAsync(usuario);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(_cache.TryGetValue(clave, out _));
        }

        [Fact]
        public async Task UpdateAsync_CambioDePerfilInocuo_MantieneLaSesionCacheada()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var usuario = (await _usuarioService.GetByIdAsync(1)).Data!;
            usuario.Nombre = "Nombre actualizado";
            usuario.PhoneNumber = "123456";
            var result = await _usuarioService.UpdateAsync(usuario);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.True(_cache.TryGetValue(clave, out _));
            Assert.True(await ValidarAsync(principal));
        }

        [Fact]
        public async Task UpdateAsync_IntentaCambiarIdLicenciaOEmailConfirmed_NoLosAplicaNiInvalidaDeMas()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var usuario = (await _usuarioService.GetByIdAsync(1)).Data!;
            usuario.Nombre = "Solo nombre";
            usuario.IdLicencia = 2;
            usuario.EmailConfirmed = false;
            var result = await _usuarioService.UpdateAsync(usuario);
            Assert.True(result.Success, result.ErrorMessage);

            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(1, guardado.IdLicencia);
            Assert.True(guardado.EmailConfirmed);
            Assert.True(_cache.TryGetValue(clave, out _));
        }

        [Fact]
        public async Task DeleteAsync_Usuario_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));

            var result = await _usuarioService.DeleteAsync(1);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task DeleteRangeAsync_Usuario_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));

            var result = await _usuarioService.DeleteRangeAsync(new List<int> { 1 });
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task UpdateRangeAsync_CambiaRol_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(rol: Roles.Operador);
            var principal = CrearPrincipal(Roles.Operador);
            Assert.True(await ValidarAsync(principal));

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "testuser",
                    Email = "u1@test.local",
                    Activo = true,
                    Rol = Roles.Administrador
                }
            });
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task ReasignacionLicencia_TrasInvalidarUsuario_RechazaLaSesionCacheadaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(idLicencia: 1, idUsuario: 1);
            var principal = CrearPrincipal(idUsuario: 1, idLicencia: 1);
            Assert.True(await ValidarAsync(principal));

            // No hay servicio de reasignación en el producto; se simula el
            // cambio directo en la fila para comprobar que la cookie vieja
            // deja de ser válida al invalidar la entrada cacheada.
            using (TenantAccessor.BeginSystemScope("reasignación de licencia en test"))
            {
                var usuario = await DbContext.Usuarios.IgnoreQueryFilters().SingleAsync(u => u.Id == 1);
                usuario.IdLicencia = 2;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            _invalidacion.InvalidarUsuario(1);

            Assert.False(await ValidarAsync(principal));
        }

        // ============================================================
        // LicenciaService.UpdateAsync
        // ============================================================

        [Fact]
        public async Task LicenciaUpdateAsync_SuspendeLicencia_RechazaSesionInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: true);
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));

            var licencia = (await _licenciaService.GetByIdAsync(1)).Data!;
            licencia.Activo = false;
            var result = await _licenciaService.UpdateAsync(licencia);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.False(await ValidarAsync(principal));
        }

        [Fact]
        public async Task LicenciaUpdateAsync_CambioInocuo_MantieneLaSesionCacheada()
        {
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: true);
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var licencia = (await _licenciaService.GetByIdAsync(1)).Data!;
            licencia.RazonSocial = "Razón social actualizada";
            var result = await _licenciaService.UpdateAsync(licencia);
            Assert.True(result.Success, result.ErrorMessage);

            Assert.True(_cache.TryGetValue(clave, out _));
        }

        // ============================================================
        // SuperAdminPanelService
        // ============================================================

        [Fact]
        public async Task SuperAdmin_SuspenderYReactivarLicencia_InvalidaSesionInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync();
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));

            var service = CrearSuperAdminPanelService();

            Assert.True((await service.SuspenderAsync(1, "motivo")).Success);
            Assert.False(await ValidarAsync(principal));

            Assert.True((await service.ReactivarAsync(1, "motivo")).Success);
            Assert.True(await ValidarAsync(principal));
        }

        [Fact]
        public async Task SuperAdmin_ExtenderPruebaVencida_PermiteLaSesionInmediatamente()
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            await SembrarLicenciaYUsuarioAsync(
                licenciaActiva: true,
                esPrueba: true,
                fechaFinPrueba: hoy);
            var principal = CrearPrincipal();
            Assert.False(await ValidarAsync(principal, ahora: hoy));

            var service = CrearSuperAdminPanelService();
            Assert.True((await service.ExtenderPruebaAsync(1, 5)).Success);

            Assert.True(await ValidarAsync(principal, ahora: hoy));
        }

        // ============================================================
        // SuscripcionVigenciaService
        // ============================================================

        [Fact]
        public async Task SuscripcionVigencia_SuspendeLicencia_InvalidaSesionInmediatamente()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaYUsuarioAsync(rol: Roles.Administrador);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref",
                Estado = "cancelled",
                Monto = 1,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-10)
            });
            var principal = CrearPrincipal(Roles.Administrador);
            Assert.True(await ValidarAsync(principal, ahora: ahora));

            var vigencia = new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                emailService: null,
                configuration: null,
                sesionInvalidacion: _invalidacion);

            Assert.Equal(1, await vigencia.EvaluarAsync(ahora));

            Assert.False(await ValidarAsync(principal, ahora: ahora));
        }

        [Fact]
        public async Task ValidarSesionAsync_ConSuscripcionVigenciaQueSuspendeLicencia_RechazaLaSesion()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaYUsuarioAsync(rol: Roles.Administrador);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref",
                Estado = "cancelled",
                Monto = 1,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaFinPeriodo = ahora.AddDays(-10)
            });
            var principal = CrearPrincipal(Roles.Administrador);
            var vigencia = new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                emailService: null,
                configuration: null,
                sesionInvalidacion: _invalidacion);

            Assert.False(await ValidarAsync(principal, ahora, vigencia));

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.False(licencia.Activo);
        }

        [Fact]
        public async Task SuscripcionVigencia_EntraEnGracia_NoInvalidaLaSesion()
        {
            var ahora = new DateTime(2026, 12, 23);
            await SembrarLicenciaYUsuarioAsync(rol: Roles.Administrador);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref",
                Estado = "authorized",
                Monto = 1,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaInicio = ahora.AddMonths(-2),
                FechaFinPeriodo = ahora.AddDays(-1)
            });
            var principal = CrearPrincipal(Roles.Administrador);
            Assert.True(await ValidarAsync(principal, ahora: ahora));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:GraciaDias"] = "5"
                })
                .Build();
            var vigencia = new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                emailService: null,
                configuration: config,
                sesionInvalidacion: _invalidacion);

            Assert.Equal(1, await vigencia.EvaluarAsync(ahora));

            Assert.True(_cache.TryGetValue(clave, out _));
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
        }

        // ============================================================
        // SuscripcionMercadoPagoService
        // ============================================================

        [Fact]
        public async Task SuscripcionMercadoPago_ActivaLicencia_InvalidaSesionInmediatamente()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PrecioMensual = 29900m,
                PeriodicidadMeses = 1,
                Activo = true
            });
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: false);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-abc",
                Estado = "pending",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1
            });
            var principal = CrearPrincipal();
            Assert.False(await ValidarAsync(principal));

            var mpClient = new Mock<IMercadoPagoSuscripcionClient>();
            mpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-1",
                    Estado = "authorized",
                    ExternalReference = "licencia-1-abc",
                    PreapprovalPlanId = null,
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = new DateTime(2026, 12, 1),
                    FechaProximoPago = new DateTime(2027, 1, 1)
                });

            var service = new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                mpClient.Object,
                configuration: null,
                emailService: null,
                sesionInvalidacion: _invalidacion);

            var result = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_preapproval",
                Accion = "updated",
                ResourceId = "pre-1",
                Payload = "{}",
                EventId = "evt-activacion"
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(await ValidarAsync(principal));
        }

        [Fact]
        public async Task SuscripcionMercadoPago_AplicarPagoAprobadoActivaLicencia_InvalidaSesionInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: false);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 20,
                IdLicencia = 1,
                IdPlan = null,
                PreapprovalId = "pre-pago",
                ExternalReference = "licencia-1-pago",
                Estado = "pending",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1
            });
            var principal = CrearPrincipal();
            Assert.False(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            Assert.True(_cache.TryGetValue(clave, out _));

            var mpClient = new Mock<IMercadoPagoSuscripcionClient>();
            var ahora = TimeHelper.GetArgentinaTime();
            mpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-pago", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-pago",
                    PreapprovalId = "pre-pago",
                    Estado = "approved",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = ahora,
                    PeriodoDesde = ahora,
                    PeriodoHasta = ahora.AddMonths(1)
                });

            var service = new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                mpClient.Object,
                configuration: null,
                emailService: null,
                sesionInvalidacion: _invalidacion);

            var result = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_authorized_payment",
                Accion = "updated",
                ResourceId = "auth-pago",
                Payload = "{}",
                EventId = "evt-pago-activacion"
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
            Assert.True(await ValidarAsync(principal));
        }

        [Fact]
        public async Task SuscripcionMercadoPago_PreapprovalCanceladoSuspendeLicencia_InvalidaSesionInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: true);
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 21,
                IdLicencia = 1,
                IdPlan = null,
                PreapprovalId = "pre-cancel",
                ExternalReference = "licencia-1-cancel",
                Estado = "pending",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaFinPeriodo = null
            });
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var mpClient = new Mock<IMercadoPagoSuscripcionClient>();
            mpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-cancel", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-cancel",
                    Estado = "cancelled",
                    ExternalReference = "licencia-1-cancel",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1
                });

            var service = new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                mpClient.Object,
                configuration: null,
                emailService: null,
                sesionInvalidacion: _invalidacion);

            var result = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_preapproval",
                Accion = "updated",
                ResourceId = "pre-cancel",
                Payload = "{}",
                EventId = "evt-preapproval-cancel"
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
            Assert.False(await ValidarAsync(principal));
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.False(licencia.Activo);
        }

        // ============================================================
        // RegistroService.ActivarCuentaAsync
        // ============================================================

        [Fact]
        public async Task ActivarCuentaAsync_ConfirmaEmail_InvalidaLaSesionCacheada()
        {
            const string rawToken = "token-activacion-invalidacion";
            var ahora = TimeHelper.GetArgentinaTime();
            await SembrarLicenciaYUsuarioAsync(emailConfirmed: false);
            await AddTestDataAsync(new TokenUsuario
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = TipoTokenUsuario.ActivacionCuenta,
                TokenHash = HashToken(rawToken),
                FechaCreacion = ahora,
                FechaExpiracion = ahora.AddHours(1)
            });
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            _cache.Set(clave, "sesion");

            var service = new RegistroService(
                GetService<IUnitOfWork>(),
                NullLogger<RegistroService>.Instance,
                TenantAccessor,
                Mock.Of<IEmailService>(),
                new ConfigurationBuilder().Build(),
                sesionInvalidacion: _invalidacion);

            var result = await service.ActivarCuentaAsync(rawToken);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
            using (TenantAccessor.BeginSystemScope("assert activación"))
            {
                var confirmado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
                Assert.True(confirmado.EmailConfirmed);
            }
        }

        // ============================================================
        // LicenciaService.DeleteAsync / DeleteRangeAsync / UpdateRangeAsync
        // ============================================================

        [Fact]
        public async Task LicenciaDeleteAsync_InvalidaSesionDeUsuariosDeLaLicencia()
        {
            await SembrarLicenciaYUsuarioAsync();
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            _cache.Set(clave, "sesion");

            var result = await _licenciaService.DeleteAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
        }

        [Fact]
        public async Task LicenciaDeleteRangeAsync_InvalidaSesionDeUsuariosDeLasLicencias()
        {
            await SembrarLicenciaYUsuarioAsync();
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            _cache.Set(clave, "sesion");

            var result = await _licenciaService.DeleteRangeAsync(new List<int> { 1 });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
        }

        [Fact]
        public async Task LicenciaUpdateRangeAsync_CambiaEstadoQueAfectaLaSesion_InvalidaInmediatamente()
        {
            await SembrarLicenciaYUsuarioAsync(licenciaActiva: true);
            var principal = CrearPrincipal();
            Assert.True(await ValidarAsync(principal));
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);

            var result = await _licenciaService.UpdateRangeAsync(new List<Licencia>
            {
                new()
                {
                    Id = 1,
                    RazonSocial = $"Licencia 1",
                    Activo = false
                }
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(_cache.TryGetValue(clave, out _));
            Assert.False(await ValidarAsync(principal));
        }

        // ============================================================
        // SesionInvalidacionService best-effort
        // ============================================================

        [Fact]
        public async Task InvalidarLicenciaAsync_SiFallaLaLecturaDeUsuarios_NoRompeLaOperacionYDejaLaClaveHastaElTtl()
        {
            // Comportamiento documentado: la invalidación por licencia es
            // best-effort. Si la consulta de usuarios falla, el error se
            // registra y se traga para no romper la operación ya persistida;
            // la cookie anterior conserva la ventana acotada del TTL (60 s).
            var clave = UtilidadService.ObtenerClaveCacheSesion(1);
            _cache.Set(clave, "sesion");

            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Usuario>())
                .Throws(new InvalidOperationException("fallo simulado de lectura de usuarios"));
            var service = new SesionInvalidacionService(
                unitOfWork.Object,
                TenantAccessor,
                _cache,
                NullLogger<SesionInvalidacionService>.Instance);

            var excepcion = await Record.ExceptionAsync(() => service.InvalidarLicenciaAsync(1));

            Assert.Null(excepcion);
            Assert.True(_cache.TryGetValue(clave, out _));
        }

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    }
}
