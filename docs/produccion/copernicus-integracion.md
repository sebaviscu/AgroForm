# Integración satelital con Copernicus en AgroForm

- **Fecha:** 21 de diciembre de 2026
- **Alcance:** funcionamiento operativo de la integración con Copernicus Data Space Ecosystem (CDSE): tiles NDVI/NDWI, actualización de índices, persistencia, reportes y automatización con Activepieces.
- **Guía de automatización:** [`activepieces-copernicus.md`](activepieces-copernicus.md)
- **Plan de corrección:** [`plans/plan-correccion-copernicus-2026-12.md`](../../plans/plan-correccion-copernicus-2026-12.md)

## 1. Qué hace la integración

Copernicus aporta dos capacidades:

1. **Capas de mapa NDVI/NDWI** para los mapas de lotes/campos (Leaflet), generadas por
   `Processing API` (`POST /api/v1/process`) con evalscript visual `sampleType: UINT8`
   y cacheadas en disco.
2. **Índices satelitales persistidos** (`IndicesSatelitales`) por lote y fecha, que
   enriquecen el reporte integral del campo (`ReportService`) y las series temporales
   del gráfico de evolución.

Flujo general:

```text
Navegador / Reporte
  ├─ Leaflet -> GET /satelite/tiles/{z}/{x}/{y}.png -> caché disco
  │              └─ MISS -> SateliteService -> Copernicus Processing API (PNG)
  └─ Reporte -> ReportService -> SateliteService -> SQL IndicesSatelitales

Activepieces (cron) -> GET /satelite/pendientes (x-api-key)
                     -> POST /satelite/api/actualizar/{idLote} (x-api-key)
                          -> STAC API (escenas + nubosidad)
                          -> Statistical API /statistics/v1 (NDVI + NDWI diarios)
                          -> SQL IndicesSatelitales + LogsConsultasSatelitales
```

Activepieces **no** llama a Copernicus ni a SQL directamente: solo usa la API HTTP de
AgroForm con `x-api-key`.

## 2. Configuración

### 2.1. Sección `Copernicus` (`AgroForm.Web/appsettings.json`)

```json
"Copernicus": {
  "BaseUrl": "https://sh.dataspace.copernicus.eu",
  "AuthUrl": "https://identity.dataspace.copernicus.eu/auth/realms/CDSE/protocol/openid-connect/token",
  "StacBaseUrl": "https://stac.dataspace.copernicus.eu",
  "TileCacheDias": 7,
  "TileCacheRoot": "satelite-tiles"
}
```

- `BaseUrl` se usa para `POST {BaseUrl}/api/v1/process` (tiles) y
  `POST {BaseUrl}/statistics/v1` (índices).
- `StacBaseUrl` admite con o sin `https://`; el servicio normaliza la URL.
- `TileCacheDias` controla el TTL de cada tile en disco.
- `TileCacheRoot` es la raíz del caché de tiles; en producción conviene una ruta
  absoluta persistente y escribible.

### 2.2. Credenciales (en appsettings local ignorado o bóveda/variables)

Los `appsettings.json` y `appsettings.{Environment}.json` reales están ignorados por Git y pueden contener las credenciales del entorno. La única plantilla versionada es `appsettings.example.json` (sin secretos reales); nunca commitear los reales.

Development (`appsettings.Development.json` local o `dotnet user-secrets` del proyecto `AgroForm.Web`):

```powershell
dotnet user-secrets set "Copernicus:ClientId" "<client-id>" --project AgroForm.Web
dotnet user-secrets set "Copernicus:ClientSecret" "<client-secret>" --project AgroForm.Web
dotnet user-secrets set "Automation:ApiKey" "<api-key-automatizacion>" --project AgroForm.Web
```

En `appsettings.Development.json` (ignorado) equivalen a las secciones `Copernicus:ClientId`, `Copernicus:ClientSecret` y `Automation:ApiKey`.

Producción (appsettings locales ignorados o variables de entorno / bóveda):

- `Copernicus__ClientId`
- `Copernicus__ClientSecret`
- `Copernicus__TileCacheRoot`
- `Automation__ApiKey`

`Automation:ApiKey` es la clave global **sólo** para los endpoints de sistema
`/api/automation/*` (cotizaciones, lluvia global, resumen); si está vacía o es
incorrecta, devuelven `401`. Los endpoints satelitales con API key ya no aceptan
esa clave global: usan API keys por licencia guardadas hasheadas (SHA-256) en
`dbo.ApiKeysLicencia` y administradas por SuperAdmin (`/ApiKey/Crear`, `Listar`,
`Revocar`, `Rotar`). La clave en claro se muestra una única vez al crearla o rotarla.

Para crear una clave de licencia en desarrollo (con sesión SuperAdmin y token CSRF):

```powershell
# POST /ApiKey/Crear { "idLicencia": 1, "nombre": "Activepieces", "fechaExpiracion": null }
# La respuesta incluye object.apiKey; guardarla en el gestor de secretos.
```

### 2.3. Esquema SQL y datos necesarios

La integración requiere:

- `dbo.LotesGeometria` con `IdLicencia` (columna de tenancy), FK a `Licencias`, índice
  `IX_LotesGeometria_IdLicencia` y una fila por lote con `GeometriaSimplificada` en
  GeoJSON `Polygon` EPSG:4326 (anillo cerrado). En bases existentes, la sección 2 de
  `Script SQL/migracion_2026_12.sql` agrega la columna.
- `dbo.IndicesSatelitales` con los índices calculados.
- `dbo.LogsConsultasSatelitales` con la auditoría de intentos.

**Estado local de desarrollo:** se aplicó la sección mínima de `LotesGeometria`
(`IdLicencia`, FK e índice) y se cargaron 3 geometrías de prueba para Lotes 1, 2 y 3.
La base local sigue pendiente del resto de `migracion_2026_12.sql` y de RLS; no usar
esa base como referencia de producción. En un ambiente nuevo se parte de
`base_datos.sql`; en bases existentes se ejecutan los scripts revisados con backup.

Hoy **no existe UI ni endpoint para cargar geometrías**: se cargan manualmente (GIS/SQL)
en `LotesGeometria`. Cada lote a actualizar debe tener su fila; si falta, la
actualización devuelve `409` (`GEOMETRY_MISSING`).

## 3. Cómo se usa

### 3.1. Visualización de tiles y reporte

- Usuario autenticado por cookie (`AgroFormAuth`) abre el reporte del campo.
- `AgroForm.Web/wwwroot/js/views/reporteCampos.js` crea capas Leaflet que piden
  `GET /satelite/tiles/{z}/{x}/{y}.png?indice=NDVI|NDWI&fecha=YYYY-MM-DD`.
- El backend valida sesión, consulta caché en disco y, si no existe, llama a
  Processing API y cachea el PNG.
- El reporte integral (`GET /Reporte/GetReporteCampoIntegral`) usa
  `ReportService` → `SateliteService.GetIndicesCampoAsync` para reemplazar el NDVI/NDWI
  simulado por datos persistidos. Si no hay datos reales, mantiene la simulación.
- Solo se promedian índices con `EsValido=true`. Un registro queda inválido si no tiene
  nubosidad STAC o si la nubosidad es ≥ 80%.

### 3.2. Actualización manual (Administrador/SuperAdmin)

```http
POST /satelite/actualizar/{idLote}
Cookie: sesión AgroFormAuth
X-CSRF-TOKEN: <token antiforgery>
Content-Type: application/json

{ "fechaDesde": "2026-11-21", "fechaHasta": "2026-12-21" }
```

- El body es opcional (por defecto últimos 30 días).
- Requiere rol `Administrador` o `SuperAdmin`; valida pertenencia del lote a la licencia.
- Rate limit en memoria: 60 segundos por lote (`429` si se repite).
- Una actualización hace: STAC (escenas y nubosidad) → Statistical API NDVI + NDWI →
  deduplicación por fecha → persistencia en `IndicesSatelitales` → invalidación de caché
  de índices → auditoría en `LogsConsultasSatelitales`.

### 3.3. Actualización automática con Activepieces

Contrato resumido (detalle y flujo recomendado en
[`activepieces-copernicus.md`](activepieces-copernicus.md)):

```http
GET /satelite/pendientes?diasSinActualizar=5
x-api-key: <API key de la licencia>
# opcional: &idLicencia={idLicencia}, debe coincidir con la licencia de la clave
```

```http
POST /satelite/api/actualizar/{idLote}
x-api-key: <API key de la licencia>
Content-Type: application/json

{ "fechaDesde": "2026-11-21", "fechaHasta": "2026-12-21" }
```

- El body del POST es opcional.
- La licencia se deriva de la propia API key; el `idLicencia` opcional del GET debe
  coincidir con esa licencia (si no, `400`). El lote del POST debe pertenecer a la
  licencia de la clave; un lote de otra licencia devuelve `404`. La operación corre
  en un system scope explícito acotado a la licencia de la clave.
- La clave global `Automation__ApiKey` no es aceptada en estos endpoints.
- Un lote sin escenas o sin estadísticas queda auditado como no exitoso para que siga
  apareciendo en `pendientes` en el próximo ciclo.
- Errores: `400` body/fechas inválidas o `idLicencia` no coincidente, `401` API key
  inválida/revocada/expirada o licencia inactiva/prueba vencida, `404` lote inexistente o de otra licencia,
  `409` geometría faltante, `429` rate limit, `502` error de Copernicus/estadísticas
  incompletas, `503` autenticación/DB no disponible (reintentar), `500` error inesperado.

### 3.4. Lectura de índices y health

- `GET /satelite/indices/lote/{idLote}?idCampania=...` (cookie).
- `GET /satelite/indices/campo/{idCampo}?idCampania=...` (cookie).
- `GET /satelite/health` (anónimo, rate limit propio de 10/min por IP): devuelve
  HTTP 200 con `status: healthy|unhealthy` y `copernicusConnected`; **solo valida el
  token OIDC**, no Processing/Statistical/STAC.

## 4. Detalle técnico del contrato CDSE

- **Tiles:** Processing API `POST {BaseUrl}/api/v1/process`; evalscript visual NDVI
  (`B04`, `B08`, `dataMask`) o NDWI (`B03`, `B08`, `dataMask`) con `sampleType: UINT8`
  y salida PNG 256×256.
- **STAC:** `POST {StacBaseUrl}/v1/search` con `collections: ["sentinel-2-l2a"]`,
  `filter-lang: "cql2-json"`, `filter` con `eo:cloud_cover`, rango `datetime` UTC y
  `s_intersects`; resultados ordenados por menor nubosidad.
- **Statistical API:** `POST {BaseUrl}/statistics/v1` con
  `aggregation.timeRange`, `aggregationInterval.of: "P1D"`, `resx`/`resy: 0.0001`
  (EPSG:4326, ~11 m), evalscript con salida `ndvi`/`ndwi` + `dataMask`, fechas
  `yyyy-MM-ddTHH:mm:ssZ` y rango normalizado a días UTC completos.
- **Parser:** `data[].interval.from` (UTC) y
  `outputs.<ndvi|ndwi>.bands.B0.stats.mean`; fechas duplicadas se deduplican y un
  desalineamiento entre series NDVI/NDWI invalida la actualización.
- **Cache de tiles:** `TileCacheRoot/{INDICE}/{yyyy-MM-dd}/{z}/{x}/{y}.png`, TTL
  `TileCacheDias`; vencido se regenera al solicitarse.

## 5. Verificación y tests

- Tests enfocados: `SateliteServiceTests` + `SateliteControllerSecurityTests`
  (**42/42** al cierre), incluyen stubs HTTP para token, STAC, Statistical API,
  Processing API, errores, fechas, duplicados, system scope y mappings del controller.
- Pruebas reales manuales contra CDSE: token 200, tile `UINT8` 200 PNG, STAC
  `collections` 200, `/statistics/v1` 200 con `outputs.ndvi.bands.B0.stats.mean`.
- Comandos:

```powershell
dotnet build AgroForm.Business/AgroForm.Business.csproj --nologo
dotnet build AgroForm.Web/AgroForm.Web.csproj --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --filter "FullyQualifiedName~SateliteServiceTests|FullyQualifiedName~SateliteControllerSecurityTests"
```

Nota: al cierre de la tarea el build de la solución completa quedó bloqueado por un
archivo de integración sin seguimiento ajeno (`RegistroFlujoIntegrationTests.cs`);
`Business`, `Web` y `AgroForm.Tests` compilan con 0 errores.

## 6. Qué falta / brechas conocidas

1. **Workflow de Activepieces no versionado en el repo:** debe crearse/importarse en
   Activepieces según `activepieces-copernicus.md`; no hay export del flujo en Git.
2. **`Automation__ApiKey` sin configurar en el entorno local:** sin ella los endpoints
   de Activepieces devuelven `401`. Debe definirse en Development y en producción.
3. **Carga de geometrías sin automatizar:** no hay UI/endpoint/importador para
   `LotesGeometria`; hoy es manual (GIS/SQL). En producción hay que cargar polígonos
   reales por lote con la licencia correcta.
4. **Base local parcialmente migrada:** solo se agregó la sección de `LotesGeometria`;
   faltan el resto de `migracion_2026_12.sql` y RLS en esa base local. No aplicar el
   script completo sin backup/revisión.
5. **Health check solo OIDC:** no detecta caída de STAC o Statistical API/Processing.
   Un health activo completo queda como pendiente operativo.
6. **Sin E2E/integración automatizada contra CDSE:** las validaciones reales fueron
   manuales y los tests unitarios usan stubs; queda pendiente un smoke/integración
   opcional con credenciales de staging/mocks.
7. **`GetLotesPendientesAsync` devuelve lista vacía si falla la consulta interna** y
   registra el error en logs; el flujo debe monitorear logs/errores y no asumir que
   lista vacía equivale a “sin pendientes”.
8. **Sin limpieza periódica global del caché de tiles:** los tiles vencidos se
   eliminan/regeneran al consultarse, pero directorios viejos no se barren proactivamente.
9. **Documentación histórica:** planes/ADRs viejos pueden mencionar n8n como diseño
   anterior; el orquestador vigente es Activepieces.
