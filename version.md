# Versión 1.0.0-multitenancy (candidata)

- **Fecha:** 11 de diciembre de 2026
- **Estado:** candidata; **no desplegable** hasta completar UAT y rotar/purgar las credenciales históricas y el key ring
- **Plataforma:** ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server
- **Base de partida:** 340 tests unitarios; esta versión cierra con **609 tests unitarios verdes** y **18 de integración**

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
  las llamadas AJAX. La consola de Administración (`Layout = null`) tiene su propio
  `@Html.AntiForgeryToken()` y `$.ajaxPrefilter` con el mismo header.
- RLS en SQL Server (`Script SQL/rls_multitenancy.sql`) con login dedicado `agroform_app`,
  `SESSION_CONTEXT` por conexión (`TenantSessionContextInterceptor`), `FILTER` en lectura,
  `BLOCK` en `INSERT`/`UPDATE` y `BEFORE DELETE`; las claves se validan antes de cada
  `CREATE LOGIN`.
- XSS almacenado: `escapeHtml` global en `site.js`, sinks de DataTables/templates y view
  components del Home (`CamposActividades`, `ActividadReciente`, `TablaGastos`) corregidos,
  scripts locales con `asp-append-version` y tests estáticos de regresión.
- Revocación de sesión: `OnValidatePrincipal` revalida usuario, rol, licencia y prueba
  contra la base (caché de 1 minuto); un usuario/rol/licencia dado de baja pierde la cookie.
- Claims fail-closed: licencia/campaña son `int?` y un rol ausente o inválido ya no se
  interpreta como Administrador. `UpdateClaimAsync` es un helper interno `[NonAction]`,
  no una acción HTTP.
- Autorización de escrituras: `ValidarAutorizacion` en todas las escrituras administrativas,
  el CRUD genérico de `BaseController` falla cerrado y hay matriz rol/endpoint; los permisos
  denegados responden 403 (o 401/403 JSON en AJAX), no 500.
- Mass assignment: el servidor descarta `IdLicencia`, identidad y auditoría del DTO en el
  CRUD genérico y en `Usuario.Create`, `RegistroClima.Create` y `Campania.Update`; Mapster
  y `AppDbContext` asignan/sobrescriben auditoría en requests normales.
- Edición de labores: carga la fila real, valida licencia y copia solo campos editables;
  preserva auditoría, licencia y campaña, y devuelve 404/400 si no actualizó.
- Referencias de labores: se valida que lote, campaña, ciclo, cultivo y catálogos existan
  dentro de la licencia; `sp_labores.sql` filtra los JOIN por licencia. El SuperAdmin
  simulado completa `IdLicencia` en altas y el dashboard de Operador ya no depende de
  endpoints solo-Administrador.
- Los errores de PDF y de consultas de labores devuelven un mensaje genérico; el detalle
  queda en el log.
- Lockout por cuenta en `IMemoryCache` (3 intentos/15 minutos), rate limit por cuenta y
  `ForwardedHeaders` para proxies conocidos. Para varias instancias hace falta caché distribuida.
- Reportes con paginación acotada y validación de coordenadas de tiles; `HandleException`
  redacta contraseñas/secretos y el entorno por defecto es `Production`.
- Endurecimiento de usuarios: `UsuarioVM` ya no expone hash/salt, el alta exige
  contraseña, crear/asignar `SuperAdmin` requiere permiso, email único global y
  `UpdateUserProfile` valida pertenencia (IDOR).
- CRUD genérico restringido por rol: usuarios/licencias/administración, configuración,
  catálogos, cultivos, estados fenológicos, monedas y tipos de actividad.
- `EstadoFenologico` pasó a entidad opcional: los estados de un cultivo propio ya no son
  globales ni visibles para otras licencias.
- Los mensajes de error ya no exponen `ex.Message` / SQL / stack traces al cliente.
- Endpoints satelitales: API key para Activepieces, `idLicencia` obligatoria en `pendientes`,
  validación de pertenencia de lote/campo, rate limit por lote y 404 previo al rate limit.
- `Automation:ApiKey` se retiró de `appsettings.json`: debe configurarse por entorno.
- Se actualizaron `System.Security.Cryptography.Pkcs` (10.0.15) y
  `BouncyCastle.Cryptography` (2.7.0). Se fijó `Microsoft.Bcl.Cryptography` 10.0.16 para
  corregir GHSA-jhxf-6qff-p2jg (CVE-2026-128145), transitivo de
  `Microsoft.Data.SqlClient 8.0.0` en `AgroForm.Tests.Integration`;
  `dotnet list package --vulnerable` ya no reporta paquetes vulnerables.

### Esquema SQL

- `Script SQL/base_datos.sql`: `LotesGeometria.IdLicencia` + FK, índice único global de
  `Usuarios(Email)` y `EstadosFenologicos.IdLicencia` (los estados de cultivos propios
  dejan de ser globales).
- `Script SQL/rls_multitenancy.sql`: login `agroform_app`, grants, backfill satelital y
  de estados fenológicos, política sobre las tablas de negocio. Exige claves válidas
  (aborta con el placeholder o claves débiles), crea los logins con `CHECK_POLICY=ON`,
  verifica que la app no sea owner/sysadmin y agrega `BEFORE DELETE` en las 26 tablas de tenant.
- `Script SQL/insert.sql`: solo semilla de catálogos; ya no crea usuarios ni credenciales.
  El primer SuperAdmin se crea con el procedimiento del runbook (§6.3).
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
5. Ejecutar `Script SQL/insert.sql` para la semilla de catálogos (no crea usuarios).
6. Ejecutar `Script SQL/rls_multitenancy.sql` con una cuenta administradora y claves válidas.
7. Configurar `ConnectionStrings:SQL` con el login `agroform_app` y
   `ConnectionStrings:SQLSystem` con `agroform_system`:
   - Development: `dotnet user-secrets set "ConnectionStrings:SQL" "<cadena>" --project AgroForm.Web`
     y lo mismo para `ConnectionStrings:SQLSystem`.
   - Producción: variables de entorno `ConnectionStrings__SQL` y `ConnectionStrings__SQLSystem`.
8. Crear el primer SuperAdmin con el procedimiento seguro de
   `docs/produccion/runbook-despliegue.md` §6.3; no uses credenciales versionadas.
9. Definir `Automation:ApiKey` como secreto del entorno y las credenciales de Copernicus
   (`Copernicus__ClientId`, `Copernicus__ClientSecret`).
10. Configurar `DataProtection:KeysPath` fuera del repositorio si no se usa `keys/` local.
11. Publicar `AgroForm.Web` en .NET 10.

## Estado de pruebas

- `dotnet build AgroForm.sln --nologo`: 0 errores; warnings preexistentes de nullable y
  analyzers. `dotnet list package --vulnerable` sin hallazgos.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo`: **609/609 correctas**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo`:
  **18/18 correctas**.
- E2E Playwright (`AgroForm.Tests.E2E`): **1 escenario ejecutado / 4 omitidos** por falta
  de credenciales de prueba; `tsc --noEmit` y `playwright test --list` OK.
- Cobertura aproximada: ~51% líneas (última medición antes de los tests de seguridad;
  no se regeneró el reporte final).
- Tests JS/e2e: suite Playwright creada, pero solo 1 escenario corre sin credenciales; los
  flujos autenticados quedan pendientes de datos de prueba. No hay CI e2e completo.
- Tests de integración SQL/RLS: 18/18, ejecutados contra SQL Server 2022/LocalDB.

## Riesgos conocidos y deuda

- **Credenciales que estuvieron versionadas:** los `appsettings` fueron saneados y el key
  ring de `AgroForm.Web/keys/` se retiró, pero hay que **rotar** las credenciales que
  estuvieron en el historial y purgarlo. `appsettings` ya no contiene secretos. Es la única
  tarea P0 que sigue abierta y requiere acción manual del owner.
- **RLS verificada:** hay tests contra SQL Server 2022/LocalDB para `SELECT`, `INSERT`,
  `UPDATE`, `DELETE`, `Usuarios`, catálogos opcionales, ownership del login y pool de
  conexiones. Falta validar en CI con contenedor y la estrategia definitiva de
  `SESSION_CONTEXT`.
- RLS bloquea `DELETE` cross-tenant con `BEFORE DELETE` además del FILTER; el write guard de
  la aplicación sigue siendo la primera barrera.
- `Usuarios` ya tiene RLS estricta y el login abre un scope de sistema; el resto de las
  consultas solo ve su licencia.
- FKs compuestas `(Id, IdLicencia)` agregadas en `Script SQL/fks_compuestas.sql` y
  probadas contra SQL Server real. Faltan las relaciones con padres opcionales
  (`Cultivo`/`Catalogo`) y `CicloCultivos`; la aplicación valida pertenencia y el SP ya
  filtra los JOIN por licencia.
- Catálogos: se mantiene `Catalogo`/`Cultivo` con `IdLicencia` nullable (global/propio) +
  tablas de visibilidad/orden. Es funcionalmente equivalente a global + override para esta
  versión; no se migra a tablas separadas para evitar un cambio de esquema sin beneficio
  operativo inmediato.
- Persisten dos fuentes de verdad para licencia/campaña (claims, sesión y `ITenantScope`);
  `CampaniaController` usa `SetCampaniaActiva` para la campaña activa. El helper
  `UpdateClaimAsync` ya no es una acción HTTP (`protected` + `[NonAction]`); falta retirar
  el claim de campaña y `SetLoginProcess`.
- Lockout y revalidación de sesión usan `IMemoryCache`: en una sola instancia es suficiente;
  con varias instancias hace falta caché distribuida (P2).
- Backlog P1/P2 pendiente: CSP/SRI y versiones fijas de CDN, cifrado/ACL del key ring,
  API keys por licencia, gate de dependencias y gitleaks full-history en CI, CORS/AllowedHosts
  por entorno, grants RLS por tabla (hoy DML sobre `dbo`), MFA/reset de contraseña,
  auditoría administrativa y pentest.
- RLS, FKs e índices ya tienen tests de integración contra SQL Server; falta incorporarlos
  al pipeline y ampliar la matriz de entidades.
- Smoke e2e parcial: la suite Playwright existe; faltan credenciales/datos semilla para
  ejecutar login, CRUD, simulación y satélite en CI/staging.

## Referencias

- `AGENTS.md` — reglas operativas y de arquitectura.
- `docs/adr/0001-multitenancy-por-licencia.md` — decisión de aislamiento.
- `docs/seguridad/auditoria-2026-12.md` — auditoría, plan P0/P1/P2 y estado de cierre.
- `docs/seguridad/implementacion-2026-12.md` — reporte de implementación, evidencia y deuda.
- `plans/plan-multitenancy-2026-12.md` — plan y estado de ejecución.
- `plans/plan-cierre-produccion-2026-12.md` — plan de cierre para producción.
