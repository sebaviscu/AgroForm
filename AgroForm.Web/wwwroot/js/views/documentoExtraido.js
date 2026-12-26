/*
 * Pantalla de lectura de documentos (análisis de suelo y remitos).
 * Sube archivos por $.ajax con FormData, lista con DataTables y permite
 * editar/confirmar o cancelar el borrador. Todo dato dinámico se escapa o se
 * inserta con .text(); no se construye HTML dinámico sin escapar.
 */
(function (window, document, $) {
    'use strict';

    var MAX_BYTES_POR_DEFECTO = 5 * 1024 * 1024;
    var MIME_GENERICO = 'application/octet-stream';
    var EXTENSIONES_PERMITIDAS = ['.pdf', '.png', '.jpg', '.jpeg', '.webp', '.txt', '.csv'];
    var TIPOS_MIME = {
        '.pdf': ['application/pdf'],
        '.png': ['image/png'],
        '.jpg': ['image/jpeg'],
        '.jpeg': ['image/jpeg'],
        '.webp': ['image/webp'],
        '.txt': ['text/plain'],
        '.csv': ['text/csv', 'text/plain', 'application/csv', 'application/vnd.ms-excel']
    };
    var TIPOS_DOCUMENTO = ['AnalisisSuelo', 'Remito'];

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function normalizarExtension(nombre) {
        if (typeof nombre !== 'string') return '';
        var texto = nombre.trim().toLowerCase();
        if (!texto) return '';
        var sufijo = texto.slice(texto.lastIndexOf('.'));
        if (sufijo && /^\.[a-z0-9]+$/.test(sufijo)) return sufijo;
        return '';
    }

    function normalizarTipoMime(tipo) {
        if (tipo === null || tipo === undefined) return '';
        return String(tipo).split(';')[0].trim().toLowerCase();
    }

    function validarArchivoDocumento(archivo, opciones) {
        if (!archivo || typeof archivo !== 'object') {
            return { valido: false, errores: ['Seleccioná un archivo para subir.'] };
        }
        var nombre = limpiarTexto(archivo.nombre !== undefined ? archivo.nombre : archivo.name);
        var tamano = archivo.tamano !== undefined ? archivo.tamano : archivo.size;
        var tipo = archivo.tipo !== undefined ? archivo.tipo : archivo.type;
        var errores = [];

        if (!nombre) errores.push('Seleccioná un archivo para subir.');
        var extension = normalizarExtension(nombre);
        if (nombre && EXTENSIONES_PERMITIDAS.indexOf(extension) === -1) {
            errores.push('Formato no soportado. Usá PDF, PNG, JPG, WEBP, TXT o CSV.');
        }

        var mime = normalizarTipoMime(tipo);
        if (nombre && extension && EXTENSIONES_PERMITIDAS.indexOf(extension) !== -1
            && mime && mime !== MIME_GENERICO && TIPOS_MIME[extension].indexOf(mime) === -1) {
            errores.push('El tipo de archivo no es válido para la extensión.');
        }

        var numeroTamano = Number(tamano);
        if (!isFinite(numeroTamano) || numeroTamano <= 0) {
            errores.push('El archivo está vacío.');
        } else {
            var maxBytes = MAX_BYTES_POR_DEFECTO;
            if (opciones && typeof opciones === 'object' && typeof opciones.maxBytes === 'number'
                && isFinite(opciones.maxBytes) && opciones.maxBytes > 0) {
                maxBytes = opciones.maxBytes;
            }
            if (numeroTamano > maxBytes) {
                errores.push('El archivo supera el tamaño máximo permitido.');
            }
        }

        return { valido: errores.length === 0, errores: errores };
    }

    function construirFormDataDocumento(archivo, tipoDocumento, FormDataImpl) {
        var errores = [];
        var validacion = validarArchivoDocumento(archivo);
        if (!validacion.valido) errores = errores.concat(validacion.errores);

        var tipo = limpiarTexto(tipoDocumento);
        if (tipo && tipo !== 'auto' && TIPOS_DOCUMENTO.indexOf(tipo) === -1) {
            errores.push('El tipo de documento seleccionado no es válido.');
        }

        if (typeof FormDataImpl !== 'function') {
            errores.push('No se pudo preparar el archivo para enviar.');
        }

        if (errores.length > 0) {
            return { valido: false, formData: null, errores: errores };
        }

        var formData = new FormDataImpl();
        formData.append('archivo', archivo);
        if (tipo && tipo !== 'auto') {
            formData.append('tipoDocumento', tipo);
        }
        return { valido: true, formData: formData, errores: [] };
    }

    function parsearNumero(valor) {
        if (typeof valor === 'number') return isFinite(valor) ? valor : null;
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!texto) return null;
        if (texto.indexOf(',') !== -1) {
            if (/^-?\d{1,3}(\.\d{3})+(,\d+)?$/.test(texto)) {
                texto = texto.replace(/\./g, '');
            }
            texto = texto.replace(',', '.');
        }
        if (!/^-?\d+(\.\d+)?$/.test(texto)) return null;
        var numero = Number(texto);
        return isFinite(numero) ? numero : null;
    }

    function parsearEnteroPositivo(valor) {
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!texto) return null;
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        return Number.isSafeInteger(numero) && numero > 0 ? numero : null;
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

    function construirPayloadConfirmacion(borrador) {
        var entrada = borrador && typeof borrador === 'object' ? borrador : {};
        var errores = [];
        var tipo = limpiarTexto(entrada.tipoDocumento);
        if (TIPOS_DOCUMENTO.indexOf(tipo) === -1) {
            errores.push('El tipo de documento es inválido.');
            return { valido: false, errores: errores, payload: null };
        }

        var fecha = limpiarTexto(entrada.fecha);
        if (fecha && !fechaIsoValida(fecha)) {
            errores.push('Ingresá una fecha válida.');
            fecha = '';
        }

        var observacion = limpiarTexto(entrada.observacion);
        var payload = {
            tipoDocumento: tipo,
            fecha: fecha || null,
            observacion: observacion || null
        };

        if (tipo === 'AnalisisSuelo') {
            var camposNumericos = [
                ['ph', 'pH'],
                ['materiaOrganica', 'materia orgánica'],
                ['nitrogeno', 'nitrógeno'],
                ['fosforo', 'fósforo'],
                ['potasio', 'potasio'],
                ['conductividadElectrica', 'conductividad eléctrica'],
                ['cic', 'CIC'],
                ['profundidadCm', 'profundidad']
            ];
            var tieneDato = false;
            camposNumericos.forEach(function (par) {
                var clave = par[0];
                var etiqueta = par[1];
                var crudo = entrada[clave];
                if (limpiarTexto(crudo) === '') {
                    payload[clave] = null;
                    return;
                }
                var numero = parsearNumero(crudo);
                if (numero === null) {
                    errores.push('El campo ' + etiqueta + ' debe ser un número válido.');
                    return;
                }
                if ((clave === 'ph' && (numero < 0 || numero > 14))) {
                    errores.push('El pH debe estar entre 0 y 14.');
                } else if (numero < 0) {
                    errores.push('Los valores del análisis no pueden ser negativos.');
                }
                payload[clave] = numero;
                tieneDato = true;
            });

            var idLoteCrudo = limpiarTexto(entrada.idLote);
            if (idLoteCrudo !== '' && parsearEnteroPositivo(idLoteCrudo) === null) {
                errores.push('El ID de lote debe ser un número entero positivo.');
            }
            payload.idLote = idLoteCrudo === '' ? null : parsearEnteroPositivo(idLoteCrudo);
            payload.loteNombre = limpiarTexto(entrada.loteNombre) || null;
            payload.laboratorio = limpiarTexto(entrada.laboratorio) || null;
            payload.textura = limpiarTexto(entrada.textura) || null;
            if (payload.textura && payload.textura.length > 50) {
                errores.push('La textura no puede superar los 50 caracteres.');
            }
            if (payload.loteNombre || payload.textura) tieneDato = true;
            if (!tieneDato) {
                errores.push('Cargá al menos un parámetro del análisis (pH, materia orgánica, textura, etc.).');
            }
        } else {
            var idProductoCrudo = limpiarTexto(entrada.idProducto);
            var idProducto = parsearEnteroPositivo(idProductoCrudo);
            if (idProductoCrudo !== '' && idProducto === null) {
                errores.push('El ID de producto debe ser un número entero positivo.');
            }
            payload.idProducto = idProducto;
            var idDepositoCrudo = limpiarTexto(entrada.idDeposito);
            var idDeposito = parsearEnteroPositivo(idDepositoCrudo);
            if (idDepositoCrudo !== '' && idDeposito === null) {
                errores.push('El ID de depósito debe ser un número entero positivo.');
            }
            payload.idDeposito = idDeposito;
            payload.proveedor = limpiarTexto(entrada.proveedor) || null;
            if (payload.proveedor && payload.proveedor.length > 200) {
                errores.push('El proveedor no puede superar los 200 caracteres.');
            }
            payload.numeroRemito = limpiarTexto(entrada.numeroRemito) || null;
            if (payload.numeroRemito && payload.numeroRemito.length > 100) {
                errores.push('El número de remito no puede superar los 100 caracteres.');
            }
            payload.numeroComprobante = limpiarTexto(entrada.numeroComprobante) || null;
            if (payload.numeroComprobante && payload.numeroComprobante.length > 100) {
                errores.push('El número de comprobante no puede superar los 100 caracteres.');
            }
            payload.productoTexto = limpiarTexto(entrada.productoTexto) || null;
            if (!payload.idProducto && !payload.productoTexto) {
                errores.push('Seleccioná un producto o indicá su nombre antes de confirmar.');
            }

            var cantidad = parsearNumero(entrada.cantidad);
            if (cantidad === null || cantidad <= 0) {
                errores.push('La cantidad debe ser mayor a cero.');
            }
            payload.cantidad = cantidad;

            var precioCrudo = limpiarTexto(entrada.precioUnitario);
            var precio = precioCrudo === '' ? null : parsearNumero(precioCrudo);
            if (precioCrudo !== '' && (precio === null || precio <= 0)) {
                errores.push('El precio unitario debe ser mayor a cero.');
            }
            payload.precioUnitario = precio;

            var totalCrudo = limpiarTexto(entrada.total);
            var total = totalCrudo === '' ? null : parsearNumero(totalCrudo);
            if (totalCrudo !== '' && (total === null || total <= 0)) {
                errores.push('El total debe ser mayor a cero.');
            }
            payload.total = total;

            if (!payload.precioUnitario && !payload.total) {
                errores.push('Indicá el precio unitario o el total.');
            }

            var moneda = limpiarTexto(entrada.moneda).toUpperCase() || 'ARS';
            if (moneda !== 'ARS' && moneda !== 'USD') {
                errores.push('La moneda debe ser ARS o USD.');
            }
            payload.moneda = moneda;
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }
        return { valido: true, errores: [], payload: payload };
    }

    function etiquetaEstado(estado) {
        var textos = {
            Pendiente: 'Pendiente',
            Procesado: 'Procesado',
            Confirmado: 'Confirmado',
            Cancelado: 'Cancelado',
            Error: 'Error'
        };
        return textos[estado] || estado || 'Sin estado';
    }

    function claseBadgeEstado(estado) {
        if (estado === 'Confirmado') return 'bg-success';
        if (estado === 'Procesado') return 'bg-primary';
        if (estado === 'Error') return 'bg-danger';
        if (estado === 'Cancelado') return 'bg-secondary';
        if (estado === 'Pendiente') return 'bg-warning text-dark';
        return 'bg-light text-dark';
    }

    function normalizarDocumento(documento) {
        if (!documento || typeof documento !== 'object') {
            return {
                id: 0,
                nombreArchivo: '',
                tipoDocumento: '',
                estado: '',
                error: '',
                idEntidadResultado: null,
                fechaCreacion: null,
                borrador: null
            };
        }
        return {
            id: parseInt(documento.id, 10) || 0,
            nombreArchivo: limpiarTexto(documento.nombreArchivo),
            tipoContenido: limpiarTexto(documento.tipoContenido),
            tamanoBytes: Number(documento.tamanoBytes) || 0,
            tipoDocumento: limpiarTexto(documento.tipoDocumento),
            estado: limpiarTexto(documento.estado),
            error: limpiarTexto(documento.error),
            idEntidadResultado: documento.idEntidadResultado !== undefined && documento.idEntidadResultado !== null
                ? documento.idEntidadResultado
                : null,
            fechaCreacion: documento.fechaCreacion || null,
            textoExtraido: documento.textoExtraido || '',
            borrador: documento.borrador && typeof documento.borrador === 'object' ? documento.borrador : null
        };
    }

    function interpretarDocumento(response) {
        if (!response || typeof response !== 'object') {
            return { ok: false, mensaje: 'No se pudo procesar el documento.', documento: null };
        }
        if (response.success !== true) {
            return {
                ok: false,
                mensaje: limpiarTexto(response.message) || 'No se pudo procesar el documento.',
                documento: null
            };
        }
        return {
            ok: true,
            mensaje: limpiarTexto(response.message),
            documento: normalizarDocumento(response.object)
        };
    }

    function interpretarLista(response) {
        if (!response || typeof response !== 'object' || response.success !== true) {
            return {
                ok: false,
                mensaje: response && typeof response === 'object' ? limpiarTexto(response.message) : '',
                documentos: []
            };
        }
        var lista = Array.isArray(response.listObject) ? response.listObject : [];
        return {
            ok: true,
            mensaje: limpiarTexto(response.message),
            documentos: lista.filter(function (d) { return d && typeof d === 'object'; }).map(normalizarDocumento)
        };
    }

    function interpretarConfirmacion(response) {
        if (!response || typeof response !== 'object' || response.success !== true) {
            return {
                ok: false,
                mensaje: response && typeof response === 'object'
                    ? limpiarTexto(response.message) || 'No se pudo confirmar el documento.'
                    : 'No se pudo confirmar el documento.',
                idEntidadResultado: null,
                idGasto: null
            };
        }
        var objeto = response.object && typeof response.object === 'object' ? response.object : {};
        return {
            ok: true,
            mensaje: limpiarTexto(response.message) || 'Documento confirmado correctamente.',
            idDocumento: parseInt(objeto.idDocumento, 10) || 0,
            estado: limpiarTexto(objeto.estado),
            idEntidadResultado: objeto.idEntidadResultado !== undefined ? objeto.idEntidadResultado : null,
            idGasto: objeto.idGasto !== undefined ? objeto.idGasto : null
        };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensaje = porDefecto || 'No se pudo completar la operación.';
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
        MAX_BYTES_POR_DEFECTO: MAX_BYTES_POR_DEFECTO,
        MIME_GENERICO: MIME_GENERICO,
        EXTENSIONES_PERMITIDAS: EXTENSIONES_PERMITIDAS,
        TIPOS_MIME: TIPOS_MIME,
        TIPOS_DOCUMENTO: TIPOS_DOCUMENTO,
        normalizarExtension: normalizarExtension,
        normalizarTipoMime: normalizarTipoMime,
        validarArchivoDocumento: validarArchivoDocumento,
        construirFormDataDocumento: construirFormDataDocumento,
        parsearNumero: parsearNumero,
        parsearEnteroPositivo: parsearEnteroPositivo,
        fechaIsoValida: fechaIsoValida,
        construirPayloadConfirmacion: construirPayloadConfirmacion,
        etiquetaEstado: etiquetaEstado,
        claseBadgeEstado: claseBadgeEstado,
        interpretarDocumento: interpretarDocumento,
        interpretarLista: interpretarLista,
        interpretarConfirmacion: interpretarConfirmacion,
        obtenerMensajeError: obtenerMensajeError
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    var tabla = null;
    var documentoActual = null;
    var procesando = false;

    function escapar(valor) {
        if (typeof window.escapeHtml === 'function') return window.escapeHtml(valor);
        return limpiarTexto(valor);
    }

    function puedeConfirmar() {
        var valor = $('#documentoExtraidoApp').attr('data-puede-confirmar');
        return valor === true || valor === 'true';
    }

    function maxBytesConfigurados() {
        var valor = parseInt($('#documentoExtraidoApp').attr('data-max-bytes'), 10);
        return isFinite(valor) && valor > 0 ? valor : MAX_BYTES_POR_DEFECTO;
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#documentoAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + (tipo || 'info'))
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#documentoAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') window.mostrarError(texto);
    }

    function mostrarCarga(mensaje) {
        if (typeof window.mostrarLoading === 'function') window.mostrarLoading(mensaje);
    }

    function ocultarCarga() {
        if (typeof window.cerrarAlertas === 'function') window.cerrarAlertas();
    }

    function bloquearBotones(bloqueado) {
        procesando = bloqueado;
        $('#btnSubirDocumento').prop('disabled', bloqueado);
        $('#btnConfirmarBorrador').prop('disabled', bloqueado || !puedeConfirmar());
        $('#btnCancelarDocumento').prop('disabled', bloqueado);
    }

    function obtenerArchivo() {
        var input = document.getElementById('archivoDocumento');
        if (!input || !input.files || input.files.length === 0) return null;
        return input.files[0];
    }

    function accionesHtml(doc) {
        var partes = [];
        var id = parseInt(doc.id, 10) || 0;
        partes.push('<button type="button" class="btn btn-sm btn-outline-secondary btn-documento-accion me-1" data-id="' + id + '" data-accion="revisar">Revisar</button>');
        if (doc.estado === 'Error') {
            partes.push('<button type="button" class="btn btn-sm btn-outline-warning btn-documento-accion me-1" data-id="' + id + '" data-accion="reintentar">Reintentar</button>');
        }
        if (doc.estado !== 'Confirmado' && doc.estado !== 'Cancelado') {
            partes.push('<button type="button" class="btn btn-sm btn-outline-danger btn-documento-accion" data-id="' + id + '" data-accion="cancelar">Cancelar</button>');
        }
        return partes.join('');
    }

    function filaDataTable(doc) {
        return {
            fechaCreacion: doc.fechaCreacion ? escapar(String(doc.fechaCreacion).slice(0, 10)) : '-',
            nombreArchivo: escapar(doc.nombreArchivo || '-'),
            tipoDocumento: escapar(doc.tipoDocumento || '-'),
            estado: '<span class="badge ' + claseBadgeEstado(doc.estado) + '">' + escapar(etiquetaEstado(doc.estado)) + '</span>',
            detalle: escapar(doc.error || (doc.idEntidadResultado ? ('Entidad #' + doc.idEntidadResultado) : '-')),
            acciones: accionesHtml(doc)
        };
    }

    function crearFilaSimple(doc) {
        var $fila = $('<tr>');
        $fila.append($('<td>').text(doc.fechaCreacion ? String(doc.fechaCreacion).slice(0, 10) : '-'));
        $fila.append($('<td>').text(doc.nombreArchivo || '-'));
        $fila.append($('<td>').text(doc.tipoDocumento || '-'));
        var $estado = $('<td>').append(
            $('<span>').addClass('badge').addClass(claseBadgeEstado(doc.estado)).text(etiquetaEstado(doc.estado))
        );
        $fila.append($estado);
        $fila.append($('<td>').text(doc.error || (doc.idEntidadResultado ? ('Entidad #' + doc.idEntidadResultado) : '-')));
        var $acciones = $('<td>');
        var $revisar = $('<button>')
            .attr('type', 'button')
            .addClass('btn btn-sm btn-outline-secondary btn-documento-accion')
            .attr('data-id', doc.id)
            .attr('data-accion', 'revisar')
            .text('Revisar');
        $acciones.append($revisar);
        $fila.append($acciones);
        return $fila;
    }

    function renderizarListado(documentos) {
        if ($.fn && $.fn.DataTable && $('#tblDocumentos').length) {
            if (!tabla) {
                tabla = $('#tblDocumentos').DataTable({
                    data: documentos.map(filaDataTable),
                    columns: [
                        { data: 'fechaCreacion', render: function (d) { return d; } },
                        { data: 'nombreArchivo', render: function (d) { return d; } },
                        { data: 'tipoDocumento', render: function (d) { return d; } },
                        { data: 'estado', render: function (d) { return d; } },
                        { data: 'detalle', render: function (d) { return d; } },
                        { data: 'acciones', orderable: false, render: function (d) { return d; } }
                    ],
                    order: [],
                    pageLength: 10,
                    language: { emptyTable: 'No hay documentos subidos.' }
                });
            } else {
                tabla.clear();
                tabla.rows.add(documentos.map(filaDataTable));
                tabla.draw();
            }
            return;
        }

        var $tbody = $('#tblDocumentos tbody').empty();
        for (var i = 0; i < documentos.length; i++) {
            $tbody.append(crearFilaSimple(documentos[i]));
        }
    }

    function cargarListado() {
        $.ajax({
            url: '/DocumentoExtraido/Listar',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                var resultado = interpretarLista(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                renderizarListado(resultado.documentos);
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron obtener los documentos.'));
            }
        });
    }

    function subirDocumento() {
        if (procesando) return;
        var archivo = obtenerArchivo();
        var tipo = $('#tipoDocumento').val();
        var formDataResultado = construirFormDataDocumento(archivo, tipo, window.FormData);
        if (!formDataResultado.valido) {
            notificarError(formDataResultado.errores[0]);
            return;
        }
        var validacion = validarArchivoDocumento(archivo, { maxBytes: maxBytesConfigurados() });
        if (!validacion.valido) {
            notificarError(validacion.errores[0]);
            return;
        }

        ocultarAlerta();
        bloquearBotones(true);
        mostrarCarga('Subiendo documento...');

        $.ajax({
            url: '/DocumentoExtraido/Subir',
            type: 'POST',
            data: formDataResultado.formData,
            processData: false,
            contentType: false,
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                bloquearBotones(false);
                var resultado = interpretarDocumento(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                cargarListado();
                if (resultado.documento.estado === 'Error') {
                    notificarError(resultado.documento.error || resultado.mensaje || 'No se pudo extraer el documento.');
                    return;
                }
                if (typeof window.mostrarExito === 'function') window.mostrarExito(resultado.mensaje || 'Documento procesado correctamente.');
                if (resultado.documento.estado === 'Procesado') {
                    abrirBorrador(resultado.documento);
                }
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearBotones(false);
                notificarError(obtenerMensajeError(xhr, 'No se pudo subir el documento.'));
            }
        });
    }

    function abrirBorrador(documento) {
        documentoActual = normalizarDocumento(documento);
        var borrador = documentoActual.borrador || {};
        var tipo = documentoActual.tipoDocumento || borrador.tipoDocumento || 'AnalisisSuelo';
        if (tipo === 'Remito') {
            $('#camposAnalisis').addClass('d-none');
            $('#camposRemito').removeClass('d-none');
        } else {
            $('#camposAnalisis').removeClass('d-none');
            $('#camposRemito').addClass('d-none');
        }

        $('#borradorDocumentoId').val(documentoActual.id);
        $('#borradorTitulo').text((documentoActual.nombreArchivo || 'Documento') + ' - ' + etiquetaEstado(documentoActual.estado));
        $('#borradorConfianza').text(borrador.confianza !== null && borrador.confianza !== undefined
            ? ('Confianza: ' + borrador.confianza)
            : '');
        var advertencias = Array.isArray(borrador.advertencias)
            ? borrador.advertencias.filter(function (a) { return limpiarTexto(a).length > 0; }).join(' ')
            : '';
        if (advertencias) {
            $('#borradorAdvertencias').removeClass('d-none').text(advertencias);
        } else {
            $('#borradorAdvertencias').addClass('d-none').text('');
        }
        $('#borradorFecha').val(borrador.fecha ? String(borrador.fecha).slice(0, 10) : '');
        $('#borradorLoteId').val(borrador.idLote !== null && borrador.idLote !== undefined ? borrador.idLote : '');
        $('#borradorLoteNombre').val(borrador.loteNombre || '');
        $('#borradorLaboratorio').val(borrador.laboratorio || '');
        $('#borradorPH').val(borrador.ph !== null && borrador.ph !== undefined ? borrador.ph : '');
        $('#borradorMateriaOrganica').val(borrador.materiaOrganica !== null && borrador.materiaOrganica !== undefined ? borrador.materiaOrganica : '');
        $('#borradorNitrogeno').val(borrador.nitrogeno !== null && borrador.nitrogeno !== undefined ? borrador.nitrogeno : '');
        $('#borradorFosforo').val(borrador.fosforo !== null && borrador.fosforo !== undefined ? borrador.fosforo : '');
        $('#borradorPotasio').val(borrador.potasio !== null && borrador.potasio !== undefined ? borrador.potasio : '');
        $('#borradorConductividadElectrica').val(borrador.conductividadElectrica !== null && borrador.conductividadElectrica !== undefined ? borrador.conductividadElectrica : '');
        $('#borradorCIC').val(borrador.cic !== null && borrador.cic !== undefined ? borrador.cic : '');
        $('#borradorProfundidadCm').val(borrador.profundidadCm !== null && borrador.profundidadCm !== undefined ? borrador.profundidadCm : '');
        $('#borradorTextura').val(borrador.textura || '');
        $('#borradorProveedor').val(borrador.proveedor || '');
        $('#borradorNumeroRemito').val(borrador.numeroRemito || '');
        $('#borradorNumeroComprobante').val(borrador.numeroComprobante || '');
        $('#borradorProductoTexto').val(borrador.productoTexto || '');
        $('#borradorIdProducto').val(borrador.idProducto !== null && borrador.idProducto !== undefined ? borrador.idProducto : '');
        $('#borradorIdDeposito').val(borrador.idDeposito !== null && borrador.idDeposito !== undefined ? borrador.idDeposito : '');
        $('#borradorCantidad').val(borrador.cantidad !== null && borrador.cantidad !== undefined ? borrador.cantidad : '');
        $('#borradorPrecioUnitario').val(borrador.precioUnitario !== null && borrador.precioUnitario !== undefined ? borrador.precioUnitario : '');
        $('#borradorTotal').val(borrador.total !== null && borrador.total !== undefined ? borrador.total : '');
        $('#borradorMoneda').val((borrador.moneda || 'ARS').toUpperCase() === 'USD' ? 'USD' : 'ARS');
        $('#borradorObservacion').val(borrador.observacion || '');

        $('#seccionBorrador').removeClass('d-none');
        $('#btnConfirmarBorrador').prop('disabled', !puedeConfirmar());
        ocultarAlerta();
    }

    function revisarDocumento(id) {
        $.ajax({
            url: '/DocumentoExtraido/Obtener',
            type: 'GET',
            data: { id: id },
            dataType: 'json',
            success: function (response) {
                var resultado = interpretarDocumento(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                abrirBorrador(resultado.documento);
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudo obtener el documento.'));
            }
        });
    }

    function leerBorradorFormulario() {
        var tipo = documentoActual && documentoActual.tipoDocumento
            ? documentoActual.tipoDocumento
            : ($('#camposRemito').hasClass('d-none') ? 'AnalisisSuelo' : 'Remito');
        return {
            tipoDocumento: tipo,
            fecha: $('#borradorFecha').val(),
            idLote: $('#borradorLoteId').val(),
            loteNombre: $('#borradorLoteNombre').val(),
            laboratorio: $('#borradorLaboratorio').val(),
            ph: $('#borradorPH').val(),
            materiaOrganica: $('#borradorMateriaOrganica').val(),
            nitrogeno: $('#borradorNitrogeno').val(),
            fosforo: $('#borradorFosforo').val(),
            potasio: $('#borradorPotasio').val(),
            conductividadElectrica: $('#borradorConductividadElectrica').val(),
            cic: $('#borradorCIC').val(),
            profundidadCm: $('#borradorProfundidadCm').val(),
            textura: $('#borradorTextura').val(),
            proveedor: $('#borradorProveedor').val(),
            numeroRemito: $('#borradorNumeroRemito').val(),
            numeroComprobante: $('#borradorNumeroComprobante').val(),
            productoTexto: $('#borradorProductoTexto').val(),
            idProducto: $('#borradorIdProducto').val(),
            idDeposito: $('#borradorIdDeposito').val(),
            cantidad: $('#borradorCantidad').val(),
            precioUnitario: $('#borradorPrecioUnitario').val(),
            total: $('#borradorTotal').val(),
            moneda: $('#borradorMoneda').val(),
            observacion: $('#borradorObservacion').val()
        };
    }

    function ejecutarConfirmacion(id, payload) {
        bloquearBotones(true);
        mostrarCarga('Confirmando documento...');
        $.ajax({
            url: '/DocumentoExtraido/Confirmar?id=' + encodeURIComponent(String(id)),
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(payload),
            success: function (response) {
                ocultarCarga();
                bloquearBotones(false);
                var resultado = interpretarConfirmacion(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                $('#seccionBorrador').addClass('d-none');
                documentoActual = null;
                if (typeof window.mostrarExito === 'function') window.mostrarExito(resultado.mensaje);
                cargarListado();
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearBotones(false);
                notificarError(obtenerMensajeError(xhr, 'No se pudo confirmar el documento.'));
            }
        });
    }

    function confirmarBorrador() {
        if (procesando) return;
        if (!documentoActual || !documentoActual.id) {
            notificarError('Seleccioná un documento antes de confirmar.');
            return;
        }
        if (!puedeConfirmar()) {
            notificarError('No tenés permisos para confirmar documentos.');
            return;
        }
        var construido = construirPayloadConfirmacion(leerBorradorFormulario());
        if (!construido.valido) {
            notificarError(construido.errores[0]);
            return;
        }
        var id = documentoActual.id;
        var payload = construido.payload;
        if (typeof window.mostrarConfirmacion !== 'function') {
            ejecutarConfirmacion(id, payload);
            return;
        }
        window.mostrarConfirmacion('Se creará el registro con los datos del borrador. ¿Confirmás?', 'Confirmar documento')
            .then(function (resultado) {
                if (resultado && resultado.isConfirmed) {
                    ejecutarConfirmacion(id, payload);
                }
            });
    }

    function ejecutarCancelar(id) {
        bloquearBotones(true);
        mostrarCarga('Cancelando documento...');
        $.ajax({
            url: '/DocumentoExtraido/Cancelar',
            type: 'POST',
            data: { id: id },
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                bloquearBotones(false);
                var resultado = interpretarDocumento(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                $('#seccionBorrador').addClass('d-none');
                documentoActual = null;
                if (typeof window.mostrarExito === 'function') window.mostrarExito('Documento cancelado correctamente.');
                cargarListado();
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearBotones(false);
                notificarError(obtenerMensajeError(xhr, 'No se pudo cancelar el documento.'));
            }
        });
    }

    function cancelarDocumento() {
        if (procesando) return;
        var id = documentoActual && documentoActual.id
            ? documentoActual.id
            : parsearEnteroPositivo($('#borradorDocumentoId').val());
        if (!id) {
            notificarError('Seleccioná un documento antes de cancelar.');
            return;
        }
        if (typeof window.mostrarConfirmacion !== 'function') {
            ejecutarCancelar(id);
            return;
        }
        window.mostrarConfirmacion('El documento se marcará como cancelado y no se creará ningún registro. ¿Continuás?', 'Cancelar documento')
            .then(function (resultado) {
                if (resultado && resultado.isConfirmed) {
                    ejecutarCancelar(id);
                }
            });
    }

    function reintentarDocumento(id) {
        if (procesando) return;
        bloquearBotones(true);
        mostrarCarga('Reintentando documento...');
        $.ajax({
            url: '/DocumentoExtraido/Reintentar',
            type: 'POST',
            data: { id: id },
            dataType: 'json',
            success: function (response) {
                ocultarCarga();
                bloquearBotones(false);
                var resultado = interpretarDocumento(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    cargarListado();
                    return;
                }
                if (typeof window.mostrarExito === 'function') window.mostrarExito('Documento reprocesado correctamente.');
                cargarListado();
                if (resultado.documento.estado === 'Procesado') abrirBorrador(resultado.documento);
            },
            error: function (xhr) {
                ocultarCarga();
                bloquearBotones(false);
                notificarError(obtenerMensajeError(xhr, 'No se pudo reintentar el documento.'));
            }
        });
    }

    function alClickAccion() {
        var accion = $(this).attr('data-accion');
        var id = parsearEnteroPositivo($(this).attr('data-id'));
        if (!id) return;
        if (accion === 'revisar') {
            revisarDocumento(id);
        } else if (accion === 'reintentar') {
            reintentarDocumento(id);
        } else if (accion === 'cancelar') {
            documentoActual = { id: id };
            cancelarDocumento();
        }
    }

    function inicializar() {
        $('#btnSubirDocumento').on('click', subirDocumento);
        $('#btnConfirmarBorrador').on('click', confirmarBorrador);
        $('#btnCancelarDocumento').on('click', cancelarDocumento);
        $(document).on('click', '.btn-documento-accion', alClickAccion);
        bloquearBotones(false);
        cargarListado();
    }

    $(document).ready(function () {
        inicializar();
    });

    window.DocumentoExtraidoCore = core;
    window.DocumentoExtraido = {
        inicializar: inicializar,
        subirDocumento: subirDocumento,
        cargarListado: cargarListado,
        revisarDocumento: revisarDocumento,
        abrirBorrador: abrirBorrador,
        confirmarBorrador: confirmarBorrador,
        cancelarDocumento: cancelarDocumento,
        reintentarDocumento: reintentarDocumento,
        core: core
    };
})(typeof window !== 'undefined' ? window : globalThis,
   typeof document !== 'undefined' ? document : undefined,
   typeof jQuery !== 'undefined' ? jQuery : null);
