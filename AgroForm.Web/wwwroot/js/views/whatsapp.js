/*
 * Vista WhatsApp: vinculación de teléfono y estado de cupo.
 * Usa $.ajax, encabezado X-CSRF-TOKEN y helpers de site.js. Los textos
 * dinámicos se pintan con .text() para evitar XSS.
 */
(function (window, document, $) {
    'use strict';

    var inicializado = false;
    var estadoActual = null;

    function urlDe(clave, porDefecto) {
        var valor = $('#whatsappApp').attr('data-' + clave + '-url');
        return valor ? String(valor) : porDefecto;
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
        $('#whatsappAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la operación de WhatsApp.';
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

    function textoEstado(estado) {
        switch (estado) {
            case 'Verificado': return 'Verificado';
            case 'Pendiente': return 'Pendiente de verificación';
            case 'Revocado': return 'Revocado';
            default: return 'Sin vínculo';
        }
    }

    function formatearCupo(consumo, cupo) {
        var usado = consumo || 0;
        if (cupo === null || typeof cupo === 'undefined') {
            return usado + ' / sin límite';
        }
        return usado + ' / ' + cupo;
    }

    function renderizarEstado(estado) {
        estadoActual = estado || {};
        $('#waEstado').text(textoEstado(estadoActual.estado));
        $('#waTelefono').text(estadoActual.telefonoNormalizado || '-');
        $('#waVerificacion').text(estadoActual.fechaVerificacion
            ? String(estadoActual.fechaVerificacion).replace('T', ' ').slice(0, 19)
            : '-');
        $('#waConfigurado').text(estadoActual.configurado ? 'Configurada' : 'No configurada');
        $('#waCupoWhatsApp').text(formatearCupo(estadoActual.consumoWhatsAppMes, estadoActual.cupoWhatsAppMes));
        $('#waCupoIA').text(formatearCupo(estadoActual.consumoIAMes, estadoActual.cupoIAMes));

        var mostrarDesvincular = estadoActual.estado === 'Verificado' || estadoActual.estado === 'Pendiente';
        if (mostrarDesvincular) {
            $('#btnDesvincular').removeClass('d-none');
        } else {
            $('#btnDesvincular').addClass('d-none');
        }
    }

    function cargarEstado() {
        var url = urlDe('estado', '/WhatsApp/Estado');
        $.ajax({
            url: url,
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderizarEstado(response.object);
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo obtener el estado de WhatsApp.');
            },
            error: function (xhr) {
                notificarError(mensajeDeError(xhr, 'Error al conectar con el servidor.'));
            }
        });
    }

    function generarCodigo() {
        var telefono = $('#telefono').val();
        telefono = telefono ? String(telefono).trim() : '';
        if (!telefono) {
            notificarError('Ingresá un teléfono con código de país.');
            return;
        }

        mostrarCarga('Enviando código...');
        $.ajax({
            url: urlDe('generar', '/WhatsApp/GenerarCodigo'),
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify({ telefono: telefono }),
            success: function (response) {
                ocultarCarga();
                if (response && response.success) {
                    $('#telefonoVerificar').val(response.object && response.object.telefonoNormalizado
                        ? response.object.telefonoNormalizado
                        : telefono);
                    notificarExito(response.message || 'Te enviamos un código de verificación por WhatsApp.');
                    cargarEstado();
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo enviar el código de verificación.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'Error al enviar el código de verificación.'));
            }
        });
    }

    function verificarCodigo() {
        var telefono = $('#telefonoVerificar').val();
        telefono = telefono ? String(telefono).trim() : '';
        if (!telefono) {
            telefono = $('#telefono').val();
            telefono = telefono ? String(telefono).trim() : '';
        }
        var codigo = $('#codigo').val();
        codigo = codigo ? String(codigo).trim() : '';

        if (!telefono) {
            notificarError('Ingresá el teléfono que querés verificar.');
            return;
        }
        if (!codigo) {
            notificarError('Ingresá el código de verificación.');
            return;
        }

        mostrarCarga('Verificando código...');
        $.ajax({
            url: urlDe('verificar', '/WhatsApp/Verificar'),
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify({ telefono: telefono, codigo: codigo }),
            success: function (response) {
                ocultarCarga();
                if (response && response.success) {
                    notificarExito(response.message || 'Teléfono vinculado correctamente.');
                    $('#codigo').val('');
                    cargarEstado();
                    return;
                }
                notificarError(response && response.message
                    ? response.message
                    : 'No se pudo verificar el código.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'Error al verificar el código.'));
            }
        });
    }

    function desvincular() {
        if (!estadoActual || !estadoActual.telefonoNormalizado) {
            notificarError('No hay un teléfono vinculado para desvincular.');
            return;
        }
        if (typeof window.mostrarConfirmacion !== 'function') {
            return;
        }

        window.mostrarConfirmacion('¿Desvincular este teléfono de WhatsApp?', 'Desvincular')
            .then(function (resultado) {
                if (!resultado || !resultado.isConfirmed) return;

                mostrarCarga('Desvinculando...');
                $.ajax({
                    url: urlDe('desvincular', '/WhatsApp/Desvincular'),
                    type: 'POST',
                    contentType: 'application/json',
                    dataType: 'json',
                    headers: cabecerasCsrf(),
                    data: JSON.stringify({ telefono: estadoActual.telefonoNormalizado }),
                    success: function (response) {
                        ocultarCarga();
                        if (response && response.success) {
                            notificarExito(response.message || 'Teléfono desvinculado correctamente.');
                            cargarEstado();
                            return;
                        }
                        notificarError(response && response.message
                            ? response.message
                            : 'No se pudo desvincular el teléfono.');
                    },
                    error: function (xhr) {
                        ocultarCarga();
                        notificarError(mensajeDeError(xhr, 'Error al desvincular el teléfono.'));
                    }
                });
            });
    }

    function inicializar() {
        if (inicializado) return;
        inicializado = true;

        $('#formTelefono').on('submit', function (e) {
            e.preventDefault();
            generarCodigo();
        });
        $('#formVerificar').on('submit', function (e) {
            e.preventDefault();
            verificarCodigo();
        });
        $('#btnDesvincular').on('click', function () {
            desvincular();
        });

        cargarEstado();
    }

    window.WhatsAppView = {
        inicializar: inicializar,
        cargarEstado: cargarEstado,
        generarCodigo: generarCodigo,
        verificarCodigo: verificarCodigo,
        desvincular: desvincular,
        renderizarEstado: renderizarEstado,
        formatearCupo: formatearCupo,
        textoEstado: textoEstado,
        mensajeDeError: mensajeDeError
    };

    $(document).ready(function () {
        inicializar();
    });
})(window, document, jQuery);
