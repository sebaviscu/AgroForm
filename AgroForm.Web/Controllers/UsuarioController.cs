using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class UsuarioController : BaseController<Usuario, UsuarioVM, IUsuarioService>
    {
        private readonly IMonedaService _monedaService;

        public UsuarioController(ILogger<UsuarioController> logger, IUsuarioService service, IMonedaService monedaService)
            : base(logger, service)
        {
            _monedaService = monedaService;
        }

        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return View();
        }

        // El CRUD genérico de usuarios solo lo puede usar un administrador de
        // la licencia. Sin estos overrides, cualquier usuario autenticado podía
        // listar, crear, editar o borrar usuarios (incluido su propio rol).

        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetAllDataTable();
        }

        [HttpGet]
        public override async Task<IActionResult> GetAll()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetAll();
        }

        [HttpGet]
        public override async Task<IActionResult> GetAllWithDetailsAsync()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetAllWithDetailsAsync();
        }

        [HttpGet("{id:int}")]
        public override async Task<IActionResult> GetById(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetById(id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Create([FromBody] UsuarioVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            if (string.IsNullOrWhiteSpace(dto.Password)
                || dto.Password.Length < UsuarioService.MinPasswordLength
                || dto.Password.Length > UsuarioService.MaxPasswordLength)
            {
                gResponse.Success = false;
                gResponse.Message = dto.Password is { Length: > UsuarioService.MaxPasswordLength }
                    ? $"La contraseña no puede superar los {UsuarioService.MaxPasswordLength} caracteres."
                    : "La contraseña debe tener al menos 8 caracteres.";
                return BadRequest(gResponse);
            }

            var entity = MapEntradaSegura(dto, esAlta: true);
            entity.PasswordHash = UsuarioService.HashPassword(dto.Password);
            entity.PasswordSalt = Array.Empty<byte>();

            var result = await _service.CreateAsync(entity);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Object = Map<Usuario, UsuarioVM>(result.Data);
            gResponse.Message = "Registro creado correctamente";
            return Ok(gResponse);
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] UsuarioVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Update(dto);
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Delete(id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AsignarClienteAsesor([FromBody] AsignarClienteAsesorRequest request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (request == null || request.IdUsuario <= 0)
                {
                    return BadRequest(new GenericResponse<UsuarioVM>
                    {
                        Success = false,
                        Message = "Los datos de la asignación son inválidos."
                    });
                }

                var result = await _service.AsignarClienteAsesorAsync(request.IdUsuario, request.IdClienteAsesor);
                if (!result.Success)
                {
                    var error = new GenericResponse<UsuarioVM>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(error) : BadRequest(error);
                }

                return Ok(new GenericResponse<UsuarioVM>
                {
                    Success = true,
                    Object = Map<Usuario, UsuarioVM>(result.Data),
                    Message = "Cliente del asesor asignado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo asignar el cliente del asesor.", nameof(AsignarClienteAsesor));
            }
        }

        [HttpPut]
        public async Task<IActionResult> ActualizarMonedaReferencia([FromBody] int idMoneda)
        {
            try
            {
                // Autorizar antes de consultar cualquier servicio
                var user = ValidarAutorizacion(new[] { Roles.Administrador, Roles.SuperAdmin });

                // Validar que la moneda exista
                var monedas = await _monedaService.GetAllAsync();
                if (!monedas.Success)
                {
                    var errorResponse = new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudieron obtener las monedas"
                    };
                    return BadRequest(errorResponse);
                }

                if (monedas.Data.All(m => m.Id != idMoneda))
                {
                    var errorResponse = new GenericResponse<object>
                    {
                        Success = false,
                        Message = "La moneda especificada no existe"
                    };
                    return BadRequest(errorResponse);
                }

                var usuario = await _service.GetByIdAsync(user.IdUsuario);

                if (!usuario.Success)
                {
                    var errorResponse = new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Usuario no encontrado"
                    };
                    return NotFound(errorResponse);
                }

                usuario.Data.IdMonedaReferencia = idMoneda;
                var updateResult = await _service.UpdateAsync(usuario.Data);

                if (!updateResult.Success)
                {
                    var errorResponse = new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Error al actualizar configuración: " + updateResult.ErrorMessage
                    };
                    return BadRequest(errorResponse);
                }

                // Actualizar los claims de Moneda e IdMonedaReferencia en una sola
                // reemisión de cookie para que el cambio surta efecto inmediatamente.
                await UpdateClaimsAsync(
                    ("Moneda", idMoneda.ToString()),
                    ("IdMonedaReferencia", idMoneda.ToString()));
                
                // Recargar el UserContext para que tome los nuevos claims
                //_userContext.ReloadUser();

                var successResponse = new GenericResponse<object>
                {
                    Success = true,
                    Message = "Configuración de moneda actualizada correctamente"
                };
                return Ok(successResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar configuración de moneda del usuario");
                var errorResponse = new GenericResponse<object>
                {
                    Success = false,
                    Message = "Error interno del servidor"
                };
                return StatusCode(500, errorResponse);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetConfiguracionMoneda()
        {
            try
            {
                var user = ValidarAutorizacion(new[] { Roles.Administrador, Roles.SuperAdmin });
                var usuario = await _service.GetByIdAsync(user.IdUsuario);

                if (!usuario.Success)
                {
                    var errorResponse = new GenericResponse<ConfiguracionMonedaVM>
                    {
                        Success = false,
                        Message = "Usuario no encontrado"
                    };
                    return NotFound(errorResponse);
                }

                // Obtener todas las monedas disponibles
                var monedas = await _monedaService.GetAllAsync();

                if (!monedas.Success)
                {
                    var errorResponse = new GenericResponse<ConfiguracionMonedaVM>
                    {
                        Success = false,
                        Message = "Error al obtener las monedas disponibles"
                    };
                    return BadRequest(errorResponse);
                }

                var monedasDisponibles = monedas.Data.Adapt<List<MonedaVM>>();

                var response = new GenericResponse<ConfiguracionMonedaVM>
                {
                    Success = true,
                    Object = new ConfiguracionMonedaVM
                    {
                        IdMonedaReferencia = usuario.Data.IdMonedaReferencia ?? 0,
                        MonedasDisponibles = monedasDisponibles
                    },
                    Message = "Configuración obtenida correctamente"
                };
                return Ok(response);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener configuración de moneda del usuario");
                var errorResponse = new GenericResponse<ConfiguracionMonedaVM>
                {
                    Success = false,
                    Message = "Error interno del servidor"
                };
                return StatusCode(500, errorResponse);
            }
        }
    }
}
