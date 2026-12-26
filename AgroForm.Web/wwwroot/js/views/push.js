/*
 * Activación y baja de notificaciones Web Push en la PWA.
 * Requiere HTTPS, Service Worker, Push API y Notification API. La suscripción
 * se registra en /Push/Suscribir y se da de baja en /Push/Desuscribir usando
 * $.ajax con el token CSRF global de site.js.
 */
(function (window, document, $) {
    'use strict';

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function esEntornoSeguro(env) {
        var e = env && typeof env === 'object' ? env : {};
        if (e.secureContext === true) return true;
        var protocolo = limpiarTexto(e.protocol).toLowerCase();
        var host = limpiarTexto(e.hostname).toLowerCase();
        if (protocolo === 'https:') return true;
        return protocolo === 'http:' && (host === 'localhost' || host === '127.0.0.1' || host === '::1');
    }

    function esPushSoportado(env) {
        var e = env && typeof env === 'object' ? env : {};
        return esEntornoSeguro(e)
            && e.hasServiceWorker === true
            && e.hasPushManager === true
            && e.hasNotification === true;
    }

    function describirSoporte(env) {
        var e = env && typeof env === 'object' ? env : {};
        if (!esEntornoSeguro(e)) {
            return { soportado: false, mensaje: 'Las notificaciones push requieren HTTPS (o localhost en desarrollo).' };
        }
        if (e.hasNotification !== true || e.hasServiceWorker !== true || e.hasPushManager !== true) {
            return { soportado: false, mensaje: 'Este navegador no soporta notificaciones push o no tiene el Service Worker registrado.' };
        }
        return { soportado: true, mensaje: 'Podés activar las notificaciones push en este dispositivo.' };
    }

    function decodificarBase64Url(valor) {
        var texto = limpiarTexto(valor).replace(/-/g, '+').replace(/_/g, '/');
        if (!texto) return null;
        var resto = texto.length % 4;
        if (resto === 1) return null;
        if (resto === 2) texto += '==';
        else if (resto === 3) texto += '=';
        try {
            if (typeof atob === 'function') {
                var binario = atob(texto);
                var bytes = new Uint8Array(binario.length);
                for (var i = 0; i < binario.length; i++) bytes[i] = binario.charCodeAt(i);
                return bytes;
            }
            if (typeof Buffer !== 'undefined') {
                return new Uint8Array(Buffer.from(texto, 'base64'));
            }
        } catch (error) {
            return null;
        }
        return null;
    }

    function claveVapidValida(clave) {
        var texto = limpiarTexto(clave);
        if (!texto || !/^[A-Za-z0-9_-]+$/.test(texto)) return false;
        var bytes = decodificarBase64Url(texto);
        return !!bytes && bytes.length === 65 && bytes[0] === 4;
    }

    function construirPayloadSuscripcion(suscripcion) {
        var s = suscripcion && typeof suscripcion === 'object' ? suscripcion : {};
        var endpoint = limpiarTexto(s.endpoint);
        var claves = s.keys || s.Keys || {};
        var p256dh = limpiarTexto(claves.p256dh !== undefined ? claves.p256dh : claves.P256dh);
        var auth = limpiarTexto(claves.auth !== undefined ? claves.auth : claves.Auth);
        var errores = [];

        if (!endpoint || !/^https?:\/\//i.test(endpoint) || endpoint.length > 2048) {
            errores.push('El endpoint de la suscripción no es válido.');
        }
        if (!p256dh || p256dh.length > 512) errores.push('La suscripción no tiene la clave P256dh.');
        if (!auth || auth.length > 256) errores.push('La suscripción no tiene la clave Auth.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }
        return {
            valido: true,
            errores: [],
            payload: { endpoint: endpoint, p256dh: p256dh, auth: auth }
        };
    }

    function construirPayloadBaja(suscripcion) {
        var s = suscripcion && typeof suscripcion === 'object' ? suscripcion : {};
        var endpoint = limpiarTexto(s.endpoint);
        if (!endpoint || !/^https?:\/\//i.test(endpoint) || endpoint.length > 2048) {
            return { valido: false, errores: ['El endpoint de la suscripción no es válido.'], payload: null };
        }
        return { valido: true, errores: [], payload: { endpoint: endpoint } };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
            return xhr.responseJSON.message.trim();
        }
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
            return xhr.responseJSON.Message.trim();
        }
        return porDefecto;
    }

    var core = {
        esEntornoSeguro: esEntornoSeguro,
        esPushSoportado: esPushSoportado,
        describirSoporte: describirSoporte,
        decodificarBase64Url: decodificarBase64Url,
        claveVapidValida: claveVapidValida,
        construirPayloadSuscripcion: construirPayloadSuscripcion,
        construirPayloadBaja: construirPayloadBaja,
        obtenerMensajeError: obtenerMensajeError
    };

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = core;
    }
    if (typeof window !== 'undefined' && window) {
        window.PushCore = core;
    }
    if (!$ || !window || !document) return;

    var envActual = function () {
        var nav = window.navigator || {};
        return {
            secureContext: window.isSecureContext === true,
            protocol: (window.location && window.location.protocol) || '',
            hostname: (window.location && window.location.hostname) || '',
            hasServiceWorker: !!nav.serviceWorker,
            hasPushManager: typeof window.PushManager !== 'undefined'
                || (!!nav.serviceWorker && typeof window.PushManager !== 'undefined')
                || !!nav.pushManager,
            hasNotification: typeof window.Notification !== 'undefined'
        };
    };

    function mostrarEstado(texto, clase) {
        var $estado = $('#pushEstado');
        if (!$estado.length) return;
        $estado.removeClass('alert-secondary alert-success alert-danger alert-warning alert-info')
            .addClass(clase || 'alert-secondary')
            .text(texto);
    }

    function actualizarBotones(activo) {
        $('#btnActivarPush').toggleClass('d-none', !!activo);
        $('#btnDesactivarPush').toggleClass('d-none', !activo);
    }

    function obtenerClaveVapid(app) {
        var local = limpiarTexto(app.attr('data-vapid-public-key'));
        if (local) return Promise.resolve(local);
        return new Promise(function (resolve) {
            $.ajax({ url: '/Push/VapidPublicKey', type: 'GET', dataType: 'json' })
                .done(function (resp) {
                    resolve(resp && resp.success && typeof resp.object === 'string' ? resp.object : '');
                })
                .fail(function () { resolve(''); });
        });
    }

    function suscripcionActual() {
        var nav = window.navigator || {};
        if (!nav.serviceWorker || typeof nav.serviceWorker.ready.then !== 'function') {
            return Promise.resolve(null);
        }
        return nav.serviceWorker.ready.then(function (registro) {
            if (!registro || !registro.pushManager) return null;
            return registro.pushManager.getSubscription();
        }).catch(function () { return null; });
    }

    function inicializarPush() {
        var $app = $('#alertasApp');
        if (!$app.length) return;
        var soporte = describirSoporte(envActual());
        if (!soporte.soportado) {
            mostrarEstado(soporte.mensaje, 'alert-warning');
            actualizarBotones(false);
            return;
        }
        if (typeof window.Notification !== 'undefined') {
            if (window.Notification.permission === 'denied') {
                mostrarEstado('Las notificaciones están bloqueadas en este navegador. Habilitalas desde la configuración del sitio.', 'alert-danger');
                actualizarBotones(false);
                return;
            }
        }
        mostrarEstado(soporte.mensaje, 'alert-info');
        suscripcionActual().then(function (sub) {
            if (sub) {
                mostrarEstado('Las notificaciones push están activas en este dispositivo.', 'alert-success');
                actualizarBotones(true);
            } else {
                actualizarBotones(false);
            }
        });

        $('#btnActivarPush').off('click').on('click', function () {
            activarPush($app);
        });
        $('#btnDesactivarPush').off('click').on('click', function () {
            desactivarPush();
        });
    }

    function activarPush(app) {
        if (!esPushSoportado(envActual())) {
            mostrarEstado('Las notificaciones push no están soportadas en este navegador.', 'alert-warning');
            return Promise.resolve(false);
        }
        if (!window.Notification || typeof window.Notification.requestPermission !== 'function') {
            mostrarEstado('No se pudo solicitar el permiso de notificaciones.', 'alert-danger');
            return Promise.resolve(false);
        }
        return window.Notification.requestPermission().then(function (permiso) {
            if (permiso !== 'granted') {
                mostrarEstado('No se otorgó permiso para mostrar notificaciones.', 'alert-warning');
                return false;
            }
            return obtenerClaveVapid(app).then(function (clave) {
                if (!esEntornoSeguro(envActual())) {
                    mostrarEstado('Las notificaciones push requieren HTTPS.', 'alert-warning');
                    return false;
                }
                if (!claveVapidValida(clave)) {
                    mostrarEstado('Web Push no está configurado (clave pública VAPID ausente o inválida).', 'alert-warning');
                    return false;
                }
                var claveBytes = decodificarBase64Url(clave);
                var nav = window.navigator;
                return nav.serviceWorker.ready.then(function (registro) {
                    if (!registro || !registro.pushManager) {
                        mostrarEstado('El Service Worker no está listo para recibir notificaciones.', 'alert-danger');
                        return false;
                    }
                    return registro.pushManager.getSubscription().then(function (existente) {
                        if (existente) return existente;
                        return registro.pushManager.subscribe({
                            userVisibleOnly: true,
                            applicationServerKey: claveBytes
                        });
                    }).then(function (suscripcion) {
                        var armado = construirPayloadSuscripcion(suscripcion);
                        if (!armado.valido) {
                            mostrarError(armado.errores.join(' '));
                            return false;
                        }
                        return new Promise(function (resolve) {
                            $.ajax({
                                url: '/Push/Suscribir',
                                type: 'POST',
                                contentType: 'application/json',
                                dataType: 'json',
                                data: JSON.stringify(armado.payload)
                            }).done(function (resp) {
                                if (resp && resp.success) {
                                    mostrarExito(resp.message || 'Notificaciones activadas.');
                                    mostrarEstado('Las notificaciones push están activas en este dispositivo.', 'alert-success');
                                    actualizarBotones(true);
                                    resolve(true);
                                } else {
                                    mostrarError((resp && resp.message) || 'No se pudo activar el push.');
                                    resolve(false);
                                }
                            }).fail(function (xhr) {
                                mostrarError(obtenerMensajeError(xhr, 'No se pudo activar el push.'));
                                resolve(false);
                            });
                        });
                    });
                });
            });
        }).catch(function (error) {
            mostrarError('No se pudieron activar las notificaciones push: ' + (error && error.message ? error.message : 'error desconocido'));
            return false;
        });
    }

    function desactivarPush() {
        return suscripcionActual().then(function (sub) {
            if (!sub) {
                mostrarEstado('No hay una suscripción push activa en este dispositivo.', 'alert-info');
                actualizarBotones(false);
                return false;
            }
            var armado = construirPayloadBaja(sub);
            if (!armado.valido) {
                mostrarError(armado.errores.join(' '));
                return false;
            }
            return new Promise(function (resolve) {
                $.ajax({
                    url: '/Push/Desuscribir',
                    type: 'POST',
                    contentType: 'application/json',
                    dataType: 'json',
                    data: JSON.stringify(armado.payload)
                }).done(function (resp) {
                    if (resp && resp.success) {
                        return Promise.resolve(sub.unsubscribe ? sub.unsubscribe() : null).then(function () {
                            mostrarExito(resp.message || 'Notificaciones desactivadas.');
                            mostrarEstado('Las notificaciones push están desactivadas.', 'alert-secondary');
                            actualizarBotones(false);
                            resolve(true);
                        });
                    }
                    mostrarError((resp && resp.message) || 'No se pudo desactivar el push.');
                    resolve(false);
                }).fail(function (xhr) {
                    mostrarError(obtenerMensajeError(xhr, 'No se pudo desactivar el push.'));
                    resolve(false);
                });
            });
        });
    }

    if (window.PushView === undefined) {
        window.PushView = {
            inicializar: inicializarPush,
            activar: activarPush,
            desactivar: desactivarPush,
            actualizarBotones: actualizarBotones
        };
    }
    $(document).ready(function () {
        inicializarPush();
    });
})(typeof window !== 'undefined' ? window : null,
   typeof document !== 'undefined' ? document : null,
   typeof jQuery !== 'undefined' ? jQuery : null);
