# Versión y changelog de AgroForm

Log de cambios del proyecto. Al finalizar cada tarea se agrega una entrada nueva al inicio
de este archivo con la fecha, qué se hizo, los archivos tocados y la verificación
(comandos ejecutados y resultado, o "no aplica"). La ficha de la versión candidata se
conserva como entrada de release y se actualiza al cerrar cada versión.

## Log de cambios

### 2026-12-30 - Base local exclusiva E2E y suite Playwright completa en verde

- **Base E2E exclusiva:** se creó `AgroForm_E2E` en `(localdb)\MSSQLLocalDB` (sin tocar la base `AgroForm` de desarrollo), con logins/roles RLS dedicados `agroform_e2e_app` / `agroform_e2e_system`, esquema completo desde `Script SQL/*`, catálogos y seed de licencia/campaña/campo/usuarios locales de prueba. Se versionó `scripts/setup-e2e-db.ps1` para recrear la base de forma reproducible y escribir los archivos locales ignorados `AgroForm.Web/appsettings.E2E.json` y `TestResults/e2e-local/credentials.json` (sin credenciales en Git).
- **Ejecución E2E:** se agregó el perfil `AgroForm-E2E` en `AgroForm.Web/Properties/launchSettings.json`; `AgroForm.Tests.E2E/README.md` documenta setup, credenciales locales por entorno y comandos. `playwright.config.ts` dejó `actionTimeout` en 20 s para absorber el primer login frío sobre LocalDB sin ocultar fallos (timeout por test 30 s).
- **Verificación real:** `pwsh -NoProfile -File scripts/setup-e2e-db.ps1 -KeepCredentials` recreó la base; `dotnet build AgroForm.Web/AgroForm.Web.csproj --nologo` → 0 errores; app con `--launch-profile AgroForm-E2E` → `/health` **200 Healthy**; `npx playwright test` → **19/19 OK** (notificaciones lluvia 4, runtime-smoke 4, security-static 6, smoke autenticado/CSRF/simulación 5); `npm run typecheck` → OK.
- **Archivos tocados:** `scripts/setup-e2e-db.ps1`, `AgroForm.Web/Properties/launchSettings.json`, `AgroForm.Tests.E2E/README.md`, `AgroForm.Tests.E2E/playwright.config.ts`, `docs/auditoria-testing-2026-12-29.md`, `version.md`.

### 2026-12-30 - Stryker.NET operativo, Playwright MCP y corrección de 404/favicon

- **Stryker.NET 5.2.0 resuelto:** se agregó `AgroForm.Tests/stryker-config.json` con `mutate` enfocado en `MercadoPagoWebhookSignature.cs` y `WhatsAppWebhookSignature.cs`, `test-case-filter` de firmas, `concurrency: 2` y umbrales `high: 90 / low: 70 / break: 90`. Corrida local completa: **exit 0, mutation score 95,83 %** (69 mutantes muertos, 3 supervivientes, 5 compile errors descartados por Safe Mode, resto `Excluded`/`Ignored`); 31 m 36 s. Supervivientes analizados: `continue` de header malformado (se agregó el caso `"ts"` en `HeaderMalFormado_EsRechazado`) y dos comparaciones de borde equivalentes en la práctica (`>` vs `>=` en `10_000_000_000` y en la ventana exacta de 10 minutos). `.github/workflows/mutation.yml` ahora instala Stryker.NET 5.2.0 y ejecuta esta configuración focalizada semanalmente y por `workflow_dispatch`; `scripts/run-critical-mutants.ps1` queda como chequeo rápido local de 12 mutantes.
- **Playwright MCP:** se levantó la app localmente con `Tenancy:SkipSqlGuard=true` y se validaron con MCP las páginas públicas (`/`, `/privacidad.html`, `/Access/Login`, `/Access/Registro`, `/Access/ReenviarActivacion`) sin errores de consola. Se detectaron y corrigieron dos bugs: `Program.cs` registraba `UseStatusCodePagesWithReExecute` dos veces (la segunda después de `UseAuthorization`, provocando 500 en 404 de archivos estáticos); ahora hay un único middleware `UseStatusCodePagesWithReExecute("/404")` antes de `UseRouting`. `Views/Registro/ReenviarActivacion.cshtml` no declaraba favicon local y disparaba `/favicon.ico`; se agregaron los links de ícono. Verificado con MCP: `/Access/ReenviarActivacion` sin errores y `/favicon.ico` + `/ruta-inexistente-404` devuelven página 404 (HTTP 404), no 500. `/health` sigue en 503 por configuración local de SQL/RLS; Playwright autenticado sigue pendiente de credenciales `AGROFORM_E2E_*` y base sana.
- **Tests agregados:** `WebHardeningSourceTests.Program_ReejecutaStatusCodesUnaSolaVezAntesDeRouting` y `ReenviarActivacion_DeclaraFaviconLocal`; aserción de header `"ts"` malformado en `MercadoPagoWebhookSignatureTests.HeaderMalFormado_EsRechazado`.
- **Verificación real:** `dotnet build AgroForm.sln --nologo` → **0 errores**; `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --logger "console;verbosity=normal"` → **5620/5620**; `npm run test:js` → **946/946**; `npm run typecheck` y `generate-landing-pricing.cjs --check` → OK; Playwright estático **6/6** + notificaciones lluvia **4/4**; tests focalizados de hardening/firma **29/29**; integración SQL/RLS **216/216**. Stryker.NET **95,83 %**. Tests de timing de SQL/health fallaron esporádicamente bajo carga concurrente de otro repo y pasaron en la corrida completa.
- **Archivos tocados:** `.github/workflows/mutation.yml`, `AgroForm.Tests/stryker-config.json`, `AgroForm.Tests/Security/MercadoPagoWebhookSignatureTests.cs`, `AgroForm.Tests/Security/WebHardeningSourceTests.cs`, `AgroForm.Web/Program.cs`, `AgroForm.Web/Views/Registro/ReenviarActivacion.cshtml`, `docs/auditoria-testing-2026-12-29.md`, `version.md`.

### 2026-12-29 - Cierre de recomendaciones de auditoría: CI de cobertura/mutación y tests fortalecidos

- **Tests de controllers fortalecidos:** se completaron los 131 tests detectados que sólo validaban `Assert.IsType<OkObjectResult>`; ahora validan `ok.Value` (`GenericResponse<T>`, DTOs, anónimos, listas, `Object`) y efectos/llamada con `Verify`/`VerifyNoOtherCalls`. Un análisis estático final no detecta métodos con `OkObjectResult` sin validar `.Value`/payload.
- **Ajustes de calidad:** `Fase2WhatsAppTests` reemplazó dos `.Result` en callbacks HTTP por `async`/`await`; `PlanLicenciaLockTests`, `PlanLicenciaLockCoberturaExtraTests` e `ImportacionServiceTests` usan `WaitAsync(10 s)` en esperas de locks/semáforos (con timeout interno de 5 s para evitar cuelgues).
- **CI de cobertura combinada:** `ci.yml` recolecta cobertura de unitarios e integración y ejecuta `scripts/verify-combined-coverage.ps1`, que valida umbrales totales (≥95 % líneas / ≥85 % ramas) y de producción (≥99,5 % / ≥93,5 %); también corre `npm run typecheck` y `generate-landing-pricing.cjs --check`.
- **Mutation testing versionado:** `scripts/run-critical-mutants.ps1` ejecuta 12 mutantes sobre `MercadoPagoWebhookSignature` (6), `WhatsAppWebhookSignature` (5) y `CierreCampaniaService` (1), con chequeo de rutas/copia y restauración del fuente; `.github/workflows/mutation.yml` lo corre semanalmente (lunes 06:00 UTC) y por `workflow_dispatch`.
- **Pendiente externo:** Playwright con app/credenciales sigue bloqueado; se intentó levantar la app localmente y `/health` devolvió 503 por timeout de login SQL y guard RLS `APP_DB_OWNER` en la configuración local, sin tocar la base ni credenciales. Stryker.NET 5.2.0 no respetó el filtro `mutate` en este host y el testhost quedó bloqueado; se reemplazó por el arnés dirigido versionado.
- **Verificación real:** `dotnet build AgroForm.sln --nologo` → 0 errores (56 advertencias preexistentes); `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **5618/5618**; `pwsh -NoProfile -File scripts/run-critical-mutants.ps1` → **12/12 KILLED, 0 SURVIVED**; `pwsh -NoProfile -File scripts/verify-combined-coverage.ps1 -UnitCoverageDir TestResults/coverage-audit-2026-12-29-unit-final2 -IntegrationCoverageDir TestResults/coverage-audit-2026-12-29-integration-final` → **OK** (todos 95,91 % líneas / 85,35 % ramas; producción 99,60 % / 93,94 %). Revisión independiente final: 0 hallazgos críticos/altos/medios; los 3 bajos (comentario de `WaitAsync`, robustez de rutas/copia del arnés y unión de claves en cobertura) quedaron corregidos.
- **Archivos tocados:** `.github/workflows/ci.yml`, `.github/workflows/mutation.yml`, `scripts/verify-combined-coverage.ps1`, `scripts/run-critical-mutants.ps1`, `AgroForm.Tests/Services/*` (48 archivos de tests, incluidos `Fase2WhatsAppTests`, `ImportacionServiceTests`, `PlanLicenciaLock*` y controllers), `AgroForm.Tests/Security/*` (6 archivos de tests), `docs/auditoria-testing-2026-12-29.md`, `version.md`.

### 2026-12-29 - Auditoría integral de testing, bugs en webhook/cierre y mutation testing

- Se auditó la suite existente (5609 unitarios, 216 integración, 946 JS y Playwright estático): se revisaron 4.725 métodos unitarios, se corrigieron 2 tests defectuosos (`PlanLicenciaLockTests`, `EmailServiceTests`) y se fortalecieron 9 tests de controllers/cartera/WhatsApp con aserciones de payload/efectos.
- **Bugs reales corregidos con test:** `MercadoPagoWebhookSignature.Validar` captura `ArgumentOutOfRangeException` para `ts` fuera de rango y devuelve `false` (el webhook responde 401 en vez de 500); `CierreCampaniaService.CalcularDatosGastosAsync` usa `GetValueOrDefault()` en `CostoARS/CostoUSD` nullables para no romper el cierre con gastos sin costo.
- **Tests nuevos/refuerzos:** `MercadoPagoWebhookSignatureTests` (4 casos de `ts` fuera de rango, firma no hexadecimal y header sin `v1`), `MercadoPagoWebhookControllerTests` (401 sin llamar al servicio), `CompraProductoServiceTests` (`FechaRemito` default se persiste como null), `CierreCampaniaServiceTests` (gastos con costo null), `Fase2WhatsAppTests` (rechazo de `SUBSCRIBE` mayúsculas) y refuerzos en `ActividadControllerTests`, `CicloCultivoControllerTests`, `RegistroClimaControllerTests`, `ReporteControllerTests` y `Fase2ClienteAsesorTests`.
- **Mutation testing focalizado:** 11 mutantes sobre `MercadoPagoWebhookSignature` (6) y `WhatsAppWebhookSignature` (5); la primera corrida detectó 2 supervivientes y, tras agregar los tests faltantes, quedó **11/11 muertos (100 %, 0 supervivientes)**. Se documenta el intento con Stryker.NET 5.2.0 bloqueado en este host durante el initial test run bajo instrumentación.
- **Informe:** `docs/auditoria-testing-2026-12-29.md` con estado inicial, auditoría de calidad, tests agregados, estado final, bugs, pendientes, recomendaciones y comandos.
- **Verificación real:** `dotnet build AgroForm.sln --nologo` → 0 errores (58 advertencias preexistentes); `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --collect:"XPlat Code Coverage"` → **5618/5618** (1 m 24 s); `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build --settings TestResults/integration.runsettings --collect:"XPlat Code Coverage"` → **216/216** (6 m 6 s); `npm run test:js` → **946/946**; `npm run typecheck` → OK; `node scripts/generate-landing-pricing.cjs --check` → OK; `npx playwright test tests/security-static.spec.ts` → **6/6**; `npx playwright test tests/notificaciones-lluvia.spec.ts` → **4/4**; `npx playwright test --list` → 19 tests (9 requieren app/credenciales). Cobertura unitaria: 95,34 % líneas / 85,04 % ramas (427 archivos) y 98,98 % / 93,59 % producción (263 archivos); combinada unitaria+integración: 95,91 % / 85,35 % (427) y 99,60 % / 93,94 % producción (263). Evidencia en `TestResults/coverage-audit-2026-12-29-unit-final2/` y `TestResults/coverage-audit-2026-12-29-integration-final/`.
- **Archivos tocados:** `AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs`, `AgroForm.Business/Services/CierreCampaniaService.cs`, `AgroForm.Tests/Security/MercadoPagoWebhookSignatureTests.cs`, tests de `AgroForm.Tests/Services/` (`ActividadControllerTests`, `CicloCultivoControllerTests`, `CierreCampaniaServiceTests`, `CompraProductoServiceTests`, `EmailServiceTests`, `Fase2ClienteAsesorTests`, `Fase2WhatsAppTests`, `MercadoPagoWebhookControllerTests`, `PlanLicenciaLockTests`, `RegistroClimaControllerTests`, `ReporteControllerTests`), `docs/auditoria-testing-2026-12-29.md`, `version.md`.

### 2026-12-28 - Documento consolidado de credenciales y pendientes del owner

- Se creó `docs/produccion/pendientes-owner-2026-12-28.md` con el listado en tablas de credenciales/accesos pendientes, acciones operativas, decisiones y orden sugerido para cerrar Ola 0, D3, UAT y go-live (sin secretos reales).
- Se enlazó desde `docs/produccion/index.md` (tabla de orden de lectura y registro de cambios) y se mantiene la referencia cruzada al checklist detallado `checklist-ola-0-y-pruebas-reales.md`.
- **Verificación:** tarea exclusivamente documental (sin cambios de código); no aplica build/tests. Sin commit (documento y ajustes en working tree posteriores al commit `654e865`).
- **Archivos tocados:** `docs/produccion/pendientes-owner-2026-12-28.md`, `docs/produccion/index.md`, `version.md`.

### 2026-12-28 - Cobertura integral de tests (unitarios, JS, integración SQL/RLS) y fixes detectados

- **Ola de cobertura T0–T8:** se ejecutó el plan `plans/plan-cobertura-tests-2026-12-28.md` con tests unitarios nuevos (servicios, controllers, view components, startup/utilidades, modelos con lógica), tests JS de vistas/components/scripts globales y cobertura combinada unitaria + integración. Se pasó de 4300 unitarios / 844 JS / 86,33 % líneas / 74,46 % ramas unitarias a **5609 unitarios / 946 JS / 216 integración** y **99,59 % líneas / 93,93 % ramas** en producción combinada (95,91 % / 85,35 % sobre los 427 archivos con vistas/Program/contratos/DTOs web incluidos). Los 202 renglones productivos restantes (0,41 %) quedaron inventariados y justificados en el plan (ramas SQL cubiertas por integración, defensas inalcanzables por contrato interno, auto-properties triviales, cierres de `PeriodicTimer` y código generado/wiring excluido).
- **Correcciones de producción con test de respaldo:**
  - `CultivoService`: el desplazamiento de orden no muta cultivos globales y `UpdateCultivoAsync` rechaza globales para no-SuperAdmin.
  - `ServiceBase`: validación null/vacío en `CreateRangeAsync/UpdateRangeAsync/DeleteRangeAsync`; `OperationResult<T>.ToString` no muestra `Data` si falló o es null.
  - `CicloCultivoService`: `CreateAsync` exige campaña activa; `UpdateAsync` traduce excepción a `DATABASE_ERROR`.
  - `UsuarioService`: invalidación de sesión fail-closed si falla la lectura previa en updates exitosos; validación de listas nulas.
  - `SuscripcionAvisos`/`SuscripcionVigenciaService`: propagación de `OperationCanceledException`; ramas de avisos/vigencia cubiertas.
  - `ReportService`: orden por fecha de campaña, códigos WMO 95–99, includes de campaña/cultivo en comparativa; tests con tracker limpio.
  - `ImportacionMapaService.Parsers`: soporte UTF-16 BE con BOM y límite efectivo de 64 campos DBF (antes contaba sólo columnas canónicas reconocidas).
  - `OrdenTrabajoService`: edición sin save intermedio y carga completa de campaña; `CampaniaService.FinalizarCampaña` propaga fallo de update.
  - `AdministradorController` (`NOT_FOUND`→404, validaciones de create), `LicenciaController.CreateWithAdmin` (null), `UsuarioController.ActualizarMonedaReferencia`/`BaseController` (autenticación antes de consultar, una sola emisión de cookie con `UpdateClaimsAsync`), lecturas autorizadas en `CatalogoController`/`CultivoController`/`EstadoFenologicoController`/`ConfiguracionController`.
  - `ActividadController.Index`: valida `campos.Success` antes de usar `Data`; `ActividadRapidaViewComponent`: tolera `lotes.Data` null.
  - `AccessController.GetTrialLicenseInfo`: vencimiento de prueba consistente con login (`FechaFinPrueba.Date <= hoy`).
  - `AutomationController.ActualizarDolar`: si falla DolarApi o la actualización de monedas devuelve 500 (`ok=false`) en vez de 200 y no invoca el servicio con `null`.
  - Endurecimiento de tests: PDFs validan texto extraído real, fechas relativas cerca de medianoche, health check con timeout acotado no flaky (umbral `OverallTimeoutSeconds + 2`), tests JS sin CDN/innerHTML/fetch y con contrato de componentes/vistas.
  - **Correcciones de la revisión independiente final (0 críticos, 0 altos; 2 medios y 3 bajos cerrados):** test de cancelación durante el loop de `SuscripcionVigenciaService.EnviarEmailsAsync`; `CultivoService` incluye globales en el desplazamiento de orden también para SuperAdmin con licencia simulada (create/update) con test; `UsuarioService.CreateRangeAsync` valida lista nula/vacía/elementos nulos con tests; test de canal no soportado verifica `Estado=Omitida`/`Error`; se eliminó una aserción literal frágil en JS conservando el test funcional del DOM. Segunda verificación del revisor: todos cerrados.
- **Verificación real:** `dotnet build AgroForm.sln --nologo` → **0 errores** (warnings preexistentes de nullable/analyzers); `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --collect:"XPlat Code Coverage"` → **5609/5609**; `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build --collect:"XPlat Code Coverage"` → **216/216** (LocalDB descartable; corridas previas con timeout transitorio de handshake de LocalDB se reintentaron completas con éxito); `npm run test:js` → **946/946**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK; `npx playwright test tests/security-static.spec.ts` **6/6**. Evidencia de cobertura en `TestResults/coverage-cierre-2026-12-28-unit-v5/` y `TestResults/coverage-cierre-2026-12-28-integration-v5/`. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (principales):** producción `AgroForm.Business/Services/{AlertasService,CampaniaService,CicloCultivoService,CultivoService,ImportacionMapaService.Parsers,OrdenTrabajoService,ReportService,ServiceBase,SuscripcionPushService,SuscripcionVigenciaService,UsuarioService}.cs`; `AgroForm.Web/Components/ActividadRapidaViewComponent.cs`; `AgroForm.Web/Controllers/{Access,Actividad,Administrador,Automation,Base,Catalogo,Configuracion,Cultivo,EstadoFenologico,Licencia,Usuario}Controller.cs`; tests nuevos en `AgroForm.Tests/Services/*` y `AgroForm.Tests/Security/CoberturaInfraestructuraExtraTests.cs`, `AgroForm.Tests/Security/HealthAndApiKeySecurityTests.cs`, `AgroForm.Tests.E2E/js-tests/{components-pendientes,global-scripts,views-pendientes-admin,views-pendientes-core,views-pendientes-reportes}.test.cjs`; `plans/plan-cobertura-tests-2026-12-28.md` y `version.md`. Revisión independiente final completada: 0 críticos/altos; 2 medios y 3 bajos corregidos y verificados por el revisor.
- **Pendientes externos (sin cambios):** Ola 0 owner/operación (P0.1 secretos/key ring, staging/prod, SQL incremental autorizado, MP sandbox, dominio/INPI/Resend, cuentas WhatsApp/IA/VAPID, design partners), D3 (sandbox/dispositivo), F2/F3 (APIs maquinaria/mercados), F4 (ARCA), F6 (PWA/push real), E2E Playwright autenticados, UAT y validación externa APTO.

### 2026-12-28 - Cierre de desarrollo Fase 2: marca por cliente (B5), branding de emails (B6) y órdenes de trabajo completas (F5)

- **B5 — Branding por cliente de la cartera:**
  - Nueva entidad/tabla `MarcaClienteAsesor` (`AgroForm.Model/MarcaClienteAsesor.cs`, `AppDbContext.Fase2.cs`) con unicidad `(IdLicencia, IdClienteAsesor)`, FK simple y compuesta por licencia, RLS estricta (FILTER + 3 BLOCK) y grants por tabla en `base_datos.sql`, `migracion_2027_04.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql`.
  - `MarcaAsesorResolucion`: precedencia server-side cliente → licencia → RindeCampo con `PermiteMarcaAsesor` fail-closed; resolución de cliente exclusivo por campaña/campo (campañas compartidas usan marca de licencia, nunca la de un cliente). Integrado en `MiPortal`, portal público/PDF, `ReporteCompartidoService`, `CierreCampaniaService` y PDF de órdenes.
  - `MarcaAsesorService`/`IMarcaAsesorService` y `MarcaAsesorController` aceptan `idClienteAsesor` opcional (query, validado contra la licencia; `NOT_FOUND`/`BAD_REQUEST`/`PLAN_LIMIT` según caso) para Get/Guardar/SubirLogo/EliminarLogo/Logo; mismos límites y validaciones de logo/colores/texto.
  - UI en `/ClienteAsesor/Index`: acción **Marca** (solo Administrador/SuperAdmin) con modal de marca del cliente y tests JS; tests unitarios/controller/integración SQL/RLS (`Fase2MarcaClienteAsesor*`, `fase2-marca-cliente.test.cjs`).
- **B6 — Branding de emails transaccionales:**
  - `MarcaEmailDto` + `EmailMarcaHelper` con saneamiento de nombre/contacto/colores/texto/logo data URI validado; `IEmailService`/`EmailService` aceptan `MarcaEmailDto?` opcional y aplican plantillas fijas con nombre visible `"{asesor} vía RindeCampo"`, colores, logo y pie escapados, manteniendo el dominio `Email:FromAddress` y sin admitir `From`/`Reply-To`/cabeceras/HTML desde el request; sanitización contra header injection; fallback RindeCampo sin marca y HTML/Emisor idénticos al comportamiento previo.
  - `AlertasService` y `SuscripcionAvisos.EnviarEmailsAsync` resuelven la marca de la licencia dentro del scope de sistema existente (fallback sin romper envío); `RegistroService` (activación/reenvío público) envía con marca RindeCampo; `EmailEnviado` sigue global/system-only sin cambio de esquema. Tests `Fase2EmailBrandingTests` (contenido/escape/fallback/header injection/auditoría/flujos).
- **F5 — Órdenes de trabajo completas:**
  - Múltiples productos consumibles: se elimina el límite de un producto; al confirmar se valida cada producto/depósito y se genera una labor por detalle consumible (con su consumo de stock, cantidad por hectárea si aplica) en una única llamada transaccional a `IActividadService.SaveActividadAsync`, con rollback total ante fallo y `IdLaborGenerada` apuntando a la primera labor; detalles de texto libre se conservan sin stock.
  - PDF de orden: `IOrdenTrabajoService.GenerarPdfAsync` + `OrdenTrabajoPdfWriter` (iText7) con marca efectiva (cliente exclusivo → licencia → RindeCampo), datos de campaña/campo/lote/labor, condiciones, observaciones, productos con SENASA/carencia/reingreso, confirmación, lista de adjuntos y croquis/mapa (imagen `croquis` incrustada o polígono JSON `Campo.CoordenadasPoligono` esquemático; fallback lat/long). Endpoint `GET /OrdenTrabajo/Pdf/{id}` con headers no-store/nosniff/noindex.
  - Adjuntos binarios: nueva entidad/tabla `AdjuntoOrdenTrabajo` (`AgroForm.Model/AdjuntoOrdenTrabajo.cs`, SQL/RLS/índices/FK compuesta), `IOrdenTrabajoAdjuntoService`/`OrdenTrabajoAdjuntoService` con límites configurables (`OrdenTrabajo:AdjuntoMaxBytes` default 2 MB/tope 5 MB, `MaxAdjuntosPorOrden` default 10), validación de tipo (`croquis|remito|foto|otro`), magia bytes/Content-Type/extensión para JPEG/PNG/WebP/PDF, lectura exacta del stream, nombre saneado y aislamiento por licencia. Endpoints `SubirAdjunto` (multipart + CSRF + límite request), `ListarAdjuntos`, `DescargarAdjunto` y `EliminarAdjunto` (Admin/Operador, 404/400/503 consistentes).
  - UI/JS `/OrdenTrabajo/Index`: acciones PDF y Adjuntos con modal de subida/listado/descarga/eliminación, escape seguro y tests JS; `appsettings.example.json` con las dos claves nuevas.
- **Documentación:** actualizados `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`, `docs/adr/0004-branding-por-cliente-y-emails.md`, `docs/produccion/runbook-onboarding-asesor-y-portal-productor.md`, `docs/produccion/checklist-ola-0-y-pruebas-reales.md`, `docs/producto/implementacion-fase-2-2026-12-26.md`, `docs/producto/hoja-de-ruta.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` y `plans/plan-fase-2-2026-12-25.md`. SQL/RLS queda en **65 FILTER / 195 BLOCK**.
- **Cierre de desarrollo y pendientes externos:** el código de Fase 2 queda cerrado en su alcance planificado (A–F implementados; B5/B6/F5 incluidos). Siguen pendientes exclusivamente de owner/operación/terceros: Ola 0 (P0.1 secretos/key ring, staging/prod, SQL incremental autorizado, MP sandbox, dominio/INPI/Resend, cuentas WhatsApp/IA/VAPID, design partners), D3 (pruebas reales sandbox/dispositivo), F2/F3 (APIs maquinaria/mercados con partner/fuente licenciada), F4 (add-on ARCA no aprobado; export contable ya cubierto), F6 (PWA/push en dispositivos reales), UAT y validación externa independiente hasta APTO.
- **Revisión independiente final y correcciones (28/12/2026):** 0 críticos ni fugas entre licencias; se corrigieron 1 alto, 3 medios y 4 bajos: (a) validación de dimensiones reales de imágenes (PNG/JPEG/WebP) en logos y adjuntos con `ImagenDimensionValidator` y tope de puntos/rangos del polígono en PDF; (b) marca de cliente sin nombre ya no tapa la de licencia (resolver cae a licencia/RindeCampo); (c) multi-producto valida tope de 50 detalles, solo consume stock en `Pulverizacion`/`Fertilizado`/`Siembra`, trata como informativos los tipos sin consumo y conserva en la observación productos con `IdProducto` sin dosis; (d) vista pública de orden aplica marca de cliente exclusiva; (e) límite de adjuntos serializado por orden con semáforo + lock SQL `UPDLOCK/HOLDLOCK`; (f) tests de integración SQL de confirmación multi-producto, rollback total ante fallo de stock y RLS UPDATE/DELETE cross-tenant en ambas tablas nuevas; (g) runbook de despliegue/AGENTS actualizados con `migracion_2027_04.sql` y ADR 0004 alineado.
- **Segunda ronda de revisión (28/12/2026):** confirmados los 8 cierres anteriores; se corrigieron 2 bajos nuevos: revalidación de dimensiones de logo/croquis antes de decodificar imágenes preexistentes en `PdfService`/`OrdenTrabajoPdfWriter` (`ImagenDimensionValidator`) y corrección de `TryWebp` para aceptar WebP VP8L válidos de 25–29 bytes (con tests específicos del validador). Sin hallazgos críticos/altos/medios abiertos.
- **Verificación real:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **4300/4300**; integración SQL/RLS con LocalDB descartable **216/216**; JS **844/844**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK; `npx playwright test tests/security-static.spec.ts` **6/6**. Sin DDL sobre bases existentes. Sin commit (cambios en working tree sobre `3a0f6a1`).
- **Archivos tocados (principales):** `AgroForm.Model/{MarcaClienteAsesor,AdjuntoOrdenTrabajo}.cs`; `AgroForm.Data/DBContext/AppDbContext.Fase2.cs`; `AgroForm.Business/Contracts/{IMarcaAsesorService,MarcaAsesorDto,IEmailService,MarcaEmailDto,IOrdenTrabajoService,IOrdenTrabajoAdjuntoService,OrdenTrabajoAdjuntoDtos}.cs`; `AgroForm.Business/Services/{MarcaAsesorService,MarcaAsesorResolucion,PortalPublicoService,ReporteCompartidoService,CierreCampaniaService,AlertasService,SuscripcionVigenciaService,RegistroService,OrdenTrabajoService,OrdenTrabajoPdfWriter,OrdenTrabajoAdjuntoService}.cs`; `AgroForm.Business/Utilities/EmailService.cs`; `AgroForm.Web/Controllers/{MarcaAsesorController,OrdenTrabajoController}.cs`, `AgroForm.Web/Models/MarcaAsesorVM.cs`; `AgroForm.Web/Views/{ClienteAsesor,OrdenTrabajo}/Index.cshtml`, `AgroForm.Web/wwwroot/js/views/{clienteAsesor,ordenTrabajo}.js`, `AgroForm.Web/appsettings.example.json`; `Script SQL/{base_datos,migracion_2027_04,fks_compuestas,IX_indices,rls_multitenancy}.sql`; tests `AgroForm.Tests/Services/{Fase2MarcaClienteAsesor*,Fase2EmailBrandingTests,Fase2OrdenTrabajo*,MarcaAsesorControllerTests,RegistroService*}.cs`, `AgroForm.Tests.Integration/{Fase2MarcaClienteAsesorIntegrationTests,Fase2OrdenTrabajoAdjuntoIntegrationTests,RegistroActivacionConcurrenteIntegrationTests}.cs`, `AgroForm.Tests.E2E/js-tests/{fase2-marca-cliente,fase2-ordenes}.test.cjs`; docs/planes citados y `version.md`.

### 2026-12-27 - Correcciones de revisión, importación Shapefile/ISOXML, cobertura Ola E y documentación de cierre Fase 2

- **Revisión independiente de `c034d92` (agroform-reviewer):** 0 críticos y sin fugas entre licencias; se corrigieron los hallazgos en el árbol de trabajo:
  - **Alto 1 — consumo/costo IA:** `AsistenteIAService` registra antes de retornos tempranos (intención desconocida/ambigua, sin campaña/campaña inválida) y preserva `Uso` cuando la intención remota queda fuera de whitelist; `IAInterfaces`/`DocumentoIAProviderService` exponen `Exito/ErrorMessage/ErrorCode/Uso` y conservan tokens/costo en respuestas inválidas (`choices` vacío, sin `message`/`content`, JSON inválido con `usage`); `DocumentoExtraidoService` registra consumo antes de retornos tempranos y re-adjunta el documento tras el `Clear` de `EfTransactionHelper` en SQL; `TranscripcionAudioService` expone uso en fallo sin texto y `WhatsAppService` registra el consumo inmediatamente tras transcribir con registro incremental (delta) y también en transcripción fallida con uso.
  - **Medio 2 — system scope de la cola:** `ProcesarPendientesAsync` ya no mantiene system scope durante `ProcesarMensajeAsync`; se acota a `LeerCandidatosColaAsync`, `TomarMensajeColaAsync`, `LeerCapturaColaAsync` y `ActualizarColaConScopeAsync` (allowlist de `SystemScopeArchitectureTests` actualizada).
  - **Medio 3 — FKs de auditoría:** `fks_compuestas.sql` excluye `AuditoriasExportacion` del cursor de FKs compuestas y limpia idempotentemente FKs `NO ACTION` previas a Campañas/Campos/Lotes; test de integración verifica su ausencia.
  - **Medio 4 — alcance en lote:** `UsuarioService.UpdateRangeAsync` valida, persiste `IdClienteAsesor` (campo `[NonUpdatable]`) e invalida sesión, alineado con `UpdateAsync`.
  - **Bajo 5 — grants/RLS:** `rls_multitenancy.sql` revoca DML de `agroform_app_role` sobre `MensajesWebhookWhatsApp` (cola global system-only vía `SQLSystem`) y mantiene grants/RLS de `AuditoriasExportacion`; test de integración ajustado.
  - **Bajo 6 — tests:** `Fase2RevisorFixesTests` y tests de integración/allowlist cubren los caminos corregidos; segunda ronda de revisión sobre los fixes (IA/transcripción, DBF y vista) sin críticos/altos/medios: se corrigieron 2 bajos (registro fallido en transcripción con uso y test de DBF CP850/LDID con fallback Latin1).
- **F1 — importación Shapefile/ISOXML:** `ImportacionMapaService` (partial + `Parsers.cs`) detecta CSV sin regresión, ISOXML/XML (`DtdProcessing.Prohibit`, `XmlResolver=null`, límites) y ZIP con Shapefile (`.shp` + `.dbf`, `.prj`/`.shx` opcionales, límites de entradas/descomprimido, path traversal rechazado) o `TASKDATA.XML`; decodifica DBF según LDID (437/850/1252/etc. con fallback UTF-8/Latin1), valida geometría básica y resuelve lotes por nombre dentro de la campaña/licencia activa en la transacción/RLS existente. `.shp` suelto devuelve error claro; UI/JS actualizados y vista aclara el alcance ISOXML (`TSK` con nombre directo, sin resolución `PFD`). Sin cambio de esquema.
- **Cobertura Ola E:** 11 archivos/95 casos `Fase2Cobertura*` (alcance/roles, portal/cierre, export writers/auditoría, costos IA/consumo, servicios IA, WhatsApp cola/background/sender, usuarios y reportes acotados); cobertura focalizada medida en `TestResults/coverage-ola-e-*` con exclusiones justificadas (Razor generadas/`Program.cs`/wiring, ramas SQL cubiertas por integración, ramas defensivas y herencia legacy de `ReportService`/`PdfService`/`WhatsAppService`).
- **Documentación B6/C4/operación:** nuevos `docs/adr/0003-arca-facturacion-electronica.md`, `docs/adr/0004-branding-por-cliente-y-emails.md`, `docs/produccion/runbook-onboarding-asesor-y-portal-productor.md` y `docs/produccion/checklist-ola-0-y-pruebas-reales.md`; actualizados `docs/produccion/index.md`, `docs/producto/implementacion-fase-2-2026-12-26.md`, `docs/producto/hoja-de-ruta.md` y `plans/plan-cierre-fase-2-pendientes-2026-12-26.md`.
- **Verificación real:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores**; unitarios **4170/4170**; integración SQL/RLS con LocalDB descartable **209/209**; JS **827/827**; `npm run typecheck` OK; `generate-landing-pricing.cjs --check` OK; `security-static` **6/6**. Sin DDL sobre bases existentes y sin commit nuevo (cambios en working tree sobre `c034d92`).
- **Archivos tocados (principales):** `AgroForm.Business/Contracts/IImportacionMapaService.cs`, `AgroForm.Business/Externos/IA/IAInterfaces.cs`, `AgroForm.Business/Services/{AsistenteIAService,DocumentoExtraidoService,DocumentoIAProviderService,ImportacionMapaService,ImportacionMapaService.Parsers,TranscripcionAudioService,UsuarioService,WhatsAppService}.cs`, `AgroForm.Web/Controllers/ImportacionMapaController.cs`, `AgroForm.Web/Views/ImportacionMapa/Index.cshtml`, `AgroForm.Web/wwwroot/js/views/importacionMapa.js`, `Script SQL/{fks_compuestas,rls_multitenancy}.sql`, tests `AgroForm.Tests/Services/{Fase2Cobertura*,Fase2ImportacionMapa*,Fase2RevisorFixesTests}.cs`, `AgroForm.Tests/Security/SystemScopeArchitectureTests.cs`, `AgroForm.Tests.Integration/Fase2CierreIntegrationTests.cs`, `AgroForm.Tests.E2E/js-tests/fase2-importacion-mapa.test.cjs`, `AgroForm.Tests.E2E/js-tests/fase2-mapas.test.cjs`, docs/planes citados y `version.md`.

### 2026-12-27 - Cierre de pendientes Fase 2: branding, roles, alcance, portal, export XLSX/PDF/auditoría, webhook async y costos IA

- **B1 branding visual:** `MarcaAsesorBranding` valida colores hex/#RGB y contraste, descarta valores inválidos y aplica fallback; `MarcaAsesorPublicaDto` expone colores/`TextoPie`; `PdfService` usa colores/pie de marca; `Portal/Ver`, `ReporteCompartido/Ver` y `Portal/MiPortal` aplican CSS variables seguras y pie escapado con bloqueo por plan. Email por licencia pendiente.
- **B2/B3/B4 roles, alcance y portal:** roles `Productor`/`Lectura`/`Contador` + `PermisosRol`; `Usuarios.IdClienteAsesor` (columna, FK simple y compuesta por licencia, índice), claim `"ClienteAsesor"` y validación de sesión; `AlcanceClienteAsesor` filtra `Campo`, `Lote`, `Campania`, `ClienteAsesor`, `ReporteCierreCampania`, `ReportService` y portal; `SoloLecturaAcotadaFilter` bloquea endpoints no habilitados para Productor/Lectura; `/Portal/MiPortal` y `/Portal/DescargarMiPortal/{idCampania}` de solo lectura con headers sin cache/noindex/nosniff, datos acotados y cierre/PDF solo si la campaña es exclusiva del cliente. `UsuarioService.AsignarClienteAsesorAsync` admin-only con validación de licencia/rol/cliente activo e invalidación de sesión.
- **C1/C2/C3 export contable:** dataset único para CSV/XLSX/PDF; escritor XLSX OOXML sin dependencias externas (hojas Metadatos/Gastos/Compras/Ventas/Labores/Totales/Resultados/TotalesPorCultivo), PDF resumen iText, controller/JS con CSRF y botones por formato, conciliación con cierre y alcance explícito de gastos/compras de campaña; tabla/entidad `AuditoriasExportacion` con RLS/grants/índices y persistencia de cada descarga (si falla auditoría no se entrega archivo).
- **D1 webhook WhatsApp asíncrono:** tabla global `MensajesWebhookWhatsApp` con RLS system-only, dedupe único por `ProveedorMessageId`, estados Pendiente/Procesando/Procesado/Error, intentos/backoff/recuperación de vencidos; `EncolarWebhookAsync`, `ProcesarPendientesAsync` y `WhatsAppWebhookBackgroundService`; controller solo encola y responde rápido; claim condicional SQL (`ExecuteUpdate`) y tests de encolado/procesado/error/reintento/backoff/máximo/recuperación.
- **D2 costos y presupuesto IA:** `IAPreciosSettings`/`IAPreciosModelo` por modelo/unidad con cultura invariante y descarte de negativos; parseo de `usage` en extracción, documentos, asistente y transcripción; registro de tokens/costo en `ConsumoServicio`; presupuesto mensual global (system scope acotado) y por licencia con corte `PRESUPUESTO_AGOTADO`, alertas 80/100% y estado de consumo.
- **SQL/RLS:** `Usuarios.IdClienteAsesor`, `AuditoriasExportacion`, `MensajesWebhookWhatsApp`; `TenantPolicy` queda con **63 FILTER / 189 BLOCK**; scripts `base_datos.sql`, `migracion_2027_04.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql`; `TenantPolicyCoverageIntegrationTests` incluye `MensajesWebhookWhatsApp` como global sensible con RLS. Sin DDL sobre bases existentes.
- **Verificación:** build **0 errores**; unitarios **4048/4048**; integración SQL/RLS **209/209** (incluye `Fase2CierreIntegrationTests` y `TenantPolicyCoverageIntegrationTests`); JS **821/821**; `npm run typecheck` OK; `scripts/generate-landing-pricing.cjs --check` OK; `security-static` **6/6**. Cobertura 100% focalizada de ramas nuevas (Ola E), prueba real sandbox/dispositivo (D3), Ola 0 owner, integraciones P1 y validación externa APTO siguen pendientes. Sin commit.
- **Archivos tocados (principales):** `AgroForm.Model/{EnumClass,Usuario,Fase2Exportacion,Fase2WhatsAppCola,Configuraciones/UserAuth,IUserContext}.cs`, `AgroForm.Data/DBContext/AppDbContext*.cs`, `AgroForm.Business/Contracts/{CapturaDtos,IWhatsAppService,IConsumoServicioService,IExportContableService,IUsuarioService,IPortalPublicoService,PortalPublicoDtos,ReporteCompartidoDto,IEmailService...}.cs`, `AgroForm.Business/Externos/IA/*`, `AgroForm.Business/Services/*` (Auth/Permisos/Alcance/Portal/Report/Cierre/Export/WhatsApp/IA/Consumo/Usuario/WhatsAppWebhookBackgroundService), `AgroForm.Web/Controllers/*`, `AgroForm.Web/Filters/SoloLecturaAcotadaFilter.cs`, `AgroForm.Web/Utilities/UserContext.cs`, `AgroForm.Web/Models/*`, vistas `Portal/Ver`, `Portal/MiPortal`, `ReporteCompartido/Ver`, `ExportContable/Index`, `Usuario/Index`, `Home/Index`, `MenuLateral`, JS/CSS, `Program.cs`, `appsettings.example.json`, `Script SQL/*`, tests unitarios/integración/JS nuevos y modificados, `docs/adr/0002...`, `docs/producto/implementacion-fase-2-2026-12-26.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-2-2026-12-25.md`, `plans/plan-cierre-fase-2-pendientes-2026-12-26.md`, `version.md`.

### 2026-12-26 - Plan de cierre de pendientes de Fase 2

- Se creó `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` con Olas A–H priorizadas para cerrar lo pendiente tras el commit `c462509`: re-revisión `agroform-reviewer`, Ola 6 P0 (branding visual PDF/portal/emails, roles avanzados, alcance por `ClienteAsesor`, portal productor autenticado), export contable XLSX/PDF + auditoría/conciliación, webhook async/costos-tokens/presupuesto, cierre de cobertura 100%, integraciones P1 (Shapefile/ISOXML, John Deere/FieldView, BCR/Cañuelas, ARCA, PDF/croquis/adjuntos), Ola 0 owner y UAT/validación externa hasta APTO; incluye responsable, dependencias, pruebas, gate y próximos 10 pasos.
- Se actualizaron `plans/plan-fase-2-2026-12-25.md` (enlace al plan de cierre) y `docs/producto/hoja-de-ruta.md` (nota).
- **Verificación:** cambio exclusivamente documental; no aplica build/tests (sin cambios de código). Sin commit.
- **Archivos tocados:** `plans/plan-cierre-fase-2-pendientes-2026-12-26.md`, `plans/plan-fase-2-2026-12-25.md`, `docs/producto/hoja-de-ruta.md`, `version.md`.

### 2026-12-26 - Implementación incremental Fase 2 (Olas 1–6) y revisión

- Implementación con subagentes de archivos disjuntos + integración + revisión `agroform-reviewer`:
  - **Modelos/SQL/RLS:** 14 tablas nuevas tenant (`VinculosWhatsApp`, `CapturasEntrantes`, `ConsumosServicio`, `ReglasAlerta`, `PreferenciasAlertaUsuario`, `AlertasEnviadas`, `SuscripcionesPush` con `EndpointHash`, `OrdenesTrabajo`, `OrdenesTrabajoDetalle`, `EnlacesOrdenTrabajo`, `DocumentosExtraidos`, `ImportacionesMapa`, `MapasLoteResumen`, `ClientesAsesor`) y columnas en planes/productos/compras/campos/marca; `base_datos.sql`, `migracion_2027_04.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql` actualizados (61 FILTER / 183 BLOCK).
  - **Ola 1:** captura WhatsApp texto/audio/imagen con vinculación por código, webhook firmado HMAC/dedupe/reintento, extracción IA con fallback, confirmación idempotente a labor/gasto+stock, cupos/consumo atómico, bandeja/UI/JS.
  - **Ola 2:** asistente IA whitelist con plan/cupo y lectura de documentos (TXT/CSV local + proveedor HTTP si `IA:Habilitado`/BaseUrl/ApiKey), confirmación transaccional a `AnalisisSuelo`/`CompraProducto`.
  - **Ola 3:** alertas helada/lluvia/ventana/recordatorio/stock mínimo con Open-Meteo, dedupe/retry, preferencias, in-app/email/Web Push VAPID real y WhatsApp con `AlertaWhatsAppSenderService` (vínculo verificado + cupo); SW v5.
  - **Ola 4:** órdenes de trabajo con link público token hash/expiración/revocación, confirmación transaccional labor+stock (un producto/per-ha), SENASA en producto, remito en compra y export trazabilidad CSV.
  - **Ola 5 (parcial):** export contable CSV es-AR conciliado con mitigación de fórmulas; importación de mapas CSV transaccional (Shapefile/ISOXML/API maquinaria pendientes).
  - **Ola 6 (parcial):** `MarcaAsesor` colores/texto validados + `ClienteAsesor` CRUD/asignación de campos/resumen + ADR 0002 (branding visual en PDF/portal, roles nuevos y portal productor pendientes).
  - **Integración/seguridad:** `Program.cs` registra job de alertas, cliente WhatsApp, sender WhatsApp y cliente WebPush sin redirects; `appsettings.example.json` con secciones nuevas vacías; `MenuLateral`; allowlist de `SystemScopeArchitectureTests`; `Campo.IdClienteAsesor` `[NonUpdatable]`; suite de integración Fase 2 en colección propia `SqlServerFase2`; `SqlServerFixture` aplica `migracion_2027_04.sql`.
  - **Correcciones tras revisión:** SSRF Web Push (HTTPS + bloqueo IP privadas/loopback + sin redirects), idempotencia/bloqueo/expiración de confirmación de documentos, retry de extracción respeta plan/cupo, `IA:Habilitado` obligatorio en proveedor remoto, consumo atómico con `UPDLOCK/HOLDLOCK`, `DeleteBehavior` EF alineado a SQL, orden con un producto y cálculo por hectárea, dedupe de alertas reintentable/ventana horaria, rate limit/mensaje genérico de vinculación, logs de media sanitizados, mitigación de fórmula CSV, endpoints genéricos de cartera restringidos.
- **Verificación:** build 0 errores; unitarios **3930/3930**; integración SQL/RLS **205/205** (base descartable con `migracion_2027_04.sql`); JS **819/819**; typecheck OK; landing `--check` OK; `security-static` 6/6; cobertura focalizada Fase 2 en `TestResults/coverage-fase2` y `coverage-fase2-integration` con deuda residual de ramas documentada. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados:** `AgroForm.Model/Fase2*.cs`, modelos editados (`PlanLicencia`, `Producto`, `CompraProducto`, `Campo`, `MarcaAsesor`, `EnumClass`), `AgroForm.Data/DBContext/AppDbContext*.cs`, `AgroForm.Business/Contracts/*`, `AgroForm.Business/Externos/{IA,WhatsApp}/*`, `AgroForm.Business/Services/*`, `AgroForm.Web/Controllers/*`, `Views/{Alertas,AsistenteIA,Captura,ClienteAsesor,DocumentoExtraido,ExportContable,ImportacionMapa,OrdenTrabajo,WhatsApp}/*`, vistas/js de producto/compra/marca, `wwwroot/js/views/*`, `wwwroot/sw.js`, `Program.cs`, `appsettings.example.json`, `MenuLateral/Default.cshtml`, `Script SQL/*`, tests `Fase2*` unit/integración/JS, `docs/producto/implementacion-fase-2-2026-12-26.md`, `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`, plan/hoja de ruta/estado-y-brechas, `version.md`.
- **Pendientes:** Ola 0 owner/operación, P0 de Ola 6 (branding visual, roles, portal productor autenticado), export XLSX/PDF/auditoría, Shapefile/API maquinaria, BCR/Cañuelas, facturación ARCA, procesamiento async webhook, costo por tokens/alertas, prueba real push/WhatsApp/IA, cierre de cobertura de ramas nuevas y validación externa independiente.

### 2026-12-25 - Endurecimiento del aislamiento multi-licencia: implementación y validación externa APTO

- Se ejecutó completo el plan `plans/plan-endurecimiento-multitenancy-2026-12-25.md` (Olas 1–4) con foco en cerrar los riesgos residuales H1–H5 de la revisión del 25/12/2026:
  - **Guardia runtime SQL/RLS (H1):** `SqlTenantIsolationGuard`, `SqlTenantSecurityHealthCheck` y `SqlTenantIsolationStartupPolicy`; valida al arrancar (fail-fast en Production/Staging, bypass sólo explícito en Development/Testing con log `Critical`) y en `/health` (`sql-tenant-isolation`, checks en paralelo, timeouts ≤5 s, sin credenciales en logs/mensajes) que el login app tenga rol mínimo (sin `db_owner`/rol de sistema/owner/`sysadmin`), `TenantPolicy` exista/habilitada (metadata vía `VIEW DEFINITION` o fallback conductual fail-closed, con `Campos` vacía = fallo) y `SQLSystem` sea distinta y del rol de sistema. Se agregaron `Tenancy:*` no secretos a `appsettings.example.json`.
  - **RLS sobre globales sensibles (H2):** `Script SQL/rls_multitenancy.sql` agrega `fn_LicenciaReadPredicate`/`fn_LicenciaWritePredicate` y `fn_SystemOnlyPredicate`, FILTER + 3 BLOCK en `Licencias` y `EmailEnviado`, `REVOKE` de DML de app en `EmailEnviado`, `SELECT` de `Licencias` y `GRANT VIEW DEFINITION` (sólo metadata), manteniendo idempotencia. `LicenciaService.GetByIdAsync`/`GetAllAsync` restringen a la propia salvo SuperAdmin; nuevo `ObtenerParaLoginAsync` exige el `TenantScope` explícito de la licencia candidata; `AccessController.Login` abre ese scope recién tras validar credenciales/estado/email; `EmailAuditoriaService.RegistrarAsync` abre system scope acotado (best-effort) y `ListarAsync`/`ObtenerAsync` exigen `IsSuperAdmin` + system scope.
  - **Contratos fail-closed (H3/H4):** `CampaniaService.GetCurrentByLicencia` ya no abre system scope incondicional y exige scope activo no-sistema de la licencia pedida (`SimulacionController` abre `TenantScope` explícito sólo para SuperAdmin y limpia campaña anterior al cambiar a una licencia sin campaña); `SateliteService.ActualizarIndicesLoteAsync` recibe `idLicenciaEsperada` obligatorio, filtra lote por `Id` + `IdLicencia` aun en system scope y no escribe índices/logs si no coincide (controller pasa `IUserContext.IdLicencia` o `licenciaKey`; catch no audita sin pertenencia verificada).
  - **Invalidación inmediata de sesión (H5):** nuevo `SesionInvalidacionService` (`InvalidarUsuario`/`InvalidarLicenciaAsync`) mantiene el cache de 60 s pero invalida al instante en cambios de rol/activo/email/borrado de `Usuario`, cambios de `Activo`/`EsPrueba`/`FechaFinPrueba` de `Licencia` (servicio, consola SuperAdmin, vigencia, Mercado Pago) y confirmación de email; `UsuarioService.UpdateRangeAsync` ahora bloquea escalada `SuperAdmin`, normaliza/valida emails duplicados e invalida sesiones, y `DeleteRangeAsync` invalida. La invalidación por licencia es best-effort con techo residual de 60 s documentado y testeado.
  - **Gobernanza y bugs estabilizados:** `SystemScopeArchitectureTests`/`SystemScopeCallScanner` comparan cada `BeginSystemScope` de Business/Web contra allowlist bidireccional (archivo+método+motivo) y prohíben aperturas alternativas (`esScopeSistema: true`, `AsSystem()`); sin `IgnoreQueryFilters` en producción. Se corrigió `TenantSessionContextInterceptor` para conservar la cadena/credenciales app entre ciclos app→sistema→app. `Automation:ApiKey` quedó documentado/acotado por test estático y con auditoría de `idLicencia` sin clave ni payload en `/api/automation/lluvia/consultar` (migración a API key por licencia pendiente Fase 2).
  - **Tests:** matriz IDOR por servicio/controller (Campo, Lote, Campania, Actividad, Gasto, Adjunto, Offline, Importacion, Reporte, Portal, ReporteCompartido, Licencia, Usuario, globales, Suscripcion), suite SQL/RLS estructural y dinámica (`TenantPolicyCoverageIntegrationTests`, `RlsTablasSensiblesIntegrationTests`, `RlsGlobalesSensiblesIntegrationTests`, `RlsTests`), SP `GetLaboresByAsync` con dos licencias, guardia runtime contra SQL real, login/sesión/simulación, invalidación inmediata con `IMemoryCache` y RLS, y estáticos de `Automation:ApiKey`/scopes.
  - **Docs:** `docs/adr/0001-multitenancy-por-licencia.md` (endurecimiento y limitaciones de cobertura declaradas), `docs/produccion/runbook-despliegue.md` §5.8 (orden de despliegue, verificación `/health`/login y rollback), `AGENTS.md` (invariantes nuevos), `docs/seguridad/auditoria-2026-12.md` (lectores de `Automation:ApiKey` y grants T2.4) y `plans/control-endurecimiento-log.md` (bitácora de revisión independiente).
- **Verificación (en secuencia, sin unitarios e integración en paralelo):** `dotnet build AgroForm.sln --nologo` → 0 errores (warnings preexistentes); unitarios completos **3322/3322 ×3 corridas** antes de los últimos Bajos y **3325/3325** al cierre; integración SQL/RLS con base descartable LocalDB **189/189 ×2** y **189/189** al cierre; `npm run test:js` **646/646**; `npm run typecheck` OK; `generate-landing-pricing.cjs --check` OK; `security-static.spec.ts` **6/6**; cobertura unitaria `TestResults/coverage-endurecimiento-unit` **82,98% líneas / 71,57% ramas** (clases clave 89,6–100% líneas); `dotnet list package --vulnerable` sin hallazgos; `IgnoreQueryFilters`/`AsSystem()` en producción: 0.
- **Validación externa independiente (4.2, contexto nuevo sólo lectura):** veredicto **APTO**, sin hallazgos Bloqueante/Crítico/Alto/Medio; 5 observaciones Bajas, 4 corregidas (encoding del runbook, `UsuarioService.DeleteRangeAsync`, assert directo de timeout, fila de grants en auditoría + alias `Tenancy__EnforceSqlGuard`) y la 5.ª (sin integración E2E satelital / `Campos` vacía sólo unitario / login HTTP por piezas) declarada en el ADR como limitación vigente. Validador: 385/385 tests enfocados y build de integración 0 errores/0 advertencias.
- **Pendientes del owner/operación (no bloquean código):** aplicar `Script SQL/rls_multitenancy.sql` actualizado en local/staging/producción con backup y autorización (`sqlcmd -I`, orden del runbook §5.8); prueba manual PWA offline en celular real; rotación/purga de secretos históricos y key ring (P0.1); credenciales reales/deploy. No se ejecutó DDL sobre bases existentes ni deploy.
- **Archivos tocados (resumen):** producción/SQL `AgroForm.Web/Utilities/SqlTenantIsolationGuard.cs`, `SqlTenantSecurityHealthCheck.cs`, `SqlTenantIsolationStartupPolicy.cs`, `AgroForm.Web/Program.cs`, `Controllers/{AccessController,SimulacionController,SateliteController,AutomationController}.cs`, `appsettings.example.json`, `AgroForm.Business/Services/{LicenciaService,UtilidadService,EmailAuditoriaService,CampaniaService,SateliteService,UsuarioService,SuperAdminPanelService,SuscripcionVigenciaService,SuscripcionMercadoPagoService,RegistroService,SesionInvalidacionService}.cs`, `AgroForm.Business/Contracts/{ILicenciaService,IEmailAuditoriaService,ISateliteService,ISesionInvalidacionService}.cs`, `AgroForm.Data/Security/TenantSessionContextInterceptor.cs`, `Script SQL/rls_multitenancy.sql`, docs citadas y tests unitarios/integración nuevos y ajustados. Sin migraciones EF, sin secretos versionados y sin `IgnoreQueryFilters` nuevos.

### 2026-12-25 - Plan Fase 2 (paridad competitiva) y actualización documental

- Se creó `plans/plan-fase-2-2026-12-25.md` como fuente operativa de la Fase 2 con principio de paridad competitiva ("al menos lo mismo que la competencia" antes de lanzar): matriz de paridad (WhatsApp/voz/foto+IA, alertas proactivas+push, órdenes de trabajo/contratistas/SENASA/remitos, maquinaria/mapas con fallback Shapefile/CSV, mercados ampliados, export contable/ARCA, white label/cartera/portal del productor/roles), checklist must-have, decisiones a confirmar con el owner, olas 0–7 con tareas/modelo de datos/configuración/tests/criterios de salida, costos variables/cupos, riesgos, próximos pasos y gate de Fase 2.
- Se actualizaron `docs/producto/hoja-de-ruta.md` (nota y entrada del 25/12 con enlace al plan y regla de paridad en Fase 2), `docs/producto/estado-y-brechas-2026-12-24.md` (Fase 2 planificada/no iniciada, enlace al plan, corrección del conteo RLS a 45 tablas/135 predicados BLOCK, eliminación de párrafo duplicado y actualización del estado de commit de la deuda técnica en `9032539`) y `docs/producto/analisis-competitivo-y-estrategia.md` (enlace al plan de paridad Fase 2).
- **Verificación:** cambio exclusivamente documental; no se ejecutaron build ni tests (sin cambios de código de producción). Sin commit.
- **Archivos tocados:** `plans/plan-fase-2-2026-12-25.md`, `docs/producto/hoja-de-ruta.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `docs/producto/analisis-competitivo-y-estrategia.md`, `version.md`.

### 2026-12-25 - Plan de endurecimiento del aislamiento multi-licencia

- Se creó `plans/plan-endurecimiento-multitenancy-2026-12-25.md` como plan ejecutable para otro agente, basado en los hallazgos de la revisión del 25/12/2026: guardia runtime de login/RLS al arrancar y en `/health`; RLS para `Licencia` (propia o sistema) y `EmailEnviado` (sólo sistema) con ajuste de scopes/grants; contratos fail-closed para `CampaniaService.GetCurrentByLicencia`, `LicenciaService.GetByIdAsync` y `SateliteService.ActualizarIndicesLoteAsync`; invalidación inmediata de la caché de sesión por usuario/licencia; test de arquitectura con allowlist de `BeginSystemScope`; y matriz de tests unitarios/integración/RLS/IDOR/estáticos, documentación, orden de despliegue y validación externa hasta APTO.
- **Archivos tocados:** `plans/plan-endurecimiento-multitenancy-2026-12-25.md` (nuevo), `version.md`. Sin cambios de código, sin DDL y sin commit.

### 2026-12-25 - Análisis de aislamiento multi-licencia y probabilidad de fuga de datos

- Revisión de solo lectura del aislamiento entre licencias en la base compartida: query filters de EF (`AppDbContext`), write guard, scopes de sistema explícitos, RLS SQL (`rls_multitenancy.sql` con 42 tablas estrictas + 3 opcionales y 135 predicados BLOCK), interceptor de `SESSION_CONTEXT`, middleware de tenant, endpoints públicos/API keys/webhooks/adjuntos/offline y SQL crudo/SP. Sin cambios de código de producción.
- Resultado: no se encontró un camino explotable concreto desde una licencia normal hacia datos de otra; probabilidad actual **muy baja** en flujos normales, con riesgos residuales de configuración operativa (verificar que `ConnectionStrings:SQL` use `agroform_app` y no un login privilegiado), tablas globales sensibles sin RLS (`Licencia`, `EmailEnviado`), dependencia de filtros explícitos en scopes de sistema (`CampaniaService.GetCurrentByLicencia`, `SateliteService.ActualizarIndicesLoteAsync`), ventana de caché de sesión de hasta 60 s ante reasignación/desactivación y `Automation:ApiKey` global con operación cross-license por diseño. Recomendaciones de hardening documentadas en la respuesta de la revisión.
- **Verificación:** `dotnet test AgroForm.Tests ... --filter "TenancyArchitectureTests|TenantIsolationTests|TenantScopeLifecycleTests|TenantSessionInterceptorEdgeTests|WebHardeningSourceTests"` → **66/66**; `dotnet test AgroForm.Tests.Integration ... --filter "RlsTests|TenantScopeRestoreTests"` → **19/19**. Sin DDL sobre bases existentes. Archivos tocados: `version.md` (solo documentación; sin commit).

### 2026-12-25 - Cierre de deuda Fase 1: validación externa final APTO

- La **6.ª pasada del validador externo independiente** (contexto nuevo, solo lectura) emitió **APTO para cerrar la deuda técnica de Fase 1**, sin hallazgos bloqueantes, altos, medios ni bajos. Confirmó cerrados los 3 hallazgos de la 5.ª pasada: colección serial de `ImportacionParserGeometriaTests` (`ImportacionServiceSerial`) sin carreras de estado estático, borrado transaccional de adjuntos del gasto asociado en `CompraProductoService.DeleteAsync` y descarte de compresiones de foto pendientes con `secuenciaFoto`/`limpiarFotoFormulario` al cancelar o cambiar edición offline.
- **Verificación del validador (en secuencia):** `dotnet build AgroForm.sln --nologo -m:1` → 0 errores/0 advertencias; filtro `FullyQualifiedName~Importacion` 108/108; `ConfirmarAsync_EnParalelo_ComparteLockYLiberaEntrada` 5/5 corridas; unitarios completos **3167/3167** en 3 corridas consecutivas; integración SQL/RLS descartable **157/157** en 2 corridas consecutivas; `npm run test:js` **646/646**; `npm run typecheck` OK; `generate-landing-pricing.cjs --check` OK (5 archivos); `security-static.spec.ts` **6/6**; `coverage-final6` (82,93% líneas / 71,28% ramas globales) y `coverage-integration6` verificados. Revisó además locks/atomicidad/importación/parser/comparativa/flags satélite-IA/adjuntos-RLS-offline/CSP-CSRF/tenancy y documentación: sin regresiones ni fugas entre licencias.
- **Pendientes exclusivos del owner/operación (no bloqueo de código):** prueba manual en celular real (PWA instalada, modo avión, alta/edición/eliminación, foto, sync/reintento, logout/limpieza, carga <60 s); aplicar `migracion_2026_12.sql`/`rls_multitenancy.sql`/`IX_indices.sql` con backup y autorización en base local/staging/producción (sin `base_datos.sql` sobre bases existentes); credenciales reales y deploy.
- **Archivos tocados:** solo documentación (`version.md`, `plans/plan-cierre-deuda-fase-1-2026-12-24.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `docs/producto/hoja-de-ruta.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`). Sin cambios de código y sin commit (pendiente de pedido explícito).

### 2026-12-24 - Cierre de deuda Fase 1: correcciones tras la 5.ª validación externa independiente

- La 5.ª pasada del validador externo independiente confirmó cerrados los hallazgos de la 4.ª (SW v4 y reset de `Id` en altas con reintento), sin bloqueantes ni altos, y emitió **NO APTO** con 1 medio y 2 bajos; los tres corregidos:
  - **Medio — carrera de estado estático entre tests de importación:** `ImportacionParserGeometriaTests` llamaba a `ConfirmarAsync` con la misma licencia/campaña `1:1` que `ImportacionServiceTests`/`ImportacionAtomicidadTests` sin pertenecer a la colección serial, por lo que en paralelo podía fallar `ConfirmarAsync_EnParalelo_ComparteLockYLiberaEntrada` (`ConfirmacionesActivas`/`ReferenciasConfirmacion`). Se agregó `[Collection("ImportacionServiceSerial")]` a `ImportacionParserGeometriaTests`; filtro acotado y suite completa quedan determinísticos.
  - **Bajo — adjunto huérfano al eliminar una compra:** `CompraProductoService.DeleteAsync` ahora borra los `AdjuntoOperacion` del gasto asociado (`TipoEntidad == "gasto" && IdEntidad == gasto.Id`) dentro de la misma transacción antes de eliminar el gasto, igual que `GastoService.DeleteAsync`/`ActividadService.EliminarActividadAsync`. Test de integración ampliado en `TransaccionesRetryIntegrationTests.CompraProductoService_ConRetry_CreaYEliminaCompra` con adjunto insertado en SQL y verificación de borrado.
  - **Bajo — foto offline tardía tras cancelar edición o cambiar de operación:** `reiniciarModoNuevo`, `iniciarEdicionReciente` e `iniciarEdicionItemCola` ahora limpian la foto con `limpiarFotoFormulario()`, que incrementa `secuenciaFoto`; si una compresión asíncrona pendiente resuelve o rechaza después, `seleccionarFoto` la descarta sin pisar la foto/preview/aviso de error del formulario nuevo o de la otra edición. Tests JS nuevos con compresión diferida (cancelar, rechazo tardío, cambio a reciente con adjunto, cambio a item de cola con adjunto).
- **Verificación final:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas aisladas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas, incluye cobertura); `npm run test:js` → **646/646**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura `TestResults/coverage-final6` (global unitaria **82,93% líneas / 71,28% ramas**) y `TestResults/coverage-integration6`. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (correcciones):** `ImportacionParserGeometriaTests.cs`, `CompraProductoService.cs`, `TransaccionesRetryIntegrationTests.cs`, `offline.js`, `offline-view.test.cjs`; documentación.
- **Pendiente:** 6.ª pasada del validador externo independiente; prueba manual en celular real; DDL autorizado con backup en local/staging/producción.

### 2026-12-24 - Cierre de deuda Fase 1: correcciones tras la 4.ª validación externa independiente

- La 4.ª pasada del validador externo independiente confirmó cerrados los hallazgos de la 3.ª y emitió **NO APTO** con 1 medio y 1 bajo; ambos corregidos:
  - **Medio — Service Worker no invalidaba caché:** se subió `VERSION_CACHE` de `v3` a `v4` en `AgroForm.Web/wwwroot/js/views/offline-sw-core.js` y se cambió el comentario de cabecera de `AgroForm.Web/wwwroot/sw.js` para forzar la actualización del SW; al activarse se borra `agroform-offline-v3` y se re-descarga el precache (offline-core/offline) y los JS de vistas, evitando servir JS viejo con el HTML nuevo en navegadores con SW ya instalado.
  - **Bajo — reintento de altas bajo `PlanLicenciaLock` reenviaba identidad explícita (error 544):** se resetea `Id = 0` por intento en `CampoService.CreateAsync`/`CreateRangeAsync` (incluidos lotes anidados), `LoteService.CreateAsync`/`CreateRangeAsync`/`CreateRangeForCampaniaAsync`, `UsuarioService.CreateAsync`/`CreateRangeAsync` y `CampaniaService.CreateAsync`/`CreateRangeAsync` (los lotes anidados ya se reseteaban). Tests de integración nuevos en `TransaccionesRetryIntegrationTests` con `FailingCommitInterceptor` + `ReintentarUnaVezStrategy` cubriendo las 9 altas (11/11 en la clase; fallo de commit + reintento sin 544 y sin duplicados).
- **Verificación final:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas aisladas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas, incluye cobertura); `npm run test:js` → **642/642**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura `TestResults/coverage-final5` (global unitaria **82,92% líneas / 71,28% ramas**) y `TestResults/coverage-integration5`. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (correcciones):** `offline-sw-core.js`, `sw.js`, `CampoService.cs`, `LoteService.cs`, `UsuarioService.cs`, `CampaniaService.cs`, `TransaccionesRetryIntegrationTests.cs`; documentación.
- **Pendiente:** 5.ª pasada del validador externo independiente; prueba manual en celular real; DDL autorizado con backup en local/staging/producción.

### 2026-12-24 - Cierre de deuda Fase 1: correcciones tras la 3.ª validación externa independiente

- La 3.ª pasada del validador externo independiente confirmó cerrados M1 y B1 de la 2.ª pasada, y emitió **NO APTO** con 1 bloqueante, 1 alto, 1 medio y 4 bajos; todos corregidos:
  - **Bloqueante — transacciones manuales incompatibles con `EnableRetryOnFailure`:** nuevo helper `EfTransactionHelper` que, en SQL relacional sin transacción ambiente, ejecuta la operación dentro de `Database.CreateExecutionStrategy().ExecuteAsync` con `ChangeTracker.Clear()` por intento, transacción y commit/rollback; si hay transacción ambiente (idempotencia/lock) o proveedor no relacional ejecuta directo. Refactorizados `GastoService.DeleteAsync`, `ActividadService.EliminarActividadAsync`/`UpdateActividadAsync`/`SaveActividadAsync`, `StockService.RegistrarAjusteAsync`/`RegistrarTransferenciaAsync` y `CompraProductoService.CreateAsync`/`DeleteAsync` (re-consulta y reseteo de IDs/auditoría por intento). Antes el borrado online de gastos/labores fallaba con 503 en la configuración real; ahora funciona. Nuevo `TransaccionesRetryIntegrationTests` (7 tests con `EnableRetryOnFailure`, incluyendo reintentos transitorios reales sin duplicar registros/gastos/stock).
  - **Alto — mismo patrón en creación/edición de labores, stock y compras:** cubierto por el helper y los tests de retry (crear/editar labor con consumo, ajustes/transferencias de stock, alta/baja de compra).
  - **Medio — validación al crear labor offline respondía 503:** `ActividadController.CrearLaborInternoAsync` preserva `VALIDATION_ERROR`/`NOT_FOUND` de `SaveActividadAsync` en lugar de forzarlos a `SAVE_FAILED`; con clave de idempotencia responden `400` (la cola los marca error) y los fallos de guardado siguen siendo transitorios (`503`/`200 Success=false` según rama). Tests actualizados/agregados.
  - **Bajos:** UI satelital (`Views/Reporte/Campo.cshtml` + `reporteCampos.js`) lee `data-permite-satelite` (`ViewBag.PermiteSatelite` desde `ReporteController.Campo()` con `IPlanLicenciaService`, fail-closed) y no crea/activa capas NDVI/NDWI si el plan no permite, mostrando aviso; `PlanLicenciaLock` aplica el timeout también al semáforo intra-proceso (`WaitAsync(TimeSpan, ct)`) devolviendo `CONCURRENCY_ERROR` sin ejecutar la operación; `docs/producto/analisis-competitivo-y-estrategia.md` actualizado (móvil/offline ya no figura como parcial sin edición/fotos); documentación de cobertura ajustada para no afirmar 100% absoluto y listar ramas no cubiertas (p. ej. lote sin superficie en `CampaniaService`, defensiva `tipo != origen` en `CopiarPropiedadesEditables`, ramas preexistentes de `SateliteController`/`ActividadController`).
- **Verificación final:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas aisladas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas, incluye cobertura; nueva `TransaccionesRetryIntegrationTests`); `npm run test:js` → **642/642**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura `TestResults/coverage-final5` (global unitaria **82,92% líneas / 71,28% ramas**) y `TestResults/coverage-integration5`. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (correcciones):** `EfTransactionHelper.cs` (nuevo), `GastoService.cs`, `ActividadService.cs`, `StockService.cs`, `CompraProductoService.cs`, `PlanLicenciaLock.cs`, `ActividadController.cs`, `ReporteController.cs`; `Views/Reporte/Campo.cshtml`, `reporteCampos.js`; tests .NET (`ActividadController*Tests`, `PlanLicenciaLockTests`, `ReporteControllerTests`, `SecurityFixesTests`, `TransaccionesRetryIntegrationTests` nuevo y ajustes en tests de integración existentes) y JS (`reporteCampos-satelite.test.cjs` nuevo); `analisis-competitivo-y-estrategia.md`, `version.md`, `estado-y-brechas-2026-12-24.md`, `hoja-de-ruta.md`, `implementacion-fase-1-2026-12-23.md`, plan de cierre.
- **Pendiente:** 4.ª pasada del validador externo independiente; prueba manual en celular real; DDL autorizado con backup en local/staging/producción.

### 2026-12-24 - Cierre de deuda Fase 1: correcciones tras la 2.ª validación externa independiente

- La 2.ª pasada del validador externo independiente confirmó cerrados los 8 hallazgos de la 1.ª pasada, sin bloqueantes ni altos, y emitió **NO APTO** con 1 medio (M1) y 1 bajo (B1); ambos corregidos:
  - **M1 — Siembra perdía `idCicloCultivo` al editarse sin ciclo (podía dejar la cola offline en loop de 503):** `ActividadService.CopiarPropiedadesEditables` ya no copia `IdCicloCultivo` cuando el valor entrante es `<= 0`, preservando el ciclo original; un ciclo positivo válido se sigue copiando y validando por licencia/referencia; tests unitarios (0/-5 preserva, positivo válido actualiza, positivo ajeno devuelve `VALIDATION_ERROR`) y de integración SQL (`OfflineStockIntegrationTests`: editar Siembra con `IdCicloCultivo=0` conserva la columna y actualiza observación sin error FK/503). Refuerzo frontend: `construirItemActualizar` completa `idCicloCultivo` con `lote.idCicloActivo` del bootstrap cuando la operación no lo trae; tests JS de `construirItemActualizar` y del flujo `crear`→`actualizar` de Siembra con `EditarLabor` incluyendo el ciclo.
  - **B1 — Error de DB al validar plan satelital devolvía 403 PLAN_LIMIT:** `SateliteController` distingue `Success && !Data` (`403 PLAN_LIMIT` con mensaje de negocio) de `!Success` (`503 SERVICE_UNAVAILABLE` con mensaje genérico, fail-closed, sin detalles) en todos los endpoints cookie y API key; `/satelite/health` sigue sin validar plan. Tests actualizados/agregados en `SateliteControllerSecurityTests` (503 por error de plan en cookie y API key, manteniendo 403/permiso/health).
- **Verificación final:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas completas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas, incluye cobertura); `npm run test:js` → **642/642**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura `TestResults/coverage-final5` (global unitaria **82,92% líneas / 71,28% ramas**) y `TestResults/coverage-integration5`. Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (correcciones):** `ActividadService.cs`, `SateliteController.cs`, `offline-core.js`; tests `ActividadServiceTests.cs`, `SateliteControllerSecurityTests.cs`, `OfflineStockIntegrationTests.cs`, `offline-v2.test.cjs`, `offline-view.test.cjs`; documentación.
- **Pendiente:** 3.ª pasada del validador externo independiente; prueba manual en celular real; DDL autorizado con backup en local/staging/producción.

### 2026-12-24 - Cierre de deuda Fase 1: correcciones tras la 1.ª validación externa independiente

- La 1.ª pasada del validador externo independiente emitió **NO APTO** con 0 bloqueantes, 2 altos, 2 medios y 4 bajos; todos corregidos:
  - **Alto — stock al editar recientes offline:** `DatosEspecificosOfflineDto`/`OfflineRecentService` transportan `idProductoStock`/`cantidadProductoStock`/`idDepositoStock` en Siembra/Pulverización/Fertilización; `offline-core.js`/`offline.js`/vista offline los preservan en hidden inputs y en el payload de `EditarLabor`/`CrearLabor` (nueva alta no los hereda); tests JS y `OfflineStockIntegrationTests` (editar reciente con consumo no genera movimientos nuevos ni cambia saldo).
  - **Alto — atomicidad de importación:** `CompensarFilaAsync` devuelve `Task<bool>`; si falla la compensación de un alta de lote se aborta la importación; las excepciones inesperadas dentro de una fila se compensan y se re-lanzan para que el lock/transacción exterior haga rollback total (el `catch` de `ConfirmarAsync` devuelve `DATABASE_ERROR`); tests unitarios actualizados y test de integración con fallo de geometría+compensación verificando 0 Campos/Lotes/LotesGeometria y reintento exitoso.
  - **Medio — editar `crear` ya sincronizado:** si un item de cola `crear` ya tiene `idEntidad` (create OK, foto fallida), editarlo guarda un item `actualizar` (`EditarLabor`/`Gasto/Update`) con clave nueva, reemplaza el `crear` y mueve conserva el adjunto; tests JS de labor y gasto.
  - **Medio — adjuntos huérfanos:** `ActividadService.EliminarActividadAsync` y `GastoService.DeleteAsync` borran los `AdjuntoOperacion` de la operación en la misma transacción; `AdjuntoOperacionService.DescargarAsync`/`ObtenerPorOperacionAsync` validan que la operación siga existiendo en la licencia (huérfano → 404/null); tests unitarios/integración de borrado, aislamiento y huérfano.
  - **Bajos:** `AdjuntoController.Subir` con `[RequestSizeLimit]`/`[RequestFormLimits]` (2 MB) y límite configurable acotado a 1 MB; `AdjuntoOperacionService` valida dimensiones JPEG por marcadores SOF (`Adjuntos:MaxDimensionLado` default 1280, rechaza >1280/sin SOF); `PlanLicenciaLock` con timeout configurable `PlanLicencia:LockTimeoutMs` (clamp 5000–10000, default 5000) leído en `ServiceExtensions`/`Program.cs`; documentación de cobertura corregida para distinguir lógica nueva cubierta al 100% de ramas defensivas/legadas y llaves de cierre del compilador.
- **Verificación final (1.ª corrección):** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas completas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas, incluye cobertura); `npm run test:js` → **642/642**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura `TestResults/coverage-final5` (global unitaria **82,92% líneas / 71,28% ramas**) y `TestResults/coverage-integration5`; cobertura focalizada verificada en la lógica nueva/modificada (100% en la mayoría de servicios/controllers nuevos; ramas relacionales/transaccionales cubiertas por integración; ramas no cubiertas documentadas: lote sin superficie en `CampaniaService`, defensiva `tipo != origen` en `CopiarPropiedadesEditables`, ramas preexistentes de `SateliteController`/`ActividadController` y llaves de cierre del compilador). Sin DDL sobre bases existentes y sin commit.
- **Archivos tocados (resumen de correcciones):** `OfflineDatosDto.cs`, `OfflineRecentService.cs`, `ImportacionService.cs`, `ActividadService.cs`, `GastoService.cs`, `AdjuntoOperacionService.cs`, `PlanLicenciaLock.cs`, `AdjuntoOperacion.cs`, `AdjuntoController.cs`, `ServiceExtensions.cs`, `Program.cs`, `appsettings.example.json`; `offline-core.js`, `offline.js`, `Views/Offline/Index.cshtml`; tests .NET (`OfflineRecentServiceTests`, `ImportacionServiceTests`, `ImportacionAtomicidadTests`, `AdjuntoOperacionServiceTests`, `AdjuntoControllerTests`, `ActividadEliminarServiceTests`, `GastoServiceTests`, `PlanLicenciaLockTests`, integración `ImportacionIntegrationTests`, `AdjuntoOperacionIntegrationTests`, `OfflineStockIntegrationTests`, `GastoEliminarIntegrationTests`, `ActividadEliminarIntegrationTests`) y JS (`offline-core.test.cjs`, `offline-view.test.cjs`, `offline-v2.test.cjs`); documentación.
- **Pendiente:** 2.ª pasada del validador externo independiente; prueba manual en celular real; DDL autorizado con backup en local/staging/producción.

### 2026-12-24 - Cierre de deuda técnica de Fase 1 (locks SQL, importación, reportes, planes, offline/foto)

- **Ola 1 — Concurrencia, locks SQL y atomicidad:** `PlanLicenciaLock` evolucionó a `sp_getapplock` transaccional (`Exclusive`/`Transaction`) con fallback a semáforo por proceso para InMemory/no relacional, timeout controlado (`CONCURRENCY_ERROR`) y reutilización de transacción ambiente/estrategia de reintentos; se aplicó en Campo/Lote/Usuario/Campaña. `CampaniaService.ActualizarConLotesAsync` valida referencias/cupo y actualiza campaña+lotes en una única transacción+lock (rollback total si falla); `CampaniaController.Update` sólo orquesta. `ImportacionService` confirma con lock SQL `importacion:{licencia}:{campania}` y transacción que abarca preparar+confirmar, conservando filas válidas/omitidas/error y revirtiendo todo ante excepción/cancelación; se mantienen `ConfirmacionesActivas`/`ReferenciasConfirmacion` sobre el fallback local para tests.
- **Ola 2 — Calidad de importación, reportes y planes:** preview de importación proyecta uso vs. límites del plan (`excedeLimites`, `advertenciaPlan`, `planCodigo`, `usoProyectado` de campos/lotes/hectáreas) sin persistir ni bloquear, con banner/aviso en la UI y advertencia en la confirmación; parser XLSX robusto (primera hoja visible, `styles.xml`/fechas seriales/`date1904`, fórmulas con `<v>` cacheado, error de fila si falta caché, booleanos/errores, límites/XML seguro) y KML/GeoJSON con multipolígonos/huecos (`MultiGeometry`/`MultiPolygon`/anillos múltiples), área neta, centro/bounds de exteriores, GeoJSON canónico y `CoordenadasCampoJson` compatible; comparativa entre campos calcula ingreso estimado y margen bruto ARS/USD con `PrecioGrano` configurado y expone `margenDisponible`/`mensajeMargen` (UI y exportación actualizadas); `PlanLicencia.PermiteSatelite`/`PermiteIA` con seed Gratuito 0/0 y Premium/Asesor 1/1, edición/auditoría/info, `PlanCapacidades` con fallback legacy y fail-closed, UI de planes con badges y rótulo “IA (reservado Fase 2)”, y bloqueo `403 PLAN_LIMIT` en endpoints satelitales (cookie y API key) sin bloquear `/satelite/health`.
- **Ola 3 — PWA offline edición/eliminación y foto opcional:** cola offline v2 con `crear`/`actualizar`/`eliminar` (migración v1→v2), edición/eliminación de pendientes locales y recientes (últimos 7 días/máx. 50 por tipo de `/Offline/Datos`, filtrados por licencia/campaña activas), reintentos ordenados, delete 404 idempotente, manejo de 401/403/419/red y limpieza por identidad/logout; nueva entidad tenant estricta `AdjuntoOperacion` (`VARBINARY(MAX)`, JPEG ≤300 KB/1280 px lado mayor, 1 foto por operación, validación de firma/tipo/tamaño en servidor, grants/RLS/índices), endpoints autenticados `/Adjunto/Subir`, `/Adjunto/Descargar/{id}`, `/Adjunto/ObtenerPorOperacion` y `/Adjunto/Eliminar` con CSRF; foto opcional comprimida en canvas, guardada en IndexedDB (fallback localStorage), subida por XHR/FormData tras crear/actualizar sin duplicar la operación si falla, visor mínimo en listados de labores/gastos; idempotencia de edición/eliminación en Actividad/Gasto con `IdResultado` en duplicados para asociar la foto.
- **SQL y documentación:** `base_datos.sql`, `migracion_2026_12.sql`, `rls_multitenancy.sql` e `IX_indices.sql` actualizados de forma idempotente (flags de plan + backfill sin sobrescribir personalizaciones; tabla `AdjuntoOperacion`, grants DML, filtro y bloqueos RLS, índices); no se ejecutó DDL sobre bases existentes/staging/producción. Se actualizaron `plans/plan-cierre-deuda-fase-1-2026-12-24.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `docs/producto/hoja-de-ruta.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `plans/plan-fase-1-2026-12-23.md` y `version.md`.
- **Archivos tocados (resumen):** `AgroForm.Model/{PlanLicencia,OperacionIdempotente,AdjuntoOperacion}.cs`; `AgroForm.Data/DBContext/AppDbContext.cs`; `AgroForm.Business/Contracts/{PlanLicenciaDto,IPlanLicenciaService,ReportesDto,ImportacionDto,OfflineDatosDto,OperacionIdempotenteDto,IActividadService,ICampaniaService,IOperacionIdempotenteService,AdjuntoOperacionDto,IAdjuntoOperacionService,IOfflineRecentService}.cs`; `AgroForm.Business/Services/{PlanLicenciaLock,PlanLicenciaService,PlanCapacidades,SuscripcionMercadoPagoService,ReportService,CampoService,LoteService,UsuarioService,CampaniaService,ImportacionService,ImportacionService.Parser,ActividadService,OperacionIdempotenteService,AdjuntoOperacionService,OfflineRecentService}.cs`; `AgroForm.Web/Controllers/{CampaniaController,SateliteController,ImportacionController,ActividadController,GastoController,OfflineController,AdjuntoController}.cs`; `AgroForm.Web/Models/PlanLicenciaVM.cs`; vistas `Plan/Index`, `Reporte/ComparativaCampos`, `Importacion/Index`, `Offline/Index`, `Actividad/Index`, `Gasto/Index`; JS `planAdmin`, `reporteComparativa`, `importacion-core`, `importacion`, `offline-core`, `offline`, `actividad`, `gasto`; `Script SQL/{base_datos,migracion_2026_12,rls_multitenancy,IX_indices}.sql`; `appsettings.example.json`; tests unitarios/integración/JS nuevos y actualizados.
- **Verificación:** `dotnet build AgroForm.sln --nologo -m:1` → **0 errores / 0 advertencias**; unitarios **3167/3167** en 3 corridas completas consecutivas (ver entradas de correcciones); integración SQL/RLS con base descartable **157/157** (2 corridas); `npm run test:js` → **642/642**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK (5 archivos); `npx playwright test tests/security-static.spec.ts` → **6/6**; cobertura con coverlet (`TestResults/coverage-final5` unitaria y `TestResults/coverage-integration5` integración): cobertura focalizada verificada en la lógica nueva/modificada (100% en la mayoría de servicios/controllers/DTOs; ramas relacionales/transaccionales cubiertas por integración; no cubiertas documentadas: lote sin superficie en `CampaniaService`, defensiva `tipo != origen` en `CopiarPropiedadesEditables`, ramas preexistentes de `SateliteController`/`ActividadController` y llaves de cierre del compilador); cobertura global unitaria **82,92% líneas / 71,28% ramas** (deuda legada preexistente). Sin DDL sobre bases existentes y sin commit.
- **Pendientes:** prueba manual en celular real (checklist PWA offline/instalación/modo avión/foto/sync/limpieza) y aplicación autorizada de `migracion_2026_12.sql`/`rls_multitenancy.sql`/`IX_indices.sql` con backup en base local/staging/producción; credenciales reales MP/ARCA/WhatsApp/OpenAI/maquinaria y deploy siguen fuera de alcance del owner.

### 2026-12-24 - Plan de cierre de deuda técnica de Fase 1

- Se creó `plans/plan-cierre-deuda-fase-1-2026-12-24.md` con el plan detallado para cerrar la deuda técnica pendiente de Fase 0/Fase 1 sin depender de terceros: inventario de 10 ítems, decisiones de diseño (locks SQL `sp_getapplock`, transacciones, importación atómica/idempotente, flags satélite/IA, foto offline en SQL), 4 olas de ejecución con tareas/archivos/tests/criterios, orden y estimación (8–12 días dev), riesgos/mitigaciones y definición de cierre.
- Se referenció el plan desde `plans/plan-fase-1-2026-12-23.md` y `docs/producto/estado-y-brechas-2026-12-24.md`.
- **Archivos tocados:** `plans/plan-cierre-deuda-fase-1-2026-12-24.md` (nuevo), `plans/plan-fase-1-2026-12-23.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `version.md`.
- **Verificación:** cambio documental; no aplica ejecución de tests ni DDL/deploy. Sin commit (pendiente de pedido explícito).

### 2026-12-24 - Documentación: estado del producto, fases y brechas competitivas al 24/12/2026

- Se creó `docs/producto/estado-y-brechas-2026-12-24.md` con la foto consultable para el futuro: dónde estamos tras Fase 0/Fase 1 (commit `4a9c415`, migración local aplicada), tabla de fases 0–5 y detalle Fase 0/1, capacidades cubiertas en Fase 1, matriz competitiva actualizada (RindeCampo vs Surco, Potrerito, Albor, SIMA, AgerCampo, Ñandú, Auravant, FieldView, GeoAgro, Diario de Campo, AgroCore, AgroPAI, etc.), brechas priorizadas (bloqueantes operativos/comerciales, Fase 2, Fase 3, Fase 4–5, no perseguir de frente) y próximos pasos concretos.
- Se enlazó la foto desde `docs/producto/hoja-de-ruta.md`, `docs/producto/analisis-competitivo-y-estrategia.md` (nota de actualización y sección nueva tras la lectura competitiva) y `docs/producto/implementacion-fase-1-2026-12-23.md`.
- **Archivos tocados:** `docs/producto/estado-y-brechas-2026-12-24.md` (nuevo), `docs/producto/hoja-de-ruta.md`, `docs/producto/analisis-competitivo-y-estrategia.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** cambio documental; no aplica ejecución de tests ni DDL/deploy. Sin commit (cambio documental pendiente de pedido explícito).

### 2026-12-23 - Fase 1: migración local aplicada en SQL Server Express y cierre documental

- **Backup previo:** `C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\AgroForm_pre_fase1_20261223.bak` (base `AgroForm` en `.\SQLEXPRESS`, autenticación integrada, `COPY_ONLY`, ~9,4 MB).
- **Scripts ejecutados en orden (con `sqlcmd -I -b -f 65001`):** `Script SQL/migracion_2026_12.sql`, `Script SQL/fks_compuestas.sql`, `Script SQL/IX_indices.sql`, `Script SQL/sp_labores.sql` y `Script SQL/rls_multitenancy.sql` (copia temporal con claves dummy solo para validar el batch; los logins `agroform_app`/`agroform_system` ya existían y no se rotaron; la copia temporal se eliminó). No se ejecutó `base_datos.sql` (hace `DROP DATABASE`).
- **Resultado:** EXIT=0 en todos los scripts; la base quedó con 55 tablas, incluidas las 15 tablas nuevas de Fase 1 (`PlanesLicencia`, `SuscripcionesMercadoPago`, `PagosSuscripcion`, `EventosWebhookMercadoPago`, `Depositos`, `Productos`, `StockProductoDeposito`, `MovimientosStock`, `ComprasProducto`, `CompraProductoDetalle`, `PreciosMercadoGrano`, `VentasGrano`, `EnlacesPortalPublico`, `NotasLicencia`, `AuditoriaAdmin`) más `ApiKeysLicencia`, `MarcasAsesor`, `ReportesCompartidos` y `OperacionesIdempotentes` que faltaban en la copia local. Seed de planes: Gratuito ARS 0 (1 campo/200 ha/10 lotes/1 usuario/1 campaña/1 PDF), Premium ARS 29.900 (30 días de prueba) y Asesor/Empresa ARS 59.900 (30 días). `TenantPolicy` con 44 predicados (41 strict + 3 optional, 176 entradas con BLOCK); grants de `agroform_app_role`/`agroform_system_role` sobre tablas nuevas; FKs compuestas (`FK_MovimientosStock_ComprasProducto`, `FK_MovimientosStock_CompraProductoDetalle`), índice filtrado `UX_Depositos_IdLicencia_Predeterminado` y demás índices OK. Datos previos conservados (`Licencias=1`, `Usuarios=0`, `Campos=0`, `Campanias=0`).
- **Nota operativa:** el primer intento de `migracion_2026_12.sql` falló en el índice filtrado `UX_Depositos_IdLicencia_Predeterminado` por `QUOTED_IDENTIFIER` OFF de `sqlcmd`; se re-ejecutó con `-I` (script idempotente) y completó sin errores. Para staging/producción usar siempre `sqlcmd -I` (o SSMS con `QUOTED_IDENTIFIER ON`).
- **Archivos tocados:** solo documentación (`version.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`); la base local no se versiona.
- **Pendientes:** UAT local/staging y pendientes owner/operación (credenciales MP, confirmación PDF/marca Gratuito, migración SQL en staging/producción con backup/autorización, secretos Fase 0).

### 2026-12-23 - Fase 1: correcciones de la quinta validación externa independiente

- La quinta pasada del validador externo (contexto nuevo, solo lectura) confirmó las correcciones de la 4.ª pasada, las suites de integración/JS/seguridad y la cobertura, y emitió **NO APTO** únicamente por una carrera no determinista de la suite unitaria: varias clases llamaban a `MapsterConfig.Configure()` en constructores/tests (y `PrecioGranoControllerTests` registraba `NewConfig()` global en su constructor estático) mientras otras clases de xUnit mapeaban en paralelo con `TypeAdapterConfig.GlobalSettings`, provocando fallos intermitentes en `PrecioGranoControllerTests`/`VentaGranoControllerTests`.
- **Corrección (solo tests, sin cambios de producción):** se agregó `AgroForm.Tests/TestMapsterSetup.cs` con un `[ModuleInitializer]` que llama a `MapsterConfig.Configure()` una sola vez al cargar el ensamblado de tests; se eliminaron las llamadas repetidas a `MapsterConfig.Configure()` de `VentaGranoControllerTests`, `GastoControllerTests`, `PrecioGranoControllerTests`, `MapsterConfigTests`, `ControllerMassAssignmentTests`, `NestedMassAssignmentTests` y `MassAssignmentAndAuditTests`, y el `NewConfig()` global del constructor estático de `PrecioGranoControllerTests`.
- **Archivos tocados:** `AgroForm.Tests/TestMapsterSetup.cs` (nuevo); `AgroForm.Tests/Services/{VentaGranoControllerTests,GastoControllerTests,PrecioGranoControllerTests,MapsterConfigTests}.cs`; `AgroForm.Tests/Security/{ControllerMassAssignmentTests,NestedMassAssignmentTests,MassAssignmentAndAuditTests}.cs`; `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** build **0 errores**; suite unitaria **2859/2859** estable en 4 corridas completas consecutivas y 15 corridas filtradas de estrés sobre las clases que tocan Mapster (0 fallos; el validador externo repitió 5 corridas completas y 10 filtradas de estrés, todas verdes); cobertura global **81,6% líneas / 69,3% ramas** con reporte `TestResults/coverage-final13` (100% en `SuscripcionMercadoPagoService`, `SuscripcionVigenciaService`, `PortalPublicoService`, `MercadoPagoSuscripcionClient`, `PlanLicenciaService`, `SuperAdminPanelService`, `StartupPolicy` y `UpdateAsync` de `LicenciaService`); integración SQL/RLS **120/120**; JS **554/554**; typecheck OK; `build:landing`/`--check` OK; `security-static` **6/6**. Sin DDL sobre bases existentes; documentación de cierre y commit de Fase 1 incluidos.
- **Validación externa final (sexta pasada):** **APTO PARA CERRAR** sin hallazgos bloqueantes, altos ni medios (único bajo cosmético de orden documental corregido). Pendientes exclusivos del owner/operación.

### 2026-12-23 - Fase 1: correcciones de la cuarta validación externa independiente

- La cuarta pasada del validador externo (contexto nuevo, solo lectura) confirmó las suites, la documentación/cobertura y las correcciones de la 3.ª pasada, y emitió **NO APTO** con 1 medio y 2 bajos; todos fueron corregidos:
  - **Medio - pagos aprobados distintos fuera de orden retrocedían el período:** `AplicarPagoAsync` aplica el período de forma monotónica: un pago aprobado con `periodoHasta` anterior o igual al `FechaFinPeriodo` vigente (aunque sea un `MpPaymentId` distinto, p. ej. webhook viejo que llega después del nuevo) se registra en `PagosSuscripcion` pero no retrocede `FechaFinPeriodo`/`FechaProximoPago`, no reactiva una licencia suspendida, no cambia el plan y no limpia una gracia posterior. Test `PagosAprobadosDistintosEnOrdenInverso_NoRetrocedePeriodoNiReactiva` (pago nuevo, luego viejo, y un tercer pago aún más viejo con licencia suspendida y gracia).
  - **Bajo - otra suscripción considerada vigente sólo por estado:** `SuscripcionVigenciaService.ClasificarAcceso` pasó a ser `internal static` con `graciaDias` y se reutiliza en `OtraSuscripcionPuedeOtorgarAccesoAsync` de `SuscripcionMercadoPagoService`, evaluando período efectivo/gracia en lugar de mirar sólo `authorized`/`paused`; teoría ampliada con `authorized`/`paused` futuras, dentro de gracia y vencidas, y estado desconocido.
  - **Bajo - test de expirada sin período con escenario viejo:** renombrado a `EvaluarAsync_ExpiradaSinFechaFinPeriodoNoObtienePeriodoFuturoYSuspende`, siembra `FechaInicio` reciente y verifica que se suspende y que `FechaFinPeriodo` queda en `ahora` (no se otorga un período futuro).
- **Archivos tocados (resumen):** `AgroForm.Business/Services/{SuscripcionVigenciaService,SuscripcionMercadoPagoService}.cs`; tests en `AgroForm.Tests/Services/{SuscripcionVigenciaServiceTests,SuscripcionMercadoPagoPeriodoRespaldoTests}.cs`; `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** build **0 errores**; unitarios **2859/2859**; integración SQL/RLS **120/120**; JS **554/554**; typecheck OK; `build:landing`/`--check` OK; `security-static` **6/6**; cobertura global unitaria **81,6% líneas / 69,3% ramas** (deuda legada documentada); 100% líneas/ramas en `SuscripcionMercadoPagoService`, `SuscripcionVigenciaService`, `PortalPublicoService`, `MercadoPagoSuscripcionClient`, `PlanLicenciaService`, `SuperAdminPanelService`, `StartupPolicy`, `UpdateAsync` de `LicenciaService` y controllers nuevos; job de vigencia 95,9% líneas/100% ramas (sólo llaves de cierre del compilador). Reporte `TestResults/coverage-final12`. Sin DDL sobre bases existentes y sin commit.
- **Pendiente:** quinta pasada del agente externo independiente para veredicto final y pendientes owner/operación.

### 2026-12-23 - Fase 1: correcciones de la tercera validación externa independiente

- La tercera pasada del validador externo (contexto nuevo, solo lectura) confirmó las suites y las correcciones previas, y emitió **NO APTO** con 1 alto, 2 medios y 2 bajos; todos fueron corregidos:
  - **Alto - una suscripción `pending` más nueva opacaba una cancelada/expirada anterior:** `SuscripcionVigenciaService` ahora evalúa todas las suscripciones relevantes de la licencia (no sólo la de mayor Id); las `pending` no otorgan ni quitan acceso y sólo se suspende si ninguna suscripción vigente (período pagado o gracia) otorga acceso. Tests: cancelada vencida + pending nueva suspende; cancelada vigente + pending mantiene acceso hasta el fin pagado; cancelada nunca pagada más nueva no opaca una pagada anterior; authorized vigente no se suspende por una cancelada vieja.
  - **Medio - cancelar/expirar una `pending` nunca pagada otorgaba un período completo sin pago:** el respaldo `FechaFinPeriodo = FechaProximoPago ?? FechaInicio + frecuencia` sólo se aplica con evidencia de período autorizado/pagado (`authorized`/`paused`, período previo o pago aprobado); una `pending` cancelada/expirada sin pago queda sin período y suspende la licencia salvo Plan Gratuito, prueba vigente u otra suscripción que otorgue acceso. `AplicarEstadoLicencia` pasó a async y consulta las demás suscripciones de la licencia; tests de `pending→cancelled`/`pending→expired`, teoría de otra suscripción (authorized/paused/cancelled/expired/pending), Plan Gratuito y prueba.
  - **Medio - conciliación manual por `MpPaymentId` usaba el endpoint incorrecto:** `ReconciliarAsync` resuelve primero el pago por `/v1/payments/{payment.id}` (el `MpPaymentId` persistido es el `payment.id` anidado), con fallback a `/authorized_payments/{id}` sólo ante HTTP 404 (por si se ingresa el id raíz del cargo autorizado); si el request sólo trae el pago, resuelve la suscripción desde `PagoSuscripcion` local o desde el `preapproval_id`/`external_reference` del pago. Tests con IDs reales distintos (raíz 555 / payment.id 987654321), resolución local, fallback y error no-404 sin fallback.
  - **Bajo - reintento de pago rechazado recalculaba la gracia:** `AplicarPagoAsync` sólo recalcula `GraciaHasta` y notifica cuando el pago es nuevo o cambia de estado; un evento con distinto `EventKey` para el mismo pago rechazado no extiende la gracia ni pisa una gracia limpiada por un pago aprobado posterior. En la misma línea, un reintento de pago ya aprobado tampoco retrocede `FechaFinPeriodo`, reactiva una licencia suspendida ni vuelve a limpiar la gracia; tests de ambos casos.
  - **Bajo - documentación/cobertura:** estado actualizado a tercera pasada, tests de las ramas `catch` de `LicenciaService.UpdateAsync` y del caso sin `UserName` (100% en `UpdateAsync`), reporte final `TestResults/coverage-final11` y afirmaciones de cobertura actualizadas.
- **Archivos tocados (resumen):** `AgroForm.Business/Services/{SuscripcionVigenciaService,SuscripcionMercadoPagoService}.cs`; tests en `AgroForm.Tests/Services/{SuscripcionVigenciaServiceTests,SuscripcionMercadoPagoPeriodoRespaldoTests,SuscripcionMercadoPagoServiceTests,LicenciaServiceTests}.cs`; `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** build **0 errores**; unitarios **2851/2851**; integración SQL/RLS **120/120**; JS **554/554**; typecheck OK; `build:landing`/`--check` OK; `security-static` **6/6**; cobertura global unitaria **81,6% líneas / 69,3% ramas** (deuda legada documentada); 100% líneas/ramas en `SuscripcionMercadoPagoService`, `SuscripcionVigenciaService`, `PortalPublicoService`, `MercadoPagoSuscripcionClient`, `PlanLicenciaService`, `SuperAdminPanelService`, `StartupPolicy`, `UpdateAsync` de `LicenciaService` y controllers nuevos; job de vigencia 95,9% líneas/100% ramas (sólo llaves de cierre del compilador). Sin DDL sobre bases existentes y sin commit.
- **Pendiente:** cuarta pasada del agente externo independiente para veredicto final y pendientes owner/operación.

### 2026-12-23 - Fase 1: correcciones de la segunda validación externa independiente

- La segunda pasada del validador externo (contexto nuevo, solo lectura) emitió **NO APTO** con 1 alto, 4 medios y 2 bajos; todos fueron corregidos:
  - **Alto - pago autorizado real de Mercado Pago:** `MercadoPagoSuscripcionClient.ParsearPagoAutorizado` ahora prioriza `payment.status`/`payment.status_detail` (respuesta real `status: processed` + `payment.status: approved/rejected`), normaliza `scheduled`/`recycling`/`processed` sin pago a `pending` y `cancelled`/`canceled` a `cancelled`; tests del cliente con la forma real de MP y tests de flujo webhook→cliente real para aprobado y rechazado (sin aviso pendiente en aprobado, con gracia/aviso en rechazado).
  - **Medio - consola de planes sin licencia:** `StartupPolicy.EsRutaAdminPermitida` incluye las rutas de consola `/Plan/{Index,GetAll,GetById,Create,Update,Deactivate,CambiarPlan}` sin abrir `/Plan/MiPlan`; tests de allowlist.
  - **Medio - consumos fantasma en portal de campaña:** `PortalPublicoService` exige `IdLabor != null && IdTipoActividad != null` para consumos en ambos portales; se excluyen ajustes manuales y reversiones de compras desvinculadas; tests actualizados con ambos casos.
  - **Medio - suscripciones sin `FechaFinPeriodo`:** al procesar preapproval se completa con `FechaProximoPago` o `FechaInicio + FrecuenciaMeses`; el ciclo de vida usa esa fecha de respaldo (o `ahora` si no hay fechas), renueva gracia si quedó antes del fin de período y suspende canceladas/expiradas vencidas; pago rechazado temprano calcula la gracia desde el fin del período pagado; tests de respaldo y gracia.
  - **Medio - doble suscripción/plan flapping:** `CrearCheckoutAsync` bloquea un nuevo checkout mientras exista suscripción `authorized`, `pending` o `paused` (cualquier plan); `miPlan.js` oculta nuevas suscripciones mientras hay una en curso, permite cancelar pendientes y permite resuscribir el plan actual si está cancelado/vencido; tests de service y JS.
  - **Bajo - selector de plan al editar licencia:** `LicenciaService.UpdateAsync` valida el plan activo, aplica `IdPlan`/`EsPlanGratuito`/`DiasPrueba` y registra `AuditoriaAdmin` al cambiar el plan desde la edición; test.
  - **Bajo - cobertura/documentación:** tests de `SuscripcionVigenciaBackgroundService` (intervalo, cancelación, error, configuración inválida/clamp), reporte final `TestResults/coverage-final7` citado en la documentación, y actualización de las afirmaciones de cobertura (job 95,9% líneas/100% ramas; `SuscripcionVigenciaService` 100%; `SuscripcionMercadoPagoService` 100% líneas/ramas; ramas relacionales de stock cubiertas por integración).
- **Archivos tocados (resumen):** `AgroForm.Business/Externos/MercadoPago/MercadoPagoSuscripcionClient.cs`; `AgroForm.Business/Services/{SuscripcionMercadoPagoService,SuscripcionVigenciaService,PortalPublicoService,LicenciaService}.cs`; `AgroForm.Web/Utilities/{StartupPolicy,SuscripcionVigenciaBackgroundService}.cs`; `AgroForm.Web/wwwroot/js/views/miPlan.js`; tests en `AgroForm.Tests/Services/{MercadoPagoSuscripcionClientTests,SuscripcionMercadoPagoClienteFlujoRealTests,SuscripcionMercadoPagoPeriodoRespaldoTests,SuscripcionMercadoPagoTrialTests,SuscripcionVigenciaServiceTests,SuscripcionVigenciaBackgroundServiceTests,SuscripcionMercadoPagoServiceTests,PortalPublicoServiceTests,LicenciaServiceTests}.cs`, `AgroForm.Tests/Security/MailsEnviadosRouteTests.cs`, `AgroForm.Tests.E2E/js-tests/miPlan.test.cjs`; `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** build **0 errores**; unitarios **2819/2819**; integración SQL/RLS **120/120**; JS **554/554**; typecheck OK; `build:landing`/`--check` OK; `security-static` **6/6**; cobertura global unitaria **81,6% líneas / 69,0% ramas** (deuda legada documentada), foco 100% en servicios/controllers nuevos (salvo ramas relacionales de stock cubiertas por integración y cierre no ejecutable de `DepositoService`). Sin DDL sobre bases existentes y sin commit.
- **Pendiente:** tercera pasada del agente externo independiente para veredicto final y pendientes owner/operación.

### 2026-12-23 - Fase 1: correcciones tras validación externa independiente

- La validación externa (contexto nuevo, solo lectura) emitió **NO APTO** y reportó 1 bloqueante, 3 altos, 7 medios y 6 bajos; todos fueron corregidos:
  - **Bloqueante - transacción anidada en labores offline:** `ActividadService`, `CompraProductoService` y `StockService` reutilizan `CurrentTransaction` y solo abren/confirman/descartan la propia; test de integración SQL de labor offline idempotente con consumo y reintento.
  - **Alto - ciclo de vida de suscripciones en el tiempo:** nuevo `SuscripcionVigenciaService` (gracia/mora/vencida según `FechaFinPeriodo`/`GraciaHasta`, auditoría `AuditoriaAdmin`, notificación in-app `TipoNotificacion.Suscripcion` y email `TipoEmail.AvisoSuscripcion`), job `SuscripcionVigenciaBackgroundService` (`MercadoPago:VigenciaCheckMinutos`), evaluación perezosa en `ValidarSesionAsync`/login, avisos por pago rechazado/pendiente y banner in-app en Home con `MarcarLeidaSuscripcion`.
  - **Alto - UI de consumo de stock:** modal de Actividad Rápida (Siembra/Fertilizado/Pulverización) con producto/depósito/cantidad, stock actual, advertencia de stock negativo sin bloquear y preservación del consumo al editar; tests JS nuevos.
  - **Alto - concurrencia de stock:** lectura bloqueante `UPDLOCK, HOLDLOCK` sobre el índice único, reutilización de transacción, bloqueo ordenado en transferencias, reintento de colisión al crear depósito predeterminado; tests de integración concurrentes (ajustes, transferencias cruzadas, depósito).
  - **Medios:** Reporte Integral renderiza ingresos/margen/rentabilidad reales; portal de campo excluye gastos generales de campaña (`GastosDisponibles=false`), carga consumos por labores del campo y calcula consumos netos (Consumo+Ajuste+Devolución, sin devoluciones de compra); landing/`llms`/`ia` alineados al estado real con 31 páginas (nuevos perfiles, comparativa vs software genérico, guías) y generador `scripts/generate-landing-pricing.cjs` (`npm run build:landing`, `--check`, test de idempotencia); `forzar` de `PrecioMercadoController` solo Administrador/SuperAdmin; `PlanCapacidades` centraliza marca del asesor y `DiasPrueba` se aplica en altas/cambios de plan; cobertura remedida y documentada con honestidad (ver detalle).
  - **Bajos:** eliminación de compra bloqueada en campaña finalizada/cancelada; FKs de `MovimientosStock` a compra/detalle y FK compuesta de `CompraProductoDetalle` (con desvinculación previa al borrar); `NotificationUrl` eliminada de la plantilla y documentada la configuración del webhook en el panel de MP; auditoría de planes y conciliación; ventas sin lote excluidas del reporte por campo para evitar doble conteo; onboarding actualizado a `/Plan/MiPlan`; fallback de marca fail-closed.
- **Archivos tocados (resumen):** `AgroForm.Business/Services/{ActividadService,CompraProductoService,StockService,DepositoService,SuscripcionMercadoPagoService,SuscripcionVigenciaService,PlanLicenciaService,PlanCapacidades,UtilidadService,ReportService,ReporteCompartidoService,PortalPublicoService,MarcaAsesorService,CierreCampaniaService,NotificacionService,LicenciaService}.cs`; `AgroForm.Business/Contracts/{ISuscripcionVigenciaService,INotificacionService,IEmailService,NotificacionDto}.cs`; `AgroForm.Business/Utilities/EmailService.cs`; `AgroForm.Model/{EnumClass,Auditoria/EmailEnviado}.cs`; `AgroForm.Web/{Program.cs,Controllers/{AccessController,HomeController,NotificacionController,PrecioMercadoController,PlanController},Utilities/SuscripcionVigenciaBackgroundService.cs,Views/{Home/_AvisoSuscripcion.cshtml,Home/Index.cshtml,Home/_Onboarding.cshtml,Portal/*,Reporte/*},wwwroot/**}`; `Script SQL/{base_datos,migracion_2026_12,fks_compuestas}.sql`; `AgroForm.Tests/**`, `AgroForm.Tests.Integration/**`, `AgroForm.Tests.E2E/**`; `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** build **0 errores**; unitarios **2819/2819**; integración SQL/RLS **120/120**; JS **554/554**; typecheck OK; `npm run build:landing`/`--check` OK; `security-static` **6/6**; cobertura unitaria focalizada con 100% líneas/ramas en los servicios/controllers nuevos, `DepositoService` 99,2% líneas/100% ramas y ramas relacionales de `StockService`/`CompraProductoService` cubiertas por integración; cobertura global 81,4% líneas / 68,8% ramas con deuda legada documentada. Sin DDL sobre bases existentes y sin commit.
- **Pendiente:** segunda pasada del agente externo independiente para veredicto final y pendientes owner/operación ya listados.

### 2026-12-23 - Fase 1 (MVP vendible): planes/MP Suscripciones, stock, granos/granos.ar, portal, SuperAdmin y landing SEO/GEO

- **Ola 1 — Planes y Mercado Pago Suscripciones:** catálogo global `PlanLicencia` configurable (seed Gratuito ARS 0, Premium ARS 29.900/mes, Asesor/Empresa ARS 59.900/mes, prueba 30 días), límites del Gratuito (1 campo, 200 ha, 10 lotes, 1 usuario, 1 campaña; PDF/marca parametrizados), enforcement en Campo/Lote/Usuario/Campaña/importación/cierre, UI `/Plan/Index` + `/Plan/MiPlan` + selector en licencias; cliente `preapproval`/`preapproval_plan`, webhook HMAC con idempotencia/estados/gracia/conciliación, `SuscripcionController`/`MercadoPagoWebhookController`, configuración sandbox sin secretos.
- **Ola 2 — Stock:** depósitos/productos/stock por depósito/movimientos/compras con stock negativo permitido, compras como gasto de campaña sin doble conteo, consumo y reversión desde Siembra/Pulverización/Fertilización, endpoints y pantallas `/Deposito`, `/Producto`, `/CompraProducto`, `/MovimientoStock`, SQL/RLS/FKs/índices y tests unitarios/integración/JS.
- **Ola 3 — Granos:** `VentaGrano` con ingresos reales/margen real integrados en cierre/PDF/Reporte Integral/portal; cliente `GranosArClient` backend con pizarra/histórico/dólar/FAS, caché SQL/memoria con TTL, fallback desactualizado, atribución visible y actualización manual; pantallas `/VentaGrano/Index` y `/PrecioMercado/Index`; SQL/RLS y tests.
- **Ola 4 — Portal y SuperAdmin:** portal público solo lectura con token 256 bits hasheado SHA-256, expiración/revocación, `noindex/no-store/no-referrer`, rate limit y 404 genérico (`/Portal/Ver/{token}`, `/Portal/Descargar/{token}`, gestión `/Portal/Index`); panel SuperAdmin ampliado (`/SuperAdminPanel/Index`) con KPIs, clientes, altas/activación, riesgo, métricas/CSV, pagos/conciliación, ficha con notas/auditoría y eventos webhook; `NotaLicencia`, `AuditoriaAdmin`; SQL/RLS y tests.
- **Ola 5 — Landing/SEO/GEO:** home renovada, 18 páginas públicas (precios, funcionalidades, casos, comparativa, recursos/calculadora local, guías, glosario, blog, `/ia/`), `pricing.json`, `llms.txt`/`llms-full.txt`, sitemap/robots, JSON-LD, canonical/OG/Twitter, tests estáticos y calculadora sin red; CSP self-host intacta.
- **Archivos nuevos/tocados (resumen):** `AgroForm.Model/{PlanLicencia,SuscripcionMercadoPago,PagoSuscripcion,EventoWebhookMercadoPago,Deposito,Producto,StockProductoDeposito,MovimientoStock,CompraProducto,StockEnums,VentaGrano,EnlacePortalPublico,NotaLicencia,AuditoriaAdmin}.cs`; `AgroForm.Business/{Contracts,Services,Externos,Utilities}` (planes/MP/stock/granos/portal/SuperAdmin); `AgroForm.Data/DBContext/AppDbContext.cs`; `Script SQL/{base_datos,migracion_2026_12,fks_compuestas,IX_indices,rls_multitenancy}.sql`; `AgroForm.Web/Controllers/*`, `Models/*`, `Views/{Plan,Deposito,Producto,CompraProducto,MovimientoStock,VentaGrano,PrecioMercado,Portal,SuperAdminPanel}/**`, `wwwroot/js/views/*`, `wwwroot/{index.html,llms.txt,llms-full.txt,pricing.json,sitemap.xml,ia/index.html,precios/,funcionalidades/,casos/,comparativas/,recursos/,guias/,glosario/,blog/}`, `AgroForm.Tests/**`, `AgroForm.Tests.Integration/**`, `AgroForm.Tests.E2E/js-tests/**`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `plans/plan-fase-1-2026-12-23.md`, `docs/producto/hoja-de-ruta.md`, `version.md`.
- **Verificación:** `dotnet build AgroForm.sln --nologo` → **0 errores** (warnings preexistentes); unitarios **2729/2729**; integración SQL/RLS **112/112**; JS **528/528**; typecheck OK; `security-static.spec.ts` **6/6**; cobertura 100% líneas/ramas de los archivos nuevos y de `PlanLicenciaService` (brechas preexistentes en código legado no modificado documentadas en `docs/producto/implementacion-fase-1-2026-12-23.md`). No se ejecutó DDL sobre bases existentes ni se hizo commit.
- **Pendientes owner/operación:** credenciales/NotificationUrl HTTPS de Mercado Pago, confirmación final de PDF/marca del Gratuito, migración SQL en staging/producción con backup y autorización, UAT/analítica, y pendientes externos de Fase 0 (dominio/INPI/redes, secretos/key ring, design partners).

### 2026-12-23 - Plan Fase 1: precios placeholder configurables

- Se actualizó `plans/plan-fase-1-2026-12-23.md` con la decisión del owner: los precios de los planes son configurables desde SuperAdmin; seed inicial de ejemplo Gratuito ARS 0, Premium ARS 29.900/mes y Asesor/Empresa ARS 59.900/mes (prueba Premium 30 días configurable). Se quita la confirmación de precios de los pendientes previos.
- **Archivos tocados:** `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Verificación:** cambio documental; no aplica ejecución de tests ni DDL/deploy. Sin commit.

### 2026-12-23 — Plan de Fase 1 (MVP vendible): planes/MP Suscripciones, stock, granos, portal, SuperAdmin y SEO/GEO

- Se creó `plans/plan-fase-1-2026-12-23.md` con el alcance acordado con el owner para la Fase 1, estructurado en 6 olas:
  - **Ola 1:** planes Gratuito/Premium/Asesor-Empresa con límites configurables (Gratuito: 1 campo, 200 ha, 10 lotes, 1 usuario y 1 campaña) + integración completa de **Mercado Pago Suscripciones** (`preapproval`/`preapproval_plan`, webhooks firmados e idempotentes, estados/renovación/conciliación, credenciales por entorno para que el owner las cargue luego), reutilizando patrones de `D:\Repositorios\PointOfSale` sin copiar su arquitectura.
  - **Ola 2:** stock/productos por depósito, compras como gasto de campaña, consumo automático desde labores, movimientos históricos y **stock negativo permitido**.
  - **Ola 3:** ventas e ingresos de granos con margen real + integración a la API pública de **granos.ar** (pizarra/histórico/dólar/FAS/diferencial, caché, atribución y fallback manual).
  - **Ola 4:** portal público de solo lectura con **token/hash** revocable y expirante + mejora integral del panel SuperAdmin tomando como referencia funcional el panel multitenant de PointOfSale (dashboard/KPIs, licencias, altas, riesgo, métricas, pagos online/conciliación, planes, notas/auditoría).
  - **Ola 5:** landing/SEO/GEO adaptando la **estructura** de `D:\Repositorios\IntegralShop` (fuente única de precios, páginas de funcionalidad/caso/comparativas/guías/calculadora/glosario, schema, `llms.txt`/`llms-full.txt`, sitemap/robots, scripts de validación y monitoreo), sin copiar contenido y manteniendo CSP self-host.
  - **Precios configurables:** catálogo editable desde SuperAdmin; seed placeholder inicial Gratuito ARS 0, Premium ARS 29.900/mes, Asesor/Empresa ARS 59.900/mes; prueba Premium 30 días configurable.
  - **Ola 6:** migraciones SQL/RLS idempotentes, seguridad/multi-tenancy, pruebas y cobertura 100%, documentación y release.
- Se relevaron como fuentes: `PointOfSale` (cliente MP, webhook/firma, panel tenants, flujo de cobranza/pagos online), `IntegralShop` (arquitectura SEO/GEO y scripts) y `granos.ar` (API pública y herramientas).
- **Archivos tocados:** `plans/plan-fase-1-2026-12-23.md` (nuevo), `docs/producto/hoja-de-ruta.md`, `version.md`.
- **Verificación:** cambio documental; no aplica ejecución de tests ni DDL/deploy. Sin commit.

### 2026-12-22 - Segunda pasada de validación externa Fase 0: aislamiento offline entre cuentas y residuales

- La 2.ª pasada del agente externo (commit `6134d88`) confirmó las suites y las correcciones de la 1.ª pasada, y detectó un **Alto residual**, un **Medio** y dos **Bajos** (informe actualizado en `docs/producto/validacion-externa-fase-0-2026-12-22.md`).
- **Alto residual corregido (fuga de datos offline entre cuentas al iniciar sesión sin logout y abrir `/Offline/Index` sin conexión/error transitorio):**
  - Nueva cookie no sensible `rindecampo_offline_identity` (`OfflineIdentityCookie`, solo IDs `licencia.usuario.campania`, `HttpOnly=false`, `Secure`, `SameSite=Lax`, 30 días) que el servidor fija en `AccessController.Login`, `OfflineController.Index` (identidad efectiva vía `IUserContext`) y `OfflineController.Datos`; se elimina en `Logout`.
  - `_Layout` expone la identidad efectiva (`data-user-id`, `data-licencia-id`, `data-campania-id`); `layout.js` actualiza la cookie y, si la identidad actual difiere de la almacenada, limpia localStorage/IndexedDB/cachés/SW antes de continuar.
  - `offline.js` compara el bootstrap cacheado contra la cookie de identidad actual: sin identidad actual no usa el caché (fail-closed, conserva la cola); si la identidad es otra limpia cola/bootstrap/identidad/cachés y no muestra datos (incluso ante 5xx); la cola del mismo usuario sigue sobreviviendo al re-login. Se guarda un espejo de identidad en localStorage para la limpieza proactiva de `layout.js`.
- **Medio residual corregido (PWA instalada siempre abría `/Offline/Index` sin volver al panel):** `manifest.json` vuelve a `start_url: "/Home/Index"` manteniendo el fallback offline del Service Worker al shell `/Offline/Index` cacheado; la vista offline agrega enlace **Volver al panel** (`/Home/Index`).
- **Bajos corregidos:** comentarios/documentación sobre limpieza en login actualizados; `CierreCampaniaService.ObtenerMarcaAsesorAsync` filtra explícitamente por `IdLicencia` y falla cerrado si la licencia no existe o es gratuita; `MarcaAsesorService.EsPlanGratuitoAsync` trata licencia inexistente como plan gratuito (fail-closed). Tests de cookie/identidad, re-login de otra cuenta, PWA y servicios.
- **Archivos tocados (resumen):** `AgroForm.Web/Utilities/OfflineIdentityCookie.cs` (nuevo), `AccessController.cs`, `OfflineController.cs`, `Views/Shared/_Layout.cshtml`, `Views/Offline/Index.cshtml`, `wwwroot/js/layout.js`, `wwwroot/js/views/offline.js`, `wwwroot/manifest.json`, `CierreCampaniaService.cs`, `MarcaAsesorService.cs`, tests `AccessControllerLoginTests`, `OfflineControllerTests`, `OfflineIdentityCookieTests` (nuevo), `MarcaAsesorServiceTests`, `CierreCampaniaServiceTests`, JS `offline-view`, `offline-logout`, `offline-sw`; documentación (`version.md`, `plans/plan-fase-0-2026-12.md`, `docs/producto/hoja-de-ruta.md`, `docs/producto/validacion-externa-fase-0-2026-12-22.md`, `docs/producto/implementacion-0.3-pwa-offline-2026-12-22.md`).
- **Verificación:** `dotnet build AgroForm.sln --nologo` → **0 errores** (advertencias preexistentes de nullable/analyzers); unitarios **2162/2162**; integración SQL/RLS **100/100**; JS **435/435**; typecheck y `security-static.spec.ts` **6/6**; cobertura Node **100% líneas/ramas/funciones** en `offline.js` y en el código nuevo de `layout.js`; cobertura C# 100% líneas/ramas de `OfflineIdentityCookie` y de los métodos modificados de `CierreCampaniaService`/`MarcaAsesorService`. No se ejecutó DDL sobre bases existentes ni deploy.
- **Pendientes:** cierre técnico validado por la 3.ª pasada externa (**apto para cerrar**); solo quedan pendientes exclusivamente owner/operación (0.1 externo, 0.2 operación/UAT, 0.8 comercial, 0.9 gate) y deuda técnica documentada.

### 2026-12-22 - Validación externa final de Fase 0: correcciones y cierre técnico

- Un agente externo independiente (solo lectura) validó los cambios de 0.1, 0.3, 0.4, 0.5, 0.6 y 0.7; confirmó suites verdes y detectó 2 altos, 6 medios y varios bajos (informe en `docs/producto/validacion-externa-fase-0-2026-12-22.md`).
- **Altos corregidos:** (1) `Clear-Site-Data` quitado del login (solo logout) para no borrar la cola offline del mismo usuario; (2) `CampaniaController.Update` preserva `EstadosCampania`/`FechaFin` (no se puede desfinalizar/resetear estado) y `campania.js` dejó de enviarlos.
- **Medios corregidos:** lotes nuevos al editar campaña no activa quedan en la campaña editada (`CreateRangeForCampaniaAsync`); margen/rentabilidad con `PrecioGrano` agregados a `ReporteCierreCampania`, PDF de cierre y resumen/PDF compartido (con aviso sin precio/sin cosechas); errores transitorios de sync offline mapeados a 503; PWA instalada abre offline (`start_url=/Offline/Index` + fallback de navegación al shell cacheado; en la 2.ª pasada se ajustó a `/Home/Index` con el mismo fallback y enlace Volver al panel); `MarcaAsesor` bloqueada en plan gratuito e ignorada en PDF/resumen público, lectura solo Admin/SuperAdmin; página `/ia/`, `llms.txt`, landing y sitemap actualizados.
- **Bajos corregidos:** XLSX con límite real de bytes descomprimidos + `MaxCharactersInDocument`; `Cancelada` rechazada en `PrecioGrano`/Importación; `IdCicloCultivo` multi-lote rechazado; labels de margen “Sin precio”/“No calculable” + test JS; `Campo.CoordenadasPoligono` en importación; `PdfService` con `TimeHelper.GetArgentinaTime()`; `/Offline/Datos` sin N+1; fecha offline Argentina con caché; filtro de cola por identidad; `App:PublicBaseUrl` obligatoria para links compartidos; `LandingPageTests` ampliado.
- **Archivos tocados (resumen):** `AccessController.cs`, `CampaniaController.cs`, `ActividadController.cs`, `GastoController.cs`, `OfflineController.cs`, `MarcaAsesorController.cs`, `CicloCultivoService.cs`, `LoteService.cs`, `MarcaAsesorService.cs`, `CampaniaService.cs`, `CierreCampaniaService.cs`, `PdfService.cs`, `ReporteCompartidoService.cs`, `ImportacionService*.cs`, `PrecioGranoService.cs`, `ReporteCierreCampania.cs`, `AppDbContext.cs`, `Script SQL/{base_datos,migracion_2026_12}.sql`, `wwwroot/{index.html,llms.txt,sitemap.xml,manifest.json,sw.js,ia/index.html}`, `wwwroot/js/views/{campania,reporteCampos,offline,offline-sw-core}.js`, `MenuLateral/Default.cshtml`, `_Onboarding.cshtml`, tests unitarios/integración/JS y documentación (`plans/plan-fase-0-2026-12.md`, `docs/producto/{hoja-de-ruta,validacion-externa-fase-0-2026-12-22}.md`, `version.md`).
- **Verificación final:** `dotnet build AgroForm.sln --nologo` → **0 errores** (advertencias preexistentes de nullable/analyzers; build incremental 0 advertencias); unitarios **2144/2144**; integración SQL/RLS **100/100**; JS **422/422**; typecheck y `security-static.spec.ts` 6/6; cobertura 100% del código nuevo/modificado; `LandingPageTests` 3/3. No se ejecutó DDL sobre bases existentes ni deploy.
- **Pendientes:** exclusivamente owner/operación (secretos/historial, staging/UAT, dominio/INPI, entrevistas/design partners, gate 0.9) y deuda técnica documentada en `docs/producto/validacion-externa-fase-0-2026-12-22.md`.

### 2026-12-22 — Cierre técnico de la Fase 0 y preparación de validación externa

- Se completaron y commitearon las olas técnicas de Fase 0: 0.1 (`f711407`), 0.5/0.6 (`3eddb9f`), 0.4 (`7622b7b`), 0.3 (`13f5922`) y 0.7 (`f822555`); 0.2 quedó con código completo (API keys por licencia, grants RLS por tabla, health, CSP/self-host, hardening) en commits concurrentes revisados.
- Se actualizó `plans/plan-fase-0-2026-12.md` (sección 16: cierre técnico, commits, deuda y pendientes exclusivos del owner) y `docs/producto/hoja-de-ruta.md` con el estado global.
- **Verificación técnica final previa a validación externa:** build 0 errores/0 advertencias; unitarios 2071/2071; integración SQL/RLS 99/99; JS 397/397; typecheck y `security-static.spec.ts` 6/6; cobertura 100% del código nuevo/modificado de cada ola.
- **Archivos tocados:** `plans/plan-fase-0-2026-12.md`, `docs/producto/hoja-de-ruta.md`, `version.md`.
- **Siguiente paso:** lanzar agente externo independiente (solo lectura) para validar exclusivamente los cambios de estas olas, el cumplimiento del plan, ausencia de cabos sueltos/bugs y cobertura/validez de tests.

### 2026-12-22 — Fase 0 / Ola 4 (0.7): onboarding guiado y límites del Plan Gratuito

- **Plan Gratuito "Campo Único":** `Licencia.EsPlanGratuito` (default false; registro público true; `[NonUpdatable]` preservado al editar), `PlanLicenciaService`/`PlanLicenciaLock` con límites 1 campo, 200 ha o 10 lotes, 1 usuario, 1 PDF de cierre por campaña; enforcement en `CampoService`, `LoteService`, `UsuarioService`, `CampaniaService` (incluye lotes anidados), `ImportacionService` y `CierreCampaniaService`/`ReporteController`; validaciones de superficies `<= 0`, pertenencia de referencias, limpieza de navegaciones anidadas (`Lote.Campo`/colecciones) y prevalidación de `CampaniaController.Update`; mensajes `PLAN_LIMIT` mostrados en la UI de Campo/Campaña.
- **Onboarding:** `OnboardingService` (9 tablas de labor) + `OnboardingVM` nullable + `HomeController`; tarjeta en Home (`_Onboarding.cshtml` + `onboarding.css`) con 5 pasos, progreso, enlaces, estado completado y bloque del Plan Gratuito con límites/uso y CTA de upgrade; `MaxPdfPorCampania` visible.
- **Revisión (`agroform-reviewer`, 2 pasadas + residuales):** 3 altos + 4 medios + 4 bajos + 1 alto residual (navegación `Lote.Campo`) + 2 bajos corregidos; tests de concurrencia, lotes anidados, superficies negativas, referencias ajenas, `LicenciaService` y las 9 labores.
- **Archivos nuevos:** `AgroForm.Business/Contracts/{IPlanLicenciaService,PlanLicenciaDto,IOnboardingService,OnboardingDto}.cs`; `AgroForm.Business/Services/{PlanLicenciaService,PlanLicenciaLock,OnboardingService}.cs`; `AgroForm.Web/Models/IndexVM/OnboardingVM.cs`; `Views/Home/_Onboarding.cshtml`; `wwwroot/css/onboarding.css`; tests `AgroForm.Tests/Services/{PlanLicenciaServiceTests,PlanLicenciaLockTests,OnboardingServiceTests}.cs`; `AgroForm.Tests.Integration/PlanGratisIntegrationTests.cs`; `AgroForm.Tests.E2E/js-tests/{onboarding-view,plan-limit-ui}.test.cjs`.
- **Archivos modificados:** `Licencia.cs`, `RegistroService.cs`, `CampoService.cs`, `LoteService.cs`, `UsuarioService.cs`, `CampaniaService.cs`, `CierreCampaniaService.cs`, `HomeController.cs`, `CampaniaController.cs`, `HomeIndexVM.cs`, `NestedEntitySanitizer.cs`, `Views/Home/Index.cshtml`, `wwwroot/js/views/{campo,campania}.js`, `Script SQL/{base_datos,migracion_2026_12}.sql`, tests y documentación (`plans/plan-fase-0-2026-12.md`, `docs/producto/{hoja-de-ruta,implementacion-0.7-onboarding-limites-2026-12-22}.md`, `version.md`).
- **Verificación:** `dotnet build AgroForm.sln --nologo` → 0 errores/0 advertencias; unitarios **2071/2071**; integración SQL/RLS **99/99**; JS **397/397**; typecheck y `security-static.spec.ts` 6/6; cobertura coverlet 100% del código nuevo/modificado (517 tests focalizados). No se ejecutó DDL sobre bases existentes ni deploy.

### 2026-12-22 - Correcciones tras validación externa de health/API keys/grants

- **Revisión externa independiente (`agroform-reviewer`)** del commit `b5a4b6e`: sin hallazgos críticos ni altos; 4 medios y 5 bajos corregidos en este commit.
- **Licencias y API keys:** `ApiKeyService.ValidarAsync` rechaza claves de licencias inactivas o con prueba vencida (`LICENCIA_INACTIVA`) y `CrearAsync` no emite claves para esas licencias; `RotarAsync` rechaza claves expiradas (`API_KEY_EXPIRED`); `ListarAsync` marca `Activo=false` para claves expiradas; `NormalizarFechaArgentina` convierte también `DateTimeKind.Local`.
- **Auditoría:** `ApiKeyService` usa `ILogger<ApiKeyService>` (el override de Serilog ahora coincide con la categoría) y registra creación, validación, revocación y rotación sólo con prefijo/IdLicencia; tests capturan los logs y verifican que la clave en claro no aparece.
- **Rate limit:** `ApiKeyPrefixRegistry` registra la huella SHA-256 de la clave completa sólo tras validación/creación exitosa (sin guardar la clave); una request con prefijo público conocido y secreto inválido cae al límite por IP; se quita el prefijo al revocar/rotar/expirada.
- **Satélite:** errores `DATABASE_ERROR`/`API_KEY_UNAVAILABLE` al validar key devuelven `503` (no `401`); `ApiKeyController` mapea `API_KEY_EXPIRED`/`LICENCIA_INACTIVA` a `409`.
- **T2.4:** `Monedas` y `TiposActividad` quedan SELECT-only para `agroform_app_role`; `MonedaService` y `TipoActividadService` abren system scope en escrituras SuperAdmin, con tests unitarios, de cobertura y de integración SQL bajo grants restringidos.
- **Conteo de usos:** en SQL relacional `ValidarAsync` actualiza `UltimoUso`/`CantidadUsos` con `ExecuteUpdateAsync` atómico (fallback InMemory para tests).
- **Docs:** consistencia de T1.2/T2.4/T2.2, query de pendientes, RLS DELETE, API-only y respuestas 503; se documenta que `/ApiKey/*` es API-only (sin vista dedicada); UAT H10 y observabilidad incluyen licencia inactiva y errores 503. Tests de `ApiKeyService` verifican también que revocar/rotar/expirar/licencia inactiva quitan la huella del registry de rate limit.
- **Archivos tocados:** `AgroForm.Business/Services/{ApiKeyService,ApiKeyPrefixRegistry,MonedaService,TipoActividadService}.cs`, `AgroForm.Web/Controllers/{ApiKeyController,SateliteController}.cs`, `AgroForm.Web/Utilities/RateLimitPolicies.cs`, `Script SQL/rls_multitenancy.sql` (cambio ya incluido en `13f5922` por el árbol compartido), tests unitarios/integración nuevos y ampliados (`ApiKeyServiceTests`, `ApiKeyControllerTests`, `SateliteControllerSecurityTests`, `HealthAndApiKeySecurityTests`, `GlobalCatalogSystemScopeTests`, `ApiKeyIntegrationTests`, `LicenciaServiceIntegrationTests`, `GlobalCatalogServiceIntegrationTests`), docs de producción/seguridad y `version.md`.
- **Verificación:** build 0 errores; unitarios **1877/1877**; integración SQL/LocalDB **90/90**; `npm run test:js` **375/375**; `tsc --noEmit` OK; `security-static.spec.ts` **6/6**; `playwright test --list` 19 tests; `npm run test:runtime` **4/4** contra app local en Development. Verificado en worktree limpio del HEAD final (incluye la ola 0.3 ya commiteada); no se ejecutó DDL sobre bases existentes ni se hizo push.

### 2026-12-22 — Fase 0 / Ola 3 (0.3): PWA móvil/offline con sincronización idempotente

- **Captura offline:** nueva página standalone `/Offline/Index` (`Layout=null`, sin datos de usuario/token cacheado) con formularios mobile-first para siembra, pulverización, fertilización, cosecha y gasto; cola persistente IndexedDB con fallback localStorage, mutaciones atómicas multi-pestaña, unidades con nombre/sigla y dosis separadas (`dosisPulverizacion`/`dosisFertilizacion`), GPS opcional (`geolocation=(self)`), fecha Argentina y vínculo de campaña en cada ítem.
- **Sincronización idempotente:** nueva tabla/entidad `OperacionesIdempotentes` con índice único `(IdLicencia, Tipo, ClaveIdempotencia)` y RLS; `OperacionIdempotenteService.EjecutarConIdempotenciaAsync` ejecuta reclamo de clave + creación de labor/gasto en una única transacción EF con `ExecutionStrategy` y rollback completo ante fallo/colisión; `CrearLabor` y `Gasto/Create` aceptan `claveIdempotencia` (vacía/espacios → 400), validan campaña activa no finalizada/cancelada, lote/ciclo en campaña activa y unidades permitidas.
- **Bootstrap/seguridad offline:** `OfflineController` (`/Offline/Index`, `/Offline/Datos`) solo Administrador/SuperAdmin; devuelve lotes/cultivos/catálogos/ciclos, operaciones, unidades con nombre/sigla, `fechaServidor`, `esDolarDefault` y `csrfToken` (solo memoria), con `no-store`/`no-cache`; rechaza campañas finalizadas/canceladas; `AccessController` agrega `Clear-Site-Data: "cache", "storage"` en logout (no en login, para no perder la cola offline del mismo usuario); `layout.js`/SW limpian cola/cachés/IndexedDB al cerrar sesión; Service Worker real (`sw.js` + `offline-sw-core.js`) con precache de estáticos, fallback de navegación a `/Offline/Index` y sin cachear `/Offline/Datos`, POST, JSON ni páginas privadas.
- **Revisión (`agroform-reviewer`, 2 pasadas):** 3 altos (idempotencia no atómica, caché/datos offline entre cuentas, cola sin campaña) + 3 medios (unicidad por tipo, unidades faltantes, persistencia concurrente/cuota) + 3 bajos (fecha Argentina, enlace por rol, fallback/identidad offline, clave solo-espacios, unidades permitidas) corregidos; tests de concurrencia multi-contexto, rollback/reintento, `/Offline/Datos` real SQL/EF/RLS y cobertura 100% del código nuevo/modificado.
- **Archivos nuevos:** `AgroForm.Model/OperacionIdempotente.cs`; `AgroForm.Business/Contracts/{IOperacionIdempotenteService,OperacionIdempotenteDto,OfflineDatosDto}.cs`; `AgroForm.Business/Services/OperacionIdempotenteService.cs`; `AgroForm.Web/Models/OfflineDatosVM.cs`; `AgroForm.Web/Controllers/OfflineController.cs`; `Views/Offline/Index.cshtml`; `wwwroot/css/offline.css`; `wwwroot/js/views/{offline-core,offline-sw-core,offline}.js`; tests unitarios/integración/JS de la ola.
- **Archivos modificados:** `AppDbContext.cs`, `Script SQL/{base_datos,migracion_2026_12,IX_indices,rls_multitenancy}.sql`, `ActividadController.cs`, `GastoController.cs`, `AccessController.cs`, `Models/IndexVM/ActividadRapidaVM.cs`, `Models/GastoVM.cs`, `ServiceTestBase.cs`, tests de controllers/seguridad, `wwwroot/sw.js`, `wwwroot/js/layout.js`, `MenuLateral/Default.cshtml`, `SecurityHeadersPolicy.cs` (+ test), `plans/plan-fase-0-2026-12.md`, `docs/producto/{hoja-de-ruta,implementacion-0.3-pwa-offline-2026-12-22}.md`, `version.md`.
- **Verificación:** build 0 errores; integración SQL/RLS **86/86**; JS **375/375**; typecheck y `security-static.spec.ts` 6/6; cobertura 100% del código nuevo/modificado; suite unitaria backend 1861/1861 reportada por el subagente y corrida conjunta 1867/1868 con 1 fallo ajeno en `SateliteControllerSecurityTests` por cambios concurrentes de API keys (fuera de esta ola). No se ejecutó DDL sobre bases existentes ni deploy.

### 2026-12-22 - Health check, API keys por licencia, grants RLS por tabla y validación T2.2

- **`/health`:** reemplazado `AddDbContextCheck` por `SqlConnectivityHealthCheck` (conexión directa `SELECT 1`, timeout de conexión 3 s, total 5 s, sin reintentos de EF). El primer sondeo anterior tardaba ~11 s por construcción del modelo EF; ahora responde 1,38 s en frío / 173 ms en caliente y 503 en 4,69 s con SQL inaccesible. `runtime-smoke.spec.ts` valida `/health` Healthy en <5 s.
- **T1.2 API keys por licencia:** nueva entidad `ApiKeyLicencia` + tabla `dbo.ApiKeysLicencia` (SQL base/migración, FK, índices únicos, RLS estricta con filtro y blocks); `IApiKeyService`/`ApiKeyService` con generación CSPRNG `agf_<prefijo>_<secreto>`, hash SHA-256, comparación en tiempo constante, expiración/revocación/rotación, último uso/contador, scope de sistema acotado y logs sólo con prefijo; `ApiKeyController` (`/ApiKey/{Listar,Crear,Revocar,Rotar}`) sólo SuperAdmin, CSRF y `Cache-Control: no-store`; `/ApiKey` habilitado en `StartupPolicy`. `SateliteController` resuelve la licencia desde la API key, valida que el lote pertenezca a esa licencia, rechaza `idLicencia` no coincidente y ya no acepta `Automation:ApiKey`; `/satelite/health` tiene rate limit propio (10/min por IP) y el rate limit de satélite particiona por prefijo de key válida conocida. `Automation:ApiKey` queda sólo para `/api/automation/*`.
- **T2.4 grants RLS por tabla:** `rls_multitenancy.sql` revoca el DML amplio de esquema para `agroform_app_role` y otorga permisos explícitos por tabla (DML tenant/propias, SELECT catálogos/configuración, SELECT+INSERT `EmailEnviado`, SELECT `ApiKeysLicencia`, `OperacionesIdempotentes` condicional); `LicenciaService` abre scope de sistema en escrituras SuperAdmin para que `Licencias` sea sólo lectura para la app.
- **T2.2 SuperAdmin:** ejecutado `Script SQL/verificar_superadmin_consistencia.sql` (sólo lectura) contra `AgroForm` local: **0 filas inconsistentes**.
- **Archivos nuevos:** `AgroForm.Model/ApiKeyLicencia.cs`; `AgroForm.Data/DBContext/AppDbContext.ApiKeys.cs`; `AgroForm.Business/Contracts/{ApiKeyLicenciaDto,IApiKeyService}.cs`; `AgroForm.Business/Services/{ApiKeyService,ApiKeyPrefixRegistry}.cs`; `AgroForm.Web/{Models/ApiKeyLicenciaVM.cs,Controllers/ApiKeyController.cs,Utilities/SqlConnectivityHealthCheck.cs}`; tests `AgroForm.Tests/Services/{ApiKeyServiceTests,ApiKeyControllerTests,LicenciaServiceSystemScopeTests}.cs`, `AgroForm.Tests/Security/HealthAndApiKeySecurityTests.cs`, `AgroForm.Tests.Integration/{ApiKeyIntegrationTests,HealthCheckIntegrationTests}.cs`.
- **Archivos modificados:** `AppDbContext.cs` (configuración de `ApiKeysLicencia`, hunk propio separado de cambios concurrentes), `Script SQL/{base_datos,migracion_2026_12,rls_multitenancy}.sql`, `Program.cs`, `SateliteController.cs`, `RateLimitPolicies.cs`, `StartupPolicy.cs`, `LicenciaService.cs`, `AgroForm.Tests/Services/SateliteControllerSecurityTests.cs`, `AgroForm.Tests.Integration/{RegistroMailsIntegrationTests.cs,AgroForm.Tests.Integration.csproj}`, `AgroForm.Tests.E2E/{tests/runtime-smoke.spec.ts,README.md}`, `AGENTS.md`, documentación de producción (`activepieces-copernicus`, `copernicus-integracion`, `observabilidad`, `runbook-despliegue`, `runbook-rotacion-secretos`, `uat-go-live`, `index`), `plans/plan-seguridad-2026-12-21.md`, `docs/seguridad/implementacion-2026-12-22.md` y `version.md`.
- **Verificación:** validación en worktree limpio del commit de esta tarea: build **0 errores**; unitarios **1742/1742**; integración SQL/LocalDB **74/74**; cobertura focalizada sin líneas sin cubrir en `ApiKeyController`, `ApiKeyPrefixRegistry`, `RateLimitPolicies`, `StartupPolicy` y overrides de `LicenciaService`, `ApiKeyService` 303/304 líneas (única línea: reintento defensivo por colisión de prefijo de 64 bits), `SqlConnectivityHealthCheck` sano cubierto por integración y fallos/cancelación por unitarios; `npm run test:js` **248/248**; `npm run typecheck` OK; `security-static.spec.ts` **6/6**; `playwright test --list` 19 tests; `npm run test:runtime` **4/4** contra app local en Development. T2.2 en base local: 0 inconsistencias. Sin DDL sobre bases existentes ni cambios ajenos incluidos.

### 2026-12-22 - Fase 0 / Ola 2 (0.4): cierre de campaña compartible y marca del asesor

- **Compartir cierre:** nuevas entidades `MarcaAsesor` y `ReporteCompartido` con SQL/RLS/migración/índices; token aleatorio 256 bits guardado como SHA-256 hex (índice único), expiración configurable (`ReporteCompartido:ExpiracionDias`, default 30, 1..365), revocación, `X-Robots-Tag: noindex, nofollow`, `Cache-Control: no-store`, rate limit `reportes` y 404 genérico. Página pública de solo lectura (`Views/ReporteCompartido/Ver.cshtml`) + descarga de PDF con marca.
- **Marca del asesor:** por licencia, configurable por Administrador/SuperAdmin (nombre/email/teléfono + logo PNG/JPG/WebP máx. 512 KB validado por magic bytes), aplicada al encabezado del PDF de cierre y al resumen público; fallback seguro si falta logo/marca. Pantalla `/MarcaAsesor/Index`, enlace en menú.
- **UI compartir:** botón Compartir solo en campañas `Finalizada`, modal Bootstrap 5 con vigencia 7/30/90, generar/copiar/abrir link, listar estados/fechas y revocar; JS core UMD testeable. `Program.cs` omite la redirección de tenant para endpoints `[AllowAnonymous]`.
- **Revisión (`agroform-reviewer`):** 0 bloqueantes, 5 observaciones bajas corregidas (sin fallback al `Host` del request, `Listar` solo Administrador, botón solo en Finalizada, endpoints públicos no redirigidos, `ReporteCompartido:ExpiracionDias` en `appsettings.example.json`, tests de rate limit/rol/migración desde esquema previo).
- **Archivos nuevos:** `AgroForm.Model/{MarcaAsesor,ReporteCompartido}.cs`; `AgroForm.Business/Contracts/{IMarcaAsesorService,MarcaAsesorDto,IReporteCompartidoService,ReporteCompartidoDto}.cs`; `AgroForm.Business/Services/{MarcaAsesorService,ReporteCompartidoService}.cs`; `AgroForm.Web/Models/{MarcaAsesorVM,ReporteCompartidoVM}.cs`; controllers `{MarcaAsesor,ReporteCompartido}Controller.cs`; `Views/MarcaAsesor/Index.cshtml`, `Views/ReporteCompartido/Ver.cshtml`; `wwwroot/js/views/{marcaAsesor,marcaAsesor-core,compartirCierre,compartirCierre-core}.js`; tests unitarios/integración/JS de ambos servicios y `PdfServiceMarcaAsesorTests`.
- **Archivos modificados:** `AppDbContext.cs`, `Script SQL/{base_datos,migracion_2026_12,IX_indices,rls_multitenancy}.sql`, `IPdfService.cs`, `PdfService.cs`, `CierreCampaniaService.cs`, `ServiceTestBase.cs`, `CierreCampaniaServiceTests.cs`, `Views/Campania/Index.cshtml`, `wwwroot/js/views/campania.js`, `MenuLateral/Default.cshtml`, `Program.cs`, `appsettings.example.json`, `plans/plan-fase-0-2026-12.md`, `docs/producto/{hoja-de-ruta,implementacion-0.4-cierre-compartido-2026-12-22}.md`, `version.md`.
- **Verificación:** `dotnet build AgroForm.sln --nologo` → 0 errores; unitarios **1655/1655**; integración SQL/RLS **68/68**; JS **248/248**; typecheck/list/`security-static.spec.ts` (6/6) OK; cobertura coverlet 100% del código nuevo/modificado (servicios, controllers, entidades, DTOs/VMs, bloque nuevo de `PdfService`/`CierreCampaniaService`/`AppDbContext`). No se ejecutó DDL/deploy.

### 2026-12-22 - Validación runtime permanente con Playwright

- Se agregó `AgroForm.Tests.E2E/tests/runtime-smoke.spec.ts` y el comando `npm run test:runtime` (o `npm --prefix AgroForm.Tests.E2E run test:runtime` desde la raíz) para repetir con la app local levantada, sin credenciales, el smoke de:
  - páginas públicas (`/`, `/privacidad.html`, `/Access/Login`, `/Access/Registro`, `/Access/ReenviarActivacion`): HTTP 200, CSP enforced sin `Report-Only`, 0 violaciones CSP/errores de consola/requests fallidos/4xx y assets de fuentes/íconos locales;
  - librerías self-host bajo CSP (Turf, Leaflet, JSZip, pdfmake, SweetAlert2, Select2, DataTables+i18n, Chart.js+datalabels, ApexCharts, Choices, SheetJS, html2canvas, jsPDF, jQuery Validation/Unobtrusive y Toastr);
  - exportaciones reales Excel/PDF de DataTables, `XLSX.writeFile` y `jsPDF.save` verificando magic bytes `PK`/`%PDF-`.
- Actualizado `AgroForm.Tests.E2E/README.md`, `AGENTS.md`, `docs/seguridad/implementacion-2026-12-22.md` y `version.md`.
- **Archivos tocados:** `AgroForm.Tests.E2E/tests/runtime-smoke.spec.ts` (nuevo), `AgroForm.Tests.E2E/package.json`, `AgroForm.Tests.E2E/README.md`, `AGENTS.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`.
- **Verificación:** `npm run typecheck` OK; `npx playwright test tests/runtime-smoke.spec.ts --list` → 3 tests; build .NET 10 aislado → 0 errores; contra app local en Development `npm run test:runtime` → **3/3** (40 s). Sin cambios ajenos incluidos.

### 2026-12-22 - Ola NuGet: actualización de paquetes .NET

- Auditoría NuGet sin vulnerabilidades en los 6 proyectos; se actualizaron las versiones compatibles con `net10.0`: EF Core/Microsoft.Extensions 10.0.7→10.0.16, `System.Security.Cryptography.Pkcs` y `Logging.Abstractions` 10.0.15→10.0.16, `Microsoft.Extensions.Http.Polly` preview→10.0.16 estable, Mapster/DI 10.0.16, Serilog 4.4.2, Settings.Configuration 10.0.1, Sinks.File 8.0.0, iText7/adapter 8.0.3→9.8.0, coverlet 10.1.1, Microsoft.NET.Test.Sdk 18.13.0, xunit.runner.visualstudio 4.0.2, Moq 4.21.0; eliminado `Portable.BouncyCastle 1.9.0` sin usos. Se omitieron .NET 11/Serilog.AspNetCore 11 por target net10.0 y CI 10.0.x.
- **Archivos tocados:** los 6 `.csproj` (`Business`, `Data`, `Model`, `Tests`, `Tests.Integration`, `Web`), `plans/plan-actualizacion-dependencias-2026-12-22.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`.
- **Verificación:** build aislado `obj\agent-nuget-update` → 0 errores; enfocados PDF/seguridad 31/31; suite unitaria **1652/1652**; integración SQL 64/67 (3 fallos ajenos en `ReporteCompartidoIntegrationTests` del agente concurrente); smoke Playwright público/librerías OK (0 CSP/errores/404); `/Access/Login` 200; `/health` agota timeout también con build anterior (preexistente). No se tocó lógica de negocio/SQL; no se hizo commit.

### 2026-12-22 - Actualización completa de dependencias front-end

- Se actualizaron las librerías self-host: **jsPDF 2.5.1→4.2.1** y **XLSX 0.18.5→SheetJS 0.20.3 oficial** (corrigen avisos OSV), JSZip 3.10.2, jQuery Validation 1.22.1, Bootstrap Icons 1.13.2, Bootstrap 5.3.9, Chart.js 4.6.3, Select2 4.2.0, **jQuery 4.1.0**, **DataTables 3.1.8** + bs5, **Buttons 4.1.4** + bs5 y **ApexCharts 8.10.1**.
- Se movieron `i18n/es-ES.json`/`es-AR.json` a DataTables 3.1.8 y se actualizaron referencias en vistas/JS/README; se agregó carga local de ApexCharts en el componente `Lluvia`.
- **Terraformer 1.0.9 y Terraformer WKT Parser 1.2.1 eliminados** por no tener uso real; se limpiaron las referencias en `Views/Campo/Index.cshtml`.
- SheetJS 0.20.3 descargado del CDN oficial con licencia y SHA256 registrados en `wwwroot/lib/README.md`.
- **Archivos tocados:** `AgroForm.Web/wwwroot/lib/**` (nuevas versiones y README; eliminadas carpetas viejas), vistas con referencias a librerías (`Access/Login`, `Administrador/Index`, `Registro/*`, `Campo/Index`, `Gasto/Index`, `Reporte/{Aplicaciones,Campo,ComparativaCampos,Cosecha}`, `Shared/_Layout`, `_ValidationScriptsPartial`, componente `Lluvia`), JS de vistas con i18n de DataTables (10 archivos), `plans/plan-actualizacion-dependencias-2026-12-22.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`.
- **Verificación:** build aislado `obj\agent-deps-update` → **0 errores**; tests de seguridad enfocados **33/33**; suite unitaria completa **1488/1488**; `npm run test:js` **154/154**; `tsc --noEmit` OK; `security-static.spec.ts` **6/6**; smoke Playwright local con páginas públicas y librerías bajo CSP (**0 violaciones, 0 errores de consola, 0 requests fallidos/4xx**) y descargas reales PDF/XLSX de DataTables OK. Pendiente: smoke visual autenticado de reportes/mapa con usuario local. No se tocaron NuGet ni SQL; no se hizo commit.

### 2026-12-22 - Fase 0 (sub-etapas 0.5 y 0.6): precio de grano configurable e importación de campos/lotes

- **0.5 Precio de grano configurable y margen real:** nueva entidad `PrecioGrano` (tenant/campaña/cultivo, ARS/USD, unicidad, moneda Peso/DolarOficial, rechazo de campaña finalizada), tabla/índices/RLS/migración idempotente, service/controller, pantalla nueva `/PrecioGrano/Index` y enlace en el menú; `ReportService` eliminó los precios fijos `250000`/`250` y calcula margen/rentabilidad con precios por campaña/cultivo, devolviendo `MargenDisponible=false` y aviso cuando falta precio. UI de reporte muestra “Sin precio” y `mensajeMargen`.
- **0.6 Importación de campos y lotes:** `ImportacionService` + parser para CSV/TSV/XLSX y KML/GeoJSON con vista previa/confirmación, límites de tamaño/filas/referencias XLSX, resolución de primera hoja por `workbook.xml`+rels, centroide para lat/lon, validación de área máxima SQL, atomicidad/compensación por fila, serialización de confirmaciones concurrentes por licencia+campaña, rechazo de multipolígonos/huecos y rechazo de campaña finalizada; pantalla nueva `/Importacion/Index`, enlace en el menú y invalidación de vista previa al cambiar campo destino.
- **Subagentes y revisión:** implementación con dos subagentes backend en paralelo con archivos disjuntos; revisión independiente con `agroform-reviewer` (2 altos, 3 medios, 3 bajos) y correcciones aplicadas por los subagentes (moneda de `PrecioGrano`, límites XLSX/DoS, centroide, atomicidad/área, concurrencia, multipolígonos, primera hoja XLSX, invalidación de preview; tests adicionales de mass assignment, reporte, campaña histórica, RLS e integración EF/SQL).
- **Archivos tocados:**
  - 0.5: `AgroForm.Model/PrecioGrano.cs`, `AgroForm.Business/Contracts/{IPrecioGranoService,ReportesDto}.cs`, `AgroForm.Business/Services/{PrecioGranoService,ReportService}.cs`, `AgroForm.Data/DBContext/AppDbContext.cs`, `AgroForm.Web/{Controllers/PrecioGranoController.cs,Models/PrecioGranoVM.cs,Views/PrecioGrano/Index.cshtml}`, `AgroForm.Web/Utilities/MapsterConfig.cs`, `AgroForm.Web/wwwroot/js/{precioGrano-core.js,views/precioGrano.js}`, `Script SQL/{base_datos,migracion_2026_12,IX_indices,rls_multitenancy}.sql`, `AgroForm.Tests/Services/{PrecioGranoServiceTests,PrecioGranoControllerTests,ReportServicePrecioGranoTests,ServiceTestBase}.cs`, `AgroForm.Tests.Integration/PrecioGranoIntegrationTests.cs`, `AgroForm.Tests.E2E/js-tests/precioGrano.test.cjs`.
  - 0.6: `AgroForm.Business/Contracts/{IImportacionService,ImportacionDto}.cs`, `AgroForm.Business/Services/{ImportacionService,ImportacionService.Parser}.cs`, `AgroForm.Web/{Controllers/ImportacionController.cs,Models/ImportacionVM.cs,Views/Importacion/Index.cshtml}`, `AgroForm.Web/wwwroot/js/views/{importacion.js,importacion-core.js}`, `AgroForm.Tests/Services/{ImportacionServiceTests,ImportacionControllerTests}.cs`, `AgroForm.Tests.Integration/ImportacionIntegrationTests.cs`, `AgroForm.Tests.E2E/js-tests/importacion.test.cjs`.
  - Integración/documentación: `AgroForm.Web/Views/Shared/Components/MenuLateral/Default.cshtml`, `AgroForm.Web/wwwroot/js/views/reporteCampos.js`, `AgroForm.Web/Views/Reporte/Campo.cshtml`, `plans/plan-fase-0-2026-12.md`, `docs/producto/{hoja-de-ruta,implementacion-fase-0-2026-12-22}.md`, `version.md`.
- **Verificación:**
  - `dotnet build AgroForm.sln --nologo` → **0 errores, 0 advertencias**.
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **1488/1488**.
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **61/61**.
  - `cd AgroForm.Tests.E2E && npm run test:js` → **154/154**; `npm run typecheck` OK; `npm run test:list` 15 tests/3 archivos; `npx playwright test tests/security-static.spec.ts` → **6/6**.
  - Cobertura focalizada `--collect:"XPlat Code Coverage"` (157 tests filtrados de la ola): **100% líneas y ramas** en `PrecioGranoService`, `PrecioGranoController`, `ImportacionService`, `ImportacionService.Parser`, `ImportacionController`, `PrecioGranoVM`, `PrecioGrano`, `ImportacionDto`, `ImportacionVM`; bloque modificado de `ReportService` 100% líneas/ramas (resto del archivo preexistente fuera del alcance); core JS 100% en Node.
- **Segunda pasada del revisor (residuales corregidos):** 0.5 bloquea también el borrado de precios en campaña `Finalizada`, elimina `IdCampania` del VM y toma la campaña activa de sesión/`IUserContext`; 0.6 cierra el bypass XLSX/CSV por filas vacías y celdas dispersas (límite de 64 columnas/celdas, corte temprano de filas), desprende entidades `Added` fallidas del `ChangeTracker`, rechaza campaña `Finalizada` (`CAMPAIGN_FINALIZED`) y libera el diccionario de semáforos. Tests nuevos para todos esos casos.
- **Pendientes/deuda:** comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único SQL); XLSX lee primera hoja sin fórmulas/estilos/fechas; KML/GeoJSON solo polígonos simples; no se ejecutó DDL/deploy/commit.

### 2026-12-22 - Plan de actualización de dependencias front-end

- Se creó `plans/plan-actualizacion-dependencias-2026-12-22.md` con el inventario de versiones actuales contra npm/OSV, priorización por riesgo, orden de actualización por fases, estrategia de validación automatizada y en navegador, criterios de aceptación, riesgos y rollback.
- **Prioridad 1 (vulnerabilidades):** jsPDF 2.5.1 → 4.2.1 y XLSX 0.18.5 → SheetJS 0.20.3 oficial (npm sin versión corregida).
- **Prioridad 2 (bajo riesgo):** JSZip 3.10.1 → 3.10.2, jquery-validation 1.21.0 → 1.22.1, Bootstrap Icons 1.11.1 → 1.13.2, Bootstrap 5.3.3 → 5.3.9, Chart.js 4.4.0 → 4.6.3.
- **Evaluar:** Select2 4.0.13 → 4.2.0; confirmar si Terraformer/WKT están sin uso y eliminarlos (o migrar a `@terraformer/*`). **Diferir:** jQuery 4.1.0, DataTables 3.1.8/Buttons 4.1.4 y ApexCharts 8.10.1 por saltos mayores sin avisos urgentes. NuGet queda como ola separada.
- **Archivos tocados:** `plans/plan-actualizacion-dependencias-2026-12-22.md` (nuevo), `version.md`.
- **Verificación:** no aplica build/tests (cambio documental/planificación); se contrastaron versiones actuales con npm registry y OSV, y usos reales de jsPDF/XLSX/Terraformer en el código. No se actualizó ninguna librería ni se hizo commit.

### 2026-12-22 - CSP enforcement y librerías front-end self-host

- Se self-hostearon las librerías front-end en `AgroForm.Web/wwwroot/lib/<paquete>/<version>/` (Bootstrap 5.3.3, Bootstrap Icons 1.11.1, jQuery 3.7.1, Toastr 2.1.4, DataTables 2.2.2 + Buttons 3.2.1, JSZip 3.10.1, pdfmake 0.3.16, SweetAlert2 11.26.28, Select2 4.0.13, Choices.js 11.2.4, Phosphor Icons 2.1.2, Leaflet 1.9.4, Terraformer 1.0.9 + WKT 1.2.1, Turf 7.5.1, ApexCharts 3.35.0, Chart.js 4.4.0 + datalabels 2.2.0, XLSX 0.18.5, html2canvas 1.4.1, jsPDF 2.5.1, jquery-validation 1.21.0 + unobtrusive 4.0.0) con inventario/licencias en `wwwroot/lib/README.md`; se incluyeron `i18n/es-ES.json` y `es-AR.json` de DataTables. Se eliminaron CDNs de vistas, HTML estático, JS propio y traducciones.
- Se quitaron todos los scripts inline ejecutables y atributos `on*` de vistas/componentes/JS de vista, migrando a archivos locales y delegación de eventos/data-*; los modelos de `Aplicaciones` y `Cosecha` pasan por `data-model` serializado por Razor. Se crearon `theme-init.js`, `sw-register.js`, `views/{login,home,administradorCore}.js` y `components/{actividadReciente,camposActividades,lluvia,tablaGastos}.js`; se actualizó `_ValidationScriptsPartial.cshtml`.
- `SecurityHeadersPolicy` pasó la CSP de `Report-Only` a enforcement: `script-src 'self'`, `script-src-attr 'none'` (sin `unsafe-inline` ni `unsafe-eval`), `style-src 'self' 'unsafe-inline'` (deuda documentada), `img-src` acotado a tiles de mapas, `font-src 'self' data:`, `connect-src 'self'`, `form-action 'self'`, `base-uri 'self'`, `object-src 'none'`, `frame-ancestors 'none'`.
- Para compatibilidad con CSP se actualizaron Turf 6.5.0→7.5.1 y pdfmake 0.1.53→0.3.16 (usaban `new Function` al inicializarse y quedaban bloqueadas); se verificó el export PDF/Excel de DataTables con descargas reales.
- Tests: `SecurityHeadersPolicyTests` actualizado a CSP enforced; nuevo `CspSelfHostSourceTests` (prohíbe inline/`on*`/CDNs/referencias faltantes); `XssSourceTests` adaptado a componentes movidos a JS; `security-static.spec.ts` ampliado con guardas equivalentes.
- **Archivos tocados:** `AgroForm.Web/Utilities/SecurityHeadersPolicy.cs`; `AgroForm.Web/wwwroot/lib/**` (nuevo); `AgroForm.Web/wwwroot/js/{theme-init.js,sw-register.js,layout.js,components/**,views/**}`; vistas y HTML estático modificados; `AgroForm.Tests/Security/{SecurityHeadersPolicyTests.cs,CspSelfHostSourceTests.cs,XssSourceTests.cs}`; `AgroForm.Tests.E2E/tests/security-static.spec.ts`; `plans/plan-csp-selfhost-2026-12-22.md`, `docs/seguridad/implementacion-2026-12-22.md`, `AGENTS.md`, `version.md`.
- **Verificación:** build aislado `obj\agent-csp-selfhost` → **0 errores**; tests de seguridad enfocados **33/33**; `CspSelfHostSourceTests` **2/2**; suite unitaria completa **1441/1442** (único fallo ajeno `PrecioGranoServiceTests` del agente concurrente); `npm run test:js` **89/89**; `npx tsc --noEmit` OK; `npx playwright test tests/security-static.spec.ts` **6/6**; smoke Playwright local con CSP enforced: **0 violaciones CSP**, **0 errores de consola**, **0 requests fallidos**, librerías y export PDF/XLSX OK.
- **Pendientes/deuda:** `style-src` mantiene `'unsafe-inline'` por estilos inline; `xlsx@0.18.5` y `jsPDF@2.5.1` tienen vulnerabilidades conocidas (se informó inventario de versiones y recomendación; no actualizados en esta tarea). No se hizo commit.

### 2026-12-22 - Plan detallado de Fase 0 por sub-etapas

- Se creó `plans/plan-fase-0-2026-12.md` con el desglose operativo de la Fase 0 en sub-etapas 0.1 a 0.9: estado actual, responsables, esfuerzo indicativo, checklists, criterios de aceptación, orden de ejecución en rieles paralelos (producto, seguridad/operación, comercial), próximos 5 pasos, dependencias externas y seguimiento.
- Se actualizó `docs/producto/hoja-de-ruta.md` para enlazar el plan detallado desde la Fase 0 y registrar el avance del 22/12/2026, manteniendo la hoja de ruta como visión de fases y gates.
- Se dejó explícito en el plan el uso de `appsettings.example.json` y la regla de no versionar `appsettings*.json` reales ni secretos.
- Archivos tocados: `plans/plan-fase-0-2026-12.md` (nuevo), `docs/producto/hoja-de-ruta.md`, `version.md`.
- Verificación: no aplica build/tests (cambio exclusivamente documental); se revisó la estructura, los enlaces entre documentos y la consistencia con `AGENTS.md` y la hoja de ruta.

### 2026-12-22 - Key ring local regenerado y test de publish profiles apto para checkout limpio

- `TenancyArchitectureTests.PublishProfiles_UsanNet10` ahora valida los `*.pubxml` presentes pero no exige que la carpeta `Properties/PublishProfiles` exista, porque esos archivos están ignorados por Git (`*.pubxml`); en un checkout limpio el test pasa sin perfiles locales.
- Se regeneró el key ring local: se eliminó la clave anterior de `AgroForm.Web/keys` y se inició la app en Development para generar `key-920d76ac-3e72-4611-9b19-bb86272d3d67.xml` (carpeta sigue ignorada por Git). Las cookies/sesiones firmadas con la clave anterior quedan invalidadas.
- Se mantuvo la configuración SQL local con autenticación de Windows (`Trusted_Connection=True`) y sin perfiles `.pubxml.user`.
- **Archivos tocados:** `AgroForm.Tests/Security/TenancyArchitectureTests.cs`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`; `AgroForm.Web/keys/` regenerado localmente (ignorado, no versionado).
- **Verificación:** `dotnet build AgroForm.sln --nologo` → **0 errores**; test focalizado en worktree limpio sin `Properties/PublishProfiles` → **1/1**; suite unitaria completa → **1329/1329**.

### 2026-12-22 - Configuración local en appsettings ignorados por Git

- Se agregó regla a `.gitignore` para ignorar los `AgroForm.Web/appsettings*.json` reales (`appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json` y futuros) y mantener versionada solo la plantilla sin secretos `AgroForm.Web/appsettings.example.json`.
- Se dejaron de trackear los tres `appsettings*.json` reales (`git rm --cached`), conservando los archivos locales con la configuración del entorno.
- Se migraron los valores activos de `dotnet user-secrets` locales a `AgroForm.Web/appsettings.Development.json` (`ConnectionStrings` SQL/SQLSystem, `Copernicus` ClientId/ClientSecret y sección `Automation` con `ApiKey` vacía) sin imprimir valores; se eliminaron las claves migradas y las `SqlLocal:*` obsoletas de user-secrets.
- Tests actualizados: `SecretHygieneTests` y `TenancyArchitectureTests` validan que la plantilla `appsettings.example.json` no tenga credenciales reales y que `.gitignore` ignora los appsettings reales, sin depender de archivos locales en un checkout limpio.
- `AGENTS.md`, runbooks y documentación de seguridad alineados con la nueva regla: appsettings reales ignorados por Git, nunca versionados ni publicados; `appsettings.example.json` es la única plantilla versionada.
- **Archivos tocados:** `.gitignore`, `AGENTS.md`, `AgroForm.Web/appsettings.example.json` (nuevo), `AgroForm.Tests/Security/SecretHygieneTests.cs`, `AgroForm.Tests/Security/TenancyArchitectureTests.cs`, `docs/produccion/{runbook-despliegue,runbook-rotacion-secretos,copernicus-integracion,activepieces-copernicus}.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`; des-trackeados `AgroForm.Web/appsettings.json`, `appsettings.Development.json` y `appsettings.Production.json`.
- **Verificación:**
  - `dotnet build AgroForm.sln --nologo` → **0 errores**.
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~SecretHygieneTests|FullyQualifiedName~TenancyArchitectureTests|FullyQualifiedName~LoginHardeningTests|FullyQualifiedName~DataProtectionKeyRingPolicyTests"` → **33/33**.
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo` → **1329/1329**.
  - Worktree limpio con el commit propuesto (sin `appsettings*.json` reales): build 0 errores y 1314/1315 tests (único fallo preexistente `PublishProfiles_UsanNet10` por la carpeta ignorada `Properties/PublishProfiles` ausente en worktree aislado).

### 2026-12-22 - Endurecimiento de seguridad: key ring, headers/CSP, login, cuota de tiles y CI

- **DataProtection (T0.4 código):** `DataProtectionKeyRingPolicy` valida `DataProtection:KeysPath` en el arranque: en producción exige ruta absoluta, fuera del content root y escribible; si falla, el arranque falla cerrado (ya no captura el error y sigue con claves efímeras). En Development mantiene `contentRoot/keys`. Test de póliza y ampliación de guardas estáticas.
- **Headers/CSP/caché (T1.1/T1.4 parcial):** `SecurityHeadersPolicy` aplica `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, `Cross-Origin-Opener-Policy` y `Content-Security-Policy-Report-Only`; `Program.cs` configura HSTS (180 días, `IncludeSubDomains`, sin `Preload`) y usa política de caché de estáticos: HTML/landing/manifest/service worker/SEO con `no-cache, must-revalidate`, assets versionados con cache largo. Queda CSP enforcement, nonces/hashes y SRI/versiones fijas de CDN.
- **Login/contraseñas (T2.5 parcial):** `UsuarioService` ejecuta PBKDF2 dummy para emails inexistentes, compara el fallback HMAC legacy con `FixedTimeEquals`, y limita contraseñas entre 8 y 128 caracteres; `AccessController.Login` verifica siempre la contraseña (incluidos inexistentes e inactivos) antes de responder o revelar estado; `UsuarioController` valida también el máximo.
- **Cuota de caché de tiles (T1.3 parcial):** `CopernicusConfig` agrega `TileCacheMaxBytes` (256 MB default) y `TileCacheMaxFiles` (50 000 default); `TileCacheQuota` elimina vencidos por TTL y los más antiguos al superar la cuota, y omite el cacheo si el tile no entra (se sirve igual). Se corrigió la comparación TTL en `SateliteService` usando UTC.
- **SuperAdmin (T2.2 parcial):** nuevo script de solo lectura `Script SQL/verificar_superadmin_consistencia.sql` para detectar `SuperAdmin`/`Rol` inconsistentes (Rol 2 = SuperAdmin) con remediación manual comentada; no se ejecutó DDL/DML.
- **CI (T3.1 parcial):** gitleaks fijado a `zricethezav/gitleaks:v8.30.1` (tag verificado en Docker Hub); gate de vulnerabilidades con salida JSON + `jq` que falla ante hallazgos; `.github/dependabot.yml` para GitHub Actions, NuGet y npm. Queda gitleaks full-history tras la purga y pin por SHA si se requiere.
- **Archivos tocados:**
  - Web/Program: `AgroForm.Web/Program.cs`, `AgroForm.Web/Utilities/DataProtectionKeyRingPolicy.cs` (nuevo), `AgroForm.Web/Utilities/SecurityHeadersPolicy.cs` (nuevo), `AgroForm.Web/Controllers/AccessController.cs`, `AgroForm.Web/Controllers/UsuarioController.cs`.
  - Business/SQL: `AgroForm.Business/Services/UsuarioService.cs`, `AgroForm.Business/Contracts/CopernicusConfig.cs`, `AgroForm.Business/Services/SateliteService.cs`, `AgroForm.Business/Utilities/TileCacheQuota.cs` (nuevo), `Script SQL/verificar_superadmin_consistencia.sql` (nuevo).
  - CI: `.github/workflows/ci.yml`, `.github/dependabot.yml` (nuevo).
  - Tests: `AgroForm.Tests/Security/{LoginHardeningTests,DataProtectionKeyRingPolicyTests,SecurityHeadersPolicyTests,TileCacheQuotaTests,SuperAdminConsistencyScriptTests,CiHardeningTests}.cs` y ampliación de `WebHardeningSourceTests.cs`.
  - Documentación: `docs/seguridad/implementacion-2026-12-22.md` (nuevo), `docs/seguridad/implementacion-2026-12-21.md`, `docs/produccion/runbook-despliegue.md`, `version.md`.
- **Verificación:**
  - `dotnet build AgroForm.sln --nologo` → **0 errores** (warnings preexistentes/concurrentes).
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo` → **1327/1327**.
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --no-build --nologo` → **50/50**.
  - `dotnet list AgroForm.sln package --include-transitive --vulnerable --format json` → JSON válido, 6 proyectos, sin entradas de vulnerabilidades.
  - `cd AgroForm.Tests.E2E && npm run test:js` → **89/89**; `npx tsc --noEmit` OK; `npx playwright test tests/security-static.spec.ts` → **4/4**.
- **Pendientes manuales:** rotación real de credenciales/key ring y purga del historial Git (T0.1/T0.3/T0.4 operativo), CSP enforcement/SRI, API keys por licencia, dominios/CORS reales, script SuperAdmin sobre datos reales, lockout distribuido/MFA/reset, grants RLS por tabla y E2E autenticado solo en staging. No se hizo commit.

### 2026-12-22 - Diagnóstico de acceso como cliente Prueba S.A.

- Consulta de solo lectura a la base local `AgroForm` (con `sp_set_session_context 'EsSistema'=1` por RLS):
  la licencia 1 (`Prueba S.A.`) tiene el usuario `seba@seba.com` (Rol Administrador, hash legacy HMAC) y el
  SuperAdmin `admin@agroform.com` sigue activo. No se pudo derivar la contraseña de `seba@seba.com`; se indicó
  usar la simulación de licencia desde `/Administrador` como SuperAdmin o, para login directo, resetear la
  contraseña con confirmación.
- Archivos tocados: `version.md` (sin cambios de código ni de base).
- Verificación: consultas SQL de solo lectura; build/tests no aplica.

### 2026-12-22 — Fix consola Admin: DataTables `tblCatalogos` (Ajax error)

- **Causa raíz:** un SuperAdmin sin licencia simulada entra a `/Administrador/Index`; el middleware
  de tenancy redirigía `/Catalogo/GetAllDataTable` y `/Cultivo/GetAllDataTable` a `/Administrador`
  (que además no resolvía a ninguna acción y devolvía 404). DataTables recibía HTML en vez de JSON
  y mostraba `Ajax error`. Aun permitiendo la ruta, los query filters fail-closed devolvían listas
  vacías porque la consola no abría system scope.
- Se agregaron `/Catalogo` y `/Cultivo` a `StartupPolicy.EsRutaAdminPermitida` y se corrigió el
  redirect del middleware a `/Administrador/Index`.
- `CatalogoService` y `CultivoService` abren un `BeginSystemScope` acotado (solo SuperAdmin sin
  licencia activa) para `GetAllAsync`, `GetByIdAsync`, `CreateAsync`, `UpdateAsync` y `DeleteAsync`,
  permitiendo listar y gestionar catálogos/cultivos globales o de cualquier licencia desde la
  consola.
- Tests: policy de rutas admin + redirect, y CRUD de catálogos/cultivos como SuperAdmin sin licencia.
- Archivos tocados: `AgroForm.Web/Utilities/StartupPolicy.cs`, `AgroForm.Web/Program.cs`,
  `AgroForm.Business/Services/CatalogoService.cs`, `AgroForm.Business/Services/CultivoService.cs`,
  `AgroForm.Tests/Security/MailsEnviadosRouteTests.cs`,
  `AgroForm.Tests/Services/CatalogoServiceTests.cs`, `AgroForm.Tests/Services/CultivoServiceTests.cs`,
  `version.md`.
- Verificación: `dotnet build AgroForm.sln --nologo -p:BaseOutputPath=...` → 0 errores (se usó
  output temporal porque la app en ejecución bloqueaba `AgroForm.Web/bin`); `dotnet test
  AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build -p:BaseOutputPath=... --filter
  "FullyQualifiedName~CatalogoServiceTests|FullyQualifiedName~CultivoServiceTests|FullyQualifiedName~MailsEnviadosRouteTests"`
  → 135/135 OK; suite unitaria completa → 1285/1285 OK. Reiniciar la app para aplicar el cambio.

### 2026-12-22 — Landing page en la raíz también en Development

- `app.UseDefaultFiles()` se ejecuta siempre (sin condicionar a Production) antes de
  `UseStaticFiles()`, por lo que `/` sirve `wwwroot/index.html` (landing pública) también en
  Development; el login queda en `/Access/Login`.
- Archivos tocados: `AgroForm.Web/Program.cs`, `AgroForm.Tests/Security/LandingPageTests.cs`
  (nuevo), `version.md`.
- Verificación: `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --artifacts-path .tmp-artifacts --filter "FullyQualifiedName~LandingPageTests"` → 2/2 OK (se usó `--artifacts-path` porque la app estaba corriendo y bloqueaba los DLL de `bin`; el build aislado compiló toda la solución). Reiniciar la app para ver el cambio en `/`.

### 2026-12-21 — Migración SQL local aplicada con backup

- Se ejecutaron los scripts manuales sobre la base local `AgroForm` en
  `localhost\SQLEXPRESS` con cuenta administradora de Windows, previo backup
  `C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\AgroForm_PreMigracion_20261221_155703.bak`
  (`COPY_ONLY`, `CHECKSUM`, verificado con `RESTORE VERIFYONLY`).
- Orden ejecutado: `Script SQL/migracion_2026_12.sql`, `Script SQL/IX_indices.sql`,
  `Script SQL/fks_compuestas.sql`, `Script SQL/sp_labores.sql` y
  `Script SQL/rls_multitenancy.sql`. La primera corrida de `IX_indices.sql` falló en el
  índice filtrado `UX_RegistrosClima_ClaveExterna` porque `sqlcmd` usaba
  `QUOTED_IDENTIFIER OFF`; se reejecutó con `-I` (los scripts son idempotentes) y terminó
  OK. `sp_labores.sql` también se reejecutó con `-I`. No se modificó ningún script.
- Resultado en la base local: creadas `TokensUsuario`, `EmailEnviado` y `Notificaciones`;
  `RegistrosClima.IdCampania` nullable y columnas `Origen`/`Fuente`/`ClaveExterna`/
  `Confirmado`; `LotesGeometria.IdLicencia`, `EstadosFenologicos.IdLicencia`,
  `ReporteCierreCampania.ResumenAcopioJson` y `Licencias.NombreContacto` a
  `NVARCHAR(150)`; índices nuevos, 30 FKs compuestas `*_Tenant`, SP
  `GetLaboresByAsync` y `TenantPolicy` activa (28 filtros y 84 blocks). Logins
  `agroform_app` y `agroform_system` creados con rol correspondiente;
  `agroform_app` no es `db_owner` ni miembro de `agroform_system_role`.
- Secretos locales: se guardaron contraseñas generadas para ambos logins en
  user-secrets de `AgroForm.Web` como `SqlLocal:AgroformAppPassword` y
  `SqlLocal:AgroformSystemPassword` (sin imprimir valores). Las cadenas
  `ConnectionStrings:SQL`/`SQLSystem` no se tocaron y siguen usando autenticación de
  Windows.
- Limitación detectada: `SQLEXPRESS` tiene `IsIntegratedSecurityOnly=1`; los logins SQL
  creados no pueden autenticarse hasta habilitar autenticación mixta y reiniciar el
  servicio. Con la conexión Windows actual, RLS filtra por `SESSION_CONTEXT` (sin contexto
  `Campos` devuelve 0; con `IdLicencia=1` o `EsSistema=1` devuelve las filas esperadas).
- Archivos tocados: `version.md`; fuera del repo: base local `AgroForm`, user-secrets
  indicados y backup local.
- Verificación: backup verificado; todos los scripts terminaron con exit code 0 en la
  corrida final; consultas de estado confirmaron columnas, tablas, índices, FKs, SP, roles,
  logins y política RLS. No aplica build ni tests de código (cambio solo de base local y
  documentación).

### 2026-12-21 — Landing: botón "Ingresar" en la barra superior

- Se reemplazó el botón "Iniciar sesión" de la barra superior de la landing por **Ingresar** (enlace a `/Access/Login`) y se ubicó como último botón a la derecha; también se actualizó el enlace del footer a "Ingresar".
- Archivos tocados: `AgroForm.Web/wwwroot/index.html`, `version.md`.
- Verificación:
  - `dotnet build AgroForm.Web/AgroForm.Web.csproj --nologo --no-restore -v:q` → **0 errores** (advertencias preexistentes).
  - Revisión estática del HTML: el botón superior derecho "Ingresar" enlaza a `/Access/Login`; el footer también.
  - No aplica test automatizado de UI para la landing (no hay Playwright corriendo la app en esta tarea).

### 2026-12-21 — Fase 0 (incremento 1): marca RindeCampo, landing inicial y base SEO/GEO

- Se unificó la marca comercial a **RindeCampo** en toda la superficie visible: login, registro/activación/reenvío, layout, menú lateral, política de privacidad, PDFs, emails de activación, manifest PWA, `appsettings.Development.json`, landing pública y tests que asertaban la marca anterior. Se eliminó la referencia residual "AgroApp" del layout.
- Se reescribió la landing pública (`wwwroot/index.html` y `wwwroot/css/landing.css`) con el posicionamiento "Que tu campo rinda cuentas": propuesta de valor, funcionalidades disponibles en beta (sin prometer offline/WhatsApp/IA/stock/ganadería), pasos, planes tentativos (beta gratuita Campo Único; Pro y Asesor/Empresa próximamente), FAQ, metadatos SEO/Open Graph/Twitter, `schema.org` (`Organization`, `SoftwareApplication`, `FAQPage`), contacto `hola@rindecampo.com.ar` y CTAs a registro/login. Se eliminaron el simulador de precios viejo, los módulos Base/Premium/Agro/Ganadero y el WhatsApp placeholder.
- Se agregó la página pública `wwwroot/privacidad.html` y se enlazó desde el footer de la landing; se corrigieron `lang` y metadatos del login.
- Se agregaron `wwwroot/llms.txt`, `wwwroot/robots.txt` y `wwwroot/sitemap.xml` como base de GEO/SEO. Queda pendiente la página `/ia` y la verificación/registro del dominio.
- Se marcó `plans/landing-page-plan.md` como **SUPERSEDED** y se actualizaron `docs/registro-activacion-mails.md`, `docs/produccion/runbook-despliegue.md` y los documentos de producto (`docs/producto/analisis-competitivo-y-estrategia.md`, `docs/producto/hoja-de-ruta.md`) con el estado de avance.
- Archivos tocados:
  - Web/UI: `AgroForm.Web/Views/Access/Login.cshtml`,
    `AgroForm.Web/Views/Registro/{Activar,ReenviarActivacion,Registro,RegistroEnviado}.cshtml`,
    `AgroForm.Web/Views/Shared/_Layout.cshtml`,
    `AgroForm.Web/Views/Shared/Components/MenuLateral/Default.cshtml`,
    `AgroForm.Web/Views/Home/Privacy.cshtml`,
    `AgroForm.Web/wwwroot/index.html`, `AgroForm.Web/wwwroot/css/landing.css`,
    `AgroForm.Web/wwwroot/manifest.json`, `AgroForm.Web/wwwroot/llms.txt` (nuevo),
    `AgroForm.Web/wwwroot/robots.txt` (nuevo), `AgroForm.Web/wwwroot/sitemap.xml` (nuevo),
    `AgroForm.Web/wwwroot/privacidad.html` (nuevo),
    `AgroForm.Web/appsettings.Development.json`.
  - Business: `AgroForm.Business/Services/PdfService.cs`,
    `AgroForm.Business/Utilities/EmailService.cs`.
  - Tests: `AgroForm.Tests/Services/{EmailAuditoriaServiceTests,EmailServiceCoverageTests,EmailServiceTests,EmailSmtpAndAuditoriaEdgeTests,WriteGuardUnchangedTests}.cs`,
    `AgroForm.Tests.Integration/{RegistroFlujoIntegrationTests,RegistroMailsIntegrationTests,RegistroRetryYMigrationIntegrationTests}.cs`,
    `AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`, `AgroForm.Tests.E2E/tests/smoke.spec.ts`.
  - Documentación: `docs/producto/{analisis-competitivo-y-estrategia,hoja-de-ruta}.md`,
    `docs/registro-activacion-mails.md`, `docs/produccion/runbook-despliegue.md`,
    `plans/landing-page-plan.md`, `version.md`.
- Verificación:
  - `dotnet build AgroForm.sln --nologo` → **0 errores** (144 advertencias preexistentes de nullable/analyzers).
  - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **1271/1271**.
  - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build --filter "FullyQualifiedName~RegistroFlujoIntegrationTests|FullyQualifiedName~RegistroRetryYMigrationIntegrationTests|FullyQualifiedName~RegistroMailsIntegrationTests"` → **12/12**.
  - `cd AgroForm.Tests.E2E && npm run test:js` → **89/89**.
  - No aplica: no se ejecutó E2E Playwright completo (requiere app corriendo y credenciales), no se ejecutó DDL, no se desplegó y no se hizo commit.
- Pendientes de Fase 0: verificación/registro de dominio y marca (NIC.ar/INPI/redes), P0.1/UAT/secretos, PWA móvil/offline, PDF compartible con marca, precio de grano configurable, importación Excel/KML, onboarding y entrevistas/design partners.

### 2026-12-21 — Revisión de cambios recientes y consolidación de pendientes

- Se revisó todo lo hecho desde el 11/12/2026 (`816c49a`, `c8481d7`) hasta hoy
  (`4a634ff`, `040b8e7`, `77ed347`, `5f6bfdb`, `6f9fac2`), el estado del árbol
  (limpio; `master` 5 commits adelante de `origin/master`, sin push) y los planes,
  documentos de seguridad/implementación/producción/producto, scripts SQL, CI y
  `version.md`.
- Resumen del período: corrección de la integración Copernicus y guía Activepieces;
  cierre parcial de brechas de seguridad (simulación SuperAdmin, system scope/RLS, rate
  limits, XSS residual, higiene de secretos, CI estático); acopio en el PDF de cierre y
  reemplazo por campaña; registro público, activación por mail con Resend SMTP y visor
  `MailsEnviados`; lluvia automática Open-Meteo con avisos agrupados, campana y modal;
  hoja de ruta y análisis competitivo RindeCampo; actualizaciones de documentación y
  changelog.
- Archivos tocados: `version.md` (esta entrada; revisión sin cambios de código).
- Verificación: revisión de `git log`, `git status`, `git branch -vv`, `.github/workflows/ci.yml`,
  scripts SQL y documentación de planes/seguridad/producción/producto. Cambio solo de
  documentación; no aplica build ni tests.
- Pendientes consolidados (detalle en `docs/seguridad/auditoria-2026-12.md`,
  `docs/seguridad/implementacion-2026-12.md`, `docs/seguridad/implementacion-2026-12-21.md`,
  `docs/registro-activacion-mails.md`, `docs/implementacion/lluvia-automatica-2026-12.md`,
  `docs/produccion/copernicus-integracion.md`, `docs/produccion/activepieces-copernicus.md`
  y `docs/producto/hoja-de-ruta.md`):
  - **Bloqueantes operativos (P0.1, manuales):** rotar credenciales históricas
    (`ConnectionStrings:SQL/SQLSystem`, Copernicus, `Automation:ApiKey`, `DefaultConnection`),
    regenerar el key ring de DataProtection y revocar cookies viejas, purgar el historial Git
    con coordinación de clones y pasar gitleaks a full-history; definir
    `DataProtection:KeysPath` fuera del repo/artefacto con ACL/cifrado y probar restore;
    completar UAT, staging con configuración de producción, backup/restore, monitoreo y
    rollback probados; excluir `.pubxml.user`/perfiles del artefacto de publish.
  - **Publicación pendiente:** los 5 commits del 21/12 están solo en local
    (`master` adelante de `origin/master`).
  - **Seguridad P1/P2:** CSP con nonces/hashes y SRI/versiones fijas de CDN (hoy `toastr`
    `latest`, `sweetalert2@11`, Phosphor sin versión, etc.); grants RLS por tabla; FKs/validación
    de referencias opcionales (`IdCicloCultivo`, cultivos/catálogos) y saneamiento del histórico
    `SuperAdmin=1`; API keys por licencia con hash/rotación/scoping; cuota y limpieza proactiva
    de caché de tiles; caché distribuida para lockout/sesión multi-instancia;
    `AllowedHosts`/CORS reales por entorno, HSTS/headers y caché de estáticos; confirmar la
    matriz de lecturas sensibles; MFA, recuperación/cambio de contraseña, sesiones activas,
    lockout distribuido, fallback HMAC y timing de login; auditoría administrativa, health
    checks sin detalle, gitleaks full-history + gate de vulnerabilidades + SAST/CodeQL en CI y
    E2E autenticado en staging.
  - **Operación de lo nuevo:** habilitar Resend (cuenta/dominio, SPF/DKIM,
    `Email__ResendKey`, `Email__FromAddress/FromName`, `App__PublicBaseUrl` HTTPS real,
    `Email__OmitirEnvios=false` en producción y prueba de entrega/visor); crear/importar el
    workflow de Activepieces (no versionado), configurar `Automation__ApiKey` y credenciales
    Copernicus, cargar `LotesGeometria` (sin UI/importador), completar migración/RLS en local y
    staging, health check activo STAC/Statistical/Processing y smoke satelital; programar el job
    de lluvia (`POST /api/automation/lluvia/consultar`) y evaluar el plan comercial de
    Open-Meteo; aplicar los scripts SQL pendientes sobre bases existentes solo con backup y
    autorización (no se ejecutó DDL).
  - **Producto/RindeCampo:** verificar/reservar marca (NIC.ar/INPI/redes) y unificar
    AgroLab/AgroForm→RindeCampo; definir límites y cupos del plan Gratis; recuperación de
    contraseña, avisos de vencimiento/bienvenida, outbox si se exige reintento garantizado y
    KPIs exactos del visor; MVP beta (PWA móvil/offline, PDF de cierre compartible con marca
    configurable, precio de grano configurable, importación Excel/CSV/KML, onboarding,
    landing/`llms.txt`/`/ia`, entrevistas y design partners); reescribir
    `plans/landing-page-plan.md`; lluvia por lote/IoT, pronóstico persistido, alertas
    push/email/SMS, SignalR, backfill > 92 días y fuentes alternativas; ganadería recién tras
    el gate de Fase 4.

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

