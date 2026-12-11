using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class LoteController : BaseController<Lote, LoteVM, ILoteService>
    {
        public LoteController(ILogger<LoteController> logger, ILoteService service)
            : base(logger, service)
        {
        }
        public IActionResult Index()
        {
            return View();
        }

        [HttpDelete("{id:int}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Delete(id);
        }

        public override async Task<IActionResult> Create([FromBody] LoteVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Create(dto);
        }

        public override async Task<IActionResult> Update([FromBody] LoteVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Update(dto);
        }

        [HttpGet]
        public async Task<IActionResult> GetByCampos(int idCampo)
        {
            try
            {
                var lotes = await _service.GetByIdCampoAsync(idCampo);
                if (!lotes.Success)
                    return Json(new { success = false, message = lotes.ErrorMessage });

                var data = lotes.Data.Select(l => new {
                    id = l.Id,
                    nombre = l.Nombre,
                    campoNombre = l.Campo?.Nombre ?? "Sin campo",
                    superficie = l.SuperficieHectareas
                });

                return Json(new { success = true, data });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al obtener lotes por campo", "GetByCampos", idCampo);
            }
        }
    }
}
