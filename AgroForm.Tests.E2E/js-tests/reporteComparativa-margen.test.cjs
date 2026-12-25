'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'reporteComparativa.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Reporte', 'ComparativaCampos.cshtml');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function crearEntorno() {
  const state = {
    ready: [],
    tbodyRows: [],
    tbodyHtml: '',
    aviso: { html: '', classes: new Set(['alert', 'alert-info', 'small', 'd-none']) },
    xlsx: { hojas: [], libro: null, archivo: null }
  };

  const canvas = { getContext() { return {}; } };
  const documento = {
    getElementById(id) {
      if (id === 'chartRendimiento' || id === 'chartCostos') return canvas;
      if (id === 'selectorMoneda') return { value: 'ARS' };
      return null;
    },
    querySelectorAll() { return []; },
    querySelector() { return null; },
    body: {}
  };

  function crearWrapper(selector) {
    if (selector === '#tablaBody') {
      const wrapper = {
        length: 1,
        empty() { state.tbodyRows = []; return wrapper; },
        append(html) { state.tbodyRows.push(html); return wrapper; },
        html(val) {
          if (arguments.length === 0) return state.tbodyHtml;
          state.tbodyHtml = val;
          return wrapper;
        },
        on() { return wrapper; }
      };
      return wrapper;
    }

    if (selector === '#avisoMargen') {
      const wrapper = {
        length: 1,
        html(val) {
          if (arguments.length === 0) return state.aviso.html;
          state.aviso.html = val;
          return wrapper;
        },
        addClass(clase) { state.aviso.classes.add(clase); return wrapper; },
        removeClass(clase) { state.aviso.classes.delete(clase); return wrapper; },
        toggleClass(clase, cond) {
          if (cond === undefined) {
            if (state.aviso.classes.has(clase)) state.aviso.classes.delete(clase);
            else state.aviso.classes.add(clase);
          } else if (cond) {
            state.aviso.classes.add(clase);
          } else {
            state.aviso.classes.delete(clase);
          }
          return wrapper;
        }
      };
      return wrapper;
    }

    const wrapper = {
      length: 1,
      html(val) { if (arguments.length === 0) return ''; return wrapper; },
      text() { return wrapper; },
      empty() { return wrapper; },
      append() { return wrapper; },
      attr() { return wrapper; },
      on() { return wrapper; },
      off() { return wrapper; },
      val() { return ''; },
      trigger() { return wrapper; },
      find() { return wrapper; },
      addClass() { return wrapper; },
      removeClass() { return wrapper; }
    };
    return wrapper;
  }

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) { state.ready.push(fn); return this; },
        on() { return this; }
      };
    }
    if (typeof arg === 'function') {
      return {
        ready(fn) { state.ready.push(fn); return this; }
      };
    }
    return crearWrapper(arg);
  }
  $.ajax = function () { return {}; };
  $.each = function (lista, fn) {
    if (Array.isArray(lista)) lista.forEach((valor, indice) => fn(indice, valor));
    return lista;
  };

  const XLSX = {
    utils: {
      aoa_to_sheet(rows) {
        const ws = { rows };
        state.xlsx.hojas.push(rows);
        return ws;
      },
      book_new() { return { sheets: [] }; },
      book_append_sheet(wb, ws, name) { wb.sheets.push({ name, ws }); }
    },
    writeFile(wb, filename) {
      state.xlsx.libro = wb;
      state.xlsx.archivo = filename;
    }
  };

  const Chart = function () {
    this.destroy = function () {};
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
    Chart,
    XLSX
  });
  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return { state, contexto };
}

function filaBase(overrides = {}) {
  return {
    idCampo: 1,
    campo: 'Campo Norte',
    idLote: 10,
    lote: 'Lote 1',
    superficieHa: 100,
    cultivo: 'Soja',
    idCultivo: 1,
    fechaSiembra: '2026-11-01T00:00:00',
    fechaCosecha: '2026-04-01T00:00:00',
    rendimientoTonHa: 3.5,
    rendimientoTotalTon: 350,
    totalFertilizantesKgHa: 100,
    totalPulverizacionesLtsHa: 2,
    costoTotalARS: 100000,
    costoTotalUSD: 100,
    costoPorHaARS: 1000,
    costoPorHaUSD: 1,
    ingresoEstimadoARS: 1500000,
    ingresoEstimadoUSD: 1500,
    margenBrutoARS: 1400000,
    margenBrutoUSD: 1400,
    margenDisponible: true,
    mensajeMargen: null,
    cantidadLabores: 5,
    rankingRendimiento: 1,
    ...overrides
  };
}

describe('reporteComparativa.js: ingreso estimado y margen bruto', () => {
  it('renderiza ingreso estimado y margen bruto en ARS y USD con formato es-AR', () => {
    const entorno = crearEntorno();
    entorno.contexto.renderizarTabla([filaBase()]);
    const fila = entorno.state.tbodyRows.join('\n');

    assert.match(fila, /<span class="valor-ars">\$ 1\.500\.000<\/span>/);
    assert.match(fila, /<span class="valor-usd" style="display: none;">US\$ 1\.500,00<\/span>/);
    assert.match(fila, /<span class="valor-ars">\$ 1\.400\.000<\/span>/);
    assert.match(fila, /<span class="valor-usd" style="display: none;">US\$ 1\.400,00<\/span>/);
  });

  it('cuando margenDisponible=false muestra - y no valores engañosos, con aviso escapado', () => {
    const entorno = crearEntorno();
    const mensaje = 'Falta <b>precio</b> <img src=x onerror=alert(1)>';

    entorno.contexto.renderizarDatos([
      filaBase({
        margenDisponible: false,
        mensajeMargen: mensaje,
        ingresoEstimadoARS: 9999999,
        ingresoEstimadoUSD: 9999,
        margenBrutoARS: 8888888,
        margenBrutoUSD: 8888
      })
    ]);

    const fila = entorno.state.tbodyRows.join('\n');
    assert.equal(fila.includes('9.999.999'), false);
    assert.equal(fila.includes('8.888.888'), false);
    assert.equal(fila.includes('9.999,00'), false);
    assert.equal(fila.includes('8.888,00'), false);

    const celdasNoCalculables = fila.match(
      /<span class="text-muted" title="Falta &lt;b&gt;precio&lt;\/b&gt; &lt;img src=x onerror=alert\(1\)&gt;">-<\/span>/g
    ) || [];
    assert.equal(celdasNoCalculables.length, 2);

    assert.equal(entorno.state.aviso.classes.has('d-none'), false);
    assert.match(entorno.state.aviso.html, /Falta &lt;b&gt;precio&lt;\/b&gt; &lt;img src=x onerror=alert\(1\)&gt;/);
    assert.equal(entorno.state.aviso.html.includes('<b>precio</b>'), false);
    assert.equal(entorno.state.aviso.html.includes('<img src=x'), false);
  });

  it('trata como no calculable cuando falta margenDisponible y muestra el aviso', () => {
    const entorno = crearEntorno();
    entorno.contexto.renderizarDatos([
      filaBase({
        margenDisponible: undefined,
        mensajeMargen: 'Margen no disponible.'
      })
    ]);

    const fila = entorno.state.tbodyRows.join('\n');
    assert.equal((fila.match(/<span class="text-muted"[^>]*>-<\/span>/g) || []).length, 2);
    assert.equal(entorno.state.aviso.classes.has('d-none'), false);
    assert.match(entorno.state.aviso.html, /Margen no disponible\./);
  });

  it('oculta el aviso cuando todos los lotes tienen margen disponible', () => {
    const entorno = crearEntorno();
    entorno.contexto.renderizarDatos([filaBase()]);

    assert.equal(entorno.state.aviso.classes.has('d-none'), true);
    assert.equal(entorno.state.aviso.html, '');
  });

  it('asigna claves de ordenamiento a las nuevas columnas', () => {
    const entorno = crearEntorno();
    assert.equal(entorno.contexto.getSortKey(14), 'ingresoEstimadoARS');
    assert.equal(entorno.contexto.getSortKey(15), 'margenBrutoARS');
  });

  it('construirFilasExportacion incluye ingreso y margen en ARS y USD', () => {
    const entorno = crearEntorno();

    const filasARS = entorno.contexto.construirFilasExportacion([filaBase()], 'ARS');
    assert.equal(filasARS.length, 2);
    assert.equal(filasARS[0].length, 15);
    assert.equal(filasARS[0][13], 'Ingreso Estimado ($)');
    assert.equal(filasARS[0][14], 'Margen Bruto ($)');
    assert.equal(filasARS[1][13], '$ 1.500.000');
    assert.equal(filasARS[1][14], '$ 1.400.000');

    const filasUSD = entorno.contexto.construirFilasExportacion([filaBase()], 'USD');
    assert.equal(filasUSD[0][13], 'Ingreso Estimado (US$)');
    assert.equal(filasUSD[0][14], 'Margen Bruto (US$)');
    assert.equal(filasUSD[1][13], 'US$ 1.500,00');
    assert.equal(filasUSD[1][14], 'US$ 1.400,00');
  });

  it('construirFilasExportacion marca No calculable cuando margenDisponible=false', () => {
    const entorno = crearEntorno();
    const filas = entorno.contexto.construirFilasExportacion([
      filaBase({
        margenDisponible: false,
        mensajeMargen: 'Sin precio de grano configurado.',
        ingresoEstimadoARS: 9999999,
        margenBrutoARS: 8888888
      })
    ], 'ARS');

    assert.equal(filas[1][13], 'No calculable');
    assert.equal(filas[1][14], 'No calculable');
  });

  it('exportarExcel usa los datos actuales y la moneda seleccionada', () => {
    const entorno = crearEntorno();
    vm.runInContext(
      'datosActuales = ' + JSON.stringify([filaBase()]) + '; monedaActual = "USD";',
      entorno.contexto
    );

    entorno.contexto.exportarExcel();

    assert.equal(entorno.state.xlsx.archivo, 'Comparativa_Campos_Lotes.xlsx');
    assert.equal(entorno.state.xlsx.hojas.length, 1);
    const filas = entorno.state.xlsx.hojas[0];
    assert.equal(filas[0][13], 'Ingreso Estimado (US$)');
    assert.equal(filas[0][14], 'Margen Bruto (US$)');
    assert.equal(filas[1][13], 'US$ 1.500,00');
    assert.equal(filas[1][14], 'US$ 1.400,00');
    assert.equal(entorno.state.xlsx.libro.sheets[0].name, 'Comparativa');
  });
});

describe('guardas estáticas de comparativa de campos', () => {
  test('la vista incluye columnas de ingreso/margen y el aviso sin HTML crudo', () => {
    assert.match(fuenteVista, /Ingreso Estimado/);
    assert.match(fuenteVista, /Margen Bruto/);
    assert.match(fuenteVista, /id="avisoMargen"/);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
  });

  test('el JS escapa mensajeMargen y mantiene CSP/XSS', () => {
    assert.match(fuenteJs, /margenDisponible === true/);
    assert.match(fuenteJs, /escapeHtml\(mensajeMargen\)/);
    assert.match(fuenteJs, /Ingreso Estimado/);
    assert.match(fuenteJs, /Margen Bruto/);
    assert.match(fuenteJs, /XLSX\.utils\.aoa_to_sheet/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.innerHTML\s*=/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(
      fuenteJs,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});
