# Checklist Ola 0 y pruebas reales (D3) — RindeCampo Fase 2

- **Fecha:** 27 de diciembre de 2026
- **Objetivo:** checklist accionable para owner, operación y desarrollo que ordena las precondiciones de lanzamiento (Ola 0) y las pruebas reales de integraciones (D3) que aún no tienen evidencia.
- **Estado:** **todo lo listado como pendiente en este documento sigue pendiente** hasta que exista evidencia real adjunta en el ticket correspondiente. Este documento no inventa resultados, credenciales, URLs, fechas ni firmas.
- **Audiencia:** Product Owner, Seguridad, DBA, Infraestructura/SRE, Desarrollo, UAT Lead y soporte.
- **Documentos relacionados:** `docs/produccion/index.md`, `docs/produccion/runbook-despliegue.md`, `docs/produccion/runbook-backup-restore.md`, `docs/produccion/runbook-rotacion-secretos.md`, `docs/produccion/observabilidad.md`, `docs/produccion/uat-go-live.md`, `docs/produccion/runbook-onboarding-asesor-y-portal-productor.md`, `docs/seguridad/auditoria-2026-12.md`, `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` (Ola G/D3), `docs/adr/0003-arca-facturacion-electronica.md`, `docs/adr/0004-branding-por-cliente-y-emails.md`.

> **Reglas de uso**
> 1. No pegar secretos, tokens, claves, cookies, certificados ni datos personales reales en este archivo, en el repo, en capturas o en tickets. Registrar **nombre del secreto, fecha, responsable y resultado**, nunca el valor.
> 2. Cada ítem se marca `[x]` sólo con evidencia verificable (captura sanitizada, salida de comando sin secretos, log sanitizado, ticket, fecha/hora y responsable). Si no se ejecutó, queda `[ ]` y se dice explícitamente.
> 3. Las pruebas de integraciones reales se hacen primero en **staging** con cuentas de prueba/sandbox y datos sintéticos o anonimizados. No usar datos de producción ni credenciales de producción en staging.
> 4. Las acciones del owner (altas de cuenta, dominio, certificados, autorización de purga de Git, credenciales) están marcadas **Owner**. Las de infraestructura/DBA/Seguridad **Operación/DBA/Seguridad**; las de aplicación **Dev**.

---

## 0. Responsables y evidencia general

Completar antes de empezar (no dejar `[completar]` en el go-live):

| Rol | Titular | Suplente | Contacto | Fecha/hora de ventana |
|---|---|---|---|---|
| Product Owner | | | | |
| Seguridad | | | | |
| DBA | | | | |
| Infraestructura/SRE | | | | |
| Desarrollo/on-call | | | | |
| UAT Lead | | | | |

Ambientes:

| Ambiente | URL HTTPS | Host SQL | Versión/commit | Fecha de verificación |
|---|---|---|---|---|
| Staging | | | | |
| Producción | | | | |

---

## 1. P0.1 — Rotación de secretos históricos y key ring (bloqueante)

Referencia: `docs/produccion/runbook-rotacion-secretos.md` y `docs/seguridad/auditoria-2026-12.md` (P0.1).
**Regla:** primero rotar, después purgar el historial de Git. No reescribir el historial sin autorización expresa del owner; coordinar clones nuevos y ventana.

### 1.1 Rotación (Owner + Seguridad + DBA + Infraestructura)

- [ ] **Owner/Seguridad:** inventariar secretos históricos y actuales (sin imprimir valores) y definir responsable/fecha de rotación de cada uno.
- [ ] **DBA:** rotar/crear nuevos logins SQL `agroform_app` y `agroform_system` (o nuevos nombres de login), con contraseñas fuertes, `CHECK_POLICY = ON`, sin `sysadmin`/`db_owner`/owner de base; `agroform_app` sólo en `agroform_app_role`, `agroform_system` sólo en `agroform_system_role` y distinto de `SQL`.
- [ ] **Owner/Infraestructura:** rotar `Copernicus__ClientId/ClientSecret` si existe credencial histórica.
- [ ] **Owner/Infraestructura:** rotar `Automation__ApiKey` global (y cualquier job externo que la use).
- [ ] **Owner:** rotar `Email__ResendKey` y verificar dominio/remitente (ver sección 5).
- [ ] **Owner:** rotar credenciales de Mercado Pago (AccessToken/ClientSecret/WebhookSecret) y credenciales de proveedor IA, WhatsApp (AccessToken/AppSecret/VerifyToken) y claves VAPID si ya existen.
- [ ] **Owner/Operación:** rotar credenciales de hosting/deploy (Web Deploy/FTP/panel), storage/backup y cualquier token manual.
- [ ] **Seguridad/Infraestructura:** generar un **key ring nuevo** de DataProtection fuera del repo, del content root y del artefacto (`DataProtection__KeysPath` absoluto), con ACL restringida, backup y sin cifrado implícito aceptado como suficiente (documentar riesgo/controles).
- [ ] **Seguridad:** invalidar el key ring viejo y verificar que cookies emitidas con el key ring anterior sean rechazadas (probar en staging).
- [ ] **DBA/Infraestructura:** verificar que ningún job, monitor, script o perfil externo siga usando credenciales viejas; luego deshabilitar/eliminar credenciales anteriores según ventana de gracia documentada.
- [ ] **Evidencia:** tabla de rotación con fecha, responsable, nombre del secreto (sin valor), verificación y próximo vencimiento; prueba de login/health posterior; sin secretos en logs/tickets.

### 1.2 Purga del historial de Git (Owner autoriza + Seguridad + Dev)

- [ ] **Owner:** autorización escrita para reescribir el historial y coordinar clones nuevos/PRs.
- [ ] **Seguridad/Dev:** purgar del historial `AgroForm.Web/appsettings*.json` reales, `keys/` y cualquier archivo con secretos usando `git filter-repo` o BFG (procedimiento de `runbook-rotacion-secretos.md`, sección 6); preservar backup forense fuera del repo.
- [ ] **Seguridad/Dev:** forzar clones nuevos y avisar a todo el equipo; verificar que `.gitignore` siga cubriendo `appsettings*.json`, `keys/`, `.pubxml`, `.env` y backups.
- [ ] **Seguridad/Dev:** `gitleaks detect --source . --log-opts="--all" --verbose` sobre historial completo **sin hallazgos** (o hallazgos justificados y cerrados); `gitleaks` sobre árbol actual OK.
- [ ] **Dev/CI:** confirmar que el job de secretos en CI escanea full-history y falla ante hallazgos; `dotnet list package --vulnerable` sin vulnerabilidades.
- [ ] **Evidencia:** fecha, commit/rama, salida de `gitleaks` sanitizada, confirmación de clones nuevos y credenciales viejas invalidadas.

---

## 2. Staging y producción: HTTPS, backup/restore, salud y observabilidad

Referencia: `runbook-despliegue.md`, `runbook-backup-restore.md`, `observabilidad.md`.

### 2.1 Configuración y hardening (Owner/Infraestructura/Dev)

- [ ] **Infraestructura/Owner:** dominio y certificado TLS válido; binding HTTPS; redirección HTTP→HTTPS; cookies `Secure`.
- [ ] **Infraestructura/Dev:** `ASPNETCORE_ENVIRONMENT=Production`; `web.config` publicado con `ASPNETCORE_DETAILEDERRORS=false` y `stdoutLogEnabled=false` (verificar copia publicada).
- [ ] **Dev/Infraestructura:** `App__PublicBaseUrl` absoluta y con el dominio real; `AllowedHosts` restringido al dominio (no `*`); `Cors__AllowedOrigins` revisado; `Tenancy__SkipSqlGuard` ausente o `false` en Production/Staging (bypass sólo Development/Testing).
- [ ] **DBA/Infraestructura:** `ConnectionStrings__SQL` y `ConnectionStrings__SQLSystem` configuradas por variable/bóveda, distintas entre sí y por ambiente; `DataProtection__KeysPath` absoluto y persistente; `Copernicus__TileCacheRoot` persistente y escribible.
- [ ] **Dev/Infraestructura:** secretos de staging separados de producción; ningún `appsettings` real versionado; usuario de despliegue con permisos mínimos.
- [ ] **Evidencia:** ticket de configuración con nombres de variables (sin valores) y salida de verificación.

### 2.2 Backup, restore y observabilidad (Operación/DBA)

- [ ] Backup completo inicial de la base de staging/producción y verificación de integridad/restaurabilidad.
- [ ] Simulacro de **restore** en base aislada con evidencia (fecha, duración, RPO/RTO observados, verificación de datos y login).
- [ ] Política de retención de backups, almacenamiento externo/cifrado y responsables definidos; credenciales de backup en bóveda.
- [ ] Monitoreo y alertas mínimas activos (disponibilidad, `/health`, errores, disco, SQL, jobs de alertas/webhook/suscripción).
- [ ] Verificar `/health` en staging y producción: HTTP 200, `Healthy` en menos de 5 s, con checks `sql` y `sql-tenant-isolation` sanos (no usar sólo el código HTTP: revisar el JSON/cuerpo).
- [ ] Verificar logs de arranque: sin `Validación de aislamiento SQL/RLS falló`, sin `Critical` de `Tenancy__SkipSqlGuard`, sin secretos.
- [ ] **Evidencia:** salida sanitizada de `/health`, captura/consulta de backup y restore, fecha/hora, responsable.

---

## 3. SQL incremental y RLS con backup y autorización

Referencia: `runbook-despliegue.md` (secciones 5.3 a 5.8), `runbook-backup-restore.md`.
**Regla:** **nunca** ejecutar `Script SQL/base_datos.sql` sobre una base existente (hace `DROP DATABASE`). Requiere autorización explícita del owner y ventana de mantenimiento.

- [ ] **Owner:** autorización escrita de la ventana, del backup y de los scripts a aplicar en staging; después repetir aprobación para producción.
- [ ] **DBA:** backup verificado **antes** de cualquier DDL; registrar ruta/fecha/hash (sin credenciales).
- [ ] **DBA:** confirmar si la base existente ya tiene las migraciones previas (`migracion_2026_12.sql`, tokens/email/columnas de Fase 1). Si falta, aplicarla primero; si ya está, no re-ejecutar innecesariamente.
- [ ] **DBA:** aplicar en ventana de mantenimiento, con cuenta administradora y `sqlcmd -I` / `QUOTED_IDENTIFIER ON`:
  - `Script SQL/migracion_2027_04.sql` (idempotente; crea/actualiza tablas y columnas de Fase 2).
  - `Script SQL/IX_indices.sql`.
  - `Script SQL/fks_compuestas.sql`.
  - `Script SQL/sp_labores.sql` (con `-d AgroForm`).
  - `Script SQL/rls_multitenancy.sql` con contraseñas reales en el script temporal (no usar placeholders; borrar el temporal; no commitear copias). Recrea `TenantPolicy` y los grants por tabla; hacerlo sin tráfico activo.
- [ ] **DBA:** verificar que `agroform_app` no sea `db_owner`/`sysadmin`/owner de base ni miembro de `agroform_system_role`; `agroform_system` distinto de `SQL` y en `agroform_system_role`.
- [ ] **DBA/Dev:** verificar `TenantPolicy` habilitada y cobertura esperada (**65 predicados FILTER / 195 BLOCK** al 28/12/2026, incluyendo `AuditoriasExportacion`, `MensajesWebhookWhatsApp` como global sensible y las tablas de Fase 2, más `MarcasClienteAsesor` y `AdjuntosOrdenTrabajo`); confirmar `EmailEnviado`/`Licencias` según diseño y grants por tabla.
- [ ] **DBA/Dev:** prueba de RLS con `agroform_app`: con `SESSION_CONTEXT` de licencia 1 sólo ve filas de licencia 1; sin contexto devuelve 0 filas; intento de escritura/borrado de otra licencia rechazado. No dar acceso SQL crudo/TRUNCATE a usuarios no confiables.
- [ ] **Dev/Operación:** smoke posterior: login normal y SuperAdmin, `/health` Healthy, consulta real a la base, pantallas nuevas (`/ClienteAsesor/Index`, `/ExportContable/Index`, `/WhatsApp/Index`, `/Alertas/Index`).
- [ ] **DBA:** rollback definido: restore del backup (no revertir a medias con tráfico activo). Registrar quién decide y cómo.
- [ ] **Evidencia:** fecha/hora, scripts aplicados, `EXIT=0` de `sqlcmd`, consulta de verificación de política/roles, resultado del smoke y responsable. **No** adjuntar scripts temporales con contraseñas.

---

## 4. Mercado Pago sandbox y UAT de suscripción

Referencia: `runbook-despliegue.md` (variables `MercadoPago__*`), `uat-go-live.md`.

- [ ] **Owner:** crear/aplicar credenciales de **sandbox** de Mercado Pago (`MercadoPago__AccessToken`, `MercadoPago__ClientId`, `MercadoPago__ClientSecret` si aplica) y `MercadoPago__UseSandbox=true`.
- [ ] **Owner/Dev:** configurar `MercadoPago__WebhookSecret` y la URL pública del webhook en el panel de Mercado Pago: `https://<dominio>/api/pagos/mercadopago/webhook`.
- [ ] **Owner/Dev:** configurar `MercadoPago__BackUrl` y `App__PublicBaseUrl` con el dominio de staging.
- [ ] **Dev/Owner:** probar en sandbox: alta/checkout de suscripción, webhook firmado (aceptado y rechazado con firma inválida), idempotencia/dedupe de eventos, renovación/aviso de gracia, vencimiento/suspensión, cancelación y cambio de plan; verificar estados y emails/auditoría.
- [ ] **Dev/Owner:** confirmar que `MercadoPago__UseSandbox=false` y credenciales de producción sólo se configuran después de pasar sandbox y con aprobación del owner; nunca reutilizar credenciales de producción en staging.
- [ ] **Evidencia:** fechas, IDs de eventos/preapproval de prueba (sin tokens), resultado OK/Falló, capturas sanitizadas y conciliación en SuperAdmin.

---

## 5. Dominio, marca, INPI, redes, email y analítica

Referencia: `docs/producto/estado-y-brechas-2026-12-24.md`, `runbook-despliegue.md`.

- [ ] **Owner:** registrar/transferir dominios `rindecampo.com.ar`, `rindecampo.com` y `rindecampo.lat` (según estrategia) en NIC.ar/registrador; configurar DNS del dominio productivo y SSL.
- [ ] **Owner/Asesor legal:** presentar marca ante INPI (clases a definir con asesor: 9, 42, 35 del plan) y conservar evidencia/expediente.
- [ ] **Owner:** reservar handles de redes sociales y definir responsables de comunicación.
- [ ] **Owner:** crear cuenta de Resend y verificar dominio de envío (registros SPF/DKIM/DMARC/DMARC) con `Email__FromAddress` verificado; definir `Email__ReplyTo`/`Email__ListUnsubscribe` si hay buzón monitoreado.
- [ ] **Owner/Dev:** configurar `Email__ResendKey` (secreto en bóveda/variable, nunca en repo), `Email__FromName` y `Email__OmitirEnvios=false` en staging/producción real; probar envío real controlado y revisar auditoría `EmailEnviado` (enviado/error).
- [ ] **Owner:** configurar Google Search Console/Bing y analítica compatible con CSP (sin scripts inline/CDN no permitidos); verificar recepción de eventos y páginas públicas.
- [ ] **Dev/Operación:** landing/pricing `npm run build:landing`/`--check` sin cambios pendientes; revisar textos: no afirmar facturación ARCA ni branding por cliente/emails (ver ADRs 0003/0004).
- [ ] **Evidencia:** dominios/DNS/SSL, comprobantes INPI, verificación Resend (sin clave), correo de prueba recibido en bandeja controlada, captura de analítica. No pegar registros DNS con tokens de verificación si son sensibles.

---

## 6. Cuentas de integraciones: WhatsApp, IA, Web Push/VAPID y presupuestos

Referencia: `AgroForm.Web/appsettings.example.json` (plantilla sin secretos), `runbook-rotacion-secretos.md`, `docs/producto/implementacion-fase-2-2026-12-26.md`.

### 6.1 WhatsApp Business Cloud API (Owner + Dev)

- [ ] **Owner:** cuenta/app de Meta con WhatsApp Business Cloud API, número de negocio de prueba/staging, `PhoneNumberId`, `AccessToken`, `AppSecret` y `VerifyToken` (valores en bóveda/variables; **no** en repo).
- [ ] **Owner/Dev:** configurar `WhatsApp__Habilitado=true`, `WhatsApp__BaseUrl` (default `https://graph.facebook.com/v20.0/`), `WhatsApp__PhoneNumberId`, `WhatsApp__AccessToken`, `WhatsApp__AppSecret`, `WhatsApp__VerifyToken`.
- [ ] **Owner/Dev:** registrar la URL del webhook en Meta: `https://<dominio>/api/whatsapp/webhook` con el `verify_token`; probar `GET` challenge (200 con `hub.challenge`) y `POST` firmado con `X-Hub-Signature-256` (firma inválida debe dar 403). Verificar que el `POST` encola y responde rápido; el procesamiento lo hace `WhatsAppWebhookBackgroundService` (`WhatsApp:WebhookJobSegundos`, `WebhookMaxIntentos`, `WebhookProcesandoTimeoutSegundos`, `WebhookBackoffSegundos`).
- [ ] **Dev:** verificar en staging el plan con `PermiteWhatsApp=true` y cupo (`CupoWhatsAppMes`); en Plan Gratuito debe bloquearse fail-closed.
- [ ] **Dev/Owner:** vincular un teléfono de prueba en `/WhatsApp/Index` (código de un solo uso con vencimiento; confirmar en `/WhatsApp/Verificar`), enviar texto/audio/foto al número de negocio y revisar `/Captura/Index` (borrador, confirmación/edición/cancelación, creación de labor/gasto/stock).
- [ ] **Evidencia:** fecha, estados de la cola `MensajesWebhookWhatsApp`, capturas sanitizadas de la bandeja y resultado; sin tokens ni URLs firmadas de media.

### 6.2 Proveedor IA real, precios y presupuesto (Owner + Dev)

- [ ] **Owner:** alta y credenciales del proveedor IA compatible con OpenAI (`/chat/completions` y `/audio/transcriptions`): `IA__BaseUrl`, `IA__ApiKey`, `IA__Modelo`, `IA__TranscripcionModelo`, `IA__Proveedor`, `IA__Habilitado=true`, `IA__TimeoutSeconds`.
- [ ] **Owner/Dev:** definir precios por modelo/unidad (`IA__Precios__EntradaUsdPor1K`, `SalidaUsdPor1K`, `AudioUsdPorMinuto` y/o `IA__Precios__Modelos__<modelo>`) y presupuestos `IA__PresupuestoMensualUsdGlobal` y `IA__PresupuestoMensualUsdPorLicencia` (0 = sin corte/valorar política). Verificar que el costo estimado se registra en `ConsumoServicio` y que el corte `PRESUPUESTO_AGOTADO` y las alertas 80/100 % se disparan según configuración.
- [ ] **Dev:** probar IA real en staging con texto/audio/documento de prueba: extracción de labor/gasto con confirmación, `AsistenteIA` con intenciones permitidas, lectura de documento (`/DocumentoExtraido/Index`) y transcripción de audio; verificar fallback a reglas cuando falta credencial o falla el proveedor.
- [ ] **Evidencia:** consumo/costos observados, versión de modelo, resultados de capturas confirmadas, prueba de presupuesto/corte; **no** incluir API keys ni payloads con datos personales reales.

### 6.3 Web Push / VAPID y alertas (Owner + Dev + Operación)

- [ ] **Owner/Seguridad:** generar par de claves VAPID P-256 (`WebPush__PublicKey`, `WebPush__PrivateKey` en base64url) y `WebPush__Subject` (contacto `mailto:`/URL), guardar la privada en bóveda.
- [ ] **Dev/Owner (D3-07):** verificar en staging el branding de emails: aviso de suscripción/alerta con nombre visible `"{asesor} vía RindeCampo"`, logo/pie del asesor, `From` con dominio verificado y activación pública con RindeCampo.
- [ ] **Dev/Owner:** configurar `WebPush__Habilitado=true`, `WebPush__PublicKey`, `WebPush__PrivateKey`, `WebPush__Subject`, `Alertas__Habilitado=true`, `Alertas__CheckMinutos`, `Alertas__HoraEvaluacion` (si se usa) y `Alertas__Timezone`.
- [ ] **Dev:** verificar SSRF: `/Push/Suscribir` sólo acepta endpoints HTTPS públicos (rechaza localhost/hosts internos/IP privadas/link-local) y el cliente WebPush no sigue redirecciones.
- [ ] **Dev:** crear regla de alerta de prueba y habilitar canales/preferencias; probar envío in-app, email y push; usar `POST /Alertas/EvaluarAhora` (Administrador) en staging para forzar una evaluación controlada y revisar `AlertasEnviadas`/historial (respetar dedupe y horario silencioso).
- [ ] **Evidencia:** suscripción registrada, notificación recibida, resultado/historial y logs sanitizados; sin claves VAPID privadas.

---

## 7. D3 — Pruebas reales en sandbox/dispositivo

**Estado:** pendiente hasta completar con credenciales del owner. Ejecutar en staging con HTTPS y datos de prueba. Registrar en cada fila: fecha, responsable, ambiente, resultado (`Pendiente`/`OK`/`Falló`/`Bloqueado`), evidencia sanitizada y ticket.

| ID | Escenario | Precondiciones | Pasos clave | Resultado esperado | Estado / evidencia |
|---|---|---|---|---|---|
| D3-01 | WhatsApp texto | `WhatsApp` configurado, teléfono vinculado, campaña/lote/cultivo de prueba, plan con WhatsApp/IA | Enviar texto describiendo una labor o gasto al número de negocio | Webhook encolado y procesado; captura en `/Captura/Index` en estado pendiente; al confirmar se crea la labor/gasto con lote/campaña correctos y consumo si aplica; sin duplicados | Pendiente |
| D3-02 | WhatsApp audio | Ídem, `TranscripcionModelo` configurado | Enviar audio con una labor/gasto | Audio descargado/transcripto; borrador propuesto; confirmación crea la operación; transcripción fallida cae a fallback/reintento controlado sin perder la captura | Pendiente |
| D3-03 | WhatsApp foto | Ídem, `IA:Habilitado` y `IA:BaseUrl/ApiKey` configurados | Enviar foto legible de remito/anotación | Imagen validada/almacenada; extracción IA propone borrador; confirmación crea compra/gasto/labor; imagen inválida o proveedor caído no rompe el flujo | Pendiente |
| D3-04 | IA real (texto/audio/documento) | `IA` configurado con credenciales reales de sandbox/staging y precios/presupuesto | Probar extracción, transcripción, `AsistenteIA` y `/DocumentoExtraido/Index` | Respuestas reales con uso de tokens registrado, costo estimado, cupo/presupuesto respetado y corte al agotarse; sin fuga de API key | Pendiente |
| D3-05 | Web Push Android | HTTPS, VAPID configurado, PWA instalada o navegador compatible, suscripción activa | Activar push en `/Alertas/Index` desde Android; forzar/evaluar alerta de prueba; bloquear pantalla y repetir | Suscripción creada; notificación recibida con app cerrada; clic abre la pantalla/flujo correcto; dedupe y baja funcionan | Pendiente |
| D3-06 | Web Push iOS | Ídem; dispositivo iOS/Safari compatible con Web Push y PWA instalada en pantalla de inicio (verificar requisitos del OS/Safari objetivo) | Repetir activación/suscripción y envío en iPhone real | Se comporta como D3-05 en el dispositivo/OS soportado; si el dispositivo no soporta push web, registrar `No aplica` con versión/OS y no simular OK | Pendiente |
| D3-07 | Email real Resend | Dominio verificado (SPF/DKIM), `Email:ResendKey`/`FromAddress` reales, `Email:OmitirEnvios=false` | Disparar activación/aviso/alertas por email a casilla controlada y revisar `EmailEnviado` | Correo recibido en bandeja (no spam) con remitente/plantilla RindeCampo; estado auditado `Enviado`; sin secretos en logs; error de proveedor auditado como `Error` | Pendiente |
| D3-08 | Ciclo de alertas reales | Regla activa, preferencias y canales, datos de clima/stock de prueba | Ejecutar job/`EvaluarAhora`, revisar historial, reintentos y opt-out | Alertas enviadas/omitidas con motivo; respeta preferencias, horario silencioso, dedupe y cupo; canales caídos no rompen los otros | Pendiente |

> **Nota sobre iOS:** el soporte de Web Push en iOS depende de versión de iOS/Safari y de instalar la PWA en la pantalla de inicio. Si el dispositivo asignado no cumple los requisitos, documentarlo como `No aplica` con versión/OS; no marcar `OK` sin prueba real.

---

## 8. UAT con design partners y validación externa

Referencia: `docs/produccion/uat-go-live.md` (matriz completa de escenarios y firmas).

- [ ] **Owner:** seleccionar 5–10 design partners (incluyendo al menos un asesor/empresa con cartera y un productor) y acordar datos de prueba/anonimizados, fechas y consentimiento.
- [ ] **UAT Lead/QA:** ejecutar en staging la matriz de `uat-go-live.md` más los flujos de Fase 2: onboarding de asesor y cartera, marca visual por licencia y por cliente (campaña exclusiva/shared), branding de emails, portal autenticado del productor, export contable CSV/XLSX/PDF y auditoría de descarga, captura WhatsApp/IA, alertas/push, órdenes de trabajo completas (múltiples productos, PDF, croquis/adjuntos y enlace público), PWA offline y cierre PDF compartido.
- [ ] **UAT Lead/QA:** probar aislamiento entre dos licencias y entre dos clientes de la misma licencia (IDOR/URL/POST, 403/404, sin fuga de datos).
- [ ] **Dev/Operación:** registrar defectos con severidad y evidencia; corregir y re-testear; ningún defecto S1 de aislamiento puede quedar abierto para go-live.
- [ ] **Owner/UAT Lead:** registrar feedback de design partners, NPS/satisfacción y confirmación de precio/planes/cupos (incluido Plan Gratuito y límites de marca/WhatsApp/IA).
- [ ] **Validador externo independiente:** revisión de solo lectura del release candidato con build, tests unitarios/integración/JS, cobertura focalizada y documentación; corregir hasta **APTO** sin altos/medios abiertos.
- [ ] **Evidencia:** checklist UAT firmado, enlaces a tickets, resultados de suite y dictamen externo; sin secretos ni datos personales reales.

---

## 9. Decisiones y pendientes documentales (owner)

- [ ] **Owner:** revisar y dejar constancia de recepción de `docs/adr/0003-arca-facturacion-electronica.md`: export contable cubre al contador; facturación ARCA no está implementada y es add-on separado sujeto a criterios de activación. Confirmar si se aprueba o descarta el spike del add-on.
- [ ] **Owner:** revisar `docs/adr/0004-branding-por-cliente-y-emails.md`: branding visual por licencia, marca por cliente (B5) y branding de emails (B6) implementados el 28/12/2026; validar su uso y textos en UAT/D3 (envío real con Resend) y confirmar si se mantiene el alcance.
- [ ] **Owner:** definir explícitamente si se acepta el riesgo de `Automation:ApiKey` global hasta Fase 2/3 o si se prioriza migrar lluvia a API keys por licencia.
- [ ] **Owner:** aprobar plan de cobertura 100 % focalizada (Ola E) y fecha de release candidato; el release no se cierra con deuda crítica/altos abiertos.

---

## 10. Criterio de salida de Ola 0 / D3

No se considera cerrado hasta que:

1. P0.1 esté rotado, purgado y verificado con `gitleaks` full-history sin hallazgos.
2. Staging y producción tengan HTTPS, backup/restore probado, `/health` Healthy (<5 s con `sql` y `sql-tenant-isolation`) y monitoreo activo.
3. `migracion_2027_04.sql`/RLS/índices/FKs/SP estén aplicados con backup y autorización, con verificación posterior y smoke OK.
4. Mercado Pago sandbox y UAT de suscripción estén documentados; producción sólo después de aprobación.
5. Dominio/INPI/redes, email Resend verificado y analítica estén operativos.
6. Cuentas y credenciales de WhatsApp/IA/VAPID estén configuradas y las pruebas D3-01 a D3-08 tengan resultado y evidencia (o `No aplica` justificado para iOS).
7. UAT con design partners esté firmada y la validación externa haya dado **APTO**.
8. Los pendientes documentales de la sección 9 tengan decisión del owner registrada.

Cualquier ítem sin evidencia real permanece **Pendiente** y bloquea el go-live si es P0. Este checklist no reemplaza `version.md`, `docs/producto/implementacion-fase-2-2026-12-26.md` ni la ficha de release.
