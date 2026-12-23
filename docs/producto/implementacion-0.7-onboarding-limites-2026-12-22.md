# Implementación Fase 0 — Ola 4 (sub-etapa 0.7): onboarding guiado y límites del Plan Gratuito

- **Fecha:** 22 de diciembre de 2026
- **Alcance:** onboarding de 5 pasos en Home, límites server-side del Plan Gratuito "Campo Único" (1 campo, 200 ha o 10 lotes, 1 usuario, 1 PDF de cierre por campaña) y mensajes de upgrade.
- **Plan marco:** `plans/plan-fase-0-2026-12.md` (sección 8).
- **Método:** subagentes backend/frontend en paralelo con archivos disjuntos, revisión con `agroform-reviewer` en dos pasadas (3 altos + 4 medios + 4 bajos + 1 alto residual + 2 bajos corregidos) e integración del orquestador.
- **Estado:** implementado, revisado y verificado; sin deploy ni DDL sobre bases existentes.

## Decisiones funcionales

- **Plan Gratuito:** `Licencia.EsPlanGratuito` (default `false`; licencias admin quedan sin límites). El registro público autoservicio lo crea en `true`. `EsPlanGratuito` es `[NonUpdatable]` y se preserva al editar la licencia desde administración.
- **Límites:** `MaxCampos=1`, `MaxLotes=10`, `MaxHectareas=200`, `MaxUsuarios=1`, `MaxPdfPorCampania=1`.
  - Campos: máximo 1 campo en la licencia y superficie del campo `> 0` y `<= 200 ha` (alta/edición/rango); se rechazan superficies negativas/cero.
  - Lotes: máximo 10 lotes en la licencia y suma de superficies de lotes `<= 200 ha`; superficies `> 0`; controles en alta/edición/rango/anidados/importación.
  - Usuarios: máximo 1 usuario (se cuentan todos los usuarios de la licencia).
  - PDF de cierre: validación de campaña de la licencia y de reporte único por campaña (`ValidarPdfCierreCampaniaAsync` conectado en `CierreCampaniaService` y `ReporteController`), reforzado con índice único SQL `UX_ReporteCierreCampania_IdCampania`; regenerar reemplaza el reporte.
  - Códigos: `PLAN_LIMIT`, `NO_LICENSE`, `NOT_FOUND`, `VALIDATION_ERROR`, `DATABASE_ERROR`; mensajes de upgrade claros (la UI de Campo/Campaña muestra `responseJSON.message`).
- **Enforcement server-side:** `PlanLicenciaService` + `PlanLicenciaLock` (semáforo por licencia con conteo de referencias) aplicado en `CampoService`, `LoteService`, `UsuarioService`, `CampaniaService` (incluye lotes anidados en create/range/update), `ImportacionService` (vía servicios y validaciones propias) y `CierreCampaniaService`/`ReporteController`.
  - Lotes anidados: `CampoService` valida cantidad/superficie y campaña activa, limpia `IdCampania`/`IdCampo` y `NestedEntitySanitizer` limpia `IdCampania` anidado; `CampaniaService` valida pertenencia de `IdCampo`; `LoteService` valida `IdCampania`; antes de persistir se limpian navegaciones no confiables (`Lote.Campo`, `Lote.Campania`, colecciones; `Campo.RegistrosClima`; `Campania.RegistrosClima/Gastos/ReporteCierreCampania`) para evitar grafos que creen campos/lotes extra.
  - `CampaniaController.Update` prevalida referencias de campo y plan antes de actualizar; la validación definitiva de cupo se repite bajo lock en `LoteService.CreateRangeAsync` (carrera residual entre prevalidación y creación documentada).
  - **Deuda multi-instancia:** el lock es por proceso; en múltiples instancias se requiere transacción/lock SQL o índice único donde aplique.
- **Onboarding:** `OnboardingService` calcula `TieneCampo`, `TieneLote`, `TieneCampania`, `TieneLabor` (cubre las 9 tablas de labor), `TieneCierreCampania`, `PasosCompletados`/`TotalPasos=5`/`Porcentaje`/`Completado`, y datos de plan/uso (`EsPlanGratuito`, límites y uso actual, `MaxPdfPorCampania`). `HomeIndexVM.Onboarding` es nullable; `HomeController` lo deja `null` si falla y la vista no muestra tarjeta vacía.
- **UI:** `Views/Home/_Onboarding.cshtml` + `wwwroot/css/onboarding.css` (self-host, versionado): tarjeta “Primeros pasos en RindeCampo” con progreso, 5 pasos enlazados (Campo → `/Campo/Index`; Lotes, Campaña y Cierre → `/Campania/Index`; Labor → `/Actividad/Index`), estado completado y bloque de Plan Gratuito con límites/uso (incluye “1 PDF de cierre por campaña”) y CTA de upgrade. Sin inline/`on*`/CDN/`@Html.Raw` con datos.

## Archivos nuevos

- Backend: `AgroForm.Business/Contracts/{IPlanLicenciaService,PlanLicenciaDto,IOnboardingService,OnboardingDto}.cs`; `AgroForm.Business/Services/{PlanLicenciaService,PlanLicenciaLock,OnboardingService}.cs`; `AgroForm.Web/Models/IndexVM/OnboardingVM.cs`; tests `AgroForm.Tests/Services/{PlanLicenciaServiceTests,PlanLicenciaLockTests,OnboardingServiceTests}.cs`; `AgroForm.Tests.Integration/PlanGratisIntegrationTests.cs`.
- Frontend: `AgroForm.Web/Views/Home/_Onboarding.cshtml`; `AgroForm.Web/wwwroot/css/onboarding.css`; tests `AgroForm.Tests.E2E/js-tests/{onboarding-view,plan-limit-ui}.test.cjs`.

## Archivos modificados

- `AgroForm.Model/Licencia.cs` (`EsPlanGratuito` `[NonUpdatable]`); `RegistroService.cs` (`EsPlanGratuito=true`).
- Servicios: `CampoService.cs`, `LoteService.cs`, `UsuarioService.cs`, `CampaniaService.cs`, `CierreCampaniaService.cs`.
- Web: `HomeController.cs`, `CampaniaController.cs`, `HomeIndexVM.cs`, `Views/Home/Index.cshtml`, `wwwroot/js/views/{campo,campania}.js`, `NestedEntitySanitizer.cs`.
- SQL: `Script SQL/{base_datos,migracion_2026_12}.sql` (columna `EsPlanGratuito` default 0 + migración idempotente; dedupe/índice único de cierre).
- Tests unitarios/integración/JS actualizados de las áreas tocadas.

## Revisión (`agroform-reviewer`)

- **1.ª pasada:** Altos: bypass por lotes anidados en `CampoService`; superficies negativas evadían 200 ha; editar licencia reseteaba `EsPlanGratuito`. Medios: concurrencia de límites; pertenencia de referencias; UI no mostraba `PLAN_LIMIT`; link de paso 2 incorrecto. Bajos: límite PDF en tarjeta; onboarding no nullable; range methods; atomicidad de `CampaniaController.Update`.
- **2.ª pasada:** Altos originales resueltos; **alto residual** por navegación `Lote.Campo` anidada (creaba campo extra) + bajos de atomicidad/null-safety. Corregidos con limpieza de navegaciones, validación de referencias previa al update y null-safety; tests unitarios/integración/JS agregados.
- **Pendientes documentados:** carrera residual de `CampaniaController.Update` (prevalidación vs creación de lotes bajo lock); lock de límites por proceso (multi-instancia requiere SQL); preview de importación no advierte límites (confirmación los aplica); sin flujo de upgrade pago en esta etapa (Fase 1); satélite/IA no tienen flag de plan aún.

## Verificación final

- `dotnet build AgroForm.sln --nologo` → **0 errores, 0 advertencias**.
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **2071/2071**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **99/99**.
- `cd AgroForm.Tests.E2E && npm run test:js` → **397/397**; `npm run typecheck` OK; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- Cobertura focalizada coverlet (517 tests): **100% líneas/ramas** en el código nuevo/modificado (`PlanLicenciaService`, `PlanLicenciaLock`, `OnboardingService`, `OnboardingVM`, `CampoService`/`LoteService`/`UsuarioService`/`CampaniaService`/`CierreCampaniaService`/`CampaniaController`/`HomeController`/`RegistroService` en los métodos tocados, `NestedEntitySanitizer` línea nueva, `Licencia`, `HomeIndexVM`); el resto sin cubrir es código preexistente.
- No se ejecutó DDL sobre bases existentes ni deploy.
