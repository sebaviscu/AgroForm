/*
 * Vista "Precios de grano": CRUD de precio de grano por campaña y cultivo.
 * Usa jQuery $.ajax (site.js agrega X-CSRF-TOKEN si falta) y los helpers
 * globales de SweetAlert/Toastr. La lógica pura vive en precioGrano-core.js.
 */
(function (window, document, $) {
    'use strict';

    var table = null;

    function core() {
        return window.PrecioGranoCore;
    }

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function mostrarErrorDeRespuesta(xhr, mensajePorDefecto) {
        var mensaje = xhr && xhr.responseJSON && xhr.responseJSON.message
            ? String(xhr.responseJSON.message)
            : mensajePorDefecto;
        mostrarError(mensaje);
    }

    function obtenerModal() {
        var elemento = document.getElementById('modalPrecioGrano');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function abrirModal() {
        var modal = obtenerModal();
        if (modal) {
            modal.show();
        }
    }

    function cerrarModal() {
        var modal = obtenerModal();
        if (modal) {
            modal.hide();
        }
    }

    function cargarCultivos(valorSeleccionado) {
        $.ajax({
            url: '/Cultivo/GetVisible',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                var $select = $('#idCultivo');
                $select.empty();
                $select.append($('<option>').val('').text('Seleccione un cultivo...'));

                if (response && response.success && Array.isArray(response.listObject)) {
                    response.listObject.forEach(function (cultivo) {
                        $select.append($('<option>').val(String(cultivo.id)).text(String(cultivo.nombre || '')));
                    });
                }

                if (valorSeleccionado !== undefined && valorSeleccionado !== null) {
                    $select.val(String(valorSeleccionado));
                }
            }
        });
    }

    function hoyIso() {
        var hoy = new Date();
        var mes = String(hoy.getMonth() + 1).padStart(2, '0');
        var dia = String(hoy.getDate()).padStart(2, '0');
        return hoy.getFullYear() + '-' + mes + '-' + dia;
    }

    function prepararAlta() {
        var form = document.getElementById('formPrecioGrano');
        if (form) {
            form.reset();
        }
        $('#formPrecioGrano').removeClass('was-validated');
        $('#idPrecioGrano').val('');
        $('#modalPrecioGranoLabel').text('Nuevo precio de grano');
        $('#btnGuardarPrecioGrano').text('Guardar');
        $('#fechaVigencia').val(hoyIso());
        cargarCultivos();
        abrirModal();
    }

    function prepararEdicion(id) {
        var fila = null;
        if (table) {
            var filas = table.rows(function (indice, data) {
                return String(data.id) === String(id);
            }).data();
            fila = filas && filas.length > 0 ? filas[0] : null;
        }

        if (!fila) {
            mostrarError('No se encontró el precio de grano seleccionado.');
            return;
        }

        $('#formPrecioGrano').removeClass('was-validated');
        $('#idPrecioGrano').val(String(fila.id));
        $('#modalPrecioGranoLabel').text('Editar precio de grano');
        $('#btnGuardarPrecioGrano').text('Guardar cambios');
        cargarCultivos(fila.idCultivo);
        $('#precioTonelada').val(String(fila.precioTonelada));
        $('#monedaPrecio').val(fila.esDolar ? 'USD' : 'ARS');
        $('#fechaVigencia').val(fila.fechaVigencia ? String(fila.fechaVigencia).slice(0, 10) : '');
        abrirModal();
    }

    function guardar() {
        var form = document.getElementById('formPrecioGrano');
        if (form && !form.checkValidity()) {
            form.classList.add('was-validated');
            return;
        }

        var idActual = $('#idPrecioGrano').val();
        var datos = {
            id: idActual ? idActual : 0,
            idCultivo: $('#idCultivo').val(),
            precioTonelada: $('#precioTonelada').val(),
            esDolar: $('#monedaPrecio').val() === 'USD',
            fechaVigencia: $('#fechaVigencia').val()
        };

        var armado = core().construirSolicitudGuardado(datos, obtenerTokenCsrf());
        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                if (response && response.success) {
                    mostrarExito(response.message || 'Precio de grano guardado correctamente.');
                    cerrarModal();
                    if (table) {
                        table.ajax.reload();
                    }
                } else {
                    mostrarError((response && response.message) || 'No se pudo guardar el precio de grano.');
                }
            },
            error: function (xhr) {
                mostrarErrorDeRespuesta(xhr, 'No se pudo guardar el precio de grano.');
            }
        });
    }

    function eliminar(id) {
        mostrarConfirmacion(
            '¿Está seguro de que desea eliminar este precio de grano?',
            'Eliminar precio'
        ).then(function (result) {
            if (!result || !result.isConfirmed) {
                return;
            }

            var armado = core().construirSolicitudEliminar(id, obtenerTokenCsrf());
            if (!armado.valido) {
                mostrarError(armado.errores.join(' '));
                return;
            }

            $.ajax({
                url: armado.solicitud.url,
                type: armado.solicitud.type,
                dataType: armado.solicitud.dataType,
                headers: armado.solicitud.headers,
                success: function (response) {
                    if (response && response.success) {
                        mostrarExito(response.message || 'Precio de grano eliminado correctamente.');
                        if (table) {
                            table.ajax.reload();
                        }
                    } else {
                        mostrarError((response && response.message) || 'No se pudo eliminar el precio de grano.');
                    }
                },
                error: function (xhr) {
                    mostrarErrorDeRespuesta(xhr, 'No se pudo eliminar el precio de grano.');
                }
            });
        });
    }

    function inicializarTabla() {
        table = $('#tblPreciosGrano').DataTable({
            language: {
                search: 'Buscar:',
                lengthMenu: 'Mostrar _MENU_ registros',
                info: 'Mostrando _START_ a _END_ de _TOTAL_ registros',
                infoEmpty: 'Mostrando 0 a 0 de 0 registros',
                infoFiltered: '(filtrado de _MAX_ registros)',
                zeroRecords: 'No se encontraron precios configurados',
                emptyTable: 'No hay precios configurados para la campaña activa',
                paginate: {
                    first: 'Primero',
                    last: 'Último',
                    next: 'Siguiente',
                    previous: 'Anterior'
                }
            },
            ajax: {
                url: '/PrecioGrano/GetAllDataTable',
                type: 'GET',
                dataType: 'json',
                dataSrc: function (response) {
                    return response && response.success && Array.isArray(response.data) ? response.data : [];
                }
            },
            columns: [
                {
                    data: 'cultivoNombre',
                    render: DataTable.render.text()
                },
                {
                    data: 'precioTonelada',
                    className: 'text-end',
                    render: function (data, type, row) {
                        if (type !== 'display') {
                            return data;
                        }
                        return row && row.esDolar
                            ? core().formatearUSD(data)
                            : core().formatearARS(data);
                    }
                },
                {
                    data: 'precioToneladaARS',
                    className: 'text-end',
                    render: function (data, type) {
                        return type === 'display' ? core().formatearARS(data) : data;
                    }
                },
                {
                    data: 'precioToneladaUSD',
                    className: 'text-end',
                    render: function (data, type) {
                        return type === 'display' ? core().formatearUSD(data) : data;
                    }
                },
                {
                    data: 'fechaVigencia',
                    render: function (data, type) {
                        return type === 'display' ? core().formatearFechaVigencia(data) : data;
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return '<div class="btn-group btn-group-sm">'
                            + '<button type="button" class="btn btn-outline-primary btn-editar-precio" title="Editar" data-id="' + escapeHtml(data) + '"><i class="ph ph-pencil"></i></button>'
                            + '<button type="button" class="btn btn-outline-danger btn-eliminar-precio" title="Eliminar" data-id="' + escapeHtml(data) + '"><i class="ph ph-trash"></i></button>'
                            + '</div>';
                    }
                }
            ],
            order: [[0, 'asc']],
            pageLength: 25,
            responsive: true
        });
    }

    $(document).ready(function () {
        inicializarTabla();
        cargarCultivos();
        $('#btnNuevoPrecio').on('click', prepararAlta);
        $('#btnGuardarPrecioGrano').on('click', guardar);
        $('#formPrecioGrano').on('submit', function (evento) {
            evento.preventDefault();
            guardar();
        });
        $('#tblPreciosGrano tbody').on('click', '.btn-editar-precio', function () {
            prepararEdicion($(this).data('id'));
        });
        $('#tblPreciosGrano tbody').on('click', '.btn-eliminar-precio', function () {
            eliminar($(this).data('id'));
        });
    });
})(window, document, jQuery);
