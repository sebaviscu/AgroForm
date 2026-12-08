# Versión 1.0.0-multitenancy (candidata)

- **Fecha:** 8 de diciembre de 2026
- **Estado:** candidata; **no desplegable** hasta verificar RLS contra SQL Server, cerrar el grafo de FKs y rotar credenciales históricas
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

## Despliegue

1. Ejecutar `Script SQL/base_datos.sql` **solo** sobre una base nueva (hace `DROP DATABASE`).
2. Ejecutar `Script SQL/rls_multitenancy.sql` con una cuenta administradora.
3. Configurar `ConnectionStrings:SQL` con el login `agroform_app`:
   - Development: `dotnet user-secrets set "ConnectionStrings:SQL" "<cadena>" --project AgroForm.Web`
   - Producción: variable de entorno `ConnectionStrings__SQL`.
4. Definir `Automation:ApiKey` como secreto del entorno y las credenciales de Copernicus
   (`Copernicus__ClientId`, `Copernicus__ClientSecret`).
5. Configurar `DataProtection:KeysPath` fuera del repositorio si no se usa `keys/` local.
6. Publicar `AgroForm.Web` en .NET 10.

## Estado de pruebas

- `dotnet build AgroForm.sln --nologo`: 0 errores y 0 advertencias.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo`: **411/411 correctas**.
- Cobertura aproximada: 26.6% líneas / 13.8% ramas (Web ~5%, Business ~26%, Model ~40%,
  Data ~95%).
- No hay tests JS/e2e, ni de integración contra SQL Server, ni `package.json`,
  Playwright/Cypress o CI.

## Riesgos conocidos y deuda

- **Credenciales que estuvieron versionadas:** los `appsettings` fueron saneados y el key
  ring de `AgroForm.Web/keys/` se retiró, pero hay que **rotar** las credenciales que
  estuvieron en el historial y purgarlo. `appsettings` ya no contiene secretos.
- **RLS no verificada:** la cadena de producción debe configurarse por entorno con el
  login `agroform_app` (sin ownership); falta una prueba de integración con SQL Server
  real. Con `dbo`/`db_owner` RLS no protege.
- RLS no bloquea `DELETE` (solo `INSERT`/`UPDATE`); la baja depende del write guard.
- `SESSION_CONTEXT` se publica con `@read_only = 0`; una inyección SQL con el login de app
  podría alterarlo. Requiere revisión de diseño.
- `Usuarios` ya tiene RLS estricta y el login abre un scope de sistema; el resto de las
  consultas solo ve su licencia.
- Faltan FKs compuestas y validación genérica del grafo de FKs. Hoy se validan
  actividades (lote/campaña), lotes (campo), registros de clima (campo) y ciclos de
  cultivo (lote/cultivo); quedan otros servicios con referencias por payload.
- Catálogos siguen como `IdLicencia` nullable en la misma tabla; el modelo
  global + override (`CatalogoLicencia`/`CultivoLicencia`) es follow-up.
- Persisten dos fuentes de verdad para licencia/campaña (claims y `ITenantScope`);
  `CampaniaController` todavía reescribe el claim de campaña y no existe `[RequireTenant]`.
- RLS, FKs e índices no se validan con EF InMemory: falta prueba contra SQL Server real
  con `agroform_app`.
- Sin smoke e2e: antes de producción conviene probar login, alta de campo/lote, cambio de
  licencia simulada y actualización satelital con API key.

## Referencias

- `AGENTS.md` — reglas operativas y de arquitectura.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `plans/plan-multitenancy-2026-12.md` — plan y estado de ejecución.
