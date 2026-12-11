---
name: AgroForm Code Review
description: Revisar cambios de AgroForm por bugs, fugas entre licencias, problemas de autorización/CSRF, mass assignment, errores de EF Core y tests faltantes, con foco en hallazgos accionables.
---

# AgroForm Code Review

## Cuándo usar

- Antes de cerrar un cambio que toca backend, tenancy, auth o SQL.
- Para revisar un diff o un PR.
- Para auditar una funcionalidad nueva de punta a punta.

## Preparación

```powershell
git status --short
git diff
git diff --stat
dotnet build AgroForm.sln --nologo
```

Leé `AGENTS.md` y, según el cambio, `agroform-tenancy-security`, `agroform-backend-flow`, `agroform-ajax-handler` o `agroform-sql-script`.

## Checklist

### Multi-tenancy (prioridad máxima)

- [ ] Toda entidad nueva declara una única categoría (`ITenantEntity`, `IOptionalTenantEntity`, `IGlobalEntity` o `ILicenciaVisibility`).
- [ ] Toda consulta de negocio parte de `GetQuery()`/`_repository.Query()`.
- [ ] No hay `IgnoreQueryFilters()` ni SQL crudo que saltee `IdLicencia`.
- [ ] El `BeginSystemScope` es explícito, acotado y solo para login/admin/jobs/satélite.
- [ ] No se aceptan `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el cliente.
- [ ] Las escrituras no cruzan licencias; los globales no se editan/borran desde una licencia.
- [ ] Un update no mueve `IdCampania`, `IdLicencia`, auditoría ni `[NonUpdatable]`.
- [ ] La tabla nueva está en `rls_multitenancy.sql` y hay tests de aislamiento.

### Autorización y web

- [ ] El controller tiene `[Authorize(AuthenticationSchemes = "AgroFormAuth")]`.
- [ ] Las acciones sensibles usan `ValidarAutorizacion(...)`.
- [ ] Las escrituras tienen `[ValidateAntiForgeryToken]`; el JS envía `X-CSRF-TOKEN` (no `RequestVerificationToken`).
- [ ] No hay IDOR: se valida pertenencia y un ID ajeno se comporta como inexistente.
- [ ] No se filtran `ex.Message`, SQL, stack traces, hashes/salts ni secretos.
- [ ] Los endpoints satelitales validan API key y pertenencia de lote/campo.

### Backend

- [ ] El service devuelve `OperationResult<T>` y no usa excepciones para errores esperables.
- [ ] El controller devuelve `GenericResponse<T>` y usa `HandleException`.
- [ ] Se usa Mapster, no mapeos manuales innecesarios ni AutoMapper.
- [ ] Las fechas de negocio usan `TimeHelper.GetArgentinaTime()`.
- [ ] Los decimales respetan la cultura `es-AR` (coma decimal).
- [ ] El DI se resuelve por convención (`*Service`/`I*Service`), sin tocar `Program.cs`.
- [ ] No se agregaron repositorios específicos ni abstracciones nuevas.

### EF Core / SQL

- [ ] El `DbSet` y la configuración de `AppDbContext` están completos.
- [ ] No hay migraciones EF; los cambios están en `Script SQL/`.
- [ ] `base_datos.sql` y `migracion_2026_12.sql` reflejan el cambio.
- [ ] FKs compuestas, índices y RLS están actualizados.
- [ ] No se ejecutó DDL sobre una base existente sin autorización.

### Tests

- [ ] Hay test del camino feliz y del error esperable.
- [ ] Hay al menos un caso de aislamiento por licencia.
- [ ] El test usa `ServiceTestBase`, `AddTestDataAsync`, `TestUserAuth` y `TimeHelper.GetArgentinaTime()`.
- [ ] Si toca SQL/RLS/FKs/SP, se corrió integración contra SQL Server.
- [ ] No se agregaron credenciales ni datos reales.

### Documentación

- [ ] Si cambia alcance/riesgos/despliegue, se actualizó `version.md`.
- [ ] Si cambia un flujo operativo, se actualizó `docs/produccion/` o el runbook correspondiente.
- [ ] Si se agregó una skill/agente, se actualizó `AGENTS.md` si hace falta.

## Formato del informe

Ordená por severidad (`Crítico`, `Alto`, `Medio`, `Bajo`). Cada hallazgo:

- Archivo y símbolo (sin números de línea si el archivo cambia seguido).
- Qué puede fallar y en qué escenario.
- Fix sugerido, concreto y mínimo.

No reportes estilo, formato ni preferencias personales. Si no encontrás problemas, decilo y aclará qué suites corriste.
