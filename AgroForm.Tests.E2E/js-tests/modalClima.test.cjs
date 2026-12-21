'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_ACTIVIDAD_RAPIDA = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'actividadRapida.js');
const RUTA_REGISTRO_CLIMA = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'registroClima.js');
const RUTA_REPORTE_CAMPOS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'reporteCampos.js');

const fuenteActividadRapida = fs.readFileSync(RUTA_ACTIVIDAD_RAPIDA, 'utf8');
const fuenteRegistroClima = fs.readFileSync(RUTA_REGISTRO_CLIMA, 'utf8');
const fuenteReporteCampos = fs.readFileSync(RUTA_REPORTE_CAMPOS, 'utf8');

function crearEntornoActividadRapida(opciones = {}) {
  const state = {
    readyCallbacks: [],
    ajaxCalls: [],
    mensajes: [],
    modalShowCalls: [],
    modalHideCalls: [],
    modalLegacyCalls: [],
    timeouts: [],
    reloads: 0,
    formResetCalls: 0,
    bootstrapDisponible: opciones.bootstrap !== false,
    csrfToken: 'token-csrf',
    onAjax: opciones.onAjax || (() => ({ ok: { success: true, listObject: [] } }))
  };
  const elements = {};

  function crearNodo(id, tagName = 'div') {
    const attrs = {};
    const clases = new Set();
    const listeners = {};
    const properties = {};
    const optionNodes = [];

    const nodo = {
      id,
      tagName: tagName.toUpperCase(),
      value: '',
      innerHTML: '',
      textContent: '',
      children: [],
      options: optionNodes,
      properties,
      attributes: attrs,
      _listeners: listeners,
      parentNode: null,
      classList: {
        add(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.add(item);
          attrs.class = Array.from(clases).join(' ');
        },
        remove(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.delete(item);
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
      },
      removeEventListener(tipo, handler) {
        listeners[tipo] = (listeners[tipo] || []).filter((item) => item !== handler);
      },
      reset() {
        state.formResetCalls += 1;
        for (const campoId of [
          'campoClima',
          'tipoClima',
          'milimetros',
          'fechaClima',
          'observacionesClima',
          'registroClimaId'
        ]) {
          if (elements[campoId]) elements[campoId].value = '';
        }
      }
    };

    return nodo;
  }

  function registrarElemento(id, tagName = 'div', props = {}) {
    const nodo = crearNodo(id, tagName);
    if (props.class) nodo.setAttribute('class', props.class);
    if (props.value !== undefined && props.value !== null) nodo.value = String(props.value);
    elements[id] = nodo;
    return nodo;
  }

  function crearWrapper(nodos) {
    const wrapper = {
      _isJQuery: true,
      nodes: nodos,
      length: nodos.length,

      on(evento, selector, handler) {
        const funcion = typeof selector === 'string' ? handler : selector;
        for (const nodo of nodos) {
          if (!nodo._listeners) continue;
          (nodo._listeners[evento] = nodo._listeners[evento] || []).push(funcion);
        }
        return wrapper;
      },

      off(evento) {
        for (const nodo of nodos) {
          if (nodo._listeners) delete nodo._listeners[evento];
        }
        return wrapper;
      },

      val(valor) {
        if (arguments.length === 0) {
          return nodos.length > 0 ? nodos[0].value : undefined;
        }
        for (const nodo of nodos) {
          nodo.value = valor === undefined || valor === null ? '' : String(valor);
        }
        return wrapper;
      },

      html(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => nodo.innerHTML).join('');
        }
        for (const nodo of nodos) {
          nodo.innerHTML = valor === undefined || valor === null ? '' : String(valor);
        }
        return wrapper;
      },

      text(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => nodo.textContent).join('');
        }
        for (const nodo of nodos) {
          nodo.textContent = valor === undefined || valor === null ? '' : String(valor);
        }
        return wrapper;
      },

      addClass(clase) {
        for (const nodo of nodos) {
          if (nodo.classList) nodo.classList.add(clase);
        }
        return wrapper;
      },

      removeClass(clase) {
        for (const nodo of nodos) {
          if (nodo.classList) nodo.classList.remove(clase);
        }
        return wrapper;
      },

      attr(nombre, valor) {
        if (arguments.length === 1) {
          return nodos.length > 0 ? nodos[0].getAttribute(nombre) : undefined;
        }
        for (const nodo of nodos) nodo.setAttribute(nombre, valor);
        return wrapper;
      },

      removeAttr(nombre) {
        for (const nodo of nodos) {
          if (nodo.attributes) delete nodo.attributes[nombre];
        }
        return wrapper;
      },

      prop(nombre, valor) {
        if (arguments.length === 1) {
          return nodos.length > 0 ? nodos[0].properties[nombre] : undefined;
        }
        for (const nodo of nodos) nodo.properties[nombre] = valor;
        return wrapper;
      },

      empty() {
        for (const nodo of nodos) {
          nodo.children.length = 0;
          nodo.options.length = 0;
          nodo.innerHTML = '';
        }
        return wrapper;
      },

      append(...argumentos) {
        for (const nodo of nodos) {
          for (const argumento of argumentos) {
            if (argumento && argumento._isJQuery) {
              for (const hijo of argumento.nodes) {
                if (nodo.tagName === 'SELECT' && hijo._isOption) {
                  nodo.options.push({ value: hijo.value, text: hijo.textContent });
                } else {
                  nodo.children.push(hijo);
                }
              }
            } else if (nodo.tagName === 'SELECT') {
              nodo.options.push({
                value: argumento && argumento.value !== undefined ? String(argumento.value) : null,
                text: argumento && argumento.text !== undefined ? String(argumento.text) : String(argumento)
              });
            } else if (argumento !== undefined && argumento !== null) {
              nodo.children.push(argumento);
            }
          }
        }
        return wrapper;
      },

      find(selector) {
        const encontrados = [];
        for (const nodo of nodos) {
          if (nodo.id === 'formClima' && /button\[type=["']?submit["']?\]/.test(selector)) {
            if (elements.btnGuardarClima) encontrados.push(elements.btnGuardarClima);
          }
        }
        return crearWrapper(encontrados);
      },

      modal(...args) {
        state.modalLegacyCalls.push({
          id: nodos.length > 0 ? nodos[0].id : null,
          args
        });
        throw new TypeError("$(...).modal is not a function");
      }
    };

    nodos.forEach((nodo, indice) => {
      wrapper[indice] = nodo;
    });

    return wrapper;
  }

  const document = {
    getElementById(id) {
      return elements[id] || null;
    },
    querySelector(selector) {
      if (selector === 'input[name="__RequestVerificationToken"]') {
        return { value: state.csrfToken };
      }
      return null;
    },
    addEventListener() {}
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
        on() {
          return this;
        }
      };
    }

    if (typeof selector === 'string' && selector.trim().startsWith('<')) {
      const limpio = selector.trim();
      const match = /^<\s*([a-zA-Z0-9-]+)/.exec(limpio);
      const tag = match ? match[1] : 'div';
      const nodo = crearNodo(null, tag);
      nodo._isOption = tag.toLowerCase() === 'option';
      if (props) {
        if (props.value !== undefined && props.value !== null) nodo.value = String(props.value);
        if (props.text !== undefined && props.text !== null) nodo.textContent = String(props.text);
        for (const [nombre, valor] of Object.entries(props)) {
          if (nombre === 'value' || nombre === 'text') continue;
          if (valor !== undefined && valor !== null) nodo.setAttribute(nombre, valor);
        }
      }
      return crearWrapper([nodo]);
    }

    if (typeof selector === 'string') {
      const limpio = selector.trim();
      if (limpio === 'input[name="__RequestVerificationToken"]') {
        const token = crearNodo(null, 'input');
        token.value = state.csrfToken;
        return crearWrapper([token]);
      }
      if (limpio.startsWith('#')) {
        const id = limpio.slice(1).split(/\s+/)[0];
        const nodo = elements[id];
        return crearWrapper(nodo ? [nodo] : []);
      }
    }

    if (selector && selector._isJQuery) return selector;
    return crearWrapper([]);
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

  fakeJQuery.ajax = function (opciones) {
    const registro = {
      url: opciones.url,
      type: opciones.type,
      contentType: opciones.contentType,
      data: opciones.data,
      headers: opciones.headers ? Object.assign({}, opciones.headers) : undefined
    };
    state.ajaxCalls.push(registro);

    let resultado;
    try {
      resultado = state.onAjax(opciones, state) || { ok: {} };
    } catch (error) {
      resultado = { error: { responseJSON: { message: error.message } } };
    }

    if (resultado && resultado.pendiente === true) return;

    if (resultado && resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else {
      const ok = resultado && resultado.ok !== undefined ? resultado.ok : {};
      if (typeof opciones.success === 'function') opciones.success(ok);
    }

    if (typeof opciones.complete === 'function') {
      opciones.complete({}, resultado && resultado.error !== undefined ? 'error' : 'success');
    }
  };

  const bootstrapObj = state.bootstrapDisponible
    ? {
        Modal: {
          getOrCreateInstance(elemento) {
            if (!elemento) {
              throw new Error('Se requiere un elemento para crear el modal');
            }
            if (!elemento._modalInstance) {
              elemento._modalInstance = {
                show() {
                  state.modalShowCalls.push(elemento.id);
                  elemento.classList.add('show');
                  for (const handler of (elemento._listeners['shown.bs.modal'] || []).slice()) {
                    handler.call(elemento, { type: 'shown.bs.modal', target: elemento });
                  }
                },
                hide() {
                  state.modalHideCalls.push(elemento.id);
                  for (const handler of (elemento._listeners['hide.bs.modal'] || []).slice()) {
                    handler.call(elemento, { type: 'hide.bs.modal', target: elemento });
                  }
                  elemento.classList.remove('show');
                  for (const handler of (elemento._listeners['hidden.bs.modal'] || []).slice()) {
                    handler.call(elemento, { type: 'hidden.bs.modal', target: elemento });
                  }
                }
              };
            }
            return elemento._modalInstance;
          }
        }
      }
    : undefined;

  const windowObj = {
    location: {
      search: '',
      reload() {
        state.reloads += 1;
      }
    }
  };
  if (state.bootstrapDisponible) windowObj.bootstrap = bootstrapObj;

  const sandbox = {
    window: windowObj,
    document,
    jQuery: fakeJQuery,
    $: fakeJQuery,
    URLSearchParams,
    console,
    setTimeout(funcion, milisegundos) {
      state.timeouts.push({ funcion, milisegundos });
      return state.timeouts.length;
    },
    clearTimeout() {},
    mostrarMensaje(mensaje, tipo) {
      state.mensajes.push({ mensaje, tipo });
    },
    mostrarExito(mensaje) {
      state.mensajes.push({ mensaje, tipo: 'success' });
    },
    mostrarError(mensaje) {
      state.mensajes.push({ mensaje, tipo: 'error' });
    }
  };
  if (state.bootstrapDisponible) sandbox.bootstrap = bootstrapObj;

  registrarElemento('btnClima', 'button');
  registrarElemento('modalClima', 'div', { class: 'modal fade' });
  registrarElemento('modalClimaLabel', 'h5');
  registrarElemento('formClima', 'form');
  registrarElemento('registroClimaId', 'input');
  registrarElemento('fechaClima', 'input');
  registrarElemento('campoClima', 'select');
  registrarElemento('tipoClima', 'select', { value: '0' });
  registrarElemento('milimetros', 'input');
  registrarElemento('observacionesClima', 'textarea');
  registrarElemento('btnGuardarClima', 'button');

  const contexto = vm.createContext(sandbox);
  if (opciones.cargarRegistroClima) {
    vm.runInContext(fuenteRegistroClima, contexto, { filename: RUTA_REGISTRO_CLIMA });
  }
  vm.runInContext(fuenteActividadRapida, contexto, {
    filename: RUTA_ACTIVIDAD_RAPIDA
  });

  return {
    state,
    window: windowObj,
    document,
    contexto,
    elemento(id) {
      return elements[id];
    },
    fijarValor(id, valor) {
      assert.ok(elements[id], `falta elemento ${id}`);
      elements[id].value = valor === undefined || valor === null ? '' : String(valor);
    },
    disparar(id, evento) {
      const nodo = elements[id];
      assert.ok(nodo, `falta elemento ${id}`);
      const evt = {
        type: evento,
        target: nodo,
        defaultPrevented: false,
        preventDefault() {
          this.defaultPrevented = true;
        },
        stopPropagation() {}
      };
      for (const handler of (nodo._listeners[evento] || []).slice()) {
        handler.call(nodo, evt);
      }
      return evt;
    },
    ejecutarTimeouts() {
      const pendientes = state.timeouts.splice(0);
      for (const timeout of pendientes) timeout.funcion();
    }
  };
}

function abrirModalClima(entorno) {
  entorno.window.bootstrap.Modal.getOrCreateInstance(entorno.elemento('modalClima')).show();
}

test('actividadRapida.js usa Bootstrap 5 en todos los modales y no la API legacy de jQuery', () => {
  assert.doesNotMatch(fuenteActividadRapida, /\.modal\s*\(/);
  assert.match(fuenteActividadRapida, /bootstrap\.Modal\.getOrCreateInstance\s*\(/);
  assert.match(fuenteActividadRapida, /mostrarModalBootstrap\('modalClima'\)/);
  assert.match(fuenteActividadRapida, /ocultarModalBootstrap\('modalClima'\)/);
});

test('registroClima.js abre el modal compartido con Bootstrap 5 sin API legacy', () => {
  assert.doesNotMatch(fuenteRegistroClima, /\.modal\s*\(/);
  assert.match(fuenteRegistroClima, /bootstrap\.Modal\.getOrCreateInstance\s*\(/);
  assert.match(fuenteRegistroClima, /modal\.show\s*\(\s*\)/);
});

test('registroClima.js conserva su cargador y abre la edición de #modalClima con Bootstrap 5', () => {
  const entorno = crearEntornoActividadRapida({
    cargarRegistroClima: true,
    onAjax(opciones) {
      if (opciones.url === '/Campo/GetAll') {
        return {
          ok: {
            success: true,
            listObject: [
              { id: 1, nombre: 'Campo Norte' },
              { id: 7, nombre: 'Campo Sur' }
            ]
          }
        };
      }
      return { ok: { success: true } };
    }
  });

  let callbackEjecutado = false;
  entorno.contexto.cargarCamposParaClima(function () {
    callbackEjecutado = true;
  });
  assert.equal(
    callbackEjecutado,
    true,
    'actividadRapida.js no debe pisar cargarCamposParaClima() de registroClima.js'
  );

  entorno.contexto.abrirModalParaEdicion({
    id: 12,
    idCampo: 7,
    tipoClima: 0,
    milimetros: 10,
    fecha: '2026-12-20T00:00:00',
    observaciones: 'Prueba',
    origen: 0
  });

  assert.deepEqual(entorno.state.modalShowCalls, ['modalClima']);
  assert.equal(entorno.state.modalLegacyCalls.length, 0);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);
  assert.equal(entorno.elemento('registroClimaId').value, '12');
  assert.equal(entorno.elemento('campoClima').value, '7');
  assert.equal(entorno.elemento('fechaClima').value, '2026-12-20');
  assert.equal(entorno.elemento('observacionesClima').value, 'Prueba');
  assert.equal(entorno.elemento('tipoClima').value, '0');
  assert.equal(entorno.elemento('milimetros').value, '10');
  assert.equal(entorno.elemento('btnGuardarClima').innerHTML.includes('Actualizar'), true);
});

test('cargar actividadRapida.js registra los handlers de clima sin ejecutar ready', () => {
  const entorno = crearEntornoActividadRapida();

  assert.equal(entorno.state.readyCallbacks.length, 1);
  assert.equal(entorno.elemento('btnClima')._listeners.click.length, 1);
  assert.equal(entorno.elemento('formClima')._listeners.submit.length, 1);
  assert.equal(entorno.elemento('modalClima')._listeners['hidden.bs.modal'].length, 1);
});

test('click en #btnClima abre #modalClima con Bootstrap 5 y carga los campos', () => {
  const entorno = crearEntornoActividadRapida({
    onAjax(opciones) {
      if (opciones.url === '/Campo/GetAll') {
        return {
          ok: {
            success: true,
            listObject: [
              { id: 1, nombre: 'Campo Norte' },
              { id: 2, nombre: 'Campo Sur' }
            ]
          }
        };
      }
      return { ok: { success: true } };
    }
  });

  entorno.disparar('btnClima', 'click');

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].url, '/Campo/GetAll');
  assert.equal(entorno.state.ajaxCalls[0].type, 'GET');
  assert.deepEqual(entorno.state.modalShowCalls, ['modalClima']);
  assert.equal(entorno.state.modalLegacyCalls.length, 0);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);
  assert.equal(
    entorno.elemento('modalClimaLabel').innerHTML,
    '<i class="ph ph-cloud-rain me-2"></i>Crear Registro de Clima'
  );
  assert.equal(
    entorno.elemento('btnGuardarClima').innerHTML,
    '<i class="ph ph-check-circle me-1"></i>Guardar'
  );

  const opciones = entorno.elemento('campoClima').options;
  assert.ok(
    opciones.some((opcion) => opcion.value === '1' && opcion.text === 'Campo Norte'),
    'debe agregar el campo Norte al select'
  );
  assert.ok(
    opciones.some((opcion) => opcion.value === '2' && opcion.text === 'Campo Sur'),
    'debe agregar el campo Sur al select'
  );
});

test('guardar clima exitoso cierra #modalClima con Bootstrap 5, resetea el form y recarga', () => {
  const entorno = crearEntornoActividadRapida({
    onAjax(opciones) {
      if (opciones.url === '/Campo/GetAll') {
        return { ok: { success: true, listObject: [{ id: 3, nombre: 'Campo Test' }] } };
      }
      if (opciones.url === '/RegistroClima/Create') {
        return { ok: { success: true, message: 'Registro de Clima creado correctamente' } };
      }
      return { ok: { success: false, message: 'Endpoint inesperado' } };
    }
  });

  entorno.disparar('btnClima', 'click');
  assert.deepEqual(entorno.state.modalShowCalls, ['modalClima']);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);

  entorno.fijarValor('registroClimaId', '');
  entorno.fijarValor('campoClima', '3');
  entorno.fijarValor('tipoClima', '0');
  entorno.fijarValor('milimetros', '12.5');
  entorno.fijarValor('fechaClima', '2026-12-21');
  entorno.fijarValor('observacionesClima', 'Lluvia fuerte');

  const evento = entorno.disparar('formClima', 'submit');

  assert.equal(evento.defaultPrevented, true);
  assert.equal(entorno.state.ajaxCalls.length, 2);
  const llamada = entorno.state.ajaxCalls[1];
  assert.equal(llamada.url, '/RegistroClima/Create');
  assert.equal(llamada.type, 'POST');
  assert.equal(llamada.contentType, 'application/json');
  assert.deepEqual(llamada.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
  assert.deepEqual(JSON.parse(llamada.data), {
    IdCampo: 3,
    TipoClima: 0,
    Milimetros: 12.5,
    Fecha: '2026-12-21',
    Observaciones: 'Lluvia fuerte',
    id: 0
  });

  assert.deepEqual(entorno.state.modalHideCalls, ['modalClima']);
  assert.equal(entorno.state.modalLegacyCalls.length, 0);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), false);
  assert.equal(entorno.state.formResetCalls, 1);
  assert.equal(entorno.elemento('campoClima').classList.contains('is-invalid'), false);
  assert.deepEqual(entorno.state.mensajes, [
    { mensaje: 'Registro de Clima creado correctamente', tipo: 'success' }
  ]);
  assert.equal(entorno.state.timeouts.length, 1);
  assert.equal(entorno.state.timeouts[0].milisegundos, 500);
  assert.equal(entorno.state.reloads, 0);

  entorno.ejecutarTimeouts();
  assert.equal(entorno.state.reloads, 1);

  assert.equal(entorno.elemento('btnGuardarClima').properties.disabled, false);
  assert.equal(
    entorno.elemento('btnGuardarClima').innerHTML,
    '<i class="ph ph-check-circle me-1"></i>Guardar'
  );
});

test('guardar desde la edición abierta por registroClima.js usa PUT y cierra el modal', () => {
  const entorno = crearEntornoActividadRapida({
    onAjax(opciones) {
      if (opciones.url === '/RegistroClima/Update') {
        return { ok: { success: true, message: 'Registro de Clima actualizado correctamente' } };
      }
      return { ok: { success: false, message: 'Endpoint inesperado' } };
    }
  });

  abrirModalClima(entorno);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);

  entorno.fijarValor('registroClimaId', '9');
  entorno.fijarValor('campoClima', '2');
  entorno.fijarValor('tipoClima', '1');
  entorno.fijarValor('milimetros', '');
  entorno.fijarValor('fechaClima', '2026-10-15');
  entorno.fijarValor('observacionesClima', 'Granizo');

  entorno.disparar('formClima', 'submit');

  assert.equal(entorno.state.ajaxCalls.length, 1);
  const llamada = entorno.state.ajaxCalls[0];
  assert.equal(llamada.url, '/RegistroClima/Update');
  assert.equal(llamada.type, 'PUT');
  assert.deepEqual(JSON.parse(llamada.data), {
    IdCampo: 2,
    TipoClima: 1,
    Milimetros: 0,
    Fecha: '2026-10-15',
    Observaciones: 'Granizo',
    id: 9
  });

  assert.deepEqual(entorno.state.modalHideCalls, ['modalClima']);
  assert.equal(entorno.state.modalLegacyCalls.length, 0);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), false);
  assert.deepEqual(entorno.state.mensajes, [
    { mensaje: 'Registro de Clima actualizado correctamente', tipo: 'success' }
  ]);

  entorno.ejecutarTimeouts();
  assert.equal(entorno.state.reloads, 1);
});

test('validación de #formClima no cierra el modal ni llama al backend', () => {
  const entorno = crearEntornoActividadRapida();
  abrirModalClima(entorno);

  entorno.fijarValor('campoClima', '');
  let evento = entorno.disparar('formClima', 'submit');

  assert.equal(evento.defaultPrevented, true);
  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(entorno.state.modalHideCalls.length, 0);
  assert.equal(entorno.elemento('campoClima').classList.contains('is-invalid'), true);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);

  entorno.fijarValor('campoClima', '1');
  entorno.fijarValor('tipoClima', '0');
  entorno.fijarValor('milimetros', '');

  evento = entorno.disparar('formClima', 'submit');

  assert.equal(evento.defaultPrevented, true);
  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(entorno.elemento('campoClima').classList.contains('is-invalid'), false);
  assert.equal(entorno.elemento('milimetros').classList.contains('is-invalid'), true);
  assert.equal(entorno.state.modalHideCalls.length, 0);
});

test('error del backend al guardar clima mantiene el modal abierto y restaura el botón', () => {
  const entorno = crearEntornoActividadRapida({
    onAjax(opciones) {
      if (opciones.url === '/RegistroClima/Create') {
        return { ok: { success: false, message: 'No se pudo guardar el clima' } };
      }
      return { ok: { success: false } };
    }
  });

  abrirModalClima(entorno);
  entorno.fijarValor('campoClima', '1');
  entorno.fijarValor('tipoClima', '0');
  entorno.fijarValor('milimetros', '3');
  entorno.fijarValor('fechaClima', '2026-12-21');

  entorno.disparar('formClima', 'submit');

  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.modalHideCalls.length, 0);
  assert.equal(entorno.elemento('modalClima').classList.contains('show'), true);
  assert.deepEqual(entorno.state.mensajes, [
    { mensaje: 'No se pudo guardar el clima', tipo: 'error' }
  ]);
  assert.equal(entorno.state.timeouts.length, 0);
  assert.equal(entorno.state.reloads, 0);
  assert.equal(entorno.elemento('btnGuardarClima').properties.disabled, false);
});

test('sin bootstrap disponible los handlers de clima no lanzan TypeError ni usan la API legacy', () => {
  const entorno = crearEntornoActividadRapida({
    bootstrap: false,
    onAjax(opciones) {
      if (opciones.url === '/Campo/GetAll') {
        return { ok: { success: true, listObject: [] } };
      }
      if (opciones.url === '/RegistroClima/Create') {
        return { ok: { success: true } };
      }
      return { ok: { success: false } };
    }
  });

  assert.doesNotThrow(() => entorno.disparar('btnClima', 'click'));
  assert.equal(entorno.state.modalLegacyCalls.length, 0);

  entorno.fijarValor('campoClima', '1');
  entorno.fijarValor('tipoClima', '0');
  entorno.fijarValor('milimetros', '3');

  assert.doesNotThrow(() => entorno.disparar('formClima', 'submit'));
  assert.equal(entorno.state.modalLegacyCalls.length, 0);
});

function crearEntornoReporteCampos() {
  const state = {
    readyCallbacks: [],
    htmlClima: '',
    htmlWrites: []
  };

  function crearWrapper(selector) {
    return {
      _isJQuery: true,
      length: 1,
      ready(funcion) {
        state.readyCallbacks.push(funcion);
        return this;
      },
      on() {
        return this;
      },
      html(valor) {
        if (arguments.length === 0) return state.htmlClima;
        state.htmlClima = String(valor);
        state.htmlWrites.push({ selector, valor: state.htmlClima });
        return this;
      }
    };
  }

  function fakeJQuery(selector) {
    return crearWrapper(selector);
  }
  fakeJQuery.each = function (coleccion, funcion) {
    if (!coleccion) return;
    if (Array.isArray(coleccion)) {
      for (let i = 0; i < coleccion.length; i++) {
        if (funcion.call(coleccion[i], i, coleccion[i]) === false) break;
      }
    }
  };
  fakeJQuery.ajax = function () {};

  const documento = {
    getElementById() {
      return null;
    }
  };

  const contexto = vm.createContext({
    window: { location: { search: '' } },
    document: documento,
    $: fakeJQuery,
    jQuery: fakeJQuery,
    URLSearchParams,
    console,
    setTimeout,
    clearTimeout
  });

  vm.runInContext(fuenteReporteCampos, contexto, { filename: RUTA_REPORTE_CAMPOS });

  return { state, contexto };
}

test('reporteCampos.js muestra la atribución de Open-Meteo con link seguro y CC BY 4.0', () => {
  const entorno = crearEntornoReporteCampos();

  assert.equal(entorno.state.readyCallbacks.length, 1);
  assert.doesNotThrow(() =>
    entorno.contexto.renderizarClima({ cantidadHeladas: 0, registros: [] })
  );

  const html = entorno.state.htmlClima;
  assert.match(html, /Datos meteorológicos:/);

  const enlace = /<a\s+href="https:\/\/open-meteo\.com\/"[^>]*>Open-Meteo<\/a>/.exec(html);
  assert.ok(enlace, 'debe incluir un enlace a https://open-meteo.com/');
  assert.match(enlace[0], /\btarget="_blank"/);
  assert.match(enlace[0], /\brel="noopener noreferrer"/);
  assert.match(html, /CC BY 4\.0/);
});
