# Plan de mejoras — AgroForm

> **Fecha:** diciembre 2026
> **Alcance:** revisión técnica y funcional de toda la solución (`AgroForm.Web`, `AgroForm.Business`, `AgroForm.Data`, `AgroForm.Model`, `AgroForm.Tests`).
> **Contexto clave:** el sistema **no está en uso productivo**, así que los cambios incompatibles (breaking changes) son aceptables y conviene aprovechar para corregir de raíz en vez de parchear.

---

## Línea base verificada

| Ítem | Resultado |
|---|---|
| `dotnet build AgroForm.sln` | ✅ Compila sin errores |
| `dotnet test` | ✅ **340 tests pasan**, 0 fallos, 0 omitidos |
| Vulnerabilidades NuGet | 🔴 `System.Security.Cryptography.Pkcs` 9.0.4 → **1 alta + 1 moderada**; `BouncyCastle.Cryptography` 2.2.1 → 3 moderadas |
| Paquetes redundantes | `Microsoft.AspNetCore.Http.Abstractions`, `Microsoft.Extensions.Http` (NU1510) |
| Paquetes con versión inexistente | `Microsoft.Extensions.Http` / `Microsoft.Extensions.Http.Polly` piden `10.0.0-preview.2.25164.2`, se resuelve una versión distinta (NU1603) |
| Publish profiles | `TargetFramework` sigue en `net9.0` sobre un proyecto .NET 10 |
| CI/CD | No existe (`.github/workflows/` está vacío) |
| Migraciones EF | No existen; esquema SQL manual en `Script SQL/` |

**Conclusión de la línea base:** la suite de tests es una red de seguridad real (340 casos), lo que hace viable refactorizar con confianza. Los problemas graves **no** son de compilación sino de seguridad, aislamiento multi-tenant y deuda arquitectónica.

---

## Resumen ejecutivo

El sistema funciona y tiene una base razonable (servicios genéricos, `OperationResult`, Mapster, tests). Los riesgos serios están concentrados en **cuatro ejes**:

1. **Multi-tenancy agujereado.** El filtro por `IdLicencia` vive solo en `ServiceBase`, y varias consultas de negocio lo esquivan usando `_repository.Query()` o `_unitOfWork.Repository<T>().Query()`.
2. **Autorización débil en endpoints genéricos.** Cualquier usuario autenticado puede listar, crear y borrar licencias y usuarios porque `BaseController` expone el CRUD genérico sin verificar rol.
3. **Mass assignment y exposición de datos.** `UsuarioVM` incluye `PasswordHash`/`PasswordSalt` y se usa como modelo de entrada en `Create`/`Update` genéricos.
4. **Arquitectura en riesgo de estancarse.** Clases dios (`ReportService` 2.873 líneas, `SateliteService` 1.035, `PdfService` 863), `dynamic` + reflexión en `ActividadService`, `DateTime.Now` disperso, sin CI y sin migraciones.

La propuesta es ordenar el trabajo en **4 fases** con una regla simple: *nada nuevo de funcionalidad hasta cerrar la Fase 0*.

| Prioridad | Foco | Esfuerzo estimado |
|---|---|---|
| **P0 — Crítico** | Seguridad, aislamiento multi-tenant, autorización | ~8–9 semanas (el rediseño de multi-tenancy solo son ~6) |
| **P1 — Alto** | Integridad de datos, validación, arquitectura de acceso a datos | ~4–5 semanas |
| **P2 — Medio** | Robustez, rendimiento, observabilidad, DX/CI | ~4–5 semanas |
| **P3 — Bajo** | UX/UI, funcionalidades nuevas, deuda cosmética | continuo |

---

# FASE 0 — Crítico (seguridad y aislamiento)

> **Regla de la fase:** ningún endpoint debe poder leer o modificar datos de otra licencia, y ningún endpoint administrativo debe estar disponible para roles no autorizados. Al terminar, cada punto debe tener **test automatizado**.

## 0.1 Cerrar las fugas de multi-tenancy

> **Ver `plans/plan-multitenancy-2026-12.md`** para el rediseño completo. Esta sección es el resumen ejecutivo; ese documento detalla la arquitectura objetivo (query filters de EF, FKs compuestas, `ITenantScope`, RLS) y el plan de 10 PRs.

**Problema:** `ServiceBase` aplica el filtro por licencia en `GetAllAsync`, `GetByIdAsync` y `GetQuery()`, pero hay código que consulta el repositorio crudo y evita el filtro. En esos caminos un usuario de la licencia A puede leer, editar o borrar datos de la licencia B con solo cambiar un `id` en el request.

**Puntos concretos a corregir:**

| Archivo | Miembro | Problema |
|---|---|---|
| `AgroForm.Business/Services/ActividadService.cs:456` | `GetLaboresByAsync(int idActividad, ...)` | Lee la labor por id sin filtrar licencia |
| `AgroForm.Business/Services/ActividadService.cs:576` | `DeteleActividadAsync(...)` | Borra por id sin verificar pertenencia |
| `AgroForm.Business/Services/ActividadService.cs:592` | `UpdateActividadAsync(...)` | Actualiza por id sin verificar pertenencia |
| `AgroForm.Business/Services/ReportService.cs` | varios métodos | Mezcla `GetQuery()` (bien) con `_unitOfWork.Repository<T>().Query()` (sin filtro) |
| `AgroForm.Business/Services/CierreCampaniaService.cs` | `GenerarReporteCierreAsync` | Consulta la campaña sin filtrar licencia |

**Cómo resolverlo:** no parchear método por método. El rediseño completo está en `plans/plan-multitenancy-2026-12.md` y se resume en:

1. **Congelar la superficie**: tests de arquitectura que impiden agregar nuevos accesos crudos al repositorio y que exigen que toda entidad declare su categoría de tenant.
2. **Mover la garantía al modelo**: `IdLicencia` NOT NULL y FKs compuestas `(IdX, IdLicencia)` → la base rechaza referencias cruzadas.
3. **Mover el filtro a EF Core**: global query filters (`"TenantFilter"`, EF 10) → `_context.Set<T>()` ya viene filtrado; los ~50 sitios de fuga dejan de ser un riesgo.
4. **Mover la escritura a `SaveChanges`**: interceptor que setea/valida `IdLicencia` y `[NonUpdatable]` extendido para matar el mass assignment.
5. **Sacar el tenant de los claims**: `ITenantScope` inmutable por request, licencia activa en sesión, `[RequireTenant]` → 403.
6. **RLS en SQL Server** con login de aplicación sin ownership, como cuarta capa.

Los puntos concretos de la tabla anterior se resuelven solos con los pasos 2–4; no hace falta reescribirlos uno por uno.

**Criterio de aceptación:** un test por cada endpoint tocado que simule "usuario de licencia A pide recurso de licencia B" y espere `Success == false` y código 403/404, sin efectos en la base. Además, el test genérico "toda entidad de tenant devuelve solo la licencia activa" debe pasar para **todas** las entidades del modelo.

## 0.2 Autorización en el CRUD genérico de `BaseController`

**Problema:** `BaseController<TEntity, TDto, TService>` expone `GetAll`, `Create`, `Update`, `Delete`, `GetAllDataTable` en **todos** los controladores que heredan, sin importar el rol. Combinado con que `LicenciaController`, `UsuarioController` y `AdministradorController` heredan de ahí, resulta que **cualquier usuario autenticado** (incluso un operario) puede:
- `GET /Licencia/GetAll` → ver todas las licencias del sistema,
- `POST /Licencia/Create` → crear licencias,
- `POST /Usuario/Create` → crear usuarios (y elegir rol/licencia),
- `DELETE /Usuario/Delete/{id}` → borrar usuarios,
- `GET /Administrador/GetAll` → ver administradores.

Solo `GetById` llama `ValidarAutorizacion()` (y aun así sin roles).

**Cómo resolverlo:**

1. Convertir los métodos genéricos de `BaseController` en `protected` (no acciones públicas) y **eliminar las rutas heredadas**. Esto es un breaking change aceptado: cada controlador declara explícitamente sus endpoints y sus roles.
   - Alternativa menos invasiva (si se quiere evitar reescribir todas las vistas de golpe): mantenerlos `public virtual` pero sobrescribirlos en los controladores sensibles con `[NonAction]` y agregar `ValidarAutorizacion(new[] { Roles.Administrador })` en la base para los cuatro verbos de escritura.
2. Definir una política de autorización declarativa en lugar de chequeos manuales: `[Authorize(Policy = "Administrador")]` con policies registradas en `Program.cs`, y un `AuthorizationHandler` que resuelva `IdLicencia` del claim.
3. `ValidarAutorizacion` hoy lanza `AccessViolationException`, que **no está contemplada** en `HandleException` ni en el middleware de errores → el usuario recibe un **500** en lugar de un 403. Unificar en `UnauthorizedAccessException` (o capturar ambas) y devolver 403 con JSON cuando sea AJAX.

**Criterio de aceptación:** matriz de endpoints × roles en un test parametrizado (xUnit `[Theory]`) que verifique 403 para los roles no permitidos.

## 0.3 Mass assignment en usuarios

**Problema:** `UsuarioVM` (`AgroForm.Web/Models/UsuarioVM.cs`) expone `PasswordHash`, `PasswordSalt`, `Rol`, `Activo`, `IdLicencia` y se usa como modelo de binding de `Create`/`Update` heredados. Un atacante puede:
- mandar un `PasswordHash` propio y fijar la contraseña de una cuenta,
- asignarse `Rol = SuperAdmin`,
- cambiar `IdLicencia`,
- y de paso, `GET /Usuario/GetAll` **devuelve los hashes y sales al navegador**.

**Cómo resolverlo:**

1. Separar el modelo de lectura del modelo de entrada:
   - `UsuarioListVM` (solo campos públicos, sin hash ni salt),
   - `UsuarioCreateVM` / `UsuarioUpdateVM` (sin hash, sin salt, sin `Activo`/`Rol` para no-admin),
   - `UsuarioSelfUpdateVM` (solo `Nombre`, `PhoneNumber`, `Password` con la contraseña actual).
2. Eliminar `PasswordHash`/`PasswordSalt` de todo VM público. Nunca deben salir del dominio.
3. Mapear explícitamente con Mapster configurado para **ignorar** `PasswordHash`, `PasswordSalt`, `IdLicencia`, `RegistrationUser`, `RegistrationDate` en el sentido VM → entidad.
4. Agregar `[Bind]`/`[FromBody]` con tipos acotados, y no reutilizar la entidad de dominio como contrato.

## 0.4 IDOR en `AccessController.UpdateUserProfile`

**Problema:** `AgroForm.Web/Controllers/AccessController.cs` recibe `dynamic perfilData`, toma el `id` del **payload** (no de la sesión) y actualiza ese usuario. Cualquier usuario autenticado puede modificar el perfil de otro cambiando el `id`.

**Cómo resolverlo:** reemplazar `dynamic` por un VM tipado, ignorar cualquier `id` enviado y usar siempre `_userContext.IdUsuario` (o el claim `NameIdentifier`). Agregar validación de contraseña actual cuando se cambia contraseña y `[Required]`/`[EmailAddress]`/largos en el VM.

## 0.5 `DeletePagoLicencia` mal ubicado

**Problema:**
- `LicenciaController.DeletePagoLicencia` está decorado `[HttpGet]` y **modifica estado** → CSRF trivial (un `<img src>` en un mail lo dispara).
- `AdministradorController.DeletePagoLicencia` no valida rol.

**Cómo resolverlo:** pasar a `[HttpPost]`/`[HttpDelete]` con antiforgery (ya está validado globalmente, pero el `GET` lo esquiva porque solo aplica a verbos de escritura), y exigir `Roles.Administrador`. Revisar todos los `[HttpGet]` que mutan: es un patrón que suele repetirse.

**Detección sistemática:** grep de acciones `[HttpGet]` que llamen a `_service.DeleteAsync|UpdateAsync|CreateAsync`. Convertir todas.

## 0.6 Endurecer login y sesión

| Problema | Ubicación | Acción |
|---|---|---|
| Sin rate limiting | `Program.cs` | `builder.Services.AddRateLimiter(...)`: política fija por IP + por usuario en `Access/Login` (ej. 5 intentos / 15 min) |
| Bloqueo por intentos fallidos **solo en sesión** (`AccessController.Login`, 3 intentos/15 min) | `AccessController.cs` | Se evade borrando la cookie de sesión. Persistir `IntentosFallidos` + `BloqueadoHasta` en `Usuario` |
| Hash legacy HMACSHA512 | `UsuarioService` | OK como fallback, pero **forzar el rehash** al login y programar eliminación del fallback |
| `SuperAdmin` inconsistente | `IUserContext.IsSuperAdmin` mira solo el rol; el login mira `user.SuperAdmin` (booleano) | Unificar: un solo concepto, derivado del rol |
| Cookie 180 min con sliding sin renovación absoluta | `Program.cs` | Agregar `Cookie.MaxAge`/reautenticación absoluta para acciones sensibles |
| Sin cabeceras de seguridad | `Program.cs` | `X-Frame-Options`, `Content-Security-Policy` (mínimo `frame-ancestors 'none'`), `Referrer-Policy`, `Permissions-Policy` |
| Secretos en `appsettings.Development/Production.json` (SQL, Copernicus, API key) | raíz del repo | Mover a **User Secrets** (dev) y variables de entorno/Key Vault (prod); rotar las credenciales ya filtradas en el historial |

## 0.7 Corregir `Program.cs`

Problemas concretos detectados:

1. **Doble registro de MVC:** `AddControllersWithViews(...)` + `AddControllers().AddJsonOptions(...)`. El segundo registro puede no aplicar el filtro de antiforgery ni las `JsonOptions` que se esperan. Dejar **uno solo** con ambas configuraciones.
2. **`AddDataProtection()` invocado dos veces** con configuración distinta (una sin lifetime, otra con 90 días). Dejar una sola.
3. **`UseStatusCodePagesWithReExecute` duplicado** (`/Home/Error` y luego `/404`); el segundo es código muerto y confuso.
4. **`UseExceptionHandler` dos veces** (uno con `"/Home/Error"`, otro con lambda). El segundo gana; el primero es ruido.
5. **HTTPS redirection a `5001`** en desarrollo, pero `launchSettings` usa `7001`. En dev, cualquier request HTTP termina en un puerto que no escucha.
6. **`Cache-Control: public, max-age=31536000` para TODOS los archivos estáticos**, incluidos `site.js` y los CSS. Después de un deploy, los usuarios siguen con el JS viejo hasta un año. Implementar *cache busting* (hash en el nombre o `asp-append-version`) y dejar `no-cache` para HTML.
7. **CORS fallback inseguro:** si no hay `Cors:AllowedOrigins`, permite **cualquier** host `localhost` en cualquier puerto. En producción, si la config falta, debería fallar cerrado.
8. **Serilog en `MinimumLevel.Warning`** y `Filter.ByExcluding(UnauthorizedAccessException)`: se pierde trazabilidad de negocio y de intentos de acceso indebido (justo lo que hay que auditar). Subir a `Information` para el namespace propio y **loguear** los accesos denegados.
9. **`Log.Error($"- Environment: {environment}")`** en cada arranque: ensucia el log y dispara alertas falsas.
10. **Sin `UseSerilogRequestLogging()`**, sin `app.UseHsts()` en dev, y `/health` devuelve siempre `Healthy` sin chequear la base.

---

# FASE 1 — Alto (integridad y arquitectura de datos)

## 1.1 Migraciones EF Core en lugar de SQL manual

**Problema:** no hay migraciones. El esquema vive en `Script SQL/` (con un `base_datos.sql` que hace `DROP DATABASE`) y `AppDbContext` se mantiene a mano. Cualquier cambio de modelo es un riesgo de desincronización entre entornos.

**Acción:**
1. Generar una migración *baseline* (`dotnet ef migrations add InitialCreate`) contra una base vacía y marcar las existentes con `--no-build`/historial si hiciera falta.
2. Reemplazar `Script SQL/base_datos.sql` por seeds idempotentes (`HasData` o un seeder en código).
3. Documentar el flujo: `dotnet ef migrations add X` → revisar SQL generado → `database update`.
4. (Opcional recomendado) Evaluar `dotnet ef migrations bundle` para deploy sin SDK.

## 1.2 Limpiar `AppDbContext`

- **Configuraciones duplicadas** de `HasOne<Licencia>()` (bloques repetidos en `Catalogo` y `Pulverizacion`): consolidar y mover a clases `IEntityTypeConfiguration<T>` por entidad.
- **Auditoría manual en `SaveChangesAsync`**: hoy sobrescribe `RegistrationDate`/`ModificationDate` de forma global. Revisar que respete entidades sin esas propiedades y usar `TimeHelper.GetArgentinaTime()`.
- **Borrado lógico vs físico**: definir una política única. Hoy conviven `DeleteAsync` físico y banderas `Activo`. Recomendación: `IsDeleted` + query filter global *combinado* con el filtro de licencia que ya hace `ServiceBase`.
- **Índices**: agregar índices en `(IdLicencia, IdCampania)`, `(IdLote, IdCampania)` y FKs usadas en reportes; hoy los reportes hacen `Include` masivo sin índices de apoyo.

## 1.3 Eliminar `dynamic` y reflexión de `ActividadService`

**Problema:** `ActividadService` maneja `Siembra`, `Cosecha`, `Pulverizacion`, `Fertilizacion`, etc. con repositorios `dynamic`, diccionarios de propiedades por reflexión y `ILabor`. Es la clase más frágil del sistema: no hay seguridad de tipos, los errores aparecen en runtime y es muy difícil de testear.

**Acción:** modelar la jerarquía con una **tabla única de actividades + tabla de detalle por tipo**, o con un patrón *strategy* tipado (`IActividadHandler<T>`). Dado que el sistema no está en uso, conviene ir a un modelo único:

```
Actividad (Id, IdLicencia, IdCampania, IdLote, TipoActividad, Fecha, ...)
  └─ ActividadSiembra / ActividadPulverizacion / ... (FK 1:1 a Actividad)
```

Beneficios: reportes con un solo `JOIN`, sin reflexión, filtros de licencia uniformes y tests directos.

## 1.4 Validación de entrada con DataAnnotations / FluentValidation

**Problema:** hay apenas **3 `[Required]` en todo el proyecto**. Las validaciones son `if` manuales dispersas en controllers y services, y `ModelState.IsValid` se consulta a veces después de las guardas.

**Acción:**
1. Elegir **una** estrategia. Recomendación: **FluentValidation** para reglas de negocio (más expresivo, testeable) y `DataAnnotations` solo para binding básico.
2. Registrar validadores y un `ActionFilter` que corte con 400 + `GenericResponse` antes de tocar el service.
3. Reglas mínimas: largos de nombre, emails, superficies > 0, fechas dentro de campaña, coordenadas válidas, unidades permitidas.
4. Validación **de negocio** en el service (no en el controller): pertenencia a licencia, campaña abierta, lote no cosechado, etc.

## 1.5 Errores y respuestas consistentes

**Problema:** conviven `BadRequest(string)`, `BadRequest(gResponse)`, `NotFound(gResponse)`, `StatusCode(500, gResponse)` y respuestas anónimas `new { success, message }`. El frontend tiene que adivinar la forma.

**Acción:**
- Un único `ApiResponse<T>` (o reutilizar `GenericResponse<T>`) y un `IAsyncActionFilter` que normalice excepciones → 400/403/404/500 con el mismo contrato.
- Un **manejador global** que traduzca:
  - `UnauthorizedAccessException` → 401/redirect login,
  - `AccessViolationException` → **403**,
  - `KeyNotFoundException` → 404,
  - `DbUpdateConcurrencyException` → 409,
  - resto → 500 genérico sin filtrar `ex.Message` al cliente (hoy `HandleException` devuelve `ex.InnerException.Message` al navegador → filtra detalles internos de SQL).
- `HandleException` hoy expone mensajes de excepción al cliente. En producción debe devolver un mensaje genérico + `traceId`.

## 1.6 Unificar `TimeHelper` (sacar `DateTime.Now`)

**Ubicaciones detectadas:** `AccessController.GetTrialLicenseInfo`, `ActividadRapidaVM.Fecha`, `Views/Administrador/Index.cshtml`, `Views/Shared/Components/ActividadRapida/Default.cshtml`, footer de `PdfService`.

**Acción:** reemplazar por `TimeHelper.GetArgentinaTime()` y agregar un test/analizador que falle si aparece `DateTime.Now` o `DateTime.Today` en el código fuente (excepto en `TimeHelper`).

## 1.7 Unificar el manejo de `IdLicencia == null` (`IOptionalLicenciaEntity`)

Hoy la semántica "global" está dispersa. Formalizarla en `ServiceBase` con un helper (`EsVisibleParaLicencia(entity, idLicencia)`) y tests dedicados a: lectura global, edición por dueño, borrado protegido.

---

# FASE 2 — Medio (robustez, rendimiento, DX)

## 2.1 Observabilidad

- Serilog a `Information` + sinks estructurados (archivo con `rollingInterval: Day`, retención 30 días).
- `app.UseSerilogRequestLogging()` con `EnrichDiagnosticContext` (usuario, licencia, endpoint).
- Correlación: `TraceIdentifier` en cada respuesta de error.
- Auditar acciones sensibles (login, cambios de rol, cambios de licencia, borrados) en una tabla `Auditoria`.
- `/health` real con `AddHealthChecks().AddDbContextCheck<AppDbContext>()` y `/health/ready` + `/health/live`.

## 2.2 Rendimiento

| Problema | Acción |
|---|---|
| `ReportService` con `Include` profundos y sin paginación | Consultas proyectadas con `Select` a DTO, paginación server-side, `AsNoTracking()` |
| `GetAllDataTable` devuelve **todas** las filas | Server-side processing de DataTables (`start`, `length`, `search`, `order`) |
| Catálogos (cultivos, tipos de actividad, monedas) consultados en cada request | `IMemoryCache` con invalidación al escribir |
| `AddDbContext` con retry 5× y timeout 60s | Revisar: un retry de 5 × 30s puede colgar un request 3 minutos. Bajar a 2–3 con tiempos cortos y circuit breaker |
| `ResponseCompression` sin Brotli explícito | Habilitar Brotli + gzip y comprimir JSON |
| `QuerySplittingBehavior.SplitQuery` global | Correcto para `Include` múltiples; revisar reportes con muchas colecciones |

## 2.3 Frontend

- **Unificar versiones:** el layout usa Bootstrap 5.3.3 / DataTables 2.1.8, la página de Admin usa 5.3.2 / 1.13.6. Fijar una sola versión (idealmente vía `libman.json` o un bundle local, no CDN con versiones cruzadas).
- **Extraer CSS repetido:** los reportes tienen 200–250 líneas de `<style>` inline cada uno, duplicando tarjetas KPI y tabs. Mover a `wwwroot/css/reportes.css`.
- **Componente único de selector de moneda:** hoy hay 3 implementaciones distintas de `cambiarMoneda()`.
- **Revisar `@Html.Raw(JsonSerializer.Serialize(...))`** en `Reporte/Aplicaciones.cshtml` y `Reporte/Cosecha.cshtml`: escapar `</script>` y caracteres Unicode para evitar XSS por datos.
- **Reemplazar `innerHTML`** por `textContent` o plantillas con escape en los spinners y en el render de reportes.
- **Dark theme:** faltan overrides del sidebar (usa `#2c3e50` hardcodeado) y hay valores de `border-radius` inconsistentes.
- **Accesibilidad:** foco visible, `aria-label` en botones de ícono, contraste en modo oscuro.
- **i18n de números:** con cultura `es-AR` y coma decimal, hay parseos en JS con `parseFloat` que rompen. Centralizar en un helper `parseNumeroAR`.

## 2.4 Testing

Estado actual: 340 tests, buena cobertura de services. Faltantes:

1. **Tests de autorización por endpoint** (matriz rol × endpoint) — cubre 0.2.
2. **Tests de aislamiento multi-tenant por endpoint** — cubre 0.1.
3. **Tests de IDOR** (perfil propio vs ajeno, licencia ajena).
4. **Tests de validación** (FluentValidation).
5. **Tests de integración con SQL Server real** (Testcontainers) para SP, FKs e índices: InMemory no los valida.
6. **Tests de regresión XSS** para los `Html.Raw`.
7. **Cobertura mínima exigida en CI** (ej. 70 %, con excepción de vistas Razor).

## 2.5 DevOps / DX

1. **CI en GitHub Actions:** `dotnet restore` → `build -warnaserror` (o al menos fallar en `NU1902/NU1903`) → `test` → `dotnet list package --vulnerable --include-transitive` → publicar artefacto.
2. **Formato:** `dotnet format` en CI (validación, no auto-fix) y `.editorconfig` consensuado.
3. **`Directory.Build.props`** para centralizar `TargetFramework`, `Nullable`, `TreatWarningsAsErrors` por proyecto.
4. **Corregir publish profiles:** `net9.0` → `net10.0`; mover credenciales FTP/WebDeploy fuera del `.pubxml` (hoy hay un `.pubxml.user` con rutas y config en el repo).
5. **`.gitignore`**: verificar que `keys/`, `logs/`, `satelite-tiles/`, `repomix-output.xml` y los `appsettings.*.json` con secretos no se versionen.
6. **`AGENTS.md` ya documenta bien el flujo**; falta que la CI lo haga cumplir.
7. **Limpiar paquetes:** quitar `Microsoft.AspNetCore.Http.Abstractions` y `Microsoft.Extensions.Http` (NU1510), fijar versiones preview coherentes (NU1603), actualizar `System.Security.Cryptography.Pkcs` y `BouncyCastle.Cryptography` por las vulnerabilidades.

## 2.6 Reducir clases dios

| Clase | Líneas | Propuesta |
|---|---|---|
| `ReportService` | 2.873 | Partir por dominio: `ReporteActividadesService`, `ReporteCostosService`, `ReporteCosechaService`, `ReporteComparativaService` |
| `SateliteService` | 1.035 | Separar `CopernicusAuthService` (OIDC/token), `CopernicusTileService` (caché de tiles), `IndicesSatelitalesService` (series/STAC) |
| `PdfService` | 863 | Extraer builders por tipo de reporte + un `PdfLayoutBuilder` común |
| `ActividadService` | 625 | Resolver con 1.3 |

Regla: cada service < 400 líneas y una sola responsabilidad.

## 2.7 Limpieza de `TODO`/`FIXME`

198 marcas en 51 archivos. Triaje: convertir en issues, resolver o eliminar. No dejarlos crecer.

---

# FASE 3 — Bajo (funcional y UX)

## 3.1 Funcionalidades candidatas

Evaluar con el negocio (el sistema no está en uso, es el momento de decidir el alcance real):

1. **Onboarding y multi-licencia:** un usuario hoy pertenece a una licencia; ¿debe poder cambiar de licencia sin re-loguear? Ya existe "simulación" en `SimulacionController`, pero es frágil. Formalizar un selector de licencia activa.
2. **Campaña activa por defecto:** hoy se elige por claim/sesión. Definir regla (última abierta, o explícita).
3. **Notificaciones:** alertas de campaña por cerrar, tareas vencidas, índices satelitales fuera de rango (NDVI bajo).
4. **Auditoría visible:** pantalla de historial de cambios por entidad.
5. **Exportación:** CSV/Excel además de PDF; exportar desde DataTables con filtros aplicados.
6. **Adjuntos por actividad:** fotos de labores, remitos, análisis de suelo.
7. **Offline-first móvil:** el productor carga labores en el campo sin señal. Requiere PWA + cola de sync; evaluar costo/beneficio.
8. **Integraciones:** clima (ya hay `RegistroClima`), dolar (ya hay `DolarApi`), y evaluar SENASA / granos.
9. **Roles granulares:** hoy `Roles` es un enum plano (`Administrador`, `SuperAdmin`, etc.). Si el negocio lo pide, pasar a permisos por acción.
10. **Recuperación de contraseña** self-service (hoy parece manual).

## 3.2 UX/UI

Basado en la auditoría existente (`docs/ai/ui-ux-audit-report.md`), que sigue siendo válida en lo visual aunque sea histórica en lo técnico:

1. Design system mínimo: variables de color, espaciado, radios y tipografía; componentes de tarjeta, tab y modal únicos.
2. Unificar el patrón de "tabla + filtros + exportar" en un partial reutilizable.
3. Estados vacíos y de carga consistentes (skeletons en vez de spinners sueltos).
4. Mensajes de error en español, accionables, sin `ex.Message` crudo.
5. Formularios: validación inline, `inputmode`/`step` correctos para decimales con coma.
6. Responsive real en las pantallas de carga de labores (hoy son tablas anchas).

## 3.3 Documentación

- Reemplazar `docs/ai/` por documentación viva: arquitectura, modelo de datos (diagrama), flujo de autorización, guía de multi-tenancy, cómo correr y cómo deployar.
- ADRs (Architecture Decision Records) para las decisiones de las Fases 0–2.
- Mantener `AGENTS.md` (ya está bien) y agregar el contrato de endpoints.

---

# Roadmap propuesto

La Fase 0 es más grande de lo que parecía: el rediseño de multi-tenancy solo son ~6 semanas. Se ordena para que cada semana deje algo cerrado y verificable. Estado diciembre 2026: MT-1 a MT-9 implementados; ver `plans/plan-multitenancy-2026-12.md` seccion 11.

```
Semana 1   ── MT-1 Congelar superficie (tests de arquitectura)
Semana 2   ── MT-2 Modelo: TenantEntity, FKs compuestas, catálogos con override
Semana 3   ── MT-3 Query filters + MT-4 escritura (SaveChanges)
Semana 4   ── MT-5 Simplificar ServiceBase + eliminar ~50 accesos crudos
Semana 5   ── MT-6 Grafo de FKs + MT-8 endpoints satelitales
Semana 6   ── MT-7 Tenant context (fuera de claims) + MT-9 RLS
Semana 7   ── 0.2 Autorización en BaseController + 0.3 mass assignment
Semana 8   ── 0.4 IDOR + 0.5 GETs que mutan + 0.6 login/rate limit/secretos
Semana 9   ── 0.7 Program.cs + cierre Fase 0 (regresión completa)
────────────────────────────────────────────────────────────────────────
Semana 10  ── 1.1 Migraciones baseline (ya cubierta por MT-2) + 1.5 errores consistentes
Semana 11  ── 1.4 Validación (FluentValidation) + 1.6/1.7
Semana 12  ── 1.3 Modelo único de actividades (diseño)
Semana 13  ── 1.3 implementación
────────────────────────────────────────────────────────────────────────
Semana 14  ── 2.5 CI + 2.6 limpieza de paquetes + 2.1 observabilidad
Semana 15  ── 2.2 rendimiento (DataTables server-side, reportes, caché)
Semana 16  ── 2.3 frontend (CSS, versiones, XSS, moneda)
Semana 17  ── 2.4 tests de integración + cobertura + 2.7 clases dios (inicio)
────────────────────────────────────────────────────────────────────────
Después    ── Fase 3 según prioridad de negocio
```

`MT-x` son los pasos de `plans/plan-multitenancy-2026-12.md`.

Supuestos: 1 desarrollador full-time con conocimiento del dominio; las estimaciones son de esfuerzo neto, sin buffer. Si se puede sumar una segunda persona, MT-7/MT-8/MT-9 y 0.2–0.7 son paralelizables a partir de la semana 5.

---

# Definición de "terminado" por fase

**Fase 0**
- [ ] Toda entidad del modelo declara su categoría (`ITenantEntity` / `IGlobalEntity`); test de arquitectura lo verifica.
- [ ] Global query filters activos: `_context.Set<T>()` filtra por licencia para todas las entidades de tenant.
- [ ] `IndiceSatelital`, `LogConsultaSatelital` y `LoteGeometria` incluidos en el modelo tenant (hoy se escapan).
- [ ] FKs compuestas `(IdX, IdLicencia)`: la base rechaza referencias cruzadas.
- [ ] `SaveChanges` impide crear/modificar/borrar filas de otra licencia y setea `IdLicencia`/auditoría.
- [ ] No quedan accesos crudos al repositorio fuera de `ISystemQuery` (test de arquitectura en 0).
- [ ] RLS activo en SQL Server con login de aplicación sin ownership.
- [ ] Ningún endpoint permite acceso cruzado entre licencias (test por endpoint y test genérico por entidad).
- [ ] CRUD genérico de licencias/usuarios/admin solo para `Administrador`/`SuperAdmin`.
- [ ] `UsuarioVM` no expone ni acepta hash/salt/rol/licencia.
- [ ] `UpdateUserProfile` ignora el `id` del payload.
- [ ] Ningún `[HttpGet]` muta estado.
- [ ] Rate limiting activo en login; secretos fuera del repo.
- [ ] Acceso denegado → 403 (no 500).
- [ ] `dotnet test` verde con al menos N tests nuevos de seguridad.

**Fase 1**
- [ ] `dotnet ef migrations` es la única vía de cambio de esquema.
- [ ] Sin `dynamic` en `ActividadService`.
- [ ] Validación declarativa en todos los VMs de entrada.
- [ ] Contrato de error único y sin fuga de `ex.Message` al cliente.
- [ ] Cero `DateTime.Now` fuera de `TimeHelper`.

**Fase 2**
- [ ] CI verde en cada PR, incluyendo escaneo de vulnerabilidades.
- [ ] Cobertura ≥ 70 % en Business y Web (excluyendo vistas).
- [ ] P95 de los listados principales < 500 ms con datos de prueba realistas.
- [ ] Logs estructurados con usuario/licencia/endpoint en cada request.
- [ ] Ningún service supera 400 líneas.

**Fase 3**
- [ ] Design system aplicado; cero `<style>` inline en reportes.
- [ ] Una sola versión de Bootstrap y DataTables.
- [ ] Documentación de arquitectura y ADRs actualizados.

---

# Riesgos y mitigaciones

| Riesgo | Impacto | Mitigación |
|---|---|---|
| Refactor de `BaseController` rompe vistas existentes | Alto | Hacerlo en un branch, correr los 340 tests + smoke test manual de las 20 pantallas principales |
| Cambio del modelo de actividades (1.3) toca reportes y PDF | Alto | Congelar reportes con tests de snapshot antes de migrar; feature flag temporal |
| Migración baseline sobre base con datos | Alto | Probar en copia; `base_datos.sql` nunca sobre una base existente (ya advertido en `AGENTS.md`) |
| Rotación de credenciales expuestas | Medio | Coordinar con infraestructura antes de mover secretos |
| Tests de integración requieren SQL Server | Medio | Usar Testcontainers en CI o un contenedor efímero |
| Falta de contexto de negocio en Fase 3 | Medio | Validar alcance con el product owner antes de comprometer features |

---

# Anexo — Archivos clave por fase

**Fase 0**
`AgroForm.Web/Controllers/BaseController.cs` · `AccessController.cs` · `ActividadController.cs` · `LicenciaController.cs` · `UsuarioController.cs` · `AdministradorController.cs` · `AgroForm.Web/Models/UsuarioVM.cs` · `AgroForm.Business/Services/ServiceBase.cs` · `ActividadService.cs` · `ReportService.cs` · `CierreCampaniaService.cs` · `AgroForm.Web/Program.cs`

**Fase 1**
`AgroForm.Data/DBContext/AppDbContext.cs` · `Script SQL/*` · `AgroForm.Business/Services/ActividadService.cs` · todos los `*VM.cs` · `AgroForm.Web/Utilities/TimeHelper.cs`

**Fase 2**
`AgroForm.Web/Program.cs` · `AgroForm.Web/wwwroot/js/site.js` · `wwwroot/css/*` · `Views/Reporte/*` · `AgroForm.Business/Services/{Report,Satelite,Pdf}Service.cs` · `.github/workflows/*` · `Properties/PublishProfiles/*`

**Fase 3**
`Views/**` · `wwwroot/**` · `docs/**` · `AgroForm.Business/Services/UsuarioService.cs` (roles/permisos)
