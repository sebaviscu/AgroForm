using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class MarcaAsesorPlanCapacidadesTests : ServiceTestBase
    {
        private readonly IMarcaAsesorService _service;

        public MarcaAsesorPlanCapacidadesTests()
        {
            _service = GetService<IMarcaAsesorService>();
        }

        private async Task SembrarLicenciaConPlanAsync(int idPlan, bool permiteMarca)
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = idPlan,
                Codigo = permiteMarca ? "Premium" : "AsesorEmpresa",
                Nombre = "Plan",
                PermiteMarcaAsesor = permiteMarca,
                Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia con plan",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = idPlan
            });
        }

        [Fact]
        public async Task PlanSinMarca_BloqueaLecturaEscrituraYLogoAunqueNoSeaGratuito()
        {
            await SembrarLicenciaConPlanAsync(3, permiteMarca: false);
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = 1,
                NombreComercial = "Marca existente"
            });

            var lectura = await _service.ObtenerMarcaAsync();
            Assert.True(lectura.Success);
            Assert.Equal(string.Empty, lectura.Data!.NombreComercial);

            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Nueva" });
            Assert.False(guardar.Success);
            Assert.Equal(PlanLicenciaService.CodigoLimitePlan, guardar.ErrorCode);

            var pngValido = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            var logo = await _service.GuardarLogoAsync(pngValido, "image/png", "logo.png");
            Assert.Equal(PlanLicenciaService.CodigoLimitePlan, logo.ErrorCode);
            var borrarLogo = await _service.EliminarLogoAsync();
            Assert.Equal(PlanLicenciaService.CodigoLimitePlan, borrarLogo.ErrorCode);
            var obtenerLogo = await _service.ObtenerLogoAsync();
            Assert.Equal("NOT_FOUND", obtenerLogo.ErrorCode);
        }

        [Fact]
        public async Task PlanConMarca_PermiteLecturaEscrituraYLogo()
        {
            await SembrarLicenciaConPlanAsync(2, permiteMarca: true);

            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "Asesor OK" });
            Assert.True(guardar.Success, guardar.ErrorMessage);
            Assert.Equal("Asesor OK", guardar.Data!.NombreComercial);

            var lectura = await _service.ObtenerMarcaAsync();
            Assert.Equal("Asesor OK", lectura.Data!.NombreComercial);
        }

        [Fact]
        public async Task PlanInexistente_FallaCerrado()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Plan inexistente",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 999
            });

            var guardar = await _service.GuardarAsync(new MarcaAsesorDto { NombreComercial = "X" });
            Assert.False(guardar.Success);
            Assert.Equal(PlanLicenciaService.CodigoLimitePlan, guardar.ErrorCode);
        }
    }
}
