/*
 * Vista "Cartera de clientes": CRUD de clientes del asesor y asignación de
 * campos de la licencia. Usa jQuery ($.ajax), el header CSRF X-CSRF-TOKEN,
 * SweetAlert y los helpers globales de site.js. Todo dato dinámico se escapa
 * con escapeHtml antes de interpolarlo en HTML.
 */
(function (window, document, $) {
    'use strict';

    var inicializado = false;
    var clientesActuales = [];
    var camposDisponibles = [];
    var clienteCamposActual = null;
    var clienteMarcaActual = null;
    var marcaClienteActual = null;
    var marcaClienteSecuencia = 0;
    var guardandoMarcaCliente = false;
    var subiendoLogoMarcaCliente = false;
    var eliminandoLogoMarcaCliente = false;

    var MAX_NOMBRE = 200;
    var MAX_CUIT = 20;
    var MAX_CONTACTO = 200;
    var MAX_EMAIL = 200;
    var MAX_TELEFONO = 50;
    var MAX_OBSERVACION = 1000;
    var RE_EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    var RE_CUIT = /^[0-9-]+$/;
    var RE_CONTROL = /[\u0000-\u001F\u007F]/;
    var RE_ENTERO_POSITIVO = /^[1-9]\d*$/;

    // ============================================================
    // Lógica pura (exportada para tests)
    // ============================================================

    function textoPlano(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    // Reutiliza el escapeHtml global de site.js; si no está disponible
    // (typeof escapeHtml !== 'function'), usa el fallback local.
    var escapeHtml = (typeof window !== 'undefined' && typeof window.escapeHtml === 'function')
        ? window.escapeHtml
        : (function () {
            function escapeHtml(valor) {
                if (valor === null || valor === undefined) {
                    return '';
                }
                return String(valor)
                    .replace(/&/g, '&amp;')
                    .replace(/</g, '&lt;')
                    .replace(/>/g, '&gt;')
                    .replace(/"/g, '&quot;')
                    .replace(/'/g, '&#39;')
                    .replace(/`/g, '&#96;');
            }
            return escapeHtml;
        })();

    function normalizarId(valor, permitirCero) {
        if (typeof valor === 'number') {
            if (!Number.isInteger(valor) || !Number.isSafeInteger(valor) || valor < 0) {
                return null;
            }
            if (valor === 0) {
                return permitirCero ? 0 : null;
            }
            return valor;
        }

        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (texto === '') {
                return permitirCero ? 0 : null;
            }
            if (texto === '0') {
                return permitirCero ? 0 : null;
            }
            if (!RE_ENTERO_POSITIVO.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            return Number.isSafeInteger(numero) ? numero : null;
        }

        return null;
    }

    function normalizarDecimal(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return null;
        }
        var numero = Number(valor);
        return Number.isFinite(numero) ? numero : null;
    }

    function formatearHectareas(valor) {
        var numero = normalizarDecimal(valor);
        if (numero === null) {
            return '-';
        }
        return numero.toFixed(2).replace('.', ',') + ' ha';
    }

    function validarCliente(datos) {
        if (!datos || typeof datos !== 'object' || Array.isArray(datos)) {
            return {
                valido: false,
                id: null,
                nombre: '',
                cuit: '',
                contacto: '',
                email: '',
                telefono: '',
                observacion: '',
                activo: true,
                errores: ['Los datos del cliente son inválidos.']
            };
        }

        var errores = [];
        var idBruto = (datos.id === undefined || datos.id === null) ? 0 : datos.id;
        var id = normalizarId(idBruto, true);
        if (id === null) {
            errores.push('El identificador del cliente es inválido.');
        }

        var nombre = textoPlano(datos.nombre).trim();
        if (!nombre) {
            errores.push('Ingresá el nombre del cliente.');
        } else if (nombre.length > MAX_NOMBRE) {
            errores.push('El nombre del cliente no puede superar los 200 caracteres.');
        } else if (RE_CONTROL.test(nombre)) {
            errores.push('El nombre del cliente contiene caracteres inválidos.');
        }

        var cuit = textoPlano(datos.cuit).trim();
        if (cuit) {
            if (cuit.length > MAX_CUIT) {
                errores.push('El CUIT no puede superar los 20 caracteres.');
            } else if (!RE_CUIT.test(cuit)) {
                errores.push('El CUIT solo puede contener números y guiones.');
            }
        }

        var contacto = textoPlano(datos.contacto).trim();
        if (contacto.length > MAX_CONTACTO) {
            errores.push('El contacto no puede superar los 200 caracteres.');
        } else if (RE_CONTROL.test(contacto)) {
            errores.push('El contacto contiene caracteres inválidos.');
        }

        var email = textoPlano(datos.email).trim();
        if (email && (email.length > MAX_EMAIL || !RE_EMAIL.test(email))) {
            errores.push('Ingresá un email válido.');
        }

        var telefono = textoPlano(datos.telefono).trim();
        if (telefono && (telefono.length > MAX_TELEFONO || RE_CONTROL.test(telefono))) {
            errores.push('El teléfono no es válido (máximo 50 caracteres).');
        }

        var observacion = textoPlano(datos.observacion).trim();
        if (observacion.length > MAX_OBSERVACION) {
            errores.push('La observación no puede superar los 1000 caracteres.');
        }

        var activo = (datos.activo === undefined || datos.activo === null) ? true : datos.activo === true;

        return {
            valido: errores.length === 0,
            id: id === null ? 0 : id,
            nombre: nombre,
            cuit: cuit,
            contacto: contacto,
            email: email,
            telefono: telefono,
            observacion: observacion,
            activo: activo,
            errores: errores
        };
    }

    function construirPayloadCliente(datos) {
        var validacion = validarCliente(datos);
        if (!validacion.valido) {
            return { valido: false, payload: null, errores: validacion.errores };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: validacion.id,
                nombre: validacion.nombre,
                cuit: validacion.cuit,
                contacto: validacion.contacto,
                email: validacion.email,
                telefono: validacion.telefono,
                activo: validacion.activo,
                observacion: validacion.observacion
            }
        };
    }

    function construirHeaders(tokenCsrf) {
        var headers = {};
        if (typeof tokenCsrf === 'string' && tokenCsrf.trim() !== '') {
            headers['X-CSRF-TOKEN'] = tokenCsrf.trim();
        }
        return headers;
    }

    function construirSolicitudListar(activo) {
        var url = '/ClienteAsesor/Listar';
        if (activo === true || activo === 'true') {
            url += '?activo=true';
        } else if (activo === false || activo === 'false') {
            url += '?activo=false';
        }
        return { url: url, type: 'GET', dataType: 'json' };
    }

    function construirSolicitudObtenerCampos() {
        return { url: '/ClienteAsesor/ObtenerCampos', type: 'GET', dataType: 'json' };
    }

    function construirSolicitudGuardar(datos, tokenCsrf) {
        var armado = construirPayloadCliente(datos);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }

        var esEdicion = armado.payload.id > 0;
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: esEdicion ? '/ClienteAsesor/Update' : '/ClienteAsesor/Create',
                type: esEdicion ? 'PUT' : 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudEliminar(id, tokenCsrf) {
        var idNormalizado = normalizarId(id, false);
        if (idNormalizado === null) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del cliente es inválido.']
            };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/ClienteAsesor/Delete/' + idNormalizado,
                type: 'DELETE',
                dataType: 'json',
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudAsignacion(url, idCliente, idCampo, tokenCsrf) {
        var clienteNormalizado = normalizarId(idCliente, false);
        var campoNormalizado = normalizarId(idCampo, false);
        if (clienteNormalizado === null || campoNormalizado === null) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El cliente y el campo son obligatorios.']
            };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: url,
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify({ idCliente: clienteNormalizado, idCampo: campoNormalizado }),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudAsignarCampo(idCliente, idCampo, tokenCsrf) {
        return construirSolicitudAsignacion('/ClienteAsesor/AsignarCampo', idCliente, idCampo, tokenCsrf);
    }

    function construirSolicitudQuitarCampo(idCliente, idCampo, tokenCsrf) {
        return construirSolicitudAsignacion('/ClienteAsesor/QuitarCampo', idCliente, idCampo, tokenCsrf);
    }

    // ============================================================
    // Marca por cliente (reutiliza la validación pura de marcaAsesor-core.js)
    // ============================================================

    function coreMarca() {
        return (typeof window !== 'undefined' && window.MarcaAsesorCore) ? window.MarcaAsesorCore : null;
    }

    function validarMarcaCliente(datos) {
        var core = coreMarca();
        if (!core || typeof core.validarMarca !== 'function') {
            return {
                valido: false,
                nombreComercial: '',
                emailContacto: '',
                telefonoContacto: '',
                colorPrimario: '',
                colorSecundario: '',
                textoPie: '',
                errores: ['No se pudo cargar la validación de la marca.']
            };
        }
        return core.validarMarca(datos);
    }

    function construirPayloadMarcaCliente(datos) {
        var core = coreMarca();
        if (!core || typeof core.construirPayloadMarca !== 'function') {
            return { valido: false, payload: null, errores: ['No se pudo cargar la validación de la marca.'] };
        }
        return core.construirPayloadMarca(datos);
    }

    function normalizarColorHexMarcaCliente(valor) {
        var core = coreMarca();
        if (core && typeof core.normalizarColorHex === 'function') {
            return core.normalizarColorHex(valor);
        }
        return '';
    }

    function urlMarcaCliente(recurso, idClienteAsesor) {
        var id = normalizarId(idClienteAsesor, false);
        if (id === null) {
            return null;
        }
        return '/MarcaAsesor/' + recurso + '?idClienteAsesor=' + encodeURIComponent(String(id));
    }

    function construirUrlMarcaCliente(idClienteAsesor) {
        return urlMarcaCliente('Get', idClienteAsesor);
    }

    function construirUrlLogoMarcaCliente(idClienteAsesor, tieneLogo, logoVersion) {
        if (tieneLogo !== true) {
            return '';
        }
        var url = urlMarcaCliente('Logo', idClienteAsesor);
        if (!url) {
            return '';
        }
        var version = textoPlano(logoVersion).trim();
        if (version) {
            url += '&v=' + encodeURIComponent(version);
        }
        return url;
    }

    function construirSolicitudObtenerMarcaCliente(idClienteAsesor) {
        var url = construirUrlMarcaCliente(idClienteAsesor);
        if (!url) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del cliente es inválido.']
            };
        }
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: url,
                type: 'GET',
                dataType: 'json'
            }
        };
    }

    function construirSolicitudGuardarMarcaCliente(idClienteAsesor, datos, tokenCsrf) {
        var url = urlMarcaCliente('Guardar', idClienteAsesor);
        if (!url) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del cliente es inválido.']
            };
        }
        var armado = construirPayloadMarcaCliente(datos);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: url,
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudSubirLogoMarcaCliente(idClienteAsesor, archivo, tokenCsrf, FormDataImpl) {
        var url = urlMarcaCliente('SubirLogo', idClienteAsesor);
        if (!url) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del cliente es inválido.']
            };
        }
        var core = coreMarca();
        if (!core || typeof core.construirSolicitudSubirLogo !== 'function') {
            return {
                valido: false,
                solicitud: null,
                errores: ['No se pudo cargar la validación del logo.']
            };
        }
        var armado = core.construirSolicitudSubirLogo(archivo, tokenCsrf, FormDataImpl);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: url,
                type: armado.solicitud.type,
                data: armado.solicitud.data,
                processData: armado.solicitud.processData,
                contentType: armado.solicitud.contentType,
                dataType: armado.solicitud.dataType,
                headers: armado.solicitud.headers
            }
        };
    }

    function construirSolicitudEliminarLogoMarcaCliente(idClienteAsesor, tokenCsrf) {
        var url = urlMarcaCliente('EliminarLogo', idClienteAsesor);
        if (!url) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del cliente es inválido.']
            };
        }
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: url,
                type: 'DELETE',
                dataType: 'json',
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function normalizarMarcaCliente(obj) {
        var datos = obj && typeof obj === 'object' && !Array.isArray(obj) ? obj : {};
        var idCliente = normalizarId(datos.idClienteAsesor, false);
        return {
            nombreComercial: textoPlano(datos.nombreComercial),
            emailContacto: textoPlano(datos.emailContacto),
            telefonoContacto: textoPlano(datos.telefonoContacto),
            colorPrimario: textoPlano(datos.colorPrimario),
            colorSecundario: textoPlano(datos.colorSecundario),
            textoPie: textoPlano(datos.textoPie),
            tieneLogo: datos.tieneLogo === true,
            logoVersion: textoPlano(datos.logoVersion),
            idClienteAsesor: idCliente === null ? 0 : idCliente
        };
    }

    function interpretarMarcaCliente(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo procesar la marca del cliente.';
            return { ok: false, mensaje: mensajeError, marca: null };
        }
        var obj = respuesta.object && typeof respuesta.object === 'object' && !Array.isArray(respuesta.object)
            ? respuesta.object
            : null;
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            marca: obj ? normalizarMarcaCliente(obj) : null
        };
    }

    function normalizarCampo(obj) {
        var datos = obj && typeof obj === 'object' && !Array.isArray(obj) ? obj : {};
        var id = normalizarId(datos.id, false);
        return {
            id: id === null ? 0 : id,
            nombre: textoPlano(datos.nombre),
            superficieHectareas: normalizarDecimal(datos.superficieHectareas)
        };
    }

    function normalizarCliente(obj) {
        var datos = obj && typeof obj === 'object' && !Array.isArray(obj) ? obj : {};
        var id = normalizarId(datos.id, false);
        var campos = Array.isArray(datos.campos)
            ? datos.campos.map(normalizarCampo).filter(function (campo) { return campo.id > 0; })
            : [];
        var cantidad = Number(datos.cantidadCampos);
        if (!Number.isFinite(cantidad) || cantidad < 0) {
            cantidad = campos.length;
        }
        return {
            id: id === null ? 0 : id,
            nombre: textoPlano(datos.nombre),
            cuit: textoPlano(datos.cuit),
            contacto: textoPlano(datos.contacto),
            email: textoPlano(datos.email),
            telefono: textoPlano(datos.telefono),
            observacion: textoPlano(datos.observacion),
            activo: datos.activo === true,
            cantidadCampos: cantidad,
            superficieTotalHectareas: normalizarDecimal(datos.superficieTotalHectareas),
            campos: campos
        };
    }

    function interpretarCliente(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo procesar el cliente.';
            return { ok: false, mensaje: mensajeError, cliente: null };
        }

        var obj = respuesta.object && typeof respuesta.object === 'object' && !Array.isArray(respuesta.object)
            ? respuesta.object
            : null;

        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            cliente: obj ? normalizarCliente(obj) : null
        };
    }

    function interpretarLista(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudieron obtener los clientes.';
            return { ok: false, mensaje: mensajeError, clientes: [] };
        }

        var lista = Array.isArray(respuesta.listObject) ? respuesta.listObject : [];
        var clientes = lista.map(normalizarCliente).filter(function (cliente) { return cliente.id > 0; });

        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            clientes: clientes
        };
    }

    function interpretarCampos(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudieron obtener los campos.';
            return { ok: false, mensaje: mensajeError, campos: [] };
        }

        var lista = Array.isArray(respuesta.listObject) ? respuesta.listObject : [];
        var campos = lista.map(normalizarCampo).filter(function (campo) { return campo.id > 0; });

        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            campos: campos
        };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensajePorDefecto = porDefecto || 'Error al conectar con el servidor.';
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return mensajePorDefecto;
    }

    // ============================================================
    // DOM y AJAX
    // ============================================================

    function obtenerTokenCsrf() {
        var token = $('input[name="__RequestVerificationToken"]').val();
        return token ? String(token) : '';
    }

    function esAdmin() {
        return $('#clienteAsesorApp').attr('data-es-admin') === 'true';
    }

    function mostrarAlerta(mensaje, tipo) {
        $('#clienteAsesorAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlerta() {
        $('#clienteAsesorAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarError(mensaje) {
        var texto = mensaje || 'No se pudo procesar la operación.';
        mostrarAlerta(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function notificarExito(mensaje) {
        mostrarAlerta(mensaje, 'success');
        if (typeof window.mostrarExito === 'function') {
            window.mostrarExito(mensaje);
        }
    }

    function mostrarCarga(mensaje) {
        if (typeof window.mostrarLoading === 'function') {
            window.mostrarLoading(mensaje);
        }
    }

    function ocultarCarga() {
        if (typeof window.cerrarAlertas === 'function') {
            window.cerrarAlertas();
        } else if (window.Swal && typeof window.Swal.close === 'function') {
            window.Swal.close();
        }
    }

    function obtenerModal(id) {
        var elemento = document.getElementById(id);
        if (!elemento || !window.bootstrap || !window.bootstrap.Modal) {
            return null;
        }
        return window.bootstrap.Modal.getOrCreateInstance(elemento);
    }

    function abrirModal(id) {
        var modal = obtenerModal(id);
        if (modal) {
            modal.show();
        }
    }

    function cerrarModal(id) {
        var modal = obtenerModal(id);
        if (modal) {
            modal.hide();
        }
    }

    function renderizarClientes(clientes) {
        var html = '';
        if (!clientes || clientes.length === 0) {
            html = '<tr><td colspan="7" class="text-center text-muted">No hay clientes cargados.</td></tr>';
        } else {
            clientes.forEach(function (cliente) {
                var cuit = cliente.cuit ? escapeHtml(cliente.cuit) : '<span class="text-muted">-</span>';
                var contacto = cliente.contacto ? escapeHtml(cliente.contacto) : '<span class="text-muted">-</span>';
                var medias = [];
                if (cliente.email) {
                    medias.push(escapeHtml(cliente.email));
                }
                if (cliente.telefono) {
                    medias.push(escapeHtml(cliente.telefono));
                }
                var mediaHtml = medias.length ? medias.join('<br>') : '<span class="text-muted">-</span>';
                var estado = cliente.activo
                    ? '<span class="badge text-bg-success">Activo</span>'
                    : '<span class="badge text-bg-secondary">Inactivo</span>';
                var camposHtml = escapeHtml(cliente.cantidadCampos);
                if (cliente.superficieTotalHectareas !== null) {
                    camposHtml += ' · ' + escapeHtml(formatearHectareas(cliente.superficieTotalHectareas));
                }
                var acciones = '';
                if (esAdmin()) {
                    acciones = '<div class="btn-group btn-group-sm">'
                        + '<button type="button" class="btn btn-outline-primary btn-editar-cliente" title="Editar cliente" data-id="' + escapeHtml(cliente.id) + '"><i class="ph ph-pencil"></i></button>'
                        + '<button type="button" class="btn btn-outline-success btn-campos-cliente" title="Campos del cliente" data-id="' + escapeHtml(cliente.id) + '"><i class="ph ph-map-trifold"></i></button>'
                        + '<button type="button" class="btn btn-outline-info btn-marca-cliente" title="Marca del cliente" data-id="' + escapeHtml(cliente.id) + '" data-nombre="' + escapeHtml(cliente.nombre) + '"><i class="ph ph-palette"></i></button>'
                        + '<button type="button" class="btn btn-outline-danger btn-eliminar-cliente" title="Dar de baja" data-id="' + escapeHtml(cliente.id) + '"><i class="ph ph-trash"></i></button>'
                        + '</div>';
                }
                html += '<tr data-cliente-id="' + escapeHtml(cliente.id) + '">'
                    + '<td class="fw-semibold">' + escapeHtml(cliente.nombre) + '</td>'
                    + '<td>' + cuit + '</td>'
                    + '<td>' + contacto + '</td>'
                    + '<td>' + mediaHtml + '</td>'
                    + '<td class="text-center">' + estado + '</td>'
                    + '<td class="text-center">' + camposHtml + '</td>'
                    + '<td class="text-center">' + acciones + '</td>'
                    + '</tr>';
            });
        }
        $('#tblClientesAsesorBody').html(html);
    }

    function buscarCliente(id) {
        var idTexto = String(id);
        for (var i = 0; i < clientesActuales.length; i++) {
            if (String(clientesActuales[i].id) === idTexto) {
                return clientesActuales[i];
            }
        }
        return null;
    }

    function cargarClientes() {
        var solicitud = construirSolicitudListar($('#filtroEstado').val());
        $.ajax({
            url: solicitud.url,
            type: solicitud.type,
            dataType: solicitud.dataType,
            success: function (response) {
                var resultado = interpretarLista(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                clientesActuales = resultado.clientes;
                renderizarClientes(clientesActuales);
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron cargar los clientes.'));
            }
        });
    }

    function limpiarFormularioCliente() {
        var form = document.getElementById('formClienteAsesor');
        if (form && typeof form.reset === 'function') {
            form.reset();
        }
        $('#formClienteAsesor').removeClass('was-validated');
        $('#idClienteAsesor').val('');
        $('#nombreClienteAsesor').val('');
        $('#cuitClienteAsesor').val('');
        $('#contactoClienteAsesor').val('');
        $('#emailClienteAsesor').val('');
        $('#telefonoClienteAsesor').val('');
        $('#observacionClienteAsesor').val('');
        $('#activoClienteAsesor').prop('checked', true);
    }

    function abrirAlta() {
        if (!esAdmin()) {
            return;
        }
        limpiarFormularioCliente();
        $('#modalClienteAsesorLabel').text('Nuevo cliente');
        $('#btnGuardarClienteAsesor').text('Guardar');
        abrirModal('modalClienteAsesor');
    }

    function abrirEdicion(id) {
        if (!esAdmin()) {
            return;
        }
        var cliente = buscarCliente(id);
        if (!cliente) {
            notificarError('No se encontró el cliente seleccionado.');
            return;
        }
        $('#formClienteAsesor').removeClass('was-validated');
        $('#idClienteAsesor').val(String(cliente.id));
        $('#nombreClienteAsesor').val(cliente.nombre);
        $('#cuitClienteAsesor').val(cliente.cuit);
        $('#contactoClienteAsesor').val(cliente.contacto);
        $('#emailClienteAsesor').val(cliente.email);
        $('#telefonoClienteAsesor').val(cliente.telefono);
        $('#observacionClienteAsesor').val(cliente.observacion);
        $('#activoClienteAsesor').prop('checked', cliente.activo === true);
        $('#modalClienteAsesorLabel').text('Editar cliente');
        $('#btnGuardarClienteAsesor').text('Guardar cambios');
        abrirModal('modalClienteAsesor');
    }

    function guardarCliente() {
        if (!esAdmin()) {
            return;
        }
        var form = document.getElementById('formClienteAsesor');
        if (form && typeof form.checkValidity === 'function' && !form.checkValidity()) {
            if (form.classList && typeof form.classList.add === 'function') {
                form.classList.add('was-validated');
            }
            return;
        }

        var datos = {
            id: $('#idClienteAsesor').val(),
            nombre: $('#nombreClienteAsesor').val(),
            cuit: $('#cuitClienteAsesor').val(),
            contacto: $('#contactoClienteAsesor').val(),
            email: $('#emailClienteAsesor').val(),
            telefono: $('#telefonoClienteAsesor').val(),
            observacion: $('#observacionClienteAsesor').val(),
            activo: $('#activoClienteAsesor').is(':checked')
        };

        var armado = construirSolicitudGuardar(datos, obtenerTokenCsrf());
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        ocultarAlerta();
        mostrarCarga('Guardando cliente...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                ocultarCarga();
                var resultado = interpretarCliente(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                cerrarModal('modalClienteAsesor');
                notificarExito(resultado.mensaje || 'Cliente guardado correctamente.');
                cargarClientes();
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(obtenerMensajeError(xhr, 'No se pudo guardar el cliente.'));
            }
        });
    }

    function eliminarCliente(id) {
        if (!esAdmin()) {
            return;
        }
        var cliente = buscarCliente(id);
        if (!cliente) {
            notificarError('No se encontró el cliente seleccionado.');
            return;
        }

        var confirmacion = typeof window.mostrarConfirmacion === 'function'
            ? window.mostrarConfirmacion('¿Dar de baja a ' + cliente.nombre + '? El cliente quedará inactivo.', 'Dar de baja')
            : Promise.resolve({ isConfirmed: false });

        confirmacion.then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                return;
            }

            var armado = construirSolicitudEliminar(cliente.id, obtenerTokenCsrf());
            if (!armado.valido) {
                notificarError(armado.errores.join(' '));
                return;
            }

            ocultarAlerta();
            mostrarCarga('Dando de baja cliente...');
            $.ajax({
                url: armado.solicitud.url,
                type: armado.solicitud.type,
                dataType: armado.solicitud.dataType,
                headers: armado.solicitud.headers,
                success: function (response) {
                    ocultarCarga();
                    if (!response || response.success !== true) {
                        notificarError((response && response.message) || 'No se pudo dar de baja el cliente.');
                        return;
                    }
                    notificarExito(response.message || 'Cliente dado de baja correctamente.');
                    cargarClientes();
                },
                error: function (xhr) {
                    ocultarCarga();
                    notificarError(obtenerMensajeError(xhr, 'No se pudo dar de baja el cliente.'));
                }
            });
        });
    }

    function renderizarSelectCamposDisponibles() {
        var asignados = {};
        if (clienteCamposActual && Array.isArray(clienteCamposActual.campos)) {
            clienteCamposActual.campos.forEach(function (campo) {
                asignados[String(campo.id)] = true;
            });
        }

        var html = '<option value="">Seleccioná un campo...</option>';
        camposDisponibles.forEach(function (campo) {
            if (asignados[String(campo.id)]) {
                return;
            }
            var etiqueta = campo.nombre;
            if (campo.superficieHectareas !== null) {
                etiqueta += ' (' + formatearHectareas(campo.superficieHectareas) + ')';
            }
            html += '<option value="' + escapeHtml(campo.id) + '">' + escapeHtml(etiqueta) + '</option>';
        });
        $('#selectCampoDisponible').html(html);
    }

    function renderizarCamposCliente() {
        var cliente = clienteCamposActual;
        var campos = cliente && Array.isArray(cliente.campos) ? cliente.campos : [];
        var cantidad = cliente && Number.isFinite(Number(cliente.cantidadCampos))
            ? Number(cliente.cantidadCampos)
            : campos.length;
        $('#conteoCamposCliente').text(String(cantidad));

        var html = '';
        if (campos.length === 0) {
            html = '<li class="list-group-item text-muted">Sin campos asignados.</li>';
        } else {
            campos.forEach(function (campo) {
                var meta = campo.superficieHectareas !== null
                    ? ' — ' + escapeHtml(formatearHectareas(campo.superficieHectareas))
                    : '';
                var quitar = esAdmin()
                    ? '<button type="button" class="btn btn-outline-danger btn-sm btn-quitar-campo" title="Quitar campo" data-campo-id="' + escapeHtml(campo.id) + '"><i class="ph ph-x"></i></button>'
                    : '';
                html += '<li class="list-group-item d-flex justify-content-between align-items-center">'
                    + '<span>' + escapeHtml(campo.nombre) + meta + '</span>'
                    + quitar
                    + '</li>';
            });
        }
        $('#listaCamposAsignados').html(html);
        renderizarSelectCamposDisponibles();
    }

    function cargarCamposDisponibles() {
        var solicitud = construirSolicitudObtenerCampos();
        $.ajax({
            url: solicitud.url,
            type: solicitud.type,
            dataType: solicitud.dataType,
            success: function (response) {
                var resultado = interpretarCampos(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                camposDisponibles = resultado.campos;
                renderizarSelectCamposDisponibles();
            },
            error: function (xhr) {
                notificarError(obtenerMensajeError(xhr, 'No se pudieron cargar los campos.'));
            }
        });
    }

    function abrirCampos(id) {
        var cliente = buscarCliente(id);
        if (!cliente) {
            notificarError('No se encontró el cliente seleccionado.');
            return;
        }
        clienteCamposActual = cliente;
        $('#idClienteCampos').val(String(cliente.id));
        $('#nombreClienteCampos').text(cliente.nombre);
        renderizarCamposCliente();
        abrirModal('modalCamposCliente');
        cargarCamposDisponibles();
    }

    function actualizarClienteEnCache(cliente) {
        if (!cliente || cliente.id <= 0) {
            return;
        }
        var actualizado = false;
        for (var i = 0; i < clientesActuales.length; i++) {
            if (String(clientesActuales[i].id) === String(cliente.id)) {
                clientesActuales[i] = cliente;
                actualizado = true;
                break;
            }
        }
        if (!actualizado) {
            clientesActuales.push(cliente);
        }
        if (clienteCamposActual && String(clienteCamposActual.id) === String(cliente.id)) {
            clienteCamposActual = cliente;
        }
    }

    function asignarCampo() {
        if (!esAdmin()) {
            return;
        }
        var armado = construirSolicitudAsignarCampo(
            $('#idClienteCampos').val(),
            $('#selectCampoDisponible').val(),
            obtenerTokenCsrf());
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        ocultarAlerta();
        mostrarCarga('Asignando campo...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                ocultarCarga();
                var resultado = interpretarCliente(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                if (resultado.cliente) {
                    actualizarClienteEnCache(resultado.cliente);
                    renderizarCamposCliente();
                    renderizarClientes(clientesActuales);
                }
                notificarExito(resultado.mensaje || 'Campo asignado correctamente.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(obtenerMensajeError(xhr, 'No se pudo asignar el campo.'));
            }
        });
    }

    function quitarCampo(idCampo) {
        if (!esAdmin()) {
            return;
        }
        var armado = construirSolicitudQuitarCampo(
            $('#idClienteCampos').val(),
            idCampo,
            obtenerTokenCsrf());
        if (!armado.valido) {
            notificarError(armado.errores.join(' '));
            return;
        }

        ocultarAlerta();
        mostrarCarga('Quitando campo...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                ocultarCarga();
                var resultado = interpretarCliente(response);
                if (!resultado.ok) {
                    notificarError(resultado.mensaje);
                    return;
                }
                if (resultado.cliente) {
                    actualizarClienteEnCache(resultado.cliente);
                    renderizarCamposCliente();
                    renderizarClientes(clientesActuales);
                }
                notificarExito(resultado.mensaje || 'Campo quitado correctamente.');
            },
            error: function (xhr) {
                ocultarCarga();
                notificarError(obtenerMensajeError(xhr, 'No se pudo quitar el campo.'));
            }
        });
    }

    // ============================================================
    // Marca por cliente (modal)
    // ============================================================

    function mostrarAlertaMarcaCliente(mensaje, tipo) {
        $('#marcaClienteAlerta')
            .removeClass('d-none alert-success alert-danger alert-warning alert-info alert-secondary')
            .addClass('alert-' + tipo)
            .text(mensaje);
    }

    function ocultarAlertaMarcaCliente() {
        $('#marcaClienteAlerta')
            .addClass('d-none')
            .removeClass('alert-success alert-danger alert-warning alert-info alert-secondary')
            .text('');
    }

    function notificarErrorMarcaCliente(mensaje) {
        var texto = mensaje || 'No se pudo procesar la marca del cliente.';
        mostrarAlertaMarcaCliente(texto, 'danger');
        if (typeof window.mostrarError === 'function') {
            window.mostrarError(texto);
        }
    }

    function notificarExitoMarcaCliente(mensaje) {
        mostrarAlertaMarcaCliente(mensaje, 'success');
        if (typeof window.mostrarExito === 'function') {
            window.mostrarExito(mensaje);
        }
    }

    function limpiarFormularioMarcaCliente() {
        var form = document.getElementById('formMarcaCliente');
        if (form && typeof form.reset === 'function') {
            form.reset();
        }
        $('#formMarcaCliente').removeClass('was-validated');
        $('#idClienteMarca').val('');
        $('#nombreClienteMarca').text('');
        $('#nombreComercialCliente').val('');
        $('#emailContactoCliente').val('');
        $('#telefonoContactoCliente').val('');
        $('#colorPrimarioCliente').val('');
        $('#colorSecundarioCliente').val('');
        $('#textoPieCliente').val('');
        $('#archivoLogoCliente').val('');
        $('#nombreArchivoLogoCliente').text('');
        $('#marcaClienteLogoPreview').removeAttr('src').addClass('d-none');
        $('#marcaClienteLogoVacio').removeClass('d-none');
        $('#btnEliminarLogoCliente').addClass('d-none');
        ocultarAlertaMarcaCliente();
    }

    function limpiarEstadoMarcaCliente() {
        marcaClienteSecuencia += 1;
        clienteMarcaActual = null;
        marcaClienteActual = null;
        guardandoMarcaCliente = false;
        subiendoLogoMarcaCliente = false;
        eliminandoLogoMarcaCliente = false;
        limpiarFormularioMarcaCliente();
        ocultarCarga();
    }

    function obtenerArchivoLogoCliente() {
        var input = document.getElementById('archivoLogoCliente');
        if (!input || !input.files || input.files.length === 0) {
            return null;
        }
        return input.files[0];
    }

    function renderizarLogoMarcaCliente(marca) {
        var idBruto = marca && marca.idClienteAsesor ? marca.idClienteAsesor : $('#idClienteMarca').val();
        var url = construirUrlLogoMarcaCliente(idBruto, marca && marca.tieneLogo, marca && marca.logoVersion);
        if (url) {
            $('#marcaClienteLogoPreview').attr('src', url).removeClass('d-none');
            $('#marcaClienteLogoVacio').addClass('d-none');
            $('#btnEliminarLogoCliente').removeClass('d-none');
        } else {
            $('#marcaClienteLogoPreview').removeAttr('src').addClass('d-none');
            $('#marcaClienteLogoVacio').removeClass('d-none');
            $('#btnEliminarLogoCliente').addClass('d-none');
        }
    }

    function sincronizarPickerMarcaDesdeTexto(selectorTexto, selectorPicker) {
        var color = normalizarColorHexMarcaCliente($(selectorTexto).val());
        if (color && color.length === 7) {
            $(selectorPicker).val(color.toLowerCase());
        }
    }

    function sincronizarTextoMarcaDesdePicker(selectorTexto, selectorPicker) {
        var color = normalizarColorHexMarcaCliente($(selectorPicker).val());
        if (color) {
            $(selectorTexto).val(color);
        }
    }

    function llenarFormularioMarcaCliente(marca) {
        var datos = marca || normalizarMarcaCliente({});
        $('#nombreComercialCliente').val(datos.nombreComercial || '');
        $('#emailContactoCliente').val(datos.emailContacto || '');
        $('#telefonoContactoCliente').val(datos.telefonoContacto || '');
        $('#colorPrimarioCliente').val(datos.colorPrimario || '');
        $('#colorSecundarioCliente').val(datos.colorSecundario || '');
        $('#textoPieCliente').val(datos.textoPie || '');
        sincronizarPickerMarcaDesdeTexto('#colorPrimarioCliente', '#colorPrimarioClientePicker');
        sincronizarPickerMarcaDesdeTexto('#colorSecundarioCliente', '#colorSecundarioClientePicker');
        renderizarLogoMarcaCliente(datos);
    }

    function completarMarcaCliente(marca, idCliente) {
        var base = normalizarMarcaCliente(marca);
        if ((!base.idClienteAsesor || base.idClienteAsesor <= 0) && idCliente !== null && idCliente !== undefined && idCliente > 0) {
            base.idClienteAsesor = idCliente;
        }
        return base;
    }

    function aplicarMarcaCliente(marca) {
        var idActual = normalizarId($('#idClienteMarca').val(), false);
        var normalizada = completarMarcaCliente(marca, idActual);
        marcaClienteActual = normalizada;
        llenarFormularioMarcaCliente(normalizada);
    }

    function actualizarLogoMarcaCliente(marca) {
        var idActual = normalizarId($('#idClienteMarca').val(), false);
        var base = marcaClienteActual || completarMarcaCliente({}, idActual);
        var actualizado = {
            nombreComercial: base.nombreComercial,
            emailContacto: base.emailContacto,
            telefonoContacto: base.telefonoContacto,
            colorPrimario: base.colorPrimario,
            colorSecundario: base.colorSecundario,
            textoPie: base.textoPie,
            tieneLogo: marca && marca.tieneLogo === true,
            logoVersion: marca && marca.logoVersion !== null && marca.logoVersion !== undefined ? textoPlano(marca.logoVersion) : '',
            idClienteAsesor: (base.idClienteAsesor && base.idClienteAsesor > 0) ? base.idClienteAsesor : (idActual === null ? 0 : idActual)
        };
        marcaClienteActual = actualizado;
        renderizarLogoMarcaCliente(actualizado);
    }

    function cargarMarcaCliente(idCliente) {
        var armado = construirSolicitudObtenerMarcaCliente(idCliente);
        if (!armado.valido) {
            notificarErrorMarcaCliente(armado.errores.join(' '));
            return;
        }
        var secuencia = marcaClienteSecuencia;
        mostrarCarga('Cargando marca del cliente...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            dataType: armado.solicitud.dataType,
            success: function (response) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                var resultado = interpretarMarcaCliente(response);
                if (!resultado.ok) {
                    notificarErrorMarcaCliente(resultado.mensaje);
                    return;
                }
                var idActual = normalizarId(idCliente, false);
                aplicarMarcaCliente(resultado.marca || completarMarcaCliente({}, idActual));
            },
            error: function (xhr) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                notificarErrorMarcaCliente(obtenerMensajeError(xhr, 'No se pudo cargar la marca del cliente.'));
            }
        });
    }

    function abrirMarca(id) {
        if (!esAdmin()) {
            return;
        }
        var idCliente = normalizarId(id, false);
        if (idCliente === null) {
            notificarError('El identificador del cliente es inválido.');
            return;
        }
        var cliente = buscarCliente(idCliente);
        if (!cliente) {
            notificarError('No se encontró el cliente seleccionado.');
            return;
        }
        marcaClienteSecuencia += 1;
        clienteMarcaActual = cliente;
        marcaClienteActual = null;
        guardandoMarcaCliente = false;
        subiendoLogoMarcaCliente = false;
        eliminandoLogoMarcaCliente = false;
        limpiarFormularioMarcaCliente();
        $('#idClienteMarca').val(String(cliente.id));
        $('#nombreClienteMarca').text(cliente.nombre);
        abrirModal('modalMarcaCliente');
        cargarMarcaCliente(cliente.id);
    }

    function guardarMarcaCliente() {
        if (!esAdmin()) {
            return;
        }
        if (guardandoMarcaCliente) {
            return;
        }
        var form = document.getElementById('formMarcaCliente');
        if (form && typeof form.checkValidity === 'function' && !form.checkValidity()) {
            if (form.classList && typeof form.classList.add === 'function') {
                form.classList.add('was-validated');
            }
            return;
        }
        var datos = {
            nombreComercial: $('#nombreComercialCliente').val(),
            emailContacto: $('#emailContactoCliente').val(),
            telefonoContacto: $('#telefonoContactoCliente').val(),
            colorPrimario: $('#colorPrimarioCliente').val(),
            colorSecundario: $('#colorSecundarioCliente').val(),
            textoPie: $('#textoPieCliente').val()
        };
        var armado = construirSolicitudGuardarMarcaCliente($('#idClienteMarca').val(), datos, obtenerTokenCsrf());
        if (!armado.valido) {
            notificarErrorMarcaCliente(armado.errores.join(' '));
            return;
        }
        guardandoMarcaCliente = true;
        var secuencia = marcaClienteSecuencia;
        ocultarAlertaMarcaCliente();
        mostrarCarga('Guardando marca del cliente...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            data: armado.solicitud.data,
            headers: armado.solicitud.headers,
            success: function (response) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                guardandoMarcaCliente = false;
                var resultado = interpretarMarcaCliente(response);
                if (!resultado.ok) {
                    notificarErrorMarcaCliente(resultado.mensaje);
                    return;
                }
                if (resultado.marca) {
                    aplicarMarcaCliente(resultado.marca);
                }
                notificarExitoMarcaCliente(resultado.mensaje || 'Marca del cliente guardada correctamente.');
            },
            error: function (xhr) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                guardandoMarcaCliente = false;
                notificarErrorMarcaCliente(obtenerMensajeError(xhr, 'No se pudo guardar la marca del cliente.'));
            }
        });
    }

    function alCambiarArchivoLogoCliente() {
        var archivo = obtenerArchivoLogoCliente();
        if (!archivo) {
            $('#nombreArchivoLogoCliente').text('');
            return;
        }
        var nombre = textoPlano(archivo.name !== undefined ? archivo.name : archivo.nombre).trim();
        $('#nombreArchivoLogoCliente').text(nombre);
        var core = coreMarca();
        var validacion = core && typeof core.validarLogo === 'function' ? core.validarLogo(archivo) : null;
        if (validacion && !validacion.valido) {
            mostrarAlertaMarcaCliente(validacion.errores[0], 'warning');
        } else {
            ocultarAlertaMarcaCliente();
        }
    }

    function subirLogoCliente() {
        if (!esAdmin()) {
            return;
        }
        if (subiendoLogoMarcaCliente) {
            return;
        }
        var archivo = obtenerArchivoLogoCliente();
        var armado = construirSolicitudSubirLogoMarcaCliente($('#idClienteMarca').val(), archivo, obtenerTokenCsrf(), window.FormData);
        if (!armado.valido) {
            notificarErrorMarcaCliente(armado.errores[0] || armado.errores.join(' '));
            return;
        }
        subiendoLogoMarcaCliente = true;
        var secuencia = marcaClienteSecuencia;
        ocultarAlertaMarcaCliente();
        mostrarCarga('Subiendo logo del cliente...');
        $.ajax({
            url: armado.solicitud.url,
            type: armado.solicitud.type,
            data: armado.solicitud.data,
            processData: armado.solicitud.processData,
            contentType: armado.solicitud.contentType,
            dataType: armado.solicitud.dataType,
            headers: armado.solicitud.headers,
            success: function (response) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                subiendoLogoMarcaCliente = false;
                var resultado = interpretarMarcaCliente(response);
                if (!resultado.ok) {
                    notificarErrorMarcaCliente(resultado.mensaje);
                    return;
                }
                $('#archivoLogoCliente').val('');
                $('#nombreArchivoLogoCliente').text('');
                if (resultado.marca) {
                    actualizarLogoMarcaCliente(resultado.marca);
                }
                notificarExitoMarcaCliente(resultado.mensaje || 'Logo del cliente actualizado correctamente.');
            },
            error: function (xhr) {
                if (secuencia !== marcaClienteSecuencia) {
                    return;
                }
                ocultarCarga();
                subiendoLogoMarcaCliente = false;
                notificarErrorMarcaCliente(obtenerMensajeError(xhr, 'No se pudo subir el logo del cliente.'));
            }
        });
    }

    function quitarLogoCliente() {
        if (!esAdmin()) {
            return;
        }
        if (eliminandoLogoMarcaCliente) {
            return;
        }
        if (!marcaClienteActual || !marcaClienteActual.tieneLogo) {
            return;
        }
        eliminandoLogoMarcaCliente = true;
        var confirmacion = typeof window.mostrarConfirmacion === 'function'
            ? window.mostrarConfirmacion('¿Quitar el logo de la marca del cliente?', 'Quitar logo')
            : Promise.resolve({ isConfirmed: false });

        confirmacion.then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) {
                eliminandoLogoMarcaCliente = false;
                return;
            }
            var armado = construirSolicitudEliminarLogoMarcaCliente($('#idClienteMarca').val(), obtenerTokenCsrf());
            if (!armado.valido) {
                eliminandoLogoMarcaCliente = false;
                notificarErrorMarcaCliente(armado.errores.join(' '));
                return;
            }
            var secuencia = marcaClienteSecuencia;
            ocultarAlertaMarcaCliente();
            mostrarCarga('Quitando logo del cliente...');
            $.ajax({
                url: armado.solicitud.url,
                type: armado.solicitud.type,
                dataType: armado.solicitud.dataType,
                headers: armado.solicitud.headers,
                success: function (response) {
                    if (secuencia !== marcaClienteSecuencia) {
                        return;
                    }
                    ocultarCarga();
                    eliminandoLogoMarcaCliente = false;
                    var interpretado = interpretarMarcaCliente(response);
                    if (!interpretado.ok) {
                        notificarErrorMarcaCliente(interpretado.mensaje);
                        return;
                    }
                    if (interpretado.marca) {
                        actualizarLogoMarcaCliente(interpretado.marca);
                    } else {
                        actualizarLogoMarcaCliente({ tieneLogo: false, logoVersion: '' });
                    }
                    notificarExitoMarcaCliente(interpretado.mensaje || 'Logo del cliente quitado correctamente.');
                },
                error: function (xhr) {
                    if (secuencia !== marcaClienteSecuencia) {
                        return;
                    }
                    ocultarCarga();
                    eliminandoLogoMarcaCliente = false;
                    notificarErrorMarcaCliente(obtenerMensajeError(xhr, 'No se pudo quitar el logo del cliente.'));
                }
            });
        });
    }

    function inicializar() {
        if (inicializado) {
            return;
        }
        inicializado = true;

        if (!esAdmin()) {
            $('#btnNuevoClienteAsesor').addClass('d-none');
        }

        $('#btnNuevoClienteAsesor').on('click', abrirAlta);
        $('#filtroEstado').on('change', cargarClientes);
        $('#formClienteAsesor').on('submit', function (evento) {
            evento.preventDefault();
            guardarCliente();
        });
        $('#tblClientesAsesorBody').on('click', '.btn-editar-cliente', function () {
            abrirEdicion($(this).attr('data-id'));
        });
        $('#tblClientesAsesorBody').on('click', '.btn-campos-cliente', function () {
            abrirCampos($(this).attr('data-id'));
        });
        $('#tblClientesAsesorBody').on('click', '.btn-eliminar-cliente', function () {
            eliminarCliente($(this).attr('data-id'));
        });
        $('#tblClientesAsesorBody').on('click', '.btn-marca-cliente', function () {
            abrirMarca($(this).attr('data-id'));
        });
        $('#btnAsignarCampo').on('click', asignarCampo);
        $('#listaCamposAsignados').on('click', '.btn-quitar-campo', function () {
            quitarCampo($(this).attr('data-campo-id'));
        });

        $('#formMarcaCliente').on('submit', function (evento) {
            evento.preventDefault();
            guardarMarcaCliente();
        });
        $('#btnSubirLogoCliente').on('click', subirLogoCliente);
        $('#btnEliminarLogoCliente').on('click', quitarLogoCliente);
        $('#archivoLogoCliente').on('change', alCambiarArchivoLogoCliente);
        $('#colorPrimarioClientePicker').on('input', function () {
            sincronizarTextoMarcaDesdePicker('#colorPrimarioCliente', '#colorPrimarioClientePicker');
        });
        $('#colorPrimarioCliente').on('input change', function () {
            sincronizarPickerMarcaDesdeTexto('#colorPrimarioCliente', '#colorPrimarioClientePicker');
        });
        $('#colorSecundarioClientePicker').on('input', function () {
            sincronizarTextoMarcaDesdePicker('#colorSecundarioCliente', '#colorSecundarioClientePicker');
        });
        $('#colorSecundarioCliente').on('input change', function () {
            sincronizarPickerMarcaDesdeTexto('#colorSecundarioCliente', '#colorSecundarioClientePicker');
        });
        $('#btnLimpiarColorPrimarioCliente').on('click', function () {
            $('#colorPrimarioCliente').val('');
        });
        $('#btnLimpiarColorSecundarioCliente').on('click', function () {
            $('#colorSecundarioCliente').val('');
        });
        $('#modalMarcaCliente').on('hidden.bs.modal', function () {
            limpiarEstadoMarcaCliente();
        });

        cargarClientes();
    }

    $(document).ready(function () {
        inicializar();
    });

    window.ClienteAsesor = {
        inicializar: inicializar,
        cargarClientes: cargarClientes,
        abrirAlta: abrirAlta,
        abrirEdicion: abrirEdicion,
        guardarCliente: guardarCliente,
        eliminarCliente: eliminarCliente,
        abrirCampos: abrirCampos,
        asignarCampo: asignarCampo,
        quitarCampo: quitarCampo,
        cargarCamposDisponibles: cargarCamposDisponibles,
        abrirMarca: abrirMarca,
        cargarMarcaCliente: cargarMarcaCliente,
        guardarMarcaCliente: guardarMarcaCliente,
        subirLogoCliente: subirLogoCliente,
        quitarLogoCliente: quitarLogoCliente,
        limpiarEstadoMarcaCliente: limpiarEstadoMarcaCliente,
        validarCliente: validarCliente,
        construirPayloadCliente: construirPayloadCliente,
        construirHeaders: construirHeaders,
        construirSolicitudListar: construirSolicitudListar,
        construirSolicitudObtenerCampos: construirSolicitudObtenerCampos,
        construirSolicitudGuardar: construirSolicitudGuardar,
        construirSolicitudEliminar: construirSolicitudEliminar,
        construirSolicitudAsignarCampo: construirSolicitudAsignarCampo,
        construirSolicitudQuitarCampo: construirSolicitudQuitarCampo,
        validarMarcaCliente: validarMarcaCliente,
        construirPayloadMarcaCliente: construirPayloadMarcaCliente,
        normalizarColorHexMarcaCliente: normalizarColorHexMarcaCliente,
        construirUrlMarcaCliente: construirUrlMarcaCliente,
        construirUrlLogoMarcaCliente: construirUrlLogoMarcaCliente,
        construirSolicitudObtenerMarcaCliente: construirSolicitudObtenerMarcaCliente,
        construirSolicitudGuardarMarcaCliente: construirSolicitudGuardarMarcaCliente,
        construirSolicitudSubirLogoMarcaCliente: construirSolicitudSubirLogoMarcaCliente,
        construirSolicitudEliminarLogoMarcaCliente: construirSolicitudEliminarLogoMarcaCliente,
        normalizarMarcaCliente: normalizarMarcaCliente,
        interpretarMarcaCliente: interpretarMarcaCliente,
        normalizarId: normalizarId,
        normalizarCampo: normalizarCampo,
        normalizarCliente: normalizarCliente,
        interpretarCliente: interpretarCliente,
        interpretarLista: interpretarLista,
        interpretarCampos: interpretarCampos,
        formatearHectareas: formatearHectareas,
        escapeHtml: escapeHtml,
        obtenerMensajeError: obtenerMensajeError
    };
})(window, document, jQuery);
