using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Cierra el frente de mass assignment/auditoría: el payload no puede fijar
    /// IdLicencia ni auditoría, AppDbContext sobrescribe la auditoría en
    /// requests normales, HandleException no filtra secretos y un rol ausente
    /// no satisface una autorización administrativa.
    /// </summary>
    public class MassAssignmentAndAuditTests
    {
        // ============================================================
        // Mass assignment en BaseController
        // ============================================================

        [Fact]
        public async Task Create_NoCopiaIdLicenciaNiAuditoriaDelPayload()
        {
            MassAssignmentTestEntity? capturada = null;
            var service = new Mock<IServiceBase<MassAssignmentTestEntity>>();
            service.Setup(s => s.CreateAsync(It.IsAny<MassAssignmentTestEntity>()))
                .Callback<MassAssignmentTestEntity>(e => capturada = e)
                .ReturnsAsync((MassAssignmentTestEntity e) => OperationResult<MassAssignmentTestEntity>.SuccessResult(e));

            var controller = CrearController(service.Object);

            var resultado = await controller.Create(new MassAssignmentTestDto
            {
                Id = 999,
                IdLicencia = 77,
                Nombre = "Alta",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<MassAssignmentTestDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(0, response.Object!.Id);
            Assert.Equal("Alta", response.Object.Nombre);

            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Equal("Alta", capturada.Nombre);
            Assert.Null(capturada.RegistrationDate);
            Assert.Null(capturada.RegistrationUser);
            Assert.Null(capturada.ModificationDate);
            Assert.Null(capturada.ModificationUser);

            service.Verify(s => s.CreateAsync(It.IsAny<MassAssignmentTestEntity>()), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Update_NoCopiaIdLicenciaNiAuditoriaDelPayload()
        {
            MassAssignmentTestEntity? capturada = null;
            var service = new Mock<IServiceBase<MassAssignmentTestEntity>>();
            service.Setup(s => s.UpdateAsync(It.IsAny<MassAssignmentTestEntity>()))
                .Callback<MassAssignmentTestEntity>(e => capturada = e)
                .ReturnsAsync((MassAssignmentTestEntity e) => OperationResult<MassAssignmentTestEntity>.SuccessResult(e));

            var controller = CrearController(service.Object);

            var resultado = await controller.Update(new MassAssignmentTestDto
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Editado",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<MassAssignmentTestDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Editado", response.Object.Nombre);

            Assert.NotNull(capturada);
            Assert.Equal(5, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Equal("Editado", capturada.Nombre);
            Assert.Null(capturada.RegistrationDate);
            Assert.Null(capturada.RegistrationUser);
            Assert.Null(capturada.ModificationDate);
            Assert.Null(capturada.ModificationUser);

            service.Verify(s => s.UpdateAsync(It.IsAny<MassAssignmentTestEntity>()), Times.Once);
            service.VerifyNoOtherCalls();
        }

        // ============================================================
        // Mapster: la auditoría no se copia del DTO a la entidad,
        // pero sí se expone al leer de la entidad al VM.
        // ============================================================

        [Fact]
        public void Mapster_DtoAEntidad_NoCopiaAuditoria()
        {
            var entidad = new MassAssignmentTestDto
            {
                Id = 1,
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            }.Adapt<MassAssignmentTestEntity>();

            Assert.Null(entidad.RegistrationDate);
            Assert.True(string.IsNullOrEmpty(entidad.RegistrationUser));
            Assert.Null(entidad.ModificationDate);
            Assert.True(string.IsNullOrEmpty(entidad.ModificationUser));
        }

        [Fact]
        public void Mapster_EntidadAVM_SiExponeAuditoriaDelServidor()
        {
            var fecha = new DateTime(2026, 1, 1, 10, 0, 0);

            var vm = new MassAssignmentTestEntity
            {
                Id = 1,
                RegistrationDate = fecha,
                RegistrationUser = "servidor",
                ModificationDate = fecha,
                ModificationUser = "servidor"
            }.Adapt<MassAssignmentTestDto>();

            Assert.Equal(fecha, vm.RegistrationDate);
            Assert.Equal("servidor", vm.RegistrationUser);
            Assert.Equal(fecha, vm.ModificationDate);
            Assert.Equal("servidor", vm.ModificationUser);
        }

        // ============================================================
        // AppDbContext.AplicarAuditoria
        // ============================================================

        [Fact]
        public async Task Auditoria_RequestNormal_SobrescribeValoresDelPayload()
        {
            var accessor = new TenantScopeAccessor
            {
                Default = new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)
            };
            using var context = CrearContexto(accessor);
            await context.Database.EnsureCreatedAsync();

            var entidad = new Campo
            {
                Nombre = "Forjado",
                RegistrationDate = new DateTime(2000, 1, 1),
                RegistrationUser = "atacante",
                ModificationDate = new DateTime(2000, 1, 2),
                ModificationUser = "atacante"
            };

            context.Campos.Add(entidad);
            await context.SaveChangesAsync();

            Assert.True(entidad.RegistrationDate > new DateTime(2020, 1, 1));
            Assert.Equal("tester", entidad.RegistrationUser);
            Assert.Null(entidad.ModificationDate);
            Assert.Null(entidad.ModificationUser);

            // Una modificación tampoco puede fijar el usuario/fecha de modificación.
            entidad.Nombre = "Modificado";
            entidad.ModificationDate = new DateTime(2000, 1, 3);
            entidad.ModificationUser = "atacante";
            await context.SaveChangesAsync();

            Assert.True(entidad.ModificationDate > new DateTime(2020, 1, 1));
            Assert.Equal("tester", entidad.ModificationUser);
            Assert.True(entidad.RegistrationDate > new DateTime(2020, 1, 1));
            Assert.Equal("tester", entidad.RegistrationUser);
        }

        [Fact]
        public async Task Auditoria_SystemScope_PreservaValoresExplicitos()
        {
            var accessor = new TenantScopeAccessor();
            using var context = CrearContexto(accessor);
            await context.Database.EnsureCreatedAsync();

            var fechaSeed = new DateTime(2020, 5, 1, 12, 0, 0);

            using (accessor.BeginSystemScope("seed de test"))
            {
                context.Campos.Add(new Campo
                {
                    Nombre = "Seed",
                    IdLicencia = 1,
                    RegistrationDate = fechaSeed,
                    RegistrationUser = "seed"
                });
                await context.SaveChangesAsync();
            }

            using (accessor.BeginSystemScope("lectura de seed"))
            {
                var guardado = await context.Campos.SingleAsync();
                Assert.Equal(fechaSeed, guardado.RegistrationDate);
                Assert.Equal("seed", guardado.RegistrationUser);
            }
        }

        [Fact]
        public async Task SuperAdminSimulado_AltaEstricta_CompletaIdLicencia()
        {
            var accessor = new TenantScopeAccessor
            {
                Default = new TenantScope(1, 1, 1, "soporte", esSuperAdmin: true)
            };
            using var context = CrearContexto(accessor);
            await context.Database.EnsureCreatedAsync();

            var entidad = new Campo { Nombre = "Alta de soporte" };
            context.Campos.Add(entidad);
            await context.SaveChangesAsync();

            Assert.Equal(1, entidad.IdLicencia);
        }

        // ============================================================
        // HandleException: secretos redactados en el log
        // ============================================================

        [Fact]
        public void HandleException_RedactaSecretosDelModelo()
        {
            var logger = new CapturingLogger<MassAssignmentTestController>();
            var controller = new MassAssignmentTestController(
                logger,
                Mock.Of<IServiceBase<MassAssignmentTestEntity>>());
            ConfigurarContexto(controller, ClaimsAdmin());

            var resultado = controller.Manejar(
                new InvalidOperationException("boom"),
                new
                {
                    Nombre = "Juan",
                    Email = "juan@test.com",
                    Password = "S3creto-uno",
                    RepetirPassword = "S3creto-uno",
                    ApiKey = "api-secreta",
                    Token = "token-secreto",
                    ConnectionString = "Server=secreto"
                });

            var objectResult = Assert.IsType<ObjectResult>(resultado);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);

            var log = string.Join("\n", logger.Entradas);
            Assert.Contains("ModelRequest", log);
            // Sigue siendo útil para diagnosticar: los campos no sensibles quedan.
            Assert.Contains("juan@test.com", log);

            Assert.DoesNotContain("S3creto-uno", log);
            Assert.DoesNotContain("api-secreta", log);
            Assert.DoesNotContain("token-secreto", log);
            Assert.DoesNotContain("Server=secreto", log);
        }

        // ============================================================
        // Rol ausente/inválido no satisface una acción administrativa
        // ============================================================

        [Fact]
        public void Autorizacion_RolAusente_NoPasaAdministrador()
        {
            var controller = CrearController(Mock.Of<IServiceBase<MassAssignmentTestEntity>>());
            ConfigurarContexto(controller,
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "sintrol"),
                new Claim("Licencia", "1"));

            Assert.Throws<AccessViolationException>(
                () => controller.Validar(new[] { Roles.Administrador }));
        }

        [Fact]
        public void Autorizacion_RolInvalido_NoPasaAdministrador()
        {
            var controller = CrearController(Mock.Of<IServiceBase<MassAssignmentTestEntity>>());
            ConfigurarContexto(controller,
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "rolraro"),
                new Claim(ClaimTypes.Role, "NoExiste"),
                new Claim("Licencia", "1"));

            Assert.Throws<AccessViolationException>(
                () => controller.Validar(new[] { Roles.Administrador }));
        }

        [Fact]
        public void Autorizacion_AdministradorValido_Pasa()
        {
            var controller = CrearController(Mock.Of<IServiceBase<MassAssignmentTestEntity>>());
            ConfigurarContexto(controller, ClaimsAdmin());

            var user = controller.Validar(new[] { Roles.Administrador });

            Assert.True(user.Result);
            Assert.Equal(Roles.Administrador, user.IdRol);
        }

        [Fact]
        public void Autorizacion_SuperAdmin_SiguePasando()
        {
            var controller = CrearController(Mock.Of<IServiceBase<MassAssignmentTestEntity>>());
            ConfigurarContexto(controller,
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "super"),
                new Claim(ClaimTypes.Role, ((int)Roles.SuperAdmin).ToString()),
                new Claim("Licencia", "1"));

            var user = controller.Validar(new[] { Roles.Administrador });

            Assert.True(user.Result);
            Assert.Equal(Roles.SuperAdmin, user.IdRol);
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static Claim[] ClaimsAdmin() => new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim(ClaimTypes.Name, "admin"),
            new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
            new Claim("Licencia", "1")
        };

        private static MassAssignmentTestController CrearController(IServiceBase<MassAssignmentTestEntity> service)
        {
            var controller = new MassAssignmentTestController(
                Mock.Of<ILogger<MassAssignmentTestController>>(),
                service);
            ConfigurarContexto(controller, ClaimsAdmin());
            return controller;
        }

        private static void ConfigurarContexto(Controller controller, params Claim[] claims)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        private static AppDbContext CrearContexto(ITenantScopeAccessor accessor)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new AppDbContext(options, Mock.Of<ILogger<AppDbContext>>(), accessor);
        }

        private sealed class CapturingLogger<T> : ILogger<T>
        {
            public List<string> Entradas { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Entradas.Add(formatter(state, exception));
            }
        }
    }

    public class MassAssignmentTestEntity : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;
    }

    public class MassAssignmentTestDto : EntityBaseWithLicenciaVM
    {
        public string Nombre { get; set; } = string.Empty;
    }

    public class MassAssignmentTestController
        : BaseController<MassAssignmentTestEntity, MassAssignmentTestDto, IServiceBase<MassAssignmentTestEntity>>
    {
        public MassAssignmentTestController(
            ILogger<MassAssignmentTestController> logger,
            IServiceBase<MassAssignmentTestEntity> service)
            : base(logger, service)
        {
        }

        public UserAuth Validar(Roles[]? rolesPermitidos)
            => ValidarAutorizacion(rolesPermitidos);

        public IActionResult Manejar(Exception ex, object model)
            => HandleException(ex, "Error de prueba", "Test", model);
    }
}
