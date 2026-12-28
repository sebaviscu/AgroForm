'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const JS = path.join(RAIZ_WEB, 'wwwroot', 'js');
const VISTAS = path.join(RAIZ_WEB, 'Views');

function leerJs(...partes) {
  return fs.readFileSync(path.join(JS, ...partes), 'utf8');
}
function leerVista(...partes) {
  return fs.readFileSync(path.join(VISTAS, ...partes), 'utf8');
}

const fuenteActividadReciente = leerJs('components', 'actividadReciente.js');
const fuenteCamposActividades = leerJs('components', 'camposActividades.js');
const fuenteLluvia = leerJs('components', 'lluvia.js');
const fuenteTablaGastos = leerJs('components', 'tablaGastos.js');

const vistaActividadReciente = leerVista('Shared', 'Components', 'ActividadReciente', 'Default.cshtml');
const vistaCamposActividades = leerVista('Shared', 'Components', 'CamposActividades', 'Default.cshtml');
const vistaLluvia = leerVista('Shared', 'Components', 'Lluvia', 'Default.cshtml');
const vistaTablaGastos = leerVista('Shared', 'Components', 'TablaGastos', 'Default.cshtml');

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
    intervalos: [],
    timeouts: [],
    popovers: [],
    tooltips: [],
    modalCalls: [],
    alerts: [],
    consoleErrors: [],
    removed: [],
    dataTables: {},
    htmlSets: [],
    reloads: 0
  };
  const registro = new Map();
  const colecciones = new Map();
  const ausentes = new Set(opciones.ausentes || []);
  const popoverExistentes = new Map(opciones.popoverExistentes || []);
  const tooltipExistentes = new Map(opciones.tooltipExistentes || []);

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
      disabled: false,
      visible: true,
      removed: false,
      customValidity: ''
    };
    nodo.classList = {
      add(clase) {
        for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.add(c);
      },
      remove(clase) {
        for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.delete(c);
      },
      contains(clase) {
        return nodo.clases.has(clase);
      }
    };
    nodo.setAttribute = (k, v) => {
      nodo.attrs[k] = v;
      if (k === 'class') nodo.clases = new Set(String(v).split(/\s+/).filter(Boolean));
    };
    nodo.getAttribute = (k) => (nodo.attrs[k] !== undefined ? nodo.attrs[k] : null);
    nodo.removeAttribute = (k) => { delete nodo.attrs[k]; };
    nodo.addEventListener = (tipo, fn) => {
      nodo.listeners.push({ evento: tipo, fn, nodo });
    };
    nodo.checkValidity = () => true;
    nodo.reset = () => { nodo.value = ''; };
    nodo.setCustomValidity = (msg) => { nodo.customValidity = msg; };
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
      else if (k === 'checked' || k === 'disabled' || k === 'required' || k === 'selected') {
        nodo.props[k] = v;
        nodo.attrs[k] = v;
        if (k === 'checked') nodo.checked = !!v;
        if (k === 'disabled') nodo.disabled = !!v;
      } else {
        nodo.attrs[k] = v;
        if (k.startsWith('data-')) nodo.datos[k.slice(5)] = v;
        if (k === 'title') nodo.props.title = v;
      }
    }
  }

  function registrarIdsDeHtml(html) {
    const regex = /<([a-zA-Z0-9]+)[^>]*\bid=["']([^"']+)["'][^>]*>/g;
    let m;
    while ((m = regex.exec(String(html)))) {
      const selector = '#' + m[2];
      ausentes.delete(selector);
      if (!registro.has(selector)) {
        const nodo = crearNodo(m[1].toLowerCase());
        nodo._selector = selector;
        nodo.attrs.id = m[2];
        registro.set(selector, nodo);
      }
    }
  }

  function agregarHijo(nodoPadre, arg) {
    if (arg === null || arg === undefined) return;
    if (arg && arg._esWrapper) {
      for (const n of arg._nodos) {
        n._padre = nodoPadre;
        nodoPadre.hijos.push(n);
      }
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
      registrarIdsDeHtml(arg);
      nodoPadre.hijos.push(fragmento);
      return;
    }
    if (Array.isArray(arg)) {
      arg.forEach((a) => agregarHijo(nodoPadre, a));
      return;
    }
    const fragmento = crearNodo('#html');
    fragmento.texto = String(arg);
    nodoPadre.hijos.push(fragmento);
  }

  function textoDeNodo(nodo) {
    let out = nodo.texto || '';
    if (nodo._html) out += nodo._html;
    for (const h of nodo.hijos) out += textoDeNodo(h);
    return out;
  }

  function crearNodoDeDef(selector, def = {}) {
    if (def && def._esNodo) {
      def._selector = def._selector || selector;
      return def;
    }
    const nodo = crearNodo(def.tag || 'div');
    nodo._selector = selector;
    if (def.datos) Object.assign(nodo.datos, def.datos);
    if (def.attrs) Object.assign(nodo.attrs, def.attrs);
    if (def.clases) def.clases.forEach((c) => nodo.clases.add(c));
    if (def.texto !== undefined) nodo.texto = String(def.texto);
    if (def.checked !== undefined) nodo.checked = !!def.checked;
    if (def.visible !== undefined) nodo.visible = !!def.visible;
    if (def.value !== undefined) nodo.value = def.value;
    return nodo;
  }

  if (opciones.colecciones) {
    for (const [selector, defs] of Object.entries(opciones.colecciones)) {
      colecciones.set(selector, defs.map((def) => crearNodoDeDef(selector, def)));
    }
  }

  function obtenerNodoSelector(selector) {
    if (colecciones.has(selector)) return colecciones.get(selector);
    if (registro.has(selector)) return [registro.get(selector)];
    if (ausentes.has(selector)) return [];
    if (selector === 'input[name="__RequestVerificationToken"]') {
      const n = crearNodo('input');
      n._selector = selector;
      n.value = opciones.token === undefined ? 'token-csrf' : opciones.token;
      registro.set(selector, n);
      return [n];
    }
    if (selector.startsWith('#')) {
      const n = crearNodo('div');
      n._selector = selector;
      n.attrs.id = selector.slice(1);
      registro.set(selector, n);
      return [n];
    }
    if (selector === 'body') {
      const n = crearNodo('body');
      n._selector = 'body';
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
          registrarIdsDeHtml(n._html);
        }
        return w;
      },
      empty() {
        for (const n of nodos) {
          n.hijos = [];
          n._html = '';
          n.texto = '';
        }
        return w;
      },
      append(...args) {
        for (const n of nodos) {
          for (const a of args) agregarHijo(n, a);
        }
        return w;
      },
      appendTo(sel) {
        const destinos = obtenerNodoSelector(sel);
        for (const d of destinos) for (const n of nodos) agregarHijo(d, n);
        return w;
      },
      attr(nombre, valor) {
        if (typeof nombre === 'object' && nombre !== null) {
          for (const n of nodos) aplicarProps(n, nombre);
          return w;
        }
        if (arguments.length === 1) {
          return nodos[0] ? nodos[0].attrs[nombre] : undefined;
        }
        for (const n of nodos) {
          n.attrs[nombre] = valor;
          if (nombre.startsWith('data-')) n.datos[nombre.slice(5)] = valor;
        }
        return w;
      },
      removeAttr(nombre) {
        for (const n of nodos) delete n.attrs[nombre];
        return w;
      },
      prop(nombre, valor) {
        if (arguments.length === 1) {
          const n = nodos[0];
          if (!n) return undefined;
          if (nombre === 'checked') return n.checked;
          if (nombre === 'disabled') return n.disabled;
          return n.props[nombre];
        }
        for (const n of nodos) {
          n.props[nombre] = valor;
          if (nombre === 'checked') n.checked = !!valor;
          if (nombre === 'disabled') n.disabled = !!valor;
        }
        return w;
      },
      val(valor) {
        if (!arguments.length) return nodos[0] ? nodos[0].value : undefined;
        for (const n of nodos) n.value = valor;
        return w;
      },
      data(clave, valor) {
        if (!nodos[0]) return arguments.length === 1 ? undefined : w;
        const n = nodos[0];
        if (arguments.length === 1) {
          if (Object.prototype.hasOwnProperty.call(n.datos, clave)) return n.datos[clave];
          if (n.attrs[clave] !== undefined) return n.attrs[clave];
          if (n.attrs['data-' + clave] !== undefined) return n.attrs['data-' + clave];
          const kebab = String(clave).replace(/[A-Z]/g, (m) => '-' + m.toLowerCase());
          if (n.attrs['data-' + kebab] !== undefined) return n.attrs['data-' + kebab];
          if (Object.prototype.hasOwnProperty.call(n.datos, kebab)) return n.datos[kebab];
          return undefined;
        }
        for (const nn of nodos) nn.datos[clave] = valor;
        return w;
      },
      css(propiedad, valor) {
        if (arguments.length === 1 && typeof propiedad === 'string') {
          return nodos[0] ? nodos[0].style[propiedad] : undefined;
        }
        for (const n of nodos) n.style[propiedad] = valor;
        return w;
      },
      addClass(clases) {
        for (const n of nodos) agregarClases(n, clases);
        return w;
      },
      removeClass(clases) {
        for (const n of nodos) {
          for (const c of String(clases || '').split(/\s+/).filter(Boolean)) n.clases.delete(c);
        }
        return w;
      },
      toggleClass(clases, condicion) {
        for (const n of nodos) {
          for (const c of String(clases || '').split(/\s+/).filter(Boolean)) {
            const activar = condicion === undefined ? !n.clases.has(c) : !!condicion;
            if (activar) n.clases.add(c);
            else n.clases.delete(c);
          }
        }
        return w;
      },
      show() {
        for (const n of nodos) n.visible = true;
        return w;
      },
      hide() {
        for (const n of nodos) n.visible = false;
        return w;
      },
      toggle(valor) {
        for (const n of nodos) {
          if (arguments.length === 0) n.visible = !n.visible;
          else n.visible = !!valor;
        }
        return w;
      },
      is(sel) {
        const n = nodos[0];
        if (!n) return false;
        if (sel === ':checked') return !!n.checked;
        if (sel === ':visible') return n.visible !== false;
        if (sel === ':hidden') return n.visible === false;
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
      off(evento) {
        for (const n of nodos) {
          n.listeners = n.listeners.filter((l) => l.evento !== evento);
        }
        return w;
      },
      click(fn) {
        if (typeof fn === 'function') return w.on('click', fn);
        return w;
      },
      each(fn) {
        nodos.forEach((n, i) => fn.call(n, i, n));
        return w;
      },
      find(sel) {
        const encontrados = [];
        const visitar = (n) => {
          for (const h of n.hijos) {
            if (coincide(h, sel)) encontrados.push(h);
            visitar(h);
          }
        };
        for (const n of nodos) visitar(n);
        const wrapper = crearWrapper(encontrados, `${w._selector} ${sel}`);
        if (encontrados.length) wrapper._selector = encontrados[0]._selector || wrapper._selector;
        return wrapper;
      },
      closest(sel) {
        const encontrados = [];
        for (const n of nodos) {
          let actual = n;
          while (actual) {
            if (coincide(actual, sel)) { encontrados.push(actual); break; }
            actual = actual._padre;
          }
          if (!encontrados.includes(n) && coincide(n, sel)) encontrados.push(n);
        }
        return crearWrapper(encontrados, sel);
      },
      remove() {
        for (const n of nodos) n.removed = true;
        state.removed.push(w._selector);
        return w;
      },
      slideUp() { return w.hide(); },
      slideDown() { return w.show(); },
      modal(accion) {
        state.modalCalls.push({ selector: w._selector, accion });
        return w;
      },
      DataTable(config) {
        const clave = w._selector;
        const tabla = {
          config,
          destroyed: false,
          drawCount: 0,
          destroy() { this.destroyed = true; },
          draw() { this.drawCount += 1; },
          ajax: { reload() { state.reloads += 1; } },
          api() {
            return {
              data() {
                return { count() { return (config && Array.isArray(config.data)) ? config.data.length : 0; } };
              }
            };
          }
        };
        state.dataTables[clave] = tabla;
        return tabla;
      },
      serializeArray() {
        const n = nodos[0];
        if (n && Array.isArray(n.serializeArrayResult)) return n.serializeArrayResult;
        return [];
      }
    };
    nodos.forEach((n, i) => {
      Object.defineProperty(w, i, { value: n, enumerable: false, configurable: true });
    });
    return w;
  }

  function coincide(nodo, sel) {
    if (!sel) return false;
    if (sel.startsWith('.')) return nodo.clases.has(sel.slice(1));
    if (sel.startsWith('#')) return nodo.attrs.id === sel.slice(1);
    return nodo.tag === sel.toLowerCase();
  }

  const documento = {
    _esDocumento: true,
    readyState: 'complete',
    querySelectorAll(sel) {
      if (opciones.domQueryAll) return opciones.domQueryAll(sel);
      return [];
    },
    querySelector(sel) {
      if (opciones.domQueryOne) return opciones.domQueryOne(sel);
      return null;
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
    on(evento, a, b) {
      const delegado = typeof a === 'string' ? a : null;
      const fn = typeof a === 'function' ? a : b;
      state.handlers.push({ scope: 'document', selector: 'document', evento, delegado, fn, nodo: null });
      return docWrapper;
    }
  };

  function $(arg, props) {
    if (arg === documento) return docWrapper;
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
          registrarIdsDeHtml(limpio);
        }
        if (props) aplicarProps(nodo, props);
        return crearWrapper([nodo]);
      }
      return crearWrapper(obtenerNodoSelector(limpio), limpio);
    }
    return crearWrapper([], '');
  }

  function ajaxJq(registroAjax) {
    const resultado = {
      done(fn) { registroAjax._done = fn; return resultado; },
      fail(fn) { registroAjax._fail = fn; return resultado; },
      always(fn) { registroAjax._always = fn; return resultado; }
    };
    return resultado;
  }
  function procesarAuto(opcionesAjax, registroAjax, resultado) {
    const auto = state.onAjax ? state.onAjax(opcionesAjax, state) : null;
    if (!auto) return;
    if ('ok' in auto) {
      if (typeof opcionesAjax.success === 'function') opcionesAjax.success(auto.ok, 'success', auto.xhr);
      if (typeof registroAjax._done === 'function') registroAjax._done(auto.ok);
    } else if ('error' in auto) {
      if (typeof opcionesAjax.error === 'function') opcionesAjax.error(auto.error, 'error', auto.error);
      if (typeof registroAjax._fail === 'function') registroAjax._fail(auto.error);
    }
    if (typeof opcionesAjax.complete === 'function') opcionesAjax.complete();
    return resultado;
  }
  $.ajax = function (opcionesAjax) {
    state.ajax.push(opcionesAjax);
    const registroAjax = opcionesAjax;
    const resultado = ajaxJq(registroAjax);
    const auto = state.onAjax ? state.onAjax(opcionesAjax, state) : null;
    if (auto) procesarAuto(opcionesAjax, registroAjax, resultado);
    return resultado;
  };
  $.get = function (url, cb) {
    const opcionesAjax = { url, type: 'GET' };
    if (typeof cb === 'function') opcionesAjax.success = cb;
    state.ajax.push(opcionesAjax);
    return procesarAuto(opcionesAjax, opcionesAjax, ajaxJq(opcionesAjax));
  };
  $.getJSON = function (url, cb) {
    const opcionesAjax = { url, type: 'GET', dataType: 'json' };
    if (typeof cb === 'function') opcionesAjax.success = cb;
    state.ajax.push(opcionesAjax);
    return procesarAuto(opcionesAjax, opcionesAjax, ajaxJq(opcionesAjax));
  };
  $.each = function (coleccion, fn) {
    if (Array.isArray(coleccion)) {
      coleccion.forEach((valor, indice) => fn.call(valor, indice, valor));
    } else if (coleccion && typeof coleccion === 'object') {
      Object.keys(coleccion).forEach((clave) => fn.call(coleccion[clave], clave, coleccion[clave]));
    }
    return coleccion;
  };
  $.fn = {};
  if (opciones.conDataTable) {
    const dataTables = new Set();
    $.fn.DataTable = {
      isDataTable(sel) {
        return dataTables.has(sel);
      }
    };
    $.fn.dataTable = { tables() { return { iterator() {} }; } };
  } else {
    $.fn.DataTable = undefined;
  }

  function Popover(el, opts) {
    state.popovers.push({ el, opts });
  }
  Popover.getInstance = (el) => popoverExistentes.get(el) || null;
  function Tooltip(el, opts) {
    state.tooltips.push({ el, opts });
  }
  Tooltip.getInstance = (el) => tooltipExistentes.get(el) || null;
  function Modal(el) {
    this.el = el;
    this.show = () => state.modalCalls.push({ selector: 'modal', accion: 'show' });
    this.hide = () => state.modalCalls.push({ selector: 'modal', accion: 'hide' });
  }

  const ventana = {};
  if (opciones.conApexCharts) {
    ventana.ApexCharts = function (el, config) {
      state.chartEl = el;
      state.chartConfig = config;
      state.chartRender = 0;
      state.chartOptions = [];
      state.chartSeries = [];
      this.render = () => { state.chartRender += 1; };
      this.updateOptions = (o) => { state.chartOptions.push(o); };
      this.updateSeries = (s) => { state.chartSeries.push(s); };
    };
  }
  if (opciones.bootstrap !== false) {
    ventana.bootstrap = { Popover, Tooltip, Modal };
  }

  const contexto = {
    window: null,
    document: documento,
    $,
    jQuery: $,
    bootstrap: ventana.bootstrap,
    ApexCharts: ventana.ApexCharts,
    console: {
      error(...args) { state.consoleErrors.push(args); },
      log() {}
    },
    setTimeout(fn, ms) { state.timeouts.push({ fn, ms }); return state.timeouts.length; },
    setInterval(fn, ms) {
      state.intervalos.push({ fn, ms });
      return state.intervalos.length;
    },
    clearInterval() {},
    alert(mensaje) { state.alerts.push(mensaje); },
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
    isNaN,
    decodeURIComponent,
    encodeURIComponent
  };
  contexto.window = contexto;

  vm.runInContext(fuente, vm.createContext(contexto), { filename: opciones.filename || 'componente.js' });
  state.ready.forEach((fn) => fn());

  return {
    contexto,
    state,
    coleccion(selector) {
      return colecciones.get(selector) || [];
    },
    ajaxDe(url) {
      return state.ajax.filter((a) => a.url === url);
    },
    handler(selector, evento = 'click', delegado = null) {
      return state.handlers.find(
        (h) => h.selector === selector && h.evento === evento && (h.delegado || null) === delegado
      );
    },
    handlerDelegado(delegado, evento = 'click') {
      return state.handlers.find((h) => h.delegado === delegado && h.evento === evento);
    },
    click(selector, indice = 0, evento = {}) {
      const handlers = state.handlers.filter(
        (h) => h.selector === selector && h.evento === 'click' && !h.delegado
      );
      const h = handlers[indice] || handlers[0];
      assert.ok(h, `falta handler click para ${selector}`);
      return h.fn.call(h.nodo, Object.assign({ preventDefault() {}, stopPropagation() {} }, evento));
    },
    clickDelegado(delegado, nodo, evento = {}) {
      const h = this.handlerDelegado(delegado, 'click');
      assert.ok(h, `falta handler delegado ${delegado}`);
      return h.fn.call(nodo, Object.assign({ preventDefault() {}, preventDefaultStub: true }, evento));
    },
    nodo(selector) {
      const env = this;
      const w = $(selector);
      return w._nodos[0];
    },
    textoDeNodo,
    atributosDeNodo(nodo, nombre) {
      const valores = [];
      const visitar = (n) => {
        if (n.attrs && n.attrs[nombre] !== undefined) valores.push(n.attrs[nombre]);
        n.hijos.forEach(visitar);
      };
      visitar(nodo);
      return valores;
    }
  };
}

function plano(valor) {
  return JSON.parse(JSON.stringify(valor));
}

function sinFetchNiInnerHtml(fuente, nombre) {
  assert.doesNotMatch(fuente, /\bfetch\s*\(/, `${nombre} usa fetch`);
  assert.doesNotMatch(fuente, /\binnerHTML\b/, `${nombre} usa innerHTML`);
  assert.doesNotMatch(
    fuente,
    /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
    `${nombre} referencia CDN`
  );
}

describe('Componente ActividadReciente', () => {
  it('al iniciar consulta /Actividad/GetRecent y programa recarga cada 120 s', () => {
    const env = crearEntorno(fuenteActividadReciente, { filename: 'actividadReciente.js' });
    assert.equal(env.state.ajax[0].url, '/Actividad/GetRecent');
    assert.equal(env.state.ajax[0].type, 'GET');
    assert.equal(env.state.intervalos.length, 1);
    assert.equal(env.state.intervalos[0].ms, 120000);
    env.state.intervalos[0].fn();
    assert.equal(env.state.ajax.length, 2);
  });

  it('renderiza actividades con texto escapado, popovers sin HTML y datos correctos', () => {
    const domPopovers = [{ _id: 1 }, { _id: 2 }];
    const env = crearEntorno(fuenteActividadReciente, {
      filename: 'actividadReciente.js',
      domQueryAll: (sel) => (sel === '[data-bs-toggle="popover"]' ? domPopovers : [])
    });
    const payload = '<img src=x onerror=alert(1)>';
    env.state.ajax[0].success({
      success: true,
      listObject: [
        {
          tipoActividad: 'Siembra ' + payload,
          detalle: 'Detalle ' + payload,
          observacion: 'Obs',
          responsable: 'Juan ' + payload,
          lote: 'Lote 1',
          fechaRelativa: 'Hoy',
          filtroTiempo: 'today',
          iconoTipoActividad: 'ph-seedling',
          iconoColorTipoActividad: '#fff;"><script>alert(1)</script>'
        },
        { tipoActividad: '', responsable: '', lote: '', detalle: '' }
      ]
    });

    assert.equal(env.nodo('#loadingActividades').visible, false);
    assert.equal(env.nodo('#listaActividades').visible, true);
    const lista = env.nodo('#listaActividades');
    assert.equal(lista.hijos.length, 2);
    assert.equal(lista.hijos[0].attrs['data-filter'], 'today');

    const texto = env.textoDeNodo(lista);
    assert.ok(texto.includes('Siembra ' + payload));
    assert.ok(texto.includes('Sin responsable'));
    assert.ok(texto.includes('Sin lote'));
    assert.ok(env.atributosDeNodo(lista, 'data-bs-content').some((v) => String(v).includes('Sin detalle disponible')));
    assert.ok(env.atributosDeNodo(lista, 'data-bs-content').some((v) => String(v).includes('Observacion: Obs')));
    assert.equal(env.state.popovers.length, 2);
    assert.equal(env.state.popovers[0].el, domPopovers[0]);
    assert.equal(env.state.popovers[1].el, domPopovers[1]);

    const htmlGuardado = [];
    const recorrer = (n) => {
      if (n._html) htmlGuardado.push(n._html);
      n.hijos.forEach(recorrer);
    };
    recorrer(lista);
    assert.ok(!htmlGuardado.some((h) => h.includes('<img')), 'no debe inyectar HTML dinámico');
    assert.equal(env.state.htmlSets.length, 0);
  });

  it('muestra estado vacío cuando no hay actividades y error controlado si falla AJAX', () => {
    const env = crearEntorno(fuenteActividadReciente, { filename: 'actividadReciente.js' });
    env.state.ajax[0].success({ success: true, listObject: [] });
    assert.equal(env.nodo('#sinActividades').visible, true);
    assert.equal(env.nodo('#listaActividades').hijos.length, 0);
    assert.equal(env.state.popovers.length, 0);

    const envError = crearEntorno(fuenteActividadReciente, { filename: 'actividadReciente.js' });
    envError.state.ajax[0].error({ status: 500, responseText: 'secreto' });
    assert.equal(envError.nodo('#loadingActividades').visible, false);
    assert.equal(envError.nodo('#sinActividades').visible, true);
    assert.equal(envError.nodo('#sinActividades')._html, '<p class="text-danger">Error al cargar actividades</p>');
    assert.equal(envError.state.consoleErrors.length, 1);
  });

  it('los filtros all/today/week controlan la visibilidad de los items y marcan el botón activo', () => {
    const env = crearEntorno(fuenteActividadReciente, {
      filename: 'actividadReciente.js',
      colecciones: {
        '[data-filter]': [
          { datos: { filter: 'today' }, clases: ['active'] },
          { datos: { filter: 'week' } }
        ],
        '.actividad-reciente-item': [
          { datos: { filter: 'today' } },
          { datos: { filter: 'week' } },
          { datos: { filter: 'older' } }
        ]
      }
    });
    const items = env.coleccion('.actividad-reciente-item');

    env.click('[data-filter]', 0);
    assert.equal(items[0].visible, true);
    assert.equal(items[1].visible, false);
    assert.equal(items[2].visible, false);
    assert.equal(env.coleccion('[data-filter]')[0].clases.has('active'), true);
    assert.equal(env.coleccion('[data-filter]')[1].clases.has('active'), false);

    env.click('[data-filter]', 1);
    assert.equal(items[0].visible, true);
    assert.equal(items[1].visible, true);
    assert.equal(items[2].visible, false);
  });

  it('cumple contrato de seguridad y la vista usa script local versionado', () => {
    sinFetchNiInnerHtml(fuenteActividadReciente, 'actividadReciente.js');
    assert.equal((fuenteActividadReciente.match(/\.html\s*\(/g) || []).length, 1);
    assert.match(fuenteActividadReciente, /\$\.ajax\s*\(/);
    assert.ok(fuenteActividadReciente.includes('/Actividad/GetRecent'));

    assert.match(vistaActividadReciente, /<script src="~\/js\/components\/actividadReciente\.js" asp-append-version="true"><\/script>/);
    assert.doesNotMatch(vistaActividadReciente, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vistaActividadReciente, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vistaActividadReciente, /@Html\.Raw/);
  });
});

describe('Componente CamposActividades', () => {
  const resultado = {
    success: true,
    listObject: [
      {
        id: 1,
        nombre: 'Campo Norte',
        ubicacion: 'Ruta 8',
        lotes: [
          {
            nombre: 'Lote A',
            superficieHectareas: 10,
            actividades: [
              { tipoActividad: 'Fertilización', fecha: '2026-12-10T10:00:00', idCicloCultivo: 2, cicloCultivoNombre: 'Trigo', iconoTipoActividad: 'ph-flask' },
              { tipoActividad: 'Siembra', fecha: '2026-12-20T10:00:00', idCicloCultivo: 2, cicloCultivoNombre: 'Trigo', iconoTipoActividad: 'ph-seedling', detalle: '<b>detalle</b>', observacion: 'obs' },
              { tipoActividad: 'Riego', fecha: '2026-12-15T10:00:00', idCicloCultivo: 1, cicloCultivoNombre: 'Soja' }
            ]
          },
          { nombre: 'Lote B', actividades: [] }
        ]
      }
    ]
  };

  it('consulta /Campo/GetCamposConLotesYActividades y renderiza campos, lotes, ciclos y actividades ordenadas', () => {
    const env = crearEntorno(fuenteCamposActividades, {
      filename: 'camposActividades.js',
      colecciones: { '[data-bs-toggle="popover"]': [], '[data-bs-toggle="tooltip"]': [] }
    });
    assert.equal(env.state.ajax[0].url, '/Campo/GetCamposConLotesYActividades');
    assert.equal(env.state.ajax[0].type, 'GET');

    env.state.ajax[0].success(resultado);
    assert.equal(env.nodo('#loadingCamposActividades').visible, false);
    const tbody = env.nodo('#camposLotesBody');
    assert.equal(tbody.hijos.length, 1);
    const texto = env.textoDeNodo(tbody);
    assert.ok(texto.includes('Campo Norte'));
    assert.ok(texto.includes('Ruta 8'));
    assert.ok(texto.includes('Lote A'));
    assert.ok(texto.includes('10 ha'));
    assert.ok(texto.includes('3 actividades'));
    assert.ok(texto.includes('Lote B'));
    assert.ok(texto.includes('No hay actividades registradas'));
    assert.ok(texto.includes('Soja'));
    assert.ok(texto.includes('Trigo'));
    assert.ok(texto.indexOf('Soja') < texto.indexOf('Trigo'), 'los ciclos se ordenan alfabéticamente');
    assert.ok(texto.indexOf('Siembra') < texto.indexOf('Fertilización'), 'actividades del ciclo más recientes primero');
    const tooltips = env.atributosDeNodo(tbody, 'title');
    assert.ok(tooltips.some((v) => /^(Hoy|Ayer|Hace \d+ d)/.test(String(v))));
    // El detalle viaja como atributo (texto) y no como HTML interpretado
    const htmlGuardado = [];
    const recorrer = (n) => {
      if (n._html) htmlGuardado.push(n._html);
      n.hijos.forEach(recorrer);
    };
    recorrer(tbody);
    assert.ok(!htmlGuardado.some((h) => h.includes('<b>detalle</b>')), 'detalle no debe insertarse como html');
  });

  it('muestra estado vacío, error y limpia lista al recargar', () => {
    const env = crearEntorno(fuenteCamposActividades, {
      filename: 'camposActividades.js',
      colecciones: { '[data-bs-toggle="popover"]': [], '[data-bs-toggle="tooltip"]': [] }
    });
    env.state.ajax[0].success({ success: true, listObject: [] });
    const tbody = env.nodo('#camposLotesBody');
    assert.ok(env.textoDeNodo(tbody).includes('No hay datos'));

    env.state.ajax[0].success({ success: false });
    assert.equal(env.nodo('#camposLotesList')._html, '<div class="alert alert-warning">No se pudieron cargar los datos</div>');

    env.state.ajax[0].error({}, 'error', new Error('x'));
    assert.equal(env.nodo('#camposLotesList')._html, '<div class="alert alert-danger">Error al cargar los datos</div>');
    assert.equal(env.state.consoleErrors.length, 1);
  });

  it('el filtro por campo delegado oculta campos que no coinciden y actualiza la etiqueta', () => {
    const env = crearEntorno(fuenteCamposActividades, {
      filename: 'camposActividades.js',
      colecciones: {
        '[data-bs-toggle="popover"]': [],
        '[data-bs-toggle="tooltip"]': [],
        '.campo-section': [
          { datos: { 'campo-id': 1 } },
          { datos: { 'campo-id': 2 } }
        ]
      }
    });
    const campos = env.coleccion('.campo-section');
    const nodoClick = { _esNodo: true, datos: { 'campo-id': 2 }, texto: 'Campo Sur' };
    env.clickDelegado('.filtro-campo-actividad', nodoClick);

    assert.equal(campos[0].visible, false);
    assert.equal(campos[1].visible, true);
    assert.equal(env.nodo('#filtroCampoActividadText').texto, 'Campo Sur');
    assert.equal(env.contexto.campoActual, 2);
  });

  it('inicializa popovers/tooltips con contenido en texto plano y destruye instancias previas', () => {
    const nodoPop = { _esNodo: true, attrs: { 'data-bs-trigger': 'focus' }, datos: { 'bs-trigger': 'focus', 'bs-html': 'false' }, style: {}, clases: new Set(), hijos: [], texto: '', _html: '' };
    const nodoTip = { _esNodo: true, attrs: {}, datos: {}, style: {}, clases: new Set(), hijos: [], texto: '', _html: '' };
    const disposers = [];
    const env = crearEntorno(fuenteCamposActividades, {
      filename: 'camposActividades.js',
      colecciones: {
        '[data-bs-toggle="popover"]': [nodoPop],
        '[data-bs-toggle="tooltip"]': [nodoTip]
      },
      popoverExistentes: [[nodoPop, { dispose() { disposers.push('popover'); } }]],
      tooltipExistentes: [[nodoTip, { dispose() { disposers.push('tooltip'); } }]]
    });

    env.state.ajax[0].success({ success: true, listObject: [] });
    assert.deepEqual(disposers, ['popover', 'tooltip']);
    assert.equal(env.state.popovers.length, 1);
    assert.equal(env.state.popovers[0].opts.container, 'body');
    assert.equal(env.state.popovers[0].opts.trigger, 'focus');
    assert.equal(env.state.popovers[0].opts.html, false);
    assert.equal(env.state.tooltips.length, 1);
  });

  it('cumple contrato de seguridad y la vista es local sin inline handlers', () => {
    sinFetchNiInnerHtml(fuenteCamposActividades, 'camposActividades.js');
    assert.ok(fuenteCamposActividades.includes('/Campo/GetCamposConLotesYActividades'));
    assert.match(fuenteCamposActividades, /\$\.ajax\s*\(/);
    assert.doesNotMatch(fuenteCamposActividades, /data-bs-html[^']*true/i);

    assert.match(vistaCamposActividades, /<script src="~\/js\/components\/camposActividades\.js" asp-append-version="true"><\/script>/);
    assert.doesNotMatch(vistaCamposActividades, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vistaCamposActividades, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vistaCamposActividades, /@Html\.Raw/);
  });
});

describe('Componente Lluvia', () => {
  function crearEntornoLluvia(opciones = {}) {
    const chartEl = { id: 'lluviaChart' };
    return crearEntorno(fuenteLluvia, Object.assign({
      filename: 'lluvia.js',
      conApexCharts: true,
      domQueryOne: (sel) => (sel === '#lluviaChart' ? chartEl : null),
      colecciones: {
        '.periodo-filter': [
          { datos: { period: 6 }, clases: ['active'], texto: '6 meses' },
          { datos: { period: 12 }, texto: '12 meses' }
        ]
      }
    }, opciones));
  }

  it('inicializa ApexCharts, consulta /RegistroClima/GetDatosLluvia con valores por defecto', () => {
    const env = crearEntornoLluvia();
    assert.equal(env.state.chartRender, 1);
    assert.equal(env.state.chartConfig.chart.type, 'bar');
    assert.deepEqual(plano(env.state.chartConfig.series), []);
    const llamada = env.state.ajax.find((a) => a.url === '/RegistroClima/GetDatosLluvia');
    assert.ok(llamada);
    assert.equal(llamada.type, 'GET');
    assert.deepEqual(plano(llamada.data), { meses: 6, campoId: 0 });
  });

  it('los formatters del gráfico distinguen lluvia (mm) de granizo (eventos)', () => {
    const env = crearEntornoLluvia();
    const cfg = env.state.chartConfig;
    const optsLluvia = { w: { config: { series: [{ name: 'Lluvia (mm)' }] } }, seriesIndex: 0 };
    const optsGranizo = { w: { config: { series: [{ name: 'Eventos de Granizo' }] } }, seriesIndex: 0 };
    assert.equal(cfg.dataLabels.formatter(0, optsLluvia), '');
    assert.equal(cfg.dataLabels.formatter(12, optsLluvia), '12 mm');
    assert.equal(cfg.dataLabels.formatter(3, optsGranizo), 3);
    assert.equal(cfg.tooltip.y.formatter(12, optsLluvia), '12 mm');
    assert.equal(cfg.tooltip.y.formatter(1, optsGranizo), '1 evento');
    assert.equal(cfg.tooltip.y.formatter(2, optsGranizo), '2 eventos');
    assert.equal(cfg.yaxis[0].labels.formatter(12.6), '13 mm');
    assert.equal(cfg.yaxis[1].labels.formatter(4.2), '4');
  });

  it('los filtros de período y campo recargan con los parámetros correctos y marcan activo', () => {
    const env = crearEntornoLluvia();
    env.state.ajax.length = 0;

    env.click('.periodo-filter', 1);
    assert.equal(env.state.ajax.length, 1);
    assert.deepEqual(plano(env.state.ajax[0].data), { meses: 12, campoId: 0 });
    assert.equal(env.coleccion('.periodo-filter')[1].clases.has('active'), true);
    assert.equal(env.coleccion('.periodo-filter')[0].clases.has('active'), false);

    env.state.ajax.length = 0;
    const nodoCampo = { _esNodo: true, datos: { 'campo-id': 45 }, texto: 'Campo Este' };
    env.clickDelegado('.filtro-campo', nodoCampo);
    assert.equal(env.state.ajax[0].data.meses, 12);
    assert.equal(env.state.ajax[0].data.campoId, 45);
    assert.equal(env.nodo('#filtroCampoText').texto, 'Campo Este');
  });

  it('actualiza gráfico, estadísticas y comparación histórica con clases correctas', () => {
    const env = crearEntornoLluvia();
    const datos = [
      { mes: 'Nov', totalLluvia: 10, cantidadGranizo: 1 },
      { mes: 'Dic', totalLluvia: 25.5, cantidadGranizo: 2 }
    ];
    env.state.ajax.find((a) => a.url === '/RegistroClima/GetDatosLluvia').success({
      success: true,
      data: datos,
      comparacionHistorica: { tieneDatosHistoricos: true, variacionPorcentaje: 12.34 }
    });

    assert.equal(env.nodo('#loadingClima').visible, false);
    assert.deepEqual(plano(env.state.chartOptions[0]), { xaxis: { categories: ['Nov', 'Dic'] } });
    assert.equal(env.state.chartSeries[0][0].name, 'Lluvia (mm)');
    assert.deepEqual(plano(env.state.chartSeries[0][0].data), [10, 25.5]);
    assert.equal(env.state.chartSeries[0][1].name, 'Eventos de Granizo');
    assert.deepEqual(plano(env.state.chartSeries[0][1].data), [1, 2]);
    assert.equal(env.nodo('#totalLluvia').texto, '35.5 mm');
    assert.equal(env.nodo('#totalGranizo').texto, '3');
    assert.equal(env.nodo('#promedioMensual').texto, '17.8 mm');

    const comp = env.nodo('#comparacionHistorica');
    assert.equal(comp.texto, '+12.3%');
    assert.equal(comp.clases.has('text-success'), true);
    assert.equal(comp.clases.has('text-danger'), false);

    const llamada = env.state.ajax.find((a) => a.url === '/RegistroClima/GetDatosLluvia');
    llamada.success({
      success: true,
      data: datos,
      comparacionHistorica: { tieneDatosHistoricos: true, variacionPorcentaje: -3.2 }
    });
    const comp2 = env.nodo('#comparacionHistorica');
    assert.equal(comp2.texto, '-3.2%');
    assert.equal(comp2.clases.has('text-danger'), true);
    assert.equal(comp2.clases.has('text-success'), false);

    llamada.success({
      success: true,
      data: datos,
      comparacionHistorica: { tieneDatosHistoricos: false, variacionPorcentaje: 50 }
    });
    const comp3 = env.nodo('#comparacionHistorica');
    assert.equal(comp3.texto, 'Sin datos');
    assert.equal(comp3.clases.has('text-secondary'), true);
    assert.equal(comp3.clases.has('text-danger'), false);

    llamada.success({
      success: true,
      data: datos,
      comparacionHistorica: { tieneDatosHistoricos: true, variacionPorcentaje: 0 }
    });
    assert.equal(env.nodo('#comparacionHistorica').texto, '0.0%');
  });

  it('en error oculta loading y no rompe la vista', () => {
    const env = crearEntornoLluvia();
    const llamada = env.state.ajax.find((a) => a.url === '/RegistroClima/GetDatosLluvia');
    llamada.error(new Error('boom'));
    assert.equal(env.nodo('#loadingClima').visible, false);
    assert.equal(env.state.consoleErrors.length, 1);
    assert.equal(env.state.htmlSets.length, 0);
  });

  it('cumple contrato CSP y la vista carga apexcharts self-host', () => {
    sinFetchNiInnerHtml(fuenteLluvia, 'lluvia.js');
    assert.ok(fuenteLluvia.includes('/RegistroClima/GetDatosLluvia'));
    assert.match(fuenteLluvia, /\$\.ajax\s*\(/);

    assert.match(vistaLluvia, /<script src="~\/js\/components\/lluvia\.js" asp-append-version="true"><\/script>/);
    assert.match(vistaLluvia, /~\/lib\/apexcharts\//);
    assert.doesNotMatch(vistaLluvia, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vistaLluvia, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vistaLluvia, /@Html\.Raw/);
  });
});

describe('Componente TablaGastos', () => {
  it('consulta /Gasto/GetGatosIndex, agrupa por descripción, ordena descendente y calcula total', () => {
    const env = crearEntorno(fuenteTablaGastos, { filename: 'tablaGastos.js' });
    assert.equal(env.nodo('#loadingTablaGastos').visible, true);
    assert.equal(env.state.ajax[0].url, '/Gasto/GetGatosIndex');
    assert.equal(env.state.ajax[0].type, 'GET');
    assert.equal(env.state.ajax[0].dataType, 'json');

    env.state.ajax[0].success({
      success: true,
      listObject: [
        { descripcion: 'Combustible', costoARS: 100, costoUSD: 10 },
        { descripcion: 'Semilla', costoARS: 200, costoUSD: 20 },
        { descripcion: 'Combustible', costoARS: 50, costoUSD: 5 },
        { descripcion: null, costoARS: 25, costoUSD: 2 }
      ]
    });

    assert.equal(env.nodo('#loadingTablaGastos').visible, false);
    assert.equal(env.nodo('#txtGastos').texto, '$ 375');
    const tbody = env.nodo('#tbodyResumenGastos');
    assert.equal(tbody.hijos.length, 3);
    const textos = tbody.hijos.map((tr) => env.textoDeNodo(tr));
    assert.ok(textos[0].includes('Semilla') && textos[0].includes('$ 200'));
    assert.ok(textos[1].includes('Combustible') && textos[1].includes('$ 150'));
    assert.ok(textos[2].includes('Sin descripción') && textos[2].includes('$ 25'));
  });

  it('muestra estado vacío y no renderiza si success es false', () => {
    const env = crearEntorno(fuenteTablaGastos, { filename: 'tablaGastos.js' });
    env.state.ajax[0].success({ success: true, listObject: [] });
    assert.ok(env.textoDeNodo(env.nodo('#tbodyResumenGastos')).includes('No hay datos'));

    const envFalse = crearEntorno(fuenteTablaGastos, { filename: 'tablaGastos.js' });
    envFalse.state.ajax[0].success({ success: false, listObject: [{ descripcion: 'X', costoARS: 1 }] });
    assert.equal(envFalse.nodo('#tbodyResumenGastos').hijos.length, 0);
  });

  it('formatearMoneda usa prefijo ARS/USD y 0 sin datos', () => {
    const env = crearEntorno(fuenteTablaGastos, { filename: 'tablaGastos.js' });
    assert.equal(env.contexto.formatearMoneda(1500, 'ARS'), '$ 1.500');
    assert.equal(env.contexto.formatearMoneda(1500, 'USD'), 'US$ 1.500');
    assert.equal(env.contexto.formatearMoneda(0, 'ARS'), '0');
    assert.equal(env.contexto.formatearMoneda(null, 'USD'), '0');
  });

  it('cambiarMoneda alterna visibilidad ARS/USD y recalcula la tabla con costoUSD', () => {
    const arsEls = [{ style: { display: 'inline' } }];
    const usdEls = [{ style: { display: 'none' } }];
    const selector = { value: 'USD' };
    const env = crearEntorno(fuenteTablaGastos, {
      filename: 'tablaGastos.js',
      getElementById: (id) => (id === 'selectorMoneda' ? selector : null)
    });
    env.contexto.document.querySelectorAll = (sel) => {
      if (sel === '.valor-ars') return arsEls;
      if (sel === '.valor-usd') return usdEls;
      return [];
    };

    env.state.ajax[0].success({
      success: true,
      listObject: [
        { descripcion: 'Combustible', costoARS: 1000, costoUSD: 10 },
        { descripcion: 'Semilla', costoARS: 2000, costoUSD: 2 }
      ]
    });
    assert.equal(env.nodo('#txtGastos').texto, '$ 3.000');

    env.contexto.cambiarMoneda();
    assert.equal(arsEls[0].style.display, 'none');
    assert.equal(usdEls[0].style.display, 'inline');
    assert.equal(env.nodo('#txtGastos').texto, 'US$ 12');
    const tbody = env.nodo('#tbodyResumenGastos');
    assert.ok(env.textoDeNodo(tbody.hijos[0]).includes('Combustible'));
    assert.ok(env.textoDeNodo(tbody.hijos[0]).includes('US$ 10'));
  });

  it('en error oculta loading, registra el error y cumple contrato CSP', () => {
    const env = crearEntorno(fuenteTablaGastos, { filename: 'tablaGastos.js' });
    env.state.ajax[0].error();
    assert.equal(env.nodo('#loadingTablaGastos').visible, false);
    assert.equal(env.state.consoleErrors.length, 1);

    sinFetchNiInnerHtml(fuenteTablaGastos, 'tablaGastos.js');
    assert.match(fuenteTablaGastos, /\$\.ajax\s*\(/);
    assert.ok(fuenteTablaGastos.includes('/Gasto/GetGatosIndex'));

    assert.match(vistaTablaGastos, /<script src="~\/js\/components\/tablaGastos\.js" asp-append-version="true"><\/script>/);
    assert.doesNotMatch(vistaTablaGastos, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vistaTablaGastos, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vistaTablaGastos, /@Html\.Raw/);
  });
});
