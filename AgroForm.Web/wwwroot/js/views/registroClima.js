$(document).ready(function () {
    inicializarDataTable();
    configurarEventosGrilla();
    configurarLimpiezaModalClima();
    abrirEdicionDesdeUrl();
});

function configurarLimpiezaModalClima() {
    var modalClima = document.getElementById('modalClima');
    if (!modalClima) {
        return;
    }

    modalClima.addEventListener('hidden.bs.modal', function () {
        $('#leyendaClimaAutomatico').remove();
        $('#milimetros').removeAttr('title');
    });
}

function abrirEdicionDesdeUrl() {
    if (typeof URLSearchParams === 'undefined') {
        return;
    }

    var parametros = new URLSearchParams(window.location.search);
    var editar = parametros.get('editar');
    if (editar === null || editar === '') {
        return;
    }

    var id = Number(editar);
    if (!Number.isInteger(id) || id <= 0) {
        return;
    }

    cargarRegistroClimaParaEditar(id);
}

function inicializarDataTable() {
    $('#tblClima').DataTable({
        language: {
            url: '//cdn.datatables.net/plug-ins/2.2.2/i18n/es-ES.json'
        },
        dom: '<"row"<"col-md-6"B><"col-md-6"f>>rt<"row"<"col-md-6"l><"col-md-6"p>>',
        buttons: {
            dom: {
                button: {
                    className: 'btn'
                }
            },
            buttons: [
                {
                    extend: 'excel',
                    text: '<i class="ph ph-file-xls me-1"></i>Excel',
                    className: 'btn btn-outline-success btn-sm',
                    title: 'Clima_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'pdf',
                    text: '<i class="ph ph-file-pdf me-1"></i>PDF',
                    className: 'btn btn-outline-danger btn-sm',
                    title: 'Clima_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                }
            ]
        },
        pageLength: 25,
        responsive: true,
        order: [[0, 'desc']]
    });
}
function configurarEventosGrilla() {

    $('#tblClima tbody').on('click', '.btn-edit', function () {
        var id = $(this).data('id');
        cargarRegistroClimaParaEditar(id);

    });

    $('#tblClima tbody').on('click', '.btn-delete', function () {
        var id = $(this).data('id');
        eliminarClima(id);
    });
}

function eliminarClima(id) {
    mostrarConfirmacion(
        '¿Está seguro de que desea eliminar este registro de clima?',
        'Eliminar Registro de Clima'
    ).then((result) => {
        if (result.isConfirmed) {

            $.ajax({
                url: '/RegistroClima/Delete/' + id,
                type: 'DELETE',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    cerrarAlertas();
                    if (response.success) {
                        mostrarExito(response.message);

                        window.location.reload();
                    } else {
                        mostrarError(response.message || 'Error al eliminar registro de clima');
                    }
                },
                error: function () {
                    cerrarAlertas();
                    mostrarError('Error al conectar con el servidor');
                }
            });
        }
    });
}

function cargarRegistroClimaParaEditar(id) {
    $.ajax({
        url: '/RegistroClima/GetById/' + id,
        type: 'GET',
        success: function (result) {
            if (result.success) {
                abrirModalParaEdicion(result.object);
            } else {
                mostrarMensaje('Error al cargar la registro de clima: ' + result.message, 'error');
            }
        },
        error: function (error) {
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}

function abrirModalParaEdicion(registroClima) {
    var modalElemento = document.getElementById('modalClima');
    if (!modalElemento) {
        return;
    }

    cargarCamposParaClima(function () {
        $('#campoClima').val(registroClima.idCampo);
    });

    var modal = bootstrap.Modal.getOrCreateInstance(modalElemento);
    if (modalElemento.classList.contains('show')) {
        $('#registroClimaId').val(registroClima.id);
        configurarModoEdicion(registroClima);
        return;
    }

    modalElemento.addEventListener('shown.bs.modal', function () {
        $('#registroClimaId').val(registroClima.id);
        configurarModoEdicion(registroClima);
    }, { once: true });

    modal.show();
}

function configurarModoEdicion(registroClima) {
    if (!registroClima) {
        return;
    }

    var fecha = registroClima.fecha !== undefined && registroClima.fecha !== null
        ? String(registroClima.fecha).split('T')[0]
        : '';
    $('#fechaClima').val(fecha); // Formatear fecha
    $('#observacionesClima').val(registroClima.observaciones || registroClima.observacion || '');
    $('#tipoClima').val(registroClima.tipoClima);
    $('#campoClima').val(registroClima.idCampo);

    if (registroClima.tipoClima == 0) {
        $('#milimetros').prop('disabled', false).val(registroClima.milimetros);
    }
    else {
        $('#milimetros').prop('disabled', true);
    }

    var esAutomatico = Number(registroClima.origen) === 1
        || registroClima.esAutomatico === true
        || registroClima.EsAutomatico === true;

    var $leyenda = $('#leyendaClimaAutomatico');
    if (esAutomatico) {
        if (!$leyenda.length) {
            $leyenda = $('<div>', {
                id: 'leyendaClimaAutomatico',
                class: 'alert alert-info py-2 px-3 small mb-3',
                role: 'note'
            });
            $leyenda.append($('<i>', { class: 'ph ph-info me-1' }));
            $leyenda.append(document.createTextNode('Registro automático (Open-Meteo). Al guardar pasará a manual.'));
            var $modalBody = $('#formClima .modal-body');
            if ($modalBody.length) {
                $modalBody.prepend($leyenda);
            } else {
                $leyenda.insertBefore($('#fechaClima').closest('.mb-3'));
            }
        } else {
            $leyenda.removeClass('d-none');
        }
        $('#modalClimaLabel').html('<i class="ph ph-cloud-rain me-2"></i>Editar Registro de Clima (automático)');
        $('#milimetros').attr('title', 'Registro automático (Open-Meteo). Al guardar pasará a manual.');
    } else {
        if ($leyenda.length) {
            $leyenda.remove();
        }
        $('#modalClimaLabel').html('<i class="ph ph-cloud-rain me-2"></i>Editar Registro de Clima');
        $('#milimetros').removeAttr('title');
    }

    $('#btnGuardarClima').html('<i class="ph ph-check-circle me-1"></i>Actualizar');

}

function cargarCamposParaClima(alTerminar) {
    $.ajax({
        url: '/Campo/GetAll',
        type: 'GET',
        success: function (result) {
            if (result.success) {
                var select = $('#campoClima');
                select.empty().append('<option value="" selected disabled>Seleccione un campo...</option>');
                $.each(result.listObject, function (index, lote) {
                    select.append($('<option>', {
                        value: lote.id,
                        text: lote.nombre
                    }));
                });
                if (typeof alTerminar === 'function') {
                    alTerminar();
                }
            } else {
                mostrarMensaje('Error al cargar los campos', 'error');
            }
        },
        error: function (error) {
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}