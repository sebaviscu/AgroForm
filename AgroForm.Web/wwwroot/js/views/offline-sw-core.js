/*
 * Lógica pura del Service Worker de AgroForm/RindeCampo (UMD, testeable en Node).
 * Decide qué pedidos se cachean, la estrategia por ruta y la limpieza de
 * cachés viejas. sw.js la carga con importScripts (mismo origen, CSP
 * worker-src 'self').
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.OfflineSwCore = api;
    }
})(typeof self !== 'undefined' ? self : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var PREFIJO_CACHE = 'agroform-offline-';
    // Subir VERSION_CACHE al cambiar sw.js, los estáticos precacheados o este core.
    // v4: incluye offline v2 (edición/eliminación, foto), gating satelital y demás JS de Fase 1.
    var VERSION_CACHE = 'v4';
    var CACHE_ACTUAL = PREFIJO_CACHE + VERSION_CACHE;
    var RUTA_OFFLINE = '/Offline/Index';
    var ESTRATEGIAS = {
        IGNORAR: 'ignorar',
        CACHE_PRIMERO: 'cache-primero',
        RED_PRIMERO: 'red-primero'
    };

    var PRECACHE_ASSETS = [
        '/manifest.json',
        '/images/logo.png',
        '/images/android-launchericon-72-72.png',
        '/images/android-launchericon-180x180.png',
        '/images/android-launchericon-192x192.png',
        '/images/android-launchericon-512x512.png',
        '/images/android-launchericon-1024x1024.png',
        '/css/offline.css',
        '/lib/bootstrap/5.3.9/bootstrap.min.css',
        '/lib/phosphor-icons/2.1.2/style.css',
        '/lib/phosphor-icons/2.1.2/Phosphor.woff2',
        '/lib/jquery/4.1.0/jquery.min.js',
        '/js/sw-register.js',
        '/js/views/offline-core.js',
        '/js/views/offline.js'
    ];

    var HTML_SIN_CONEXION = '<!DOCTYPE html><html lang="es"><head><meta charset="utf-8">'
        + '<meta name="viewport" content="width=device-width, initial-scale=1">'
        + '<title>Sin conexión - RindeCampo</title></head>'
        + '<body style="font-family: system-ui, sans-serif; padding: 24px; color: #212529;">'
        + '<h1 style="font-size: 20px;">Sin conexión</h1>'
        + '<p>No hay una copia de la página de carga offline disponible en este dispositivo.</p>'
        + '<p>Conectate a internet y volvé a abrir <a href="/Offline/Index">Carga offline</a> para descargar los datos.</p>'
        + '</body></html>';

    function analizarUrl(urlTexto, origen) {
        if (typeof urlTexto !== 'string' || urlTexto.trim() === '') {
            return { valida: false, ruta: '', mismaOrigem: false };
        }
        try {
            var url = new URL(urlTexto, origen);
            return {
                valida: true,
                ruta: url.pathname,
                mismaOrigem: typeof origen === 'string' && origen !== '' && url.origin === origen
            };
        } catch (error) {
            return { valida: false, ruta: '', mismaOrigem: false };
        }
    }

    function normalizarSolicitud(solicitud, origen) {
        var s = solicitud && typeof solicitud === 'object' ? solicitud : {};
        var urlTexto = typeof s.url === 'string' ? s.url : '';
        var metodo = typeof s.method === 'string' && s.method !== '' ? s.method.toUpperCase() : 'GET';
        var modo = typeof s.mode === 'string' ? s.mode.toLowerCase() : '';
        var analizada = analizarUrl(urlTexto, origen);
        return {
            metodo: metodo,
            modo: modo,
            ruta: analizada.ruta,
            mismaOrigem: analizada.mismaOrigem
        };
    }

    function normalizarRuta(ruta) {
        var texto = typeof ruta === 'string' ? ruta : '';
        var recortada = texto.replace(/\/+$/, '').toLowerCase();
        return recortada === '' ? '/' : recortada;
    }

    function esRutaPaginaOffline(ruta) {
        var normalizada = normalizarRuta(ruta);
        return normalizada === '/offline/index' || normalizada === '/offline';
    }

    function esDatosOffline(ruta) {
        return normalizarRuta(ruta) === '/offline/datos';
    }

    function esRecursoEstatico(ruta) {
        var normalizada = typeof ruta === 'string' ? ruta.toLowerCase() : '';
        return normalizada === '/manifest.json'
            || normalizada === '/favicon.ico'
            || normalizada.indexOf('/css/') === 0
            || normalizada.indexOf('/js/') === 0
            || normalizada.indexOf('/lib/') === 0
            || normalizada.indexOf('/images/') === 0;
    }

    function esNavegacionOffline(solicitud, origen) {
        var analizada = normalizarSolicitud(solicitud, origen);
        return analizada.metodo === 'GET'
            && analizada.modo === 'navigate'
            && analizada.mismaOrigem
            && esRutaPaginaOffline(analizada.ruta);
    }

    function esNavegacionSameOrigin(solicitud, origen) {
        var analizada = normalizarSolicitud(solicitud, origen);
        return analizada.metodo === 'GET'
            && analizada.modo === 'navigate'
            && analizada.mismaOrigem;
    }

    function debeCachear(solicitud, origen) {
        var analizada = normalizarSolicitud(solicitud, origen);
        if (analizada.metodo !== 'GET') {
            return false;
        }
        if (!analizada.mismaOrigem) {
            return false;
        }
        if (esDatosOffline(analizada.ruta)) {
            return false;
        }
        return esRecursoEstatico(analizada.ruta) || esNavegacionOffline(solicitud, origen);
    }

    function resolverEstrategia(solicitud, origen) {
        var analizada = normalizarSolicitud(solicitud, origen);
        if (analizada.metodo !== 'GET') {
            return ESTRATEGIAS.IGNORAR;
        }
        if (!analizada.mismaOrigem) {
            return ESTRATEGIAS.IGNORAR;
        }
        if (esDatosOffline(analizada.ruta)) {
            return ESTRATEGIAS.IGNORAR;
        }
        if (esNavegacionOffline(solicitud, origen)) {
            return ESTRATEGIAS.RED_PRIMERO;
        }
        if (esRecursoEstatico(analizada.ruta)) {
            return ESTRATEGIAS.CACHE_PRIMERO;
        }
        // Otras navegaciones same-origin van a la red y, si falla, usan el
        // shell /Offline/Index cacheado sin guardar la página privada.
        if (esNavegacionSameOrigin(solicitud, origen)) {
            return ESTRATEGIAS.RED_PRIMERO;
        }
        return ESTRATEGIAS.IGNORAR;
    }

    function respuestaCacheable(respuesta, solicitud, origen) {
        if (!debeCachear(solicitud, origen)) {
            return false;
        }
        if (!respuesta || respuesta.ok !== true || respuesta.status !== 200) {
            return false;
        }
        if (!esNavegacionOffline(solicitud, origen)) {
            return true;
        }
        if (respuesta.redirected === true) {
            return false;
        }
        if (typeof respuesta.url === 'string' && respuesta.url !== '') {
            var analizada = analizarUrl(respuesta.url, origen);
            if (!analizada.mismaOrigem || !esRutaPaginaOffline(analizada.ruta)) {
                return false;
            }
        }
        return true;
    }

    function esCachePropia(nombre) {
        return typeof nombre === 'string' && nombre.indexOf(PREFIJO_CACHE) === 0;
    }

    function esCacheVieja(nombre, actual) {
        var nombreActual = typeof actual === 'string' && actual !== '' ? actual : CACHE_ACTUAL;
        return esCachePropia(nombre) && nombre !== nombreActual;
    }

    return {
        CACHE_ACTUAL: CACHE_ACTUAL,
        ESTRATEGIAS: ESTRATEGIAS,
        HTML_SIN_CONEXION: HTML_SIN_CONEXION,
        PRECACHE_ASSETS: PRECACHE_ASSETS,
        PREFIJO_CACHE: PREFIJO_CACHE,
        RUTA_OFFLINE: RUTA_OFFLINE,
        VERSION_CACHE: VERSION_CACHE,
        debeCachear: debeCachear,
        esCachePropia: esCachePropia,
        esCacheVieja: esCacheVieja,
        esDatosOffline: esDatosOffline,
        esNavegacionOffline: esNavegacionOffline,
        esRecursoEstatico: esRecursoEstatico,
        esRutaPaginaOffline: esRutaPaginaOffline,
        normalizarRuta: normalizarRuta,
        normalizarSolicitud: normalizarSolicitud,
        resolverEstrategia: resolverEstrategia,
        respuestaCacheable: respuestaCacheable
    };
});
