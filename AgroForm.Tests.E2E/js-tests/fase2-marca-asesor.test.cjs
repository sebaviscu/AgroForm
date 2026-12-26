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

const core = require(RUTA_CORE);
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');

function FakeFormData() {
  this.entries = [];
  FakeFormData.instancias.push(this);
}
FakeFormData.instancias = [];
FakeFormData.prototype.append = function (clave, valor) {
  this.entries.push([clave, valor]);
};

describe('marcaAsesor: colores y texto del pie', () => {
  it('normalizarColorHex acepta #RGB y #RRGGBB, expande y pasa a mayúsculas', () => {
    assert.equal(core.normalizarColorHex('#abc'), '#AABBCC');
    assert.equal(core.normalizarColorHex('  #AbC  '), '#AABBCC');
    assert.equal(core.normalizarColorHex('#0d6efd'), '#0D6EFD');
    assert.equal(core.normalizarColorHex('#FFFFFF'), '#FFFFFF');
    assert.equal(core.normalizarColorHex('#000'), '#000000');
    assert.equal(core.normalizarColorHex(''), '');
    assert.equal(core.normalizarColorHex('   '), '');
    assert.equal(core.normalizarColorHex(null), '');
    assert.equal(core.normalizarColorHex(undefined), '');
  });

  it('normalizarColorHex rechaza formatos inválidos', () => {
    for (const invalido of ['red', '#12', '#12345', '#1234567', '123456', '#GGGGGG', '#12g45h', 'rgb(0,0,0)', '#abcd']) {
      assert.equal(core.normalizarColorHex(invalido), null, `Debía rechazar ${invalido}`);
    }
  });

  it('validarMarca normaliza colores válidos y texto del pie', () => {
    const resultado = core.validarMarca({
      nombreComercial: 'Campo SA',
      colorPrimario: ' #abc ',
      colorSecundario: '#0d6efd',
      textoPie: '  Pie del informe  '
    });

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.colorPrimario, '#AABBCC');
    assert.equal(resultado.colorSecundario, '#0D6EFD');
    assert.equal(resultado.textoPie, 'Pie del informe');
  });

  it('validarMarca rechaza colores inválidos en cualquiera de los dos campos', () => {
    const primario = core.validarMarca({ nombreComercial: 'Campo', colorPrimario: 'red' });
    assert.equal(primario.valido, false);
    assert.deepEqual(primario.errores, ['El color primario debe ser un color hexadecimal válido (#RGB o #RRGGBB).']);
    assert.equal(primario.colorPrimario, '');

    const secundario = core.validarMarca({ nombreComercial: 'Campo', colorSecundario: '#12345' });
    assert.equal(secundario.valido, false);
    assert.deepEqual(secundario.errores, ['El color secundario debe ser un color hexadecimal válido (#RGB o #RRGGBB).']);
    assert.equal(secundario.colorSecundario, '');

    const ambos = core.validarMarca({
      nombreComercial: 'Campo',
      colorPrimario: 'malo',
      colorSecundario: 'malo'
    });
    assert.equal(ambos.valido, false);
    assert.equal(ambos.errores.length, 2);
  });

  it('validarMarca permite colores vacíos, blancos y negros básicos', () => {
    for (const datos of [
      { nombreComercial: 'Campo', colorPrimario: '', colorSecundario: '' },
      { nombreComercial: 'Campo', colorPrimario: '#FFF', colorSecundario: '#000' },
      { nombreComercial: 'Campo', colorPrimario: '#ffffff', colorSecundario: '#000000' }
    ]) {
      assert.equal(core.validarMarca(datos).valido, true);
    }
  });

  it('validarMarca valida longitud y caracteres de control en textoPie', () => {
    assert.equal(core.validarMarca({ nombreComercial: 'Campo', textoPie: 'x'.repeat(500) }).valido, true);

    const largo = core.validarMarca({ nombreComercial: 'Campo', textoPie: 'x'.repeat(501) });
    assert.equal(largo.valido, false);
    assert.deepEqual(largo.errores, ['El texto del pie no puede superar los 500 caracteres.']);

    for (const control of ['Pie\nlinea', 'Pie\tlinea', 'Pie\u0001control']) {
      const resultado = core.validarMarca({ nombreComercial: 'Campo', textoPie: control });
      assert.equal(resultado.valido, false);
      assert.ok(resultado.errores.includes('El texto del pie contiene caracteres inválidos.'));
    }

    const combinado = core.validarMarca({ nombreComercial: 'Campo', textoPie: 'x'.repeat(501) + '\ny' });
    assert.deepEqual(combinado.errores, [
      'El texto del pie no puede superar los 500 caracteres.',
      'El texto del pie contiene caracteres inválidos.'
    ]);
  });

  it('el payload incluye color y texto pero nunca datos de tenant', () => {
    const resultado = core.construirPayloadMarca({
      nombreComercial: 'Campo SA',
      colorPrimario: '#abc',
      colorSecundario: '#123456',
      textoPie: '<img src=x onerror=alert(1)>',
      idLicencia: 5,
      idCampania: 8
    });

    assert.equal(resultado.valido, true);
    assert.deepEqual(Object.keys(resultado.payload), [
      'nombreComercial',
      'emailContacto',
      'telefonoContacto',
      'colorPrimario',
      'colorSecundario',
      'textoPie'
    ]);
    assert.equal(resultado.payload.colorPrimario, '#AABBCC');
    assert.equal(resultado.payload.colorSecundario, '#123456');
    assert.equal(resultado.payload.textoPie, '<img src=x onerror=alert(1)>');
    assert.equal(resultado.payload.idLicencia, undefined);

    const invalido = core.construirPayloadMarca({ nombreComercial: 'Campo', colorPrimario: 'x' });
    assert.equal(invalido.valido, false);
    assert.equal(invalido.payload, null);
  });

  it('la solicitud de guardado envía los campos nuevos con CSRF', () => {
    const resultado = core.construirSolicitudGuardarMarca({
      nombreComercial: 'Campo SA',
      colorPrimario: '#fff',
      colorSecundario: '#000000',
      textoPie: 'Pie'
    }, ' token-1 ');

    assert.equal(resultado.valido, true);
    assert.deepEqual(JSON.parse(resultado.solicitud.data), {
      nombreComercial: 'Campo SA',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '#FFFFFF',
      colorSecundario: '#000000',
      textoPie: 'Pie'
    });
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token-1' });
  });

  it('normalizarMarca e interpretarMarca exponen color y texto', () => {
    const marca = core.normalizarMarca({
      nombreComercial: 'Campo',
      colorPrimario: '#0D6EFD',
      colorSecundario: '#6C757D',
      textoPie: 'Pie'
    });
    assert.equal(marca.colorPrimario, '#0D6EFD');
    assert.equal(marca.colorSecundario, '#6C757D');
    assert.equal(marca.textoPie, 'Pie');

    const respuesta = core.interpretarMarca({
      success: true,
      object: { nombreComercial: 'Campo', colorPrimario: '#ABC', textoPie: '<b>Pie</b>' }
    });
    assert.equal(respuesta.ok, true);
    assert.equal(respuesta.marca.colorPrimario, '#ABC');
    assert.equal(respuesta.marca.textoPie, '<b>Pie</b>');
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
        state.handlers.push({ selector, eventos: String(eventos), handler });
        return wrapper;
      },
      val(valor) {
        if (arguments.length === 0) {
          if (selector === 'input[name="__RequestVerificationToken"]') return 'token-csrf';
          return state.valores[selector] !== undefined ? state.valores[selector] : '';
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
      return Promise.resolve({ isConfirmed: true, mensaje, titulo });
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
      colorPrimario: '#0D6EFD',
      colorSecundario: '#6C757D',
      textoPie: 'Pie',
      tieneLogo: true,
      logoVersion: '7',
      ...overrides
    }
  };
}

describe('marcaAsesor.js: colores y texto en el formulario', () => {
  it('carga los colores y el texto en los campos y sincroniza los pickers', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: respuestaMarca() });

    entorno.ejecutarReady();

    assert.equal(entorno.state.valores['#colorPrimario'], '#0D6EFD');
    assert.equal(entorno.state.valores['#colorSecundario'], '#6C757D');
    assert.equal(entorno.state.valores['#textoPie'], 'Pie');
    assert.equal(entorno.state.valores['#colorPrimarioPicker'], '#0d6efd');
    assert.equal(entorno.state.valores['#colorSecundarioPicker'], '#6c757d');
  });

  it('sincroniza picker y texto en ambos sentidos y limpia con los botones', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: respuestaMarca({ colorPrimario: '', colorSecundario: '' }) });
    entorno.ejecutarReady();

    entorno.state.valores['#colorPrimarioPicker'] = '#aabbcc';
    entorno.handler('#colorPrimarioPicker', 'input')();
    assert.equal(entorno.state.valores['#colorPrimario'], '#AABBCC');

    entorno.state.valores['#colorPrimario'] = '#123';
    entorno.handler('#colorPrimario', 'input')();
    assert.equal(entorno.state.valores['#colorPrimarioPicker'], '#112233');

    entorno.state.valores['#colorPrimario'] = 'invalido';
    entorno.handler('#colorPrimario', 'change')();
    assert.equal(entorno.state.valores['#colorPrimarioPicker'], '#112233');

    entorno.state.valores['#colorSecundarioPicker'] = '#000000';
    entorno.handler('#colorSecundarioPicker', 'input')();
    assert.equal(entorno.state.valores['#colorSecundario'], '#000000');

    entorno.state.valores['#colorSecundario'] = '#fff';
    entorno.handler('#colorSecundario', 'change')();
    assert.equal(entorno.state.valores['#colorSecundarioPicker'], '#ffffff');

    entorno.state.valores['#colorSecundario'] = 'zzz';
    entorno.handler('#colorSecundario', 'change')();
    assert.equal(entorno.state.valores['#colorSecundarioPicker'], '#ffffff');

    entorno.handler('#btnLimpiarColorPrimario', 'click')();
    assert.equal(entorno.state.valores['#colorPrimario'], '');
    entorno.handler('#btnLimpiarColorSecundario', 'click')();
    assert.equal(entorno.state.valores['#colorSecundario'], '');
  });

  it('guarda colores normalizados y texto, y maneja errores de validación y red', () => {
    const entorno = crearEntornoVista();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/MarcaAsesor/Get') return { ok: respuestaMarca({ tieneLogo: false }) };
      if (modo === 'red') return { error: { responseJSON: { message: 'Servidor caído' } } };
      return {
        ok: {
          success: true,
          message: 'Marca actualizada',
          object: respuestaMarca({
            nombreComercial: 'Nuevo',
            colorPrimario: '#AABBCC',
            colorSecundario: '',
            textoPie: 'Pie nuevo'
          }).object
        }
      };
    };
    entorno.ejecutarReady();

    entorno.state.valores['#nombreComercial'] = 'Nuevo';
    entorno.state.valores['#emailContacto'] = '';
    entorno.state.valores['#telefonoContacto'] = '';
    entorno.state.valores['#colorPrimario'] = ' #abc ';
    entorno.state.valores['#colorSecundario'] = '';
    entorno.state.valores['#textoPie'] = ' Pie nuevo ';
    entorno.handler('#formMarcaAsesor', 'submit')({ preventDefault() {} });

    const guardar = entorno.state.ajax.find((c) => c.url === '/MarcaAsesor/Guardar');
    assert.ok(guardar);
    assert.deepEqual(JSON.parse(guardar.data), {
      nombreComercial: 'Nuevo',
      emailContacto: '',
      telefonoContacto: '',
      colorPrimario: '#AABBCC',
      colorSecundario: '',
      textoPie: 'Pie nuevo'
    });
    assert.deepEqual(guardar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.deepEqual(entorno.state.exitos, ['Marca actualizada']);
    assert.equal(entorno.state.valores['#colorPrimario'], '#AABBCC');

    entorno.state.valores['#colorPrimario'] = 'red';
    const antes = entorno.state.ajax.length;
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.ajax.length, antes);
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /color primario/);

    entorno.state.valores['#colorPrimario'] = '#fff';
    modo = 'red';
    entorno.ventana.MarcaAsesor.guardarMarca();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');
  });

  it('el mensaje de error se muestra con .text (sin interpretar HTML)', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = () => ({ ok: { success: false, message: '<img src=x onerror=alert(1)>' } });
    entorno.ejecutarReady();

    assert.equal(entorno.state.textos['#marcaAsesorAlerta'], '<img src=x onerror=alert(1)>');
  });
});

describe('guardas estáticas de la vista ampliada', () => {
  test('la vista expone selectores de color, texto del pie y data-*', () => {
    assert.match(fuenteVista, /id="colorPrimario"/);
    assert.match(fuenteVista, /id="colorSecundario"/);
    assert.match(fuenteVista, /id="colorPrimarioPicker"[^>]*data-color-target="#colorPrimario"/);
    assert.match(fuenteVista, /id="colorSecundarioPicker"[^>]*data-color-target="#colorSecundario"/);
    assert.match(fuenteVista, /id="colorPrimario"[^>]*data-color-picker="#colorPrimarioPicker"/);
    assert.match(fuenteVista, /id="btnLimpiarColorPrimario"[^>]*data-color-clear="#colorPrimario"/);
    assert.match(fuenteVista, /id="textoPie"[^>]*maxlength="500"/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
  });

  test('marcaAsesor.js envía colorPrimario/colorSecundario/textoPie y no usa fetch ni innerHTML', () => {
    assert.match(fuenteJs, /colorPrimario:\s*\$\('#colorPrimario'\)\.val\(\)/);
    assert.match(fuenteJs, /colorSecundario:\s*\$\('#colorSecundario'\)\.val\(\)/);
    assert.match(fuenteJs, /textoPie:\s*\$\('#textoPie'\)\.val\(\)/);
    assert.match(fuenteJs, /normalizarColorHex/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
  });
});
