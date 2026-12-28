# ADR 0003 — ARCA / facturación electrónica: alcance de Fase 2 y add-on separado

- **Fecha:** 27 de diciembre de 2026
- **Estado:** Aceptado para el alcance de Fase 2. La facturación electrónica **no está implementada** y queda como add-on/producto separado sujeto a aprobación explícita del owner.
- **Alcance:** decisión de producto/técnica sobre el export contable existente y la facturación electrónica ARCA (ex AFIP) en RindeCampo.
- **Documentos relacionados:** `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` (C4), `plans/plan-fase-2-2026-12-25.md` (Ola 5, sección 5.3 y Ola F), `docs/producto/implementacion-fase-2-2026-12-26.md`, `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`.

## Contexto

RindeCampo/AgroForm es una aplicación de gestión agrícola. Su foco es labores, costos, stock, ingresos/margen, cierre de campaña, cartera de asesores y operación de campo; **no es un ERP contable ni un sistema de facturación fiscal**.

La Ola 5 de Fase 2 tenía dos cosas distintas bajo el mismo paraguas:

1. **Export contable para el contador:** paquete de datos por campaña/campo/lote conciliado con el cierre, en CSV, XLSX y PDF.
2. **Facturación electrónica ARCA:** emisión de comprobantes fiscales con intervención de servicios de ARCA (WSAA/WSFE u equivalente), certificados digitales y CAE.

El owner definió la facturación electrónica como **add-on P1 opcional** (no bloqueante del lanzamiento) y pidió un documento de decisión antes de invertir en ella. El export contable, en cambio, es P0 y ya fue implementado en C1–C3 (`ExportContableService`, `ExportContableCsvWriter`, `ExportContableXlsxWriter`, `ExportContablePdfWriter`, `ExportContableController`, `AuditoriasExportacion`).

## Decisión

### 1. El export contable actual (implementado) cubre la necesidad del contador

El paquete para el contador se mantiene como la respuesta de producto de Fase 2:

- **Formatos disponibles:** CSV UTF-8 con BOM (separador `;`, formato es-AR), XLSX OOXML sin dependencias externas y PDF resumen con iText.
- **Contenido:** hojas/secciones de Metadatos, Gastos, Compras (con remito/SENASA cuando existe), Ventas, Labores, Totales, Resultados y Totales por cultivo, generadas desde un **único dataset** para que los tres formatos concilien entre sí.
- **Criterio de conciliación (C3):** las compras ya generan un gasto de campaña; se listan como detalle informativo y no se suman dos veces. Gastos y compras son de nivel campaña (el modelo no los asigna a campo/lote); labores y ventas se filtran por campo/lote cuando se usa ese filtro, y el export deja explícita la diferencia entre totales de campaña y filtrados.
- **Trazabilidad y permisos:** cada descarga se registra en `AuditoriasExportacion` (licencia, usuario, campaña, filtros, formato, archivo); si la auditoría falla no se entrega el archivo (`AUDIT_ERROR`). El acceso está habilitado para Administrador y Contador (SuperAdmin con bypass), no para roles de solo lectura acotada.

**Límites explícitos:** este export no emite comprobantes fiscales, no calcula IVA/percepciones/retenciones, no determina impuestos, no reemplaza libros o declaraciones juradas y no tiene validez fiscal ante ARCA. Es un insumo de datos para que el contador prepare la contabilidad y, si corresponde, facture en su propio sistema.

### 2. La facturación electrónica ARCA queda fuera del alcance P0 de Fase 2

No forma parte de Fase 2 ni del release candidato:

- No se implementan WSAA, certificados digitales, puntos de venta, CAE, comprobantes fiscales, códigos QR fiscales, contingencia ni integración con los web services de ARCA.
- No se promete facturación electrónica en la UI, la landing, los planes ni la documentación comercial mientras no exista un add-on aprobado, implementado y validado en homologación.
- Tampoco se afirma que el export CSV/XLSX/PDF sea una "factura" o un "export ARCA": es un **export contable para el contador**.

### 3. Add-on/producto separado si el owner lo aprueba

Si el owner aprueba investigar y construir el add-on, el alcance candidato a validar en un spike separado es:

- Configuración fiscal por licencia (y, si aplica, por cliente de la cartera): CUIT, condición frente al IVA, punto de venta, certificado digital, ambiente de homologación/producción y datos de contacto fiscales.
- Emisión de comprobantes electrónicos (factura y, si el negocio lo pide, notas de crédito/débito) con CAE y representación gráfica/QR, partiendo de ventas/operaciones seleccionadas o de un módulo de emisión acotado.
- Integración con ARCA mediante WSAA/WSFE (implementación directa) o a través de un proveedor intermediario habilitado, detrás de una abstracción que permita cambiar de implementación.
- Estados y trazabilidad del comprobante: pendiente, emitido con CAE, rechazado, anulado/nota asociada, con idempotencia y conciliación ante reintentos.
- Consulta/historial, export, permisos por rol, auditoría y soporte operativo.

Queda **fuera** del add-on candidato: ERP contable completo, libros de IVA/sueldos, liquidación de impuestos, cuentas corrientes, bancos, nómina o presentación de declaraciones juradas. Esas capacidades no pertenecen al foco de RindeCampo (ver estrategia y hoja de ruta).

### 4. Costos, riesgos y requisitos fiscales/legales

| Dimensión | Implicancia | Acción / mitigación antes de construir |
|---|---|---|
| **Desarrollo y homologación** | Integración sensible, pruebas en ambiente de homologación, manejo de errores y conciliación; estimación a definir en spike, no comprometida en Fase 2. | Spike acotado con alcance escrito, criterios de aceptación y presupuesto aprobado por owner. |
| **Certificados y proveedor** | Emisión/renovación de certificados digitales por emisor y, si se usa intermediario, costos y dependencia de un tercero; costos a cotizar. | Definir emisor, custodia y responsable de renovación; comparar implementación directa vs. proveedor. |
| **Cumplimiento fiscal/legal** | Quién es el emisor, qué comprobantes se emiten, alícuotas/IVA/percepciones, moneda y cotización, numeración/punto de venta, conservación de comprobantes y registros, textos legales y responsabilidad fiscal. La normativa y los regímenes aplicables deben validarse con contador/asesor fiscal; este ADR no es asesoramiento legal. | Dictamen/validación escrita del contador y asesor legal antes de codificar; revisar términos y condiciones del add-on. |
| **Disponibilidad/rechazos de ARCA** | Caídas, timeouts o rechazos pueden dejar comprobantes sin CAE o duplicados. | Outbox/cola con reintentos y backoff, idempotencia por operación, estados explícitos, conciliación y procedimiento de contingencia acordado con el contador. |
| **Doble emisión / numeración** | Reintentos o concurrencia pueden duplicar comprobantes o consumir numeración. | Clave de idempotencia, bloqueo por punto de venta/licencia, prohibición de emisión manual duplicada y auditoría. |
| **Seguridad de credenciales** | Certificados y claves privadas son secretos críticos por licencia. | Bóveda/cifrado, ACL restringida, nunca en repo ni logs, rotación/revocación, acceso mínimo y auditoría; multi-tenancy estricto por licencia. |
| **Datos fiscales y privacidad** | Se incorporan datos fiscales/de terceros y comprobantes que deben conservarse y protegerse. | Minimización, control de acceso por rol, backups, retención definida con el contador, RLS por licencia. |
| **Mantenimiento normativo** | Cambios de ARCA o de regímenes pueden requerir actualizaciones. | Responsable funcional asignado y cláusula de alcance/evolución; no prometer actualización automática. |
| **Soporte y operación** | Incidentes fiscales son sensibles y pueden requerir atención fuera de horario. | Runbook de incidentes, guardia, monitoreo y acuerdo de soporte definidos antes de vender el add-on. |
| **Comercial** | Debe tener precio/plan claro y no confundirse con el export incluido. | Definir add-on, entitlement por plan y textos comerciales revisados. |

### 5. Criterios de diseño para una integración futura

Si se activa, debe hacerse como **bounded context separado**, sin contaminar el núcleo agrícola:

1. **Aislamiento:** entidades `ITenantEntity` por licencia, query filters, write guard y RLS; los certificados/datos fiscales de una licencia nunca se exponen a otra. Si se asocia a cliente de cartera, el alcance se resuelve server-side (nunca por parámetro del cliente).
2. **Alcance de sistema acotado:** sólo los procesos de emisión/consulta que lo necesiten abren `BeginSystemScope` explícito y justificado en la allowlist de tests de arquitectura; no se usa `IgnoreQueryFilters()`.
3. **Secretos:** certificados y claves en bóveda o almacenamiento cifrado con ACL, referenciados por identificador; nada de certificados ni contraseñas en `appsettings`, base en claro, logs o repositorio.
4. **Emisión confiable:** máquina de estados, outbox/reintentos, bloqueo por punto de venta/licencia, idempotencia y conciliación con CAE; nunca devolver éxito si no hay CAE válido.
5. **Roles y auditoría:** permisos explícitos (emisión sólo roles autorizados), auditoría de emisión/consulta/anulación y de accesos a certificados; sin exponer datos fiscales a roles de solo lectura acotada.
6. **Observabilidad y soporte:** logs sin secretos ni datos sensibles innecesarios, métricas de emisiones/rechazos, alertas y runbook de incidentes.
7. **Pruebas:** homologación/ARCA sandbox con credenciales de prueba, tests de idempotencia, rechazo, timeout, reintento, aislamiento entre licencias y regresión del export actual.
8. **Plan/entitlement:** bandera de plan/add-on fail-closed, catálogo de planes y landing actualizados sólo cuando el add-on esté disponible y validado.

### 6. Criterio de activación por owner

No se inicia desarrollo del add-on hasta que el owner apruebe y documente:

- [ ] Aprobación escrita del add-on, alcance mínimo (comprobantes incluidos), presupuesto y ventana.
- [ ] Validación del contador/asesor legal sobre modelo de emisor, comprobantes, requisitos fiscales, conservación y textos legales.
- [ ] Evidencia de demanda: al menos un design partner/cliente dispuesto a probar y pagar el add-on, con datos de prueba en homologación.
- [ ] Decisión de implementación (directa o proveedor), responsable de certificados y ambiente de homologación disponible.
- [ ] Revisión de seguridad/arquitectura y plan de pruebas de aislamiento/idempotencia.
- [ ] Pricing/plan, términos y runbook de soporte/incidentes definidos.

Mientras estos criterios no se cumplan, el único compromiso de producto es el **export contable CSV/XLSX/PDF** ya implementado.

## Consecuencias

- El lanzamiento de Fase 2 no depende de ARCA ni de certificados fiscales.
- La documentación, landing y propuesta comercial deben describir el export como "paquete para el contador" y no insinuar facturación electrónica implementada.
- Cualquier trabajo futuro de facturación electrónica requiere un plan/spike propio aprobado por owner, con presupuesto, validación fiscal y revisión de seguridad; no se considera deuda implícita de Fase 2.
- El export actual sigue siendo la base de datos contable: si el contador pide columnas o formatos adicionales, se evalúan como mejora incremental del export (F4), sin mezclar con la emisión fiscal.
