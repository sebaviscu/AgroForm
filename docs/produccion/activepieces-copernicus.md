# Automatización satelital con Activepieces

- **Fecha:** 21 de diciembre de 2026
- **Alcance:** integración de Activepieces con los endpoints satelitales de AgroForm (Copernicus Data Space Ecosystem).
- **Guía de automatización:** [`activepieces-copernicus.md`](activepieces-copernicus.md)
- **Cómo usamos la integración:** [`copernicus-integracion.md`](copernicus-integracion.md)
- **Reemplaza:** el esquema anterior basado en n8n.

## 1. Arquitectura

Activepieces actúa solo como **orquestador programado**:

1. Dispara un flujo según cron (por ejemplo, todos los días).
2. Consulta a AgroForm los lotes pendientes de actualizar por licencia.
3. Por cada lote, invoca la actualización satelital.
4. AgroForm llama a Copernicus (OIDC + STAC + Statistical API), persiste
   `IndicesSatelitales` y registra `LogsConsultasSatelitales`.

Activepieces **no** habla directamente con Copernicus ni con SQL Server, y nunca
recibe las credenciales de Copernicus. Solo necesita una URL base y la API key de
automatización.

## 2. Configuración en AgroForm

Variables de entorno / secretos:

- `Automation__ApiKey`: API key compartida para Activepieces (32+ bytes generados
  con CSPRNG). Si está vacía, los endpoints con API key devuelven `401`.
- `Copernicus__ClientId` / `Copernicus__ClientSecret`: credenciales OAuth de CDSE.
- `Copernicus__TileCacheRoot`: opcional, caché de tiles.

Prerrequisito de datos:

- El lote debe tener fila en `dbo.LotesGeometria` con `GeometriaSimplificada` en
  GeoJSON EPSG:4326. Si falta, el endpoint devuelve `409` con código interno
  `GEOMETRY_MISSING` en logs.

En desarrollo, `Automation:ApiKey` va en `AgroForm.Web/appsettings.Development.json` (ignorado por Git) o en user-secrets; en producción, en `appsettings.Production.json` local ignorado o en bóveda/variables de entorno. Nunca versionar `appsettings*.json` reales.

## 3. Contrato HTTP para Activepieces

Base URL de ejemplo: `https://<host-agroform>`. Todas las llamadas usan HTTPS y
el header:

```http
x-api-key: <Automation__ApiKey>
```

### 3.1. Listar lotes pendientes

```http
GET /satelite/pendientes?idLicencia={idLicencia}&diasSinActualizar=5
```

- `idLicencia`: **obligatorio** en llamadas con API key.
- `diasSinActualizar`: opcional, default `5`.

Respuesta `200`:

```json
{
  "success": true,
  "message": "Se encontraron 2 lotes pendientes de actualización",
  "object": [
    {
      "idLote": 1,
      "nombreLote": "Lote 1",
      "idCampo": 1,
      "nombreCampo": "Campo 1",
      "ultimaConsulta": null,
      "diasSinActualizar": 999,
      "geometriaSimplificada": "{...}"
    }
  ]
}
```

Errores y comportamiento: `401` API key inválida; `400` falta `idLicencia`.
Si el servicio no puede leer pendientes, devuelve `200` con `object: []` y
registra el error en logs; no interpretar una lista vacía como garantía de que
no hubo fallo. Un `500` solo corresponde a un error no controlado del controller.

### 3.2. Actualizar un lote

```http
POST /satelite/api/actualizar/{idLote}
Content-Type: application/json
x-api-key: <Automation__ApiKey>

{ "fechaDesde": "2026-11-21", "fechaHasta": "2026-12-21" }
```

El body es **opcional**: Activepieces puede invocar el POST sin body y AgroForm
usa el rango por defecto (últimos 30 días). `fechaDesde` y `fechaHasta` también
son opcionales y aceptan `YYYY-MM-DD`.

Respuestas:

| Código | Significado |
| --- | --- |
| `200` | Actualización ejecutada; `registrosInsertados` puede ser `0` si las fechas ya estaban persistidas o si no hubo escenas disponibles en el rango |
| `400` | JSON/fechas inválidas o `fechaDesde` posterior a `fechaHasta` |
| `401` | API key inválida |
| `404` | Lote inexistente (con API key); con cookie, además, lote de otra licencia |
| `409` | El lote no tiene geometría simplificada cargada |
| `429` | Ya se pidió actualización de ese lote hace menos de 60 segundos |
| `502` | Error de Copernicus (OIDC, STAC o Statistical API) o estadísticas incompletas; revisar logs de AgroForm |
| `500` | Error inesperado del controller |

La licencia se deriva del propio lote y la operación corre en un system scope
explícito; el flujo externo no puede elegir otra licencia para ese lote. La API
key es global y habilita la actualización de cualquier lote existente: tratarla
como una credencial crítica y restringir su custodia al flujo de Activepieces.

## 4. Flujo recomendado en Activepieces

1. **Schedule trigger**: ejecución diaria (por ejemplo 07:00 ART). Si el cron de
   Activepieces corre en UTC, programar 10:00 UTC para 07:00 ART. Ajustar según
   la zona horaria configurada en el workspace.
2. **Variable/lista de licencias**: definir `LICENCIAS` como lista de IDs activos
   (por ejemplo `[1]` en desarrollo; todas las licencias activas en producción) o
   crear un flujo por licencia.
3. **Loop sobre licencias**:
   - **HTTP Request GET** `{BASE_URL}/satelite/pendientes` con query
     `idLicencia` y header `x-api-key`.
   - Leer `object` de la respuesta (lista de lotes).
4. **Loop secuencial sobre lotes**:
   - **HTTP Request POST** `{BASE_URL}/satelite/api/actualizar/{idLote}` con
     header `x-api-key` y, opcionalmente, body con fechas.
   - Configurar timeout amplio (la consulta a Copernicus puede tardar decenas de
     segundos; sugerido 120 s).
   - No paralelizar el mismo `idLote`: el backend aplica rate limit de 60 s.
5. **Manejo de errores**:
   - `429`: esperar o dejar para el próximo ciclo.
   - `409`: alertar que falta cargar `LotesGeometria`.
   - `502`: reintentar más tarde y revisar `AgroForm.Web/logs/logfile*.txt` y
     `/satelite/health`.
   - `401`: revisar sincronización de `Automation__ApiKey`.
   - Continuar con el siguiente lote para que un error no bloquee el resto.

Pseudo-flujo:

```text
Schedule (diario)
  -> por cada licencia en LICENCIAS
      GET /satelite/pendientes?idLicencia={licencia}&diasSinActualizar=5
      -> por cada item en response.object
          POST /satelite/api/actualizar/{item.idLote}
          (timeout 120s, guardar resultado/errores)
```

## 5. Seguridad y operación

- Guardar la API key en variables/connections secretas de Activepieces, no en
  nodos de texto plano ni en el export del flujo.
- No enviar la API key por query string; siempre en header `x-api-key`.
- Rotar `Automation__ApiKey` coordinadamente con Activepieces: ambas partes
  deben actualizarse en la misma ventana (el backend acepta una sola key).
- Restringir egreso de red de Activepieces al host HTTPS de AgroForm si es
  posible.
- Respaldar la configuración de Activepieces (flujos, variables, credenciales)
  según el mismo esquema de backup del resto de la automatización.
- Monitorear el historial de ejecuciones de Activepieces y los logs de AgroForm.
  `/satelite/health` solo valida el token OIDC contra Copernicus.
- Verificar la licencia vigente de Activepieces y el modelo de despliegue
  (self-hosted o cloud) antes de llevarlo a producción.

## 6. Prueba manual

Con la app corriendo y `Automation__ApiKey` configurada:

```powershell
$base = "https://localhost:7001"
$key = Read-Host "Automation__ApiKey" -MaskInput

$pendientes = Invoke-RestMethod `
  -Uri "$base/satelite/pendientes?idLicencia=1&diasSinActualizar=5" `
  -Headers @{ "x-api-key" = $key }
$pendientes | ConvertTo-Json -Depth 5

$idLote = $pendientes.object[0].idLote
$resultado = Invoke-RestMethod `
  -Method Post `
  -Uri "$base/satelite/api/actualizar/$idLote" `
  -Headers @{ "x-api-key" = $key }
$resultado | ConvertTo-Json -Depth 5
```

Sin body debe funcionar igual. Luego verificar en los logs/BD que aparezcan
registros en `LogsConsultasSatelitales` y `IndicesSatelitales`, y consultar el
reporte del campo desde la UI. `GET /satelite/indices/lote/{idLote}` requiere
sesión por cookie, no sirve con `x-api-key`.
