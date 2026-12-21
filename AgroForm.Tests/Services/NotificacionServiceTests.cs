using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class NotificacionServiceTests : ServiceTestBase
    {
        private readonly NotificacionService _service;
        private static readonly DateTime Fecha = new(2026, 12, 20);

        public NotificacionServiceTests()
        {
            _service = new NotificacionService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static Usuario CrearUsuario(int id, int? idLicencia, Roles rol = Roles.Administrador, bool activo = true)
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

        private static Campo CrearCampo(int id, int idLicencia, string nombre)
        {
            return new Campo
            {
                Id = id,
                Nombre = nombre,
                IdLicencia = idLicencia,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static Notificacion CrearNotificacion(
            int id,
            int idUsuario,
            int idLicencia,
            DateTime fecha,
            string? mensaje = "Aviso",
            bool leida = false,
            DateTime? fechaLeida = null,
            TipoNotificacion tipo = TipoNotificacion.LluviaAutomatica)
        {
            return new Notificacion
            {
                Id = id,
                IdUsuario = idUsuario,
                IdLicencia = idLicencia,
                Tipo = tipo,
                FechaReferencia = fecha,
                Mensaje = mensaje,
                Leida = leida,
                FechaLeida = fechaLeida,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private static RegistroClima CrearRegistro(
            int id,
            int idLicencia,
            int idCampo,
            DateTime fecha,
            TipoClima tipo,
            decimal milimetros,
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
                TipoClima = tipo,
                Milimetros = milimetros,
                Origen = origen,
                Confirmado = confirmado,
                IdCampania = idCampania,
                Fuente = fuente,
                ClaveExterna = claveExterna,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };
        }

        private async Task SembrarUsuariosAsync(params Usuario[] usuarios)
        {
            foreach (var usuario in usuarios)
                await AddTestDataAsync(usuario);
        }

        private async Task SembrarCamposAsync(params Campo[] campos)
        {
            foreach (var campo in campos)
                await AddTestDataAsync(campo);
        }

        private async Task SembrarNotificacionesAsync(params Notificacion[] notificaciones)
        {
            foreach (var notificacion in notificaciones)
                await AddTestDataAsync(notificacion);
        }

        private async Task SembrarRegistrosAsync(params RegistroClima[] registros)
        {
            foreach (var registro in registros)
                await AddTestDataAsync(registro);
        }

        private sealed class UnitOfWorkFakeSaveFalla : IUnitOfWork
        {
            private readonly AppDbContext _context;
            private readonly bool _exponerContexto;
            private readonly Exception _excepcionSave;

            public int LlamadasSave { get; private set; }

            public UnitOfWorkFakeSaveFalla(
                AppDbContext context,
                bool exponerContexto = true,
                Exception? excepcionSave = null)
            {
                _context = context;
                _exponerContexto = exponerContexto;
                _excepcionSave = excepcionSave ?? new DbUpdateException(
                    "Error al guardar.",
                    new Exception("Violación del índice único 'UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia'."));
            }

            public Microsoft.EntityFrameworkCore.DbContext Context => _exponerContexto ? _context : null!;

            public IGenericRepository<T> Repository<T>() where T : class => new GenericRepository<T>(_context);

            public Task<int> SaveAsync()
            {
                LlamadasSave++;
                return Task.FromException<int>(_excepcionSave);
            }
        }

        private static NotificacionService CrearServiceConRepositorioNotificacionQueFalla()
        {
            var repoNotificacion = new Mock<IGenericRepository<Notificacion>>();
            repoNotificacion.Setup(r => r.Query()).Throws(new InvalidOperationException("fallo simulado"));

            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Notificacion>()).Returns(repoNotificacion.Object);

            return new NotificacionService(
                uow.Object,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                Mock.Of<IUserContext>());
        }

        // ============================================================
        // CrearAvisosLluviaAsync
        // ============================================================

        [Fact]
        public async Task CrearAvisosLluviaAsync_CreaUnaNotificacionPorAdministradorActivoDeLaLicencia()
        {
            await SembrarUsuariosAsync(
                CrearUsuario(10, 1, Roles.Administrador, activo: true),
                CrearUsuario(11, 1, Roles.Administrador, activo: false),
                CrearUsuario(12, 1, Roles.Operador, activo: true),
                CrearUsuario(13, 1, Roles.SuperAdmin, activo: true),
                CrearUsuario(14, 2, Roles.Administrador, activo: true));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await _service.CrearAvisosLluviaAsync(1, Fecha.AddHours(15), 3);

                Assert.True(result.Success);
                Assert.Equal(1, result.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificacion = Assert.Single(await DbContext.Notificaciones.ToListAsync());
                Assert.Equal(1, notificacion.IdLicencia);
                Assert.Equal(10, notificacion.IdUsuario);
                Assert.Equal(TipoNotificacion.LluviaAutomatica, notificacion.Tipo);
                Assert.Equal(Fecha.Date, notificacion.FechaReferencia);
                Assert.Equal("Se registraron lluvias automáticas en 3 campos el 20/12/2026.", notificacion.Mensaje);
                Assert.False(notificacion.Leida);
                Assert.Null(notificacion.FechaLeida);
                Assert.NotNull(notificacion.RegistrationDate);
                Assert.Equal(TestUserAuth.UserName, notificacion.RegistrationUser);
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_ConVariosAdministradores_CreaUnaPorCadaUno()
        {
            await SembrarUsuariosAsync(
                CrearUsuario(10, 1),
                CrearUsuario(11, 1));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await _service.CrearAvisosLluviaAsync(1, Fecha, 5);

                Assert.True(result.Success);
                Assert.Equal(2, result.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificaciones = await DbContext.Notificaciones.ToListAsync();
                Assert.Equal(2, notificaciones.Count);
                Assert.All(notificaciones, n => Assert.Equal(1, n.IdLicencia));
                Assert.Equal(new[] { 10, 11 }, notificaciones.Select(n => n.IdUsuario).OrderBy(id => id).ToArray());
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_SinAdministradoresActivos_DevuelveCero()
        {
            await SembrarUsuariosAsync(
                CrearUsuario(11, 1, Roles.Administrador, activo: false),
                CrearUsuario(12, 1, Roles.Operador, activo: true),
                CrearUsuario(13, 2, Roles.Administrador, activo: true));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await _service.CrearAvisosLluviaAsync(1, Fecha, 3);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.Empty(await DbContext.Notificaciones.ToListAsync());
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_CantidadUnoOMenor_UsaMensajeSingular()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await _service.CrearAvisosLluviaAsync(1, Fecha, 0);

                Assert.True(result.Success);
                Assert.Equal(1, result.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificacion = Assert.Single(await DbContext.Notificaciones.ToListAsync());
                Assert.Equal("Se registró una lluvia automática en 1 campo el 20/12/2026.", notificacion.Mensaje);
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_ReintentoMismoDia_ReutilizaAvisoYActualizaMensaje()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var primera = await _service.CrearAvisosLluviaAsync(1, Fecha, 1);
                Assert.True(primera.Success);
                Assert.Equal(1, primera.Data);

                var segunda = await _service.CrearAvisosLluviaAsync(1, Fecha, 2);
                Assert.True(segunda.Success);
                Assert.Equal(0, segunda.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificacion = Assert.Single(await DbContext.Notificaciones.ToListAsync());
                Assert.Equal("Se registraron lluvias automáticas en 2 campos el 20/12/2026.", notificacion.Mensaje);
                Assert.False(notificacion.Leida);
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_SiYaEstabaLeida_ActualizaMensajeYNoReseteaLeida()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));
            var fechaLeida = new DateTime(2026, 12, 20, 8, 0, 0);
            await SembrarNotificacionesAsync(
                CrearNotificacion(50, 10, 1, Fecha.Date, "Mensaje viejo", leida: true, fechaLeida: fechaLeida));

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await _service.CrearAvisosLluviaAsync(1, Fecha, 4);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificacion = Assert.Single(await DbContext.Notificaciones.ToListAsync());
                Assert.Equal(50, notificacion.Id);
                Assert.Equal("Se registraron lluvias automáticas en 4 campos el 20/12/2026.", notificacion.Mensaje);
                Assert.True(notificacion.Leida);
                Assert.Equal(fechaLeida, notificacion.FechaLeida);
            }
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_CuandoFallaRepositorio_DevuelveDatabaseError()
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Notificacion>()).Returns(new Mock<IGenericRepository<Notificacion>>().Object);
            uow.Setup(u => u.Repository<Usuario>()).Throws(new InvalidOperationException("fallo simulado"));

            var service = new NotificacionService(
                uow.Object,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                Mock.Of<IUserContext>());

            var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_ColisionIndiceUnico_DevuelveSuccessYDescartaCambiosDeNotificaciones()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1), CrearUsuario(11, 1));
            await SembrarNotificacionesAsync(
                CrearNotificacion(50, 10, 1, Fecha, "Mensaje viejo"),
                CrearNotificacion(51, 99, 1, Fecha.AddDays(-5), "No relacionado"));
            DbContext.ChangeTracker.Clear();

            // Dejamos trackeadas una notificación existente (se modificará antes del fallo)
            // y otra no relacionada (Unchanged) para cubrir todos los estados del limpiado.
            var existente = await DbContext.Notificaciones.FirstAsync(n => n.Id == 50);
            await DbContext.Notificaciones.FirstAsync(n => n.Id == 51);

            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: true);
            var service = new NotificacionService(
                uow,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            Assert.Equal(1, uow.LlamadasSave);
            Assert.Equal("Mensaje viejo", existente.Mensaje);
            Assert.Equal(EntityState.Detached, DbContext.Entry(existente).State);

            var entradas = DbContext.ChangeTracker.Entries<Notificacion>().ToList();
            Assert.DoesNotContain(entradas, e => e.State == EntityState.Added);
            Assert.DoesNotContain(entradas, e => e.State == EntityState.Modified);
            var noRelacionada = entradas.Single(e => e.Entity.Id == 51);
            Assert.Equal(EntityState.Unchanged, noRelacionada.State);

            using (TenantAccessor.BeginSystemScope("assert"))
            {
                var notificaciones = await DbContext.Notificaciones.ToListAsync();
                Assert.Equal(2, notificaciones.Count);
                Assert.Equal("Mensaje viejo", notificaciones.Single(n => n.Id == 50).Mensaje);
                Assert.DoesNotContain(notificaciones, n => n.IdUsuario == 11);
            }
        }

        [Theory]
        [InlineData("Violación del índice único 'UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia'.")]
        [InlineData("duplicate key value violates unique constraint")]
        [InlineData("UNIQUE constraint failed: Notificaciones.IdLicencia, Notificaciones.IdUsuario")]
        public async Task CrearAvisosLluviaAsync_ColisionUnicaReconocidaPorMensaje_DevuelveSuccess(string mensaje)
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));
            DbContext.ChangeTracker.Clear();

            var excepcion = new DbUpdateException("Error al guardar.", new Exception(mensaje));
            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: true, excepcionSave: excepcion);
            var service = new NotificacionService(
                uow,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            Assert.Equal(1, uow.LlamadasSave);
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_ColisionUnicaEnMensajeExterno_DevuelveSuccess()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));
            DbContext.ChangeTracker.Clear();

            var excepcion = new DbUpdateException(
                "UNIQUE constraint failed: Notificaciones.IdLicencia, Notificaciones.IdUsuario, Notificaciones.Tipo, Notificaciones.FechaReferencia");
            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: true, excepcionSave: excepcion);
            var service = new NotificacionService(
                uow,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            Assert.Equal(1, uow.LlamadasSave);
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_DbUpdateExceptionNoUnica_DevuelveDatabaseError()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));
            DbContext.ChangeTracker.Clear();

            var excepcion = new DbUpdateException(
                "Error al guardar.",
                new Exception("The INSERT statement conflicted with the FOREIGN KEY constraint 'FK_Notificaciones_Usuarios'."));
            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: true, excepcionSave: excepcion);
            var logger = new Mock<ILogger<ServiceBase<Notificacion>>>();
            var service = new NotificacionService(uow, logger.Object, GetService<IUserContext>());

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

                Assert.False(result.Success);
                Assert.Equal("DATABASE_ERROR", result.ErrorCode);
                Assert.Equal("Ocurrió un problema al registrar los avisos de lluvia.", result.ErrorMessage);
            }

            Assert.Equal(1, uow.LlamadasSave);
            logger.Verify(
                l => l.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task CrearAvisosLluviaAsync_ColisionSinContextoDisponible_DevuelveSuccess()
        {
            await SembrarUsuariosAsync(CrearUsuario(10, 1));
            DbContext.ChangeTracker.Clear();

            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: false);
            var service = new NotificacionService(
                uow,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var result = await service.CrearAvisosLluviaAsync(1, Fecha, 2);

                Assert.True(result.Success);
                Assert.Equal(0, result.Data);
            }

            Assert.Equal(1, uow.LlamadasSave);
        }

        // ============================================================
        // GetPendientesAsync
        // ============================================================

        [Fact]
        public async Task GetPendientesAsync_DevuelveSoloPropiasNoLeidasConCantidadYOrdena()
        {
            var dia1 = Fecha.AddDays(-1);
            var dia2 = Fecha;
            var dia3 = Fecha.AddDays(1);
            var dia4 = Fecha.AddDays(-2);

            await SembrarRegistrosAsync(
                // dia2 lic1: dos automáticos de lluvia, un manual y un granizo automático
                CrearRegistro(1, 1, 1, dia2, TipoClima.Lluvia, 10, OrigenRegistroClima.Automatico),
                CrearRegistro(2, 1, 2, dia2, TipoClima.Lluvia, 5, OrigenRegistroClima.Automatico),
                CrearRegistro(3, 1, 3, dia2, TipoClima.Lluvia, 7, OrigenRegistroClima.Manual),
                CrearRegistro(4, 1, 4, dia2, TipoClima.Granizo, 0, OrigenRegistroClima.Automatico),
                // dia1 lic1: un automático
                CrearRegistro(5, 1, 1, dia1, TipoClima.Lluvia, 2, OrigenRegistroClima.Automatico),
                // dia3 lic1: solo manual -> sin pendientes
                CrearRegistro(6, 1, 1, dia3, TipoClima.Lluvia, 3, OrigenRegistroClima.Manual),
                // dia4 lic1: auto lluvia para la notificación del día 18
                CrearRegistro(7, 1, 1, dia4, TipoClima.Lluvia, 1, OrigenRegistroClima.Automatico),
                // dia2 lic2: auto lluvia para la notificación de otra licencia
                CrearRegistro(8, 2, 1, dia2, TipoClima.Lluvia, 4, OrigenRegistroClima.Automatico));

            await SembrarNotificacionesAsync(
                CrearNotificacion(100, 1, 1, dia1, "Día 19"),
                CrearNotificacion(101, 1, 1, dia2, "Día 20"),
                CrearNotificacion(102, 1, 1, dia3, "Día 21 sin pendientes"),
                CrearNotificacion(103, 1, 1, dia1, "Leída", leida: true, fechaLeida: dia1.AddHours(9)),
                CrearNotificacion(104, 2, 1, dia2, "Otro usuario"),
                CrearNotificacion(105, 1, 2, dia2, "Otra licencia"),
                CrearNotificacion(106, 1, 1, dia4, "Día 18"));

            var result = await _service.GetPendientesAsync();

            Assert.True(result.Success);
            Assert.Equal(3, result.Data.Count);
            Assert.Equal(101, result.Data[0].Id);
            Assert.Equal(dia2, result.Data[0].FechaReferencia);
            Assert.Equal("Día 20", result.Data[0].Mensaje);
            Assert.Equal(2, result.Data[0].CantidadCampos);
            Assert.Equal(100, result.Data[1].Id);
            Assert.Equal("Día 19", result.Data[1].Mensaje);
            Assert.Equal(1, result.Data[1].CantidadCampos);
            Assert.Equal(106, result.Data[2].Id);
            Assert.Equal("Día 18", result.Data[2].Mensaje);
            Assert.Equal(1, result.Data[2].CantidadCampos);

            DbContext.ChangeTracker.Clear();
            var notifDia3 = await DbContext.Notificaciones.FirstAsync(n => n.Id == 102);
            Assert.True(notifDia3.Leida);
            Assert.NotNull(notifDia3.FechaLeida);
            var notifLeida = await DbContext.Notificaciones.FirstAsync(n => n.Id == 103);
            Assert.Equal(dia1.AddHours(9), notifLeida.FechaLeida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 100)).Leida);
        }

        [Fact]
        public async Task GetPendientesAsync_SinAvisos_DevuelveListaVacia()
        {
            var result = await _service.GetPendientesAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetPendientesAsync_CuandoFallaRepositorio_DevuelveDatabaseError()
        {
            var service = CrearServiceConRepositorioNotificacionQueFalla();

            var result = await service.GetPendientesAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // GetAvisoLluviaAsync
        // ============================================================

        [Fact]
        public async Task GetAvisoLluviaAsync_DevuelveItemsConDatosYGranizo()
        {
            await SembrarCamposAsync(
                CrearCampo(1, 1, "Zeta"),
                CrearCampo(2, 1, "Alfa"),
                CrearCampo(3, 1, "SinLluvia"),
                CrearCampo(4, 2, "OtraLicencia"));

            await SembrarRegistrosAsync(
                CrearRegistro(10, 1, 1, Fecha.AddHours(9), TipoClima.Lluvia, 12.5m, OrigenRegistroClima.Automatico, confirmado: false),
                CrearRegistro(11, 1, 2, Fecha.AddHours(10), TipoClima.Lluvia, 3.2m, OrigenRegistroClima.Automatico, confirmado: true),
                CrearRegistro(12, 1, 2, Fecha, TipoClima.Lluvia, 8m, OrigenRegistroClima.Manual),
                CrearRegistro(13, 1, 1, Fecha.AddDays(1), TipoClima.Lluvia, 2m, OrigenRegistroClima.Automatico),
                CrearRegistro(14, 2, 4, Fecha, TipoClima.Lluvia, 6m, OrigenRegistroClima.Automatico),
                CrearRegistro(15, 1, 1, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Manual),
                CrearRegistro(16, 1, 2, Fecha.AddDays(1), TipoClima.Granizo, 0m, OrigenRegistroClima.Manual),
                CrearRegistro(17, 2, 4, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Automatico));

            await SembrarNotificacionesAsync(CrearNotificacion(200, 1, 1, Fecha, "Aviso día 20"));

            var result = await _service.GetAvisoLluviaAsync(200);

            Assert.True(result.Success);
            var aviso = result.Data;
            Assert.Equal(200, aviso.Id);
            Assert.Equal(200, aviso.IdNotificacion);
            Assert.Equal(Fecha, aviso.FechaReferencia);
            Assert.Equal("Aviso día 20", aviso.Mensaje);
            Assert.Equal(2, aviso.Items.Count);

            var alfa = aviso.Items[0];
            Assert.Equal(11, alfa.IdRegistroClima);
            Assert.Equal(2, alfa.IdCampo);
            Assert.Equal("Alfa", alfa.CampoNombre);
            Assert.Equal(Fecha.AddHours(10), alfa.Fecha);
            Assert.Equal(3.2m, alfa.Milimetros);
            Assert.True(alfa.Confirmado);
            Assert.False(alfa.HuboGranizo);

            var zeta = aviso.Items[1];
            Assert.Equal(10, zeta.IdRegistroClima);
            Assert.Equal(1, zeta.IdCampo);
            Assert.Equal("Zeta", zeta.CampoNombre);
            Assert.Equal(12.5m, zeta.Milimetros);
            Assert.False(zeta.Confirmado);
            Assert.True(zeta.HuboGranizo);
        }

        [Fact]
        public async Task GetAvisoLluviaAsync_AvisoAjenoOInexistente_DevuelveNotFound()
        {
            await SembrarNotificacionesAsync(
                CrearNotificacion(200, 2, 1, Fecha, "Ajeno mismo tenant"),
                CrearNotificacion(201, 1, 2, Fecha, "Ajeno otra licencia"));

            var inexistente = await _service.GetAvisoLluviaAsync(999);
            var ajeno = await _service.GetAvisoLluviaAsync(200);
            var otraLicencia = await _service.GetAvisoLluviaAsync(201);

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(otraLicencia.Success);
            Assert.Equal("NOT_FOUND", otraLicencia.ErrorCode);
        }

        [Fact]
        public async Task GetAvisoLluviaAsync_SinItems_MarcaLeidaYDevuelveVacio()
        {
            await SembrarNotificacionesAsync(CrearNotificacion(210, 1, 1, Fecha, "Sin items"));
            await SembrarRegistrosAsync(CrearRegistro(20, 1, 1, Fecha, TipoClima.Lluvia, 2m, OrigenRegistroClima.Manual));

            var result = await _service.GetAvisoLluviaAsync(210);

            Assert.True(result.Success);
            Assert.Empty(result.Data.Items);

            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 210);
            Assert.True(notificacion.Leida);
            Assert.NotNull(notificacion.FechaLeida);
        }

        [Fact]
        public async Task GetAvisoLluviaAsync_SinItemsYYaLeida_DevuelveVacioSinSobrescribirFechaLeida()
        {
            var fechaLeida = new DateTime(2026, 12, 20, 8, 30, 0);
            await SembrarNotificacionesAsync(
                CrearNotificacion(211, 1, 1, Fecha, "Ya leída", leida: true, fechaLeida: fechaLeida));

            var result = await _service.GetAvisoLluviaAsync(211);

            Assert.True(result.Success);
            Assert.Empty(result.Data.Items);

            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 211);
            Assert.Equal(fechaLeida, notificacion.FechaLeida);
        }

        [Fact]
        public async Task GetAvisoLluviaAsync_CuandoFallaRepositorio_DevuelveDatabaseError()
        {
            var service = CrearServiceConRepositorioNotificacionQueFalla();

            var result = await service.GetAvisoLluviaAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task NotificacionDeOtroTipo_MismoUsuario_DevuelveNotFoundYSinEfectos()
        {
            await SembrarCamposAsync(CrearCampo(1, 1, "Campo 1"));
            await SembrarRegistrosAsync(
                CrearRegistro(30, 1, 1, Fecha, TipoClima.Lluvia, 10m, OrigenRegistroClima.Automatico, confirmado: false));
            await SembrarNotificacionesAsync(
                CrearNotificacion(120, 1, 1, Fecha, "Otro tipo confirmar", tipo: (TipoNotificacion)99),
                CrearNotificacion(220, 1, 1, Fecha, "Otro tipo aviso", tipo: (TipoNotificacion)99),
                CrearNotificacion(320, 1, 1, Fecha, "Otro tipo marcar", tipo: (TipoNotificacion)99));

            var aviso = await _service.GetAvisoLluviaAsync(220);
            var confirmar = await _service.ConfirmarLluviaAsync(new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 120,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 30, Milimetros = 10m, HuboGranizo = false }
                }
            });
            var marcar = await _service.MarcarLeidaAsync(320);

            Assert.False(aviso.Success);
            Assert.Equal("NOT_FOUND", aviso.ErrorCode);
            Assert.False(confirmar.Success);
            Assert.Equal("NOT_FOUND", confirmar.ErrorCode);
            Assert.False(marcar.Success);
            Assert.Equal("NOT_FOUND", marcar.ErrorCode);

            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.RegistrosClima.FirstAsync(r => r.Id == 30)).Confirmado);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 120)).Leida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 220)).Leida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 320)).Leida);
        }

        // ============================================================
        // ConfirmarLluviaAsync
        // ============================================================

        private async Task SembrarEscenarioConfirmacionAsync()
        {
            await SembrarCamposAsync(
                CrearCampo(1, 1, "Campo 1"),
                CrearCampo(2, 1, "Campo 2"),
                CrearCampo(5, 2, "Campo Otra Licencia"));

            await SembrarRegistrosAsync(
                CrearRegistro(1, 1, 1, Fecha, TipoClima.Lluvia, 10.0m, OrigenRegistroClima.Automatico, confirmado: false, idCampania: 5, fuente: "Open-Meteo", claveExterna: "openmeteo:1:2026-12-20"),
                CrearRegistro(2, 1, 2, Fecha, TipoClima.Lluvia, 4.6m, OrigenRegistroClima.Automatico, confirmado: false, idCampania: 7, fuente: "Open-Meteo", claveExterna: "openmeteo:2:2026-12-20"),
                CrearRegistro(3, 1, 1, Fecha, TipoClima.Lluvia, 1.0m, OrigenRegistroClima.Manual),
                CrearRegistro(14, 2, 5, Fecha, TipoClima.Lluvia, 6.0m, OrigenRegistroClima.Automatico));

            await SembrarNotificacionesAsync(
                CrearNotificacion(100, 1, 1, Fecha, "Aviso"),
                CrearNotificacion(101, 2, 1, Fecha, "Aviso otro admin"),
                CrearNotificacion(102, 3, 1, Fecha.AddDays(-1), "Aviso otro día"),
                CrearNotificacion(103, 4, 2, Fecha, "Aviso otra licencia"));
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_SinCambios_MarcaConfirmadoYConservaAutomaticoYLeeAvisosDelGrupo()
        {
            await SembrarEscenarioConfirmacionAsync();
            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.0m, HuboGranizo = false },
                    new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = false }
                }
            };

            var result = await _service.ConfirmarLluviaAsync(request);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.RegistrosConfirmados);
            Assert.Equal(0, result.Data.RegistrosModificados);
            Assert.Equal(0, result.Data.GranizoCreado);
            Assert.Equal(0, result.Data.GranizoEliminado);

            DbContext.ChangeTracker.Clear();
            var r1 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 1);
            var r2 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 2);
            Assert.True(r1.Confirmado);
            Assert.True(r2.Confirmado);
            Assert.Equal(OrigenRegistroClima.Automatico, r1.Origen);
            Assert.Equal(OrigenRegistroClima.Automatico, r2.Origen);
            Assert.Equal("Open-Meteo", r1.Fuente);
            Assert.Equal("openmeteo:1:2026-12-20", r1.ClaveExterna);
            Assert.Equal("Open-Meteo", r2.Fuente);
            Assert.Equal("openmeteo:2:2026-12-20", r2.ClaveExterna);
            Assert.Equal(10.0m, r1.Milimetros);
            Assert.Equal(4.6m, r2.Milimetros);
            Assert.Equal(5, r1.IdCampania);
            Assert.Equal(7, r2.IdCampania);
            Assert.False((await DbContext.RegistrosClima.FirstAsync(r => r.Id == 3)).Confirmado);

            var notif100 = await DbContext.Notificaciones.FirstAsync(n => n.Id == 100);
            Assert.True(notif100.Leida);
            Assert.NotNull(notif100.FechaLeida);
            var notif101 = await DbContext.Notificaciones.FirstAsync(n => n.Id == 101);
            Assert.True(notif101.Leida);
            Assert.NotNull(notif101.FechaLeida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 102)).Leida);

            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 103)).Leida);
            }
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_AvisoYaConfirmadoSinCambios_SePuedeVolverAConfirmar()
        {
            await SembrarEscenarioConfirmacionAsync();
            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.0m, HuboGranizo = false },
                    new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = false }
                }
            };

            var primera = await _service.ConfirmarLluviaAsync(request);
            Assert.True(primera.Success);

            var segunda = await _service.ConfirmarLluviaAsync(request);
            Assert.True(segunda.Success);
            Assert.Equal(2, segunda.Data.RegistrosConfirmados);
            Assert.Equal(0, segunda.Data.RegistrosModificados);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_ConMilimetrosModificados_ConvierteSoloModificadoAManual()
        {
            await SembrarEscenarioConfirmacionAsync();
            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.04m, HuboGranizo = false },
                    new() { IdRegistroClima = 2, Milimetros = 5.25m, HuboGranizo = false }
                }
            };

            var result = await _service.ConfirmarLluviaAsync(request);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.RegistrosConfirmados);
            Assert.Equal(1, result.Data.RegistrosModificados);
            Assert.Equal(0, result.Data.GranizoCreado);
            Assert.Equal(0, result.Data.GranizoEliminado);

            DbContext.ChangeTracker.Clear();
            var r1 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 1);
            Assert.Equal(10.0m, r1.Milimetros);
            Assert.Equal(OrigenRegistroClima.Automatico, r1.Origen);
            Assert.Equal("Open-Meteo", r1.Fuente);
            Assert.Equal("openmeteo:1:2026-12-20", r1.ClaveExterna);
            Assert.True(r1.Confirmado);

            var r2 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 2);
            Assert.Equal(5.3m, r2.Milimetros);
            Assert.Equal(OrigenRegistroClima.Manual, r2.Origen);
            Assert.Null(r2.Fuente);
            Assert.Null(r2.ClaveExterna);
            Assert.Equal(7, r2.IdCampania);
            Assert.True(r2.Confirmado);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_HuboGranizoCreaUnRegistroPorCampoYNoDuplicaSiYaExiste()
        {
            await SembrarEscenarioConfirmacionAsync();
            await SembrarRegistrosAsync(
                CrearRegistro(50, 1, 1, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Manual, confirmado: true));

            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.0m, HuboGranizo = true },
                    new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = true }
                }
            };

            var result = await _service.ConfirmarLluviaAsync(request);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.RegistrosConfirmados);
            Assert.Equal(0, result.Data.RegistrosModificados);
            Assert.Equal(1, result.Data.GranizoCreado);
            Assert.Equal(0, result.Data.GranizoEliminado);

            DbContext.ChangeTracker.Clear();
            var granizos = await DbContext.RegistrosClima.Where(r => r.TipoClima == TipoClima.Granizo).ToListAsync();
            Assert.Equal(2, granizos.Count);

            var existente = granizos.Single(g => g.Id == 50);
            Assert.Equal(1, existente.IdCampo);

            var creado = granizos.Single(g => g.Id != 50);
            Assert.Equal(1, creado.IdLicencia);
            Assert.Equal(2, creado.IdCampo);
            Assert.Equal(7, creado.IdCampania);
            Assert.Equal(Fecha.Date, creado.Fecha);
            Assert.Equal(TipoClima.Granizo, creado.TipoClima);
            Assert.Equal(0m, creado.Milimetros);
            Assert.Equal(OrigenRegistroClima.Manual, creado.Origen);
            Assert.Null(creado.Fuente);
            Assert.Null(creado.ClaveExterna);
            Assert.True(creado.Confirmado);
            Assert.Equal("Granizo confirmado desde aviso de lluvia automática", creado.Observaciones);
            Assert.NotNull(creado.RegistrationDate);
            Assert.Equal(TestUserAuth.UserName, creado.RegistrationUser);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_SinGranizoEliminaSoloLosDelCampoYFecha()
        {
            await SembrarEscenarioConfirmacionAsync();
            await SembrarRegistrosAsync(
                CrearRegistro(60, 1, 1, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Manual),
                CrearRegistro(61, 1, 1, Fecha.AddHours(12), TipoClima.Granizo, 0m, OrigenRegistroClima.Automatico),
                CrearRegistro(62, 1, 1, Fecha.AddDays(1), TipoClima.Granizo, 0m, OrigenRegistroClima.Manual),
                CrearRegistro(63, 1, 2, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Manual),
                CrearRegistro(64, 2, 5, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Manual));

            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.0m, HuboGranizo = false },
                    new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = true }
                }
            };

            var result = await _service.ConfirmarLluviaAsync(request);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data.GranizoCreado);
            Assert.Equal(2, result.Data.GranizoEliminado);

            DbContext.ChangeTracker.Clear();
            var restantes = await DbContext.RegistrosClima
                .Where(r => r.TipoClima == TipoClima.Granizo)
                .Select(r => r.Id)
                .OrderBy(id => id)
                .ToListAsync();
            Assert.Equal(new[] { 62, 63 }, restantes);

            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.NotNull(await DbContext.RegistrosClima.FirstOrDefaultAsync(r => r.Id == 64));
            }
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_RequestInvalido_DevuelveValidationError()
        {
            var resultNull = await _service.ConfirmarLluviaAsync(null!);
            Assert.False(resultNull.Success);
            Assert.Equal("VALIDATION_ERROR", resultNull.ErrorCode);

            var resultItemsNull = await _service.ConfirmarLluviaAsync(
                new ConfirmarLluviaRequestDto { IdNotificacion = 100, Items = null });
            Assert.False(resultItemsNull.Success);
            Assert.Equal("VALIDATION_ERROR", resultItemsNull.ErrorCode);

            var resultItemsVacios = await _service.ConfirmarLluviaAsync(
                new ConfirmarLluviaRequestDto { IdNotificacion = 100, Items = new List<ConfirmarLluviaItemDto>() });
            Assert.False(resultItemsVacios.Success);
            Assert.Equal("VALIDATION_ERROR", resultItemsVacios.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_AvisoAjenoOInexistente_DevuelveNotFound()
        {
            await SembrarEscenarioConfirmacionAsync();
            var items = new List<ConfirmarLluviaItemDto>
            {
                new() { IdRegistroClima = 1, Milimetros = 10m, HuboGranizo = false },
                new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = false }
            };

            var inexistente = await _service.ConfirmarLluviaAsync(
                new ConfirmarLluviaRequestDto { IdNotificacion = 999, Items = items });
            var ajeno = await _service.ConfirmarLluviaAsync(
                new ConfirmarLluviaRequestDto { IdNotificacion = 101, Items = items });
            var otraLicencia = await _service.ConfirmarLluviaAsync(
                new ConfirmarLluviaRequestDto { IdNotificacion = 103, Items = items });

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(otraLicencia.Success);
            Assert.Equal("NOT_FOUND", otraLicencia.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_ItemsInvalidos_NoModificaNada()
        {
            await SembrarEscenarioConfirmacionAsync();
            await SembrarRegistrosAsync(
                CrearRegistro(15, 1, 1, Fecha.AddDays(1), TipoClima.Lluvia, 3.0m, OrigenRegistroClima.Automatico));

            var invalidos = new List<ConfirmarLluviaRequestDto>
            {
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto> { null! }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto> { new() { IdRegistroClima = 0, Milimetros = 5m } }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto>
                    {
                        new() { IdRegistroClima = 1, Milimetros = 10m },
                        new() { IdRegistroClima = 1, Milimetros = 10m }
                    }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto> { new() { IdRegistroClima = 1, Milimetros = 10m } }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto>
                    {
                        new() { IdRegistroClima = 1, Milimetros = 10m },
                        new() { IdRegistroClima = 2, Milimetros = 4.6m },
                        new() { IdRegistroClima = 3, Milimetros = 1m }
                    }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto> { new() { IdRegistroClima = 14, Milimetros = 6m } }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto> { new() { IdRegistroClima = 15, Milimetros = 3m } }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto>
                    {
                        new() { IdRegistroClima = 1, Milimetros = 10m },
                        new() { IdRegistroClima = 2, Milimetros = 0m }
                    }
                },
                new()
                {
                    IdNotificacion = 100,
                    Items = new List<ConfirmarLluviaItemDto>
                    {
                        new() { IdRegistroClima = 1, Milimetros = 1000m },
                        new() { IdRegistroClima = 2, Milimetros = 4.6m }
                    }
                }
            };

            foreach (var request in invalidos)
            {
                var result = await _service.ConfirmarLluviaAsync(request);
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            }

            DbContext.ChangeTracker.Clear();
            var r1 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 1);
            var r2 = await DbContext.RegistrosClima.FirstAsync(r => r.Id == 2);
            Assert.False(r1.Confirmado);
            Assert.False(r2.Confirmado);
            Assert.Equal(OrigenRegistroClima.Automatico, r1.Origen);
            Assert.Equal(OrigenRegistroClima.Automatico, r2.Origen);
            Assert.Equal(10.0m, r1.Milimetros);
            Assert.Equal(4.6m, r2.Milimetros);
            Assert.Empty(await DbContext.RegistrosClima.Where(r => r.TipoClima == TipoClima.Granizo).ToListAsync());
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 100)).Leida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 101)).Leida);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_CuandoFallaRepositorio_DevuelveDatabaseError()
        {
            var service = CrearServiceConRepositorioNotificacionQueFalla();
            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 1,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 5m }
                }
            };

            var result = await service.ConfirmarLluviaAsync(request);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarLluviaAsync_CuandoFallaSaveAsync_DevuelveDatabaseError()
        {
            await SembrarEscenarioConfirmacionAsync();
            DbContext.ChangeTracker.Clear();

            var uow = new UnitOfWorkFakeSaveFalla(DbContext, exponerContexto: true);
            var service = new NotificacionService(
                uow,
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());

            var request = new ConfirmarLluviaRequestDto
            {
                IdNotificacion = 100,
                Items = new List<ConfirmarLluviaItemDto>
                {
                    new() { IdRegistroClima = 1, Milimetros = 10.0m, HuboGranizo = false },
                    new() { IdRegistroClima = 2, Milimetros = 4.6m, HuboGranizo = false }
                }
            };

            var result = await service.ConfirmarLluviaAsync(request);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al confirmar los datos de lluvia.", result.ErrorMessage);
            Assert.Equal(1, uow.LlamadasSave);

            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.RegistrosClima.FirstAsync(r => r.Id == 1)).Confirmado);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 100)).Leida);
        }

        // ============================================================
        // MarcarLeidaAsync
        // ============================================================

        [Fact]
        public async Task MarcarLeidaAsync_Propia_MarcaLeidaConFecha()
        {
            await SembrarNotificacionesAsync(CrearNotificacion(300, 1, 1, Fecha, "Aviso"));
            var antes = TimeHelper.GetArgentinaTime();

            var result = await _service.MarcarLeidaAsync(300);

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 300);
            Assert.True(notificacion.Leida);
            Assert.NotNull(notificacion.FechaLeida);
            Assert.True(notificacion.FechaLeida!.Value >= antes);
        }

        [Fact]
        public async Task MarcarLeidaAsync_YaLeida_NoFallaNiSobrescribeFechaLeida()
        {
            var fechaLeida = new DateTime(2026, 12, 20, 8, 0, 0);
            await SembrarNotificacionesAsync(
                CrearNotificacion(301, 1, 1, Fecha, "Aviso", leida: true, fechaLeida: fechaLeida));

            var result = await _service.MarcarLeidaAsync(301);

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 301);
            Assert.Equal(fechaLeida, notificacion.FechaLeida);
        }

        [Fact]
        public async Task MarcarLeidaAsync_AvisoAjenoOInexistente_DevuelveNotFoundSinTocar()
        {
            await SembrarNotificacionesAsync(
                CrearNotificacion(310, 2, 1, Fecha, "Otro usuario"),
                CrearNotificacion(311, 1, 2, Fecha, "Otra licencia"));

            var inexistente = await _service.MarcarLeidaAsync(999);
            var ajeno = await _service.MarcarLeidaAsync(310);
            var otraLicencia = await _service.MarcarLeidaAsync(311);

            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(otraLicencia.Success);
            Assert.Equal("NOT_FOUND", otraLicencia.ErrorCode);

            DbContext.ChangeTracker.Clear();
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 310)).Leida);
            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 311)).Leida);
            }
        }

        [Fact]
        public async Task MarcarLeidaAsync_CuandoFallaRepositorio_DevuelveDatabaseError()
        {
            var service = CrearServiceConRepositorioNotificacionQueFalla();

            var result = await service.MarcarLeidaAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // SincronizarAvisosLluviaAsync
        // ============================================================

        [Fact]
        public async Task SincronizarAvisosLluviaAsync_SinLluviaAutomatica_MarcaLeidasLasPendientes()
        {
            var fechaLeida = new DateTime(2026, 12, 20, 8, 0, 0);
            await SembrarNotificacionesAsync(
                CrearNotificacion(400, 1, 1, Fecha, "Pendiente"),
                CrearNotificacion(401, 2, 1, Fecha, "Ya leída", leida: true, fechaLeida: fechaLeida),
                CrearNotificacion(402, 3, 1, Fecha.AddDays(-1), "Otro día"),
                CrearNotificacion(403, 4, 2, Fecha, "Otra licencia"));

            await SembrarRegistrosAsync(
                CrearRegistro(1, 1, 1, Fecha, TipoClima.Lluvia, 5m, OrigenRegistroClima.Manual),
                CrearRegistro(2, 1, 1, Fecha.AddDays(1), TipoClima.Lluvia, 5m, OrigenRegistroClima.Automatico),
                CrearRegistro(3, 1, 1, Fecha, TipoClima.Granizo, 0m, OrigenRegistroClima.Automatico));

            await _service.SincronizarAvisosLluviaAsync(1, Fecha);

            DbContext.ChangeTracker.Clear();
            var pendiente = await DbContext.Notificaciones.FirstAsync(n => n.Id == 400);
            Assert.True(pendiente.Leida);
            Assert.NotNull(pendiente.FechaLeida);
            Assert.Equal(fechaLeida, (await DbContext.Notificaciones.FirstAsync(n => n.Id == 401)).FechaLeida);
            Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 402)).Leida);

            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.False((await DbContext.Notificaciones.FirstAsync(n => n.Id == 403)).Leida);
            }
        }

        [Fact]
        public async Task SincronizarAvisosLluviaAsync_SinLluviaAutomaticaSinPendientes_NoCambiaNada()
        {
            await SembrarNotificacionesAsync(
                CrearNotificacion(410, 1, 1, Fecha, "Ya leída", leida: true, fechaLeida: Fecha));

            await _service.SincronizarAvisosLluviaAsync(1, Fecha);

            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 410);
            Assert.True(notificacion.Leida);
            Assert.Equal(Fecha, notificacion.FechaLeida);
        }

        [Fact]
        public async Task SincronizarAvisosLluviaAsync_ConLluviaAutomatica_ActualizaMensajeYPreservaLeida()
        {
            var fechaLeida = new DateTime(2026, 12, 20, 8, 0, 0);
            var mensajeEsperado = "Se registraron lluvias automáticas en 2 campos el 20/12/2026.";

            await SembrarNotificacionesAsync(
                CrearNotificacion(420, 1, 1, Fecha, "Viejo", leida: false),
                CrearNotificacion(421, 2, 1, Fecha, mensajeEsperado, leida: true, fechaLeida: fechaLeida),
                CrearNotificacion(422, 3, 1, Fecha.AddDays(-1), "Otro día"),
                CrearNotificacion(423, 4, 2, Fecha, "Otra licencia"));

            await SembrarRegistrosAsync(
                CrearRegistro(10, 1, 1, Fecha, TipoClima.Lluvia, 5m, OrigenRegistroClima.Automatico),
                CrearRegistro(11, 1, 2, Fecha, TipoClima.Lluvia, 7m, OrigenRegistroClima.Automatico),
                CrearRegistro(12, 1, 3, Fecha, TipoClima.Lluvia, 9m, OrigenRegistroClima.Manual));

            await _service.SincronizarAvisosLluviaAsync(1, Fecha);

            DbContext.ChangeTracker.Clear();
            var n420 = await DbContext.Notificaciones.FirstAsync(n => n.Id == 420);
            Assert.Equal(mensajeEsperado, n420.Mensaje);
            Assert.False(n420.Leida);
            var n421 = await DbContext.Notificaciones.FirstAsync(n => n.Id == 421);
            Assert.Equal(mensajeEsperado, n421.Mensaje);
            Assert.True(n421.Leida);
            Assert.Equal(fechaLeida, n421.FechaLeida);
            Assert.Equal("Otro día", (await DbContext.Notificaciones.FirstAsync(n => n.Id == 422)).Mensaje);

            using (TenantAccessor.BeginSystemScope("assert"))
            {
                Assert.Equal("Otra licencia", (await DbContext.Notificaciones.FirstAsync(n => n.Id == 423)).Mensaje);
            }
        }

        [Fact]
        public async Task SincronizarAvisosLluviaAsync_ConUnCampo_UsaMensajeSingular()
        {
            await SembrarNotificacionesAsync(CrearNotificacion(430, 1, 1, Fecha, "Viejo"));
            await SembrarRegistrosAsync(
                CrearRegistro(20, 1, 1, Fecha, TipoClima.Lluvia, 5m, OrigenRegistroClima.Automatico));

            await _service.SincronizarAvisosLluviaAsync(1, Fecha);

            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FirstAsync(n => n.Id == 430);
            Assert.Equal("Se registró una lluvia automática en 1 campo el 20/12/2026.", notificacion.Mensaje);
        }

        [Fact]
        public async Task SincronizarAvisosLluviaAsync_CuandoFallaRepositorio_NoLanzaExcepcion()
        {
            var repoNotificacion = new Mock<IGenericRepository<Notificacion>>();
            var repoRegistros = new Mock<IGenericRepository<RegistroClima>>();
            repoRegistros.Setup(r => r.Query()).Throws(new InvalidOperationException("fallo simulado"));

            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Notificacion>()).Returns(repoNotificacion.Object);
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(repoRegistros.Object);

            var logger = new Mock<ILogger<ServiceBase<Notificacion>>>();
            var service = new NotificacionService(uow.Object, logger.Object, Mock.Of<IUserContext>());

            await service.SincronizarAvisosLluviaAsync(1, Fecha);
        }
    }
}
