/*
 * Modal "Compartir cierre de campaña": genera links públicos de solo lectura,
 * lista los links existentes con su estado y permite copiarlos o revocarlos.
 * Usa Bootstrap 5 (bootstrap.Modal), jQuery $.ajax y los helpers de site.js.
 * La lógica pura vive en compartirCierre-core.js. Los datos se renderizan
 * con .text() y nodos DOM para evitar XSS.
 */
(function (window, document, $) {
    'use strict';

    var inicializado = false;
    var idCampaniaActual = null;
    var linkGenerado = null;
    var operando = false;

    function core() {
        return window.CompartirCierreCore;
    }

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#compartirAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#compartirAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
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

    function obtenerModal() {
        var elemento = document.getElementById('modalCompartirCierre');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function mensajeDeError(xhr, porDefecto) {
        return core().obtenerMensajeError(xhr, porDefecto);
    }

    function restablecerResultado() {
        linkGenerado = null;
        $('#compartirResultado').addClass('d-none');
        $('#compartirLinkGenerado').val('');
        $('#compartirVigenciaTexto').text('');
        $('#btnAbrirLinkCompartir').removeAttr('href');
    }

    function mostrarResultado(link) {
        linkGenerado = link;
        $('#compartirLinkGenerado').val(link.url);
        $('#btnAbrirLinkCompartir').attr('href', link.url);
        var vence = core().formatearFechaHora(link.fechaExpiracion);
        var texto = link.diasVigencia > 0 ? 'Vigencia: ' + link.diasVigencia + ' días.' : '';
        if (vence !== '-') {
            texto += (texto ? ' ' : '') + 'Vence: ' + vence + '.';
        }
        $('#compartirVigenciaTexto').text(texto);
        $('#compartirResultado').removeClass('d-none');
    }

    function renderizarLinks(links) {
        var $tbody = $('#compartirLinksBody');
        $tbody.empty();
        if (!links || links.length === 0) {
            $('#tblLinksCompartir').addClass('d-none');
            $('#compartirListaVacia').removeClass('d-none');
            return;
        }

        $('#tblLinksCompartir').removeClass('d-none');
        $('#compartirListaVacia').addClass('d-none');

        for (var i = 0; i < links.length; i++) {
            var link = links[i];
            var $fila = $('<tr>');
            $fila.append($('<td>').text(core().formatearFechaHora(link.fechaCreacion)));
            $fila.append($('<td>').text(core().formatearFechaHora(link.fechaExpiracion)));
            $fila.append(
                $('<td>').append(
                    $('<span>')
                        .addClass('badge')
                        .addClass(core().claseBadgeEstadoLink(link.estado))
                        .text(core().etiquetaEstadoLink(link.estado))
                )
            );

            var $acciones = $('<td>').addClass('text-end');
            if (core().puedeRevocarLink(link)) {
                $acciones.append(
                    $('<button>')
                        .attr('type', 'button')
                        .addClass('btn btn-sm btn-outline-danger btn-revocar-link-compartir')
                        .attr('data-id', String(link.id))
                        .text('Revocar')
                );
            } else {
                $acciones.append($('<span>').addClass('text-muted small').text('—'));
            }
            $fila.append($acciones);
            $tbody.append($fila);
        }
    }

    function cargarLinks() {
        if (idCampaniaActual === null || idCampaniaActual === undefined || idCampaniaActual === '') {
            return;
        }

        var armado = core().construirSolicitudListar(idCampaniaActual);
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            success: function (response) {
                var resultado = core().interpretarListaLinks(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                renderizarLinks(resultado.links);
            },
            error: function (xhr) {
                notificarError(mensajeDeError(xhr, 'No se pudieron cargar los enlaces compartidos.'));
            }
        });
    }

    function generarLink() {
        if (operando) {
            return;
        }
        if (idCampaniaActual === null || idCampaniaActual === undefined || idCampaniaActual === '') {
            notificarError('Seleccioná una campaña para compartir.');
            return;
        }

        var dias = $('#compartirDiasVigencia').val();
        var armado = core().construirSolicitudCrear(idCampaniaActual, dias, obtenerTokenCsrf());
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        operando = true;
        ocultarAlerta();
        restablecerResultado();
        mostrarCarga('Generando enlace...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                operando = false;
                ocultarCarga();
                var resultado = core().interpretarLinkCreado(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                mostrarResultado(resultado.link);
                notificarExito(resultado.mensaje || 'Enlace compartible generado correctamente.');
                cargarLinks();
            },
            error: function (xhr) {
                operando = false;
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'No se pudo generar el enlace compartible.'));
            }
        });
    }

    function copiarLink() {
        var url = linkGenerado && linkGenerado.url
            ? linkGenerado.url
            : String($('#compartirLinkGenerado').val() || '');
        core().copiarLink(url, { navigator: window.navigator, documento: document }).then(function (resultado) {
            if (resultado && resultado.ok) {
                var mensaje = resultado.mensaje || 'Enlace copiado.';
                mostrarAlerta(mensaje, 'success');
                if (typeof window.mostrarMensaje === 'function') {
                    window.mostrarMensaje(mensaje, 'success');
                }
            } else {
                notificarError(resultado && resultado.mensaje
                    ? resultado.mensaje
                    : 'No se pudo copiar el enlace. Copialo manualmente.');
            }
        });
    }

    function revocarLink(id) {
        if (operando) {
            return;
        }

        var confirmacion = typeof window.mostrarConfirmacion === 'function'
            ? window.mostrarConfirmacion('¿Revocar este enlace? Dejará de funcionar inmediatamente.', 'Revocar enlace')
            : Promise.resolve({ isConfirmed: false });

        confirmacion.then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return;
            }

            var armado = core().construirSolicitudRevocar(id, obtenerTokenCsrf());
            if (!armado.valido) {
                notificarError(armado.errores.join(' '));
                return;
            }

            operando = true;
            ocultarAlerta();
            mostrarCarga('Revocando enlace...');
            $.ajax({
                url: armado.solicitud.url,
                type: armado.solicitud.type,
                contentType: armado.solicitud.contentType,
                dataType: armado.solicitud.dataType,
                data: armado.solicitud.data,
                headers: armado.solicitud.headers,
                success: function (response) {
                    operando = false;
                    ocultarCarga();
                    var respuesta = core().interpretarRespuestaRevocar(response);
                    if (!respuesta.ok) {
                        notificarError(respuesta.mensaje);
                        return;
                    }
                    if (linkGenerado && String(linkGenerado.id) === String(id)) {
                        restablecerResultado();
                    }
                    notificarExito(respuesta.mensaje || 'Enlace revocado correctamente.');
                    cargarLinks();
                },
                error: function (xhr) {
                    operando = false;
                    ocultarCarga();
                    notificarError(mensajeDeError(xhr, 'No se pudo revocar el enlace compartido.'));
                }
            });
        });
    }

    function abrir(idCampania, nombreCampania) {
        idCampaniaActual = idCampania;
        linkGenerado = null;
        operando = false;
        $('#compartirIdCampania').val(idCampania === null || idCampania === undefined ? '' : String(idCampania));
        $('#compartirNombreCampania').text(nombreCampania ? String(nombreCampania) : '');
        $('#compartirDiasVigencia').val(String(core().DIAS_VIGENCIA_POR_DEFECTO));
        ocultarAlerta();
        restablecerResultado();
        renderizarLinks([]);

        var modal = obtenerModal();
        if (modal) {
            modal.show();
        }
        cargarLinks();
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        $('#btnGenerarLinkCompartir').on('click', generarLink);
        $('#btnCopiarLinkCompartir').on('click', copiarLink);
        $('#btnRefrescarLinksCompartir').on('click', cargarLinks);
        $(document).on('click', '.btn-revocar-link-compartir', function () {
            revocarLink($(this).data('id'));
        });
    }

    $(document).ready(function () {
        inicializar();
    });

    window.CompartirCierre = {
        inicializar: inicializar,
        abrir: abrir,
        cargarLinks: cargarLinks,
        generarLink: generarLink,
        copiarLink: copiarLink,
        revocarLink: revocarLink
    };
})(window, document, jQuery);
