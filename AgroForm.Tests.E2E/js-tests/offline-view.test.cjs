'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline.js');

const core = require(RUTA_CORE);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const CLAVE_IDENTIDAD_OFFLINE = 'agroform-offline.identidad.v1';
const NOMBRE_COOKIE_IDENTIDAD = 'rindecampo_offline_identity';

function cookieOffline(identidad) {
  const id = core.identidadDe(identidad);
  return `${NOMBRE_COOKIE_IDENTIDAD}=${id.idLicencia}.${id.idUsuario}.${id.idCampania}`;
}

function bootstrapBase(overrides = {}) {
  return {
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    campania: { id: 3, nombre: '2026/27', estado: 'EnCurso' },
    lotes: [
      { id: 10, nombre: 'Lote 1', campoNombre: 'Campo A', idCicloActivo: 44, idCultivoActivo: 7 },
      { id: 11, nombre: 'Lote 2', campoNombre: 'Campo A', idCicloActivo: null, idCultivoActivo: null }
    ],
    cultivos: [
      { id: 7, nombre: 'Soja' },
      { id: 8, nombre: 'Maíz' }
    ],
    operaciones: {
      siembra: {
        idTipoActividad: 2,
        metodosSiembra: [
          { id: 1, nombre: 'Directa' },
          { id: 2, nombre: 'Convencional' }
        ]
      },
      pulverizacion: {
        idTipoActividad: 3,
        productos: [
          { id: 20, nombre: 'Glifosato' },
          { id: 21, nombre: 'Atrazina' }
        ]
      },
      fertilizacion: {
        idTipoActividad: 4,
        nutrientes: [
          { id: 30, nombre: 'Nitrógeno' },
          { id: 31, nombre: 'Fósforo' }
        ],
        tiposFertilizante: [
          { id: 40, nombre: 'Urea' },
          { id: 41, nombre: 'Fosfato' }
        ],
        metodosAplicacion: [
          { id: 50, nombre: 'Voleo' },
          { id: 51, nombre: 'Incorporado' }
        ]
      },
      cosecha: { idTipoActividad: 7 },
      gasto: {
        tiposGasto: [
          { id: 0, nombre: 'Sueldo' },
          { id: 1, nombre: 'Combustible' },
          { id: 4, nombre: 'Otros' }
        ]
      }
    },
    unidades: {
      superficie: { id: 6, nombre: 'Hectárea', sigla: 'Ha' },
      densidad: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      volumen: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisPulverizacion: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisFertilizacion: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      cantidad: { id: 2, nombre: 'Kilogramo', sigla: 'Kg' },
      rendimiento: { id: 7, nombre: 'Tonelada por Hectárea', sigla: 'Tn/Ha' },
      superficieCosechada: { id: 6, nombre: 'Hectárea', sigla: 'Ha' }
    },
    fechaServidor: '2026-12-22',
    esDolarDefault: false,
    ...overrides
  };
}

function itemBase(overrides = {}) {
  return {
    claveIdempotencia: 'clave-1',
    tipo: 'siembra',
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    fecha: '2026-12-22',
    payload: {
      claveIdempotencia: 'clave-1',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 2,
      observacion: '',
      datosEspecificos: { costo: 0, esDolar: false, idCultivo: 7 }
    },
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    estado: 'pendiente',
    error: '',
    ...overrides
  };
}

function itemGasto(overrides = {}) {
  return itemBase({
    claveIdempotencia: 'clave-g',
    tipo: 'gasto',
    etiqueta: 'Gasto · Combustible · 2026-12-22',
    payload: {
      claveIdempotencia: 'clave-g',
      tipoGasto: 1,
      observacion: '',
      fecha: '2026-12-22',
      costo: 50,
      esDolar: false
    },
    ...overrides
  });
}

function crearEstado(selector, tag) {
  return {
    _esEstado: true,
    selector,
    tag: tag || null,
    valor: '',
    texto: '',
    clases: new Set(),
    attrs: {},
    props: {},
    handlers: [],
    hijos: []
  };
}

function crearWrapper(estado) {
  const wrapper = {
    _estado: estado,
    val(valor) {
      if (arguments.length === 0) return estado.valor;
      estado.valor = valor;
      return wrapper;
    },
    text(valor) {
      if (arguments.length === 0) return estado.texto;
      estado.texto = String(valor);
      return wrapper;
    },
    empty() {
      estado.hijos = [];
      estado.texto = '';
      return wrapper;
    },
    append(hijo) {
      estado.hijos.push(hijo && hijo._estado ? hijo._estado : hijo);
      return wrapper;
    },
    attr(nombre, valor) {
      if (arguments.length === 1) return estado.attrs[nombre];
      estado.attrs[nombre] = valor;
      return wrapper;
    },
    removeAttr(nombre) {
      delete estado.attrs[nombre];
      return wrapper;
    },
    addClass(clases) {
      for (const c of String(clases).split(/\s+/).filter(Boolean)) estado.clases.add(c);
      return wrapper;
    },
    removeClass(clases) {
      for (const c of String(clases).split(/\s+/).filter(Boolean)) estado.clases.delete(c);
      return wrapper;
    },
    prop(nombre, valor) {
      if (arguments.length === 1) return estado.props[nombre];
      estado.props[nombre] = valor;
      return wrapper;
    },
    is(selector) {
      if (selector === ':checked') return !!estado.props.checked;
      return false;
    },
    on(evento, delegado, fn) {
      if (arguments.length === 2) {
        estado.handlers.push({ evento, delegado: null, fn: delegado });
      } else {
        estado.handlers.push({ evento, delegado, fn });
      }
      return wrapper;
    },
    each(fn) {
      fn.call(estado);
      return wrapper;
    }
  };
  return wrapper;
}

function crearWrapperColeccion(estados) {
  const wrapper = {
    each(fn) {
      for (const estado of estados) fn.call(estado);
      return wrapper;
    },
    val(valor) {
      if (arguments.length === 0) return estados.length ? estados[0].valor : '';
      for (const estado of estados) estado.valor = valor;
      return wrapper;
    },
    addClass(clases) {
      for (const estado of estados) crearWrapper(estado).addClass(clases);
      return wrapper;
    },
    removeClass(clases) {
      for (const estado of estados) crearWrapper(estado).removeClass(clases);
      return wrapper;
    }
  };
  return wrapper;
}

function crearLocalStorage(opciones = {}) {
  const datos = new Map(Object.entries(opciones.inicial || {}));
  return {
    _datos: datos,
    _lanzarLectura: !!opciones.lanzarLectura,
    _lanzarEscritura: !!opciones.lanzarEscritura,
    _fallarEnEscritura: opciones.fallarEnEscritura || 0,
    _escrituras: 0,
    get length() {
      return datos.size;
    },
    key(indice) {
      const claves = [...datos.keys()];
      return indice >= 0 && indice < claves.length ? claves[indice] : null;
    },
    getItem(clave) {
      if (this._lanzarLectura) throw new Error('lectura bloqueada');
      const valor = datos.get(clave);
      return valor === undefined ? null : valor;
    },
    _cuentaEscritura() {
      this._escrituras += 1;
      if (this._lanzarEscritura || (this._fallarEnEscritura && this._escrituras === this._fallarEnEscritura)) {
        throw new Error('cuota');
      }
    },
    setItem(clave, valor) {
      this._cuentaEscritura();
      datos.set(clave, String(valor));
    },
    removeItem(clave) {
      this._cuentaEscritura();
      datos.delete(clave);
    }
  };
}

function crearCaches(opciones = {}) {
  const nombres = opciones.nombres || [];
  const borrados = [];
  return {
    _borrados: borrados,
    keys() {
      if (opciones.error) return Promise.reject(new Error('cache caida'));
      return Promise.resolve(nombres.slice());
    },
    delete(nombre) {
      borrados.push(nombre);
      return Promise.resolve(true);
    }
  };
}

function crearCachesSinKeys() {
  return {};
}

function crearIndexedDBFake(opciones = {}) {
  const stores = opciones.stores || new Map();
  const clonar = (valor) => (opciones.sinClonar ? valor : JSON.parse(JSON.stringify(valor)));
  const state = {
    openCalls: 0,
    createdStores: [],
    stores,
    failOpen: !!opciones.failOpen,
    failRead: !!opciones.failRead,
    failWrite: !!opciones.failWrite,
    abortWrite: !!opciones.abortWrite,
    usarError: !!opciones.usarError,
    turnoTransaccion: Promise.resolve()
  };
  const errorDe = (mensaje) => (state.usarError ? new Error(mensaje) : undefined);
  const db = {
    objectStoreNames: {
      contains(nombre) {
        return stores.has(nombre);
      }
    },
    createObjectStore(nombre) {
      state.createdStores.push(nombre);
      stores.set(nombre, new Map());
      return {};
    },
    transaction(nombre) {
      const store = stores.get(nombre) || new Map();
      let liberarTurno = null;
      const finTurno = new Promise((resolve) => {
        liberarTurno = resolve;
      });
      const turno = state.turnoTransaccion;
      state.turnoTransaccion = state.turnoTransaccion.then(() => finTurno);
      let pendientes = 0;
      let cierreProgramado = false;
      const tx = {
        error: errorDe('tx'),
        objectStore() {
          return {
            get(clave) {
              const solicitud = {};
              pendientes += 1;
              turno.then(() => {
                if (state.failRead) {
                  solicitud.error = errorDe('read');
                  if (solicitud.onerror) solicitud.onerror({});
                } else {
                  if (store.has(clave)) solicitud.result = clonar(store.get(clave));
                  if (solicitud.onsuccess) solicitud.onsuccess({});
                }
                pendientes -= 1;
                if (pendientes === 0) programarCierre();
              });
              return solicitud;
            },
            put(valor, clave) {
              pendientes += 1;
              turno.then(() => {
                if (!state.failWrite) store.set(clave, clonar(valor));
                pendientes -= 1;
                if (pendientes === 0) programarCierre();
              });
            },
            delete(clave) {
              pendientes += 1;
              turno.then(() => {
                if (!state.failWrite) store.delete(clave);
                pendientes -= 1;
                if (pendientes === 0) programarCierre();
              });
            },
            ...(opciones.soporteGetAllKeys ? {
              getAllKeys() {
                const solicitud = {};
                pendientes += 1;
                turno.then(() => {
                  solicitud.result = [...store.keys()];
                  if (solicitud.onsuccess) solicitud.onsuccess({});
                  pendientes -= 1;
                  if (pendientes === 0) programarCierre();
                });
                return solicitud;
              }
            } : {})
          };
        }
      };
      function programarCierre() {
        if (cierreProgramado) return;
        cierreProgramado = true;
        setImmediate(() => {
          cierreProgramado = false;
          if (pendientes > 0) return;
          if (state.failWrite) {
            tx.error = errorDe('write');
            if (tx.onerror) tx.onerror({});
          } else if (state.abortWrite) {
            tx.error = errorDe('abort');
            if (tx.onabort) tx.onabort({});
          } else if (tx.oncomplete) {
            tx.oncomplete({});
          }
          liberarTurno();
        });
      }
      return tx;
    }
  };
  const indexedDB = {
    open() {
      state.openCalls += 1;
      const solicitud = {};
      Promise.resolve().then(() => {
        if (state.failOpen) {
          solicitud.error = errorDe('open');
          if (solicitud.onerror) solicitud.onerror({});
          return;
        }
        solicitud.result = db;
        if (solicitud.onupgradeneeded) solicitud.onupgradeneeded({});
        if (solicitud.onsuccess) solicitud.onsuccess({});
      });
      return solicitud;
    }
  };
  return { indexedDB, state };
}

function crearEntorno(opciones = {}) {
  const state = {
    ready: [],
    ajax: [],
    ajaxPendientes: [],
    onAjax: opciones.onAjax || null,
    confirmaciones: [],
    confirmResultado: opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    valoresIniciales: opciones.valoresIniciales || {},
    storageEventos: []
  };

  const estados = new Map();
  const grupos = [
    crearEstado('.offline-campos-tipo[siembra]'),
    crearEstado('.offline-campos-tipo[pulverizacion]'),
    crearEstado('.offline-campos-tipo[fertilizacion]'),
    crearEstado('.offline-campos-tipo[cosecha]'),
    crearEstado('.offline-campos-tipo[gasto]')
  ];
  ['siembra', 'pulverizacion', 'fertilizacion', 'cosecha', 'gasto'].forEach((tipo, indice) => {
    grupos[indice].attrs['data-tipos'] = tipo;
  });

  function estadoDe(selector) {
    if (!estados.has(selector)) {
      const estado = crearEstado(selector);
      if (selector === '#offlineTipoOperacion') estado.valor = 'siembra';
      if (selector === '#offlineAlerta' || selector === '#offlineSinDatos' || selector === '#tblOfflineCola') {
        estado.clases.add('d-none');
      }
      if (Object.prototype.hasOwnProperty.call(state.valoresIniciales, selector)) {
        estado.valor = state.valoresIniciales[selector];
      }
      estados.set(selector, estado);
    }
    return estados.get(selector);
  }

  const documento = {};
  if (opciones.cookieGetterError) {
    Object.defineProperty(documento, 'cookie', {
      get() { throw new Error('cookie bloqueada'); }
    });
  } else if (opciones.cookie !== undefined) {
    documento.cookie = opciones.cookie;
  }
  const ventana = {
    navigator: opciones.sinNavigator
      ? undefined
      : (opciones.navigator || { onLine: true, geolocation: opciones.geolocation }),
    localStorage: opciones.sinLocalStorage ? undefined : (opciones.localStorage || crearLocalStorage(opciones.localStorageOpciones)),
    indexedDB: opciones.indexedDB,
    caches: opciones.caches,
    OfflineCore: opciones.sinCore ? undefined : (opciones.core || core),
    confirm(mensaje) {
      state.confirmaciones.push(mensaje);
      return state.confirmResultado;
    },
    addEventListener(tipo, fn) {
      if (tipo === 'storage') ventana._storageListener = fn;
    }
  };
  if (opciones.sinConfirm) delete ventana.confirm;
  if (opciones.sinAddEventListener) delete ventana.addEventListener;

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        },
        on() {
          return this;
        }
      };
    }
    if (arg === ventana) {
      return {
        on(evento, fn) {
          ventana._handlers = ventana._handlers || {};
          ventana._handlers[evento] = fn;
          return this;
        }
      };
    }
    if (typeof arg === 'string') {
      if (arg.startsWith('<')) {
        const tag = arg.replace(/[<>]/g, '');
        return crearWrapper(crearEstado(arg, tag));
      }
      if (arg === '.offline-campos-tipo') {
        return crearWrapperColeccion(grupos);
      }
      if (arg === '.offline-campos-tipo input[type="number"]' || arg === '.offline-campos-tipo select') {
        return crearWrapperColeccion([]);
      }
      return crearWrapper(estadoDe(arg));
    }
    if (arg && arg._esEstado) {
      return crearWrapper(arg);
    }
    return crearWrapper(estadoDe('#node'));
  }

  $.ajax = function (opcionesAjax) {
    state.ajax.push(opcionesAjax);
    if (!state.onAjax) return {};
    const resultado = state.onAjax(opcionesAjax, state);
    if (!resultado) return {};
    if (resultado.pendiente) {
      state.ajaxPendientes.push(opcionesAjax);
      return {};
    }
    if (Object.prototype.hasOwnProperty.call(resultado, 'error')) {
      if (typeof opcionesAjax.error === 'function') opcionesAjax.error(resultado.error);
    } else if (Object.prototype.hasOwnProperty.call(resultado, 'ok')) {
      if (typeof opcionesAjax.success === 'function') {
        opcionesAjax.success(resultado.ok, 'success', resultado.xhr);
      }
    }
    return {};
  };

  const contexto = vm.createContext({
    window: ventana,
    document: documento,
    jQuery: $,
    $,
    console,
    Promise,
    JSON,
    String,
    Number,
    Math,
    Object,
    Array,
    Error,
    Date
  });

  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return {
    state,
    ventana,
    grupos,
    estado(selector) {
      return estadoDe(selector);
    },
    ejecutarReady() {
      while (state.ready.length) {
        const fn = state.ready.shift();
        fn();
      }
    },
    valor(selector, valor) {
      if (arguments.length === 1) return estadoDe(selector).valor;
      estadoDe(selector).valor = valor;
      return this;
    },
    texto(selector) {
      return estadoDe(selector).texto;
    },
    clases(selector) {
      return estadoDe(selector).clases;
    },
    hijos(selector) {
      return estadoDe(selector).hijos;
    },
    handler(selector, evento, delegado) {
      const estado = estadoDe(selector);
      return estado.handlers.find((h) => h.evento === evento
        && (delegado === undefined || h.delegado === delegado)) || null;
    },
    disparar(selector, evento, eventoObj) {
      const registro = this.handler(selector, evento);
      assert.ok(registro, `falta handler ${evento} en ${selector}`);
      return registro.fn.call(estadoDe(selector), eventoObj || { preventDefault() {} });
    },
    dispararDelegado(selector, evento, delegado, botonEstado) {
      const registro = this.handler(selector, evento, delegado);
      assert.ok(registro, `falta handler delegado ${delegado} en ${selector}`);
      return registro.fn.call(botonEstado || crearEstado('#boton'), {});
    },
    dispararVentana(evento) {
      assert.ok(ventana._handlers && ventana._handlers[evento], `falta handler window ${evento}`);
      return ventana._handlers[evento]({});
    },
    dispararStorage(evento) {
      assert.ok(typeof ventana._storageListener === 'function', 'falta listener storage');
      return ventana._storageListener(evento);
    },
    leerJson(clave) {
      const crudo = ventana.localStorage ? ventana.localStorage.getItem(clave) : null;
      return crudo ? JSON.parse(crudo) : null;
    },
    opcionesAjax(url) {
      return state.ajax.filter((a) => a.url === url);
    },
    resolverPendiente(indice, resultado) {
      const opciones = state.ajaxPendientes[indice];
      assert.ok(opciones, `no existe ajax pendiente ${indice}`);
      if (Object.prototype.hasOwnProperty.call(resultado, 'error')) {
        opciones.error(resultado.error);
      } else {
        opciones.success(resultado.ok, 'success', resultado.xhr);
      }
    }
  };
}

async function drenar(veces = 14) {
  for (let i = 0; i < veces; i++) {
    await new Promise((resolve) => setImmediate(resolve));
  }
}

function datosOk(bootstrap, token) {
  const objeto = Object.assign({}, bootstrap || bootstrapBase());
  if (token !== null) {
    objeto.csrfToken = token === undefined ? 'token-csrf-1' : token;
  }
  return { ok: { success: true, message: '', object: objeto }, xhr: { status: 200 } };
}

function conDatos(manejador, token) {
  return (opciones, state) => {
    if (opciones.url === '/Offline/Datos' && opciones.type === 'GET') {
      return datosOk(undefined, typeof token === 'function' ? token() : token);
    }
    return manejador(opciones, state);
  };
}

function plano(valor) {
  return JSON.parse(JSON.stringify(valor));
}

function entornoConCache(opciones = {}) {
  const cache = opciones.cache || core.normalizarBootstrap(opciones.bootstrap || bootstrapBase());
  const cola = opciones.cola || [];
  const inicial = {
    [core.CLAVE_BOOTSTRAP]: JSON.stringify(cache),
    [CLAVE_IDENTIDAD_OFFLINE]: JSON.stringify(core.identidadDe(cache)),
    [core.CLAVE_COLA]: JSON.stringify(cola)
  };
  return crearEntorno({
    onAjax: () => datosOk(),
    ...opciones,
    cookie: opciones.cookie !== undefined ? opciones.cookie : cookieOffline(cache),
    localStorageOpciones: {
      ...(opciones.localStorageOpciones || {}),
      inicial: { ...inicial, ...((opciones.localStorageOpciones || {}).inicial || {}) }
    }
  });
}

function textosDe(estado) {
  const resultado = [];
  for (const hijo of estado.hijos || []) {
    if (hijo.texto) resultado.push(hijo.texto);
    resultado.push(...textosDe(hijo));
  }
  return resultado;
}

function buscarHijos(estado, predicado) {
  const resultado = [];
  for (const hijo of estado.hijos || []) {
    if (predicado(hijo)) resultado.push(hijo);
    resultado.push(...buscarHijos(hijo, predicado));
  }
  return resultado;
}

function prepararSiembra(entorno, opciones = {}) {
  entorno.valor('#offlineTipoOperacion', 'siembra');
  entorno.valor('#offlineFecha', opciones.fecha || '2026-12-22');
  entorno.valor('#offlineLote', opciones.lote || '10');
  entorno.valor('#offlineCultivo', opciones.cultivo || '7');
  entorno.valor('#offlineCosto', opciones.costo || '');
  entorno.valor('#offlineObservacion', opciones.observacion || '');
}

describe('offline.js sin core', () => {
  it('no ejecuta lógica si falta OfflineCore', async () => {
    const entorno = crearEntorno({ sinCore: true, onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    assert.equal(entorno.state.ajax.length, 0);
    assert.equal(entorno.handler('#formOfflineOperacion', 'submit'), null);
    assert.equal(entorno.ventana._storageListener, undefined);
    assert.equal(entorno.ventana.Offline.inicializar(), undefined);
    await entorno.ventana.Offline.encolar();
    await entorno.ventana.Offline.sincronizar();
    assert.equal(entorno.state.ajax.length, 0);
  });
});

describe('offline.js: bootstrap, cache, CSRF en memoria y unidades', () => {
  it('carga /Offline/Datos online, cachea bootstrap sin token y puebla selects/unidades', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk(undefined, 'csrf-secreto-123') });
    entorno.ejecutarReady();
    await drenar();

    const llamada = entorno.opcionesAjax('/Offline/Datos');
    assert.equal(llamada.length, 1);
    assert.equal(llamada[0].type, 'GET');

    const bootstrapGuardado = entorno.leerJson(core.CLAVE_BOOTSTRAP);
    assert.equal(bootstrapGuardado.idLicencia, 5);
    assert.equal(bootstrapGuardado.idUsuario, 9);
    assert.equal(bootstrapGuardado.idCampania, 3);
    assert.equal('csrfToken' in bootstrapGuardado, false);
    assert.equal(JSON.stringify(entorno.leerJson(core.CLAVE_BOOTSTRAP)).includes('csrf-secreto-123'), false);
    assert.equal(JSON.stringify(entorno.leerJson(core.CLAVE_COLA)).includes('csrf-secreto'), false);
    assert.deepEqual(entorno.leerJson(CLAVE_IDENTIDAD_OFFLINE), { idLicencia: 5, idUsuario: 9, idCampania: 3 });
    assert.equal(JSON.stringify(entorno.leerJson(CLAVE_IDENTIDAD_OFFLINE)).includes('csrf'), false);

    assert.equal(entorno.texto('#offlineEstadoConexion'), 'En línea');
    assert.equal(entorno.clases('#offlineEstadoConexion').has('bg-success'), true);
    assert.equal(entorno.texto('#offlineContadorPendientes'), '0 pendientes');
    assert.equal(entorno.clases('#offlineAlerta').has('d-none'), true);
    assert.equal(entorno.valor('#offlineFecha'), '2026-12-22');
    assert.equal(entorno.clases('#offlineSinDatos').has('d-none'), true);
    assert.equal(entorno.clases('#offlineFormCard').has('d-none'), false);
    assert.match(entorno.texto('#offlineCampaniaInfo'), /Campaña: 2026\/27/);
    assert.match(entorno.texto('#offlineCampaniaInfo'), /EnCurso/);
    assert.match(entorno.texto('#offlineCampaniaInfo'), /Datos al 2026-12-22/);

    assert.deepEqual(
      entorno.hijos('#offlineLote').map((o) => [o.attrs.value, o.texto]),
      [['', 'Seleccioná un lote'], ['10', 'Lote 1'], ['11', 'Lote 2']]
    );
    assert.deepEqual(
      entorno.hijos('#offlineCultivo').map((o) => [o.attrs.value, o.texto]),
      [['', 'Seleccioná un cultivo'], ['7', 'Soja'], ['8', 'Maíz']]
    );
    assert.deepEqual(
      entorno.hijos('#offlineGasto').map((o) => [o.attrs.value, o.texto]),
      [['', 'Seleccioná un tipo'], ['0', 'Sueldo'], ['1', 'Combustible'], ['4', 'Otros']]
    );
    assert.equal(entorno.hijos('#offlineSiembraMetodo').length, 3);
    assert.equal(entorno.hijos('#offlinePulverizacionProducto').length, 3);
    assert.equal(entorno.hijos('#offlineFertilizacionNutriente').length, 3);
    assert.equal(entorno.hijos('#offlineFertilizacionTipo').length, 3);
    assert.equal(entorno.hijos('#offlineFertilizacionMetodo').length, 3);

    assert.equal(entorno.valor('#offlineUnidadSuperficieId'), '6');
    assert.equal(entorno.valor('#offlineUnidadDensidadId'), '1');
    assert.equal(entorno.valor('#offlineUnidadVolumenId'), '3');
    assert.equal(entorno.valor('#offlineUnidadDosisPulverizacionId'), '3');
    assert.equal(entorno.valor('#offlineUnidadDosisFertilizacionId'), '1');
    assert.equal(entorno.valor('#offlineUnidadCantidadId'), '2');
    assert.equal(entorno.valor('#offlineUnidadRendimientoId'), '7');
    assert.equal(entorno.valor('#offlineUnidadSuperficieCosechadaId'), '6');
    assert.equal(entorno.texto('#offlineUnidadSuperficie'), 'Ha');
    assert.equal(entorno.texto('#offlineUnidadDensidad'), 'Kg/Ha');
    assert.equal(entorno.texto('#offlineUnidadVolumen'), 'Lt/Ha');
    assert.equal(entorno.texto('#offlineUnidadDosisPulv'), 'Lt/Ha');
    assert.equal(entorno.texto('#offlineUnidadDosisFert'), 'Kg/Ha');
    assert.equal(entorno.texto('#offlineUnidadCantidad'), 'Kg');
    assert.equal(entorno.texto('#offlineUnidadRendimiento'), 'Tn/Ha');
    assert.equal(entorno.texto('#offlineUnidadSuperficieCosechada'), 'Ha');

    assert.equal(entorno.estado('#offlineEsDolar').props.checked, false);
    assert.equal(entorno.texto('#offlineMonedaLabel'), '$');
    assert.equal(entorno.clases('#offlineColaVacia').has('d-none'), false);
    assert.equal(entorno.clases('#tblOfflineCola').has('d-none'), true);
  });

  it('puebla unidades con sigla/nombre reales, sin texto genérico y maneja ausentes', async () => {
    const custom = bootstrapBase({
      campania: {},
      fechaServidor: '',
      lotes: [{ id: 10, nombre: '', campoNombre: '', idCicloActivo: null, idCultivoActivo: null }],
      cultivos: [{ id: 0, nombre: '' }],
      unidades: {
        superficie: { id: 50, nombre: 'Hectárea', sigla: '' },
        densidad: { id: 51, nombre: '', sigla: '' },
        volumen: { id: 52, nombre: 'Litro', sigla: 'L' },
        dosisPulverizacion: null,
        dosisFertilizacion: '53',
        cantidad: { id: 54, nombre: 'Kilogramo', sigla: 'Kg' },
        rendimiento: null,
        superficieCosechada: { id: 55, nombre: 'Ha cosecha', sigla: 'hc' }
      },
      esDolarDefault: true
    });
    const entorno = crearEntorno({ onAjax: () => datosOk(custom) });
    entorno.ejecutarReady();
    await drenar();

    assert.equal(entorno.texto('#offlineCampaniaInfo'), '');
    assert.match(entorno.valor('#offlineFecha'), /^\d{4}-\d{2}-\d{2}$/);
    assert.equal(entorno.estado('#offlineEsDolar').props.checked, true);
    assert.equal(entorno.texto('#offlineMonedaLabel'), 'US$');
    assert.deepEqual(
      entorno.hijos('#offlineLote').map((o) => [o.attrs.value, o.texto]),
      [['', 'Seleccioná un lote'], ['10', '10']]
    );
    assert.deepEqual(
      entorno.hijos('#offlineCultivo').map((o) => [o.attrs.value, o.texto]),
      [['', 'Seleccioná un cultivo'], ['0', '0']]
    );
    assert.equal(entorno.texto('#offlineUnidadSuperficie'), 'Hectárea');
    assert.equal(entorno.texto('#offlineUnidadDensidad'), '');
    assert.equal(entorno.valor('#offlineUnidadDensidadId'), '51');
    assert.equal(entorno.texto('#offlineUnidadVolumen'), 'L');
    assert.equal(entorno.texto('#offlineUnidadDosisPulv'), '');
    assert.equal(entorno.texto('#offlineUnidadDosisFert'), '');
    assert.equal(entorno.valor('#offlineUnidadDosisPulverizacionId'), '');
    assert.equal(entorno.valor('#offlineUnidadDosisFertilizacionId'), '53');
    assert.equal(entorno.texto('#offlineUnidadCantidad'), 'Kg');
    assert.equal(entorno.texto('#offlineUnidadSuperficieCosechada'), 'hc');
    assert.equal(entorno.texto('#offlineUnidadRendimiento'), '');
    assert.equal(entorno.valor('#offlineUnidadRendimientoId'), '');

    const legacy = crearEntorno({
      onAjax: () => datosOk(bootstrapBase({
        unidades: { superficie: 6, dosis: 34, dosisFertilizacion: { id: 1, nombre: 'Kg/Ha', sigla: 'Kg/Ha' } }
      }))
    });
    legacy.ejecutarReady();
    await drenar();
    assert.equal(legacy.valor('#offlineUnidadSuperficieId'), '6');
    assert.equal(legacy.texto('#offlineUnidadSuperficie'), '');
    assert.equal(legacy.valor('#offlineUnidadDosisPulverizacionId'), '34');
    assert.equal(legacy.valor('#offlineUnidadDosisFertilizacionId'), '1');
    assert.equal(legacy.texto('#offlineUnidadDosisFert'), 'Kg/Ha');
  });

  it('usa cache bootstrap y cola sin conexión, con fecha local si el cache es viejo, y oculta formulario si no hay datos', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase({ fechaServidor: '2020-01-01' }));
    const entorno = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'propia' })],
      navigator: { onLine: false }
    });
    entorno.ejecutarReady();
    await drenar();

    assert.equal(entorno.state.ajax.length, 0);
    assert.equal(entorno.texto('#offlineEstadoConexion'), 'Sin conexión');
    assert.equal(entorno.clases('#offlineEstadoConexion').has('bg-secondary'), true);
    assert.equal(entorno.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(entorno.valor('#offlineFecha'), core.fechaLocalISO());
    assert.notEqual(entorno.valor('#offlineFecha'), '2020-01-01');
    assert.equal(entorno.hijos('#offlineColaBody').length, 1);
    // Sin CSRF en memoria al iniciar offline.
    assert.equal(entorno.texto('#offlineAlerta'), '');

    const sinDatos = crearEntorno({ navigator: { onLine: false } });
    sinDatos.ejecutarReady();
    await drenar();
    assert.equal(sinDatos.state.ajax.length, 0);
    assert.equal(sinDatos.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(sinDatos.clases('#offlineSinDatos').has('d-none'), false);
    assert.match(sinDatos.texto('#offlineSinDatosTexto'), /No hay datos guardados/);
    await sinDatos.ventana.Offline.sincronizar();
  });

  it('mantiene la fecha del servidor solo cuando el bootstrap es fresco y usa la fecha local al usar cache', async () => {
    const online = crearEntorno({
      onAjax: () => datosOk(bootstrapBase({ fechaServidor: '2026-12-01' }))
    });
    online.ejecutarReady();
    await drenar();
    assert.equal(online.valor('#offlineFecha'), '2026-12-01');

    const cacheVieja = core.normalizarBootstrap(bootstrapBase({ fechaServidor: '2020-01-01' }));
    const caida = entornoConCache({
      cache: cacheVieja,
      onAjax: () => ({ error: { status: 500 } })
    });
    caida.ejecutarReady();
    await drenar();
    assert.equal(caida.valor('#offlineFecha'), core.fechaLocalISO());
    assert.notEqual(caida.valor('#offlineFecha'), '2020-01-01');
  });

  it('funciona con navigator ausente (en línea por defecto)', async () => {
    const entorno = crearEntorno({ sinNavigator: true, onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();
    assert.equal(entorno.texto('#offlineEstadoConexion'), 'En línea');
    assert.equal(entorno.clases('#offlineFormCard').has('d-none'), false);
    prepararSiembra(entorno);
    await entorno.ventana.Offline.encolar();
    assert.equal(entorno.leerJson(core.CLAVE_COLA).length, 1);
  });

  it('maneja error de red /Offline/Datos con y sin cache', async () => {
    const conCache = entornoConCache({
      onAjax: () => ({ error: { status: 500, responseJSON: { message: 'Servidor caído' } } })
    });
    conCache.ejecutarReady();
    await drenar();
    assert.equal(conCache.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(conCache.texto('#offlineAlerta'), 'Servidor caído');
    assert.equal(conCache.clases('#offlineAlerta').has('alert-warning'), true);

    const sinMensaje = entornoConCache({
      onAjax: () => ({ error: { status: 500 } })
    });
    sinMensaje.ejecutarReady();
    await drenar();
    assert.equal(sinMensaje.texto('#offlineAlerta'), 'No se pudieron actualizar los datos offline; se usan los guardados.');

    const navSinRed = { onLine: true };
    const offlineFallback = entornoConCache({
      navigator: navSinRed,
      onAjax: () => {
        navSinRed.onLine = false;
        return { error: { status: 0 } };
      }
    });
    offlineFallback.ejecutarReady();
    await drenar();
    assert.equal(offlineFallback.texto('#offlineAlerta'), 'Sin conexión. Usando los datos guardados previamente.');
    assert.equal(offlineFallback.clases('#offlineAlerta').has('alert-info'), true);

    const sinCacheMensaje = crearEntorno({
      onAjax: () => ({ error: { status: 500, responseJSON: { message: 'Base caída' } } })
    });
    sinCacheMensaje.ejecutarReady();
    await drenar();
    assert.equal(sinCacheMensaje.texto('#offlineSinDatosTexto'), 'Base caída');
    assert.equal(sinCacheMensaje.clases('#offlineFormCard').has('d-none'), true);

    const sinCacheNulo = crearEntorno({ onAjax: () => ({ error: null }) });
    sinCacheNulo.ejecutarReady();
    await drenar();
    assert.equal(sinCacheNulo.texto('#offlineSinDatosTexto'), 'No se pudieron cargar los datos offline. Conectate y recargá la página.');
  });

  it('maneja success false de /Offline/Datos con y sin cache sin renderizar datos viejos', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase());
    const conCache = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'vieja' })],
      onAjax: () => ({ ok: { success: false, message: 'Sin campaña activa' }, xhr: { status: 200 } })
    });
    conCache.ejecutarReady();
    await drenar();
    assert.equal(conCache.texto('#offlineAlerta'), 'Sin campaña activa');
    assert.equal(conCache.clases('#offlineAlerta').has('alert-warning'), true);
    assert.equal(conCache.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(conCache.clases('#offlineSinDatos').has('d-none'), false);
    assert.equal(conCache.texto('#offlineSinDatosTexto'), 'Sin campaña activa');
    assert.equal(conCache.leerJson(core.CLAVE_BOOTSTRAP), null);
    assert.equal(conCache.leerJson(CLAVE_IDENTIDAD_OFFLINE), null);
    assert.equal(conCache.hijos('#offlineColaBody').length, 0);
    assert.equal(conCache.texto('#offlineContadorPendientes'), '0 pendientes');
    await conCache.ventana.Offline.encolar();
    assert.match(conCache.texto('#offlineAlerta'), /No hay datos offline disponibles/);

    const conCacheSinMensaje = entornoConCache({
      onAjax: () => ({ ok: { success: false }, xhr: { status: 200 } })
    });
    conCacheSinMensaje.ejecutarReady();
    await drenar();
    assert.equal(conCacheSinMensaje.texto('#offlineAlerta'), 'No se pudieron cargar los datos offline.');
    assert.equal(conCacheSinMensaje.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(conCacheSinMensaje.leerJson(core.CLAVE_BOOTSTRAP), null);

    const sinCache = crearEntorno({
      onAjax: () => ({ ok: { success: false, message: 'Sin licencia' }, xhr: { status: 200 } })
    });
    sinCache.ejecutarReady();
    await drenar();
    assert.equal(sinCache.texto('#offlineSinDatosTexto'), 'Sin licencia');
    assert.equal(sinCache.clases('#offlineFormCard').has('d-none'), true);
  });

  it('ante 4xx, campaña finalizada, 401/403 o redirección a login invalida cache y oculta el formulario', async () => {
    const casos = [
      [{ status: 400, responseJSON: { message: 'La campaña está finalizada.' } }, 'La campaña está finalizada.'],
      [{ status: 400, responseJSON: { message: '  Rechazo de negocio  ' } }, 'Rechazo de negocio'],
      [{ status: 401 }, 'Tu sesión venció o no tenés permisos. Volvé a iniciar sesión.'],
      [{ status: 403, responseJSON: { message: '' } }, 'Tu sesión venció o no tenés permisos. Volvé a iniciar sesión.'],
      [{ status: 200 }, 'No se pudieron cargar los datos offline. Conectate y recargá la página.'],
      [{ status: 302 }, 'No se pudieron cargar los datos offline. Conectate y recargá la página.']
    ];
    for (const [xhr, esperado] of casos) {
      const entorno = entornoConCache({
        cola: [itemBase({ claveIdempotencia: 'vieja' })],
        onAjax: () => ({ error: xhr })
      });
      entorno.ejecutarReady();
      await drenar();
      assert.equal(entorno.texto('#offlineAlerta'), esperado, JSON.stringify(xhr));
      assert.equal(entorno.clases('#offlineAlerta').has('alert-warning'), true);
      assert.equal(entorno.clases('#offlineFormCard').has('d-none'), true, JSON.stringify(xhr));
      assert.equal(entorno.clases('#offlineSinDatos').has('d-none'), false);
      assert.equal(entorno.texto('#offlineSinDatosTexto'), esperado);
      assert.equal(entorno.leerJson(core.CLAVE_BOOTSTRAP), null);
      assert.equal(entorno.leerJson(CLAVE_IDENTIDAD_OFFLINE), null);
      assert.equal(entorno.hijos('#offlineColaBody').length, 0);
      await entorno.ventana.Offline.encolar();
      assert.match(entorno.texto('#offlineAlerta'), /No hay datos offline disponibles/);
    }

    // La invalidación tolera fallos de escritura al borrar el cache.
    const sinEscritura = entornoConCache({
      localStorageOpciones: { lanzarEscritura: true },
      onAjax: () => ({ error: { status: 400, responseJSON: { message: 'Campaña cerrada' } } })
    });
    sinEscritura.ejecutarReady();
    await drenar();
    assert.equal(sinEscritura.texto('#offlineSinDatosTexto'), 'Campaña cerrada');
    assert.equal(sinEscritura.clases('#offlineFormCard').has('d-none'), true);
  });

  it('no usa cache sin marca de identidad o con marca que no coincide', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase());
    const sinMarca = crearEntorno({
      navigator: { onLine: false },
      localStorageOpciones: { inicial: { [core.CLAVE_BOOTSTRAP]: JSON.stringify(cache) } }
    });
    sinMarca.ejecutarReady();
    await drenar();
    assert.equal(sinMarca.clases('#offlineFormCard').has('d-none'), true);
    assert.match(sinMarca.texto('#offlineSinDatosTexto'), /No hay datos guardados/);

    const marcaAjena = crearEntorno({
      navigator: { onLine: false },
      localStorageOpciones: {
        inicial: {
          [core.CLAVE_BOOTSTRAP]: JSON.stringify(cache),
          [CLAVE_IDENTIDAD_OFFLINE]: JSON.stringify({ idLicencia: 6, idUsuario: 9, idCampania: 3 })
        }
      }
    });
    marcaAjena.ejecutarReady();
    await drenar();
    assert.equal(marcaAjena.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(marcaAjena.hijos('#offlineColaBody').length, 0);
  });

  it('fail-closed: sin cookie de identidad actual no usa el caché aunque la marca local coincida y conserva la cola', async () => {
    for (const cookie of ['', null]) {
      const env = entornoConCache({
        navigator: { onLine: false },
        cola: [itemBase({ claveIdempotencia: 'propia' })],
        cookie
      });
      env.ejecutarReady();
      await drenar();

      assert.equal(env.clases('#offlineFormCard').has('d-none'), true);
      assert.match(env.texto('#offlineSinDatosTexto'), /No hay datos guardados/);
      assert.equal(env.hijos('#offlineColaBody').length, 0);
      assert.equal(env.leerJson(core.CLAVE_COLA).length, 1);
      assert.notEqual(env.leerJson(core.CLAVE_BOOTSTRAP), null);
    }

    const cookieRota = entornoConCache({
      navigator: { onLine: false },
      cookieGetterError: true
    });
    cookieRota.ejecutarReady();
    await drenar();
    assert.equal(cookieRota.clases('#offlineFormCard').has('d-none'), true);
    assert.match(cookieRota.texto('#offlineSinDatosTexto'), /No hay datos guardados/);
  });

  it('cookie de otra identidad limpia cola, bootstrap, identidad, localStorage y caches antes de mostrar datos', async () => {
    const caches = crearCaches({ nombres: ['agroform-offline-v3', 'otro-cache'] });
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'ajena' })],
      cookie: 'otra=1; ' + cookieOffline({ idLicencia: 6, idUsuario: 9, idCampania: 3 }),
      caches
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.clases('#offlineFormCard').has('d-none'), true);
    assert.match(env.texto('#offlineSinDatosTexto'), /cambio de licencia, usuario o campaña/);
    assert.equal(env.hijos('#offlineColaBody').length, 0);
    assert.equal(env.texto('#offlineContadorPendientes'), '0 pendientes');
    assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP), null);
    assert.equal(env.leerJson(CLAVE_IDENTIDAD_OFFLINE), null);
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
    assert.deepEqual(caches._borrados, ['agroform-offline-v3']);
    assert.equal(env.ventana.localStorage._datos.size, 1);
    assert.equal(env.ventana.localStorage._datos.has(core.CLAVE_COLA), true);
  });

  it('cookie de otra identidad online limpia los datos viejos y carga la identidad nueva', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'ajena' })],
      cookie: cookieOffline({ idLicencia: 6, idUsuario: 9, idCampania: 3 }),
      onAjax: () => datosOk(bootstrapBase({ idUsuario: 10 }))
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP).idUsuario, 10);
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
    assert.equal(env.leerJson(CLAVE_IDENTIDAD_OFFLINE).idUsuario, 10);
    assert.equal(env.texto('#offlineAlerta'), '');
  });

  it('cookie de otra identidad online con error transitorio limpia los datos viejos y no los muestra', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'ajena' })],
      cookie: cookieOffline({ idLicencia: 6, idUsuario: 9, idCampania: 3 }),
      onAjax: () => ({ error: { status: 500, responseJSON: { message: 'Base caída' } } })
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(env.texto('#offlineSinDatosTexto'), 'Base caída');
    assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP), null);
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
    assert.equal(env.hijos('#offlineColaBody').length, 0);
  });

  it('cookies de identidad inválidas o incompletas no habilitan el caché', async () => {
    const casos = [
      'rindecampo_offline_identity=',
      'rindecampo_offline_identity=abc',
      'rindecampo_offline_identity=0.9.3',
      'rindecampo_offline_identity=5.9',
      'rindecampo_offline_identity=5.9.3.4',
      'sin-igual; rindecampo_offline_identity=5.9.x'
    ];
    for (const cookie of casos) {
      const env = entornoConCache({ navigator: { onLine: false }, cookie });
      env.ejecutarReady();
      await drenar();
      assert.equal(env.clases('#offlineFormCard').has('d-none'), true, cookie);
      assert.match(env.texto('#offlineSinDatosTexto'), /No hay datos guardados/, cookie);
      assert.equal(env.hijos('#offlineColaBody').length, 0, cookie);
    }
  });

  it('limpieza por cambio de identidad tolera localStorage ausente o bloqueado y almacenamiento que falla', async () => {
    const fake = crearIndexedDBFake();
    const inicial = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    inicial.ejecutarReady();
    await drenar();
    assert.ok(fake.state.stores.get('estado').has(core.CLAVE_BOOTSTRAP));

    const sinLocalStorage = crearEntorno({
      indexedDB: fake.indexedDB,
      sinLocalStorage: true,
      navigator: { onLine: false },
      cookie: cookieOffline({ idLicencia: 6, idUsuario: 9, idCampania: 3 })
    });
    sinLocalStorage.ejecutarReady();
    await drenar();
    assert.equal(sinLocalStorage.clases('#offlineFormCard').has('d-none'), true);
    assert.match(sinLocalStorage.texto('#offlineSinDatosTexto'), /cambio de licencia, usuario o campaña/);
    assert.equal(fake.state.stores.get('estado').get(core.CLAVE_BOOTSTRAP), undefined);
    assert.equal(fake.state.stores.get('estado').get(CLAVE_IDENTIDAD_OFFLINE), undefined);
    assert.deepEqual(fake.state.stores.get('estado').get(core.CLAVE_COLA), []);

    const localStorageRoto = entornoConCache({
      navigator: { onLine: false },
      cookie: cookieOffline({ idLicencia: 6, idUsuario: 9, idCampania: 3 }),
      localStorageOpciones: {
        lanzarEscritura: true,
        inicial: { 'otra.clave': 'se conserva' }
      }
    });
    localStorageRoto.ejecutarReady();
    await drenar();
    assert.equal(localStorageRoto.clases('#offlineFormCard').has('d-none'), true);
    assert.match(localStorageRoto.texto('#offlineSinDatosTexto'), /cambio de licencia, usuario o campaña/);
    assert.equal(localStorageRoto.ventana.localStorage._datos.get('otra.clave'), 'se conserva');
  });

  it('guarda identidad en IndexedDB aunque falle el espejo en localStorage', async () => {
    const fake = crearIndexedDBFake();
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      localStorageOpciones: { lanzarEscritura: true },
      onAjax: () => datosOk()
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(fake.state.stores.get('estado').get(CLAVE_IDENTIDAD_OFFLINE).idLicencia, 5);
    assert.equal(env.texto('#offlineAlerta'), '');
  });

  it('detecta cambio de licencia/usuario, limpia cola, bootstrap y caches propios', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase());
    const caches = crearCaches({ nombres: ['agroform-offline-v0', 'otro-cache'] });
    const entorno = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'vieja' })],
      caches,
      onAjax: () => datosOk(bootstrapBase({ idUsuario: 10 }), 'token-nuevo')
    });
    entorno.ejecutarReady();
    await drenar();

    const bootstrap = entorno.leerJson(core.CLAVE_BOOTSTRAP);
    assert.equal(bootstrap.idUsuario, 10);
    assert.equal('csrfToken' in bootstrap, false);
    assert.deepEqual(entorno.leerJson(core.CLAVE_COLA), []);
    assert.deepEqual(caches._borrados, ['agroform-offline-v0']);
    assert.match(entorno.texto('#offlineAlerta'), /cambio de licencia, usuario o campaña/);
    assert.equal(entorno.clases('#offlineAlerta').has('alert-info'), true);
    assert.equal(entorno.texto('#offlineContadorPendientes'), '0 pendientes');

    const cachesError = crearCaches({ error: true });
    const conError = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'vieja2' })],
      caches: cachesError,
      onAjax: () => datosOk(bootstrapBase({ idLicencia: 6 }))
    });
    conError.ejecutarReady();
    await drenar();
    assert.equal(conError.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 6);
    assert.deepEqual(conError.leerJson(core.CLAVE_COLA), []);

    const sinKeys = entornoConCache({
      cache,
      caches: crearCachesSinKeys(),
      onAjax: () => datosOk(bootstrapBase({ idLicencia: 7 }))
    });
    sinKeys.ejecutarReady();
    await drenar();
    assert.equal(sinKeys.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 7);
  });

  it('detecta cambio de campaña con misma licencia/usuario y limpia la cola sin sincronizar', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase());
    const entorno = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'campania-vieja', idCampania: 3 })],
      onAjax: () => datosOk(bootstrapBase({
        idCampania: 4,
        campania: { id: 4, nombre: '2027/28', estado: 'Planificada' }
      }), 'token-campania-nueva')
    });
    entorno.ejecutarReady();
    await drenar();

    const bootstrap = entorno.leerJson(core.CLAVE_BOOTSTRAP);
    assert.equal(bootstrap.idCampania, 4);
    assert.equal(bootstrap.campania.nombre, '2027/28');
    assert.deepEqual(entorno.leerJson(core.CLAVE_COLA), []);
    assert.deepEqual(entorno.opcionesAjax('/Actividad/CrearLabor'), []);
    assert.match(entorno.texto('#offlineAlerta'), /cambio de licencia, usuario o campaña/);
    assert.match(entorno.texto('#offlineCampaniaInfo'), /2027\/28/);
  });

  it('filtra la cola por licencia, usuario y campaña al cargar el bootstrap', async () => {
    const entorno = entornoConCache({
      cola: [
        itemBase({ claveIdempotencia: 'propia', idCampania: 3 }),
        itemBase({ claveIdempotencia: 'ajena-licencia', idLicencia: 6 }),
        itemBase({ claveIdempotencia: 'ajena-campania', idCampania: 4 })
      ],
      navigator: { onLine: false }
    });
    entorno.ejecutarReady();
    await drenar();

    assert.deepEqual(
      entorno.leerJson(core.CLAVE_COLA).map((i) => i.claveIdempotencia),
      ['propia']
    );
    assert.equal(entorno.hijos('#offlineColaBody').length, 1);
  });

  it('funciona sin localStorage y tolera errores de lectura/escritura/JSON con aviso', async () => {
    const sinStorage = crearEntorno({ sinLocalStorage: true, onAjax: () => datosOk() });
    sinStorage.ejecutarReady();
    await drenar();
    assert.equal(sinStorage.clases('#offlineFormCard').has('d-none'), false);
    assert.match(sinStorage.texto('#offlineAlerta'), /No se pudieron guardar los datos offline/);

    const lecturaRota = crearEntorno({
      localStorageOpciones: { lanzarLectura: true, lanzarEscritura: true },
      onAjax: () => datosOk()
    });
    lecturaRota.ejecutarReady();
    await drenar();
    assert.equal(lecturaRota.clases('#offlineFormCard').has('d-none'), false);
    assert.match(lecturaRota.texto('#offlineAlerta'), /No se pudieron guardar los datos offline/);

    const jsonRoto = crearEntorno({
      localStorageOpciones: { inicial: { [core.CLAVE_BOOTSTRAP]: '{no-json' } },
      onAjax: () => datosOk()
    });
    jsonRoto.ejecutarReady();
    await drenar();
    assert.equal(jsonRoto.clases('#offlineFormCard').has('d-none'), false);

    const bootstrapInvalido = crearEntorno({
      localStorageOpciones: { inicial: { [core.CLAVE_BOOTSTRAP]: JSON.stringify({ idLicencia: 0 }) } },
      navigator: { onLine: false }
    });
    bootstrapInvalido.ejecutarReady();
    await drenar();
    assert.equal(bootstrapInvalido.clases('#offlineFormCard').has('d-none'), true);
  });

  it('avisa si falla el guardado del filtrado de cola y tolera activar bootstrap inválido', async () => {
    const cache = core.normalizarBootstrap(bootstrapBase());
    const entorno = entornoConCache({
      cache,
      cola: [itemBase({ claveIdempotencia: 'propia' }), itemBase({ claveIdempotencia: 'ajena', idCampania: 4 })],
      navigator: { onLine: false },
      localStorageOpciones: { fallarEnEscritura: 1 }
    });
    entorno.ejecutarReady();
    await drenar();
    assert.equal(entorno.texto('#offlineAlerta'), 'No se pudieron actualizar los datos de la cola local.');
    assert.equal(entorno.hijos('#offlineColaBody').length, 1);

    const invalido = entornoConCache({
      onAjax: () => ({ error: { status: 500 } })
    });
    invalido.ejecutarReady();
    await drenar();
    await invalido.ventana.Offline.cargarDatos({ idLicencia: 0 });
    await drenar();
    assert.equal(invalido.texto('#offlineSinDatosTexto'), 'Los datos offline guardados no son válidos. Conectate y recargá la página.');
    assert.equal(invalido.clases('#offlineFormCard').has('d-none'), true);
  });
});

describe('offline.js: formulario, unidades en payload, tipos y GPS', () => {
  it('muestra/oculta campos por tipo y actualiza la moneda', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    const grupo = (tipo) => entorno.grupos.find((g) => g.attrs['data-tipos'] === tipo);
    assert.equal(grupo('siembra').clases.has('d-none'), false);
    assert.equal(entorno.clases('#offlineLoteGroup').has('d-none'), false);
    assert.equal(entorno.clases('#offlineCultivoGroup').has('d-none'), false);

    entorno.valor('#offlineTipoOperacion', 'cosecha');
    entorno.disparar('#offlineTipoOperacion', 'change');
    assert.equal(grupo('cosecha').clases.has('d-none'), false);
    assert.equal(grupo('siembra').clases.has('d-none'), true);
    assert.equal(entorno.clases('#offlineLoteGroup').has('d-none'), false);
    assert.equal(entorno.clases('#offlineCultivoGroup').has('d-none'), false);

    entorno.valor('#offlineTipoOperacion', 'pulverizacion');
    entorno.disparar('#offlineTipoOperacion', 'change');
    assert.equal(grupo('pulverizacion').clases.has('d-none'), false);
    assert.equal(entorno.clases('#offlineLoteGroup').has('d-none'), false);
    assert.equal(entorno.clases('#offlineCultivoGroup').has('d-none'), true);

    entorno.valor('#offlineTipoOperacion', 'fertilizacion');
    entorno.disparar('#offlineTipoOperacion', 'change');
    assert.equal(grupo('fertilizacion').clases.has('d-none'), false);
    assert.equal(entorno.clases('#offlineCultivoGroup').has('d-none'), true);

    entorno.valor('#offlineTipoOperacion', 'gasto');
    entorno.disparar('#offlineTipoOperacion', 'change');
    assert.equal(grupo('gasto').clases.has('d-none'), false);
    assert.equal(entorno.clases('#offlineLoteGroup').has('d-none'), true);
    assert.equal(entorno.clases('#offlineCultivoGroup').has('d-none'), true);

    entorno.estado('#offlineEsDolar').props.checked = true;
    entorno.disparar('#offlineEsDolar', 'change');
    assert.equal(entorno.texto('#offlineMonedaLabel'), 'US$');
    entorno.estado('#offlineEsDolar').props.checked = false;
    entorno.disparar('#offlineEsDolar', 'change');
    assert.equal(entorno.texto('#offlineMonedaLabel'), '$');
  });

  it('recolecta formulario de los 5 tipos con los IDs de unidad del bootstrap', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    entorno.valor('#offlineFecha', '2026-12-22');
    entorno.valor('#offlineObservacion', '  Nota  ');
    entorno.valor('#offlineCosto', '150.5');
    entorno.estado('#offlineEsDolar').props.checked = true;

    entorno.valor('#offlineTipoOperacion', 'siembra');
    entorno.valor('#offlineLote', '10');
    entorno.valor('#offlineCultivo', '7');
    entorno.valor('#offlineSiembraMetodo', '1');
    entorno.valor('#offlineSiembraSuperficie', '12.5');
    entorno.valor('#offlineSiembraDensidad', '80');
    assert.deepEqual(plano(entorno.ventana.Offline.recolectarFormulario()), {
      fecha: '2026-12-22',
      observacion: '  Nota  ',
      costo: '150.5',
      esDolar: true,
      idLote: '10',
      idCultivo: '7',
      idMetodoSiembra: '1',
      superficie: '12.5',
      idUnidadSuperficie: '6',
      densidad: '80',
      idUnidadDensidad: '1'
    });

    entorno.valor('#offlineTipoOperacion', 'pulverizacion');
    entorno.valor('#offlinePulverizacionProducto', '20');
    entorno.valor('#offlinePulverizacionVolumen', '8');
    entorno.valor('#offlinePulverizacionDosis', '2');
    entorno.valor('#offlinePulverizacionCondiciones', 'viento');
    assert.deepEqual(plano(entorno.ventana.Offline.recolectarFormulario()), {
      fecha: '2026-12-22',
      observacion: '  Nota  ',
      costo: '150.5',
      esDolar: true,
      idLote: '10',
      idProductoAgroquimico: '20',
      volumen: '8',
      idUnidadVolumen: '3',
      dosis: '2',
      idUnidadDosis: '3',
      condicionesClimaticas: 'viento'
    });

    entorno.valor('#offlineTipoOperacion', 'fertilizacion');
    entorno.valor('#offlineFertilizacionNutriente', '30');
    entorno.valor('#offlineFertilizacionTipo', '40');
    entorno.valor('#offlineFertilizacionMetodo', '50');
    entorno.valor('#offlineFertilizacionDosis', '100');
    entorno.valor('#offlineFertilizacionCantidad', '200');
    assert.deepEqual(plano(entorno.ventana.Offline.recolectarFormulario()), {
      fecha: '2026-12-22',
      observacion: '  Nota  ',
      costo: '150.5',
      esDolar: true,
      idLote: '10',
      idNutriente: '30',
      idTipoFertilizante: '40',
      idMetodoAplicacion: '50',
      dosis: '100',
      idUnidadDosis: '1',
      cantidad: '200',
      idUnidadCantidad: '2'
    });

    entorno.valor('#offlineTipoOperacion', 'cosecha');
    entorno.valor('#offlineCultivo', '8');
    entorno.valor('#offlineCosechaRendimiento', '9.5');
    entorno.valor('#offlineCosechaHumedad', '13');
    entorno.valor('#offlineCosechaSuperficie', '12');
    assert.deepEqual(plano(entorno.ventana.Offline.recolectarFormulario()), {
      fecha: '2026-12-22',
      observacion: '  Nota  ',
      costo: '150.5',
      esDolar: true,
      idLote: '10',
      idCultivo: '8',
      rendimiento: '9.5',
      idUnidadRendimiento: '7',
      humedadGrano: '13',
      superficieCosechada: '12',
      idUnidadSuperficieCosechada: '6'
    });

    entorno.valor('#offlineTipoOperacion', 'gasto');
    entorno.valor('#offlineGasto', '0');
    assert.deepEqual(plano(entorno.ventana.Offline.recolectarFormulario()), {
      fecha: '2026-12-22',
      observacion: '  Nota  ',
      costo: '150.5',
      esDolar: true,
      tipoGasto: '0'
    });
  });

  it('arma payload real desde el formulario con unidades del bootstrap', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    prepararSiembra(entorno);
    entorno.valor('#offlineSiembraSuperficie', '12.5');
    entorno.valor('#offlineSiembraDensidad', '80');
    entorno.valor('#offlineCosto', '1000');
    const datos = entorno.ventana.Offline.recolectarFormulario();
    const bootstrap = core.normalizarBootstrap(bootstrapBase());
    const armado = core.construirItemCola('siembra', datos, bootstrap, { claveIdempotencia: 'k-form' });
    assert.equal(armado.valido, true);
    assert.deepEqual(plano(armado.item.payload.datosEspecificos), {
      costo: 1000,
      esDolar: false,
      idCultivo: 7,
      superficie: 12.5,
      idUnidadSuperficie: 6,
      densidad: 80,
      idUnidadDensidad: 1
    });
    assert.equal(armado.item.idCampania, 3);

    // Pulverización usa dosisPulverizacion (id 3) y fertilización dosisFertilizacion (id 1).
    entorno.valor('#offlineTipoOperacion', 'pulverizacion');
    entorno.valor('#offlineLote', '10');
    entorno.valor('#offlinePulverizacionDosis', '2');
    entorno.valor('#offlineCosto', '10');
    const pulv = core.construirItemCola('pulverizacion', entorno.ventana.Offline.recolectarFormulario(), bootstrap, { claveIdempotencia: 'k-pulv' });
    assert.equal(pulv.valido, true);
    assert.equal(pulv.item.payload.datosEspecificos.idUnidadDosis, 3);

    entorno.valor('#offlineTipoOperacion', 'fertilizacion');
    entorno.valor('#offlineFertilizacionDosis', '100');
    entorno.valor('#offlineFertilizacionCantidad', '200');
    const fert = core.construirItemCola('fertilizacion', entorno.ventana.Offline.recolectarFormulario(), bootstrap, { claveIdempotencia: 'k-fert' });
    assert.equal(fert.valido, true);
    assert.equal(fert.item.payload.datosEspecificos.idUnidadDosis, 1);
    assert.equal(fert.item.payload.datosEspecificos.idUnidadCantidad, 2);
  });

  it('encola una siembra válida con unidades, actualiza la cola y limpia campos', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    prepararSiembra(entorno, { observacion: '  Siembra directa  ', costo: '1500.5' });
    entorno.valor('#offlineSiembraMetodo', '1');
    entorno.valor('#offlineSiembraSuperficie', '12.5');
    entorno.valor('#offlineSiembraDensidad', '80');
    entorno.estado('#offlineEsDolar').props.checked = true;

    let preventDefault = false;
    const promesa = entorno.disparar('#formOfflineOperacion', 'submit', {
      preventDefault() {
        preventDefault = true;
      }
    });
    await promesa;
    await drenar();

    assert.equal(preventDefault, true);
    const cola = entorno.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].idLicencia, 5);
    assert.equal(cola[0].idUsuario, 9);
    assert.equal(cola[0].idCampania, 3);
    assert.equal(cola[0].claveIdempotencia.length > 0, true);
    assert.equal(cola[0].payload.claveIdempotencia, cola[0].claveIdempotencia);
    assert.equal(cola[0].payload.tipoIdActividad, 2);
    assert.equal(cola[0].payload.observacion, 'Siembra directa');
    assert.equal(cola[0].payload.datosEspecificos.costo, 1500.5);
    assert.equal(cola[0].payload.datosEspecificos.esDolar, true);
    assert.equal(cola[0].payload.datosEspecificos.superficie, 12.5);
    assert.equal(cola[0].payload.datosEspecificos.idUnidadSuperficie, 6);
    assert.equal(cola[0].payload.datosEspecificos.densidad, 80);
    assert.equal(cola[0].payload.datosEspecificos.idUnidadDensidad, 1);
    assert.equal(cola[0].payload.datosEspecificos.idMetodoSiembra, 1);
    assert.equal(JSON.stringify(cola).includes('token-csrf'), false);
    assert.equal(entorno.texto('#offlineContadorPendientes'), '1 pendiente');
    assert.equal(entorno.texto('#offlineAlerta'), 'Operación guardada en la cola. Se sincronizará al recuperar la conexión.');
    assert.equal(entorno.clases('#offlineAlerta').has('alert-success'), true);
    assert.equal(entorno.valor('#offlineCosto'), '');
    assert.equal(entorno.valor('#offlineObservacion'), '');
    assert.equal(entorno.clases('#offlineColaVacia').has('d-none'), true);
    assert.equal(entorno.clases('#tblOfflineCola').has('d-none'), false);
    const filas = entorno.hijos('#offlineColaBody');
    assert.equal(filas.length, 1);
    assert.equal(filas[0].attrs['data-clave'], cola[0].claveIdempotencia);
    assert.deepEqual(textosDe(filas[0]).slice(0, 4), [
      'Siembra · Lote 1 · 2026-12-22',
      '2026-12-22',
      'US$ 1.500,50',
      'Pendiente'
    ]);
    const botones = buscarHijos(filas[0], (h) => h.tag === 'button');
    assert.equal(botones.length, 2);
    assert.deepEqual(botones.map((b) => b.texto), ['Editar', 'Eliminar']);
  });

  it('muestra errores de validación al encolar, evita duplicados y exige unidad', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ejecutarReady();
    await drenar();

    await entorno.ventana.Offline.encolar();
    assert.match(entorno.texto('#offlineAlerta'), /Seleccioná un lote/);
    assert.match(entorno.texto('#offlineAlerta'), /Seleccioná un cultivo/);
    assert.equal(entorno.clases('#offlineAlerta').has('alert-danger'), true);
    assert.equal(entorno.leerJson(core.CLAVE_COLA), null);

    entorno.valor('#offlineLote', '10');
    entorno.valor('#offlineCultivo', '7');
    entorno.valor('#offlineSiembraSuperficie', '10');
    entorno.valor('#offlineUnidadSuperficieId', '');
    await entorno.ventana.Offline.encolar();
    assert.match(entorno.texto('#offlineAlerta'), /Falta la unidad de superficie/);
    assert.equal(entorno.leerJson(core.CLAVE_COLA), null);

    const sinDatos = crearEntorno({ navigator: { onLine: false } });
    sinDatos.ejecutarReady();
    await drenar();
    await sinDatos.ventana.Offline.encolar();
    assert.match(sinDatos.texto('#offlineAlerta'), /No hay datos offline disponibles/);

    const fijo = core.construirItemCola(
      'siembra',
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
      core.normalizarBootstrap(bootstrapBase()),
      { claveIdempotencia: 'fija' }
    ).item;
    const coreFijo = Object.assign({}, core, {
      construirItemCola: () => ({ valido: true, errores: [], item: fijo })
    });
    const duplicado = crearEntorno({ onAjax: () => datosOk(), core: coreFijo });
    duplicado.ejecutarReady();
    await drenar();
    duplicado.valor('#offlineLote', '10');
    duplicado.valor('#offlineCultivo', '7');
    await duplicado.ventana.Offline.encolar();
    await duplicado.ventana.Offline.encolar();
    assert.equal(duplicado.leerJson(core.CLAVE_COLA).length, 1);
    assert.equal(duplicado.texto('#offlineAlerta'), 'La operación ya estaba en la cola.');
    assert.equal(duplicado.clases('#offlineAlerta').has('alert-info'), true);
  });

  it('propaga fallo de cuota al encolar, no confirma guardada y se recupera luego', async () => {
    const entorno = crearEntorno({ onAjax: () => datosOk() });
    entorno.ventana.localStorage._lanzarEscritura = true;
    entorno.ejecutarReady();
    await drenar();
    assert.match(entorno.texto('#offlineAlerta'), /No se pudieron guardar los datos offline/);

    prepararSiembra(entorno);
    await entorno.ventana.Offline.encolar();
    assert.equal(entorno.texto('#offlineAlerta'), 'No se pudo guardar la operación en la cola local.');
    assert.equal(entorno.clases('#offlineAlerta').has('alert-danger'), true);
    assert.equal(entorno.leerJson(core.CLAVE_COLA), null);

    entorno.ventana.localStorage._lanzarEscritura = false;
    await entorno.ventana.Offline.encolar();
    assert.equal(entorno.texto('#offlineAlerta'), 'Operación guardada en la cola. Se sincronizará al recuperar la conexión.');
    assert.equal(entorno.leerJson(core.CLAVE_COLA).length, 1);
  });

  it('usa GPS opcional sin bloquear y tolera permisos denegados o falta de soporte', async () => {
    let callbacks = null;
    const geolocation = {
      getCurrentPosition(exito, error) {
        callbacks = { exito, error };
      }
    };
    const entorno = crearEntorno({ onAjax: () => datosOk(), geolocation });
    entorno.ejecutarReady();
    await drenar();

    entorno.valor('#offlineObservacion', '  Lote con viento  ');
    entorno.disparar('#btnOfflineGps', 'click');
    assert.equal(entorno.texto('#offlineGpsEstado'), 'Obteniendo ubicación...');
    callbacks.exito({ coords: { latitude: -32.12344, longitude: -61.56784 } });
    assert.equal(entorno.valor('#offlineObservacion'), 'Lote con viento\nGPS: -32.1234, -61.5678');
    assert.equal(entorno.texto('#offlineGpsEstado'), 'Ubicación agregada a la observación.');

    callbacks.exito({});
    assert.equal(entorno.valor('#offlineObservacion'), 'Lote con viento\nGPS: -32.1234, -61.5678');

    callbacks.error({ code: 1 });
    assert.equal(entorno.texto('#offlineGpsEstado'), 'No se pudo obtener la ubicación. Podés continuar sin GPS.');

    const sinGeo = crearEntorno({ onAjax: () => datosOk() });
    sinGeo.ejecutarReady();
    await drenar();
    sinGeo.ventana.Offline.usarUbicacion();
    assert.equal(sinGeo.texto('#offlineGpsEstado'), 'La geolocalización no está disponible en este dispositivo.');

    const sinGeoFn = crearEntorno({
      onAjax: () => datosOk(),
      navigator: { onLine: true, geolocation: {} }
    });
    sinGeoFn.ejecutarReady();
    await drenar();
    sinGeoFn.ventana.Offline.usarUbicacion();
    assert.equal(sinGeoFn.texto('#offlineGpsEstado'), 'La geolocalización no está disponible en este dispositivo.');

    const sinNavigator = crearEntorno({ onAjax: () => datosOk(), sinNavigator: true });
    sinNavigator.ejecutarReady();
    await drenar();
    sinNavigator.ventana.Offline.usarUbicacion();
    assert.equal(sinNavigator.texto('#offlineGpsEstado'), 'La geolocalización no está disponible en este dispositivo.');
  });
});

describe('offline.js: cola, acciones y sincronización', () => {
  it('renderiza pendientes y errores con badges, costos y acciones', async () => {
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [
        itemBase({ claveIdempotencia: 's', etiqueta: 'Siembra · Lote 1', payload: { claveIdempotencia: 's', datosEspecificos: { costo: 1234.5, esDolar: true } } }),
        itemGasto(),
        itemBase({ claveIdempotencia: 'err', estado: 'error', error: 'Falta lote', etiqueta: '' })
      ]
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.texto('#offlineContadorPendientes'), '2 pendientes · 1 error');
    const filas = env.hijos('#offlineColaBody');
    assert.equal(filas.length, 3);
    assert.deepEqual(textosDe(filas[0]).slice(0, 4), ['Siembra · Lote 1', '2026-12-22', 'US$ 1.234,50', 'Pendiente']);
    assert.deepEqual(textosDe(filas[1]).slice(0, 4), ['Gasto · Combustible · 2026-12-22', '2026-12-22', '$ 50,00', 'Pendiente']);
    const errTextos = textosDe(filas[2]);
    assert.ok(errTextos.includes('Siembra'));
    assert.ok(errTextos.includes('Error'));
    assert.ok(errTextos.includes('Falta lote'));
    assert.ok(errTextos.includes('Reintentar'));
    assert.ok(errTextos.includes('Eliminar'));
    const botones = buscarHijos(filas[2], (h) => h.tag === 'button');
    assert.deepEqual(botones.map((b) => b.texto), ['Reintentar', 'Editar', 'Eliminar']);
    const badges = buscarHijos(filas[2], (h) => h.clases && h.clases.has('badge'));
    assert.equal(badges[0].clases.has('bg-danger'), true);
    const fila1Badges = buscarHijos(filas[0], (h) => h.clases && h.clases.has('badge'));
    assert.equal(fila1Badges[0].clases.has('bg-warning'), true);
  });

  it('filtra la cola por identidad tras encolar, eliminar y reintentar antes de renderizar', async () => {
    const ajena = itemBase({ claveIdempotencia: 'ajena', idLicencia: 6 });

    const alEncolar = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'propia' })]
    });
    alEncolar.ejecutarReady();
    await drenar();
    alEncolar.ventana.localStorage.setItem(core.CLAVE_COLA, JSON.stringify([
      itemBase({ claveIdempotencia: 'propia' }),
      ajena
    ]));
    prepararSiembra(alEncolar);
    await alEncolar.ventana.Offline.encolar();
    const clavesEncolar = alEncolar.hijos('#offlineColaBody').map((fila) => fila.attrs['data-clave']);
    assert.equal(clavesEncolar.includes('ajena'), false);
    assert.equal(clavesEncolar.length, 2);
    assert.equal(clavesEncolar.includes('propia'), true);

    const alEliminar = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'a' }), itemBase({ claveIdempotencia: 'b' })]
    });
    alEliminar.ejecutarReady();
    await drenar();
    alEliminar.ventana.localStorage.setItem(core.CLAVE_COLA, JSON.stringify([
      itemBase({ claveIdempotencia: 'a' }),
      itemBase({ claveIdempotencia: 'b' }),
      ajena
    ]));
    await alEliminar.ventana.Offline.eliminarItem('a');
    const clavesEliminar = alEliminar.hijos('#offlineColaBody').map((fila) => fila.attrs['data-clave']);
    assert.deepEqual(clavesEliminar, ['b']);

    const alReintentar = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'err', estado: 'error', error: 'Falta lote' })]
    });
    alReintentar.ejecutarReady();
    await drenar();
    alReintentar.ventana.localStorage.setItem(core.CLAVE_COLA, JSON.stringify([
      itemBase({ claveIdempotencia: 'err', estado: 'error', error: 'Falta lote' }),
      ajena
    ]));
    await alReintentar.ventana.Offline.reintentarItem('err');
    const clavesReintentar = alReintentar.hijos('#offlineColaBody').map((fila) => fila.attrs['data-clave']);
    assert.deepEqual(clavesReintentar, ['err']);
  });

  it('elimina items, limpia pendientes con confirmación y tolera errores de escritura', async () => {
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'a' }), itemBase({ claveIdempotencia: 'b' })]
    });
    env.ejecutarReady();
    await drenar();

    env.state.confirmResultado = false;
    await env.ventana.Offline.eliminarItem('a');
    assert.equal(env.leerJson(core.CLAVE_COLA).length, 2);
    assert.match(env.state.confirmaciones[0], /Eliminar esta operación/);

    env.state.confirmResultado = true;
    env.dispararDelegado('#offlineColaBody', 'click', '.btn-offline-eliminar', {
      _esEstado: true,
      attrs: { 'data-clave': 'a' }
    });
    await drenar();
    assert.deepEqual(env.leerJson(core.CLAVE_COLA).map((i) => i.claveIdempotencia), ['b']);
    assert.equal(env.hijos('#offlineColaBody').length, 1);

    env.dispararDelegado('#offlineColaBody', 'click', '.btn-offline-eliminar', { _esEstado: true, attrs: {} });
    await drenar();
    assert.equal(env.leerJson(core.CLAVE_COLA).length, 1);

    await env.ventana.Offline.limpiarPendientes();
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
    assert.equal(env.texto('#offlineAlerta'), 'Se limpió la cola de pendientes.');
    assert.equal(env.hijos('#offlineColaBody').length, 0);
    assert.equal(env.clases('#offlineColaVacia').has('d-none'), false);

    env.state.confirmResultado = false;
    await env.ventana.Offline.limpiarPendientes();
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);

    // Sin window.confirm: no confirma.
    const sinConfirm = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'c' })],
      sinConfirm: true
    });
    sinConfirm.ejecutarReady();
    await drenar();
    await sinConfirm.ventana.Offline.limpiarPendientes();
    assert.equal(sinConfirm.leerJson(core.CLAVE_COLA).length, 1);

    // Errores de escritura en eliminar / limpiar.
    const conFallo = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'c' })]
    });
    conFallo.ejecutarReady();
    await drenar();
    conFallo.ventana.localStorage._lanzarEscritura = true;
    await conFallo.ventana.Offline.eliminarItem('c');
    assert.equal(conFallo.texto('#offlineAlerta'), 'No se pudo eliminar la operación de la cola local.');
    await conFallo.ventana.Offline.limpiarPendientes();
    assert.equal(conFallo.texto('#offlineAlerta'), 'No se pudo limpiar la cola local.');
  });

  it('reintenta items en error: offline los deja pendientes y online los sincroniza', async () => {
    const offline = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'err', estado: 'error', error: 'Falta lote' })]
    });
    offline.ejecutarReady();
    await drenar();
    await offline.ventana.Offline.reintentarItem('err');
    assert.equal(offline.leerJson(core.CLAVE_COLA)[0].estado, 'pendiente');
    assert.match(offline.texto('#offlineAlerta'), /Seguís sin conexión/);

    await offline.ventana.Offline.reintentarItem('no-existe');
    assert.equal(offline.leerJson(core.CLAVE_COLA)[0].estado, 'pendiente');

    const online = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'err', tipo: 'siembra', estado: 'error', error: 'Falta lote', payload: { claveIdempotencia: 'err' } })],
      onAjax: conDatos(() => ({ ok: { success: true }, xhr: { status: 200 } }))
    });
    online.ejecutarReady();
    await drenar();
    online.dispararDelegado('#offlineColaBody', 'click', '.btn-offline-reintentar', {
      _esEstado: true,
      attrs: { 'data-clave': 'err' }
    });
    await drenar();
    assert.deepEqual(online.leerJson(core.CLAVE_COLA), []);
    assert.equal(online.texto('#offlineAlerta'), 'Se sincronizó 1 operación.');
    assert.equal(online.estado('#btnOfflineSincronizar').props.disabled, false);

    online.dispararDelegado('#offlineColaBody', 'click', '.btn-offline-reintentar', { _esEstado: true, attrs: {} });
    await drenar();

    // Error de escritura al reintentar.
    const fallo = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'e', estado: 'error', error: 'x' })]
    });
    fallo.ejecutarReady();
    await drenar();
    fallo.ventana.localStorage._lanzarEscritura = true;
    await fallo.ventana.Offline.reintentarItem('e');
    assert.equal(fallo.texto('#offlineAlerta'), 'No se pudo actualizar la operación en la cola local.');
  });

  it('sincronizar sin pendientes o sin conexión informa sin llamar al servidor', async () => {
    const vacio = entornoConCache({ cola: [] });
    vacio.ejecutarReady();
    await drenar();
    await vacio.ventana.Offline.sincronizar();
    assert.equal(vacio.texto('#offlineAlerta'), 'No hay operaciones pendientes para sincronizar.');
    assert.equal(vacio.state.ajax.length, 1); // solo el GET inicial de bootstrap

    const soloError = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'err', estado: 'error', error: 'x' })]
    });
    soloError.ejecutarReady();
    await drenar();
    await soloError.ventana.Offline.sincronizar();
    assert.equal(soloError.texto('#offlineAlerta'), 'No hay pendientes nuevos para sincronizar; revisá los errores de la cola.');

    const offline = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'a' })]
    });
    offline.ejecutarReady();
    await drenar();
    await offline.ventana.Offline.sincronizar();
    assert.match(offline.texto('#offlineAlerta'), /Seguís sin conexión/);
    assert.equal(offline.state.ajax.length, 0);
  });

  it('refresca /Offline/Datos para CSRF y campaña, sincroniza con token fresco y persiste acciones', async () => {
    let generacionToken = 0;
    const peticionesPost = [];
    const env = entornoConCache({
      cola: [
        itemBase({ claveIdempotencia: 's', payload: { claveIdempotencia: 's' } }),
        itemGasto()
      ],
      onAjax: conDatos(
        (opciones) => {
          peticionesPost.push(opciones);
          return { ok: { success: true } };
        },
        () => `token-fresco-${++generacionToken}`
      )
    });
    env.ejecutarReady();
    await drenar();

    await env.ventana.Offline.sincronizar();
    await drenar();

    // GET inicial de carga + GET de refresco previo a sincronizar + GET de recientes + 2 POST.
    const getsDatos = env.opcionesAjax('/Offline/Datos');
    assert.equal(getsDatos.length, 3);
    assert.equal(getsDatos[1].cache, false);
    assert.equal(getsDatos[2].cache, false);
    assert.deepEqual(peticionesPost.map((p) => p.url), ['/Actividad/CrearLabor', '/Gasto/Create']);
    assert.equal(peticionesPost[0].type, 'POST');
    assert.equal(peticionesPost[0].contentType, 'application/json');
    assert.equal(peticionesPost[0].dataType, 'json');
    assert.deepEqual(peticionesPost[0].headers, { 'X-CSRF-TOKEN': 'token-fresco-2' });
    assert.deepEqual(JSON.parse(peticionesPost[0].data), { claveIdempotencia: 's' });
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
    assert.equal(env.texto('#offlineAlerta'), 'Se sincronizaron 2 operaciones.');
    assert.equal(env.clases('#offlineAlerta').has('alert-success'), true);
    assert.equal(env.texto('#offlineContadorPendientes'), '0 pendientes');
    assert.equal(env.estado('#btnOfflineSincronizar').props.disabled, false);
    // El token fresco no se persistió.
    assert.equal(JSON.stringify(env.leerJson(core.CLAVE_BOOTSTRAP)).includes('token-fresco'), false);
    assert.equal(JSON.stringify(env.leerJson(core.CLAVE_COLA)).includes('token-fresco'), false);
  });

  it('sincroniza con token vacío? exige token fresco y avisa si falta', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 's', payload: { claveIdempotencia: 's' } })],
      onAjax: conDatos(() => ({ ok: { success: true }, xhr: { status: 200 } }), null)
    });
    env.ejecutarReady();
    await drenar();
    await env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(env.texto('#offlineAlerta'), 'No se pudo obtener el token de seguridad para sincronizar. Recargá la página.');
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, 0);
    assert.equal(env.leerJson(core.CLAVE_COLA).length, 1);
  });

  it('maneja errores del refresco de contexto: red, success false, campaña cambiada y token faltante', async () => {
    // Error de red sin mensaje / con mensaje.
    const red = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: (opciones) => {
        if (opciones.url === '/Offline/Datos') return { error: { status: 500 } };
        return { ok: { success: true }, xhr: { status: 200 } };
      }
    });
    red.ejecutarReady();
    await drenar();
    // Después del init exitoso, el siguiente GET /Offline/Datos (refresh) falla.
    await red.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(red.texto('#offlineAlerta'), 'No se pudieron actualizar los datos offline para sincronizar.');
    assert.equal(red.opcionesAjax('/Actividad/CrearLabor').length, 0);

    const redMensaje = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: (opciones) => {
        if (opciones.url === '/Offline/Datos') return { error: { status: 500, responseJSON: { message: 'Sin red' } } };
        return { ok: { success: true }, xhr: { status: 200 } };
      }
    });
    redMensaje.ejecutarReady();
    await drenar();
    await redMensaje.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(redMensaje.texto('#offlineAlerta'), 'Sin red');

    // Success false (campaña finalizada en /Offline/Datos): invalida y no envía POST.
    let lecturasCerrada = 0;
    const cerrada = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: (opciones) => {
        if (opciones.url === '/Offline/Datos') {
          lecturasCerrada += 1;
          if (lecturasCerrada === 1) return datosOk();
          return { ok: { success: false, message: 'La campaña está finalizada.' }, xhr: { status: 400 } };
        }
        return { ok: { success: true }, xhr: { status: 200 } };
      }
    });
    cerrada.ejecutarReady();
    await drenar();
    await cerrada.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(cerrada.texto('#offlineAlerta'), 'La campaña está finalizada.');
    assert.equal(cerrada.opcionesAjax('/Actividad/CrearLabor').length, 0);
    assert.equal(cerrada.leerJson(core.CLAVE_COLA).length, 1);
    assert.equal(cerrada.leerJson(core.CLAVE_BOOTSTRAP), null);
    assert.equal(cerrada.clases('#offlineFormCard').has('d-none'), true);

    // Errores no transitorios del refresco (401/403/redirección) invalidan el cache.
    for (const [xhrError, esperado] of [
      [{ status: 401 }, 'Tu sesión venció o no tenés permisos. Volvé a iniciar sesión.'],
      [{ status: 403, responseJSON: { message: 'Prohibido' } }, 'Prohibido'],
      [{ status: 200 }, 'No se pudieron cargar los datos offline. Conectate y recargá la página.'],
      [{ status: 0 }, 'No se pudieron actualizar los datos offline para sincronizar.']
    ]) {
      let lecturas = 0;
      const entorno = entornoConCache({
        cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
        onAjax: (opciones) => {
          if (opciones.url === '/Offline/Datos') {
            lecturas += 1;
            if (lecturas === 1) return datosOk();
            return { error: xhrError };
          }
          return { ok: { success: true }, xhr: { status: 200 } };
        }
      });
      entorno.ejecutarReady();
      await drenar();
      await entorno.ventana.Offline.sincronizar();
      await drenar();
      assert.equal(entorno.texto('#offlineAlerta'), esperado, JSON.stringify(xhrError));
      assert.equal(entorno.opcionesAjax('/Actividad/CrearLabor').length, 0);
      if (xhrError.status === 0) {
        assert.equal(entorno.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 5);
        assert.equal(entorno.clases('#offlineFormCard').has('d-none'), false);
      } else {
        assert.equal(entorno.leerJson(core.CLAVE_BOOTSTRAP), null);
        assert.equal(entorno.clases('#offlineFormCard').has('d-none'), true);
      }
    }

    // Error de refresh con xhr nulo: se considera transitorio.
    let lecturasNulo = 0;
    const nulo = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: (opciones) => {
        if (opciones.url === '/Offline/Datos') {
          lecturasNulo += 1;
          if (lecturasNulo === 1) return datosOk();
          return { error: null };
        }
        return { ok: { success: true }, xhr: { status: 200 } };
      }
    });
    nulo.ejecutarReady();
    await drenar();
    await nulo.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(nulo.texto('#offlineAlerta'), 'No se pudieron actualizar los datos offline para sincronizar.');
    assert.equal(nulo.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 5);

    // Cambio de campaña detectado en el refresco: limpia y no envía.
    let lecturasDatos = 0;
    const cambio = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: (opciones) => {
        if (opciones.url === '/Offline/Datos') {
          lecturasDatos += 1;
          if (lecturasDatos === 1) {
            return datosOk();
          }
          return datosOk(bootstrapBase({
            idCampania: 4,
            campania: { id: 4, nombre: '2027/28', estado: 'Planificada' }
          }));
        }
        return { ok: { success: true }, xhr: { status: 200 } };
      }
    });
    cambio.ejecutarReady();
    await drenar();
    await cambio.ventana.Offline.sincronizar();
    await drenar();
    assert.match(cambio.texto('#offlineAlerta'), /cambio de licencia, usuario o campaña/);
    assert.equal(cambio.leerJson(core.CLAVE_BOOTSTRAP).idCampania, 4);
    assert.deepEqual(cambio.leerJson(core.CLAVE_COLA), []);
    assert.equal(cambio.opcionesAjax('/Actividad/CrearLabor').length, 0);
  });

  it('marca error de validación/campaña cerrada y no reintenta automáticamente', async () => {
    let indice = 0;
    const respuestas = [
      { ok: { success: true }, xhr: { status: 200 } },
      { error: { status: 400, responseJSON: { success: false, message: 'La campaña está finalizada.' } } }
    ];
    const env = entornoConCache({
      cola: [
        itemBase({ claveIdempotencia: 'ok', payload: { claveIdempotencia: 'ok' } }),
        itemBase({ claveIdempotencia: 'bad', payload: { claveIdempotencia: 'bad' } })
      ],
      onAjax: conDatos(() => respuestas[indice++])
    });
    env.ejecutarReady();
    await drenar();
    await env.ventana.Offline.sincronizar();
    await drenar();

    const cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].claveIdempotencia, 'bad');
    assert.equal(cola[0].estado, 'error');
    assert.equal(cola[0].error, 'La campaña está finalizada.');
    assert.match(env.texto('#offlineAlerta'), /Se sincronizaron 1 operaciones\. No se pudieron sincronizar 1 operaciones/);
    assert.equal(env.clases('#offlineAlerta').has('alert-danger'), true);
    assert.equal(env.hijos('#offlineColaBody').length, 1);
    assert.ok(textosDe(env.hijos('#offlineColaBody')[0]).includes('La campaña está finalizada.'));

    const postAntes = env.opcionesAjax('/Actividad/CrearLabor').length;
    await env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(env.texto('#offlineAlerta'), 'No hay pendientes nuevos para sincronizar; revisá los errores de la cola.');
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, postAntes);
  });

  it('maneja errores de validación sin éxito previo, sesión vencida y detención por red', async () => {
    const soloError = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'bad', payload: { claveIdempotencia: 'bad' } })],
      onAjax: conDatos(() => ({ error: { status: 422, responseJSON: { success: false, message: 'Datos inválidos' } } }))
    });
    soloError.ejecutarReady();
    await drenar();
    await soloError.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(soloError.texto('#offlineAlerta'), 'No se pudieron sincronizar 1 operaciones. Revisá los errores en la cola.');

    const sesion = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: conDatos(() => ({ error: { status: 401, responseJSON: { message: 'No autorizado' } } }))
    });
    sesion.ejecutarReady();
    await drenar();
    await sesion.ventana.Offline.sincronizar();
    await drenar();
    assert.match(sesion.texto('#offlineAlerta'), /sesión venció/);
    assert.equal(sesion.clases('#offlineAlerta').has('alert-warning'), true);
    assert.equal(sesion.leerJson(core.CLAVE_COLA)[0].estado, 'pendiente');

    let peticion = 0;
    const parcial = entornoConCache({
      cola: [
        itemBase({ claveIdempotencia: 'ok', payload: { claveIdempotencia: 'ok' } }),
        itemBase({ claveIdempotencia: 'net', payload: { claveIdempotencia: 'net' } })
      ],
      onAjax: conDatos(() => {
        peticion += 1;
        if (peticion === 1) return { ok: { success: true }, xhr: { status: 200 } };
        return { error: { status: 500 } };
      })
    });
    parcial.ejecutarReady();
    await drenar();
    await parcial.ventana.Offline.sincronizar();
    await drenar();
    assert.match(parcial.texto('#offlineAlerta'), /servidor no está disponible.*Se sincronizaron 1 operaciones/);
    assert.equal(parcial.clases('#offlineAlerta').has('alert-warning'), true);
    assert.equal(parcial.leerJson(core.CLAVE_COLA).length, 1);

    const caida = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'net', payload: { claveIdempotencia: 'net' } })],
      onAjax: conDatos(() => ({ error: {} }))
    });
    caida.ejecutarReady();
    await drenar();
    await caida.ventana.Offline.sincronizar();
    await drenar();
    assert.match(caida.texto('#offlineAlerta'), /No hay conexión/);
    assert.equal(caida.leerJson(core.CLAVE_COLA).length, 1);
  });

  it('no pisa un item encolado durante una sincronización en vuelo', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'vieja', payload: { claveIdempotencia: 'vieja' } })],
      onAjax: conDatos(() => ({ pendiente: true }))
    });
    env.ejecutarReady();
    await drenar();
    prepararSiembra(env);

    const syncPromesa = env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(env.state.ajaxPendientes.length, 1);
    assert.equal(env.estado('#btnOfflineSincronizar').props.disabled, true);

    // Encolar mientras el POST está en vuelo.
    await env.ventana.Offline.encolar();
    const colaDurante = env.leerJson(core.CLAVE_COLA);
    assert.equal(colaDurante.length, 2);

    env.resolverPendiente(0, { ok: { success: true }, xhr: { status: 200 } });
    await syncPromesa;
    await drenar();

    const colaFinal = env.leerJson(core.CLAVE_COLA);
    assert.equal(colaFinal.length, 1);
    assert.notEqual(colaFinal[0].claveIdempotencia, 'vieja');
    assert.equal(env.hijos('#offlineColaBody').length, 1);
    assert.equal(env.texto('#offlineContadorPendientes'), '1 pendiente');
    assert.equal(env.estado('#btnOfflineSincronizar').props.disabled, false);
    assert.equal(env.texto('#offlineAlerta'), 'Se sincronizó 1 operación.');
  });

  it('evita sincronizaciones concurrentes y captura errores inesperados', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: conDatos(() => ({ ok: { success: true }, xhr: { status: 200 } }))
    });
    env.ejecutarReady();
    await drenar();
    const primera = env.ventana.Offline.sincronizar();
    const segunda = env.ventana.Offline.sincronizar();
    await Promise.all([primera, segunda]);
    await drenar();
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, 1);

    const coreRoto = Object.assign({}, core, {
      sincronizarCola: () => Promise.reject(new Error('boom'))
    });
    const roto = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: conDatos(() => ({ ok: { success: true }, xhr: { status: 200 } }))
    });
    roto.ejecutarReady();
    await drenar();
    roto.ventana.OfflineCore = coreRoto;
    await roto.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(roto.texto('#offlineAlerta'), 'No se pudo completar la sincronización.');
    assert.equal(roto.leerJson(core.CLAVE_COLA).length, 1);
    assert.equal(roto.estado('#btnOfflineSincronizar').props.disabled, false);
  });

  it('dispara sincronización al volver online y actualiza estado sin conexión', async () => {
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })],
      onAjax: conDatos(() => ({ ok: { success: true }, xhr: { status: 200 } }))
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.texto('#offlineEstadoConexion'), 'Sin conexión');

    env.ventana.navigator.onLine = false;
    env.dispararVentana('offline');
    assert.equal(env.texto('#offlineEstadoConexion'), 'Sin conexión');

    env.ventana.navigator.onLine = true;
    env.dispararVentana('online');
    await drenar();
    assert.equal(env.texto('#offlineEstadoConexion'), 'En línea');
    assert.equal(env.leerJson(core.CLAVE_COLA).length, 0);
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, 1);

    env.dispararVentana('online');
    await drenar();
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, 1);
  });

  it('sincroniza con cola vacía tras el refresco y muestra aviso informativo', async () => {
    const env = entornoConCache({
      cola: [itemBase({ claveIdempotencia: 'a', payload: { claveIdempotencia: 'a' } })]
    });
    env.ejecutarReady();
    await drenar();
    env.ventana.localStorage.setItem(core.CLAVE_COLA, '[]');
    await env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(env.texto('#offlineAlerta'), 'No hay operaciones pendientes para sincronizar.');
    assert.equal(env.clases('#offlineAlerta').has('alert-info'), true);
    assert.equal(env.opcionesAjax('/Actividad/CrearLabor').length, 0);
  });

  it('maneja clicks de Sincronizar y Limpiar, contador plural y grupo sin data-tipos', async () => {
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [
        itemBase({ claveIdempotencia: 'e1', estado: 'error', error: 'x' }),
        itemBase({ claveIdempotencia: 'e2', estado: 'error', error: 'y' })
      ]
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.texto('#offlineContadorPendientes'), '0 pendientes · 2 errores');

    env.grupos[0].attrs['data-tipos'] = undefined;
    env.valor('#offlineTipoOperacion', 'siembra');
    env.disparar('#offlineTipoOperacion', 'change');
    assert.equal(env.grupos[0].clases.has('d-none'), true);
    env.valor('#offlineTipoOperacion', '');
    assert.equal(plano(env.ventana.Offline.recolectarFormulario()).idLote, '');

    env.disparar('#btnOfflineSincronizar', 'click');
    await drenar();
    assert.equal(env.texto('#offlineAlerta'), 'No hay pendientes nuevos para sincronizar; revisá los errores de la cola.');
    env.state.confirmResultado = true;
    env.disparar('#btnOfflineLimpiar', 'click');
    await drenar();
    assert.equal(env.texto('#offlineAlerta'), 'Se limpió la cola de pendientes.');
    assert.deepEqual(env.leerJson(core.CLAVE_COLA), []);
  });

  it('limpia memoria ante evento storage de logout externo y tolera sin addEventListener', async () => {
    const env = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'a' })]
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.clases('#offlineFormCard').has('d-none'), false);

    // Eventos irrelevantes no limpian.
    env.dispararStorage({ key: 'otra-clave', newValue: null });
    env.dispararStorage({ key: 'agroform-offline.bootstrap', newValue: 'algo' });
    env.dispararStorage(null);
    assert.equal(env.clases('#offlineFormCard').has('d-none'), false);

    env.dispararStorage({ key: 'agroform-offline.bootstrap', newValue: null });
    assert.equal(env.clases('#offlineFormCard').has('d-none'), true);
    assert.match(env.texto('#offlineSinDatosTexto'), /Los datos offline se borraron/);
    assert.equal(env.hijos('#offlineColaBody').length, 0);

    const clear = entornoConCache({
      navigator: { onLine: false },
      cola: [itemBase({ claveIdempotencia: 'b' })]
    });
    clear.ejecutarReady();
    await drenar();
    clear.dispararStorage({ key: null, newValue: null });
    assert.equal(clear.clases('#offlineFormCard').has('d-none'), true);

    const sinListener = entornoConCache({ navigator: { onLine: false }, sinAddEventListener: true });
    sinListener.ejecutarReady();
    await drenar();
    assert.equal(sinListener.clases('#offlineFormCard').has('d-none'), false);
  });
});

describe('offline.js: IndexedDB y fallback', () => {
  it('persiste bootstrap y cola en IndexedDB y los reutiliza sin conexión', async () => {
    const fake = crearIndexedDBFake();
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk(undefined, 'token-idb') });
    env.ejecutarReady();
    await drenar();

    assert.deepEqual(fake.state.createdStores, ['estado']);
    const store = fake.state.stores.get('estado');
    assert.equal(store.get(core.CLAVE_BOOTSTRAP).idLicencia, 5);
    assert.deepEqual(store.get(CLAVE_IDENTIDAD_OFFLINE), { idLicencia: 5, idUsuario: 9, idCampania: 3 });
    assert.equal(JSON.stringify(store.get(core.CLAVE_BOOTSTRAP)).includes('token-idb'), false);
    assert.equal(JSON.stringify(store.get(CLAVE_IDENTIDAD_OFFLINE)).includes('token-idb'), false);
    assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP), null);

    prepararSiembra(env);
    await env.ventana.Offline.encolar();
    await drenar();
    assert.equal(store.get(core.CLAVE_COLA).length, 1);
    assert.equal(JSON.stringify(store.get(core.CLAVE_COLA)).includes('token-idb'), false);

    const offline = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline({ idLicencia: 5, idUsuario: 9, idCampania: 3 })
    });
    offline.ejecutarReady();
    await drenar();
    assert.equal(fake.state.openCalls, 2);
    assert.equal(fake.state.createdStores.length, 1, 'no debe recrear la tienda existente');
    assert.equal(offline.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(offline.hijos('#offlineColaBody').length, 1);

    offline.state.onAjax = () => datosOk(bootstrapBase({ idUsuario: 10 }));
    offline.ventana.navigator.onLine = true;
    await offline.ventana.Offline.cargarDatos(core.normalizarBootstrap(bootstrapBase()));
    await drenar();
    assert.equal(store.get(core.CLAVE_BOOTSTRAP).idUsuario, 10);
    assert.equal(store.get(CLAVE_IDENTIDAD_OFFLINE).idUsuario, 10);
    assert.deepEqual(store.get(core.CLAVE_COLA), []);
  });

  it('cae a localStorage si IndexedDB falla al abrir, leer o escribir', async () => {
    for (const usarError of [false, true]) {
      const abrir = crearIndexedDBFake({ failOpen: true, usarError });
      const env = crearEntorno({ indexedDB: abrir.indexedDB, onAjax: () => datosOk() });
      env.ejecutarReady();
      await drenar();
      assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
      assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 5);
    }

    for (const usarError of [false, true]) {
      const lectura = crearIndexedDBFake({ failRead: true, usarError });
      const cache7 = core.normalizarBootstrap(bootstrapBase({ idLicencia: 7 }));
      const env = crearEntorno({
        indexedDB: lectura.indexedDB,
        localStorageOpciones: {
          inicial: {
            [core.CLAVE_BOOTSTRAP]: JSON.stringify(cache7),
            [CLAVE_IDENTIDAD_OFFLINE]: JSON.stringify(core.identidadDe(cache7))
          }
        },
        navigator: { onLine: false },
        cookie: cookieOffline(cache7)
      });
      env.ejecutarReady();
      await drenar();
      assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 7);
      assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
    }

    for (const variante of [{ failWrite: true }, { abortWrite: true }]) {
      for (const usarError of [false, true]) {
        const escritura = crearIndexedDBFake({ ...variante, usarError });
        const env = crearEntorno({ indexedDB: escritura.indexedDB, onAjax: () => datosOk() });
        env.ejecutarReady();
        await drenar();
        assert.equal(env.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 5);
        assert.equal(env.leerJson(CLAVE_IDENTIDAD_OFFLINE).idLicencia, 5);
        assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
      }
    }

    const sinOpen = crearEntorno({ indexedDB: {}, onAjax: () => datosOk() });
    sinOpen.ejecutarReady();
    await drenar();
    assert.equal(sinOpen.leerJson(core.CLAVE_BOOTSTRAP).idLicencia, 5);
  });

  it('usa transacción readwrite para mutar la cola y cae a localStorage ante fallas', async () => {
    const fake = crearIndexedDBFake();
    const fijo = itemBase({ claveIdempotencia: 'dup', payload: { claveIdempotencia: 'dup' } });
    const coreFijo = Object.assign({}, core, {
      construirItemCola: () => ({ valido: true, errores: [], item: fijo })
    });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk(), core: coreFijo });
    env.ejecutarReady();
    await drenar();
    prepararSiembra(env);
    await env.ventana.Offline.encolar();
    await env.ventana.Offline.encolar();
    assert.equal(env.texto('#offlineAlerta'), 'La operación ya estaba en la cola.');
    assert.equal(fake.state.stores.get('estado').get(core.CLAVE_COLA).length, 1);

    for (const variante of [{ failRead: true }, { failWrite: true }, { abortWrite: true }]) {
      for (const usarError of [false, true]) {
        const fakeError = crearIndexedDBFake({ ...variante, usarError });
        const envError = crearEntorno({ indexedDB: fakeError.indexedDB, onAjax: () => datosOk() });
        envError.ejecutarReady();
        await drenar();
        prepararSiembra(envError);
        await envError.ventana.Offline.encolar();
        await drenar();
        assert.equal(envError.leerJson(core.CLAVE_COLA).length, 1, JSON.stringify({ variante, usarError }));
        assert.equal(envError.texto('#offlineAlerta'), 'Operación guardada en la cola. Se sincronizará al recuperar la conexión.');
      }
    }
  });

  it('no pierde ítems con dos pestañas encolando concurrentemente (IndexedDB y Web Locks)', async () => {
    const fake = crearIndexedDBFake();
    const tabA = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    const tabB = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    tabA.ejecutarReady();
    tabB.ejecutarReady();
    await drenar(20);
    prepararSiembra(tabA, { observacion: 'A' });
    prepararSiembra(tabB, { observacion: 'B' });
    await Promise.all([
      tabA.ventana.Offline.encolar(),
      tabB.ventana.Offline.encolar()
    ]);
    await drenar(20);
    const cola = fake.state.stores.get('estado').get(core.CLAVE_COLA);
    assert.equal(cola.length, 2);
    assert.deepEqual(cola.map((i) => i.payload.observacion).sort(), ['A', 'B']);

    let cadena = Promise.resolve();
    const locks = {
      request(nombre, fn) {
        const resultado = cadena.then(() => fn());
        cadena = resultado.then(() => {}, () => {});
        return resultado;
      }
    };
    const storage = crearLocalStorage();
    const nav = { onLine: true, locks };
    const localA = crearEntorno({ localStorage: storage, navigator: nav, onAjax: () => datosOk() });
    const localB = crearEntorno({ localStorage: storage, navigator: nav, onAjax: () => datosOk() });
    localA.ejecutarReady();
    localB.ejecutarReady();
    await drenar();
    prepararSiembra(localA, { observacion: 'LA' });
    prepararSiembra(localB, { observacion: 'LB' });
    await Promise.all([
      localA.ventana.Offline.encolar(),
      localB.ventana.Offline.encolar()
    ]);
    await drenar();
    const colaLocal = JSON.parse(storage.getItem(core.CLAVE_COLA));
    assert.equal(colaLocal.length, 2);
    assert.deepEqual(colaLocal.map((i) => i.payload.observacion).sort(), ['LA', 'LB']);

    const sinRequest = crearEntorno({
      navigator: { onLine: true, locks: {} },
      onAjax: () => datosOk()
    });
    sinRequest.ejecutarReady();
    await drenar();
    prepararSiembra(sinRequest);
    await sinRequest.ventana.Offline.encolar();
    assert.equal(sinRequest.leerJson(core.CLAVE_COLA).length, 1);
  });

  it('relogin simulado: tras logout no hay datos de la sesión anterior y se carga la identidad nueva', async () => {
    const fake = crearIndexedDBFake();
    const envViejo = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    envViejo.ejecutarReady();
    await drenar();
    prepararSiembra(envViejo);
    await envViejo.ventana.Offline.encolar();
    await drenar();
    assert.equal(fake.state.stores.get('estado').get(core.CLAVE_COLA).length, 1);

    // Simula la limpieza de logout/relogin: se borra la base y luego entra otra identidad.
    fake.state.stores.clear();
    const nuevo = crearEntorno({
      indexedDB: fake.indexedDB,
      onAjax: () => datosOk(bootstrapBase({ idUsuario: 42, idCampania: 9, campania: { id: 9, nombre: 'Nueva', estado: 'Planificada' } }))
    });
    nuevo.ejecutarReady();
    await drenar(20);
    assert.equal(nuevo.hijos('#offlineColaBody').length, 0);
    assert.equal(nuevo.leerJson(core.CLAVE_BOOTSTRAP), null);
    const store = fake.state.stores.get('estado');
    assert.equal(store.get(core.CLAVE_BOOTSTRAP).idUsuario, 42);
    assert.equal(store.get(core.CLAVE_BOOTSTRAP).idCampania, 9);
    assert.equal(store.get(core.CLAVE_COLA), undefined);
    assert.deepEqual(store.get(CLAVE_IDENTIDAD_OFFLINE), { idLicencia: 5, idUsuario: 42, idCampania: 9 });
  });

  it('tolera resultados nulos en IndexedDB y usa delete al escribir null', async () => {
    const stores = new Map();
    stores.set('estado', new Map([[core.CLAVE_BOOTSTRAP, null]]));
    const fake = crearIndexedDBFake({ stores });
    const env = crearEntorno({ indexedDB: fake.indexedDB, navigator: { onLine: false } });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.clases('#offlineFormCard').has('d-none'), true);
    assert.equal(env.clases('#offlineSinDatos').has('d-none'), false);

    const fake2 = crearIndexedDBFake();
    const env2 = crearEntorno({ indexedDB: fake2.indexedDB, onAjax: () => datosOk() });
    env2.ejecutarReady();
    await drenar();
    const store = fake2.state.stores.get('estado');
    assert.ok(store.has(core.CLAVE_BOOTSTRAP));
    assert.ok(store.has(CLAVE_IDENTIDAD_OFFLINE));
    env2.state.onAjax = () => datosOk(bootstrapBase({ idLicencia: 9 }));
    await env2.ventana.Offline.cargarDatos(core.normalizarBootstrap(bootstrapBase()));
    await drenar();
    const nuevo = store.get(core.CLAVE_BOOTSTRAP);
    assert.equal(nuevo.idLicencia, 9);
    assert.equal(store.get(CLAVE_IDENTIDAD_OFFLINE).idLicencia, 9);
  });
});

function recienteView(overrides = {}) {
  return {
    tipo: 'siembra',
    id: 77,
    idTipoActividad: 2,
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    fecha: '2026-12-22',
    costo: 100,
    esDolar: false,
    observacion: 'Observación original',
    idLote: 10,
    idCultivo: 7,
    idCicloCultivo: 44,
    tipoGasto: null,
    idAdjunto: 555,
    datosEspecificos: {
      costo: 100,
      esDolar: false,
      idCultivo: 7,
      superficie: 12,
      idUnidadSuperficie: 31,
      densidad: 80,
      idUnidadDensidad: 1,
      idMetodoSiembra: 1
    },
    ...overrides
  };
}

function depsFotoBasicos(tamanoBlob = 5000) {
  const lienzos = [];
  return {
    lienzos,
    deps: {
      cargarImagen: () => ({ ancho: 4000, alto: 3000, imagen: { id: 'img' } }),
      crearLienzo: (ancho, alto, imagen) => {
        const lienzo = { ancho, alto, imagen };
        lienzos.push(lienzo);
        return lienzo;
      },
      blobDesdeLienzo: () => Promise.resolve({ size: tamanoBlob, type: 'image/jpeg' })
    }
  };
}

function archivoFoto(overrides = {}) {
  return { name: 'foto campo.JPG', type: 'image/jpeg', size: 20000, ...overrides };
}

function compresionFotoDiferida(tamanoBlob = 5000) {
  let resolver;
  let rechazar;
  const promesa = new Promise((resolve, reject) => {
    resolver = resolve;
    rechazar = reject;
  });
  return {
    resolver,
    rechazar,
    deps: {
      cargarImagen: () => promesa,
      crearLienzo: (ancho, alto, imagen) => ({ ancho, alto, imagen }),
      blobDesdeLienzo: () => Promise.resolve({ size: tamanoBlob, type: 'image/jpeg' })
    }
  };
}

describe('offline.js: compresión y vista previa de foto', () => {
  it('valida archivo de foto y calcula compresión con calidad/dimensiones', async () => {
    const entorno = crearEntorno({ navigator: { onLine: false } });
    const offline = entorno.ventana.Offline;
    assert.equal(offline.validarArchivoFoto(null).valido, false);
    assert.equal(offline.validarArchivoFoto({ type: 'application/pdf', size: 10 }).valido, false);
    assert.equal(offline.validarArchivoFoto({ type: 'image/png', size: 0 }).valido, false);
    assert.equal(offline.validarArchivoFoto({ type: 'image/png', size: 10 }).valido, true);

    const simple = depsFotoBasicos(250000);
    const resultado = await offline.comprimirFoto(archivoFoto({ name: '../foto campo.PNG' }), simple.deps);
    assert.deepEqual(resultado.adjunto, {
      nombreArchivo: 'foto campo.jpg',
      contentType: 'image/jpeg',
      tamanoBytes: 250000
    });
    assert.equal(simple.lienzos.length, 1);
    assert.deepEqual({ ancho: simple.lienzos[0].ancho, alto: simple.lienzos[0].alto }, { ancho: 1280, alto: 960 });

    let llamadas = 0;
    const tamaños = [400000, 350000, 300000];
    const depsGrande = {
      cargarImagen: () => ({ ancho: 4000, alto: 3000, imagen: {} }),
      crearLienzo: (ancho, alto) => ({ ancho, alto }),
      blobDesdeLienzo: () => {
        const tamano = tamaños[Math.min(llamadas, tamaños.length - 1)];
        llamadas += 1;
        return Promise.resolve({ size: tamano, type: 'image/jpeg' });
      }
    };
    const ajustado = await offline.comprimirFoto(archivoFoto({ name: 'grande.jpg' }), depsGrande);
    assert.equal(llamadas, 3);
    assert.equal(ajustado.blob.size, 300000);
    assert.equal(ajustado.adjunto.tamanoBytes, 300000);

    const lienzosEscala = [];
    let intentoEscala = 0;
    const depsEscala = {
      cargarImagen: () => ({ width: 4000, height: 3000 }),
      crearLienzo: (ancho, alto) => {
        const lienzo = { ancho, alto };
        lienzosEscala.push(lienzo);
        return lienzo;
      },
      blobDesdeLienzo: (lienzo) => {
        intentoEscala += 1;
        const tamano = lienzo.ancho <= 1024 ? 120000 : 400000;
        return Promise.resolve({ size: tamano, type: 'image/jpeg' });
      }
    };
    const reducido = await offline.comprimirFoto(archivoFoto({ name: 'redux.jpg' }), depsEscala);
    assert.ok(intentoEscala > 5);
    assert.ok(lienzosEscala.some((l) => l.ancho <= 1024));
    assert.equal(reducido.adjunto.tamanoBytes, 120000);

    let intentos = 0;
    const depsImposible = {
      cargarImagen: () => ({ ancho: 4000, alto: 3000 }),
      crearLienzo: () => ({}),
      blobDesdeLienzo: () => {
        intentos += 1;
        return Promise.resolve({ size: 400000, type: 'image/jpeg' });
      }
    };
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), depsImposible),
      /300 KB/
    );
    assert.equal(intentos, 24);

    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto({ type: 'text/plain' }), {}),
      /no es una imagen/
    );
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), { cargarImagen: () => Promise.reject(new Error('rota')) }),
      /rota|leer/
    );
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), { cargarImagen: () => ({ ancho: 0, alto: 0 }) }),
      /leer/
    );
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), {}),
      /procesar/
    );
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), {
        cargarImagen: () => ({ ancho: 100, alto: 100 }),
        crearLienzo: () => { throw new Error('sin canvas'); }
      }),
      /sin canvas/
    );
    await assert.rejects(
      () => offline.comprimirFoto(archivoFoto(), {
        cargarImagen: () => ({ ancho: 100, alto: 100 }),
        crearLienzo: () => ({}),
        blobDesdeLienzo: () => Promise.resolve({ size: 0 })
      }),
      /comprimir/
    );
  });

  it('muestra preview al seleccionar foto, guarda el blob al encolar y conserva adjunto al editar', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    env.ejecutarReady();
    await drenar();
    env.ventana.URL = {
      createObjectURL: (blob) => 'blob:preview-' + blob.size,
      revokeObjectURL: () => {}
    };

    const blob = { size: 5000, type: 'image/jpeg' };
    const deps = depsFotoBasicos(5000);
    const resultado = await env.ventana.Offline.seleccionarFoto(archivoFoto(), deps.deps);
    assert.equal(resultado.adjunto.nombreArchivo, 'foto campo.jpg');
    assert.equal(resultado.adjunto.tamanoBytes, 5000);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), false);
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, 'blob:preview-5000');
    assert.match(env.texto('#offlineFotoInfo'), /foto campo\.jpg · 5 KB/);

    prepararSiembra(env, { observacion: 'Con foto' });
    await env.ventana.Offline.encolar();
    await drenar();
    const store = fake.state.stores.get('estado');
    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.deepEqual(cola[0].adjunto, {
      nombreArchivo: 'foto campo.jpg',
      contentType: 'image/jpeg',
      tamanoBytes: 5000
    });
    assert.deepEqual(store.get(core.claveAdjunto(cola[0].claveIdempotencia)), blob);
    assert.equal(env.texto('#offlineAlerta'), 'Operación guardada en la cola con foto. Se sincronizará al recuperar la conexión.');
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
    assert.equal(env.valor('#offlineFoto'), '');

    // Editar item crear pendiente conserva clave y adjunto si no se elige foto nueva.
    const editado = await env.ventana.Offline.editarItemCola(cola[0].claveIdempotencia);
    assert.equal(editado, true);
    assert.equal(env.texto('#offlineFormTitulo'), 'Editar operación pendiente');
    assert.equal(env.texto('#btnOfflineEncolar'), 'Guardar cambios en cola');
    assert.equal(env.clases('#btnOfflineCancelarEdicion').has('d-none'), false);
    assert.equal(env.valor('#offlineLote'), '10');
    assert.equal(env.valor('#offlineCultivo'), '7');
    assert.match(env.texto('#offlineFotoInfo'), /foto campo\.jpg/);
    env.valor('#offlineObservacion', 'Observación editada');
    env.valor('#offlineCosto', '250');
    await env.ventana.Offline.encolar();
    await drenar();
    const trasEditar = store.get(core.CLAVE_COLA);
    assert.equal(trasEditar.length, 1);
    assert.equal(trasEditar[0].claveIdempotencia, cola[0].claveIdempotencia);
    assert.equal(trasEditar[0].payload.observacion, 'Observación editada');
    assert.equal(trasEditar[0].payload.datosEspecificos.costo, 250);
    assert.deepEqual(trasEditar[0].adjunto, cola[0].adjunto);
    assert.deepEqual(store.get(core.claveAdjunto(cola[0].claveIdempotencia)), blob);
    assert.equal(env.texto('#offlineAlerta'), 'Cambios guardados en la cola.');
    assert.equal(env.texto('#offlineFormTitulo'), 'Nueva operación');

    // Quitar foto en edición elimina el blob y el adjunto.
    await env.ventana.Offline.editarItemCola(cola[0].claveIdempotencia);
    env.disparar('#btnOfflineQuitarFoto', 'click');
    await env.ventana.Offline.encolar();
    await drenar();
    const sinFoto = store.get(core.CLAVE_COLA);
    assert.equal(sinFoto[0].adjunto, null);
    assert.equal(store.has(core.claveAdjunto(cola[0].claveIdempotencia)), false);
  });

  it('rechaza foto inválida con aviso claro y cancelar edición restaura el formulario', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    env.ejecutarReady();
    await drenar();

    const resultado = await env.ventana.Offline.seleccionarFoto({ name: 'x.txt', type: 'text/plain', size: 10 }, {});
    assert.equal(resultado, null);
    assert.equal(env.clases('#offlineAlerta').has('alert-danger'), true);
    assert.match(env.texto('#offlineAlerta'), /no es una imagen/);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);

    prepararSiembra(env);
    await env.ventana.Offline.encolar();
    await drenar();
    const clave = fake.state.stores.get('estado').get(core.CLAVE_COLA)[0].claveIdempotencia;
    await env.ventana.Offline.editarItemCola(clave);
    assert.equal(env.clases('#btnOfflineCancelarEdicion').has('d-none'), false);
    env.ventana.Offline.cancelarEdicion();
    await drenar();
    assert.equal(env.texto('#offlineFormTitulo'), 'Nueva operación');
    assert.equal(env.clases('#btnOfflineCancelarEdicion').has('d-none'), true);
    assert.equal(env.valor('#offlineObservacion'), '');
    assert.equal(env.valor('#offlineCosto'), '');
    assert.equal(env.valor('#offlineLote'), '');
    assert.equal(fake.state.stores.get('estado').get(core.CLAVE_COLA).length, 1);
  });

  it('descarta una compresión pendiente al cancelar edición o reiniciar modo nuevo', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    env.ejecutarReady();
    await drenar();
    env.ventana.URL = {
      createObjectURL: (blob) => 'blob:preview-' + blob.size,
      revokeObjectURL: () => {}
    };

    const diferida = compresionFotoDiferida();
    const compresion = env.ventana.Offline.seleccionarFoto(
      archivoFoto({ name: 'tardia.jpg' }),
      diferida.deps
    );
    await env.ventana.Offline.cancelarEdicion();
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
    assert.equal(env.valor('#offlineFoto'), '');

    diferida.resolver({ ancho: 4000, alto: 3000, imagen: { id: 'img' } });
    assert.equal(await compresion, null);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, '');
    assert.equal(env.texto('#offlineFotoInfo'), '');

    prepararSiembra(env, { observacion: 'Sin foto tardia' });
    await env.ventana.Offline.encolar();
    await drenar();
    const store = fake.state.stores.get('estado');
    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].adjunto, null);
    assert.equal(store.has(core.claveAdjunto(cola[0].claveIdempotencia)), false);

    const nueva = await env.ventana.Offline.seleccionarFoto(
      archivoFoto({ name: 'nueva.jpg' }),
      depsFotoBasicos(3000).deps
    );
    assert.ok(nueva);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), false);
  });

  it('ignora el error de una compresión pendiente si se canceló la edición', async () => {
    const env = crearEntorno({ onAjax: () => datosOk() });
    env.ejecutarReady();
    await drenar();

    const diferida = compresionFotoDiferida();
    const compresion = env.ventana.Offline.seleccionarFoto(archivoFoto(), diferida.deps);
    await env.ventana.Offline.cancelarEdicion();
    diferida.rechazar(new Error('No se pudo comprimir tarde.'));
    assert.equal(await compresion, null);
    assert.equal(env.texto('#offlineAlerta'), '');
    assert.equal(env.clases('#offlineAlerta').has('d-none'), true);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
  });

  it('editar otro reciente con foto existente descarta una compresión pendiente previa', async () => {
    const bootstrap = bootstrapBase({
      operacionesRecientes: [
        recienteView({ id: 77, idAdjunto: 555 }),
        recienteView({
          id: 78,
          idAdjunto: 556,
          fecha: '2026-12-23',
          etiqueta: 'Siembra · Lote 1 · 2026-12-23'
        })
      ]
    });
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk(bootstrap) });
    env.ejecutarReady();
    await drenar();
    env.ventana.URL = {
      createObjectURL: (blob) => 'blob:preview-' + blob.size,
      revokeObjectURL: () => {}
    };

    await env.ventana.Offline.editarReciente('siembra', 77);
    assert.equal(env.estado('#offlineFotoActual').attrs.href, '/Adjunto/Descargar/555');
    assert.equal(env.clases('#offlineFotoActualWrap').has('d-none'), false);

    const diferida = compresionFotoDiferida();
    const compresion = env.ventana.Offline.seleccionarFoto(
      archivoFoto({ name: 'pendiente.jpg' }),
      diferida.deps
    );
    assert.equal(await env.ventana.Offline.editarReciente('siembra', 78), true);
    assert.equal(env.estado('#offlineFotoActual').attrs.href, '/Adjunto/Descargar/556');
    assert.equal(env.clases('#offlineFotoActualWrap').has('d-none'), false);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, '');
    assert.equal(env.texto('#offlineFotoInfo'), '');

    diferida.resolver({ ancho: 4000, alto: 3000, imagen: { id: 'img' } });
    assert.equal(await compresion, null);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), true);
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, '');
    assert.equal(env.texto('#offlineFotoInfo'), '');
    assert.equal(env.estado('#offlineFotoActual').attrs.href, '/Adjunto/Descargar/556');
    assert.equal(env.clases('#offlineFotoActualWrap').has('d-none'), false);
    assert.equal(env.texto('#offlineFormTitulo'), 'Editar operación reciente');

    env.valor('#offlineObservacion', 'Editada sin foto pendiente');
    await env.ventana.Offline.encolar();
    await drenar();
    const store = fake.state.stores.get('estado');
    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].idEntidad, 78);
    assert.equal(cola[0].adjunto, null);
    assert.equal(store.has(core.claveAdjunto(cola[0].claveIdempotencia)), false);
  });

  it('editar una operación de la cola descarta una compresión pendiente y conserva su adjunto', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const env = crearEntorno({ indexedDB: fake.indexedDB, onAjax: () => datosOk() });
    env.ejecutarReady();
    await drenar();
    env.ventana.URL = {
      createObjectURL: (blob) => 'blob:preview-' + blob.size,
      revokeObjectURL: () => {}
    };

    const seleccion = await env.ventana.Offline.seleccionarFoto(
      archivoFoto(),
      depsFotoBasicos(5000).deps
    );
    assert.ok(seleccion);
    prepararSiembra(env, { observacion: 'Con foto original' });
    await env.ventana.Offline.encolar();
    await drenar();
    const store = fake.state.stores.get('estado');
    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    const clave = cola[0].claveIdempotencia;
    assert.equal(store.get(core.claveAdjunto(clave)).size, 5000);

    const diferida = compresionFotoDiferida(4500);
    const compresion = env.ventana.Offline.seleccionarFoto(
      archivoFoto({ name: 'pendiente.jpg' }),
      diferida.deps
    );
    assert.equal(await env.ventana.Offline.editarItemCola(clave), true);
    assert.equal(env.texto('#offlineFormTitulo'), 'Editar operación pendiente');
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), false);
    assert.equal(env.texto('#offlineFotoInfo'), 'foto campo.jpg · 5 KB');
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, '');
    assert.equal(env.clases('#offlineFotoPreview').has('d-none'), true);

    diferida.resolver({ ancho: 4000, alto: 3000, imagen: { id: 'img' } });
    assert.equal(await compresion, null);
    assert.equal(env.texto('#offlineFotoInfo'), 'foto campo.jpg · 5 KB');
    assert.equal(env.estado('#offlineFotoPreview').attrs.src, '');
    assert.equal(env.clases('#offlineFotoPreview').has('d-none'), true);
    assert.equal(env.clases('#offlineFotoPreviewWrap').has('d-none'), false);

    env.valor('#offlineObservacion', 'Editada sin foto nueva');
    await env.ventana.Offline.encolar();
    await drenar();
    const tras = store.get(core.CLAVE_COLA);
    assert.equal(tras.length, 1);
    assert.equal(tras[0].claveIdempotencia, clave);
    assert.deepEqual(tras[0].adjunto, cola[0].adjunto);
    assert.equal(store.get(core.claveAdjunto(clave)).size, 5000);
  });
});

describe('offline.js: operaciones recientes, edición y eliminación', () => {
  it('renderiza recientes sin XSS, con foto y acciones, y encola actualización/eliminación sin duplicar', async () => {
    const bootstrap = bootstrapBase({
      operacionesRecientes: [
        recienteView({ etiqueta: '<img src=x onerror=alert(1)> Siembra' }),
        recienteView({
          tipo: 'gasto',
          id: 55,
          idTipoActividad: null,
          etiqueta: 'Gasto · Combustible',
          idLote: null,
          idCultivo: null,
          idCicloCultivo: null,
          tipoGasto: 1,
          idAdjunto: null,
          datosEspecificos: {}
        })
      ]
    });
    const env = entornoConCache({
      bootstrap,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(core.normalizarBootstrap(bootstrap)))
    });
    env.ejecutarReady();
    await drenar();

    const filas = env.hijos('#offlineRecientesBody');
    assert.equal(filas.length, 2);
    assert.ok(textosDe(filas[0]).some((t) => t.includes('<img src=x onerror=alert(1)>')));
    assert.equal(buscarHijos(filas[0], (h) => h.tag === 'img').length, 0);
    const enlaces = buscarHijos(filas[0], (h) => h.tag === 'a');
    assert.equal(enlaces.length, 1);
    assert.equal(enlaces[0].attrs.href, '/Adjunto/Descargar/555');
    assert.equal(enlaces[0].attrs.target, '_blank');
    assert.equal(enlaces[0].attrs.rel, 'noopener');
    assert.equal(textosDe(filas[1]).includes('-'), true);
    assert.deepEqual(
      buscarHijos(filas[0], (h) => h.tag === 'button').map((b) => b.texto),
      ['Editar', 'Eliminar']
    );

    // Editar reciente: precarga todos los campos y el link de foto actual.
    await env.ventana.Offline.editarReciente('siembra', 77);
    assert.equal(env.texto('#offlineFormTitulo'), 'Editar operación reciente');
    assert.equal(env.texto('#btnOfflineEncolar'), 'Guardar actualización en cola');
    assert.equal(env.valor('#offlineTipoOperacion'), 'siembra');
    assert.equal(env.valor('#offlineFecha'), '2026-12-22');
    assert.equal(env.valor('#offlineLote'), '10');
    assert.equal(env.valor('#offlineCultivo'), '7');
    assert.equal(env.valor('#offlineCosto'), '100');
    assert.equal(env.valor('#offlineObservacion'), 'Observación original');
    assert.equal(env.valor('#offlineSiembraSuperficie'), '12');
    assert.equal(env.valor('#offlineSiembraDensidad'), '80');
    assert.equal(env.valor('#offlineSiembraMetodo'), '1');
    assert.equal(env.valor('#offlineUnidadSuperficieId'), '31');
    assert.equal(env.clases('#offlineFotoActualWrap').has('d-none'), false);
    assert.equal(env.estado('#offlineFotoActual').attrs.href, '/Adjunto/Descargar/555');

    env.valor('#offlineObservacion', 'Actualizada offline');
    env.valor('#offlineCosto', '125.5');
    await env.ventana.Offline.encolar();
    await drenar();
    let cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].idEntidad, 77);
    assert.equal(cola[0].idTipoActividad, 2);
    assert.equal(cola[0].estado, 'pendiente');
    assert.equal(cola[0].payload.idLabor, 77);
    assert.equal(cola[0].payload.idLote, 10);
    assert.equal(cola[0].payload.observacion, 'Actualizada offline');
    assert.equal(cola[0].payload.idCicloCultivo, 44);
    assert.equal(cola[0].payload.datosEspecificos.costo, 125.5);
    assert.equal(cola[0].payload.datosEspecificos.idUnidadSuperficie, 31);
    assert.match(cola[0].payload.claveIdempotencia, /^[0-9a-f-]{36}$/);
    assert.equal(cola[0].claveIdempotencia, cola[0].payload.claveIdempotencia);
    assert.equal(env.texto('#offlineAlerta'), 'Cambios guardados en la cola.');
    assert.equal(env.texto('#offlineFormTitulo'), 'Nueva operación');
    assert.ok(textosDe(env.hijos('#offlineRecientesBody')[0]).includes('Edición pendiente'));

    // Editar el mismo reciente reemplaza la actualización pendiente (no duplica).
    await env.ventana.Offline.editarReciente('siembra', 77);
    env.valor('#offlineObservacion', 'Segunda edición');
    await env.ventana.Offline.encolar();
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].payload.observacion, 'Segunda edición');

    // Editar una actualización pendiente desde la cola.
    const claveUp = cola[0].claveIdempotencia;
    assert.equal(await env.ventana.Offline.editarItemCola(claveUp), true);
    assert.equal(env.texto('#offlineFormTitulo'), 'Editar actualización pendiente');
    assert.equal(env.valor('#offlineObservacion'), 'Segunda edición');
    env.valor('#offlineObservacion', 'Edición desde cola');
    await env.ventana.Offline.encolar();
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].payload.observacion, 'Edición desde cola');

    // Eliminar reciente reemplaza la actualización pendiente y no duplica al repetir.
    env.state.confirmResultado = true;
    await env.ventana.Offline.eliminarReciente('siembra', 77);
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'eliminar');
    assert.equal(cola[0].idEntidad, 77);
    assert.equal(cola[0].idTipoActividad, 2);
    assert.deepEqual(cola[0].payload, {});
    assert.equal(env.texto('#offlineAlerta'), 'Eliminación guardada en la cola. Se sincronizará al recuperar la conexión.');
    assert.ok(textosDe(env.hijos('#offlineRecientesBody')[0]).includes('Eliminación pendiente'));
    const botonesBloqueados = buscarHijos(env.hijos('#offlineRecientesBody')[0], (h) => h.tag === 'button');
    assert.equal(botonesBloqueados.every((b) => b.props.disabled === true), true);

    await env.ventana.Offline.eliminarReciente('siembra', 77);
    await drenar();
    assert.equal(env.leerJson(core.CLAVE_COLA).length, 1);
    assert.equal(env.texto('#offlineAlerta'), 'La operación ya tiene una eliminación pendiente en la cola.');

    // Eliminar gasto reciente arma eliminar con idTipoActividad null.
    await env.ventana.Offline.eliminarReciente('gasto', 55);
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 2);
    const gasto = cola.find((i) => i.tipo === 'gasto');
    assert.equal(gasto.accion, 'eliminar');
    assert.equal(gasto.idEntidad, 55);
    assert.equal(gasto.idTipoActividad, null);
  });

  it('preserva consumo de stock al editar recientes/actualizaciones y lo limpia en una nueva operación', async () => {
    const conStock = recienteView({
      datosEspecificos: {
        ...recienteView().datosEspecificos,
        idProductoStock: 7,
        cantidadProductoStock: 12.5,
        idDepositoStock: 3
      }
    });
    const sinStock = recienteView({
      id: 78,
      fecha: '2026-12-23',
      etiqueta: 'Siembra · Lote 1 · 2026-12-23',
      datosEspecificos: { ...recienteView().datosEspecificos }
    });
    const bootstrap = bootstrapBase({ operacionesRecientes: [conStock, sinStock] });
    const env = entornoConCache({
      bootstrap,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(core.normalizarBootstrap(bootstrap)))
    });
    env.ejecutarReady();
    await drenar();

    await env.ventana.Offline.editarReciente('siembra', 77);
    assert.equal(env.valor('#offlineIdProductoStock'), '7');
    assert.equal(env.valor('#offlineCantidadProductoStock'), '12.5');
    assert.equal(env.valor('#offlineIdDepositoStock'), '3');
    const recolectado = env.ventana.Offline.recolectarFormulario();
    assert.equal(recolectado.idProductoStock, '7');
    assert.equal(recolectado.cantidadProductoStock, '12.5');
    assert.equal(recolectado.idDepositoStock, '3');

    // Un reciente sin stock limpia los hidden para no heredar valores.
    await env.ventana.Offline.editarReciente('siembra', 78);
    assert.equal(env.valor('#offlineIdProductoStock'), '');
    assert.equal(env.valor('#offlineCantidadProductoStock'), '');
    assert.equal(env.valor('#offlineIdDepositoStock'), '');

    await env.ventana.Offline.editarReciente('siembra', 77);
    env.valor('#offlineObservacion', 'Solo observación');
    await env.ventana.Offline.encolar();
    await drenar();
    let cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].payload.observacion, 'Solo observación');
    assert.equal(cola[0].payload.datosEspecificos.idProductoStock, 7);
    assert.equal(cola[0].payload.datosEspecificos.cantidadProductoStock, 12.5);
    assert.equal(cola[0].payload.datosEspecificos.idDepositoStock, 3);
    assert.equal(env.valor('#offlineIdProductoStock'), '');
    assert.equal(env.valor('#offlineCantidadProductoStock'), '');
    assert.equal(env.valor('#offlineIdDepositoStock'), '');

    // Editar la actualización pendiente conserva stock y una nueva alta no lo hereda.
    await env.ventana.Offline.editarItemCola(cola[0].claveIdempotencia);
    assert.equal(env.valor('#offlineIdProductoStock'), '7');
    assert.equal(env.valor('#offlineCantidadProductoStock'), '12.5');
    assert.equal(env.valor('#offlineIdDepositoStock'), '3');
    env.valor('#offlineObservacion', 'Edición desde cola');
    await env.ventana.Offline.encolar();
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].payload.datosEspecificos.idProductoStock, 7);
    assert.equal(cola[0].payload.datosEspecificos.cantidadProductoStock, 12.5);
    assert.equal(cola[0].payload.datosEspecificos.idDepositoStock, 3);

    prepararSiembra(env);
    await env.ventana.Offline.encolar();
    await drenar();
    cola = env.leerJson(core.CLAVE_COLA);
    assert.equal(cola.length, 2);
    const nueva = cola.find((i) => i.accion === 'crear');
    assert.equal('idProductoStock' in nueva.payload.datosEspecificos, false);
    assert.equal('cantidadProductoStock' in nueva.payload.datosEspecificos, false);
    assert.equal('idDepositoStock' in nueva.payload.datosEspecificos, false);
  });

  it('reciente no encontrado o eliminación cancelada no encolan nada', async () => {
    const bootstrap = bootstrapBase({ operacionesRecientes: [recienteView()] });
    const env = entornoConCache({
      bootstrap,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(core.normalizarBootstrap(bootstrap)))
    });
    env.ejecutarReady();
    await drenar();
    env.state.confirmResultado = false;
    await env.ventana.Offline.eliminarReciente('siembra', 77);
    assert.deepEqual(env.leerJson(core.CLAVE_COLA) || [], []);
    await env.ventana.Offline.editarReciente('siembra', 999);
    assert.equal(env.texto('#offlineAlerta'), 'La operación reciente ya no está disponible.');
    await env.ventana.Offline.eliminarReciente('gasto', 999);
    assert.equal(env.texto('#offlineAlerta'), 'La operación reciente ya no está disponible.');
  });

  it('preserva y mueve el adjunto al reemplazar una actualización pendiente', async () => {
    const bootstrap = core.normalizarBootstrap(bootstrapBase({ operacionesRecientes: [recienteView()] }));
    const itemUp = itemBase({
      claveIdempotencia: 'up-foto-old',
      accion: 'actualizar',
      idEntidad: 77,
      idTipoActividad: 2,
      adjunto: { nombreArchivo: 'previa.jpg', contentType: 'image/jpeg', tamanoBytes: 4000 },
      payload: {
        idLabor: 77,
        idLote: 10,
        lotesIds: [10],
        fecha: '2026-12-22',
        tipoIdActividad: 2,
        observacion: 'Vieja',
        idCicloCultivo: 44,
        claveIdempotencia: 'up-foto-old',
        datosEspecificos: { costo: 100, esDolar: false, idCultivo: 7 }
      }
    });
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const estado = fake.state.stores.get('estado') || new Map();
    const blobPrevio = { size: 4000, type: 'image/jpeg' };
    estado.set(core.CLAVE_BOOTSTRAP, bootstrap);
    estado.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(bootstrap));
    estado.set(core.CLAVE_COLA, [itemUp]);
    estado.set(core.claveAdjunto('up-foto-old'), blobPrevio);
    fake.state.stores.set('estado', estado);

    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(bootstrap))
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.hijos('#offlineColaBody').length, 1);

    await env.ventana.Offline.editarReciente('siembra', 77);
    assert.match(env.texto('#offlineFotoInfo'), /previa\.jpg/);
    env.valor('#offlineObservacion', 'Nueva versión');
    await env.ventana.Offline.encolar();
    await drenar();

    const store = fake.state.stores.get('estado');
    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].accion, 'actualizar');
    assert.equal(cola[0].payload.observacion, 'Nueva versión');
    assert.deepEqual(cola[0].adjunto, itemUp.adjunto);
    assert.equal(store.has(core.claveAdjunto('up-foto-old')), false);
    assert.deepEqual(store.get(core.claveAdjunto(cola[0].claveIdempotencia)), blobPrevio);
  });
});

describe('offline.js: sync con foto por XHR/FormData y limpieza de adjuntos', () => {
  function crearFakeXhr() {
    const instancias = [];
    class FakeFormData {
      constructor() {
        this.entradas = [];
      }
      append(nombre, valor, nombreArchivo) {
        this.entradas.push({ nombre, valor, nombreArchivo });
      }
    }
    class FakeXhr {
      constructor() {
        this.headers = {};
        this.openArgs = null;
        this.body = null;
        this.status = 0;
        this.responseText = '';
        this.onload = null;
        this.onerror = null;
        instancias.push(this);
      }
      open(metodo, url, asincrono) {
        this.openArgs = [metodo, url, asincrono];
      }
      setRequestHeader(nombre, valor) {
        this.headers[nombre] = valor;
      }
      send(cuerpo) {
        this.body = cuerpo;
      }
      responder(status, cuerpo) {
        this.status = status;
        this.responseText = cuerpo === null ? '' : JSON.stringify(cuerpo);
        if (typeof this.onload === 'function') {
          this.onload();
        }
      }
    }
    return { instancias, FakeFormData, FakeXhr };
  }

  it('sube la foto tras crear, mantiene el item si falla por red y reintenta sin duplicar create', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const xhr = crearFakeXhr();
    let generacion = 0;
    const creates = [];
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      onAjax: conDatos((opciones) => {
        if (opciones.url === '/Actividad/CrearLabor') {
          creates.push(JSON.parse(opciones.data));
          return { ok: { success: true, object: 88, message: ganchoMensaje(creates.length) }, xhr: { status: 200 } };
        }
        return { ok: { success: true }, xhr: { status: 200 } };
      }, () => `token-${++generacion}`)
    });
    function ganchoMensaje(n) {
      return n > 1 ? 'Operación ya sincronizada.' : 'OK';
    }
    env.ejecutarReady();
    await drenar();
    env.ventana.XMLHttpRequest = xhr.FakeXhr;
    env.ventana.FormData = xhr.FakeFormData;
    env.ventana.URL = { createObjectURL: () => 'blob:preview', revokeObjectURL: () => {} };

    prepararSiembra(env, { observacion: 'Con foto sync' });
    await env.ventana.Offline.seleccionarFoto(archivoFoto(), depsFotoBasicos(5000).deps);
    await env.ventana.Offline.encolar();
    await drenar();
    const store = fake.state.stores.get('estado');
    const clave = store.get(core.CLAVE_COLA)[0].claveIdempotencia;
    assert.deepEqual(store.get(core.claveAdjunto(clave)), { size: 5000, type: 'image/jpeg' });

    const primeraSync = env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(creates.length, 1);
    assert.equal(creates[0].claveIdempotencia, clave);
    assert.equal(xhr.instancias.length, 1);
    const subida1 = xhr.instancias[0];
    assert.deepEqual(subida1.openArgs, ['POST', '/Adjunto/Subir', true]);
    assert.equal(subida1.headers['X-CSRF-TOKEN'], 'token-2');
    assert.equal(subida1.headers['Content-Type'], undefined);
    assert.equal(subida1.headers['content-type'], undefined);
    assert.ok(subida1.body instanceof xhr.FakeFormData);
    const campos = Object.fromEntries(subida1.body.entradas.map((e) => [e.nombre, e.valor]));
    assert.deepEqual(campos.archivo, { size: 5000, type: 'image/jpeg' });
    assert.equal(subida1.body.entradas.find((e) => e.nombre === 'archivo').nombreArchivo, 'foto campo.jpg');
    assert.equal(campos.tipo, 'siembra');
    assert.equal(campos.idEntidad, '88');

    // Falla de red en la foto: no duplica create, conserva item con id y blob.
    subida1.responder(500, { success: false, message: 'Servidor caído' });
    await primeraSync;
    await drenar();
    let cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].estado, 'pendiente');
    assert.equal(cola[0].idEntidad, 88);
    assert.ok(cola[0].adjunto);
    assert.deepEqual(store.get(core.claveAdjunto(clave)), { size: 5000, type: 'image/jpeg' });
    assert.match(env.texto('#offlineAlerta'), /foto adjunta/);
    assert.equal(env.clases('#offlineAlerta').has('alert-warning'), true);
    assert.equal(env.estado('#btnOfflineSincronizar').props.disabled, false);

    // Reintento: repite create con la misma clave y luego sube sólo la foto.
    const segundaSync = env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(creates.length, 2);
    assert.equal(creates[1].claveIdempotencia, clave);
    assert.equal(xhr.instancias.length, 2);
    xhr.instancias[1].responder(200, { success: true, object: { id: 7 }, message: 'OK' });
    await segundaSync;
    await drenar();
    assert.deepEqual(store.get(core.CLAVE_COLA), []);
    assert.equal(store.has(core.claveAdjunto(clave)), false);
    assert.equal(env.texto('#offlineAlerta'), 'Se sincronizó 1 operación.');
    assert.equal(env.clases('#offlineAlerta').has('alert-success'), true);
  });

  it('error 4xx al subir foto marca error claro y permite eliminar/reintentar', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const xhr = crearFakeXhr();
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      onAjax: conDatos((opciones) => {
        if (opciones.url === '/Gasto/Create') {
          return { ok: { success: true, object: { id: 55 } }, xhr: { status: 200 } };
        }
        return { ok: { success: true }, xhr: { status: 200 } };
      }, 'token')
    });
    env.ejecutarReady();
    await drenar();
    env.ventana.XMLHttpRequest = xhr.FakeXhr;
    env.ventana.FormData = xhr.FakeFormData;
    env.ventana.URL = { createObjectURL: () => 'blob:preview', revokeObjectURL: () => {} };
    env.valor('#offlineTipoOperacion', 'gasto');
    env.disparar('#offlineTipoOperacion', 'change');
    env.valor('#offlineGasto', '1');
    env.valor('#offlineCosto', '50');
    env.valor('#offlineFecha', '2026-12-22');
    await env.ventana.Offline.seleccionarFoto(archivoFoto(), depsFotoBasicos(3333).deps);
    await env.ventana.Offline.encolar();
    await drenar();
    const promesa = env.ventana.Offline.sincronizar();
    await drenar();
    xhr.instancias[0].responder(400, { success: false, message: 'La foto no es válida.' });
    await promesa;
    await drenar();
    const cola = fake.state.stores.get('estado').get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    assert.equal(cola[0].estado, 'error');
    assert.equal(cola[0].error, 'La foto no es válida.');
    assert.match(env.texto('#offlineAlerta'), /No se pudieron sincronizar 1 operaciones/);
    assert.ok(textosDe(env.hijos('#offlineColaBody')[0]).includes('La foto no es válida.'));
    const botones = buscarHijos(env.hijos('#offlineColaBody')[0], (h) => h.tag === 'button');
    assert.deepEqual(botones.map((b) => b.texto), ['Reintentar', 'Editar', 'Eliminar']);
  });

  it('al editar un crear con idEntidad guarda una actualización, mueve la foto y sincroniza EditarLabor', async () => {
    const bootstrap = core.normalizarBootstrap(bootstrapBase());
    const item = itemBase({
      claveIdempotencia: 'crear-con-id',
      accion: 'crear',
      idEntidad: 88,
      idTipoActividad: 2,
      etiqueta: 'Siembra · Lote 1 · 2026-12-22',
      fecha: '2026-12-22',
      payload: {
        claveIdempotencia: 'crear-con-id',
        fecha: '2026-12-22',
        lotesIds: [10],
        tipoIdActividad: 2,
        observacion: 'Original',
        datosEspecificos: { costo: 0, esDolar: false, idCultivo: 7 }
      },
      adjunto: { nombreArchivo: 'foto.jpg', contentType: 'image/jpeg', tamanoBytes: 5000 }
    });
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const store = new Map();
    fake.state.stores.set('estado', store);
    const blob = { size: 5000, type: 'image/jpeg' };
    store.set(core.CLAVE_BOOTSTRAP, bootstrap);
    store.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(bootstrap));
    store.set(core.CLAVE_COLA, [item]);
    store.set(core.claveAdjunto('crear-con-id'), blob);

    const xhr = crearFakeXhr();
    const llamadas = [];
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      cookie: cookieOffline(core.identidadDe(bootstrap)),
      onAjax: conDatos((opciones) => {
        llamadas.push({
          url: opciones.url,
          type: opciones.type,
          data: opciones.data ? JSON.parse(opciones.data) : null
        });
        return { ok: { success: true }, xhr: { status: 200 } };
      }, 'tok')
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.hijos('#offlineColaBody').length, 1);
    assert.equal(await env.ventana.Offline.editarItemCola('crear-con-id'), true);
    env.valor('#offlineObservacion', 'Editada con id');
    env.valor('#offlineCosto', '150');
    await env.ventana.Offline.encolar();
    await drenar();

    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    const actualizar = cola[0];
    assert.equal(actualizar.accion, 'actualizar');
    assert.equal(actualizar.idEntidad, 88);
    assert.equal(actualizar.idTipoActividad, 2);
    assert.notEqual(actualizar.claveIdempotencia, 'crear-con-id');
    assert.equal(actualizar.payload.idLabor, 88);
    assert.equal(actualizar.payload.idLote, 10);
    assert.equal(actualizar.payload.idCicloCultivo, 44);
    assert.equal(actualizar.payload.observacion, 'Editada con id');
    assert.equal(actualizar.payload.datosEspecificos.costo, 150);
    assert.equal(actualizar.payload.claveIdempotencia, actualizar.claveIdempotencia);
    assert.deepEqual(actualizar.adjunto, item.adjunto);
    assert.equal(store.has(core.claveAdjunto('crear-con-id')), false);
    assert.deepEqual(store.get(core.claveAdjunto(actualizar.claveIdempotencia)), blob);
    assert.equal(env.texto('#offlineAlerta'), 'Cambios guardados en la cola.');

    env.ventana.XMLHttpRequest = xhr.FakeXhr;
    env.ventana.FormData = xhr.FakeFormData;
    const promesa = env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(llamadas.length, 1);
    assert.equal(llamadas[0].url, '/Actividad/EditarLabor');
    assert.equal(llamadas[0].type, 'POST');
    assert.equal(llamadas[0].data.idLabor, 88);
    assert.equal(llamadas[0].data.idCicloCultivo, 44);
    assert.equal(llamadas.some((l) => l.url === '/Actividad/CrearLabor'), false);
    assert.equal(xhr.instancias.length, 1);
    assert.equal(xhr.instancias[0].openArgs[1], '/Adjunto/Subir');
    assert.equal(xhr.instancias[0].body.entradas.find((e) => e.nombre === 'idEntidad').valor, '88');
    xhr.instancias[0].responder(200, { success: true, object: { id: 1 } });
    await promesa;
    await drenar();
    assert.deepEqual(store.get(core.CLAVE_COLA), []);
    assert.equal(store.has(core.claveAdjunto(actualizar.claveIdempotencia)), false);
    assert.equal(llamadas.some((l) => l.url === '/Actividad/CrearLabor'), false);
  });

  it('al editar un crear de gasto con idEntidad sincroniza Gasto/Update y no Gasto/Create', async () => {
    const bootstrap = core.normalizarBootstrap(bootstrapBase());
    const item = itemBase({
      claveIdempotencia: 'gasto-con-id',
      accion: 'crear',
      tipo: 'gasto',
      idEntidad: 55,
      idTipoActividad: null,
      etiqueta: 'Gasto · Combustible · 2026-12-22',
      fecha: '2026-12-22',
      payload: {
        claveIdempotencia: 'gasto-con-id',
        tipoGasto: 1,
        observacion: 'Original',
        fecha: '2026-12-22',
        costo: 50,
        esDolar: false
      }
    });
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const store = new Map();
    fake.state.stores.set('estado', store);
    store.set(core.CLAVE_BOOTSTRAP, bootstrap);
    store.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(bootstrap));
    store.set(core.CLAVE_COLA, [item]);

    const llamadas = [];
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      cookie: cookieOffline(core.identidadDe(bootstrap)),
      onAjax: conDatos((opciones) => {
        llamadas.push({
          url: opciones.url,
          type: opciones.type,
          data: opciones.data ? JSON.parse(opciones.data) : null
        });
        return { ok: { success: true }, xhr: { status: 200 } };
      }, 'tok')
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(await env.ventana.Offline.editarItemCola('gasto-con-id'), true);
    env.valor('#offlineObservacion', 'Gasto editado');
    env.valor('#offlineCosto', '75');
    await env.ventana.Offline.encolar();
    await drenar();

    const cola = store.get(core.CLAVE_COLA);
    assert.equal(cola.length, 1);
    const actualizar = cola[0];
    assert.equal(actualizar.accion, 'actualizar');
    assert.equal(actualizar.tipo, 'gasto');
    assert.equal(actualizar.idEntidad, 55);
    assert.equal(actualizar.idTipoActividad, null);
    assert.equal(actualizar.payload.id, 55);
    assert.equal(actualizar.payload.observacion, 'Gasto editado');
    assert.equal(actualizar.payload.costo, 75);
    assert.equal('lotesIds' in actualizar.payload, false);

    await env.ventana.Offline.sincronizar();
    await drenar();
    assert.equal(llamadas.length, 1);
    assert.equal(llamadas[0].url, '/Gasto/Update');
    assert.equal(llamadas[0].type, 'PUT');
    assert.equal(llamadas[0].data.id, 55);
    assert.equal(llamadas.some((l) => l.url === '/Gasto/Create'), false);
    assert.deepEqual(store.get(core.CLAVE_COLA), []);
  });

  it('limpia adjuntos al eliminar item, limpiar pendientes y cambiar identidad', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const store = new Map();
    fake.state.stores.set('estado', store);
    const cache = core.normalizarBootstrap(bootstrapBase());
    const item = itemBase({ claveIdempotencia: 'con-adjunto', adjunto: { nombreArchivo: 'f.jpg', contentType: 'image/jpeg', tamanoBytes: 100 } });
    store.set(core.CLAVE_BOOTSTRAP, cache);
    store.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(cache));
    store.set(core.CLAVE_COLA, [item]);
    store.set(core.claveAdjunto('con-adjunto'), { size: 100, type: 'image/jpeg' });

    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(cache))
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.hijos('#offlineColaBody').length, 1);
    env.state.confirmResultado = true;
    await env.ventana.Offline.eliminarItem('con-adjunto');
    await drenar();
    assert.equal(store.has(core.claveAdjunto('con-adjunto')), false);
    assert.deepEqual(store.get(core.CLAVE_COLA), []);

    // limpiarPendientes también borra blobs de todos los items.
    store.set(core.CLAVE_COLA, [item, itemBase({ claveIdempotencia: 'otra' })]);
    store.set(core.claveAdjunto('con-adjunto'), { size: 100, type: 'image/jpeg' });
    store.set(core.claveAdjunto('otra'), { size: 200, type: 'image/jpeg' });
    env.ventana.localStorage.setItem(core.CLAVE_COLA, JSON.stringify([item, itemBase({ claveIdempotencia: 'otra' })]));
    const env2 = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(cache))
    });
    env2.ejecutarReady();
    await drenar();
    env2.state.confirmResultado = true;
    await env2.ventana.Offline.limpiarPendientes();
    await drenar();
    assert.equal(store.has(core.claveAdjunto('con-adjunto')), false);
    assert.equal(store.has(core.claveAdjunto('otra')), false);

    // Cambio de identidad: limpia adjuntos (incluidos huérfanos por prefijo) aunque no estén en la cola.
    store.set(core.CLAVE_COLA, [item]);
    store.set(core.claveAdjunto('con-adjunto'), { size: 100, type: 'image/jpeg' });
    store.set(core.claveAdjunto('huerfano'), { size: 50, type: 'image/jpeg' });
    env2.state.onAjax = () => datosOk(bootstrapBase({ idUsuario: 10 }));
    env2.ventana.navigator.onLine = true;
    await env2.ventana.Offline.cargarDatos(cache);
    await drenar(20);
    assert.equal(store.has(core.claveAdjunto('con-adjunto')), false);
    assert.equal(store.has(core.claveAdjunto('huerfano')), false);
    assert.deepEqual(store.get(core.CLAVE_COLA) || [], []);
  });

  it('usa data URL en localStorage como fallback si no hay IndexedDB y limpia por prefijo', async () => {
    const env = crearEntorno({
      navigator: { onLine: false },
      core,
      cookie: cookieOffline({ idLicencia: 5, idUsuario: 9, idCampania: 3 })
    });
    // Sin datos cargados el Offline igual expone los helpers de adjunto.
    env.ventana.FileReader = class FakeFileReader {
      readAsDataURL(blob) {
        this.result = 'data:image/jpeg;base64,QUJD';
        this.onload();
      }
    };
    env.ventana.atob = () => 'ABC';
    env.ventana.Blob = class FakeBlob {
      constructor(partes, opciones) {
        this.partes = partes;
        this.type = opciones && opciones.type;
        this.size = partes[0] && partes[0].length;
      }
    };
    await env.ventana.Offline.guardarAdjunto('clave-local', { size: 3, type: 'image/jpeg' });
    const claveLocal = core.claveAdjunto('clave-local');
    assert.equal(env.ventana.localStorage.getItem(claveLocal), 'data:image/jpeg;base64,QUJD');
    const recuperado = await env.ventana.Offline.leerAdjunto('clave-local');
    assert.equal(recuperado.type, 'image/jpeg');
    assert.deepEqual(Array.from(recuperado.partes[0]), [65, 66, 67]);
    env.ventana.localStorage.setItem(core.claveAdjunto('huerfano-local'), 'data:image/jpeg;base64,QUJD');
    env.state.confirmResultado = false;
    await env.ventana.Offline.limpiarPendientes();
    // limpiarPendientes pide confirmación; sin confirmación no borra.
    assert.equal(env.ventana.localStorage.getItem(claveLocal), 'data:image/jpeg;base64,QUJD');
    env.state.confirmResultado = true;
    await env.ventana.Offline.limpiarPendientes();
    assert.equal(env.ventana.localStorage.getItem(claveLocal), null);
    assert.equal(env.ventana.localStorage.getItem(core.claveAdjunto('huerfano-local')), null);
  });

  it('tolera fallos de limpieza de adjuntos y ausencia de getAllKeys', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: false });
    const store = new Map();
    fake.state.stores.set('estado', store);
    const cache = core.normalizarBootstrap(bootstrapBase());
    const item = itemBase({ claveIdempotencia: 'k', adjunto: { nombreArchivo: 'f.jpg', contentType: 'image/jpeg', tamanoBytes: 100 } });
    store.set(core.CLAVE_BOOTSTRAP, cache);
    store.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(cache));
    store.set(core.CLAVE_COLA, [item]);
    store.set(core.claveAdjunto('k'), { size: 100, type: 'image/jpeg' });
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(cache))
    });
    env.ejecutarReady();
    await drenar();
    env.state.confirmResultado = true;
    await env.ventana.Offline.limpiarPendientes();
    await drenar();
    assert.equal(store.has(core.claveAdjunto('k')), false);
  });
});

describe('offline.js: limpieza de adjuntos al filtrar la cola por identidad', () => {
  it('al cargar bootstrap de otra identidad sin cachePrevio filtra la cola y borra solo los adjuntos ajenos', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true });
    const store = new Map();
    fake.state.stores.set('estado', store);
    const itemAjeno = itemBase({
      claveIdempotencia: 'ajena',
      idUsuario: 9,
      adjunto: { nombreArchivo: 'ajena.jpg', contentType: 'image/jpeg', tamanoBytes: 100 }
    });
    const itemPropio = itemBase({
      claveIdempotencia: 'propia',
      idUsuario: 10,
      adjunto: { nombreArchivo: 'propia.jpg', contentType: 'image/jpeg', tamanoBytes: 200 }
    });
    store.set(core.CLAVE_COLA, [itemAjeno, itemPropio]);
    store.set(core.claveAdjunto('ajena'), { size: 100, type: 'image/jpeg' });
    store.set(core.claveAdjunto('propia'), { size: 200, type: 'image/jpeg' });

    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      cookie: cookieOffline({ idLicencia: 5, idUsuario: 10, idCampania: 3 }),
      onAjax: () => datosOk(bootstrapBase({ idUsuario: 10 }))
    });
    env.ejecutarReady();
    await drenar();

    assert.equal(env.clases('#offlineFormCard').has('d-none'), false);
    assert.equal(env.hijos('#offlineColaBody').length, 1);
    assert.deepEqual(
      (store.get(core.CLAVE_COLA) || []).map((i) => i.claveIdempotencia),
      ['propia']
    );
    assert.equal(store.has(core.claveAdjunto('ajena')), false);
    assert.deepEqual(store.get(core.claveAdjunto('propia')), { size: 200, type: 'image/jpeg' });
  });

  it('tolera fallos de limpieza de adjuntos sin romper la carga de la cola', async () => {
    const fake = crearIndexedDBFake({ sinClonar: true, soporteGetAllKeys: true, failWrite: false });
    const store = new Map();
    fake.state.stores.set('estado', store);
    const cache = core.normalizarBootstrap(bootstrapBase({ idUsuario: 10 }));
    const itemAjeno = itemBase({ claveIdempotencia: 'ajena', idUsuario: 9 });
    const itemPropio = itemBase({ claveIdempotencia: 'propia', idUsuario: 10 });
    store.set(core.CLAVE_BOOTSTRAP, cache);
    store.set(CLAVE_IDENTIDAD_OFFLINE, core.identidadDe(cache));
    store.set(core.CLAVE_COLA, [itemAjeno, itemPropio]);
    // Clave de adjunto con nombre inválido no rompe el resto del filtrado.
    store.set(core.claveAdjunto('ajena'), { size: 100, type: 'image/jpeg' });
    const env = crearEntorno({
      indexedDB: fake.indexedDB,
      navigator: { onLine: false },
      cookie: cookieOffline(core.identidadDe(cache))
    });
    env.ejecutarReady();
    await drenar();
    assert.equal(env.hijos('#offlineColaBody').length, 1);
    assert.deepEqual(
      (store.get(core.CLAVE_COLA) || []).map((i) => i.claveIdempotencia),
      ['propia']
    );
  });
});

describe('visores de foto en Actividad y Gasto (estático)', () => {
  const RUTA_ACT_VIEW = path.join(RAIZ_WEB, 'Views', 'Actividad', 'Index.cshtml');
  const RUTA_GASTO_VIEW = path.join(RAIZ_WEB, 'Views', 'Gasto', 'Index.cshtml');
  const fuenteActJs = fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'actividad.js'), 'utf8');
  const fuenteGastoJs = fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'gasto.js'), 'utf8');

  it('usa modal Bootstrap 5, AJAX al endpoint y descarga self-host sin fetch', () => {
    for (const ruta of [RUTA_ACT_VIEW, RUTA_GASTO_VIEW]) {
      const vista = fs.readFileSync(ruta, 'utf8');
      assert.match(vista, /id="modalFotoOperacion"/);
      assert.match(vista, /data-bs-dismiss="modal"/);
      assert.match(vista, /id="fotoOperacionImagen"/);
      assert.match(vista, /id="fotoOperacionSinFoto"/);
      assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
    }
    const actView = fs.readFileSync(RUTA_ACT_VIEW, 'utf8');
    assert.match(actView, /btn-foto/);
    assert.match(actView, /data-tipo-actividad="@actividad\.TipoActividad"/);

    for (const fuente of [fuenteActJs, fuenteGastoJs]) {
      assert.doesNotMatch(fuente, /\bfetch\s*\(/);
      assert.match(fuente, /\/Adjunto\/ObtenerPorOperacion/);
      assert.match(fuente, /\/Adjunto\/Descargar\//);
      assert.match(fuente, /bootstrap\.Modal\.getOrCreateInstance/);
      assert.match(fuente, /Sin foto asociada\./);
    }
    assert.match(fuenteActJs, /mapearTipoActividadAdjunto/);
    assert.match(fuenteActJs, /'fertilizacion'/);
    assert.match(fuenteGastoJs, /tipo: 'gasto'/);
  });
});
