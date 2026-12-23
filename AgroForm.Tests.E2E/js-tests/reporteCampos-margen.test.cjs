'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'reporteCampos.js');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');

function crearEntornoReporte() {
  const state = { html: '', ready: [] };
  const documento = {
    getElementById: () => null,
    querySelectorAll: () => [],
    querySelector: () => null,
    body: {}
  };

  function crearWrapper() {
    const wrapper = {
      html(valor) {
        if (arguments.length === 0) return state.html;
        state.html = valor;
        return wrapper;
      },
      empty() { return wrapper; },
      append() { return wrapper; },
      on() { return wrapper; },
      off() { return wrapper; },
      prop() { return wrapper; },
      val() { return ''; },
      trigger() { return wrapper; },
      text() { return wrapper; },
      attr() { return wrapper; },
      find() { return wrapper; },
      show() { return wrapper; },
      hide() { return wrapper; }
    };
    return wrapper;
  }

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        },
        on() { return this; }
      };
    }
    if (typeof arg === 'function') {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        }
      };
    }
    return crearWrapper();
  }
  $.ajax = function () { return {}; };
  $.each = function (lista, fn) {
    if (Array.isArray(lista)) lista.forEach((valor, indice) => fn(indice, valor));
    return lista;
  };

  const contexto = vm.createContext({
    window: { location: { search: '' } },
    document: documento,
    $,
    jQuery: $,
    console,
    URLSearchParams,
    Promise,
    JSON,
    Math,
    Date,
    Number,
    String,
    Array,
    Object,
    setTimeout,
    clearTimeout,
    setInterval,
    clearInterval,
    escapeHtml: (valor) => String(valor === null || valor === undefined ? '' : valor)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;')
      .replace(/`/g, '&#96;'),
    Chart: function () {}
  });
  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return { state, contexto };
}

function costosBase(overrides = {}) {
  return {
    costoTotalARS: 100000,
    costoTotalUSD: 100,
    costoPorHaARS: 10000,
    costoPorHaUSD: 10,
    desglose: {},
    margenEstimadoARS: null,
    margenEstimadoUSD: null,
    rentabilidadProyectada: null,
    margenDisponible: false,
    mensajeMargen: '',
    ...overrides
  };
}

function renderizar(costos) {
  const entorno = crearEntornoReporte();
  entorno.contexto.renderizarCostos(costos);
  return entorno.state.html;
}

describe('reporteCampos.js: margen y rentabilidad', () => {
  it('sin precio (margenDisponible=false) muestra Sin precio y el mensaje del backend', () => {
    const html = renderizar(costosBase({
      margenDisponible: false,
      mensajeMargen: 'Falta configurar el precio de grano para la campaña y cultivo del reporte.'
    }));

    assert.match(html, /Sin precio/);
    assert.equal(html.includes('No calculable'), false);
    assert.match(html, /Falta configurar el precio de grano para la campaña y cultivo del reporte\./);
  });

  it('sin cosecha (margenDisponible=false) muestra Sin precio y el mensaje de cosechas', () => {
    const html = renderizar(costosBase({
      margenDisponible: false,
      mensajeMargen: 'Sin cosechas con rendimiento para calcular el margen.'
    }));

    assert.match(html, /Sin precio/);
    assert.equal(html.includes('No calculable'), false);
    assert.match(html, /Sin cosechas con rendimiento para calcular el margen\./);
  });

  it('con precio y valores calculados muestra el margen y la rentabilidad', () => {
    const html = renderizar(costosBase({
      margenDisponible: true,
      margenEstimadoARS: 150000,
      margenEstimadoUSD: 150,
      rentabilidadProyectada: 25,
      mensajeMargen: ''
    }));

    assert.match(html, /\$\s*150\.000,00/);
    assert.match(html, /25%/);
    assert.equal(html.includes('Sin precio'), false);
    assert.equal(html.includes('No calculable'), false);
  });

  it('con costo cero (margenDisponible=true y valores null) muestra No calculable y no Sin precio', () => {
    const html = renderizar(costosBase({
      margenDisponible: true,
      margenEstimadoARS: null,
      margenEstimadoUSD: null,
      rentabilidadProyectada: null,
      mensajeMargen: 'No se puede calcular la rentabilidad porque el costo total es cero.'
    }));

    assert.equal((html.match(/No calculable/g) || []).length, 3);
    assert.equal(html.includes('Sin precio'), false);
    assert.match(html, /No se puede calcular la rentabilidad porque el costo total es cero\./);
  });

  it('escapa el mensajeMargen antes de insertarlo en HTML', () => {
    const html = renderizar(costosBase({
      margenDisponible: false,
      mensajeMargen: 'Falta <b>precio</b> <img src=x onerror=alert(1)>'
    }));

    assert.match(html, /Falta &lt;b&gt;precio&lt;\/b&gt; &lt;img src=x onerror=alert\(1\)&gt;/);
    assert.equal(html.includes('<b>precio</b>'), false);
    assert.equal(html.includes('<img src=x'), false);
  });

  it('muestra el mensajeMargen aunque margenDisponible no venga explícito como false', () => {
    const html = renderizar(costosBase({
      margenDisponible: undefined,
      mensajeMargen: 'Margen no disponible.'
    }));

    assert.match(html, /Sin precio/);
    assert.match(html, /Margen no disponible\./);
  });

  it('con ventas registradas muestra ventas, ingreso real, margen real y rentabilidad real', () => {
    const html = renderizar(costosBase({
      margenDisponible: true,
      margenEstimadoARS: 150000,
      margenEstimadoUSD: 150,
      rentabilidadProyectada: 25,
      ventasDisponibles: true,
      cantidadVentas: 3,
      toneladasVendidas: 45.5,
      ingresoRealARS: 1500000,
      ingresoRealUSD: 1500,
      margenRealARS: 400000,
      margenRealUSD: 400,
      rentabilidadReal: 36.4
    }));

    assert.match(html, /Ventas registradas/);
    assert.match(html, />3</);
    assert.match(html, /Toneladas vendidas: 45,50 tn/);
    assert.match(html, /Ingreso real ARS/);
    assert.match(html, /\$ 1\.500\.000,00/);
    assert.match(html, /Ingreso real USD: USD 1\.500,00/);
    assert.match(html, /Margen real ARS/);
    assert.match(html, /\$ 400\.000,00/);
    assert.match(html, /Margen real USD: USD 400,00/);
    assert.match(html, /Rentabilidad real/);
    assert.match(html, /36,4%/);
    assert.equal(html.includes('Sin ventas registradas'), false);
    assert.equal(html.includes('No calculable'), false);
  });

  it('sin ventas registradas muestra el estado Sin ventas sin inventar valores', () => {
    const html = renderizar(costosBase({
      margenDisponible: false,
      ventasDisponibles: false
    }));

    assert.match(html, /Sin ventas registradas/);
    assert.equal(html.includes('Ingreso real ARS'), false);
    assert.equal(html.includes('Margen real ARS'), false);
    assert.equal(html.includes('Rentabilidad real'), false);
    assert.equal(html.includes('No calculable'), false);
  });

  it('con ventas reales y valores null muestra No calculable en ingreso, margen y rentabilidad', () => {
    const html = renderizar(costosBase({
      margenDisponible: false,
      ventasDisponibles: true,
      cantidadVentas: 1,
      toneladasVendidas: 10,
      ingresoRealARS: null,
      ingresoRealUSD: null,
      margenRealARS: null,
      margenRealUSD: null,
      rentabilidadReal: null
    }));

    assert.match(html, /Ventas registradas/);
    assert.match(html, /Toneladas vendidas: 10,00 tn/);
    assert.equal((html.match(/No calculable/g) || []).length, 5);
    assert.equal(html.includes('Sin ventas registradas'), false);
    assert.match(html, /Ingreso real ARS/);
    assert.match(html, /Margen real ARS/);
    assert.match(html, /Rentabilidad real/);
  });
});

describe('guardas estáticas de reporteCampos.js', () => {
  test('usa margenDisponible/mensajeMargen escapado y mantiene CSP/XSS', () => {
    assert.match(fuenteJs, /costos\.margenDisponible === true/);
    assert.match(fuenteJs, /'No calculable'/);
    assert.match(fuenteJs, /escapeHtml\(costos\.mensajeMargen\)/);
    assert.match(fuenteJs, /costos\.ventasDisponibles === true/);
    assert.match(fuenteJs, /Sin ventas registradas/);
    assert.match(fuenteJs, /Ingreso real ARS/);
    assert.match(fuenteJs, /Margen real ARS/);
    assert.match(fuenteJs, /Rentabilidad real/);
    assert.match(fuenteJs, /escapeHtml\(ingresoRealARS\)/);
    assert.match(fuenteJs, /escapeHtml\(margenRealARS\)/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(
      fuenteJs,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});
