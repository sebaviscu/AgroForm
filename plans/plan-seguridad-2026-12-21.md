# Plan de implementación — cierre de brechas de auditoría de seguridad

- **Fecha:** 21 de diciembre de 2026
- **Base:** commit `816c49a` + estado del árbol de trabajo al momento de la auditoría
- **Estado:** propuesto; parcialmente ejecutado. Ver evidencia y pendientes en `docs/seguridad/implementacion-2026-12-21.md`.
- **Actualización 22/12/2026:** implementados `/health` con `SqlConnectivityHealthCheck`, T1.2 (API keys por licencia, hash SHA-256, endpoints `/ApiKey/*` SuperAdmin, scoping de satélite/lote, rate limit por key y `/satelite/health` limitado), T2.4 (grants RLS por tabla) y ejecutado T2.2 en base local (0 inconsistencias). Resto de tareas pendientes de decisiones operativas/producto.
- **Objetivo:** cerrar los hallazgos de la auditoría de seguridad y dejar AgroForm en condiciones de exponerse a producción.
- **Alcance:** `AgroForm.Web`, `AgroForm.Business`, `AgroForm.Data`, `AgroForm.Model`, tests, scripts SQL, configuración, CI y operación.
- **Regla de salida:** no habilitar producción hasta completar la Fase 0 completa. Las fases 1 y 2 son bloqueantes para producción salvo que el Product Owner acepte por escrito el riesgo residual. La Fase 3 puede solaparse, pero no debe quedar abierta en el go-live.
- **Regla operativa:** no commitear secretos ni ejecutar DDL/DML sobre bases existentes sin autorización. Toda rotación de credenciales se coordina primero con DBA/Infraestructura y se registra sin transcribir valores.

---

## 0. Resumen y orden de ejecución

| Fase | Prioridad | Foco | Esfuerzo preliminar |
|---|---|---|---:|
| **Fase 0 — Contención** | P0 bloqueante | Rotar/purgar secretos, limpiar archivos versionados, congelar árbol | 2–4 días + ventana DBA/DevOps |
| **Fase 1 — Endurecimiento web/API** | P1 bloqueante | CSP/SRI, API keys por licencia, rate limits, CORS/hosts, lecturas sensibles, XSS residual | 5–8 días |
| **Fase 2 — Tenancy, sesión y auth** | P1/P2 | Simulación, SuperAdmin único, system scope/RLS, payloads anidados, login | 4–6 días |
| **Fase 3 — Operación y CI** | P2 | Gates de CI, key ring, auditoría, MFA/reset/sesiones | 3–5 días + backlog |

**Total preliminar:** 3–4 semanas con un desarrollador full-time, más coordinación de DBA/DevOps para rotación, historial Git y despliegue. Con dos desarrolladores, Fases 1 y 2 pueden paralelizarse después de la Fase 0. Es una estimación inicial, no un compromiso.

**Dependencias críticas:**

1. La rotación de credenciales y la limpieza del historial Git (Fase 0) deben ocurrir antes de cualquier push o nuevo despliegue. Primero se rota, después se purga.
2. El árbol de trabajo tiene cambios sin commitear en satélite/Copernicus, `AppDbContext`, tests y archivos nuevos de auditoría/tokens; hay que resolverlos o aislarlos en una rama antes de iniciar las fases 1–2 para evitar mezclar cambios y perder trazabilidad.
3. Las decisiones de producto sobre lecturas sensibles (`Licencia`, gastos/reportes para Operador) deben confirmarse antes de la tarea de matriz de autorización.
4. Los cambios de esquema (API keys por licencia, auditoría) siguen el flujo manual de `Script SQL/`: actualizar `base_datos.sql`, el script de migración y RLS; no usar migraciones EF ni ejecutar DDL sobre una base existente sin autorización.

---

## Fase 0 — Contención y secretos (P0, bloqueante)

**Criterio de salida de la fase:** ningún secreto activo en el árbol ni en el historial; credenciales viejas invalidadas; key ring rotado; árbol de trabajo controlado; build y suites base verdes.

### T0.1 — Inventario y rotación de secretos

**Responsables:** DevOps/DBA + desarrollo.  
**Archivos relacionados:** `AgroForm.Web/Properties/PublishProfiles/*.pubxml.user`, `AgroForm.Web/keys/`, `docs/ai/database.md`, `repomix-output.xml`, configuración de entorno y bóveda de secretos.

Pasos:

1. Inventariar sin imprimir valores:
   - login SQL de aplicación (`agroform_app`);
   - login SQL de sistema (`agroform_system`);
   - `Copernicus:ClientId`/`ClientSecret`;
   - `Automation:ApiKey`;
   - `DefaultConnection` y credenciales SQL de perfiles de publicación;
   - key ring de DataProtection;
   - cualquier otra credencial histórica de `appsettings*.json`.
2. Rotar **primero** fuera del repositorio:
   - crear nuevos logins o cambiar contraseñas según `docs/produccion/runbook-rotacion-secretos.md`;
   - regenerar `ClientSecret` de Copernicus y revocar el anterior;
   - generar una nueva `Automation:ApiKey` con CSPRNG;
   - generar un key ring nuevo e invalidar sesiones/cookies emitidas con el anterior.
3. Verificar la rotación:
   - credenciales viejas rechazadas;
   - login de app y sistema funcionando con las nuevas;
   - RLS sigue aplicándose (`IS_ROLEMEMBER`/pruebas de integración);
   - cookies viejas rechazadas.
4. Mover las credenciales nuevas exclusivamente a bóveda/variables de entorno (`ConnectionStrings__SQL`, `ConnectionStrings__SQLSystem`, `Copernicus__*`, `Automation__ApiKey`).
5. Eliminar o mover fuera del repo los `.pubxml.user` con credenciales y revisar que el artefacto de publicación excluya `keys/`, `logs/`, perfiles y snapshots.

**Aceptación:** ningún valor nuevo se escribe en archivos versionados; las credenciales anteriores ya no autentican.

### T0.2 — Limpieza del árbol actual

Archivos a sanear o eliminar del control de versiones:

- `repomix-output.xml`: snapshot versionado que contiene `appsettings*.json` con secretos no vacíos, cadenas SQL con contraseña y XML del key ring. Eliminarlo del árbol; no reemplazarlo por otro snapshot.
- `docs/ai/database.md`: contiene una cadena de conexión SQL con usuario/contraseña (línea 26). Reemplazar por un ejemplo redactado con placeholders; verificar que no queden otras credenciales en `docs/ai/`.
- `debug_log.txt`: salida de debug versionada sin valor de producto; eliminar del repo.
- `AgroForm.Web/keys/`: confirmar que está ignorado, fuera del publish y con ACL restringida; mover a `DataProtection__KeysPath` absoluto fuera del repo/artefacto si corresponde.
- Revisar `Script SQL/*` y documentación por si quedan credenciales de ejemplo o hashes utilizables.

**Aceptación:** búsqueda en el árbol actual sin coincidencias de credenciales reales; `git grep`/gitleaks sobre el árbol limpio sin hallazgos.

### T0.3 — Purga del historial de Git

1. Congelar pushes/PRs y hacer backup espejo del repositorio.
2. Purgar del historial completo:
   - `AgroForm.Web/keys/*`;
   - versiones históricas de `AgroForm.Web/appsettings*.json` con secretos;
   - `repomix-output.xml`;
   - `docs/ai/database.md` con credenciales;
   - cualquier otro archivo detectado por el inventario.
3. Herramienta: `git filter-repo` o BFG, con coordinación de todos los clones; forzar clones nuevos y limpiar referencias/objetos en el remoto.
4. Reemplazar el escaneo de CI `gitleaks --no-git` por escaneo full-history y verificar que falle ante hallazgos.

**Aceptación:** `gitleaks detect` sobre historial completo sin hallazgos; el equipo confirma clones nuevos; no quedan objetos accesibles con secretos.

### T0.4 — Key ring y DataProtection en operación

**Archivos:** `AgroForm.Web/Program.cs` (configuración de DataProtection), runbook de rotación/despliegue.

1. Definir `DataProtection:KeysPath` absoluto fuera del directorio de publicación y del repo.
2. Restringir ACL al usuario del app pool/servicio y respaldar el key ring como secreto.
3. Evaluar cifrado explícito del key ring (DPAPI/certificado/almacén) o documentar aceptación formal si el hosting no lo permite.
4. Hacer fallar el arranque en Production si `DataProtection:KeysPath` no está configurado o no es escribible, en lugar de continuar con claves efímeras.
5. Probar restauración/rotación del key ring y verificar que las sesiones se invalidan al rotarlo.

**Aceptación:** despliegue desde cero y reinicio conservan autenticación; pérdida/rotación del key ring invalida cookies; ACL verificada.

### T0.5 — Coordinación del árbol de trabajo

1. Revisar y commitear/estabilizar los cambios en curso de satélite/Copernicus (`SateliteController`, `SateliteService`, contratos, tests) antes de iniciar las ramas de seguridad.
2. Revisar los archivos nuevos no versionados (`AgroForm.Model/Auditoria/`, `AgroForm.Model/TokenUsuario.cs`, planes nuevos) y su impacto en tokens/autenticación/auditoría; si entran en el release, deben pasar revisión de seguridad (tokens con hash, expiración de un solo uso, rate limit y no filtrar tokens en logs).
3. Crear ramas/PRs separados por fase (`security/fase-0-secretos`, `security/fase-1-web`, etc.) y no mezclar la purga de historial con cambios funcionales.
4. Registrar línea base: `dotnet build AgroForm.sln --nologo`, tests unitarios, integración y `dotnet list package --include-transitive --vulnerable`.

**Aceptación:** árbol limpio o con ramas identificadas; línea base reproducible documentada en el ticket de release.

---

## Fase 1 — Endurecimiento web/API y autorización (P1, bloqueante)

### T1.1 — CSP, SRI y dependencias front-end fijas

**Problema:** ausencia de CSP y scripts/CSS de CDN sin SRI, algunos con `latest` o sin versión fija.

**Archivos:** `AgroForm.Web/Views/Shared/_Layout.cshtml`, `Views/Reporte/*.cshtml`, `Views/Campo/Index.cshtml`, `Views/Gasto/Index.cshtml`, componentes en `Views/Shared/Components/**`, `AgroForm.Web/Program.cs`.

Pasos:

1. Inventariar todos los recursos externos y versiones usadas.
2. Preferentemente self-hostear las librerías en `wwwroot/lib/`; si se mantiene CDN, fijar versión exacta y agregar `integrity` + `crossorigin` (eliminar `latest` y URLs sin versión fija).
3. Externalizar o preparar los scripts inline de `_Layout.cshtml`, `Home/Index.cshtml` y componentes para poder aplicar una CSP estricta.
4. Implementar CSP en `Report-Only` con `default-src 'self'`, `script-src`/`style-src` con nonces/hashes, `img-src`, `connect-src`, `frame-ancestors 'none'`; recolectar violaciones y corregirlas antes de pasar a enforcement.
5. Agregar headers complementarios (`Permissions-Policy`, `Cross-Origin-Opener-Policy` si aplica, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`) y revisar HSTS (`IncludeSubDomains`, `Preload` si aplica).
6. Agregar test estático/CI que falle si aparece un script externo sin SRI/versión fija o si se rompe la política CSP.

**Aceptación:** navegación completa con CSP enforce sin violaciones; todos los scripts externos con versión exacta/SRI o self-hosted; test de regresión verde.

### T1.2 — API keys por licencia y scoping de automatización/satélite

**Problema:** una única `Automation:ApiKey` global permite consultar/actualizar cualquier licencia si se filtra; comparación no constante; sin rate limit.

**Archivos:** `AgroForm.Web/Controllers/AutomationController.cs`, `SateliteController.cs`, `AgroForm.Business/Services/SateliteService.cs`, configuración, `Script SQL/`, tests de seguridad/satélite.

Pasos:

1. **Hotfix inmediato (ya cubierto por T0.1):** rotar la key y comparar con `CryptographicOperations.FixedTimeEquals` sobre hash; fallar el arranque en Production si la key está vacía o tiene baja entropía.
2. Diseñar almacenamiento de claves por licencia:
   - entidad/tabla de API keys con `IdLicencia`, prefijo/identificador, hash (nunca texto plano), `Activo`, expiración/rotación y últimos usos;
   - script SQL manual en `base_datos.sql` y migración incremental revisada; incluir la tabla en RLS y tests de arquitectura;
   - endpoints de administración solo SuperAdmin para crear/revocar/rotar.
3. Resolver la licencia desde la API key, no desde `idLicencia` del query string:
   - `GET /satelite/pendientes` y `POST /satelite/api/actualizar/{idLote}` validan que el lote/licencia pertenezca a la licencia de la key; si llega `idLicencia`, debe coincidir o rechazarse;
   - `AutomationController` opera solo dentro del alcance permitido por la key (actualización de cotizaciones globales si se define como permiso de sistema explícito).
4. Agregar rate limit por key/licencia y auditoría de uso (sin loggear la key).
5. Restringir/limitar `/satelite/health` o separarlo del chequeo anónimo que dispara OAuth.
6. Tests: key inválida/expirada/revocada, key de licencia A contra lote B, rotación, rate limit, comparación sin filtrar la key en logs.

**Aceptación:** ya no existe una key global que dé acceso cross-license; una key de A no lee ni actualiza datos de B; tests de integración/seguridad verdes.

### T1.3 — Rate limits, cuotas y límites de recursos

**Problema:** solo el login tiene rate limit; tiles, reportes/PDF, automatización y actualizaciones satelitales no; caché de tiles sin cuota.

**Archivos:** `AgroForm.Web/Program.cs`, controllers de satélite/reporte/automatización, `AgroForm.Business/Services/SateliteService.cs`.

Pasos:

1. Crear políticas de rate limiting nombradas y aplicarlas por endpoint:
   - login (mantener/ajustar por IP y cuenta);
   - tiles por usuario/licencia;
   - reportes/PDF por usuario/licencia;
   - automatización y actualización satelital por API key/licencia;
   - `/satelite/health` por IP.
2. Limitar parámetros costosos: rango máximo de fechas en reportes y actualizaciones, máximo de `meses` en `RegistroClima/GetDatosLluvia`, página/tamaño ya acotados revisar que sigan siéndolo.
3. Definir tope de caché de tiles en disco y limpieza programada (por antigüedad/tamaño); registrar uso y denegar cuando se alcance la cuota.
4. Configurar `IMemoryCache`/locks con tamaño o política razonable; documentar que para múltiples instancias se requiere almacén distribuido.
5. Tests: 429 esperado, validación de rangos, limpieza de caché.

**Aceptación:** endpoints costosos devuelven 429/400 ante abuso; disco/cuota controlados; test de regresión.

### T1.4 — Perímetro HTTP: hosts, CORS y headers

**Archivos:** `AgroForm.Web/appsettings*.json`, `Program.cs`, `web.config`.

Pasos:

1. Reemplazar `AllowedHosts: "*"` por dominios explícitos por ambiente; fallar cerrado en Production si queda `*`.
2. Eliminar el fallback CORS a `localhost` en Production: si `Cors:AllowedOrigins` está vacío, no permitir orígenes cruzados; si se necesita un frontend externo, configurar orígenes exactos y métodos/headers mínimos.
3. Verificar `ForwardedHeaders` según topología real (proxies conocidos, `ForwardLimit`), HTTPS/HSTS y cookies `Secure`/`HttpOnly`/`SameSite`.
4. Revisar cache de estáticos/PWA (`sw.js`, `manifest.json`, landing) para no servir versiones viejas inseguras durante un año.

**Aceptación:** pruebas con Host inválido/origen no permitido rechazadas; configuración de staging/producción revisada y documentada.

### T1.5 — Matriz de autorización de lecturas sensibles

**Archivos:** `LicenciaController.cs`, `GastoController.cs`, `ReporteController.cs`, `ConfiguracionController.cs`, tests nuevos de autorización.

Pasos:

1. Confirmar con Product Owner qué roles pueden ver:
   - licencia/contacto/pagos (`Licencia/Index`, `GetMyLicencia`);
   - costos/gastos (`Gasto/GetGatosIndex`, reportes);
   - configuración y catálogos.
2. Aplicar `ValidarAutorizacion(...)` o política declarativa a lecturas que correspondan (mínimo `Licencia` a Administrador/SuperAdmin; evaluar separar un endpoint “mi licencia sin pagos” si Operador necesita ver estado).
3. Crear tests parametrizados rol/endpoint para lecturas sensibles, además de la matriz de escrituras existente.

**Aceptación:** operador no accede a facturación/configuración si esa es la política; matriz de lecturas cubierta por tests.

### T1.6 — XSS residual y endurecimiento de vistas/JS

**Archivos:** `AgroForm.Web/wwwroot/js/layout.js`, `Views/Reporte/Cosecha.cshtml`, `Views/Reporte/Aplicaciones.cshtml`, tests de XSS.

Pasos:

1. En `layout.js`, escapar `moneda.nombre` o construir el `<option>` con `$('<option>').val(...).text(...)`; revisar todos los `.html()`/`.append()` con datos de servidor.
2. Agregar test de payload `</script><script>alert(1)</script>` para los JSON inline (`Html.Raw(Json.Serialize(...))`) y verificar que el encoder escape `<`, `>`, `&`.
3. Revisar los componentes y templates restantes con el mismo criterio; no usar `data-bs-html` con datos de usuario.
4. Mantener CSP/SRI como defensa principal (T1.1).

**Aceptación:** ningún sink dinámico conocido sin escapar; tests de payload y CSP verdes.

---

## Fase 2 — Tenancy, sesión y autenticación (P1/P2)

### T2.1 — Corregir el estado de simulación de SuperAdmin

**Archivos:** `AgroForm.Web/Controllers/SimulacionController.cs`, `AccessController.cs`, `Utilities/UserContext.cs`, tests de simulación/sesión.

Pasos:

1. Persistir siempre el estado original de `Licencia` y `Campania` (incluido vacío/null) al iniciar la simulación; usar una marca explícita de “original ausente”.
2. Al detener la simulación, restaurar o **eliminar** los claims `Licencia`/`Campania` (usar un helper que acepte `null` y quite el claim, sin dejar claims duplicados).
3. Revisar expiración de sesión/fin de simulación: si la sesión se pierde, no dejar claims simulados actuando silenciosamente; definir comportamiento y test.
4. Tests: SuperAdmin sin licencia simula licencia A, detiene y vuelve a quedar sin licencia; `isSimulating=false` y `licenciaActual=null`; no puede seguir viendo datos de A; simular B sobre A y detener restaura estado original correcto.

**Aceptación:** pruebas de ida y vuelta verdes; sin estado tenant residual tras detener simulación.

### T2.2 — Unificar la fuente de verdad de SuperAdmin

**Archivos:** `AgroForm.Model/Usuario.cs`, `AccessController.cs`, `UtilidadService.cs`, `UserContext.cs`, `AppDbContext.cs`, scripts SQL y tests.

Pasos:

1. Definir `Rol == Roles.SuperAdmin` como única fuente de verdad (o validar y exigir consistencia con `SuperAdmin`).
2. Ajustar `AccessController.Login` y `ValidarSesionAsync` para no omitir validaciones de licencia por el flag booleano si el rol no es SuperAdmin.
3. Revisar datos existentes: detectar filas con `SuperAdmin=1` y rol distinto, y viceversa; definir script de corrección/validación.
4. Tests de sesión/login para ambos casos inconsistentes; documentar la regla en ADR/seguridad.

**Aceptación:** no existe un camino donde un usuario no-SuperAdmin omita la validación de licencia por el flag; datos inconsistentes detectados y tratados.

### T2.3 — System scope: restaurar conexión y `SESSION_CONTEXT`

**Archivos:** `AgroForm.Data/Security/TenantSessionContextInterceptor.cs`, `AgroForm.Model/Tenancy/TenantScope.cs`, `Script SQL/rls_multitenancy.sql` (si aplica), tests de integración.

Pasos:

1. Rediseñar el manejo del scope de sistema para que, al finalizar el `BeginSystemScope`:
   - se restaure la connection string original o se use una conexión/contexto separado;
   - se restablezca `SESSION_CONTEXT` (`EsSistema=0`, licencia actual o `NULL`) antes de cualquier operación posterior.
2. Registrar/auditar el motivo del system scope (`motivo`) sin datos sensibles, con un identificador de operación si es posible.
3. Agregar tests de integración con la misma conexión abierta antes/durante/después del scope, operaciones dentro de transacción y reutilización de pool; verificar que nunca se ejecuta una consulta normal con `EsSistema=1`.
4. Actualizar documentación/runbook de RLS y notas operativas.

**Aceptación:** tests de scope con conexión abierta y pool verdes; no queda connection string de sistema pegada a un `DbContext` normal.

### T2.4 — Cerrar deuda de tenancy/anidación y grant RLS

**Archivos:** `BaseController.cs`, `CampaniaController.cs`, `CampoController.cs`, `AgroForm.Business/Services/{ServiceBase,LoteService,CampoService,CicloCultivoService,ActividadService}.cs`, `Script SQL/*`, tests de aislamiento.

Pasos:

1. Revisar DTOs con colecciones anidadas (`CampoVM.Lotes`, `CampaniaVM.Lotes`, actividades anidadas): aplicar whitelist/mapeo seguro recursivo o rechazar colecciones no permitidas en altas/ediciones; no confiar solo en FKs.
2. Agregar validación de pertenencia para referencias que hoy quedan fuera de FKs compuestas (`IdCicloCultivo`, cultivos/catálogos opcionales) o agregar las FKs/constraints que correspondan en una migración revisada.
3. Evaluar la deuda P1 de grants RLS por tabla (en vez de DML sobre todo `dbo`) y permisos mínimos por rol de SQL.
4. Tests: payload anidado con `IdLicencia`/`IdCampania`/`IdCicloCultivo` ajenos rechazado o ignorado sin efectos; RLS DELETE/INSERT/UPDATE seguirán cubiertos.

**Aceptación:** ningún payload anidado puede crear/modificar referencias cross-license; suite de integración ampliada verde.

### T2.5 — Endurecimiento de login, cuentas y sesiones

**Archivos:** `AccessController.cs`, `UsuarioService.cs`, `Program.cs`, configuración de caché y tests.

Pasos:

1. Revisar estrategia de lockout/rate limit: persistencia distribuida (BD o caché distribuida), ventana por cuenta + IP, respuesta progresiva/CAPTCHA si se expone Internet, evitar bloqueo trivial de cuentas ajenas y evitar crecimiento ilimitado de claves de caché.
2. Corregir enumeración por timing: verificar un hash dummy cuando el email no existe, normalizar email de forma consistente y mantener mensajes genéricos.
3. Comparación en tiempo constante para el fallback legacy HMAC y retiro progresivo si se puede migrar a PBKDF2 actual.
4. Definir política de contraseña (longitud máxima/mínima, complejidad razonable) y no loggear nunca valores.
5. Añadir cambio de contraseña/reset seguro (token de un solo uso con hash y expiración) y MFA para Administrador/SuperAdmin como entregable P2; no bloquear la Fase 0 por esto, pero dejarlo planificado antes de producción si los roles privilegiados operan por Internet.

**Aceptación:** tests de lockout, timing/email inexistente, contraseña inválida y rate limit; flujo reset/MFA definido y probado si se incorpora.

---

## Fase 3 — Operación, CI y madurez (P2)

### T3.1 — Gates de seguridad en CI

**Archivos:** `.github/workflows/ci.yml`, proyecto de tests/estáticos.

1. Cambiar gitleaks a escaneo full-history después de la purga y fijar imagen/versión (no `latest`).
2. Asegurar que el job de dependencias falle ante vulnerabilidades (verificar código de salida de `dotnet list package --vulnerable` y usar un paso explícito que aborte si hay hallazgos).
3. Fijar acciones de GitHub por SHA/tag aprobado si la política lo exige; agregar Dependabot/renovate y SAST/CodeQL.
4. Incorporar tests de CSP/SRI, autorización de lecturas, API keys y rate limits a CI.
5. Mantener E2E estático en CI; documentar ejecución E2E autenticado en staging con datos semilla, nunca producción.

**Aceptación:** CI falla ante secreto histórico, dependencia vulnerable, regresión de headers/CSP o autorización; pipeline documentado.

### T3.2 — Auditoría de acciones administrativas y observabilidad

1. Definir eventos de auditoría: login éxito/fallo, cambios de rol/estado/licencia, simulación inicio/fin, rotación/revocación de API keys, accesos denegados y system scopes.
2. Implementar almacenamiento seguro (sin secretos ni tokens) con retención y consulta restringida; alinear con los archivos nuevos de auditoría que estén en curso en el árbol.
3. Revisar logs: no incluir `ex.Message` con datos sensibles al cliente; redacción de contraseñas/secretos; rotación/retención de archivos de log y ACL.
4. Health checks: separar liveness/readiness, no exponer detalles internos; revisar `/satelite/health`.

**Aceptación:** eventos administrativos trazables y protegidos; logs sin secretos; health checks sin información sensible.

### T3.3 — Dependencias y cadena de suministro

1. Revisar `Portable.BouncyCastle 1.9.0` junto a `BouncyCastle.Cryptography 2.7.0` y `Microsoft.Extensions.Http.Polly 10.0.0-preview.3.25172.1`; retirar lo no usado o migrar a versiones estables.
2. Mantener `dotnet list package --include-transitive --vulnerable` sin hallazgos y revisar avisos de licencias.
3. Documentar inventario de dependencias externas/CDNs si no se self-hostean.

**Aceptación:** dependencias justificadas, sin vulnerabilidades conocidas ni previews injustificadas.

### T3.4 — Documentación y actualización de release

1. Actualizar `version.md` con alcance/riesgos/estado de la suite al cerrar cada release.
2. Actualizar `docs/seguridad/auditoria-2026-12.md` o crear el informe de cierre con evidencia de este plan (sin secretos).
3. Actualizar runbooks de despliegue, rotación de secretos, backup/restore y observabilidad con las nuevas variables (API keys, key ring, CSP).
4. Corregir documentación desactualizada de `docs/ai/` y `web.config`/runbook si contradicen el estado real.

**Aceptación:** documentación consistente con el código y el release; evidencia de rotación/purga registrada sin valores.

---

## 3. Matriz de pruebas a agregar

| Área | Test / verificación | Archivo sugerido |
|---|---|---|
| Secretos | Escaneo árbol + historial full-history; sin credenciales reales en `repomix`/docs | CI + `AgroForm.Tests/Security/SecretHygieneTests.cs` |
| CSP/SRI | Estático de vistas/scripts externos y cabeceras | `AgroForm.Tests/Security/WebHardeningTests.cs` |
| API keys | Inválida, expirada, revocada, licencia A vs lote B, rotación, rate limit | `AgroForm.Tests/Security/ApiKeySecurityTests.cs` + integración |
| Rate limits | 429 en tiles/reportes/automatización y validación de rangos | tests de controller/unit + integración de middleware si aplica |
| Autorización lecturas | Matriz rol/endpoint para `Licencia`, `Gasto`, `Reporte` | `AgroForm.Tests/Security/ReadAuthorizationMatrixTests.cs` |
| Simulación | Inicio/detención para SuperAdmin con y sin licencia propia | `AgroForm.Tests/Security/SimulationClaimsTests.cs` |
| SuperAdmin | Inconsistencia flag/rol y login/sesión | `AgroForm.Tests/Security/UserContextClaimsTests.cs` |
| System scope | Misma conexión abierta durante/después del scope; contexto RLS | `AgroForm.Tests.Integration/RlsTests.cs` |
| Payloads anidados | Lote/Siembra/Cosecha anidados con IDs ajenos | `AgroForm.Tests/Security/TenantIsolationTests.cs` |
| Login | Lockout, timing, email inexistente, legacy hash | `AgroForm.Tests/Security/SessionAndClaimsSecurityTests.cs` |
| XSS | Payload en `moneda.nombre`, JSON inline y sinks restantes | `AgroForm.Tests/Security/XssSourceTests.cs` |

Comandos de verificación por fase:

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --no-build
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --no-build
dotnet list AgroForm.sln package --include-transitive --vulnerable
# E2E estático
Set-Location AgroForm.Tests.E2E
npx tsc --noEmit
npx playwright test --list
```

Para la suite E2E autenticada, ejecutar solo en staging con datos semilla y credenciales de entorno; no apuntar a producción ni a bases reales.

---

## 4. Checklist de salida a producción

- [ ] Credenciales SQL/Copernicus/Automation/perfiles rotadas y verificadas; valores viejos inválidos.
- [ ] `repomix-output.xml`, `docs/ai/database.md` saneado, `debug_log.txt` y `.pubxml.user` fuera del árbol/artefacto.
- [ ] Historial Git purgado; gitleaks full-history en CI sin hallazgos.
- [ ] Key ring en ruta absoluta externa con ACL/cifrado o aceptación documentada; rotación y restore probados.
- [ ] Árbol de trabajo revisado y sin cambios de seguridad mezclados; build + unitarios + integración verdes.
- [ ] CSP en enforcement (o Report-Only con plan aceptado), SRI/versiones fijas, headers completos.
- [ ] API keys por licencia con hash, scoping, rotación, comparación constante y rate limits; una licencia no accede a otra.
- [ ] Rate limits/cuotas en login, tiles, reportes, automatización y satélite; caché de tiles con tope y limpieza.
- [ ] `AllowedHosts` y CORS cerrados por entorno; `ForwardedHeaders` verificados.
- [ ] Matriz de lectura de roles decidida y testeada; facturación/configuración solo para roles autorizados.
- [ ] Simulación de SuperAdmin restaura claims correctamente; SuperAdmin con fuente de verdad única.
- [ ] System scope restaura conexión/`SESSION_CONTEXT`; tests de integración con conexión abierta/pool verdes.
- [ ] XSS residual corregido y tests de payload verdes.
- [ ] Login: lockout distribuido/progresivo, timing corregido, política de contraseña y fallback legacy endurecido; MFA/reset definidos antes de exponer roles privilegiados.
- [ ] Auditoría administrativa y logs sin secretos; health checks sin detalles internos.
- [ ] CI con gitleaks full-history, gate de vulnerabilidades, SAST/estáticos y E2E staging documentado.
- [ ] `version.md` y runbooks actualizados; evidencia de rotación/purga registrada sin transcribir secretos.
