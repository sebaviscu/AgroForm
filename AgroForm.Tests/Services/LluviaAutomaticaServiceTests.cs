using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Globalization;
using System.Net;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class LluviaAutomaticaServiceTests : ServiceTestBase
    {
        // ============================================================
        // Helpers
        // ============================================================

        private static Usuario CrearUsuario(int id, int idLicencia, Roles rol = Roles.Administrador, bool activo = true)
        {
            return new Usuario
            {
                Id = id,
                Nombre = $"Usuario {id}",
                Email = $"usuario{id}@test.com",
                Rol = rol,
                Activo = activo,
                IdLicencia = idLicencia,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static Campo CrearCampo(
            int id,
            int idLicencia,
            double? latitud = -34.6,
            double? longitud = -58.4)
        {
            return new Campo
            {
                Id = id,
                Nombre = $"Campo {id}",
                IdLicencia = idLicencia,
                Latitud = latitud,
                Longitud = longitud,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static Campania CrearCampania(int id, int idLicencia, DateTime inicio, DateTime? fin = null)
        {
            return new Campania
            {
                Id = id,
                Nombre = $"Campaña {id}",
                IdLicencia = idLicencia,
                FechaInicio = inicio,
                FechaFin = fin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static RegistroClima CrearRegistro(
            int id,
            int idLicencia,
            int idCampo,
            DateTime fecha,
            decimal milimetros,
            TipoClima tipo = TipoClima.Lluvia,
            OrigenRegistroClima origen = OrigenRegistroClima.Manual,
            bool confirmado = false,
            int? idCampania = null,
            string? fuente = null,
            string? claveExterna = null)
        {
            return new RegistroClima
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampo = idCampo,
                Fecha = fecha,
                Milimetros = milimetros,
                TipoClima = tipo,
                Origen = origen,
                Confirmado = confirmado,
                IdCampania = idCampania,
                Fuente = fuente,
                ClaveExterna = claveExterna,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static Notificacion CrearNotificacion(
            int id,
            int idUsuario,
            int idLicencia,
            DateTime fecha,
            bool leida = false)
        {
            return new Notificacion
            {
                Id = id,
                IdUsuario = idUsuario,
                IdLicencia = idLicencia,
                Tipo = TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fecha,
                Mensaje = "Aviso de lluvia",
                Leida = leida,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private LluviaAutomaticaService CrearService(
            IOpenMeteoService openMeteo,
            INotificacionService? notificacionService = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new LluviaAutomaticaService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                openMeteo,
                notificacionService ?? GetService<INotificacionService>(),
                TenantAccessor,
                Mock.Of<ILogger<LluviaAutomaticaService>>());
        }

        private static void ConfigurarOpenMeteo(
            Mock<IOpenMeteoService> mock,
            DateTime fecha,
            decimal milimetros)
        {
            mock.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    new List<PrecipitacionDiariaDto>
                    {
                        new() { Fecha = fecha, Milimetros = milimetros }
                    }));
        }

        private async Task<List<RegistroClima>> GetRegistrosAsync()
        {
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert lluvia"))
            {
                return await DbContext.RegistrosClima.AsNoTracking().ToListAsync();
            }
        }

        private async Task<List<Notificacion>> GetNotificacionesAsync()
        {
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert notificaciones"))
            {
                return await DbContext.Notificaciones.AsNoTracking().ToListAsync();
            }
        }

        private static string ClaveExterna(int idCampo, DateTime fecha)
        {
            return $"openmeteo:{idCampo}:{fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        }

        // ============================================================
        // Alta de registros automáticos
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_CampoConLluvia_CreaRegistroAutomaticoConCamposExactosYCampania()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var fecha = hoy.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearCampania(5, 1, fecha.AddDays(-30), fecha.AddDays(30)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(fecha, result.Data.FechaDesde);
            Assert.Equal(fecha, result.Data.FechaHasta);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal(1, registro.IdCampo);
            Assert.Equal(5, registro.IdCampania);
            Assert.Equal(fecha, registro.Fecha);
            Assert.Equal(12.4m, registro.Milimetros);
            Assert.Equal(TipoClima.Lluvia, registro.TipoClima);
            Assert.Equal(OrigenRegistroClima.Automatico, registro.Origen);
            Assert.Equal("Open-Meteo", registro.Fuente);
            Assert.Equal(ClaveExterna(1, fecha), registro.ClaveExterna);
            Assert.False(registro.Confirmado);
            Assert.Null(registro.Observaciones);

            openMeteo.Verify(s => s.ObtenerPrecipitacionDiariaAsync(
                -34.6, -58.4, fecha, fecha, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcesarDiaAsync_SinCampaniaParaLaFecha_CreaRegistroConIdCampaniaNull()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            // Campaña que no cubre la fecha
            await AddTestDataAsync(CrearCampania(5, 1, fecha.AddDays(10), fecha.AddDays(40)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 5.2m);

            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Null(registro.IdCampania);
            Assert.Equal(5.2m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_EligeCampaniaMasRecienteQueContieneLaFecha()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearCampania(5, 1, fecha.AddDays(-60), fecha.AddDays(30)));
            await AddTestDataAsync(CrearCampania(6, 1, fecha.AddDays(-10), null));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 3.1m);
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(6, registro.IdCampania);
        }

        [Fact]
        public async Task ProcesarDiaAsync_RedondeaMilimetrosAUnDecimal()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.45m);
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(12.5m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_SinLluviaOMenorAUmbral_NoCreaRegistroNiAviso()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0.05m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(1, result.Data.SinLluvia);
            Assert.Equal(0, result.Data.NotificacionesCreadas);
            Assert.Empty(await GetRegistrosAsync());
            Assert.Empty(await GetNotificacionesAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_OpenMeteoSinDatoParaLaFecha_IncrementaErroresYNoCreaRegistro()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    new List<PrecipitacionDiariaDto>()));
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.SinLluvia);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_CampoSinCoordenadas_SeOmiteSinLlamarApi()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: null, longitud: -58.4));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -34.6, longitud: null));

            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(0, result.Data.CamposProcesados);
            Assert.Equal(2, result.Data.OmitidosSinCoordenadas);
            Assert.Equal(0, result.Data.RegistrosCreados);
            openMeteo.Verify(s => s.ObtenerPrecipitacionDiariaAsync(
                It.IsAny<double>(), It.IsAny<double>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        // ============================================================
        // Precedencia manual y confirmación
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_RegistroManualExistente_OmiteSinModificarNiNotificar()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha.AddHours(10), 5m, TipoClima.Lluvia, OrigenRegistroClima.Manual,
                confirmado: true, idCampania: 1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.OmitidosPorManual);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.NotificacionesCreadas);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(10, registro.Id);
            Assert.Equal(5m, registro.Milimetros);
            Assert.Equal(OrigenRegistroClima.Manual, registro.Origen);
            Assert.Empty(await GetNotificacionesAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_AutomaticoNoConfirmado_ActualizaMilimetrosSinDuplicar()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.44m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.RegistrosCreados);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(10, registro.Id);
            Assert.Equal(12.4m, registro.Milimetros);
            Assert.Equal(OrigenRegistroClima.Automatico, registro.Origen);
            Assert.Equal("Open-Meteo", registro.Fuente);
            Assert.Equal(ClaveExterna(1, fecha), registro.ClaveExterna);
            Assert.False(registro.Confirmado);
        }

        [Fact]
        public async Task ProcesarDiaAsync_AutomaticoMismaFechaSinClaveCoincidente_SeActualizaSinDuplicar()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha.AddHours(4), 3m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: "clave-anterior"));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 6.6m);
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(10, registro.Id);
            Assert.Equal(6.6m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ApiSinLluviaSobreAutomaticoNoConfirmado_EliminaPorCorreccion()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.SinLluvia);
            Assert.Empty(await GetRegistrosAsync());

            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.True(notificacion.Leida);
        }

        [Fact]
        public async Task ProcesarDiaAsync_AutomaticoConfirmado_NoSeModificaNiElimina()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: true, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);
            var service = CrearService(openMeteo.Object);

            // Act: la API informa 0 pero está confirmado
            var primera = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(primera.Success);
            Assert.Equal(1, primera.Data.OmitidosConfirmados);
            Assert.Equal(0, primera.Data.RegistrosEliminadosPorCorreccion);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
            Assert.True(registro.Confirmado);

            // Act: la API informa otro valor y tampoco debe modificarlo
            openMeteo.Reset();
            ConfigurarOpenMeteo(openMeteo, fecha, 15m);
            var segunda = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(segunda.Success);
            Assert.Equal(1, segunda.Data.OmitidosConfirmados);
            Assert.Equal(0, segunda.Data.RegistrosActualizados);
            registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
        }

        // ============================================================
        // Idempotencia y avisos
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_ReintentoMismoDia_NoDuplicaRegistrosNiAvisos()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);
            var service = CrearService(openMeteo.Object);

            // Act
            var primera = await service.ProcesarDiaAsync(fecha, notificar: true);
            var segunda = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(primera.Success);
            Assert.Equal(1, primera.Data.RegistrosCreados);
            Assert.Equal(1, primera.Data.NotificacionesCreadas);

            Assert.True(segunda.Success);
            Assert.Equal(0, segunda.Data.RegistrosCreados);
            Assert.Equal(0, segunda.Data.RegistrosActualizados);
            Assert.Equal(0, segunda.Data.NotificacionesCreadas);

            Assert.Single(await GetRegistrosAsync());
            Assert.Single(await GetNotificacionesAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_CorrigeCampoAEliminado_ActualizaMensajeDelAvisoSinDuplicar()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 10m);
            var service = CrearService(openMeteo.Object);

            var primera = await service.ProcesarDiaAsync(fecha, notificar: true);
            Assert.Equal(2, primera.Data.RegistrosCreados);
            Assert.Equal(1, primera.Data.NotificacionesCreadas);

            // El campo 2 ya no informa lluvia: se elimina su automático y se actualiza el aviso.
            openMeteo.Reset();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    var mm = lat == -35.1 ? 0m : 10m;
                    return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                        new List<PrecipitacionDiariaDto>
                        {
                            new() { Fecha = fecha, Milimetros = mm }
                        }));
                });

            var segunda = await service.ProcesarDiaAsync(fecha, notificar: true);

            Assert.True(segunda.Success);
            Assert.Equal(1, segunda.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, segunda.Data.NotificacionesCreadas);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(1, registro.IdCampo);

            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.Contains("1 campo", notificacion.Mensaje ?? string.Empty);
            Assert.DoesNotContain("2 campos", notificacion.Mensaje ?? string.Empty);
        }

        [Fact]
        public async Task ProcesarDiaAsync_VariosCamposMismaLicencia_CreaUnSoloAvisoPorAdministrador()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearCampo(2, 1));
            await AddTestDataAsync(CrearUsuario(10, 1, Roles.Administrador, activo: true));
            await AddTestDataAsync(CrearUsuario(11, 1, Roles.Operador, activo: true));
            await AddTestDataAsync(CrearUsuario(12, 1, Roles.Administrador, activo: false));
            await AddTestDataAsync(CrearUsuario(13, 2, Roles.Administrador, activo: true));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.CamposProcesados);
            Assert.Equal(2, result.Data.RegistrosCreados);
            Assert.Equal(1, result.Data.NotificacionesCreadas);

            var notificaciones = await GetNotificacionesAsync();
            var notificacion = Assert.Single(notificaciones);
            Assert.Equal(10, notificacion.IdUsuario);
            Assert.Equal(1, notificacion.IdLicencia);
            Assert.Equal(TipoNotificacion.LluviaAutomatica, notificacion.Tipo);
            Assert.Equal(fecha, notificacion.FechaReferencia);
            Assert.False(notificacion.Leida);
            Assert.Contains("2 campos", notificacion.Mensaje ?? string.Empty);
            Assert.Contains(
                fecha.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("es-AR")),
                notificacion.Mensaje ?? string.Empty);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ConDosAdministradores_CreaUnAvisoPorCadaAdministrador()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearUsuario(10, 1, Roles.Administrador, activo: true));
            await AddTestDataAsync(CrearUsuario(11, 1, Roles.Administrador, activo: true));
            await AddTestDataAsync(CrearUsuario(12, 1, Roles.Operador, activo: true));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 8.3m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.NotificacionesCreadas);
            var notificaciones = await GetNotificacionesAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.Equal(new[] { 10, 11 }, notificaciones.Select(n => n.IdUsuario).OrderBy(i => i).ToArray());
            Assert.DoesNotContain(notificaciones, n => n.IdUsuario == 12);
        }

        [Fact]
        public async Task ProcesarDiaAsync_SinAdministradores_GuardaRegistrosSinNotificar()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearUsuario(11, 1, Roles.Operador, activo: true));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 8.3m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.NotificacionesCreadas);
            Assert.Single(await GetRegistrosAsync());
            Assert.Empty(await GetNotificacionesAsync());
        }

        // ============================================================
        // Licencias, alcance y generación de avisos por rango
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_ConIdLicencia_FiltraCamposDeOtraLicencia()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 2, latitud: -35.1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, idLicencia: 1, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal(1, registro.IdCampo);

            openMeteo.Verify(s => s.ObtenerPrecipitacionDiariaAsync(
                -34.1, It.IsAny<double>(), fecha, fecha, It.IsAny<CancellationToken>()), Times.Once);
            openMeteo.Verify(s => s.ObtenerPrecipitacionDiariaAsync(
                -35.1, It.IsAny<double>(), fecha, fecha, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcesarDiaAsync_DosLicencias_CadaRegistroYAvisoQuedaEnSuLicencia()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearCampo(2, 2));
            await AddTestDataAsync(CrearCampania(5, 1, fecha.AddDays(-10), fecha.AddDays(10)));
            await AddTestDataAsync(CrearCampania(6, 2, fecha.AddDays(-10), fecha.AddDays(10)));
            await AddTestDataAsync(CrearUsuario(10, 1));
            await AddTestDataAsync(CrearUsuario(11, 2));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 9.9m);
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.CamposProcesados);
            Assert.Equal(2, result.Data.RegistrosCreados);
            Assert.Equal(2, result.Data.NotificacionesCreadas);

            var registros = await GetRegistrosAsync();
            Assert.Equal(2, registros.Count);
            var registro1 = Assert.Single(registros, r => r.IdLicencia == 1);
            var registro2 = Assert.Single(registros, r => r.IdLicencia == 2);
            Assert.Equal(1, registro1.IdCampo);
            Assert.Equal(5, registro1.IdCampania);
            Assert.Equal(2, registro2.IdCampo);
            Assert.Equal(6, registro2.IdCampania);

            var notificaciones = await GetNotificacionesAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.Contains(notificaciones, n => n.IdLicencia == 1 && n.IdUsuario == 10);
            Assert.Contains(notificaciones, n => n.IdLicencia == 2 && n.IdUsuario == 11);

            // Fuera del scope de sistema, la licencia del test (1) no ve datos de la licencia 2.
            DbContext.ChangeTracker.Clear();
            var registrosVisibles = await DbContext.RegistrosClima.AsNoTracking().ToListAsync();
            Assert.Single(registrosVisibles);
            Assert.Equal(1, registrosVisibles[0].IdLicencia);

            var notificacionesVisibles = await DbContext.Notificaciones.AsNoTracking().ToListAsync();
            Assert.Single(notificacionesVisibles);
            Assert.Equal(1, notificacionesVisibles[0].IdLicencia);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ErrorOpenMeteoEnUnCampo_ContinuaConElResto()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    if (lat == -34.1)
                    {
                        return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                            "API caída", "OPENMETEO_ERROR"));
                    }

                    return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                        new List<PrecipitacionDiariaDto>
                        {
                            new() { Fecha = fecha, Milimetros = 7.5m }
                        }));
                });
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(1, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(2, registro.IdCampo);
            Assert.Equal(7.5m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ExcepcionOpenMeteoEnUnCampo_ContinuaConElResto()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    if (lat == -34.1)
                        throw new InvalidOperationException("fallo simulado");

                    return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                        new List<PrecipitacionDiariaDto>
                        {
                            new() { Fecha = fecha, Milimetros = 4.2m }
                        }));
                });
            var service = CrearService(openMeteo.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(1, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(2, registro.IdCampo);
        }

        [Fact]
        public async Task ProcesarRangoAsync_SinNotificarPorDefecto_CreaRegistrosSinAvisosYConTrueSiCrea()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var hasta = hoy.AddDays(-1);
            var desde = hoy.AddDays(-3);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    new List<PrecipitacionDiariaDto>
                    {
                        new() { Fecha = desde, Milimetros = 5m },
                        new() { Fecha = hasta, Milimetros = 8m }
                    }));
            var service = CrearService(openMeteo.Object);

            // Act: por defecto el rango no notifica
            var sinNotificar = await service.ProcesarRangoAsync(desde, hasta);

            // Assert
            Assert.True(sinNotificar.Success);
            Assert.Equal(desde, sinNotificar.Data.FechaDesde);
            Assert.Equal(hasta, sinNotificar.Data.FechaHasta);
            Assert.Equal(1, sinNotificar.Data.CamposProcesados);
            Assert.Equal(2, sinNotificar.Data.RegistrosCreados);
            Assert.Equal(0, sinNotificar.Data.NotificacionesCreadas);
            Assert.Empty(await GetNotificacionesAsync());
            Assert.Equal(2, (await GetRegistrosAsync()).Count);

            // Act: con notificar=true crea un aviso por día lluvioso
            var conNotificar = await service.ProcesarRangoAsync(desde, hasta, notificar: true);

            // Assert
            Assert.True(conNotificar.Success);
            Assert.Equal(0, conNotificar.Data.RegistrosCreados);
            Assert.Equal(0, conNotificar.Data.RegistrosActualizados);
            Assert.Equal(2, conNotificar.Data.NotificacionesCreadas);
            var notificaciones = await GetNotificacionesAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.Contains(notificaciones, n => n.FechaReferencia == desde);
            Assert.Contains(notificaciones, n => n.FechaReferencia == hasta);
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoCrearAvisosFalla_IncrementaErroresYNoAborta()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var notificacion = new Mock<INotificacionService>();
            notificacion.Setup(s => s.CrearAvisosLluviaAsync(
                    It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<int>.Failure("No se pudo crear el aviso.", "DATABASE_ERROR"));

            var service = CrearService(openMeteo.Object, notificacion.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.NotificacionesCreadas);
            Assert.Single(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoCrearAvisosLanzaExcepcion_IncrementaErroresYNoAborta()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var notificacion = new Mock<INotificacionService>();
            notificacion.Setup(s => s.CrearAvisosLluviaAsync(
                    It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("fallo simulado"));

            var service = CrearService(openMeteo.Object, notificacion.Object);

            // Act
            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.NotificacionesCreadas);
            Assert.Single(await GetRegistrosAsync());
        }

        // ============================================================
        // Validación de fechas
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_FechaHoyOFutura_DevuelveValidationError()
        {
            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);
            var hoy = TimeHelper.GetArgentinaTime().Date;

            var hoyResult = await service.ProcesarDiaAsync(hoy);
            var futuroResult = await service.ProcesarDiaAsync(hoy.AddDays(1));

            Assert.False(hoyResult.Success);
            Assert.Equal("VALIDATION_ERROR", hoyResult.ErrorCode);
            Assert.Equal("Solo se pueden procesar días cerrados.", hoyResult.ErrorMessage);

            Assert.False(futuroResult.Success);
            Assert.Equal("VALIDATION_ERROR", futuroResult.ErrorCode);
            Assert.Equal("Solo se pueden procesar días cerrados.", futuroResult.ErrorMessage);

            openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProcesarRangoAsync_RangoInvertidoFuturoOMayorA92Dias_DevuelveValidationError()
        {
            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var ayer = hoy.AddDays(-1);

            var invertido = await service.ProcesarRangoAsync(ayer, ayer.AddDays(-1));
            var futuro = await service.ProcesarRangoAsync(hoy.AddDays(-2), hoy);
            var excedido = await service.ProcesarRangoAsync(ayer.AddDays(-93), ayer);

            Assert.False(invertido.Success);
            Assert.Equal("VALIDATION_ERROR", invertido.ErrorCode);

            Assert.False(futuro.Success);
            Assert.Equal("VALIDATION_ERROR", futuro.ErrorCode);
            Assert.Equal("Solo se pueden procesar días cerrados.", futuro.ErrorMessage);

            Assert.False(excedido.Success);
            Assert.Equal("VALIDATION_ERROR", excedido.ErrorCode);

            openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProcesarDiaAsync_FechaHoyMenos93_DevuelveValidationErrorYNoLlamaApi()
        {
            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);
            var hoy = TimeHelper.GetArgentinaTime().Date;

            var result = await service.ProcesarDiaAsync(hoy.AddDays(-93));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("La fecha 'desde' no puede ser anterior a 92 días atrás.", result.ErrorMessage);
            openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProcesarRangoAsync_RangoDe92DiasInclusivos_SeProcesa()
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-92);
            var hasta = hoy.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var datos = new List<PrecipitacionDiariaDto>();
            for (var fecha = desde; fecha <= hasta; fecha = fecha.AddDays(1))
            {
                datos.Add(new PrecipitacionDiariaDto { Fecha = fecha, Milimetros = 0m });
            }

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(datos));
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarRangoAsync(desde, hasta);

            Assert.True(result.Success);
            Assert.Equal(desde, result.Data.FechaDesde);
            Assert.Equal(hasta, result.Data.FechaHasta);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(92, result.Data.SinLluvia);
            Assert.Equal(0, result.Data.Errores);

            openMeteo.Verify(s => s.ObtenerPrecipitacionDiariaAsync(
                -34.6, -58.4, desde, hasta, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcesarRangoAsync_RangoDe93DiasInclusivos_DevuelveValidationError()
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-93);
            var hasta = hoy.AddDays(-1);
            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarRangoAsync(desde, hasta);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El rango de fechas no puede superar los 92 días.", result.ErrorMessage);
            openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProcesarDiaAsync_FechaAusenteConAutomaticoNoConfirmado_ConservaRegistroYAviso()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    new List<PrecipitacionDiariaDto>()));
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.SinLluvia);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
            Assert.Equal(OrigenRegistroClima.Automatico, registro.Origen);

            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.False(notificacion.Leida);
        }

        [Fact]
        public async Task ProcesarDiaAsync_DataNullDeOpenMeteo_IncrementaErroresSinCrear()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(null!));
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_UmbralCrudo_CreaDesde0p1YRedondea0p14()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));
            await AddTestDataAsync(CrearCampo(3, 1, latitud: -36.1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    var mm = lat switch
                    {
                        -34.1 => 0.05m,
                        -35.1 => 0.1m,
                        _ => 0.14m
                    };
                    return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                        new List<PrecipitacionDiariaDto>
                        {
                            new() { Fecha = fecha, Milimetros = mm }
                        }));
                });
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.SinLluvia);
            Assert.Equal(2, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            var registros = await GetRegistrosAsync();
            Assert.Equal(2, registros.Count);
            var desde01 = Assert.Single(registros, r => r.IdCampo == 2);
            var desde014 = Assert.Single(registros, r => r.IdCampo == 3);
            Assert.Equal(0.1m, desde01.Milimetros);
            Assert.Equal(0.1m, desde014.Milimetros);
            Assert.DoesNotContain(registros, r => r.IdCampo == 1);
        }

        [Fact]
        public async Task ProcesarDiaAsync_Tope999p9_CreaYValorMayorEsError()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    var mm = lat == -34.1 ? 999.9m : 999.95m;
                    return Task.FromResult(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                        new List<PrecipitacionDiariaDto>
                        {
                            new() { Fecha = fecha, Milimetros = mm }
                        }));
                });
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(1, result.Data.RegistrosCreados);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(1, registro.IdCampo);
            Assert.Equal(999.9m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_MayorA999p9ConAutomatico_ConservaRegistroYAviso()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 999.95m);
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.RegistrosActualizados);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);

            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.False(notificacion.Leida);
        }

        [Fact]
        public async Task ProcesarDiaAsync_EliminaPorCorreccionConNotificarTrueYCountCero_SincronizaAvisos()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.NotificacionesCreadas);
            Assert.Empty(await GetRegistrosAsync());
            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.True(notificacion.Leida);
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoSincronizarAvisosLanza_NoAborta()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);

            var notificacion = new Mock<INotificacionService>();
            notificacion.Setup(s => s.SincronizarAvisosLluviaAsync(
                    It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("fallo sync"));

            var service = CrearService(openMeteo.Object, notificacion.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.Errores);
            notificacion.Verify(s => s.SincronizarAvisosLluviaAsync(
                1, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcesarDiaAsync_CampoSinLicencia_SeOmiteConErrorSinLlamarApi()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("seed campo sin licencia"))
            {
                await DbContext.Campos.AddAsync(new Campo
                {
                    Id = 99,
                    Nombre = "Campo sin licencia",
                    Latitud = -34.6,
                    Longitud = -58.4
                });
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();

            var openMeteo = new Mock<IOpenMeteoService>();
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(0, result.Data.CamposProcesados);
            openMeteo.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProcesarRangoAsync_CuandoRepositorioLanza_DevuelveDatabaseError()
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>()).Throws(new InvalidOperationException("boom"));
            var service = new LluviaAutomaticaService(
                uow.Object,
                Mock.Of<IOpenMeteoService>(),
                Mock.Of<INotificacionService>(),
                TenantAccessor,
                Mock.Of<ILogger<LluviaAutomaticaService>>());

            var result = await service.ProcesarDiaAsync(
                TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                notificar: false);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo procesar la lluvia automática.", result.ErrorMessage);
        }

        [Fact]
        public async Task ProcesarRangoAsync_IntegracionConOpenMeteoServiceReal_AplicaLimitesYRedondeo()
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-3);
            var hasta = hoy.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var json = $$"""
            {
              "daily": {
                "time": [
                  "{{desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}",
                  "{{hoy.AddDays(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}",
                  "{{hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}"
                ],
                "precipitation_sum": [0.05, 0.1, 999.95]
              }
            }
            """;

            var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                }));
            var openMeteoService = new OpenMeteoService(
                new StubHttpClientFactory(handler),
                NullLogger<OpenMeteoService>.Instance);
            var service = CrearService(openMeteoService);

            var result = await service.ProcesarRangoAsync(desde, hasta, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(1, result.Data.SinLluvia);
            Assert.Equal(1, result.Data.Errores);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(hoy.AddDays(-2), registro.Fecha);
            Assert.Equal(0.1m, registro.Milimetros);
            Assert.Equal(OrigenRegistroClima.Automatico, registro.Origen);
            Assert.Contains(handler.RequestUris, uri => uri.AbsoluteUri.Contains("past_days=3"));
        }

        // ============================================================
        // Colisiones concurrentes de ClaveExterna
        // ============================================================

        private static DbUpdateException CrearDbUpdateException(string mensajeInterno)
        {
            return new DbUpdateException("Error al guardar cambios.", new Exception(mensajeInterno));
        }

        private async Task<OperationResult<ResumenLluviaAutomaticaDto>> ProcesarDiaConSaveQueLanzaAsync(
            DbUpdateException excepcion,
            bool exponerContexto = true)
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var realUow = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkConFallos(realUow, exponerContexto ? realUow.Context : null, excepcion);
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            return await service.ProcesarDiaAsync(fecha, notificar: false);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionConcurrenteClaveExterna_ContinuaYGuardaRestoDeCampos()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1, latitud: -34.1));
            await AddTestDataAsync(CrearCampo(2, 1, latitud: -35.1));
            await AddTestDataAsync(CrearUsuario(10, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var realUow = GetService<IUnitOfWork>();
            var colision = CrearDbUpdateException(
                "Cannot insert duplicate key row in object 'dbo.RegistrosClima' with unique index 'UX_RegistrosClima_ClaveExterna'.");
            var uow = new UnitOfWorkConFallos(realUow, realUow.Context, colision);
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            var result = await service.ProcesarDiaAsync(fecha, notificar: true);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.CamposProcesados);
            Assert.Equal(1, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            Assert.Equal(1, result.Data.NotificacionesCreadas);
            Assert.Empty(DbContext.ChangeTracker.Entries<RegistroClima>()
                .Where(e => e.State == EntityState.Added)
                .ToList());

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(2, registro.IdCampo);
            Assert.Equal(12.4m, registro.Milimetros);

            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.Contains("1 campo", notificacion.Mensaje ?? string.Empty);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionClaveExternaPorDuplicateKey_ContinuaSinContarCreado()
        {
            var result = await ProcesarDiaConSaveQueLanzaAsync(
                CrearDbUpdateException("duplicate key value violates unique constraint"));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionClaveExternaPorUniqueConstraintConInnerNull_ContinuaSinError()
        {
            var result = await ProcesarDiaConSaveQueLanzaAsync(
                new DbUpdateException("UNIQUE constraint failed: RegistrosClima.ClaveExterna"));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionClaveExternaConContextNull_NoFalla()
        {
            var result = await ProcesarDiaConSaveQueLanzaAsync(
                CrearDbUpdateException("UNIQUE constraint failed: RegistrosClima.ClaveExterna"),
                exponerContexto: false);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task ProcesarDiaAsync_DbUpdateExceptionNoUnica_DevuelveDatabaseError()
        {
            var result = await ProcesarDiaConSaveQueLanzaAsync(
                CrearDbUpdateException("The INSERT statement conflicted with the FOREIGN KEY constraint FK_RegistrosClima_Campo."));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo procesar la lluvia automática.", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionUnicaEnActualizacion_NoCuentaActualizado()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var realUow = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkConFallos(
                realUow,
                realUow.Context,
                CrearDbUpdateException("UNIQUE constraint failed: UX_RegistrosClima_ClaveExterna"));
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.Errores);
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ColisionUnicaEnEliminacion_NoCuentaEliminadoNiSincronizaAvisos()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);

            var realUow = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkConFallos(
                realUow,
                realUow.Context,
                CrearDbUpdateException("UNIQUE constraint failed: UX_RegistrosClima_ClaveExterna"));
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.Errores);

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.False(notificacion.Leida);
        }

        // ============================================================
        // Conflictos de concurrencia y cancelación
        // ============================================================

        [Fact]
        public async Task ProcesarDiaAsync_ConflictoConcurrenciaEnAlta_NoCuentaCreadoNiDejaTracking()
        {
            var result = await ProcesarDiaConSaveQueLanzaAsync(
                new DbUpdateConcurrencyException("conflicto de concurrencia"));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Equal(0, result.Data.Errores);
            Assert.Empty(DbContext.ChangeTracker.Entries<RegistroClima>().ToList());
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_ConflictoConcurrenciaEnActualizacion_NoCuentaActualizadoNiPisa()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 12.4m);

            var realUow = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkConFallos(
                realUow,
                realUow.Context,
                new DbUpdateConcurrencyException("conflicto de concurrencia"));
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosActualizados);
            Assert.Equal(0, result.Data.Errores);
            Assert.Empty(DbContext.ChangeTracker.Entries<RegistroClima>().ToList());
            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
        }

        [Fact]
        public async Task ProcesarDiaAsync_ConflictoConcurrenciaEnEliminacion_NoCuentaEliminadoNiMarcaAviso()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));
            await AddTestDataAsync(CrearRegistro(
                10, 1, 1, fecha, 5m, TipoClima.Lluvia, OrigenRegistroClima.Automatico,
                confirmado: false, idCampania: 1, fuente: "Open-Meteo", claveExterna: ClaveExterna(1, fecha)));
            await AddTestDataAsync(CrearNotificacion(20, 1, 1, fecha, leida: false));

            var openMeteo = new Mock<IOpenMeteoService>();
            ConfigurarOpenMeteo(openMeteo, fecha, 0m);

            var realUow = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkConFallos(
                realUow,
                realUow.Context,
                new DbUpdateConcurrencyException("conflicto de concurrencia"));
            var service = CrearService(openMeteo.Object, unitOfWork: uow);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.RegistrosEliminadosPorCorreccion);
            Assert.Equal(0, result.Data.Errores);
            Assert.Empty(DbContext.ChangeTracker.Entries<RegistroClima>().ToList());

            var registro = Assert.Single(await GetRegistrosAsync());
            Assert.Equal(5m, registro.Milimetros);
            var notificacion = Assert.Single(await GetNotificacionesAsync());
            Assert.False(notificacion.Leida);
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoOpenMeteoLanzaCancelacionConTokenCancelado_PropagaOperationCanceledException()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            using var cts = new CancellationTokenSource();
            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .Returns((double lat, double lon, DateTime d, DateTime h, CancellationToken ct) =>
                {
                    cts.Cancel();
                    return Task.FromException<OperationResult<List<PrecipitacionDiariaDto>>>(
                        new OperationCanceledException(cts.Token));
                });
            var service = CrearService(openMeteo.Object);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.ProcesarDiaAsync(fecha, notificar: false, cancellationToken: cts.Token));
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoOpenMeteoLanzaCancelacionNoSolicitada_RegistraErrorPorCampo()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(CrearCampo(1, 1));

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(),
                    It.IsAny<double>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException("timeout no solicitado"));
            var service = CrearService(openMeteo.Object);

            var result = await service.ProcesarDiaAsync(fecha, notificar: false);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal(1, result.Data.CamposProcesados);
            Assert.Equal(0, result.Data.RegistrosCreados);
            Assert.Empty(await GetRegistrosAsync());
        }

        [Fact]
        public async Task ProcesarDiaAsync_CuandoRepositorioLanzaCancelacionNoSolicitada_DevuelveDatabaseError()
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>())
                .Throws(new OperationCanceledException("cancelación no solicitada"));
            var service = new LluviaAutomaticaService(
                uow.Object,
                Mock.Of<IOpenMeteoService>(),
                Mock.Of<INotificacionService>(),
                TenantAccessor,
                Mock.Of<ILogger<LluviaAutomaticaService>>());

            var result = await service.ProcesarDiaAsync(
                TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                notificar: false);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo procesar la lluvia automática.", result.ErrorMessage);
        }

        private sealed class UnitOfWorkConFallos : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly DbContext? _context;
            private readonly Queue<Exception> _saveExceptions = new();

            public UnitOfWorkConFallos(IUnitOfWork inner, DbContext? context, params Exception[] saveExceptions)
            {
                _inner = inner;
                _context = context;

                foreach (var exception in saveExceptions)
                    _saveExceptions.Enqueue(exception);
            }

            public DbContext Context => _context!;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                if (_saveExceptions.Count > 0)
                {
                    var exception = _saveExceptions.Dequeue();
                    return Task.FromException<int>(exception);
                }

                return _inner.SaveAsync();
            }
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

            public StubHttpMessageHandler(
                Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            {
                _responder = responder;
            }

            public List<Uri> RequestUris { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequestUris.Add(request.RequestUri!);
                return _responder(request, cancellationToken);
            }
        }

        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;

            public StubHttpClientFactory(HttpMessageHandler handler)
            {
                _handler = handler;
            }

            public HttpClient CreateClient(string name)
            {
                return new HttpClient(_handler, disposeHandler: false);
            }
        }
    }
}
