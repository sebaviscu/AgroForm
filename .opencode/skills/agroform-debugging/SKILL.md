---
name: AgroForm Debugging
description: Diagnosticar bugs y fallos de tests en AgroForm usando logs, tests enfocados y las causas típicas de auth, tenancy, EF Core, SQL/RLS y E2E.
---

# AgroForm Debugging

## Cuándo usar

- Un endpoint devuelve 400/401/403/404/500 y no está claro por qué.
- Un test falla o pasa en InMemory pero falla contra SQL Server.
- Una lista aparece vacía o aparecen datos de otra licencia.
- El login no persiste, el E2E se omite o la app no arranca.

## Principio

No cambies filtros, autorización ni `IgnoreQueryFilters` para "hacer andar" algo. Primero reproducí, leé el error real y encontrá la capa que lo origina.

## Pasos

1. **Reproducí con el caso más chico.** Preferí un test existente o un `--filter` antes de levantar toda la app.
2. **Leé el error completo.** En tests, la salida de xUnit; en runtime, `AgroForm.Web/logs/logfile.txt` (Serilog, Warning+).
3. **Mirá el diff.** `git diff`, `git status`. No mezcles un bug con un cambio no relacionado.
4. **Identificá la capa:** middleware/auth, controller, service, EF query filter, write guard, SQL/RLS o JS.
5. **Agregá un test que falle primero** si el bug es de backend; después corregí.
6. **Verificá:** build + test enfocado + suite relevante.

## Diagnóstico por síntoma

| Síntoma | Causa probable | Qué revisar |
| --- | --- | --- |
| `400` en POST/PUT/DELETE | Antiforgery ausente/vencido o header incorrecto | Input `__RequestVerificationToken`, `site.js`, header `X-CSRF-TOKEN`; nunca `RequestVerificationToken`. |
| `401` o redirect a `/Access/Login` | Cookie no enviada, HTTP en vez de HTTPS, sesión perdida | Usá `https://localhost:7001`; cookie `SecurePolicy.Always`. |
| `403` con "No hay una licencia activa para operar." | Usuario autenticado sin `IdLicencia` | Middleware de `Program.cs`; SuperAdmin sin simulación solo puede ir a `/Administrador`, `/Licencia`, `/Access`, `/Simulacion`. |
| Lista vacía en un usuario válido | Sin scope de tenant o filtro de campaña sin campaña activa | `TenantAccessor.Current`, `IUserContext.IdCampaña`, `GetAllByCamapniaAsync`; el filtro es fail-closed. |
| Datos de otra licencia | Consulta que saltea el filtro o scope de sistema mal abierto | `IgnoreQueryFilters`, SQL crudo, `BeginSystemScope` demasiado amplio. |
| `TenantViolationException` | Escritura sin licencia activa, cross-license o sobre un global | Write guard en `AppDbContext`; usá system scope solo para seed/admin/jobs. |
| `500` sin detalle en el cliente | `HandleException` oculta el detalle a propósito | Buscá la excepción real en `logs/logfile.txt`; el mensaje HTTP es funcional. |
| Login no persiste | HTTP, cookies Secure, bloqueo o rate limit | HTTPS, 3 intentos fallidos = 15 min de bloqueo por email, 10 req/min por IP. |
| La app no arranca | Falta `ConnectionStrings:SQL` o `SQLSystem` | `Program.cs` falla al inicio; configurá user-secrets o variables de entorno. |
| Pasa en InMemory, falla en SQL | InMemory no valida FKs, índices, RLS ni SQL | Corré `AgroForm.Tests.Integration`; revisá `Script SQL/`. |
| E2E se omite | Faltan credenciales o la app no responde | `AGROFORM_E2E_*`, `dotnet run --project AgroForm.Web`, `https://localhost:7001`. |

## Comandos útiles

```powershell
# Test enfocado
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CampoServiceTests"

# Un test puntual
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~NombreDelTest"

# Integración SQL/RLS (crea una base descartable)
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo

# Logs de runtime
Get-Content AgroForm.Web/logs/logfile.txt -Tail 200

# Estado del árbol
git status --short
git diff
```

## Trampas frecuentes

- `DateTime.Now` en vez de `TimeHelper.GetArgentinaTime()`: los tests y la app quedan en husos distintos.
- Cambiar `IdCampania`/`IdLicencia` en un update: `UpdateAsync` los excluye a propósito.
- Usar `_repository.Query()` sin query filter: en este repo sí lo aplica, pero no agregues consultas que lo eviten.
- Abrir `BeginSystemScope` en un controller de usuario: solo login, consola admin, jobs y satélite.
- Confundir el header CSRF: el configurado es `X-CSRF-TOKEN`.
- Tomar el mensaje HTTP de `HandleException` como causa: el detalle está en el log.
- Ejecutar `base_datos.sql` sobre una base existente: hace `DROP DATABASE`.

## Al cerrar

Reportá:

1. Causa raíz.
2. Archivos tocados.
3. Test que reproduce y test que verifica.
4. Comandos ejecutados y resultado.
5. Si el bug era de datos/RLS y requiere una acción de DBA, decilo explícitamente.
