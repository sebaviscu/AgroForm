using AgroForm.Business.Services;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Reflection;

namespace AgroForm.Web.Filters
{
    /// <summary>
    /// Marca una acción o controller habilitado para usuarios Productor/Lectura.
    /// Fuera de estas marcas, el filtro global les responde 403: el alcance por
    /// ClienteAsesor es fail-closed y solo se expone la superficie revisada
    /// (portal autenticado y las pantallas mínimas permitidas).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class PermiteLecturaAcotadaAttribute : Attribute
    {
    }

    /// <summary>
    /// Bloquea a los roles de solo lectura acotada (Productor/Lectura) en toda
    /// acción no marcada con <see cref="PermiteLecturaAcotadaAttribute"/>.
    /// Los endpoints [AllowAnonymous] (portal público por token) no se ven
    /// afectados. Administrador/Operador/Contador/SuperAdmin conservan su
    /// autorización habitual.
    /// </summary>
    public sealed class SoloLecturaAcotadaFilter : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = context.HttpContext.User;
            if (user?.Identity?.IsAuthenticated == true)
            {
                var rol = UtilidadService.GetRol(user);
                if (PermisosRol.EsSoloLectura(rol))
                {
                    var metadata = context.ActionDescriptor.EndpointMetadata;
                    var esAnonimo = metadata.OfType<IAllowAnonymous>().Any();
                    var permitido = metadata.OfType<PermiteLecturaAcotadaAttribute>().Any()
                        || (context.ActionDescriptor is ControllerActionDescriptor descriptor
                            && descriptor.ControllerTypeInfo.GetCustomAttributes(
                                typeof(PermiteLecturaAcotadaAttribute), inherit: true).Any());

                    if (!esAnonimo && !permitido)
                    {
                        context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
                        return;
                    }
                }
            }

            await next();
        }
    }
}
