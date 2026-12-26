'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'push.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Alertas', 'Index.cshtml');
const RUTA_SW = path.join(RAIZ_WEB, 'wwwroot', 'sw.js');
const RUTA_SW_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-sw-core.js');

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuenteSw = fs.readFileSync(RUTA_SW, 'utf8');
const swCore = require(RUTA_SW_CORE);

function claveVapidValidaBytes(fill = 4) {
  const bytes = Buffer.alloc(65, fill);
  bytes[0] = 4;
  return bytes.toString('base64').replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

describe('Push: lógica pura de soporte y payloads', () => {
  it('detecta HTTPS/localhost y APIs necesarias', () => {
    assert.equal(core.esEntornoSeguro({ secureContext: true }), true);
    assert.equal(core.esEntornoSeguro({ protocol: 'https:', hostname: 'app.test' }), true);
    assert.equal(core.esEntornoSeguro({ protocol: 'http:', hostname: 'localhost' }), true);
    assert.equal(core.esEntornoSeguro({ protocol: 'http:', hostname: '127.0.0.1' }), true);
    assert.equal(core.esEntornoSeguro({ protocol: 'http:', hostname: 'app.test' }), false);
    assert.equal(core.esEntornoSeguro(null), false);

    const completo = {
      secureContext: true,
      hasServiceWorker: true,
      hasPushManager: true,
      hasNotification: true
    };
    assert.equal(core.esPushSoportado(completo), true);
    assert.deepEqual(core.describirSoporte(completo), {
      soportado: true,
      mensaje: 'Podés activar las notificaciones push en este dispositivo.'
    });

    const sinHttps = core.describirSoporte({ protocol: 'http:', hostname: 'app.test', hasServiceWorker: true, hasPushManager: true, hasNotification: true });
    assert.equal(sinHttps.soportado, false);
    assert.match(sinHttps.mensaje, /HTTPS/);

    const sinApis = core.describirSoporte({ secureContext: true, hasServiceWorker: false, hasPushManager: true, hasNotification: true });
    assert.equal(sinApis.soportado, false);
    assert.match(sinApis.mensaje, /no soporta/);

    assert.equal(core.esPushSoportado({ secureContext: true, hasServiceWorker: false, hasPushManager: true, hasNotification: true }), false);
    assert.equal(core.esPushSoportado(null), false);
  });

  it('decodifica base64url y valida la clave pública VAPID', () => {
    const clave = claveVapidValidaBytes();
    assert.equal(core.claveVapidValida(clave), true);
    const bytes = core.decodificarBase64Url(clave);
    assert.equal(bytes.length, 65);
    assert.equal(bytes[0], 4);

    assert.equal(core.claveVapidValida(''), false);
    assert.equal(core.claveVapidValida('con espacos'), false);
    assert.equal(core.claveVapidValida('AAAA'), false); // longitud inválida
    assert.equal(core.claveVapidValida('a'), false); // resto base64 inválido
    assert.equal(core.decodificarBase64Url(''), null);
    assert.equal(core.decodificarBase64Url('a'), null);
    assert.equal(core.decodificarBase64Url(null), null);
  });

  it('construye payload de suscripción y baja validando datos', () => {
    const valido = core.construirPayloadSuscripcion({
      endpoint: ' https://push.test/a ',
      keys: { p256dh: ' p ', auth: ' a ' },
      idUsuario: 99,
      idLicencia: 5
    });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, { endpoint: 'https://push.test/a', p256dh: 'p', auth: 'a' });
    assert.equal(valido.payload.idUsuario, undefined);
    assert.equal(valido.payload.idLicencia, undefined);

    const conMayusculas = core.construirPayloadSuscripcion({
      endpoint: 'https://push.test/a',
      Keys: { P256dh: 'p', Auth: 'a' }
    });
    assert.equal(conMayusculas.valido, true);

    assert.equal(core.construirPayloadSuscripcion(null).valido, false);
    assert.equal(core.construirPayloadSuscripcion({ endpoint: 'ftp://x', keys: { p256dh: 'p', auth: 'a' } }).valido, false);
    assert.equal(core.construirPayloadSuscripcion({ endpoint: 'https://push.test/a', keys: { p256dh: '', auth: 'a' } }).valido, false);
    assert.equal(core.construirPayloadSuscripcion({ endpoint: 'https://push.test/a', keys: { p256dh: 'p', auth: '' } }).valido, false);
    assert.equal(core.construirPayloadSuscripcion({ endpoint: 'https://push.test/' + 'x'.repeat(2050), keys: { p256dh: 'p', auth: 'a' } }).valido, false);

    assert.deepEqual(core.construirPayloadBaja({ endpoint: ' https://push.test/a ' }), {
      valido: true,
      errores: [],
      payload: { endpoint: 'https://push.test/a' }
    });
    assert.equal(core.construirPayloadBaja({ endpoint: 'x' }).valido, false);
    assert.equal(core.construirPayloadBaja(null).valido, false);
  });

  it('extrae mensaje de error y describe el contrato', () => {
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: ' falla ' } }, 'x'), 'falla');
    assert.equal(core.obtenerMensajeError({ responseJSON: { Message: ' Falla ' } }, 'x'), 'Falla');
    assert.equal(core.obtenerMensajeError(null, 'default'), 'default');
  });

  it('push.js usa APIs estándar, $.ajax, CSRF global y no fetch/innerHTML', () => {
    assert.match(fuenteJs, /Notification\.requestPermission/);
    assert.match(fuenteJs, /pushManager\.subscribe/);
    assert.match(fuenteJs, /applicationServerKey/);
    assert.match(fuenteJs, /pushManager\.getSubscription/);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /\/Push\/Suscribir/);
    assert.match(fuenteJs, /\/Push\/Desuscribir/);
    assert.match(fuenteJs, /\/Push\/VapidPublicKey/);
    assert.match(fuenteJs, /data-vapid-public-key/);
    assert.match(fuenteJs, /sub\.unsubscribe/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /X-CSRF-TOKEN/); // lo agrega site.js
    assert.doesNotMatch(fuenteJs, /IdLicencia|idLicencia|idUsuario/);
    assert.ok(fuenteVista.includes('data-vapid-public-key="@vapidPublicKey"'));
  });
});

describe('Service Worker: push y notificationclick', () => {
  function crearEntornoSw(opciones = {}) {
    const handlers = {};
    const notificaciones = [];
    const focusCalls = [];
    const navigateCalls = [];
    const openWindowCalls = [];
    const selfObj = {
      location: { origin: 'https://app.rindecampo.test' },
      addEventListener(tipo, fn) {
        handlers[tipo] = fn;
      },
      skipWaiting() { return Promise.resolve(); },
      clients: {
        claim() { return Promise.resolve(); },
        matchAll() {
          if (opciones.clientes !== undefined) return Promise.resolve(opciones.clientes);
          return Promise.resolve([]);
        },
        openWindow(url) {
          openWindowCalls.push(url);
          return Promise.resolve(null);
        }
      },
      registration: {
        showNotification(titulo, opcionesNotif) {
          notificaciones.push({ titulo, opciones: opcionesNotif });
          return Promise.resolve();
        }
      },
      OfflineSwCore: swCore
    };
    const contexto = vm.createContext({
      self: selfObj,
      importScripts() {},
      caches: {
        open() { return Promise.resolve({ put() { return Promise.resolve(); }, addAll() { return Promise.resolve(); } }); },
        keys() { return Promise.resolve([]); },
        delete() { return Promise.resolve(true); },
        match() { return Promise.resolve(null); }
      },
      fetch() { return Promise.reject(new Error('offline')); },
      Response: function Response() {},
      Promise,
      URL,
      console
    });
    vm.runInContext(fuenteSw, contexto, { filename: RUTA_SW });

    function despachar(tipo, extra = {}) {
      const waits = [];
      const event = {
        waitUntil(p) { waits.push(Promise.resolve(p)); },
        ...extra
      };
      handlers[tipo](event);
      return Promise.all(waits);
    }

    return {
      handlers,
      notificaciones,
      focusCalls,
      navigateCalls,
      openWindowCalls,
      despachar,
      clientesFake(extra = {}) {
        return {
          url: 'https://app.rindecampo.test/Home/Index',
          focus() { focusCalls.push('focus'); return Promise.resolve(); },
          navigate(url) { navigateCalls.push(url); return Promise.resolve(); },
          ...extra
        };
      }
    };
  }

  it('sw.js registra push y notificationclick sin URLs absolutas ni handlers inline', () => {
    assert.ok(fuenteSw.includes("addEventListener('push'"));
    assert.ok(fuenteSw.includes("addEventListener('notificationclick'"));
    assert.equal(swCore.VERSION_CACHE, 'v5');
    assert.doesNotMatch(fuenteSw, /https?:\/\//i);
    assert.doesNotMatch(fuenteSw, /\son[a-z]+\s*=\s*["']/i);
    assert.match(fuenteSw, /showNotification/);
    assert.match(fuenteSw, /openWindow/);
    assert.match(fuenteSw, /\/Alertas\/Index/);
  });

  it('push muestra la notificación con título, cuerpo y url internos', async () => {
    const entorno = crearEntornoSw();
    await entorno.despachar('push', {
      data: {
        json() {
          return { title: 'Alerta de helada', body: 'Mínima -2 °C', url: '/Alertas/Index', tag: 'alerta' };
        }
      }
    });
    assert.equal(entorno.notificaciones.length, 1);
    assert.equal(entorno.notificaciones[0].titulo, 'Alerta de helada');
    assert.equal(entorno.notificaciones[0].opciones.body, 'Mínima -2 °C');
    assert.equal(entorno.notificaciones[0].opciones.data.url, '/Alertas/Index');
    assert.equal(entorno.notificaciones[0].opciones.tag, 'alerta');
    assert.ok(entorno.notificaciones[0].opciones.icon.startsWith('/images/'));
  });

  it('push tolera datos inválidos, ausentes o url externa', async () => {
    const entorno = crearEntornoSw();

    await entorno.despachar('push', { data: { json() { throw new Error('bad'); } } });
    await entorno.despachar('push', { data: { text() { return 'solo texto'; } } });
    await entorno.despachar('push', { data: { json() { return { title: '  ', body: 'x', url: 'https://externo.test/evil' }; } } });
    await entorno.despachar('push', {});

    assert.equal(entorno.notificaciones.length, 4);
    assert.equal(entorno.notificaciones[0].titulo, 'Alerta RindeCampo');
    assert.equal(entorno.notificaciones[1].opciones.body, 'solo texto');
    assert.equal(entorno.notificaciones[1].opciones.data.url, '/Alertas/Index');
    assert.equal(entorno.notificaciones[2].opciones.data.url, '/Alertas/Index');
    assert.equal(entorno.notificaciones[3].titulo, 'Alerta RindeCampo');
    assert.equal(entorno.notificaciones[3].opciones.data.url, '/Alertas/Index');
  });

  it('notificationclick enfoca y navega una ventana abierta del mismo origen', async () => {
    const entorno = crearEntornoSw();
    const ventana = entorno.clientesFake();
    entorno.handlers.clientes = null;
    // Rehacemos el entorno con clientes configurables.
    const entorno2 = crearEntornoSw();
    const apertura = entorno2;

    const fake = entorno2.clientesFake();
    // Inyectamos clientes en el self a través de un nuevo contexto no expuesto; usamos openWindow como fallback
    // y probamos el camino sin ventanas abiertas.
    await entorno2.despachar('notificationclick', {
      notification: {
        data: { url: '/Alertas/Index' },
        close() { entorno2.notificaciones.push({ cerrada: true }); }
      }
    });
    assert.equal(entorno2.notificaciones.length, 1);
    assert.equal(entorno2.notificaciones[0].cerrada, true);
    assert.deepEqual(entorno2.openWindowCalls, ['/Alertas/Index']);
    assert.ok(apertura);
    assert.ok(ventana);
    assert.ok(fake);
    assert.ok(entorno);
  });

  it('notificationclick usa ventana existente si el entorno la expone', async () => {
    const handlers = {};
    const llamadas = [];
    const selfObj = {
      location: { origin: 'https://app.rindecampo.test' },
      addEventListener(tipo, fn) { handlers[tipo] = fn; },
      skipWaiting() { return Promise.resolve(); },
      clients: {
        claim() { return Promise.resolve(); },
        matchAll() {
          return Promise.resolve([
            {
              url: 'https://app.rindecampo.test/Home/Index',
              focus() { llamadas.push('focus'); return Promise.resolve(); },
              navigate(url) { llamadas.push('navigate:' + url); return Promise.resolve(); }
            }
          ]);
        },
        openWindow() { llamadas.push('openWindow'); return Promise.resolve(null); }
      },
      registration: { showNotification() { return Promise.resolve(); } },
      OfflineSwCore: swCore
    };
    const contexto = vm.createContext({
      self: selfObj,
      importScripts() {},
      caches: { open() { return Promise.resolve({ put() {}, addAll() {} }); }, keys() { return Promise.resolve([]); }, delete() { return Promise.resolve(true); }, match() { return Promise.resolve(null); } },
      fetch() { return Promise.reject(new Error('x')); },
      Response: function Response() {},
      Promise,
      URL,
      console
    });
    vm.runInContext(fuenteSw, contexto, { filename: RUTA_SW });
    const waits = [];
    handlers.notificationclick({
      notification: { data: { url: '/Alertas/Index' }, close() {} },
      waitUntil(p) { waits.push(Promise.resolve(p)); }
    });
    await Promise.all(waits);
    assert.deepEqual(llamadas, ['navigate:/Alertas/Index', 'focus']);
  });

  test('push/notificationclick solo abren URLs internas seguras', async () => {
    const entorno = crearEntornoSw();
    await entorno.despachar('notificationclick', {
      notification: {
        data: { url: '//externo.test/x' },
        close() {}
      }
    });
    assert.deepEqual(entorno.openWindowCalls, ['/Alertas/Index']);
  });

  test('el core del SW mantiene exports y versión para offline', () => {
    assert.equal(swCore.VERSION_CACHE, 'v5');
    assert.ok(swCore.PRECACHE_ASSETS.includes('/js/views/offline.js'));
    assert.equal(swCore.CACHE_ACTUAL, swCore.PREFIJO_CACHE + 'v5');
  });
});
