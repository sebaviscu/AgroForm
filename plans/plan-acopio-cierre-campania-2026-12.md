# Plan — Sección de Acopio en el reporte final de cierre de campaña

> **Fecha:** 21 de diciembre de 2026
> **Alcance:** agregar al final del PDF de cierre de campaña la sección de acopio, persistiendo un snapshot en `ReporteCierreCampania`.
> **Objetivo:** que el reporte final muestre cantidades almacenadas, capacidad, ocupación, distribución por tipo/cultivo y detalle de cada acopio, sin consultar datos en vivo al regenerar el PDF.

---

## Estado actual

- El reporte final se genera en `CierreCampaniaService.GenerarReporteCierreAsync` y se persiste en `ReporteCierreCampania`.
- El PDF se arma después en `PdfService.GenerarPdfCierreCampaniaAsync` a partir de ese reporte guardado (`ReporteController.CierreCampania`).
- El acopio hoy solo aporta la línea de costo en "Distribución de costos operativos" (`CostoAcopiosArs/Usd`).
- No existen en `ReporteCierreCampania` campos para cantidades, capacidad, humedad, tipo ni detalle de acopios.
- La consulta de campaña incluye `lotes.Acopios`, pero no incluye `Acopio.Cultivo`.

## Decisión de diseño

Seguir el mismo patrón que cultivos y campos: guardar una lista serializada en un campo JSON nuevo del reporte (`ResumenAcopioJson`) y leerla desde `PdfService`.

**No** consultar `Acopios` en vivo desde `PdfService` porque:

1. El PDF debe reflejar el estado al momento del cierre; si después se agrega o modifica un acopio, un reporte ya cerrado no debe cambiar.
2. `PdfService` no depende de la base de datos ni del `DbContext`.
3. Mantiene consistencia con `ResumenPorCultivoJson` y `ResumenPorCampoJson`.
4. Evita acoplar el renderizado del PDF a consultas multi-tenant.

---

## Tareas

### 1. Modelo: snapshot de acopio en el reporte

**Archivo:** `AgroForm.Model/ReporteCierreCampania.cs`

1. Agregar a `ReporteCierreCampania`:
   ```csharp
   public string ResumenAcopioJson { get; set; } = string.Empty;
   ```
   junto a los demás campos JSON.

2. Agregar la clase `ResumenAcopio` en el mismo archivo, junto a `ResumenCultivo`, `ResumenCampo`, etc.:
   - Generales:
     - `TipoAcopio` (string, nombre display: "Silo Bolsa", "Silo", "Planta Externa", "Otro")
     - `Codigo`
     - `Cultivo`
     - `Lote`
     - `Campo`
     - `Epoca` (opcional)
     - `Fecha`
     - `FechaIngreso`
     - `CantidadActualTn`
     - `CapacidadTotalTn`
     - `HumedadGrano`
     - `Estado`
     - `Ubicacion`
     - `Observacion`
     - `CostoARS`
     - `CostoUSD`
   - Específicos por tipo:
     - Silo Bolsa: `Longitud`, `Diametro`, `FechaEmbolsado`
     - Silo: `TipoSilo`, `Aireacion`, `TemperaturaGrano`
     - Planta Externa: `Empresa`, `NumeroContrato`, `TarifaAlmacenaje`

3. Mantener los campos nullable en el DTO cuando el origen es nullable; al serializar se conservan `null` y el PDF los muestra como `-`.

### 2. Backend: calcular y persistir el snapshot

**Archivo:** `AgroForm.Business/Services/CierreCampaniaService.cs`

1. En el constructor, obtener el repositorio de `Acopio`:
   ```csharp
   private readonly IGenericRepository<Acopio> _acopioRepo;
   ...
   _acopioRepo = unitOfWork.Repository<Acopio>();
   ```

2. Crear un método privado async, por ejemplo:
   ```csharp
   private async Task CalcularDatosAcopioAsync(int idCampania, ReporteCierreCampania reporte)
   ```
   que consulte los acopios de la campaña usando los query filters de licencia:
   ```csharp
   var acopios = await _acopioRepo.Query()
       .Where(a => a.IdCampania == idCampania)
       .Include(a => a.Cultivo)
       .Include(a => a.Lote)
           .ThenInclude(l => l.Campo)
       .Include(a => a.CicloCultivo)
       .OrderBy(a => a.TipoAcopio)
       .ThenBy(a => a.Codigo)
       .ToListAsync();
   ```
   - No usar `IgnoreQueryFilters()`.
   - `CicloCultivo` se incluye solo si se va a mostrar `Epoca`; si no, se puede omitir.

3. Mapear cada `Acopio` a `ResumenAcopio`:
   - `TipoAcopio = a.TipoAcopio.GetDisplayName()`
   - `Cultivo = a.Cultivo?.Nombre ?? "Sin cultivo"`
   - `Lote = a.Lote?.Nombre ?? string.Empty`
   - `Campo = a.Lote?.Campo?.Nombre ?? string.Empty`
   - `Epoca = a.CicloCultivo?.Epoca?.GetDisplayName()`
   - Fecha de ingreso: `a.FechaIngreso`; conservar también `a.Fecha`.
   - Costos: `a.CostoARS.GetValueOrDefault()`, `a.CostoUSD.GetValueOrDefault()`.

4. Serializar siempre (también lista vacía):
   ```csharp
   reporte.ResumenAcopioJson = JsonSerializer.Serialize(resumenAcopios);
   ```
   con las mismas convenciones por defecto que ya usan los otros resúmenes.

5. Llamar `await CalcularDatosAcopioAsync(idCampania, reporte);` en `GenerarReporteCierreAsync`, junto a los demás cálculos (después de `CalcularDatosGastosAsync`).

6. No recalcular ni volver a sumar costos de acopio: `CostoAcopiosArs/Usd` ya se calcula en `CalcularDatosGeneralesAsync` y se muestra en la distribución de costos. La sección nueva solo muestra el total y el detalle sin duplicar el costo total de campaña.

7. **Corrección colateral recomendada en el mismo método:** hoy `GenerarReporteCierreAsync` borra todos los reportes de la licencia con `GetAllAsync()` antes de crear el nuevo. Cambiar para borrar/actualizar únicamente el reporte de `idCampania`, evitando perder reportes de campañas anteriores. Mantener el comportamiento de que exista a lo sumo un reporte por campaña.

### 3. Esquema SQL

**Archivos:**
- `Script SQL/base_datos.sql`
- `Script SQL/migracion_2026_12.sql`

1. En `base_datos.sql`, tabla `ReporteCierreCampania`, agregar junto a los demás JSON:
   ```sql
   [ResumenAcopioJson] [nvarchar](max) NULL,
   ```

2. En `migracion_2026_12.sql`, agregar una sección idempotente para bases existentes:
   ```sql
   /* N. Reporte de cierre: snapshot de acopio */
   IF COL_LENGTH('dbo.ReporteCierreCampania', 'ResumenAcopioJson') IS NULL
       ALTER TABLE dbo.ReporteCierreCampania ADD ResumenAcopioJson NVARCHAR(MAX) NULL;
   GO
   ```

3. No modificar `rls_multitenancy.sql`: `ReporteCierreCampania` ya tiene políticas de tenant, la columna nueva queda bajo las mismas reglas.

4. No agregar migración EF (el proyecto usa scripts SQL manuales).

5. **No ejecutar DDL sobre bases existentes** sin autorización explícita.

### 4. PDF: sección de acopio al final

**Archivo:** `AgroForm.Business/Services/PdfService.cs`

1. En `GenerarPdfCierreCampaniaAsync`, agregar la llamada:
   ```csharp
   AgregarDatosPorCampoYLotes(document, reporte);
   AgregarSeccionAcopio(document, reporte);
   AgregarFooter(document);
   ```
   Queda como último bloque antes del footer.

2. Implementar `AgregarSeccionAcopio(Document document, ReporteCierreCampania reporte)`:
   - Guardar contra `string.IsNullOrWhiteSpace` y envolver deserialización en `try/catch` para no romper PDFs viejos ni JSON inválido.
   - Título: `ACOPIO` o `ANÁLISIS DE ACOPIO` usando `CrearTituloSeccion`.
   - Si no hay acopios, mostrar el título y el mensaje `"No se registraron acopios en la campaña."` con estilo de texto vacío similar al usado en gastos.
   - **Indicadores:**
     - Total almacenado (`Σ CantidadActualTn`) en Tn.
     - Capacidad total (`Σ CapacidadTotalTn`) en Tn.
     - Ocupación: `totalAlmacenado / capacidadTotal * 100`, protegido cuando capacidad <= 0.
     - Costo de acopio: usar `reporte.CostoAcopiosArs` y `reporte.CostoAcopiosUsd` (formato ARS/USD apilado como en indicadores existentes).
   - **Distribución por tipo y cultivo:**
     - Agrupar por `TipoAcopio` + `Cultivo`.
     - Columnas: Tipo, Cultivo, Cantidad (Tn), Capacidad (Tn), Ocupación (%), Costo ARS/USD.
     - Fila de totales general.
   - **Detalle de acopios:**
     - Una fila por acopio.
     - Columnas compactas: `CÓDIGO`, `TIPO`, `CULTIVO`, `LOTE`, `F. INGRESO`, `CANTIDAD (Tn)`, `CAPACIDAD (Tn)`, `HUMEDAD (%)`, `ESTADO`, `DETALLE`.
     - `DETALLE` se arma con un helper concatenando:
       - Ubicación (si existe).
       - Silo Bolsa: `Long. X m · Diám. Y m · Embolsado dd/MM/yyyy`.
       - Silo: `Tipo: X · Aireación: Sí/No · Temp. X °C`.
       - Planta Externa: `Empresa: X · Contrato: X · Tarifa: X`.
     - Nullables se muestran como `-`; no usar `null` en el texto.
   - Usar helpers existentes (`CrearCeldaHeader`, `CrearCeldaDatos`, `CrearCeldaTotal`, `CrearTituloSeccion`) y fuentes/tamaños coherentes con las tablas actuales (7–8 pt para tablas densas).
   - No usar `AreaBreak` obligatorio; iText pagina automáticamente. Si visualmente conviene, evaluar un salto de página solo cuando existan acopios.

### 5. Tests

**Archivo:** `AgroForm.Tests/Services/CierreCampaniaServiceTests.cs`

1. `GenerarReporteCierreAsync_IncluyeResumenDeAcopios`:
   - Crear campaña, campo, lote, cultivo, ciclo/tipo de actividad/moneda necesarios y al menos dos acopios (por ejemplo Silo Bolsa y Silo, con distinto cultivo).
   - Ejecutar `GenerarReporteCierreAsync`.
   - Deserializar `result.Data.ResumenAcopioJson` como `List<ResumenAcopio>` y verificar:
     - Cantidad de registros.
     - Tipo, cultivo, lote, cantidades, capacidad, humedad, estado, campos específicos y costos.
   - Verificar también que los costos totales de acopio no se duplicaron en `CostoTotalArs/Usd`.

2. `GenerarReporteCierreAsync_SinAcopios_DebeGuardarListaVacia`:
   - Verificar que `ResumenAcopioJson` sea `"[]"`.

3. `GenerarReporteCierreAsync_NoIncluyeAcopiosDeOtraLicenciaOOtraCampania`:
   - Agregar un acopio de otra licencia y otro de otra campaña; verificar que no aparezcan en el snapshot.

**Archivo:** `AgroForm.Tests/Services/PdfServiceTests.cs`

1. Agregar helper `ExtraerTextoCompleto(byte[] pdfBytes)` que recorra todas las páginas con `PdfTextExtractor.GetTextFromPage`. El helper actual `ExtraerTexto` solo lee la página 1 y la sección de acopio estará al final.

2. `GenerarPdfCierreCampaniaAsync_DebeIncluirSeccionAcopio`:
   - Reporte con `ResumenAcopioJson` conteniendo acopios de distintos tipos.
   - Verificar que el texto completo contenga `ACOPIO`, código, cultivo, tipo y los totales formateados.

3. `GenerarPdfCierreCampaniaAsync_SinAcopios_DebeMostrarMensajeVacio`:
   - `ResumenAcopioJson = "[]"` y verificar el mensaje `"No se registraron acopios en la campaña."`.

4. `GenerarPdfCierreCampaniaAsync_ConJsonDeAcopioInvalido_DebeGenerarPdfIgualmente`:
   - JSON malformado o vacío; verificar que el PDF se genera sin error.

### 6. Verificación manual y documentación

1. Correr:
   ```powershell
   dotnet build AgroForm.sln --nologo
   dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CierreCampaniaServiceTests|FullyQualifiedName~PdfServiceTests"
   dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
   ```
2. Si se cambian scripts SQL, revisar contenido y dejarlos listos; no ejecutarlos sobre bases existentes sin autorización.
3. Opcional: probar el flujo real `Finalizar campaña` → descarga PDF con una campaña de prueba que tenga acopios y verificar el orden: indicadores → cultivo → costos → gastos → campos/lotes → **acopio** → footer.
4. Actualizar `version.md` solo si este cambio forma parte del cierre de release.

---

## Criterios de aceptación

- [ ] `ReporteCierreCampania` persiste el snapshot de acopio en `ResumenAcopioJson`.
- [ ] El reporte solo incluye acopios de la campaña y licencia actuales.
- [ ] Los acopios se cargan con `Cultivo`, `Lote.Campo` y `CicloCultivo` (según se use).
- [ ] El PDF muestra la sección de acopio al final, antes del footer.
- [ ] Se muestran totales de cantidad, capacidad, ocupación y costo, distribución por tipo/cultivo y detalle por acopio.
- [ ] Los campos específicos de Silo Bolsa, Silo y Planta Externa se muestran en el detalle.
- [ ] Acopios sin datos o reportes viejos con `ResumenAcopioJson` null no rompen el PDF.
- [ ] No se duplican costos de acopio en los totales de campaña.
- [ ] `base_datos.sql` y `migracion_2026_12.sql` incluyen la columna de forma idempotente.
- [ ] Build y suite de tests unitarios en verde.
- [ ] Reportes de campañas anteriores no se borran al generar el cierre de una campaña nueva (si se aplica la corrección colateral).

## Riesgos y decisiones abiertas

- **Semántica de `CantidadActualTn`:** representa cantidad/stock actual cargado, no un historial de ingresos y egresos. Si el negocio necesita "total acopiado en la campaña" como suma de movimientos, el modelo actual no lo soporta y requeriría una entidad de movimientos.
- **Cantidades/capacidades nulas:** se tratan como 0 para totales y como `-` en el detalle visual; la ocupación se calcula solo si hay capacidad > 0.
- **Tamaño del JSON:** `nvarchar(max)` soporta el volumen esperado; no se agrega índice porque se lee por `Id` del reporte.
- **Compatibilidad:** reportes existentes tendrán la columna nueva en `NULL`; el PDF debe seguir funcionando y mostrar la sección vacía o simplemente omitirla según la decisión final.
