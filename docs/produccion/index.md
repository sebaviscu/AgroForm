# Operación de producción — AgroForm

- **Elaborado:** 9 de diciembre de 2026
- **Base de código:** commit `9c7119b` más los cambios de cierre de producción del árbol de trabajo.
- **Alcance:** documentación operativa para desplegar, respaldar, rotar credenciales, observar y aceptar AgroForm en producción.
- **Estado:** borrador operativo para revisión. Los procedimientos marcados como **[PROPUESTO]** no fueron ejecutados de punta a punta para esta documentación; deben validarse en staging antes del go-live.
- **Verificación de esta tarea:** solo lectura de código, configuración y scripts. No se ejecutaron build, tests, scripts SQL, backups ni restores para producir estos documentos.
- **Regla:** este índice y los runbooks no reemplazan el plan `plans/plan-cierre-produccion-2026-12.md` ni la ficha `version.md`. Los complementan con el "cómo".

> **Advertencia:** estos documentos no modifican código, configuración ni scripts. Tampoco implican que producción esté validada. Toda afirmación sobre el estado del software sale de `version.md`, del plan de cierre y de la lectura del código; no de una ejecución de producción.

---

## 1. Orden de lectura

| # | Documento | Cuándo usarlo | Contenido principal |
|---|---|---|---|
| 1 | [Runbook de despliegue](runbook-despliegue.md) | Primer despliegue, release, cambio de configuración o rollback | Precondiciones, secretos, SQL desde cero, publish, health check, smoke, rollback y contactos |
| 2 | [Runbook de backup y restore](runbook-backup-restore.md) | Operación diaria, simulacro mensual, incidente de datos | Full/diferencial/log, retención, RPO/RTO propuestos, restore aislado y verificación post-restore |
| 3 | [Runbook de rotación de secretos](runbook-rotacion-secretos.md) | Rotación programada, sospecha de filtración o purga de Git | Inventario, rotación sin downtime, verificación, rollback y purga de historial |
| 4 | [Observabilidad](observabilidad.md) | Antes del go-live, incidentes y revisión mensual | Serilog, health checks reales y brechas, métricas, alertas, dashboards y auditoría |
| 5 | [UAT y go-live](uat-go-live.md) | Aceptación funcional, seguridad y decisión go/no-go | Matriz de escenarios, criterios de aceptación, checklist y firmas |
| 6 | [Integración satelital con Copernicus](copernicus-integracion.md) | Entender cómo funciona, configurarla, usarla y ver brechas conocidas | Arquitectura, credenciales, endpoints, tablas, operación y faltantes |
| 7 | [Automatización satelital con Activepieces](activepieces-copernicus.md) | Configurar o probar la actualización programada de índices satelitales | Contrato HTTP, flujo recomendado, API key, timezone y manejo de errores |
| 8 | [Runbook de onboarding de asesor y portal del productor](runbook-onboarding-asesor-y-portal-productor.md) | Alta de clientes de cartera, usuarios Productor/Lectura, portal `/Portal/MiPortal`, PDF y enlaces públicos | Cartera, marca visual por licencia y por cliente (B5), branding de emails (B6), roles, portal autenticado, revocación/expiración de enlaces y troubleshooting |
| 9 | [Checklist Ola 0 y pruebas reales (D3)](checklist-ola-0-y-pruebas-reales.md) | Preparación de staging/producción, rotación de secretos, SQL incremental, MP sandbox, WhatsApp/IA/Web Push/Resend y UAT | Acciones owner/operación con evidencia, pruebas reales D3 y criterios de salida (sin secretos) |
| 10 | [Pendientes del owner: credenciales y acciones](pendientes-owner-2026-12-28.md) | Vista rápida del owner al 28/12/2026 | Credenciales/accesos pendientes, acciones operativas, decisiones y orden sugerido de ejecución |

### Lectura según el escenario

- **Ambiente nuevo:** 1 → 2 → 3 → 4 → 5 → 6 → 7.
- **Release normal:** 5 (regresión UAT) → 1 (despliegue) → 4 (monitoreo).
- **Automatización satelital (Copernicus + Activepieces):** 6 → 7 → 1 (despliegue/configuración) → 4 (monitoreo).
- **Onboarding de asesor/cartera y portal del productor:** 8 → 5 (UAT) → 4 (monitoreo).
- **Preparación de lanzamiento / Ola 0 y pruebas reales:** 9 → 3 (rotación) → 1 (despliegue) → 2 (backup/restore) → 5 (UAT/go-live).
- **Pendientes del owner (vista rápida):** 10 → 9 (detalle y evidencia) → 3 → 1 → 2 → 5.
- **Incidente de disponibilidad:** 4 (diagnóstico) → 1 (rollback) → 2 (restore si hay datos comprometidos).
- **Incidente de seguridad:** 3 (rotación inmediata) → 4 (evidencia y alertas) → 5 (revalidación).
- **Pérdida de datos:** 2 (restore) → 1 (verificación de aplicación) → 5 (aceptación del restore).

---

## 2. Convenciones

| Marca | Significado |
|---|---|
| **[VERIFICADO EN CÓDIGO]** | Se leyó en el código o en los scripts del repositorio; no implica prueba en runtime. |
| **[PROPUESTO]** | Procedimiento u objetivo recomendado, pendiente de validar en staging. |
| **[BRECHA]** | Comportamiento ausente o insuficiente en el código actual. Requiere cambio de código o aceptación formal de riesgo. |
| `<...>` | Valor a reemplazar por el operador. Nunca pegar credenciales en este repositorio. |
| `[completar]` | Dato de contacto, dominio, host o responsable que debe definirse antes del go-live. |
| `AgroForm` | Nombre de base de datos usado por los scripts. Si se cambia, hay que adaptar una copia de los scripts. |

- Los comandos de PowerShell asumen ejecución desde la raíz del repositorio, salvo que se indique otra ruta.
- Los comandos de SQL asumen una cuenta administradora con permiso para crear bases, logins, roles y políticas de seguridad. No usar `agroform_app` para tareas de DDL.
- No imprimir valores de secretos en consola, tickets, capturas ni logs. Los ejemplos usan variables de entorno o prompts interactivos.

---

## 3. Supuestos de infraestructura

Estos supuestos deben confirmarse por escrito antes de ejecutar el runbook de despliegue:

1. **SQL Server 2022** (o una edición que soporte Row-Level Security, `CREATE SECURITY POLICY` y `SESSION_CONTEXT`). La suite de integración se desarrolló contra SQL Server 2022/LocalDB.
2. La cuenta de despliegue puede **crear logins, usuarios, roles, grants y políticas RLS**. Un hosting compartido que no permita `CREATE LOGIN` o `CREATE SECURITY POLICY` no sirve para este esquema.
3. La aplicación corre en **una instancia** al momento del go-live. Si se escala horizontalmente, se necesita un almacenamiento compartido de claves de DataProtection y sesiones afines (sticky sessions) o un cambio de código para sesión distribuida.
4. Hay un **dominio HTTPS** y un certificado válido. La aplicación fuerza HTTPS y cookies `Secure`.
5. Hay un mecanismo externo de **backup, monitoreo y alertas**. El repositorio no configura SQL Server Agent, almacenamiento externo ni un sistema de alertas.
6. Existe una **bóveda de secretos** o, como mínimo, variables de entorno con acceso restringido. `appsettings*.json` no contiene credenciales.
7. Los contactos de la sección de roles se completan antes del go-live. Si no hay responsable de guardia, el go-live queda en **no-go**.
8. El esquema es **manual**: no hay migraciones EF Core. Un cambio de esquema se aplica con scripts revisados; el rollback de datos es backup/restore o forward-fix.

---

## 4. Estado de partida y límites conocidos

Estado reportado al 8 de diciembre de 2026 (según `version.md` y el plan de cierre):

- Build: **0 errores / 0 advertencias**.
- Suite unitaria: **412/412**.
- Suite de integración SQL/RLS: **9/9 reportado** contra SQL Server real (verificar el conteo vigente al ejecutar `dotnet test`; el proyecto puede haber sumado casos).
- `dotnet list package --vulnerable`: sin paquetes vulnerables reportados.

> `version.md` todavía contiene una línea que dice que no hay tests de integración contra SQL Server. Esa línea está desactualizada respecto del plan de cierre y del proyecto `AgroForm.Tests.Integration`; para el go-live vale la evidencia de la ejecución actual, no el texto de la ficha.

Límites que la documentación no oculta:

| Tema | Estado actual | Implicancia operativa |
|---|---|---|
| RLS y `DELETE` | **[VERIFICADO EN CÓDIGO]** RLS aplica `FILTER` y `BLOCK` en `INSERT`/`UPDATE`, y `BLOCK ... BEFORE DELETE` en todas las tablas de tenant. | Un DELETE fuera de la licencia o de un scope de sistema se rechaza o afecta 0 filas; el write guard de la aplicación sigue siendo la primera barrera. |
| Health check | **[VERIFICADO EN CÓDIGO]** `GET /health` usa `SqlConnectivityHealthCheck` (conexión SQL directa con timeout acotado, sin EF ni reintentos) y verifica conectividad SQL. | Útil como readiness básico; no valida DataProtection, RLS ni que el login tenga permisos. |
| Health satelital | **[VERIFICADO EN CÓDIGO]** `GET /satelite/health` llama a Copernicus y devuelve HTTP 200 incluso con `status: unhealthy`. | Monitorear el campo JSON `status`, no solo el código HTTP. |
| Migraciones | No hay migraciones EF Core ni baseline versionado. | `base_datos.sql` hace `DROP DATABASE`; solo sirve para una base nueva. Los cambios en bases existentes requieren script revisado y backup. |
| Catálogos | `Catalogo`/`Cultivo` siguen con `IdLicencia` nullable en la misma tabla. | El modelo global + override es follow-up; no prometerlo como parte de este go-live. |
| Fuente de tenant | La campaña activa de usuarios normales se guarda en sesión; quedan claims de simulación y un helper interno `UpdateClaimAsync` (ya no es acción HTTP). | El middleware y los query filters son la fuente efectiva; no cambiar sin tests. |
| Auditoría | Hay columnas `RegistrationDate/User` y `ModificationDate/User`; no hay tabla de auditoría central ni historial de bajas. | Para auditoría formal, implementar el registro descripto en `observabilidad.md`; mientras tanto, conservar logs y backups. |
| Logs | Serilog escribe en `logs/logfile*.txt` con nivel mínimo `Warning`, retiene 3 archivos mensuales y excluye `UnauthorizedAccessException`. | No hay logs de requests ni de acciones exitosas. Ver brechas en `observabilidad.md`. |
| `web.config` | **[VERIFICADO EN CÓDIGO]** Declara `ASPNETCORE_DETAILEDERRORS=false` y `stdoutLogEnabled=false`. | Verificar que la copia publicada conserve ambos en `false`. |
| `insert.sql` | **[VERIFICADO EN CÓDIGO]** Solo inserta catálogos; ya no crea usuarios ni credenciales. | El primer SuperAdmin se crea con el bootstrap del runbook de despliegue. |
| CI | `.github/workflows/ci.yml` está versionado; en esta sesión se ejecutó la verificación local, no el pipeline completo en el remoto. | La evidencia de release debe incluir build/tests locales y el CI verde una vez integrado. |
| Multi-instancia | Sesión en memoria (`AddDistributedMemoryCache`) y claves de DataProtection en disco. | Requiere sticky sessions y clave compartida, o cambio de código. No asumir HA sin probarlo. |
| Rotación de API keys | Las API keys satelitales son por licencia (`dbo.ApiKeysLicencia`); se rotan desde `/ApiKey/Rotar` (SuperAdmin) y la anterior queda revocada al instante. | `Automation:ApiKey` global sigue siendo una sola clave para `/api/automation/*`, con ventana de indisponibilidad al rotarla. |

---

## 5. Roles y contactos

Completar antes del go-live. No inventar nombres ni teléfonos.

| Rol | Responsabilidad | Titular | Suplente | Contacto | Escalamiento |
|---|---|---|---|---|---|
| Release Manager | Autoriza ventana, coordina despliegue y rollback | `[completar]` | `[completar]` | `[completar]` | Inmediato |
| DBA | SQL, backups, restore, logins y RLS | `[completar]` | `[completar]` | `[completar]` | 15 min |
| Infraestructura / SRE | Hosting, IIS/Kestrel, red, TLS, disco | `[completar]` | `[completar]` | `[completar]` | 15 min |
| Seguridad | Rotación, incidentes, evidencia y purga Git | `[completar]` | `[completar]` | `[completar]` | 30 min |
| Product Owner | UAT, alcance y decisión de negocio | `[completar]` | `[completar]` | `[completar]` | 1 h |
| Desarrollo / On-call | Diagnóstico de aplicación y fix forward | `[completar]` | `[completar]` | `[completar]` | 15 min |

**Regla:** el go-live no se autoriza si Release Manager, DBA e Infraestructura no tienen titular y suplente disponibles en la ventana.

---

## 6. Mantenimiento de esta documentación

- **Revisión programada:** trimestral, o antes si cambia el esquema, el hosting, un login, la política de backups o el flujo de autenticación.
- **Después de un incidente:** actualizar el runbook correspondiente con la causa, la acción y el tiempo real; no borrar la evidencia.
- **Después de una rotación:** registrar fecha, responsable, secreto rotado (sin valor), verificación y próximo vencimiento en `runbook-rotacion-secretos.md`.
- **Después de un restore:** registrar el simulacro en `runbook-backup-restore.md`.
- **Owner propuesto:** Release Manager + DBA + Seguridad. Una sola persona no debe aprobar su propio cambio de producción.

---

## 7. Registro de cambios

| Fecha | Cambio | Autor | Revisión |
|---|---|---|---|
| 2026-12-09 | Creación inicial de los seis documentos operativos | `[completar]` | Pendiente de revisión por DBA, Seguridad y Product Owner |
| 2026-12-21 | Se agrega la guía de automatización satelital con Activepieces y la integración Copernicus | `[completar]` | Pendiente de validación en staging |
| 2026-12-27 | Se agregan el runbook de onboarding de asesor/portal del productor y el checklist de Ola 0 y pruebas reales D3 | `[completar]` | Pendiente de ejecución/validación en staging y revisión del owner |
| 2026-12-28 | Se agrega el documento consolidado de credenciales y pendientes del owner (`pendientes-owner-2026-12-28.md`) | `[completar]` | Pendiente de revisión/ejecución del owner |

---

## 8. Referencias

- `AGENTS.md` — reglas operativas y de arquitectura.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento multi-licencia.
- `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`, `docs/adr/0003-arca-facturacion-electronica.md`, `docs/adr/0004-branding-por-cliente-y-emails.md` — decisiones de cartera/white label, ARCA y branding por cliente/emails.
- `plans/plan-cierre-produccion-2026-12.md` — alcance y criterios de cierre.
- `plans/plan-multitenancy-2026-12.md` — diseño y estado de multi-tenancy.
- `version.md` — ficha de la versión candidata.
- `Script SQL/base_datos.sql`, `Script SQL/fks_compuestas.sql`, `Script SQL/rls_multitenancy.sql` — esquema y RLS.
- `Script SQL/sp_labores.sql` — procedimiento usado por la pantalla de labores.
- `.github/workflows/ci.yml` — pipeline propuesto (no validado en el remoto).
