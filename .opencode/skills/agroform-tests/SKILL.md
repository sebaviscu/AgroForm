---
name: AgroForm Tests
description: Crear y ejecutar tests de AgroForm con xUnit, Moq, EF Core InMemory, integración SQL/RLS y smoke E2E Playwright, incluyendo los casos mínimos de multi-tenancy.
---

# AgroForm Tests

## Cuándo usar

- Agregar o modificar un service, controller o entidad.
- Reproducir un bug antes de corregirlo.
- Verificar aislamiento por licencia/campaña.
- Cambiar scripts SQL, RLS, FKs o índices.
- Cerrar una tarea y necesitás saber qué suite correr.

## Proyectos

| Proyecto | Qué prueba | Requisito |
| --- | --- | --- |
| `AgroForm.Tests` | Unitarios de services/controllers con EF InMemory + Moq | Ninguno |
| `AgroForm.Tests.Integration` | RLS, FKs, SP y scripts contra SQL Server real | SQL Server o LocalDB |
| `AgroForm.Tests.E2E` | Smoke Playwright contra la app corriendo | App + HTTPS + credenciales |

## Unitarios

- Los tests de services heredan `ServiceTestBase` (`AgroForm.Tests/Services/ServiceTestBase.cs`).
- Viven en `AgroForm.Tests/Services/<Entidad>ServiceTests.cs`.
- El service se obtiene con `GetService<T>()`.
- `ServiceTestBase` ya configura:
  - `AppDbContext` InMemory con nombre por clase de test.
  - `IUserContext`, `ITenantScopeAccessor`, `IUnitOfWork` y `IGenericRepository<>`.
  - `TenantAccessor.Default` con licencia 1, campaña 1, usuario 1, rol Administrador.
  - `DbContext` y `TestUserAuth` protegidos.

Patrón:

```csharp
public class CultivoServiceTests : ServiceTestBase
{
    private readonly ICultivoService _service;

    public CultivoServiceTests()
    {
        _service = GetService<ICultivoService>();
    }

    [Fact]
    public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
    {
        // Arrange
        await AddTestDataAsync(new Cultivo
        {
            Id = 1,
            Nombre = "Propio",
            IdLicencia = 1,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = TestUserAuth.UserName
        });
        await AddTestDataAsync(new Cultivo
        {
            Id = 2,
            Nombre = "Ajeno",
            IdLicencia = 2,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "otro"
        });

        // Act
        var result = await _service.GetAllAsync();

        // Assert
        Assert.True(result.Success);
        Assert.Single(result.Data);
        Assert.Equal(1, result.Data[0].IdLicencia);
    }
}
```

Reglas:

- Nombres descriptivos, patrón `Metodo_Escenario_Resultado` (`GetAllAsync_DebeRetornarSoloLicenciaActual`). Evitá `Test1`.
- Estructura AAA (`Arrange`, `Act`, `Assert`).
- Usá `result.Success`, no `IsSuccess`.
- Usá `AddTestDataAsync` para sembrar; ya abre un system scope y completa `IdLicencia` faltante con la licencia del test.
- Para datos de otra licencia, asigná `IdLicencia` explícito; el seed lo respeta.
- Para probar sin scope o con otra licencia, manipulá `TenantAccessor`/`BeginScope` explícitamente.
- Limpiá el change tracker si el test mezcla seeds y consultas (`DbContext.ChangeTracker.Clear()`), como hacen los tests existentes.
- No dependas de `DateTime.Now`: usá `TimeHelper.GetArgentinaTime()`.
- InMemory no aplica FKs, índices, RLS ni SQL real.

Casos mínimos para un service multi-tenant:

1. Aislamiento: licencia A no ve filas de B.
2. Filtro de campaña (`GetAllByCamapniaAsync` / `IdCampania`).
3. `GetById` inexistente o de otra licencia → `NOT_FOUND`.
4. Validación de negocio fallida → `Success == false`.
5. Alta: se completa `IdLicencia`/`IdCampania`/auditoría.
6. Update: no se mueve `IdLicencia`, `IdCampania` ni auditoría; no se actualiza un global.
7. Delete: no se borra una fila de otra licencia ni un global.

## Integración SQL/RLS

- Viven en `AgroForm.Tests.Integration/`.
- `SqlServerFixture` crea una base descartable, aplica `base_datos.sql`, `migracion_2026_12.sql`, `rls_multitenancy.sql`, `fks_compuestas.sql`, `IX_indices.sql` y `sp_labores.sql`, y la borra al terminar.
- Por defecto usa `(localdb)\MSSQLLocalDB`; para otro servidor:
  ```powershell
  $env:AGROFORM_SQL_ADMIN_CONNECTION = "Server=<host>;Database=master;Integrated Security=True;TrustServerCertificate=True;Encrypt=False"
  dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
  ```
- Las clases usan `[Collection("SqlServer")]` y reciben `SqlServerFixture` por constructor.
- No apuntes `AGROFORM_SQL_ADMIN_CONNECTION` a producción: el fixture crea y dropea bases.
- Usalo para: RLS (`SELECT`/`INSERT`/`UPDATE`), FKs compuestas, SP de labores, índices y comportamiento que InMemory no puede validar.

## E2E Playwright

- Vive en `AgroForm.Tests.E2E/` (fuera de la solución).
- No levanta la app: ejecutá `dotnet run --project AgroForm.Web` y apuntá a `https://localhost:7001`.
- Variables: `AGROFORM_E2E_BASE_URL`, `AGROFORM_E2E_EMAIL`, `AGROFORM_E2E_PASSWORD`, `AGROFORM_E2E_SUPERADMIN_EMAIL`, `AGROFORM_E2E_SUPERADMIN_PASSWORD`.
- Sin credenciales, los escenarios autenticados se omiten; el smoke de login inválido corre igual.
- El test de credenciales inválidas genera intentos fallidos: no lo corras contra producción.
- `npx playwright install chromium` una vez; `npm run typecheck` y `npm run test:list` son los chequeos estáticos de CI.
- La suite es smoke y comparte sesión (un worker). Si agregás un escenario, necesita datos/credenciales y debe poder omitirse cuando falten.

## Comandos

```powershell
# Unitarios completos
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo

# Una clase
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CampoServiceTests"

# Un test
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~GetAllAsync_DebeRetornarSoloLicenciaActual"

# Integración SQL/RLS
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo

# E2E (con la app corriendo)
cd AgroForm.Tests.E2E
npm test
```

## Checklist de salida

- [ ] Hay test para el camino feliz y para el error esperable.
- [ ] Hay al menos un caso de aislamiento por licencia.
- [ ] Los datos usan `TimeHelper.GetArgentinaTime()` y `TestUserAuth`.
- [ ] El test pasa con `--filter` antes de correr la suite completa.
- [ ] Si el cambio toca RLS/FKs/SP, corriste integración contra SQL Server.
- [ ] No se agregaron credenciales ni datos reales a los tests.
