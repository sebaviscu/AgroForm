using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Visor SuperAdmin de los emails auditados en la tabla global EmailEnviado.
    /// </summary>
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class MailsEnviadosController : Controller
    {
        private const int TopePorDefecto = 2000;
        private const int TopeMaximo = 5000;
        private const int DiasPorDefecto = 30;

        private readonly IEmailAuditoriaService _service;
        private readonly ILogger<MailsEnviadosController> _logger;

        public MailsEnviadosController(
            IEmailAuditoriaService service,
            ILogger<MailsEnviadosController> logger)
        {
            _service = service;
            _logger = logger;
        }

        private bool EsSuperAdmin()
            => UtilidadService.GetRol(User) == Roles.SuperAdmin;

        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] EmailEnviadoFiltro filtro)
        {
            if (!EsSuperAdmin())
            {
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = "No tenés permisos para ver los mails enviados."
                });
            }

            filtro ??= new EmailEnviadoFiltro();

            if (!filtro.Desde.HasValue && !filtro.Hasta.HasValue)
            {
                var hoy = TimeHelper.GetArgentinaTime().Date;
                // Rango inclusivo de 30 fechas calendario (hoy incluido).
                filtro.Desde = hoy.AddDays(-(DiasPorDefecto - 1));
                filtro.Hasta = hoy;
            }

            if (filtro.Tope <= 0)
                filtro.Tope = TopePorDefecto;
            else if (filtro.Tope > TopeMaximo)
                filtro.Tope = TopeMaximo;

            var vm = new MailsEnviadosVM
            {
                Filtro = filtro,
                Tipos = TipoEmail.Todos.ToList(),
                Estados = new[]
                {
                    EstadoEmailEnviado.Enviado,
                    EstadoEmailEnviado.Error,
                    EstadoEmailEnviado.Omitido
                }
            };

            try
            {
                vm.Mails = await _service.ListarAsync(filtro);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar los mails enviados");
                vm.Error = "No se pudieron cargar los mails enviados.";
            }

            return View(vm);
        }

        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetMailEnviado(long id)
        {
            var gResponse = new GenericResponse<EmailEnviado>();

            if (!EsSuperAdmin())
            {
                gResponse.Success = false;
                gResponse.Message = "No tenés permisos para ver los mails enviados.";
                return StatusCode(StatusCodes.Status403Forbidden, gResponse);
            }

            try
            {
                var mail = await _service.ObtenerAsync(id);

                if (mail == null)
                {
                    gResponse.Success = false;
                    gResponse.Message = "No se encontró el mail.";
                    return NotFound(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = mail;
                gResponse.Message = "Mail obtenido correctamente";
                return Ok(gResponse);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el mail enviado {Id}", id);
                gResponse.Success = false;
                gResponse.Message = "No se pudo obtener el mail enviado.";
                return StatusCode(StatusCodes.Status500InternalServerError, gResponse);
            }
        }
    }
}
