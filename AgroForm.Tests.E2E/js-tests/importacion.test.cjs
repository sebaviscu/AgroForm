'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacion-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacion.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Importacion', 'Index.cshtml');

const FUNCIONES_CORE = [
  'claseBadgeEstado',
  'construirFormData',
  'etiquetaEstado',
  'formatearNumeroCorto',
  'interpretarConfirmacion',
  'interpretarPreview',
  'mensajeAdvertenciaPlan',
  'normalizarExtension',
  'normalizarTipoMime',
  'normalizarUsoProyectado',
  'obtenerMensajeError',
  'resumirConfirmacion',
  'resumirPreview',
  'resumirUsoProyectado',
  'validarArchivo'
];

function usoProyectadoVacio() {
  return {
    camposActuales: 0,
    camposNuevos: 0,
    camposProyectados: 0,
    maxCampos: null,
    lotesActuales: 0,
    lotesNuevos: 0,
    lotesProyectados: 0,
    maxLotes: null,
    hectareasActuales: 0,
    hectareasNuevas: 0,
    hectareasProyectadas: 0,
    maxHectareas: null,
    esPlanGratuito: false,
    planNombre: ''
  };
}

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function FakeFormData() {
  this.entries = [];
  FakeFormData.instancias.push(this);
}
FakeFormData.instancias = [];
FakeFormData.prototype.append = function (clave, valor) {
  this.entries.push([clave, valor]);
};

function filaBase(overrides = {}) {
  return {
    numeroFila: 2,
    campoNombre: 'Campo Norte',
    loteNombre: 'Lote 1',
    superficieHectareas: 12.5,
    latitud: -34.6,
    longitud: -58.4,
    ubicacion: 'Ruta 8',
    tienePoligono: true,
    estado: 'Valida',
    mensaje: 'Se creará el campo y el lote.',
    ...overrides
  };
}

describe('UMD', () => {
  it('require devuelve las funciones públicas y constantes', () => {
    for (const nombre of FUNCIONES_CORE) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
    assert.ok(Array.isArray(core.EXTENSIONES_PERMITIDAS));
    assert.equal(core.MAX_BYTES_POR_DEFECTO, 2 * 1024 * 1024);
    assert.equal(core.MIME_GENERICO, 'application/octet-stream');
    assert.equal(typeof core.TIPOS_MIME, 'object');
    assert.equal(typeof core.MENSAJE_EXCEDE_LIMITES, 'string');
    assert.ok(core.MENSAJE_EXCEDE_LIMITES.length > 0);
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.ImportacionCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });
    assert.equal(typeof ventana.ImportacionCore, 'object');
    assert.equal(typeof ventana.ImportacionCore.validarArchivo, 'function');
  });

  it('exporta por module.exports aunque no haya root donde adjuntar la API', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ window: null, module: modulo });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });
    assert.equal(typeof modulo.exports.validarArchivo, 'function');
  });

  it('exporta por module.exports cuando no existen ni window ni globalThis', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ module: modulo });
    vm.runInContext('const globalThis = undefined;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });
    assert.equal(typeof modulo.exports.interpretarPreview, 'function');
  });
});

describe('normalizarExtension y normalizarTipoMime', () => {
  it('normaliza extensiones', () => {
    assert.equal(core.normalizarExtension('archivo.CSV'), '.csv');
    assert.equal(core.normalizarExtension('  mi.archivo.GeoJSON  '), '.geojson');
    assert.equal(core.normalizarExtension('a.b.tar.gz'), '.gz');
    assert.equal(core.normalizarExtension('sin_extension'), '');
    assert.equal(core.normalizarExtension(''), '');
    assert.equal(core.normalizarExtension(null), '');
    assert.equal(core.normalizarExtension(undefined), '');
    assert.equal(core.normalizarExtension(123), '');
  });

  it('normaliza tipos MIME y quita parámetros', () => {
    assert.equal(core.normalizarTipoMime('text/csv; charset=utf-8'), 'text/csv');
    assert.equal(core.normalizarTipoMime('  Application/JSON ; q=1 '), 'application/json');
    assert.equal(core.normalizarTipoMime(''), '');
    assert.equal(core.normalizarTipoMime(null), '');
    assert.equal(core.normalizarTipoMime(undefined), '');
  });
});

describe('validarArchivo', () => {
  it('rechaza entradas que no son un archivo', () => {
    for (const entrada of [null, undefined, 'archivo', 5, true]) {
      assert.deepEqual(core.validarArchivo(entrada), {
        valido: false,
        errores: ['Seleccioná un archivo para importar.']
      });
    }
  });

  it('acepta archivos válidos con nombre/tamano o name/size y MIME correcto', () => {
    assert.deepEqual(core.validarArchivo({ nombre: 'campos.csv', tamano: 100, tipo: 'text/csv' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'lotes.kml', size: 100, type: 'application/vnd.google-earth.kml+xml' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.xlsx', size: 100, type: 'application/zip' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.xlsx', size: 100, type: 'application/vnd.ms-excel' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.xlsx', size: 100, type: 'application/x-zip-compressed' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.tsv', size: 100, type: 'text/tab-separated-values' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.geojson', size: 100, type: 'application/geo+json' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.json', size: 100, type: 'application/json' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.csv', size: 100 }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.csv', size: 100, type: '' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.csv', size: 100, type: 'application/octet-stream' }), {
      valido: true,
      errores: []
    });
    assert.deepEqual(core.validarArchivo({ name: 'datos.csv', size: 100, type: 'text/csv; charset=utf-8' }), {
      valido: true,
      errores: []
    });
  });

  it('rechaza nombre vacío, extensión no soportada y MIME inválido', () => {
    assert.deepEqual(core.validarArchivo({ nombre: '   ', tamano: 10 }), {
      valido: false,
      errores: ['Seleccioná un archivo para importar.']
    });

    assert.deepEqual(core.validarArchivo({ tamano: 10 }), {
      valido: false,
      errores: ['Seleccioná un archivo para importar.']
    });

    assert.deepEqual(core.validarArchivo({ nombre: 'archivo.pdf', tamano: 10, tipo: 'image/png' }), {
      valido: false,
      errores: ['Formato no soportado. Usá CSV, TSV, XLSX, KML o GeoJSON.']
    });

    assert.deepEqual(core.validarArchivo({ nombre: 'archivo.csv', tamano: 10, tipo: 'image/png' }), {
      valido: false,
      errores: ['El tipo de archivo no es válido para la extensión.']
    });

    assert.deepEqual(core.validarArchivo({ nombre: 'archivo.exe', tamano: 10, tipo: 'image/png' }), {
      valido: false,
      errores: ['Formato no soportado. Usá CSV, TSV, XLSX, KML o GeoJSON.']
    });
  });

  it('valida tamaño vacío, no finito y límites configurables', () => {
    for (const tamano of [0, -1, 'abc', undefined, NaN, Infinity]) {
      assert.deepEqual(core.validarArchivo({ nombre: 'archivo.csv', tamano }), {
        valido: false,
        errores: ['El archivo está vacío.']
      }, `tamano: ${String(tamano)}`);
    }

    assert.equal(core.validarArchivo({ nombre: 'archivo.csv', tamano: 100 }, { maxBytes: 100 }).valido, true);
    assert.deepEqual(core.validarArchivo({ nombre: 'archivo.csv', tamano: 101 }, { maxBytes: 100 }), {
      valido: false,
      errores: ['El archivo supera el tamaño máximo permitido.']
    });

    // Opciones ausentes o inválidas usan el límite por defecto (2 MB).
    assert.equal(core.validarArchivo({ nombre: 'archivo.csv', tamano: 2 * 1024 * 1024 }).valido, true);
    assert.deepEqual(core.validarArchivo({ nombre: 'archivo.csv', tamano: 2 * 1024 * 1024 + 1 }), {
      valido: false,
      errores: ['El archivo supera el tamaño máximo permitido.']
    });

    for (const opciones of [null, 'x', { maxBytes: 'abc' }, { maxBytes: 0 }, { maxBytes: -1 }, { maxBytes: NaN }]) {
      assert.equal(
        core.validarArchivo({ nombre: 'archivo.csv', tamano: 2 * 1024 * 1024 + 1 }, opciones).valido,
        false,
        `opciones: ${JSON.stringify(opciones)}`
      );
      assert.equal(
        core.validarArchivo({ nombre: 'archivo.csv', tamano: 100 }, opciones).valido,
        true
      );
    }

    assert.deepEqual(core.validarArchivo({ nombre: '', tamano: 0, tipo: 'x/y' }), {
      valido: false,
      errores: ['Seleccioná un archivo para importar.', 'El archivo está vacío.']
    });
  });
});

describe('construirFormData', () => {
  it('arma FormData con archivo y campoPorDefecto recortado', () => {
    FakeFormData.instancias.length = 0;
    const archivo = { name: 'campos.csv', size: 10 };
    const resultado = core.construirFormData(archivo, '  Campo Norte  ', FakeFormData);

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.ok(resultado.formData instanceof FakeFormData);
    assert.deepEqual(resultado.formData.entries, [
      ['archivo', archivo],
      ['campoPorDefecto', 'Campo Norte']
    ]);
    assert.equal(FakeFormData.instancias.length, 1);
  });

  it('omite campoPorDefecto si viene vacío y no incluye IDs de tenant', () => {
    for (const campo of [undefined, null, '', '   ']) {
      const archivo = { name: 'campos.csv', size: 10 };
      const resultado = core.construirFormData(archivo, campo, FakeFormData);
      assert.equal(resultado.valido, true);
      assert.deepEqual(resultado.formData.entries, [['archivo', archivo]]);
    }

    const textoPayload = fuenteJs + fuenteCore;
    assert.doesNotMatch(textoPayload, /IdLicencia|IdCampania|idLicencia|idCampania/);
  });

  it('valida archivo, largo del campo y disponibilidad de FormData', () => {
    FakeFormData.instancias.length = 0;

    assert.deepEqual(core.construirFormData(null, 'Campo', FakeFormData), {
      valido: false,
      formData: null,
      errores: ['Seleccioná un archivo para importar.']
    });

    const largo = core.construirFormData({ name: 'x.csv' }, 'x'.repeat(151), FakeFormData);
    assert.equal(largo.valido, false);
    assert.equal(largo.formData, null);
    assert.deepEqual(largo.errores, ['El campo destino no puede superar los 150 caracteres.']);

    const justo = core.construirFormData({ name: 'x.csv' }, 'x'.repeat(150), FakeFormData);
    assert.equal(justo.valido, true);

    for (const impl of [undefined, null, 'FormData', 1]) {
      assert.deepEqual(core.construirFormData({ name: 'x.csv' }, '', impl), {
        valido: false,
        formData: null,
        errores: ['No se pudo preparar el archivo para enviar.']
      });
    }

    FakeFormData.instancias.length = 0;
    assert.deepEqual(core.construirFormData(null, 'x'.repeat(151), null), {
      valido: false,
      formData: null,
      errores: [
        'Seleccioná un archivo para importar.',
        'El campo destino no puede superar los 150 caracteres.',
        'No se pudo preparar el archivo para enviar.'
      ]
    });
    assert.equal(FakeFormData.instancias.length, 0);
  });
});

describe('formatearNumeroCorto', () => {
  it('formatea números con coma decimal y maneja vacíos o inválidos', () => {
    assert.equal(core.formatearNumeroCorto(null), '-');
    assert.equal(core.formatearNumeroCorto(undefined), '-');
    assert.equal(core.formatearNumeroCorto(''), '-');
    assert.equal(core.formatearNumeroCorto(12.5), '12,5');
    assert.equal(core.formatearNumeroCorto('12.50'), '12,5');
    assert.equal(core.formatearNumeroCorto(0), '0');
    assert.equal(core.formatearNumeroCorto(-3.25), '-3,25');
    assert.equal(core.formatearNumeroCorto('abc'), 'abc');
    assert.equal(core.formatearNumeroCorto(Infinity), 'Infinity');
  });
});

describe('interpretarPreview', () => {
  const vacio = {
    ok: false,
    mensaje: 'No se pudo analizar el archivo.',
    formato: '',
    totalFilas: 0,
    filasValidas: 0,
    filasOmitidas: 0,
    filasConError: 0,
    filas: [],
    excedeLimites: false,
    advertenciaPlan: '',
    planCodigo: '',
    usoProyectado: usoProyectadoVacio()
  };

  it('rechaza respuestas inválidas o success false con mensaje', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarPreview(entrada), vacio);
    }
    assert.deepEqual(core.interpretarPreview({ success: false, message: 'Error de formato' }), {
      ...vacio,
      mensaje: 'Error de formato'
    });
  });

  it('normaliza una vista previa exitosa y sus filas', () => {
    const respuesta = {
      success: true,
      message: 'OK',
      object: {
        formato: 'CSV',
        totalFilas: '3',
        filasValidas: 2,
        filasOmitidas: 1,
        filasConError: 0,
        filas: [
          filaBase(),
          filaBase({ numeroFila: 'x', campoNombre: undefined, loteNombre: null, superficieHectareas: 0, latitud: null, longitud: 0, ubicacion: null, tienePoligono: false, estado: 'Omitida', mensaje: null }),
          null
        ]
      }
    };

    const resultado = core.interpretarPreview(respuesta);

    assert.deepEqual(resultado, {
      ok: true,
      mensaje: 'OK',
      formato: 'CSV',
      totalFilas: 3,
      filasValidas: 2,
      filasOmitidas: 1,
      filasConError: 0,
      excedeLimites: false,
      advertenciaPlan: '',
      planCodigo: '',
      usoProyectado: usoProyectadoVacio(),
      filas: [
        {
          numeroFila: 2,
          campoNombre: 'Campo Norte',
          loteNombre: 'Lote 1',
          superficieHectareas: 12.5,
          latitud: -34.6,
          longitud: -58.4,
          ubicacion: 'Ruta 8',
          tienePoligono: true,
          estado: 'Valida',
          mensaje: 'Se creará el campo y el lote.'
        },
        {
          numeroFila: 0,
          campoNombre: '',
          loteNombre: '',
          superficieHectareas: 0,
          latitud: null,
          longitud: 0,
          ubicacion: '',
          tienePoligono: false,
          estado: 'Omitida',
          mensaje: ''
        },
        {
          numeroFila: 0,
          campoNombre: '',
          loteNombre: '',
          superficieHectareas: null,
          latitud: null,
          longitud: null,
          ubicacion: '',
          tienePoligono: false,
          estado: '',
          mensaje: ''
        }
      ]
    });
  });

  it('usa defaults cuando faltan campos o el object es inválido', () => {
    const sinObject = core.interpretarPreview({ success: true });
    assert.equal(sinObject.ok, true);
    assert.equal(sinObject.mensaje, 'Archivo analizado correctamente.');
    assert.equal(sinObject.formato, '');
    assert.deepEqual(sinObject.filas, []);
    assert.equal(sinObject.excedeLimites, false);
    assert.equal(sinObject.advertenciaPlan, '');
    assert.equal(sinObject.planCodigo, '');
    assert.deepEqual(sinObject.usoProyectado, usoProyectadoVacio());

    const objectInvalido = core.interpretarPreview({
      success: true,
      message: '',
      object: {
        totalFilas: '',
        filasValidas: null,
        filasOmitidas: 'abc',
        filasConError: undefined,
        filas: 'no-array'
      }
    });
    assert.equal(objectInvalido.mensaje, 'Archivo analizado correctamente.');
    assert.equal(objectInvalido.totalFilas, 0);
    assert.equal(objectInvalido.filasValidas, 0);
    assert.equal(objectInvalido.filasOmitidas, 0);
    assert.equal(objectInvalido.filasConError, 0);
    assert.deepEqual(objectInvalido.filas, []);
    assert.equal(objectInvalido.excedeLimites, false);
    assert.equal(objectInvalido.advertenciaPlan, '');
    assert.equal(objectInvalido.planCodigo, '');
    assert.deepEqual(objectInvalido.usoProyectado, usoProyectadoVacio());

    const objectNull = core.interpretarPreview({ success: true, object: null });
    assert.equal(objectNull.ok, true);
    assert.deepEqual(objectNull.filas, []);
    assert.deepEqual(objectNull.usoProyectado, usoProyectadoVacio());
  });
});

describe('interpretarConfirmacion', () => {
  const vacio = {
    ok: false,
    mensaje: 'No se pudo importar el archivo.',
    formato: '',
    totalFilas: 0,
    camposCreados: 0,
    lotesCreados: 0,
    omitidos: 0,
    errores: 0,
    filas: []
  };

  it('rechaza respuestas inválidas o success false con mensaje', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarConfirmacion(entrada), vacio);
    }
    assert.deepEqual(core.interpretarConfirmacion({ success: false, message: 'No se pudo importar' }), {
      ...vacio,
      mensaje: 'No se pudo importar'
    });
  });

  it('normaliza un resumen exitoso con filas', () => {
    const resultado = core.interpretarConfirmacion({
      success: true,
      message: 'Listo',
      object: {
        formato: 'KML',
        totalFilas: 2,
        camposCreados: 1,
        lotesCreados: '2',
        omitidos: 0,
        errores: 0,
        filas: [filaBase({ estado: 'Creada', mensaje: 'Lote creado con geometría.' })]
      }
    });

    assert.deepEqual(resultado, {
      ok: true,
      mensaje: 'Listo',
      formato: 'KML',
      totalFilas: 2,
      camposCreados: 1,
      lotesCreados: 2,
      omitidos: 0,
      errores: 0,
      filas: [
        {
          numeroFila: 2,
          campoNombre: 'Campo Norte',
          loteNombre: 'Lote 1',
          superficieHectareas: 12.5,
          latitud: -34.6,
          longitud: -58.4,
          ubicacion: 'Ruta 8',
          tienePoligono: true,
          estado: 'Creada',
          mensaje: 'Lote creado con geometría.'
        }
      ]
    });
  });

  it('usa defaults cuando faltan campos', () => {
    const resultado = core.interpretarConfirmacion({ success: true });
    assert.deepEqual(resultado, {
      ok: true,
      mensaje: 'Importación finalizada correctamente.',
      formato: '',
      totalFilas: 0,
      camposCreados: 0,
      lotesCreados: 0,
      omitidos: 0,
      errores: 0,
      filas: []
    });

    const invalido = core.interpretarConfirmacion({
      success: true,
      object: { totalFilas: 'x', camposCreados: null, lotesCreados: '', omitidos: NaN, errores: undefined, filas: 5 }
    });
    assert.equal(invalido.camposCreados, 0);
    assert.equal(invalido.lotesCreados, 0);
    assert.equal(invalido.omitidos, 0);
    assert.equal(invalido.errores, 0);
    assert.deepEqual(invalido.filas, []);
  });
});

describe('resúmenes, badges y errores', () => {
  it('resumirPreview arma el texto con defaults', () => {
    assert.equal(
      core.resumirPreview({ formato: 'CSV', totalFilas: 10, filasValidas: 8, filasOmitidas: 1, filasConError: 1 }),
      'Formato CSV: 10 filas, 8 válidas, 1 omitidas, 1 con error.'
    );
    assert.equal(core.resumirPreview(null), 'Formato desconocido: 0 filas, 0 válidas, 0 omitidas, 0 con error.');
    assert.equal(core.resumirPreview({ formato: '', totalFilas: 'x' }), 'Formato desconocido: 0 filas, 0 válidas, 0 omitidas, 0 con error.');
  });

  it('resumirConfirmacion arma el texto con defaults', () => {
    assert.equal(
      core.resumirConfirmacion({ camposCreados: 2, lotesCreados: 3, omitidos: 1, errores: 0 }),
      'Se crearon 2 campos y 3 lotes; 1 omitidas y 0 con error.'
    );
    assert.equal(core.resumirConfirmacion(undefined), 'Se crearon 0 campos y 0 lotes; 0 omitidas y 0 con error.');
    assert.equal(
      core.resumirConfirmacion({ camposCreados: 'x', lotesCreados: 2, omitidos: null, errores: '1' }),
      'Se crearon 0 campos y 2 lotes; 0 omitidas y 1 con error.'
    );
  });

  it('claseBadgeEstado y etiquetaEstado cubren todos los estados', () => {
    assert.equal(core.claseBadgeEstado('Valida'), 'bg-success');
    assert.equal(core.claseBadgeEstado('Creada'), 'bg-success');
    assert.equal(core.claseBadgeEstado('Omitida'), 'bg-secondary');
    assert.equal(core.claseBadgeEstado('Error'), 'bg-danger');
    assert.equal(core.claseBadgeEstado('Otro'), 'bg-light text-dark');
    assert.equal(core.claseBadgeEstado(null), 'bg-light text-dark');

    assert.equal(core.etiquetaEstado('Valida'), 'Válida');
    assert.equal(core.etiquetaEstado('Omitida'), 'Omitida');
    assert.equal(core.etiquetaEstado('Error'), 'Error');
    assert.equal(core.etiquetaEstado('Creada'), 'Creada');
    assert.equal(core.etiquetaEstado('Otro'), 'Otro');
    assert.equal(core.etiquetaEstado(''), 'Sin estado');
    assert.equal(core.etiquetaEstado(undefined), 'Sin estado');
  });

  it('obtenerMensajeError extrae message o usa el default', () => {
    assert.equal(core.obtenerMensajeError(null), 'Error al conectar con el servidor.');
    assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: {} }, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: '' } }, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error del servidor' } }), 'Error del servidor');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 500 } }), '500');
  });
});

describe('importacion.js: cambio de campo destino invalida la vista previa', () => {
  function crearEntornoVista() {
    const state = {
      ready: [],
      handlers: [],
      ajax: [],
      errors: [],
      infos: [],
      success: [],
      texts: {},
      props: {},
      classes: {},
      valores: { '#campoPorDefecto': 'Campo A' },
      input: { files: [{ name: 'campos.csv', size: 100, type: 'text/csv' }] },
      onAjax: () => ({
        ok: {
          success: true,
          message: 'ok',
          object: {
            formato: 'CSV',
            totalFilas: 1,
            filasValidas: 1,
            filasOmitidas: 0,
            filasConError: 0,
            filas: [{
              numeroFila: 2,
              campoNombre: 'Campo A',
              loteNombre: 'Lote 1',
              superficieHectareas: 10,
              latitud: -34,
              longitud: -58,
              ubicacion: 'Ruta',
              tienePoligono: false,
              estado: 'Valida',
              mensaje: 'Se creará el campo y el lote.'
            }]
          }
        }
      })
    };

    function clasesDe(selector) {
      if (!state.classes[selector]) state.classes[selector] = new Set();
      return state.classes[selector];
    }

    function propsDe(selector) {
      if (!state.props[selector]) state.props[selector] = {};
      return state.props[selector];
    }

    function crearWrapper(selector) {
      const wrapper = {
        on(eventos, handler) {
          state.handlers.push({ selector, eventos, handler });
          return wrapper;
        },
        prop(nombre, valor) {
          propsDe(selector)[nombre] = valor;
          return wrapper;
        },
        attr(nombre) {
          if (nombre === 'data-max-bytes') return '2097152';
          return null;
        },
        text(valor) {
          state.texts[selector] = valor;
          return wrapper;
        },
        addClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(selector).add(item);
          return wrapper;
        },
        removeClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(selector).delete(item);
          return wrapper;
        },
        empty() {
          return wrapper;
        },
        append() {
          return wrapper;
        },
        val(valor) {
          if (arguments.length === 0) return state.valores[selector] || '';
          state.valores[selector] = valor;
          return wrapper;
        }
      };
      return wrapper;
    }

    function fakeJQuery(selector) {
      if (selector === document) {
        return {
          ready(fn) {
            state.ready.push(fn);
            return this;
          }
        };
      }
      if (selector && selector._isWrapper) return selector;
      return crearWrapper(typeof selector === 'string' ? selector : '#node');
    }

    fakeJQuery.ajax = function (opciones) {
      state.ajax.push(opciones);
      const resultado = state.onAjax(opciones, state) || { ok: {} };
      if (resultado.error !== undefined) {
        if (typeof opciones.error === 'function') opciones.error(resultado.error);
      } else if (typeof opciones.success === 'function') {
        opciones.success(resultado.ok);
      }
      if (typeof opciones.complete === 'function') opciones.complete({}, 'success');
    };

    const document = {
      getElementById(id) {
        return id === 'archivoImportacion' ? state.input : null;
      }
    };

    const ventana = {
      ImportacionCore: core,
      FormData: FakeFormData,
      mostrarError(mensaje) {
        state.errors.push(mensaje);
      },
      mostrarExito(mensaje) {
        state.success.push(mensaje);
      },
      mostrarInfo(mensaje) {
        state.infos.push(mensaje);
      },
      mostrarLoading() {},
      cerrarAlertas() {}
    };

    const contexto = vm.createContext({
      window: ventana,
      document,
      jQuery: fakeJQuery,
      $: fakeJQuery,
      console
    });
    vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

    return {
      state,
      ventana,
      ejecutarReady() {
        state.ready.forEach((fn) => fn());
      },
      handlerDeCampoDestino() {
        const registro = state.handlers.find(
          (h) => h.selector === '#campoPorDefecto' && h.eventos.includes('input')
        );
        return registro ? registro.handler : null;
      }
    };
  }

  it('al cambiar #campoPorDefecto limpia la vista previa y exige volver a previsualizar', () => {
    const entorno = crearEntornoVista();
    entorno.ejecutarReady();

    const handlerCampo = entorno.handlerDeCampoDestino();
    assert.equal(typeof handlerCampo, 'function');
    assert.equal(entorno.state.handlers.filter((h) => h.selector === '#campoPorDefecto').length, 1);

    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.ajax.length, 1);
    assert.equal(entorno.state.ajax[0].url, '/Importacion/Previsualizar');
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, false);
    assert.equal(entorno.state.classes['#seccionPreview'].has('d-none'), false);
    assert.equal(entorno.state.errors.length, 0);

    handlerCampo();

    assert.equal(entorno.state.classes['#seccionPreview'].has('d-none'), true);
    assert.equal(entorno.state.classes['#seccionResultado'].has('d-none'), true);
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, true);

    entorno.ventana.Importacion.confirmarImportacion();

    assert.equal(entorno.state.ajax.length, 1);
    assert.equal(entorno.state.errors.length, 1);
    assert.match(entorno.state.errors[0], /Primero previsualizá/);
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, true);
  });
});

describe('guardas estáticas de la vista y el JS', () => {
  test('la vista usa el layout existente, antiforgery y scripts versionados', () => {
    assert.match(fuenteVista, /@model\s+AgroForm\.Web\.Models\.ImportacionVM/);
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Importar campos y lotes"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/importacion-core\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/importacion\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /enctype="multipart\/form-data"/);
    assert.match(fuenteVista, /href="\/Importacion\/DescargarPlantilla"/);
    assert.match(fuenteVista, /id="archivoImportacion"/);
    assert.match(fuenteVista, /accept="@Model\.AcceptArchivo"/);
    assert.match(fuenteVista, /id="campoPorDefecto"/);
    assert.match(fuenteVista, /id="btnPrevisualizar"/);
    assert.match(fuenteVista, /id="btnConfirmar"[^>]*disabled/);
    assert.match(fuenteVista, /id="seccionPreview"/);
    assert.match(fuenteVista, /id="seccionResultado"/);
    assert.match(fuenteVista, /multipolígonos/i);
    assert.match(fuenteVista, /centroide/i);
    assert.ok(fs.existsSync(RUTA_CORE));
    assert.ok(fs.existsSync(RUTA_JS));
  });

  test('la vista es compatible con CSP estricta y sin sinks XSS', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVista, /\.modal\(/);
    assert.doesNotMatch(fuenteVista, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteVista, /\binnerHTML\b/);
  });

  test('importacion.js usa $.ajax con FormData, helpers del sistema y renderiza con .text()', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /'RequestVerificationToken':/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);

    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /\/Importacion\/Previsualizar/);
    assert.match(fuenteJs, /\/Importacion\/Confirmar/);
    assert.match(fuenteJs, /processData:\s*false/);
    assert.match(fuenteJs, /contentType:\s*false/);
    assert.match(fuenteJs, /dataType:\s*'json'/);
    assert.match(fuenteJs, /window\.ImportacionCore/);
    assert.match(fuenteJs, /construirFormData\(/);
    assert.match(fuenteJs, /interpretarPreview\(/);
    assert.match(fuenteJs, /interpretarConfirmacion\(/);
    assert.match(fuenteJs, /mostrarConfirmacion\(/);
    assert.match(fuenteJs, /mostrarError\(/);
    assert.match(fuenteJs, /mostrarExito\(/);
    assert.match(fuenteJs, /mostrarLoading\(/);
    assert.match(fuenteJs, /cerrarAlertas\(/);
    assert.match(fuenteJs, /\.text\(/);
  });

  test('importacion-core.js es puro y no usa sinks peligrosos', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCore, /\.html\s*\(/);
    assert.doesNotMatch(fuenteCore, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCore, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.doesNotMatch(fuenteCore, /\bdocument\.|window\.document|jQuery\s*\(|\$\(/);
  });
});
