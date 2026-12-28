# Plan de cobertura de tests — AgroForm / RindeCampo

- **Fecha:** 28 de diciembre de 2026
- **Objetivo:** asegurar tests unitarios, de integración SQL/RLS y JS para todas las funciones del sistema, con la mayor cobertura posible y assertions que validen comportamiento real (no tests triviales de “existe el método”).
- **Base:** commit `e95355e` (cierre de desarrollo Fase 2: B5 marca por cliente, B6 branding de emails, F5 órdenes de trabajo completas).
- **Regla:** ningún hueco se cierra con un test que no pueda fallar si la funcionalidad se rompe. Toda exclusión debe estar justificada (código generado, wiring, ramas relacionales cubiertas por integración, defensas inalcanzables documentadas).

## 1. Línea base medida (28/12/2026)

Corrida unitaria con cobertura:
`dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --collect:"XPlat Code Coverage" --results-directory TestResults/coverage-cierre-2026-12-28-unit`

- **Unitarios:** 4300/4300 verdes.
- **Cobertura unitaria (sin tests):** líneas **86,33 %** (46702/54099 aprox. sobre fuentes de producción), ramas **74,46 %**.
- **Integración SQL/RLS:** 216/216 verdes en base descartable (scripts reales, `migracion_2027_04.sql`, RLS, FKs, SP, transacciones).
- **JS:** 844/844 verdes (`npm run test:js`), `typecheck` OK, `landing --check` OK, `security-static` 6/6.
- **Pendiente de medición combinada:** cobertura unitaria + integración de ramas `IsRelational`/SQL/transaccionales y cobertura JS por archivo.

## 2. Estrategia

### 2.1 Pirámide y responsabilidades

| Nivel | Qué debe validar | Herramientas |
|---|---|---|
| Unitario de servicio | Reglas de negocio, validaciones, solución de IDs contra licencia/campaña, cálculos, estados, idempotencia, errores esperables, aislamiento con `ServiceTestBase` | xUnit + Moq + EF InMemory |
| Unitario de controller | Autorización por rol, mapeo request→servicio, `GenericResponse`, códigos HTTP, CSRF/atributos, manejo de excepciones, no filtrar detalles internos | xUnit + Moq + `ControllerContext` |
| Integración SQL/RLS | Restricciones, FKs compuestas, índices únicos, RLS (SELECT/INSERT/UPDATE/DELETE), `TenantPolicy`, transacciones/retry, locks, SP, scripts idempotentes | xUnit + `SqlServerFixture` (base descartable) |
| JS | Helpers puros, contratos AJAX/CSRF, escape XSS, CSP, sin `innerHTML`/inline/CDN, flujos UI | Node test runner + Playwright estático |
| E2E / externos | Flujos reales con app+credenciales, WhatsApp/IA/Web Push/Resend, PWA en dispositivo, UAT | Playwright `npm test`/`test:runtime`, checklist Ola H/D3 (bloqueado por credenciales/ambiente) |

### 2.2 Criterios de aceptación

1. **Código nuevo/modificado (B5/B6/F5):** ≥98 % líneas y ≥90 % ramas unitarias o exclusión documentada; 100 % de caminos críticos (aislamiento, plan, validación, rollback, upload/PDF) cubiertos; integración SQL/RLS de tablas nuevas.
2. **Controladores de negocio con CRUD/acciones:** cubrir camino feliz, validación, no autorizado/rol, no encontrado/IDOR, error de servicio y respuesta JSON; evitar tests que sólo verifiquen que el método devuelve 200 sin inspeccionar datos/efectos.
3. **Servicios legacy con <90 %:** cubrir ramas de negocio/error/fallback accionables; excluir sólo ramas defensivas/inalcanzables o SQL cubierto por integración, con lista explícita.
4. **JS:** todo archivo de `wwwroot/js/views` y `components` y `public` con al menos tests de contrato/seguridad y, donde haya lógica pura exportada, tests funcionales de esa lógica; ningún CDN/inline/innerHTML sin escapar.
5. **Integración:** toda tabla de tenant nueva o modificada con RLS/grants/FK/índice probado; operaciones transaccionales críticas (confirmación de orden, stock, importación, pagos, activación) con prueba de rollback/retry real; `TenantPolicyCoverageIntegrationTests` verde.
6. **Evidencia:** cada ola actualiza `version.md` y deja el reporte de cobertura en `TestResults/coverage-cierre-*` con conteos reales y exclusiones justificadas.

## 3. Olas de trabajo

### Ola T0 — Medición y mapa de huecos (hecha)
- Corrida de cobertura unitaria y reporte por archivo/clase.
- Priorización por impacto funcional + líneas/ramas descubiertas.

### Ola T1 — Cierre de cobertura del código nuevo (B5/B6/F5)
- `OrdenTrabajoService`, `OrdenTrabajoPdfWriter`, `OrdenTrabajoAdjuntoService`, `OrdenTrabajoController`, `ImagenDimensionValidator`.
- `MarcaAsesorService`, `MarcaAsesorResolucion`, `EmailService`, `MarcaEmailDto`/`EmailMarcaHelper`, `AlertasService`/`SuscripcionVigenciaService` (resolución de marca).
- Tests de errores de BD, validaciones, ramas de concurrencia/rollback, PDF sin logo/croquis, límites y planes.

### Ola T2 — Controladores y servicios de configuración/catálogos
- `CatalogoController`/`CatalogoService`, `CultivoController`/`CultivoService`, `EstadoFenologicoController`/`EstadoFenologicoService`, `ConfiguracionController`.
- CRUD, visibilidad/override por licencia, límites de plan, roles, validaciones y errores.

### Ola T3 — Controladores y servicios de estructura de campaña
- `CampoController`/`CampoService`, `LoteController`/`LoteService`, `CicloCultivoController`/`CicloCultivoService`, `CampaniaService`.
- Superficie/lotes anidados, campaña cerrada, límites de plan, aislamiento por licencia/campaña, edición atómica.

### Ola T4 — Usuarios, licencias y administración
- `UsuarioController`/`UsuarioService`, `LicenciaController`/`LicenciaService`, `AdministradorController`, `BaseController`.
- Roles/claims, asignación de cliente, invalidación de sesión, pagos/licencias, autorización y errores.

### Ola T5 — Reportes
- `ReporteController` y `ReportService`: reporte de campo, cierre, comparativa, cosecha, aplicaciones; filtros, totales, márgenes, permisos y casos sin datos.

### Ola T6 — Servicios legacy con deuda de cobertura
- `ActividadService`, `ServiceBase`, `PdfService`, `AlertasService`, `WhatsAppService`, `CapturaService`, `OpenMeteoService`, `SuscripcionPushService`, `ImportacionMapaService.Parsers`, `CapturaTextoHelper`, `PlanLicenciaLock`, `EfTransactionHelper`, `GenericRepository`.
- Priorizar ramas de negocio/validación/fallback; ramas `IsRelational`/SQL se validan con integración.

### Ola T7 — JS de vistas/components sin tests
- `administradorCore/Licencias/Categorias`, `cicloCultivo`, `configuracion`, `home`, `licencia`, `login`, `usuario`, `reporteAplicaciones`, `reporteCosecha`, `selectorCampania`, `components/*`, `dark-theme`/`theme-init`.
- Tests de helpers puros y contrato de vistas/endpoints/CSP/escape.

### Ola T8 — Integración SQL/RLS y transaccional
- Revisar cobertura combinada unitaria+integración; cubrir ramas `IsRelational`/locks/rollback faltantes y verificar todas las tablas de tenant en `TenantPolicy`.

### Ola T9 — Externos (cuando existan credenciales/ambiente)
- Playwright autenticado (`smoke.spec.ts`, `notificaciones-lluvia.spec.ts`, `test:runtime`).
- D3 sandbox/dispositivo (WhatsApp/IA/Web Push/Resend), UAT con design partners y validación externa APTO.

## 4. Exclusiones permitidas (deben quedar documentadas)

- `AgroForm.Web/Program.cs` y wiring de DI/startup no cubierto por tests unitarios (se valida por build, `StartupHelper`/tests de configuración, smoke runtime y health).
- Vistas Razor generadas (`*.cshtml.g.cs`): se validan por tests JS/estáticos, `security-static` y E2E cuando hay ambiente; no se persigue cobertura de código generado.
- ViewModels/DTOs sin lógica (solo propiedades): no se agregan tests triviales; se cubren indirectamente por controllers/servicios.
- Ramas defensivas inalcanzables por contrato interno (p. ej. null checks tras validación previa) o código legacy sin ruta activa: listar archivo/línea y motivo.
- Ramas SQL/relacionales (`IsRelational`, `UPDLOCK`, `ExecuteUpdate`, reintentos): se cubren en integración, no se duplican con mocks que falseen la semántica.

## 5. Seguimiento

- [x] T0 línea base unitaria medida (86,33 % líneas / 74,46 % ramas; 4300 tests).
- [x] T1 cobertura código nuevo B5/B6/F5 (`OrdenTrabajo*`, `MarcaAsesor*`, `EmailMarcaHelper`, `AlertasService`/`SuscripcionVigenciaService`).
- [x] T2 catálogos/configuración (`Catalogo*`, `Cultivo*`, `EstadoFenologico*`, `ConfiguracionController`, `Moneda*`, `TipoActividad*`).
- [x] T3 estructura de campaña (`Campo*`, `Lote*`, `CicloCultivo*`, `Campania*`).
- [x] T4 usuarios/licencias/administración (`Usuario*`, `Licencia*`, `AdministradorController`, `BaseController`, `AccessController`, `UserContext`).
- [x] T5 reportes (`ReporteController`, `ReportService`, `CierreCampaniaService`, `ExportContableService`, PDFs).
- [x] T6 servicios legacy con deuda (`ActividadService`, `ServiceBase`, `PdfService`, `AlertasService`, `WhatsAppService`, `CapturaService`, `OpenMeteoService`, `SuscripcionPushService`, `ImportacionMapaService.Parsers`, `CapturaTextoHelper`, `PlanLicenciaLock`, `EfTransactionHelper`, `GenericRepository`, `SateliteService`, `AsistenteIAService`, `DocumentoExtraidoService`, etc.).
- [x] T7 JS vistas/components (`administrador*`, `cicloCultivo`, `configuracion`, `home`, `licencia`, `login`, `usuario`, `reporteAplicaciones`, `reporteCosecha`, `selectorCampania`, `components/*`, `dark-theme`/`theme-init`, `site.js`, `layout.js`, scripts globales y vistas pendientes).
- [x] T8 integración SQL/RLS y cobertura combinada (216 tests verdes; cobertura unitaria+integración calculada).
- [ ] T9 externos (bloqueado por credenciales/ambiente: Ola 0 owner/operación, D3 sandbox/dispositivo WhatsApp/IA/Web Push/Resend, F2/F3, F4 ARCA, F6 PWA real, E2E Playwright autenticados, UAT y validación externa APTO).

## 6. Resultado final de la corrida (28/12/2026)

### 6.1 Comandos y resultados reales

- `dotnet build AgroForm.sln --nologo` → **0 errores** (warnings preexistentes de nullable/analyzers).
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --collect:"XPlat Code Coverage" --results-directory TestResults/coverage-cierre-2026-12-28-unit-v5` → **5609/5609** verdes.
  - XML: `TestResults/coverage-cierre-2026-12-28-unit-v5/c9b88a9c-86d2-4b8c-b593-021541a56e85/coverage.cobertura.xml`.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build --collect:"XPlat Code Coverage" --results-directory TestResults/coverage-cierre-2026-12-28-integration-v5` → **216/216** verdes (LocalDB descartable, scripts reales de `Script SQL/`; las corridas v4 previas tuvieron un timeout transitorio de handshake de LocalDB y se reintentaron completas con éxito).
  - XML: `TestResults/coverage-cierre-2026-12-28-integration-v5/e22076a3-8025-4400-b039-345f20ac7930/coverage.cobertura.xml`.
- `npm run test:js` → **946/946**; `npm run typecheck` OK; `node scripts/generate-landing-pricing.cjs --check` OK; `npx playwright test tests/security-static.spec.ts` **6/6**.

### 6.2 Cobertura medida

| Ámbito | Líneas | Ramas |
|---|---:|---:|
| Unitaria (427 archivos, incluye vistas/Program/web models/tests excluidos del denominador de negocio) | 95,34 % (51713/54241) | 85,04 % (16487/19388) |
| Unitaria producción (excluye Views/Program/WebModels/Contracts/wwwroot/tests) | 98,98 % (49154/49663) | 93,58 % (16332/17452) |
| **Combinada unitaria + integración (427 archivos)** | **95,91 % (52020/54241)** | **85,35 % (16548/19388)** |
| **Combinada producción** | **99,59 % (49461/49663)** | **93,93 % (16393/17452)** |

La cobertura combinada producción deja **202 líneas sin cubrir en 53 archivos** (0,41 %), todas inventariadas abajo.

### 6.3 Exclusiones y huecos remanentes justificados

- **Vistas Razor generadas, `AgroForm.Web/Program.cs`, ViewModels/DTOs web sin lógica, contratos e interfaz web:** excluidos del denominador de producción; se validan por `security-static`, tests JS, build y smoke runtime/E2E cuando hay ambiente (criterio 4 de este plan).
- **Ramas SQL/relacionales exclusivas de SQL Server (`IsRelational`, `UPDLOCK/HOLDLOCK`, `CommitAsync/RollbackAsync` con transacción real):** cubiertas en `AgroForm.Tests.Integration` y visibles en la cobertura combinada (p. ej. `EfTransactionHelper`, `PlanLicenciaLock`, `SqlTenantIsolationGuard` probe SQL, `StockService`, `OrdenTrabajoAdjuntoService`, `OperacionIdempotenteService`, `RegistroService`, `ConsumoIA`).
- **Revisión independiente final:** 0 críticos, 0 altos; se cerraron los 2 medios y 3 bajos reportados: test de cancelación durante el loop de `SuscripcionVigenciaService.EnviarEmailsAsync`; desplazamiento de globales también para SuperAdmin con licencia simulada en `CultivoService` (create/update) con test; validación null/vacía/elementos nulos en `UsuarioService.CreateRangeAsync` con tests; umbral del test de timeout de health check ajustado a `OverallTimeoutSeconds + 2`; test de canal no soportado verifica `Estado=Omitida`/`Error` y se eliminó la aserción literal frágil en JS conservando el test funcional del DOM. Segunda verificación del revisor: todos cerrados.
- **Ramas defensivas inalcanzables por contrato interno:** documentadas durante la revisión y los tests:
  - `CapturaBorradorValidador` (reset de `IdCicloCultivo` antes de resolver; ramas que intentan conservar el provisto son inalcanzables) y fallback de unidad preferida no ejercitado.
  - `WhatsAppService.CrearCapturaErrorAsync(previous != null)` y carreras de cola/estado (`613-615`, `651-655`).
  - `ImportacionMapaService.Parsers`: segmentos ZIP vacíos ya filtrados, `default` de tipo shape validado antes, catchers de code pages defensivos.
  - `DocumentoIAProviderService`: `Exito=false` en `ExtraerDesdeTextoConUsoAsync` (siempre `Success` con resultado) y coma antes de punto en regex.
  - `AsistenteIAService` fragmento capturado vacío; `OrdenTrabajoService` fallo de construcción con detalle stock; `ReportService` indicadores “superior/inferior” (promedio general igual al promedio).
  - `CapturaController`/`WhatsAppController`/`HomeController` ramas `AccessViolationException`/`else` muertas por el patrón de rethrow/DI (`HomeController.cs` sólo `else` inalcanzable).
  - `PdfService.ParsearColorHex` catch inalcanzable tras `NormalizarColorHexVisual`; `DataProtectionKeyRingPolicy.VerificarEscritura` catch de escritura (verificado indirectamente por creación del directorio); cierres de `try/catch` de `PeriodicTimer` en background services (requieren tick real de 1–60 min; ramas de cancelación sí cubiertas).
  - Propiedades triviales/auto-properties de modelos sin lógica (`AdjuntoOrdenTrabajo`, `LicenciasCatalogos`, `MarcaClienteAsesor`, `LoteGeometria`, `Fase2Captura`, `Fase2OrdenesTrabajo`, `Fase2Mapas`, `UnidadMedida`, `LaborDTO` auto-properties, `ILabor.EsDolar` default no usado) y líneas de cierre de llaves no ejecutables.
- **Listado completo de las 202 líneas:** `TestResults/coverage-combined-gaps-final.txt` (`WhatsAppService` 34, `ImportacionMapaService.Parsers` 25, `CapturaBorradorValidador` 12, `OrdenTrabajoService` 9, `LaborDTO` 9, `SqlTenantSecurityHealthCheck` 8, `ActividadService` 6, `ReportService` 6, `AppDbContext` 6, controllers/utilities/modelos defensivos y cierres ≤5 cada uno). Ningún hueco restante corresponde a lógica de negocio accionable sin cobertura de test.

### 6.4 Correcciones de producción hechas durante la ola (con test)

- `CultivoService`: no muta cultivos globales al desplazar orden y rechaza update global para no-SuperAdmin.
- `ServiceBase`: validaciones null/vacío en rangos y `OperationResult<T>.ToString` seguro.
- `CicloCultivoService`: campaña activa obligatoria y `DATABASE_ERROR` en update.
- `SuscripcionAvisos`/`SuscripcionVigenciaService`: cancelación propagada correctamente y ramas de vigencia cubiertas.
- `UsuarioService`: invalidación de sesión fail-closed si falla lectura previa; validaciones range.
- `ReportService`: orden por fechas de campaña, WMO 95–99, includes completos de comparativa.
- `ImportacionMapaService.Parsers`: UTF-16 BE con BOM y límite efectivo de 64 campos DBF (contaba sólo columnas reconocidas).
- `OrdenTrabajoService`: edición sin save intermedio y carga de campaña completa.
- `CampaniaService.FinalizarCampaña`: propaga fallo de update.
- Controllers: `AdministradorController` (404/validaciones), `LicenciaController` (null), `UsuarioController`/`BaseController` (auth antes de consultar, cookie una sola emisión), `CatalogoController`/`CultivoController`/`EstadoFenologicoController`/`ConfiguracionController` (autorización en lecturas), `ActividadController.Index` (chequeo de éxito antes de `Data`), `ActividadRapidaViewComponent` (Data null segura), `AccessController.GetTrialLicenseInfo` (vencimiento consistente `<= hoy` con login), `AutomationController.ActualizarDolar` (fallo DolarApi/actualización devuelve 500 en vez de 200 y no llama con null).
- Tests reforzados: PDFs con extracción real de texto, fechas cerca de medianoche robustas, `GetTrialLicenseInfo` límite de hoy, `HealthCheck` timeout acotado no flaky, JS libres de CDN/innerHTML/fetch y tests de contrato de componentes/vistas.

### 6.5 Pendientes fuera del alcance de tests automáticos

Siguen bloqueados por credenciales/ambiente/owner: Ola 0 (P0.1 secreto/key ring, staging/prod, SQL incremental autorizado, MP sandbox, dominio/INPI/Resend, cuentas WhatsApp/IA/VAPID, design partners), D3 (pruebas reales sandbox/dispositivo), F2/F3 (APIs maquinaria/mercados con partner), F4 (ARCA), F6 (PWA/push en dispositivos reales), E2E Playwright autenticados (`smoke.spec.ts`, `notificaciones-lluvia.spec.ts`), UAT con design partners y validación externa independiente final hasta APTO. No se ejecutó `dotnet test AgroForm.sln` ni DDL sobre bases existentes.
