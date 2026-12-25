# Plan de endurecimiento del aislamiento multi-licencia — AgroForm

- **Fecha:** 25 de diciembre de 2026
- **Estado:** Propuesto para implementación por otro agente (no implementado).
- **Base:** commit `9032539` (cierre de deuda técnica Fase 1; 6.ª validación externa APTO). En el árbol de trabajo puede existir sólo la entrada de análisis agregada a `version.md`.
- **Objetivo:** reducir a un mínimo verificable la probabilidad de que una licencia lea o escriba datos de otra, cerrando los riesgos residuales detectados en la revisión de aislamiento del 25/12/2026 y agregando tests que fallen ante cualquier regresión o nuevo uso inseguro de scopes de sistema.
- **Alcance:** código backend, scripts SQL manuales, tests unitarios/integración/estáticos y documentación de seguridad. **No** cambia reglas de negocio ni agrega funcionalidades de producto.
- **Fuera de alcance:** credenciales reales, deploy/staging/producción, rotación manual de secretos históricos (P0.1), rediseño a una base por licencia, prompt/IA de Fase 2, cambio del modelo de SuperAdmin (sigue pudiendo operar cross-license por diseño). Tampoco ejecutar DDL sobre bases existentes: la validación SQL se hace siempre contra la base descartable del fixture de integración.
- **Reglas obligatorias:** `AGENTS.md` (cuatro capas de tenancy, sin `IgnoreQueryFilters` en producción, SQL manual idempotente sin migraciones EF, `TimeHelper.GetArgentinaTime()`, cultura `es-AR`, sin secretos versionados, sin commit salvo pedido explícito). Para tests/cobertura, seguir `agroform-tests`; para SQL, `agroform-sql-script`; para tenancy, `agroform-tenancy-security`.

---

## 1. Hallazgos de partida (revisión 25/12/2026)

No se encontró un camino explotable actual desde una licencia normal hacia datos de otra; las cuatro capas existentes están sanas y cubiertas por tests. Los puntos a endurecer son:

| # | Hallazgo | Superficie actual | Riesgo si se degrada |
|---|---|---|---|
| H1 | La RLS depende de que `ConnectionStrings:SQL` use el login `agroform_app` sin roles privilegiados; el script lo valida al ejecutar, pero la app no lo verifica al arrancar ni en `/health` | `Program.cs`, `SqlConnectivityHealthCheck`, `Script SQL/rls_multitenancy.sql` | Si se configura un login owner/`db_owner`/`sysadmin`/`agroform_system`, RLS queda anulada; los query filters EF siguen, pero SQL crudo/SP y futuros bugs quedan expuestos |
| H2 | Tablas globales sensibles sin RLS: `Licencia` (contacto/plan de todas las licencias; `SELECT` para `agroform_app_role`) y `EmailEnviado` (destinatarios/asuntos/cuerpos; `SELECT/INSERT` para el rol de app). `AuditoriaAdmin` y `EventoWebhookMercadoPago` también son globales sin RLS | `rls_multitenancy.sql`, `LicenciaService`, `EmailAuditoriaService`, `MailsEnviadosController` | Hoy sólo las leen flujos propios/SuperAdmin, pero una consulta futura por ID o un bug de filtro podría exponer filas ajenas; los query filters EF no las cubren porque son `IGlobalEntity` |
| H3 | `CampaniaService.GetCurrentByLicencia(int? idLicencia)` abre `BeginSystemScope` incondicionalmente; hoy sólo lo llaman login y simulación SuperAdmin | `CampaniaService.cs:293-322`, `AccessController`, `SimulacionController` | Si otro endpoint futuro lo invoca con un ID del cliente, devuelve la campaña de otra licencia |
| H4 | `SateliteService.ActualizarIndicesLoteAsync` bajo system scope deriva la licencia del lote y confía en que el controller ya validó la API key | `SateliteService.cs:418-452`, `SateliteController` | Si se agrega otro llamador o se mueve la validación, un system scope podría actualizar/insertar índices de un lote ajeno |
| H5 | La validación de sesión cachea `DatosSesionUsuario` 60 s por `idUsuario` (`SesionValidada:{id}`). Reasignar licencia, cambiar rol o desactivar usuario puede tardar hasta 60 s en rechazar la cookie vieja | `UtilidadService.cs:129-183`, `AccessController.Login` | Ventana corta de acceso a la licencia anterior tras revocación/cambio (no acceso arbitrario a otra licencia) |
| H6 | `Automation:ApiKey` global permite operar cross-license en `/api/automation/lluvia/consultar` con `idLicencia` | `AutomationController.cs:137-236`, `LluviaAutomaticaService` | Es una credencial de sistema por diseño; si se filtra, expone datos operativos de cualquier licencia. No es una credencial de usuario normal |
| H7 | PWA offline guarda datos en IndexedDB/localStorage del dispositivo | `offline*.js`, `OfflineIdentityCookie` | En dispositivo compartido, un logout/limpieza fallido o almacenamiento manipulado puede filtrar datos locales; no es una fuga desde la base compartida |

> Nota: H1/H2/H3/H4/H5 se implementan en este plan. H6 se documenta/audita si el alcance lo permite (ver Tarea 2.5) y H7 queda como política operativa del owner con verificación manual en celular (no bloquea código).

---

## 2. Decisiones de diseño

1. **Guardia runtime fail-closed de RLS:** agregar un chequeo de seguridad SQL ejecutado al arrancar y expuesto en `/health`. Debe verificar, usando conexión directa de sólo lectura:
   - el login de `ConnectionStrings:SQL` es miembro de `agroform_app_role` (o del rol configurado) y **no** es `db_owner`, `agroform_system_role`, owner de la base ni `sysadmin`;
   - `TenantPolicy` existe y está habilitada;
   - `ConnectionStrings:SQLSystem` es distinto y usa el login de sistema con `agroform_system_role` (sin imprimir credenciales);
   - si falla en `Production`/`Staging`, **abortar el arranque**; permitir un bypass explícito sólo en `Development`/`Testing` mediante configuración (`Tenancy:SkipSqlGuard`/`Tenancy:EnforceSqlGuard`), con log `Critical` si se usa; nunca permitirlo silenciosamente en producción.
2. **RLS para globales sensibles:**
   - `Licencia`: política de lectura/escritura “propia o sistema” sobre `Licencia.Id` (`Id = SESSION_CONTEXT('IdLicencia')` o rol de sistema con `EsSistema=1`). El login no autenticado deberá abrir un scope explícito de la licencia candidata recién después de validar credenciales para leer su licencia (hoy `AccessController.Login` consulta `Licencia` antes de crear claims). Las operaciones de login/validación de sesión/registro/consola que ya usan system scope siguen funcionando.
   - `EmailEnviado`: política “sólo sistema” (`EsSistema=1` + rol de sistema) y quitar `SELECT/INSERT` de `agroform_app_role`; `EmailAuditoriaService.RegistrarAsync` abrirá un system scope acotado (también cuando el mail se envía fuera de un scope, p. ej. activación/registro) y `Listar`/`Obtener` exigirán `IUserContext.IsSuperAdmin` y system scope.
   - No agregar RLS a catálogos globales legítimamente compartidos (`PlanLicencia`, `PreciosMercadoGrano`, `Moneda`, `TipoActividad`, `UnidadMedida`, etc.).
3. **Contratos explícitos para helpers con system scope:**
   - `CampaniaService.GetCurrentByLicencia` deja de abrir system scope por sí mismo: consulta bajo el scope activo y falla si no hay licencia (o si el llamador no es SuperAdmin para operaciones administrativas). El login abre un `TenantScope` explícito con la licencia del usuario ya autenticado; la simulación SuperAdmin usa su scope administrativo explícito.
   - `SateliteService.ActualizarIndicesLoteAsync` recibe `idLicenciaEsperada` obligatorio y filtra el lote por `Id` + `IdLicencia`; los controllers pasan la licencia del usuario o la `licenciaKey`. Aunque el llamador esté en system scope, un lote de otra licencia se comporta como `NOT_FOUND` y no escribe índices ni logs.
   - `LicenciaService.GetByIdAsync`: para usuarios de licencia, sólo su propia licencia; el login usa el scope explícito de la licencia candidata y SuperAdmin conserva system scope.
4. **Invalidación inmediata de sesión:** mantener el cache de 60 s por rendimiento, pero agregar invalidación por usuario y por licencia. Cualquier cambio que afecte la validez de la cookie (rol, `IdLicencia`, `Activo`, email/confirmación, licencia activa/prueba/suscripción) invalida las entradas correspondientes; los cambios de perfil que no afectan autorización pueden no invalidar.
5. **Gobernanza estática de system scopes:** test de arquitectura que enumere los `BeginSystemScope` en `AgroForm.Business` y `AgroForm.Web` contra una allowlist explícita (archivo + motivo), obligando a revisar cualquier nuevo uso. Los cambios de este plan deben actualizar la lista de forma deliberada.
6. **Tests como contrato de “nunca suceda”:** toda entidad/tabla de tenant y global sensible tiene al menos un test de lectura ajena, escritura ajena y scope de sistema en la capa correspondiente; la suite SQL verifica estructuralmente la política completa y casos reales con login `agroform_app`; los tests de servicios/controllers cubren IDOR con IDs de otra licencia.

---

## 3. Olas y tareas

### Ola 0 — Preparación y baseline

| Tarea | Cambios | Archivos principales | Tests/aceptación |
|---|---|---|---|
| 0.1 Leer estado actual y congelar baseline | Revisar `docs/adr/0001-multitenancy-por-licencia.md`, `AGENTS.md`, `version.md`, tests de `AgroForm.Tests/Security/` e `AgroForm.Tests.Integration/RlsTests.cs`. Confirmar commit base `9032539` y que no haya cambios ajenos sin commitear | Sólo lectura | `git status --short` claro; no tocar DDL existente |

### Ola 1 — RLS, login global y guardia runtime (H1/H2)

| Tarea | Cambios | Archivos principales | Tests/aceptación |
|---|---|---|---|
| 1.1 Guardia de aislamiento SQL | Crear un servicio/probe de verificación de login/RLS y un health check. Ejecutar la validación al arrancar (fail-fast en Production/Staging; opción explícita para Development/Testing) y en `/health` con timeout 3–5 s usando `SqlConnection` directa, sin EF/reintentos. No loggear connection strings ni contraseñas. La guardia debe validar login app vs system, roles privilegiados y `TenantPolicy` habilitada. Mantener la comprobación compatible con la política anterior y la nueva para permitir orden de despliegue seguro | `AgroForm.Web/Utilities/SqlTenantIsolationGuard.cs` (nuevo, o ubicación equivalente en `AgroForm.Data/Security`), `AgroForm.Web/Utilities/SqlTenantSecurityHealthCheck.cs` (nuevo), `AgroForm.Web/Program.cs`, `AgroForm.Web/appsettings.example.json` (claves no secretas), tests | Unitarios del probe con resultados simulados; integración: login app del fixture pasa, login admin/system falla, `TenantPolicy` deshabilitada falla (restaurar en `finally`), guardia no tarda >5 s ni expone credenciales. `dotnet build` 0 errores |
| 1.2 RLS sobre `Licencia` | Agregar funciones de predicado y `FILTER` + `BLOCK` (`INSERT/UPDATE/DELETE`) para `Licencia` usando `Id` y `SESSION_CONTEXT('IdLicencia')`/sistema. Mantener `SELECT` para `agroform_app_role` (la RLS filtra filas); verificar que todas las escrituras siguen por `agroform_system`. Revisar todos los usos de `LicenciaService` y `Repository<Licencia>` para que login y procesos públicos abran scope explícito acotado | `Script SQL/rls_multitenancy.sql`, `AgroForm.Business/Services/LicenciaService.cs`, `AgroForm.Business/Services/PortalPublicoService.cs`, `ReporteCompartidoService.cs`, `RegistroService.cs`, `SuscripcionVigenciaService.cs`, `ApiKeyService.cs`, `PlanCapacidades.cs`, `AgroForm.Web/Controllers/AccessController.cs`, `SimulacionController.cs` (sólo lo necesario) | Integración con `agroform_app`: con contexto licencia 1 `SELECT` de `Licencia` devuelve sólo licencia 1; sin contexto 0 filas; system ve todas; `UPDATE/DELETE` app bloqueados; reejecutar `rls_multitenancy.sql` es idempotente; login de usuario normal y SuperAdmin siguen funcionando; `GetMyLicencia` y `/health` OK |
| 1.3 RLS sobre `EmailEnviado` y auditoría | Agregar predicado “sólo sistema” con `FILTER` + `BLOCK` sobre `EmailEnviado`; revocar `SELECT/INSERT` de `agroform_app_role` si todo acceso pasa por system scope. `EmailAuditoriaService.RegistrarAsync` abre system scope acotado; `ListarAsync`/`ObtenerAsync` validan `IsSuperAdmin` (inyectar `IUserContext`/`ITenantScopeAccessor`) y abren system scope. Verificar que los envíos de login/registro/activación siguen auditándose | `Script SQL/rls_multitenancy.sql`, `AgroForm.Business/Services/EmailAuditoriaService.cs`, `AgroForm.Business/Contracts/IEmailAuditoriaService.cs` (si cambia contrato), `AgroForm.Web/Controllers/MailsEnviadosController.cs` (si hace falta ajustar llamada), tests | Integración: app login no puede leer ni insertar `EmailEnviado` (0 filas/permiso denegado); system scope lee/inserta; `EmailAuditoriaService.RegistrarAsync` funciona desde flujo normal; `MailsEnviadosController` no cambia comportamiento para SuperAdmin; usuario no SuperAdmin no puede listar/obtener |
| 1.4 `LicenciaService` con guarda de servicio | En `GetByIdAsync`, si no es SuperAdmin, permitir sólo `id == _userContext.IdLicencia`; para login usar un método acotado (`ObtenerParaLoginAsync`/scope explícito en `AccessController` tras validar credenciales). Documentar que la consola admin sigue usando system scope | `AgroForm.Business/Services/LicenciaService.cs`, `AgroForm.Business/Contracts/ILicenciaService.cs`, `AccessController.cs`, tests de `LicenciaService`/`AccessController`/`SecurityFixesTests` | Unitarios: usuario de licencia pide otra licencia → `NOT_FOUND`; login con licencia propia funciona; SuperAdmin lee cualquiera; no se rompen tests de admin/suscripción |

### Ola 2 — Scopes de sistema acotados y sesión (H3/H4/H5/H6)

| Tarea | Cambios | Archivos principales | Tests/aceptación |
|---|---|---|---|
| 2.1 `CampaniaService.GetCurrentByLicencia` seguro | Quitar `BeginSystemScope` incondicional. El método debe consultar con el scope activo (propia licencia) y fallar cerrado si no hay scope; para login, `AccessController.Login` abre `ITenantScopeAccessor.BeginScope(new TenantScope(user.IdLicencia, ...))` sólo después de validar credenciales/estado y lo cierra al salir; para simulación SuperAdmin, `SimulacionController` abre scope explícito autorizado. Revisar callers (`rg GetCurrentByLicencia`) | `AgroForm.Business/Services/CampaniaService.cs`, `AgroForm.Business/Contracts/ICampaniaService.cs`, `AgroForm.Web/Controllers/AccessController.cs`, `SimulacionController.cs`, tests | Unitarios/integración: scope licencia 1 pidiendo licencia 2 → `NOT_FOUND`/vacío; login obtiene campaña propia; SuperAdmin simulando licencia 2 obtiene la de 2; sin scope falla; no se rompe `OfflineController.Datos`/`Home`/reportes |
| 2.2 `SateliteService.ActualizarIndicesLoteAsync` con licencia esperada | Agregar parámetro `int idLicenciaEsperada` (o DTO/overload interno) obligatorio; filtrar lote por `Id` + `IdLicencia == idLicenciaEsperada`; usar esa licencia para `LogConsultaSatelital`, `IndiceSatelital`, invalidación de cache y no escribir nada si no coincide. Cookie pasa licencia de `IUserContext`; API key pasa `licenciaKey` tras validar clave; mantener scope system sólo dentro del controller como hoy | `AgroForm.Business/Services/SateliteService.cs`, `AgroForm.Business/Contracts/ISateliteService.cs`, `AgroForm.Web/Controllers/SateliteController.cs`, tests existentes de `SateliteServiceTests`/`SateliteControllerSecurityTests`/integración | Unitarios/integración: en system scope, `idLote` de licencia 2 con `idLicenciaEsperada=1` → `NOT_FOUND`, 0 índices y 0 logs nuevos; coincidente funciona; API key de licencia 1 no actualiza lote 2; cookie de licencia 1 no actualiza lote 2; endpoints y health siguen verdes |
| 2.3 Invalidación de sesión | Crear un servicio de invalidación de caché de sesión (clave `SesionValidada:{idUsuario}`), con `InvalidarUsuario(id)` e `InvalidarLicencia(idLicencia)` (resuelve IDs de usuarios vía repositorio dentro de system scope acotado). Llamar en: cambios de `Usuario` que afectan autorización (`UpdateAsync`, `DeleteAsync`), cambios de `Licencia` (`LicenciaService.UpdateAsync`, `SuperAdminPanelService.SuspenderAsync/ReactivarAsync/ExtenderPruebaAsync`), y transiciones de `SuscripcionVigenciaService` que suspenden/reactivan licencia. Mantener cache 60 s para casos sin cambios | `AgroForm.Business/Services/*` (nuevo helper/servicio de cache), `UtilidadService.cs`, `UsuarioService.cs`, `LicenciaService.cs`, `SuperAdminPanelService.cs`, `SuscripcionVigenciaService.cs`, `ServiceExtensions.cs`/`Program.cs` si requiere registro, tests | Unitarios: cookie/sesión válida con cache; tras `UpdateAsync` de usuario con cambio de rol/licencia/estado, la siguiente revalidación falla inmediatamente sin esperar 60 s; tras suspender licencia falla inmediatamente; no se invalida de más en cambios inocuos; tests existentes de login/sesión verdes |
| 2.4 Test de arquitectura de system scopes | Agregar test que recorra `AgroForm.Business`/`AgroForm.Web` buscando `BeginSystemScope("...")`, extraiga archivo/método/motivo y compare contra allowlist explícita (con los usos legítimos: login/registro/validación de sesión, consola SuperAdmin, API keys satelitales, portal/reporte público, webhook MP, jobs de vigencia/lluvia, alta/actualización de licencia admin, catálogos globales SuperAdmin, etc.). Un nuevo uso sin entrada falla con mensaje claro | `AgroForm.Tests/Security/TenancyArchitectureTests.cs` (o nuevo `SystemScopeArchitectureTests.cs`) | Test verifica allowlist actual; agregar un caso de prueba negativo (archivo temporal/cadena) o revisar que falle si se agrega un uso ficticio; no acoplar a números de línea (usar ruta + nombre de método/patrón) |
| 2.5 Endurecer/documented `Automation:ApiKey` (opcional si el tiempo lo permite) | Documentar en `AGENTS.md`/`docs/seguridad` que `Automation:ApiKey` es credencial de sistema global y que `/api/automation/*` no debe usarse en frontend ni en satélite; agregar auditoría de invocaciones con `idLicencia` (sin payload sensible) y test estático que garantice que `Automation:ApiKey` no se usa en `SateliteController`. Evaluar (sin implementar en este plan si excede alcance) migrar lluvia a API key por licencia en Fase 2 | `AutomationController.cs`, `SateliteController.cs`, tests de seguridad, `AGENTS.md`, docs | Test: `SateliteController` nunca lee `Automation:ApiKey`; documentación actualizada; si se agrega auditoría, test de que no loguea secretos ni datos completos |

### Ola 3 — Suite de regresión “nunca suceda”

| Tarea | Cambios | Archivos principales | Tests/aceptación |
|---|---|---|---|
| 3.1 Matrix de aislamiento por servicio/controller | Revisar y completar tests de servicios/controllers multi-tenant con licencia 1 intentando `GetAll`/`GetById`/`Update`/`Delete`/acciones custom con IDs de licencia 2. Cubrir al menos: `Campo`, `Lote`, `Campania`, `Actividad`, `Gasto`, `Adjunto`, `Offline`, `Importacion`, `Reporte`, `Portal`, `ReporteCompartido`, `Licencia`, `Usuario`, `Moneda/TipoActividad` (globales), `Suscripcion`. Asegurar respuestas `NOT_FOUND`/404/vacío/403 según contrato sin filtrar existencia | `AgroForm.Tests/Services/*`, `AgroForm.Tests/Security/*` | Todos los tests nuevos en verde; ningún caso devuelve datos de licencia 2 ni permite modificar/borrar fila ajena; no usar `IgnoreQueryFilters` en producción |
| 3.2 Cobertura SQL/RLS estructural y dinámica | En integración contra base descartable: (a) test estructural que compare todas las entidades del modelo que implementan tenancy contra `sys.security_predicates`: cada tabla debe tener FILTER y 3 BLOCK (INSERT/UPDATE/DELETE), `TenantPolicy` habilitada; (b) tests dinámicos con login `agroform_app` para tablas nuevas/sensibles (`Licencia`, `EmailEnviado`, `AdjuntoOperacion`, `OperacionIdempotente`, `SuscripcionMercadoPago`, `PagoSuscripcion`, `MovimientoStock`, `CompraProductoDetalle`, `IndiceSatelital`, `LogConsultaSatelital`, `LotesGeometria`) de lectura ajena=0, alta/update/delete ajenos rechazados, system scope permitido; (c) test del SP `GetLaboresByAsync` con dos licencias; (d) test de la guardia runtime contra login app/admin/system | `AgroForm.Tests.Integration/RlsTests.cs`, nuevo `AgroForm.Tests.Integration/TenantPolicyCoverageIntegrationTests.cs`/`TenantGuardIntegrationTests.cs`, `TransaccionesRetryIntegrationTests` si aplica | Suite integración completa verde; sin DDL sobre base real; tests no dependen de datos preexistentes; cleanup de políticas/estados en `finally` |
| 3.3 Tests de login/sesión/cambio de licencia | Tests unitarios/integración de `UtilidadService.ValidarSesionAsync`, `AccessController.Login` (scope de login), `SimulacionController` (sólo SuperAdmin, cambio de licencia limpia campaña anterior), invalidación inmediata de cache, revalidación de `Licencia` con RLS (`Licencia` propia) | `AgroForm.Tests/Services/UtilidadServiceTests` (si existe)/`SecurityFixesTests`, `AccessControllerTests` si aplica, `AgroForm.Tests.Integration/*` | Reasignación/desactivación/rol viejo rechazados al instante; login normal funciona; SuperAdmin simulación funciona; no hay fuga de campaña entre licencias |
| 3.4 Static checks y documentación | Actualizar `docs/adr/0001-multitenancy-por-licencia.md` (nuevas RLS globales, guardia runtime, contratos de system scope, invalidación de sesión), `AGENTS.md` (reglas nuevas si se agregan invariantes), `version.md` (entrada con fecha/cambios/archivos/verificación real), y si corresponde `docs/producto/estado-y-brechas-2026-12-24.md`/`docs/seguridad/auditoria-2026-12.md`. No tocar `appsettings` reales; actualizar sólo `appsettings.example.json` con claves no secretas | Documentación y `appsettings.example.json` | Docs coherentes con el código; no hay afirmaciones de cobertura no verificadas; `security-static.spec.ts` verde |

### Ola 4 — Validación, documentación y cierre

| Tarea | Cambios | Aceptación |
|---|---|---|
| 4.1 Verificación completa en secuencia | Ejecutar build, unitarios (mínimo 3 corridas completas aisladas), integración completa (mínimo 2 corridas, base descartable), `npm run test:js`, `npm run typecheck`, `node scripts/generate-landing-pricing.cjs --check`, `npx playwright test tests/security-static.spec.ts`, y cobertura focalizada/global (`TestResults/coverage-*`). **Nunca** unitarios e integración en paralelo | Todo verde, sin flakiness; cobertura nueva/modificada verificada y ramas no cubiertas documentadas con honestidad |
| 4.2 Validación externa independiente | Lanzar agente validador en contexto nuevo, sólo lectura, sobre el diff completo; corregir hallazgos hasta **APTO**. Registrar veredicto en `version.md` | Veredicto final APTO o correcciones completas antes de cerrar |
| 4.3 Documentar despliegue seguro | Dejar en el plan/runbook: backup previo; orden recomendado **1) deploy de app compatible con política vieja/nueva, 2) aplicar `rls_multitenancy.sql` actualizado con `sqlcmd -I` y cuenta administradora, 3) verificar `/health` y guardia, 4) probar login/SuperAdmin**; rollback por restauración de backup; nunca ejecutar `base_datos.sql` sobre base existente | Runbook y pendientes del owner explícitos; DDL en local/staging/producción sigue requiriendo autorización/backup |

---

## 4. Matriz mínima de tests a agregar (resumen ejecutable)

### Unitarios
- `SqlTenantIsolationGuard`: app role válido, `db_owner`/`sysadmin`/system role rechazados, policy ausente/deshabilitada, timeout, no log de secretos.
- `EmailAuditoriaService`: `RegistrarAsync` audita en system scope; `Listar/Obtener` sólo SuperAdmin; no SuperAdmin no lee.
- `LicenciaService`: no SuperAdmin no lee otra licencia; login lee propia; SuperAdmin lee cualquiera.
- `CampaniaService`: scope ajeno no devuelve campaña; login/SuperAdmin con scope correcto sí.
- `SateliteService`: lote ajeno con licencia esperada falla sin escrituras; lote propio funciona; API/cookie contract.
- `UtilidadService`/invalidación de sesión: cambio de rol/licencia/estado invalida cache inmediatamente; sin cambio mantiene cache.
- `TenancyArchitectureTests`: allowlist de `BeginSystemScope`, cobertura RLS de nuevas tablas, sin `IgnoreQueryFilters`.

### Integración SQL/RLS (base descartable)
- La guardia pasa con `agroform_app` + `agroform_system`; falla con admin/db_owner o policy deshabilitada.
- `Licencia`: lectura propia/sistema; sin contexto 0; update/delete app bloqueados; alta/update/delete requieren system.
- `EmailEnviado`: app login no lee/inserta; system lee/inserta; flujo real de mail audita.
- Cobertura estructural de todas las tablas de tenancy: `TenantPolicy` habilitada, filtro y 3 bloqueos por tabla.
- Casos dinámicos de tablas nuevas/sensibles y del SP `GetLaboresByAsync`; idempotencia de `rls_multitenancy.sql` en base descartable.
- Revalidación de sesión con cache y login bajo RLS de `Licencia`.

### JS/estáticos
- `security-static.spec.ts` sin regresiones (CSP, self-host, sin CDN/on*).
- Tests JS existentes offline/foto/identidad siguen verdes; no se esperan cambios de frontend salvo que el agente toque algo mínimo (evitarlo).

---

## 5. Orden recomendado y estimación

| Orden | Ola | Dependencias | Esfuerzo indicativo |
|---|---|---|---|
| 1 | Ola 0 + 1.1 guardia runtime | — | 0,5–1 día |
| 2 | 1.2/1.3/1.4 RLS globales + login | 1.1 (guardia puede probar política nueva) | 1–2 días |
| 3 | 2.1/2.2 scopes acotados | 1.4/RLS Licencia | 1 día |
| 4 | 2.3 invalidación sesión + 2.4 test arquitectura | — | 0,5–1 día |
| 5 | 3.1–3.4 tests y docs | Olas 1–2 | 1–2 días |
| 6 | 4.1–4.3 verificación/validación/runbook | Todo | 1 día + revisión externa |

**Total indicativo:** 4–7 días de desarrollo con un agente, más validación externa. No paralelizar tests unitarios e integración en la misma corrida por el antecedente de timeout del health check.

---

## 6. Criterios de aceptación (Definition of Done)

- [ ] La app valida al arrancar y en `/health` que el login de aplicación no evade RLS y que `TenantPolicy` está habilitada; una configuración insegura falla cerrada en Production/Staging.
- [ ] `Licencia` y `EmailEnviado` están protegidas por RLS y grants coherentes; ningún flujo legítimo de login/registro/mails/SuperAdmin se rompe.
- [ ] `CampaniaService.GetCurrentByLicencia`, `LicenciaService.GetByIdAsync` y `SateliteService.ActualizarIndicesLoteAsync` fallan cerrado por sí mismos ante una licencia ajena, aun en system scope.
- [ ] Cambios de rol/licencia/estado de usuario o licencia invalidan la sesión cacheada de inmediato; tests demuestran que la cookie vieja se rechaza sin esperar 60 s.
- [ ] Test de arquitectura de `BeginSystemScope` con allowlist revisada; no hay usos nuevos sin justificar.
- [ ] Matriz de tests unitarios/integración/RLS cubre todas las entidades nuevas/sensibles y casos IDOR; suite completa en verde repetida (unitarios ≥3, integración ≥2) y cobertura focalizada verificada.
- [ ] Documentación actualizada (`ADR`, `AGENTS.md` si aplica, `version.md`, runbook de despliegue); sin secretos ni credenciales versionadas.
- [ ] Validación externa independiente **APTO**; pendientes de DDL con backup/autorización en bases existentes y prueba manual en celular siguen explícitamente en el owner.
- [ ] Sin `IgnoreQueryFilters` nuevo en producción, sin migraciones EF, sin DDL ejecutado sobre bases existentes, sin commit salvo pedido explícito.

---

## 7. Riesgos del plan y mitigaciones

| Riesgo | Mitigación |
|---|---|
| RLS sobre `Licencia` rompe login antes de tener claims/scope | Abrir `TenantScope` explícito de la licencia candidata en `AccessController.Login` después de validar credenciales; tests de login normal y SuperAdmin; `UtilidadService` ya usa system scope para revalidación |
| `EmailEnviado` system-only rompe auditoría de mails fuera de scopes | `EmailAuditoriaService.RegistrarAsync` abre su propio system scope acotado; probar envío normal, registro, activación y aviso de suscripción |
| Guardia runtime bloquea arranque por migración no aplicada/rol mal configurado | Fail-fast deseado en prod/staging; mensaje claro sin secretos; bypass sólo explícito en Development/Testing; orden de despliegue documentado; integration fixture prueba ambos caminos |
| Cambio de `CampaniaService` rompe login/offline/simulación | Tests de login, `OfflineController.Datos`, `SimulacionController` y búsqueda de callers; scope explícito en AccessController |
| Cache de sesión invalidado de más o mal | Invalidación por usuario y por licencia con tests de no-regresión; mantener TTL 60 s cuando no hay cambios |
| Test de allowlist de `BeginSystemScope` demasiado rígido | Comparar por archivo + método/patrón, no por línea; documentar en `AGENTS.md` que agregar un scope exige actualizar el test y justificarlo |
| Cobertura/tests flaky | Correr en secuencia, limpiar estado SQL en `finally`, no usar reloj real frágil; documentar ramas no cubiertas con honestidad |

---

## 8. Pendientes que quedan para el owner (no bloquean la implementación)

1. Ejecutar el nuevo `rls_multitenancy.sql` en base local/staging/producción con backup y autorización, tras el orden de despliegue indicado; verificar `/health` y login.
2. Prueba manual en celular real (PWA instalada, modo avión, alta/edición/eliminación, foto, sync, logout/limpieza y carga <60 s).
3. Rotación de secretos históricos/key ring (P0.1), `Automation:ApiKey` y credenciales reales/deploy.
4. Validación externa independiente del cambio implementado antes de considerar cerrado este plan.
