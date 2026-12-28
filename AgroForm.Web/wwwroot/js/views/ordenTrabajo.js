/*
 * Vista "Órdenes de trabajo": alta/edición con productos, envío, cancelación
 * y enlaces públicos para contratistas/aplicadores.
 */
(function (window, document, $) {
    'use strict';

    // ===== Helpers puros (testeables en Node) =====
    var TIPOS_LABOR = [
        { valor: 1, nombre: 'Analisis de suelo' },
        { valor: 2, nombre: 'Siembra' },
        { valor: 3, nombre: 'Pulverizacion' },
        { valor: 4, nombre: 'Fertilizado' },
        { valor: 5, nombre: 'Riego' },
        { valor: 6, nombre: 'Monitoreo' },
        { valor: 7, nombre: 'Cosecha' },
        { valor: 8, nombre: 'Otras Labores' },
        { valor: 9, nombre: 'Acopio' }
    ];

    var ESTADOS = {
        1: { nombre: 'Borrador', clase: 'bg-secondary' },
        2: { nombre: 'Enviada', clase: 'bg-info text-dark' },
        3: { nombre: 'Confirmada', clase: 'bg-success' },
        4: { nombre: 'Cancelada', clase: 'bg-danger' },
        5: { nombre: 'Vencida', clase: 'bg-warning text-dark' }
    };

    var TIPOS_ADJUNTO = [
        { valor: 'croquis', nombre: 'Croquis' },
        { valor: 'remito', nombre: 'Remito' },
        { valor: 'foto', nombre: 'Foto' },
        { valor: 'otro', nombre: 'Otro' }
    ];

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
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
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return null;
        return numero;
    }

    function parsearEnteroOpcional(valor) {
        if (valor === null || valor === undefined) return { ok: true, valor: null };
        var texto = String(valor).trim();
        if (!texto) return { ok: true, valor: null };
        if (!/^\d+$/.test(texto)) return { ok: false, valor: null };
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return { ok: false, valor: null };
        return { ok: true, valor: numero };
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

    function formatearFecha(valor) {
        if (!valor) return '-';
        var texto = String(valor).slice(0, 10);
        var partes = texto.split('-');
        if (partes.length !== 3 || !/^\d{4}$/.test(partes[0]) || !/^\d{2}$/.test(partes[1]) || !/^\d{2}$/.test(partes[2])) {
            return texto;
        }
        return partes[2] + '/' + partes[1] + '/' + partes[0];
    }

    function nombreTipoLabor(valor) {
        var numero = parsearNumero(valor);
        for (var i = 0; i < TIPOS_LABOR.length; i++) {
            if (TIPOS_LABOR[i].valor === numero) return TIPOS_LABOR[i].nombre;
        }
        return 'Otras Labores';
    }

    function estadoInfo(valor) {
        var numero = parsearNumero(valor);
        return ESTADOS[numero] || { nombre: 'Desconocido', clase: 'bg-light text-dark border' };
    }

    function construirPayloadOrden(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var id = 0;
        var idTexto = limpiarTexto(entrada.id);
        if (idTexto) {
            if (!/^\d+$/.test(idTexto)) errores.push('El identificador de la orden es inválido.');
            else {
                id = parseInt(idTexto, 10);
                if (!Number.isSafeInteger(id)) errores.push('El identificador de la orden es inválido.');
            }
        }

        var idCampo = parsearEnteroPositivo(entrada.idCampo);
        if (idCampo === null) errores.push('Seleccioná un campo válido.');

        var lote = parsearEnteroOpcional(entrada.idLote);
        if (!lote.ok) errores.push('El lote seleccionado es inválido.');

        var tipoLabor = parsearNumero(entrada.tipoLabor);
        var tipoValido = TIPOS_LABOR.some(function (t) { return t.valor === tipoLabor; });
        if (tipoLabor === null || !tipoValido) errores.push('Seleccioná un tipo de labor válido.');

        var fechaPlanificada = limpiarTexto(entrada.fechaPlanificada);
        if (!fechaIsoValida(fechaPlanificada)) errores.push('Ingresá una fecha planificada válida.');

        var observaciones = limpiarTexto(entrada.observaciones);
        if (observaciones.length > 2000) errores.push('Las observaciones no pueden superar los 2000 caracteres.');

        var condiciones = limpiarTexto(entrada.condicionesTecnicas);
        if (condiciones.length > 1000) errores.push('Las condiciones técnicas no pueden superar los 1000 caracteres.');

        var detalles = [];
        var entradaDetalles = Array.isArray(entrada.detalles) ? entrada.detalles : [];
        entradaDetalles.forEach(function (detalle, indice) {
            var numeroLinea = indice + 1;
            if (!detalle || typeof detalle !== 'object') {
                errores.push('El producto de la línea ' + numeroLinea + ' es inválido.');
                return;
            }

            var producto = parsearEnteroOpcional(detalle.idProducto);
            if (!producto.ok) errores.push('El producto de la línea ' + numeroLinea + ' es inválido.');

            var productoTexto = limpiarTexto(detalle.productoTexto);
            if (productoTexto.length > 200) errores.push('El texto del producto de la línea ' + numeroLinea + ' no puede superar los 200 caracteres.');
            if (producto.valor === null && !productoTexto) {
                errores.push('Seleccioná un producto o escribí un texto en la línea ' + numeroLinea + '.');
            }

            var dosis = null;
            if (limpiarTexto(detalle.dosis) !== '') {
                dosis = parsearNumero(detalle.dosis);
                if (dosis === null || dosis <= 0) {
                    errores.push('La dosis de la línea ' + numeroLinea + ' debe ser mayor a cero.');
                    dosis = null;
                }
            }

            var unidad = limpiarTexto(detalle.unidad);
            if (unidad.length > 30) errores.push('La unidad de la línea ' + numeroLinea + ' no puede superar los 30 caracteres.');

            var deposito = parsearEnteroOpcional(detalle.idDeposito);
            if (!deposito.ok) errores.push('El depósito de la línea ' + numeroLinea + ' es inválido.');

            var observacion = limpiarTexto(detalle.observacion);
            if (observacion.length > 500) errores.push('La observación de la línea ' + numeroLinea + ' no puede superar los 500 caracteres.');

            detalles.push({
                idProducto: producto.valor,
                productoTexto: productoTexto || null,
                dosis: dosis,
                unidad: unidad || null,
                idDeposito: deposito.valor,
                observacion: observacion || null
            });
        });

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: id,
                idCampo: idCampo,
                idLote: lote.valor,
                tipoLabor: tipoLabor,
                fechaPlanificada: fechaPlanificada,
                observaciones: observaciones || null,
                condicionesTecnicas: condiciones || null,
                detalles: detalles
            }
        };
    }

    function construirPayloadEnlace(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var idOrdenTrabajo = parsearEnteroPositivo(entrada.idOrdenTrabajo);
        if (idOrdenTrabajo === null) errores.push('La orden seleccionada es inválida.');

        if (typeof entrada.permiteConfirmar !== 'boolean') {
            errores.push('Indicá si el enlace permite confirmar.');
        }

        var dias = null;
        var diasTexto = limpiarTexto(entrada.diasVigencia);
        if (diasTexto !== '') {
            if (!/^\d+$/.test(diasTexto)) errores.push('La vigencia debe ser un número entero entre 1 y 365.');
            else {
                dias = parseInt(diasTexto, 10);
                if (dias < 1 || dias > 365) errores.push('La vigencia debe estar entre 1 y 365 días.');
            }
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                idOrdenTrabajo: idOrdenTrabajo,
                permiteConfirmar: entrada.permiteConfirmar,
                diasVigencia: dias
            }
        };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON) {
            var mensaje = xhr.responseJSON.message || xhr.responseJSON.Message;
            if (typeof mensaje === 'string' && mensaje.trim()) return mensaje;
        }
        return porDefecto;
    }

    function nombreTipoAdjunto(valor) {
        var clave = limpiarTexto(valor).toLowerCase();
        for (var i = 0; i < TIPOS_ADJUNTO.length; i++) {
            if (TIPOS_ADJUNTO[i].valor === clave) return TIPOS_ADJUNTO[i].nombre;
        }
        return clave || 'Otro';
    }

    function formatearBytes(valor) {
        var numero = parsearNumero(valor);
        if (numero === null || numero < 0) return '-';
        if (numero >= 1024 * 1024) return (numero / (1024 * 1024)).toFixed(2).replace('.', ',') + ' MB';
        if (numero >= 1024) return (numero / 1024).toFixed(1).replace('.', ',') + ' KB';
        return Math.round(numero) + ' B';
    }

    function validarAdjunto(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var idOrden = parsearEnteroPositivo(entrada.idOrdenTrabajo);
        if (idOrden === null) errores.push('La orden seleccionada es inválida.');

        var tipo = limpiarTexto(entrada.tipo).toLowerCase();
        var tipoValido = TIPOS_ADJUNTO.some(function (t) { return t.valor === tipo; });
        if (!tipoValido) errores.push('Seleccioná un tipo de adjunto válido.');

        var nombre = limpiarTexto(entrada.nombreArchivo);
        if (!nombre) errores.push('Seleccioná un archivo para adjuntar.');

        var tamano = parsearNumero(entrada.tamanoBytes);
        if (nombre && (tamano === null || tamano <= 0)) errores.push('El archivo está vacío.');

        var maximo = parsearNumero(entrada.maxBytes);
        if (tamano !== null && maximo !== null && tamano > maximo) {
            errores.push('El archivo supera el tamaño máximo permitido.');
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                idOrdenTrabajo: idOrden,
                tipo: tipo,
                nombreArchivo: nombre,
                tamanoBytes: tamano
            }
        };
    }

    var core = {
        TIPOS_LABOR: TIPOS_LABOR,
        ESTADOS: ESTADOS,
        TIPOS_ADJUNTO: TIPOS_ADJUNTO,
        limpiarTexto: limpiarTexto,
        parsearNumero: parsearNumero,
        parsearEnteroPositivo: parsearEnteroPositivo,
        fechaIsoValida: fechaIsoValida,
        formatearFecha: formatearFecha,
        nombreTipoLabor: nombreTipoLabor,
        estadoInfo: estadoInfo,
        construirPayloadOrden: construirPayloadOrden,
        construirPayloadEnlace: construirPayloadEnlace,
        obtenerMensajeError: obtenerMensajeError,
        nombreTipoAdjunto: nombreTipoAdjunto,
        formatearBytes: formatearBytes,
        validarAdjunto: validarAdjunto
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tabla = null;
    var ordenes = [];
    var campos = [];
    var lotesPorCampo = {};
    var productos = [];
    var depositos = [];
    var ordenCompartirId = null;
    var linkGenerado = null;
    var operando = false;
    var adjuntosOrdenId = null;
    var adjuntosOperando = false;

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
        $('#ordenTrabajoAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-danger')
            .text(texto);
        mostrarError(texto);
    }

    function notificarExito(mensaje) {
        $('#ordenTrabajoAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-success')
            .text(mensaje);
        mostrarExito(mensaje);
    }

    function ocultarAlerta() {
        $('#ordenTrabajoAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function obtenerModal(idElemento) {
        var elemento = document.getElementById(idElemento);
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) return null;
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function mostrarModal(idElemento) {
        var modal = obtenerModal(idElemento);
        if (modal) modal.show();
    }

    function cerrarModal(idElemento) {
        var modal = obtenerModal(idElemento);
        if (modal) modal.hide();
    }

    function renderTexto(data, type) {
        if (type !== 'display') return data;
        return data === null || data === undefined || data === '' ? '-' : escapeHtml(data);
    }

    function buscarOrden(id) {
        var clave = String(id);
        for (var i = 0; i < ordenes.length; i++) {
            if (String(ordenes[i].id) === clave) return ordenes[i];
        }
        return null;
    }

    function inicializarTabla() {
        tabla = $('#tblOrdenesTrabajo').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            columns: [
                {
                    data: 'fechaPlanificada',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        return escapeHtml(formatearFecha(data));
                    }
                },
                {
                    data: 'tipoLabor',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        return escapeHtml(row.tipoLaborNombre || nombreTipoLabor(data));
                    }
                },
                {
                    data: 'campoNombre',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        var campo = data || '-';
                        var lote = row.loteNombre ? ' / ' + row.loteNombre : '';
                        return escapeHtml(campo + lote);
                    }
                },
                {
                    data: 'estado',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        var info = estadoInfo(data);
                        var nombre = row.estadoNombre || info.nombre;
                        return '<span class="badge ' + escapeHtml(info.clase) + '">' + escapeHtml(nombre) + '</span>';
                    }
                },
                {
                    data: 'fechaConfirmacion',
                    render: function (data, type, row) {
                        if (type !== 'display') return data || '';
                        if (!data) return '<span class="text-muted">-</span>';
                        var texto = formatearFecha(data);
                        if (row.idLaborGenerada) texto += ' · Labor #' + row.idLaborGenerada;
                        return escapeHtml(texto);
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        var id = escapeHtml(data);
                        var idNumero = parsearEnteroPositivo(row.id);
                        var estado = parseInt(row.estado, 10);
                        var botones = '<div class="btn-group btn-group-sm flex-wrap">';
                        if (idNumero !== null) {
                            botones += '<a class="btn btn-outline-secondary btn-pdf-orden" title="PDF" target="_blank" rel="noopener" href="/OrdenTrabajo/Pdf/' + idNumero + '"><i class="ph ph-file-pdf"></i></a>';
                            botones += '<button type="button" class="btn btn-outline-secondary btn-adjuntos-orden" title="Adjuntos" data-id="' + idNumero + '"><i class="ph ph-paperclip"></i></button>';
                        }
                        if (estado === 1 || estado === 2) {
                            botones += '<button type="button" class="btn btn-outline-primary btn-editar-orden" title="Editar" data-id="' + id + '"><i class="ph ph-pencil"></i></button>';
                        }
                        if (estado === 1) {
                            botones += '<button type="button" class="btn btn-outline-info btn-enviar-orden" title="Enviar" data-id="' + id + '"><i class="ph ph-paper-plane-tilt"></i></button>';
                        }
                        botones += '<button type="button" class="btn btn-outline-success btn-compartir-orden" title="Compartir enlace" data-id="' + id + '"><i class="ph ph-share-network"></i></button>';
                        if (estado === 1 || estado === 2) {
                            botones += '<button type="button" class="btn btn-outline-danger btn-cancelar-orden" title="Cancelar" data-id="' + id + '"><i class="ph ph-x-circle"></i></button>';
                        }
                        botones += '</div>';
                        return botones;
                    }
                }
            ],
            order: [[0, 'desc']],
            pageLength: 25,
            responsive: true
        });
    }

    function refrescarTabla() {
        if (!tabla) return;
        tabla.clear();
        tabla.rows.add(ordenes);
        tabla.draw();
    }

    function cargarCampos() {
        return $.ajax({
            url: '/Campo/GetByCampania',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                campos = [];
                lotesPorCampo = {};
                var lista = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                lista.forEach(function (campo) {
                    if (!campo || !campo.id) return;
                    campos.push({ id: campo.id, nombre: campo.nombre || ('Campo ' + campo.id) });
                    var lotes = Array.isArray(campo.lotes) ? campo.lotes : [];
                    lotesPorCampo[String(campo.id)] = lotes.map(function (lote) {
                        return { id: lote.id, nombre: lote.nombre || ('Lote ' + lote.id) };
                    });
                });
                poblarSelectCampo('', '');
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron cargar los campos.'));
            }
        });
    }

    function cargarProductos() {
        return $.ajax({
            url: '/Producto/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                productos = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                $('#detallesOrdenBody .detalle-producto').each(function () {
                    var $select = $(this);
                    poblarSelectProducto($select, $select.val());
                });
            },
            error: function () {
                productos = [];
            }
        });
    }

    function cargarDepositos() {
        return $.ajax({
            url: '/Deposito/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                depositos = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                $('#detallesOrdenBody .detalle-deposito').each(function () {
                    var $select = $(this);
                    poblarSelectDeposito($select, $select.val());
                });
            },
            error: function () {
                depositos = [];
            }
        });
    }

    function poblarSelectCampo(valorSeleccionado, nombreSeleccionado) {
        var $select = $('#ordenCampo');
        if (!$select.length) return;
        var actual = valorSeleccionado === null || valorSeleccionado === undefined ? '' : String(valorSeleccionado);
        $select.empty();
        $select.append($('<option>').val('').text('Seleccione un campo...'));
        var encontrado = false;
        campos.forEach(function (campo) {
            if (String(campo.id) === actual) encontrado = true;
            $select.append($('<option>').val(String(campo.id)).text(String(campo.nombre)));
        });
        if (actual && !encontrado) {
            $select.append($('<option>').val(actual).text(nombreSeleccionado || ('Campo #' + actual)));
        }
        $select.val(actual);
        poblarSelectLote(actual, '', '');
    }

    function poblarSelectLote(idCampo, valorSeleccionado, nombreSeleccionado) {
        var $select = $('#ordenLote');
        if (!$select.length) return;
        var actual = valorSeleccionado === null || valorSeleccionado === undefined ? '' : String(valorSeleccionado);
        var lotes = lotesPorCampo[String(idCampo)] || [];
        $select.empty();
        $select.append($('<option>').val('').text('Sin lote'));
        var encontrado = false;
        lotes.forEach(function (lote) {
            if (String(lote.id) === actual) encontrado = true;
            $select.append($('<option>').val(String(lote.id)).text(String(lote.nombre)));
        });
        if (actual && !encontrado) {
            $select.append($('<option>').val(actual).text(nombreSeleccionado || ('Lote #' + actual)));
        }
        $select.val(actual);
    }

    function poblarSelectProducto($select, valorSeleccionado) {
        if (!$select || !$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Sin producto de catálogo'));
        var encontrado = false;
        productos.forEach(function (producto) {
            if (String(producto.id) === String(actual)) encontrado = true;
            $select.append($('<option>').val(String(producto.id)).text(String(producto.nombre || '')));
        });
        if (actual && !encontrado) {
            $select.append($('<option>').val(String(actual)).text('Producto #' + actual));
        }
        if (actual) $select.val(String(actual));
    }

    function poblarSelectDeposito($select, valorSeleccionado) {
        if (!$select || !$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Depósito predeterminado'));
        depositos.forEach(function (deposito) {
            $select.append($('<option>').val(String(deposito.id)).text(String(deposito.nombre || '')));
        });
        if (actual) $select.val(String(actual));
    }

    function agregarDetalle(detalle) {
        var $tbody = $('#detallesOrdenBody');
        if (!$tbody.length) return;

        var $tr = $('<tr>');

        var $selectProducto = $('<select class="form-select form-select-sm detalle-producto">');
        poblarSelectProducto($selectProducto, detalle && detalle.idProducto ? detalle.idProducto : '');
        $tr.append($('<td>').append($selectProducto));

        var $texto = $('<input type="text" class="form-control form-control-sm detalle-producto-texto" maxlength="200" placeholder="Producto o insumo" />');
        if (detalle && detalle.productoTexto) $texto.val(detalle.productoTexto);
        $tr.append($('<td>').append($texto));

        var $dosis = $('<input type="number" class="form-control form-control-sm detalle-dosis text-end" min="0.0001" step="0.0001" />');
        if (detalle && detalle.dosis !== null && detalle.dosis !== undefined) $dosis.val(String(detalle.dosis));
        $tr.append($('<td>').append($dosis));

        var $unidad = $('<input type="text" class="form-control form-control-sm detalle-unidad" maxlength="30" placeholder="kg, l, ml..." />');
        if (detalle && detalle.unidad) $unidad.val(detalle.unidad);
        $tr.append($('<td>').append($unidad));

        var $selectDeposito = $('<select class="form-select form-select-sm detalle-deposito">');
        poblarSelectDeposito($selectDeposito, detalle && detalle.idDeposito ? detalle.idDeposito : '');
        $tr.append($('<td>').append($selectDeposito));

        var $observacion = $('<input type="text" class="form-control form-control-sm detalle-observacion" maxlength="500" />');
        if (detalle && detalle.observacion) $observacion.val(detalle.observacion);
        $tr.append($('<td>').append($observacion));

        var $btnQuitar = $('<button type="button" class="btn btn-outline-danger btn-sm btn-quitar-detalle" title="Quitar producto">')
            .append($('<i class="ph ph-trash">'));
        $tr.append($('<td class="text-center">').append($btnQuitar));

        $tbody.append($tr);
    }

    function leerDetalles() {
        var detalles = [];
        $('#detallesOrdenBody tr').each(function () {
            var $tr = $(this);
            detalles.push({
                idProducto: $tr.find('.detalle-producto').val(),
                productoTexto: $tr.find('.detalle-producto-texto').val(),
                dosis: $tr.find('.detalle-dosis').val(),
                unidad: $tr.find('.detalle-unidad').val(),
                idDeposito: $tr.find('.detalle-deposito').val(),
                observacion: $tr.find('.detalle-observacion').val()
            });
        });
        return detalles;
    }

    function cargarOrdenes() {
        $.ajax({
            url: '/OrdenTrabajo/Listar',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    ordenes = Array.isArray(response.listObject) ? response.listObject : [];
                    refrescarTabla();
                } else {
                    notificarError((response && response.message) || 'No se pudieron cargar las órdenes de trabajo.');
                }
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron cargar las órdenes de trabajo.'));
            }
        });
    }

    function abrirAlta() {
        var form = document.getElementById('formOrden');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#ordenId').val('');
        $('#modalOrdenLabel').text('Nueva orden de trabajo');
        $('#btnGuardarOrden').text('Guardar orden');
        $('#ordenTipoLabor').val('3');
        poblarSelectCampo('', '');
        $('#ordenFechaPlanificada').val('');
        $('#ordenObservaciones').val('');
        $('#ordenCondicionesTecnicas').val('');
        $('#detallesOrdenBody').empty();
        agregarDetalle(null);
        mostrarModal('modalOrden');
    }

    function abrirEdicion(id) {
        var orden = buscarOrden(id);
        if (!orden) {
            notificarError('No se encontró la orden seleccionada.');
            return;
        }
        var form = document.getElementById('formOrden');
        if (form) form.classList.remove('was-validated');
        $('#ordenId').val(String(orden.id));
        $('#modalOrdenLabel').text('Editar orden de trabajo');
        $('#btnGuardarOrden').text('Guardar cambios');
        poblarSelectCampo(orden.idCampo, orden.campoNombre);
        poblarSelectLote(orden.idCampo, orden.idLote || '', orden.loteNombre);
        $('#ordenTipoLabor').val(String(orden.tipoLabor));
        $('#ordenFechaPlanificada').val(String(orden.fechaPlanificada || '').slice(0, 10));
        $('#ordenObservaciones').val(orden.observaciones || '');
        $('#ordenCondicionesTecnicas').val(orden.condicionesTecnicas || '');
        $('#detallesOrdenBody').empty();
        var detalles = Array.isArray(orden.detalles) ? orden.detalles : [];
        if (detalles.length === 0) {
            agregarDetalle(null);
        } else {
            detalles.forEach(function (detalle) { agregarDetalle(detalle); });
        }
        mostrarModal('modalOrden');
    }

    function guardarOrden() {
        var form = document.getElementById('formOrden');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            notificarError('Revisá los campos obligatorios de la orden.');
            return;
        }

        var armado = core.construirPayloadOrden({
            id: $('#ordenId').val(),
            idCampo: $('#ordenCampo').val(),
            idLote: $('#ordenLote').val(),
            tipoLabor: $('#ordenTipoLabor').val(),
            fechaPlanificada: $('#ordenFechaPlanificada').val(),
            observaciones: $('#ordenObservaciones').val(),
            condicionesTecnicas: $('#ordenCondicionesTecnicas').val(),
            detalles: leerDetalles()
        });

        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        var esEdicion = !!armado.payload.id;
        var $btn = $('#btnGuardarOrden');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Guardando orden de trabajo...');

        $.ajax({
            url: esEdicion ? '/OrdenTrabajo/Editar' : '/OrdenTrabajo/Crear',
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    ocultarAlerta();
                    notificarExito(response.message || 'Orden de trabajo guardada correctamente.');
                    cerrarModal('modalOrden');
                    cargarOrdenes();
                } else {
                    notificarError((response && response.message) || 'No se pudo guardar la orden de trabajo.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                notificarError(obtenerMensajeError(xhr, 'No se pudo guardar la orden de trabajo.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function ejecutarAccionOrden(id, url, mensajeExito, mensajeError) {
        if (operando) return;
        operando = true;
        mostrarLoading('Procesando...');
        $.ajax({
            url: url,
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify({ id: Number(id) }),
            success: function (response) {
                operando = false;
                cerrarAlertas();
                if (response && response.success) {
                    notificarExito(response.message || mensajeExito);
                    cargarOrdenes();
                } else {
                    notificarError((response && response.message) || mensajeError);
                }
            },
            error: function (xhr) {
                operando = false;
                cerrarAlertas();
                notificarError(obtenerMensajeError(xhr, mensajeError));
            }
        });
    }

    function enviarOrden(id) {
        mostrarConfirmacion('¿Enviar la orden de trabajo? Quedará disponible para compartir y confirmar.', 'Enviar orden')
            .then(function (result) {
                if (!result || !result.isConfirmed) return;
                ejecutarAccionOrden(id, '/OrdenTrabajo/Enviar', 'Orden enviada correctamente.', 'No se pudo enviar la orden.');
            });
    }

    function cancelarOrden(id) {
        mostrarConfirmacion('¿Cancelar la orden de trabajo? No se podrá confirmar ni generar la labor.', 'Cancelar orden')
            .then(function (result) {
                if (!result || !result.isConfirmed) return;
                ejecutarAccionOrden(id, '/OrdenTrabajo/Cancelar', 'Orden cancelada correctamente.', 'No se pudo cancelar la orden.');
            });
    }

    function abrirCompartir(id) {
        ordenCompartirId = id;
        linkGenerado = null;
        $('#compartirIdOrden').val(String(id));
        $('#compartirDiasVigencia').val('15');
        $('#compartirPermiteConfirmar').prop('checked', true);
        $('#ordenEnlaceResultado').addClass('d-none');
        $('#ordenLinkGenerado').val('');
        $('#ordenVigenciaTexto').text('');
        $('#enlacesOrdenBody').empty();
        mostrarModal('modalCompartirOrden');
        cargarEnlaces(id);
    }

    function cargarEnlaces(idOrden) {
        $.ajax({
            url: '/OrdenTrabajo/ListarEnlaces',
            type: 'GET',
            dataType: 'json',
            data: { idOrden: idOrden },
            success: function (response) {
                var $tbody = $('#enlacesOrdenBody').empty();
                if (!response || response.success !== true) {
                    notificarError((response && response.message) || 'No se pudieron cargar los enlaces.');
                    return;
                }
                var enlaces = Array.isArray(response.listObject) ? response.listObject : [];
                if (enlaces.length === 0) {
                    $tbody.append($('<tr>').append($('<td colspan="5" class="text-center text-muted">').text('Sin enlaces generados.')));
                    return;
                }
                enlaces.forEach(function (enlace) {
                    var $tr = $('<tr>');
                    $tr.append($('<td>').text(formatearFecha(enlace.fechaCreacion)));
                    $tr.append($('<td>').text(formatearFecha(enlace.fechaExpiracion)));
                    $tr.append($('<td>').text(enlace.permiteConfirmar ? 'Sí' : 'Solo ver'));
                    $tr.append($('<td>').append(
                        $('<span class="badge bg-secondary">').text(enlace.estado || 'Desconocido')));
                    var $acciones = $('<td class="text-end">');
                    if (!enlace.revocado) {
                        $acciones.append($('<button type="button" class="btn btn-sm btn-outline-danger btn-revocar-enlace-orden">')
                            .attr('data-id', String(enlace.id))
                            .text('Revocar'));
                    } else {
                        $acciones.append($('<span class="text-muted small">').text('—'));
                    }
                    $tr.append($acciones);
                    $tbody.append($tr);
                });
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron cargar los enlaces.'));
            }
        });
    }

    function generarEnlace() {
        if (operando) return;
        var armado = core.construirPayloadEnlace({
            idOrdenTrabajo: $('#compartirIdOrden').val(),
            permiteConfirmar: $('#compartirPermiteConfirmar').is(':checked'),
            diasVigencia: $('#compartirDiasVigencia').val()
        });
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        operando = true;
        mostrarLoading('Generando enlace...');
        $.ajax({
            url: '/OrdenTrabajo/CrearEnlace',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                operando = false;
                cerrarAlertas();
                if (response && response.success && response.object) {
                    linkGenerado = response.object;
                    $('#ordenLinkGenerado').val(linkGenerado.url || '');
                    var texto = 'Vigencia: ' + (linkGenerado.diasVigencia || '') + ' días.';
                    texto += ' Vence: ' + formatearFecha(linkGenerado.fechaExpiracion) + '.';
                    $('#ordenVigenciaTexto').text(texto);
                    $('#ordenEnlaceResultado').removeClass('d-none');
                    notificarExito(response.message || 'Enlace generado correctamente.');
                    cargarEnlaces(ordenCompartirId);
                    cargarOrdenes();
                } else {
                    notificarError((response && response.message) || 'No se pudo generar el enlace.');
                }
            },
            error: function (xhr) {
                operando = false;
                cerrarAlertas();
                notificarError(obtenerMensajeError(xhr, 'No se pudo generar el enlace.'));
            }
        });
    }

    function copiarLink() {
        var url = linkGenerado && linkGenerado.url ? linkGenerado.url : String($('#ordenLinkGenerado').val() || '');
        if (!url) {
            notificarError('No hay un enlace para copiar.');
            return;
        }
        if (window.navigator && window.navigator.clipboard && typeof window.navigator.clipboard.writeText === 'function') {
            window.navigator.clipboard.writeText(url).then(function () {
                notificarExito('Enlace copiado.');
            }, function () {
                notificarError('No se pudo copiar el enlace. Copialo manualmente.');
            });
        } else {
            notificarError('No se pudo copiar el enlace. Copialo manualmente.');
        }
    }

    function compartirWhatsApp() {
        var url = linkGenerado && linkGenerado.url ? linkGenerado.url : String($('#ordenLinkGenerado').val() || '');
        if (!url) {
            notificarError('Generá o copiá un enlace primero.');
            return;
        }
        var texto = 'Orden de trabajo: ' + url;
        window.open('https://wa.me/?text=' + encodeURIComponent(texto), '_blank', 'noopener,noreferrer');
    }

    function compartirEmail() {
        var url = linkGenerado && linkGenerado.url ? linkGenerado.url : String($('#ordenLinkGenerado').val() || '');
        if (!url) {
            notificarError('Generá o copiá un enlace primero.');
            return;
        }
        var asunto = encodeURIComponent('Orden de trabajo');
        var cuerpo = encodeURIComponent('Orden de trabajo: ' + url);
        window.location.href = 'mailto:?subject=' + asunto + '&body=' + cuerpo;
    }

    function revocarEnlace(id) {
        if (operando) return;
        mostrarConfirmacion('¿Revocar este enlace? Dejará de funcionar inmediatamente.', 'Revocar enlace')
            .then(function (result) {
                if (!result || !result.isConfirmed) return;
                operando = true;
                mostrarLoading('Revocando enlace...');
                $.ajax({
                    url: '/OrdenTrabajo/RevocarEnlace',
                    type: 'POST',
                    contentType: 'application/json',
                    dataType: 'json',
                    data: JSON.stringify({ id: Number(id) }),
                    success: function (response) {
                        operando = false;
                        cerrarAlertas();
                        if (response && response.success) {
                            notificarExito(response.message || 'Enlace revocado correctamente.');
                            cargarEnlaces(ordenCompartirId);
                        } else {
                            notificarError((response && response.message) || 'No se pudo revocar el enlace.');
                        }
                    },
                    error: function (xhr) {
                        operando = false;
                        cerrarAlertas();
                        notificarError(obtenerMensajeError(xhr, 'No se pudo revocar el enlace.'));
                    }
                });
            });
    }

    function notificarErrorAdjuntos(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
        var $alerta = $('#adjuntosOrdenAlerta');
        if ($alerta.length) {
            $alerta.removeClass('d-none alert-success alert-danger alert-warning alert-info')
                .addClass('alert-danger')
                .text(texto);
        }
        mostrarError(texto);
    }

    function notificarExitoAdjuntos(mensaje) {
        var texto = mensaje || 'Operación completada.';
        var $alerta = $('#adjuntosOrdenAlerta');
        if ($alerta.length) {
            $alerta.removeClass('d-none alert-success alert-danger alert-warning alert-info')
                .addClass('alert-success')
                .text(texto);
        }
        mostrarExito(texto);
    }

    function ocultarAlertaAdjuntos() {
        $('#adjuntosOrdenAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function abrirAdjuntos(id) {
        adjuntosOrdenId = id;
        adjuntosOperando = false;
        $('#adjuntosIdOrden').val(String(id));
        ocultarAlertaAdjuntos();
        var form = document.getElementById('formAdjuntoOrden');
        if (form) form.reset();
        $('#btnSubirAdjuntoOrden').prop('disabled', false);
        $('#adjuntosOrdenBody').empty();
        mostrarModal('modalAdjuntosOrden');
        cargarAdjuntos(id);
    }

    function cargarAdjuntos(idOrden) {
        var $tbody = $('#adjuntosOrdenBody').empty();
        $.ajax({
            url: '/OrdenTrabajo/ListarAdjuntos/' + encodeURIComponent(String(idOrden)),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                $tbody.empty();
                if (!response || response.success !== true) {
                    notificarErrorAdjuntos((response && response.message) || 'No se pudieron cargar los adjuntos.');
                    return;
                }
                var lista = Array.isArray(response.listObject) ? response.listObject : [];
                if (lista.length === 0) {
                    $tbody.append($('<tr>').append($('<td colspan="4" class="text-center text-muted">').text('Sin adjuntos cargados.')));
                    return;
                }
                lista.forEach(function (adjunto) {
                    var id = parsearEnteroPositivo(adjunto && adjunto.id);
                    if (id === null) return;
                    var $tr = $('<tr>');
                    $tr.append($('<td>').text((adjunto && adjunto.nombreArchivo) || '-'));
                    $tr.append($('<td>').text(nombreTipoAdjunto(adjunto && adjunto.tipo)));
                    $tr.append($('<td class="text-end">').text(formatearBytes(adjunto && adjunto.tamanoBytes)));
                    var $acciones = $('<td class="text-end text-nowrap">');
                    $acciones.append($('<a class="btn btn-sm btn-outline-secondary me-1">')
                        .attr('href', '/OrdenTrabajo/DescargarAdjunto/' + id)
                        .text('Descargar'));
                    $acciones.append($('<button type="button" class="btn btn-sm btn-outline-danger btn-eliminar-adjunto-orden">')
                        .attr('data-id', String(id))
                        .text('Eliminar'));
                    $tr.append($acciones);
                    $tbody.append($tr);
                });
            },
            error: function (xhr) {
                $tbody.empty();
                $tbody.append($('<tr>').append($('<td colspan="4" class="text-center text-muted">').text('No se pudieron cargar los adjuntos.')));
                notificarErrorAdjuntos(obtenerMensajeError(xhr, 'No se pudieron cargar los adjuntos.'));
            }
        });
    }

    function subirAdjunto() {
        if (adjuntosOperando) return;
        var input = document.getElementById('adjuntoArchivo');
        var archivo = input && input.files && input.files.length > 0 ? input.files[0] : null;
        var armado = core.validarAdjunto({
            idOrdenTrabajo: adjuntosOrdenId,
            tipo: $('#adjuntoTipo').val(),
            nombreArchivo: archivo ? archivo.name : '',
            tamanoBytes: archivo ? archivo.size : 0,
            maxBytes: 2 * 1024 * 1024
        });
        if (!armado.valido) {
            notificarErrorAdjuntos(armado.errores.join(' '));
            return;
        }

        var formData = new FormData();
        formData.append('archivo', archivo);
        formData.append('idOrdenTrabajo', String(armado.payload.idOrdenTrabajo));
        formData.append('tipo', armado.payload.tipo);

        adjuntosOperando = true;
        var $btn = $('#btnSubirAdjuntoOrden');
        $btn.prop('disabled', true);
        mostrarLoading('Subiendo adjunto...');
        $.ajax({
            url: '/OrdenTrabajo/SubirAdjunto',
            type: 'POST',
            data: formData,
            processData: false,
            contentType: false,
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    ocultarAlertaAdjuntos();
                    notificarExitoAdjuntos(response.message || 'Adjunto subido correctamente.');
                    var form = document.getElementById('formAdjuntoOrden');
                    if (form) form.reset();
                    cargarAdjuntos(adjuntosOrdenId);
                } else {
                    notificarErrorAdjuntos((response && response.message) || 'No se pudo subir el adjunto.');
                }
            },
            error: function (xhr) {
                notificarErrorAdjuntos(obtenerMensajeError(xhr, 'No se pudo subir el adjunto.'));
            },
            complete: function () {
                adjuntosOperando = false;
                $btn.prop('disabled', false);
            }
        });
    }

    function eliminarAdjunto(id) {
        if (adjuntosOperando) return;
        mostrarConfirmacion('¿Eliminar este adjunto? No se podrá recuperar.', 'Eliminar adjunto')
            .then(function (result) {
                if (!result || !result.isConfirmed) return;
                adjuntosOperando = true;
                mostrarLoading('Eliminando adjunto...');
                $.ajax({
                    url: '/OrdenTrabajo/EliminarAdjunto/' + encodeURIComponent(String(id)),
                    type: 'DELETE',
                    dataType: 'json',
                    success: function (response) {
                        if (response && response.success) {
                            notificarExitoAdjuntos(response.message || 'Adjunto eliminado correctamente.');
                            cargarAdjuntos(adjuntosOrdenId);
                        } else {
                            notificarErrorAdjuntos((response && response.message) || 'No se pudo eliminar el adjunto.');
                        }
                    },
                    error: function (xhr) {
                        notificarErrorAdjuntos(obtenerMensajeError(xhr, 'No se pudo eliminar el adjunto.'));
                    },
                    complete: function () {
                        adjuntosOperando = false;
                    }
                });
            });
    }

    $(document).ready(function () {
        inicializarTabla();
        cargarCampos();
        cargarProductos();
        cargarDepositos();
        cargarOrdenes();

        $('#btnNuevaOrden').on('click', abrirAlta);
        $('#formOrden').on('submit', function (evento) {
            evento.preventDefault();
            guardarOrden();
        });
        $('#ordenCampo').on('change', function () {
            poblarSelectLote($(this).val(), '', '');
        });
        $('#btnAgregarDetalleOrden').on('click', function () {
            agregarDetalle(null);
        });
        $('#detallesOrdenBody').on('click', '.btn-quitar-detalle', function () {
            $(this).closest('tr').remove();
        });
        $('#tblOrdenesTrabajo tbody').on('click', '.btn-editar-orden', function () {
            abrirEdicion($(this).attr('data-id'));
        });
        $('#tblOrdenesTrabajo tbody').on('click', '.btn-enviar-orden', function () {
            enviarOrden($(this).attr('data-id'));
        });
        $('#tblOrdenesTrabajo tbody').on('click', '.btn-cancelar-orden', function () {
            cancelarOrden($(this).attr('data-id'));
        });
        $('#tblOrdenesTrabajo tbody').on('click', '.btn-compartir-orden', function () {
            abrirCompartir($(this).attr('data-id'));
        });
        $('#btnGenerarEnlaceOrden').on('click', generarEnlace);
        $('#btnCopiarLinkOrden').on('click', copiarLink);
        $('#btnCompartirWhatsAppOrden').on('click', compartirWhatsApp);
        $('#btnCompartirEmailOrden').on('click', compartirEmail);
        $('#enlacesOrdenBody').on('click', '.btn-revocar-enlace-orden', function () {
            revocarEnlace($(this).attr('data-id'));
        });
        $('#tblOrdenesTrabajo tbody').on('click', '.btn-adjuntos-orden', function () {
            abrirAdjuntos($(this).attr('data-id'));
        });
        $('#formAdjuntoOrden').on('submit', function (evento) {
            evento.preventDefault();
            subirAdjunto();
        });
        $('#adjuntosOrdenBody').on('click', '.btn-eliminar-adjunto-orden', function () {
            eliminarAdjunto($(this).attr('data-id'));
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
