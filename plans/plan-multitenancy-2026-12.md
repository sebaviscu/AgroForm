# Plan de rediseño profundo — Aislamiento multi-licencia (IdLicencia)

> **Fecha:** diciembre 2026
> **Premisa:** el sistema no está en uso productivo → se puede rediseñar de raíz, sin capas de compatibilidad.
> **Objetivo:** que sea **imposible por construcción** leer o escribir datos de otra licencia, en vez de depender de que cada método se acuerde de filtrar.

---

## 1. Resumen ejecutivo

Hoy el filtro por `IdLicencia` es **opt-in y frágil**: vive en `ServiceBase` como un `if (typeof(...))` repetido en 7 métodos, y cualquier consulta que use el repositorio crudo lo esquiva. Encontré:

- **~50 puntos** que consultan el repositorio sin pasar por el filtro.
- **2 entidades** (`IndiceSatelital`, `LogConsultaSatelital`) con `IdLicencia` propio que **no heredan de `EntityBaseWithLicencia`** → el filtro de `ServiceBase` nunca les aplica, ni siquiera cuando se usa `GetQuery()`.
- **0 query filters de EF** en `AppDbContext`, aunque `GetQueryWithoutFilters()` llama `IgnoreQueryFilters()` (código que sugiere una red de seguridad que no existe).
- **3 métodos** de `ServiceBase` sin ninguna verificación (`DeleteRangeAsync`, `UpdateRangeAsync`, `ExistsAsync`).
- **Ninguna validación** de que las FKs (`IdLote`, `IdCampo`, `IdCampania`, `IdCultivo`, `IdCicloCultivo`, `IdUsuario`) apunten a entidades **del mismo tenant**.
- El "tenant activo" se resuelve desde **claims mutables reescritos en runtime** + **sesión** + **simulación**, con un flag `_isInLoginProcess` que **nunca se setea**.

El rediseño propuesto mueve la garantía a **cuatro capas independientes**:

| Capa | Mecanismo | Qué garantiza |
|---|---|---|
| **1. Modelo** | `IdLicencia` `NOT NULL` + **FKs compuestas `(IdX, IdLicencia)`** | La base rechaza referencias cruzadas |
| **2. EF Core** | **Global query filters** dinámicos (`"TenantFilter"`) | Toda lectura filtra, incluso `_context.Set<T>()` |
| **3. Escritura** | `SaveChanges` interceptor + `[NonUpdatable]` | No se puede inyectar ni cambiar `IdLicencia`/`IdCampania` |
| **4. Base de datos** | **Row-Level Security** con `SESSION_CONTEXT` | Ni un bug de app, ni SQL crudo, ni `IgnoreQueryFilters` filtran datos |

Y elimina la duplicación: `ServiceBase` deja de contener lógica de tenancy.

**Esfuerzo estimado:** 22-28 días de desarrollo (~6 semanas) + tests. Se puede hacer en 10 PRs incrementales, cada uno con la suite verde.

---

## 2. Diagnóstico: cómo funciona hoy

### 2.1 La cadena de resolución del tenant

```
Cookie "AgroFormAuth"
   └─ Claim "Licencia"  ─────────────┐
                                     ▼
                       UserContext.IdLicencia
                          ├─ lee sesión "SimulacionLicenciaId" (encriptado)
                          │     └─ gana si existe y el usuario es SuperAdmin
                          ├─ si _isInLoginProcess → null   ← nunca se activa
                          └─ si no → User.IdLicencia (del claim)
                                     │
                                     ▼
                    ServiceBase.GetQuery() / GetAllAsync() / GetByIdAsync()
                    comparan EF.Property<int>(e,"IdLicencia") == _userContext.IdLicencia
```

Problemas estructurales de esta cadena:

1. **El claim es mutable en runtime.** `SimulacionController` reescribe el claim `Licencia` y reemite la cookie (`UpdateClaimAsync`). Es decir: "simular" otra licencia no es una vista, es **cambiar la identidad de autorización** del usuario. Cualquier otro proceso que lea el claim (o el `UserContext` cacheado en `_user`) queda inconsistente.
2. **Doble fuente de verdad.** `UserContext.IdLicencia` prioriza la sesión, pero `ValidarAutorizacion` lee **el claim**, y `SimulacionController.GetEstadoSimulacion` lee `_userContext`. Después de `SimularLicencia` ambos coinciden por casualidad (porque se reescribió el claim), pero es frágil.
3. **`_isInLoginProcess` es código muerto.** Declarado en `UserContext.cs:20`, setter en `:33`, leído en `:47` — **`SetLoginProcess` no se llama desde ningún lado**. La rama "durante login no filtrar" nunca se ejecuta.
4. **SuperAdmin sin licencia simulada ve cero filas.** Como `IdLicencia` del claim es `null`, el filtro estricto compara `IdLicencia == null`, que nunca matchea una columna `NOT NULL`. Todo el mecanismo de simulación existe para tapar esto.
5. **`IdCampaña` sigue el mismo patrón**, con la misma fragilidad (`CampaniaService`, `CampaniaController` reescriben el claim `Campania`).

### 2.2 Los cuatro mecanismos concurrentes de tenancy

| Mecanismo | Dónde | Semántica |
|---|---|---|
| Filtro estricto | `ServiceBase` (`EntityBaseWithLicencia`) | `IdLicencia == actual` |
| Filtro opcional | `ServiceBase` (`IOptionalLicenciaEntity`) | `IdLicencia == NULL \|\| == actual` |
| Tabla de visibilidad | `LicenciasCultivos`, `LicenciasCatalogos` | globales visibles/ocultos por licencia |
| Filtro manual ad-hoc | ~15 sitios en services | `.Where(x => x.IdLicencia == _userContext.IdLicencia)` escrito a mano |

Cuatro mecanismos, cada uno con reglas distintas, sin un lugar único que los defina. Esto es la causa raíz de las inconsistencias.

### 2.3 Entidades que escapan al filtro

**Caso crítico:** `IndiceSatelital` y `LogConsultaSatelital` declaran `public int? IdLicencia` **pero no heredan de `EntityBaseWithLicencia`**:

```csharp
// AgroForm.Model/Satelital/IndiceSatelital.cs:17
public class IndiceSatelital          // ← no hereda de EntityBaseWithLicencia
{
    public int Id { get; set; }        // ← tampoco hereda de EntityBase
    public int? IdLicencia { get; set; }   // :25
    public int? IdCampania { get; set; }   // :64
```

Consecuencia: `typeof(EntityBaseWithLicencia).IsAssignableFrom(typeof(IndiceSatelital))` es `false`, así que **ningún filtro de `ServiceBase` se aplica**, y `SateliteService` las consulta crudo.

Y los endpoints son explotables:

```csharp
// AgroForm.Web/Controllers/SateliteController.cs:110
[HttpGet("indices/lote/{idLote}")]
public async Task<IActionResult> GetIndicesLote(int idLote, ...)   // ← idLote de cualquier tenant

// AgroForm.Business/Services/SateliteService.cs:172
var query = _unitOfWork.Repository<IndiceSatelital>().Query()
    .Where(i => i.IdLote == idLote);            // ← sin IdLicencia
```

Cualquier usuario autenticado puede iterar `idLote` y leer los índices satelitales de cualquier licencia. Lo mismo con `GET /satelite/indices/campo/{idCampo}` (`SateliteService.cs:227`) y `POST /satelite/actualizar/{idLote}` (que además dispara llamadas a Copernicus: costo y abuso).

### 2.4 Inventario de accesos crudos (superficie de fuga)

Búsqueda de `_repository.Query()`, `_unitOfWork.Repository<>()`, `IgnoreQueryFilters` fuera de `ServiceBase`:

| Archivo | Sitios | Situación |
|---|---|---|
| `SateliteService.cs` | 172, 227, 239, 290, 302, 318, 370, 440, 1142 | **Sin filtro** (y `IndiceSatelital`/`LogConsultaSatelital` ni siquiera son tenant-aware) |
| `ReportService.cs` | 44–66 (filtra), 231 (filtra), 435 (filtra), **485 (`FindAsync` sin filtro)**, 498 (filtra), 524 (global, OK), 1861 (filtra), 2376 (filtra), 2392 (filtra) | **Inconsistente**: 1 método sin filtro, resto manual |
| `CatalogoService.cs` | 25, 52, 85, 110, 133 (+ `LicenciasCatalogos` 88, 137, 188, 223) | Filtro manual repetido en 5 métodos con 2 variantes |
| `CultivoService.cs` | 74, 99 (+ `LicenciasCultivos` 77, 151, 186, 235, 279) | Idem |
| `CicloCultivoService.cs` | 28, 104, 135, 158, 192 | Filtro manual ad-hoc |
| `CampaniaService.cs` | 71 (`GetQueryWithoutFilters`), 141 (`CicloCultivo`), 198 (`Lote`) | 71 es okay (login, filtra explícito); 141/198 sin filtro |
| `LicenciaService.cs` | 21, 78, 109, 124, 128, 142 | Acceso administrativo, sin rol |
| `EstadoFenologicoService.cs` | 61 (`Cultivo`) | Sin filtro |
| `UsuarioService.cs` | 42 | Login → correcto, pero sin scope explícito |
| `ServiceBase.cs` | 22, 29, 61, 96, 222, 289, 326, 341, 352, 372, 375 | **Duplicación del filtro en 7 métodos** |

**Total: ~50 sitios.** Cada uno es una oportunidad de olvido. El plan elimina la categoría entera: con global query filters, `_context.Set<T>()` **ya viene filtrado**, y no existe un `Query()` "crudo" al que recurrir.

### 2.5 Defectos de raíz

| # | Defecto | Evidencia |
|---|---|---|
| D1 | El filtro es opt-in y por método | `ServiceBase.cs:25–55, 92–125, 132–174, 218–262, 283–320, 350–370` |
| D2 | Existe una vía "sin filtros" pública | `ServiceBase.cs:372` → `IgnoreQueryFilters()` (no-op hoy) |
| D3 | No hay query filters en EF | `AppDbContext.cs` → 0 `HasQueryFilter` |
| D4 | `IdLicencia` es nullable en **todas** las entidades | `EntityBase.cs` → `public int? IdLicencia` |
| D5 | 2 entidades tenant no heredan la base | `IndiceSatelital.cs:17`, `LogConsultaSatelital.cs:19` |
| D6 | Escrituras sin verificación | `DeleteRangeAsync:322`, `UpdateRangeAsync:264`, `ExistsAsync:339` |
| D7 | `UpdateAsync` sobrescribe `IdLicencia` con el del contexto | `ServiceBase.cs:218–262` |
| D8 | `FindAsync` / `AsNoTracking` mezclados | `GenericRepository.cs:17` vs `:86` |
| D9 | Tenant desde claims mutables | `SimulacionController.cs:70,73,109,122` + `BaseController.cs:297` |
| D10 | Código muerto de "login sin filtro" | `UserContext.cs:20,33,47` + sin callers |
| D11 | Sin validación de grafo de FKs | ningún lado |
| D12 | Detección por `typeof()` en lugar de contrato de tipo | `ServiceBase.cs:30, 63, 97, 289` |

---

## 3. Arquitectura objetivo

### 3.1 Principios

1. **Default deny.** Si una entidad es de tenant, **toda** lectura filtra. No hay que "acordarse".
2. **El tenant no se puede cambiar desde el request.** Sale del servidor, no del cliente ni del body.
3. **El tenant no vive en el claim.** Los claims son identidad y rol; el tenant activo vive en sesión server-side.
4. **Un solo lugar define el filtro.** `AppDbContext.OnModelCreating`.
5. **Un solo lugar aplica la escritura.** `SaveChanges` interceptor.
6. **Las referencias cruzadas son imposibles a nivel de base**, no solo a nivel de app.
7. **Scope de sistema explícito y auditado.** Nada de `IgnoreQueryFilters` disperso.

### 3.2 Clasificación explícita de entidades

Reemplazar la detección por `typeof(...)` por **dos contratos de tipo**:

```csharp
namespace AgroForm.Model.Tenancy;

/// Entidad que pertenece a una licencia. IdLicencia NOT NULL.
public interface ITenantEntity
{
    int IdLicencia { get; set; }
}

/// Entidad compartida por todas las licencias (catálogos base, monedas, etc.).
/// Debe declararse explícitamente para que el test de arquitectura lo verifique.
public interface IGlobalEntity { }
```

Y dos bases:

```csharp
public abstract class EntityBase { /* Id, auditoría */ }

public abstract class TenantEntity : EntityBase, ITenantEntity
{
    public int IdLicencia { get; set; }          // NOT NULL
}
```

> **Decisión tomada:** no hace falta `IOptionalTenantEntity`. Con el modelo de catálogos elegido (globales + override) y `Usuario` con licencia obligatoria, **ninguna entidad es "global o propia"**. Dos categorías alcanzan, y eso elimina la rama `NULL \|\| == actual` del filtro, que era la fuente de la mitad de la complejidad.

**Clasificación del modelo actual:**

| Categoría | Entidades |
|---|---|
| `IGlobalEntity` | `Licencia` (raíz, solo SuperAdmin), `Moneda`, `TipoActividad`, `EstadoFenologico`, `UnidadMedida`, `CampoLaborUnidad`, `CampoLaborUnidadPermitida`, **`Catalogo`**, **`Cultivo`** |
| `ITenantEntity` | `Usuario`, `Campo`, `Lote`, `Campania`, `CicloCultivo`, `RegistroClima`, `Gasto`, `PagoLicencia`, `ReporteCierreCampania`, `LicenciasCultivos`→`CultivoLicencia`, `LicenciasCatalogos`→`CatalogoLicencia`, `IndiceSatelital`, `LogConsultaSatelital`, `LoteGeometria`*, y las 9 labores (`Siembra`, `Cosecha`, `Pulverizacion`, `Fertilizacion`, `Riego`, `Monitoreo`, `AnalisisSuelo`, `OtraLabor`, `Acopio`) |

\* `LoteGeometria` no tiene `IdLicencia` hoy: agregarlo, derivado de `IdLote`.

**El resto del plan asume esta clasificación.** Un test de arquitectura (ver §6) fallará si alguien agrega una entidad sin categoría.

#### Catálogos: global + override por licencia

`Catalogo` y `Cultivo` dejan de tener `IdLicencia`. La personalización por licencia se expresa con tablas de override (`CatalogoLicencia`, `CultivoLicencia`), que reemplazan a `LicenciasCatalogos`/`LicenciasCultivos`:

```csharp
public class CatalogoLicencia : TenantEntity
{
    public int IdCatalogo { get; set; }
    public bool Activo { get; set; } = true;        // visibilidad + activación
    public string? NombrePersonalizado { get; set; }
    public int? Orden { get; set; }

    public Catalogo Catalogo { get; set; } = null!;
    // FK compuesta imposible de cruzar:
    // (IdCatalogo, IdLicencia) → Catalogo no es tenant, así que la integridad
    // de la licencia la da la propia tabla + RLS.
}
```

Reglas de lectura:

- **Sin registro de override** → el ítem global es visible y activo (comportamiento por defecto).
- **Con registro y `Activo = false`** → oculto / desactivado para esa licencia.
- **Con `NombrePersonalizado`** → se muestra ese nombre en lugar del global.

Una sola query:

```csharp
var query = _db.Catalogos
    .GroupJoin(_db.CatalogosLicencia.Where(o => o.IdLicencia == tenant.LicenciaActiva),
               c => c.Id, o => o.IdCatalogo, (c, overrides) => new { c, overrides })
    .SelectMany(x => x.overrides.DefaultIfEmpty(),
                (x, o) => new { x.c, o })
    .Where(x => x.o == null || x.o.Activo)
    .Select(x => new CatalogoDto
    {
        Id = x.c.Id,
        Nombre = x.o != null && x.o.NombrePersonalizado != null
                    ? x.o.NombrePersonalizado
                    : x.c.Nombre
    });
```

Esto reemplaza las 5 variantes actuales de `CatalogoService` (`GetByType`, `GetAllActive`, `GetVisibleByLicenseAsync`, `GetAllForLicenseConfigAsync`, `GetByTipoForLicenseAsync`) por **un solo método** con un parámetro opcional de tipo.

### 3.3 Un solo contexto de tenant

```csharp
public interface ITenantScope
{
    int IdUsuario { get; }
    string NombreUsuario { get; }
    Roles Rol { get; }

    int LicenciaPropia { get; }     // la del usuario, inmutable en el request
    int LicenciaActiva { get; }     // difiere solo para SuperAdmin que cambió de licencia
    int? CampaniaActiva { get; }
    int IdMoneda { get; }

    bool EsSuperAdmin { get; }
    bool EsScopeSistema { get; }    // única vía para IgnoreQueryFilters
}
```

Implementación `HttpTenantScope`:

1. Lee los claims **una vez**: `LicenciaPropia`, rol, `IdUsuario`, moneda.
2. Lee la licencia activa desde **sesión** (`TenantActivoLicenciaId`, encriptada con `IDataProtector`).
3. Regla de resolución:
   - Usuario normal: `LicenciaActiva = LicenciaPropia`, siempre. Si la sesión dice otra cosa → **se ignora y se loguea el intento**.
   - SuperAdmin: `LicenciaActiva = sesión`. **Si no hay licencia activa, no se puede operar**: el filtro `[RequireTenant]` redirige al selector de licencia (o devuelve 403 en AJAX). No existe el estado "ver todo" en endpoints normales.
4. La licencia es **no nullable**: no hay escenario en que una entidad de tenant se consulte "sin licencia". Si no se puede resolver, no se construye el scope y la request falla cerrada.
5. Cachea el resultado en `HttpContext.Items` (una resolución por request).

> **Decisión tomada:** el SuperAdmin siempre opera dentro de una licencia. La consola de administración (`AdministradorController`, `LicenciaController`) no usa `ITenantScope`: usa `ISystemQuery`, que es explícito, auditado y acotado a esos controladores. Esto elimina el camino fail-open permanente que existía con la simulación.

**Cambios concretos:**

- `SimulacionController.SimularLicencia` deja de reescribir claims: solo setea la licencia activa en sesión.
- `BaseController.UpdateClaimAsync` y `SimulacionController.UpdateClaimAsync` se **eliminan** para `Licencia`/`Campania`.
- `CampaniaController` deja de reescribir el claim `Campania` (4 llamadas) y setea la campaña en sesión.
- `UsuarioController` (cambio de moneda) sigue usando claim o pasa a sesión; recomendado sesión por coherencia.
- `IUserContext` queda reducido a identidad readonly (o se fusiona con `ITenantScope`).
- **Se borra** `_isInLoginProcess` y `GetQueryWithoutFilters` (`ServiceBase.cs:372`).
- El login usa un `ISystemQuery` explícito para `GetCurrentByLicencia` (`CampaniaService.cs:71`).

### 3.4 Capa 1 — Modelo: FKs compuestas

La forma más fuerte de impedir referencias cruzadas es hacer que la FK incluya la licencia:

```csharp
// Lote: clave alterna (Id, IdLicencia)
lote.HasAlternateKey(e => new { e.Id, e.IdLicencia });
lote.HasIndex(e => new { e.Id, e.IdLicencia }).IsUnique();

// Siembra.IdLote debe pertenecer a la misma licencia → FK compuesta
siembra.HasOne(s => s.Lote)
       .WithMany()
       .HasForeignKey(s => new { s.IdLote, s.IdLicencia })
       .HasPrincipalKey(l => new { l.Id, l.IdLicencia })
       .OnDelete(DeleteBehavior.Restrict);
```

Aplicar el mismo patrón a toda FK que apunte a una entidad `ITenantEntity`:

- `Siembra/Cosecha/Pulverizacion/...` → `Lote`, `Campania`, `CicloCultivo`
- `Lote` → `Campo`, `Campania`
- `CicloCultivo` → `Lote`, `Campania`
- `Gasto` → `Campania`
- `RegistroClima` → `Campo`, `Campania`
- `IndiceSatelital` → `Lote`
- `LoteGeometria` → `Lote`
- `Siembra/Cosecha/...` → `Usuario` (auditoría de quién cargó la labor)
- **`Cultivo`, `Catalogo`, `Moneda`, `TipoActividad` son globales** → FK simple, sin validación de tenant
- `CatalogoLicencia`/`CultivoLicencia` → `Catalogo`/`Cultivo` global (FK simple) + `IdLicencia` propio

**Efecto:** aunque un bug de código construya un `INSERT` con `IdLote` de otra licencia, **SQL Server lo rechaza**. Es la garantía que hoy no existe en ningún lado.

> Costo: agrega `IdLicencia` a cada FK compuesta e índices `(Id, IdLicencia)`. Con una base nueva es barato; con datos existentes habría que backfillear. Como no hay uso, es el momento.

### 3.5 Capa 2 — EF Core: global query filters

```csharp
public class AppDbContext : DbContext
{
    private readonly ITenantScope _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantScope tenant) : base(options)
        => _tenant = tenant;

    // Valores leídos por el filtro en tiempo de ejecución.
    // 0 = "sin licencia" (solo válido en scope de sistema).
    public int CurrentLicencia => _tenant.EsScopeSistema ? 0 : _tenant.LicenciaActiva;
    public bool IsSystemScope => _tenant.EsScopeSistema;

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);
        // ... configuraciones existentes ...

        foreach (var et in mb.Model.GetEntityTypes())
        {
            if (typeof(ITenantEntity).IsAssignableFrom(et.ClrType))
                mb.Entity(et.ClrType).HasQueryFilter("TenantFilter", BuildFilter(et.ClrType));
        }
    }

    private LambdaExpression BuildFilter(Type clr)
    {
        var e = Expression.Parameter(clr, "e");

        // e.IdLicencia == CurrentLicencia
        var igual = Expression.Equal(
            Expression.Property(e, nameof(ITenantEntity.IdLicencia)),
            Expression.Property(Expression.Constant(this), nameof(CurrentLicencia)));

        // IsSystemScope || e.IdLicencia == CurrentLicencia
        var body = Expression.OrElse(
            Expression.Property(Expression.Constant(this), nameof(IsSystemScope)),
            igual);

        return Expression.Lambda(body, e);
    }
}
```

Puntos clave:

- `Expression.Constant(this)` es el patrón soportado por EF para filtros dinámicos que dependen de la instancia del `DbContext`. La documentación oficial de EF Core lo documenta explícitamente como el patrón de multi-tenancy. EF reemplaza la referencia por la instancia real en cada query.
- **El proyecto usa EF Core 10.0.7**, que soporta **filtros nombrados**. Conviene nombrar el filtro `"TenantFilter"` para poder convivir después con un `"SoftDeletionFilter"` y desactivarlos por separado con `IgnoreQueryFilters(["TenantFilter"])`. En EF < 10 habría que combinar con `&&` y no se podrían desactivar selectivamente.
- **No** usar `AddDbContextPool` (rompería el `this` capturado). Hoy se usa `AddDbContext`, correcto.
- El filtro se aplica también a `Include`/`ThenInclude` y a `ExecuteUpdate`/`ExecuteDelete` (verificado en la suite de EF Core).
- **`FromSqlRaw`/`ExecuteSqlRaw` NO aplican query filters** → por eso RLS (§3.9) y la prohibición de SQL crudo.
- Fail-closed: `LicenciaActiva` es **no nullable**; si el request no puede resolver una licencia, `[RequireTenant]` corta con 403/redirect **antes** de tocar la base. No existe la consulta "sin licencia" fuera del scope de sistema.

> ⚠️ **Riesgo específico de este modelo (documentado por EF):** cuando una navegación **requerida** apunta a una entidad con query filter, EF puede generar un `INNER JOIN` y **descartar filas del padre** si la entidad relacionada queda filtrada. En AgroForm abundan las navegaciones requeridas (`Siembra.Lote`, `Gasto.Campania`, `CicloCultivo.Lote`, …). Dos mitigaciones:
>
> 1. Aplicar el filtro de tenant de forma **consistente** a ambos lados de la relación (que es justo lo que hace este diseño, porque todas las entidades de tenant lo tienen). Con filtros consistentes el problema desaparece.
> 2. Para navegaciones hacia entidades **globales** (`Cultivo`, `Moneda`, `TipoActividad`) revisar que la navegación sea opcional (`IsRequired(false)`) donde corresponda.
>
> Esto hay que verificarlo con los tests de reportes (`ReportService`), que son los que más `Include` usan.

### 3.6 Capa 3 — Escritura: interceptor de `SaveChanges`

```csharp
public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
{
    GuardTenantOnWrite();
    await GuardTenantForeignKeysAsync(ct);
    ApplyAuditAndMutableRules();
    return await base.SaveChangesAsync(ct);
}

private void GuardTenantOnWrite()
{
    if (IsSystemScope) return;

    foreach (var entry in ChangeTracker.Entries())
    {
        if (entry.Entity is not ITenantEntity t) continue;

        switch (entry.State)
        {
            case EntityState.Added when t.IdLicencia == 0:
                t.IdLicencia = CurrentLicencia!.Value;
                break;

            case EntityState.Added when t.IdLicencia != CurrentLicencia:
                throw new TenantViolationException(
                    $"{entry.Metadata.Name}: IdLicencia {t.IdLicencia} no coincide con la licencia activa {CurrentLicencia}.");

            case EntityState.Modified or EntityState.Deleted:
                var original = (int)entry.Property(nameof(ITenantEntity.IdLicencia)).OriginalValue!;
                if (original != CurrentLicencia)
                    throw new TenantViolationException(
                        $"{entry.Metadata.Name}: intento de modificar/eliminar un registro de otra licencia.");
                t.IdLicencia = original; // nunca permitir cambiarla
                break;
        }
    }
}
```

**Mass assignment:** generalizar el `[NonUpdatable]` que ya existe (`EntityBase.cs`) y aplicarlo a `Id`, `IdLicencia`, `IdCampania`, `RegistrationDate`, `RegistrationUser`, `PasswordHash`, `PasswordSalt`. `ServiceBase.UpdateAsync` copia solo propiedades sin `[NonUpdatable]`, en lugar de `_context.Update(entity)`:

```csharp
private static readonly ConcurrentDictionary<Type, PropertyInfo[]> MutableCache = new();

private static PropertyInfo[] MutableProperties(Type t) => MutableCache.GetOrAdd(t, type =>
    type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite && !p.IsDefined(typeof(NonUpdatableAttribute)))
        .ToArray());

private void CopyMutable(T destino, T origen)
{
    foreach (var p in MutableProperties(typeof(T)))
        p.SetValue(destino, p.GetValue(origen));
}
```

Esto resuelve de una sola vez el riesgo de que el cliente mande `Rol`, `IdLicencia`, `PasswordHash`, etc.

**Validación genérica de FKs** (red de seguridad para FKs que no pueden ser compuestas, p. ej. referencias a `ICultivo` global/propio o a `Usuario`):

```csharp
private async Task GuardTenantForeignKeysAsync(CancellationToken ct)
{
    // para cada entry Added/Modified:
    //   para cada FK del metadata:
    //     si el principal es ITenantEntity y el valor de FK cambió:
    //       verificar que el principal tenga el mismo IdLicencia
    // Se agrupa por tipo de principal para hacer una query por tipo, no por fila.
}
```

### 3.7 `ServiceBase` simplificado

Antes (~380 líneas, 7 bloques de `if (typeof(...))`) → después:

```csharp
public class ServiceBase<T> : IServiceBase<T> where T : EntityBase
{
    protected readonly IUnitOfWork _unitOfWork;
    protected readonly ILogger _logger;
    protected readonly ITenantScope _tenant;
    protected readonly IGenericRepository<T> _repository;

    // El repositorio ya devuelve datos filtrados (query filters de EF)
    public virtual IQueryable<T> GetQuery() => _repository.Query().AsNoTracking();

    public virtual async Task<OperationResult<List<T>>> GetAllAsync()
        => OperationResult<List<T>>.SuccessResult(await GetQuery().ToListAsync());

    public virtual async Task<OperationResult<T>> GetByIdAsync(int id)
    {
        var e = await GetQuery().FirstOrDefaultAsync(x => x.Id == id);
        return e is null
            ? OperationResult<T>.Failure("No se encontró el registro", "NOT_FOUND")
            : OperationResult<T>.SuccessResult(e);
    }

    public virtual async Task<OperationResult<T>> UpdateAsync(T entity)
    {
        var original = await _repository.Query().FirstOrDefaultAsync(x => x.Id == entity.Id);
        if (original is null)
            return OperationResult<T>.Failure("El registro no existe.", "NOT_FOUND");

        CopyMutable(original, entity);
        await _unitOfWork.SaveAsync();
        return OperationResult<T>.SuccessResult(original);
    }

    // CreateAsync / DeleteAsync / DeleteRangeAsync / ExistsAsync: sin lógica de tenancy
}
```

Qué desaparece:

- `GetQueryWithoutFilters()` (`ServiceBase.cs:372`)
- `_isInLoginProcess` (`UserContext.cs:20`)
- Los 7 `if (typeof(EntityBaseWithLicencia).IsAssignableFrom(...))`
- La asignación manual de `IdLicencia`/`IdCampania` en `CreateAsync`/`CreateRangeAsync`/`UpdateAsync` (lo hace el interceptor)
- El workaround de tracking de `GenericRepository.DeleteAsync` (`:59–84`), que existe por mezclar `AsNoTracking` con `FindAsync`

**`GenericRepository`:**

- `GetAsync` → `FirstOrDefaultAsync` sobre `_context.Set<T>()` (filtrado).
- Eliminar `GetByIdAsync`/`DeleteByIdAsync` con `FindAsync` o reimplementarlos como `FirstOrDefaultAsync` (para evitar la ambigüedad de si `Find` aplica filtros).
- `Query()` se mantiene, pero **ya devuelve el conjunto filtrado**; el nombre deja de ser engañoso.

### 3.8 Scope de sistema (SuperAdmin / procesos)

```csharp
public interface ISystemQuery
{
    Task<List<T>> ToListAsync<T>(...) where T : class;
    // o: IDisposable BeginScope(string reason) + repository crudo
}

public interface ISystemScopeAccessor
{
    IDisposable Begin(string motivo);   // audita: usuario, motivo, hora, duración
}
```

- Solo lo usan: login (`GetCurrentByLicencia`), seeding/migraciones, jobs de n8n (con API key), consola de administración de licencias.
- Cada uso deja registro en `Auditoria`.
- **No se expone** desde `ServiceBase`.

### 3.9 Cuarta capa: RLS en SQL Server

> **Decisión tomada:** se implementa, con login SQL dedicado.

```sql
CREATE SCHEMA Security;
GO
CREATE FUNCTION Security.fn_tenantPredicate(@IdLicencia int)
RETURNS TABLE WITH SCHEMABINDING AS
RETURN SELECT 1 AS ok
WHERE @IdLicencia = CAST(SESSION_CONTEXT(N'LicenciaId') AS int)
   OR CAST(SESSION_CONTEXT(N'SuperAdmin') AS bit) = 1;
GO
CREATE SECURITY POLICY Security.TenantPolicy
    ADD FILTER PREDICATE Security.fn_tenantPredicate(IdLicencia) ON dbo.Usuarios,
    ADD FILTER PREDICATE Security.fn_tenantPredicate(IdLicencia) ON dbo.Campos,
    ADD FILTER PREDICATE Security.fn_tenantPredicate(IdLicencia) ON dbo.Lotes,
    ADD FILTER PREDICATE Security.fn_tenantPredicate(IdLicencia) ON dbo.Siembras,
    -- ... una por tabla tenant
    WITH (STATE = ON);
```

Y un interceptor que setea el contexto en cada apertura de conexión:

```csharp
public class TenantSessionContextInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection c, ConnectionEndEventData e)
        => SetSessionContext(c, _tenant);

    private static void SetSessionContext(DbConnection c, ITenantScope t)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            EXEC sp_set_session_context N'LicenciaId', @licencia;
            EXEC sp_set_session_context N'SuperAdmin', @super;
            """;
        // @licencia = t.LicenciaActiva ; @super = t.EsScopeSistema ? 1 : 0
        cmd.ExecuteNonQuery();
    }
}
```

**Requisitos de infraestructura (bloqueantes):**

1. **Login SQL de aplicación sin ownership.** RLS **no se aplica** a `dbo`, `sysadmin`, `db_owner` ni al dueño de la tabla. Hay que crear, por ejemplo, `agroform_app` con solo `SELECT/INSERT/UPDATE/DELETE` sobre el esquema `dbo` (o un esquema `app` propio).
2. **La cadena de conexión de la app usa ese login.** Las migraciones y tareas DDL usan un login distinto con permisos de owner.
3. **`sp_set_session_context` en cada apertura de conexión.** Con pooling, el contexto se resetea al devolver la conexión; el interceptor lo setea en `ConnectionOpened`.
4. **Las migraciones EF no deben correr con el login de app**, porque necesitan DDL.

**Qué cubre que las otras capas no:**

| Escenario | Query filter | RLS |
|---|---|---|
| `_context.Set<T>()` | ✅ | ✅ |
| `IgnoreQueryFilters()` mal usado | ❌ | ✅ |
| `FromSqlRaw` / SQL crudo | ❌ | ✅ |
| Consulta manual en SSMS con el login de app | ❌ | ✅ |
| Bug en un service nuevo | ✅ | ✅ |

Recomendación: hacerlo, dado que no hay datos productivos. El retrofit posterior obliga a migrar todo el esquema con security policies ya en producción.

### 3.10 Campaña: filtro de negocio, no de seguridad

`IdCampania` **no** es un límite de seguridad (misma licencia). Por eso:

- **No** va como query filter global.
- Se centraliza en `GetQueryByCampania()` con la campaña del `ITenantScope`.
- `[RequireCampaign]` solo en endpoints que la necesitan.
- Cambiar de campaña no requiere reemitir cookie.

---

## 4. Cambios concretos al modelo

| Archivo | Cambio |
|---|---|
| `AgroForm.Model/EntityBase.cs` | `IdLicencia` sale de `EntityBaseWithLicencia`; nueva base `TenantEntity` (int, NOT NULL) |
| `AgroForm.Model/Tenancy/*.cs` | Nuevas interfaces `ITenantEntity`, `IGlobalEntity` |
| 9 labores + `Usuario`, `Campo`, `Lote`, `Campania`, `CicloCultivo`, `Gasto`, `RegistroClima`, `PagoLicencia`, `ReporteCierreCampania` | heredar de `TenantEntity` |
| `IndiceSatelital`, `LogConsultaSatelital` | heredar de `TenantEntity`; `IdLicencia` NOT NULL; agregar `[NonUpdatable]` |
| `LoteGeometria` | heredar de `TenantEntity`; agregar `IdLicencia`; FK compuesta a `Lote` |
| `Catalogo`, `Cultivo` | **quitar `IdLicencia`**; implementar `IGlobalEntity` |
| `LicenciasCatalogos`, `LicenciasCultivos` | reemplazar por `CatalogoLicencia`/`CultivoLicencia` (`TenantEntity` + override) |
| `Usuario` | `TenantEntity` con licencia obligatoria; SuperAdmin vive en una licencia "sistema" (seed) |
| `Licencia`, `Moneda`, `TipoActividad`, `EstadoFenologico`, `UnidadMedida`, `CampoLaborUnidad`, `CampoLaborUnidadPermitida` | implementar `IGlobalEntity` |
| `AgroForm.Data/DBContext/AppDbContext.cs` | inyectar `ITenantScope`; construir query filters; FKs compuestas; claves alternas `(Id, IdLicencia)`; quitar configuraciones duplicadas de `HasOne<Licencia>()` (líneas 85 y 98, 515 y 521) |
| `AgroForm.Data/Migrations/` | migración *baseline* (no existe ninguna hoy) |

---

## 5. Plan de ejecución (10 PRs)

Cada paso es independiente y deja la suite verde. Los 340 tests actuales son la red.

### Paso 1 — Congelar la superficie (1 día)

**Archivos:** `AgroForm.Tests/Architecture/*`, `AgroForm.Model/Tenancy/*`

- Interfaces `ITenantEntity`, `IGlobalEntity`.
- Hacer que `EntityBaseWithLicencia` implemente `ITenantEntity` (sin cambiar comportamiento).
- Tests de arquitectura:
  - *"Toda entidad concreta del modelo implementa exactamente una categoría"* → enumera `AppDbContext.Model.GetEntityTypes()`.
  - *"`IgnoreQueryFilters` solo aparece en `AppDbContext`/`SystemQuery`"* → escaneo de fuentes.
  - *"No se usa `_unitOfWork.Repository<` fuera de la allowlist"* → congela los ~50 sitios; no se pueden **agregar** nuevos.

**Resultado:** la deuda queda medida y no crece. Los pasos siguientes solo pueden reducir el número.

### Paso 2 — Modelo de datos (3–4 días)

- `TenantEntity` con `IdLicencia` `int` NOT NULL.
- `IndiceSatelital`, `LogConsultaSatelital`, `LoteGeometria` al modelo tenant.
- **Catálogos:** quitar `IdLicencia` de `Catalogo`/`Cultivo`; crear `CatalogoLicencia`/`CultivoLicencia`; migrar los datos de `LicenciasCatalogos`/`LicenciasCultivos`.
- **`Usuario.IdLicencia` NOT NULL** + licencia "sistema" sembrada para SuperAdmin.
- FKs compuestas `(IdX, IdLicencia)` + claves alternas.
- Migración *baseline*.

**Riesgo:** el compilador va a marcar todos los sitios donde se asignaba `int?` a `int`. Es exactamente el inventario que queremos.

### Paso 3 — Query filters (2–3 días)

- `AppDbContext` inyecta `ITenantScope`.
- Construcción del filtro `"TenantFilter"` para `ITenantEntity`.
- `ServiceTestBase` registra un `ITenantScope` de prueba (licencia 1, campaña 1).
- Ajustar los tests que creaban datos sin tenant.

**Validación:** el test de "toda entidad de tenant devuelve solo filas de la licencia 1" debe pasar para **todas** las entidades, incluida `IndiceSatelital`.

### Paso 4 — Escritura (2 días)

- `GuardTenantOnWrite`.
- `[NonUpdatable]` extendido + `CopyMutable`.
- Auditoría centralizada en `SaveChanges` (sacar la que está hoy hardcodeada en `AppDbContext`).
- Tests: intento de `INSERT` con `IdLicencia` ajeno → excepción; intento de `UPDATE` de fila ajena → excepción.

### Paso 5 — Simplificar `ServiceBase` y eliminar fugas (3–4 días)

- `ServiceBase` sin lógica de tenancy.
- `GetQueryWithoutFilters` eliminado.
- Los ~50 sitios: reemplazar `_unitOfWork.Repository<X>().Query()` por `GetQuery()` del service correspondiente, o por `ISystemQuery` cuando corresponda.
- Eliminar el workaround de tracking de `GenericRepository`.

**Validación:** el test de arquitectura del Paso 1 debe reportar `Repository<` fuera de la allowlist = 0 (excepto `SystemQuery`).

### Paso 6 — Validación de grafo de FKs (2 días)

- `GuardTenantForeignKeysAsync` para FKs no compuestas.
- Tests: `Siembra` con `IdLote` de otra licencia → rechazado; `Gasto` con `IdCampania` ajena → rechazado.

### Paso 7 — Rediseño del tenant context (3–4 días)

- `ITenantScope` + `HttpTenantScope`.
- Tenant en sesión, no en claims.
- Eliminar `UpdateClaimAsync` para licencia/campaña en `BaseController`, `SimulacionController`, `CampaniaController`, `UsuarioController`.
- Reescribir `SimulacionController` como "cambiar licencia activa".
- `[RequireTenant]` → 403 si no hay licencia.
- Login usa `ISystemQuery`.
- **SuperAdmin**: siempre elige licencia para operar; consola admin con scope de sistema.

### Paso 8 — Cerrar los endpoints satelitales (1–2 días)

- `SateliteController`: validar pertenencia de `idLote`/`idCampo` **antes** de tocar el service.
- `GetLotesPendientes` → solo rol sistema / API key (lo consume n8n).
- `ActualizarIndicesLote` → validar lote + rate limit (dispara llamadas a Copernicus).
- Cache key de índices debe incluir licencia (hoy es `Lote_{id}`: un tenant podría leer el cache de otro si se compartiera instancia; con `idLote` único no colisiona, pero es más explícito).

### Paso 9 — RLS (3–5 días)

- Función + security policy + interceptor `sp_set_session_context`.
- Crear login SQL `agroform_app` sin ownership; actualizar cadena de conexión.
- Tests de integración sobre SQL Server real (Testcontainers): `context.Set<T>()` **y SQL crudo** devuelven solo la licencia.

### Paso 10 — Documentación (1 día)

- ADR: "Aislamiento multi-licencia en tres capas".
- Guía para desarrolladores: "cómo agregar una entidad nueva" (elegir categoría, FK compuesta, test).
- Actualizar `AGENTS.md` (la sección de multi-tenancy cambia).

**Total:** 22-28 días. Los pasos 1-4 son secuenciales; 5-6 pueden ir en paralelo con 7-8.

---

## 6. Estrategia de tests

### 6.1 Tests que se agregan

```csharp
// 1) Toda entidad está clasificada (falla al agregar una nueva sin categoría)
[Fact]
public void TodaEntidadDeclaraSuCategoriaDeTenant()
{
    var faltantes = Db.Model.GetEntityTypes()
        .Where(t => !t.IsOwned() && t.ClrType.IsClass && !t.ClrType.IsAbstract)
        .Where(t => !typeof(ITenantEntity).IsAssignableFrom(t.ClrType)
                 && !typeof(IGlobalEntity).IsAssignableFrom(t.ClrType))
        .Select(t => t.ClrType.Name).ToList();

    Assert.Empty(faltantes);
}

// 2) El filtro funciona para TODAS las entidades de tenant, sin enumerarlas a mano
[Theory]
[MemberData(nameof(EntidadesDeTenant))]
public async Task EntidadDeTenant_SoloDevuelveFilasDeLaLicenciaActiva(Type tipo)
{
    // seed: 1 fila licencia 1, 1 fila licencia 2
    // assert: context.Set<T>().Count() == 1
    // assert: context.Set<T>().IgnoreQueryFilters().Count() == 2
}

// 3) Escritura: no se puede inyectar IdLicencia
[Fact]
public async Task Insert_ConLicenciaAjena_Lanza()
{
    var entidad = NuevaEntidad(idLicencia: 2);
    Db.Add(entidad);
    await Assert.ThrowsAsync<TenantViolationException>(() => Db.SaveChangesAsync());
}

// 4) Grafo: no se puede referenciar un lote ajeno
[Fact]
public async Task Siembra_ConLoteDeOtraLicencia_Lanza() { ... }

// 5) IDOR por endpoint
[Theory]
[MemberData(nameof(EndpointsConIdDeRecurso))]
public async Task UsuarioDeLicenciaA_NoPuedeLeerRecursoDeLicenciaB(...) { ... }

// 6) Arquitectura: no crece la superficie
[Fact]
public void NoSeAgreganNuevosAccesosCrudosAlRepositorio() { ... }
```

### 6.2 Tests existentes que hay que revisar

- Los de `ServiceBase` que asumen el filtro manual.
- `SateliteService` / `ReportService` (usan `HttpClient` mockeado; hay que setear `ITenantScope`).
- `SecurityFixesTests` (401/403).

### 6.3 Fidelidad

InMemory no valida FKs ni RLS. Agregar **Testcontainers con SQL Server** para:

- FKs compuestas,
- security policy,
- índices únicos `(Id, IdLicencia)`.

---

## 7. Impacto y breaking changes

| Cambio | Impacto | Mitigación |
|---|---|---|
| `IdLicencia` `int?` → `int` | Compila con errores en ~30 lugares | Es el inventario; se corrige en el Paso 2 |
| FKs compuestas | Cambia el esquema | Base nueva / migración baseline |
| Query filters | El SuperAdmin ya no puede consultar "sin licencia" | Redirige al selector de licencia; la consola admin usa `ISystemQuery` |
| Tenant en sesión | Usuarios logueados pierden la "simulación" del claim | Re-login; no hay usuarios reales |
| `ServiceBase` reducido | Subclases que asignaban `IdLicencia` a mano | Se elimina el código; lo hace el interceptor |
| `FindAsync` eliminado | `ReportService.cs:485` cambia | Reemplazo directo |
| `IndiceSatelital`/`LogConsultaSatelital`/`LoteGeometria` heredan base | Cambia su `Id` y auditoría | Migración |
| RLS | Requiere login SQL nuevo | Coordinar con infraestructura |

---

## 8. Riesgos

| Riesgo | Prob. | Impacto | Mitigación |
|---|---|---|---|
| Query filters + `AddDbContextFactory` en tests rompen el modelo | Media | Alto | Registrar `ITenantScope` en la factory; test dedicado |
| Filtro dinámico con `Expression.Constant(this)` no se re-evalúa | Baja | Crítico | Test de dos tenants con dos scopes en el mismo proceso |
| **Navegación requerida + query filter → `INNER JOIN` descarta filas padre** | Media | Alto | Filtro consistente en ambos lados; revisar `IsRequired(false)` en navegaciones a globales; tests de reportes |
| `IEntityTypeConfiguration<T>` no tiene acceso limpiamente a la instancia del context | Media | Medio | Mantener los filtros en `OnModelCreating` o usar el patrón documentado de referencia al context |
| Performance: filtros en `Include` profundos de reportes | Media | Medio | Medir con datos realistas; índices `(IdLicencia, IdCampania)` |
| RLS incompatible con usuario `dbo` | Alta | Medio | Crear login dedicado antes del Paso 9 |
| Tests de 340 casos enmascaran regresiones de tenancy | Media | Alto | Los tests nuevos de §6 son obligatorios por PR |
| Migración baseline sobre base con datos | Media | Alto | Probar en copia; `base_datos.sql` nunca sobre base existente |

---

## 9. Decisiones

### 9.1 Tomadas (diciembre 2026)

| Decisión | Resolución | Consecuencia en el diseño |
|---|---|---|
| **Catálogos (`Catalogo`, `Cultivo`)** | **Globales + override por licencia** | Quitan `IdLicencia`; `CatalogoLicencia`/`CultivoLicencia` reemplazan las tablas de visibilidad; las 5 variantes de `CatalogoService` se vuelven 1 |
| **SuperAdmin** | **Siempre elige una licencia** | `LicenciaActiva` no nullable; "ver todo" solo en `AdministradorController`/`LicenciaController` con `ISystemQuery` |
| **RLS** | **Sí, con login SQL dedicado** | Paso 9 obligatorio; requiere `agroform_app` sin ownership y actualizar la cadena de conexión |
| **Licencias por usuario** | **Una sola** | `Usuario.IdLicencia` NOT NULL; no hay tabla N:N ni selector multi-licencia (salvo cambio de licencia del SuperAdmin) |

### 9.2 Pendientes (no bloquean el arranque)

1. **Campaña:** ¿es solo vista o debe impedir operar sobre campañas cerradas? Hoy existe `CierreCampaniaService`; definir la regla antes del Paso 7.
2. **Filtro de campaña por defecto:** si el usuario tiene una campaña activa y pide un histórico, ¿se respeta la campaña activa o se muestra todo? Afecta `GetAllByCamapniaAsync`.
3. **Eliminación lógica vs física:** hoy conviven `DeleteAsync` físico y banderas `Activo`. Definir política antes de sumar `"SoftDeletionFilter"` (que convive bien con el filtro nombrado de EF 10).
4. **n8n / jobs:** ¿se autentican con API key, con rol sistema o con un usuario dedicado? Define cómo usan `ISystemQuery`.

---

## 10. Anexo — Mapa completo de accesos crudos

| Service | Línea | Consulta | Acción propuesta |
|---|---|---|---|
| `SateliteService` | 172 | `IndiceSatelital` por `IdLote` | `GetQuery()` + entidad tenant |
| | 227 | `Lote` por `IdCampo` | `GetQuery()` + validar campo |
| | 239 | `IndiceSatelital` por lotes | idem |
| | 290 | `LogConsultaSatelital` | entidad tenant |
| | 302 | `Lote` por licencia (manual) | `GetQuery()` |
| | 318, 370 | `LoteGeometria` por `IdLote` | entidad tenant + validar |
| | 440 | `IndiceSatelital` insert | interceptor setea licencia |
| | 1142 | `LogConsultaSatelital` insert | interceptor |
| `ReportService` | 44–66 | `Lote` + `.Where(IdLicencia)` | `GetQuery()` |
| | 231 | `Campo` + `.Where(IdLicencia)` | `GetQuery()` |
| | 435 | `Campo` | revisar |
| | **485** | `Campania` con `FindAsync` | **`GetQuery()`** |
| | 498 | `Gasto` + `.Where(IdLicencia)` | `GetQuery()` |
| | 524 | `TipoActividad` (global) | dejar / `IGlobalEntity` |
| | 1861, 2376, 2392 | `Cosecha`/`Pulverizacion`/`Fertilizacion` + manual | `GetQuery()` |
| `CatalogoService` | 25, 52, 85, 110, 133 | `Catalogo` + filtro manual | `GetQuery()` + regla única |
| | 88, 137, 188, 223 | `LicenciasCatalogos` | entidad tenant |
| `CultivoService` | 74, 99, 235, 279 | `Cultivo` + manual | `GetQuery()` |
| | 77, 151, 186 | `LicenciasCultivos` | entidad tenant |
| | 47 | `EstadoFenologico` insert | global, OK |
| `CicloCultivoService` | 28, 104, 135, 158, 192 | `CicloCultivo` + manual | `GetQuery()` |
| `CampaniaService` | 71 | `GetQueryWithoutFilters` (login) | `ISystemQuery` |
| | 141 | `CicloCultivo` | `GetQuery()` |
| | 198 | `Lote` | `GetQuery()` |
| `LicenciaService` | 21, 78, 109, 124, 128, 142 | accesos admin | `ISystemQuery` + rol |
| `EstadoFenologicoService` | 61 | `Cultivo` | `GetQuery()` |
| `UsuarioService` | 42 | login | `ISystemQuery` |
| `ServiceBase` | 22, 29, 61, 96, 222, 289, 326, 341, 352, 372 | filtro duplicado / `IgnoreQueryFilters` | eliminar, reemplazar por query filters |

---

## 11. Estado de ejecución (diciembre 2026)

Implementado en esta pasada:

- Contratos `ITenantEntity`, `IOptionalTenantEntity`, `IGlobalEntity`, `ILicenciaVisibility` + `EntityBaseWithLicencia` / `OptionalTenantEntity`.
- `Catalogo`, `Cultivo`, `Usuario` y `EstadoFenologico` como entidades opcionales; entidades globales marcadas (`Licencia`, `Moneda`, `TipoActividad`, unidades) y satelitales (`IndiceSatelital`, `LogConsultaSatelital`, `LoteGeometria`) como estrictas.
- Query filters nombrados `"TenantFilter"` en `AppDbContext` (fail-closed) y write guard en `SaveChangesAsync`.
- `ITenantScopeAccessor` (AsyncLocal) + `TenantScopeAccessor` + middleware en `Program.cs` que construye el scope desde `IUserContext`.
- `ServiceBase` sin lógica manual de licencia; `UpdateAsync` copia solo propiedades mutables (sin `Id`, `IdLicencia`, `IdCampania`, auditoría ni `[NonUpdatable]`).
- `GenericRepository.GetByIdAsync`/`DeleteByIdAsync` dejan de usar `FindAsync` y respetan los query filters.
- Scope de sistema explícito en login, consola de SuperAdmin (`LicenciaService`) y seeding de tests; se eliminó `GetQueryWithoutFilters`/`IgnoreQueryFilters` de producción.
- `TenantSessionContextInterceptor` + `Script SQL/rls_multitenancy.sql` (login `agroform_app`, predicados strict/optional, política sobre las tablas de negocio, backfill de satelitales y estados fenológicos).
- Tests nuevos en `AgroForm.Tests/Security/`: cobertura de filtros, write guard, scope de sistema, arquitectura y CRUD detached cross-license.
- Suite completa: **411 tests verdes**, `dotnet build` sin errores.
- Login valida contraseña, usuario activo y licencia (nuevos tests de contraseña
  incorrecta y usuario inactivo); simulación solo para SuperAdmin y limpieza en logout.
- CSRF: el layout incluye `__RequestVerificationToken` y `site.js` lo envía en
  `X-CSRF-TOKEN`; antes la cookie HttpOnly no era legible desde JavaScript.
- `EstadoFenologico` pasó a opcional: los estados de cultivos propios ya no se mezclan
  entre licencias; RLS/backfill actualizados.
- CRUD genérico de monedas, tipos de actividad, catálogos, cultivos, estados y
  configuración restringido por rol; `CampaniaController` valida rol antes de crear y no
  crea lotes si la campaña falló.
- `CicloCultivo` implementa `IEntityBaseWithCampania`; editar un registro histórico ya no
  lo reasigna a la campaña activa.
- Query filters con scope ambiental y `TenantScope.SinScope` fail-closed; `GetByIdAsync`
  del repositorio ya no usa `FindAsync` para claves no `int`.
- `ActividadService` valida que lote y campaña pertenezcan a la licencia antes de guardar; `LoteService`, `RegistroClimaService` y `CicloCultivoService` validan campo/lote/cultivo propio en altas y ediciones.
- Tests nuevos: login (password inválida/inactivo), simulación de sesión por rol, autorización de controladores, grafo de FKs, campaña histórica, repositorio con clave `long`, cobertura del script RLS, `appsettings` sin credenciales y key ring no versionado.
- `UpdateAsync` rechaza con `NOT_FOUND` la edición de registros globales por parte de un usuario de licencia (mismo criterio que la baja).
- Endpoints satelitales cerrados: validación de pertenencia de lote/campo en `SateliteController`, `pendientes` acepta API key (n8n) con `idLicencia` explícita y scope de sistema, ruta nueva `api/actualizar/{idLote}` con API key, rate limit por lote en ambas rutas de actualización y claves de caché de índices por licencia.
- Los claims de sesión se mantienen como espejo de UI (simulación de licencia); el middleware los lee vía `IUserContext`, que ya prioriza la sesión de simulación.
- Decisión y consecuencias documentadas en `docs/adr/0001-multitenancy-por-licencia.md`.

### Endurecimiento posterior (misma pasada)

- Write guard fail-closed: sin scope activo solo puede escribir SuperAdmin (antes un acceso sin scope podía escribir).
- `GenericRepository.UpdateAsync`/`UpdateRangeAsync`/`DeleteAsync`/`DeleteRangeAsync` rechazan entidades detached fuera del scope y restauran el `IdLicencia` real antes de persistir.
- `ServiceBase.UpdateRangeAsync` valida pertenencia fila por fila y copia solo propiedades mutables.
- Mensajes de error de base de datos ya no exponen `ex.Message` al cliente (controller genérico, servicios y endpoints satelitales); el detalle queda en el log.
- `UsuarioVM` deja de exponer `PasswordHash`/`PasswordSalt`; `Usuario.SuperAdmin` es `[NonUpdatable]`.
- `UsuarioService` exige contraseña en el alta, bloquea crear/asignar `SuperAdmin` sin permiso y valida email; `UpdateUserProfileAsync` valida pertenencia (IDOR) y permite cambiar email.
- CRUD genérico de `UsuarioController`, `LicenciaController` y `AdministradorController` restringido por rol; pagos de licencia usan `DELETE`.
- Email de usuario con índice único global (el login resuelve por email); se corrigieron rutas ambiguas `{id}` (`ASP0023`).
- RLS agrega `BLOCK PREDICATE` para `INSERT`/`UPDATE`; `DELETE` queda fuera de RLS (limitación documentada en el script).
- `Automation:ApiKey` vaciado en `appsettings.json`: debe configurarse por entorno/secreto.

Pendiente / follow-up:

- Migrar catálogos al modelo definitivo `Catalogo`/`Cultivo` globales + tabla override (`CatalogoLicencia`/`CultivoLicencia`). Hoy se mantiene `IdLicencia` nullable en la misma tabla.
- FKs compuestas `(IdX, IdLicencia)` y validación genérica del grafo de FKs (hoy actividades, lotes, clima y ciclos validan sus referencias principales).
- **Credenciales históricas:** los `appsettings` fueron saneados y `AgroForm.Web/keys/` se retiró; rotar las credenciales que estuvieron versionadas y purgar el historial.
- **RLS:** la cadena de producción debe usar `agroform_app`; falta prueba de integración
  real y revisar `SESSION_CONTEXT @read_only = 0` y la exclusión de `Usuarios`.
- Validar RLS contra SQL Server real (los tests corren con InMemory): probar `agroform_app` sin ownership, el contexto de sesión y el límite de `DELETE`.
- **No existen tests JS/e2e ni de integración con SQL Server.** La suite es unitaria (xUnit + Moq + EF InMemory). Antes de desplegar se recomienda un smoke e2e mínimo (login, alta de campo/lote, cambio de licencia simulada, satélite con API key).
- Reemplazar la reescritura de claims de simulación por una única fuente (`IUserContext`) y retirar `SetLoginProcess` (código muerto).
- `Usuarios` tiene RLS estricta; el login usa un scope de sistema para resolver el email. Revisar `SESSION_CONTEXT` con `@read_only = 0` y el límite de `DELETE`.
- Rotar `Automation:ApiKey` y moverla a secreto de entorno antes de producción.


