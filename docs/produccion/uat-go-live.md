# UAT y go-live — AgroForm

- **Objetivo:** validar funcionalmente AgroForm en un ambiente representativo, verificar los controles de seguridad y decidir de forma explícita si se habilita producción.
- **Audiencia:** Product Owner, QA, Desarrollo, Seguridad, DBA, Infraestructura y Release Manager.
- **Ambiente:** staging con configuración de producción, base separada y datos sintéticos o anonimizados. **No ejecutar UAT sobre producción.**
- **Documentos relacionados:** [Despliegue](runbook-despliegue.md), [Backup y restore](runbook-backup-restore.md), [Rotación de secretos](runbook-rotacion-secretos.md), [Observabilidad](observabilidad.md).

> **Regla:** la UAT no es un smoke. El smoke demuestra que el sitio responde; la UAT demuestra que los flujos de negocio, el aislamiento multi-licencia y la operación son aceptables. Un fallo de aislamiento entre licencias es **S1** y bloquea el go-live.

---

## 1. Ficha de la UAT

| Campo | Valor |
|---|---|
| Versión / commit | `<commit>` |
| Ambiente | `<staging>` |
| URL | `https://<host-staging>` |
| Base de datos | `AgroForm_UAT` en `<sql-host>` |
| Fecha de inicio / fin | |
| UAT Lead | `[completar]` |
| Product Owner | `[completar]` |
| QA | `[completar]` |
| Seguridad | `[completar]` |
| DBA | `[completar]` |
| Release Manager | `[completar]` |

---

## 2. Alcance

### 2.1. Incluido

- Autenticación, sesión, logout, bloqueo por intentos y CSRF.
- Aislamiento multi-licencia en UI, API y SQL (RLS).
- Campos, lotes, campañas, ciclos de cultivo.
- Labores: siembra, riego, fertilización, pulverización, monitoreo, análisis de suelo, cosecha, otras labores y acopio.
- Gastos, registros de clima, reportes y cierres de campaña.
- Configuración: catálogos, cultivos, estados fenológicos, monedas, tipos de actividad y unidades.
- Usuarios, licencias, roles y pagos de licencia.
- Satélite: tiles, índices, actualización, API key y rate limit.
- Automatización: endpoints de dólar, resumen y lluvia.
- Operación: health, logs, backups, restore, HTTPS, manejo de errores y rendimiento básico.

### 2.2. Excluido

- Pruebas de carga masiva o estrés sostenido (solo smoke de performance).
- Migración de datos históricos reales (se hace en un plan aparte).
- Alta disponibilidad multi-instancia (no está soportada sin cambios; ver supuestos).
- Aplicaciones móviles nativas.
- Cambios de código durante la UAT. Si se requiere un fix, se congela, se corrige, se redeploya y se repite la regresión afectada.

### 2.3. Brechas conocidas que no se deben "aprobar" como resueltas

| Tema | Estado | Tratamiento en UAT |
|---|---|---|
| RLS `DELETE` cross-tenant | Resuelto | El script agrega `BEFORE DELETE` en las tablas de tenant; UAT debe probar que un borrado de otra licencia no afecta filas. No dar acceso SQL crudo (TRUNCATE). |
| `/health` no prueba SQL | Conocido | No usar como criterio de readiness; el smoke incluye login y consulta real. |
| `Automation:ApiKey` única | Conocido | La rotación tiene ventana; no probar doble key como si existiera. |
| Sin tabla de auditoría central | Conocido | Validar columnas de auditoría y logs; si el negocio exige auditoría formal, es un gap de release. |
| Sin migraciones EF | Conocido | Validar que el esquema de staging se aplicó con scripts y que el restore funciona. |
| Multi-instancia sin sesión distribuida | Conocido | No probar HA; si se requiere, es un proyecto aparte. |

---

## 3. Ambiente y datos de prueba

### 3.1. Requisitos del ambiente

- [ ] Staging con la misma versión de .NET, SQL Server y configuración que producción (salvo secretos).
- [ ] HTTPS con certificado válido.
- [ ] RLS habilitada y `agroform_app`/`agroform_system` creados.
- [ ] `sp_labores.sql` aplicado.
- [ ] Backups y restore probados en staging.
- [ ] Monitoreo y alertas activos.
- [ ] Datos sintéticos o anonimizados; sin datos personales reales.
- [ ] Copernicus y automatización con credenciales de staging o mocks acordados.

### 3.2. Juego de datos mínimo

| Dato | Cantidad | Observación |
|---|---|---|
| Licencias | 2 (A y B) | Ambas activas; una puede ser de prueba con vencimiento futuro. |
| SuperAdmin | 1 | Para consola y simulación. |
| Administrador de A | 1 | Rol `Administrador`. |
| Operador de A | 1 | Rol `Operador`, para permisos. |
| Administrador de B | 1 | Para pruebas de aislamiento. |
| Campañas | 2 por licencia | Una en curso y una planificada/finalizada. |
| Campos | 2 por licencia | Con coordenadas y polígono válido. |
| Lotes | 2 por campo | Con geometría para satélite. |
| Labores | 1 de cada tipo en A | Con lote/campaña de A. |
| Catálogos | Globales + propios de A | Para visibilidad y edición. |
| Cultivos/estados | Globales + propios | Para configuración. |
| Monedas/tipos de actividad | Globales | Para configuración. |

### 3.3. Reglas de datos

- No usar el administrador demo de `insert.sql`.
- No copiar datos de producción sin anonimizar.
- No usar la misma API key de producción en staging.
- Registrar el juego de datos y cómo se recrea.

---

## 4. Roles y responsabilidades

| Rol | Responsabilidad |
|---|---|
| UAT Lead | Planifica, coordina, registra resultados y bloquea el cierre si faltan evidencias. |
| Product Owner | Define aceptación de negocio y firma el go-live. |
| QA | Ejecuta la matriz, reporta defectos y retesta. |
| Seguridad | Revisa aislamiento, CSRF, cookies, secretos, logs y RLS. |
| DBA | Verifica SQL, RLS, FKs, backups y restore. |
| Infraestructura | Verifica HTTPS, hosting, health, logs y monitoreo. |
| Desarrollo | Corrige defectos y acompaña el diagnóstico. |
| Release Manager | Coordina la ventana y la decisión final. |

---

## 5. Criterios de entrada

No empezar la UAT hasta que:

- [ ] Build y tests unitarios verdes.
- [ ] Suite de integración SQL/RLS verde.
- [ ] Staging desplegado con el artefacto candidato.
- [ ] Esquema aplicado con los scripts aprobados.
- [ ] `sp_labores.sql` aplicado.
- [ ] Datos de prueba cargados.
- [ ] Backups y restore de staging verificados.
- [ ] Monitoreo y alertas activos.
- [ ] Secretos de staging configurados y rotados.
- [ ] Contactos y ventana definidos.

---

## 6. Matriz de escenarios UAT

Convenciones:

- **P0:** bloqueante de go-live.
- **P1:** alto; debe pasar o tener aceptación formal.
- **P2:** medio; puede pasar a post-go-live con plan.
- **Resultado:** `Pendiente`, `OK`, `Falló`, `Bloqueado`, `No aplica`.
- Guardar evidencia (captura, request/response, log, consulta) en el ticket.

### 6.1. Acceso y sesión

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| A01 | Login SuperAdmin | Ir a `/Access/Login`, ingresar credenciales válidas | Redirección a `/Administrador`; cookie `AgroFormAuth` segura; sin 500 | P0 | |
| A02 | Login administrador de licencia | Ingresar con usuario de A | Redirección a `/Home`; menú según rol | P0 | |
| A03 | Login operador | Ingresar con operador de A | Acceso limitado; no puede administrar usuarios/licencias | P0 | |
| A04 | Password incorrecta | Ingresar password errónea | Mensaje genérico "Email o contraseña incorrectos"; no revela si el usuario existe | P0 | |
| A05 | Usuario inactivo | Desactivar un usuario e intentar login | Mismo mensaje genérico; no ingresa | P0 | |
| A06 | Bloqueo por intentos | Fallar 3 veces seguidas | Mensaje de bloqueo por 15 minutos; no permite login ni con password correcta durante el bloqueo | P1 | |
| A07 | Logout | Iniciar sesión y cerrar sesión | Cookie eliminada; redirección a login; simulación limpiada | P0 | |
| A08 | CSRF | Enviar POST AJAX sin `X-CSRF-TOKEN` y luego con token | Sin token: 400; con token: operación exitosa | P0 | |
| A09 | Sesión expirada | Esperar expiración o invalidar cookie | Redirección a login; no se muestran datos | P1 | |
| A10 | Acceso denegado | Operador intenta abrir una acción de administrador | 403 o página de acceso denegado; no ejecuta la acción | P0 | |

### 6.2. Multi-licencia y RLS

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| B01 | Aislamiento visual A/B | Con usuario A, listar campos, lotes, campañas, labores y reportes | Solo datos de A; ningún dato de B | P0 | |
| B02 | IDOR por URL | Con usuario A, abrir `/Campo/GetById/<id-de-B>`, `/Lote/...`, `/Campania/...` | 404/403; no se devuelve el dato de B | P0 | |
| B03 | IDOR en POST | Enviar un POST con `IdLote`/`IdCampania`/`IdCampo` de B | Rechazo (404/400/500 controlado); no se crea ni modifica el dato | P0 | |
| B04 | Simulación SuperAdmin | SuperAdmin simula licencia A | Banner de simulación; datos de A; al detener, vuelve a la consola | P0 | |
| B05 | Simulación no heredada | Cerrar sesión de SuperAdmin y entrar como usuario normal en el mismo navegador | No hereda la licencia simulada | P0 | |
| B06 | Catálogos globales | Con A, ver catálogos/cultivos globales | Visibles; no se pueden editar ni borrar desde A | P0 | |
| B07 | Catálogos propios | Crear/editar un catálogo o cultivo propio de A | Se guarda con `IdLicencia` de A; B no lo ve | P0 | |
| B08 | RLS lectura | Como `agroform_app`, setear `IdLicencia=1` y consultar `Campos` | Solo filas de licencia 1 | P0 | |
| B09 | RLS fail-closed | Sin `SESSION_CONTEXT`, consultar `Campos` | 0 filas | P0 | |
| B10 | RLS escritura | Como `agroform_app`, intentar insertar/actualizar una fila de otra licencia | Error de SQL/RLS; no se escribe | P0 | |
| B11 | RLS sistema | Como `agroform_system`, `EsSistema=1`, consultar | Todas las filas; solo con el rol de sistema | P0 | |
| B12 | DELETE cross-tenant | Intentar borrar un dato de B desde la UI de A; opcionalmente, SQL crudo como app | UI: rechazo. SQL crudo: **RLS no lo bloquea**; documentar la limitación y el control compensatorio | P0 | |
| B13 | FKs compuestas | Insertar un lote con `IdCampo` de otra licencia (SQL) | Rechazo por FK compuesta | P0 | |

### 6.3. Campos, lotes y campañas

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| C01 | Alta de campo | Crear campo con nombre, ubicación, coordenadas y polígono | Se guarda; aparece en el listado; auditoría con usuario/fecha | P0 | |
| C02 | Edición de campo | Editar nombre/superficie/coordenadas | Se actualiza; no se mueve de licencia; auditoría de modificación | P0 | |
| C03 | Baja de campo | Borrar un campo sin lotes; luego uno con lotes | Según regla de negocio; sin huérfanos ni error 500 | P1 | |
| C04 | Alta de lote | Crear lote asociado a campo y campaña de A | Se guarda; se lista bajo el campo/campaña correctos | P0 | |
| C05 | Lote con padre ajeno | Enviar `IdCampo`/`IdCampania` de B | Rechazo; no se crea | P0 | |
| C06 | Campaña actual | Crear campaña y marcarla como actual | El dashboard y las pantallas usan la campaña actual | P0 | |
| C07 | Finalizar/iniciar campaña | Finalizar una campaña e iniciar otra | Estado correcto; no se mezclan labores | P1 | |
| C08 | Filtro por campaña | Cambiar de campaña y listar labores/reportes | Solo datos de la campaña seleccionada | P0 | |

### 6.4. Labores y actividades

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| D01 | Alta de siembra | Crear siembra con lote, campaña, cultivo, fecha y dosis | Se guarda; aparece en listado y reporte | P0 | |
| D02 | Alta de riego | Crear riego con volumen/unidad | Se guarda; conversión/unidad correcta | P0 | |
| D03 | Alta de fertilización | Crear fertilización con producto/cantidad | Se guarda; campos obligatorios validados | P0 | |
| D04 | Alta de pulverización | Crear pulverización con producto, dosis y volumen | Se guarda; unidades correctas | P0 | |
| D05 | Alta de monitoreo | Crear monitoreo con plaga/enfermedad/observaciones | Se guarda; catálogos correctos | P1 | |
| D06 | Alta de análisis de suelo | Crear análisis con resultados | Se guarda; valores decimales con coma | P1 | |
| D07 | Alta de cosecha | Crear cosecha con rendimiento/superficie | Se guarda; reporte de cosecha lo refleja | P0 | |
| D08 | Alta de otra labor/acopio | Crear registros | Se guardan y listan | P1 | |
| D09 | Edición/baja de labor | Editar y borrar una labor propia | Se actualiza/elimina; no afecta otra licencia; auditoría | P0 | |
| D10 | Labor con lote ajeno | Enviar lote/campaña de B | Rechazo; no se crea | P0 | |
| D11 | Decimales es-AR | Ingresar `1.234,56` y `1234,56` | Se interpreta con coma decimal; no se corrompe | P0 | |
| D12 | Listado de labores | Abrir `/Actividad/Index` con datos | Carga el SP `GetLaboresByAsync`; sin error de procedimiento | P0 | |
| D13 | Baja de labor por operador | Operador intenta borrar una labor de A | Según la política de roles vigente: se completa solo si está permitido y nunca afecta B. Si el negocio exige que solo administre, registrar la brecha. | P1 | |

### 6.5. Reportes y cierres

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| E01 | Reporte de campo | Abrir `/Reporte/Campo`, seleccionar campo y campaña | Totales coherentes con las labores; sin datos de otra licencia | P0 | |
| E02 | Cierre de campaña | Abrir/generar cierre de campaña | Datos de la campaña; sin error; no mezcla licencias | P0 | |
| E03 | Reporte de cosecha | Abrir `/Reporte/Cosecha` | Rendimientos y superficies coherentes | P1 | |
| E04 | Reporte de aplicaciones | Abrir `/Reporte/Aplicaciones` | Productos/dosis coherentes | P1 | |
| E05 | Comparativa de campos | Abrir `/Reporte/ComparativaCampos` | Compara solo campos de la licencia | P1 | |
| E06 | Filtros y fechas | Cambiar rango de fechas/campaña | Resultados consistentes; sin error de zona horaria | P1 | |
| E07 | Performance de reportes | Medir carga con el juego de datos | P95 < 3 s (propuesto) o justificar | P2 | |
| E08 | Impresión/exportación | Usar la impresión del navegador o exportación disponible | Formato legible; sin datos de otra licencia | P2 | |

### 6.6. Configuración y catálogos

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| F01 | Catálogo global | Ver un catálogo global en configuración | Visible; no editable por licencia | P0 | |
| F02 | Catálogo propio | Crear/editar catálogo de A | Se guarda con A; B no lo ve | P0 | |
| F03 | Visibilidad | Alternar visibilidad de catálogo/cultivo | Solo afecta a la licencia; no al global | P0 | |
| F04 | Cultivo y estados | Crear cultivo propio y estados fenológicos | Estados quedan asociados a la licencia del cultivo | P0 | |
| F05 | Monedas | Editar cotización/tipo de cambio | Solo administrador; valores con coma decimal | P0 | |
| F06 | Tipos de actividad | Crear/editar tipo de actividad | Solo administrador; se refleja en labores | P1 | |
| F07 | Unidades de medida | Ver/editar unidades y conversiones | Labores usan la unidad correcta | P1 | |
| F08 | Permisos de configuración | Operador intenta acceder a configuración | Rechazo (403, redirect o error controlado); no debe ver ni editar la configuración. Si devuelve 500 genérico, registrar el defecto. | P0 | |

### 6.7. Usuarios, licencias y roles

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| G01 | Alta de licencia con admin | SuperAdmin crea licencia + administrador | Licencia y usuario creados; el admin puede loguearse | P0 | |
| G02 | Alta de usuario | Administrador de A crea usuario en A | Se guarda con licencia A; email único; rol válido | P0 | |
| G03 | Email duplicado | Intentar crear usuario con email existente | Rechazo claro; no se duplica | P0 | |
| G04 | Usuario inactivo | Desactivar usuario | No puede iniciar sesión; no aparece en flujos | P0 | |
| G05 | Aislamiento de usuarios | Admin de A intenta ver/editar usuario de B | 404/403; no lo modifica | P0 | |
| G06 | Escalada de rol | Usuario de A intenta asignarse SuperAdmin | Rechazo; solo autorizado puede | P0 | |
| G07 | Perfil propio | Editar perfil propio | Solo el propio; no puede editar otro por ID | P0 | |
| G08 | Licencia deshabilitada | Deshabilitar licencia A e intentar login | Login rechazado con mensaje de licencia | P0 | |
| G09 | Licencia de prueba vencida | Configurar prueba vencida e intentar login | Login rechazado | P1 | |
| G10 | Pagos de licencia | Crear/eliminar pago | Se refleja; solo rol autorizado | P1 | |
| G11 | Consola de administración | Listar licencias, pagos y usuarios | Sin datos cross-tenant indebidos; operaciones auditadas | P0 | |

### 6.8. Satélite

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| H01 | Tile autenticado | `GET /satelite/tiles/{z}/{x}/{y}.png?indice=NDVI&fecha=<fecha>` con sesión | Imagen/caché o error controlado; sin exponer credenciales | P1 | |
| H02 | Tile sin sesión | Mismo endpoint sin cookie | 401/redirección; no sirve datos | P0 | |
| H03 | Índice inválido | `indice=XYZ` | 400 con mensaje claro | P1 | |
| H04 | Fecha inválida | Fecha vacía o formato incorrecto | 400; no consulta Copernicus | P1 | |
| H05 | Índices por lote | `GET /satelite/indices/lote/{id}` de A | Solo datos de A; 404 para B | P0 | |
| H06 | Índices por campo | `GET /satelite/indices/campo/{id}` | Solo datos de A | P0 | |
| H07 | Actualización on-demand | `POST /satelite/actualizar/{idLote}` dos veces seguidas | Primera OK; segunda 429 por rate limit de 60 s | P1 | |
| H08 | API key pendientes | `GET /satelite/pendientes?diasSinActualizar=5` con `x-api-key` de licencia A | 200 con lotes de A; sin key 401; `idLicencia=B` 400; `Automation:ApiKey` global 401 | P0 | |
| H09 | API key actualizar | `POST /satelite/api/actualizar/{idLote}` con key de la licencia del lote | 200/404/429 según corresponda; sin 500 | P0 | |
| H10 | API key inválida | Key incorrecta, revocada o expirada; licencia inactiva o prueba vencida; auth/DB caída | 401 sin procesar; licencia inactiva/prueba vencida 401; auth/DB no disponible 503 (reintentar) | P0 | |
| H11 | Copernicus caído | Simular timeout/credencial inválida | Error controlado; `/satelite/health` unhealthy; no stack trace | P1 | |
| H12 | Cross-tenant satélite | Intentar lote de B con API key de A o con sesión A | 404; no consulta ni escribe | P0 | |
| H13 | Administración API keys | `/ApiKey/*` con Administrador/Operador vs SuperAdmin | No SuperAdmin 403; SuperAdmin crea/lista/revoca/rota; clave en claro sólo una vez y sin cache | P0 | |

### 6.9. Automatización

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| I01 | Dólar con key | `POST /api/automation/dolar/actualizar` con header válido | 200; cotizaciones actualizadas | P1 | |
| I02 | Dólar sin key | Sin header | 401 | P0 | |
| I03 | Dólar con key inválida | Header incorrecto | 401 | P0 | |
| I04 | Resumen semanal | `POST /api/automation/resumen/semanal` con key | 200; no falla (endpoint stub) | P2 | |
| I05 | Lluvia | `POST /api/automation/lluvia/consultar` con key (sin parámetros procesa ayer; opcional `fecha`/`desde`/`hasta`/`idLicencia`/`notificar`) | 200 con `{ ok, success, data: { camposProcesados, registrosCreados, ... } }`; 400 por fecha/rango inválido; 401 sin key o key inválida. Revisar en Clima los registros `Automático`/`Manual` y la confirmación desde el aviso agrupado. | P2 | |
| I06 | Key no expuesta | Revisar logs, URLs y respuestas | La key no aparece en logs ni en la URL | P0 | |
| I07 | Rate limit / reintentos | Repetir llamadas | Sin bloqueo inesperado; documentar el comportamiento | P2 | |

### 6.10. Operación, seguridad y rendimiento

| ID | Escenario | Pasos clave | Resultado esperado | Prioridad | Resultado / evidencia |
|---|---|---|---|---|---|
| J01 | HTTPS | Abrir `http://<host>` | Redirección 308 a HTTPS; HSTS en producción | P0 | |
| J02 | Cookies | Inspeccionar cookies de auth/antiforgery/sesión | `Secure`, `HttpOnly` donde corresponde; `SameSite` adecuado | P0 | |
| J03 | Health | `GET /health` | 200 `Healthy` en pocos segundos (timeout SQL acotado); entender que no prueba DataProtection/RLS | P0 | |
| J04 | Satélite health | `GET /satelite/health` | 200; revisar `status` del JSON | P1 | |
| J05 | 404 | Ruta inexistente | Página 404 sin stack trace | P1 | |
| J06 | 500 controlado | Provocar un error de negocio | Página/mensaje genérico; sin SQL/stack trace al cliente | P0 | |
| J07 | Logs | Revisar `logs/logfile*.txt` | Errores con contexto; sin secretos ni contraseñas | P0 | |
| J08 | Backup | Verificar full/diff/log y `RESTORE VERIFYONLY` | Recientes y válidos | P0 | |
| J09 | Restore | Restaurar en base de prueba y hacer smoke | Datos y RLS correctos; ver `runbook-backup-restore.md` | P0 | |
| J10 | RLS/FKs | Ejecutar suite de integración o consultas equivalentes | Verde; sin FKs no confiables | P0 | |
| J11 | Performance de listados | Dashboard, labores, campos, reportes con dataset | P95 < 3 s (propuesto) o aceptación documentada | P2 | |
| J12 | Navegadores | Chrome/Edge/Firefox actuales | Flujos principales sin errores de JS | P1 | |
| J13 | Responsive | Ancho móvil/tablet en pantallas principales | Usable; sin solapamientos críticos | P2 | |
| J14 | Accesibilidad básica | Teclado, foco, labels | Flujos principales navegables | P2 | |
| J15 | CSRF en formularios | Enviar formulario sin token | 400; con token OK | P0 | |
| J16 | XSS básico | Ingresar texto con `<script>` en un campo | Se escapa; no ejecuta | P1 | |
| J17 | Fuga en logs | Buscar emails/tokens/connection strings | Sin secretos; datos personales mínimos | P0 | |
| J18 | Rollback | Ejecutar rollback de app en staging | Vuelve a la versión anterior; smoke OK | P0 | |

---

## 7. Criterios de aceptación

### 7.1. Funcionales

- [ ] 100% de los casos **P0** en `OK`.
- [ ] ≥ 95% de los casos **P1** en `OK`; el resto con aceptación formal y plan.
- [ ] Ningún defecto **S1** o **S2** abierto.
- [ ] Todos los defectos S1/S2 corregidos y retestados.
- [ ] Los flujos de creación, edición, baja y consulta de cada módulo principal funcionan con datos de dos licencias.
- [ ] Los reportes y cierres no mezclan licencias ni campañas.

### 7.2. Seguridad y aislamiento

- [ ] Ningún caso de fuga de datos entre licencias (UI, API o SQL).
- [ ] RLS habilitada; `agroform_app` sin `db_owner`/`sysadmin`.
- [ ] `agroform_system` solo se usa en scopes de sistema.
- [ ] CSRF, cookies y HTTPS verificados.
- [ ] No hay secretos en logs, URLs, respuestas ni artefactos.
- [ ] El historial de Git fue purgado y los secretos rotados (o hay un plan aprobado con fecha).
- [ ] Se documentó la limitación de `DELETE` bajo RLS y el control compensatorio.

### 7.3. Operación

- [ ] Backup full/diff/log funcionando y verificado.
- [ ] Restore probado en un ambiente aislado y con smoke de aplicación.
- [ ] Monitoreo y alertas activos; al menos una prueba de cada alerta P1.
- [ ] `/health` y `/satelite/health` monitoreados según `observabilidad.md`.
- [ ] Logs recolectados y con retención definida.
- [ ] Rollback de aplicación probado.
- [ ] Runbooks revisados por DBA, Infraestructura y Seguridad.
- [ ] Contactos y guardia completos.

### 7.4. Performance

- [ ] Smoke de performance con el dataset de UAT.
- [ ] P95 de listados principales < 3 s (propuesto; ajustar con negocio).
- [ ] Sin errores 5xx durante el smoke.
- [ ] Sin crecimiento anormal de logs o del log de SQL.

---

## 8. Defectos

### 8.1. Severidad

| Severidad | Definición | Ejemplo | Tratamiento |
|---|---|---|---|
| S1 | Fuga de datos entre licencias, pérdida de datos, bypass de autenticación o RLS | Usuario A ve/edita datos de B; se puede saltar login | Bloquea go-live; fix inmediato y retest. |
| S2 | Flujo crítico bloqueado sin workaround | No se puede crear una labor, campaña o licencia | Bloquea go-live; fix o workaround aprobado. |
| S3 | Función degradada con workaround | Reporte lento, error cosmético en un filtro | Puede pasar con plan y fecha. |
| S4 | Cosmético o menor | Texto, alineación, mensaje mejorable | Post-go-live. |

### 8.2. Registro de defectos

| ID | Título | Módulo | Severidad | Pasos | Esperado | Obtenido | Evidencia | Estado | Responsable |
|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | |

Reglas:

- Un defecto S1 se reporta de inmediato a Seguridad y Release Manager; no se espera al cierre de la UAT.
- No adjuntar secretos ni datos personales en el ticket.
- Todo fix requiere retest del caso y una regresión mínima del módulo.

---

## 9. Checklist go/no-go

Completar con evidencia verificable. Una casilla sin evidencia es un **no**.

### 9.1. Producto y calidad

- [ ] Build Release 0 errores / 0 advertencias.
- [ ] 412 tests unitarios verdes (o el conteo vigente aprobado).
- [ ] Suite de integración SQL/RLS verde.
- [ ] `dotnet list package --vulnerable` limpio.
- [ ] UAT P0 completo.
- [ ] Defectos S1/S2 cerrados.
- [ ] Regresión de los módulos afectados por fixes.

### 9.2. Seguridad

- [ ] RLS verificada contra SQL Server real.
- [ ] FKs compuestas verificadas.
- [ ] `agroform_app` sin ownership.
- [ ] `agroform_system` custodiado y restringido a scopes de sistema.
- [ ] Secretos rotados; historial de Git purgado o plan aprobado.
- [ ] CSRF, cookies, HTTPS y headers revisados.
- [ ] Sin secretos en el artefacto, logs ni repositorio.
- [ ] Limitación de `DELETE` bajo RLS aceptada por escrito o mitigada.

### 9.3. Operación

- [ ] Staging con configuración de producción.
- [ ] Backup full/diff/log y retención configurados.
- [ ] Restore verificado y medido.
- [ ] Monitoreo, alertas y guardia activos.
- [ ] Logs recolectados y con retención.
- [ ] Rollback de aplicación probado.
- [ ] Runbooks revisados y aprobados.
- [ ] Ventana de mantenimiento y comunicación definidas.
- [ ] Contactos completos.

### 9.4. Negocio

- [ ] Product Owner acepta el alcance y los límites.
- [ ] Usuarios clave capacitados o con material.
- [ ] Soporte informado del cambio.
- [ ] Plan de hypercare definido.
- [ ] Criterios de éxito y métricas acordados.

### 9.5. Disparadores de no-go

El go-live es **no-go** si ocurre cualquiera de estos:

- Fuga de datos entre licencias o bypass de autenticación/RLS.
- Pérdida o corrupción de datos no recuperable.
- Backup o restore no verificados.
- Secretos expuestos sin rotar.
- Defecto S1/S2 abierto.
- Rollback no probado en un cambio de riesgo alto.
- Sin responsable de guardia o contactos.
- Sin monitoreo/alerta mínima.
- Incompatibilidad de esquema sin plan de migración/rollback.
- Hosting sin permisos para RLS/logins.

---

## 10. Firmas

La decisión se toma en una reunión de go/no-go con evidencia a la vista. Firmar no reemplaza el checklist; lo confirma.

| Rol | Nombre | Decisión (`GO` / `NO-GO`) | Fecha/hora | Firma / evidencia |
|---|---|---|---|---|
| Product Owner | `[completar]` | | | |
| Release Manager | `[completar]` | | | |
| QA / UAT Lead | `[completar]` | | | |
| Seguridad | `[completar]` | | | |
| DBA | `[completar]` | | | |
| Infraestructura / SRE | `[completar]` | | | |
| Desarrollo | `[completar]` | | | |

**Condiciones / observaciones:**

```text
[completar]
```

---

## 11. Hypercare post-go-live

### 11.1. Primeras 72 horas

- Guardia activa con Release Manager, Desarrollo, DBA e Infraestructura.
- Revisión cada 2–4 horas de:
  - 5xx y latencia.
  - Logins fallidos y bloqueos.
  - `TenantViolationException`.
  - Errores de SQL y espacio.
  - Backups y logs.
  - `status` de satélite.
- Canal único de incidentes y comunicación a usuarios.
- No desplegar cambios no críticos durante la ventana.
- Rollback disponible y ensayado.

### 11.2. Primera semana

- Revisión diaria de métricas y tickets.
- Revisión de auditoría de accesos administrativos.
- Confirmar que los backups se ejecutan y se verifican.
- Ajustar umbrales de alertas con la línea base real.
- Cerrar defectos S3/S4 según prioridad.
- Reunión de retrospectiva y actualización de runbooks.

### 11.3. Criterios de salida de hypercare

- [ ] Sin incidentes P1 en 72 horas.
- [ ] Backups y restore verificados al menos una vez.
- [ ] Alertas sin ruido excesivo.
- [ ] Defectos S1/S2 cerrados.
- [ ] Product Owner acepta el estado.
- [ ] Runbooks actualizados con datos reales.

---

## 12. Anexo: registro de ejecución UAT

| Fecha | Caso | Resultado | Evidencia | Ejecutor | Observaciones |
|---|---|---|---|---|---|
| | | | | | |
| | | | | | |

---

## 13. Referencias

- `plans/plan-cierre-produccion-2026-12.md` — alcance de cierre y go-live.
- `version.md` — estado de la versión candidata.
- `AGENTS.md` — reglas de arquitectura y multi-tenancy.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `runbook-despliegue.md`, `runbook-backup-restore.md`, `runbook-rotacion-secretos.md`, `observabilidad.md`.
