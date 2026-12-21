'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RUTA_LAYOUT = path.resolve(
  __dirname,
  '..',
  '..',
  'AgroForm.Web',
  'wwwroot',
  'js',
  'layout.js'
);
const fuenteLayout = fs.readFileSync(RUTA_LAYOUT, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function crearEntornoLayout() {
  const state = {
    readyCallbacks: [],
    opcionesCreadas: [],
    appendArgs: [],
    vaciados: 0,
    ajax: [],
    mensajes: [],
    toastr: [],
    confirmaciones: [],
    confirmResultado: { isConfirmed: true },
    timeouts: []
  };

  function crearOpcion() {
    const opcion = {
      valor: undefined,
      texto: undefined,
      selected: false,
      innerHTML: undefined,
      val(v) {
        this.valor = v;
        return this;
      },
      text(v) {
        this.texto = v;
        return this;
      },
      prop(k, v) {
        if (k === 'selected') this.selected = v;
        return this;
      }
    };
    state.opcionesCreadas.push(opcion);
    return opcion;
  }

  const selectMoneda = {
    empty() {
      state.vaciados += 1;
      state.appendArgs.length = 0;
      return this;
    },
    append(arg) {
      state.appendArgs.push(arg);
      return this;
    },
    val() {
      const seleccionada = state.appendArgs.find((o) => o && o.selected);
      return seleccionada ? seleccionada.valor : '';
    }
  };

  function selectorGenerico() {
    return {
      on() {
        return this;
      },
      removeClass() {
        return this;
      },
      addClass() {
        return this;
      },
      text(v) {
        this._texto = v;
        return this;
      },
      val() {
        return 'token-csrf';
      }
    };
  }

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) {
          state.readyCallbacks.push(fn);
          return this;
        }
      };
    }
    if (typeof arg === 'string' && arg.startsWith('<option>')) {
      return crearOpcion();
    }
    if (arg === '#tipoDolarModal') {
      return selectMoneda;
    }
    return selectorGenerico();
  }
  $.ajax = function (opciones) {
    state.ajax.push(opciones);
    return { fail() {}, always() {}, done() {} };
  };

  const documento = {};
  const contexto = {
    $,
    jQuery: $,
    document: documento,
    window: {},
    console,
    JSON,
    Promise,
    setTimeout(fn, ms) {
      state.timeouts.push({ fn, ms });
      return state.timeouts.length;
    },
    mostrarMensaje(mensaje, tipo) {
      state.mensajes.push({ mensaje, tipo });
    },
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve(state.confirmResultado);
    },
    toastr: {
      success(mensaje) {
        state.toastr.push({ tipo: 'success', mensaje });
      },
      error(mensaje) {
        state.toastr.push({ tipo: 'error', mensaje });
      }
    }
  };

  vm.runInContext(fuenteLayout, vm.createContext(contexto), { filename: RUTA_LAYOUT });
  return { contexto, state };
}

test('cargarConfiguracionMonedaModal construye las opciones con texto plano sin HTML', () => {
  const { contexto, state } = crearEntornoLayout();
  const payload = '<img src=x onerror=alert(1)>';

  contexto.cargarConfiguracionMonedaModal();

  const llamada = state.ajax.find((c) => c.url === '/Usuario/GetConfiguracionMoneda');
  assert.ok(llamada, 'debe solicitar la configuración de moneda');

  llamada.success({
    success: true,
    object: {
      idMonedaReferencia: 2,
      monedasDisponibles: [
        { id: 1, nombre: payload },
        { id: 2, nombre: 'Dólar Oficial' }
      ]
    }
  });

  assert.equal(state.vaciados, 1);
  assert.equal(state.appendArgs.length, 3);
  for (const arg of state.appendArgs) {
    assert.equal(typeof arg, 'object', 'el append debe recibir un objeto opción, no HTML');
    assert.equal(arg.innerHTML, undefined, 'no debe asignarse innerHTML');
  }

  const opcionPayload = state.opcionesCreadas.find((o) => o.valor === 1);
  assert.ok(opcionPayload);
  assert.equal(opcionPayload.texto, payload, 'el nombre se asigna con .text()');
  assert.equal(opcionPayload.selected, false);

  const opcionSeleccionada = state.opcionesCreadas.find((o) => o.valor === 2);
  assert.ok(opcionSeleccionada);
  assert.equal(opcionSeleccionada.texto, 'Dólar Oficial');
  assert.equal(opcionSeleccionada.selected, true);
});

test('cargarConfiguracionMonedaModal usa mostrarMensaje si la respuesta no es exitosa', () => {
  const { contexto, state } = crearEntornoLayout();
  const payload = '<b>error del servidor</b>';

  contexto.cargarConfiguracionMonedaModal();
  const llamada = state.ajax.find((c) => c.url === '/Usuario/GetConfiguracionMoneda');
  llamada.success({ success: false, message: payload });

  assert.deepEqual(state.mensajes, [{ mensaje: payload, tipo: 'error' }]);

  llamada.error();
  assert.equal(state.mensajes[1].mensaje, 'Error al conectar con el servidor');
});

test('detenerSimulacion muestra mensajes del servidor con mostrarMensaje y no con toastr', async () => {
  const { contexto, state } = crearEntornoLayout();
  contexto.actualizarEstadoSimulacion = () => {};

  contexto.detenerSimulacion();
  await flush();

  const llamada = state.ajax.find((c) => c.url === '/Simulacion/DetenerSimulacion');
  assert.ok(llamada, 'debe llamar al endpoint de detener simulación');
  assert.equal(llamada.type, 'POST');
  assert.equal(llamada.headers['X-CSRF-TOKEN'], 'token-csrf');

  const payloadExito = '<script>alert(1)</script> simulacion detenida';
  llamada.success({ success: true, message: payloadExito, redirectUrl: '/Administrador/Index' });

  assert.deepEqual(state.mensajes, [{ mensaje: payloadExito, tipo: 'success' }]);
  assert.equal(state.toastr.length, 0);
  assert.equal(state.timeouts.length, 1);

  const payloadError = '<img src=x onerror=alert(2)> fallo';
  llamada.success({ success: false, message: payloadError });
  assert.deepEqual(state.mensajes[1], { mensaje: payloadError, tipo: 'error' });

  llamada.error({ responseJSON: { message: payloadError } }, 'error', 'Error de red');
  assert.deepEqual(state.mensajes[2], {
    mensaje: 'Error al detener simulación: ' + payloadError,
    tipo: 'error'
  });
  assert.equal(state.toastr.length, 0);
});

test('detenerSimulacion no llama al endpoint si el usuario cancela la confirmación', async () => {
  const { contexto, state } = crearEntornoLayout();
  state.confirmResultado = { isConfirmed: false };

  contexto.detenerSimulacion();
  await flush();

  assert.equal(state.confirmaciones.length, 1);
  assert.equal(state.ajax.length, 0);
});
