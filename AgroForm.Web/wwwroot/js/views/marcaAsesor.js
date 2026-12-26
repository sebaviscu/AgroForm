/*
 * Vista "Marca del asesor": configuración de la marca por licencia.
 * Usa jQuery ($.ajax), FormData para el logo y los helpers de site.js.
 * La lógica pura (validaciones, payloads, URLs y respuestas) vive en
 * marcaAsesor-core.js. Los datos se muestran con .text() y atributos.
 */
(function (window, document, $) {
    'use strict';

    var inicializado = false;
    var marcaActual = null;

    function core() {
        return window.MarcaAsesorCore;
    }

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#marcaAsesorAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#marcaAsesorAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la marca del asesor.';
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
        return core().obtenerMensajeError(xhr, porDefecto);
    }

    function renderizarLogo(marca) {
        var url = core().construirUrlLogo(marca && marca.tieneLogo, marca && marca.logoVersion);
        var $preview = $('#marcaLogoPreview');
        if (url) {
            $preview.attr('src', url).removeClass('d-none');
            $('#marcaLogoVacio').addClass('d-none');
            $('#btnEliminarLogo').removeClass('d-none');
        } else {
            $preview.removeAttr('src').addClass('d-none');
            $('#marcaLogoVacio').removeClass('d-none');
            $('#btnEliminarLogo').addClass('d-none');
        }
    }

    function sincronizarPickerDesdeTexto(selectorTexto, selectorPicker) {
        var color = core().normalizarColorHex($(selectorTexto).val());
        if (color && color.length === 7) {
            $(selectorPicker).val(color.toLowerCase());
        }
    }

    function sincronizarTextoDesdePicker(selectorTexto, selectorPicker) {
        var color = core().normalizarColorHex($(selectorPicker).val());
        if (color) {
            $(selectorTexto).val(color);
        }
    }

    function llenarFormulario(marca) {
        $('#nombreComercial').val(marca.nombreComercial || '');
        $('#emailContacto').val(marca.emailContacto || '');
        $('#telefonoContacto').val(marca.telefonoContacto || '');
        $('#colorPrimario').val(marca.colorPrimario || '');
        $('#colorSecundario').val(marca.colorSecundario || '');
        $('#textoPie').val(marca.textoPie || '');
        sincronizarPickerDesdeTexto('#colorPrimario', '#colorPrimarioPicker');
        sincronizarPickerDesdeTexto('#colorSecundario', '#colorSecundarioPicker');
        renderizarLogo(marca);
    }

    function actualizarLogo(marca) {
        var base = marcaActual || {
            nombreComercial: '',
            emailContacto: '',
            telefonoContacto: '',
            colorPrimario: '',
            colorSecundario: '',
            textoPie: '',
            tieneLogo: false,
            logoVersion: ''
        };
        marcaActual = {
            nombreComercial: base.nombreComercial,
            emailContacto: base.emailContacto,
            telefonoContacto: base.telefonoContacto,
            colorPrimario: base.colorPrimario,
            colorSecundario: base.colorSecundario,
            textoPie: base.textoPie,
            tieneLogo: marca.tieneLogo === true,
            logoVersion: marca.logoVersion ? String(marca.logoVersion) : ''
        };
        renderizarLogo(marcaActual);
    }

    function aplicarMarca(marca) {
        marcaActual = marca;
        llenarFormulario(marca);
    }

    function cargarMarca() {
        var solicitud = core().construirSolicitudObtenerMarca();
        $.ajax({
            url: solicitud.url,
            type: solicitud.type,
            dataType: solicitud.dataType,
            success: function (response) {
                var resultado = core().interpretarMarca(response);
                if (!resultado.ok || !resultado.marca) {
                    notificarError(resultado.mensaje);
                    return;
                }
                aplicarMarca(resultado.marca);
            },
            error: function (xhr) {
                notificarError(mensajeDeError(xhr, 'No se pudo cargar la marca del asesor.'));
            }
        });
    }

    function guardarMarca() {
        var form = document.getElementById('formMarcaAsesor');
        if (form && !form.checkValidity()) {
            form.classList.add('was-validated');
            return;
        }

        var datos = {
            nombreComercial: $('#nombreComercial').val(),
            emailContacto: $('#emailContacto').val(),
            telefonoContacto: $('#telefonoContacto').val(),
            colorPrimario: $('#colorPrimario').val(),
            colorSecundario: $('#colorSecundario').val(),
            textoPie: $('#textoPie').val()
        };
        var armado = core().construirSolicitudGuardarMarca(datos, obtenerTokenCsrf());
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        ocultarAlerta();
        mostrarCarga('Guardando marca...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                ocultarCarga();
                var resultado = core().interpretarMarca(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                if (resultado.marca) {
                    aplicarMarca(resultado.marca);
                } else {
                    cargarMarca();
                }
                notificarExito(resultado.mensaje || 'Marca guardada correctamente.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'No se pudo guardar la marca.'));
            }
        });
    }

    function obtenerArchivoLogo() {
        var input = document.getElementById('archivoLogo');
        if (!input || !input.files || input.files.length === 0) {
            return null;
        }
        return input.files[0];
    }

    function alCambiarArchivo() {
        var archivo = obtenerArchivoLogo();
        if (!archivo) {
            return;
        }
        var validacion = core().validarLogo(archivo);
        if (!validacion.valido) {
            mostrarAlerta(validacion.errores[0], 'warning');
        } else {
            ocultarAlerta();
        }
    }

    function subirLogo() {
        var archivo = obtenerArchivoLogo();
        var armado = core().construirSolicitudSubirLogo(archivo, obtenerTokenCsrf(), window.FormData);
        if (!armado.valido) {
            notificarError(armado.errores[0]);
            return;
        }

        ocultarAlerta();
        mostrarCarga('Subiendo logo...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            data: armado.solicitud.data,
            processData: armado.solicitud.processData,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            headers: armado.solicitud.headers,
            success: function (response) {
                ocultarCarga();
                var resultado = core().interpretarMarca(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                $('#archivoLogo').val('');
                if (resultado.marca) {
                    actualizarLogo(resultado.marca);
                } else {
                    cargarMarca();
                }
                notificarExito(resultado.mensaje || 'Logo actualizado correctamente.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(mensajeDeError(xhr, 'No se pudo subir el logo.'));
            }
        });
    }

    function eliminarLogo() {
        if (!marcaActual || !marcaActual.tieneLogo) {
            return;
        }

        var confirmacion = typeof window.mostrarConfirmacion === 'function'
            ? window.mostrarConfirmacion('¿Eliminar el logo de la marca?', 'Eliminar logo')
            : Promise.resolve({ isConfirmed: false });

        confirmacion.then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return;
            }

            var armado = core().construirSolicitudEliminarLogo(obtenerTokenCsrf());
            ocultarAlerta();
            mostrarCarga('Eliminando logo...');
            $.ajax({
                url: armado.solicitud.url,
                type: armado.solicitud.type,
                dataType: armado.solicitud.dataType,
                headers: armado.solicitud.headers,
                success: function (response) {
                    ocultarCarga();
                    var respuesta = core().interpretarMarca(response);
                    if (!respuesta.ok) {
                        notificarError(respuesta.mensaje);
                        return;
                    }
                    if (respuesta.marca) {
                        actualizarLogo(respuesta.marca);
                    } else {
                        cargarMarca();
                    }
                    notificarExito(respuesta.mensaje || 'Logo eliminado correctamente.');
                },
                error: function (xhr) {
                    ocultarCarga();
                    notificarError(mensajeDeError(xhr, 'No se pudo eliminar el logo.'));
                }
            });
        });
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        $('#formMarcaAsesor').on('submit', function (evento) {
            evento.preventDefault();
            guardarMarca();
        });
        $('#formLogoMarca').on('submit', function (evento) {
            evento.preventDefault();
            subirLogo();
        });
        $('#btnSubirLogo').on('click', subirLogo);
        $('#btnEliminarLogo').on('click', eliminarLogo);
        $('#archivoLogo').on('change', alCambiarArchivo);
        $('#colorPrimarioPicker').on('input', function () {
            sincronizarTextoDesdePicker('#colorPrimario', '#colorPrimarioPicker');
        });
        $('#colorPrimario').on('input change', function () {
            sincronizarPickerDesdeTexto('#colorPrimario', '#colorPrimarioPicker');
        });
        $('#colorSecundarioPicker').on('input', function () {
            sincronizarTextoDesdePicker('#colorSecundario', '#colorSecundarioPicker');
        });
        $('#colorSecundario').on('input change', function () {
            sincronizarPickerDesdeTexto('#colorSecundario', '#colorSecundarioPicker');
        });
        $('#btnLimpiarColorPrimario').on('click', function () {
            $('#colorPrimario').val('');
        });
        $('#btnLimpiarColorSecundario').on('click', function () {
            $('#colorSecundario').val('');
        });
        cargarMarca();
    }

    $(document).ready(function () {
        inicializar();
    });

    window.MarcaAsesor = {
        inicializar: inicializar,
        cargarMarca: cargarMarca,
        guardarMarca: guardarMarca,
        subirLogo: subirLogo,
        eliminarLogo: eliminarLogo,
        alCambiarArchivo: alCambiarArchivo
    };
})(window, document, jQuery);
