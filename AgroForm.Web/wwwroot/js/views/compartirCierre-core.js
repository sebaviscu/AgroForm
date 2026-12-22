/*
 * Lógica pura del modal "Compartir cierre de campaña" (UMD, testeable en Node).
 * Valida los payloads, arma las solicitudes AJAX con el header CSRF correcto
 * (X-CSRF-TOKEN), interpreta las respuestas del backend y provee helpers de
 * copiado de link. No usa DOM directo, jQuery ni fetch.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.CompartirCierreCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var DIAS_VIGENCIA_PERMITIDOS = [7, 30, 90];
    var DIAS_VIGENCIA_POR_DEFECTO = 30;
    var RE_ENTERO_POSITIVO = /^[1-9]\d*$/;
    var MENSAJE_COPIA_ERROR = 'No se pudo copiar el enlace. Copialo manualmente.';

    function textoPlano(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    function normalizarEnteroPositivo(valor) {
        if (typeof valor === 'number') {
            return Number.isInteger(valor) && Number.isSafeInteger(valor) && valor > 0 ? valor : null;
        }
        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!RE_ENTERO_POSITIVO.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            return Number.isSafeInteger(numero) ? numero : null;
        }
        return null;
    }

    function normalizarDiasVigencia(valor) {
        if (valor === undefined || valor === null || valor === '') {
            return DIAS_VIGENCIA_POR_DEFECTO;
        }
        var numero;
        if (typeof valor === 'number') {
            numero = valor;
        } else if (typeof valor === 'string') {
            numero = valor.trim() === '' ? NaN : Number(valor.trim());
        } else {
            numero = NaN;
        }
        if (!Number.isInteger(numero) || DIAS_VIGENCIA_PERMITIDOS.indexOf(numero) === -1) {
            return null;
        }
        return numero;
    }

    function construirPayloadCrear(idCampania, diasVigencia) {
        var errores = [];
        var id = normalizarEnteroPositivo(idCampania);
        if (id === null) {
            errores.push('El identificador de la campaña es inválido.');
        }
        var dias = normalizarDiasVigencia(diasVigencia);
        if (dias === null) {
            errores.push('La vigencia del enlace debe ser de 7, 30 o 90 días.');
        }
        if (errores.length > 0) {
            return { valido: false, payload: null, errores: errores };
        }
        return {
            valido: true,
            errores: [],
            payload: { idCampania: id, diasVigencia: dias }
        };
    }

    function construirHeaders(tokenCsrf) {
        var headers = {};
        if (typeof tokenCsrf === 'string' && tokenCsrf.trim() !== '') {
            headers['X-CSRF-TOKEN'] = tokenCsrf.trim();
        }
        return headers;
    }

    function construirSolicitudCrear(idCampania, diasVigencia, tokenCsrf) {
        var armado = construirPayloadCrear(idCampania, diasVigencia);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/ReporteCompartido/Crear',
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudListar(idCampania) {
        var id = normalizarEnteroPositivo(idCampania);
        if (id === null) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador de la campaña es inválido.']
            };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/ReporteCompartido/Listar',
                type: 'GET',
                dataType: 'json',
                data: { idCampania: id }
            }
        };
    }

    function construirSolicitudRevocar(id, tokenCsrf) {
        var idNormalizado = normalizarEnteroPositivo(id);
        if (idNormalizado === null) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del enlace es inválido.']
            };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/ReporteCompartido/Revocar',
                type: 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify({ id: idNormalizado }),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function esUrlCompartirSegura(url) {
        var texto = textoPlano(url).trim();
        if (texto === '') {
            return false;
        }
        if (texto.charAt(0) === '/') {
            return texto.charAt(1) !== '/';
        }
        return /^https?:\/\//i.test(texto);
    }

    function interpretarLinkCreado(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo generar el enlace compartible.';
            return { ok: false, mensaje: mensajeError, link: null };
        }

        var obj = respuesta.object && typeof respuesta.object === 'object' && !Array.isArray(respuesta.object)
            ? respuesta.object
            : {};
        var url = textoPlano(obj.url).trim();
        if (!esUrlCompartirSegura(url)) {
            return {
                ok: false,
                mensaje: 'El servidor no devolvió un enlace compartible válido.',
                link: null
            };
        }

        var dias = normalizarDiasVigencia(obj.diasVigencia);
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            link: {
                id: normalizarEnteroPositivo(obj.id),
                url: url,
                token: textoPlano(obj.token),
                fechaExpiracion: textoPlano(obj.fechaExpiracion),
                diasVigencia: dias === null ? 0 : dias
            }
        };
    }

    function normalizarEstadoLink(estado, revocado) {
        var texto = textoPlano(estado).trim();
        if (texto === 'Activo' || texto === 'Expirado' || texto === 'Revocado') {
            return texto;
        }
        return revocado === true ? 'Revocado' : 'Activo';
    }

    function normalizarLink(item) {
        var obj = item && typeof item === 'object' && !Array.isArray(item) ? item : {};
        var estado = normalizarEstadoLink(obj.estado, obj.revocado === true);
        return {
            id: normalizarEnteroPositivo(obj.id),
            fechaCreacion: textoPlano(obj.fechaCreacion),
            fechaExpiracion: textoPlano(obj.fechaExpiracion),
            revocado: estado === 'Revocado',
            estado: estado
        };
    }

    function interpretarListaLinks(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudieron cargar los enlaces compartidos.';
            return { ok: false, mensaje: mensajeError, links: [] };
        }

        var lista = Array.isArray(respuesta.listObject)
            ? respuesta.listObject
            : (Array.isArray(respuesta.object) ? respuesta.object : []);

        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            links: lista.map(normalizarLink)
        };
    }

    function puedeRevocarLink(link) {
        return !!link && link.estado === 'Activo' && normalizarEnteroPositivo(link.id) !== null;
    }

    function claseBadgeEstadoLink(estado) {
        var texto = textoPlano(estado);
        if (texto === 'Activo') {
            return 'bg-success';
        }
        if (texto === 'Expirado') {
            return 'bg-warning text-dark';
        }
        if (texto === 'Revocado') {
            return 'bg-secondary';
        }
        return 'bg-light text-dark';
    }

    function etiquetaEstadoLink(estado) {
        var texto = textoPlano(estado);
        if (texto === 'Activo') {
            return 'Activo';
        }
        if (texto === 'Expirado') {
            return 'Expirado';
        }
        if (texto === 'Revocado') {
            return 'Revocado';
        }
        return texto || 'Sin estado';
    }

    function formatearFechaHora(valor) {
        var texto = textoPlano(valor).trim();
        if (!texto) {
            return '-';
        }
        var partes = /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?/.exec(texto);
        if (!partes) {
            return texto;
        }
        var fecha = partes[3] + '/' + partes[2] + '/' + partes[1];
        if (partes[4] === undefined) {
            return fecha;
        }
        return fecha + ' ' + partes[4] + ':' + partes[5];
    }

    function interpretarRespuestaRevocar(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo revocar el enlace compartido.';
            return { ok: false, mensaje: mensajeError };
        }
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : 'Enlace revocado correctamente.'
        };
    }

    function copiarConFallback(texto, entorno) {
        var doc = entorno && entorno.documento;
        if (!doc || typeof doc.createElement !== 'function' || !doc.body) {
            return { ok: false, metodo: 'ninguno', mensaje: MENSAJE_COPIA_ERROR };
        }

        var area = doc.createElement('textarea');
        area.value = texto;
        area.setAttribute('readonly', 'readonly');
        area.style.position = 'fixed';
        area.style.opacity = '0';
        doc.body.appendChild(area);
        if (typeof area.select === 'function') {
            area.select();
        }

        var copiado = false;
        try {
            copiado = typeof doc.execCommand === 'function' && doc.execCommand('copy') === true;
        } catch (error) {
            copiado = false;
        }

        if (typeof area.remove === 'function') {
            area.remove();
        } else {
            doc.body.removeChild(area);
        }

        return copiado
            ? { ok: true, metodo: 'fallback', mensaje: 'Enlace copiado.' }
            : { ok: false, metodo: 'fallback', mensaje: MENSAJE_COPIA_ERROR };
    }

    function copiarLink(texto, entorno) {
        var valor = textoPlano(texto).trim();
        if (!valor) {
            return Promise.resolve({ ok: false, metodo: 'ninguno', mensaje: 'No hay enlace para copiar.' });
        }

        var clipboard = entorno && entorno.navigator && entorno.navigator.clipboard;
        if (clipboard && typeof clipboard.writeText === 'function') {
            var intento;
            try {
                intento = clipboard.writeText(valor);
            } catch (error) {
                return Promise.resolve(copiarConFallback(valor, entorno));
            }
            return Promise.resolve(intento).then(
                function () {
                    return { ok: true, metodo: 'clipboard', mensaje: 'Enlace copiado.' };
                },
                function () {
                    return copiarConFallback(valor, entorno);
                }
            );
        }

        return Promise.resolve(copiarConFallback(valor, entorno));
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensajePorDefecto = porDefecto || 'Error al conectar con el servidor.';
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return mensajePorDefecto;
    }

    return {
        DIAS_VIGENCIA_PERMITIDOS: DIAS_VIGENCIA_PERMITIDOS,
        DIAS_VIGENCIA_POR_DEFECTO: DIAS_VIGENCIA_POR_DEFECTO,
        normalizarEnteroPositivo: normalizarEnteroPositivo,
        normalizarDiasVigencia: normalizarDiasVigencia,
        construirPayloadCrear: construirPayloadCrear,
        construirSolicitudCrear: construirSolicitudCrear,
        construirSolicitudListar: construirSolicitudListar,
        construirSolicitudRevocar: construirSolicitudRevocar,
        esUrlCompartirSegura: esUrlCompartirSegura,
        interpretarLinkCreado: interpretarLinkCreado,
        normalizarEstadoLink: normalizarEstadoLink,
        normalizarLink: normalizarLink,
        interpretarListaLinks: interpretarListaLinks,
        puedeRevocarLink: puedeRevocarLink,
        claseBadgeEstadoLink: claseBadgeEstadoLink,
        etiquetaEstadoLink: etiquetaEstadoLink,
        formatearFechaHora: formatearFechaHora,
        interpretarRespuestaRevocar: interpretarRespuestaRevocar,
        copiarLink: copiarLink,
        obtenerMensajeError: obtenerMensajeError
    };
});
