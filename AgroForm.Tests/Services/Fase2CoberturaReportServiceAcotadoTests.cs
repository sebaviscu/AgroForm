using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de los filtros por ClienteAsesor agregados a ReportService
    /// (comparativas, campo integral, rendimiento de cosecha y aplicaciones).
    /// </summary>
    public class Fase2CoberturaReportServiceAcotadoTests : Fase2TestBase
    {
        private const int Licencia = 1;
        private const int ClienteA = 10;
        private const int ClienteB = 11;

        private static IUserContext CrearUsuario(Roles rol, int? idClienteAsesor, int? idLicencia = Licencia, int? idCampaña = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = idCampaña,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario",
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampaña);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private ReportService CrearReporte(IUserContext user)
            => new(
                Uow,
                NullLogger<ReportService>.Instance,
                user,
                GetService<IOpenMeteoService>(),
                Mock.Of<ISateliteService>());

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
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1m });
            await AddTestDataAsync(new ClienteAsesor { Id = ClienteA, IdLicencia = Licencia, Nombre = "Cliente A", Activo = true });
            await AddTestDataAsync(new ClienteAsesor { Id = ClienteB, IdLicencia = Licencia, Nombre = "Cliente B", Activo = true });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = Licencia, Nombre = "Campo A", IdClienteAsesor = ClienteA });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = Licencia, Nombre = "Campo B", IdClienteAsesor = ClienteB });
            await AddTestDataAsync(new Campania { Id = 1, IdLicencia = Licencia, Nombre = "Campaña 1", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora.AddMonths(-2) });
            await AddTestDataAsync(new Campania { Id = 2, IdLicencia = Licencia, Nombre = "Campaña 2", EstadosCampania = EstadosCamapaña.EnCurso, FechaInicio = ahora.AddMonths(-1) });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = Licencia, IdCampo = 1, IdCampania = 1, Nombre = "Lote A", SuperficieHectareas = 10m });
            await AddTestDataAsync(new Lote { Id = 2, IdLicencia = Licencia, IdCampo = 2, IdCampania = 1, Nombre = "Lote B", SuperficieHectareas = 10m });
            await AddTestDataAsync(new Lote { Id = 3, IdLicencia = Licencia, IdCampo = 2, IdCampania = 2, Nombre = "Lote B2", SuperficieHectareas = 8m });
            await AddTestDataAsync(new Cultivo { Id = 1, IdLicencia = Licencia, Nombre = "Soja", Activo = true });
            await AddTestDataAsync(new TipoActividad { Id = 3, Nombre = "Pulverizacion", Icono = "spray", ColorIcono = "blue" });
            await AddTestDataAsync(new TipoActividad { Id = 4, Nombre = "Fertilizacion", Icono = "leaf", ColorIcono = "green" });
            await AddTestDataAsync(new TipoActividad { Id = 7, Nombre = "Cosecha", Icono = "harvest", ColorIcono = "yellow" });
            await AddTestDataAsync(new CicloCultivo { Id = 1, IdLicencia = Licencia, IdLote = 1, IdCultivo = 1, IdCampania = 1, FechaInicio = ahora.AddMonths(-2) });
            await AddTestDataAsync(new CicloCultivo { Id = 2, IdLicencia = Licencia, IdLote = 2, IdCultivo = 1, IdCampania = 1, FechaInicio = ahora.AddMonths(-2) });
            await AddTestDataAsync(new Cosecha
            {
                Id = 1, IdLicencia = Licencia, IdCampania = 1, IdLote = 1, IdCultivo = 1, IdCicloCultivo = 1,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-5),
                Rendimiento = 3m, SuperficieCosechada = 10m, CostoARS = 100m, CostoUSD = 1m
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 2, IdLicencia = Licencia, IdCampania = 1, IdLote = 2, IdCultivo = 1, IdCicloCultivo = 2,
                IdTipoActividad = 7, IdMoneda = 1, Fecha = ahora.AddDays(-4),
                Rendimiento = 5m, SuperficieCosechada = 10m, CostoARS = 200m, CostoUSD = 2m
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1, IdLicencia = Licencia, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1, IdTipoActividad = 3,
                IdMoneda = 1, Fecha = ahora.AddDays(-3), CostoARS = 50m, CostoUSD = 0.5m,
                Observacion = "Pulverizacion A"
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 2, IdLicencia = Licencia, IdCampania = 1, IdLote = 2, IdCicloCultivo = 2, IdTipoActividad = 3,
                IdMoneda = 1, Fecha = ahora.AddDays(-2), CostoARS = 70m, CostoUSD = 0.7m,
                Observacion = "Pulverizacion B"
            });
        }

        [Fact]
        public async Task ComparativaCampos_AcotadoSinClienteOConFiltrosAjenos_DevuelveNotFound()
        {
            await SembrarAsync();

            var sinCliente = CrearReporte(CrearUsuario(Roles.Productor, null));
            var rSinCliente = await sinCliente.GetComparativaCamposAsync();
            Assert.False(rSinCliente.Success);
            Assert.Equal("NOT_FOUND", rSinCliente.ErrorCode);

            var productorA = CrearReporte(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposAsync(idCampania: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposAsync(idCampo: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposAsync(idLote: 2)).ErrorCode);

            var rValido = await productorA.GetComparativaCamposAsync(idCampania: 1);
            Assert.True(rValido.Success, rValido.ErrorMessage);
            var fila = Assert.Single(rValido.Data!);
            Assert.Equal(1, fila.IdCampo);
            Assert.Equal(1, fila.IdLote);
            Assert.Equal("Campo A", fila.Campo);
        }

        [Fact]
        public async Task ComparativaIntegral_AcotadoValidaClienteCampaniaYCampoSecundario()
        {
            await SembrarAsync();
            var sinCliente = CrearReporte(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.GetComparativaCamposIntegralAsync(1, null)).ErrorCode);

            var productorA = CrearReporte(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposIntegralAsync(1, null, idCampania: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposIntegralAsync(2, null)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetComparativaCamposIntegralAsync(1, 2)).ErrorCode);

            var valida = await productorA.GetComparativaCamposIntegralAsync(1, null);
            Assert.True(valida.Success, valida.ErrorMessage);
            Assert.Equal(1, valida.Data!.CampoPrincipal.IdCampo);
            Assert.Null(valida.Data.CampoSecundario);
        }

        [Fact]
        public async Task CampoIntegral_AcotadoValidaClienteCampaniaYCampoAjeno()
        {
            await SembrarAsync();
            var sinCliente = CrearReporte(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.GetReporteCampoIntegralAsync(1)).ErrorCode);

            var productorA = CrearReporte(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productorA.GetReporteCampoIntegralAsync(1, idCampania: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetReporteCampoIntegralAsync(2)).ErrorCode);

            var valido = await productorA.GetReporteCampoIntegralAsync(1, idCampania: 1);
            Assert.True(valido.Success, valido.ErrorMessage);
            Assert.Equal("Campo A", valido.Data!.ResumenEjecutivo.Campo);
        }

        [Fact]
        public async Task RendimientoCosecha_AcotadoValidaAlcanceYFiltraPorCliente()
        {
            await SembrarAsync();
            var sinCliente = CrearReporte(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.GetRendimientoCosechaAsync()).ErrorCode);

            var productorA = CrearReporte(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productorA.GetRendimientoCosechaAsync(idCampania: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetRendimientoCosechaAsync(idCampo: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetRendimientoCosechaAsync(idLote: 2)).ErrorCode);

            var valido = await productorA.GetRendimientoCosechaAsync(idCampania: 1);
            Assert.True(valido.Success, valido.ErrorMessage);
            Assert.All(valido.Data!.DatosLotes, d => Assert.Equal(1, d.IdLote));
            Assert.NotEmpty(valido.Data.DatosLotes);
        }

        [Fact]
        public async Task Aplicaciones_AcotadoValidaAlcanceYFiltraPorCliente()
        {
            await SembrarAsync();
            var sinCliente = CrearReporte(CrearUsuario(Roles.Productor, null));
            Assert.Equal("NOT_FOUND", (await sinCliente.GetAplicacionesAsync()).ErrorCode);

            var productorA = CrearReporte(CrearUsuario(Roles.Productor, ClienteA));
            Assert.Equal("NOT_FOUND", (await productorA.GetAplicacionesAsync(idCampania: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetAplicacionesAsync(idCampo: 2)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await productorA.GetAplicacionesAsync(idLote: 2)).ErrorCode);

            var valido = await productorA.GetAplicacionesAsync(idCampania: 1);
            Assert.True(valido.Success, valido.ErrorMessage);
            Assert.All(valido.Data!.DatosAplicaciones, d => Assert.Equal(1, d.IdLote));
            Assert.NotEmpty(valido.Data.DatosAplicaciones);
        }
    }
}
