'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA_CORE = path.resolve(
  __dirname,
  '..',
  '..',
  'AgroForm.Web',
  'wwwroot',
  'js',
  'notificaciones-core.js'
);
const FUNCIONES_CORE = [
  'construirPayloadConfirmacion',
  'formatearFechaCorta',
  'normalizarMilimetros',
  'textoBadge',
  'validarItemsConfirmacion'
];

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');

function normalizarConRedondeoSimulado(redondeo, valor) {
  const contexto = vm.createContext({
    window: {},
    Math: { round: () => redondeo }
  });
  vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });
  return contexto.window.NotificacionesLluviaCore.normalizarMilimetros(valor);
}

describe('export UMD', () => {
  it('require devuelve las cinco funciones públicas', () => {
    assert.deepEqual(Object.keys(core).sort(), FUNCIONES_CORE);
    for (const nombre of FUNCIONES_CORE) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.NotificacionesLluviaCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.equal(typeof ventana.NotificacionesLluviaCore, 'object');
    assert.deepEqual(Object.keys(ventana.NotificacionesLluviaCore).sort(), FUNCIONES_CORE);
  });

  it('exporta por module.exports aunque no haya root donde adjuntar la API', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ window: null, module: modulo });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), FUNCIONES_CORE);
  });

  it('exporta por module.exports cuando no existen ni window ni globalThis', () => {
    const modulo = { exports: {} };
    const contexto = vm.createContext({ module: modulo });
    // En un realm normal globalThis siempre existe; se sombrea para cubrir la
    // rama defensiva que usa null como root.
    vm.runInContext('const globalThis = undefined;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), FUNCIONES_CORE);
  });
});

describe('normalizarMilimetros', () => {
  it('acepta números y strings en rango y redondea a un decimal', () => {
    const casos = [
      [0.1, 0.1],
      [999.9, 999.9],
      [25, 25],
      [12.34, 12.3],
      [12.36, 12.4],
      [1.04, 1],
      [1.05, 1.1],
      [1.15, 1.2],
      [1.25, 1.3],
      [2.05, 2.1],
      [2.35, 2.4],
      [0.15, 0.2],
      [999.85, 999.9],
      [999.89, 999.9],
      ['1.05', 1.1],
      ['2.34', 2.3],
      [' 12.36 ', 12.4],
      ['0.15', 0.2],
      [' 0.1 ', 0.1],
      ['999.9', 999.9]
    ];

    for (const [entrada, esperado] of casos) {
      assert.equal(
        core.normalizarMilimetros(entrada),
        esperado,
        `entrada: ${String(entrada)}`
      );
    }
  });

  it('rechaza números fuera de rango o no finitos', () => {
    const invalidos = [
      0.05,
      0.099,
      0,
      -0.1,
      -1.05,
      999.91,
      1000,
      NaN,
      Infinity,
      -Infinity,
      Number.NEGATIVE_INFINITY,
      Number.POSITIVE_INFINITY
    ];

    for (const entrada of invalidos) {
      assert.equal(
        core.normalizarMilimetros(entrada),
        null,
        `entrada: ${String(entrada)}`
      );
    }
  });

  it('rechaza strings vacíos, con coma decimal o no numéricos', () => {
    const invalidos = [
      '',
      '   ',
      '1,5',
      '0,1',
      'abc',
      'NaN',
      'Infinity',
      '-Infinity',
      '-0.1',
      '0',
      '0.0',
      '0.05',
      '0.099',
      '999.91',
      '1000'
    ];

    for (const entrada of invalidos) {
      assert.equal(
        core.normalizarMilimetros(entrada),
        null,
        `entrada: ${JSON.stringify(entrada)}`
      );
    }
  });

  it('rechaza null, undefined y tipos no soportados', () => {
    const invalidos = [null, undefined, true, false, {}, [], () => 1, Symbol('x'), new Number(2)];

    for (const entrada of invalidos) {
      assert.equal(core.normalizarMilimetros(entrada), null);
    }
  });

  it('rechaza un resultado de redondeo no finito o fuera de rango (guardia defensiva)', () => {
    assert.equal(normalizarConRedondeoSimulado(Infinity, 5), null);
    assert.equal(normalizarConRedondeoSimulado(0, 5), null);
    assert.equal(normalizarConRedondeoSimulado(10000, 5), null);
  });
});

describe('validarItemsConfirmacion', () => {
  it('rechaza entradas que no son arreglo o están vacías', () => {
    const entradas = [undefined, null, 'items', {}, 123, []];
    const esperado = {
      valido: false,
      errores: ['Debe incluir al menos un registro de lluvia para confirmar.'],
      items: []
    };

    for (const entrada of entradas) {
      assert.deepEqual(core.validarItemsConfirmacion(entrada), esperado);
    }
  });

  it('normaliza items válidos, ignora propiedades extra y no muta la entrada', () => {
    const original = [
      Object.freeze({
        idRegistroClima: ' 7 ',
        milimetros: ' 2.34 ',
        huboGranizo: false,
        campoNombre: 'Lote 1'
      }),
      Object.freeze({
        idRegistroClima: 8,
        milimetros: 999.9,
        huboGranizo: true
      })
    ];
    const copiaAntes = JSON.parse(JSON.stringify(original));
    const resultado = core.validarItemsConfirmacion(Object.freeze(original));

    assert.deepEqual(resultado, {
      valido: true,
      errores: [],
      items: [
        { idRegistroClima: 7, milimetros: 2.3, huboGranizo: false },
        { idRegistroClima: 8, milimetros: 999.9, huboGranizo: true }
      ]
    });
    assert.deepEqual(JSON.parse(JSON.stringify(original)), copiaAntes);
    assert.deepEqual(Object.keys(resultado.items[0]), [
      'idRegistroClima',
      'milimetros',
      'huboGranizo'
    ]);
  });

  it('acumula errores en orden, marca filas inválidas y conserva las válidas normalizadas', () => {
    const items = [
      { idRegistroClima: '1', milimetros: '2.34', huboGranizo: false },
      null,
      'no es un objeto',
      [],
      { idRegistroClima: 0, milimetros: 1.5, huboGranizo: true },
      { idRegistroClima: 2, milimetros: '1,5', huboGranizo: true },
      { idRegistroClima: 3, milimetros: 2, huboGranizo: 'si' },
      { idRegistroClima: 'x', milimetros: 0, huboGranizo: 0 },
      { idRegistroClima: 4, milimetros: 3, huboGranizo: true }
    ];

    const resultado = core.validarItemsConfirmacion(items);

    assert.deepEqual(resultado, {
      valido: false,
      errores: [
        'El registro de la fila 2 es inválido.',
        'El registro de la fila 3 es inválido.',
        'El registro de la fila 4 es inválido.',
        'El identificador del registro de la fila 5 es inválido.',
        'La lluvia de la fila 6 debe ser un número entre 0.1 y 999.9 mm.',
        'El valor de granizo de la fila 7 debe ser verdadero o falso.',
        'El identificador del registro de la fila 8 es inválido.',
        'La lluvia de la fila 8 debe ser un número entre 0.1 y 999.9 mm.',
        'El valor de granizo de la fila 8 debe ser verdadero o falso.'
      ],
      items: [
        { idRegistroClima: 1, milimetros: 2.3, huboGranizo: false },
        { idRegistroClima: 4, milimetros: 3, huboGranizo: true }
      ]
    });
  });

  it('marca identificadores de registro inválidos con distintos formatos', () => {
    const ids = [
      undefined,
      null,
      '',
      'abc',
      '0',
      '000',
      '1.5',
      '-1',
      0,
      -1,
      1.5,
      NaN,
      Infinity,
      '9'.repeat(400)
    ];
    const items = ids.map((id) => ({
      idRegistroClima: id,
      milimetros: 1,
      huboGranizo: false
    }));

    const resultado = core.validarItemsConfirmacion(items);

    assert.equal(resultado.valido, false);
    assert.equal(resultado.items.length, 0);
    assert.deepEqual(
      resultado.errores,
      ids.map((_, indice) => `El identificador del registro de la fila ${indice + 1} es inválido.`)
    );
  });
});

describe('construirPayloadConfirmacion', () => {
  it('arma el payload exacto con id e items normalizados', () => {
    const items = Object.freeze([
      Object.freeze({
        idRegistroClima: ' 11 ',
        milimetros: '2.34',
        huboGranizo: false,
        extra: 'ignorar'
      }),
      Object.freeze({
        idRegistroClima: 12,
        milimetros: 0.1,
        huboGranizo: true
      })
    ]);

    const resultado = core.construirPayloadConfirmacion(' 42 ', items);

    assert.deepEqual(resultado, {
      valido: true,
      payload: {
        idNotificacion: 42,
        items: [
          { idRegistroClima: 11, milimetros: 2.3, huboGranizo: false },
          { idRegistroClima: 12, milimetros: 0.1, huboGranizo: true }
        ]
      },
      errores: []
    });
  });

  it('rechaza un idNotificacion inválido y devuelve payload null', () => {
    const ids = [
      undefined,
      null,
      '',
      '  ',
      'abc',
      '0',
      '000',
      '1.5',
      '-1',
      0,
      -1,
      1.5,
      NaN,
      Infinity,
      -Infinity,
      true,
      {},
      [],
      '9'.repeat(400)
    ];

    for (const id of ids) {
      assert.deepEqual(
        core.construirPayloadConfirmacion(id, [
          { idRegistroClima: 1, milimetros: 1, huboGranizo: false }
        ]),
        {
          valido: false,
          payload: null,
          errores: ['El identificador del aviso es inválido.']
        },
        `id: ${String(id)}`
      );
    }
  });

  it('rechaza items inválidos o vacíos y conserva los errores de validación', () => {
    const casos = [
      {
        items: [],
        esperado: {
          valido: false,
          payload: null,
          errores: ['Debe incluir al menos un registro de lluvia para confirmar.']
        }
      },
      {
        items: null,
        esperado: {
          valido: false,
          payload: null,
          errores: ['Debe incluir al menos un registro de lluvia para confirmar.']
        }
      },
      {
        items: [{ idRegistroClima: 1, milimetros: '1,5', huboGranizo: false }],
        esperado: {
          valido: false,
          payload: null,
          errores: ['La lluvia de la fila 1 debe ser un número entre 0.1 y 999.9 mm.']
        }
      }
    ];

    for (const caso of casos) {
      assert.deepEqual(core.construirPayloadConfirmacion(5, caso.items), caso.esperado);
    }
  });

  it('acumula el error del aviso y los errores de items', () => {
    const resultado = core.construirPayloadConfirmacion(0, [
      null,
      { idRegistroClima: 1, milimetros: '1,2', huboGranizo: 'no' }
    ]);

    assert.deepEqual(resultado, {
      valido: false,
      payload: null,
      errores: [
        'El identificador del aviso es inválido.',
        'El registro de la fila 1 es inválido.',
        'La lluvia de la fila 2 debe ser un número entre 0.1 y 999.9 mm.',
        'El valor de granizo de la fila 2 debe ser verdadero o falso.'
      ]
    });
  });
});

describe('formatearFechaCorta', () => {
  it('devuelve cadena vacía para null, undefined, string vacío o solo espacios', () => {
    for (const entrada of [null, undefined, '', '   ']) {
      assert.equal(core.formatearFechaCorta(entrada), '');
    }
  });

  it('formatea un Date válido con componentes locales y ceros a la izquierda', () => {
    assert.equal(core.formatearFechaCorta(new Date(2026, 0, 5, 23, 59, 59)), '05/01/2026');
    assert.equal(core.formatearFechaCorta(new Date(2026, 11, 31, 0, 0, 0)), '31/12/2026');
    const cercaDeMedianoche = new Date(2026, 0, 15, 23, 30, 0);
    assert.equal(core.formatearFechaCorta(cercaDeMedianoche), '15/01/2026');
  });

  it('devuelve cadena vacía para un Date inválido', () => {
    assert.equal(core.formatearFechaCorta(new Date(NaN)), '');
    assert.equal(core.formatearFechaCorta(new Date('no-es-fecha')), '');
  });

  it('formatea ISO yyyy-MM-dd y strings con hora tomando la fecha inicial', () => {
    assert.equal(core.formatearFechaCorta('2026-12-21'), '21/12/2026');
    assert.equal(core.formatearFechaCorta('  2026-12-21  '), '21/12/2026');
    assert.equal(core.formatearFechaCorta('2026-03-05T23:59:59Z'), '05/03/2026');
    assert.equal(core.formatearFechaCorta('2026-01-15T23:30:00-03:00'), '15/01/2026');
    assert.equal(core.formatearFechaCorta('2026-01-15T02:30:00Z'), '15/01/2026');
  });

  it('conserva un string dd/MM/yyyy ya formateado y recorta espacios', () => {
    assert.equal(core.formatearFechaCorta('21/12/2026'), '21/12/2026');
    assert.equal(core.formatearFechaCorta(' 21/12/2026 '), '21/12/2026');
  });

  it('usa el fallback Date para strings que no matchean los formatos conocidos', () => {
    assert.equal(core.formatearFechaCorta('2026/12/21'), '21/12/2026');
    assert.equal(core.formatearFechaCorta('December 21, 2026'), '21/12/2026');
  });

  it('devuelve cadena vacía para strings y tipos inválidos', () => {
    for (const entrada of ['no-es-fecha', 20261221, true, false, {}, [], () => {}]) {
      assert.equal(core.formatearFechaCorta(entrada), '');
    }
  });

  it('no corre el día por UTC para fechas locales ni para yyyy-MM-dd', () => {
    // En zonas UTC-3 (America/Argentina/Buenos_Aires), las 23:30 locales del 15
    // ya son el día 16 en UTC. La fecha debe seguir siendo 15.
    const fechaLocal = new Date(2026, 0, 15, 23, 30, 0);

    if (fechaLocal.getTimezoneOffset() > 0) {
      assert.notEqual(fechaLocal.toISOString().slice(0, 10), '2026-01-15');
    }

    assert.equal(core.formatearFechaCorta(fechaLocal), '15/01/2026');
    assert.equal(core.formatearFechaCorta('2026-01-15'), '15/01/2026');
  });
});

describe('textoBadge', () => {
  it('devuelve cadena vacía para valores <= 0 o no finitos', () => {
    const casos = [
      undefined,
      null,
      '',
      '   ',
      'abc',
      0,
      -0,
      -1,
      -5,
      0.5,
      0.999,
      '0',
      '-3',
      '0.5',
      NaN,
      Infinity,
      -Infinity
    ];

    for (const entrada of casos) {
      assert.equal(core.textoBadge(entrada), '', `entrada: ${String(entrada)}`);
    }
  });

  it('muestra el número para 1..9 y 9+ para más de 9', () => {
    const casos = [
      [1, '1'],
      [2, '2'],
      [5, '5'],
      [9, '9'],
      ['7', '7'],
      [1.9, '1'],
      [5.9, '5'],
      [9.9, '9'],
      [10, '9+'],
      [11, '9+'],
      [99, '9+'],
      ['10', '9+'],
      [10.1, '9+']
    ];

    for (const [entrada, esperado] of casos) {
      assert.equal(core.textoBadge(entrada), esperado, `entrada: ${String(entrada)}`);
    }
  });
});
