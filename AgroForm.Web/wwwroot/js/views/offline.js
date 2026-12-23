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
        if (status === 401 || status === 403) {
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
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().limpiar();
        }).catch(function () {
            return null;
        }).then(function () {
            return limpiarCachePersistido();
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
                        return filtrada;
                    }, function () {
                        mostrarAlerta('No se pudieron actualizar los datos de la cola local.', 'warning');
                        return filtrada;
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
        return datos;
    }

    function limpiarCamposOperacion() {
        $('#offlineCosto').val('');
        $('#offlineObservacion').val('');
        $('#offlineGpsEstado').text('');
        $('#offlinePulverizacionCondiciones').val('');
        $('.offline-campos-tipo input[type="number"]').val('');
        $('.offline-campos-tipo select').val('');
    }

    function encolar(evento) {
        if (evento && typeof evento.preventDefault === 'function') {
            evento.preventDefault();
        }
        if (!core() || !bootstrapActual) {
            mostrarAlerta('No hay datos offline disponibles. Conectate y recargá la página.', 'warning');
            return Promise.resolve();
        }
        var armado = core().construirItemCola(
            tipoSeleccionado(),
            recolectarFormulario(),
            bootstrapActual
        );
        if (!armado.valido) {
            mostrarAlerta(armado.errores.join(' '), 'danger');
            return Promise.resolve();
        }
        return ejecutarEnAlmacen(function () {
            return obtenerAlmacen().agregar(armado.item);
        }).then(function (resultado) {
            if (!resultado.agregado) {
                mostrarAlerta('La operación ya estaba en la cola.', 'info');
                return;
            }
            colaActual = core().filtrarColaPorIdentidad(resultado.cola, bootstrapActual);
            renderCola();
            actualizarContador();
            ocultarAlerta();
            mostrarAlerta('Operación guardada en la cola. Se sincronizará al recuperar la conexión.', 'success');
            limpiarCamposOperacion();
        }).catch(function () {
            mostrarAlerta('No se pudo guardar la operación en la cola local.', 'danger');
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
                    renderCola();
                    actualizarContador();
                    return res;
                }).catch(function () {
                    mostrarAlerta('No se pudo eliminar la operación de la cola local.', 'danger');
                    return null;
                });
            });
    }

    function limpiarPendientes() {
        return confirmarAccion('¿Vaciar todas las operaciones pendientes? Esta acción no se puede deshacer.')
            .then(function (confirmado) {
                if (!confirmado) {
                    return null;
                }
                return ejecutarEnAlmacen(function () {
                    return obtenerAlmacen().limpiar();
                }).then(function () {
                    colaActual = [];
                    renderCola();
                    actualizarContador();
                    mostrarAlerta('Se limpió la cola de pendientes.', 'info');
                    return [];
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

    function transporteAjax(solicitud) {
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
                persistir: persistirAccionSync
            });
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
        var esLimpieza = !!evento && (evento.key === null || evento.key === undefined
            || clave.indexOf('agroform-offline') === 0);
        if (!esLimpieza || (evento.newValue !== null && evento.newValue !== undefined)) {
            return;
        }
        bootstrapActual = null;
        csrfTokenActual = '';
        colaActual = [];
        renderCola();
        actualizarContador();
        mostrarSinDatos('Los datos offline se borraron en este dispositivo. Volvé a ingresar y recargá la página.');
    }

    function configurarLimpiezaExterna() {
        if (typeof window.addEventListener === 'function') {
            window.addEventListener('storage', alCambiarAlmacen);
        }
    }

    function configurarEventos() {
        $('#offlineTipoOperacion').on('change', actualizarCamposPorTipo);
        $('#formOfflineOperacion').on('submit', encolar);
        $('#offlineEsDolar').on('change', actualizarMoneda);
        $('#btnOfflineGps').on('click', usarUbicacion);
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
        cargarDatos: cargarDatos
    };
})(window, document, jQuery);
