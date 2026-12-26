/*
 * Vista "Compras de productos": alta de compras con detalle dinámico,
 * consulta de detalle y eliminación con reversión de stock/gasto.
 * La compra impacta el stock del depósito y el gasto de campaña una sola vez.
 */
(function (window, document, $) {
    'use strict';

    // ===== Helpers puros (testeables en Node) =====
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

    function formatearARS(valor) {
        var numero = parsearNumero(valor);
        return numero === null ? '-' : '$ ' + formatearMonto(numero);
    }

    function formatearUSD(valor) {
        var numero = parsearNumero(valor);
        return numero === null ? '-' : 'US$ ' + formatearMonto(numero);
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

    function fechaIsoValida(valor) {
        var texto = limpiarTexto(valor);
        if (!/^\d{4}-\d{2}-\d{2}$/.test(texto)) return false;
        var partes = texto.split('-').map(function (p) { return parseInt(p, 10); });
        var fecha = new Date(Date.UTC(partes[0], partes[1] - 1, partes[2]));
        return fecha.getUTCFullYear() === partes[0]
            && fecha.getUTCMonth() === partes[1] - 1
            && fecha.getUTCDate() === partes[2];
    }

    function parsearEnteroPositivo(valor) {
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return null;
        return numero;
    }

    function calcularSubtotal(cantidad, precioUnitario) {
        var cant = parsearNumero(cantidad);
        var precio = parsearNumero(precioUnitario);
        if (cant === null || precio === null || cant <= 0 || precio <= 0) return null;
        return Math.round(cant * precio * 100) / 100;
    }

    function calcularTotalCompra(detalles) {
        if (!Array.isArray(detalles)) return 0;
        var total = 0;
        detalles.forEach(function (detalle) {
            if (!detalle) return;
            var subtotal = calcularSubtotal(detalle.cantidad, detalle.precioUnitario);
            if (subtotal !== null) total += subtotal;
        });
        return Math.round(total * 100) / 100;
    }

    function construirPayloadCompra(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var fecha = limpiarTexto(entrada.fecha);
        if (!fechaIsoValida(fecha)) errores.push('Ingresá una fecha de compra válida.');

        var idDeposito = parsearEnteroPositivo(entrada.idDeposito);
        if (idDeposito === null) errores.push('Seleccioná un depósito válido.');

        if (typeof entrada.esDolar !== 'boolean') {
            errores.push('Indicá la moneda de la compra (ARS o USD).');
        }

        var proveedor = limpiarTexto(entrada.proveedor);
        if (proveedor.length > 200) errores.push('El proveedor no puede superar los 200 caracteres.');

        var numeroComprobante = limpiarTexto(entrada.numeroComprobante);
        if (numeroComprobante.length > 100) errores.push('El número de comprobante no puede superar los 100 caracteres.');

        var numeroRemito = limpiarTexto(entrada.numeroRemito);
        if (numeroRemito.length > 100) errores.push('El número de remito no puede superar los 100 caracteres.');

        var fechaRemito = limpiarTexto(entrada.fechaRemito);
        if (fechaRemito !== '' && !fechaIsoValida(fechaRemito)) errores.push('Ingresá una fecha de remito válida.');

        var observacion = limpiarTexto(entrada.observacion);
        if (observacion.length > 500) errores.push('La observación no puede superar los 500 caracteres.');

        var lineas = [];
        if (!Array.isArray(entrada.detalles) || entrada.detalles.length === 0) {
            errores.push('Agregá al menos una línea de detalle a la compra.');
        } else {
            entrada.detalles.forEach(function (detalle, indice) {
                var numeroLinea = indice + 1;
                if (!detalle || typeof detalle !== 'object') {
                    errores.push('La línea ' + numeroLinea + ' es inválida.');
                    return;
                }
                var idProducto = parsearEnteroPositivo(detalle.idProducto);
                if (idProducto === null) errores.push('Seleccioná un producto en la línea ' + numeroLinea + '.');
                var cantidad = parsearNumero(detalle.cantidad);
                if (cantidad === null || cantidad <= 0) errores.push('La cantidad de la línea ' + numeroLinea + ' debe ser mayor a cero.');
                var precioUnitario = parsearNumero(detalle.precioUnitario);
                if (precioUnitario === null || precioUnitario <= 0) errores.push('El precio unitario de la línea ' + numeroLinea + ' debe ser mayor a cero.');
                if (idProducto !== null && cantidad !== null && cantidad > 0 && precioUnitario !== null && precioUnitario > 0) {
                    lineas.push({
                        idProducto: idProducto,
                        cantidad: cantidad,
                        precioUnitario: precioUnitario
                    });
                }
            });
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                fecha: fecha,
                proveedor: proveedor || null,
                numeroComprobante: numeroComprobante || null,
                numeroRemito: numeroRemito || null,
                fechaRemito: fechaRemito || null,
                observacion: observacion || null,
                idDeposito: idDeposito,
                esDolar: entrada.esDolar,
                detalles: lineas
            }
        };
    }

    var core = {
        parsearNumero: parsearNumero,
        formatearMonto: formatearMonto,
        formatearARS: formatearARS,
        formatearUSD: formatearUSD,
        formatearFecha: formatearFecha,
        calcularSubtotal: calcularSubtotal,
        calcularTotalCompra: calcularTotalCompra,
        construirPayloadCompra: construirPayloadCompra
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tabla = null;
    var compras = [];
    var productos = [];
    var depositos = [];
    var puedeEditar = false;

    function mensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
            return xhr.responseJSON.message;
        }
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
            return xhr.responseJSON.Message;
        }
        return porDefecto;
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

    function hoyIso() {
        var hoy = new Date();
        var mes = String(hoy.getMonth() + 1).padStart(2, '0');
        var dia = String(hoy.getDate()).padStart(2, '0');
        return hoy.getFullYear() + '-' + mes + '-' + dia;
    }

    function renderTexto(data, type) {
        if (type !== 'display') return data;
        return data === null || data === undefined || data === '' ? '-' : escapeHtml(data);
    }

    function inicializarTabla() {
        tabla = $('#tblCompras').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            columns: [
                {
                    data: 'fecha',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        return escapeHtml(formatearFecha(data));
                    }
                },
                {
                    data: 'proveedor',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'numeroComprobante',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'numeroRemito',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        if (data === null || data === undefined || data === '') return '<span class="text-muted">-</span>';
                        var texto = String(data);
                        if (row && row.fechaRemito) {
                            texto += ' (' + formatearFecha(row.fechaRemito) + ')';
                        }
                        return escapeHtml(texto);
                    }
                },
                {
                    data: 'campaniaNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'depositoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'totalARS',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        return escapeHtml(formatearARS(data));
                    }
                },
                {
                    data: 'totalUSD',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        return escapeHtml(formatearUSD(data));
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        var id = escapeHtml(data);
                        var botones = '<div class="btn-group btn-group-sm">'
                            + '<button type="button" class="btn btn-outline-secondary btn-ver-compra" title="Ver detalle" data-id="' + id + '"><i class="ph ph-eye"></i></button>';
                        if (puedeEditar) {
                            botones += '<button type="button" class="btn btn-outline-danger btn-eliminar-compra" title="Eliminar" data-id="' + id + '"><i class="ph ph-trash"></i></button>';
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

    function cargarCompras() {
        $.ajax({
            url: '/CompraProducto/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    compras = Array.isArray(response.listObject) ? response.listObject : [];
                    if (tabla) {
                        tabla.clear();
                        tabla.rows.add(compras);
                        tabla.draw();
                    }
                } else {
                    mostrarError((response && response.message) || 'No se pudieron cargar las compras.');
                }
            },
            error: function (xhr) {
                mostrarError(mensajeError(xhr, 'No se pudieron cargar las compras.'));
            }
        });
    }

    function mostrarErrorCatalogo(mensaje) {
        var $alerta = $('#compraCatalogoError');
        if (!$alerta.length) return;
        if (mensaje) {
            $alerta.text(mensaje).removeClass('d-none');
        } else {
            $alerta.addClass('d-none').text('');
        }
    }

    function poblarDepositos(valorSeleccionado) {
        var $select = $('#compraDeposito');
        if (!$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Seleccione un depósito...'));
        var predeterminado = null;
        depositos.forEach(function (deposito) {
            $select.append($('<option>').val(String(deposito.id)).text(String(deposito.nombre || '')));
            if (deposito.esPredeterminado) predeterminado = String(deposito.id);
        });
        if (actual) {
            $select.val(String(actual));
        } else if (predeterminado) {
            $select.val(predeterminado);
        }
    }

    function poblarSelectProducto($select, valorSeleccionado) {
        if (!$select || !$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Seleccione un producto...'));
        productos.forEach(function (producto) {
            $select.append($('<option>').val(String(producto.id)).text(String(producto.nombre || '')));
        });
        if (actual) $select.val(String(actual));
    }

    function cargarCatalogos() {
        var pendientes = 2;
        var errores = [];
        function finalizar() {
            pendientes--;
            if (pendientes === 0) {
                mostrarErrorCatalogo(errores.length > 0 ? errores.join(' ') : '');
                poblarDepositos();
                $('#detalleCompraBody .detalle-producto').each(function () {
                    var $select = $(this);
                    poblarSelectProducto($select, $select.val());
                });
            }
        }

        $.ajax({
            url: '/Producto/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    productos = Array.isArray(response.listObject) ? response.listObject : [];
                } else {
                    productos = [];
                    errores.push((response && response.message) || 'No se pudieron cargar los productos activos.');
                }
            },
            error: function (xhr) {
                productos = [];
                errores.push(mensajeError(xhr, 'No se pudieron cargar los productos activos.'));
            },
            complete: finalizar
        });

        $.ajax({
            url: '/Deposito/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    depositos = Array.isArray(response.listObject) ? response.listObject : [];
                } else {
                    depositos = [];
                    errores.push((response && response.message) || 'No se pudieron cargar los depósitos activos.');
                }
            },
            error: function (xhr) {
                depositos = [];
                errores.push(mensajeError(xhr, 'No se pudieron cargar los depósitos activos.'));
            },
            complete: finalizar
        });
    }

    function agregarLinea(detalle) {
        var $tbody = $('#detalleCompraBody');
        if (!$tbody.length) return;

        var $tr = $('<tr>');

        var $tdProducto = $('<td>');
        var $select = $('<select class="form-select form-select-sm detalle-producto" required>');
        $select.append($('<option>').val('').text('Seleccione un producto...'));
        productos.forEach(function (producto) {
            $select.append($('<option>').val(String(producto.id)).text(String(producto.nombre || '')));
        });
        if (detalle && detalle.idProducto) $select.val(String(detalle.idProducto));
        $tdProducto.append($select);

        var $tdCantidad = $('<td>');
        var $cantidad = $('<input type="number" class="form-control form-control-sm detalle-cantidad text-end" min="0.01" step="0.01" required>');
        if (detalle && detalle.cantidad !== undefined) $cantidad.val(String(detalle.cantidad));
        $tdCantidad.append($cantidad);

        var $tdPrecio = $('<td>');
        var $precio = $('<input type="number" class="form-control form-control-sm detalle-precio text-end" min="0.01" step="0.01" required>');
        if (detalle && detalle.precioUnitario !== undefined) $precio.val(String(detalle.precioUnitario));
        $tdPrecio.append($precio);

        var $tdSubtotal = $('<td class="text-end detalle-subtotal">').text('-');

        var $tdAccion = $('<td class="text-center">');
        var $btnQuitar = $('<button type="button" class="btn btn-outline-danger btn-sm btn-quitar-detalle" title="Quitar línea">');
        $btnQuitar.append($('<i class="ph ph-trash">'));
        $tdAccion.append($btnQuitar);

        $tr.append($tdProducto, $tdCantidad, $tdPrecio, $tdSubtotal, $tdAccion);
        $tbody.append($tr);
    }

    function leerLineas() {
        var lineas = [];
        $('#detalleCompraBody tr').each(function () {
            var $tr = $(this);
            lineas.push({
                idProducto: $tr.find('.detalle-producto').val(),
                cantidad: $tr.find('.detalle-cantidad').val(),
                precioUnitario: $tr.find('.detalle-precio').val()
            });
        });
        return lineas;
    }

    function recalcularTotales() {
        $('#detalleCompraBody tr').each(function () {
            var $tr = $(this);
            var subtotal = calcularSubtotal($tr.find('.detalle-cantidad').val(), $tr.find('.detalle-precio').val());
            $tr.find('.detalle-subtotal').text(subtotal === null ? '-' : formatearMonto(subtotal));
        });
        var total = calcularTotalCompra(leerLineas());
        var esDolar = $('#compraMoneda').val() === 'USD';
        $('#totalCompra').text(esDolar ? formatearUSD(total) : formatearARS(total));
    }

    function abrirNuevaCompra() {
        var form = document.getElementById('formCompra');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#compraFecha').val(hoyIso());
        $('#compraProveedor').val('');
        $('#compraNumeroComprobante').val('');
        $('#compraNumeroRemito').val('');
        $('#compraFechaRemito').val('');
        $('#compraObservacion').val('');
        $('#compraMoneda').val('ARS');
        $('#detalleCompraBody').empty();
        poblarDepositos('');
        agregarLinea(null);
        recalcularTotales();
        mostrarModal('modalCompra');
    }

    function guardarCompra() {
        var form = document.getElementById('formCompra');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios de la compra y sus líneas de detalle.');
            return;
        }

        var armado = core.construirPayloadCompra({
            fecha: $('#compraFecha').val(),
            proveedor: $('#compraProveedor').val(),
            numeroComprobante: $('#compraNumeroComprobante').val(),
            numeroRemito: $('#compraNumeroRemito').val(),
            fechaRemito: $('#compraFechaRemito').val(),
            observacion: $('#compraObservacion').val(),
            idDeposito: $('#compraDeposito').val(),
            esDolar: $('#compraMoneda').val() === 'USD',
            detalles: leerLineas()
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var $btn = $('#btnGuardarCompra');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Guardando compra...');

        $.ajax({
            url: '/CompraProducto/Create',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Compra registrada correctamente.');
                    cerrarModal('modalCompra');
                    cargarCompras();
                } else {
                    mostrarError((response && response.message) || 'No se pudo registrar la compra.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo registrar la compra.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function renderDetalleCompra(compra) {
        var esDolar = !!compra.esDolar;
        var moneda = compra.monedaCodigo || (esDolar ? 'USD' : 'ARS');
        $('#detalleCompraFecha').text(formatearFecha(compra.fecha));
        $('#detalleCompraProveedor').text(compra.proveedor || '-');
        $('#detalleCompraComprobante').text(compra.numeroComprobante || '-');
        $('#detalleCompraRemito').text(compra.numeroRemito || '-');
        $('#detalleCompraFechaRemito').text(formatearFecha(compra.fechaRemito));
        $('#detalleCompraCampania').text(compra.campaniaNombre || '-');
        $('#detalleCompraDeposito').text(compra.depositoNombre || '-');
        $('#detalleCompraMoneda').text(moneda);
        $('#detalleCompraTotalARS').text(formatearARS(compra.totalARS));
        $('#detalleCompraTotalUSD').text(formatearUSD(compra.totalUSD));
        $('#detalleCompraObservacion').text(compra.observacion || '-');

        var $tbody = $('#tbodyDetalleCompra').empty();
        var detalles = Array.isArray(compra.detalles) ? compra.detalles : [];
        if (detalles.length === 0) {
            $tbody.append($('<tr>').append($('<td colspan="4" class="text-center text-muted">').text('La compra no tiene líneas de detalle.')));
            return;
        }
        detalles.forEach(function (detalle) {
            var $tr = $('<tr>');
            $tr.append($('<td>').text(detalle.productoNombre || '-'));
            $tr.append($('<td class="text-end">').text(formatearMonto(detalle.cantidad)));
            $tr.append($('<td class="text-end">').text(esDolar ? formatearUSD(detalle.precioUnitario) : formatearARS(detalle.precioUnitario)));
            $tr.append($('<td class="text-end">').text(esDolar ? formatearUSD(detalle.subtotal) : formatearARS(detalle.subtotal)));
            $tbody.append($tr);
        });
    }

    function verDetalle(id) {
        $.ajax({
            url: '/CompraProducto/GetById/' + encodeURIComponent(String(id)),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderDetalleCompra(response.object);
                    mostrarModal('modalDetalleCompra');
                } else {
                    mostrarError((response && response.message) || 'No se pudo obtener el detalle de la compra.');
                }
            },
            error: function (xhr) {
                mostrarError(mensajeError(xhr, 'No se pudo obtener el detalle de la compra.'));
            }
        });
    }

    function eliminarCompra(id) {
        var compra = null;
        for (var i = 0; i < compras.length; i++) {
            if (String(compras[i].id) === String(id)) {
                compra = compras[i];
                break;
            }
        }
        var referencia = compra
            ? ' del ' + formatearFecha(compra.fecha) + (compra.proveedor ? ' a ' + compra.proveedor : '')
            : '';

        mostrarConfirmacion(
            '¿Eliminar la compra' + referencia + '? Se revertirá el stock del depósito (los movimientos compensatorios quedan como historial) y se eliminará el gasto de campaña asociado.',
            'Eliminar compra'
        ).then(function (result) {
            if (!result || !result.isConfirmed) return;

            mostrarLoading('Eliminando compra...');
            $.ajax({
                url: '/CompraProducto/Delete/' + encodeURIComponent(String(id)),
                type: 'DELETE',
                dataType: 'json',
                success: function (response) {
                    cerrarAlertas();
                    if (response && response.success) {
                        mostrarExito(response.message || 'Compra eliminada correctamente.');
                        cargarCompras();
                    } else {
                        mostrarError((response && response.message) || 'No se pudo eliminar la compra.');
                    }
                },
                error: function (xhr) {
                    cerrarAlertas();
                    mostrarError(mensajeError(xhr, 'No se pudo eliminar la compra.'));
                }
            });
        });
    }

    $(document).ready(function () {
        puedeEditar = String($('#compraProductoApp').attr('data-puede-editar') || '') === 'true';
        if (!puedeEditar) {
            $('.solo-admin').addClass('d-none');
        }

        inicializarTabla();
        cargarCatalogos();
        cargarCompras();

        $('#btnNuevaCompra').on('click', abrirNuevaCompra);
        $('#formCompra').on('submit', function (evento) {
            evento.preventDefault();
            guardarCompra();
        });
        $('#btnAgregarLineaCompra').on('click', function () {
            agregarLinea(null);
            recalcularTotales();
        });
        $('#detalleCompraBody').on('input change', 'input, select', recalcularTotales);
        $('#detalleCompraBody').on('click', '.btn-quitar-detalle', function () {
            $(this).closest('tr').remove();
            recalcularTotales();
        });
        $('#tblCompras tbody').on('click', '.btn-ver-compra', function () {
            verDetalle($(this).attr('data-id'));
        });
        $('#tblCompras tbody').on('click', '.btn-eliminar-compra', function () {
            eliminarCompra($(this).attr('data-id'));
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
