# AgroForm.Tests.E2E

Suite smoke de Playwright Test para AgroForm. Es una carpeta independiente: no se
agrega a `AgroForm.sln` ni modifica la aplicación.

## Requisitos

- Node.js 22 o superior (el repo se validó con Node 22).
- La aplicación corriendo en `https://localhost:7001` (o en la URL configurada),
  con `ConnectionStrings:SQL` y `ConnectionStrings:SQLSystem` resueltos por
  user-secrets o variables de entorno.
- HTTPS. Las cookies de autenticación, sesión y antiforgery usan
  `SecurePolicy.Always`; contra `http://` el login no persiste.
- Datos de prueba: un usuario de licencia, opcionalmente un SuperAdmin y al
  menos una licencia si se quiere ejecutar la simulación.

### Base local exclusiva de E2E

Para evitar tocar la base de desarrollo, se puede crear una base descartable
`AgroForm_E2E` en LocalDB con logins y RLS propios:

```powershell
pwsh -NoProfile -File scripts/setup-e2e-db.ps1
```

El script crea/actualiza solo `AgroForm_E2E` y logins `agroform_e2e_app`/`agroform_e2e_system`,
siembra una licencia/campaña/campo y usuarios locales de prueba, y escribe
`AgroForm.Web/appsettings.E2E.json` y `TestResults/e2e-local/credentials.json`
(ambos ignorados por Git; no commitear credenciales). Luego se levanta la app con
el perfil E2E:

```powershell
dotnet run --project AgroForm.Web --launch-profile AgroForm-E2E
```

y se ejecutan los escenarios cargando las credenciales locales en
`AGROFORM_E2E_EMAIL/PASSWORD` y `AGROFORM_E2E_SUPERADMIN_EMAIL/PASSWORD`:

```powershell
$c = Get-Content .\TestResults\e2e-local\credentials.json -Raw | ConvertFrom-Json
$env:AGROFORM_E2E_BASE_URL = 'https://localhost:7001'
$env:AGROFORM_E2E_EMAIL = $c.AdminEmail
$env:AGROFORM_E2E_PASSWORD = $c.AdminPassword
$env:AGROFORM_E2E_SUPERADMIN_EMAIL = $c.SuperAdminEmail
$env:AGROFORM_E2E_SUPERADMIN_PASSWORD = $c.SuperAdminPassword
cd AgroForm.Tests.E2E
npm test
```

Instalación:

```powershell
cd AgroForm.Tests.E2E
npm install
npx playwright install chromium
```

## Variables de entorno

| Variable | Uso | Obligatoria |
| --- | --- | --- |
| `AGROFORM_E2E_BASE_URL` | URL base. Default: `https://localhost:7001`. | No |
| `AGROFORM_E2E_EMAIL` | Usuario de licencia para login/Home/CSRF. | Para esos escenarios |
| `AGROFORM_E2E_PASSWORD` | Contraseña del usuario anterior. | Para esos escenarios |
| `AGROFORM_E2E_SUPERADMIN_EMAIL` | SuperAdmin para simulación de licencia. | Para simulación |
| `AGROFORM_E2E_SUPERADMIN_PASSWORD` | Contraseña del SuperAdmin. | Para simulación |

No commitees credenciales. En PowerShell:

```powershell
$env:AGROFORM_E2E_BASE_URL = 'https://localhost:7001'
$env:AGROFORM_E2E_EMAIL = '<usuario-de-licencia>'
$env:AGROFORM_E2E_PASSWORD = '<password>'
$env:AGROFORM_E2E_SUPERADMIN_EMAIL = '<superadmin>'
$env:AGROFORM_E2E_SUPERADMIN_PASSWORD = '<password>'
```

En bash:

```bash
export AGROFORM_E2E_BASE_URL=https://localhost:7001
export AGROFORM_E2E_EMAIL='<usuario-de-licencia>'
export AGROFORM_E2E_PASSWORD='<password>'
```

## Comandos

```powershell
npm test                 # headless, según AGROFORM_E2E_* y el config
npm run test:headed      # con navegador visible
npm run test:list        # lista los escenarios sin ejecutar
npm run test:js          # tests JS sin app (node --test js-tests/*.test.cjs)
npm run test:runtime     # smoke runtime con la app corriendo; sin credenciales
npm run typecheck        # tsc --noEmit
npm run codegen          # abre Playwright codegen en la URL configurada
```

Ejemplo contra otra URL:

```powershell
$env:AGROFORM_E2E_BASE_URL = 'https://staging.example.com'
npm test
```

Para ejecutar solo un escenario:

```powershell
npx playwright test -g "CSRF"
```

## Escenarios

| Test | Qué valida | Se saltea si... |
| --- | --- | --- |
| Login visible / inválido | Formulario visible y mensaje "Email o contraseña incorrectos." | La app no responde |
| Login válido | Cookie `AgroFormAuth` y redirección fuera de `/Access/Login` | Faltan `AGROFORM_E2E_EMAIL/PASSWORD` |
| Home autenticado | `/Home/Index`, sidebar y Dashboard | Faltan credenciales o el usuario es SuperAdmin |
| CSRF | `POST /Simulacion/DetenerSimulacion` sin `X-CSRF-TOKEN` da 400; con token da 200 | Faltan credenciales |
| Simulación | `SimularLicencia`, `GetEstadoSimulacion`, banner en Home y `DetenerSimulacion` | Faltan credenciales de SuperAdmin o no hay licencias |
| Smoke runtime público/CSP | `/health`, páginas públicas, headers CSP, librerías self-host y exportaciones PDF/XLSX | La app no responde (no requiere credenciales) |

La app no responde = el chequeo de `beforeEach` no puede hacer `GET /Access/Login`.
Se imprime un skip con la URL usada.

## Smoke runtime (páginas públicas + librerías bajo CSP)

Requiere la app levantada en `https://localhost:7001` (o `AGROFORM_E2E_BASE_URL`) y no
necesita credenciales. Desde la raíz del repo:

```powershell
npm --prefix AgroForm.Tests.E2E run test:runtime
```

O desde `AgroForm.Tests.E2E`:

```powershell
npm run test:runtime
```

Valida:
- `GET /health`: HTTP 200, cuerpo `Healthy` y respuesta en menos de 5 s (timeout SQL acotado).
- `/`, `/privacidad.html`, `/Access/Login`, `/Access/Registro` y `/Access/ReenviarActivacion`:
  HTTP 200, `Content-Security-Policy` enforced sin `Report-Only`, 0 violaciones CSP,
  sin errores de consola ni requests fallidos/4xx y assets de fuentes/íconos locales.
- Bajo esa misma CSP inyecta las librerías self-host y ejercita Turf, Leaflet, JSZip,
  pdfmake, SweetAlert2, Select2, DataTables+i18n, Chart.js+datalabels, ApexCharts,
  Choices, SheetJS (XLSX), html2canvas, jsPDF, jQuery Validation/Unobtrusive y Toastr.
- Descargas reales: Excel/PDF de DataTables, `XLSX.writeFile` y `jsPDF.save`, verificando
  magic bytes de `.xlsx` (`PK`) y `.pdf` (`%PDF-`).
- Si la app no responde, el test se saltea con un mensaje claro (el CI sigue corriendo
  solo `security-static.spec.ts` y `npm run test:js`).

## CSRF y login

El formulario de login recibe el input `__RequestVerificationToken` del
FormTagHelper de ASP.NET Core. La suite lo lee de la página autenticada y lo usa
en el header `X-CSRF-TOKEN`, que es el nombre configurado en `Program.cs`.
Si una vista no renderizara el token, el helper intenta obtenerlo de
`/Access/AccessDenied`, que es anónima y renderiza el layout compartido con
`@Html.AntiForgeryToken()`.

El escenario CSRF usa `APIRequestContext` (comparte cookies con el navegador)
con `X-Requested-With: XMLHttpRequest`; no dispara la UI de jQuery/SweetAlert.

## Limitaciones

- **No levanta la app.** Hay que ejecutar `dotnet run --project AgroForm.Web`
  (o apuntar `AGROFORM_E2E_BASE_URL` a un entorno ya levantado).
- **No crea datos ni limpia la base.** Solo inicia sesión, consulta licencias y
  simula/detiene una licencia en la sesión del navegador. No la apuntes a
  producción.
- La simulación elige la primera licencia devuelta por
  `/Administrador/GetAll`; si la lista está vacía, el test se saltea.
- El usuario de `AGROFORM_E2E_EMAIL` debe ser de licencia (no SuperAdmin) para
  el escenario de Home. Un SuperAdmin sin licencia simulada es redirigido a
  `/Administrador`.
- El test de credenciales inválidas usa un email único
  `e2e-invalido-<timestamp>@example.invalid` para no bloquear cuentas reales
  por el lockout de 15 minutos. Aun así, no ejecutes el suite en producción sin
  acordarlo: cada corrida genera intentos fallidos de login.
- Un solo worker: la app comparte estado de sesión/simulación y el smoke busca
  ser determinista.
- Screenshots, videos y traces quedan en `test-results/`; el reporte HTML en
  `playwright-report/`. Ambos están ignorados por `.gitignore` local.
- No hay CI ni `webServer` en `playwright.config.ts` todavía. Para CI hace
  falta un SQL Server descartable con datos semilla y un paso que arranque
  Kestrel antes de `npm test`.

## Versionado

El `.gitignore` raíz tiene el patrón `*.e2e`, que en Windows también coincide con
el nombre de esta carpeta (`AgroForm.Tests.E2E`). Por eso `git status` no la
muestra. Para versionarla hay que agregar una excepción en el `.gitignore` raíz
(por ejemplo `!AgroForm.Tests.E2E/`) o usar `git add -f AgroForm.Tests.E2E`.
En esta entrega no se modificó el `.gitignore` raíz.

## Tests de JavaScript (sin app)

No requieren la aplicación levantada ni credenciales:

```powershell
npm run test:js       # node --test js-tests/*.test.cjs
npm run typecheck     # tsc --noEmit
npx playwright test tests/notificaciones-lluvia.spec.ts
```

- `js-tests/notificaciones-core.test.cjs`: prueba con `node:test` el 100% de las
  funciones y ramas de `notificaciones-core.js` (export UMD,
  `normalizarMilimetros`, `validarItemsConfirmacion`,
  `construirPayloadConfirmacion`, `formatearFechaCorta` y `textoBadge`).
- `js-tests/notificaciones-js.test.cjs`: carga `notificaciones.js` en un `vm` con
  jQuery/DOM simulados, el core real y el prefilter real de `site.js`; valida la
  exposición de `window.NotificacionesLluvia`, que no usa `fetch` ni `innerHTML`,
  polling sin solapamiento, foco/visibilidad, cierre de avisos obsoletos,
  autoapertura, `hidden.bs.modal`, “Recordar más tarde”, confirmación (éxito,
  validación y error), descarte con `MarcarLeida` y CSRF, y recuperación ante
  errores de `GetPendientes`/`GetAvisoLluvia`.
- `tests/notificaciones-lluvia.spec.ts`: tests Playwright autocontenidos que
  inyectan `notificaciones-core.js` (y `notificaciones.js` con stubs de
  jQuery/Bootstrap sobre DOM real) en Chromium con `page.setContent`; validan
  lógica pura, fechas sin corrimiento por UTC y el flujo de apertura/confirmación
  de un aviso.

