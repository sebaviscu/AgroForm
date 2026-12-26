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
