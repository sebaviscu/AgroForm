/*
 * Helpers puros para la importación de campos y lotes.
 * Sin jQuery ni DOM: se usa desde importacion.js y se puede testear con Node.
 */
(function (root, factory) {
    'use strict';

    var api = factory();

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = api;
    }

    if (root) {
        root.ImportacionCore = api;
    }
})(typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : null), function () {
    'use strict';

    var EXTENSIONES_PERMITIDAS = ['.csv', '.tsv', '.xlsx', '.kml', '.geojson', '.json'];
    var MAX_BYTES_POR_DEFECTO = 2 * 1024 * 1024;
    var MAX_CARACTERES_CAMPO = 150;
    var MIME_GENERICO = 'application/octet-stream';
    var TIPOS_MIME = {
        '.csv': ['text/csv', 'text/plain', 'application/csv', 'application/vnd.ms-excel'],
        '.tsv': ['text/tab-separated-values', 'text/csv', 'text/plain', 'application/vnd.ms-excel'],
        '.xlsx': ['application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', 'application/vnd.ms-excel', 'application/zip', 'application/x-zip-compressed'],
        '.kml': ['application/vnd.google-earth.kml+xml', 'application/xml', 'text/xml', 'text/plain'],
        '.geojson': ['application/geo+json', 'application/json', 'text/json', 'text/plain'],
        '.json': ['application/geo+json', 'application/json', 'text/json', 'text/plain']
    };

    function textoPlano(valor) {
        if (valor === null || valor === undefined) {
            return '';
        }
        return String(valor);
    }

    function numeroO(valor, porDefecto) {
        if (valor === null || valor === undefined || valor === '') {
            return porDefecto;
        }
        var numero = Number(valor);
        return Number.isFinite(numero) ? numero : porDefecto;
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

    function obtenerMaxBytes(opciones) {
        if (!opciones || typeof opciones !== 'object') {
            return MAX_BYTES_POR_DEFECTO;
        }
        var valor = Number(opciones.maxBytes);
        if (!Number.isFinite(valor) || valor <= 0) {
            return MAX_BYTES_POR_DEFECTO;
        }
        return valor;
    }

    /**
     * Valida nombre/extensión, tamaño y MIME básico de un archivo antes de
     * enviarlo al backend. Devuelve { valido, errores }.
     */
    function validarArchivo(archivo, opciones) {
        var errores = [];

        if (!archivo || typeof archivo !== 'object') {
            errores.push('Seleccioná un archivo para importar.');
            return { valido: false, errores: errores };
        }

        var nombre = textoPlano(archivo.nombre !== undefined ? archivo.nombre : archivo.name).trim();
        var extension = normalizarExtension(nombre);

        if (!nombre) {
            errores.push('Seleccioná un archivo para importar.');
        } else if (EXTENSIONES_PERMITIDAS.indexOf(extension) === -1) {
            errores.push('Formato no soportado. Usá CSV, TSV, XLSX, KML o GeoJSON.');
        }

        var tamano = Number(archivo.tamano !== undefined ? archivo.tamano : archivo.size);
        if (!Number.isFinite(tamano) || tamano <= 0) {
            errores.push('El archivo está vacío.');
        } else if (tamano > obtenerMaxBytes(opciones)) {
            errores.push('El archivo supera el tamaño máximo permitido.');
        }

        var tipo = normalizarTipoMime(archivo.tipo !== undefined ? archivo.tipo : archivo.type);
        if (tipo && extension && EXTENSIONES_PERMITIDAS.indexOf(extension) !== -1) {
            var permitidos = TIPOS_MIME[extension];
            if (tipo !== MIME_GENERICO && permitidos.indexOf(tipo) === -1) {
                errores.push('El tipo de archivo no es válido para la extensión.');
            }
        }

        return { valido: errores.length === 0, errores: errores };
    }

    /**
     * Arma el FormData que se envía a Previsualizar/Confirmar. Solo incluye el
     * archivo y el campo destino: nunca IDs de licencia/campaña.
     */
    function construirFormData(archivo, campoPorDefecto, FormDataImpl) {
        var errores = [];

        if (!archivo || typeof archivo !== 'object') {
            errores.push('Seleccioná un archivo para importar.');
        }

        var campo = textoPlano(campoPorDefecto).trim();
        if (campo.length > MAX_CARACTERES_CAMPO) {
            errores.push('El campo destino no puede superar los 150 caracteres.');
        }

        if (typeof FormDataImpl !== 'function') {
            errores.push('No se pudo preparar el archivo para enviar.');
        }

        if (errores.length > 0) {
            return { valido: false, formData: null, errores: errores };
        }

        var formData = new FormDataImpl();
        formData.append('archivo', archivo);
        if (campo) {
            formData.append('campoPorDefecto', campo);
        }

        return { valido: true, formData: formData, errores: [] };
    }

    function formatearNumeroCorto(valor) {
        if (valor === null || valor === undefined || valor === '') {
            return '-';
        }
        var numero = Number(valor);
        if (!Number.isFinite(numero)) {
            return String(valor);
        }
        return String(numero).replace('.', ',');
    }

    function normalizarFila(fila) {
        var obj = fila && typeof fila === 'object' ? fila : {};
        var numeroFila = Number(obj.numeroFila);
        var superficie = obj.superficieHectareas;
        var latitud = obj.latitud;
        var longitud = obj.longitud;

        return {
            numeroFila: Number.isFinite(numeroFila) ? numeroFila : 0,
            campoNombre: textoPlano(obj.campoNombre),
            loteNombre: textoPlano(obj.loteNombre),
            superficieHectareas: superficie === undefined ? null : superficie,
            latitud: latitud === undefined ? null : latitud,
            longitud: longitud === undefined ? null : longitud,
            ubicacion: textoPlano(obj.ubicacion),
            tienePoligono: obj.tienePoligono === true,
            estado: textoPlano(obj.estado),
            mensaje: textoPlano(obj.mensaje)
        };
    }

    function normalizarFilas(filas) {
        if (!Array.isArray(filas)) {
            return [];
        }
        return filas.map(normalizarFila);
    }

    /**
     * Interpreta la GenericResponse<ImportacionPreviewDto> del backend.
     */
    function interpretarPreview(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo analizar el archivo.';
            return {
                ok: false,
                mensaje: mensajeError,
                formato: '',
                totalFilas: 0,
                filasValidas: 0,
                filasOmitidas: 0,
                filasConError: 0,
                filas: []
            };
        }

        var obj = respuesta.object && typeof respuesta.object === 'object' ? respuesta.object : {};
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : 'Archivo analizado correctamente.',
            formato: textoPlano(obj.formato),
            totalFilas: numeroO(obj.totalFilas, 0),
            filasValidas: numeroO(obj.filasValidas, 0),
            filasOmitidas: numeroO(obj.filasOmitidas, 0),
            filasConError: numeroO(obj.filasConError, 0),
            filas: normalizarFilas(obj.filas)
        };
    }

    /**
     * Interpreta la GenericResponse<ImportacionResumenDto> del backend.
     */
    function interpretarConfirmacion(respuesta) {
        if (!respuesta || typeof respuesta !== 'object' || respuesta.success !== true) {
            var mensajeError = respuesta && typeof respuesta === 'object' && respuesta.message
                ? String(respuesta.message)
                : 'No se pudo importar el archivo.';
            return {
                ok: false,
                mensaje: mensajeError,
                formato: '',
                totalFilas: 0,
                camposCreados: 0,
                lotesCreados: 0,
                omitidos: 0,
                errores: 0,
                filas: []
            };
        }

        var obj = respuesta.object && typeof respuesta.object === 'object' ? respuesta.object : {};
        return {
            ok: true,
            mensaje: respuesta.message ? String(respuesta.message) : 'Importación finalizada correctamente.',
            formato: textoPlano(obj.formato),
            totalFilas: numeroO(obj.totalFilas, 0),
            camposCreados: numeroO(obj.camposCreados, 0),
            lotesCreados: numeroO(obj.lotesCreados, 0),
            omitidos: numeroO(obj.omitidos, 0),
            errores: numeroO(obj.errores, 0),
            filas: normalizarFilas(obj.filas)
        };
    }

    function resumirPreview(resumen) {
        var datos = resumen && typeof resumen === 'object' ? resumen : {};
        var formato = textoPlano(datos.formato) || 'desconocido';
        return 'Formato ' + formato + ': ' + numeroO(datos.totalFilas, 0) + ' filas, '
            + numeroO(datos.filasValidas, 0) + ' válidas, '
            + numeroO(datos.filasOmitidas, 0) + ' omitidas, '
            + numeroO(datos.filasConError, 0) + ' con error.';
    }

    function resumirConfirmacion(resumen) {
        var datos = resumen && typeof resumen === 'object' ? resumen : {};
        return 'Se crearon ' + numeroO(datos.camposCreados, 0) + ' campos y '
            + numeroO(datos.lotesCreados, 0) + ' lotes; '
            + numeroO(datos.omitidos, 0) + ' omitidas y '
            + numeroO(datos.errores, 0) + ' con error.';
    }

    function claseBadgeEstado(estado) {
        var texto = textoPlano(estado);
        if (texto === 'Valida' || texto === 'Creada') {
            return 'bg-success';
        }
        if (texto === 'Omitida') {
            return 'bg-secondary';
        }
        if (texto === 'Error') {
            return 'bg-danger';
        }
        return 'bg-light text-dark';
    }

    function etiquetaEstado(estado) {
        var texto = textoPlano(estado);
        if (texto === 'Valida') {
            return 'Válida';
        }
        if (texto === 'Omitida') {
            return 'Omitida';
        }
        if (texto === 'Error') {
            return 'Error';
        }
        if (texto === 'Creada') {
            return 'Creada';
        }
        return texto || 'Sin estado';
    }

    function obtenerMensajeError(xhr, porDefecto) {
        var mensajePorDefecto = porDefecto || 'Error al conectar con el servidor.';
        if (xhr && xhr.responseJSON && xhr.responseJSON.message) {
            return String(xhr.responseJSON.message);
        }
        return mensajePorDefecto;
    }

    return {
        EXTENSIONES_PERMITIDAS: EXTENSIONES_PERMITIDAS,
        MAX_BYTES_POR_DEFECTO: MAX_BYTES_POR_DEFECTO,
        MIME_GENERICO: MIME_GENERICO,
        TIPOS_MIME: TIPOS_MIME,
        normalizarExtension: normalizarExtension,
        normalizarTipoMime: normalizarTipoMime,
        validarArchivo: validarArchivo,
        construirFormData: construirFormData,
        formatearNumeroCorto: formatearNumeroCorto,
        interpretarPreview: interpretarPreview,
        interpretarConfirmacion: interpretarConfirmacion,
        resumirPreview: resumirPreview,
        resumirConfirmacion: resumirConfirmacion,
        claseBadgeEstado: claseBadgeEstado,
        etiquetaEstado: etiquetaEstado,
        obtenerMensajeError: obtenerMensajeError
    };
});
