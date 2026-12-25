/*
 * Service Worker de RindeCampo (AgroForm) para la carga offline.
 * - Precarga estáticos propios (self-host) al instalar y limpia cachés viejas.
 * - Cache-first para estáticos same-origin.
 * - Network-first para navegaciones same-origin: /Offline/Index se cachea
 *   y, si falla la red, cualquier navegación usa el shell /Offline/Index
 *   cacheado cuando existe.
 * - Nunca cachea POST, /Offline/Datos, JSON de negocio ni páginas privadas.
 * - No intercepta pedidos cross-origin.
 * La lógica de decisión vive en offline-sw-core.js (testeable en Node).
 * Versión de caché offline: v4 (ver VERSION_CACHE en offline-sw-core.js).
 */
/* global OfflineSwCore */
importScripts('/js/views/offline-sw-core.js');

const core = self.OfflineSwCore;
const CACHE_ACTUAL = core.CACHE_ACTUAL;

self.addEventListener('install', (event) => {
    event.waitUntil(
        caches.open(CACHE_ACTUAL)
            .then((cache) => cache.addAll(core.PRECACHE_ASSETS))
            .then(() => self.skipWaiting())
    );
});

function eliminarCachesQue(cumple) {
    return caches.keys().then((nombres) => Promise.all(
        nombres
            .filter(cumple)
            .map((nombre) => caches.delete(nombre))
    ));
}

self.addEventListener('activate', (event) => {
    event.waitUntil(
        eliminarCachesQue((nombre) => core.esCacheVieja(nombre, CACHE_ACTUAL))
            .then(() => self.clients.claim())
    );
});

self.addEventListener('message', (event) => {
    if (event && event.data && event.data.tipo === 'LIMPIAR_CACHE_OFFLINE') {
        const limpieza = eliminarCachesQue((nombre) => core.esCachePropia(nombre))
            .catch(() => null);
        if (typeof event.waitUntil === 'function') {
            event.waitUntil(limpieza);
        }
    }
});

self.addEventListener('fetch', (event) => {
    const solicitud = event.request;
    const origen = self.location.origin;
    const estrategia = core.resolverEstrategia(
        { url: solicitud.url, method: solicitud.method, mode: solicitud.mode },
        origen
    );

    if (estrategia === core.ESTRATEGIAS.CACHE_PRIMERO) {
        event.respondWith(manejarCachePrimero(event, origen));
    } else if (estrategia === core.ESTRATEGIAS.RED_PRIMERO) {
        event.respondWith(manejarRedPrimero(event, origen));
    }
});

function guardarSiCacheable(event, solicitud, respuesta, origen) {
    const meta = { url: solicitud.url, method: solicitud.method, mode: solicitud.mode };
    if (!core.respuestaCacheable(respuesta, meta, origen)) {
        return;
    }
    const copia = respuesta.clone();
    const guardado = caches.open(CACHE_ACTUAL).then((cache) => cache.put(solicitud, copia));
    if (typeof event.waitUntil === 'function') {
        event.waitUntil(guardado);
    }
}

function manejarCachePrimero(event, origen) {
    const solicitud = event.request;
    return caches.match(solicitud, { ignoreSearch: true }).then((cacheada) => {
        if (cacheada) {
            return cacheada;
        }
        return fetch(solicitud).then((respuesta) => {
            guardarSiCacheable(event, solicitud, respuesta, origen);
            return respuesta;
        });
    });
}

function manejarRedPrimero(event, origen) {
    const solicitud = event.request;
    return fetch(solicitud)
        .then((respuesta) => {
            guardarSiCacheable(event, solicitud, respuesta, origen);
            return respuesta;
        })
        .catch(() => caches.match(solicitud, { ignoreSearch: true }).then((cacheada) => {
            if (cacheada) {
                return cacheada;
            }
            return caches.match(core.RUTA_OFFLINE, { ignoreSearch: true }).then((shell) => {
                if (shell) {
                    return shell;
                }
                return new Response(core.HTML_SIN_CONEXION, {
                    status: 503,
                    headers: {
                        'Content-Type': 'text/html; charset=utf-8',
                        'Cache-Control': 'no-store',
                        'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'"
                    }
                });
            });
        }));
}
