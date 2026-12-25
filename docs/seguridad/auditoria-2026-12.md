# Auditoría de seguridad — AgroForm (diciembre 2026)

- **Alcance:** revisión de código y configuración de todo el repositorio. No es un pentest, no se ejecutaron ataques ni scripts SQL contra una base existente.
- **Estado del proyecto:** en desarrollo, sin uso productivo. Se aceptan cambios incompatibles.
- **Base:** ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server, autenticación por cookie y RLS por `SESSION_CONTEXT`.
- **Documentos relacionados:** `AGENTS.md`, `docs/adr/0001-multitenancy-por-licencia.md`, `docs/produccion/`, `version.md`, `docs/seguridad/implementacion-2026-12.md`.

> Este documento no reproduce valores de secretos. Los hallazgos sobre credenciales históricas deben verificarse con acceso al historial de Git y a la bóveda de secretos.

## 1. Resumen ejecutivo

La base de multi-tenancy está bien encaminada: query filters fail-closed, write guard, FKs compuestas, RLS y tests de aislamiento. Los riesgos principales no están en el filtro de datos sino en la **superficie web** y en la **operación**:

1. **XSS almacenado** con escalada de Operador a Administrador/SuperAdmin.
2. **Credenciales y key ring de DataProtection en el historial de Git**, sin rotación/purga.
3. **Sesiones no revocables**: usuario/licencia/rol desactivados siguen operando hasta vencer la cookie.
4. **Escrituras heredadas sin control de rol** en varios controllers.
5. **Fail-closed de claims roto** porque la ausencia de `Licencia`/`Campania` se convierte en `0`.
6. **Auditoría y `IdLicencia` mass-assignables** desde DTOs.
7. **Logins SQL de RLS con contraseñas de ejemplo** y `CHECK_POLICY=OFF`.
8. **Entorno por defecto `Development`** si falta `ASPNETCORE_ENVIRONMENT`.

## 2. Estado de implementación (diciembre 2026)

Implementado y verificado en código/tests:

- [x] P0.2 XSS almacenado: helper `escapeHtml`, sinks de JS y view components corregidos, scripts locales con `asp-append-version` y tests estáticos de regresión.
- [x] P0.3 Revocación de sesión: `OnValidatePrincipal` revalida usuario/licencia/rol; caché de 1 minuto.
- [x] P0.4 Autorización de escrituras: controllers y acciones heredadas protegidas; el CRUD genérico falla cerrado y hay matriz rol/endpoint.
- [x] P0.5 Claims vacíos/rol inválido: `int?` para licencia/campaña y `GetRol` fail-closed.
- [x] P0.6 Mass assignment/auditoría: DTOs saneados, Mapster y `AppDbContext` endurecidos.
- [x] P0.7 RLS: claves obligatorias, `CHECK_POLICY=ON`, ownership/rol verificado y `BEFORE DELETE`.
- [x] P0.8 Contraseñas en logs: redacción en `HandleException`.
- [x] P0.9 Entorno seguro: default `Production`; `/health` único y `/404` implementado.
- [x] P1 Lockout persistente por cuenta, rate limit por cuenta, `ForwardedHeaders` y reset al expirar.
- [x] P1 RLS DELETE cross-tenant con tests de integración.
- [x] P1 Límite de paginación de reportes y validación de coordenadas de tiles.
- [ ] P0.1 Rotación/purga de secretos históricos y key ring: **requiere acción manual del owner** (no se puede hacer desde el código; no reescribir el historial sin autorización).
- [ ] P1 CSP/SRI/versiones fijas de CDN.
- [ ] P1 Cifrado/ACL del key ring.
- [ ] P1 API keys por licencia y cuotas satelitales.
- [ ] P1 Gate de dependencias y gitleaks full-history en CI (gitleaks depende de la purga). La dependencia vulnerable `Microsoft.Bcl.Cryptography` ya quedó fijada a 10.0.16.
- [ ] P2 MFA, reset de contraseña, auditoría administrativa y pentest.

Verificación de cierre: build 0 errores; **609/609** tests unitarios; **18/18** de integración (SQL Server/LocalDB, incluido RLS `DELETE`); `tsc --noEmit` y `playwright test --list` OK. La suite E2E autenticada sigue dependiendo de credenciales/datos semilla.

### 2.1. Correcciones surgidas de la validación externa (11 dic 2026)

La revisión independiente encontró huecos que se corrigieron antes del cierre:

- [x] XSS en view components del Home (`CamposActividades`, `ActividadReciente` y `TablaGastos`): se reemplazaron template strings/`.html()` por nodos jQuery con `.text()`, popovers en texto plano y sanitización de icono/color. Tests estáticos nuevos.
- [x] `BaseController.UpdateClaimAsync` dejó de ser una acción HTTP: `[NonAction] protected`; ya no se puede invocar por ruta para reemitir la cookie. Test de reflexión.
- [x] Edición de labores (`EditarLabor`): carga la fila real, valida licencia y copia solo campos editables; preserva `Registration*`, `IdLicencia` e `IdCampania`, propaga `NOT_FOUND`/`VALIDATION_ERROR` y no devuelve éxito si no actualizó. Tests de servicio.
- [x] RLS: la validación de claves se repite antes de cada `CREATE LOGIN` (no solo en el bloque 0), con tests de arquitectura.
- [x] Consola de Administración: `@Html.AntiForgeryToken()` + `$.ajaxPrefilter` que envía `X-CSRF-TOKEN`; los AJAX usan el header correcto.
- [x] Mass assignment en `Usuario.Create`, `RegistroClima.Create` y `Campania.Update`: ahora usan `MapEntradaSegura`; tests con controllers reales.
- [x] Respuestas de permisos: `AccessViolationException` se traduce a 403 en producción y 401/403 JSON para AJAX, en lugar de 500.
- [x] Dependencia vulnerable `Microsoft.Bcl.Cryptography` fijada a 10.0.16; `dotnet list package --vulnerable` sin hallazgos.
- [x] Documentación alineada (runbook, ADR, UAT, observabilidad, índice de producción).

La segunda validación externa agregó y corrigió:

- [x] XSS en `Home/Index.cshtml`: JS de filtros con `.text()`, popovers sin `data-bs-html` y test que escanea todas las vistas Razor.
- [x] Referencias cruzadas en labores: validación de ciclo/cultivo/catálogos en `ActividadService` y filtros `IdLicencia` en los JOIN de `sp_labores.sql`; test de ciclo ajeno.
- [x] Altas de SuperAdmin simulado: el write guard completa `IdLicencia` en entidades estrictas.
- [x] Permisos denegados: rethrow de `AccessViolationException` antes de los `catch` genéricos, con 401/403.
- [x] Fugas de `ex.Message` en PDF/labores: mensaje genérico y detalle solo en logs.
- [x] Fixture de integración: login de sistema único por corrida.
- [x] Dashboard de Operador: GET de campos/gastos del Home sin exigir Administrador.
- [x] Headers CSRF de vistas unificados en `X-CSRF-TOKEN`.
- [x] Grants RLS por tabla (T2.4): `agroform_app_role` sin DML de schema; permisos explícitos por tabla y `VIEW DEFINITION` sólo de metadata. FKs compuestas de `CicloCultivos`/padres opcionales: deuda P1 documentada.

### 2.2. `Automation:ApiKey` (credencial global de sistema)

`Automation:ApiKey` es una credencial de sistema **global** (no por licencia) usada únicamente por los endpoints `/api/automation/*` (cotizaciones del dólar, resumen semanal y lluvia automática). Su alcance y límites:

- No debe usarse en el frontend ni exponerse en HTML/JS; se envía en el header `x-api-key` desde el job/proceso que invoca la automatización.
- `SateliteController` y los servicios satelitales **nunca** leen `Automation:ApiKey`; usan API keys por licencia (`ApiKeyLicencia` + `IApiKeyService`), que resuelven la licencia desde la propia clave y no aceptan `idLicencia` del cliente.
- Los lectores de la configuración quedan acotados por test estático a `AutomationController` (autenticación de `/api/automation/*`) y `RateLimitPolicies.PartitionAutomatizacion` (partición del rate limit por huella de la clave, sin registrarla).
- Las invocaciones de `/api/automation/lluvia/consultar` se auditan en el log con `idLicencia` (nivel Information habilitado por override de Serilog), sin registrar la API key ni el payload.
- **Pendiente Fase 2:** migrar la lluvia automática a API keys por licencia (como satélite) para eliminar el alcance cross-license de la credencial global y reducir el impacto de una filtración.

## 3. Hallazgos priorizados

### P0 — Bloqueantes antes de exponer la aplicación

#### P0.1 — Secretos y key ring en el historial de Git

- **Evidencia:** versiones históricas de `AgroForm.Web/appsettings*.json` y `AgroForm.Web/keys/` (key ring) estuvieron versionadas. El árbol actual está limpio y el key ring actual está ignorado, pero el historial conserva los valores.
- **Impacto:** acceso a SQL/Copernicus/Automation con credenciales viejas y posibilidad de forjar cookies `AgroFormAuth` si el key ring histórico fue usado.
- **Acción:** rotar todas las credenciales y el key ring; purgar el historial con `git filter-repo`/BFG; forzar clones nuevos; cambiar gitleaks a escaneo full-history.
- **Aceptación:** `gitleaks detect` sobre historial completo sin hallazgos; credenciales viejas invalidadas; cookies emitidas con el key ring viejo rechazadas.

#### P0.2 — XSS almacenado con escalada de privilegios

- **Evidencia:** sinks con `.html()`/template strings e interpolación de datos de usuario en `wwwroot/js/views/campania.js`, `reporteCampos.js`, `cicloCultivo.js`, `campo.js`, `reporteCosecha.js` y `configuracion.js`. `CampoController`/`LoteController` no exigen rol Administrador para `Create`/`Update` heredados.
- **Escenario:** un Operador guarda un nombre de campo/lote con HTML/JS; un Administrador abre la grilla o un reporte y el script se ejecuta con su sesión, pudiendo usar el token CSRF y llamar endpoints administrativos.
- **Impacto:** escalada Operador → Administrador → SuperAdmin; robo de sesión y modificación de datos.
- **Acción:** escapar todo valor dinámico (`textContent`, `DataTable.render.text()`, helper `escapeHtml`), eliminar concatenación en `.html()`, agregar CSP con nonces/hashes y un test con payload `<img src=x onerror=...>`.
- **Aceptación:** el payload se muestra como texto en todas las pantallas y no ejecuta código.

#### P0.3 — Sesiones sin revocación

- **Evidencia:** `Program.cs` configura `AgroFormAuth` sin `Events.OnValidatePrincipal`; `BaseController.ValidarAutorizacion` confía en claims y no revalida usuario/licencia/rol en base.
- **Escenario:** usuario desactivado, licencia impaga, trial vencido o rol degradado conserva la cookie (hasta 30 días con `rememberMe`).
- **Acción:** `SecurityStamp`/`SessionVersion` en `Usuario`, validación en `OnValidatePrincipal`, invalidación al cambiar contraseña/rol/estado/licencia.
- **Aceptación:** desactivar usuario/licencia/rol invalida la siguiente request aun con `rememberMe`.

#### P0.4 — Escrituras heredadas sin autorización por rol

- **Evidencia:** `Gasto.Delete`, `CicloCultivo.Create/Update/Delete`, `RegistroClima.Create/Update/Delete`, `Actividad.Delete`, `Configuracion.ToggleEstadoFenologico`, `Moneda.ActualizarCotizacion`, `Satelite.ActualizarIndicesLote` y `Campo/Lote.Create/Update` no exigen Administrador.
- **Impacto:** un Operador puede borrar gastos, crear/editar ciclos, registros climáticos, configuraciones y campos/lotes.
- **Acción:** centralizar autorización por acción o aplicar `ValidarAutorizacion` en **todas** las escrituras; agregar matriz rol/endpoint.
- **Aceptación:** Operador recibe 403 en cada escritura administrativa; Administrador conserva acceso.

#### P0.5 — Claims vacíos se convierten en `0`

- **Evidencia:** `UserContext.User` usa `GetClaimValue<int>("Licencia")`/`("Campania")`; `UtilidadService` devuelve `default(int) = 0` si falta el claim. `Roles.Administrador = 0`.
- **Impacto:** se pierde el fail-closed de “sin licencia” y “sin campaña”; además un rol ausente/inválido puede interpretarse como Administrador.
- **Acción:** usar `int?` para licencia/campaña; no convertir ausencia en `0`; validar `Enum.IsDefined` y rechazar rol ausente/inválido.
- **Aceptación:** claim vacío ⇒ `IdLicencia=null`, request no-admin rechazada; rol ausente no satisface autorización.

#### P0.6 — `IdLicencia` y auditoría mass-assignables

- **Evidencia:** `EntityBaseWithLicenciaVM.IdLicencia` es `int` y se mapea desde el DTO; `EntityBaseVM` expone auditoría. `AplicarAuditoria` solo completa valores vacíos.
- **Impacto:** altas con `IdLicencia=0` pueden chocar con el write guard; un cliente puede falsificar `RegistrationUser`/`RegistrationDate`.
- **Acción:** quitar `IdLicencia` de DTOs de entrada o hacerlo nullable/ignorado; el servidor asigna siempre; sobrescribir auditoría en `Added`/`Modified`.
- **Aceptación:** alta sin `IdLicencia` funciona; un payload con licencia/auditoría ajena no altera los valores guardados.

#### P0.7 — Logins SQL de RLS con contraseñas de ejemplo

- **Evidencia:** `Script SQL/rls_multitenancy.sql` declara `@appPassword`/`@systemPassword` con placeholders y `CHECK_POLICY = OFF`.
- **Impacto:** si se ejecuta sin cambiarlos, `agroform_system` (bypass de RLS) queda con una clave conocida.
- **Acción:** exigir contraseñas por parámetro/variable, abortar si queda el placeholder, `CHECK_POLICY=ON`, verificar que `agroform_app` no sea owner ni miembro del rol de sistema.
- **Aceptación:** el script falla sin claves válidas; test de integración confirma que el login de app no puede saltar RLS.

#### P0.8 — Contraseñas en logs

- **Evidencia:** `LicenciaController.CreateWithAdmin` pasa `request` a `HandleException`; `BaseController.HandleException` serializa `ModelRequest` en el log.
- **Impacto:** `Usuario.Password`/`RepetirPassword` pueden quedar en texto plano en `logs/logfile*.txt`.
- **Acción:** no loguear cuerpos de request con secretos; redactar propiedades sensibles; test que provoque una excepción y verifique el log.
- **Aceptación:** el log no contiene contraseñas.

#### P0.9 — Entorno por defecto inseguro

- **Evidencia:** `Program.cs` usa `ASPNETCORE_ENVIRONMENT ?? "Development"`.
- **Impacto:** un despliegue sin variable habilita `UseDeveloperExceptionPage`, omite HSTS y puede filtrar detalles.
- **Acción:** exigir la variable o usar `Production` como default seguro.
- **Aceptación:** sin variable no se habilita DeveloperExceptionPage.

### P1 — Endurecimiento operativo

| Hallazgo | Acción |
|---|---|
| Lockout de login en sesión, evitable borrando cookie | Persistir contador por cuenta, backoff y rate limit por cuenta+IP |
| Rate limit solo por `RemoteIpAddress` y solo en login | `ForwardedHeaders` con proxies conocidos, límites en reportes/satélite/automatización |
| Sin CSP; CDNs sin SRI y con `latest`/sin versión fija | Fijar versiones, SRI/self-host y CSP Report-Only → enforce |
| RLS no bloqueaba `DELETE`; bypass de `db_owner` | **Implementado:** `BEFORE DELETE` en las 26 tablas de tenant y verificación de ownership/rol. Ver §2. |
| Grants RLS sobre todo `dbo` | **Implementado T2.4 (25/12/2026):** grants explícitos por tabla; `agroform_app_role` sin DML de schema, sin DML en `EmailEnviado`, sólo `SELECT` en `Licencias`/catálogos globales, `VIEW DEFINITION` sólo para metadata de la política y `EXECUTE` en `dbo`. `agroform_system_role` conserva DML para scopes de sistema. |
| System scope cambia la conexión y no la revierte al salir | Reset de conexión/`SESSION_CONTEXT` al disponer el scope o contexto separado |
| Key ring en disco sin cifrado/ACL explícita | Ruta absoluta fuera del publish, ACL, cifrado y rotación |
| Una sola `Automation:ApiKey` cross-license | **Documentado/auditado** (§2.2): credencial global sólo para `/api/automation/*`, nunca en frontend ni satélite, lectura acotada por test estático, comparación constante, rate limit y auditoría de `idLicencia`. Migrar lluvia a API keys por licencia queda para Fase 2. |
| `/health` duplicado (`MapHealthChecks` + `MapGet`) y exception handlers duplicados | Dejar un solo endpoint y probar base sana/caída |
| `/404` apunta a `Home/Error404`, que no existe | Implementar acción o redirigir a `Home/Error` |
| Paginación de reportes sin tope | Limitar `pagina`/`tamanoPagina` y rangos de fechas/tiles |
| CORS fallback a cualquier `localhost`; `AllowedHosts: "*"` | Configurar por entorno y denegar por defecto en producción |
| `Portable.BouncyCastle` viejo + `Microsoft.Bcl.Cryptography` con NU1903 | **Implementado:** BouncyCastle 2.7.0 y `Microsoft.Bcl.Cryptography` 10.0.16; `dotnet list package --vulnerable` sin hallazgos. Falta el gate en CI. |
| CI `gitleaks --no-git` y `dotnet list package --vulnerable` sin gate | Escaneo full-history y fallo del job ante hallazgos |

### P2 — Madurez

- MFA para Administrador/SuperAdmin.
- Flujo de cambio/reset de contraseña y gestión de sesiones activas.
- Auditoría de acciones administrativas (roles, licencias, simulación).
- CI de seguridad: gitleaks full-history, CodeQL/SAST, matriz de autorización y RLS DELETE.
- Pentest/E2E autenticado con XSS, CSRF, IDOR y simulación.
- Revisión periódica de RLS/FKs y cobertura de entidades opcionales.

## 4. Controles que ya están bien

1. Query filters multi-tenant fail-closed y tests de arquitectura.
2. Write guard en todas las sobrecargas de `SaveChanges*`.
3. `UpdateAsync`/`UpdateRangeAsync` copian solo propiedades mutables y excluyen tenant/auditoría/`[NonUpdatable]`.
4. Repositorio genérico sin `FindAsync` y con query filters.
5. RLS con `FILTER`/`BLOCK` y tests de integración de lectura/escritura/pool.
6. FKs compuestas `(Id, IdLicencia)`.
7. Cookie HttpOnly/Secure/SameSite y CSRF global con `X-CSRF-TOKEN`.
8. Restricciones de rol en usuarios, licencias, configuración, catálogos, cultivos, monedas y tipos de actividad.
9. Simulación de licencia solo SuperAdmin y limpieza en logout.
10. API key en satélite, validación de pertenencia y rate limit por lote.
11. Sin SQL concatenado con entrada de usuario en el flujo revisado.
12. Headers `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`, HTTPS/HSTS en producción.

## 5. Plan de mejora

### Fase 0 — Contención (P0)

- [ ] Rotar y purgar secretos/key ring; forzar clones nuevos. **Acción manual pendiente.**
- [x] Corregir XSS y agregar test de payload.
- [x] Implementar revocación de sesión y revalidación de usuario/licencia/rol.
- [x] Cerrar autorización de todas las escrituras; matriz rol/endpoint.
- [x] Corregir claims `int?` y default de rol.
- [x] Quitar `IdLicencia` de DTOs y forzar auditoría del servidor.
- [x] Endurecer `rls_multitenancy.sql` y `insert.sql`.
- [x] Redactar secretos en logs.
- [x] Default `Production` para `ASPNETCORE_ENVIRONMENT`.

**Criterio de salida:** build + suite unitaria/integración + E2E de seguridad P0 verdes. Los P0 de código están cerrados; P0.1 (rotación/purga de secretos y key ring) es una tarea operativa manual que debe registrarse antes de exponer la aplicación.

### Fase 1 — Endurecimiento (P1)

- [x] Lockout persistente por cuenta, rate limit por cuenta y `ForwardedHeaders`. Rate limit distribuido queda para P2.
- [ ] CSP/SRI/versiones fijas.
- [x] RLS `DELETE`, `db_owner` y ownership verificados. Reset explícito del system scope queda pendiente.
- [ ] Key ring cifrado/ACL.
- [ ] API keys por licencia y cuotas satelitales.
- [x] Health/404 y paginación de reportes. CORS/AllowedHosts quedan pendientes.
- [ ] Actualización de dependencias y gate de seguridad en CI. La dependencia vulnerable se corrigió (`Microsoft.Bcl.Cryptography` 10.0.16); falta el gate.

### Fase 2 — Madurez (P2)

- [ ] MFA, reset de contraseña y sesiones.
- [ ] Auditoría administrativa.
- [ ] SAST/CodeQL y pentest.
- [ ] E2E autenticado de XSS/CSRF/IDOR/simulación.

## 6. Tests de seguridad recomendados

1. Matriz de autorización por endpoint y rol, incluyendo acciones heredadas.
2. Revocación: usuario/licencia/rol/trial vencido y `rememberMe`.
3. Lockout desde cookies/sesiones distintas y rate limit con proxy.
4. Tenancy: lectura/escritura/borrado cross-tenant, sin scope, globales, campaña e `IdLicencia=0`.
5. XSS: guardar payload en Campo/Lote/Observación y cargar grillas/reportes.
6. CSRF: sin token, con `X-CSRF-TOKEN`, con header incorrecto.
7. Satélite/API key: clave inválida, licencia A contra lote B, cuotas y rate limit.
8. RLS: `SELECT/INSERT/UPDATE/DELETE`, login sin ownership, pool y reset de contexto.
9. Auditoría: payload con `RegistrationUser`/`RegistrationDate` no altera valores.
10. Secretos/dependencias: gitleaks full-history y gate de paquetes vulnerables.

## 7. Estado de la suite al cierre de esta auditoría

- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj`: **609/609**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj`: **18/18** (incluye el SP `GetLaboresByAsync`, RLS/FKs y `DELETE` cross-tenant).
- E2E estático: `tsc --noEmit` y `playwright test --list` OK.
- La suite E2E autenticada sigue pendiente de credenciales/datos semilla.

## 8. Nota de alcance

Este documento es un plan, no una declaración de que producción esté lista. Antes de desplegar deben cerrarse los P0 y registrarse la evidencia de rotación/purga de secretos, pruebas de revocación de sesión y el test de XSS.
