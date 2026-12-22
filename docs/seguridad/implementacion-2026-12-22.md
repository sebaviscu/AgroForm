# Implementación de seguimiento del plan de seguridad — AgroForm (22 de diciembre de 2026)

Continuación de `docs/seguridad/implementacion-2026-12-21.md`. Se priorizaron tareas pendientes que no requieren rotación real de credenciales, purga destructiva del historial Git ni decisiones de producto/operación externas.

## 1. Tareas avanzadas

| Tarea | Estado | Detalle |
|---|---|---|
| T0.4 DataProtection / key ring | Implementado en código | `DataProtectionKeyRingPolicy` + arranque fail-closed en `Program.cs`; en producción exige ruta absoluta, fuera del content root y escribible. El arranque ya no captura el error y continúa con claves efímeras. |
| T1.1 CSP / headers | Parcial | Headers completos vía `SecurityHeadersPolicy` (`Permissions-Policy`, `Cross-Origin-Opener-Policy`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`) y **CSP en `Content-Security-Policy-Report-Only`** con allowlist inicial. HSTS configurado a 180 días con `IncludeSubDomains` y `Preload=false`. Falta pasar CSP a enforcement, nonces/hashes e integrar SRI/versiones fijas de todos los CDN. |
| T1.3 Rate limits / cuota de tiles | Parcial | `TileCacheQuota` aplica `TileCacheMaxBytes` (default 256 MB) y `TileCacheMaxFiles` (default 50 000), limpia vencidos por TTL y expulsa los más antiguos al superar cuota; si un tile no entra se sirve sin cachear. Corregida la comparación TTL usando hora UTC. Falta límite/caché distribuida para múltiples instancias y cuotas de más endpoints costosos. |
| T1.4 Perímetro HTTP | Parcial | `AllowedHosts` fail-closed y CORS localhost solo Development (entrega anterior); ahora se agregan HSTS/headers/CSP Report-Only y política de caché de estáticos: HTML/landing/manifest/service worker/SEO con `no-cache, must-revalidate`, assets versionados con cache largo. Falta configurar dominios/CORS reales y validar HSTS/headers en staging. |
| T2.2 Fuente única SuperAdmin | Parcial | Script SQL de **solo lectura** `Script SQL/verificar_superadmin_consistencia.sql` para detectar filas con flag/rol inconsistentes (Rol 2 = SuperAdmin) y remediación manual comentada. Falta ejecutarlo sobre datos reales y decidir cada fila con el owner. |
| T2.5 Endurecimiento de login | Parcial | `UsuarioService.ValidateUserAsync` ejecuta PBKDF2 dummy para emails inexistentes; `AccessController.Login` valida siempre la contraseña (incluidos inexistentes e inactivos) antes de responder. Comparación del fallback legacy HMAC con `CryptographicOperations.FixedTimeEquals`. Política de contraseña: mínimo 8 y máximo 128 en `HashPassword`/`UsuarioController`. Falta lockout distribuido, MFA/reset con tokens, retiro gradual del HMAC legacy y política de complejidad. |
| T3.1 CI | Parcial | gitleaks fijado en `zricethezav/gitleaks:v8.30.1` (se verificó que el tag existe en Docker Hub); gate de vulnerabilidades con salida JSON + `jq` que falla ante hallazgos; `dependabot.yml` para GitHub Actions, NuGet y npm. Falta gitleaks full-history (post-purga) y pin por SHA de actions si la política lo exige. |

## 2. Archivos modificados/creados

- DataProtection y perímetro web: `AgroForm.Web/Utilities/DataProtectionKeyRingPolicy.cs` (nuevo), `AgroForm.Web/Utilities/SecurityHeadersPolicy.cs` (nuevo), `AgroForm.Web/Program.cs` (hook mínimo sobre cambios concurrente de landing; se preservaron sus cambios).
- Login/contraseñas: `AgroForm.Business/Services/UsuarioService.cs`, `AgroForm.Web/Controllers/AccessController.cs`, `AgroForm.Web/Controllers/UsuarioController.cs`.
- Tiles: `AgroForm.Business/Utilities/TileCacheQuota.cs` (nuevo), `AgroForm.Business/Contracts/CopernicusConfig.cs`, `AgroForm.Business/Services/SateliteService.cs`.
- SuperAdmin: `Script SQL/verificar_superadmin_consistencia.sql` (nuevo).
- CI: `.github/workflows/ci.yml`, `.github/dependabot.yml` (nuevo).
- Tests nuevos: `AgroForm.Tests/Security/{LoginHardeningTests,DataProtectionKeyRingPolicyTests,SecurityHeadersPolicyTests,TileCacheQuotaTests,SuperAdminConsistencyScriptTests,CiHardeningTests}.cs` y ampliación de `WebHardeningSourceTests.cs`.
- Documentación: `docs/produccion/runbook-despliegue.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md` (entrada de log).

No se tocaron credenciales reales, bases existentes, historial Git ni archivos fuera del alcance. Los cambios concurrentes de otros agentes (landing/Fase 0, catálogo/cultivos y tests asociados) se preservaron sin sobrescribirlos.

## 3. Verificación

Comandos ejecutados (desde la raíz, fecha 2026-12-22):

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~LoginHardeningTests|FullyQualifiedName~DataProtectionKeyRingPolicyTests|FullyQualifiedName~SecurityHeadersPolicyTests|FullyQualifiedName~CiHardeningTests|FullyQualifiedName~SuperAdminConsistencyScriptTests|FullyQualifiedName~AccessControllerLoginTests|FullyQualifiedName~UsuarioServiceTests|FullyQualifiedName~UsuarioEmailConfirmationTests|FullyQualifiedName~WebHardeningSourceTests"
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~AgroForm.Tests.Security|FullyQualifiedName~SateliteServiceTests|FullyQualifiedName~AccessControllerLoginTests|FullyQualifiedName~UsuarioServiceTests"
```

- Build: **0 errores** (advertencias preexistentes de nullable/analyzers y cambios concurrentes).
- Tests enfocados de la entrega: **84/84**; suite de seguridad + servicios de login/satélite: **410/410**.
- Suite unitaria completa: **1327/1327** (0 fallidos).
- Integración SQL/LocalDB: **50/50** (0 fallidos).
- JS: `npm run test:js` **89/89**; `tests/security-static.spec.ts` **4/4**; `tsc --noEmit` OK.
- Gate de vulnerabilidades: `dotnet list AgroForm.sln package --include-transitive --vulnerable --format json` devolvió JSON válido (6 proyectos, sin entradas de vulnerabilidades).
- No se ejecutaron DDL/DML sobre bases existentes, no se rotaron secretos reales y no se reescribió el historial Git (acciones manuales pendientes).

## 4. Pendientes que requieren operación/decisión externa

- **T0.1/T0.3/T0.4 operativo:** rotar credenciales y key ring reales, purgar historial Git, definir ruta externa con ACL/cifrado y probar restore/rotación. El código ya falla cerrado si `DataProtection:KeysPath` no cumple en producción.
- **T1.1:** CSP enforcement y self-host completados (secciones 7 y 8); queda retirar `style-src 'unsafe-inline'`.
- **T1.2:** implementado en sección 11 (API keys por licencia con hash, scoping satelital, rate limit por key y `/satelite/health` limitado).
- **T1.4/T1.5:** dominios/CORS reales, validación staging de headers/HSTS y matriz de lecturas de gastos/reportes/configuración con Product Owner (pendiente).
- **T2.2/T2.4:** T2.2 ejecutado contra la base local (0 inconsistencias); grants RLS por tabla implementados en sección 11; quedan validaciones de referencias opcionales restantes.
- **T2.5:** lockout distribuido, MFA, cambio/reset de contraseña con tokens de un solo uso, retiro del fallback HMAC y política de complejidad.
- **T3.2/T3.3/T3.4:** auditoría administrativa, observabilidad/health detallado, revisión de dependencias (incluidas preview/legacy) y despliegue/rotación documentados; E2E autenticado solo en staging.

## 5. Configuración local en appsettings ignorados por Git (actualización 22/12/2026)

- Los `AgroForm.Web/appsettings*.json` reales ahora están en `.gitignore` y se dejaron de trackear (`git rm --cached`): `appsettings.json`, `appsettings.Development.json` y `appsettings.Production.json` quedan solo en el entorno local/servidor.
- La única plantilla versionada es `AgroForm.Web/appsettings.example.json` (sin secretos ni credenciales reales). Se copia a `appsettings.json` / `appsettings.{Environment}.json` y se completan los valores locales.
- Se migraron los valores activos de `dotnet user-secrets` locales a `AgroForm.Web/appsettings.Development.json` sin imprimirlos: `ConnectionStrings:SQL`/`SQLSystem`, `Copernicus:ClientId`/`ClientSecret` y sección `Automation` con `ApiKey` vacía (pendiente de cargar la key nueva). Se eliminaron las claves migradas y las `SqlLocal:*` obsoletas de user-secrets.
- Verificación: build 0 errores; tests enfocados de higiene/arquitectura/login/key ring 33/33; suite unitaria completa **1329/1329**; en worktree limpio sin appsettings reales el build da 0 errores y pasan 1314/1315 tests (único fallo preexistente de `PublishProfiles_UsanNet10` por la carpeta ignorada de publish profiles en un checkout aislado).

## 6. Cierre de pendientes locales (actualización 22/12/2026)

- `TenancyArchitectureTests.PublishProfiles_UsanNet10` corregido para checkouts limpios: valida los `*.pubxml` presentes sin exigir la carpeta ignorada `AgroForm.Web/Properties/PublishProfiles`.
- Key ring local regenerado: se eliminó `AgroForm.Web/keys` y se inició la app en Development; se generó una clave nueva distinta de la anterior (carpeta ignorada por Git), invalidando cookies/sesiones firmadas con la clave vieja.
- SQL local vuelve a autenticación de Windows (`Trusted_Connection=True`); se eliminaron los perfiles locales `.pubxml.user`.
- Verificación: build 0 errores; `PublishProfiles_UsanNet10` en worktree limpio sin publish profiles **1/1**; suite unitaria completa **1329/1329**.

## 7. CSP enforcement y self-host de librerías (actualización 22/12/2026)

- Se self-hostearon las 22 librerías front-end más `i18n/es-ES.json`/`i18n/es-AR.json` de DataTables y `jquery-validation`/`unobtrusive` en `AgroForm.Web/wwwroot/lib/<paquete>/<version>/`, con versiones exactas y licencias en `wwwroot/lib/README.md`; se eliminaron CDNs de vistas, HTML estático, JS propio y traducciones.
- Todo `<script>` inline ejecutable y atributo `on*` se migró a archivos JS locales y delegación de eventos/data-*; los modelos de `Aplicaciones` y `Cosecha` pasan por `data-model` serializado por Razor. Se actualizó `_ValidationScriptsPartial.cshtml` a las rutas versionadas.
- `SecurityHeadersPolicy` envía `Content-Security-Policy` enforcement (sin `Report-Only`): `script-src 'self'`, `script-src-attr 'none'`, `script-src` sin `unsafe-inline`/`unsafe-eval`, `img-src` acotado a tiles de mapas (ArcGIS/OSM/Google), `font-src 'self' data:`, `connect-src 'self'`, `form-action 'self'`, `base-uri 'self'`, `object-src 'none'`, `frame-ancestors 'none'`. Deuda residual documentada: `style-src 'self' 'unsafe-inline'` por estilos inline.
- Turf se actualizó 6.5.0→7.5.1 y pdfmake 0.1.53→0.3.16 porque las versiones previas usaban `new Function` al inicializarse y quedaban bloqueadas por `script-src 'self'`; se verificó el export PDF/Excel de DataTables en navegador bajo CSP.
- Tests: `SecurityHeadersPolicyTests` valida la CSP enforced; `CspSelfHostSourceTests` bloquea scripts inline, handlers `on*`, CDNs y referencias locales inexistentes; `XssSourceTests` apunta a los componentes movidos a JS; `security-static.spec.ts` agrega guardas equivalentes en E2E.
- Verificación: build aislado **0 errores**; tests de seguridad enfocados **33/33**; suite unitaria **1441/1442** (único fallo ajeno en `PrecioGranoServiceTests` del agente concurrente); `npm run test:js` **89/89**; `tsc --noEmit` OK; `security-static.spec.ts` **6/6**; smoke Playwright local con **0 violaciones CSP**, **0 errores de consola**, **0 requests fallidos** y generación real de PDF/XLSX vía DataTables. Inventario de versiones/vulnerabilidades de librerías quedó pendiente de actualización en tarea aparte (`xlsx@0.18.5` y `jsPDF@2.5.1` tienen vulnerabilidades conocidas). No se hizo commit.

## 8. Actualización completa de dependencias front-end (22/12/2026)

- **Seguridad:** jsPDF 2.5.1→4.2.1 (12 avisos OSV) y XLSX 0.18.5→SheetJS 0.20.3 oficial (2 avisos OSV; npm quedó en 0.18.5). SheetJS se descargó del CDN oficial, con licencia y SHA256 registrados en `wwwroot/lib/README.md`.
- **Parches/minors:** JSZip 3.10.2, jQuery Validation 1.22.1, Bootstrap Icons 1.13.2, Bootstrap 5.3.9, Chart.js 4.6.3, Select2 4.2.0.
- **Mayores validadas:** jQuery 4.1.0, DataTables 3.1.8 + `datatables.net-bs5`, Buttons 4.1.4 + `buttons-bs5`, ApexCharts 8.10.1. DataTables i18n `es-ES`/`es-AR` movido a 3.1.8 y referencias actualizadas.
- **Limpieza:** Terraformer y Terraformer WKT Parser eliminados por no tener uso real; se agregó la carga local de ApexCharts en el componente `Lluvia` (faltaba tras quitar el CDN).
- **Validación:** build aislado 0 errores; tests de seguridad enfocados 33/33; suite unitaria 1488/1488; `npm run test:js` 154/154; `tsc --noEmit` OK; `security-static.spec.ts` 6/6; smoke Playwright CSP/runtime con 0 violaciones, 0 errores de consola, 0 requests fallidos/4xx; smoke de librerías y descargas reales PDF/XLSX de DataTables; jsPDF `addImage/addPage/save`, SheetJS `write/read/writeFile`, DataTables 3 (`DataTable.render.text`, `iterator`, botones/exportaciones), ApexCharts 8 (bar/pie/updateOptions/updateSeries/destroy) y Select2 4.2.0 OK.
- **Pendiente manual:** smoke visual autenticado de los reportes/mapa con usuario local (no hay credenciales E2E en el entorno). NuGet no se tocó en esta ola. No se hizo commit.

## 9. Ola NuGet: actualización de paquetes .NET (22/12/2026)

- Sin vulnerabilidades NuGet reportadas antes/después (`dotnet list AgroForm.sln package --vulnerable --include-transitive` en los 6 proyectos).
- Se actualizaron a la última versión compatible con `net10.0`: EF Core y Microsoft.Extensions 10.0.7→10.0.16; `System.Security.Cryptography.Pkcs` y `Microsoft.Extensions.Logging.Abstractions` 10.0.15→10.0.16; `Microsoft.Extensions.Http.Polly` preview→10.0.16 estable; Mapster/DI 10.0.16; Serilog 4.4.2, Settings.Configuration 10.0.1, Sinks.File 8.0.0; iText7 + adapter 8.0.3→9.8.0; coverlet 10.1.1, Microsoft.NET.Test.Sdk 18.13.0, xunit.runner.visualstudio 4.0.2, Moq 4.21.0. Se eliminó `Portable.BouncyCastle 1.9.0` (sin usos). Se omitieron los saltos a paquetes .NET 11 por target net10.0/CI 10.0.x.
- **Verificación:** build aislado `obj\agent-nuget-update` 0 errores; tests enfocados PDF/seguridad 31/31; suite unitaria completa **1652/1652**; integración SQL 64/67 (3 fallos ajenos en `ReporteCompartidoIntegrationTests` del agente concurrente por conversión `nvarchar`→`varbinary(max)` en su fixture); smoke Playwright de páginas públicas/librerías OK (0 CSP/errores/404) y `/Access/Login` 200. `/health` agota timeout también con el build anterior a NuGet (preexistente, no regresión).
- No se modificó lógica de negocio/SQL ni se hizo commit.

## 10. Validación runtime permanente (22/12/2026)

- Se incorporó `AgroForm.Tests.E2E/tests/runtime-smoke.spec.ts` y el comando `npm run test:runtime` (desde la raíz: `npm --prefix AgroForm.Tests.E2E run test:runtime`) con la app local levantada y sin credenciales.
- Valida páginas públicas (`/`, `/privacidad.html`, `/Access/Login`, `/Access/Registro`, `/Access/ReenviarActivacion`): HTTP 200, CSP enforced sin `Report-Only`, 0 violaciones CSP, 0 errores de consola, 0 requests fallidos/4xx y assets de fuentes/íconos locales.
- Bajo la misma CSP inyecta las librerías self-host y ejercita Turf, Leaflet (incluido marcador/imagen), JSZip, pdfmake, SweetAlert2, Select2, DataTables+i18n, Chart.js+datalabels, ApexCharts (bar/pie), Choices, SheetJS, html2canvas, jsPDF, jQuery Validation/Unobtrusive y Toastr; además valida descargas reales Excel/PDF de DataTables, `XLSX.writeFile` y `jsPDF.save` por magic bytes (`PK`/`%PDF-`).
- Si la app no responde, el test se saltea con mensaje claro; CI sigue ejecutando solo `security-static.spec.ts` y `npm run test:js`.
- Documentado en `AgroForm.Tests.E2E/README.md` y comandos de `AGENTS.md`.
- **Verificación:** `npm run typecheck` OK; `npx playwright test tests/runtime-smoke.spec.ts --list` lista 3 tests; build .NET 10 aislado 0 errores; contra app local en Development `npm run test:runtime` → **3/3** (40 s). Sin commit de cambios ajenos.

## 11. Health check, API keys por licencia y grants RLS por tabla (22/12/2026)

- **`/health`:** la causa del timeout era `AddDbContextCheck`: el primer sondeo construía el modelo EF (~11 s). Se reemplazó por `SqlConnectivityHealthCheck` (conexión SQL directa con `SELECT 1`, timeout de conexión 3 s, timeout total 5 s, sin reintentos de EF ni pool). Medición local: `Healthy` en 1,38 s en frío / 173 ms en caliente; con SQL inaccesible, `503` en 4,69 s. El smoke E2E permanente valida `/health` Healthy en menos de 5 s.
- **T1.2 API keys por licencia:** entidad `ApiKeyLicencia` (`dbo.ApiKeysLicencia`) configurada en `AppDbContext` (tabla, longitudes, índices únicos, FK a `Licencias`); tabla/migración idempotente en `base_datos.sql` y `migracion_2026_12.sql`; RLS estricta (filtro + 3 block predicates) en `rls_multitenancy.sql`. `ApiKeyService`: claves CSPRNG `agf_<16 hex>_<43 base64url>`, se guarda sólo SHA-256, comparación en tiempo constante, la licencia se resuelve desde la clave y debe estar activa/no vencida, estados activa/revocada/expirada, último uso/contador atómico en SQL, creación/listado/revocación/rotación atómicas y auditoría con `ILogger<ApiKeyService>` sólo con prefijo/IdLicencia. `ApiKeyController` (`/ApiKey/Listar|Crear|Revocar|Rotar`) sólo SuperAdmin, API-only, CSRF en escrituras, `Cache-Control: no-store`; `StartupPolicy` permite `/ApiKey` a SuperAdmin sin licencia. `SateliteController` valida API key por licencia, exige que `idLicencia` (si llega) coincida, valida que el lote pertenezca a la licencia de la clave (404 si no), devuelve 503 ante error de auth/DB, ya no acepta `Automation:ApiKey` global, y aplica rate limit por huella de clave completa validada (fallback usuario/IP). `/satelite/health` tiene rate limit propio `satelite-health` (10/min por IP). `Automation:ApiKey` queda sólo para los endpoints globales `/api/automation/*`.
- **T2.4 grants RLS por tabla:** `rls_multitenancy.sql` revoca `SELECT/INSERT/UPDATE/DELETE ON SCHEMA::dbo` para `agroform_app_role` y otorga permisos explícitos por tabla: DML en tablas de tenant/propias, SELECT en `Licencias`, `Monedas`, `TiposActividad`, `UnidadesMedida`, `CamposLaborUnidad*`, SELECT+INSERT en `EmailEnviado`, SELECT en `ApiKeysLicencia`, y DML condicional en `OperacionesIdempotentes` si existe. `LicenciaService`, `MonedaService` y `TipoActividadService` abren scope de sistema en las escrituras de SuperAdmin para que esas tablas globales queden sólo lectura para la app; se conserva `EXECUTE` de esquema para `sp_labores`.
- **T2.2 SuperAdmin:** se ejecutó `Script SQL/verificar_superadmin_consistencia.sql` (sólo lectura) contra `AgroForm` local en `localhost\SQLEXPRESS`: **0 filas inconsistentes** (sin cambios de datos).
- **Tests y verificación:** tras la revisión externa (4 medios y 5 bajos corregidos: licencias inactivas/prueba vencida, auditoría real con `ILogger<ApiKeyService>`, rotación/listado de expiradas, rate limit por huella de key completa, timezone local, 503 vs 401, `Monedas`/`TiposActividad` SELECT-only con system scope e incremento atómico de usos) se validó en worktree limpio del HEAD final: build .NET 10 **0 errores**; suite unitaria **1877/1877**; integración SQL/LocalDB **90/90**; cobertura focalizada sin líneas sin cubrir en `ApiKeyController`, `ApiKeyPrefixRegistry`, `RateLimitPolicies`, `StartupPolicy`, `MonedaService`/`TipoActividadService` y overrides de `LicenciaService`; `ApiKeyService` con rama relacional de `ExecuteUpdateAsync` cubierta por integración (única línea sin cubrir en unitarios: reintento defensivo ante colisión de prefijo de 64 bits); `SqlConnectivityHealthCheck` camino sano cubierto por integración y fallos/cancelación por unitarios. `npm run test:js` **375/375**; `tsc --noEmit` OK; `security-static.spec.ts` **6/6**; `playwright test --list` 19 tests; `npm run test:runtime` **4/4** contra app local en Development. No se ejecutó DDL sobre bases existentes; los cambios concurrentes de la ola 0.3 ya estaban commiteados en `13f5922` y se validaron juntos.