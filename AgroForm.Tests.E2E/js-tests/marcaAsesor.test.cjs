'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'marcaAsesor-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'marcaAsesor.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'MarcaAsesor', 'Index.cshtml');

const EXPORTS_ESPERADOS = [
  'EXTENSIONES_LOGO',
  'MAX_LOGO_BYTES',
  'MAX_TEXTO_PIE',
  'MIME_GENERICO',
  'TIPOS_MIME_LOGO',
  'construirFormDataLogo',
  'construirPayloadMarca',
  'construirSolicitudEliminarLogo',
  'construirSolicitudGuardarMarca',
  'construirSolicitudObtenerMarca',
  'construirSolicitudSubirLogo',
  'construirUrlLogo',
  'interpretarMarca',
  'normalizarColorHex',
  'normalizarExtension',
  'normalizarMarca',
  'normalizarTipoMime',
  'obtenerMensajeError',
  'validarLogo',
  'validarMarca'
];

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

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

describe('UMD', () => {
  it('require devuelve las funciones públicas y constantes', () => {
    assert.deepEqual(Object.keys(core).sort(), EXPORTS_ESPERADOS);
    for (const nombre of EXPORTS_ESPERADOS) {
      if (nombre === 'EXTENSIONES_LOGO' || nombre === 'TIPOS_MIME_LOGO') {
        assert.ok(Array.isArray(core[nombre]), `${nombre} debe ser un array`);
      } else if (nombre === 'MAX_LOGO_BYTES' || nombre === 'MAX_TEXTO_PIE' || nombre === 'MIME_GENERICO') {
        assert.ok(core[nombre] !== undefined, `${nombre} debe estar definido`);
      } else {
        assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
      }
    }
    assert.equal(core.MAX_LOGO_BYTES, 512 * 1024);
    assert.equal(core.MAX_TEXTO_PIE, 500);
    assert.equal(core.MIME_GENERICO, 'application/octet-stream');
    assert.deepEqual(core.EXTENSIONES_LOGO, ['.png', '.jpg', '.jpeg', '.webp']);
    assert.deepEqual(core.TIPOS_MIME_LOGO, ['image/png', 'image/jpeg', 'image/jpg', 'image/webp']);
  });

  it('adjunta la API a globalThis al cargar como CommonJS', () => {
    assert.equal(globalThis.MarcaAsesorCore, core);
  });

  it('adjunta la API a window cuando no existe module (navegador)', () => {
    const ventana = {};
    const contexto = vm.createContext({ window: ventana });
    vm.runInContext(fuenteCore, contexto, { filename: RUTA_CORE });

    assert.equal(typeof ventana.MarcaAsesorCore, 'object');
    assert.deepEqual(Object.keys(ventana.MarcaAsesorCore).sort(), EXPORTS_ESPERADOS);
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

describe('normalizarExtension y normalizarTipoMime', () => {
  it('normaliza extensiones de nombre de archivo', () => {
    assert.equal(core.normalizarExtension('logo.PNG'), '.png');
    assert.equal(core.normalizarExtension('  mi.logo.JPEG  '), '.jpeg');
    assert.equal(core.normalizarExtension('a.b.c.webp'), '.webp');
    assert.equal(core.normalizarExtension('sin_extension'), '');
    assert.equal(core.normalizarExtension(''), '');
    assert.equal(core.normalizarExtension(null), '');
    assert.equal(core.normalizarExtension(undefined), '');
    assert.equal(core.normalizarExtension(123), '');
  });

  it('normaliza tipos MIME y quita parámetros', () => {
    assert.equal(core.normalizarTipoMime('image/png; charset=binary'), 'image/png');
    assert.equal(core.normalizarTipoMime('  Image/JPEG ; q=1 '), 'image/jpeg');
    assert.equal(core.normalizarTipoMime(''), '');
    assert.equal(core.normalizarTipoMime('   '), '');
    assert.equal(core.normalizarTipoMime(null), '');
    assert.equal(core.normalizarTipoMime(undefined), '');
  });
});

describe('validarLogo', () => {
  it('rechaza entradas que no son objetos', () => {
    for (const entrada of [null, undefined, 'logo.png', 5, true]) {
      assert.deepEqual(core.validarLogo(entrada), {
        valido: false,
        errores: ['Seleccioná una imagen para el logo.']
      });
    }
  });

  it('acepta logos válidos con nombre/tamano o name/size, con o sin MIME', () => {
    const validos = [
      { nombre: 'logo.png', tamano: 100, tipo: 'image/png' },
      { name: 'logo.JPG', size: 100, type: 'image/jpeg' },
      { name: 'logo.webp', size: 512 * 1024 },
      { name: 'logo.jpeg', size: 1, type: 'IMAGE/PNG; charset=binary' },
      { name: 'logo.jpg', size: 1, type: 'image/jpg' },
      { name: 'logo.png', size: 1, type: 'application/octet-stream' },
      { name: 'logo.png', size: 100, type: '   ' }
    ];

    for (const archivo of validos) {
      assert.deepEqual(core.validarLogo(archivo), { valido: true, errores: [] }, JSON.stringify(archivo));
    }
  });

  it('rechaza nombre vacío, extensión no soportada, tamaño inválido y MIME incorrecto', () => {
    assert.deepEqual(core.validarLogo({ nombre: '', tamano: 100 }), {
      valido: false,
      errores: ['Seleccioná una imagen para el logo.']
    });
    assert.deepEqual(core.validarLogo({ name: '   ', size: 100 }), {
      valido: false,
      errores: ['Seleccioná una imagen para el logo.']
    });
    assert.deepEqual(core.validarLogo({ name: 'logo', size: 100 }), {
      valido: false,
      errores: ['Formato no soportado. Usá PNG, JPG o WebP.']
    });
    assert.deepEqual(core.validarLogo({ name: 'logo.gif', size: 100 }), {
      valido: false,
      errores: ['Formato no soportado. Usá PNG, JPG o WebP.']
    });
    assert.deepEqual(core.validarLogo({ name: 'logo.gif', size: 100, type: 'image/png' }), {
      valido: false,
      errores: ['Formato no soportado. Usá PNG, JPG o WebP.']
    });
    assert.deepEqual(core.validarLogo({ name: 'logo', size: 100, type: 'image/png' }), {
      valido: false,
      errores: ['Formato no soportado. Usá PNG, JPG o WebP.']
    });
    assert.deepEqual(core.validarLogo({ name: 'logo.png', size: 100, type: 'image/gif' }), {
      valido: false,
      errores: ['El tipo de archivo no es válido para la extensión.']
    });

    for (const tamano of [0, -1, 'abc', NaN, Infinity, undefined, null]) {
      assert.deepEqual(core.validarLogo({ name: 'logo.png', size: tamano }), {
        valido: false,
        errores: ['El logo está vacío.']
      }, `tamano: ${String(tamano)}`);
    }

    assert.deepEqual(core.validarLogo({ name: 'logo.png', size: 512 * 1024 + 1 }), {
      valido: false,
      errores: ['El logo supera el tamaño máximo de 512 KB.']
    });

    assert.deepEqual(core.validarLogo({ nombre: null, tamano: 0, tipo: 'x/y' }), {
      valido: false,
      errores: ['Seleccioná una imagen para el logo.', 'El logo está vacío.']
    });
  });
});

describe('validarMarca', () => {
  it('rechaza entradas que no son objetos', () => {
    for (const entrada of [null, undefined, [], 'texto', 123, true]) {
      assert.deepEqual(core.validarMarca(entrada), {
        valido: false,
        nombreComercial: '',
        emailContacto: '',
        telefonoContacto: '',
        colorPrimario: '',
        colorSecundario: '',
        textoPie: '',
        errores: ['Ingresá el nombre comercial de la marca.']
      });
    }
  });

  it('normaliza y acepta datos válidos con contacto opcional', () => {
    assert.deepEqual(core.validarMarca({ nombreComercial: '  Asesoría Pérez  ' }), {
      valido: true,
      nombreComercial: 'Asesoría Pérez',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '',
      colorSecundario: '',
      textoPie: '',
      errores: []
    });

    assert.deepEqual(
      core.validarMarca({
        nombreComercial: '  x' + 'a'.repeat(149) + '  ',
        emailContacto: ' contacto@ejemplo.com ',
        telefonoContacto: ' +54 (11) 5555-5555 '
      }),
      {
        valido: true,
        nombreComercial: 'x' + 'a'.repeat(149),
        emailContacto: 'contacto@ejemplo.com',
        telefonoContacto: '+54 (11) 5555-5555',
        colorPrimario: '',
        colorSecundario: '',
        textoPie: '',
        errores: []
      }
    );

    assert.equal(
      core.validarMarca({ nombreComercial: 'x'.repeat(150), emailContacto: 'a'.repeat(250) + '@b.com' }).valido,
      true
    );
  });

  it('acumula errores de nombre, email y teléfono', () => {
    assert.deepEqual(core.validarMarca({ nombreComercial: '   ' }).errores, [
      'Ingresá el nombre comercial de la marca.'
    ]);
    assert.deepEqual(core.validarMarca({ nombreComercial: 'x'.repeat(151) }).errores, [
      'El nombre comercial no puede superar los 150 caracteres.'
    ]);
    for (const emailContacto of ['sin-arroba', 'a@b', 'a b@c.com', 'a@b.', 'x'.repeat(252) + '@b.co']) {
      assert.ok(
        core.validarMarca({ nombreComercial: 'Marca', emailContacto }).errores.includes('Ingresá un email de contacto válido.'),
        `email inválido: ${emailContacto}`
      );
    }
    for (const telefonoContacto of ['abc', '123#456', '1'.repeat(51)]) {
      assert.ok(
        core.validarMarca({ nombreComercial: 'Marca', telefonoContacto }).errores
          .includes('Ingresá un teléfono de contacto válido (solo números, espacios, +, -, paréntesis y puntos).'),
        `teléfono inválido: ${telefonoContacto}`
      );
    }
    assert.equal(core.validarMarca({ nombreComercial: 'Marca', telefonoContacto: '1'.repeat(50) }).valido, true);
    assert.equal(core.validarMarca({ nombreComercial: 'Marca', telefonoContacto: '   ', emailContacto: '  ' }).valido, true);

    const combined = core.validarMarca({
      nombreComercial: 'x'.repeat(151),
      emailContacto: 'x'.repeat(257),
      telefonoContacto: 'x'.repeat(51)
    });
    assert.equal(combined.valido, false);
    assert.equal(combined.errores.length, 3);
  });
});

describe('construirPayloadMarca y solicitud de guardado', () => {
  it('arma un payload solo con los campos esperados y sin datos de tenant', () => {
    const resultado = core.construirPayloadMarca({
      nombreComercial: '  Campo SA  ',
      emailContacto: ' info@campo.com ',
      telefonoContacto: ' +54 11 5555-5555 ',
      idLicencia: 77,
      idCampania: 9,
      tieneLogo: true
    });

    assert.deepEqual(resultado, {
      valido: true,
      errores: [],
      payload: {
        nombreComercial: 'Campo SA',
        emailContacto: 'info@campo.com',
        telefonoContacto: '+54 11 5555-5555',
        colorPrimario: '',
        colorSecundario: '',
        textoPie: ''
      }
    });
    assert.deepEqual(Object.keys(resultado.payload), [
      'nombreComercial',
      'emailContacto',
      'telefonoContacto',
      'colorPrimario',
      'colorSecundario',
      'textoPie'
    ]);
  });

  it('devuelve payload null y los errores cuando los datos son inválidos', () => {
    const resultado = core.construirPayloadMarca({ nombreComercial: '', emailContacto: 'mal' });
    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.equal(resultado.errores.length, 2);
  });

  it('construirSolicitudObtenerMarca apunta al GET de la marca', () => {
    assert.deepEqual(core.construirSolicitudObtenerMarca(), {
      url: '/MarcaAsesor/Get',
      type: 'GET',
      dataType: 'json'
    });
  });

  it('arma POST /MarcaAsesor/Guardar con JSON y header X-CSRF-TOKEN', () => {
    const resultado = core.construirSolicitudGuardarMarca(
      { nombreComercial: 'Campo SA', emailContacto: '', telefonoContacto: '' },
      '  token-123  '
    );

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/MarcaAsesor/Guardar');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.contentType, 'application/json');
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(resultado.solicitud.data), {
      nombreComercial: 'Campo SA',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '',
      colorSecundario: '',
      textoPie: ''
    });
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-123' });
    assert.equal(resultado.solicitud.headers.RequestVerificationToken, undefined);
  });

  it('omite el header CSRF si el token falta, está vacío o no es string', () => {
    for (const token of [undefined, null, '', '   ', 123, {}, false]) {
      const resultado = core.construirSolicitudGuardarMarca({ nombreComercial: 'Campo SA' }, token);
      assert.equal(resultado.valido, true);
      assert.deepEqual(resultado.solicitud.headers, {});
    }
  });

  it('devuelve solicitud null si los datos son inválidos', () => {
    const resultado = core.construirSolicitudGuardarMarca({ nombreComercial: '  ' }, 'token');
    assert.equal(resultado.valido, false);
    assert.equal(resultado.solicitud, null);
    assert.deepEqual(resultado.errores, ['Ingresá el nombre comercial de la marca.']);
  });
});

describe('logo: FormData, solicitudes y URL', () => {
  it('construirFormDataLogo arma FormData con el campo logo', () => {
    FakeFormData.instancias.length = 0;
    const archivo = { name: 'logo.png', size: 10 };
    const resultado = core.construirFormDataLogo(archivo, FakeFormData);

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.ok(resultado.formData instanceof FakeFormData);
    assert.deepEqual(resultado.formData.entries, [['logo', archivo]]);
    assert.equal(FakeFormData.instancias.length, 1);
  });

  it('construirFormDataLogo valida archivo y FormData', () => {
    FakeFormData.instancias.length = 0;
    assert.deepEqual(core.construirFormDataLogo(null, FakeFormData), {
      valido: false,
      formData: null,
      errores: ['Seleccioná una imagen para el logo.']
    });
    assert.deepEqual(core.construirFormDataLogo('logo.png', FakeFormData), {
      valido: false,
      formData: null,
      errores: ['Seleccioná una imagen para el logo.']
    });
    for (const impl of [undefined, null, 'FormData', 1]) {
      assert.deepEqual(core.construirFormDataLogo({ name: 'logo.png' }, impl), {
        valido: false,
        formData: null,
        errores: ['No se pudo preparar el logo para enviar.']
      });
    }
    assert.deepEqual(core.construirFormDataLogo(null, null), {
      valido: false,
      formData: null,
      errores: ['Seleccioná una imagen para el logo.', 'No se pudo preparar el logo para enviar.']
    });
    assert.equal(FakeFormData.instancias.length, 0);
  });

  it('arma POST multipart /MarcaAsesor/SubirLogo con header CSRF', () => {
    FakeFormData.instancias.length = 0;
    const archivo = { name: 'logo.png', size: 10, type: 'image/png' };
    const resultado = core.construirSolicitudSubirLogo(archivo, ' token-subir ', FakeFormData);

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/MarcaAsesor/SubirLogo');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.processData, false);
    assert.equal(resultado.solicitud.contentType, false);
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.ok(resultado.solicitud.data instanceof FakeFormData);
    assert.deepEqual(resultado.solicitud.data.entries, [['logo', archivo]]);
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-subir' });

    const sinToken = core.construirSolicitudSubirLogo(archivo, undefined, FakeFormData);
    assert.deepEqual(sinToken.solicitud.headers, {});
  });

  it('devuelve solicitud null si el logo o FormData son inválidos', () => {
    const invalido = core.construirSolicitudSubirLogo({ name: 'logo.gif', size: 10 }, 'token', FakeFormData);
    assert.equal(invalido.valido, false);
    assert.equal(invalido.solicitud, null);
    assert.deepEqual(invalido.errores, ['Formato no soportado. Usá PNG, JPG o WebP.']);

    const sinFormData = core.construirSolicitudSubirLogo({ name: 'logo.png', size: 10 }, 'token', undefined);
    assert.equal(sinFormData.valido, false);
    assert.equal(sinFormData.solicitud, null);
    assert.deepEqual(sinFormData.errores, ['No se pudo preparar el logo para enviar.']);
  });

  it('arma DELETE /MarcaAsesor/EliminarLogo con header CSRF', () => {
    const resultado = core.construirSolicitudEliminarLogo(' token-del ');
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.deepEqual(resultado.solicitud, {
      url: '/MarcaAsesor/EliminarLogo',
      type: 'DELETE',
      dataType: 'json',
      headers: { 'X-CSRF-TOKEN': 'token-del' }
    });
    assert.deepEqual(core.construirSolicitudEliminarLogo(undefined).solicitud.headers, {});
  });

  it('construirUrlLogo devuelve vacío sin logo y versiona el resto', () => {
    for (const tieneLogo of [false, undefined, null, 'true', 0]) {
      assert.equal(core.construirUrlLogo(tieneLogo, '3'), '');
    }
    for (const version of ['', '   ', undefined, null]) {
      assert.equal(core.construirUrlLogo(true, version), '/MarcaAsesor/Logo');
    }
    assert.equal(core.construirUrlLogo(true, '3'), '/MarcaAsesor/Logo?v=3');
    assert.equal(core.construirUrlLogo(true, 'v 1&x'), '/MarcaAsesor/Logo?v=v%201%26x');
    assert.equal(core.construirUrlLogo(true, 12), '/MarcaAsesor/Logo?v=12');
  });
});

describe('interpretarMarca y normalizarMarca', () => {
  it('rechaza respuestas inválidas o success false con mensaje', () => {
    for (const entrada of [null, undefined, 'x', {}, { success: false }]) {
      assert.deepEqual(core.interpretarMarca(entrada), {
        ok: false,
        mensaje: 'No se pudo procesar la marca del asesor.',
        marca: null
      });
    }
    assert.deepEqual(core.interpretarMarca({ success: false, message: 'Sin permisos' }), {
      ok: false,
      mensaje: 'Sin permisos',
      marca: null
    });
  });

  it('normaliza una respuesta exitosa con y sin object', () => {
    assert.deepEqual(core.interpretarMarca({ success: true }), {
      ok: true,
      mensaje: '',
      marca: null
    });
    assert.deepEqual(core.interpretarMarca({ success: true, message: '', object: [] }), {
      ok: true,
      mensaje: '',
      marca: null
    });
    assert.deepEqual(core.interpretarMarca({ success: true, message: '', object: 'x' }), {
      ok: true,
      mensaje: '',
      marca: null
    });

    assert.deepEqual(core.interpretarMarca({
      success: true,
      message: 'Marca guardada',
      object: {
        nombreComercial: 'Campo SA',
        emailContacto: 'info@campo.com',
        telefonoContacto: '+54 11',
        colorPrimario: '#0D6EFD',
        colorSecundario: '#6C757D',
        textoPie: 'Pie',
        tieneLogo: true,
        logoVersion: 3
      }
    }), {
      ok: true,
      mensaje: 'Marca guardada',
      marca: {
        nombreComercial: 'Campo SA',
        emailContacto: 'info@campo.com',
        telefonoContacto: '+54 11',
        colorPrimario: '#0D6EFD',
        colorSecundario: '#6C757D',
        textoPie: 'Pie',
        tieneLogo: true,
        logoVersion: '3'
      }
    });

    assert.deepEqual(core.interpretarMarca({
      success: true,
      object: { nombreComercial: null, tieneLogo: false }
    }), {
      ok: true,
      mensaje: '',
      marca: {
        nombreComercial: '',
        emailContacto: '',
        telefonoContacto: '',
        colorPrimario: '',
        colorSecundario: '',
        textoPie: '',
        tieneLogo: false,
        logoVersion: ''
      }
    });
  });

  it('normalizarMarca tolera entradas inválidas y valores nulos', () => {
    const vacia = {
      nombreComercial: '',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '',
      colorSecundario: '',
      textoPie: '',
      tieneLogo: false,
      logoVersion: ''
    };
    for (const entrada of [null, undefined, 'x', [], 5]) {
      assert.deepEqual(core.normalizarMarca(entrada), vacia);
    }
    assert.deepEqual(core.normalizarMarca({ logoVersion: 0, tieneLogo: 'true' }), {
      nombreComercial: '',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '',
      colorSecundario: '',
      textoPie: '',
      tieneLogo: false,
      logoVersion: '0'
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

function crearEntornoVista() {
  const state = {
    ready: [],
    handlers: [],
    ajax: [],
    valores: {},
    textos: {},
    clases: {},
    attrs: {},
    errores: [],
    exitos: [],
    cargas: [],
    cierres: 0,
    confirmaciones: [],
    confirmResultado: { isConfirmed: true },
    formValido: true,
    formClasses: new Set(),
    archivoFiles: [],
    onAjax: null
  };

  function clasesDe(selector) {
    if (!state.clases[selector]) state.clases[selector] = new Set();
    return state.clases[selector];
  }

  function attrsDe(selector) {
    if (!state.attrs[selector]) state.attrs[selector] = {};
    return state.attrs[selector];
  }

  function crearWrapper(selector) {
    const wrapper = {
      on(eventos, handler) {
        state.handlers.push({ selector, eventos, handler });
        return wrapper;
      },
      val(valor) {
        if (arguments.length === 0) {
          if (selector === 'input[name="__RequestVerificationToken"]') return 'token-csrf';
          return state.valores[selector] || '';
        }
        state.valores[selector] = valor;
        return wrapper;
      },
      text(valor) {
        if (arguments.length === 0) return state.textos[selector] || '';
        state.textos[selector] = valor;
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
      attr(nombre, valor) {
        if (arguments.length === 1) return attrsDe(selector)[nombre];
        attrsDe(selector)[nombre] = valor;
        return wrapper;
      },
      removeAttr(nombre) {
        delete attrsDe(selector)[nombre];
        return wrapper;
      }
    };
    return wrapper;
  }

  function fakeJQuery(selector) {
    if (selector === documento) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        },
        on() {
          return this;
        }
      };
    }
    return crearWrapper(typeof selector === 'string' ? selector : '#node');
  }

  fakeJQuery.ajax = function (opciones) {
    state.ajax.push(opciones);
    const resultado = state.onAjax ? state.onAjax(opciones, state) : { ok: { success: true, object: {} } };
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
  };

  const documento = {
    getElementById(id) {
      if (id === 'formMarcaAsesor') {
        return {
          checkValidity: () => state.formValido,
          classList: {
            add(clase) {
              state.formClasses.add(clase);
            }
          }
        };
      }
      if (id === 'archivoLogo') {
        return {
          get files() {
            return state.archivoFiles;
          }
        };
      }
      return null;
    }
  };

  const ventana = {
    MarcaAsesorCore: core,
    FormData: FakeFormData,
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
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve(state.confirmResultado);
    }
  };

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
    handler(selector, evento) {
      const registro = state.handlers.find((h) => h.selector === selector && h.eventos.includes(evento));
      return registro ? registro.handler : null;
    },
    llamadas(url) {
      return state.ajax.filter((c) => c.url === url);
    }
  };
}

function respuestaMarca(overrides = {}) {
  return {
    success: true,
    message: 'OK',
    object: {
      nombreComercial: 'Campo SA',
      emailContacto: 'info@campo.com',
      telefonoContacto: '+54 11 5555-5555',
      tieneLogo: true,
      logoVersion: '7',
      ...overrides
    }
  };
}

describe('marcaAsesor.js: carga, guardado y logo', () => {
  it('al iniciar carga la marca y muestra el logo versionado', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: respuestaMarca() });

    entorno.ejecutarReady();

    assert.equal(entorno.state.ajax.length, 1);
    assert.equal(entorno.state.ajax[0].url, '/MarcaAsesor/Get');
    assert.equal(entorno.state.ajax[0].type, 'GET');
    assert.equal(entorno.state.valores['#nombreComercial'], 'Campo SA');
    assert.equal(entorno.state.valores['#emailContacto'], 'info@campo.com');
    assert.equal(entorno.state.valores['#telefonoContacto'], '+54 11 5555-5555');
    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, '/MarcaAsesor/Logo?v=7');
    assert.equal(entorno.state.clases['#marcaLogoPreview'].has('d-none'), false);
    assert.equal(entorno.state.clases['#marcaLogoVacio'].has('d-none'), true);
    assert.equal(entorno.state.clases['#btnEliminarLogo'].has('d-none'), false);

    // Una segunda inicialización no repite la carga.
    entorno.ventana.MarcaAsesor.inicializar();
    assert.equal(entorno.state.ajax.length, 1);
  });

  it('oculta el preview cuando la marca no tiene logo', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({
      ok: respuestaMarca({ tieneLogo: false, logoVersion: '' })
    });

    entorno.ejecutarReady();

    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, undefined);
    assert.equal(entorno.state.clases['#marcaLogoPreview'].has('d-none'), true);
    assert.equal(entorno.state.clases['#marcaLogoVacio'].has('d-none'), false);
    assert.equal(entorno.state.clases['#btnEliminarLogo'].has('d-none'), true);
  });

  it('notifica errores de carga (respuesta y error de red)', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: { success: false, message: 'Sin permisos' } });
    entorno.ejecutarReady();
    assert.deepEqual(entorno.state.errores, ['Sin permisos']);
    assert.equal(entorno.state.clases['#marcaAsesorAlerta'].has('alert-danger'), true);
    assert.equal(entorno.state.textos['#marcaAsesorAlerta'], 'Sin permisos');

    const entornoRed = crearEntornoVista();
    entornoRed.state.onAjax = () => ({ error: { responseJSON: { message: 'Error de red' } } });
    entornoRed.ejecutarReady();
    assert.deepEqual(entornoRed.state.errores, ['Error de red']);
  });

  it('guardarMarca valida el formulario, arma el payload y muestra éxito', () => {
    const entorno = crearEntornoVista();
    let respuestas = 0;
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') {
        return { ok: respuestaMarca({ tieneLogo: false, logoVersion: '' }) };
      }
      respuestas += 1;
      return {
        ok: {
          success: true,
          message: 'Marca actualizada',
          object: {
            nombreComercial: 'Nueva Marca',
            emailContacto: 'nuevo@ejemplo.com',
            telefonoContacto: '11 4444-4444',
            tieneLogo: true,
            logoVersion: '2'
          }
        }
      };
    };

    entorno.ejecutarReady();
    entorno.state.valores['#nombreComercial'] = '  Nueva Marca  ';
    entorno.state.valores['#emailContacto'] = 'nuevo@ejemplo.com';
    entorno.state.valores['#telefonoContacto'] = '11 4444-4444';

    const submit = entorno.handler('#formMarcaAsesor', 'submit');
    let preventDefaultLlamado = false;
    submit({ preventDefault() { preventDefaultLlamado = true; } });

    assert.equal(preventDefaultLlamado, true);
    assert.equal(respuestas, 1);
    const guardar = entorno.llamadas('/MarcaAsesor/Guardar')[0];
    assert.equal(guardar.type, 'POST');
    assert.equal(guardar.contentType, 'application/json');
    assert.equal(guardar.dataType, 'json');
    assert.deepEqual(JSON.parse(guardar.data), {
      nombreComercial: 'Nueva Marca',
      emailContacto: 'nuevo@ejemplo.com',
      telefonoContacto: '11 4444-4444',
      colorPrimario: '',
      colorSecundario: '',
      textoPie: ''
    });
    assert.deepEqual(guardar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.cargas.length, 1);
    assert.ok(entorno.state.cierres >= 1);
    assert.equal(entorno.state.valores['#nombreComercial'], 'Nueva Marca');
    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, '/MarcaAsesor/Logo?v=2');
    assert.deepEqual(entorno.state.exitos, ['Marca actualizada']);
    assert.equal(entorno.state.textos['#marcaAsesorAlerta'], 'Marca actualizada');
    assert.equal(entorno.state.clases['#marcaAsesorAlerta'].has('alert-success'), true);
  });

  it('guardarMarca no envía AJAX si el formulario o los datos son inválidos', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: respuestaMarca() });
    entorno.ejecutarReady();
    const totalInicial = entorno.state.ajax.length;

    entorno.state.formValido = false;
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.ajax.length, totalInicial);
    assert.equal(entorno.state.formClasses.has('was-validated'), true);

    entorno.state.formValido = true;
    entorno.state.valores['#nombreComercial'] = '   ';
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.ajax.length, totalInicial);
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /nombre comercial/);
  });

  it('guardarMarca maneja error de backend, error de red y respuesta sin object', () => {
    const entorno = crearEntornoVista();
    let modo = 'error-negocio';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') return { ok: respuestaMarca() };
      if (modo === 'error-negocio') return { ok: { success: false, message: 'No permitido' } };
      if (modo === 'error-red') return { error: { responseJSON: { message: 'Servidor caído' } } };
      return { ok: { success: true, message: 'Guardado sin objeto' } };
    };
    entorno.ejecutarReady();
    entorno.state.valores['#nombreComercial'] = 'Campo SA';

    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.errores[0], 'No permitido');

    modo = 'error-red';
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.errores[1], 'Servidor caído');

    modo = 'sin-object';
    const antes = entorno.llamadas('/MarcaAsesor/Get').length;
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.llamadas('/MarcaAsesor/Get').length, antes + 1);
    assert.equal(entorno.state.exitos[0], 'Guardado sin objeto');
  });

  it('subirLogo valida el archivo y envía multipart; al cambiar archivo avisa errores', () => {
    const entorno = crearEntornoVista();
    let modoSubida = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') {
        return { ok: respuestaMarca({ tieneLogo: false, logoVersion: '' }) };
      }
      if (modoSubida === 'error') return { error: { responseJSON: { message: 'Logo rechazado' } } };
      if (modoSubida === 'sin-object') return { ok: { success: true, message: 'Logo guardado' } };
      return {
        ok: {
          success: true,
          message: 'Logo actualizado',
          object: {
            nombreComercial: 'Campo SA',
            emailContacto: '',
            telefonoContacto: '',
            tieneLogo: true,
            logoVersion: '9'
          }
        }
      };
    };
    entorno.ejecutarReady();

    // Sin archivo seleccionado no llama al backend.
    entorno.ventana.MarcaAsesor.subirLogo();
    assert.equal(entorno.state.errores[0], 'Seleccioná una imagen para el logo.');
    assert.equal(entorno.state.ajax.filter((c) => c.url === '/MarcaAsesor/SubirLogo').length, 0);

    // Cambio de archivo inválido y luego válido.
    entorno.state.archivoFiles = [{ name: 'logo.gif', size: 10, type: 'image/gif' }];
    const change = entorno.handler('#archivoLogo', 'change');
    change();
    assert.equal(entorno.state.clases['#marcaAsesorAlerta'].has('alert-warning'), true);
    assert.match(entorno.state.textos['#marcaAsesorAlerta'], /Formato no soportado/);

    const archivo = { name: 'logo.png', size: 10, type: 'image/png' };
    entorno.state.archivoFiles = [archivo];
    change();
    assert.equal(entorno.state.clases['#marcaAsesorAlerta'].has('d-none'), true);

    // Subida exitosa con FormData y actualización del preview.
    entorno.state.archivoFiles = [archivo];
    entorno.ventana.MarcaAsesor.subirLogo();
    const subida = entorno.llamadas('/MarcaAsesor/SubirLogo')[0];
    assert.equal(subida.type, 'POST');
    assert.equal(subida.processData, false);
    assert.equal(subida.contentType, false);
    assert.equal(subida.dataType, 'json');
    assert.ok(subida.data instanceof FakeFormData);
    assert.deepEqual(subida.data.entries, [['logo', archivo]]);
    assert.deepEqual(subida.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, '/MarcaAsesor/Logo?v=9');
    assert.equal(entorno.state.clases['#btnEliminarLogo'].has('d-none'), false);
    assert.equal(entorno.state.valores['#archivoLogo'], '');
    assert.deepEqual(entorno.state.exitos, ['Logo actualizado']);

    // Error de red y respuesta sin object.
    modoSubida = 'error';
    entorno.state.archivoFiles = [archivo];
    entorno.ventana.MarcaAsesor.subirLogo();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Logo rechazado');

    modoSubida = 'sin-object';
    entorno.state.archivoFiles = [archivo];
    const antesGet = entorno.llamadas('/MarcaAsesor/Get').length;
    entorno.ventana.MarcaAsesor.subirLogo();
    assert.equal(entorno.llamadas('/MarcaAsesor/Get').length, antesGet + 1);
  });

  it('eliminarLogo requiere logo, confirma y envía DELETE', async () => {
    const entorno = crearEntornoVista();
    let tieneLogo = false;
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') {
        return { ok: respuestaMarca({ tieneLogo, logoVersion: tieneLogo ? '4' : '' }) };
      }
      if (modo === 'error') return { error: { responseJSON: { message: 'No se pudo borrar' } } };
      if (modo === 'negocio') return { ok: { success: false, message: 'Logo bloqueado' } };
      if (modo === 'sin-object') return { ok: { success: true, message: 'Logo quitado' } };
      return {
        ok: {
          success: true,
          message: 'Logo eliminado',
          object: {
            nombreComercial: 'Campo SA',
            emailContacto: '',
            telefonoContacto: '',
            tieneLogo: false,
            logoVersion: ''
          }
        }
      };
    };

    entorno.ejecutarReady();
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 0);

    tieneLogo = true;
    entorno.ventana.MarcaAsesor.cargarMarca();
    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, '/MarcaAsesor/Logo?v=4');

    // Cancelar la confirmación no envía el DELETE.
    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.llamadas('/MarcaAsesor/EliminarLogo').length, 0);

    // Confirmar envía DELETE y oculta el preview.
    entorno.state.confirmResultado = { isConfirmed: true };
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    const eliminar = entorno.llamadas('/MarcaAsesor/EliminarLogo')[0];
    assert.equal(eliminar.type, 'DELETE');
    assert.equal(eliminar.dataType, 'json');
    assert.deepEqual(eliminar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.attrs['#marcaLogoPreview'].src, undefined);
    assert.equal(entorno.state.clases['#marcaLogoPreview'].has('d-none'), true);
    assert.equal(entorno.state.clases['#btnEliminarLogo'].has('d-none'), true);
    assert.ok(entorno.state.exitos.includes('Logo eliminado'));

    // Error de red en DELETE (se recarga el logo antes de reintentar).
    modo = 'error';
    entorno.ventana.MarcaAsesor.cargarMarca();
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se pudo borrar');

    // Error de negocio en DELETE.
    modo = 'negocio';
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Logo bloqueado');

    // Respuesta sin object recarga la marca.
    modo = 'sin-object';
    const antesGet = entorno.llamadas('/MarcaAsesor/Get').length;
    entorno.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entorno.llamadas('/MarcaAsesor/Get').length, antesGet + 1);
  });

  it('cubre submit del logo, archivo vacío, error de negocio y fallbacks', async () => {
    const entorno = crearEntornoVista();
    delete entorno.ventana.cerrarAlertas;
    entorno.state.swalClose = 0;
    entorno.ventana.Swal = {
      close() {
        entorno.state.swalClose += 1;
      }
    };
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') {
        return { ok: respuestaMarca({ tieneLogo: false, logoVersion: '' }) };
      }
      if (modo === 'negocio') return { ok: { success: false, message: 'Logo inválido' } };
      return {
        ok: {
          success: true,
          message: 'Logo guardado',
          object: {
            nombreComercial: 'Campo SA',
            emailContacto: '',
            telefonoContacto: '',
            tieneLogo: true,
            logoVersion: '5'
          }
        }
      };
    };
    entorno.ejecutarReady();

    // Cambio de archivo sin archivos seleccionados: no hace nada.
    const erroresAntes = entorno.state.errores.length;
    entorno.handler('#archivoLogo', 'change')();
    assert.equal(entorno.state.errores.length, erroresAntes);

    // Submit del form de logo sin archivo: error de validación.
    const submitLogo = entorno.handler('#formLogoMarca', 'submit');
    let preventDefaultLlamado = false;
    submitLogo({ preventDefault() { preventDefaultLlamado = true; } });
    assert.equal(preventDefaultLlamado, true);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Seleccioná una imagen para el logo.');

    // Error de negocio al subir el logo.
    modo = 'negocio';
    entorno.state.archivoFiles = [{ name: 'logo.png', size: 10, type: 'image/png' }];
    entorno.handler('#btnSubirLogo', 'click')();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Logo inválido');
    assert.equal(entorno.state.swalClose, 1);

    // Éxito con Swal como fallback de ocultarCarga.
    modo = 'ok';
    entorno.ventana.MarcaAsesor.subirLogo();
    assert.equal(entorno.state.swalClose, 2);

    // Si la carga inicial falla, actualizarLogo parte de una marca vacía.
    const entornoSinMarca = crearEntornoVista();
    let primera = true;
    entornoSinMarca.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get' && primera) {
        primera = false;
        return { ok: { success: false, message: 'Sin marca' } };
      }
      if (opciones.url === '/MarcaAsesor/SubirLogo') {
        return {
          ok: {
            success: true,
            message: 'Logo subido',
            object: { tieneLogo: true, logoVersion: '8' }
          }
        };
      }
      return { ok: respuestaMarca() };
    };
    entornoSinMarca.ejecutarReady();
    entornoSinMarca.state.archivoFiles = [{ name: 'logo.png', size: 10, type: 'image/png' }];
    entornoSinMarca.ventana.MarcaAsesor.subirLogo();
    assert.equal(entornoSinMarca.state.attrs['#marcaLogoPreview'].src, '/MarcaAsesor/Logo?v=8');

    // Confirmación no disponible: no envía el DELETE.
    const entornoSinConfirmacion = crearEntornoVista();
    entornoSinConfirmacion.state.onAjax = () => ({ ok: respuestaMarca({ tieneLogo: true }) });
    entornoSinConfirmacion.ejecutarReady();
    delete entornoSinConfirmacion.ventana.mostrarConfirmacion;
    entornoSinConfirmacion.ventana.MarcaAsesor.eliminarLogo();
    await flush();
    assert.equal(entornoSinConfirmacion.llamadas('/MarcaAsesor/EliminarLogo').length, 0);
  });
});

describe('guardas estáticas de la vista y scripts', () => {
  test('la vista usa el layout existente, antiforgery y scripts versionados', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Marca del asesor"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/marcaAsesor-core\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/marcaAsesor\.js"\s+asp-append-version="true"><\/script>/
    );
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /id="nombreComercial"/);
    assert.match(fuenteVista, /id="emailContacto"/);
    assert.match(fuenteVista, /id="telefonoContacto"/);
    assert.match(fuenteVista, /id="archivoLogo"[^>]*accept="image\/png,image\/jpeg,image\/webp"/);
    assert.match(fuenteVista, /id="marcaLogoPreview"/);
    assert.match(fuenteVista, /id="btnSubirLogo"/);
    assert.match(fuenteVista, /id="btnEliminarLogo"/);
    assert.ok(fs.existsSync(RUTA_CORE));
    assert.ok(fs.existsSync(RUTA_JS));
  });

  test('la vista es compatible con CSP: sin scripts inline, on*, style tags ni CDN', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
  });

  test('marcaAsesor.js usa $.ajax, FormData y helpers sin fetch, innerHTML ni .html()', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);

    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /window\.MarcaAsesorCore/);
    assert.match(fuenteJs, /construirSolicitudObtenerMarca\(/);
    assert.match(fuenteJs, /construirSolicitudGuardarMarca\(/);
    assert.match(fuenteJs, /construirSolicitudSubirLogo\(/);
    assert.match(fuenteJs, /construirSolicitudEliminarLogo\(/);
    assert.match(fuenteJs, /window\.FormData/);
    assert.match(fuenteJs, /processData:\s*armado\.solicitud\.processData/);
    assert.match(fuenteJs, /contentType:\s*armado\.solicitud\.contentType/);
    assert.match(fuenteJs, /window\.mostrarConfirmacion\(/);
    assert.match(fuenteJs, /window\.mostrarError\(/);
    assert.match(fuenteJs, /window\.mostrarExito\(/);
    assert.match(fuenteJs, /window\.mostrarLoading\(/);
    assert.match(fuenteJs, /window\.cerrarAlertas\(/);
    assert.match(fuenteJs, /\.text\(/);
    assert.match(fuenteJs, /\.attr\('src',\s*url\)/);
  });

  test('marcaAsesor-core.js es puro y usa el header CSRF correcto', () => {
    assert.doesNotMatch(fuenteCore, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCore, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCore, /\.html\s*\(/);
    assert.doesNotMatch(fuenteCore, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCore, /\bdocument\./);
    assert.doesNotMatch(fuenteCore, /\bwindow\./);
    assert.doesNotMatch(fuenteCore, /jQuery\s*\(|\$\(/);
    assert.doesNotMatch(fuenteCore, /RequestVerificationToken/);
    assert.match(fuenteCore, /'X-CSRF-TOKEN'/);
    assert.match(fuenteCore, /'\/MarcaAsesor\/Get'/);
    assert.match(fuenteCore, /'\/MarcaAsesor\/Guardar'/);
    assert.match(fuenteCore, /'\/MarcaAsesor\/SubirLogo'/);
    assert.match(fuenteCore, /'\/MarcaAsesor\/EliminarLogo'/);
    assert.match(fuenteCore, /'\/MarcaAsesor\/Logo/);
    assert.doesNotMatch(fuenteCore, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });
});
