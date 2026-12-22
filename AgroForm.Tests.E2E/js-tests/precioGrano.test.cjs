'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'precioGrano-core.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'PrecioGrano', 'Index.cshtml');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'precioGrano.js');

const FUNCIONES_CORE = [
  'construirPayloadPrecio',
  'construirSolicitudEliminar',
  'construirSolicitudGuardado',
  'formatearARS',
  'formatearFechaVigencia',
  'formatearMonto',
  'formatearUSD',
  'normalizarPrecio',
  'validarFormularioPrecio'
];

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');

describe('export UMD', () => {
  it('require devuelve las funciones públicas', () => {
    assert.deepEqual(Object.keys(core).sort(), FUNCIONES_CORE);
    for (const nombre of FUNCIONES_CORE) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.PrecioGranoCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.equal(typeof ventana.PrecioGranoCore, 'object');
    assert.deepEqual(Object.keys(ventana.PrecioGranoCore).sort(), FUNCIONES_CORE);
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
    vm.runInContext('const globalThis = undefined;', contexto);
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.deepEqual(Object.keys(modulo.exports).sort(), FUNCIONES_CORE);
  });
});

describe('normalizarPrecio', () => {
  it('acepta números y strings positivos y redondea a dos decimales', () => {
    const casos = [
      [1, 1],
      [250, 250],
      [250.5, 250.5],
      [123.456, 123.46],
      [0.005, 0.01],
      [0.01, 0.01],
      [999999999.99, 999999999.99],
      [' 250 ', 250],
      ['250,5', 250.5],
      ['0.01', 0.01],
      ['999999999.99', 999999999.99]
    ];

    for (const [entrada, esperado] of casos) {
      assert.equal(core.normalizarPrecio(entrada), esperado, `entrada: ${String(entrada)}`);
    }
  });

  it('rechaza números no positivos, no finitos, fuera de rango o que redondean a cero', () => {
    const invalidos = [
      0,
      -1,
      -0.01,
      NaN,
      Infinity,
      -Infinity,
      1000000000,
      0.004,
      0.001
    ];

    for (const entrada of invalidos) {
      assert.equal(core.normalizarPrecio(entrada), null, `entrada: ${String(entrada)}`);
    }
  });

  it('rechaza strings vacíos, con formato inválido o separadores mezclados', () => {
    const invalidos = ['', '   ', 'abc', '0', '-1', '1,2,3', '1.2.3', '1,234.56', '0,004'];

    for (const entrada of invalidos) {
      assert.equal(core.normalizarPrecio(entrada), null, `entrada: ${JSON.stringify(entrada)}`);
    }
  });

  it('rechaza tipos no soportados', () => {
    for (const entrada of [null, undefined, true, false, {}, [], new Number(2), () => 1, Symbol('x')]) {
      assert.equal(core.normalizarPrecio(entrada), null);
    }
  });
});

describe('validarFormularioPrecio', () => {
  const datosValidos = {
    id: 0,
    idCultivo: 2,
    precioTonelada: '250,5',
    esDolar: true,
    fechaVigencia: '2026-12-22'
  };

  it('rechaza entradas que no son objetos', () => {
    const esperado = {
      valido: false,
      id: null,
      idCultivo: null,
      precioTonelada: null,
      esDolar: false,
      fechaVigencia: null,
      errores: ['Los datos del precio de grano son inválidos.']
    };

    for (const entrada of [null, undefined, [], 'texto', 123, true]) {
      assert.deepEqual(core.validarFormularioPrecio(entrada), esperado);
    }
  });

  it('valida y normaliza un formulario correcto', () => {
    assert.deepEqual(core.validarFormularioPrecio(datosValidos), {
      valido: true,
      id: 0,
      idCultivo: 2,
      precioTonelada: 250.5,
      esDolar: true,
      fechaVigencia: '2026-12-22',
      errores: []
    });

    assert.deepEqual(
      core.validarFormularioPrecio({
        id: ' 5 ',
        idCultivo: '2',
        precioTonelada: 100,
        esDolar: false,
        fechaVigencia: ' 2026-01-05 '
      }),
      {
        valido: true,
        id: 5,
        idCultivo: 2,
        precioTonelada: 100,
        esDolar: false,
        fechaVigencia: '2026-01-05',
        errores: []
      }
    );
  });

  it('trata id ausente, null o cero como alta', () => {
    for (const id of [undefined, null, 0, '0', ' 0 ', '']) {
      const datos = { ...datosValidos };
      if (id === undefined) {
        delete datos.id;
      } else {
        datos.id = id;
      }

      const resultado = core.validarFormularioPrecio(datos);

      if (id === '') {
        assert.equal(resultado.valido, false);
        assert.deepEqual(resultado.errores, ['El identificador del precio de grano es inválido.']);
      } else {
        assert.equal(resultado.valido, true);
        assert.equal(resultado.id, 0);
      }
    }
  });

  it('acumula todos los errores en orden y conserva los valores parseados', () => {
    const resultado = core.validarFormularioPrecio({
      id: -1,
      idCultivo: 'abc',
      precioTonelada: '0',
      esDolar: 'true',
      fechaVigencia: '2026-02-30'
    });

    assert.deepEqual(resultado, {
      valido: false,
      id: null,
      idCultivo: null,
      precioTonelada: null,
      esDolar: false,
      fechaVigencia: null,
      errores: [
        'El identificador del precio de grano es inválido.',
        'Seleccioná un cultivo válido.',
        'Ingresá un precio por tonelada mayor a cero (hasta 2 decimales).',
        'Ingresá una fecha de vigencia válida.',
        'Indicá si el precio está en dólares o en pesos.'
      ]
    });
  });

  it('acepta idCultivo numérico positivo y rechaza ids inválidos', () => {
    assert.equal(core.validarFormularioPrecio({ ...datosValidos, idCultivo: 7 }).idCultivo, 7);
    assert.equal(core.validarFormularioPrecio({ ...datosValidos, idCultivo: '7' }).idCultivo, 7);

    const idsInvalidos = [
      0, '0', -1, 1.5, '1.5', '00', '', ' ', 'abc', '9007199254740993',
      9007199254740993, NaN, Infinity, null, undefined, true, {}, []
    ];
    for (const idCultivo of idsInvalidos) {
      const resultado = core.validarFormularioPrecio({ ...datosValidos, idCultivo });
      assert.equal(resultado.valido, false, `idCultivo inválido: ${String(idCultivo)}`);
      assert.ok(resultado.errores.includes('Seleccioná un cultivo válido.'));
    }
  });

  it('rechaza id de edición inválido y acepta enteros positivos', () => {
    assert.equal(core.validarFormularioPrecio({ ...datosValidos, id: '12' }).id, 12);

    const idsInvalidos = [-1, 1.5, '1.5', '-1', '00', 'abc', '9007199254740993', 9007199254740993, NaN, Infinity, true, {}, []];
    for (const id of idsInvalidos) {
      const resultado = core.validarFormularioPrecio({ ...datosValidos, id });
      assert.equal(resultado.valido, false, `id inválido: ${String(id)}`);
      assert.ok(resultado.errores.includes('El identificador del precio de grano es inválido.'));
    }
  });

  it('valida fechas de vigencia reales y descarta fechas imposibles o formatos raros', () => {
    const fechasValidas = ['2026-12-22', ' 2026-01-05 ', '2000-02-29'];
    for (const fechaVigencia of fechasValidas) {
      assert.equal(core.validarFormularioPrecio({ ...datosValidos, fechaVigencia }).valido, true);
    }

    const fechasInvalidas = ['', '   ', '2026-02-30', '2026-13-01', '2026-00-10', '22/12/2026', '2026-2-3', '2026-12-22T00:00:00', 20261222, null, undefined];
    for (const fechaVigencia of fechasInvalidas) {
      const resultado = core.validarFormularioPrecio({ ...datosValidos, fechaVigencia });
      assert.equal(resultado.valido, false, `fecha inválida: ${String(fechaVigencia)}`);
      assert.ok(resultado.errores.includes('Ingresá una fecha de vigencia válida.'));
    }
  });

  it('exige esDolar booleano', () => {
    for (const esDolar of [undefined, null, 'true', 1, 0, 'false']) {
      const resultado = core.validarFormularioPrecio({ ...datosValidos, esDolar });
      assert.equal(resultado.valido, false);
      assert.ok(resultado.errores.includes('Indicá si el precio está en dólares o en pesos.'));
    }
  });
});

describe('construirPayloadPrecio', () => {
  it('arma un payload solo con los campos esperados y sin datos de tenant', () => {
    const resultado = core.construirPayloadPrecio({
      id: '7',
      idCultivo: '2',
      precioTonelada: '1234,56',
      esDolar: false,
      fechaVigencia: '2026-12-22',
      idCampania: 99,
      idLicencia: 77,
      registrationUser: 'atacante'
    });

    assert.deepEqual(resultado, {
      valido: true,
      errores: [],
      payload: {
        id: 7,
        idCultivo: 2,
        precioTonelada: 1234.56,
        esDolar: false,
        fechaVigencia: '2026-12-22'
      }
    });
    assert.deepEqual(Object.keys(resultado.payload), [
      'id',
      'idCultivo',
      'precioTonelada',
      'esDolar',
      'fechaVigencia'
    ]);
  });

  it('devuelve payload null y los errores cuando el formulario es inválido', () => {
    const resultado = core.construirPayloadPrecio({
      id: -1,
      idCultivo: 0,
      precioTonelada: '',
      esDolar: true,
      fechaVigencia: ''
    });

    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.equal(resultado.errores.length, 4);
  });
});

describe('construirSolicitudGuardado', () => {
  const datos = {
    id: 0,
    idCultivo: 2,
    precioTonelada: '250,5',
    esDolar: true,
    fechaVigencia: '2026-12-22'
  };

  it('arma POST /PrecioGrano/Create con JSON y header X-CSRF-TOKEN', () => {
    const resultado = core.construirSolicitudGuardado(datos, '  token-123  ');

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/PrecioGrano/Create');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.contentType, 'application/json');
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(resultado.solicitud.data), {
      id: 0,
      idCultivo: 2,
      precioTonelada: 250.5,
      esDolar: true,
      fechaVigencia: '2026-12-22'
    });
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-123' });
    assert.equal(resultado.solicitud.headers.RequestVerificationToken, undefined);
  });

  it('arma PUT /PrecioGrano/Update cuando hay id', () => {
    const resultado = core.construirSolicitudGuardado({ ...datos, id: '9' }, 'token');

    assert.equal(resultado.solicitud.url, '/PrecioGrano/Update');
    assert.equal(resultado.solicitud.type, 'PUT');
    assert.equal(JSON.parse(resultado.solicitud.data).id, 9);
  });

  it('omite el header CSRF si el token falta, está vacío o no es string', () => {
    for (const token of [undefined, null, '', '   ', 123, {}, false]) {
      const resultado = core.construirSolicitudGuardado(datos, token);
      assert.equal(resultado.valido, true);
      assert.deepEqual(resultado.solicitud.headers, {});
    }
  });

  it('devuelve solicitud null si el formulario es inválido', () => {
    const resultado = core.construirSolicitudGuardado({ ...datos, precioTonelada: -1 }, 'token');

    assert.equal(resultado.valido, false);
    assert.equal(resultado.solicitud, null);
    assert.deepEqual(resultado.errores, [
      'Ingresá un precio por tonelada mayor a cero (hasta 2 decimales).'
    ]);
  });
});

describe('construirSolicitudEliminar', () => {
  it('arma DELETE /PrecioGrano/Delete/{id} con header X-CSRF-TOKEN', () => {
    for (const id of [5, '5', ' 5 ']) {
      const resultado = core.construirSolicitudEliminar(id, ' token ');

      assert.equal(resultado.valido, true);
      assert.deepEqual(resultado.errores, []);
      assert.equal(resultado.solicitud.url, '/PrecioGrano/Delete/5');
      assert.equal(resultado.solicitud.type, 'DELETE');
      assert.equal(resultado.solicitud.dataType, 'json');
      assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });
    }
  });

  it('omite el header CSRF si el token falta o está vacío', () => {
    for (const token of [undefined, null, '', '   ', 12]) {
      const resultado = core.construirSolicitudEliminar(5, token);
      assert.deepEqual(resultado.solicitud.headers, {});
    }
  });

  it('rechaza identificadores inválidos', () => {
    const invalidos = [0, '0', -1, 1.5, '1.5', 'abc', '1/../2', '9007199254740993', null, undefined, {}, [], true];

    for (const id of invalidos) {
      assert.deepEqual(core.construirSolicitudEliminar(id, 'token'), {
        valido: false,
        solicitud: null,
        errores: ['El identificador del precio de grano es inválido.']
      });
    }
  });
});

describe('formateo ARS/USD', () => {
  it('formatearMonto usa punto de miles y coma decimal', () => {
    const casos = [
      [0, '0,00'],
      [1234.5, '1.234,50'],
      [1234567.891, '1.234.567,89'],
      [-1234.5, '-1.234,50'],
      [-0.001, '0,00'],
      ['1234,5', '1.234,50'],
      [' 12.3 ', '12,30']
    ];

    for (const [entrada, esperado] of casos) {
      assert.equal(core.formatearMonto(entrada), esperado, `entrada: ${String(entrada)}`);
    }
  });

  it('formatearMonto devuelve guion para valores vacíos o inválidos', () => {
    const invalidos = ['', '   ', 'abc', null, undefined, true, {}, [], NaN, Infinity, -Infinity];

    for (const entrada of invalidos) {
      assert.equal(core.formatearMonto(entrada), '-', `entrada: ${String(entrada)}`);
    }
  });

  it('formatearARS y formatearUSD agregan prefijo y conservan el guion', () => {
    assert.equal(core.formatearARS(1234.5), '$ 1.234,50');
    assert.equal(core.formatearARS(0), '$ 0,00');
    assert.equal(core.formatearARS(null), '-');
    assert.equal(core.formatearARS('invalido'), '-');

    assert.equal(core.formatearUSD(1234.5), 'US$ 1.234,50');
    assert.equal(core.formatearUSD(0), 'US$ 0,00');
    assert.equal(core.formatearUSD(null), '-');
    assert.equal(core.formatearUSD('invalido'), '-');
  });
});

describe('formatearFechaVigencia', () => {
  it('formatea yyyy-MM-dd como dd/MM/yyyy', () => {
    assert.equal(core.formatearFechaVigencia('2026-12-22'), '22/12/2026');
    assert.equal(core.formatearFechaVigencia(' 2026-01-05 '), '05/01/2026');
  });

  it('devuelve cadena vacía para fechas inválidas', () => {
    for (const entrada of ['', '2026-02-30', '22/12/2026', '2026-12-22T00:00:00', null, undefined, 20261222]) {
      assert.equal(core.formatearFechaVigencia(entrada), '');
    }
  });
});

describe('guardas estáticas de la vista y scripts', () => {
  it('la vista usa el layout existente, sección Scripts y scripts versionados', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Precios de grano"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/precioGrano-core\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/views\/precioGrano\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
  });

  it('la vista es compatible con CSP: sin scripts inline, on* ni CDN', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  it('el script de vista usa $.ajax, Bootstrap 5 y escapeHtml sin fetch ni innerHTML', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /bootstrap\.Modal\.getOrCreateInstance/);
    assert.match(fuenteJs, /escapeHtml\(data\)/);
    assert.match(fuenteJs, /mostrarConfirmacion\(/);
    assert.match(fuenteJs, /mostrarExito\(/);
    assert.match(fuenteJs, /mostrarError\(/);
  });

  it('el core no usa fetch ni APIs de DOM y usa el header CSRF correcto', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /\bdocument\./);
    assert.match(fuenteCore, /'X-CSRF-TOKEN'/);
    assert.doesNotMatch(fuenteCore, /RequestVerificationToken/);
  });
});
