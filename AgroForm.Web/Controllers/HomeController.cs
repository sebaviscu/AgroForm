using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Filters;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers;

[Authorize(AuthenticationSchemes = "AgroFormAuth")]
public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IMonedaService _monedaService;
    private readonly IActividadService _actividadService;
    private readonly IGastoService _gastoService;
    private readonly IOnboardingService _onboardingService;
    private readonly INotificacionService? _notificacionService;

    public HomeController(
        ILogger<HomeController> logger,
        IMonedaService monedaService,
        IActividadService actividadService,
        IGastoService gastoService,
        IOnboardingService onboardingService,
        INotificacionService? notificacionService = null)
    {
        _logger = logger;
        _monedaService = monedaService;
        _actividadService = actividadService;
        _gastoService = gastoService;
        _onboardingService = onboardingService;
        _notificacionService = notificacionService;
    }

    [PermiteLecturaAcotada]
    public async Task<IActionResult> Index()
    {
        // Productor/Lectura solo acceden a su portal acotado; el dashboard
        // general agrega gastos/labores de toda la licencia y no debe exponerse.
        if (PermisosRol.EsSoloLectura(UtilidadService.GetRol(User)))
            return RedirectToAction("MiPortal", "Portal");

        var vm = new HomeIndexVM();

        var dolar = await _monedaService.ObtenerTipoCambioActualAsync();
        vm.CotizacionDolar = dolar.TipoCambioReferencia.ToString("N0");
        vm.CotizacionFecha = dolar.ModificationDate.HasValue ? dolar.ModificationDate.Value.ToString("dd/MM/yyyy HH:mm") : "-";
        
        // Mostrar nombre específico según configuración del usuario
        if (_monedaService != null)
        {
            var monedaConfigurada = await _monedaService.ObtenerMonedaConfiguradaUsuarioAsync();
            vm.NombreCorizacion = monedaConfigurada.Nombre.ToUpper();
        }
        else
        {
            vm.NombreCorizacion = dolar.Nombre;
        }

        var gastosResult = await _gastoService.GetAllByCamapniaAsync();

        if (gastosResult.Success)
            vm.CargarDistribucionGastos(gastosResult.Data);

        var siembraResult = await _actividadService.GetSiembrasAsync();

        if (siembraResult.Success)
            vm.CargarCultivosDesdeSiembras(siembraResult.Data);

        // Acopio KPI: cargar datos desde la base usando la nueva entidad Acopio
        var acopioResult = await _actividadService.GetAcopiosAsync();

        if (acopioResult.Success)
            vm.CargarAcopiosDesdeDatos(acopioResult.Data);

        var onboardingResult = await _onboardingService.ObtenerOnboardingAsync();
        if (onboardingResult.Success && onboardingResult.Data != null)
            vm.Onboarding = onboardingResult.Data.Adapt<OnboardingVM>();

        if (_notificacionService != null)
        {
            var avisosResult = await _notificacionService.GetAvisosSuscripcionAsync();
            if (avisosResult.Success && avisosResult.Data != null)
                vm.AvisosSuscripcion = avisosResult.Data;
        }

        return View(vm);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    /// <summary>
    /// Página 404. Es anónima a propósito: el middleware de status code la
    /// re-ejecuta para requests no autenticados y no debe mandarlos al login.
    /// </summary>
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error404()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View();
    }
}
