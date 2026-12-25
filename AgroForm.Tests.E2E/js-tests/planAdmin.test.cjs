'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA = path.resolve(__dirname, '..', '..', 'AgroForm.Web', 'wwwroot', 'js', 'views', 'planAdmin.js');
const fuente = fs.readFileSync(RUTA, 'utf8');

function crearEntorno(opciones = {}) {
  const state = {
    ready: [],
    ajax: [],
    handlers: [],
    confirmaciones: [],
    exitos: [],
    errores: [],
    modalShow: 0,
    modalHide: 0,
    reload: 0,
    formValido: opciones.formValido !== undefined ? opciones.formValido : true,
    confirmResultado: opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    bootstrap: opciones.bootstrap !== undefined ? opciones.bootstrap : true,
    onAjax: opciones.onAjax || null,
    dataTableConfig: null
  };

  const elementos = new Map();

  function crearEstado(selector) {
    return {
      selector,
      texto: '',
      clases: new Set(),
      hijos: [],
      handlers: [],
      valor: '',
      props: {},
      disabled: false,
      checked: false
    };
  }

  function estadoDe(selector) {
    if (!elementos.has(selector)) {
      const estado = crearEstado(selector);
      if (selector === '#formPlan') estado.valor = opciones.formValido === false ? 'invalido' : '';
      elementos.set(selector, estado);
    }
    return elementos.get(selector);
  }

  function wrapper(estado, dom) {
    return {
      _estado: estado,
      data(nombre) {
        if (!dom || !dom.dataset) return undefined;
        const camel = String(nombre).replace(/-([a-z])/g, (_, c) => c.toUpperCase());
        return dom.dataset[nombre] !== undefined ? dom.dataset[nombre] : dom.dataset[camel];
      },
      removeClass() { return this; },
      addClass(clases) {
        for (const c of String(clases).split(/\s+/).filter(Boolean)) estado.clases.add(c);
        return this;
      },
      text(valor) {
        if (arguments.length === 0) return estado.texto;
        estado.texto = String(valor);
        return this;
      },
      val(valor) {
        if (arguments.length === 0) return estado.valor;
        estado.valor = valor;
        return this;
      },
      prop(nombre, valor) {
        if (arguments.length === 1) return nombre === 'checked' ? estado.checked : estado.props[nombre];
        if (nombre === 'disabled') estado.disabled = !!valor;
        if (nombre === 'checked') estado.checked = !!valor;
        estado.props[nombre] = valor;
        return this;
      },
      is(selector) {
        if (selector === ':checked') return !!estado.checked;
        return false;
      },
      on(evento, delegado, fn) {
        const handler = arguments.length === 2
          ? { selector: estado.selector, evento, delegado: null, fn: delegado }
          : { selector: estado.selector, evento, delegado, fn };
        state.handlers.push(handler);
        estado.handlers.push(handler);
        return this;
      },
      reset() {
        estado.valor = '';
        return this;
      }
    };
  }

  const documento = {
    _esDocumento: true,
    getElementById(id) {
      if (id === 'modalPlan') {
        return { id: 'modalPlan' };
      }
      if (id === 'formPlan') {
        return {
          id: 'formPlan',
          checkValidity() { return state.formValido; },
          classList: { add(c) { estadoDe('#formPlan').clases.add(c); } },
          reset() { estadoDe('#formPlan').valor = ''; }
        };
      }
      return null;
    },
    querySelectorAll() { return []; }
  };

  function $(arg) {
    if (arg && arg._esDocumento) {
      return {
        ready(fn) { state.ready.push(fn); return this; },
        on() { return this; }
      };
    }
    if (typeof arg === 'string') {
      const estado = estadoDe(arg);
      const wrapped = wrapper(estado);
      if (arg === '#formPlan') {
        wrapped[0] = {
          checkValidity() { return state.formValido; },
          classList: { add(c) { estado.clases.add(c); } },
          reset() { estado.valor = ''; }
        };
      }
      if (arg === '#tblPlanes') {
        wrapped.DataTable = (config) => {
          state.dataTableConfig = config;
          return { ajax: { reload() { state.reload += 1; } } };
        };
      }
      return wrapped;
    }
    if (arg && typeof arg === 'object') {
      return wrapper(estadoDe('#dom'), arg);
    }
    return wrapper(estadoDe('#otro'));
  }

  $.ajax = function (opciones) {
    state.ajax.push(opciones);
    if (!state.onAjax) return {};
    const resultado = state.onAjax(opciones, state);
    if (!resultado) return {};
    if (Object.prototype.hasOwnProperty.call(resultado, 'error')) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (Object.prototype.hasOwnProperty.call(resultado, 'ok')) {
      if (typeof opciones.success === 'function') opciones.success(resultado.ok, 'success', resultado.xhr);
    }
    if (typeof opciones.complete === 'function') opciones.complete();
    return {};
  };

  const ventana = {};
  if (state.bootstrap) {
    ventana.bootstrap = {
      Modal: {
        getOrCreateInstance() {
          return {
            show() { state.modalShow += 1; },
            hide() { state.modalHide += 1; }
          };
        }
      }
    };
  }

  const contexto = vm.createContext({
    window: ventana,
    document: documento,
    jQuery: $,
    $,
    console,
    Promise,
    JSON,
    Date,
    Number,
    String,
    Array,
    Object,
    Math,
    isNaN,
    encodeURIComponent,
    DataTable: {
      render: {
        text: () => (data) => String(data === null || data === undefined ? '' : data)
      }
    },
    escapeHtml(valor) {
      return String(valor === null || valor === undefined ? '' : valor)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');
    },
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: state.confirmResultado });
    },
    mostrarExito(mensaje) { state.exitos.push(mensaje); },
    mostrarError(mensaje) { state.errores.push(mensaje); }
  });

  vm.runInContext(fuente, contexto, { filename: RUTA });
  state.ready.forEach((fn) => fn());

  return {
    state,
    estado(selector) { return estadoDe(selector); },
    texto(selector) { return estadoDe(selector).texto; },
    hijos(selector) { return estadoDe(selector).hijos; },
    click(selector) {
      const handler = state.handlers.find((h) => h.selector === selector && h.evento === 'click' && !h.delegado);
      assert.ok(handler, `falta click ${selector}`);
      return handler.fn.call({});
    },
    clickDelegado(selector, delegado, datos = {}) {
      const handler = state.handlers.find((h) => h.selector === selector && h.evento === 'click' && h.delegado === delegado);
      assert.ok(handler, `falta click delegado ${delegado}`);
      return handler.fn.call({ dataset: datos });
    },
    submit() {
      const handler = state.handlers.find((h) => h.selector === '#formPlan' && h.evento === 'submit');
      assert.ok(handler, 'falta submit formPlan');
      return handler.fn.call({}, { preventDefault() {} });
    }
  };
}

function plan(overrides = {}) {
  return {
    id: 1,
    codigo: 'Premium',
    nombre: 'Premium',
    descripcion: 'Plan',
    precioMensual: 29900,
    periodicidadMeses: 1,
    diasPrueba: 30,
    maxCampos: 1,
    maxHectareas: 200,
    maxLotes: 10,
    maxUsuarios: 1,
    maxCampanias: 1,
    maxPdfPorCampania: 1,
    permiteMarcaAsesor: true,
    permiteSatelite: true,
    permiteIA: true,
    activo: true,
    orden: 2,
    mercadoPagoPreapprovalPlanId: 'mp-plan',
    ...overrides
  };
}

describe('planAdmin.js: tabla y render', () => {
  it('configura DataTable, dataSrc y columnas con datos completos y vacíos', () => {
    const env = crearEntorno();
    const config = env.state.dataTableConfig;
    assert.equal(config.ajax.url, '/Plan/GetAll');
    assert.deepEqual(config.ajax.dataSrc({ success: true, listObject: [plan()] }), [plan()]);
    assert.equal(config.ajax.dataSrc({ success: false }).length, 0);
    assert.equal(config.ajax.dataSrc(null).length, 0);

    const row = plan();
    const cols = config.columns;
    assert.equal(cols[0].render('Premium'), 'Premium');
    assert.equal(cols[1].render('Premium'), 'Premium');
    assert.match(cols[2].render(29900), /29\.900,00/);
    assert.equal(cols[3].render(1), '1 mes(es)');
    assert.equal(cols[4].render(0), '0 días');
    const limites = cols[5].render(row);
    assert.match(limites, /Campos: 1/);
    assert.match(limites, /Ha: 200/);
    assert.match(limites, /Lotes: 10/);
    assert.match(limites, /Usuarios: 1/);
    assert.match(limites, /Campañas: 1/);
    assert.match(limites, /PDF\/campaña: 1/);
    const limitesNull = cols[5].render(plan({
      maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, maxPdfPorCampania: null
    }));
    assert.match(limitesNull, /Sin límite/);
    assert.match(cols[6].render(true), /Sí/);
    assert.match(cols[6].render(false), /No/);
    assert.match(cols[7].render(true), /badge bg-success[^>]*>Sí/);
    assert.match(cols[7].render(false), /badge bg-secondary[^>]*>No/);
    assert.match(cols[7].render(undefined), /No/);
    assert.match(cols[8].render(true), /badge bg-success[^>]*>Sí/);
    assert.match(cols[8].render(false), /badge bg-secondary[^>]*>No/);
    assert.match(cols[8].render(undefined), /No/);
    assert.match(cols[9].render(true), /Activo/);
    assert.match(cols[9].render(false), /Inactivo/);
    assert.equal(cols[10].render(2), '2');
    assert.match(cols[11].render(1, null, plan()), /btn-editar-plan/);
    assert.match(cols[11].render(1, null, plan()), /btn-desactivar-plan/);
    assert.doesNotMatch(cols[11].render(1, null, plan({ codigo: 'Gratuito' })), /btn-desactivar-plan/);
    assert.doesNotMatch(cols[11].render(1, null, plan({ activo: false })), /btn-desactivar-plan/);
    assert.equal(config.order[0][0], 10);
    assert.equal(config.order[0][1], 'asc');
  });

  it('abre modal nuevo y limpia campos; tolera ausencia de bootstrap', () => {
    const env = crearEntorno();
    env.estado('#permiteMarcaPlan').checked = true;
    env.estado('#permiteSatelitePlan').checked = true;
    env.estado('#permiteIAPlan').checked = true;
    env.click('#btnNuevoPlan');
    assert.equal(env.state.modalShow, 1);
    assert.equal(env.estado('#codigoPlan').props.disabled, false);
    assert.equal(env.estado('#periodicidadPlan').valor, '1');
    assert.equal(env.estado('#activoPlan').checked, true);
    assert.equal(env.estado('#permiteMarcaPlan').checked, false);
    assert.equal(env.estado('#permiteSatelitePlan').checked, false);
    assert.equal(env.estado('#permiteIAPlan').checked, false);

    const sinBootstrap = crearEntorno({ bootstrap: false });
    sinBootstrap.click('#btnNuevoPlan');
    assert.equal(sinBootstrap.state.modalShow, 0);
  });

  it('abre modal de edición con plan, maneja success false y error', () => {
    let respuesta = { ok: { success: true, object: plan() } };
    const env = crearEntorno({
      onAjax: () => respuesta
    });
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.estado('#idPlan').valor, '1');
    assert.equal(env.estado('#codigoPlan').props.disabled, true);
    assert.equal(env.estado('#nombrePlan').valor, 'Premium');
    assert.equal(env.estado('#maxCamposPlan').valor, 1);
    assert.equal(env.estado('#permiteMarcaPlan').checked, true);
    assert.equal(env.estado('#permiteSatelitePlan').checked, true);
    assert.equal(env.estado('#permiteIAPlan').checked, true);
    assert.equal(env.state.modalShow, 1);

    respuesta = { ok: { success: true, object: plan({ permiteMarcaAsesor: false, permiteSatelite: false, permiteIA: false }) } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.estado('#permiteMarcaPlan').checked, false);
    assert.equal(env.estado('#permiteSatelitePlan').checked, false);
    assert.equal(env.estado('#permiteIAPlan').checked, false);
    assert.equal(env.state.modalShow, 2);

    const planSinFlags = plan();
    delete planSinFlags.permiteSatelite;
    delete planSinFlags.permiteIA;
    respuesta = { ok: { success: true, object: planSinFlags } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.estado('#permiteSatelitePlan').checked, false);
    assert.equal(env.estado('#permiteIAPlan').checked, false);

    respuesta = { ok: { success: true, object: plan({ maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, maxPdfPorCampania: null, descripcion: null, mercadoPagoPreapprovalPlanId: null }) } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.estado('#maxCamposPlan').valor, '');

    respuesta = { ok: { success: false, message: 'No encontrado' } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.state.errores[0], 'No encontrado');

    respuesta = { ok: { success: false } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.match(env.state.errores[1], /No se encontró el plan/);

    respuesta = { error: { responseJSON: { message: 'Error carga' } } };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.equal(env.state.errores[2], 'Error carga');

    respuesta = { error: {} };
    env.clickDelegado('#tblPlanes tbody', '.btn-editar-plan', { id: 1 });
    assert.match(env.state.errores[3], /No se pudo cargar el plan/);
  });
});

describe('planAdmin.js: guardar y desactivar', () => {
  it('valida formulario y campos obligatorios antes de enviar', () => {
    const invalido = crearEntorno({ formValido: false });
    invalido.submit();
    assert.equal(invalido.state.ajax.length, 0);
    assert.equal(invalido.estado('#formPlan').clases.has('was-validated'), true);

    const vacio = crearEntorno({ formValido: true });
    vacio.submit();
    assert.equal(vacio.state.ajax.length, 0);
    assert.match(vacio.state.errores[0], /Completá el código y el nombre/);
  });

  it('crea y actualiza planes con éxito y maneja errores', () => {
    let respuesta = { ok: { success: true, message: 'Plan creado' } };
    const env = crearEntorno({ onAjax: () => respuesta });
    env.estado('#codigoPlan').valor = 'Nuevo';
    env.estado('#nombrePlan').valor = 'Nuevo plan';
    env.estado('#precioMensualPlan').valor = '100';
    env.estado('#periodicidadPlan').valor = '';
    env.estado('#diasPruebaPlan').valor = '';
    env.estado('#ordenPlan').valor = '';
    env.estado('#maxCamposPlan').valor = '';
    env.estado('#maxHectareasPlan').valor = 'abc';
    env.estado('#maxLotesPlan').valor = '5';
    env.estado('#maxUsuariosPlan').valor = '2';
    env.estado('#maxCampaniasPlan').valor = '3';
    env.estado('#maxPdfPlan').valor = '4';
    env.estado('#mpPlanId').valor = 'mp-1';
    env.estado('#permiteSatelitePlan').checked = true;
    env.estado('#permiteIAPlan').checked = false;
    env.submit();

    assert.equal(env.state.ajax[0].url, '/Plan/Create');
    assert.equal(env.state.ajax[0].type, 'POST');
    const payload = JSON.parse(env.state.ajax[0].data);
    assert.equal(payload.codigo, 'Nuevo');
    assert.equal(payload.periodicidadMeses, 1);
    assert.equal(payload.diasPrueba, 0);
    assert.equal(payload.maxHectareas, null);
    assert.equal(payload.maxLotes, 5);
    assert.equal(payload.mercadoPagoPreapprovalPlanId, 'mp-1');
    assert.equal(payload.permiteSatelite, true);
    assert.equal(payload.permiteIA, false);
    assert.equal(env.state.reload, 1);
    assert.equal(env.state.modalHide, 1);
    assert.equal(env.state.exitos[0], 'Plan creado');

    respuesta = { ok: { success: false, message: 'Error validación' } };
    env.estado('#nombrePlan').valor = 'Otro';
    env.submit();
    assert.equal(env.state.errores[env.state.errores.length - 1], 'Error validación');

    respuesta = { error: { responseJSON: { message: 'Error servidor' } } };
    env.submit();
    assert.equal(env.state.errores[env.state.errores.length - 1], 'Error servidor');

    respuesta = { error: {} };
    env.submit();
    assert.match(env.state.errores[env.state.errores.length - 1], /No se pudo guardar el plan/);

    env.estado('#idPlan').valor = '7';
    env.estado('#codigoPlan').valor = 'Premium';
    env.estado('#permiteSatelitePlan').checked = false;
    env.estado('#permiteIAPlan').checked = true;
    respuesta = { ok: { success: true, message: 'Actualizado' } };
    env.submit();
    assert.equal(env.state.ajax[env.state.ajax.length - 1].url, '/Plan/Update');
    assert.equal(env.state.ajax[env.state.ajax.length - 1].type, 'PUT');
    const payloadUpdate = JSON.parse(env.state.ajax[env.state.ajax.length - 1].data);
    assert.equal(payloadUpdate.permiteSatelite, false);
    assert.equal(payloadUpdate.permiteIA, true);
  });

  it('desactiva con confirmación, éxito y errores', async () => {
    let respuesta = { ok: { success: true, message: 'Desactivado' } };
    const env = crearEntorno({ onAjax: () => respuesta });
    env.state.confirmResultado = false;
    env.clickDelegado('#tblPlanes tbody', '.btn-desactivar-plan', { id: 1 });
    await Promise.resolve();
    assert.equal(env.state.ajax.length, 0);

    env.state.confirmResultado = true;
    env.clickDelegado('#tblPlanes tbody', '.btn-desactivar-plan', { id: 1 });
    await Promise.resolve();
    assert.equal(env.state.ajax[0].url, '/Plan/Deactivate?id=1');
    assert.equal(env.state.reload, 1);
    assert.equal(env.state.exitos[0], 'Desactivado');

    respuesta = { ok: { success: false, message: 'No se puede' } };
    env.clickDelegado('#tblPlanes tbody', '.btn-desactivar-plan', { id: 1 });
    await Promise.resolve();
    assert.equal(env.state.errores[env.state.errores.length - 1], 'No se puede');

    respuesta = { error: { responseJSON: { message: 'Error red' } } };
    env.clickDelegado('#tblPlanes tbody', '.btn-desactivar-plan', { id: 1 });
    await Promise.resolve();
    assert.equal(env.state.errores[env.state.errores.length - 1], 'Error red');

    respuesta = { error: {} };
    env.clickDelegado('#tblPlanes tbody', '.btn-desactivar-plan', { id: 1 });
    await Promise.resolve();
    assert.match(env.state.errores[env.state.errores.length - 1], /No se pudo desactivar el plan/);
  });
});
