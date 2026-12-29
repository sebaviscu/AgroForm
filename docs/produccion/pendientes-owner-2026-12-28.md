# Pendientes del owner: credenciales, accesos y acciones para go-live

- **Fecha:** 28 de diciembre de 2026
- **Base de código:** commit `654e865` (`master`, pusheado a `origin`)
- **Alcance:** lista consolidada de credenciales, accesos, autorizaciones y acciones que dependen del owner para cerrar Ola 0, D3, UAT y el go-live de AgroForm / RindeCampo.
- **Estado del desarrollo:** cerrado en su alcance. Build 0 errores; **5609/5609** unitarios; **216/216** integración SQL/RLS; **946/946** tests JS; `typecheck`, landing `--check` y `security-static` **6/6** OK. Cobertura combinada de producción: **99,59 % líneas / 93,93 % ramas** (202 líneas restantes justificadas en `plans/plan-cobertura-tests-2026-12-28.md`).
- **Regla de seguridad:** cargar valores únicamente en variables de entorno o bóveda de secretos. **No pegar secretos, tokens, claves, certificados ni cookies en este documento, en el repo, en tickets ni en capturas.** Registrar sólo nombre del secreto, fecha, responsable y resultado.

Documentos relacionados: [`checklist-ola-0-y-pruebas-reales.md`](checklist-ola-0-y-pruebas-reales.md), [`runbook-rotacion-secretos.md`](runbook-rotacion-secretos.md), [`runbook-despliegue.md`](runbook-despliegue.md), [`runbook-backup-restore.md`](runbook-backup-restore.md), [`observabilidad.md`](observabilidad.md), [`uat-go-live.md`](uat-go-live.md), [`runbook-onboarding-asesor-y-portal-productor.md`](runbook-onboarding-asesor-y-portal-productor.md), `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` y `docs/adr/0003-arca-facturacion-electronica.md`, `docs/adr/0004-branding-por-cliente-y-emails.md`.

---

## 1. Credenciales y accesos pendientes

| # | Credencial / acceso | Variables o configuración asociada | Para qué / qué desbloquea | Prioridad | Estado |
|---|---|---|---|---|---|
| 1 | Nuevas contraseñas de logins SQL `agroform_app` y `agroform_system` | `ConnectionStrings__SQL`, `ConnectionStrings__SQLSystem` (distintas por ambiente) | Guardia RLS, arranque fail-fast, `/health`; rotación P0.1 | **P0 bloqueante** | Pendiente |
| 2 | Key ring nuevo de DataProtection fuera del repo/content root | `DataProtection__KeysPath` absoluto, ACL restringida, backup | Cookies y protección de sesión/simulación; invalidar key ring viejo | **P0 bloqueante** | Pendiente |
| 3 | Rotación de secretos históricos | `Copernicus__ClientId/ClientSecret`, `Automation__ApiKey`, `Email__ResendKey`, `MercadoPago__AccessToken/ClientId/ClientSecret/WebhookSecret`, `IA__ApiKey`, `WhatsApp__AccessToken/AppSecret/VerifyToken`, claves VAPID | Cerrar P0.1 y habilitar integraciones reales | **P0 bloqueante** | Pendiente |
| 4 | Credenciales de hosting/deploy, panel/FTP/Web Deploy, storage y backup | Según proveedor de infraestructura | Despliegue staging/producción, backup externo y restore | **P0 bloqueante** | Pendiente |
| 5 | Autorización escrita para purgar secretos del historial Git | Coordinar ventana, clones nuevos/PRs y `gitleaks` full-history | Cerrar P0.1; sin esto el historial sigue expuesto | **P0 bloqueante** | Pendiente |
| 6 | Dominio y TLS | Dominio definitivo, DNS, certificado TLS, `App__PublicBaseUrl`, `AllowedHosts`, `Cors__AllowedOrigins` | HTTPS staging/producción, cookies `Secure`, webhooks y links públicos | **P0 bloqueante** | Pendiente |
| 7 | Credenciales Mercado Pago sandbox y producción | `MercadoPago__AccessToken`, `ClientId`, `ClientSecret`, `WebhookSecret`, `UseSandbox`, `BackUrl`, URL webhook `/api/pagos/mercadopago/webhook` | UAT de suscripciones, renovación, gracia, vencimiento y suspensión | **P0 bloqueante** | Pendiente |
| 8 | Proveedor IA real y presupuesto | `IA__BaseUrl`, `IA__ApiKey`, `IA__Modelo`, `IA__TranscripcionModelo`, `IA__Proveedor`, `IA__Habilitado`, `IA__TimeoutSeconds`; `IA__Precios__*`, `IA__PresupuestoMensualUsdGlobal/PorLicencia` | Captura WhatsApp/IA, transcripción, documentos, asistente, corte por presupuesto | **P0 bloqueante** | Pendiente |
| 9 | Cuenta WhatsApp Business Cloud API y número de prueba | `WhatsApp__PhoneNumberId`, `AccessToken`, `AppSecret`, `VerifyToken`, `BaseUrl`, `WhatsApp__Habilitado`; webhook `https://<dominio>/api/whatsapp/webhook` | D3 WhatsApp texto/audio/foto y cola persistente | **P0 bloqueante** | Pendiente |
| 10 | Claves VAPID y configuración de alertas | `WebPush__PublicKey`, `WebPush__PrivateKey`, `WebPush__Subject`, `WebPush__Habilitado`; `Alertas__Habilitado`, `CheckMinutos`, `HoraEvaluacion`, `Timezone` | Push Android/iOS y job de alertas | **P0 bloqueante** | Pendiente |
| 11 | Resend con dominio verificado | `Email__ResendKey`, `Email__FromAddress`, `Email__OmitirEnvios=false`, DNS SPF/DKIM | Emails reales de activación, avisos y alertas con branding | **P0 bloqueante** | Pendiente |
| 12 | Tile cache Copernicus persistente | `Copernicus__TileCacheRoot` escribible y persistente | Satélite/mapas en staging/producción | **P1** | Pendiente |
| 13 | Credenciales/partner John Deere Operations Center o FieldView (si se decide) | OAuth/credenciales por tenant o de partner | F2 sincronización de mapas; sin esto queda el fallback F1 | **Decisión + P1** | Pendiente |
| 14 | Fuente/licencia de datos BCR, Cañuelas, Liniers o futuros (si se decide) | API/clave o autorización de uso de la fuente | F3 precios de mercado; sin esto se mantiene carga manual/actual | **Decisión + P1** | Pendiente |

---

## 2. Acciones, decisiones y pendientes operativos del owner

| # | Pendiente | Qué incluye | Resultado / evidencia esperada | Prioridad | Estado |
|---|---|---|---|---|---|
| 1 | Completar responsables y ventana | Titulares/suplentes de Product Owner, Seguridad, DBA, Infraestructura, Desarrollo/on-call y UAT Lead; fechas de staging/producción | Checklist de Ola 0 completo | **P0** | Pendiente |
| 2 | Provisionar staging y producción | Ambientes separados, HTTPS, `ASPNETCORE_ENVIRONMENT=Production`, `web.config` endurecido, `Tenancy__SkipSqlGuard` ausente/false | `/health` Healthy <5 s con `sql` y `sql-tenant-isolation` sanos | **P0** | Pendiente |
| 3 | Backup y simulacro de restore | Backup inicial verificado, restore en base aislada, política de retención, cifrado y responsables | Fecha, duración, RPO/RTO y verificación de datos/login | **P0** | Pendiente |
| 4 | Monitoreo y alertas operativas | Disponibilidad, `/health`, errores, disco, SQL y jobs de alertas/webhook/suscripción | Evidencia de alertas configuradas | **P0** | Pendiente |
| 5 | Autorizar y ejecutar SQL incremental con backup | En staging y luego producción: `migracion_2027_04.sql`, `IX_indices.sql`, `fks_compuestas.sql`, `sp_labores.sql`, `rls_multitenancy.sql`; **nunca** `base_datos.sql` sobre base existente | `sqlcmd -I` EXIT=0, `TenantPolicy` 65 FILTER / 195 BLOCK, prueba RLS y smoke posterior | **P0** | Pendiente |
| 6 | Aplicar rotación + purga P0.1 | Rotar todos los secretos, invalidar key ring y credenciales viejas, purgar historial Git con autorización, correr `gitleaks` full-history | Evidencia sanitizada, sin secretos en logs ni repo | **P0** | Pendiente |
| 7 | Ejecutar UAT de suscripciones sandbox | Checkout, webhook firmado/inválido, dedupe, renovación, gracia, suspensión, cancelación y cambio de plan | Resultados y evidencia en checklist | **P0** | Pendiente |
| 8 | Ejecutar D3 en staging | WhatsApp texto/audio/foto, IA real texto/audio/documento, Web Push Android/iOS, email real Resend, ciclo de alertas | Evidencia D3-01 a D3-08; iOS no soportado se documenta `No aplica` | **P0** | Pendiente |
| 9 | Probar F6 en dispositivo real | PWA instalada, push Android/iOS con HTTPS/VAPID, retención de capturas/documentos/audios | Evidencia F6/PWA | **P0** | Pendiente |
| 10 | Convocar design partners para UAT | 5-10 partners incluyendo asesor/empresa con cartera y productor, con datos de prueba/anonimizados y consentimiento | Matriz UAT de `docs/produccion/uat-go-live.md` firmada y feedback | **P0** | Pendiente |
| 11 | Validar planes, precios y cupos | Plan Gratuito, cupos de marca/WhatsApp/IA, límites y textos comerciales | Confirmación escrita del owner | **P1** | Pendiente |
| 12 | Decidir alcance de integraciones futuras | Aprobar/descartar F2 (John Deere/FieldView), F3 (mercados), F4 (add-on ARCA) | Decisión registrada en ADR/plan | **P1** | Pendiente |
| 13 | Revisar ADRs y riesgo de API key global | Confirmar ADR 0003 (ARCA), ADR 0004 (branding por cliente/emails) y aceptar o priorizar migración de `Automation:ApiKey` global | Constancia del owner | **P1** | Pendiente |
| 14 | Dominio, INPI y presencia pública | Registro/renovación de dominio(s) `rindecampo.com.ar/.com/.lat` según estrategia, trámite INPI, redes y analítica GSC/Bing | Comprobantes y configuración activa | **P1** | Pendiente |
| 15 | Validación externa final y release candidata | Validador externo independiente hasta dictamen **APTO**; fecha de release, tag/deploy y actualización de ficha de versión | Dictamen APTO y release publicado | **P0 para go-live** | Pendiente |

---

## 3. Orden sugerido de ejecución

1. **P0.1 (bloqueante):** inventariar y rotar secretos, generar key ring nuevo, rotar logins SQL, autorizar purga de historial Git y ejecutar `gitleaks` full-history.
2. **Infraestructura base:** provisionar staging y producción con HTTPS, DNS/TLS, variables por ambiente, backup/restore probado, monitoreo y `/health` Healthy.
3. **SQL incremental:** backup verificado y autorización escrita; aplicar scripts en staging, verificar `TenantPolicy`/RLS y repetir en producción con ventana y rollback definido.
4. **Credenciales de integraciones:** Mercado Pago sandbox, Resend/dominio verificado, WhatsApp Cloud API, proveedor IA y claves VAPID.
5. **D3 y F6:** ejecutar pruebas reales en staging/dispositivos y adjuntar evidencia sanitizada en `checklist-ola-0-y-pruebas-reales.md`.
6. **UAT y decisiones:** design partners, planes/cupos, ADRs y alcance F2/F3/F4.
7. **Cierre:** validación externa independiente hasta **APTO**, fecha de release candidata, tag/deploy y actualización de `version.md`.

Criterio de salida completo y matriz de evidencia: [`checklist-ola-0-y-pruebas-reales.md`](checklist-ola-0-y-pruebas-reales.md) y [`uat-go-live.md`](uat-go-live.md).
