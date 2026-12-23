'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

function leer(...partes) {
  return fs.readFileSync(path.join(RAIZ_WEB, ...partes), 'utf8');
}

const RUTA_PORTAL_INDEX = path.join(RAIZ_WEB, 'Views', 'Portal', 'Index.cshtml');
const RUTA_PORTAL_VER = path.join(RAIZ_WEB, 'Views', 'Portal', 'Ver.cshtml');
const RUTA_SUPERADMIN = path.join(RAIZ_WEB, 'Views', 'SuperAdminPanel', 'Index.cshtml');
const RUTA_PORTAL_ADMIN_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'portalAdmin.js');
const RUTA_SUPERADMIN_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'superAdminPanel.js');
const RUTA_MENU = path.join(RAIZ_WEB, 'Views', 'Shared', 'Components', 'MenuLateral', 'Default.cshtml');
const RUTA_ADMIN_INDEX = path.join(RAIZ_WEB, 'Views', 'Administrador', 'Index.cshtml');
const RUTA_REPORTE_VER = path.join(RAIZ_WEB, 'Views', 'ReporteCompartido', 'Ver.cshtml');
const RUTA_REPORTE_VM = path.join(RAIZ_WEB, 'Models', 'ReporteCompartidoVM.cs');

const portalIndex = fs.readFileSync(RUTA_PORTAL_INDEX, 'utf8');
const portalVer = fs.readFileSync(RUTA_PORTAL_VER, 'utf8');
const superAdmin = fs.readFileSync(RUTA_SUPERADMIN, 'utf8');
const portalAdminJs = fs.readFileSync(RUTA_PORTAL_ADMIN_JS, 'utf8');
const superAdminJs = fs.readFileSync(RUTA_SUPERADMIN_JS, 'utf8');
const menu = fs.readFileSync(RUTA_MENU, 'utf8');
const adminIndex = fs.readFileSync(RUTA_ADMIN_INDEX, 'utf8');
const reporteVer = fs.readFileSync(RUTA_REPORTE_VER, 'utf8');
const reporteVm = fs.readFileSync(RUTA_REPORTE_VM, 'utf8');

const REGEX_SCRIPT_INLINE = /<script\b(?![^>]*\bsrc\s*=)(?![^>]*\btype\s*=\s*["']application\/ld\+json["'])[^>]*>/i;
const REGEX_SCRIPT_EXTERNO = /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i;
const REGEX_LINK_EXTERNO = /<link\b[^>]*rel\s*=\s*["']stylesheet["'][^>]*href\s*=\s*["']https?:\/\//i;
const REGEX_ON_INLINE = /\son[a-z]+\s*=\s*["']/i;
const REGEX_CDN = /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i;

describe('Portal público y panel SuperAdmin: vistas self-host y sin scripts inline', () => {
  for (const [nombre, fuente] of [
    ['Portal/Index.cshtml', portalIndex],
    ['Portal/Ver.cshtml', portalVer],
    ['SuperAdminPanel/Index.cshtml', superAdmin]
  ]) {
    it(`${nombre}: sin scripts inline, handlers on*, CDNs ni Html.Raw`, () => {
      assert.doesNotMatch(fuente, REGEX_SCRIPT_INLINE, `${nombre} tiene un <script> inline ejecutable`);
      assert.doesNotMatch(fuente, REGEX_SCRIPT_EXTERNO, `${nombre} carga un <script> externo`);
      assert.doesNotMatch(fuente, REGEX_LINK_EXTERNO, `${nombre} carga un CSS externo`);
      assert.doesNotMatch(fuente, REGEX_ON_INLINE, `${nombre} tiene un handler inline on*`);
      assert.doesNotMatch(fuente, REGEX_CDN, `${nombre} referencia un CDN`);
      assert.doesNotMatch(fuente, /@Html\.Raw/, `${nombre} usa @Html.Raw`);
    });
  }

  it('Portal/Index.cshtml referencia el JS local versionado y los controles de gestión', () => {
    assert.match(portalIndex, /<script src="~\/js\/views\/portalAdmin\.js" asp-append-version="true"><\/script>/);
    for (const id of [
      'portalAdminApp',
      'portalCampania',
      'portalCampo',
      'portalDiasVigencia',
      'btnCrearEnlacePortal',
      'portalResultado',
      'portalLinkGenerado',
      'btnCopiarLinkPortal',
      'btnAbrirLinkPortal',
      'portalVigenciaTexto',
      'portalFiltroCampania',
      'btnRefrescarEnlacesPortal',
      'tblEnlacesPortal',
      'portalAlerta'
    ]) {
      assert.match(portalIndex, new RegExp(`id="${id}"`), `falta #${id} en Portal/Index.cshtml`);
    }
    assert.match(portalIndex, /data-campania-actual="@campaniaActual"/);
    assert.match(portalIndex, /solo se muestra una vez/i);
    assert.match(portalIndex, /min="1" max="365"/);
    assert.match(portalIndex, /Volver al dashboard/);
  });

  it('SuperAdminPanel/Index.cshtml referencia el JS local versionado y las secciones clave', () => {
    assert.match(superAdmin, /<script src="~\/js\/views\/superAdminPanel\.js" asp-append-version="true"><\/script>/);
    for (const texto of [
      'Resumen',
      'Clientes',
      'Nuevas',
      'Riesgo',
      'Métricas',
      'Pagos online',
      'Uso promedio por plan',
      'Suscripciones de Mercado Pago',
      'Eventos de webhook',
      'Ficha de licencia',
      'Notas internas',
      'Auditoría de acciones',
      'Conciliar / verificar en Mercado Pago'
    ]) {
      assert.ok(superAdmin.includes(texto), `falta el texto "${texto}" en SuperAdminPanel/Index.cshtml`);
    }
    for (const id of [
      'superAdminTabs',
      'tabResumen',
      'tabClientes',
      'tabNuevas',
      'tabRiesgo',
      'tabMetricas',
      'tabPagos',
      'paneResumen',
      'paneClientes',
      'paneNuevas',
      'paneRiesgo',
      'paneMetricas',
      'panePagos',
      'kpiLicenciasActivas',
      'kpiLicenciasGratuitas',
      'kpiLicenciasPremium',
      'kpiLicenciasAsesorEmpresa',
      'kpiPruebasPorVencer',
      'kpiLicenciasSuspendidas',
      'kpiSuscripcionesActivas',
      'kpiSuscripcionesEnGracia',
      'kpiSuscripcionesCanceladas',
      'kpiPagosAConciliar',
      'kpiAltasRecientes',
      'kpiIngresosMesARS',
      'kpiMRR',
      'tblUsoPorPlan',
      'tblClientes',
      'tblNuevas',
      'tblRiesgo',
      'tblMetricas',
      'tblSuscripciones',
      'tblPagos',
      'tblEventosWebhook',
      'tblSuscripciones',
      'modalFicha',
      'modalCambiarPlan',
      'modalReconciliar',
      'filtroClienteEstado',
      'filtroClientePlan',
      'filtroClienteRiesgo',
      'filtroClienteTexto',
      'filtroPagoEstado',
      'filtroPagoTexto',
      'filtroEventoEstado',
      'filtroEventoTexto',
      'btnExportarMetricas',
      'btnAbrirConciliarManual',
      'btnFichaExtenderPrueba',
      'btnFichaCambiarPlan',
      'btnFichaSuspender',
      'btnFichaReactivar',
      'formNotaFicha',
      'formCambiarPlan',
      'formReconciliar'
    ]) {
      assert.match(superAdmin, new RegExp(`id="${id}"`), `falta #${id} en SuperAdminPanel/Index.cshtml`);
    }
    for (const ruta of ['/Plan/Index', '/MailsEnviados/Index', '/Administrador/Index']) {
      assert.ok(superAdmin.includes(`href="${ruta}"`), `falta enlace a ${ruta}`);
    }
    assert.match(superAdmin, /data-bs-dismiss="modal"/);
    assert.match(superAdmin, /class="btn-close"/);
    assert.match(superAdmin, /class="form-label/);
    assert.doesNotMatch(superAdmin, /data-dismiss=|data-toggle=|custom-select|form-group/);
  });

  it('Portal/Ver.cshtml es de solo lectura, noindex y sin formularios ni scripts', () => {
    assert.match(portalVer, /@model AgroForm\.Business\.Contracts\.PortalPublicoDto/);
    assert.match(portalVer, /Layout = null/);
    assert.match(portalVer, /<html lang="es">/);
    assert.match(portalVer, /<meta name="robots" content="noindex, nofollow"/i);
    assert.match(portalVer, /<meta name="referrer" content="no-referrer"/i);
    assert.match(portalVer, /~\/lib\/bootstrap\/5\.3\.9\/bootstrap\.min\.css/);
    assert.match(portalVer, /~\/css\/landing\.css/);
    assert.doesNotMatch(portalVer, /<form\b/i, 'el portal público no debe tener formularios');
    assert.doesNotMatch(portalVer, /<script\b/i, 'el portal público no debe cargar scripts');
    assert.doesNotMatch(portalVer, /@Html\.Raw/);
    for (const texto of [
      'Lotes y cultivos',
      'Labores',
      'Costos y gastos',
      'Compras de insumos',
      'Consumo de insumos',
      'Ventas de granos',
      'Cierre de campaña',
      'Descargar PDF',
      'Solo lectura'
    ]) {
      assert.ok(portalVer.includes(texto), `falta la sección "${texto}" en Portal/Ver.cshtml`);
    }
    assert.match(portalVer, /no hay datos disponibles/i);
    assert.match(portalVer, /Model\.GastosDisponibles/);
    assert.match(portalVer, /No incluidos en la vista por campo/);
    assert.match(portalVer, /Model\.Marca/);
    assert.match(portalVer, /Model\.Cierre/);
    assert.match(portalVer, /cierre\.PdfDisponible/);
    assert.match(portalVer, /\/Portal\/Descargar\/@Uri\.EscapeDataString\(Model\.Token\)/);
    assert.match(portalVer, /alt="@altLogo"/);
  });

  it('portalAdmin.js usa $.ajax, CSRF, escapeHtml y los endpoints del portal', () => {
    assert.doesNotThrow(() => new vm.Script(portalAdminJs, { filename: RUTA_PORTAL_ADMIN_JS }));
    assert.match(portalAdminJs, /\$\.ajax\(/);
    assert.doesNotMatch(portalAdminJs, /\bfetch\s*\(/);
    assert.doesNotMatch(portalAdminJs, /innerHTML/);
    assert.match(portalAdminJs, /__RequestVerificationToken/);
    assert.match(portalAdminJs, /'X-CSRF-TOKEN'/);
    assert.match(portalAdminJs, /escapeHtml/);
    assert.match(portalAdminJs, /\/Portal\/Listar/);
    assert.match(portalAdminJs, /\/Portal\/Crear/);
    assert.match(portalAdminJs, /\/Portal\/Revocar/);
    assert.match(portalAdminJs, /\/Campania\/GetAll/);
    assert.match(portalAdminJs, /\/Campo\/GetAll/);
    assert.match(portalAdminJs, /mostrarExito/);
    assert.match(portalAdminJs, /mostrarError/);
    assert.match(portalAdminJs, /mostrarConfirmacion/);
    assert.match(portalAdminJs, /mostrarLoading/);
    assert.match(portalAdminJs, /clipboard/);
    assert.match(portalAdminJs, /execCommand\('copy'\)/);
    assert.doesNotMatch(portalAdminJs, /\son[a-z]+\s*=\s*["']/i);
  });

  it('superAdminPanel.js usa $.ajax, CSRF, escapeHtml y todos los endpoints del panel', () => {
    assert.doesNotThrow(() => new vm.Script(superAdminJs, { filename: RUTA_SUPERADMIN_JS }));
    assert.match(superAdminJs, /\$\.ajax\(/);
    assert.doesNotMatch(superAdminJs, /\bfetch\s*\(/);
    assert.doesNotMatch(superAdminJs, /innerHTML/);
    assert.match(superAdminJs, /__RequestVerificationToken/);
    assert.match(superAdminJs, /'X-CSRF-TOKEN'/);
    assert.match(superAdminJs, /escapeHtml/);
    for (const endpoint of [
      '/SuperAdminPanel/Dashboard',
      '/SuperAdminPanel/Clientes',
      '/SuperAdminPanel/Nuevas',
      '/SuperAdminPanel/Riesgo',
      '/SuperAdminPanel/Metricas',
      '/SuperAdminPanel/ExportarMetricas?meses=',
      '/SuperAdminPanel/Ficha/',
      '/SuperAdminPanel/Notas/',
      '/SuperAdminPanel/CrearNota',
      '/SuperAdminPanel/ExtenderPrueba',
      '/SuperAdminPanel/Suspender',
      '/SuperAdminPanel/Reactivar',
      '/SuperAdminPanel/EventosWebhook',
      '/Suscripcion/Listar',
      '/Suscripcion/Pagos',
      '/Suscripcion/Reconciliar',
      '/Plan/GetAll',
      '/Plan/CambiarPlan'
    ]) {
      assert.ok(superAdminJs.includes(endpoint), `falta el endpoint ${endpoint} en superAdminPanel.js`);
    }
    for (const texto of [
      'Conciliar',
      'Cambiar plan',
      'Extender prueba',
      'Suspender',
      'Reactivar',
      'Suscripciones',
      'Pagos',
      'Eventos',
      'Notas',
      'métricas',
      'Clientes',
      'Riesgo',
      'Nuevas'
    ]) {
      assert.ok(superAdminJs.includes(texto), `falta el texto "${texto}" en superAdminPanel.js`);
    }
    assert.match(superAdminJs, /mostrarExito/);
    assert.match(superAdminJs, /mostrarError/);
    assert.doesNotMatch(superAdminJs, /\son[a-z]+\s*=\s*["']/i);
  });
});

describe('Menú lateral, Administrador y ReporteCompartido', () => {
  it('MenuLateral agrega los enlaces nuevos y respeta los existentes', () => {
    for (const ruta of [
      '/Deposito/Index',
      '/Producto/Index',
      '/CompraProducto/Index',
      '/MovimientoStock/Index',
      '/VentaGrano/Index',
      '/PrecioMercado/Index',
      '/Portal/Index',
      '/SuperAdminPanel/Index'
    ]) {
      assert.ok(menu.includes(`href="${ruta}"`), `falta el enlace ${ruta} en MenuLateral`);
    }
    assert.match(menu, /esSuperAdmin/);
    assert.match(menu, /@if \(esSuperAdmin\)/);
    assert.match(menu, /puedeCargaOffline/);
    assert.equal((menu.match(/href="\/Offline\/Index"/g) || []).length, 1);
    assert.equal((menu.match(/href="\/MarcaAsesor\/Index"/g) || []).length, 1);
    assert.equal((menu.match(/href="\/Portal\/Index"/g) || []).length, 1);
    assert.equal((menu.match(/href="\/SuperAdminPanel\/Index"/g) || []).length, 1);
  });

  it('Administrador/Index agrega el acceso al Panel SuperAdmin', () => {
    assert.match(adminIndex, /href="\/SuperAdminPanel\/Index"/);
    assert.match(adminIndex, /Panel SuperAdmin/);
    assert.match(adminIndex, /href="\/Plan\/Index"/);
  });

  it('ReporteCompartido muestra ingresos reales y el VM expone los campos nuevos', () => {
    for (const propiedad of [
      'VentasDisponibles',
      'ToneladasVendidas',
      'CantidadVentas',
      'IngresoRealARS',
      'IngresoRealUSD',
      'MargenRealARS',
      'MargenRealUSD',
      'RentabilidadReal'
    ]) {
      assert.match(reporteVm, new RegExp(`public .* ${propiedad} \\{ get; set; \\}`), `falta ${propiedad} en ReporteCompartidoVM`);
    }
    assert.match(reporteVer, /Model\.VentasDisponibles/);
    assert.match(reporteVer, /Ingreso real ARS/);
    assert.match(reporteVer, /Ingreso real USD/);
    assert.match(reporteVer, /Margen real ARS/);
    assert.match(reporteVer, /Margen real USD/);
    assert.match(reporteVer, /Rentabilidad real/);
    assert.match(reporteVer, /Model\.IngresoRealARS/);
    assert.match(reporteVer, /Model\.MargenRealARS/);
    assert.match(reporteVer, /Model\.RentabilidadReal/);
    assert.doesNotMatch(reporteVer, /@Html\.Raw/);
  });

  it('los JS nuevos existen y no referencian CDNs', () => {
    assert.ok(fs.existsSync(RUTA_PORTAL_ADMIN_JS));
    assert.ok(fs.existsSync(RUTA_SUPERADMIN_JS));
    assert.doesNotMatch(portalAdminJs, REGEX_CDN);
    assert.doesNotMatch(superAdminJs, REGEX_CDN);
  });
});
