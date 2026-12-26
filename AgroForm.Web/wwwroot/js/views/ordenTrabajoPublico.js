/*
 * Vista pública de una orden de trabajo compartida con contratista/aplicador.
 * Permite consultar la orden y confirmar la ejecución con fecha real y
 * observaciones. Nunca imprime ni registra el token.
 */
(function (window, document, $) {
    'use strict';

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function fechaIsoValida(valor) {
        var texto = limpiarTexto(valor);
        if (!/^\d{4}-\d{2}-\d{2}$/.test(texto)) return false;
        var partes = texto.split('-').map(function (p) { return parseInt(p, 10); });
        var fecha = new Date(Date.UTC(partes[0], partes[1] - 1, partes[2]));
        return fecha.getUTCFullYear() === partes[0]
            && fecha.getUTCMonth() === partes[1] - 1
            && fecha.getUTCDate() === partes[2];
    }

    function construirPayloadConfirmacion(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var fechaReal = limpiarTexto(entrada.fechaReal);
        if (!fechaIsoValida(fechaReal)) errores.push('Ingresá una fecha real válida.');

        var observaciones = limpiarTexto(entrada.observaciones);
        if (observaciones.length > 1000) errores.push('Las observaciones no pueden superar los 1000 caracteres.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                fechaReal: fechaReal,
                observaciones: observaciones || null
            }
        };
    }

    function interpretarRespuestaConfirmar(response) {
        if (response && response.success === true && response.object && typeof response.object === 'object') {
            var objeto = response.object;
            var mensaje = response.message || objeto.mensaje || 'Orden confirmada correctamente.';
            return {
                ok: true,
                mensaje: String(mensaje),
                yaConfirmada: objeto.yaConfirmada === true,
                idLaborGenerada: objeto.idLaborGenerada || null,
                estadoNombre: objeto.estadoNombre || ''
            };
        }
        var error = response && typeof response.message === 'string' && response.message.trim()
            ? response.message
            : 'No se pudo confirmar la orden de trabajo.';
        return { ok: false, mensaje: error, yaConfirmada: false, idLaborGenerada: null, estadoNombre: '' };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.status === 404) {
            return 'El enlace no existe o ya no está disponible.';
        }
        if (xhr && xhr.responseJSON) {
            var mensaje = xhr.responseJSON.message || xhr.responseJSON.Message;
            if (typeof mensaje === 'string' && mensaje.trim()) return mensaje;
        }
        return porDefecto;
    }

    var core = {
        fechaIsoValida: fechaIsoValida,
        construirPayloadConfirmacion: construirPayloadConfirmacion,
        interpretarRespuestaConfirmar: interpretarRespuestaConfirmar,
        obtenerMensajeError: obtenerMensajeError
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    function mostrarAlerta(mensaje, tipo) {
        var $alerta = $('#confirmarOrdenAlerta');
        if (!$alerta.length) return;
        $alerta
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    $(document).ready(function () {
        var $form = $('#formConfirmarOrden');
        if (!$form.length) return;

        $form.on('submit', function (evento) {
            evento.preventDefault();

            var form = document.getElementById('formConfirmarOrden');
            if (form && !form.checkValidity()) {
                if (form) form.classList.add('was-validated');
                mostrarAlerta('Revisá la fecha real de ejecución.', 'danger');
                return;
            }

            var armado = core.construirPayloadConfirmacion({
                fechaReal: $('#confirmarFechaReal').val(),
                observaciones: $('#confirmarObservaciones').val()
            });
            if (!armado.valido) {
                mostrarAlerta(armado.errores.join(' '), 'danger');
                return;
            }

            var csrf = $form.find('input[name="__RequestVerificationToken"]').val();
            var $btn = $('#btnConfirmarOrden');
            if ($btn.prop('disabled')) return;
            $btn.prop('disabled', true);

            $.ajax({
                url: $form.attr('action'),
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                headers: { 'X-CSRF-TOKEN': csrf ? String(csrf) : '' },
                data: JSON.stringify(armado.payload),
                success: function (response) {
                    var resultado = core.interpretarRespuestaConfirmar(response);
                    if (!resultado.ok) {
                        mostrarAlerta(resultado.mensaje, 'danger');
                        $btn.prop('disabled', false);
                        return;
                    }
                    mostrarAlerta(resultado.mensaje, 'success');
                    $form.find('input, textarea, button').prop('disabled', true);
                },
                error: function (xhr) {
                    mostrarAlerta(core.obtenerMensajeError(xhr, 'No se pudo confirmar la orden de trabajo.'), 'danger');
                    $btn.prop('disabled', false);
                }
            });
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
