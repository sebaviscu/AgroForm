# Implementación del plan de seguridad — AgroForm (21 de diciembre de 2026)

> Seguimiento de tareas pendientes (DataProtection fail-closed, headers/CSP Report-Only, cuota de tiles, login timing/HMAC constante, script SuperAdmin y CI): ver `docs/seguridad/implementacion-2026-12-22.md`.

Este documento registra lo implementado sobre `plans/plan-seguridad-2026-12-21.md`, los tests agregados y lo que queda pendiente por coordinación manual o por depender de archivos en edición concurrente. No reproduce valores de secretos.

- **Estado:** cambios aplicados en el árbol de trabajo, **sin commitear**, tras revisión de seguridad (`agroform-reviewer`) y corrección de hallazgos Alta/Media/Baja.
- **Fecha:** 21 de diciembre de 2026.
- **Base:** plan `plans/plan-seguridad-2026-12-21.md` y auditoría `docs/seguridad/auditoria-2026-12.md`.
- **Contexto:** el árbol compartido tiene cambios simultáneos de otros agentes en correo/activación, notificaciones/lluvia y satélite/Copernicus. Esta entrega se limitó a archivos disjuntos para no pisar ese trabajo.

## 1. Resumen de tareas del plan

| Tarea | Estado | Resumen |
|---|---|---|
| T0.1 Rotación de secretos | Pendiente manual | Requiere DBA/DevOps y credenciales reales; no se tocaron valores. |
| T0.2 Limpieza del árbol | Implementado | Eliminados `repomix-output.xml` y `debug_log.txt`; `docs/ai/database.md` saneado con placeholders; test de higiene. |
| T0.3 Purga del historial Git | Pendiente manual | Requiere backup espejo, coordinación de clones y autorización explícita. |
| T0.4 Key ring / DataProtection | Parcial / pendiente operativo | Se mantiene la configuración existente; falta ruta absoluta externa, ACL/cifrado y prueba de restore/rotación. |
| T1.1 CSP, SRI y CDN fijas | Pendiente | `_Layout.cshtml` está en edición concurrente y tiene scripts inline/CDNs (`latest` incluido); no se aplicó CSP/SRI en esta entrega. |
| T1.2 API keys por licencia | Parcial | Hotfix de comparación en tiempo constante + rate limit de automatización; falta el esquema de API keys por licencia y scoping satelital. |
| T1.3 Rate limits y cuotas | Parcial | Políticas para reportes, satélite y automatización; clamp de `meses`/`campoId` en lluvia; falta cuota/limpieza de tiles y locks con límite. |
| T1.4 Perímetro HTTP | Parcial | `AllowedHosts` falla cerrado en producción si queda `*`/vacío; CORS localhost solo en Development; falta configurar dominios reales y revisar HSTS/headers/CSP. |
| T1.5 Matrix lecturas sensibles | Parcial / implementado para Licencia | `Licencia.Index` y `GetMyLicencia` restringidos a Administrador/SuperAdmin con matriz de tests; el resto de lecturas de gastos/reportes queda a confirmación de producto. |
| T1.6 XSS residual | Implementado en `layout.js` | Opciones de moneda con DOM seguro; mensajes de simulación vía `mostrarMensaje` (escape HTML); tests JS/E2E estáticos y .NET. |
| T2.1 Simulación SuperAdmin | Implementado y revisado | Guarda originales en sesión y cookie (respaldo ante pérdida de sesión), ignora marcador residual, restaura/elimina claims y limpia sesión; tests de ida/vuelta, simulación superpuesta, pérdida de sesión, legacy y errores. |
| T2.2 Fuente única SuperAdmin | Implementado en código de sesión/login | `Roles.SuperAdmin` como fuente en `AccessController`, `UtilidadService` y `UserContext`; tests de inconsistencias. Queda script/dato de saneamiento de filas históricas. |
| T2.3 System scope / RLS | Implementado y revisado | Restauración de cadena original y `SESSION_CONTEXT` al salir del scope; soporte de conexión abierta/transacción/pool; ante fallo de restauración/reset falla cerrado (lanza o cierra la conexión); tests unitarios e integración. |
| T2.4 Anidación / grants RLS | Parcial | `NestedEntitySanitizer` limpia identidad/licencia/auditoría anidadas, con límites de profundidad/nodos; validación de campaña en `LoteService.CreateRangeAsync` y asignación server-side en `CampaniaController.Update`; tests con `AppDbContext` real. Faltan referencias opcionales y grants RLS por tabla. |
| T2.5 Login/cuentas/sesiones | Parcial | Login normaliza email y no crea cookie sin activación (cambio concurrente); faltan lockout distribuido, MFA/reset y endurecimiento del hash legacy. |
| T3.1 Gates de CI | Parcial | CI suma test estático JS y `npm run test:js`; falta gitleaks full-history (post-purga), pinning de imagen/acciones y gate explícito de vulnerabilidades. |
| T3.2–T3.4 | Parcial / documentado | No se implementaron MFA, auditoría administrativa completa ni runbooks nuevos; este documento cubre la evidencia de cierre parcial. |

## 2. Cambios implementados

### 2.1. Higiene de secretos (T0.2)

- Eliminados del árbol `repomix-output.xml` y `debug_log.txt`.
- `docs/ai/database.md`: la cadena SQL de ejemplo quedó redactada con `[REDACTADO]` en servidor, usuario y contraseña.
- Nuevo `AgroForm.Tests/Security/SecretHygieneTests.cs`: falla si reaparecen los archivos eliminados, si `docs/ai/database.md` contiene credenciales sin redactar o si `appsettings.json` tiene `ClientSecret`/`ApiKey` no vacíos.
- `repomix-output.xml` no se reemplazó por otro snapshot.

### 2.2. Simulación y autorización (T1.5 / T2.1 / T2.2)

- `AgroForm.Web/Controllers/SimulacionController.cs` y `AgroForm.Web/Utilities/UserContext.cs`:
  - `SimularLicencia` guarda siempre el `Licencia`/`Campania` originales (incluido ausente) en sesión y en claims `SimulacionOriginal*` de la cookie; una segunda simulación no pisa el original. Un marcador residual sin simulación activa se descarta y se guarda el estado real actual.
  - `DetenerSimulacion` restaura o elimina claims (sin claims duplicados), limpia sesión/claim `SimulacionActiva` y tolera estado legacy o valor cifrado corrupto. El marcador de sesión aislado no basta para tocar claims propios.
  - Si se pierde la sesión en memoria, `UserContext` usa la marca `SimulacionActiva` de la cookie para mantener la simulación explícita, y `DetenerSimulacion` restaura los originales desde la cookie. `ClearSimulation`/limpieza de usuario normal elimina también `SimulacionOriginalGuardada`.
  - `UpdateClaimsAsync` acepta valores nulos/vacíos y quita los claims correspondientes.
- `AgroForm.Web/Controllers/LicenciaController.cs`: `Index` y `GetMyLicencia` agregan `ValidarAutorizacion(Administrador)` (SuperAdmin sigue pasando por la regla existente).
- `AgroForm.Business/Services/UtilidadService.cs`, `AgroForm.Web/Controllers/AccessController.cs` y `AgroForm.Web/Utilities/UserContext.cs`: el flag histórico `SuperAdmin` ya no salta validaciones de licencia/activación si el rol no es `Roles.SuperAdmin`.
- `AgroForm.Tests/Security/SimulationClaimsTests.cs`, `ReadAuthorizationMatrixTests.cs`, `SuperAdminSourceOfTruthTests.cs`.

### 2.3. API key de automatización (T1.2 hotfix)

- Nuevo `AgroForm.Web/Utilities/ApiKeyComparer.cs`: hashea ambos valores con SHA-256 y compara con `CryptographicOperations.FixedTimeEquals`; rechaza nulos, vacíos y solo espacios; `Fingerprint` genera una huella hex para particionar sin exponer la key.
- `AgroForm.Web/Controllers/AutomationController.cs`: usa el comparador; agrega `[EnableRateLimiting("automation")]`.
- `AgroForm.Tests/Security/ApiKeySecurityTests.cs`: cubre comparador, huella y endpoints con key válida/inválida/vacía/configuración vacía.

### 2.4. Rate limits, inputs costosos y perímetro (T1.3 / T1.4)

- `AgroForm.Web/Program.cs`:
  - Políticas nombradas `reportes` (por usuario/claim, 120/min), `satelite` (600/min) y `automation` (120/min) centralizadas en `AgroForm.Web/Utilities/RateLimitPolicies.cs`; automatización particiona por huella SHA-256 de la API key válida y cae a IP si la key es inválida/ausente o no hay configuración.
  - `UseRateLimiter` se mantiene después de `UseAuthentication`/`UseAuthorization`.
  - `AllowedHosts` falla el arranque en producción si queda `*` o vacío.
  - Fallback CORS a `localhost` queda solo en Development; en producción sin `Cors:AllowedOrigins` CORS queda cerrado.
  - Serilog permite `Information` solo para `TenantSessionContextInterceptor` y el sink de archivo lo incluye, para auditar motivo/ScopeId de los scopes de sistema sin bajar el nivel global de `Warning`.
- `AgroForm.Web/Controllers/ReporteController.cs`, `SateliteController.cs` y `AutomationController.cs`: atributos de rate limit.
- `AgroForm.Web/Controllers/RegistroClimaController.cs`: `GetDatosLluvia` limita `meses` a `[1,120]`, `campoId` a `>= 0` y tiene rate limit `reportes`.
- `AgroForm.Tests/Security/RateLimitAndInputTests.cs` y `WebHardeningSourceTests.cs`: partición, agotamiento de ventana fija, constantes/atributos, orden de middleware, AllowedHosts, CORS y override de logging.

### 2.5. XSS residual y front-end (T1.6)

- `AgroForm.Web/wwwroot/js/layout.js`:
  - El `<option>` de monedas se construye con `$('<option>').val(...).text(...)`; no se interpola HTML crudo.
  - Los mensajes de servidor en `detenerSimulacion` se muestran con `mostrarMensaje` (escape HTML) en lugar de `toastr` directo.
- `AgroForm.Tests.E2E/tests/security-static.spec.ts`: tests estáticos de `layout.js`, `site.js` y scripts versionados.
- `AgroForm.Tests.E2E/js-tests/layout-security.test.cjs`: tests de comportamiento con `vm` y jQuery/DOM simulados (opciones con texto plano, mensajes escapados, CSRF, cancelación).
- `AgroForm.Tests/Security/FrontendSecurityTests.cs`: guardas .NET equivalentes y escape de JSON inline.

### 2.6. Tenancy, system scope y payloads anidados (T2.3 / T2.4)

- `AgroForm.Model/Tenancy/TenantScope.cs`:
  - `CurrentSystemScopeId`, `SystemScopeEnded` y `TenantSystemScopeEndedEventArgs`; scopes de sistema anidados comparten id y notifican solo al cerrar el último.
  - `BeginScope`/`BeginSystemScope` mantienen la semántica existente de restauración.
- `AgroForm.Data/Security/TenantSessionContextInterceptor.cs`:
  - Al entrar en system scope cambia a la cadena de sistema si la conexión está cerrada.
  - Al terminar el scope raíz restaura la cadena original si está cerrada; si está abierta restablece `SESSION_CONTEXT` y deja la cadena pendiente para restaurarla al cerrar o en la próxima apertura.
  - Asocia la transacción activa al comando de `SESSION_CONTEXT`; registra el motivo/scope sin datos sensibles; limpia el estado de conexiones cerradas/dispuestas.
  - **Fail-closed ante errores:** si falla la restauración de cadena al abrir o cerrar, se registra y se lanza `InvalidOperationException` (no se abre con login de sistema); si falla el reset de `SESSION_CONTEXT` con conexión abierta, se cierra la conexión y queda pendiente restaurar la cadena antes de reabrir.
  - En el arranque se le inyecta el `ILogger<TenantSessionContextInterceptor>` para registrar el cierre del scope.
- `AgroForm.Web/Controllers/BaseController.cs` + nuevo `AgroForm.Web/Utilities/NestedEntitySanitizer.cs`:
  - `MapEntradaSegura` limpia `Id`, `IdLicencia` y auditoría en entidades anidadas (por ejemplo `Lote` dentro de `CampoVM`/`CampaniaVM`), con protección de ciclos, tolerancia a getters/colecciones raras y límites fail-closed de profundidad (8) y nodos (500).
- `AgroForm.Business/Services/LoteService.cs` y `AgroForm.Web/Controllers/CampaniaController.cs`: `CreateRangeAsync` valida que el `IdCampania` del lote pertenezca a la licencia activa y `Campania.Update` asigna la campaña destino del registro actualizado (nunca del payload anidado).
- `AgroForm.Business/Services/CampaniaService.cs`: al crear una campaña con lotes anidados reinicia `Id`/`IdCampania` de los lotes para que EF fije la FK y el write guard la licencia.
- Tests:
  - `AgroForm.Tests/Security/TenantScopeLifecycleTests.cs`.
  - `AgroForm.Tests/Security/TenantScopeAccessorEdgeTests.cs`.
  - `AgroForm.Tests/Security/TenantSessionInterceptorEdgeTests.cs`.
  - `AgroForm.Tests.Integration/TenantScopeRestoreTests.cs` (contra SQL Server/LocalDB: conexión abierta, conexión cerrada/reutilizada y transacción abierta).
  - `AgroForm.Tests/Security/NestedMassAssignmentTests.cs`, `NestedTenancyValidationTests.cs` (con `AppDbContext`/write guard reales) y `UserContextSimulationResilienceTests.cs`.

### 2.7. CI

- `.github/workflows/ci.yml`: en el job `e2e-static` se ejecutan `npm run test:js` y `npx playwright test tests/security-static.spec.ts` además de `tsc --noEmit` y `playwright test --list`.

## 3. Verificación ejecutada

Comandos principales (desde la raíz salvo indicación):

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~AgroForm.Tests.Security"
cd AgroForm.Tests.E2E; npm run test:js; npx tsc --noEmit; npx playwright test tests/security-static.spec.ts; npx playwright test --list
```

Resultados (detalle al momento de la entrega):

- **Build:** `dotnet build AgroForm.sln --nologo` → `Compilación correcta`, 0 errores.
- **Tests de seguridad unitarios:** 266/266 correctos (incluye los tests nuevos de esta entrega y los de seguridad concurrentes).
- **Suite unitaria completa:** 1065/1065 correctos (0 fallidos) en la corrida final.
- **Integración SQL/LocalDB:** 39/39 correctos (0 fallidos), incluidos los 3 de `TenantScopeRestoreTests`, `RlsTests` y los tests concurrentes de lluvia/correos/registro.
- **JS:** `npm run test:js` 62/62 correctos (incluye `layout-security.test.cjs` y los tests JS concurrentes); `security-static.spec.ts` 4/4; `tsc --noEmit` y `playwright test --list` (12 tests) sin errores.
- **Cobertura:** ver sección 3.2.

### 3.1. Revisión independiente, hallazgos corregidos y evolución del árbol

Se ejecutó `agroform-reviewer` en modo solo lectura. Hallazgos corregidos antes del cierre:

1. **Alta — marcador residual de simulación:** `ClearSimulation`/limpieza de usuario normal ahora elimina `SimulacionOriginalGuardada`; `SimularLicencia` distingue marcador residual de simulación activa y `DetenerSimulacion` no toca claims si sólo hay marcador residual. Tests en `SimulationClaimsTests` y `UserContextSimulationResilienceTests`.
2. **Alta — pérdida de sesión con claims simulados:** la cookie ahora persiste `SimulacionActiva` y los originales (`SimulacionOriginalLicencia/Campania`); `UserContext` mantiene la simulación si la sesión se pierde y `DetenerSimulacion` restaura desde cookie. Tests de pérdida de sesión, original ausente y segunda simulación tras pérdida de sesión.
3. **Media — fail-open del interceptor:** errores de restauración de cadena ahora lanzan `InvalidOperationException` al abrir/cerrar; error de reset de `SESSION_CONTEXT` con conexión abierta cierra la conexión. Tests de borde actualizados y caso de fallo de cierre.
4. **Media — saneamiento anidado incompleto:** el sanitizador limpia también `Id` anidado y aplica límites de profundidad/nodos; `LoteService.CreateRangeAsync` valida `IdCampania` en la licencia; `CampaniaController.Update` fija la campaña destino y `CampaniaService.CreateAsync` resetea identidad/FK de lotes anidados. Tests con `AppDbContext` real.
5. **Media — rate limit de automatización por IP:** partición ahora por huella SHA-256 de la API key válida; keys inválidas/ausentes comparten partición por IP. Políticas extraídas a `RateLimitPolicies` con tests de partición y agotamiento de cuota (120/600) y guardas estáticas de registro/orden.
6. **Baja — motivo del system scope no auditado:** Serilog ahora permite `Information` solo para `TenantSessionContextInterceptor` y el archivo de logs lo incluye; test estático de configuración.

No se modificaron archivos ajenos para corregir los hallazgos. Durante la ventana de edición concurrente aparecieron fallos transitorios en tests de otros agentes (`ReportServiceTests`, `RegistroClimaServiceTests`, `EmailServiceCoverageTests` y `RegistroFlujoIntegrationTests.cs`); se resolvieron en el árbol al terminar sus cambios y la corrida final quedó verde (1065/1065 unitarios, 39/39 integración). El árbol completo sigue teniendo cambios concurrentes; ver sección 5.

### 3.2. Cobertura del código modificado

Se midió con `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --collect:"XPlat Code Coverage"` y se contrastó con las líneas cambiadas:

- `ApiKeyComparer.cs`: 100% de líneas (12/12).
- `RateLimitPolicies.cs`: 100% de líneas (27/27), incluida partición por key/IP y rechazo al superar el límite de la ventana fija.
- `TenantScope.cs`: 100% de líneas (116/116).
- `SimulacionController.cs`: 161/162 líneas (la única no ejecutable es la llave de cierre de un método).
- `NestedEntitySanitizer.cs`: 100% de líneas (105/105), incluidas profundidad/nodos máximos, ciclos, getters que lanzan y propiedades raras.
- `TenantSessionContextInterceptor.cs`: 225/228 líneas. Quedan la guarda defensiva de reemplazo concurrente de estado (`QuitarEstado` con estado distinto) y `command.Transaction`, esta última cubierta por el test de integración de transacción abierta.
- `BaseController.cs`: líneas cambiadas cubiertas por los tests de `MapEntradaSegura`; el resto del archivo conserva su cobertura previa.
- `LoteService.cs` y `CampaniaController.cs`: líneas nuevas cubiertas por `NestedTenancyValidationTests` y `NestedMassAssignmentTests`; `UserContext.cs`: líneas nuevas (limpieza de marcador y respaldo por claim) cubiertas por `UserContextSimulationResilienceTests`.
- `Program.cs`: es el composition root (arranque/DI/middleware); su cobertura de líneas no se mide con unitarios. Se agregaron guardas estáticas en `WebHardeningSourceTests.cs` para políticas de rate limit, AllowedHosts, CORS y logging del interceptor.
- `layout.js`: comportamiento cubierto con `js-tests/layout-security.test.cjs` (no se instrumenta cobertura JS en el repo).

## 4. Pendientes manuales / fuera de esta entrega

1. **T0.1 Rotación real** de credenciales SQL (`SQL`, `SQLSystem`), `Copernicus:ClientId/ClientSecret`, `Automation:ApiKey`, `DefaultConnection` y perfiles de publicación; invalidar las anteriores fuera del repo.
2. **T0.3 Purga del historial Git** (`repomix-output.xml`, `AgroForm.Web/keys/*`, versiones antiguas de `appsettings*.json`, `docs/ai/database.md`) con backup espejo y coordinación de clones; luego cambiar gitleaks a full-history.
3. **T0.4 Key ring**: ruta absoluta fuera del repo/artefacto, ACL restringida, cifrado o aceptación formal y prueba de rotación/restore.
4. **T1.1 CSP/SRI**: definir CSP (`Report-Only` primero), agregar nonces/hashes a scripts inline, fijar versiones exactas y SRI de jQuery/Bootstrap/toastr/DataTables/SweetAlert/Select2/Choices/Phosphor; el layout está en edición concurrente y sin SRI actualmente.
5. **T1.2 API keys por licencia**: tabla/hash/RLS/rotación, scoping de satélite y automatización por licencia; y rate limit por key/licencia.
6. **T1.3**: cuota/tope de caché de tiles y limpieza programada; caché distribuida para múltiples instancias.
7. **T1.4**: configurar `AllowedHosts` reales por ambiente y `Cors:AllowedOrigins` si aplica; revisar HSTS/headers y cache de estáticos/PWA.
8. **T1.5**: confirmar con Product Owner la matriz de lecturas de gastos/reportes/configuración y cubrirla con tests.
9. **T2.2**: saneamiento de datos históricos `SuperAdmin=1` con rol distinto (script SQL revisado) y ADR/regla documental.
10. **T2.4**: validación de referencias opcionales (`IdCicloCultivo`, cultivos/catálogos) y grants RLS por tabla en lugar de DML global.
11. **T2.5 / T3.2**: lockout distribuido, MFA/reset con tokens de un solo uso, endurecimiento del fallback HMAC, auditoría administrativa y health checks sin detalles.
12. **E2E autenticado**: ejecutar solo en staging con datos semilla y credenciales `AGROFORM_E2E_*`; no apuntar a producción.
13. **Commit/PR**: no se hicieron commits; separar por fases/ramas si corresponde.

## 5. Nota de archivos compartidos

Se editaron mínimamente archivos que también tocaron otros agentes (`AgroForm.Web/Program.cs`, `AccessController.cs`, `AgroForm.Tests/Services/AccessControllerLoginTests.cs`, `_Layout.cshtml` no fue tocado por esta entrega). Los cambios propios fueron integrados sobre el estado vigente del árbol; antes de commitear, revisar el diff completo y coordinar con los cambios de correo/activación, notificaciones/lluvia y satélite/Copernicus.
