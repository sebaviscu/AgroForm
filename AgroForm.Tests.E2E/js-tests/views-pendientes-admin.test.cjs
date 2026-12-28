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

const fuenteCore = leerJs('views', 'administradorCore.js');
const fuenteLicencias = leerJs('views', 'administradorLicencias.js');
const fuenteCategorias = leerJs('views', 'administradorCategorias.js');
const vistaAdmin = leerVista('Administrador', 'Index.cshtml');

const TOKEN = 'token-admin-csrf';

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
    swal: [],
    swalClose: 0,
    swalShowLoading: 0,
    mensajes: [],
    confirmaciones: [],
    errores: [],
    exitos: [],
    htmlSets: [],
    modalCalls: [],
    modalShows: [],
    modalHides: [],
    removed: [],
    timeouts: [],
    dataTables: {},
    reloads: 0,
    prefilters: [],
    formValidez: Object.assign({}, opciones.formValidez || {}),
    confirmResultado: opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    consoleErrors: []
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
        if (arguments.length === 1) {
          return nodos[0] ? nodos[0].attrs[nombre] : undefined;
        }
        for (const n of nodos) {
          n.attrs[nombre] = valor;
          if (nombre.startsWith('data-')) n.datos[nombre.slice(5)] = valor;
          if (nombre === 'id') registrarNodoPorId(n);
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
        for (const n of nodos) {
          n.listeners = n.listeners.filter((l) => l.evento !== evento);
        }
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
      each(fn) {
        nodos.forEach((n, i) => fn.call(n, i, n));
        return w;
      },
      remove() {
        for (const n of nodos) n.removed = true;
        state.removed.push(w._selector);
        return w;
      },
      modal(accion) {
        state.modalCalls.push({ selector: w._selector, accion });
        if (accion === 'show') state.modalShows.push(w._selector);
        if (accion === 'hide') state.modalHides.push(w._selector);
        return w;
      },
      serializeArray() {
        const n = nodos[0];
        return n && Array.isArray(n.serializeArrayResult) ? n.serializeArrayResult : [];
      },
      DataTable(config) {
        const clave = w._selector;
        const tabla = {
          config,
          destroyed: false,
          destroy() { this.destroyed = true; },
          draw() {},
          ajax: { reload() { state.reloads += 1; } }
        };
        state.dataTables[clave] = tabla;
        return tabla;
      }
    };
    nodos.forEach((n, i) => {
      Object.defineProperty(w, i, { value: n, enumerable: false, configurable: true });
    });
    return w;
  }

  const documento = { _esDocumento: true, readyState: 'complete' };
  const docWrapper = {
    _esWrapper: true,
    _nodos: [],
    length: 0,
    ready(fn) { state.ready.push(fn); return docWrapper; },
    on() { return docWrapper; }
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
    const resultado = ajaxJq(opcionesAjax);
    const auto = state.onAjax ? state.onAjax(opcionesAjax, state) : null;
    if (auto && 'ok' in auto) {
      if (typeof cb === 'function') cb(auto.ok);
      if (typeof resultado._done === 'function') resultado._done(auto.ok);
    }
    return resultado;
  };
  $.getJSON = $.get;
  $.each = function (coleccion, fn) {
    if (Array.isArray(coleccion)) coleccion.forEach((v, i) => fn.call(v, i, v));
    else if (coleccion && typeof coleccion === 'object') Object.keys(coleccion).forEach((k) => fn.call(coleccion[k], k, coleccion[k]));
    return coleccion;
  };
  $.ajaxPrefilter = function (fn) {
    state.prefilters.push(fn);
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

  const bootstrap = { Modal };

  const Swal = {
    fire(opts) {
      state.swal.push(opts);
      if (opts && typeof opts.didOpen === 'function') opts.didOpen();
      if (opts && opts.icon === 'question') {
        return Promise.resolve({ isConfirmed: state.confirmResultado });
      }
      return Promise.resolve({});
    },
    close() { state.swalClose += 1; },
    showLoading() { state.swalShowLoading += 1; }
  };

  const contexto = {
    window: null,
    document: documento,
    $,
    jQuery: $,
    bootstrap,
    Swal,
    DataTable: DataTableGlobal,
    console: {
      error(...args) { state.consoleErrors.push(args); },
      log() {}
    },
    setTimeout(fn, ms) {
      state.timeouts.push({ fn, ms });
      return state.timeouts.length;
    },
    clearTimeout() {},
    alert(mensaje) { state.mensajes.push({ tipo: 'alert', mensaje }); },
    location: { href: '', reload() {} },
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

  if (opciones.escapeHtml === false) {
    // se deja sin definir para probar el fallback local
  } else if (opciones.escapeHtml === 'custom') {
    contexto.escapeHtml = () => 'CUSTOM';
  } else {
    contexto.escapeHtml = escapeHtmlTest;
  }

  if (opciones.colorHexSeguro === false) {
    // fallback local
  } else if (opciones.colorHexSeguro === 'custom') {
    contexto.colorHexSeguro = () => 'CUSTOM';
  } else {
    contexto.colorHexSeguro = colorHexSeguroTest;
  }

  contexto.mostrarMensaje = (mensaje, tipo) => state.mensajes.push({ mensaje, tipo });
  if (opciones.conStubsVista !== false) {
    contexto.mostrarError = (mensaje, titulo) => state.errores.push({ mensaje, titulo });
    contexto.mostrarExito = (mensaje, titulo) => state.exitos.push({ mensaje, titulo });
    contexto.mostrarConfirmacion = (mensaje, titulo) => {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: state.confirmResultado });
    };
  }

  vm.runInContext(fuente, vm.createContext(contexto), { filename: opciones.filename || 'view.js' });
  state.ready.forEach((fn) => fn());

  return {
    contexto,
    state,
    $,
    iniciales: opciones.iniciales || {},
    setVal(selector, valor) {
      $(selector).val(valor);
    },
    getNodo(selector) {
      return $(selector)._nodos[0];
    },
    ajaxDe(url) {
      return state.ajax.filter((a) => a.url === url);
    },
    ultimoAjax() {
      return state.ajax[state.ajax.length - 1];
    },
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
      assert.ok(h, `falta handler click ${selector}`);
      return h.fn.call(h.nodo, { preventDefault() {} });
    }
  };
}

async function esperarMicrotareas() {
  await new Promise((resolve) => setImmediate(resolve));
}

function cuerpoJson(call) {
  return JSON.parse(call.data);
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

describe('administradorCore.js: prefilter CSRF global de la consola', () => {
  function prefilterDe(opciones = {}) {
    const env = crearEntorno(fuenteCore, Object.assign({ filename: 'administradorCore.js', conStubsVista: false }, opciones));
    assert.equal(env.state.prefilters.length, 1);
    return { env, prefilter: env.state.prefilters[0] };
  }

  it('agrega X-CSRF-TOKEN a POST/PUT/DELETE/PATCH con el token del formulario', () => {
    const { env, prefilter } = prefilterDe();
    for (const metodo of ['POST', 'PUT', 'DELETE', 'PATCH', 'post']) {
      const options = { type: metodo };
      prefilter(options, {}, {});
      assert.equal(options.headers['X-CSRF-TOKEN'], TOKEN, `debe agregar token en ${metodo}`);
    }
    assert.equal(env.state.prefilters.length, 1);
  });

  it('no agrega header en GET/HEAD/OPTIONS, sin token ni sobreescribe un header existente', () => {
    const { prefilter } = prefilterDe();
    for (const metodo of ['GET', 'HEAD', 'OPTIONS']) {
      const options = { type: metodo };
      prefilter(options, {}, {});
      assert.equal(options.headers, undefined, `${metodo} no debe agregar headers`);
    }
    const sinTipo = {};
    prefilter(sinTipo, {}, {});
    assert.equal(sinTipo.headers, undefined);

    const existente = { type: 'POST', headers: { 'X-CSRF-TOKEN': 'otro' } };
    prefilter(existente, {}, {});
    assert.equal(existente.headers['X-CSRF-TOKEN'], 'otro');

    const sinToken = prefilterDe({ token: '' });
    const options = { type: 'POST' };
    sinToken.prefilter(options, {}, {});
    assert.equal(options.headers, undefined);
  });

  it('cumple contrato CSP y la vista Administrador carga el core con antiforgery', () => {
    sinFetchNiInnerHtml(fuenteCore, 'administradorCore.js');
    assert.match(fuenteCore, /X-CSRF-TOKEN/);
    assert.match(vistaAdmin, /@Html\.AntiForgeryToken\(\)/);
    assert.match(vistaAdmin, /<script src="~\/js\/views\/administradorCore\.js" asp-append-version="true"><\/script>/);
    const posCore = vistaAdmin.indexOf('administradorCore.js');
    const posLicencias = vistaAdmin.indexOf('administradorLicencias.js');
    const posCategorias = vistaAdmin.indexOf('administradorCategorias.js');
    assert.ok(posCore > -1 && posCore < posLicencias && posLicencias < posCategorias);
  });
});

describe('administradorCategorias.js: catálogo de cultivos', () => {
  function crearEntornoCategorias(opciones = {}) {
    return crearEntorno(fuenteCategorias, Object.assign({
      filename: 'administradorCategorias.js',
      escapeHtml: false,
      colorHexSeguro: false
    }, opciones));
  }

  it('registra fallback de escapeHtml y colorHexSeguro solo si faltan', () => {
    const env = crearEntornoCategorias();
    assert.equal(typeof env.contexto.escapeHtml, 'function');
    assert.equal(env.contexto.escapeHtml('<b>"x"</b> & `'), '&lt;b&gt;&quot;x&quot;&lt;/b&gt; &amp; &#96;');
    assert.equal(env.contexto.escapeHtml(null), '');
    assert.equal(env.contexto.colorHexSeguro('#abc'), '#abc');
    assert.equal(env.contexto.colorHexSeguro('red'), '#6c757d');
    assert.equal(env.contexto.colorHexSeguro('javascript:alert(1)', '#fff'), '#fff');

    const custom = crearEntornoCategorias({ escapeHtml: 'custom', colorHexSeguro: 'custom' });
    assert.equal(custom.contexto.escapeHtml('x'), 'CUSTOM');
    assert.equal(custom.contexto.colorHexSeguro('x'), 'CUSTOM');
  });

  it('configura DataTable de cultivos con endpoint, dataSrc y renders seguros', () => {
    const env = crearEntornoCategorias();
    const tabla = env.state.dataTables['#tblCultivos'];
    assert.ok(tabla, 'debe inicializar #tblCultivos');
    const config = tabla.config;
    assert.equal(config.ajax.url, '/Cultivo/GetAllDataTable');
    assert.equal(config.ajax.type, 'GET');
    assert.equal(config.ajax.dataSrc({ success: true, data: [1, 2] }).length, 2);
    assert.equal(config.ajax.dataSrc({ success: false }).length, 0);

    const cols = config.columns;
    const textoRender = env.contexto.DataTable.render.text();
    assert.deepEqual(cols[0].render, textoRender);
    assert.deepEqual(cols[1].render, textoRender);

    assert.match(cols[2].render('#ff0000'), /--cultivo-color: #ff0000/);
    assert.match(cols[2].render('#ff0000'), /#ff0000/);
    assert.equal(cols[2].render('#fff;background:url(javascript:1)'), '<span class="text-muted">-</span>');
    assert.equal(cols[2].render(null), '<span class="text-muted">-</span>');

    assert.match(cols[3].render(true), /badge bg-success[^>]*>Activo/);
    assert.match(cols[3].render(false), /badge bg-danger[^>]*>Inactivo/);

    const botones = cols[4].render('12"><img src=x onerror=alert(1)>');
    assert.match(botones, /btn-edit-cultivo/);
    assert.match(botones, /btn-delete-cultivo/);
    assert.ok(!botones.includes('<img'), 'no debe inyectar HTML desde el id');
    assert.match(botones, /data-id="12&quot;&gt;&lt;img src=x onerror=alert\(1\)&gt;"/);
  });

  it('abre modal nuevo limpia campos y sincroniza color picker con el input de texto', () => {
    const env = crearEntornoCategorias();
    env.setVal('#idCultivo', '99');
    env.setVal('#formCultivo', 'algo');
    env.click('#btnNuevoCultivo');
    assert.deepEqual(env.state.modalShows.includes('#modalCultivo'), true);
    assert.equal(env.getNodo('#idCultivo').value, '');
    assert.equal(env.getNodo('#activoCultivo').checked, true);
    assert.equal(env.getNodo('#colorCultivoPicker').value, '#FF5733');
    assert.equal(env.getNodo('#formCultivo').value, '');

    const inputColor = env.handler('#colorCultivo', 'input');
    assert.ok(inputColor);
    inputColor.fn.call(env.getNodo('#colorCultivo'));
    // con el valor actual (vacío) el picker no debe cambiar
    assert.equal(env.getNodo('#colorCultivoPicker').value, '#FF5733');
    env.setVal('#colorCultivo', '#a1b2c3');
    inputColor.fn.call(env.getNodo('#colorCultivo'));
    assert.equal(env.getNodo('#colorCultivoPicker').value, '#a1b2c3');

    const inputPicker = env.handler('#colorCultivoPicker', 'input');
    assert.ok(inputPicker);
    env.setVal('#colorCultivoPicker', '#000000');
    inputPicker.fn.call(env.getNodo('#colorCultivoPicker'));
    assert.equal(env.getNodo('#colorCultivo').value, '#000000');
  });

  it('cargarCultivo consulta /Cultivo/GetById/{id} y llena el formulario o informa error', () => {
    const env = crearEntornoCategorias();
    env.contexto.cargarCultivo(7);
    const get = env.state.ajax.find((a) => a.url === '/Cultivo/GetById/7');
    assert.ok(get);
    assert.equal(get.type, 'GET');

    get.success({ success: true, object: { id: 7, nombre: 'Maíz', orden: 2, color: '#123456', activo: false } });
    assert.equal(env.getNodo('#idCultivo').value, 7);
    assert.equal(env.getNodo('#nombreCultivo').value, 'Maíz');
    assert.equal(env.getNodo('#ordenCultivo').value, 2);
    assert.equal(env.getNodo('#colorCultivo').value, '#123456');
    assert.equal(env.getNodo('#colorCultivoPicker').value, '#123456');
    assert.equal(env.getNodo('#activoCultivo').checked, false);
    assert.deepEqual(env.state.modalShows, ['#modalCultivo']);

    get.success({ success: true, data: { id: 8, nombre: 'Soja', orden: 1, activo: true } });
    assert.equal(env.getNodo('#nombreCultivo').value, 'Soja');
    assert.equal(env.getNodo('#colorCultivoPicker').value, '#FF5733');

    get.success({ success: false, message: 'Cultivo inexistente' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Cultivo inexistente');
    get.success({ success: false });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error al cargar cultivo');
  });

  it('guardarEntidad arma payload con tipos numéricos, Activo booleano y URL/método según id', () => {
    const env = crearEntornoCategorias();
    const formNodo = env.getNodo('#formCultivo');
    formNodo.serializeArrayResult = [
      { name: 'Nombre', value: 'Trigo' },
      { name: 'IdCultivo', value: '5' },
      { name: 'Tipo', value: '2' },
      { name: 'Orden', value: '3' }
    ];
    env.setVal('#idCultivo', '5');
    env.setVal('#formCultivo [name="Activo"]', '');
    env.getNodo('#formCultivo [name="Activo"]').checked = true;
    let reloads = 0;
    const tabla = { ajax: { reload() { reloads += 1; } } };

    env.contexto.guardarEntidad('/Cultivo/', 'idCultivo', 'formCultivo', tabla, '#modalCultivo');
    const update = env.state.ajax.at(-1);
    assert.equal(update.url, '/Cultivo/Update');
    assert.equal(update.type, 'PUT');
    assert.equal(update.contentType, 'application/json');
    const bodyUpdate = cuerpoJson(update);
    assert.equal(bodyUpdate.Nombre, 'Trigo');
    assert.equal(bodyUpdate.IdCultivo, 5);
    assert.equal(bodyUpdate.Tipo, 2);
    assert.equal(bodyUpdate.Orden, 3);
    assert.equal(bodyUpdate.Activo, true);
    assert.equal(bodyUpdate.Id, 5);

    update.success({ success: true });
    assert.equal(reloads, 1);
    assert.deepEqual(env.state.modalHides, ['#modalCultivo']);
    assert.ok(env.state.mensajes.some((m) => m.mensaje === 'Guardado correctamente'));

    env.setVal('#idCultivo', '');
    env.contexto.guardarEntidad('/Cultivo/', 'idCultivo', 'formCultivo', tabla, '#modalCultivo');
    const crear = env.state.ajax.at(-1);
    assert.equal(crear.url, '/Cultivo/Create');
    assert.equal(crear.type, 'POST');
    const bodyCrear = cuerpoJson(crear);
    assert.equal(bodyCrear.Id, undefined);
    assert.equal(bodyCrear.IdCultivo, 5);

    crear.success({ success: false, message: 'Nombre repetido' });
    assert.equal(env.state.errores.at(-1).mensaje, 'Nombre repetido');
    crear.error({ status: 500 });
    assert.equal(env.state.errores.at(-1).mensaje, 'Error en la comunicación con el servidor');
  });

  it('eliminarEntidad confirma antes de borrar y reporta éxito o error', async () => {
    const env = crearEntornoCategorias();
    let reloads = 0;
    const tabla = { ajax: { reload() { reloads += 1; } } };
    env.contexto.eliminarEntidad('/Cultivo/Delete/', 12, tabla);
    await esperarMicrotareas();
    assert.equal(env.state.confirmaciones.length, 1);
    const del = env.state.ajax.find((a) => a.url === '/Cultivo/Delete/12');
    assert.ok(del);
    assert.equal(del.type, 'DELETE');
    del.success({ success: true });
    assert.equal(reloads, 1);
    assert.equal(env.state.exitos.at(-1).mensaje, 'Eliminado correctamente');

    del.success({ success: false, message: 'En uso' });
    assert.equal(env.state.errores.at(-1).mensaje, 'En uso');

    const cancelado = crearEntornoCategorias({ confirmResultado: false });
    cancelado.contexto.eliminarEntidad('/Cultivo/Delete/', 13, tabla);
    await esperarMicrotareas();
    assert.equal(cancelado.state.ajax.length, 0);
  });

  it('cumple contrato CSP/seguridad y la vista usa un solo token compartido sin scripts inline', () => {
    sinFetchNiInnerHtml(fuenteCategorias, 'administradorCategorias.js');
    assert.match(fuenteCategorias, /\$\.ajax\s*\(/);
    assert.match(fuenteCategorias, /\$\.get\s*\(/);
    assert.ok(fuenteCategorias.includes('/Cultivo/GetAllDataTable'));
    assert.ok(fuenteCategorias.includes('/Cultivo/Delete/'));
    assert.equal((fuenteCategorias.match(/innerHTML/g) || []).length, 0);
    assert.doesNotMatch(fuenteCategorias, /\.html\s*\(/);
  });
});

describe('administradorLicencias.js: gestión de licencias, pagos, catálogos y simulación', () => {
  function crearEntornoLicencias(opciones = {}) {
    return crearEntorno(fuenteLicencias, Object.assign({
      filename: 'administradorLicencias.js',
      escapeHtml: false,
      conStubsVista: false
    }, opciones));
  }

  const hoyLocal = () => {
    const d = new Date();
    const mm = String(d.getMonth() + 1).padStart(2, '0');
    const dd = String(d.getDate()).padStart(2, '0');
    return `${d.getFullYear()}-${mm}-${dd}`;
  };
  const sumarDias = (n) => {
    const d = new Date();
    d.setHours(0, 0, 0, 0);
    d.setDate(d.getDate() + n);
    const mm = String(d.getMonth() + 1).padStart(2, '0');
    const dd = String(d.getDate()).padStart(2, '0');
    return `${d.getFullYear()}-${mm}-${dd}`;
  };

  it('inicializa DataTables de licencias y catálogos con endpoints y renders escapados', () => {
    const env = crearEntornoLicencias();
    const tablaLic = env.state.dataTables['#tblLicencias'];
    const tablaCat = env.state.dataTables['#tblCatalogos'];
    assert.ok(tablaLic && tablaCat);

    const cfgLic = tablaLic.config;
    assert.equal(cfgLic.ajax.url, '/Licencia/GetAllDataTable');
    assert.equal(cfgLic.ajax.type, 'GET');
    assert.equal(cfgLic.ajax.dataSrc({ success: true, data: [1] }).length, 1);
    assert.equal(cfgLic.ajax.dataSrc({ success: false }).length, 0);

    const cols = cfgLic.columns;
    assert.match(cols[1].render({ nombreContacto: '<img src=x onerror=1>', numeroContacto: '123' }), /&lt;img/);
    assert.ok(!cols[1].render({ nombreContacto: '<img src=x onerror=1>' }).includes('<img'));
    assert.equal(cols[2].render(0), '<span class="badge bg-secondary">Básica</span>');
    assert.equal(cols[2].render(1), '<span class="badge bg-warning">Premium</span>');
    assert.match(cols[2].render('<script>'), /&lt;script&gt;/);
    assert.match(cols[3].render(true), /Activa/);
    assert.match(cols[3].render(false), /Inactiva/);
    assert.match(cols[4].render(true), /Prueba/);
    assert.match(cols[4].render(false), /Completa/);
    assert.equal(cols[5].render(null), 'N/A');
    assert.notEqual(cols[5].render('2026-12-28T00:00:00'), 'N/A');
    assert.equal(cols[6].render({}), 'Sin pagos');
    const conPago = cols[6].render({ ultimoPago: { fecha: '2026-12-01', precio: '1000' } });
    assert.match(conPago, /1000/);

    const botones = cols[7].render('4"><script>alert(1)</script>', null, { razonSocial: '<b>ACME</b>' });
    assert.match(botones, /btn-edit/);
    assert.match(botones, /btn-pagos/);
    assert.match(botones, /btn-simular/);
    assert.match(botones, /btn-delete/);
    assert.ok(!botones.includes('<script>'), 'no debe inyectar script desde el id');
    assert.match(botones, /data-nombre="&lt;b&gt;ACME&lt;\/b&gt;"/);

    const cfgCat = tablaCat.config;
    assert.equal(cfgCat.ajax.url, '/Catalogo/GetAllDataTable');
    assert.equal(cfgCat.ajax.dataSrc({ success: true, data: [1, 2] }).length, 2);
    assert.equal(cfgCat.columns[0].render(10), '<span class="badge bg-danger">Plaga</span>');
    assert.equal(cfgCat.columns[0].render(99), '<span class="badge bg-light text-dark">Otro</span>');
    assert.match(cfgCat.columns[0].render('<img>'), /&lt;img&gt;/);
    assert.equal(cfgCat.columns[2].render(null), '<span class="text-muted">Sin descripción</span>');
    assert.match(cfgCat.columns[2].render('<b>x</b>'), /&lt;b&gt;x&lt;\/b&gt;/);
    assert.match(cfgCat.columns[4].render(3, null, {}), /data-id="3"/);
  });

  it('cargarPlanesLicencia carga opciones como texto, conserva el valor actual e ignora success false', () => {
    const env = crearEntornoLicencias();
    env.setVal('#planLicencia', '2');
    const planes = env.ajaxDe('/Plan/GetAll');
    assert.equal(planes.length, 1);
    assert.equal(planes[0].type, 'GET');

    planes[0].success({
      success: true,
      listObject: [
        { id: 1, nombre: 'Plan <b>A</b>' },
        { id: 2, codigo: 'B' }
      ]
    });
    const select = env.getNodo('#planLicencia');
    assert.equal(select.hijos.length, 3);
    assert.equal(select.hijos[0].value, '');
    assert.equal(select.hijos[0].texto, 'Sin plan (legacy)');
    assert.equal(select.hijos[1].value, '1');
    assert.equal(select.hijos[1].texto, 'Plan <b>A</b>');
    assert.equal(select.hijos[1]._html, '');
    assert.equal(select.hijos[2].texto, 'B');
    assert.equal(select.value, '2');

    const sinPlan = crearEntornoLicencias();
    const nodeSin = sinPlan.getNodo('#planLicencia');
    nodeSin.hijos = [];
    sinPlan.ajaxDe('/Plan/GetAll')[0].success({ success: false });
    assert.equal(nodeSin.hijos.length, 0);
  });

  it('guardarLicencia crea con Usuario anidado, CSRF, loading y restaura botón al completar', () => {
    const env = crearEntornoLicencias();
    env.setVal('#razonSocial', '  ACME  ');
    env.setVal('#nombreContacto', '  Juan  ');
    env.setVal('#numeroContacto', '  ');
    env.setVal('#tipoLicencia', '1');
    env.setVal('#planLicencia', '3');
    env.getNodo('#esPrueba').checked = false;
    env.getNodo('#activoLicencia').checked = true;
    env.setVal('#nombreUsuario', '  Admin  ');
    env.setVal('#emailUsuario', ' admin@acme.com ');
    env.setVal('#contrasenaUsuario', 'secret1');
    env.setVal('#repetirContrasenaUsuario', 'secret1');
    env.setVal('#telefonoUsuario', ' 117 ');
    const btn = env.getNodo('#formLicencia button[type="submit"]');
    btn._html = '<i class="ph ph-check"></i> Guardar';

    env.contexto.guardarLicencia();
    const call = env.state.ajax.at(-1);
    assert.equal(call.url, '/Licencia/CreateWithAdmin');
    assert.equal(call.type, 'POST');
    assert.equal(call.contentType, 'application/json');
    assert.equal(call.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(call), {
      Id: 0,
      RazonSocial: 'ACME',
      NombreContacto: 'Juan',
      NumeroContacto: null,
      TipoLicencia: 1,
      IdPlan: 3,
      EsPrueba: false,
      FechaFinPrueba: null,
      Activo: true,
      Usuario: {
        Nombre: 'Admin',
        Email: 'admin@acme.com',
        Password: 'secret1',
        RepetirPassword: 'secret1',
        PhoneNumber: '117',
        Rol: 0,
        Activo: true
      }
    });
    assert.equal(btn.disabled, true);
    assert.match(btn._html, /Guardando\.\.\./);

    call.complete();
    assert.equal(btn.disabled, false);
    assert.equal(btn._html, '<i class="ph ph-check"></i> Guardar');

    call.success({ success: true, message: 'Licencia creada' });
    assert.equal(env.state.swal.at(-1).icon, 'success');
    assert.equal(env.state.swal.at(-1).text, 'Licencia creada');
    assert.deepEqual(env.state.modalHides.includes('#modalLicencia'), true);
    assert.equal(env.state.reloads, 1);

    call.success({ success: false, message: 'Mail duplicado' });
    assert.equal(env.state.swal.at(-1).icon, 'error');
    assert.equal(env.state.swal.at(-1).text, 'Mail duplicado');
  });

  it('guardarLicencia edición usa PUT /Licencia/Update sin Usuario y valida fecha/password/form', () => {
    const env = crearEntornoLicencias();
    env.setVal('#idLicencia', '9');
    env.setVal('#razonSocial', 'ACME');
    env.setVal('#nombreContacto', 'Juan');
    env.setVal('#numeroContacto', '');
    env.setVal('#tipoLicencia', '0');
    env.setVal('#planLicencia', '');
    env.getNodo('#esPrueba').checked = false;
    env.getNodo('#activoLicencia').checked = true;

    env.contexto.guardarLicencia();
    const call = env.state.ajax.at(-1);
    assert.equal(call.url, '/Licencia/Update');
    assert.equal(call.type, 'PUT');
    const body = cuerpoJson(call);
    assert.equal(body.Id, 9);
    assert.equal(body.IdPlan, null);
    assert.equal(body.Usuario, undefined);

    // Formulario inválido: no envía y marca was-validated
    const invalido = crearEntornoLicencias({ formValidez: { '#formLicencia': false } });
    invalido.contexto.guardarLicencia();
    assert.equal(invalido.state.ajax.length, 2, 'sin envío de licencia');
    assert.equal(invalido.getNodo('#formLicencia').clases.has('was-validated'), true);

    // Contraseñas distintas
    const mismatch = crearEntornoLicencias();
    mismatch.setVal('#idLicencia', '');
    mismatch.setVal('#razonSocial', 'ACME');
    mismatch.setVal('#tipoLicencia', '0');
    mismatch.setVal('#contrasenaUsuario', 'a');
    mismatch.setVal('#repetirContrasenaUsuario', 'b');
    mismatch.contexto.guardarLicencia();
    assert.equal(mismatch.state.ajax.length, 2, 'sin envío de licencia');
    assert.equal(mismatch.state.swal.at(-1).icon, 'error');
    assert.equal(mismatch.state.swal.at(-1).text, 'Las contraseñas no coinciden');
    assert.equal(mismatch.getNodo('#repetirContrasenaUsuario').clases.has('is-invalid'), true);

    // Fecha de prueba anterior a hoy
    const pasada = crearEntornoLicencias();
    pasada.setVal('#razonSocial', 'ACME');
    pasada.setVal('#tipoLicencia', '0');
    pasada.getNodo('#esPrueba').checked = true;
    pasada.setVal('#fechaFinPrueba', sumarDias(-1));
    pasada.contexto.guardarLicencia();
    assert.equal(pasada.state.ajax.length, 2, 'sin envío de licencia');
    assert.equal(pasada.state.swal.at(-1).text, 'La fecha de fin de prueba no puede ser anterior a la fecha actual.');

    // Fecha futura válida
    const futura = crearEntornoLicencias();
    futura.setVal('#razonSocial', 'ACME');
    futura.setVal('#tipoLicencia', '0');
    futura.getNodo('#esPrueba').checked = true;
    futura.setVal('#fechaFinPrueba', sumarDias(7));
    futura.contexto.guardarLicencia();
    const callFutura = futura.state.ajax.at(-1);
    assert.equal(cuerpoJson(callFutura).FechaFinPrueba, sumarDias(7));
    assert.equal(cuerpoJson(callFutura).EsPrueba, true);
  });

  it('agregarPago evita doble submit, arma payload numérico y recarga la licencia', () => {
    const env = crearEntornoLicencias();
    env.setVal('#tipoPago', '0');
    env.setVal('#precioPago', '1500.50');
    env.setVal('#fechaPago', '2026-12-28');
    env.setVal('#idLicenciaPago', '7');
    const btn = env.getNodo('#formPagoLicencia button[type="submit"]');
    btn._html = 'Agregar';

    env.contexto.agregarPago();
    const pagos = env.state.ajax.filter((a) => a.url === '/Licencia/CreatePagoLicencia');
    assert.equal(pagos.length, 1);
    const call = pagos[0];
    assert.equal(call.type, 'POST');
    assert.equal(call.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(call), {
      TipoPagoLicencia: 0,
      Precio: 1500.5,
      Fecha: '2026-12-28',
      IdLicencia: 7
    });
    assert.equal(btn.disabled, true);

    env.contexto.agregarPago();
    assert.equal(env.state.ajax.filter((a) => a.url === '/Licencia/CreatePagoLicencia').length, 1, 'no debe duplicar submit');

    call.complete();
    assert.equal(btn.disabled, false);
    assert.equal(btn._html, 'Agregar');

    env.contexto.agregarPago();
    assert.equal(env.state.ajax.filter((a) => a.url === '/Licencia/CreatePagoLicencia').length, 2);

    call.success({ success: true, message: 'Pago agregado' });
    assert.ok(env.state.mensajes.some((m) => m.mensaje === 'Pago agregado' && m.tipo === 'success'));
    assert.equal(env.getNodo('#formPagoLicencia').value, '');
    const recarga = env.state.ajax.at(-1);
    assert.equal(recarga.url, '/Licencia/GetByIdWithPagos?id=7');
    assert.equal(recarga.type, 'GET');

    const invalido = crearEntornoLicencias({ formValidez: { '#formPagoLicencia': false } });
    invalido.contexto.agregarPago();
    assert.equal(invalido.state.ajax.length, 2, 'sin envío de pago');
    assert.equal(invalido.getNodo('#formPagoLicencia').clases.has('was-validated'), true);
  });

  it('verPagosLicencia carga datos, total pagado y tabla de pagos con renders', () => {
    const env = crearEntornoLicencias();
    env.contexto.verPagosLicencia(7);
    const get = env.ajaxDe('/Licencia/GetByIdWithPagos?id=7')[0];
    assert.ok(get);
    get.success({
      success: true,
      object: {
        id: 7,
        razonSocial: 'ACME',
        tipoLicencia: 1,
        activo: true,
        pagoLicencias: [
          { id: 1, tipoPagoLicencia: 0, fecha: '2026-12-01T00:00:00', precio: 1000, fechaCreacion: '2026-12-01T00:00:00' },
          { id: 2, tipoPagoLicencia: 9, fecha: null, precio: 500.5, fechaCreacion: null }
        ]
      }
    });
    assert.equal(env.getNodo('#infoRazonSocial').texto, 'ACME');
    assert.match(env.getNodo('#infoTipoLicencia')._html, /Premium/);
    assert.match(env.getNodo('#infoEstado')._html, /Activa/);
    assert.equal(env.getNodo('#infoTotalPagado').texto, '$1500.50');
    assert.equal(env.getNodo('#idLicenciaPago').value, 7);
    assert.equal(env.state.modalShows.length >= 1, true);

    const tabla = env.state.dataTables['#tblPagosLicencia'];
    assert.ok(tabla);
    const cfg = tabla.config;
    assert.equal(cfg.data.length, 2);
    const cols = cfg.columns;
    assert.match(cols[0].render(0), /Mantenimiento/);
    assert.match(cols[0].render('<script>'), /&lt;script&gt;/);
    assert.equal(cols[1].render(null), 'N/A');
    assert.match(cols[2].render('1500.5'), /\$1500\.50/);
    assert.equal(cols[3].render(null), 'N/A');
    assert.match(cols[4].render('"><b>x</b>'), /&lt;b&gt;x&lt;\/b&gt;/);

    // drawCallback actualiza contador
    cfg.drawCallback.call({
      api() {
        return { data() { return { count() { return 2; } }; } };
      }
    });
    assert.equal(env.getNodo('#contadorPagos').texto, '2 pagos');
    cfg.drawCallback.call({
      api() {
        return { data() { return { count() { return 1; } }; } };
      }
    });
    assert.equal(env.getNodo('#contadorPagos').texto, '1 pago');
  });

  it('eliminarLicencia y eliminarPago confirman, usan DELETE con CSRF y recargan tablas', async () => {
    const env = crearEntornoLicencias();
    env.contexto.eliminarLicencia(5);
    await esperarMicrotareas();
    const del = env.state.ajax.find((a) => a.url === '/Licencia/Delete/5');
    assert.ok(del);
    assert.equal(del.type, 'DELETE');
    assert.equal(del.headers['X-CSRF-TOKEN'], TOKEN);
    del.success({ success: true, message: 'Eliminada' });
    assert.equal(env.state.swalClose >= 1, true);
    assert.equal(env.state.reloads, 1);
    assert.equal(env.state.swal.at(-1).icon, 'success');

    del.success({ success: false, message: 'Tiene pagos' });
    assert.equal(env.state.swal.at(-1).icon, 'error');
    assert.equal(env.state.swal.at(-1).text, 'Tiene pagos');

    env.setVal('#idLicenciaPago', '7');
    env.contexto.eliminarPago(8);
    await esperarMicrotareas();
    const delPago = env.state.ajax.find((a) => a.url === '/Licencia/DeletePagoLicencia/8');
    assert.ok(delPago);
    assert.equal(delPago.type, 'DELETE');
    assert.equal(delPago.headers['X-CSRF-TOKEN'], TOKEN);
    assert.equal(env.state.swalShowLoading, 1);
    delPago.success({ success: true, message: 'Pago eliminado' });
    assert.equal(env.state.ajax.at(-1).url, '/Licencia/GetByIdWithPagos?id=7');

    const cancelado = crearEntornoLicencias({ confirmResultado: false });
    cancelado.contexto.eliminarLicencia(5);
    await esperarMicrotareas();
    assert.equal(cancelado.state.ajax.length, 2, 'no debe llamar DELETE si cancela');
  });

  it('simular/detener licencia usan endpoints correctos, CSRF y redirección con temporizador', async () => {
    const env = crearEntornoLicencias();
    env.contexto.simularLicencia(4, 'ACME');
    await esperarMicrotareas();
    const sim = env.state.ajax.find((a) => a.url === '/Simulacion/SimularLicencia');
    assert.ok(sim);
    assert.equal(sim.type, 'POST');
    assert.equal(sim.contentType, 'application/json');
    assert.equal(sim.headers['X-CSRF-TOKEN'], TOKEN);
    assert.equal(JSON.parse(sim.data), 4);
    sim.success({ success: true, message: 'Simulando', redirectUrl: '/Home/Index' });
    assert.equal(env.state.swal.at(-1).icon, 'success');
    assert.equal(env.state.timeouts.length, 1);
    assert.equal(env.state.timeouts[0].ms, 1200);
    env.state.timeouts[0].fn();
    assert.equal(env.contexto.location.href, '/Home/Index');

    env.contexto.detenerSimulacion();
    await esperarMicrotareas();
    const stop = env.state.ajax.find((a) => a.url === '/Simulacion/DetenerSimulacion');
    assert.ok(stop);
    assert.equal(stop.type, 'POST');
    assert.equal(stop.headers['X-CSRF-TOKEN'], TOKEN);
    stop.success({ success: true, message: 'Fin' });
    assert.equal(env.state.timeouts.length, 2);
    env.state.timeouts[1].fn();
    assert.equal(env.contexto.location.href, '/Administrador/Index');
  });

  it('actualizarEstadoSimulacion muestra u oculta el banner según isSimulating', () => {
    const env = crearEntornoLicencias();
    const get = env.ajaxDe('/Simulacion/GetEstadoSimulacion')[0];
    assert.ok(get);
    get.success({ isSimulating: true, licenciaActual: 7 });
    const body = env.getNodo('body');
    const htmlBanner = body.hijos.map((h) => h._html || '').join('');
    assert.match(htmlBanner, /Modo Simulación/);
    assert.match(htmlBanner, /Viendo licencia 7/);
    assert.match(htmlBanner, /data-action="detener-simulacion"/);

    get.success({ isSimulating: false });
    assert.ok(env.state.removed.includes('#bannerSimulacion'));
  });

  it('actualizarDiasPrueba informa fecha pasada, hoy y cantidad de días con singular/plural', () => {
    const env = crearEntornoLicencias();
    env.contexto.actualizarDiasPrueba('');
    assert.equal(env.getNodo('#diasPruebaTexto').visible, false);

    env.contexto.actualizarDiasPrueba(sumarDias(-2));
    const past = env.getNodo('#diasPruebaTexto');
    assert.match(past.texto, /no puede ser anterior a hoy/);
    assert.equal(past.clases.has('text-danger'), true);
    assert.equal(past.visible, true);

    env.contexto.actualizarDiasPrueba(hoyLocal());
    const hoy = env.getNodo('#diasPruebaTexto');
    assert.equal(hoy.texto, '📅 La prueba finaliza hoy');
    assert.equal(hoy.clases.has('text-muted'), true);
    assert.equal(hoy.clases.has('text-danger'), false);

    env.contexto.actualizarDiasPrueba(sumarDias(1));
    assert.equal(env.getNodo('#diasPruebaTexto').texto, '📅 La prueba durará 1 día');
    env.contexto.actualizarDiasPrueba(sumarDias(5));
    assert.equal(env.getNodo('#diasPruebaTexto').texto, '📅 La prueba durará 5 días');
  });

  it('guardar/eliminar catálogo y getBadgeTipoLicencia respetan endpoints y payload', async () => {
    const env = crearEntornoLicencias();
    assert.equal(env.contexto.getBadgeTipoLicencia(0), '<span class="badge bg-secondary">Básica</span>');
    assert.equal(env.contexto.getBadgeTipoLicencia(1), '<span class="badge bg-warning">Premium</span>');
    assert.match(env.contexto.getBadgeTipoLicencia('<x>'), /&lt;x&gt;/);

    env.setVal('#idCatalogo', '3');
    env.setVal('#tipoCatalogo', '10');
    env.setVal('#nombreCatalogo', '  Pulgón  ');
    env.setVal('#descripcionCatalogo', '  ');
    env.setVal('#estadoCatalogo', 'true');
    env.contexto.guardarCatalogo();
    const actualizar = env.state.ajax.at(-1);
    assert.equal(actualizar.url, '/Catalogo/Update/3');
    assert.equal(actualizar.type, 'PUT');
    assert.equal(actualizar.headers['X-CSRF-TOKEN'], TOKEN);
    assert.deepEqual(cuerpoJson(actualizar), {
      Id: 3,
      Tipo: 10,
      Nombre: 'Pulgón',
      Descripcion: null,
      Activo: true
    });
    actualizar.success({ success: true });
    assert.deepEqual(env.state.modalHides.includes('#modalCatalogo'), true);
    assert.equal(env.state.reloads, 1);

    env.setVal('#idCatalogo', '');
    env.contexto.guardarCatalogo();
    const crear = env.state.ajax.at(-1);
    assert.equal(crear.url, '/Catalogo/Create');
    assert.equal(crear.type, 'POST');
    assert.equal(cuerpoJson(crear).Id, 0);

    env.contexto.eliminarCatalogo(9);
    await esperarMicrotareas();
    const del = env.state.ajax.find((a) => a.url === '/Catalogo/Delete/9');
    assert.ok(del);
    assert.equal(del.type, 'DELETE');
    assert.equal(del.headers['X-CSRF-TOKEN'], TOKEN);
    del.success({ success: true });
    assert.equal(env.state.reloads, 2);

    const invalido = crearEntornoLicencias({ formValidez: { '#formCatalogo': false } });
    invalido.contexto.guardarCatalogo();
    assert.equal(invalido.state.ajax.length, 2, 'sin envío de catálogo');
    assert.equal(invalido.getNodo('#formCatalogo').clases.has('was-validated'), true);
  });

  it('cargarDatosLicencia y cargarDatosCatalogo llenan el formulario o muestran error', () => {
    const env = crearEntornoLicencias();
    env.contexto.cargarDatosLicencia(11);
    const get = env.ajaxDe('/Licencia/GetById/11')[0];
    assert.ok(get);
    get.success({
      success: true,
      object: {
        id: 11,
        razonSocial: 'Campo SA',
        nombreContacto: 'Ana',
        numeroContacto: '123',
        tipoLicencia: 1,
        idPlan: 2,
        esPrueba: true,
        activo: true,
        fechaFinPrueba: '2027-01-15T00:00:00'
      }
    });
    assert.equal(env.getNodo('#razonSocial').value, 'Campo SA');
    assert.equal(env.getNodo('#planLicencia').value, '2');
    assert.equal(env.getNodo('#esPrueba').checked, true);
    assert.equal(env.getNodo('#fechaFinPrueba').value, '2027-01-15');
    assert.equal(env.getNodo('#idLicencia').value, 11);
    assert.equal(env.getNodo('#fechaPruebaGroup').visible, true);

    get.success({ success: false, message: 'No existe' });
    assert.equal(env.state.swal.at(-1).text, 'No existe');

    env.contexto.cargarDatosCatalogo(5);
    const getCat = env.ajaxDe('/Catalogo/GetById/5')[0];
    assert.ok(getCat);
    getCat.success({
      success: true,
      data: { id: 5, tipo: 10, nombre: 'Plaga X', descripcion: 'Desc', activo: false }
    });
    assert.equal(env.getNodo('#tipoCatalogo').value, 10);
    assert.equal(env.getNodo('#nombreCatalogo').value, 'Plaga X');
    assert.equal(env.getNodo('#estadoCatalogo').value, 'false');
    assert.equal(env.getNodo('#idCatalogo').value, 5);
  });

  it('mostrarConfirmacion/Exito/Error/Info/Loading escapan títulos y usan SweetAlert', () => {
    const env = crearEntornoLicencias();
    env.contexto.mostrarConfirmacion('¿Borrar?', '<b>T</b>');
    assert.equal(env.state.swal.at(-1).title, '&lt;b&gt;T&lt;/b&gt;');
    env.contexto.mostrarExito('ok', '<i>t</i>');
    assert.equal(env.state.swal.at(-1).title, '&lt;i&gt;t&lt;/i&gt;');
    assert.equal(env.state.swal.at(-1).icon, 'success');
    env.contexto.mostrarError('err');
    assert.equal(env.state.swal.at(-1).icon, 'error');
    env.contexto.mostrarInfo('info');
    assert.equal(env.state.swal.at(-1).icon, 'info');
    env.contexto.mostrarLoading();
    assert.equal(env.state.swalShowLoading, 1);
  });

  it('cumple contrato CSP/seguridad y la vista Administrador mantiene Bootstrap 5 y scripts locales', () => {
    sinFetchNiInnerHtml(fuenteLicencias, 'administradorLicencias.js');
    assert.match(fuenteLicencias, /X-CSRF-TOKEN/);
    assert.match(fuenteLicencias, /\$\.ajax\s*\(/);
    assert.ok(fuenteLicencias.includes('/Licencia/CreateWithAdmin'));
    assert.ok(fuenteLicencias.includes('/Licencia/Update'));
    assert.ok(fuenteLicencias.includes('/Licencia/CreatePagoLicencia'));
    assert.ok(fuenteLicencias.includes('/Simulacion/SimularLicencia'));

    assert.match(vistaAdmin, /@Html\.AntiForgeryToken\(\)/);
    assert.match(vistaAdmin, /<script src="~\/js\/views\/administradorLicencias\.js" asp-append-version="true"><\/script>/);
    assert.match(vistaAdmin, /<script src="~\/js\/views\/administradorCategorias\.js" asp-append-version="true"><\/script>/);
    assert.match(vistaAdmin, /bootstrap\/5\.3\.9\/bootstrap\.min\.css/);
    assert.match(vistaAdmin, /data-bs-dismiss="modal"/);
    assert.match(vistaAdmin, /class="[^"]*form-label/);
    assert.match(vistaAdmin, /class="[^"]*btn-close/);
    assert.doesNotMatch(vistaAdmin, /data-dismiss=|data-toggle=|custom-select|form-group/);
    assert.doesNotMatch(vistaAdmin, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vistaAdmin, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vistaAdmin, /@Html\.Raw/);
    assert.doesNotMatch(
      vistaAdmin,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});
