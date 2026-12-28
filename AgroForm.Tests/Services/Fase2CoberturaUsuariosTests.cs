using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E para asignacion/validacion de IdClienteAsesor en
    /// UsuarioService y en el endpoint administrativo UsuarioController.
    /// </summary>
    public class Fase2CoberturaUsuariosTests : ServiceTestBase
    {
        private const int Licencia = 1;
        private const int ClienteActivo = 10;
        private const int ClienteInactivo = 11;
        private const int ClienteOtraLicencia = 12;
        private const int ClienteActivo2 = 13;

        private static IUserContext CrearUsuario(
            Roles rol,
            int? idClienteAsesor = null,
            int idLicencia = Licencia)
        {
            var auth = new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "admin-prueba",
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(1);
            mock.SetupGet(x => x.UserName).Returns("admin-prueba");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private sealed class UnitOfWorkSaveFallidoSegundoIntento : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private int _llamadas;

            public UnitOfWorkSaveFallidoSegundoIntento(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;

            public AgroForm.Data.Repository.IGenericRepository<T> Repository<T>() where T : class
                => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_llamadas == 2)
                    throw new InvalidOperationException("fallo al guardar cliente");
                return _inner.SaveAsync();
            }
        }

        private UsuarioService CrearServicio(
            IUserContext user,
            ISesionInvalidacionService? invalidacion = null,
            IUnitOfWork? unitOfWork = null)
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCreacionUsuarioAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            plan.Setup(p => p.ValidarCreacionUsuariosAsync(It.IsAny<List<Usuario>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return new UsuarioService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Usuario>>.Instance,
                user,
                TenantAccessor,
                plan.Object,
                invalidacion);
        }

        private async Task SembrarClientesAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Licencia
            {
                Id = Licencia,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteActivo,
                IdLicencia = Licencia,
                Nombre = "Cliente activo",
                Activo = true
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteInactivo,
                IdLicencia = Licencia,
                Nombre = "Cliente inactivo",
                Activo = false
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteOtraLicencia,
                IdLicencia = 2,
                Nombre = "Cliente ajeno",
                Activo = true
            });
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = ClienteActivo2,
                IdLicencia = Licencia,
                Nombre = "Cliente activo 2",
                Activo = true
            });
        }

        private async Task SembrarUsuarioProductorAsync(int id = 5, int? idClienteAsesor = ClienteActivo)
        {
            await AddTestDataAsync(new Usuario
            {
                Id = id,
                IdLicencia = Licencia,
                Nombre = "Productor",
                Email = $"productor{id}@test.local",
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Productor,
                IdClienteAsesor = idClienteAsesor,
                Activo = true,
                EmailConfirmed = true
            });
        }

        [Fact]
        public async Task CreateAsync_ClienteAsesor_ValidaPertenenciaActivoYNormalizaSegunRol()
        {
            await SembrarClientesAsync();
            var service = CrearServicio(CrearUsuario(Roles.Administrador));

            var activo = await service.CreateAsync(new Usuario
            {
                Nombre = "Productor activo",
                Email = "prod-activo@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteActivo,
                PasswordHash = "hash"
            });
            Assert.True(activo.Success, activo.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(
                ClienteActivo,
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "prod-activo@test.local"))
                    .IdClienteAsesor);

            var inactivo = await service.CreateAsync(new Usuario
            {
                Nombre = "Productor inactivo",
                Email = "prod-inactivo@test.local",
                Rol = Roles.Lectura,
                IdClienteAsesor = ClienteInactivo,
                PasswordHash = "hash"
            });
            Assert.False(inactivo.Success);
            Assert.Equal("VALIDATION_ERROR", inactivo.ErrorCode);

            var ajeno = await service.CreateAsync(new Usuario
            {
                Nombre = "Productor ajeno",
                Email = "prod-ajeno@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteOtraLicencia,
                PasswordHash = "hash"
            });
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var idInvalido = await service.CreateAsync(new Usuario
            {
                Nombre = "Productor id 0",
                Email = "prod-cero@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = 0,
                PasswordHash = "hash"
            });
            Assert.False(idInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", idInvalido.ErrorCode);

            var sinCliente = await service.CreateAsync(new Usuario
            {
                Nombre = "Productor sin cliente",
                Email = "prod-sin-cliente@test.local",
                Rol = Roles.Lectura,
                IdClienteAsesor = null,
                PasswordHash = "hash"
            });
            Assert.True(sinCliente.Success, sinCliente.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null(
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "prod-sin-cliente@test.local"))
                    .IdClienteAsesor);

            // Roles no acotados ignoran cualquier IdClienteAsesor que venga del payload.
            var operador = await service.CreateAsync(new Usuario
            {
                Nombre = "Operador",
                Email = "operador-cliente@test.local",
                Rol = Roles.Operador,
                IdClienteAsesor = ClienteActivo,
                PasswordHash = "hash"
            });
            Assert.True(operador.Success, operador.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null(
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "operador-cliente@test.local"))
                    .IdClienteAsesor);
        }

        [Fact]
        public async Task CreateRangeAsync_ClienteAsesor_RechazaInactivoYAjenoEIgnoraEnRolesNoAcotados()
        {
            await SembrarClientesAsync();
            var service = CrearServicio(CrearUsuario(Roles.Administrador));

            var inactivo = await service.CreateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Nombre = "Lectura inactivo",
                    Email = "range-inactivo@test.local",
                    Rol = Roles.Lectura,
                    IdClienteAsesor = ClienteInactivo,
                    PasswordHash = "hash"
                }
            });
            Assert.False(inactivo.Success);
            Assert.Equal("VALIDATION_ERROR", inactivo.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());

            var ajeno = await service.CreateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Nombre = "Lectura ajeno",
                    Email = "range-ajeno@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = ClienteOtraLicencia,
                    PasswordHash = "hash"
                }
            });
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var ok = await service.CreateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Nombre = "Productor rango",
                    Email = "range-productor@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = ClienteActivo,
                    PasswordHash = "hash"
                },
                new()
                {
                    Nombre = "Contador rango",
                    Email = "range-contador@test.local",
                    Rol = Roles.Contador,
                    IdClienteAsesor = ClienteActivo,
                    PasswordHash = "hash"
                }
            });
            Assert.True(ok.Success, ok.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(
                ClienteActivo,
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "range-productor@test.local"))
                    .IdClienteAsesor);
            Assert.Null(
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "range-contador@test.local"))
                    .IdClienteAsesor);
        }

        [Fact]
        public async Task UpdateAsync_ClienteAsesor_ConservaAsignaQuitaEInvalidaSesion()
        {
            await SembrarClientesAsync();
            await SembrarUsuarioProductorAsync();
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var service = CrearServicio(CrearUsuario(Roles.Administrador), invalidacion.Object);

            // Sin IdClienteAsesor en el payload se conserva el existente y no hay cambio de autorizacion.
            var conserva = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor editado",
                Email = "productor5@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = null,
                Activo = true
            });
            Assert.True(conserva.Success, conserva.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(
                ClienteActivo,
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(It.IsAny<int>()), Times.Never);

            // Cambiar a cliente inactivo se rechaza.
            var inactivo = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor editado",
                Email = "productor5@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteInactivo,
                Activo = true
            });
            Assert.False(inactivo.Success);
            Assert.Equal("VALIDATION_ERROR", inactivo.ErrorCode);

            // Cliente ajeno a la licencia -> NOT_FOUND.
            var ajeno = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor editado",
                Email = "productor5@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteOtraLicencia,
                Activo = true
            });
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            // Cambiar el cliente acotado invalida la sesion.
            var cambiaCliente = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor editado",
                Email = "productor5@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteActivo2,
                Activo = true
            });
            Assert.True(cambiaCliente.Success, cambiaCliente.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(
                ClienteActivo2,
                (await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(5), Times.Once);

            // Cambiar a rol no acotado limpia el cliente y tambien invalida la sesion.
            var pasaAOperador = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor editado",
                Email = "productor5@test.local",
                Rol = Roles.Operador,
                IdClienteAsesor = ClienteActivo,
                Activo = true
            });
            Assert.True(pasaAOperador.Success, pasaAOperador.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null((await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5)).IdClienteAsesor);
            invalidacion.Verify(i => i.InvalidarUsuario(5), Times.Exactly(2));
        }

        [Fact]
        public async Task UpdateAsync_ErrorAlGuardarClienteAsignado_DevuelveDatabaseErrorYNoInvalida()
        {
            await SembrarClientesAsync();
            await SembrarUsuarioProductorAsync(id: 5, idClienteAsesor: ClienteActivo);
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var uow = new UnitOfWorkSaveFallidoSegundoIntento(GetService<IUnitOfWork>());
            var service = CrearServicio(CrearUsuario(Roles.Administrador), invalidacion.Object, uow);

            var result = await service.UpdateAsync(new Usuario
            {
                Id = 5,
                Nombre = "Productor Editado",
                Email = "productor5@test.local",
                Rol = Roles.Productor,
                IdClienteAsesor = ClienteActivo2,
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el usuario.", result.ErrorMessage);
            invalidacion.Verify(i => i.InvalidarUsuario(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task UpdateRangeAsync_ClienteAsesor_ValidaYNormaliza()
        {
            await SembrarClientesAsync();
            await SembrarUsuarioProductorAsync(id: 5, idClienteAsesor: null);
            var service = CrearServicio(CrearUsuario(Roles.Administrador));

            var ajeno = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 5,
                    Nombre = "Productor",
                    Email = "productor5@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = ClienteOtraLicencia,
                    Activo = true
                }
            });
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var ok = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 5,
                    Nombre = "Productor",
                    Email = "productor5@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = ClienteActivo,
                    Activo = true
                }
            });
            Assert.True(ok.Success, ok.ErrorMessage);
        }

        [Fact]
        public async Task AsignarClienteAsesorAsync_ValidaIdExistenciaMismoClienteInactivoYErrorDeBase()
        {
            await SembrarClientesAsync();
            await SembrarUsuarioProductorAsync(id: 5, idClienteAsesor: ClienteActivo);
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var service = CrearServicio(CrearUsuario(Roles.Administrador), invalidacion.Object);

            var idInvalido = await service.AsignarClienteAsesorAsync(0, ClienteActivo);
            Assert.False(idInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", idInvalido.ErrorCode);

            var inexistente = await service.AsignarClienteAsesorAsync(999, ClienteActivo);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var mismoCliente = await service.AsignarClienteAsesorAsync(5, ClienteActivo);
            Assert.True(mismoCliente.Success, mismoCliente.ErrorMessage);
            invalidacion.Verify(i => i.InvalidarUsuario(It.IsAny<int>()), Times.Never);

            var inactivo = await service.AsignarClienteAsesorAsync(5, ClienteInactivo);
            Assert.False(inactivo.Success);
            Assert.Equal("VALIDATION_ERROR", inactivo.ErrorCode);

            DbContext.Dispose();
            var errorBase = await service.AsignarClienteAsesorAsync(5, ClienteActivo);
            Assert.False(errorBase.Success);
            Assert.Equal("DATABASE_ERROR", errorBase.ErrorCode);
            Assert.Equal("No se pudo asignar el cliente al usuario.", errorBase.ErrorMessage);
        }

        // ============================================================
        // UsuarioController.AsignarClienteAsesor
        // ============================================================

        private static UsuarioController CrearController(
            out Mock<IUsuarioService> service,
            Roles rol = Roles.Administrador)
        {
            service = new Mock<IUsuarioService>();
            var controller = new UsuarioController(
                Mock.Of<ILogger<UsuarioController>>(),
                service.Object,
                new Mock<IMonedaService>(MockBehavior.Strict).Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", "1"),
                new(ClaimTypes.Role, ((int)rol).ToString())
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(UsuarioController),
                    ActionName = nameof(UsuarioController.AsignarClienteAsesor)
                }
            };
            return controller;
        }

        [Fact]
        public async Task AsignarClienteAsesor_Controller_ValidaRequestMapeaErroresYExito()
        {
            var controller = CrearController(out var service);

            var nullRequest = await controller.AsignarClienteAsesor(null!);
            var badNull = Assert.IsType<BadRequestObjectResult>(nullRequest);
            var bodyNull = Assert.IsType<GenericResponse<UsuarioVM>>(badNull.Value);
            Assert.False(bodyNull.Success);

            var idCero = await controller.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 0, IdClienteAsesor = 10 });
            Assert.IsType<BadRequestObjectResult>(idCero);

            service.Setup(s => s.AsignarClienteAsesorAsync(2, 10))
                .ReturnsAsync(OperationResult<Usuario>.Failure("No existe", "NOT_FOUND"));
            var notFound = await controller.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 2, IdClienteAsesor = 10 });
            var notFoundObject = Assert.IsType<NotFoundObjectResult>(notFound);
            Assert.Equal("No existe", Assert.IsType<GenericResponse<UsuarioVM>>(notFoundObject.Value).Message);

            service.Setup(s => s.AsignarClienteAsesorAsync(3, 10))
                .ReturnsAsync(OperationResult<Usuario>.Failure("Rol no valido", "VALIDATION_ERROR"));
            var badRequest = await controller.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 3, IdClienteAsesor = 10 });
            var badObject = Assert.IsType<BadRequestObjectResult>(badRequest);
            Assert.Equal("Rol no valido", Assert.IsType<GenericResponse<UsuarioVM>>(badObject.Value).Message);

            service.Setup(s => s.AsignarClienteAsesorAsync(5, 10))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(new Usuario
                {
                    Id = 5,
                    Nombre = "Productor",
                    Email = "prod@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = 10,
                    Activo = true
                }));
            var ok = await controller.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 5, IdClienteAsesor = 10 });
            var okObject = Assert.IsType<OkObjectResult>(ok);
            var body = Assert.IsType<GenericResponse<UsuarioVM>>(okObject.Value);
            Assert.True(body.Success);
            Assert.Equal(5, body.Object!.Id);
            Assert.Equal(10, body.Object.IdClienteAsesor);
        }

        [Fact]
        public async Task AsignarClienteAsesor_Controller_RolNoAdministradorRechazaYExcepcionDevuelve500()
        {
            var operador = CrearController(out var serviceOperador, Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 5, IdClienteAsesor = 10 }));
            serviceOperador.VerifyNoOtherCalls();

            var controller = CrearController(out var service);
            service.Setup(s => s.AsignarClienteAsesorAsync(5, 10))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var result = await controller.AsignarClienteAsesor(
                new AsignarClienteAsesorRequest { IdUsuario = 5, IdClienteAsesor = 10 });
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var body = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(body.Success);
            Assert.Equal("No se pudo asignar el cliente del asesor.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);
        }
    }
}
