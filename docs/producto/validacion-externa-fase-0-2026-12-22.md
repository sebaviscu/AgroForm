# Validación externa final — Fase 0 (0.1, 0.3, 0.4, 0.5, 0.6, 0.7)

- **Fecha:** 22 de diciembre de 2026
- **Validador:** agente externo independiente (contexto nuevo, solo lectura, sin participación en la implementación).
- **Alcance:** cambios de las olas técnicas de Fase 0 implementadas por el equipo (0.1, 0.3, 0.4, 0.5, 0.6, 0.7) y documentación/plan; se excluyeron de la revisión profunda los cambios concurrentes de API keys/health/global catalog/CSP self-host salvo interacción.
- **Resultado de la 1.ª pasada:** suites verdes, sin fugas críticas de tenancy/RLS ni bypass triviales en caminos principales, pero **no apto para cerrar sin correcciones**: 2 altos, 6 medios y varios bajos/cabos sueltos. Todos fueron corregidos.
- **Resultado de la 2.ª pasada (commit `6134d88`):** correcciones confirmadas, suites verdes y **1 alto residual + 1 medio + 2 bajos**; todos corregidos en la ronda siguiente (ver sección 2.ª pasada).

## Hallazgos de la 1.ª pasada y resolución

### Altos

1. **`Clear-Site-Data` en login exitoso borraba la cola offline del mismo usuario.**  
   - Corrección: se quitó el header del login; se mantiene solo en logout. La cola del mismo usuario sobrevive al re-login; la identidad se publica en la cookie `rindecampo_offline_identity` y `layout.js`/`offline.js` limpian si cambia (ver 2.ª pasada). Test actualizado (login no agrega header, logout sí).
2. **`CampaniaController.Update` permitía cambiar `EstadosCampania`/`FechaFin`** (desfinalizar o resetear `EnCurso`→`Planificada`, anulando protecciones de campaña finalizada de 0.3/0.5/0.6).  
   - Corrección: backend preserva `EstadosCampania`/`FechaFin` persistidos al actualizar; los cambios de estado solo por `Iniciar`/`Finalizar`; `campania.js` dejó de enviar esos campos en edición. Tests de `EnCurso`/`Finalizada`/payload malicioso.

### Medios

3. **Lotes nuevos al editar una campaña no activa quedaban en la campaña activa.**  
   - Corrección: `ILoteService.CreateRangeForCampaniaAsync` valida campaña/campos y fuerza el `IdCampania` destino; `CampaniaController.Update` lo usa. Tests con dos campañas.
4. **El PDF de cierre y el resumen/PDF compartido no mostraban margen/rentabilidad con `PrecioGrano`.**  
   - Corrección: `ReporteCierreCampania` + SQL/migración con `MargenBrutoARS/USD`, `RentabilidadProyectada`, `PrecioConfigurado`, `MargenDisponible`, `MensajeMargen`; `CierreCampaniaService` calcula con precios por campaña/cultivo (sin precio/sin cosechas → aviso, costo cero → rentabilidad null); `PdfService` agrega sección **MARGEN Y RENTABILIDAD** o aviso; `ReporteCompartidoVerVM`/`Ver.cshtml`/PDF compartido muestran los mismos datos. Reportes históricos quedan con aviso hasta regenerar.
5. **Errores transitorios de DB en sync offline devolvían HTTP 400** (se marcaban error permanente en la cola).  
   - Corrección: `DATABASE_ERROR`/`SAVE_FAILED`/timeout se mapean a **503** en endpoints idempotentes; validaciones siguen 400. Tests.
6. **PWA instalada no abría offline (`start_url: "/"` y SW solo con fallback a `/Offline/Index`).**  
   - Corrección: `manifest.json` `start_url=/Offline/Index`; SW hace fallback de navegación offline al shell `/Offline/Index` cacheado (sin cachear páginas privadas/Datos/POST). Tests de estrategia y ejecución del SW en VM. En la 2.ª pasada se ajustó `start_url` a `/Home/Index` manteniendo el fallback y agregando enlace “Volver al panel”.
7. **Marca del asesor disponible en Plan Gratuito** (contradice landing/estrategia).  
   - Corrección: `MarcaAsesorService` bloquea escritura con `PLAN_LIMIT` y lectura vacía/404 en plan gratuito; `CierreCampaniaService`/`ReporteCompartidoService` ignoran marca si `EsPlanGratuito`; `MarcaAsesorController` Index/Get/Logo solo Administrador/SuperAdmin; menú condicionado por rol; onboarding indica “sin marca propia”.
8. **SEO/GEO desactualizado y `/ia` faltante.**  
   - Corrección: nueva página `/ia/` con schema.org y resumen veraz; `llms.txt` actualizado (offline PWA, precio/margen, cierre compartible disponibles en beta; límites del plan gratuito; fecha 22/12); landing actualizada (offline en beta, WhatsApp/IA en desarrollo, sin promesa de rentabilidad en comparativa, features/FAQ/JSON-LD); `sitemap.xml` con `/ia/`; `robots.txt` OK; tests estáticos `landing-seo.test.cjs` y `LandingPageTests` ampliado.

### Bajos

9. **XLSX: límite de descompresión confiaba en el header ZIP.** Corregido con lectura de stream contando bytes reales hasta el tope (`MaxBytes*20`) + `XmlReaderSettings.MaxCharactersInDocument`, DTD prohibido, en hoja/sharedStrings/workbook/rels; tests de header falso.
10. **Campañas `Cancelada` permitidas en PrecioGrano/Importación.** Rechazadas con `CAMPAIGN_CANCELLED`/validación unificada; tests.
11. **`IdCicloCultivo` único en quick-add multi-lote.** Rechazado en multi-lote; resolución de ciclo por lote; tests.
12. **UI de reporte mostraba “Sin precio” también con costo cero/sin cosecha.** Distingue `margenDisponible=false` (“Sin precio”), `true` con valor null (“No calculable”) y muestra `mensajeMargen` escapado; test JS.
13. **Importación no seteaba `Campo.CoordenadasPoligono`.** Ahora guarda el JSON de vértices `{lat,lng}` compatible con mapas para campos nuevos con polígono; tests unitarios/integración.
14. **MarcaAsesor lectura accesible a Operador / enlace visible.** Restringido a Administrador/SuperAdmin y menú condicionado.
15. **`PdfService` usaba `DateTime.Now`.** Reemplazado por `TimeHelper.GetArgentinaTime()`.
16. **N+1 de ciclos activos en `/Offline/Datos`.** Nueva consulta única `ObtenerCiclosActivosAsync` y mapeo por lote.
17. **Fecha offline cacheada podía quedar vieja.** `fechaServidor` solo con bootstrap fresco; con caché se usa fecha Argentina local.
18. **Cola offline no filtraba por identidad tras mutaciones.** Se aplica `filtrarColaPorIdentidad` antes de renderizar.
19. **URL base por defecto localhost en links compartidos.** `App:PublicBaseUrl` obligatoria y absoluta; si falta/inválida devuelve `CONFIGURATION_ERROR` sin persistir.
20. **Inconsistencias documentales** (advertencias de build preexistentes, `esDolarDefault`, `/ia`, “sin commit” histórico): corregidas en plan/hoja de ruta/`version.md` y docs.

## 2.ª pasada de validación (22/12/2026, commit `6134d88`)

La 2.ª pasada confirmó las correcciones anteriores y detectó residuales:

- **Alto — fuga de datos offline entre cuentas al iniciar sesión sin logout y abrir `/Offline/Index` sin conexión o con error transitorio:** al no enviarse `Clear-Site-Data` en login, un segundo usuario podía ver el bootstrap/cola cacheados del anterior si abría la vista offline antes de un `/Offline/Datos` exitoso.
  - **Corrección:** `OfflineIdentityCookie` (`rindecampo_offline_identity=licencia.usuario.campania`, sin secreto, `HttpOnly=false`, `Secure`, `SameSite=Lax`, 30 días) fijada por `AccessController.Login`, `OfflineController.Index` (identidad efectiva vía `IUserContext`) y `OfflineController.Datos`, y eliminada en `Logout`. `_Layout` expone la identidad efectiva en `data-*`; `layout.js` actualiza la cookie y limpia localStorage/IndexedDB/cachés/SW si difiere de la almacenada. `offline.js` valida el bootstrap contra la cookie actual: sin identidad actual no usa el caché (fail-closed, conserva la cola); si es otra identidad limpia todo y no muestra datos, incluso ante 5xx. La cola del mismo usuario sobrevive al re-login. Tests de cookie/identidad, re-login de otra cuenta, 5xx y limpieza.
- **Medio — la PWA instalada abría siempre `/Offline/Index` y no tenía navegación al panel:**
  - **Corrección:** `manifest.json` `start_url=/Home/Index` manteniendo el fallback offline del SW al shell `/Offline/Index` cacheado; la vista offline agrega enlace **Volver al panel** (`/Home/Index`). Test de manifest/vista y SW.
- **Bajos:** comentarios/documentación desactualizados sobre limpieza en login corregidos; `CierreCampaniaService.ObtenerMarcaAsesorAsync` filtra explícitamente por `IdLicencia` y falla cerrado si la licencia no existe o es gratuita; `MarcaAsesorService.EsPlanGratuitoAsync` trata licencia inexistente como plan gratuito. Tests de ambos servicios.

## 3.ª pasada de validación (22/12/2026, commit `e117a87`)

- **Veredicto: Apto para cerrar — cierre técnico de Fase 0.** Los 4 residuales de la 2.ª pasada quedaron resueltos y no se encontraron regresiones ni bloqueantes nuevos en tenancy, seguridad, CSRF, XSS, CSP, EF Core o SQL. Quedan solo observaciones menores no bloqueantes y los pendientes exclusivos del owner/operación.
- **Verificación real del validador:** build **0 errores** (145 advertencias preexistentes de nullable/analyzers, sin advertencias nuevas en archivos nuevos); unitarios **2162/2162**; integración SQL/RLS **100/100**; JS **435/435**; typecheck OK; `test:list` 19 tests/4 archivos; `security-static.spec.ts` **6/6**.
- **Cobertura:** `OfflineIdentityCookie` 48/48 líneas y 30/30 ramas (100%); líneas nuevas de `AccessController` 100%; `CierreCampaniaService.ObtenerMarcaAsesorAsync` y `MarcaAsesorService.EsPlanGratuitoAsync` 100%; `OfflineController` 110/110 líneas y 97% ramas (única rama defensiva: null-conditional de `HttpContext`, corregida luego en limpieza post-validación); `offline.js` 100% líneas/ramas/funciones; código nuevo de `layout.js` cubierto (el 54,32% global corresponde a funciones preexistentes).
- **Observaciones menores atendidas:** comentario de `layout.js` corregido (fail-closed sin cookie); null-conditional redundante de `HttpContext` eliminado en `OfflineController.ActualizarCookieIdentidadOffline` (cobertura 100% líneas/ramas verificada con `OfflineControllerTests`); comentario de identidad incompleta en `layout.js` aclarado; se mantiene el comportamiento previo con `IdLicencia` nulo en `MarcaAsesorService` (test explícito, no alcanzable por HTTP sin licencia).
- **Pendientes exclusivos del owner:** 0.1 externo (dominio/INPI/redes/WhatsApp-Resend/Search Console-Bing/revisión legal), 0.2 operación/UAT (secretos/historial/key ring, staging/backups/monitoreo, UAT, SuperAdmin real, MFA/reset/pentest), 0.8 comercial (entrevistas/design partners/costos/precios/validación manual) y 0.9 gate (deploy, UAT firmada, 5 design partners, 3 PDFs compartidos, 10 entrevistas, 3 hipótesis de precio, carga <60 s, go/no-go).

## Verificación final post-correcciones (orquestador, 22/12/2026)

- `dotnet build AgroForm.sln --nologo` → **0 errores** (rebuild completo con advertencias preexistentes de nullable/analyzers; incremental 0 advertencias).
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **2162/2162**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **100/100**.
- `cd AgroForm.Tests.E2E && npm run test:js` → **435/435**; `npm run typecheck` OK; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- Cobertura focalizada de cada ola: **100% líneas/ramas** del código nuevo/modificado; cobertura Node **100% líneas/ramas/funciones** de `offline.js` y del código nuevo de `layout.js`; cobertura unitaria global revisada por el validador (gaps solo en código preexistente/vistas Razor).
- `LandingPageTests` ampliado (SEO/`/ia/`/privacidad/robots/sitemap/llms/links).
- `OfflineIdentityCookieTests` nuevo; tests de `AccessController`, `OfflineController`, `MarcaAsesorService` y `CierreCampaniaService` ampliados.

## Deuda y pendientes que quedan (no bloqueantes de código)

- **Owner/operación (0.2/0.9):** rotación/purga de secretos históricos y key ring, staging/HTTPS/RLS/backups/restore/monitoreo, UAT con evidencia, script de consistencia SuperAdmin sobre datos reales, MFA/reset/pentest (P2), dominio/INPI/redes/WhatsApp/Resend/Search Console-Bing/revisión legal.
- **Comercial (0.8):** entrevistas, design partners, costos por tenant, precios finales y validación manual/E2E autenticada del onboarding y flujo completo.
- **Deuda técnica documentada:** comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único/transacción SQL); XLSX primera hoja sin fórmulas/estilos/fechas; KML/GeoJSON solo polígonos simples; foto opcional offline; prueba manual en celular real; lock de límites por proceso y carrera residual en `CampaniaController.Update`; flujo de pago/upgrade (Fase 1); satélite/IA sin flag de plan; preview de importación no advierte límites.
