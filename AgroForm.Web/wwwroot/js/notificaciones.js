/*
 * Campana de avisos de lluvia automática + mini modal de confirmación.
 * Requiere jQuery, Bootstrap 5, site.js y notificaciones-core.js.
 */
(function (window, $) {
    'use strict';

    var URL_GET_PENDIENTES = '/Notificacion/GetPendientes';
    var URL_GET_AVISO = '/Notificacion/GetAvisoLluvia/';
    var URL_CONFIRMAR = '/Notificacion/ConfirmarLluvia';
    var URL_MARCAR_LEIDA = '/Notificacion/MarcarLeida/';
    var INTERVALO_POLLING_MS = 60000;

    var avisosPendientes = [];
    var avisoActual = null;
    var cargandoPendientes = false;
    var recargarPendientesPendiente = false;
    var cargandoAviso = false;
    var confirmando = false;
    var modalAbierto = false;
    var primeraCargaRealizada = false;
    var idsAvisosConocidos = {};
    var htmlBotonConfirmarOriginal = null;
    var inicializado = false;
    var timerPolling = null;

    function obtenerCore() {
        return window.NotificacionesLluviaCore || null;
    }

    function formatearFecha(valor) {
        var core = obtenerCore();
        if (core && typeof core.formatearFechaCorta === 'function') {
            return core.formatearFechaCorta(valor);
        }
        if (!valor) {
            return '';
        }
        return String(valor).split('T')[0];
    }

    function textoBadge(cantidad) {
        var core = obtenerCore();
        if (core && typeof core.textoBadge === 'function') {
            return core.textoBadge(cantidad);
        }
        if (!cantidad || cantidad <= 0) {
            return '';
        }
        return cantidad > 9 ? '9+' : String(cantidad);
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return xhr.responseJSON.message;
        }
        return porDefecto;
    }

    function obtenerModalElemento() {
        return document.getElementById('modalAvisoLluvia');
    }

    function obtenerModalAviso() {
        var el = obtenerModalElemento();
        if (!el || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(el);
    }

    function esModalVisible() {
        return modalAbierto;
    }

    function ocultarModalAviso() {
        modalAbierto = false;
        var modal = obtenerModalAviso();
        if (modal) {
            modal.hide();
        }
    }

    function ocultarDropdownNotificaciones() {
        var boton = document.getElementById('btnNotificaciones');
        if (!boton) {
            return;
        }
        if (window.bootstrap && window.bootstrap.Dropdown) {
            var instancia = window.bootstrap.Dropdown.getInstance(boton);
            if (instancia) {
                instancia.hide();
                return;
            }
        }
        var menu = document.getElementById('notificacionesDropdown');
        if (menu) {
            menu.classList.remove('show');
        }
        boton.setAttribute('aria-expanded', 'false');
    }

    function restaurarBotonConfirmar() {
        var $boton = $('#btnConfirmarAvisoLluvia');
        if (!$boton.length) {
            return;
        }
        if (htmlBotonConfirmarOriginal !== null) {
            $boton.html(htmlBotonConfirmarOriginal);
        }
        $boton.prop('disabled', false);
    }

    function actualizarBadge() {
        var $badge = $('#notificacionesBadge');
        var cantidad = avisosPendientes.length;
        var texto = textoBadge(cantidad);

        if ($badge.length) {
            if (!texto) {
                $badge.addClass('d-none').text('');
            } else {
                $badge.removeClass('d-none').text(texto);
            }
        }

        var $boton = $('#btnNotificaciones');
        if ($boton.length) {
            var etiqueta = cantidad > 0
                ? 'Avisos de lluvia (' + cantidad + ' pendiente' + (cantidad === 1 ? '' : 's') + ')'
                : 'Avisos de lluvia';
            $boton.attr('title', etiqueta).attr('aria-label', etiqueta);
        }
    }

    function renderizarListaNotificaciones() {
        var $lista = $('#listaNotificaciones');
        if (!$lista.length) {
            return;
        }

        $lista.empty();

        if (avisosPendientes.length === 0) {
            $lista.append(
                $('<div>', { id: 'notificacionesVacio', class: 'text-center text-muted small py-3' })
                    .text('No tenés avisos pendientes.')
            );
            return;
        }

        $.each(avisosPendientes, function (_, aviso) {
            var $item = $('<div>', { class: 'notificacion-item border rounded p-2 mb-2' });

            var $cabecera = $('<div>', { class: 'd-flex justify-content-between align-items-center mb-1' });
            var $fecha = $('<span>', { class: 'small fw-semibold text-muted' });
            $fecha.append($('<i>', { class: 'ph ph-calendar-blank me-1' }));
            $fecha.append(document.createTextNode(formatearFecha(aviso.fechaReferencia)));
            $cabecera.append($fecha);

            if (aviso.cantidadCampos !== undefined && aviso.cantidadCampos !== null) {
                var cantidadCampos = Number(aviso.cantidadCampos);
                if (!isNaN(cantidadCampos)) {
                    $cabecera.append(
                        $('<span>', { class: 'badge text-bg-light' })
                            .text(cantidadCampos + (cantidadCampos === 1 ? ' campo' : ' campos'))
                    );
                }
            }
            $item.append($cabecera);

            $item.append(
                $('<div>', { class: 'small mb-2' }).text(aviso.mensaje || '')
            );

            var $acciones = $('<div>', { class: 'd-flex gap-2 justify-content-end' });
            var $btnRevisar = $('<button>', {
                type: 'button',
                class: 'btn btn-sm btn-primary btn-revisar-aviso',
                'data-id': aviso.id
            });
            $btnRevisar.append($('<i>', { class: 'ph ph-eye me-1' }));
            $btnRevisar.append(document.createTextNode('Revisar'));
            $acciones.append($btnRevisar);

            var $btnDescartar = $('<button>', {
                type: 'button',
                class: 'btn btn-sm btn-outline-secondary btn-descartar-aviso',
                'data-id': aviso.id,
                title: 'Descartar aviso sin confirmar'
            });
            $btnDescartar.append($('<i>', { class: 'ph ph-x me-1' }));
            $btnDescartar.append(document.createTextNode('Descartar'));
            $acciones.append($btnDescartar);

            $item.append($acciones);
            $lista.append($item);
        });
    }

    function cerrarModalSiAvisoNoPendiente() {
        if (!esModalVisible() || confirmando || cargandoAviso || !avisoActual) {
            return;
        }

        var idActual = Number(avisoActual.id);
        var siguePendiente = false;

        $.each(avisosPendientes, function (_, aviso) {
            if (Number(aviso.id) === idActual) {
                siguePendiente = true;
                return false;
            }
        });

        if (!siguePendiente) {
            ocultarModalAviso();
            avisoActual = null;
        }
    }

    function procesarAutoApertura() {
        var nuevos = [];

        $.each(avisosPendientes, function (_, aviso) {
            if (!aviso || aviso.id === undefined || aviso.id === null) {
                return;
            }
            var clave = String(aviso.id);
            if (!idsAvisosConocidos[clave]) {
                nuevos.push(aviso);
            }
        });

        var esPrimeraCarga = !primeraCargaRealizada;
        primeraCargaRealizada = true;

        $.each(avisosPendientes, function (_, aviso) {
            if (aviso && aviso.id !== undefined && aviso.id !== null) {
                idsAvisosConocidos[String(aviso.id)] = true;
            }
        });

        if (cargandoAviso || esModalVisible() || avisosPendientes.length === 0) {
            return;
        }

        if (esPrimeraCarga) {
            if (avisosPendientes[0] && avisosPendientes[0].id !== undefined && avisosPendientes[0].id !== null) {
                abrirAviso(avisosPendientes[0].id);
            }
            return;
        }

        if (nuevos.length > 0) {
            abrirAviso(nuevos[0].id);
        }
    }

    function cargarPendientes() {
        if (cargandoPendientes) {
            recargarPendientesPendiente = true;
            return;
        }

        cargandoPendientes = true;
        recargarPendientesPendiente = false;

        $.ajax({
            url: URL_GET_PENDIENTES,
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                var lista = [];
                if (response && response.success && Array.isArray(response.listObject)) {
                    lista = response.listObject;
                }

                avisosPendientes = lista;
                actualizarBadge();
                renderizarListaNotificaciones();
                cerrarModalSiAvisoNoPendiente();
                procesarAutoApertura();
            },
            error: function () {
                // El polling no debe mostrar errores transitorios al usuario.
            },
            complete: function () {
                cargandoPendientes = false;
                if (recargarPendientesPendiente) {
                    recargarPendientesPendiente = false;
                    cargarPendientes();
                }
            }
        });
    }

    function renderizarAviso(aviso, items) {
        var fecha = formatearFecha(aviso.fechaReferencia);
        var titulo = 'Lluvia registrada automáticamente';
        if (fecha) {
            titulo += ' — ' + fecha;
        }

        $('#modalAvisoLluviaLabel').text(titulo);
        $('#avisoLluviaMensaje').text(aviso.mensaje || '');

        var $tbody = $('#tblAvisoLluviaBody');
        $tbody.empty();

        $.each(items, function (indice, item) {
            var $fila = $('<tr>');

            $fila.append(
                $('<td>', { class: 'fw-semibold' }).text(item.campoNombre || 'Campo sin nombre')
            );

            $fila.append(
                $('<td>').text(formatearFecha(item.fecha))
            );

            var $inputMilimetros = $('<input>', {
                type: 'number',
                class: 'form-control form-control-sm aviso-lluvia-mm',
                step: '0.1',
                min: '0.1',
                max: '999.9',
                inputmode: 'decimal',
                'aria-label': 'Lluvia en milímetros'
            });
            $inputMilimetros.attr(
                'data-id-registro',
                item.idRegistroClima !== undefined && item.idRegistroClima !== null
                    ? String(item.idRegistroClima)
                    : ''
            );
            if (item.milimetros !== undefined && item.milimetros !== null) {
                $inputMilimetros.val(item.milimetros);
            }
            $fila.append($('<td>').append($inputMilimetros));

            var inputId = 'avisoLluviaGranizo-' + indice;
            var $switch = $('<div>', { class: 'form-check form-switch d-inline-block mb-0' });
            var $checkbox = $('<input>', {
                type: 'checkbox',
                class: 'form-check-input aviso-lluvia-granizo',
                role: 'switch',
                id: inputId
            }).prop('checked', item.huboGranizo === true);
            $switch.append($checkbox);
            $switch.append($('<label>', { class: 'form-check-label small' }).attr('for', inputId).text('Sí'));
            $fila.append($('<td>', { class: 'text-center' }).append($switch));

            $tbody.append($fila);
        });
    }

    function abrirAviso(id) {
        var idNumero = Number(id);
        if (!Number.isInteger(idNumero) || idNumero <= 0) {
            mostrarError('El identificador del aviso es inválido.');
            return;
        }

        if (cargandoAviso) {
            return;
        }

        cargandoAviso = true;

        $.ajax({
            url: URL_GET_AVISO + idNumero,
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || !response.success || !response.object) {
                    mostrarError((response && response.message) || 'No se pudo cargar el aviso de lluvia.');
                    return;
                }

                var aviso = response.object;
                var items = Array.isArray(aviso.items) ? aviso.items : [];

                if (items.length === 0) {
                    if (avisoActual && Number(avisoActual.id) === idNumero) {
                        ocultarModalAviso();
                        avisoActual = null;
                    }
                    cargarPendientes();
                    return;
                }

                renderizarAviso(aviso, items);

                avisoActual = {
                    id: idNumero,
                    idNotificacion: aviso.idNotificacion !== undefined && aviso.idNotificacion !== null
                        ? aviso.idNotificacion
                        : aviso.id,
                    fechaReferencia: aviso.fechaReferencia,
                    mensaje: aviso.mensaje,
                    items: items
                };

                var modal = obtenerModalAviso();
                if (modal) {
                    modalAbierto = true;
                    modal.show();
                }
            },
            error: function (xhr) {
                mostrarError(obtenerMensajeError(xhr, 'No se pudo cargar el aviso de lluvia.'));
            },
            complete: function () {
                cargandoAviso = false;
            }
        });
    }

    function confirmarAviso() {
        if (confirmando) {
            return;
        }

        if (!avisoActual) {
            mostrarError('No hay un aviso de lluvia abierto.');
            return;
        }

        var core = obtenerCore();
        if (!core || typeof core.construirPayloadConfirmacion !== 'function') {
            mostrarError('No se pudo validar el aviso de lluvia.');
            return;
        }

        var items = [];
        $('#tblAvisoLluviaBody tr').each(function () {
            var $fila = $(this);
            var $inputMilimetros = $fila.find('.aviso-lluvia-mm');
            if (!$inputMilimetros.length) {
                return;
            }

            items.push({
                idRegistroClima: $inputMilimetros.attr('data-id-registro'),
                milimetros: $inputMilimetros.val(),
                huboGranizo: $fila.find('.aviso-lluvia-granizo').prop('checked') === true
            });
        });

        var resultado = core.construirPayloadConfirmacion(avisoActual.idNotificacion, items);
        if (!resultado || !resultado.valido) {
            var errores = resultado && Array.isArray(resultado.errores) ? resultado.errores : [];
            mostrarError(errores.length > 0 ? errores[0] : 'Revisá los datos ingresados.');
            return;
        }

        confirmando = true;

        var $boton = $('#btnConfirmarAvisoLluvia');
        if (htmlBotonConfirmarOriginal === null) {
            htmlBotonConfirmarOriginal = $boton.html();
        }
        $boton.prop('disabled', true).html(
            '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span>Guardando...'
        );

        $.ajax({
            url: URL_CONFIRMAR,
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(resultado.payload),
            success: function (response) {
                confirmando = false;
                restaurarBotonConfirmar();

                if (response && response.success) {
                    mostrarExito(response.message || 'Datos confirmados');
                    ocultarModalAviso();
                    avisoActual = null;
                    cargarPendientes();
                } else {
                    mostrarError((response && response.message) || 'No se pudo confirmar el aviso de lluvia.');
                }
            },
            error: function (xhr) {
                confirmando = false;
                restaurarBotonConfirmar();
                mostrarError(obtenerMensajeError(xhr, 'No se pudo confirmar el aviso de lluvia.'));
            }
        });
    }

    function marcarLeida(id) {
        var idNumero = Number(id);
        if (!Number.isInteger(idNumero) || idNumero <= 0) {
            return;
        }

        mostrarConfirmacion(
            '¿Descartar este aviso sin confirmar los datos de lluvia?',
            'Descartar aviso'
        ).then(function (result) {
            if (!result.isConfirmed) {
                return;
            }

            $.ajax({
                url: URL_MARCAR_LEIDA + idNumero,
                type: 'POST',
                dataType: 'json',
                success: function (response) {
                    if (response && response.success) {
                        mostrarExito(response.message || 'Aviso descartado');
                        if (avisoActual && Number(avisoActual.id) === idNumero) {
                            ocultarModalAviso();
                            avisoActual = null;
                        }
                        cargarPendientes();
                    } else {
                        mostrarError((response && response.message) || 'No se pudo descartar el aviso.');
                    }
                },
                error: function (xhr) {
                    mostrarError(obtenerMensajeError(xhr, 'No se pudo descartar el aviso.'));
                }
            });
        });
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        var $botonConfirmar = $('#btnConfirmarAvisoLluvia');
        if ($botonConfirmar.length) {
            htmlBotonConfirmarOriginal = $botonConfirmar.html();
            $botonConfirmar.on('click', function (event) {
                event.preventDefault();
                confirmarAviso();
            });
        }

        var modalElemento = obtenerModalElemento();
        if (modalElemento) {
            modalElemento.addEventListener('hide.bs.modal', function () {
                modalAbierto = false;
            });
            modalElemento.addEventListener('hidden.bs.modal', function () {
                modalAbierto = false;
                if (!confirmando) {
                    avisoActual = null;
                    restaurarBotonConfirmar();
                }
            });
        }

        $('#listaNotificaciones').on('click', '.btn-revisar-aviso', function (event) {
            event.preventDefault();
            event.stopPropagation();
            var id = $(this).attr('data-id');
            ocultarDropdownNotificaciones();
            abrirAviso(id);
        });

        $('#listaNotificaciones').on('click', '.btn-descartar-aviso', function (event) {
            event.preventDefault();
            event.stopPropagation();
            var id = $(this).attr('data-id');
            ocultarDropdownNotificaciones();
            marcarLeida(id);
        });

        if (!timerPolling) {
            timerPolling = window.setInterval(function () {
                if (document.hidden) {
                    return;
                }
                cargarPendientes();
            }, INTERVALO_POLLING_MS);
        }

        document.addEventListener('visibilitychange', function () {
            if (!document.hidden) {
                cargarPendientes();
            }
        });

        window.addEventListener('focus', function () {
            cargarPendientes();
        });

        cargarPendientes();
    }

    window.NotificacionesLluvia = {
        cargarPendientes: cargarPendientes,
        abrirAviso: abrirAviso,
        confirmarAviso: confirmarAviso,
        marcarLeida: marcarLeida,
        inicializar: inicializar,
        obtenerAvisosPendientes: function () {
            return avisosPendientes.slice();
        },
        obtenerAvisoActual: function () {
            return avisoActual;
        },
        esModalVisible: esModalVisible
    };

    $(document).ready(function () {
        inicializar();
    });
})(window, jQuery);
