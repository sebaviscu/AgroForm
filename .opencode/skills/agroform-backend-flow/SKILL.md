---
name: AgroForm Backend Flow
description: Implementar un endpoint CRUD o una funcionalidad backend en AgroForm siguiendo el flujo Controller → Service → Repository, con Mapster, GenericResponse, OperationResult y aislamiento por licencia/campaña.
---

# AgroForm Backend Flow

## Rol

Ingeniero backend de AgroForm. Trabajás sobre ASP.NET Core MVC + EF Core + SQL Server, respetando los patrones existentes.

## Cuándo usar

- Agregar o modificar un endpoint CRUD.
- Crear una entidad, interfaz de service, service y controller.
- Agregar una consulta de negocio nueva.
- Extender `BaseController<TEntity, TDto, TService>` o `ServiceBase<T>`.

## Cuándo NO usar

- Solo vista/JS → `agroform-razor-view` o `agroform-ajax-handler`.
- Solo un cambio de esquema o script SQL → `agroform-sql-script`.
- Bug sin causa identificada → `agroform-debugging` primero.
- Revisión de seguridad/tenancy → `agroform-code-review` o `agroform-tenancy-security`.

## Regla de oro

**Buscá una implementación similar y copiá su estructura.** En AgroForm, `Campo`, `Lote`, `Campania` y `Gasto` son buenos referentes. No inventes una arquitectura paralela.

## Mapa de archivos

| Capa | Ubicación |
| --- | --- |
| Entidad | `AgroForm.Model/<Entidad>.cs` |
| DTO/VM | `AgroForm.Web/Models/` o `AgroForm.Model/` |
| Interfaz de service | `AgroForm.Business/Contracts/I<Entidad>Service.cs` |
| Service | `AgroForm.Business/Services/<Entidad>Service.cs` |
| Controller | `AgroForm.Web/Controllers/<Entidad>Controller.cs` |
| Configuración EF | `AgroForm.Data/DBContext/AppDbContext.cs` |
| Mapeos especiales | `AgroForm.Web/Utilities/MapsterConfig.cs` |
| SQL | `Script SQL/` |
| Test | `AgroForm.Tests/Services/<Entidad>ServiceTests.cs` |

## Proceso

### Paso 1 — Entidad y contrato de tenancy

Elegí explícitamente una categoría; el test `TenancyArchitectureTests` falla si falta:

| Caso | Base / interfaz |
| --- | --- |
| Toda fila pertenece a una licencia | `EntityBaseWithLicencia` (`ITenantEntity`) |
| Global o propia de una licencia | `OptionalTenantEntity` (`IOptionalTenantEntity`) |
| Compartida por todas las licencias | `IGlobalEntity` |
| Tabla lateral de visibilidad de globales | `ILicenciaVisibility` |

Si pertenece a una campaña, implementá `IEntityBaseWithCampania`; si usa moneda, `IEntityBaseWithMoneda`.

```csharp
public class Cultivo : EntityBaseWithLicencia
{
    public string Nombre { get; set; } = string.Empty;
    public decimal? SuperficieHectareas { get; set; }
}
```

Marcá con `[NonUpdatable]` las propiedades que no deben cambiar en un update (además de `Id`, auditoría y tenant, que ya se excluyen).

### Paso 2 — Service

La interfaz extiende `IServiceBase<T>`:

```csharp
public interface ICultivoService : IServiceBase<Cultivo>
{
    Task<OperationResult<Cultivo?>> GetByNombreAsync(string nombre);
}
```

Heredá de `ServiceBase<T>` e implementá la interfaz. El constructor sigue el patrón existente:

```csharp
public class CultivoService : ServiceBase<Cultivo>, ICultivoService
{
    public CultivoService(
        IUnitOfWork unitOfWork,
        ILogger<ServiceBase<Cultivo>> logger,
        IUserContext userContext)
        : base(unitOfWork, logger, userContext)
    {
    }

    public async Task<OperationResult<Cultivo?>> GetByNombreAsync(string nombre)
    {
        try
        {
            var cultivo = await GetQuery()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Nombre == nombre);

            return cultivo == null
                ? OperationResult<Cultivo?>.Failure("No se encontró el cultivo", "NOT_FOUND")
                : OperationResult<Cultivo?>.SuccessResult(cultivo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al buscar cultivo por nombre {Nombre}", nombre);
            return OperationResult<Cultivo?>.Failure("Ocurrió un problema al buscar el cultivo", "DATABASE_ERROR");
        }
    }
}
```

Reglas del service:

- Toda consulta de negocio parte de `GetQuery()` o `_repository.Query()`: ambos pasan por el query filter `"TenantFilter"`. En services derivados preferí `GetQuery()`.
- No existe `GetQueryWithoutFilters()` en este repo. Para login/admin/jobs abrí `ITenantScopeAccessor.BeginSystemScope(...)` y usá la consulta normal.
- Nunca uses `IgnoreQueryFilters()`: el test `Produccion_NoUsaIgnoreQueryFilters` lo prohíbe.
- Filtrá por `IdCampania` cuando la entidad implemente `IEntityBaseWithCampania` y la consulta sea de campaña.
- Devolvé `OperationResult<T>`; no lances excepciones para errores esperables.
- Logueá con `_logger.LogError(ex, ...)` y devolvé un mensaje apto para el usuario.
- No asignes `IdLicencia` ni `IdCampania` a mano: el write guard y `ServiceBase` los completan. `UpdateAsync` copia solo propiedades mutables y nunca mueve un registro histórico a la campaña activa.
- Si necesitás lógica extra antes de guardar, overrideá `CreateAsync`/`UpdateAsync` y llamá a `base` después de validar.
- Para validaciones de negocio, overrideá `ValidateAsync` y devolvé `OperationResult.Failure(...)`.

El registro automático de DI toma toda clase cuyo nombre termine en `Service` y tenga una interfaz `I<Nombre>`. No hace falta tocar `Program.cs` si respetás esa convención (`AgroForm.Web/Utilities/ServiceExtensions.cs`).

### Paso 3 — Controller

Heredá de `BaseController<TEntity, TDto, TService>` cuando el CRUD genérico alcance. Agregá solo las acciones específicas.

```csharp
[Authorize(AuthenticationSchemes = "AgroFormAuth")]
public class CultivoController : BaseController<Cultivo, CultivoVM, ICultivoService>
{
    public CultivoController(ILogger<CultivoController> logger, ICultivoService service)
        : base(logger, service)
    {
    }

    public IActionResult Index() => View();

    [HttpGet]
    public async Task<IActionResult> GetByNombre(string nombre)
    {
        var result = await _service.GetByNombreAsync(nombre);
        if (!result.Success)
        {
            gResponse.Success = false;
            gResponse.Message = result.ErrorMessage;
            return NotFound(gResponse);
        }

        gResponse.Success = true;
        gResponse.Object = Map<Cultivo, CultivoVM>(result.Data!);
        gResponse.Message = "Cultivo encontrado";
        return Ok(gResponse);
    }
}
```

Reglas del controller:

- `[Authorize(AuthenticationSchemes = "AgroFormAuth")]` a nivel de clase (o heredado de `BaseController`).
- En acciones sensibles: `var user = ValidarAutorizacion(new[] { Roles.Administrador });`.
- Usá `Map<TSource, TDest>()` o `Adapt<T>()`; nunca AutoMapper.
- Devolvé `GenericResponse<T>` en `Ok`, `BadRequest`, `NotFound`.
- Envolvé el cuerpo en `try/catch` y usá `HandleException(ex, "mensaje", "NombreEndpoint")` para errores inesperados.
- Los endpoints genéricos `Create`, `Update`, `Delete` ya tienen `[ValidateAntiForgeryToken]`. Si agregás uno nuevo de escritura, agregalo también.
- La ruta base es `[Route("[controller]/[action]")]`; un `[HttpGet("{id}")]` queda como `/Cultivo/GetById/5`.
- No aceptes `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el body: salen de `IUserContext`/claims.

### Paso 4 — DTO/VM y Mapster

- El VM debe exponer solo lo que la vista necesita. No expongas hash/salt ni campos internos.
- Si el mapeo es directo, Mapster lo resuelve.
- Si hay conversiones (`DateOnly` → `DateTime`, enums → string, etc.), configurá en `MapsterConfig.Configure()`.

```csharp
TypeAdapterConfig<Cultivo, CultivoVM>.NewConfig()
    .Map(dest => dest.Nombre, src => src.Nombre);
```

### Paso 5 — EF Core y esquema

Si agregás una entidad o tabla:

- Agregá el `DbSet` en `AppDbContext`.
- Configurá tabla, claves, longitudes, precisión decimal, índices y relaciones en `OnModelCreating`.
- Índice por `IdLicencia`; compuesto `(IdLicencia, IdCampania)` en tablas de actividades.
- Para borrados, elegí `DeleteBehavior` conscientemente (`Cascade` vs `Restrict`).
- No agregues migraciones EF: el proyecto usa scripts SQL manuales. Seguí `agroform-sql-script` para `base_datos.sql`, FKs, índices, RLS y migración.

### Paso 6 — Verificación

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~CultivoServiceTests"
```

Si no hay test, creá uno con `agroform-tests` antes de dar la tarea por terminada.

## Checklist de salida

- [ ] La entidad declara una categoría de tenancy y la base correcta.
- [ ] La interfaz extiende `IServiceBase<T>`.
- [ ] El service usa `GetQuery()`/`_repository.Query()` y devuelve `OperationResult`.
- [ ] El controller usa `GenericResponse`, autorización y `HandleException`.
- [ ] No se aceptan IDs de tenant desde el cliente.
- [ ] Las fechas usan `TimeHelper.GetArgentinaTime()`.
- [ ] El mapeo usa Mapster.
- [ ] El build compila y los tests relevantes pasan.
