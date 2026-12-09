# Plan de cierre para producción — AgroForm

- **Fecha:** diciembre 2026
- **Base:** commit `9c7119b` (“Endurece multi-tenancy, autenticacion y configuracion”)
- **Estado verificado:** `dotnet build` con 0 errores / 0 advertencias y **412 tests**;
  `dotnet list package --vulnerable` sin paquetes vulnerables.
- **Objetivo:** llevar la aplicación de “suite unitaria verde” a “desplegable en producción”,
  cerrando los bloqueantes de RLS, integridad referencial, identidad/tenant, migración de
  catálogos, CI y operación.
- **Regla:** no se habilita producción hasta completar la Fase 0 y el go-live checklist.
  Las fases 1–3 pueden solaparse, pero no bloquear la salida.

> Este plan complementa `plans/plan-multitenancy-2026-12.md` y
> `plans/plan-mejoras-2026-12.md`. No repite lo ya implementado; enumera lo que falta para
> producción y cómo verificarlo.

---

## 1. Línea base: qué ya está resuelto

| Área | Estado |
|---|---|
| Login con contraseña, usuario activo y licencia | ✅ Implementado + tests |
| Simulación de licencia solo SuperAdmin y limpieza en logout | ✅ Implementado + tests |
| CSRF en AJAX (`X-CSRF-TOKEN` desde `__RequestVerificationToken`) | ✅ Implementado |
| Query filters EF + scope ambiental fail-closed | ✅ Implementado + tests |
| `GetQueryWithoutFilters`/`IgnoreQueryFilters` fuera de producción | ✅ Eliminado + test de arquitectura |
| Write guard y rechazo de escrituras cruzadas | ✅ Implementado + tests |
| RLS sobre tablas de negocio y `Usuarios` | ⚠️ Script listo, **sin validar contra SQL Server real** |
| FKs de actividades, lotes, clima, ciclos | ✅ FKs compuestas base + validación de aplicación parcial |
| Catálogos global/override | ⚠️ Aún con `IdLicencia` nullable en la misma tabla |
| Claims vs `ITenantScope` | ⚠️ Conviven; campaña aún reescribe claims |
| Secretos en `appsettings`/key ring | ✅ Removidos del repo; falta rotar historial |
| Paquetes vulnerables | ✅ Actualizados; sin vulnerabilidades reportadas |
| Publish profiles | ✅ `net10.0` |
| Suite unitaria | ✅ 412 tests |
| Tests SQL, RLS, JS/e2e | ✅ Integración SQL/RLS; E2E Playwright scaffold con escenarios autenticados pendientes de datos |
| CI/CD, observabilidad, backups, runbook | ❌ No existen |

**Conclusión:** el código ya tiene una red unitaria razonable, pero todavía no tiene
evidencia de comportamiento contra SQL Server, ni de operación real.

### Avance de implementación (8 de diciembre de 2026)

Ya implementado en esta pasada:

- Proyecto `AgroForm.Tests.Integration` con SQL Server real (LocalDB en desarrollo,
  Testcontainers/SQL Server en CI).
- Suite RLS: **12 tests verdes** contra SQL Server real (LocalDB/SQL Server).
- FKs compuestas `(Id, IdLicencia)` agregadas en `Script SQL/fks_compuestas.sql` y
  probadas con un insert cruzado rechazado por SQL Server.
- Corregidos bugs reales que el script tenía y que InMemory no detectaba:
  - `CREATE DATABASE`/`USE` en el mismo batch;
  - múltiples rutas de cascada en `EstadosFenologicos`;
  - `EXEC(N'...' + ...)` inválido para crear login/usuario/rol;
  - sintaxis inválida `AFTER INSERT, UPDATE`;
  - `SESSION_CONTEXT`/pool y login SQL probados contra SQL Server.
- P0.2 resuelto con dos logins: `agroform_app` (RLS) y `agroform_system`
  (rol `agroform_system_role`); el interceptor cambia la conexión en system scope y el
  login de app no puede saltar RLS aunque ponga `EsSistema=1`.
- Test de interceptor: una conexión reutilizada del pool cambia de licencia correctamente.
- CI inicial en `.github/workflows/ci.yml` con SQL Server, tests unitarios, integración,
  vulnerabilidades y `gitleaks`.
- P1.2 parcial: la campaña activa de usuarios normales se guarda en sesión
  (`UserContext.SetCampaniaActiva`) y `CampaniaController` dejó de reescribir el claim de
  campaña.
- P2.3/P2.4 inicial: `/health`, HSTS/headers de seguridad y rate limit de login por IP.
- P1.3: script incremental `Script SQL/migracion_2026_12.sql` para bases existentes.
- P2.2: suite Playwright en `AgroForm.Tests.E2E` (login, CSRF, Home, simulación), con
  `1 passed / 4 skipped` por falta de credenciales; TypeScript y listado OK.
- P3: runbooks de despliegue, backup/restore, rotación de secretos, observabilidad y
  UAT/go-live en `docs/produccion/`.

Pendiente inmediato de la Fase 0: P0.3 (guard genérico y relaciones con padres opcionales),
P0.4 (rotación/purga) y el caso `DELETE` bajo RLS.

---

## 2. Prioridades y esfuerzo

| Fase | Foco | Esfuerzo estimado |
|---|---|---:|
| **P0 — Bloqueante** | RLS real, FKs compuestas, rotación de secretos, CI mínimo | 10–14 días |
| **P1 — Alto** | Catálogos override, tenant único, migraciones baseline | 8–12 días |
| **P2 — Calidad** | Integración SQL, e2e/JS, observabilidad, hardening | 8–12 días |
| **P3 — Operación** | Go-live, backups, monitoreo, UAT | 4–6 días |
| **Total** | 1 desarrollador full-time | **~6–8 semanas** |

Supuestos: 1 desarrollador con conocimiento del dominio; sin buffer de imprevistos. Con dos
personas, P1 y P2 son paralelizables.

### Arranque inmediato (semana 1)

1. Crear `AgroForm.Tests.Integration` con Testcontainers SQL Server 2022.
2. Ejecutar `base_datos.sql` + `rls_multitenancy.sql` contra el contenedor y escribir los
   primeros tests de RLS (SELECT/INSERT/UPDATE, `Usuarios`, sin scope).
3. Crear `.github/workflows/ci.yml` con build, tests unitarios, vulnerabilidades y
   `gitleaks`.
4. Abrir el spike de `SESSION_CONTEXT` (P0.2) con un ADR borrador.
5. Congelar el esquema actual con un backup y un script de detección de huérfanos para P0.3.

---

# FASE 0 — Bloqueantes de producción

## P0.1 — Validar RLS contra SQL Server real

**Problema:** la política se probó solo con EF InMemory. No hay evidencia de que
`agroform_app` (sin ownership) aplique `FILTER`/`BLOCK`, ni de que el login funcione con
`SESSION_CONTEXT` en conexiones reales.

**Tareas**

1. Crear infraestructura de tests de integración:
   - Opción A (CI): Testcontainers con SQL Server 2022.
   - Opción B (local): SQL Express/LocalDB ya detectados en el equipo.
   - Base descartable por test; ejecutar `Script SQL/base_datos.sql` + `rls_multitenancy.sql`.
2. Probar con el login `agroform_app` sin `db_owner`:
   - `SELECT` con licencia 1 no devuelve filas de licencia 2.
   - `INSERT`/`UPDATE` con `IdLicencia` ajeno falla.
   - `SELECT`/`UPDATE` de `Usuarios`: login por email en system scope, luego solo propia licencia.
   - `Catalogos`/`Cultivos`/`EstadosFenologicos` opcionales: globales + propios.
   - Sin `SESSION_CONTEXT`: no devuelve filas (fail-closed).
   - `DELETE`: verificar la limitación conocida y que el write guard la cubre.
   - Reutilización de conexión del pool: el contexto no queda pegado al request anterior.
3. Incorporar los tests a CI (ver P0.4).

**Archivos:** `Script SQL/rls_multitenancy.sql`, `AgroForm.Data/Security/TenantSessionContextInterceptor.cs`,
`AgroForm.Data/DBContext/AppDbContext.cs`, nuevo proyecto/carpeta de integración.

**Criterio de aceptación:** suite de integración verde contra SQL Server real; ningún test
usa `dbo`/`db_owner` para simular la app.

---

## P0.2 - Resolver `SESSION_CONTEXT @read_only = 0` — implementado

**Implementación:** dos logins. `agroform_app` no pertenece a `agroform_system_role`;
`agroform_system` sí. Los predicados solo permiten `EsSistema=1` para miembros del rol de
sistema (o `db_owner`/`agroform_system` para administración). `TenantSessionContextInterceptor`
cambia la cadena de conexión al login de sistema únicamente dentro de `BeginSystemScope`.
Tests: login de app no puede saltar RLS con `EsSistema=1`; el interceptor usa el login de
sistema en system scope.

**Opciones a evaluar (spike de 1–2 días)**

| Opción | Ventaja | Costo/riesgo |
|---|---|---|
| A. Dos logins: `agroform_app` (RLS) y `agroform_system` (system scope, `db_owner`/bypass) + selector de conexión en el interceptor | Elimina el flag `EsSistema` para la app y el spoofing | Hay que custodiar la credencial de sistema y probar el cambio de conexión |
| B. `@read_only = 1` + `Pooling=false` para la app | Simple, sin segundo login | Impacto de performance y agotamiento de conexiones |
| C. Mantener `@read_only = 0` + mitigaciones de SQL injection | Sin cambios de infraestructura | No cierra el riesgo; solo aceptable con threat model firmado |

**Recomendación:** opción A, con ADR que documente el threat model y la separación de
credenciales. Si no es viable, opción B para una primera salida y revisar performance.

**Criterio de aceptación:** una conexión de app no puede elevar `EsSistema`; el system scope
usa una conexión explícita y auditada. Tests de conexión reutilizada.

---

## P0.3 — FKs compuestas y validación genérica del grafo

**Problema:** hoy hay validaciones de aplicación parciales. SQL Server puede aceptar una
labor de licencia 1 apuntando a un lote de licencia 2; InMemory no lo detecta.

**Tareas**

1. Definir el grafo mínimo a proteger:
   - `Lote (IdCampo, IdCampania)`.
   - `Siembra/Riego/Fertilizacion/Pulverizacion/Monitoreo/AnalisisSuelo/Cosecha/OtraLabor/Acopio (IdLote, IdCampania)`.
   - `Gasto`, `RegistroClima`, `CicloCultivo` (campaña/campo/lote/cultivo).
2. Agregar claves alternas `(Id, IdLicencia)` y FKs compuestas en
   `Script SQL/fks_compuestas.sql` (idempotente) y ejecutarlo después de `base_datos.sql`.
3. Backfill y validación de huérfanos antes de crear cada FK (`WITH CHECK`).
4. Implementar `GuardTenantForeignKeysAsync` en `AppDbContext` para relaciones que no se
   puedan compositear, o validadores de servicio reutilizables.
5. Tests contra SQL Server:
   - Insertar hijo con padre de otra licencia → rechazo de base y de aplicación.
   - Actualizar `IdLote`/`IdCampo`/`IdCampania` a uno ajeno → rechazo.
   - Datos existentes: script de detección de huérfanos.

**Criterio de aceptación:** no se puede crear ni modificar una referencia cruzada, ni por
EF ni por SQL crudo. Tests verdes con SQL Server real.

---

## P0.4 — Rotar credenciales y purgar el historial

**Problema:** las credenciales de SQL/Copernicus y el key ring estuvieron versionados. Ya se
sacaron del árbol actual, pero siguen en el historial de Git.

**Tareas**

1. Inventariar secretos con `gitleaks`/`git log -p` **sin imprimir valores**.
2. Rotar:
   - password del login SQL de la app y del login administrativo;
   - `Copernicus:ClientSecret`;
   - `Automation:ApiKey`;
   - cualquier API key de n8n/Activepieces;
   - key ring de DataProtection (generar uno nuevo).
3. Purgar el historial con `git filter-repo` (o BFG), force-push coordinado y aviso a
   colaboradores.
4. Verificar con `gitleaks detect --no-git` y `git log -p` que no queden coincidencias.
5. Documentar la rotación y la fecha en el runbook.

**Criterio de aceptación:** escaneo de secretos limpio; credenciales viejas invalidadas;
historial purgado y clonados actualizados.

---

## P0.5 — CI mínimo y gates de release

**Problema:** no hay CI; cualquier push puede romper build/tests y no hay control de
vulnerabilidades ni de secretos.

**Tareas**

1. GitHub Actions en PR y `master`:
   - `dotnet restore`, `dotnet build --no-restore`, `dotnet test --no-build`.
   - `dotnet list package --vulnerable`.
   - `gitleaks`.
   - tests de integración SQL (service container SQL Server).
2. Branch protection: PR obligatorio, checks verdes, sin force-push a `master`.
3. Publicar artefacto de build y cobertura (Coverlet) como artefacto/PR comment.
4. Documentar el pipeline en `AGENTS.md` o `docs/`.

**Criterio de aceptación:** PR de prueba bloqueado por test roto, vulnerabilidad o secreto;
`master` solo avanza con checks verdes.

---

## P0.6 — Configuración de despliegue y operación mínima

**Tareas**

1. `ConnectionStrings__SQL` con `agroform_app` sin ownership; `agroform_system` (si se elige
   P0.2-A) en un secreto separado.
2. `DataProtection:KeysPath` persistente y compartido entre instancias; nunca dentro del
   repositorio.
3. HTTPS/HSTS, cookies `Secure`/`SameSite`, headers de seguridad, health checks
   (`/health` de aplicación, no solo satélite).
4. Backups automáticos de SQL Server y prueba de restore.
5. Runbook: deploy, rollback, rotación de secretos, restauración, incidentes.

**Criterio de aceptación:** deploy en staging desde cero usando solo variables de entorno;
restore de backup verificado; health checks monitoreados.

---

# FASE 1 — Arquitectura pendiente

## P1.1 - Catálogos globales + override por licencia — decisión: variante actual

**Decisión:** se mantiene el modelo `Catalogo`/`Cultivo` con `IdLicencia` nullable +
`LicenciasCatalogos`/`LicenciasCultivos` para visibilidad/orden. Cubre global, propio y
override funcional sin una migración de esquema riesgosa. La separación en
`CatalogoLicencia`/`CultivoLicencia` queda como optimización futura, no bloqueante.

**Tareas**

1. Diseñar tablas:
   - `Catalogo`/`Cultivo` globales, sin `IdLicencia`.
   - `CatalogoLicencia`/`CultivoLicencia` con `IdLicencia`, `IdCatalogo`/`IdCultivo`,
     `Activo`, `Orden` y campos override permitidos.
   - Decidir si `LicenciasCatalogos`/`LicenciasCultivos` se reemplazan o se mantienen como
     visibilidad; evitar dos mecanismos.
2. Migración de datos:
   - filas globales (`IdLicencia NULL`) → catálogo global;
   - filas propias → override de la licencia;
   - backfill de visibilidad/orden.
3. Actualizar `CatalogoService`, `CultivoService`, `ConfiguracionController`, vistas y
   consultas de actividades/ciclos.
4. Actualizar query filters/RLS: catálogos globales sin filtro; overrides estrictos.
5. Tests: global visible para todas; override solo para su licencia; no se puede editar el
   global desde una licencia.

**Criterio de aceptación:** `Catalogo`/`Cultivo` ya no tienen `IdLicencia`; no hay ramas
`IdLicencia == null` en servicios; migración probada sobre copia con datos.

---

## P1.2 — Una sola fuente de tenant

**Problema:** conviven claims y `ITenantScope`; `CampaniaController` reescribe claims y
`BaseController.UpdateClaimAsync` sigue existiendo.

**Tareas**

1. Definir `ITenantScope` como fuente única: licencia propia, licencia activa, campaña
   activa, usuario, rol, moneda.
2. Guardar licencia/campaña activa en sesión (protegida con DataProtection), no en claims.
3. `IUserContext` lee del scope; eliminar `UpdateClaimAsync`, `SetLoginProcess` y las
   reescrituras de claims de `SimulacionController`/`CampaniaController`.
4. Implementar `[RequireTenant]` como filtro global: 403 JSON para AJAX o redirect al
   selector para MVC.
5. Selector de licencia para SuperAdmin; sin estado “ver todo” fuera de la consola admin.
6. Tests: login, simulación, cambio de campaña, logout, re-login, usuario normal no hereda
   simulación, SuperAdmin sin licencia no opera fuera de admin.

**Criterio de aceptación:** una sola resolución de tenant por request; no quedan
`UpdateClaimAsync` ni claims de licencia/campaña usados como fuente de negocio.

---

## P1.3 — Migraciones y esquema reproducible

**Problema:** el esquema es SQL manual y `base_datos.sql` hace `DROP DATABASE`; no hay
migraciones ni rollback.

**Tareas**

1. Baseline EF Core o scripts idempotentes versionados (elegir uno; no ambos).
2. Separar “crear base nueva” de “migrar base existente”.
3. Script de validación pre/post migración: conteos, huérfanos, FKs, índices.
4. Probar migración sobre copia de una base con datos.
5. Documentar rollback y backups.

**Criterio de aceptación:** una base existente se actualiza sin `DROP`; el esquema de
staging queda idéntico al de desarrollo.

---

# FASE 2 — Calidad y verificación

## P2.1 — Suite de integración SQL/RLS

- Testcontainers SQL Server en CI.
- Cobertura de FKs compuestas, query filters, RLS, interceptor, `Usuarios`, opcionales,
  `DELETE`, pool de conexiones.
- Datos semilla reproducibles y limpieza por test.
- Criterio: la suite corre en CI en < 10 minutos y falla si RLS no está activo.

## P2.2 — E2E/JS con Playwright

Escenarios mínimos:

1. Login válido / inválido / usuario inactivo.
2. Crear campo, lote y campaña; editar y borrar según rol.
3. Cambiar de licencia simulada como SuperAdmin y verificar aislamiento.
4. Crear actividad con lote/campaña propia y rechazo con referencias ajenas.
5. Perfil propio y rechazo de IDOR.
6. CSRF: POST sin token falla, con token funciona.
7. Satélite: endpoint con API key y rate limit (sin llamar a Copernicus real; mock).
8. 403 para rol insuficiente.

- Playwright .NET o Node (el equipo ya tiene Node 22); ejecutar contra Kestrel + SQL Server
  descartable en CI.
- Criterio: suite smoke estable, sin dependencia de datos de producción.

## P2.3 — Observabilidad y auditoría

- Serilog con `RequestId`, usuario, licencia, endpoint y duración.
- Health checks de app, SQL y DataProtection.
- Métricas/alerta de errores 5xx, latencia, rate limit y fallos de login.
- Auditoría de acciones administrativas (crear/editar/borrar licencias/usuarios).
- Criterio: un incidente se puede diagnosticar con logs sin acceder a la base.

## P2.4 — Hardening y performance

- Rate limiting en login y endpoints satelitales/automatización.
- Headers CSP/HSTS/X-Frame-Options; revisar cookies.
- Índices `(IdLicencia, IdCampania)` y consultas de reportes.
- Escaneo de dependencias en CI.
- Criterio: carga smoke de listados principales con P95 aceptable y sin errores.

---

# FASE 3 — Go-live

## P3.1 — Staging y UAT

- Desplegar staging con datos sintéticos.
- UAT de flujos: login, campaña, campo/lote, actividades, reportes, catálogos, usuarios,
  satélite, facturación.
- Sign-off funcional y de seguridad.

## P3.2 — Runbook y operación

- Deploy/rollback, backups/restore, rotación de secretos, incidentes, contacto.
- Monitoreo y alertas activos antes del go-live.
- Ventana de mantenimiento y plan de comunicación.

## P3.3 — Go-live checklist

- [ ] Fase 0 completa.
- [ ] RLS y FKs verificadas contra SQL Server real.
- [ ] CI verde, branch protection activo.
- [ ] Secretos rotados e historial purgado.
- [ ] Staging con configuración de producción.
- [ ] Backup y restore probados.
- [ ] E2E smoke verde.
- [ ] Monitoreo/alertas/runbook.
- [ ] UAT firmada.
- [ ] Rollback probado.

---

## 3. Roadmap propuesto

| Semana | Entregable |
|---|---|
| 1 | CI mínimo + harness SQL + tests RLS iniciales |
| 2 | P0.2 decisión/implementación de `SESSION_CONTEXT` + RLS completo |
| 3 | FKs compuestas + migración/backfill + tests SQL |
| 4 | Rotación/purga de secretos + P0.5/P0.6 |
| 5 | Catálogos override (diseño + migración) |
| 6 | Catálogos override (servicios/vistas/tests) + tenant único |
| 7 | E2E Playwright + observabilidad + hardening |
| 8 | Staging, UAT, backups, go-live |

Si hay dos desarrolladores: FKs/catálogos en paralelo con E2E/CI; RLS y tenant único no se
paralelizan con la migración de catálogos porque comparten esquema.

---

## 4. Riesgos y mitigaciones

| Riesgo | Impacto | Mitigación |
|---|---|---|
| `SESSION_CONTEXT` read-only rompe conexiones pooled | Alto | Spike P0.2; opción de dos logins; tests de pool |
| FKs compuestas requieren backfill y fallan con huérfanos | Alto | Detectar huérfanos antes; migrar en copia; backup |
| Migración de catálogos cambia servicios/vistas | Alto | Feature flag/rama corta; tests de contrato; migración de datos ensayada |
| Purga de historial con force-push | Alto | Coordinar, backup de repo, avisar a colaboradores |
| RLS no soportada en la versión/edición de SQL Server | Medio | Validar edición; SQL Server 2022 en CI |
| Faltan datos reales para UAT | Medio | Datos sintéticos representativos; validar con negocio |
| Tests e2e inestables | Medio | Selectores estables, seed determinístico, reintentos acotados |
| Cambio de tenant/claims rompe pantallas | Alto | Tests de regresión + smoke manual de 20 pantallas |

---

## 5. Definition of Done global

- Build y tests unitarios verdes, sin warnings.
- Suite de integración SQL/RLS verde en CI.
- E2E smoke verde en staging.
- `dotnet list package --vulnerable` limpio.
- Escaneo de secretos limpio e historial purgado.
- Sin referencias cruzadas posibles por base ni por aplicación.
- Una sola fuente de tenant; sin reescritura de claims.
- Catálogos global/override migrados.
- CI con branch protection.
- Backups/restore y runbook probados.
- UAT y seguridad firmadas.
- Rollback probado.

---

## 6. Fuera de alcance de este plan

- Nuevas funcionalidades de negocio.
- Rediseño visual/UX.
- Refactor cosmético de clases dios no relacionado con seguridad.
- Migración a microservicios.
- Optimización de reportes más allá del smoke de performance.

---

## 7. Referencias

- `AGENTS.md` — reglas del repo.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `plans/plan-multitenancy-2026-12.md` — diseño y estado de multi-tenancy.
- `plans/plan-mejoras-2026-12.md` — deuda técnica general.
- `version.md` — estado de la versión candidata.
