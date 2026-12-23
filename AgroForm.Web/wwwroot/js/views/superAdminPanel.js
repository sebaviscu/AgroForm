/*
 * Panel SuperAdmin: dashboard, clientes/licencias, altas nuevas, riesgo,
 * métricas, pagos/suscripciones de Mercado Pago, eventos webhook, ficha de
 * licencia con notas internas y acciones de soporte.
 * Usa jQuery $.ajax, DataTables, Bootstrap 5, SweetAlert y los helpers de site.js.
 * Todo dato del servidor se escapa con escapeHtml o se inserta con .text().
 */
(function (window, document, $) {
    'use strict';

    var tablas = {};
    var planesCache = null;
    var fichaActualId = null;
    var fichaActual = null;

    var IDIOMA_TABLAS = {
        emptyTable: 'Sin datos para mostrar.',
        zeroRecords: 'No se encontraron resultados.',
        info: 'Mostrando _START_ a _END_ de _TOTAL_ registros',
        infoEmpty: 'Mostrando 0 registros',
        infoFiltered: '(filtrado de _MAX_ registros)',
        lengthMenu: 'Mostrar _MENU_ registros',
        search: 'Buscar:',
        paginate: {
            first: 'Primero',
            last: 'Último',
            next: 'Siguiente',
            previous: 'Anterior'
        }
    };

    function esc(valor) {
        if (typeof escapeHtml === 'function') {
            return escapeHtml(valor);
        }
        return String(valor === null || valor === undefined ? '' : valor)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;')
            .replace(/`/g, '&#96;');
    }

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function cabecerasCsrf() {
        var token = obtenerTokenCsrf();
        return token ? { 'X-CSRF-TOKEN': token } : {};
    }

    function enteroPositivo(valor) {
        var texto = String(valor === null || valor === undefined ? '' : valor).trim();
        if (!/^\d+$/.test(texto)) {
            return null;
        }
        var numero = parseInt(texto, 10);
        return numero > 0 ? numero : null;
    }

    function textoOguion(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        return String(valor);
    }

    function valorTexto(selector) {
        return String($(selector).val() || '').trim();
    }

    function asignarTexto(selector, valor) {
        $(selector).text(textoOguion(valor));
    }

    function mensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return porDefecto;
    }

    function formatearFecha(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        var texto = String(valor);
        var partes = /^(\d{4})-(\d{2})-(\d{2})/.exec(texto);
        if (partes) {
            return partes[3] + '/' + partes[2] + '/' + partes[1];
        }
        var fecha = new Date(texto);
        if (isNaN(fecha.getTime())) {
            return texto;
        }
        function dos(n) { return n < 10 ? '0' + n : String(n); }
        return dos(fecha.getDate()) + '/' + dos(fecha.getMonth() + 1) + '/' + fecha.getFullYear();
    }

    function formatearFechaHora(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        var texto = String(valor);
        var partes = /^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})/.exec(texto);
        if (partes) {
            return partes[3] + '/' + partes[2] + '/' + partes[1] + ' ' + partes[4] + ':' + partes[5];
        }
        return formatearFecha(valor);
    }

    function formatearMoneda(valor, moneda) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        var numero = Number(valor);
        if (!isFinite(numero)) {
            return '—';
        }
        var simbolo = String(moneda || '').toUpperCase() === 'USD' ? 'US$ ' : '$ ';
        return simbolo + numero.toLocaleString('es-AR', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }

    function formatearNumero(valor, decimales) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        var numero = Number(valor);
        if (!isFinite(numero)) {
            return '—';
        }
        return numero.toLocaleString('es-AR', {
            minimumFractionDigits: 0,
            maximumFractionDigits: decimales === undefined ? 2 : decimales
        });
    }

    function formatearPorcentaje(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '—';
        }
        var numero = Number(valor);
        if (!isFinite(numero)) {
            return '—';
        }
        return numero.toLocaleString('es-AR', { maximumFractionDigits: 1 }) + ' %';
    }

    function etiquetaEstadoSuscripcion(estado) {
        var texto = String(estado || '').trim();
        if (!texto) {
            return 'Sin suscripción';
        }
        var etiquetas = {
            authorized: 'Autorizada',
            pending: 'Pendiente',
            paused: 'Pausada',
            cancelled: 'Cancelada',
            expired: 'Vencida',
            approved: 'Aprobado',
            rejected: 'Rechazado',
            refunded: 'Reembolsado'
        };
        return etiquetas[texto.toLowerCase()] || texto;
    }

    function claseEstadoSuscripcion(estado) {
        var texto = String(estado || '').trim().toLowerCase();
        if (texto === 'authorized' || texto === 'approved') return 'bg-success';
        if (texto === 'pending' || texto === 'paused') return 'bg-warning text-dark';
        if (texto === 'cancelled' || texto === 'expired' || texto === 'rejected') return 'bg-danger';
        return 'bg-secondary';
    }

    function badgeEstadoSuscripcion(estado) {
        return '<span class="badge ' + claseEstadoSuscripcion(estado) + '">'
            + esc(etiquetaEstadoSuscripcion(estado)) + '</span>';
    }

    function claseRiesgo(nivel) {
        var texto = String(nivel || '').trim().toLowerCase();
        if (texto === 'alto') return 'bg-danger';
        if (texto === 'medio') return 'bg-warning text-dark';
        return 'bg-success';
    }

    function badgeRiesgo(nivel) {
        return '<span class="badge ' + claseRiesgo(nivel) + '">' + esc(nivel || 'Bajo') + '</span>';
    }

    function badgeWebhook(procesado, error) {
        if (procesado) {
            return '<span class="badge bg-success">Procesado</span>';
        }
        if (error) {
            return '<span class="badge bg-danger">Error</span>';
        }
        return '<span class="badge bg-warning text-dark">Pendiente</span>';
    }

    function mostrarAlertaGlobal(mensaje, tipo) {
        $('#superAdminAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
        mostrarAlertaGlobal(texto, 'danger');
        if (typeof mostrarError === 'function') {
            mostrarError(texto);
        }
    }

    function notificarExito(mensaje) {
        var texto = mensaje || 'Operación completada correctamente.';
        mostrarAlertaGlobal(texto, 'success');
        if (typeof mostrarExito === 'function') {
            mostrarExito(texto);
        }
    }

    function mostrarModal(id) {
        var elemento = document.getElementById(id);
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return;
        }
        window.bootstrap.Modal.getOrCreateInstance(elemento).show();
    }

    function ocultarModal(id) {
        var elemento = document.getElementById(id);
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return;
        }
        window.bootstrap.Modal.getOrCreateInstance(elemento).hide();
    }

    function activarTab(idBoton) {
        var boton = document.getElementById(idBoton);
        if (boton && window.bootstrap && window.bootstrap.Tab) {
            window.bootstrap.Tab.getOrCreateInstance(boton).show();
        }
    }

    function inicializarTabla(selector, columnas, opciones) {
        if (!$.fn || !$.fn.DataTable) {
            return null;
        }
        var config = $.extend({
            language: IDIOMA_TABLAS,
            data: [],
            columns: columnas,
            pageLength: 25,
            order: []
        }, opciones || {});
        var tabla = $(selector).DataTable(config);
        tablas[selector] = tabla;
        return tabla;
    }

    function actualizarTabla(selector, filas) {
        var tabla = tablas[selector];
        if (!tabla) {
            return;
        }
        tabla.clear().rows.add(Array.isArray(filas) ? filas : []).draw();
    }

    function ajustarTablas() {
        for (var selector in tablas) {
            if (Object.prototype.hasOwnProperty.call(tablas, selector) && tablas[selector]) {
                if (typeof tablas[selector].columns === 'function' && tablas[selector].columns.adjust) {
                    tablas[selector].columns.adjust();
                }
            }
        }
    }

    /* ============================ Tablas ============================ */

    function inicializarTablas() {
        inicializarTabla('#tblUsoPorPlan', [
            { data: null, render: function (d, t, row) { return esc(row.planNombre || row.planCodigo || 'Sin plan'); } },
            { data: 'licencias', className: 'text-end', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'promedioCampos', className: 'text-end', render: function (d) { return esc(formatearNumero(d, 2)); } },
            { data: 'promedioHectareas', className: 'text-end', render: function (d) { return esc(formatearNumero(d, 2)); } },
            { data: 'promedioLotes', className: 'text-end', render: function (d) { return esc(formatearNumero(d, 2)); } },
            { data: 'promedioUsuarios', className: 'text-end', render: function (d) { return esc(formatearNumero(d, 2)); } },
            { data: 'promedioCampanias', className: 'text-end', render: function (d) { return esc(formatearNumero(d, 2)); } }
        ]);

        inicializarTabla('#tblClientes', [
            {
                data: null,
                render: function (d, t, row) {
                    return '<div class="fw-semibold">' + esc(row.razonSocial || 'Sin razón social') + '</div>'
                        + '<div class="small text-muted">#' + esc(row.idLicencia) + '</div>';
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var nombre = row.planNombre || row.planCodigo || 'Sin plan';
                    var codigo = row.planCodigo && row.planCodigo !== row.planNombre
                        ? ' <span class="small text-muted">(' + esc(row.planCodigo) + ')</span>'
                        : '';
                    return esc(nombre) + codigo;
                }
            },
            {
                data: 'activo',
                render: function (d) {
                    return d === true
                        ? '<span class="badge bg-success">Activa</span>'
                        : '<span class="badge bg-danger">Suspendida</span>';
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    if (row.esPrueba) {
                        return row.fechaFinPrueba
                            ? '<span class="badge bg-warning text-dark">Prueba hasta ' + esc(formatearFecha(row.fechaFinPrueba)) + '</span>'
                            : '<span class="badge bg-warning text-dark">En prueba</span>';
                    }
                    if (row.fechaFinPrueba) {
                        return '<span class="small text-muted">Fin ' + esc(formatearFecha(row.fechaFinPrueba)) + '</span>';
                    }
                    return '<span class="text-muted">—</span>';
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var html = badgeEstadoSuscripcion(row.estadoSuscripcion);
                    if (row.fechaProximoPago) {
                        html += '<div class="small text-muted">Próx. pago: ' + esc(formatearFecha(row.fechaProximoPago)) + '</div>';
                    }
                    if (row.graciaHasta) {
                        html += '<div class="small text-muted">Gracia: ' + esc(formatearFecha(row.graciaHasta)) + '</div>';
                    }
                    return html;
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var uso = (row.campos || 0) + ' campos · ' + formatearNumero(row.hectareas, 1) + ' ha · '
                        + (row.lotes || 0) + ' lotes · ' + (row.usuarios || 0) + ' usuarios · '
                        + (row.campanias || 0) + ' campañas';
                    return '<span class="small">' + esc(uso) + '</span>';
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var html = badgeRiesgo(row.nivelRiesgo);
                    if (row.motivoRiesgo) {
                        html += '<div class="small text-muted">' + esc(row.motivoRiesgo) + '</div>';
                    }
                    if (row.cantidadNotas > 0) {
                        html += '<div class="small text-muted"><i class="ph ph-note me-1"></i>' + esc(row.cantidadNotas) + ' nota(s)</div>';
                    }
                    return html;
                }
            },
            {
                data: null,
                orderable: false,
                className: 'text-center',
                render: function (d, t, row) {
                    var id = enteroPositivo(row.idLicencia);
                    if (!id) {
                        return '<span class="text-muted">—</span>';
                    }
                    var idPlan = enteroPositivo(row.idPlan) || '';
                    var html = '<div class="d-flex flex-wrap gap-1 justify-content-center">';
                    html += '<button type="button" class="btn btn-sm btn-outline-primary btn-ver-ficha" data-id="' + esc(id)
                        + '" title="Ver ficha"><i class="ph ph-identification-card"></i><span class="visually-hidden">Ver ficha</span></button>';
                    html += '<button type="button" class="btn btn-sm btn-outline-warning btn-extender-prueba" data-id="' + esc(id)
                        + '" title="Extender prueba"><i class="ph ph-timer"></i><span class="visually-hidden">Extender prueba</span></button>';
                    html += '<button type="button" class="btn btn-sm btn-outline-secondary btn-cambiar-plan" data-id="' + esc(id)
                        + '" data-id-plan="' + esc(idPlan) + '" title="Cambiar plan"><i class="ph ph-crown"></i><span class="visually-hidden">Cambiar plan</span></button>';
                    if (row.activo === true) {
                        html += '<button type="button" class="btn btn-sm btn-outline-danger btn-suspender-licencia" data-id="' + esc(id)
                            + '" title="Suspender licencia"><i class="ph ph-prohibit"></i><span class="visually-hidden">Suspender</span></button>';
                    } else {
                        html += '<button type="button" class="btn btn-sm btn-outline-success btn-reactivar-licencia" data-id="' + esc(id)
                            + '" title="Reactivar licencia"><i class="ph ph-play-circle"></i><span class="visually-hidden">Reactivar</span></button>';
                    }
                    html += '<a href="/Suscripcion/Listar?idLicencia=' + encodeURIComponent(String(id))
                        + '" class="btn btn-sm btn-outline-info btn-ver-suscripcion-licencia" data-id-licencia="' + esc(id)
                        + '" title="Ver suscripción" target="_blank" rel="noopener noreferrer"><i class="ph ph-credit-card"></i><span class="visually-hidden">Ver suscripción</span></a>';
                    html += '</div>';
                    return html;
                }
            }
        ], { order: [[0, 'asc']] });

        inicializarTabla('#tblNuevas', [
            {
                data: null,
                render: function (d, t, row) {
                    return '<div class="fw-semibold">' + esc(row.razonSocial || 'Sin razón social') + '</div>'
                        + '<div class="small text-muted">#' + esc(row.idLicencia) + '</div>';
                }
            },
            { data: 'fechaAlta', render: function (d) { return esc(formatearFecha(d)); } },
            { data: 'planNombre', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'etapaActual', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                orderable: false,
                render: function (d, t, row) {
                    var checks = [
                        ['TieneCampo', 'Campo'],
                        ['TieneLotes', 'Lotes'],
                        ['TieneCampania', 'Campaña'],
                        ['TienePrimeraLabor', '1ª labor'],
                        ['TienePrimerPdf', '1er PDF']
                    ];
                    var html = '';
                    for (var i = 0; i < checks.length; i++) {
                        var hecho = row[checks[i][0]] === true;
                        html += '<span class="badge ' + (hecho ? 'bg-success' : 'bg-light text-muted border') + ' me-1 mb-1">'
                            + (hecho ? '<i class="ph ph-check me-1"></i>' : '<i class="ph ph-minus me-1"></i>')
                            + esc(checks[i][1]) + '</span>';
                    }
                    return html;
                }
            },
            {
                data: 'porcentajeActivacion',
                className: 'text-center',
                render: function (d) {
                    var pct = Number(d || 0);
                    var clase = pct >= 80 ? 'bg-success' : (pct >= 40 ? 'bg-warning text-dark' : 'bg-secondary');
                    return '<span class="badge ' + clase + '">' + esc(formatearPorcentaje(pct)) + '</span>';
                }
            }
        ], { order: [[1, 'desc']] });

        inicializarTabla('#tblRiesgo', [
            {
                data: null,
                render: function (d, t, row) {
                    return '<div class="fw-semibold">' + esc(row.razonSocial || 'Sin razón social') + '</div>'
                        + '<div class="small text-muted">#' + esc(row.idLicencia) + '</div>';
                }
            },
            { data: 'planNombre', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'nivelRiesgo', render: function (d) { return badgeRiesgo(d); } },
            { data: 'motivo', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                render: function (d, t, row) {
                    if (!row.esPrueba) return '<span class="text-muted">—</span>';
                    return row.fechaFinPrueba ? esc(formatearFecha(row.fechaFinPrueba)) : 'En prueba';
                }
            },
            { data: 'fechaProximoPago', render: function (d) { return esc(formatearFecha(d)); } },
            { data: 'graciaHasta', render: function (d) { return esc(formatearFecha(d)); } },
            { data: 'estadoSuscripcion', render: function (d) { return badgeEstadoSuscripcion(d); } },
            { data: 'cantidadNotas', className: 'text-center', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                orderable: false,
                className: 'text-center',
                render: function (d, t, row) {
                    var id = enteroPositivo(row.idLicencia);
                    if (!id) return '<span class="text-muted">—</span>';
                    return '<button type="button" class="btn btn-sm btn-outline-primary btn-ver-ficha" data-id="' + esc(id)
                        + '" title="Ver ficha"><i class="ph ph-identification-card"></i><span class="visually-hidden">Ver ficha</span></button>';
                }
            }
        ], { order: [[2, 'asc']] });

        inicializarTabla('#tblMetricas', [
            { data: 'periodo', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'altas', className: 'text-end', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'bajas', className: 'text-end', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'activos', className: 'text-end', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'cobradoARS', className: 'text-end', render: function (d) { return esc(formatearMoneda(d, 'ARS')); } },
            { data: 'cantidadPagos', className: 'text-end', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'ticketPromedioARS', className: 'text-end', render: function (d) { return esc(formatearMoneda(d, 'ARS')); } },
            { data: 'churnPct', className: 'text-end', render: function (d) { return esc(formatearPorcentaje(d)); } }
        ]);

        inicializarTabla('#tblSuscripciones', [
            { data: 'id', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'idLicencia', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                render: function (d, t, row) {
                    var plan = row.planNombre || row.planCodigo || 'Sin plan';
                    return esc(plan);
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var html = '<div class="small">' + esc(textoOguion(row.preapprovalId)) + '</div>';
                    if (row.externalReference) {
                        html += '<div class="small text-muted text-break">' + esc(row.externalReference) + '</div>';
                    }
                    return html;
                }
            },
            { data: 'estado', render: function (d) { return badgeEstadoSuscripcion(d); } },
            {
                data: null,
                className: 'text-end',
                render: function (d, t, row) { return esc(formatearMoneda(row.monto, row.moneda)); }
            },
            { data: 'fechaProximoPago', render: function (d) { return esc(formatearFecha(d)); } },
            { data: 'graciaHasta', render: function (d) { return esc(formatearFecha(d)); } },
            {
                data: null,
                render: function (d, t, row) {
                    var inicio = formatearFecha(row.fechaInicio);
                    var fin = row.fechaFinPeriodo ? formatearFecha(row.fechaFinPeriodo) : '—';
                    return '<span class="small">' + esc(inicio) + ' al ' + esc(fin) + '</span>';
                }
            },
            {
                data: null,
                orderable: false,
                className: 'text-center',
                render: function (d, t, row) {
                    var idLicencia = enteroPositivo(row.idLicencia);
                    if (!idLicencia) return '<span class="text-muted">—</span>';
                    return '<button type="button" class="btn btn-sm btn-outline-primary btn-ver-ficha" data-id="' + esc(idLicencia)
                        + '" title="Ver ficha"><i class="ph ph-identification-card"></i><span class="visually-hidden">Ver ficha</span></button>';
                }
            }
        ]);

        inicializarTabla('#tblPagos', [
            { data: 'id', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'idLicencia', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                render: function (d, t, row) {
                    if (row.idSuscripcion) return '#' + esc(row.idSuscripcion);
                    return esc(textoOguion(row.preapprovalId));
                }
            },
            { data: 'mpPaymentId', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'estado', render: function (d) { return badgeEstadoSuscripcion(d); } },
            {
                data: null,
                className: 'text-end',
                render: function (d, t, row) { return esc(formatearMoneda(row.importe, row.moneda)); }
            },
            {
                data: null,
                className: 'text-end',
                render: function (d, t, row) { return esc(formatearMoneda(row.neto, row.moneda)); }
            },
            {
                data: null,
                className: 'text-end',
                render: function (d, t, row) { return esc(formatearMoneda(row.comision, row.moneda)); }
            },
            { data: 'fechaPago', render: function (d) { return esc(formatearFecha(d)); } },
            {
                data: null,
                render: function (d, t, row) {
                    var desde = row.periodoDesde ? formatearFecha(row.periodoDesde) : '—';
                    var hasta = row.periodoHasta ? formatearFecha(row.periodoHasta) : '—';
                    return '<span class="small">' + esc(desde) + ' al ' + esc(hasta) + '</span>';
                }
            },
            {
                data: null,
                render: function (d, t, row) {
                    var html = '<div class="small text-break">' + esc(textoOguion(row.externalReference)) + '</div>';
                    if (row.motivo) {
                        html += '<div class="small text-muted text-break">' + esc(row.motivo) + '</div>';
                    }
                    return html;
                }
            },
            {
                data: null,
                orderable: false,
                className: 'text-center',
                render: function (d, t, row) {
                    var idSuscripcion = enteroPositivo(row.idSuscripcion) || '';
                    return '<button type="button" class="btn btn-sm btn-outline-primary btn-conciliar-pago"'
                        + ' data-id-suscripcion="' + esc(idSuscripcion) + '"'
                        + ' data-preapproval-id="' + esc(row.preapprovalId || '') + '"'
                        + ' data-mp-payment-id="' + esc(row.mpPaymentId || '') + '"'
                        + ' data-external-reference="' + esc(row.externalReference || '') + '"'
                        + ' title="Conciliar en Mercado Pago"><i class="ph ph-arrows-clockwise me-1"></i>Conciliar</button>';
                }
            }
        ]);

        inicializarTabla('#tblEventosWebhook', [
            { data: 'id', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'tipo', render: function (d) { return esc(textoOguion(d)); } },
            { data: 'resourceId', render: function (d) { return esc(textoOguion(d)); } },
            {
                data: null,
                render: function (d, t, row) { return badgeWebhook(row.procesado === true, row.error); }
            },
            {
                data: 'error',
                render: function (d) {
                    return d ? '<span class="small text-danger text-break">' + esc(d) + '</span>' : '<span class="text-muted">—</span>';
                }
            },
            { data: 'fechaRecepcion', render: function (d) { return esc(formatearFechaHora(d)); } },
            { data: 'fechaProcesamiento', render: function (d) { return esc(formatearFechaHora(d)); } }
        ], { order: [[0, 'desc']] });
    }

    /* ============================ Carga de datos ============================ */

    function paramsLimpios(obj) {
        var salida = {};
        for (var clave in obj) {
            if (!Object.prototype.hasOwnProperty.call(obj, clave)) continue;
            var valor = obj[clave];
            if (valor !== null && valor !== undefined && String(valor).trim() !== '') {
                salida[clave] = valor;
            }
        }
        return salida;
    }

    function cargarResumen() {
        $.ajax({
            url: '/SuperAdminPanel/Dashboard',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || response.success !== true || !response.object) {
                    notificarError(response && response.message ? response.message : 'No se pudo obtener el dashboard.');
                    return;
                }
                var d = response.object;
                asignarTexto('#kpiLicenciasActivas', d.licenciasActivas);
                asignarTexto('#kpiLicenciasGratuitas', d.licenciasGratuitas);
                asignarTexto('#kpiLicenciasPremium', d.licenciasPremium);
                asignarTexto('#kpiLicenciasAsesorEmpresa', d.licenciasAsesorEmpresa);
                asignarTexto('#kpiPruebasPorVencer', d.licenciasPruebaPorVencer);
                asignarTexto('#kpiLicenciasSuspendidas', d.licenciasSuspendidas);
                asignarTexto('#kpiSuscripcionesActivas', d.suscripcionesActivas);
                asignarTexto('#kpiSuscripcionesEnGracia', d.suscripcionesEnGracia);
                asignarTexto('#kpiSuscripcionesCanceladas', d.suscripcionesCanceladas);
                asignarTexto('#kpiPagosAConciliar', d.pagosAConciliar);
                asignarTexto('#kpiAltasRecientes', d.altasRecientes);
                asignarTexto('#kpiIngresosMesARS', formatearMoneda(d.ingresosMesARS, 'ARS'));
                asignarTexto('#kpiMRR', formatearMoneda(d.mrr, 'ARS'));
                actualizarTabla('#tblUsoPorPlan', d.usoPorPlan || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo obtener el dashboard.'));
            }
        });
    }

    function cargarClientes() {
        var params = paramsLimpios({
            estado: valorTexto('#filtroClienteEstado'),
            plan: valorTexto('#filtroClientePlan'),
            riesgo: valorTexto('#filtroClienteRiesgo'),
            texto: valorTexto('#filtroClienteTexto')
        });
        $.ajax({
            url: '/SuperAdminPanel/Clientes',
            type: 'GET',
            dataType: 'json',
            data: params,
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener las licencias.');
                    return;
                }
                actualizarTabla('#tblClientes', response.listObject || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener las licencias.'));
            }
        });
    }

    function cargarNuevas() {
        var dias = enteroPositivo($('#nuevasDias').val()) || 30;
        $.ajax({
            url: '/SuperAdminPanel/Nuevas',
            type: 'GET',
            dataType: 'json',
            data: { dias: dias },
            success: function (response) {
                if (!response || response.success !== true || !response.object) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener las altas recientes.');
                    return;
                }
                var d = response.object;
                asignarTexto('#kpiNuevasTotal', d.totalAltas);
                asignarTexto('#kpiNuevasActivacionPromedio', formatearPorcentaje(d.porcentajeActivacionPromedio));
                actualizarTabla('#tblNuevas', d.licencias || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener las altas recientes.'));
            }
        });
    }

    function cargarRiesgo() {
        $.ajax({
            url: '/SuperAdminPanel/Riesgo',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudo obtener el riesgo de licencias.');
                    return;
                }
                actualizarTabla('#tblRiesgo', response.listObject || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo obtener el riesgo de licencias.'));
            }
        });
    }

    function renderizarGraficoMetricas(serie) {
        var $contenedor = $('#graficoMetricas').empty();
        var lista = Array.isArray(serie) ? serie : [];
        var maximo = 0;
        for (var i = 0; i < lista.length; i++) {
            var monto = Number(lista[i] && lista[i].cobradoARS ? lista[i].cobradoARS : 0);
            if (isFinite(monto) && monto > maximo) {
                maximo = monto;
            }
        }
        if (lista.length === 0 || maximo <= 0) {
            $contenedor.addClass('d-none');
            $('#graficoMetricasVacio').removeClass('d-none');
            return;
        }
        $contenedor.removeClass('d-none');
        $('#graficoMetricasVacio').addClass('d-none');

        for (var j = 0; j < lista.length; j++) {
            var item = lista[j] || {};
            var valor = Number(item.cobradoARS) || 0;
            var porcentaje = maximo > 0 ? Math.max(2, Math.round((valor / maximo) * 100)) : 0;
            var $fila = $('<div class="d-flex align-items-center gap-2">');
            $fila.append($('<div class="small text-muted text-end">').css('min-width', '80px').text(textoOguion(item.periodo)));
            var $progreso = $('<div class="progress flex-grow-1">')
                .attr('role', 'progressbar')
                .attr('aria-valuenow', porcentaje)
                .attr('aria-valuemin', 0)
                .attr('aria-valuemax', 100)
                .css('height', '18px');
            $progreso.append($('<div class="progress-bar bg-success">').css('width', porcentaje + '%'));
            $fila.append($progreso);
            $fila.append($('<div class="small text-nowrap">').css('min-width', '120px').text(formatearMoneda(valor, 'ARS')));
            $contenedor.append($fila);
        }
    }

    function cargarMetricas() {
        var meses = enteroPositivo($('#metricasMeses').val()) || 12;
        $('#btnExportarMetricas').attr('href', '/SuperAdminPanel/ExportarMetricas?meses=' + encodeURIComponent(String(meses)));
        $.ajax({
            url: '/SuperAdminPanel/Metricas',
            type: 'GET',
            dataType: 'json',
            data: { meses: meses },
            success: function (response) {
                if (!response || response.success !== true || !response.object) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener las métricas.');
                    return;
                }
                var serie = Array.isArray(response.object.serie) ? response.object.serie : [];
                actualizarTabla('#tblMetricas', serie);
                renderizarGraficoMetricas(serie);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener las métricas.'));
            }
        });
    }

    function cargarSuscripciones() {
        var idLicencia = enteroPositivo($('#filtroSuscripcionIdLicencia').val());
        var params = paramsLimpios({
            idLicencia: idLicencia || '',
            estado: valorTexto('#filtroSuscripcionEstado'),
            texto: valorTexto('#filtroSuscripcionTexto')
        });
        $.ajax({
            url: '/Suscripcion/Listar',
            type: 'GET',
            dataType: 'json',
            data: params,
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener las suscripciones.');
                    return;
                }
                actualizarTabla('#tblSuscripciones', response.listObject || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener las suscripciones.'));
            }
        });
    }

    function cargarPagos() {
        var idLicencia = enteroPositivo($('#filtroPagoIdLicencia').val());
        var params = paramsLimpios({
            idLicencia: idLicencia || '',
            estado: valorTexto('#filtroPagoEstado'),
            texto: valorTexto('#filtroPagoTexto')
        });
        $.ajax({
            url: '/Suscripcion/Pagos',
            type: 'GET',
            dataType: 'json',
            data: params,
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener los pagos.');
                    return;
                }
                actualizarTabla('#tblPagos', response.listObject || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener los pagos.'));
            }
        });
    }

    function cargarEventos() {
        var params = paramsLimpios({
            estado: valorTexto('#filtroEventoEstado'),
            texto: valorTexto('#filtroEventoTexto')
        });
        $.ajax({
            url: '/SuperAdminPanel/EventosWebhook',
            type: 'GET',
            dataType: 'json',
            data: params,
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudieron obtener los eventos de webhook.');
                    return;
                }
                actualizarTabla('#tblEventosWebhook', response.listObject || []);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron obtener los eventos de webhook.'));
            }
        });
    }

    function cargarTodo() {
        cargarResumen();
        cargarClientes();
        cargarNuevas();
        cargarRiesgo();
        cargarMetricas();
        cargarSuscripciones();
        cargarPagos();
        cargarEventos();
    }

    /* ============================ Ficha de licencia ============================ */

    function limpiarFicha() {
        $('#fichaAlerta').addClass('d-none').text('');
        $('#fichaRazonSocial').text('—');
        $('#fichaFechaAlta').text('');
        $('#fichaEstado').removeClass('bg-success bg-danger').addClass('bg-secondary').text('—');
        $('#fichaContacto').text('—');
        $('#fichaTelefono').text('');
        $('#fichaPlan').text('—');
        $('#fichaEstadoSuscripcion').text('—');
        $('#fichaProximoPago').text('');
        $('#fichaGraciaHasta').text('');
        $('#fichaPrueba').text('—');
        $('#fichaRiesgo').attr('class', 'badge bg-secondary').text('—');
        $('#fichaMotivoRiesgo').text('');
        $('#fichaCampos').text('—');
        $('#fichaHectareas').text('—');
        $('#fichaLotes').text('—');
        $('#fichaUsuarios').text('—');
        $('#fichaCampanias').text('—');
        $('#btnFichaSuspender').addClass('d-none');
        $('#btnFichaReactivar').addClass('d-none');
        $('#fichaPagosBody').empty();
        $('#fichaPagosVacio').removeClass('d-none');
        $('#fichaNotasLista').empty();
        $('#fichaNotasVacia').removeClass('d-none');
        $('#fichaNotaContenido').val('');
        $('#fichaNotaImportante').prop('checked', false);
        $('#fichaAuditoriaLista').empty();
        $('#fichaAuditoriaVacia').removeClass('d-none');
    }

    function mostrarErrorFicha(mensaje) {
        $('#fichaAlerta').removeClass('d-none').text(mensaje || 'No se pudo cargar la ficha.');
    }

    function renderizarNotas(notas) {
        var $contenedor = $('#fichaNotasLista').empty();
        var lista = Array.isArray(notas) ? notas : [];
        $('#fichaNotasVacia').toggleClass('d-none', lista.length > 0);
        for (var i = 0; i < lista.length; i++) {
            var nota = lista[i] || {};
            var $item = $('<div class="border rounded p-2 mb-2 small">');
            var $cabecera = $('<div class="d-flex flex-wrap justify-content-between gap-2 mb-1">');
            var $izq = $('<div>');
            if (nota.importante === true) {
                $izq.append($('<span class="badge bg-danger me-1">').text('Importante'));
            }
            $izq.append($('<span class="text-muted">').text(
                (nota.usuario || 'sistema') + ' · ' + formatearFechaHora(nota.fecha)
            ));
            $cabecera.append($izq);
            $item.append($cabecera);
            $item.append($('<div class="text-break">').text(nota.contenido || ''));
            $contenedor.append($item);
        }
    }

    function renderizarFicha(f) {
        $('#fichaAlerta').addClass('d-none').text('');
        $('#fichaRazonSocial').text(f.razonSocial || 'Sin razón social');
        $('#fichaFechaAlta').text(f.fechaAlta ? 'Alta: ' + formatearFecha(f.fechaAlta) : '');
        $('#fichaEstado')
            .removeClass('bg-success bg-danger bg-secondary')
            .addClass(f.activo === true ? 'bg-success' : 'bg-danger')
            .text(f.activo === true ? 'Activa' : 'Suspendida');
        $('#fichaContacto').text(textoOguion(f.nombreContacto));
        $('#fichaTelefono').text(f.numeroContacto || '');
        var plan = f.planNombre || f.planCodigo || 'Sin plan';
        if (f.planCodigo && f.planCodigo !== f.planNombre) {
            plan += ' (' + f.planCodigo + ')';
        }
        $('#fichaPlan').text(plan);
        $('#fichaEstadoSuscripcion').text(etiquetaEstadoSuscripcion(f.estadoSuscripcion));
        $('#fichaProximoPago').text(f.fechaProximoPago ? 'Próximo pago: ' + formatearFecha(f.fechaProximoPago) : '');
        $('#fichaGraciaHasta').text(f.graciaHasta ? 'Gracia hasta: ' + formatearFecha(f.graciaHasta) : '');
        $('#fichaPrueba').text(f.esPrueba === true
            ? (f.fechaFinPrueba ? 'Prueba hasta ' + formatearFecha(f.fechaFinPrueba) : 'En prueba')
            : 'No está en prueba');
        $('#fichaRiesgo').attr('class', 'badge ' + claseRiesgo(f.nivelRiesgo)).text(f.nivelRiesgo || 'Bajo');
        $('#fichaMotivoRiesgo').text(f.motivoRiesgo ? '· ' + f.motivoRiesgo : '');
        $('#fichaCampos').text(textoOguion(f.campos));
        $('#fichaHectareas').text(formatearNumero(f.hectareas, 1));
        $('#fichaLotes').text(textoOguion(f.lotes));
        $('#fichaUsuarios').text(textoOguion(f.usuarios));
        $('#fichaCampanias').text(textoOguion(f.campanias));
        $('#btnFichaSuspender').toggleClass('d-none', f.activo !== true);
        $('#btnFichaReactivar').toggleClass('d-none', f.activo === true);

        var $tbody = $('#fichaPagosBody').empty();
        var pagos = Array.isArray(f.pagos) ? f.pagos : [];
        $('#fichaPagosVacio').toggleClass('d-none', pagos.length > 0);
        for (var i = 0; i < pagos.length; i++) {
            var pago = pagos[i] || {};
            var $fila = $('<tr>');
            $fila.append($('<td>').text(textoOguion(pago.mpPaymentId)));
            var $estado = $('<td>').append($('<span class="badge ' + claseEstadoSuscripcion(pago.estado) + '">')
                .text(etiquetaEstadoSuscripcion(pago.estado)));
            $fila.append($estado);
            $fila.append($('<td class="text-end">').text(formatearMoneda(pago.importe, pago.moneda)));
            $fila.append($('<td>').text(formatearFecha(pago.fechaPago)));
            var periodo = (pago.periodoDesde ? formatearFecha(pago.periodoDesde) : '—')
                + ' al ' + (pago.periodoHasta ? formatearFecha(pago.periodoHasta) : '—');
            $fila.append($('<td>').text(periodo));
            $tbody.append($fila);
        }

        var $auditoria = $('#fichaAuditoriaLista').empty();
        var listaAuditoria = Array.isArray(f.auditoria) ? f.auditoria : [];
        $('#fichaAuditoriaVacia').toggleClass('d-none', listaAuditoria.length > 0);
        for (var j = 0; j < listaAuditoria.length; j++) {
            var item = listaAuditoria[j] || {};
            var $registro = $('<div class="border-bottom py-2 small">');
            $registro.append($('<div class="fw-semibold">').text(item.accion || 'Acción'));
            $registro.append($('<div class="text-muted">').text(
                (item.usuario || 'sistema') + ' · ' + formatearFechaHora(item.fecha)
            ));
            if (item.detalle) {
                $registro.append($('<div class="text-break">').text(item.detalle));
            }
            $auditoria.append($registro);
        }

        if (Array.isArray(f.notas)) {
            renderizarNotas(f.notas);
        }
    }

    function cargarFicha(id) {
        $.ajax({
            url: '/SuperAdminPanel/Ficha/' + encodeURIComponent(String(id)),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (String(fichaActualId) !== String(id)) {
                    return;
                }
                if (!response || response.success !== true || !response.object) {
                    mostrarErrorFicha(response && response.message ? response.message : 'No se pudo cargar la ficha.');
                    notificarError(response && response.message ? response.message : 'No se pudo cargar la ficha.');
                    return;
                }
                fichaActual = response.object;
                renderizarFicha(fichaActual);
            },
            error: function (xhr) {
                if (String(fichaActualId) !== String(id)) {
                    return;
                }
                var mensaje = mensajeError(xhr, 'No se pudo cargar la ficha.');
                mostrarErrorFicha(mensaje);
                notificarError(mensaje);
            }
        });
    }

    function cargarNotasFicha(id) {
        $.ajax({
            url: '/SuperAdminPanel/Notas/' + encodeURIComponent(String(id)),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (String(fichaActualId) !== String(id)) {
                    return;
                }
                if (response && response.success === true) {
                    renderizarNotas(response.listObject || []);
                }
            },
            error: function () {
                // Si falla el refresco de notas se mantiene lo que vino en la ficha.
            }
        });
    }

    function abrirFicha(idValor) {
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        fichaActualId = id;
        fichaActual = null;
        limpiarFicha();
        mostrarModal('modalFicha');
        cargarFicha(id);
        cargarNotasFicha(id);
    }

    /* ============================ Acciones ============================ */

    function refrescarTrasCambio() {
        cargarResumen();
        cargarClientes();
        cargarNuevas();
        cargarRiesgo();
        if (fichaActualId) {
            cargarFicha(fichaActualId);
            cargarNotasFicha(fichaActualId);
        }
    }

    function pedirDiasPrueba() {
        if (!window.Swal || typeof window.Swal.fire !== 'function') {
            return Promise.resolve(null);
        }
        return window.Swal.fire({
            title: 'Extender prueba',
            input: 'number',
            inputLabel: 'Días a extender (1 a 365)',
            inputValue: 30,
            inputAttributes: { min: 1, max: 365, step: 1 },
            showCancelButton: true,
            confirmButtonText: 'Extender',
            cancelButtonText: 'Cancelar',
            confirmButtonColor: '#198754'
        }).then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return null;
            }
            return enteroPositivo(resultado.value) || -1;
        });
    }

    function pedirMotivo(titulo, textoConfirmar) {
        if (!window.Swal || typeof window.Swal.fire !== 'function') {
            return Promise.resolve({ confirmado: true, motivo: '' });
        }
        return window.Swal.fire({
            title: titulo,
            input: 'textarea',
            inputLabel: 'Motivo (opcional)',
            inputPlaceholder: 'Queda registrado en la auditoría de la licencia',
            showCancelButton: true,
            confirmButtonText: textoConfirmar || 'Confirmar',
            cancelButtonText: 'Cancelar',
            confirmButtonColor: '#dc3545'
        }).then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return null;
            }
            return { confirmado: true, motivo: String(resultado.value || '').trim() };
        });
    }

    function ejecutarExtenderPrueba(id, dias) {
        $.ajax({
            url: '/SuperAdminPanel/ExtenderPrueba',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify({ idLicencia: id, dias: dias }),
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudo extender la prueba.');
                    return;
                }
                notificarExito(response.message || 'Prueba extendida correctamente.');
                refrescarTrasCambio();
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo extender la prueba.'));
            }
        });
    }

    function extenderPrueba(idValor) {
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        pedirDiasPrueba().then(function (dias) {
            if (dias === null) {
                return;
            }
            if (dias < 1 || dias > 365) {
                notificarError('Los días de extensión deben estar entre 1 y 365.');
                return;
            }
            ejecutarExtenderPrueba(id, dias);
        });
    }

    function cambiarEstadoLicencia(idValor, suspender) {
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        var titulo = suspender ? 'Suspender licencia' : 'Reactivar licencia';
        pedirMotivo(titulo, suspender ? 'Suspender' : 'Reactivar').then(function (resultado) {
            if (!resultado || !resultado.confirmado) {
                return;
            }
            $.ajax({
                url: suspender ? '/SuperAdminPanel/Suspender' : '/SuperAdminPanel/Reactivar',
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                headers: cabecerasCsrf(),
                data: JSON.stringify({ idLicencia: id, motivo: resultado.motivo || null }),
                success: function (response) {
                    if (!response || response.success !== true) {
                        notificarError(response && response.message
                            ? response.message
                            : (suspender ? 'No se pudo suspender la licencia.' : 'No se pudo reactivar la licencia.'));
                        return;
                    }
                    notificarExito(response.message || (suspender
                        ? 'Licencia suspendida correctamente.'
                        : 'Licencia reactivada correctamente.'));
                    refrescarTrasCambio();
                },
                error: function (xhr) {
                    notificarError(mensajeError(xhr, suspender
                        ? 'No se pudo suspender la licencia.'
                        : 'No se pudo reactivar la licencia.'));
                }
            });
        });
    }

    function suspenderLicencia(idValor) {
        cambiarEstadoLicencia(idValor, true);
    }

    function reactivarLicencia(idValor) {
        cambiarEstadoLicencia(idValor, false);
    }

    function obtenerPlanes() {
        if (planesCache) {
            return Promise.resolve(planesCache);
        }
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: '/Plan/GetAll',
                type: 'GET',
                dataType: 'json',
                success: function (response) {
                    if (response && response.success === true && Array.isArray(response.listObject)) {
                        planesCache = response.listObject;
                        resolve(planesCache);
                    } else {
                        reject(new Error(response && response.message
                            ? response.message
                            : 'No se pudieron obtener los planes.'));
                    }
                },
                error: function (xhr) {
                    reject(new Error(mensajeError(xhr, 'No se pudieron obtener los planes.')));
                }
            });
        });
    }

    function cambiarPlan(idValor, idPlanActualValor) {
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        var idPlanActual = enteroPositivo(idPlanActualValor) || '';

        $('#cambiarPlanIdLicencia').val(String(id));
        $('#cambiarPlanTexto').text('Licencia #' + id + '. Elegí el nuevo plan comercial.');
        $('#cambiarPlanSelect').empty().append($('<option>').val('').text('Cargando planes...'));
        mostrarModal('modalCambiarPlan');

        obtenerPlanes().then(function (planes) {
            var $select = $('#cambiarPlanSelect').empty();
            $select.append($('<option>').val('').text('Seleccioná un plan...'));
            for (var i = 0; i < planes.length; i++) {
                var plan = planes[i] || {};
                var planId = enteroPositivo(plan.id);
                if (!planId) continue;
                var etiqueta = (plan.nombre || plan.codigo || ('Plan ' + planId));
                if (plan.precioMensual !== undefined && plan.precioMensual !== null) {
                    etiqueta += ' — ' + formatearMoneda(plan.precioMensual, 'ARS') + '/mes';
                }
                if (plan.activo === false) {
                    etiqueta += ' (inactivo)';
                }
                $select.append($('<option>').val(String(planId)).text(etiqueta));
            }
            if (idPlanActual) {
                $select.val(String(idPlanActual));
            }
        }).catch(function (error) {
            $('#cambiarPlanSelect').empty().append($('<option>').val('').text('No se pudieron cargar los planes'));
            notificarError(error && error.message ? error.message : 'No se pudieron obtener los planes.');
        });
    }

    function guardarCambioPlan() {
        var idLicencia = enteroPositivo($('#cambiarPlanIdLicencia').val());
        var idPlan = enteroPositivo($('#cambiarPlanSelect').val());
        if (!idLicencia) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        if (!idPlan) {
            notificarError('Seleccioná un plan.');
            return;
        }
        $('#btnConfirmarCambiarPlan').prop('disabled', true);
        $.ajax({
            url: '/Plan/CambiarPlan',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify({ idLicencia: idLicencia, idPlan: idPlan }),
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudo cambiar el plan.');
                    return;
                }
                ocultarModal('modalCambiarPlan');
                notificarExito(response.message || 'Plan de la licencia actualizado correctamente.');
                refrescarTrasCambio();
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo cambiar el plan de la licencia.'));
            },
            complete: function () {
                $('#btnConfirmarCambiarPlan').prop('disabled', false);
            }
        });
    }

    function abrirConciliar(datos) {
        var datosActuales = datos || {};
        $('#reconciliarIdSuscripcion').val(enteroPositivo(datosActuales.idSuscripcion) || '');
        $('#reconciliarPreapprovalId').val(datosActuales.preapprovalId || '');
        $('#reconciliarMpPaymentId').val(datosActuales.mpPaymentId || '');
        $('#reconciliarExternalReference').val(datosActuales.externalReference || '');
        mostrarModal('modalReconciliar');
    }

    function enviarConciliacion() {
        var idSuscripcionTexto = String($('#reconciliarIdSuscripcion').val() || '').trim();
        var idSuscripcion = null;
        if (idSuscripcionTexto !== '') {
            idSuscripcion = enteroPositivo(idSuscripcionTexto);
            if (!idSuscripcion) {
                notificarError('El ID de suscripción debe ser un entero positivo.');
                return;
            }
        }
        var preapprovalId = valorTexto('#reconciliarPreapprovalId');
        var mpPaymentId = valorTexto('#reconciliarMpPaymentId');
        var externalReference = valorTexto('#reconciliarExternalReference');

        if (!idSuscripcion && !preapprovalId && !mpPaymentId && !externalReference) {
            notificarError('Indicá al menos un identificador para conciliar con Mercado Pago.');
            return;
        }

        var payload = {};
        if (idSuscripcion) payload.idSuscripcion = idSuscripcion;
        if (preapprovalId) payload.preapprovalId = preapprovalId;
        if (mpPaymentId) payload.mpPaymentId = mpPaymentId;
        if (externalReference) payload.externalReference = externalReference;

        $('#btnConfirmarReconciliar').prop('disabled', true);
        $.ajax({
            url: '/Suscripcion/Reconciliar',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify(payload),
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudo conciliar la suscripción.');
                    return;
                }
                ocultarModal('modalReconciliar');
                notificarExito(response.message || 'Suscripción conciliada correctamente.');
                cargarResumen();
                cargarClientes();
                cargarSuscripciones();
                cargarPagos();
                cargarEventos();
                if (fichaActualId) {
                    cargarFicha(fichaActualId);
                }
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo conciliar la suscripción.'));
            },
            complete: function () {
                $('#btnConfirmarReconciliar').prop('disabled', false);
            }
        });
    }

    function verSuscripcionLicencia(idValor) {
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('La licencia indicada no es válida.');
            return;
        }
        $('#filtroSuscripcionIdLicencia').val(String(id));
        $('#filtroPagoIdLicencia').val(String(id));
        $('#filtroSuscripcionEstado').val('');
        $('#filtroPagoEstado').val('');
        $('#filtroSuscripcionTexto').val('');
        $('#filtroPagoTexto').val('');
        activarTab('tabPagos');
        cargarSuscripciones();
        cargarPagos();
    }

    function crearNota() {
        var id = enteroPositivo(fichaActualId);
        if (!id) {
            notificarError('No hay una licencia seleccionada.');
            return;
        }
        var contenido = valorTexto('#fichaNotaContenido');
        if (!contenido) {
            notificarError('Escribí el contenido de la nota.');
            return;
        }
        if (contenido.length > 2000) {
            notificarError('La nota no puede superar los 2000 caracteres.');
            return;
        }
        var importante = $('#fichaNotaImportante').is(':checked') === true;

        $('#btnGuardarNotaFicha').prop('disabled', true);
        $.ajax({
            url: '/SuperAdminPanel/CrearNota',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify({ idLicencia: id, contenido: contenido, importante: importante }),
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message ? response.message : 'No se pudo crear la nota.');
                    return;
                }
                $('#fichaNotaContenido').val('');
                $('#fichaNotaImportante').prop('checked', false);
                notificarExito(response.message || 'Nota creada correctamente.');
                cargarNotasFicha(id);
                cargarFicha(id);
                cargarClientes();
                cargarRiesgo();
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudo crear la nota.'));
            },
            complete: function () {
                $('#btnGuardarNotaFicha').prop('disabled', false);
            }
        });
    }

    /* ============================ Eventos ============================ */

    function inicializarEventos() {
        $('#btnRefrescarPanel').on('click', cargarTodo);

        $('#filtrosClientes').on('submit', function (evento) {
            evento.preventDefault();
            cargarClientes();
        });
        $('#btnLimpiarClientes').on('click', function () {
            $('#filtroClienteEstado').val('');
            $('#filtroClientePlan').val('');
            $('#filtroClienteRiesgo').val('');
            $('#filtroClienteTexto').val('');
            cargarClientes();
        });

        $('#nuevasDias').on('change', cargarNuevas);

        $('#metricasMeses').on('change', cargarMetricas);
        $('#btnRefrescarMetricas').on('click', cargarMetricas);

        $('#filtrosSuscripciones').on('submit', function (evento) {
            evento.preventDefault();
            cargarSuscripciones();
        });
        $('#filtrosPagos').on('submit', function (evento) {
            evento.preventDefault();
            cargarPagos();
        });
        $('#btnAbrirConciliarManual').on('click', function () {
            abrirConciliar({});
        });
        $('#filtrosEventos').on('submit', function (evento) {
            evento.preventDefault();
            cargarEventos();
        });

        $(document).on('click', '.btn-ver-ficha', function (evento) {
            evento.preventDefault();
            abrirFicha($(this).attr('data-id'));
        });
        $(document).on('click', '.btn-extender-prueba', function (evento) {
            evento.preventDefault();
            extenderPrueba($(this).attr('data-id'));
        });
        $(document).on('click', '.btn-suspender-licencia', function (evento) {
            evento.preventDefault();
            suspenderLicencia($(this).attr('data-id'));
        });
        $(document).on('click', '.btn-reactivar-licencia', function (evento) {
            evento.preventDefault();
            reactivarLicencia($(this).attr('data-id'));
        });
        $(document).on('click', '.btn-cambiar-plan', function (evento) {
            evento.preventDefault();
            cambiarPlan($(this).attr('data-id'), $(this).attr('data-id-plan'));
        });
        $(document).on('click', '.btn-ver-suscripcion-licencia', function (evento) {
            evento.preventDefault();
            verSuscripcionLicencia($(this).attr('data-id-licencia'));
        });
        $(document).on('click', '.btn-conciliar-pago', function (evento) {
            evento.preventDefault();
            abrirConciliar({
                idSuscripcion: $(this).attr('data-id-suscripcion'),
                preapprovalId: $(this).attr('data-preapproval-id'),
                mpPaymentId: $(this).attr('data-mp-payment-id'),
                externalReference: $(this).attr('data-external-reference')
            });
        });

        $('#btnFichaExtenderPrueba').on('click', function () {
            extenderPrueba(fichaActualId);
        });
        $('#btnFichaCambiarPlan').on('click', function () {
            cambiarPlan(fichaActualId, fichaActual ? fichaActual.idPlan : '');
        });
        $('#btnFichaSuspender').on('click', function () {
            suspenderLicencia(fichaActualId);
        });
        $('#btnFichaReactivar').on('click', function () {
            reactivarLicencia(fichaActualId);
        });
        $('#formNotaFicha').on('submit', function (evento) {
            evento.preventDefault();
            crearNota();
        });
        $('#formCambiarPlan').on('submit', function (evento) {
            evento.preventDefault();
            guardarCambioPlan();
        });
        $('#formReconciliar').on('submit', function (evento) {
            evento.preventDefault();
            enviarConciliacion();
        });

        $('#superAdminTabs').on('shown.bs.tab', 'button[data-bs-toggle="tab"]', function () {
            ajustarTablas();
        });
    }

    $(document).ready(function () {
        inicializarTablas();
        inicializarEventos();
        cargarTodo();
    });

    window.SuperAdminPanel = {
        cargarTodo: cargarTodo,
        abrirFicha: abrirFicha,
        cargarClientes: cargarClientes,
        cargarNuevas: cargarNuevas,
        cargarMetricas: cargarMetricas,
        cargarPagos: cargarPagos,
        cargarSuscripciones: cargarSuscripciones,
        cargarEventos: cargarEventos
    };
})(window, document, jQuery);
