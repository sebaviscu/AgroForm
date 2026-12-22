using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class ApiKeyServiceTests : ServiceTestBase
    {
        private ApiKeyService CrearServicio(
            bool superAdmin = true,
            IUnitOfWork? unitOfWork = null,
            ILogger<ApiKeyService>? logger = null)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            userContext.SetupGet(u => u.UserName).Returns("superadmin-test");

            return new ApiKeyService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                logger ?? NullLogger<ApiKeyService>.Instance,
                userContext.Object,
                TenantAccessor);
        }

        private async Task SembrarLicenciasAsync()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Licencia 1", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Licencia 2", Activo = true });
        }

        private async Task<ApiKeyLicencia> ConsultarApiKeyAsync(int id)
        {
            using (TenantAccessor.BeginSystemScope("consulta de prueba de api key"))
            {
                return await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == id);
            }
        }

        // ============================================================
        // Creación
        // ============================================================

        [Fact]
        public async Task CrearAsync_SuperAdmin_GuardaHashYDevuelveClaveEnClaroUnaVez()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(1, "  Scheduler satelital  ", null);

            Assert.True(result.Success, result.ErrorMessage);
            var creada = result.Data!;
            Assert.True(creada.Id > 0);
            Assert.Equal(1, creada.IdLicencia);
            Assert.Equal("Scheduler satelital", creada.Nombre);
            Assert.StartsWith(ApiKeyService.PrefijoFormato, creada.ApiKey, StringComparison.Ordinal);
            Assert.Equal(ApiKeyService.LongitudClave, creada.ApiKey.Length);
            Assert.Equal(ApiKeyService.LongitudPrefijo, creada.Prefijo.Length);
            Assert.Contains($"_{creada.Prefijo}_", creada.ApiKey, StringComparison.Ordinal);
            Assert.NotNull(creada.FechaCreacion);

            var entidad = await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == creada.Id);
            Assert.Equal(1, entidad.IdLicencia);
            Assert.Equal(creada.Prefijo, entidad.Prefijo);
            Assert.True(entidad.Activo);
            Assert.Equal(64, entidad.Hash.Length);
            Assert.NotEqual(creada.ApiKey, entidad.Hash);
            Assert.DoesNotContain(creada.ApiKey, entidad.Hash, StringComparison.Ordinal);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(creada.ApiKey))).ToLowerInvariant(),
                entidad.Hash);
            Assert.Equal("testuser", entidad.RegistrationUser);
            Assert.NotNull(entidad.RegistrationDate);
        }

        [Fact]
        public async Task CrearAsync_ConExpiracionFutura_LaPersiste()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var expiracion = TimeHelper.GetArgentinaTime().AddDays(30);

            var result = await service.CrearAsync(2, "Integración", expiracion);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.IdLicencia);
            Assert.Equal(expiracion, result.Data.FechaExpiracion);

            var entidad = await ConsultarApiKeyAsync(result.Data.Id);
            Assert.Equal(expiracion, entidad.FechaExpiracion);
        }

        [Fact]
        public async Task CrearAsync_NoSuperAdmin_DevuelveForbiddenYNoCrea()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio(superAdmin: false);

            var result = await service.CrearAsync(1, "Scheduler", null);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
            Assert.False(await DbContext.ApiKeysLicencia.AnyAsync());
        }

        [Fact]
        public async Task CrearAsync_LicenciaInexistente_DevuelveNotFound()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(999, "Scheduler", null);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.False(await DbContext.ApiKeysLicencia.AnyAsync());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task CrearAsync_NombreVacio_DevuelveValidationError(string? nombre)
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(1, nombre, null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.False(await DbContext.ApiKeysLicencia.AnyAsync());
        }

        [Fact]
        public async Task CrearAsync_NombreLargo_DevuelveValidationError()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(1, new string('x', ApiKeyService.LongitudMaximaNombre + 1), null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearAsync_IdLicenciaInvalida_DevuelveValidationError()
        {
            var service = CrearServicio();

            var result = await service.CrearAsync(0, "Scheduler", null);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearAsync_ExpiracionPasada_DevuelveValidationError()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.CrearAsync(1, "Scheduler", TimeHelper.GetArgentinaTime().AddMinutes(-1));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.False(await DbContext.ApiKeysLicencia.AnyAsync());
        }

        [Fact]
        public async Task CrearAsync_DosClaves_GeneranPrefijosYSecretosDistintos()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var primera = await service.CrearAsync(1, "Primera", null);
            var segunda = await service.CrearAsync(1, "Segunda", null);

            Assert.True(primera.Success);
            Assert.True(segunda.Success);
            Assert.NotEqual(primera.Data!.Prefijo, segunda.Data!.Prefijo);
            Assert.NotEqual(primera.Data.ApiKey, segunda.Data.ApiKey);
        }

        // ============================================================
        // Listado
        // ============================================================

        [Fact]
        public async Task ListarAsync_SoloDevuelveClavesDeLaLicenciaYNoExponeHashNiClave()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var lic1 = await service.CrearAsync(1, "Licencia 1", null);
            var lic2 = await service.CrearAsync(2, "Licencia 2", null);
            Assert.True(lic1.Success && lic2.Success);

            var result = await service.ListarAsync(1);

            Assert.True(result.Success);
            var clave = Assert.Single(result.Data!);
            Assert.Equal(lic1.Data!.Id, clave.Id);
            Assert.Equal(1, clave.IdLicencia);
            Assert.Equal(lic1.Data.Prefijo, clave.Prefijo);

            var json = JsonSerializer.Serialize(result.Data);
            Assert.DoesNotContain(lic1.Data.ApiKey, json, StringComparison.Ordinal);
            Assert.DoesNotContain("Hash", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ApiKey", json, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ListarAsync_LicenciaInexistente_DevuelveNotFound()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.ListarAsync(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ListarAsync_IdInvalido_DevuelveValidationError()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.ListarAsync(0);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ListarAsync_NoSuperAdmin_DevuelveForbidden()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio(superAdmin: false);

            var result = await service.ListarAsync(1);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        // ============================================================
        // Validación
        // ============================================================

        [Fact]
        public async Task ValidarAsync_ClaveValida_DevuelveLicenciaYRegistraUso()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(2, "Scheduler", null);
            Assert.True(creada.Success);

            var result = await service.ValidarAsync(creada.Data!.ApiKey);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(creada.Data.Id, result.Data!.Id);
            Assert.Equal(2, result.Data.IdLicencia);
            Assert.Equal(creada.Data.Prefijo, result.Data.Prefijo);
            Assert.Equal("Scheduler", result.Data.Nombre);

            var entidad = await ConsultarApiKeyAsync(creada.Data.Id);
            Assert.Equal(1, entidad.CantidadUsos);
            Assert.NotNull(entidad.UltimoUso);
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data.ApiKey, out var prefijoRegistrado));
            Assert.Equal(creada.Data.Prefijo, prefijoRegistrado);

            var segunda = await service.ValidarAsync(creada.Data.ApiKey);
            Assert.True(segunda.Success);
            var actualizada = await ConsultarApiKeyAsync(creada.Data.Id);
            Assert.Equal(2, actualizada.CantidadUsos);
        }

        [Fact]
        public async Task ValidarAsync_ClaveDeOtraLicencia_DevuelveSuPropiaLicencia()
        {
            await SembrarLicenciasAsync();
            var serviceAdmin = CrearServicio();
            var creada = await serviceAdmin.CrearAsync(2, "Scheduler", null);

            // La validación de una API key no depende de que el request tenga
            // un usuario SuperAdmin autenticado.
            var serviceAnonimo = CrearServicio(superAdmin: false);
            var result = await serviceAnonimo.ValidarAsync(creada.Data!.ApiKey);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.IdLicencia);
        }

        [Theory]
        [InlineData(null, "API_KEY_MISSING")]
        [InlineData("", "API_KEY_MISSING")]
        [InlineData("   ", "API_KEY_MISSING")]
        [InlineData("clave-invalida", "API_KEY_INVALID")]
        [InlineData("agf_0123456789ABCDEF_corta", "API_KEY_INVALID")]
        public async Task ValidarAsync_FormatoInvalidoOFaltante_RechazaSinTocarUso(string? apiKey, string errorEsperado)
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.ValidarAsync(apiKey);

            Assert.False(result.Success);
            Assert.Equal(errorEsperado, result.ErrorCode);
        }

        [Fact]
        public async Task ValidarAsync_ClaveConHashIncorrecto_RechazaYNoRegistraUso()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            var clave = creada.Data!.ApiKey;
            var alterada = clave[..^1] + (clave[^1] == 'A' ? 'B' : 'A');

            var result = await service.ValidarAsync(alterada);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_INVALID", result.ErrorCode);
            var entidad = await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == creada.Data.Id);
            Assert.Equal(0, entidad.CantidadUsos);
            Assert.Null(entidad.UltimoUso);
        }

        [Fact]
        public async Task ValidarAsync_ClaveRevocada_Rechaza()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            var revocada = await service.RevocarAsync(creada.Data!.Id, "Prueba");
            Assert.True(revocada.Success);

            var result = await service.ValidarAsync(creada.Data.ApiKey);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_REVOKED", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarAsync_ClaveExpirada_Rechaza()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", TimeHelper.GetArgentinaTime().AddDays(1));
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data!.ApiKey, out _));

            using (TenantAccessor.BeginSystemScope("test expiración"))
            {
                var entidad = await DbContext.ApiKeysLicencia.SingleAsync(k => k.Id == creada.Data!.Id);
                entidad.FechaExpiracion = TimeHelper.GetArgentinaTime().AddMinutes(-1);
                await DbContext.SaveChangesAsync();
            }

            var result = await service.ValidarAsync(creada.Data!.ApiKey);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_EXPIRED", result.ErrorCode);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data.ApiKey, out _));
        }

        [Fact]
        public async Task ValidarAsync_ClaveActivaConFechaRevocacion_Rechaza()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);

            using (TenantAccessor.BeginSystemScope("test revocación"))
            {
                var entidad = await DbContext.ApiKeysLicencia.SingleAsync(k => k.Id == creada.Data!.Id);
                entidad.FechaRevocacion = TimeHelper.GetArgentinaTime();
                await DbContext.SaveChangesAsync();
            }

            var result = await service.ValidarAsync(creada.Data!.ApiKey);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_REVOKED", result.ErrorCode);
        }

        // ============================================================
        // Revocación
        // ============================================================

        [Fact]
        public async Task RevocarAsync_MarcaInactivaFechaYMotivo()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data!.ApiKey, out _));

            var result = await service.RevocarAsync(creada.Data!.Id, "  Clave filtrada  ");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data.ApiKey, out _));
            var entidad = await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == creada.Data.Id);
            Assert.False(entidad.Activo);
            Assert.Equal("Clave filtrada", entidad.MotivoRevocacion);
            Assert.NotNull(entidad.FechaRevocacion);
        }

        [Fact]
        public async Task RevocarAsync_DosVecesEsIdempotenteYConservaPrimerMotivo()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            Assert.True((await service.RevocarAsync(creada.Data!.Id, "Primer motivo")).Success);

            var segunda = await service.RevocarAsync(creada.Data.Id, "Segundo motivo");

            Assert.True(segunda.Success);
            var entidad = await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == creada.Data.Id);
            Assert.Equal("Primer motivo", entidad.MotivoRevocacion);
        }

        [Fact]
        public async Task RevocarAsync_SinMotivo_UsaMotivoPorDefecto()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);

            var result = await service.RevocarAsync(creada.Data!.Id, null);

            Assert.True(result.Success);
            var entidad = await DbContext.ApiKeysLicencia.AsNoTracking().SingleAsync(k => k.Id == creada.Data.Id);
            Assert.Equal("Revocada manualmente", entidad.MotivoRevocacion);
        }

        [Fact]
        public async Task RevocarAsync_Inexistente_DevuelveNotFound()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.RevocarAsync(999, null);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task RevocarAsync_IdInvalidoOMotivoLargo_DevuelveValidationError()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var idInvalido = await service.RevocarAsync(0, null);
            var motivoLargo = await service.RevocarAsync(1, new string('m', ApiKeyService.LongitudMaximaMotivo + 1));

            Assert.Equal("VALIDATION_ERROR", idInvalido.ErrorCode);
            Assert.Equal("VALIDATION_ERROR", motivoLargo.ErrorCode);
        }

        [Fact]
        public async Task RevocarAsync_NoSuperAdmin_DevuelveForbidden()
        {
            await SembrarLicenciasAsync();
            var superService = CrearServicio();
            var creada = await superService.CrearAsync(1, "Scheduler", null);
            var service = CrearServicio(superAdmin: false);

            var result = await service.RevocarAsync(creada.Data!.Id, null);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        // ============================================================
        // Rotación
        // ============================================================

        [Fact]
        public async Task RotarAsync_RevocaLaAnteriorYCreaUnaNuevaParaLaMismaLicencia()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var expiracion = TimeHelper.GetArgentinaTime().AddDays(15);
            var creada = await service.CrearAsync(2, "Scheduler", expiracion);
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data!.ApiKey, out _));

            var rotada = await service.RotarAsync(creada.Data!.Id);

            Assert.True(rotada.Success, rotada.ErrorMessage);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(creada.Data.ApiKey, out _));
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(rotada.Data!.ApiKey, out var prefijoNuevo));
            Assert.Equal(rotada.Data.Prefijo, prefijoNuevo);
            Assert.NotEqual(creada.Data.Id, rotada.Data!.Id);
            Assert.Equal(2, rotada.Data.IdLicencia);
            Assert.Equal("Scheduler", rotada.Data.Nombre);
            Assert.Equal(expiracion, rotada.Data.FechaExpiracion);
            Assert.NotEqual(creada.Data.ApiKey, rotada.Data.ApiKey);
            Assert.NotEqual(creada.Data.Prefijo, rotada.Data.Prefijo);

            var anterior = await ConsultarApiKeyAsync(creada.Data.Id);
            Assert.False(anterior.Activo);
            Assert.NotNull(anterior.FechaRevocacion);
            Assert.Equal("Rotación", anterior.MotivoRevocacion);

            var validacionAnterior = await service.ValidarAsync(creada.Data.ApiKey);
            Assert.False(validacionAnterior.Success);
            Assert.Equal("API_KEY_REVOKED", validacionAnterior.ErrorCode);

            var validacionNueva = await service.ValidarAsync(rotada.Data.ApiKey);
            Assert.True(validacionNueva.Success, validacionNueva.ErrorMessage);
            Assert.Equal(rotada.Data.Id, validacionNueva.Data!.Id);
            Assert.Equal(2, validacionNueva.Data.IdLicencia);
        }

        [Fact]
        public async Task RotarAsync_Inexistente_DevuelveNotFound()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.RotarAsync(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task RotarAsync_IdInvalido_DevuelveValidationError()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var result = await service.RotarAsync(0);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RotarAsync_ClaveRevocada_DevuelveApiKeyRevoked()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            Assert.True((await service.RevocarAsync(creada.Data!.Id, null)).Success);

            var result = await service.RotarAsync(creada.Data.Id);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_REVOKED", result.ErrorCode);
        }

        [Fact]
        public async Task RotarAsync_NoSuperAdmin_DevuelveForbidden()
        {
            await SembrarLicenciasAsync();
            var superService = CrearServicio();
            var creada = await superService.CrearAsync(1, "Scheduler", null);
            var service = CrearServicio(superAdmin: false);

            var result = await service.RotarAsync(creada.Data!.Id);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        // ============================================================
        // Validaciones de formato, fechas y errores de base
        // ============================================================

        [Fact]
        public async Task CrearAsync_FechaUtc_SeNormalizaAArgentina()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var expiracionUtc = DateTime.SpecifyKind(DateTime.UtcNow.AddDays(5), DateTimeKind.Utc);
            var esperada = TimeZoneInfo.ConvertTimeFromUtc(
                expiracionUtc,
                TimeZoneInfo.FindSystemTimeZoneById("Argentina Standard Time"));

            var result = await service.CrearAsync(1, "Scheduler", expiracionUtc);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(esperada, result.Data!.FechaExpiracion);
            var entidad = await ConsultarApiKeyAsync(result.Data.Id);
            Assert.Equal(esperada, entidad.FechaExpiracion);
        }

        [Fact]
        public async Task CrearAsync_FechaLocal_SeNormalizaAArgentina()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var expiracionLocal = DateTime.SpecifyKind(DateTime.Now.AddDays(5), DateTimeKind.Local);
            var esperada = TimeZoneInfo.ConvertTimeFromUtc(
                expiracionLocal.ToUniversalTime(),
                TimeZoneInfo.FindSystemTimeZoneById("Argentina Standard Time"));

            var result = await service.CrearAsync(1, "Scheduler", expiracionLocal);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(esperada, result.Data!.FechaExpiracion);
        }

        [Fact]
        public async Task CrearAsync_LicenciaInactivaOPruebaVencida_DevuelveLicenciaInactiva()
        {
            await SembrarLicenciasAsync();
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Inactiva", Activo = false });
            await AddTestDataAsync(new Licencia
            {
                Id = 4,
                RazonSocial = "Prueba vencida",
                Activo = true,
                EsPrueba = true,
                FechaFinPrueba = TimeHelper.GetArgentinaTime().Date.AddDays(-1)
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 5,
                RazonSocial = "Prueba vigente",
                Activo = true,
                EsPrueba = true,
                FechaFinPrueba = TimeHelper.GetArgentinaTime().Date.AddDays(1)
            });
            var service = CrearServicio();

            var inactiva = await service.CrearAsync(3, "Scheduler", null);
            var vencida = await service.CrearAsync(4, "Scheduler", null);
            var vigente = await service.CrearAsync(5, "Scheduler", null);

            Assert.Equal("LICENCIA_INACTIVA", inactiva.ErrorCode);
            Assert.Equal("LICENCIA_INACTIVA", vencida.ErrorCode);
            Assert.True(vigente.Success, vigente.ErrorMessage);
        }

        [Fact]
        public async Task ValidarAsync_LicenciaInactivaOPruebaVencida_RechazaLaClave()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creadaInactiva = await service.CrearAsync(1, "Inactiva", null);
            var creadaPrueba = await service.CrearAsync(2, "Prueba", null);
            Assert.True(creadaInactiva.Success && creadaPrueba.Success);
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creadaInactiva.Data!.ApiKey, out _));
            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(creadaPrueba.Data!.ApiKey, out _));

            using (TenantAccessor.BeginSystemScope("test licencia inactiva"))
            {
                var l1 = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
                l1.Activo = false;
                var l2 = await DbContext.Licencias.SingleAsync(l => l.Id == 2);
                l2.EsPrueba = true;
                l2.FechaFinPrueba = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();

            var r1 = await service.ValidarAsync(creadaInactiva.Data!.ApiKey);
            var r2 = await service.ValidarAsync(creadaPrueba.Data!.ApiKey);

            Assert.False(r1.Success);
            Assert.Equal("LICENCIA_INACTIVA", r1.ErrorCode);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(creadaInactiva.Data.ApiKey, out _));
            Assert.False(r2.Success);
            Assert.Equal("LICENCIA_INACTIVA", r2.ErrorCode);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(creadaPrueba.Data.ApiKey, out _));
        }

        [Fact]
        public async Task ListarAsync_ClaveExpirada_LaMuestraInactiva()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", TimeHelper.GetArgentinaTime().AddDays(1));

            using (TenantAccessor.BeginSystemScope("test expiración listado"))
            {
                var entidad = await DbContext.ApiKeysLicencia.SingleAsync(k => k.Id == creada.Data!.Id);
                entidad.FechaExpiracion = TimeHelper.GetArgentinaTime().AddMinutes(-1);
                await DbContext.SaveChangesAsync();
            }

            var listado = await service.ListarAsync(1);

            Assert.True(listado.Success);
            var dto = Assert.Single(listado.Data!);
            Assert.False(dto.Activo);
            Assert.NotNull(dto.FechaExpiracion);
        }

        [Fact]
        public async Task RotarAsync_ClaveExpirada_DevuelveApiKeyExpiredYNoLaModifica()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", TimeHelper.GetArgentinaTime().AddDays(1));

            using (TenantAccessor.BeginSystemScope("test expiración rotación"))
            {
                var entidad = await DbContext.ApiKeysLicencia.SingleAsync(k => k.Id == creada.Data!.Id);
                entidad.FechaExpiracion = TimeHelper.GetArgentinaTime().AddMinutes(-1);
                await DbContext.SaveChangesAsync();
            }

            var result = await service.RotarAsync(creada.Data!.Id);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_EXPIRED", result.ErrorCode);
            var entidadDb = await ConsultarApiKeyAsync(creada.Data.Id);
            Assert.True(entidadDb.Activo);
            Assert.Null(entidadDb.FechaRevocacion);
        }

        [Fact]
        public async Task OperacionesDeAdmin_RegistranAuditoriaSinExponerLaClave()
        {
            await SembrarLicenciasAsync();
            var logger = new CapturingLogger<ApiKeyService>();
            var service = CrearServicio(logger: logger);

            var creada = await service.CrearAsync(1, "Scheduler", null);
            Assert.True(creada.Success, creada.ErrorMessage);
            var validada = await service.ValidarAsync(creada.Data!.ApiKey);
            Assert.True(validada.Success, validada.ErrorMessage);
            var rotada = await service.RotarAsync(creada.Data.Id);
            Assert.True(rotada.Success, rotada.ErrorMessage);
            var revocada = await service.RevocarAsync(rotada.Data!.Id, "Prueba");
            Assert.True(revocada.Success, revocada.ErrorMessage);

            var mensajes = logger.Entradas.Select(e => e.Message).ToList();
            Assert.Contains(mensajes, m => m.Contains("creada para la licencia", StringComparison.Ordinal));
            Assert.Contains(mensajes, m => m.Contains("validada para la licencia", StringComparison.Ordinal));
            Assert.Contains(mensajes, m => m.Contains("rotada por", StringComparison.Ordinal));
            Assert.Contains(mensajes, m => m.Contains("revocada para la licencia", StringComparison.Ordinal));
            Assert.DoesNotContain(mensajes, m => m.Contains(creada.Data.ApiKey, StringComparison.Ordinal));
            Assert.DoesNotContain(mensajes, m => m.Contains(rotada.Data.ApiKey, StringComparison.Ordinal));
        }

        private sealed class CapturingLogger<T> : ILogger<T>
        {
            public List<(LogLevel Level, string Message)> Entradas { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Entradas.Add((logLevel, formatter(state, exception)));
            }
        }

        [Fact]
        public async Task ValidarAsync_FormatosCasiValidos_SeRechazan()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();

            var prefijoNoHex = "agf_ZZZZZZZZZZZZZZZZ_" + new string('a', 43);
            var separadorInvalido = "agf_0123456789ABCDEFX" + new string('a', 43);
            var secretoInvalido = "agf_0123456789ABCDEF_" + "*" + new string('a', 42);

            foreach (var clave in new[] { prefijoNoHex, separadorInvalido, secretoInvalido })
            {
                var result = await service.ValidarAsync(clave);
                Assert.False(result.Success);
                Assert.Equal("API_KEY_INVALID", result.ErrorCode);
            }
        }

        [Fact]
        public async Task ValidarAsync_HashConFormatoInvalido_SeRechazaSinExcepcion()
        {
            await SembrarLicenciasAsync();
            const string prefijo = "AAAAAAAAAAAAAAAA";
            await AddTestDataAsync(new ApiKeyLicencia
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Hash corrupto",
                Prefijo = prefijo,
                Hash = "no-es-un-hash-hex",
                Activo = true
            });
            var service = CrearServicio();
            var clave = $"agf_{prefijo}_" + new string('a', 43);

            var result = await service.ValidarAsync(clave);

            Assert.False(result.Success);
            Assert.Equal("API_KEY_INVALID", result.ErrorCode);
        }

        [Fact]
        public async Task Operaciones_ConContextoEliminado_DevuelvenDatabaseError()
        {
            await SembrarLicenciasAsync();
            using (TenantAccessor.BeginSystemScope("seed previo"))
            {
                DbContext.ApiKeysLicencia.Add(new ApiKeyLicencia
                {
                    Id = 99,
                    IdLicencia = 1,
                    Nombre = "Previa",
                    Prefijo = "AAAAAAAAAAAAAAAA",
                    Hash = "0000000000000000000000000000000000000000000000000000000000000000",
                    Activo = true
                });
                await DbContext.SaveChangesAsync();
            }

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase("apikey-disposed-" + Guid.NewGuid().ToString("N"))
                .Options;
            var contextoEliminado = new AppDbContext(
                options,
                NullLogger<AppDbContext>.Instance,
                TenantAccessor);
            contextoEliminado.Dispose();
            var service = CrearServicio(unitOfWork: new UnitOfWork(contextoEliminado));

            var crear = await service.CrearAsync(1, "Scheduler", null);
            var listar = await service.ListarAsync(1);
            var revocar = await service.RevocarAsync(99, null);
            var rotar = await service.RotarAsync(99);
            var validar = await service.ValidarAsync("agf_AAAAAAAAAAAAAAAA_" + new string('a', 43));

            Assert.Equal("DATABASE_ERROR", crear.ErrorCode);
            Assert.Equal("DATABASE_ERROR", listar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", revocar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", rotar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", validar.ErrorCode);
        }

        [Fact]
        public async Task ValidarAsync_SiFallaRegistroDeUso_IgualAceptaLaClave()
        {
            await SembrarLicenciasAsync();
            var service = CrearServicio();
            var creada = await service.CrearAsync(1, "Scheduler", null);
            Assert.True(creada.Success);

            var serviceConSaveRoto = CrearServicio(unitOfWork: new SaveFallaUnitOfWork(GetService<IUnitOfWork>()));
            var result = await serviceConSaveRoto.ValidarAsync(creada.Data!.ApiKey);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.IdLicencia);
            var entidad = await ConsultarApiKeyAsync(creada.Data.Id);
            Assert.Equal(0, entidad.CantidadUsos);
        }

        [Fact]
        public async Task CrearRevocarRotar_SiFallaSave_DevuelveDatabaseError()
        {
            await SembrarLicenciasAsync();
            var serviceNormal = CrearServicio();
            var creada = await serviceNormal.CrearAsync(1, "Scheduler", null);
            Assert.True(creada.Success);
            var serviceRoto = CrearServicio(unitOfWork: new SaveFallaUnitOfWork(GetService<IUnitOfWork>()));

            var crear = await serviceRoto.CrearAsync(1, "Otra", null);
            DbContext.ChangeTracker.Clear();
            var revocar = await serviceRoto.RevocarAsync(creada.Data!.Id, null);
            DbContext.ChangeTracker.Clear();
            var rotar = await serviceRoto.RotarAsync(creada.Data.Id);

            Assert.Equal("DATABASE_ERROR", crear.ErrorCode);
            Assert.Equal("DATABASE_ERROR", revocar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", rotar.ErrorCode);
        }

        private sealed class SaveFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public SaveFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => throw new InvalidOperationException("Falla de guardado simulada");
        }
    }
}
