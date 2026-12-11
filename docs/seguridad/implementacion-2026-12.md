# Implementación del plan de seguridad — AgroForm (diciembre 2026)

Este documento resume qué se implementó del plan de `docs/seguridad/auditoria-2026-12.md`, cómo se verificó y qué queda pendiente por decisión operativa. No reemplaza al runbook de despliegue ni a la ficha de versión.

- **Estado:** cambios implementados y verificados en el árbol de trabajo, **sin commitear**.
- **Alcance:** seguridad de la superficie web, sesión/claims, autorización, mass assignment, auditoría, RLS/SQL y endurecimiento operativo.
- **Proyecto:** ASP.NET Core MVC + Razor, .NET 10, EF Core 10, SQL Server.
- **Fecha de cierre:** 11 de diciembre de 2026.

## 1. Resumen ejecutivo

Los P0 de código quedaron cerrados:

1. XSS almacenado en JavaScript y en los view components del Home.
2. Revocación de sesión y claims fail-closed.
3. Autorización de escrituras administrativas y CRUD genérico fail-closed.
4. Mass assignment de licencia/auditoría/campaña.
5. RLS con claves obligatorias y bloqueo de `DELETE` cross-tenant.
6. Redacción de secretos en logs y entorno por defecto seguro.

La única tarea P0 que sigue abierta es **operativa y manual**: rotar las credenciales históricas y el key ring de DataProtection, y purgar el historial de Git. No se ejecutó porque requiere credenciales reales y una reescritura destructiva del historial, que deben autorizarse explícitamente.

El backlog P1/P2 restante está documentado en la sección 6.

## 2. Cambios implementados

### 2.1. XSS almacenado

- `site.js`: helper global `escapeHtml`, `colorHexSeguro` e `iconoPhSeguro`; los `title`/mensajes de SweetAlert y toastr se escapan.
- Vistas JS: DataTables, templates y botones con `data-nombre` corregidos en campañas, campos, ciclos, gastos, configuración, reportes, licencias, categorías, usuarios y actividad rápida.
- View components del Home:
  - `CamposActividades/Default.cshtml`
  - `ActividadReciente/Default.cshtml`
  - `TablaGastos/Default.cshtml`
  - Se reemplazaron `.html()`/template strings por nodos jQuery con `.text()`; los popovers usan texto plano y ya no `data-bs-html="true"` con datos de servidor; icono/color se sanean.
- Todos los scripts locales de vistas usan `asp-append-version="true"` para que un despliegue no deje JS viejo cacheado.
- Tests: `AgroForm.Tests/Security/XssSourceTests.cs` (helper, scripts de vista, componentes, versionado y sinks de reportes).

### 2.2. Sesión y claims

- `Program.cs`: `OnValidatePrincipal` revalida contra la base, con caché de 1 minuto, que el usuario siga activo, que el rol no haya cambiado y que la licencia/prueba siga vigente. Si falla, rechaza el principal y cierra la cookie.
- `UtilidadService.ValidarSesionAsync` abre un `BeginSystemScope` acotado para la revalidación.
- `UserContext` y `UtilidadService` usan `int?` para licencia/campaña y `Roles?` para el rol; la ausencia de claim ya no se convierte en `0` ni en Administrador.
- Lockout por cuenta en `IMemoryCache` (3 intentos/15 minutos), rate limit por cuenta y `ForwardedHeaders` con proxies conocidos.
- `BaseController.UpdateClaimAsync` es `[NonAction] protected`: ya no es una acción HTTP que permita reemitir la cookie con otro `NameIdentifier`.
- Tests: `SessionAndClaimsSecurityTests`, `AccessControllerLoginTests`.

### 2.3. Autorización de escrituras

- `ValidarAutorizacion` en todas las escrituras administrativas de `Gasto`, `CicloCultivo`, `RegistroClima`, `Actividad`, `Configuracion`, `Moneda`, `Satelite`, `Campo`, `Lote`, usuarios, licencias, catálogos, cultivos, estados fenológicos y tipos de actividad.
- El CRUD genérico de `BaseController` (`Create`/`Update`/`Delete`) falla cerrado con Administrador; un controller nuevo no queda abierto por herencia.
- `SimulacionController` conserva su validación de SuperAdmin y su helper privado.
- Permisos denegados: 403 en producción y 401/403 JSON para AJAX; `HandleException` también mapea `AccessViolationException`.
- Tests: `WriteAuthorizationMatrixTests`, `ControllerAuthorizationTests`, tests de controllers por entidad.

### 2.4. Mass assignment y auditoría

- `EntityBaseWithLicenciaVM.IdLicencia` es `int?`.
- `MapsterConfig` ignora auditoría al mapear DTO → entidad.
- `BaseController.MapEntradaSegura` descarta identidad, licencia y auditoría del payload; se usa en el CRUD genérico y en `Usuario.Create`, `RegistroClima.Create` y `Campania.Update`.
- `AppDbContext.AplicarAuditoria` sobrescribe auditoría en requests normales y preserva valores explícitos solo en system scope.
- `AppDbContext` mantiene el write guard en todas las sobrecargas de `SaveChanges*`.
- Tests: `MassAssignmentAndAuditTests`, `ControllerMassAssignmentTests`.

### 2.5. Edición de labores

- `ActividadService.UpdateActividadAsync` carga la fila real, valida que pertenezca a la licencia y copia solo propiedades editables.
- No pisa `RegistrationDate/User`, `IdLicencia` ni `IdCampania`; tampoco permite cambiar el tipo de actividad desde el payload.
- `ActividadController.EditarLabor` devuelve 404 si la labor no existe, 400 si la validación falla y ya no devuelve éxito cuando el service no actualizó.
- Tests: `ActividadServiceTests` (existencia, lote ajeno, campaña/auditoría preservadas, id inexistente).

### 2.6. RLS y scripts SQL

- `Script SQL/rls_multitenancy.sql`:
  - exige claves válidas (12+ caracteres, distintas, sin placeholders);
  - repite la validación en el mismo batch antes de cada `CREATE LOGIN`;
  - crea logins con `CHECK_POLICY=ON, CHECK_EXPIRATION=OFF`;
  - verifica que `agroform_app` no sea owner ni `sysadmin`;
  - quita membresía de `db_owner`/`agroform_system_role` y aborta si persiste;
  - agrega `BEFORE DELETE` en las 26 tablas de tenant;
  - documenta que `TRUNCATE` no pasa por el predicado.
- `Script SQL/insert.sql`: solo semilla de catálogos; ya no inserta usuarios ni credenciales. El primer SuperAdmin se crea con el procedimiento del runbook (§6.3).
- Tests: `RlsTests` (16 casos), `TenancyArchitectureTests`, `ActividadSpTests`.

### 2.7. Endurecimiento operativo

- `ASPNETCORE_ENVIRONMENT`/`DOTNET_ENVIRONMENT` por defecto `Production`.
- `/health` único y `/404` implementado.
- `HandleException` redacta contraseñas, tokens, secretos y connection strings.
- Reportes: `pagina >= 1` y `1 <= tamanoPagina <= 200`.
- Satélite: validación de fecha y coordenadas `z/x/y`.
- `Microsoft.Bcl.Cryptography` fijado a 10.0.16 para corregir GHSA-jhxf-6qff-p2jg; `dotnet list package --vulnerable` sin hallazgos.

## 3. Matriz de estado

| Ítem | Estado | Evidencia principal |
|---|---|---|
| P0.1 secretos/key ring históricos | **Manual pendiente** | Requiere rotación real y purga de historial |
| P0.2 XSS almacenado | Cerrado | `XssSourceTests`, view components, `escapeHtml`, cache busting |
| P0.3 revocación de sesión | Cerrado | `OnValidatePrincipal`, `SessionAndClaimsSecurityTests` |
| P0.4 autorización de escrituras | Cerrado | `WriteAuthorizationMatrixTests`, `BaseController` fail-closed |
| P0.5 claims vacíos/rol inválido | Cerrado | `int?`, `GetRol`, `SessionAndClaimsSecurityTests` |
| P0.6 mass assignment/auditoría | Cerrado | `MassAssignmentAndAuditTests`, `ControllerMassAssignmentTests` |
| P0.7 RLS claves/ownership/DELETE | Cerrado | `rls_multitenancy.sql`, `RlsTests` |
| P0.8 contraseñas en logs | Cerrado | `HandleException` + test de redacción |
| P0.9 entorno por defecto | Cerrado | `Program.cs` default `Production`, `/health`, `/404` |
| XSS remanente Home/Index | Cerrado | `.text()`, popovers sin HTML, test de todas las vistas |
| Referencias cruzadas en labores | Cerrado en aplicación/SP | validación de ciclo/cultivo/catálogos, filtros en `sp_labores.sql` |
| SuperAdmin simulado | Cerrado | write guard completa `IdLicencia` en altas |
| Status de permisos denegados | Cerrado | 403/401 y rethrow de `AccessViolationException` |
| Fuga de `ex.Message` en PDF/labores | Cerrado | mensaje genérico + log |
| Fixture de integración | Cerrado | login de sistema único por corrida |
| CSRF de JS de vistas | Cerrado | header `X-CSRF-TOKEN` unificado |
| P1 lockout/rate limit/ForwardedHeaders | Cerrado (single-instance) | `AccessController`, `Program.cs` |
| P1 RLS DELETE | Cerrado | `BEFORE DELETE`, `RlsTests` |
| P1 paginación/tiles | Cerrado | `ReportService`, `SateliteService` |
| P1 CSP/SRI/CDN fijo | Pendiente | Backlog |
| P1 key ring cifrado/ACL | Pendiente | Backlog |
| P1 API keys por licencia | Pendiente | Backlog |
| P1 grants RLS por tabla | Pendiente | Hoy DML sobre `dbo`; ver §6.2 |
| P1 FKs compuestas de labores/padres opcionales | Pendiente | Validación en app + filtros SP ya aplicados |
| P1 gate de dependencias/gitleaks CI | Pendiente | Dependencia corregida; falta gate |
| P2 MFA/reset/auditoría/pentest | Pendiente | Backlog |

## 4. Verificación

Comandos ejecutados y resultado de cierre:

```powershell
dotnet build AgroForm.sln --nologo
# 0 errores; warnings preexistentes de nullable/analyzers

dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
# 609/609 correctas

dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
# 18/18 correctas (LocalDB/SQL Server descartable)

dotnet list AgroForm.sln package --include-transitive --vulnerable
# sin paquetes vulnerables

cd AgroForm.Tests.E2E
npm run typecheck
npm run test:list
# OK; 5 escenarios listados
```

La suite E2E autenticada no se ejecutó: requiere la app corriendo y credenciales `AGROFORM_E2E_*`.

## 5. Validación externa

Se hicieron dos revisiones independientes.

La primera encontró y se corrigieron:

- XSS remanente en `ActividadReciente` y view components del Home.
- `UpdateClaimAsync` expuesto como acción HTTP.
- Edición de labores que perdía auditoría/campaña y devolvía éxito sin actualizar.
- Validación de claves RLS solo en el primer batch.
- CSRF de la consola de Administración.
- Mass assignment en altas/ediciones que no usaban `MapEntradaSegura`.
- Respuestas 500 por permisos denegados.
- Dependencia transitiva vulnerable y contradicciones de documentación.

La segunda revisión encontró y se corrigieron:

- XSS en `Home/Index.cshtml` (`cargarCampos` y popovers); se agregó un test que escanea todas las vistas Razor.
- Referencias cruzadas de licencia en labores (`IdCicloCultivo`, cultivos y catálogos): validación en `ActividadService` y filtros de licencia en los JOIN de `sp_labores.sql`.
- Regresión de altas de SuperAdmin simulado: el write guard completa `IdLicencia` en altas cuando hay licencia simulada.
- Permisos denegados que aún devolvían 400/500/200: se re-lanza `AccessViolationException` antes de los `catch` genéricos.
- Fuga de `ex.Message` en `PdfService` y `ActividadService`; ahora se devuelve un mensaje genérico y se loguea el detalle.
- Fixture de integración que alteraba/borraba el login compartido `agroform_system`; ahora usa un login único por corrida.
- Dashboard de Operador: los GET de campos/gastos del Home ya no exigen Administrador.
- Headers CSRF locales con el nombre viejo; se unificó `X-CSRF-TOKEN`.
- Documentación desactualizada de CI, claims y runbook.

Quedaron como deuda explícita: grants RLS por esquema `dbo` (P1), FKs compuestas para `CicloCultivos`/padres opcionales y filtros del SP ya aplicados en código pero no todas las FK a nivel SQL.


## 6. Pendientes y deuda

### 6.1. Acción manual obligatoria (P0.1)

1. Rotar credenciales de SQL/Copernicus/Automation y cualquier secreto que haya estado versionado.
2. Regenerar el key ring de DataProtection y revocar cookies emitidas con el key ring viejo.
3. Purgar el historial con `git filter-repo`/BFG y forzar clones nuevos.
4. Ejecutar gitleaks full-history y guardar la evidencia.

No hacer esto bloquea cualquier despliegue real.

### 6.2. Backlog P1/P2

- CSP con nonces/hashes y SRI/versiones fijas de CDN.
- Cifrado/ACL explícita del key ring.
- API keys por licencia y cuotas satelitales.
- Gate de paquetes vulnerables y gitleaks full-history en CI.
- CORS/`AllowedHosts` por entorno.
- Grants RLS por tabla en lugar de DML sobre todo el esquema `dbo`.
- FK/UQ compuestas para `CicloCultivos` y padres opcionales (`Cultivo`/`Catalogo`) a nivel SQL; la aplicación ya valida pertenencia y el SP filtra por licencia.
- Caché distribuida para lockout/revalidación si hay más de una instancia.
- Reset explícito de `SESSION_CONTEXT` al disponer el system scope (hoy el pool se prueba).
- MFA, reset de contraseña, auditoría administrativa central y pentest.
- E2E autenticado de XSS/CSRF/IDOR/simulación.

### 6.3. Limitaciones conocidas

- La revocación de sesión puede demorar hasta 1 minuto por la caché de revalidación.
- El lockout y la caché de sesión son en memoria: para varias instancias hace falta caché distribuida.
- RLS cubre `DELETE` con `BEFORE DELETE`, pero `TRUNCATE` no pasa por predicados; el login de app no debe tener permisos crudos.
- `superadmin` puede operar cross-tenant por diseño; la consola usa system scope acotado.
- No se commitearon ni desplegaron cambios.

## 7. Archivos principales tocados

- **Web:** `Program.cs`, `BaseController.cs`, `AccessController.cs`, controllers de negocio, `UserContext.cs`, `MapsterConfig.cs`, `EntityBaseVM.cs`, vistas y JS de seguridad.
- **Business/Data/Model:** `UtilidadService.cs`, `ActividadService.cs`, `ReportService.cs`, `SateliteService.cs`, `AppDbContext.cs`, `GenericRepository.cs`, `EntityBase.cs`/DTOs.
- **SQL:** `Script SQL/rls_multitenancy.sql`, `Script SQL/insert.sql`.
- **Tests:** `AgroForm.Tests/Security/*`, `AgroForm.Tests/Services/*ControllerTests.cs`, `ActividadServiceTests`, `RlsTests`, `ActividadSpTests`.
- **Docs:** `docs/seguridad/auditoria-2026-12.md`, este documento, `version.md`, runbook, ADR y docs de producción.

## 8. Criterio de aceptación

- Build 0 errores.
- 609/609 unitarios y 18/18 integración verdes.
- E2E estático OK.
- `dotnet list package --vulnerable` sin hallazgos.
- P0 de código cerrados; P0.1 manual y backlog P1/P2 explicitados.
- Sin secretos reales nuevos en el árbol.
- Sin commits ni despliegues no autorizados.
