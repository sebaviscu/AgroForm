using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2MarcaAsesorFase2Tests : ServiceTestBase
    {
        private readonly IMarcaAsesorService _service;

        public Fase2MarcaAsesorFase2Tests()
        {
            AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = false
            }).GetAwaiter().GetResult();
            _service = GetService<IMarcaAsesorService>();
        }

        // ============================================================
        // Colores y texto del pie: normalización y persistencia
        // ============================================================

        [Fact]
        public void NormalizarColorHex_AceptaRgbYRrggbbYRechazaInvalidos()
        {
            Assert.Null(MarcaAsesorService.NormalizarColorHex(null, out var validoNulo));
            Assert.True(validoNulo);
            Assert.Null(MarcaAsesorService.NormalizarColorHex("   ", out var validoVacio));
            Assert.True(validoVacio);

            Assert.Equal("#AABBCC", MarcaAsesorService.NormalizarColorHex(" #abc ", out var validoRgb));
            Assert.True(validoRgb);

            Assert.Equal("#0D6EFD", MarcaAsesorService.NormalizarColorHex("#0d6efd", out var validoRrggbb));
            Assert.True(validoRrggbb);

            Assert.Equal("#FFFFFF", MarcaAsesorService.NormalizarColorHex("#fff", out var validoBlanco));
            Assert.True(validoBlanco);
            Assert.Equal("#000000", MarcaAsesorService.NormalizarColorHex("#000000", out var validoNegro));
            Assert.True(validoNegro);

            foreach (var invalido in new[] { "red", "#12", "#12345", "#1234567", "123456", "#GGGGGG", "#12g45h", "rgb(0,0,0)" })
            {
                Assert.Null(MarcaAsesorService.NormalizarColorHex(invalido, out var valido));
                Assert.False(valido, $"Debía rechazar {invalido}");
            }
        }

        [Fact]
        public async Task GuardarAsync_ConColoresYTextoPie_NormalizaYPersiste()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesoría Pérez",
                ColorPrimario = " #abc ",
                ColorSecundario = "#0d6efd",
                TextoPie = "  Informe generado por Asesoría Pérez  "
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("#AABBCC", result.Data!.ColorPrimario);
            Assert.Equal("#0D6EFD", result.Data.ColorSecundario);
            Assert.Equal("Informe generado por Asesoría Pérez", result.Data.TextoPie);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("#AABBCC", entidad.ColorPrimario);
            Assert.Equal("#0D6EFD", entidad.ColorSecundario);
            Assert.Equal("Informe generado por Asesoría Pérez", entidad.TextoPie);

            var leido = await _service.ObtenerMarcaAsync();
            Assert.True(leido.Success);
            Assert.Equal("#AABBCC", leido.Data!.ColorPrimario);
            Assert.Equal("#0D6EFD", leido.Data.ColorSecundario);
            Assert.Equal("Informe generado por Asesoría Pérez", leido.Data.TextoPie);
        }

        [Fact]
        public async Task GuardarAsync_SinColoresNiTextoPie_GuardaNull()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                ColorPrimario = "",
                ColorSecundario = "   ",
                TextoPie = "   "
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.ColorPrimario);
            Assert.Null(result.Data.ColorSecundario);
            Assert.Null(result.Data.TextoPie);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Null(entidad.ColorPrimario);
            Assert.Null(entidad.ColorSecundario);
            Assert.Null(entidad.TextoPie);
        }

        [Fact]
        public async Task GuardarAsync_ActualizaColoresYTextoPieEnMarcaExistente()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = 1,
                NombreComercial = "Marca vieja",
                ColorPrimario = "#111111",
                ColorSecundario = "#222222",
                TextoPie = "Pie viejo"
            });

            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Marca nueva",
                ColorPrimario = "#FFF",
                ColorSecundario = "#123456",
                TextoPie = "Pie nuevo"
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("#FFFFFF", result.Data!.ColorPrimario);
            Assert.Equal("#123456", result.Data.ColorSecundario);
            Assert.Equal("Pie nuevo", result.Data.TextoPie);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("Marca nueva", entidad.NombreComercial);
            Assert.Equal("#FFFFFF", entidad.ColorPrimario);
            Assert.Equal("#123456", entidad.ColorSecundario);
            Assert.Equal("Pie nuevo", entidad.TextoPie);
        }

        [Theory]
        [InlineData("red")]
        [InlineData("#12")]
        [InlineData("#12345")]
        [InlineData("123456")]
        [InlineData("#GGGGGG")]
        public async Task GuardarAsync_ColorPrimarioInvalido_DevuelveValidationError(string color)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                ColorPrimario = color
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("color primario", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Theory]
        [InlineData("red")]
        [InlineData("#12")]
        [InlineData("#1234567")]
        [InlineData("#12g45h")]
        public async Task GuardarAsync_ColorSecundarioInvalido_DevuelveValidationError(string color)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                ColorSecundario = color
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("color secundario", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Theory]
        [InlineData("#ffffff", "#000000")]
        [InlineData("#FFF", "#000")]
        public async Task GuardarAsync_BlancoYNegro_Permitidos(string primario, string secundario)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                ColorPrimario = primario,
                ColorSecundario = secundario
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("#FFFFFF", result.Data!.ColorPrimario);
            Assert.Equal("#000000", result.Data.ColorSecundario);
        }

        [Fact]
        public async Task GuardarAsync_TextoPieEnElLimite_EsValido()
        {
            var texto = new string('x', MarcaAsesorService.MaxTextoPie);
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TextoPie = texto
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(texto, result.Data!.TextoPie);
        }

        [Fact]
        public async Task GuardarAsync_TextoPieDemasiadoLargo_DevuelveValidationError()
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TextoPie = new string('x', MarcaAsesorService.MaxTextoPie + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("texto del pie", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.MarcasAsesor.CountAsync());
        }

        [Theory]
        [InlineData("Pie\ncon salto")]
        [InlineData("Pie\tcon tab")]
        [InlineData("Pie\u0001control")]
        public async Task GuardarAsync_TextoPieConCaracteresDeControl_DevuelveValidationError(string texto)
        {
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TextoPie = texto
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("texto del pie", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuardarAsync_TextoPieConHtmlSeGuardaComoTextoPlano()
        {
            const string texto = "<script>alert('xss')</script> Pie";
            var result = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Asesor",
                TextoPie = texto
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(texto, result.Data!.TextoPie);
        }

        // ============================================================
        // Plan gratuito / plan sin marca
        // ============================================================

        [Fact]
        public async Task PlanGratuito_LeeVacioYBloqueaGuardarConColoresYTexto()
        {
            var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
            licencia.EsPlanGratuito = true;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = 1,
                NombreComercial = "Marca existente",
                ColorPrimario = "#111111",
                ColorSecundario = "#222222",
                TextoPie = "Pie existente"
            });

            var lectura = await _service.ObtenerMarcaAsync();
            Assert.True(lectura.Success);
            Assert.Equal(string.Empty, lectura.Data!.NombreComercial);
            Assert.Null(lectura.Data.ColorPrimario);
            Assert.Null(lectura.Data.ColorSecundario);
            Assert.Null(lectura.Data.TextoPie);

            var guardar = await _service.GuardarAsync(new MarcaAsesorDto
            {
                NombreComercial = "Nueva",
                ColorPrimario = "#FFFFFF",
                TextoPie = "Pie nuevo"
            });
            Assert.False(guardar.Success);
            Assert.Equal(PlanLicenciaService.CodigoLimitePlan, guardar.ErrorCode);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.MarcasAsesor.AsNoTracking().SingleAsync();
            Assert.Equal("Marca existente", entidad.NombreComercial);
            Assert.Equal("#111111", entidad.ColorPrimario);
        }
    }
}
