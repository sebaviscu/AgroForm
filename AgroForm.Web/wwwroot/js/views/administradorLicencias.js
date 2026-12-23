let table;
let tablePagos;
let tableCatalogos;

// La consola de Administración (Layout = null) no carga site.js.
// Fallback local para que el escapado de datos siga disponible.
if (typeof escapeHtml !== 'function') {
    window.escapeHtml = function (valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;')
            .replace(/`/g, '&#96;');
    };
}

$(document).ready(function () {
    inicializarDataTable();
    configurarEventos();
    cargarPlanesLicencia();

    inicializarDataTableCatalogos();
    configurarEventosCatalogos();
});

function cargarPlanesLicencia() {
    $.ajax({
        url: '/Plan/GetAll',
        type: 'GET',
        dataType: 'json',
        success: function (response) {
            if (!response || !response.success) return;
            var $select = $('#planLicencia');
            var valorActual = $select.val();
            $select.empty();
            $select.append($('<option>').val('').text('Sin plan (legacy)'));
            (response.listObject || []).forEach(function (plan) {
                $select.append($('<option>').val(String(plan.id)).text(String(plan.nombre || plan.codigo || '')));
            });
            if (valorActual) $select.val(valorActual);
        }
    });
}

function inicializarDataTable() {
    table = $('#tblLicencias').DataTable({
        language: {
            url: '/lib/datatables/3.1.8/i18n/es-ES.json'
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
                    title: 'Licencias_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'pdf',
                    text: '<i class="ph ph-file-pdf me-1"></i>PDF',
                    className: 'btn btn-outline-danger btn-sm',
                    title: 'Licencias_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'print',
                    text: '<i class="ph ph-printer me-1"></i>Imprimir',
                    className: 'btn btn-outline-info btn-sm'
                }
            ]
        },
        ajax: {
            url: '/Licencia/GetAllDataTable',
            type: 'GET',
            dataType: 'json',
            dataSrc: function (response) {
                return response.success ? response.data : [];
            }
        },
        columns: [
            {
                data: 'razonSocial',
                className: 'fw-semibold',
                render: DataTable.render.text()
            },
            {
                data: null,
                render: function (data) {
                    return `
                        ${escapeHtml(data.nombreContacto || 'N/A')}<br>
                        <small class="text-muted">${escapeHtml(data.numeroContacto || '')}</small>
                    `;
                }
            },
            {
                data: 'tipoLicencia',
                render: function (data) {
                    const tipos = {
                        0: '<span class="badge bg-secondary">Básica</span>',
                        1: '<span class="badge bg-warning">Premium</span>'
                    };
                    return tipos[data] || escapeHtml(data);
                }
            },
            {
                data: 'activo',
                render: function (data) {
                    return data ?
                        '<span class="badge bg-success">Activa</span>' :
                        '<span class="badge bg-danger">Inactiva</span>';
                }
            },
            {
                data: 'esPrueba',
                render: function (data) {
                    return data ?
                        '<span class="badge bg-info">Prueba</span>' :
                        '<span class="badge bg-light text-dark">Completa</span>';
                }
            },
            {
                data: 'fechaFinPrueba',
                render: function (data) {
                    return data ? new Date(data).toLocaleDateString('es-ES') : 'N/A';
                }
            },
            {
                data: null,
                render: function (data) {
                    if (data.ultimoPago) {
                        return `
                            ${new Date(data.ultimoPago.fecha).toLocaleDateString('es-ES')}<br>
                            <small class="text-muted">$${escapeHtml(data.ultimoPago.precio)}</small>
                        `;
                    }
                    return 'Sin pagos';
                }
            },
            {
                data: 'id',
                className: 'text-center',
                orderable: false,
                render: function (data, type, row) {
                    return `
                        <div class="btn-group btn-group-sm">
                            <button type="button" class="btn btn-outline-primary btn-edit" 
                                    title="Editar licencia" data-id="${escapeHtml(data)}">
                                <i class="ph ph-pencil"></i>
                            </button>
                            <button type="button" class="btn btn-outline-info btn-pagos" 
                                    title="Ver pagos" data-id="${escapeHtml(data)}">
                                <i class="ph ph-currency-dollar"></i>
                            </button>
                            <button type="button" class="btn btn-outline-success btn-simular" 
                                    title="Simular esta licencia" data-id="${escapeHtml(data)}" data-nombre="${escapeHtml(row.razonSocial)}">
                                <i class="ph ph-eye"></i>
                            </button>
                            <button type="button" class="btn btn-outline-danger btn-delete ms-3" 
                                    title="Eliminar licencia" data-id="${escapeHtml(data)}">
                                <i class="ph ph-trash"></i>
                            </button>
                        </div>
                    `;
                }
            }
        ],
        order: [[0, 'asc']],
        pageLength: 25,
        responsive: true
    });
}

function configurarEventos() {

    $('#btnNuevaLicencia').click(function () {
        abrirModalLicencia(0, 'crear');
    });

    $('#tblLicencias tbody').on('click', '.btn-edit', function () {
        var id = $(this).data('id');
        abrirModalLicencia(id, 'editar');
    });

    $('#tblLicencias tbody').on('click', '.btn-delete', function () {
        var id = $(this).data('id');
        eliminarLicencia(id);
    });

    $('#tblLicencias tbody').on('click', '.btn-pagos', function () {
        var id = $(this).data('id');
        verPagosLicencia(id);
    });

    $('#formLicencia').on('submit', function (e) {
        e.preventDefault();
        guardarLicencia();
    });

    $('#modalLicencia').on('hidden.bs.modal', function () {
        limpiarFormulario();
    });

    // Mostrar/ocultar fecha de prueba
    $('#esPrueba').change(function () {
        if ($(this).is(':checked')) {
            $('#fechaPruebaGroup').show();
            $('#fechaFinPrueba').attr('required', 'required');
        } else {
            $('#fechaPruebaGroup').hide();
            $('#fechaFinPrueba').removeAttr('required');
            $('#fechaFinPrueba').val('');
            $('#diasPruebaTexto').hide();
        }
    });
}

function abrirModalLicencia(id, accion) {
    var modal = new bootstrap.Modal($('#modalLicencia')[0]);
    var titulo = $('#modalLicenciaLabel');
    var btnGuardar = $('#formLicencia button[type="submit"]');

    switch (accion) {
        case 'editar':
            titulo.html('<i class="ph ph-hash-straight me-2"></i>Editar Licencia');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Actualizar');
            // Ocultar sección de usuario en edición y quitar required para no bloquear validación
            $('#usuarioSection').hide();
            $('#nombreUsuario, #emailUsuario, #contrasenaUsuario, #repetirContrasenaUsuario').removeAttr('required');
            cargarDatosLicencia(id);
            break;
        case 'crear':
            titulo.html('<i class="ph ph-hash-straight me-2"></i>Nueva Licencia');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Guardar');
            // Mostrar sección de usuario en creación y restaurar required
            $('#usuarioSection').show();
            $('#nombreUsuario, #emailUsuario, #contrasenaUsuario, #repetirContrasenaUsuario').attr('required', 'required');
            limpiarFormulario();
            break;
    }

    modal.show();
}

function cargarDatosLicencia(id) {
    $.ajax({
        url: '/Licencia/GetById/' + id,
        type: 'GET',
        success: function (response) {
            if (response.success) {
                var licencia = response.object;

                // Llenar formulario con datos de la licencia
                $('#razonSocial').val(licencia.razonSocial || '');
                $('#nombreContacto').val(licencia.nombreContacto || '');
                $('#numeroContacto').val(licencia.numeroContacto || '');
                $('#tipoLicencia').val(licencia.tipoLicencia);
                $('#planLicencia').val(licencia.idPlan ? String(licencia.idPlan) : '');
                $('#esPrueba').prop('checked', licencia.esPrueba);
                $('#activoLicencia').prop('checked', licencia.activo);

                if (licencia.esPrueba && licencia.fechaFinPrueba) {
                    var dateValue = licencia.fechaFinPrueba.split('T')[0];
                    $('#fechaFinPrueba').val(dateValue);
                    $('#fechaPruebaGroup').show();
                    $('#fechaFinPrueba').attr('required', 'required');
                    // Calcular y mostrar los días de prueba
                    actualizarDiasPrueba(dateValue);
                }

                // Guardar ID en campo oculto
                if (!$('#idLicencia').length) {
                    $('<input>').attr({
                        type: 'hidden',
                        id: 'idLicencia',
                        name: 'Id'
                    }).appendTo('#formLicencia');
                }
                $('#idLicencia').val(licencia.id);

            } else {
                mostrarError(response.message || 'Error al cargar los datos de la licencia');
            }
        },
        error: function () {
            mostrarError('Error al conectar con el servidor');
        }
    });
}

function limpiarFormulario() {
    $('#formLicencia')[0].reset();
    $('#idLicencia').remove();
    $('#formLicencia').removeClass('was-validated');
    $('#fechaPruebaGroup').hide();
    $('#fechaFinPrueba').removeAttr('required');
    $('#usuarioSection').show();
    $('#nombreUsuario, #emailUsuario, #contrasenaUsuario, #repetirContrasenaUsuario').attr('required', 'required');
    $('#diasPruebaTexto').hide().removeClass('text-danger').addClass('text-muted');
}

function guardarLicencia() {
    var form = $('#formLicencia')[0];

    // Validación del formulario
    if (!form.checkValidity()) {
        form.classList.add('was-validated');
        return;
    }

    var datos = {
        Id: $('#idLicencia').val() ? parseInt($('#idLicencia').val()) : 0,
        RazonSocial: $('#razonSocial').val().trim(),
        NombreContacto: $('#nombreContacto').val().trim() || null,
        NumeroContacto: $('#numeroContacto').val().trim() || null,
        TipoLicencia: parseInt($('#tipoLicencia').val()),
        IdPlan: $('#planLicencia').val() ? parseInt($('#planLicencia').val()) : null,
        EsPrueba: $('#esPrueba').is(':checked'),
        FechaFinPrueba: $('#esPrueba').is(':checked') ? $('#fechaFinPrueba').val() : null,
        Activo: $('#activoLicencia').is(':checked')
    };

    // Validar que la fecha de prueba no sea anterior a hoy
    if (datos.EsPrueba && datos.FechaFinPrueba) {
        var selectedDate = new Date(datos.FechaFinPrueba + 'T00:00:00');
        var today = new Date();
        today.setHours(0, 0, 0, 0);
        if (selectedDate < today) {
            mostrarError('La fecha de fin de prueba no puede ser anterior a la fecha actual.');
            return;
        }
    }

    // Solo incluir datos de usuario si es creación
    if (!datos.Id) {
        var password = $('#contrasenaUsuario').val();
        var repetirPassword = $('#repetirContrasenaUsuario').val();
        
        // Validar que las contraseñas coincidan
        if (password !== repetirPassword) {
            mostrarError('Las contraseñas no coinciden');
            $('#repetirContrasenaUsuario').addClass('is-invalid');
            return;
        }
        
        datos.Usuario = {
            Nombre: $('#nombreUsuario').val().trim(),
            Email: $('#emailUsuario').val().trim(),
            Password: password,
            RepetirPassword: repetirPassword,
            PhoneNumber: $('#telefonoUsuario').val().trim() || null,
            Rol: 0,
            Activo: true
        };
    }

    // Mostrar loading
    var submitBtn = $('#formLicencia button[type="submit"]');
    var originalText = submitBtn.html();
    submitBtn.html('<i class="ph ph-hourglass me-1"></i>' + (datos.Id ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);

    var url = datos.Id ? '/Licencia/Update' : '/Licencia/CreateWithAdmin';
    var metodo = datos.Id ? 'PUT' : 'POST';

    $.ajax({
        url: url,
        type: metodo,
        contentType: 'application/json',
        data: JSON.stringify(datos),
        headers: {
            'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
        },
        success: function (response) {
            if (response.success) {
                mostrarExito(response.message || (datos.Id ? 'Licencia actualizada correctamente' : 'Licencia creada correctamente'));
                $('#modalLicencia').modal('hide');
                table.ajax.reload();
            } else {
                mostrarError(response.message || 'Error al guardar la licencia');
            }
        },
        error: function (xhr, status, error) {
            mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
        },
        complete: function () {
            submitBtn.html(originalText).prop('disabled', false);
            // Resetear la bandera de submit
            isSubmittingPago = false;
        }
    });
}

function eliminarLicencia(id) {

    mostrarConfirmacion(
        '¿Está seguro de que desea eliminar esta licencia?',
        'Eliminar Licencia')
        .then((result) => {
            if (result.isConfirmed) {

                $.ajax({
                    url: '/Licencia/Delete/' + id,
                    type: 'DELETE',
                    headers: {
                        'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                    },
                    success: function (response) {
                        cerrarAlertas();

                        if (response.success) {
                            mostrarExito(response.message || 'Licencia eliminada correctamente');
                            table.ajax.reload();
                        } else {
                            mostrarError(response.message || 'Error al eliminar la licencia');
                        }
                    },
                    error: function (xhr, status, error) {
                        cerrarAlertas();
                        console.error('Error:', error);
                        mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
                    }
                });
            }
        });
}


function verPagosLicencia(id) {
    cargarDatosLicenciaParaPagos(id);
}

function cargarDatosLicenciaParaPagos(id) {
    $.ajax({
        url: '/Licencia/GetByIdWithPagos?id=' + id,
        type: 'GET',
        success: function (response) {
            if (response.success) {
                var licencia = response.object;
                mostrarModalPagos(licencia);
            } else {
                mostrarError(response.message || 'Error al cargar los datos de la licencia');
            }
        },
        error: function () {
            mostrarError('Error al conectar con el servidor');
        }
    });
}

function mostrarModalPagos(licencia) {
    // Actualizar información de la licencia
    $('#infoRazonSocial').text(licencia.razonSocial || 'N/A');
    $('#infoTipoLicencia').html(getBadgeTipoLicencia(licencia.tipoLicencia));
    $('#infoEstado').html(licencia.activo ?
        '<span class="badge bg-success">Activa</span>' :
        '<span class="badge bg-danger">Inactiva</span>'
    );

    // Calcular total pagado
    const totalPagado = licencia.pagoLicencias ?
        licencia.pagoLicencias.reduce((sum, pago) => sum + pago.precio, 0) : 0;
    $('#infoTotalPagado').text('$' + totalPagado.toFixed(2));

    // Guardar ID de licencia en el formulario
    if (!$('#idLicenciaPago').length) {
        $('<input>').attr({
            type: 'hidden',
            id: 'idLicenciaPago',
            name: 'IdLicencia'
        }).appendTo('#formPagoLicencia');
    }
    $('#idLicenciaPago').val(licencia.id);

    // Inicializar tabla de pagos
    inicializarTablaPagos(licencia.pagoLicencias);

    // Mostrar modal
    var modal = new bootstrap.Modal($('#modalPagosLicencia')[0]);
    modal.show();
}

function getBadgeTipoLicencia(tipo) {
    const tipos = {
        0: '<span class="badge bg-secondary">Básica</span>',
        1: '<span class="badge bg-warning">Premium</span>'
    };
    return tipos[tipo] || escapeHtml(tipo);
}

function inicializarTablaPagos(pagos) {
    // Destruir tabla existente si hay una
    if ($.fn.DataTable.isDataTable('#tblPagosLicencia')) {
        tablePagos.destroy();
    }

    tablePagos = $('#tblPagosLicencia').DataTable({
        language: {
            url: '/lib/datatables/3.1.8/i18n/es-ES.json'
        },
        data: pagos || [],
        columns: [
            {
                data: 'tipoPagoLicencia',
                render: function (data) {
                    const tipos = {
                        0: '<span class="badge bg-primary">Mantenimiento</span>'
                    };
                    return tipos[data] || escapeHtml(data);
                }
            },
            {
                data: 'fecha',
                render: function (data) {
                    return data ? new Date(data).toLocaleDateString('es-ES') : 'N/A';
                }
            },
            {
                data: 'precio',
                render: function (data) {
                    return `<span class="fw-bold text-success">$${parseFloat(data).toFixed(2)}</span>`;
                }
            },
            {
                data: 'fechaCreacion',
                render: function (data) {
                    return data ? new Date(data).toLocaleDateString('es-ES') : 'N/A';
                }
            },
            {
                data: 'id',
                className: 'text-center',
                orderable: false,
                render: function (data, type, row) {
                    return `
                        <div class="btn-group btn-group-sm">
                            <button type="button" class="btn btn-outline-danger btn-eliminar-pago" 
                                    title="Eliminar pago" data-id="${escapeHtml(data)}">
                                <i class="ph ph-trash"></i>
                            </button>
                        </div>
                    `;
                }
            }
        ],
        order: [[1, 'desc']], // Ordenar por fecha descendente
        pageLength: 10,
        responsive: true,
        drawCallback: function (settings) {
            // Actualizar contador de pagos
            const count = this.api().data().count();
            $('#contadorPagos').text(count + ' pago' + (count !== 1 ? 's' : ''));
        }
    });

    // Configurar eventos de la tabla de pagos
    configurarEventosPagos();
}

function configurarEventosPagos() {
    // Eliminar pago
    $('#tblPagosLicencia tbody').on('click', '.btn-eliminar-pago', function () {
        var idPago = $(this).data('id');
        eliminarPago(idPago);
    });

    // Submit del formulario de pago
    $('#formPagoLicencia').on('submit', function (e) {
        e.preventDefault();
        agregarPago();
    });
}

// Variable global para prevenir doble submit
var isSubmittingPago = false;

function agregarPago() {
    // Prevenir doble submit
    if (isSubmittingPago) {
        return;
    }
    
    var form = $('#formPagoLicencia')[0];

    // Validación del formulario
    if (!form.checkValidity()) {
        form.classList.add('was-validated');
        return;
    }

    // Marcar como enviando
    isSubmittingPago = true;

    var datos = {
        TipoPagoLicencia: parseInt($('#tipoPago').val()),
        Precio: parseFloat($('#precioPago').val()),
        Fecha: $('#fechaPago').val(),
        IdLicencia: parseInt($('#idLicenciaPago').val())
    };

    // Mostrar loading
    var submitBtn = $('#formPagoLicencia button[type="submit"]');
    var originalText = submitBtn.html();
    submitBtn.html('<i class="ph ph-hourglass me-1"></i>Agregando...').prop('disabled', true);

    $.ajax({
        url: '/Licencia/CreatePagoLicencia',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify(datos),
        headers: {
            'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
        },
        success: function (response) {
            if (response.success) {
                mostrarMensaje(response.message || 'Pago agregado correctamente', 'success');
                $('#formPagoLicencia')[0].reset();
                $('#formPagoLicencia').removeClass('was-validated');

                // Recargar los datos de la licencia para actualizar la tabla
                const idLicencia = $('#idLicenciaPago').val();
                cargarDatosLicenciaParaPagos(idLicencia);

            } else {
                mostrarError(response.message || 'Error al agregar el pago');
            }
        },
        error: function (xhr, status, error) {
            mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
        },
        complete: function () {
            submitBtn.html(originalText).prop('disabled', false);
            // Resetear la bandera de submit
            isSubmittingPago = false;
        }
    });
}

function eliminarPago(idPago) {
    mostrarConfirmacion(
        '¿Está seguro de que desea eliminar este pago?',
        'Eliminar Pago'
    ).then((result) => {
        if (result.isConfirmed) {
            mostrarLoading('Eliminando pago...');

            $.ajax({
                url: '/Licencia/DeletePagoLicencia/' + idPago,
                type: 'DELETE',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    cerrarAlertas();

                    if (response.success) {
                        mostrarMensaje(response.message || 'Pago eliminado correctamente', 'success');

                        // Recargar los datos de la licencia para actualizar la tabla
                        const idLicencia = $('#idLicenciaPago').val();
                        cargarDatosLicenciaParaPagos(idLicencia);

                    } else {
                        mostrarError(response.message || 'Error al eliminar el pago');
                    }
                },
                error: function (xhr, status, error) {
                    cerrarAlertas();
                    console.error('Error:', error);
                    mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
                }
            });
        }
    });
}

// Actualizar la función configurarEventos para incluir el modal de pagos
function configurarEventos() {

    $('#btnNuevaLicencia').click(function () {
        abrirModalLicencia(0, 'crear');
    });

    $('#tblLicencias tbody').on('click', '.btn-edit', function () {
        var id = $(this).data('id');
        abrirModalLicencia(id, 'editar');
    });

    $('#tblLicencias tbody').on('click', '.btn-delete', function () {
        var id = $(this).data('id');
        eliminarLicencia(id);
    });

    $('#tblLicencias tbody').on('click', '.btn-pagos', function () {
        var id = $(this).data('id');
        verPagosLicencia(id);
    });

    $('#formLicencia').on('submit', function (e) {
        e.preventDefault();
        guardarLicencia();
    });

    $('#modalLicencia').on('hidden.bs.modal', function () {
        limpiarFormulario();
    });

    $('#modalPagosLicencia').on('hidden.bs.modal', function () {
        // Limpiar tabla de pagos al cerrar el modal
        if ($.fn.DataTable.isDataTable('#tblPagosLicencia')) {
            tablePagos.destroy();
        }
        $('#tblPagosLicencia tbody').empty();
    });

    // Mostrar/ocultar fecha de prueba
    $('#esPrueba').change(function () {
        if ($(this).is(':checked')) {
            $('#fechaPruebaGroup').show();
            $('#fechaFinPrueba').attr('required', 'required');
            // Si no hay fecha seleccionada o la fecha es anterior a hoy, establecer fecha por defecto
            var currentVal = $('#fechaFinPrueba').val();
            var today = new Date();
            var todayStr = today.toISOString().split('T')[0];
            if (!currentVal || currentVal < todayStr) {
                $('#fechaFinPrueba').val(todayStr);
            }
            actualizarDiasPrueba($('#fechaFinPrueba').val());
        } else {
            $('#fechaPruebaGroup').hide();
            $('#fechaFinPrueba').removeAttr('required');
            $('#diasPruebaTexto').hide();
        }
    });

    // Actualizar los días de prueba al cambiar la fecha
    $('#fechaFinPrueba').change(function () {
        actualizarDiasPrueba($(this).val());
    });
}

/**
 * Calcula y muestra la cantidad de días que durará la prueba
 * basándose en la diferencia entre la fecha seleccionada y la fecha actual.
 */
function actualizarDiasPrueba(fechaFin) {
    if (!fechaFin) {
        $('#diasPruebaTexto').hide();
        return;
    }

    var fechaFinDate = new Date(fechaFin + 'T00:00:00');
    var today = new Date();
    today.setHours(0, 0, 0, 0);

    if (fechaFinDate < today) {
        $('#diasPruebaTexto').text('⚠️ La fecha no puede ser anterior a hoy')
            .removeClass('text-muted').addClass('text-danger').show();
        return;
    }

    // Calcular diferencia en días
    var diffTime = fechaFinDate.getTime() - today.getTime();
    var diffDays = Math.ceil(diffTime / (1000 * 60 * 60 * 24));

    if (diffDays === 0) {
        $('#diasPruebaTexto').text('📅 La prueba finaliza hoy')
            .removeClass('text-danger').addClass('text-muted').show();
    } else {
        $('#diasPruebaTexto').text('📅 La prueba durará ' + diffDays + ' día' + (diffDays !== 1 ? 's' : ''))
            .removeClass('text-danger').addClass('text-muted').show();
    }
}










// CATALOGOS

function inicializarDataTableCatalogos() {
    tableCatalogos = $('#tblCatalogos').DataTable({
        language: {
            url: '/lib/datatables/3.1.8/i18n/es-ES.json'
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
                    title: 'Catalogos_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'pdf',
                    text: '<i class="ph ph-file-pdf me-1"></i>PDF',
                    className: 'btn btn-outline-danger btn-sm',
                    title: 'Catalogos_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'print',
                    text: '<i class="ph ph-printer me-1"></i>Imprimir',
                    className: 'btn btn-outline-info btn-sm'
                }
            ]
        },
        ajax: {
            url: '/Catalogo/GetAllDataTable',
            type: 'GET',
            dataType: 'json',
            dataSrc: function (response) {
                return response.success ? response.data : [];
            }
        },
        columns: [
            {
                data: 'tipo',
                render: function (data) {
                    const tipos = {
                        10: '<span class="badge bg-danger">Plaga</span>',
                        11: '<span class="badge bg-warning">Maleza</span>',
                        12: '<span class="badge bg-info">Enfermedad</span>',
                        20: '<span class="badge bg-success">Tipo Fertilizante</span>',
                        21: '<span class="badge bg-primary">Nutriente</span>',
                        22: '<span class="badge bg-secondary">Producto Agroquímico</span>',
                        30: '<span class="badge bg-success">Método Siembra</span>',
                        31: '<span class="badge bg-info">Método Riego</span>',
                        32: '<span class="badge bg-warning">Método Aplicación</span>',
                        40: '<span class="badge bg-dark">Maquinaria</span>',
                        41: '<span class="badge bg-primary">Fuente Agua</span>',
                        50: '<span class="badge bg-secondary">Laboratorio</span>',
                        99: '<span class="badge bg-light text-dark">Otro</span>'
                    };
                    return tipos[data] || escapeHtml(data);
                }
            },
            {
                data: 'nombre',
                className: 'fw-semibold',
                render: DataTable.render.text()
            },
            {
                data: 'descripcion',
                render: function (data) {
                    return data ? escapeHtml(data) : '<span class="text-muted">Sin descripción</span>';
                }
            },
            {
                data: 'activo',
                render: function (data) {
                    return data ?
                        '<span class="badge bg-success">Activo</span>' :
                        '<span class="badge bg-danger">Inactivo</span>';
                }
            },
            {
                data: 'id',
                className: 'text-center',
                orderable: false,
                render: function (data, type, row) {
                    return `
                        <div class="btn-group btn-group-sm">
                            <button type="button" class="btn btn-outline-primary btn-edit" 
                                    title="Editar catálogo" data-id="${escapeHtml(data)}">
                                <i class="ph ph-pencil"></i>
                            </button>
                            <button type="button" class="btn btn-outline-danger btn-delete" 
                                    title="Eliminar catálogo" data-id="${escapeHtml(data)}">
                                <i class="ph ph-trash"></i>
                            </button>
                        </div>
                    `;
                }
            }
        ],
        order: [[0, 'asc'], [1, 'asc']],
        pageLength: 10,
        responsive: true
    });
}

function configurarEventosCatalogos() {

    $('#btnNuevoCatalogo').click(function () {
        abrirModalCatalogo(0, 'crear');
    });

    $('#tblCatalogos tbody').on('click', '.btn-edit', function () {
        var id = $(this).data('id');
        abrirModalCatalogo(id, 'editar');
    });

    $('#tblCatalogos tbody').on('click', '.btn-delete', function () {
        var id = $(this).data('id');
        eliminarCatalogo(id);
    });

    $('#formCatalogo').on('submit', function (e) {
        e.preventDefault();
        guardarCatalogo();
    });

    $('#modalCatalogo').on('hidden.bs.modal', function () {
        limpiarFormularioCatalogo();
    });
}

function abrirModalCatalogo(id, accion) {
    var modal = new bootstrap.Modal($('#modalCatalogo')[0]);
    var titulo = $('#modalCatalogoLabel');
    var btnGuardar = $('#formCatalogo button[type="submit"]');

    switch (accion) {
        case 'editar':
            titulo.html('<i class="ph ph-list-checks me-2"></i>Editar Catálogo');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Actualizar');
            cargarDatosCatalogo(id);
            break;
        case 'crear':
            titulo.html('<i class="ph ph-list-checks me-2"></i>Nuevo Catálogo');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Guardar');
            limpiarFormularioCatalogo();
            break;
    }

    modal.show();
}

function cargarDatosCatalogo(id) {
    $.ajax({
        url: '/Catalogo/GetById/' + id,
        type: 'GET',
        success: function (response) {
            if (response.success) {
                var catalogo = response.data || response.object;

                // Llenar formulario con datos del catálogo
                $('#tipoCatalogo').val(catalogo.tipo);
                $('#nombreCatalogo').val(catalogo.nombre);
                $('#descripcionCatalogo').val(catalogo.descripcion || '');
                $('#estadoCatalogo').val(catalogo.activo.toString());

                $('#idCatalogo').val(catalogo.id);

            } else {
                mostrarError(response.message || 'Error al cargar los datos del catálogo');
            }
        },
        error: function () {
            mostrarError('Error al conectar con el servidor');
        }
    });
}

function limpiarFormularioCatalogo() {
    $('#formCatalogo')[0].reset();
    $('#idCatalogo').remove();
    $('#formCatalogo').removeClass('was-validated');
}

// ========== OPERACIONES CRUD ==========
function guardarCatalogo() {
    var form = $('#formCatalogo')[0];

    // Validación del formulario
    if (!form.checkValidity()) {
        form.classList.add('was-validated');
        return;
    }

    var datos = {
        Id: $('#idCatalogo').val() ? parseInt($('#idCatalogo').val()) : 0,
        Tipo: parseInt($('#tipoCatalogo').val()),
        Nombre: $('#nombreCatalogo').val().trim(),
        Descripcion: $('#descripcionCatalogo').val().trim() || null,
        Activo: $('#estadoCatalogo').val() === 'true'
    };

    // Mostrar loading
    var submitBtn = $('#formCatalogo button[type="submit"]');
    var originalText = submitBtn.html();
    submitBtn.html('<i class="ph ph-hourglass me-1"></i>' + (datos.Id ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);

    var url = datos.Id ? '/Catalogo/Update/' + datos.Id : '/Catalogo/Create';
    var metodo = datos.Id ? 'PUT' : 'POST';

    $.ajax({
        url: url,
        type: metodo,
        contentType: 'application/json',
        data: JSON.stringify(datos),
        headers: {
            'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
        },
        success: function (response) {
            if (response.success) {
                mostrarMensaje(response.message || (datos.Id ? 'Catálogo actualizado correctamente' : 'Catálogo creado correctamente', 'success'));
                $('#modalCatalogo').modal('hide');
                tableCatalogos.ajax.reload();
            } else {
                mostrarError(response.message || 'Error al guardar el catálogo');
            }
        },
        error: function (xhr, status, error) {
            mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
        },
        complete: function () {
            submitBtn.html(originalText).prop('disabled', false);
            // Resetear la bandera de submit
            isSubmittingPago = false;
        }
    });
}

function eliminarCatalogo(id) {
    mostrarConfirmacion(
        '¿Está seguro de que desea eliminar este catálogo?',
        'Eliminar Catálogo'
    ).then((result) => {
        if (result.isConfirmed) {
            mostrarLoading('Eliminando catálogo...');

            $.ajax({
                url: '/Catalogo/Delete/' + id,
                type: 'DELETE',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    cerrarAlertas();

                    if (response.success) {
                        mostrarMensaje(response.message || 'Catálogo eliminado correctamente', 'success');
                        tableCatalogos.ajax.reload();
                    } else {
                        mostrarError(response.message || 'Error al eliminar el catálogo');
                    }
                },
                error: function (xhr, status, error) {
                    cerrarAlertas();
                    console.error('Error:', error);
                    mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
                }
            });
        }
    });
}







function mostrarConfirmacion(mensaje, titulo = 'Confirmar') {
    return Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'question',
        showCancelButton: true,
        confirmButtonColor: '#d33',
        cancelButtonColor: '#6c757d',
        confirmButtonText: '<i class="ph ph-check-circle me-1"></i> Sí, confirmar',
        cancelButtonText: '<i class="ph ph-x-circle me-1"></i> Cancelar',
        reverseButtons: true,
        customClass: {
            confirmButton: 'btn btn-danger',
            cancelButton: 'btn btn-secondary'
        }
    });
}

function mostrarExito(mensaje, titulo = 'Éxito') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'success',
        confirmButtonColor: '#198754',
        confirmButtonText: '<i class="ph ph-check-circle me-1"></i> Aceptar',
        timer: 2000,
        timerProgressBar: true
    });
}

function mostrarError(mensaje, titulo = 'Error') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'error',
        confirmButtonColor: '#dc3545',
        confirmButtonText: '<i class="ph ph-warning me-1"></i> Entendido'
    });
}

function mostrarInfo(mensaje, titulo = 'Información') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'info',
        confirmButtonColor: '#0dcaf0',
        confirmButtonText: '<i class="ph ph-info me-1"></i> Entendido'
    });
}

function mostrarLoading(mensaje = 'Procesando...') {
    Swal.fire({
        title: escapeHtml(mensaje),
        allowOutsideClick: false,
        allowEscapeKey: false,
        allowEnterKey: false,
        didOpen: () => {
            Swal.showLoading();
        }
    });
}

function cerrarAlertas() {
    Swal.close();
}

// Funciones de Simulación de Licencia
function simularLicencia(id, nombre) {
    mostrarConfirmacion(
        `¿Está seguro de que desea simular la licencia "${nombre}"? Verá el sistema como si fuera un usuario de esa licencia.`,
        'Simular Licencia'
    ).then((result) => {
        if (result.isConfirmed) {
            $.ajax({
                url: '/Simulacion/SimularLicencia',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify(id),
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    if (response.success) {
                        mostrarExito(response.message);
                        actualizarEstadoSimulacion();
                        // Ir a Home para ver el sistema como usuario
                        setTimeout(() => {
                            window.location.href = response.redirectUrl || '/Home/Index';
                        }, 1200);
                    } else {
                        mostrarError(response.message);
                    }
                },
                error: function (xhr, status, error) {
                    mostrarError('Error al simular licencia: ' + (xhr.responseJSON?.message || error));
                }
            });
        }
    });
}

function detenerSimulacion() {
    mostrarConfirmacion(
        '¿Está seguro de que desea detener la simulación? Volverá a tener vista de Super Admin.',
        'Detener Simulación'
    ).then((result) => {
        if (result.isConfirmed) {
            $.ajax({
                url: '/Simulacion/DetenerSimulacion',
                type: 'POST',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    if (response.success) {
                        mostrarExito(response.message);
                        actualizarEstadoSimulacion();
                        // Al detener, volver a la vista de Administrador
                        setTimeout(() => {
                            window.location.href = '/Administrador/Index';
                        }, 1200);
                    } else {
                        mostrarError(response.message);
                    }
                },
                error: function (xhr, status, error) {
                    mostrarError('Error al detener simulación: ' + (xhr.responseJSON?.message || error));
                }
            });
        }
    });
}

function actualizarEstadoSimulacion() {
    $.ajax({
        url: '/Simulacion/GetEstadoSimulacion',
        type: 'GET',
        success: function (response) {
            if (response.isSimulating) {
                // Mostrar banner de simulación
                mostrarBannerSimulacion(response.licenciaActual);
            } else {
                // Ocultar banner de simulación
                ocultarBannerSimulacion();
            }
        },
        error: function () {
            console.error('Error al obtener estado de simulación');
        }
    });
}

function mostrarBannerSimulacion(licenciaId) {
    // Eliminar banner existente si hay
    ocultarBannerSimulacion();
    
    const banner = $(`
        <div id="bannerSimulacion" class="alert alert-warning alert-dismissible fade show position-fixed" 
             style="top: 70px; right: 20px; z-index: 1050; min-width: 300px;">
            <div class="d-flex align-items-center">
                <i class="ph ph-eye me-2"></i>
                <div>
                    <strong>Modo Simulación</strong><br>
                    <small>Viendo licencia ${licenciaId}</small>
                </div>
                <button type="button" class="btn-close ms-auto" data-action="detener-simulacion"></button>
            </div>
        </div>
    `);
    
    $('body').append(banner);
}

function ocultarBannerSimulacion() {
    $('#bannerSimulacion').remove();
}

// Event delegation para el botón de simulación (evita problemas con duplicados)
$(document).ready(function() {
    // Verificar estado de simulación al cargar
    actualizarEstadoSimulacion();
    
    // Delegar evento para botón de simulación
    $(document).on('click', '.btn-simular', function() {
        var id = $(this).data('id');
        var nombre = $(this).data('nombre');
        simularLicencia(id, nombre);
    });

    $(document).on('click', '[data-action="detener-simulacion"]', function (e) {
        e.preventDefault();
        detenerSimulacion();
    });
});