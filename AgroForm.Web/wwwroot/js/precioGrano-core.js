/*
 * Lógica pura de la vista "Precios de grano" (UMD, testeable en Node).
 * Valida el formulario, arma el payload y las solicitudes AJAX con el header
 * CSRF correcto (X-CSRF-TOKEN) y formatea importes/fechas en es-AR.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.PrecioGranoCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var MAX_PRECIO = 999999999.99;
    var RE_ENTERO_POSITIVO = /^[1-9]\d*$/;
    var RE_DECIMAL = /^\d+(?:[.,]\d+)?$/;
    var RE_FECHA = /^(\d{4})-(\d{2})-(\d{2})$/;

    function normalizarEnteroPositivo(valor, permitirCero) {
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
                return null;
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

    function normalizarPrecio(valor) {
        var numero;

        if (typeof valor === 'number') {
            numero = valor;
        } else if (typeof valor === 'string') {
            var texto = valor.trim();
            if (texto === '' || !RE_DECIMAL.test(texto)) {
                return null;
            }
            numero = Number(texto.replace(',', '.'));
        } else {
            return null;
        }

        if (!Number.isFinite(numero) || numero <= 0 || numero > MAX_PRECIO) {
            return null;
        }

        var redondeado = Math.round(numero * 100) / 100;
        return redondeado > 0 ? redondeado : null;
    }

    function normalizarFecha(valor) {
        if (typeof valor !== 'string') {
            return null;
        }

        var texto = valor.trim();
        var partes = RE_FECHA.exec(texto);
        if (!partes) {
            return null;
        }

        var anio = Number(partes[1]);
        var mes = Number(partes[2]);
        var dia = Number(partes[3]);
        var fecha = new Date(Date.UTC(anio, mes - 1, dia));

        if (fecha.getUTCFullYear() !== anio
            || fecha.getUTCMonth() !== mes - 1
            || fecha.getUTCDate() !== dia) {
            return null;
        }

        return texto;
    }

    function validarFormularioPrecio(datos) {
        if (!datos || typeof datos !== 'object' || Array.isArray(datos)) {
            return {
                valido: false,
                id: null,
                idCultivo: null,
                precioTonelada: null,
                esDolar: false,
                fechaVigencia: null,
                errores: ['Los datos del precio de grano son inválidos.']
            };
        }

        var errores = [];
        var idBruto = (datos.id === undefined || datos.id === null) ? 0 : datos.id;
        var id = normalizarEnteroPositivo(idBruto, true);
        if (id === null) {
            errores.push('El identificador del precio de grano es inválido.');
        }

        var idCultivo = normalizarEnteroPositivo(datos.idCultivo, false);
        if (idCultivo === null) {
            errores.push('Seleccioná un cultivo válido.');
        }

        var precio = normalizarPrecio(datos.precioTonelada);
        if (precio === null) {
            errores.push('Ingresá un precio por tonelada mayor a cero (hasta 2 decimales).');
        }

        var fecha = normalizarFecha(datos.fechaVigencia);
        if (fecha === null) {
            errores.push('Ingresá una fecha de vigencia válida.');
        }

        if (typeof datos.esDolar !== 'boolean') {
            errores.push('Indicá si el precio está en dólares o en pesos.');
        }

        var esDolar = datos.esDolar === true;
        if (errores.length > 0) {
            return {
                valido: false,
                id: id,
                idCultivo: idCultivo,
                precioTonelada: precio,
                esDolar: esDolar,
                fechaVigencia: fecha,
                errores: errores
            };
        }

        return {
            valido: true,
            id: id,
            idCultivo: idCultivo,
            precioTonelada: precio,
            esDolar: esDolar,
            fechaVigencia: fecha,
            errores: []
        };
    }

    function construirPayloadPrecio(datos) {
        var validacion = validarFormularioPrecio(datos);
        if (!validacion.valido) {
            return { valido: false, payload: null, errores: validacion.errores };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: validacion.id,
                idCultivo: validacion.idCultivo,
                precioTonelada: validacion.precioTonelada,
                esDolar: validacion.esDolar,
                fechaVigencia: validacion.fechaVigencia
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

    function construirSolicitudGuardado(datos, tokenCsrf) {
        var armado = construirPayloadPrecio(datos);
        if (!armado.valido) {
            return { valido: false, solicitud: null, errores: armado.errores };
        }

        var esEdicion = armado.payload.id > 0;
        return {
            valido: true,
            errores: [],
            solicitud: {
                url: esEdicion ? '/PrecioGrano/Update' : '/PrecioGrano/Create',
                type: esEdicion ? 'PUT' : 'POST',
                contentType: 'application/json',
                dataType: 'json',
                data: JSON.stringify(armado.payload),
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function construirSolicitudEliminar(id, tokenCsrf) {
        var idNormalizado = normalizarEnteroPositivo(id, false);
        if (idNormalizado === null) {
            return {
                valido: false,
                solicitud: null,
                errores: ['El identificador del precio de grano es inválido.']
            };
        }

        return {
            valido: true,
            errores: [],
            solicitud: {
                url: '/PrecioGrano/Delete/' + idNormalizado,
                type: 'DELETE',
                dataType: 'json',
                headers: construirHeaders(tokenCsrf)
            }
        };
    }

    function formatearMonto(valor) {
        var numero;

        if (typeof valor === 'number') {
            numero = valor;
        } else if (typeof valor === 'string' && valor.trim() !== '') {
            numero = Number(valor.trim().replace(',', '.'));
        } else {
            return '-';
        }

        if (!Number.isFinite(numero)) {
            return '-';
        }

        var negativo = numero < 0;
        var absoluto = Math.abs(numero);
        var redondeado = Math.round((absoluto + Number.EPSILON) * 100) / 100;
        var partes = redondeado.toFixed(2).split('.');
        var entero = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        var signo = (negativo && redondeado !== 0) ? '-' : '';

        return signo + entero + ',' + partes[1];
    }

    function formatearARS(valor) {
        var monto = formatearMonto(valor);
        return monto === '-' ? '-' : '$ ' + monto;
    }

    function formatearUSD(valor) {
        var monto = formatearMonto(valor);
        return monto === '-' ? '-' : 'US$ ' + monto;
    }

    function formatearFechaVigencia(valor) {
        var fecha = normalizarFecha(valor);
        if (!fecha) {
            return '';
        }

        var partes = fecha.split('-');
        return partes[2] + '/' + partes[1] + '/' + partes[0];
    }

    return {
        normalizarPrecio: normalizarPrecio,
        validarFormularioPrecio: validarFormularioPrecio,
        construirPayloadPrecio: construirPayloadPrecio,
        construirSolicitudGuardado: construirSolicitudGuardado,
        construirSolicitudEliminar: construirSolicitudEliminar,
        formatearMonto: formatearMonto,
        formatearARS: formatearARS,
        formatearUSD: formatearUSD,
        formatearFechaVigencia: formatearFechaVigencia
    };
});
