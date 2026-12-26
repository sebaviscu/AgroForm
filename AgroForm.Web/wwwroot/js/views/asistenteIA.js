/*
 * Pantalla del asistente IA acotado. Envía la consulta por $.ajax (CSRF lo
 * agrega site.js) y renderiza la respuesta con .text() y enlaces validados.
 */
(function (window, $) {
    'use strict';

    var MAX_PREGUNTA = 500;

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function validarPregunta(pregunta, maxLength) {
        var texto = limpiarTexto(pregunta);
        var max = (typeof maxLength === 'number' && maxLength > 0) ? maxLength : MAX_PREGUNTA;
        var errores = [];
        if (!texto) {
            errores.push('Escribí una consulta para el asistente.');
        } else if (texto.length > max) {
            errores.push('La consulta no puede superar los ' + max + ' caracteres.');
        }
        return { valido: errores.length === 0, errores: errores, pregunta: texto };
    }

    function construirPayloadConsulta(pregunta) {
        var validacion = validarPregunta(pregunta);
        if (!validacion.valido) {
            return { valido: false, errores: validacion.errores, payload: null };
        }
        return {
            valido: true,
            errores: [],
            payload: { pregunta: validacion.pregunta }
        };
    }

    function urlSegura(url) {
        var texto = limpiarTexto(url);
        if (!texto) return '';
        if (texto.charAt(0) !== '/') return '';
        if (texto.charAt(1) === '/') return '';
        return texto;
    }

    function normalizarEnlaces(enlaces) {
        var resultado = [];
        if (!Array.isArray(enlaces)) return resultado;
        enlaces.forEach(function (enlace) {
            if (!enlace || typeof enlace !== 'object') return;
            var url = urlSegura(enlace.url);
            if (!url) return;
            resultado.push({
                titulo: limpiarTexto(enlace.titulo) || 'Abrir',
                url: url
            });
        });
        return resultado;
    }

    function normalizarSugerencias(sugerencias) {
        if (!Array.isArray(sugerencias)) return [];
        return sugerencias
            .map(function (s) { return limpiarTexto(s); })
            .filter(function (s) { return s.length > 0; });
    }

    function interpretarRespuesta(response) {
        var vacio = {
            ok: false,
            mensaje: 'No se pudo procesar la consulta.',
            intencion: '',
            respuesta: '',
            enlaces: [],
            sugerencias: [],
            cupoUsado: null,
            cupoLimite: null
        };
        if (!response || typeof response !== 'object') return vacio;
        if (response.success !== true) {
            return {
                ok: false,
                mensaje: limpiarTexto(response.message) || vacio.mensaje,
                intencion: '',
                respuesta: '',
                enlaces: [],
                sugerencias: [],
                cupoUsado: null,
                cupoLimite: null
            };
        }
        var objeto = response.object && typeof response.object === 'object' ? response.object : {};
        return {
            ok: true,
            mensaje: limpiarTexto(response.message),
            intencion: limpiarTexto(objeto.intencion),
            respuesta: limpiarTexto(objeto.respuesta) || 'Sin respuesta.',
            enlaces: normalizarEnlaces(objeto.enlaces),
            sugerencias: normalizarSugerencias(objeto.sugerencias),
            cupoUsado: typeof objeto.cupoUsado === 'number' ? objeto.cupoUsado : null,
            cupoLimite: typeof objeto.cupoLimite === 'number' ? objeto.cupoLimite : null
        };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensaje = porDefecto || 'No se pudo procesar la consulta.';
        if (xhr && xhr.responseJSON) {
            if (typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
                return xhr.responseJSON.message;
            }
            if (typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
                return xhr.responseJSON.Message;
            }
        }
        return mensaje;
    }

    var core = {
        MAX_PREGUNTA: MAX_PREGUNTA,
        validarPregunta: validarPregunta,
        construirPayloadConsulta: construirPayloadConsulta,
        urlSegura: urlSegura,
        interpretarRespuesta: interpretarRespuesta,
        obtenerMensajeError: obtenerMensajeError
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    var inicializado = false;
    var consultando = false;

    function mostrarAlerta(mensaje, tipo) {
        $('#asistenteAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + (tipo || 'info'))
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#asistenteAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la consulta.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function mostrarCarga() {
        if (typeof window.mostrarLoading === 'function') {
            window.mostrarLoading('Consultando...');
        }
    }

    function ocultarCarga() {
        if (typeof window.cerrarAlertas === 'function') {
            window.cerrarAlertas();
        }
    }

    function crearBotonSugerencia(texto) {
        return $('<button>')
            .attr('type', 'button')
            .addClass('btn btn-outline-secondary btn-sm sugerencia-asistente')
            .attr('data-pregunta', texto)
            .text(texto);
    }

    function renderizarRespuesta(resultado) {
        $('#intencionAsistente').text(resultado.intencion || '');
        $('#textoRespuestaAsistente').text(resultado.respuesta);
        $('#seccionRespuesta').removeClass('d-none');

        var $enlaces = $('#enlacesAsistente').empty();
        resultado.enlaces.forEach(function (enlace) {
            var url = core.urlSegura(enlace.url);
            if (!url) return;
            $enlaces.append(
                $('<a>')
                    .attr('href', url)
                    .addClass('btn btn-outline-primary btn-sm')
                    .text(enlace.titulo)
            );
        });

        var $sugerencias = $('#sugerenciasRespuesta').empty();
        resultado.sugerencias.forEach(function (sugerencia) {
            $sugerencias.append(crearBotonSugerencia(sugerencia));
        });
    }

    function consultar() {
        if (consultando) return;
        var construido = core.construirPayloadConsulta($('#preguntaAsistente').val());
        if (!construido.valido) {
            notificarError(construido.errores[0]);
            return;
        }

        consultando = true;
        $('#btnConsultar').prop('disabled', true);
        ocultarAlerta();
        mostrarCarga();

        $.ajax({
            url: '/AsistenteIA/Consultar',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(construido.payload),
            success: function (response) {
                ocultarCarga();
                var resultado = core.interpretarRespuesta(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    $('#seccionRespuesta').addClass('d-none');
                    return;
                }
                renderizarRespuesta(resultado);
                if (resultado.cupoUsado !== null && resultado.cupoLimite !== null) {
                    mostrarAlerta('Consulta respondida. Cupo mensual usado: ' + resultado.cupoUsado + '/' + resultado.cupoLimite + '.', 'info');
                }
            },
            error: function (xhr) {
                ocultarCarga();
                $('#seccionRespuesta').addClass('d-none');
                notificarError(core.obtenerMensajeError(xhr, 'No se pudo procesar la consulta.'));
            },
            complete: function () {
                consultando = false;
                $('#btnConsultar').prop('disabled', false);
            }
        });
    }

    function usarSugerencia() {
        var pregunta = $(this).attr('data-pregunta') || '';
        $('#preguntaAsistente').val(pregunta);
        consultar();
    }

    function inicializar() {
        if (inicializado) return;
        inicializado = true;
        $('#btnConsultar').on('click', consultar);
        $('#preguntaAsistente').on('keydown', function (evento) {
            if (evento && evento.key === 'Enter') {
                evento.preventDefault();
                consultar();
            }
        });
        $(document).on('click', '.sugerencia-asistente', usarSugerencia);
    }

    $(document).ready(function () {
        inicializar();
    });

    window.AsistenteIA = {
        inicializar: inicializar,
        consultar: consultar,
        renderizarRespuesta: renderizarRespuesta,
        core: core
    };
})(typeof window !== 'undefined' ? window : globalThis, typeof jQuery !== 'undefined' ? jQuery : null);
