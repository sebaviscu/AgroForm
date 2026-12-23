using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class CampaniaController : BaseController<Campania, CampaniaVM, ICampaniaService>
    {
        private readonly ILoteService _loteService;
        private readonly ICierreCampaniaService _cierreCampaniaService;
        private readonly IUserContext _userContext;
        private readonly IPlanLicenciaService _planLicenciaService;

        public CampaniaController(
            ILogger<CampaniaController> logger,
            ICampaniaService service,
            ILoteService loteService,
            ICierreCampaniaService cierreCampaniaService,
            IUserContext userContext,
            IPlanLicenciaService planLicenciaService)
            : base(logger, service)
        {
            _loteService = loteService;
            _cierreCampaniaService = cierreCampaniaService;
            _userContext = userContext;
            _planLicenciaService = planLicenciaService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                return View();
            }
            catch (UnauthorizedAccessException)
            {
                return RedirectToAction("Login", "Access");
            }
        }


        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            var result = await _service.GetAllWithDetailsAsync();
            if (!result.Success)
                return BadRequest(result.ErrorMessage);

            var dataVM = Map<List<Campania>, List<CampaniaVM>>(result.Data);

            return Json(new
            {
                success = true,
                data = dataVM
            });
        }

        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] CampaniaVM dto)
        {
            // Validar el rol antes de crear: el base.Create no valida permisos.
            var user = ValidarAutorizacion(new[] { Roles.Administrador });

            // Llamar al método base para mantener la lógica estándar
            var result = await base.Create(dto);

            // Si la creación fue exitosa, verificar si es la primera campaña del usuario
            if (result is OkObjectResult okResult && okResult.Value is GenericResponse<CampaniaVM> response && response.Success)
            {
                if (user.IdCampaña == null)
                {
                    _userContext.SetCampaniaActiva(response.Object.Id);
                    response.Message = "Registro creado correctamente. Se ha asignado la campaña actual.";
                }
            }

            return result;
        }

        [HttpPut]
        public override async Task<IActionResult> Update([FromBody] CampaniaVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var entity = MapEntradaSegura(dto, esAlta: false);

            var actualResult = await _service.GetByIdAsync(entity.Id);
            if (!actualResult.Success || actualResult.Data == null)
            {
                gResponse.Success = false;
                gResponse.Message = actualResult.ErrorMessage;
                return BadRequest(gResponse);
            }

            // Los cambios de estado y cierre solo se realizan mediante Iniciar/Finalizar:
            // se ignoran EstadosCampania y FechaFin del payload para no desfinalizar
            // ni resetear una campaña en curso.
            entity.EstadosCampania = actualResult.Data.EstadosCampania;
            entity.FechaFin = actualResult.Data.FechaFin;

            if (entity.Lotes != null && entity.Lotes.Any(l => l == null))
            {
                gResponse.Success = false;
                gResponse.Message = "La lista de lotes contiene un lote inválido.";
                return BadRequest(gResponse);
            }

            // Validar los lotes nuevos contra el plan antes de persistir la campaña:
            // si exceden el límite o tienen referencias inválidas, la campaña no
            // debe quedar modificada.
            if (entity.Lotes != null && entity.Lotes.Any())
            {
                foreach (var lote in entity.Lotes)
                {
                    lote.IdCampania = entity.Id;
                }

                var validacionReferencias = await _planLicenciaService.ValidarCamposDeLotesAsync(entity.Lotes.ToList());
                if (!validacionReferencias.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = validacionReferencias.ErrorMessage;
                    return BadRequest(gResponse);
                }

                var validacionPlan = await _planLicenciaService.ValidarCreacionLotesAsync(entity.Lotes.ToList());
                if (!validacionPlan.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = validacionPlan.ErrorMessage;
                    return BadRequest(gResponse);
                }
            }

            var result = await _service.UpdateAsync(entity);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            // Los lotes solo se crean si la campaña se actualizó correctamente.
            if (entity.Lotes != null && entity.Lotes.Any())
            {
                // La campaña destino sale del registro actualizado, nunca del
                // payload del lote anidado.
                foreach (var lote in entity.Lotes)
                {
                    lote.IdCampania = entity.Id;
                }

                var lotesResult = await _loteService.CreateRangeForCampaniaAsync(entity.Lotes.ToList(), entity.Id);
                if (!lotesResult.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = lotesResult.ErrorMessage;
                    return BadRequest(gResponse);
                }
            }

            gResponse.Success = true;
            gResponse.Object = Map<Campania, CampaniaVM>(result.Data);
            gResponse.Message = "Registro actualizado correctamente";
            return Ok(gResponse);
        }

        [HttpDelete("{id:int}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Delete(id);
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Finalizar(int id)
        {
            var gResponse = new GenericResponse<int>();

            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                // Primero finalizar la campaña (cierra ciclos activos y cambia estado)
                var resultadoFinalizacion = await _service.FinalizarCampaña(id);
                if (!resultadoFinalizacion.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultadoFinalizacion.ErrorMessage;
                    return BadRequest(gResponse);
                }

                // Generar reporte de cierre
                var reporte = await _cierreCampaniaService.GenerarReporteCierreAsync(id);
                if (!reporte.Success)
                {
                    _logger.LogWarning("No se pudo generar el reporte de cierre para la campaña {Id}: {Error}", id, reporte.ErrorMessage);
                    // Continuamos aunque falle el reporte, la campaña ya está finalizada
                }

                // Limpiar el claim de idCampania del usuario
                _userContext.SetCampaniaActiva(null);

                gResponse.Success = true;
                gResponse.Message = "Campaña finalizada correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cerrar campaña");
                gResponse.Success = false;
                gResponse.Message = "Ha ocurrido un error al cerrar la campaña";
                return BadRequest(gResponse);
            }
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Iniciar(int id)
        {
            var gResponse = new GenericResponse<CampaniaVM>();
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var result = await _service.IniciarCampania(id);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                // Actualizar claim del usuario a la nueva campaña activa
                _userContext.SetCampaniaActiva(id);

                gResponse.Success = true;
                gResponse.Object = Map<Campania, CampaniaVM>(result.Data);
                gResponse.Message = "Campaña iniciada correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al iniciar campaña {Id}", id);
                gResponse.Success = false;
                gResponse.Message = "Ocurrió un error al iniciar la campaña";
                return BadRequest(gResponse);
            }
        }

        //[HttpGet("{id}")]
        //public async Task<IActionResult> GenerarPdf(int id)
        //{
        //    var gResponse = new GenericResponse<byte[]>();

        //    try
        //    {
        //        var result = await _cierreCampaniaService.GenerarPdfReporteAsync(id);


        //        if (!result.Success)
        //        {
        //            gResponse.Success = false;
        //            gResponse.Message = result.ErrorMessage;
        //            return BadRequest(gResponse);
        //        }

        //        gResponse.Success = true;
        //        gResponse.Object = result.Data;
        //        gResponse.Message = "Reporte creado";
        //        return Ok(gResponse);
        //    }
        //    catch (AccessViolationException) { throw; } catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error al generar pdf");
        //        gResponse.Success = false;
        //        gResponse.Message = "Ah ocurrido un error";
        //        return BadRequest(gResponse);
        //    }

        //}

        [HttpPost("{id}")]
        public async Task<IActionResult> SetCurrent(int id)
        {
            var gResponse = new GenericResponse<bool>();

            try
            {
                var user = ValidarAutorizacion(new[] { Roles.Administrador });

                // No se puede activar una campaña inexistente o de otra licencia.
                var campania = await _service.GetByIdAsync(id);
                if (!campania.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = "La campaña no existe o no pertenece a su licencia.";
                    return BadRequest(gResponse);
                }

                _userContext.SetCampaniaActiva(id);

                if (user.IdCampaña != id)
                {
                    gResponse.Message = "Cambio de campaña";
                }
                else
                    gResponse.Message = string.Empty;

                gResponse.Success = true;
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar de campaña");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return BadRequest(gResponse);
            }

        }
    }
}
