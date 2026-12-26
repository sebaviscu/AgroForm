/*
 * Vista Capturas entrantes: bandeja con DataTables, detalle del borrador y
 * acciones confirmar/editar/cancelar/reintentar. Usa $.ajax, CSRF y helper
 * de escape para todo dato dinámico.
 */
(function (window, document, $) {
    'use strict';

    var inicializado = false;
    var tabla = null;
    var capturaActual = null;

    function urlDe(clave, porDefecto) {
        var valor = $('#capturaApp').attr('data-' + clave + '-url');
        return valor ? String(valor) : porDefecto;
    }

    function escapar(valor) {
        if (typeof window.escapeHtml === 'function') {
            return window.escapeHtml(valor);
        }
        return String(valor === null || valor === undefined ? '' : valor)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function cabecerasCsrf() {
        var token = obtenerTokenCsrf();
        if (!token) return {};
        var headers = {};
        headers['X-CSRF-TOKEN'] = token;
        return headers;
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#capturaAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la captura.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function notificarExito(mensaje) {
        mostrarAlerta(mensaje, 'success');
        if (typeof window.mostrarExito === 'function') {
            window.mostrarExito(mensaje);
        }
    }

    function mostrarCarga(mensaje) {
        if (typeof window.mostrarLoading === 'function') {
            window.mostrarLoading(mensaje);
        }
    }

    function ocultarCarga() {
        if (typeof window.cerrarAlertas === 'function') {
            window.cerrarAlertas();
        } else if (window.Swal && typeof window.Swal.close === 'function') {
            window.Swal.close();
        }
    }

    function mensajeDeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string'
            && xhr.responseJSON.message.trim() !== '') {
            return xhr.responseJSON.message;
        }
        return porDefecto;
    }

    function formatearFecha(valor) {
        if (!valor) return '-';
        return String(valor).replace('T', ' ').slice(0, 16);
    }

    function textoResumen(row) {
        if (row && row.borrador && row.borrador.resumen) return row.borrador.resumen;
        if (row && row.error) return row.error;
        if (row && row.texto) return row.texto;
        return '-';
    }

    function accionesDeFila(row) {
        var id = escapar(row.id);
        var botones = '<div class="btn-group btn-group-sm">'
            + '<button type="button" class="btn btn-outline-secondary btn-ver" title="Ver detalle" data-id="' + id + '">'
            + '<i class="ph ph-eye"></i></button>';
        if (row.estado === 'PendienteConfirmacion') {
            botones += '<button type="button" class="btn btn-outline-success btn-confirmar" title="Confirmar" data-id="' + id + '">'
                + '<i class="ph ph-check"></i></button>';
        }
        if (row.estado === 'Error') {
            botones += '<button type="button" class="btn btn-outline-warning btn-reintentar" title="Reintentar" data-id="' + id + '">'
                + '<i class="ph ph-arrow-clockwise"></i></button>';
        }
        if (row.estado === 'PendienteConfirmacion' || row.estado === 'Error') {
            botones += '<button type="button" class="btn btn-outline-danger btn-cancelar" title="Cancelar" data-id="' + id + '">'
                + '<i class="ph ph-x"></i></button>';
        }
        botones += '</div>';
        return botones;
    }

    function inicializarTabla() {
        var selector = $('#tblCapturas');
        if (!selector || typeof selector.DataTable !== 'function') {
            return;
        }

        tabla = selector.DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            ajax: {
                url: urlDe('listar', '/Captura/Listar'),
                type: 'GET',
                dataType: 'json',
                data: function (d) {
                    d.estado = $('#filtroEstado').val() || '';
                    d.tipoMensaje = $('#filtroTipo').val() || '';
                    return d;
                },
                dataSrc: function (response) {
                    return response && response.success && response.listObject ? response.listObject : [];
                }
            },
            columns: [
                {
                    data: 'fechaCreacion',
                    render: function (data) {
                        return '<span class="text-muted">' + escapar(formatearFecha(data)) + '</span>';
                    }
                },
                {
                    data: 'tipoMensaje',
                    render: function (data) {
                        return escapar(data || '-');
                    }
                },
                {
                    data: 'estado',
                    render: function (data) {
                        return '<span class="badge bg-secondary">' + escapar(data || '-') + '</span>';
                    }
                },
                {
                    data: 'usuarioNombre',
                    render: function (data, type, row) {
                        return escapar(data || ('Usuario #' + (row && row.idUsuario ? row.idUsuario : '')));
                    }
                },
                {
                    data: 'id',
                    render: function (data, type, row) {
                        return escapar(textoResumen(row));
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        return accionesDeFila(row || {});
                    }
                }
            ],
            order: [[0, 'desc']],
            pageLength: 25,
            responsive: true
        });
    }

    function recargarTabla() {
        if (tabla && tabla.ajax && typeof tabla.ajax.reload === 'function') {
            tabla.ajax.reload();
        }
    }

    function mostrarModal() {
        if (window.bootstrap && window.bootstrap.Modal && typeof document.getElementById === 'function') {
            var elemento = document.getElementById('modalCaptura');
            if (elemento) {
                window.bootstrap.Modal.getOrCreateInstance(elemento).show();
            }
        }
    }

    function ocultarModal() {
        if (window.bootstrap && window.bootstrap.Modal && typeof document.getElementById === 'function') {
            var elemento = document.getElementById('modalCaptura');
            if (elemento) {
                window.bootstrap.Modal.getOrCreateInstance(elemento).hide();
            }
        }
    }

    function valorOTexto(valor) {
        if (valor === null || typeof valor === 'undefined') return '';
        return String(valor);
    }

    function renderizarDetalle(captura) {
        capturaActual = captura || null;
        var c = captura || {};
        var borrador = c.borrador || {};

        $('#capturaId').val(c.id || '');
        $('#detalleEstado').text(c.estado || '-');
        $('#detalleExpira').text(formatearFecha(c.fechaExpira));
        if (c.error) {
            $('#detalleError').removeClass('d-none').text(c.error);
        } else {
            $('#detalleError').addClass('d-none').text('');
        }
        $('#detalleTexto').text(c.texto || '-');
        $('#detalleTranscripcion').text(c.transcripcion || '-');
        $('#detalleResumen').text((borrador && borrador.resumen) || '-');

        $('#editTipo').val(borrador.tipo || '');
        $('#editTipoLabor').val(borrador.tipoLabor || '');
        $('#editTipoGasto').val(borrador.tipoGasto || '');
        $('#editFecha').val(borrador.fecha ? String(borrador.fecha).slice(0, 10) : '');
        $('#editLote').val(valorOTexto(borrador.lote));
        $('#editCultivo').val(valorOTexto(borrador.cultivo));
        $('#editProducto').val(valorOTexto(borrador.producto));
        $('#editDosis').val(borrador.dosis !== null && typeof borrador.dosis !== 'undefined' ? String(borrador.dosis) : '');
        $('#editUnidad').val(valorOTexto(borrador.unidad));
        $('#editCosto').val(borrador.costo !== null && typeof borrador.costo !== 'undefined' ? String(borrador.costo) : '');
        $('#editObservacion').val(valorOTexto(borrador.observacion));
    }

    function abrirDetalle(id) {
        if (!id) return;
        mostrarCarga('Cargando captura...');
        $.ajax({
            url: urlDe('obtener', '/Captura/Obtener') + '/' + encodeURIComponent(id),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                if (response && response.success && response.object) {
                    renderizarDetalle(response.object);
                    mostrarModal();
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo obtener la captura.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'Error al obtener la captura.'));
            }
        });
    }

    function leerNumero(selector) {
        var valor = $(selector).val();
        if (valor === null || typeof valor === 'undefined' || String(valor).trim() === '') return null;
        var numero = parseFloat(String(valor).trim().replace(',', '.'));
        return isNaN(numero) ? null : numero;
    }

    function textoOpcional(selector) {
        var valor = $(selector).val();
        if (valor === null || typeof valor === 'undefined') return null;
        var limpio = String(valor).trim();
        return limpio === '' ? null : limpio;
    }

    function construirBorradorEditado(base) {
        var borrador = {};
        var origen = base || {};
        for (var clave in origen) {
            if (Object.prototype.hasOwnProperty.call(origen, clave)) {
                borrador[clave] = origen[clave];
            }
        }

        var tipo = $('#editTipo').val() || 'Labor';
        var fecha = textoOpcional('#editFecha');
        borrador.tipo = tipo;
        borrador.tipoLabor = tipo === 'Labor' ? textoOpcional('#editTipoLabor') : null;
        borrador.tipoGasto = tipo === 'Gasto' ? textoOpcional('#editTipoGasto') : null;
        borrador.fecha = fecha;
        borrador.lote = textoOpcional('#editLote');
        borrador.cultivo = textoOpcional('#editCultivo');
        borrador.producto = textoOpcional('#editProducto');
        borrador.dosis = leerNumero('#editDosis');
        borrador.unidad = textoOpcional('#editUnidad');
        borrador.costo = leerNumero('#editCosto');
        borrador.observacion = textoOpcional('#editObservacion');
        return borrador;
    }

    function guardarCambios() {
        var id = $('#capturaId').val();
        if (!id) {
            notificarError('No hay una captura seleccionada.');
            return;
        }

        var borrador = construirBorradorEditado(capturaActual && capturaActual.borrador);
        mostrarCarga('Guardando cambios...');
        $.ajax({
            url: urlDe('editar', '/Captura/Editar') + '/' + encodeURIComponent(id),
            type: 'PUT',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify(borrador),
            success: function (response) {
                ocultarCarga();
                if (response && response.success) {
                    if (response.object) {
                        renderizarDetalle(response.object);
                    }
                    notificarExito(response.message || 'Captura actualizada correctamente.');
                    recargarTabla();
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo editar la captura.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'Error al editar la captura.'));
            }
        });
    }

    function ejecutarAccion(id, urlClave, urlPorDefecto, mensajeTitulo, mensajeConfirmacion, mensajeExito, alTerminar) {
        if (!id) {
            notificarError('No hay una captura seleccionada.');
            return;
        }
        if (typeof window.mostrarConfirmacion !== 'function') {
            return;
        }

        window.mostrarConfirmacion(mensajeConfirmacion, mensajeTitulo)
            .then(function (resultado) {
                if (!resultado || !resultado.isConfirmed) return;

                mostrarCarga('Procesando...');
                $.ajax({
                    url: urlDe(urlClave, urlPorDefecto) + '/' + encodeURIComponent(id),
                    type: 'POST',
                    dataType: 'json',
                    headers: cabecerasCsrf(),
                    success: function (response) {
                        ocultarCarga();
                        if (response && response.success) {
                            notificarExito(response.message || mensajeExito);
                            if (alTerminar) {
                                alTerminar(response);
                            }
                            recargarTabla();
                            return;
                        }
                        notificarError(response && response.message
                            ? response.message
                            : 'No se pudo completar la acción.');
                    },
                    error: function (xhr) {
                        ocultarCarga();
                        notificarError(mensajeDeError(xhr, 'Error al procesar la captura.'));
                    }
                });
            });
    }

    function confirmarCaptura(id) {
        ejecutarAccion(
            id,
            'confirmar',
            '/Captura/Confirmar',
            'Confirmar captura',
            '¿Confirmar esta captura y crear la operación?',
            'Captura confirmada correctamente.',
            function () {
                ocultarModal();
            });
    }

    function cancelarCaptura(id) {
        ejecutarAccion(
            id,
            'cancelar',
            '/Captura/Cancelar',
            'Cancelar captura',
            '¿Cancelar esta captura? No se creará ninguna operación.',
            'Captura cancelada correctamente.',
            function () {
                ocultarModal();
            });
    }

    function reintentarCaptura(id) {
        if (!id) {
            notificarError('No hay una captura seleccionada.');
            return;
        }
        mostrarCarga('Reintentando extracción...');
        $.ajax({
            url: urlDe('reintentar', '/Captura/Reintentar') + '/' + encodeURIComponent(id),
            type: 'POST',
            dataType: 'json',
            headers: cabecerasCsrf(),
            success: function (response) {
                ocultarCarga();
                if (response && response.success) {
                    if (response.object) {
                        renderizarDetalle(response.object);
                    }
                    notificarExito(response.message || 'Extracción reintentada correctamente.');
                    recargarTabla();
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo reintentar la extracción.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'Error al reintentar la extracción.'));
            }
        });
    }

    function inicializar() {
        if (inicializado) return;
        inicializado = true;

        inicializarTabla();
        $('#btnFiltrar').on('click', function () {
            recargarTabla();
        });

        $('#tblCapturas tbody').on('click', '.btn-ver', function () {
            abrirDetalle($(this).attr('data-id'));
        });
        $('#tblCapturas tbody').on('click', '.btn-confirmar', function () {
            confirmarCaptura($(this).attr('data-id'));
        });
        $('#tblCapturas tbody').on('click', '.btn-cancelar', function () {
            cancelarCaptura($(this).attr('data-id'));
        });
        $('#tblCapturas tbody').on('click', '.btn-reintentar', function () {
            reintentarCaptura($(this).attr('data-id'));
        });

        $('#btnConfirmarCaptura').on('click', function () {
            confirmarCaptura($('#capturaId').val());
        });
        $('#btnCancelarCaptura').on('click', function () {
            cancelarCaptura($('#capturaId').val());
        });
        $('#btnGuardarBorrador').on('click', function () {
            guardarCambios();
        });
        $('#btnReintentarCaptura').on('click', function () {
            reintentarCaptura($('#capturaId').val());
        });
    }

    window.CapturaView = {
        inicializar: inicializar,
        inicializarTabla: inicializarTabla,
        recargarTabla: recargarTabla,
        abrirDetalle: abrirDetalle,
        renderizarDetalle: renderizarDetalle,
        construirBorradorEditado: construirBorradorEditado,
        guardarCambios: guardarCambios,
        confirmarCaptura: confirmarCaptura,
        cancelarCaptura: cancelarCaptura,
        reintentarCaptura: reintentarCaptura,
        accionesDeFila: accionesDeFila,
        mensajeDeError: mensajeDeError
    };

    $(document).ready(function () {
        inicializar();
    });
})(window, document, jQuery);
