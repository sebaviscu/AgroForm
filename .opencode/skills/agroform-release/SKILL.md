---
name: AgroForm Release
description: Cerrar una release candidata de AgroForm (build/tests/CI, version.md, publish profiles, SQL y runbook de despliegue) sin desplegar ni tocar bases existentes sin autorización explícita.
---

# AgroForm Release

## Cuándo usar

- Cerrar una versión candidata o preparar un release.
- Actualizar `version.md` con alcance, riesgos, despliegue y estado de la suite.
- Verificar el artefacto antes de publicar.
- Revisar si un cambio requiere migración SQL o rotación de secretos.

## Regla de oro

**No despliegues, publiques, ejecutes SQL contra una base existente ni commitees sin pedido explícito.** "Dale", "avanzá" u "ok" no autorizan un deploy. Dejá el árbol listo, reportá comandos y pedí autorización.

## Checklist de release

### 1. Verificación

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
dotnet list AgroForm.sln package --include-transitive --vulnerable

cd AgroForm.Tests.E2E
npm run typecheck
npm run test:list
```

- La suite de integración crea una base descartable; necesita SQL Server/LocalDB o `AGROFORM_SQL_ADMIN_CONNECTION`.
- La suite E2E completa no corre en CI: si hay credenciales y la app está levantada, ejecutá `npm test`; si no, reportá que quedó pendiente.
- CI (`.github/workflows/ci.yml`) corre build Release, unitarios, integración, paquetes vulnerables, gitleaks y E2E estático.

### 2. `version.md`

Actualizá:

- Fecha, estado y base de tests.
- Alcance y cambios principales.
- Riesgos conocidos y deuda.
- Orden de despliegue y variables de entorno.
- Estado real de unitarios/integración/E2E.

No inventes métricas: usá la salida de los comandos que corriste. Si una suite quedó pendiente, decilo.

### 3. Esquema SQL

- `base_datos.sql` hace `DROP DATABASE`: solo para una base nueva y descartable.
- Base existente: backup y `migracion_2026_12.sql` revisado; luego FKs, índices, SP y RLS.
- No hay migraciones EF.
- RLS se ejecuta con cuenta administradora y crea `agroform_app`/`agroform_system`; no uses esas credenciales para DDL.
- Seguí `agroform-sql-script` para el detalle.

### 4. Publicación

- Los publish profiles de `AgroForm.Web/Properties/PublishProfiles/` ya declaran `net10.0`, pero pueden apuntar a entornos de prueba. Verificá destino, URL y certificado antes de usar uno.
- No commitees `.pubxml` con credenciales; tratalos como secretos.
- `keys/`, `logs/`, `satelite-tiles/` y archivos de user-secrets no deben viajar en el artefacto.
- Build de publicación de referencia:
  ```powershell
  dotnet publish AgroForm.Web/AgroForm.Web.csproj `
    --configuration Release `
    --output .\artifacts\agroform-<version> `
    --no-restore
  ```

### 5. Configuración de producción

Obligatorias:

- `ConnectionStrings__SQL` (login `agroform_app`).
- `ConnectionStrings__SQLSystem` (login `agroform_system`, mayor privilegio).
- `ASPNETCORE_ENVIRONMENT=Production`.

Recomendadas/condicionales:

- `DataProtection__KeysPath` persistente fuera del artefacto.
- `Copernicus__TileCacheRoot`, `Copernicus__ClientId`, `Copernicus__ClientSecret` si se usa satélite.
- `Automation__ApiKey` si se usan endpoints de automatización.
- `Cors__AllowedOrigins__0` solo si hay frontend cruzado.
- `AllowedHosts` restringido.
- `ASPNETCORE_DETAILEDERRORS=false`; revisá `web.config` porque puede prevalecer.

No uses `dotnet user-secrets` en producción.

### 6. Smoke post-deploy (solo con autorización)

- `GET /health` responde.
- Login con un usuario de licencia.
- Listado y alta en un módulo multi-tenant.
- Un usuario de otra licencia no ve los datos.
- Logs sin errores críticos.
- Si hay satélite, revisar el campo `status` del health satelital (puede devolver HTTP 200 con `unhealthy`).

## Runbooks

- `docs/produccion/index.md` — orden de lectura y límites conocidos.
- `docs/produccion/runbook-despliegue.md` — preflight, variables, SQL, publish, smoke y rollback.
- `docs/produccion/runbook-backup-restore.md`.
- `docs/produccion/runbook-rotacion-secretos.md`.
- `docs/produccion/observabilidad.md`.
- `docs/produccion/uat-go-live.md`.

## Checklist de salida

- [ ] Build y suites reportadas con resultado real.
- [ ] `version.md` actualizado.
- [ ] Cambios SQL identificados y revisados; nada ejecutado sin autorización.
- [ ] Publish profile/destino verificados.
- [ ] Secretos fuera del repo y del artefacto.
- [ ] No se commiteó, publicó ni desplegó sin pedido explícito.
