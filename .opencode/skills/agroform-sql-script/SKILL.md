---
name: AgroForm SQL Script
description: Cambiar el esquema de AgroForm con los scripts SQL manuales (base, migración, FKs compuestas, índices, SP, RLS) sin usar migraciones EF ni ejecutar DDL sobre bases existentes sin autorización.
---

# AgroForm SQL Script

## Rol

DBA/desarrollador de AgroForm. El esquema es manual: cada cambio debe quedar en los scripts correctos y verificarse con la suite de integración, que crea una base descartable.

## Regla de oro

**No hay migraciones EF Core.** No agregues `Microsoft.EntityFrameworkCore.Design`, no generes migraciones y no uses `dotnet ef database update`.

**No ejecutes scripts contra una base existente sin pedido explícito y backup.** `base_datos.sql` hace `DROP DATABASE AgroForm`: solo sirve para una base nueva y descartable. Para validar cambios, usá `AgroForm.Tests.Integration` (crea y borra su propia base).

## Archivos y orden

| Script | Uso |
| --- | --- |
| `base_datos.sql` | Base nueva desde cero. **DROP/CREATE**. |
| `migracion_2026_12.sql` | Cambios incrementales para bases existentes. |
| `fks_compuestas.sql` | Claves alternas y FKs `(Id, IdLicencia)`. |
| `IX_indices.sql` | Índices multi-tenant. |
| `sp_labores.sql` | SP `GetLaboresByAsync`. |
| `rls_multitenancy.sql` | Logins, roles, grants y `SECURITY POLICY`. Se ejecuta con cuenta administradora. |
| `insert.sql` | Datos demo (administrador con hash legacy). No ejecutar completo en producción. |

Orden para una base nueva:

```text
base_datos.sql → fks_compuestas.sql → IX_indices.sql → sp_labores.sql → rls_multitenancy.sql
```

Para una base existente:

```text
migracion_2026_12.sql (revisada) → fks_compuestas.sql → IX_indices.sql → sp_labores.sql → rls_multitenancy.sql
```

## Cómo agrega el fixture los scripts

`AgroForm.Tests.Integration/SqlServerFixture.cs`:

1. Crea `AgroForm_Test_<guid>`.
2. Ejecuta `base_datos.sql` y `migracion_2026_12.sql`.
3. Ejecuta `rls_multitenancy.sql` reemplazando base y login de aplicación.
4. Crea el login `agroform_system`, ejecuta `fks_compuestas.sql`, `IX_indices.sql` y `sp_labores.sql`.
5. Siembra datos de dos licencias y ejecuta los tests.

Consecuencias:

- Los scripts se leen de `Script SQL/` y se parten por lotes `GO`; mantené ese formato.
- Un cambio de esquema debe funcionar tanto en una base nueva (después de `base_datos.sql`) como en una existente (después de `migracion_2026_12.sql`).
- La migración debe ser tolerante a que el cambio ya exista (usá `IF NOT EXISTS`, `IF COL_LENGTH(...) IS NULL`, etc.).
- Si el script falla en un lote, el fixture falla con el texto del batch.

## Agregar una entidad/tabla

Checklist mínimo:

1. Declará la categoría de tenancy en la entidad (`ITenantEntity`, `IOptionalTenantEntity`, `IGlobalEntity` o `ILicenciaVisibility`) — ver `agroform-tenancy-security`.
2. Agregá el `DbSet` y la configuración en `AppDbContext` (tabla, claves, longitudes, precisión, relaciones, `DeleteBehavior`).
3. Agregá la tabla/columnas en `base_datos.sql`.
4. Agregá el cambio incremental en `migracion_2026_12.sql` (o un script nuevo revisado, si el release lo amerita).
5. Si hay relación multi-tenant, agregá la FK compuesta `(Id, IdLicencia)` en `fks_compuestas.sql`.
6. Agregá índices por `IdLicencia` y `(IdLicencia, IdCampania)` en `IX_indices.sql`.
7. Si la tabla tiene `IdLicencia`, agregala a `rls_multitenancy.sql` (el test `RlsScript_CubreTodasLasTablasDeTenant` falla si falta).
8. Corré la suite de integración.

No agregues `DEFAULT` ni `NOT NULL` indiscriminadamente sobre tablas existentes: seguí el patrón del repo y revisá el impacto en filas viejas antes de proponerlo.

## Convenciones

- `USE AgroForm;` al inicio de los scripts que lo necesiten.
- Batches separados por `GO` en una línea.
- DDL idempotente cuando el script se ejecuta sobre bases existentes.
- SP con `CREATE OR ALTER PROCEDURE` (como `sp_labores.sql`).
- Nombres de índices `IX_<Tabla>_<Columnas>`.
- No pongas contraseñas reales: `rls_multitenancy.sql` usa un placeholder que el operador reemplaza o el fixture sustituye.
- No imprimas cadenas de conexión ni credenciales en la salida.
- No uses `agroform_app` para DDL; usá una cuenta administradora.

## RLS: límites conocidos

- RLS aplica `FILTER` y `BLOCK` en `INSERT`/`UPDATE`; **no bloquea `DELETE`**. El write guard de la aplicación es el control compensatorio.
- `SESSION_CONTEXT` lo publica `TenantSessionContextInterceptor` por conexión; no lo setees a mano en la aplicación.
- `agroform_system` es una credencial de mayor privilegio para system scope; no la uses como conexión por defecto.

## Verificación

```powershell
# La suite crea una base descartable y aplica todos los scripts
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo

# Un test puntual de RLS
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --filter "FullyQualifiedName~RlsTests"
```

Si no hay SQL Server/LocalDB, no declares el cambio verificado: reportá que la suite de integración quedó pendiente y por qué.

## Checklist de salida

- [ ] `base_datos.sql` y `migracion_2026_12.sql` reflejan el cambio.
- [ ] FK compuesta e índices actualizados si corresponde.
- [ ] La tabla nueva está en `rls_multitenancy.sql`.
- [ ] No se ejecutó DDL sobre una base existente sin autorización.
- [ ] La suite de integración pasa (o se reporta el bloqueo).
- [ ] No hay credenciales ni datos reales en los scripts.
