using AgroForm.Model.Tenancy;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Cobertura de los caminos de <see cref="TenantScopeAccessor"/> agregados
    /// para el scope de sistema: Default, AsSystem, BeginScope con scope de
    /// sistema y notificación del fin de la cadena.
    /// </summary>
    public class TenantScopeAccessorEdgeTests
    {
        [Fact]
        public void Default_GetterYAsSystem_ConservanDatosYMarcanSistema()
        {
            var accessor = new TenantScopeAccessor();
            var normal = new TenantScope(1, 2, 3, "user", esSuperAdmin: true);

            accessor.Default = normal;
            try
            {
                Assert.Same(normal, accessor.Default);
                Assert.Null(accessor.CurrentSystemScopeId);

                var sistema = normal.AsSystem();

                Assert.True(sistema.EsScopeSistema);
                Assert.Equal(1, sistema.IdLicencia);
                Assert.Equal(2, sistema.IdCampania);
                Assert.Equal(3, sistema.IdUsuario);
                Assert.Equal("user", sistema.UserName);
                Assert.True(sistema.EsSuperAdmin);
            }
            finally
            {
                accessor.Default = null;
            }
        }

        [Fact]
        public void Default_ConScopeSistema_GeneraIdDeScopeSistema()
        {
            var accessor = new TenantScopeAccessor();
            var sistema = new TenantScope(1, 1, 1, "sistema", esSuperAdmin: false).AsSystem();

            accessor.Default = sistema;
            try
            {
                Assert.NotNull(accessor.CurrentSystemScopeId);
                Assert.True(accessor.Current?.EsScopeSistema);
            }
            finally
            {
                accessor.Default = null;
            }

            Assert.Null(accessor.CurrentSystemScopeId);
        }

        [Fact]
        public void BeginScope_ConScopeSistema_NotificaAlSalirYRestauraAmbiente()
        {
            var accessor = new TenantScopeAccessor();
            var eventos = new List<TenantSystemScopeEndedEventArgs>();
            accessor.SystemScopeEnded += (_, e) => eventos.Add(e);
            var scopeSistema = new TenantScope(1, 1, 1, "user", esSuperAdmin: false).AsSystem();

            using (accessor.BeginScope(scopeSistema))
            {
                Assert.NotNull(accessor.CurrentSystemScopeId);
                Assert.True(accessor.Current?.EsScopeSistema);
            }

            Assert.Null(accessor.CurrentSystemScopeId);
            var evento = Assert.Single(eventos);
            Assert.Null(evento.Motivo);
        }

        [Fact]
        public void BeginScope_ScopeSistemaAnidado_ComparteIdYNotificaAlSalirDelUltimo()
        {
            var accessor = new TenantScopeAccessor();
            var eventos = new List<TenantSystemScopeEndedEventArgs>();
            accessor.SystemScopeEnded += (_, e) => eventos.Add(e);
            var externo = new TenantScope(1, 1, 1, "user", esSuperAdmin: false).AsSystem();
            var interno = new TenantScope(2, 2, 2, "user", esSuperAdmin: false).AsSystem();

            using (accessor.BeginScope(externo))
            {
                var idExterno = accessor.CurrentSystemScopeId;
                Assert.NotNull(idExterno);

                using (accessor.BeginScope(interno))
                {
                    Assert.Equal(idExterno, accessor.CurrentSystemScopeId);
                }

                Assert.Empty(eventos);
                Assert.Equal(idExterno, accessor.CurrentSystemScopeId);
            }

            Assert.Null(accessor.CurrentSystemScopeId);
            Assert.Single(eventos);
        }
    }
}
