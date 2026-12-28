'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

function leerJs(...partes) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', ...partes), 'utf8');
}
function leerVista(...partes) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'Views', ...partes), 'utf8');
}

const fuenteAplicaciones = leerJs('views', 'reporteAplicaciones.js');
const fuenteCosecha = leerJs('views', 'reporteCosecha.js');
const vistaAplicaciones = leerVista('Reporte', 'Aplicaciones.cshtml');
const vistaCosecha = leerVista('Reporte', 'Cosecha.cshtml');

function escapeHtmlTest(valor) {
  if (valor === null || valor === undefined) return '';
  return String(valor)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
    .replace(/`/g, '&#96;');
}
function colorHexSeguroTest(valor, porDefecto) {
  return /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/.test(valor || '')
    ? valor
    : (porDefecto === undefined ? '#6c757d' : porDefecto);
}
function iconoPhSeguroTest(valor, porDefecto) {
  let icono = String(valor || '');
  if (icono.indexOf('ph-') !== 0) icono = 'ph-' + icono;
  return /^ph-[a-z0-9-]+$/i.test(icono) ? icono : (porDefecto || 'ph-info');
}

function crearEntorno(fuente, opciones = {}) {
  const state = {
    ready: [],
    ajax: [],
    handlers: [],
    chartInstances: [],
    chartDestroyed: 0,
    alerts: [],
    consoleErrors: [],
    timeouts: [],
    htmlSets: [],
    xlsx: [],
    pdfs: [],
    canvasCalls: [],
    modalCalls: []
  };
  const registro = new Map();
  const colecciones = new Map();

  function crearNodo(tag) {
    const nodo = {
      _esNodo: true,
      tag: tag || 'div',
      attrs: {},
      props: {},
      datos: {},
      clases: new Set(),
      hijos: [],
      listeners: [],
      texto: '',
      _html: '',
      style: {},
      value: '',
      checked: false,
      visible: true
    };
    nodo.classList = {
      add(clase) { for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.add(c); },
      remove(clase) { for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.delete(c); },
      contains(clase) { return nodo.clases.has(clase); }
    };
    nodo.setAttribute = (k, v) => { nodo.attrs[k] = v; };
    nodo.getAttribute = (k) => (nodo.attrs[k] !== undefined ? nodo.attrs[k] : null);
    return nodo;
  }

  function agregarClases(nodo, valor) {
    for (const c of String(valor || '').split(/\s+/).filter(Boolean)) nodo.clases.add(c);
  }

  function aplicarProps(nodo, props) {
    if (!props) return;
    for (const [k, v] of Object.entries(props)) {
      if (k === 'class') agregarClases(nodo, v);
      else if (k === 'text') nodo.texto = v === null || v === undefined ? '' : String(v);
      else if (k === 'html') nodo._html = v === null || v === undefined ? '' : String(v);
      else if (k === 'value') { nodo.attrs.value = v; nodo.value = v; }
      else if (k === 'checked') { nodo.checked = !!v; nodo.attrs.checked = v; }
      else {
        nodo.attrs[k] = v;
        if (k.startsWith('data-')) nodo.datos[k.slice(5)] = v;
      }
    }
  }

  function agregarHijo(nodoPadre, arg) {
    if (arg === null || arg === undefined) return;
    if (arg && arg._esWrapper) {
      for (const n of arg._nodos) { n._padre = nodoPadre; nodoPadre.hijos.push(n); }
      return;
    }
    if (arg && arg._esNodo) {
      arg._padre = nodoPadre;
      nodoPadre.hijos.push(arg);
      return;
    }
    if (typeof arg === 'string') {
      const fragmento = crearNodo('#html');
      fragmento._html = arg;
      fragmento.texto = arg;
      nodoPadre.hijos.push(fragmento);
      return;
    }
    if (Array.isArray(arg)) { arg.forEach((a) => agregarHijo(nodoPadre, a)); return; }
    const fragmento = crearNodo('#html');
    fragmento.texto = String(arg);
    nodoPadre.hijos.push(fragmento);
  }

  function crearNodoDeDef(selector, def = {}) {
    if (def && def._esNodo) { def._selector = def._selector || selector; return def; }
    const nodo = crearNodo(def.tag || 'div');
    nodo._selector = selector;
    if (def.datos) Object.assign(nodo.datos, def.datos);
    if (def.attrs) Object.assign(nodo.attrs, def.attrs);
    if (def.clases) def.clases.forEach((c) => nodo.clases.add(c));
    if (def.texto !== undefined) nodo.texto = String(def.texto);
    if (def.value !== undefined) nodo.value = def.value;
    if (def.visible !== undefined) nodo.visible = !!def.visible;
    return nodo;
  }

  if (opciones.colecciones) {
    for (const [selector, defs] of Object.entries(opciones.colecciones)) {
      colecciones.set(selector, defs.map((def) => crearNodoDeDef(selector, def)));
    }
  }

  function obtenerNodosSelector(selector) {
    if (selector.includes(',')) {
      return selector.split(',').flatMap((parte) => obtenerNodosSelector(parte.trim()));
    }
    if (colecciones.has(selector)) return colecciones.get(selector);
    if (registro.has(selector)) return [registro.get(selector)];
    if (selector.startsWith('#')) {
      const n = crearNodo('div');
      n._selector = selector;
      n.attrs.id = selector.slice(1);
      registro.set(selector, n);
      return [n];
    }
    return [];
  }

  function crearWrapper(nodos, selector) {
    const w = {
      _esWrapper: true,
      length: nodos.length,
      _nodos: nodos,
      _selector: selector || (nodos[0] && nodos[0]._selector) || '',
      text(valor) {
        if (!arguments.length) return nodos.map((n) => n.texto).join('');
        for (const n of nodos) {
          n.texto = valor === null || valor === undefined ? '' : String(valor);
          n.hijos = [];
          n._html = '';
        }
        return w;
      },
      html(valor) {
        if (!arguments.length) return nodos.map((n) => n._html).join('');
        for (const n of nodos) {
          n._html = valor === null || valor === undefined ? '' : String(valor);
          n.hijos = [];
          state.htmlSets.push({ selector: w._selector, valor: n._html });
        }
        return w;
      },
      empty() {
        for (const n of nodos) { n.hijos = []; n._html = ''; n.texto = ''; }
        return w;
      },
      append(...args) {
        for (const n of nodos) for (const a of args) agregarHijo(n, a);
        return w;
      },
      attr(nombre, valor) {
        if (typeof nombre === 'object' && nombre !== null) {
          for (const n of nodos) aplicarProps(n, nombre);
          return w;
        }
        if (arguments.length === 1) return nodos[0] ? nodos[0].attrs[nombre] : undefined;
        for (const n of nodos) n.attrs[nombre] = valor;
        return w;
      },
      data(clave, valor) {
        if (!nodos[0]) return arguments.length === 1 ? undefined : w;
        const n = nodos[0];
        if (arguments.length === 1) {
          if (Object.prototype.hasOwnProperty.call(n.datos, clave)) return n.datos[clave];
          if (n.attrs[clave] !== undefined) return n.attrs[clave];
          if (n.attrs['data-' + clave] !== undefined) return n.attrs['data-' + clave];
          return undefined;
        }
        for (const nn of nodos) nn.datos[clave] = valor;
        return w;
      },
      prop(nombre, valor) {
        if (arguments.length === 1) {
          const n = nodos[0];
          if (!n) return undefined;
          if (nombre === 'disabled') return n.disabled;
          return n.props[nombre];
        }
        for (const n of nodos) {
          n.props[nombre] = valor;
          if (nombre === 'disabled') n.disabled = !!valor;
        }
        return w;
      },
      val(valor) {
        if (!arguments.length) return nodos[0] ? nodos[0].value : undefined;
        for (const n of nodos) n.value = valor;
        return w;
      },
      addClass(clases) { for (const n of nodos) agregarClases(n, clases); return w; },
      removeClass(clases) {
        for (const n of nodos) for (const c of String(clases || '').split(/\s+/).filter(Boolean)) n.clases.delete(c);
        return w;
      },
      show() { for (const n of nodos) n.visible = true; return w; },
      hide() { for (const n of nodos) n.visible = false; return w; },
      is(sel) {
        const n = nodos[0];
        if (!n) return false;
        if (sel === ':hidden') return n.visible === false;
        if (sel === ':visible') return n.visible !== false;
        return false;
      },
      on(evento, a, b) {
        const delegado = typeof a === 'string' ? a : null;
        const fn = typeof a === 'function' ? a : b;
        if (nodos.length === 0) {
          state.handlers.push({ selector: w._selector, evento, delegado, fn, nodo: null });
        } else {
          for (const n of nodos) {
            const h = { selector: n._selector || w._selector, evento, delegado, fn, nodo: n };
            n.listeners.push(h);
            state.handlers.push(h);
          }
        }
        return w;
      },
      off() { return w; },
      click(fn) {
        if (typeof fn === 'function') return w.on('click', fn);
        return w;
      },
      each(fn) { nodos.forEach((n, i) => fn.call(n, i, n)); return w; },
      find(sel) {
        const encontrados = [];
        const visitar = (n) => {
          for (const h of n.hijos) {
            if (sel === 'p' && h.tag === 'p') encontrados.push(h);
            visitar(h);
          }
        };
        for (const n of nodos) visitar(n);
        if (encontrados.length === 0 && nodos.length > 0 && sel === 'p') {
          const hijo = crearNodo('p');
          hijo._selector = w._selector + ' p';
          nodos[0].hijos.push(hijo);
          return crearWrapper([hijo], hijo._selector);
        }
        const wrapper = crearWrapper(encontrados, `${w._selector} ${sel}`);
        if (encontrados.length) wrapper._selector = encontrados[0]._selector || wrapper._selector;
        return wrapper;
      },
      closest(sel) {
        const encontrados = [];
        for (const n of nodos) {
          let actual = n;
          while (actual) {
            if (sel === '.page-item' && actual.clases.has('page-item')) { encontrados.push(actual); break; }
            actual = actual._padre;
          }
        }
        return crearWrapper(encontrados, sel);
      },
      slideUp() { return w.hide(); },
      slideDown() { return w.show(); },
      modal(accion) { state.modalCalls.push({ selector: w._selector, accion }); return w; }
    };
    nodos.forEach((n, i) => Object.defineProperty(w, i, { value: n, enumerable: false, configurable: true }));
    return w;
  }

  const documento = {
    _esDocumento: true,
    readyState: 'complete',
    querySelectorAll(sel) {
      if (opciones.domQueryAll) return opciones.domQueryAll(sel);
      return [];
    },
    getElementById(id) {
      if (opciones.getElementById) return opciones.getElementById(id);
      return null;
    }
  };
  const docWrapper = {
    _esWrapper: true,
    _nodos: [],
    length: 0,
    ready(fn) { state.ready.push(fn); return docWrapper; },
    on() { return docWrapper; }
  };

  function $(arg, props) {
    if (arg === documento) return docWrapper;
    if (typeof arg === 'function') { state.ready.push(arg); return docWrapper; }
    if (arg && arg._esWrapper) return arg;
    if (arg && arg._esNodo) return crearWrapper([arg], arg._selector);
    if (typeof arg === 'string') {
      const limpio = arg.trim();
      if (limpio.startsWith('<')) {
        const match = limpio.match(/^<\s*([a-zA-Z0-9]+)/);
        const tag = match ? match[1].toLowerCase() : 'div';
        const nodo = crearNodo(tag);
        if (limpio.length > tag.length + 2) {
          nodo._html = limpio;
          nodo.texto = limpio;
        }
        if (props) aplicarProps(nodo, props);
        return crearWrapper([nodo]);
      }
      return crearWrapper(obtenerNodosSelector(limpio), limpio);
    }
    return crearWrapper([], '');
  }

  function ajaxJq(registroAjax) {
    const resultado = {
      done(fn) { registroAjax._done = fn; if (registroAjax._autoDone) fn(registroAjax._autoDone); return resultado; },
      fail(fn) { registroAjax._fail = fn; if (registroAjax._autoFail) fn(registroAjax._autoFail); return resultado; },
      always(fn) { registroAjax._always = fn; return resultado; }
    };
    return resultado;
  }
  $.ajax = function (opcionesAjax) {
    state.ajax.push(opcionesAjax);
    return ajaxJq(opcionesAjax);
  };
  $.get = function (url, cb) {
    const opcionesAjax = { url, type: 'GET' };
    if (typeof cb === 'function') opcionesAjax.success = cb;
    state.ajax.push(opcionesAjax);
    return ajaxJq(opcionesAjax);
  };
  $.getJSON = function (url, cb) {
    const opcionesAjax = { url, type: 'GET', dataType: 'json' };
    if (typeof cb === 'function') opcionesAjax.success = cb;
    state.ajax.push(opcionesAjax);
    return ajaxJq(opcionesAjax);
  };
  $.each = function (coleccion, fn) {
    if (Array.isArray(coleccion)) coleccion.forEach((v, i) => fn.call(v, i, v));
    return coleccion;
  };
  $.fn = {};

  function ChartFake(ctx, config) {
    this.ctx = ctx;
    this.config = config;
    this.destroyed = false;
    this.resized = 0;
    this.destroy = () => {
      this.destroyed = true;
      state.chartDestroyed += 1;
    };
    this.resize = () => { this.resized += 1; };
    state.chartInstances.push(this);
  }

  const contexto = {
    window: null,
    document: documento,
    $,
    jQuery: $,
    Chart: ChartFake,
    ChartDataLabels: { id: 'datalabels' },
    console: {
      error(...args) { state.consoleErrors.push(args); },
      log() {}
    },
    setTimeout(fn, ms) { state.timeouts.push({ fn, ms }); return state.timeouts.length; },
    clearTimeout() {},
    alert(mensaje) { state.alerts.push(mensaje); },
    event: null,
    escapeHtml: escapeHtmlTest,
    colorHexSeguro: colorHexSeguroTest,
    iconoPhSeguro: iconoPhSeguroTest,
    JSON,
    Promise,
    Date,
    Number,
    String,
    Array,
    Object,
    Math,
    parseInt,
    parseFloat,
    isNaN
  };
  contexto.window = contexto;

  contexto.XLSX = {
    utils: {
      book_new() { return { sheets: [] }; },
      json_to_sheet(data) { return { data, cols: null }; },
      book_append_sheet(wb, ws, nombre) { wb.sheets.push({ nombre, ws }); }
    },
    writeFile(wb, nombre) { state.xlsx.push({ wb, nombre }); }
  };
  contexto.html2canvas = function (element, opts) {
    state.canvasCalls.push({ element, opts });
    return Promise.resolve({
      width: 800,
      height: 600,
      toDataURL() { return 'data:image/png;base64,AAAA'; }
    });
  };
  class JsPDFFake {
    constructor(orientacion, unidad, formato) {
      this.orientacion = orientacion;
      this.unidad = unidad;
      this.formato = formato;
      this.images = [];
      this.pages = 0;
      this.internal = {
        pageSize: {
          getWidth: () => 297,
          getHeight: () => 210
        }
      };
    }
    addImage(img, fmt, x, y, w, h) { this.images.push({ img, fmt, x, y, w, h }); }
    addPage() { this.pages += 1; }
    save(nombre) { state.pdfs.push({ doc: this, nombre }); }
  }
  contexto.window.jspdf = { jsPDF: JsPDFFake };

  if (opciones.modelo) {
    const idDato = opciones.idDato || 'reporteAplicacionesData';
    const original = contexto.document.getElementById;
    contexto.document.getElementById = (id) => {
      if (id === idDato) {
        return { dataset: { model: typeof opciones.modelo === 'string' ? opciones.modelo : JSON.stringify(opciones.modelo) } };
      }
      if (opciones.canvas) return { id, getContext: () => ({ canvas: {} }) };
      return original(id);
    };
  }

  vm.runInContext(fuente, vm.createContext(contexto), { filename: opciones.filename || 'reporte.js' });
  state.ready.forEach((fn) => fn());

  return {
    contexto,
    state,
    $,
    crearNodo,
    getNodo(selector) { return $(selector)._nodos[0]; },
    setVal(selector, valor) { $(selector).val(valor); },
    ajaxDe(url) { return state.ajax.filter((a) => a.url === url); },
    ultimoAjax() { return state.ajax[state.ajax.length - 1]; },
    handler(selector, evento = 'click', delegado = null, indice = 0) {
      const lista = state.handlers.filter(
        (h) => h.selector === selector && h.evento === evento && (h.delegado || null) === delegado
      );
      return lista[indice] || lista[0];
    },
    click(selector, indice = 0) {
      const handlers = state.handlers.filter(
        (h) => h.selector === selector && h.evento === 'click' && !h.delegado
      );
      const h = handlers[indice] || handlers[0];
      assert.ok(h, `falta click ${selector}`);
      return h.fn.call(h.nodo, { preventDefault() {} });
    },
    trigger(selector, evento, indice = 0) {
      const handlers = state.handlers.filter(
        (h) => h.selector === selector && h.evento === evento && !h.delegado
      );
      const h = handlers[indice] || handlers[0];
      assert.ok(h, `falta ${evento} ${selector}`);
      return h.fn.call(h.nodo, { preventDefault() {} });
    }
  };
}

function htmlDeNodo(nodo) {
  let out = nodo._html || '';
  for (const h of nodo.hijos) out += htmlDeNodo(h);
  return out;
}
function cuerpoJson(call) { return JSON.parse(call.data); }
function plano(valor) { return JSON.parse(JSON.stringify(valor)); }
function fechaEsAR(valor) {
  return new Date(valor).toLocaleDateString('es-AR', { day: '2-digit', month: '2-digit', year: 'numeric' });
}
function sinFetchNiInnerHtml(fuente, nombre) {
  assert.doesNotMatch(fuente, /\bfetch\s*\(/, `${nombre} usa fetch`);
  assert.doesNotMatch(fuente, /\binnerHTML\b/, `${nombre} usa innerHTML`);
  assert.doesNotMatch(fuente, /\beval\s*\(/, `${nombre} usa eval`);
  assert.doesNotMatch(
    fuente,
    /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
    `${nombre} referencia CDN`
  );
}
function verificarVistaReporte(vista, script, nombre) {
  assert.ok(vista.includes(`<script src="${script}" asp-append-version="true"></script>`), `${nombre} debe cargar ${script}`);
  assert.match(vista, /id="reporte(?:Aplicaciones|Cosecha)Data"/);
  assert.match(vista, /data-model="/);
  assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i, `${nombre} tiene script inline`);
  assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i, `${nombre} tiene handler inline`);
  assert.doesNotMatch(vista, /@Html\.Raw/, `${nombre} usa Html.Raw`);
  assert.doesNotMatch(
    vista,
    /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
    `${nombre} referencia CDN`
  );
  assert.match(vista, /~\/lib\/chart\.js\/4\.6\.3\/chart\.umd\.min\.js/);
  assert.match(vista, /~\/lib\/xlsx\/0\.20\.3\/xlsx\.full\.min\.js/);
  assert.match(vista, /~\/lib\/html2canvas\/1\.4\.1\/html2canvas\.min\.js/);
  assert.match(vista, /~\/lib\/jspdf\/4\.2\.1\/jspdf\.umd\.min\.js/);
}

const MALICIOSO = '<img src=x onerror=alert(1)>';

describe('Reporte de Aplicaciones', () => {
  function entornoAplicaciones(opciones = {}) {
    return crearEntorno(fuenteAplicaciones, Object.assign({
      filename: 'reporteAplicaciones.js',
      canvas: true,
      idDato: 'reporteAplicacionesData'
    }, opciones));
  }

  const reporteOk = {
    kpis: {
      totalAplicaciones: 12,
      totalPulverizaciones: 8,
      totalFertilizaciones: 4,
      totalLitrosAplicados: 1500,
      totalKgAplicados: 300,
      costoTotalARS: 100000,
      costoTotalUSD: 100,
      costoPromedioPorHaARS: 5000,
      productoMasAplicado: MALICIOSO,
      nutrienteMasAplicado: 'Urea',
      totalLotes: 3,
      superficieTotalTratadaHa: 50
    },
    datosAplicaciones: [
      {
        idTipoActividad: 3,
        tipoActividadIcono: 'ph-drop-half',
        tipoActividad: MALICIOSO,
        fecha: '2026-12-20T10:00:00',
        lote: MALICIOSO,
        campo: MALICIOSO,
        cultivo: MALICIOSO,
        productoAplicado: MALICIOSO,
        dosis: 2.5,
        unidadDosis: 'L',
        cantidadTotal: 100,
        unidadCantidad: 'L',
        costoARS: 5000,
        costoUSD: 5,
        responsable: MALICIOSO,
        observacion: MALICIOSO
      }
    ],
    paginacion: { totalRegistros: 45, totalPaginas: 3, paginaActual: 2 },
    timeline: [
      {
        color: '#ff0000',
        icono: 'ph-drop',
        tipoActividad: MALICIOSO,
        descripcion: MALICIOSO,
        responsable: MALICIOSO,
        fecha: '2026-12-20',
        lote: MALICIOSO,
        campania: MALICIOSO,
        cultivo: MALICIOSO,
        costoARS: 1234.5
      }
    ],
    analisisInsumos: [
      {
        producto: MALICIOSO,
        tipoProducto: 'Fertilizante',
        cantidadTotal: 100,
        unidad: 'kg',
        costoTotalARS: 3000,
        costoTotalUSD: 3,
        cantidadAplicaciones: 2,
        cantidadLotes: 1,
        cultivoPrincipal: MALICIOSO,
        campaniaPrincipal: MALICIOSO
      }
    ],
    costosPorProducto: [{ producto: 'Glifosato', costoARS: 1000, color: '#0d6efd' }],
    distribucionPorTipo: [{ tipo: 'Pulverización', cantidad: 2, color: '#0d6efd', porcentaje: 100 }],
    aplicacionesTimeline: [{ periodo: 'Dic', cantidadPulverizaciones: 2, cantidadFertilizaciones: 1 }],
    comparativaPorCampania: [{ campania: '2025/26', pulverizaciones: 2, fertilizaciones: 1 }],
    comparativaPorCampo: [{ campo: 'Campo X', totalAplicaciones: 3 }],
    trazabilidad: [
      {
        color: '#198754',
        icono: 'ph-flask',
        tipoActividad: MALICIOSO,
        lote: MALICIOSO,
        campo: MALICIOSO,
        campania: MALICIOSO,
        fecha: '2026-12-20',
        productoAplicado: MALICIOSO,
        dosis: 2,
        cantidadTotal: 50,
        costoARS: 1000,
        responsable: MALICIOSO,
        registrationDate: '2026-12-20T10:00:00',
        modificationDate: '2026-12-21T11:00:00',
        modificationUser: MALICIOSO
      }
    ]
  };

  it('lee el modelo JSON embebido y tolera JSON inválido', () => {
    const env = entornoAplicaciones({ modelo: { campanias: [{ id: 1, nombre: 'C1' }] } });
    assert.equal(env.contexto.window.aplicacionesModel.campanias.length, 1);

    const roto = entornoAplicaciones({ modelo: '{no-json' });
    assert.equal(roto.contexto.window.aplicacionesModel, undefined);
    assert.equal(roto.state.consoleErrors.length, 1);
  });

  it('carga filtros y lotes por campo, y paginación/orden en el payload', () => {
    const env = entornoAplicaciones({ modelo: { campanias: [] } });
    const changeCampo = env.handler('#filtroCampo', 'change');
    assert.ok(changeCampo);

    env.setVal('#filtroCampo', '');
    changeCampo.fn.call(env.getNodo('#filtroCampo'));
    assert.equal(env.state.ajax.length, 0, 'sin campo no debe consultar lotes');
    assert.equal(env.getNodo('#filtroLote').value, '');

    env.setVal('#filtroCampo', '5');
    changeCampo.fn.call(env.getNodo('#filtroCampo'));
    const get = env.state.ajax.find((a) => a.url === '/Reporte/GetLotesByCampo/5');
    assert.ok(get);
    assert.equal(get.type, 'GET');
    // mientras carga, el select queda deshabilitado
    assert.equal(env.getNodo('#filtroLote').props.disabled, true);
    get._done({ success: true, data: [{ id: 1, nombre: 'Lote A' }, { id: 2, nombre: 'Lote B' }] });
    assert.equal(env.getNodo('#filtroLote').props.disabled, false);
    const loteSelect = env.getNodo('#filtroLote');
    assert.ok(loteSelect.hijos.some((h) => h.texto === 'Lote A' && String(h.value) === '1'));

    // También acepta arreglo directo
    get._done([{ id: 3, nombre: 'Lote C' }]);
    assert.ok(env.getNodo('#filtroLote').hijos.some((h) => h.texto === 'Lote C'));

    env.state.ajax.length = 0;
    env.setVal('#filtroCampania', '4');
    env.setVal('#filtroCampo', '5');
    env.setVal('#filtroLote', '1');
    env.setVal('#filtroCultivo', '2');
    env.setVal('#filtroTipoAplicacion', '3');
    env.setVal('#filtroProducto', '7');
    env.setVal('#filtroFechaDesde', '2026-01-01');
    env.setVal('#filtroFechaHasta', '2026-12-31');
    env.contexto.irPagina(2);
    const cargar = env.ajaxDe('/Reporte/GetAplicacionesData')[0];
    assert.ok(cargar);
    assert.equal(cargar.type, 'POST');
    assert.equal(cargar.contentType, 'application/json');
    assert.deepEqual(cuerpoJson(cargar), {
      IdCampania: '4',
      IdCampo: '5',
      IdLote: '1',
      IdCultivo: '2',
      IdTipoAplicacion: '3',
      IdProducto: '7',
      FechaDesde: '2026-01-01',
      FechaHasta: '2026-12-31',
      OrdenarPor: 'Fecha',
      OrdenDireccion: 'desc',
      Pagina: 2,
      TamanoPagina: 20
    });
  });

  it('renderiza KPIs, tabla, paginación, timeline, insumos, gráficos y trazabilidad escapando datos', () => {
    const env = entornoAplicaciones({ modelo: { campanias: [] } });
    env.contexto.cargarDatos();
    const call = env.ajaxDe('/Reporte/GetAplicacionesData')[0];
    assert.equal(call.type, 'POST');
    call.success({ success: true, object: reporteOk });

    assert.equal(env.getNodo('#reportContent').visible, true);
    assert.equal(env.getNodo('#emptyState').visible, false);
    assert.equal(env.getNodo('#loadingState').visible, false);

    const htmlKpis = htmlDeNodo(env.getNodo('#kpisSection'));
    assert.ok(htmlKpis.includes('Total Aplicaciones'));
    assert.ok(htmlKpis.includes('&lt;img src=x onerror=alert(1)&gt;'));
    assert.ok(!htmlKpis.includes('<img src=x'));

    const htmlTabla = htmlDeNodo(env.getNodo('#tablaBody'));
    assert.ok(htmlTabla.includes(fechaEsAR('2026-12-20T10:00:00')));
    assert.ok(htmlTabla.includes('&lt;img src=x onerror=alert(1)&gt;'));
    assert.ok(!htmlTabla.includes('<img src=x'));
    assert.ok(htmlTabla.includes('$ 5.000,00'));

    const htmlPag = htmlDeNodo(env.getNodo('#paginacionContainer'));
    assert.ok(htmlPag.includes('Mostrando 21-40 de 45 registros'));
    assert.ok(htmlPag.includes('data-page="3"'));
    assert.match(htmlPag, /page-item active[^>]*>[\s\S]*data-page="2"/);

    const htmlTimeline = htmlDeNodo(env.getNodo('#timelineContainer'));
    assert.ok(htmlTimeline.includes('&lt;img src=x'));
    assert.ok(!htmlTimeline.includes('<img src=x'));

    const htmlInsumos = htmlDeNodo(env.getNodo('#insumosBody'));
    assert.ok(htmlInsumos.includes('Fertilizante'));
    assert.ok(htmlInsumos.includes('&lt;img src=x'));
    assert.ok(!htmlInsumos.includes('<img src=x'));

    const htmlTraz = htmlDeNodo(env.getNodo('#trazabilidadContainer'));
    assert.ok(htmlTraz.includes('&lt;img src=x'));
    assert.ok(!htmlTraz.includes('<img src=x'));
    assert.ok(htmlTraz.includes('Mod:'));

    assert.ok(env.state.chartInstances.length >= 8, 'debe crear gráficos de dashboard y full');
    const labels = env.state.chartInstances.map((c) => c.config.data.datasets[0].label);
    assert.ok(labels.filter((l) => l === 'Costo ARS').length === 2);
  });

  it('muestra estado vacío con mensaje y error de red sin exponer datos', () => {
    const env = entornoAplicaciones({ modelo: { campanias: [] } });
    env.contexto.cargarDatos();
    const call = env.ajaxDe('/Reporte/GetAplicacionesData')[0];
    call.success({ success: false });
    assert.equal(env.getNodo('#emptyState').visible, true);
    assert.equal(env.getNodo('#reportContent').visible, false);
    assert.ok(env.getNodo('#emptyState').hijos[0].texto.includes('No se encontraron aplicaciones'));

    call.error();
    assert.equal(env.getNodo('#loadingState').visible, false);
    assert.ok(env.getNodo('#emptyState').hijos.some((h) => h.texto.includes('Error al cargar los datos')));
  });

  it('formatea números y fechas es-AR correctamente y tolera valores inválidos', () => {
    const env = entornoAplicaciones({ modelo: { campanias: [] } });
    assert.equal(env.contexto.formatoNumero(null), '0');
    assert.equal(env.contexto.formatoNumero(undefined), '0');
    assert.equal(env.contexto.formatoNumero('abc'), '0');
    assert.equal(
      env.contexto.formatoNumero(1234.5),
      (1234.5).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
    );
    assert.equal(env.contexto.formatDate(null), '-');
    assert.equal(env.contexto.formatDate('no-fecha'), 'no-fecha');
    assert.equal(env.contexto.formatDate('2026-12-20'), fechaEsAR('2026-12-20'));
    assert.equal(env.contexto.formatDateTime(null), '-');
    assert.ok(env.contexto.formatDateTime('2026-12-20T10:00:00').includes(fechaEsAR('2026-12-20T10:00:00')));
  });

  it('exporta Excel con los datos y PDF solo si hay datos renderizados', async () => {
    const env = entornoAplicaciones({ modelo: { campanias: [] } });
    env.click('#btnExportarExcelAplicaciones');
    assert.equal(env.state.alerts.at(-1), 'No hay datos para exportar. Genere el reporte primero.');
    env.click('#btnExportarPDFAplicaciones');
    assert.equal(env.state.alerts.at(-1), 'No hay datos para exportar. Genere el reporte primero.');

    env.contexto.cargarDatos();
    env.ajaxDe('/Reporte/GetAplicacionesData')[0].success({ success: true, object: reporteOk });
    env.click('#btnExportarExcelAplicaciones');
    assert.equal(env.state.xlsx.length, 1);
    assert.match(env.state.xlsx[0].nombre, /^Reporte_Aplicaciones_\d{4}-\d{2}-\d{2}\.xlsx$/);
    const hoja = env.state.xlsx[0].wb.sheets[0];
    assert.equal(hoja.nombre, 'Aplicaciones');
    assert.equal(hoja.ws.data[0]['Lote'], MALICIOSO);
    assert.equal(hoja.ws.data[0]['Fecha'], fechaEsAR('2026-12-20T10:00:00'));

    env.click('#btnExportarPDFAplicaciones');
    await new Promise((resolve) => setImmediate(resolve));
    assert.equal(env.state.pdfs.length, 1);
    assert.match(env.state.pdfs[0].nombre, /^Reporte_Aplicaciones_\d{4}-\d{2}-\d{2}\.pdf$/);
    assert.equal(env.state.pdfs[0].doc.images.length, 1);
  });

  it('cumple contrato CSP/seguridad y la vista Aplicaciones es self-host', () => {
    sinFetchNiInnerHtml(fuenteAplicaciones, 'reporteAplicaciones.js');
    assert.match(fuenteAplicaciones, /\$\.ajax\s*\(/);
    assert.match(fuenteAplicaciones, /escapeHtml\(/);
    assert.match(fuenteAplicaciones, /iconoPhSeguro\(/);
    assert.match(fuenteAplicaciones, /colorHexSeguro\(/);
    verificarVistaReporte(vistaAplicaciones, '~/js/views/reporteAplicaciones.js', 'Reporte/Aplicaciones.cshtml');
  });
});

describe('Reporte de Cosecha', () => {
  function entornoCosecha(opciones = {}) {
    return crearEntorno(fuenteCosecha, Object.assign({
      filename: 'reporteCosecha.js',
      canvas: true,
      idDato: 'reporteCosechaData'
    }, opciones));
  }

  const modeloCosecha = {
    campanias: [{ id: 1, nombre: '2025/26' }],
    campos: [{ id: 2, nombre: 'Campo A' }],
    cultivos: [{ id: 3, nombre: 'Maíz' }]
  };

  const cosechaOk = {
    kpis: {
      rendimientoPromedioTonHa: 9.5,
      rendimientoMaximoTonHa: 11.25,
      rendimientoMinimoTonHa: 7,
      produccionTotalTon: 95.5,
      superficieTotalCosechadaHa: 10,
      humedadPromedio: 13.5,
      variacionVsCampaniaAnterior: 5.2,
      campaniaActual: '2025/26',
      campaniaAnterior: '2024/25',
      lotesConRendimiento: 2,
      totalLotes: 3,
      loteMejorRendimiento: MALICIOSO,
      lotePeorRendimiento: 'Lote Malo'
    },
    datosLotes: [
      {
        rankingRendimiento: 1,
        lote: MALICIOSO,
        campo: MALICIOSO,
        cultivo: MALICIOSO,
        campania: MALICIOSO,
        rendimientoTonHa: 9.5,
        produccionTotalTon: 95,
        superficieCosechadaHa: 10,
        humedadGrano: 13.2,
        fechaCosecha: '2026-12-20',
        tendencia: 'subiendo'
      }
    ],
    paginacion: { totalPaginas: 3, paginaActual: 2, tieneAnterior: true, tieneSiguiente: true, tamanoPagina: 20, totalRegistros: 45 },
    rendimientoPorCultivo: [{ cultivo: 'Maíz', rendimientoPromedioTonHa: 9.5, color: '#4CAF50', cantidadLotes: 2, superficieTotalHa: 10 }],
    rendimientoPorCampania: [{ campania: '2025/26', rendimientoPromedioTonHa: 9.5, cantidadCosechas: 2 }],
    rendimientoPorCampo: [{ campo: 'Campo A', rendimientoPromedioTonHa: 9.5, cantidadLotes: 2 }],
    evolucionRendimiento: [
      { periodo: MALICIOSO, campania: MALICIOSO, cultivo: MALICIOSO, rendimientoTonHa: 9.5, humedadPromedio: 13.5, superficieHa: 10 }
    ],
    indicadores: [
      {
        titulo: MALICIOSO,
        tipo: 'X',
        mensaje: MALICIOSO,
        recomendacion: MALICIOSO,
        severidad: 'Alta',
        color: '#ff0000',
        icono: 'ph-warning'
      },
      { titulo: 'Baja', mensaje: 'ok', severidad: 'desconocida', color: 'red', icono: '<script>' }
    ],
    rankingLotes: [{ posicion: 1, lote: 'Lote 1', campo: 'Campo A', cultivo: 'Maíz', rendimientoTonHa: 9.5 }]
  };

  it('inicializa filtros desde el modelo, consulta rendimiento y tolera JSON inválido', () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    assert.equal(env.contexto.window.rendimientoCosechaModel.campos[0].nombre, 'Campo A');
    assert.equal(env.getNodo('#filtroCampania').hijos[0].texto, '2025/26');
    assert.equal(env.getNodo('#filtroCampo').hijos[0].texto, 'Campo A');
    assert.equal(env.getNodo('#filtroCultivo').hijos[0].texto, 'Maíz');

    const init = env.ajaxDe('/Reporte/GetRendimientoCosechaData')[0];
    assert.ok(init);
    assert.equal(init.type, 'POST');
    assert.equal(init.contentType, 'application/json');
    assert.deepEqual(cuerpoJson(init), {
      idCampania: null,
      idCampo: null,
      idLote: null,
      idCultivo: null,
      fechaDesde: null,
      fechaHasta: null,
      ordenarPor: 'RendimientoTonHa',
      ordenDireccion: 'desc',
      pagina: 1,
      tamanoPagina: 20
    });

    const roto = entornoCosecha({ modelo: '{roto' });
    assert.equal(roto.contexto.window.rendimientoCosechaModel, undefined);
    assert.equal(roto.state.consoleErrors.length, 1);
  });

  it('los filtros disparan búsqueda, cargan lotes por campo y limpiar reinicia valores', () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    env.setVal('#filtroCampania', '1');
    env.trigger('#filtroCampania', 'change');
    assert.equal(cuerpoJson(env.ultimoAjax()).idCampania, 1);

    env.setVal('#filtroCampo', '2');
    env.trigger('#filtroCampo', 'change');
    const getLotes = env.ajaxDe('/Reporte/GetLotesByCampo/2')[0];
    assert.ok(getLotes);
    getLotes.success({ success: true, data: [{ id: 7, nombre: 'Lote 7' }] });
    assert.ok(env.getNodo('#filtroLote').hijos.some((h) => h.texto === 'Lote 7' && String(h.value) === '7'));
    assert.equal(cuerpoJson(env.ultimoAjax()).idCampo, 2);

    env.setVal('#filtroCultivo', '3');
    env.trigger('#filtroCultivo', 'change');
    assert.equal(cuerpoJson(env.ultimoAjax()).idCultivo, 3);

    env.setVal('#filtroFechaDesde', '2026-01-01');
    env.setVal('#filtroFechaHasta', '2026-12-31');
    env.setVal('#filtroLote', '7');
    env.contexto.irPagina(3);
    const conPagina = env.ultimoAjax();
    assert.equal(cuerpoJson(conPagina).pagina, 3);
    assert.equal(cuerpoJson(conPagina).fechaDesde, '2026-01-01');

    env.contexto.ordenarPor('lote');
    assert.equal(cuerpoJson(env.ultimoAjax()).ordenarPor, 'lote');
    assert.equal(cuerpoJson(env.ultimoAjax()).ordenDireccion, 'desc');
    assert.equal(cuerpoJson(env.ultimoAjax()).pagina, 1);
    env.contexto.ordenarPor('lote');
    assert.equal(cuerpoJson(env.ultimoAjax()).ordenDireccion, 'asc');

    env.click('#btnLimpiarFiltrosCosecha');
    const limpiar = env.ultimoAjax();
    const body = cuerpoJson(limpiar);
    assert.equal(body.idCampania, null);
    assert.equal(body.idCampo, null);
    assert.equal(body.fechaDesde, null);
    assert.equal(body.pagina, 1);
    assert.equal(env.getNodo('#filtroCampania').value, '');
    assert.equal(env.getNodo('#filtroCampo').value, '');
    assert.equal(env.getNodo('#filtroCultivo').value, '');
    assert.equal(env.getNodo('#filtroFechaDesde').value, '');
  });

  it('renderiza KPIs, tabla, paginación, evolución e indicadores escapando datos', () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    const init = env.ajaxDe('/Reporte/GetRendimientoCosechaData')[0];
    init.success({ success: true, object: cosechaOk });

    const htmlKpis = htmlDeNodo(env.getNodo('#kpiContainer'));
    assert.ok(htmlKpis.includes('9.50'));
    assert.ok(htmlKpis.includes('+5.2%'));
    assert.ok(htmlKpis.includes('kpi-trend-up'));
    assert.ok(!htmlKpis.includes('<img src=x'), 'lote mejor escapado');
    assert.ok(htmlKpis.includes('&lt;img src=x'));

    const htmlTabla = htmlDeNodo(env.getNodo('#tablaContainer'));
    assert.ok(htmlTabla.includes('table-cosecha'));
    assert.ok(htmlTabla.includes(fechaEsAR('2026-12-20')));
    assert.ok(htmlTabla.includes('&lt;img src=x'));
    assert.ok(!htmlTabla.includes('<img src=x'));
    assert.ok(htmlTabla.includes('ranking-1'));

    const htmlPag = htmlDeNodo(env.getNodo('#paginacionContainer'));
    assert.ok(htmlPag.includes('Mostrando 21-40 de 45 registros'));
    assert.ok(htmlPag.includes('data-page="3"'));
    assert.match(htmlPag, /class="btn-page active"[^>]*>2</);

    const htmlEvo = htmlDeNodo(env.getNodo('#evolucionContainer'));
    assert.ok(htmlEvo.includes('Evolución Histórica'));
    assert.ok(htmlEvo.includes('&lt;img src=x'));
    assert.ok(!htmlEvo.includes('<img src=x'));
    assert.ok(env.state.chartInstances.some((c) => c.config.type === 'line'));

    const htmlInd = htmlDeNodo(env.getNodo('#indicadoresContainer'));
    assert.ok(htmlInd.includes('&lt;img src=x'));
    assert.ok(!htmlInd.includes('<img src=x'));
    assert.ok(htmlInd.includes('indicator-severity-alta'));
    assert.ok(htmlInd.includes('indicator-severity-baja'), 'severidad desconocida se normaliza a baja');
    assert.match(htmlInd, /style="background:#6c757d22;color:#6c757d"/, 'color inválido usa fallback');
    assert.ok(htmlInd.includes('ph-info'), 'icono inválido usa fallback');
    assert.equal(env.getNodo('#indicadorCount').texto, '2');

    // Ejecuta renders diferidos (gráficos en resumen/gráficos) sin romper
    env.state.timeouts.forEach((t) => t.fn());
  });

  it('estado vacío de carga y de indicadores funciona sin datos', () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    env.ajaxDe('/Reporte/GetRendimientoCosechaData')[0].success({ success: false });
    assert.equal(env.getNodo('#emptyState').visible, true);
    assert.equal(env.getNodo('#loadingState').visible, false);

    env.ajaxDe('/Reporte/GetRendimientoCosechaData')[0].success({
      success: true,
      object: { kpis: null, datosLotes: [], paginacion: {}, indicadores: [] }
    });
    assert.ok(htmlDeNodo(env.getNodo('#kpiContainer')).includes('No hay datos KPI disponibles'));
    assert.ok(htmlDeNodo(env.getNodo('#tablaContainer')).includes('No hay datos disponibles'));
    assert.equal(env.getNodo('#indicadorCount').texto, '0');
    const evo = env.contexto.renderIndicadores([]);
    assert.ok(htmlDeNodo(env.getNodo('#indicadoresContainer')).includes('No se detectaron alertas'));
    assert.equal(evo, undefined);
  });

  it('formatDate y exportaciones Excel/PDF funcionan con datos cargados', async () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    assert.equal(env.contexto.formatDate(null), '-');
    assert.equal(env.contexto.formatDate('no-fecha'), 'no-fecha');
    assert.equal(env.contexto.formatDate('2026-12-20'), fechaEsAR('2026-12-20'));

    env.click('#btnExportarExcelCosecha');
    assert.equal(env.state.alerts.at(-1), 'No hay datos para exportar');
    env.click('#btnExportarPDFCosecha');
    assert.equal(env.state.alerts.at(-1), 'No hay datos para exportar');

    env.ajaxDe('/Reporte/GetRendimientoCosechaData')[0].success({ success: true, object: cosechaOk });
    env.click('#btnExportarExcelCosecha');
    assert.equal(env.state.xlsx.length, 1);
    assert.match(env.state.xlsx[0].nombre, /^Rendimiento_Cosecha_\d{4}-\d{2}-\d{2}\.xlsx$/);
    const nombres = env.state.xlsx[0].wb.sheets.map((s) => s.nombre);
    assert.deepEqual(plano(nombres), ['Rendimiento', 'KPIs', 'Rankings']);
    const hojaRend = env.state.xlsx[0].wb.sheets[0].ws.data[0];
    assert.equal(hojaRend['Lote'], MALICIOSO);
    assert.equal(hojaRend['Fecha Cosecha'], fechaEsAR('2026-12-20'));
    assert.equal(env.state.xlsx[0].wb.sheets[2].ws.data[0]['Posición'], 1);

    env.click('#btnExportarPDFCosecha');
    await new Promise((resolve) => setImmediate(resolve));
    assert.equal(env.state.pdfs.length, 1);
    assert.match(env.state.pdfs[0].nombre, /^Rendimiento_Cosecha_\d{4}-\d{2}-\d{2}\.pdf$/);
    assert.ok(env.state.pdfs[0].doc.images.length >= 1);
    assert.equal(env.state.canvasCalls.length, 1);
  });

  it('durante la carga inicial mantiene controles y lanza solo el POST de cosecha', () => {
    const env = entornoCosecha({ modelo: modeloCosecha });
    const total = env.state.ajax.length;
    assert.equal(total, 1);
    assert.equal(env.state.ajax[0].url, '/Reporte/GetRendimientoCosechaData');
  });

  it('cumple contrato CSP/seguridad y la vista Cosecha es self-host', () => {
    sinFetchNiInnerHtml(fuenteCosecha, 'reporteCosecha.js');
    assert.match(fuenteCosecha, /escapeHtml\(/);
    assert.match(fuenteCosecha, /colorHexSeguro\(/);
    assert.match(fuenteCosecha, /iconoPhSeguro\(/);
    verificarVistaReporte(vistaCosecha, '~/js/views/reporteCosecha.js', 'Reporte/Cosecha.cshtml');
  });
});
