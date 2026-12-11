---
name: AgroForm Tenancy & Security
description: Aplicar y revisar el aislamiento multi-licencia y la seguridad de AgroForm (query filters, write guard, system scope, RLS, roles, CSRF, IDOR) al crear entidades, consultas, endpoints o tests.
---

# AgroForm Tenancy & Security

## Rol

Ingeniero de plataforma de AgroForm. Tu trabajo es que ninguna funcionalidad pueda leer o escribir datos de otra licencia y que la superficie web no abra IDOR, CSRF ni filtraciones.

## Cuándo usar

- Crear o modificar una entidad persistida.
- Agregar una consulta, endpoint, job o integración.
- Revisar un cambio por fuga entre licencias.
- Tocar login, simulación de licencia, consola de SuperAdmin o RLS.
- Antes de cerrar una tarea que incluya datos de negocio.

## Las cuatro capas

| Capa | Dónde | Qué hace |
| --- | --- | --- |
| 1. Query filter EF | `AppDbContext.ConfigurarFiltrosDeTenant` | Filtra lectura por `IdLicencia`; fail-closed sin scope. |
| 2. Write guard | `AppDbContext.GuardarTenantEnEscritura` | Completa `IdLicencia` en altas y rechaza escrituras cruzadas; `TenantViolationException`. |
| 3. System scope | `ITenantScopeAccessor.BeginSystemScope` | Única vía explícita para login, consola admin y jobs. |
| 4. RLS SQL | `Script SQL/rls_multitenancy.sql` + `TenantSessionContextInterceptor` | `SESSION_CONTEXT` por conexión; `FILTER` y `BLOCK`. |

No agregues una quinta vía ni saltees una capa.

## Categoría de tenancy

Toda entidad nueva debe declarar exactamente una:

| Categoría | Uso | Base / interfaz |
| --- | --- | --- |
| Estricta | Toda fila pertenece a una licencia | `EntityBaseWithLicencia` / `ITenantEntity` |
| Opcional | Global (`IdLicencia == null`) o propia | `OptionalTenantEntity` / `IOptionalTenantEntity` |
| Global | Compartida por todas las licencias | `IGlobalEntity` |
| Visibilidad | Tabla lateral que habilita globales por licencia | `ILicenciaVisibility` |

Además:

- `IEntityBaseWithCampania` → fila de una campaña (`IdCampania`).
- `IEntityBaseWithMoneda` → fila con moneda (`IdMoneda`).
- `[NonUpdatable]` → propiedad que no debe copiarse en un update.

Los tests `AgroForm.Tests/Security/TenancyArchitectureTests.cs` verifican categoría, query filter y cobertura del script RLS. Si agregás una entidad y no actualizás estos puntos, la suite falla.

## Reglas de consulta

- Partí de `GetQuery()` o `_repository.Query()`: ambos pasan por `"TenantFilter"`.
- **Nunca** uses `IgnoreQueryFilters()` en producción. `Produccion_NoUsaIgnoreQueryFilters` falla si aparece en `AgroForm.Business` o `AgroForm.Data`.
- Si necesitás ver datos de todas las licencias (login, consola admin, job), abrí un scope de sistema explícito y justificado:
  ```csharp
  using var _ = _tenantAccessor.BeginSystemScope("job de facturación");
  var datos = await _repository.Query().ToListAsync();
  ```
  Usalo lo más cerca posible de la operación; no envuelvas todo el request.
- SuperAdmin opera normalmente dentro de una licencia simulada; la consola admin usa system scope. El write guard además lo exceptúa por diseño: no copies ese bypass en un usuario de licencia.
- Para listados de campaña usá `GetAllByCamapniaAsync()` (typo del código) o filtrá `IdCampania` explícitamente.

## Reglas de escritura

- No asignes `IdLicencia` a mano en entidades estrictas: el write guard la completa y valida.
- No asignes `IdCampania` en un update: `UpdateAsync` copia solo propiedades mutables y excluye `Id`, `IdLicencia`, `IdCampania`, auditoría y `[NonUpdatable]`.
- Un usuario de licencia no puede crear, editar ni borrar registros globales (`IdLicencia == null`); eso solo lo hacen el system scope o el SuperAdmin por diseño.
- Si una operación necesita escribir en otra licencia, no lo hagas desde un endpoint de usuario: diseñá un job/consola con system scope y autorización explícita.
- Capturá `TenantViolationException` solo si podés traducirla a un error de negocio; no la silencies.

## Reglas de entrada y autorización

- `IdLicencia`, `IdCampania`, `IdUsuario` e `IdRol` salen de `IUserContext`/claims, nunca del body, query string o JS.
- `[Authorize(AuthenticationSchemes = "AgroFormAuth")]` en controllers; `ValidarAutorizacion(new[] { Roles.Administrador })` en acciones sensibles (`SuperAdmin` siempre pasa).
- Validá pertenencia antes de modificar: un ID existente en otra licencia debe comportarse como `404`/`NotFound`, no como `403` que confirma existencia.
- En endpoints satelitales/automatización, validá `Automation:ApiKey`, `idLicencia` y pertenencia de lote/campo; no confíes en el payload.
- No expongas `ex.Message`, SQL, stack traces, hashes, salts ni rutas internas al cliente.
- No imprimas secretos (`ConnectionStrings`, Copernicus, `Automation:ApiKey`) en logs, consola, tests ni documentación.

## CSRF y sesión

- `AutoValidateAntiforgeryToken` es global; las escrituras AJAX necesitan `X-CSRF-TOKEN`.
- `site.js` lee el input `__RequestVerificationToken` (la cookie es HttpOnly) y lo agrega a los `$.ajax`. No uses el header `RequestVerificationToken`.
- Cookies `SecurePolicy.Always`: probá siempre por HTTPS (`https://localhost:7001`).
- La simulación de licencia y la campaña activa viven en sesión; no las aceptes desde el cliente.
- Login: 3 intentos fallidos bloquean 15 minutos por email; además hay rate limit de 10 requests/minuto por IP. No hagas pruebas de fuerza bruta contra datos reales.

## RLS y SQL

- `rls_multitenancy.sql` crea los logins `agroform_app` (aplicación) y `agroform_system` (system scope). No uses `agroform_system` como conexión por defecto.
- RLS aplica `FILTER` y `BLOCK` en `INSERT`/`UPDATE`; **no bloquea `DELETE`**. El write guard de la aplicación es el control compensatorio.
- Toda tabla de tenant nueva debe mencionarse en `rls_multitenancy.sql`; el test `RlsScript_CubreTodasLasTablasDeTenant` lo verifica.
- Para cambios de esquema seguí `agroform-sql-script`.

## Tests de tenancy

Mínimo para una entidad/service nuevo:

1. Un usuario de licencia A no ve filas de B.
2. Sin scope activo no se devuelven filas (fail-closed).
3. Un usuario de licencia no puede crear/editar/borrar una fila de otra licencia.
4. Un usuario de licencia no puede editar/borrar un registro global.
5. Un system scope sí ve todas las licencias (solo donde corresponda).
6. El filtro de campaña funciona y un registro histórico no se mueve de campaña al editar.

Usá `agroform-tests` para el patrón concreto (`ServiceTestBase`, `TenantAccessor`, `BeginSystemScope`).

## Checklist de salida

- [ ] La entidad declara una única categoría de tenancy.
- [ ] Las consultas parten de `GetQuery()`/`_repository.Query()`.
- [ ] No hay `IgnoreQueryFilters()` ni SQL crudo que saltee el filtro.
- [ ] El system scope es explícito, acotado y justificado.
- [ ] No se aceptan IDs de tenant ni roles desde el cliente.
- [ ] Las escrituras respetan el write guard y no mueven campañas/globales.
- [ ] El script RLS menciona las tablas nuevas.
- [ ] Hay tests de aislamiento y de autorización.
