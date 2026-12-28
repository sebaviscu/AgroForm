# Implementación Fase 2 (incremental) — 26/12/2026

Implementación inicial de las olas 1–6 de `plans/plan-fase-2-2026-12-25.md` sobre la base de Fase 0/1 y el endurecimiento multitenancy del 25/12/2026. **No es el cierre de release de Fase 2:** quedan pendientes externos/owner (Ola 0), P0 de Ola 6 (portal autenticado/roles y aplicación visual del white label), export XLSX/PDF/ARCA, integraciones API de maquinaria/mercados y validación externa independiente.

## Modelo de datos, SQL y RLS

- **14 tablas nuevas** (todas `ITenantEntity`, con query filter, write guard y RLS estricta): `VinculosWhatsApp`, `CapturasEntrantes`, `ConsumosServicio`, `ReglasAlerta`, `PreferenciasAlertaUsuario`, `AlertasEnviadas`, `SuscripcionesPush` (con `EndpointHash` para índice único compatible con SQL Server), `OrdenesTrabajo`, `OrdenesTrabajoDetalle`, `EnlacesOrdenTrabajo`, `DocumentosExtraidos`, `ImportacionesMapa`, `MapasLoteResumen`, `ClientesAsesor`.
- **Columnas nuevas:** `PlanesLicencia` (`PermiteWhatsApp`, `CupoWhatsAppMes`, `CupoIAMes`), `Productos` (SENASA: registro, principio activo, carencia, reingreso), `ComprasProducto` (remito/fecha), `Campos.IdClienteAsesor`, `MarcasAsesor` (colores/texto de pie).
- **SQL manual idempotente:** `base_datos.sql`, `migracion_2027_04.sql` (nueva migración incremental), `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql`. `TenantPolicy` queda con **61 predicados FILTER** (56 estrictos + 3 opcionales + `Licencias` + `EmailEnviado`) y **183 BLOCK** (177 de tenancy + 6 de globales sensibles). `SqlServerFixture` aplica también `migracion_2027_04.sql` en la base descartable.
- **PlanLicencia:** `PlanCapacidades` incorpora `PermiteWhatsAppAsync`, `CupoWhatsAppMesAsync` y `CupoIAMesAsync` (fallback legacy y fail-closed); catálogo/DTO/VM/servicio/auditoría actualizados. Seed: Gratuito `false/0/0`, Premium `true/30/30`, Asesor/Empresa `true/100/100`.

## Olas implementadas

### Ola 1 — Captura WhatsApp/voz/foto + IA (P0, MVP)

- `WhatsAppService` (vinculación con código hasheado SHA-256, expiración, teléfono normalizado, colisión entre licencias, rate limit con `IMemoryCache` en producción), `CapturaService` (bandeja, confirmar/editar/cancelar/reintentar, idempotencia, transacción, consumo de stock vía `IActividadService`/`StockService`, gasto, `OperacionIdempotente`), `ConsumoServicioService` (contador atómico por licencia/servicio/periodo con `UPDLOCK/HOLDLOCK` + semáforo).
- Cliente `WhatsAppCloudClient` (descarga de media y envío de texto server-side, logs sin URLs firmadas), `TranscripcionAudioService`, `ExtraccionLaborIAService` con proveedor IA opcional y fallback por reglas, validador de borrador que resuelve lote/cultivo/producto/depósito contra catálogos reales y nunca confía en IDs de la IA.
- Webhook `GET/POST /api/whatsapp/webhook`: challenge, firma HMAC SHA-256, dedupe por `ProveedorMessageId`, reintento de capturas en `Error`, procesamiento sin atarse al `RequestAborted`, rate limit por IP. `ReintentarExtraccionAsync` valida plan `PermiteIA` y cupo mensual antes de llamar al proveedor.
- UI: `/WhatsApp/Index`, `/Captura/Index` + JS/tests. Config: `WhatsApp:*`, `IA:*`.

### Ola 2 — Asistente IA acotado + lectura de documentos (P1, MVP)

- `AsistenteIAService`: intenciones whitelist (`GastoPorLote`, `ResumenCampania`, `QueFaltaCargar`, `StockBajo`, `VentasMargen`), consultas determinísticas con tenancy/campaña, control de `PermiteIA`/`CupoIAMes`, registro en `ConsumoServicio`, rechazo de prompt injection sin ejecutar acciones.
- `DocumentoExtraidoService` + `DocumentoIAProviderService`: subida validada (tamaño/MIME/firma), extracción TXT/CSV local o proveedor HTTP compatible si `IA:Habilitado=true`, `IA:BaseUrl` e `IA:ApiKey` están configurados; borrador editable; confirmación transaccional a `AnalisisSuelo` o `CompraProducto` (gasto+stock) con idempotencia/bloqueo por documento (`UPDLOCK/HOLDLOCK` + semáforo), expiración persistida fuera del rollback; cancelar/reintentar. UI `/AsistenteIA/Index`, `/DocumentoExtraido/Index`.

### Ola 3 — Alertas proactivas y Web Push (P0, MVP)

- `AlertasService` + `AlertasBackgroundService`: reglas de helada, lluvia, ventana de aplicación, recordatorio y stock mínimo con parámetros JSON validados; evaluación con Open-Meteo extendido (alertas), dedupe por `ClaveDedupe`/canal (los envíos `Error`/`Omitida` se pueden reintentar), preferencias/opt-out/horario silencioso, dedupe de job por hora exacta configurada; scopes de sistema acotados y allowlist actualizada.
- Canales: in-app (`Notificacion`), email (`IEmailService`), Web Push real (RFC 8291 `aes128gcm` + VAPID ES256, SW v5 con `push`/`notificationclick`) y WhatsApp con `AlertaWhatsAppSenderService` de producción sobre `IWhatsAppCloudClient`, sólo destinatarios con `VinculoWhatsApp` verificado y consumo de cupo.
- SSRF: `SuscripcionPushService.EsEndpointValido` exige HTTPS, bloquea localhost/hosts internos/IP privadas/link-local; `/WebPush` HttpClient sin redirecciones automáticas.
- UI `/Alertas/Index` + `push.js`. Config: `Alertas:*`, `WebPush:*`.

### Ola 4 — Órdenes de trabajo, contratistas, SENASA y remitos (P0/P1, MVP)

- `OrdenTrabajoService` + `OrdenTrabajoController`: CRUD por licencia, estados, detalles, link público con token CSPRNG 32 bytes hasheado SHA-256, expiración/revocación/rate limit/404 genérico/no-store, confirmación idempotente y transaccional que genera labor + consumo de stock (un producto consumible por orden; dosis por hectárea multiplicada por superficie del lote), auditoría y export CSV de trazabilidad.
- SENASA/remitos: campos en `Producto` (registro, principio activo, carencia, reingreso), `CompraProducto` (`NumeroRemito`, `FechaRemito`), UI/JS de Producto/CompraProducto y tests. Export CSV mitiga inyección de fórmulas.
- UI `/OrdenTrabajo/Index` y `/OrdenTrabajo/Ver/{token}`.

### Ola 5 — Export contable y mapas fallback (parcial)

- `ExportContableService`/`/ExportContable/Index`: CSV UTF-8 BOM, separador `;`, formato es-AR, secciones Gastos, Compras (con remito/SENASA), Ventas, Labores, Totales, Resultados y Totales por cultivo; permisos Administrador; filtros por campaña/campo/lote; conciliación de costos labores+gastos sin duplicar compras. Exportación XLSX/PDF, auditoría persistente de descarga y conciliación formal con `ReportService` quedan pendientes.
- `ImportacionMapaService`/`/ImportacionMapa/Index`: fallback CSV tolerante (separador `;`/`,`, encabezado/posicional, decimales coma/punto, fechas), validación contra lotes/campaña, persistencia transaccional de `ImportacionMapa` + `MapaLoteResumen`, límites `ImportacionMapa:MaxBytes`/`MaxFilas`. Shapefile/ISOXML y API John Deere/FieldView pendientes.

### Ola 6 — White label y cartera (parcial)

- `MarcaAsesor` ampliado con colores validados y `TextoPie`, manteniendo bloqueo por plan; `ClienteAsesorService`/`Controller`/vista/JS con CRUD, baja lógica, asignación/quitar campos de la licencia y resumen (campos/superficie). ADR en `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`.
- **Pendiente P0:** aplicar colores/texto de marca en `PdfService`/portal, roles avanzados (`Productor`/`Lectura`/`Contador`), alcance por `ClienteAsesor` en servicios/reportes, portal autenticado del productor y branding por cliente.

### Ola 7 — Integración, seguridad y verificación

- `Program.cs`: registro de `AlertasBackgroundService`, `IWhatsAppCloudClient`/`WhatsAppCloudClient`, `IAlertaWhatsAppSender`/`AlertaWhatsAppSenderService` y cliente `WebPush` sin redirects. `appsettings.example.json` con secciones nuevas y secretos vacíos. `MenuLateral` con accesos a las pantallas nuevas. Allowlist de `BeginSystemScope` actualizada para 5 métodos nuevos (WhatsApp, alertas x2, órdenes x2).
- Revisión `agroform-reviewer` (26/12/2026) → **NO APTO** con 4 altos, 7 medios y 9 bajos. Corregidos en esta pasada: SSRF push, idempotencia/bloqueo y expiración de `DocumentoExtraido`, `ReintentarExtraccionAsync` respetando plan/cupo, dedupe de alertas reintentable y ventana horaria, `IA:Habilitado`+credenciales para proveedor remoto, consumo atómico, migración en fixture/guards de integración, `DeleteBehavior` EF alineado a SQL, orden con un solo producto/per-ha, sender WhatsApp real con vínculo verificado, rate limit/mensaje genérico de vinculación, logs sanitizados, CSV formula injection y endpoints genéricos de cartera restringidos. **Siguen abiertos/documented:** procesamiento async del webhook (hoy sincrónico con timeout de proveedor y reintento en Error), estimación de costo por tokens/alertas 80–100%, export XLSX/PDF/auditoría, marca visual en PDF/portal, portal productor/roles, Shapefile/API maquinaria, BCR/Cañuelas, facturación ARCA, prueba real de push/dispositivo y cobertura 100% en todas las ramas nuevas.

## Verificación (26/12/2026)

- `dotnet build AgroForm.sln --nologo -m:1` → **0 errores** (warnings preexistentes/nuevos de analyzers).
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **3930/3930**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **205/205** (base descartable con scripts reales e `migracion_2027_04.sql` aplicada; suite Fase 2 en colección `SqlServerFase2` con base propia).
- `cd AgroForm.Tests.E2E && npm run test:js` → **819/819**; `npm run typecheck` OK; `generate-landing-pricing.cjs --check` OK; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- Cobertura unitaria+integración Fase 2 medida en `TestResults/coverage-fase2` y `coverage-fase2-integration`: múltiples servicios/controllers/contratos nuevos en 100% de líneas; **deuda de cobertura residual** en servicios grandes (ramas de error y caminos defensivos) y `Program.cs` (wiring): no se alcanzó 100% global en todos los archivos nuevos; queda documentado como deuda a cerrar antes del cierre de Fase 2 (ver plan sección 8).
- Sin DDL sobre bases existentes; sin commit.

## Próximos pasos recomendados

1. Cerrar Ola 0 (owner): P0.1, staging/prod, MP sandbox, dominio/INPI/redes, cuentas WhatsApp/IA/VAPID y UAT.
2. Completar P0 de Ola 6 (branding visual/portal productor/roles) y export XLSX/PDF + auditoría; decidir fuentes BCR/Cañuelas y acceso maquinaria/Shapefile/ISOXML.
3. Cerrar deuda de cobertura de servicios nuevos y probar push/WhatsApp/IA en dispositivo y sandbox real; agregar procesamiento async del webhook.
4. Validación externa independiente y correcciones hasta APTO antes de release.

## Cierre de pendientes (27/12/2026)

Se implementaron las tareas de cierre B1–B4, C1–C3/C2 y D1–D2 del plan `plans/plan-cierre-fase-2-pendientes-2026-12-26.md`:

- **B1 — Branding visual:** `MarcaAsesorPublicaDto` expone `ColorPrimario`/`ColorSecundario`/`TextoPie`; `MarcaAsesorBranding` valida hex, contraste mínimo y texto; `PdfService` aplica colores y pie con fallback; `Portal/Ver`, `ReporteCompartido/Ver` y `Portal/MiPortal` aplican variables CSS seguras y pie escapado; bloqueo por plan mantenido. Email transaccional por licencia queda pendiente (EmailService no tiene contexto de licencia/marca).
- **B2 — Roles:** `Roles.Productor`, `Roles.Lectura`, `Roles.Contador`; matriz `PermisosRol`; validación de rol definido en `UsuarioService` y login; lecturas fail-closed en `BaseController`; roles en UI de Usuario y menú condicionado; `ExportContableController` habilitado para `Contador`.
- **B3 — Alcance por `ClienteAsesor`:** `Usuarios.IdClienteAsesor` (columna, FK simple y compuesta por licencia, índice), `UserAuth.IdClienteAsesor`, claim `"ClienteAsesor"` y validación en `ValidarSesionAsync`; `UsuarioService.AsignarClienteAsesorAsync` admin-only con validación de licencia/rol/cliente activo e invalidación de sesión; `AlcanceClienteAsesor` filtra `Campo`, `Lote`, `Campania`, `ClienteAsesor`, `ReporteCierreCampania`, `ReportService` y portal; `SoloLecturaAcotadaFilter` bloquea a Productor/Lectura en endpoints no marcados con `[PermiteLecturaAcotada]` (portal, reportes, lecturas de cartera y logout; `HomeController` redirige a `MiPortal`). `Campo/Lote/Campania/ClienteAsesor` bloquean escrituras para roles acotados.
- **B4 — Portal autenticado del productor:** `/Portal/MiPortal` y `/Portal/DescargarMiPortal/{idCampania}` para Productor/Lectura, rate limit, `no-store/noindex/nosniff`, branding del asesor, campañas/campos/lotes acotados; cierre/PDF solo para campaña exclusiva del cliente; en campaña compartida se excluyen gastos/compras/cierre de nivel campaña.
- **C1/C3 — Export contable:** `ExportContableService` arma un dataset único y genera CSV, XLSX OOXML (sin dependencias externas, hojas Metadatos/Gastos/Compras/Ventas/Labores/Totales/Resultados/TotalesPorCultivo), PDF resumen iText y mantiene CSV; controller/JS con botones y CSRF; conciliación con `CierreCampaniaService` y separación explícita de gastos/compras de campaña vs labores/ventas filtradas.
- **C2 — Auditoría de descargas:** entidad/tabla `AuditoriasExportacion` (tenant, RLS, grants, índices), persistencia de licencia/usuario/campaña/campo/lote/formato/archivo/filtros al generar CSV/XLSX/PDF; si falla la auditoría no se entrega el archivo (`AUDIT_ERROR`).
- **D1 — Webhook WhatsApp asíncrono:** tabla global `MensajesWebhookWhatsApp` con RLS system-only, dedupe único por `ProveedorMessageId`, estados Pendiente/Procesando/Procesado/Error, intentos/backoff/recuperación de vencidos; `EncolarWebhookAsync` responde rápido y `ProcesarPendientesAsync` + `WhatsAppWebhookBackgroundService` procesan con claim condicional SQL (`ExecuteUpdate`) y reintentos; el controller solo encola; tests de encolado, procesamiento, error/reintento, backoff/máximo y recuperación de Procesando vencido.
- **D2 — Costos/tokens/presupuesto IA:** `IAPreciosSettings` y `IAPreciosModelo` (precios por modelo/unidad, cultura invariante, negativos descartados), parseo de `usage` en extracción/documentos/asistente/transcripción, registro de tokens y `CostoEstimadoUsd` en `ConsumoServicio`, presupuesto mensual global (system scope acotado) y por licencia con corte `PRESUPUESTO_AGOTADO`, alertas 80/100% y endpoint de estado; tests unitarios de costos y presupuesto.

**Esquema/RLS actualizado:** `Usuarios.IdClienteAsesor`, `AuditoriasExportacion`, `MensajesWebhookWhatsApp`; `TenantPolicy` queda con **63 FILTER / 189 BLOCK** (se agregan las dos tablas nuevas a `base_datos.sql`, `migracion_2027_04.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `rls_multitenancy.sql`). `TenantPolicyCoverageIntegrationTests` incluye `MensajesWebhookWhatsApp` como global sensible con RLS.

### Correcciones de revisión, F1 y documentación (27/12/2026)

- **Revisión independiente de `c034d92`:** 0 críticos y sin fugas entre licencias; 1 alto (consumo/costo IA perdido en retornos tempranos/fallos de parseo en Asistente/Documentos/WhatsApp), 3 medios (system scope amplio en `ProcesarPendientesAsync`; FKs NO ACTION de `AuditoriasExportacion` a Campañas/Campos/Lotes; `UpdateRangeAsync` no persistía/invalidaba `IdClienteAsesor`) y 2 bajos (DML de app en `MensajesWebhookWhatsApp`; huecos de tests). Los 6 se corrigieron en el árbol de trabajo con `Fase2RevisorFixesTests` y ajustes de integración/allowlist.
- **F1 — Importación Shapefile/ISOXML:** `ImportacionMapaService.ProcesarAsync` detecta CSV por regresión, ISOXML/XML (`DtdProcessing.Prohibit`, límites) y ZIP con Shapefile (`.shp` + `.dbf`, `.prj` opcional, límites de entradas/descomprimido) o `TASKDATA.XML`; valida geometría básica, resuelve lotes por nombre dentro de la campaña activa y persiste en la transacción/RLS existente. `.shp` suelto devuelve error claro. UI/JS y tests unitarios/JS agregados. Sin cambio de esquema.
- **Documentación B6/C4:** `docs/adr/0003-arca-facturacion-electronica.md` (decisión ARCA/facturación), `docs/adr/0004-branding-por-cliente-y-emails.md` (B5/B6 diferidos con requisitos), `docs/produccion/runbook-onboarding-asesor-y-portal-productor.md` y `docs/produccion/checklist-ola-0-y-pruebas-reales.md`; ADR 0002 actualizado para B1–B4 y `docs/produccion/index.md` ampliado.
- **Cobertura (Ola E):** 11 archivos y 95 casos `Fase2Cobertura*` para alcance/roles, portal/cierre, export writers/auditoría, costos IA/consumo, servicios IA, WhatsApp (cola/background/sender), usuarios y reportes acotados; cobertura focalizada medida en `TestResults/coverage-ola-e-*` con exclusiones justificadas (Razor generadas/`Program.cs`/wiring, ramas SQL cubiertas por integración, ramas defensivas y lógica legacy de `ReportService`/`PdfService`/`WhatsAppService`). Segunda ronda de revisión independiente: hallazgos medios/bajos de IA/transcripción y DBF corregidos con tests en `Fase2RevisorFixesTests`.

**Pendientes al 27/12/2026:** re-revisión independiente de los cambios nuevos y validación externa APTO, D3 (prueba real sandbox WhatsApp/IA/Web Push/email con credenciales owner), F2/F3/F4/F5/F6 (APIs de maquinaria/mercados con partner, facturación ARCA solo add-on aprobado, PDF/croquis/adjuntos de órdenes, dispositivos reales), G (Ola 0 owner) y H (UAT/release). B5 y branding de emails quedan diferidos/no bloqueantes (ADR 0004). Sin DDL sobre bases existentes y sin commit nuevo.
