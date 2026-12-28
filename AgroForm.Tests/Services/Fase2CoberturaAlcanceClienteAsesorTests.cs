using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E del contrato estatico AlcanceClienteAsesor: helpers fail-closed,
    /// filtros por cliente sobre InMemory y verificacion de campania exclusiva.
    /// </summary>
    public class Fase2CoberturaAlcanceClienteAsesorTests : ServiceTestBase
    {
        private static IUserContext CrearUsuario(Roles rol, int? idClienteAsesor, int? idLicencia = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 7,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario-alcance",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(7);
            mock.SetupGet(x => x.UserName).Returns("usuario-alcance");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        [Fact]
        public void Helpers_UsuarioNuloRolNoAcotadoYSinCliente_EvaluadosFailClosed()
        {
            Assert.False(AlcanceClienteAsesor.EsUsuarioAcotado(null));
            Assert.Null(AlcanceClienteAsesor.ObtenerIdCliente(null));
            Assert.False(AlcanceClienteAsesor.SinClienteAsignado(null));
            Assert.True(AlcanceClienteAsesor.PuedeEscribir(null));
            Assert.True(AlcanceClienteAsesor.PuedeVerCliente(null, 10));

            var admin = CrearUsuario(Roles.Administrador, null);
            Assert.False(AlcanceClienteAsesor.EsUsuarioAcotado(admin));
            Assert.Null(AlcanceClienteAsesor.ObtenerIdCliente(admin));
            Assert.False(AlcanceClienteAsesor.SinClienteAsignado(admin));
            Assert.True(AlcanceClienteAsesor.PuedeEscribir(admin));
            Assert.True(AlcanceClienteAsesor.PuedeVerCliente(admin, 10));

            var productorSinCliente = CrearUsuario(Roles.Productor, null);
            Assert.True(AlcanceClienteAsesor.EsUsuarioAcotado(productorSinCliente));
            Assert.Null(AlcanceClienteAsesor.ObtenerIdCliente(productorSinCliente));
            Assert.True(AlcanceClienteAsesor.SinClienteAsignado(productorSinCliente));
            Assert.False(AlcanceClienteAsesor.PuedeEscribir(productorSinCliente));
            Assert.False(AlcanceClienteAsesor.PuedeVerCliente(productorSinCliente, 10));
            Assert.False(AlcanceClienteAsesor.PuedeVerCliente(productorSinCliente, null));

            var lectura = CrearUsuario(Roles.Lectura, 10);
            Assert.Equal(10, AlcanceClienteAsesor.ObtenerIdCliente(lectura));
            Assert.False(AlcanceClienteAsesor.SinClienteAsignado(lectura));
            Assert.False(AlcanceClienteAsesor.PuedeEscribir(lectura));
            Assert.True(AlcanceClienteAsesor.PuedeVerCliente(lectura, 10));
            Assert.False(AlcanceClienteAsesor.PuedeVerCliente(lectura, 11));
            Assert.False(AlcanceClienteAsesor.PuedeVerCliente(lectura, null));
        }

        [Fact]
        public void PermisosRol_RolesAusentesOIndefinidos_FallanCerrado()
        {
            Assert.False(PermisosRol.PuedeOperar(null));
            Assert.False(PermisosRol.PuedeOperar((Roles)99));
            Assert.False(PermisosRol.PuedeExportarContable(null));
            Assert.False(PermisosRol.PuedeExportarContable((Roles)99));
            Assert.False(PermisosRol.PuedeAdministrar(null));
            Assert.False(PermisosRol.PuedeAdministrar((Roles)99));
            Assert.False(PermisosRol.EsSoloLectura(null));
            Assert.False(PermisosRol.EsSoloLectura((Roles)99));
        }

        [Fact]
        public void Fallos_DevuelvenCodigoYMensajeEsperados()
        {
            var escritura = AlcanceClienteAsesor.FalloEscritura();
            Assert.False(escritura.Success);
            Assert.Equal("FORBIDDEN", escritura.ErrorCode);
            Assert.Equal(AlcanceClienteAsesor.MensajeSinPermisoEscritura, escritura.ErrorMessage);

            var escrituraGenerica = AlcanceClienteAsesor.FalloEscritura<Campo>();
            Assert.False(escrituraGenerica.Success);
            Assert.Equal("FORBIDDEN", escrituraGenerica.ErrorCode);

            var noEncontrado = AlcanceClienteAsesor.FalloNoEncontrado();
            Assert.False(noEncontrado.Success);
            Assert.Equal("NOT_FOUND", noEncontrado.ErrorCode);
            Assert.Equal(AlcanceClienteAsesor.MensajeNoEncontrado, noEncontrado.ErrorMessage);

            var noEncontradoGenerico = AlcanceClienteAsesor.FalloNoEncontrado<Campo>();
            Assert.False(noEncontradoGenerico.Success);
            Assert.Equal("NOT_FOUND", noEncontradoGenerico.ErrorCode);
        }

        private async Task SembrarAsync()
        {
            await AddTestDataAsync(new ClienteAsesor { Id = 10, IdLicencia = 1, Nombre = "Cliente A", Activo = true });
            await AddTestDataAsync(new ClienteAsesor { Id = 11, IdLicencia = 1, Nombre = "Cliente B", Activo = true });

            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo A", IdClienteAsesor = 10 });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 1, Nombre = "Campo B", IdClienteAsesor = 11 });
            await AddTestDataAsync(new Campo { Id = 3, IdLicencia = 1, Nombre = "Campo sin cliente", IdClienteAsesor = null });

            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = 1, Nombre = "Exclusiva A", FechaInicio = TimeHelper.GetArgentinaTime() });
            await AddTestDataAsync(new Campania { Id = 2, IdLicencia = 1, Nombre = "Compartida", FechaInicio = TimeHelper.GetArgentinaTime() });
            await AddTestDataAsync(new Campania { Id = 3, IdLicencia = 1, Nombre = "Sin lotes", FechaInicio = TimeHelper.GetArgentinaTime() });

            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 1, IdCampo = 1, IdCampania = 1, Nombre = "L1" });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = 1, IdCampo = 1, IdCampania = 2, Nombre = "L2" });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = 1, IdCampo = 2, IdCampania = 2, Nombre = "L3" });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = 1, IdCampo = 3, IdCampania = 2, Nombre = "L4" });

            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = 1, IdCampania = 1, NombreCampania = "Exclusiva A",
                FechaInicio = TimeHelper.GetArgentinaTime(), FechaFin = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2, IdLicencia = 1, IdCampania = 2, NombreCampania = "Compartida",
                FechaInicio = TimeHelper.GetArgentinaTime(), FechaFin = TimeHelper.GetArgentinaTime()
            });
        }

        [Fact]
        public async Task Filtros_AcotadoAplicaClienteYAcotadoSinClienteFallaCerradoYNoAcotadoNoFiltra()
        {
            await SembrarAsync();
            var admin = CrearUsuario(Roles.Administrador, null);
            var productorA = CrearUsuario(Roles.Productor, 10);
            var sinCliente = CrearUsuario(Roles.Lectura, null);

            Assert.Equal(3, await AlcanceClienteAsesor.FiltrarCampos(DbContext.Set<Campo>().AsNoTracking(), admin).CountAsync());
            var camposA = await AlcanceClienteAsesor.FiltrarCampos(DbContext.Set<Campo>().AsNoTracking(), productorA).ToListAsync();
            Assert.Equal(new[] { 1 }, camposA.Select(c => c.Id).ToArray());
            Assert.Empty(await AlcanceClienteAsesor.FiltrarCampos(DbContext.Set<Campo>().AsNoTracking(), sinCliente).ToListAsync());

            var lotesA = await AlcanceClienteAsesor.FiltrarLotes(DbContext.Set<Lote>().AsNoTracking(), productorA).ToListAsync();
            Assert.Equal(new[] { 1, 2 }, lotesA.Select(l => l.Id).OrderBy(x => x).ToArray());
            Assert.Empty(await AlcanceClienteAsesor.FiltrarLotes(DbContext.Set<Lote>().AsNoTracking(), sinCliente).ToListAsync());
            Assert.Equal(4, await AlcanceClienteAsesor.FiltrarLotes(DbContext.Set<Lote>().AsNoTracking(), admin).CountAsync());

            var campaniasA = await AlcanceClienteAsesor
                .FiltrarCampanias(DbContext.Set<Campania>().AsNoTracking(), productorA)
                .ToListAsync();
            Assert.Equal(new[] { 1, 2 }, campaniasA.Select(c => c.Id).OrderBy(x => x).ToArray());
            Assert.Empty(await AlcanceClienteAsesor
                .FiltrarCampanias(DbContext.Set<Campania>().AsNoTracking(), sinCliente)
                .ToListAsync());
            Assert.Equal(3, await AlcanceClienteAsesor
                .FiltrarCampanias(DbContext.Set<Campania>().AsNoTracking(), admin)
                .CountAsync());

            var reportesA = await AlcanceClienteAsesor
                .FiltrarReportesCierre(DbContext.Set<ReporteCierreCampania>().AsNoTracking(), productorA)
                .ToListAsync();
            Assert.Equal(new[] { 1, 2 }, reportesA.Select(r => r.IdCampania).OrderBy(x => x).ToArray());
            var reportesAdmin = await AlcanceClienteAsesor
                .FiltrarReportesCierre(DbContext.Set<ReporteCierreCampania>().AsNoTracking(), admin)
                .CountAsync();
            Assert.Equal(2, reportesAdmin);
            Assert.Empty(await AlcanceClienteAsesor
                .FiltrarReportesCierre(DbContext.Set<ReporteCierreCampania>().AsNoTracking(), sinCliente)
                .ToListAsync());

            var clientesA = await AlcanceClienteAsesor
                .FiltrarClientes(DbContext.Set<ClienteAsesor>().AsNoTracking(), productorA)
                .ToListAsync();
            Assert.Equal(new[] { 10 }, clientesA.Select(c => c.Id).ToArray());
            Assert.Empty(await AlcanceClienteAsesor
                .FiltrarClientes(DbContext.Set<ClienteAsesor>().AsNoTracking(), sinCliente)
                .ToListAsync());
            Assert.Equal(2, await AlcanceClienteAsesor
                .FiltrarClientes(DbContext.Set<ClienteAsesor>().AsNoTracking(), admin)
                .CountAsync());
        }

        [Fact]
        public async Task FiltrarReportesCierre_ClienteBYSinLotes_QuedanAcotadosAlCliente()
        {
            await SembrarAsync();
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 3, IdLicencia = 1, IdCampania = 3, NombreCampania = "Sin lotes",
                FechaInicio = TimeHelper.GetArgentinaTime(), FechaFin = TimeHelper.GetArgentinaTime()
            });

            var productorB = CrearUsuario(Roles.Productor, 11);
            var reportesB = await AlcanceClienteAsesor
                .FiltrarReportesCierre(DbContext.Set<ReporteCierreCampania>().AsNoTracking(), productorB)
                .ToListAsync();
            var reporteB = Assert.Single(reportesB);
            Assert.Equal(2, reporteB.IdCampania);

            var productorA = CrearUsuario(Roles.Productor, 10);
            var reportesA = await AlcanceClienteAsesor
                .FiltrarReportesCierre(DbContext.Set<ReporteCierreCampania>().AsNoTracking(), productorA)
                .ToListAsync();
            Assert.Equal(new[] { 1, 2 }, reportesA.Select(r => r.IdCampania).OrderBy(x => x).ToArray());
        }

        [Fact]
        public async Task CampaniaEsExclusivaDeCliente_ValidaTodosLosLotesYCampaniaConLotes()
        {
            await SembrarAsync();
            var campanias = DbContext.Set<Campania>().AsNoTracking();

            Assert.True(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 1, 10));
            Assert.False(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 1, 11));
            Assert.False(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 2, 10));
            Assert.False(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 2, 11));
            Assert.False(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 3, 10));
            Assert.False(await AlcanceClienteAsesor.CampaniaEsExclusivaDeClienteAsync(campanias, 999, 10));
        }
    }
}
