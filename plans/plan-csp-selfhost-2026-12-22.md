# Plan de implementación - CSP enforcement + self-hosting de assets

- **Fecha:** 22 de diciembre de 2026
- **Estado:** plan aprobado por pedido del usuario; ejecución en curso.
- **Alcance:** `AgroForm.Web` (vistas Razor, componentes, HTML estático, `wwwroot`, `SecurityHeadersPolicy`), tests unitarios/estáticos y documentación. Sin cambios de backend, SQL, base de datos ni despliegue.
- **Objetivo:** dejar de servir librerías front-end desde CDNs públicas, fijar todas las versiones, eliminar scripts inline y atributos `on*`, y pasar la CSP de `Report-Only` a **enforcement** con `script-src 'self'`.
- **Criterio de salida:** CSP enforce enviada en todas las respuestas; cero referencias a CDN en vistas/HTML/JS/CSS propios; cero `<script>` ejecutables inline y cero atributos `on*`; librerías servidas desde `wwwroot/lib/...` con versiones exactas; build y suites verdes; verificación local de headers y pantallas principales.

## 1. Decisiones y por qué

1. **Self-host en lugar de CDN + SRI.**
   - Elimina la dependencia de terceros en runtime y no requiere mantener hashes SRI ni allowlists de CDNs en la CSP.
   - Permite una CSP más estricta (`script-src 'self'`, `style-src 'self' ...`) sin abrir dominios externos.
   - Las versiones quedan fijadas en la ruta (`~/lib/<paquete>/<version>/...`), igual que los assets locales con `asp-append-version`.
2. **CSP en enforcement (`Content-Security-Policy`) y no `Report-Only`.**
   - El objetivo de seguridad es bloquear ejecución de scripts inyectados; `Report-Only` solo reporta y no protege.
   - Se mantiene `frame-ancestors 'none'`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`, `script-src-attr 'none'`, `connect-src 'self'`, `worker-src 'self'`, `manifest-src 'self'`, `media-src 'self'`.
3. **`style-src 'self' 'unsafe-inline'` se mantiene en esta entrega.**
   - Hoy hay 14 etiquetas `<style>` y ~105 atributos `style` en vistas, además de estilos generados por plugins (Bootstrap, DataTables, Leaflet, etc.).
   - Externalizar todo estilo es una refactorización mayor y no aporta al riesgo principal de XSS por ejecución de scripts. Se documenta como deuda residual explícita y se deja lista para una fase posterior.
4. **Mapas: allowlist mínima de imágenes externas.**
   - Las capas de mapas usan tiles de OpenStreetMap, Esri y Google. No se pueden self-hostear; se permiten solo esos hosts en `img-src` (`'self' data: blob:` + hosts exactos/subdominios necesarios).
5. **Landing/privacidad estáticas.**
   - `wwwroot/index.html` solo tiene JSON-LD inline (no ejecutable) y referencias a Bootstrap/Phosphor; se actualizan a rutas locales. `privacidad.html` solo Bootstrap CSS.
   - La CSP también aplica a estáticos porque el middleware de headers se ejecuta antes de `UseStaticFiles`.
6. **Sin commit ni cambios en archivos concurrentes.**
   - Se preservan los cambios sin commitear del otro agente (`CatalogoService`, `CultivoService`, tests, `Program.cs`, `StartupPolicy`, `LandingPageTests`, entradas de `version.md`). No se hace commit salvo pedido explícito.

## 2. Inventario actual (punto de partida)

### 2.1 Librerías externas y versiones flotantes

| Librería | Versión actual | Problema |
|---|---|---|
| Bootstrap | 5.3.2 y 5.3.3 | Duplicidad de versiones entre layout y vistas de acceso/registro |
| Bootstrap Icons | 1.11.1 | CDN |
| jQuery | 3.7.1 | CDN |
| Toastr | `latest` | Versión flotante |
| DataTables + Buttons | 2.2.2 / 3.2.1 | CDN (versiones fijas) |
| JSZip | 3.10.1 | CDN |
| pdfmake | 0.1.53 | CDN |
| SweetAlert2 | `@11` (flotante) | Versión flotante; además cargado desde dos URLs distintas |
| Select2 | 4.0.13 | CDN |
| Choices.js | sin versión fijada | Versión flotante |
| Phosphor Icons | `@phosphor-icons/web` (sin versión) | Versión flotante; script de unpkg inyecta 6 hojas de estilo desde jsDelivr |
| Leaflet | 1.9.4 | CDN; CSS referencia imágenes relativas |
| Terraformer / WKT parser | 1.0.9 / 1.2.1 | CDN |
| Turf | `@turf/turf@6` (flotante) | Versión flotante |
| ApexCharts | 3.35.0 | CDN |
| Chart.js | 4.4.0 | CDN |
| chartjs-plugin-datalabels | 2.2.0 | CDN |
| XLSX | 0.18.5 | CDN; además dos URLs distintas (jsDelivr/cdnjs) |
| html2canvas | 1.4.1 | CDN; dos URLs distintas |
| jsPDF | 2.5.1 | CDN; dos URLs distintas |

**Archivos con referencias externas:** `Views/Shared/_Layout.cshtml`, `Views/Access/Login.cshtml`, `Views/Administrador/Index.cshtml`, vistas de `Registro`, `Views/Campo/Index.cshtml`, `Views/Gasto/Index.cshtml`, `Views/Reporte/{Aplicaciones,Campo,ComparativaCampos,Cosecha}.cshtml`, `Views/Shared/Components/Lluvia/Default.cshtml`, `Views/Shared/Components/MenuLateral/Default.cshtml`, `wwwroot/index.html`, `wwwroot/privacidad.html`.

### 2.2 Scripts inline y handlers inline

- **15 bloques `<script>` inline** en 11 vistas/componentes:
  - `Views/Shared/_Layout.cshtml` (4): tema inicial, service worker, perfil de usuario, banner de trial.
  - `Views/Access/Login.cshtml` (2).
  - `Views/Administrador/Index.cshtml` (1).
  - `Views/Home/Index.cshtml` (1).
  - `Views/Reporte/{Aplicaciones,Campo,Cosecha}.cshtml` (3).
  - `Views/Shared/Components/{ActividadReciente,CamposActividades,Lluvia,TablaGastos}/Default.cshtml` (4).
- **16 atributos `on*` inline** en 7 vistas:
  - `Views/Licencia/Index.cshtml` (`onclick`).
  - `Views/Reporte/Aplicaciones.cshtml` (3), `Campo.cshtml` (2), `Cosecha.cshtml` (3).
  - `Views/Shared/_Layout.cshtml` (2).
  - `Views/Shared/_MonedaSelector.cshtml` (`onchange`).
  - `Views/Shared/Components/MenuLateral/Default.cshtml` (3).
- `wwwroot/index.html`: 1 `<script type="application/ld+json">` (datos estructurados, no ejecutable).

### 2.3 Estilos inline

- 14 bloques `<style>` y ~105 atributos `style` en las vistas. Se mantienen permitidos con `style-src 'unsafe-inline'` en esta fase (ver decisión 3).

## 3. Inventario objetivo self-host

Todos los archivos se guardan bajo `AgroForm.Web/wwwroot/lib/<paquete>/<version>/...`, con versión exacta y licencia incluida en `wwwroot/lib/README.md`.

| Paquete | Versión a fijar | Archivos principales |
|---|---|---|
| bootstrap | 5.3.3 | `bootstrap.min.css`, `bootstrap.bundle.min.js` |
| bootstrap-icons | 1.11.1 | `bootstrap-icons.min.css`, `fonts/bootstrap-icons.woff2`, `fonts/bootstrap-icons.woff` |
| jquery | 3.7.1 | `jquery.min.js` |
| toastr | 2.1.4 | `toastr.min.css`, `toastr.min.js` |
| datatables | 2.2.2 | `dataTables.min.js`, `dataTables.bootstrap5.min.js`, `dataTables.bootstrap5.min.css` |
| datatables-buttons | 3.2.1 | `dataTables.buttons.min.js`, `buttons.bootstrap5.min.js`, `buttons.bootstrap5.min.css`, `buttons.html5.min.js`, `buttons.print.min.js` |
| jszip | 3.10.1 | `jszip.min.js` |
| pdfmake | 0.3.16 | `pdfmake.min.js`, `vfs_fonts.js` |
| sweetalert2 | 11.26.28 | `sweetalert2.min.css`, `sweetalert2.all.min.js` |
| select2 | 4.0.13 | `select2.min.css`, `select2.min.js` |
| choices.js | 11.2.4 | `choices.min.css`, `choices.min.js` |
| phosphor-icons | 2.1.2 | `style.css` (regular) + `Phosphor.woff2`, `Phosphor.woff` |
| leaflet | 1.9.4 | `leaflet.css`, `leaflet.js`, `images/` (5 PNG) |
| terraformer | 1.0.9 | `terraformer.js` |
| terraformer-wkt-parser | 1.2.1 | `terraformer-wkt-parser.js` |
| turf | 7.5.1 | `turf.min.js` |
| apexcharts | 3.35.0 | `apexcharts.min.js`, `apexcharts.css` |
| chart.js | 4.4.0 | `chart.umd.min.js` |
| chartjs-plugin-datalabels | 2.2.0 | `chartjs-plugin-datalabels.min.js` |
| xlsx | 0.18.5 | `xlsx.full.min.js` |
| html2canvas | 1.4.1 | `html2canvas.min.js` |
| jspdf | 2.5.1 | `jspdf.umd.min.js` |

Notas de empaquetado:
- Bootstrap Icons: el CSS usa `url("fonts/bootstrap-icons.woff2?...")`; se conserva la carpeta `fonts/`.
- Leaflet: el CSS usa `images/layers.png`, `images/marker-icon.png`, etc.; se copian las 5 imágenes.
- Phosphor: hoy solo se usan clases `.ph` (regular); no hay `ph-bold`, `ph-fill`, `ph-light`, `ph-thin` ni `ph-duotone` en el código. Se self-hostea solo el peso regular y se elimina el script de unpkg que cargaba los 6 pesos desde jsDelivr.
- Se copian las licencias o se documentan en `wwwroot/lib/README.md` junto con versión, archivos y URL de origen.

## 4. CSP final propuesta

```text
default-src 'self';
base-uri 'self';
form-action 'self';
frame-ancestors 'none';
object-src 'none';
script-src 'self';
script-src-attr 'none';
style-src 'self' 'unsafe-inline';
img-src 'self' data: blob: https://server.arcgisonline.com https://*.tile.openstreetmap.org https://mt0.google.com https://mt1.google.com https://mt2.google.com https://mt3.google.com;
font-src 'self' data:;
connect-src 'self';
worker-src 'self';
manifest-src 'self';
media-src 'self'
```
(Se envía en una sola línea en el header HTTP `Content-Security-Policy`.)

Cambios respecto de la política actual:
- Se elimina `Content-Security-Policy-Report-Only`.
- `script-src` queda solo `'self'` (sin `'unsafe-inline'`, sin CDNs, sin `'unsafe-eval'`).
- Se agrega `script-src-attr 'none'` para bloquear handlers inline aunque queden por error.
- `style-src` queda `'self' 'unsafe-inline'` (sin CDNs).
- `font-src` queda `'self' data:` (sin CDNs).
- `img-src` restringe `https:` genérico a los hosts de tiles realmente usados.
- Se agrega `form-action 'self'`.

## 5. Plan de cambios por área

### 5.1 Assets self-host
1. Crear `AgroForm.Web/wwwroot/lib/` con la estructura y versiones de la sección 3.
2. Verificar que CSS/JS referencian correctamente fuentes e imágenes relativas.
3. Documentar versiones, origen y licencias en `AgroForm.Web/wwwroot/lib/README.md`.

### 5.2 Vistas y HTML estático
1. Reemplazar todo `<link>`/`<script>` externo por `~/lib/...` (o `/lib/...` en HTML estático) con `asp-append-version="true"` en Razor.
2. Unificar Bootstrap 5.3.3 y las distintas URLs duplicadas de SweetAlert2/XLSX/html2canvas/jsPDF.
3. Reemplazar el script de Phosphor por `<link rel="stylesheet" href="~/lib/phosphor-icons/2.1.2/style.css" asp-append-version="true" />` (y equivalente en HTML estático/standalone).
4. Actualizar `wwwroot/index.html` y `wwwroot/privacidad.html` a rutas locales.

### 5.3 Scripts inline y handlers `on*`
1. `_Layout.cshtml`:
   - Tema inicial → `wwwroot/js/theme-init.js` (script externo local en `<head>`).
   - Service worker, banner de trial y lógica del perfil → `wwwroot/js/layout.js` o archivos externos en `wwwroot/js/`.
   - Pasar `userId` por atributo `data-user-id` (escapado por Razor) en vez de interpolar dentro de JS.
   - Reemplazar `onclick` de botones del layout/perfil/moneda/menú por listeners en JS.
2. Vistas `Access/Login`, `Administrador/Index`, `Home/Index`, `Reporte/{Aplicaciones,Campo,Cosecha}`:
   - Mover scripts inline a `wwwroot/js/views/<vista>.js` (nuevos o existentes) referenciados con `asp-append-version="true"`.
   - Pasar datos del servidor por `data-*` o inputs ocultos, nunca interpolados en JS inline.
   - Reemplazar `onclick` por listeners en los JS de vista.
3. Componentes `ActividadReciente`, `CamposActividades`, `Lluvia`, `TablaGastos`:
   - Mover scripts inline a `wwwroot/js/components/*.js` referenciados con `asp-append-version="true"`.
   - Reemplazar `onclick`/`onchange` en `Licencia/Index`, `_MonedaSelector`, `MenuLateral` y demás vistas.
4. Comportamiento funcional idéntico (mismos endpoints, validaciones y mensajes en español).

### 5.4 Política de headers y tests
1. `AgroForm.Web/Utilities/SecurityHeadersPolicy.cs`:
   - Dejar la CSP enforce de la sección 4; actualizar comentarios explicando decisiones.
2. `AgroForm.Tests/Security/SecurityHeadersPolicyTests.cs`:
   - Validar `Content-Security-Policy` presente, `Report-Only` ausente, `script-src 'self'`, ausencia de `'unsafe-inline'` en `script-src`, `script-src-attr 'none'`, `style-src` permitido, hosts de tiles permitidos y `form-action 'self'`.
3. Nuevo test estático (o ampliación de `FrontendSecurityTests` / `WebHardeningSourceTests`):
   - Fallar si alguna vista/HTML tiene `<script>` ejecutable inline o atributos `on*`.
   - Fallar si alguna vista/HTML referencia scripts/estilos externos (`<script src="http...">`, `<link href="http...">`).
   - Verificar que existan los archivos referenciados bajo `wwwroot/lib` y que las URLs locales usen `asp-append-version` en Razor.
   - Permitir explícitamente el JSON-LD de `index.html` (no ejecutable).
4. `AgroForm.Tests.E2E/tests/security-static.spec.ts`:
   - Agregar/extender guardas estáticas equivalentes para CI E2E (sin CDNs, sin inline scripts/handlers, referencias lib existentes).

### 5.5 Documentación
1. Este plan actualizado al final con checklist, archivos tocados y verificación real.
2. `docs/seguridad/implementacion-2026-12-22.md`: agregar sección de cierre CSP/self-host y deuda residual de `style-src`.
3. `version.md`: nueva entrada al inicio del log con fecha, cambios, archivos y verificación, preservando entradas concurrentes.

## 6. Verificación prevista

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo --filter "FullyQualifiedName~SecurityHeadersPolicyTests|FullyQualifiedName~FrontendSecurityTests|FullyQualifiedName~WebHardeningSourceTests"
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo
cd AgroForm.Tests.E2E
npm run test:js
npx tsc --noEmit
npx playwright test tests/security-static.spec.ts
```

Verificación local adicional:
- Levantar la app en Development y confirmar header `Content-Security-Policy` en `/`, `/Access/Login`, `/privacidad.html` y assets (`/lib/...`).
- Confirmar que `Content-Security-Policy-Report-Only` ya no se envía.
- Smoke con navegador/Playwright sin autenticación sobre landing y login: sin errores de CSP en consola (si el entorno tiene Chromium instalado; si no, verificar HTML/headers y dejar registro).
- Confirmar que el Service Worker/JS local no tienen referencias externas.

## 7. Riesgos y mitigaciones

| Riesgo | Mitigación |
|---|---|
| Alguna librería usa `eval`/`new Function` y CSP estricta la bloquea | Buscar usos en código propio; probar pantallas con Playwright; si una librería lo requiere, documentar y evaluar reemplazo o directiva acotada antes de relajar CSP global. |
| Rutas relativas de fuentes/imágenes en CSS self-host | Copiar `fonts/` de Bootstrap Icons, `images/` de Leaflet y verificar en Network/consola que no haya 404. |
| Handler inline movido deja de ejecutarse | Reemplazar por IDs/data-attributes y listeners; revisar cada vista; tests estáticos impiden que vuelvan a aparecer. |
| Romper páginas standalone (Login, Registro, Administrador) | Actualizar cada vista con su propio set de scripts locales y probar render/consola. |
| Estilos inline siguen permitidos | Deuda residual documentada; no se agrega `unsafe-inline` a scripts. |
| Archivos concurrentes de otro agente | No tocar `CatalogoService`, `CultivoService`, `Program.cs`, `StartupPolicy`, tests ajenos ni entradas de `version.md`; insertar solo lo propio. |

## 8. Checklist de ejecución

- [x] Descargar y ubicar librerías self-host con versiones fijas.
- [x] Crear `wwwroot/lib/README.md` con inventario/licencias.
- [x] Actualizar `index.html` y `privacidad.html`.
- [x] Actualizar `_Layout.cshtml` y vistas de acceso/registro.
- [x] Actualizar `Administrador/Index.cshtml`.
- [x] Actualizar vistas de reportes/campo/gasto/lluvia.
- [x] Externalizar scripts inline y quitar atributos `on*`.
- [x] Actualizar `SecurityHeadersPolicy.cs` a CSP enforce.
- [x] Actualizar tests unitarios y E2E estáticos.
- [x] Actualizar documentación y `version.md`.
- [x] Ejecutar build, tests y verificación local.

## 9. Registro de ejecución y resultados

### 9.1 Decisiones y hallazgos surgidos durante la ejecución

- **DataTables i18n:** los scripts de vista cargaban `//cdn.datatables.net/plug-ins/2.2.2/i18n/es-ES.json` (y `es-AR.json` en `cicloCultivo.js`). Se descargaron a `wwwroot/lib/datatables/2.2.2/i18n/` y se actualizaron las 10 referencias para que `connect-src 'self'` no bloquee las traducciones.
- **JSON de modelos:** los datos de `Aplicaciones.cshtml` y `Cosecha.cshtml` pasaron de `<script>` inline a atributos `data-model` con `System.Text.Json.JsonSerializer.Serialize` (Razor escapa el atributo); los JS de vista los parsean a `window.aplicacionesModel` / `window.rendimientoCosechaModel`.
- **Handlers dinámicos en JS:** además de los `on*` de las vistas, se quitaron handlers inline generados por plantillas JS en `configuracion.js`, `reporteAplicaciones.js`, `reporteCampos.js`, `reporteCosecha.js` y `administradorLicencias.js`, reemplazándolos por `data-action`/`data-page`/`data-sort-key` y delegación de eventos.
- **Validación unobtrusive:** el parcial legado `_ValidationScriptsPartial.cshtml` referenciaba `~/lib/jquery-validation/dist/...`; se self-hostearon `jquery-validation@1.21.0` y `jquery-validation-unobtrusive@4.0.0` y se actualizaron las rutas versionadas.
- **Phosphor Icons:** se self-hostea solo el peso `regular` (`style.css` + fuentes) porque las vistas solo usan `.ph`; el script de unpkg cargaba los 6 pesos desde jsDelivr.
- **ApexCharts CSS:** el componente `Lluvia` tenía un `<head>` dentro del cuerpo con el CSS externo; se movió el CSS local al `<head>` del layout (también usado por `Gasto`).
- **Compatibilidad CSP de Turf/pdfmake:** el smoke en navegador detectó que Turf 6.5.0 y pdfmake 0.1.53 ejecutaban `new Function` al inicializarse (quedaban bloqueados con `script-src 'self'`, sin `unsafe-eval`). Se actualizaron a Turf 7.5.1 y pdfmake 0.3.16 (sin `new Function` en rutas de ejecución y API de promesas en pdfmake), verificados en navegador y con export PDF/Excel de DataTables. `jszip` y `sweetalert2` conservan `new Function` en caminos no usados; el smoke con generación real pasó.

### 9.2 Cierre y verificación (22/12/2026)

- **Build:** `dotnet build AgroForm.sln --nologo --artifacts-path obj\agent-csp-selfhost` → **0 errores** (ruta aislada por builds concurrentes del otro agente; el build normal falló una vez por bloqueo de `obj`).
- **Tests de seguridad enfocados:** `SecurityHeadersPolicyTests`, `CspSelfHostSourceTests`, `XssSourceTests`, `FrontendSecurityTests`, `WebHardeningSourceTests` → **33/33**.
- **Suite unitaria completa:** **1441/1442**; único fallo en `PrecioGranoServiceTests` (código/tests nuevos del agente concurrente, ajeno a esta tarea). `CspSelfHostSourceTests` → **2/2**.
- **E2E estático/JS:** `npm run test:js` → **89/89**; `npx tsc --noEmit` OK; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- **Smoke runtime local (app en Development + Playwright):** header `Content-Security-Policy` enforced en `/`, `/privacidad.html` y `/Access/Login`, sin `Content-Security-Policy-Report-Only`; landing y login sin violaciones CSP ni errores de consola; 0 requests fallidos/4xx; smoke OK de Turf 7.5.1, pdfmake 0.3.16 (`getBlob`), JSZip, SweetAlert2, Select2, DataTables+i18n, Chart.js, ApexCharts, Choices, XLSX, html2canvas y jsPDF; export PDF y Excel de DataTables con descargas reales (PDF 13 KB, XLSX 3,5 KB) sin `unsafe-eval`.
- **Archivos tocados:** `AgroForm.Web/Utilities/SecurityHeadersPolicy.cs`; `AgroForm.Web/wwwroot/lib/**` (nuevo, con `README.md`); `AgroForm.Web/wwwroot/js/{theme-init.js,sw-register.js,layout.js,views/**,components/**}`; vistas/componentes/HTML estático y JS de vistas modificados listados en el diff; `AgroForm.Tests/Security/{SecurityHeadersPolicyTests.cs,CspSelfHostSourceTests.cs,XssSourceTests.cs}`; `AgroForm.Tests.E2E/tests/security-static.spec.ts`; `plans/plan-csp-selfhost-2026-12-22.md`, `docs/seguridad/implementacion-2026-12-22.md`, `AGENTS.md`, `version.md`.
- **Deuda residual:** `style-src` mantiene `'unsafe-inline'` por la cantidad de estilos inline; `xlsx@0.18.5` y `jsPDF@2.5.1` tienen vulnerabilidades conocidas (inventario y recomendación informados aparte; no actualizados en esta tarea). No se hizo commit.
