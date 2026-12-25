'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Offline', 'Index.cshtml');

const EXPORTS_ESPERADOS = [
  'ACCIONES',
  'CLAVE_ADJUNTO_PREFIJO',
  'CLAVE_BOOTSTRAP',
  'CLAVE_COLA',
  'CONTENT_TYPE_ADJUNTO',
  'MAX_ADJUNTO_BYTES',
  'MAX_ADJUNTO_LADO',
  'TIPOS_OPERACION',
  'actualizarItemCrearEnCola',
  'agregarGpsAObservacion',
  'agregarItemCola',
  'buscarAccionPendienteCola',
  'calcularDimensionesFoto',
  'claseBadgeEstadoItem',
  'claveAdjunto',
  'construirHeadersCsrf',
  'construirItemActualizar',
  'construirItemCola',
  'construirItemEliminar',
  'construirPayloadOperacion',
  'construirSolicitudAdjunto',
  'construirSolicitudSync',
  'contarEstadosCola',
  'crearAlmacenCola',
  'eliminarItemCola',
  'esFechaISOValida',
  'esMismaIdentidad',
  'etiquetaAccionItem',
  'etiquetaEstadoItem',
  'etiquetaTipoOperacion',
  'extraerIdRespuesta',
  'fechaLocalISO',
  'filtrarColaPorIdentidad',
  'formatearMonto',
  'generarClaveIdempotencia',
  'identidadDe',
  'interpretarRespuestaDatos',
  'listarErrores',
  'listarPendientes',
  'marcarItemError',
  'marcarItemPendiente',
  'normalizarAdjunto',
  'normalizarBootstrap',
  'normalizarCola',
  'normalizarDatosEspecificos',
  'normalizarFormulario',
  'normalizarItemCola',
  'normalizarOperacionReciente',
  'normalizarOperacionesRecientes',
  'procesarRespuestaDatos',
  'reemplazarItemCola',
  'requiereLimpiarPorCambioIdentidad',
  'sincronizarCola'
];

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function bootstrapBase(overrides = {}) {
  return {
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    campania: { id: 3, nombre: '2026/27', estado: 'EnCurso' },
    lotes: [
      { id: 10, nombre: 'Lote 1', campoNombre: 'Campo A', idCicloActivo: 44, idCultivoActivo: 7 },
      { id: 11, nombre: 'Lote 2', campoNombre: 'Campo A', idCicloActivo: null, idCultivoActivo: null }
    ],
    cultivos: [
      { id: 7, nombre: 'Soja' },
      { id: 8, nombre: 'Maíz' }
    ],
    operaciones: {
      siembra: {
        idTipoActividad: 2,
        metodosSiembra: [
          { id: 1, nombre: 'Directa' },
          { id: 2, nombre: 'Convencional' }
        ]
      },
      pulverizacion: {
        idTipoActividad: 3,
        productos: [
          { id: 20, nombre: 'Glifosato' },
          { id: 21, nombre: 'Atrazina' }
        ]
      },
      fertilizacion: {
        idTipoActividad: 4,
        nutrientes: [
          { id: 30, nombre: 'Nitrógeno' },
          { id: 31, nombre: 'Fósforo' }
        ],
        tiposFertilizante: [
          { id: 40, nombre: 'Urea' },
          { id: 41, nombre: 'Fosfato' }
        ],
        metodosAplicacion: [
          { id: 50, nombre: 'Voleo' },
          { id: 51, nombre: 'Incorporado' }
        ]
      },
      cosecha: { idTipoActividad: 7 },
      gasto: {
        tiposGasto: [
          { id: 0, nombre: 'Sueldo' },
          { id: 1, nombre: 'Combustible' },
          { id: 4, nombre: 'Otros' }
        ]
      }
    },
    unidades: {
      superficie: { id: 6, nombre: 'Hectárea', sigla: 'Ha' },
      densidad: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      volumen: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisPulverizacion: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisFertilizacion: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      cantidad: { id: 2, nombre: 'Kilogramo', sigla: 'Kg' },
      rendimiento: { id: 7, nombre: 'Tonelada por Hectárea', sigla: 'Tn/Ha' },
      superficieCosechada: { id: 6, nombre: 'Hectárea', sigla: 'Ha' }
    },
    fechaServidor: '2026-12-22',
    esDolarDefault: false,
    ...overrides
  };
}

function itemBase(overrides = {}) {
  return {
    claveIdempotencia: 'clave-1',
    tipo: 'siembra',
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    fecha: '2026-12-22',
    payload: {
      claveIdempotencia: 'clave-1',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 2,
      observacion: '',
      datosEspecificos: { costo: 0, esDolar: false, idCultivo: 7 }
    },
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    estado: 'pendiente',
    error: '',
    ...overrides
  };
}

describe('UMD', () => {
  it('require devuelve las funciones públicas y constantes', () => {
    assert.deepEqual(Object.keys(core).sort(), EXPORTS_ESPERADOS);
    assert.equal(core.CLAVE_BOOTSTRAP, 'agroform-offline.bootstrap.v1');
    assert.equal(core.CLAVE_COLA, 'agroform-offline.cola.v1');
    assert.equal(core.CLAVE_ADJUNTO_PREFIJO, 'agroform-offline.adjunto.');
    assert.equal(core.MAX_ADJUNTO_BYTES, 307200);
    assert.equal(core.MAX_ADJUNTO_LADO, 1280);
    assert.equal(core.CONTENT_TYPE_ADJUNTO, 'image/jpeg');
    assert.deepEqual(core.ACCIONES, ['crear', 'actualizar', 'eliminar']);
    assert.deepEqual(core.TIPOS_OPERACION, ['siembra', 'pulverizacion', 'fertilizacion', 'cosecha', 'gasto']);
    const CONSTANTES = [
      'ACCIONES',
      'CLAVE_ADJUNTO_PREFIJO',
      'CLAVE_BOOTSTRAP',
      'CLAVE_COLA',
      'CONTENT_TYPE_ADJUNTO',
      'MAX_ADJUNTO_BYTES',
      'MAX_ADJUNTO_LADO',
      'TIPOS_OPERACION'
    ];
    for (const nombre of EXPORTS_ESPERADOS) {
      if (CONSTANTES.includes(nombre)) continue;
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.OfflineCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.equal(typeof ventana.OfflineCore, 'object');
    assert.deepEqual(Object.keys(ventana.OfflineCore).sort(), EXPORTS_ESPERADOS);
  });

  it('exporta por module.exports aunque no haya root donde adjuntar la API', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ window: null, module: modulo });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), EXPORTS_ESPERADOS);
  });

  it('exporta por module.exports cuando no existen ni window ni globalThis', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ module: modulo });
    vm.runInContext('const globalThis = undefined;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), EXPORTS_ESPERADOS);
  });
});

describe('generarClaveIdempotencia', () => {
  it('usa crypto.randomUUID si está disponible y recorta espacios', () => {
    assert.equal(
      core.generarClaveIdempotencia({ randomUUID: () => '  uuid-abc  ' }),
      'uuid-abc'
    );
  });

  it('usa getRandomValues cuando randomUUID no devuelve texto', () => {
    const bytesEsperados = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
    const getRandomValues = (destino) => {
      for (let i = 0; i < destino.length; i++) destino[i] = bytesEsperados[i];
      return destino;
    };

    assert.equal(
      core.generarClaveIdempotencia({ randomUUID: () => '   ', getRandomValues }),
      '00010203-0405-4607-8809-0a0b0c0d0e0f'
    );
    assert.equal(
      core.generarClaveIdempotencia({ randomUUID: () => 123, getRandomValues }),
      '00010203-0405-4607-8809-0a0b0c0d0e0f'
    );
    assert.equal(
      core.generarClaveIdempotencia({ getRandomValues }),
      '00010203-0405-4607-8809-0a0b0c0d0e0f'
    );
  });

  it('cae a Math.random cuando no hay crypto utilizable', () => {
    const original = Math.random;
    Math.random = () => 0.5;
    try {
      assert.equal(
        core.generarClaveIdempotencia(null),
        '88888888-8888-8888-8888-888888888888'
      );
      assert.match(core.generarClaveIdempotencia({ randomUUID: () => 123, getRandomValues: null }), /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/);
      assert.match(core.generarClaveIdempotencia(), /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/);
    } finally {
      Math.random = original;
    }
  });

  it('cae a Math.random en un entorno sin crypto global', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ module: modulo });
    vm.runInContext('const crypto = undefined; const globalThis = undefined; Math.random = () => 0.5;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });
    assert.equal(
      modulo.exports.generarClaveIdempotencia(),
      '88888888-8888-8888-8888-888888888888'
    );
  });
});

describe('fechas, montos, etiquetas y CSRF', () => {
  it('valida fechas ISO reales incluyendo años bisiestos', () => {
    for (const valida of ['2026-12-22', '2024-02-29', '2023-01-31', '2025-04-30']) {
      assert.equal(core.esFechaISOValida(valida), true, valida);
    }
    for (const invalida of [
      null,
      undefined,
      20261222,
      '',
      '22-12-2026',
      '2026-1-01',
      '2026-13-01',
      '2026-00-10',
      '2026-02-30',
      '2023-02-29',
      '2026-04-31',
      '0001-01-01'
    ]) {
      assert.equal(core.esFechaISOValida(invalida), false, String(invalida));
    }
  });

  it('formatea la fecha local en zona Argentina e ignora fechas inválidas', () => {
    assert.equal(core.fechaLocalISO(new Date(Date.UTC(2026, 11, 5, 12, 0, 0))), '2026-12-05');
    assert.equal(core.fechaLocalISO(new Date(Date.UTC(2026, 11, 23, 2, 30, 0))), '2026-12-22');
    assert.equal(core.fechaLocalISO(new Date(Date.UTC(2026, 0, 1, 2, 0, 0))), '2025-12-31');
    assert.match(core.fechaLocalISO(new Date('fecha-invalida')), /^\d{4}-\d{2}-\d{2}$/);
    assert.match(core.fechaLocalISO(), /^\d{4}-\d{2}-\d{2}$/);
  });

  it('formatea montos en es-AR y soporta ARS/USD', () => {
    assert.equal(core.formatearMonto(1234.5, false), '$ 1.234,50');
    assert.equal(core.formatearMonto(0, true), 'US$ 0,00');
    assert.equal(core.formatearMonto(-10.2), '$ -10,20');
    assert.equal(core.formatearMonto('abc', true), 'US$ 0,00');
    assert.equal(core.formatearMonto(999.999, false), '$ 1.000,00');
  });

  it('etiqueta tipos/estados y devuelve clases de badge', () => {
    assert.equal(core.etiquetaTipoOperacion('siembra'), 'Siembra');
    assert.equal(core.etiquetaTipoOperacion(' PULVERIZACION '), 'Pulverización');
    assert.equal(core.etiquetaTipoOperacion('fertilizacion'), 'Fertilización');
    assert.equal(core.etiquetaTipoOperacion('cosecha'), 'Cosecha');
    assert.equal(core.etiquetaTipoOperacion('gasto'), 'Gasto');
    assert.equal(core.etiquetaTipoOperacion('x'), 'Operación');
    assert.equal(core.etiquetaTipoOperacion(null), 'Operación');

    assert.equal(core.etiquetaEstadoItem('error'), 'Error');
    assert.equal(core.etiquetaEstadoItem('pendiente'), 'Pendiente');
    assert.equal(core.etiquetaEstadoItem('otro'), 'Pendiente');

    assert.equal(core.claseBadgeEstadoItem('error'), 'bg-danger');
    assert.equal(core.claseBadgeEstadoItem('pendiente'), 'bg-warning text-dark');
  });

  it('construye headers CSRF correctos y omite tokens inválidos', () => {
    assert.deepEqual(core.construirHeadersCsrf('  token-123  '), { 'X-CSRF-TOKEN': 'token-123' });
    for (const token of [undefined, null, '', '   ', 123, {}, false]) {
      assert.deepEqual(core.construirHeadersCsrf(token), {});
    }
    const headers = core.construirHeadersCsrf('abc');
    assert.equal(headers.RequestVerificationToken, undefined);
  });
});

describe('agregarGpsAObservacion', () => {
  it('agrega coordenadas legibles sin romper la observación', () => {
    assert.equal(
      core.agregarGpsAObservacion('', -32.12344, -61.56784),
      'GPS: -32.1234, -61.5678'
    );
    assert.equal(
      core.agregarGpsAObservacion('  Lote con viento  ', -32.12344, -61.56784),
      'Lote con viento\nGPS: -32.1234, -61.5678'
    );
    assert.equal(
      core.agregarGpsAObservacion('10.5', '20.25', 1),
      '10.5\nGPS: 20.2500, 1.0000'
    );
    assert.equal(
      core.agregarGpsAObservacion(null, '10.5', '20.25'),
      'GPS: 10.5000, 20.2500'
    );
  });

  it('no duplica GPS si la observación ya lo contiene', () => {
    assert.equal(
      core.agregarGpsAObservacion('  GPS: -32.0000, -61.0000  ', -32.12344, -61.56784),
      'GPS: -32.0000, -61.0000'
    );
  });

  it('devuelve la observación limpia si las coordenadas son inválidas', () => {
    const invalidas = [
      [null, -60],
      [undefined, -60],
      ['', -60],
      ['abc', -60],
      [NaN, -60],
      [Infinity, -60],
      [91, -60],
      [-91, -60],
      [-32, null],
      [-32, ''],
      [-32, 'abc'],
      [-32, 181],
      [-32, -181]
    ];
    for (const [lat, lng] of invalidas) {
      assert.equal(
        core.agregarGpsAObservacion('  texto previo  ', lat, lng),
        'texto previo',
        `lat=${String(lat)} lng=${String(lng)}`
      );
    }
  });
});

describe('bootstrap, respuesta de datos e identidad', () => {
  it('normaliza un bootstrap completo e idempotente con unidades', () => {
    const normalizado = core.normalizarBootstrap(bootstrapBase({ esDolarDefault: true }));
    assert.equal(normalizado.idLicencia, 5);
    assert.equal(normalizado.idUsuario, 9);
    assert.equal(normalizado.idCampania, 3);
    assert.deepEqual(normalizado.campania, { id: 3, nombre: '2026/27', estado: 'EnCurso' });
    assert.equal(normalizado.fechaServidor, '2026-12-22');
    assert.equal(normalizado.esDolarDefault, true);
    assert.deepEqual(normalizado.lotes[0], {
      id: 10,
      nombre: 'Lote 1',
      campoNombre: 'Campo A',
      idCicloActivo: 44,
      idCultivoActivo: 7
    });
    assert.deepEqual(normalizado.operaciones.gasto.tiposGasto[0], { id: 0, nombre: 'Sueldo' });
    assert.deepEqual(normalizado.unidades.superficie, { id: 6, nombre: 'Hectárea', sigla: 'Ha' });
    assert.deepEqual(normalizado.unidades.dosisPulverizacion, { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' });
    assert.deepEqual(normalizado.unidades.dosisFertilizacion, { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' });
    assert.equal('dosis' in normalizado.unidades, false);
    assert.equal('csrfToken' in normalizado, false);
    assert.deepEqual(core.normalizarBootstrap(normalizado), normalizado);
  });

  it('normaliza un bootstrap mínimo con listas, operaciones y unidades ausentes', () => {
    const minimo = core.normalizarBootstrap({ idLicencia: 5, idUsuario: 9, campania: { id: '8' } });
    assert.deepEqual(minimo, {
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 8,
      campania: { id: 8, nombre: '', estado: '' },
      lotes: [],
      cultivos: [],
      operaciones: {
        siembra: { idTipoActividad: null, metodosSiembra: [] },
        pulverizacion: { idTipoActividad: null, productos: [] },
        fertilizacion: {
          idTipoActividad: null,
          nutrientes: [],
          tiposFertilizante: [],
          metodosAplicacion: []
        },
        cosecha: { idTipoActividad: null },
        gasto: { tiposGasto: [] }
      },
      operacionesRecientes: [],
      unidades: {
        superficie: null,
        densidad: null,
        volumen: null,
        dosisPulverizacion: null,
        dosisFertilizacion: null,
        cantidad: null,
        rendimiento: null,
        superficieCosechada: null
      },
      fechaServidor: '',
      esDolarDefault: false
    });
  });

  it('acepta idCampania top-level, unidades nuevas y formato legacy con dosis', () => {
    const conIdTop = core.normalizarBootstrap({ idLicencia: 5, idUsuario: 9, idCampania: 12 });
    assert.equal(conIdTop.idCampania, 12);
    assert.equal(conIdTop.campania.id, 12);

    const unidades = core.normalizarBootstrap({
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      unidades: {
        superficie: 6,
        densidad: ' 1 ',
        volumen: { id: '3', nombre: '  Litro  ', sigla: ' L ' },
        dosisPulverizacion: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
        dosis: 4,
        cantidad: { id: 0, nombre: 'inválida' },
        rendimiento: true,
        superficieCosechada: ['x']
      }
    }).unidades;
    assert.deepEqual(unidades, {
      superficie: { id: 6, nombre: '', sigla: '' },
      densidad: { id: 1, nombre: '', sigla: '' },
      volumen: { id: 3, nombre: 'Litro', sigla: 'L' },
      dosisPulverizacion: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisFertilizacion: { id: 4, nombre: '', sigla: '' },
      cantidad: null,
      rendimiento: null,
      superficieCosechada: null
    });

    const legacy = core.normalizarBootstrap({
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      unidades: {
        superficie: 31,
        densidad: 32,
        volumen: 33,
        dosis: 34,
        cantidad: 35,
        rendimiento: 36,
        superficieCosechada: 37
      }
    }).unidades;
    assert.deepEqual(legacy.dosisPulverizacion, { id: 34, nombre: '', sigla: '' });
    assert.deepEqual(legacy.dosisFertilizacion, { id: 34, nombre: '', sigla: '' });
    assert.deepEqual(legacy.superficie, { id: 31, nombre: '', sigla: '' });

    const unidadesInvalidas = core.normalizarBootstrap({
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      unidades: { superficie: 'abc', densidad: null, volumen: { id: 'x' } }
    }).unidades;
    assert.deepEqual(unidadesInvalidas, {
      superficie: null,
      densidad: null,
      volumen: null,
      dosisPulverizacion: null,
      dosisFertilizacion: null,
      cantidad: null,
      rendimiento: null,
      superficieCosechada: null
    });
  });

  it('normaliza bootstraps parciales y descarta entradas corruptas', () => {
    const parcial = core.normalizarBootstrap({
      idLicencia: '5',
      idUsuario: 9,
      idCampania: 3,
      campania: 'no-es-objeto',
      lotes: [
        null,
        'x',
        { id: 0, nombre: 'inválido' },
        { id: 'abc' },
        { id: '12', nombre: '  Lote X  ', campoNombre: null, idCicloActivo: '0', idCultivoActivo: ' 3 ' }
      ],
      cultivos: [null, 'x', { id: 0, nombre: 'Cero' }, { id: '7', nombre: null }],
      operaciones: {
        siembra: {
          idTipoActividad: '2',
          metodosSiembra: [null, { id: 1, nombre: 123 }, { id: 'malo', nombre: 'x' }]
        },
        pulverizacion: 'x',
        fertilizacion: {
          idTipoActividad: 0,
          nutrientes: 'x',
          tiposFertilizante: [],
          metodosAplicacion: [null]
        },
        cosecha: { idTipoActividad: 7 },
        gasto: { tiposGasto: [null, { id: 0, nombre: 'Cero' }] }
      },
      unidades: {
        superficie: { id: 31, nombre: 'Hectárea', sigla: 'ha' },
        dosis: { id: 34, nombre: 'Dosis', sigla: 'd' }
      },
      fechaServidor: 'fecha-mala',
      esDolarDefault: 'true'
    });

    assert.equal(parcial.idLicencia, 5);
    assert.equal(parcial.idUsuario, 9);
    assert.equal(parcial.idCampania, 3);
    assert.deepEqual(parcial.campania, { id: 3, nombre: '', estado: '' });
    assert.equal(parcial.fechaServidor, '');
    assert.equal(parcial.esDolarDefault, false);
    assert.deepEqual(parcial.lotes, [
      { id: 12, nombre: 'Lote X', campoNombre: '', idCicloActivo: null, idCultivoActivo: 3 }
    ]);
    assert.deepEqual(parcial.cultivos, [
      { id: 0, nombre: 'Cero' },
      { id: 7, nombre: '' }
    ]);
    assert.equal(parcial.operaciones.siembra.idTipoActividad, 2);
    assert.deepEqual(parcial.operaciones.siembra.metodosSiembra, [{ id: 1, nombre: '123' }]);
    assert.deepEqual(parcial.operaciones.pulverizacion, { idTipoActividad: null, productos: [] });
    assert.deepEqual(parcial.operaciones.fertilizacion, {
      idTipoActividad: null,
      nutrientes: [],
      tiposFertilizante: [],
      metodosAplicacion: []
    });
    assert.equal(parcial.operaciones.cosecha.idTipoActividad, 7);
    assert.deepEqual(parcial.operaciones.gasto.tiposGasto, [{ id: 0, nombre: 'Cero' }]);
    assert.deepEqual(parcial.unidades, {
      superficie: { id: 31, nombre: 'Hectárea', sigla: 'ha' },
      densidad: null,
      volumen: null,
      dosisPulverizacion: { id: 34, nombre: 'Dosis', sigla: 'd' },
      dosisFertilizacion: { id: 34, nombre: 'Dosis', sigla: 'd' },
      cantidad: null,
      rendimiento: null,
      superficieCosechada: null
    });
  });

  it('rechaza bootstraps inválidos, sin identidad o con campaña inconsistente', () => {
    for (const entrada of [null, undefined, 'x', 5, []]) {
      assert.equal(core.normalizarBootstrap(entrada), null, String(entrada));
    }
    assert.equal(core.normalizarBootstrap({ idUsuario: 9, idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 5, idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 0, idUsuario: 9, idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 5, idUsuario: 'abc', idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 1.5, idUsuario: 9, idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 5, idUsuario: '9007199254740993', idCampania: 3 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 5, idUsuario: 9 }), null);
    assert.equal(core.normalizarBootstrap({ idLicencia: 5, idUsuario: 9, campania: { id: 3 }, idCampania: 4 }), null);
  });

  it('interpreta la GenericResponse de /Offline/Datos con csrfToken separado', () => {
    assert.deepEqual(core.interpretarRespuestaDatos(null), {
      ok: false,
      mensaje: 'No se pudieron cargar los datos offline.',
      bootstrap: null,
      csrfToken: ''
    });
    for (const entrada of [undefined, 'x', {}, { success: false }, { success: 'true' }]) {
      assert.equal(core.interpretarRespuestaDatos(entrada).ok, false);
    }
    assert.deepEqual(core.interpretarRespuestaDatos({ success: false, message: 'Sin permisos' }), {
      ok: false,
      mensaje: 'Sin permisos',
      bootstrap: null,
      csrfToken: ''
    });
    assert.deepEqual(core.interpretarRespuestaDatos({ success: true, object: null }), {
      ok: false,
      mensaje: 'El servidor devolvió datos offline incompletos.',
      bootstrap: null,
      csrfToken: ''
    });

    const completo = core.interpretarRespuestaDatos({
      success: true,
      message: 'Datos listos',
      object: { ...bootstrapBase(), csrfToken: '  token-csrf  ' }
    });
    assert.equal(completo.ok, true);
    assert.equal(completo.mensaje, 'Datos listos');
    assert.equal(completo.bootstrap.idLicencia, 5);
    assert.equal(completo.csrfToken, 'token-csrf');
    assert.equal('csrfToken' in completo.bootstrap, false);

    const tokenRaiz = core.interpretarRespuestaDatos({
      success: true,
      csrfToken: ' token-raiz ',
      object: bootstrapBase()
    });
    assert.equal(tokenRaiz.csrfToken, 'token-raiz');
    assert.equal(tokenRaiz.mensaje, '');

    const sinMensaje = core.interpretarRespuestaDatos({ success: true, object: bootstrapBase() });
    assert.equal(sinMensaje.mensaje, '');
    assert.equal(sinMensaje.csrfToken, '');
  });

  it('compara identidades de licencia, usuario y campaña', () => {
    assert.deepEqual(core.identidadDe(null), { idLicencia: null, idUsuario: null, idCampania: null });
    assert.deepEqual(core.identidadDe('x'), { idLicencia: null, idUsuario: null, idCampania: null });
    assert.deepEqual(core.identidadDe({ idLicencia: '5', idUsuario: 9, idCampania: 3 }), {
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3
    });
    assert.deepEqual(core.identidadDe({ idLicencia: 5, idUsuario: 9, campania: { id: '4' } }), {
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 4
    });
    assert.deepEqual(core.identidadDe({ idLicencia: 0, idUsuario: 'x' }), {
      idLicencia: null,
      idUsuario: null,
      idCampania: null
    });

    const base = { idLicencia: 5, idUsuario: 9, idCampania: 3 };
    assert.equal(core.esMismaIdentidad(base, { idLicencia: '5', idUsuario: '9', idCampania: '3' }), true);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: 6, idUsuario: 9, idCampania: 3 }), false);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: 5, idUsuario: 8, idCampania: 3 }), false);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: 5, idUsuario: 9, idCampania: 4 }), false);
    assert.equal(core.esMismaIdentidad({ idLicencia: null, idUsuario: 9, idCampania: 3 }, base), false);
    assert.equal(core.esMismaIdentidad({ idLicencia: 5, idUsuario: null, idCampania: 3 }, base), false);
    assert.equal(core.esMismaIdentidad({ idLicencia: 5, idUsuario: 9, idCampania: null }, base), false);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: null, idUsuario: 9, idCampania: 3 }), false);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: 5, idUsuario: null, idCampania: 3 }), false);
    assert.equal(core.esMismaIdentidad(base, { idLicencia: 5, idUsuario: 9, idCampania: null }), false);

    assert.equal(core.requiereLimpiarPorCambioIdentidad(null, base), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, null), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad({ idLicencia: 5, idUsuario: 9 }, base), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, { idLicencia: 5, idUsuario: 9 }), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad({ idLicencia: 5 }, base), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, { idLicencia: 5 }), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, base), false);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, { idLicencia: 6, idUsuario: 9, idCampania: 3 }), true);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, { idLicencia: 5, idUsuario: 8, idCampania: 3 }), true);
    assert.equal(core.requiereLimpiarPorCambioIdentidad(base, { idLicencia: 5, idUsuario: 9, idCampania: 4 }), true);
  });

  it('procesa la respuesta de datos detectando cambios de licencia/usuario/campaña', () => {
    const fallo = core.procesarRespuestaDatos(bootstrapBase(), { success: false, message: 'Error' });
    assert.deepEqual(fallo, {
      ok: false,
      mensaje: 'Error',
      bootstrap: null,
      csrfToken: '',
      cambioIdentidad: false
    });

    const mismo = core.procesarRespuestaDatos(
      { idLicencia: 5, idUsuario: 9, idCampania: 3 },
      { success: true, object: { ...bootstrapBase(), csrfToken: 'tok' } }
    );
    assert.equal(mismo.ok, true);
    assert.equal(mismo.cambioIdentidad, false);
    assert.equal(mismo.csrfToken, 'tok');
    assert.equal(mismo.bootstrap.idLicencia, 5);

    const cambiado = core.procesarRespuestaDatos(
      { idLicencia: 5, idUsuario: 10, idCampania: 3 },
      { success: true, object: bootstrapBase() }
    );
    assert.equal(cambiado.ok, true);
    assert.equal(cambiado.cambioIdentidad, true);
    assert.equal(cambiado.csrfToken, '');

    const cambioCampania = core.procesarRespuestaDatos(
      { idLicencia: 5, idUsuario: 9, idCampania: 9 },
      { success: true, object: bootstrapBase() }
    );
    assert.equal(cambioCampania.cambioIdentidad, true);
  });
});

describe('normalizarFormulario', () => {
  it('rechaza tipos inválidos y datos nulos sin explotar', () => {
    assert.deepEqual(core.normalizarFormulario('x', {}), {
      valido: false,
      errores: ['Tipo de operación inválido.'],
      datos: null
    });
    assert.deepEqual(core.normalizarFormulario(null, null), {
      valido: false,
      errores: ['Tipo de operación inválido.'],
      datos: null
    });
    const vacio = core.normalizarFormulario('siembra', null);
    assert.equal(vacio.valido, false);
    assert.ok(vacio.errores.includes('Ingresá una fecha válida (AAAA-MM-DD).'));
    assert.ok(vacio.errores.includes('Seleccioná un lote.'));
    assert.ok(vacio.errores.includes('Seleccioná un cultivo.'));
    assert.equal(vacio.datos, null);
  });

  it('normaliza la siembra completa (tipo con mayúsculas/espacios incluido)', () => {
    const resultado = core.normalizarFormulario(' SIEMBRA ', {
      fecha: ' 2026-12-22 ',
      idLote: '10',
      idCultivo: 7,
      costo: '1500.5',
      esDolar: true,
      observacion: '  Siembra directa  ',
      superficie: '12.5',
      densidad: 80,
      idUnidadSuperficie: '3',
      idUnidadDensidad: 4,
      idMetodoSiembra: '1'
    });
    assert.deepEqual(resultado, {
      valido: true,
      errores: [],
      datos: {
        tipo: 'siembra',
        fecha: '2026-12-22',
        costo: 1500.5,
        esDolar: true,
        observacion: 'Siembra directa',
        idLote: 10,
        idCultivo: 7,
        superficie: 12.5,
        densidad: 80,
        idUnidadSuperficie: 3,
        idUnidadDensidad: 4,
        idMetodoSiembra: 1
      }
    });
  });

  it('normaliza pulverización, fertilización y cosecha con campos opcionales', () => {
    const pulv = core.normalizarFormulario('pulverizacion', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 'invalido-ignorado',
      costo: 100,
      volumen: '8.5',
      dosis: '2',
      idUnidadVolumen: 5,
      idUnidadDosis: 6,
      idProductoAgroquimico: '20',
      condicionesClimaticas: '  viento leve  '
    });
    assert.deepEqual(pulv, {
      valido: true,
      errores: [],
      datos: {
        tipo: 'pulverizacion',
        fecha: '2026-12-22',
        costo: 100,
        esDolar: false,
        observacion: '',
        idLote: 10,
        volumen: 8.5,
        dosis: 2,
        idUnidadVolumen: 5,
        idUnidadDosis: 6,
        idProductoAgroquimico: 20,
        condicionesClimaticas: 'viento leve'
      }
    });

    const fert = core.normalizarFormulario('fertilizacion', {
      fecha: '2026-12-22',
      idLote: 11,
      dosis: 150,
      cantidad: '200.25',
      idUnidadDosis: 7,
      idUnidadCantidad: 8,
      idNutriente: 30,
      idTipoFertilizante: '40',
      idMetodoAplicacion: 50
    });
    assert.deepEqual(fert.datos, {
      tipo: 'fertilizacion',
      fecha: '2026-12-22',
      costo: 0,
      esDolar: false,
      observacion: '',
      idLote: 11,
      dosis: 150,
      cantidad: 200.25,
      idUnidadDosis: 7,
      idUnidadCantidad: 8,
      idNutriente: 30,
      idTipoFertilizante: 40,
      idMetodoAplicacion: 50
    });

    const cosecha = core.normalizarFormulario('cosecha', {
      fecha: '2026-12-22',
      idLote: '10',
      idCultivo: '7',
      rendimiento: '9.5',
      humedadGrano: 13.5,
      superficieCosechada: '12',
      idUnidadRendimiento: 9,
      idUnidadSuperficieCosechada: 10
    });
    assert.deepEqual(cosecha.datos, {
      tipo: 'cosecha',
      fecha: '2026-12-22',
      costo: 0,
      esDolar: false,
      observacion: '',
      idLote: 10,
      idCultivo: 7,
      rendimiento: 9.5,
      humedadGrano: 13.5,
      superficieCosechada: 12,
      idUnidadRendimiento: 9,
      idUnidadSuperficieCosechada: 10
    });

    const pulvMinima = core.normalizarFormulario('pulverizacion', {
      fecha: '2026-12-22',
      idLote: 10,
      condicionesClimaticas: '   '
    });
    assert.deepEqual(pulvMinima.datos, {
      tipo: 'pulverizacion',
      fecha: '2026-12-22',
      costo: 0,
      esDolar: false,
      observacion: '',
      idLote: 10
    });
  });

  it('normaliza gastos aceptando tipoGasto 0 y rechazando costo vacío/cero/negativo', () => {
    const gasto = core.normalizarFormulario('gasto', {
      fecha: '2026-12-22',
      tipoGasto: '0',
      costo: '2500.75',
      esDolar: true,
      observacion: '  Gasoil  '
    });
    assert.deepEqual(gasto, {
      valido: true,
      errores: [],
      datos: {
        tipo: 'gasto',
        fecha: '2026-12-22',
        costo: 2500.75,
        esDolar: true,
        observacion: 'Gasoil',
        tipoGasto: 0
      }
    });

    const sinTipo = core.normalizarFormulario('gasto', { fecha: '2026-12-22', costo: 10 });
    assert.ok(sinTipo.errores.includes('Seleccioná un tipo de gasto.'));
    for (const tipoGasto of [-1, 1.5, '9007199254740993']) {
      const tipoMalo = core.normalizarFormulario('gasto', { fecha: '2026-12-22', tipoGasto, costo: 10 });
      assert.ok(tipoMalo.errores.includes('Seleccioná un tipo de gasto.'), String(tipoGasto));
    }

    for (const costo of [undefined, null, '', '   ', 0, '0', -1, '-1']) {
      const resultado = core.normalizarFormulario('gasto', {
        fecha: '2026-12-22',
        tipoGasto: 1,
        costo
      });
      if (costo === -1 || costo === '-1') {
        assert.ok(resultado.errores.includes('El costo no puede ser negativo.'), String(costo));
      } else {
        assert.ok(resultado.errores.includes('Ingresá un costo mayor a 0.'), String(costo));
      }
    }
    for (const costo of ['abc', '1,5']) {
      const resultado = core.normalizarFormulario('gasto', {
        fecha: '2026-12-22',
        tipoGasto: 1,
        costo
      });
      assert.ok(resultado.errores.includes('El costo debe ser un número válido.'), costo);
    }
  });

  it('acumula errores de labor, costo, opcionales y fecha', () => {
    const invalido = core.normalizarFormulario('cosecha', {
      fecha: '2026-02-30',
      idLote: 0,
      idCultivo: 'x',
      costo: -5,
      rendimiento: 'abc',
      humedadGrano: -1,
      superficieCosechada: 'NaN'
    });
    assert.equal(invalido.valido, false);
    assert.equal(invalido.datos, null);
    assert.deepEqual(invalido.errores, [
      'Ingresá una fecha válida (AAAA-MM-DD).',
      'El costo no puede ser negativo.',
      'Seleccioná un lote.',
      'Seleccioná un cultivo.',
      'El rendimiento debe ser un número válido.',
      'La humedad del grano no puede ser negativo.',
      'La superficie cosechada debe ser un número válido.'
    ]);

    const cosechaSinCultivo = core.normalizarFormulario('cosecha', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: null
    });
    assert.deepEqual(cosechaSinCultivo.errores, ['Seleccioná un cultivo.']);

    const siembraOpcionalesVacios = core.normalizarFormulario('siembra', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 7,
      costo: undefined,
      superficie: '',
      densidad: null,
      idMetodoSiembra: '   ',
      idUnidadSuperficie: null,
      idUnidadDensidad: undefined,
      esDolar: 'true'
    });
    assert.deepEqual(siembraOpcionalesVacios.datos, {
      tipo: 'siembra',
      fecha: '2026-12-22',
      costo: 0,
      esDolar: false,
      observacion: '',
      idLote: 10,
      idCultivo: 7
    });
    assert.equal(core.normalizarFormulario('siembra', { fecha: '2026-12-22', idLote: 10 }).errores.includes('Seleccioná un cultivo.'), true);
  });

  it('exige unidad cuando hay valor numérico y tolera unidades sin valor', () => {
    const sinUnidad = core.normalizarFormulario('siembra', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 7,
      superficie: 12.5,
      densidad: 80,
      idUnidadDensidad: 32
    });
    assert.deepEqual(sinUnidad.errores, ['Falta la unidad de superficie.']);
    assert.equal(sinUnidad.datos, null);

    const unidadBlanca = core.normalizarFormulario('pulverizacion', {
      fecha: '2026-12-22',
      idLote: 10,
      volumen: 8.5,
      idUnidadVolumen: '   '
    });
    assert.deepEqual(unidadBlanca.errores, ['Falta la unidad de volumen.']);

    const unidadInvalida = core.normalizarFormulario('fertilizacion', {
      fecha: '2026-12-22',
      idLote: 10,
      dosis: 150,
      idUnidadDosis: 'x',
      cantidad: 200,
      idUnidadCantidad: 0
    });
    assert.deepEqual(unidadInvalida.errores, [
      'La unidad de dosis es inválido.',
      'La unidad de cantidad es inválido.'
    ]);

    const unidadSinValor = core.normalizarFormulario('cosecha', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 7,
      idUnidadRendimiento: 36,
      idUnidadSuperficieCosechada: 37
    });
    assert.deepEqual(unidadSinValor.datos, {
      tipo: 'cosecha',
      fecha: '2026-12-22',
      costo: 0,
      esDolar: false,
      observacion: '',
      idLote: 10,
      idCultivo: 7
    });
  });
});

describe('construirPayloadOperacion', () => {
  it('arma el payload exacto de Siembra sin idCicloCultivo aunque el lote tenga ciclo', () => {
    const resultado = core.construirPayloadOperacion(
      'siembra',
      {
        fecha: '2026-12-22',
        idLote: 10,
        idCultivo: 7,
        costo: '1500.5',
        esDolar: true,
        observacion: '  Siembra directa  ',
        idMetodoSiembra: 1,
        superficie: '12.5',
        idUnidadSuperficie: 31,
        densidad: 80,
        idUnidadDensidad: 32
      },
      'clave-s',
      bootstrapBase()
    );

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.deepEqual(resultado.payload, {
      claveIdempotencia: 'clave-s',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 2,
      observacion: 'Siembra directa',
      datosEspecificos: {
        costo: 1500.5,
        esDolar: true,
        idCultivo: 7,
        superficie: 12.5,
        idUnidadSuperficie: 31,
        densidad: 80,
        idUnidadDensidad: 32,
        idMetodoSiembra: 1
      }
    });
    assert.equal('idCicloCultivo' in resultado.payload, false);
    assert.equal(JSON.stringify(resultado.payload).includes('idLicencia'), false);
    assert.equal(JSON.stringify(resultado.payload).includes('idUsuario'), false);

    const minima = core.construirPayloadOperacion(
      'siembra',
      { fecha: '2026-12-22', idLote: '10', idCultivo: '7' },
      'clave-min',
      bootstrapBase()
    );
    assert.deepEqual(minima.payload.datosEspecificos, {
      costo: 0,
      esDolar: false,
      idCultivo: 7
    });
  });

  it('arma el payload exacto de Pulverización con ciclo activo', () => {
    const resultado = core.construirPayloadOperacion(
      'pulverizacion',
      {
        fecha: '2026-12-22',
        idLote: 10,
        costo: '900.25',
        volumen: '8.5',
        dosis: '2',
        idUnidadVolumen: 5,
        idUnidadDosis: 6,
        idProductoAgroquimico: 20,
        condicionesClimaticas: '  viento leve  ',
        observacion: 'Pulverización'
      },
      'clave-p',
      bootstrapBase()
    );

    assert.deepEqual(resultado.payload, {
      claveIdempotencia: 'clave-p',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 3,
      observacion: 'Pulverización',
      idCicloCultivo: 44,
      datosEspecificos: {
        costo: 900.25,
        esDolar: false,
        volumen: 8.5,
        dosis: 2,
        idUnidadVolumen: 5,
        idUnidadDosis: 6,
        idProductoAgroquimico: 20,
        condicionesClimaticas: 'viento leve'
      }
    });

    const sinCiclo = core.construirPayloadOperacion(
      'pulverizacion',
      { fecha: '2026-12-22', idLote: 11 },
      'clave-p2',
      bootstrapBase()
    );
    assert.equal('idCicloCultivo' in sinCiclo.payload, false);
    assert.deepEqual(sinCiclo.payload.datosEspecificos, { costo: 0, esDolar: false });
  });

  it('arma el payload exacto de Fertilización y Cosecha', () => {
    const fert = core.construirPayloadOperacion(
      'fertilizacion',
      {
        fecha: '2026-12-22',
        idLote: 10,
        costo: 500,
        esDolar: true,
        dosis: 150,
        cantidad: '200.25',
        idUnidadDosis: 7,
        idUnidadCantidad: 8,
        idNutriente: 30,
        idTipoFertilizante: 40,
        idMetodoAplicacion: 50
      },
      'clave-f',
      bootstrapBase()
    );
    assert.deepEqual(fert.payload, {
      claveIdempotencia: 'clave-f',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 4,
      observacion: '',
      idCicloCultivo: 44,
      datosEspecificos: {
        costo: 500,
        esDolar: true,
        dosis: 150,
        cantidad: 200.25,
        idUnidadDosis: 7,
        idUnidadCantidad: 8,
        idNutriente: 30,
        idTipoFertilizante: 40,
        idMetodoAplicacion: 50
      }
    });

    const cosecha = core.construirPayloadOperacion(
      'cosecha',
      {
        fecha: '2026-12-22',
        idLote: 10,
        idCultivo: 7,
        rendimiento: '9.5',
        humedadGrano: 13.5,
        superficieCosechada: '12',
        idUnidadRendimiento: 9,
        idUnidadSuperficieCosechada: 10,
        observacion: 'Cosecha gruesa'
      },
      'clave-c',
      bootstrapBase()
    );
    assert.deepEqual(cosecha.payload, {
      claveIdempotencia: 'clave-c',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 7,
      observacion: 'Cosecha gruesa',
      idCicloCultivo: 44,
      datosEspecificos: {
        costo: 0,
        esDolar: false,
        idCultivo: 7,
        rendimiento: 9.5,
        humedadGrano: 13.5,
        superficieCosechada: 12,
        idUnidadRendimiento: 9,
        idUnidadSuperficieCosechada: 10
      }
    });
  });

  it('arma el payload exacto de Gasto incluyendo tipoGasto 0', () => {
    const resultado = core.construirPayloadOperacion(
      'gasto',
      {
        fecha: '2026-12-22',
        tipoGasto: '0',
        observacion: '  Gasoil  ',
        costo: '2500.75',
        esDolar: true
      },
      'clave-g',
      bootstrapBase()
    );
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      claveIdempotencia: 'clave-g',
      tipoGasto: 0,
      observacion: 'Gasoil',
      fecha: '2026-12-22',
      costo: 2500.75,
      esDolar: true
    });

    const otro = core.construirPayloadOperacion(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: '4', costo: 10, esDolar: false },
      'clave-g2',
      bootstrapBase()
    );
    assert.equal(otro.payload.tipoGasto, 4);
    assert.equal(otro.payload.esDolar, false);
  });

  it('acumula errores de formulario, clave y bootstrap', () => {
    assert.deepEqual(core.construirPayloadOperacion('x', null, '', null), {
      valido: false,
      errores: [
        'Tipo de operación inválido.',
        'Falta la clave de idempotencia.',
        'Los datos offline no están disponibles.'
      ],
      payload: null
    });

    assert.deepEqual(
      core.construirPayloadOperacion('gasto', { fecha: '2026-12-22', tipoGasto: 1, costo: 10 }, 'k', null),
      { valido: false, errores: ['Los datos offline no están disponibles.'], payload: null }
    );

    assert.deepEqual(
      core.construirPayloadOperacion('gasto', { fecha: '2026-12-22', tipoGasto: 1, costo: 10 }, '   ', bootstrapBase()),
      { valido: false, errores: ['Falta la clave de idempotencia.'], payload: null }
    );

    assert.deepEqual(
      core.construirPayloadOperacion('gasto', { fecha: '2026-12-22', tipoGasto: 2, costo: 10 }, 'k', bootstrapBase()),
      {
        valido: false,
        errores: ['El tipo de gasto seleccionado no está disponible.'],
        payload: null
      }
    );

    assert.deepEqual(
      core.construirPayloadOperacion('pulverizacion', { fecha: '2026-12-22', idLote: 999 }, 'k', bootstrapBase()),
      {
        valido: false,
        errores: ['El lote seleccionado no está disponible.'],
        payload: null
      }
    );

    assert.deepEqual(
      core.construirPayloadOperacion(
        'siembra',
        { fecha: '2026-12-22', idLote: 10, idCultivo: 999 },
        'k',
        bootstrapBase()
      ),
      {
        valido: false,
        errores: ['El cultivo seleccionado no está disponible.'],
        payload: null
      }
    );

    const sinTipoActividad = bootstrapBase();
    sinTipoActividad.operaciones.siembra.idTipoActividad = null;
    assert.deepEqual(
      core.construirPayloadOperacion(
        'siembra',
        { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
        'k',
        sinTipoActividad
      ),
      {
        valido: false,
        errores: ['No se pudo obtener el tipo de actividad.'],
        payload: null
      }
    );
  });
});

describe('construirItemCola, normalizarItemCola y cola', () => {
  it('arma items de cola con clave fija, etiqueta e identidad', () => {
    const siembra = core.construirItemCola(
      'siembra',
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7, costo: 100 },
      bootstrapBase(),
      { claveIdempotencia: '  clave-fija  ' }
    );
    assert.equal(siembra.valido, true);
    assert.equal(siembra.item.claveIdempotencia, 'clave-fija');
    assert.equal(siembra.item.tipo, 'siembra');
    assert.equal(siembra.item.etiqueta, 'Siembra · Lote 1 · 2026-12-22');
    assert.equal(siembra.item.idLicencia, 5);
    assert.equal(siembra.item.idUsuario, 9);
    assert.equal(siembra.item.idCampania, 3);
    assert.equal(siembra.item.estado, 'pendiente');
    assert.equal(siembra.item.error, '');
    assert.equal(siembra.item.payload.claveIdempotencia, 'clave-fija');

    const gasto = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 1, costo: 100 },
      bootstrapBase(),
      { claveIdempotencia: 'clave-g' }
    );
    assert.equal(gasto.item.etiqueta, 'Gasto · Combustible · 2026-12-22');

    const bootstrapNombresVacios = bootstrapBase({
      lotes: [{ id: 10, nombre: '', campoNombre: '', idCicloActivo: null, idCultivoActivo: null }],
      operaciones: {
        ...bootstrapBase().operaciones,
        gasto: { tiposGasto: [{ id: 0, nombre: '' }] }
      }
    });
    const sinNombre = core.construirItemCola(
      'siembra',
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
      bootstrapNombresVacios,
      { claveIdempotencia: 'k' }
    );
    assert.equal(sinNombre.item.etiqueta, 'Siembra · 2026-12-22');
    const gastoSinNombre = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 0, costo: 10 },
      bootstrapNombresVacios,
      { claveIdempotencia: 'kg' }
    );
    assert.equal(gastoSinNombre.item.etiqueta, 'Gasto · 2026-12-22');
  });

  it('genera la clave cuando no se especifica y propaga errores', async () => {
    const conCrypto = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 1, costo: 10 },
      bootstrapBase(),
      { cryptoImpl: { randomUUID: () => 'uuid-item' } }
    );
    assert.equal(conCrypto.item.claveIdempotencia, 'uuid-item');
    assert.equal(conCrypto.item.payload.claveIdempotencia, 'uuid-item');

    const conEspacios = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 1, costo: 10 },
      bootstrapBase(),
      { claveIdempotencia: '   ', cryptoImpl: { randomUUID: () => 'uuid-item-2' } }
    );
    assert.equal(conEspacios.item.claveIdempotencia, 'uuid-item-2');

    const generada = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 1, costo: 10 },
      bootstrapBase()
    );
    assert.equal(generada.valido, true);
    assert.match(generada.item.claveIdempotencia, /^[0-9a-f-]{36}$/);

    const invalido = core.construirItemCola(
      'gasto',
      { fecha: '2026-12-22', tipoGasto: 1, costo: 0 },
      bootstrapBase(),
      { claveIdempotencia: 'k' }
    );
    assert.equal(invalido.valido, false);
    assert.equal(invalido.item, null);
    assert.deepEqual(invalido.errores, ['Ingresá un costo mayor a 0.']);
  });

  it('normaliza items de cola y descarta entradas inválidas', () => {
    for (const entrada of [null, undefined, 'x', 5, []]) {
      assert.equal(core.normalizarItemCola(entrada), null);
    }
    assert.equal(core.normalizarItemCola(itemBase({ claveIdempotencia: '   ' })), null);
    assert.equal(core.normalizarItemCola(itemBase({ tipo: 'desconocido' })), null);
    assert.equal(core.normalizarItemCola(itemBase({ payload: null })), null);
    assert.equal(core.normalizarItemCola(itemBase({ payload: 'x' })), null);
    assert.equal(core.normalizarItemCola(itemBase({ payload: [] })), null);
    assert.equal(core.normalizarItemCola(itemBase({ idLicencia: 0 })), null);
    assert.equal(core.normalizarItemCola(itemBase({ idUsuario: null })), null);
    assert.equal(core.normalizarItemCola(itemBase({ idCampania: 0 })), null);
    assert.equal(core.normalizarItemCola(itemBase({ idCampania: undefined })), null);

    const limpio = core.normalizarItemCola(itemBase({
      claveIdempotencia: '  clave-x  ',
      tipo: ' GASTO ',
      etiqueta: null,
      fecha: undefined,
      estado: 'error',
      error: 'Falta costo',
      extra: 'se descarta'
    }));
    assert.deepEqual(limpio, {
      claveIdempotencia: 'clave-x',
      accion: 'crear',
      tipo: 'gasto',
      idEntidad: null,
      idTipoActividad: null,
      etiqueta: '',
      fecha: '',
      payload: itemBase().payload,
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      estado: 'error',
      error: 'Falta costo',
      adjunto: null
    });

    const pendiente = core.normalizarItemCola(itemBase({ estado: 'otro', error: 'ignorado' }));
    assert.equal(pendiente.estado, 'pendiente');
    assert.equal(pendiente.error, '');
  });

  it('normaliza la cola, elimina duplicados y filtra por estado', () => {
    assert.deepEqual(core.normalizarCola(null), []);
    assert.deepEqual(core.normalizarCola({}), []);

    const cola = core.normalizarCola([
      itemBase({ claveIdempotencia: 'a' }),
      null,
      itemBase({ claveIdempotencia: 'b', estado: 'error', error: 'rechazada' }),
      itemBase({ claveIdempotencia: 'a', estado: 'error', error: 'duplicada' })
    ]);
    assert.equal(cola.length, 2);
    assert.equal(cola[0].claveIdempotencia, 'a');
    assert.equal(cola[0].estado, 'pendiente');
    assert.equal(cola[1].estado, 'error');

    assert.deepEqual(core.listarPendientes(cola).map((i) => i.claveIdempotencia), ['a']);
    assert.deepEqual(core.listarErrores(cola).map((i) => i.claveIdempotencia), ['b']);
    assert.deepEqual(core.listarPendientes('x'), []);
    assert.deepEqual(core.listarErrores(null), []);
    assert.deepEqual(core.contarEstadosCola(cola), { total: 2, pendientes: 1, errores: 1 });
    assert.deepEqual(core.contarEstadosCola(null), { total: 0, pendientes: 0, errores: 0 });
  });

  it('agrega items sin duplicar claves', () => {
    const base = [itemBase({ claveIdempotencia: 'a' })];
    const nuevo = core.agregarItemCola(base, itemBase({ claveIdempotencia: 'b' }));
    assert.equal(nuevo.agregado, true);
    assert.deepEqual(nuevo.cola.map((i) => i.claveIdempotencia), ['a', 'b']);

    const duplicado = core.agregarItemCola(nuevo.cola, itemBase({ claveIdempotencia: 'a' }));
    assert.equal(duplicado.agregado, false);
    assert.equal(duplicado.cola.length, 2);

    const invalido = core.agregarItemCola(nuevo.cola, itemBase({ payload: null }));
    assert.equal(invalido.agregado, false);
    assert.equal(invalido.cola.length, 2);
  });

  it('marca error, reintenta y elimina items', () => {
    const cola = [
      itemBase({ claveIdempotencia: 'a' }),
      itemBase({ claveIdempotencia: 'b', estado: 'error', error: 'Viejo error' })
    ];

    const conError = core.marcarItemError(cola, ' a ', '  Falta lote  ');
    assert.equal(conError.actualizado, true);
    assert.equal(conError.cola[0].estado, 'error');
    assert.equal(conError.cola[0].error, 'Falta lote');
    assert.equal(conError.cola[1].error, 'Viejo error');

    const errorDefault = core.marcarItemError(cola, 'a', '   ');
    assert.equal(errorDefault.cola[0].error, 'No se pudo sincronizar la operación.');

    const errorInexistente = core.marcarItemError(cola, 'z', 'x');
    assert.equal(errorInexistente.actualizado, false);
    assert.equal(errorInexistente.cola[0].estado, 'pendiente');

    const reintento = core.marcarItemPendiente(conError.cola, 'b');
    assert.equal(reintento.actualizado, true);
    assert.equal(reintento.cola[1].estado, 'pendiente');
    assert.equal(reintento.cola[1].error, '');
    assert.equal(core.marcarItemPendiente(cola, 'z').actualizado, false);

    const eliminado = core.eliminarItemCola(cola, 'a');
    assert.equal(eliminado.eliminado, true);
    assert.deepEqual(eliminado.cola.map((i) => i.claveIdempotencia), ['b']);
    const inexistente = core.eliminarItemCola(cola, 'z');
    assert.equal(inexistente.eliminado, false);
    assert.equal(inexistente.cola.length, 2);
  });

  it('filtra la cola por identidad y campaña y falla cerrado sin identidad', () => {
    const cola = [
      itemBase({ claveIdempotencia: 'propia', idLicencia: 5, idUsuario: 9, idCampania: 3 }),
      itemBase({ claveIdempotencia: 'otra-licencia', idLicencia: 6, idUsuario: 9, idCampania: 3 }),
      itemBase({ claveIdempotencia: 'otro-usuario', idLicencia: 5, idUsuario: 10, idCampania: 3 }),
      itemBase({ claveIdempotencia: 'otra-campania', idLicencia: 5, idUsuario: 9, idCampania: 4 }),
      null
    ];
    const filtrada = core.filtrarColaPorIdentidad(cola, { idLicencia: 5, idUsuario: 9, idCampania: 3 });
    assert.deepEqual(filtrada.map((i) => i.claveIdempotencia), ['propia']);
    assert.deepEqual(
      core.filtrarColaPorIdentidad(cola, { idLicencia: 5, idUsuario: 9, campania: { id: 3 } }).map((i) => i.claveIdempotencia),
      ['propia']
    );
    assert.deepEqual(core.filtrarColaPorIdentidad(cola, null), []);
    assert.deepEqual(core.filtrarColaPorIdentidad(cola, { idLicencia: 5 }), []);
    assert.deepEqual(core.filtrarColaPorIdentidad(cola, { idUsuario: 9 }), []);
    assert.deepEqual(core.filtrarColaPorIdentidad(cola, { idLicencia: 5, idUsuario: 9 }), []);
  });
});

describe('crearAlmacenCola con storage inyectable', () => {
  it('opera sin storage (solo memoria) sin persistir entre llamadas', async () => {
    const almacen = core.crearAlmacenCola(null);
    assert.deepEqual(await almacen.cargar(), []);

    const agregado = await almacen.agregar(itemBase({ claveIdempotencia: 'a' }));
    assert.equal(agregado.agregado, true);
    assert.equal(agregado.cola.length, 1);

    const invalido = await almacen.agregar(itemBase({ payload: null }));
    assert.equal(invalido.agregado, false);
    assert.deepEqual(invalido.cola, []);

    const error = await almacen.marcarError('a', 'Falla');
    assert.equal(error.actualizado, false);
    assert.equal((await almacen.reintentar('a')).actualizado, false);
    assert.equal((await almacen.eliminar('a')).eliminado, false);

    const guardada = await almacen.guardar([
      itemBase({ claveIdempotencia: 'a' }),
      itemBase({ claveIdempotencia: 'b' })
    ]);
    assert.equal(guardada.length, 2);

    assert.deepEqual(await almacen.limpiar(), []);
  });

  it('persiste con un storage sincrónico y normaliza lo leído', async () => {
    let guardado = [
      itemBase({ claveIdempotencia: 'previa' }),
      null,
      itemBase({ claveIdempotencia: 'previa' })
    ];
    let escrituras = 0;
    const almacen = core.crearAlmacenCola({
      leer: () => guardado,
      escribir: (cola) => {
        escrituras += 1;
        guardado = cola;
      }
    });

    const inicial = await almacen.cargar();
    assert.equal(inicial.length, 1);

    const agregado = await almacen.agregar(itemBase({ claveIdempotencia: 'nueva' }));
    assert.equal(agregado.agregado, true);
    assert.equal(escrituras, 1);
    assert.equal(guardado.length, 2);

    const duplicado = await almacen.agregar(itemBase({ claveIdempotencia: 'nueva' }));
    assert.equal(duplicado.agregado, false);
    assert.equal(escrituras, 1);

    const error = await almacen.marcarError('nueva', 'Error de validación');
    assert.equal(error.actualizado, true);
    assert.equal(escrituras, 2);
    assert.equal(guardado[1].estado, 'error');

    const errorInexistente = await almacen.marcarError('ausente', 'x');
    assert.equal(errorInexistente.actualizado, false);
    assert.equal(escrituras, 2);

    const reintento = await almacen.reintentar('nueva');
    assert.equal(reintento.actualizado, true);
    assert.equal(escrituras, 3);
    assert.equal(guardado[1].estado, 'pendiente');

    const reintentoInexistente = await almacen.reintentar('ausente');
    assert.equal(reintentoInexistente.actualizado, false);
    assert.equal(escrituras, 3);

    const eliminado = await almacen.eliminar('previa');
    assert.equal(eliminado.eliminado, true);
    assert.equal(escrituras, 4);
    assert.equal(guardado.length, 1);

    const eliminadoInexistente = await almacen.eliminar('ausente');
    assert.equal(eliminadoInexistente.eliminado, false);
    assert.equal(escrituras, 4);

    assert.deepEqual(await almacen.limpiar(), []);
    assert.equal(escrituras, 5);
    assert.deepEqual(guardado, []);
  });

  it('soporta storage asíncrono y adaptadores parciales', async () => {
    let almacenado = [itemBase({ claveIdempotencia: 'async-1' })];
    const asincronico = core.crearAlmacenCola({
      leer: () => Promise.resolve(almacenado),
      escribir: (cola) => Promise.resolve().then(() => {
        almacenado = cola;
      })
    });
    assert.equal((await asincronico.cargar()).length, 1);
    const error = await asincronico.marcarError('async-1', 'Falló');
    assert.equal(error.actualizado, true);
    assert.equal(almacenado[0].estado, 'error');

    const soloLectura = core.crearAlmacenCola({ leer: () => [] });
    const guardado = await soloLectura.guardar([itemBase({ claveIdempotencia: 'solo-lectura' })]);
    assert.equal(guardado.length, 1);

    const soloEscritura = core.crearAlmacenCola({ escribir: () => undefined });
    assert.deepEqual(await soloEscritura.cargar(), []);
    assert.equal((await soloEscritura.guardar([itemBase()])).length, 1);
  });

  it('usa actualizar atómico cuando el storage lo provee', async () => {
    let guardado = [itemBase({ claveIdempotencia: 'previa' })];
    let lecturas = 0;
    let escrituras = 0;
    let actualizaciones = 0;
    const almacen = core.crearAlmacenCola({
      leer: () => {
        lecturas += 1;
        return guardado;
      },
      escribir: (cola) => {
        escrituras += 1;
        guardado = cola;
      },
      actualizar: (mutar) => Promise.resolve().then(() => {
        actualizaciones += 1;
        const cambio = mutar(guardado);
        if (cambio.cambiar) {
          guardado = cambio.cola;
        }
        return cambio.resultado;
      })
    });

    assert.equal((await almacen.cargar()).length, 1);
    assert.equal(lecturas, 1);

    const agregado = await almacen.agregar(itemBase({ claveIdempotencia: 'nueva' }));
    assert.equal(agregado.agregado, true);
    assert.equal(agregado.cola.length, 2);
    assert.equal(actualizaciones, 1);
    assert.equal(guardado.length, 2);

    const duplicado = await almacen.agregar(itemBase({ claveIdempotencia: 'nueva' }));
    assert.equal(duplicado.agregado, false);
    assert.equal(duplicado.cola.length, 2);
    assert.equal(actualizaciones, 2);

    const error = await almacen.marcarError('nueva', 'Rechazo');
    assert.equal(error.actualizado, true);
    assert.equal(error.cola[1].estado, 'error');
    assert.equal(actualizaciones, 3);

    const errorAusente = await almacen.marcarError('ausente', 'x');
    assert.equal(errorAusente.actualizado, false);
    assert.equal(actualizaciones, 4);

    const reintento = await almacen.reintentar('nueva');
    assert.equal(reintento.actualizado, true);
    assert.equal(reintento.cola[1].estado, 'pendiente');
    assert.equal(actualizaciones, 5);

    const reintentoAusente = await almacen.reintentar('ausente');
    assert.equal(reintentoAusente.actualizado, false);
    assert.equal(actualizaciones, 6);

    const eliminado = await almacen.eliminar('previa');
    assert.equal(eliminado.eliminado, true);
    assert.equal(eliminado.cola.length, 1);
    assert.equal(actualizaciones, 7);

    const eliminadoAusente = await almacen.eliminar('ausente');
    assert.equal(eliminadoAusente.eliminado, false);
    assert.equal(actualizaciones, 8);

    assert.equal(escrituras, 0);
    assert.equal(lecturas, 1);
    assert.deepEqual(await almacen.limpiar(), []);
    assert.equal(escrituras, 1);
  });
});

describe('construirSolicitudSync', () => {
  it('arma POST a CrearLabor o Gasto/Create con JSON y CSRF', () => {
    const labor = core.construirSolicitudSync(itemBase({ claveIdempotencia: 'a' }), '  tok  ');
    assert.equal(labor.url, '/Actividad/CrearLabor');
    assert.equal(labor.type, 'POST');
    assert.equal(labor.contentType, 'application/json');
    assert.equal(labor.dataType, 'json');
    assert.deepEqual(labor.headers, { 'X-CSRF-TOKEN': 'tok' });
    assert.deepEqual(JSON.parse(labor.data), itemBase().payload);

    const gasto = core.construirSolicitudSync(
      itemBase({ claveIdempotencia: 'g', tipo: 'gasto', payload: { claveIdempotencia: 'g', costo: 10 } }),
      ''
    );
    assert.equal(gasto.url, '/Gasto/Create');
    assert.deepEqual(gasto.headers, {});

    assert.equal(core.construirSolicitudSync({}, 'tok'), null);
  });
});

describe('sincronizarCola', () => {
  const CONTEXTO = { idLicencia: 5, idUsuario: 9, idCampania: 3 };

  it('rechaza opciones sin transporte', async () => {
    const resultado = await core.sincronizarCola();
    assert.deepEqual(resultado, {
      ok: false,
      cola: [],
      procesados: 0,
      exitosos: 0,
      errores: 0,
      detenidoPorRed: false,
      requiereSesion: false,
      mensaje: 'No se pudo sincronizar: transporte no disponible.'
    });
  });

  it('rechaza la sincronización sin contexto válido de licencia/usuario/campaña', async () => {
    const cola = [itemBase({ claveIdempotencia: 'a' })];
    for (const contexto of [
      {},
      { idLicencia: 5, idUsuario: 9 },
      { idLicencia: 5, idCampania: 3 },
      { idUsuario: 9, idCampania: 3 },
      { idLicencia: 0, idUsuario: 9, idCampania: 3 }
    ]) {
      let llamadas = 0;
      const resultado = await core.sincronizarCola({
        cola,
        transporte: async () => {
          llamadas += 1;
          return { status: 200, response: { success: true } };
        },
        ...contexto
      });
      assert.equal(resultado.ok, false);
      assert.equal(resultado.mensaje, 'No se pudo validar la licencia, el usuario o la campaña para sincronizar.');
      assert.equal(resultado.exitosos, 0);
      assert.equal(llamadas, 0);
      assert.deepEqual(resultado.cola, core.normalizarCola(cola));
    }
  });

  it('sincroniza secuencialmente, elimina exitosos/duplicados y persiste acciones por clave', async () => {
    const cola = [
      itemBase({ claveIdempotencia: 'a', tipo: 'siembra', payload: { claveIdempotencia: 'a' } }),
      itemBase({ claveIdempotencia: 'b', tipo: 'gasto', payload: { claveIdempotencia: 'b', costo: 10, esDolar: false, fecha: '2026-12-22', tipoGasto: 1, observacion: '' } }),
      itemBase({ claveIdempotencia: 'c', tipo: 'fertilizacion', payload: { claveIdempotencia: 'c' } })
    ];
    const llamadas = [];
    const acciones = [];
    const transporte = async (solicitud) => {
      llamadas.push(solicitud);
      await Promise.resolve();
      return { status: 200, response: { success: true, message: llamadas.length === 2 ? 'Duplicado' : 'OK' } };
    };

    const resultado = await core.sincronizarCola({
      cola,
      transporte,
      tokenCsrf: 'tok-sync',
      ...CONTEXTO,
      persistir: async (accion) => {
        acciones.push(accion);
      }
    });

    assert.equal(resultado.ok, true);
    assert.deepEqual(resultado.cola, []);
    assert.equal(resultado.procesados, 3);
    assert.equal(resultado.exitosos, 3);
    assert.equal(resultado.errores, 0);
    assert.equal(resultado.detenidoPorRed, false);
    assert.equal(resultado.requiereSesion, false);
    assert.equal(resultado.mensaje, '');

    assert.deepEqual(llamadas.map((l) => l.url), [
      '/Actividad/CrearLabor',
      '/Gasto/Create',
      '/Actividad/CrearLabor'
    ]);
    assert.deepEqual(llamadas.map((l) => l.headers), [
      { 'X-CSRF-TOKEN': 'tok-sync' },
      { 'X-CSRF-TOKEN': 'tok-sync' },
      { 'X-CSRF-TOKEN': 'tok-sync' }
    ]);
    assert.deepEqual(llamadas.map((l) => JSON.parse(l.data).claveIdempotencia), ['a', 'b', 'c']);
    assert.deepEqual(acciones, [
      { tipo: 'eliminar', clave: 'a' },
      { tipo: 'eliminar', clave: 'b' },
      { tipo: 'eliminar', clave: 'c' }
    ]);
  });

  it('marca errores de validación (400/success:false) y continúa con el resto', async () => {
    const cola = [
      itemBase({ claveIdempotencia: 'a' }),
      itemBase({ claveIdempotencia: 'b' }),
      itemBase({ claveIdempotencia: 'c' }),
      itemBase({ claveIdempotencia: 'd' }),
      itemBase({ claveIdempotencia: 'e' })
    ];
    const respuestas = [
      { status: 400, response: { success: false, message: '  Falta lote  ' } },
      { status: 200, response: { success: false, message: '   ' } },
      { status: 200, response: { success: true, message: 'OK' } },
      { status: 404, response: null },
      { status: 422, response: 'texto' }
    ];
    let indice = 0;
    const acciones = [];
    const resultado = await core.sincronizarCola({
      cola,
      transporte: () => Promise.resolve(respuestas[indice++]),
      ...CONTEXTO,
      persistir: (accion) => {
        acciones.push(accion);
      }
    });

    assert.equal(resultado.procesados, 5);
    assert.equal(resultado.exitosos, 1);
    assert.equal(resultado.errores, 4);
    assert.equal(resultado.detenidoPorRed, false);
    const porClave = Object.fromEntries(resultado.cola.map((i) => [i.claveIdempotencia, i]));
    assert.equal(porClave.a.estado, 'error');
    assert.equal(porClave.a.error, 'Falta lote');
    assert.equal(porClave.b.estado, 'error');
    assert.equal(porClave.b.error, 'El servidor rechazó la operación.');
    assert.equal(porClave.c, undefined);
    assert.equal(porClave.d.estado, 'error');
    assert.equal(porClave.d.error, 'El servidor rechazó la operación (HTTP 404).');
    assert.equal(porClave.e.estado, 'error');
    assert.equal(porClave.e.error, 'El servidor rechazó la operación (HTTP 422).');
    assert.deepEqual(acciones, [
      { tipo: 'marcarError', clave: 'a', mensaje: 'Falta lote' },
      { tipo: 'marcarError', clave: 'b', mensaje: 'El servidor rechazó la operación.' },
      { tipo: 'eliminar', clave: 'c' },
      { tipo: 'marcarError', clave: 'd', mensaje: 'El servidor rechazó la operación (HTTP 404).' },
      { tipo: 'marcarError', clave: 'e', mensaje: 'El servidor rechazó la operación (HTTP 422).' }
    ]);
  });

  it('bloquea items de otra licencia, usuario o campaña sin enviarlos', async () => {
    const cola = [
      itemBase({ claveIdempotencia: 'otra-licencia', idLicencia: 6 }),
      itemBase({ claveIdempotencia: 'otro-usuario', idUsuario: 10 }),
      itemBase({ claveIdempotencia: 'otra-campania', idCampania: 4 })
    ];
    let llamadas = 0;
    const acciones = [];
    const resultado = await core.sincronizarCola({
      cola,
      transporte: async () => {
        llamadas += 1;
        return { status: 200, response: { success: true } };
      },
      ...CONTEXTO,
      persistir: (accion) => {
        acciones.push(accion);
      }
    });

    assert.equal(llamadas, 0);
    assert.equal(resultado.procesados, 3);
    assert.equal(resultado.exitosos, 0);
    assert.equal(resultado.errores, 3);
    assert.equal(resultado.detenidoPorRed, false);
    assert.equal(resultado.cola.length, 3);
    for (const item of resultado.cola) {
      assert.equal(item.estado, 'error');
      assert.equal(item.error, 'La operación pertenece a otra licencia, usuario o campaña y no se envió.');
    }
    assert.equal(acciones.length, 3);
    assert.equal(acciones.every((a) => a.tipo === 'marcarError'), true);
    assert.equal(acciones[0].clave, 'otra-licencia');
  });

  it('no reintenta automáticamente si el backend rechaza por campaña finalizada', async () => {
    const item = itemBase({ claveIdempotencia: 'cerrada', payload: { claveIdempotencia: 'cerrada' } });
    let llamadas = 0;
    const acciones = [];
    const transporte = async () => {
      llamadas += 1;
      return { status: 400, response: { success: false, message: 'La campaña está finalizada.' } };
    };

    const primera = await core.sincronizarCola({
      cola: [item],
      transporte,
      ...CONTEXTO,
      persistir: (accion) => acciones.push(accion)
    });
    assert.equal(llamadas, 1);
    assert.equal(primera.errores, 1);
    assert.equal(primera.cola[0].estado, 'error');
    assert.equal(primera.cola[0].error, 'La campaña está finalizada.');
    assert.deepEqual(acciones, [
      { tipo: 'marcarError', clave: 'cerrada', mensaje: 'La campaña está finalizada.' }
    ]);

    const segunda = await core.sincronizarCola({
      cola: primera.cola,
      transporte,
      ...CONTEXTO
    });
    assert.equal(llamadas, 1);
    assert.equal(segunda.procesados, 0);
    assert.equal(segunda.errores, 0);
    assert.equal(segunda.cola[0].estado, 'error');
  });

  it('detiene la cola ante 500, red, timeout, 3xx y respuestas incompletas', async () => {
    const cola = [itemBase({ claveIdempotencia: 'a' }), itemBase({ claveIdempotencia: 'b' })];
    const casos = [
      [{ status: 500, response: null }, 'El servidor no está disponible por el momento. Las operaciones pendientes se reintentarán.'],
      [{ status: 0, response: null }, 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.'],
      [{ status: 302, response: null }, 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.'],
      [{ status: 408, response: null }, 'El servidor está ocupado o la conexión es lenta. Las operaciones pendientes se reintentarán.'],
      [{ status: 429, response: null }, 'El servidor está ocupado o la conexión es lenta. Las operaciones pendientes se reintentarán.'],
      [null, 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.'],
      [{ status: '200', response: { success: true } }, 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.'],
      [{ status: NaN, response: { success: true } }, 'No hay conexión con el servidor. Las operaciones pendientes se reintentarán al recuperar la señal.'],
      [{ status: 200 }, 'No se pudo interpretar la respuesta del servidor. Se reintentará al recuperar la conexión.'],
      [{ status: 200, response: null }, 'No se pudo interpretar la respuesta del servidor. Se reintentará al recuperar la conexión.'],
      [{ status: 200, response: { success: 'si' } }, 'No se pudo interpretar la respuesta del servidor. Se reintentará al recuperar la conexión.']
    ];

    for (const [respuesta, mensajeEsperado] of casos) {
      const llamadas = [];
      const resultado = await core.sincronizarCola({
        cola,
        ...CONTEXTO,
        transporte: async (solicitud) => {
          llamadas.push(solicitud);
          return respuesta;
        }
      });
      assert.equal(resultado.ok, true);
      assert.equal(resultado.detenidoPorRed, true, JSON.stringify(respuesta));
      assert.equal(resultado.requiereSesion, false);
      assert.equal(resultado.exitosos, 0);
      assert.equal(resultado.errores, 0);
      assert.equal(resultado.procesados, 1);
      assert.equal(resultado.mensaje, mensajeEsperado, JSON.stringify(respuesta));
      assert.equal(llamadas.length, 1, 'no debe intentar el segundo item tras cortar');
      assert.equal(resultado.cola.length, 2);
      assert.equal(resultado.cola.every((i) => i.estado === 'pendiente'), true);
    }

    let llamadasRechazo = 0;
    const rechazo = await core.sincronizarCola({
      cola,
      ...CONTEXTO,
      transporte: () => {
        llamadasRechazo += 1;
        return Promise.reject(new Error('sin red'));
      }
    });
    assert.equal(rechazo.detenidoPorRed, true);
    assert.equal(rechazo.procesados, 1);
    assert.equal(llamadasRechazo, 1);
    assert.equal(rechazo.cola.length, 2);
  });

  it('detiene y avisa sesión ante 401/403 sin marcar error', async () => {
    for (const status of [401, 403]) {
      const cola = [itemBase({ claveIdempotencia: 'a' }), itemBase({ claveIdempotencia: 'b' })];
      let llamadas = 0;
      const resultado = await core.sincronizarCola({
        cola,
        ...CONTEXTO,
        transporte: () => {
          llamadas += 1;
          return Promise.resolve({ status, response: { success: false, message: 'No autorizado' } });
        }
      });
      assert.equal(resultado.requiereSesion, true);
      assert.equal(resultado.detenidoPorRed, false);
      assert.equal(resultado.errores, 0);
      assert.equal(resultado.exitosos, 0);
      assert.equal(resultado.procesados, 1);
      assert.match(resultado.mensaje, /sesión venció/);
      assert.equal(llamadas, 1);
      assert.equal(resultado.cola.length, 2);
      assert.equal(resultado.cola[0].estado, 'pendiente');
    }
  });

  it('omite items en error, reintenta con la misma clave y no duplica claves', async () => {
    const originalError = itemBase({
      claveIdempotencia: 'err',
      estado: 'error',
      error: 'Falta lote',
      payload: { claveIdempotencia: 'err' }
    });
    const pendiente = itemBase({ claveIdempotencia: 'ok', payload: { claveIdempotencia: 'ok' } });
    const llamadas = [];
    const primera = await core.sincronizarCola({
      cola: [originalError, pendiente],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud);
        return { status: 200, response: { success: true } };
      }
    });
    assert.equal(primera.procesados, 1);
    assert.equal(primera.exitosos, 1);
    assert.equal(llamadas.length, 1);
    assert.deepEqual(primera.cola.map((i) => i.claveIdempotencia), ['err']);

    // Error de red en el primer intento: la clave se conserva para el reintento.
    const intentos = [];
    const falla = await core.sincronizarCola({
      cola: [itemBase({ claveIdempotencia: 'reintento', payload: { claveIdempotencia: 'reintento' } })],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        intentos.push(JSON.parse(solicitud.data).claveIdempotencia);
        throw new Error('timeout');
      }
    });
    assert.equal(falla.detenidoPorRed, true);
    const exito = await core.sincronizarCola({
      cola: falla.cola,
      ...CONTEXTO,
      transporte: async (solicitud) => {
        intentos.push(JSON.parse(solicitud.data).claveIdempotencia);
        return { status: 200, response: { success: true } };
      }
    });
    assert.equal(exito.exitosos, 1);
    assert.deepEqual(intentos, ['reintento', 'reintento']);
    assert.deepEqual(exito.cola, []);

    // Reintento manual: marcar pendiente conserva payload/clave y luego elimina.
    const reintentado = core.marcarItemPendiente([originalError], 'err');
    const final = await core.sincronizarCola({
      cola: reintentado.cola,
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud);
        return { status: 200, response: { success: true } };
      }
    });
    assert.equal(final.exitosos, 1);
    assert.deepEqual(final.cola, []);

    // No se agrega dos veces la misma clave a la cola.
    const agregado1 = core.agregarItemCola([], itemBase({ claveIdempotencia: 'unica' }));
    const agregado2 = core.agregarItemCola(agregado1.cola, itemBase({ claveIdempotencia: 'unica' }));
    assert.equal(agregado1.agregado, true);
    assert.equal(agregado2.agregado, false);
    assert.equal(agregado2.cola.length, 1);
    await flush();
  });
});

describe('consumo de stock en datos específicos offline', () => {
  it('conserva idProductoStock, cantidadProductoStock e idDepositoStock al normalizar y armar payloads', () => {
    const de = core.normalizarDatosEspecificos({
      idProductoStock: '7',
      cantidadProductoStock: '12.5',
      idDepositoStock: 3
    });
    assert.equal(de.idProductoStock, 7);
    assert.equal(de.cantidadProductoStock, 12.5);
    assert.equal(de.idDepositoStock, 3);
    assert.equal(core.normalizarDatosEspecificos({ idProductoStock: 0 }).idProductoStock, null);

    for (const [tipo, extra] of [
      ['siembra', { idCultivo: 7 }],
      ['pulverizacion', {}],
      ['fertilizacion', {}]
    ]) {
      const conStock = core.construirPayloadOperacion(
        tipo,
        {
          fecha: '2026-12-22',
          idLote: 10,
          ...extra,
          idProductoStock: 7,
          cantidadProductoStock: 12.5,
          idDepositoStock: 3
        },
        'clave-stock',
        bootstrapBase()
      );
      assert.equal(conStock.valido, true, tipo);
      assert.equal(conStock.payload.datosEspecificos.idProductoStock, 7);
      assert.equal(conStock.payload.datosEspecificos.cantidadProductoStock, 12.5);
      assert.equal(conStock.payload.datosEspecificos.idDepositoStock, 3);

      const sinStock = core.construirPayloadOperacion(
        tipo,
        { fecha: '2026-12-22', idLote: 10, ...extra },
        'clave-sin-stock',
        bootstrapBase()
      );
      assert.equal(sinStock.valido, true, tipo);
      assert.equal('idProductoStock' in sinStock.payload.datosEspecificos, false);
      assert.equal('cantidadProductoStock' in sinStock.payload.datosEspecificos, false);
      assert.equal('idDepositoStock' in sinStock.payload.datosEspecificos, false);

      const invalido = core.normalizarFormulario(tipo, {
        fecha: '2026-12-22',
        idLote: 10,
        ...extra,
        idProductoStock: 'x',
        cantidadProductoStock: -1,
        idDepositoStock: 0
      });
      assert.equal(invalido.valido, false, tipo);
      assert.equal(invalido.errores.includes('El producto de stock es inválido.'), true);
      assert.equal(invalido.errores.includes('La cantidad de producto de stock no puede ser negativo.'), true);
      assert.equal(invalido.errores.includes('El depósito de stock es inválido.'), true);
    }
  });
});

describe('guardas estáticas de la vista y scripts', () => {
  test('la vista es standalone (Layout = null) y sin datos de usuario ni antiforgery', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Carga offline"/);
    assert.match(fuenteVista, /Layout\s*=\s*null\s*;/);
    assert.doesNotMatch(fuenteVista, /@section\s+Scripts/);
    assert.doesNotMatch(fuenteVista, /@Html\.AntiForgeryToken|AntiForgeryToken\(/);
    assert.doesNotMatch(fuenteVista, /@User\b|User\.Identity|asp-antiforgery|asp-controller|asp-action/);
    assert.doesNotMatch(fuenteVista, /_Layout|\/js\/site\.js|\/js\/layout\.js/);
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/offline-core\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/offline\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(fuenteVista, /<script\s+src="~\/lib\/jquery\/4\.1\.0\/jquery\.min\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/sw-register\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /<link href="~\/lib\/bootstrap\/5\.3\.9\/bootstrap\.min\.css"\s+rel="stylesheet"\s+asp-append-version="true"/);
    assert.match(fuenteVista, /<link rel="stylesheet" href="~\/css\/offline\.css"\s+asp-append-version="true"/);
    for (const id of [
      'offlineEstadoConexion',
      'offlineContadorPendientes',
      'offlineAlerta',
      'offlineSinDatos',
      'offlineFormCard',
      'formOfflineOperacion',
      'offlineTipoOperacion',
      'offlineFecha',
      'offlineLote',
      'offlineCultivo',
      'offlineGasto',
      'offlineCosto',
      'offlineEsDolar',
      'offlineObservacion',
      'btnOfflineGps',
      'offlineGpsEstado',
      'btnOfflineEncolar',
      'btnOfflineSincronizar',
      'btnOfflineLimpiar',
      'offlineColaBody',
      'offlineUnidadSuperficie',
      'offlineUnidadSuperficieId',
      'offlineUnidadDensidad',
      'offlineUnidadDensidadId',
      'offlineUnidadVolumen',
      'offlineUnidadVolumenId',
      'offlineUnidadDosisPulv',
      'offlineUnidadDosisFert',
      'offlineUnidadDosisPulverizacionId',
      'offlineUnidadDosisFertilizacionId',
      'offlineUnidadCantidad',
      'offlineUnidadCantidadId',
      'offlineUnidadRendimiento',
      'offlineUnidadRendimientoId',
      'offlineUnidadSuperficieCosechada',
      'offlineUnidadSuperficieCosechadaId'
    ]) {
      assert.match(fuenteVista, new RegExp(`id="${id}"`), `falta id="${id}"`);
    }
    assert.ok(fs.existsSync(RUTA_CORE));
    assert.ok(fs.existsSync(RUTA_JS));
    assert.ok(fs.existsSync(path.join(RAIZ_WEB, 'wwwroot', 'css', 'offline.css')));
  });

  test('la vista es compatible con CSP: sin scripts inline, on*, style tags ni CDN', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVista, /\bonclick\s*=|\bonchange\s*=|\bonsubmit\s*=/i);
  });

  test('offline.js usa $.ajax, IndexedDB/localStorage, GPS, CSRF en memoria y helpers propios', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken/);
    assert.doesNotMatch(fuenteJs, /window\.(?:mostrarConfirmacion|mostrarError|mostrarExito|mostrarLoading|mostrarInfo|cerrarAlertas)\b/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);

    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /\/Offline\/Datos/);
    assert.match(fuenteJs, /window\.indexedDB/);
    assert.match(fuenteJs, /window\.localStorage/);
    assert.match(fuenteJs, /navigator\.geolocation|nav\.geolocation/);
    assert.match(fuenteJs, /window\.confirm\(/);
    assert.match(fuenteJs, /window\.OfflineCore/);
    assert.match(fuenteJs, /headers:\s*solicitud\.headers/);
    assert.match(fuenteJs, /tokenCsrf:\s*csrfTokenActual/);
    assert.match(fuenteJs, /csrfTokenActual\s*=\s*proceso\.csrfToken/);
    assert.match(fuenteJs, /\.text\(/);
    assert.match(fuenteJs, /poblarSelect\(/);
    assert.match(fuenteJs, /poblarUnidades\(/);
    assert.match(fuenteJs, /addEventListener\('storage'/);
    assert.match(fuenteJs, /\.attr\('value'/);
  });

  test('offline-core.js es puro y usa el header CSRF + endpoints correctos', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCore, /\.html\s*\(/);
    assert.doesNotMatch(fuenteCore, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCore, /\bdocument\./);
    assert.doesNotMatch(fuenteCore, /\bwindow\./);
    assert.doesNotMatch(fuenteCore, /jQuery\s*\(|\$\(/);
    assert.doesNotMatch(fuenteCore, /RequestVerificationToken/);
    assert.doesNotMatch(fuenteCore, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.match(fuenteCore, /'X-CSRF-TOKEN'/);
    assert.match(fuenteCore, /'\/Actividad\/CrearLabor'/);
    assert.match(fuenteCore, /'\/Gasto\/Create'/);
    assert.match(fuenteCore, /crypto/);
    assert.match(fuenteCore, /randomUUID/);
    assert.match(fuenteCore, /America\/Argentina\/Buenos_Aires/);
    assert.match(fuenteCore, /idCampania/);
    assert.match(fuenteCore, /csrfToken/);
    assert.match(fuenteCore, /unidades/);
  });
});
