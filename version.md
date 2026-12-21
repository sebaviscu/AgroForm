# Versión y changelog de AgroForm

Log de cambios del proyecto. Al finalizar cada tarea se agrega una entrada nueva al inicio
de este archivo con la fecha, qué se hizo, los archivos tocados y la verificación
(comandos ejecutados y resultado, o "no aplica"). La ficha de la versión candidata se
conserva como entrada de release y se actualiza al cerrar cada versión.

## Log de cambios

### 2026-12-21 — Revisión externa y cierre de cobertura de registro/activación/mails

- Revisión externa independiente sin hallazgos bloqueantes (P0/Alto). Se corrigieron los
  medios/bajos y gaps de tests/cobertura:
  - Reenvío: crea el token nuevo sin invalidar el anterior; si falla SMTP el enlace previo
    sigue vigente; recién con el mail nuevo enviado invalida los tokens previos en una
    segunda fase acotada. El controller muestra errores de validación/DB y no activa el
    cooldown en fallos; el GET de reenvío ya no consume el rate limit (solo el POST).
  - Activación valida `Usuario.Activo` y licencia activa sin consumir el token; reenvío
    omite usuarios con licencia inactiva. Se eliminó una rama muerta de `tokenEntidad.Usuario == null`
    (la FK requerida hace que el `Include` no devuelva la fila si falta el usuario).
  - `EmailAuditoriaService.ListarAsync` soporta `Hasta = 9999-12-31` sin desbordar; el visor
    usa 30 fechas calendario inclusivas (hoy - 29) y clampa `Tope` a 5000 para el aviso.
  - Migración: bloque de `TokensUsuario` + backfill dentro de transacción con
    `XACT_ABORT ON` y `TRY/CATCH` (rollback también de la tabla si falla); backfill cubre
    `EmailConfirmed IS NULL`; `base_datos.sql` nombra las mismas FKs que la migración.
  - `Program.cs`: reglas de ruta admin y validación de `App:PublicBaseUrl` extraídas a
    `StartupPolicy` (testeable); `EmailService` sin ramas muertas y con helpers SMTP internos
    testeables.
  - Documentación actualizada con el riesgo residual de enumeración por timing (sin outbox en
    esta etapa), orden de migración y cobertura medida.
- Archivos tocados:
  - Producción: `AgroForm.Business/Services/{RegistroService,EmailAuditoriaService}.cs`,
    `AgroForm.Business/Utilities/EmailService.cs`,
    `AgroForm.Business/Properties/AssemblyInfo.cs` (nuevo),
    `AgroForm.Web/Controllers/{RegistroController,MailsEnviadosController}.cs`,
    `AgroForm.Web/Program.cs`, `AgroForm.Web/Utilities/StartupPolicy.cs` (nuevo),
    `Script SQL/{base_datos,migracion_2026_12}.sql`.
  - Tests: `AgroForm.Tests/Services/{RegistroServiceCoverageTests,RegistroServiceEdgeTests,EmailAuditoriaServiceTests,EmailSmtpAndAuditoriaEdgeTests,MailsEnviadosControllerTests,RegistroControllerEdgeCoverageTests}.cs`,
    `AgroForm.Tests/Security/MailsEnviadosRouteTests.cs`,
    `AgroForm.Tests.Integration/{RegistroMailsIntegrationTests,RegistroRetryYMigrationIntegrationTests,RegistroActivacionConcurrenteIntegrationTests}.cs`,
    `AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`.
  - Documentación: `docs/registro-activacion-mails.md`, `plans/plan-registro-activacion-mails.md`,
    `version.md`.
- Verificación:
  - `dotnet build AgroForm.sln --nologo` → 0 errores.
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **1271/1271**.
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **50/50** (incluye retry transitorio real de RegistroService y LicenciaService, carrera real de email duplicado con rollback, activación concurrente determinística, RLS UPDATE/DELETE y migración de backfill/columnas).
  - JS: `npm run test:js` → **89/89**; `npm run typecheck` OK; `npm run test:list` → 13 tests en 3 archivos.
  - Cobertura coverlet (unitarios + integración, filtro de la funcionalidad): **100% de líneas** en todos los archivos nuevos (`EmailService` 203/203, `RegistroService` 437/437, `EmailAuditoriaService` 84/84, `RegistroController` 100/100, `MailsEnviadosController` 73/73, `LicenciaProvisioningHelper` 31/31, `StartupPolicy` 13/13, modelos/DTOs 100%).

### 2026-12-21 — Lluvia automática por campo, avisos agrupados y mini modal

- Se implementó el registro automático diario de lluvia por `Campo` con coordenadas usando
  Open-Meteo free (`precipitation_sum`, timezone `America/Argentina/Buenos_Aires`): umbral
  crudo `0,1 mm`, tope `999,9`, redondeo a 1 decimal en el job, vínculo a campaña por fecha
  o `IdCampania = null`, respeto de registros manuales y confirmados, y guardado por registro
  con manejo de colisión concurrente de `ClaveExterna`.
- `RegistrosClima`: `IdCampania` nullable y columnas `Origen`, `Fuente`, `ClaveExterna`,
  `Confirmado`; `RegistroClima` dejó de implementar `IEntityBaseWithCampania`. Alta/edición
  manual convierte el automático del mismo campo/día a manual sin duplicar; validaciones de
  campo propio, lluvia `0,1..999,9` y granizo con `0 mm`; consultas y reportes incluyen lluvia
  sin campaña.
- Nueva tabla `Notificaciones` (`ITenantEntity` estricta, RLS FILTER/BLOCK): un aviso agrupado
  por licencia/usuario/día y administrador activo, idempotente y con manejo de colisión de
  índice único. `NotificacionController` con autorización fail-closed
  (`Administrador`/`SuperAdmin`), CSRF, ownership y estados 400/403/404/500; `ConfirmarLluvia`
  permite aceptar/modificar mm (convierte a manual), crear/eliminar granizo y marcar leído en
  una operación atómica.
- Endpoint `POST /api/automation/lluvia/consultar` (`x-api-key`, fail-closed) para n8n:
  default ayer, parámetros `fecha`, `desde`/`hasta` (máx. 92 días inclusivos), `idLicencia`,
  `notificar`; sin constructor de compatibilidad ni stub fail-open.
- UI: campana con badge y desplegable en el layout, modal Bootstrap `#modalAvisoLluvia`
  (Campo/Fecha/Lluvia mm/¿Hubo granizo?), autoapertura del aviso pendiente, polling, cierre de
  aviso obsoleto, render seguro sin `innerHTML` con datos y CSRF vía `site.js`; badges de
  origen/confirmado y atribución Open-Meteo en Clima; `?editar=` en `registroClima.js`.
- Auditoría externa posterior y correcciones de cierre: `UpdateAsync` elimina/absorbe
  automáticos del campo/fecha destino y rechaza si ya hay manual (sin doble conteo); tokens
  de concurrencia `Origen`/`Confirmado` en `AppDbContext` con `Origen` como
  `HasConversion<byte>().HasColumnType("tinyint")` (corrige `InvalidCastException` EF/TINYINT) y
  `DbUpdateConcurrencyException` tratado como omisión en el job; reportes históricos filtran
  lluvia por rango de campaña; modal compartido de Clima migrado a Bootstrap 5
  (`actividadRapida.js`) y atribución con link/CC BY 4.0 en `reporteCampos.js`; validación de
  `TipoClima` enumerado; valores inválidos de Open-Meteo devuelven `OPENMETEO_ERROR` (no se
  sanean a 0); cancelación del caller propagada hasta `HttpContext.RequestAborted`; código
  muerto eliminado del controller; runbooks/UAT actualizados.
- Documentación: `plans/plan-lluvia-automatica-2026-12.md` y
  `docs/implementacion/lluvia-automatica-2026-12.md` (arquitectura, operación n8n, seguridad,
  licencia/atribución, pruebas, auditoría externa y limitaciones).
- Archivos tocados:
  - Modelo/Datos: `AgroForm.Model/{RegistroClima,Notificacion,EnumClass}.cs`,
    `AgroForm.Data/DBContext/AppDbContext.cs`.
  - SQL: `Script SQL/{base_datos,migracion_2026_12,IX_indices,rls_multitenancy}.sql`.
  - Business: `Contracts/{OpenMeteoDto,IOpenMeteoService,LluviaAutomaticaDto,ILluviaAutomaticaService,NotificacionDto,INotificacionService}.cs`,
    `Services/{OpenMeteoService,LluviaAutomaticaService,NotificacionService,RegistroClimaService,ReportService}.cs`.
  - Web/UI: `Controllers/{AutomationController,NotificacionController,RegistroClimaController}.cs`,
    `Models/{RegistroClimaVM,NotificacionVM}.cs`, `Views/Shared/_Layout.cshtml`,
    `Views/RegistroClima/Index.cshtml`, `wwwroot/js/{notificaciones-core,notificaciones}.js`,
    `wwwroot/js/views/{registroClima,actividadRapida,reporteCampos}.js`, `appsettings.json`
    (sección `OpenMeteo`).
  - Tests: `AgroForm.Tests/Services/{OpenMeteoServiceTests,LluviaAutomaticaServiceTests,NotificacionServiceTests,NotificacionControllerTests,RegistroClimaServiceTests,RegistroClimaControllerTests,AutomationControllerTests,ReportServiceTests,ServiceTestBase}.cs`,
    `AgroForm.Tests/Security/{ApiKeySecurityTests,ControllerMassAssignmentTests}.cs`,
    `AgroForm.Tests.Integration/{LluviaAutomaticaSqlTests,LluviaAutomaticaEfIntegrationTests}.cs`,
    `AgroForm.Tests.E2E/js-tests/{notificaciones-core,notificaciones-js,modalClima}.test.cjs`,
    `AgroForm.Tests.E2E/tests/notificaciones-lluvia.spec.ts`, `AgroForm.Tests.E2E/{package.json,README.md}`.
  - Operación/docs: `docs/produccion/{runbook-despliegue,runbook-rotacion-secretos,uat-go-live}.md`,
    `docs/implementacion/lluvia-automatica-2026-12.md`, `plans/plan-lluvia-automatica-2026-12.md`,
    `version.md`.
- Verificación:
  - `dotnet build AgroForm.sln --nologo` → 0 errores.
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo` → **1271/1271** en la corrida
    final de cierre; cobertura **100% líneas y 100% ramas** en toda la funcionalidad:
    `OpenMeteoService` (192/192 líneas, 90/90 ramas), `LluviaAutomaticaService` (320/320,
    76/76), `NotificacionService` (377/377, 80/80), `RegistroClimaService` (236/236, 50/50),
    `NotificacionController` (114/114, 28/28), `AutomationController.ConsultarLluvia`
    (110/110, 26/26), VMs/DTOs y líneas modificadas de `ReportService` (el resto preexistente
    del archivo y `ActualizarDolar`/`GenerarResumenSemanal` quedan fuera de alcance).
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --filter "FullyQualifiedName~LluviaAutomatica"` → **16/16** (13 SQL/RLS incluida migración desde esquema previo + 3 EF reales: mapeo TINYINT, única `ClaveExterna` y concurrencia real update/delete con `DbUpdateConcurrencyException`).
  - `cd AgroForm.Tests.E2E && npm run test:js` → **89/89** (core 100% líneas/ramas/funciones); `npm run typecheck`, `npm run test:list` OK; `npx playwright test tests/notificaciones-lluvia.spec.ts` → **4/4**.
  - Revisión independiente (`agroform-reviewer`), auditoría externa sin contexto previo y
    verificación final (`agroform-verifier`) en varias pasadas: todos los hallazgos
    Alto/Medio y residuales corregidos y confirmados. No se ejecutó DDL sobre bases
    existentes, no se desplegó y esta tarea no hizo commit (un agente paralelo commiteó el
    árbol completo en `5f6bfdb`).

### 2026-12-21 — Registro público, activación por mail, Resend y visor de mails enviados

- Se implementó el registro público autoservicio (`/Access/Registro`) con licencia gratuita
  sin vencimiento por ahora, usuario Administrador sin confirmar, siembra de cultivos/catálogos,
  token SHA-256 de un solo uso y activación por botón POST (`/Access/Activar`) con redirección
  al login. Reenvío (`/Access/ReenviarActivacion`) con rate limit, cooldown por email,
  respuesta genérica e invalidación de tokens previos.
- Envío de mails con Resend por SMTP (`smtp.resend.com:587`, usuario `resend`, timeout 30 s,
  multipart texto+HTML, `Reply-To`, `List-Unsubscribe`, `X-Entity-Ref-ID`) y auditoría
  `EmailEnviado` con HTML completo, estados `Enviado`/`Error`/`Omitido`; modo
  `Email:OmitirEnvios` para Development/tests. Plantilla de activación y logo escapados.
- Visor SuperAdmin "Mails enviados" (`/MailsEnviados/Index` y
  `/MailsEnviados/GetMailEnviado/{id}`) con filtros, KPIs, acordeón por día, modal con iframe
  `sandbox`, aviso de tope de filas y enlace desde Administración; accesible también para el
  SuperAdmin global sin licencia.
- Login con `EmailConfirmed`: bloquea cuentas de registro sin activar; `Usuario.EmailConfirmed`
  queda `[NonUpdatable]` y el alta administrativa de usuarios/licencias confirma y normaliza el
  email. Normalización de email en todas las escrituras.
- Esquema manual: tablas `TokensUsuario` (tenant estricta con RLS FILTER/BLOCK/DELETE) y
  `EmailEnviado` (global sin RLS), índices, `Licencias.NombreContacto` a `NVARCHAR(150)` y
  backfill único de `EmailConfirmed` en `migracion_2026_12.sql`. Transacciones de registro y
  alta de licencia envueltas en `CreateExecutionStrategy` para convivir con
  `EnableRetryOnFailure`; activación con actualización condicional para concurrencia; system
  scope cerrado antes de SMTP.
- Endurecimiento: `App:PublicBaseUrl` obligatoria y HTTPS en producción, rate limits
  `registro`/`activacion`/`reenvio`, write guard ignora entidades `Unchanged`, logo del mail
  escapado y texto de vigencia sin horas fijas.
- Archivos tocados:
  - Modelo/Datos: `AgroForm.Model/TokenUsuario.cs`, `AgroForm.Model/Auditoria/*`,
    `AgroForm.Model/Usuario.cs`, `AgroForm.Data/DBContext/AppDbContext.cs`.
  - SQL: `Script SQL/base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`,
    `rls_multitenancy.sql`.
  - Business: `Contracts/IEmailService.cs`, `IEmailAuditoriaService.cs`, `IRegistroService.cs`;
    `Services/EmailAuditoriaService.cs`, `RegistroService.cs`, `LicenciaProvisioningHelper.cs`,
    `LicenciaService.cs`, `UsuarioService.cs`; `Utilities/EmailService.cs`.
  - Web: `Controllers/RegistroController.cs`, `MailsEnviadosController.cs`, `AccessController.cs`,
    `Program.cs`; `Models/RegistroVM.cs`, `MailsEnviadosVM.cs`;
    `Views/Registro/*.cshtml`, `Views/MailsEnviados/Index.cshtml`, `Views/Access/Login.cshtml`,
    `Views/Administrador/Index.cshtml`, `wwwroot/js/views/mailsEnviados.js`,
    `appsettings.Development.json`; ajuste mínimo en `Models/RegistroClimaVM.cs` para compilar
    cambios concurrentes.
  - Tests: `AgroForm.Tests/Services/{RegistroServiceTests,EmailServiceTests,EmailAuditoriaServiceTests,RegistroControllerTests,MailsEnviadosControllerTests,RegistroServiceCoverageTests,EmailServiceCoverageTests,RegistroControllerCoverageTests,UsuarioEmailConfirmationTests,RegistroServiceEdgeTests,EmailSmtpAndAuditoriaEdgeTests,WriteGuardUnchangedTests,AccessControllerLoginTests}.cs`,
    `AgroForm.Tests/Security/MailsEnviadosRouteTests.cs`,
    `AgroForm.Tests.Integration/{RegistroMailsIntegrationTests,RegistroFlujoIntegrationTests,RegistroRetryYMigrationIntegrationTests}.cs`,
    `AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`.
  - Documentación: `plans/plan-registro-activacion-mails.md`, `docs/registro-activacion-mails.md`,
    `docs/produccion/runbook-rotacion-secretos.md`, `docs/produccion/runbook-despliegue.md`,
    `version.md`.
- Verificación:
  - `dotnet build AgroForm.sln --nologo` → 0 errores (warnings preexistentes).
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → 1179/1179.
  - Filtro de la funcionalidad (registro/email/visor/login/tenancy/write guard) → 204/204.
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → 42/42 (incluye retry con `EnableRetryOnFailure`, backfill/idempotencia de migración, concurrencia de activación y RLS UPDATE/DELETE de tokens).
  - `cd AgroForm.Tests.E2E && npm run test:js` → 76/76 (`mailsEnviados`: 16/16); `npm run typecheck` y `npm run test:list` OK.
  - Cobertura (coverlet XPlat, filtro de la funcionalidad): `EmailService`, `EmailAuditoriaService`, `RegistroController`, `MailsEnviadosController` y modelos nuevos con 100% de líneas; `RegistroService` 95,3% de líneas (las ramas restantes son SQL/transaccionales cubiertas por la suite de integración).
  - Revisión independiente con `agroform-reviewer` y verificación con `agroform-verifier`; hallazgos P0/P1/P2/P3 corregidos. No se ejecutó E2E completo (requiere app corriendo y credenciales) ni commit.

### 2026-12-21 — version.md como log de cambios

- Se convirtió `version.md` en el log de cambios de AgroForm, conservando la ficha de la
  versión candidata como entrada de release.
- Se agregó en `AGENTS.md` la regla de registrar en `version.md` lo hecho al finalizar
  cada tarea.
- Archivos tocados: `version.md`, `AGENTS.md`, `.opencode/README.md`.
- Verificación: cambio solo de documentación; no aplica build ni tests.

### 2026-12-21 — Revisión del changelog: backfill de cambios de la semana

- Se revisaron `git log`, `git status`, planes y documentación desde el 14/12/2026. Todo lo sustantivo de la semana ocurrió el 21/12/2026.
- Al momento de la revisión ya estaban registrados lluvia automática/notificaciones y registro/activación/mails (entradas agregadas por las tareas concurrentes); faltaban y se agregaron: corrección de Copernicus, cierre parcial de brechas de seguridad, acopio en el reporte de cierre y documentos de producto RindeCampo.
- Archivos tocados: `version.md`.
- Verificación: revisión de historia y archivos; cambio solo de documentación, no aplica build ni tests.

### 2026-12-21 — Acopio en el reporte de cierre de campaña y corrección de reemplazo de reportes

- Commit `77ed347`.
- `ReporteCierreCampania.ResumenAcopioJson` y clase `ResumenAcopio`; `CierreCampaniaService` persiste el snapshot de acopios de la campaña (solo licencia/campaña actuales) y ahora reemplaza únicamente el reporte de la campaña en lugar de borrar todos los de la licencia.
- `PdfService` agrega la sección ACOPIO al final del PDF (indicadores, distribución por tipo/cultivo y detalle por acopio, tolerante a JSON inválido o vacío).
- SQL: columna en `Script SQL/base_datos.sql` y migración idempotente en `Script SQL/migracion_2026_12.sql`.
- Tests agregados en `CierreCampaniaServiceTests` y `PdfServiceTests`; documentado en `plans/plan-acopio-cierre-campania-2026-12.md`.
- Verificación: no hay resultado de corrida registrado en el plan/commit; la migración no se ejecutó sobre bases existentes.

### 2026-12-21 — Cierre parcial de brechas de seguridad

- Commit `040b8e7`, sobre `plans/plan-seguridad-2026-12-21.md`; evidencia en `docs/seguridad/implementacion-2026-12-21.md`.
- Higiene de secretos: eliminados `repomix-output.xml` y `debug_log.txt`, `docs/ai/database.md` redactado con placeholders y test `SecretHygieneTests`.
- Simulación SuperAdmin: guarda/restaura licencia y campaña originales en sesión y cookie, tolera pérdida de sesión y marcador residual; `Roles.SuperAdmin` como fuente única; lecturas de `Licencia.Index`/`GetMyLicencia` restringidas a Administrador/SuperAdmin.
- Tenancy/RLS: `TenantScope` con scope de sistema anidado y notificación de cierre; `TenantSessionContextInterceptor` restaura cadena y `SESSION_CONTEXT` en conexión abierta/transacción/pool y falla cerrado ante errores; `NestedEntitySanitizer` y validaciones de campaña en lotes/campañas anidadas.
- Endurecimiento web/API: API key de automatización con comparación en tiempo constante (`ApiKeyComparer`), rate limits `reportes`/`satelite`/`automation`, clamp de entradas de lluvia, `AllowedHosts` fail-closed en producción, CORS localhost solo en Development, logging de cierre de system scope, XSS residual en `layout.js` y tests JS/estáticos.
- CI suma `npm run test:js` y `security-static.spec.ts`.
- Verificación documentada en `docs/seguridad/implementacion-2026-12-21.md`: build 0 errores; seguridad 266/266; suite unitaria **1065/1065**; integración **39/39**; JS 62/62; estáticos 4/4; `tsc --noEmit` y `playwright test --list` OK.
- Pendientes manuales/parciales: rotación real de secretos y purga del historial Git (T0.1/T0.3), key ring (T0.4), CSP/SRI (T1.1), API keys por licencia (T1.2), cuotas de tiles y caché distribuida, `AllowedHosts`/CORS reales, matriz completa de lecturas sensibles, saneamiento de `SuperAdmin=1` histórico, grants RLS por tabla, MFA/reset, auditoría administrativa y E2E autenticado.

### 2026-12-21 — Corrección de la integración con Copernicus y guía Activepieces

- Commit `4a634ff`.
- `SateliteService`: tiles visuales con `sampleType: "UINT8"`, cliente HTTP nombrado `"Copernicus"` y cacheo; STAC con URL normalizada, `collections: ["sentinel-2-l2a"]`, `filter-lang: cql2-json` y fechas UTC; Statistical API `/statistics/v1` con `timeRange`, `aggregationInterval`, `resx`/`resy`, `dataMask` y parseo de `outputs.<indice>.bands.B0.stats.mean`; `CloudCover` desde STAC; `IdCampania` al persistir `IndiceSatelital`.
- Errores de Copernicus se propagan como `OperationResult` fallido (`COPERNICUS_AUTH_FAILED`, `COPERNICUS_API_ERROR`, fallos parciales/desalineación) y los controllers validan `ModelState`/fechas en lugar de responder `success = true` con 0.
- Documentación nueva: `docs/produccion/copernicus-integracion.md`, `docs/produccion/activepieces-copernicus.md` y `plans/plan-correccion-copernicus-2026-12.md`; ajustes en runbooks/ADR.
- Tests: `SateliteServiceTests` y ampliación de `SateliteControllerSecurityTests`; verificación documentada **42/42** tests enfocados, `AgroForm.Business`/`AgroForm.Web` con 0 errores y pruebas HTTP reales STAC/tile/statistics 200.
- Pendiente: Fase 3 (health check activo y configuración de `Automation:ApiKey`/Activepieces en el entorno).

### 2026-12-21 — Documentos de producto: RindeCampo

- **Estado:** archivos nuevos sin seguimiento, sin commitear.
- Se agregaron `docs/producto/hoja-de-ruta.md` y `docs/producto/analisis-competitivo-y-estrategia.md` con nombre comercial RindeCampo, análisis competitivo, pricing, fases, gates y KPIs.
- Dejan constancia de que `plans/landing-page-plan.md` quedó desactualizado y que el candidato sigue no desplegable hasta UAT y rotación/purga de secretos.
- Verificación: solo documentación; no aplica build ni tests.

### 2026-12-11 — Versión 1.0.0-multitenancy (candidata)

- **Fecha:** 11 de diciembre de 2026
- **Estado:** candidata; **no desplegable** hasta completar UAT y rotar/purgar las credenciales históricas y el key ring
- **Plataforma:** ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server
- **Base de partida:** 340 tests unitarios; esta versión cierra con **609 tests unitarios verdes** y **18 de integración**

#### Alcance de la versión

Rediseño completo del aislamiento multi-licencia (`IdLicencia`) y endurecimiento de la
superficie web/API. El sistema todavía no está en uso productivo, por lo que se aceptan
cambios incompatibles y migración de esquema.

#### Cambios principales

##### Multi-tenancy

- Contratos explícitos en `AgroForm.Model/Tenancy`: `ITenantEntity`,
  `IOptionalTenantEntity`, `IGlobalEntity`, `ILicenciaVisibility`.
- Query filters EF nombrados `"TenantFilter"` en `AppDbContext`, fail-closed, sobre todas
  las entidades de negocio.
- Write guard en todas las sobrecargas de `SaveChanges*`: completa `IdLicencia` en altas,
  rechaza escrituras cruzadas (`TenantViolationException`) y, sin scope activo, solo deja
  escribir a SuperAdmin.
- Scope de sistema explícito (`ITenantScopeAccessor.BeginSystemScope`) limitado a login,
  consola de SuperAdmin, jobs y endpoints satelitales.
- SuperAdmin opera siempre dentro de una licencia simulada; un usuario de licencia no
  puede editar ni borrar registros globales.
- `ServiceBase` sin filtros manuales; `UpdateAsync`/`UpdateRangeAsync` copian solo
  propiedades mutables (sin `Id`, `IdLicencia`, `IdCampania`, auditoría ni
  `[NonUpdatable]`).
- `GenericRepository` deja de usar `FindAsync` y valida/normaliza entidades detached.
- Query filters con scope ambiental (`AsyncLocal`) y `TenantScope.SinScope` fail-closed,
  sin quedar pegados a la instancia de contexto que construyó el modelo.
- `CicloCultivo` implementa `IEntityBaseWithCampania`; editar un registro histórico ya no
  lo mueve a la campaña activa.

##### Seguridad

- Login valida contraseña (`ValidateUserAsync`), usuario activo y recién después el estado
  de la licencia; los errores de credenciales son genéricos. Se agregaron tests de
  contraseña incorrecta y usuario inactivo.
- La simulación de licencia solo se carga para SuperAdmin y se limpia en logout y al
  cambiar de licencia; ya no se hereda a un usuario normal en el mismo navegador.
- CSRF: `site.js` lee el token del input `__RequestVerificationToken` (la cookie de
  antiforgery es HttpOnly) y lo envía en `X-CSRF-TOKEN`; el layout incluye el token para
  las llamadas AJAX. La consola de Administración (`Layout = null`) tiene su propio
  `@Html.AntiForgeryToken()` y `$.ajaxPrefilter` con el mismo header.
- RLS en SQL Server (`Script SQL/rls_multitenancy.sql`) con login dedicado `agroform_app`,
  `SESSION_CONTEXT` por conexión (`TenantSessionContextInterceptor`), `FILTER` en lectura,
  `BLOCK` en `INSERT`/`UPDATE` y `BEFORE DELETE`; las claves se validan antes de cada
  `CREATE LOGIN`.
- XSS almacenado: `escapeHtml` global en `site.js`, sinks de DataTables/templates y view
  components del Home (`CamposActividades`, `ActividadReciente`, `TablaGastos`) corregidos,
  scripts locales con `asp-append-version` y tests estáticos de regresión.
- Revocación de sesión: `OnValidatePrincipal` revalida usuario, rol, licencia y prueba
  contra la base (caché de 1 minuto); un usuario/rol/licencia dado de baja pierde la cookie.
- Claims fail-closed: licencia/campaña son `int?` y un rol ausente o inválido ya no se
  interpreta como Administrador. `UpdateClaimAsync` es un helper interno `[NonAction]`,
  no una acción HTTP.
- Autorización de escrituras: `ValidarAutorizacion` en todas las escrituras administrativas,
  el CRUD genérico de `BaseController` falla cerrado y hay matriz rol/endpoint; los permisos
  denegados responden 403 (o 401/403 JSON en AJAX), no 500.
- Mass assignment: el servidor descarta `IdLicencia`, identidad y auditoría del DTO en el
  CRUD genérico y en `Usuario.Create`, `RegistroClima.Create` y `Campania.Update`; Mapster
  y `AppDbContext` asignan/sobrescriben auditoría en requests normales.
- Edición de labores: carga la fila real, valida licencia y copia solo campos editables;
  preserva auditoría, licencia y campaña, y devuelve 404/400 si no actualizó.
- Referencias de labores: se valida que lote, campaña, ciclo, cultivo y catálogos existan
  dentro de la licencia; `sp_labores.sql` filtra los JOIN por licencia. El SuperAdmin
  simulado completa `IdLicencia` en altas y el dashboard de Operador ya no depende de
  endpoints solo-Administrador.
- Los errores de PDF y de consultas de labores devuelven un mensaje genérico; el detalle
  queda en el log.
- Lockout por cuenta en `IMemoryCache` (3 intentos/15 minutos), rate limit por cuenta y
  `ForwardedHeaders` para proxies conocidos. Para varias instancias hace falta caché distribuida.
- Reportes con paginación acotada y validación de coordenadas de tiles; `HandleException`
  redacta contraseñas/secretos y el entorno por defecto es `Production`.
- Endurecimiento de usuarios: `UsuarioVM` ya no expone hash/salt, el alta exige
  contraseña, crear/asignar `SuperAdmin` requiere permiso, email único global y
  `UpdateUserProfile` valida pertenencia (IDOR).
- CRUD genérico restringido por rol: usuarios/licencias/administración, configuración,
  catálogos, cultivos, estados fenológicos, monedas y tipos de actividad.
- `EstadoFenologico` pasó a entidad opcional: los estados de un cultivo propio ya no son
  globales ni visibles para otras licencias.
- Los mensajes de error ya no exponen `ex.Message` / SQL / stack traces al cliente.
- Endpoints satelitales: API key para Activepieces, `idLicencia` obligatoria en `pendientes`,
  validación de pertenencia de lote/campo, rate limit por lote y 404 previo al rate limit.
- `Automation:ApiKey` se retiró de `appsettings.json`: debe configurarse por entorno.
- Se actualizaron `System.Security.Cryptography.Pkcs` (10.0.15) y
  `BouncyCastle.Cryptography` (2.7.0). Se fijó `Microsoft.Bcl.Cryptography` 10.0.16 para
  corregir GHSA-jhxf-6qff-p2jg (CVE-2026-128145), transitivo de
  `Microsoft.Data.SqlClient 8.0.0` en `AgroForm.Tests.Integration`;
  `dotnet list package --vulnerable` ya no reporta paquetes vulnerables.

##### Esquema SQL

- `Script SQL/base_datos.sql`: `LotesGeometria.IdLicencia` + FK, índice único global de
  `Usuarios(Email)` y `EstadosFenologicos.IdLicencia` (los estados de cultivos propios
  dejan de ser globales).
- `Script SQL/rls_multitenancy.sql`: login `agroform_app`, grants, backfill satelital y
  de estados fenológicos, política sobre las tablas de negocio. Exige claves válidas
  (aborta con el placeholder o claves débiles), crea los logins con `CHECK_POLICY=ON`,
  verifica que la app no sea owner/sysadmin y agrega `BEFORE DELETE` en las 26 tablas de tenant.
- `Script SQL/insert.sql`: solo semilla de catálogos; ya no crea usuarios ni credenciales.
  El primer SuperAdmin se crea con el procedimiento del runbook (§6.3).
- `Script SQL/fks_compuestas.sql`: claves alternas y FKs `(Id, IdLicencia)` para impedir
  referencias cruzadas entre campos, campañas y lotes.
- `Script SQL/IX_indices.sql`: índices multi-tenant idempotentes.
- `Script SQL/sp_labores.sql`: procedimiento `GetLaboresByAsync`.
- `Script SQL/migracion_2026_12.sql`: migración incremental para bases existentes.

#### Despliegue

1. Crear una base `AgroForm` vacía y ejecutar `Script SQL/base_datos.sql` (hace
   `ALTER/DROP/CREATE`; **no** lo ejecutes sobre una base existente).
2. Ejecutar `Script SQL/fks_compuestas.sql` para agregar las FKs compuestas.
3. Ejecutar `Script SQL/IX_indices.sql` (idempotente) para los índices multi-tenant.
4. Ejecutar `Script SQL/sp_labores.sql` para el SP de labores.
5. Ejecutar `Script SQL/insert.sql` para la semilla de catálogos (no crea usuarios).
6. Ejecutar `Script SQL/rls_multitenancy.sql` con una cuenta administradora y claves válidas.
7. Configurar `ConnectionStrings:SQL` con el login `agroform_app` y
   `ConnectionStrings:SQLSystem` con `agroform_system`:
   - Development: `dotnet user-secrets set "ConnectionStrings:SQL" "<cadena>" --project AgroForm.Web`
     y lo mismo para `ConnectionStrings:SQLSystem`.
   - Producción: variables de entorno `ConnectionStrings__SQL` y `ConnectionStrings__SQLSystem`.
8. Crear el primer SuperAdmin con el procedimiento seguro de
   `docs/produccion/runbook-despliegue.md` §6.3; no uses credenciales versionadas.
9. Definir `Automation:ApiKey` como secreto del entorno y las credenciales de Copernicus
   (`Copernicus__ClientId`, `Copernicus__ClientSecret`).
10. Configurar `DataProtection:KeysPath` fuera del repositorio si no se usa `keys/` local.
11. Publicar `AgroForm.Web` en .NET 10.

#### Estado de pruebas

- `dotnet build AgroForm.sln --nologo`: 0 errores; warnings preexistentes de nullable y
  analyzers. `dotnet list package --vulnerable` sin hallazgos.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo`: **609/609 correctas**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo`:
  **18/18 correctas**.
- E2E Playwright (`AgroForm.Tests.E2E`): **1 escenario ejecutado / 4 omitidos** por falta
  de credenciales de prueba; `tsc --noEmit` y `playwright test --list` OK.
- Cobertura aproximada: ~51% líneas (última medición antes de los tests de seguridad;
  no se regeneró el reporte final).
- Tests JS/e2e: suite Playwright creada, pero solo 1 escenario corre sin credenciales; los
  flujos autenticados quedan pendientes de datos de prueba. No hay CI e2e completo.
- Tests de integración SQL/RLS: 18/18, ejecutados contra SQL Server 2022/LocalDB.

#### Riesgos conocidos y deuda

- **Credenciales que estuvieron versionadas:** los `appsettings` fueron saneados y el key
  ring de `AgroForm.Web/keys/` se retiró, pero hay que **rotar** las credenciales que
  estuvieron en el historial y purgarlo. `appsettings` ya no contiene secretos. Es la única
  tarea P0 que sigue abierta y requiere acción manual del owner.
- **RLS verificada:** hay tests contra SQL Server 2022/LocalDB para `SELECT`, `INSERT`,
  `UPDATE`, `DELETE`, `Usuarios`, catálogos opcionales, ownership del login y pool de
  conexiones. Falta validar en CI con contenedor y la estrategia definitiva de
  `SESSION_CONTEXT`.
- RLS bloquea `DELETE` cross-tenant con `BEFORE DELETE` además del FILTER; el write guard de
  la aplicación sigue siendo la primera barrera.
- `Usuarios` ya tiene RLS estricta y el login abre un scope de sistema; el resto de las
  consultas solo ve su licencia.
- FKs compuestas `(Id, IdLicencia)` agregadas en `Script SQL/fks_compuestas.sql` y
  probadas contra SQL Server real. Faltan las relaciones con padres opcionales
  (`Cultivo`/`Catalogo`) y `CicloCultivos`; la aplicación valida pertenencia y el SP ya
  filtra los JOIN por licencia.
- Catálogos: se mantiene `Catalogo`/`Cultivo` con `IdLicencia` nullable (global/propio) +
  tablas de visibilidad/orden. Es funcionalmente equivalente a global + override para esta
  versión; no se migra a tablas separadas para evitar un cambio de esquema sin beneficio
  operativo inmediato.
- Persisten dos fuentes de verdad para licencia/campaña (claims, sesión y `ITenantScope`);
  `CampaniaController` usa `SetCampaniaActiva` para la campaña activa. El helper
  `UpdateClaimAsync` ya no es una acción HTTP (`protected` + `[NonAction]`); falta retirar
  el claim de campaña y `SetLoginProcess`.
- Lockout y revalidación de sesión usan `IMemoryCache`: en una sola instancia es suficiente;
  con varias instancias hace falta caché distribuida (P2).
- Backlog P1/P2 pendiente: CSP/SRI y versiones fijas de CDN, cifrado/ACL del key ring,
  API keys por licencia, gate de dependencias y gitleaks full-history en CI, CORS/AllowedHosts
  por entorno, grants RLS por tabla (hoy DML sobre `dbo`), MFA/reset de contraseña,
  auditoría administrativa y pentest.
- RLS, FKs e índices ya tienen tests de integración contra SQL Server; falta incorporarlos
  al pipeline y ampliar la matriz de entidades.
- Smoke e2e parcial: la suite Playwright existe; faltan credenciales/datos semilla para
  ejecutar login, CRUD, simulación y satélite en CI/staging.

#### Referencias

- `AGENTS.md` — reglas operativas y de arquitectura.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `docs/seguridad/auditoria-2026-12.md` — auditoría, plan P0/P1/P2 y estado de cierre.
- `docs/seguridad/implementacion-2026-12.md` — reporte de implementación, evidencia y deuda.
- `plans/plan-multitenancy-2026-12.md` — plan y estado de ejecución.
- `plans/plan-cierre-produccion-2026-12.md` — plan de cierre para producción.
