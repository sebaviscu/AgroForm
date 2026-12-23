'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'compartirCierre-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'compartirCierre.js');
const RUTA_CAMPANIA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'campania.js');
const RUTA_VISTA_CAMPANIA = path.join(RAIZ_WEB, 'Views', 'Campania', 'Index.cshtml');

const EXPORTS_ESPERADOS = [
  'DIAS_VIGENCIA_PERMITIDOS',
  'DIAS_VIGENCIA_POR_DEFECTO',
  'claseBadgeEstadoLink',
  'construirPayloadCrear',
  'construirSolicitudCrear',
  'construirSolicitudListar',
  'construirSolicitudRevocar',
  'copiarLink',
  'esUrlCompartirSegura',
  'etiquetaEstadoLink',
  'formatearFechaHora',
  'interpretarLinkCreado',
  'interpretarListaLinks',
  'interpretarRespuestaRevocar',
  'normalizarDiasVigencia',
  'normalizarEnteroPositivo',
  'normalizarEstadoLink',
  'normalizarLink',
  'obtenerMensajeError',
  'puedeRevocarLink'
];

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteCampaniaJs = fs.readFileSync(RUTA_CAMPANIA_JS, 'utf8');
const fuenteVistaCampania = fs.readFileSync(RUTA_VISTA_CAMPANIA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

describe('UMD', () => {
  it('require devuelve las funciones públicas y constantes', () => {
    assert.deepEqual(Object.keys(core).sort(), EXPORTS_ESPERADOS);
    assert.ok(Array.isArray(core.DIAS_VIGENCIA_PERMITIDOS));
    assert.deepEqual(core.DIAS_VIGENCIA_PERMITIDOS, [7, 30, 90]);
    assert.equal(core.DIAS_VIGENCIA_POR_DEFECTO, 30);
    for (const nombre of EXPORTS_ESPERADOS) {
      if (nombre === 'DIAS_VIGENCIA_PERMITIDOS') continue;
      if (nombre === 'DIAS_VIGENCIA_POR_DEFECTO') continue;
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.CompartirCierreCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.equal(typeof ventana.CompartirCierreCore, 'object');
    assert.deepEqual(Object.keys(ventana.CompartirCierreCore).sort(), EXPORTS_ESPERADOS);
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

describe('normalizarEnteroPositivo y normalizarDiasVigencia', () => {
  it('normaliza enteros positivos desde números y strings', () => {
    for (const valor of [1, 5, 9007199254740991, '5', ' 42 ']) {
      assert.equal(core.normalizarEnteroPositivo(valor), Number(valor));
    }
  });

  it('rechaza números inválidos o inseguros', () => {
    for (const valor of [0, -1, 1.5, NaN, Infinity, -Infinity, 9007199254740993]) {
      assert.equal(core.normalizarEnteroPositivo(valor), null, `valor: ${String(valor)}`);
    }
  });

  it('rechaza strings inválidos o inseguros y tipos no soportados', () => {
    for (const valor of ['', '   ', '0', '00', '05', '-1', '1.5', 'abc', '1abc', '9007199254740993', null, undefined, true, {}, []]) {
      assert.equal(core.normalizarEnteroPositivo(valor), null, `valor: ${JSON.stringify(valor)}`);
    }
  });

  it('normaliza dias de vigencia permitidos y usa 30 por defecto', () => {
    for (const valor of [undefined, null, '']) {
      assert.equal(core.normalizarDiasVigencia(valor), 30);
    }
    for (const [entrada, esperado] of [[7, 7], [30, 30], [90, 90], ['7', 7], [' 30 ', 30], ['90', 90]]) {
      assert.equal(core.normalizarDiasVigencia(entrada), esperado, `entrada: ${String(entrada)}`);
    }
  });

  it('rechaza vigencias fuera de 7/30/90 o con formato inválido', () => {
    for (const valor of [15, 7.5, 0, -7, NaN, Infinity, '15', '   ', 'abc', '7d', true, {}, []]) {
      assert.equal(core.normalizarDiasVigencia(valor), null, `valor: ${String(valor)}`);
    }
  });
});

describe('construirPayloadCrear y solicitudes', () => {
  it('arma el payload de crear con default 30 y sin datos de tenant', () => {
    assert.deepEqual(core.construirPayloadCrear(5), {
      valido: true,
      errores: [],
      payload: { idCampania: 5, diasVigencia: 30 }
    });
    assert.deepEqual(core.construirPayloadCrear(' 5 ', '90'), {
      valido: true,
      errores: [],
      payload: { idCampania: 5, diasVigencia: 90 }
    });
    assert.deepEqual(Object.keys(core.construirPayloadCrear(5, 7).payload), ['idCampania', 'diasVigencia']);
  });

  it('acumula errores de id y vigencia', () => {
    assert.deepEqual(core.construirPayloadCrear(0, 30), {
      valido: false,
      payload: null,
      errores: ['El identificador de la campaña es inválido.']
    });
    assert.deepEqual(core.construirPayloadCrear(5, 15), {
      valido: false,
      payload: null,
      errores: ['La vigencia del enlace debe ser de 7, 30 o 90 días.']
    });
    assert.deepEqual(core.construirPayloadCrear('x', 'x'), {
      valido: false,
      payload: null,
      errores: [
        'El identificador de la campaña es inválido.',
        'La vigencia del enlace debe ser de 7, 30 o 90 días.'
      ]
    });
  });

  it('arma POST /ReporteCompartido/Crear con JSON y header X-CSRF-TOKEN', () => {
    const resultado = core.construirSolicitudCrear(5, '90', '  token-123  ');

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/ReporteCompartido/Crear');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.contentType, 'application/json');
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(resultado.solicitud.data), { idCampania: 5, diasVigencia: 90 });
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-123' });
    assert.equal(resultado.solicitud.headers.RequestVerificationToken, undefined);
  });

  it('omite el header CSRF si el token falta, está vacío o no es string', () => {
    for (const token of [undefined, null, '', '   ', 123, {}, false]) {
      const resultado = core.construirSolicitudCrear(5, 7, token);
      assert.equal(resultado.valido, true);
      assert.deepEqual(resultado.solicitud.headers, {});
    }
  });

  it('devuelve solicitud null si el payload de crear es inválido', () => {
    const resultado = core.construirSolicitudCrear(5, 15, 'token');
    assert.equal(resultado.valido, false);
    assert.equal(resultado.solicitud, null);
    assert.deepEqual(resultado.errores, ['La vigencia del enlace debe ser de 7, 30 o 90 días.']);
  });

  it('arma GET /ReporteCompartido/Listar con idCampania', () => {
    assert.deepEqual(core.construirSolicitudListar(5), {
      valido: true,
      errores: [],
      solicitud: {
        url: '/ReporteCompartido/Listar',
        type: 'GET',
        dataType: 'json',
        data: { idCampania: 5 }
      }
    });
    assert.equal(core.construirSolicitudListar(' 7 ').solicitud.data.idCampania, 7);
  });

  it('rechaza ids inválidos al listar', () => {
    for (const id of [0, -1, 'abc', null, undefined, {}]) {
      assert.deepEqual(core.construirSolicitudListar(id), {
        valido: false,
        solicitud: null,
        errores: ['El identificador de la campaña es inválido.']
      });
    }
  });

  it('arma POST /ReporteCompartido/Revocar con JSON y header CSRF', () => {
    const resultado = core.construirSolicitudRevocar(' 9 ', ' token-rev ');

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/ReporteCompartido/Revocar');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.contentType, 'application/json');
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(resultado.solicitud.data), { id: 9 });
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-rev' });
    assert.deepEqual(core.construirSolicitudRevocar(9, undefined).solicitud.headers, {});
  });

  it('rechaza ids inválidos al revocar', () => {
    for (const id of [0, '0', -1, 'x', null, undefined, []]) {
      assert.deepEqual(core.construirSolicitudRevocar(id, 'token'), {
        valido: false,
        solicitud: null,
        errores: ['El identificador del enlace es inválido.']
      });
    }
  });
});

describe('esUrlCompartirSegura', () => {
  it('acepta rutas relativas absolutas y URLs http/https', () => {
    for (const url of [
      '/ReporteCompartido/Ver?token=abc',
      '/',
      'https://rindecampo.com.ar/r/abc',
      'http://localhost:7001/x',
      'HTTPS://EJEMPLO.COM/R/1'
    ]) {
      assert.equal(core.esUrlCompartirSegura(url), true, url);
    }
  });

  it('rechaza URLs vacías, protocol-relative u otros esquemas', () => {
    for (const url of [
      '',
      '   ',
      null,
      undefined,
      '//evil.com/x',
      'javascript:alert(1)',
      'data:text/html,<script>alert(1)</script>',
      'ftp://ejemplo.com/x',
      'ReporteCompartido/Ver',
      123
    ]) {
      assert.equal(core.esUrlCompartirSegura(url), false, `url: ${String(url)}`);
    }
  });
});

describe('interpretarLinkCreado', () => {
  it('rechaza respuestas inválidas o success false', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarLinkCreado(entrada), {
        ok: false,
        mensaje: 'No se pudo generar el enlace compartible.',
        link: null
      });
    }
    assert.deepEqual(core.interpretarLinkCreado({ success: false, message: 'Primero finalizá la campaña' }), {
      ok: false,
      mensaje: 'Primero finalizá la campaña',
      link: null
    });
  });

  it('rechaza respuestas exitosas sin una URL compartible segura', () => {
    const invalido = {
      ok: false,
      mensaje: 'El servidor no devolvió un enlace compartible válido.',
      link: null
    };
    for (const object of [undefined, null, [], 'x', {}, { url: '' }, { url: 'javascript:alert(1)' }, { url: '//evil.com/x' }]) {
      assert.deepEqual(
        core.interpretarLinkCreado({ success: true, object }),
        invalido,
        `object: ${JSON.stringify(object)}`
      );
    }
  });

  it('normaliza un link creado válido con URL relativa o absoluta', () => {
    assert.deepEqual(core.interpretarLinkCreado({
      success: true,
      message: 'Enlace generado',
      object: {
        id: 9,
        url: '/ReporteCompartido/Ver?token=abc',
        token: 'abc',
        fechaExpiracion: '2027-01-21T10:30:00',
        diasVigencia: 90
      }
    }), {
      ok: true,
      mensaje: 'Enlace generado',
      link: {
        id: 9,
        url: '/ReporteCompartido/Ver?token=abc',
        token: 'abc',
        fechaExpiracion: '2027-01-21T10:30:00',
        diasVigencia: 90
      }
    });

    assert.deepEqual(core.interpretarLinkCreado({
      success: true,
      object: {
        id: '12',
        url: 'https://rindecampo.com.ar/r/abc',
        diasVigencia: undefined
      }
    }), {
      ok: true,
      mensaje: '',
      link: {
        id: 12,
        url: 'https://rindecampo.com.ar/r/abc',
        token: '',
        fechaExpiracion: '',
        diasVigencia: 30
      }
    });

    const conDiasInvalidos = core.interpretarLinkCreado({
      success: true,
      object: { id: 0, url: '/r/1', diasVigencia: 15 }
    });
    assert.equal(conDiasInvalidos.link.id, null);
    assert.equal(conDiasInvalidos.link.diasVigencia, 0);
  });
});

describe('estados y listado de links', () => {
  it('normaliza estados de link', () => {
    assert.equal(core.normalizarEstadoLink('Activo'), 'Activo');
    assert.equal(core.normalizarEstadoLink('Expirado'), 'Expirado');
    assert.equal(core.normalizarEstadoLink('Revocado'), 'Revocado');
    assert.equal(core.normalizarEstadoLink(' Activo ', false), 'Activo');
    assert.equal(core.normalizarEstadoLink('Otro', true), 'Revocado');
    assert.equal(core.normalizarEstadoLink('Otro', false), 'Activo');
    assert.equal(core.normalizarEstadoLink(null, true), 'Revocado');
    assert.equal(core.normalizarEstadoLink(undefined, undefined), 'Activo');
  });

  it('normaliza links y tolera entradas inválidas', () => {
    assert.deepEqual(core.normalizarLink({
      id: '5',
      fechaCreacion: '2026-12-22T10:00:00',
      fechaExpiracion: '2027-01-21T10:00:00',
      revocado: false,
      estado: 'Activo'
    }), {
      id: 5,
      fechaCreacion: '2026-12-22T10:00:00',
      fechaExpiracion: '2027-01-21T10:00:00',
      revocado: false,
      estado: 'Activo'
    });

    assert.deepEqual(core.normalizarLink({ id: 1, estado: 'Revocado', revocado: false }), {
      id: 1,
      fechaCreacion: '',
      fechaExpiracion: '',
      revocado: true,
      estado: 'Revocado'
    });
    assert.deepEqual(core.normalizarLink({ id: 2, estado: 'Activo', revocado: true }), {
      id: 2,
      fechaCreacion: '',
      fechaExpiracion: '',
      revocado: false,
      estado: 'Activo'
    });
    assert.deepEqual(core.normalizarLink({ id: 'x', revocado: true }), {
      id: null,
      fechaCreacion: '',
      fechaExpiracion: '',
      revocado: true,
      estado: 'Revocado'
    });
    assert.deepEqual(core.normalizarLink({}), {
      id: null,
      fechaCreacion: '',
      fechaExpiracion: '',
      revocado: false,
      estado: 'Activo'
    });

    const vacio = {
      id: null,
      fechaCreacion: '',
      fechaExpiracion: '',
      revocado: false,
      estado: 'Activo'
    };
    for (const entrada of [null, undefined, 'x', []]) {
      assert.deepEqual(core.normalizarLink(entrada), vacio);
    }
  });

  it('interpreta listas exitosas desde object o listObject', () => {
    const link = {
      id: 1,
      fechaCreacion: '2026-12-22T10:00:00',
      fechaExpiracion: '2027-01-21T10:00:00',
      revocado: false,
      estado: 'Activo'
    };

    assert.deepEqual(core.interpretarListaLinks({ success: true, object: [link] }), {
      ok: true,
      mensaje: '',
      links: [{
        id: 1,
        fechaCreacion: '2026-12-22T10:00:00',
        fechaExpiracion: '2027-01-21T10:00:00',
        revocado: false,
        estado: 'Activo'
      }]
    });

    assert.deepEqual(core.interpretarListaLinks({
      success: true,
      message: 'Listado',
      listObject: [link, null]
    }), {
      ok: true,
      mensaje: 'Listado',
      links: [
        {
          id: 1,
          fechaCreacion: '2026-12-22T10:00:00',
          fechaExpiracion: '2027-01-21T10:00:00',
          revocado: false,
          estado: 'Activo'
        },
        {
          id: null,
          fechaCreacion: '',
          fechaExpiracion: '',
          revocado: false,
          estado: 'Activo'
        }
      ]
    });

    // listObject tiene prioridad si ambos son arrays.
    const ambos = core.interpretarListaLinks({
      success: true,
      listObject: [{ id: 1, estado: 'Activo' }],
      object: [{ id: 2, estado: 'Expirado' }]
    });
    assert.equal(ambos.links.length, 1);
    assert.equal(ambos.links[0].id, 1);

    for (const respuesta of [
      { success: true },
      { success: true, object: null },
      { success: true, listObject: 'x', object: 'y' }
    ]) {
      assert.deepEqual(core.interpretarListaLinks(respuesta), { ok: true, mensaje: '', links: [] });
    }
  });

  it('rechaza respuestas inválidas al listar', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarListaLinks(entrada), {
        ok: false,
        mensaje: 'No se pudieron cargar los enlaces compartidos.',
        links: []
      });
    }
    assert.deepEqual(core.interpretarListaLinks({ success: false, message: 'Error al listar' }), {
      ok: false,
      mensaje: 'Error al listar',
      links: []
    });
  });

  it('puedeRevocarLink exige estado Activo e id válido', () => {
    assert.equal(core.puedeRevocarLink(null), false);
    assert.equal(core.puedeRevocarLink(undefined), false);
    assert.equal(core.puedeRevocarLink('texto'), false);
    assert.equal(core.puedeRevocarLink({}), false);
    assert.equal(core.puedeRevocarLink({ estado: 'Expirado', id: 1 }), false);
    assert.equal(core.puedeRevocarLink({ estado: 'Revocado', id: 1 }), false);
    assert.equal(core.puedeRevocarLink({ estado: 'Activo', id: 0 }), false);
    assert.equal(core.puedeRevocarLink({ estado: 'Activo', id: 'abc' }), false);
    assert.equal(core.puedeRevocarLink({ estado: 'Activo', id: 1 }), true);
    assert.equal(core.puedeRevocarLink({ estado: 'Activo', id: ' 2 ' }), true);
  });

  it('claseBadgeEstadoLink y etiquetaEstadoLink cubren todos los estados', () => {
    assert.equal(core.claseBadgeEstadoLink('Activo'), 'bg-success');
    assert.equal(core.claseBadgeEstadoLink('Expirado'), 'bg-warning text-dark');
    assert.equal(core.claseBadgeEstadoLink('Revocado'), 'bg-secondary');
    assert.equal(core.claseBadgeEstadoLink('Otro'), 'bg-light text-dark');
    assert.equal(core.claseBadgeEstadoLink(null), 'bg-light text-dark');

    assert.equal(core.etiquetaEstadoLink('Activo'), 'Activo');
    assert.equal(core.etiquetaEstadoLink('Expirado'), 'Expirado');
    assert.equal(core.etiquetaEstadoLink('Revocado'), 'Revocado');
    assert.equal(core.etiquetaEstadoLink('Pendiente'), 'Pendiente');
    assert.equal(core.etiquetaEstadoLink(''), 'Sin estado');
    assert.equal(core.etiquetaEstadoLink(undefined), 'Sin estado');
  });

  it('formatearFechaHora muestra dd/MM/yyyy HH:mm en es-AR', () => {
    assert.equal(core.formatearFechaHora('2026-12-22'), '22/12/2026');
    assert.equal(core.formatearFechaHora('2026-12-22T14:30:00'), '22/12/2026 14:30');
    assert.equal(core.formatearFechaHora('2026-12-22 09:05:12'), '22/12/2026 09:05');
    assert.equal(core.formatearFechaHora('2026-12-22T14:30:00Z'), '22/12/2026 14:30');
    assert.equal(core.formatearFechaHora(' 2026-01-05 '), '05/01/2026');
    assert.equal(core.formatearFechaHora('22/12/2026 10:00'), '22/12/2026 10:00');
    for (const valor of ['', '   ', null, undefined]) {
      assert.equal(core.formatearFechaHora(valor), '-');
    }
  });

  it('interpretarRespuestaRevocar interpreta éxito y error', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarRespuestaRevocar(entrada), {
        ok: false,
        mensaje: 'No se pudo revocar el enlace compartido.'
      });
    }
    assert.deepEqual(core.interpretarRespuestaRevocar({ success: false, message: 'No permitido' }), {
      ok: false,
      mensaje: 'No permitido'
    });
    assert.deepEqual(core.interpretarRespuestaRevocar({ success: false, message: '' }), {
      ok: false,
      mensaje: 'No se pudo revocar el enlace compartido.'
    });
    assert.deepEqual(core.interpretarRespuestaRevocar({ success: true }), {
      ok: true,
      mensaje: 'Enlace revocado correctamente.'
    });
    assert.deepEqual(core.interpretarRespuestaRevocar({ success: true, message: 'Revocado' }), {
      ok: true,
      mensaje: 'Revocado'
    });
  });

  it('obtenerMensajeError extrae message o usa el default', () => {
    assert.equal(core.obtenerMensajeError(null), 'Error al conectar con el servidor.');
    assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: {} }, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: '' } }, ''), 'Error al conectar con el servidor.');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error del servidor' } }), 'Error del servidor');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 500 } }), '500');
  });
});

function crearDocumentoCopia(opciones = {}) {
  const registro = { append: [], remove: [], select: [], exec: [] };
  const area = {
    value: '',
    style: {},
    attrs: {},
    setAttribute(nombre, valor) {
      this.attrs[nombre] = valor;
    },
    remove: opciones.sinRemove
      ? undefined
      : function () {
        registro.remove.push(this);
      }
  };
  if (!opciones.sinSelect) {
    area.select = function () {
      registro.select.push(this);
    };
  }
  const doc = {
    body: opciones.sinBody
      ? undefined
      : {
        appendChild(nodo) {
          registro.append.push(nodo);
        },
        removeChild(nodo) {
          registro.remove.push(nodo);
        }
      },
    createElement: opciones.sinCreateElement
      ? undefined
      : function (tag) {
        registro.tag = tag;
        return area;
      },
    execCommand: opciones.sinExec
      ? undefined
      : function (cmd) {
        registro.exec.push(cmd);
        if (opciones.execLanza) throw new Error('fallo execCommand');
        return opciones.execResultado === true;
      }
  };
  return { doc, registro, area };
}

describe('copiarLink (Clipboard API con fallback)', () => {
  it('devuelve error si no hay texto para copiar', async () => {
    for (const texto of [null, undefined, '', '   ']) {
      assert.deepEqual(await core.copiarLink(texto, {}), {
        ok: false,
        metodo: 'ninguno',
        mensaje: 'No hay enlace para copiar.'
      });
    }
  });

  it('usa navigator.clipboard.writeText cuando está disponible', async () => {
    let copiado = null;
    const resultado = await core.copiarLink('  /ReporteCompartido/Ver?token=abc  ', {
      navigator: {
        clipboard: {
          writeText(texto) {
            copiado = texto;
            return Promise.resolve();
          }
        }
      }
    });

    assert.equal(copiado, '/ReporteCompartido/Ver?token=abc');
    assert.deepEqual(resultado, { ok: true, metodo: 'clipboard', mensaje: 'Enlace copiado.' });

    const sincronico = await core.copiarLink('/x', {
      navigator: {
        clipboard: {
          writeText() {
            return undefined;
          }
        }
      }
    });
    assert.equal(sincronico.metodo, 'clipboard');
  });

  it('cae al fallback con textarea si clipboard rechaza o lanza', async () => {
    const primerDoc = crearDocumentoCopia({ execResultado: true });
    const rechazado = await core.copiarLink('/link', {
      navigator: { clipboard: { writeText: () => Promise.reject(new Error('sin permiso')) } },
      documento: primerDoc.doc
    });
    assert.deepEqual(rechazado, { ok: true, metodo: 'fallback', mensaje: 'Enlace copiado.' });
    assert.equal(primerDoc.registro.tag, 'textarea');
    assert.equal(primerDoc.area.value, '/link');
    assert.equal(primerDoc.area.attrs.readonly, 'readonly');
    assert.equal(primerDoc.area.style.position, 'fixed');
    assert.equal(primerDoc.area.style.opacity, '0');
    assert.equal(primerDoc.registro.exec[0], 'copy');
    assert.equal(primerDoc.registro.append.length, 1);
    assert.equal(primerDoc.registro.select.length, 1);
    assert.equal(primerDoc.registro.remove.length, 1);

    const segundoDoc = crearDocumentoCopia({ execResultado: false });
    const lanzado = await core.copiarLink('/link', {
      navigator: {
        clipboard: {
          writeText() {
            throw new Error('sync');
          }
        }
      },
      documento: segundoDoc.doc
    });
    assert.deepEqual(lanzado, {
      ok: false,
      metodo: 'fallback',
      mensaje: 'No se pudo copiar el enlace. Copialo manualmente.'
    });
  });

  it('usa fallback cuando no hay clipboard y cubre sus ramas de DOM', async () => {
    const sinEntorno = await core.copiarLink('/link', undefined);
    assert.deepEqual(sinEntorno, {
      ok: false,
      metodo: 'ninguno',
      mensaje: 'No se pudo copiar el enlace. Copialo manualmente.'
    });

    for (const entorno of [
      {},
      { navigator: {} },
      { navigator: { clipboard: {} } },
      { navigator: { clipboard: null } },
      { navigator: { clipboard: { writeText: 'no-funcion' } } }
    ]) {
      assert.equal((await core.copiarLink('/link', entorno)).metodo, 'ninguno', JSON.stringify(entorno));
    }

    for (const documento of [
      {},
      { createElement: undefined, body: {} },
      { createElement() { return {}; } }
    ]) {
      assert.equal(
        (await core.copiarLink('/link', { documento })).metodo,
        'ninguno',
        JSON.stringify(documento)
      );
    }

    // Sin select y sin remove: usa body.removeChild y copia igual.
    const sinSelect = crearDocumentoCopia({ sinSelect: true, sinRemove: true, execResultado: true });
    const exito = await core.copiarLink('/link', { documento: sinSelect.doc });
    assert.deepEqual(exito, { ok: true, metodo: 'fallback', mensaje: 'Enlace copiado.' });
    assert.equal(sinSelect.registro.select.length, 0);
    assert.equal(sinSelect.registro.remove.length, 1);

    // Sin execCommand: no copia.
    const sinExec = crearDocumentoCopia({ sinExec: true });
    assert.deepEqual(await core.copiarLink('/link', { documento: sinExec.doc }), {
      ok: false,
      metodo: 'fallback',
      mensaje: 'No se pudo copiar el enlace. Copialo manualmente.'
    });

    // execCommand que devuelve false.
    const devuelveFalse = crearDocumentoCopia({ execResultado: false });
    assert.equal((await core.copiarLink('/link', { documento: devuelveFalse.doc })).ok, false);

    // execCommand que lanza excepción.
    const lanza = crearDocumentoCopia({ execLanza: true });
    assert.equal((await core.copiarLink('/link', { documento: lanza.doc })).ok, false);
  });
});

function crearNodo(tag) {
  const clases = new Set();
  const attrs = {};
  return {
    tag: String(tag || 'div').toUpperCase(),
    children: [],
    value: '',
    textContent: '',
    style: {},
    attrs,
    clases,
    classList: {
      add(clase) {
        for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.add(item);
      },
      remove(clase) {
        for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.delete(item);
      },
      contains(clase) {
        return clases.has(clase);
      }
    },
    setAttribute(nombre, valor) {
      attrs[nombre] = valor === undefined || valor === null ? '' : String(valor);
      if (nombre === 'class') {
        clases.clear();
        for (const item of String(valor || '').split(/\s+/).filter(Boolean)) clases.add(item);
      }
    },
    getAttribute(nombre) {
      return Object.prototype.hasOwnProperty.call(attrs, nombre) ? attrs[nombre] : null;
    }
  };
}

function crearEntornoVista(opciones = {}) {
  const state = {
    ready: [],
    handlers: [],
    ajax: [],
    elementos: {},
    errores: [],
    exitos: [],
    cargas: [],
    mensajes: [],
    cierres: 0,
    confirmaciones: [],
    confirmResultado: { isConfirmed: true },
    modalShows: 0,
    modalInstancia: null,
    copiados: [],
    creados: [],
    seleccionados: [],
    appendBody: [],
    removeBody: [],
    execCommands: [],
    execResultado: false,
    onAjax: (opciones) => {
      if (opciones.url === '/ReporteCompartido/Listar') {
        return { ok: { success: true, object: [] } };
      }
      return { ok: { success: true, message: 'ok', object: {} } };
    }
  };

  state.elementos.modalCompartirCierre = crearNodo('div');
  for (const id of [
    'compartirIdCampania',
    'compartirNombreCampania',
    'compartirAlerta',
    'compartirDiasVigencia',
    'btnGenerarLinkCompartir',
    'compartirResultado',
    'compartirLinkGenerado',
    'btnCopiarLinkCompartir',
    'btnAbrirLinkCompartir',
    'compartirVigenciaTexto',
    'btnRefrescarLinksCompartir',
    'compartirListaVacia',
    'tblLinksCompartir',
    'compartirLinksBody'
  ]) {
    state.elementos[id] = crearNodo('div');
  }
  state.elementos.compartirDiasVigencia = crearNodo('select');
  state.elementos.compartirDiasVigencia.value = '30';

  function obtenerNodo(selector) {
    const id = selector.startsWith('#') ? selector.slice(1) : selector;
    if (!state.elementos[id]) state.elementos[id] = crearNodo('div');
    return state.elementos[id];
  }

  function crearWrapper(nodo, selector) {
    const wrapper = {
      __wrapper: true,
      nodo,
      selector,
      on(eventos, a, b) {
        const delegado = typeof a === 'string' ? a : null;
        const handler = typeof a === 'string' ? b : a;
        state.handlers.push({ selector: selector || 'nodo', eventos, delegado, handler });
        return wrapper;
      },
      val(valor) {
        if (arguments.length === 0) return nodo.value;
        nodo.value = valor === undefined || valor === null ? '' : String(valor);
        return wrapper;
      },
      text(valor) {
        if (arguments.length === 0) return nodo.textContent;
        nodo.textContent = valor === undefined || valor === null ? '' : String(valor);
        return wrapper;
      },
      addClass(clase) {
        nodo.classList.add(clase);
        return wrapper;
      },
      removeClass(clase) {
        nodo.classList.remove(clase);
        return wrapper;
      },
      attr(nombre, valor) {
        if (arguments.length === 1) return nodo.getAttribute(nombre);
        nodo.setAttribute(nombre, valor);
        return wrapper;
      },
      removeAttr(nombre) {
        delete nodo.attrs[nombre];
        return wrapper;
      },
      empty() {
        nodo.children.length = 0;
        nodo.textContent = '';
        return wrapper;
      },
      append(...items) {
        for (const item of items) {
          if (item && item.__wrapper) {
            nodo.children.push(item.nodo);
          } else if (item !== undefined && item !== null) {
            nodo.children.push(item);
          }
        }
        return wrapper;
      },
      data(clave) {
        const valor = nodo.getAttribute('data-' + clave);
        return valor === null ? undefined : valor;
      }
    };
    return wrapper;
  }

  const documento = {
    getElementById(id) {
      return state.elementos[id] || null;
    },
    createElement(tag) {
      const nodo = crearNodo(tag);
      nodo.select = function () {
        state.seleccionados.push(nodo);
      };
      nodo.remove = function () {
        state.removeBody.push(nodo);
      };
      state.creados.push(nodo);
      return nodo;
    },
    body: {
      appendChild(nodo) {
        state.appendBody.push(nodo);
      },
      removeChild(nodo) {
        state.removeBody.push(nodo);
      }
    },
    execCommand(cmd) {
      state.execCommands.push(cmd);
      return state.execResultado === true;
    }
  };

  function fakeJQuery(arg) {
    if (arg === documento) {
      const wrapperDocumento = {
        __wrapper: true,
        ready(fn) {
          state.ready.push(fn);
          return wrapperDocumento;
        },
        on(eventos, delegado, handler) {
          state.handlers.push({ selector: 'document', eventos, delegado, handler });
          return wrapperDocumento;
        }
      };
      return wrapperDocumento;
    }
    if (arg && arg.__wrapper) return arg;
    if (arg === 'input[name="__RequestVerificationToken"]') {
      const token = crearNodo('input');
      token.value = 'token-csrf';
      return crearWrapper(token, arg);
    }
    if (typeof arg === 'string' && arg.trim().startsWith('<')) {
      const match = /^<\s*([a-zA-Z0-9-]+)/.exec(arg.trim());
      return crearWrapper(crearNodo(match ? match[1] : 'div'), null);
    }
    if (typeof arg === 'string') {
      return crearWrapper(obtenerNodo(arg), arg);
    }
    return crearWrapper(arg || crearNodo('div'), null);
  }

  fakeJQuery.ajax = function (opciones) {
    state.ajax.push(opciones);
    const resultado = state.onAjax(opciones, state) || { ok: {} };
    if (resultado.pendiente === true) return;
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok !== undefined ? resultado.ok : {});
    }
  };

  const ventana = {
    CompartirCierreCore: core,
    mostrarError(mensaje) {
      state.errores.push(mensaje);
    },
    mostrarExito(mensaje) {
      state.exitos.push(mensaje);
    },
    mostrarLoading(mensaje) {
      state.cargas.push(mensaje);
    },
    cerrarAlertas() {
      state.cierres += 1;
    },
    mostrarMensaje(mensaje, tipo) {
      state.mensajes.push({ mensaje, tipo });
    },
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve(state.confirmResultado);
    },
    navigator: opciones.navigator
  };

  if (!opciones.sinBootstrap) {
    ventana.bootstrap = {
      Modal: {
        getOrCreateInstance(elemento) {
          if (!state.modalInstancia) {
            state.modalInstancia = {
              elemento,
              show() {
                state.modalShows += 1;
              }
            };
          }
          return state.modalInstancia;
        }
      }
    };
  }

  const contexto = vm.createContext({
    window: ventana,
    document: documento,
    jQuery: fakeJQuery,
    $: fakeJQuery,
    console,
    Promise,
    JSON
  });
  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return {
    state,
    ventana,
    ejecutarReady() {
      state.ready.forEach((fn) => fn());
    },
    handlerSimple(selector, evento) {
      const registro = state.handlers.find((h) => h.selector === selector && !h.delegado && h.eventos.includes(evento));
      return registro ? registro.handler : null;
    },
    handlerDelegado(delegado, evento) {
      const registro = state.handlers.find(
        (h) => h.selector === 'document' && h.delegado === delegado && h.eventos.includes(evento)
      );
      return registro ? registro.handler : null;
    },
    dispararRevocar(id) {
      const handler = this.handlerDelegado('.btn-revocar-link-compartir', 'click');
      const nodo = crearNodo('button');
      nodo.setAttribute('data-id', String(id));
      const wrapper = crearWrapper(nodo, null);
      handler.call(wrapper, {});
    },
    llamadas(url) {
      return state.ajax.filter((c) => c.url === url);
    },
    nodo(selector) {
      return obtenerNodo(selector);
    }
  };
}

function linkLista(overrides = {}) {
  return {
    id: 1,
    fechaCreacion: '2026-12-22T10:00:00',
    fechaExpiracion: '2027-01-21T10:00:00',
    revocado: false,
    estado: 'Activo',
    ...overrides
  };
}

function linkCreado(overrides = {}) {
  return {
    success: true,
    message: 'Enlace generado',
    object: {
      id: 9,
      url: '/ReporteCompartido/Ver?token=abc',
      token: 'abc',
      fechaExpiracion: '2027-01-21T10:30:00',
      diasVigencia: 90,
      ...overrides
    }
  };
}

describe('compartirCierre.js: modal, listado, generación, copiado y revocación', () => {
  it('registra eventos y abrir muestra el modal y carga los links con estados', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({
      ok: {
        success: true,
        message: 'Listado',
        object: [
          linkLista({ id: 1, estado: 'Activo' }),
          linkLista({ id: 2, estado: 'Expirado' }),
          linkLista({ id: 3, estado: 'Revocado', revocado: true })
        ]
      }
    });

    entorno.ejecutarReady();
    assert.equal(typeof entorno.handlerSimple('#btnGenerarLinkCompartir', 'click'), 'function');
    assert.equal(typeof entorno.handlerSimple('#btnCopiarLinkCompartir', 'click'), 'function');
    assert.equal(typeof entorno.handlerSimple('#btnRefrescarLinksCompartir', 'click'), 'function');
    assert.equal(typeof entorno.handlerDelegado('.btn-revocar-link-compartir', 'click'), 'function');

    entorno.ventana.CompartirCierre.abrir(5, 'Campaña 25/26');

    assert.equal(entorno.state.modalShows, 1);
    assert.equal(entorno.state.modalInstancia.elemento, entorno.state.elementos.modalCompartirCierre);
    assert.equal(entorno.state.elementos.compartirNombreCampania.textContent, 'Campaña 25/26');
    assert.equal(entorno.state.elementos.compartirDiasVigencia.value, '30');
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), true);
    assert.equal(entorno.state.elementos.compartirAlerta.clases.has('d-none'), true);

    const listar = entorno.llamadas('/ReporteCompartido/Listar');
    assert.equal(listar.length, 1);
    assert.equal(listar[0].type, 'GET');
    assert.equal(listar[0].dataType, 'json');
    assert.deepEqual(listar[0].data, { idCampania: 5 });

    const filas = entorno.nodo('#compartirLinksBody').children;
    assert.equal(filas.length, 3);
    assert.equal(entorno.nodo('#tblLinksCompartir').clases.has('d-none'), false);
    assert.equal(entorno.nodo('#compartirListaVacia').clases.has('d-none'), true);

    const badgeActivo = filas[0].children[2].children[0];
    assert.equal(badgeActivo.textContent, 'Activo');
    assert.equal(badgeActivo.clases.has('bg-success'), true);
    assert.equal(filas[0].children[0].textContent, '22/12/2026 10:00');
    assert.equal(filas[0].children[1].textContent, '21/01/2027 10:00');
    const botonActivo = filas[0].children[3].children[0];
    assert.equal(botonActivo.tag, 'BUTTON');
    assert.equal(botonActivo.getAttribute('data-id'), '1');
    assert.equal(botonActivo.textContent, 'Revocar');
    assert.equal(botonActivo.clases.has('btn-revocar-link-compartir'), true);

    const badgeExpirado = filas[1].children[2].children[0];
    assert.equal(badgeExpirado.textContent, 'Expirado');
    assert.equal(badgeExpirado.clases.has('bg-warning'), true);
    assert.equal(badgeExpirado.clases.has('text-dark'), true);
    assert.equal(filas[1].children[3].children[0].tag, 'SPAN');
    assert.equal(filas[1].children[3].children[0].textContent, '—');

    const badgeRevocado = filas[2].children[2].children[0];
    assert.equal(badgeRevocado.textContent, 'Revocado');
    assert.equal(badgeRevocado.clases.has('bg-secondary'), true);
    assert.equal(filas[2].children[3].children[0].tag, 'SPAN');
  });

  it('muestra estado vacío y maneja errores al listar o ids inválidos', () => {
    const entorno = crearEntornoVista();
    entorno.ejecutarReady();

    entorno.ventana.CompartirCierre.abrir(5, 'Campaña');
    assert.equal(entorno.nodo('#compartirLinksBody').children.length, 0);
    assert.equal(entorno.nodo('#tblLinksCompartir').clases.has('d-none'), true);
    assert.equal(entorno.nodo('#compartirListaVacia').clases.has('d-none'), false);

    // Respuesta de negocio fallida.
    entorno.state.onAjax = () => ({ ok: { success: false, message: 'Sin acceso' } });
    entorno.ventana.CompartirCierre.cargarLinks();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Sin acceso');
    assert.equal(entorno.nodo('#compartirAlerta').clases.has('alert-danger'), true);

    // Error de red.
    entorno.state.onAjax = () => ({ error: { responseJSON: { message: 'Error de red' } } });
    entorno.ventana.CompartirCierre.cargarLinks();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error de red');

    // Id inválido: no llama al endpoint.
    const antes = entorno.state.ajax.length;
    entorno.ventana.CompartirCierre.abrir('abc', 'Campaña inválida');
    assert.equal(entorno.state.ajax.length, antes);
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /identificador de la campaña/);

    // Sin campaña cargada, cargarLinks no hace nada.
    const entornoVacio = crearEntornoVista();
    entornoVacio.ejecutarReady();
    entornoVacio.ventana.CompartirCierre.cargarLinks();
    assert.equal(entornoVacio.state.ajax.length, 0);
  });

  it('generarLink envía la vigencia elegida, muestra el resultado y recarga el listado', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') return { ok: linkCreado() };
      if (opciones.url === '/ReporteCompartido/Listar') {
        return { ok: { success: true, object: [linkLista({ id: 9 })] } };
      }
      return { ok: {} };
    };
    entorno.ejecutarReady();
    entorno.ventana.CompartirCierre.abrir(7, 'Campaña 25/26');
    entorno.state.elementos.compartirDiasVigencia.value = '90';

    const antesListar = entorno.llamadas('/ReporteCompartido/Listar').length;
    entorno.handlerSimple('#btnGenerarLinkCompartir', 'click')();

    const crear = entorno.llamadas('/ReporteCompartido/Crear');
    assert.equal(crear.length, 1);
    assert.equal(crear[0].type, 'POST');
    assert.equal(crear[0].contentType, 'application/json');
    assert.equal(crear[0].dataType, 'json');
    assert.deepEqual(JSON.parse(crear[0].data), { idCampania: 7, diasVigencia: 90 });
    assert.deepEqual(crear[0].headers, { 'X-CSRF-TOKEN': 'token-csrf' });

    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), false);
    assert.equal(entorno.state.elementos.compartirLinkGenerado.value, '/ReporteCompartido/Ver?token=abc');
    assert.equal(entorno.state.elementos.btnAbrirLinkCompartir.getAttribute('href'), '/ReporteCompartido/Ver?token=abc');
    assert.equal(
      entorno.state.elementos.compartirVigenciaTexto.textContent,
      'Vigencia: 90 días. Vence: 21/01/2027 10:30.'
    );
    assert.equal(entorno.nodo('#compartirAlerta').clases.has('alert-success'), true);
    assert.equal(entorno.nodo('#compartirAlerta').textContent, 'Enlace generado');
    assert.deepEqual(entorno.state.exitos, ['Enlace generado']);
    assert.ok(entorno.state.cargas.includes('Generando enlace...'));
    assert.equal(entorno.llamadas('/ReporteCompartido/Listar').length, antesListar + 1);
  });

  it('generarLink muestra solo vigencia cuando no hay fecha de expiración', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') {
        return {
          ok: {
            success: true,
            object: {
              id: 1,
              url: '/r/1',
              diasVigencia: 7,
              fechaExpiracion: ''
            }
          }
        };
      }
      return { ok: { success: true, object: [] } };
    };
    entorno.ejecutarReady();
    entorno.ventana.CompartirCierre.abrir(7, 'Campaña');
    entorno.state.elementos.compartirDiasVigencia.value = '7';
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.state.elementos.compartirVigenciaTexto.textContent, 'Vigencia: 7 días.');
    assert.equal(entorno.nodo('#compartirAlerta').textContent, 'Enlace compartible generado correctamente.');
  });

  it('generarLink valida campaña/vigencia y maneja errores del backend', () => {
    const entorno = crearEntornoVista();
    entorno.ejecutarReady();

    // Sin campaña abierta.
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.state.errores[0], 'Seleccioná una campaña para compartir.');
    assert.equal(entorno.llamadas('/ReporteCompartido/Crear').length, 0);

    entorno.ventana.CompartirCierre.abrir(5, 'Campaña');
    entorno.state.elementos.compartirDiasVigencia.value = '15';
    entorno.ventana.CompartirCierre.generarLink();
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /7, 30 o 90 días/);
    assert.equal(entorno.llamadas('/ReporteCompartido/Crear').length, 0);

    // Error de negocio del backend (por ejemplo, campaña sin finalizar).
    entorno.state.elementos.compartirDiasVigencia.value = '30';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') {
        return { ok: { success: false, message: 'Primero finalizá la campaña para generar el cierre.' } };
      }
      return { ok: { success: true, object: [] } };
    };
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(
      entorno.state.errores[entorno.state.errores.length - 1],
      'Primero finalizá la campaña para generar el cierre.'
    );
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), true);
    assert.equal(entorno.state.elementos.compartirLinkGenerado.value, '');
    assert.equal(entorno.state.elementos.btnAbrirLinkCompartir.getAttribute('href'), null);

    // Error de red.
    entorno.state.onAjax = () => ({ error: { responseJSON: { message: 'Servidor caído' } } });
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');

    // Respuesta exitosa con URL insegura.
    entorno.state.onAjax = () => ({
      ok: { success: true, object: { id: 1, url: 'javascript:alert(1)', diasVigencia: 30 } }
    });
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(
      entorno.state.errores[entorno.state.errores.length - 1],
      'El servidor no devolvió un enlace compartible válido.'
    );
    assert.equal(entorno.state.elementos.btnAbrirLinkCompartir.getAttribute('href'), null);
  });

  it('generarLink ignora clics mientras hay una operación en curso', async () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') return { pendiente: true };
      return { ok: { success: true, object: [] } };
    };
    entorno.ejecutarReady();
    entorno.ventana.CompartirCierre.abrir(5, 'Campaña');
    entorno.ventana.CompartirCierre.generarLink();
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.llamadas('/ReporteCompartido/Crear').length, 1);

    // Mientras hay una operación en curso tampoco se puede revocar.
    entorno.ventana.CompartirCierre.revocarLink(1);
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 0);
    assert.equal(entorno.llamadas('/ReporteCompartido/Revocar').length, 0);
  });

  it('copiarLink usa Clipboard API, fallback del documento y feedback', async () => {
    const entorno = crearEntornoVista({
      navigator: {
        clipboard: {
          writeText(texto) {
            entorno.state.copiados.push(texto);
            return Promise.resolve();
          }
        }
      }
    });
    entorno.ejecutarReady();
    entorno.state.elementos.compartirLinkGenerado.value = '/ReporteCompartido/Ver?token=abc';

    entorno.ventana.CompartirCierre.copiarLink();
    await flush();

    assert.deepEqual(entorno.state.copiados, ['/ReporteCompartido/Ver?token=abc']);
    assert.equal(entorno.nodo('#compartirAlerta').clases.has('alert-success'), true);
    assert.deepEqual(entorno.state.mensajes, [{ mensaje: 'Enlace copiado.', tipo: 'success' }]);

    // Sin Clipboard API usa el fallback del document.
    const entornoFallback = crearEntornoVista();
    entornoFallback.state.execResultado = true;
    entornoFallback.ejecutarReady();
    entornoFallback.state.elementos.compartirLinkGenerado.value = '/r/fallback';
    entornoFallback.ventana.CompartirCierre.copiarLink();
    await flush();
    assert.equal(entornoFallback.state.appendBody.length, 1);
    assert.equal(entornoFallback.state.appendBody[0].value, '/r/fallback');
    assert.equal(entornoFallback.state.execCommands[0], 'copy');
    assert.deepEqual(entornoFallback.state.mensajes, [{ mensaje: 'Enlace copiado.', tipo: 'success' }]);

    // Fallback que falla devuelve error visible.
    const entornoError = crearEntornoVista();
    entornoError.state.execResultado = false;
    entornoError.ejecutarReady();
    entornoError.state.elementos.compartirLinkGenerado.value = '/r/falla';
    entornoError.ventana.CompartirCierre.copiarLink();
    await flush();
    assert.equal(
      entornoError.state.errores[entornoError.state.errores.length - 1],
      'No se pudo copiar el enlace. Copialo manualmente.'
    );

    // Sin link generado ni texto en el input.
    const entornoVacio = crearEntornoVista();
    entornoVacio.ejecutarReady();
    entornoVacio.ventana.CompartirCierre.copiarLink();
    await flush();
    assert.equal(entornoVacio.state.errores[entornoVacio.state.errores.length - 1], 'No hay enlace para copiar.');
  });

  it('revocarLink confirma, envía POST con CSRF y limpia el resultado si es el link generado', async () => {
    const entorno = crearEntornoVista();
    let modoLista = [];
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') return { ok: linkCreado() };
      if (opciones.url === '/ReporteCompartido/Listar') return { ok: { success: true, object: modoLista } };
      if (opciones.url === '/ReporteCompartido/Revocar') {
        return { ok: { success: true, message: 'Enlace revocado' } };
      }
      return { ok: {} };
    };
    entorno.ejecutarReady();
    entorno.ventana.CompartirCierre.abrir(5, 'Campaña');
    modoLista = [linkLista({ id: 9 })];
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), false);

    // Cancelar la confirmación no envía nada.
    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.CompartirCierre.revocarLink(9);
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.llamadas('/ReporteCompartido/Revocar').length, 0);

    // Confirmar desde el botón delegado envía POST y limpia el resultado.
    entorno.state.confirmResultado = { isConfirmed: true };
    const antesListar = entorno.llamadas('/ReporteCompartido/Listar').length;
    entorno.dispararRevocar(9);
    await flush();

    const revocar = entorno.llamadas('/ReporteCompartido/Revocar');
    assert.equal(revocar.length, 1);
    assert.equal(revocar[0].type, 'POST');
    assert.equal(revocar[0].contentType, 'application/json');
    assert.equal(revocar[0].dataType, 'json');
    assert.deepEqual(JSON.parse(revocar[0].data), { id: 9 });
    assert.deepEqual(revocar[0].headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), true);
    assert.equal(entorno.state.elementos.compartirLinkGenerado.value, '');
    assert.equal(entorno.state.elementos.btnAbrirLinkCompartir.getAttribute('href'), null);
    assert.deepEqual(entorno.state.exitos, ['Enlace generado', 'Enlace revocado']);
    assert.equal(entorno.llamadas('/ReporteCompartido/Listar').length, antesListar + 1);

    // Revocar otro id no limpia el resultado generado.
    modoLista = [linkLista({ id: 2 }), linkLista({ id: 9 })];
    entorno.ventana.CompartirCierre.generarLink();
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), false);
    entorno.ventana.CompartirCierre.revocarLink(2);
    await flush();
    assert.equal(entorno.state.elementos.compartirResultado.clases.has('d-none'), false);

    // Id inválido.
    const antesRevocar = entorno.llamadas('/ReporteCompartido/Revocar').length;
    entorno.ventana.CompartirCierre.revocarLink('abc');
    await flush();
    assert.equal(entorno.llamadas('/ReporteCompartido/Revocar').length, antesRevocar);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El identificador del enlace es inválido.');

    // Error de negocio y error de red al revocar.
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Revocar') {
        return { ok: { success: false, message: 'No se pudo revocar' } };
      }
      return { ok: { success: true, object: [] } };
    };
    entorno.ventana.CompartirCierre.revocarLink(3);
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se pudo revocar');

    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Revocar') {
        return { error: { responseJSON: { message: 'Error de red al revocar' } } };
      }
      return { ok: { success: true, object: [] } };
    };
    entorno.ventana.CompartirCierre.revocarLink(4);
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error de red al revocar');
  });

  it('abrir funciona aunque Bootstrap no esté disponible en window', () => {
    const entorno = crearEntornoVista({ sinBootstrap: true });
    entorno.ejecutarReady();
    entorno.ventana.CompartirCierre.abrir(5, 'Campaña');
    assert.equal(entorno.state.modalShows, 0);
    assert.equal(entorno.llamadas('/ReporteCompartido/Listar').length, 1);
  });

  it('es idempotente al inicializar y usa Swal como fallback de cerrar alertas', () => {
    const entorno = crearEntornoVista();
    entorno.ejecutarReady();
    const handlersAntes = entorno.state.handlers.length;
    entorno.ventana.CompartirCierre.inicializar();
    assert.equal(entorno.state.handlers.length, handlersAntes);

    const entornoSwal = crearEntornoVista();
    delete entornoSwal.ventana.cerrarAlertas;
    entornoSwal.state.swalClose = 0;
    entornoSwal.ventana.Swal = {
      close() {
        entornoSwal.state.swalClose += 1;
      }
    };
    entornoSwal.state.onAjax = (opciones) => {
      if (opciones.url === '/ReporteCompartido/Crear') return { ok: linkCreado() };
      return { ok: { success: true, object: [] } };
    };
    entornoSwal.ejecutarReady();
    entornoSwal.ventana.CompartirCierre.abrir(5, 'Campaña');
    entornoSwal.ventana.CompartirCierre.generarLink();
    assert.equal(entornoSwal.state.swalClose, 1);
  });
});

describe('guardas estáticas de las vistas y scripts', () => {
  test('Campania/Index incluye el modal Bootstrap 5 y scripts versionados', () => {
    assert.match(fuenteVistaCampania, /id="modalCompartirCierre"/);
    assert.match(fuenteVistaCampania, /data-bs-dismiss="modal"/);
    assert.match(fuenteVistaCampania, /id="compartirDiasVigencia"[\s\S]*?<option value="7">[\s\S]*?<option value="30" selected>[\s\S]*?<option value="90">/);
    assert.match(fuenteVistaCampania, /id="btnGenerarLinkCompartir"/);
    assert.match(fuenteVistaCampania, /id="compartirLinkGenerado"[^>]*readonly/);
    assert.match(fuenteVistaCampania, /id="btnCopiarLinkCompartir"/);
    assert.match(fuenteVistaCampania, /id="btnAbrirLinkCompartir"[^>]*target="_blank"[^>]*rel="noopener noreferrer"/);
    assert.match(fuenteVistaCampania, /id="btnRefrescarLinksCompartir"/);
    assert.match(fuenteVistaCampania, /id="compartirLinksBody"/);
    assert.match(fuenteVistaCampania, /id="tblLinksCompartir"/);
    assert.match(
      fuenteVistaCampania,
      /<script\s+src="~\/js\/views\/compartirCierre-core\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(
      fuenteVistaCampania,
      /<script\s+src="~\/js\/views\/compartirCierre\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(
      fuenteVistaCampania,
      /<script\s+src="~\/js\/views\/campania\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.doesNotMatch(fuenteVistaCampania, /\bLayout\s*=|@section\s+Layout/);
    assert.ok(fs.existsSync(RUTA_CORE));
    assert.ok(fs.existsSync(RUTA_JS));
  });

  test('Campania/Index es compatible con CSP: sin inline, on*, API legacy ni CDN', () => {
    assert.doesNotMatch(fuenteVistaCampania, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVistaCampania, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVistaCampania, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVistaCampania, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVistaCampania, /data-dismiss=/);
    assert.doesNotMatch(fuenteVistaCampania, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVistaCampania, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('compartirCierre.js usa Bootstrap 5, $.ajax y DOM seguro', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(\s*['"](show|hide)/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|idLicencia/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);

    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /bootstrap\.Modal\.getOrCreateInstance/);
    assert.match(fuenteJs, /window\.CompartirCierreCore/);
    assert.match(fuenteJs, /construirSolicitudListar\(/);
    assert.match(fuenteJs, /construirSolicitudCrear\(/);
    assert.match(fuenteJs, /construirSolicitudRevocar\(/);
    assert.match(fuenteJs, /interpretarListaLinks\(/);
    assert.match(fuenteJs, /interpretarLinkCreado\(/);
    assert.match(fuenteJs, /copiarLink\(/);
    assert.match(fuenteJs, /window\.mostrarConfirmacion\(/);
    assert.match(fuenteJs, /window\.mostrarError\(/);
    assert.match(fuenteJs, /window\.mostrarExito\(/);
    assert.match(fuenteJs, /window\.mostrarLoading\(/);
    assert.match(fuenteJs, /window\.cerrarAlertas\(/);
    assert.match(fuenteJs, /window\.mostrarMensaje\(/);
    assert.match(fuenteJs, /\.text\(/);
    assert.match(fuenteJs, /\.attr\('href',\s*link\.url\)/);
    assert.match(fuenteJs, /\$\('<tr>'\)/);
  });

  test('compartirCierre-core.js es puro, sin fetch y con header CSRF correcto', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCore, /\.html\s*\(/);
    assert.doesNotMatch(fuenteCore, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCore, /\bdocument\./);
    assert.doesNotMatch(fuenteCore, /\bwindow\./);
    assert.doesNotMatch(fuenteCore, /jQuery\s*\(|\$\(/);
    assert.doesNotMatch(fuenteCore, /RequestVerificationToken/);
    assert.doesNotMatch(fuenteCore, /idLicencia|IdLicencia/);
    assert.match(fuenteCore, /'X-CSRF-TOKEN'/);
    assert.match(fuenteCore, /'\/ReporteCompartido\/Crear'/);
    assert.match(fuenteCore, /'\/ReporteCompartido\/Listar'/);
    assert.match(fuenteCore, /'\/ReporteCompartido\/Revocar'/);
    assert.match(fuenteCore, /function esUrlCompartirSegura/);
    assert.doesNotMatch(fuenteCore, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('campania.js agrega la acción Compartir solo en campañas finalizadas, escapa datos y no usa handlers inline', () => {
    const inicioEnCurso = fuenteCampaniaJs.indexOf('ESTADO: EN CURSO');
    const inicioFinalizada = fuenteCampaniaJs.indexOf('ESTADO: FINALIZADA');
    assert.ok(inicioEnCurso >= 0 && inicioFinalizada > inicioEnCurso);
    const bloqueEnCurso = fuenteCampaniaJs.slice(inicioEnCurso, inicioFinalizada);
    const bloqueFinalizada = fuenteCampaniaJs.slice(inicioFinalizada, fuenteCampaniaJs.indexOf('botones += `</div>`;', inicioFinalizada));
    assert.ok(!bloqueEnCurso.includes('btn-compartir'));
    assert.ok(bloqueFinalizada.includes('btn-compartir'));
    assert.match(fuenteCampaniaJs, /title="Compartir cierre" data-id="\$\{escapeHtml\(data\)\}" data-nombre="\$\{escapeHtml\(row\.nombre\)\}"/);
    assert.match(fuenteCampaniaJs, /window\.CompartirCierre\.abrir\(id,\s*nombre\)/);
    assert.match(fuenteCampaniaJs, /'\.btn-compartir'/);
    assert.match(fuenteCampaniaJs, /xhr\.responseJSON\.message/);
    assert.match(fuenteCampaniaJs, /mostrarError\(mensaje\)/);
    assert.doesNotMatch(fuenteCampaniaJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCampaniaJs, /onclick=/i);
    assert.doesNotMatch(fuenteCampaniaJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCampaniaJs, /\binnerHTML\b/);
  });
});
