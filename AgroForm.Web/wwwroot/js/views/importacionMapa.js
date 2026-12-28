/*
 * Vista "Importar mapas de rinde (CSV, ISOXML o Shapefile)".
 * Usa jQuery ($.ajax), Bootstrap 5 y los helpers de site.js. La lógica pura
 * vive en este archivo y se exporta en Node para los tests; el DOM se construye
 * siempre con .text() para evitar XSS.
 */
(function (window, document, $) {
    'use strict';

    var MAX_BYTES_POR_DEFECTO = 2 * 1024 * 1024;
    var MAX_FILAS_POR_DEFECTO = 5000;
    var MIME_PERMITIDOS = {
        '.csv': ['text/csv', 'text/plain', 'application/csv', 'application/vnd.ms-excel', 'application/octet-stream'],
        '.xml': ['text/xml', 'application/xml', 'text/plain', 'application/octet-stream'],
        '.zip': ['application/zip', 'application/x-zip-compressed', 'application/x-zip', 'multipart/x-zip', 'application/octet-stream'],
        '.shp': ['application/octet-stream', 'application/x-esri-shape', 'application/shp']
    };

    function mimesPermitidosPara(extension) {
        if (extension && MIME_PERMITIDOS[extension]) return MIME_PERMITIDOS[extension];
        var todos = [];
        Object.keys(MIME_PERMITIDOS).forEach(function (clave) {
            MIME_PERMITIDOS[clave].forEach(function (mime) {
                if (todos.indexOf(mime) === -1) todos.push(mime);
            });
        });
        return todos;
    }

    function extensionPermitida(extension) {
        return Object.prototype.hasOwnProperty.call(MIME_PERMITIDOS, extension);
    }

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function normalizarExtension(nombre) {
        var texto = limpiarTexto(nombre);
        if (!texto) return '';
        var punto = texto.lastIndexOf('.');
        if (punto < 0) return '';
        return texto.slice(punto).toLowerCase();
    }

    function normalizarTipoMime(tipo) {
        return limpiarTexto(tipo).split(';')[0].trim().toLowerCase();
    }

    function validarArchivo(archivo, opciones) {
        var errores = [];
        var opts = opciones && typeof opciones === 'object' ? opciones : {};
        var maxBytes = Number(opts.maxBytes);
        if (!Number.isFinite(maxBytes) || maxBytes <= 0) maxBytes = MAX_BYTES_POR_DEFECTO;

        if (!archivo || typeof archivo !== 'object') {
            return { valido: false, errores: ['Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.'] };
        }

        var nombre = archivo.name !== undefined ? archivo.name : archivo.nombre;
        var tamano = archivo.size !== undefined ? archivo.size : archivo.tamano;
        var tipo = archivo.type !== undefined ? archivo.type : archivo.tipo;
        nombre = limpiarTexto(nombre);
        var extension = '';
        if (!nombre) {
            errores.push('El archivo debe tener un nombre.');
        } else {
            extension = normalizarExtension(nombre);
            if (!extensionPermitida(extension)) {
                errores.push('Formato no soportado. Usá un archivo CSV, XML (ISOXML) o ZIP (Shapefile).');
            }
        }

        var bytes = Number(tamano);
        if (!Number.isFinite(bytes) || bytes <= 0) {
            errores.push('El archivo está vacío.');
        } else if (bytes > maxBytes) {
            errores.push('El archivo supera el tamaño máximo permitido.');
        }

        var mime = normalizarTipoMime(tipo);
        if (mime && mimesPermitidosPara(extension).indexOf(mime) === -1) {
            errores.push('El tipo de archivo no es válido para la extensión.');
        }

        return { valido: errores.length === 0, errores: errores };
    }

    function validarTexto(texto, opciones) {
        var errores = [];
        var opts = opciones && typeof opciones === 'object' ? opciones : {};
        var maxBytes = Number(opts.maxBytes);
        if (!Number.isFinite(maxBytes) || maxBytes <= 0) maxBytes = MAX_BYTES_POR_DEFECTO;
        var contenido = texto === null || texto === undefined ? '' : String(texto);
        if (!contenido.trim()) {
            errores.push('Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.');
        } else if (contenido.length > maxBytes) {
            errores.push('El contenido supera el tamaño máximo permitido.');
        }
        return { valido: errores.length === 0, errores: errores };
    }

    function construirFormData(archivo, texto, nombreArchivo, FormDataImpl) {
        var errores = [];
        var nombre = limpiarTexto(nombreArchivo);
        var hayArchivo = !!archivo;
        var hayTexto = limpiarTexto(texto).length > 0;

        if (!hayArchivo && !hayTexto) errores.push('Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.');
        if (nombre.length > 300) errores.push('El nombre del mapa no puede superar los 300 caracteres.');
        if (typeof FormDataImpl !== 'function') errores.push('No se pudo preparar la importación.');

        if (errores.length > 0) {
            return { valido: false, formData: null, errores: errores };
        }

        var formData = new FormDataImpl();
        if (hayArchivo) {
            formData.append('archivo', archivo);
            if (nombre) formData.append('nombreArchivo', nombre);
        } else {
            formData.append('contenidoCsv', String(texto));
            formData.append('nombreArchivo', nombre || 'mapa_pegado.csv');
        }

        return { valido: true, formData: formData, errores: [] };
    }

    function numeroEntero(valor) {
        var numero = Number(valor);
        return Number.isFinite(numero) && numero >= 0 ? numero : 0;
    }

    function interpretarRespuesta(response) {
        var vacio = {
            ok: false,
            mensaje: 'No se pudo procesar la importación de mapas.',
            estado: '',
            idImportacionMapa: 0,
            filasProcesadas: 0,
            importadas: 0,
            omitidas: 0,
            errores: 0,
            filas: [],
            resumenes: []
        };

        if (!response || typeof response !== 'object') return vacio;
        var mensaje = typeof response.message === 'string' && response.message.trim()
            ? response.message.trim()
            : vacio.mensaje;
        if (response.success !== true) {
            return {
                ok: false,
                mensaje: mensaje,
                estado: '',
                idImportacionMapa: 0,
                filasProcesadas: 0,
                importadas: 0,
                omitidas: 0,
                errores: 0,
                filas: [],
                resumenes: []
            };
        }

        var objeto = response.object && typeof response.object === 'object' ? response.object : {};
        var filas = Array.isArray(objeto.filas) ? objeto.filas : [];
        var resumenes = Array.isArray(objeto.resumenes) ? objeto.resumenes : [];

        return {
            ok: true,
            mensaje: mensaje,
            estado: limpiarTexto(objeto.estado),
            idImportacionMapa: numeroEntero(objeto.idImportacionMapa),
            filasProcesadas: numeroEntero(objeto.filasProcesadas),
            importadas: numeroEntero(objeto.importadas),
            omitidas: numeroEntero(objeto.omitidas),
            errores: numeroEntero(objeto.errores),
            filas: filas.map(function (fila) {
                var item = fila && typeof fila === 'object' ? fila : {};
                return {
                    numeroFila: numeroEntero(item.numeroFila),
                    lote: limpiarTexto(item.lote),
                    estado: limpiarTexto(item.estado),
                    mensaje: limpiarTexto(item.mensaje)
                };
            }),
            resumenes: resumenes.map(function (resumen) {
                var item = resumen && typeof resumen === 'object' ? resumen : {};
                return {
                    id: numeroEntero(item.id),
                    idLote: numeroEntero(item.idLote),
                    lote: limpiarTexto(item.lote),
                    rendimientoPorHa: item.rendimientoPorHa,
                    superficie: item.superficie,
                    cultivo: limpiarTexto(item.cultivo),
                    fecha: limpiarTexto(item.fecha),
                    observacion: limpiarTexto(item.observacion)
                };
            })
        };
    }

    function interpretarListado(response) {
        if (!response || response.success !== true || !Array.isArray(response.listObject)) return [];
        return response.listObject.map(function (item) {
            var importacion = item && typeof item === 'object' ? item : {};
            var resumenes = Array.isArray(importacion.resumenes) ? importacion.resumenes : [];
            return {
                id: numeroEntero(importacion.id),
                nombreArchivo: limpiarTexto(importacion.nombreArchivo),
                formato: limpiarTexto(importacion.formato),
                estado: limpiarTexto(importacion.estado),
                mensajeError: limpiarTexto(importacion.mensajeError),
                filasProcesadas: numeroEntero(importacion.filasProcesadas),
                fecha: limpiarTexto(importacion.fecha),
                resumenes: resumenes.length
            };
        });
    }

    function obtenerMensajeError(xhr, fallback) {
        var porDefecto = fallback || 'No se pudo procesar la importación de mapas.';
        if (!xhr) return porDefecto;
        var respuesta = xhr.responseJSON || {};
        var mensaje = respuesta.message !== undefined ? respuesta.message : respuesta.Message;
        if (mensaje === null || mensaje === undefined) return porDefecto;
        var texto = String(mensaje).trim();
        return texto.length > 0 ? texto : porDefecto;
    }

    function claseBadgeEstado(estado) {
        var valor = limpiarTexto(estado);
        if (valor === 'Importada' || valor === 'Listo') return 'bg-success';
        if (valor === 'Omitida') return 'bg-warning text-dark';
        if (valor === 'Error') return 'bg-danger';
        return 'bg-secondary';
    }

    function etiquetaEstado(estado) {
        var valor = limpiarTexto(estado);
        return valor || 'Sin estado';
    }

    function resumirResultado(resultado) {
        if (!resultado || typeof resultado !== 'object') {
            return '0 filas procesadas: 0 importadas, 0 omitidas, 0 con error.';
        }
        var filas = numeroEntero(resultado.filasProcesadas);
        var importadas = numeroEntero(resultado.importadas);
        var omitidas = numeroEntero(resultado.omitidas);
        var errores = numeroEntero(resultado.errores);
        return filas + ' filas procesadas: ' + importadas + ' importadas, '
            + omitidas + ' omitidas, ' + errores + ' con error.';
    }

    function formatearFecha(fecha) {
        var texto = limpiarTexto(fecha);
        if (!texto) return '-';
        var partes = texto.slice(0, 10).split('-');
        if (partes.length !== 3) return texto;
        return partes[2] + '/' + partes[1] + '/' + partes[0];
    }

    var core = {
        MAX_BYTES_POR_DEFECTO: MAX_BYTES_POR_DEFECTO,
        MAX_FILAS_POR_DEFECTO: MAX_FILAS_POR_DEFECTO,
        limpiarTexto: limpiarTexto,
        normalizarExtension: normalizarExtension,
        normalizarTipoMime: normalizarTipoMime,
        validarArchivo: validarArchivo,
        validarTexto: validarTexto,
        construirFormData: construirFormData,
        interpretarRespuesta: interpretarRespuesta,
        interpretarListado: interpretarListado,
        obtenerMensajeError: obtenerMensajeError,
        claseBadgeEstado: claseBadgeEstado,
        etiquetaEstado: etiquetaEstado,
        resumirResultado: resumirResultado,
        formatearFecha: formatearFecha
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    var inicializado = false;
    var procesando = false;
    var ultimoResultado = null;

    function mostrarAlerta(mensaje, tipo) {
        $('#importacionMapaAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#importacionMapaAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la importación de mapas.';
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
        }
    }

    function obtenerArchivo() {
        var input = document.getElementById('archivoMapa');
        if (!input || !input.files || input.files.length === 0) return null;
        return input.files[0];
    }

    function obtenerMaxBytes() {
        var valor = parseInt($('#formImportacionMapa').attr('data-max-bytes'), 10);
        if (!Number.isFinite(valor) || valor <= 0) return MAX_BYTES_POR_DEFECTO;
        return valor;
    }

    function bloquearControles(bloqueado) {
        procesando = bloqueado;
        $('#btnProcesarMapa').prop('disabled', bloqueado);
        $('#archivoMapa').prop('disabled', bloqueado);
        $('#contenidoCsv').prop('disabled', bloqueado);
        $('#nombreArchivoMapa').prop('disabled', bloqueado);
    }

    function crearCelda(texto) {
        var valor = texto === null || texto === undefined || texto === '' ? '-' : String(texto);
        return $('<td>').text(valor);
    }

    function crearFilaResultado(fila) {
        var $fila = $('<tr>');
        $fila.append(crearCelda(fila.numeroFila));
        $fila.append(crearCelda(fila.lote));
        $fila.append(
            $('<td>').append(
                $('<span>')
                    .addClass('badge')
                    .addClass(claseBadgeEstado(fila.estado))
                    .text(etiquetaEstado(fila.estado))
            )
        );
        $fila.append(crearCelda(fila.mensaje));
        return $fila;
    }

    function renderizarResultado(resultado) {
        ultimoResultado = resultado;
        $('#seccionResultadoMapa').removeClass('d-none');
        $('#resultadoMapaResumen').text(resumirResultado(resultado));
        $('#resultadoMapaImportadas').text(resultado.importadas);
        $('#resultadoMapaOmitidas').text(resultado.omitidas);
        $('#resultadoMapaErrores').text(resultado.errores);

        var $tbody = $('#resultadoMapaBody').empty();
        for (var i = 0; i < resultado.filas.length; i++) {
            $tbody.append(crearFilaResultado(resultado.filas[i]));
        }
    }

    function crearFilaHistorial(importacion) {
        var $fila = $('<tr>');
        $fila.append(crearCelda(importacion.fecha ? formatearFecha(importacion.fecha) : '-'));
        $fila.append(crearCelda(importacion.nombreArchivo));
        $fila.append(
            $('<td>').append(
                $('<span>')
                    .addClass('badge')
                    .addClass(claseBadgeEstado(importacion.estado))
                    .text(etiquetaEstado(importacion.estado))
            )
        );
        $fila.append($('<td>').addClass('text-end').text(importacion.filasProcesadas));
        var resumen = importacion.mensajeError || (importacion.resumenes + ' lote(s)');
        $fila.append(crearCelda(resumen));
        return $fila;
    }

    function renderizarHistorial(lista) {
        var $tbody = $('#importacionesMapaBody').empty();
        for (var i = 0; i < lista.length; i++) {
            $tbody.append(crearFilaHistorial(lista[i]));
        }
    }

    function cargarHistorial() {
        $.ajax({
            url: '/ImportacionMapa/Listar',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                renderizarHistorial(interpretarListado(response));
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron obtener las importaciones de mapas.'));
            }
        });
    }

    function procesarImportacion() {
        if (procesando) return;

        var archivo = obtenerArchivo();
        var texto = $('#contenidoCsv').val();
        var nombreArchivo = $('#nombreArchivoMapa').val();
        var maxBytes = obtenerMaxBytes();

        var validacion = archivo
            ? validarArchivo(archivo, { maxBytes: maxBytes })
            : validarTexto(texto, { maxBytes: maxBytes });
        if (!validacion.valido) {
            notificarError(validacion.errores[0]);
            return;
        }

        var armado = construirFormData(archivo, texto, nombreArchivo, window.FormData);
        if (!armado.valido) {
            notificarError(armado.errores[0]);
            return;
        }

        ocultarAlerta();
        bloquearControles(true);
        mostrarCarga('Procesando mapa...');

        $.ajax({
            url: '/ImportacionMapa/Procesar',
            type: 'POST',
            data: armado.formData,
            processData: false,
            contentType: false,
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                var resultado = interpretarRespuesta(response);
                bloquearControles(false);

                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }

                renderizarResultado(resultado);
                if (resultado.estado === 'Error' || resultado.errores > 0 || resultado.omitidas > 0) {
                    mostrarInfoSeguro(resumirResultado(resultado));
                } else {
                    mostrarExitoSeguro('Importación de mapa finalizada correctamente.');
                }
                cargarHistorial();
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearControles(false);
                notificarError(obtenerMensajeError(xhr, 'No se pudo procesar la importación de mapas.'));
            }
        });
    }

    function alCambiarArchivo() {
        var archivo = obtenerArchivo();
        $('#nombreArchivoMapaSeleccionado').text(archivo ? String(archivo.name || '') : '');
        if (archivo) {
            var validacion = validarArchivo(archivo, { maxBytes: obtenerMaxBytes() });
            if (!validacion.valido) {
                mostrarAlerta(validacion.errores[0], 'warning');
            } else {
                ocultarAlerta();
            }
        }
    }

    function inicializar() {
        if (inicializado) return;
        inicializado = true;

        $('#archivoMapa').on('change', alCambiarArchivo);
        $('#formImportacionMapa').on('submit', function (evento) {
            if (evento && typeof evento.preventDefault === 'function') evento.preventDefault();
            procesarImportacion();
        });
        $('#btnActualizarMapas').on('click', cargarHistorial);
        bloquearControles(false);
    }

    $(document).ready(function () {
        inicializar();
    });

    window.ImportacionMapa = {
        inicializar: inicializar,
        procesarImportacion: procesarImportacion,
        cargarHistorial: cargarHistorial,
        renderizarResultado: renderizarResultado
    };
})(typeof window !== 'undefined' ? window : this,
   typeof document !== 'undefined' ? document : null,
   typeof jQuery !== 'undefined' ? jQuery : null);
