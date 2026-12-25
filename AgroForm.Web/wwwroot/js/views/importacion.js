/*
 * Pantalla de importación de campos y lotes.
 * Usa jQuery ($.ajax), Bootstrap 5 y los helpers de site.js. La lógica pura
 * (validaciones, FormData, interpretación de respuestas) vive en
 * importacion-core.js. Los datos del servidor se renderizan con .text() para
 * evitar XSS; no se usa HTML dinámico.
 */
(function (window, $) {
    'use strict';

    var api = window.ImportacionCore;
    var inicializado = false;
    var procesando = false;
    var ultimaPrevisualizacion = null;

    function mostrarAlerta(mensaje, tipo) {
        $('#importacionAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#importacionAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function limpiarAdvertenciaPlan() {
        $('#previewAdvertenciaPlan')
            .addClass('d-none')
            .text('');
        $('#previewUsoProyectado')
            .addClass('d-none')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'Ocurrió un error al procesar la importación.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function mostrarExitoSeguro(mensaje) {
        if (typeof window.mostrarExito === 'function') {
            window.mostrarExito(mensaje);
        } else {
            mostrarAlerta(mensaje, 'success');
        }
    }

    function mostrarInfoSeguro(mensaje) {
        if (typeof window.mostrarInfo === 'function') {
            window.mostrarInfo(mensaje);
        } else {
            mostrarAlerta(mensaje, 'info');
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

    function obtenerArchivo() {
        var input = document.getElementById('archivoImportacion');
        if (!input || !input.files || input.files.length === 0) {
            return null;
        }
        return input.files[0];
    }

    function obtenerMaxBytes() {
        var valor = parseInt($('#formImportacion').attr('data-max-bytes'), 10);
        if (!Number.isFinite(valor) || valor <= 0) {
            return api.MAX_BYTES_POR_DEFECTO;
        }
        return valor;
    }

    function bloquearControles(bloqueado) {
        procesando = bloqueado;
        $('#btnPrevisualizar').prop('disabled', bloqueado);
        $('#campoPorDefecto').prop('disabled', bloqueado);
        var habilitarConfirmar = !bloqueado
            && ultimaPrevisualizacion !== null
            && ultimaPrevisualizacion.filasValidas > 0;
        $('#btnConfirmar').prop('disabled', !habilitarConfirmar);
    }

    function reiniciarVista() {
        ultimaPrevisualizacion = null;
        procesando = false;
        $('#seccionPreview').addClass('d-none');
        $('#seccionResultado').addClass('d-none');
        $('#previewResumen').text('');
        $('#previewTotal').text('0');
        $('#previewValidas').text('0');
        $('#previewOmitidas').text('0');
        $('#previewErrores').text('0');
        $('#resultadoResumen').text('');
        $('#resultadoCampos').text('0');
        $('#resultadoLotes').text('0');
        $('#resultadoOmitidos').text('0');
        $('#resultadoErrores').text('0');
        $('#previewBody').empty();
        $('#resultadoBody').empty();
        $('#btnConfirmar').prop('disabled', true);
        limpiarAdvertenciaPlan();
        ocultarAlerta();
    }

    function alCambiarArchivo() {
        reiniciarVista();
        var archivo = obtenerArchivo();
        $('#nombreArchivoSeleccionado').text(archivo ? String(archivo.name || '') : '');

        if (archivo) {
            var validacion = api.validarArchivo(archivo, { maxBytes: obtenerMaxBytes() });
            if (!validacion.valido) {
                mostrarAlerta(validacion.errores[0], 'warning');
            }
        }
    }

    function alCambiarCampoPorDefecto() {
        if (procesando) {
            return;
        }
        reiniciarVista();
    }

    function crearCelda(texto) {
        var valor = texto === null || texto === undefined || texto === '' ? '-' : String(texto);
        return $('<td>').text(valor);
    }

    function crearFila(fila) {
        var $fila = $('<tr>');

        $fila.append(crearCelda(fila.numeroFila));
        $fila.append(crearCelda(fila.campoNombre));
        $fila.append(crearCelda(fila.loteNombre));
        $fila.append(
            $('<td>')
                .addClass('text-end')
                .text(api.formatearNumeroCorto(fila.superficieHectareas))
        );
        $fila.append(
            $('<td>')
                .addClass('text-end')
                .text(api.formatearNumeroCorto(fila.latitud))
        );
        $fila.append(
            $('<td>')
                .addClass('text-end')
                .text(api.formatearNumeroCorto(fila.longitud))
        );
        $fila.append(
            $('<td>')
                .addClass('text-center')
                .text(fila.tienePoligono ? 'Sí' : 'No')
        );
        $fila.append(
            $('<td>').append(
                $('<span>')
                    .addClass('badge')
                    .addClass(api.claseBadgeEstado(fila.estado))
                    .text(api.etiquetaEstado(fila.estado))
            )
        );
        $fila.append(crearCelda(fila.mensaje));

        return $fila;
    }

    function renderizarPreview(resultado) {
        $('#seccionPreview').removeClass('d-none');
        $('#previewResumen').text(api.resumirPreview(resultado));
        $('#previewTotal').text(resultado.totalFilas);
        $('#previewValidas').text(resultado.filasValidas);
        $('#previewOmitidas').text(resultado.filasOmitidas);
        $('#previewErrores').text(resultado.filasConError);

        var mensajePlan = api.mensajeAdvertenciaPlan(resultado);
        if (mensajePlan) {
            $('#previewAdvertenciaPlan').removeClass('d-none').text(mensajePlan);
        } else {
            $('#previewAdvertenciaPlan').addClass('d-none').text('');
        }

        var resumenUso = api.resumirUsoProyectado(resultado.usoProyectado);
        if (resumenUso) {
            $('#previewUsoProyectado').removeClass('d-none').text(resumenUso);
        } else {
            $('#previewUsoProyectado').addClass('d-none').text('');
        }

        var $tbody = $('#previewBody').empty();
        for (var i = 0; i < resultado.filas.length; i++) {
            $tbody.append(crearFila(resultado.filas[i]));
        }
    }

    function renderizarResultado(resultado) {
        $('#seccionResultado').removeClass('d-none');
        $('#resultadoResumen').text(api.resumirConfirmacion(resultado));
        $('#resultadoCampos').text(resultado.camposCreados);
        $('#resultadoLotes').text(resultado.lotesCreados);
        $('#resultadoOmitidos').text(resultado.omitidos);
        $('#resultadoErrores').text(resultado.errores);

        var $tbody = $('#resultadoBody').empty();
        for (var i = 0; i < resultado.filas.length; i++) {
            $tbody.append(crearFila(resultado.filas[i]));
        }
    }

    function previsualizarArchivo() {
        if (procesando) {
            return;
        }

        var archivo = obtenerArchivo();
        var validacion = api.validarArchivo(archivo, { maxBytes: obtenerMaxBytes() });
        if (!validacion.valido) {
            notificarError(validacion.errores[0]);
            return;
        }

        var formDataResultado = api.construirFormData(archivo, $('#campoPorDefecto').val(), window.FormData);
        if (!formDataResultado.valido) {
            notificarError(formDataResultado.errores[0]);
            return;
        }

        ultimaPrevisualizacion = null;
        ocultarAlerta();
        $('#seccionPreview').addClass('d-none');
        $('#previewBody').empty();
        limpiarAdvertenciaPlan();
        $('#seccionResultado').addClass('d-none');
        $('#resultadoBody').empty();
        bloquearControles(true);
        mostrarCarga('Analizando archivo...');

        $.ajax({
            url: '/Importacion/Previsualizar',
            type: 'POST',
            data: formDataResultado.formData,
            processData: false,
            contentType: false,
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                var resultado = api.interpretarPreview(response);
                if (!resultado.ok) {
                    ultimaPrevisualizacion = null;
                    $('#seccionPreview').addClass('d-none');
                    $('#previewBody').empty();
                    limpiarAdvertenciaPlan();
                    bloquearControles(false);
                    notificarError(resultado.mensaje);
                    return;
                }

                ultimaPrevisualizacion = resultado;
                renderizarPreview(resultado);
                bloquearControles(false);

                if (resultado.filasValidas === 0) {
                    mostrarAlerta('El archivo se analizó, pero no hay filas válidas para importar.', 'warning');
                } else {
                    mostrarAlerta('Vista previa lista. Revisá los datos y confirmá la importación.', 'success');
                }
            },
            error: function (xhr) {
                ocultarCarga();
                ultimaPrevisualizacion = null;
                $('#seccionPreview').addClass('d-none');
                $('#previewBody').empty();
                limpiarAdvertenciaPlan();
                bloquearControles(false);
                notificarError(api.obtenerMensajeError(xhr, 'No se pudo analizar el archivo.'));
            }
        });
    }

    function ejecutarConfirmacion(formData) {
        bloquearControles(true);
        mostrarCarga('Importando campos y lotes...');

        $.ajax({
            url: '/Importacion/Confirmar',
            type: 'POST',
            data: formData,
            processData: false,
            contentType: false,
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                var resultado = api.interpretarConfirmacion(response);
                if (!resultado.ok) {
                    bloquearControles(false);
                    notificarError(resultado.mensaje);
                    return;
                }

                ultimaPrevisualizacion = null;
                renderizarResultado(resultado);
                bloquearControles(false);

                if (resultado.errores > 0) {
                    mostrarInfoSeguro('Importación finalizada con ' + resultado.errores + ' fila(s) con error.');
                } else {
                    mostrarExitoSeguro('Importación finalizada correctamente.');
                }
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearControles(false);
                notificarError(api.obtenerMensajeError(xhr, 'No se pudo importar el archivo.'));
            }
        });
    }

    function confirmarImportacion() {
        if (procesando) {
            return;
        }

        if (!ultimaPrevisualizacion || ultimaPrevisualizacion.filasValidas <= 0) {
            notificarError('Primero previsualizá el archivo y verificá que haya filas válidas.');
            return;
        }

        var archivo = obtenerArchivo();
        var validacion = api.validarArchivo(archivo, { maxBytes: obtenerMaxBytes() });
        if (!validacion.valido) {
            notificarError(validacion.errores[0]);
            return;
        }

        var formDataResultado = api.construirFormData(archivo, $('#campoPorDefecto').val(), window.FormData);
        if (!formDataResultado.valido) {
            notificarError(formDataResultado.errores[0]);
            return;
        }

        var mensaje = 'Se importarán ' + ultimaPrevisualizacion.filasValidas
            + ' filas válidas de ' + ultimaPrevisualizacion.totalFilas
            + ' totales. ¿Confirmás?';

        if (ultimaPrevisualizacion.excedeLimites === true) {
            mensaje = api.MENSAJE_EXCEDE_LIMITES + ' ' + mensaje;
        }

        if (typeof window.mostrarConfirmacion !== 'function') {
            ejecutarConfirmacion(formDataResultado.formData);
            return;
        }

        window.mostrarConfirmacion(mensaje, 'Confirmar importación').then(function (resultado) {
            if (resultado && resultado.isConfirmed) {
                ejecutarConfirmacion(formDataResultado.formData);
            }
        });
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        $('#archivoImportacion').on('change', alCambiarArchivo);
        $('#campoPorDefecto').on('input change', alCambiarCampoPorDefecto);
        $('#btnPrevisualizar').on('click', previsualizarArchivo);
        $('#btnConfirmar').on('click', confirmarImportacion);

        bloquearControles(false);
    }

    $(document).ready(function () {
        inicializar();
    });

    window.Importacion = {
        inicializar: inicializar,
        alCambiarArchivo: alCambiarArchivo,
        alCambiarCampoPorDefecto: alCambiarCampoPorDefecto,
        previsualizarArchivo: previsualizarArchivo,
        confirmarImportacion: confirmarImportacion
    };
})(window, jQuery);
