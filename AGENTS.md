# AgroForm

App de gestión agrícola multi-licencia. ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server. UI y mensajes en español; los nombres de dominio existentes están en español (`Campo`, `Lote`, `Campania`, `Gasto`) y no se traducen.

## Comandos

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CampoServiceTests"
dotnet run --project AgroForm.Web   # https://localhost:7001 (launchSettings)

cd AgroForm.Tests.E2E
npm install
npx playwright install chromium
npm test                            # requiere la app corriendo y credenciales AGROFORM_E2E_*
npm run test:runtime                # requiere la app corriendo; smoke público/CSP/librerías
```

- No corras `dotnet test AgroForm.sln`: incluye integración y necesita SQL Server. Esa suite usa LocalDB `(localdb)\MSSQLLocalDB` por defecto o `AGROFORM_SQL_ADMIN_CONNECTION`; crea/borra una base descartable y aplica los scripts reales de `Script SQL/`.
- E2E no levanta la app: Playwright apunta a `https://localhost:7001` (`AGROFORM_E2E_BASE_URL`), exige HTTPS y credenciales `AGROFORM_E2E_EMAIL/PASSWORD` (y `..._SUPERADMIN_...` para simulación); sin ellas omite escenarios. Detalle en `AgroForm.Tests.E2E/README.md`. `npm run test:runtime` no requiere credenciales y valida `/health` (Healthy <5 s), páginas públicas, CSP, librerías y exportaciones.
- CI: `.github/workflows/ci.yml` corre build Release, unitarios, integración con SQL Server 2022, `dotnet list package --vulnerable`, gitleaks y E2E estático (`tsc --noEmit` + `playwright test --list`). No corre la suite E2E completa. No hay lint, formatter ni migraciones EF.
- El build compila con 0 errores y warnings preexistentes de nullable/analyzers; no los corrijas si no son de tu cambio.
- `version.md` es el changelog del proyecto y conserva la ficha de la versión candidata (alcance, riesgos, despliegue, estado de la suite): al finalizar cada tarea agregá una entrada al inicio del log con fecha, qué se hizo, archivos tocados y verificación; al cerrar cada release actualizá la ficha. Los publish profiles de `AgroForm.Web/Properties/PublishProfiles/` ya declaran `net10.0`.

## Configuración y datos

- `Program.cs` exige `ConnectionStrings:SQL` y `ConnectionStrings:SQLSystem` al arrancar. La configuración local del entorno (connection strings, Copernicus, `Automation:ApiKey`, DataProtection, etc.) vive en `AgroForm.Web/appsettings.json` y `appsettings.{Environment}.json`, que están **ignorados por Git y nunca se versionan**. En producción también se pueden usar variables de entorno/bóveda (precedencia estándar).
- `AgroForm.Web/appsettings.example.json` es la única plantilla versionada y no contiene secretos ni credenciales reales. No volver a trackear `appsettings*.json` reales; verificar `.gitignore` y `git status` antes de commitear. No imprimir ni repetir secretos.
- Cultura global `es-AR` con coma decimal; cuidado al parsear números en C# y JS.
- Logs de runtime: `AgroForm.Web/logs/logfile.txt` (Serilog, Warning+; excluye `UnauthorizedAccessException`).
- Esquema SQL manual en `Script SQL/`. `base_datos.sql` hace `DROP DATABASE`: no lo ejecutes sobre una base existente. Para una base existente usá `migracion_2026_12.sql` (si falta) y `migracion_2027_04.sql` (Fase 2: tablas/columnas nuevas, incluidas `MarcasClienteAsesor` y `AdjuntosOrdenTrabajo`); después `IX_indices.sql`, `fks_compuestas.sql`, `sp_labores.sql` y `rls_multitenancy.sql` (con cuenta administradora). RLS crea los logins `agroform_app`/`agroform_system`, que deben coincidir con `ConnectionStrings:SQL`/`SQLSystem`.
- `repomix-output.xml` es un snapshot generado de todo el repo; no lo edites ni lo uses como fuente.
- `docs/ai/` y `.windsurf/global_rules.md` son guías históricas. Contradicen al código en .NET 9/AutoMapper y son anteriores al rediseño de multi-tenancy; no las uses como verdad. Para tenancy, la fuente es `docs/adr/0001-multitenancy-por-licencia.md`.

## Arquitectura

- `AgroForm.Web` → `AgroForm.Business` → `AgroForm.Data` → `AgroForm.Model`; `AgroForm.Tests` referencia todos.
- Controllers heredan `BaseController<TEntity, TDto, TService>`; services heredan `ServiceBase<T>`; interfaces extienden `IServiceBase<T>`. Controllers solo orquestan; la lógica va en Services.
- Los services se auto-registran por convención (`*Service` + `I*Service`) desde `ServiceExtensions.AddApplicationServices()`. No edites `Program.cs` para agregar uno. No crees repositorios específicos; usá `IGenericRepository<T>`.
- Respuestas: `GenericResponse<T>` (`Success`, `Message`, `Object`, `ListObject`) en controllers; `OperationResult<T>` (`Success`, `Data`, `ErrorMessage`, `ErrorCode`) en services. Errores de controller con `HandleException(ex, mensaje, endpoint)`.
- El JSON sale camelCase: en JS se lee `response.success`, `response.object`, `response.listObject`.
- Mapeo con Mapster (`Adapt<T>()`, `Map<TSource,TDest>()`), configurado en `MapsterConfig.cs`. No AutoMapper.
- Fechas de negocio con `TimeHelper.GetArgentinaTime()`, nunca `DateTime.Now`.
- Ruteo: `[Route("[controller]/[action]")]` en `BaseController`; `GetById` queda `/Controller/GetById/{id}`. Ruta default: `Access/Login`.

## Multi-tenancy (crítico)

Cuatro capas; no agregues consultas que salteen el filtro:

1. **Query filters EF** (`"TenantFilter"` en `AppDbContext`) sobre toda entidad `ITenantEntity` (una licencia), `IOptionalTenantEntity` (global + propia) e `ILicenciaVisibility` (tabla de visibilidad). Son fail-closed: sin scope activo no devuelven filas.
2. **Write guard** en `SaveChangesAsync`: completa `IdLicencia` en altas y rechaza altas/modificaciones/bajas de otra licencia (`TenantViolationException`).
3. **Scope de sistema explícito** (`ITenantScopeAccessor.BeginSystemScope`): única vía para login, consola de SuperAdmin y jobs. Usalo lo más cerca posible de la operación.
4. **RLS en SQL Server** (`Script SQL/rls_multitenancy.sql`) con login `agroform_app` y `TenantSessionContextInterceptor`, que publica `SESSION_CONTEXT` en cada conexión.

- Contratos en `AgroForm.Model/Tenancy` y `AgroForm.Model/EntityBase.cs`: `ITenantEntity` (estricta), `IOptionalTenantEntity` (global/override), `IGlobalEntity`, `ILicenciaVisibility`. Toda entidad nueva debe declarar uno; los tests de arquitectura fallan si no.
- Toda consulta de negocio debe partir de `GetQuery()` o `_repository.Query()`: ambos pasan por los query filters. No uses `IgnoreQueryFilters()` en producción: abrí un `BeginSystemScope` explícito y usá la consulta normal.
- El middleware de `Program.cs` construye el scope desde `IUserContext` (claims + sesión de simulación); nunca desde el cliente.
- SuperAdmin opera normalmente dentro de una licencia simulada; la consola admin usa system scope. El write guard lo exceptúa por diseño.
- `IOptionalLicenciaEntity`: `IdLicencia == null` son registros globales; un usuario de licencia no puede editarlos ni borrarlos.
- `IEntityBaseWithCampania`: filtrá por `IdCampania`. Para listados usá `GetAllByCamapniaAsync()` (el typo es parte del código).
- No aceptes `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el cliente; salen de `IUserContext`/claims.
- Tests de contrato en `AgroForm.Tests/Security/`: si agregan una entidad sin categoría de tenancy, fallan.
- API keys por licencia: entidad `ApiKeyLicencia` (`dbo.ApiKeysLicencia`, hash SHA-256, prefijo público). Endpoints `/ApiKey/*` sólo SuperAdmin; `/satelite/*` autentica con `IApiKeyService` y acota al lote/licencia de la clave. `Automation:ApiKey` es una credencial de sistema **global** sólo para `/api/automation/*` (dólar, resumen, lluvia): no debe usarse en el frontend ni en satélite; `SateliteController` y los servicios satelitales nunca la leen. Los únicos lectores permitidos de la configuración son `AutomationController` y `RateLimitPolicies.PartitionAutomatizacion` (test estático en `AgroForm.Tests/Security`). Las invocaciones de `/api/automation/lluvia/consultar` se auditan con `idLicencia` sin la clave ni payload. Migrar lluvia a API keys por licencia queda para Fase 2.
- La tabla `ApiKeysLicencia` se agrega en `base_datos.sql`, `migracion_2026_12.sql` y `rls_multitenancy.sql`; el rol de app sólo tiene SELECT sobre ella y los grants DML son por tabla (T2.4).
- **Guardia runtime de RLS** (`SqlTenantIsolationGuard`, `SqlTenantSecurityHealthCheck`): se ejecuta al arrancar (fail-fast en Production/Staging) y en `/health` (`sql-tenant-isolation`). Valida rol de app mínimo (sin `db_owner`/rol de sistema/owner/`sysadmin`), `TenantPolicy` habilitada (metadata con `VIEW DEFINITION` o fallback conductual fail-closed), `SQLSystem` distinta con rol de sistema y timeouts ≤5 s, sin exponer credenciales. El bypass `Tenancy:SkipSqlGuard`/`Tenancy:EnforceSqlGuard=false` sólo aplica en Development/Testing con log `Critical`; nunca en Production/Staging.
- **RLS sobre globales sensibles:** `Licencias` tiene lectura propia-o-sistema y escritura sólo sistema; `EmailEnviado` es sólo sistema y el rol de app no tiene DML. El login abre un `TenantScope` explícito de la licencia candidata recién tras validar credenciales/estado/email; `EmailAuditoriaService.RegistrarAsync` abre un system scope acotado y `ListarAsync`/`ObtenerAsync` exigen `IsSuperAdmin` + system scope. No agregues RLS a catálogos globales legítimamente compartidos (`PlanLicencia`, `Moneda`, `TipoActividad`, etc.).
- **Contratos fail-closed con scope de sistema:** `CampaniaService.GetCurrentByLicencia` exige scope activo no-sistema de la licencia pedida (no abre system scope); `LicenciaService.GetByIdAsync`/`GetAllAsync` restringen a la propia salvo SuperAdmin, y `ObtenerParaLoginAsync` sólo acepta el scope explícito de esa licencia; `SateliteService.ActualizarIndicesLoteAsync` exige `idLicenciaEsperada` y filtra el lote por `Id` + `IdLicencia` aun en system scope. No relajes estas guardas.
- **Invalidación de sesión:** `ValidarSesionAsync` cachea 60 s por usuario; cualquier cambio de autorización (rol/activo/email confirmado/licencia activa-prueba-suscripción o borrado) debe invalidar con `ISesionInvalidacionService` (por usuario o por licencia). Si agregás un flujo que cambie esos campos, llamá a la invalidación.
- **Gobernanza de system scopes:** `SystemScopeArchitectureTests` compara cada `BeginSystemScope` de `AgroForm.Business`/`AgroForm.Web` contra una allowlist explícita (archivo + método + motivo). Un uso nuevo exige actualizar el test y justificar el motivo; no abras scopes de sistema con `new TenantScope(..., esScopeSistema: true)` ni `AsSystem()` fuera de `TenantScopeAccessor`.

## Seguridad y web

- Auth por cookie, esquema `"AgroFormAuth"`. Controllers con `[Authorize(AuthenticationSchemes = "AgroFormAuth")]`; acciones sensibles con `ValidarAutorizacion(new[] { Roles.Administrador })` (`SuperAdmin` siempre pasa).
- `AutoValidateAntiforgeryToken` es global. El header configurado es `X-CSRF-TOKEN`; `site.js` lee el token del input `__RequestVerificationToken` (la cookie es HttpOnly) y lo agrega a los `$.ajax`. No uses el header `RequestVerificationToken`.
- Cookies `SecurePolicy.Always` y redirección HTTPS: usá `https://localhost:7001`.
- Librerías front-end self-host en `AgroForm.Web/wwwroot/lib/<paquete>/<version>/` (inventario y licencias en `wwwroot/lib/README.md`). No agregues CDNs, scripts inline ejecutables ni atributos `on*`: la CSP de `SecurityHeadersPolicy` es enforce (`script-src 'self'`, `script-src-attr 'none'`). Los datos de servidor para JS van por atributos `data-*`, no en scripts inline.
- Vistas en `AgroForm.Web/Views/`; JS de vista en `wwwroot/js/views/`. Usá jQuery `$.ajax`, DataTables, Bootstrap 5 y SweetAlert; no `fetch` en código nuevo (hay `fetch` legacy en `_Layout`).
- Helpers globales en `site.js`: `mostrarConfirmacion`, `mostrarExito`, `mostrarError`, `mostrarInfo`, `mostrarLoading`.
- No uses `@Html.Raw` con datos de usuario ni `innerHTML` sin escapar.
- `/health` usa `SqlConnectivityHealthCheck` y `SqlTenantSecurityHealthCheck` (`SqlConnection` directa, timeout 3–5 s, sin EF/reintentos; se ejecutan en paralelo). No volver a `AddDbContextCheck`: el primer sondeo construye el modelo EF y tarda ~11 s. El script `Script SQL/verificar_superadmin_consistencia.sql` es de sólo lectura.

## Tests

- xUnit + Moq + EF Core InMemory. Los tests de services heredan `ServiceTestBase` y viven en `AgroForm.Tests/Services/`.
- Usá `AddTestDataAsync`, `TestUserAuth` y `TimeHelper.GetArgentinaTime()`; `result.Success`, no `IsSuccess`.
- InMemory no valida FKs, índices ni SQL. Para SP o comportamiento relacional, verificá contra SQL Server con `AgroForm.Tests.Integration`.
- Casos mínimos para un service multi-tenant: aislamiento por licencia, filtro por campaña, not found, validación y asignación de auditoría/campaña.

## Workflow

1. Buscá una implementación similar y copiá su estructura; no introduzcas patrones nuevos.
2. Cambio mínimo: no refactorices archivos no relacionados ni agregues dependencias/abstracciones.
3. Verificá con build y tests enfocados antes de afirmar que algo funciona.
4. No commitees salvo pedido explícito. Reportá archivos tocados y comandos ejecutados.
5. Al finalizar cada tarea, agregá una entrada nueva al inicio del log de `version.md` con fecha, qué se hizo, archivos tocados y verificación (comandos y resultado real; si no aplica, decilo).
6. Antes de desplegar, revisá `docs/seguridad/auditoria-2026-12.md`: los P0 de código están cerrados, pero sigue abierta la rotación/purga manual de secretos históricos y key ring (P0.1), más el backlog P1/P2.

Skills en `.opencode/skills/` (`agroform-*`) y agentes en `.opencode/agents/` (`agroform-backend`, `agroform-frontend`, `agroform-reviewer`, `agroform-verifier`). Índice y ejemplos: `.opencode/README.md`. Cargá la skill que corresponda antes de improvisar.
