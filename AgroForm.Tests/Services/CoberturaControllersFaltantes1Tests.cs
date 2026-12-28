using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Tests de cobertura para ramas y acciones faltantes de CampaniaController,
    /// RegistroClimaController, HomeController, TipoActividadController,
    /// MonedaController, WhatsAppController y ClienteAsesorController.
    /// </summary>
    public class CoberturaControllersFaltantes1Tests
    {
        private static DefaultHttpContext ConfigurarUsuario(
            Controller controller,
            Roles? rol,
            bool autenticado = true,
            string? campania = null,
            string nombre = "Admin")
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, nombre));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
                if (campania != null)
                    claims.Add(new Claim("Campania", campania));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identidad)
            };

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };

            return httpContext;
        }

        // ============================================================
        // CampaniaController
        // ============================================================

        private static (
            CampaniaController Controller,
            Mock<ICampaniaService> Service,
            Mock<ICierreCampaniaService> Cierre,
            Mock<IUserContext> UserContext) CrearCampaniaController(
                Roles? rol = Roles.Administrador,
                bool autenticado = true,
                string? campania = null)
        {
            var service = new Mock<ICampaniaService>();
            var cierre = new Mock<ICierreCampaniaService>();
            var userContext = new Mock<IUserContext>();
            var controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                service.Object,
                Mock.Of<ILoteService>(),
                cierre.Object,
                userContext.Object,
                Mock.Of<IPlanLicenciaService>());
            ConfigurarUsuario(controller, rol, autenticado, campania);
            return (controller, service, cierre, userContext);
        }

        [Fact]
        public async Task Campania_Index_ConAdministrador_DevuelveVista()
        {
            var (controller, _, _, _) = CrearCampaniaController();

            var result = await controller.Index();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task Campania_Index_SinAutenticacion_RedirigeAlLogin()
        {
            var (controller, _, _, _) = CrearCampaniaController(rol: null, autenticado: false);

            var result = await controller.Index();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public async Task Campania_Index_ConOperador_LanzaAccessViolation()
        {
            var (controller, _, _, _) = CrearCampaniaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task Campania_GetAllDataTable_ConOperador_DevuelveJsonMapeado()
        {
            var (controller, service, _, _) = CrearCampaniaController(rol: Roles.Operador);
            service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new()
                    {
                        Id = 1,
                        Nombre = "Campaña 1",
                        IdLicencia = 1,
                        EstadosCampania = EstadosCamapaña.Planificada
                    }
                }));

            var result = await controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            var data = doc.RootElement.GetProperty("data");
            Assert.Equal(1, data.GetArrayLength());
            Assert.Equal("Campaña 1", data[0].GetProperty("Nombre").GetString());
            service.Verify(s => s.GetAllWithDetailsAsync(), Times.Once);
        }

        [Fact]
        public async Task Campania_GetAllDataTable_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service, _, _) = CrearCampaniaController();
            service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.Failure("Error de carga", "DATABASE_ERROR"));

            var result = await controller.GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error de carga", bad.Value);
        }

        [Fact]
        public async Task Campania_GetAllDataTable_SinRol_LanzaAccessViolation()
        {
            var (controller, service, _, _) = CrearCampaniaController(rol: null);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllDataTable());
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Campania_Create_PrimerCampania_AsignaCampaniaActivaYMensajeEspecifico()
        {
            var (controller, service, _, userContext) = CrearCampaniaController(campania: null);
            Campania? capturada = null;
            service.Setup(s => s.CreateAsync(It.IsAny<Campania>()))
                .Callback<Campania>(c => capturada = c)
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 42,
                    Nombre = "Campaña 1",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Planificada
                }));

            var result = await controller.Create(new CampaniaVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Campaña 1",
                FechaInicio = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(42, response.Object!.Id);
            Assert.Equal("Registro creado correctamente. Se ha asignado la campaña actual.", response.Message);
            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.IdLicencia);
            Assert.Null(capturada.RegistrationUser);
            userContext.Verify(u => u.SetCampaniaActiva(42), Times.Once);
        }

        [Fact]
        public async Task Campania_Create_ConCampaniaActivaEnClaim_NoReasignaCampaniaActiva()
        {
            var (controller, service, _, userContext) = CrearCampaniaController(campania: "3");
            service.Setup(s => s.CreateAsync(It.IsAny<Campania>()))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 43,
                    Nombre = "Campaña 2",
                    IdLicencia = 1
                }));

            var result = await controller.Create(new CampaniaVM
            {
                Nombre = "Campaña 2",
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Campania_Create_ConOperador_EsRechazadoSinLlamarAlServicio()
        {
            var (controller, service, _, _) = CrearCampaniaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CampaniaVM { Nombre = "X" }));
            service.Verify(s => s.CreateAsync(It.IsAny<Campania>()), Times.Never);
        }

        [Fact]
        public async Task Campania_Delete_ComoAdministrador_EliminaYDevuelveOk()
        {
            var (controller, service, _, _) = CrearCampaniaController();
            service.Setup(s => s.DeleteAsync(2)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await controller.Delete(2);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            service.Verify(s => s.DeleteAsync(2), Times.Once);
        }

        [Fact]
        public async Task Campania_Delete_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service, _, _) = CrearCampaniaController();
            service.Setup(s => s.DeleteAsync(2))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            var result = await controller.Delete(2);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe", response.Message);
        }

        [Fact]
        public async Task Campania_Finalizar_CuandoFallaReporteDeCierre_IgualFinalizaYDevuelveOk()
        {
            var (controller, service, cierre, userContext) = CrearCampaniaController();
            service.Setup(s => s.FinalizarCampaña(2))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            cierre.Setup(s => s.GenerarReporteCierreAsync(2))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.Failure("Reporte fallido", "DATABASE_ERROR"));

            var result = await controller.Finalizar(2);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Campaña finalizada correctamente", response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(null), Times.Once);
        }

        [Fact]
        public async Task Campania_Finalizar_CuandoServicioLanzaExcepcion_DevuelveBadRequestSinDetalles()
        {
            var (controller, service, _, userContext) = CrearCampaniaController();
            service.Setup(s => s.FinalizarCampaña(2))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.Finalizar(2);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ha ocurrido un error al cerrar la campaña", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Campania_Finalizar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var (controller, service, _, _) = CrearCampaniaController();
            service.Setup(s => s.FinalizarCampaña(2))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Finalizar(2));
        }

        [Fact]
        public async Task Campania_Iniciar_CuandoServicioLanzaExcepcion_DevuelveBadRequestSinDetalles()
        {
            var (controller, service, _, userContext) = CrearCampaniaController();
            service.Setup(s => s.IniciarCampania(2))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.Iniciar(2);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ocurrió un error al iniciar la campaña", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Campania_Iniciar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var (controller, service, _, _) = CrearCampaniaController();
            service.Setup(s => s.IniciarCampania(2))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Iniciar(2));
        }

        [Fact]
        public async Task Campania_SetCurrent_CuandoEsLaMismaCampania_DevuelveMensajeVacio()
        {
            var (controller, service, _, userContext) = CrearCampaniaController(campania: "2");
            service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1
                }));

            var result = await controller.SetCurrent(2);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<bool>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(string.Empty, response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(2), Times.Once);
        }

        [Fact]
        public async Task Campania_SetCurrent_CuandoServicioLanzaExcepcion_DevuelveBadRequest()
        {
            var (controller, service, _, userContext) = CrearCampaniaController(campania: "1");
            service.Setup(s => s.GetByIdAsync(2))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.SetCurrent(2);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<bool>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ah ocurrido un error", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
            userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Campania_SetCurrent_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var (controller, service, _, _) = CrearCampaniaController(campania: "1");
            service.Setup(s => s.GetByIdAsync(2))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.SetCurrent(2));
        }

        // ============================================================
        // RegistroClimaController
        // ============================================================

        private static (
            RegistroClimaController Controller,
            Mock<IRegistroClimaService> Service,
            Mock<ICampoService> CampoService) CrearRegistroClimaController(
                Roles? rol = Roles.Administrador,
                bool autenticado = true,
                string? campania = "1")
        {
            var service = new Mock<IRegistroClimaService>();
            var campoService = new Mock<ICampoService>();
            var controller = new RegistroClimaController(
                Mock.Of<ILogger<RegistroClimaController>>(),
                service.Object,
                Mock.Of<ILoteService>(),
                campoService.Object);
            ConfigurarUsuario(controller, rol, autenticado, campania);
            return (controller, service, campoService);
        }

        [Fact]
        public async Task RegistroClima_Index_Exitoso_MapeaCamposEInsertaOpcionTodos()
        {
            var (controller, service, campoService) = CrearRegistroClimaController(campania: "1");
            campoService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 5, Nombre = "Campo A", IdLicencia = 1 }
                }));
            service.Setup(s => s.GetByCampaniaAsync(1))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RegistroClimaIndexVM>(view.Model);
            Assert.Equal(2, vm.Campos.Count);
            Assert.Equal("", vm.Campos[0].Value);
            Assert.Equal("TODOS", vm.Campos[0].Text);
            Assert.True(vm.Campos[0].Selected);
            Assert.Equal("5", vm.Campos[1].Value);
            Assert.Equal("Campo A", vm.Campos[1].Text);
            Assert.Empty(vm.Climas);
        }

        [Fact]
        public async Task RegistroClima_Index_CuandoFallaClimas_DevuelveBadRequest()
        {
            var (controller, service, campoService) = CrearRegistroClimaController(campania: "1");
            campoService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>()));
            service.Setup(s => s.GetByCampaniaAsync(1))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.Failure("Error climas", "DATABASE_ERROR"));

            var result = await controller.Index();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error climas", bad.Value);
        }

        [Fact]
        public async Task RegistroClima_Index_CuandoFallaCampos_DevuelveBadRequest()
        {
            var (controller, service, campoService) = CrearRegistroClimaController(campania: "1");
            campoService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error campos", "DATABASE_ERROR"));
            service.Setup(s => s.GetByCampaniaAsync(1))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var result = await controller.Index();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error campos", bad.Value);
        }

        [Fact]
        public async Task RegistroClima_Index_SinAutenticacion_RedirigeAlLogin()
        {
            var (controller, _, _) = CrearRegistroClimaController(rol: null, autenticado: false);

            var result = await controller.Index();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public async Task RegistroClima_Index_ConOperador_LanzaAccessViolation()
        {
            var (controller, _, _) = CrearRegistroClimaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task RegistroClima_Create_CuandoServicioLanzaExcepcion_Devuelve500SinDetalles()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.Create(new RegistroClimaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                Milimetros = 10m,
                TipoClima = TipoClima.Lluvia,
                IdCampo = 1
            });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al crear campo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task RegistroClima_Create_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new RegistroClimaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                IdCampo = 1
            }));
        }

        [Fact]
        public async Task RegistroClima_Create_ConOperador_EsRechazado()
        {
            var (controller, service, _) = CrearRegistroClimaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new RegistroClimaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                IdCampo = 1
            }));
            service.Verify(s => s.CreateAsync(It.IsAny<RegistroClima>()), Times.Never);
        }

        [Fact]
        public async Task RegistroClima_Update_ComoAdministrador_MapeaDtoYDescartaLicenciaYAuditoria()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            RegistroClima? capturado = null;
            service.Setup(s => s.UpdateAsync(It.IsAny<RegistroClima>()))
                .Callback<RegistroClima>(e => capturado = e)
                .ReturnsAsync((RegistroClima e) => OperationResult<RegistroClima>.SuccessResult(e));

            var result = await controller.Update(new RegistroClimaVM
            {
                Id = 7,
                IdLicencia = 88,
                Fecha = new DateTime(2026, 12, 10),
                Milimetros = 15m,
                TipoClima = TipoClima.Lluvia,
                IdCampo = 2,
                RegistrationUser = "atacante",
                ModificationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(7, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.ModificationUser);
            Assert.Equal(15m, capturado.Milimetros);
            Assert.Equal(2, capturado.IdCampo);
        }

        [Fact]
        public async Task RegistroClima_Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.UpdateAsync(It.IsAny<RegistroClima>()))
                .ReturnsAsync(OperationResult<RegistroClima>.Failure("No existe", "NOT_FOUND"));

            var result = await controller.Update(new RegistroClimaVM { Id = 7 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe", response.Message);
        }

        [Fact]
        public async Task RegistroClima_Update_ConOperador_EsRechazado()
        {
            var (controller, service, _) = CrearRegistroClimaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Update(new RegistroClimaVM { Id = 7 }));
            service.Verify(s => s.UpdateAsync(It.IsAny<RegistroClima>()), Times.Never);
        }

        [Fact]
        public async Task RegistroClima_Delete_ComoAdministrador_EliminaYDevuelveOk()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.DeleteAsync(3)).ReturnsAsync(OperationResult.SuccessResult());

            var result = await controller.Delete(3);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            service.Verify(s => s.DeleteAsync(3), Times.Once);
        }

        [Fact]
        public async Task RegistroClima_Delete_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.DeleteAsync(4))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            var result = await controller.Delete(4);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe", response.Message);
        }

        [Fact]
        public async Task RegistroClima_Delete_ConOperador_EsRechazado()
        {
            var (controller, service, _) = CrearRegistroClimaController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(3));
            service.Verify(s => s.DeleteAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task RegistroClima_GetDatosLluvia_CuandoServicioFalla_DevuelveNotFound()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.GetRegistroClimasAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.Failure("Sin datos", "DATABASE_ERROR"));
            service.Setup(s => s.GetRegistroClimasHistoricoAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var result = await controller.GetDatosLluvia(6, 0);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("Sin datos", response.Message);
        }

        [Fact]
        public async Task RegistroClima_GetDatosLluvia_ConHistoricos_CalculaVariacionYSerieMensual()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            var ahora = TimeHelper.GetArgentinaTime();
            var fechaMes = new DateTime(ahora.Year, ahora.Month, 10);

            service.Setup(s => s.GetRegistroClimasAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>
                {
                    new() { Id = 1, IdCampo = 1, IdLicencia = 1, Fecha = fechaMes, TipoClima = TipoClima.Lluvia, Milimetros = 20m },
                    new() { Id = 2, IdCampo = 1, IdLicencia = 1, Fecha = fechaMes, TipoClima = TipoClima.Granizo, Milimetros = 0m }
                }));
            service.Setup(s => s.GetRegistroClimasHistoricoAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>
                {
                    new() { Id = 3, IdCampo = 1, IdLicencia = 1, Fecha = fechaMes, TipoClima = TipoClima.Lluvia, Milimetros = 10m },
                    new() { Id = 4, IdCampo = 1, IdLicencia = 1, Fecha = fechaMes, TipoClima = TipoClima.Granizo, Milimetros = 0m }
                }));

            var result = await controller.GetDatosLluvia(6, 0);

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            var root = doc.RootElement;
            Assert.True(root.GetProperty("success").GetBoolean());
            var data = root.GetProperty("data");
            Assert.Equal(6, data.GetArrayLength());

            var ultimoMes = data[data.GetArrayLength() - 1];
            Assert.Equal(20m, ultimoMes.GetProperty("totalLluvia").GetDecimal());
            Assert.Equal(1, ultimoMes.GetProperty("cantidadGranizo").GetInt32());
            Assert.Equal(10m, ultimoMes.GetProperty("totalLluviaHistorico").GetDecimal());
            Assert.Equal(1, ultimoMes.GetProperty("cantidadGranizoHistorico").GetInt32());

            var comparacion = root.GetProperty("comparacionHistorica");
            Assert.Equal(20m, comparacion.GetProperty("totalLluviaActual").GetDecimal());
            Assert.Equal(10m, comparacion.GetProperty("totalLluviaHistorico").GetDecimal());
            Assert.Equal(100m, comparacion.GetProperty("variacionPorcentaje").GetDecimal());
            Assert.True(comparacion.GetProperty("tieneDatosHistoricos").GetBoolean());
        }

        [Fact]
        public async Task RegistroClima_GetDatosLluvia_ClampeaMesesYCampoId()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.GetRegistroClimasAsync(1, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));
            service.Setup(s => s.GetRegistroClimasHistoricoAsync(1, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var result = await controller.GetDatosLluvia(meses: 0, campoId: -5);

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(1, doc.RootElement.GetProperty("data").GetArrayLength());
            service.Verify(s => s.GetRegistroClimasAsync(1, 0), Times.Once);
            service.Verify(s => s.GetRegistroClimasHistoricoAsync(1, 0), Times.Once);
        }

        [Fact]
        public async Task RegistroClima_GetDatosLluvia_CuandoServicioLanzaExcepcion_Devuelve500SinDetalles()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.GetRegistroClimasAsync(6, 0))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.GetDatosLluvia(6, 0);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener datos de lluvia", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task RegistroClima_GetDatosLluvia_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var (controller, service, _) = CrearRegistroClimaController();
            service.Setup(s => s.GetRegistroClimasAsync(6, 0))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetDatosLluvia(6, 0));
        }

        // ============================================================
        // HomeController
        // ============================================================

        private static HomeController CrearHomeController(
            Mock<IMonedaService>? moneda = null,
            Mock<IActividadService>? actividad = null,
            Mock<IGastoService>? gasto = null,
            Mock<IOnboardingService>? onboarding = null,
            INotificacionService? notificacion = null)
        {
            return new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                moneda?.Object ?? Mock.Of<IMonedaService>(),
                actividad?.Object ?? Mock.Of<IActividadService>(),
                gasto?.Object ?? Mock.Of<IGastoService>(),
                onboarding?.Object ?? Mock.Of<IOnboardingService>(),
                notificacion);
        }

        [Theory]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Productor)]
        public async Task Home_Index_ConRolSoloLectura_RedirigeAlPortal(Roles rol)
        {
            var controller = CrearHomeController();
            ConfigurarUsuario(controller, rol);

            var result = await controller.Index();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("MiPortal", redirect.ActionName);
            Assert.Equal("Portal", redirect.ControllerName);
        }

        [Fact]
        public void Home_Privacy_DevuelveVista()
        {
            var controller = CrearHomeController();
            ConfigurarUsuario(controller, Roles.Administrador);

            Assert.IsType<ViewResult>(controller.Privacy());
        }

        [Fact]
        public void Home_Error_DevuelveVistaConRequestId()
        {
            var controller = CrearHomeController();
            var http = ConfigurarUsuario(controller, Roles.Administrador);
            http.TraceIdentifier = "trace-test-123";
            var esperado = Activity.Current?.Id ?? http.TraceIdentifier;

            var result = controller.Error();

            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsType<ErrorViewModel>(view.Model);
            Assert.Equal(esperado, model.RequestId);
            Assert.True(model.ShowRequestId);
        }

        [Fact]
        public void Home_Error404_Asigna404YDevuelveVista()
        {
            var controller = CrearHomeController();
            var http = ConfigurarUsuario(controller, Roles.Administrador);

            var result = controller.Error404();

            Assert.IsType<ViewResult>(result);
            Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);
        }

        [Fact]
        public async Task Home_Index_SinFechaDeCotizacionYServiciosConError_MantieneValoresPorDefecto()
        {
            var moneda = new Mock<IMonedaService>();
            moneda.Setup(s => s.ObtenerTipoCambioActualAsync()).ReturnsAsync(new Moneda
            {
                Id = 2,
                Nombre = "Dólar Oficial",
                Codigo = "USD",
                TipoCambioReferencia = 1234m,
                ModificationDate = null
            });
            moneda.Setup(s => s.ObtenerMonedaConfiguradaUsuarioAsync()).ReturnsAsync(new Moneda
            {
                Id = 1,
                Nombre = "Peso Argentino",
                Codigo = "ARS"
            });

            var gasto = new Mock<IGastoService>();
            gasto.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.Failure("Error gastos", "DATABASE_ERROR"));

            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.GetSiembrasAsync())
                .ReturnsAsync(OperationResult<List<Siembra>>.Failure("Error siembras", "DATABASE_ERROR"));
            actividad.Setup(s => s.GetAcopiosAsync())
                .ReturnsAsync(OperationResult<List<Acopio>>.Failure("Error acopios", "DATABASE_ERROR"));

            var onboarding = new Mock<IOnboardingService>();
            onboarding.Setup(s => s.ObtenerOnboardingAsync())
                .ReturnsAsync(OperationResult<OnboardingDto>.Failure("Error onboarding", "DATABASE_ERROR"));

            var controller = CrearHomeController(moneda, actividad, gasto, onboarding);
            ConfigurarUsuario(controller, Roles.Administrador);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<HomeIndexVM>(view.Model);
            Assert.Equal("-", vm.CotizacionFecha);
            Assert.Equal("PESO ARGENTINO", vm.NombreCorizacion);
            Assert.Equal(1234m.ToString("N0"), vm.CotizacionDolar);
            Assert.Empty(vm.Gastos);
            Assert.Equal(4, vm.Cultivos.Count);
            Assert.Equal("-", vm.TotalAcopioTn);
            Assert.Null(vm.Onboarding);
        }

        // ============================================================
        // TipoActividadController
        // ============================================================

        [Fact]
        public void TipoActividad_Index_DevuelveVista()
        {
            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                Mock.Of<ITipoActividadService>());
            ConfigurarUsuario(controller, Roles.Administrador);

            Assert.IsType<ViewResult>(controller.Index());
        }

        [Fact]
        public async Task TipoActividad_Create_ComoSuperAdmin_CreaYDevuelveOk()
        {
            var service = new Mock<ITipoActividadService>();
            TipoActividad? capturada = null;
            service.Setup(s => s.CreateAsync(It.IsAny<TipoActividad>()))
                .Callback<TipoActividad>(e => capturada = e)
                .ReturnsAsync(OperationResult<TipoActividad>.SuccessResult(new TipoActividad
                {
                    Id = 5,
                    Nombre = "Siembra",
                    Icono = "seed"
                }));
            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                service.Object);
            ConfigurarUsuario(controller, Roles.SuperAdmin);

            var result = await controller.Create(new TipoActividadVM
            {
                Id = 99,
                Nombre = "Siembra",
                Icono = "seed",
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<TipoActividadVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Siembra", response.Object.Nombre);
            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.RegistrationUser);
            Assert.Equal("Siembra", capturada.Nombre);
            Assert.Equal("seed", capturada.Icono);
        }

        [Fact]
        public async Task TipoActividad_Create_ConAdministrador_EsRechazado()
        {
            var service = new Mock<ITipoActividadService>();
            var controller = new TipoActividadController(
                Mock.Of<ILogger<TipoActividadController>>(),
                service.Object);
            ConfigurarUsuario(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new TipoActividadVM { Nombre = "Siembra" }));
            service.Verify(s => s.CreateAsync(It.IsAny<TipoActividad>()), Times.Never);
        }

        // ============================================================
        // MonedaController
        // ============================================================

        [Fact]
        public void Moneda_Index_DevuelveVista()
        {
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                Mock.Of<IMonedaService>(),
                Mock.Of<IDolarApiService>());
            ConfigurarUsuario(controller, Roles.SuperAdmin);

            Assert.IsType<ViewResult>(controller.Index());
        }

        [Fact]
        public async Task Moneda_Create_ComoSuperAdmin_CreaYDevuelveOk()
        {
            var service = new Mock<IMonedaService>();
            Moneda? capturada = null;
            service.Setup(s => s.CreateAsync(It.IsAny<Moneda>()))
                .Callback<Moneda>(m => capturada = m)
                .ReturnsAsync(OperationResult<Moneda>.SuccessResult(new Moneda
                {
                    Id = 3,
                    Codigo = "ARS",
                    Nombre = "Peso Argentino",
                    Simbolo = "$",
                    TipoCambioReferencia = 1000m
                }));
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                service.Object,
                Mock.Of<IDolarApiService>());
            ConfigurarUsuario(controller, Roles.SuperAdmin);

            var result = await controller.Create(new MonedaVM
            {
                Id = 99,
                Codigo = "ARS",
                Nombre = "Peso Argentino",
                Simbolo = "$",
                TipoCambioReferencia = 1000m,
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MonedaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(3, response.Object!.Id);
            Assert.Equal("ARS", response.Object.Codigo);
            Assert.NotNull(capturada);
            Assert.Equal(0, capturada!.Id);
            Assert.Null(capturada.RegistrationUser);
            Assert.Equal("ARS", capturada.Codigo);
            Assert.Equal(1000m, capturada.TipoCambioReferencia);
        }

        [Fact]
        public async Task Moneda_Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            var service = new Mock<IMonedaService>();
            service.Setup(s => s.CreateAsync(It.IsAny<Moneda>()))
                .ReturnsAsync(OperationResult<Moneda>.Failure("La moneda ya existe", "VALIDATION_ERROR"));
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                service.Object,
                Mock.Of<IDolarApiService>());
            ConfigurarUsuario(controller, Roles.SuperAdmin);

            var result = await controller.Create(new MonedaVM { Codigo = "ARS", Nombre = "Peso" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MonedaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("La moneda ya existe", response.Message);
        }

        [Fact]
        public async Task Moneda_Create_ConAdministrador_EsRechazado()
        {
            var service = new Mock<IMonedaService>();
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                service.Object,
                Mock.Of<IDolarApiService>());
            ConfigurarUsuario(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new MonedaVM { Codigo = "ARS", Nombre = "Peso" }));
            service.Verify(s => s.CreateAsync(It.IsAny<Moneda>()), Times.Never);
        }

        // ============================================================
        // WhatsAppController
        // ============================================================

        private static WhatsAppController CrearWhatsAppController(
            Mock<IWhatsAppService> service,
            Roles? rol = Roles.Operador,
            bool autenticado = true)
        {
            var controller = new WhatsAppController(
                Mock.Of<ILogger<WhatsAppController>>(),
                service.Object);
            ConfigurarUsuario(controller, rol, autenticado, campania: "1");
            return controller;
        }

        [Fact]
        public async Task WhatsApp_Estado_SinRolPermitido_LanzaAccessViolation()
        {
            var service = new Mock<IWhatsAppService>();
            var controller = CrearWhatsAppController(service, Roles.Lectura);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Estado());
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task WhatsApp_GenerarCodigo_SinRolPermitido_LanzaAccessViolation()
        {
            var service = new Mock<IWhatsAppService>();
            var controller = CrearWhatsAppController(service, Roles.Lectura);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.GenerarCodigo(new GenerarCodigoRequest { Telefono = "5491155551234" }));
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task WhatsApp_Verificar_SinRolPermitido_LanzaAccessViolation()
        {
            var service = new Mock<IWhatsAppService>();
            var controller = CrearWhatsAppController(service, Roles.Lectura);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Verificar(new VerificarCodigoRequest
                {
                    Telefono = "5491155551234",
                    Codigo = "ABC"
                }));
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task WhatsApp_Desvincular_SinRolPermitido_LanzaAccessViolation()
        {
            var service = new Mock<IWhatsAppService>();
            var controller = CrearWhatsAppController(service, Roles.Lectura);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Desvincular(new DesvincularRequest { Telefono = "5491155551234" }));
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task WhatsApp_GenerarCodigo_CuandoServicioLanzaExcepcion_Devuelve500SinDetalles()
        {
            var service = new Mock<IWhatsAppService>();
            service.Setup(s => s.GenerarCodigoAsync(It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));
            var controller = CrearWhatsAppController(service);

            var result = await controller.GenerarCodigo(new GenerarCodigoRequest { Telefono = "5491155551234" });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo generar el código de verificación.", response.Message);
            Assert.DoesNotContain("detalle secreto", response.Message);
        }

        [Fact]
        public async Task WhatsApp_GenerarCodigo_ConRequestNulo_UsaTelefonoNulo()
        {
            var service = new Mock<IWhatsAppService>();
            service.Setup(s => s.GenerarCodigoAsync(null))
                .ReturnsAsync(OperationResult<GenerarCodigoResultadoDto>.SuccessResult(new GenerarCodigoResultadoDto
                {
                    IdVinculo = 7,
                    TelefonoNormalizado = string.Empty,
                    Expira = TimeHelper.GetArgentinaTime().AddMinutes(5)
                }));
            var controller = CrearWhatsAppController(service);

            var result = await controller.GenerarCodigo(null);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GenerarCodigoResultadoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(7, response.Object!.IdVinculo);
            Assert.Equal("Código de verificación generado.", response.Message);
            service.Verify(s => s.GenerarCodigoAsync(null), Times.Once);
        }

        [Fact]
        public async Task WhatsApp_Verificar_CuandoServicioLanzaExcepcion_Devuelve500SinDetalles()
        {
            var service = new Mock<IWhatsAppService>();
            service.Setup(s => s.VerificarCodigoAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));
            var controller = CrearWhatsAppController(service);

            var result = await controller.Verificar(new VerificarCodigoRequest
            {
                Telefono = "5491155551234",
                Codigo = "ABC"
            });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo verificar el código.", response.Message);
            Assert.DoesNotContain("detalle secreto", response.Message);
        }

        [Fact]
        public async Task WhatsApp_Desvincular_CuandoServicioLanzaExcepcion_Devuelve500SinDetalles()
        {
            var service = new Mock<IWhatsAppService>();
            service.Setup(s => s.DesvincularAsync(It.IsAny<int?>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));
            var controller = CrearWhatsAppController(service);

            var result = await controller.Desvincular(new DesvincularRequest { Id = 5 });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo desvincular el teléfono.", response.Message);
            Assert.DoesNotContain("detalle secreto", response.Message);
        }

        // ============================================================
        // ClienteAsesorController
        // ============================================================

        private static (ClienteAsesorController Controller, Mock<IClienteAsesorService> Service)
            CrearClienteAsesorController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var service = new Mock<IClienteAsesorService>();
            var controller = new ClienteAsesorController(
                Mock.Of<ILogger<ClienteAsesorController>>(),
                service.Object);
            ConfigurarUsuario(controller, rol, autenticado, campania: "1");
            return (controller, service);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllDataTable_ComoAdministrador_DevuelveJsonMapeado()
        {
            var (controller, service) = CrearClienteAsesorController();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<ClienteAsesor>>.SuccessResult(new List<ClienteAsesor>
                {
                    new() { Id = 1, Nombre = "Cliente Uno", IdLicencia = 1, Activo = true }
                }));

            var result = await controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            var root = doc.RootElement;
            Assert.True(root.GetProperty("success").GetBoolean());
            var data = root.GetProperty("data");
            Assert.Equal(1, data.GetArrayLength());
            Assert.Equal("Cliente Uno", data[0].GetProperty("Nombre").GetString());
            Assert.False(data[0].TryGetProperty("IdLicencia", out _));
            service.Verify(s => s.GetAllAsync(), Times.Once);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllDataTable_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service) = CrearClienteAsesorController();
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<ClienteAsesor>>.Failure("Error de carga", "DATABASE_ERROR"));

            var result = await controller.GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Error de carga", bad.Value);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllDataTable_ConOperador_EsRechazado()
        {
            var (controller, service) = CrearClienteAsesorController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllDataTable());
            service.Verify(s => s.GetAllAsync(), Times.Never);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllWithDetailsAsync_ComoAdministrador_DevuelveListaMapeada()
        {
            var (controller, service) = CrearClienteAsesorController();
            service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<ClienteAsesor>>.SuccessResult(new List<ClienteAsesor>
                {
                    new() { Id = 2, Nombre = "Cliente Dos", IdLicencia = 1, Activo = true }
                }));

            var result = await controller.GetAllWithDetailsAsync();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Single(response.ListObject!);
            Assert.Equal("Cliente Dos", response.ListObject![0].Nombre);
            service.Verify(s => s.GetAllWithDetailsAsync(), Times.Once);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllWithDetailsAsync_CuandoServicioFalla_DevuelveBadRequest()
        {
            var (controller, service) = CrearClienteAsesorController();
            service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<ClienteAsesor>>.Failure("Error de lectura", "DATABASE_ERROR"));

            var result = await controller.GetAllWithDetailsAsync();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ClienteAsesorDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de lectura", response.Message);
        }

        [Fact]
        public async Task ClienteAsesor_GetAllWithDetailsAsync_ConOperador_EsRechazado()
        {
            var (controller, service) = CrearClienteAsesorController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.GetAllWithDetailsAsync());
            service.Verify(s => s.GetAllWithDetailsAsync(), Times.Never);
        }
    }
}
