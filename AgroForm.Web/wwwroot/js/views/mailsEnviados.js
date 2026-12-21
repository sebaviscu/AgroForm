/*
 * Visor SuperAdmin "Mails enviados".
 * El listado agrupado por día se renderiza en Razor; este script carga el
 * detalle de cada mail por AJAX y lo muestra en un modal Bootstrap 5.
 * El cuerpo HTML del mail se renderiza aislado en un iframe sandbox vía srcdoc
 * (nunca se inserta en el DOM principal).
 * Requiere jQuery, Bootstrap 5 y, opcionalmente, los helpers de site.js.
 */
(function (window, $) {
    'use strict';

    var URL_DETALLE_BASE = '/MailsEnviados/GetMailEnviado/';
    var TIPOS_ETIQUETA = {
        ActivacionCuenta: 'Activación de cuenta'
    };
    var inicializado = false;

    /**
     * Valida y normaliza un identificador de mail (entero positivo).
     * Devuelve el id como string o null si es inválido.
     */
    function normalizarIdMail(id) {
        if (typeof id === 'number') {
            if (!Number.isInteger(id) || id <= 0 || !Number.isSafeInteger(id)) {
                return null;
            }
            return String(id);
        }
        if (typeof id === 'string') {
            var texto = id.trim();
            if (!/^[1-9]\d*$/.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            if (!Number.isSafeInteger(numero)) {
                return null;
            }
            return String(numero);
        }
        return null;
    }

    /**
     * Construye la URL del endpoint de detalle con el id validado y codificado.
     * Devuelve null si el id no es un entero positivo válido.
     */
    function construirUrlDetalle(id) {
        var idNormalizado = normalizarIdMail(id);
        if (!idNormalizado) {
            return null;
        }
        return URL_DETALLE_BASE + encodeURIComponent(idNormalizado);
    }

    /**
     * Construye el documento HTML que se asigna al atributo srcdoc del iframe
     * sandbox. El cuerpo del mail queda aislado (sin scripts) dentro del iframe.
     */
    function construirDocumentoSrcdoc(cuerpoHtml) {
        var contenido = cuerpoHtml === null || cuerpoHtml === undefined ? '' : String(cuerpoHtml);
        return '<!DOCTYPE html>'
            + '<html lang="es">'
            + '<head>'
            + '<meta charset="utf-8">'
            + '<meta name="viewport" content="width=device-width, initial-scale=1">'
            + '<style>'
            + 'body{margin:0;padding:16px;font-family:system-ui,-apple-system,"Segoe UI",Roboto,Arial,sans-serif;font-size:14px;line-height:1.5;color:#212529;background:#ffffff;}'
            + 'img{max-width:100%;height:auto;}'
            + 'a{color:#0d6efd;}'
            + 'table{max-width:100%;}'
            + '</style>'
            + '</head>'
            + '<body>' + contenido + '</body>'
            + '</html>';
    }

    /**
     * Formatea una fecha ISO del backend como dd/MM/yyyy HH:mm sin convertir
     * zona horaria (el backend ya envía hora Argentina).
     */
    function formatearFechaHora(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '';
        }
        var texto = String(valor);
        var partes = /^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})/.exec(texto);
        if (partes) {
            return partes[3] + '/' + partes[2] + '/' + partes[1] + ' ' + partes[4] + ':' + partes[5];
        }
        var fecha = new Date(texto);
        if (isNaN(fecha.getTime())) {
            return texto;
        }
        function dosDigitos(numero) {
            return numero < 10 ? '0' + numero : String(numero);
        }
        return dosDigitos(fecha.getDate()) + '/' + dosDigitos(fecha.getMonth() + 1) + '/'
            + fecha.getFullYear() + ' ' + dosDigitos(fecha.getHours()) + ':' + dosDigitos(fecha.getMinutes());
    }

    function etiquetaTipo(tipo) {
        if (!tipo) {
            return 'Sin tipo';
        }
        var texto = String(tipo);
        return Object.prototype.hasOwnProperty.call(TIPOS_ETIQUETA, texto)
            ? TIPOS_ETIQUETA[texto]
            : texto;
    }

    function etiquetaEstado(estado) {
        return estado ? String(estado) : 'Desconocido';
    }

    function claseBadgeEstado(estado) {
        if (estado === 'Enviado') return 'bg-success';
        if (estado === 'Error') return 'bg-danger';
        if (estado === 'Omitido') return 'bg-secondary';
        return 'bg-light text-dark';
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return porDefecto;
    }

    function obtenerModalDetalle() {
        var elemento = document.getElementById('modalDetalleMail');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function abrirModalDetalle() {
        var modal = obtenerModalDetalle();
        if (modal) {
            modal.show();
        }
    }

    function ocultarAlertaErrorDetalle() {
        $('#detalleMailError').addClass('d-none').text('');
    }

    function mostrarAlertaErrorDetalle(mensaje) {
        $('#detalleMailError').text(mensaje || 'No se pudo cargar el mail.').removeClass('d-none');
    }

    /**
     * Informa un error por SweetAlert (helper global mostrarError) si existe;
     * si no está disponible, lo muestra en la alerta del modal sin romper.
     */
    function notificarError(mensaje, mostrarEnModal) {
        var texto = mensaje ? String(mensaje) : 'No se pudo cargar el mail.';
        var mostradoConHelper = false;

        if (typeof mostrarError === 'function') {
            mostrarError(texto);
            mostradoConHelper = true;
        } else if (window && typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
            mostradoConHelper = true;
        }

        if (mostrarEnModal || !mostradoConHelper) {
            mostrarAlertaErrorDetalle(texto);
        }
        if (!mostradoConHelper) {
            abrirModalDetalle();
        }
        return texto;
    }

    function valorOTexto(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '-';
        }
        return String(valor);
    }

    function prepararDetalle() {
        ocultarAlertaErrorDetalle();
        $('#detalleMailFecha').text('Cargando…');
        $('#detalleMailTipo').text('Cargando…');
        $('#detalleMailDestinatarios').text('Cargando…');
        $('#detalleMailAsunto').text('Cargando…');
        $('#detalleMailEstado').text('…').attr('class', 'badge bg-secondary');
        $('#detalleMailEmisor').text('-');
        $('#detalleMailReferencia').text('-');
        $('#detalleMailErrorFilaEtiqueta').addClass('d-none');
        $('#detalleMailErrorFila').addClass('d-none').text('-');
        $('#frameDetalleMail').attr('srcdoc', '');
    }

    function renderizarDetalle(mail) {
        ocultarAlertaErrorDetalle();

        $('#detalleMailFecha').text(valorOTexto(formatearFechaHora(mail.fecha)));
        $('#detalleMailTipo').text(valorOTexto(mail.tipo ? etiquetaTipo(mail.tipo) : ''));
        $('#detalleMailDestinatarios').text(valorOTexto(mail.destinatarios));
        $('#detalleMailAsunto').text(valorOTexto(mail.asunto));
        $('#detalleMailEstado')
            .text(etiquetaEstado(mail.estado))
            .attr('class', 'badge ' + claseBadgeEstado(mail.estado));
        $('#detalleMailEmisor').text(valorOTexto(mail.emisor));
        $('#detalleMailReferencia').text(valorOTexto(mail.referencia));

        if (mail.error !== null && mail.error !== undefined && String(mail.error) !== '') {
            $('#detalleMailErrorFilaEtiqueta').removeClass('d-none');
            $('#detalleMailErrorFila').removeClass('d-none').text(String(mail.error));
        } else {
            $('#detalleMailErrorFilaEtiqueta').addClass('d-none');
            $('#detalleMailErrorFila').addClass('d-none').text('-');
        }

        $('#frameDetalleMail').attr('srcdoc', construirDocumentoSrcdoc(mail.cuerpoHtml));
    }

    /**
     * Carga el detalle de un mail y lo muestra en el modal Bootstrap 5.
     * No llama al backend si el id es inválido.
     */
    function abrirDetalleMail(id) {
        var url = construirUrlDetalle(id);
        if (!url) {
            notificarError('El identificador del mail es inválido.', false);
            return;
        }

        prepararDetalle();
        abrirModalDetalle();

        $.ajax({
            url: url,
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || response.success !== true || !response.object) {
                    notificarError(
                        (response && response.message) || 'No se pudo cargar el mail.',
                        true
                    );
                    return;
                }
                renderizarDetalle(response.object);
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudo cargar el mail.'), true);
            }
        });
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        $('#acordeonMails').on('click', '.btn-ver-mail', function (event) {
            event.preventDefault();
            var id = $(this).attr('data-id');
            abrirDetalleMail(id);
        });
    }

    window.MailsEnviados = {
        abrirDetalleMail: abrirDetalleMail,
        construirUrlDetalle: construirUrlDetalle,
        construirDocumentoSrcdoc: construirDocumentoSrcdoc,
        formatearFechaHora: formatearFechaHora,
        etiquetaTipo: etiquetaTipo,
        etiquetaEstado: etiquetaEstado,
        claseBadgeEstado: claseBadgeEstado,
        inicializar: inicializar
    };

    $(document).ready(function () {
        inicializar();
    });
})(window, jQuery);
