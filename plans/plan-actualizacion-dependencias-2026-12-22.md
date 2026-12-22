# Plan de actualización de dependencias front-end

- **Fecha:** 22 de diciembre de 2026
- **Estado:** propuesto; **sin ejecutar**.
- **Alcance:** librerías front-end self-host en `AgroForm.Web/wwwroot/lib/<paquete>/<version>/`, referencias en vistas/HTML/JS, `wwwroot/lib/README.md`, tests estáticos/E2E y smoke de navegador.
- **Fuera de alcance de esta ola:** paquetes NuGet, cambios de backend/SQL, refactor de `style-src` y migraciones mayores de UI (ver secciones 8 y 9).
- **Objetivo:** corregir las librerías con vulnerabilidades conocidas y actualizar las actualizaciones menores/parches de bajo riesgo, sin romper funcionalidad, CSP enforcement, multi-tenancy ni la UI, dejando cada paso verificable y reversible.
- **Regla:** no ejecutar actualizaciones ni commits sin pedido explícito; preservar los cambios concurrentes del otro agente.

## 1. Principios y restricciones

1. **Seguridad primero:** resolver primero las librerías con avisos OSV (`jsPDF` y `XLSX`); después parches/minors; dejar los saltos mayores sin vulnerabilidades para una planificación separada.
2. **Mantener el modelo self-host y CSP enforced:** cada versión nueva se guarda en su carpeta versionada, se actualiza `wwwroot/lib/README.md` y se referencia con `asp-append-version="true"`. No se agrega CDN ni `'unsafe-eval'`; los tests CSP deben seguir verdes.
3. **Un cambio verificable por fase:** no mezclar actualizaciones de riesgo alto con cambios funcionales ni con archivos del otro agente. Validar y, si corresponde, commitear/revertir por fase.
4. **Conservar la versión anterior hasta validar:** copiar la nueva carpeta, cambiar referencias, ejecutar toda la validación de la fase y recién entonces eliminar la carpeta vieja (si el árbol compartido lo permite).
5. **Sin cambios de backend/base:** estas actualizaciones son sólo front-end; no requieren DDL/DML ni despliegue.
6. **Coordinación por árbol compartido:** antes de ejecutar, confirmar que el otro agente terminó o está en un punto estable; usar rama/worktree aislado o stage exclusivo de archivos propios. No tocar `Program.cs`, `StartupPolicy`, servicios, SQL, tests ajenos ni entradas concurrentes de `version.md`.

## 2. Inventario y priorización (auditoría 22/12/2026)

Fuente: npm registry + OSV para las versiones actuales.

### 2.1 Prioridad 1 — Vulnerabilidades conocidas

| Librería | Actual | Última | Hallazgos | Acción propuesta |
|---|---:|---:|---|---|
| **jsPDF** | 2.5.1 | 4.2.1 | 12 avisos OSV: DoS/ReDoS, LFI/path traversal, inyección PDF/objetos, inyección XMP, HTML injection, race condition, DoS por dimensiones BMP/GIF; corregidos hasta 4.2.1 | **Actualizar a 4.2.1 y validar reportes** |
| **XLSX (SheetJS)** | 0.18.5 | 0.18.5 en npm; **0.20.3 oficial SheetJS** | 2 avisos OSV: Prototype Pollution (`CVE-2023-30533`) y ReDoS (`CVE-2024-22363`); npm quedó sin versión corregida | **Actualizar a SheetJS 0.20.3 oficial** (self-host, verificar integridad/licencia) o evaluar reemplazo por ExcelJS si falla compatibilidad |

**Impacto si no se actualizan:** ambas librerías procesan datos de reportes en el navegador; las vulnerabilidades de `jsPDF` incluyen inyección/HTML y DoS, y las de `XLSX` prototype pollution/ReDoS. Aunque el self-host elimina el riesgo de CDN, no corrige el código vulnerable.

### 2.2 Prioridad 2 — Parches/minors de bajo riesgo

| Librería | Actual | Última | Vulnerabilidades OSV | Acción propuesta |
|---|---:|---:|---|---|
| JSZip | 3.10.1 | 3.10.2 | Ninguna | Actualizar patch |
| jquery-validation | 1.21.0 | 1.22.1 | Ninguna | Actualizar minor |
| Bootstrap Icons | 1.11.1 | 1.13.2 | Ninguna | Actualizar minor |
| Bootstrap | 5.3.3 | 5.3.9 | Ninguna | Actualizar minor |
| Chart.js | 4.4.0 | 4.6.3 | Ninguna | Actualizar minor |

### 2.3 Prioridad 3 — Evaluar antes de actualizar / limpieza

| Librería | Actual | Última | Vulnerabilidades OSV | Acción propuesta |
|---|---:|---:|---|---|
| Select2 | 4.0.13 | 4.2.0 | Ninguna | Probar en `ActividadRapida`; actualizar si el smoke pasa, si no mantener 4.0.13 |
| Terraformer | 1.0.9 | 1.0.12 | Ninguna; **deprecado** (`@terraformer/arcgis`) | No hay usos en JS propio (sólo `<script>` en `Campo/Index.cshtml`); confirmar en runtime y **eliminar scripts/carpetas si no se usan** o migrar a `@terraformer/*` |
| terraformer-wkt-parser | 1.2.1 | 1.2.1 | Ninguna; **deprecado** (`@terraformer/wkt`) | Igual que Terraformer; confirmar uso real antes de tocar |

### 2.4 Prioridad 4 — Mayores, diferir (sin vulnerabilidades urgentes)

| Librería | Actual | Última | Motivo para diferir |
|---|---:|---:|---|
| jQuery | 3.7.1 | 4.1.0 | Major con breaking changes; plugins (DataTables/Select2/validation) pueden requerir adaptación |
| DataTables / bs5 | 2.2.2 | 3.1.8 | Salto major; requiere revisar configuración `dom`, API, extensiones |
| DataTables Buttons | 3.2.1 | 4.1.4 | Salto major; hacer junto con DataTables y retestar exportaciones |
| ApexCharts | 3.35.0 | 8.10.1 | Salto de 5 majors; riesgo de cambios de opciones/render; no hay aviso de seguridad |

### 2.5 Ya en la última — sin acción

`pdfmake 0.3.16`, `SweetAlert2 11.26.28`, `Choices.js 11.2.4`, `Phosphor Icons 2.1.2`, `Leaflet 1.9.4`, `Turf 7.5.1`, `chartjs-plugin-datalabels 2.2.0`, `html2canvas 1.4.1`, `jquery-validation-unobtrusive 4.0.0`, `Toastr 2.1.4`.

### 2.6 Nota sobre NuGet

Esta ola no actualiza NuGet. El último gate de CI (`dotnet list package --include-transitive --vulnerable --format json`) no reportó vulnerabilidades en los 6 proyectos. Cuando el otro agente cierre sus cambios de backend, ejecutar `dotnet list AgroForm.sln package --outdated`/`--vulnerable` y armar una ola separada para paquetes NuGet (incluido el preview `Microsoft.Extensions.Http.Polly`).

## 3. Orden de ejecución

Cada paso tiene su propio gate de salida; no avanzar si el gate falla.

### Fase 0 — Preparación y línea base

1. Coordinar con el otro agente / congelar temporalmente la zona a tocar (vistas de reportes, `wwwroot/js/views/reporte*.js`, `wwwroot/lib`, `wwwroot/lib/README.md`, tests de seguridad).
2. Registrar línea base actual:
   - build, tests unitarios, tests de seguridad, E2E estático y smoke runtime (ver sección 4).
   - guardar copia de las vistas/JS que se van a modificar (diff/backup) y de `wwwroot/lib/README.md`.
3. Confirmar que la CSP sigue enforced y que el smoke base pasa sin violaciones.
4. Si se va a commitear por fase, acordar autorización con el usuario.

### Fase 1 — Seguridad: jsPDF 2.5.1 → 4.2.1

1. Descargar `jsPDF 4.2.1` a `wwwroot/lib/jspdf/4.2.1/jspdf.umd.min.js` (verificar URL oficial/versión y licencia).
2. Actualizar referencias en `Views/Reporte/{Aplicaciones,Campo,Cosecha}.cshtml` y `wwwroot/lib/README.md`.
3. Revisar compatibilidad de API usada en `reporteAplicaciones.js`, `reporteCampos.js`, `reporteCosecha.js`:
   - `window.jspdf.jsPDF`, `new jsPDF(...)`, `doc.addImage`, `doc.addPage`, `doc.save`, `doc.output`.
   - Si 4.x cambió algo, adaptar el código mínimo y documentar; **no** volver a versión vulnerable.
4. Validar: smoke de librería, exportaciones PDF de los 3 reportes (descarga real, tamaño > 0, PDF abre, sin errores CSP/consola), build, tests de seguridad y suite completa.
5. Si todo pasa, eliminar carpeta `2.5.1` (después de confirmar que no hay referencias).

### Fase 2 — Seguridad: XLSX 0.18.5 → SheetJS 0.20.3 oficial

1. Descargar desde el CDN oficial de SheetJS (`https://cdn.sheetjs.com/xlsx-0.20.3/package/dist/xlsx.full.min.js`), registrar SHA256 y licencia en `wwwroot/lib/README.md`; no usar mirrors npm no oficiales.
2. Colocar en `wwwroot/lib/xlsx/0.20.3/xlsx.full.min.js` y actualizar referencias en las vistas de reportes y README.
3. Revisar compatibilidad de las APIs usadas:
   - `XLSX.utils.book_new`, `json_to_sheet`, `table_to_book`, `book_append_sheet`, `writeFile`.
   - Si la API cambia o el bundle oficial no es compatible, evaluar ExcelJS como alternativa y replantear alcance antes de romper exportaciones.
4. Validar: smoke de `XLSX.write` y `writeFile`, exportaciones Excel de Aplicaciones/Cosecha/Comparativa y export DataTables (descarga real `.xlsx`, abrir/parsear con SheetJS para verificar hojas y filas, acentos y datos), sin errores CSP/consola.
5. Si todo pasa, eliminar carpeta `0.18.5`.

### Fase 3 — Parches/minors de bajo riesgo

Orden recomendado (uno por uno; validar gate al final de cada uno o como máximo dos relacionados):

1. **JSZip 3.10.1 → 3.10.2** (validar export Excel de DataTables y `JSZip` smoke).
2. **jquery-validation 1.21.0 → 1.22.1** (validar referencias `_ValidationScriptsPartial.cshtml` y carga; si se confirma que ningún formulario lo usa, dejarlo documentado igualmente actualizado).
3. **Bootstrap Icons 1.11.1 → 1.13.2** (copiar `bootstrap-icons.min.css` + `fonts/`; validar fuentes 200 y glifos en Login/Registro).
4. **Bootstrap 5.3.3 → 5.3.9** (copiar CSS/JS; validar navbar/accordion landing, modales/dropdowns/tooltips/tabs/popovers, Admin standalone, Layout; revisar visual).
5. **Chart.js 4.4.0 → 4.6.3** (validar gráficos en Aplicaciones/Campo/Cosecha/Comparativa; probar compatibilidad con `chartjs-plugin-datalabels 2.2.0`).

Para cada paso: actualizar ruta en vistas/HTML/README, ejecutar tests de seguridad + smoke de la librería + smoke de la página afectada y recién luego borrar la versión anterior.

### Fase 4 — Evaluaciones condicionales

1. **Select2 4.0.13 → 4.2.0:** probar `ActividadRapida` (init, búsqueda, selección, destroy) y estilos; si hay regresiones, dejar 4.0.13 documentado (sin vulnerabilidad).
2. **Terraformer / WKT:** verificar en runtime `Campo/Index` que no existan globals usados por `campo.js` ni plugins; si están muertos, quitar `<script>` de la vista, borrar `wwwroot/lib/terraformer` y `wwwroot/lib/terraformer-wkt-parser` y actualizar README. Si algo los usa, no actualizar a versiones deprecadas: migrar a los paquetes mantenidos `@terraformer/arcgis` / `@terraformer/wkt` y validar mapas.

### Fase 5 — Backlog de saltos mayores (no ejecutar en esta ola)

Abrir ítems separados para:
- jQuery 4.1.0 + compatibilidad de plugins.
- DataTables 3.1.8 + Buttons 4.1.4.
- ApexCharts 8.10.1.
- Reemplazo de `style-src 'unsafe-inline'` si se quiere CSP también estricta en estilos.

## 4. Estrategia de validación

### 4.1 Puertas automáticas (todas las fases)

```powershell
# Desde la raíz del repo (usar --artifacts-path dentro del repo si hay builds concurrentes)
dotnet build AgroForm.sln --nologo

# Seguridad/CSP estática (debe seguir 100% verde)
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo `
  --filter "FullyQualifiedName~SecurityHeadersPolicyTests|FullyQualifiedName~CspSelfHostSourceTests|FullyQualifiedName~XssSourceTests|FullyQualifiedName~FrontendSecurityTests|FullyQualifiedName~WebHardeningSourceTests"

# Suite completa (reportar cualquier fallo ajeno del agente concurrente sin tocarlo)
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --no-build --nologo

# E2E estático y JS
cd AgroForm.Tests.E2E
npm run test:js
npx tsc --noEmit
npx playwright test tests/security-static.spec.ts
```

**Criterio de bloqueo:**
- Cualquier error de compilación o fallo en tests de seguridad/CSP.
- Referencia faltante en `CspSelfHostSourceTests`/`security-static.spec.ts`.
- Regresión en `security-static.spec.ts` (CDNs, inline scripts, `on*`, assets inexistentes).
- Fallo en la suite completa que no sea un fallo ajeno preexistente identificado y documentado.

### 4.2 Validación de headers y runtime (Playwright local)

Levantar la app en Development (idealmente desde una build aislada si el otro agente está compilando) y ejecutar un smoke con Chromium:

1. **Headers:** `/`, `/privacidad.html` y `/Access/Login` devuelven `Content-Security-Policy` enforced, sin `Content-Security-Policy-Report-Only`.
2. **Carga pública:** landing y login sin violaciones `securitypolicyviolation`, sin errores de consola, sin requests fallidos ni respuestas >=400; fuentes/íconos desde `wwwroot/lib` cargan 200.
3. **Smoke de librerías bajo CSP** (en una página con CSP enforced, inyectando scripts self-host):
   - Turf: `polygon`, `area`, `length`.
   - pdfmake: `createPdf(...).getBlob()` y métodos `download/open/print`.
   - JSZip: generar zip; SweetAlert2: `Swal.fire`/cierre; Select2: init/destroy; Choices: init/destroy.
   - DataTables: init con `language.url` local (`/lib/datatables/.../i18n/es-ES.json`), paginación y búsqueda; export **PDF** y **Excel** con descargas reales (verificar `%PDF-` y `.xlsx` no vacío).
   - Chart.js: crear/destruir chart; ApexCharts: render/destruir; XLSX: generar workbook/hoja; html2canvas: capturar nodo; jsPDF: `new jsPDF`, `addImage`, `save` y PDF válido.
   - Confirmar **0 `securitypolicyviolation`** y ausencia de `new Function`/`eval` ejecutados en carga.
4. **Validación autenticada de reportes** (cuando haya `AGROFORM_E2E_*` o sesión local; nunca pedir/pegar contraseñas en el chat):
   - Reporte Aplicaciones: generar datos, exportar PDF y Excel; verificar descarga, apertura/parseo y que no haya errores de consola/CSP.
   - Reporte Campo: mapa (tiles permitidos), ayuda, export PDF con imágenes de tabs; verificar polígono/área/perímetro Turf.
   - Reporte Cosecha: export PDF y Excel con hojas KPIs/Rankings.
   - Comparativa Campos: export Excel.
   - Si no hay credenciales automatizadas, documentar smoke manual con checklist y que el usuario valide login/reportes en local.

### 4.3 Matriz específica por actualización

| Cambio | Validación específica | Señal de éxito |
|---|---|---|
| jsPDF 4.2.1 | Export PDF en Aplicaciones, Campo y Cosecha; `addImage`/`save` | PDFs descargan, abren y contienen páginas/imágenes; 0 CSP/errores |
| XLSX 0.20.3 | Export Excel en Aplicaciones, Cosecha, Comparativa y DataTables | `.xlsx` descarga y se parsea con SheetJS; hojas/filas/acentos correctos |
| JSZip 3.10.2 | Export Excel DataTables y smoke JSZip | Zip/XLSX no vacío y válido |
| jquery-validation 1.22.1 | Carga de `_ValidationScriptsPartial`/validación unobtrusive | Sin 404/errores; referencias locales resueltas |
| Bootstrap Icons 1.13.2 | Login/Registro/Admin/Layout | Fuentes 200; iconos visibles |
| Bootstrap 5.3.9 | Landing, Login, Registro, Layout, Admin | Componentes interactivos funcionan; sin cambios de CSP; revisión visual básica |
| Chart.js 4.6.3 | Gráficos de reportes | Charts renderizan; datalabels OK; sin errores |
| Select2 4.2.0 | `ActividadRapida` | Init/búsqueda/destroy; estilos correctos; si falla, diferir |
| Terraformer/WKT | `Campo/Index` | Si no hay uso, página sin errores y sin scripts muertos; si se migra, mapa/área OK |

### 4.4 Criterio de aceptación

Una fase se considera cerrada cuando: build 0 errores; tests de seguridad/CSP 100%; suite completa sin regresiones propias; E2E estática verde; smoke runtime con 0 violaciones CSP/errores/404; validación específica de la tabla 4.3 aprobada; `wwwroot/lib/README.md` actualizado con versión, origen y licencia; y `version.md`/`docs/seguridad/implementacion-2026-12-22.md` registran el cambio y los resultados reales.

## 5. Riesgos y mitigaciones

| Riesgo | Mitigación |
|---|---|
| jsPDF 4.x cambia API o layout de PDF | Probar las 3 exportaciones antes de borrar 2.5.1; adaptar sólo lo necesario; conservar backup/versión anterior hasta validar |
| XLSX 0.20.3 fuera de npm / cadena de suministro | Descargar del CDN oficial de SheetJS, registrar URL/SHA256/licencia, revisar que el bundle no requiera `unsafe-eval`; si no convence, evaluar ExcelJS |
| Librería nueva introduce `eval`/`new Function` y CSP bloquea | Repetir smoke en navegador con `securitypolicyviolation`; no agregar `'unsafe-eval'`; si falla, no actualizar o buscar alternativa |
| Bootstrap 5.3.9 cambia estilos/comportamiento | Revisión visual de componentes principales y Admin standalone; actualización independiente para poder revertir |
| Conflicto con el otro agente en reportes/JS/vistas | Coordinar antes, trabajar en worktree/rama aislada o stage exclusivo; no sobrescribir cambios ajenos; correr tests al final con árbol actual |
| Locks de build concurrentes | Usar `--artifacts-path` dentro del repo para builds/tests aislados; borrar el directorio temporal al terminar |
| Rollback de assets self-host | No borrar carpetas viejas hasta validar; volver referencias a la versión anterior y actualizar README; no hay migraciones de DB |

## 6. Entregables por fase

- Nueva carpeta `wwwroot/lib/<paquete>/<nueva-versión>/`.
- Vistas/HTML/JS referenciando la nueva ruta (con `asp-append-version` en Razor).
- `wwwroot/lib/README.md` actualizado (versión, licencia, origen, SHA256 para descargas fuera de npm).
- `version.md` con entrada al inicio del log (fecha, qué se hizo, archivos, verificación real).
- `docs/seguridad/implementacion-2026-12-22.md` con sección de actualización y riesgos residuales.
- Sin cambios en SQL/backend; sin commit salvo pedido explícito.

## 7. Orden resumido (checklist de ejecución)

- [x] Fase 0: coordinar árbol, línea base y backups.
- [x] Fase 1: jsPDF 2.5.1 → 4.2.1 + validación PDF.
- [x] Fase 2: XLSX 0.18.5 → SheetJS 0.20.3 + validación Excel.
- [x] Fase 3.1: JSZip 3.10.2.
- [x] Fase 3.2: jquery-validation 1.22.1.
- [x] Fase 3.3: Bootstrap Icons 1.13.2.
- [x] Fase 3.4: Bootstrap 5.3.9.
- [x] Fase 3.5: Chart.js 4.6.3.
- [x] Fase 4.1: Select2 4.2.0 actualizado y validado.
- [x] Fase 4.2: Terraformer y WKT eliminados (sin usos reales).
- [x] Fase 5: jQuery 4.1.0, DataTables 3.1.8/Buttons 4.1.4 y ApexCharts 8.10.1 ejecutados con smoke OK.
- [x] Actualizar docs/version.md por cada fase ejecutada.

## 8. Ejecución completa (22/12/2026)

Se ejecutaron todas las fases, incluidas las actualizaciones mayores que el plan inicialmente difería. Versiones finales self-host:

- jsPDF 4.2.1; SheetJS XLSX 0.20.3 (oficial, SHA256 registrado); JSZip 3.10.2; jQuery Validation 1.22.1; Bootstrap Icons 1.13.2; Bootstrap 5.3.9; Chart.js 4.6.3; Select2 4.2.0.
- jQuery 4.1.0; DataTables 3.1.8 + `datatables.net-bs5` 3.1.8; DataTables Buttons 4.1.4 + `buttons-bs5` 4.1.4; ApexCharts 8.10.1.
- Sin cambios: pdfmake 0.3.16, SweetAlert2 11.26.28, Choices.js 11.2.4, Phosphor Icons 2.1.2, Leaflet 1.9.4, Turf 7.5.1, chartjs-plugin-datalabels 2.2.0, html2canvas 1.4.1, unobtrusive 4.0.0, Toastr 2.1.4.
- Terraformer 1.0.9 y Terraformer WKT Parser 1.2.1 eliminados (no tenían uso real). Se movieron `i18n/es-ES.json` y `es-AR.json` a DataTables 3.1.8 y se actualizaron las 10 referencias JS.
- Se agregó la carga local de ApexCharts 8.10.1 en el componente `Lluvia` (faltaba al quitar el CDN en la tarea CSP anterior).

**Validación de fases:**
- jsPDF 4.2.1: API `window.jspdf.jsPDF`, `addImage`, `addPage`, `output('blob')` y `save` con descarga real, 0 violaciones CSP.
- SheetJS 0.20.3: `json_to_sheet`, `write`, `read`, `writeFile` con acentos, descarga `.xlsx` real y SHA256 `CC015130...`.
- JSZip 3.10.2, Chart.js 4.6.3 + datalabels, Select2 4.2.0, jQuery Validation 1.22.1, unobtrusive y Toastr 2.1.4: smoke OK bajo CSP.
- Mayores: jQuery 4.1.0 + DataTables 3.1.8 + Buttons 4.1.4 (incluye `DataTable.render.text()`, `$.fn.dataTable.tables({api:true}).iterator`, configuración compleja `dom`/`buttons`, exportaciones PDF/XLSX reales), ApexCharts 8.10.1 (bar/pie, `updateOptions`, `updateSeries`, `destroy`), Select2 y validación: OK, 0 CSP/errores/404.

**Verificación final:** build aislado `obj\agent-deps-update` → 0 errores; tests de seguridad enfocados 33/33; suite unitaria completa 1488/1488; `npm run test:js` 154/154; `tsc --noEmit` OK; `security-static.spec.ts` 6/6; smoke Playwright local de `/`, `/privacidad.html`, `/Access/Login`, `/Access/Registro` y `/Access/ReenviarActivacion` (0 violaciones CSP, 0 errores de consola, 0 requests fallidos/4xx) y exports DataTables OK. El smoke visual autenticado de reportes/mapa queda como verificación manual con usuario local (no hay credenciales E2E automatizadas). No se tocaron NuGet ni SQL; no se hizo commit.

## 9. Ola 2 — Actualización de paquetes NuGet (22/12/2026)

- **Auditoría:** `dotnet list AgroForm.sln package --vulnerable --include-transitive` → 0 paquetes vulnerables en los 6 proyectos, antes y después. Se actualizaron solo versiones compatibles con `net10.0` (CI usa .NET 10.0.x); se omitieron los saltos a paquetes 11.0.1 de .NET 11 y `Serilog.AspNetCore` 11 (se mantiene 10.0.0, última de la rama 10).
- **Paquetes actualizados:**
  - EF Core / Microsoft.Extensions 10.0.7 → 10.0.16 en Data, Model, Tests, Integration y Web (EF Core, SqlServer, Tools, InMemory, Abstractions, Components, Configuration, DI, HealthChecks EF).
  - `System.Security.Cryptography.Pkcs` 10.0.15 → 10.0.16 (Business, Data, Web); `Microsoft.Extensions.Logging.Abstractions` 10.0.15 → 10.0.16 (Integration).
  - `Microsoft.Extensions.Http.Polly` `10.0.0-preview.3.25172.1` → `10.0.16` estable (Web).
  - Mapster / Mapster.DependencyInjection 10.0.7 → 10.0.16; Serilog 4.3.1 → 4.4.2; Serilog.Settings.Configuration 10.0.0 → 10.0.1; Serilog.Sinks.File 7.0.0 → 8.0.0.
  - iText7 / `itext7.bouncy-castle-adapter` 8.0.3 → 9.8.0.
  - Tooling de tests: coverlet.collector 6.0.4 → 10.1.1; Microsoft.NET.Test.Sdk 17.14.1 → 18.13.0; xunit.runner.visualstudio 3.1.4 → 4.0.2; Moq 4.20.72 → 4.21.0.
  - Eliminada la referencia directa `Portable.BouncyCastle 1.9.0` (sin usos en código; BouncyCastle.Cryptography 2.7.0 se mantiene).
- **Verificación:** build aislado `obj\agent-nuget-update` → 0 errores (restauración de los 6 proyectos OK); tests enfocados PDF/seguridad 31/31; suite unitaria completa **1652/1652**; integración SQL 64/67 con 3 fallos ajenos en `ReporteCompartidoIntegrationTests` (fixture nuevo del otro agente: “Implicit conversion from data type nvarchar to varbinary(max)” en `InsertarMarcaAsync`); `/health` agota timeout tanto en build nuevo como en el build anterior a NuGet (comportamiento preexistente, no regresión de paquetes); `/Access/Login` 200 y smoke Playwright de páginas públicas/librerías OK con 0 violaciones CSP, 0 errores de consola y 0 requests fallidos/4xx.
- **Archivos tocados:** `AgroForm.Business/AgroForm.Business.csproj`, `AgroForm.Data/AgroForm.Data.csproj`, `AgroForm.Model/AgroForm.Model.csproj`, `AgroForm.Tests/AgroForm.Tests.csproj`, `AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj`, `AgroForm.Web/AgroForm.Web.csproj`, `plans/plan-actualizacion-dependencias-2026-12-22.md`, `docs/seguridad/implementacion-2026-12-22.md`, `version.md`. No se tocó código de negocio/SQL; no se hizo commit.