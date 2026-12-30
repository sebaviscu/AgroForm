# Auditoría integral de testing — AgroForm / RindeCampo

- **Fecha:** 29 de diciembre de 2026
- **Alcance:** auditoría de la suite existente (unitarios, integración SQL/RLS, JS y Playwright), corrección de tests defectuosos, ampliación de tests, corrección de bugs reales detectados, mutation testing y validación final.
- **Base:** working tree posterior al commit `654e865` (suite de 5609 unitarios / 216 integración / 946 JS).

## 1. Estado inicial (línea base medida el 29/12/2026)

| Suite | Casos | Resultado | Detalle |
|---|---:|---|---|
| Unitarios (`AgroForm.Tests`) | 5609 | 5609 OK | xUnit + Moq + EF InMemory + coverlet; 270 archivos / 313 clases |
| Integración SQL/RLS (`AgroForm.Tests.Integration`) | 216 | 216 OK | xUnit + SQL Server LocalDB descartable con scripts reales de `Script SQL/`; 47 archivos |
| JavaScript (`AgroForm.Tests.E2E/js-tests`) | 946 | 946 OK | Node test runner (`node --test`), 49 archivos / 174 suites |
| Playwright estático/Chromium sin app | 10 | 10 OK | 6 de `security-static.spec.ts` + 4 de `notificaciones-lluvia.spec.ts` |
| Playwright con app/credenciales | 9 | No ejecutados | 4 `runtime-smoke.spec.ts` + 5 `smoke.spec.ts` requieren app en `https://localhost:7001` (y credenciales los autenticados) |
| Typecheck TS / landing pricing | — | OK | `tsc --noEmit` y `generate-landing-pricing.cjs --check` |

**Cobertura inicial (sólo unitarios, `TestResults/coverage-audit-2026-12-29-unit`):**

- Todos los archivos del denominador (427 archivos, incluye vistas Razor generadas, `Program.cs`, ViewModels web, etc.): **95,34 % líneas** (51.713/54.241) y **85,04 % ramas** (16.487/19.388).
- Producción filtrada (263 archivos de Business/Data/Model/Web sin vistas Razor, `Program.cs`, ViewModels web ni `Business/Contracts`): **98,98 % líneas** (49.154/49.663) y **93,58 % ramas** (16.332/17.452).

**Incidencias de infraestructura en la línea base:** la primera corrida de integración falló 216/216 durante la inicialización del fixture (`IX_indices.sql`, error de transporte de LocalDB) porque otro repositorio (`Trakvia`) estaba ejecutando builds/tests concurrentes sobre la misma instancia de LocalDB. Se reinició LocalDB, se limpiaron bases/logins `AgroForm_Test_*` y se ejecutó la suite serializando colecciones (`TestResults/integration.runsettings`): **216/216 OK**. No fue un fallo de los tests ni del producto.

## 2. Auditoría de calidad de los tests existentes

Análisis estático sobre 4.725 métodos de test unitarios y revisión manual de casos sospechosos:

- **Tests sin aserciones:** 36 métodos no contenían `Assert.*` ni `Verify(...)` textual; se revisaron todos. La mayoría llama a helpers de aserción (`AssertValidationFailureAsync`, `AssertPdfValido`, `AssertForbidden`, etc.) o verifica contratos de “no lanza” (`Record.Exception` implícito) o usa `VerifyNoOtherCalls()`. Se detectaron **2 defectuosos reales**:
  - `PlanLicenciaLockTests.AdquirirAsync_LicenciasDistintas_NoSeBloquean`: no verificaba nada y, si el lock se compartiera por error, el segundo `await` colgaba el worker hasta el timeout de 5 s. **Corregido** con `WaitAsync(10 s)` (el timeout interno de 5 s evita cuelgues; el `WaitAsync` acota el fallo) y aserciones de referencias por recurso.
  - `EmailServiceTests.EnviarActivacionCuentaAsync_FalloDeAuditoriaNoRompeElFlujoOmitido`: no verificaba que el flujo de auditoría se hubiera intentado. **Corregido** con `Verify(RegistrarAsync, Times.Once)`.
- **Aserciones demasiado permisivas:** 131 tests de controller sólo verificaban `Assert.IsType<OkObjectResult>(result)` sin inspeccionar `Value` ni efectos. Se fortalecieron **los 131** (8 en la primera pasada sobre `Actividad`, `CicloCultivo`, `RegistroClima` y `Reporte`, y los 123 restantes en el cierre del 29/12 sobre servicios/seguridad/cartera/operaciones/webhooks) con aserciones de payload (`GenericResponse<T>`, DTOs, anónimos, listas, `Object`) y `Verify`/`VerifyNoOtherCalls` de efectos. Análisis estático final: **0 métodos con `OkObjectResult` sin validar `.Value`/payload**.
- **Tests de controllers con mocks:** los controllers mockean servicios (correcto para unitarios); las reglas reales, transacciones, locks, RLS, FKs e índices se validan en `AgroForm.Tests.Integration` contra SQL Server real, no con InMemory.
- **Determinismo/aislamiento:** no hay `Thread.Sleep`; sólo 10 usos de `Task.Delay`/timeouts acotados en tests de background/IAs/importación justificados por cancelación o espera de ejecución. Las pruebas usan `TimeHelper.GetArgentinaTime()` o fechas explícitas; `ServiceTestBase` recrea la base InMemory por test y limpia en `Dispose`. No se encontraron `catch` que oculten assertions ni tests deshabilitados/comentados.
- **Duplicados:** nombres repetidos entre archivos distintos son contratos CRUD por entidad (`GetByIdAsync_DebeRetornarNotFound...`), no duplicaciones literales. Se verificó que `ImportacionServiceTests` y parsers estén serializados en la colección `ImportacionServiceSerial` (comparten estado estático de locks).
- **Mocks que ocultan errores:** se validó que `PdfService`, `EmailService`, RLS y transacciones críticas tengan tests propios sobre implementación real; los mocks en tests de servicios de orquestación sólo verifican delegación. `ServiceTestBase.PdfServiceMock` devuelve un PDF sintético para orquestación, pero `PdfServiceTests`/`Fase2OrdenTrabajoPdfTests` validan PDFs reales extrayendo texto (iText7).
- **Riesgos residuales:** los dos callbacks HTTP de tests que usaban `.Result` (`Fase2WhatsAppTests`) fueron migrados a `await`; los tests de lock/semáforo tienen `WaitAsync` explícito. Queda como buena práctica usar `MockBehavior.Strict` en mocks nuevos donde no se esperen llamadas no configuradas.

## 3. Tests agregados y corregidos

### Unitarios nuevos (9 casos nuevos)

- `AgroForm.Tests/Security/MercadoPagoWebhookSignatureTests.cs`
  - `TsNumericoFueraDeRango_EsRechazadoSinLanzar` (4 casos `[InlineData]`: `long.MaxValue`, `long.MinValue`, `±999999999999999999`).
  - `FirmaConCaracteresNoHexadecimales_EsRechazada`.
  - `HeaderSinV1ConTsVigente_EsRechazado` (agregado tras el mutation testing para matar el mutante MP-01).
- `AgroForm.Tests/Services/MercadoPagoWebhookControllerTests.cs`
  - `Recibir_TsFueraDeRangoEnFirma_Devuelve401SinLlamarServicio`.
- `AgroForm.Tests/Services/CompraProductoServiceTests.cs`
  - `CreateAsync_FechaRemitoDefault_SePersisteComoNull` (cubre la normalización de `DateOnly` default a `null`).
- `AgroForm.Tests/Services/CierreCampaniaServiceTests.cs`
  - `GenerarReporteCierreAsync_GastosConCostoNull_NoRompeYSumaCero`.

### Tests existentes fortalecidos (sin cambiar contratos)

- `ActividadControllerTests`: `GetRecent` valida `GenericResponse<LaborDTO>`, `Success` e ítem mapeado; `GetBy` valida `Object` y `Verify`.
- `CicloCultivoControllerTests`: `GetAll`, `GetByLote` y `Crear` validan `GenericResponse<CicloCultivoVM>`, lista/objeto mapeado, `Success`, `Id`/`IdLote` y `Verify`.
- `RegistroClimaControllerTests`: `Index` valida modelo (`Campos` con `TODOS` + campo, `Climas` mapeado).
- `ReporteControllerTests`: `GetReporteCampoIntegral` valida `GenericResponse<ReporteCampoIntegralDto>`, `Object` y `Verify`; `CierreCampania` valida `GenericResponse<byte[]>` y bytes devueltos.
- `Fase2ClienteAsesorTests`: altas válidas con nombre duplicado en cliente inactivo/otra licencia ahora verifican persistencia, `IdLicencia` y datos guardados (con system scope para leer ambas licencias).
- `Fase2WhatsAppTests`: `ValidarChallenge` ahora verifica que `SUBSCRIBE` en mayúsculas se rechace (comparación exacta de `subscribe`; cubre el mutante WA-05); los callbacks HTTP usan `async`/`await` en lugar de `.Result`.
- `PlanLicenciaLockTests`, `PlanLicenciaLockCoberturaExtraTests`, `ImportacionServiceTests`: `WaitAsync` con timeout explícito en esperas de locks/semáforos; aserciones faltantes agregadas en `PlanLicenciaLockTests` y `EmailServiceTests`.
- **Cierre de recomendaciones (29/12/2026):** se fortalecieron los 123 tests de controller restantes en 47 archivos de `AgroForm.Tests/Services` y `AgroForm.Tests/Security` (payload/efectos en lugar de sólo tipo de resultado), se agregaron al CI el gate de cobertura combinada y el workflow semanal/manual de mutation testing, y se versionó el arnés dirigido de mutantes.

## 4. Estado final

**Corridas finales (29/12/2026):**

| Suite | Casos | Resultado | Detalle |
|---|---:|---|---|
| Build (`dotnet build AgroForm.sln --nologo`) | - | 0 errores | advertencias preexistentes (nullable/analyzers/obsoletos), sin errores |
| Unitarios (`AgroForm.Tests`) | 5620 | 5620 OK | 2 m 30 s; +11 casos respecto de la línea base (9 de auditoría + 2 de hardening web) |
| Integración SQL/RLS (`AgroForm.Tests.Integration`) | 216 | 216 OK | ejecutada con `TestResults/integration.runsettings` (colecciones serializadas) |
| JavaScript (`npm run test:js`) | 946 | 946 OK | 174 suites, 49 archivos |
| Typecheck TS (`npm run typecheck`) | — | OK | `tsc --noEmit` |
| Landing pricing (`node scripts/generate-landing-pricing.cjs --check`) | — | OK | 5 archivos consistentes |
| Playwright estático/sin app | 10 | 10 OK | 6 de `security-static.spec.ts` + 4 de `notificaciones-lluvia.spec.ts` |
| Playwright completo con app/credenciales | 19 | 19 OK | 4 `notificaciones-lluvia` + 4 `runtime-smoke` + 6 `security-static` + 5 `smoke`; ejecutado contra base local exclusiva `AgroForm_E2E` |
| Mutation testing dirigido | 12 mutantes | 12 muertos (100 %) | 0 supervivientes; `scripts/run-critical-mutants.ps1` |
| Stryker.NET 5.2.0 focalizado | 72 mutantes evaluados | 95,83 % (69 muertos / 3 supervivientes) | `AgroForm.Tests/stryker-config.json` + `mutation.yml`; corrida local exit 0 |

**Cobertura final (medición del 29/12/2026, sólo unitarios, `TestResults/coverage-audit-2026-12-29-unit-final2/…/coverage.cobertura.xml`; los fixes del 30/12 simplificaron `Program.cs` y agregaron 2 tests estáticos sin recalcular el gate):**

- Todos los archivos (427): **95,34 % líneas** (51.724/54.251) y **85,04 % ramas** (16.484/19.384).
- Producción filtrada (263 archivos; excluye vistas Razor, `Program.cs`, ViewModels web y `Business/Contracts`): **98,98 % líneas** (49.165/49.673) y **93,59 % ramas** (16.329/17.448).
- Desglose de producción: Business (sin Contracts) 99,03 % líneas / 94,07 % ramas; Data 99,56 % / 86,28 %; Model 98,52 % / 82,84 %; Web (Controllers/Utilities/Components/Filters) 98,71 % / 92,63 %; Contracts (excluido del denominador de producción) 98,15 % / 94,23 %.

**Cobertura combinada unitarios + integración (`TestResults/coverage-audit-2026-12-29-integration-final/…/coverage.cobertura.xml`):**

- Todos los archivos (427): **95,91 % líneas** (52.031/54.251) y **85,35 % ramas** (16.545/19.384); la integración aporta 307 líneas adicionales.
- Producción (263 archivos): **99,60 % líneas** (49.472/49.673) y **93,94 % ramas** (16.390/17.448). Restan 201 líneas sin cubrir (0,40 %), correspondientes a defensas internas/SQL/errores externos ya inventariadas en `plans/plan-cobertura-tests-2026-12-28.md`.

**Mutation testing focalizado:**

- **Alcance:** 12 mutantes dirigidos en `scripts/run-critical-mutants.ps1`: `MercadoPagoWebhookSignature` (6: validación de `v1` faltante, umbral timestamp ms/segundos, ventana de replay, inversión de comparación temporal, normalización de firma, re-lanzamiento de `ts` fuera de rango), `WhatsAppWebhookSignature` (5: longitud de firma, hex inválido, body nulo, comparación de challenge, modo `subscribe`) y `CierreCampaniaService` (1: `CostoARS.Value` sobre nullable).
- **Primera corrida:** 9 muertos / 2 supervivientes sobre los 11 mutantes de firmas (MP-01: omitir control de `v1` faltante; WA-05: aceptar `SUBSCRIBE` en mayúsculas). Se agregaron `HeaderSinV1ConTsVigente_EsRechazado` y la aserción de `SUBSCRIBE` en `Fase2WhatsAppTests`.
- **Corrida final:** **12/12 mutantes muertos (100 %), 0 supervivientes**. El arnés dirigido muta temporalmente el fuente, recompila `AgroForm.Business`, copia el ensamblado mutado al output de tests (verificando rutas/errores de copia), ejecuta los tests filtrados y restaura el fuente; no queda código mutado en el working tree.
- **CI:** `.github/workflows/mutation.yml` ejecuta Stryker.NET focalizado semanalmente (lunes 06:00 UTC) y por `workflow_dispatch`; `scripts/run-critical-mutants.ps1` queda como chequeo rápido local de los 12 mutantes dirigidos.
- **Stryker.NET 5.2.0 (resuelto el 30/12/2026):** configuración versionada en `AgroForm.Tests/stryker-config.json` con `mutate` enfocado en `MercadoPagoWebhookSignature.cs` y `WhatsAppWebhookSignature.cs`, `test-case-filter` de firmas, `concurrency: 2` y umbrales `high: 90 / low: 70 / break: 90`. La corrida local terminó con **exit 0 y mutation score 95,83 %**: 69 mutantes muertos (30 WhatsApp + 39 Mercado Pago), 3 supervivientes en `MercadoPagoWebhookSignature` y 5 compile errors de mutación descartados por Safe Mode; el filtro `mutate` sí restringió la evaluación (sólo esos archivos tuvieron mutantes Killed/Survived, el resto quedó `Excluded`/`Ignored`). Supervivientes analizados: `continue` de header malformado (línea 28, cubierto ahora con el caso `"ts"` en `HeaderMalFormado_EsRechazado`), y dos comparaciones de borde equivalentes en la práctica (`>` vs `>=` en `10_000_000_000` y en la ventana exacta de 10 minutos, inobservables por el reloj real). Tiempo local de la corrida completa: 31 m 36 s (Stryker compila todo el proyecto antes de filtrar); en CI se dejó timeout de 45 minutos.

## 5. Bugs encontrados

### Bug 1 — Webhook Mercado Pago: `ts` numérico extremo devolvía HTTP 500 en vez de 401

- **Módulo:** `AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs` + `MercadoPagoWebhookController`.
- **Descripción:** `Validar` hacía `long.TryParse(ts)` y luego `DateTimeOffset.FromUnixTimeSeconds/Milliseconds` sin validar rango. Un header `x-signature` con `ts=9223372036854775807` o `ts=-9223372036854775808` lanzaba `ArgumentOutOfRangeException`, que el controller capturaba como error inesperado y respondía 500.
- **Comportamiento actual (antes):** firma inválida con `ts` fuera de rango => excepción no controlada => HTTP 500 + log de error.
- **Comportamiento esperado:** toda firma inválida debe responder HTTP 401 sin procesar el evento y sin excepciones.
- **Impacto:** ruido/abuso de logs y 500 provocable por un request anónimo malicioso; rompe el contrato fail-closed del webhook.
- **Solución aplicada:** captura acotada de `ArgumentOutOfRangeException` en `Validar` devolviendo `false`.
- **Tests que evitan reaparición:** `MercadoPagoWebhookSignatureTests.TsNumericoFueraDeRango_EsRechazadoSinLanzar` y `MercadoPagoWebhookControllerTests.Recibir_TsFueraDeRangoEnFirma_Devuelve401SinLlamarServicio`.

### Bug 2 — Cierre de campaña fallaba si existía un gasto con costo nulo

- **Módulo:** `AgroForm.Business/Services/CierreCampaniaService.cs` (`CalcularDatosGastosAsync`).
- **Descripción:** `Gasto.CostoARS`/`CostoUSD` son `decimal?` (y el alta admite gastos sin costo: `CalcularCostoARS(null)` devuelve `null`). El cierre hacía `gastos.Sum(r => r.CostoARS.Value)` y `CostoUSD.Value`, lanzando `InvalidOperationException` (“Nullable object must have a value”) al generar el reporte de cierre.
- **Comportamiento actual (antes):** cierre de campaña con un gasto sin costo => excepción no controlada => HTTP 500/operación fallida (y no se finaliza correctamente el reporte).
- **Comportamiento esperado:** un gasto sin costo suma 0 en totales y en el JSON por categoría; el cierre debe completarse.
- **Impacto:** bloqueo del cierre de campaña y del PDF/reporte compartido para licencias con gastos legacy o sin costo.
- **Solución aplicada:** `Sum(r => r.CostoARS.GetValueOrDefault())` / `CostoUSD.GetValueOrDefault()` y lo mismo en el agrupado por categoría.
- **Tests que evitan reaparición:** `CierreCampaniaServiceTests.GenerarReporteCierreAsync_GastosConCostoNull_NoRompeYSumaCero`.

### Bug 3 — 404 y `/favicon.ico` devolvían HTTP 500 por doble `UseStatusCodePagesWithReExecute`

- **Módulo:** `AgroForm.Web/Program.cs`.
- **Descripción:** había dos registros de `UseStatusCodePagesWithReExecute` (`/Home/Error` antes de routing y `/404` después de `UseAuthorization`). Un 404 de archivo estático disparaba la re-ejecución fuera del pipeline de autorización y terminaba en `InvalidOperationException: Endpoint HomeController.Error404 contains authorization metadata, but a middleware was not found`, devolviendo 500 en lugar de la página 404.
- **Solución:** un único `UseStatusCodePagesWithReExecute("/404")` antes de `UseRouting`, que re-ejecuta el pipeline completo hasta `HomeController.Error404` (`[AllowAnonymous]`).
- **Verificación:** Playwright MCP sobre `/favicon.ico` y `/ruta-inexistente-404` devuelve HTTP 404 con la vista “Página No Encontrada”; test estático `WebHardeningSourceTests.Program_ReejecutaStatusCodesUnaSolaVezAntesDeRouting`.

### Bug 4 — `ReenviarActivacion` no declaraba favicon local

- **Módulo:** `AgroForm.Web/Views/Registro/ReenviarActivacion.cshtml`.
- **Descripción:** la vista standalone no incluía `<link rel="icon">`, por lo que el navegador pedía `/favicon.ico` y, combinado con el Bug 3, generaba un error de consola/HTTP 500; `runtime-smoke` detecta cualquier respuesta ≥400.
- **Solución:** se agregaron los mismos links de ícono local que usan Login/Registro (`/images/iconos/android-launchericon-192-192.png` y `/images/favicon.ico`).
- **Verificación:** Playwright MCP confirmó `/Access/ReenviarActivacion` con 0 errores de consola; test estático `WebHardeningSourceTests.ReenviarActivacion_DeclaraFaviconLocal`.

## 6. Pendientes (no validables en este entorno)

- **Playwright completo (resuelto el 30/12/2026):** se creó la base local exclusiva `AgroForm_E2E` en `(localdb)\MSSQLLocalDB` con logins/roles RLS dedicados, la app se levanta con `dotnet run --project AgroForm.Web --launch-profile AgroForm-E2E` (usa `AgroForm.Web/appsettings.E2E.json` local ignorado por Git) y `scripts/setup-e2e-db.ps1` recrea la base, aplica `Script SQL/*`, siembra licencia/campaña/campo/usuarios y genera credenciales locales en `TestResults/e2e-local/credentials.json` (ignorado). Verificación real: `/health` Healthy y **19/19 tests Playwright OK**, incluidos los 9 con app/credenciales (`runtime-smoke` + `smoke`). `playwright.config.ts` amplió `actionTimeout` a 20 s para el primer login frío sobre LocalDB. Playwright MCP validó además las páginas públicas sin errores y se corrigieron los bugs 3 y 4.
- D3 sandbox/dispositivo (WhatsApp/IA/Web Push/Resend), APIs maquinaria/mercados, ARCA, PWA real en dispositivo y UAT: bloqueados por credenciales/ambiente del owner (ver `docs/produccion/pendientes-owner-2026-12-28.md`).
- La suite de integración puede ser lenta/inestable si otro proceso usa la misma instancia de LocalDB; se recomienda ejecutarla en CI con SQL Server dedicado (ya configurado en `.github/workflows/ci.yml`) y, en local, de forma serializada.
- No se ejecutó `dotnet test AgroForm.sln` (incluye integración) ni DDL sobre bases existentes.
- **Hallazgos de Playwright MCP (30/12/2026), corregidos:** (1) `Views/Registro/ReenviarActivacion.cshtml` no declaraba favicon local, por lo que el navegador pedía `/favicon.ico` y recibía 500 por el middleware duplicado de status code pages; se agregaron los links de ícono. (2) `Program.cs` registraba `UseStatusCodePagesWithReExecute` dos veces, la segunda después de `UseAuthorization`, lo que rompía la re-ejecución de 404 (`Endpoint ... contains authorization metadata, but a middleware was not found`); se dejó un único middleware `UseStatusCodePagesWithReExecute("/404")` antes de `UseRouting`. Verificado con Playwright MCP: `/Access/ReenviarActivacion` sin errores, `/favicon.ico` y `/ruta-inexistente-404` devuelven la página 404 (HTTP 404) en lugar de 500. Tests agregados en `WebHardeningSourceTests`.

## 7. Recomendaciones

1. **[Completado]** Gate de cobertura combinada en CI (`scripts/verify-combined-coverage.ps1`, umbrales: totales ≥95 % líneas/≥85 % ramas; producción ≥99,5 %/≥93,5 %) y workflow semanal/manual de mutation testing focalizado con Stryker.NET 5.2.0 (`.github/workflows/mutation.yml`, `AgroForm.Tests/stryker-config.json`, `.github/workflows/ci.yml`).
2. **[Completado]** Convertir las aserciones de tipo de resultado restantes: se fortalecieron los 131 tests de controller con validación de `.Value`/payload/efectos; el análisis estático final detecta 0 métodos con `OkObjectResult` sin inspeccionar payload. Mantener `MockBehavior.Strict` en mocks nuevos cuando no se esperen llamadas.
3. **[Completado]** Mantener `ServiceTestBase` con una base InMemory por test y agregar `WaitAsync(10 s)` explícito en `PlanLicenciaLockTests`, `PlanLicenciaLockCoberturaExtraTests` e `ImportacionServiceTests` para evitar cuelgues ante regresiones de locks/semáforos.
4. **[Completado]** Reemplazar `.Result` en los callbacks HTTP de `Fase2WhatsAppTests` por `async`/`await`.
5. **[Pendiente externo]** Antes de desplegar, revisar los pendientes de `docs/produccion/pendientes-owner-2026-12-28.md` (P0.1 secretos/key ring, staging/prod, SQL incremental autorizado, credenciales externas y UAT). Playwright local ya quedó verde con la base E2E exclusiva.

## 8. Comandos de ejecución

```powershell
# Build
dotnet build AgroForm.sln --nologo

# Unitarios
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo

# Integración SQL/RLS (requiere SQL Server / LocalDB)
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo

# Unitarios con cobertura
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --collect:"XPlat Code Coverage" --results-directory TestResults/coverage

# Integración con cobertura (serializada en local)
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --settings TestResults/integration.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults/coverage-integration

# JavaScript (Node test runner)
cd AgroForm.Tests.E2E
npm run test:js
npm run typecheck
node scripts/generate-landing-pricing.cjs --check

# Playwright estático / sin app
npx playwright test tests/security-static.spec.ts
npx playwright test tests/notificaciones-lluvia.spec.ts
npx playwright test --list

# Playwright con app+credenciales (requiere app en https://localhost:7001 y AGROFORM_E2E_*)
npm run test:runtime
npm test

# Gate de cobertura combinada (unitarios + integración)
pwsh -NoProfile -File scripts/verify-combined-coverage.ps1 `
  -UnitCoverageDir TestResults/coverage `
  -IntegrationCoverageDir TestResults/coverage-integration

# Mutation testing focalizado con Stryker.NET (requiere tool instalada)
dotnet tool install --global dotnet-stryker --version 5.2.0
cd AgroForm.Tests
dotnet stryker --config-file stryker-config.json --skip-version-check

# Chequeo rápido local de 12 mutantes dirigidos (firmas + cierre de campaña)
pwsh -NoProfile -File scripts/run-critical-mutants.ps1

# CI: `.github/workflows/ci.yml` corre build, unitarios, integración, cobertura combinada y gitleaks.
# CI: `.github/workflows/mutation.yml` corre el arnés semanalmente y por workflow_dispatch.
```
