/*
 * Helpers puros para los avisos de lluvia automática.
 * Sin jQuery ni DOM: se usa desde notificaciones.js y se puede testear con Node.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.NotificacionesLluviaCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var MIN_MILIMETROS = 0.1;
    var MAX_MILIMETROS = 999.9;

    function normalizarIdPositivo(valor) {
        if (typeof valor === 'number') {
            if (!Number.isFinite(valor) || !Number.isInteger(valor) || valor <= 0) {
                return null;
            }
            return valor;
        }

        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!/^\d+$/.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            if (!Number.isFinite(numero) || !Number.isInteger(numero) || numero <= 0) {
                return null;
            }
            return numero;
        }

        return null;
    }

    /**
     * Normaliza milímetros a 1 decimal.
     * Acepta número o string con punto decimal (no coma, por cultura es-AR).
     * Devuelve el número redondeado o null si está fuera de rango / no es numérico.
     */
    function normalizarMilimetros(valor) {
        var numero;

        if (typeof valor === 'number') {
            numero = valor;
        } else if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!texto || texto.indexOf(',') !== -1) {
                return null;
            }
            numero = Number(texto);
        } else {
            return null;
        }

        if (!Number.isFinite(numero)) {
            return null;
        }
        if (numero < MIN_MILIMETROS || numero > MAX_MILIMETROS) {
            return null;
        }

        var redondeado = Math.round((numero + Number.EPSILON) * 10) / 10;
        if (!Number.isFinite(redondeado) || redondeado < MIN_MILIMETROS || redondeado > MAX_MILIMETROS) {
            return null;
        }
        return redondeado;
    }

    /**
     * Valida y normaliza los ítems que se enviarán a ConfirmarLluvia.
     * Devuelve { valido, errores, items }.
     */
    function validarItemsConfirmacion(items) {
        var errores = [];
        var normalizados = [];

        if (!Array.isArray(items) || items.length === 0) {
            errores.push('Debe incluir al menos un registro de lluvia para confirmar.');
            return { valido: false, errores: errores, items: normalizados };
        }

        for (var i = 0; i < items.length; i++) {
            var item = items[i];
            var fila = i + 1;

            if (!item || typeof item !== 'object' || Array.isArray(item)) {
                errores.push('El registro de la fila ' + fila + ' es inválido.');
                continue;
            }

            var id = normalizarIdPositivo(item.idRegistroClima);
            if (id === null) {
                errores.push('El identificador del registro de la fila ' + fila + ' es inválido.');
            }

            var milimetros = normalizarMilimetros(item.milimetros);
            if (milimetros === null) {
                errores.push('La lluvia de la fila ' + fila + ' debe ser un número entre 0.1 y 999.9 mm.');
            }

            if (typeof item.huboGranizo !== 'boolean') {
                errores.push('El valor de granizo de la fila ' + fila + ' debe ser verdadero o falso.');
            }

            if (id !== null && milimetros !== null && typeof item.huboGranizo === 'boolean') {
                normalizados.push({
                    idRegistroClima: id,
                    milimetros: milimetros,
                    huboGranizo: item.huboGranizo
                });
            }
        }

        return {
            valido: errores.length === 0,
            errores: errores,
            items: normalizados
        };
    }

    /**
     * Construye y valida el payload de POST /Notificacion/ConfirmarLluvia.
     * Devuelve { valido, payload, errores }.
     */
    function construirPayloadConfirmacion(idNotificacion, items) {
        var errores = [];
        var id = normalizarIdPositivo(idNotificacion);
        if (id === null) {
            errores.push('El identificador del aviso es inválido.');
        }

        var resultadoItems = validarItemsConfirmacion(items);
        if (!resultadoItems.valido) {
            errores = errores.concat(resultadoItems.errores);
        }

        if (errores.length > 0) {
            return { valido: false, payload: null, errores: errores };
        }

        return {
            valido: true,
            payload: {
                idNotificacion: id,
                items: resultadoItems.items
            },
            errores: []
        };
    }

    function formatearPartes(dia, mes, anio) {
        return String(dia).padStart(2, '0') + '/' + String(mes).padStart(2, '0') + '/' + String(anio);
    }

    /**
     * Formatea yyyy-MM-dd... o Date a dd/MM/yyyy.
     * Los strings se parsean manualmente para no depender de UTC.
     */
    function formatearFechaCorta(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '';
        }

        if (valor instanceof Date) {
            if (isNaN(valor.getTime())) {
                return '';
            }
            return formatearPartes(valor.getDate(), valor.getMonth() + 1, valor.getFullYear());
        }

        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!texto) {
                return '';
            }

            var matchIso = /^(\d{4})-(\d{2})-(\d{2})/.exec(texto);
            if (matchIso) {
                return matchIso[3] + '/' + matchIso[2] + '/' + matchIso[1];
            }

            var matchCorta = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(texto);
            if (matchCorta) {
                return texto;
            }

            var fecha = new Date(texto);
            if (!isNaN(fecha.getTime())) {
                return formatearPartes(fecha.getDate(), fecha.getMonth() + 1, fecha.getFullYear());
            }
        }

        return '';
    }

    /**
     * Texto del badge de la campana: '' si no hay pendientes, '9+' si hay más de 9.
     */
    function textoBadge(cantidadPendientes) {
        var cantidad = Number(cantidadPendientes);
        if (!Number.isFinite(cantidad) || cantidad <= 0) {
            return '';
        }
        cantidad = Math.floor(cantidad);
        if (cantidad <= 0) {
            return '';
        }
        return cantidad > 9 ? '9+' : String(cantidad);
    }

    return {
        normalizarMilimetros: normalizarMilimetros,
        validarItemsConfirmacion: validarItemsConfirmacion,
        construirPayloadConfirmacion: construirPayloadConfirmacion,
        formatearFechaCorta: formatearFechaCorta,
        textoBadge: textoBadge
    };
});
