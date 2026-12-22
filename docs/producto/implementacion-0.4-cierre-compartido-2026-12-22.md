# Implementación Fase 0 — Ola 2 (sub-etapa 0.4): cierre compartible y marca del asesor

- **Fecha:** 22 de diciembre de 2026
- **Alcance:** link público de solo lectura del cierre de campaña (resumen + PDF), token con expiración/revocación, página pública, configuración de marca por licencia y aplicación en el PDF.
- **Plan marco:** `plans/plan-fase-0-2026-12.md` (sección 6).
- **Método:** subagentes backend y frontend en paralelo con archivos disjuntos, integración del orquestador (menú), revisión independiente con `agroform-reviewer` (0 bloqueantes, 5 observaciones bajas) y corrección de las observaciones.
- **Estado:** implementado, revisado y verificado; sin deploy ni DDL sobre bases existentes.

## Decisiones cerradas con el usuario

- **Compartir:** link público sin login que muestra una **página de resumen de solo lectura** y permite **descargar el PDF**. Token aleatorio de 256 bits (base64url) guardado solo como **SHA-256 hex** con índice único; expiración configurable (`ReporteCompartido:ExpiracionDias`, default **30 días**, rango 1..365; UI 7/30/90); **revocable**; `X-Robots-Tag: noindex, nofollow`, `Cache-Control: no-store`; 404 genérico para token inexistente/expirado/revocado/sin reporte.
- **Marca del asesor:** **por licencia**, configurable por Administrador/SuperAdmin: nombre comercial (obligatorio, 150), email (256, validado), teléfono (50, opcional) y logo opcional PNG/JPG/WebP (máx. 512 KB, validación de magic bytes/MIME/extensión; content type canónico; `varbinary(max)` en DB). Se aplica al encabezado del PDF de cierre y al resumen público (logo como `data:` URI). Si falla el logo o no hay marca, el PDF se genera igual con el branding RindeCampo.
- **Configuración:** `ReporteCompartido:ExpiracionDias` documentado en `AgroForm.Web/appsettings.example.json`; `App:PublicBaseUrl` se usa para armar URLs; sin fallback al `Host` del request.

## Backend

**Modelo/SQL/RLS**
- `MarcaAsesor` (`EntityBaseWithLicencia`/`ITenantEntity`, una por licencia, índice único `UX_MarcasAsesor_IdLicencia`).
- `ReporteCompartido` (`EntityBaseWithLicencia` + `IEntityBaseWithCampania`, `IdCampania`, `TokenHash` único, `FechaCreacion`, `FechaExpiracion`, `DiasVigencia`, `Revocado`, `FechaRevocacion`, FK a `Licencias` cascade y a `Campanias` no action + FK compuesta `(IdCampania, IdLicencia)`).
- Tablas en `base_datos.sql`, `migracion_2026_12.sql` (idempotente), índices en `IX_indices.sql`, RLS `FILTER` + `BLOCK` INSERT/UPDATE/DELETE en `rls_multitenancy.sql`.

**Servicios/controllers**
- `MarcaAsesorService` + `MarcaAsesorController`: `GET /MarcaAsesor/Index`, `GET /MarcaAsesor/Get`, `POST /MarcaAsesor/Guardar`, `POST /MarcaAsesor/SubirLogo` (multipart `logo`), `DELETE /MarcaAsesor/EliminarLogo`, `GET /MarcaAsesor/Logo` (autenticado, `no-store`, `nosniff`, `noindex`).
- `ReporteCompartidoService` + `ReporteCompartidoController`: `POST /ReporteCompartido/Crear` (solo Admin/SuperAdmin, antiforgery; exige campaña de la licencia con reporte de cierre; devuelve `{ id, url, token, fechaExpiracion, diasVigencia }` con token en claro solo en esa respuesta), `GET /ReporteCompartido/Listar?idCampania=` (solo Admin/SuperAdmin), `POST /ReporteCompartido/Revocar` (solo Admin/SuperAdmin, idempotente), `[AllowAnonymous] GET /ReporteCompartido/Ver/{token}` (página resumen), `[AllowAnonymous] GET /ReporteCompartido/Descargar/{token}` (PDF). Endpoints públicos con rate limit `reportes`.
- Acceso público: se valida el hash en un `BeginSystemScope` acotado, se cierra, se valida vigencia/revocación y se abre otro scope acotado filtrando explícitamente por `IdLicencia` e `IdCampania`; sin `IgnoreQueryFilters`.
- `PdfService`/`CierreCampaniaService`: overload con marca; encabezado con nombre/contacto/logo tolerante a fallos; footer RindeCampo intacto.
- `Program.cs`: el middleware de tenant no redirige endpoints `[AllowAnonymous]` aunque haya una sesión sin licencia (corrige el caso SuperAdmin logueado abriendo un link público).

## Frontend

- `Views/MarcaAsesor/Index.cshtml` + `wwwroot/js/views/marcaAsesor.js` + `marcaAsesor-core.js`: formulario de marca, subida/preview/eliminación de logo, guardado, validaciones cliente alineadas al backend, CSRF vía `site.js`, CSP estricta.
- `Views/ReporteCompartido/Ver.cshtml` (backend): página pública server-rendered, `Layout = null`, `meta robots noindex,nofollow`, resumen de campaña/marca/costos/cultivos/campos/lotes y botón de descarga del PDF; sin scripts inline/on*/CDN/`@Html.Raw` con datos.
- `Views/Campania/Index.cshtml` + `wwwroot/js/views/campania.js` + `wwwroot/js/views/compartirCierre.js` + `compartirCierre-core.js`: botón **Compartir** solo en campañas `Finalizada`, modal Bootstrap 5 con vigencia 7/30/90 (default 30), generar link, copiar/abrir (URL validada), listar estados/fechas y revocar con confirmación; render con `.text()`/atributos seguros, sin handlers inline.
- `MenuLateral`: enlace **Marca del asesor** → `/MarcaAsesor/Index` (Administración).

## Revisión independiente (`agroform-reviewer`)

Dictamen: **sin bloqueantes** (0 críticos/altos/medios). Observaciones bajas corregidas:

| Observación | Corrección |
|---|---|
| Fallback de URL al `Host` del request si falta `App:PublicBaseUrl` | El controller ya no pasa el `Host` del request al servicio (pasa `null`); se usa `App:PublicBaseUrl` o el default seguro; test con host malicioso |
| `Listar` no exigía rol Administrador | Se agregó `ValidarAutorizacion(Administrador)` + tests de rechazo para Operador/sin rol |
| Botón Compartir visible en campañas `En Curso` sin reporte | Se muestra solo en `Finalizada`; test JS actualizado |
| SuperAdmin logueado sin licencia redirigido al abrir link público | El middleware de tenant omite la redirección para endpoints `[AllowAnonymous]` |
| `ReporteCompartido:ExpiracionDias` ausente en plantilla | Agregado a `appsettings.example.json` |
| Tests faltantes: rate limit en públicos, migración desde esquema previo, rol en `Listar` | Agregados (atributo `EnableRateLimiting` en Ver/Descargar, test de migración creando tablas/índices desde esquema mínimo, tests de rol) |

## Pruebas y verificación

- **Unitarias:** `MarcaAsesorServiceTests`, `MarcaAsesorControllerTests`, `ReporteCompartidoServiceTests`, `ReporteCompartidoControllerTests`, `PdfServiceMarcaAsesorTests`, `CierreCampaniaServiceTests` (marca/PDF).
- **Integración SQL/RLS real:** `ReporteCompartidoIntegrationTests` (esquema/columnas/FKs/índices, migración incremental reaplicada y desde esquema previo, RLS por licencia/system scope, rechazo de escrituras cruzadas, EF/servicios/PDF con marca, revocación).
- **JS:** `marcaAsesor.test.cjs` (47) y `compartirCierre.test.cjs` (47, incluido test del botón solo en Finalizada) → suite JS **248/248**; cobertura **100% líneas/ramas/funciones** de `marcaAsesor-core.js` y `compartirCierre-core.js`; typecheck OK; `security-static.spec.ts` 6/6.
- **Verificación final de la ola:** build 0 errores; suite unitaria completa **1655/1655** (incluye los tests agregados en la corrección de observaciones); integración **68/68**; JS **248/248**; typecheck/list/security-static OK; cobertura coverlet 100% en servicios/controllers/entidades/DTOs/VMs nuevos y código nuevo/modificado de `PdfService`/`CierreCampaniaService`/`AppDbContext`.

## Deuda/pendientes

- Validación con 3 design partners (0.8) para generar/compartir/revocar en condiciones reales.
- Logo embebido como data URI en la página pública: aceptable por límite de 512 KB; si se sube el límite, evaluar endpoint token-scoped.
- No se ejecutó DDL sobre bases existentes ni deploy; para bases existentes correr con backup `migracion_2026_12.sql` → `fks_compuestas.sql` → `IX_indices.sql` → `rls_multitenancy.sql`.
- Futuras mejoras opcionales: botones directos de compartir por WhatsApp/email (hoy copiar link + abrir).
