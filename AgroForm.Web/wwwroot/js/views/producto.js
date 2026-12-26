/*
 * Vista "Productos": catálogo de productos/insumos con tipo, unidad, stock
 * mínimo y stock actual por depósito (sumado desde /MovimientoStock/GetStock).
 */
(function (window, document, $) {
    'use strict';

    // ===== Helpers puros (testeables en Node) =====
    var TIPOS_PRODUCTO = [
        { valor: 1, nombre: 'Agroquímico' },
        { valor: 2, nombre: 'Fertilizante' },
        { valor: 3, nombre: 'Semilla' },
        { valor: 4, nombre: 'Combustible' },
        { valor: 99, nombre: 'Otro' }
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

    function formatearMonto(valor) {
        var numero = parsearNumero(valor);
        if (numero === null) return '-';
        var redondeado = Math.round(Math.abs(numero) * 100) / 100;
        var partes = redondeado.toFixed(2).split('.');
        var entero = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        var signo = numero < 0 && redondeado !== 0 ? '-' : '';
        return signo + entero + ',' + partes[1];
    }

    function parsearIdOpcional(valor) {
        if (valor === null || valor === undefined) return { ok: true, valor: null };
        var texto = String(valor).trim();
        if (!texto) return { ok: true, valor: null };
        if (!/^\d+$/.test(texto)) return { ok: false, valor: null };
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return { ok: false, valor: null };
        return { ok: true, valor: numero };
    }

    function parsearEnteroNoNegativoOpcional(valor) {
        if (valor === null || valor === undefined) return { ok: true, valor: null };
        var texto = String(valor).trim();
        if (!texto) return { ok: true, valor: null };
        if (!/^\d+$/.test(texto)) return { ok: false, valor: null };
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero < 0) return { ok: false, valor: null };
        return { ok: true, valor: numero };
    }

    function calcularStockPorProducto(filas) {
        var mapa = {};
        if (!Array.isArray(filas)) return mapa;
        filas.forEach(function (fila) {
            if (!fila || fila.idProducto === null || fila.idProducto === undefined) return;
            var clave = String(fila.idProducto);
            var cantidad = parsearNumero(fila.cantidad);
            if (cantidad === null) return;
            mapa[clave] = (mapa[clave] || 0) + cantidad;
        });
        return mapa;
    }

    function clasificarStock(cantidad, stockMinimo) {
        var actual = parsearNumero(cantidad);
        if (actual === null) actual = 0;
        if (actual < 0) return 'negativo';
        var minimo = stockMinimo === null || stockMinimo === undefined || stockMinimo === ''
            ? null
            : parsearNumero(stockMinimo);
        if (minimo !== null && actual <= minimo) return 'bajo';
        return 'normal';
    }

    function construirPayloadProducto(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var idTexto = limpiarTexto(entrada.id);
        var id = 0;
        if (idTexto) {
            if (!/^\d+$/.test(idTexto)) {
                errores.push('El identificador del producto es inválido.');
            } else {
                id = parseInt(idTexto, 10);
                if (!Number.isSafeInteger(id)) errores.push('El identificador del producto es inválido.');
            }
        }

        var nombre = limpiarTexto(entrada.nombre);
        if (!nombre) errores.push('El nombre del producto es obligatorio.');
        else if (nombre.length > 150) errores.push('El nombre del producto no puede superar los 150 caracteres.');

        var tipo = parsearNumero(entrada.tipo);
        var tipoValido = TIPOS_PRODUCTO.some(function (t) { return t.valor === tipo; });
        if (tipo === null || !tipoValido) errores.push('Seleccioná un tipo de producto válido.');

        var unidad = parsearIdOpcional(entrada.idUnidadMedida);
        if (!unidad.ok) errores.push('La unidad de medida seleccionada es inválida.');

        var catalogo = parsearIdOpcional(entrada.idCatalogo);
        if (!catalogo.ok) errores.push('El catálogo seleccionado es inválido.');

        var stockMinimo = null;
        if (limpiarTexto(entrada.stockMinimo) !== '') {
            stockMinimo = parsearNumero(entrada.stockMinimo);
            if (stockMinimo === null || stockMinimo < 0) {
                errores.push('El stock mínimo debe ser un número mayor o igual a cero.');
                stockMinimo = null;
            }
        }

        var costoReferencia = null;
        if (limpiarTexto(entrada.costoReferencia) !== '') {
            costoReferencia = parsearNumero(entrada.costoReferencia);
            if (costoReferencia === null || costoReferencia < 0) {
                errores.push('El costo de referencia debe ser un número mayor o igual a cero.');
                costoReferencia = null;
            }
        }

        var observacion = limpiarTexto(entrada.observacion);
        if (observacion.length > 500) errores.push('La observación no puede superar los 500 caracteres.');

        var registroSENASA = limpiarTexto(entrada.registroSENASA);
        if (registroSENASA.length > 50) errores.push('El registro SENASA no puede superar los 50 caracteres.');

        var principioActivo = limpiarTexto(entrada.principioActivo);
        if (principioActivo.length > 200) errores.push('El principio activo no puede superar los 200 caracteres.');

        var carenciaDias = parsearEnteroNoNegativoOpcional(entrada.carenciaDias);
        if (!carenciaDias.ok) errores.push('La carencia debe ser un número entero mayor o igual a cero.');

        var periodoReingresoHoras = parsearEnteroNoNegativoOpcional(entrada.periodoReingresoHoras);
        if (!periodoReingresoHoras.ok) errores.push('El período de reingreso debe ser un número entero mayor o igual a cero.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: id,
                nombre: nombre,
                tipo: tipo,
                idUnidadMedida: unidad.valor,
                idCatalogo: catalogo.valor,
                stockMinimo: stockMinimo,
                costoReferencia: costoReferencia,
                observacion: observacion || null,
                registroSENASA: registroSENASA || null,
                principioActivo: principioActivo || null,
                carenciaDias: carenciaDias.valor,
                periodoReingresoHoras: periodoReingresoHoras.valor,
                activo: entrada.activo !== false
            }
        };
    }

    var core = {
        TIPOS_PRODUCTO: TIPOS_PRODUCTO,
        parsearNumero: parsearNumero,
        formatearMonto: formatearMonto,
        calcularStockPorProducto: calcularStockPorProducto,
        clasificarStock: clasificarStock,
        construirPayloadProducto: construirPayloadProducto
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tabla = null;
    var productos = [];
    var stockPorProducto = {};
    var stockCargado = false;
    var puedeEditar = false;
    var catalogos = [];
    var unidadesDisponibles = [];

    function mensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
            return xhr.responseJSON.message;
        }
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
            return xhr.responseJSON.Message;
        }
        return porDefecto;
    }

    function nombreTipo(valor) {
        var numero = parsearNumero(valor);
        for (var i = 0; i < TIPOS_PRODUCTO.length; i++) {
            if (TIPOS_PRODUCTO[i].valor === numero) return TIPOS_PRODUCTO[i].nombre;
        }
        return 'Otro';
    }

    function obtenerModal() {
        var elemento = document.getElementById('modalProducto');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) return null;
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function mostrarModal() {
        var modal = obtenerModal();
        if (modal) modal.show();
    }

    function cerrarModal() {
        var modal = obtenerModal();
        if (modal) modal.hide();
    }

    function buscarProducto(id) {
        var clave = String(id);
        for (var i = 0; i < productos.length; i++) {
            if (String(productos[i].id) === clave) return productos[i];
        }
        return null;
    }

    function renderTexto(data, type) {
        if (type !== 'display') return data;
        return data === null || data === undefined || data === '' ? '-' : escapeHtml(data);
    }

    function renderStock(data, type, row) {
        if (type !== 'display') return stockPorProducto[String(data)] || 0;
        if (!stockCargado) return '<span class="text-muted">-</span>';
        var total = stockPorProducto[String(data)];
        if (total === undefined) total = 0;
        var clasificacion = clasificarStock(total, row ? row.stockMinimo : null);
        var html = '<span class="fw-semibold">' + escapeHtml(formatearMonto(total)) + '</span>';
        if (clasificacion === 'negativo') {
            html += ' <span class="badge bg-danger">Stock negativo</span>';
        } else if (clasificacion === 'bajo') {
            html += ' <span class="badge bg-warning text-dark">Stock bajo mínimo</span>';
        }
        return html;
    }

    function inicializarTabla() {
        tabla = $('#tblProductos').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            columns: [
                {
                    data: 'nombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'tipo',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        return escapeHtml(nombreTipo(data));
                    }
                },
                {
                    data: 'unidadMedidaNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'registroSENASA',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'principioActivo',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'carenciaDias',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data === null || data === undefined ? -1 : data;
                        return data === null || data === undefined || data === ''
                            ? '<span class="text-muted">-</span>'
                            : escapeHtml(data);
                    }
                },
                {
                    data: 'periodoReingresoHoras',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data === null || data === undefined ? -1 : data;
                        return data === null || data === undefined || data === ''
                            ? '<span class="text-muted">-</span>'
                            : escapeHtml(data);
                    }
                },
                {
                    data: 'stockMinimo',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data === null || data === undefined ? -1 : data;
                        return data === null || data === undefined || data === ''
                            ? '<span class="text-muted">-</span>'
                            : escapeHtml(formatearMonto(data));
                    }
                },
                {
                    data: 'id',
                    className: 'text-end',
                    render: function (data, type, row) {
                        if (type !== 'display') {
                            var totalOrden = stockPorProducto[String(data)];
                            return totalOrden === undefined ? 0 : totalOrden;
                        }
                        return renderStock(data, type, row);
                    }
                },
                {
                    data: 'activo',
                    render: function (data, type) {
                        if (type !== 'display') return data ? 1 : 0;
                        return data
                            ? '<span class="badge bg-success">Activo</span>'
                            : '<span class="badge bg-secondary">Inactivo</span>';
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        if (!puedeEditar) return '<span class="text-muted small">Solo lectura</span>';
                        return '<div class="btn-group btn-group-sm">'
                            + '<button type="button" class="btn btn-outline-primary btn-editar-producto" title="Editar" data-id="' + escapeHtml(data) + '"><i class="ph ph-pencil"></i></button>'
                            + '<button type="button" class="btn btn-outline-danger btn-eliminar-producto" title="Eliminar" data-id="' + escapeHtml(data) + '"><i class="ph ph-trash"></i></button>'
                            + '</div>';
                    }
                }
            ],
            order: [[0, 'asc']],
            pageLength: 25,
            responsive: true
        });
    }

    function refrescarTabla() {
        if (!tabla) return;
        tabla.clear();
        tabla.rows.add(productos);
        tabla.draw();
    }

    function actualizarUnidadesDisponibles() {
        var porId = {};
        productos.forEach(function (producto) {
            if (producto && producto.idUnidadMedida && producto.unidadMedidaNombre) {
                porId[String(producto.idUnidadMedida)] = producto.unidadMedidaNombre;
            }
        });
        unidadesDisponibles = Object.keys(porId).map(function (id) {
            return { id: id, nombre: porId[id] };
        }).sort(function (a, b) {
            return a.nombre.localeCompare(b.nombre);
        });
    }

    function poblarSelectUnidades(valorSeleccionado, nombreSeleccionado) {
        var $select = $('#productoUnidadMedida');
        if (!$select.length) return;
        var actual = valorSeleccionado === null || valorSeleccionado === undefined ? '' : String(valorSeleccionado);
        $select.empty();
        $select.append($('<option>').val('').text('Sin unidad'));
        var encontrado = false;
        unidadesDisponibles.forEach(function (unidad) {
            if (String(unidad.id) === actual) encontrado = true;
            $select.append($('<option>').val(String(unidad.id)).text(String(unidad.nombre || '')));
        });
        if (actual && !encontrado) {
            $select.append($('<option>').val(actual).text(nombreSeleccionado || ('Unidad #' + actual)));
        }
        $select.val(actual);
    }

    function poblarSelectCatalogos(valorSeleccionado, nombreSeleccionado) {
        var $select = $('#productoCatalogo');
        if (!$select.length) return;
        var actual = valorSeleccionado === null || valorSeleccionado === undefined ? '' : String(valorSeleccionado);
        $select.empty();
        $select.append($('<option>').val('').text('Sin catálogo'));
        var encontrado = false;
        catalogos.forEach(function (catalogo) {
            if (String(catalogo.id) === actual) encontrado = true;
            $select.append($('<option>').val(String(catalogo.id)).text(String(catalogo.nombre || '')));
        });
        if (actual && !encontrado) {
            $select.append($('<option>').val(actual).text(nombreSeleccionado || ('Catálogo #' + actual)));
        }
        $select.val(actual);
    }

    function cargarCatalogos() {
        $.ajax({
            url: '/Catalogo/GetVisible',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                catalogos = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                poblarSelectCatalogos($('#productoCatalogo').val(), null);
            },
            error: function () {
                catalogos = [];
            }
        });
    }

    function cargarStock() {
        $.ajax({
            url: '/MovimientoStock/GetStock',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    stockPorProducto = calcularStockPorProducto(response.listObject || []);
                    stockCargado = true;
                    $('#stockError').addClass('d-none').text('');
                    refrescarTabla();
                } else {
                    stockCargado = false;
                    stockPorProducto = {};
                    $('#stockError').removeClass('d-none').text((response && response.message) || 'No se pudo cargar el stock actual.');
                    refrescarTabla();
                }
            },
            error: function (xhr) {
                stockCargado = false;
                stockPorProducto = {};
                $('#stockError').removeClass('d-none').text(mensajeError(xhr, 'No se pudo cargar el stock actual.'));
                refrescarTabla();
            }
        });
    }

    function cargarProductos() {
        $.ajax({
            url: '/Producto/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    productos = Array.isArray(response.listObject) ? response.listObject : [];
                    actualizarUnidadesDisponibles();
                    refrescarTabla();
                } else {
                    mostrarError((response && response.message) || 'No se pudieron cargar los productos.');
                }
            },
            error: function (xhr) {
                mostrarError(mensajeError(xhr, 'No se pudieron cargar los productos.'));
            }
        });
    }

    function abrirAlta() {
        var form = document.getElementById('formProducto');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#productoId').val('');
        $('#modalProductoLabel').text('Nuevo producto');
        $('#btnGuardarProducto').text('Guardar');
        $('#productoTipo').val('1');
        $('#productoStockMinimo').val('');
        $('#productoCostoReferencia').val('');
        $('#productoObservacion').val('');
        $('#productoRegistroSENASA').val('');
        $('#productoPrincipioActivo').val('');
        $('#productoCarenciaDias').val('');
        $('#productoPeriodoReingresoHoras').val('');
        $('#productoActivo').prop('checked', true);
        poblarSelectUnidades('', '');
        poblarSelectCatalogos('', '');
        mostrarModal();
    }

    function abrirEdicion(id) {
        var producto = buscarProducto(id);
        if (!producto) {
            mostrarError('No se encontró el producto seleccionado.');
            return;
        }
        var form = document.getElementById('formProducto');
        if (form) form.classList.remove('was-validated');
        $('#productoId').val(String(producto.id));
        $('#modalProductoLabel').text('Editar producto');
        $('#btnGuardarProducto').text('Guardar cambios');
        $('#productoNombre').val(producto.nombre || '');
        $('#productoTipo').val(String(producto.tipo !== null && producto.tipo !== undefined ? producto.tipo : 99));
        $('#productoStockMinimo').val(producto.stockMinimo === null || producto.stockMinimo === undefined ? '' : String(producto.stockMinimo));
        $('#productoCostoReferencia').val(producto.costoReferencia === null || producto.costoReferencia === undefined ? '' : String(producto.costoReferencia));
        $('#productoObservacion').val(producto.observacion || '');
        $('#productoRegistroSENASA').val(producto.registroSENASA || '');
        $('#productoPrincipioActivo').val(producto.principioActivo || '');
        $('#productoCarenciaDias').val(producto.carenciaDias === null || producto.carenciaDias === undefined ? '' : String(producto.carenciaDias));
        $('#productoPeriodoReingresoHoras').val(producto.periodoReingresoHoras === null || producto.periodoReingresoHoras === undefined ? '' : String(producto.periodoReingresoHoras));
        $('#productoActivo').prop('checked', producto.activo !== false);
        poblarSelectUnidades(producto.idUnidadMedida, producto.unidadMedidaNombre);
        poblarSelectCatalogos(producto.idCatalogo, producto.catalogoNombre);
        mostrarModal();
    }

    function guardar() {
        var form = document.getElementById('formProducto');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios del producto.');
            return;
        }

        var armado = core.construirPayloadProducto({
            id: $('#productoId').val(),
            nombre: $('#productoNombre').val(),
            tipo: $('#productoTipo').val(),
            idUnidadMedida: $('#productoUnidadMedida').val(),
            idCatalogo: $('#productoCatalogo').val(),
            stockMinimo: $('#productoStockMinimo').val(),
            costoReferencia: $('#productoCostoReferencia').val(),
            observacion: $('#productoObservacion').val(),
            registroSENASA: $('#productoRegistroSENASA').val(),
            principioActivo: $('#productoPrincipioActivo').val(),
            carenciaDias: $('#productoCarenciaDias').val(),
            periodoReingresoHoras: $('#productoPeriodoReingresoHoras').val(),
            activo: $('#productoActivo').is(':checked')
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var esEdicion = !!armado.payload.id;
        var $btn = $('#btnGuardarProducto');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Guardando producto...');

        $.ajax({
            url: esEdicion ? '/Producto/Update' : '/Producto/Create',
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Producto guardado correctamente.');
                    cerrarModal();
                    cargarProductos();
                    cargarStock();
                } else {
                    mostrarError((response && response.message) || 'No se pudo guardar el producto.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo guardar el producto.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function eliminar(id) {
        var producto = buscarProducto(id);
        if (!producto) {
            mostrarError('No se encontró el producto seleccionado.');
            return;
        }

        mostrarConfirmacion(
            '¿Eliminar el producto "' + (producto.nombre || '') + '"? Si tiene movimientos o compras se desactivará para conservar el historial.',
            'Eliminar producto'
        ).then(function (result) {
            if (!result || !result.isConfirmed) return;

            mostrarLoading('Eliminando producto...');
            $.ajax({
                url: '/Producto/Delete/' + encodeURIComponent(String(producto.id)),
                type: 'DELETE',
                dataType: 'json',
                success: function (response) {
                    cerrarAlertas();
                    if (response && response.success) {
                        mostrarExito(response.message || 'Producto eliminado correctamente.');
                        cargarProductos();
                        cargarStock();
                    } else {
                        mostrarError((response && response.message) || 'No se pudo eliminar el producto.');
                    }
                },
                error: function (xhr) {
                    cerrarAlertas();
                    mostrarError(mensajeError(xhr, 'No se pudo eliminar el producto.'));
                }
            });
        });
    }

    $(document).ready(function () {
        puedeEditar = String($('#productoApp').attr('data-puede-editar') || '') === 'true';
        if (!puedeEditar) {
            $('.solo-admin').addClass('d-none');
        }

        inicializarTabla();
        cargarCatalogos();
        cargarProductos();
        cargarStock();

        $('#btnNuevoProducto').on('click', abrirAlta);
        $('#formProducto').on('submit', function (evento) {
            evento.preventDefault();
            guardar();
        });
        $('#tblProductos tbody').on('click', '.btn-editar-producto', function () {
            abrirEdicion($(this).attr('data-id'));
        });
        $('#tblProductos tbody').on('click', '.btn-eliminar-producto', function () {
            eliminar($(this).attr('data-id'));
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
