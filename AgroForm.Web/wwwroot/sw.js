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

function urlAlertaSegura(valor) {
    if (typeof valor !== 'string' || valor === '') {
        return '/Alertas/Index';
    }
    if (valor.indexOf('/') !== 0 || valor.indexOf('//') === 0) {
        return '/Alertas/Index';
    }
    return valor;
}

self.addEventListener('push', (event) => {
    let datos = {};
    try {
        if (event && event.data) {
            if (typeof event.data.json === 'function') {
                datos = event.data.json() || {};
            } else if (typeof event.data.text === 'function') {
                datos = { body: event.data.text() };
            }
        }
    } catch (error) {
        datos = {};
    }

    const titulo = (typeof datos.title === 'string' && datos.title.trim() !== '')
        ? datos.title
        : 'Alerta RindeCampo';
    const cuerpo = typeof datos.body === 'string' ? datos.body : '';
    const url = urlAlertaSegura(datos.url);
    const opciones = {
        body: cuerpo,
        tag: (typeof datos.tag === 'string' && datos.tag !== '') ? datos.tag : 'alerta',
        data: { url: url },
        icon: '/images/android-launchericon-192x192.png',
        badge: '/images/android-launchericon-72-72.png'
    };

    const mostrar = self.registration
        ? self.registration.showNotification(titulo, opciones)
        : Promise.resolve();
    if (typeof event.waitUntil === 'function') {
        event.waitUntil(mostrar);
    }
});

self.addEventListener('notificationclick', (event) => {
    const notificacion = event ? event.notification : null;
    const datos = notificacion && notificacion.data ? notificacion.data : {};
    const url = urlAlertaSegura(datos.url);
    if (notificacion && typeof notificacion.close === 'function') {
        notificacion.close();
    }

    const abrir = (async () => {
        if (self.clients && typeof self.clients.matchAll === 'function') {
            const ventanas = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
            const lista = Array.isArray(ventanas) ? ventanas : [];
            for (let i = 0; i < lista.length; i++) {
                const ventana = lista[i];
                if (ventana && typeof ventana.url === 'string'
                    && self.location
                    && ventana.url.indexOf(self.location.origin) === 0
                    && typeof ventana.focus === 'function') {
                    if (typeof ventana.navigate === 'function') {
                        try {
                            await ventana.navigate(url);
                        } catch (error) {
                            // Si la ventana no permite navegar, solo se enfoca.
                        }
                    }
                    return ventana.focus();
                }
            }
        }
        if (self.clients && typeof self.clients.openWindow === 'function') {
            return self.clients.openWindow(url);
        }
        return null;
    })();

    if (event && typeof event.waitUntil === 'function') {
        event.waitUntil(abrir);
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
