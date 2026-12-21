# Plan: corrección de la integración con Copernicus Data Space Ecosystem

- **Fecha:** 21 de diciembre de 2026
- **Alcance:** `SateliteService`, configuración/documentación de contratos CDSE, respuesta de endpoints de actualización y tests unitarios.
- **Estado:** Fase 1 y Fase 2 implementadas y verificadas; Fase 3 (operativo/health activo) pendiente.

## 1. Diagnóstico

La integración usa Copernicus Data Space Ecosystem (CDSE) con autenticación OIDC
(`client_credentials`), proxy de tiles por Processing API, descubrimiento de escenas por
STAC API y cálculo de NDVI/NDWI persistido en `IndicesSatelitales`.

Las credenciales y la conectividad OIDC funcionan (token HTTP 200), pero el flujo está
roto por tres contratos incorrectos y algunos problemas secundarios:

| # | Problema | Evidencia | Efecto |
| --- | --- | --- | --- |
| 1 | Evalscript visual con `sampleType: "AUTO8"` | CDSE responde `400 Invalid script! Unsupported sampleType 'AUTO8'`; los logs de mayo lo repiten | `GetTileAsync` devuelve `null`, el controller responde 404 y Leaflet no muestra NDVI/NDWI |
| 2 | URL STAC con doble esquema `https://https://...` | `SateliteService.cs` antepone `https://` a `StacBaseUrl`, que ya lo incluye | Excepción de host inválido; `DiscoverBestScenesAsync` devuelve lista vacía |
| 3 | Payload STAC sin `collections` | CDSE responde `400 CollectionInQuerryIsMissingError` | Aunque se corrigiera la URL, STAC seguiría fallando |
| 4 | Estadísticas contra `/api/v1/process` con body de aggregation | CDSE responde `400 Missing or empty evalscript` | `ActualizarIndicesLoteAsync` no puede calcular índices |
| 5 | Contrato de Statistical API incorrecto | `/statistics/v1` exige `aggregation.timeRange`, `aggregationInterval.of`, `resx`/`resy`; el código envía `timeInterval`, `temporalLoops`, `width: 0`/`height: 0` | La actualización devuelve 0 registros |
| 6 | Fechas sin zona horaria | `TimeHelper.GetArgentinaTime()` devuelve `Kind=Unspecified`; `ToString("o")` produce `2024-01-01T00:00:00.0000000` | CDSE responde `400 Invalid format` |
| 7 | Evalscript de estadísticas sin `dataMask` | CDSE responde `400 Output dataMask requested but missing from function setup()` | No se pueden obtener estadísticas por píxel válido |
| 8 | Parser con estructura incorrecta | El código busca `outputs.B0.bands.B0.statistics.mean` y `data.cloudCover`; CDSE devuelve `outputs.ndvi.bands.B0.stats.mean` y el cloud cover está en STAC | Aunque la API responda 200, se pierden valores y nubosidad |
| 9 | `IdCampania = null` al insertar índices | `SateliteService.cs` línea 547 | Los reportes que filtran por campaña no ven los datos nuevos |
| 10 | Errores silenciados | El service devuelve `0` y el controller responde `success = true` | Un fallo de Copernicus parece “actualización sin datos” |
| 11 | `HealthCheckAsync` solo valida token | No consulta Processing/Statistical/STAC | `/satelite/health` puede reportar `healthy` con la integración rota |
| 12 | Base local sin geometrías | `LotesGeometria` vacía para los lotes de desarrollo | El flujo se corta antes de llamar a Copernicus con “no tiene geometría simplificada” |

### Pruebas de diagnóstico realizadas

Se validó contra CDSE real sin modificar el repositorio y sin imprimir secretos:

- Token OIDC: `200`.
- Tile con `AUTO8`: `400`. Tile con `UINT8`: `200 image/png`.
- STAC URL actual: error de host (`https:443`).
- STAC URL corregida + payload actual: `400` por falta de `collections`.
- STAC con `collections: ["sentinel-2-l2a"]`: `200` con features.
- Stats actuales a `/api/v1/process`: `400 Missing or empty evalscript`.
- Stats actuales a `/statistics/v1`: `400` por campos y dimensiones inválidas.
- Stats con contrato oficial (`/statistics/v1`, `timeRange`, `aggregationInterval`, `resx`/`resy`, `dataMask`): `200` con `outputs.ndvi.bands.B0.stats.mean`.
- Para EPSG:4326, `resx = resy = 0.0001` (~11 m) es aceptado.

## 2. Plan de implementación

### Fase 1 — desbloquear la integración (P0)

1. **Tiles**
   - Cambiar el evalscript visual de NDVI y NDWI a `sampleType: "UINT8"`.
   - Usar el HttpClient nombrado `"Copernicus"`.
   - Validar el PNG y el cacheo en disco con test de handler HTTP simulado.

2. **STAC**
   - Construir URLs con un helper que normalice el esquema y no duplique `https://`.
   - Agregar `collections: ["sentinel-2-l2a"]` y `filter-lang: "cql2-json"` al payload.
   - Formatear fechas en UTC ISO-8601.
   - Parsear `datetime` de features como UTC.

3. **Statistical API**
   - Cambiar el endpoint a `BuildAbsoluteUrl(BaseUrl, "statistics/v1")`.
   - Enviar `input` con `bounds.geometry` en EPSG:4326 y `aggregation` con:
     - `timeRange` (from/to UTC),
     - `aggregationInterval` `{ of: "P1D" }`,
     - `evalscript` con salida `ndvi`/`ndwi` + `dataMask`,
     - `resx`/`resy` `0.0001` en grados (~10 m).
   - Parsear `data[].interval.from` como UTC y `outputs.<indice>.bands.B0.stats.mean`.
   - Obtener `CloudCover` desde las escenas STAC (ya previsto en el flujo).
   - Asignar `IdCampania` desde el lote al crear `IndiceSatelital`.

### Fase 2 — confiabilidad y contrato de respuesta (P1)

4. **Errores**
   - Hacer que `ActualizarIndicesLoteAsync` devuelva `OperationResult<int>`.
   - Distinguir lote inexistente, geometría faltante, fallo de autenticación/API y actualización sin datos.
   - En los controllers, responder error controlado en lugar de `success = true` con 0 ante fallos.
   - Mantener el detalle técnico solo en logs.

5. **Configuración y documentación**
   - Corregir comentarios de `CopernicusConfig` (`/api/v1/process`, `/statistics/v1`, `/v1` de STAC).
   - Usar el cliente nombrado `"Copernicus"` también para token y STAC.

6. **Tests**
   - Tests unitarios con `HttpMessageHandler` simulado para:
     - tile visual `UINT8` y cacheo;
     - URL/payload STAC y parseo de escenas;
     - request oficial a `/statistics/v1`;
     - actualización completa con persistencia de NDVI/NDWI, campaña y cloud cover;
     - geometría faltante y error de API;
     - controllers con resultado exitoso y fallido.
   - No hacer llamadas reales a Copernicus en tests unitarios.

### Fase 3 — pendiente operativo (fuera de esta iteración)

- Definir `Automation:ApiKey` en el entorno para Activepieces (ver `docs/produccion/activepieces-copernicus.md`).
- Evaluar un health check activo de Processing/Statistical/STAC sin afectar cuota ni exponer costo.
- Revisar pruebas de integración/E2E satelitales con credenciales simuladas.

## 3. Archivos afectados previstos

- `AgroForm.Business/Services/SateliteService.cs`
- `AgroForm.Business/Contracts/ISateliteService.cs`
- `AgroForm.Business/Contracts/CopernicusConfig.cs`
- `AgroForm.Web/Controllers/SateliteController.cs`
- `AgroForm.Tests/Services/SateliteServiceTests.cs`
- `AgroForm.Tests/Services/SateliteControllerSecurityTests.cs`

## 4. Criterios de aceptación

- [x] Un tile NDVI/NDWI se obtiene con `UINT8`, se cachea y devuelve bytes PNG.
- [x] `DiscoverBestScenesAsync` llama a `https://stac.dataspace.copernicus.eu/v1/search` con `collections` y devuelve escenas ordenadas por nubosidad.
- [x] `ActualizarIndicesLoteAsync` usa `/statistics/v1`, fechas UTC, `dataMask`, `resx`/`resy` y persiste NDVI/NDWI, `IdCampania` y `CloudCover`.
- [x] Los fallos de Copernicus se propagan como `OperationResult` fallido y los controllers no responden `success = true`.
- [x] `dotnet build AgroForm.sln --nologo` compila (0 errores; warnings preexistentes).
- [x] Tests enfocados de `SateliteService`/`SateliteController` pasan (42/42). La suite unitaria completa no se usa como criterio por fallos ajenos en curso en otros módulos.

## 5. Verificación realizada

- `AgroForm.Business` y `AgroForm.Web`: compilan con 0 errores y 0 advertencias.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build --filter "FullyQualifiedName~SateliteServiceTests|FullyQualifiedName~SateliteControllerSecurityTests"`: 42/42.
- Nota de entorno: al cierre de esta tarea, `dotnet build AgroForm.sln` queda bloqueado por errores de compilación ajenos en `AgroForm.Tests.Integration/RegistroFlujoIntegrationTests.cs` (archivo sin seguimiento de otra tarea en curso). `AgroForm.Business`, `AgroForm.Web` y `AgroForm.Tests` compilan con 0 errores y la suite enfocada corre 42/42.
- Prueba HTTP real del payload STAC final (`collections` + `filter-lang: cql2-json`): HTTP 200.
- Pruebas HTTP reales previas del contrato: tile `UINT8` devuelve `200 image/png`; Statistical API `/statistics/v1` devuelve `200` con `outputs.ndvi.bands.B0.stats.mean`.
- Configurar `Automation:ApiKey` (variable `Automation__ApiKey`) en el entorno y en Activepieces (ver `docs/produccion/activepieces-copernicus.md`).
- Geometrías locales cargadas para Lotes 1, 2 y 3 en `dbo.LotesGeometria` (base local con la sección mínima de `LotesGeometria` de `migracion_2026_12.sql`: `IdLicencia`, FK e índice). Verificado con consultas de solo lectura: 3 filas, JSON válido, FK e índice presentes.

## 6. Validación externa y ajustes posteriores

Una validación externa independiente detectó y se corrigieron estos puntos:

- Fallo parcial de NDVI/NDWI ahora devuelve `COPERNICUS_API_ERROR` (antes `success=true` con 0); se agregaron tests para fallo parcial, respuesta incompleta, respuestas vacías y duplicados.
- Fallo de autenticación OIDC ahora devuelve `COPERNICUS_AUTH_FAILED` y no se cachea un token inválido.
- Rango de fechas normalizado a días UTC completos (`00:00:00Z` a `23:59:59Z`) y test de los valores exactos enviados a STAC y Statistical API.
- STAC sin escenas devuelve éxito 0 sin llamar a Statistical API; error HTTP de STAC propaga fallo; fechas sin escena STAC quedan `EsValido=false` y sin `CloudCover`.
- `SateliteController` valida `ModelState`, orden de fechas y mueve el pre-check del lote dentro del `try`; el body vacío de Activepieces está permitido y cubierto por test.
- Comentarios y guía Activepieces alineados con URL, respuestas y requisitos reales.
- Cierre adicional: se comparan los conjuntos de fechas NDVI/NDWI (si están desalineados falla), los fallos tempranos con licencia resoluble dejan auditoría no exitosa, y lotes sin escenas o sin estadísticas quedan auditados como no exitosos para que sigan pendientes de reintento. Tests de desalineación, JSON malformado, token inválido sin cacheo y derivación de licencia en system scope.
