/*
 * Vista "Exportación contable / ARCA".
 * Valida la selección y envía el formulario nativo con antiforgery para que el
 * endpoint devuelva el CSV como descarga. Sin inline scripts ni HTML dinámico.
 */
(function (window, document, $) {
    'use strict';

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function parsearEnteroPositivo(valor) {
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return null;
        return numero;
    }

    function validarSeleccion(entrada) {
        var datos = { idCampania: null, idCampo: null, idLote: null };
        var errores = [];
        var valores = entrada && typeof entrada === 'object' ? entrada : {};

        var idCampania = parsearEnteroPositivo(valores.idCampania);
        if (idCampania === null) errores.push('Seleccioná una campaña para exportar.');
        else datos.idCampania = idCampania;

        var campoTexto = limpiarTexto(valores.idCampo);
        if (campoTexto) {
            var idCampo = parsearEnteroPositivo(campoTexto);
            if (idCampo === null) errores.push('El campo seleccionado no es válido.');
            else datos.idCampo = idCampo;
        }

        var loteTexto = limpiarTexto(valores.idLote);
        if (loteTexto) {
            var idLote = parsearEnteroPositivo(loteTexto);
            if (idLote === null) errores.push('El lote seleccionado no es válido.');
            else datos.idLote = idLote;
        }

        return {
            valido: errores.length === 0,
            errores: errores,
            datos: datos
        };
    }

    function filtrarLotes(lotes, idCampania, idCampo) {
        if (!Array.isArray(lotes)) return [];
        var campania = parsearEnteroPositivo(idCampania);
        var campo = parsearEnteroPositivo(idCampo);
        return lotes.filter(function (lote) {
            if (!lote || typeof lote !== 'object') return false;
            if (campania !== null && Number(lote.idCampania) !== campania) return false;
            if (campo !== null && Number(lote.idCampo) !== campo) return false;
            return true;
        });
    }

    function obtenerMensajeError(xhr, fallback) {
        var porDefecto = fallback || 'No se pudo generar la exportación contable.';
        if (!xhr) return porDefecto;
        var respuesta = xhr.responseJSON || {};
        var mensaje = respuesta.message !== undefined ? respuesta.message : respuesta.Message;
        if (mensaje === null || mensaje === undefined) return porDefecto;
        var texto = String(mensaje).trim();
        return texto.length > 0 ? texto : porDefecto;
    }

    var ACCIONES_DESCARGA = {
        csv: '/ExportContable/Descargar',
        xlsx: '/ExportContable/DescargarXlsx',
        pdf: '/ExportContable/DescargarPdf'
    };

    function accionParaFormato(formato) {
        var clave = limpiarTexto(formato).toLowerCase();
        return Object.prototype.hasOwnProperty.call(ACCIONES_DESCARGA, clave)
            ? ACCIONES_DESCARGA[clave]
            : ACCIONES_DESCARGA.csv;
    }

    var core = {
        limpiarTexto: limpiarTexto,
        parsearEnteroPositivo: parsearEnteroPositivo,
        validarSeleccion: validarSeleccion,
        filtrarLotes: filtrarLotes,
        obtenerMensajeError: obtenerMensajeError,
        accionParaFormato: accionParaFormato
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    var inicializado = false;

    function mostrarAlerta(mensaje, tipo) {
        $('#exportContableAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#exportContableAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo generar la exportación contable.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function leerLotes() {
        var lotes = [];
        $('#exportLote option').each(function () {
            var $opcion = $(this);
            var id = parsearEnteroPositivo($opcion.attr('value'));
            if (id === null) return;
            lotes.push({
                id: id,
                idCampania: parsearEnteroPositivo($opcion.attr('data-id-campania')),
                idCampo: parsearEnteroPositivo($opcion.attr('data-id-campo'))
            });
        });
        return lotes;
    }

    function actualizarLotes() {
        var idCampania = $('#exportCampania').val();
        var idCampo = $('#exportCampo').val();
        var permitidos = filtrarLotes(leerLotes(), idCampania, idCampo);
        var idsPermitidos = {};
        permitidos.forEach(function (lote) { idsPermitidos[String(lote.id)] = true; });

        $('#exportLote option').each(function () {
            var $opcion = $(this);
            var valor = limpiarTexto($opcion.attr('value'));
            if (!valor) {
                $opcion.prop('hidden', false).prop('disabled', false);
                return;
            }
            var habilitado = idsPermitidos[valor] === true;
            $opcion.prop('hidden', !habilitado).prop('disabled', !habilitado);
        });

        var loteSeleccionado = limpiarTexto($('#exportLote').val());
        if (loteSeleccionado && idsPermitidos[loteSeleccionado] !== true) {
            $('#exportLote').val('');
        }
    }

    function alEnviar(evento) {
        if (evento && typeof evento.preventDefault === 'function') {
            evento.preventDefault();
        }

        var validacion = validarSeleccion({
            idCampania: $('#exportCampania').val(),
            idCampo: $('#exportCampo').val(),
            idLote: $('#exportLote').val()
        });

        if (!validacion.valido) {
            notificarError(validacion.errores[0]);
            return;
        }

        ocultarAlerta();
        mostrarAlerta('Generando la exportación contable...', 'info');
        var form = document.getElementById('formExportContable');
        var submitter = evento && evento.submitter ? evento.submitter : null;
        var formato = 'csv';
        if (submitter && typeof submitter.getAttribute === 'function') {
            formato = submitter.getAttribute('data-formato') || 'csv';
        }
        if (form && formato) {
            var accion = accionParaFormato(formato);
            if (typeof form.setAttribute === 'function') {
                form.setAttribute('action', accion);
            } else {
                form.action = accion;
            }
        }
        if (form && typeof form.submit === 'function') {
            form.submit();
        }
    }

    function inicializar() {
        if (inicializado) return;
        inicializado = true;

        $('#exportCampania').on('change', actualizarLotes);
        $('#exportCampo').on('change', actualizarLotes);
        $('#formExportContable').on('submit', alEnviar);
        actualizarLotes();
    }

    $(document).ready(function () {
        inicializar();
    });

    window.ExportContable = {
        inicializar: inicializar,
        alEnviar: alEnviar,
        actualizarLotes: actualizarLotes,
        accionParaFormato: accionParaFormato
    };
})(typeof window !== 'undefined' ? window : this,
   typeof document !== 'undefined' ? document : null,
   typeof jQuery !== 'undefined' ? jQuery : null);
