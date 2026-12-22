/*
 * Lógica pura de la carga offline (UMD, testeable en Node).
 * Sin DOM, jQuery ni fetch: valida formularios, arma payloads para
 * /Actividad/CrearLabor y /Gasto/Create, administra la cola local y
 * sincroniza secuencialmente con un transporte inyectado.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.OfflineCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var TIPOS_OPERACION = ['siembra', 'pulverizacion', 'fertilizacion', 'cosecha', 'gasto'];
    var ETIQUETAS_TIPO = {
        siembra: 'Siembra',
        pulverizacion: 'Pulverización',
        fertilizacion: 'Fertilización',
        cosecha: 'Cosecha',
        gasto: 'Gasto'
    };
    var ESPECIFICOS = {
        siembra: [
            { campo: 'superficie', etiqueta: 'La superficie', tipo: 'numero', unidadCampo: 'idUnidadSuperficie', unidadEtiqueta: 'La unidad de superficie', unidadFalta: 'Falta la unidad de superficie.' },
            { campo: 'densidad', etiqueta: 'La densidad', tipo: 'numero', unidadCampo: 'idUnidadDensidad', unidadEtiqueta: 'La unidad de densidad', unidadFalta: 'Falta la unidad de densidad.' },
            { campo: 'idMetodoSiembra', etiqueta: 'El método de siembra', tipo: 'id' }
        ],
        pulverizacion: [
            { campo: 'volumen', etiqueta: 'El volumen', tipo: 'numero', unidadCampo: 'idUnidadVolumen', unidadEtiqueta: 'La unidad de volumen', unidadFalta: 'Falta la unidad de volumen.' },
            { campo: 'dosis', etiqueta: 'La dosis', tipo: 'numero', unidadCampo: 'idUnidadDosis', unidadEtiqueta: 'La unidad de dosis', unidadFalta: 'Falta la unidad de dosis.' },
            { campo: 'idProductoAgroquimico', etiqueta: 'El producto', tipo: 'id' }
        ],
        fertilizacion: [
            { campo: 'dosis', etiqueta: 'La dosis', tipo: 'numero', unidadCampo: 'idUnidadDosis', unidadEtiqueta: 'La unidad de dosis', unidadFalta: 'Falta la unidad de dosis.' },
            { campo: 'cantidad', etiqueta: 'La cantidad', tipo: 'numero', unidadCampo: 'idUnidadCantidad', unidadEtiqueta: 'La unidad de cantidad', unidadFalta: 'Falta la unidad de cantidad.' },
            { campo: 'idNutriente', etiqueta: 'El nutriente', tipo: 'id' },
            { campo: 'idTipoFertilizante', etiqueta: 'El tipo de fertilizante', tipo: 'id' },
            { campo: 'idMetodoAplicacion', etiqueta: 'El método de aplicación', tipo: 'id' }
        ],
        cosecha: [
            { campo: 'rendimiento', etiqueta: 'El rendimiento', tipo: 'numero', unidadCampo: 'idUnidadRendimiento', unidadEtiqueta: 'La unidad de rendimiento', unidadFalta: 'Falta la unidad de rendimiento.' },
            { campo: 'humedadGrano', etiqueta: 'La humedad del grano', tipo: 'numero' },
            { campo: 'superficieCosechada', etiqueta: 'La superficie cosechada', tipo: 'numero', unidadCampo: 'idUnidadSuperficieCosechada', unidadEtiqueta: 'La unidad de superficie cosechada', unidadFalta: 'Falta la unidad de superficie cosechada.' }
        ],
        gasto: []
    };
    var CAMPOS_UNIDAD = [
        'superficie',
        'densidad',
        'volumen',
        'dosisPulverizacion',
        'dosisFertilizacion',
        'cantidad',
        'rendimiento',
        'superficieCosechada'
    ];

    var CLAVE_BOOTSTRAP = 'agroform-offline.bootstrap.v1';
    var CLAVE_COLA = 'agroform-offline.cola.v1';
    var URL_LABOR = '/Actividad/CrearLabor';
    var URL_GASTO = '/Gasto/Create';

    function textoPlano(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    function objetoPlano(valor) {
        if (!valor || typeof valor !== 'object' || Array.isArray(valor)) {
            return {};
        }
        return valor;
    }

    function enteroPositivo(valor) {
        if (typeof valor === 'number') {
            return Number.isSafeInteger(valor) && valor > 0 ? valor : null;
        }
        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!/^[1-9]\d*$/.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            return Number.isSafeInteger(numero) ? numero : null;
        }
        return null;
    }

    function enteroNoNegativo(valor) {
        if (typeof valor === 'number') {
            return Number.isSafeInteger(valor) && valor >= 0 ? valor : null;
        }
        if (typeof valor === 'string') {
            var texto = valor.trim();
            if (!/^\d+$/.test(texto)) {
                return null;
            }
            var numero = Number(texto);
            return Number.isSafeInteger(numero) ? numero : null;
        }
        return null;
    }

    function esFechaISOValida(texto) {
        if (typeof texto !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(texto)) {
            return false;
        }
        var anio = Number(texto.slice(0, 4));
        var mes = Number(texto.slice(5, 7));
        var dia = Number(texto.slice(8, 10));
        var fecha = new Date(Date.UTC(anio, mes - 1, dia));
        return fecha.getUTCFullYear() === anio
            && fecha.getUTCMonth() === mes - 1;
    }

    var formateadorFechaArgentina = null;

    function fechaLocalISO(fecha) {
        var valor = fecha instanceof Date ? fecha : new Date();
        if (isNaN(valor.getTime())) {
            valor = new Date();
        }
        if (!formateadorFechaArgentina) {
            formateadorFechaArgentina = new Intl.DateTimeFormat('en-CA', {
                timeZone: 'America/Argentina/Buenos_Aires',
                year: 'numeric',
                month: '2-digit',
                day: '2-digit'
            });
        }
        return formateadorFechaArgentina.format(valor);
    }

    function formatearUuid(hex) {
        return hex.slice(0, 8) + '-' + hex.slice(8, 12) + '-' + hex.slice(12, 16)
            + '-' + hex.slice(16, 20) + '-' + hex.slice(20, 32);
    }

    function generarClaveIdempotencia(cryptoImpl) {
        var cripto = cryptoImpl !== undefined
            ? cryptoImpl
            : (typeof crypto !== 'undefined' ? crypto : null);
        if (cripto && typeof cripto.randomUUID === 'function') {
            var uuid = cripto.randomUUID();
            if (typeof uuid === 'string' && uuid.trim() !== '') {
                return uuid.trim();
            }
        }
        if (cripto && typeof cripto.getRandomValues === 'function') {
            var bytes = new Uint8Array(16);
            cripto.getRandomValues(bytes);
            bytes[6] = (bytes[6] & 0x0f) | 0x40;
            bytes[8] = (bytes[8] & 0x3f) | 0x80;
            var hex = '';
            for (var i = 0; i < bytes.length; i++) {
                hex += (bytes[i] + 0x100).toString(16).slice(1);
            }
            return formatearUuid(hex);
        }
        var aleatorio = '';
        while (aleatorio.length < 32) {
            aleatorio += Math.floor(Math.random() * 16).toString(16);
        }
        return formatearUuid(aleatorio);
    }

    function construirHeadersCsrf(tokenCsrf) {
        var headers = {};
        if (typeof tokenCsrf === 'string' && tokenCsrf.trim() !== '') {
            headers['X-CSRF-TOKEN'] = tokenCsrf.trim();
        }
        return headers;
    }

    function normalizarCatalogo(lista) {
        if (!Array.isArray(lista)) {
            return [];
        }
        var resultado = [];
        for (var i = 0; i < lista.length; i++) {
            var item = lista[i];
            if (!item || typeof item !== 'object') {
                continue;
            }
            var id = enteroNoNegativo(item.id);
            if (id === null) {
                continue;
            }
            resultado.push({ id: id, nombre: textoPlano(item.nombre).trim() });
        }
        return resultado;
    }

    function normalizarLotes(lista) {
        if (!Array.isArray(lista)) {
            return [];
        }
        var resultado = [];
        for (var i = 0; i < lista.length; i++) {
            var item = lista[i];
            if (!item || typeof item !== 'object') {
                continue;
            }
            var id = enteroPositivo(item.id);
            if (id === null) {
                continue;
            }
            resultado.push({
                id: id,
                nombre: textoPlano(item.nombre).trim(),
                campoNombre: textoPlano(item.campoNombre).trim(),
                idCicloActivo: enteroPositivo(item.idCicloActivo),
                idCultivoActivo: enteroPositivo(item.idCultivoActivo)
            });
        }
        return resultado;
    }

    function normalizarOperaciones(valor) {
        var ops = objetoPlano(valor);
        var siembra = objetoPlano(ops.siembra);
        var pulverizacion = objetoPlano(ops.pulverizacion);
        var fertilizacion = objetoPlano(ops.fertilizacion);
        var cosecha = objetoPlano(ops.cosecha);
        var gasto = objetoPlano(ops.gasto);
        return {
            siembra: {
                idTipoActividad: enteroPositivo(siembra.idTipoActividad),
                metodosSiembra: normalizarCatalogo(siembra.metodosSiembra)
            },
            pulverizacion: {
                idTipoActividad: enteroPositivo(pulverizacion.idTipoActividad),
                productos: normalizarCatalogo(pulverizacion.productos)
            },
            fertilizacion: {
                idTipoActividad: enteroPositivo(fertilizacion.idTipoActividad),
                nutrientes: normalizarCatalogo(fertilizacion.nutrientes),
                tiposFertilizante: normalizarCatalogo(fertilizacion.tiposFertilizante),
                metodosAplicacion: normalizarCatalogo(fertilizacion.metodosAplicacion)
            },
            cosecha: {
                idTipoActividad: enteroPositivo(cosecha.idTipoActividad)
            },
            gasto: {
                tiposGasto: normalizarCatalogo(gasto.tiposGasto)
            }
        };
    }

    function normalizarUnidad(valor) {
        if (valor === null || valor === undefined) {
            return null;
        }
        if (typeof valor === 'number' || typeof valor === 'string') {
            var idSimple = enteroPositivo(valor);
            return idSimple === null ? null : { id: idSimple, nombre: '', sigla: '' };
        }
        if (typeof valor !== 'object' || Array.isArray(valor)) {
            return null;
        }
        var id = enteroPositivo(valor.id);
        if (id === null) {
            return null;
        }
        return {
            id: id,
            nombre: textoPlano(valor.nombre).trim(),
            sigla: textoPlano(valor.sigla).trim()
        };
    }

    function normalizarUnidades(valor) {
        var origen = objetoPlano(valor);
        var unidades = {};
        for (var i = 0; i < CAMPOS_UNIDAD.length; i++) {
            var campo = CAMPOS_UNIDAD[i];
            unidades[campo] = normalizarUnidad(origen[campo]);
        }
        var dosisLegacy = normalizarUnidad(origen.dosis);
        if (unidades.dosisPulverizacion === null) {
            unidades.dosisPulverizacion = dosisLegacy;
        }
        if (unidades.dosisFertilizacion === null) {
            unidades.dosisFertilizacion = dosisLegacy;
        }
        return unidades;
    }

    function normalizarBootstrap(valor) {
        if (!valor || typeof valor !== 'object' || Array.isArray(valor)) {
            return null;
        }
        var idLicencia = enteroPositivo(valor.idLicencia);
        var idUsuario = enteroPositivo(valor.idUsuario);
        if (idLicencia === null || idUsuario === null) {
            return null;
        }
        var campania = objetoPlano(valor.campania);
        var idCampania = enteroPositivo(valor.idCampania);
        var idCampaniaCampania = enteroPositivo(campania.id);
        if (idCampania === null) {
            idCampania = idCampaniaCampania;
        }
        if (idCampania === null
            || (idCampaniaCampania !== null && idCampaniaCampania !== idCampania)) {
            return null;
        }
        return {
            idLicencia: idLicencia,
            idUsuario: idUsuario,
            idCampania: idCampania,
            campania: {
                id: idCampania,
                nombre: textoPlano(campania.nombre).trim(),
                estado: textoPlano(campania.estado).trim()
            },
            lotes: normalizarLotes(valor.lotes),
            cultivos: normalizarCatalogo(valor.cultivos),
            operaciones: normalizarOperaciones(valor.operaciones),
            unidades: normalizarUnidades(valor.unidades),
            fechaServidor: esFechaISOValida(valor.fechaServidor) ? valor.fechaServidor : '',
            esDolarDefault: valor.esDolarDefault === true
        };
    }

    function interpretarRespuestaDatos(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudieron cargar los datos offline.';
            return { ok: false, mensaje: mensajeError, bootstrap: null, csrfToken: '' };
        }
        var bootstrap = normalizarBootstrap(respuesta.object);
        if (!bootstrap) {
            return {
                ok: false,
                mensaje: 'El servidor devolvió datos offline incompletos.',
                bootstrap: null,
                csrfToken: ''
            };
        }
        var tokenOrigen = respuesta.object && respuesta.object.csrfToken !== undefined
            ? respuesta.object.csrfToken
            : respuesta.csrfToken;
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : '',
            bootstrap: bootstrap,
            csrfToken: textoPlano(tokenOrigen).trim()
        };
    }

    function identidadDe(valor) {
        if (!valor || typeof valor !== 'object') {
            return { idLicencia: null, idUsuario: null, idCampania: null };
        }
        var campania = objetoPlano(valor.campania);
        var idCampania = enteroPositivo(valor.idCampania);
        if (idCampania === null) {
            idCampania = enteroPositivo(campania.id);
        }
        return {
            idLicencia: enteroPositivo(valor.idLicencia),
            idUsuario: enteroPositivo(valor.idUsuario),
            idCampania: idCampania
        };
    }

    function esMismaIdentidad(a, b) {
        var identidadA = identidadDe(a);
        var identidadB = identidadDe(b);
        return identidadA.idLicencia !== null
            && identidadA.idUsuario !== null
            && identidadA.idCampania !== null
            && identidadB.idLicencia !== null
            && identidadB.idUsuario !== null
            && identidadB.idCampania !== null
            && identidadA.idLicencia === identidadB.idLicencia
            && identidadA.idUsuario === identidadB.idUsuario
            && identidadA.idCampania === identidadB.idCampania;
    }

    function requiereLimpiarPorCambioIdentidad(cachePrevio, nuevo) {
        var identidadCache = identidadDe(cachePrevio);
        var identidadNueva = identidadDe(nuevo);
        if (identidadCache.idLicencia === null || identidadCache.idUsuario === null
            || identidadCache.idCampania === null
            || identidadNueva.idLicencia === null || identidadNueva.idUsuario === null
            || identidadNueva.idCampania === null) {
            return false;
        }
        return identidadCache.idLicencia !== identidadNueva.idLicencia
            || identidadCache.idUsuario !== identidadNueva.idUsuario
            || identidadCache.idCampania !== identidadNueva.idCampania;
    }

    function procesarRespuestaDatos(cachePrevio, respuesta) {
        var interpretado = interpretarRespuestaDatos(respuesta);
        if (!interpretado.ok) {
            return {
                ok: false,
                mensaje: interpretado.mensaje,
                bootstrap: null,
                csrfToken: '',
                cambioIdentidad: false
            };
        }
        var cambio = requiereLimpiarPorCambioIdentidad(cachePrevio, interpretado.bootstrap);
        return {
            ok: true,
            mensaje: interpretado.mensaje,
            bootstrap: interpretado.bootstrap,
            csrfToken: interpretado.csrfToken,
            cambioIdentidad: cambio
        };
    }

    function leerNumero(valor) {
        if (valor === null || valor === undefined) {
            return { ok: true, vacio: true, valor: null };
        }
        if (typeof valor === 'string' && valor.trim() === '') {
            return { ok: true, vacio: true, valor: null };
        }
        var numero = typeof valor === 'number' ? valor : Number(String(valor).trim());
        if (!Number.isFinite(numero)) {
            return { ok: false, vacio: false, valor: null };
        }
        return { ok: true, vacio: false, valor: numero };
    }

    function leerNumeroNoNegativo(entrada, definicion, errores) {
        var lectura = leerNumero(entrada[definicion.campo]);
        if (!lectura.ok) {
            errores.push(definicion.etiqueta + ' debe ser un número válido.');
            return null;
        }
        if (lectura.vacio) {
            return null;
        }
        if (lectura.valor < 0) {
            errores.push(definicion.etiqueta + ' no puede ser negativo.');
            return null;
        }
        return lectura.valor;
    }

    function leerEnteroOpcional(entrada, definicion, errores) {
        var bruto = entrada[definicion.campo];
        if (bruto === null || bruto === undefined
            || (typeof bruto === 'string' && bruto.trim() === '')) {
            return null;
        }
        var numero = enteroPositivo(bruto);
        if (numero === null) {
            errores.push(definicion.etiqueta + ' es inválido.');
            return null;
        }
        return numero;
    }

    function normalizarFormulario(tipo, datos) {
        var tipoNorm = textoPlano(tipo).trim().toLowerCase();
        if (TIPOS_OPERACION.indexOf(tipoNorm) === -1) {
            return { valido: false, errores: ['Tipo de operación inválido.'], datos: null };
        }
        var entrada = objetoPlano(datos);
        var errores = [];
        var fecha = textoPlano(entrada.fecha).trim();
        if (!esFechaISOValida(fecha)) {
            errores.push('Ingresá una fecha válida (AAAA-MM-DD).');
        }
        var observacion = textoPlano(entrada.observacion).trim();
        var esDolar = entrada.esDolar === true;

        var lecturaCosto = leerNumero(entrada.costo);
        var costo = 0;
        if (!lecturaCosto.ok) {
            errores.push('El costo debe ser un número válido.');
        } else if (lecturaCosto.vacio) {
            if (tipoNorm === 'gasto') {
                errores.push('Ingresá un costo mayor a 0.');
            }
        } else if (lecturaCosto.valor < 0) {
            errores.push('El costo no puede ser negativo.');
        } else if (tipoNorm === 'gasto' && lecturaCosto.valor <= 0) {
            errores.push('Ingresá un costo mayor a 0.');
        } else {
            costo = lecturaCosto.valor;
        }

        var normalizado = {
            tipo: tipoNorm,
            fecha: fecha,
            costo: costo,
            esDolar: esDolar,
            observacion: observacion
        };

        if (tipoNorm === 'gasto') {
            var tipoGasto = enteroNoNegativo(entrada.tipoGasto);
            if (tipoGasto === null) {
                errores.push('Seleccioná un tipo de gasto.');
            } else {
                normalizado.tipoGasto = tipoGasto;
            }
        } else {
            var idLote = enteroPositivo(entrada.idLote);
            if (idLote === null) {
                errores.push('Seleccioná un lote.');
            } else {
                normalizado.idLote = idLote;
            }
            if (tipoNorm === 'siembra' || tipoNorm === 'cosecha') {
                var idCultivo = enteroPositivo(entrada.idCultivo);
                if (idCultivo === null) {
                    errores.push('Seleccioná un cultivo.');
                } else {
                    normalizado.idCultivo = idCultivo;
                }
            }
            var campos = ESPECIFICOS[tipoNorm];
            for (var i = 0; i < campos.length; i++) {
                var definicion = campos[i];
                var valor;
                var valorUnidad = null;
                if (definicion.tipo === 'numero') {
                    valor = leerNumeroNoNegativo(entrada, definicion, errores);
                    if (valor !== null && definicion.unidadCampo) {
                        var erroresAntesUnidad = errores.length;
                        valorUnidad = leerEnteroOpcional(entrada, {
                            campo: definicion.unidadCampo,
                            etiqueta: definicion.unidadEtiqueta
                        }, errores);
                        if (valorUnidad === null && errores.length === erroresAntesUnidad) {
                            errores.push(definicion.unidadFalta);
                        }
                    }
                } else {
                    valor = leerEnteroOpcional(entrada, definicion, errores);
                }
                if (valor !== null) {
                    normalizado[definicion.campo] = valor;
                }
                if (valorUnidad !== null) {
                    normalizado[definicion.unidadCampo] = valorUnidad;
                }
            }
            if (tipoNorm === 'pulverizacion') {
                var condiciones = textoPlano(entrada.condicionesClimaticas).trim();
                if (condiciones !== '') {
                    normalizado.condicionesClimaticas = condiciones;
                }
            }
        }

        return {
            valido: errores.length === 0,
            errores: errores,
            datos: errores.length === 0 ? normalizado : null
        };
    }

    function existeEnCatalogo(lista, id) {
        for (var i = 0; i < lista.length; i++) {
            if (lista[i].id === id) {
                return true;
            }
        }
        return false;
    }

    function buscarLote(bootstrap, idLote) {
        for (var i = 0; i < bootstrap.lotes.length; i++) {
            if (bootstrap.lotes[i].id === idLote) {
                return bootstrap.lotes[i];
            }
        }
        return null;
    }

    function armarPayloadNormalizado(datos, clave, bootstrap) {
        if (datos.tipo === 'gasto') {
            if (!existeEnCatalogo(bootstrap.operaciones.gasto.tiposGasto, datos.tipoGasto)) {
                return {
                    valido: false,
                    errores: ['El tipo de gasto seleccionado no está disponible.'],
                    payload: null
                };
            }
            return {
                valido: true,
                errores: [],
                payload: {
                    claveIdempotencia: clave,
                    tipoGasto: datos.tipoGasto,
                    observacion: datos.observacion,
                    fecha: datos.fecha,
                    costo: datos.costo,
                    esDolar: datos.esDolar
                }
            };
        }

        var lote = buscarLote(bootstrap, datos.idLote);
        if (!lote) {
            return {
                valido: false,
                errores: ['El lote seleccionado no está disponible.'],
                payload: null
            };
        }
        if (datos.tipo === 'siembra' || datos.tipo === 'cosecha') {
            if (!existeEnCatalogo(bootstrap.cultivos, datos.idCultivo)) {
                return {
                    valido: false,
                    errores: ['El cultivo seleccionado no está disponible.'],
                    payload: null
                };
            }
        }
        var configuracion = bootstrap.operaciones[datos.tipo];
        var idTipoActividad = enteroPositivo(configuracion.idTipoActividad);
        if (idTipoActividad === null) {
            return {
                valido: false,
                errores: ['No se pudo obtener el tipo de actividad.'],
                payload: null
            };
        }

        var datosEspecificos = {
            costo: datos.costo,
            esDolar: datos.esDolar
        };
        if (datos.tipo === 'siembra' || datos.tipo === 'cosecha') {
            datosEspecificos.idCultivo = datos.idCultivo;
        }
        var campos = ESPECIFICOS[datos.tipo];
        for (var i = 0; i < campos.length; i++) {
            var definicion = campos[i];
            if (datos[definicion.campo] !== undefined) {
                datosEspecificos[definicion.campo] = datos[definicion.campo];
            }
            if (definicion.unidadCampo && datos[definicion.unidadCampo] !== undefined) {
                datosEspecificos[definicion.unidadCampo] = datos[definicion.unidadCampo];
            }
        }
        if (datos.tipo === 'pulverizacion' && datos.condicionesClimaticas) {
            datosEspecificos.condicionesClimaticas = datos.condicionesClimaticas;
        }

        var payload = {
            claveIdempotencia: clave,
            fecha: datos.fecha,
            lotesIds: [lote.id],
            tipoIdActividad: idTipoActividad,
            observacion: datos.observacion,
            datosEspecificos: datosEspecificos
        };
        if (datos.tipo !== 'siembra' && lote.idCicloActivo !== null) {
            payload.idCicloCultivo = lote.idCicloActivo;
        }
        return { valido: true, errores: [], payload: payload };
    }

    function armarOperacion(tipo, datos, clave, bootstrap) {
        var formulario = normalizarFormulario(tipo, datos);
        var errores = formulario.errores.slice();
        var claveNorm = textoPlano(clave).trim();
        if (claveNorm === '') {
            errores.push('Falta la clave de idempotencia.');
        }
        var boot = normalizarBootstrap(bootstrap);
        if (!boot) {
            errores.push('Los datos offline no están disponibles.');
        }
        if (errores.length > 0) {
            return {
                valido: false,
                errores: errores,
                datos: formulario.datos,
                bootstrap: boot,
                payload: null
            };
        }
        var armado = armarPayloadNormalizado(formulario.datos, claveNorm, boot);
        if (!armado.valido) {
            return {
                valido: false,
                errores: armado.errores,
                datos: formulario.datos,
                bootstrap: boot,
                payload: null
            };
        }
        return {
            valido: true,
            errores: [],
            datos: formulario.datos,
            bootstrap: boot,
            payload: armado.payload
        };
    }

    function construirPayloadOperacion(tipo, datos, clave, bootstrap) {
        var armado = armarOperacion(tipo, datos, clave, bootstrap);
        return {
            valido: armado.valido,
            errores: armado.errores,
            payload: armado.payload
        };
    }

    function construirEtiquetaItem(datos, bootstrap) {
        var partes = [etiquetaTipoOperacion(datos.tipo)];
        if (datos.tipo === 'gasto') {
            var nombreGasto = '';
            var catalogo = bootstrap.operaciones.gasto.tiposGasto;
            for (var i = 0; i < catalogo.length; i++) {
                if (catalogo[i].id === datos.tipoGasto) {
                    nombreGasto = catalogo[i].nombre;
                }
            }
            if (nombreGasto !== '') {
                partes.push(nombreGasto);
            }
        } else {
            var lote = buscarLote(bootstrap, datos.idLote);
            if (lote.nombre !== '') {
                partes.push(lote.nombre);
            }
        }
        partes.push(datos.fecha);
        return partes.join(' · ');
    }

    function construirItemCola(tipo, datos, bootstrap, opciones) {
        var op = objetoPlano(opciones);
        var clave = textoPlano(op.claveIdempotencia).trim();
        if (clave === '') {
            clave = generarClaveIdempotencia(op.cryptoImpl);
        }
        var armado = armarOperacion(tipo, datos, clave, bootstrap);
        if (!armado.valido) {
            return { valido: false, errores: armado.errores, item: null };
        }
        return {
            valido: true,
            errores: [],
            item: {
                claveIdempotencia: clave,
                tipo: armado.datos.tipo,
                etiqueta: construirEtiquetaItem(armado.datos, armado.bootstrap),
                fecha: armado.datos.fecha,
                payload: armado.payload,
                idLicencia: armado.bootstrap.idLicencia,
                idUsuario: armado.bootstrap.idUsuario,
                idCampania: armado.bootstrap.idCampania,
                estado: 'pendiente',
                error: ''
            }
        };
    }

    function normalizarItemCola(item) {
        if (!item || typeof item !== 'object' || Array.isArray(item)) {
            return null;
        }
        var clave = textoPlano(item.claveIdempotencia).trim();
        var tipo = textoPlano(item.tipo).trim().toLowerCase();
        if (clave === '' || TIPOS_OPERACION.indexOf(tipo) === -1) {
            return null;
        }
        var payload = item.payload;
        if (!payload || typeof payload !== 'object' || Array.isArray(payload)) {
            return null;
        }
        var idLicencia = enteroPositivo(item.idLicencia);
        var idUsuario = enteroPositivo(item.idUsuario);
        var idCampania = enteroPositivo(item.idCampania);
        if (idLicencia === null || idUsuario === null || idCampania === null) {
            return null;
        }
        var estado = item.estado === 'error' ? 'error' : 'pendiente';
        return {
            claveIdempotencia: clave,
            tipo: tipo,
            etiqueta: textoPlano(item.etiqueta),
            fecha: textoPlano(item.fecha),
            payload: payload,
            idLicencia: idLicencia,
            idUsuario: idUsuario,
            idCampania: idCampania,
            estado: estado,
            error: estado === 'error' ? textoPlano(item.error) : ''
        };
    }

    function normalizarCola(valor) {
        if (!Array.isArray(valor)) {
            return [];
        }
        var resultado = [];
        var vistas = [];
        for (var i = 0; i < valor.length; i++) {
            var item = normalizarItemCola(valor[i]);
            if (!item) {
                continue;
            }
            if (vistas.indexOf(item.claveIdempotencia) !== -1) {
                continue;
            }
            vistas.push(item.claveIdempotencia);
            resultado.push(item);
        }
        return resultado;
    }

    function listarPendientes(cola) {
        return normalizarCola(cola).filter(function (item) {
            return item.estado === 'pendiente';
        });
    }

    function listarErrores(cola) {
        return normalizarCola(cola).filter(function (item) {
            return item.estado === 'error';
        });
    }

    function contarEstadosCola(cola) {
        var base = normalizarCola(cola);
        var pendientes = 0;
        var errores = 0;
        for (var i = 0; i < base.length; i++) {
            if (base[i].estado === 'error') {
                errores += 1;
            } else {
                pendientes += 1;
            }
        }
        return { total: base.length, pendientes: pendientes, errores: errores };
    }

    function agregarItemCola(cola, item) {
        var base = normalizarCola(cola);
        var normalizado = normalizarItemCola(item);
        if (!normalizado) {
            return { cola: base, agregado: false };
        }
        for (var i = 0; i < base.length; i++) {
            if (base[i].claveIdempotencia === normalizado.claveIdempotencia) {
                return { cola: base, agregado: false };
            }
        }
        return { cola: base.concat([normalizado]), agregado: true };
    }

    function marcarItemError(cola, clave, mensaje) {
        var base = normalizarCola(cola);
        var claveNorm = textoPlano(clave).trim();
        var textoError = textoPlano(mensaje).trim();
        if (textoError === '') {
            textoError = 'No se pudo sincronizar la operación.';
        }
        var actualizado = false;
        var nueva = base.map(function (item) {
            if (item.claveIdempotencia !== claveNorm) {
                return item;
            }
            actualizado = true;
            return Object.assign({}, item, { estado: 'error', error: textoError });
        });
        return { cola: nueva, actualizado: actualizado };
    }

    function marcarItemPendiente(cola, clave) {
        var base = normalizarCola(cola);
        var claveNorm = textoPlano(clave).trim();
        var actualizado = false;
        var nueva = base.map(function (item) {
            if (item.claveIdempotencia !== claveNorm) {
                return item;
            }
            actualizado = true;
            return Object.assign({}, item, { estado: 'pendiente', error: '' });
        });
        return { cola: nueva, actualizado: actualizado };
    }

    function eliminarItemCola(cola, clave) {
        var base = normalizarCola(cola);
        var claveNorm = textoPlano(clave).trim();
        var nueva = base.filter(function (item) {
            return item.claveIdempotencia !== claveNorm;
        });
        return { cola: nueva, eliminado: nueva.length !== base.length };
    }

    function filtrarColaPorIdentidad(cola, bootstrap) {
        var base = normalizarCola(cola);
        var identidad = identidadDe(bootstrap);
        if (identidad.idLicencia === null || identidad.idUsuario === null || identidad.idCampania === null) {
            return [];
        }
        return base.filter(function (item) {
            return item.idLicencia === identidad.idLicencia
                && item.idUsuario === identidad.idUsuario
                && item.idCampania === identidad.idCampania;
        });
    }

    function crearAlmacenCola(storage) {
        var adaptador = objetoPlano(storage);

        function leerCrudo() {
            if (typeof adaptador.leer !== 'function') {
                return Promise.resolve([]);
            }
            return Promise.resolve(adaptador.leer()).then(function (valor) {
                return normalizarCola(valor);
            });
        }

        function escribirCrudo(cola) {
            var normalizada = normalizarCola(cola);
            if (typeof adaptador.escribir !== 'function') {
                return Promise.resolve(normalizada);
            }
            return Promise.resolve(adaptador.escribir(normalizada)).then(function () {
                return normalizada;
            });
        }

        function ejecutarMutacion(mutar) {
            if (typeof adaptador.actualizar === 'function') {
                return Promise.resolve().then(function () {
                    return adaptador.actualizar(mutar);
                });
            }
            return leerCrudo().then(function (cola) {
                var cambio = mutar(cola);
                if (!cambio.cambiar) {
                    return cambio.resultado;
                }
                return escribirCrudo(cambio.cola).then(function (guardada) {
                    return Object.assign({}, cambio.resultado, { cola: guardada });
                });
            });
        }

        return {
            cargar: leerCrudo,
            guardar: escribirCrudo,
            agregar: function (item) {
                return ejecutarMutacion(function (colaCruda) {
                    var cola = normalizarCola(colaCruda);
                    var resultado = agregarItemCola(cola, item);
                    return { cambiar: resultado.agregado, cola: resultado.cola, resultado: resultado };
                });
            },
            marcarError: function (clave, mensaje) {
                return ejecutarMutacion(function (colaCruda) {
                    var cola = normalizarCola(colaCruda);
                    var resultado = marcarItemError(cola, clave, mensaje);
                    return { cambiar: resultado.actualizado, cola: resultado.cola, resultado: resultado };
                });
            },
            reintentar: function (clave) {
                return ejecutarMutacion(function (colaCruda) {
                    var cola = normalizarCola(colaCruda);
                    var resultado = marcarItemPendiente(cola, clave);
                    return { cambiar: resultado.actualizado, cola: resultado.cola, resultado: resultado };
                });
            },
            eliminar: function (clave) {
                return ejecutarMutacion(function (colaCruda) {
                    var cola = normalizarCola(colaCruda);
                    var resultado = eliminarItemCola(cola, clave);
                    return { cambiar: resultado.eliminado, cola: resultado.cola, resultado: resultado };
                });
            },
            limpiar: function () {
                return escribirCrudo([]);
            }
        };
    }

    function construirSolicitudSync(item, tokenCsrf) {
        var normalizado = normalizarItemCola(item);
        if (!normalizado) {
            return null;
        }
        return {
            url: normalizado.tipo === 'gasto' ? URL_GASTO : URL_LABOR,
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(normalizado.payload),
            headers: construirHeadersCsrf(tokenCsrf)
        };
    }

    async function sincronizarCola(opciones) {
        var op = objetoPlano(opciones);
        var cola = normalizarCola(op.cola);
        var transporte = typeof op.transporte === 'function' ? op.transporte : null;
        var persistir = typeof op.persistir === 'function' ? op.persistir : null;
        var resultado = {
            ok: true,
            cola: cola,
            procesados: 0,
            exitosos: 0,
            errores: 0,
            detenidoPorRed: false,
            requiereSesion: false,
            mensaje: ''
        };
        if (!transporte) {
            resultado.ok = false;
            resultado.mensaje = 'No se pudo sincronizar: transporte no disponible.';
            return resultado;
        }

        var idLicencia = enteroPositivo(op.idLicencia);
        var idUsuario = enteroPositivo(op.idUsuario);
        var idCampania = enteroPositivo(op.idCampania);
        if (idLicencia === null || idUsuario === null || idCampania === null) {
            resultado.ok = false;
            resultado.mensaje = 'No se pudo validar la licencia, el usuario o la campaña para sincronizar.';
            return resultado;
        }

        var pendientes = listarPendientes(cola);
        for (var i = 0; i < pendientes.length; i++) {
            var item = pendientes[i];
            resultado.procesados += 1;

            if (item.idLicencia !== idLicencia
                || item.idUsuario !== idUsuario
                || item.idCampania !== idCampania) {
                var mensajeContexto = 'La operación pertenece a otra licencia, usuario o campaña y no se envió.';
                resultado.cola = marcarItemError(resultado.cola, item.claveIdempotencia, mensajeContexto).cola;
                resultado.errores += 1;
                if (persistir) {
                    await persistir({
                        tipo: 'marcarError',
                        clave: item.claveIdempotencia,
                        mensaje: mensajeContexto
                    });
                }
                continue;
            }

            var solicitud = construirSolicitudSync(item, op.tokenCsrf);
            var status = 0;
            var cuerpo = null;
            try {
                var bruto = await transporte(solicitud);
                if (bruto && typeof bruto === 'object') {
                    status = typeof bruto.status === 'number' && isFinite(bruto.status) ? bruto.status : 0;
                    cuerpo = bruto.response !== undefined ? bruto.response : null;
                }
            } catch (error) {
                status = 0;
                cuerpo = null;
            }

            if (status === 401 || status === 403) {
                resultado.requiereSesion = true;
                resultado.mensaje = 'Tu sesión venció o no tenés permisos para sincronizar. Volvé a iniciar sesión.';
                break;
            }

            if (status === 408 || status === 429) {
                resultado.detenidoPorRed = true;
                resultado.mensaje = 'El servidor está ocupado o la conexión es lenta. Las operaciones pendientes se reintentarán.';
                break;
            }

            if (status >= 400 && status < 500) {
                var esObjetoError = cuerpo && typeof cuerpo === 'object';
                var mensajeError = esObjetoError ? textoPlano(cuerpo.message).trim() : '';
                if (mensajeError === '') {
                    mensajeError = 'El servidor rechazó la operación (HTTP ' + status + ').';
                }
                resultado.cola = marcarItemError(resultado.cola, item.claveIdempotencia, mensajeError).cola;
                resultado.errores += 1;
                if (persistir) {
                    await persistir({
                        tipo: 'marcarError',
                        clave: item.claveIdempotencia,
                        mensaje: mensajeError
                    });
                }
                continue;
            }

            if (status >= 200 && status < 300) {
                var esObjetoCuerpo = cuerpo && typeof cuerpo === 'object';
                if (esObjetoCuerpo && cuerpo.success === true) {
                    resultado.cola = eliminarItemCola(resultado.cola, item.claveIdempotencia).cola;
                    resultado.exitosos += 1;
                    if (persistir) {
                        await persistir({
                            tipo: 'eliminar',
                            clave: item.claveIdempotencia
                        });
                    }
                    continue;
                }
                if (esObjetoCuerpo && cuerpo.success === false) {
                    var mensajeRechazo = textoPlano(cuerpo.message).trim();
                    if (mensajeRechazo === '') {
                        mensajeRechazo = 'El servidor rechazó la operación.';
                    }
                    resultado.cola = marcarItemError(resultado.cola, item.claveIdempotencia, mensajeRechazo).cola;
                    resultado.errores += 1;
                    if (persistir) {
                        await persistir({
                            tipo: 'marcarError',
                            clave: item.claveIdempotencia,
                            mensaje: mensajeRechazo
                        });
                    }
                    continue;
                }
                resultado.detenidoPorRed = true;
                resultado.mensaje = 'No se pudo interpretar la respuesta del servidor. Se reintentará al recuperar la conexión.';
                break;
            }

            resultado.detenidoPorRed = true;
            resultado.mensaje = status >= 500
                ? 'El servidor no está disponible por el momento. Las operaciones pendientes se reintentarán.'
                : 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.';
            break;
        }

        return resultado;
    }

    function normalizarCoordenada(valor, minimo, maximo) {
        if (valor === null || valor === undefined || valor === '') {
            return null;
        }
        var numero = typeof valor === 'number' ? valor : Number(String(valor).trim());
        if (!Number.isFinite(numero) || numero < minimo || numero > maximo) {
            return null;
        }
        return numero;
    }

    function agregarGpsAObservacion(observacion, latitud, longitud) {
        var base = textoPlano(observacion).trim();
        var lat = normalizarCoordenada(latitud, -90, 90);
        var lng = normalizarCoordenada(longitud, -180, 180);
        if (lat === null || lng === null) {
            return base;
        }
        if (base.indexOf('GPS:') !== -1) {
            return base;
        }
        var texto = 'GPS: ' + lat.toFixed(4) + ', ' + lng.toFixed(4);
        if (base === '') {
            return texto;
        }
        return base + '\n' + texto;
    }

    function etiquetaTipoOperacion(tipo) {
        var clave = textoPlano(tipo).trim().toLowerCase();
        return ETIQUETAS_TIPO[clave] || 'Operación';
    }

    function etiquetaEstadoItem(estado) {
        return estado === 'error' ? 'Error' : 'Pendiente';
    }

    function claseBadgeEstadoItem(estado) {
        return estado === 'error' ? 'bg-danger' : 'bg-warning text-dark';
    }

    function formatearMonto(costo, esDolar) {
        var numero = Number(costo);
        if (!Number.isFinite(numero)) {
            numero = 0;
        }
        var negativo = numero < 0;
        var partes = Math.abs(numero).toFixed(2).split('.');
        var entero = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        var signo = negativo ? '-' : '';
        return (esDolar === true ? 'US$ ' : '$ ') + signo + entero + ',' + partes[1];
    }

    return {
        CLAVE_BOOTSTRAP: CLAVE_BOOTSTRAP,
        CLAVE_COLA: CLAVE_COLA,
        TIPOS_OPERACION: TIPOS_OPERACION,
        agregarGpsAObservacion: agregarGpsAObservacion,
        agregarItemCola: agregarItemCola,
        claseBadgeEstadoItem: claseBadgeEstadoItem,
        construirHeadersCsrf: construirHeadersCsrf,
        construirItemCola: construirItemCola,
        construirPayloadOperacion: construirPayloadOperacion,
        construirSolicitudSync: construirSolicitudSync,
        contarEstadosCola: contarEstadosCola,
        crearAlmacenCola: crearAlmacenCola,
        eliminarItemCola: eliminarItemCola,
        esFechaISOValida: esFechaISOValida,
        esMismaIdentidad: esMismaIdentidad,
        etiquetaEstadoItem: etiquetaEstadoItem,
        etiquetaTipoOperacion: etiquetaTipoOperacion,
        fechaLocalISO: fechaLocalISO,
        filtrarColaPorIdentidad: filtrarColaPorIdentidad,
        formatearMonto: formatearMonto,
        generarClaveIdempotencia: generarClaveIdempotencia,
        identidadDe: identidadDe,
        interpretarRespuestaDatos: interpretarRespuestaDatos,
        listarErrores: listarErrores,
        listarPendientes: listarPendientes,
        marcarItemError: marcarItemError,
        marcarItemPendiente: marcarItemPendiente,
        normalizarBootstrap: normalizarBootstrap,
        normalizarCola: normalizarCola,
        normalizarFormulario: normalizarFormulario,
        normalizarItemCola: normalizarItemCola,
        procesarRespuestaDatos: procesarRespuestaDatos,
        requiereLimpiarPorCambioIdentidad: requiereLimpiarPorCambioIdentidad,
        sincronizarCola: sincronizarCola
    };
});
