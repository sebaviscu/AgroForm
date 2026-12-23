'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CAMPO_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'campo.js');
const RUTA_CAMPANIA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'campania.js');

const fuenteCampo = fs.readFileSync(RUTA_CAMPO_JS, 'utf8');
const fuenteCampania = fs.readFileSync(RUTA_CAMPANIA_JS, 'utf8');

const MENSAJE_PLAN_LIMIT =
  'Alcanzaste el límite del Plan Gratuito: 1 campo. Pasate a RindeCampo Pro para agregar más.';
const MENSAJE_GENERICO = 'Error al conectar con el servidor';

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function crearElemento(opciones = {}) {
  const estado = {
    valor: opciones.valor !== undefined ? opciones.valor : '',
    texto: opciones.texto !== undefined ? opciones.texto : '',
    html: opciones.html !== undefined ? opciones.html : '',
    props: {},
    attrs: {}
  };

  const wrapper = {
    _estado: estado,
    0: opciones.form || {
      checkValidity: () => true,
      classList: { add() {}, remove() {} },
      reset() {}
    },
    val(valor) {
      if (arguments.length === 0) return estado.valor;
      estado.valor = valor;
      return wrapper;
    },
    text(valor) {
      if (arguments.length === 0) return estado.texto;
      estado.texto = valor;
      return wrapper;
    },
    html(valor) {
      if (arguments.length === 0) return estado.html;
      estado.html = valor;
      return wrapper;
    },
    prop(nombre, valor) {
      if (arguments.length === 1) return estado.props[nombre];
      estado.props[nombre] = valor;
      return wrapper;
    },
    attr(nombre, valor) {
      if (arguments.length === 1) return estado.attrs[nombre];
      estado.attrs[nombre] = valor;
      return wrapper;
    },
    addClass() { return wrapper; },
    removeClass() { return wrapper; },
    modal() { return wrapper; },
    on() { return wrapper; },
    off() { return wrapper; },
    focus() { return wrapper; },
    show() { return wrapper; },
    hide() { return wrapper; }
  };

  return wrapper;
}

function crearEntorno(fuente, rutaArchivo, valoresIniciales = {}) {
  const state = {
    ready: [],
    ajax: [],
    errores: [],
    exitos: [],
    mensajes: [],
    cargas: [],
    confirmaciones: [],
    cierres: 0
  };

  const documento = {};
  const elementos = new Map();

  function elemento(selector) {
    if (!elementos.has(selector)) {
      elementos.set(selector, crearElemento(valoresIniciales[selector] || {}));
    }
    return elementos.get(selector);
  }

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        },
        on() { return this; },
        off() { return this; }
      };
    }
    if (typeof arg === 'string') {
      return elemento(arg);
    }
    return elemento('#node');
  }

  $.ajax = function (opciones) {
    state.ajax.push(opciones);
    return { done() {}, fail() {}, always() {} };
  };

  const contexto = vm.createContext({
    window: {},
    document: documento,
    $,
    jQuery: $,
    console: { error() {}, log() {}, warn() {} },
    Promise,
    JSON,
    Math,
    Date,
    escapeHtml: (valor) => String(valor),
    mostrarError: (mensaje) => { state.errores.push(mensaje); },
    mostrarExito: (mensaje) => { state.exitos.push(mensaje); },
    mostrarMensaje: (mensaje, tipo) => { state.mensajes.push({ mensaje, tipo }); },
    mostrarLoading: (mensaje) => { state.cargas.push(mensaje); },
    mostrarConfirmacion: (mensaje, titulo) => {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: true });
    },
    cerrarAlertas: () => { state.cierres += 1; }
  });

  vm.runInContext(fuente, contexto, { filename: rutaArchivo });

  return {
    state,
    contexto,
    elemento
  };
}

function responderError(opciones, xhr) {
  if (typeof opciones.error === 'function') {
    opciones.error(xhr, 'error', 'Bad Request');
  }
  if (typeof opciones.complete === 'function') {
    opciones.complete();
  }
}

function xhrPlanLimit(mensaje = MENSAJE_PLAN_LIMIT) {
  return {
    status: 400,
    responseJSON: {
      success: false,
      message: mensaje,
      code: 'PLAN_LIMIT'
    }
  };
}

function crearEntornoCampo(valoresIniciales = {}) {
  return crearEntorno(fuenteCampo, RUTA_CAMPO_JS, {
    '#formCampo': {
      form: {
        checkValidity: () => true,
        classList: { add() {}, remove() {} },
        reset() {}
      }
    },
    '#coordenadasPoligono': { valor: '[[0,0],[1,1]]' },
    '#center-coords': { texto: '-' },
    '#idCampo': { valor: '' },
    '#nombre': { valor: 'Campo Norte' },
    '#ubicacion': { valor: '' },
    '#superficieHectareas': { valor: '10' },
    '#btnGuardarCampo': { html: '<i class="ph ph-check-circle me-1"></i> Guardar' },
    'input[name="__RequestVerificationToken"]': { valor: 'token-csrf' },
    '#status': {},
    ...valoresIniciales
  });
}

function crearEntornoCampania(valoresIniciales = {}) {
  return crearEntorno(fuenteCampania, RUTA_CAMPANIA_JS, {
    '#idCampania': { valor: '' },
    '#nombre': { valor: 'Campaña 2026/27' },
    '#fechaInicio': { valor: '2026-12' },
    '#formCampania': { form: { reset() {} } },
    '#modalCampania': {},
    'input[name="__RequestVerificationToken"]': { valor: 'token-csrf' },
    ...valoresIniciales
  });
}

describe('PLAN_LIMIT en campo.js', () => {
  it('guardarCampo muestra el mensaje del backend ante 400 PLAN_LIMIT y restaura el botón', () => {
    const entorno = crearEntornoCampo();
    entorno.contexto.guardarCampo();

    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/Campo/Create');
    assert.equal(opciones.type, 'POST');
    assert.equal(opciones.headers['X-CSRF-TOKEN'], 'token-csrf');

    responderError(opciones, xhrPlanLimit());

    assert.deepEqual(entorno.state.errores, [MENSAJE_PLAN_LIMIT]);
    assert.equal(entorno.state.errores.includes(MENSAJE_GENERICO), false);
    assert.equal(entorno.state.cierres, 1);
    const boton = entorno.elemento('#btnGuardarCampo')._estado;
    assert.equal(boton.props.disabled, false);
    assert.equal(boton.html, '<i class="ph ph-check-circle me-1"></i> Guardar');
  });

  it('guardarCampo usa el mensaje genérico si el error no trae message', () => {
    const entorno = crearEntornoCampo();
    entorno.contexto.guardarCampo();
    responderError(entorno.state.ajax[0], { status: 500 });
    assert.deepEqual(entorno.state.errores, [MENSAJE_GENERICO]);

    const entornoVacio = crearEntornoCampo();
    entornoVacio.contexto.guardarCampo();
    responderError(entornoVacio.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: '   ', code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(entornoVacio.state.errores, [MENSAJE_GENERICO]);

    const entornoSinXhr = crearEntornoCampo();
    entornoSinXhr.contexto.guardarCampo();
    responderError(entornoSinXhr.state.ajax[0], null);
    assert.deepEqual(entornoSinXhr.state.errores, [MENSAJE_GENERICO]);

    const entornoNoString = crearEntornoCampo();
    entornoNoString.contexto.guardarCampo();
    responderError(entornoNoString.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: 123, code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(entornoNoString.state.errores, [MENSAJE_GENERICO]);
  });
});

describe('PLAN_LIMIT en campania.js', () => {
  it('guardarCampania muestra el mensaje de upgrade en Create y Update', () => {
    for (const caso of [
      { idCampania: '', url: '/Campania/Create', type: 'POST' },
      { idCampania: '7', url: '/Campania/Update', type: 'PUT' }
    ]) {
      const entorno = crearEntornoCampania({
        '#idCampania': { valor: caso.idCampania }
      });
      entorno.contexto.guardarCampania();

      assert.equal(entorno.state.cargas.length, 1);
      assert.equal(entorno.state.ajax.length, 1);
      const opciones = entorno.state.ajax[0];
      assert.equal(opciones.url, caso.url);
      assert.equal(opciones.type, caso.type);
      assert.equal(opciones.headers['X-CSRF-TOKEN'], 'token-csrf');

      responderError(opciones, xhrPlanLimit());

      assert.deepEqual(entorno.state.errores, [MENSAJE_PLAN_LIMIT]);
      assert.equal(entorno.state.errores.includes(MENSAJE_GENERICO), false);
      assert.equal(entorno.state.cierres, 1);
    }
  });

  it('guardarCampania usa el mensaje genérico si el error no trae message', () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.guardarCampania();
    responderError(entorno.state.ajax[0], { status: 500, responseJSON: {} });
    assert.deepEqual(entorno.state.errores, [MENSAJE_GENERICO]);
    assert.equal(entorno.state.cierres, 1);
  });

  it('finalizarCampania muestra el mensaje del backend ante 400 PLAN_LIMIT sin generar PDF', async () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.finalizarCampania(7, '2026/27');
    await flush();

    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.state.cargas.length, 1);
    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/Campania/Finalizar/7');
    assert.equal(opciones.type, 'PUT');

    responderError(opciones, xhrPlanLimit());

    assert.deepEqual(entorno.state.errores, [MENSAJE_PLAN_LIMIT]);
    assert.equal(entorno.state.errores.includes(MENSAJE_GENERICO), false);
    assert.equal(entorno.state.cierres, 1);
    assert.equal(
      entorno.state.ajax.some((opcion) => String(opcion.url).startsWith('/Reporte/CierreCampania/')),
      false
    );
  });

  it('finalizarCampania usa el mensaje genérico si el error no trae message', async () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.finalizarCampania(7, '2026/27');
    await flush();
    responderError(entorno.state.ajax[0], { status: 500 });
    assert.deepEqual(entorno.state.errores, [MENSAJE_GENERICO]);
    assert.equal(entorno.state.cierres, 1);
  });

  it('generarPdf muestra el mensaje de límite de PDFs ante 400 PLAN_LIMIT', () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.generarPdf(7);

    assert.equal(entorno.state.cargas.length, 1);
    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/Reporte/CierreCampania/7');
    assert.equal(opciones.type, 'GET');

    responderError(opciones, xhrPlanLimit());

    assert.deepEqual(entorno.state.errores, [MENSAJE_PLAN_LIMIT]);
    assert.equal(entorno.state.errores.includes(MENSAJE_GENERICO), false);
    assert.equal(entorno.state.cierres, 1);
  });

  it('generarPdf usa el mensaje genérico ante error sin message y muestra success false del backend', () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.generarPdf(7);
    responderError(entorno.state.ajax[0], { status: 500 });
    assert.deepEqual(entorno.state.errores, [MENSAJE_GENERICO]);

    const entornoNegocio = crearEntornoCampania();
    entornoNegocio.contexto.generarPdf(7);
    entornoNegocio.state.ajax[0].success({ success: false, message: 'Sin cierre disponible' });
    assert.deepEqual(entornoNegocio.state.errores, ['Sin cierre disponible']);
    assert.equal(entornoNegocio.state.cierres, 1);
  });

  it('maneja xhr nulo, responseJSON ausente, mensaje no string y vacío con fallback genérico', async () => {
    const guardar = crearEntornoCampania();
    guardar.contexto.guardarCampania();
    responderError(guardar.state.ajax[0], null);
    assert.deepEqual(guardar.state.errores, [MENSAJE_GENERICO]);

    const guardarVacio = crearEntornoCampania();
    guardarVacio.contexto.guardarCampania();
    responderError(guardarVacio.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: '   ', code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(guardarVacio.state.errores, [MENSAJE_GENERICO]);

    const finalizar = crearEntornoCampania();
    finalizar.contexto.finalizarCampania(7, '2026/27');
    await flush();
    responderError(finalizar.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: 123, code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(finalizar.state.errores, [MENSAJE_GENERICO]);

    const finalizarVacio = crearEntornoCampania();
    finalizarVacio.contexto.finalizarCampania(7, '2026/27');
    await flush();
    responderError(finalizarVacio.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: '   ', code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(finalizarVacio.state.errores, [MENSAJE_GENERICO]);

    const pdf = crearEntornoCampania();
    pdf.contexto.generarPdf(7);
    responderError(pdf.state.ajax[0], null);
    assert.deepEqual(pdf.state.errores, [MENSAJE_GENERICO]);

    const pdfNoString = crearEntornoCampania();
    pdfNoString.contexto.generarPdf(7);
    responderError(pdfNoString.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: 123, code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(pdfNoString.state.errores, [MENSAJE_GENERICO]);

    const pdfVacio = crearEntornoCampania();
    pdfVacio.contexto.generarPdf(7);
    responderError(pdfVacio.state.ajax[0], {
      status: 400,
      responseJSON: { success: false, message: '   ', code: 'PLAN_LIMIT' }
    });
    assert.deepEqual(pdfVacio.state.errores, [MENSAJE_GENERICO]);
  });
});

describe('Campaña: payload de creación y edición', () => {
  it('en edición no envía EstadosCampania ni FechaFin y conserva los datos editables', () => {
    const entorno = crearEntornoCampania({
      '#idCampania': { valor: '7' }
    });
    entorno.contexto.camposConLotes = [
      {
        campo: { id: 5 },
        lotes: [{ nombre: 'Lote 1', superficie: 10, esExistente: false }]
      }
    ];

    entorno.contexto.guardarCampania();

    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/Campania/Update');
    assert.equal(opciones.type, 'PUT');

    const payload = JSON.parse(opciones.data);
    assert.equal(payload.Id, 7);
    assert.equal(payload.Nombre, 'Campaña 2026/27');
    assert.equal(payload.FechaInicio, '2026-12-01');
    assert.equal('EstadosCampania' in payload, false);
    assert.equal('FechaFin' in payload, false);
    assert.deepEqual(payload.Lotes, [
      { IdCampo: 5, Nombre: 'Lote 1', SuperficieHectareas: 10, IdCampania: 7 }
    ]);
  });

  it('en creación envía el estado inicial y no envía FechaFin ni Id', () => {
    const entorno = crearEntornoCampania();
    entorno.contexto.guardarCampania();

    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/Campania/Create');
    assert.equal(opciones.type, 'POST');

    const payload = JSON.parse(opciones.data);
    assert.equal(payload.EstadosCampania, 0);
    assert.equal('FechaFin' in payload, false);
    assert.equal('Id' in payload, false);
  });
});

describe('guardas estáticas de UI PLAN_LIMIT', () => {
  test('campo.js lee responseJSON.message, usa helpers seguros y mantiene CSP/CSRF', () => {
    assert.match(fuenteCampo, /xhr\.responseJSON\.message/);
    assert.match(fuenteCampo, /mostrarError\(mensaje\)/);
    assert.match(fuenteCampo, /cerrarAlertas\(\)/);
    assert.match(fuenteCampo, /'X-CSRF-TOKEN'/);
    assert.doesNotMatch(fuenteCampo, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteCampo, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCampo, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCampo, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteCampo, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(
      fuenteCampo,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });

  test('campania.js lee responseJSON.message en guardar, finalizar y generar PDF sin sinks XSS', () => {
    const lecturas = fuenteCampania.match(/xhr\.responseJSON\.message/g) || [];
    assert.ok(lecturas.length >= 4, `se esperaban al menos 4 lecturas de responseJSON.message, hay ${lecturas.length}`);
    assert.match(fuenteCampania, /mostrarError\(mensaje\)/);
    assert.match(fuenteCampania, /cerrarAlertas\(\)/);
    assert.match(fuenteCampania, /'X-CSRF-TOKEN'/);
    assert.doesNotMatch(fuenteCampania, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteCampania, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteCampania, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteCampania, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteCampania, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteCampania, /onclick=/i);
    assert.doesNotMatch(
      fuenteCampania,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
    // El mensaje del servidor se muestra con mostrarError (SweetAlert text), nunca interpolado en HTML.
    assert.doesNotMatch(fuenteCampania, /\.html\([^)]*responseJSON/);
    assert.doesNotMatch(fuenteCampania, /\.html\([^)]*mensajeServidor/);
  });
});
