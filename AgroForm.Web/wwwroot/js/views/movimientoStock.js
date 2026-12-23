/*
 * Vista "Stock y movimientos": stock actual por producto/depósito, libro de
 * movimientos filtrable, ajustes manuales y transferencias entre depósitos.
 * El stock negativo está permitido y solo se informa con badges/advertencias.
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

    function parsearEnteroPositivo(valor) {
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return null;
        return numero;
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

    function formatearCantidadFirmada(valor) {
        var numero = parsearNumero(valor);
        if (numero === null) return '-';
        var signo = numero > 0 ? '+' : '';
        return signo + formatearMonto(numero);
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

    function tipoMovimientoInfo(tipo) {
        var numero = parsearNumero(tipo);
        switch (numero) {
            case 1: return { nombre: 'Compra', clase: 'bg-success' };
            case 2: return { nombre: 'Consumo', clase: 'bg-primary' };
            case 3: return { nombre: 'Ajuste', clase: 'bg-warning text-dark' };
            case 4: return { nombre: 'Transferencia', clase: 'bg-info text-dark' };
            case 5: return { nombre: 'Devolución', clase: 'bg-secondary' };
            default: return { nombre: 'Desconocido', clase: 'bg-secondary' };
        }
    }

    function validarAjuste(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var idProducto = parsearEnteroPositivo(entrada.idProducto);
        if (idProducto === null) errores.push('Seleccioná un producto válido.');

        var idDeposito = parsearEnteroPositivo(entrada.idDeposito);
        if (idDeposito === null) errores.push('Seleccioná un depósito válido.');

        var cantidad = parsearNumero(entrada.cantidad);
        if (cantidad === null || cantidad === 0) {
            errores.push('La cantidad del ajuste debe ser distinta de cero.');
        }

        var observacion = limpiarTexto(entrada.observacion);
        if (!observacion) errores.push('El motivo del ajuste es obligatorio.');
        else if (observacion.length > 500) errores.push('El motivo del ajuste no puede superar los 500 caracteres.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                idProducto: idProducto,
                idDeposito: idDeposito,
                cantidad: cantidad,
                observacion: observacion
            }
        };
    }

    function validarTransferencia(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var idProducto = parsearEnteroPositivo(entrada.idProducto);
        if (idProducto === null) errores.push('Seleccioná un producto válido.');

        var idOrigen = parsearEnteroPositivo(entrada.idDepositoOrigen);
        if (idOrigen === null) errores.push('Seleccioná un depósito de origen válido.');

        var idDestino = parsearEnteroPositivo(entrada.idDepositoDestino);
        if (idDestino === null) errores.push('Seleccioná un depósito de destino válido.');

        if (idOrigen !== null && idDestino !== null && idOrigen === idDestino) {
            errores.push('El depósito de origen y el de destino deben ser distintos.');
        }

        var cantidad = parsearNumero(entrada.cantidad);
        if (cantidad === null || cantidad <= 0) {
            errores.push('La cantidad a transferir debe ser mayor a cero.');
        }

        var observacion = limpiarTexto(entrada.observacion);
        if (observacion.length > 500) errores.push('La observación no puede superar los 500 caracteres.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                idProducto: idProducto,
                idDepositoOrigen: idOrigen,
                idDepositoDestino: idDestino,
                cantidad: cantidad,
                observacion: observacion || null
            }
        };
    }

    var core = {
        parsearNumero: parsearNumero,
        formatearMonto: formatearMonto,
        formatearARS: formatearARS,
        formatearUSD: formatearUSD,
        formatearFecha: formatearFecha,
        formatearCantidadFirmada: formatearCantidadFirmada,
        clasificarStock: clasificarStock,
        tipoMovimientoInfo: tipoMovimientoInfo,
        validarAjuste: validarAjuste,
        validarTransferencia: validarTransferencia
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tablaStock = null;
    var tablaMovimientos = null;
    var productos = [];
    var depositos = [];
    var puedeEditar = false;
    var depositoPredeterminadoId = null;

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

    function renderTexto(data, type) {
        if (type !== 'display') return data;
        return data === null || data === undefined || data === '' ? '-' : escapeHtml(data);
    }

    function inicializarTablaStock() {
        tablaStock = $('#tblStock').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            columns: [
                {
                    data: 'productoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'depositoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'cantidad',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        var numero = parsearNumero(data);
                        var clase = numero !== null && numero < 0 ? 'text-danger' : '';
                        return '<span class="fw-semibold ' + clase + '">' + escapeHtml(formatearMonto(data)) + '</span>';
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
                    data: 'cantidad',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return 0;
                        var clasificacion = clasificarStock(data, row ? row.stockMinimo : null);
                        if (clasificacion === 'negativo') {
                            return '<span class="badge bg-danger">Stock negativo</span>';
                        }
                        if (clasificacion === 'bajo') {
                            return '<span class="badge bg-warning text-dark">Stock bajo mínimo</span>';
                        }
                        return '<span class="badge bg-success">Normal</span>';
                    }
                }
            ],
            order: [[0, 'asc']],
            pageLength: 25,
            responsive: true
        });
    }

    function inicializarTablaMovimientos() {
        tablaMovimientos = $('#tblMovimientos').DataTable({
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
                    data: 'tipo',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        var info = tipoMovimientoInfo(data);
                        return '<span class="badge ' + info.clase + '">' + escapeHtml(info.nombre) + '</span>';
                    }
                },
                {
                    data: 'productoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'depositoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'cantidad',
                    className: 'text-end',
                    render: function (data, type) {
                        if (type !== 'display') return data;
                        var numero = parsearNumero(data);
                        var clase = numero !== null && numero < 0 ? 'text-danger' : (numero !== null && numero > 0 ? 'text-success' : '');
                        return '<span class="fw-semibold ' + clase + '">' + escapeHtml(formatearCantidadFirmada(data)) + '</span>';
                    }
                },
                {
                    data: 'campaniaNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'costoTotal',
                    className: 'text-end',
                    render: function (data, type, row) {
                        if (type !== 'display') return data === null || data === undefined ? -1 : data;
                        if (data === null || data === undefined) return '<span class="text-muted">-</span>';
                        var esDolar = row && Number(row.idMoneda) === 2;
                        return escapeHtml(esDolar ? formatearUSD(data) : formatearARS(data));
                    }
                },
                {
                    data: 'observacion',
                    render: function (data, type) { return renderTexto(data, type); }
                }
            ],
            order: [[0, 'desc']],
            pageLength: 25,
            responsive: true
        });
    }

    function mostrarErrorInline(selector, mensaje) {
        var $el = $(selector);
        if (!$el.length) return;
        if (mensaje) {
            $el.text(mensaje).removeClass('d-none');
        } else {
            $el.addClass('d-none').text('');
        }
    }

    function poblarSelectSimple(selector, items, textoVacio) {
        var $select = $(selector);
        if (!$select.length) return;
        var actual = $select.val();
        $select.empty();
        $select.append($('<option>').val('').text(textoVacio || 'Seleccione...'));
        (items || []).forEach(function (item) {
            $select.append($('<option>').val(String(item.id)).text(String(item.nombre || '')));
        });
        if (actual) $select.val(String(actual));
    }

    function aplicarDepositoPredeterminado(selector, permitirVacio) {
        var $select = $(selector);
        if (!$select.length) return;
        if (depositoPredeterminadoId) {
            $select.val(String(depositoPredeterminadoId));
        } else if (!permitirVacio) {
            $select.val('');
        }
    }

    function refinarSelectsDeposito() {
        var idsModal = ['#ajusteDeposito', '#transferenciaOrigen', '#transferenciaDestino', '#filtroMovDeposito'];
        idsModal.forEach(function (selector) {
            poblarSelectSimple(selector, depositos, selector === '#filtroMovDeposito' ? 'Todos los depósitos' : 'Seleccione un depósito...');
        });
        $('#filtroMovProducto').empty();
        $('#filtroMovProducto').append($('<option>').val('').text('Todos los productos'));
        productos.forEach(function (producto) {
            $('#filtroMovProducto').append($('<option>').val(String(producto.id)).text(String(producto.nombre || '')));
        });
        ['#ajusteProducto', '#transferenciaProducto'].forEach(function (selector) {
            poblarSelectSimple(selector, productos, 'Seleccione un producto...');
        });
        aplicarDepositoPredeterminado('#ajusteDeposito');
        aplicarDepositoPredeterminado('#transferenciaOrigen');
    }

    function cargarCatalogos() {
        var pendientes = 2;
        var errores = [];
        function finalizar() {
            pendientes--;
            if (pendientes === 0) {
                mostrarErrorInline('#catalogoStockError', errores.length > 0 ? errores.join(' ') : '');
                refinarSelectsDeposito();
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
                    depositoPredeterminadoId = null;
                    depositos.forEach(function (deposito) {
                        if (deposito.esPredeterminado && depositoPredeterminadoId === null) {
                            depositoPredeterminadoId = deposito.id;
                        }
                    });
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

    function cargarStock() {
        mostrarErrorInline('#stockError', '');
        $.ajax({
            url: '/MovimientoStock/GetStock',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    var filas = Array.isArray(response.listObject) ? response.listObject : [];
                    if (tablaStock) {
                        tablaStock.clear();
                        tablaStock.rows.add(filas);
                        tablaStock.draw();
                    }
                    var negativos = filas.filter(function (fila) {
                        return parsearNumero(fila.cantidad) !== null && parsearNumero(fila.cantidad) < 0;
                    }).length;
                    var $alerta = $('#alertaStockNegativo');
                    if (negativos > 0) {
                        $alerta.text('Atención: hay ' + negativos + ' saldo(s) con stock negativo. Se permite operar igualmente; revisá los movimientos y ajustes.');
                        $alerta.removeClass('d-none');
                    } else {
                        $alerta.addClass('d-none').text('');
                    }
                } else {
                    mostrarErrorInline('#stockError', (response && response.message) || 'No se pudo cargar el stock actual.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#stockError', mensajeError(xhr, 'No se pudo cargar el stock actual.'));
            }
        });
    }

    function cargarMovimientos() {
        mostrarErrorInline('#movimientosError', '');
        var filtros = {};
        var idProducto = $('#filtroMovProducto').val();
        var idDeposito = $('#filtroMovDeposito').val();
        var tipo = $('#filtroMovTipo').val();
        if (idProducto) filtros.idProducto = idProducto;
        if (idDeposito) filtros.idDeposito = idDeposito;
        if (tipo) filtros.tipo = tipo;

        $.ajax({
            url: '/MovimientoStock/Buscar',
            type: 'GET',
            dataType: 'json',
            data: filtros,
            success: function (response) {
                if (response && response.success) {
                    var filas = Array.isArray(response.listObject) ? response.listObject : [];
                    if (tablaMovimientos) {
                        tablaMovimientos.clear();
                        tablaMovimientos.rows.add(filas);
                        tablaMovimientos.draw();
                    }
                } else {
                    mostrarErrorInline('#movimientosError', (response && response.message) || 'No se pudieron cargar los movimientos.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#movimientosError', mensajeError(xhr, 'No se pudieron cargar los movimientos.'));
            }
        });
    }

    function abrirAjuste() {
        var form = document.getElementById('formAjusteStock');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        refinarSelectsDeposito();
        mostrarModal('modalAjusteStock');
    }

    function abrirTransferencia() {
        var form = document.getElementById('formTransferenciaStock');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        refinarSelectsDeposito();
        mostrarModal('modalTransferenciaStock');
    }

    function guardarAjuste() {
        var form = document.getElementById('formAjusteStock');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios del ajuste de stock.');
            return;
        }

        var armado = core.validarAjuste({
            idProducto: $('#ajusteProducto').val(),
            idDeposito: $('#ajusteDeposito').val(),
            cantidad: $('#ajusteCantidad').val(),
            observacion: $('#ajusteObservacion').val()
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var $btn = $('#btnGuardarAjuste');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Registrando ajuste de stock...');

        $.ajax({
            url: '/MovimientoStock/Ajuste',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Ajuste de stock registrado correctamente.');
                    cerrarModal('modalAjusteStock');
                    cargarStock();
                    cargarMovimientos();
                } else {
                    mostrarError((response && response.message) || 'No se pudo registrar el ajuste de stock.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo registrar el ajuste de stock.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function guardarTransferencia() {
        var form = document.getElementById('formTransferenciaStock');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios de la transferencia.');
            return;
        }

        var armado = core.validarTransferencia({
            idProducto: $('#transferenciaProducto').val(),
            idDepositoOrigen: $('#transferenciaOrigen').val(),
            idDepositoDestino: $('#transferenciaDestino').val(),
            cantidad: $('#transferenciaCantidad').val(),
            observacion: $('#transferenciaObservacion').val()
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var $btn = $('#btnGuardarTransferencia');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Registrando transferencia de stock...');

        $.ajax({
            url: '/MovimientoStock/Transferencia',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Transferencia de stock registrada correctamente.');
                    cerrarModal('modalTransferenciaStock');
                    cargarStock();
                    cargarMovimientos();
                } else {
                    mostrarError((response && response.message) || 'No se pudo registrar la transferencia de stock.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo registrar la transferencia de stock.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    $(document).ready(function () {
        puedeEditar = String($('#movimientoStockApp').attr('data-puede-editar') || '') === 'true';
        if (!puedeEditar) {
            $('.solo-admin').addClass('d-none');
        }

        inicializarTablaStock();
        inicializarTablaMovimientos();
        cargarCatalogos();
        cargarStock();
        cargarMovimientos();

        $('#btnNuevoAjuste').on('click', abrirAjuste);
        $('#btnNuevaTransferencia').on('click', abrirTransferencia);
        $('#btnRecargarStock').on('click', function () {
            cargarStock();
            cargarMovimientos();
        });
        $('#btnFiltrarMovimientos').on('click', cargarMovimientos);
        $('#btnLimpiarFiltrosMov').on('click', function () {
            $('#filtroMovProducto').val('');
            $('#filtroMovDeposito').val('');
            $('#filtroMovTipo').val('');
            cargarMovimientos();
        });
        $('#filtroMovProducto, #filtroMovDeposito, #filtroMovTipo').on('change', cargarMovimientos);

        $('#formAjusteStock').on('submit', function (evento) {
            evento.preventDefault();
            guardarAjuste();
        });
        $('#formTransferenciaStock').on('submit', function (evento) {
            evento.preventDefault();
            guardarTransferencia();
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
