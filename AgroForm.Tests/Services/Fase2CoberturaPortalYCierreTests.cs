using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de ramas acotadas por ClienteAsesor en PortalPublicoService
    /// y CierreCampaniaService (escrituras denegadas, PDFs, errores y accesos).
    /// </summary>
    public class Fase2CoberturaPortalYCierreTests : Fase2TestBase
    {
        private const int Licencia = 1;
        private const int ClienteA = 10;
        private const int ClienteB = 11;

        private sealed class UnitOfWorkFalla : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Type _tipoFalla;

            public UnitOfWorkFalla(IUnitOfWork inner, Type tipoFalla)
            {
                _inner = inner;
                _tipoFalla = tipoFalla;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == _tipoFalla)
                    throw new InvalidOperationException("falla simulada");
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private static IUserContext CrearUsuario(Roles rol, int? idClienteAsesor, int? idLicencia = Licencia)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private PortalPublicoService CrearPortal(IUserContext user, IUnitOfWork? uow = null)
            => new(
                uow ?? Uow,
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                user,
                TenantAccessor,
                CrearConfig(("App:PublicBaseUrl", "https://app.test")),
                PdfServiceMock.Object);

        private CierreCampaniaService CrearCierre(IUserContext user, IPlanLicenciaService? plan = null)
            => new(
                Uow,
                NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                user,
                PdfServiceMock.Object,
                plan ?? PlanOk());

        private static IPlanLicenciaService PlanOk()
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarPdfCierreCampaniaAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return plan.Object;
        }

        private async Task SembrarAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = Licencia,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = true
            });
            await AddTestDataAsync(new ClienteAsesor { Id = ClienteA, IdLicencia = Licencia, Nombre = "Cliente A", Activo = true });
            await AddTestDataAsync(new ClienteAsesor { Id = ClienteB, IdLicencia = Licencia, Nombre = "Cliente B", Activo = true });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = Licencia, Nombre = "Campo A", IdClienteAsesor = ClienteA });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = Licencia, Nombre = "Campo B", IdClienteAsesor = ClienteB });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = Licencia, Nombre = "Compartida", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 2, IdLicencia = Licencia, Nombre = "Exclusiva A", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Campania { Id = 3, IdLicencia = Licencia, Nombre = "Sin lotes", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = Licencia, IdCampo = 1, IdCampania = 1, Nombre = "L1", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = Licencia, IdCampo = 2, IdCampania = 1, Nombre = "L2", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = Licencia, IdCampo = 1, IdCampania = 2, Nombre = "L3", SuperficieHectareas = 5m });
            await AddTestDataAsync(new Lote { Id = 4, IdLicencia = Licencia, IdCampo = 2, IdCampania = 1, Nombre = "L4", SuperficieHectareas = 5m });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1, IdLicencia = Licencia, IdCampania = 2, NombreCampania = "Exclusiva A",
                FechaInicio = ahora, FechaFin = ahora, FechaCreacion = ahora
            });
        }

        // ============================================================
        // PortalPublicoService
        // ============================================================

        [Fact]
        public async Task Portal_UsuarioAcotado_NoPuedeCrearListarNiRevocar()
        {
            await SembrarAsync();
            var service = CrearPortal(CrearUsuario(Roles.Productor, ClienteA));

            var crear = await service.CrearAsync(2, null, null);
            Assert.False(crear.Success);
            Assert.Equal("FORBIDDEN", crear.ErrorCode);

            var listar = await service.ListarAsync();
            Assert.False(listar.Success);
            Assert.Equal("FORBIDDEN", listar.ErrorCode);

            var revocar = await service.RevocarAsync(1);
            Assert.False(revocar.Success);
            Assert.Equal("FORBIDDEN", revocar.ErrorCode);
        }

        [Fact]
        public async Task Portal_ListarCampaniasYMiPortal_AcotadoYNoAcotadoConCampoValido()
        {
            await SembrarAsync();
            var service = CrearPortal(CrearUsuario(Roles.Productor, ClienteA));

            // No acotado (Administrador): lista vacia por contrato.
            var admin = CrearPortal(CrearUsuario(Roles.Administrador, null));
            var listaAdmin = await admin.ListarCampaniasProductorAsync();
            Assert.True(listaAdmin.Success);
            Assert.Empty(listaAdmin.Data!);

            // Productor con campo valido de su cliente dentro de la campania exclusiva.
            var portal = await service.ObtenerMiPortalAsync(2, idCampo: 1);
            Assert.True(portal.Success, portal.ErrorMessage);
            Assert.Equal("Campo A", portal.Data!.NombreCampo);
            Assert.True(portal.Data.EsPortalAutenticado);
            Assert.Single(portal.Data.Lotes);

            // Campania inexistente o sin lotes del cliente -> NOT_FOUND.
            var inexistente = await service.ObtenerMiPortalAsync(999);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            var sinLotes = await service.ObtenerMiPortalAsync(3);
            Assert.Equal("NOT_FOUND", sinLotes.ErrorCode);

            // Sin licencia o sin cliente -> NOT_FOUND.
            var sinLicencia = CrearPortal(CrearUsuario(Roles.Productor, ClienteA, idLicencia: null));
            Assert.Equal("NOT_FOUND", (await sinLicencia.ObtenerMiPortalAsync(2)).ErrorCode);
            var sinCliente = CrearPortal(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.ObtenerMiPortalAsync(2)).ErrorCode);
        }

        [Fact]
        public async Task Portal_ErroresDeBase_ListarMiPortalYPdfDevuelvenDatabaseError()
        {
            await SembrarAsync();
            var productor = CrearUsuario(Roles.Productor, ClienteA);

            var uowFallaCampania = new UnitOfWorkFalla(Uow, typeof(Campania));
            var servicioListar = CrearPortal(productor, uowFallaCampania);
            var listar = await servicioListar.ListarCampaniasProductorAsync();
            Assert.False(listar.Success);
            Assert.Equal("DATABASE_ERROR", listar.ErrorCode);

            var miPortal = await servicioListar.ObtenerMiPortalAsync(2);
            Assert.Equal("DATABASE_ERROR", miPortal.ErrorCode);

            var uowFallaReporte = new UnitOfWorkFalla(Uow, typeof(ReporteCierreCampania));
            var servicioPdf = CrearPortal(productor, uowFallaReporte);
            var pdf = await servicioPdf.ObtenerPdfMiPortalAsync(2);
            Assert.Equal("DATABASE_ERROR", pdf.ErrorCode);
        }

        [Fact]
        public async Task Portal_ObtenerPdfMiPortal_ValidaAcotadoCampaniaLotesClienteYReporte()
        {
            await SembrarAsync();
            var productor = CrearPortal(CrearUsuario(Roles.Productor, ClienteA));

            // No acotado / sin licencia / sin cliente.
            Assert.Equal("NOT_FOUND", (await CrearPortal(CrearUsuario(Roles.Administrador, null)).ObtenerPdfMiPortalAsync(2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await CrearPortal(CrearUsuario(Roles.Productor, ClienteA, idLicencia: null)).ObtenerPdfMiPortalAsync(2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await CrearPortal(CrearUsuario(Roles.Productor, null)).ObtenerPdfMiPortalAsync(2)).ErrorCode);

            // Campania inexistente / sin lotes / compartida con otro cliente.
            Assert.Equal("NOT_FOUND", (await productor.ObtenerPdfMiPortalAsync(999)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productor.ObtenerPdfMiPortalAsync(3)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productor.ObtenerPdfMiPortalAsync(1)).ErrorCode);

            // Campania exclusiva sin reporte.
            await AddTestDataAsync(new Campania { Id = 4, IdLicencia = Licencia, Nombre = "Exclusiva sin reporte", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = TimeHelper.GetArgentinaTime() });
            await AddTestDataAsync(new Lote { Id = 5, IdLicencia = Licencia, IdCampo = 1, IdCampania = 4, Nombre = "L5", SuperficieHectareas = 3m });
            DbContext.ChangeTracker.Clear();
            Assert.Equal("NOT_FOUND", (await productor.ObtenerPdfMiPortalAsync(4)).ErrorCode);

            // Campania exclusiva con reporte: genera PDF.
            var pdf = await productor.ObtenerPdfMiPortalAsync(2);
            Assert.True(pdf.Success, pdf.ErrorMessage);
            Assert.NotEmpty(pdf.Data!);
        }

        // ============================================================
        // CierreCampaniaService
        // ============================================================

        [Fact]
        public async Task Cierre_UsuarioAcotado_NoPuedeCrearEditarNiBorrar()
        {
            await SembrarAsync();
            var service = CrearCierre(CrearUsuario(Roles.Productor, ClienteA));

            var crear = await service.CreateAsync(new ReporteCierreCampania
            {
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "x"
            });
            Assert.False(crear.Success);
            Assert.Equal("FORBIDDEN", crear.ErrorCode);

            var editar = await service.UpdateAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "editado"
            });
            Assert.False(editar.Success);
            Assert.Equal("FORBIDDEN", editar.ErrorCode);

            var borrar = await service.DeleteAsync(1);
            Assert.False(borrar.Success);
            Assert.Equal("FORBIDDEN", borrar.ErrorCode);
        }

        [Fact]
        public async Task Cierre_GenerarPdfReporte_AcotadoValidaReporteLicenciaYExclusividad()
        {
            await SembrarAsync();
            var productor = CrearCierre(CrearUsuario(Roles.Productor, ClienteA));

            var nulo = await productor.GenerarPdfReporteAsync((ReporteCierreCampania)null!);
            Assert.Equal("NOT_FOUND", nulo.ErrorCode);

            var otraLicencia = await productor.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 50,
                IdLicencia = 2,
                IdCampania = 2,
                NombreCampania = "ajena"
            });
            Assert.Equal("NOT_FOUND", otraLicencia.ErrorCode);

            var compartida = await productor.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 51,
                IdLicencia = Licencia,
                IdCampania = 1,
                NombreCampania = "Compartida",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime()
            });
            Assert.Equal("NOT_FOUND", compartida.ErrorCode);

            var sinCampania = await productor.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 52,
                IdLicencia = Licencia,
                IdCampania = 999,
                NombreCampania = "Inexistente",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime()
            });
            Assert.Equal("NOT_FOUND", sinCampania.ErrorCode);

            var exclusiva = await productor.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "Exclusiva A",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFin = TimeHelper.GetArgentinaTime(),
                ResumenPorCultivoJson = "[]",
                ResumenPorCampoJson = "[]",
                ResumenPorLoteJson = "[]",
                ResumenAcopioJson = "[]"
            });
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.NotEmpty(exclusiva.Data!);

            // Sin cliente o sin licencia -> NOT_FOUND.
            var sinCliente = CrearCierre(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 55,
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "Exclusiva"
            })).ErrorCode);

            var sinLicencia = CrearCierre(CrearUsuario(Roles.Productor, ClienteA, idLicencia: null));
            Assert.Equal("NOT_FOUND", (await sinLicencia.GenerarPdfReporteAsync(new ReporteCierreCampania
            {
                Id = 56,
                IdLicencia = null,
                IdCampania = 2,
                NombreCampania = "Exclusiva"
            })).ErrorCode);
        }

        [Fact]
        public async Task Cierre_GenerarPdfPorId_AcotadoReporteInexistenteYDatosDeOtraLicencia()
        {
            await SembrarAsync();
            var productor = CrearCierre(CrearUsuario(Roles.Productor, ClienteA));

            var inexistente = await productor.GenerarPdfReporteAsync(999);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var exclusivo = await productor.GenerarPdfReporteAsync(1);
            Assert.True(exclusivo.Success, exclusivo.ErrorMessage);

            var compartida = await CrearCierre(CrearUsuario(Roles.Productor, ClienteB))
                .GenerarPdfReporteAsync(1);
            Assert.Equal("NOT_FOUND", compartida.ErrorCode);

            var sinCliente = await CrearCierre(CrearUsuario(Roles.Productor, null))
                .GenerarPdfReporteAsync(1);
            Assert.Equal("NOT_FOUND", sinCliente.ErrorCode);
        }

        [Fact]
        public async Task Cierre_GetByIdCampania_AcotadoYNoAcotado()
        {
            await SembrarAsync();
            var productor = CrearCierre(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productor.GetByIdCampania(1)).ErrorCode);
            var exclusiva = await productor.GetByIdCampania(2);
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);

            var admin = CrearCierre(CrearUsuario(Roles.Administrador, null));
            Assert.True((await admin.GetByIdCampania(2)).Success);
            Assert.Equal("NOT_FOUND", (await admin.GetByIdCampania(1)).ErrorCode);
        }
    }
}
