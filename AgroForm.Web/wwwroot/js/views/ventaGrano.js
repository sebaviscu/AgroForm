/*
 * Vista "Ventas de grano": ventas/ingresos reales de la campaña activa,
 * resumen por cultivo y lote, y referencia opcional de precio de mercado
 * (consultada al backend, nunca directo a granos.ar desde el navegador).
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

    function parsearIdAlta(valor) {
        if (valor === null || valor === undefined) return { ok: true, valor: 0 };
        var texto = String(valor).trim();
        if (!texto) return { ok: true, valor: 0 };
        if (!/^\d+$/.test(texto)) return { ok: false, valor: null };
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero)) return { ok: false, valor: null };
        return { ok: true, valor: numero };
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

    function formatearPorcentaje(valor) {
        var numero = parsearNumero(valor);
        if (numero === null) return '-';
        var signo = numero > 0 ? '+' : '';
        return signo + formatearMonto(numero) + ' %';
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

    function calcularTotalVenta(cantidad, unidad, precioTonelada) {
        var cant = parsearNumero(cantidad);
        var precio = parsearNumero(precioTonelada);
        var tipoUnidad = parsearNumero(unidad);
        if (cant === null || precio === null || cant <= 0 || precio <= 0) return null;
        if (tipoUnidad !== 1 && tipoUnidad !== 2) return null;
        var toneladas = tipoUnidad === 2 ? cant / 1000 : cant;
        return Math.round(toneladas * precio * 100) / 100;
    }

    function formatearCantidadVenta(cantidad, unidad) {
        var cant = parsearNumero(cantidad);
        if (cant === null) return '-';
        var tipoUnidad = parsearNumero(unidad);
        if (tipoUnidad === 2) {
            return formatearMonto(cant) + ' kg (' + formatearMonto(cant / 1000) + ' tn)';
        }
        return formatearMonto(cant) + ' tn';
    }

    function validarVenta(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];

        var id = parsearIdAlta(entrada.id);
        if (!id.ok) errores.push('El identificador de la venta es inválido.');

        var fecha = limpiarTexto(entrada.fecha);
        if (!fechaIsoValida(fecha)) errores.push('Ingresá una fecha de venta válida.');

        var idCultivo = parsearEnteroPositivo(entrada.idCultivo);
        if (idCultivo === null) errores.push('Seleccioná un cultivo válido.');

        var idLote = null;
        if (limpiarTexto(entrada.idLote) !== '') {
            idLote = parsearEnteroPositivo(entrada.idLote);
            if (idLote === null) errores.push('El lote seleccionado es inválido.');
        }

        var cantidad = parsearNumero(entrada.cantidad);
        if (cantidad === null || cantidad <= 0) errores.push('La cantidad de la venta debe ser mayor a cero.');

        var unidad = parsearNumero(entrada.unidad);
        if (unidad !== 1 && unidad !== 2) errores.push('Seleccioná una unidad válida (toneladas o kilogramos).');

        var precio = parsearNumero(entrada.precioTonelada);
        if (precio === null || precio <= 0) errores.push('El precio por tonelada debe ser mayor a cero.');

        if (typeof entrada.esDolar !== 'boolean') {
            errores.push('Indicá la moneda de la venta (ARS o USD).');
        }

        var comprador = limpiarTexto(entrada.comprador);
        if (comprador.length > 200) errores.push('El comprador no puede superar los 200 caracteres.');

        var observacion = limpiarTexto(entrada.observacion);
        if (observacion.length > 500) errores.push('La observación no puede superar los 500 caracteres.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: id.valor,
                fecha: fecha,
                idCultivo: idCultivo,
                idLote: idLote,
                cantidad: cantidad,
                unidad: unidad,
                precioTonelada: precio,
                esDolar: entrada.esDolar,
                comprador: comprador || null,
                observacion: observacion || null
            }
        };
    }

    function validarAnulacion(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];
        var id = parsearEnteroPositivo(entrada.id);
        if (id === null) errores.push('La venta seleccionada es inválida.');
        var motivo = limpiarTexto(entrada.motivo);
        if (!motivo) errores.push('El motivo de anulación es obligatorio.');
        else if (motivo.length > 300) errores.push('El motivo de anulación no puede superar los 300 caracteres.');
        if (errores.length > 0) return { valido: false, errores: errores, payload: null };
        return { valido: true, errores: [], payload: { id: id, motivo: motivo } };
    }

    var core = {
        parsearNumero: parsearNumero,
        formatearMonto: formatearMonto,
        formatearARS: formatearARS,
        formatearUSD: formatearUSD,
        formatearPorcentaje: formatearPorcentaje,
        formatearFecha: formatearFecha,
        calcularTotalVenta: calcularTotalVenta,
        formatearCantidadVenta: formatearCantidadVenta,
        validarVenta: validarVenta,
        validarAnulacion: validarAnulacion
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tabla = null;
    var ventas = [];
    var ventasPorId = {};
    var cultivos = [];
    var lotes = [];
    var puedeEditar = false;
    var idCampaniaActiva = '';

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
        tabla = $('#tblVentas').DataTable({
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
                    data: 'cultivoNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'loteNombre',
                    render: function (data, type) { return renderTexto(data, type); }
                },
                {
                    data: 'cantidad',
                    className: 'text-end',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        return escapeHtml(formatearCantidadVenta(data, row ? row.unidad : null));
                    }
                },
                {
                    data: 'precioTonelada',
                    className: 'text-end',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        return escapeHtml(row && row.esDolar ? formatearUSD(data) : formatearARS(data));
                    }
                },
                {
                    data: 'monedaCodigo',
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        var codigo = data || (row && row.esDolar ? 'USD' : 'ARS');
                        return '<span class="badge bg-info text-dark">' + escapeHtml(codigo) + '</span>';
                    }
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
                    data: 'anulada',
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return data ? 1 : 0;
                        if (data) {
                            var titulo = row && row.motivoAnulacion
                                ? ' title="Motivo: ' + escapeHtml(row.motivoAnulacion) + '"'
                                : '';
                            return '<span class="badge bg-danger"' + titulo + '>Anulada</span>';
                        }
                        return '<span class="badge bg-success">Confirmada</span>';
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        if (!puedeEditar || (row && row.anulada)) {
                            return '<span class="text-muted small">' + (row && row.anulada ? 'Anulada' : 'Solo lectura') + '</span>';
                        }
                        var id = escapeHtml(data);
                        return '<div class="btn-group btn-group-sm">'
                            + '<button type="button" class="btn btn-outline-primary btn-editar-venta" title="Editar" data-id="' + id + '"><i class="ph ph-pencil"></i></button>'
                            + '<button type="button" class="btn btn-outline-danger btn-anular-venta" title="Anular" data-id="' + id + '"><i class="ph ph-prohibit"></i></button>'
                            + '</div>';
                    }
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
        if (mensaje) $el.text(mensaje).removeClass('d-none');
        else $el.addClass('d-none').text('');
    }

    function cargarVentas() {
        mostrarErrorInline('#ventasError', '');
        $.ajax({
            url: '/VentaGrano/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    ventas = Array.isArray(response.listObject) ? response.listObject : [];
                    ventasPorId = {};
                    ventas.forEach(function (venta) {
                        ventasPorId[String(venta.id)] = venta;
                    });
                    if (tabla) {
                        tabla.clear();
                        tabla.rows.add(ventas);
                        tabla.draw();
                    }
                    cargarResumen();
                } else {
                    mostrarErrorInline('#ventasError', (response && response.message) || 'No se pudieron cargar las ventas.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#ventasError', mensajeError(xhr, 'No se pudieron cargar las ventas.'));
            }
        });
    }

    function agregarFilaResumen($tbody, valores, vacioTexto, colspan) {
        $tbody.empty();
        if (!valores || valores.length === 0) {
            $tbody.append($('<tr>').append($('<td colspan="' + colspan + '" class="text-center text-muted small">').text(vacioTexto)));
            return;
        }
        valores.forEach(function (valoresFila) {
            var $tr = $('<tr>');
            valoresFila.forEach(function (valor, indice) {
                var $td = $('<td>');
                if (indice > 0) $td.addClass('text-end');
                $td.text(valor);
                $tr.append($td);
            });
            $tbody.append($tr);
        });
    }

    function cargarResumen() {
        $.ajax({
            url: '/VentaGrano/Resumen',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || !response.success || !response.object) {
                    mostrarErrorInline('#resumenVentasError', (response && response.message) || 'No se pudo obtener el resumen de ventas.');
                    $('#resumenVentasContenido').addClass('d-none');
                    return;
                }
                var resumen = response.object;
                mostrarErrorInline('#resumenVentasError', '');
                $('#resumenVentasContenido').removeClass('d-none');
                $('#resumenCantidadVentas').text(String(resumen.cantidadVentas || 0));
                $('#resumenToneladas').text(formatearMonto(resumen.toneladasVendidas));
                $('#resumenIngresoARS').text(formatearARS(resumen.ingresoTotalARS));
                $('#resumenIngresoUSD').text(formatearUSD(resumen.ingresoTotalUSD));

                var filasCultivo = (resumen.porCultivo || []).map(function (item) {
                    return [
                        item.cultivo || '-',
                        formatearMonto(item.toneladas),
                        formatearARS(item.precioPromedioARS),
                        formatearARS(item.totalARS),
                        formatearUSD(item.totalUSD)
                    ];
                });
                agregarFilaResumen($('#tbodyResumenCultivo'), filasCultivo, 'Sin ventas confirmadas por cultivo.', 5);

                var filasLote = (resumen.porLote || []).map(function (item) {
                    return [
                        item.lote || '-',
                        formatearMonto(item.toneladas),
                        formatearARS(item.totalARS),
                        formatearUSD(item.totalUSD)
                    ];
                });
                agregarFilaResumen($('#tbodyResumenLote'), filasLote, 'Sin ventas confirmadas por lote.', 4);
            },
            error: function (xhr) {
                mostrarErrorInline('#resumenVentasError', mensajeError(xhr, 'No se pudo obtener el resumen de ventas.'));
                $('#resumenVentasContenido').addClass('d-none');
            }
        });
    }

    function asegurarOpcion($select, valor, texto) {
        if (!$select || !$select.length) return;
        if (valor === null || valor === undefined || valor === '') return;
        var clave = String(valor);
        var existe = $select.find('option').filter(function () {
            return String($(this).val()) === clave;
        }).length > 0;
        if (!existe) {
            $select.append($('<option>').val(clave).text(texto || ('#' + clave)));
        }
    }

    function poblarCultivos(valorSeleccionado, nombreSeleccionado) {
        var $select = $('#ventaCultivo');
        if (!$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Seleccione un cultivo...'));
        cultivos.forEach(function (cultivo) {
            $select.append($('<option>').val(String(cultivo.id)).text(String(cultivo.nombre || '')));
        });
        asegurarOpcion($select, actual, nombreSeleccionado);
        if (actual) $select.val(String(actual));
    }

    function poblarLotes(valorSeleccionado, nombreSeleccionado) {
        var $select = $('#ventaLote');
        if (!$select.length) return;
        var actual = valorSeleccionado !== undefined && valorSeleccionado !== null ? String(valorSeleccionado) : $select.val();
        $select.empty();
        $select.append($('<option>').val('').text('Sin lote'));
        lotes.forEach(function (lote) {
            if (!idCampaniaActiva || String(lote.idCampania) !== String(idCampaniaActiva)) return;
            $select.append($('<option>').val(String(lote.id)).text(String(lote.nombre || '')));
        });
        asegurarOpcion($select, actual, nombreSeleccionado);
        if (actual) $select.val(String(actual));
    }

    function cargarCatalogos() {
        var pendientes = 2;
        var errores = [];
        function finalizar() {
            pendientes--;
            if (pendientes === 0) {
                mostrarErrorInline('#catalogoVentaError', errores.length > 0 ? errores.join(' ') : '');
            }
        }

        $.ajax({
            url: '/Cultivo/GetVisible',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    cultivos = Array.isArray(response.listObject) ? response.listObject : [];
                    poblarCultivos($('#ventaCultivo').val(), $('#ventaCultivo option:selected').text());
                } else {
                    errores.push((response && response.message) || 'No se pudieron cargar los cultivos.');
                }
            },
            error: function (xhr) {
                errores.push(mensajeError(xhr, 'No se pudieron cargar los cultivos.'));
            },
            complete: finalizar
        });

        $.ajax({
            url: '/Lote/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    lotes = Array.isArray(response.listObject) ? response.listObject : [];
                    poblarLotes($('#ventaLote').val(), $('#ventaLote option:selected').text());
                } else {
                    errores.push((response && response.message) || 'No se pudieron cargar los lotes.');
                }
            },
            error: function (xhr) {
                errores.push(mensajeError(xhr, 'No se pudieron cargar los lotes.'));
            },
            complete: finalizar
        });
    }

    function actualizarTotalEstimado() {
        var total = calcularTotalVenta($('#ventaCantidad').val(), $('#ventaUnidad').val(), $('#ventaPrecioTonelada').val());
        if (total === null) {
            $('#ventaTotalEstimado').text('-');
            return;
        }
        var esDolar = $('#ventaMoneda').val() === 'USD';
        $('#ventaTotalEstimado').text(esDolar ? formatearUSD(total) : formatearARS(total));
    }

    function limpiarMensajesVenta() {
        mostrarErrorInline('#precioMercadoError', '');
        $('#precioMercadoAyuda').removeClass('text-danger').addClass('text-muted')
            .text('Consultá una referencia de mercado desde el backend (granos.ar) y verificá el precio real.');
    }

    function abrirAlta() {
        var form = document.getElementById('formVenta');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#ventaId').val('');
        $('#modalVentaLabel').text('Nueva venta de grano');
        $('#btnGuardarVenta').text('Guardar');
        $('#ventaFecha').val(hoyIso());
        $('#ventaUnidad').val('1');
        $('#ventaMoneda').val('ARS');
        $('#ventaComprador').val('');
        $('#ventaObservacion').val('');
        poblarCultivos('', null);
        poblarLotes('', null);
        limpiarMensajesVenta();
        actualizarTotalEstimado();
        mostrarModal('modalVenta');
    }

    function abrirEdicion(id) {
        var venta = ventasPorId[String(id)];
        if (!venta) {
            mostrarError('No se encontró la venta seleccionada.');
            return;
        }
        if (venta.anulada) {
            mostrarError('La venta está anulada y no se puede editar.');
            return;
        }
        var form = document.getElementById('formVenta');
        if (form) form.classList.remove('was-validated');
        $('#ventaId').val(String(venta.id));
        $('#modalVentaLabel').text('Editar venta de grano');
        $('#btnGuardarVenta').text('Guardar cambios');
        $('#ventaFecha').val(String(venta.fecha || '').slice(0, 10));
        poblarCultivos(venta.idCultivo, venta.cultivoNombre);
        poblarLotes(venta.idLote ? venta.idLote : '', venta.loteNombre);
        $('#ventaCantidad').val(venta.cantidad === null || venta.cantidad === undefined ? '' : String(venta.cantidad));
        $('#ventaUnidad').val(String(venta.unidad || 1));
        $('#ventaPrecioTonelada').val(venta.precioTonelada === null || venta.precioTonelada === undefined ? '' : String(venta.precioTonelada));
        $('#ventaMoneda').val(venta.esDolar || venta.monedaCodigo === 'USD' ? 'USD' : 'ARS');
        $('#ventaComprador').val(venta.comprador || '');
        $('#ventaObservacion').val(venta.observacion || '');
        limpiarMensajesVenta();
        actualizarTotalEstimado();
        mostrarModal('modalVenta');
    }

    function guardarVenta() {
        var form = document.getElementById('formVenta');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios de la venta de grano.');
            return;
        }

        var armado = core.validarVenta({
            id: $('#ventaId').val(),
            fecha: $('#ventaFecha').val(),
            idCultivo: $('#ventaCultivo').val(),
            idLote: $('#ventaLote').val(),
            cantidad: $('#ventaCantidad').val(),
            unidad: $('#ventaUnidad').val(),
            precioTonelada: $('#ventaPrecioTonelada').val(),
            esDolar: $('#ventaMoneda').val() === 'USD',
            comprador: $('#ventaComprador').val(),
            observacion: $('#ventaObservacion').val()
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var esEdicion = armado.payload.id > 0;
        var $btn = $('#btnGuardarVenta');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Guardando venta de grano...');

        $.ajax({
            url: esEdicion ? '/VentaGrano/Update' : '/VentaGrano/Create',
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Venta de grano guardada correctamente.');
                    cerrarModal('modalVenta');
                    cargarVentas();
                } else {
                    mostrarError((response && response.message) || 'No se pudo guardar la venta de grano.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo guardar la venta de grano.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function usarPrecioMercado() {
        var idCultivo = $('#ventaCultivo').val();
        if (!idCultivo) {
            mostrarError('Seleccioná un cultivo para consultar el precio de mercado.');
            return;
        }
        var nombreCultivo = String($('#ventaCultivo option:selected').text() || '').trim();
        var $btn = $('#btnUsarPrecioMercado');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        $('#btnUsarPrecioMercadoTexto').text('Consultando...');
        mostrarErrorInline('#precioMercadoError', '');

        $.ajax({
            url: '/PrecioMercado/Referencia',
            type: 'GET',
            dataType: 'json',
            data: { cultivo: nombreCultivo },
            success: function (response) {
                if (!response || !response.success || !response.object) {
                    var mensaje = (response && response.message) || 'No se pudo obtener el precio de mercado.';
                    mostrarErrorInline('#precioMercadoError', mensaje);
                    mostrarError(mensaje);
                    return;
                }
                var referencia = response.object;
                var esDolar = $('#ventaMoneda').val() === 'USD';
                var precio = esDolar ? referencia.precioUsdTn : referencia.precioArsTn;
                var numero = parsearNumero(precio);
                if (numero === null || numero <= 0) {
                    var sinPrecio = 'No hay precio de mercado en la moneda seleccionada para el cultivo.';
                    mostrarErrorInline('#precioMercadoError', sinPrecio);
                    mostrarError(sinPrecio);
                    return;
                }
                $('#ventaPrecioTonelada').val(String(numero));
                var texto = 'Referencia de mercado (' + (referencia.nombre || nombreCultivo) + '): '
                    + (esDolar ? formatearUSD(numero) : formatearARS(numero)) + ' por tonelada';
                if (referencia.variacionPct !== null && referencia.variacionPct !== undefined) {
                    texto += ' · variación ' + formatearPorcentaje(referencia.variacionPct);
                }
                texto += '. Es una referencia editable; verificá el precio real de la venta.';
                $('#precioMercadoAyuda').removeClass('text-danger').addClass('text-muted').text(texto);
                actualizarTotalEstimado();
            },
            error: function (xhr) {
                var mensaje = mensajeError(xhr, 'No se pudo obtener el precio de mercado.');
                mostrarErrorInline('#precioMercadoError', mensaje);
                mostrarError(mensaje);
            },
            complete: function () {
                $btn.prop('disabled', false);
                $('#btnUsarPrecioMercadoTexto').text('Usar precio de mercado');
            }
        });
    }

    function abrirAnulacion(id) {
        var venta = ventasPorId[String(id)];
        if (!venta) {
            mostrarError('No se encontró la venta seleccionada.');
            return;
        }
        if (venta.anulada) {
            mostrarError('La venta ya está anulada.');
            return;
        }
        var form = document.getElementById('formAnularVenta');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#anularVentaId').val(String(venta.id));
        $('#anularVentaDetalle').text(
            'Venta del ' + formatearFecha(venta.fecha) + ' · ' + (venta.cultivoNombre || 'Sin cultivo')
            + ' · ' + formatearCantidadVenta(venta.cantidad, venta.unidad)
            + ' · ' + (venta.esDolar ? formatearUSD(venta.totalUSD) : formatearARS(venta.totalARS))
        );
        $('#anularVentaMotivo').val('');
        mostrarModal('modalAnularVenta');
    }

    function confirmarAnulacion() {
        var form = document.getElementById('formAnularVenta');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Ingresá el motivo de anulación (hasta 300 caracteres).');
            return;
        }
        var armado = core.validarAnulacion({
            id: $('#anularVentaId').val(),
            motivo: $('#anularVentaMotivo').val()
        });
        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var $btn = $('#btnConfirmarAnularVenta');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Anulando venta de grano...');

        $.ajax({
            url: '/VentaGrano/Anular',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Venta de grano anulada correctamente.');
                    cerrarModal('modalAnularVenta');
                    cargarVentas();
                } else {
                    mostrarError((response && response.message) || 'No se pudo anular la venta de grano.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo anular la venta de grano.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    $(document).ready(function () {
        puedeEditar = String($('#ventaGranoApp').attr('data-puede-editar') || '') === 'true';
        idCampaniaActiva = String($('#ventaGranoApp').attr('data-campania-id') || '');
        if (!puedeEditar) {
            $('.solo-admin').addClass('d-none');
        }

        inicializarTabla();
        cargarCatalogos();
        cargarVentas();

        $('#btnNuevaVenta').on('click', abrirAlta);
        $('#formVenta').on('submit', function (evento) {
            evento.preventDefault();
            guardarVenta();
        });
        $('#formVenta').on('input change', '#ventaCantidad, #ventaUnidad, #ventaPrecioTonelada, #ventaMoneda', actualizarTotalEstimado);
        $('#btnUsarPrecioMercado').on('click', usarPrecioMercado);
        $('#tblVentas tbody').on('click', '.btn-editar-venta', function () {
            abrirEdicion($(this).attr('data-id'));
        });
        $('#tblVentas tbody').on('click', '.btn-anular-venta', function () {
            abrirAnulacion($(this).attr('data-id'));
        });
        $('#formAnularVenta').on('submit', function (evento) {
            evento.preventDefault();
            confirmarAnulacion();
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
