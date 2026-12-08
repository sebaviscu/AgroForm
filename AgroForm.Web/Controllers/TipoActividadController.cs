using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class TipoActividadController : BaseController<TipoActividad, TipoActividadVM, ITipoActividadService>
    {
        public TipoActividadController(ILogger<TipoActividadController> logger, ITipoActividadService service)
            : base(logger, service)
        {
        }

        public IActionResult Index()
        {
            return View();
        }

        // TipoActividad es global: solo la consola de SuperAdmin la edita.
        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] TipoActividadVM dto)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Create(dto);
        }

        [HttpPut]
        public override async Task<IActionResult> Update([FromBody] TipoActividadVM dto)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Update(dto);
        }

        [HttpDelete("{id}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Delete(id);
        }
    }
}
