# ADR 0004 — Branding visual por licencia, branding por cliente y emails transaccionales

- **Fecha:** 27 de diciembre de 2026
- **Estado:** Aceptado. Branding visual **por licencia** implementado (B1). Branding **por cliente** (B5) y branding de **emails transaccionales** (B6) quedan diferidos/pendientes de aprobación del owner.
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
- **Validaciones:** colores hex `#RGB`/`#RRGGBB` normalizados; para uso visual se descartan colores demasiado claros (contraste mínimo sobre blanco) y se calcula color de texto contrastante; `TextoPie` ≤500 caracteres sin caracteres de control; logo ≤512 KB validado por magic bytes y extensión; nombre obligatorio ≤150; email/teléfono validados. Texto y datos se escapan en HTML.
- **Plan:** `PermiteMarcaAsesor` fail-closed. En Plan Gratuito la lectura devuelve marca vacía, la escritura se bloquea con límite de plan y los entregables usan la marca RindeCampo.
- **Aplicación:** `PdfService` (colores/cabecera/pie del cierre), `Portal/Ver`, `ReporteCompartido/Ver` y `Portal/MiPortal` (variables CSS seguras `--rc-brand-*`, logo data URI validado, pie escapado). Si no hay marca o el plan no la permite, se aplica el fallback visual de RindeCampo.
- **Límites actuales:** no hay subdominio ni dominio propio por asesor/cliente, ni plantillas múltiples por campaña; una licencia tiene una sola marca visual. Los emails no usan `MarcaAsesor` (ver punto 3).

### 2. B5 — Branding por cliente: diferido

No se implementa en Fase 2. Motivos:

- El MVP de Asesor/Empresa ya cubre la necesidad principal con una marca por licencia en PDF y portal; no hay evidencia de demanda validada de una marca distinta por cada productor de la cartera.
- Introduce precedencia y mantenimiento adicionales (marca de licencia vs. marca de cliente vs. fallback), más UI de administración, migración SQL manual y pruebas de aislamiento entre clientes dentro de la misma licencia.
- El portal público actual (`EnlacePortalPublico`) se asocia a campaña/campo y no a un cliente; definir marca por cliente sin asociar el enlace al cliente podría mostrar la marca equivocada o filtrar información de cartera.
- No debe comprometer el aislamiento multi-licencia ni debilitar el fail-closed por plan o la resolución server-side del alcance.

**Si el owner lo aprueba más adelante, requisitos mínimos:**

1. **Modelo:** preferentemente una entidad separada `MarcaClienteAsesor` (`ITenantEntity`, una por cliente activo de la licencia) o, si se evalúa extender `MarcaAsesor`, una clave nullable `IdClienteAsesor` con unicidad `(IdLicencia, IdClienteAsesor)` y migración manual idempotente (sin EF migrations). No cambiar la marca de licencia existente sin backfill/rollback.
2. **Precedencia:** marca de cliente (si existe, está activa y el plan lo permite) → marca de la licencia → marca RindeCampo. La precedencia se resuelve en el servidor.
3. **Resolución server-side:** en `MiPortal` se usa el `IdClienteAsesor` del claim/sesión (nunca un parámetro del request); en PDF/portal desde administración se resuelve por la campaña/campo/cliente seleccionado y validado contra la licencia. En campañas compartidas por varios clientes se usa la marca de la licencia, nunca la de uno de los clientes. Para el portal público, sólo aplicar marca por cliente si el enlace se asocia explícitamente al cliente (o la campaña es exclusiva de ese cliente) y el enlace sigue siendo válido; no inferir el cliente desde query string.
4. **Validación y seguridad:** reutilizar `MarcaAsesorBranding` (hex normalizado, contraste, texto ≤500 sin controles, logo validado); escapar todo dato en HTML/PDF; no permitir HTML/CSS/JS arbitrario ni romper CSP; mismo bloqueo por plan `PermiteMarcaAsesor` (o entitlement de add-on si se decide aparte, fail-closed).
5. **UI y permisos:** sólo Administrador/SuperAdmin de la licencia configura marcas; roles de solo lectura acotada no escriben. La marca de cliente no expone datos de otros clientes ni permite IDOR.
6. **Pruebas y documentación:** tests unitarios/integración/JS de precedencia, fallback, plan, aislamiento entre clientes y licencias, XSS/CSP y PDF/portal; actualizar este ADR y el runbook de onboarding.
7. **Fuera de alcance:** subdominio por asesor o dominio propio/custom domain (wildcard/DNS/certificado) queda para Fase 3 o evaluación de infraestructura aparte, no incluido en B5.

### 3. B6 — Branding de emails transaccionales: diferido

No se implementa en Fase 2. El email transaccional actual (`EmailService`) usa configuración **global**:

- Remitente y dominio verificado de Resend (`Email:FromAddress`, `Email:FromName` con fallback `RindeCampo`), logo público de RindeCampo (`App:PublicBaseUrl/images/logo.png`) y plantillas HTML estáticas propias.
- No recibe contexto de licencia/cliente y se usa desde flujos muy distintos: activación de cuenta (registro), avisos de suscripción y alertas por email desde `AlertasService`; el registro crea la licencia, pero la llamada al servicio de email no le pasa ese contexto.
- La auditoría `EmailEnviado` es global y system-only por RLS; no está modelada por licencia ni pensada para exponer plantillas de marca por tenant.
- Resend exige dominio/remitente verificado (SPF/DKIM/DMARC). Permitir remitentes arbitrarios por usuario/licencia habilitaría suplantación o degradación de entregabilidad.

**Riesgos si se hiciera sin diseño:** suplantación de remitente/phishing con marca ajena, inyección de cabeceras o HTML en plantillas, fuga de datos entre licencias, envíos no deseados o sanciones del proveedor, confusión en flujos sin contexto de cliente (por ejemplo, activación de cuenta o avisos de plataforma), y debilitamiento de RLS/auditoría al asociar `EmailEnviado` a tenants.

**Si el owner lo aprueba más adelante, requisitos mínimos y enfoque recomendado:**

1. **Contexto explícito:** pasar de forma explícita (no implícita) la licencia/cliente al servicio de email en cada flujo; si el flujo no tiene contexto (p. ej. activación pública), usar marca RindeCampo. Resolver la marca en servidor y nunca admitir `From`, `Reply-To`, cabeceras ni HTML desde el request.
2. **Enfoque por etapas:** recomendado empezar por marca **acotada dentro del dominio verificado de RindeCampo** (nombre visible y pie/contacto/logo controlados, con texto que deje claro que el envío es de RindeCampo o "vía RindeCampo"), sin cambiar el dominio `From`. Evaluar dominios por tenant sólo si hay caso de negocio, verificación DNS/SPF/DKIM/DMARC por cliente y presupuesto operativo; no hacerlo en MVP.
3. **Plantillas seguras:** HTML generado por plantilla fija con escaping estricto de nombre/contacto/logo; sin HTML/CSS/JS arbitrario del asesor; validar colores/logos con las mismas reglas de B1; evitar cabeceras controladas por el usuario (prevenir header injection).
4. **Plan y permisos:** aplicar `PermiteMarcaAsesor` (o entitlement del add-on) fail-closed; sólo Administrador configura; fallback a RindeCampo.
5. **Auditoría y privacidad:** mantener `EmailEnviado` con RLS global/system-only o, si se agrega `IdLicencia`, hacerlo con query filter/write guard/RLS y pruebas de integración; registrar destinatario/asunto/estado/error sin filtrar datos a otras licencias; respetar opt-out/baja de alertas y buenas prácticas de consentimiento (Ley 25.326 y requisitos de Resend, a validar con asesor legal).
6. **Entregabilidad y abuso:** mantener SPF/DKIM/DMARC del dominio de envío, monitorear rebotes/reputación, limitar tasa y no permitir remitentes ni Reply-To arbitrarios sin verificación.
7. **Pruebas:** contenido/escaping/plan/fallback, ausencia de inyección de cabeceras, no envío con contexto inválido, tests de flujos de activación/alertas/suscripción y verificación de que el dominio/remitente sigue siendo el verificado. Documentar en runbook de Resend/despliegue.
8. **Decisión legal/comercial:** validar si el asesor puede figurar como remitente visible y qué textos legales/opt-out corresponden antes de habilitarlo.

### 4. Criterio de activación y no bloqueo

- B5 y B6 **no son bloqueantes** para el lanzamiento ni para el gate de Fase 2; el branding por licencia ya cumplido (B1) es el alcance vendible.
- Cualquiera de los dos se activa sólo con aprobación del owner, caso de uso validado con design partners, presupuesto/estimación y revisión de seguridad. Si no hay demanda, permanecen en backlog/Fase 3.
- La UI y la documentación no deben prometer marca por cliente ni emails con marca del asesor mientras no estén implementados.

## Consecuencias

- El comportamiento actual queda documentado: una marca visual por licencia en PDF/portal/reporte/`MiPortal`, con fallback RindeCampo y bloqueo por plan; emails con remitente y plantilla globales de RindeCampo.
- Cualquier cambio futuro de B5 o B6 debe respetar el aislamiento por licencia (RLS), el alcance por `ClienteAsesor`, la validación de marca existente y la CSP, y venir acompañado de pruebas de regresión y actualización de runbooks.
