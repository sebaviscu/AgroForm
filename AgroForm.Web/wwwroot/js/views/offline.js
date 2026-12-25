/*
 * Glue de navegador para la carga offline de RindeCampo (AgroForm).
 * La vista es standalone (Layout = null): no depende de site.js ni layout.js.
 * Usa jQuery $.ajax, IndexedDB (con fallback a localStorage) y la lógica pura
 * de offline-core.js. El token CSRF que devuelve /Offline/Datos vive solo en
 * memoria y nunca se persiste. Renderiza con nodos jQuery y .text().
 */
(function (window, document, $) {
    'use strict';

    var NOMBRE_DB = 'agroform-offline';
    var TIENDA = 'estado';
    var PREFIJO_CACHE_OFFLINE = 'agroform-offline-';
    var PREFIJO_CLAVES_OFFLINE = 'agroform-offline';
    var PREFIJO_ADJUNTO_LOCAL = 'agroform-offline.adjunto.';
    var CLAVE_IDENTIDAD_OFFLINE = 'agroform-offline.identidad.v1';
    var NOMBRE_COOKIE_IDENTIDAD_OFFLINE = 'rindecampo_offline_identity';

    var CAMPOS_UNIDAD = [
        { clave: 'superficie', inputId: '#offlineUnidadSuperficieId', etiquetas: ['#offlineUnidadSuperficie'] },
        { clave: 'densidad', inputId: '#offlineUnidadDensidadId', etiquetas: ['#offlineUnidadDensidad'] },
        { clave: 'volumen', inputId: '#offlineUnidadVolumenId', etiquetas: ['#offlineUnidadVolumen'] },
        { clave: 'dosisPulverizacion', inputId: '#offlineUnidadDosisPulverizacionId', etiquetas: ['#offlineUnidadDosisPulv'] },
        { clave: 'dosisFertilizacion', inputId: '#offlineUnidadDosisFertilizacionId', etiquetas: ['#offlineUnidadDosisFert'] },
        { clave: 'cantidad', inputId: '#offlineUnidadCantidadId', etiquetas: ['#offlineUnidadCantidad'] },
        { clave: 'rendimiento', inputId: '#offlineUnidadRendimientoId', etiquetas: ['#offlineUnidadRendimiento'] },
        { clave: 'superficieCosechada', inputId: '#offlineUnidadSuperficieCosechadaId', etiquetas: ['#offlineUnidadSuperficieCosechada'] }
    ];

    var inicializado = false;
    var almacen = null;
    var bootstrapActual = null;
    var csrfTokenActual = '';
    var colaActual = [];
    var sincronizando = false;
    var idbPromesa = null;
    var cadenaAlmacen = Promise.resolve();
    var editando = null;
    var fotoSeleccionada = null;
    var fotoQuitada = false;
    var promesaFoto = null;
    var previewUrl = null;
    var secuenciaFoto = 0;

    function core() {
        return window.OfflineCore || null;
    }

    function enLinea() {
        return !window.navigator || window.navigator.onLine !== false;
    }

    function leerCookie(nombre) {
        try {
            if (!document || typeof document.cookie !== 'string') {
                return '';
            }
            var partes = document.cookie.split(';');
            for (var i = 0; i < partes.length; i++) {
                var parte = partes[i];
                var indice = parte.indexOf('=');
                if (indice === -1) {
                    continue;
                }
                if (parte.slice(0, indice).trim() === nombre) {
                    return parte.slice(indice + 1).trim();
                }
            }
        } catch (error) {
            // Sin cookies disponibles.
        }
        return '';
    }

    function identidadActualDesdeCookie() {
        var valor = leerCookie(NOMBRE_COOKIE_IDENTIDAD_OFFLINE);
        if (!valor) {
            return null;
        }
        var partes = valor.split('.');
        if (partes.length !== 3) {
            return null;
        }
        var identidad = core().identidadDe({
            idLicencia: partes[0],
            idUsuario: partes[1],
            idCampania: partes[2]
        });
        if (identidad.idLicencia === null || identidad.idUsuario === null || identidad.idCampania === null) {
            return null;
        }
        return identidad;
    }

    function limpiarLocalStorageOffline() {
        try {
            if (!window.localStorage) {
                return;
            }
            var claves = [];
            for (var i = 0; i < window.localStorage.length; i++) {
                var clave = window.localStorage.key(i);
                if (clave && clave.indexOf(PREFIJO_CLAVES_OFFLINE) === 0) {
                    claves.push(clave);
                }
            }
            for (var j = 0; j < claves.length; j++) {
                window.localStorage.removeItem(claves[j]);
            }
        } catch (error) {
            // Sin localStorage disponible o bloqueado.
        }
    }

    function limpiarLocalStorageCache() {
        try {
            if (!window.localStorage) {
                return;
            }
            window.localStorage.removeItem(core().CLAVE_BOOTSTRAP);
            window.localStorage.removeItem(CLAVE_IDENTIDAD_OFFLINE);
        } catch (error) {
            // Sin localStorage disponible o bloqueado.
        }
    }

    function ejecutarEnAlmacen(tarea) {
        var resultado = cadenaAlmacen.then(function () {
            return tarea();
        });
        cadenaAlmacen = resultado.then(function () {}, function () {});
        return resultado;
    }

    /* ---------- Persistencia: IndexedDB con fallback localStorage ---------- */

    function indexedDbDisponible() {
        return !!(window.indexedDB && typeof window.indexedDB.open === 'function');
    }

    function abrirBase() {
        if (idbPromesa) {
            return idbPromesa;
        }
        idbPromesa = new Promise(function (resolve, reject) {
            var solicitud = window.indexedDB.open(NOMBRE_DB, 1);
            solicitud.onupgradeneeded = function () {
                var db = solicitud.result;
                if (!db.objectStoreNames.contains(TIENDA)) {
                    db.createObjectStore(TIENDA);
                }
            };
            solicitud.onsuccess = function () {
                resolve(solicitud.result);
            };
            solicitud.onerror = function () {
                reject(solicitud.error || new Error('IndexedDB no disponible'));
            };
        });
        return idbPromesa;
    }

    function idbLeer(clave) {
        return abrirBase().then(function (db) {
            return new Promise(function (resolve, reject) {
                var transaccion = db.transaction(TIENDA, 'readonly');
                var tienda = transaccion.objectStore(TIENDA);
                var solicitud = tienda.get(clave);
                solicitud.onsuccess = function () {
                    var valor = solicitud.result;
                    resolve(valor === undefined || valor === null ? null : valor);
                };
                solicitud.onerror = function () {
                    reject(solicitud.error || new Error('Error leyendo almacenamiento offline'));
                };
            });
        });
    }

    function idbEscribir(clave, valor) {
        return abrirBase().then(function (db) {
            return new Promise(function (resolve, reject) {
                var transaccion = db.transaction(TIENDA, 'readwrite');
                var tienda = transaccion.objectStore(TIENDA);
                if (valor === null || valor === undefined) {
                    tienda.delete(clave);
                } else {
                    tienda.put(valor, clave);
                }
                transaccion.oncomplete = function () {
                    resolve();
                };
                transaccion.onerror = function () {
                    reject(transaccion.error || new Error('Error escribiendo almacenamiento offline'));
                };
                transaccion.onabort = function () {
                    reject(transaccion.error || new Error('Transacción offline abortada'));
                };
            });
        });
    }

    function idbListarClaves() {
        if (!indexedDbDisponible()) {
            return Promise.resolve([]);
        }
        return abrirBase().then(function (db) {
            return new Promise(function (resolve) {
                try {
                    var transaccion = db.transaction(TIENDA, 'readonly');
                    var tienda = transaccion.objectStore(TIENDA);
                    if (typeof tienda.getAllKeys === 'function') {
                        var solicitud = tienda.getAllKeys();
                        solicitud.onsuccess = function () {
                            resolve(Array.isArray(solicitud.result) ? solicitud.result.slice() : []);
                        };
                        solicitud.onerror = function () {
                            resolve([]);
                        };
                        return;
                    }
                    if (typeof tienda.openCursor === 'function') {
                        var claves = [];
                        var cursorSolicitud = tienda.openCursor();
                        cursorSolicitud.onsuccess = function () {
                            var cursor = cursorSolicitud.result;
                            if (cursor) {
                                claves.push(cursor.key);
                                cursor.continue();
                            } else {
                                resolve(claves);
                            }
                        };
                        cursorSolicitud.onerror = function () {
                            resolve(claves);
                        };
                        return;
                    }
                    var sonda = typeof tienda.get === 'function' ? tienda.get('__agroform_probe__') : null;
                    if (sonda) {
                        sonda.onsuccess = function () {
                            resolve([]);
                        };
                        sonda.onerror = function () {
                            resolve([]);
                        };
                    } else {
                        resolve([]);
                    }
                } catch (error) {
                    resolve([]);
                }
            });
        }).catch(function () {
            return [];
        });
    }

    function idbActualizar(mutar) {
        return abrirBase().then(function (db) {
            return new Promise(function (resolve, reject) {
                var transaccion = db.transaction(TIENDA, 'readwrite');
                var tienda = transaccion.objectStore(TIENDA);
                var solicitud = tienda.get(core().CLAVE_COLA);
                var resultado = null;
                solicitud.onsuccess = function () {
                    var cambio = mutar(solicitud.result);
                    resultado = cambio.resultado;
                    if (cambio.cambiar) {
                        tienda.put(cambio.cola, core().CLAVE_COLA);
                    }
                };
                solicitud.onerror = function () {
                    reject(solicitud.error || new Error('Error leyendo almacenamiento offline'));
                };
                transaccion.oncomplete = function () {
                    resolve(resultado);
                };
                transaccion.onerror = function () {
                    reject(transaccion.error || new Error('Error escribiendo almacenamiento offline'));
                };
                transaccion.onabort = function () {
                    reject(transaccion.error || new Error('Transacción offline abortada'));
                };
            });
        });
    }

    function leerLocal(clave) {
        try {
            if (!window.localStorage) {
                return null;
            }
            var crudo = window.localStorage.getItem(clave);
            if (!crudo) {
                return null;
            }
            return JSON.parse(crudo);
        } catch (error) {
            return null;
        }
    }

    function escribirLocal(clave, valor) {
        if (!window.localStorage) {
            throw new Error('No hay almacenamiento local disponible.');
        }
        if (valor === null || valor === undefined) {
            window.localStorage.removeItem(clave);
        } else {
            window.localStorage.setItem(clave, JSON.stringify(valor));
        }
    }

    function leerValor(clave) {
        if (!indexedDbDisponible()) {
            return Promise.resolve(leerLocal(clave));
        }
        return idbLeer(clave).catch(function () {
            return leerLocal(clave);
        });
    }

    function escribirValor(clave, valor) {
        if (!indexedDbDisponible()) {
            return Promise.resolve().then(function () {
                escribirLocal(clave, valor);
            });
        }
        return idbEscribir(clave, valor).catch(function () {
            escribirLocal(clave, valor);
        });
    }

    function actualizarLocal(mutar) {
        function ejecutar() {
            return Promise.resolve().then(function () {
                var cambio = mutar(leerLocal(core().CLAVE_COLA));
                if (cambio.cambiar) {
                    escribirLocal(core().CLAVE_COLA, cambio.cola);
                }
                return cambio.resultado;
            });
        }
        if (window.navigator && window.navigator.locks
            && typeof window.navigator.locks.request === 'function') {
            return window.navigator.locks.request('agroform-offline-cola', ejecutar);
        }
        return ejecutar();
    }

    /*
     * Persistencia de la foto opcional:
     * - IndexedDB: base 'agroform-offline', tienda 'estado', clave
     *   'agroform-offline.adjunto.<claveIdempotencia>' con el Blob comprimido.
     * - Fallback sin IndexedDB: localStorage con la misma clave y el contenido
     *   como data URL base64 (se limpia por el prefijo 'agroform-offline').
     * - Si tampoco hay localStorage se informa un error claro y la operación
     *   se guarda sin foto. El token CSRF nunca se persiste.
     */
    function claveAdjuntoOffline(claveIdempotencia) {
        var c = core();
        if (c && typeof c.claveAdjunto === 'function') {
            return c.claveAdjunto(claveIdempotencia);
        }
        var clave = String(claveIdempotencia === null || claveIdempotencia === undefined
            ? ''
            : claveIdempotencia).trim();
        if (clave === '') {
            return null;
        }
        return PREFIJO_ADJUNTO_LOCAL + clave;
    }

    function blobADataUrl(blob) {
        return new Promise(function (resolve, reject) {
            if (!window.FileReader) {
                reject(new Error('No se puede leer la foto en este dispositivo.'));
                return;
            }
            try {
                var lector = new window.FileReader();
                lector.onload = function () {
                    resolve(String(lector.result || ''));
                };
                lector.onerror = function () {
                    reject(new Error('No se pudo leer la foto seleccionada.'));
                };
                lector.readAsDataURL(blob);
            } catch (error) {
                reject(new Error('No se pudo leer la foto seleccionada.'));
            }
        });
    }

    function dataUrlABlob(dataUrl) {
        var texto = String(dataUrl || '');
        var partes = texto.split(',');
        if (partes.length < 2) {
            throw new Error('La foto guardada no es válida.');
        }
        if (!window.atob || !window.Blob) {
            throw new Error('No se puede recuperar la foto en este dispositivo.');
        }
        var tipo = 'image/jpeg';
        var coincidencia = /^data:([^;]+);base64$/i.exec(partes[0]);
        if (coincidencia) {
            tipo = coincidencia[1];
        }
        var binario = window.atob(partes[1]);
        var bytes = new Uint8Array(binario.length);
        for (var i = 0; i < binario.length; i++) {
            bytes[i] = binario.charCodeAt(i);
        }
        return new window.Blob([bytes], { type: tipo });
    }

    function leerAdjuntoLocal(claveCompleta) {
        try {
            if (!window.localStorage) {
                return null;
            }
            var crudo = window.localStorage.getItem(claveCompleta);
            if (!crudo || String(crudo).indexOf('data:') !== 0) {
                return null;
            }
            return dataUrlABlob(crudo);
        } catch (error) {
            return null;
        }
    }

    function guardarAdjuntoLocal(claveCompleta, blob) {
        return blobADataUrl(blob).then(function (dataUrl) {
            if (!window.localStorage) {
                throw new Error('No hay almacenamiento local para la foto.');
            }
            window.localStorage.setItem(claveCompleta, dataUrl);
            return true;
        });
    }

    function leerAdjunto(claveIdempotencia) {
        var claveCompleta = claveAdjuntoOffline(claveIdempotencia);
        if (!claveCompleta) {
            return Promise.resolve(null);
        }
        if (!indexedDbDisponible()) {
            return Promise.resolve(leerAdjuntoLocal(claveCompleta));
        }
        return idbLeer(claveCompleta).then(function (valor) {
            if (valor) {
                if (typeof valor === 'string' && valor.indexOf('data:') === 0) {
                    return dataUrlABlob(valor);
                }
                return valor;
            }
            return leerAdjuntoLocal(claveCompleta);
        }).catch(function () {
            return leerAdjuntoLocal(claveCompleta);
        });
    }

    function guardarAdjunto(claveIdempotencia, blob) {
        var claveCompleta = claveAdjuntoOffline(claveIdempotencia);
        if (!claveCompleta) {
            return Promise.reject(new Error('Falta la clave de la operación para guardar la foto.'));
        }
        if (!blob) {
            return Promise.reject(new Error('La foto seleccionada no es válida.'));
        }
        if (!indexedDbDisponible()) {
            return guardarAdjuntoLocal(claveCompleta, blob);
        }
        return idbEscribir(claveCompleta, blob).then(function () {
            return true;
        }).catch(function () {
            return guardarAdjuntoLocal(claveCompleta, blob);
        });
    }

    function eliminarAdjunto(claveIdempotencia) {
        var claveCompleta = claveAdjuntoOffline(claveIdempotencia);
        if (!claveCompleta) {
            return Promise.resolve();
        }
        var tareas = [];
        if (indexedDbDisponible()) {
            tareas.push(idbEscribir(claveCompleta, null).catch(function () {
                return null;
            }));
        }
        try {
            if (window.localStorage) {
                window.localStorage.removeItem(claveCompleta);
            }
        } catch (error) {
            // Sin localStorage disponible.
        }
        return Promise.all(tareas).then(function () {});
    }

    function limpiarAdjuntosOffline(clavesConocidas) {
        var prefijo = PREFIJO_ADJUNTO_LOCAL;
        var c = core();
        if (c && typeof c.CLAVE_ADJUNTO_PREFIJO === 'string' && c.CLAVE_ADJUNTO_PREFIJO !== '') {
            prefijo = c.CLAVE_ADJUNTO_PREFIJO;
        }
        var claves = [];
        if (Array.isArray(clavesConocidas)) {
            for (var i = 0; i < clavesConocidas.length; i++) {
                var conocida = claveAdjuntoOffline(clavesConocidas[i]);
                if (conocida && claves.indexOf(conocida) === -1) {
                    claves.push(conocida);
                }
            }
        }
        try {
            if (window.localStorage) {
                var locales = [];
                for (var j = 0; j < window.localStorage.length; j++) {
                    var claveLocal = window.localStorage.key(j);
                    if (claveLocal && claveLocal.indexOf(prefijo) === 0) {
                        locales.push(claveLocal);
                    }
                }
                for (var k = 0; k < locales.length; k++) {
                    window.localStorage.removeItem(locales[k]);
                    if (claves.indexOf(locales[k]) === -1) {
                        claves.push(locales[k]);
                    }
                }
            }
        } catch (error) {
            // Sin localStorage disponible.
        }
        return idbListarClaves().then(function (todas) {
            for (var i = 0; i < todas.length; i++) {
                var clave = todas[i];
                if (typeof clave === 'string' && clave.indexOf(prefijo) === 0
                    && claves.indexOf(clave) === -1) {
                    claves.push(clave);
                }
            }
            if (!indexedDbDisponible()) {
                return null;
            }
            return Promise.all(claves.map(function (claveIdb) {
                return idbEscribir(claveIdb, null).catch(function () {
                    return null;
                });
            }));
        }).catch(function () {
            return null;
        });
    }

    function obtenerAlmacen() {
        if (!almacen) {
            almacen = core().crearAlmacenCola({
                leer: function () {
                    return leerValor(core().CLAVE_COLA);
                },
                escribir: function (cola) {
                    return escribirValor(core().CLAVE_COLA, cola);
                },
                actualizar: function (mutar) {
                    if (!indexedDbDisponible()) {
                        return actualizarLocal(mutar);
                    }
                    return idbActualizar(mutar).catch(function () {
                        return actualizarLocal(mutar);
                    });
                }
            });
        }
        return almacen;
    }

    function limpiarCachesOffline() {
        if (!window.caches || typeof window.caches.keys !== 'function') {
            return Promise.resolve();
        }
        return window.caches.keys().then(function (nombres) {
            var nuestras = [];
            for (var i = 0; i < nombres.length; i++) {
                if (String(nombres[i]).indexOf(PREFIJO_CACHE_OFFLINE) === 0) {
                    nuestras.push(nombres[i]);
                }
            }
            return Promise.all(nuestras.map(function (nombre) {
                return window.caches.delete(nombre);
            }));
        }).catch(function () {
            return null;
        });
    }

    /* ---------- Mensajes y estado ---------- */

    function mostrarAlerta(mensaje, tipo) {
        $('#offlineAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#offlineAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function confirmarAccion(mensaje) {
        if (typeof window.confirm === 'function') {
            return Promise.resolve(window.confirm(mensaje));
        }
        return Promise.resolve(false);
    }

    function actualizarEstadoConexion() {
        var $badge = $('#offlineEstadoConexion');
        if (enLinea()) {
            $badge.removeClass('bg-secondary bg-danger').addClass('bg-success').text('En línea');
        } else {
            $badge.removeClass('bg-success bg-danger').addClass('bg-secondary').text('Sin conexión');
        }
    }

    function actualizarContador() {
        var conteo = core().contarEstadosCola(colaActual);
        var texto = conteo.total === 0
            ? '0 pendientes'
            : conteo.pendientes + (conteo.pendientes === 1 ? ' pendiente' : ' pendientes');
        if (conteo.errores > 0) {
            texto += ' · ' + conteo.errores + (conteo.errores === 1 ? ' error' : ' errores');
        }
        $('#offlineContadorPendientes').text(texto);
    }

    /* ---------- Render de catálogos y cola ---------- */

    function poblarSelect(selector, items, textoVacio) {
        var $select = $(selector);
        $select.empty();
        $select.append($('<option>').attr('value', '').text(textoVacio));
        for (var i = 0; i < items.length; i++) {
            var item = items[i];
            $select.append(
                $('<option>')
                    .attr('value', String(item.id))
                    .text(item.nombre !== '' ? item.nombre : String(item.id))
            );
        }
    }

    function textoUnidad(unidad) {
        if (!unidad) {
            return '';
        }
        if (unidad.sigla) {
            return unidad.sigla;
        }
        if (unidad.nombre) {
            return unidad.nombre;
        }
        return '';
    }

    function poblarUnidades(bootstrap) {
        var unidades = bootstrap.unidades;
        for (var i = 0; i < CAMPOS_UNIDAD.length; i++) {
            var definicion = CAMPOS_UNIDAD[i];
            var unidad = unidades[definicion.clave];
            $(definicion.inputId).val(unidad ? String(unidad.id) : '');
            var texto = textoUnidad(unidad);
            for (var j = 0; j < definicion.etiquetas.length; j++) {
                $(definicion.etiquetas[j]).text(texto);
            }
        }
    }

    function poblarCatalogos(bootstrap) {
        poblarSelect('#offlineLote', bootstrap.lotes, 'Seleccioná un lote');
        poblarSelect('#offlineCultivo', bootstrap.cultivos, 'Seleccioná un cultivo');
        poblarSelect('#offlineGasto', bootstrap.operaciones.gasto.tiposGasto, 'Seleccioná un tipo');
        poblarSelect('#offlineSiembraMetodo', bootstrap.operaciones.siembra.metodosSiembra, 'Sin especificar');
        poblarSelect('#offlinePulverizacionProducto', bootstrap.operaciones.pulverizacion.productos, 'Sin especificar');
        poblarSelect('#offlineFertilizacionNutriente', bootstrap.operaciones.fertilizacion.nutrientes, 'Sin especificar');
        poblarSelect('#offlineFertilizacionTipo', bootstrap.operaciones.fertilizacion.tiposFertilizante, 'Sin especificar');
        poblarSelect('#offlineFertilizacionMetodo', bootstrap.operaciones.fertilizacion.metodosAplicacion, 'Sin especificar');
        poblarUnidades(bootstrap);
    }

    function tipoSeleccionado() {
        return String($('#offlineTipoOperacion').val() || '');
    }

    function actualizarCamposPorTipo() {
        var tipo = tipoSeleccionado();
        $('.offline-campos-tipo').each(function () {
            var $grupo = $(this);
            var tipos = String($grupo.attr('data-tipos') || '').split(',');
            if (tipos.indexOf(tipo) !== -1) {
                $grupo.removeClass('d-none');
            } else {
                $grupo.addClass('d-none');
            }
        });
        if (tipo === 'gasto') {
            $('#offlineLoteGroup').addClass('d-none');
            $('#offlineCultivoGroup').addClass('d-none');
        } else if (tipo === 'siembra' || tipo === 'cosecha') {
            $('#offlineLoteGroup').removeClass('d-none');
            $('#offlineCultivoGroup').removeClass('d-none');
        } else {
            $('#offlineLoteGroup').removeClass('d-none');
            $('#offlineCultivoGroup').addClass('d-none');
        }
    }

    function actualizarMoneda() {
        var esDolar = $('#offlineEsDolar').is(':checked');
        $('#offlineMonedaLabel').text(esDolar ? 'US$' : '$');
    }

    function renderCola() {
        var $body = $('#offlineColaBody');
        $body.empty();
        if (!colaActual || colaActual.length === 0) {
            $('#offlineColaVacia').removeClass('d-none');
            $('#tblOfflineCola').addClass('d-none');
            renderRecientes();
            return;
        }
        $('#offlineColaVacia').addClass('d-none');
        $('#tblOfflineCola').removeClass('d-none');

        for (var i = 0; i < colaActual.length; i++) {
            var item = colaActual[i];
            var payload = item.payload;
            var costo = 0;
            var esDolar = false;
            if (payload.datosEspecificos) {
                costo = payload.datosEspecificos.costo;
                esDolar = payload.datosEspecificos.esDolar === true;
            } else {
                costo = payload.costo;
                esDolar = payload.esDolar === true;
            }

            var $fila = $('<tr>').attr('data-clave', item.claveIdempotencia);
            $fila.append($('<td>').text(item.etiqueta !== '' ? item.etiqueta : core().etiquetaTipoOperacion(item.tipo)));
            $fila.append($('<td>').text(item.fecha));
            $fila.append($('<td>').addClass('text-end').text(core().formatearMonto(costo, esDolar)));
            var $estado = $('<td>');
            $estado.append(
                $('<span>')
                    .addClass('badge')
                    .addClass(core().claseBadgeEstadoItem(item.estado))
                    .text(core().etiquetaEstadoItem(item.estado))
            );
            if (item.estado === 'error' && item.error) {
                $estado.append($('<div>').addClass('small text-danger mt-1').text(item.error));
            }
            var accion = item.accion || 'crear';
            var textoAccion = core().etiquetaAccionItem(accion);
            if (item.adjunto) {
                textoAccion += ' · Con foto';
            }
            $estado.append($('<div>').addClass('small text-muted mt-1').text(textoAccion));
            $fila.append($estado);

            var $acciones = $('<td>').addClass('text-end');
            if (item.estado === 'error') {
                $acciones.append(
                    $('<button>')
                        .attr('type', 'button')
                        .addClass('btn btn-outline-warning btn-sm btn-offline-reintentar me-1')
                        .attr('data-clave', item.claveIdempotencia)
                        .text('Reintentar')
                );
            }
            if (accion !== 'eliminar') {
                $acciones.append(
                    $('<button>')
                        .attr('type', 'button')
                        .addClass('btn btn-outline-primary btn-sm btn-offline-editar me-1')
                        .attr('data-clave', item.claveIdempotencia)
                        .text('Editar')
                );
            }
            $acciones.append(
                $('<button>')
                    .attr('type', 'button')
                    .addClass('btn btn-outline-danger btn-sm btn-offline-eliminar')
                    .attr('data-clave', item.claveIdempotencia)
                    .text('Eliminar')
            );
            $fila.append($acciones);
            $body.append($fila);
        }
        renderRecientes();
    }

    function renderRecientes() {
        var $body = $('#offlineRecientesBody');
        $body.empty();
        var recientes = bootstrapActual && Array.isArray(bootstrapActual.operacionesRecientes)
            ? bootstrapActual.operacionesRecientes
            : [];
        if (recientes.length === 0) {
            $('#offlineRecientesVacio').removeClass('d-none');
            $('#tblOfflineRecientes').addClass('d-none');
            return;
        }
        $('#offlineRecientesVacio').addClass('d-none');
        $('#tblOfflineRecientes').removeClass('d-none');
        for (var i = 0; i < recientes.length; i++) {
            var operacion = recientes[i];
            var pendiente = core().buscarAccionPendienteCola(colaActual, operacion.tipo, operacion.id);
            var $fila = $('<tr>')
                .attr('data-tipo', operacion.tipo)
                .attr('data-id', String(operacion.id));
            $fila.append($('<td>').text(operacion.fecha));
            var $operacion = $('<td>');
            $operacion.append(
                $('<div>').text(operacion.etiqueta !== ''
                    ? operacion.etiqueta
                    : core().etiquetaTipoOperacion(operacion.tipo))
            );
            if (pendiente) {
                var esEliminacion = pendiente.accion === 'eliminar';
                $operacion.append(
                    $('<span>')
                        .addClass('badge ms-1 ' + (esEliminacion ? 'bg-danger' : 'bg-info text-dark'))
                        .text(esEliminacion ? 'Eliminación pendiente' : 'Edición pendiente')
                );
            }
            $fila.append($operacion);
            var costoTexto = operacion.costo !== null && operacion.costo !== undefined
                ? core().formatearMonto(operacion.costo, operacion.esDolar === true)
                : '-';
            $fila.append($('<td>').addClass('text-end').text(costoTexto));
            var $foto = $('<td>').addClass('text-center');
            if (operacion.idAdjunto !== null && operacion.idAdjunto !== undefined) {
                $foto.append(
                    $('<a>')
                        .addClass('btn btn-outline-secondary btn-sm btn-offline-ver-foto')
                        .attr('href', '/Adjunto/Descargar/' + operacion.idAdjunto)
                        .attr('target', '_blank')
                        .attr('rel', 'noopener')
                        .text('Foto')
                );
            } else {
                $foto.text('-');
            }
            $fila.append($foto);
            var $acciones = $('<td>').addClass('text-end');
            var pendienteEliminacion = pendiente && pendiente.accion === 'eliminar';
            var $btnEditar = $('<button>')
                .attr('type', 'button')
                .addClass('btn btn-outline-primary btn-sm btn-offline-editar-reciente me-1')
                .attr('data-tipo', operacion.tipo)
                .attr('data-id', String(operacion.id))
                .text('Editar');
            if (pendienteEliminacion) {
                $btnEditar.prop('disabled', true);
            }
            var $btnEliminar = $('<button>')
                .attr('type', 'button')
                .addClass('btn btn-outline-danger btn-sm btn-offline-eliminar-reciente')
                .attr('data-tipo', operacion.tipo)
                .attr('data-id', String(operacion.id))
                .text('Eliminar');
            if (pendienteEliminacion) {
                $btnEliminar.prop('disabled', true);
            }
            $acciones.append($btnEditar);
            $acciones.append($btnEliminar);
            $fila.append($acciones);
            $body.append($fila);
        }
    }

    /* ---------- Bootstrap / datos offline ---------- */

    function mostrarSinDatos(mensaje) {
        bootstrapActual = null;
        csrfTokenActual = '';
        colaActual = [];
        renderCola();
        actualizarContador();
        $('#offlineSinDatosTexto').text(mensaje);
        $('#offlineSinDatos').removeClass('d-none');
        $('#offlineFormCard').addClass('d-none');
    }

    function esFalloTransitorio(xhr) {
        var status = xhr && typeof xhr.status === 'number' ? xhr.status : 0;
        return status === 0 || status >= 500;
    }

    function mensajeErrorDatos(xhr) {
        var status = xhr.status;
        var mensaje = xhr.responseJSON && xhr.responseJSON.message
            ? String(xhr.responseJSON.message).trim()
            : '';
        if (mensaje !== '') {
            return mensaje;
        }
        if (status === 401 || status === 403 || status === 419) {
            return 'Tu sesión venció o no tenés permisos. Volvé a iniciar sesión.';
        }
        return 'No se pudieron cargar los datos offline. Conectate y recargá la página.';
    }

    function limpiarCachePersistido() {
        return Promise.all([
            escribirValor(core().CLAVE_BOOTSTRAP, null),
            escribirValor(CLAVE_IDENTIDAD_OFFLINE, null)
        ]).catch(function () {
            return null;
        }).then(function () {
            limpiarLocalStorageCache();
        });
    }

    function guardarIdentidadOffline(identidad) {
        return escribirValor(CLAVE_IDENTIDAD_OFFLINE, identidad).then(function () {
            try {
                escribirLocal(CLAVE_IDENTIDAD_OFFLINE, identidad);
            } catch (error) {
                // IndexedDB sigue siendo la fuente principal.
            }
        });
    }

    function limpiarDatosOfflineLocales() {
        var clavesAdjuntos = [];
        function recordarClaves(colaCruda) {
            var normalizada = core() && typeof core().normalizarCola === 'function'
                ? core().normalizarCola(colaCruda)
                : [];
            for (var i = 0; i < normalizada.length; i++) {
                if (clavesAdjuntos.indexOf(normalizada[i].claveIdempotencia) === -1) {
                    clavesAdjuntos.push(normalizada[i].claveIdempotencia);
                }
            }
        }
        if (Array.isArray(colaActual)) {
            recordarClaves(colaActual);
        }
        return Promise.resolve().then(function () {
            return leerValor(core().CLAVE_COLA).then(recordarClaves, function () {});
        }).then(function () {
            return ejecutarEnAlmacen(function () {
                return obtenerAlmacen().limpiar();
            });
        }).catch(function () {
            return null;
        }).then(function () {
            return limpiarCachePersistido();
        }).then(function () {
            return limpiarAdjuntosOffline(clavesAdjuntos);
        }).then(function () {
            return limpiarCachesOffline();
        }).then(function () {
            limpiarLocalStorageOffline();
            return obtenerAlmacen().guardar([]).catch(function () {
                return null;
            });
        }).then(function () {
            bootstrapActual = null;
            csrfTokenActual = '';
            colaActual = [];
            renderCola();
            actualizarContador();
        });
    }

    function invalidarBootstrapCacheado(mensaje) {
        mostrarSinDatos(mensaje);
        mostrarAlerta(mensaje, 'warning');
        return limpiarCachePersistido();
    }

    function cargarBootstrapCacheado() {
        return Promise.all([
            leerValor(core().CLAVE_BOOTSTRAP),
            leerValor(CLAVE_IDENTIDAD_OFFLINE)
        ]).then(function (valores) {
            var cache = core().normalizarBootstrap(valores[0]);
            if (!cache) {
                return { cache: null, cambioIdentidad: false };
            }
            var marca = core().identidadDe(valores[1]);
            if (!core().esMismaIdentidad(marca, cache)) {
                return { cache: null, cambioIdentidad: false };
            }
            // La cookie la fija el servidor al iniciar sesión, al abrir
            // /Offline/Index o al responder /Offline/Datos. Sin una identidad
            // actual válida no se usa el caché (fail-closed); si la identidad
            // actual es otra, se limpia todo antes de mostrar datos.
            var actual = identidadActualDesdeCookie();
            if (!actual) {
                return { cache: null, cambioIdentidad: false };
            }
            if (!core().esMismaIdentidad(actual, cache)) {
                return { cache: null, cambioIdentidad: true };
            }
            return { cache: cache, cambioIdentidad: false };
        });
    }

    function cargarColaDesdeAlmacen(bootstrap) {
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().cargar().then(function (cola) {
                var filtrada = core().filtrarColaPorIdentidad(cola, bootstrap);
                colaActual = filtrada;
                renderCola();
                actualizarContador();
                if (filtrada.length !== cola.length) {
                    return obtenerAlmacen().guardar(filtrada).then(function () {
                        return true;
                    }, function () {
                        mostrarAlerta('No se pudieron actualizar los datos de la cola local.', 'warning');
                        return false;
                    }).then(function () {
                        return Promise.resolve()
                            .then(function () {
                                return limpiarAdjuntosRemovidos(cola, filtrada);
                            })
                            .catch(function () {
                                return null;
                            })
                            .then(function () {
                                return filtrada;
                            });
                    });
                }
                return filtrada;
            });
        });
    }

    function activarBootstrap(bootstrap, usarFechaServidor) {
        var normalizado = core().normalizarBootstrap(bootstrap);
        if (!normalizado) {
            mostrarSinDatos('Los datos offline guardados no son válidos. Conectate y recargá la página.');
            return Promise.resolve();
        }
        bootstrapActual = normalizado;
        poblarCatalogos(normalizado);

        var info = [];
        if (normalizado.campania.nombre) {
            info.push('Campaña: ' + normalizado.campania.nombre);
        }
        if (normalizado.campania.estado) {
            info.push(normalizado.campania.estado);
        }
        if (normalizado.fechaServidor) {
            info.push('Datos al ' + normalizado.fechaServidor);
        }
        $('#offlineCampaniaInfo').text(info.join(' · '));

        var fecha = usarFechaServidor === true && core().esFechaISOValida(normalizado.fechaServidor)
            ? normalizado.fechaServidor
            : core().fechaLocalISO();
        $('#offlineFecha').val(fecha);
        $('#offlineEsDolar').prop('checked', normalizado.esDolarDefault === true);
        actualizarMoneda();
        actualizarCamposPorTipo();
        $('#offlineSinDatos').addClass('d-none');
        $('#offlineFormCard').removeClass('d-none');
        return cargarColaDesdeAlmacen(normalizado);
    }

    function aplicarBootstrapNuevo(proceso) {
        var bootstrap = proceso.bootstrap;
        var tareas = proceso.cambioIdentidad
            ? limpiarDatosOfflineLocales()
            : Promise.resolve();
        var falloAlmacen = false;
        return tareas
            .then(function () {
                csrfTokenActual = proceso.csrfToken;
                return Promise.all([
                    escribirValor(core().CLAVE_BOOTSTRAP, bootstrap),
                    guardarIdentidadOffline(core().identidadDe(bootstrap))
                ]);
            })
            .catch(function () {
                falloAlmacen = true;
            })
            .then(function () {
                return activarBootstrap(bootstrap, true);
            })
            .then(function () {
                if (falloAlmacen) {
                    mostrarAlerta('No se pudieron guardar los datos offline en este dispositivo. Podés reintentar más tarde.', 'warning');
                } else if (proceso.cambioIdentidad) {
                    mostrarAlerta('Se detectó un cambio de licencia, usuario o campaña: se limpiaron los datos offline anteriores.', 'info');
                }
            });
    }

    function cargarDatos(cachePrevio) {
        return new Promise(function (resolve) {
            $.ajax({
                url: '/Offline/Datos',
                type: 'GET',
                dataType: 'json',
                success: function (respuesta) {
                    var proceso = core().procesarRespuestaDatos(cachePrevio, respuesta);
                    if (!proceso.ok) {
                        invalidarBootstrapCacheado(proceso.mensaje).then(resolve);
                        return;
                    }
                    aplicarBootstrapNuevo(proceso).then(resolve);
                },
                error: function (xhr) {
                    var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
                        ? String(xhr.responseJSON.message)
                        : '';
                    if (esFalloTransitorio(xhr)) {
                        if (cachePrevio) {
                            activarBootstrap(cachePrevio, false).then(function () {
                                if (!enLinea()) {
                                    mostrarAlerta('Sin conexión. Usando los datos guardados previamente.', 'info');
                                } else if (mensaje !== '') {
                                    mostrarAlerta(mensaje, 'warning');
                                } else {
                                    mostrarAlerta('No se pudieron actualizar los datos offline; se usan los guardados.', 'warning');
                                }
                                resolve();
                            });
                        } else {
                            mostrarSinDatos(mensaje !== ''
                                ? mensaje
                                : 'No se pudieron cargar los datos offline. Conectate y recargá la página.');
                            resolve();
                        }
                        return;
                    }
                    invalidarBootstrapCacheado(mensajeErrorDatos(xhr)).then(resolve);
                }
            });
        });
    }

    function iniciarCargaDatos() {
        // La vista standalone no conoce la identidad actual sin conexión: se
        // compara el bootstrap cacheado contra la cookie de identidad que fija
        // el servidor (login, /Offline/Index, /Offline/Datos) y contra la marca
        // local. Si difiere se limpia; si falta identidad actual, no se usa el
        // caché (fail-closed).
        return cargarBootstrapCacheado().then(function (lectura) {
            if (lectura.cambioIdentidad) {
                return limpiarDatosOfflineLocales().then(function () {
                    if (!enLinea()) {
                        mostrarSinDatos('Se detectó un cambio de licencia, usuario o campaña: se limpiaron los datos offline anteriores. Conectate y recargá la página.');
                        return null;
                    }
                    return cargarDatos(null);
                });
            }
            var cache = lectura.cache;
            if (!enLinea()) {
                if (cache) {
                    return activarBootstrap(cache, false);
                }
                mostrarSinDatos('No hay datos guardados para usar sin conexión. Conectate a internet y recargá la página.');
                return null;
            }
            return cargarDatos(cache);
        });
    }

    /* ---------- Formulario ---------- */

    function valorSelect(selector) {
        return String($(selector).val() || '').trim();
    }

    function valorInput(selector) {
        return String($(selector).val() || '').trim();
    }

    function recolectarFormulario() {
        var tipo = tipoSeleccionado();
        var datos = {
            fecha: $('#offlineFecha').val(),
            observacion: $('#offlineObservacion').val(),
            costo: $('#offlineCosto').val(),
            esDolar: $('#offlineEsDolar').is(':checked')
        };
        if (tipo === 'gasto') {
            datos.tipoGasto = valorSelect('#offlineGasto');
            return datos;
        }
        datos.idLote = valorSelect('#offlineLote');
        if (tipo === 'siembra' || tipo === 'cosecha') {
            datos.idCultivo = valorSelect('#offlineCultivo');
        }
        if (tipo === 'siembra') {
            datos.idMetodoSiembra = valorSelect('#offlineSiembraMetodo');
            datos.superficie = valorInput('#offlineSiembraSuperficie');
            datos.idUnidadSuperficie = valorInput('#offlineUnidadSuperficieId');
            datos.densidad = valorInput('#offlineSiembraDensidad');
            datos.idUnidadDensidad = valorInput('#offlineUnidadDensidadId');
        } else if (tipo === 'pulverizacion') {
            datos.idProductoAgroquimico = valorSelect('#offlinePulverizacionProducto');
            datos.volumen = valorInput('#offlinePulverizacionVolumen');
            datos.idUnidadVolumen = valorInput('#offlineUnidadVolumenId');
            datos.dosis = valorInput('#offlinePulverizacionDosis');
            datos.idUnidadDosis = valorInput('#offlineUnidadDosisPulverizacionId');
            datos.condicionesClimaticas = $('#offlinePulverizacionCondiciones').val();
        } else if (tipo === 'fertilizacion') {
            datos.idNutriente = valorSelect('#offlineFertilizacionNutriente');
            datos.idTipoFertilizante = valorSelect('#offlineFertilizacionTipo');
            datos.idMetodoAplicacion = valorSelect('#offlineFertilizacionMetodo');
            datos.dosis = valorInput('#offlineFertilizacionDosis');
            datos.idUnidadDosis = valorInput('#offlineUnidadDosisFertilizacionId');
            datos.cantidad = valorInput('#offlineFertilizacionCantidad');
            datos.idUnidadCantidad = valorInput('#offlineUnidadCantidadId');
        } else if (tipo === 'cosecha') {
            datos.rendimiento = valorInput('#offlineCosechaRendimiento');
            datos.idUnidadRendimiento = valorInput('#offlineUnidadRendimientoId');
            datos.humedadGrano = valorInput('#offlineCosechaHumedad');
            datos.superficieCosechada = valorInput('#offlineCosechaSuperficie');
            datos.idUnidadSuperficieCosechada = valorInput('#offlineUnidadSuperficieCosechadaId');
        }
        if (tipo === 'siembra' || tipo === 'pulverizacion' || tipo === 'fertilizacion') {
            var idProductoStock = valorInput('#offlineIdProductoStock');
            var cantidadProductoStock = valorInput('#offlineCantidadProductoStock');
            var idDepositoStock = valorInput('#offlineIdDepositoStock');
            if (idProductoStock !== '') {
                datos.idProductoStock = idProductoStock;
            }
            if (cantidadProductoStock !== '') {
                datos.cantidadProductoStock = cantidadProductoStock;
            }
            if (idDepositoStock !== '') {
                datos.idDepositoStock = idDepositoStock;
            }
        }
        return datos;
    }

    function limpiarCamposOperacion() {
        $('#offlineCosto').val('');
        $('#offlineObservacion').val('');
        $('#offlineGpsEstado').text('');
        $('#offlinePulverizacionCondiciones').val('');
        $('#offlineIdProductoStock').val('');
        $('#offlineCantidadProductoStock').val('');
        $('#offlineIdDepositoStock').val('');
        $('.offline-campos-tipo input[type="number"]').val('');
        $('.offline-campos-tipo select').val('');
    }

    /* ---------- Edición, foto opcional y formulario ---------- */

    function esIdPositivoOffline(valor) {
        if (typeof valor === 'number') {
            return Number.isSafeInteger(valor) && valor > 0;
        }
        var texto = String(valor === null || valor === undefined ? '' : valor).trim();
        if (!/^[1-9]\d*$/.test(texto)) {
            return false;
        }
        var numero = Number(texto);
        return Number.isSafeInteger(numero) && numero > 0;
    }

    function valorInputNumero(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    function seleccionarValor(selector, valor) {
        var $select = $(selector);
        var texto = valor === null || valor === undefined ? '' : String(valor);
        $select.val(texto);
        var elemento = $select[0];
        if (texto !== '' && elemento && typeof elemento.querySelector === 'function') {
            var encontrado = null;
            try {
                encontrado = elemento.querySelector('option[value="' + texto.replace(/["\\]/g, '\\$&') + '"]');
            } catch (error) {
                encontrado = null;
            }
            if (!encontrado) {
                $select.append($('<option>').attr('value', texto).text(texto));
                $select.val(texto);
            }
        }
    }

    function actualizarVisualEdicion() {
        if (editando) {
            var titulo = editando.origen === 'reciente'
                ? 'Editar operación reciente'
                : (editando.accion === 'actualizar' ? 'Editar actualización pendiente' : 'Editar operación pendiente');
            $('#offlineFormTitulo').text(titulo);
            $('#btnOfflineEncolar').text(editando.origen === 'reciente'
                ? 'Guardar actualización en cola'
                : 'Guardar cambios en cola');
            $('#btnOfflineCancelarEdicion').removeClass('d-none');
        } else {
            $('#offlineFormTitulo').text('Nueva operación');
            $('#btnOfflineEncolar').text('Guardar en cola');
            $('#btnOfflineCancelarEdicion').addClass('d-none');
        }
    }

    function revocarPreview() {
        if (previewUrl) {
            try {
                if (window.URL && typeof window.URL.revokeObjectURL === 'function') {
                    window.URL.revokeObjectURL(previewUrl);
                }
            } catch (error) {
                // Sin URL disponible.
            }
            previewUrl = null;
        }
    }

    function mostrarPreview(blob, adjunto) {
        revocarPreview();
        var tieneUrl = false;
        if (window.URL && typeof window.URL.createObjectURL === 'function') {
            try {
                previewUrl = window.URL.createObjectURL(blob);
                tieneUrl = true;
            } catch (error) {
                previewUrl = null;
            }
        }
        var $imagen = $('#offlineFotoPreview');
        if (tieneUrl) {
            $imagen.attr('src', previewUrl).removeClass('d-none');
        } else {
            $imagen.attr('src', '').addClass('d-none');
        }
        var kb = Math.max(1, Math.round((adjunto.tamanoBytes || 0) / 1024));
        $('#offlineFotoInfo').text((adjunto.nombreArchivo || 'foto.jpg') + ' · ' + kb + ' KB');
        $('#offlineFotoPreviewWrap').removeClass('d-none');
    }

    function ocultarPreview() {
        revocarPreview();
        $('#offlineFotoPreview').attr('src', '').addClass('d-none');
        $('#offlineFotoInfo').text('');
        $('#offlineFotoPreviewWrap').addClass('d-none');
    }

    function mostrarAdjuntoExistente(adjunto) {
        revocarPreview();
        $('#offlineFotoPreview').attr('src', '').addClass('d-none');
        var kb = Math.max(1, Math.round((adjunto.tamanoBytes || 0) / 1024));
        $('#offlineFotoInfo').text((adjunto.nombreArchivo || 'foto.jpg') + ' · ' + kb + ' KB');
        $('#offlineFotoPreviewWrap').removeClass('d-none');
    }

    function ocultarFotoActual() {
        $('#offlineFotoActual').attr('href', '#');
        $('#offlineFotoActualWrap').addClass('d-none');
    }

    function mostrarFotoActual(idAdjunto) {
        if (esIdPositivoOffline(idAdjunto)) {
            $('#offlineFotoActual').attr('href', '/Adjunto/Descargar/' + String(idAdjunto));
            $('#offlineFotoActualWrap').removeClass('d-none');
        } else {
            ocultarFotoActual();
        }
    }

    function limpiarInputFoto() {
        $('#offlineFoto').val('');
    }

    function limpiarFotoFormulario() {
        secuenciaFoto += 1;
        fotoSeleccionada = null;
        fotoQuitada = false;
        promesaFoto = null;
        limpiarInputFoto();
        ocultarPreview();
        ocultarFotoActual();
    }

    function restaurarVistaFoto() {
        if (!editando) {
            ocultarPreview();
            ocultarFotoActual();
            return;
        }
        if (editando.adjuntoActual && !fotoQuitada) {
            mostrarAdjuntoExistente(editando.adjuntoActual);
        } else {
            ocultarPreview();
        }
        if (editando.idAdjunto) {
            mostrarFotoActual(editando.idAdjunto);
        } else {
            ocultarFotoActual();
        }
    }

    function validarArchivoFoto(archivo) {
        if (!archivo || typeof archivo !== 'object') {
            return { valido: false, mensaje: 'Seleccioná una foto válida.' };
        }
        var tipo = String(archivo.type || '').toLowerCase();
        if (!/^image\/(jpeg|jpg|png|webp|bmp|gif|heic|heif)$/.test(tipo)) {
            return { valido: false, mensaje: 'El archivo seleccionado no es una imagen compatible.' };
        }
        var tamano = typeof archivo.size === 'number' ? archivo.size : 0;
        if (!Number.isFinite(tamano) || tamano <= 0) {
            return { valido: false, mensaje: 'La foto seleccionada está vacía.' };
        }
        return { valido: true, mensaje: '', tipo: tipo, tamano: tamano };
    }

    function nombreArchivoJpeg(archivo) {
        var original = archivo && typeof archivo.name === 'string' ? archivo.name : 'foto';
        var sinRuta = original.replace(/^.*[\\/]/, '');
        var base = sinRuta
            .replace(/\.[^.]+$/, '')
            .replace(/[^\w\u00C0-\u017F .-]+/g, '_')
            .trim()
            .slice(0, 120);
        if (base === '') {
            base = 'foto';
        }
        return base + '.jpg';
    }

    function comprimirFoto(archivo, dependencias) {
        var validacion = validarArchivoFoto(archivo);
        if (!validacion.valido) {
            return Promise.reject(new Error(validacion.mensaje));
        }
        var deps = dependencias && typeof dependencias === 'object' ? dependencias : {};
        var maxBytes = 307200;
        var maxLado = 1280;
        if (core() && core().MAX_ADJUNTO_BYTES) {
            maxBytes = core().MAX_ADJUNTO_BYTES;
        }
        if (core() && core().MAX_ADJUNTO_LADO) {
            maxLado = core().MAX_ADJUNTO_LADO;
        }

        function cargarImagen() {
            if (typeof deps.cargarImagen === 'function') {
                return Promise.resolve().then(function () {
                    return deps.cargarImagen(archivo);
                });
            }
            if (!window.URL || typeof window.URL.createObjectURL !== 'function'
                || typeof window.Image !== 'function') {
                return Promise.reject(new Error('No se puede procesar la foto en este dispositivo.'));
            }
            var url = window.URL.createObjectURL(archivo);
            return new Promise(function (resolve, reject) {
                var imagen = new window.Image();
                function revocar() {
                    try {
                        if (window.URL && typeof window.URL.revokeObjectURL === 'function') {
                            window.URL.revokeObjectURL(url);
                        }
                    } catch (error) {
                        // Sin URL disponible.
                    }
                }
                imagen.onload = function () {
                    revocar();
                    resolve({
                        imagen: imagen,
                        ancho: imagen.naturalWidth || imagen.width,
                        alto: imagen.naturalHeight || imagen.height
                    });
                };
                imagen.onerror = function () {
                    revocar();
                    reject(new Error('No se pudo leer la imagen seleccionada.'));
                };
                imagen.src = url;
            });
        }

        function normalizarImagenCargada(cargada) {
            if (!cargada || typeof cargada !== 'object') {
                return null;
            }
            if (cargada.ancho !== undefined && cargada.alto !== undefined) {
                return {
                    imagen: cargada.imagen || cargada,
                    ancho: Number(cargada.ancho),
                    alto: Number(cargada.alto)
                };
            }
            var img = cargada.imagen || cargada;
            var ancho = img.naturalWidth !== undefined ? img.naturalWidth
                : (img.width !== undefined ? img.width : img.videoWidth);
            var alto = img.naturalHeight !== undefined ? img.naturalHeight
                : (img.height !== undefined ? img.height : img.videoHeight);
            return { imagen: img, ancho: Number(ancho), alto: Number(alto) };
        }

        function crearLienzo(ancho, alto, imagen) {
            if (typeof deps.crearLienzo === 'function') {
                return deps.crearLienzo(ancho, alto, imagen);
            }
            if (typeof document === 'undefined' || !document || typeof document.createElement !== 'function') {
                throw new Error('No se puede comprimir la foto en este dispositivo.');
            }
            var lienzo = document.createElement('canvas');
            lienzo.width = ancho;
            lienzo.height = alto;
            if (!lienzo || typeof lienzo.getContext !== 'function') {
                throw new Error('No se puede comprimir la foto en este dispositivo.');
            }
            var contexto = lienzo.getContext('2d');
            if (!contexto || typeof contexto.drawImage !== 'function') {
                throw new Error('No se puede comprimir la foto en este dispositivo.');
            }
            contexto.drawImage(imagen, 0, 0, ancho, alto);
            return lienzo;
        }

        function blobDesdeLienzo(lienzo, calidad) {
            if (typeof deps.blobDesdeLienzo === 'function') {
                return Promise.resolve().then(function () {
                    return deps.blobDesdeLienzo(lienzo, calidad);
                });
            }
            if (!lienzo || typeof lienzo.toBlob !== 'function') {
                return Promise.reject(new Error('No se puede comprimir la foto en este dispositivo.'));
            }
            return new Promise(function (resolve, reject) {
                lienzo.toBlob(function (blob) {
                    if (blob) {
                        resolve(blob);
                    } else {
                        reject(new Error('No se pudo comprimir la foto seleccionada.'));
                    }
                }, 'image/jpeg', calidad);
            });
        }

        return cargarImagen().then(function (cargada) {
            var origen = normalizarImagenCargada(cargada);
            if (!origen || !Number.isFinite(origen.ancho) || !Number.isFinite(origen.alto)
                || origen.ancho <= 0 || origen.alto <= 0) {
                throw new Error('No se pudo leer la imagen seleccionada.');
            }
            var base = core() && typeof core().calcularDimensionesFoto === 'function'
                ? core().calcularDimensionesFoto(origen.ancho, origen.alto, maxLado)
                : null;
            if (!base) {
                throw new Error('No se pudo comprimir la foto seleccionada.');
            }
            var factor = 1;
            var calidad = 0.82;
            var nombre = nombreArchivoJpeg(archivo);
            var intento = 0;
            function siguienteIntento() {
                if (intento >= 24) {
                    return Promise.reject(new Error('No se pudo comprimir la foto por debajo de 300 KB. Probá con otra imagen.'));
                }
                intento += 1;
                var dimensiones = {
                    ancho: Math.max(1, Math.round(base.ancho * factor)),
                    alto: Math.max(1, Math.round(base.alto * factor))
                };
                var lienzo;
                try {
                    lienzo = crearLienzo(dimensiones.ancho, dimensiones.alto, origen.imagen);
                } catch (error) {
                    return Promise.reject(error);
                }
                return blobDesdeLienzo(lienzo, calidad).then(function (blob) {
                    if (!blob || typeof blob.size !== 'number' || blob.size <= 0) {
                        throw new Error('No se pudo comprimir la foto seleccionada.');
                    }
                    if (blob.size <= maxBytes) {
                        var adjunto = core().normalizarAdjunto({
                            nombreArchivo: nombre,
                            contentType: 'image/jpeg',
                            tamanoBytes: blob.size
                        });
                        if (!adjunto) {
                            throw new Error('No se pudo validar la foto comprimida.');
                        }
                        return { blob: blob, adjunto: adjunto };
                    }
                    if (calidad > 0.35) {
                        calidad = Math.max(0.35, calidad - 0.12);
                    } else {
                        factor *= 0.8;
                        calidad = 0.72;
                    }
                    return siguienteIntento();
                });
            }
            return siguienteIntento();
        });
    }

    function seleccionarFoto(archivo, dependencias) {
        secuenciaFoto += 1;
        var secuencia = secuenciaFoto;
        return comprimirFoto(archivo, dependencias).then(function (resultado) {
            if (secuencia !== secuenciaFoto) {
                return null;
            }
            fotoSeleccionada = resultado;
            fotoQuitada = false;
            mostrarPreview(resultado.blob, resultado.adjunto);
            return resultado;
        }).catch(function (error) {
            if (secuencia !== secuenciaFoto) {
                return null;
            }
            fotoSeleccionada = null;
            limpiarInputFoto();
            mostrarAlerta((error && error.message) || 'No se pudo procesar la foto seleccionada.', 'danger');
            restaurarVistaFoto();
            return null;
        });
    }

    function quitarFotoSeleccionada() {
        secuenciaFoto += 1;
        fotoSeleccionada = null;
        fotoQuitada = true;
        promesaFoto = null;
        limpiarInputFoto();
        ocultarPreview();
        if (editando && editando.idAdjunto) {
            mostrarFotoActual(editando.idAdjunto);
        } else {
            ocultarFotoActual();
        }
    }

    function aplicarUnidadesEdicion(unidades) {
        if (!unidades || typeof unidades !== 'object') {
            return;
        }
        var mapa = [
            { origen: 'idUnidadSuperficie', input: '#offlineUnidadSuperficieId', clave: 'superficie', etiqueta: '#offlineUnidadSuperficie' },
            { origen: 'idUnidadDensidad', input: '#offlineUnidadDensidadId', clave: 'densidad', etiqueta: '#offlineUnidadDensidad' },
            { origen: 'idUnidadVolumen', input: '#offlineUnidadVolumenId', clave: 'volumen', etiqueta: '#offlineUnidadVolumen' },
            { origen: 'idUnidadDosis', input: '#offlineUnidadDosisPulverizacionId', clave: 'dosisPulverizacion', etiqueta: '#offlineUnidadDosisPulv' },
            { origen: 'idUnidadDosis', input: '#offlineUnidadDosisFertilizacionId', clave: 'dosisFertilizacion', etiqueta: '#offlineUnidadDosisFert' },
            { origen: 'idUnidadCantidad', input: '#offlineUnidadCantidadId', clave: 'cantidad', etiqueta: '#offlineUnidadCantidad' },
            { origen: 'idUnidadRendimiento', input: '#offlineUnidadRendimientoId', clave: 'rendimiento', etiqueta: '#offlineUnidadRendimiento' },
            { origen: 'idUnidadSuperficieCosechada', input: '#offlineUnidadSuperficieCosechadaId', clave: 'superficieCosechada', etiqueta: '#offlineUnidadSuperficieCosechada' }
        ];
        for (var i = 0; i < mapa.length; i++) {
            var def = mapa[i];
            var valor = unidades[def.origen];
            if (!esIdPositivoOffline(valor)) {
                continue;
            }
            $(def.input).val(String(Number(valor)));
            var unidad = bootstrapActual && bootstrapActual.unidades ? bootstrapActual.unidades[def.clave] : null;
            if (unidad) {
                $(def.etiqueta).text(textoUnidad(unidad));
            }
        }
    }

    function poblarFormularioDesdeDatos(tipo, datos, unidades) {
        var tipoNorm = String(tipo || '').trim().toLowerCase();
        var entrada = datos || {};
        $('#offlineTipoOperacion').val(tipoNorm);
        actualizarCamposPorTipo();
        $('#offlineFecha').val(entrada.fecha || '');
        $('#offlineCosto').val(valorInputNumero(entrada.costo));
        $('#offlineEsDolar').prop('checked', entrada.esDolar === true);
        actualizarMoneda();
        $('#offlineObservacion').val(entrada.observacion || '');
        $('#offlineIdProductoStock').val(valorInputNumero(entrada.idProductoStock));
        $('#offlineCantidadProductoStock').val(valorInputNumero(entrada.cantidadProductoStock));
        $('#offlineIdDepositoStock').val(valorInputNumero(entrada.idDepositoStock));
        if (bootstrapActual) {
            poblarUnidades(bootstrapActual);
        }
        aplicarUnidadesEdicion(unidades);
        if (tipoNorm === 'gasto') {
            seleccionarValor('#offlineGasto', entrada.tipoGasto);
            return;
        }
        seleccionarValor('#offlineLote', entrada.idLote);
        if (tipoNorm === 'siembra' || tipoNorm === 'cosecha') {
            seleccionarValor('#offlineCultivo', entrada.idCultivo);
        }
        if (tipoNorm === 'siembra') {
            seleccionarValor('#offlineSiembraMetodo', entrada.idMetodoSiembra);
            $('#offlineSiembraSuperficie').val(valorInputNumero(entrada.superficie));
            $('#offlineSiembraDensidad').val(valorInputNumero(entrada.densidad));
        } else if (tipoNorm === 'pulverizacion') {
            seleccionarValor('#offlinePulverizacionProducto', entrada.idProductoAgroquimico);
            $('#offlinePulverizacionVolumen').val(valorInputNumero(entrada.volumen));
            $('#offlinePulverizacionDosis').val(valorInputNumero(entrada.dosis));
            $('#offlinePulverizacionCondiciones').val(entrada.condicionesClimaticas || '');
        } else if (tipoNorm === 'fertilizacion') {
            seleccionarValor('#offlineFertilizacionNutriente', entrada.idNutriente);
            seleccionarValor('#offlineFertilizacionTipo', entrada.idTipoFertilizante);
            seleccionarValor('#offlineFertilizacionMetodo', entrada.idMetodoAplicacion);
            $('#offlineFertilizacionDosis').val(valorInputNumero(entrada.dosis));
            $('#offlineFertilizacionCantidad').val(valorInputNumero(entrada.cantidad));
        } else if (tipoNorm === 'cosecha') {
            $('#offlineCosechaRendimiento').val(valorInputNumero(entrada.rendimiento));
            $('#offlineCosechaHumedad').val(valorInputNumero(entrada.humedadGrano));
            $('#offlineCosechaSuperficie').val(valorInputNumero(entrada.superficieCosechada));
        }
    }

    function datosFormularioDesdeReciente(reciente) {
        var de = reciente.datosEspecificos || {};
        var costo = reciente.costo !== null && reciente.costo !== undefined
            ? reciente.costo
            : (de.costo !== null && de.costo !== undefined ? de.costo : '');
        var datos = {
            fecha: reciente.fecha || '',
            observacion: reciente.observacion || '',
            costo: costo,
            esDolar: reciente.esDolar === true
        };
        if (reciente.tipo === 'gasto') {
            datos.tipoGasto = reciente.tipoGasto;
            return { datos: datos, unidades: de };
        }
        datos.idLote = reciente.idLote;
        datos.idCultivo = reciente.idCultivo !== null && reciente.idCultivo !== undefined
            ? reciente.idCultivo
            : de.idCultivo;
        datos.idMetodoSiembra = de.idMetodoSiembra;
        datos.superficie = de.superficie;
        datos.densidad = de.densidad;
        datos.idProductoAgroquimico = de.idProductoAgroquimico;
        datos.volumen = de.volumen;
        datos.dosis = de.dosis;
        datos.condicionesClimaticas = de.condicionesClimaticas || '';
        datos.idNutriente = de.idNutriente;
        datos.idTipoFertilizante = de.idTipoFertilizante;
        datos.idMetodoAplicacion = de.idMetodoAplicacion;
        datos.cantidad = de.cantidad;
        datos.rendimiento = de.rendimiento;
        datos.humedadGrano = de.humedadGrano;
        datos.superficieCosechada = de.superficieCosechada;
        datos.idProductoStock = de.idProductoStock;
        datos.cantidadProductoStock = de.cantidadProductoStock;
        datos.idDepositoStock = de.idDepositoStock;
        return { datos: datos, unidades: de };
    }

    function datosFormularioDesdeItem(item) {
        var payload = item.payload || {};
        var tipo = item.tipo;
        var datos = {
            fecha: payload.fecha || item.fecha || '',
            observacion: payload.observacion || '',
            costo: '',
            esDolar: false
        };
        var de = {};
        if (tipo === 'gasto') {
            datos.tipoGasto = payload.tipoGasto;
            datos.costo = payload.costo !== null && payload.costo !== undefined ? payload.costo : '';
            datos.esDolar = payload.esDolar === true;
            return { datos: datos, unidades: de };
        }
        de = payload.datosEspecificos && typeof payload.datosEspecificos === 'object'
            ? payload.datosEspecificos
            : {};
        datos.idLote = payload.idLote !== null && payload.idLote !== undefined
            ? payload.idLote
            : (Array.isArray(payload.lotesIds) ? payload.lotesIds[0] : '');
        datos.idCultivo = de.idCultivo;
        datos.costo = de.costo !== null && de.costo !== undefined ? de.costo : '';
        datos.esDolar = de.esDolar === true;
        datos.idMetodoSiembra = de.idMetodoSiembra;
        datos.superficie = de.superficie;
        datos.densidad = de.densidad;
        datos.idProductoAgroquimico = de.idProductoAgroquimico;
        datos.volumen = de.volumen;
        datos.dosis = de.dosis;
        datos.condicionesClimaticas = de.condicionesClimaticas || '';
        datos.idNutriente = de.idNutriente;
        datos.idTipoFertilizante = de.idTipoFertilizante;
        datos.idMetodoAplicacion = de.idMetodoAplicacion;
        datos.cantidad = de.cantidad;
        datos.rendimiento = de.rendimiento;
        datos.humedadGrano = de.humedadGrano;
        datos.superficieCosechada = de.superficieCosechada;
        datos.idProductoStock = de.idProductoStock;
        datos.cantidadProductoStock = de.cantidadProductoStock;
        datos.idDepositoStock = de.idDepositoStock;
        return { datos: datos, unidades: de };
    }

    function encontrarReciente(tipo, id) {
        if (!bootstrapActual || !Array.isArray(bootstrapActual.operacionesRecientes)) {
            return null;
        }
        var tipoNorm = String(tipo || '').trim().toLowerCase();
        var idNum = Number(id);
        if (!Number.isSafeInteger(idNum) || idNum <= 0) {
            return null;
        }
        for (var i = 0; i < bootstrapActual.operacionesRecientes.length; i++) {
            var operacion = bootstrapActual.operacionesRecientes[i];
            if (operacion.tipo === tipoNorm && operacion.id === idNum) {
                return operacion;
            }
        }
        return null;
    }

    function buscarItemCola(clave) {
        var claveNorm = String(clave || '').trim();
        for (var i = 0; i < colaActual.length; i++) {
            if (colaActual[i].claveIdempotencia === claveNorm) {
                return colaActual[i];
            }
        }
        return null;
    }

    function clavesDeCola(cola) {
        var claves = [];
        var normalizada = core() && typeof core().normalizarCola === 'function'
            ? core().normalizarCola(cola)
            : [];
        for (var i = 0; i < normalizada.length; i++) {
            claves.push(normalizada[i].claveIdempotencia);
        }
        return claves;
    }

    function limpiarAdjuntosRemovidos(colaAntes, colaDespues, claveConservada) {
        var anteriores = core() && typeof core().normalizarCola === 'function'
            ? core().normalizarCola(colaAntes)
            : [];
        var despuesClaves = clavesDeCola(colaDespues);
        var tareas = [];
        for (var i = 0; i < anteriores.length; i++) {
            var clave = anteriores[i].claveIdempotencia;
            if (clave === claveConservada) {
                continue;
            }
            if (despuesClaves.indexOf(clave) === -1) {
                tareas.push(eliminarAdjunto(clave));
            }
        }
        return Promise.all(tareas).then(function () {});
    }

    function moverAdjunto(claveOrigen, claveDestino) {
        if (!claveOrigen || !claveDestino || claveOrigen === claveDestino) {
            return Promise.resolve(true);
        }
        return leerAdjunto(claveOrigen).then(function (blob) {
            if (!blob) {
                return false;
            }
            return guardarAdjunto(claveDestino, blob).then(function () {
                return true;
            });
        }).catch(function () {
            return false;
        });
    }

    function reiniciarModoNuevo() {
        editando = null;
        limpiarFotoFormulario();
        if (core() && bootstrapActual) {
            poblarUnidades(bootstrapActual);
            $('#offlineFecha').val(core().fechaLocalISO());
            $('#offlineEsDolar').prop('checked', bootstrapActual.esDolarDefault === true);
            actualizarMoneda();
        }
        limpiarCamposOperacion();
        $('#offlineLote').val('');
        $('#offlineCultivo').val('');
        $('#offlineGasto').val('');
        actualizarVisualEdicion();
        actualizarCamposPorTipo();
    }

    function iniciarEdicionReciente(reciente) {
        if (!reciente || !bootstrapActual) {
            return false;
        }
        var view = datosFormularioDesdeReciente(reciente);
        limpiarFotoFormulario();
        editando = {
            origen: 'reciente',
            tipo: reciente.tipo,
            accion: 'actualizar',
            idEntidad: reciente.id,
            idTipoActividad: reciente.idTipoActividad,
            idAdjunto: reciente.idAdjunto,
            adjuntoActual: null
        };
        var pendiente = core().buscarAccionPendienteCola(colaActual, reciente.tipo, reciente.id);
        if (pendiente && pendiente.accion === 'actualizar' && pendiente.adjunto) {
            editando.adjuntoActual = pendiente.adjunto;
            editando.clavePendiente = pendiente.claveIdempotencia;
            mostrarAdjuntoExistente(pendiente.adjunto);
        } else {
            ocultarPreview();
        }
        mostrarFotoActual(reciente.idAdjunto);
        poblarFormularioDesdeDatos(reciente.tipo, view.datos, view.unidades);
        actualizarVisualEdicion();
        return true;
    }

    function iniciarEdicionItemCola(clave) {
        if (!bootstrapActual) {
            mostrarAlerta('No hay datos offline disponibles.', 'warning');
            return false;
        }
        var item = buscarItemCola(clave);
        if (!item) {
            mostrarAlerta('La operación ya no está en la cola local.', 'warning');
            return false;
        }
        if (!item.accion || item.accion === 'eliminar') {
            mostrarAlerta('Esta operación no se puede editar.', 'warning');
            return false;
        }
        var reciente = item.accion === 'actualizar'
            ? encontrarReciente(item.tipo, item.idEntidad)
            : null;
        var view = datosFormularioDesdeItem(item);
        limpiarFotoFormulario();
        editando = {
            origen: 'cola',
            tipo: item.tipo,
            accion: item.accion,
            clave: item.claveIdempotencia,
            idEntidad: item.idEntidad,
            idTipoActividad: item.idTipoActividad,
            idCicloCultivo: item.payload && item.payload.idCicloCultivo
                ? item.payload.idCicloCultivo
                : (reciente ? reciente.idCicloCultivo : null),
            idAdjunto: reciente ? reciente.idAdjunto : null,
            adjuntoActual: item.adjunto || null
        };
        if (editando.adjuntoActual) {
            mostrarAdjuntoExistente(editando.adjuntoActual);
        } else {
            ocultarPreview();
        }
        if (editando.idAdjunto) {
            mostrarFotoActual(editando.idAdjunto);
        } else {
            ocultarFotoActual();
        }
        poblarFormularioDesdeDatos(item.tipo, view.datos, view.unidades);
        actualizarVisualEdicion();
        return true;
    }

    function editarItemCola(clave) {
        return Promise.resolve(iniciarEdicionItemCola(clave));
    }

    function editarReciente(tipo, id) {
        var reciente = encontrarReciente(tipo, id);
        if (!reciente) {
            mostrarAlerta('La operación reciente ya no está disponible.', 'warning');
            return Promise.resolve(false);
        }
        return Promise.resolve(iniciarEdicionReciente(reciente));
    }

    function cancelarEdicion() {
        reiniciarModoNuevo();
        return Promise.resolve(true);
    }

    function esperarFotoPendiente() {
        if (!promesaFoto) {
            return Promise.resolve();
        }
        var pendiente = promesaFoto;
        return Promise.resolve(pendiente).catch(function () {
            return null;
        }).then(function () {
            if (promesaFoto === pendiente) {
                promesaFoto = null;
            }
            return null;
        });
    }

    function guardarNuevaOperacion() {
        var tipo = tipoSeleccionado();
        var datos = recolectarFormulario();
        var opciones = fotoSeleccionada ? { adjunto: fotoSeleccionada.adjunto } : undefined;
        var armado = opciones
            ? core().construirItemCola(tipo, datos, bootstrapActual, opciones)
            : core().construirItemCola(tipo, datos, bootstrapActual);
        if (!armado.valido) {
            mostrarAlerta(armado.errores.join(' '), 'danger');
            return Promise.resolve();
        }
        var item = Object.assign({}, armado.item);
        var clave = item.claveIdempotencia;
        var fotoElegida = !!fotoSeleccionada;
        var prepararFoto = Promise.resolve({ ok: true });
        if (fotoElegida) {
            prepararFoto = guardarAdjunto(clave, fotoSeleccionada.blob).then(function () {
                return { ok: true };
            }, function () {
                return { ok: false };
            });
        }
        return prepararFoto.then(function (fotoRes) {
            if (!fotoRes.ok && fotoElegida) {
                item.adjunto = null;
            }
            return ejecutarEnAlmacen(function () {
                return obtenerAlmacen().agregar(item);
            }).then(function (resultado) {
                if (!resultado.agregado) {
                    mostrarAlerta('La operación ya estaba en la cola.', 'info');
                    return;
                }
                colaActual = core().filtrarColaPorIdentidad(resultado.cola, bootstrapActual);
                renderCola();
                actualizarContador();
                if (fotoElegida && !fotoRes.ok) {
                    mostrarAlerta('Operación guardada en la cola, pero no se pudo guardar la foto en este dispositivo.', 'warning');
                } else if (fotoElegida) {
                    mostrarAlerta('Operación guardada en la cola con foto. Se sincronizará al recuperar la conexión.', 'success');
                } else {
                    ocultarAlerta();
                    mostrarAlerta('Operación guardada en la cola. Se sincronizará al recuperar la conexión.', 'success');
                }
                limpiarCamposOperacion();
                limpiarFotoFormulario();
            }).catch(function () {
                mostrarAlerta('No se pudo guardar la operación en la cola local.', 'danger');
            });
        });
    }

    function guardarEdicionCrear(tipo, datos, bootstrap) {
        var clave = editando.clave;
        var nuevaFoto = !!fotoSeleccionada;
        var quitarFoto = fotoQuitada && !nuevaFoto;
        var adjuntoMeta = nuevaFoto
            ? fotoSeleccionada.adjunto
            : (quitarFoto ? null : (editando.adjuntoActual || null));
        var armado = core().construirItemCola(tipo, datos, bootstrap, {
            claveIdempotencia: clave,
            adjunto: adjuntoMeta
        });
        if (!armado.valido) {
            mostrarAlerta(armado.errores.join(' '), 'danger');
            return Promise.resolve();
        }
        var item = Object.assign({}, armado.item);
        if (editando.idEntidad !== null && editando.idEntidad !== undefined) {
            item.idEntidad = editando.idEntidad;
        }
        var preparar = Promise.resolve({ ok: true });
        if (nuevaFoto) {
            preparar = guardarAdjunto(clave, fotoSeleccionada.blob).then(function () {
                return { ok: true };
            }, function () {
                return { ok: false };
            });
        } else if (quitarFoto && editando.adjuntoActual) {
            preparar = eliminarAdjunto(clave).then(function () {
                return { ok: true };
            }, function () {
                return { ok: false };
            });
        }
        return preparar.then(function (fotoRes) {
            if (!fotoRes.ok && nuevaFoto) {
                item.adjunto = null;
            }
            return ejecutarEnAlmacen(function () {
                return obtenerAlmacen().reemplazar(clave, item);
            }).then(function (res) {
                if (!res.actualizado) {
                    mostrarAlerta('La operación ya no está en la cola local.', 'warning');
                    return res;
                }
                colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                renderCola();
                actualizarContador();
                reiniciarModoNuevo();
                if (nuevaFoto && !fotoRes.ok) {
                    mostrarAlerta('Cambios guardados en la cola, pero no se pudo guardar la foto en este dispositivo.', 'warning');
                } else {
                    mostrarAlerta('Cambios guardados en la cola.', 'success');
                }
                return res;
            });
        }).catch(function () {
            mostrarAlerta('No se pudo guardar la operación en la cola local.', 'danger');
            return null;
        });
    }

    function guardarEdicionActualizar(tipo, datos, bootstrap) {
        var esOrigenReciente = editando.origen === 'reciente';
        var itemAnterior = null;
        var claveAnterior = null;
        var reciente = null;
        var operacion = null;
        if (esOrigenReciente) {
            operacion = encontrarReciente(editando.tipo, editando.idEntidad);
            if (!operacion) {
                mostrarAlerta('La operación reciente ya no está disponible.', 'warning');
                return Promise.resolve();
            }
            itemAnterior = core().buscarAccionPendienteCola(colaActual, editando.tipo, editando.idEntidad);
            if (itemAnterior && itemAnterior.accion === 'eliminar') {
                mostrarAlerta('La operación tiene una eliminación pendiente en la cola.', 'warning');
                return Promise.resolve();
            }
            if (itemAnterior) {
                claveAnterior = itemAnterior.claveIdempotencia;
            }
        } else {
            var actual = buscarItemCola(editando.clave);
            var esCrearConId = actual && actual.accion === 'crear'
                && editando.idEntidad !== null && editando.idEntidad !== undefined;
            if (!actual || (actual.accion !== 'actualizar' && !esCrearConId)) {
                mostrarAlerta('La actualización pendiente ya no está en la cola.', 'warning');
                return Promise.resolve();
            }
            itemAnterior = actual;
            claveAnterior = actual.claveIdempotencia;
            reciente = encontrarReciente(actual.tipo, actual.idEntidad);
            if (reciente) {
                operacion = reciente;
            } else {
                operacion = {
                    tipo: actual.tipo,
                    id: actual.idEntidad,
                    idTipoActividad: actual.idTipoActividad,
                    idCicloCultivo: actual.payload ? actual.payload.idCicloCultivo : null,
                    fecha: actual.fecha,
                    etiqueta: actual.etiqueta
                };
            }
        }
        var nuevaFoto = !!fotoSeleccionada;
        var adjuntoMeta = null;
        if (nuevaFoto) {
            adjuntoMeta = fotoSeleccionada.adjunto;
        } else if (!fotoQuitada) {
            if (itemAnterior && itemAnterior.adjunto) {
                adjuntoMeta = itemAnterior.adjunto;
            } else if (editando.adjuntoActual) {
                adjuntoMeta = editando.adjuntoActual;
            }
        }
        var armado = core().construirItemActualizar(tipo, operacion, datos, bootstrap, {
            adjunto: adjuntoMeta
        });
        if (!armado.valido) {
            mostrarAlerta(armado.errores.join(' '), 'danger');
            return Promise.resolve();
        }
        var item = Object.assign({}, armado.item);
        var colaPrevia = colaActual;
        var preparar = Promise.resolve({ ok: true, movido: false });
        if (nuevaFoto) {
            preparar = guardarAdjunto(item.claveIdempotencia, fotoSeleccionada.blob).then(function () {
                return { ok: true, movido: false };
            }, function () {
                return { ok: false, movido: false };
            });
        } else if (adjuntoMeta && itemAnterior && itemAnterior.adjunto
            && claveAnterior && claveAnterior !== item.claveIdempotencia) {
            preparar = moverAdjunto(claveAnterior, item.claveIdempotencia).then(function (movido) {
                return { ok: movido, movido: movido };
            });
        }
        return preparar.then(function (fotoRes) {
            if (!fotoRes.ok && adjuntoMeta) {
                item.adjunto = null;
            }
            var guardar = esOrigenReciente
                ? ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().agregar(item);
                })
                : ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().reemplazar(claveAnterior, item);
                });
            return guardar.then(function (res) {
                var guardado = esOrigenReciente ? res.agregado : res.actualizado;
                if (!guardado) {
                    if (nuevaFoto && fotoRes.ok) {
                        eliminarAdjunto(item.claveIdempotencia);
                    }
                    mostrarAlerta('No se pudo guardar la actualización en la cola.', 'warning');
                    return res;
                }
                return limpiarAdjuntosRemovidos(colaPrevia, res.cola, item.claveIdempotencia).then(function () {
                    colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                    renderCola();
                    actualizarContador();
                    reiniciarModoNuevo();
                    if (adjuntoMeta && !fotoRes.ok) {
                        mostrarAlerta('Cambios guardados en la cola, pero no se pudo guardar la foto en este dispositivo.', 'warning');
                    } else {
                        mostrarAlerta('Cambios guardados en la cola.', 'success');
                    }
                    return res;
                });
            });
        }).catch(function () {
            mostrarAlerta('No se pudo guardar la actualización en la cola local.', 'danger');
            return null;
        });
    }

    function guardarEdicion() {
        if (!editando || !bootstrapActual) {
            return Promise.resolve();
        }
        var tipo = tipoSeleccionado();
        var datos = recolectarFormulario();
        if (editando.origen === 'cola' && editando.accion === 'crear'
            && (editando.idEntidad === null || editando.idEntidad === undefined)) {
            return guardarEdicionCrear(tipo, datos, bootstrapActual);
        }
        return guardarEdicionActualizar(tipo, datos, bootstrapActual);
    }

    function encolar(evento) {
        if (evento && typeof evento.preventDefault === 'function') {
            evento.preventDefault();
        }
        if (!core() || !bootstrapActual) {
            mostrarAlerta('No hay datos offline disponibles. Conectate y recargá la página.', 'warning');
            return Promise.resolve();
        }
        return esperarFotoPendiente().then(function () {
            if (editando) {
                return guardarEdicion();
            }
            return guardarNuevaOperacion();
        });
    }

    /* ---------- GPS ---------- */

    function usarUbicacion() {
        var nav = window.navigator;
        if (!nav || !nav.geolocation || typeof nav.geolocation.getCurrentPosition !== 'function') {
            $('#offlineGpsEstado').text('La geolocalización no está disponible en este dispositivo.');
            return;
        }
        $('#offlineGpsEstado').text('Obteniendo ubicación...');
        nav.geolocation.getCurrentPosition(function (posicion) {
            var coords = posicion && posicion.coords ? posicion.coords : {};
            var actualizada = core().agregarGpsAObservacion(
                $('#offlineObservacion').val(),
                coords.latitude,
                coords.longitude
            );
            $('#offlineObservacion').val(actualizada);
            $('#offlineGpsEstado').text('Ubicación agregada a la observación.');
        }, function () {
            $('#offlineGpsEstado').text('No se pudo obtener la ubicación. Podés continuar sin GPS.');
        });
    }

    /* ---------- Cola: acciones y sincronización ---------- */

    function eliminarItem(clave) {
        return confirmarAccion('¿Eliminar esta operación de la cola? No se enviará al servidor.')
            .then(function (confirmado) {
                if (!confirmado) {
                    return null;
                }
                return ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().eliminar(clave);
                }).then(function (res) {
                    colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                    if (res.eliminado) {
                        if (editando && editando.origen === 'cola' && editando.clave === clave) {
                            reiniciarModoNuevo();
                        }
                        return eliminarAdjunto(clave).then(function () {
                            renderCola();
                            actualizarContador();
                            return res;
                        });
                    }
                    renderCola();
                    actualizarContador();
                    return res;
                }).catch(function () {
                    mostrarAlerta('No se pudo eliminar la operación de la cola local.', 'danger');
                    return null;
                });
            });
    }

    function eliminarReciente(tipo, id) {
        var reciente = encontrarReciente(tipo, id);
        if (!reciente) {
            mostrarAlerta('La operación reciente ya no está disponible.', 'warning');
            return Promise.resolve(false);
        }
        if (!core() || !bootstrapActual) {
            mostrarAlerta('No hay datos offline disponibles.', 'warning');
            return Promise.resolve(false);
        }
        return confirmarAccion('¿Eliminar esta operación? Se enviará la eliminación al sincronizar.')
            .then(function (confirmado) {
                if (!confirmado) {
                    return false;
                }
                var armado = core().construirItemEliminar(reciente, bootstrapActual);
                if (!armado.valido) {
                    mostrarAlerta(armado.errores.join(' '), 'danger');
                    return false;
                }
                var colaPrevia = colaActual;
                return ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().agregar(armado.item);
                }).then(function (res) {
                    if (!res.agregado) {
                        var existente = core().buscarAccionPendienteCola(res.cola, reciente.tipo, reciente.id);
                        mostrarAlerta(
                            existente && existente.accion === 'eliminar'
                                ? 'La operación ya tiene una eliminación pendiente en la cola.'
                                : 'No se pudo agregar la eliminación a la cola.',
                            'info'
                        );
                        return false;
                    }
                    return limpiarAdjuntosRemovidos(colaPrevia, res.cola, armado.item.claveIdempotencia)
                        .then(function () {
                            colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                            renderCola();
                            actualizarContador();
                            mostrarAlerta('Eliminación guardada en la cola. Se sincronizará al recuperar la conexión.', 'success');
                            return true;
                        });
                }).catch(function () {
                    mostrarAlerta('No se pudo guardar la eliminación en la cola local.', 'danger');
                    return false;
                });
            });
    }

    function limpiarPendientes() {
        return confirmarAccion('¿Vaciar todas las operaciones pendientes? Esta acción no se puede deshacer.')
            .then(function (confirmado) {
                if (!confirmado) {
                    return null;
                }
                var claves = clavesDeCola(colaActual);
                return ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().limpiar();
                }).then(function () {
                    colaActual = [];
                    editando = null;
                    limpiarFotoFormulario();
                    actualizarVisualEdicion();
                    return limpiarAdjuntosOffline(claves).then(function () {
                        renderCola();
                        actualizarContador();
                        mostrarAlerta('Se limpió la cola de pendientes.', 'info');
                        return [];
                    });
                }).catch(function () {
                    mostrarAlerta('No se pudo limpiar la cola local.', 'danger');
                    return null;
                });
            });
    }

    function reintentarItem(clave) {
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().reintentar(clave);
        }).then(function (res) {
            colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
            renderCola();
            actualizarContador();
            if (res.actualizado) {
                return sincronizar();
            }
            return null;
        }).catch(function () {
            mostrarAlerta('No se pudo actualizar la operación en la cola local.', 'danger');
            return null;
        });
    }

    function transporteFormData(solicitud) {
        return new Promise(function (resolve) {
            if (typeof window.XMLHttpRequest !== 'function' || typeof window.FormData !== 'function') {
                resolve({ status: 0, response: null });
                return;
            }
            try {
                var xhr = new window.XMLHttpRequest();
                var formData = new window.FormData();
                var campos = solicitud.formData || {};
                if (campos.archivo) {
                    formData.append('archivo', campos.archivo, campos.archivoNombre || 'foto.jpg');
                }
                if (campos.tipo) {
                    formData.append('tipo', String(campos.tipo));
                }
                if (campos.idEntidad !== undefined && campos.idEntidad !== null) {
                    formData.append('idEntidad', String(campos.idEntidad));
                }
                xhr.open(solicitud.type || 'POST', solicitud.url, true);
                var headers = solicitud.headers || {};
                for (var nombre in headers) {
                    if (Object.prototype.hasOwnProperty.call(headers, nombre)) {
                        xhr.setRequestHeader(nombre, headers[nombre]);
                    }
                }
                xhr.onload = function () {
                    var cuerpo = null;
                    try {
                        var texto = typeof xhr.responseText === 'string' ? xhr.responseText : '';
                        cuerpo = texto !== '' ? JSON.parse(texto)
                            : (xhr.response !== undefined ? xhr.response : null);
                    } catch (error) {
                        cuerpo = null;
                    }
                    resolve({
                        status: typeof xhr.status === 'number' ? xhr.status : 0,
                        response: cuerpo
                    });
                };
                xhr.onerror = function () {
                    resolve({ status: 0, response: null });
                };
                xhr.onabort = function () {
                    resolve({ status: 0, response: null });
                };
                xhr.ontimeout = function () {
                    resolve({ status: 0, response: null });
                };
                xhr.send(formData);
            } catch (error) {
                resolve({ status: 0, response: null });
            }
        });
    }

    function transporteAjax(solicitud) {
        if (solicitud && solicitud.formData) {
            return transporteFormData(solicitud);
        }
        return new Promise(function (resolve) {
            $.ajax({
                url: solicitud.url,
                type: solicitud.type,
                contentType: solicitud.contentType,
                dataType: solicitud.dataType,
                data: solicitud.data,
                headers: solicitud.headers,
                success: function (respuesta, textStatus, xhr) {
                    resolve({
                        status: xhr && typeof xhr.status === 'number' ? xhr.status : 200,
                        response: respuesta
                    });
                },
                error: function (xhr) {
                    resolve({
                        status: xhr && typeof xhr.status === 'number' ? xhr.status : 0,
                        response: xhr && xhr.responseJSON ? xhr.responseJSON : null
                    });
                }
            });
        });
    }

    function refrescarContextoParaSync() {
        return new Promise(function (resolve) {
            $.ajax({
                url: '/Offline/Datos',
                type: 'GET',
                dataType: 'json',
                cache: false,
                success: function (respuesta) {
                    resolve({ ok: true, respuesta: respuesta });
                },
                error: function (xhr) {
                    var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
                        ? String(xhr.responseJSON.message)
                        : '';
                    resolve({
                        ok: false,
                        transitorio: esFalloTransitorio(xhr),
                        mensaje: mensaje,
                        xhr: xhr
                    });
                }
            });
        }).then(function (resultado) {
            if (!resultado.ok) {
                if (resultado.transitorio) {
                    mostrarAlerta(
                        resultado.mensaje !== ''
                            ? resultado.mensaje
                            : 'No se pudieron actualizar los datos offline para sincronizar.',
                        'warning'
                    );
                    return false;
                }
                return invalidarBootstrapCacheado(mensajeErrorDatos(resultado.xhr)).then(function () {
                    return false;
                });
            }
            var proceso = core().procesarRespuestaDatos(bootstrapActual, resultado.respuesta);
            if (!proceso.ok) {
                return invalidarBootstrapCacheado(proceso.mensaje).then(function () {
                    return false;
                });
            }
            if (proceso.cambioIdentidad) {
                return aplicarBootstrapNuevo(proceso).then(function () {
                    return false;
                });
            }
            csrfTokenActual = proceso.csrfToken;
            bootstrapActual = proceso.bootstrap;
            if (csrfTokenActual === '') {
                mostrarAlerta('No se pudo obtener el token de seguridad para sincronizar. Recargá la página.', 'danger');
                return false;
            }
            return true;
        });
    }

    function persistirAccionSync(accion) {
        return ejecutarEnAlmacen(function () {
            if (accion.tipo === 'eliminar') {
                return obtenerAlmacen().eliminar(accion.clave).then(function (res) {
                    colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                    return eliminarAdjunto(accion.clave).then(function () {
                        return res;
                    });
                });
            }
            if (accion.tipo === 'actualizarItem' && accion.item) {
                return obtenerAlmacen().reemplazar(accion.clave, accion.item).then(function (res) {
                    colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                    return res;
                });
            }
            return obtenerAlmacen().marcarError(accion.clave, accion.mensaje).then(function (res) {
                colaActual = core().filtrarColaPorIdentidad(res.cola, bootstrapActual);
                return res;
            });
        });
    }

    function recargarCola() {
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().cargar().then(function (cola) {
                colaActual = core().filtrarColaPorIdentidad(cola, bootstrapActual);
                renderCola();
                actualizarContador();
                return colaActual;
            });
        });
    }

    function sincronizarConAlmacen() {
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().cargar();
        }).then(function (cola) {
            var filtrada = core().filtrarColaPorIdentidad(cola, bootstrapActual);
            return core().sincronizarCola({
                cola: filtrada,
                transporte: transporteAjax,
                tokenCsrf: csrfTokenActual,
                idLicencia: bootstrapActual.idLicencia,
                idUsuario: bootstrapActual.idUsuario,
                idCampania: bootstrapActual.idCampania,
                persistir: persistirAccionSync,
                obtenerAdjunto: function (item) {
                    return leerAdjunto(item.claveIdempotencia);
                },
                eliminarAdjunto: function (clave) {
                    return eliminarAdjunto(clave);
                }
            });
        });
    }

    function refrescarBootstrapTrasSync() {
        if (!enLinea() || !bootstrapActual) {
            return Promise.resolve(null);
        }
        return new Promise(function (resolve) {
            $.ajax({
                url: '/Offline/Datos',
                type: 'GET',
                dataType: 'json',
                cache: false,
                success: function (respuesta) {
                    resolve(respuesta);
                },
                error: function () {
                    resolve(null);
                }
            });
        }).then(function (respuesta) {
            if (!respuesta) {
                return null;
            }
            var proceso = core().procesarRespuestaDatos(bootstrapActual, respuesta);
            if (!proceso.ok) {
                return null;
            }
            if (proceso.cambioIdentidad) {
                return aplicarBootstrapNuevo(proceso).then(function () {
                    return true;
                });
            }
            bootstrapActual = proceso.bootstrap;
            if (proceso.csrfToken !== '') {
                csrfTokenActual = proceso.csrfToken;
            }
            return Promise.all([
                escribirValor(core().CLAVE_BOOTSTRAP, proceso.bootstrap),
                guardarIdentidadOffline(core().identidadDe(proceso.bootstrap))
            ]).catch(function () {
                return null;
            }).then(function () {
                renderRecientes();
                return true;
            });
        }).catch(function () {
            return null;
        });
    }

    function mostrarResultadoSync(resultado) {
        if (resultado.requiereSesion) {
            mostrarAlerta(resultado.mensaje, 'warning');
            return;
        }
        if (resultado.detenidoPorRed) {
            if (resultado.exitosos > 0) {
                mostrarAlerta(
                    resultado.mensaje + ' Se sincronizaron ' + resultado.exitosos + ' operaciones.',
                    'warning'
                );
            } else {
                mostrarAlerta(resultado.mensaje, 'warning');
            }
            return;
        }
        if (resultado.errores > 0) {
            mostrarAlerta(
                (resultado.exitosos > 0
                    ? 'Se sincronizaron ' + resultado.exitosos + ' operaciones. '
                    : '') + 'No se pudieron sincronizar ' + resultado.errores + ' operaciones. Revisá los errores en la cola.',
                'danger'
            );
            return;
        }
        if (resultado.exitosos > 0) {
            var texto = resultado.exitosos === 1
                ? 'Se sincronizó 1 operación.'
                : 'Se sincronizaron ' + resultado.exitosos + ' operaciones.';
            mostrarAlerta(texto, 'success');
            return;
        }
        mostrarAlerta('No hay operaciones pendientes para sincronizar.', 'info');
    }

    function sincronizar() {
        if (!core() || sincronizando || !bootstrapActual) {
            return Promise.resolve();
        }
        var conteo = core().contarEstadosCola(colaActual);
        if (conteo.pendientes === 0) {
            mostrarAlerta(
                conteo.errores > 0
                    ? 'No hay pendientes nuevos para sincronizar; revisá los errores de la cola.'
                    : 'No hay operaciones pendientes para sincronizar.',
                'info'
            );
            return Promise.resolve();
        }
        if (!enLinea()) {
            mostrarAlerta('Seguís sin conexión. Las operaciones quedan guardadas para sincronizar después.', 'warning');
            return Promise.resolve();
        }

        sincronizando = true;
        var $boton = $('#btnOfflineSincronizar');
        $boton.prop('disabled', true);
        return refrescarContextoParaSync()
            .then(function (contextoListo) {
                if (!contextoListo) {
                    return null;
                }
                return sincronizarConAlmacen();
            })
            .then(function (resultado) {
                if (!resultado) {
                    return null;
                }
                return recargarCola().then(function () {
                    mostrarResultadoSync(resultado);
                    return resultado;
                });
            })
            .then(function (resultado) {
                if (!resultado || resultado.exitosos <= 0) {
                    return resultado;
                }
                return refrescarBootstrapTrasSync().then(function () {
                    return resultado;
                });
            })
            .catch(function () {
                mostrarAlerta('No se pudo completar la sincronización.', 'danger');
                return null;
            })
            .then(function (resultado) {
                sincronizando = false;
                $boton.prop('disabled', false);
                return resultado;
            });
    }

    /* ---------- Limpieza externa / eventos ---------- */

    function alCambiarAlmacen(evento) {
        var clave = evento && typeof evento.key === 'string' ? evento.key : '';
        var esAdjunto = clave.indexOf(PREFIJO_ADJUNTO_LOCAL) === 0;
        var esLimpieza = !!evento && (evento.key === null || evento.key === undefined
            || (clave.indexOf('agroform-offline') === 0 && !esAdjunto));
        if (!esLimpieza || (evento.newValue !== null && evento.newValue !== undefined)) {
            return;
        }
        bootstrapActual = null;
        csrfTokenActual = '';
        colaActual = [];
        editando = null;
        limpiarFotoFormulario();
        actualizarVisualEdicion();
        renderCola();
        actualizarContador();
        mostrarSinDatos('Los datos offline se borraron en este dispositivo. Volvé a ingresar y recargá la página.');
    }

    function configurarLimpiezaExterna() {
        if (typeof window.addEventListener === 'function') {
            window.addEventListener('storage', alCambiarAlmacen);
        }
    }

    function archivoDeEvento(evento, contexto) {
        if (evento && evento.target && evento.target.files && evento.target.files.length > 0) {
            return evento.target.files[0];
        }
        if (contexto && contexto.files && contexto.files.length > 0) {
            return contexto.files[0];
        }
        return null;
    }

    function configurarEventos() {
        $('#offlineTipoOperacion').on('change', actualizarCamposPorTipo);
        $('#formOfflineOperacion').on('submit', encolar);
        $('#offlineEsDolar').on('change', actualizarMoneda);
        $('#btnOfflineGps').on('click', usarUbicacion);
        $('#offlineFoto').on('change', function (evento) {
            var archivo = archivoDeEvento(evento, this);
            if (archivo) {
                promesaFoto = seleccionarFoto(archivo);
            }
        });
        $('#btnOfflineQuitarFoto').on('click', function () {
            quitarFotoSeleccionada();
        });
        $('#btnOfflineCancelarEdicion').on('click', function () {
            cancelarEdicion();
        });
        $('#btnOfflineSincronizar').on('click', function () {
            sincronizar();
        });
        $('#btnOfflineLimpiar').on('click', function () {
            limpiarPendientes();
        });
        $('#offlineColaBody').on('click', '.btn-offline-eliminar', function () {
            eliminarItem(String($(this).attr('data-clave') || ''));
        });
        $('#offlineColaBody').on('click', '.btn-offline-reintentar', function () {
            reintentarItem(String($(this).attr('data-clave') || ''));
        });
        $('#offlineColaBody').on('click', '.btn-offline-editar', function () {
            editarItemCola(String($(this).attr('data-clave') || ''));
        });
        $('#offlineRecientesBody').on('click', '.btn-offline-editar-reciente', function () {
            editarReciente(
                String($(this).attr('data-tipo') || ''),
                String($(this).attr('data-id') || '')
            );
        });
        $('#offlineRecientesBody').on('click', '.btn-offline-eliminar-reciente', function () {
            eliminarReciente(
                String($(this).attr('data-tipo') || ''),
                String($(this).attr('data-id') || '')
            );
        });
        $(window).on('online', function () {
            actualizarEstadoConexion();
            if (core() && core().contarEstadosCola(colaActual).pendientes > 0) {
                sincronizar();
            }
        });
        $(window).on('offline', function () {
            actualizarEstadoConexion();
        });
    }

    function inicializar() {
        if (inicializado || !core()) {
            return;
        }
        inicializado = true;
        actualizarEstadoConexion();
        configurarLimpiezaExterna();
        configurarEventos();
        actualizarCamposPorTipo();
        actualizarMoneda();
        actualizarContador();
        iniciarCargaDatos();
    }

    $(document).ready(function () {
        if (core()) {
            inicializar();
        }
    });

    window.Offline = {
        inicializar: inicializar,
        sincronizar: sincronizar,
        encolar: encolar,
        limpiarPendientes: limpiarPendientes,
        eliminarItem: eliminarItem,
        reintentarItem: reintentarItem,
        usarUbicacion: usarUbicacion,
        recolectarFormulario: recolectarFormulario,
        cargarDatos: cargarDatos,
        editarReciente: editarReciente,
        eliminarReciente: eliminarReciente,
        editarItemCola: editarItemCola,
        cancelarEdicion: cancelarEdicion,
        seleccionarFoto: seleccionarFoto,
        comprimirFoto: comprimirFoto,
        validarArchivoFoto: validarArchivoFoto,
        quitarFotoSeleccionada: quitarFotoSeleccionada,
        leerAdjunto: leerAdjunto,
        guardarAdjunto: guardarAdjunto,
        eliminarAdjunto: eliminarAdjunto,
        claveAdjunto: claveAdjuntoOffline,
        renderRecientes: renderRecientes
    };
})(window, document, jQuery);
