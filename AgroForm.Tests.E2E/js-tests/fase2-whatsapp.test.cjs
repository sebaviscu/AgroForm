'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'whatsapp.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'WhatsApp', 'Index.cshtml');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function plain(valor) {
  return JSON.parse(JSON.stringify(valor));
}

const ATTRS_APP = {
  'data-estado-url': '/WhatsApp/Estado',
  'data-generar-url': '/WhatsApp/GenerarCodigo',
  'data-verificar-url': '/WhatsApp/Verificar',
  'data-desvincular-url': '/WhatsApp/Desvincular'
};

function crearEntorno() {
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
        if (arguments.length === 1) {
          if (selector === '#whatsappApp' && ATTRS_APP[nombre]) return ATTRS_APP[nombre];
          return attrsDe(selector)[nombre];
        }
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
    const resultado = state.onAjax ? state.onAjax(opciones, state) : { ok: { success: true } };
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
  };

  const documento = {
    cookie: '',
    querySelector() {
      return null;
    }
  };

  const ventana = {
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

function respuestaEstado(overrides = {}) {
  return {
    success: true,
    message: 'ok',
    object: {
      vinculado: true,
      telefonoNormalizado: '5491155551234',
      estado: 'Verificado',
      activo: true,
      fechaVerificacion: '2026-12-26T10:00:00',
      configurado: true,
      permiteWhatsApp: true,
      permiteIA: true,
      cupoWhatsAppMes: 30,
      cupoIAMes: null,
      consumoWhatsAppMes: 2,
      consumoIAMes: 5,
      periodo: '202612',
      ...overrides
    }
  };
}

describe('whatsapp.js: estado y vinculación', () => {
  it('al iniciar carga el estado y pinta todos los campos', () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();

    assert.equal(entorno.state.ajax.length, 1);
    assert.equal(entorno.state.ajax[0].url, '/WhatsApp/Estado');
    assert.equal(entorno.state.ajax[0].type, 'GET');
    assert.equal(entorno.state.textos['#waEstado'], 'Verificado');
    assert.equal(entorno.state.textos['#waTelefono'], '5491155551234');
    assert.equal(entorno.state.textos['#waVerificacion'], '2026-12-26 10:00:00');
    assert.equal(entorno.state.textos['#waConfigurado'], 'Configurada');
    assert.equal(entorno.state.textos['#waCupoWhatsApp'], '2 / 30');
    assert.equal(entorno.state.textos['#waCupoIA'], '5 / sin límite');
    assert.equal(entorno.state.clases['#btnDesvincular'].has('d-none'), false);

    entorno.ventana.WhatsAppView.inicializar();
    assert.equal(entorno.state.ajax.length, 1);
  });

  it('pinta pendiente, revocado, sin vínculo y no configurada', () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = () => ({ ok: respuestaEstado({ estado: 'Pendiente', configurado: false, cupoWhatsAppMes: 0 }) });
    entorno.ejecutarReady();
    assert.equal(entorno.state.textos['#waEstado'], 'Pendiente de verificación');
    assert.equal(entorno.state.textos['#waConfigurado'], 'No configurada');
    assert.equal(entorno.state.textos['#waCupoWhatsApp'], '2 / 0');
    assert.equal(entorno.state.clases['#btnDesvincular'].has('d-none'), false);

    const sin = crearEntorno();
    sin.state.onAjax = () => ({ ok: respuestaEstado({ estado: 'SinVinculo', telefonoNormalizado: null, fechaVerificacion: null }) });
    sin.ejecutarReady();
    assert.equal(sin.state.textos['#waEstado'], 'Sin vínculo');
    assert.equal(sin.state.textos['#waTelefono'], '-');
    assert.equal(sin.state.textos['#waVerificacion'], '-');
    assert.equal(sin.state.clases['#btnDesvincular'].has('d-none'), true);

    assert.equal(entorno.ventana.WhatsAppView.textoEstado('Revocado'), 'Revocado');
    assert.equal(entorno.ventana.WhatsAppView.textoEstado('Otro'), 'Sin vínculo');
    assert.equal(entorno.ventana.WhatsAppView.formatearCupo(0, null), '0 / sin límite');
    assert.equal(entorno.ventana.WhatsAppView.formatearCupo(undefined, undefined), '0 / sin límite');
    assert.equal(entorno.ventana.WhatsAppView.formatearCupo(4, 10), '4 / 10');
  });

  it('renderiza texto peligroso con .text sin interpretar HTML', () => {
    const entorno = crearEntorno();
    const peligro = '<img src=x onerror=alert(1)>';
    entorno.ventana.WhatsAppView.renderizarEstado({
      estado: 'Verificado',
      telefonoNormalizado: peligro,
      fechaVerificacion: null
    });
    assert.equal(entorno.state.textos['#waTelefono'], peligro);
    assert.equal(entorno.state.textos['#waVerificacion'], '-');
    assert.equal(entorno.state.clases['#btnDesvincular'].has('d-none'), false);
  });

  it('notifica error de negocio y de red al cargar estado', () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = () => ({ ok: { success: false, message: 'Sin permisos' } });
    entorno.ejecutarReady();
    assert.deepEqual(entorno.state.errores, ['Sin permisos']);
    assert.equal(entorno.state.clases['#whatsappAlerta'].has('alert-danger'), true);

    const red = crearEntorno();
    red.state.onAjax = () => ({ error: { responseJSON: { message: 'Servidor caído' } } });
    red.ejecutarReady();
    assert.deepEqual(red.state.errores, ['Servidor caído']);

    const vacio = crearEntorno();
    vacio.state.onAjax = () => ({ ok: { success: true } });
    vacio.ejecutarReady();
    assert.equal(vacio.state.errores[0], 'No se pudo obtener el estado de WhatsApp.');
  });

  it('generarCodigo valida teléfono y envía POST con CSRF', () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      if (opciones.url === '/WhatsApp/GenerarCodigo') {
        return {
          ok: {
            success: true,
            message: 'Código enviado',
            object: { telefonoNormalizado: '5491155551234' }
          }
        };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();
    const antes = entorno.state.ajax.length;

    entorno.ventana.WhatsAppView.generarCodigo();
    assert.equal(entorno.state.ajax.length, antes);
    assert.equal(entorno.state.errores[0], 'Ingresá un teléfono con código de país.');

    entorno.state.valores['#telefono'] = ' +54 9 11 5555-1234 ';
    entorno.ventana.WhatsAppView.generarCodigo();
    const llamada = entorno.llamadas('/WhatsApp/GenerarCodigo')[0];
    assert.equal(llamada.type, 'POST');
    assert.equal(llamada.contentType, 'application/json');
    assert.deepEqual(JSON.parse(llamada.data), { telefono: '+54 9 11 5555-1234' });
    assert.deepEqual(plain(llamada.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.valores['#telefonoVerificar'], '5491155551234');
    assert.deepEqual(entorno.state.exitos, ['Código enviado']);
    assert.equal(entorno.llamadas('/WhatsApp/Estado').length, 2);
  });

  it('generarCodigo cubre error de negocio, error de red y respuesta sin object', () => {
    const entorno = crearEntorno();
    let modo = 'negocio';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      if (modo === 'negocio') return { ok: { success: false, message: 'Plan inválido' } };
      if (modo === 'red') return { error: { responseJSON: { message: 'Error de red' } } };
      return { ok: { success: true, message: 'Listo' } };
    };
    entorno.ejecutarReady();
    entorno.state.valores['#telefono'] = '5491155551234';

    entorno.ventana.WhatsAppView.generarCodigo();
    assert.equal(entorno.state.errores[0], 'Plan inválido');

    modo = 'red';
    entorno.ventana.WhatsAppView.generarCodigo();
    assert.equal(entorno.state.errores[1], 'Error de red');

    modo = 'ok';
    entorno.ventana.WhatsAppView.generarCodigo();
    assert.equal(entorno.state.valores['#telefonoVerificar'], '5491155551234');
    assert.equal(entorno.state.exitos[0], 'Listo');
  });

  it('verificarCodigo valida, usa fallback de teléfono y envía POST', () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      return { ok: { success: true, message: 'Vinculado' } };
    };
    entorno.ejecutarReady();

    entorno.ventana.WhatsAppView.verificarCodigo();
    assert.equal(entorno.state.errores[0], 'Ingresá el teléfono que querés verificar.');

    entorno.state.valores['#telefonoVerificar'] = '5491155551234';
    entorno.ventana.WhatsAppView.verificarCodigo();
    assert.equal(entorno.state.errores[1], 'Ingresá el código de verificación.');

    entorno.state.valores['#codigo'] = ' ABCD1234 ';
    entorno.ventana.WhatsAppView.verificarCodigo();
    const llamada = entorno.llamadas('/WhatsApp/Verificar')[0];
    assert.equal(llamada.type, 'POST');
    assert.deepEqual(JSON.parse(llamada.data), { telefono: '5491155551234', codigo: 'ABCD1234' });
    assert.deepEqual(plain(llamada.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.valores['#codigo'], '');
    assert.equal(entorno.llamadas('/WhatsApp/Estado').length, 2);

    // Fallback a #telefono si #telefonoVerificar está vacío.
    entorno.state.valores['#telefonoVerificar'] = '';
    entorno.state.valores['#telefono'] = '5491100000000';
    entorno.state.valores['#codigo'] = 'XYZ';
    entorno.ventana.WhatsAppView.verificarCodigo();
    assert.deepEqual(JSON.parse(entorno.llamadas('/WhatsApp/Verificar')[1].data), {
      telefono: '5491100000000',
      codigo: 'XYZ'
    });
  });

  it('verificarCodigo cubre errores de negocio y red', () => {
    const entorno = crearEntorno();
    let modo = 'negocio';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      if (modo === 'negocio') return { ok: { success: false, message: 'Código incorrecto' } };
      return { error: { responseJSON: { message: 'Red caída' } } };
    };
    entorno.ejecutarReady();
    entorno.state.valores['#telefonoVerificar'] = '5491155551234';
    entorno.state.valores['#codigo'] = 'AAA';
    entorno.ventana.WhatsAppView.verificarCodigo();
    assert.equal(entorno.state.errores[0], 'Código incorrecto');
    modo = 'red';
    entorno.ventana.WhatsAppView.verificarCodigo();
    assert.equal(entorno.state.errores[1], 'Red caída');
  });

  it('desvincular pide confirmación y envía POST con el teléfono actual', async () => {
    const entorno = crearEntorno();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      if (modo === 'red') return { error: { responseJSON: { message: 'Red' } } };
      if (modo === 'negocio') return { ok: { success: false, message: 'No permitido' } };
      return { ok: { success: true, message: 'Desvinculado' } };
    };
    entorno.ejecutarReady();

    // Sin teléfono actual no hace nada.
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado({ telefonoNormalizado: null, estado: 'SinVinculo' }) };
      return { ok: { success: true } };
    };
    entorno.ventana.WhatsAppView.cargarEstado();
    entorno.ventana.WhatsAppView.desvincular();
    await flush();
    assert.equal(entorno.state.errores[0], 'No hay un teléfono vinculado para desvincular.');

    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/WhatsApp/Estado') return { ok: respuestaEstado() };
      if (modo === 'red') return { error: { responseJSON: { message: 'Red' } } };
      if (modo === 'negocio') return { ok: { success: false, message: 'No permitido' } };
      return { ok: { success: true, message: 'Desvinculado' } };
    };
    entorno.ventana.WhatsAppView.cargarEstado();

    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.WhatsAppView.desvincular();
    await flush();
    assert.equal(entorno.llamadas('/WhatsApp/Desvincular').length, 0);

    entorno.state.confirmResultado = { isConfirmed: true };
    entorno.ventana.WhatsAppView.desvincular();
    await flush();
    const llamada = entorno.llamadas('/WhatsApp/Desvincular')[0];
    assert.equal(llamada.type, 'POST');
    assert.deepEqual(JSON.parse(llamada.data), { telefono: '5491155551234' });
    assert.deepEqual(plain(llamada.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.ok(entorno.state.exitos.includes('Desvinculado'));

    modo = 'negocio';
    entorno.ventana.WhatsAppView.desvincular();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No permitido');

    modo = 'red';
    entorno.ventana.WhatsAppView.desvincular();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red');

    // Confirmación no disponible: no envía.
    const sinConfirm = crearEntorno();
    sinConfirm.state.onAjax = () => ({ ok: respuestaEstado() });
    sinConfirm.ejecutarReady();
    delete sinConfirm.ventana.mostrarConfirmacion;
    sinConfirm.ventana.WhatsAppView.desvincular();
    await flush();
    assert.equal(sinConfirm.llamadas('/WhatsApp/Desvincular').length, 0);
  });

  it('mensajeDeError extrae message y usa fallback', () => {
    const entorno = crearEntorno();
    const api = entorno.ventana.WhatsAppView;
    assert.equal(api.mensajeDeError(null, 'Fallback'), 'Fallback');
    assert.equal(api.mensajeDeError({}, 'Fallback'), 'Fallback');
    assert.equal(api.mensajeDeError({ responseJSON: { message: '' } }, 'Fallback'), 'Fallback');
    assert.equal(api.mensajeDeError({ responseJSON: { message: ' error ' } }, 'Fallback'), ' error ');
    assert.equal(api.mensajeDeError({ responseJSON: { message: 5 } }, ''), '');
  });
});

describe('guardas estáticas WhatsApp', () => {
  test('la vista usa layout, antiforgery, data-* y script versionado', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"WhatsApp"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/views\/whatsapp\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /data-estado-url="\/WhatsApp\/Estado"/);
    assert.match(fuenteVista, /data-generar-url="\/WhatsApp\/GenerarCodigo"/);
    assert.match(fuenteVista, /data-verificar-url="\/WhatsApp\/Verificar"/);
    assert.match(fuenteVista, /data-desvincular-url="\/WhatsApp\/Desvincular"/);
    assert.match(fuenteVista, /id="formTelefono"/);
    assert.match(fuenteVista, /id="formVerificar"/);
    assert.match(fuenteVista, /id="btnDesvincular"/);
  });

  test('la vista es compatible con CSP y sin datos sin escapar', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVista, /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('whatsapp.js usa $.ajax, .text y CSRF sin fetch/innerHTML', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteJs, /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /window\.WhatsAppView/);
    assert.match(fuenteJs, /'X-CSRF-TOKEN'/);
    assert.match(fuenteJs, /\.text\(/);
  });
});
