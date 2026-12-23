'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_SW_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-sw-core.js');
const RUTA_SW = path.join(RAIZ_WEB, 'wwwroot', 'sw.js');

const EXPORTS_ESPERADOS = [
  'CACHE_ACTUAL',
  'ESTRATEGIAS',
  'HTML_SIN_CONEXION',
  'PRECACHE_ASSETS',
  'PREFIJO_CACHE',
  'RUTA_OFFLINE',
  'VERSION_CACHE',
  'debeCachear',
  'esCachePropia',
  'esCacheVieja',
  'esDatosOffline',
  'esNavegacionOffline',
  'esRecursoEstatico',
  'esRutaPaginaOffline',
  'normalizarRuta',
  'normalizarSolicitud',
  'resolverEstrategia',
  'respuestaCacheable'
];

const core = require(RUTA_SW_CORE);
const fuenteCore = fs.readFileSync(RUTA_SW_CORE, 'utf8');
const fuenteSw = fs.readFileSync(RUTA_SW, 'utf8');

const ORIGEN = 'https://app.rindecampo.test';

function solicitud(url, overrides = {}) {
  return {
    url: url.startsWith('/') ? ORIGEN + url : url,
    method: 'GET',
    mode: 'cors',
    ...overrides
  };
}

function crearEntornoSw(opciones = {}) {
  const handlers = {};
  const cachePut = [];
  const cacheAddAll = [];
  const cacheDeletes = [];
  const cacheKeys = opciones.cacheKeys || [];
  const cacheMatchCalls = [];
  const fetchCalls = [];
  const waitUntilPromises = [];
  const cache = {
    put(req, res) {
      cachePut.push({ req, res });
      return Promise.resolve();
    },
    addAll(assets) {
      cacheAddAll.push(assets);
      return Promise.resolve();
    }
  };
  const caches = {
    open() {
      return Promise.resolve(cache);
    },
    keys() {
      return Promise.resolve(cacheKeys.slice());
    },
    delete(nombre) {
      cacheDeletes.push(nombre);
      return Promise.resolve(true);
    },
    match(req, opcionesMatch) {
      cacheMatchCalls.push({ req, opciones: opcionesMatch });
      const url = typeof req === 'string' ? req : (req && req.url);
      const respuesta = opciones.cacheMatch ? opciones.cacheMatch(url) : null;
      return Promise.resolve(respuesta || null);
    }
  };
  function fetchFake(req) {
    fetchCalls.push(req);
    return opciones.fetch ? opciones.fetch(req) : Promise.reject(new Error('offline'));
  }
  function ResponseFake(body, init) {
    this.body = body;
    this.status = init && init.status;
    this.headers = init && init.headers;
  }
  const selfObj = {
    location: { origin: ORIGEN },
    addEventListener(tipo, fn) {
      handlers[tipo] = fn;
    },
    skipWaiting() {
      return Promise.resolve();
    },
    clients: {
      claim() {
        return Promise.resolve();
      }
    },
    OfflineSwCore: core
  };
  const contexto = vm.createContext({
    self: selfObj,
    importScripts() {},
    caches,
    fetch: fetchFake,
    Response: ResponseFake,
    Promise,
    URL,
    console
  });
  vm.runInContext(fuenteSw, contexto, { filename: RUTA_SW });

  async function despacharFetch(request) {
    const event = {
      request,
      respondio: false,
      respuesta: null,
      respondWith(promesa) {
        event.respondio = true;
        event.respuesta = Promise.resolve(promesa);
      },
      waitUntil(promesa) {
        waitUntilPromises.push(Promise.resolve(promesa));
      }
    };
    handlers.fetch(event);
    if (event.respondio) {
      event.respuesta = await event.respuesta;
    }
    await Promise.all(waitUntilPromises);
    return event;
  }

  return {
    handlers,
    cachePut,
    cacheAddAll,
    cacheDeletes,
    cacheMatchCalls,
    fetchCalls,
    waitUntilPromises,
    despacharFetch
  };
}

function respuestaRed(url) {
  return {
    ok: true,
    status: 200,
    redirected: false,
    url,
    clone() {
      return Object.assign({}, this);
    }
  };
}

describe('UMD', () => {
  it('require devuelve funciones, constantes y assets de precache', () => {
    assert.deepEqual(Object.keys(core).sort(), EXPORTS_ESPERADOS);
    assert.equal(core.PREFIJO_CACHE, 'agroform-offline-');
    assert.equal(core.CACHE_ACTUAL, core.PREFIJO_CACHE + core.VERSION_CACHE);
    assert.equal(core.RUTA_OFFLINE, '/Offline/Index');
    assert.deepEqual(core.ESTRATEGIAS, {
      IGNORAR: 'ignorar',
      CACHE_PRIMERO: 'cache-primero',
      RED_PRIMERO: 'red-primero'
    });
    assert.ok(Array.isArray(core.PRECACHE_ASSETS));
    assert.ok(core.PRECACHE_ASSETS.length > 0);
    assert.equal(typeof core.HTML_SIN_CONEXION, 'string');
    for (const nombre of EXPORTS_ESPERADOS) {
      if (['CACHE_ACTUAL', 'ESTRATEGIAS', 'HTML_SIN_CONEXION', 'PRECACHE_ASSETS', 'PREFIJO_CACHE', 'RUTA_OFFLINE', 'VERSION_CACHE'].includes(nombre)) {
        continue;
      }
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.OfflineSwCore, core);
  });

  it('adjunta la API a self cuando no existe module (service worker)', () => {
    const selfObj = {};
    const contexto = vm.createContext({ self: selfObj });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_SW_CORE });

    assert.equal(typeof selfObj.OfflineSwCore, 'object');
    assert.deepEqual(Object.keys(selfObj.OfflineSwCore).sort(), EXPORTS_ESPERADOS);
  });

  it('exporta por module.exports aunque no haya root donde adjuntar la API', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ self: null, module: modulo });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_SW_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), EXPORTS_ESPERADOS);
  });

  it('exporta por module.exports cuando no existen ni self ni globalThis', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ module: modulo });
    vm.runInContext('const self = undefined; const globalThis = undefined;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_SW_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), EXPORTS_ESPERADOS);
  });
});

describe('rutas y solicitudes', () => {
  it('normaliza rutas sin barra final y en minúsculas', () => {
    assert.equal(core.normalizarRuta('/Offline/Index'), '/offline/index');
    assert.equal(core.normalizarRuta('/Offline/Index///'), '/offline/index');
    assert.equal(core.normalizarRuta('/ABC/'), '/abc');
    assert.equal(core.normalizarRuta('/'), '/');
    assert.equal(core.normalizarRuta(''), '/');
    assert.equal(core.normalizarRuta(null), '/');
    assert.equal(core.normalizarRuta(123), '/');
  });

  it('identifica la página offline y /Offline/Datos', () => {
    for (const ruta of ['/Offline/Index', '/Offline/Index/', '/offline/index', '/Offline', '/offline/']) {
      assert.equal(core.esRutaPaginaOffline(ruta), true, ruta);
    }
    for (const ruta of ['/Offline/Datos', '/Home/Index', '/', '', null, '/Offline/Index/extra']) {
      assert.equal(core.esRutaPaginaOffline(ruta), false, String(ruta));
    }
    for (const ruta of ['/Offline/Datos', '/offline/datos/']) {
      assert.equal(core.esDatosOffline(ruta), true, ruta);
    }
    for (const ruta of ['/Offline/Index', '/', null]) {
      assert.equal(core.esDatosOffline(ruta), false, String(ruta));
    }
  });

  it('detecta recursos estáticos self-host (solo GET same-origin)', () => {
    for (const ruta of [
      '/manifest.json',
      '/favicon.ico',
      '/css/site.css',
      '/js/views/offline.js',
      '/JS/Views/Offline.js',
      '/lib/bootstrap/5.3.9/bootstrap.min.css',
      '/images/logo.png'
    ]) {
      assert.equal(core.esRecursoEstatico(ruta), true, ruta);
    }
    for (const ruta of ['/Offline/Index', '/', '/lib', '/api/datos', null, 5]) {
      assert.equal(core.esRecursoEstatico(ruta), false, String(ruta));
    }
  });

  it('normaliza solicitudes y tolera entradas inválidas', () => {
    assert.deepEqual(core.normalizarSolicitud(), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud('x', ORIGEN), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud({
      url: '/css/site.css',
      method: 'post',
      mode: 'NAVIGATE'
    }, ORIGEN), {
      metodo: 'POST',
      modo: 'navigate',
      ruta: '/css/site.css',
      mismaOrigem: true
    });
    assert.deepEqual(core.normalizarSolicitud({ url: '/css/site.css', method: '', mode: 5 }, ORIGEN), {
      metodo: 'GET',
      modo: '',
      ruta: '/css/site.css',
      mismaOrigem: true
    });
    assert.deepEqual(core.normalizarSolicitud({ url: '/css/site.css' }, ''), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud({ url: '/css/site.css' }, null), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud({ url: 'https://otro.test/css/site.css', method: 'GET' }, ORIGEN), {
      metodo: 'GET',
      modo: '',
      ruta: '/css/site.css',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud({ url: '', method: 'GET' }, ORIGEN), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
    assert.deepEqual(core.normalizarSolicitud({ url: 'http://[::1', method: 'GET' }, ORIGEN), {
      metodo: 'GET',
      modo: '',
      ruta: '',
      mismaOrigem: false
    });
  });

  it('esNavegacionOffline exige GET, mode navigate, mismo origen y ruta offline', () => {
    assert.equal(core.esNavegacionOffline(solicitud('/Offline/Index', { mode: 'navigate' }), ORIGEN), true);
    assert.equal(core.esNavegacionOffline(solicitud('/Offline', { mode: 'navigate' }), ORIGEN), true);
    assert.equal(core.esNavegacionOffline(solicitud('/Offline/Index', { mode: 'navigate', method: 'POST' }), ORIGEN), false);
    assert.equal(core.esNavegacionOffline(solicitud('/Offline/Index', { mode: 'cors' }), ORIGEN), false);
    assert.equal(core.esNavegacionOffline(solicitud('/Offline/Index', { mode: 'navigate', url: 'https://otro.test/Offline/Index' }), ORIGEN), false);
    assert.equal(core.esNavegacionOffline(solicitud('/Home/Index', { mode: 'navigate' }), ORIGEN), false);
    assert.equal(core.esNavegacionOffline(null, ORIGEN), false);
  });

  it('debeCachear solo acepta estáticos y navegación offline del mismo origen', () => {
    assert.equal(core.debeCachear(solicitud('/css/site.css'), ORIGEN), true);
    assert.equal(core.debeCachear(solicitud('/Offline/Index', { mode: 'navigate' }), ORIGEN), true);
    assert.equal(core.debeCachear(solicitud('/Offline/Index', { mode: 'navigate', method: 'POST' }), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/css/site.css', { method: 'POST' }), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('https://otro.test/css/site.css'), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/Offline/Datos', { mode: 'navigate' }), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/Offline/Datos'), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/Offline/Index', { mode: 'cors' }), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/Home/Index', { mode: 'navigate' }), ORIGEN), false);
    assert.equal(core.debeCachear(solicitud('/Gasto/GetAllDataTable'), ORIGEN), false);
    assert.equal(core.debeCachear(null, ORIGEN), false);
  });

  it('resolverEstrategia decide ignorar/cache-primero/red-primero', () => {
    assert.equal(core.resolverEstrategia(solicitud('/css/site.css'), ORIGEN), 'cache-primero');
    assert.equal(core.resolverEstrategia(solicitud('/js/views/offline.js'), ORIGEN), 'cache-primero');
    assert.equal(core.resolverEstrategia(solicitud('/manifest.json'), ORIGEN), 'cache-primero');
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Index', { mode: 'navigate' }), ORIGEN), 'red-primero');
    assert.equal(core.resolverEstrategia(solicitud('/Offline', { mode: 'navigate' }), ORIGEN), 'red-primero');
    assert.equal(core.resolverEstrategia(solicitud('/', { mode: 'navigate' }), ORIGEN), 'red-primero');
    assert.equal(core.resolverEstrategia(solicitud('/Home/Index', { mode: 'navigate' }), ORIGEN), 'red-primero');
    assert.equal(core.resolverEstrategia(solicitud('/Access/Login', { mode: 'navigate' }), ORIGEN), 'red-primero');
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Datos'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Datos', { mode: 'navigate' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Actividad/CrearLabor', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/css/site.css', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('https://otro.test/css/site.css'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('https://otro.test/', { mode: 'navigate' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Home/Index', { mode: 'cors' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Index', { mode: 'cors' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Gasto/GetGatosIndex'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(null, ORIGEN), 'ignorar');
  });

  it('las navegaciones same-origin usan red-primero pero solo se cachea /Offline/Index', () => {
    for (const ruta of ['/', '/Home/Index', '/Access/Login']) {
      const nav = solicitud(ruta, { mode: 'navigate' });
      assert.equal(core.resolverEstrategia(nav, ORIGEN), 'red-primero', ruta);
      assert.equal(core.debeCachear(nav, ORIGEN), false, ruta);
      assert.equal(core.respuestaCacheable({
        ok: true,
        status: 200,
        redirected: false,
        url: ORIGEN + ruta
      }, nav, ORIGEN), false, ruta);
    }
    const offline = solicitud('/Offline/Index', { mode: 'navigate' });
    assert.equal(core.debeCachear(offline, ORIGEN), true);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      redirected: false,
      url: ORIGEN + '/Offline/Index'
    }, offline, ORIGEN), true);
  });

  it('respuestaCacheable valida estado/ok y evita cachear redirecciones o login', () => {
    const solicitudEstatica = solicitud('/css/site.css');
    assert.equal(core.respuestaCacheable({ ok: true, status: 200 }, solicitudEstatica, ORIGEN), true);
    assert.equal(core.respuestaCacheable({ ok: true, status: 200 }, solicitud('/css/site.css', { method: 'POST' }), ORIGEN), false);
    assert.equal(core.respuestaCacheable(null, solicitudEstatica, ORIGEN), false);
    assert.equal(core.respuestaCacheable({ ok: false, status: 200 }, solicitudEstatica, ORIGEN), false);
    assert.equal(core.respuestaCacheable({ ok: true, status: 204 }, solicitudEstatica, ORIGEN), false);

    const solicitudPagina = solicitud('/Offline/Index', { mode: 'navigate' });
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      redirected: false,
      url: ORIGEN + '/Offline/Index'
    }, solicitudPagina, ORIGEN), true);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      redirected: true,
      url: ORIGEN + '/Offline/Index'
    }, solicitudPagina, ORIGEN), false);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      url: ORIGEN + '/Access/Login'
    }, solicitudPagina, ORIGEN), false);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      url: 'https://otro.test/Offline/Index'
    }, solicitudPagina, ORIGEN), false);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      url: 'http://[::1'
    }, solicitudPagina, ORIGEN), false);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200
    }, solicitudPagina, ORIGEN), true);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      url: ''
    }, solicitudPagina, ORIGEN), true);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      url: 123
    }, solicitudPagina, ORIGEN), true);
    assert.equal(core.respuestaCacheable({
      ok: true,
      status: 200,
      redirected: false,
      url: ORIGEN + '/Offline/Index/'
    }, solicitudPagina, ORIGEN), true);
  });

  it('esCachePropia y esCacheVieja distinguen solo cachés propias por versión', () => {
    assert.equal(core.esCachePropia('agroform-offline-v2'), true);
    assert.equal(core.esCachePropia('agroform-offline-v0'), true);
    assert.equal(core.esCachePropia('otro-prefijo'), false);
    assert.equal(core.esCachePropia(null), false);
    assert.equal(core.esCachePropia(123), false);

    assert.equal(core.esCacheVieja('agroform-offline-v0', 'agroform-offline-v1'), true);
    assert.equal(core.esCacheVieja('agroform-offline-v1', 'agroform-offline-v1'), false);
    assert.equal(core.esCacheVieja('agroform-offline-v0'), true);
    assert.equal(core.esCacheVieja('agroform-offline-v0', ''), true);
    assert.equal(core.esCacheVieja('agroform-offline-v0', 123), true);
    assert.equal(core.esCacheVieja('otro-prefijo', 'agroform-offline-v1'), false);
    assert.equal(core.esCacheVieja(null, 'agroform-offline-v1'), false);
    assert.equal(core.esCacheVieja(core.CACHE_ACTUAL), false);
  });
});

describe('service worker real (sw.js) y precache', () => {
  test('instala precache propio, limpia cachés viejas, toma control y atiende limpieza', () => {
    assert.match(fuenteSw, /importScripts\('\/js\/views\/offline-sw-core\.js'\)/);
    assert.match(fuenteSw, /self\.OfflineSwCore/);
    assert.match(fuenteSw, /addEventListener\('install'/);
    assert.match(fuenteSw, /caches\.open\(CACHE_ACTUAL\)/);
    assert.match(fuenteSw, /cache\.addAll\(core\.PRECACHE_ASSETS\)/);
    assert.match(fuenteSw, /self\.skipWaiting\(\)/);
    assert.match(fuenteSw, /addEventListener\('activate'/);
    assert.match(fuenteSw, /caches\.keys\(\)/);
    assert.match(fuenteSw, /core\.esCacheVieja\(nombre, CACHE_ACTUAL\)/);
    assert.match(fuenteSw, /caches\.delete\(nombre\)/);
    assert.match(fuenteSw, /self\.clients\.claim\(\)/);
    assert.match(fuenteSw, /addEventListener\('message'/);
    assert.match(fuenteSw, /LIMPIAR_CACHE_OFFLINE/);
    assert.match(fuenteSw, /core\.esCachePropia\(nombre\)/);
    assert.ok(fuenteSw.indexOf('skipWaiting') < fuenteSw.indexOf('clients.claim'));
  });

  test('fetch usa estrategias del core y fallback offline claro', () => {
    assert.match(fuenteSw, /core\.resolverEstrategia\(/);
    assert.match(fuenteSw, /core\.ESTRATEGIAS\.CACHE_PRIMERO/);
    assert.match(fuenteSw, /core\.ESTRATEGIAS\.RED_PRIMERO/);
    assert.match(fuenteSw, /caches\.match\(solicitud, \{ ignoreSearch: true \}\)/);
    assert.match(fuenteSw, /core\.respuestaCacheable\(respuesta, meta, origen\)/);
    assert.match(fuenteSw, /core\.HTML_SIN_CONEXION/);
    assert.match(fuenteSw, /new Response\(core\.HTML_SIN_CONEXION, \{/);
    assert.match(fuenteSw, /status:\s*503/);
    assert.match(fuenteSw, /'Cache-Control':\s*'no-store'/);
    assert.match(fuenteSw, /event\.respondWith\(/);
    assert.match(core.HTML_SIN_CONEXION, /\/Offline\/Index/);
  });

  test('el core del SW es puro, sin CDN ni handlers inline', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /XMLHttpRequest/);
    assert.doesNotMatch(fuenteCore, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCore, /<script\b/i);
    assert.doesNotMatch(fuenteCore, /https?:\/\//i);
    assert.doesNotMatch(fuenteSw, /https?:\/\//i);
    assert.doesNotMatch(fuenteSw, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteSw, /<script\b/i);
    assert.doesNotMatch(core.HTML_SIN_CONEXION, /<script\b/i);
    assert.doesNotMatch(core.HTML_SIN_CONEXION, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(core.HTML_SIN_CONEXION, /https?:\/\//i);
  });

  test('manifest PWA abre el panel (con fallback offline) y mantiene scope raíz', () => {
    const manifest = JSON.parse(
      fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'manifest.json'), 'utf8')
    );
    assert.equal(manifest.start_url, '/Home/Index');
    assert.equal(manifest.scope, '/');
    assert.equal(manifest.display, 'standalone');
    assert.ok(Array.isArray(manifest.icons) && manifest.icons.length > 0);

    const vistaOffline = fs.readFileSync(
      path.join(RAIZ_WEB, 'Views', 'Offline', 'Index.cshtml'),
      'utf8'
    );
    assert.match(vistaOffline, /href="\/Home\/Index"/);
    assert.match(vistaOffline, /Volver al panel/);
  });

  test('sw.js devuelve el shell /Offline/Index cacheado en navegaciones offline y no cachea privados', async () => {
    const shell = respuestaRed(ORIGEN + '/Offline/Index');

    const onlinePrivado = crearEntornoSw({
      fetch: () => Promise.resolve(respuestaRed(ORIGEN + '/Home/Index'))
    });
    const respuestaOnline = await onlinePrivado.despacharFetch(solicitud('/Home/Index', { mode: 'navigate' }));
    assert.equal(respuestaOnline.respondio, true);
    assert.equal(respuestaOnline.respuesta.url, ORIGEN + '/Home/Index');
    assert.equal(onlinePrivado.fetchCalls.length, 1);
    assert.equal(onlinePrivado.cachePut.length, 0);

    const offlineRaiz = crearEntornoSw({
      fetch: () => Promise.reject(new Error('offline')),
      cacheMatch: (url) => (url === '/Offline/Index' ? shell : null)
    });
    const respuestaRaiz = await offlineRaiz.despacharFetch(solicitud('/', { mode: 'navigate' }));
    assert.equal(respuestaRaiz.respondio, true);
    assert.equal(respuestaRaiz.respuesta, shell);
    assert.equal(offlineRaiz.cachePut.length, 0);
    assert.ok(offlineRaiz.cacheMatchCalls.some((c) => c.req === '/Offline/Index'));

    const offlineIndex = crearEntornoSw({
      fetch: () => Promise.reject(new Error('offline')),
      cacheMatch: (url) => (url === ORIGEN + '/Offline/Index' ? shell : null)
    });
    const respuestaIndex = await offlineIndex.despacharFetch(solicitud('/Offline/Index', { mode: 'navigate' }));
    assert.equal(respuestaIndex.respondio, true);
    assert.equal(respuestaIndex.respuesta, shell);

    const onlineOffline = crearEntornoSw({
      fetch: () => Promise.resolve(respuestaRed(ORIGEN + '/Offline/Index'))
    });
    const respuestaOffline = await onlineOffline.despacharFetch(solicitud('/Offline/Index', { mode: 'navigate' }));
    assert.equal(respuestaOffline.respondio, true);
    assert.equal(respuestaOffline.respuesta.url, ORIGEN + '/Offline/Index');
    assert.equal(onlineOffline.cachePut.length, 1);
    assert.equal(onlineOffline.cachePut[0].req.url, ORIGEN + '/Offline/Index');

    const sinShell = crearEntornoSw({
      fetch: () => Promise.reject(new Error('offline')),
      cacheMatch: () => null
    });
    const respuestaSinShell = await sinShell.despacharFetch(solicitud('/', { mode: 'navigate' }));
    assert.equal(respuestaSinShell.respondio, true);
    assert.equal(respuestaSinShell.respuesta.status, 503);
    assert.match(respuestaSinShell.respuesta.body, /Sin conexión/);
  });

  test('sw.js no intercepta /Offline/Datos ni escrituras', async () => {
    const entorno = crearEntornoSw({
      fetch: () => Promise.resolve(respuestaRed(ORIGEN + '/Offline/Datos'))
    });
    const datos = await entorno.despacharFetch(solicitud('/Offline/Datos'));
    assert.equal(datos.respondio, false);
    const post = await entorno.despacharFetch(solicitud('/Actividad/CrearLabor', { method: 'POST' }));
    assert.equal(post.respondio, false);
    assert.equal(entorno.fetchCalls.length, 0);
  });

  test('sw.js instala precache, activa limpiando cachés viejas y atiende limpieza de caché propia', async () => {
    const entorno = crearEntornoSw({
      cacheKeys: [core.CACHE_ACTUAL, 'agroform-offline-v0', 'otro-cache']
    });
    const esperas = [];
    const evento = (extra = {}) => ({
      waitUntil(promesa) {
        esperas.push(Promise.resolve(promesa));
      },
      ...extra
    });

    entorno.handlers.install(evento());
    await Promise.all(esperas.splice(0));
    assert.equal(entorno.cacheAddAll.length, 1);
    assert.deepEqual(entorno.cacheAddAll[0], core.PRECACHE_ASSETS);

    entorno.handlers.activate(evento());
    await Promise.all(esperas.splice(0));
    assert.deepEqual(entorno.cacheDeletes, ['agroform-offline-v0']);

    entorno.cacheDeletes.length = 0;
    entorno.handlers.message(evento({ data: { tipo: 'LIMPIAR_CACHE_OFFLINE' } }));
    await Promise.all(esperas.splice(0));
    assert.deepEqual(entorno.cacheDeletes, [core.CACHE_ACTUAL, 'agroform-offline-v0']);
  });

  test('sw.js maneja estáticos con cache-primero online y desde caché', async () => {
    const red = respuestaRed(ORIGEN + '/css/site.css');
    const online = crearEntornoSw({ fetch: () => Promise.resolve(red) });
    const eventoOnline = await online.despacharFetch(solicitud('/css/site.css'));
    assert.equal(eventoOnline.respondio, true);
    assert.equal(eventoOnline.respuesta, red);
    assert.equal(online.cachePut.length, 1);

    const cacheada = respuestaRed(ORIGEN + '/css/site.css');
    const cacheHit = crearEntornoSw({ cacheMatch: () => cacheada });
    const eventoCache = await cacheHit.despacharFetch(solicitud('/css/site.css'));
    assert.equal(eventoCache.respondio, true);
    assert.equal(eventoCache.respuesta, cacheada);
    assert.equal(cacheHit.fetchCalls.length, 0);
  });

  test('precache usa rutas self-host existentes y no incluye API/datos privados', () => {
    assert.ok(core.PRECACHE_ASSETS.includes('/js/views/offline-core.js'));
    assert.ok(core.PRECACHE_ASSETS.includes('/js/views/offline.js'));
    assert.ok(core.PRECACHE_ASSETS.includes('/js/sw-register.js'));
    assert.ok(core.PRECACHE_ASSETS.includes('/manifest.json'));
    assert.ok(core.PRECACHE_ASSETS.includes('/css/offline.css'));
    assert.ok(core.PRECACHE_ASSETS.includes('/lib/bootstrap/5.3.9/bootstrap.min.css'));
    assert.ok(core.PRECACHE_ASSETS.includes('/lib/jquery/4.1.0/jquery.min.js'));
    assert.ok(core.PRECACHE_ASSETS.includes('/lib/phosphor-icons/2.1.2/style.css'));
    assert.ok(core.PRECACHE_ASSETS.includes('/lib/phosphor-icons/2.1.2/Phosphor.woff2'));
    assert.ok(core.PRECACHE_ASSETS.some((r) => r.startsWith('/images/')));

    for (const ruta of core.PRECACHE_ASSETS) {
      assert.equal(typeof ruta, 'string');
      assert.ok(ruta.startsWith('/'), `debe ser ruta absoluta propia: ${ruta}`);
      assert.equal(ruta.startsWith('//'), false, `no debe ser protocol-relative: ${ruta}`);
      assert.equal(/^\/\/(?:cdn|unpkg)/i.test(ruta), false);
      assert.equal(ruta.includes('/Offline/Datos'), false, 'no precachear /Offline/Datos');
      assert.equal(ruta.includes('/Offline/Index'), false, 'la página offline se cachea al navegarla, no en install');
      assert.equal(ruta.startsWith('/Actividad/'), false);
      assert.equal(ruta.startsWith('/Gasto/'), false);
      assert.equal(ruta.startsWith('/Access/'), false);
      const fisica = path.join(RAIZ_WEB, 'wwwroot', ...ruta.slice(1).split('/'));
      assert.ok(fs.existsSync(fisica), `no existe el asset precacheado: ${ruta}`);
    }
    assert.equal(new Set(core.PRECACHE_ASSETS).size, core.PRECACHE_ASSETS.length, 'sin duplicados');
    assert.ok(fs.existsSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-sw-core.js')));
  });

  test('no intercepta ni cachea pedidos de escritura o datos sensibles', () => {
    assert.doesNotMatch(fuenteSw, /cache\.put\([^)]*\/Offline\/Datos/);
    assert.doesNotMatch(fuenteSw, /addAll\([^)]*\/Offline\/Datos/);
    assert.doesNotMatch(fuenteCore, /\/Offline\/Datos[\s\S]*CACHE_PRIMERO/);
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Datos'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Actividad/CrearLabor', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Gasto/Create', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Actividad/GetRecent'), ORIGEN), 'ignorar');
  });
});
