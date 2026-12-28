# ADR 0004 — Branding visual por licencia, branding por cliente y emails transaccionales

- **Fecha:** 27 de diciembre de 2026 (actualizado 28/12/2026)
- **Estado:** Aceptado e implementado. Branding visual **por licencia** (B1), branding **por cliente** (B5) y branding de **emails transaccionales** (B6) cerrados en desarrollo el 28/12/2026. Las pruebas reales de envío (Resend/D3) y la UAT quedan en la Ola G/H.
- **Alcance:** decisión de alcance y requisitos técnicos/seguridad para la marca blanca de RindeCampo.
- **Documentos relacionados:** `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`, `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` (B5/B6), `docs/producto/implementacion-fase-2-2026-12-26.md`.

## Contexto

La licencia es el tenant con RLS en SQL Server (`IdLicencia`). El plan Asesor/Empresa necesita mostrar su marca en los entregables que comparte con productores y clientes (PDF de cierre, portal público, reporte compartido y portal autenticado del productor).

En Fase 2 se implementó B1: `MarcaAsesor` (una configuración por licencia) con nombre comercial, contacto, logo y colores/texto de pie, condicionada por el plan (`PermiteMarcaAsesor`, fail-closed). Quedaron pendientes dos incrementos opcionales:

- **B5:** marca/plantilla distinta para cada cliente de la cartera (`ClienteAsesor`).
- **B6:** marca del asesor en emails transaccionales (activación, avisos de suscripción, alertas por email).

## Decisión

### 1. Branding visual actual: por licencia, con fallback a RindeCampo

Se mantiene como alcance implementado y estable:

- **Modelo:** una fila `MarcaAsesor` por licencia (`ITenantEntity`). Campos: `NombreComercial`, `EmailContacto`, `TelefonoContacto`, `ColorPrimario`, `ColorSecundario`, `TextoPie`, logo (PNG/JPG/WebP) y versión del logo.
- **Validaciones:** colores hex `#RGB`/`#RRGGBB` normalizados; para uso visual se descartan colores demasiado claros (contraste mínimo sobre blanco) y se calcula color de texto contrastante; `TextoPie` ≤500 caracteres sin caracteres de control; logo ≤512 KB validado por magic bytes, extensión y dimensiones reales (≤2048 px por lado); nombre obligatorio ≤150; email/teléfono validados. Texto y datos se escapan en HTML.
- **Plan:** `PermiteMarcaAsesor` fail-closed. En Plan Gratuito la lectura devuelve marca vacía, la escritura se bloquea con límite de plan y los entregables usan la marca RindeCampo.
- **Aplicación:** `PdfService` (colores/cabecera/pie del cierre), `Portal/Ver`, `ReporteCompartido/Ver` y `Portal/MiPortal` (variables CSS seguras `--rc-brand-*`, logo data URI validado, pie escapado). Si no hay marca o el plan no la permite, se aplica el fallback visual de RindeCampo.
- **Límites actuales:** no hay subdominio ni dominio propio por asesor/cliente, ni plantillas múltiples por campaña; hay una marca base por licencia y opcionalmente una marca por cliente de la cartera (B5). Los emails transaccionales usan la marca de la licencia en alertas/suscripción (B6, sección 3) y RindeCampo en activación pública.

### 2. B5 — Branding por cliente: implementado (28/12/2026)

Se implementó el incremento aprobado para cerrar desarrollo, manteniendo la marca por licencia como base y el fallback RindeCampo:

1. **Modelo y esquema:** entidad `MarcaClienteAsesor` (`ITenantEntity`, tabla `dbo.MarcasClienteAsesor`) con `IdClienteAsesor`, nombre comercial, contacto, colores, texto de pie y logo; índice único `(IdLicencia, IdClienteAsesor)`, FK simple y compuesta por licencia, RLS estricta (1 FILTER + 3 BLOCK), grants por tabla e índices en `base_datos.sql`, `migracion_2027_04.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql`. La marca de licencia (`MarcasAsesor`) no se alteró.
2. **Precedencia y resolución server-side:** `MarcaAsesorResolucion.ResolverMarcaEfectivaAsync` resuelve marca de cliente → marca de licencia → `null` (fallback RindeCampo), siempre con `PermiteMarcaAsesor` fail-closed. `MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync` devuelve un cliente solo si todos los lotes de la campaña (o del campo dentro de la campaña) pertenecen al mismo cliente no nulo; con campaña compartida o mezcla devuelve `null` y se usa la marca de licencia. Nunca se infiere el cliente desde query string.
3. **Aplicación:** `MiPortal` usa el `IdClienteAsesor` del claim/sesión solo si la campaña es exclusiva; portal público y PDF usan exclusividad de campaña/campo; `ReporteCompartidoService` y `CierreCampaniaService` resuelven por campaña exclusiva del reporte. `PdfService` recibe la marca efectiva mapeada a `MarcaAsesor` (colores/logo/pie ya soportados).
4. **Validación y seguridad:** se reutilizan las validaciones de `MarcaAsesorService`/`MarcaAsesorBranding` (nombre ≤150, email/teléfono, hex normalizado y contraste, texto ≤500 sin controles, logo PNG/JPG/WebP ≤512 KB y dimensiones ≤2048 px por lado validadas por magic bytes/extensión/content type), con escaping en HTML/PDF y CSP respetada. Los endpoints de `MarcaAsesorController` aceptan `idClienteAsesor` opcional (query), exigen Administrador/SuperAdmin y CSRF, y validan pertenencia a la licencia (`NOT_FOUND` para cliente ajeno/inexistente, `PLAN_LIMIT`/`FORBIDDEN` según plan). Una marca de cliente sin nombre no tapa la marca de licencia: el resolver cae a licencia/RindeCampo hasta que tenga nombre.
5. **UI:** en `/ClienteAsesor/Index` cada cliente tiene acción **Marca** (solo Administrador/SuperAdmin) con modal de datos, colores, pie y logo; consume los mismos endpoints de `MarcaAsesor` con `idClienteAsesor`. Sin inline/HTML crudo; tests JS y de seguridad estáticos.
6. **Fuera de alcance:** subdominio por asesor/cliente o dominio propio/custom domain (wildcard/DNS/certificado) sigue para Fase 3.

### 3. B6 — Branding de emails transaccionales: implementado (28/12/2026)

Se implementó el branding de emails por licencia con dominio verificado de RindeCampo, sin cambiar el remitente y sin modelo nuevo en `EmailEnviado`:

1. **Contexto explícito y DTO seguro:** `IEmailService` recibe un `MarcaEmailDto?` opcional al final de `EnviarActivacionCuentaAsync` y `EnviarAvisoSuscripcionAsync`. `EmailMarcaHelper` construye el DTO desde `MarcaAsesor`/`MarcaAsesorPublicaDto` con saneamiento: nombre obligatorio sin CR/LF/controles (máx. 150; las comillas se eliminan del display name del remitente y el nombre se escapa en HTML), contacto sin controles, colores seguros, texto de pie normalizado y `LogoDataUri` solo `data:image/(png|jpeg|webp);base64,` validado (≤1 MB). Si no hay nombre utilizable el DTO es `null` (fallback RindeCampo).
2. **Remitente y plantillas:** `EmailService` mantiene intacto el dominio `Email:FromAddress`; con marca usa el display name `"{nombre} vía RindeCampo"` (saneado contra header injection) y `Emisor` equivalente en la auditoría. Las plantillas fijas llevan nombre/colores/logo/pie/contacto escapados con `WebUtility.HtmlEncode` y aclaraciones “vía RindeCampo”; sin HTML/CSS/JS arbitrario. `Reply-To` y `List-Unsubscribe` siguen saliendo solo de configuración. Sin marca, el HTML y `Emisor` son idénticos al comportamiento anterior.
3. **Flujos:** `AlertasService.EnviarEmailAsync` y `SuscripcionAvisos.EnviarEmailsAsync` (suscripción) resuelven la marca de la licencia en servidor con `MarcaAsesorResolucion.ResolverMarcaEfectivaAsync` dentro del scope de sistema existente (fallback RindeCampo ante error o plan sin marca). `RegistroService` (activación/reenvío público) envía con `marca: null` (RindeCampo) según el criterio de flujo sin contexto. No se agregaron scopes de sistema nuevos.
4. **Auditoría y límites:** `EmailEnviado` sigue siendo global/system-only por RLS, sin cambios de esquema; se registra destinatario/asunto/estado/error/`Emisor` como antes. Dominio propio o `From` por tenant y validación legal/entregabilidad adicional de Resend quedan fuera de B6 y requieren aprobación específica.

### 4. Criterio de activación y no bloqueo

- B5 y B6 quedaron implementados al 28/12/2026 por instrucción del owner para cerrar el desarrollo; su validación real de envío/uso con design partners corresponde a D3/UAT (Ola G/H), sin bloquear el cierre de código.
- Cualquier cambio posterior de B5/B6 debe respetar el aislamiento por licencia (RLS), el alcance por `ClienteAsesor`, la validación de marca existente y la CSP, y venir acompañado de pruebas de regresión y actualización de runbooks.

## Consecuencias

- Comportamiento vigente: marca visual por cliente cuando el alcance es exclusivo (con fallback a marca de licencia y luego RindeCampo) en PDF/portal/reporte/`MiPortal`/órdenes de trabajo; emails transaccionales de alertas y suscripción con nombre visible + pie/logo del asesor dentro del dominio verificado de RindeCampo; activación pública con marca RindeCampo.
- La cobertura de tests incluye unitarios de servicio/controller, integración SQL/RLS de `MarcasClienteAsesor`, tests JS de UI y tests de plantillas/header injection/fallback de emails.
