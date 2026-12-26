/*
 * Lógica pura de la vista "Marca del asesor" (UMD, testeable en Node).
 * Valida los datos de la marca, el logo y arma las solicitudes AJAX con el
 * header CSRF correcto (X-CSRF-TOKEN). No usa DOM, jQuery ni fetch.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.MarcaAsesorCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var MAX_LOGO_BYTES = 512 * 1024;
    var EXTENSIONES_LOGO = ['.png', '.jpg', '.jpeg', '.webp'];
    var TIPOS_MIME_LOGO = ['image/png', 'image/jpeg', 'image/jpg', 'image/webp'];
    var MIME_GENERICO = 'application/octet-stream';
    var MAX_NOMBRE = 150;
    var MAX_EMAIL = 256;
    var MAX_TELEFONO = 50;
    var MAX_TEXTO_PIE = 500;
    var RE_EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    var RE_TELEFONO = /^[0-9+()\-.\s]+$/;
    var RE_COLOR_HEX = /^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;
    var RE_CONTROL = /[\u0000-\u001F\u007F]/;
    var MENSAJE_LOGO_REQUERIDO = 'Seleccioná una imagen para el logo.';

    function textoPlano(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    function normalizarExtension(nombreArchivo) {
        var texto = textoPlano(nombreArchivo).trim().toLowerCase();
        var indice = texto.lastIndexOf('.');
        if (indice < 0) {
            return '';
        }
        return texto.slice(indice);
    }

    function normalizarTipoMime(tipo) {
        var texto = textoPlano(tipo).trim().toLowerCase();
        if (!texto) {
            return '';
        }
        return texto.split(';')[0].trim();
    }

    function validarLogo(archivo) {
        var errores = [];

        if (!archivo || typeof archivo !== 'object') {
            errores.push(MENSAJE_LOGO_REQUERIDO);
            return { valido: false, errores: errores };
        }

        var nombre = textoPlano(archivo.nombre !== undefined ? archivo.nombre : archivo.name).trim();
        var extension = normalizarExtension(nombre);

        if (!nombre) {
            errores.push(MENSAJE_LOGO_REQUERIDO);
        } else if (EXTENSIONES_LOGO.indexOf(extension) === -1) {
            errores.push('Formato no soportado. Usá PNG, JPG o WebP.');
        }

        var tamano = Number(archivo.tamano !== undefined ? archivo.tamano : archivo.size);
        if (!Number.isFinite(tamano) || tamano <= 0) {
            errores.push('El logo está vacío.');
        } else if (tamano > MAX_LOGO_BYTES) {
            errores.push('El logo supera el tamaño máximo de 512 KB.');
        }

        var tipo = normalizarTipoMime(archivo.tipo !== undefined ? archivo.tipo : archivo.type);
        if (tipo && extension && EXTENSIONES_LOGO.indexOf(extension) !== -1 && tipo !== MIME_GENERICO) {
            if (TIPOS_MIME_LOGO.indexOf(tipo) === -1) {
                errores.push('El tipo de archivo no es válido para la extensión.');
            }
        }

        return { valido: errores.length === 0, errores: errores };
    }

    function normalizarColorHex(valor) {
        var texto = textoPlano(valor).trim();
        if (texto === '') {
            return '';
        }
        if (!RE_COLOR_HEX.test(texto)) {
            return null;
        }
        if (texto.length === 4) {
            var r = texto.charAt(1);
            var g = texto.charAt(2);
            var b = texto.charAt(3);
            return ('#' + r + r + g + g + b + b).toUpperCase();
        }
        return texto.toUpperCase();
    }

    function normalizarDatosMarca(datos) {
        var obj = datos && typeof datos === 'object' && !Array.isArray(datos) ? datos : {};
        return {
            nombreComercial: textoPlano(obj.nombreComercial).trim(),
            emailContacto: textoPlano(obj.emailContacto).trim(),
            telefonoContacto: textoPlano(obj.telefonoContacto).trim(),
            colorPrimario: textoPlano(obj.colorPrimario).trim(),
            colorSecundario: textoPlano(obj.colorSecundario).trim(),
            textoPie: textoPlano(obj.textoPie).trim()
        };
    }

    function validarMarca(datos) {
        var normalizados = normalizarDatosMarca(datos);
        var errores = [];

        if (!normalizados.nombreComercial) {
            errores.push('Ingresá el nombre comercial de la marca.');
        } else if (normalizados.nombreComercial.length > MAX_NOMBRE) {
            errores.push('El nombre comercial no puede superar los 150 caracteres.');
        }

        if (normalizados.emailContacto) {
            if (normalizados.emailContacto.length > MAX_EMAIL || !RE_EMAIL.test(normalizados.emailContacto)) {
                errores.push('Ingresá un email de contacto válido.');
            }
        }

        if (normalizados.telefonoContacto) {
            if (normalizados.telefonoContacto.length > MAX_TELEFONO || !RE_TELEFONO.test(normalizados.telefonoContacto)) {
                errores.push('Ingresá un teléfono de contacto válido (solo números, espacios, +, -, paréntesis y puntos).');
            }
        }

        var colorPrimario = normalizarColorHex(normalizados.colorPrimario);
        if (colorPrimario === null) {
            errores.push('El color primario debe ser un color hexadecimal válido (#RGB o #RRGGBB).');
        }

        var colorSecundario = normalizarColorHex(normalizados.colorSecundario);
        if (colorSecundario === null) {
            errores.push('El color secundario debe ser un color hexadecimal válido (#RGB o #RRGGBB).');
        }

        if (normalizados.textoPie) {
            if (normalizados.textoPie.length > MAX_TEXTO_PIE) {
                errores.push('El texto del pie no puede superar los 500 caracteres.');
            }
            if (RE_CONTROL.test(normalizados.textoPie)) {
                errores.push('El texto del pie contiene caracteres inválidos.');
            }
        }

        return {
            valido: errores.length === 0,
            nombreComercial: normalizados.nombreComercial,
            emailContacto: normalizados.emailContacto,
            telefonoContacto: normalizados.telefonoContacto,
            colorPrimario: colorPrimario === null ? '' : colorPrimario,
            colorSecundario: colorSecundario === null ? '' : colorSecundario,
            textoPie: normalizados.textoPie,
            errores: errores
        };
    }

    function construirPayloadMarca(datos) {
        var validacion = validarMarca(datos);
        if (!validacion.valido) {
            return { valido: false, payload: null, errores: validacion.errores };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                nombreComercial: validacion.nombreComercial,
                emailContacto: validacion.emailContacto,
                telefonoContacto: validacion.telefonoContacto,
                colorPrimario: validacion.colorPrimario,
                colorSecundario: validacion.colorSecundario,
                textoPie: validacion.textoPie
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

    function construirSolicitudObtenerMarca() {
        return {
            url: '/MarcaAsesor/Get',
            type: 'GET',
            dataType: 'json'
        };
    }

    function construirSolicitudGuardarMarca(datos, tokenCsrf) {
        var armado = construirPayloadMarca(datos);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/MarcaAsesor/Guardar',
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirFormDataLogo(archivo, FormDataImpl) {
        var errores = [];

        if (!archivo || typeof archivo !== 'object') {
            errores.push(MENSAJE_LOGO_REQUERIDO);
        }

        if (typeof FormDataImpl !== 'function') {
            errores.push('No se pudo preparar el logo para enviar.');
        }

        if (errores.length > 0) {
            return { valido: false, formData: null, errores: errores };
        }

        var formData = new FormDataImpl();
        formData.append('logo', archivo);

        return { valido: true, formData: formData, errores: [] };
    }

    function construirSolicitudSubirLogo(archivo, tokenCsrf, FormDataImpl) {
        var validacion = validarLogo(archivo);
        if (!validacion.valido) {
            return { valido: false, solicitud: null, errores: validacion.errores };
        }

        var formDataArmado = construirFormDataLogo(archivo, FormDataImpl);
        if (!formDataArmado.valido) {
            return { valido: false, solicitud: null, errores: formDataArmado.errores };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/MarcaAsesor/SubirLogo',
                type: 'POST',
                data: formDataArmado.formData,
                processData: false,
                contentType: false,
                dataType: 'json',
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudEliminarLogo(tokenCsrf) {
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/MarcaAsesor/EliminarLogo',
                type: 'DELETE',
                dataType: 'json',
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirUrlLogo(tieneLogo, logoVersion) {
        if (tieneLogo !== true) {
            return '';
        }
        var version = textoPlano(logoVersion).trim();
        if (!version) {
            return '/MarcaAsesor/Logo';
        }
        return '/MarcaAsesor/Logo?v=' + encodeURIComponent(version);
    }

    function normalizarMarca(obj) {
        var datos = obj && typeof obj === 'object' && !Array.isArray(obj) ? obj : {};
        return {
            nombreComercial: textoPlano(datos.nombreComercial),
            emailContacto: textoPlano(datos.emailContacto),
            telefonoContacto: textoPlano(datos.telefonoContacto),
            colorPrimario: textoPlano(datos.colorPrimario),
            colorSecundario: textoPlano(datos.colorSecundario),
            textoPie: textoPlano(datos.textoPie),
            tieneLogo: datos.tieneLogo === true,
            logoVersion: textoPlano(datos.logoVersion)
        };
    }

    function interpretarMarca(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo procesar la marca del asesor.';
            return { ok: false, mensaje: mensajeError, marca: null };
        }

        var obj = respuesta.object && typeof respuesta.object === 'object' && !Array.isArray(respuesta.object)
            ? respuesta.object
            : null;

        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            marca: obj ? normalizarMarca(obj) : null
        };
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensajePorDefecto = porDefecto || 'Error al conectar con el servidor.';
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return mensajePorDefecto;
    }

    return {
        MAX_LOGO_BYTES: MAX_LOGO_BYTES,
        MAX_TEXTO_PIE: MAX_TEXTO_PIE,
        EXTENSIONES_LOGO: EXTENSIONES_LOGO,
        TIPOS_MIME_LOGO: TIPOS_MIME_LOGO,
        MIME_GENERICO: MIME_GENERICO,
        normalizarExtension: normalizarExtension,
        normalizarTipoMime: normalizarTipoMime,
        normalizarColorHex: normalizarColorHex,
        validarLogo: validarLogo,
        validarMarca: validarMarca,
        construirPayloadMarca: construirPayloadMarca,
        construirSolicitudObtenerMarca: construirSolicitudObtenerMarca,
        construirSolicitudGuardarMarca: construirSolicitudGuardarMarca,
        construirFormDataLogo: construirFormDataLogo,
        construirSolicitudSubirLogo: construirSolicitudSubirLogo,
        construirSolicitudEliminarLogo: construirSolicitudEliminarLogo,
        construirUrlLogo: construirUrlLogo,
        normalizarMarca: normalizarMarca,
        interpretarMarca: interpretarMarca,
        obtenerMensajeError: obtenerMensajeError
    };
});
