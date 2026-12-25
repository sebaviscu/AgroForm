(function (window, document, $) {
    'use strict';

    var table = null;

    function obtenerModal() {
        var elemento = document.getElementById('modalPlan');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function mostrarErrorDeRespuesta(xhr, mensajePorDefecto) {
        var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
            ? String(xhr.responseJSON.message)
            : mensajePorDefecto;
        mostrarError(mensaje);
    }

    function formatearMoneda(valor) {
        var numero = Number(valor || 0);
        return '$ ' + numero.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function textoLimite(valor, sufijo) {
        if (valor === null || valor === undefined || valor === '') {
            return 'Sin límite';
        }
        return String(valor) + (sufijo || '');
    }

    function renderBadgeSiNo(habilitado) {
        return habilitado === true
            ? '<span class="badge bg-success">Sí</span>'
            : '<span class="badge bg-secondary">No</span>';
    }

    function renderLimites(data) {
        var partes = [];
        partes.push('Campos: ' + textoLimite(data.maxCampos));
        partes.push('Ha: ' + textoLimite(data.maxHectareas));
        partes.push('Lotes: ' + textoLimite(data.maxLotes));
        partes.push('Usuarios: ' + textoLimite(data.maxUsuarios));
        partes.push('Campañas: ' + textoLimite(data.maxCampanias));
        partes.push('PDF/campaña: ' + textoLimite(data.maxPdfPorCampania));
        return partes.map(function (p) { return '<span class="badge bg-light text-dark border me-1 mb-1">' + escapeHtml(p) + '</span>'; }).join('');
    }

    function inicializarTabla() {
        table = $('#tblPlanes').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            ajax: {
                url: '/Plan/GetAll',
                type: 'GET',
                dataType: 'json',
                dataSrc: function (response) {
                    return response && response.success ? (response.listObject || []) : [];
                }
            },
            columns: [
                { data: 'codigo', render: DataTable.render.text() },
                { data: 'nombre', render: DataTable.render.text() },
                { data: 'precioMensual', className: 'text-end', render: function (data) { return escapeHtml(formatearMoneda(data)); } },
                { data: 'periodicidadMeses', className: 'text-center', render: function (data) { return escapeHtml(String(data || 1)) + ' mes(es)'; } },
                { data: 'diasPrueba', className: 'text-center', render: function (data) { return escapeHtml(String(data || 0)) + ' días'; } },
                { data: null, render: function (data) { return renderLimites(data); } },
                { data: 'permiteMarcaAsesor', className: 'text-center', render: function (data) { return renderBadgeSiNo(data); } },
                { data: 'permiteSatelite', className: 'text-center', render: function (data) { return renderBadgeSiNo(data); } },
                { data: 'permiteIA', className: 'text-center', render: function (data) { return renderBadgeSiNo(data); } },
                { data: 'activo', className: 'text-center', render: function (data) { return data ? '<span class="badge bg-success">Activo</span>' : '<span class="badge bg-danger">Inactivo</span>'; } },
                { data: 'orden', className: 'text-center', render: DataTable.render.text() },
                {
                    data: 'id',
                    className: 'text-center',
                    orderable: false,
                    render: function (data, type, row) {
                        return '<div class="btn-group btn-group-sm">' +
                            '<button type="button" class="btn btn-outline-primary btn-editar-plan" data-id="' + escapeHtml(data) + '" title="Editar"><i class="ph ph-pencil"></i></button>' +
                            (row.codigo !== 'Gratuito' && row.activo ? '<button type="button" class="btn btn-outline-danger btn-desactivar-plan" data-id="' + escapeHtml(data) + '" title="Desactivar"><i class="ph ph-prohibit"></i></button>' : '') +
                            '</div>';
                    }
                }
            ],
            order: [[10, 'asc']],
            pageLength: 25,
            responsive: true
        });
    }

    function limpiarFormulario() {
        var form = document.getElementById('formPlan');
        if (form) form.reset();
        $('#formPlan').removeClass('was-validated');
        $('#idPlan').val('');
        $('#codigoPlan').prop('disabled', false);
        $('#periodicidadPlan').val('1');
        $('#diasPruebaPlan').val('0');
        $('#ordenPlan').val('0');
        $('#activoPlan').prop('checked', true);
        $('#permiteMarcaPlan').prop('checked', false);
        $('#permiteSatelitePlan').prop('checked', false);
        $('#permiteIAPlan').prop('checked', false);
    }

    function abrirModalNuevo() {
        limpiarFormulario();
        $('#modalPlanLabel').text('Nuevo plan');
        $('#btnGuardarPlan').text('Guardar');
        var modal = obtenerModal();
        if (modal) modal.show();
    }

    function abrirModalEdicion(id) {
        $.ajax({
            url: '/Plan/GetById/' + encodeURIComponent(id),
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (!response || !response.success || !response.object) {
                    mostrarError(response && response.message ? response.message : 'No se encontró el plan.');
                    return;
                }
                var plan = response.object;
                limpiarFormulario();
                $('#idPlan').val(String(plan.id));
                $('#codigoPlan').val(plan.codigo || '').prop('disabled', true);
                $('#nombrePlan').val(plan.nombre || '');
                $('#descripcionPlan').val(plan.descripcion || '');
                $('#precioMensualPlan').val(plan.precioMensual);
                $('#periodicidadPlan').val(plan.periodicidadMeses || 1);
                $('#diasPruebaPlan').val(plan.diasPrueba || 0);
                $('#maxCamposPlan').val(plan.maxCampos !== null && plan.maxCampos !== undefined ? plan.maxCampos : '');
                $('#maxHectareasPlan').val(plan.maxHectareas !== null && plan.maxHectareas !== undefined ? plan.maxHectareas : '');
                $('#maxLotesPlan').val(plan.maxLotes !== null && plan.maxLotes !== undefined ? plan.maxLotes : '');
                $('#maxUsuariosPlan').val(plan.maxUsuarios !== null && plan.maxUsuarios !== undefined ? plan.maxUsuarios : '');
                $('#maxCampaniasPlan').val(plan.maxCampanias !== null && plan.maxCampanias !== undefined ? plan.maxCampanias : '');
                $('#maxPdfPlan').val(plan.maxPdfPorCampania !== null && plan.maxPdfPorCampania !== undefined ? plan.maxPdfPorCampania : '');
                $('#ordenPlan').val(plan.orden || 0);
                $('#mpPlanId').val(plan.mercadoPagoPreapprovalPlanId || '');
                $('#permiteMarcaPlan').prop('checked', plan.permiteMarcaAsesor === true);
                $('#permiteSatelitePlan').prop('checked', plan.permiteSatelite === true);
                $('#permiteIAPlan').prop('checked', plan.permiteIA === true);
                $('#activoPlan').prop('checked', plan.activo === true);
                $('#modalPlanLabel').text('Editar plan');
                $('#btnGuardarPlan').text('Guardar cambios');
                var modal = obtenerModal();
                if (modal) modal.show();
            },
            error: function (xhr) {
                mostrarErrorDeRespuesta(xhr, 'No se pudo cargar el plan.');
            }
        });
    }

    function numeroOpcional(selector) {
        var valor = String($(selector).val() || '').trim();
        if (valor === '') return null;
        var numero = Number(valor);
        return Number.isFinite(numero) ? numero : null;
    }

    function armarPayload() {
        return {
            id: Number($('#idPlan').val() || 0),
            codigo: String($('#codigoPlan').val() || '').trim(),
            nombre: String($('#nombrePlan').val() || '').trim(),
            descripcion: String($('#descripcionPlan').val() || '').trim() || null,
            precioMensual: Number($('#precioMensualPlan').val() || 0),
            periodicidadMeses: Number($('#periodicidadPlan').val() || 1),
            diasPrueba: Number($('#diasPruebaPlan').val() || 0),
            maxCampos: numeroOpcional('#maxCamposPlan'),
            maxHectareas: numeroOpcional('#maxHectareasPlan'),
            maxLotes: numeroOpcional('#maxLotesPlan'),
            maxUsuarios: numeroOpcional('#maxUsuariosPlan'),
            maxCampanias: numeroOpcional('#maxCampaniasPlan'),
            maxPdfPorCampania: numeroOpcional('#maxPdfPlan'),
            permiteMarcaAsesor: $('#permiteMarcaPlan').is(':checked'),
            permiteSatelite: $('#permiteSatelitePlan').is(':checked'),
            permiteIA: $('#permiteIAPlan').is(':checked'),
            activo: $('#activoPlan').is(':checked'),
            orden: Number($('#ordenPlan').val() || 0),
            mercadoPagoPreapprovalPlanId: String($('#mpPlanId').val() || '').trim() || null
        };
    }

    function guardar() {
        var form = document.getElementById('formPlan');
        if (form && !form.checkValidity()) {
            form.classList.add('was-validated');
            return;
        }
        var payload = armarPayload();
        if (!payload.codigo || !payload.nombre) {
            mostrarError('Completá el código y el nombre del plan.');
            return;
        }
        var esEdicion = payload.id > 0;
        $('#btnGuardarPlan').prop('disabled', true);
        $.ajax({
            url: esEdicion ? '/Plan/Update' : '/Plan/Create',
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(payload),
            success: function (response) {
                if (response && response.success) {
                    cerrarModal();
                    table.ajax.reload();
                    mostrarExito(response.message || 'Plan guardado correctamente.');
                } else {
                    mostrarError(response && response.message ? response.message : 'No se pudo guardar el plan.');
                }
            },
            error: function (xhr) {
                mostrarErrorDeRespuesta(xhr, 'No se pudo guardar el plan.');
            },
            complete: function () {
                $('#btnGuardarPlan').prop('disabled', false);
            }
        });
    }

    function cerrarModal() {
        var modal = obtenerModal();
        if (modal) modal.hide();
    }

    function desactivar(id) {
        mostrarConfirmacion('¿Desactivar este plan? No se podrá asignar a nuevas licencias.', 'Desactivar plan')
            .then(function (resultado) {
                if (!resultado || !resultado.isConfirmed) return;
                $.ajax({
                    url: '/Plan/Deactivate?id=' + encodeURIComponent(id),
                    type: 'POST',
                    dataType: 'json',
                    success: function (response) {
                        if (response && response.success) {
                            table.ajax.reload();
                            mostrarExito(response.message || 'Plan desactivado.');
                        } else {
                            mostrarError(response && response.message ? response.message : 'No se pudo desactivar el plan.');
                        }
                    },
                    error: function (xhr) {
                        mostrarErrorDeRespuesta(xhr, 'No se pudo desactivar el plan.');
                    }
                });
            });
    }

    $(document).ready(function () {
        inicializarTabla();
        $('#btnNuevoPlan').on('click', abrirModalNuevo);
        $('#formPlan').on('submit', function (evento) {
            evento.preventDefault();
            guardar();
        });
        $('#tblPlanes tbody').on('click', '.btn-editar-plan', function () {
            abrirModalEdicion($(this).data('id'));
        });
        $('#tblPlanes tbody').on('click', '.btn-desactivar-plan', function () {
            desactivar($(this).data('id'));
        });
    });
})(window, document, jQuery);
