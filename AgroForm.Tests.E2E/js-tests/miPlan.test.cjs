'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA = path.resolve(__dirname, '..', '..', 'AgroForm.Web', 'wwwroot', 'js', 'views', 'miPlan.js');
const fuente = fs.readFileSync(RUTA, 'utf8');

function crearEntorno(opciones = {}) {
  const state = {
    ready: [],
    ajax: [],
    handlers: [],
    alertas: [],
    exitos: [],
    confirmaciones: [],
    confirmResultado: opciones.confirmResultado !== undefined ? opciones.confirmResultado : true,
    location: { href: '' },
    onAjax: opciones.onAjax || null
  };

  const elementos = new Map();

  function crearEstado(selector) {
    return {
      selector,
      texto: '',
      clases: new Set(),
      hijos: [],
      handlers: [],
      valor: ''
    };
  }

  function estadoDe(selector) {
    if (!elementos.has(selector)) {
      const estado = crearEstado(selector);
      if (selector === '#miPlanLoading' || selector === '#miPlanContenido') {
        // Las clases iniciales de la vista se manejan en cada test.
      }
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
      removeClass(clases) {
        for (const c of String(clases).split(/\s+/).filter(Boolean)) estado.clases.delete(c);
        return this;
      },
      addClass(clases) {
        for (const c of String(clases).split(/\s+/).filter(Boolean)) estado.clases.add(c);
        return this;
      },
      toggleClass(clase, cond) {
        if (cond) estado.clases.add(clase);
        else estado.clases.delete(clase);
        return this;
      },
      text(valor) {
        if (arguments.length === 0) return estado.texto;
        estado.texto = String(valor);
        return this;
      },
      empty() {
        estado.hijos = [];
        estado.texto = '';
        return this;
      },
      append(html) {
        estado.hijos.push(String(html));
        return this;
      },
      on(evento, delegado, fn) {
        const handler = arguments.length === 2
          ? { selector: estado.selector, evento, delegado: null, fn: delegado }
          : { selector: estado.selector, evento, delegado, fn };
        state.handlers.push(handler);
        estado.handlers.push(handler);
        return this;
      },
      val(valor) {
        if (arguments.length === 0) return estado.valor;
        estado.valor = valor;
        return this;
      }
    };
  }

  function $(arg) {
    if (arg && arg._esDocumento) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        }
      };
    }
    if (typeof arg === 'string') {
      return wrapper(estadoDe(arg));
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
    return {};
  };

  const documento = { _esDocumento: true };
  const ventana = { location: state.location };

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
    mostrarExito(mensaje) {
      state.exitos.push(mensaje);
    }
  });

  vm.runInContext(fuente, contexto, { filename: RUTA });
  state.ready.forEach((fn) => fn());

  return {
    state,
    estado(selector) {
      return estadoDe(selector);
    },
    texto(selector) {
      return estadoDe(selector).texto;
    },
    clases(selector) {
      return estadoDe(selector).clases;
    },
    hijos(selector) {
      return estadoDe(selector).hijos;
    },
    clickDelegado(selector, delegado, datos = {}) {
      const handler = state.handlers.find((h) => h.selector === selector && h.evento === 'click' && h.delegado === delegado);
      assert.ok(handler, `falta handler delegado ${delegado}`);
      return handler.fn.call({ dataset: {}, ...datos });
    },
    click(selector) {
      const handler = state.handlers.find((h) => h.selector === selector && h.evento === 'click' && !h.delegado);
      assert.ok(handler, `falta handler click ${selector}`);
      return handler.fn.call({});
    },
    ultimoAjax() {
      return state.ajax[state.ajax.length - 1];
    }
  };
}

function datosEstado(overrides = {}) {
  return {
    idLicencia: 1,
    licenciaActiva: true,
    esPlanGratuito: false,
    idPlanActual: 2,
    planActualCodigo: 'Premium',
    planActualNombre: 'Premium',
    precioMensual: 29900,
    periodicidadMeses: 1,
    planesDisponibles: [
      { id: 1, codigo: 'Gratuito', nombre: 'Gratuito', descripcion: 'Base', precioMensual: 0, maxCampos: 1, maxHectareas: 200, maxLotes: 10, maxUsuarios: 1, maxCampanias: 1, activo: true },
      { id: 2, codigo: 'Premium', nombre: 'Premium', descripcion: 'Productor', precioMensual: 29900, maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, activo: true },
      { id: 3, codigo: 'AsesorEmpresa', nombre: 'Asesor/Empresa', descripcion: 'Equipos', precioMensual: 59900, maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, activo: true }
    ],
    suscripcionActual: {
      id: 10,
      estado: 'authorized',
      preapprovalId: 'pre-1',
      monto: 29900,
      moneda: 'ARS',
      fechaInicio: '2026-12-01T00:00:00',
      fechaFinPeriodo: '2027-01-01T00:00:00',
      fechaProximoPago: '2027-01-01T00:00:00'
    },
    ultimoPago: { importe: 29900, moneda: 'ARS', fechaPago: '2026-12-01T00:00:00', estado: 'approved' },
    ...overrides
  };
}

function respuestaEstado(data) {
  return { ok: { success: true, object: data } };
}

describe('miPlan.js: render de estado y planes', () => {
  it('renderiza suscripción activa, último pago, acciones y planes disponibles', () => {
    const env = crearEntorno({ onAjax: () => respuestaEstado(datosEstado()) });

    assert.equal(env.texto('#miPlanNombre'), 'Premium');
    assert.match(env.texto('#miPlanPrecio'), /29\.900,00/);
    assert.equal(env.texto('#miPlanEstado'), 'Suscripción activa');
    assert.equal(env.clases('#miPlanEstado').has('bg-success'), true);
    assert.match(env.texto('#miPlanProximoPago'), /Próximo pago:/);
    assert.equal(env.clases('#miPlanContenido').has('d-none'), false);
    assert.equal(env.clases('#miPlanLoading').has('d-none'), true);
    assert.equal(env.clases('#miPlanAccionesSuscripcion').has('d-none'), false);
    assert.equal(env.clases('#btnPausarSuscripcion').has('d-none'), false);
    assert.equal(env.clases('#btnCancelarSuscripcion').has('d-none'), false);
    assert.equal(env.hijos('#miPlanResumenSuscripcion').length, 4);
    const planes = env.hijos('#miPlanPlanes').join('');
    assert.match(planes, /Gratuito/);
    assert.match(planes, /Plan actual/);
    assert.doesNotMatch(planes, /btn-suscribir-plan/);
    assert.match(planes, /Gestion/);
    assert.match(planes, /Asesor\/Empresa/);
    assert.match(planes, /Sin límite/);
  });

  it('renderiza plan gratuito sin suscripción ni acciones y con límites del plan', () => {
    const env = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({
        esPlanGratuito: true,
        idPlanActual: 1,
        planActualNombre: null,
        precioMensual: null,
        suscripcionActual: null,
        ultimoPago: null,
        planesDisponibles: [
          { id: 1, codigo: 'Gratuito', nombre: 'Gratuito', descripcion: null, precioMensual: 0, maxCampos: 1, maxHectareas: 200, maxLotes: 10, maxUsuarios: 1, maxCampanias: 1, activo: true }
        ]
      }))
    });

    assert.equal(env.texto('#miPlanNombre'), 'Gratuito');
    assert.equal(env.texto('#miPlanPrecio'), 'Sin costo mensual');
    assert.equal(env.texto('#miPlanEstado'), 'Gratuito');
    assert.equal(env.clases('#miPlanAccionesSuscripcion').has('d-none'), true);
    assert.equal(env.hijos('#miPlanResumenSuscripcion').length, 0);
    const planes = env.hijos('#miPlanPlanes').join('');
    assert.match(planes, /1 campo\(s\)/);
    assert.match(planes, /200 ha/);
    assert.match(planes, /10 lote\(s\)/);
  });

  it('muestra Sin plan asignado y plan sin límites cuando no hay plan gratuito', () => {
    const env = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({
        esPlanGratuito: false,
        idPlanActual: null,
        planActualNombre: null,
        precioMensual: null,
        suscripcionActual: null,
        ultimoPago: null,
        planesDisponibles: [
          { id: 9, codigo: 'Otro', nombre: 'Otro', descripcion: null, precioMensual: 0, maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, activo: true }
        ]
      }))
    });

    assert.equal(env.texto('#miPlanNombre'), 'Sin plan asignado');
    assert.equal(env.texto('#miPlanEstado'), 'Sin suscripción');
    assert.match(env.hijos('#miPlanPlanes').join(''), /Sin límites del plan gratuito/);
  });

  it('mapea todos los estados de suscripción y moneda USD', () => {
    for (const [estado, badge] of [
      ['pending', 'Pago pendiente'],
      ['paused', 'Pausada'],
      ['cancelled', 'Cancelada'],
      ['expired', 'Vencida'],
      ['otro', 'otro']
    ]) {
      const env = crearEntorno({
        onAjax: () => respuestaEstado(datosEstado({
          suscripcionActual: {
            id: 1,
            estado,
            preapprovalId: 'p',
            monto: 100,
            moneda: 'USD',
            fechaInicio: null,
            fechaFinPeriodo: null,
            fechaProximoPago: null
          }
        }))
      });
      assert.equal(env.texto('#miPlanEstado'), badge, estado);
      assert.match(env.hijos('#miPlanResumenSuscripcion').join(''), /US\$/);
      assert.match(env.hijos('#miPlanResumenSuscripcion').join(''), /-/);
    }
  });

  it('tolera fechas inválidas y último pago con moneda USD', () => {
    const env = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({
        suscripcionActual: {
          id: 1,
          estado: 'paused',
          preapprovalId: 'p',
          monto: 10,
          moneda: 'ARS',
          fechaInicio: 'no-es-fecha',
          fechaFinPeriodo: null,
          fechaProximoPago: '2026-12-31T00:00:00'
        },
        ultimoPago: { importe: 10, moneda: 'USD', fechaPago: null, estado: 'pending' }
      }))
    });

    assert.match(env.hijos('#miPlanResumenSuscripcion').join(''), /no-es-fecha/);
    assert.match(env.hijos('#miPlanResumenSuscripcion').join(''), /US\$/);
    assert.equal(env.clases('#btnPausarSuscripcion').has('d-none'), true);
    assert.equal(env.clases('#btnCancelarSuscripcion').has('d-none'), false);
  });

  it('muestra error cuando Estado responde success false o error de red', () => {
    const fallo = crearEntorno({ onAjax: () => ({ ok: { success: false, message: 'Sin licencia' } }) });
    assert.equal(fallo.texto('#miPlanAlerta'), 'Sin licencia');
    assert.equal(fallo.clases('#miPlanAlerta').has('alert-danger'), true);

    const red = crearEntorno({ onAjax: () => ({ error: { responseJSON: { message: 'Error red' } } }) });
    assert.equal(red.texto('#miPlanAlerta'), 'Error red');

    const redSinMensaje = crearEntorno({ onAjax: () => ({ error: {} }) });
    assert.match(redSinMensaje.texto('#miPlanAlerta'), /No se pudo obtener el estado/);
  });

  it('muestra error genérico cuando Estado success false no trae mensaje', () => {
    const env = crearEntorno({ onAjax: () => ({ ok: { success: false } }) });
    assert.match(env.texto('#miPlanAlerta'), /No se pudo obtener el estado del plan/);

    const sinObjeto = crearEntorno({ onAjax: () => ({ ok: { success: true, object: null } }) });
    assert.match(sinObjeto.texto('#miPlanAlerta'), /No se pudo obtener el estado del plan/);
  });

  it('con suscripci\u00f3n cancelada o vencida permite resuscribir el plan actual y otros', () => {
    for (const estado of ['cancelled', 'expired']) {
      const env = crearEntorno({
        onAjax: () => respuestaEstado(datosEstado({
          suscripcionActual: {
            id: 10,
            estado,
            preapprovalId: 'pre-1',
            monto: 29900,
            moneda: 'ARS',
            fechaInicio: '2026-12-01T00:00:00',
            fechaFinPeriodo: '2027-01-01T00:00:00',
            fechaProximoPago: null
          }
        }))
      });
      const planes = env.hijos('#miPlanPlanes').join('');
      assert.match(planes, /btn-suscribir-plan/, estado);
      assert.match(planes, /data-plan-id="2"/, `${estado}: debe permitir resuscribir el plan actual`);
      assert.match(planes, /data-plan-id="3"/, `${estado}: debe permitir otro plan`);
      assert.equal(env.clases('#miPlanAccionesSuscripcion').has('d-none'), true);
    }
  });

  it('con suscripci\u00f3n pendiente oculta pausa, muestra cancelar y no ofrece nuevas suscripciones', () => {
    const env = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({
        suscripcionActual: {
          id: 10,
          estado: 'pending',
          preapprovalId: 'pre-1',
          monto: 29900,
          moneda: 'ARS',
          fechaInicio: '2026-12-01T00:00:00',
          fechaFinPeriodo: null,
          fechaProximoPago: null
        }
      }))
    });
    assert.equal(env.clases('#miPlanAccionesSuscripcion').has('d-none'), false);
    assert.equal(env.clases('#btnPausarSuscripcion').has('d-none'), true);
    assert.equal(env.clases('#btnCancelarSuscripcion').has('d-none'), false);
    assert.doesNotMatch(env.hijos('#miPlanPlanes').join(''), /btn-suscribir-plan/);
  });

  it('muestra plan inactivo sin boton de suscripcion y periodicidad por defecto', () => {
    const env = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({
        periodicidadMeses: 0,
        planesDisponibles: [
          { id: 9, codigo: 'Premium', nombre: 'Premium', descripcion: null, precioMensual: 100, maxCampos: null, maxHectareas: null, maxLotes: null, maxUsuarios: null, maxCampanias: null, activo: false }
        ]
      }))
    });
    assert.match(env.texto('#miPlanPrecio'), /1 mes/);
    assert.doesNotMatch(env.hijos('#miPlanPlanes').join(''), /btn-suscribir-plan/);
  });
});

describe('miPlan.js: acciones de suscripción', () => {
  it('suscribe con urlCheckout, initPoint o sandboxInitPoint y maneja respuestas de error', () => {
    let respuesta = { ok: { success: true, object: { urlCheckout: 'https://mp.test/checkout' } } };
    const env = crearEntorno({
      onAjax: (opciones) => {
        if (opciones.url === '/Suscripcion/Estado') return respuestaEstado(datosEstado());
        return respuesta;
      }
    });
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '3' } });
    assert.equal(env.state.ajax[1].url, '/Suscripcion/CrearCheckout');
    assert.equal(JSON.parse(env.state.ajax[1].data).idPlan, 3);
    assert.equal(env.state.location.href, 'https://mp.test/checkout');

    for (const campo of ['initPoint', 'sandboxInitPoint']) {
      respuesta = { ok: { success: true, object: { [campo]: 'https://mp.test/' + campo } } };
      env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
      assert.equal(env.state.location.href, 'https://mp.test/' + campo);
    }

    respuesta = { ok: { success: true, object: { urlCheckout: 'javascript:alert(1)' } } };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.match(env.texto('#miPlanAlerta'), /URL de pago válida/);

    respuesta = { ok: { success: true, object: {} } };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.match(env.texto('#miPlanAlerta'), /URL de pago válida/);

    respuesta = { ok: { success: true, object: null } };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.match(env.texto('#miPlanAlerta'), /No se pudo iniciar el pago/);

    respuesta = { ok: { success: false, message: 'Plan inválido' } };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.equal(env.texto('#miPlanAlerta'), 'Plan inválido');

    respuesta = { error: { responseJSON: { message: 'MP caído' } } };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.equal(env.texto('#miPlanAlerta'), 'MP caído');

    respuesta = { error: {} };
    env.clickDelegado('#miPlanPlanes', '.btn-suscribir-plan', { dataset: { planId: '2' } });
    assert.match(env.texto('#miPlanAlerta'), /No se pudo iniciar el pago/);
  });

  it('pausa y cancela con confirmación, recarga estado y maneja errores', async () => {
    let respuestaAccion = { ok: { success: true, message: 'Listo' } };
    const env = crearEntorno({
      onAjax: (opciones) => {
        if (opciones.url === '/Suscripcion/Estado') return respuestaEstado(datosEstado());
        return respuestaAccion;
      }
    });

    env.state.confirmResultado = false;
    env.click('#btnPausarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(env.state.ajax.filter((a) => a.url === '/Suscripcion/Pausar').length, 0);

    env.state.confirmResultado = true;
    env.click('#btnPausarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(env.state.ajax.filter((a) => a.url === '/Suscripcion/Pausar').length, 1);
    assert.equal(env.state.exitos[0], 'Listo');
    assert.equal(env.state.ajax.filter((a) => a.url === '/Suscripcion/Estado').length, 2);

    env.click('#btnCancelarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(env.state.ajax.filter((a) => a.url === '/Suscripcion/Cancelar').length, 1);

    respuestaAccion = { ok: { success: false, message: 'No se pudo' } };
    env.click('#btnCancelarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(env.texto('#miPlanAlerta'), 'No se pudo');

    respuestaAccion = { error: { responseJSON: { message: 'Error cancelar' } } };
    env.click('#btnCancelarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(env.texto('#miPlanAlerta'), 'Error cancelar');

    respuestaAccion = { error: {} };
    env.click('#btnCancelarSuscripcion');
    await Promise.resolve();
    await Promise.resolve();
    assert.match(env.texto('#miPlanAlerta'), /No se pudo actualizar la suscripción/);
  });

  it('ignora acciones si no hay suscripción cargada', () => {
    const env = crearEntorno({ onAjax: () => ({ ok: { success: false } }) });
    env.click('#btnPausarSuscripcion');
    env.click('#btnCancelarSuscripcion');
    assert.equal(env.state.ajax.length, 1);

    const sinSuscripcion = crearEntorno({
      onAjax: () => respuestaEstado(datosEstado({ suscripcionActual: null }))
    });
    sinSuscripcion.click('#btnPausarSuscripcion');
    sinSuscripcion.click('#btnCancelarSuscripcion');
    assert.equal(sinSuscripcion.state.ajax.length, 1);
  });
});
