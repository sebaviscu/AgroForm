using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Gobernanza estática de los scopes de sistema: cualquier llamada nueva a
    /// BeginSystemScope en AgroForm.Business o AgroForm.Web debe agregarse de
    /// forma deliberada a la allowlist (archivo + método + motivo) y quedar
    /// justificada. Un motivo desconocido o una entrada obsoleta fallan.
    /// </summary>
    public class SystemScopeArchitectureTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        // Allowlist explícita: (archivo relativo, método contenedor, motivo).
        // Las llamadas con ternario aportan un motivo por rama. Cualquier uso
        // nuevo exige agregar una entrada justificada acá.
        private static readonly HashSet<(string Archivo, string Metodo, string Motivo)> Allowlist = CrearAllowlist();

        private static HashSet<(string Archivo, string Metodo, string Motivo)> CrearAllowlist()
        {
            var permitidas = new HashSet<(string Archivo, string Metodo, string Motivo)>();

            void Permitir(string archivo, string metodo, string motivo)
                => permitidas.Add((archivo, metodo, motivo));

            // --- Login, revalidación de sesión, registro/activación pública y usuarios ---
            // El login/registro son anónimos y corren antes de tener tenant; la
            // revalidación de cookie corre antes del middleware de scope.
            Permitir("AgroForm.Business/Services/UsuarioService.cs", "GetUserByEmailAsync", "login/consulta de usuario por email");
            Permitir("AgroForm.Business/Services/UsuarioService.cs", "VerifyPasswordHash", "rehash de contraseña");
            Permitir("AgroForm.Business/Services/UsuarioService.cs", "VerifyPasswordHash", "rehash de contraseña legacy");
            Permitir("AgroForm.Business/Services/UtilidadService.cs", "ValidarSesionAsync", "revalidación de sesión");
            Permitir("AgroForm.Business/Services/RegistroService.cs", "RegistrarAsync", "registro público de cuenta");
            Permitir("AgroForm.Business/Services/RegistroService.cs", "ActivarCuentaAsync", "activación de cuenta");
            Permitir("AgroForm.Business/Services/RegistroService.cs", "ReenviarActivacionAsync", "reenvío de activación de cuenta");
            Permitir("AgroForm.Business/Services/RegistroService.cs", "InvalidarTokensPreviosReenvioAsync", "reenvío: invalidar tokens anteriores");

            // --- Auditoría de emails (tabla global sólo-sistema) ---
            Permitir("AgroForm.Business/Services/EmailAuditoriaService.cs", "RegistrarAsync", "auditoría de email");
            Permitir("AgroForm.Business/Services/EmailAuditoriaService.cs", "ListarAsync", "consulta de mails enviados");
            Permitir("AgroForm.Business/Services/EmailAuditoriaService.cs", "ObtenerAsync", "consulta de mail enviado");

            // --- API keys por licencia: administración SuperAdmin y scheduler satelital ---
            // SateliteController autentica con IApiKeyService (nunca con Automation:ApiKey)
            // y acota el scope a la licencia resuelta desde la propia clave.
            Permitir("AgroForm.Business/Services/ApiKeyService.cs", "CrearAsync", "administración de api key");
            Permitir("AgroForm.Business/Services/ApiKeyService.cs", "ListarAsync", "consulta de api keys");
            Permitir("AgroForm.Business/Services/ApiKeyService.cs", "RevocarAsync", "revocación de api key");
            Permitir("AgroForm.Business/Services/ApiKeyService.cs", "RotarAsync", "rotación de api key");
            Permitir("AgroForm.Business/Services/ApiKeyService.cs", "ValidarAsync", "validación de api key");
            Permitir("AgroForm.Web/Controllers/SateliteController.cs", "ValidarPlanSateliteApiKeyAsync", "validación de plan satelital (api key)");
            Permitir("AgroForm.Web/Controllers/SateliteController.cs", "GetLotesPendientes", "scheduler satelital (api key)");
            Permitir("AgroForm.Web/Controllers/SateliteController.cs", "ActualizarIndicesLoteApi", "scheduler satelital (api key)");

            // --- Portal público y reporte compartido (enlaces anónimos con token) ---
            Permitir("AgroForm.Business/Services/PortalPublicoService.cs", "ObtenerEnlaceVigenteAsync", "validar enlace del portal público");
            Permitir("AgroForm.Business/Services/PortalPublicoService.cs", "ObtenerPublicoAsync", "leer datos del portal público");
            Permitir("AgroForm.Business/Services/PortalPublicoService.cs", "ObtenerPdfAsync", "descargar PDF del portal público");
            Permitir("AgroForm.Business/Services/ReporteCompartidoService.cs", "ObtenerAccesoAsync", "validar enlace de reporte compartido");
            Permitir("AgroForm.Business/Services/ReporteCompartidoService.cs", "ObtenerAccesoAsync", "leer datos del reporte compartido");

            // --- Mercado Pago (webhook/conciliación) y vigencia de suscripciones ---
            Permitir("AgroForm.Business/Services/SuscripcionMercadoPagoService.cs", "ListarAsync", "lista de suscripciones Mercado Pago");
            Permitir("AgroForm.Business/Services/SuscripcionMercadoPagoService.cs", "ListarPagosAsync", "lista de pagos de suscripciones Mercado Pago");
            Permitir("AgroForm.Business/Services/SuscripcionMercadoPagoService.cs", "ReconciliarAsync", "conciliación Mercado Pago");
            Permitir("AgroForm.Business/Services/SuscripcionMercadoPagoService.cs", "ProcesarWebhookAsync", "webhook Mercado Pago");
            Permitir("AgroForm.Business/Services/SuscripcionMercadoPagoService.cs", "CambiarEstadoAsync", "actualización de suscripción Mercado Pago");
            Permitir("AgroForm.Business/Services/SuscripcionVigenciaService.cs", "EvaluarAsync", "evaluación de vigencia de suscripciones");

            // --- Jobs y cachés globales (lluvia Open-Meteo, precios granos.ar) ---
            Permitir("AgroForm.Business/Services/LluviaAutomaticaService.cs", "ProcesarRangoAsync", "job lluvia automática");
            Permitir("AgroForm.Business/Services/PrecioMercadoService.cs", "GuardarCachePizarraAsync", "caché de precios granos.ar");

            // --- Fase 2: captura WhatsApp, alertas y órdenes de trabajo ---
            Permitir("AgroForm.Business/Services/CostosIAHelper.cs", "ObtenerCostoGlobalAsync", "presupuesto global IA (agregado de consumo)");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "BuscarVinculosActivosPorTelefonoAsync", "búsqueda global de vínculo WhatsApp por teléfono");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "EncolarWebhookAsync", "encolar mensajes webhook WhatsApp");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "LeerCandidatosColaAsync", "leer cola webhook WhatsApp");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "TomarMensajeColaAsync", "tomar mensaje cola webhook WhatsApp");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "LeerCapturaColaAsync", "leer captura cola webhook WhatsApp");
            Permitir("AgroForm.Business/Services/WhatsAppService.cs", "ActualizarColaConScopeAsync", "actualizar cola webhook WhatsApp");
            Permitir("AgroForm.Business/Services/AlertasBackgroundService.cs", "EjecutarCicloAsync", "job de alertas: licencias activas");
            Permitir("AgroForm.Business/Services/AlertasService.cs", "EvaluarLicenciaAsync", "evaluación de alertas por licencia");
            Permitir("AgroForm.Business/Services/OrdenTrabajoService.cs", "ObtenerPublicoAsync", "validar enlace de orden de trabajo");
            Permitir("AgroForm.Business/Services/OrdenTrabajoService.cs", "ConfirmarAsync", "validar enlace para confirmar orden de trabajo");

            // --- Licencias: consola SuperAdmin, altas/bajas/ediciones y pagos ---
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "GetAllAsync", "consulta admin de licencias");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "GetByIdAsync", "consulta admin de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "CreateAsync", "alta de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "CreateRangeAsync", "alta de licencias");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "CreateLicenseWithAdminAsync", "alta de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "UpdateAsync", "actualización de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "UpdateRangeAsync", "actualización de licencias");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "DeleteAsync", "baja de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "DeleteRangeAsync", "baja de licencias");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "CreatePagarLicencia", "registro de pago de licencia");
            Permitir("AgroForm.Business/Services/LicenciaService.cs", "DeletePagoLicencia", "baja de pago de licencia");
            Permitir("AgroForm.Business/Services/SesionInvalidacionService.cs", "InvalidarLicenciaAsync", "invalidación de sesiones por licencia");

            // --- Consola SuperAdmin: panel de licencias y planes ---
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerDashboardAsync", "panel SuperAdmin: dashboard");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerClientesAsync", "panel SuperAdmin: clientes");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerNuevasAsync", "panel SuperAdmin: altas nuevas");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerRiesgoAsync", "panel SuperAdmin: riesgo");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerMetricasAsync", "panel SuperAdmin: métricas");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerFichaAsync", "panel SuperAdmin: ficha de licencia");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ListarNotasAsync", "panel SuperAdmin: notas de licencia");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "CrearNotaAsync", "panel SuperAdmin: alta de nota");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ExtenderPruebaAsync", "panel SuperAdmin: extender prueba");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "ObtenerEventosWebhookAsync", "panel SuperAdmin: eventos webhook");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "CambiarEstadoLicenciaAsync", "panel SuperAdmin: suspender licencia");
            Permitir("AgroForm.Business/Services/SuperAdminPanelService.cs", "CambiarEstadoLicenciaAsync", "panel SuperAdmin: reactivar licencia");
            Permitir("AgroForm.Business/Services/PlanLicenciaService.cs", "CreatePlanAsync", "alta de plan");
            Permitir("AgroForm.Business/Services/PlanLicenciaService.cs", "UpdatePlanAsync", "edición de plan");
            Permitir("AgroForm.Business/Services/PlanLicenciaService.cs", "DeactivatePlanAsync", "baja lógica de plan");
            Permitir("AgroForm.Business/Services/PlanLicenciaService.cs", "CambiarPlanLicenciaAsync", "cambio de plan de licencia");

            // --- Catálogos globales y compartidos: escritura sólo desde consola SuperAdmin ---
            Permitir("AgroForm.Business/Services/CatalogoService.cs", "AbrirScopeConsolaAdmin", "consola admin de catálogos");
            Permitir("AgroForm.Business/Services/CultivoService.cs", "AbrirScopeConsolaAdmin", "consola admin de cultivos");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "ActualizarMonedasCotizacionAsync", "actualización de cotizaciones globales");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "CreateAsync", "alta de moneda");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "CreateRangeAsync", "alta de monedas");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "UpdateAsync", "actualización de moneda");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "UpdateRangeAsync", "actualización de monedas");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "DeleteAsync", "baja de moneda");
            Permitir("AgroForm.Business/Services/MonedaService.cs", "DeleteRangeAsync", "baja de monedas");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "CreateAsync", "alta de tipo de actividad");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "CreateRangeAsync", "alta de tipos de actividad");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "UpdateAsync", "actualización de tipo de actividad");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "UpdateRangeAsync", "actualización de tipos de actividad");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "DeleteAsync", "baja de tipo de actividad");
            Permitir("AgroForm.Business/Services/TipoActividadService.cs", "DeleteRangeAsync", "baja de tipos de actividad");

            return permitidas;
        }

        private static List<string> ObtenerArchivosProduccion()
            => new[] { "AgroForm.Business", "AgroForm.Web" }
                .SelectMany(carpeta => Directory.EnumerateFiles(
                    Path.Combine(Raiz, carpeta), "*.cs", SearchOption.AllDirectories))
                .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                         && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a, StringComparer.Ordinal)
                .ToList();

        private static List<SystemScopeCall> EscanearProduccion()
        {
            var llamadas = new List<SystemScopeCall>();
            foreach (var archivo in ObtenerArchivosProduccion())
            {
                var relativo = Path.GetRelativePath(Raiz, archivo).Replace('\\', '/');
                llamadas.AddRange(SystemScopeCallScanner.Escanear(relativo, File.ReadAllText(archivo)));
            }
            return llamadas;
        }

        private static List<string> BuscarInfracciones(IEnumerable<SystemScopeCall> llamadas)
        {
            var detectadas = llamadas
                .SelectMany(c => c.Motivos.Select(m => (c.Archivo, c.Metodo, Motivo: m)))
                .ToHashSet();

            var infracciones = new List<string>();

            foreach (var faltante in detectadas.Except(Allowlist).OrderBy(x => x.Archivo).ThenBy(x => x.Metodo).ThenBy(x => x.Motivo))
            {
                infracciones.Add(
                    $"BeginSystemScope sin allowlist: {faltante.Archivo} -> {faltante.Metodo} -> \"{faltante.Motivo}\"");
            }

            foreach (var obsoleta in Allowlist.Except(detectadas).OrderBy(x => x.Archivo).ThenBy(x => x.Metodo).ThenBy(x => x.Motivo))
            {
                infracciones.Add(
                    $"Entrada obsoleta en allowlist de BeginSystemScope: {obsoleta.Archivo} -> {obsoleta.Metodo} -> \"{obsoleta.Motivo}\"");
            }

            return infracciones;
        }

        [Fact]
        public void BeginSystemScope_SoloEnUsosPermitidosPorAllowlist()
        {
            var llamadas = EscanearProduccion();
            Assert.NotEmpty(llamadas);

            var infracciones = BuscarInfracciones(llamadas);
            Assert.True(infracciones.Count == 0, string.Join(Environment.NewLine, infracciones));
        }

        [Fact]
        public void AperturaDeScopeSistema_SoloPermitidaDentroDeTenantScopeAccessor()
        {
            // BeginSystemScope es la única vía explícita para abrir un scope de
            // sistema en producción. No debe haber named arguments
            // esScopeSistema: true ni llamadas a AsSystem(); su implementación
            // vive en AgroForm.Model/Tenancy/TenantScope.cs (fuera de este scan).
            var infracciones = new List<string>();
            foreach (var archivo in ObtenerArchivosProduccion())
            {
                var relativo = Path.GetRelativePath(Raiz, archivo).Replace('\\', '/');
                foreach (var patron in SystemScopeCallScanner.EscanearAperturasAlternativas(File.ReadAllText(archivo)))
                    infracciones.Add($"{relativo}: apertura alternativa de scope de sistema ({patron})");
            }

            Assert.True(infracciones.Count == 0,
                "Usá ITenantScopeAccessor.BeginSystemScope en lugar de abrir un scope de sistema directamente:"
                + Environment.NewLine + string.Join(Environment.NewLine, infracciones));
        }

        [Fact]
        public void Scanner_DetectaAperturasAlternativasYIgnoraComentariosYCadenas()
        {
            const string fuente = """
                /// <summary>Ver new TenantScope(..., esScopeSistema: true) y AsSystem()</summary>
                public class Demo
                {
                    public void Metodo(bool activar)
                    {
                        // var malo = new TenantScope(1, 1, 1, "x", false, esScopeSistema: true);
                        var texto = "scope.AsSystem() y esScopeSistema: true";
                        var otro = "BeginSystemScope";
                        /* var bloque = new TenantScope(1, 1, 1, "x", false, esScopeSistema: true); */
                        var a = new TenantScope(1, 1, 1, "x", false, esScopeSistema: true);
                        var b = new TenantScope(1, 1, 1, "x", false, true);
                        var c = new TenantScope(1, 1, 1, "x", false).AsSystem();
                    }
                }
                """;

            var detectadas = SystemScopeCallScanner.EscanearAperturasAlternativas(fuente);

            Assert.Equal(3, detectadas.Count);
            Assert.Contains(detectadas, d => d.Contains("esScopeSistema", StringComparison.Ordinal));
            Assert.Contains(detectadas, d => d.Contains("new TenantScope(..., true)", StringComparison.Ordinal));
            Assert.Contains(detectadas, d => d.Contains("AsSystem", StringComparison.Ordinal));
        }

        [Fact]
        public void Scanner_DetectaMotivoNoPermitidoEnFuenteSintetica()
        {
            const string fuente = """
                public class Demo
                {
                    private readonly ITenantScopeAccessor _tenantAccessor;

                    public void Metodo()
                    {
                        using var _ = _tenantAccessor.BeginSystemScope("motivo no permitido");
                    }
                }
                """;

            var llamadas = SystemScopeCallScanner.Escanear("Demo.cs", fuente);
            var llamada = Assert.Single(llamadas);
            Assert.Equal("Metodo", llamada.Metodo);
            Assert.Equal(new[] { "motivo no permitido" }, llamada.Motivos);

            var infracciones = BuscarInfracciones(llamadas);
            Assert.Contains(infracciones, i =>
                i.Contains("Demo.cs", StringComparison.Ordinal)
                && i.Contains("Metodo", StringComparison.Ordinal)
                && i.Contains("motivo no permitido", StringComparison.Ordinal));
        }

        [Fact]
        public void Scanner_ExtraeMetodoTernarioEInterpolacion()
        {
            const string fuente = """
                public class Demo
                {
                    public void Ternario(bool activar)
                    {
                        using var _ = _tenantAccessor.BeginSystemScope(
                            activar ? "motivo activo" : "motivo inactivo");
                    }

                    public async Task Interpolado(int id)
                    {
                        using var _ = _tenantAccessor.BeginSystemScope($"job lote {id}");
                    }
                }
                """;

            var llamadas = SystemScopeCallScanner.Escanear("Demo.cs", fuente);

            Assert.Equal(2, llamadas.Count);
            var ternario = Assert.Single(llamadas, l => l.Metodo == "Ternario");
            Assert.Equal(new[] { "motivo activo", "motivo inactivo" }, ternario.Motivos);
            var interpolado = Assert.Single(llamadas, l => l.Metodo == "Interpolado");
            Assert.Equal(new[] { "job lote {id}" }, interpolado.Motivos);
        }

        [Fact]
        public void Scanner_IgnoraMencionesEnComentarios()
        {
            const string fuente = """
                /// <summary>Ver <see cref="ITenantScopeAccessor.BeginSystemScope"/></summary>
                public class Demo
                {
                    // _tenantAccessor.BeginSystemScope("en comentario");
                    public void Metodo()
                    {
                        /* BeginSystemScope("bloque") */
                    }
                }
                """;

            var llamadas = SystemScopeCallScanner.Escanear("Demo.cs", fuente);

            Assert.Empty(llamadas);
        }

        private static string BuscarArchivo(string nombre)
        {
            var actual = new DirectoryInfo(AppContext.BaseDirectory);
            while (actual != null)
            {
                var candidato = Path.Combine(actual.FullName, nombre);
                if (File.Exists(candidato))
                    return candidato;

                actual = actual.Parent;
            }

            throw new FileNotFoundException("No se encontró el archivo esperado: " + nombre);
        }
    }
}
