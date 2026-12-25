# Control independiente — Plan de endurecimiento multi-licencia

## Hito 0 — Baseline

- **Fecha:** 2026-12-25
- **Commit base:** `9032539` (cierre de deuda técnica Fase 1).
- **Método:** revisión estática de `git status`, `git diff` y archivos nuevos; lectura de servicios, controllers, script RLS, `AppDbContext`/interceptor y tests. Verificación ordenada: multi-tenancy → autorización/CSRF/IDOR → backend/EF/SQL → tests/desvíos del plan. No se modificó código ni se ejecutaron DDL. Esta sesión de control no ejecutó build/tests (el árbol tenía cambios de Ola 2 en curso al momento de la revisión).
- **Cambios ajenos concurrentes ignorados:** `docs/producto/*`, `plans/plan-fase-2-2026-12-25.md` y entradas de `version.md` del otro proceso.
- **Nota de alcance:** durante la revisión aparecieron en el árbol cambios de Ola 2 (`CampaniaService`, `SateliteService`, `SateliteController`, `SimulacionController`, `ISateliteService` y tests asociados). No se evalúan en este informe; corresponden a un hito posterior. La revisión de Olas 1.1–1.4 se hizo sobre los archivos de negocio/web de licencia/login/email, `Script SQL/rls_multitenancy.sql`, `appsettings.example.json` y tests unitarios/integración.

---

## Hito 1 — Ola 1.1 (Guardia SQL/RLS)

### Verificación

- `SqlTenantIsolationGuard` / `SqlClientTenantIsolationProbe`: usa `SqlConnection` directa, sin EF ni reintentos, `ConnectTimeout=3`, `CommandTimeout=3`, `OverallTimeoutSeconds=5`, `Pooling=false`. No re-loguea excepciones ni devuelve mensajes de conexión.
- Verifica: login app miembro de `agroform_app_role` (configurable con `Tenancy:AppRole`), no miembro de `db_owner`, `agroform_system_role`, owner de base ni `sysadmin`; `SQLSystem` configurada, distinta de `SQL` (comparación normalizada por server/db/integración/user) y miembro de `agroform_system_role` (configurable con `Tenancy:SystemRole`).
- `SqlTenantIsolationStartupPolicy`: fail-fast en `Production`/`Staging`; un bypass explícito (`Tenancy:SkipSqlGuard=true` o `Tenancy:EnforceSqlGuard=false`) se ignora en Production/Staging (solo loguea `Critical` y valida igual) y se permite únicamente en `Development`/`Testing` con log `Critical`. `Program.cs` ejecuta `ValidarAsync` tras `builder.Build()` y antes de exponer middlewares/endpoints.
- `/health`: se registra `SqlTenantSecurityHealthCheck` con timeout propio de 5 s; mensajes sin credenciales ni nombres de login.
- `appsettings.example.json`: agrega claves no secretas `Tenancy:AppRole`, `Tenancy:SystemRole`, `Tenancy:SkipSqlGuard=false`.
- Compatibilidad política vieja/nueva: el guard no asume la política nueva; si la metadata no es visible, usa el chequeo conductual sobre `dbo.Campos`, por lo que arranca también con el script RLS anterior. Tests unitarios y de integración (`SqlTenantIsolationGuardTests`, `TenantGuardIntegrationTests`) cubren roles, privilegios, política deshabilitada, bypass, timeout y no fuga de credenciales; el fixture restaura la política en `finally` y reaplica RLS para idempotencia.

### Hallazgos

#### Medio

1. **El chequeo de `TenantPolicy` puede devolver APTO con la política ausente o deshabilitada si `dbo.Campos` está vacía (fail-open del guardia).**
   - **Archivo/símbolo:** `AgroForm.Web/Utilities/SqlTenantIsolationGuard.cs` → `SqlClientTenantIsolationProbe.InspeccionarAppAsync` (columna `RlsFilteringActive` con `SELECT COUNT(*) FROM dbo.Campos`) y `SqlTenantIsolationGuard.Evaluate` (rama `!snapshot.PolicyMetadataVisible` → solo falla si `!RlsFilteringActive`).
   - **Por qué ocurre:** el script `rls_multitenancy.sql` no otorga `VIEW DEFINITION` a `agroform_app_role`, por lo que en el despliegue real `PolicyMetadataVisible` es `false` y las verificaciones `TenantPolicyExists`/`TenantPolicyEnabled` no se ejecutan; se depende únicamente de que `dbo.Campos` devuelva 0 filas sin `SESSION_CONTEXT`. Si `Campos` no tiene filas (base nueva/staging limpio o tabla vaciada), `RlsFilteringActive` da `true` aunque `TenantPolicy` no exista o esté deshabilitada, y el guardia reporta éxito. Esto contradice el criterio “la guardia valida al arrancar y en `/health` que ... `TenantPolicy` está habilitada” y debilita el fail-closed ante una configuración insegura.
   - **Escenario de fallo:** DBA deshabilita `ALTER SECURITY POLICY dbo.TenantPolicy WITH (STATE = OFF)` (o la política no fue aplicada pero quedaron login/rol app de una ejecución previa) en una base sin `Campos`; la app arranca y `/health` queda `Healthy` pese a tener RLS apagada.
   - **Fix mínimo:** hacer que la verificación de política no dependa de una tabla con datos. Opciones concretas: (a) otorgar `VIEW DEFINITION` a `agroform_system_role` (ya privilegiado) y consultar `sys.security_policies` desde la conexión de sistema, manteniendo además el chequeo conductual como defensa; o (b) otorgar `VIEW DEFINITION` a nivel base a `agroform_app_role` solo para leer metadata; o (c) si se mantiene el fallback conductual, que su resultado sea `RlsFilteringActive = false` cuando `Campos` esté vacía (no se puede probar RLS) y exigir metadata visible para aprobar. Agregar test donde `Campos` esté vacía + política deshabilitada → fallo.

#### Bajo

2. **La prueba real de timeout no ejercita un timeout colgado.**
   - **Archivo/símbolo:** `AgroForm.Tests/Security/SqlTenantIsolationGuardTests.cs` → `CheckAsync_ConexionInaccesibleConProbeReal_DevuelveFalloDentroDelTimeoutSinCredenciales`.
   - **Escenario de fallo:** usa `127.0.0.1:1`, que normalmente rechaza la conexión de inmediato; pasaría aunque no se respetara el timeout total de 5 s ante un servidor que no responde. El caso unitario con `OperationCanceledException` simulado sí cubre el mapeo a `TIMEOUT`.
   - **Fix mínimo:** además del caso actual, agregar un test con `ISqlTenantIsolationProbe` que ignore/bloquee hasta el `CancellationToken` o con un endpoint TCP que acepte y no responda, verificando que `CheckAsync` retorna `TIMEOUT`/fallo en ≤5–6 s.

3. **El `/health` puede tardar ~10 s cuando SQL está caído (dos probes secuenciales de hasta 5 s cada uno).**
   - **Archivo/símbolo:** `AgroForm.Web/Program.cs` → `AddHealthChecks().AddCheck<SqlConnectivityHealthCheck>("sql").AddCheck<SqlTenantSecurityHealthCheck>("sql-tenant-isolation")`; ambos checks tienen `OverallTimeoutSeconds = 5` y se ejecutan secuencialmente.
   - **Escenario de fallo:** base caída/lenta: el endpoint tarda hasta ~10 s en responder `Unhealthy`, aunque cada probe individual cumpla ≤5 s; puede exceder expectations de monitoreo que asumen `/health` <5 s.
   - **Fix mínimo:** configurar un timeout global de health check o combinar ambos chequeos en un solo probe/conexión, o documentar que el tope de 5 s es por probe y no por request.

### Veredicto Hito 1 — Ola 1.1: **CON HALLAZOS** (sin hallazgos Crítico/Alto; el Medio debe corregirse porque debilita el fail-closed del guardia en bases sin `Campos`).

---

## Hito 2 — Ola 1.2 / 1.3 / 1.4 (RLS globales, EmailEnviado y LicenciaService/Login)

### Verificación

- **RLS `Licencia`** (`Script SQL/rls_multitenancy.sql`):
  - `fn_LicenciaReadPredicate(Id)`: permite fila propia por `SESSION_CONTEXT('IdLicencia') = Licencia.Id` o scope de sistema con `EsSistema=1` + rol/usuario de sistema/`db_owner`.
  - `fn_LicenciaWritePredicate(Id)`: INSERT/UPDATE/DELETE solo con `EsSistema=1` + rol/usuario de sistema/`db_owner`; se agregan `FILTER` y los 3 `BLOCK` a `dbo.Licencias`.
  - Grants: `agroform_app_role` conserva solo `SELECT` sobre `Licencias`; escrituras siguen por `agroform_system_role`/`agroform_system` dentro de `BeginSystemScope`. La policy se recrea tras `DROP SECURITY POLICY`, por lo que reejecutar el script es idempotente.
- **RLS `EmailEnviado`**:
  - `fn_SystemOnlyPredicate(@Id BIGINT)` exige `EsSistema=1` + rol/usuario de sistema/`db_owner`; se aplica `FILTER` y `BLOCK` INSERT/UPDATE/DELETE sobre `EmailEnviado`.
  - Se revoca `SELECT, INSERT, UPDATE, DELETE` de `agroform_app_role` sobre `dbo.EmailEnviado`; el login de sistema conserva los permisos por `GRANT ... ON SCHEMA::dbo TO agroform_system_role`.
- **`EmailAuditoriaService` / `MailsEnviadosController`**:
  - `RegistrarAsync` abre `BeginSystemScope("auditoría de email")` acotado al `AddAsync`/`SaveAsync`; los envíos de registro/activación y avisos de suscripción siguen pasando por `EmailService` y auditan.
  - `ListarAsync` y `ObtenerAsync` validan `_userContext.IsSuperAdmin` antes de consultar y abren system scope; sin rol devuelven vacío/null sin tocar la base.
  - `MailsEnviadosController` mantiene `[Authorize(AgroFormAuth)]` y chequeo de rol `SuperAdmin` en `Index` y `GetMailEnviado`; no se agregaron endpoints ni cambios de CSRF.
  - Se revisaron todos los usos de `EmailEnviado`: en producción solo `EmailService` → `IEmailAuditoriaService`; no hay consultas directas fuera de tests.
- **`LicenciaService` / `AccessController.Login` / `UtilidadService`**:
  - `GetByIdAsync`: no SuperAdmin solo puede pedir `id == IUserContext.IdLicencia` (si no, `NOT_FOUND` sin consultar); SuperAdmin conserva system scope. `ObtenerParaLoginAsync`: exige scope explícito no-sistema de la misma licencia y devuelve solo esa; sin scope/de otra licencia/scope de sistema responde `NOT_FOUND` sin consultar.
  - `GetAllAsync`: SuperAdmin abre system scope; no SuperAdmin depende de RLS (ver hallazgo).
  - `AccessController.Login`: abre `TenantScope` de la licencia candidata solo después de validar email/contraseña/estado/email confirmado, acota validación de licencia y búsqueda de campaña, y lo cierra al salir. SuperAdmin no valida licencia como antes.
  - `UtilidadService.ValidarSesionAsync`: mantiene system scope para leer usuario y ahora abre `TenantScope` explícito de la licencia del usuario para `ObtenerParaLoginAsync`; `SuscripcionVigenciaService.EvaluarLicenciaAsync` sigue abriendo su system scope.
  - Revisión de todos los callers de `Repository<Licencia>().Query()`: `SuscripcionVigenciaService`, `SuperAdminPanelService`, `RegistroService`, `ApiKeyService`, `PortalPublicoService`, `ReporteCompartidoService` y flujos webhook/conciliación/cambio de estado de `SuscripcionMercadoPagoService` operan en system scope; lectura de licencia propia (checkout/estado de suscripción, `PlanLicenciaService.ObtenerInfoPlanAsync`/validaciones, `MarcaAsesorService`, `CierreCampaniaService`, `GetMyLicencia`, `AccessController.ValidarAutorizacion`) ocurre bajo scope de licencia en requests autenticados. No se detectaron flujos legítimos que queden sin scope y deban romperse, salvo la observación de `GetAllAsync`.
- **Tests**:
  - Unitarios: `LicenciaService` (GetById propio/ajeno/sin licencia/SuperAdmin, ObtenerParaLogin scope propio/sin scope/scope ajeno), `AccessController.Login` (scope abierto/cerrado), `UtilidadService` (scope de licencia), `EmailAuditoriaService` (system scope al registrar, Listar/Obtener no SuperAdmin), guardia (amplia).
  - Integración: `RlsGlobalesSensiblesIntegrationTests` (Licencia propia/sin contexto/system, escrituras app bloqueadas/system permitidas con rollback, EmailEnviado app sin permisos/system sí, idempotencia reaplicando script y 4 predicados por tabla), `LicenciaServiceIntegrationTests` (RLS real con app login y system scope), `RegistroMailsIntegrationTests`/`RegistroFlujoIntegrationTests`/`RegistroRetryYMigrationIntegrationTests` ajustados al nuevo contrato de `EmailAuditoriaService`, `ApiKeyIntegrationTests` verifica permisos revocados de `EmailEnviado`, `TenantGuardIntegrationTests` contra SQL real.
  - Desvíos del plan: no se ejecutaron DDL sobre bases existentes; no se agregaron migraciones EF ni `IgnoreQueryFilters`; contrato de `ILicenciaService`/`IEmailAuditoriaService` actualizado.

### Hallazgos

#### Medio

1. **`LicenciaService.GetAllAsync` no aplica guarda de servicio para usuarios de licencia: devuelve todas las licencias si no hay RLS efectiva.**
   - **Archivo/símbolo:** `AgroForm.Business/Services/LicenciaService.cs` → `GetAllAsync()`.
   - **Por qué ocurre:** para `_userContext.IsSuperAdmin` abre system scope; para cualquier otro usuario ejecuta `base.GetAllAsync()` sin filtrar por `Id`, y `Licencia` es `IGlobalEntity` (no tiene query filter EF de tenant). En producción la RLS sobre `Licencias` recorta a la fila propia del `SESSION_CONTEXT`, y los controllers actuales (`LicenciaController`, `AdministradorController`) restringen el CRUD a SuperAdmin, pero a nivel servicio no hay defensa equivalente a `GetByIdAsync`: en InMemory/tests o si la RLS queda inactiva/misconfigurada, un usuario de licencia que invoque el servicio recibe todas las licencias. Además no hay test del camino no SuperAdmin de `GetAllAsync`.
   - **Escenario de fallo:** nueva pantalla/servicio llama `_licenciaService.GetAllAsync()` bajo un usuario Administrador de licencia (o falla RLS/guardia), y expone razón social/contacto/plan de todas las licencias.
   - **Fix mínimo:** en `GetAllAsync`, si `!_userContext.IsSuperAdmin`, devolver vacío/NOT_FOUND cuando no haya `IdLicencia`, o consultar `GetQuery().Where(l => l.Id == _userContext.IdLicencia.Value)`; agregar test unitario de aislamiento para `GetAllAsync`.

#### Bajo

2. **`LicenciaService.GetByIdAsync` para usuario de licencia no abre un scope explícito propio.**
   - **Archivo/símbolo:** `AgroForm.Business/Services/LicenciaService.cs` → `GetByIdAsync(int id)` rama no SuperAdmin.
   - **Escenario de fallo:** hoy funciona porque los callers HTTP corren bajo el middleware que abre `TenantScope`; si en el futuro se invoca desde un job/contexto sin scope (aun con `IUserContext.IdLicencia` poblado), la consulta a `Licencias` bajo login app devuelve 0 filas por RLS y responde `NOT_FOUND` (fail-closed, pero rompe el flujo). No hay callers fuera de HTTP en el árbol actual.
   - **Fix mínimo:** abrir `_tenantAccessor.BeginScope(new TenantScope(_userContext.IdLicencia.Value, ..., esSuperAdmin: false))` alrededor de la lectura propia, similar a `UtilidadService`/`ObtenerParaLoginAsync`, o documentar explícitamente que el caller debe estar bajo scope de request.

3. **Cobertura faltante en ramas nuevas de scope/autorización.**
   - **Archivos/símbolos:** `AgroForm.Tests/Services/LicenciaServiceTests.cs` y `AgroForm.Tests/Services/EmailAuditoriaServiceTests.cs`.
   - **Casos no cubiertos:** `ObtenerParaLoginAsync` con `TenantScope` de sistema (la rama `scope.EsScopeSistema` existe en el servicio pero el plan pedía verificar que un system scope no sirva para login); `EmailAuditoriaService.ListarAsync`/`ObtenerAsync` no verifican explícitamente que abren system scope (solo el registro lo verifica, aunque la integración SQL con app login cubre `ListarAsync`); no hay test de integración completo de `AccessController.Login` contra SQL real con RLS de `Licencias` (se cubren las piezas por separado). Falta además test de `GetAllAsync` no SuperAdmin (ver hallazgo 1).
   - **Fix mínimo:** agregar unitarios que capten `Current?.EsScopeSistema` durante `ListarAsync`/`ObtenerAsync` y que `ObtenerParaLoginAsync` rechace scope de sistema; opcional test de integración de login normal bajo RLS.

### Veredicto Hito 2 — Ola 1.2/1.3/1.4: **CON HALLAZGOS** (sin hallazgos Crítico/Alto; el Medio de `GetAllAsync` conviene cerrarlo antes de la validación externa/final).

---

## Hito 3 — Ola 2.1/2.2

### Verificación

- **Callers de `GetCurrentByLicencia` (`rg`):** solo `AccessController.Login` (abre `TenantScope` de la licencia del usuario validado), `SimulacionController.SimularLicencia` (abre `TenantScope` de la licencia simulada tras validar `IsSuperAdmin`) y tests. `OfflineController.Datos` usa `CampaniaService.GetCurrent()`, que no cambió; `Home`/reportes no llaman `GetCurrentByLicencia`. No hay callers sin actualizar.
- **`CampaniaService.GetCurrentByLicencia` fail-closed:** exige `idLicencia != null`, scope activo, `!scope.EsScopeSistema` y `scope.IdLicencia == idLicencia`; sin scope, en system scope o con licencia ajena devuelve `NOT_FOUND` sin consultar. Login normal conserva su `TenantScope` (creado en `AccessController.Login` alrededor de la validación de licencia y búsqueda de campaña); SuperAdmin simulado obtiene la campaña de la licencia simulada dentro del scope explícito.
- **`SimulacionController`:** mantiene `[Authorize(AgroFormAuth)]` y chequeo `_userContext.IsSuperAdmin` en `SimularLicencia` y `DetenerSimulacion`; al cambiar a una licencia sin campaña limpia `SetSimulatedCampania(null)`, elimina `SimulacionCampaniaId` de sesión y quita el claim `Campania` en `UpdateClaimsAsync` (test nuevo `SimularLicencia_CambiarALicenciaSinCampania_LimpiaCampaniaAnterior`). El scope se cierra siempre con `using`.
- **`ActualizarIndicesLoteAsync`:** nuevo parámetro obligatorio `idLicenciaEsperada` en contrato e implementación; rechaza `<= 0` antes de cualquier consulta/llamada; filtra `Lote` por `Id == idLote && IdLicencia == idLicenciaEsperada` (también en system scope); si no coincide devuelve `NOT_FOUND` sin geometría, STAC/Copernicus, índices ni logs; usa `licenciaId = idLicenciaEsperada` en `IndiceSatelital.IdLicencia`, `LogConsultaSatelital.IdLicencia` (todas las rutas y catch) e `InvalidarIndices` de lote/campo. La clave de caché de lectura incluye la licencia del `IUserContext` (y las invalida explícitamente con la licencia esperada).
- **Callers de `ActualizarIndicesLoteAsync`:** solo `SateliteController.ActualizarIndicesLote` (cookie: pasa `_userContext.IdLicencia`, valida pertenencia del lote con `GetByIdAsync` + `IdLicencia`) y `SateliteController.ActualizarIndicesLoteApi` (API key: pasa `licenciaKey` tras `ValidarApiKeyAsync`, precheck de lote por `IdLicencia` y system scope acotado dentro del controller); tests actualizados a la nueva firma. No hay otro caller.
- **Tests revisados:** `CampaniaServiceTests` (scope ajeno, sin scope, system scope, SuperAdmin simulado, login propio), `AccessControllerLoginTests` (scope de login abierto/cerrado), `SimulacionControllerTests`/`SimulationClaimsTests` (SuperAdmin, no SuperAdmin rechazado, limpieza de campaña), `SateliteServiceTests` (firma nueva + system scope coincidente y lote ajeno sin escrituras ni HTTP), `SateliteControllerSecurityTests` (API key/cookie sobre lote ajeno, licencia esperada, plan, rate limit).
- **Desvíos/AGENTS.md:** no se agregaron entidades, SQL, migraciones EF ni `IgnoreQueryFilters`; no se tocaron secretos; sin cambios de autorización/CSRF en los endpoints.

### Hallazgos

#### Bajo

1. **El `catch` de `ActualizarIndicesLoteAsync` puede escribir un log con `IdLote` de otra licencia si falla la propia consulta inicial del lote.**
   - **Archivo/símbolo:** `AgroForm.Business/Services/SateliteService.cs` → `ActualizarIndicesLoteAsync` (`int? licenciaId = idLicenciaEsperada` antes del `try` y `LogConsultaAsync(..., idLicencia: licenciaId)` en el `catch`).
   - **Escenario de fallo:** en system scope (API key), si la consulta `Lote.Query().Where(Id == idLote && IdLicencia == idLicenciaEsperada)` lanza una excepción de SQL antes de confirmar pertenencia, el `catch` llama `LogConsultaAsync` con `IdLicencia = idLicenciaEsperada` y el `idLote` recibido (posiblemente de otra licencia). En el caso normal de no coincidencia el método retorna antes y no escribe nada; solo este camino de error puede dejar una fila de auditoría con referencia cruzada.
   - **Fix mínimo:** inicializar `int? licenciaId = null` y asignarlo solo después de que `lote != null`; o mover la consulta del lote fuera del `try`/no llamar `LogConsultaAsync` en el catch si la licencia aún no fue verificada.

2. **Cobertura de tests: faltan assertions sobre caché y un test de integración del flujo satelital bajo RLS.**
   - **Archivos/símbolos:** `AgroForm.Tests/Services/SateliteServiceTests.cs` y ausencia de test en `AgroForm.Tests.Integration`.
   - **Escenario de fallo:** los tests nuevos validan `NOT_FOUND` y ausencia de `IndiceSatelital`/`LogConsultaSatelital`/HTTP, pero no verifican que en la actualización exitosa se invaliden las versiones de caché de lote y campo con la licencia esperada, ni que en el caso ajeno no se invaliden; tampoco hay test de integración con SQL/RLS real del endpoint por API key/cookie. Una regresión futura en la clave de caché (`Lic_sys` vs `Lic_1`) o en el scope del controller podría pasar desapercibida.
   - **Fix mínimo:** agregar aserciones de `ObtenerVersionIndices`/incremento de versión de caché en los dos tests de system scope, y opcionalmente un test de integración de `ActualizarIndicesLoteApi`/cookie contra la base descartable (lote propio escribe, lote ajeno da 404 sin escrituras).

### Veredicto Hito 3 — Ola 2.1/2.2: **CON HALLAZGOS** (sin hallazgos Crítico/Alto; solo observaciones Bajo, ninguna bloqueante).

---

## Hito 4 — Ola 2.3/2.4/2.5 + correcciones

### Alcance y notas

- **Fecha:** 2026-12-25. Revisado el delta sobre el Hito 3: `ISesionInvalidacionService`/`SesionInvalidacionService`, callers de invalidación, correcciones de guardia/RLS/`LicenciaService`/`SateliteService`, `SystemScopeArchitectureTests`/`SystemScopeCallScanner`, `AutomationController`/`Program.cs`/`AGENTS.md`/`docs/seguridad/auditoria-2026-12.md`, tests nuevos y ajustes de integración.
- **Ola 3 (tests de regresión 3.1–3.3):** no revisada en este hito; si aparecen archivos/cambios de esa ola durante la revisión quedan excluidos deliberadamente.
- **Verificación ejecutada:** `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~SystemScopeArchitectureTests|FullyQualifiedName~SesionInvalidacionTests|FullyQualifiedName~HealthAndApiKeySecurityTests"` → **37/37 correctas** (0 errores, 0 omitidas, ~6 s). No se ejecutó la suite de integración SQL ni E2E.

### Estado de hallazgos previos

| Hito | Hallazgo | Estado |
|---|---|---|
| 1 | Medio: guardia con `TenantPolicy` apagada/ausente y `dbo.Campos` vacía daba APTO | **CERRADO**: `GRANT VIEW DEFINITION` en `rls_multitenancy.sql` para leer `sys.security_policies`; el fallback conductual ahora exige `CamposVisiblesApp == 0 && system.CamposConFilas` (si Campos está vacía falla cerrado). Tests unitarios e integración (`Probe_ConScriptRlsActual_MetadataDeTenantPolicyVisible`, `Guardia_SinViewDefinition_...`, tabla vacía simulada). |
| 1 | Bajo: test de timeout real no ejercitaba timeout colgado | **CERRADO**: nuevo `CheckAsync_ProbeQueRespetaCancellationTokenPeroDemoraMasQueTimeout_DevuelveTimeoutAcotado` (≈5 s) además del caso real de conexión rechazada. |
| 1 | Bajo: `/health` podía sumar ~10 s por checks secuenciales | **CERRADO**: `Program.cs` documenta ejecución en paralelo de `DefaultHealthCheckService` y se agregó `HealthChecksRegistrados_SeEjecutanEnParalelo`; cada check conserva tope de 5 s. |
| 2 | Medio: `LicenciaService.GetAllAsync` no filtraba por `IUserContext.IdLicencia` para no SuperAdmin | **CERRADO**: filtra explícitamente `l.Id == IUserContext.IdLicencia` y devuelve vacío si no hay licencia; tests unitarios e integración (`GetAllAsync_UsuarioDeLicencia_SoloDevuelveLaPropia`, etc.). |
| 2 | Bajo: `GetByIdAsync` no abría scope explícito propio fuera de HTTP | **CERRADO**: abre `TenantScope` de la licencia propia cuando no hay scope, rechaza scope ajeno y conserva system scope solo si ya está activo; test unitario e integración con RLS (`LicenciaService_UsuarioDeLicenciaSinScope_AbreScopePropioBajoRlsYLoRestaura`). |
| 2 | Bajo: faltaban tests de branches de scope/autorización | **CERRADO (parcial)**: agregados `ObtenerParaLoginAsync_ConScopeDeSistema`, `EmailAuditoriaService.ListarAsync/ObtenerAsync` con verificación de system scope y no-SuperAdmin sin consulta. Sigue sin test de integración completo de `AccessController.Login` real bajo RLS (opcional). |
| 3 | Bajo: `catch` de `ActualizarIndicesLoteAsync` podía auditar con `IdLote` no verificado | **CERRADO**: `licenciaId` inicia `null` y solo se asigna tras confirmar el lote; el `catch` no llama `LogConsultaAsync` si es null. Test `ActualizarIndicesLoteAsync_ErrorAlConsultarLote_NoAuditaLogSinPertenenciaVerificada`. |
| 3 | Bajo: faltaban asserts de caché y test de integración satelital | **CERRADO en unitarios / parcial en integración**: los dos tests de system scope verifican versiones de caché del lote/campo con `Lic_1` y ausencia de `Lic_sys`; sigue sin test de integración del endpoint satelital contra SQL real (opcional, no bloqueante). |

### Verificación Ola 2.3

- `SesionInvalidacionService` (registrado por convención en `ServiceExtensions` como `ISesionInvalidacionService`) expone `InvalidarUsuario` (remueve `SesionValidada:{id}` mediante `UtilidadService.ObtenerClaveCacheSesion`) e `InvalidarLicenciaAsync` (resuelve ids de `Usuario` con `IdLicencia` en un `BeginSystemScope` acotado, `AsNoTracking`, y remueve solo esas claves; no guarda cambios). Su `BeginSystemScope` está en la allowlist de `SystemScopeArchitectureTests`.
- Callers verificados: `UsuarioService.UpdateAsync` (solo si cambia `Rol`, `Activo` o `Email`; `IdLicencia`/`EmailConfirmed` son `[NonUpdatable]`) y `DeleteAsync`; `RegistroService.ActivarCuentaAsync` al confirmar email; `LicenciaService.UpdateAsync`, `UpdateRangeAsync`, `DeleteAsync`, `DeleteRangeAsync` (en altas/bajas/ediciones que afectan `Activo/EsPrueba/FechaFinPrueba`; borrado invalida antes de la cascada de usuarios); `SuperAdminPanelService.ExtenderPruebaAsync`, `SuspenderAsync`, `ReactivarAsync`; `SuscripcionVigenciaService.EvaluarAsync` solo cuando cambian `Activo/EsPrueba/FechaFinPrueba` (la entrada en gracia no invalida); `SuscripcionMercadoPagoService.AplicarPreapprovalAsync` y `AplicarPagoAsync` solo si cambian esos campos.
- Tests: `SesionInvalidacionTests` (invalidación por usuario/licencia, rol/activo/email, cambios inocuos no invalidan, borrado, suspensión/reactivación/extensión de prueba, transición de vigencia, activación por Mercado Pago) y `SesionInvalidacionIntegrationTests` (resolución de usuarios con login app + RLS en system scope, solo usuarios de la licencia objetivo, restauración de scope). `ServiceTestBase` registra el servicio.
- No se detectaron regresiones nuevas de autorización, CSRF, IDOR ni fugas entre licencias en el delta revisado. `PlanLicenciaService.CambiarPlanLicenciaAsync` cambia `IdPlan/EsPlanGratuito` (no validados por la cookie; capacidades se leen de base) y solo podría fijar una `FechaFinPrueba` futura cuando era null (no restrictivo), por lo que no requiere invalidación de sesión.

### Verificación Ola 2.4

- `SystemScopeArchitectureTests` escanea `AgroForm.Business` y `AgroForm.Web` (excluyendo `bin/obj`), extrae archivo/método/motivo(s) de cada `BeginSystemScope(...)` mediante `SystemScopeCallScanner` y lo compara bidireccionalmente contra la allowlist (faltantes y obsoletas fallan). Incluye tests sintéticos de motivo no permitido, ternarios, interpolación e ignorar comentarios; se ejecutó y pasó (37/37 del filtro).
- La allowlist cubre todos los usos actuales de producción, incluido el nuevo `SesionInvalidacionService.InvalidarLicenciaAsync`; no hay `BeginSystemScope` sin entrada.
- `TenancyArchitectureTests.Produccion_NoUsaIgnoreQueryFilters` ahora también escanea `AgroForm.Web`; se verificó que no hay `IgnoreQueryFilters` en Business/Data/Web.

### Verificación Ola 2.5

- `AGENTS.md` y `docs/seguridad/auditoria-2026-12.md` documentan `Automation:ApiKey` como credencial global solo para `/api/automation/*`, prohibida en frontend/satélite, con lectores acotados y auditoría de `idLicencia`; no se exponen secretos.
- `AutomationController.ConsultarLluvia` registra `idLicencia` con `LogInformation` sin API key ni payload; `Program.cs` agrega el override de Serilog a `Information` para `AgroForm.Web.Controllers.AutomationController`. Test `ConsultarLluvia_RegistraAuditoriaConIdLicenciaSinApiKeyNiPayload` verifica el mensaje y la ausencia de clave/fecha.
- Tests estáticos: `SoloAutomationControllerYRateLimitPolicies_LeenAutomationApiKey` confirma que solo `AutomationController.cs` y `RateLimitPolicies.cs` leen la configuración (verificado además por `rg`), y que archivos `Satelite*` no contienen `Automation`; `Program_HabilitaAuditoriaDeInformacionDeAutomationController` valida el override. Ninguno de estos tests ejecuta la app completa.

### Hallazgos

#### Bajo

1. **La invalidación por licencia es best-effort: si falla la consulta de usuarios, la sesión anterior puede sobrevivir hasta el TTL de 60 s.**
   - **Archivo/símbolo:** `AgroForm.Business/Services/SesionInvalidacionService.cs` → `InvalidarLicenciaAsync` (catch que solo loguea `Error`).
   - **Escenario de fallo:** se suspende una licencia o se cambia el rol/estado de un usuario y la operación persiste, pero la consulta de ids en `InvalidarLicenciaAsync` falla por un error transitorio de SQL/conexión; el cambio se reporta exitoso y la cookie vieja puede seguir revalidando con la foto cacheada hasta 60 s. Es una ventana acotada y el comportamiento está documentado en el código, pero no cumple estrictamente “inmediato” en ese camino.
   - **Fix mínimo:** para operaciones críticas (suspensión/borrado de licencia) añadir una marca/versión de invalidación por licencia en `IMemoryCache` que no requiera consultar la base (invalidada en la misma operación y comprobada al inicio de `ValidarSesionAsync`), o al menos no tragar el error en esos flujos críticos para que el caller lo reporte/alerta.

2. **Cobertura de tests de invalidación incompleta en algunos caminos nuevos.**
   - **Archivos/símbolos:** `AgroForm.Tests/Services/SesionInvalidacionTests.cs`, ausencia de tests para `RegistroService.ActivarCuentaAsync` (invalidación de `EmailConfirmed`), `LicenciaService.DeleteAsync/DeleteRangeAsync/UpdateRangeAsync`, `SuscripcionMercadoPagoService.AplicarPagoAsync` y el camino de fallo de `InvalidarLicenciaAsync`.
   - **Escenario de fallo:** una regresión en la llamada a `_sesionInvalidacion` en esos callers (o en la rama de captura de excepciones) no sería detectada por la suite actual, aunque sí lo están los flujos principales. Tampoco hay test de integración de login completo bajo RLS (residual del Hito 2) ni de invalidación de sesión tras activación de cuenta real.
   - **Fix mínimo:** agregar tests unitarios con `IMemoryCache` que verifiquen la remoción de la clave en `ActivarCuentaAsync` y en los métodos de `LicenciaService`/`SuscripcionMercadoPagoService` que cambian estado; un test opcional con UoW que lance en la consulta de usuarios para documentar la ventana de 60 s.

3. **`SystemScopeCallScanner` solo detecta `BeginSystemScope(...)`; no cubre aperturas alternativas de scope de sistema.**
   - **Archivo/símbolo:** `AgroForm.Tests/Security/SystemScopeCallScanner.cs` (regex `BeginSystemScope\s*\(`).
   - **Escenario de fallo:** código futuro podría abrir un scope de sistema sin pasar por el método estándar usando `new TenantScope(..., esScopeSistema: true)` o `TenantScope.AsSystem()` y quedar fuera de la allowlist. Se verificó con `rg` que hoy **no** hay usos de `AsSystem()`/`esScopeSistema: true` en `AgroForm.Business`/`AgroForm.Web` (fuera de la propia implementación de `TenantScopeAccessor`), por lo que el control es válido para el estado actual.
   - **Fix mínimo:** ampliar el scanner/test para detectar esas construcciones o agregar un test que falle si aparecen en Business/Web, manteniendo `BeginSystemScope` como única vía permitida.

4. **Los tests estáticos de `Automation:ApiKey` dependen de coincidencias literales y no detectan lecturas indirectas.**
   - **Archivos/símbolos:** `AgroForm.Tests/Security/HealthAndApiKeySecurityTests.cs` → `SoloAutomationControllerYRateLimitPolicies_LeenAutomationApiKey` y `Program_HabilitaAuditoriaDeInformacionDeAutomationController`.
   - **Escenario de fallo:** un lector futuro que construya la clave por concatenación/interpolación (`"Automation" + ":ApiKey"`), use `GetValue<string>("Automation:ApiKey")` en un helper o lea la variable `Automation__ApiKey` no coincidiría con los tres patrones literales; el test de `Program.cs` solo valida que el nombre del controller esté en el archivo, no que el override de Serilog esté bien encadenado. Hoy no hay otros lectores verificados por `rg`.
   - **Fix mínimo:** ampliar el patrón para buscar `Automation` en accesos a `IConfiguration`/variables de entorno (o permitir solo archivos y además prohibir `GetSection("Automation")`/`GetValue` en el resto), y validar en test la configuración Serilog por reflexión/estructura si se quiere más robustez.

5. **Compatibilidad de despliegue con política anterior y `dbo.Campos` vacía: el arranque ahora falla cerrado.**
   - **Archivo/símbolo:** `AgroForm.Web/Utilities/SqlTenantIsolationGuard.cs` → `RlsFilteringActive = app.CamposVisiblesApp == 0 && system.CamposConFilas`; `SqlTenantIsolationStartupPolicy.ValidarAsync`.
   - **Escenario de fallo:** un ambiente que aún conserva el script RLS anterior (sin `VIEW DEFINITION`) y tiene `dbo.Campos` sin filas (base nueva/staging recién creada) obtendrá `TENANT_POLICY_DISABLED` y no arrancará en Production/Staging aunque la política vieja esté activa. Es el comportamiento fail-closed buscado (y preferible al falso APTO anterior), pero debe quedar explícito en el runbook de despliegue: aplicar el script nuevo o habilitar el bypass solo en Development/Testing.
   - **Fix mínimo:** documentar en el runbook/plan de despliegue esta condición y el orden de despliegue (app compatible → `rls_multitenancy.sql` actualizado → verificar `/health`); no requiere cambio de código.

### Veredicto Hito 4 — Ola 2.3/2.4/2.5 + correcciones: **CON HALLAZGOS** (sin hallazgos Crítico/Alto; todos los hallazgos previos quedaron cerrados o con residual opcional, y los nuevos son Bajos/no bloqueantes).

---

## Hito 5 — Ola 3 + fixes + docs

### Alcance y notas

- **Fecha:** 2026-12-25. Revisado el delta nuevo sobre el Hito 4: fixes de producción (`UsuarioService.UpdateRangeAsync`, `TenantSessionContextInterceptor`), tests Ola 3.1/3.2/3.3 y ajustes de tests/estáticos, y documentación (`docs/adr/0001-multitenancy-por-licencia.md`, `docs/produccion/runbook-despliegue.md`, `AGENTS.md`). No se revisaron `version.md` ni `docs/producto/*` (concurrentes).
- **Verificación:** sólo lectura, `git diff`/`rg` y lectura de archivos; en esta revisión no se ejecutaron build ni suites (había verificación completa de Ola 4 en paralelo, según indicación). No se modificó código.
- **Alcance excluido:** cualquier cambio posterior de Ola 4/verificación en curso; el informe se basa en el estado observado del árbol.

### Estado de hallazgos previos

| Hito | Hallazgo | Estado |
|---|---|---|
| 4 | Bajo: invalidación por licencia best-effort con ventana de 60 s si falla la lectura de usuarios | **Asumido y documentado (no cambia el diseño):** `SesionInvalidacionService` sigue tragando el error por ser best-effort; se agregó test explícito `InvalidarLicenciaAsync_SiFallaLaLecturaDeUsuarios_NoRompeLaOperacionYDejaLaClaveHastaElTtl` y el ADR declara el TTL de 60 s como techo residual. |
| 4 | Bajo: tests faltantes de invalidación (activación, Delete/UpdateRange, MP pagos, fallo) | **CERRADO:** agregados `ActivarCuentaAsync_ConfirmaEmail_InvalidaLaSesionCacheada`, `LicenciaDeleteAsync...`, `LicenciaDeleteRangeAsync...`, `LicenciaUpdateRangeAsync...`, `UpdateRangeAsync_CambiaRol...`, `ReasignacionLicencia...`, `SuscripcionMercadoPago_AplicarPagoAprobadoActivaLicencia...`, `SuscripcionMercadoPago_PreapprovalCanceladoSuspendeLicencia...`, `ValidarSesionAsync_ConSuscripcionVigenciaQueSuspendeLicencia_RechazaLaSesion` y el test del camino de fallo. |
| 4 | Bajo: `SystemScopeCallScanner` no detectaba aperturas alternativas (`AsSystem()` / `esScopeSistema: true`) | **CERRADO:** `EscanearAperturasAlternativas` detecta named argument, `AsSystem(` y 6.º argumento posicional `true`; `SystemScopeArchitectureTests.AperturaDeScopeSistema_SoloPermitidaDentroDeTenantScopeAccessor` falla si aparecen en Business/Web (la implementación de `TenantScopeAccessor` está en `AgroForm.Model`); tests sintéticos agregados. El ADR ya coincide con el código. |
| 4 | Bajo: tests estáticos de `Automation:ApiKey` dependían de literales simples | **CERRADO/MEJORADO:** `LeeConfigAutomationIndirecta` cubre `Automation__ApiKey`, literales equivalentes/concatenciones y `GetSection`/indexer case-insensitive; `Program_HabilitaAuditoria...` valida el encadenamiento real de `MinimumLevel.Override`. |
| 4 | Bajo: documentar compatibilidad política vieja + `Campos` vacía | **CERRADO:** runbook §5.8 documenta el orden de despliegue, el fail-closed con política vieja y `dbo.Campos` vacía, verificación `/health`, login y rollback. |
| 3 | Bajo: falta test de integración satelital bajo SQL/RLS | **No cerrado (residual aceptado):** siguen existiendo sólo tests unitarios/servicio y controller con mocks; no hay test de integración de `ActualizarIndicesLoteAsync`/endpoints satelitales contra SQL Server. No hay afirmación falsa de cobertura en docs. |
| 2 | Bajo: faltaba test de integración de Login completo | **CERRADO parcialmente:** `SesionValidacionIntegrationTests` cubre `ValidarSesionAsync` contra SQL real (RLS de `Licencias` + invalidación inmediata); no hay test HTTP de `AccessController.Login`, pero el flujo de login tiene cobertura unitaria de scopes/claims. |

### Verificación del fix de producción: `UsuarioService.UpdateRangeAsync`

- **Escalada:** se agregó override que, para no SuperAdmin, rechaza `Rol == Roles.SuperAdmin || SuperAdmin` antes de tocar la base, alineado con `UpdateAsync` y con `CreateAsync`. `SuperAdmin` además es `[NonUpdatable]`, por lo que `UpdateAsync` no lo copia (test `UpdateAsync_BanderaSuperAdminDelPayload_NoSeCopia`). `UpdateRangeAsync_NoPermiteAsignarSuperAdminYNoModifica` verifica que no persiste el rol.
- **Ajeno/global:** el override delega en `ServiceBase.UpdateRangeAsync`, que carga originales con el query filter de tenant, exige que todos los ids existan en la licencia y rechaza globales para no SuperAdmin; `UpdateRangeAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica` verifica `NOT_FOUND` sin cambios.
- **Invalidación:** el override detecta cambios de `Rol`/`Activo`/`Email` contra el estado previo y llama `InvalidarUsuario` sólo si `base.UpdateRangeAsync` tuvo éxito; no invalida en cambios inocuos. El flujo SuperAdmin conserva su comportamiento.

### Verificación del fix de producción: `TenantSessionContextInterceptor`

- **Problema corregido:** al abrir una `SqlConnection` (`PersistSecurityInfo=false`), `ConnectionString` deja de exponer la contraseña; capturar la cadena original al entrar por primera vez a un scope de sistema después de un ciclo app→sistema podía guardar una cadena de app sin credenciales y romper el segundo ciclo.
- **Solución:** `AsegurarCadenaOriginal` captura `connection.ConnectionString` antes de la primera apertura; `TrackedConnectionState` se conserva entre ciclos y sólo se elimina en `ConnectionDisposed`; `RestaurarCadenaOriginal` restaura siempre la cadena app original (con credenciales) y `AplicarConexionDeSistema` ya no pisa la cadena original.
- **Seguridad/aislamiento:** el estado es por `DbConnection` (`ConditionalWeakTable`), no se comparten credenciales entre contextos; el cambio de cadena sigue ocurriendo sólo dentro de system scope y `SESSION_CONTEXT` se restablece al salir; al cerrar una conexión abierta durante system scope se restaura al cerrarse/terminar el scope. La nueva integración `TenantScopeRestoreTests.MultiplesCiclosAppSistemaApp_ConservanCredencialesDeAppYCierranSinFuga` ejercita dos ciclos completos, login efectivo de app, `EsSistema=0` y RLS filtrando `Campos`.
- **Sin regresión encontrada** en la ruta de restauración/estado; no se filtraron secretos en logs.

### Verificación de cobertura Ola 3.1/3.2/3.3

- **3.1 matriz IDOR/aislamiento:** nuevos tests cubren `Campo` (Update ajeno), `Lote` (Update ajeno, CreateRange campaña ajena), `Campania` (Update/Iniciar/Finalizar/ActualizarConLotes ajeno), `Actividad` (catálogo ajeno, Update/Labores ajenos), `Gasto`, `AdjuntoOperacion` (lectura/actualización ajena), `Importacion` (conflicto de nombre entre licencias, campaña sin licencia), `Reporte` (campo/comparativa/aplicaciones/cosecha ajenas), `PortalPublico` (enlaces ajenos), `Licencia` (GetAll/GetById/GetAllWithDetails), `Usuario` (Update/UpdateRange/bandera SuperAdmin), `Moneda`/`TipoActividad` (autorización de escritura en controller y alcance global), `Catalogo` (no convierte propio en global), más `ControllerAuthorizationTests` para acciones SuperAdmin de `LicenciaController`. Se verificaron también tests existentes de `Suscripcion` y `Offline` (aislamiento por licencia/campaña y adjunto ajeno).
- **3.2 integración SQL/RLS:**
  - `TenantPolicyCoverageIntegrationTests`: cobertura estructural desde el modelo EF de todas las entidades `ITenantEntity`/`IOptionalTenantEntity`/`ILicenciaVisibility` + `Licencias`/`EmailEnviado` contra `sys.security_predicates` (1 FILTER + 3 BLOCK `[1,2,4]`, `TenantPolicy` habilitada), allowlist bidireccional de globales sin RLS (`AuditoriaAdmin`/`EventosWebhookMercadoPago` explícitamente fuera de alcance) y verificación de permisos directos del rol app (sin DML schema, SELECT en `Licencias`, nada en `EmailEnviado`, `VIEW DEFINITION`).
  - `RlsTablasSensiblesIntegrationTests`: casos dinámicos reales con login app/system para `AdjuntoOperacion`, `OperacionesIdempotentes`, `SuscripcionesMercadoPago`, `PagosSuscripcion`, `LogsConsultasSatelitales`, `IndicesSatelitales`, `LotesGeometria`, `MovimientosStock` y `CompraProductoDetalle`: lectura propia/ajena/sin contexto, alta/update/delete propios, rechazo de alta ajena por BLOCK, update/delete ajenos ocultos/bloqueados, system scope permitido. Cada test usa sufijo GUID y limpia dependencias en `finally`, sin depender de datos preexistentes del fixture (sí requiere licencias 1/2 semilla del fixture).
  - `ActividadSpTests`: SP `GetLaboresByAsync` con dos licencias (app scope 1 no ve licencia 2) y en system scope el filtro `@IdLicencia` del SP actúa más allá de RLS; semilla y limpieza propias.
  - `SesionValidacionIntegrationTests`: `ValidarSesionAsync` con login app + RLS lee la licencia en scope propio y la suspensión/ reactivación desde consola admin invalida/rechaza al instante; `TenantScopeRestoreTests` cubre ciclos app→sistema→app; `TenantGuardIntegrationTests`/`RlsGlobalesSensiblesIntegrationTests` mantienen guardia/idempotencia.
- **3.3 login/sesión/simulación:** `AccessControllerLoginTests` cubre cierre de scope en éxito/inactiva/prueba vencida/suscripción suspende, claims/campaña/cookie offline; `SessionAndClaimsSecurityTests` cubre usuario sin licencia no SuperAdmin y lectura de licencia en scope explícito; `SimulacionControllerTests` cubre rechazo no SuperAdmin sin tocar sesión/contexto, cambio a licencia sin campaña limpia campaña anterior y scope explícito; `SimulacionController` + tests de simulación existentes siguen alineados.
- **Higiene de tests:** los nuevos tests de integración usan `finally` para limpiar sus filas; los de servicios usan `ServiceTestBase`; no se detectaron dependencias de datos preexistentes más allá del seed de licencias 1/2 del fixture ni asserts frágiles por orden (colección `SqlServer` serial). Único punto de tolerancia: el test de timeout amplió el tope superior a 15 s para evitar flake bajo carga (el probe simula 30 s; el caso real de conexión rechazada sigue exigiendo <6 s y la integración de guardia sana ≤5 s).

### Documentación

- `AGENTS.md`: incorpora guardia runtime, RLS sobre globales sensibles, contratos fail-closed, invalidación de sesión, gobernanza de system scopes, `/health` con ambos checks en paralelo y reglas de `Automation:ApiKey`. Coincide con el código revisado.
- `docs/adr/0001-multitenancy-por-licencia.md`: documenta guardia, `VIEW DEFINITION`/fallback fail-closed, RLS de `Licencias`/`EmailEnviado`, contratos de scopes, invalidación con TTL residual 60 s (best-effort), gobernanza incluyendo aperturas alternativas y fix del interceptor; referencias actualizadas.
- `docs/produccion/runbook-despliegue.md`: agrega claves `Tenancy:*`, requisitos de `Automation:ApiKey`, guardia/`/health`, grants por tabla, `sqlcmd -I` y sección 5.8 con orden de despliegue, compatibilidad con política vieja + `Campos` vacía (fail-closed), verificación y rollback. Coherente con el script y el código.
- Honestidad: el ADR explicita la ventana residual de 60 s de la invalidación best-effort y el runbook explicita el fail-closed con `Campos` vacía; no hay afirmaciones de cobertura inexistente (los tests satelitales de integración y el caso `Campos` vacía en integración siguen siendo huecos no declarados como cubiertos).

### Hallazgos

#### Bajo

1. **`UsuarioService.UpdateRangeAsync` no normaliza ni valida emails como `UpdateAsync` (y la invalidación compara normalizado contra un guardado crudo).**
   - **Archivo/símbolo:** `AgroForm.Business/Services/UsuarioService.cs` → `UpdateRangeAsync`.
   - **Escenario de fallo:** un caller programático (hoy no expuesto por `BaseController`/`UsuarioController`, sólo servicio/tests) envía `Email` con mayúsculas/espacios; `base.UpdateRangeAsync` copia el valor crudo, pero la comparación de invalidación usa `NormalizarEmail` y no detecta cambio/no normaliza el almacenamiento; podría dejar el email no normalizado (afectando login por email) y sin invalidación. `UpdateAsync` sí normaliza y valida unicidad.
   - **Fix mínimo:** en `UpdateRangeAsync` normalizar `entidad.Email = NormalizarEmail(entidad.Email)` antes de comparar y antes de `base.UpdateRangeAsync` (y, si se mantiene paridad con `UpdateAsync`, validar duplicados por email en el rango); agregar test con email con mayúsculas/espacios.

2. **El tope superior del test de timeout quedó en 15 s para evitar flake, por encima del contrato de 5 s.**
   - **Archivo/símbolo:** `AgroForm.Tests/Security/SqlTenantIsolationGuardTests.cs` → `CheckAsync_ProbeQueRespetaCancellationTokenPeroDemoraMasQueTimeout_DevuelveTimeoutAcotado`.
   - **Escenario de fallo:** una regresión que hiciera que el guardia tardara 10–14 s en cancelar el probe todavía pasaría este test (el probe simula 30 s); la cobertura de integración/imposición real de ≤5 s queda sólo en los casos de conexión rechazada (<6 s) y guardia sana (≤5 s).
   - **Fix mínimo:** mantener el margen anti-flake pero acotar por debajo de 10 s o, mejor, agregar una aserción directa sobre `SqlTenantIsolationGuard.OverallTimeoutSeconds <= 5`/el `CancellationToken` del probe se cancela a ~5 s, y dejar el tope amplio sólo como red de seguridad.

3. **La documentación no enumera explícitamente las limitaciones de cobertura de tests que siguen abiertas.**
   - **Archivos/símbolos:** `docs/adr/0001-multitenancy-por-licencia.md` (sección Endurecimiento) y `docs/produccion/runbook-despliegue.md` (5.8); `AgroForm.Tests.Integration` sin test satelital.
   - **Escenario de fallo:** el ADR es honesto con el best-effort y el fail-closed de `Campos` vacía, pero no deja registrado que (a) no hay test de integración SQL/RLS del flujo satelital (`ActualizarIndicesLoteAsync`/API key/cookie), (b) el fallback con `Campos` vacía sólo tiene test unitario y no de integración, y (c) la lista de tests de integración del ADR no menciona `RlsTablasSensiblesIntegrationTests`, `ActividadSpTests`, `SesionValidacionIntegrationTests` ni `TenantScopeRestoreTests`; a futuro puede leerse como cobertura total.
   - **Fix mínimo:** agregar un apartado breve de “Limitaciones/cobertura no incluida” en el ADR o en el runbook (sin bloquear), y actualizar la lista de referencias de tests de integración; agregar el test de integración satelital en una iteración siguiente.

#### Observaciones (sin severidad / residuales aceptados)

- **Residual de invalidación:** sigue siendo best-effort por diseño; la ventana de 60 s está documentada y testeada (no se propone cambio bloqueante).
- **Cobertura no agregada:** test de integración satelital (residual del Hito 3) y `Campos` vacía en integración (sólo unitario + test conductual con filas); no son regresiones de código.
- **Sin nuevos Crítico/Alto:** no se encontraron fugas entre licencias, bypass de scopes de sistema, escalada SuperAdmin en rango, problemas de EF/SQL ni filtraciones de credenciales en el delta revisado.

### Veredicto Hito 5 — Ola 3 + fixes + docs: **CON HALLAZGOS** (sin hallazgos Crítico/Alto; fixes de producción correctos, matriz/tests de integración y documentación sólidos; sólo hallazgos Bajos y residuales de cobertura no bloqueantes).

---

## Hito 6 - Ola 4.2 Validación externa independiente

- **Fecha:** 2026-12-25. Validador externo independiente en contexto nuevo y sólo lectura revisó el diff completo contra 9032539, AGENTS.md, el plan (secciones 1–8), esta bitácora, el script SQL y los tests; ejecutó dotnet test ... --filter (385/385) y dotnet build AgroForm.Tests.Integration --nologo (0 errores/0 advertencias), además de búsquedas estáticas.
- **Veredicto: APTO** — sin hallazgos Bloqueante/Crítico/Alto/Medio. Los 9 criterios de aceptación del plan se cumplen. Sólo 5 observaciones Bajas/no bloqueantes:
  1. Encoding corrupto en una línea del runbook (§3.1) → **corregido** (UTF-8 limpio, sin U+FFFD).
  2. UsuarioService.DeleteRangeAsync no invalidaba cache → **corregido** con override y test DeleteRangeAsync_Usuario_RechazaLaSesionCacheadaInmediatamente.
  3. Tope laxo (15 s) en test de timeout → **mejorado**: se captura el momento de cancelación del CancellationToken en ProbeLento y se mantiene el assert de OverallTimeoutSeconds <= 5.
  4. Fila desactualizada de grants RLS en docs/seguridad/auditoria-2026-12.md → **corregida** (T2.4 implementado) y se documentó alias Tenancy__EnforceSqlGuard.
  5. Cobertura residual (integración satelital, Campos vacía en integración, login HTTP E2E) → **declarada en el ADR** como limitación vigente no bloqueante.
- **Residuales aceptados:** invalidación por licencia best-effort con techo TTL 60 s (documentado/testeado); AuditoriaAdmin y EventoWebhookMercadoPago sin RLS (globales allowlisted).
- **Estado final:** APTO. Sin commit; pendientes del owner (aplicar ls_multitenancy.sql con backup/autorización, prueba manual PWA en celular, rotación P0.1) documentados en runbook §5.8 y ersion.md.