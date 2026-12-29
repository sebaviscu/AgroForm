using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Controllers reales que mapeaban el DTO directo a la entidad (salteando
    /// MapEntradaSegura): el payload no puede fijar IdLicencia ni auditoría, y
    /// la lógica propia de cada uno (hash de contraseña, lotes de campaña) se
    /// mantiene.
    /// </summary>
    public class ControllerMassAssignmentTests
    {
        private static readonly DateTime FechaPayload = new(2000, 1, 1);

        [Fact]
        public async Task Usuario_Create_NoCopiaIdLicenciaNiAuditoriaYHasheaPassword()
        {
            Usuario? capturado = null;
            var service = new Mock<IUsuarioService>(MockBehavior.Strict);
            service.Setup(s => s.CreateAsync(It.IsAny<Usuario>()))
                .Callback<Usuario>(e => capturado = e)
                .ReturnsAsync((Usuario e) => OperationResult<Usuario>.SuccessResult(e));

            var controller = new UsuarioController(
                Mock.Of<ILogger<UsuarioController>>(),
                service.Object,
                new Mock<IMonedaService>(MockBehavior.Strict).Object);
            Configurar(controller);

            var resultado = await controller.Create(new UsuarioVM
            {
                Id = 999,
                IdLicencia = 77,
                Nombre = "Alta",
                Email = "alta@test.com",
                Rol = Roles.Operador,
                Password = "Password123",
                RegistrationDate = FechaPayload,
                RegistrationUser = "atacante",
                ModificationDate = FechaPayload.AddDays(1),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<UsuarioVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(0, response.Object!.Id);
            Assert.Equal("Alta", response.Object.Nombre);
            Assert.Equal("alta@test.com", response.Object.Email);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal("Alta", capturado.Nombre);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);

            // La lógica del controller sigue: el hash lo calcula el servidor.
            Assert.False(string.IsNullOrEmpty(capturado.PasswordHash));
            Assert.NotEqual("Password123", capturado.PasswordHash);
            Assert.Empty(capturado.PasswordSalt);
            service.Verify(s => s.CreateAsync(It.IsAny<Usuario>()), Times.Once);
        }

        [Fact]
        public async Task RegistroClima_Create_NoCopiaIdLicenciaNiAuditoria()
        {
            RegistroClima? capturado = null;
            var service = new Mock<IRegistroClimaService>(MockBehavior.Strict);
            service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .Callback<RegistroClima>(e => capturado = e)
                .ReturnsAsync((RegistroClima e) => OperationResult<RegistroClima>.SuccessResult(e));

            var controller = new RegistroClimaController(
                Mock.Of<ILogger<RegistroClimaController>>(),
                service.Object,
                new Mock<ILoteService>(MockBehavior.Strict).Object,
                new Mock<ICampoService>(MockBehavior.Strict).Object);
            Configurar(controller);

            var fecha = new DateTime(2026, 12, 10);
            var resultado = await controller.Create(new RegistroClimaVM
            {
                Id = 999,
                IdLicencia = 77,
                Fecha = fecha,
                Milimetros = 12.5m,
                TipoClima = TipoClima.Lluvia,
                Observaciones = "Prueba",
                IdCampo = 3,
                RegistrationDate = FechaPayload,
                RegistrationUser = "atacante",
                ModificationDate = FechaPayload.AddDays(1),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(fecha, capturado.Fecha);
            Assert.Equal(12.5m, capturado.Milimetros);
            Assert.Equal(3, capturado.IdCampo);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationDate);
            Assert.Null(capturado.ModificationUser);
            service.Verify(s => s.CreateAsync(It.IsAny<RegistroClima>()), Times.Once);
        }

        [Fact]
        public async Task Campania_Update_NoCopiaIdLicenciaNiAuditoria()
        {
            Campania? capturada = null;
            var service = new Mock<ICampaniaService>(MockBehavior.Strict);
            service.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 5,
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Planificada
                }));
            service.Setup(s => s.ActualizarConLotesAsync(
                    5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, e, lotes) => capturada = e)
                .ReturnsAsync((int id, Campania e, IReadOnlyCollection<Lote>? lotes) =>
                    OperationResult<Campania>.SuccessResult(e));

            var controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                service.Object,
                new Mock<ILoteService>(MockBehavior.Strict).Object,
                new Mock<ICierreCampaniaService>(MockBehavior.Strict).Object,
                new Mock<IUserContext>(MockBehavior.Strict).Object,
                Mock.Of<IPlanLicenciaService>());
            Configurar(controller);

            var resultado = await controller.Update(new CampaniaVM
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Editada",
                RegistrationDate = FechaPayload,
                RegistrationUser = "atacante",
                ModificationDate = FechaPayload.AddDays(1),
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Editada", response.Object.Nombre);

            Assert.NotNull(capturada);
            Assert.Equal(5, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Equal("Editada", capturada.Nombre);
            Assert.Null(capturada.RegistrationDate);
            Assert.Null(capturada.RegistrationUser);
            Assert.Null(capturada.ModificationDate);
            Assert.Null(capturada.ModificationUser);

            service.Verify(s => s.GetByIdAsync(5), Times.Once);
            service.Verify(s => s.ActualizarConLotesAsync(
                5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
        }

        [Fact]
        public async Task Campania_Update_ConLotes_SigueCreandoLosLotes()
        {
            var service = new Mock<ICampaniaService>();
            service.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 5,
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Planificada
                }));
            List<Lote>? lotesCreados = null;
            service.Setup(s => s.ActualizarConLotesAsync(
                    5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, e, lotes) => lotesCreados = lotes?.ToList())
                .ReturnsAsync((int id, Campania e, IReadOnlyCollection<Lote>? lotes) =>
                    OperationResult<Campania>.SuccessResult(e));

            var loteService = new Mock<ILoteService>(MockBehavior.Strict);

            var planLicenciaService = new Mock<IPlanLicenciaService>();
            planLicenciaService
                .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            planLicenciaService
                .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                service.Object,
                loteService.Object,
                new Mock<ICierreCampaniaService>(MockBehavior.Strict).Object,
                new Mock<IUserContext>(MockBehavior.Strict).Object,
                planLicenciaService.Object);
            Configurar(controller);

            var resultado = await controller.Update(new CampaniaVM
            {
                Id = 5,
                Nombre = "Editada",
                Lotes = new List<LoteVM>
                {
                    new() { Nombre = "Lote Nuevo", IdCampo = 2, IdCampania = 5 }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Editada", response.Object.Nombre);

            Assert.NotNull(lotesCreados);
            Assert.Single(lotesCreados!);
            Assert.Equal("Lote Nuevo", lotesCreados![0].Nombre);

            service.Verify(s => s.GetByIdAsync(5), Times.Once);
            service.Verify(s => s.ActualizarConLotesAsync(
                5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
        }

        private static void Configurar(Controller controller)
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "admin"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1")
            };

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
    }
}
