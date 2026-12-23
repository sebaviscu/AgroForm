/*
 * Portal público de solo lectura: gestión de enlaces con token.
 * Usa jQuery $.ajax, DataTables, Bootstrap 5 y los helpers globales de site.js.
 * Todo dato del servidor se escapa con escapeHtml antes de insertarse como HTML.
 */
(function (window, document, $) {
    'use strict';

    var tabla = null;
    var operando = false;
    var enlaceGenerado = null;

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

    function mensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return porDefecto;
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
        var fecha = new Date(texto);
        if (isNaN(fecha.getTime())) {
            return texto;
        }
        function dos(n) { return n < 10 ? '0' + n : String(n); }
        return dos(fecha.getDate()) + '/' + dos(fecha.getMonth() + 1) + '/' + fecha.getFullYear()
            + ' ' + dos(fecha.getHours()) + ':' + dos(fecha.getMinutes());
    }

    function claseBadgeEstado(estado) {
        if (estado === 'Activo') return 'bg-success';
        if (estado === 'Expirado') return 'bg-warning text-dark';
        if (estado === 'Revocado') return 'bg-secondary';
        return 'bg-light text-dark border';
    }

    function etiquetaEstado(estado) {
        if (estado === 'Activo' || estado === 'Expirado' || estado === 'Revocado') {
            return estado;
        }
        return estado ? String(estado) : 'Desconocido';
    }

    function urlEnlaceSegura(url) {
        if (typeof url !== 'string') {
            return '';
        }
        var texto = url.trim();
        if (!texto || texto.indexOf('//') === 0) {
            return '';
        }
        if (!/^(https?:\/\/|\/)/i.test(texto)) {
            return '';
        }
        return texto;
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#portalAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#portalAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo completar la operación.';
        mostrarAlerta(texto, 'danger');
        if (typeof mostrarError === 'function') {
            mostrarError(texto);
        }
    }

    function notificarExito(mensaje) {
        var texto = mensaje || 'Operación completada correctamente.';
        mostrarAlerta(texto, 'success');
        if (typeof mostrarExito === 'function') {
            mostrarExito(texto);
        }
    }

    function mostrarCarga(mensaje) {
        if (typeof mostrarLoading === 'function') {
            mostrarLoading(mensaje);
        }
    }

    function cerrarCarga() {
        if (typeof cerrarAlertas === 'function') {
            cerrarAlertas();
        }
    }

    function resetearResultado() {
        enlaceGenerado = null;
        $('#portalResultado').addClass('d-none');
        $('#portalLinkGenerado').val('');
        $('#portalVigenciaTexto').text('');
        $('#btnAbrirLinkPortal').removeAttr('href');
    }

    function mostrarResultado(enlace) {
        var url = urlEnlaceSegura(enlace && enlace.url);
        if (!url) {
            notificarError('El servidor no devolvió un enlace público válido.');
            resetearResultado();
            return false;
        }

        enlaceGenerado = {
            id: enlace.id,
            url: url,
            diasVigencia: enlace.diasVigencia,
            fechaExpiracion: enlace.fechaExpiracion
        };
        $('#portalLinkGenerado').val(url);
        $('#btnAbrirLinkPortal').attr('href', url);

        var texto = '';
        if (enlace.diasVigencia > 0) {
            texto = 'Vigencia: ' + enlace.diasVigencia + ' días.';
        }
        var expira = formatearFechaHora(enlace.fechaExpiracion);
        if (expira !== '—') {
            texto += (texto ? ' ' : '') + 'Vence: ' + expira + '.';
        }
        $('#portalVigenciaTexto').text(texto);
        $('#portalResultado').removeClass('d-none');
        return true;
    }

    function inicializarTabla() {
        if (!$.fn || !$.fn.DataTable) {
            return;
        }
        tabla = $('#tblEnlacesPortal').DataTable({
            language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
            data: [],
            pageLength: 25,
            order: [[2, 'desc']],
            columns: [
                {
                    data: 'nombreCampania',
                    render: function (data) { return esc(data || '-'); }
                },
                {
                    data: 'nombreCampo',
                    render: function (data) { return esc(data || 'Todos los campos'); }
                },
                {
                    data: 'fechaCreacion',
                    render: function (data) { return esc(formatearFechaHora(data)); }
                },
                {
                    data: 'fechaExpiracion',
                    render: function (data) { return esc(formatearFechaHora(data)); }
                },
                {
                    data: 'estado',
                    render: function (data) {
                        return '<span class="badge ' + claseBadgeEstado(data) + '">' + esc(etiquetaEstado(data)) + '</span>';
                    }
                },
                {
                    data: 'ultimoAcceso',
                    render: function (data) {
                        return data ? esc(formatearFechaHora(data)) : '<span class="text-muted">Sin accesos</span>';
                    }
                },
                {
                    data: 'id',
                    orderable: false,
                    className: 'text-center',
                    render: function (data, type, row) {
                        var id = enteroPositivo(data);
                        if (!id) {
                            return '<span class="text-muted">—</span>';
                        }
                        if (row && row.estado === 'Activo' && row.revocado !== true) {
                            return '<button type="button" class="btn btn-sm btn-outline-danger btn-revocar-enlace-portal" data-id="'
                                + esc(id) + '"><i class="ph ph-prohibit me-1"></i>Revocar</button>';
                        }
                        return '<span class="text-muted small">—</span>';
                    }
                }
            ]
        });
    }

    function cargarCampañas() {
        $.ajax({
            url: '/Campania/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                var campanias = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                if (response && response.success === false) {
                    mostrarAlerta(response.message || 'No se pudieron cargar las campañas.', 'danger');
                }

                var $campania = $('#portalCampania');
                var $filtro = $('#portalFiltroCampania');
                $campania.empty();
                $filtro.empty();
                $campania.append($('<option>').val('').text('Seleccioná una campaña...'));
                $filtro.append($('<option>').val('').text('Todas las campañas'));

                if (campanias.length === 0) {
                    $campania.append($('<option>').val('').text('No hay campañas disponibles'));
                    return;
                }

                for (var i = 0; i < campanias.length; i++) {
                    var campania = campanias[i] || {};
                    var id = enteroPositivo(campania.id);
                    if (!id) {
                        continue;
                    }
                    var nombre = campania.nombre || ('Campaña ' + id);
                    $campania.append($('<option>').val(String(id)).text(nombre));
                    $filtro.append($('<option>').val(String(id)).text(nombre));
                }

                var actual = enteroPositivo($('#portalAdminApp').attr('data-campania-actual'));
                if (actual && $campania.find('option[value="' + actual + '"]').length > 0) {
                    $campania.val(String(actual));
                }
            },
            error: function (xhr) {
                mostrarAlerta(mensajeError(xhr, 'No se pudieron cargar las campañas.'), 'danger');
                $('#portalCampania').empty().append($('<option>').val('').text('No se pudieron cargar las campañas'));
            }
        });
    }

    function cargarCampos() {
        $.ajax({
            url: '/Campo/GetAll',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                var campos = response && response.success && Array.isArray(response.listObject)
                    ? response.listObject
                    : [];
                var $campo = $('#portalCampo');
                $campo.empty();
                $campo.append($('<option>').val('').text('Todos los campos de la campaña'));
                for (var i = 0; i < campos.length; i++) {
                    var campo = campos[i] || {};
                    var id = enteroPositivo(campo.id);
                    if (!id) {
                        continue;
                    }
                    $campo.append($('<option>').val(String(id)).text(campo.nombre || ('Campo ' + id)));
                }
                if (response && response.success === false) {
                    mostrarAlerta(response.message || 'No se pudieron cargar los campos.', 'warning');
                }
            },
            error: function (xhr) {
                mostrarAlerta(mensajeError(xhr, 'No se pudieron cargar los campos.'), 'warning');
            }
        });
    }

    function cargarEnlaces() {
        var idCampania = enteroPositivo($('#portalFiltroCampania').val());
        var datos = idCampania ? { idCampania: idCampania } : {};

        $.ajax({
            url: '/Portal/Listar',
            type: 'GET',
            dataType: 'json',
            data: datos,
            success: function (response) {
                if (!response || response.success !== true) {
                    notificarError(response && response.message
                        ? response.message
                        : 'No se pudieron listar los enlaces del portal.');
                    return;
                }
                var enlaces = Array.isArray(response.listObject) ? response.listObject : [];
                if (tabla) {
                    tabla.clear().rows.add(enlaces).draw();
                }
                $('#portalListaVacia').toggleClass('d-none', enlaces.length > 0);
            },
            error: function (xhr) {
                notificarError(mensajeError(xhr, 'No se pudieron listar los enlaces del portal.'));
            }
        });
    }

    function crearEnlace() {
        if (operando) {
            return;
        }

        var idCampania = enteroPositivo($('#portalCampania').val());
        if (!idCampania) {
            notificarError('Seleccioná una campaña para generar el enlace.');
            return;
        }

        var diasTexto = String($('#portalDiasVigencia').val() || '').trim();
        if (!/^\d+$/.test(diasTexto)) {
            notificarError('Ingresá una vigencia numérica entre 1 y 365 días.');
            return;
        }
        var dias = parseInt(diasTexto, 10);
        if (dias < 1 || dias > 365) {
            notificarError('La vigencia debe estar entre 1 y 365 días.');
            return;
        }

        var campoTexto = String($('#portalCampo').val() || '').trim();
        var idCampo = null;
        if (campoTexto !== '') {
            idCampo = enteroPositivo(campoTexto);
            if (!idCampo) {
                notificarError('El campo seleccionado no es válido.');
                return;
            }
        }

        var payload = {
            idCampania: idCampania,
            idCampo: idCampo,
            diasVigencia: dias
        };

        operando = true;
        ocultarAlerta();
        $('#btnCrearEnlacePortal').prop('disabled', true);
        mostrarCarga('Generando enlace público...');

        $.ajax({
            url: '/Portal/Crear',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            headers: cabecerasCsrf(),
            data: JSON.stringify(payload),
            success: function (response) {
                operando = false;
                $('#btnCrearEnlacePortal').prop('disabled', false);
                cerrarCarga();
                if (!response || response.success !== true || !response.object) {
                    notificarError(response && response.message
                        ? response.message
                        : 'No se pudo crear el enlace del portal.');
                    return;
                }
                resetearResultado();
                if (!mostrarResultado(response.object)) {
                    return;
                }
                notificarExito(response.message || 'Enlace público creado correctamente.');
                cargarEnlaces();
            },
            error: function (xhr) {
                operando = false;
                $('#btnCrearEnlacePortal').prop('disabled', false);
                cerrarCarga();
                notificarError(mensajeError(xhr, 'No se pudo crear el enlace del portal.'));
            }
        });
    }

    function copiarEnlace() {
        var url = String($('#portalLinkGenerado').val() || '').trim();
        if (!url) {
            notificarError('No hay enlace para copiar.');
            return;
        }

        function copiarConFallback() {
            var area = document.createElement('textarea');
            area.value = url;
            area.setAttribute('readonly', '');
            area.style.position = 'fixed';
            area.style.left = '-9999px';
            document.body.appendChild(area);
            area.select();
            var copiado = false;
            try {
                copiado = document.execCommand('copy');
            } catch (e) {
                copiado = false;
            }
            document.body.removeChild(area);
            if (copiado) {
                notificarExito('Enlace copiado.');
            } else {
                notificarError('No se pudo copiar el enlace. Copialo manualmente.');
            }
        }

        if (window.navigator && window.navigator.clipboard && typeof window.navigator.clipboard.writeText === 'function') {
            window.navigator.clipboard.writeText(url).then(function () {
                notificarExito('Enlace copiado.');
            }).catch(function () {
                copiarConFallback();
            });
            return;
        }
        copiarConFallback();
    }

    function revocarEnlace(idValor) {
        if (operando) {
            return;
        }
        var id = enteroPositivo(idValor);
        if (!id) {
            notificarError('El enlace indicado no es válido.');
            return;
        }

        var confirmacion = typeof mostrarConfirmacion === 'function'
            ? mostrarConfirmacion('¿Revocar este enlace? Dejará de funcionar inmediatamente.', 'Revocar enlace')
            : Promise.resolve({ isConfirmed: false });

        confirmacion.then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return;
            }

            operando = true;
            ocultarAlerta();
            mostrarCarga('Revocando enlace...');
            $.ajax({
                url: '/Portal/Revocar',
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                headers: cabecerasCsrf(),
                data: JSON.stringify({ id: id }),
                success: function (response) {
                    operando = false;
                    cerrarCarga();
                    if (!response || response.success !== true) {
                        notificarError(response && response.message
                            ? response.message
                            : 'No se pudo revocar el enlace del portal.');
                        return;
                    }
                    if (enlaceGenerado && String(enlaceGenerado.id) === String(id)) {
                        resetearResultado();
                    }
                    notificarExito(response.message || 'Enlace del portal revocado correctamente.');
                    cargarEnlaces();
                },
                error: function (xhr) {
                    operando = false;
                    cerrarCarga();
                    notificarError(mensajeError(xhr, 'No se pudo revocar el enlace del portal.'));
                }
            });
        });
    }

    function inicializar() {
        $('#formEnlacePortal').on('submit', function (evento) {
            evento.preventDefault();
            crearEnlace();
        });
        $('#btnCopiarLinkPortal').on('click', copiarEnlace);
        $('#btnRefrescarEnlacesPortal').on('click', cargarEnlaces);
        $('#portalFiltroCampania').on('change', cargarEnlaces);
        $('#tblEnlacesPortal tbody').on('click', '.btn-revocar-enlace-portal', function () {
            revocarEnlace($(this).attr('data-id'));
        });
    }

    $(document).ready(function () {
        inicializarTabla();
        inicializar();
        cargarCampañas();
        cargarCampos();
        cargarEnlaces();
    });

    window.PortalAdmin = {
        cargarEnlaces: cargarEnlaces,
        crearEnlace: crearEnlace,
        copiarEnlace: copiarEnlace,
        revocarEnlace: revocarEnlace
    };
})(window, document, jQuery);
