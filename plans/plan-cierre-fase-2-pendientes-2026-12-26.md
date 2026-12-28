# Plan de cierre de pendientes — Fase 2 (RindeCampo)

- **Fecha:** 26 de diciembre de 2026
- **Base:** commits `c462509`, `c034d92` y `3a0f6a1` (cierre A–F, revisión/F1/cobertura/docs) más los cambios sin commitear del 28/12/2026 (B5 marca por cliente, B6 branding de emails, F5 órdenes de trabajo completas); ver `docs/producto/implementacion-fase-2-2026-12-26.md` y `version.md`.
- **Objetivo:** cerrar lo pendiente de Fase 2 hasta un release candidato validado (APTO), sin ampliar alcance fuera del plan `plans/plan-fase-2-2026-12-25.md`.
- **Estado actual (28/12/2026):** **desarrollo cerrado en su alcance** (A–F implementados, incluidos B5/B6/F5). SQL/RLS en **65 FILTER / 195 BLOCK**; build 0 errores, unitarios 4300/4300, integración 216/216, JS 844/844, typecheck/landing/security-static OK; revisión independiente final en dos rondas: 0 críticos/fugas y hallazgos corregidos. **Sólo restan pendientes externos/owner:** Ola G (Ola 0: P0.1, staging/prod, SQL incremental autorizado, MP sandbox, dominio/INPI/Resend, cuentas WhatsApp/IA/VAPID, design partners), D3 (sandbox/dispositivo), F2/F3 (partner/API y fuente licenciada), F4 (add-on ARCA no aprobado), F6 (dispositivos reales), Ola H (UAT + validación externa independiente APTO + release candidata).
- **Regla:** cada ítem se considera cerrado sólo con build + tests unitarios/integración/JS + cobertura focalizada + revisión; actualizar `version.md` al cerrar cada tarea.

## Estado de avance al 28/12/2026

- **A (cerrada):** revisión independiente de `c034d92` y segunda ronda sobre los fixes, sin críticos/altos/medios abiertos (los hallazgos se corrigieron y quedaron en `3a0f6a1`); revisión independiente final de B5/B6/F5 en curso/cerrada sobre el árbol de trabajo. La validación externa independiente hasta APTO corresponde a Ola H.
- **B (cerrada):** B1 (branding visual PDF/portal/reporte), B2 (roles `Productor`/`Lectura`/`Contador` + `PermisosRol`), B3 (claim/filtro por `ClienteAsesor` + `SoloLecturaAcotadaFilter` fail-closed), B4 (portal autenticado `/Portal/MiPortal`), **B5 (marca por cliente: `MarcaClienteAsesor` + `MarcaAsesorResolucion`, precedencia cliente→licencia→RindeCampo, resolución server-side por exclusividad de campaña/campo, endpoints/UI/tests)** y **B6 (branding de emails con `MarcaEmailDto`, `vía RindeCampo`, fallback y tests)** implementados con tests/documentación (ADR 0002/0004, runbook).
- **C (cerrada):** C1 (XLSX/PDF desde dataset único), C2 (tabla/entidad `AuditoriasExportacion` con RLS + persistencia y bloqueo si falla auditoría), C3 (conciliación con cierre y alcance explícito de gastos/compras) y C4 (ADR 0003 ARCA/facturación) cerrados.
- **D:** D1 (cola persistente `MensajesWebhookWhatsApp` + `WhatsAppWebhookBackgroundService` + webhook rápido) y D2 (precios/costos tokens + presupuesto global/por licencia + alertas 80/100 + corte) implementados con tests y correcciones de revisión. **Pendiente externo:** D3 (prueba real sandbox/dispositivo con credenciales owner).
- **E (cerrada):** 11 archivos/95 casos `Fase2Cobertura*` + `Fase2RevisorFixesTests`; cobertura focalizada en `TestResults/coverage-ola-e-*` con exclusiones justificadas (Razor generadas/`Program.cs`/wiring, ramas SQL cubiertas por integración, ramas defensivas y lógica legacy de `ReportService`/`PdfService`/`WhatsAppService`). B5/B6/F5 agregan tests unitarios/controller/integración/JS propios.
- **F (cerrada en código):** F1 (importación Shapefile/ISOXML/XML con límites, ZIP seguro, transacción y UI/JS) y **F5 (órdenes de trabajo completas: múltiples productos con labores/movimientos separados y rollback, PDF con marca/SENASA/croquis-mapa, adjuntos binarios con validación por magic bytes/límites/RLS, UI/JS y tests)** implementados. **Pendientes externos/decisión:** F2 (API John Deere/FieldView con partner/OAuth real; fallback F1 cubre paridad), F3 (BCR/Cañuelas/Liniers/futuros con fuente/licencia de datos), F4 (formatos ARCA adicionales/facturación electrónica como add-on sujeto a aprobación del owner; export contable ya cubierto) y F6 (PWA/push en dispositivos reales).
- **G/H (pendientes owner):** Ola 0, D3, F6, UAT con design partners, validación externa independiente hasta APTO y release candidata. SQL/RLS actualizado a **65 FILTER / 195 BLOCK**; sin DDL sobre bases existentes y sin commit nuevo.

---

## 1. Prioridades y orden sugerido

| Ola de cierre | Qué resuelve | Prioridad | Responsable | Depende de | Estimación |
|---|---|---|---|---|---|
| **A** | Re-revisión de las correcciones del revisor y cierre de hallazgos residuales | P0 | Dev + `agroform-reviewer` | commit `c462509` | 1–2 días |
| **B** | Ola 6 P0: branding visual en PDF/portal, roles avanzados, alcance por `ClienteAsesor`, portal autenticado del productor | P0 | Dev (backend+frontend) | ADR 0002 / A | 4–6 días |
| **C** | Ola 5 P0: export XLSX/PDF + auditoría persistente de descarga + conciliación formal con `ReportService`; corrección de filtros de gastos/compras | P0 | Dev backend | A | 2–3 días |
| **D** | Deuda de Ola 1/3: webhook async/cola, costo por tokens/alertas 80–100%, presupuesto global, prueba real push/WhatsApp/IA con sandbox | P0/P1 | Dev + owner | A + Ola 0 (credenciales) | 2–4 días |
| **E** | Cobertura 100% de líneas/ramas en código nuevo/modificado | P0 (calidad) | Dev (subagente tests) | A–D | 2–4 días |
| **F** | Integraciones P1: Shapefile/ISOXML + API John Deere/FieldView, BCR/Cañuelas/Liniers/futuros, ARCA export/facturación add-on, PDF/croquis de orden y adjuntos | P1 | Dev + owner (partners) | B/C + decisión owner | 4–8 días |
| **G** | Ola 0 owner/operación: P0.1, staging/prod, SQL incremental, MP sandbox, dominio/INPI/redes, email, cuentas WhatsApp/IA/VAPID, UAT/design partners | P0 (bloqueante de lanzamiento) | Owner + dev | — (iniciar ya, en paralelo) | 2–4 semanas owner |
| **H** | UAT con design partners, validación externa independiente hasta APTO, documentación de cierre y release candidata | P0 | Owner + dev + validador externo | A–G | 1–2 semanas |

**Camino crítico para lanzar:** G (Ola 0) en paralelo con A→B→C→E; D/F según capacidad; H cierra con UAT y APTO externo. Sin G no se lanza aunque el código esté listo.

---

## 2. Ola A — Cierre de revisión `agroform-reviewer`

Objetivo: pasar de NO APTO inicial a APTO interno antes de seguir sumando alcance.

| # | Tarea | Archivos / alcance | Prueba / aceptación |
|---|---|---|---|
| A1 | Re-revisión independiente de las correcciones del 26/12 | `agroform-reviewer` solo lectura sobre `c462509` + cambios posteriores | Informe sin bloqueantes/altos; residuales documentados |
| A2 | Cerrar observaciones que surjan (probable: webhook async, costos/tokens, export auditoría, marca visual) | Según informe | Build + filtros de tests verdes |
| A3 | Documentar en `version.md`/plan la re-revisión | `version.md`, este plan | Entrada con evidencia real |

---

## 3. Ola B — Ola 6 P0 (white label completo, roles, cartera y portal productor)

Base: `ClienteAsesor` y `Campo.IdClienteAsesor` ya existen; `MarcaAsesor` guarda colores/texto; falta hacerlo operativo y seguro.

| # | Tarea | Detalle | Prueba / aceptación |
|---|---|---|---|
| B1 | Branding visual en PDF/portal/emails | Aplicar `ColorPrimario`/`ColorSecundario`/`TextoPie`/logo/nombre en `PdfService`, vistas de `PortalPublico`/`ReporteCompartido` y plantillas de email sin romper CSP (clases/atributos seguros, sin inline arbitrario); fallback a marca RindeCampo si no hay marca o el plan no permite; validar contraste/colores permitidos | Tests PDF/portal verifican marca aplicada/bloqueada por plan; JS/security-static sin inline inseguro; snapshots/strings |
| B2 | Roles y permisos avanzados | Extender `Roles`/claims o matriz de permisos: `Productor`/`Lectura` (solo lectura acotada), `Contador` (export), preservando `Administrador`/`Operador`/`SuperAdmin`; `ValidarAutorizacion` en controllers y servicios; menús/acciones condicionadas | Tests de autorización por rol en endpoints sensibles (lectura/escritura), matriz documentada, sin romper tests existentes de roles/claims |
| B3 | Alcance por `ClienteAsesor` | Filtro server-side por `IdClienteAsesor` para usuarios `Productor`/`Lectura` (campos, lotes, campañas, reportes, cartera, portal); nunca aceptar `IdClienteAsesor` del cliente sin validar pertenencia; `CampoService` preserva `IdClienteAsesor` al editar | Tests IDOR: usuario del cliente A no ve/edita B ni otra licencia; integración SQL/RLS con clientes y campos; unitarios de servicios |
| B4 | Portal autenticado del productor | Acceso de solo lectura por usuario `Productor`/`Lectura` a sus campos/campañas/cierre/PDF; reutilizar `PortalPublicoService`/tokens para links opcionales; expiración/revocación/rate-limit/noindex/no-store; branding del asesor y opcional por cliente | Tests IDOR/sesión/rol, PDF solo lectura, revocación; JS/UI; integración |
| B5 | Branding por cliente / cartera ampliada | Opcional: asignar marca/plantilla por `ClienteAsesor` si se aprueba; dashboard cartera con resumen por cliente y filtros; export datos de cartera | Tests de aislamiento entre clientes; UI/JS |
| B6 | ADR y documentación | Actualizar `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md` con modelo final de roles/portal/subdominio; runbook de onboarding asesor | Revisión documental |

**Gate Ola B:** dos clientes de cartera con campos separados, usuario Productor solo ve su cliente, PDF/portal con marca del asesor, roles aplicados server-side, tests unitarios/integración/JS/security verdes.

---

## 4. Ola C — Ola 5 P0 (export contable completo)

| # | Tarea | Detalle | Prueba / aceptación |
|---|---|---|---|
| C1 | Export XLSX y PDF | Generar paquete CSV + XLSX (hojas por sección o tablas) + PDF resumen desde el mismo dataset/consulta que el CSV, con totales conciliados; usar librería existente o agregar una revisada (sin CDN); respetar licencias del proyecto | Tests de contenido/totales XLSX/PDF; JS/descarga; no romper CSV |
| C2 | Auditoría persistente de descarga | Registrar descarga (licencia/usuario/campaña/filtros/fecha/archivo) en entidad/tabla tenant nueva con RLS/grants/índices o reutilizar `AuditoriaAdmin` si corresponde; listar en UI admin? mínimo persistir | Test integración RLS de auditoría; unitario servicio/controller |
| C3 | Conciliación con `ReportService`/cierre | Unificar criterio de imputación gastos/compras/ventas/labores con `ReportService`/`CierreCampaniaService`; cuando se filtra por campo/lote, dejar claro/separar totales de campaña vs filtrados (o filtrar gastos/compras si tienen campo/lote) | Tests comparando totales export vs reporte/cierre; documentar alcance |
| C4 | Facturación ARCA / add-on | Spike/documento de decisión (WSAA/CAE, alcance, costos, riesgos) solo si owner lo aprueba; no bloquear export | Documento de decisión |

---

## 5. Ola D — Deuda Ola 1/3 (asíncrono, costos y real device)

| # | Tarea | Detalle | Prueba / aceptación |
|---|---|---|---|
| D1 | Webhook WhatsApp asíncrono/retomable | Cola persistente/estado `Pendiente/Procesando` con job o procesamiento post-respuesta 200 rápida; reintento controlado si se corta; nunca dejar captura colgada ni descartar reintento válido; límite de intentos y estado `Error` con mensaje; mantener dedupe por `ProveedorMessageId` | Tests unitarios/estado máquina, integración con concurrencia/corte, webhook responde rápido; revisar seguridad/costos |
| D2 | Costos/tokens reales y presupuesto | Parsear `usage` de proveedores IA (texto/audio/documentos), configurar precios por modelo/unidad para `CostoEstimadoUsd`, registrar tokens de transcripción/documentos; alertas internas al 80%/100% del cupo y presupuesto global configurable con corte | Tests con respuestas fake de usage/tokens; cálculo de costo; corte por presupuesto; UI/consumo SuperAdmin si aplica |
| D3 | Prueba real sandbox/dispositivo | Con credenciales de owner: WhatsApp texto/audio/foto, IA real, Web Push en Android/iOS HTTPS, emails Resend; registrar evidencia y ajustes | Checklist UAT firmado; sin secretos en repo; resultados documentados |

---

## 6. Ola E — Cierre de cobertura 100% (código nuevo/modificado)

**Brecha actual:** la corrida de cobertura (`TestResults/coverage-fase2` + `coverage-fase2-integration`) muestra 100% de líneas en muchos contratos/controllers/servicios, pero quedan líneas/ramas sin cubrir en servicios grandes (`WhatsAppService`, `AlertasService`, `CapturaService`, `SuscripcionPushService`, `OpenMeteoService`, `CapturaBorradorValidador`, `DocumentoExtraidoService`, `ImportacionMapaService`, `OrdenTrabajoService`, `AlertasBackgroundService`, `ConsumoServicioService`, `CapturaTextoHelper`, `Program.cs`) y ramas de error/defensivas.

| # | Tarea | Cómo | Aceptación |
|---|---|---|---|
| E1 | Reporte focalizado por archivo nuevo/modificado | Correr `dotnet test AgroForm.Tests --collect:"XPlat Code Coverage"` + integración Fase 2; generar lista de líneas/ramas descubiertas por archivo (excluir Razor generadas/`Program.cs` wiring o cubrir con tests de configuración) | Lista priorizada de huecos por archivo |
| E2 | Tests unitarios de huecos | Agregar tests de ramas de validación/errores/fallbacks en los servicios listados, usando fakes/mocks existentes; no bajar la calidad con asserts triviales | Cada archivo nuevo/modificado en **100% líneas/ramas** o exclusión justificada (p. ej. ramas relacionales cubiertas por integración) |
| E3 | Integración para ramas SQL/transaccionales | Cubrir `IsRelational`, locks/transacciones, reintentos y RLS de tablas nuevas | Integración 100% de ramas SQL/transaccionales o documentadas |
| E4 | JS y seguridad | Mantener 100% de ramas en JS nuevos y tests estáticos; documentar cobertura JS | `npm run test:js` + `security-static` verdes; reporte guardado |
| E5 | Regla de cierre | Actualizar `version.md` con cobertura focalizada real y exclusiones explícitas | Evidencia en `TestResults/` referenciada |

---

## 7. Ola F — Integraciones P1 (después de B/C o según ventana)

| # | Tarea | Detalle | Depende |
|---|---|---|---|
| F1 | Mapas Shapefile/ISOXML fallback | Parser/importación válido (geometría/CRS/lotes) además de CSV; límites y transacción; UI | Decisión owner / prioridad |
| F2 | API John Deere Operations Center / FieldView | OAuth/credenciales por tenant cifradas (`IDataProtector`), sync manual/programada de mapas de siembra/cosecha/aplicación, mapping a lotes, límites por plan, fallback CSV; tests HTTP fake | Acceso/partner real; si no hay a tiempo, F1 cubre paridad |
| F3 | Precios BCR/Cañuelas/Liniers/futuros | Clientes/fuentes oficiales/API con caché, fallback desactualizado, atribución/fecha, carga manual; UI PrecioMercado; tests mocks | Fuente/licencia de datos |
| F4 | ARCA export / facturación | Export CSV/XLSX/PDF contador ya cubierto en C; agregar formatos/columnas específicas si se pide; facturación electrónica solo add-on aprobado | Decisión owner |
| F5 | Órdenes de trabajo completas | PDF/croquis/mapa de la orden, adjunto binario de remito/foto, múltiples productos por orden con movimientos separados si se aprueba | Prioridad producto |
| F6 | Push/portal en dispositivos reales | Probar PWA instalada, push Android/iOS, HTTPS, VAPID, limpieza/retención de capturas/documentos/audios | Ola 0 staging |

---

## 8. Ola G — Ola 0 owner/operación (bloqueante de lanzamiento)

| # | Tarea | Evidencia |
|---|---|---|
| G1 | P0.1: rotar credenciales históricas y key ring, purgar historial Git, gitleaks full-history | Secretos nuevos sólo en entorno |
| G2 | Staging/producción HTTPS + backup/restore probado + monitoreo | `/health` Healthy <5 s, `sql-tenant-isolation` OK, restore documentado |
| G3 | Aplicar SQL incremental en staging/prod con backup y autorización (`migracion_2027_04.sql`, `rls_multitenancy.sql`, `IX_indices.sql`, `fks_compuestas.sql`) | `sqlcmd -I` EXIT=0 y verificación posterior; no ejecutar `base_datos.sql` sobre bases existentes |
| G4 | Mercado Pago sandbox/prod (`AccessToken`/`WebhookSecret`/`UseSandbox`, URL webhook) + UAT suscripción/renovación/cancelación | Evidencia sandbox y staging |
| G5 | Dominio/INPI/redes (`rindecampo.com.ar/.com/.lat`), email Resend verificado, GSC/Bing/analítica | Dominio público, DNS/SSL, email |
| G6 | Cuentas WhatsApp Business Cloud API, proveedor IA + presupuesto, claves VAPID | Webhook challenge OK, prueba IA/push sandbox |
| G7 | 5–10 design partners, UAT con datos reales, confirmación Plan Gratuito/precios/cupos | Checklist UAT y feedback documentado |

---

## 9. Ola H — UAT, validación externa y release candidata

1. UAT en staging con design partners: alta, onboarding, WhatsApp texto/audio/foto con confirmación, alertas+push real, orden de trabajo/contratista, export contable, cartera/white label, portal productor, PWA offline, stock/ventas/cierre PDF.
2. Corrida completa: `dotnet build AgroForm.sln --nologo -m:1`; unitarios; integración (LocalDB descartable); JS (`npm run test:js`), `npm run typecheck`, landing `--check`, `security-static`; cobertura focalizada; `dotnet list package --vulnerable`.
3. Validación externa independiente (contexto nuevo, solo lectura) → corregir hasta **APTO**; no cerrar con altos/medios abiertos.
4. Actualizar `docs/producto/implementacion-fase-2-...md`, `version.md` (ficha candidata), hoja de ruta/estado-y-brechas, runbooks de configuración/despliegue (WhatsApp/IA/WebPush/alertas/roles/portal).
5. Gate Fase 2: 25–50 clientes pagando; ≥5 Asesor/Empresa o cooperativas; conversión free→paid medida; canal asesor ≥30% altas; costos variables por plan controlados; 20+ prompts GEO monitoreados; soporte documentado/NPS.

---

## 10. Próximos pasos concretos (28/12/2026 — desarrollo cerrado)

1. **Owner (en paralelo):** iniciar/cerrar Ola 0: P0.1 (rotación/purga de secretos y key ring), staging/producción HTTPS con backup/restore y monitoreo, aplicar SQL incremental (`migracion_2027_04.sql` + `IX_indices.sql` + `fks_compuestas.sql` + `sp_labores.sql` + `rls_multitenancy.sql`) con backup y autorización, Mercado Pago sandbox/producción, dominio/INPI/redes/Resend, cuentas WhatsApp/IA/VAPID y 5–10 design partners.
2. **Owner+dev:** ejecutar D3 (WhatsApp texto/audio/foto, IA real, Web Push Android/iOS, Resend/emails con marca, alertas) con credenciales sandbox y registrar evidencia según `docs/produccion/checklist-ola-0-y-pruebas-reales.md`.
3. **Owner+dev:** validar en staging F6 (PWA instalada, push, HTTPS/VAPID, retención) y los flujos F5/B5/B6 (órdenes con PDF/adjuntos/multi-producto, marca por cliente, emails con `vía RindeCampo`).
4. **Owner:** decidir F2/F3 (si hay partner/fuente licenciada en la ventana) y F4 (add-on ARCA; el export contable actual ya cubre al contador). Sin esas decisiones/credenciales no se agrega código nuevo.
5. **Owner+dev:** UAT con design partners en staging según `docs/produccion/uat-go-live.md` (incluye cartera/marca/portal, órdenes completas, export contable, captura WhatsApp/IA, alertas/push, PWA offline y cierre PDF).
6. **Validador externo independiente:** revisión de solo lectura del release candidato → corregir hasta **APTO** sin altos/medios abiertos.
7. **Owner+dev:** publicar release candidata, commit/tag de cierre y actualizar ficha de versión/estado final.

> Regla de cierre: mientras no exista evidencia real de Ola 0, D3, UAT y validación externa **APTO**, el estado es “desarrollo cerrado / release pendiente de operación y validación”, no “listo para lanzar”.

---

## 11. Referencias

- `plans/plan-fase-2-2026-12-25.md` (plan marco y estado de olas)
- `docs/producto/implementacion-fase-2-2026-12-26.md` (qué se hizo y verificación)
- `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`
- `docs/producto/hoja-de-ruta.md`, `docs/producto/estado-y-brechas-2026-12-24.md`
- `docs/produccion/` (runbooks), `docs/seguridad/auditoria-2026-12.md`
- `AGENTS.md` (reglas del proyecto)
