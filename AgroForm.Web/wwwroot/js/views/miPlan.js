(function (window, document, $) {
    'use strict';

    var estadoActual = null;

    function mostrarAlerta(mensaje) {
        $('#miPlanAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-danger')
            .text(mensaje);
    }

    function formatearMoneda(valor, moneda) {
        var numero = Number(valor || 0);
        var simbolo = moneda === 'USD' ? 'US$ ' : '$ ';
        return simbolo + numero.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatearFecha(valor) {
        if (!valor) return '-';
        var fecha = new Date(valor);
        if (isNaN(fecha.getTime())) return String(valor);
        return fecha.toLocaleDateString('es-AR');
    }

    function descripcionLimites(plan) {
        var partes = [];
        if (plan.maxCampos != null) partes.push(plan.maxCampos + ' campo(s)');
        if (plan.maxHectareas != null) partes.push('hasta ' + plan.maxHectareas + ' ha');
        if (plan.maxLotes != null) partes.push(plan.maxLotes + ' lote(s)');
        if (plan.maxUsuarios != null) partes.push(plan.maxUsuarios + ' usuario(s)');
        if (plan.maxCampanias != null) partes.push(plan.maxCampanias + ' campaña(s)');
        if (partes.length === 0) return 'Sin límites del plan gratuito';
        return partes.join(' · ');
    }

    function renderizarEstado(data) {
        estadoActual = data;
        $('#miPlanLoading').addClass('d-none');
        $('#miPlanContenido').removeClass('d-none');

        $('#miPlanNombre').text(data.planActualNombre || (data.esPlanGratuito ? 'Gratuito' : 'Sin plan asignado'));
        var precio = data.precioMensual != null
            ? formatearMoneda(data.precioMensual) + ' / ' + (data.periodicidadMeses || 1) + ' mes(es)'
            : 'Sin costo mensual';
        $('#miPlanPrecio').text(precio);

        var sus = data.suscripcionActual;
        var estado = sus ? sus.estado : (data.esPlanGratuito ? 'Gratuito' : 'Sin suscripción');
        var badge = $('#miPlanEstado').removeClass('bg-success bg-warning bg-danger bg-secondary');
        if (estado === 'authorized') badge.addClass('bg-success').text('Suscripción activa');
        else if (estado === 'pending') badge.addClass('bg-warning text-dark').text('Pago pendiente');
        else if (estado === 'paused') badge.addClass('bg-warning text-dark').text('Pausada');
        else if (estado === 'cancelled' || estado === 'expired') badge.addClass('bg-danger').text(estado === 'cancelled' ? 'Cancelada' : 'Vencida');
        else badge.addClass('bg-secondary').text(estado || '-');

        $('#miPlanProximoPago').text(sus && sus.fechaProximoPago
            ? 'Próximo pago: ' + formatearFecha(sus.fechaProximoPago)
            : '');

        var resumen = $('#miPlanResumenSuscripcion');
        resumen.empty();
        if (sus) {
            resumen.append(
                '<div class="col-md-4"><div class="border rounded p-3 h-100">' +
                '<div class="small text-muted text-uppercase fw-semibold">Suscripción</div>' +
                '<div class="fw-semibold">' + escapeHtml(sus.preapprovalId || '-') + '</div>' +
                '<div class="small text-muted">' + escapeHtml(formatearMoneda(sus.monto, sus.moneda)) + '</div>' +
                '</div></div>'
            );
            resumen.append(
                '<div class="col-md-4"><div class="border rounded p-3 h-100">' +
                '<div class="small text-muted text-uppercase fw-semibold">Inicio</div>' +
                '<div class="fw-semibold">' + escapeHtml(formatearFecha(sus.fechaInicio)) + '</div>' +
                '</div></div>'
            );
            if (sus.fechaFinPeriodo) {
                resumen.append(
                    '<div class="col-md-4"><div class="border rounded p-3 h-100">' +
                    '<div class="small text-muted text-uppercase fw-semibold">Fin del período</div>' +
                    '<div class="fw-semibold">' + escapeHtml(formatearFecha(sus.fechaFinPeriodo)) + '</div>' +
                    '</div></div>'
                );
            }
        }
        if (data.ultimoPago) {
            resumen.append(
                '<div class="col-md-4"><div class="border rounded p-3 h-100">' +
                '<div class="small text-muted text-uppercase fw-semibold">Último pago</div>' +
                '<div class="fw-semibold">' + escapeHtml(formatearMoneda(data.ultimoPago.importe, data.ultimoPago.moneda)) + '</div>' +
                '<div class="small text-muted">' + escapeHtml(formatearFecha(data.ultimoPago.fechaPago)) + ' · ' + escapeHtml(data.ultimoPago.estado) + '</div>' +
                '</div></div>'
            );
        }

        var estadoSuscripcion = sus ? sus.estado : null;
        var bloqueaNuevasSuscripciones = estadoSuscripcion === 'authorized'
            || estadoSuscripcion === 'pending'
            || estadoSuscripcion === 'paused';
        var puedeGestionar = sus && bloqueaNuevasSuscripciones;
        $('#miPlanAccionesSuscripcion').toggleClass('d-none', !puedeGestionar);
        $('#btnPausarSuscripcion').toggleClass('d-none', !(sus && sus.estado === 'authorized'));
        $('#btnCancelarSuscripcion').toggleClass('d-none', !(sus && bloqueaNuevasSuscripciones));

        var contenedor = $('#miPlanPlanes');
        contenedor.empty();
        (data.planesDisponibles || []).forEach(function (plan) {
            var esActual = data.idPlanActual === plan.id;
            var esGratuito = plan.codigo === 'Gratuito';
            var boton = '';
            if (esActual && bloqueaNuevasSuscripciones) {
                boton = '<span class="badge bg-success">Plan actual</span>';
            } else if (!esGratuito && plan.activo && !bloqueaNuevasSuscripciones) {
                boton = '<button type="button" class="btn btn-primary btn-suscribir-plan" data-plan-id="' + escapeHtml(plan.id) + '" data-plan-nombre="' + escapeHtml(plan.nombre) + '">Suscribirme</button>';
            } else if (esActual) {
                boton = '<span class="badge bg-success">Plan actual</span>';
            } else if (esGratuito) {
                boton = '<span class="text-muted small">Plan base</span>';
            } else if (bloqueaNuevasSuscripciones) {
                boton = '<span class="text-muted small">Gestioná tu suscripción actual</span>';
            }
            contenedor.append(
                '<div class="col-md-4"><div class="card h-100 shadow-sm' + (esActual ? ' border-success' : '') + '">' +
                '<div class="card-body d-flex flex-column">' +
                '<h3 class="h5 fw-bold">' + escapeHtml(plan.nombre) + '</h3>' +
                '<div class="h4 text-primary mb-2">' + escapeHtml(formatearMoneda(plan.precioMensual)) + '<small class="text-muted fs-6"> /mes</small></div>' +
                '<p class="text-muted small flex-grow-1">' + escapeHtml(plan.descripcion || '') + '</p>' +
                '<div class="small text-muted mb-3">' + escapeHtml(descripcionLimites(plan)) + '</div>' +
                '<div>' + boton + '</div>' +
                '</div></div></div>'
            );
        });
    }

    function cargarEstado() {
        $.ajax({
            url: '/Suscripcion/Estado',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderizarEstado(response.object);
                } else {
                    $('#miPlanLoading').addClass('d-none');
                    mostrarAlerta(response && response.message ? response.message : 'No se pudo obtener el estado del plan.', 'danger');
                }
            },
            error: function (xhr) {
                $('#miPlanLoading').addClass('d-none');
                var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
                    ? xhr.responseJSON.message
                    : 'No se pudo obtener el estado del plan.';
                mostrarAlerta(mensaje, 'danger');
            }
        });
    }

    function redirigirCheckout(url) {
        if (!url || !/^https?:\/\//i.test(url)) {
            mostrarAlerta('Mercado Pago no devolvió una URL de pago válida.', 'danger');
            return;
        }
        window.location.href = url;
    }

    function suscribirse(idPlan) {
        $.ajax({
            url: '/Suscripcion/CrearCheckout',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify({ idPlan: Number(idPlan) }),
            success: function (response) {
                if (response && response.success && response.object) {
                    var url = response.object.urlCheckout || response.object.initPoint || response.object.sandboxInitPoint;
                    redirigirCheckout(url);
                } else {
                    mostrarAlerta(response && response.message ? response.message : 'No se pudo iniciar el pago.', 'danger');
                }
            },
            error: function (xhr) {
                var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
                    ? xhr.responseJSON.message
                    : 'No se pudo iniciar el pago con Mercado Pago.';
                mostrarAlerta(mensaje, 'danger');
            }
        });
    }

    function accionSuscripcion(url, mensaje) {
        if (!estadoActual || !estadoActual.suscripcionActual) return;
        mostrarConfirmacion(mensaje, 'Confirmar acción').then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) return;
            $.ajax({
                url: url,
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify({ idSuscripcion: estadoActual.suscripcionActual.id }),
                success: function (response) {
                    if (response && response.success) {
                        mostrarExito(response.message || 'Suscripción actualizada.');
                        cargarEstado();
                    } else {
                        mostrarAlerta(response && response.message ? response.message : 'No se pudo actualizar la suscripción.', 'danger');
                    }
                },
                error: function (xhr) {
                    var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
                        ? xhr.responseJSON.message
                        : 'No se pudo actualizar la suscripción.';
                    mostrarAlerta(mensaje, 'danger');
                }
            });
        });
    }

    $(document).ready(function () {
        cargarEstado();
        $('#miPlanPlanes').on('click', '.btn-suscribir-plan', function () {
            suscribirse($(this).data('plan-id'));
        });
        $('#btnPausarSuscripcion').on('click', function () {
            accionSuscripcion('/Suscripcion/Pausar', '¿Pausar la suscripción de Mercado Pago?');
        });
        $('#btnCancelarSuscripcion').on('click', function () {
            accionSuscripcion('/Suscripcion/Cancelar', '¿Cancelar la suscripción de Mercado Pago? El acceso se mantiene hasta el fin del período pagado.');
        });
    });
})(window, document, jQuery);
