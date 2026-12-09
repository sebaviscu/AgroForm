# AgroForm

App de gestión agrícola multi-licencia. ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server. UI y mensajes en español; identificadores en inglés salvo nombres de dominio ya existentes (`Campo`, `Lote`, `Campania`).

## Comandos

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
cd AgroForm.Tests.E2E; npm install; npx playwright install chromium; npm test
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CampoServiceTests"
dotnet run --project AgroForm.Web   # https://localhost:7001 (launchSettings)
```

No hay CI, lint, formatter ni migraciones EF. La verificación es build + tests. Los publish profiles de `AgroForm.Web/Properties/PublishProfiles/` ya declaran `net10.0`; verificalos antes de publicar. `version.md` es la ficha de la versión candidata (alcance, riesgos, despliegue, estado de la suite): actualizala al cerrar cada release.

## Configuración y datos

- La cadena de conexión se lee de `ConnectionStrings:SQL`. En Development se configura con `dotnet user-secrets` (`AgroForm.Web` ya tiene `UserSecretsId`); en producción, con la variable `ConnectionStrings__SQL`. `Program.cs` falla al arrancar si falta.
- `appsettings*.json` solo contiene configuración no sensible. Las credenciales de SQL, Copernicus y `Automation:ApiKey` van en user-secrets o variables de entorno; no las imprimas, repitas ni commitees.
- Cultura global `es-AR` con coma decimal; cuidado al parsear números en C# y JS.
- Logs de runtime: `AgroForm.Web/logs/logfile.txt` (Serilog, Warning+; excluye `UnauthorizedAccessException`).
- Esquema SQL manual en `Script SQL/`. `base_datos.sql` hace `DROP DATABASE`: no lo ejecutes sobre una base existente. `fks_compuestas.sql` agrega las FKs `(Id, IdLicencia)`, `IX_indices.sql` los índices, `sp_labores.sql` el SP de labores y `rls_multitenancy.sql` la seguridad. `rls_multitenancy.sql` se ejecuta aparte, con una cuenta administradora, y crea los logins `agroform_app`/`agroform_system` que deben usar `ConnectionStrings:SQL`/`SQLSystem`.
- `repomix-output.xml` es un snapshot generado de todo el repo; no lo edites ni lo uses como fuente.
- `docs/ai/` y `.windsurf/global_rules.md` son guías históricas. Contradicen al código en .NET 9/AutoMapper y son anteriores al rediseño de multi-tenancy; no las uses como verdad. Para tenancy, la fuente es `docs/adr/0001-multitenancy-por-licencia.md`.

## Arquitectura

- `AgroForm.Web` → `AgroForm.Business` → `AgroForm.Data` → `AgroForm.Model`; `AgroForm.Tests` referencia todos.
- Controllers heredan `BaseController<TEntity, TDto, TService>`; services heredan `ServiceBase<T>`; interfaces extienden `IServiceBase<T>`. Controllers solo orquestan; la lógica va en Services.
- Los services se auto-registran por convención (`*Service` + `I*Service`) desde `ServiceExtensions.AddApplicationServices()`. No edites `Program.cs` para agregar uno. No crees repositorios específicos; usá `IGenericRepository<T>`.
- Respuestas: `GenericResponse<T>` (`Success`, `Message`, `Object`, `ListObject`) en controllers; `OperationResult<T>` en services. Errores de controller con `HandleException(ex, mensaje, endpoint)`.
- El JSON sale camelCase: en JS se lee `response.success`, `response.object`, `response.listObject`.
- Mapeo con Mapster (`Adapt<T>()`, `Map<TSource,TDest>()`), configurado en `MapsterConfig.cs`. No AutoMapper.
- Fechas de negocio con `TimeHelper.GetArgentinaTime()`, nunca `DateTime.Now`.
- Ruteo: `[Route("[controller]/[action]")]` en `BaseController`; `GetById` queda `/Controller/GetById/{id}`. Ruta default: `Access/Login`.

## Multi-tenancy (crítico)

Cuatro capas; no agregues consultas que salteen el filtro:

1. **Query filters EF** (`"TenantFilter"` en `AppDbContext`) sobre toda entidad `ITenantEntity` (una licencia) y `IOptionalTenantEntity` (global + propia). Son fail-closed: sin scope activo no devuelven filas.
2. **Write guard** en `SaveChangesAsync`: completa `IdLicencia` en altas y rechaza altas/modificaciones/bajas de otra licencia (`TenantViolationException`).
3. **Scope de sistema explícito** (`ITenantScopeAccessor.BeginSystemScope`): única vía para login, consola de SuperAdmin y jobs. Usalo lo más cerca posible de la operación.
4. **RLS en SQL Server** (`Script SQL/rls_multitenancy.sql`) con login `agroform_app` y `TenantSessionContextInterceptor`, que publica `SESSION_CONTEXT` en cada conexión.

- Contratos en `AgroForm.Model/Tenancy`: `ITenantEntity` (estricta), `IOptionalTenantEntity` (global/override), `IGlobalEntity`. Toda entidad nueva debe declarar uno.
- Toda consulta de negocio debe partir de `GetQuery()` o `_repository.Query()`: ambos pasan por los query filters. No uses `IgnoreQueryFilters()` en producción: abrí un `BeginSystemScope` explícito y usá la consulta normal.
- El middleware de `Program.cs` construye el scope desde `IUserContext` (claims + sesión de simulación); nunca desde el cliente.
- SuperAdmin siempre opera dentro de una licencia simulada; la consola admin usa system scope.
- `IOptionalLicenciaEntity`: `IdLicencia == null` son registros globales; un usuario de licencia no puede editarlos ni borrarlos.
- `IEntityBaseWithCampania`: filtrá por `IdCampania`. Para listados usá `GetAllByCamapniaAsync()` (el typo es parte del código).
- No aceptes `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el cliente; salen de `IUserContext`/claims.
- Tests de contrato en `AgroForm.Tests/Security/`: si agregan una entidad sin categoría de tenancy, fallan.

## Seguridad y web

- Auth por cookie, esquema `"AgroFormAuth"`. Controllers con `[Authorize(AuthenticationSchemes = "AgroFormAuth")]`; acciones sensibles con `ValidarAutorizacion(new[] { Roles.Administrador })` (`SuperAdmin` siempre pasa).
- `AutoValidateAntiforgeryToken` es global. El header configurado es `X-CSRF-TOKEN`; `site.js` lo propaga desde la cookie. El header `RequestVerificationToken` que aparece en algunas vistas no es el configurado.
- Cookies `SecurePolicy.Always` y redirección HTTPS: usá `https://localhost:7001`.
- Vistas en `AgroForm.Web/Views/`; JS de vista en `wwwroot/js/views/`. Usá jQuery `$.ajax`, DataTables, Bootstrap 5 y SweetAlert; no `fetch` ni `alert()`.
- Helpers globales en `site.js`: `mostrarConfirmacion`, `mostrarExito`, `mostrarError`, `mostrarInfo`, `mostrarLoading`.
- No uses `@Html.Raw` con datos de usuario ni `innerHTML` sin escapar.

## Tests

- xUnit + Moq + EF Core InMemory. Los tests de services heredan `ServiceTestBase` y viven en `AgroForm.Tests/Services/`.
- Usá `AddTestDataAsync`, `TestUserAuth` y `TimeHelper.GetArgentinaTime()`; `result.Success`, no `IsSuccess`.
- InMemory no valida FKs, índices ni SQL. Para SP o comportamiento relacional, verificá contra SQL Server.
- Casos mínimos para un service multi-tenant: aislamiento por licencia, filtro por campaña, not found, validación y asignación de auditoría/campaña.

## Workflow

1. Buscá una implementación similar y copiá su estructura; no introduzcas patrones nuevos.
2. Cambio mínimo: no refactorices archivos no relacionados ni agregues dependencias/abstracciones.
3. Verificá con build y tests enfocados antes de afirmar que algo funciona.
4. No commitees salvo pedido explícito. Reportá archivos tocados y comandos ejecutados.

Runbooks detallados: `.opencode/skills/` (`agroform-*`). Agentes: `.opencode/agents/`.
