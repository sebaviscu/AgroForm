'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA_LAYOUT = path.resolve(__dirname, '..', '..', 'AgroForm.Web', 'wwwroot', 'js', 'layout.js');
const fuenteLayout = fs.readFileSync(RUTA_LAYOUT, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function crearEntornoLogout(opciones = {}) {
  const state = {
    readyCallbacks: [],
    ajax: [],
    formHandlers: {},
    formSubmit: 0,
    adminHandlers: {},
    adminSubmit: 0,
    preventDefault: 0,
    postMessage: [],
    cachesBorrados: [],
    dbBorradas: [],
    mensajes: []
  };

  const localStorageDatos = new Map(Object.entries({
    'agroform-offline.bootstrap.v1': JSON.stringify({ idLicencia: 1 }),
    'agroform-offline.cola.v1': '[]',
    'agroform-offline.identidad.v1': JSON.stringify({ idLicencia: 1, idUsuario: 2, idCampania: 3 }),
    'otra.clave': 'se conserva',
    ...(opciones.localStorageInicial || {})
  }));
  const localStorage = {
    get length() {
      return localStorageDatos.size;
    },
    key(indice) {
      const claves = [...localStorageDatos.keys()];
      return indice >= 0 && indice < claves.length ? claves[indice] : null;
    },
    getItem(clave) {
      if (opciones.localStorageError) throw new Error('lectura bloqueada');
      return localStorageDatos.has(clave) ? localStorageDatos.get(clave) : null;
    },
    removeItem(clave) {
      if (opciones.localStorageError) throw new Error('escritura bloqueada');
      localStorageDatos.delete(clave);
    },
    _datos: localStorageDatos
  };

  const caches = {
    keys() {
      if (opciones.cachesError) return Promise.reject(new Error('cache falla'));
      return Promise.resolve((opciones.cachesNombres || ['agroform-offline-v2', 'otro-cache']).slice());
    },
    delete(nombre) {
      state.cachesBorrados.push(nombre);
      if (opciones.cachesDeleteError) return Promise.reject(new Error('delete falla'));
      return Promise.resolve(true);
    }
  };

  const indexedDB = {
    deleteDatabase(nombre) {
      state.dbBorradas.push(nombre);
      if (opciones.dbThrows) throw new Error('idb bloqueado');
      const solicitud = {};
      if (!opciones.dbSinEventos) {
        Promise.resolve().then(() => {
          if (opciones.dbResultado === 'error' && solicitud.onerror) {
            solicitud.onerror({});
          } else if (opciones.dbResultado === 'blocked' && solicitud.onblocked) {
            solicitud.onblocked({});
          } else if (solicitud.onsuccess) {
            solicitud.onsuccess({});
          }
        });
      }
      return solicitud;
    }
  };

  const postMessageControlador = {
    postMessage(mensaje) {
      state.postMessage.push(mensaje);
      if (opciones.postMessageError) throw new Error('sw no disponible');
    }
  };

  const ventana = {};
  if (!opciones.sinLocalStorage) ventana.localStorage = localStorage;
  if (!opciones.sinCaches) ventana.caches = caches;
  if (!opciones.sinIndexedDB) ventana.indexedDB = indexedDB;
  if (!opciones.sinNavigator) {
    ventana.navigator = opciones.sinServiceWorker
      ? {}
      : { serviceWorker: { controller: opciones.sinController ? null : postMessageControlador } };
  }

  const formulario = opciones.sinFormulario
    ? null
    : {
      addEventListener(evento, fn) {
        if (opciones.sinAddEventListenerFormulario) return;
        state.formHandlers[evento] = fn;
      },
      submit() {
        state.formSubmit += 1;
      }
    };

  const formularioAdmin = opciones.adminForm
    ? {
      addEventListener(evento, fn) {
        state.adminHandlers[evento] = fn;
      },
      submit() {
        state.adminSubmit += 1;
      }
    }
    : null;

  const documento = {
    getElementById(id) {
      return id === 'logoutForm' && !opciones.idFormularioAusente ? formulario : null;
    },
    querySelectorAll(selector) {
      if (selector !== 'form[action*="/Access/Logout"]') {
        return [];
      }
      const encontrados = [];
      if (opciones.duplicarEnQuery && formulario) {
        encontrados.push(formulario);
      }
      if (formularioAdmin) {
        encontrados.push(formularioAdmin);
      }
      if (opciones.formSinId && formulario) {
        encontrados.push(formulario);
      }
      return encontrados;
    }
  };

  function selectorGenerico() {
    return {
      on() { return this; },
      removeClass() { return this; },
      addClass() { return this; },
      text() { return this; },
      val() { return ''; },
      empty() { return this; },
      append() { return this; },
      show() { return this; },
      hide() { return this; },
      prop() { return this; },
      data() { return undefined; }
    };
  }

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) {
          state.readyCallbacks.push(fn);
          return this;
        },
        on() { return this; }
      };
    }
    if (typeof arg === 'string' && arg.startsWith('<option>')) {
      return {
        val() { return this; },
        text() { return this; },
        prop() { return this; }
      };
    }
    return selectorGenerico();
  }
  $.ajax = function (opciones) {
    state.ajax.push(opciones);
    return { fail() {}, always() {}, done() {} };
  };

  const contexto = vm.createContext({
    $,
    jQuery: $,
    document: documento,
    window: ventana,
    console,
    JSON,
    Promise,
    setTimeout(fn) {
      fn();
      return 0;
    },
    mostrarMensaje(mensaje, tipo) {
      state.mensajes.push({ mensaje, tipo });
    },
    mostrarConfirmacion() {
      return Promise.resolve({ isConfirmed: true });
    },
    toastr: { success() {}, error() {} },
    bootstrap: { Modal: { getInstance() { return { hide() {} }; } } }
  });

  vm.runInContext(fuenteLayout, contexto, { filename: RUTA_LAYOUT });
  state.readyCallbacks.forEach((fn) => fn());

  return { state, ventana, contexto, localStorage, formulario, formularioAdmin, documento };
}

describe('layout.js: limpieza de datos offline en logout', () => {
  it('intercepta submit de #logoutForm, borra localStorage/caches/IDB y luego envía el logout', async () => {
    const entorno = crearEntornoLogout();
    assert.equal(typeof entorno.state.formHandlers.submit, 'function');

    entorno.state.formHandlers.submit({
      preventDefault() {
        entorno.state.preventDefault += 1;
      }
    });

    assert.equal(entorno.state.preventDefault, 1);
    assert.equal(entorno.state.formSubmit, 0);
    assert.deepEqual(
      [...entorno.localStorage._datos.keys()].sort(),
      ['otra.clave']
    );
    await flush();
    assert.deepEqual(entorno.state.cachesBorrados, ['agroform-offline-v2']);
    assert.deepEqual(entorno.state.dbBorradas, ['agroform-offline']);
    assert.equal(entorno.state.postMessage.length, 1);
    assert.equal(entorno.state.postMessage[0].tipo, 'LIMPIAR_CACHE_OFFLINE');
    assert.equal(entorno.state.formSubmit, 1);
  });

  it('soporta errores de localStorage, caches, IndexedDB y postMessage sin bloquear el logout', async () => {
    for (const [opciones, resultado] of [
      [{ localStorageError: true }, 'success'],
      [{ cachesError: true }, 'success'],
      [{ cachesDeleteError: true }, 'success'],
      [{ dbResultado: 'error' }, 'error'],
      [{ dbResultado: 'blocked' }, 'blocked'],
      [{ dbSinEventos: true }, 'timeout'],
      [{ dbThrows: true }, 'success'],
      [{ postMessageError: true }, 'success']
    ]) {
      const entorno = crearEntornoLogout(opciones);
      entorno.state.formHandlers.submit({
        preventDefault() {
          entorno.state.preventDefault += 1;
        }
      });
      await flush();
      assert.equal(entorno.state.formSubmit, 1, JSON.stringify(opciones));
    }
  });

  it('intercepta también el logout de Administrador sin id (selector por action) y deduplica formularios', async () => {
    const entorno = crearEntornoLogout({ adminForm: true, sinFormulario: true });
    assert.equal(typeof entorno.state.adminHandlers.submit, 'function');
    entorno.state.adminHandlers.submit({
      preventDefault() {
        entorno.state.preventDefault += 1;
      }
    });
    assert.equal(entorno.state.preventDefault, 1);
    await flush();
    assert.deepEqual(entorno.state.cachesBorrados, ['agroform-offline-v2']);
    assert.equal(entorno.state.postMessage.length, 1);
    assert.equal(entorno.state.postMessage[0].tipo, 'LIMPIAR_CACHE_OFFLINE');
    assert.equal(entorno.state.adminSubmit, 1);

    const duplicado = crearEntornoLogout({ adminForm: true, duplicarEnQuery: true });
    assert.equal(typeof duplicado.state.formHandlers.submit, 'function');
    assert.equal(typeof duplicado.state.adminHandlers.submit, 'function');
    duplicado.state.formHandlers.submit({
      preventDefault() {
        duplicado.state.preventDefault += 1;
      }
    });
    await flush();
    assert.equal(duplicado.state.formSubmit, 1);
    assert.equal(duplicado.state.adminSubmit, 0);

    const sinId = crearEntornoLogout({ idFormularioAusente: true, formSinId: true });
    assert.equal(typeof sinId.state.formHandlers.submit, 'function');
    sinId.state.formHandlers.submit({
      preventDefault() {
        sinId.state.preventDefault += 1;
      }
    });
    await flush();
    assert.equal(sinId.state.formSubmit, 1);
  });

  it('tolera ausencia de formulario, addEventListener, storage, caches, IndexedDB, navigator y controller', async () => {
    const variantes = [
      { sinFormulario: true },
      { sinAddEventListenerFormulario: true },
      { sinLocalStorage: true },
      { sinCaches: true },
      { sinIndexedDB: true },
      { sinNavigator: true },
      { sinServiceWorker: true },
      { sinController: true }
    ];
    for (const variantesOpciones of variantes) {
      const entorno = crearEntornoLogout(variantesOpciones);
      if (typeof entorno.state.formHandlers.submit === 'function') {
        entorno.state.formHandlers.submit({
          preventDefault() {
            entorno.state.preventDefault += 1;
          }
        });
        await flush();
        assert.equal(entorno.state.formSubmit, 1, JSON.stringify(variantesOpciones));
      } else {
        assert.equal(Object.keys(entorno.state.formHandlers).length, 0);
      }
    }
  });

  it('limpiarDatosOfflineLogout se puede invocar directo y resuelve sin datos', async () => {
    const entorno = crearEntornoLogout({ sinCaches: true, sinIndexedDB: true, sinNavigator: true });
    const resultado = await entorno.contexto.limpiarDatosOfflineLogout();
    assert.ok(Array.isArray(resultado));
    assert.equal(entorno.localStorage._datos.has('agroform-offline.bootstrap.v1'), false);
  });
});
