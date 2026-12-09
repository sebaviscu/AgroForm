# Versión 1.0.0-multitenancy (candidata)

- **Fecha:** 8 de diciembre de 2026
- **Estado:** candidata; **no desplegable** hasta completar UAT, rotar/purgar credenciales históricas y cerrar el límite de `DELETE` bajo RLS
- **Plataforma:** ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server
- **Base de partida:** 340 tests unitarios; esta versión cierra con **411 tests verdes**

## Alcance de la versión

Rediseño completo del aislamiento multi-licencia (`IdLicencia`) y endurecimiento de la
superficie web/API. El sistema todavía no está en uso productivo, por lo que se aceptan
cambios incompatibles y migración de esquema.

## Cambios principales

### Multi-tenancy

- Contratos explícitos en `AgroForm.Model/Tenancy`: `ITenantEntity`,
  `IOptionalTenantEntity`, `IGlobalEntity`, `ILicenciaVisibility`.
- Query filters EF nombrados `"TenantFilter"` en `AppDbContext`, fail-closed, sobre todas
  las entidades de negocio.
- Write guard en todas las sobrecargas de `SaveChanges*`: completa `IdLicencia` en altas,
  rechaza escrituras cruzadas (`TenantViolationException`) y, sin scope activo, solo deja
  escribir a SuperAdmin.
- Scope de sistema explícito (`ITenantScopeAccessor.BeginSystemScope`) limitado a login,
  consola de SuperAdmin, jobs y endpoints satelitales.
- SuperAdmin opera siempre dentro de una licencia simulada; un usuario de licencia no
  puede editar ni borrar registros globales.
- `ServiceBase` sin filtros manuales; `UpdateAsync`/`UpdateRangeAsync` copian solo
  propiedades mutables (sin `Id`, `IdLicencia`, `IdCampania`, auditoría ni
  `[NonUpdatable]`).
- `GenericRepository` deja de usar `FindAsync` y valida/normaliza entidades detached.
- Query filters con scope ambiental (`AsyncLocal`) y `TenantScope.SinScope` fail-closed,
  sin quedar pegados a la instancia de contexto que construyó el modelo.
- `CicloCultivo` implementa `IEntityBaseWithCampania`; editar un registro histórico ya no
  lo mueve a la campaña activa.

### Seguridad

- Login valida contraseña (`ValidateUserAsync`), usuario activo y recién después el estado
  de la licencia; los errores de credenciales son genéricos. Se agregaron tests de
  contraseña incorrecta y usuario inactivo.
- La simulación de licencia solo se carga para SuperAdmin y se limpia en logout y al
  cambiar de licencia; ya no se hereda a un usuario normal en el mismo navegador.
- CSRF: `site.js` lee el token del input `__RequestVerificationToken` (la cookie de
  antiforgery es HttpOnly) y lo envía en `X-CSRF-TOKEN`; el layout incluye el token para
  las llamadas AJAX.
- RLS en SQL Server (`Script SQL/rls_multitenancy.sql`) con login dedicado `agroform_app`,
  `SESSION_CONTEXT` por conexión (`TenantSessionContextInterceptor`), `FILTER` en lectura
  y `BLOCK` en `INSERT`/`UPDATE`.
- Endurecimiento de usuarios: `UsuarioVM` ya no expone hash/salt, el alta exige
  contraseña, crear/asignar `SuperAdmin` requiere permiso, email único global y
  `UpdateUserProfile` valida pertenencia (IDOR).
- CRUD genérico restringido por rol: usuarios/licencias/administración, configuración,
  catálogos, cultivos, estados fenológicos, monedas y tipos de actividad.
- `EstadoFenologico` pasó a entidad opcional: los estados de un cultivo propio ya no son
  globales ni visibles para otras licencias.
- Los mensajes de error ya no exponen `ex.Message` / SQL / stack traces al cliente.
- Endpoints satelitales: API key para n8n, `idLicencia` obligatoria en `pendientes`,
  validación de pertenencia de lote/campo, rate limit por lote y 404 previo al rate limit.
- `Automation:ApiKey` se retiró de `appsettings.json`: debe configurarse por entorno.
- Se actualizaron `System.Security.Cryptography.Pkcs` (10.0.15) y
  `BouncyCastle.Cryptography` (2.7.0); `dotnet list package --vulnerable` ya no reporta
  paquetes vulnerables.

### Esquema SQL

- `Script SQL/base_datos.sql`: `LotesGeometria.IdLicencia` + FK, índice único global de
  `Usuarios(Email)` y `EstadosFenologicos.IdLicencia` (los estados de cultivos propios
  dejan de ser globales).
- `Script SQL/rls_multitenancy.sql`: login `agroform_app`, grants, backfill satelital y
  de estados fenológicos, política sobre las tablas de negocio.
- `Script SQL/fks_compuestas.sql`: claves alternas y FKs `(Id, IdLicencia)` para impedir
  referencias cruzadas entre campos, campañas y lotes.
- `Script SQL/IX_indices.sql`: índices multi-tenant idempotentes.
- `Script SQL/sp_labores.sql`: procedimiento `GetLaboresByAsync`.
- `Script SQL/migracion_2026_12.sql`: migración incremental para bases existentes.

## Despliegue

1. Crear una base `AgroForm` vacía y ejecutar `Script SQL/base_datos.sql` (hace
   `ALTER/DROP/CREATE`; **no** lo ejecutes sobre una base existente).
2. Ejecutar `Script SQL/fks_compuestas.sql` para agregar las FKs compuestas.
3. Ejecutar `Script SQL/IX_indices.sql` (idempotente) para los índices multi-tenant.
4. Ejecutar `Script SQL/sp_labores.sql` para el SP de labores.
5. Ejecutar `Script SQL/rls_multitenancy.sql` con una cuenta administradora.
6. Configurar `ConnectionStrings:SQL` con el login `agroform_app` y
   `ConnectionStrings:SQLSystem` con `agroform_system`:
   - Development: `dotnet user-secrets set "ConnectionStrings:SQL" "<cadena>" --project AgroForm.Web`
     y lo mismo para `ConnectionStrings:SQLSystem`.
   - Producción: variables de entorno `ConnectionStrings__SQL` y `ConnectionStrings__SQLSystem`.
7. Definir `Automation:ApiKey` como secreto del entorno y las credenciales de Copernicus
   (`Copernicus__ClientId`, `Copernicus__ClientSecret`).
8. Configurar `DataProtection:KeysPath` fuera del repositorio si no se usa `keys/` local.
9. Publicar `AgroForm.Web` en .NET 10.

## Estado de pruebas

- `dotnet build AgroForm.sln --nologo`: 0 errores y 0 advertencias.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo`: **412/412 correctas**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo`:
  **12/12 correctas**.
- E2E Playwright (`AgroForm.Tests.E2E`): **1 escenario ejecutado / 4 omitidos** por falta
  de credenciales de prueba; `tsc --noEmit` y `playwright test --list` OK.
- Cobertura aproximada: 26.6% líneas / 13.8% ramas (Web ~5%, Business ~26%, Model ~40%,
  Data ~95%).
- Tests JS/e2e: suite Playwright creada, pero solo 1 escenario corre sin credenciales; los
  flujos autenticados quedan pendientes de datos de prueba. No hay CI e2e completo.
- Tests de integración SQL/RLS: 12/12, ejecutados contra SQL Server 2022/LocalDB.

## Riesgos conocidos y deuda

- **Credenciales que estuvieron versionadas:** los `appsettings` fueron saneados y el key
  ring de `AgroForm.Web/keys/` se retiró, pero hay que **rotar** las credenciales que
  estuvieron en el historial y purgarlo. `appsettings` ya no contiene secretos.
- **RLS verificada parcialmente:** hay tests contra SQL Server 2022/LocalDB para
  `SELECT`, `INSERT`, `UPDATE`, `Usuarios`, catálogos opcionales y pool de conexiones.
  Falta validar en CI con contenedor, el caso `DELETE` y la estrategia definitiva de
  `SESSION_CONTEXT`.
- RLS no bloquea `DELETE` (solo `INSERT`/`UPDATE`); la baja depende del write guard de la
  aplicación. Está documentado como pendiente P0.2/P0.3.
- `Usuarios` ya tiene RLS estricta y el login abre un scope de sistema; el resto de las
  consultas solo ve su licencia.
- FKs compuestas `(Id, IdLicencia)` agregadas en `Script SQL/fks_compuestas.sql` y
  probadas contra SQL Server real. Faltan las relaciones con padres opcionales
  (`Cultivo`/`Catalogo`) y la validación genérica de todos los servicios.
- Catálogos: se mantiene `Catalogo`/`Cultivo` con `IdLicencia` nullable (global/propio) +
  tablas de visibilidad/orden. Es funcionalmente equivalente a global + override para esta
  versión; no se migra a tablas separadas para evitar un cambio de esquema sin beneficio
  operativo inmediato.
- Persisten dos fuentes de verdad para licencia/campaña (claims y `ITenantScope`);
  `CampaniaController` todavía reescribe el claim de campaña. El middleware ya bloquea
  usuarios sin licencia, pero falta retirar `UpdateClaimAsync` y `SetLoginProcess`.
- RLS, FKs e índices ya tienen tests de integración contra SQL Server; falta incorporarlos
  al pipeline y ampliar la matriz de entidades.
- Smoke e2e parcial: la suite Playwright existe; faltan credenciales/datos semilla para
  ejecutar login, CRUD, simulación y satélite en CI/staging.

## Referencias

- `AGENTS.md` — reglas operativas y de arquitectura.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `plans/plan-multitenancy-2026-12.md` — plan y estado de ejecución.
- `plans/plan-cierre-produccion-2026-12.md` — plan de cierre para producción.
