'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA_CORE = path.resolve(
  __dirname,
  '..',
  '..',
  'AgroForm.Web',
  'wwwroot',
  'js',
  'notificaciones-core.js'
);
const RUTA_NOTIFICACIONES = path.resolve(
  __dirname,
  '..',
  '..',
  'AgroForm.Web',
  'wwwroot',
  'js',
  'notificaciones.js'
);
const RUTA_SITE = path.resolve(
  __dirname,
  '..',
  '..',
  'AgroForm.Web',
  'wwwroot',
  'js',
  'site.js'
);

const core = require(RUTA_CORE);
const fuenteNotificaciones = fs.readFileSync(RUTA_NOTIFICACIONES, 'utf8');
const fuenteSite = fs.readFileSync(RUTA_SITE, 'utf8');

function esperarMicrotareas() {
  return new Promise((resolve) => setImmediate(resolve));
}

function crearEntornoNotificaciones(opciones = {}) {
  const state = {
    readyCallbacks: [],
    ajaxCalls: [],
    errores: [],
    exitos: [],
    confirmaciones: [],
    confirmResultado:
      opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    intervalos: [],
    windowListeners: [],
    documentListeners: [],
    elements: {},
    modalVisible: false,
    bootstrap: opciones.bootstrap !== undefined ? opciones.bootstrap : true,
    onAjax: opciones.onAjax || (() => ({ ok: { success: true, listObject: [] } })),
    core: opciones.core !== undefined ? opciones.core : core,
    ajaxPrefilters: [],
    csrfToken: opciones.csrfToken || ''
  };

  function crearTexto(texto) {
    return { nodeType: 3, textContent: String(texto) };
  }

  function aplicarProps(nodo, props) {
    for (const [nombre, valor] of Object.entries(props)) {
      if (valor === undefined || valor === null) continue;
      if (nombre === 'text') {
        nodo.textContent = String(valor);
        continue;
      }
      if (nombre === 'checked' || nombre === 'disabled' || nombre === 'value') {
        nodo.properties[nombre] = valor;
        if (nombre === 'value') nodo.value = String(valor);
        continue;
      }
      nodo.setAttribute(nombre, valor);
    }
  }

  function crearNodo(tagName, props) {
    const attrs = {};
    const clases = new Set();
    const listeners = {};
    const nodo = {
      nodeType: 1,
      tagName: String(tagName).toUpperCase(),
      children: [],
      attributes: attrs,
      properties: {},
      value: '',
      textContent: '',
      innerHTML: '',
      _listeners: listeners,
      parentNode: null,
      classList: {
        add(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) {
            clases.add(item);
          }
          attrs.class = Array.from(clases).join(' ');
        },
        remove(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) {
            clases.delete(item);
          }
          if (clases.size > 0) {
            attrs.class = Array.from(clases).join(' ');
          } else {
            delete attrs.class;
          }
        },
        contains(clase) {
          return clases.has(clase);
        }
      },
      setAttribute(nombre, valor) {
        attrs[nombre] = valor === undefined || valor === null ? '' : String(valor);
        if (nombre === 'class') {
          clases.clear();
          String(valor || '')
            .split(/\s+/)
            .filter(Boolean)
            .forEach((item) => clases.add(item));
        }
      },
      getAttribute(nombre) {
        return Object.prototype.hasOwnProperty.call(attrs, nombre) ? attrs[nombre] : null;
      },
      addEventListener(tipo, handler) {
        (listeners[tipo] = listeners[tipo] || []).push(handler);
      }
    };

    if (props) aplicarProps(nodo, props);
    return nodo;
  }

  function adjuntarHijo(padre, hijo) {
    if (!hijo) return;
    if (hijo._isJQuery) {
      for (const nodo of hijo.nodes) adjuntarHijo(padre, nodo);
      return;
    }
    if (hijo.nodeType === 3 || hijo.nodeType === 1) {
      padre.children.push(hijo);
      hijo.parentNode = padre;
    }
  }

  function leerTexto(nodo) {
    if (!nodo) return '';
    if (nodo.nodeType === 3) return nodo.textContent || '';
    let texto = nodo.textContent || '';
    for (const hijo of nodo.children || []) texto += leerTexto(hijo);
    return texto;
  }

  function coincideSelector(nodo, selector) {
    if (!nodo || nodo.nodeType !== 1) return false;
    const limpio = selector.trim();
    if (limpio.startsWith('#')) {
      return nodo.getAttribute('id') === limpio.slice(1);
    }
    if (limpio.startsWith('.')) {
      return limpio
        .slice(1)
        .split('.')
        .every((clase) => nodo.classList.contains(clase));
    }
    return nodo.tagName === limpio.toUpperCase();
  }

  function buscarDescendientes(nodo, selector, salida) {
    for (const hijo of nodo.children || []) {
      if (hijo.nodeType !== 1) continue;
      if (coincideSelector(hijo, selector)) salida.push(hijo);
      buscarDescendientes(hijo, selector, salida);
    }
  }

  function resolverNodos(selector) {
    if (!selector) return [];
    if (selector._isJQuery) return selector.nodes.slice();
    if (selector.nodeType) return [selector];

    if (typeof selector !== 'string') return [];
    const partes = selector.trim().split(/\s+/);

    if (partes.length === 1 && partes[0].startsWith('#')) {
      const nodo = state.elements[partes[0].slice(1)];
      return nodo ? [nodo] : [];
    }

    if (partes.length === 2 && partes[0].startsWith('#')) {
      const raiz = state.elements[partes[0].slice(1)];
      if (!raiz) return [];
      const salida = [];
      buscarDescendientes(raiz, partes[1], salida);
      return salida;
    }

    return [];
  }

  function crearWrapper(nodos) {
    const wrapper = {
      _isJQuery: true,
      nodes: nodos,
      length: nodos.length,

      each(funcion) {
        for (let i = 0; i < nodos.length; i++) {
          const resultado = funcion.call(nodos[i], i, nodos[i]);
          if (resultado === false) break;
        }
        return wrapper;
      },

      empty() {
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) {
            nodo.children = [];
            nodo.textContent = '';
            nodo.innerHTML = '';
          }
        }
        return wrapper;
      },

      append(...argumentos) {
        for (const nodo of nodos) {
          if (nodo.nodeType !== 1) continue;
          for (const argumento of argumentos) {
            if (argumento && argumento._isJQuery) {
              for (const hijo of argumento.nodes) adjuntarHijo(nodo, hijo);
            } else if (argumento && argumento.nodeType) {
              adjuntarHijo(nodo, argumento);
            } else if (argumento !== undefined && argumento !== null) {
              adjuntarHijo(nodo, crearTexto(String(argumento)));
            }
          }
        }
        return wrapper;
      },

      text(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => leerTexto(nodo)).join('');
        }
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) {
            nodo.children = [];
            nodo.innerHTML = '';
          }
          nodo.textContent = String(valor);
        }
        return wrapper;
      },

      html(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => nodo.innerHTML || '').join('');
        }
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) {
            nodo.children = [];
            nodo.textContent = '';
          }
          nodo.innerHTML = String(valor);
        }
        return wrapper;
      },

      attr(nombre, valor) {
        if (arguments.length === 1) {
          return nodos.length > 0 ? nodos[0].getAttribute(nombre) : undefined;
        }
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) nodo.setAttribute(nombre, valor);
        }
        return wrapper;
      },

      prop(nombre, valor) {
        if (arguments.length === 1) {
          return nodos.length > 0 ? nodos[0].properties[nombre] : undefined;
        }
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) nodo.properties[nombre] = valor;
        }
        return wrapper;
      },

      val(valor) {
        if (arguments.length === 0) {
          return nodos.length > 0 ? nodos[0].value : undefined;
        }
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) {
            nodo.value = valor === undefined || valor === null ? '' : String(valor);
          }
        }
        return wrapper;
      },

      addClass(clase) {
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) nodo.classList.add(clase);
        }
        return wrapper;
      },

      removeClass(clase) {
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) nodo.classList.remove(clase);
        }
        return wrapper;
      },

      find(selector) {
        const encontrados = [];
        for (const nodo of nodos) {
          if (nodo.nodeType === 1) buscarDescendientes(nodo, selector, encontrados);
        }
        return crearWrapper(encontrados);
      },

      on(evento, selector, handler) {
        let selectorDelegado = null;
        let funcion = selector;
        if (typeof selector === 'string') {
          selectorDelegado = selector;
          funcion = handler;
        }
        for (const nodo of nodos) {
          if (!nodo._listeners) continue;
          (nodo._listeners[evento] = nodo._listeners[evento] || []).push({
            selector: selectorDelegado,
            handler: funcion
          });
        }
        return wrapper;
      }
    };

    return wrapper;
  }

  const document = {
    hidden: false,
    cookie: '',
    getElementById(id) {
      return state.elements[id] || null;
    },
    querySelector(selector) {
      if (
        selector === 'input[name="__RequestVerificationToken"]' &&
        state.csrfToken
      ) {
        return { value: state.csrfToken };
      }
      return null;
    },
    createTextNode(texto) {
      return crearTexto(texto);
    },
    addEventListener(tipo, handler) {
      state.documentListeners.push({ tipo, handler });
    }
  };

  function fakeJQuery(selector, props) {
    if (selector === document) {
      return {
        _isJQuery: true,
        length: 1,
        ready(funcion) {
          state.readyCallbacks.push(funcion);
          return this;
        },
        on(evento, handler) {
          state.documentListeners.push({ tipo: evento, handler });
          return this;
        }
      };
    }

    if (typeof selector === 'string' && selector.trim().startsWith('<')) {
      const match = /^<\s*([a-zA-Z0-9-]+)/.exec(selector.trim());
      const tag = match ? match[1] : 'div';
      return crearWrapper([crearNodo(tag, props)]);
    }

    return crearWrapper(resolverNodos(selector));
  }

  fakeJQuery.each = function (coleccion, funcion) {
    if (!coleccion) return;
    if (Array.isArray(coleccion)) {
      for (let i = 0; i < coleccion.length; i++) {
        if (funcion.call(coleccion[i], i, coleccion[i]) === false) break;
      }
      return;
    }
    for (const clave of Object.keys(coleccion)) {
      if (funcion.call(coleccion[clave], clave, coleccion[clave]) === false) break;
    }
  };

  fakeJQuery.ajaxPrefilter = function (funcion) {
    state.ajaxPrefilters.push(funcion);
  };

  fakeJQuery.ajax = function (opcionesOriginales) {
    const opciones = Object.assign({}, opcionesOriginales);
    if (opcionesOriginales.headers) {
      opciones.headers = Object.assign({}, opcionesOriginales.headers);
    }
    for (const prefiltro of state.ajaxPrefilters) {
      prefiltro(opciones, opcionesOriginales, {});
    }

    const registro = {
      url: opciones.url,
      type: opciones.type,
      contentType: opciones.contentType,
      dataType: opciones.dataType,
      data: opciones.data,
      headers: opciones.headers ? Object.assign({}, opciones.headers) : undefined,
      respondido: false,
      completo: false,
      responder: null
    };

    const aplicarResultado = (resultado) => {
      if (registro.respondido) return;
      registro.respondido = true;

      if (resultado && resultado.error !== undefined) {
        if (typeof opciones.error === 'function') opciones.error(resultado.error);
      } else {
        const ok = resultado && resultado.ok !== undefined ? resultado.ok : {};
        if (typeof opciones.success === 'function') opciones.success(ok);
      }

      if (!registro.completo) {
        registro.completo = true;
        if (typeof opciones.complete === 'function') {
          opciones.complete({}, resultado && resultado.error !== undefined ? 'error' : 'success');
        }
      }
    };

    registro.responder = aplicarResultado;
    state.ajaxCalls.push(registro);

    let resultado;
    try {
      resultado = state.onAjax(opciones, state) || { ok: {} };
    } catch (error) {
      resultado = { error: { responseJSON: { message: error.message } } };
    }

    if (resultado && resultado.pendiente === true) {
      return;
    }

    aplicarResultado(resultado);
  };

  function emitirEventoNodo(nodo, tipo) {
    if (!nodo || !nodo._listeners) return;
    const evento = {
      type: tipo,
      target: nodo,
      preventDefault() {},
      stopPropagation() {}
    };
    for (const handler of (nodo._listeners[tipo] || []).slice()) {
      handler.call(nodo, evento);
    }
  }

  const windowObj = {
    NotificacionesLluviaCore: state.core,
    setInterval(funcion, milisegundos) {
      state.intervalos.push({ funcion, milisegundos });
      return state.intervalos.length;
    },
    addEventListener(tipo, handler) {
      state.windowListeners.push({ tipo, handler });
    }
  };

  if (state.bootstrap) {
    windowObj.bootstrap = {
      Modal: {
        getOrCreateInstance(elemento) {
          if (!elemento._modalInstance) {
            elemento._modalInstance = {
              show() {
                state.modalVisible = true;
              },
              hide() {
                emitirEventoNodo(elemento, 'hide.bs.modal');
                state.modalVisible = false;
                emitirEventoNodo(elemento, 'hidden.bs.modal');
              }
            };
          }
          return elemento._modalInstance;
        }
      },
      Dropdown: {
        getInstance() {
          return null;
        }
      }
    };
  }

  const sandbox = {
    window: windowObj,
    document,
    jQuery: fakeJQuery,
    $: fakeJQuery,
    mostrarError(mensaje) {
      state.errores.push(mensaje);
    },
    mostrarExito(mensaje) {
      state.exitos.push(mensaje);
    },
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: state.confirmResultado });
    }
  };

  if (opciones.cargarSiteJs) {
    const cantidadCallbacks = state.readyCallbacks.length;
    const contextoSite = vm.createContext({
      window: windowObj,
      document,
      jQuery: fakeJQuery,
      $: fakeJQuery,
      console
    });
    vm.runInContext(fuenteSite, contextoSite, { filename: RUTA_SITE });
    // El ready de site.js no se ejecuta en el DOM simulado; solo interesa su
    // prefilter de $.ajax para el header X-CSRF-TOKEN.
    state.readyCallbacks.splice(cantidadCallbacks);
  }

  const contexto = vm.createContext(sandbox);
  vm.runInContext(fuenteNotificaciones, contexto, { filename: RUTA_NOTIFICACIONES });

  return {
    state,
    window: windowObj,
    document,
    api: windowObj.NotificacionesLluvia,
    registrarElemento(id, tagName = 'div', props = {}) {
      const nodo = crearNodo(tagName, props);
      nodo.setAttribute('id', id);
      state.elements[id] = nodo;
      return nodo;
    },
    textoDe(nodo) {
      return leerTexto(nodo);
    },
    ejecutarReady() {
      for (const callback of state.readyCallbacks.slice()) callback();
    },
    responderAjax(registro, resultado) {
      registro.responder(resultado);
    },
    dispararEventoModal(tipo) {
      emitirEventoNodo(state.elements.modalAvisoLluvia, tipo);
    },
    ocultarModalBootstrap() {
      const modal = state.elements.modalAvisoLluvia;
      if (!modal || !windowObj.bootstrap || !windowObj.bootstrap.Modal) return;
      windowObj.bootstrap.Modal.getOrCreateInstance(modal).hide();
    }
  };
}

test('notificaciones.js no usa fetch ni innerHTML con datos y sí jQuery $.ajax', () => {
  assert.doesNotMatch(fuenteNotificaciones, /\bfetch\s*\(/);
  assert.doesNotMatch(fuenteNotificaciones, /\binnerHTML\b/);
  assert.match(fuenteNotificaciones, /\$\.ajax\s*\(/);
  assert.match(fuenteNotificaciones, /mostrarConfirmacion\s*\(/);
  assert.match(fuenteNotificaciones, /window\.NotificacionesLluvia\s*=/);
});

test('carga en vm, expone window.NotificacionesLluvia y registra $(document).ready', () => {
  const entorno = crearEntornoNotificaciones();

  assert.deepEqual(Object.keys(entorno.api).sort(), [
    'abrirAviso',
    'cargarPendientes',
    'confirmarAviso',
    'esModalVisible',
    'inicializar',
    'marcarLeida',
    'obtenerAvisoActual',
    'obtenerAvisosPendientes'
  ]);
  for (const nombre of Object.keys(entorno.api)) {
    assert.equal(typeof entorno.api[nombre], 'function');
  }
  assert.equal(entorno.window.NotificacionesLluvia, entorno.api);
  assert.equal(entorno.state.readyCallbacks.length, 1);
  assert.equal(entorno.state.ajaxCalls.length, 0);
});

test('inicializar registra polling y listeners una sola vez y carga pendientes vacíos', () => {
  const entorno = crearEntornoNotificaciones();
  const boton = entorno.registrarElemento('btnNotificaciones', 'button');
  const badge = entorno.registrarElemento('notificacionesBadge', 'span');
  const lista = entorno.registrarElemento('listaNotificaciones', 'div');

  entorno.ejecutarReady();

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Notificacion/GetPendientes');
  assert.equal(entorno.state.ajaxCalls[0].type, 'GET');
  assert.equal(entorno.state.ajaxCalls[0].dataType, 'json');

  assert.equal(entorno.state.intervalos.length, 1);
  assert.equal(entorno.state.intervalos[0].milisegundos, 60000);
  assert.ok(entorno.state.windowListeners.some((item) => item.tipo === 'focus'));
  assert.ok(
    entorno.state.documentListeners.some((item) => item.tipo === 'visibilitychange')
  );

  assert.equal(badge.classList.contains('d-none'), true);
  assert.equal(badge.textContent, '');
  assert.equal(boton.getAttribute('title'), 'Avisos de lluvia');
  assert.equal(boton.getAttribute('aria-label'), 'Avisos de lluvia');
  assert.equal(lista.children.length, 1);
  assert.equal(entorno.textoDe(lista.children[0]), 'No tenés avisos pendientes.');
  assert.deepEqual(
    JSON.parse(JSON.stringify(entorno.api.obtenerAvisosPendientes())),
    []
  );

  assert.equal(lista._listeners.click.length, 2);

  entorno.api.inicializar();
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.intervalos.length, 1);
  assert.equal(entorno.state.windowListeners.length, 1);
  assert.equal(entorno.state.documentListeners.length, 1);
});

test('abrirAviso rechaza identificadores inválidos sin llamar al backend', () => {
  const entorno = crearEntornoNotificaciones();
  const invalidos = ['abc', '', 0, -1, 1.5, NaN, Infinity, null, undefined];

  for (const id of invalidos) {
    entorno.api.abrirAviso(id);
  }

  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(entorno.state.errores.length, invalidos.length);
  for (const mensaje of entorno.state.errores) {
    assert.equal(mensaje, 'El identificador del aviso es inválido.');
  }
  assert.equal(entorno.api.obtenerAvisoActual(), null);
});

test('marcarLeida ignora ids inválidos y confirmarAviso exige un aviso abierto', () => {
  const entorno = crearEntornoNotificaciones();
  const invalidos = ['abc', 0, -1, 1.5, NaN, null, undefined];

  for (const id of invalidos) {
    entorno.api.marcarLeida(id);
  }
  assert.equal(entorno.state.confirmaciones.length, 0);
  assert.equal(entorno.state.ajaxCalls.length, 0);

  entorno.api.confirmarAviso();
  assert.deepEqual(entorno.state.errores, ['No hay un aviso de lluvia abierto.']);
  assert.equal(entorno.state.ajaxCalls.length, 0);
});

test('abrirAviso renderiza el modal y las filas del aviso', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia detectada',
              items: [
                {
                  campoNombre: '',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: '2.34',
                  huboGranizo: false
                },
                {
                  campoNombre: 'Lote 2',
                  fecha: '2026-01-14T10:00:00Z',
                  idRegistroClima: '12',
                  milimetros: 5,
                  huboGranizo: true
                }
              ]
            }
          }
        };
      }
      return { ok: { success: true, listObject: [] } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  const label = entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  const mensaje = entorno.registrarElemento('avisoLluviaMensaje', 'div');
  const tbody = entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso('5');

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Notificacion/GetAvisoLluvia/5');
  assert.equal(entorno.state.ajaxCalls[0].type, 'GET');
  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.state.modalVisible, true);
  assert.equal(label.textContent, 'Lluvia registrada automáticamente — 15/01/2026');
  assert.equal(mensaje.textContent, 'Lluvia detectada');
  assert.equal(tbody.children.length, 2);

  const fila1 = tbody.children[0];
  assert.equal(fila1.children.length, 4);
  assert.equal(fila1.children[0].textContent, 'Campo sin nombre');
  assert.equal(fila1.children[1].textContent, '14/01/2026');
  const inputMm1 = fila1.children[2].children[0];
  assert.equal(inputMm1.value, '2.34');
  assert.equal(inputMm1.getAttribute('data-id-registro'), '11');
  const checkbox1 = fila1.children[3].children[0].children[0];
  assert.equal(checkbox1.properties.checked, false);

  const fila2 = tbody.children[1];
  assert.equal(fila2.children[0].textContent, 'Lote 2');
  assert.equal(fila2.children[1].textContent, '14/01/2026');
  const inputMm2 = fila2.children[2].children[0];
  assert.equal(inputMm2.value, '5');
  assert.equal(inputMm2.getAttribute('data-id-registro'), '12');
  const checkbox2 = fila2.children[3].children[0].children[0];
  assert.equal(checkbox2.properties.checked, true);

  assert.deepEqual(
    JSON.parse(JSON.stringify(entorno.api.obtenerAvisoActual())),
    {
      id: 5,
      idNotificacion: 77,
      fechaReferencia: '2026-01-15',
      mensaje: 'Lluvia detectada',
      items: [
        {
          campoNombre: '',
          fecha: '2026-01-14',
          idRegistroClima: 11,
          milimetros: '2.34',
          huboGranizo: false
        },
        {
          campoNombre: 'Lote 2',
          fecha: '2026-01-14T10:00:00Z',
          idRegistroClima: '12',
          milimetros: 5,
          huboGranizo: true
        }
      ]
    }
  );
});

test('abrirAviso informa errores lógicos y de red del backend', () => {
  let modo = 'logico';
  const entorno = crearEntornoNotificaciones({
    onAjax() {
      if (modo === 'logico') {
        return { ok: { success: false, message: 'Aviso ya confirmado' } };
      }
      if (modo === 'red') {
        return { error: { responseJSON: { message: 'Error de red' } } };
      }
      if (modo === 'logico-sin-mensaje') {
        return { ok: { success: false } };
      }
      return { error: {} };
    }
  });

  entorno.api.abrirAviso(7);
  modo = 'red';
  entorno.api.abrirAviso(8);
  modo = 'logico-sin-mensaje';
  entorno.api.abrirAviso(9);
  modo = 'red-sin-mensaje';
  entorno.api.abrirAviso(10);

  assert.deepEqual(entorno.state.errores, [
    'Aviso ya confirmado',
    'Error de red',
    'No se pudo cargar el aviso de lluvia.',
    'No se pudo cargar el aviso de lluvia.'
  ]);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.equal(entorno.api.esModalVisible(), false);
});

test('confirmarAviso valida, envía el payload normalizado y recarga pendientes', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo A',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: '2.34',
                  huboGranizo: false
                },
                {
                  campoNombre: 'Campo B',
                  fecha: '2026-01-14',
                  idRegistroClima: '12',
                  milimetros: 0.15,
                  huboGranizo: true
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/ConfirmarLluvia') {
        return { ok: { success: true, message: 'Lluvia confirmada' } };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');
  const boton = entorno.registrarElemento('btnConfirmarAvisoLluvia', 'button');
  boton.innerHTML = '<span>Confirmar</span>';

  entorno.api.abrirAviso(5);
  assert.equal(entorno.api.esModalVisible(), true);

  entorno.api.confirmarAviso();

  assert.equal(entorno.state.ajaxCalls.length, 3);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Notificacion/GetAvisoLluvia/5');
  assert.equal(entorno.state.ajaxCalls[1].url, '/Notificacion/ConfirmarLluvia');
  assert.equal(entorno.state.ajaxCalls[1].type, 'POST');
  assert.equal(entorno.state.ajaxCalls[1].contentType, 'application/json');
  assert.equal(entorno.state.ajaxCalls[2].url, '/Notificacion/GetPendientes');
  assert.equal(entorno.state.ajaxCalls[2].type, 'GET');

  const payload = JSON.parse(entorno.state.ajaxCalls[1].data);
  assert.deepEqual(payload, {
    idNotificacion: 77,
    items: [
      { idRegistroClima: 11, milimetros: 2.3, huboGranizo: false },
      { idRegistroClima: 12, milimetros: 0.2, huboGranizo: true }
    ]
  });
  assert.deepEqual(entorno.state.exitos, ['Lluvia confirmada']);
  assert.equal(entorno.state.errores.length, 0);
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.equal(boton.properties.disabled, false);
  assert.equal(boton.innerHTML, '<span>Confirmar</span>');
});

test('confirmarAviso muestra el primer error de validación y no envía el POST', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo A',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: '1,5',
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      return { ok: { success: true, listObject: [] } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  entorno.api.confirmarAviso();

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.deepEqual(entorno.state.errores, [
    'La lluvia de la fila 1 debe ser un número entre 0.1 y 999.9 mm.'
  ]);
  assert.equal(entorno.state.exitos.length, 0);
  assert.equal(entorno.api.esModalVisible(), true);
  assert.notEqual(entorno.api.obtenerAvisoActual(), null);
});

test('confirmarAviso informa si falta notificaciones-core.js', () => {
  const entorno = crearEntornoNotificaciones({
    core: null,
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo A',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      return { ok: { success: true, listObject: [] } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  entorno.api.confirmarAviso();

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.deepEqual(entorno.state.errores, ['No se pudo validar el aviso de lluvia.']);
});

test('cargarPendientes actualiza badge, lista y autoabre el primer aviso en la primera carga', () => {
  const pendientes = Array.from({ length: 10 }, (_, indice) => ({
    id: indice + 1,
    fechaReferencia: '2026-01-15',
    cantidadCampos: indice === 0 ? 1 : 2,
    mensaje: `Aviso ${indice + 1}`
  }));
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: pendientes } };
      }
      if (opciones.url === '/Notificacion/GetAvisoLluvia/1') {
        return {
          ok: {
            success: true,
            object: {
              id: 1,
              fechaReferencia: '2026-01-15',
              mensaje: 'Aviso 1',
              items: [
                {
                  campoNombre: 'Campo 1',
                  fecha: '2026-01-14',
                  idRegistroClima: 100,
                  milimetros: 4.5,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      return { ok: { success: false } };
    }
  });
  const boton = entorno.registrarElemento('btnNotificaciones', 'button');
  const badge = entorno.registrarElemento('notificacionesBadge', 'span');
  const lista = entorno.registrarElemento('listaNotificaciones', 'div');
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.ejecutarReady();

  assert.equal(entorno.state.ajaxCalls.length, 2);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Notificacion/GetPendientes');
  assert.equal(entorno.state.ajaxCalls[1].url, '/Notificacion/GetAvisoLluvia/1');

  assert.equal(badge.classList.contains('d-none'), false);
  assert.equal(badge.textContent, '9+');
  assert.equal(boton.getAttribute('title'), 'Avisos de lluvia (10 pendientes)');
  assert.equal(boton.getAttribute('aria-label'), 'Avisos de lluvia (10 pendientes)');

  assert.equal(lista.children.length, 10);
  const primerItem = lista.children[0];
  assert.equal(entorno.textoDe(primerItem.children[0].children[0]), '15/01/2026');
  assert.equal(entorno.textoDe(primerItem.children[0].children[1]), '1 campo');
  assert.equal(primerItem.children[1].textContent, 'Aviso 1');
  const botonRevisar = primerItem.children[2].children[0];
  const botonDescartar = primerItem.children[2].children[1];
  assert.equal(botonRevisar.getAttribute('data-id'), '1');
  assert.equal(botonDescartar.getAttribute('data-id'), '1');

  const segundoItem = lista.children[1];
  assert.equal(entorno.textoDe(segundoItem.children[0].children[1]), '2 campos');
  assert.equal(segundoItem.children[1].textContent, 'Aviso 2');

  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 1);
  assert.equal(
    JSON.parse(JSON.stringify(entorno.api.obtenerAvisosPendientes())).length,
    10
  );
});

test('marcarLeida pide confirmación, descarta el aviso y recarga pendientes', async () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/MarcarLeida/7') {
        return { ok: { success: true, message: 'Aviso descartado' } };
      }
      return { ok: { success: true, listObject: [] } };
    }
  });

  entorno.api.marcarLeida('7');
  await esperarMicrotareas();

  assert.equal(entorno.state.confirmaciones.length, 1);
  assert.deepEqual(entorno.state.confirmaciones[0], {
    mensaje: '¿Descartar este aviso sin confirmar los datos de lluvia?',
    titulo: 'Descartar aviso'
  });
  assert.equal(entorno.state.ajaxCalls.length, 2);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Notificacion/MarcarLeida/7');
  assert.equal(entorno.state.ajaxCalls[0].type, 'POST');
  assert.equal(entorno.state.ajaxCalls[1].url, '/Notificacion/GetPendientes');
  assert.deepEqual(entorno.state.exitos, ['Aviso descartado']);
});

test('marcarLeida no descarta si el usuario cancela la confirmación', async () => {
  const entorno = crearEntornoNotificaciones({ confirmResultado: false });

  entorno.api.marcarLeida(8);
  await esperarMicrotareas();

  assert.equal(entorno.state.confirmaciones.length, 1);
  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(entorno.state.exitos.length, 0);
});

test('marcarLeida informa errores lógicos y de red al descartar', async () => {
  let respuesta = { ok: { success: false, message: 'No se pudo descartar' } };
  const entorno = crearEntornoNotificaciones({
    onAjax() {
      return respuesta;
    }
  });

  entorno.api.marcarLeida(9);
  await esperarMicrotareas();

  respuesta = { error: { responseJSON: { message: 'Red caída' } } };
  entorno.api.marcarLeida(10);
  await esperarMicrotareas();

  respuesta = { error: {} };
  entorno.api.marcarLeida(11);
  await esperarMicrotareas();

  assert.equal(entorno.state.ajaxCalls.length, 3);
  assert.deepEqual(entorno.state.errores, [
    'No se pudo descartar',
    'Red caída',
    'No se pudo descartar el aviso.'
  ]);
  assert.equal(entorno.state.exitos.length, 0);
});

test('polling de 60s y visibilitychange respetan document.hidden; focus refresca', () => {
  const entorno = crearEntornoNotificaciones();

  entorno.ejecutarReady();
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.intervalos.length, 1);
  assert.equal(entorno.state.intervalos[0].milisegundos, 60000);

  const refrescarPorVisibilidad = entorno.state.documentListeners.find(
    (item) => item.tipo === 'visibilitychange'
  ).handler;
  const refrescarPorFoco = entorno.state.windowListeners.find(
    (item) => item.tipo === 'focus'
  ).handler;

  entorno.document.hidden = false;
  entorno.state.intervalos[0].funcion();
  assert.equal(entorno.state.ajaxCalls.length, 2);

  entorno.document.hidden = true;
  entorno.state.intervalos[0].funcion();
  refrescarPorVisibilidad();
  assert.equal(entorno.state.ajaxCalls.length, 2);

  entorno.document.hidden = false;
  refrescarPorVisibilidad();
  assert.equal(entorno.state.ajaxCalls.length, 3);

  refrescarPorFoco();
  assert.equal(entorno.state.ajaxCalls.length, 4);

  entorno.document.hidden = true;
  refrescarPorFoco();
  assert.equal(
    entorno.state.ajaxCalls.length,
    5,
    'focus refresca aunque document.hidden sea true (comportamiento actual)'
  );

  for (const llamada of entorno.state.ajaxCalls) {
    assert.equal(llamada.url, '/Notificacion/GetPendientes');
    assert.equal(llamada.type, 'GET');
  }
  assert.equal(entorno.state.errores.length, 0);
});

test('cargarPendientes no se solapa y reprograma una única recarga al completar', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { pendiente: true };
      }
      return { ok: { success: true } };
    }
  });

  entorno.ejecutarReady();
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].respondido, false);

  entorno.document.hidden = false;
  entorno.state.intervalos[0].funcion();
  entorno.state.documentListeners.find(
    (item) => item.tipo === 'visibilitychange'
  ).handler();
  entorno.api.cargarPendientes();

  assert.equal(
    entorno.state.ajaxCalls.length,
    1,
    'mientras hay una carga en curso no se lanza otra'
  );

  entorno.responderAjax(entorno.state.ajaxCalls[0], {
    ok: { success: true, listObject: [] }
  });

  assert.equal(
    entorno.state.ajaxCalls.length,
    2,
    'al completar se reprograma una sola recarga'
  );
  assert.equal(entorno.state.ajaxCalls[1].url, '/Notificacion/GetPendientes');
  assert.equal(entorno.state.ajaxCalls[1].respondido, false);

  entorno.responderAjax(entorno.state.ajaxCalls[1], {
    ok: { success: true, listObject: [] }
  });

  assert.equal(entorno.state.ajaxCalls.length, 2);
  assert.equal(entorno.state.errores.length, 0);
});

test('error de GetPendientes no muestra error, libera la carga y permite reintentar', () => {
  let intento = 0;
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetPendientes') {
        intento += 1;
        if (intento === 1) {
          return { error: { status: 500 } };
        }
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: true } };
    }
  });

  entorno.ejecutarReady();
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.deepEqual(entorno.state.errores, []);
  assert.equal(entorno.state.ajaxCalls[0].completo, true);

  entorno.api.cargarPendientes();
  assert.equal(entorno.state.ajaxCalls.length, 2);
  assert.deepEqual(entorno.state.errores, []);
  assert.equal(entorno.state.ajaxCalls[1].completo, true);
});

test('cargarPendientes cierra el modal si el aviso abierto dejó de estar pendiente', () => {
  let pendientes = [
    { id: 1, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Aviso 1' },
    { id: 2, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Aviso 2' }
  ];
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: pendientes } };
      }
      if (opciones.url === '/Notificacion/GetAvisoLluvia/1') {
        return {
          ok: {
            success: true,
            object: {
              id: 1,
              idNotificacion: 11,
              fechaReferencia: '2026-01-15',
              mensaje: 'Aviso 1',
              items: [
                {
                  campoNombre: 'Campo 1',
                  fecha: '2026-01-14',
                  idRegistroClima: 100,
                  milimetros: 1.5,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.ejecutarReady();
  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 1);

  pendientes = [
    { id: 2, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Aviso 2' }
  ];
  entorno.api.cargarPendientes();

  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.deepEqual(
    entorno.state.ajaxCalls.map((llamada) => llamada.url),
    [
      '/Notificacion/GetPendientes',
      '/Notificacion/GetAvisoLluvia/1',
      '/Notificacion/GetPendientes'
    ]
  );
  assert.equal(entorno.state.errores.length, 0);
});

test('GetAvisoLluvia con items vacíos oculta el aviso actual y recarga pendientes', () => {
  let llamadasAviso = 0;
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        llamadasAviso += 1;
        if (llamadasAviso === 1) {
          return {
            ok: {
              success: true,
              object: {
                id: 5,
                idNotificacion: 77,
                fechaReferencia: '2026-01-15',
                mensaje: 'Lluvia',
                items: [
                  {
                    campoNombre: 'Campo 1',
                    fecha: '2026-01-14',
                    idRegistroClima: 11,
                    milimetros: 2,
                    huboGranizo: false
                  }
                ]
              }
            }
          };
        }
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: []
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);

  entorno.api.abrirAviso(5);
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.deepEqual(
    entorno.state.ajaxCalls.map((llamada) => llamada.url),
    [
      '/Notificacion/GetAvisoLluvia/5',
      '/Notificacion/GetAvisoLluvia/5',
      '/Notificacion/GetPendientes'
    ]
  );
  assert.equal(entorno.state.errores.length, 0);
});

test('items vacíos de otro aviso no cierra el modal actual si sigue pendiente', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 55,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo 1',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetAvisoLluvia/6') {
        return {
          ok: {
            success: true,
            object: {
              id: 6,
              idNotificacion: 66,
              fechaReferencia: '2026-01-15',
              mensaje: 'Sin items',
              items: []
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return {
          ok: {
            success: true,
            listObject: [
              { id: 5, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Lluvia' }
            ]
          }
        };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  entorno.api.abrirAviso(6);

  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.deepEqual(
    entorno.state.ajaxCalls.map((llamada) => llamada.url),
    [
      '/Notificacion/GetAvisoLluvia/5',
      '/Notificacion/GetAvisoLluvia/6',
      '/Notificacion/GetPendientes'
    ]
  );
  assert.equal(entorno.state.errores.length, 0);
});

test('autoabre un aviso nuevo si no hay modal abierto y no lo pisa si ya hay uno visible', () => {
  let pendientes = [];
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: pendientes } };
      }
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 55,
              fechaReferencia: '2026-01-15',
              mensaje: 'Aviso 5',
              items: [
                {
                  campoNombre: 'Campo 5',
                  fecha: '2026-01-14',
                  idRegistroClima: 105,
                  milimetros: 3,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      return { ok: { success: true, object: null } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.ejecutarReady();
  assert.equal(entorno.api.esModalVisible(), false);

  pendientes = [
    { id: 5, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Aviso 5' },
    { id: 6, fechaReferencia: '2026-01-15', cantidadCampos: 1, mensaje: 'Aviso 6' }
  ];
  entorno.api.cargarPendientes();

  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.equal(
    entorno.state.ajaxCalls.filter(
      (llamada) => llamada.url === '/Notificacion/GetAvisoLluvia/5'
    ).length,
    1
  );
  assert.equal(
    entorno.state.ajaxCalls.filter(
      (llamada) => llamada.url === '/Notificacion/GetAvisoLluvia/6'
    ).length,
    0
  );

  pendientes = pendientes.concat({
    id: 7,
    fechaReferencia: '2026-01-15',
    cantidadCampos: 1,
    mensaje: 'Aviso 7'
  });
  entorno.api.cargarPendientes();

  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.equal(
    entorno.state.ajaxCalls.filter(
      (llamada) => llamada.url === '/Notificacion/GetAvisoLluvia/7'
    ).length,
    0
  );
  assert.deepEqual(
    entorno.state.ajaxCalls.map((llamada) => llamada.url),
    [
      '/Notificacion/GetPendientes',
      '/Notificacion/GetPendientes',
      '/Notificacion/GetAvisoLluvia/5',
      '/Notificacion/GetPendientes'
    ]
  );
  assert.equal(entorno.state.errores.length, 0);
});

test('hidden.bs.modal limpia avisoActual y restaura el botón; hide.bs.modal solo cambia el estado', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/1') {
        return {
          ok: {
            success: true,
            object: {
              id: 1,
              idNotificacion: 11,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo 1',
                  fecha: '2026-01-14',
                  idRegistroClima: 1,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  const modal = entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');
  const boton = entorno.registrarElemento('btnConfirmarAvisoLluvia', 'button');
  boton.innerHTML = '<span>Confirmar</span>';

  entorno.ejecutarReady();
  entorno.api.abrirAviso(1);
  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 1);

  boton.properties.disabled = true;
  boton.innerHTML = '<span class="spinner">Guardando...</span>';
  entorno.dispararEventoModal('hide.bs.modal');
  assert.equal(entorno.api.esModalVisible(), false);
  assert.notEqual(entorno.api.obtenerAvisoActual(), null);
  assert.equal(boton.properties.disabled, true);

  entorno.dispararEventoModal('hidden.bs.modal');
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.equal(boton.properties.disabled, false);
  assert.equal(boton.innerHTML, '<span>Confirmar</span>');
  assert.equal(modal._listeners['hide.bs.modal'].length, 1);
  assert.equal(modal._listeners['hidden.bs.modal'].length, 1);
});

test('Recordar más tarde oculta el modal sin confirmar ni marcar leído', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/2') {
        return {
          ok: {
            success: true,
            object: {
              id: 2,
              idNotificacion: 22,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo 2',
                  fecha: '2026-01-14',
                  idRegistroClima: 2,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: true } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');
  const boton = entorno.registrarElemento('btnConfirmarAvisoLluvia', 'button');
  boton.innerHTML = '<span>Confirmar</span>';

  entorno.ejecutarReady();
  entorno.api.abrirAviso(2);
  assert.equal(entorno.api.esModalVisible(), true);
  const llamadasAntes = entorno.state.ajaxCalls.length;

  entorno.ocultarModalBootstrap();

  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.equal(entorno.state.confirmaciones.length, 0);
  assert.equal(entorno.state.ajaxCalls.length, llamadasAntes);
  assert.equal(
    entorno.state.ajaxCalls.some(
      (llamada) =>
        llamada.url === '/Notificacion/ConfirmarLluvia' ||
        llamada.url.startsWith('/Notificacion/MarcarLeida/')
    ),
    false
  );
  assert.equal(boton.properties.disabled, false);
});

test('error del POST de confirmación restaura el botón, mantiene el modal y permite reintentar', () => {
  let modo = 'red-con-mensaje';
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo A',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: '2.34',
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/ConfirmarLluvia') {
        if (modo === 'red-con-mensaje') {
          return { error: { responseJSON: { message: 'Fallo al guardar' } } };
        }
        if (modo === 'red-sin-mensaje') {
          return { error: {} };
        }
        if (modo === 'logico-con-mensaje') {
          return { ok: { success: false, message: 'El servidor rechazó el aviso' } };
        }
        return { ok: { success: false } };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');
  const boton = entorno.registrarElemento('btnConfirmarAvisoLluvia', 'button');
  boton.innerHTML = '<span>Confirmar</span>';

  entorno.api.abrirAviso(5);

  const casos = [
    ['red-con-mensaje', 'Fallo al guardar'],
    ['red-sin-mensaje', 'No se pudo confirmar el aviso de lluvia.'],
    ['logico-con-mensaje', 'El servidor rechazó el aviso'],
    ['logico-sin-mensaje', 'No se pudo confirmar el aviso de lluvia.']
  ];

  for (let indice = 0; indice < casos.length; indice++) {
    modo = casos[indice][0];
    entorno.api.confirmarAviso();

    assert.equal(entorno.state.ajaxCalls.length, 2 + indice);
    assert.equal(entorno.state.errores[indice], casos[indice][1]);
    assert.equal(entorno.api.esModalVisible(), true);
    assert.equal(entorno.api.obtenerAvisoActual().id, 5);
    assert.equal(boton.properties.disabled, false);
    assert.equal(boton.innerHTML, '<span>Confirmar</span>');
  }

  assert.equal(entorno.state.exitos.length, 0);
  assert.equal(entorno.state.ajaxCalls[1].url, '/Notificacion/ConfirmarLluvia');
  assert.equal(
    entorno.state.ajaxCalls.some(
      (llamada) => llamada.url === '/Notificacion/GetPendientes'
    ),
    false
  );
});

test('confirmarAviso no duplica el POST en curso y el polling no cierra el modal mientras confirma', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo A',
                  fecha: '2026-01-14',
                  idRegistroClima: 11,
                  milimetros: '2.34',
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/ConfirmarLluvia') {
        return { pendiente: true };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');
  const boton = entorno.registrarElemento('btnConfirmarAvisoLluvia', 'button');
  boton.innerHTML = '<span>Confirmar</span>';

  entorno.ejecutarReady();
  entorno.api.abrirAviso(5);
  entorno.api.confirmarAviso();

  assert.equal(entorno.state.ajaxCalls.length, 3);
  const post = entorno.state.ajaxCalls[2];
  assert.equal(post.url, '/Notificacion/ConfirmarLluvia');
  assert.equal(post.respondido, false);
  assert.equal(boton.properties.disabled, true);
  assert.match(boton.innerHTML, /Guardando/);

  entorno.api.confirmarAviso();
  assert.equal(entorno.state.ajaxCalls.length, 3);
  assert.equal(
    entorno.state.ajaxCalls.filter(
      (llamada) => llamada.url === '/Notificacion/ConfirmarLluvia'
    ).length,
    1
  );

  entorno.api.cargarPendientes();
  assert.equal(entorno.state.ajaxCalls.length, 4);
  assert.equal(entorno.state.ajaxCalls[3].url, '/Notificacion/GetPendientes');
  assert.equal(
    entorno.api.esModalVisible(),
    true,
    'el polling no debe cerrar el modal mientras hay una confirmación en curso'
  );
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.equal(boton.properties.disabled, true);

  entorno.dispararEventoModal('hidden.bs.modal');
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(
    entorno.api.obtenerAvisoActual().id,
    5,
    'hidden.bs.modal no limpia el estado mientras confirma'
  );
  assert.equal(boton.properties.disabled, true);

  entorno.responderAjax(post, {
    ok: { success: true, message: 'Lluvia confirmada' }
  });

  assert.equal(entorno.state.ajaxCalls.length, 5);
  assert.equal(entorno.state.ajaxCalls[4].url, '/Notificacion/GetPendientes');
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.equal(boton.properties.disabled, false);
  assert.equal(boton.innerHTML, '<span>Confirmar</span>');
  assert.deepEqual(entorno.state.exitos, ['Lluvia confirmada']);
  assert.equal(entorno.state.errores.length, 0);
});

test('error de GetAvisoLluvia al abrir otro aviso conserva el modal actual', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return {
          ok: {
            success: true,
            object: {
              id: 5,
              idNotificacion: 55,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo 5',
                  fecha: '2026-01-14',
                  idRegistroClima: 5,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/GetAvisoLluvia/6') {
        return { error: { responseJSON: { message: 'Aviso 6 no disponible' } } };
      }
      return { ok: { success: true, listObject: [] } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  assert.equal(entorno.api.esModalVisible(), true);

  entorno.api.abrirAviso(6);

  assert.deepEqual(entorno.state.errores, ['Aviso 6 no disponible']);
  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.equal(entorno.state.ajaxCalls.length, 2);
});

test('abrirAviso ignora una segunda apertura mientras hay una carga en curso', () => {
  const entorno = crearEntornoNotificaciones({
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
        return { pendiente: true };
      }
      return { ok: { success: true } };
    }
  });
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(5);
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].respondido, false);

  entorno.api.abrirAviso(6);
  assert.equal(
    entorno.state.ajaxCalls.length,
    1,
    'no debe abrir otro aviso mientras el primero sigue cargando'
  );

  entorno.responderAjax(entorno.state.ajaxCalls[0], {
    ok: {
      success: true,
      object: {
        id: 5,
        idNotificacion: 55,
        fechaReferencia: '2026-01-15',
        mensaje: 'Lluvia',
        items: [
          {
            campoNombre: 'Campo 5',
            fecha: '2026-01-14',
            idRegistroClima: 5,
            milimetros: 2,
            huboGranizo: false
          }
        ]
      }
    }
  });

  assert.equal(entorno.api.esModalVisible(), true);
  assert.equal(entorno.api.obtenerAvisoActual().id, 5);
  assert.equal(entorno.state.errores.length, 0);
});

test('descartar llama MarcarLeida con el CSRF de site.js y recarga pendientes', async () => {
  const entorno = crearEntornoNotificaciones({
    cargarSiteJs: true,
    csrfToken: 'token-csrf-prueba',
    onAjax(opciones) {
      if (opciones.url === '/Notificacion/GetAvisoLluvia/7') {
        return {
          ok: {
            success: true,
            object: {
              id: 7,
              idNotificacion: 77,
              fechaReferencia: '2026-01-15',
              mensaje: 'Lluvia',
              items: [
                {
                  campoNombre: 'Campo 7',
                  fecha: '2026-01-14',
                  idRegistroClima: 70,
                  milimetros: 2,
                  huboGranizo: false
                }
              ]
            }
          }
        };
      }
      if (opciones.url === '/Notificacion/MarcarLeida/7') {
        return { ok: { success: true, message: 'Aviso descartado' } };
      }
      if (opciones.url === '/Notificacion/GetPendientes') {
        return { ok: { success: true, listObject: [] } };
      }
      return { ok: { success: false } };
    }
  });
  assert.equal(entorno.state.readyCallbacks.length, 1);
  entorno.registrarElemento('modalAvisoLluvia', 'div');
  entorno.registrarElemento('modalAvisoLluviaLabel', 'h5');
  entorno.registrarElemento('avisoLluviaMensaje', 'div');
  entorno.registrarElemento('tblAvisoLluviaBody', 'tbody');

  entorno.api.abrirAviso(7);
  assert.equal(entorno.api.esModalVisible(), true);

  entorno.api.marcarLeida('7');
  await esperarMicrotareas();

  const post = entorno.state.ajaxCalls.find(
    (llamada) => llamada.url === '/Notificacion/MarcarLeida/7'
  );
  assert.ok(post, 'debe enviar el POST a MarcarLeida');
  assert.equal(post.type, 'POST');
  assert.equal(post.dataType, 'json');
  assert.equal(post.headers['X-CSRF-TOKEN'], 'token-csrf-prueba');
  assert.equal(entorno.state.confirmaciones.length, 1);
  assert.equal(
    entorno.state.ajaxCalls.some(
      (llamada) => llamada.url === '/Notificacion/ConfirmarLluvia'
    ),
    false
  );
  assert.equal(entorno.api.esModalVisible(), false);
  assert.equal(entorno.api.obtenerAvisoActual(), null);
  assert.deepEqual(entorno.state.exitos, ['Aviso descartado']);
  assert.deepEqual(
    entorno.state.ajaxCalls.map((llamada) => llamada.url),
    [
      '/Notificacion/GetAvisoLluvia/7',
      '/Notificacion/MarcarLeida/7',
      '/Notificacion/GetPendientes'
    ]
  );
});
