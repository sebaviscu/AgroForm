'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const JS = path.join(RAIZ_WEB, 'wwwroot', 'js');

function leerJs(...partes) {
  return fs.readFileSync(path.join(JS, ...partes), 'utf8');
}
function leerVista(...partes) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'Views', ...partes), 'utf8');
}

const fuenteCicloCultivo = leerJs('views', 'cicloCultivo.js');
const fuenteConfiguracion = leerJs('views', 'configuracion.js');
const fuenteHome = leerJs('views', 'home.js');
const fuenteLicencia = leerJs('views', 'licencia.js');
const fuenteLogin = leerJs('views', 'login.js');
const fuenteSelectorCampania = leerJs('views', 'selectorCampania.js');
const fuenteUsuario = leerJs('views', 'usuario.js');

const vistaCicloCultivo = leerVista('CicloCultivo', 'Index.cshtml');
const vistaConfiguracion = leerVista('Configuracion', 'Index.cshtml');
const vistaHome = leerVista('Home', 'Index.cshtml');
const vistaLicencia = leerVista('Licencia', 'Index.cshtml');
const vistaLogin = leerVista('Access', 'Login.cshtml');
const vistaUsuario = leerVista('Usuario', 'Index.cshtml');
const vistaCampanias = leerVista('Shared', 'Components', 'Campanias', 'Default.cshtml');

const TOKEN = 'token-core-csrf';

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

function crearEntorno(fuente, opciones = {}) {
  const state = {
    ready: [],
    ajax: [],
    handlers: [],
    mensajes: [],
    errores: [],
    exitos: [],
    confirmaciones: [],
    loading: [],
    alertas: [],
    cerrarAlertas: 0,
    modalCalls: [],
    modalShows: [],
    modalHides: [],
    removed: [],
    consoleErrors: [],
    timeouts: [],
    dataTables: {},
    reloads: 0,
    formValidez: Object.assign({}, opciones.formValidez || {}),
    confirmResultado: opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    reloadsPagina: 0,
    htmlSets: []
  };
  const registro = new Map();
  const colecciones = new Map();
  const ausentes = new Set(opciones.ausentes || []);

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
      customValidity: '',
      serializeArrayResult: null
    };
    nodo.classList = {
      add(clase) { for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.add(c); },
      remove(clase) { for (const c of String(clase).split(/\s+/).filter(Boolean)) nodo.clases.delete(c); },
      contains(clase) { return nodo.clases.has(clase); }
    };
    nodo.setAttribute = (k, v) => {
      nodo.attrs[k] = v;
      if (k === 'class') nodo.clases = new Set(String(v).split(/\s+/).filter(Boolean));
    };
    nodo.getAttribute = (k) => (nodo.attrs[k] !== undefined ? nodo.attrs[k] : null);
    nodo.removeAttribute = (k) => { delete nodo.attrs[k]; };
    nodo.addEventListener = (tipo, fn) => { nodo.listeners.push({ evento: tipo, fn, nodo }); };
    nodo.checkValidity = () => state.formValidez[nodo._selector] !== false;
    nodo.reset = () => { nodo.value = ''; };
    nodo.setCustomValidity = (msg) => { nodo.customValidity = msg; };
    return nodo;
  }

  function agregarClases(nodo, valor) {
    for (const c of String(valor || '').split(/\s+/).filter(Boolean)) nodo.clases.add(c);
  }

  function registrarNodoPorId(nodo) {
    if (nodo && nodo.attrs && nodo.attrs.id) {
      const selector = '#' + nodo.attrs.id;
      ausentes.delete(selector);
      if (!registro.has(selector)) {
        nodo._selector = selector;
        registro.set(selector, nodo);
      }
    }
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
      } else if (k === 'id') {
        nodo.attrs.id = v;
        registrarNodoPorId(nodo);
      } else {
        nodo.attrs[k] = v;
        if (k.startsWith('data-')) nodo.datos[k.slice(5)] = v;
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
        registrarNodoPorId(n);
      }
      return;
    }
    if (arg && arg._esNodo) {
      arg._padre = nodoPadre;
      nodoPadre.hijos.push(arg);
      registrarNodoPorId(arg);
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
    if (def.html !== undefined) nodo._html = String(def.html);
    if (Array.isArray(def.hijos)) {
      for (const hdef of def.hijos) {
        const hijo = crearNodoDeDef(selector + ' ' + (hdef.selector || hdef.tag || 'div'), hdef);
        hijo._padre = nodo;
        nodo.hijos.push(hijo);
      }
    }
    return nodo;
  }

  if (opciones.colecciones) {
    for (const [selector, defs] of Object.entries(opciones.colecciones)) {
      colecciones.set(selector, defs.map((def) => crearNodoDeDef(selector, def)));
    }
  }
  if (opciones.iniciales) {
    for (const [selector, def] of Object.entries(opciones.iniciales)) {
      registro.set(selector, crearNodoDeDef(selector, def));
    }
  }

  function obtenerNodosSelector(selector) {
    if (selector.includes(',')) {
      return selector.split(',').flatMap((parte) => obtenerNodosSelector(parte.trim()));
    }
    if (colecciones.has(selector)) return colecciones.get(selector);
    if (registro.has(selector)) return [registro.get(selector)];
    if (ausentes.has(selector)) return [];
    if (selector === 'input[name="__RequestVerificationToken"]') {
      const n = crearNodo('input');
      n._selector = selector;
      n.value = opciones.token === undefined ? TOKEN : opciones.token;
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
        for (const n of nodos) { n.hijos = []; n._html = ''; n.texto = ''; }
        return w;
      },
      append(...args) {
        for (const n of nodos) for (const a of args) agregarHijo(n, a);
        return w;
      },
      appendTo(sel) {
        const destinos = obtenerNodosSelector(sel);
        for (const d of destinos) {
          for (const n of nodos) {
            agregarHijo(d, n);
            registrarNodoPorId(n);
          }
        }
        return w;
      },
      attr(nombre, valor) {
        if (typeof nombre === 'object' && nombre !== null) {
          for (const n of nodos) aplicarProps(n, nombre);
          return w;
        }
        if (arguments.length === 1) return nodos[0] ? nodos[0].attrs[nombre] : undefined;
        for (const n of nodos) {
          n.attrs[nombre] = valor;
          n.props[nombre] = valor;
          if (nombre.startsWith('data-')) n.datos[nombre.slice(5)] = valor;
          if (nombre === 'id') registrarNodoPorId(n);
        }
        return w;
      },
      removeAttr(nombre) {
        for (const n of nodos) {
          delete n.attrs[nombre];
          delete n.props[nombre];
        }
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
      addClass(clases) { for (const n of nodos) agregarClases(n, clases); return w; },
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
      show() { for (const n of nodos) n.visible = true; return w; },
      hide() { for (const n of nodos) n.visible = false; return w; },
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
        for (const n of nodos) n.listeners = n.listeners.filter((l) => l.evento !== evento);
        state.handlers = state.handlers.filter(
          (h) => !(h.selector === (nodos[0] && nodos[0]._selector)) || h.evento !== evento
        );
        return w;
      },
      click(fn) {
        if (typeof fn === 'function') return w.on('click', fn);
        return w;
      },
      change(fn) {
        if (typeof fn === 'function') return w.on('change', fn);
        return w;
      },
      keypress(fn) { return w.on('keypress', fn); },
      each(fn) { nodos.forEach((n, i) => fn.call(n, i, n)); return w; },
      find(sel) {
        const encontrados = [];
        const visitar = (n) => {
          for (const h of n.hijos) {
            if (coincide(h, sel)) encontrados.push(h);
            visitar(h);
          }
        };
        for (const n of nodos) visitar(n);
        if (encontrados.length === 0 && nodos.length > 0 && sel === 'button[type="submit"]') {
          const clave = (nodos[0]._selector || w._selector) + ' ' + sel;
          if (registro.has(clave)) return crearWrapper([registro.get(clave)], clave);
          const boton = crearNodo('button');
          boton._selector = clave;
          boton.attrs.type = 'submit';
          registro.set(clave, boton);
          for (const n of nodos) agregarHijo(n, boton);
          return crearWrapper([boton], clave);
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
            if (coincide(actual, sel)) { encontrados.push(actual); break; }
            actual = actual._padre;
          }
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
        if (accion === 'show') state.modalShows.push(w._selector);
        if (accion === 'hide') state.modalHides.push(w._selector);
        return w;
      },
      DataTable(config) {
        const clave = w._selector;
        if (arguments.length === 0 && state.dataTables[clave]) {
          return state.dataTables[clave];
        }
        const tabla = {
          config,
          destroyed: false,
          destroy() { this.destroyed = true; },
          draw() {},
          ajax: { reload() { state.reloads += 1; } }
        };
        state.dataTables[clave] = tabla;
        return tabla;
      },
      serializeArray() {
        const n = nodos[0];
        return n && Array.isArray(n.serializeArrayResult) ? n.serializeArrayResult : [];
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
    if (typeof arg === 'function') {
      state.ready.push(arg);
      return docWrapper;
    }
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
      return crearWrapper(obtenerNodosSelector(limpio), limpio);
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
  $.ajax = function (opcionesAjax) {
    state.ajax.push(opcionesAjax);
    const resultado = ajaxJq(opcionesAjax);
    const auto = state.onAjax ? state.onAjax(opcionesAjax, state) : null;
    if (auto) {
      if ('ok' in auto) {
        if (typeof opcionesAjax.success === 'function') opcionesAjax.success(auto.ok, 'success', auto.xhr);
        if (typeof resultado._done === 'function') resultado._done(auto.ok);
      } else if ('error' in auto) {
        if (typeof opcionesAjax.error === 'function') opcionesAjax.error(auto.error, 'error', auto.error);
        if (typeof resultado._fail === 'function') resultado._fail(auto.error);
      }
      if (typeof opcionesAjax.complete === 'function') opcionesAjax.complete();
    }
    return resultado;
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
    else if (coleccion && typeof coleccion === 'object') Object.keys(coleccion).forEach((k) => fn.call(coleccion[k], k, coleccion[k]));
    return coleccion;
  };
  $.fn = {};
  $.fn.DataTable = {
    isDataTable(sel) {
      return !!(state.dataTables[sel] && !state.dataTables[sel].destroyed);
    }
  };

  const renderText = (data) => (data === null || data === undefined ? '' : String(data));
  const DataTableGlobal = {
    render: { text: () => renderText },
    isDataTable: $.fn.DataTable.isDataTable
  };

  function Modal(el) {
    this.el = el;
    this.show = () => state.modalShows.push(el && el._selector);
    this.hide = () => state.modalHides.push(el && el._selector);
  }
  Modal.getOrCreateInstance = (el) => new Modal(el);

  function Popover(el) {
    state.popovers = state.popovers || [];
    state.popovers.push(el);
  }

  const contexto = {
    window: null,
    document: documento,
    $,
    jQuery: $,
    bootstrap: { Modal, Popover },
    DataTable: DataTableGlobal,
    console: {
      error(...args) { state.consoleErrors.push(args); },
      log() {}
    },
    setTimeout(fn, ms) { state.timeouts.push({ fn, ms }); return state.timeouts.length; },
    clearTimeout() {},
    alert(mensaje) { state.alertas.push(mensaje); },
    location: {
      href: '',
      reload() { state.reloadsPagina += 1; }
    },
    escapeHtml: escapeHtmlTest,
    colorHexSeguro: colorHexSeguroTest,
    mostrarMensaje(mensaje, tipo) { state.mensajes.push({ mensaje, tipo }); },
    mostrarError(mensaje, titulo) { state.errores.push({ mensaje, titulo }); },
    mostrarExito(mensaje, titulo) { state.exitos.push({ mensaje, titulo }); },
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: state.confirmResultado });
    },
    mostrarLoading(mensaje) { state.loading.push(mensaje); },
    cerrarAlertas() { state.cerrarAlertas += 1; },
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

  vm.runInContext(fuente, vm.createContext(contexto), { filename: opciones.filename || 'view.js' });
  state.ready.forEach((fn) => fn());

  return {
    contexto,
    state,
    $,
    setVal(selector, valor) { $(selector).val(valor); },
    getNodo(selector) { return $(selector)._nodos[0]; },
    getWrapper(selector) { return $(selector); },
    ajaxDe(url) { return state.ajax.filter((a) => a.url === url); },
    ultimoAjax() { return state.ajax[state.ajax.length - 1]; },
    handler(selector, evento = 'click', delegado = null, indice = 0) {
      const lista = state.handlers.filter(
        (h) => h.selector === selector && h.evento === evento && (h.delegado || null) === delegado
      );
      return lista[indice] || lista[0];
    },
    handlerDelegado(delegado, evento = 'click') {
      return state.handlers.find((h) => h.delegado === delegado && h.evento === evento);
    },
    click(selector, indice = 0) {
      const handlers = state.handlers.filter(
        (h) => h.selector === selector && h.evento === 'click' && !h.delegado
      );
      const h = handlers[indice] || handlers[0];
      assert.ok(h, `falta click ${selector}`);
      return h.fn.call(h.nodo, { preventDefault() {}, currentTarget: h.nodo });
    },
    trigger(selector, evento, indice = 0) {
      const handlers = state.handlers.filter(
        (h) => h.selector === selector && h.evento === evento && !h.delegado
      );
      const h = handlers[indice] || handlers[0];
      assert.ok(h, `falta ${evento} ${selector}`);
      return h.fn.call(h.nodo, { preventDefault() {} });
    },
    clickDelegado(delegado, nodo, evento = {}) {
      const h = this.handlerDelegado(delegado, 'click');
      assert.ok(h, `falta delegado ${delegado}`);
      return h.fn.call(nodo, Object.assign({ preventDefault() {}, currentTarget: nodo }, evento));
    }
  };
}

async function esperarMicrotareas() {
  await new Promise((resolve) => setImmediate(resolve));
}
function cuerpoJson(call) { return JSON.parse(call.data); }
function plano(valor) { return JSON.parse(JSON.stringify(valor)); }
function textoDeNodo(nodo) {
  let out = nodo.texto || '';
  if (nodo._html) out += nodo._html;
  for (const h of nodo.hijos) out += textoDeNodo(h);
  return out;
}
function htmlDeNodo(nodo) {
  let out = nodo._html || '';
  for (const h of nodo.hijos) out += htmlDeNodo(h);
  return out;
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
function verificarVistaCsp(vista, scriptRelativo, nombre) {
  assert.ok(vista.includes(`<script src="${scriptRelativo}" asp-append-version="true"></script>`), `${nombre} debe cargar ${scriptRelativo}`);
  assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i, `${nombre} tiene script inline`);
  assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i, `${nombre} tiene handler inline`);
  assert.doesNotMatch(vista, /@Html\.Raw/, `${nombre} usa Html.Raw`);
  assert.doesNotMatch(
    vista,
    /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
    `${nombre} referencia CDN`
  );
}

describe('Vista CicloCultivo', () => {
  function entornoCiclo() {
    return crearEntorno(fuenteCicloCultivo, {
      filename: 'cicloCultivo.js',
      ausentes: ['#modalCrearCicloGestion']
    });
  }

  it('inicializa DataTable de ciclos y crea el modal dinámico cargando lotes y cultivos', () => {
    const env = entornoCiclo();
    assert.ok(env.state.dataTables['#tablaCiclos']);
    assert.equal(env.state.dataTables['#tablaCiclos'].config.order[0][0], 5);
    assert.equal(env.state.dataTables['#tablaCiclos'].config.language.url, '/lib/datatables/3.1.8/i18n/es-AR.json');

    env.click('#btnNuevoCicloGestion');
    const body = env.getNodo('body');
    const htmlModal = htmlDeNodo(body);
    assert.ok(htmlModal.includes('id="modalCrearCicloGestion"'));
    assert.ok(htmlModal.includes('data-bs-dismiss="modal"'));
    assert.ok(htmlModal.includes('form-label'));
    assert.ok(htmlModal.includes('gestCicloIdLote'));
    assert.ok(htmlModal.includes('gestCicloIdCultivo'));
    assert.deepEqual(env.state.modalCalls.some((m) => m.selector === '#modalCrearCicloGestion' && m.accion === 'show'), true);

    const lotes = env.ajaxDe('/Lote/GetAll')[0];
    const cultivos = env.ajaxDe('/Cultivo/GetVisible')[0];
    assert.ok(lotes && cultivos);
    lotes.success({ success: true, listObject: [{ id: 3, nombre: 'Lote A', campo: { nombre: 'Campo X' } }] });
    cultivos.success({ success: true, listObject: [{ id: 8, nombre: 'Soja' }] });
    const selectLote = env.getNodo('#gestCicloIdLote');
    const selectCultivo = env.getNodo('#gestCicloIdCultivo');
    assert.ok(selectLote.hijos.some((h) => h.texto === 'Lote A (Campo X)' && String(h.value) === '3'));
    assert.ok(selectCultivo.hijos.some((h) => h.texto === 'Soja' && String(h.value) === '8'));

    // Validaciones del botón guardar
    env.click('#btnGuardarCicloGestion');
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Debe seleccionar un lote');
    assert.equal(env.state.mensajes.at(-1).tipo, 'error');

    env.setVal('#gestCicloIdLote', '3');
    env.click('#btnGuardarCicloGestion');
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Debe seleccionar un cultivo');

    env.setVal('#gestCicloIdCultivo', '8');
    env.setVal('#gestCicloEpoca', '1');
    env.click('#btnGuardarCicloGestion');
    const crear = env.ajaxDe('/CicloCultivo/Crear')[0];
    assert.ok(crear);
    assert.equal(crear.type, 'POST');
    assert.equal(crear.contentType, 'application/json');
    assert.equal(crear.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(crear), { idLote: 3, idCultivo: 8, epoca: 1 });

    crear.success({ success: true });
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Ciclo creado correctamente');
    assert.equal(env.state.mensajes.at(-1).tipo, 'success');
    assert.deepEqual(env.state.modalHides.includes('#modalCrearCicloGestion'), true);
    assert.equal(env.state.timeouts[0].ms, 500);
    env.state.timeouts[0].fn();
    assert.equal(env.state.reloadsPagina, 1);

    crear.success({ success: false, message: 'Lote ocupado' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Lote ocupado');
  });

  it('verDetalleCiclo consulta GetById y escapa datos antes de pintar el modal', () => {
    const env = entornoCiclo();
    env.contexto.verDetalleCiclo(4);
    const get = env.ajaxDe('/CicloCultivo/GetById/4')[0];
    assert.ok(get);
    get.success({
      success: true,
      object: {
        lote: { nombre: '<img src=x onerror=1>' },
        cultivo: { nombre: 'Maíz' },
        epocaDisplay: '<b>Primera</b>',
        fechaInicio: '2026-11-01T00:00:00',
        fechaFin: null,
        siembras: [{}, {}],
        cosechas: [{}]
      }
    });
    const detalle = env.getNodo('#detalleCicloBody');
    const html = htmlDeNodo(detalle);
    assert.ok(!html.includes('<img'), 'debe escapar nombre de lote');
    assert.ok(!html.includes('<b>Primera</b>'), 'debe escapar época');
    assert.ok(html.includes('&lt;img'));
    assert.ok(html.includes('&lt;b&gt;Primera&lt;/b&gt;'));
    assert.ok(html.includes('Labores del ciclo (3)'));
    assert.ok(html.includes('Siembras: 2'));
    assert.ok(html.includes('Cosechas: 1'));
    assert.ok(html.includes('Activo'));
    assert.deepEqual(env.state.modalShows.includes('#modalDetalleCiclo'), true);

    get.success({ success: false });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al obtener detalle del ciclo');
  });

  it('cerrarCicloGestion envía POST con id y token, maneja éxito y error', () => {
    const env = entornoCiclo();
    env.contexto.cerrarCicloGestion(9);
    const cerrar = env.ajaxDe('/CicloCultivo/Cerrar')[0];
    assert.ok(cerrar);
    assert.equal(cerrar.type, 'POST');
    assert.equal(cerrar.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(cerrar), { idCicloCultivo: 9 });
    cerrar.success({ success: true });
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Ciclo cerrado correctamente');
    cerrar.success({ success: false, message: 'Ya cerrado' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Ya cerrado');
    cerrar.error();
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al conectar con el servidor');
  });

  it('registra delegados para ver detalle y cerrar ciclo, y la vista cumple CSP', () => {
    const env = entornoCiclo();
    assert.ok(env.handlerDelegado('.btnVerDetalle'));
    assert.ok(env.handlerDelegado('.btnCerrarCiclo'));
    sinFetchNiInnerHtml(fuenteCicloCultivo, 'cicloCultivo.js');
    assert.match(fuenteCicloCultivo, /escapeHtml\(/);
    verificarVistaCsp(vistaCicloCultivo, '~/js/views/cicloCultivo.js', 'CicloCultivo/Index.cshtml');
    assert.match(vistaCicloCultivo, /id="tablaCiclos"/);
    assert.match(vistaCicloCultivo, /data-id="@ciclo\.Id"/);
  });
});

describe('Vista Configuracion', () => {
  function entornoConfig(opciones = {}) {
    return crearEntorno(fuenteConfiguracion, Object.assign({ filename: 'configuracion.js' }, opciones));
  }

  it('inicializa carga de cultivos, ordena por orden y escapa el render', () => {
    const env = entornoConfig();
    const init = env.ajaxDe('/Configuracion/GetCultivosConfig')[0];
    assert.ok(init);
    assert.equal(init.method, 'GET');
    assert.equal(env.getNodo('#cultivosLoading').visible, true);

    init.success({
      success: true,
      listObject: [
        { id: 2, nombre: 'B <img src=x>', orden: null, isVisible: true, isGlobal: true, color: '#fff;background:url(x)' },
        { id: 1, nombre: 'A', orden: 1, isVisible: false, isGlobal: false, color: '#ff0000' }
      ]
    });
    assert.equal(env.getNodo('#cultivosLoading').visible, false);
    assert.equal(env.getNodo('#cultivosContainer').visible, true);
    const html = htmlDeNodo(env.getNodo('#cultivosList'));
    assert.ok(html.includes('A'));
    assert.ok(html.includes('B &lt;img src=x&gt;'));
    assert.ok(!html.includes('<img'), 'no debe inyectar html desde el nombre');
    assert.ok(html.indexOf('data-id="1"') < html.indexOf('data-id="2"'), 'ordena por orden con null al final');
    assert.ok(html.indexOf('>A<') < html.indexOf('>B &lt;img'));
    assert.ok(html.includes('data-action="editar-cultivo"'));
    assert.equal((html.match(/data-action="editar-cultivo"/g) || []).length, 1, 'solo edita cultivos propios');
    assert.ok(!html.includes('url(x)'), 'color inválido no debe inyectarse');
    assert.ok(html.includes('border-left: 3px solid #ff0000'));

    const error = entornoConfig();
    error.ajaxDe('/Configuracion/GetCultivosConfig')[0].error({ responseText: JSON.stringify({ message: 'Sin permiso' }) });
    assert.equal(error.state.errores.at(-1).mensaje, 'Sin permiso');
    assert.equal(error.getNodo('#cultivosEmpty').visible, true);

    const vacio = entornoConfig();
    vacio.ajaxDe('/Configuracion/GetCultivosConfig')[0].success({ success: true, listObject: [] });
    assert.equal(vacio.getNodo('#cultivosEmpty').visible, true);
  });

  it('toggleCultivo actualiza visibilidad, revierte checkbox en error y usa POST JSON', () => {
    const env = entornoConfig();
    const estado = { visible: false, checked: true };
    const checkbox = {
      data(k, v) { if (arguments.length === 1) return k === 'visible' ? estado.visible : undefined; estado[k] = v; return this; },
      prop(k, v) { if (k === 'checked') estado.checked = !!v; return this; }
    };
    env.contexto.toggleCultivo(5, false, checkbox);
    const call = env.ultimoAjax();
    assert.equal(call.url, '/Configuracion/ToggleCultivoVisibilidad');
    assert.equal(call.method, 'POST');
    assert.equal(call.contentType, 'application/json');
    assert.deepEqual(cuerpoJson(call), { id: 5, visible: false });
    call.success({ success: true });
    assert.equal(estado.visible, false);
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Cultivo actualizado correctamente');

    call.success({ success: false, message: 'No permitido' });
    assert.equal(estado.checked, true, 'revierte checkbox');
    assert.equal(env.state.errores.at(-1).mensaje, 'No permitido');

    call.error({ responseText: JSON.stringify({ message: 'Error de red' }) });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error de red');
  });

  it('guardarCultivo valida, crea/actualiza y maneja error de servidor', () => {
    const env = entornoConfig();
    const baseAjax = env.state.ajax.length;
    env.setVal('#cultivoNombre', '   ');
    env.contexto.guardarCultivo();
    assert.equal(env.state.errores.at(-1).mensaje, 'El nombre del cultivo es requerido');
    assert.equal(env.state.ajax.length, baseAjax);

    env.setVal('#cultivoNombre', '  Maíz  ');
    env.setVal('#cultivoDescripcion', '  ');
    env.setVal('#cultivoColor', '#123456');
    env.setVal('#cultivoOrden', '');
    env.setVal('#cultivoEditId', '');
    env.contexto.guardarCultivo();
    const crear = env.ultimoAjax();
    assert.equal(crear.url, '/Configuracion/CreateCultivo');
    assert.equal(crear.method, 'POST');
    assert.equal(crear.contentType, 'application/json');
    assert.deepEqual(cuerpoJson(crear), {
      id: 0,
      nombre: 'Maíz',
      descripcion: null,
      color: '#123456',
      orden: 1
    });
    crear.success({ success: true });
    assert.equal(env.getNodo('#btnGuardarCultivo').disabled, false);
    assert.deepEqual(env.state.modalHides.includes('#modalCultivo'), true);
    assert.equal(env.state.exitos.at(-1).mensaje, 'Cultivo creado correctamente');
    assert.equal(env.ajaxDe('/Configuracion/GetCultivosConfig').length, 2, 'recarga cultivos');

    env.setVal('#cultivoEditId', '7');
    env.contexto.guardarCultivo();
    const actualizar = env.ultimoAjax();
    assert.equal(actualizar.url, '/Configuracion/UpdateCultivo');
    assert.equal(cuerpoJson(actualizar).id, 7);
    actualizar.success({ success: true });
    assert.equal(env.state.exitos.at(-1).mensaje, 'Cultivo actualizado correctamente');
    actualizar.success({ success: false, message: 'Duplicado' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Duplicado');
    actualizar.error({ responseText: JSON.stringify({ message: 'Falla servidor' }) });
    assert.equal(env.state.errores.at(-1).mensaje, 'Falla servidor');
    actualizar.error({ responseText: 'no-json' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al guardar cultivo');
  });

  it('gestiona estados fenológicos: carga, render escapado, toggle y creación', () => {
    const env = entornoConfig();
    env.ajaxDe('/Configuracion/GetCultivosConfig')[0].success({
      success: true,
      listObject: [{ id: 2, nombre: 'Maíz', orden: 1, isVisible: true, isGlobal: true }]
    });

    env.contexto.cargarEstadosFenologicos(2);
    const get = env.ajaxDe('/Configuracion/GetEstadosFenologicos/2')[0];
    assert.ok(get);
    get.success({
      success: true,
      listObject: [
        { id: 1, codigo: 'V1', nombre: '<b>Emergencia</b>', descripcion: 'Desc', activo: true }
      ]
    });
    const cont = env.getNodo('#estados-2');
    const html = htmlDeNodo(cont);
    assert.ok(html.includes('V1'));
    assert.ok(html.includes('&lt;b&gt;Emergencia&lt;/b&gt;'));
    assert.ok(!html.includes('<b>Emergencia</b>'));
    assert.ok(html.includes('&lt;b&gt;Emergencia'), 'descripcion escapada');
    assert.ok(html.includes('data-action="abrir-estado-fenologico"'));
    assert.ok(html.includes('data-id="2"'));
    assert.ok(html.includes('checked'));

    get.success({ success: true, listObject: [] });
    assert.ok(htmlDeNodo(env.getNodo('#estados-2')).includes('No hay estados fenológicos'));

    const checkbox = {
      checked: false,
      prop(k, v) { if (k === 'checked') this.checked = !!v; return this; },
      is(sel) { return sel === ':checked' ? this.checked : false; }
    };
    env.contexto.toggleEstadoFenologico(1, checkbox);
    const toggle = env.ultimoAjax();
    assert.equal(toggle.url, '/Configuracion/ToggleEstadoFenologico');
    assert.equal(toggle.method, 'POST');
    assert.deepEqual(cuerpoJson(toggle), { id: 1 });
    toggle.success({ success: false, message: 'No' });
    assert.equal(checkbox.checked, true, 'revierte al estado previo');
    assert.equal(env.state.errores.at(-1).mensaje, 'No');
    toggle.error();
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al actualizar estado fenológico');

    env.setVal('#estadoIdCultivo', '2');
    env.contexto.abrirModalEstadoFenologico(2);
    assert.equal(env.getNodo('#estadoCultivoNombre').texto, 'Maíz');
    const showsAntes = env.state.modalShows.length;
    env.contexto.abrirModalEstadoFenologico(999);
    assert.equal(env.state.modalShows.length, showsAntes, 'no abre modal para cultivo inexistente');

    env.setVal('#estadoIdCultivo', '2');
    env.setVal('#estadoCodigo', '  ');
    env.setVal('#estadoNombre', 'X');
    env.contexto.guardarEstadoFenologico();
    assert.equal(env.state.errores.at(-1).mensaje, 'El código del estado fenológico es requerido');
    env.setVal('#estadoCodigo', 'V2');
    env.setVal('#estadoNombre', '  ');
    env.contexto.guardarEstadoFenologico();
    assert.equal(env.state.errores.at(-1).mensaje, 'El nombre del estado fenológico es requerido');

    env.setVal('#estadoCodigo', 'V2');
    env.setVal('#estadoNombre', ' Macollaje ');
    env.setVal('#estadoDescripcion', ' ');
    env.contexto.guardarEstadoFenologico();
    const estado = env.ultimoAjax();
    assert.equal(estado.url, '/Configuracion/CreateEstadoFenologico');
    assert.equal(estado.method, 'POST');
    assert.deepEqual(cuerpoJson(estado), { idCultivo: 2, codigo: 'V2', nombre: 'Macollaje', descripcion: null });
    estado.success({ success: true });
    assert.equal(env.state.exitos.at(-1).mensaje, 'Estado fenológico creado correctamente');
    estado.error({ responseText: JSON.stringify({ message: 'Duplicado' }) });
    assert.equal(env.state.errores.at(-1).mensaje, 'Duplicado');
  });

  it('gestiona catálogos: carga, filtra por tipo, toggle y guardar crear/editar', () => {
    const env = entornoConfig();
    env.contexto.cargarCatalogosConfig();
    const getCat = env.ajaxDe('/Configuracion/GetCatalogosConfig')[0];
    assert.ok(getCat);
    getCat.success({
      success: true,
      listObject: [
        { id: '1', tipo: 10, tipoDisplay: 'Plagas', nombre: 'Pulgón <img src=x>', isVisible: true, isGlobal: true },
        { id: '2', tipo: 20, tipoDisplay: 'Fertilizantes', nombre: 'Urea', isVisible: false, isGlobal: false }
      ]
    });
    const html = htmlDeNodo(env.getNodo('#catalogosList'));
    assert.ok(html.includes('Pulgón &lt;img src=x&gt;'));
    assert.ok(!html.includes('<img'));
    assert.ok(html.includes('Plagas'));
    assert.ok(html.includes('Fertilizantes'));
    assert.ok(html.includes('data-action="editar-catalogo"'));
    assert.equal((html.match(/data-action="editar-catalogo"/g) || []).length, 1, 'solo catálogos propios son editables');

    // Filtro por tipo
    env.setVal('#tipoFilter', '10');
    env.trigger('#tipoFilter', 'change');
    const nodeCat = env.getNodo('#catalogosList');
    const htmlFiltrado = htmlDeNodo(nodeCat);
    assert.ok(htmlFiltrado.includes('Pulgón'));
    assert.ok(!htmlFiltrado.includes('Urea'));

    env.setVal('#tipoFilter', '99');
    env.trigger('#tipoFilter', 'change');
    assert.equal(env.getNodo('#catalogosEmpty').visible, true);
    assert.ok(htmlDeNodo(env.getNodo('#catalogosList')).includes('No hay catálogos para este tipo'));

    const checkbox = {
      checked: false,
      prop(k, v) { if (k === 'checked') this.checked = !!v; return this; },
      data(k, v) { this._data = this._data || {}; if (arguments.length === 1) return this._data[k]; this._data[k] = v; return this; }
    };
    env.contexto.toggleCatalogo('1', false, checkbox);
    const toggle = env.ultimoAjax();
    assert.equal(toggle.url, '/Configuracion/ToggleCatalogoVisibilidad');
    assert.equal(toggle.method, 'POST');
    assert.deepEqual(cuerpoJson(toggle), { id: '1', visible: false });
    toggle.success({ success: false, message: 'Bloqueado' });
    assert.equal(checkbox.checked, true);
    assert.equal(env.state.errores.at(-1).mensaje, 'Bloqueado');

    env.setVal('#catalogoTipo', '');
    env.setVal('#catalogoNombre', 'X');
    env.contexto.guardarCatalogo();
    assert.equal(env.state.errores.at(-1).mensaje, 'Debe seleccionar un tipo de catálogo');

    env.setVal('#catalogoTipo', '10');
    env.setVal('#catalogoNombre', '  ');
    env.contexto.guardarCatalogo();
    assert.equal(env.state.errores.at(-1).mensaje, 'El nombre del catálogo es requerido');

    env.setVal('#catalogoEditId', '');
    env.setVal('#catalogoNombre', '  Pulgón verde  ');
    env.setVal('#catalogoDescripcion', ' ');
    env.contexto.guardarCatalogo();
    const crear = env.ultimoAjax();
    assert.equal(crear.url, '/Configuracion/CreateCatalogo');
    assert.equal(crear.method, 'POST');
    assert.deepEqual(cuerpoJson(crear), { id: 0, tipo: 10, nombre: 'Pulgón verde', descripcion: null });
    crear.success({ success: true });
    assert.equal(env.state.mensajes.at(-1).tipo, 'success');

    env.setVal('#catalogoEditId', '4');
    env.contexto.guardarCatalogo();
    const editar = env.ultimoAjax();
    assert.equal(editar.url, '/Configuracion/UpdateCatalogo');
    assert.equal(cuerpoJson(editar).id, 4);
    editar.error({ responseText: JSON.stringify({ message: 'Error catálogo' }) });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error catálogo');
  });

  it('abrirModalCultivo y abrirModalCatalogo cargan datos o limpian el formulario', () => {
    const env = entornoConfig();
    env.setVal('#cultivoEditId', '3');
    env.contexto.abrirModalCultivo();
    assert.equal(env.getNodo('#cultivoEditId').value, '');
    assert.equal(env.getNodo('#cultivoColor').value, '#4CAF50');
    assert.equal(env.getNodo('#cultivoOrden').value, 1);
    assert.equal(env.getNodo('#modalCultivoTitleText').texto, 'Nuevo Cultivo');

    env.contexto.abrirModalCultivo(5);
    const getCultivo = env.ajaxDe('/Configuracion/GetCultivo/5')[0];
    assert.ok(getCultivo);
    getCultivo.success({
      success: true,
      object: { id: 5, nombre: 'Trigo', descripcion: 'Invierno', color: '#00ff00', orden: 3 }
    });
    assert.equal(env.getNodo('#cultivoEditId').value, 5);
    assert.equal(env.getNodo('#cultivoNombre').value, 'Trigo');
    assert.equal(env.getNodo('#cultivoDescripcion').value, 'Invierno');
    assert.equal(env.getNodo('#cultivoOrden').value, 3);
    assert.equal(env.getNodo('#modalCultivoTitleText').texto, 'Editar Cultivo');

    env.contexto.abrirModalCatalogo(6);
    const getCatalogo = env.ajaxDe('/Configuracion/GetCatalogo/6')[0];
    assert.ok(getCatalogo);
    getCatalogo.success({
      success: true,
      object: { id: 6, tipo: 11, nombre: 'Maleza', descripcion: 'Hoja ancha' }
    });
    assert.equal(env.getNodo('#catalogoEditId').value, 6);
    assert.equal(env.getNodo('#catalogoTipo').value, 11);
    assert.equal(env.getNodo('#catalogoNombre').value, 'Maleza');
    assert.equal(env.getNodo('#modalCatalogoTitleText').texto, 'Editar Catálogo');

    env.contexto.abrirModalCatalogo();
    assert.equal(env.getNodo('#catalogoEditId').value, '');
    assert.equal(env.getNodo('#modalCatalogoTitleText').texto, 'Nuevo Catálogo');
  });

  it('cumple contrato CSP y la vista Configuracion carga el JS local', () => {
    sinFetchNiInnerHtml(fuenteConfiguracion, 'configuracion.js');
    assert.match(fuenteConfiguracion, /escapeHtml\(/);
    assert.match(fuenteConfiguracion, /colorHexSeguro\(/);
    assert.match(fuenteConfiguracion, /\$\.ajax\s*\(/);
    verificarVistaCsp(vistaConfiguracion, '~/js/views/configuracion.js', 'Configuracion/Index.cshtml');
    assert.match(vistaConfiguracion, /@section\s+Scripts/);
  });
});

describe('Vista Home', () => {
  it('inicializa popovers, carga campos vía AJAX y los agrega como texto en ambos menús', () => {
    const popElements = [{ id: 'pop1' }, { id: 'pop2' }];
    const env = crearEntorno(fuenteHome, {
      filename: 'home.js',
      domQueryAll: (sel) => (sel === '[data-bs-toggle="popover"]' ? popElements : [])
    });
    assert.equal(env.state.popovers.length, 2);
    assert.equal(env.state.popovers[0], popElements[0]);

    const campos = env.ajaxDe('/Campo/GetByCampania')[0];
    assert.ok(campos);
    assert.equal(campos.type, 'GET');
    campos.success({
      success: true,
      listObject: [
        { id: 5, nombre: 'Campo <img src=x>' },
        { id: 0, nombre: 'Todos' }
      ]
    });
    const menu = env.getNodo('#filtroCampoMenu');
    const menuAct = env.getNodo('#filtroCampoActividadMenu');
    const textoMenu = textoDeNodo(menu);
    assert.ok(textoMenu.includes('Campo <img src=x>'), 'debe usar text() y no interpretar html');
    assert.ok(!htmlDeNodo(menu).includes('<img'));
    const links = menu.hijos[0].hijos;
    assert.ok(links.some((a) => a.attrs['data-campo-id'] === 5 && a.clases.has('filtro-campo')));
    const linksAct = menuAct.hijos[0].hijos;
    assert.ok(linksAct.some((a) => a.attrs['data-campo-id'] === 5 && a.clases.has('filtro-campo-actividad')));
    assert.ok(env.state.removed.some((s) => s.includes('.filtro-campo:not([data-campo-id="0"])')));
  });

  it('btnObtenerCotizacion hace POST, muestra textos de respuesta y alerta en error', () => {
    const env = crearEntorno(fuenteHome, { filename: 'home.js' });
    env.click('#btnObtenerCotizacion');
    assert.equal(env.getNodo('#loadingCotizacion').visible, true);
    assert.equal(env.getNodo('#divCotizaciones').visible, false);
    const call = env.ajaxDe('/Moneda/ActualizarCotizacion/')[0];
    assert.ok(call);
    assert.equal(call.type, 'POST');

    call.success({
      success: true,
      object: { nombreUpper: 'DÓLAR OFICIAL', tipoCambioReferencia: 1234.5, fechaActualizadfo: '28/12/2026' }
    });
    assert.equal(env.getNodo('#loadingCotizacion').visible, false);
    assert.equal(env.getNodo('#divCotizaciones').visible, true);
    assert.equal(env.getNodo('#txtNombreCotizacion').texto, 'COTIZACIÓN DÓLAR OFICIAL');
    assert.equal(env.getNodo('#txtCotizacion').texto, '$ 1234.5');
    assert.equal(env.getNodo('#txtFechaCorizacion').texto, '28/12/2026');

    call.error(new Error('net'));
    assert.equal(env.state.mensajes.at(-1).mensaje, 'Error al conectar con el servidor');
    assert.equal(env.state.mensajes.at(-1).tipo, 'error');
  });

  it('cumple contrato CSP/seguridad y la vista Home carga home.js', () => {
    sinFetchNiInnerHtml(fuenteHome, 'home.js');
    assert.match(fuenteHome, /\$\.ajax\s*\(/);
    verificarVistaCsp(vistaHome, '~/js/views/home.js', 'Home/Index.cshtml');
  });
});

describe('Vista Licencia', () => {
  it('carga GetMyLicencia, renderiza badges/fechas y tabla de pagos con renders correctos', () => {
    const env = crearEntorno(fuenteLicencia, { filename: 'licencia.js' });
    const init = env.ajaxDe('/Licencia/GetMyLicencia')[0];
    assert.ok(init);
    assert.equal(init.type, 'GET');
    assert.equal(init.dataType, 'json');

    init.success({
      success: true,
      object: {
        tipoLicencia: 1,
        activo: true,
        razonSocial: 'Campo SA',
        nombreContacto: 'Ana',
        registrationDate: '2026-01-15T00:00:00',
        esPrueba: true,
        fechaFinPrueba: '2027-01-15T00:00:00',
        numeroContacto: '1234',
        pagoLicencias: [
          { fecha: '2026-12-01T00:00:00', tipoPagoLicencia: 0, precio: 1500.5, registrationDate: '2026-12-01T10:00:00' },
          { fecha: null, tipoPagoLicencia: 9, precio: null, registrationDate: null }
        ]
      }
    });
    assert.equal(env.getNodo('#licenciaLoading').visible, false);
    assert.equal(env.getNodo('#licenciaContent').visible, true);
    assert.match(env.getNodo('#lblTipoLicencia')._html, /Premium/);
    assert.match(env.getNodo('#lblEstado')._html, /Activa/);
    assert.equal(env.getNodo('#lblRazonSocial').texto, 'Campo SA');
    assert.equal(env.getNodo('#lblContacto').texto, 'Ana');
    assert.notEqual(env.getNodo('#lblFechaRegistro').texto, '-');
    assert.match(env.getNodo('#lblVencimiento')._html, /bg-warning/);
    assert.equal(env.getNodo('#lblTelefono').texto, '1234');
    assert.match(env.getNodo('#lblEsPrueba')._html, /Sí/);

    const tabla = env.state.dataTables['#tblPagosLicencia'];
    assert.ok(tabla);
    const cfg = tabla.config;
    assert.equal(cfg.data.length, 2);
    const cols = cfg.columns;
    assert.equal(cols[0].render(null), '-');
    assert.notEqual(cols[0].render('2026-12-01T00:00:00'), '-');
    assert.equal(cols[1].render(0), 'Mantenimiento');
    assert.equal(cols[1].render(5), 'Desconocido');
    assert.equal(cols[2].render(null), '$0.00');
    assert.equal(cols[2].render(1500.5), '$ ' + (1500.5).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
    assert.equal(cols[3].render(null), '-');
    assert.notEqual(cols[3].render('2026-12-01T10:00:00'), '-');

    // Segunda carga destruye la tabla previa
    init.success({
      success: true,
      object: { tipoLicencia: 0, activo: false, esPrueba: false, pagoLicencias: [] }
    });
    assert.equal(tabla.destroyed, true);
    assert.match(env.getNodo('#lblTipoLicencia')._html, /Básica/);
    assert.match(env.getNodo('#lblEstado')._html, /Inactiva/);
    assert.match(env.getNodo('#lblVencimiento')._html, /Sin vencimiento/);
    assert.match(env.getNodo('#lblEsPrueba')._html, /No/);
    assert.equal(env.state.dataTables['#tblPagosLicencia'].config.data.length, 0);
  });

  it('muestra error de licencia con mensaje del servidor, reintenta y cubre vencimiento expirado', () => {
    const env = crearEntorno(fuenteLicencia, { filename: 'licencia.js' });
    const init = env.ajaxDe('/Licencia/GetMyLicencia')[0];
    init.success({ success: false, message: 'Licencia vencida' });
    assert.equal(env.getNodo('#licenciaErrorMessage').texto, 'Licencia vencida');
    assert.equal(env.getNodo('#licenciaError').visible, true);
    assert.equal(env.getNodo('#licenciaContent').visible, false);

    init.error({ responseText: JSON.stringify({ message: 'Error controlado' }) });
    assert.equal(env.getNodo('#licenciaErrorMessage').texto, 'Error controlado');
    init.error({ responseText: 'no-json' });
    assert.equal(env.getNodo('#licenciaErrorMessage').texto, 'Error al conectar con el servidor');

    env.click('#btnReintentarLicencia');
    assert.equal(env.ajaxDe('/Licencia/GetMyLicencia').length, 2);

    env.ajaxDe('/Licencia/GetMyLicencia')[1].success({
      success: true,
      object: { tipoLicencia: 0, activo: true, esPrueba: true, fechaFinPrueba: '2020-01-01T00:00:00', pagoLicencias: [] }
    });
    assert.match(env.getNodo('#lblVencimiento')._html, /bg-danger/);

    env.ajaxDe('/Licencia/GetMyLicencia')[1].success({
      success: true,
      object: { tipoLicencia: 0, activo: true, esPrueba: true, fechaFinPrueba: null, pagoLicencias: [] }
    });
    assert.equal(env.getNodo('#lblVencimiento').texto, '-');
  });

  it('cumple contrato CSP y la vista Licencia carga licencia.js', () => {
    sinFetchNiInnerHtml(fuenteLicencia, 'licencia.js');
    assert.match(fuenteLicencia, /\$\.ajax\s*\(/);
    assert.ok(fuenteLicencia.includes('/Licencia/GetMyLicencia'));
    assert.match(fuenteLicencia, /DataTable\.render\.text|columns:/);
    verificarVistaCsp(vistaLicencia, '~/js/views/licencia.js', 'Licencia/Index.cshtml');
  });
});

describe('Vista Login', () => {
  it('deshabilita el botón con spinner al enviar el formulario', () => {
    const env = crearEntorno(fuenteLogin, { filename: 'login.js' });
    const form = env.getNodo('#loginForm');
    const btn = env.getNodo('#loginForm button[type="submit"]');
    assert.ok(form && btn);
    const submit = env.handler('#loginForm', 'submit');
    assert.ok(submit);
    submit.fn.call(form);
    assert.equal(btn.disabled, true);
    assert.match(btn._html, /spinner-border/);
    assert.match(btn._html, /Iniciando/);
  });

  it('si existe alerta de error restaura el botón a su estado habilitado', () => {
    const env = crearEntorno(fuenteLogin, {
      filename: 'login.js',
      colecciones: { '.alert-danger': [{ texto: 'Credenciales inválidas' }] }
    });
    const btn = env.getNodo('#loginForm button[type="submit"]');
    assert.equal(btn.disabled, false);
    assert.equal(btn._html, '<i class="ph ph-sign-in me-2"></i> Iniciar Sesión');
  });

  it('cumple contrato CSP y la vista Login usa self-host sin inline', () => {
    sinFetchNiInnerHtml(fuenteLogin, 'login.js');
    verificarVistaCsp(vistaLogin, '~/js/views/login.js', 'Access/Login.cshtml');
    assert.match(vistaLogin, /id="loginForm"/);
    assert.match(vistaLogin, /~\/lib\/bootstrap\/5\.3\.9\/bootstrap\.bundle\.min\.js/);
    assert.match(vistaLogin, /~\/lib\/jquery\/4\.1\.0\/jquery\.min\.js/);
  });
});

describe('Componente SelectorCampania', () => {
  it('al hacer click muestra loading, hace POST SetCurrent y recarga si corresponde', () => {
    const env = crearEntorno(fuenteSelectorCampania, {
      filename: 'selectorCampania.js',
      colecciones: {
        '.campaña-item': [
          {
            tag: 'a',
            datos: { 'campaña-id': 5 },
            hijos: [{ tag: 'div', clases: ['fw-semibold'], texto: 'Campaña 2026/27' }]
          }
        ]
      }
    });
    env.click('.campaña-item', 0);
    assert.equal(env.state.loading.length, 1);
    const call = env.ajaxDe('/Campania/SetCurrent/5')[0];
    assert.ok(call);
    assert.equal(call.type, 'POST');
    assert.equal(call.contentType, 'application/json');

    call.success({ success: true, message: 'Campaña actualizada' });
    assert.equal(env.getNodo('#campañaActualText').texto, 'Campaña 2026/27');
    assert.equal(env.state.reloadsPagina, 1);

    const antes = env.state.reloadsPagina;
    call.success({ success: true, message: '' });
    assert.equal(env.state.reloadsPagina, antes, 'no recarga si message vacío');

    call.success({ success: false, message: 'Sin permiso' });
    assert.equal(env.state.alertas.at(-1), 'Error al cambiar campaña: Sin permiso');
    call.error(null, 'error', 'boom');
    assert.equal(env.state.alertas.at(-1), 'Error al cambiar campaña');
    assert.equal(env.state.consoleErrors.length, 1);
  });

  it('cumple contrato CSP y la vista del componente carga el selector local', () => {
    sinFetchNiInnerHtml(fuenteSelectorCampania, 'selectorCampania.js');
    assert.ok(fuenteSelectorCampania.includes('/Campania/SetCurrent/'));
    verificarVistaCsp(vistaCampanias, '~/js/views/selectorCampania.js', 'Campanias/Default.cshtml');
    assert.match(vistaCampanias, /data-campaña-id="@campaña\.Id"/);
  });
});

describe('Vista Usuario', () => {
  function entornoUsuario(opciones = {}) {
    return crearEntorno(fuenteUsuario, Object.assign({ filename: 'usuario.js' }, opciones));
  }

  it('esRolAcotadoCliente y visibilidad de cliente del asesor según rol', () => {
    const env = entornoUsuario();
    assert.equal(env.contexto.esRolAcotadoCliente(3), true);
    assert.equal(env.contexto.esRolAcotadoCliente(4), true);
    assert.equal(env.contexto.esRolAcotadoCliente(0), false);
    assert.equal(env.contexto.esRolAcotadoCliente(1), false);
    assert.equal(env.contexto.esRolAcotadoCliente(2), false);
    assert.equal(env.contexto.esRolAcotadoCliente('3'), false);

    env.setVal('#rolUsuario', '3');
    env.contexto.actualizarVisibilidadClienteAsesor();
    assert.equal(env.getNodo('#clienteAsesorGroup').clases.has('d-none'), false);
    assert.equal(env.getNodo('#clienteAsesorUsuario').props.required, true);

    env.setVal('#rolUsuario', '2');
    env.contexto.actualizarVisibilidadClienteAsesor();
    assert.equal(env.getNodo('#clienteAsesorGroup').clases.has('d-none'), true);
    assert.equal(env.getNodo('#clienteAsesorUsuario').props.required, false);
  });

  it('respeta data-puede-escribir=false: no consulta clientes ni muestra acciones', () => {
    const env = entornoUsuario({
      iniciales: { '#usuarioApp': { attrs: { 'data-puede-escribir': 'false' } } }
    });
    assert.equal(env.contexto.puedeEscribirUsuario(), false);
    assert.equal(env.ajaxDe('/ClienteAsesor/Listar?activo=true').length, 0);

    const cfg = env.state.dataTables['#tblUsuarios'].config;
    assert.equal(cfg.ajax.url, '/Usuario/GetAllDataTable');
    assert.equal(cfg.ajax.type, 'GET');
    const colAcciones = cfg.columns[4];
    assert.equal(colAcciones.render(1, null, {}), '');

    // eliminar no debe hacer nada
    env.contexto.eliminarUsuario(1);
    assert.equal(env.state.confirmaciones.length, 0);
    // abrir modal no debe abrir
    env.contexto.abrirModalUsuario(1, 'editar');
    assert.equal(env.state.modalShows.length, 0);
  });

  it('carga clientes del asesor con opciones como texto y conserva la selección', () => {
    const env = entornoUsuario();
    const get = env.ajaxDe('/ClienteAsesor/Listar?activo=true')[0];
    assert.ok(get);
    assert.equal(get.type, 'GET');
    env.setVal('#clienteAsesorUsuario', '2');
    get.success({
      success: true,
      listObject: [
        { id: 1, nombre: 'Cliente <img src=x>' },
        { id: 2, nombre: 'Cliente Dos' }
      ]
    });
    const select = env.getNodo('#clienteAsesorUsuario');
    assert.equal(select.hijos.length, 3);
    assert.equal(select.hijos[0].texto, 'Seleccione un cliente...');
    assert.equal(select.hijos[1].texto, 'Cliente <img src=x>');
    assert.equal(select.hijos[1]._html, '');
    assert.equal(select.value, '2');

    get.success({ success: false });
    assert.equal(select.hijos.length, 3, 'no cambia si success false');
  });

  it('configura DataTable de usuarios con roles, badges y botones escapados', () => {
    const env = entornoUsuario();
    const cfg = env.state.dataTables['#tblUsuarios'].config;
    assert.equal(cfg.columns[0].render('<b>x</b>'), env.contexto.DataTable.render.text()('<b>x</b>'));
    assert.equal(cfg.columns[1].render(0), 'Administrador');
    assert.equal(cfg.columns[1].render(3), 'Productor');
    assert.equal(cfg.columns[1].render(4), 'Lectura');
    assert.match(cfg.columns[1].render('<img>'), /&lt;img&gt;/);
    assert.match(cfg.columns[3].render(true), /Activo/);
    assert.match(cfg.columns[3].render(false), /Inactivo/);
    const botones = cfg.columns[4].render('7"><img src=x>', null, {});
    assert.match(botones, /btn-edit/);
    assert.match(botones, /btn-delete/);
    assert.ok(!botones.includes('<img'));
    assert.match(botones, /data-id="7&quot;&gt;&lt;img src=x&gt;"/);
  });

  it('validarContrasenas marca validez personalizada según coincidencia', () => {
    const env = entornoUsuario();
    env.setVal('#contrasenaUsuario', 'abc');
    env.setVal('#confirmarContrasena', 'xyz');
    env.contexto.validarContrasenas();
    assert.equal(env.getNodo('#confirmarContrasena').customValidity, 'Las contraseñas no coinciden');
    env.setVal('#confirmarContrasena', 'abc');
    env.contexto.validarContrasenas();
    assert.equal(env.getNodo('#confirmarContrasena').customValidity, '');
    env.setVal('#confirmarContrasena', '');
    env.contexto.validarContrasenas();
    assert.equal(env.getNodo('#confirmarContrasena').customValidity, '');
  });

  it('abrirModalUsuario y cargarDatosUsuario llenan formulario y crean id oculto', () => {
    const env = entornoUsuario({ ausentes: ['#idUsuario'] });
    env.contexto.abrirModalUsuario(0, 'crear');
    assert.equal(env.state.modalShows.length, 1);
    assert.match(env.getNodo('#modalUsuarioLabel')._html, /Nuevo Usuario/);
    assert.equal(env.getNodo('#contrasenaGroup').visible, true);

    env.contexto.abrirModalUsuario(5, 'editar');
    assert.match(env.getNodo('#modalUsuarioLabel')._html, /Editar Usuario/);
    const get = env.ajaxDe('/Usuario/GetById/5')[0];
    assert.ok(get);
    assert.equal(get.type, 'GET');
    get.success({
      success: true,
      data: {
        id: 5,
        nombre: 'Ana',
        email: 'ana@x.com',
        phoneNumber: '555',
        rol: 3,
        activo: false,
        idClienteAsesor: 2
      }
    });
    assert.equal(env.getNodo('#nombreUsuario').value, 'Ana');
    assert.equal(env.getNodo('#emailUsuario').value, 'ana@x.com');
    assert.equal(env.getNodo('#telefonoUsuario').value, '555');
    assert.equal(env.getNodo('#rolUsuario').value, 3);
    assert.equal(env.getNodo('#estadoUsuario').value, 'false');
    assert.equal(env.getNodo('#clienteAsesorUsuario').value, 2);
    assert.equal(env.getNodo('#clienteAsesorOriginal').value, 2);
    assert.equal(env.getNodo('#contrasenaGroup').visible, false);
    assert.equal(env.getNodo('#idUsuario').value, 5);
    assert.equal(env.getNodo('#clienteAsesorGroup').clases.has('d-none'), false);

    get.success({ success: false, message: 'Usuario borrado' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Usuario borrado');

    env.contexto.limpiarFormulario();
    assert.equal(env.getNodo('#formUsuario').clases.has('was-validated'), false);
    assert.equal(env.getNodo('#contrasenaGroup').visible, true);
    assert.equal(env.getNodo('#confirmarContrasena').props.required, 'required');
    assert.equal(env.getNodo('#clienteAsesorUsuario').value, '');
    assert.equal(env.getNodo('#clienteAsesorOriginal').value, '');
  });

  it('guardarUsuario valida, arma payload permitido, crea y actualiza con CSRF y asignación', () => {
    const env = entornoUsuario();
    env.setVal('#nombreUsuario', '  Ana  ');
    env.setVal('#emailUsuario', ' ana@x.com ');
    env.setVal('#telefonoUsuario', '  ');
    env.setVal('#rolUsuario', '1');
    env.setVal('#estadoUsuario', 'true');
    env.setVal('#idUsuario', '');
    env.setVal('#contrasenaUsuario', 'p1');
    env.setVal('#confirmarContrasena', 'p1');
    const btn = env.getNodo('#formUsuario button[type="submit"]');
    btn._html = 'Guardar';

    env.contexto.guardarUsuario();
    const crear = env.ultimoAjax();
    assert.equal(crear.url, '/Usuario/Create');
    assert.equal(crear.type, 'POST');
    assert.equal(crear.contentType, 'application/json');
    assert.equal(crear.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(crear), {
      Id: 0,
      Nombre: 'Ana',
      Email: 'ana@x.com',
      PhoneNumber: null,
      Rol: 1,
      Activo: true,
      IdClienteAsesor: null,
      Password: 'p1'
    });
    assert.equal(btn.disabled, true);
    assert.match(btn._html, /Guardando/);
    crear.complete();
    assert.equal(btn.disabled, false);
    assert.equal(btn._html, 'Guardar');
    crear.success({ success: true, message: 'Usuario creado' });
    assert.equal(env.state.exitos.at(-1).mensaje, 'Usuario creado');
    assert.deepEqual(env.state.modalHides.includes('#modalUsuario'), true);
    assert.equal(env.state.reloads, 1);

    crear.success({ success: false, message: 'Mail repetido' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Mail repetido');

    // Edición con rol acotado: valida cliente obligatorio y payload numérico
    const edit = entornoUsuario();
    edit.setVal('#idUsuario', '9');
    edit.setVal('#nombreUsuario', 'Beto');
    edit.setVal('#emailUsuario', 'beto@x.com');
    edit.setVal('#rolUsuario', '4');
    edit.setVal('#estadoUsuario', 'false');
    edit.setVal('#clienteAsesorOriginal', '2');
    edit.setVal('#clienteAsesorUsuario', '');
    edit.contexto.guardarUsuario();
    assert.equal(edit.state.ajax.filter((a) => a.url === '/Usuario/Update').length, 0);
    assert.equal(edit.getNodo('#clienteAsesorUsuario').clases.has('is-invalid'), true);

    edit.setVal('#clienteAsesorUsuario', '3');
    edit.contexto.guardarUsuario();
    const actualizar = edit.ajaxDe('/Usuario/Update')[0];
    assert.ok(actualizar);
    assert.equal(actualizar.type, 'PUT');
    assert.equal(actualizar.headers['X-CSRF-TOKEN'], TOKEN);
    const body = cuerpoJson(actualizar);
    assert.equal(body.Id, 9);
    assert.equal(body.Rol, 4);
    assert.equal(body.Activo, false);
    assert.equal(body.IdClienteAsesor, 3);
    assert.equal(body.Password, undefined);

    actualizar.success({ success: true });
    const asignar = edit.ajaxDe('/Usuario/AsignarClienteAsesor')[0];
    assert.ok(asignar);
    assert.equal(asignar.type, 'POST');
    assert.equal(asignar.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(asignar), { IdUsuario: 9, IdClienteAsesor: 3 });
    asignar.success({ success: false, message: 'No asignado' });
    assert.equal(edit.state.errores.at(-1).mensaje, 'No asignado');

    // Formulario inválido o contraseñas distintas en creación
    const invalido = entornoUsuario({ formValidez: { '#formUsuario': false } });
    invalido.contexto.guardarUsuario();
    assert.equal(invalido.state.ajax.length, 1, 'solo la carga inicial de clientes');
    assert.equal(invalido.getNodo('#formUsuario').clases.has('was-validated'), true);

    const mismatch = entornoUsuario();
    mismatch.setVal('#idUsuario', '');
    mismatch.setVal('#contrasenaUsuario', 'a');
    mismatch.setVal('#confirmarContrasena', 'b');
    mismatch.contexto.guardarUsuario();
    assert.equal(mismatch.state.ajax.length, 1, 'solo la carga inicial de clientes');
    assert.equal(mismatch.getNodo('#confirmarContrasena').customValidity, 'Las contraseñas no coinciden');
  });

  it('eliminarUsuario confirma, usa DELETE con token, recarga y cierra alertas', async () => {
    const env = entornoUsuario();
    env.contexto.eliminarUsuario(8);
    await esperarMicrotareas();
    assert.equal(env.state.confirmaciones.length, 1);
    assert.equal(env.state.loading.length, 1);
    const del = env.ajaxDe('/Usuario/Delete/8')[0];
    assert.ok(del);
    assert.equal(del.type, 'DELETE');
    assert.equal(del.headers['X-CSRF-TOKEN'], TOKEN);
    del.success({ success: true, message: 'Eliminado' });
    assert.equal(env.state.reloads, 1);
    assert.equal(env.state.exitos.at(-1).mensaje, 'Eliminado');
    assert.equal(env.state.cerrarAlertas, 1);

    del.success({ success: false, message: 'Tiene registros' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Tiene registros');

    del.error({ responseJSON: { message: 'Falla' } }, null, 'err');
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al conectar con el servidor: Falla');
    assert.equal(env.state.consoleErrors.length, 1);

    const cancelado = entornoUsuario({ confirmResultado: false });
    cancelado.contexto.eliminarUsuario(8);
    await esperarMicrotareas();
    assert.equal(cancelado.ajaxDe('/Usuario/Delete/8').length, 0);
  });

  it('cumple contrato CSP y la vista Usuario incluye atributo de permisos y script local', () => {
    sinFetchNiInnerHtml(fuenteUsuario, 'usuario.js');
    assert.match(fuenteUsuario, /X-CSRF-TOKEN/);
    assert.match(fuenteUsuario, /escapeHtml\(/);
    assert.ok(fuenteUsuario.includes('/Usuario/GetAllDataTable'));
    assert.ok(fuenteUsuario.includes('/Usuario/AsignarClienteAsesor'));
    verificarVistaCsp(vistaUsuario, '~/js/views/usuario.js', 'Usuario/Index.cshtml');
    assert.match(vistaUsuario, /id="usuarioApp"/);
    assert.match(vistaUsuario, /data-puede-escribir=/);
  });
});
