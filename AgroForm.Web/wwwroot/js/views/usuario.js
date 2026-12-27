var clientesAsesorDisponibles = [];

function esRolAcotadoCliente(rol) {
    return rol === 3 || rol === 4; // Productor, Lectura
}

function actualizarVisibilidadClienteAsesor() {
    var rol = parseInt($('#rolUsuario').val());
    var mostrar = esRolAcotadoCliente(rol);
    $('#clienteAsesorGroup').toggleClass('d-none', !mostrar);
    $('#clienteAsesorUsuario').prop('required', mostrar);
}

function cargarClientesAsesor() {
    if (!puedeEscribirUsuario()) {
        return;
    }
    $.ajax({
        url: '/ClienteAsesor/Listar?activo=true',
        type: 'GET',
        success: function (response) {
            if (!response.success) {
                return;
            }
            clientesAsesorDisponibles = response.listObject || [];
            var select = $('#clienteAsesorUsuario');
            var valorActual = select.val();
            select.empty().append($('<option>', { value: '', text: 'Seleccione un cliente...' }));
            clientesAsesorDisponibles.forEach(function (cliente) {
                select.append($('<option>', {
                    value: cliente.id,
                    text: cliente.nombre
                }));
            });
            if (valorActual) {
                select.val(valorActual);
            }
        }
    });
}

$(document).ready(function () {
    inicializarDataTable();
    configurarEventos();
    cargarClientesAsesor();
    actualizarVisibilidadClienteAsesor();
});

function puedeEscribirUsuario() {
    return $('#usuarioApp').attr('data-puede-escribir') !== 'false';
}

function inicializarDataTable() {
    table = $('#tblUsuarios').DataTable({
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
                    title: 'Usuarios_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'pdf',
                    text: '<i class="ph ph-file-pdf me-1"></i>PDF',
                    className: 'btn btn-outline-danger btn-sm',
                    title: 'Usuarios_' + new Date().toISOString().slice(0, 10).replace(/-/g, '')
                },
                {
                    extend: 'print',
                    text: '<i class="ph ph-printer me-1"></i>Imprimir',
                    className: 'btn btn-outline-info btn-sm'
                }
            ]
        },
        ajax: {
            url: '/Usuario/GetAllDataTable',
            type: 'GET',
            dataType: 'json',
            dataSrc: function (response) {
                return response.success ? response.data : [];
            }
        },
        columns: [
            {
                data: 'nombre',
                className: 'fw-semibold',
                render: DataTable.render.text()
            },
            {
                data: 'rol',
                render: function (data) {
                    // Convertir valor numérico del rol a texto
                    const roles = {
                        0: 'Administrador',
                        1: 'Operador',
                        2: 'SuperAdmin',
                        3: 'Productor',
                        4: 'Lectura',
                        5: 'Contador'
                    };
                    return escapeHtml(roles[data] || data);
                }
            },
            {
                data: 'email',
                render: DataTable.render.text()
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
                    if (!puedeEscribirUsuario()) {
                        return '';
                    }
                    return `
                        <div class="btn-group btn-group-sm">
                            <button type="button" class="btn btn-outline-primary btn-edit" 
                                    title="Editar usuario" data-id="${escapeHtml(data)}">
                                <i class="ph ph-pencil"></i>
                            </button>
                            <button type="button" class="btn btn-outline-danger btn-delete" 
                                    title="Eliminar usuario" data-id="${escapeHtml(data)}">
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

    $('#btnNuevoUsuario').click(function () {
        abrirModalUsuario(0, 'crear');
    });

    $('#tblUsuarios tbody').on('click', '.btn-edit', function () {
        var id = $(this).data('id');
        abrirModalUsuario(id, 'editar');
    });

    $('#tblUsuarios tbody').on('click', '.btn-delete', function () {
        var id = $(this).data('id');
        eliminarUsuario(id);
    });

    $('#formUsuario').on('submit', function (e) {
        e.preventDefault();
        guardarUsuario();
    });

    $('#modalUsuario').on('hidden.bs.modal', function () {
        limpiarFormulario();
    });

    // Validación de contraseñas
    $('#confirmarContrasena').on('input', function () {
        validarContrasenas();
    });

    $('#contrasenaUsuario').on('input', function () {
        validarContrasenas();
    });

    $('#rolUsuario').on('change', function () {
        actualizarVisibilidadClienteAsesor();
    });
}

function validarContrasenas() {
    const contrasena = $('#contrasenaUsuario').val();
    const confirmar = $('#confirmarContrasena').val();
    const confirmarInput = $('#confirmarContrasena')[0];

    if (confirmar && contrasena !== confirmar) {
        confirmarInput.setCustomValidity('Las contraseñas no coinciden');
    } else {
        confirmarInput.setCustomValidity('');
    }
}

function abrirModalUsuario(id, accion) {
    if (!puedeEscribirUsuario()) {
        return;
    }
    var modal = new bootstrap.Modal($('#modalUsuario')[0]);
    var titulo = $('#modalUsuarioLabel');
    var btnGuardar = $('#formUsuario button[type="submit"]');

    switch (accion) {
        case 'editar':
            titulo.html('<i class="ph ph-user me-2"></i>Editar Usuario');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Actualizar');
            cargarDatosUsuario(id);
            break;
        case 'crear':
            titulo.html('<i class="ph ph-user me-2"></i>Nuevo Usuario');
            btnGuardar.html('<i class="ph ph-check-circle me-1"></i> Guardar');
            limpiarFormulario();
            break;
    }

    modal.show();
}

function cargarDatosUsuario(id) {
    $.ajax({
        url: '/Usuario/GetById/' + id,
        type: 'GET',
        success: function (response) {
            if (response.success) {
                var usuario = response.data || response.object;

                // Ocultar campos de contraseña en edición
                $('#contrasenaGroup, #confirmarContrasenaGroup').hide();
                $('#contrasenaUsuario, #confirmarContrasena').removeAttr('required');

                // Llenar formulario con datos del usuario
                $('#nombreUsuario').val(usuario.nombre);
                $('#emailUsuario').val(usuario.email);
                $('#telefonoUsuario').val(usuario.phoneNumber || '');
                $('#rolUsuario').val(usuario.rol);
                $('#estadoUsuario').val(usuario.activo.toString());
                $('#clienteAsesorUsuario').val(usuario.idClienteAsesor || '');
                $('#clienteAsesorOriginal').val(usuario.idClienteAsesor || '');
                actualizarVisibilidadClienteAsesor();

                // Guardar ID en campo oculto si no existe
                if (!$('#idUsuario').length) {
                    $('<input>').attr({
                        type: 'hidden',
                        id: 'idUsuario',
                        name: 'Id'
                    }).appendTo('#formUsuario');
                }
                $('#idUsuario').val(usuario.id);

            } else {
                mostrarError(response.message || 'Error al cargar los datos del usuario');
            }
        },
        error: function () {
            mostrarError('Error al conectar con el servidor');
        }
    });
}

function limpiarFormulario() {
    $('#formUsuario')[0].reset();
    $('#idUsuario').remove();
    $('#formUsuario').removeClass('was-validated');

    // Mostrar campos de contraseña en creación
    $('#contrasenaGroup, #confirmarContrasenaGroup').show();
    $('#contrasenaUsuario, #confirmarContrasena').attr('required', 'required');

    // Limpiar validaciones personalizadas
    $('#confirmarContrasena')[0].setCustomValidity('');
    $('#clienteAsesorUsuario').val('');
    $('#clienteAsesorOriginal').val('');
    actualizarVisibilidadClienteAsesor();
}

// ========== OPERACIONES CRUD ==========
function guardarUsuario() {
    var form = $('#formUsuario')[0];

    // Validación del formulario
    if (!form.checkValidity()) {
        form.classList.add('was-validated');
        return;
    }

    // Validar que las contraseñas coincidan (solo en creación)
    if (!$('#idUsuario').length || $('#idUsuario').val() === '') {
        const contrasena = $('#contrasenaUsuario').val();
        const confirmar = $('#confirmarContrasena').val();
        if (contrasena !== confirmar) {
            $('#confirmarContrasena')[0].setCustomValidity('Las contraseñas no coinciden');
            form.classList.add('was-validated');
            return;
        }
    }

    var rolSeleccionado = parseInt($('#rolUsuario').val());
    var acotadoCliente = esRolAcotadoCliente(rolSeleccionado);
    var idClienteSeleccionado = $('#clienteAsesorUsuario').val();
    if (acotadoCliente && !idClienteSeleccionado) {
        $('#clienteAsesorGroup').addClass('was-validated');
        $('#clienteAsesorUsuario').addClass('is-invalid');
        form.classList.add('was-validated');
        return;
    }
    $('#clienteAsesorUsuario').removeClass('is-invalid');

    var datos = {
        Id: $('#idUsuario').val() ? parseInt($('#idUsuario').val()) : 0,
        Nombre: $('#nombreUsuario').val().trim(),
        Email: $('#emailUsuario').val().trim(),
        PhoneNumber: $('#telefonoUsuario').val().trim() || null,
        Rol: rolSeleccionado,
        Activo: $('#estadoUsuario').val() === 'true',
        IdClienteAsesor: acotadoCliente && idClienteSeleccionado ? parseInt(idClienteSeleccionado) : null
    };

    // Solo incluir contraseña si es un nuevo usuario
    if (!datos.Id) {
        datos.Password = $('#contrasenaUsuario').val();
    }

    // Mostrar loading
    var submitBtn = $('#formUsuario button[type="submit"]');
    var originalText = submitBtn.html();
    submitBtn.html('<i class="ph ph-hourglass me-1"></i>' + (datos.Id ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);

    var url = datos.Id ? '/Usuario/Update' : '/Usuario/Create';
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
                if (datos.Id && acotadoCliente) {
                    var original = $('#clienteAsesorOriginal').val();
                    var destino = String(datos.IdClienteAsesor || '');
                    if (original !== destino) {
                        $.ajax({
                            url: '/Usuario/AsignarClienteAsesor',
                            type: 'POST',
                            contentType: 'application/json',
                            data: JSON.stringify({
                                IdUsuario: datos.Id,
                                IdClienteAsesor: datos.IdClienteAsesor
                            }),
                            headers: {
                                'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                            },
                            success: function (respuestaAsignacion) {
                                if (!respuestaAsignacion.success) {
                                    mostrarError(respuestaAsignacion.message || 'No se pudo asignar el cliente del asesor');
                                }
                            }
                        });
                    }
                }
                mostrarExito(response.message || (datos.Id ? 'Usuario actualizado correctamente' : 'Usuario creado correctamente'));
                $('#modalUsuario').modal('hide');
                table.ajax.reload();
            } else {
                mostrarError(response.message || 'Error al guardar el usuario');
            }
        },
        error: function (xhr, status, error) {
            mostrarError('Error al conectar con el servidor: ' + (xhr.responseJSON?.message || error));
        },
        complete: function () {
            submitBtn.html(originalText).prop('disabled', false);
        }
    });
}

function eliminarUsuario(id) {
    if (!puedeEscribirUsuario()) {
        return;
    }
    mostrarConfirmacion(
        '¿Está seguro de que desea eliminar este usuario?',
        'Eliminar Usuario'
    ).then((result) => {
        if (result.isConfirmed) {
            mostrarLoading('Eliminando usuario...');

            $.ajax({
                url: '/Usuario/Delete/' + id,
                type: 'DELETE',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    cerrarAlertas();

                    if (response.success) {
                        mostrarExito(response.message || 'Usuario eliminado correctamente');
                        table.ajax.reload();
                    } else {
                        mostrarError(response.message || 'Error al eliminar el usuario');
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
