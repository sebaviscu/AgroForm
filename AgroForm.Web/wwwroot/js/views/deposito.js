/*
 * Vista "Depósitos": CRUD de depósitos de la licencia.
 * Usa jQuery $.ajax (site.js agrega X-CSRF-TOKEN), DataTables y SweetAlert
 * mediante los helpers globales. Los datos del servidor se escapan antes de
 * interpolarse en HTML.
 */
(function (window, document, $) {
    'use strict';

    // ===== Helpers puros (testeables en Node) =====
    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function parsearId(valor) {
        if (valor === null || valor === undefined || valor === '') return 0;
        var texto = String(valor).trim();
        if (!/^\d+$/.test(texto)) return null;
        var numero = parseInt(texto, 10);
        return Number.isSafeInteger(numero) ? numero : null;
    }

    function construirPayloadDeposito(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];
        var id = parsearId(entrada.id);
        if (id === null) errores.push('El identificador del depósito es inválido.');

        var nombre = limpiarTexto(entrada.nombre);
        if (!nombre) errores.push('El nombre del depósito es obligatorio.');
        else if (nombre.length > 150) errores.push('El nombre del depósito no puede superar los 150 caracteres.');

        var direccion = limpiarTexto(entrada.direccion);
        if (direccion.length > 250) errores.push('La dirección no puede superar los 250 caracteres.');

        var observacion = limpiarTexto(entrada.observacion);
        if (observacion.length > 500) errores.push('La observación no puede superar los 500 caracteres.');

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: id,
                nombre: nombre,
                direccion: direccion || null,
                observacion: observacion || null,
                activo: entrada.activo !== false,
                esPredeterminado: !!entrada.esPredeterminado
            }
        };
    }

    var core = {
        construirPayloadDeposito: construirPayloadDeposito,
        parsearId: parsearId
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var tabla = null;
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

    function obtenerModal() {
        var elemento = document.getElementById('modalDeposito');
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) return null;
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function mostrarModal() {
        var modal = obtenerModal();
        if (modal) modal.show();
    }

    function cerrarModal() {
        var modal = obtenerModal();
        if (modal) modal.hide();
    }

    function buscarDeposito(id) {
        var clave = String(id);
        for (var i = 0; i < depositos.length; i++) {
            if (String(depositos[i].id) === clave) return depositos[i];
        }
        return null;
    }

    function renderTexto(data, type) {
        if (type !== 'display') return data;
        return data === null || data === undefined || data === '' ? '-' : escapeHtml(data);
    }

    function inicializarTabla() {
        tabla = $('#tblDepositos').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            columns: [
                {
                    data: 'nombre',
                    render: function (data, type) {
                        return renderTexto(data, type);
                    }
                },
                {
                    data: 'direccion',
                    render: function (data, type) {
                        return renderTexto(data, type);
                    }
                },
                {
                    data: 'esPredeterminado',
                    render: function (data, type) {
                        if (type !== 'display') return data ? 1 : 0;
                        return data
                            ? '<span class="badge bg-primary">Predeterminado</span>'
                            : '<span class="text-muted">-</span>';
                    }
                },
                {
                    data: 'activo',
                    render: function (data, type) {
                        if (type !== 'display') return data ? 1 : 0;
                        return data
                            ? '<span class="badge bg-success">Activo</span>'
                            : '<span class="badge bg-secondary">Inactivo</span>';
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        if (type !== 'display') return data;
                        if (!puedeEditar) return '<span class="text-muted small">Solo lectura</span>';
                        var id = escapeHtml(data);
                        var botones = '<div class="btn-group btn-group-sm">'
                            + '<button type="button" class="btn btn-outline-primary btn-editar-deposito" title="Editar" data-id="' + id + '">'
                            + '<i class="ph ph-pencil"></i></button>';
                        if (row && row.activo) {
                            botones += '<button type="button" class="btn btn-outline-secondary btn-desactivar-deposito" title="Desactivar" data-id="' + id + '">'
                                + '<i class="ph ph-eye-slash"></i></button>';
                        }
                        botones += '<button type="button" class="btn btn-outline-danger btn-eliminar-deposito" title="Eliminar" data-id="' + id + '">'
                            + '<i class="ph ph-trash"></i></button>';
                        botones += '</div>';
                        return botones;
                    }
                }
            ],
            order: [[0, 'asc']],
            pageLength: 25,
            responsive: true
        });
    }

    function cargarDepositos() {
        $.ajax({
            url: '/Deposito/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success) {
                    depositos = Array.isArray(response.listObject) ? response.listObject : [];
                    if (tabla) {
                        tabla.clear();
                        tabla.rows.add(depositos);
                        tabla.draw();
                    }
                } else {
                    mostrarError((response && response.message) || 'No se pudieron cargar los depósitos.');
                }
            },
            error: function (xhr) {
                mostrarError(mensajeError(xhr, 'No se pudieron cargar los depósitos.'));
            }
        });
    }

    function abrirAlta() {
        var form = document.getElementById('formDeposito');
        if (form) {
            form.reset();
            form.classList.remove('was-validated');
        }
        $('#depositoId').val('');
        $('#modalDepositoLabel').text('Nuevo depósito');
        $('#btnGuardarDeposito').text('Guardar');
        $('#depositoActivo').prop('checked', true);
        $('#depositoPredeterminado').prop('checked', false);
        mostrarModal();
    }

    function abrirEdicion(id) {
        var deposito = buscarDeposito(id);
        if (!deposito) {
            mostrarError('No se encontró el depósito seleccionado.');
            return;
        }
        var form = document.getElementById('formDeposito');
        if (form) form.classList.remove('was-validated');
        $('#depositoId').val(String(deposito.id));
        $('#modalDepositoLabel').text('Editar depósito');
        $('#btnGuardarDeposito').text('Guardar cambios');
        $('#depositoNombre').val(deposito.nombre || '');
        $('#depositoDireccion').val(deposito.direccion || '');
        $('#depositoObservacion').val(deposito.observacion || '');
        $('#depositoActivo').prop('checked', deposito.activo !== false);
        $('#depositoPredeterminado').prop('checked', !!deposito.esPredeterminado);
        mostrarModal();
    }

    function guardar() {
        var form = document.getElementById('formDeposito');
        if (form && !form.checkValidity()) {
            if (form) form.classList.add('was-validated');
            mostrarError('Revisá los campos obligatorios del depósito.');
            return;
        }

        var armado = core.construirPayloadDeposito({
            id: $('#depositoId').val(),
            nombre: $('#depositoNombre').val(),
            direccion: $('#depositoDireccion').val(),
            observacion: $('#depositoObservacion').val(),
            activo: $('#depositoActivo').is(':checked'),
            esPredeterminado: $('#depositoPredeterminado').is(':checked')
        });

        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }

        var esEdicion = !!armado.payload.id;
        var $btn = $('#btnGuardarDeposito');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarLoading('Guardando depósito...');

        $.ajax({
            url: esEdicion ? '/Deposito/Update' : '/Deposito/Create',
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload),
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    mostrarExito(response.message || 'Depósito guardado correctamente.');
                    cerrarModal();
                    cargarDepositos();
                } else {
                    mostrarError((response && response.message) || 'No se pudo guardar el depósito.');
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                mostrarError(mensajeError(xhr, 'No se pudo guardar el depósito.'));
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function desactivar(id) {
        var deposito = buscarDeposito(id);
        if (!deposito) {
            mostrarError('No se encontró el depósito seleccionado.');
            return;
        }

        mostrarConfirmacion(
            '¿Desactivar el depósito "' + (deposito.nombre || '') + '"? Dejará de estar disponible para nuevas operaciones, pero se conservará su historial.',
            'Desactivar depósito'
        ).then(function (result) {
            if (!result || !result.isConfirmed) return;

            var armado = core.construirPayloadDeposito({
                id: deposito.id,
                nombre: deposito.nombre,
                direccion: deposito.direccion,
                observacion: deposito.observacion,
                activo: false,
                esPredeterminado: false
            });
            if (!armado.valido) {
                mostrarError(armado.errores.join(' '));
                return;
            }

            mostrarLoading('Desactivando depósito...');
            $.ajax({
                url: '/Deposito/Update',
                type: 'PUT',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                success: function (response) {
                    cerrarAlertas();
                    if (response && response.success) {
                        mostrarExito(response.message || 'Depósito desactivado correctamente.');
                        cargarDepositos();
                    } else {
                        mostrarError((response && response.message) || 'No se pudo desactivar el depósito.');
                    }
                },
                error: function (xhr) {
                    cerrarAlertas();
                    mostrarError(mensajeError(xhr, 'No se pudo desactivar el depósito.'));
                }
            });
        });
    }

    function eliminar(id) {
        var deposito = buscarDeposito(id);
        if (!deposito) {
            mostrarError('No se encontró el depósito seleccionado.');
            return;
        }

        mostrarConfirmacion(
            '¿Eliminar el depósito "' + (deposito.nombre || '') + '"? Si tiene movimientos de stock se desactivará para conservar el historial.',
            'Eliminar depósito'
        ).then(function (result) {
            if (!result || !result.isConfirmed) return;

            mostrarLoading('Eliminando depósito...');
            $.ajax({
                url: '/Deposito/Delete/' + encodeURIComponent(String(deposito.id)),
                type: 'DELETE',
                dataType: 'json',
                success: function (response) {
                    cerrarAlertas();
                    if (response && response.success) {
                        mostrarExito(response.message || 'Depósito eliminado correctamente.');
                        cargarDepositos();
                    } else {
                        mostrarError((response && response.message) || 'No se pudo eliminar el depósito.');
                    }
                },
                error: function (xhr) {
                    cerrarAlertas();
                    mostrarError(mensajeError(xhr, 'No se pudo eliminar el depósito.'));
                }
            });
        });
    }

    $(document).ready(function () {
        puedeEditar = String($('#depositoApp').attr('data-puede-editar') || '') === 'true';
        if (!puedeEditar) {
            $('.solo-admin').addClass('d-none');
        }

        inicializarTabla();
        cargarDepositos();

        $('#btnNuevoDeposito').on('click', abrirAlta);
        $('#formDeposito').on('submit', function (evento) {
            evento.preventDefault();
            guardar();
        });
        $('#tblDepositos tbody').on('click', '.btn-editar-deposito', function () {
            abrirEdicion($(this).attr('data-id'));
        });
        $('#tblDepositos tbody').on('click', '.btn-desactivar-deposito', function () {
            desactivar($(this).attr('data-id'));
        });
        $('#tblDepositos tbody').on('click', '.btn-eliminar-deposito', function () {
            eliminar($(this).attr('data-id'));
        });
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
