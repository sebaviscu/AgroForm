using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2AlcanceClienteAsesorTests : ServiceTestBase
    {
        private const int Licencia = 1;
        private const int ClienteA = 10;
        private const int ClienteB = 11;

        private static IUserContext CrearUsuario(
            Roles rol,
            int? idClienteAsesor = null,
            int idLicencia = Licencia,
            int idCampaña = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = idCampaña,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario-prueba",
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampaña);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario-prueba");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private static IConfiguration ConfigPortal()
            => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.test",
                    ["PortalPublico:ExpiracionDias"] = "30"
                })
                .Build();

        private CampoService CrearCampoService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campo>>.Instance,
                user,
                new Mock<IPlanLicenciaService>().Object);

        private LoteService CrearLoteService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<LoteService>.Instance,
                user,
                new Mock<IPlanLicenciaService>().Object);

        private CampaniaService CrearCampaniaService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                user,
                TenantAccessor,
                new Mock<IPlanLicenciaService>().Object);

        private ClienteAsesorService CrearClienteService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ClienteAsesor>>.Instance,
                user);

        private PortalPublicoService CrearPortalService(IUserContext user)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                user,
                TenantAccessor,
                ConfigPortal(),
                PdfServiceMock.Object);

        private CierreCampaniaService CrearCierreService(IUserContext user, IPlanLicenciaService? plan = null)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                user,
                PdfServiceMock.Object,
                plan ?? new Mock<IPlanLicenciaService>().Object);

        private UsuarioService CrearUsuarioService(
            IUserContext user,
            ISesionInvalidacionService? invalidacion = null)
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCreacionUsuarioAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return new UsuarioService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Usuario>>.Instance,
                user,
                TenantAccessor,
                plan.Object,
                invalidacion);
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
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                EsPlanGratuito = true
            });

            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteA,
                IdLicencia = Licencia,
                Nombre = "Cliente A",
                Activo = true
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteB,
                IdLicencia = Licencia,
                Nombre = "Cliente B",
                Activo = true
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = 12,
                IdLicencia = 2,
                Nombre = "Cliente Otra Licencia",
                Activo = true
            });

            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = Licencia,
                Nombre = "Campo A",
                IdClienteAsesor = ClienteA
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                IdLicencia = Licencia,
                Nombre = "Campo B",
                IdClienteAsesor = ClienteB
            });
            await AddTestDataAsync(new Campo
            {
                Id = 3,
                IdLicencia = 2,
                Nombre = "Campo Otra Licencia",
                IdClienteAsesor = 12
            });

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = Licencia,
                Nombre = "Campaña compartida",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                IdLicencia = Licencia,
                Nombre = "Campaña exclusiva A",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                IdLicencia = 2,
                Nombre = "Campaña otra licencia",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora.AddMonths(-1)
            });

            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampo = 1,
                IdCampania = 1,
                Nombre = "Lote A compartida",
                SuperficieHectareas = 10m
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                IdLicencia = Licencia,
                IdCampo = 2,
                IdCampania = 1,
                Nombre = "Lote B compartida",
                SuperficieHectareas = 20m
            });
            await AddTestDataAsync(new Lote
            {
                Id = 3,
                IdLicencia = Licencia,
                IdCampo = 1,
                IdCampania = 2,
                Nombre = "Lote A exclusiva",
                SuperficieHectareas = 15m
            });
            await AddTestDataAsync(new Lote
            {
                Id = 4,
                IdLicencia = 2,
                IdCampo = 3,
                IdCampania = 3,
                Nombre = "Lote otra licencia",
                SuperficieHectareas = 5m
            });

            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Fecha = DateOnly.FromDateTime(ahora),
                CostoARS = 1000m,
                CostoUSD = 1m,
                IdMoneda = 1
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2,
                IdLicencia = Licencia,
                IdCampania = 2,
                TipoGasto = TipoGastoEnum.Otros,
                Fecha = DateOnly.FromDateTime(ahora),
                CostoARS = 2000m,
                CostoUSD = 2m,
                IdMoneda = 1
            });

            await AddTestDataAsync(new CompraProducto
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 1,
                Fecha = DateOnly.FromDateTime(ahora),
                TotalARS = 500m,
                TotalUSD = 1m,
                IdMoneda = 1,
                IdDeposito = 1
            });

            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 1,
                IdLicencia = Licencia,
                IdCampania = 1,
                NombreCampania = "Campaña compartida",
                FechaInicio = ahora.AddMonths(-1),
                FechaFin = ahora,
                FechaCreacion = ahora,
                CostoSiembrasArs = 100m,
                IngresoRealARS = 500m
            });
            await AddTestDataAsync(new ReporteCierreCampania
            {
                Id = 2,
                IdLicencia = Licencia,
                IdCampania = 2,
                NombreCampania = "Campaña exclusiva A",
                FechaInicio = ahora.AddMonths(-1),
                FechaFin = ahora,
                FechaCreacion = ahora,
                CostoSiembrasArs = 300m,
                IngresoRealARS = 900m
            });

            await AddTestDataAsync(new Usuario
            {
                Id = 5,
                IdLicencia = Licencia,
                Nombre = "Productor A",
                Email = "productor_a@test.com",
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteA,
                Activo = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 6,
                IdLicencia = Licencia,
                Nombre = "Operador",
                Email = "operador@test.com",
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Operador,
                Activo = true
            });
        }

        [Fact]
        public async Task ProductorA_SoloVeSuCampoEnListadosYNoPuedeLeerNiEscribirElAjeno()
        {
            await SembrarAsync();
            var userA = CrearUsuario(Roles.Productor, ClienteA);
            var service = CrearCampoService(userA);

            var lista = await service.GetAllAsync();
            Assert.True(lista.Success);
            Assert.Single(lista.Data!);
            Assert.Equal(1, lista.Data![0].Id);

            var propio = await service.GetByIdAsync(1);
            Assert.True(propio.Success);

            var ajeno = await service.GetByIdAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var crear = await service.CreateAsync(new Campo { Nombre = "Nuevo", IdLicencia = Licencia });
            Assert.False(crear.Success);
            Assert.Equal("FORBIDDEN", crear.ErrorCode);

            var borrar = await service.DeleteAsync(1);
            Assert.False(borrar.Success);
            Assert.Equal("FORBIDDEN", borrar.ErrorCode);

            var admin = CrearCampoService(CrearUsuario(Roles.Administrador));
            var todos = await admin.GetAllAsync();
            Assert.True(todos.Success);
            Assert.Equal(2, todos.Data!.Count(c => c.IdLicencia == Licencia));
        }

        [Fact]
        public async Task ProductorSinClienteAsignado_FallaCerradoEnCampoYLote()
        {
            await SembrarAsync();
            var user = CrearUsuario(Roles.Lectura, idClienteAsesor: null);

            var campos = await CrearCampoService(user).GetAllAsync();
            var lotes = await CrearLoteService(user).GetAllAsync();

            Assert.True(campos.Success);
            Assert.Empty(campos.Data!);
            Assert.True(lotes.Success);
            Assert.Empty(lotes.Data!);
        }

        [Fact]
        public async Task ProductorA_SoloVeLotesDeSuCampoYNoElLoteAjeno()
        {
            await SembrarAsync();
            var service = CrearLoteService(CrearUsuario(Roles.Productor, ClienteA));

            var lista = await service.GetAllAsync();
            Assert.True(lista.Success);
            Assert.Equal(new[] { 1, 3 }, lista.Data!.Select(l => l.Id).OrderBy(id => id).ToArray());

            var ajeno = await service.GetByIdAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var porCampoAjeno = await service.GetByIdCampoAsync(2);
            Assert.True(porCampoAjeno.Success);
            Assert.Empty(porCampoAjeno.Data!);
        }

        [Fact]
        public async Task ProductorA_VeCampaniasConSusLotesPeroNoLotesDeOtroClienteNiOtraLicencia()
        {
            await SembrarAsync();
            var service = CrearCampaniaService(CrearUsuario(Roles.Productor, ClienteA));

            var lista = await service.GetAllAsync();
            Assert.True(lista.Success);
            Assert.Equal(new[] { 1, 2 }, lista.Data!.Select(c => c.Id).OrderBy(id => id).ToArray());

            var compartida = await service.GetByIdAsync(1);
            Assert.True(compartida.Success);
            Assert.Single(compartida.Data!.Lotes);
            Assert.Equal(1, compartida.Data.Lotes.Single().Id);

            var ajena = await service.GetByIdAsync(3);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var escribir = await service.UpdateAsync(new Campania { Id = 1, Nombre = "x" });
            Assert.False(escribir.Success);
            Assert.Equal("FORBIDDEN", escribir.ErrorCode);
        }

        [Fact]
        public async Task ProductorA_SoloVeSuClienteYLosCamposDisponiblesDeSuCartera()
        {
            await SembrarAsync();
            var service = CrearClienteService(CrearUsuario(Roles.Productor, ClienteA));

            var lista = await service.ListarAsync();
            Assert.True(lista.Success);
            Assert.Single(lista.Data!);
            Assert.Equal(ClienteA, lista.Data![0].Id);

            var ajeno = await service.ObtenerAsync(ClienteB);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var campos = await service.ObtenerCamposDisponiblesAsync();
            Assert.True(campos.Success);
            Assert.Equal(new[] { 1 }, campos.Data!.Select(c => c.Id).ToArray());

            var crear = await service.CreateAsync(new ClienteAsesor { Nombre = "Nuevo" });
            Assert.False(crear.Success);
            Assert.Equal("FORBIDDEN", crear.ErrorCode);
        }

        [Fact]
        public async Task PortalProductorA_CampaniaCompartidaOcultaDatosDeOtroClienteYElPdfSeRechaza()
        {
            await SembrarAsync();
            var service = CrearPortalService(CrearUsuario(Roles.Productor, ClienteA));

            var campanias = await service.ListarCampaniasProductorAsync();
            Assert.True(campanias.Success);
            Assert.Equal(new[] { 1, 2 }, campanias.Data!.Select(c => c.Id).OrderBy(id => id).ToArray());

            var compartida = await service.ObtenerMiPortalAsync(1);
            Assert.True(compartida.Success, compartida.ErrorMessage);
            Assert.Single(compartida.Data!.Lotes);
            Assert.Equal(1, compartida.Data.Lotes.Single().Id);
            Assert.False(compartida.Data.GastosDisponibles);
            Assert.Equal(0m, compartida.Data.GastosTotalesARS);
            Assert.Equal(0, compartida.Data.Compras.Cantidad);
            Assert.False(compartida.Data.Cierre.TieneReporte);
            Assert.True(compartida.Data.EsPortalAutenticado);

            var exclusiva = await service.ObtenerMiPortalAsync(2);
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.True(exclusiva.Data!.GastosDisponibles);
            Assert.Equal(2000m, exclusiva.Data.GastosTotalesARS);
            Assert.True(exclusiva.Data.Cierre.TieneReporte);

            var campoAjeno = await service.ObtenerMiPortalAsync(1, 2);
            Assert.False(campoAjeno.Success);
            Assert.Equal("NOT_FOUND", campoAjeno.ErrorCode);

            var otraLicencia = await service.ObtenerMiPortalAsync(3);
            Assert.False(otraLicencia.Success);
            Assert.Equal("NOT_FOUND", otraLicencia.ErrorCode);

            var pdfCompartida = await service.ObtenerPdfMiPortalAsync(1);
            Assert.False(pdfCompartida.Success);
            Assert.Equal("NOT_FOUND", pdfCompartida.ErrorCode);

            var pdfExclusiva = await service.ObtenerPdfMiPortalAsync(2);
            Assert.True(pdfExclusiva.Success, pdfExclusiva.ErrorMessage);
            Assert.NotNull(pdfExclusiva.Data);
        }

        [Fact]
        public async Task PortalProductor_AdministradorOSinClienteNoAccedeAlPortalAcotado()
        {
            await SembrarAsync();

            var admin = CrearPortalService(CrearUsuario(Roles.Administrador));
            Assert.False((await admin.ObtenerMiPortalAsync(1)).Success);

            var sinCliente = CrearPortalService(CrearUsuario(Roles.Productor, null));
            Assert.False((await sinCliente.ObtenerMiPortalAsync(1)).Success);
            var lista = await sinCliente.ListarCampaniasProductorAsync();
            Assert.True(lista.Success);
            Assert.Empty(lista.Data!);
        }

        [Fact]
        public async Task CierreCampania_ProductorA_SoloAccedeACampaniaExclusivaYNoPuedeGenerarNiEditar()
        {
            await SembrarAsync();
            var user = CrearUsuario(Roles.Productor, ClienteA);
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarPdfCierreCampaniaAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var service = CrearCierreService(user, plan.Object);

            var compartida = await service.GetByIdCampania(1);
            Assert.False(compartida.Success);
            Assert.Equal("NOT_FOUND", compartida.ErrorCode);

            var exclusiva = await service.GetByIdCampania(2);
            Assert.True(exclusiva.Success, exclusiva.ErrorMessage);
            Assert.Equal(2, exclusiva.Data!.IdCampania);

            var generar = await service.GenerarReporteCierreAsync(2);
            Assert.False(generar.Success);
            Assert.Equal("FORBIDDEN", generar.ErrorCode);

            var pdfCompartido = await service.GenerarPdfReporteAsync(1);
            Assert.False(pdfCompartido.Success);
            Assert.Equal("NOT_FOUND", pdfCompartido.ErrorCode);

            var pdfExclusivo = await service.GenerarPdfReporteAsync(2);
            Assert.True(pdfExclusivo.Success, pdfExclusivo.ErrorMessage);
        }

        [Fact]
        public async Task UsuarioService_AsignarCliente_ValidaAdministradorRolClienteActivoYPertenencia()
        {
            await SembrarAsync();
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var adminService = CrearUsuarioService(CrearUsuario(Roles.Administrador), invalidacion.Object);

            var asignado = await adminService.AsignarClienteAsesorAsync(5, ClienteB);
            Assert.True(asignado.Success, asignado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(ClienteB, (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(5), Times.Once);

            var clienteAjeno = await adminService.AsignarClienteAsesorAsync(5, 12);
            Assert.False(clienteAjeno.Success);
            Assert.Equal("NOT_FOUND", clienteAjeno.ErrorCode);

            var rolNoAcotado = await adminService.AsignarClienteAsesorAsync(6, ClienteA);
            Assert.False(rolNoAcotado.Success);
            Assert.Equal("VALIDATION_ERROR", rolNoAcotado.ErrorCode);

            var sinCliente = await adminService.AsignarClienteAsesorAsync(5, null);
            Assert.False(sinCliente.Success);
            Assert.Equal("VALIDATION_ERROR", sinCliente.ErrorCode);

            var productorService = CrearUsuarioService(CrearUsuario(Roles.Productor, ClienteA));
            var prohibido = await productorService.AsignarClienteAsesorAsync(5, ClienteB);
            Assert.False(prohibido.Success);
            Assert.Equal("FORBIDDEN", prohibido.ErrorCode);

            var operadorService = CrearUsuarioService(CrearUsuario(Roles.Operador));
            var prohibidoOperador = await operadorService.AsignarClienteAsesorAsync(5, ClienteB);
            Assert.False(prohibidoOperador.Success);
            Assert.Equal("FORBIDDEN", prohibidoOperador.ErrorCode);
        }
    }
}
