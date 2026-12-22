# Implementación Fase 0 — sub-etapas 0.5 y 0.6 (22/12/2026)

- **Fecha:** 22 de diciembre de 2026
- **Alcance:** `0.5 — Precio de grano configurable y margen real` y `0.6 — Importación de campos y lotes`.
- **Plan marco:** `plans/plan-fase-0-2026-12.md` (secciones 7, 8, 14 y 15).
- **Estrategia:** implementación con dos subagentes backend en paralelo con propiedad exclusiva de archivos, revisión con subagente `agroform-reviewer` (solo lectura) y corrección de hallazgos por los mismos subagentes. El orquestador integró enlaces de menú, avisos de reporte y documentación.
- **Estado:** implementado, revisado y verificado; **sin commit, sin deploy y sin DDL sobre bases existentes**.

> **Nota de concurrencia:** en paralelo otro agente completó CSP enforcement + self-hosting de librerías front-end. Se preservaron todos sus cambios; las vistas/JS nuevos se hicieron compatibles con CSP estricta (self-host, sin inline/`on*`, sin `fetch`).

---

## 1. Sub-etapa 0.5 — Precio de grano configurable y margen real

### Decisión funcional

- Nueva entidad `PrecioGrano` (`AgroForm.Model/PrecioGrano.cs`): `EntityBaseWithLicencia` (`ITenantEntity`), `IEntityBaseWithCampania`, con `IdCampania`, `IdCultivo`, `PrecioTonelada` (valor ingresado), `PrecioToneladaARS`, `PrecioToneladaUSD`, `FechaVigencia`, `IdMoneda` y auditoría heredada.
- Unicidad por `(IdLicencia, IdCampania, IdCultivo)`. La moneda se fija desde el controller según `EsDolar` (`Peso`/`DolarOficial`) y `PrecioGranoService.ValidateAsync` valida que sea una de esas dos; **no** se deja pisar por la moneda de preferencia del usuario (se quitó `IEntityBaseWithMoneda` de la entidad).
- Conversión ARS/USD con `MonedaService.ObtenerTipoCambioActualAsync()` + `UtilidadService.CalcularCostoARS/USD`, guardando snapshot de ambos importes.
- `PrecioGranoService`: CRUD heredado + `GetAllByCamapniaAsync()` filtrado por campaña activa, `CreateAsync()` asigna la campaña desde `IUserContext`, validaciones de precio > 0, moneda válida, fecha, campaña/cultivo dentro de la licencia, duplicado y **rechazo de campañas `Finalizada`** (“No se pueden configurar precios de grano sobre una campaña finalizada.”).
- `PrecioGranoController` (`[Authorize(AuthenticationSchemes = "AgroFormAuth")]`): `GET /PrecioGrano/Index`, `GET /PrecioGrano/GetAllDataTable`, `POST /PrecioGrano/Create`, `PUT /PrecioGrano/Update`, `DELETE /PrecioGrano/Delete/{id}`. Escrituras solo `Administrador`/`SuperAdmin` vía `ValidarAutorizacion`, `[ValidateAntiForgeryToken]`, `GenericResponse<T>` y `HandleException`; VM sin `IdCampania`/`IdLicencia`.
- SQL manual: tabla `PreciosGrano` en `base_datos.sql` y `migracion_2026_12.sql` (idempotente), índices en `IX_indices.sql`, RLS `FILTER` + `BLOCK INSERT/UPDATE/DELETE` en `rls_multitenancy.sql`; FK compuesta de campaña incluida por el script dinámico `fks_compuestas.sql`.
- Reporte (`ReportService.BuildCostosRentabilidad`): eliminados los precios fijos `250000 ARS/t` y `250 USD/t`. La producción se agrupa por `(IdCampania, IdCultivo)` y se valoriza con los precios configurados de esa campaña/cultivo. Si falta precio o no hay cosecha con rendimiento, `MargenDisponible=false`, `MargenEstimadoARS/USD=null`, `RentabilidadProyectada=null` y se devuelve `MensajeMargen` legible; no se inventa margen.
- `CostosRentabilidadDto` ampliado con `PrecioConfigurado`, `MargenDisponible` y `MensajeMargen`.
- UI nueva CSP-compatible: `Views/PrecioGrano/Index.cshtml`, `wwwroot/js/views/precioGrano.js` y `wwwroot/js/precioGrano-core.js` (UMD testeable); sin inline/`on*`/CDN/`fetch`, con `$.ajax`, `escapeHtml` y Bootstrap 5.

### Archivos nuevos

- `AgroForm.Model/PrecioGrano.cs`
- `AgroForm.Business/Contracts/IPrecioGranoService.cs`
- `AgroForm.Business/Services/PrecioGranoService.cs`
- `AgroForm.Web/Models/PrecioGranoVM.cs`
- `AgroForm.Web/Controllers/PrecioGranoController.cs`
- `AgroForm.Web/Views/PrecioGrano/Index.cshtml`
- `AgroForm.Web/wwwroot/js/precioGrano-core.js`
- `AgroForm.Web/wwwroot/js/views/precioGrano.js`
- `AgroForm.Tests/Services/PrecioGranoServiceTests.cs`
- `AgroForm.Tests/Services/PrecioGranoControllerTests.cs`
- `AgroForm.Tests/Services/ReportServicePrecioGranoTests.cs`
- `AgroForm.Tests.Integration/PrecioGranoIntegrationTests.cs`
- `AgroForm.Tests.E2E/js-tests/precioGrano.test.cjs`

### Archivos modificados

- `AgroForm.Data/DBContext/AppDbContext.cs`
- `AgroForm.Business/Contracts/ReportesDto.cs`
- `AgroForm.Business/Services/ReportService.cs`
- `AgroForm.Web/Utilities/MapsterConfig.cs`
- `Script SQL/base_datos.sql`, `Script SQL/migracion_2026_12.sql`, `Script SQL/IX_indices.sql`, `Script SQL/rls_multitenancy.sql`
- `AgroForm.Tests/Services/ServiceTestBase.cs`

---

## 2. Sub-etapa 0.6 — Importación de campos y lotes

### Decisión funcional

- Formatos soportados sin dependencias NuGet nuevas:
  - **CSV/TSV** (`.csv`, `.tsv`): separador `,`, `;` o tab; BOM UTF-8 y fallback Latin-1; comillas con `""`, delimitadores/saltos dentro de comillas, líneas vacías y filas cortas. Columnas reconocidas sin distinguir mayúsculas/acentos/espacios: Campo, Lote, Superficie/Ha/Hectáreas, Latitud/Lat, Longitud/Lon/Lng, Ubicación.
  - **XLSX** (`.xlsx`): lectura sin dependencias vía `System.IO.Compression` + XML, resolviendo la primera hoja desde `xl/workbook.xml` y `xl/_rels/workbook.xml.rels` (con validación de `TargetMode`, path traversal, rutas fuera de `xl/`, entradas inexistentes, DTD/XML externo y límites de tamaño descomprimido); fallback a `sheet1.xml`. Lee valores (compartidos/inline/numéricos), no fórmulas/estilos/fechas.
  - **KML**: XML seguro (`DtdProcessing.Prohibit`, sin resolver externo); cada `Placemark` con polígono simple se importa como lote; nombre desde `<name>`, campo desde `campoPorDefecto` o `<Document><name>`; área calculada.
  - **GeoJSON**: `FeatureCollection`/`Feature`/`.json`; propiedades case-insensitive `nombre/name/lote`, `campo`, `superficie/ha`, `ubicacion`; área derivada si falta.
  - **Limitación MVP explícita:** solo polígonos simples (un anillo, sin huecos); se rechazan `MultiPolygon` con más de un polígono, `MultiGeometry` con más de un polígono y polígonos con `innerBoundaryIs`/más de un anillo, con error de validación.
- Números: acepta coma decimal `es-AR` (`1.234,56`), punto decimal y combinados; superficie redondeada a 2 decimales, validada > 0 y dentro de `decimal(10,2)`; lat `[-90,90]`, lon `[-180,180]`; coordenada parcial rechazada. Área de polígono validada contra el máximo de `LotesGeometria.AreaHa DECIMAL(10,4)` (`999.999,9999 ha`) antes de persistir.
- Límites configurables: `Importacion:MaxBytes` (default 2 MB, 1 KB–10 MB) y `Importacion:MaxFilas` (default 500, 1–5000). El parser corta CSV/XLSX al superar `MaxFilas+1` registros y valida `GetArrayLength()` en GeoJSON antes de recorrer/clonar. Referencias XLSX acotadas (`^[A-Za-z]{1,3}[1-9][0-9]{0,6}$`, máx. 16384 columnas / 1.048.576 filas) para evitar agotamiento de memoria.
- **Vista previa vs confirmación:** previsualizar parsea/valida sin guardar y devuelve filas `Valida`/`Omitida`/`Error` + mensaje, detecta duplicados en archivo y contra campos/lotes existentes de la licencia/campaña activa. Confirmar **vuelve a parsear en servidor** (no confía en filas del cliente), revalida y crea usando `ICampoService`/`ILoteService` (write guard/auditoría/tenant de `IUserContext`); no acepta `IdLicencia`/`IdCampania` del cliente. La campaña activa se valida y **no se permite operar sobre campaña `Finalizada`**.
- Coordenadas: para KML/GeoJSON sin lat/lon explícitas se usa el **centroide del polígono** (`Poligono.CentroLat/CentroLng`); un campo nuevo sin coordenadas ni polígono se rechaza con error claro (no se crea en `0,0`).
- Atomicidad por fila: si falla la creación del lote se compensa/elimina el campo recién creado; si falla la geometría se detachan/eliminan lote y campo creados en la fila; los contadores `CamposCreados`/`LotesCreados` solo se incrementan al completar la fila.
- Concurrencia/idempotencia: `ConfirmarAsync` serializa por `licencia:campaña` con `ConcurrentDictionary<string, SemaphoreSlim>` y relectura de existentes dentro del lock (doble confirmación secuencial y paralela no duplica). **Deuda documentada:** en despliegue multi-instancia se requiere índice único/transacción con aislamiento en SQL sobre `(IdLicencia, IdCampania, IdCampo, Nombre)`/campos.
- Geometría: polígonos guardados en `LoteGeometria` como GeoJSON `Polygon` canónico cerrado (con original/simplificada, `AreaHa`, centroide, bounds y `FechaCalculo` con `TimeHelper.GetArgentinaTime()`), compatible con `SateliteService`; `Campo.CoordenadasPoligono` se mantiene para el mapa.
- UI nueva CSP-compatible: `Views/Importacion/Index.cshtml`, `wwwroot/js/views/importacion.js` y `importacion-core.js` (UMD); la vista documenta la limitación de polígonos simples y de XLSX (primera hoja). Al cambiar `#campoPorDefecto` se invalida la vista previa, se oculta el resultado y se exige volver a previsualizar antes de confirmar; el input se deshabilita durante el procesamiento. Todo render con `.text()` sin HTML dinámico.
- Controller nuevo `ImportacionController` con autorización de escritura `Administrador`, CSRF, límites de tamaño/extensión/MIME, plantilla CSV descargable y `GenericResponse<T>`.

### Archivos nuevos

- `AgroForm.Business/Contracts/IImportacionService.cs`
- `AgroForm.Business/Contracts/ImportacionDto.cs`
- `AgroForm.Business/Services/ImportacionService.cs`
- `AgroForm.Business/Services/ImportacionService.Parser.cs`
- `AgroForm.Web/Controllers/ImportacionController.cs`
- `AgroForm.Web/Models/ImportacionVM.cs`
- `AgroForm.Web/Views/Importacion/Index.cshtml`
- `AgroForm.Web/wwwroot/js/views/importacion.js`
- `AgroForm.Web/wwwroot/js/views/importacion-core.js`
- `AgroForm.Tests/Services/ImportacionServiceTests.cs`
- `AgroForm.Tests/Services/ImportacionControllerTests.cs`
- `AgroForm.Tests.Integration/ImportacionIntegrationTests.cs`
- `AgroForm.Tests.E2E/js-tests/importacion.test.cjs`

---

## 3. Integración del orquestador

- `AgroForm.Web/Views/Shared/Components/MenuLateral/Default.cshtml`: enlaces nuevos en el submenú **Gestión**:
  - **Precios de grano** → `/PrecioGrano/Index`
  - **Importar campos y lotes** → `/Importacion/Index`
- `AgroForm.Web/wwwroot/js/views/reporteCampos.js`: cuando `costos.margenDisponible === false`, muestra “Sin precio” en margen/rentabilidad y el aviso `mensajeMargen` escapado con `escapeHtml`.
- `AgroForm.Web/Views/Reporte/Campo.cshtml`: texto de ayuda actualizado indicando que el margen usa precios configurados por campaña/cultivo y que sin precio no se calcula.

---

## 4. Revisión independiente (`agroform-reviewer`)

El subagente revisor revisó en modo solo lectura tenancy/RLS, autorización/CSRF, mass assignment, EF/SQL, XSS/CSP, tests y cobertura. Hallazgos y resolución:

| Severidad | Hallazgo | Resolución |
|---|---|---|
| **Alto** | `PrecioGrano` guardaba moneda equivocada al crear (usuario con moneda ARS creando en USD → `IdMoneda=Peso`) | Se quitó `IEntityBaseWithMoneda`; controller fija `IdMoneda` por `EsDolar`; `ValidateAsync` valida moneda; tests de creación/edición ARS/USD con usuario ARS |
| **Alto** | XLSX: `r="ZZZZZZ"` sin tope podía agotar memoria/CPU; `MaxFilas` se aplicaba tarde | Regex acotada de referencias, límites de columnas/filas, corte temprano en CSV/XLSX y `GetArrayLength()` en GeoJSON; tests de referencias inválidas, exceso de filas y XXE |
| Medio | Campos importados quedaban en lat/lon `0,0` aunque el polígono tuviera centroide | Fallback a centroide del polígono; campo nuevo sin coordenadas/geometría rechazado; tests KML/GeoJSON |
| Medio | Importación no atómica por fila, contadores inconsistentes, `AreaHa` podía exceder `DECIMAL(10,4)` | Validación de área máxima en preview/confirmación; compensación por fila; contadores solo tras éxito; tests de fallas |
| Medio | Confirmaciones concurrentes podían duplicar campos/lotes | Serialización por licencia+campaña con `SemaphoreSlim` + relectura; tests secuencial y paralelo en integración SQL; deuda multi-instancia documentada |
| Bajo | MultiPolygon/huecos se truncaban silenciosamente al primer anillo | Rechazo explícito con error claro y documentación en UI/tests |
| Bajo | XLSX solo leía `sheet1.xml` | Resolución de primera hoja vía `workbook.xml` + rels con validaciones de seguridad y fallback |
| Bajo | Cambiar “Campo destino” no invalidaba la vista previa | JS limpia `ultimaPrevisualizacion`, oculta preview/resultado y deshabilita confirmar; test JS específico |
| Medio/Bajo | Precios sobre campaña `Finalizada` permitidos | Rechazo en `PrecioGranoService.ValidateAsync` con test; mismo criterio aplicado en importación |
| Tests | Faltaban casos de mass assignment, cambio de precio reflejado en reporte, multi-cosecha, rinde nulo, campaña histórica, atributos de autorización/CSRF, RLS más estricto, reporte integración EF/SQL, fallas parciales, concurrencia, XXE, etc. | Agregados en unitarios/integración/JS y ejecutados |

**Segunda pasada del revisor (residuales corregidos):**
- **0.5:** bloqueado también el **borrado** de precios en campaña `Finalizada`; eliminado `IdCampania` de `PrecioGranoVM` y la campaña activa se resuelve desde sesión/`IUserContext` (no del claim), con test de campaña activa en sesión distinta del claim.
- **0.6:** cerrado el bypass de DoS XLSX/CSV por filas vacías y celdas dispersas (`XFD1`): se cuentan todas las filas procesadas, no se agregan filas vacías y se limitan columnas/celdas útiles (máx. 64 columnas y 64 celdas por fila, formato esperado de 6 columnas); entidades `Added` fallidas se desprenden del `ChangeTracker` antes de compensar/seguir; importación rechaza campaña `Finalizada` (`CAMPAIGN_FINALIZED`) en preview y confirmación; diccionario de semáforos se libera con conteo de referencias.
- Nuevos tests: XLSX con 502 `<row/>` y `<c r="XFD1"/>`, CSV con líneas vacías/65 columnas, fallo real de `SaveAsync` de campo y lote seguido de fila válida, campaña finalizada, borrado en finalizada, campaña activa distinta del claim y limpieza de semáforos.
- Documentación y código alineados: `PrecioGranoVM` sin `IdCampania`, campaña finalizada rechazada en precios e importación.

**Pendiente informado por el revisor (no bloqueante, documentado):** la comparativa de campos (`GetComparativaCamposAsync`/`GetComparativaCamposIntegralAsync`) mantiene `MargenBrutoARS/USD` y `RentabilidadProyectada` en `null` (comportamiento preexistente); queda como seguimiento aplicar la misma lógica de precios configurados.

---

## 5. Pruebas y verificación final

### Comandos y resultados reales (orquestador, 22/12/2026)

- `dotnet build AgroForm.sln --nologo` → **0 errores, 0 advertencias**.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **1488/1488**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **61/61**.
- `cd AgroForm.Tests.E2E && npm run test:js` → **154/154**.
- `npm run typecheck` → OK; `npm run test:list` → 15 tests en 3 archivos; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- Cobertura focalizada (`--collect:"XPlat Code Coverage"`; 157 tests filtrados de PrecioGrano/Importación): **100% líneas y ramas** en `PrecioGranoService`, `PrecioGranoController`, `ImportacionService`, `ImportacionService.Parser`, `ImportacionController`, `PrecioGranoVM`, `PrecioGrano`, `ImportacionDto`, `ImportacionVM`; bloque modificado de `ReportService` (`BuildCostosRentabilidad`, líneas 1503–1577) **100% líneas/ramas** (el archivo completo tiene código preexistente fuera del alcance). Core JS `importacion-core.js` y `precioGrano-core.js`: **100% líneas/ramas/funciones** en tests Node.
- `Importacion`/`PrecioGrano` integración SQL/RLS real (LocalDB descartable): incluidos en el **61/61**; incluye RLS sobre `PreciosGrano`, migración idempotente, EF real del reporte con margen y doble confirmación concurrente de importación.

### Cobertura de pruebas por tipo

- **Unitarias:** `PrecioGranoServiceTests`, `PrecioGranoControllerTests`, `ReportServicePrecioGranoTests`, `ImportacionServiceTests`, `ImportacionControllerTests`.
- **Integración:** `PrecioGranoIntegrationTests`, `ImportacionIntegrationTests` (SQL/RLS/migración/EF real).
- **JS:** `precioGrano.test.cjs`, `importacion.test.cjs` (UMD, validaciones, CSRF, URLs, formateo, invalidación de preview, guardas CSP/XSS) y `security-static.spec.ts`.

---

## 6. Deuda y pendientes documentados

1. **Comparativa de campos:** aplicar precios configurados al margen/rentabilidad de `GetComparativaCamposAsync`/`GetComparativaCamposIntegralAsync` (hoy `null` preexistente).
2. **Idempotencia multi-instancia de importación:** el semáforo es por proceso; si se escala a varias instancias, agregar índice único/transacción con aislamiento en SQL (evaluar duplicados históricos antes).
3. **XLSX:** lee la primera hoja y valores (sin fórmulas/estilos/fechas); documentado en UI.
4. **KML/GeoJSON:** solo polígonos simples sin huecos; multipolígonos rechazados explícitamente; documentado en UI.
5. **Base de datos existente:** no se ejecutó DDL. Para desplegar: backup y luego `migracion_2026_12.sql` → `fks_compuestas.sql` → `IX_indices.sql` → `rls_multitenancy.sql` (con cuenta administradora).
6. **SuperAdmin sin licencia simulada:** `/PrecioGrano` e `/Importacion` requieren simular licencia como el resto de pantallas de tenant (no se agregaron a `StartupPolicy`).
7. **Sin commit/deploy:** cambios pendientes de revisión final y commit por el owner.
8. **Resto de Fase 0 pendiente:** 0.2 (P0.1/UAT/staging/API keys), 0.3 (PWA offline), 0.4 (PDF compartible/marca asesor), 0.7 (onboarding/límites plan Gratis), 0.8 (validación comercial) y 0.9 (gate).
