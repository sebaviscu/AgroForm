using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PrecioGranoServiceTests : ServiceTestBase
    {
        private readonly IPrecioGranoService _service;

        public PrecioGranoServiceTests()
        {
            _service = GetService<IPrecioGranoService>();
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campana 2025/26",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campana 2024/25",
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime().AddYears(-1),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 4,
                Nombre = "Campana finalizada",
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = TimeHelper.GetArgentinaTime().AddYears(-2),
                FechaFin = TimeHelper.GetArgentinaTime().AddYears(-1),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                Nombre = "Campana ajena",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Maiz",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 3,
                Nombre = "Cultivo ajeno",
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });
        }

        private static PrecioGrano CrearPrecioValido(
            int id = 0,
            int idCampania = 1,
            int idCultivo = 1,
            decimal precio = 250000m,
            decimal ars = 250000m,
            decimal usd = 250m,
            int idMoneda = (int)Monedas.Peso)
        {
            return new PrecioGrano
            {
                Id = id,
                IdCampania = idCampania,
                IdCultivo = idCultivo,
                IdMoneda = idMoneda,
                PrecioTonelada = precio,
                PrecioToneladaARS = ars,
                PrecioToneladaUSD = usd,
                FechaVigencia = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime())
            };
        }

        private PrecioGranoService CrearServicioDirecto(IUserContext userContext, IUnitOfWork? unitOfWork = null)
        {
            var repo = new Mock<IGenericRepository<PrecioGrano>>();
            repo.Setup(r => r.Query()).Returns(() => DbContext.PreciosGrano.AsQueryable());
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<PrecioGrano>()).Returns(repo.Object);
            return new PrecioGranoService(
                unitOfWork ?? uow.Object,
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                userContext);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_DebeRetornarSoloPreciosDeLicenciaYCampaniaActivas()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1));
            await AddTestDataAsync(CrearPrecioValido(id: 2, idCampania: 2, idCultivo: 1));
            await AddTestDataAsync(CrearPrecioValido(id: 3, idCampania: 1, idCultivo: 2));
            var ajeno = CrearPrecioValido(id: 4, idCampania: 1, idCultivo: 1);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            var result = await _service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count);
            Assert.Contains(result.Data, p => p.Id == 1);
            Assert.Contains(result.Data, p => p.Id == 3);
            Assert.DoesNotContain(result.Data, p => p.Id == 2);
            Assert.DoesNotContain(result.Data, p => p.Id == 4);
            Assert.All(result.Data, p => Assert.Equal(1, p.IdLicencia));
            Assert.All(result.Data, p => Assert.Equal(1, p.IdCampania));
            Assert.Contains(result.Data, p => p.Cultivo != null && p.Cultivo.Nombre == "Soja");
            Assert.Contains(result.Data, p => p.Campania != null && p.Campania.Nombre == "Campana 2025/26");
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_ConVariedadDeCultivos_OrdenaPorNombre()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 2));
            await AddTestDataAsync(CrearPrecioValido(id: 2, idCampania: 1, idCultivo: 1));

            var result = await _service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count);
            Assert.Equal("Maiz", result.Data[0].Cultivo?.Nombre);
            Assert.Equal("Soja", result.Data[1].Cultivo?.Nombre);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_SinCampaniaEnContexto_DebeRetornarVacio()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1));

            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns((int?)null);
            var service = CrearServicioDirecto(user.Object);

            var result = await service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_CuandoRepositorioFalla_DebeRetornarDatabaseError()
        {
            var repo = new Mock<IGenericRepository<PrecioGrano>>();
            repo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<PrecioGrano>()).Returns(repo.Object);
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns(1);

            var service = new PrecioGranoService(
                uow.Object,
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                user.Object);

            var result = await service.GetAllByCamapniaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_DebeAsignarLicenciaCampaniaYAuditoriaEIgnorarCampaniaDelPayload()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(idCampania: 999, idCultivo: 2);

            var result = await _service.CreateAsync(precio);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Id > 0);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(1, result.Data.IdCampania);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
            Assert.Equal(250000m, result.Data.PrecioTonelada);
            Assert.Equal(250000m, result.Data.PrecioToneladaARS);
            Assert.Equal(250m, result.Data.PrecioToneladaUSD);
        }

        [Fact]
        public async Task CreateAsync_UsuarioConMonedaPeso_PreservaIdMonedaDolarDelPrecio()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(idCultivo: 1, idMoneda: (int)Monedas.DolarOficial, precio: 250m, ars: 250000m, usd: 250m);

            var result = await _service.CreateAsync(precio);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal((int)Monedas.DolarOficial, result.Data.IdMoneda);
            Assert.Equal(250000m, result.Data.PrecioToneladaARS);
            Assert.Equal(250m, result.Data.PrecioToneladaUSD);
            using (TenantAccessor.BeginSystemScope("verificar moneda persistida"))
            {
                var persistido = await DbContext.PreciosGrano.AsNoTracking().SingleAsync(p => p.Id == result.Data.Id);
                Assert.Equal((int)Monedas.DolarOficial, persistido.IdMoneda);
            }
        }

        [Fact]
        public async Task CreateAsync_ConMonedaInvalida_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(idCultivo: 1, idMoneda: 99);

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("moneda", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DbContext.PreciosGrano);

            var validacion = await _service.ValidateAsync(CrearPrecioValido(idCultivo: 1, idMoneda: 99));
            Assert.False(validacion.Success);
            Assert.Equal("VALIDATION_ERROR", validacion.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ConIdLicenciaDeOtraLicencia_EsRechazadoPorWriteGuard()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(idCampania: 1, idCultivo: 2);
            precio.IdLicencia = 77;

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Empty(DbContext.PreciosGrano);
        }

        [Fact]
        public async Task CreateAsync_SinCampaniaActiva_DebeFallarCerradoSinPersistir()
        {
            var repo = new Mock<IGenericRepository<PrecioGrano>>();
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<PrecioGrano>()).Returns(repo.Object);
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns((int?)null);
            var service = new PrecioGranoService(
                uow.Object,
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                user.Object);

            var result = await service.CreateAsync(CrearPrecioValido());

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
            uow.Verify(u => u.SaveAsync(), Times.Never);
            repo.Verify(r => r.AddAsync(It.IsAny<PrecioGrano>()), Times.Never);
        }

        [Fact]
        public async Task CreateAsync_CuandoPrecioToneladaNoEsPositivo_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(precio: 0m);

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("precio por tonelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DbContext.PreciosGrano);
        }

        [Fact]
        public async Task CreateAsync_CuandoPrecioToneladaNegativo_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(precio: -10m);

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("precio por tonelada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_CuandoARSNoEsPositivo_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(ars: 0m);

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("ARS y USD", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_CuandoUSDNoEsPositivo_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido(usd: 0m);

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("ARS y USD", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_SinFechaVigencia_DebeValidar()
        {
            await SembrarBaseAsync();
            var precio = CrearPrecioValido();
            precio.FechaVigencia = default;

            var result = await _service.CreateAsync(precio);

            Assert.False(result.Success);
            Assert.Contains("fecha de vigencia", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_EnCampaniaFinalizada_DebeRechazar()
        {
            await SembrarBaseAsync();
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns(4);
            var service = new PrecioGranoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                user.Object);

            var result = await service.CreateAsync(CrearPrecioValido(idCultivo: 2));

            Assert.False(result.Success);
            Assert.Contains("finalizada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DbContext.PreciosGrano);
        }

        [Fact]
        public async Task ValidateAsync_EnCampaniaPlanificadaYEnCurso_EsValido()
        {
            await SembrarBaseAsync();

            var enCurso = await _service.ValidateAsync(CrearPrecioValido(idCampania: 1, idCultivo: 2));
            Assert.True(enCurso.Success, enCurso.ErrorMessage);

            var planificada = await _service.ValidateAsync(CrearPrecioValido(idCampania: 2, idCultivo: 2));
            Assert.True(planificada.Success, planificada.ErrorMessage);

            var finalizada = await _service.ValidateAsync(CrearPrecioValido(idCampania: 4, idCultivo: 2));
            Assert.False(finalizada.Success);
            Assert.Equal("VALIDATION_ERROR", finalizada.ErrorCode);
            Assert.Contains("finalizada", finalizada.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_EnCampaniaPlanificada_EsValido()
        {
            await SembrarBaseAsync();
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdCampaña).Returns(2);
            var service = new PrecioGranoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                user.Object);

            var result = await service.CreateAsync(CrearPrecioValido(idCultivo: 2));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data.IdCampania);
        }

        [Fact]
        public async Task ValidateAsync_CuandoCampaniaNoExisteOEsDeOtraLicencia_DebeRechazar()
        {
            await SembrarBaseAsync();

            var inexistente = await _service.ValidateAsync(CrearPrecioValido(idCampania: 999));
            Assert.False(inexistente.Success);
            Assert.Equal("VALIDATION_ERROR", inexistente.ErrorCode);
            Assert.Contains("campana", inexistente.ErrorMessage.Replace('ñ', 'n'), StringComparison.OrdinalIgnoreCase);

            var ajena = await _service.ValidateAsync(CrearPrecioValido(idCampania: 3));
            Assert.False(ajena.Success);
            Assert.Equal("VALIDATION_ERROR", ajena.ErrorCode);
        }

        [Fact]
        public async Task ValidateAsync_CuandoCultivoNoExisteOEsDeOtraLicencia_DebeRechazar()
        {
            await SembrarBaseAsync();

            var inexistente = await _service.ValidateAsync(CrearPrecioValido(idCultivo: 999));
            Assert.False(inexistente.Success);
            Assert.Equal("VALIDATION_ERROR", inexistente.ErrorCode);

            var ajeno = await _service.ValidateAsync(CrearPrecioValido(idCultivo: 3));
            Assert.False(ajeno.Success);
            Assert.Equal("VALIDATION_ERROR", ajeno.ErrorCode);
        }

        [Fact]
        public async Task ValidateAsync_ConCultivoGlobal_EsValido()
        {
            await SembrarBaseAsync();

            var result = await _service.ValidateAsync(CrearPrecioValido(idCultivo: 1));

            Assert.True(result.Success);
        }

        [Fact]
        public async Task CreateAsync_CuandoDuplicadoEnMismaCampaniaYCultivo_DebeRechazar()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1));

            var result = await _service.CreateAsync(CrearPrecioValido(id: 0, idCampania: 1, idCultivo: 1));

            Assert.False(result.Success);
            Assert.Contains("Ya existe", result.ErrorMessage);
            Assert.Single(DbContext.PreciosGrano);

            var validacion = await _service.ValidateAsync(CrearPrecioValido(id: 0, idCampania: 1, idCultivo: 1));
            Assert.False(validacion.Success);
            Assert.Equal("DUPLICATE", validacion.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_MismoCultivoEnOtraCampania_EsValido()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 2, idCultivo: 1));

            var result = await _service.CreateAsync(CrearPrecioValido(idCampania: 1, idCultivo: 1));

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateAsync_DebeActualizarSoloCamposMutablesYConservarCampaniaYAuditoria()
        {
            await SembrarBaseAsync();
            var original = CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1);
            original.IdLicencia = 1;
            original.RegistrationUser = "usuario_original";
            original.RegistrationDate = TimeHelper.GetArgentinaTime().AddDays(-5);
            await AddTestDataAsync(original);

            var actualizado = new PrecioGrano
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 2,
                IdCultivo = 2,
                IdMoneda = (int)Monedas.DolarOficial,
                PrecioTonelada = 300m,
                PrecioToneladaARS = 450000m,
                PrecioToneladaUSD = 300m,
                FechaVigencia = new DateOnly(2027, 1, 15)
            };

            var result = await _service.UpdateAsync(actualizado);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(1, result.Data.IdCampania);
            Assert.Equal(2, result.Data.IdCultivo);
            Assert.Equal((int)Monedas.DolarOficial, result.Data.IdMoneda);
            Assert.Equal(300m, result.Data.PrecioTonelada);
            Assert.Equal(450000m, result.Data.PrecioToneladaARS);
            Assert.Equal(300m, result.Data.PrecioToneladaUSD);
            Assert.Equal(new DateOnly(2027, 1, 15), result.Data.FechaVigencia);
            Assert.Equal("usuario_original", result.Data.RegistrationUser);
            Assert.Equal(TestUserAuth.UserName, result.Data.ModificationUser);
        }

        [Fact]
        public async Task UpdateAsync_EnCampaniaFinalizada_DebeRechazar()
        {
            await SembrarBaseAsync();
            var original = CrearPrecioValido(id: 10, idCampania: 4, idCultivo: 1, ars: 100000m, usd: 100m);
            original.IdLicencia = 1;
            await AddTestDataAsync(original);

            var cambio = CrearPrecioValido(id: 10, idCampania: 4, idCultivo: 1, ars: 200000m, usd: 200m);

            var result = await _service.UpdateAsync(cambio);

            Assert.False(result.Success);
            Assert.Contains("finalizada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            using (TenantAccessor.BeginSystemScope("verificar precio finalizado intacto"))
            {
                var fila = await DbContext.PreciosGrano.AsNoTracking().SingleAsync(p => p.Id == 10);
                Assert.Equal(100000m, fila.PrecioToneladaARS);
                Assert.Equal(100m, fila.PrecioToneladaUSD);
            }
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExisteOEsDeOtraLicencia()
        {
            await SembrarBaseAsync();
            var ajeno = CrearPrecioValido(id: 2, idCampania: 1, idCultivo: 1);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            var inexistente = await _service.UpdateAsync(CrearPrecioValido(id: 999));
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var cruzado = await _service.UpdateAsync(CrearPrecioValido(id: 2));
            Assert.False(cruzado.Success);
            Assert.Equal("NOT_FOUND", cruzado.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_CuandoMueveCultivoADuplicado_DebeRechazarSinCambios()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1));
            var segundo = CrearPrecioValido(id: 2, idCampania: 1, idCultivo: 2);
            segundo.IdLicencia = 1;
            await AddTestDataAsync(segundo);

            var cambio = CrearPrecioValido(id: 2, idCampania: 1, idCultivo: 1);

            var result = await _service.UpdateAsync(cambio);

            Assert.False(result.Success);
            Assert.Contains("Ya existe", result.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("verificar update rechazado"))
            {
                var fila = await DbContext.PreciosGrano.AsNoTracking().SingleAsync(p => p.Id == 2);
                Assert.Equal(2, fila.IdCultivo);
            }
        }

        [Fact]
        public async Task UpdateAsync_MismoRegistroConMismoCultivo_EsValido()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1));

            var result = await _service.UpdateAsync(CrearPrecioValido(id: 1, precio: 260000m, ars: 260000m, usd: 260m));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(260000m, result.Data.PrecioToneladaARS);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarSoloDeLaLicenciaActual()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1));
            var ajeno = CrearPrecioValido(id: 2);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            var propio = await _service.GetByIdAsync(1);
            Assert.True(propio.Success);
            Assert.Equal(1, propio.Data.Id);

            var cruzado = await _service.GetByIdAsync(2);
            Assert.False(cruzado.Success);
            Assert.Equal("NOT_FOUND", cruzado.ErrorCode);

            var inexistente = await _service.GetByIdAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLaLicenciaActual()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1));
            var ajeno = CrearPrecioValido(id: 2);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            using (TenantAccessor.BeginSystemScope("verificar delete"))
            {
                Assert.False(await DbContext.PreciosGrano.AsNoTracking().AnyAsync(p => p.Id == 1));
                Assert.True(await DbContext.PreciosGrano.AsNoTracking().AnyAsync(p => p.Id == 2));
            }
        }

        [Fact]
        public async Task DeleteAsync_CuandoEsDeOtraLicenciaONoExiste_DebeRetornarNotFound()
        {
            await SembrarBaseAsync();
            var ajeno = CrearPrecioValido(id: 2);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            var cruzado = await _service.DeleteAsync(2);
            Assert.False(cruzado.Success);
            Assert.Equal("NOT_FOUND", cruzado.ErrorCode);

            var inexistente = await _service.DeleteAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_EnCampaniaFinalizada_DebeRechazar()
        {
            await SembrarBaseAsync();
            var finalizado = CrearPrecioValido(id: 10, idCampania: 4, idCultivo: 1);
            finalizado.IdLicencia = 1;
            await AddTestDataAsync(finalizado);

            var result = await _service.DeleteAsync(10);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("finalizada", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            using (TenantAccessor.BeginSystemScope("verificar precio finalizado no borrado"))
            {
                Assert.True(await DbContext.PreciosGrano.AsNoTracking().AnyAsync(p => p.Id == 10));
            }
        }

        [Fact]
        public async Task DeleteAsync_EnCampaniaPlanificadaYEnCurso_EstaPermitido()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1));
            await AddTestDataAsync(CrearPrecioValido(id: 2, idCampania: 2, idCultivo: 1));

            var enCurso = await _service.DeleteAsync(1);
            Assert.True(enCurso.Success, enCurso.ErrorMessage);

            var planificada = await _service.DeleteAsync(2);
            Assert.True(planificada.Success, planificada.ErrorMessage);

            using (TenantAccessor.BeginSystemScope("verificar delete permitido"))
            {
                Assert.Empty(await DbContext.PreciosGrano.AsNoTracking().ToListAsync());
            }
        }

        [Fact]
        public async Task DeleteAsync_CuandoCampaniaDelPrecioNoExiste_DebeRetornarNotFound()
        {
            await SembrarBaseAsync();
            var huerfano = CrearPrecioValido(id: 5, idCampania: 999, idCultivo: 1);
            huerfano.IdLicencia = 1;
            await AddTestDataAsync(huerfano);

            var result = await _service.DeleteAsync(5);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar huerfano intacto"))
            {
                Assert.True(await DbContext.PreciosGrano.AsNoTracking().AnyAsync(p => p.Id == 5));
            }
        }

        [Fact]
        public async Task DeleteAsync_CuandoRepositorioFalla_DebeRetornarDatabaseError()
        {
            var repo = new Mock<IGenericRepository<PrecioGrano>>();
            repo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<PrecioGrano>()).Returns(repo.Object);
            var service = new PrecioGranoService(
                uow.Object,
                NullLogger<ServiceBase<PrecioGrano>>.Instance,
                Mock.Of<IUserContext>());

            var result = await service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllYCreate_UsanCampaniaActivaDeSesionAunqueElClaimSeaOtra()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1, idCampania: 1, idCultivo: 1));
            await AddTestDataAsync(CrearPrecioValido(id: 2, idCampania: 2, idCultivo: 1));
            var userContext = GetService<IUserContext>();
            Assert.Equal(1, userContext.IdCampaña);

            // La campania activa de sesion difiere del claim "Campania" (= 1).
            userContext.SetCampaniaActiva(2);
            var service = GetService<IPrecioGranoService>();
            Assert.Equal(2, userContext.IdCampaña);

            var listado = await service.GetAllByCamapniaAsync();
            Assert.True(listado.Success, listado.ErrorMessage);
            var unico = Assert.Single(listado.Data);
            Assert.Equal(2, unico.Id);
            Assert.Equal(2, unico.IdCampania);

            var creado = await service.CreateAsync(CrearPrecioValido(idCultivo: 2));
            Assert.True(creado.Success, creado.ErrorMessage);
            Assert.Equal(2, creado.Data.IdCampania);

            userContext.SetCampaniaActiva(null);
        }

        [Fact]
        public async Task ExistsAsync_DebeRespetarLaLicencia()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearPrecioValido(id: 1));
            var ajeno = CrearPrecioValido(id: 2);
            ajeno.IdLicencia = 2;
            await AddTestDataAsync(ajeno);

            Assert.True(await _service.ExistsAsync(1));
            Assert.False(await _service.ExistsAsync(2));
            Assert.False(await _service.ExistsAsync(999));
        }
    }
}
