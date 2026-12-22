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

- **API keys por licencia:** se crean desde los endpoints SuperAdmin `/ApiKey/*` (`POST /ApiKey/Crear`; requieren sesión por cookie y token CSRF, no hay pantalla dedicada todavía) y la clave se muestra una única vez. Se guarda sólo el hash SHA-256 en `dbo.ApiKeysLicencia`; la licencia se resuelve desde la clave y no desde el query string. Emitir una clave por cada licencia que vaya a automatizar.
- `Automation__ApiKey`: clave global **sólo** para los endpoints de sistema `/api/automation/*` (cotizaciones, lluvia global, resumen). No sirve para `/satelite/*`.
- `Copernicus__ClientId` / `Copernicus__ClientSecret`: credenciales OAuth de CDSE.
- `Copernicus__TileCacheRoot`: opcional, caché de tiles.

Prerrequisito de datos:

- El lote debe tener fila en `dbo.LotesGeometria` con `GeometriaSimplificada` en
  GeoJSON EPSG:4326. Si falta, el endpoint devuelve `409` con código interno
  `GEOMETRY_MISSING` en logs.

`Automation:ApiKey` (global) va en `AgroForm.Web/appsettings.Development.json` (ignorado por Git) o en user-secrets; en producción, en `appsettings.Production.json` local ignorado o en bóveda/variables de entorno. Nunca versionar `appsettings*.json` reales. Las API keys por licencia se administran únicamente por endpoints SuperAdmin y se guardan hasheadas en la base.

## 3. Contrato HTTP para Activepieces

Base URL de ejemplo: `https://<host-agroform>`. Todas las llamadas usan HTTPS y
el header:

```http
x-api-key: <API key de la licencia>
```

Cada licencia tiene su propia API key (`agf_<prefijo>_<secreto>`); la clave identifica
la licencia y no da acceso a datos de otra. La API key global `Automation__ApiKey` se
rechaza en estos endpoints.

### 3.1. Listar lotes pendientes

```http
GET /satelite/pendientes?diasSinActualizar=5
```

- La licencia sale de la API key.
- `idLicencia` es opcional; si se envía, debe coincidir con la licencia de la clave
  (si no coincide, `400`).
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

Errores y comportamiento: `401` API key inválida, revocada, expirada o licencia inactiva/prueba vencida; `400` si
`idLicencia` no coincide con la licencia de la clave; `503` si el servicio de autenticación/DB no está disponible (reintentar).
Si el servicio no puede leer pendientes, devuelve `200` con `object: []` y
registra el error en logs; no interpretar una lista vacía como garantía de que
no hubo fallo. Un `500` solo corresponde a un error no controlado del controller.

### 3.2. Actualizar un lote

```http
POST /satelite/api/actualizar/{idLote}
Content-Type: application/json
x-api-key: <API key de la licencia>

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
| `401` | API key inválida, revocada, expirada o licencia inactiva/prueba vencida |
| `404` | Lote inexistente o de otra licencia (con API key o cookie) |
| `409` | El lote no tiene geometría simplificada cargada |
| `429` | Ya se pidió actualización de ese lote hace menos de 60 segundos |
| `502` | Error de Copernicus (OIDC, STAC o Statistical API) o estadísticas incompletas; revisar logs de AgroForm |
| `503` | Servicio de autenticación/base de datos no disponible; reintentar más tarde |
| `500` | Error inesperado del controller |

La licencia se resuelve desde la API key y el lote debe pertenecer a esa misma
licencia; un lote de otra licencia responde `404` y no se actualiza. La operación
corre en un system scope explícito acotado a esa licencia. Cada licencia debe usar
su propia clave; si la clave se filtra, se revoca o rota sin afectar a las demás.

## 4. Flujo recomendado en Activepieces

1. **Schedule trigger**: ejecución diaria (por ejemplo 07:00 ART). Si el cron de
   Activepieces corre en UTC, programar 10:00 UTC para 07:00 ART. Ajustar según
   la zona horaria configurada en el workspace.
2. **Variable/lista de licencias**: definir una credencial/API key distinta por cada
   licencia activa que se vaya a automatizar (o un flujo por licencia).
3. **Loop sobre licencias**:
   - **HTTP Request GET** `{BASE_URL}/satelite/pendientes` con header
     `x-api-key` de esa licencia (y opcionalmente `idLicencia` coincidente).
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
   - `401`: revisar si la API key de esa licencia fue revocada, rotada o expirada
     (el prefijo público permite identificarla en `/ApiKey/Listar`).
   - Continuar con el siguiente lote para que un error no bloquee el resto.

Pseudo-flujo:

```text
Schedule (diario)
  -> por cada licencia en LICENCIAS (con su propia API key)
      GET /satelite/pendientes?diasSinActualizar=5
      -> por cada item en response.object
          POST /satelite/api/actualizar/{item.idLote}
          (timeout 120s, guardar resultado/errores)
```

## 5. Seguridad y operación

- Guardar cada API key de licencia en variables/connections secretas de Activepieces,
  no en nodos de texto plano ni en el export del flujo. Usar una credencial por
  licencia; no compartir la clave global `Automation__ApiKey` con los endpoints
  satelitales (el backend la rechaza).
- No enviar la API key por query string; siempre en header `x-api-key`.
- Crear, revocar y rotar claves desde `/ApiKey/*` (sólo SuperAdmin). La clave en
  texto plano se muestra una única vez; la base guarda sólo su hash SHA-256.
  Al rotar, la clave anterior queda revocada inmediatamente; actualizar la
  credencial de Activepieces con la nueva clave. El rate limit de satélite se
  particiona por prefijo de clave válida (o por usuario/IP si la clave aún no fue
  reconocida).
- Restringir egreso de red de Activepieces al host HTTPS de AgroForm si es
  posible.
- Respaldar la configuración de Activepieces (flujos, variables, credenciales)
  según el mismo esquema de backup del resto de la automatización.
- Monitorear el historial de ejecuciones de Activepieces y los logs de AgroForm.
  `/satelite/health` solo valida el token OIDC contra Copernicus.
- Verificar la licencia vigente de Activepieces y el modelo de despliegue
  (self-hosted o cloud) antes de llevarlo a producción.

## 6. Prueba manual

Con la app corriendo, crear una API key para la licencia desde una sesión
SuperAdmin (`POST /ApiKey/Crear` con `idLicencia`, `nombre` y, opcionalmente,
`fechaExpiracion`). Copiar la clave de la respuesta: no se vuelve a mostrar.

```powershell
$base = "https://localhost:7001"
$key = Read-Host "API key de la licencia" -MaskInput

$pendientes = Invoke-RestMethod `
  -Uri "$base/satelite/pendientes?diasSinActualizar=5" `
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
