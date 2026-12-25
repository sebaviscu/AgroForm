# ADR 0001 - Aislamiento multi-licencia por construcción

- **Fecha:** diciembre 2026
- **Estado:** aceptado e implementado
- **Ámbito:** `AgroForm.Model`, `AgroForm.Data`, `AgroForm.Business`, `AgroForm.Web`

## Contexto

AgroForm es una aplicación multi-licencia: casi todos los datos de negocio pertenecen a
una licencia (`IdLicencia`). Antes de este cambio, el filtro por licencia era *opt-in*:

- Vivía en `ServiceBase` como una cadena de `if (typeof(...))` repetida en varios métodos.
- Cualquier consulta que usara `IGenericRepository<T>.Query()` directamente lo esquivaba
  (~50 puntos en el código).
- `GetQueryWithoutFilters()` llamaba `IgnoreQueryFilters()`, pero no existía ningún query
  filter real: la red de seguridad era inexistente.
- `DeleteRangeAsync`, `UpdateRangeAsync` y `ExistsAsync` no validaban licencia.
- Algunas entidades con `IdLicencia` propio (`IndiceSatelital`, `LogConsultaSatelital`)
  ni siquiera heredaban de `EntityBaseWithLicencia`, por lo que el filtro nunca les aplicaba.

En consecuencia, el aislamiento dependía de que cada desarrollador se acordara de filtrar.

## Decisión

Se reemplaza el filtro manual por **cuatro capas independientes**:

1. **Query filters de EF Core** (`"TenantFilter"`) declarados en `AppDbContext` para toda
   entidad que implemente `ITenantEntity` u `IOptionalTenantEntity`. Los filtros leen el
   tenant activo desde un singleton (`ITenantScopeAccessor`), no desde estado mutable del
   contexto, de modo que el modelo cacheado de EF no queda pegado a un request anterior.
   Son **fail-closed**: sin licencia activa no devuelven filas.
2. **Write guard** en `SaveChangesAsync`: completa `IdLicencia` en altas de entidades
   estrictas y rechaza altas, modificaciones o bajas de otra licencia
   (`TenantViolationException`).
3. **Scope de sistema explícito** (`ITenantScopeAccessor.BeginSystemScope`) como única vía
   para operaciones cross-license: login, alta de usuarios por licencia, consola de
   SuperAdmin y jobs. Se abre lo más cerca posible de la operación y se libera al salir.
4. **Row-Level Security en SQL Server** (`Script SQL/rls_multitenancy.sql`) con login
   dedicado `agroform_app` (sin ownership, no `db_owner`) y
   `TenantSessionContextInterceptor`, que publica `IdLicencia` y `EsSistema` en
   `SESSION_CONTEXT` en cada apertura de conexión.

### Clasificación de entidades

Toda entidad persistida debe declarar exactamente una categoría, y hay tests de
arquitectura que lo verifican:

| Categoría | Contrato | Semántica |
| --- | --- | --- |
| Estricta | `ITenantEntity` | La fila pertenece a una única licencia. |
| Opcional | `IOptionalTenantEntity` | `IdLicencia == null` es global (visible para todas); si no, pertenece a una licencia. |
| Global | `IGlobalEntity` | Catálogo de sistema, no se filtra por licencia. |
| Visibilidad | `ILicenciaVisibility` | Tabla auxiliar que oculta globales por licencia. |

Entidades estrictas: `Campo`, `Lote`, `Campania`, actividades, `Gasto`,
`ReporteCierreCampania`, `PagoLicencia`, `LoteGeometria`, `IndiceSatelital`,
`LogConsultaSatelital`, `LicenciasCultivos`, `LicenciasCatalogos`.

Entidades globales: `Licencia`, `Moneda`, `TipoActividad`, `UnidadMedida`,
`CampoLaborUnidad`, `CampoLaborUnidadPermitida`. Las globales sensibles `Licencia` y
`EmailEnviado` tienen además RLS especial (ver "Endurecimiento del aislamiento"): no son
catálogos compartidos.

Entidades opcionales: `Catalogo`, `Cultivo`, `Usuario` y `EstadoFenologico`
(global/propio; los estados de un cultivo propio pertenecen a su licencia).

### SuperAdmin

SuperAdmin no opera "sin licencia": siempre lo hace dentro de una licencia simulada. La
consola de administración y las operaciones cross-license son las únicas que abren un
scope de sistema, de forma explícita y localizada. Un usuario de licencia no puede
modificar ni borrar registros globales (`NOT_FOUND`).

### Escrituras

`ServiceBase.UpdateAsync` ya no asigna la entidad recibida: carga la entidad real
(filtrada por licencia) y copia solo propiedades mutables, excluyendo `Id`, `IdLicencia`,
`IdCampania`, auditoría y toda propiedad marcada `[NonUpdatable]`. Esto elimina el mass
assignment y la posibilidad de "mover" una fila a otra licencia.

### Endurecimiento del aislamiento (25/12/2026)

Se cerraron los riesgos residuales de la revisión de aislamiento del 25/12/2026:

- **Guardia runtime de RLS (`SqlTenantIsolationGuard`):** se valida al arrancar y en
  `/health` (`sql-tenant-isolation`) con conexión SQL directa, timeouts de 3 s por comando
  y 5 s totales. Verifica que el login de `ConnectionStrings:SQL` pertenezca a
  `agroform_app_role` (configurable `Tenancy:AppRole`), no sea `db_owner`, miembro de
  `agroform_system_role`, owner de la base ni `sysadmin`; que `dbo.TenantPolicy` exista y
  esté habilitada (metadata vía `VIEW DEFINITION` para `agroform_app_role`, con fallback
  conductual fail-closed que exige filas visibles para el sistema y 0 para la app); y que
  `ConnectionStrings:SQLSystem` sea distinta y use `agroform_system_role`
  (`Tenancy:SystemRole`). En `Production`/`Staging` un fallo **aborta el arranque**; el
  bypass `Tenancy:SkipSqlGuard=true`/`Tenancy:EnforceSqlGuard=false` sólo se permite en
  `Development`/`Testing` y registra `Critical`. Nunca se loguean cadenas ni contraseñas.
- **RLS para globales sensibles:** `Licencia` tiene FILTER "propia o sistema" sobre `Id` y
  BLOCK de escritura sólo sistema; `EmailEnviado` es sólo sistema (FILTER + BLOCK) y se
  revocan sus permisos para `agroform_app_role`. El login abre un `TenantScope` explícito
  de la licencia candidata recién después de validar credenciales/estado/email;
  `EmailAuditoriaService.RegistrarAsync` abre un system scope acotado (best-effort) y
  `ListarAsync`/`ObtenerAsync` exigen `IUserContext.IsSuperAdmin` y system scope.
- **Contratos fail-closed:** `CampaniaService.GetCurrentByLicencia` ya no abre system scope
  por sí mismo: exige un scope activo no-sistema cuya licencia coincida (login y
  simulación SuperAdmin abren su scope explícito); `LicenciaService.GetByIdAsync` para
  usuarios de licencia sólo permite la propia (sin scope activo abre el propio y rechaza
  scopes ajenos), `ObtenerParaLoginAsync` exige el scope explícito de esa licencia y no
  acepta system scope, y `GetAllAsync` filtra la propia para no SuperAdmin;
  `SateliteService.ActualizarIndicesLoteAsync` recibe `idLicenciaEsperada` obligatorio y
  filtra el lote por `Id` + `IdLicencia`, aun dentro de un system scope, sin escribir
  índices ni logs si no coincide.
- **Invalidación inmediata de sesión:** se mantiene el cache de 60 s de `ValidarSesionAsync`,
  pero `SesionInvalidacionService` invalida por usuario y por licencia ante cambios de
  autorización (`UsuarioService.UpdateAsync`/`UpdateRangeAsync`/`DeleteAsync`,
  `LicenciaService` cuando cambian `Activo`/`EsPrueba`/`FechaFinPrueba`,
  `SuperAdminPanelService.SuspenderAsync`/`ReactivarAsync`/`ExtenderPruebaAsync`,
  transiciones de `SuscripcionVigenciaService`, activación de licencia por Mercado Pago y
  confirmación de email en `RegistroService`). Si la consulta best-effort de usuarios por
  licencia fallara tras persistir el cambio, el TTL de 60 s sigue siendo el techo residual.
- **Gobernanza de system scopes:** `SystemScopeArchitectureTests` enumera cada
  `BeginSystemScope` de `AgroForm.Business`/`AgroForm.Web` contra una allowlist explícita
  (archivo + método + motivo). Un uso nuevo o una apertura alternativa
  (`new TenantScope(..., esScopeSistema: true)`, `AsSystem()`) falla el test y obliga a
  revisar el diseño. No hay `IgnoreQueryFilters` en producción.
- **Interceptor de conexión:** `TenantSessionContextInterceptor` conserva la cadena
  original de la conexión app entre ciclos app→sistema→app (antes, tras abrir la conexión,
  `SqlConnection` ocultaba la contraseña y el segundo ciclo fallaba), sin filtrar
  credenciales entre contextos.
- **`Automation:ApiKey`:** credencial de sistema global sólo para `/api/automation/*`; no
  se usa en frontend ni en satélite, sus lectores están acotados por test estático y las
  invocaciones de lluvia se auditan con `idLicencia` sin clave ni payload. Migrar lluvia a
  API key por licencia queda para Fase 2.

**Limitaciones de cobertura vigentes (no bloqueantes, documentadas con honestidad):**

- La invalidación por licencia es best-effort: si la consulta de usuarios falla después de
  persistir un cambio de licencia, el cache de `ValidarSesionAsync` puede sobrevivir hasta
  el TTL de 60 s. Hay test explícito del camino de fallo y está acotado por el TTL.
- El flujo satelital (`ActualizarIndicesLoteAsync`/API key/cookie) tiene cobertura de
  servicio y controller con mocks, pero no un test de integración SQL/RLS de punta a punta
  (depende de Copernicus/STAC externos).
- El caso “`dbo.Campos` vacía + `TenantPolicy` deshabilitada” está cubierto por snapshot
  unitario y por la lógica fail-closed del probe; no hay test de integración en el fixture
  compartido porque los lotes sembrados referencian `Campos` por FK.
- La verificación de login HTTP completo bajo RLS se cubre por piezas: unitarios de
  `AccessController.Login` y de scopes/claims, más integración de `ValidarSesionAsync` y
  `LicenciaService` bajo RLS real; no hay test HTTP end-to-end de login en integración.
- `AuditoriaAdmin` y `EventoWebhookMercadoPago` siguen sin RLS (globales de auditoría/webhook
  explicitados en la allowlist de `TenantPolicyCoverageIntegrationTests`); quedan como
  backlog si se decide exponerlos a consultas de licencia.

## Consecuencias

Positivas:

- El aislamiento deja de depender de la disciplina: cualquier consulta EF, incluso con
  `Set<T>()`, pasa por el filtro.
- El write guard y RLS cubren el caso de consultas crudas o inyección SQL: RLS aplica
  `FILTER` en lectura y `BLOCK` en `INSERT`/`UPDATE` sobre las tablas de negocio.
- Los tests de arquitectura impiden que una entidad nueva quede sin categoría.
- `ServiceBase` queda sin lógica condicional de licencia y con menos superficie de error.

Costos y límites conocidos:

- RLS aplica `FILTER` en lectura, `BLOCK` en `INSERT`/`UPDATE` y `BEFORE DELETE` en las
  tablas de tenant; un `DELETE` cross-tenant se rechaza también a nivel SQL. `TRUNCATE` no
  pasa por el predicado, por eso el login de aplicación no debe tener permisos crudos.
- El write guard no inspecciona entidades `IGlobalEntity`; hoy su protección es la
  autorización de los controladores (`Moneda`, `TipoActividad`). Mover esa regla al guard
  es follow-up.
- `Usuarios` tiene RLS estricta: el login resuelve el email dentro de un scope de sistema
  (`EsSistema = 1`) y, fuera de ese flujo, cada usuario solo ve las cuentas de su licencia.
- Las tablas satelitales insertadas por procesos externos (Activepieces) deben informar
  `IdLicencia`; el script de RLS backfillea desde `Lotes` y documenta el contexto de
  sesión requerido.
- `InMemory` no valida RLS ni FKs: la capa SQL debe verificarse contra una base real con
  el login `agroform_app`.
- Se mantiene el modelo actual de catálogos (`Catalogo`/`Cultivo` global o propio +
  tablas de visibilidad/orden) por ser funcionalmente equivalente; una migración a
  `CatalogoLicencia`/`CultivoLicencia` queda como optimización futura, no bloqueante.

## Alternativas descartadas

- **Seguir con filtros manuales en `ServiceBase`:** ya falló; el filtro es fácil de
  esquivar y no cubre consultas crudas.
- **Un `DbContext` por licencia con cadena de conexión distinta:** descartado por costo
  operativo; RLS cubre el mismo objetivo sin multiplicar bases.
- **Filtrar solo en la capa de aplicación:** insuficiente ante SQL crudo o inyección.
- **SuperAdmin sin licencia (`IdLicencia == null`):** complica todos los filtros y
  permite escrituras ambiguas; se prefiere la licencia simulada.

## Referencias

- `AgroForm.Model/Tenancy/TenancyContracts.cs`
- `AgroForm.Model/Tenancy/TenantScope.cs`
- `AgroForm.Data/DBContext/AppDbContext.cs`
- `AgroForm.Data/Security/TenantSessionContextInterceptor.cs`
- `AgroForm.Business/Services/ServiceBase.cs`
- `Script SQL/rls_multitenancy.sql`
- `AgroForm.Tests/Security/TenantIsolationTests.cs`
- `AgroForm.Tests/Security/TenancyArchitectureTests.cs`
- `AgroForm.Tests/Security/SystemScopeArchitectureTests.cs`
- `AgroForm.Tests.Integration/RlsTests.cs`, `RlsGlobalesSensiblesIntegrationTests.cs`,
  `RlsTablasSensiblesIntegrationTests.cs`, `TenantPolicyCoverageIntegrationTests.cs`,
  `TenantGuardIntegrationTests.cs`, `ActividadSpTests.cs`,
  `SesionValidacionIntegrationTests.cs`, `SesionInvalidacionIntegrationTests.cs`,
  `TenantScopeRestoreTests.cs`
- `AgroForm.Web/Utilities/SqlTenantIsolationGuard.cs`
- `AgroForm.Business/Services/SesionInvalidacionService.cs`
- `plans/plan-multitenancy-2026-12.md`
- `plans/plan-endurecimiento-multitenancy-2026-12-25.md`
