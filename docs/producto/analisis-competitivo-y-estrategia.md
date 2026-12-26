# Análisis competitivo y estrategia de producto — RindeCampo

- **Fecha:** 21 de diciembre de 2026
- **Producto:** actualmente `AgroForm` en el repositorio; nombre comercial elegido: **RindeCampo**.
- **Mercado objetivo inicial:** Argentina (productores chicos/medianos, asesores independientes, agronomías, contratistas y rentistas).
- **Expansión futura:** ganadería, recién cuando el producto agrícola esté estable y validado comercialmente.
- **Documento hermano:** `docs/producto/hoja-de-ruta.md` (plan de ejecución por fases, gates y KPIs).

> **Nota sobre datos dinámicos:** precios, funcionalidades y sitios de competidores fueron relevados el 21/12/2026 y cambian rápido. Antes de una decisión comercial o de inversión, verificar la fuente original (enlaces en la sección 12). Las notas de "no declarado" significan que no se encontró información pública; no implican que la función no exista en un plan superior.

> **Actualización 24/12/2026:** el estado actual de RindeCampo, la tabla de fases y las brechas competitivas priorizadas (tras Fase 0 y Fase 1) están en `docs/producto/estado-y-brechas-2026-12-24.md`. Las secciones 2.2, 4 (fila "AgroForm (hoy)"), 6 y 7 de este documento son la foto del 21/12/2026 y quedaron parcialmente superadas por Fase 0 y Fase 1. **Plan operativo de paridad Fase 2 (25/12/2026):** `plans/plan-fase-2-2026-12-25.md`.

> **Nota sobre documentos previos:** `plans/landing-page-plan.md` usa la marca "AgroLab", menciona un módulo Ganadero y precios sin validar. Queda **desactualizado** frente a este documento y a la hoja de ruta; debe reemplazarse o reescribirse cuando se construya la landing de RindeCampo.

---

## 1. Resumen ejecutivo

1. **Hay mercado en Argentina**, pero no para "otro sistema de gestión agrícola genérico". El hueco está en **registrar labores de forma simple y cerrar la campaña con un informe claro**, apuntando a asesores y productores chicos/medianos con precio transparente.
2. **El competidor real sigue siendo Excel + WhatsApp + cuaderno + el asesor**. El objetivo es quitar ese hábito, no solo ganarle a otro SaaS.
3. El mercado se organiza en tres capas:
   - **ERPs / gestión integral:** Albor, SIMA, Agrobit, Diario de Campo, Ñandú, AgerSoft/AgerCampo, AgroCore, AgroPAI, Agros, Physis, Softland, GDS Simple.
   - **Agricultura de precisión / satélite / maquinaria:** Auravant, Climate FieldView (Bayer), GeoAgro 360, SIMA GIS, xFarm/EOS/Taranis.
   - **Cuaderno de campo / monitoreo / WhatsApp-first:** Surco, Potrerito, FIELD notebook, SIMA Lite, Albor App Cultivos, AgerCampo, Ñandú.
4. **La captura por WhatsApp/voz/foto y el modo offline ya son "table stakes"** (condición mínima de entrada), no un diferencial. AgroForm hoy no las tiene.
5. **El activo real de AgroForm** es la profundidad del modelo de labores (siembra, pulverización con producto/dosis/condiciones, fertilización, cosecha con humedad/rinde, riego, monitoreo con fenología, análisis de suelo, acopio silobolsa/silo/planta externa), los costos en ARS/USD, los reportes (campo, comparativa, cosecha, aplicaciones) y el **cierre de campaña en PDF**, más una base multi-tenant seria (licencia, roles, RLS en SQL Server, auditoría, 609 tests unitarios + 18 de integración).
6. **AgroForm todavía no está listo para competir en la calle:** `version.md` lo declara candidato y no desplegable hasta completar UAT y rotar/purgar secretos y key ring. Tampoco tiene landing pública, precio, app móvil/offline, stock/inventario, margen real configurable ni integraciones de maquinaria/ARCA.
7. **La marca actual es un problema crítico:** la UI, PDFs, mails y manifest dicen **"AgroLab"**; el repo/documentación dicen **"AgroForm"**. Ambos nombres colisionan con terceros y dominios ya tomados. Se decidió avanzar con **RindeCampo** (pendiente de verificación formal en NIC.ar, INPI y redes).
8. **Modelo comercial recomendado:** plan gratuito acotado ("Campo Único": 1 campo con límite de hectáreas/lotes, 1 usuario, labores básicas y un PDF de cierre por campaña) + plan pago con campos/usuarios ilimitados bajo **uso razonable**, más un plan Asesor/Empresa. **No prometer "ilimitado" en costos variables** (satélite, IA, WhatsApp, almacenamiento): usar cupos o add-ons.
9. **Ventana comercial:** el lanzamiento comercial fuerte debe coincidir con la **pre-siembra de la campaña 2027/28 (abril–julio de 2027)**. Hasta entonces: beta con design partners, cierre de campaña fina 2026/27 como gancho y cierre de brechas de producto.
10. **Ganadería:** se suma **después** de completar y estabilizar lo agrícola. Hay competidores fuertes en ganadería (Diario de Campo, Ñandú, Potrerito, Tambero, GanaderiAPP, Vacuno, MiCampoDigital, ProCampo.ar), por lo que conviene entrar con un MVP acotado (rodeo, potreros, movimientos, sanidad, reproducción, pesajes) reutilizando el mapa de campos/lotes y el multi-tenant, no como un ERP ganadero completo de entrada.

---

## 2. Punto de partida: qué es AgroForm hoy

### 2.1 Lo que ya tiene

- **Estructura:** campos (con ubicación, coordenadas y polígono), lotes, campañas (con estados), ciclos de cultivo, cultivos, variedades y estados fenológicos.
- **Labores:** siembra, pulverización (producto agroquímico, dosis, volumen, condiciones climáticas), fertilización (nutriente, tipo, método, dosis, cantidad), cosecha (rendimiento, humedad, superficie cosechada), riego, monitoreo (tipo, estado fenológico), análisis de suelo (pH, materia orgánica, N, P, K, conductividad eléctrica, CIC, textura, laboratorio), acopio (silobolsa con longitud/diámetro/fecha de embolsado; silo con aireación/temperatura; planta externa con empresa/contrato/tarifa) y otras labores.
- **Economía:** costos por labor y gastos por categoría en ARS y USD, con cotización del dólar; selector de moneda.
- **Clima:** registros manuales + integración Open-Meteo; lluvia y eventos extremos en el reporte de cierre.
- **Satélite:** proxy server-side a Copernicus/Sentinel, tiles cacheados e índices satelitales por lote/campo (últimos 90 días), actualización vía endpoint de automatización (n8n/API key).
- **Reportes:** integral por campo, comparativa entre campos (superficie, cultivo, costo total, costo/ha, rendimiento, rentabilidad, labores, alertas), rendimiento de cosecha, aplicaciones (con consumo de insumos agrupado por producto) y **cierre de campaña en PDF** (costos por tipo de labor, gastos por categoría, lluvias por mes y eventos extremos, resúmenes por cultivo/campo/lote).
- **Seguridad / multi-tenancy:** licencia como tenant, roles Administrador/Operador/SuperAdmin, simulación de licencia, query filters fail-closed, write guard, RLS en SQL Server con `SESSION_CONTEXT`, auditoría, rate limit, lockout, CSRF, tests de seguridad y arquitectura.
- **Calidad:** 609 tests unitarios verdes y 18 de integración en la versión candidata 1.0.0-multitenancy.

### 2.2 Brechas actuales relevantes para competir

| Brecha | Impacto competitivo |
|---|---|
| No desplegable: UAT pendiente, rotación/purga de secretos históricos y key ring (P0.1 de la auditoría) | Bloquea cualquier lanzamiento, incluso beta paga |
| Marca partida AgroLab/AgroForm y nombres tomados | SEO/GEO imposible; confusión de marca; riesgo legal |
| Sin app móvil/offline real ni captura por WhatsApp/audio/foto/IA | Es lo que hoy ofrecen Surco, Potrerito, AgerCampo, Ñandú, SIMA Lite, FIELD notebook |
| Sin stock/inventario de insumos ni compras/remitos | Solo hay análisis de consumo en reportes; no descuenta existencias |
| Margen con precio fijo hardcodeado (250.000 ARS/t y 250 USD/t) | No se puede vender "margen" ni "rentabilidad" con seriedad; falta precio configurable o pizarra BCR |
| Sin ingresos/ventas ni comercialización de granos | El cierre es de costos, no de resultado económico completo |
| Sin integraciones de maquinaria (John Deere Operations Center, FieldView) | No se importan mapas de siembra/cosecha/aplicación ni rindes |
| Sin ARCA/facturación ni contabilidad | No apto para quien busca ERP; sí para exportar al contador si se agrega |
| Sin ganadería | Fuera de alcance inicial; fase futura |
| Satélite básico (índices/tiles), sin ambientes, prescripciones ni mapas de rinde | No competir de frente con Auravant/FieldView/GeoAgro; usar como soporte |
| Sin landing, SEO, precios, casos, canal comercial | No hay adquisición |
| UX probablemente desktop-first y formularios densos | El encargado/asesor necesita cargar en 2 toques desde el celular |

---

## 3. Mapa competitivo argentino

### 3.1 Capa 1 — Gestión integral / ERP agro

- **Albor Campo (Albor Agro, Mar del Plata, +30 años)**
  - **Tiene:** +8 M ha gestionadas y +3 M cabezas declaradas; órdenes de trabajo agrícolas y ganaderas, márgenes brutos, costos e informes de cierre de campaña, comercialización de granos, stock de insumos, cosecha, app móvil offline (Albor App Cultivos), integraciones con SIMA, PUMA, Plika, Corvus, Sueldos Net; es la tecnología detrás de **Aapresid Conecta**. Soluciones para agricultura, ganadería, tambo, maquinaria y fletes.
  - **Hueco:** implementación y precio "a consultar"; propuesta amplia y pesada para productor chico; no es WhatsApp-first.
  - **Precio:** a consultar / demo.

- **SIMA (Rosario, 2015)**
  - **Tiene:** planificación, siembra, labores, cosecha, monitoreo, clima, GIS e imágenes NDVI, prescripciones, control de malezas/plagas/enfermedades, órdenes de aplicación, control de stand, insumos/depósitos, integración con **Finnegans** (órdenes globales, padrones), IA **SAVIA** (consulta y ejecución en lenguaje natural, texto o voz), reportes. **SIMA Lite** para asesores independientes: hasta 3.000/6.500 ha, monitoreo offline, informes PDF por WhatsApp o link, planificación y seguimiento de órdenes, feed de novedades.
  - **Hueco:** precios no públicos (Lite Base/Plus/Max por WhatsApp); producto tradicional orientado a empresas/asesorías grandes; la versión Lite compite directo en el segmento asesor.
  - **Precio:** a consultar. SIMA Lite por WhatsApp.

- **Agrobit (+30 años)**
  - **Tiene:** gestión agrícola-ganadera, márgenes, resultado de empresa, maquinaria, stocks, cuentas y subcuentas, integración SAP, programas de sustentabilidad/trazabilidad con cooperativas, planificación de campañas y órdenes de trabajo; app **iAgro** de DSS (clima, ventanas de pulverización, predicción de enfermedades) con precios públicos: Free €0, Basic €120/año, Farmer €250/año, Professional €390/año, Enterprise €790/año.
  - **Hueco:** software tradicional con implementación acompañada; el ERP se cotiza; no es self-service para productor chico.

- **Diario de Campo (Sensor Agro, Buenos Aires)**
  - **Tiene:** plano del campo en imagen satelital o dron, agricultura (campañas, labores, riego, maquinaria, costo por campaña/ha), ganadería (rodeo animal por animal, caravanas electrónicas, SENASA), stock, administración/contabilidad, sueldos rurales, lectura de comprobantes con IA y verificación ARCA, app **Modo Campo offline** (mapa sin señal, carga en dos toques, voz), drones con **Baqueano** (ortomosaicos), normas CREA, multiempresa.
  - **Hueco:** propuesta muy amplia y administrativa; precio a consultar; para un productor chico puede ser demasiado sistema.

- **Ñandú Gestión Agro**
  - **Tiene:** 15 módulos y +25 reportes; carga por WhatsApp (texto/audio), hacienda (stock, potreros, pesadas, nacimientos, mortandad), agricultura (partes diarios, siembras, aplicaciones, cosecha, cultivos por lote y campaña, historial de rindes), compras/ventas/remitos/cuentas corrientes, IVA y Libro IVA Digital ARCA, satélite (índice verde, humedad, suelo), alertas de inconsistencias, datos exportables.
  - **Hueco:** precio en dólares y contrato mínimo de 12 meses (US$167/mes estándar: 2 campos, 1 CUIT, 5 usuarios WhatsApp); enfoque amplio agrícola-ganadero-administrativo.
  - **Precio:** US$167/mes estándar (12 meses); campo extra US$10/mes, CUIT extra US$10/mes, +5 usuarios US$30/mes.

- **AgerCampo (AgerSoft, Rosario, desde 1989)**
  - **Tiene:** labores por audio de WhatsApp (descuenta insumos), lotes en mapa satelital, clima y lluvias automáticos, plagas/malezas por foto con IA, stock de insumos/galpón/silos, lectura IA de Formularios 1116 y liquidaciones de granos, cuenta corriente de cereal, margen por lote y cultivo; usuarios ilimitados; conexión ARCA/Web Services; ecosistema ERP (AgerGanadera, AgerGrano con carta de porte y balanza, AgerLogística, AgerERP, AgerSueldos, etc.).
  - **Hueco:** enfoque ERP/administrativo-contable; UX de sistema tradicional; precio por demo.
  - **Precio:** a consultar / demo.

- **AgroCore (Argentina)**
  - **Tiene:** campañas y presupuesto, insumos y labores por lote/campaña con costos reales y rinde/ha, presupuesto vs. ejecutado, stock de insumos con trazabilidad, facturación electrónica ARCA, cuentas corrientes, exportación para contador, multimoneda (ARS, USD, kg de novillo), cotizaciones BCR en vivo, multiempresa/multiusuario, nube o servidor propio.
  - **Hueco:** más administrativo-financiero; sin captura de campo/WhatsApp/offline declarada; sin ganadería.

- **AgroPAI (Argentina, beta cerrada por invitación)**
  - **Tiene:** planificación de campaña por establecimiento/lote, presupuesto vs. real, costo/ha por categoría, margen neto, margen de seguridad, flete al puerto, cash flow, siembras asociadas/aparcerías con reparto de costos y cosecha por socio, stock y remitos por depósito, mapa con depósitos/puertos, mercado (MATba-ROFEX, dólar, euro), roles/permisos, multiempresa, historial de cambios.
  - **Hueco:** beta por invitación, sin ganadería, sin móvil/offline/WhatsApp declarado, sin facturación ARCA.

- **Otros:** Agros.ar (ERP/CRM agropecuario argentino, módulos de agricultura, ganadería, CRM, precios de referencia), Physis (ERP agropecuario), Softland Agroindustrias (ERP con agenda de labores, costos por lote, app offline), Tango/Odoo (genéricos, sin módulo agro nativo), GDS Simple Agropecuarias (**ARS 25.000/mes**, web simple para campañas, labores, insumos, rindes y margen bruto).

### 3.2 Capa 2 — Agricultura de precisión / satélite / maquinaria

- **Auravant (Argentina)**
  - **Tiene:** monitoreo satelital, imágenes HD 3×3 m, índices, clima, lluvias, sensores, planificación de campañas, prescripciones, reportes automáticos, margen bruto por ambientes (costos de labores, rendimientos), app móvil con monitoreo offline, **API para desarrolladores**, ISO 27001; ~5,2 M ha monitoreadas; plan gratuito hasta 1.000 ha; planes pagos (App Store: Gestión 1000 ha ~US$24,99/mes; Profesional Full 1000 ha ~US$64,99/mes; cobro en USD/EUR).
  - **Hueco:** no es un ERP de labores/costos administrativos ni de cierre contable; el reporte económico es de márgenes por ambientes, no un cierre formal para terceros.
  - **Precio:** gratis hasta 1.000 ha; pagos desde ~US$25/mes (verificar vigencia).

- **Climate FieldView (Bayer)**
  - **Tiene:** recolección de datos de maquinaria, mapeo en tiempo real (Cab App iOS), monitoreo con imágenes satelitales, prescripciones (manuales, semillas, importar/editar/exportar), reportes, campaña tras campaña, análisis de operación, integraciones con John Deere Operations Center y otras marcas; plan Basic gratuito; **Prime US$299/año, Plus US$599/año, Premium US$999/año**; hardware FieldView Drive 2.0 US$499 y Combo Cabina 2.0 US$2.229.
  - **Hueco:** no gestiona costos/márgenes administrativos ni labores manuales; el máximo valor requiere hardware y maquinaria compatible.

- **GeoAgro 360 / GeoAgro Field (GeoAgro by TEK)**
  - **Tiene:** plataforma 360 con monitoreo satelital, mapas de labores y rinde, importación desde John Deere Operations Center, envío de prescripciones a FieldView, reportes de calidad de siembra/aplicación, reportes de rendimiento por área para cierre de campaña, app **GeoAgro Field** (mayo 2026) para recorridas georreferenciadas, áreas de labranza, ensayos.
  - **Hueco:** foco en precisión/mapas; gestión económica/administrativa completa no declarada; precio a consultar.

- **Internacionales / adyacentes:** xFarm (cuaderno de campo con WhatsApp, planificación de cultivos, documentación, foco UE), EOS Data Analytics, Taranis, OkCampo, Agropulse y Agricolum (España/UE, foco cuaderno de explotación/CUE; poca adaptación argentina).

### 3.3 Capa 3 — Cuaderno de campo / monitoreo / WhatsApp-first

- **FIELD notebook (ILC Agricultura, Argentina)**
  - **Tiene:** recorridas georreferenciadas por lote con fotos, audios y videos; GPS que detecta el lote; funciona **sin señal** (PWA instalable, Android/iPhone/PC); NDVI Sentinel-2 del lote; informes PDF con marca, fotos y firma + Excel; **orden de trabajo** con productos, tecnología de aplicación, condiciones, Delta T y croquis numerado; equipos/permisos (asesores, monitoreadores, productores solo lectura); estado de lotes por días desde última recorrida; importación KML/KMZ/Shapefile.
  - **Hueco:** no es gestión económica/costos/cierre de campaña; es la herramienta del asesor/monitoreador.
  - **Precio:** gratis y sin límites hasta el 31/12/2026 (beta).

- **Surco (Argentina, WhatsApp-first)**
  - **Tiene:** "tu agrónomo digital": registro por WhatsApp (texto, audio, foto), panel web, pendientes y recordatorios, alertas de clima/heladas por WhatsApp (MET Norway), ventana de aplicación, historial, stock de insumos, lluvia vs. estimación NASA, NDVI Pro, costo/ha, margen y rinde de indiferencia, PDFs; 30 días de Pro completo al entrar.
  - **Hueco:** producto joven, foco productor chico/operativo; cierre económico menos profundo que un cierre de campaña formal; sin app nativa.
  - **Precio:** Gratis (1 campo, 15 audios/mes, 5 PDFs/mes, 3 análisis de plagas/mes); **Pro US$25 + IVA/mes** (3 campos, 5 colaboradores, stock, órdenes, alertas, NDVI Pro, 50 audios/mes, 25 análisis, 15 PDFs/mes); A Medida.

- **Potrerito (Argentina)**
  - **Tiene:** asistente por WhatsApp y web (texto/audio/foto/PDF), 73 productores y 23.200 ha declaradas; rendimiento estimado con Sentinel-2 + clima calibrado INTA que se recalibra con cosecha real; agua útil; ventanas de pulverización (viento, ΔT, lluvia); ambientes y prescripción; stock con catálogo SENASA; órdenes de trabajo para contratistas sin usuario; panel de aplicadores/drones (XAG); lotes y campañas con presupuesto; márgenes; hacienda (tropas, reproducción, sanidad, alimentación); viñedos/frutales/forestal; compras/proveedores/finanzas; cotizaciones BCR, Cañuelas, dólar oficial/blue/MEP; integración John Deere y XAG; importación de Excel con IA; 2FA; 14 días de prueba con tarjeta.
  - **Hueco:** ambición muy amplia, profundidad variable por módulo; cierre de campaña/contable no es el eje; precio cargado dinámicamente.

- **SIMA Lite / Albor App Cultivos / AgerCampo / Ñandú:** también compiten en captura móvil/WhatsApp (ver capa 1).

### 3.4 Capa 4 — Datos, benchmarking y comunidad

- **CREA DAT (CREA):** plataforma colaborativa de datos agrícolas, benchmarking de rindes y manejos (ej.: 60 variedades de trigo), integración con John Deere Operations Center, vinculación con universidades/INTA/CONICET; no es un SaaS de operación diaria, pero marca el estándar de comparación entre productores.
- **Aapresid Conecta:** plataforma para socios Aapresid/SRA, con respaldo tecnológico de **Albor** (órdenes de trabajo, márgenes, reportes, intercambio de datos).
- **Agrofy:** marketplace + Agrofy News + ecosistema; no compite en gestión de labores, pero es el jugador con mayor SEO/tráfico del agro argentino y un posible canal/partner.
- **Otros:** Inteliagro (inteligencia comercial agrícola), AgroInfinito (Bolsa de Cereales de Bahía Blanca), Tambero / GanaderiAPP / Vacuno / MiCampoDigital / ProCampo.ar (ganadería, adyacentes), AGRI (Chile, modular, offline, integración SII; referencia regional no argentina).

### 3.5 El competidor real

**Excel + cuaderno + WhatsApp + el asesor/contador.** La mayoría de los productores chicos y medianos todavía trabaja así. El desafío es quitarle ese hábito, no solo ganarle a otro SaaS.

---

## 4. Matriz rápida de capacidades

Referencias: **Sí** = declarado públicamente; **Parcial** = limitado o solo en planes superiores; **No decl.** = no declarado públicamente; **No** = no es su foco.

| Jugador | Labores | Costos / margen | Cierre / informes | Móvil / offline / WhatsApp | Stock insumos | Satélite / clima | ARCA / contable | Ganadería |
|---|---|---|---|---|---|---|---|---|
| **AgroForm (hoy)** | Sí | Parcial (margen con precio fijo) | Sí (PDF cierre) | No | Parcial (consumo, sin inventario) | Sí | No | No |
| **SIMA / SIMA Lite** | Sí | Sí | Sí | Sí | Sí | Sí | Parcial (vía Finnegans) | No decl. |
| **Albor Campo** | Sí | Sí | Sí | Sí (offline) | Sí | Parcial (integraciones) | Sí | Sí |
| **Agrobit** | Sí | Sí | Sí | Parcial (app iAgro) | Sí | Sí (DSS/clima) | Sí (ERP/SAP) | Sí |
| **Diario de Campo** | Sí | Sí | Sí | Sí (offline) | Sí | Parcial | Sí | Sí |
| **Ñandú** | Sí | Sí | Sí | Sí (WhatsApp) | Sí | Sí | Sí (IVA/ARCA) | Sí |
| **AgerCampo** | Sí | Sí | Parcial/Sí | Sí (WhatsApp audio) | Sí | Sí | Sí (ARCA, 1116) | Sí (grupo) |
| **Surco** | Sí | Sí | Sí (PDF) | Sí (WhatsApp) | Sí | Sí | No | No decl. |
| **Potrerito** | Sí | Sí | Sí | Sí (WhatsApp) | Sí | Sí | No decl. | Sí |
| **AgroPAI** | Sí (plan) | Sí | Parcial | No decl. | Sí | Parcial | No | No |
| **AgroCore** | Sí | Sí | Parcial/Sí | No decl. | Sí | Parcial (BCR) | Sí (ARCA) | No |
| **Auravant** | Parcial | Sí (margen por ambientes) | Sí | Sí (app offline) | No | Sí | No | No |
| **FieldView** | Sí (maquinaria) | No | Sí | Parcial | No | Sí | No | No |
| **GeoAgro 360** | Sí (mapas) | No decl. | Sí | Parcial | No | Sí | No | No |
| **FIELD notebook** | Sí (monitoreo) | No | Sí (PDF/Excel) | Sí (offline) | No | Sí (NDVI) | No | No |

### Lectura competitiva

- Casi nadie es fuerte **al mismo tiempo** en: (a) captura ultra simple en el campo, (b) profundidad de labores/costos y (c) un **cierre de campaña económico serio y compartible**.
- Los grandes tienen (b) y (c) pero son pesados, caros o "a consultar". Los nuevos tienen (a) pero todavía poca profundidad económica.
- **Ahí está el espacio de RindeCampo** si se mueve rápido: captura móvil/WhatsApp + cierre de campaña PDF con marca + foco asesor/productor chico-mediano + precio transparente.
- La **distribución** es una barrera fuerte: Albor (Aapresid), SIMA (Finnegans), Auravant/FieldView (maquinaria y semilleras), AgerSoft (contadores/ERP). RindeCampo necesitará partners (asesores, cooperativas, agronomías, distribuidores, estudios contables).

### Actualización RindeCampo al 24/12/2026

Tras Fase 0 y Fase 1, la fila "AgroForm (hoy)" del relevamiento inicial quedó parcialmente superada:

- **Labores:** Sí (9 tipos profundos). **Costos/margen:** Sí (ARS/USD, precios configurables + granos.ar, ventas/ingresos/margen real). **Cierre/informes:** Sí (PDF de cierre, Reporte Integral, portal público read-only y marca del asesor). **Stock/insumos:** Sí (por depósito, compras como gasto, consumo desde labores, stock negativo permitido). **Móvil/offline:** Sí (PWA offline v2: altas, edición y eliminación de 5 tipos de labor/gasto, operaciones recientes de 7 días, foto opcional JPEG ≤300 KB en SQL con RLS; sin push; pendiente prueba manual en dispositivo físico). **Satélite/clima:** Parcial/Sí (Open-Meteo, Copernicus/Sentinel básico segmentado por plan con `PermiteSatelite`, `PermiteIA` reservado para Fase 2; sin ambientes, prescripción ni mapas de rinde). **WhatsApp/IA:** No. **Maquinaria/precisión:** No (sólo import CSV/KML/GeoJSON). **ARCA/contabilidad:** No. **Ganadería:** No.
- **Brechas principales:** captura WhatsApp/voz/foto+IA, alertas proactivas, integraciones de maquinaria/BCR/ARCA export, white label completo/PWA avanzada y operación/validación comercial.
- Detalle completo, tabla de fases y próximos pasos: `docs/producto/estado-y-brechas-2026-12-24.md`.
- **Plan de paridad competitiva Fase 2 (25/12/2026):** `plans/plan-fase-2-2026-12-25.md` define el alcance para alcanzar la paridad mínima antes del lanzamiento 2027/28 (captura WhatsApp/voz/foto+IA, alertas proactivas+push, órdenes de trabajo/contratistas/SENASA, export contable/ARCA y mercados ampliados, integraciones de maquinaria con fallback Shapefile/CSV y white label/cartera/portal del productor/roles), con checklist must-have y olas 0–7. Regla: no lanzar sin cubrir al menos lo mismo que la competencia en las capacidades P0.

---

## 5. Precios de referencia del mercado (diciembre 2026)

| Producto | Precio / modelo |
|---|---|
| Surco | Gratis limitado; Pro US$25 + IVA/mes; A Medida |
| Ñandú Gestión Agro | US$167/mes estándar (12 meses, 2 campos, 1 CUIT, 5 usuarios WhatsApp); adicionales US$10–30/mes |
| GDS Simple Agropecuarias | ARS 25.000/mes |
| Auravant | Gratis hasta 1.000 ha; pagos ~US$24,99–64,99/mes por 1.000 ha (App Store; verificar) |
| Climate FieldView | Basic gratis; Prime US$299/año; Plus US$599/año; Premium US$999/año; hardware US$499 / US$2.229 |
| Agrobit iAgro | Free €0; Basic €120/año; Farmer €250/año; Professional €390/año; Enterprise €790/año |
| FIELD notebook | Gratis sin límites hasta 31/12/2026 (beta) |
| Potrerito | Prueba 14 días con tarjeta; planes cargados dinámicamente |
| SIMA / SIMA Lite, Albor, Agrobit ERP, AgerSoft, Diario de Campo, AgroPAI, GeoAgro | A consultar / demo / invitación |
| Guía de mercado (SODI, abril 2026) | SaaS básico ARS 20.000–60.000/mes; SaaS profesional ARS 60.000–200.000/mes; ERP agro ARS 150.000–500.000/mes; a medida ARS 4–12 M |

**Conclusión de precios:** hay lugar para un plan medio accesible con precio publicado en pesos (referencia USD) entre el gratis limitado (Auravant/Surco/Field notebook) y el ERP a consultar (Albor/SIMA/Agrobit/AgerSoft). Evitar "a consultar" en los planes bajos.

---

## 6. FODA de AgroForm / RindeCampo

### Fortalezas

- **Modelo de dominio rico y argentino:** 9 tipos de labor con atributos técnicos reales (producto/dosis/volumen/condiciones, humedad de grano, análisis de suelo completo, acopio con silobolsa/silo/planta externa).
- **Cierre de campaña nativo en PDF** con costos por labor, gastos por categoría, lluvias por mes, eventos extremos y resúmenes por cultivo/campo/lote; más reporte integral, comparativa entre campos, cosecha y aplicaciones.
- **Bimonetario ARS/USD** con dólar y gastos por categoría.
- **Satélite + clima integrados** (Copernicus/Sentinel, Open-Meteo) y API de automatización (n8n).
- **Base multi-tenant robusta:** licencia, roles, SuperAdmin con simulación, RLS en SQL Server, write guard, auditoría y tests. Sirve para asesores, estudios contables, cooperativas y pools con múltiples razones sociales.
- **Stack moderno (.NET 10, EF Core 10, SQL Server)** sin deuda legacy; posibilidad de ofrecer despliegue dedicado/on-premise si se empaqueta.
- **Cultura de seguridad y testing** poco común en micro-SaaS agro.

### Debilidades

- Producto aún no desplegable: UAT pendiente y rotación/purga de secretos/key ring.
- Marca partida y nombres tomados (AgroLab/AgroForm).
- Sin movilidad real: no hay app offline, ni captura por WhatsApp/audio/foto/IA.
- Sin stock/inventario ni compras; solo consumo en reportes.
- Margen no confiable: precio de referencia fijo (250.000 ARS/t y 250 USD/t), sin ingresos/ventas ni pizarra BCR.
- Sin integraciones de maquinaria (John Deere/FieldView), sin ARCA/facturación, sin contabilidad, sin ganadería.
- Satélite básico: índices/tiles, sin ambientes, prescripción ni mapas de rinde.
- Sin go-to-market: landing, SEO, precios, casos, referencias, canal comercial, marca registrada.
- UX probablemente desktop-first y formularios densos.
- Dependencias externas: Copernicus, Open-Meteo, SQL Server; a futuro WhatsApp Business API/IA.
- Riesgo de foco: el modelo ya cubre mucho (suelo, acopio, riego, satélite, reportes) y no conviene competir en todo contra Albor/SIMA/Auravant con equipo chico.

### Oportunidades

- **Cierre de campaña como cuña:** "el informe que le llevás al productor/banco/socio/contador en un clic". Dolor concreto, estacional y de alto valor; pocos lo comunican como beneficio principal.
- **Asesores independientes y agronomías chicas:** un asesor trae muchos campos; necesitan multi-cliente, marca blanca y PDF profesional. SIMA Lite y FIELD notebook validan el segmento.
- **Precio transparente en pesos + dólar:** muchos incumbentes no publican precios; Surco (US$25), AgerSoft (usuarios ilimitados) y GDS (ARS 25.000/mes) marcan tendencia.
- **Productor chico/mediano (100–1.000 ha), pools de siembra, rentistas y contratistas** que hoy usan Excel/WhatsApp y no justifican un ERP de US$167/mes.
- **Integraciones selectivas:** importar mapas de John Deere/FieldView, exportar a ARCA/contador, conectar WhatsApp/BCR. Integrar en vez de construir.
- **Contexto regulatorio y trazabilidad:** receta fitosanitaria digital provincial, controles SENASA, BPA, demanda de trazabilidad de compradores y bancos.
- **Canal con instituciones:** cooperativas, agronomías, cámaras, CREA/Aapresid (como Albor), distribuidores de insumos, estudios contables, universidades.
- **Partnership con Agrofy** (marketplace/contenido) o proveedores de maquinaria/satélite para distribución.
- **Ganadería como expansión natural:** el mapa de campos/lotes, el multi-tenant y la carga móvil se reutilizan; clientes mixtos agrícola-ganaderos tienen dolor de unificar ambos mundos.

### Amenazas

- **Incumbentes con años, hectáreas y distribución:** Albor (+8 M ha, Aapresid), SIMA (Finnegans, SAVIA IA), Auravant (~5,2 M ha, gratis hasta 1.000 ha, API), FieldView/Bayer (hardware y maquinaria), Agrobit/SAP, AgerSoft (ARCA + WhatsApp + usuarios ilimitados).
- **Oleada de micro-SaaS argentinos 2026** (Surco, Potrerito, AgroPAI, Ñandú, SIMA Lite, Diario de Campo) que ya capturan al productor chico con WhatsApp, IA y precios bajos.
- **Comoditización de funciones:** captura por voz/WhatsApp, NDVI, alertas climáticas, PDF y stock se vuelven commodities; los grandes las agregan como features.
- **Planes gratuitos agresivos:** Auravant gratis hasta 1.000 ha, FieldView Basic gratis, FIELD notebook gratis hasta fin de 2026.
- **Riesgo de que "cierre de campaña" sea copiado** como módulo por SIMA/Albor/AgerSoft en una campaña.
- **Estacionalidad:** ventas concentradas antes del inicio de campaña y en el cierre; un retraso de 6 meses puede costar un año comercial.
- **Confianza y seguridad:** el productor entrega datos de costos, rindes y contratos; un incidente o una promesa incumplida mata la reputación. La rotación de secretos históricos sigue pendiente.
- **Dependencia de IA/WhatsApp:** costos por mensaje, cambios de políticas de Meta/OpenAI, competidores que integran lo mismo.
- **Macro argentina:** inflación, tipo de cambio y costos de infraestructura en USD; precios en pesos se erosionan si no se indexan.
- **Marca genérica:** AgroForm/AgroLab no se pueden apropiar en Google ni en IA.

### Estrategia derivada (TOWS)

- **FO (fortalezas + oportunidades):** usar el cierre de campaña + multi-tenant para ser "el sistema del asesor" y del productor chico/mediano, con precio transparente y PDF con marca del asesor.
- **WO (debilidades + oportunidades):** tapar primero movilidad/offline/WhatsApp, stock simple y margen real; recién después satélite avanzado o ganadería.
- **FA (fortalezas + amenazas):** no pelear de frente con Auravant/FieldView en precisión: integrarse. No pelear con Albor/SIMA en ERP grande: enfocarse en simplicidad y precio.
- **DA (debilidades + amenazas):** evitar el océano rojo de "cuaderno de campo" genérico; construir marca propia, comunidad de asesores y velocidad de iteración.

---

## 7. Posicionamiento, cliente ideal y propuesta de valor

### 7.1 Posicionamiento

> **Para asesores, agronomías y productores chicos/medianos de Argentina que todavía registran labores en cuadernos, Excel y WhatsApp, RindeCampo es el sistema simple que registra cada labor desde el campo y entrega al cerrar la campaña un informe claro, en pesos y dólares, por campo, lote y cultivo, listo para compartir.**

- **No:** "plataforma integral de agricultura de precisión con IA y satélite".
- **Sí:** "el cierre de campaña sin planillas" / "que tu campo rinda cuentas".

### 7.2 Cliente ideal inicial (beachhead)

1. **Primario recomendado: asesores independientes / agronomías chicas** que manejan entre 5 y 30 campos. Un cliente trae muchos lotes; valora el PDF con su marca y el portal para su cliente; el multi-tenant ya lo soporta; SIMA Lite y FIELD notebook validan el segmento.
2. **Secundario: productores de 100–1.000 ha** de zona núcleo (sur de Santa Fe, Córdoba, norte de Buenos Aires) que hoy usan Excel/WhatsApp y no justifican un ERP.
3. **Terciario: contratistas, pools de siembra y rentistas** que necesitan reportar a terceros (socios, inversores, propietarios).

### 7.3 Promesa y mensajes

- **Tagline:** *"Que tu campo rinda cuentas."*
- **Alternativa:** *"Registrá cada labor. Cerrá la campaña con números claros."*
- **H1 landing:** *"Software agrícola para registrar labores y cerrar la campaña con un informe claro"*.
- **Meta title:** *"RindeCampo | Software agrícola para labores y cierre de campaña en Argentina"*.
- **Meta description:** *"Registrá siembras, pulverizaciones, fertilizaciones, cosecha y gastos por lote. Generá el informe de cierre de campaña en PDF con costos en pesos y dólares. Probá gratis."*
- **Mensajes de soporte:** costo real por lote y hectárea; PDF para el productor/socio/banco/contador; sin planillas; en pesos y dólares; funciona en el celular (a construir).

---

## 8. Marca: decisión RindeCampo

### 8.1 Decisión

- **Nombre comercial:** **RindeCampo**.
- **Uso:** único nombre en web, app, PDFs, mails, manifest, redes, schema.org, `llms.txt` y contratos. Reemplazar toda referencia a AgroLab/AgroForm en la interfaz y materiales públicos.
  - **Estado 21/12/2026:** unificado en UI, login, registro, layout, PDF, emails, manifest, `appsettings`, landing y documentación viva. Pendiente: verificación/registro de dominio y marca (NIC.ar/INPI/redes) y configuración del dominio/email definitivos.
- **Nombre del repositorio/proyecto:** puede seguir siendo `AgroForm` internamente; no debe aparecer de cara al cliente.

### 8.2 Por qué RindeCampo

- Corto, fácil de decir y dictar (para búsqueda por voz y para que la IA lo transcriba bien).
- "Rinde" es palabra de alto interés en el agro (rendimiento) y permite el doble sentido **"rendir cuentas"** (responder con números).
- Al chequeo del 21/12/2026 no se encontró uso relevante ni sitio activo en `.com.ar`, `.com` ni `.lat` (sin registro A). **No garantiza disponibilidad**: verificar en NIC.ar, INPI (clases 9, 42, 35) y handles de redes.

### 8.3 Riesgo a mitigar

- "Rinde" puede hacer pensar solo en rendimiento de granos. Mitigar con tagline, H1 y home que hablen de **labores, costos y cierre de campaña**. "RindeCampo" debe englobar también el resultado económico, no solo el rinde físico.

### 8.4 Nombres descartados / alternativas evaluadas

| Nombre | Motivo |
|---|---|
| AgroForm | Colisión con `agroform.es`, AgroForm de Agrosmart (Brasil), sistema de formularios del MAPA (Brasil), proyectos en GitHub; `agroform.com` tomado |
| AgroLab | `agrolab.com`, `agrolabjm.com` y otros; dominios `.com` y `.com.ar` tomados |
| Surco | `surco.lat` es un competidor directo argentino WhatsApp-first |
| AgroClaro | `agroclaro.com.uy` (consultora de valuación de campos, Uruguay) |
| Tranquera | `tranquera.com.ar` (medio) y "Tranquera Segura" (app de seguridad rural) |
| Campo 360 | GeoAgro 360 (competidor de precisión) |
| Diario de Campo / Parte Diario / Cuaderno de Campo Digital | Usados por competidores o productos muy conocidos |
| BalanceCampo / PulsoCampo / FaroCampo / BitácoraAgro / ParteCampo / TrazaCampo | Alternativas viables si RindeCampo no pasa la verificación de marca/dominio; dominios `.com.ar/.com/.lat` sin A al chequeo |

### 8.5 Pendientes legales y de marca

- Verificar disponibilidad real de `rindecampo.com.ar`, `.com` y `.lat` en NIC.ar/registradores.
- Búsqueda de anterioridades en INPI y solicitud de marca en clases **9** (software), **42** (SaaS/servicios informáticos) y **35** (comercialización/servicios de intermediación).
- Reservar handles en Instagram, LinkedIn, YouTube, TikTok y X.
- Definir identidad visual (logo, colores; la paleta verde actual del sistema puede servir de base).
- Registrar dominio y marca antes de lanzar la landing pública y antes de invertir en SEO/GEO.

---

## 9. SEO y GEO

### 9.1 Diagnóstico

- "AgroForm" y "AgroLab" no son apropiables: Google devuelve terceros y los motores de IA no asocian la entidad al producto.
- Un nombre único y consistente es condición necesaria para SEO de marca y para GEO (ser citado por IA).
- La estrategia debe ser **marca única + contenido descriptivo que ataque las keywords**.

### 9.2 Arquitectura web

- `www.rindecampo.com.ar` (o `.com` si se prefiere) → sitio público: landing, precios, blog, comparativas, ayuda, legales, casos.
- `app.rindecampo.com.ar` → aplicación.
- Redirecciones 301 de `.com` y `.lat` al dominio principal; `hreflang es-AR`.
- Página `/ia` + `llms.txt` con resumen del producto, precios, URLs clave, contacto y fecha de actualización.

### 9.3 Clusters de contenido

| Cluster | Keywords / páginas objetivo |
|---|---|
| Categoría | software agrícola Argentina; sistema de gestión agrícola; software de gestión agropecuaria; app para administrar campo |
| **Cierre de campaña (cuña)** | cierre de campaña agrícola; informe de cierre de campaña; cómo cerrar la campaña agrícola; reporte de campaña PDF; balance de campaña |
| Labores / cuaderno | cuaderno de campo digital Argentina; registro de labores agrícolas; app para registrar labores; planilla de labores Excel; cuaderno de campo por WhatsApp |
| Económico | costo por lote agrícola; costo por hectárea campaña; margen bruto agrícola; control de gastos del campo; calculadora de margen agrícola |
| Comparativas | RindeCampo vs SIMA; vs Auravant; vs Excel; vs cuaderno de papel; alternativa a FieldView; mejor app para asesores agronómicos; software para contratistas rurales |
| Cultivos / regional | costos campaña soja 2026/27; control de costos maíz; trigo; girasol; páginas provinciales solo si hay casos reales |

### 9.4 Activos de contenido

- Calculadora online de **cierre de campaña / margen bruto** (gratis, sin registro).
- Plantilla Excel descargable de labores y gastos + guía "Cómo pasar de Excel a un sistema en 5 pasos".
- Checklist de cierre de campaña + guía "Qué debe incluir el informe de cierre de campaña".
- Comparativas honestas, con fecha y criterios explícitos.
- Casos con números reales (hectáreas, tiempo de cierre, ahorro).
- Glosario y preguntas frecuentes en español rioplatense.
- Videos cortos con transcripción (YouTube) y publicaciones en redes.

### 9.5 SEO técnico y local

- Sitio server-rendered y rápido (Core Web Vitals), sitemap.xml, robots.txt, canonical, breadcrumbs, imagen OG.
- Schema.org: `Organization`, `SoftwareApplication` (con `offers`), `FAQPage`, `BreadcrumbList`, `Article`, `VideoObject`.
- Señales argentinas: `.com.ar`, CUIT y domicilio argentinos, teléfono +54, WhatsApp, precios en ARS/USD oficial, referencias a campaña, lotes, soja/maíz/trigo/girasol, ARCA, SENASA, BCR, INTA/CREA.
- Fichas en ComparaSoftware, Capterra/GetApp, Product Hunt, cámaras (CESSI) y presencia en medios del agro (Infocampo, Agrofy News, Ruralnet, La Nación Campo, Clarín Rural, TodoAgro, Mundo Agro, Agroempresario).
- Google Search Console + Bing Webmaster + IndexNow.
- Google Business Profile si se define una oficina/atención local.

### 9.6 GEO (Generative Engine Optimization)

1. **Consistencia de entidad:** mismo nombre, logo, descripción corta, fundador, ubicación y enlaces en web, LinkedIn, Instagram, YouTube, ComparaSoftware, prensa y schema (`sameAs`).
2. **`llms.txt`** en la raíz y página `/ia` con resumen para asistentes.
3. **Crawlers de IA:** no bloquear GPTBot, OAI-SearchBot, ChatGPT-User, PerplexityBot, ClaudeBot, Google-Extended, CCBot si se quiere aparecer en respuestas (evaluar trade-off).
4. **Contenido "answer-first":** cada página responde la pregunta en las primeras 40–60 palabras, con párrafos cortos, listas, tablas, fechas y fuentes.
5. **Estadísticas propias y datos originales:** porcentaje de productores que tardan más de X días en cerrar campaña, tiempo promedio de cierre con RindeCampo, costo promedio por ha (anonimizado y con metodología). Los datos concretos aumentan la citabilidad.
6. **Páginas comparativas:** "RindeCampo vs Excel", "vs SIMA", "vs Auravant", "vs cuaderno de papel", con tabla de criterios y fecha.
7. **FAQ y HowTo** en cada página y en YouTube (video + transcripción en español).
8. **Reseñas reales** de clientes (con nombre, campo y número), sin inventar ratings.
9. **Menciones de terceros:** notas en medios del agro, podcasts, entrevistas, charlas en cooperativas/universidades, colaboraciones con asesores referentes.
10. **Monitoreo mensual de visibilidad en IA:** 25–30 prompts (marca, categoría, problema, comparación, precio, "alternativa a X") medidos en ChatGPT, Gemini, Perplexity y Google AI Overviews; ajustar contenido según respuestas.

### 9.7 Métricas SEO/GEO

- Posición y clics orgánicos por cluster (Search Console).
- Impresiones y CTR de páginas de cierre de campaña y comparativas.
- Tráfico de referencia desde ChatGPT, Perplexity, Gemini, Copilot (analítica web).
- Menciones/citas en respuestas de IA por prompt (planilla mensual).
- Backlinks y menciones de marca en medios.
- Conversión de landing a registro (free) y de free a pago.

---

## 10. Modelo de negocio y pricing

### 10.1 Decisión de modelo

- **Freemium sí**, pero diseñado con cuidado: el plan gratuito debe permitir vivir un ciclo completo de campaña en un solo campo y probar el valor del informe, sin regalar recursos de costo variable.
- **Plan pago "sin límites" solo con uso razonable** y límites en costos variables. "Usuarios ilimitados" es un buen gancho comercial; "satélite/IA/WhatsApp ilimitados" es insostenible.
- **Unidad del gratis:** no usar solo "1 campo" (un campo puede tener 50 lotes y 5.000 ha). Definir: 1 campo, hasta ~200 ha o 5–10 lotes, 1 usuario, labores básicas y 1 PDF de cierre por campaña.
- **Prueba Pro de 30 días** una sola vez para que conozcan el valor completo (multi-campo, PDF con marca, stock, satélite, WhatsApp/IA básico).
- **Add-ons** para lo variable: packs de WhatsApp/IA, satélite HD/prescripción, onboarding/importación asistida, white label/API, capacitación.

### 10.2 Estructura tentativa de planes (a validar)

| Plan | Precio orientativo | Incluye |
|---|---|---|
| **Gratis — Campo Único** | $0 | 1 campo (hasta ~200 ha o 5–10 lotes), 1 usuario, labores básicas, 1 PDF de cierre de campaña por campaña. Sin WhatsApp/IA, sin stock, sin satélite HD. |
| **Pro — Productor** | ARS 45.000–65.000/mes (o US$35–45 equivalentes) | Campos y usuarios ilimitados con uso razonable; PDF con marca; comparativa entre campos; clima y satélite estándar; stock simple; 1 cupo mensual de WhatsApp/IA. |
| **Asesor / Empresa** | ARS 120.000–180.000/mes (o US$90–130) | Multi-cliente/white label, portal para el productor, más cupos de IA/WhatsApp, API, soporte prioritario, importación asistida y opción de despliegue dedicado/on-premise. |

- Descuento anual: pagar 10 meses (o 15–20% off).
- Cobro en pesos con referencia al dólar oficial y cláusula de actualización; Mercado Pago y transferencia.
- Precios a validar con entrevistas y preventa; no publicarlos hasta tener el MVP mínimo y la landing lista.

### 10.3 Unit economics y "uso razonable"

- Medir costo por tenant activo: tiles satelitales (caché), Open-Meteo, PDFs, almacenamiento, WhatsApp Business API, tokens de IA, soporte.
- Definir cupos por plan y tarifas de excedente/add-on; monitorear margen bruto por cliente mensualmente.
- "Ilimitado" comercial solo para usuarios, campos y lotes dentro de un fair use (ej.: hasta 2.000–3.000 ha o revisión manual por encima).
- Evitar clientes grandes en el plan bajo: el plan Asesor/Empresa y el on-premise son la vía para cooperativas y empresas.

### 10.4 Validación comercial antes de construir todo

1. **15–20 entrevistas** con asesores independientes, productores de 100–1.000 ha y 2–3 contratistas. Preguntar: cómo cierran hoy la campaña, cuánto tiempo les lleva, qué hacen con los datos, cuánto pagan hoy por software y qué les haría cambiar.
2. **Landing fake-door de RindeCampo** con planes Gratis / Pro / Asesor, botón "Probar gratis" y lista de espera. Medir registros y solicitudes de demo.
3. **Preventa de beta pagada** a 5–10 design partners (precio fundador con descuento a cambio de feedback y caso de éxito). Si nadie paga, revisar mensaje/segmento antes de seguir construyendo.
4. **Piloto con un asesor**: cargar 3–5 campos reales, generar cierres de campaña y medir tiempo y satisfacción.

---

## 11. Expansión a ganadería (fase futura)

### 11.1 Decisión

- **Cuándo:** después de completar y estabilizar el producto agrícola, con clientes pagando, retención validada y cierre de campaña funcionando. **No iniciar ahora.**
- **Por qué después:** el mercado ganadero tiene competidores fuertes y específicos; hacer las dos cosas a la vez con equipo chico diluye foco y retrasa el lanzamiento agrícola.
- **Preparación desde ahora (sin invertir de más):** mantener el aislamiento multi-tenant/RLS en toda entidad nueva, reutilizar `Campo`/`Lote` como base del mapa (evaluar si "lote" sirve para potreros o si conviene una entidad `Potrero` vinculada), no hardcodear supuestos agrícolas en reportes/permisos y mantener la API/automatización extensible.

### 11.2 Competidores ganaderos relevantes

- **Diario de Campo:** rodeo animal por animal, caravanas electrónicas, SENASA, potreros en el mapa, integración con agricultura y contabilidad.
- **Ñandú:** hacienda (stock por categoría y potrero, movimientos, pesadas, nacimientos, mortandad), 15 módulos, WhatsApp.
- **Potrerito:** tropas y animales, reproducción (tactos, partos, genealogía), sanidad/trazabilidad, alimentación ligada a stock, precios Cañuelas.
- **Tambero.com / GanaderiAPP / Vacuno / MiCampoDigital / ProCampo.ar / Agros:** software ganadero y de tambo con distintos niveles de precio y especialización; algunos gratis hasta cierto número de animales.
- **Referencia:** CREA y guías de aplicaciones ganaderas; SENASA trazabilidad (caravanas electrónicas obligatorias para terneros nacidos en 2026 en el esquema nacional).

### 11.3 Alcance sugerido del MVP ganadero (cuando llegue la fase)

- **Mapa compartido:** campos, potreros y lotes; superficie, ubicación y croquis.
- **Rodeo:** categorías (vaca, vaquillona, novillo, ternero, toro), stock por potrero/categoría, movimientos entre potreros, altas/bajas, ventas, mortandad.
- **Sanidad:** vacunaciones, tratamientos, campañas obligatorias, registro por animal/lote, vencimientos y carencias; exportación/registro para SENASA.
- **Reproducción:** tactos, servicios, preñez, partos, destete, genealogía básica (madre/cría).
- **Pesajes:** weigh-ins individuales o por tropa, evolución de peso, ganancia diaria; lectura de caravanas/bastón si se integra.
- **Alimentación:** raciones/tropas, consumo y descuento de stock (enlazar con insumos).
- **Economía ganadera:** compras/ventas, costos por animal/cabeza, margen por tropa/categoría, integración con precios de mercado (Cañuelas/Liniers/ROSGAN) y cotizaciones.
- **Reportes:** stock a una fecha, evolución, sanidad, reproducción, resultado económico por actividad; reutilizar el PDF y el portal del productor.
- **No hacer en el MVP ganadero:** contabilidad completa, sueldos, feedlot avanzado, tambo, trazabilidad blockchain, integración con balanzas/lectores de todas las marcas. Integrar por CSV/importación primero.

### 11.4 Oportunidad y riesgos de ganadería

- **Oportunidad:** clientes mixtos agrícola-ganaderos que quieren un solo sistema para "el campo"; el mapa y los socios/asesores ya están; el modelo de negocio (free campo único, Pro, Asesor) se replica.
- **Riesgos:** competidores con décadas en ganadería, requisitos regulatorios/SENASA, mayor complejidad de datos por animal, soporte más intensivo y estacionalidad distinta. Entrar con partners o clientes design partners del rubro, no a ciegas.

---

## 12. Riesgos, supuestos y seguimiento

### Supuestos clave

- El mercado pagará un plan medio en pesos por "cierre de campaña + labores simples" si el producto está en el celular y funciona offline.
- Los asesores son el canal de entrada más eficiente para un equipo chico.
- La ventana de lanzamiento comercial es la pre-siembra 2027/28 (abril–julio 2027); el producto debe estar listo antes.
- Las integraciones de maquinaria/ARCA/WhatsApp se pueden resolver por API/servicios de terceros sin construir todo internamente.

### Riesgos principales y mitigación

| Riesgo | Mitigación |
|---|---|
| Retraso de producto (UAT/secretos/móvil) | Ejecutar hoja de ruta con gates; no vender antes del MVP mínimo; design partners acotados |
| Competidores copian el cierre de campaña | Velocidad, marca, comunidad de asesores, datos históricos por lote y partners |
| Precio/costos variables (IA/WhatsApp/satélite) | Cupos, add-ons, uso razonable, monitoreo de margen bruto por tenant |
| Baja conversión free→paid | Diseñar el free para que el "aha" sea el cierre de campaña; trial Pro de 30 días; onboarding asistido |
| Estacionalidad de ventas | Lanzar beta antes de la campaña; vender en pre-siembra y cierre; contenido evergreen |
| Seguridad/confianza | Cerrar P0.1, auditoría, backups, runbooks, comunicación transparente |
| Marca/derechos | Verificar y registrar RindeCampo antes de invertir en landing/SEO |
| Foco (ganadería antes de tiempo) | Gate explícito: no iniciar ganadería hasta cumplir criterios de la hoja de ruta |

### Revisión

- Revisar este documento **cada trimestre** o cuando cambie el mercado/precio/competidor relevante.
- Actualizar precios y funcionalidades de competidores con fecha de relevamiento.
- Mantener sincronizado con `docs/producto/hoja-de-ruta.md`.

---

## 13. Fuentes consultadas (diciembre 2026)

- Auravant: https://auravant.com/pricing · https://auravant.com/ayuda-es/3917628-que-es-auravant · App Store Auravant.
- SIMA: https://sima.ag/es/modulos · https://web.sima.ag/simalite · https://blog.sima.ag/2026/savia-inteligencia-artificial-agro · https://help.sima.ag.
- Albor Agro: https://alboragro.com · Aapresid Conecta: https://aapresid.org.ar/es/novedades/68d1bb81379fe5caf6499385.
- AgerSoft/AgerCampo: https://agersoft.com.ar · https://agersoft.com.ar/productos/agercampo.html.
- Agrobit: https://comparasoftware.com.ar/agrobit · https://agrobit.ag/es/soluciones/iagro.
- Diario de Campo: https://diariodecampo.com.ar · Ñandú: https://agronandu.com.
- Surco: https://surco.lat · Potrerito: https://potrerito.app · AgroPAI: https://www.agropai.com · AgroCore: https://agrocore.ar/software-agricola.
- FIELD notebook: https://fieldnotebook.com.ar · GeoAgro: https://geoagro.com/es/productores · https://support.geoagro.com/es/novedades/may-2026.
- Climate FieldView: https://climate.com/es-ar/precios.html.
- CREA DAT: https://herramientas.crea.org.ar/datos-agricolas-trazados-dat-que-es.
- Precios/mercado: https://kubictech.com/blog/que-sistema-usar-en-una-empresa-agro-argentina · https://sodi.com.ar/blog/sistema-de-gestion-para-agro.
- GDS Simple: https://gds.com.ar/landings/agropecuarias.html · Agros: https://agros.ar/software · Physis: https://physis.com.ar/solucion-agropecuaria/ · AGRI: https://agri.com.ar/precios.
- Ganadería: Diario de Campo, Ñandú, Potrerito (sitios citados), Tambero.com, GanaderiAPP, Vacuno, MiCampoDigital, ProCampo.ar, Agros; notas de CREA sobre apps ganaderas.
- INPI: https://portaltramites.inpi.gob.ar/marcasconsultas/busqueda · NIC.ar.
- GEO/SEO 2026: https://semrush.com/blog/ai-search-optimization · https://www.readytai.com/blog/generative-engine-optimization-guide/.
- Documentos internos: `version.md`, `docs/seguridad/auditoria-2026-12.md`, `plans/plan-cierre-produccion-2026-12.md`, `docs/produccion/uat-go-live.md` (UAT), `Script SQL/`.
