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
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Datos'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Actividad/CrearLabor', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/css/site.css', { method: 'POST' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('https://otro.test/css/site.css'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Home/Index', { mode: 'navigate' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Offline/Index', { mode: 'cors' }), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(solicitud('/Gasto/GetGatosIndex'), ORIGEN), 'ignorar');
    assert.equal(core.resolverEstrategia(null, ORIGEN), 'ignorar');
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
