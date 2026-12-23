# Validación externa final — Fase 0 (0.1, 0.3, 0.4, 0.5, 0.6, 0.7)

- **Fecha:** 22 de diciembre de 2026
- **Validador:** agente externo independiente (contexto nuevo, solo lectura, sin participación en la implementación).
- **Alcance:** cambios de las olas técnicas de Fase 0 implementadas por el equipo (0.1, 0.3, 0.4, 0.5, 0.6, 0.7) y documentación/plan; se excluyeron de la revisión profunda los cambios concurrentes de API keys/health/global catalog/CSP self-host salvo interacción.
- **Resultado de la 1.ª pasada:** suites verdes, sin fugas críticas de tenancy/RLS ni bypass triviales en caminos principales, pero **no apto para cerrar sin correcciones**: 2 altos, 6 medios y varios bajos/cabos sueltos. Todos fueron corregidos.

## Hallazgos de la 1.ª pasada y resolución

### Altos

1. **`Clear-Site-Data` en login exitoso borraba la cola offline del mismo usuario.**  
   - Corrección: se quitó el header del login; se mantiene solo en logout. La limpieza por cambio de identidad (`idLicencia/idUsuario/idCampania`) y el logout cubren el caso de otro usuario. Test actualizado (login no agrega header, logout sí).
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
   - Corrección: `manifest.json` `start_url=/Offline/Index`; SW hace fallback de navegación offline al shell `/Offline/Index` cacheado (sin cachear páginas privadas/Datos/POST). Tests de estrategia y ejecución del SW en VM.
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

## Verificación final post-correcciones (orquestador, 22/12/2026)

- `dotnet build AgroForm.sln --nologo` → **0 errores** (rebuild completo con advertencias preexistentes de nullable/analyzers; incremental 0 advertencias).
- `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build` → **2144/2144**.
- `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build` → **100/100**.
- `cd AgroForm.Tests.E2E && npm run test:js` → **422/422**; `npm run typecheck` OK; `npx playwright test tests/security-static.spec.ts` → **6/6**.
- Cobertura focalizada de cada ola: **100% líneas/ramas** del código nuevo/modificado; cobertura unitaria global revisada por el validador (gaps solo en código preexistente/vistas Razor).
- `LandingPageTests` ampliado (SEO/`/ia/`/privacidad/robots/sitemap/llms/links).

## Deuda y pendientes que quedan (no bloqueantes de código)

- **Owner/operación (0.2/0.9):** rotación/purga de secretos históricos y key ring, staging/HTTPS/RLS/backups/restore/monitoreo, UAT con evidencia, script de consistencia SuperAdmin sobre datos reales, MFA/reset/pentest (P2), dominio/INPI/redes/WhatsApp/Resend/Search Console-Bing/revisión legal.
- **Comercial (0.8):** entrevistas, design partners, costos por tenant, precios finales y validación manual/E2E autenticada del onboarding y flujo completo.
- **Deuda técnica documentada:** comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único/transacción SQL); XLSX primera hoja sin fórmulas/estilos/fechas; KML/GeoJSON solo polígonos simples; foto opcional offline; prueba manual en celular real; lock de límites por proceso y carrera residual en `CampaniaController.Update`; flujo de pago/upgrade (Fase 1); satélite/IA sin flag de plan; preview de importación no advierte límites.
