'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'captura.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Captura', 'Index.cshtml');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function plain(valor) {
  return JSON.parse(JSON.stringify(valor));
}

const ATTRS_APP = {
  'data-listar-url': '/Captura/Listar',
  'data-obtener-url': '/Captura/Obtener',
  'data-confirmar-url': '/Captura/Confirmar',
  'data-editar-url': '/Captura/Editar',
  'data-cancelar-url': '/Captura/Cancelar',
  'data-reintentar-url': '/Captura/Reintentar'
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
    modalShow: 0,
    modalHide: 0,
    reloads: 0,
    dataTableOpts: null,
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
    const esElemento = typeof selector !== 'string';
    const clave = esElemento ? '#node' : selector;
    const wrapper = {
      on(...args) {
        const delegado = args.length >= 3 ? args[1] : null;
        const handler = args[args.length - 1];
        state.handlers.push({ selector: clave, evento: args[0], delegado, handler });
        return wrapper;
      },
      val(valor) {
        if (arguments.length === 0) {
          if (selector === 'input[name="__RequestVerificationToken"]') return 'token-csrf';
          return state.valores[clave] !== undefined ? state.valores[clave] : '';
        }
        state.valores[clave] = valor;
        return wrapper;
      },
      text(valor) {
        if (arguments.length === 0) return state.textos[clave] || '';
        state.textos[clave] = valor;
        return wrapper;
      },
      addClass(clase) {
        for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(clave).add(item);
        return wrapper;
      },
      removeClass(clase) {
        for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(clave).delete(item);
        return wrapper;
      },
      attr(nombre, valor) {
        if (arguments.length === 1) {
          if (selector === '#capturaApp' && ATTRS_APP[nombre]) return ATTRS_APP[nombre];
          if (esElemento && selector) {
            if (selector.attrs && selector.attrs[nombre] !== undefined) return selector.attrs[nombre];
            if (typeof selector.getAttribute === 'function') return selector.getAttribute(nombre);
          }
          return attrsDe(clave)[nombre];
        }
        attrsDe(clave)[nombre] = valor;
        return wrapper;
      },
      removeAttr(nombre) {
        delete attrsDe(clave)[nombre];
        return wrapper;
      },
      DataTable(opciones) {
        state.dataTableOpts = opciones;
        return { ajax: { reload() { state.reloads += 1; } } };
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
    return crearWrapper(selector);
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
    },
    getElementById(id) {
      return id === 'modalCaptura' ? { id } : null;
    }
  };

  const ventana = {
    escapeHtml(valor) {
      return String(valor === null || valor === undefined ? '' : valor)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');
    },
    bootstrap: {
      Modal: {
        getOrCreateInstance() {
          return {
            show() { state.modalShow += 1; },
            hide() { state.modalHide += 1; }
          };
        }
      }
    },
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
    handler(selector, evento, delegado = null) {
      const registro = state.handlers.find((h) =>
        h.selector === selector && h.evento.includes(evento) && h.delegado === delegado);
      return registro ? registro.handler : null;
    },
    llamadas(url) {
      return state.ajax.filter((c) => c.url === url);
    }
  };
}

function capturaDto(overrides = {}) {
  return {
    id: 5,
    idUsuario: 1,
    usuarioNombre: 'Admin',
    canal: 'WhatsApp',
    proveedorMessageId: 'wamid-1',
    tipoMensaje: 'Texto',
    texto: 'Pulvericé el lote 3',
    transcripcion: null,
    estado: 'PendienteConfirmacion',
    error: null,
    fechaExpira: '2026-12-27T10:00:00',
    fechaCreacion: '2026-12-26T10:00:00',
    borrador: {
      tipo: 'Labor',
      tipoLabor: 'Pulverizacion',
      lote: 'Lote 3',
      producto: 'Glifosato',
      dosis: 2,
      unidad: 'Lt/Ha',
      costo: 100,
      observacion: 'Obs',
      fecha: '2026-12-26T00:00:00',
      resumen: 'Pulverización en Lote 3'
    },
    ...overrides
  };
}

describe('captura.js: inicialización, tabla y render', () => {
  it('inicializa DataTable con filtros, dataSrc y columnas', () => {
    const entorno = crearEntorno();
    entorno.ejecutarReady();

    assert.ok(entorno.state.dataTableOpts);
    const opts = entorno.state.dataTableOpts;
    assert.equal(opts.ajax.url, '/Captura/Listar');
    assert.equal(opts.ajax.type, 'GET');
    assert.equal(opts.columns.length, 6);
    assert.deepEqual(plain(entorno.state.handlers.map((h) => h.selector)), [
      '#btnFiltrar', '#tblCapturas tbody', '#tblCapturas tbody', '#tblCapturas tbody', '#tblCapturas tbody',
      '#btnConfirmarCaptura', '#btnCancelarCaptura', '#btnGuardarBorrador', '#btnReintentarCaptura'
    ]);

    const datos = {};
    entorno.state.valores['#filtroEstado'] = '2';
    entorno.state.valores['#filtroTipo'] = '3';
    assert.equal(opts.ajax.data(datos), datos);
    assert.equal(datos.estado, '2');
    assert.equal(datos.tipoMensaje, '3');

    assert.equal(opts.ajax.dataSrc({ success: true, listObject: [capturaDto()] }).length, 1);
    assert.deepEqual(plain(opts.ajax.dataSrc({ success: false, listObject: [capturaDto()] })), []);
    assert.deepEqual(plain(opts.ajax.dataSrc(null)), []);

    entorno.ventana.CapturaView.inicializar();
    entorno.state.handlers.forEach((h) => {
      if (h.selector === '#btnFiltrar') h.handler();
    });
    assert.equal(entorno.state.reloads, 1);
  });

  it('las columnas escapan XSS y muestran acciones según estado', () => {
    const entorno = crearEntorno();
    entorno.ejecutarReady();
    const columnas = entorno.state.dataTableOpts.columns;
    const peligro = '<img src=x onerror=alert(1)>';

    const fecha = columnas[0].render(peligro);
    assert.ok(fecha.includes('&lt;'));
    assert.ok(!fecha.includes('<img'));

    const tipo = columnas[1].render(peligro);
    assert.ok(tipo.includes('&lt;'));
    assert.ok(!tipo.includes('<img'));

    const estado = columnas[2].render(peligro);
    assert.ok(estado.includes('&lt;'));
    assert.ok(!estado.includes('<img'));

    const usuario = columnas[3].render(peligro);
    assert.ok(usuario.includes('&lt;'));

    const usuarioSinNombre = columnas[3].render(null, null, { idUsuario: 7 });
    assert.equal(usuarioSinNombre, 'Usuario #7');

    const resumen = columnas[4].render(null, null, { borrador: { resumen: peligro } });
    assert.ok(resumen.includes('&lt;'));
    assert.ok(!resumen.includes('<img'));

    const resumenError = columnas[4].render(null, null, { error: 'Falla' });
    assert.equal(resumenError, 'Falla');
    const resumenTexto = columnas[4].render(null, null, { texto: 'Hola' });
    assert.equal(resumenTexto, 'Hola');
    assert.equal(columnas[4].render(null, null, null), '-');
    assert.equal(columnas[0].render(null), '<span class="text-muted">-</span>');

    const accionesPendiente = entorno.ventana.CapturaView.accionesDeFila({
      id: peligro,
      estado: 'PendienteConfirmacion'
    });
    assert.ok(accionesPendiente.includes('btn-ver'));
    assert.ok(accionesPendiente.includes('btn-confirmar'));
    assert.ok(accionesPendiente.includes('btn-cancelar'));
    assert.ok(accionesPendiente.includes('&lt;img'));
    assert.ok(!accionesPendiente.includes('<img'));

    const accionesError = entorno.ventana.CapturaView.accionesDeFila({ id: 2, estado: 'Error' });
    assert.ok(accionesError.includes('btn-reintentar'));
    assert.ok(accionesError.includes('btn-cancelar'));
    assert.ok(!accionesError.includes('btn-confirmar'));

    const accionesConfirmada = entorno.ventana.CapturaView.accionesDeFila({ id: 3, estado: 'Confirmada' });
    assert.ok(accionesConfirmada.includes('btn-ver'));
    assert.ok(!accionesConfirmada.includes('btn-confirmar'));
    assert.ok(!accionesConfirmada.includes('btn-cancelar'));
  });

  it('abrirDetalle carga, pinta con .text/.val y muestra el modal', () => {
    const entorno = crearEntorno();
    const peligro = '<script>alert(1)</script>';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url === '/Captura/Obtener/5') {
        return { ok: { success: true, object: capturaDto({ texto: peligro, transcripcion: 'Audio', error: 'Problema' }) } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.CapturaView.abrirDetalle('5');

    assert.equal(entorno.state.ajax[0].url, '/Captura/Obtener/5');
    assert.equal(entorno.state.valores['#capturaId'], 5);
    assert.equal(entorno.state.textos['#detalleEstado'], 'PendienteConfirmacion');
    assert.equal(entorno.state.textos['#detalleExpira'], '2026-12-27 10:00');
    assert.equal(entorno.state.textos['#detalleTexto'], peligro);
    assert.equal(entorno.state.textos['#detalleTranscripcion'], 'Audio');
    assert.equal(entorno.state.textos['#detalleResumen'], 'Pulverización en Lote 3');
    assert.equal(entorno.state.textos['#detalleError'], 'Problema');
    assert.equal(entorno.state.clases['#detalleError'].has('d-none'), false);
    assert.equal(entorno.state.valores['#editTipo'], 'Labor');
    assert.equal(entorno.state.valores['#editTipoLabor'], 'Pulverizacion');
    assert.equal(entorno.state.valores['#editLote'], 'Lote 3');
    assert.equal(entorno.state.valores['#editProducto'], 'Glifosato');
    assert.equal(entorno.state.valores['#editDosis'], '2');
    assert.equal(entorno.state.valores['#editUnidad'], 'Lt/Ha');
    assert.equal(entorno.state.valores['#editCosto'], '100');
    assert.equal(entorno.state.valores['#editFecha'], '2026-12-26');
    assert.equal(entorno.state.modalShow, 1);

    // Sin error oculta el bloque y sin borrador usa defaults.
    entorno.state.onAjax = () => ({ ok: { success: true, object: capturaDto({ error: null, borrador: null }) } });
    entorno.ventana.CapturaView.abrirDetalle('5');
    assert.equal(entorno.state.clases['#detalleError'].has('d-none'), true);
    assert.equal(entorno.state.valores['#editLote'], '');
    assert.equal(entorno.state.valores['#editDosis'], '');
    assert.equal(entorno.state.valores['#editCosto'], '');
  });

  it('abrirDetalle cubre sin id, error de negocio y red', () => {
    const entorno = crearEntorno();
    let modo = 'negocio';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Obtener')) {
        if (modo === 'negocio') return { ok: { success: false, message: 'Sin captura' } };
        return { error: { responseJSON: { message: 'Red caída' } } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.CapturaView.abrirDetalle('');
    assert.equal(entorno.state.ajax.length, 0);
    entorno.ventana.CapturaView.abrirDetalle('9');
    assert.equal(entorno.state.errores[0], 'Sin captura');
    modo = 'red';
    entorno.ventana.CapturaView.abrirDetalle('9');
    assert.equal(entorno.state.errores[1], 'Red caída');
  });

  it('delegación de botones llama a las acciones correspondientes', async () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Obtener')) return { ok: { success: true, object: capturaDto() } };
      return { ok: { success: true, message: 'Hecho' } };
    };
    entorno.ejecutarReady();

    const elemento = (id) => ({ attrs: { 'data-id': id } });

    entorno.handler('#tblCapturas tbody', 'click', '.btn-ver').call(elemento('5'));
    assert.equal(entorno.state.modalShow, 1);

    entorno.handler('#tblCapturas tbody', 'click', '.btn-confirmar').call(elemento('5'));
    await flush();
    assert.equal(entorno.llamadas('/Captura/Confirmar/5').length, 1);

    entorno.handler('#tblCapturas tbody', 'click', '.btn-cancelar').call(elemento('6'));
    await flush();
    assert.equal(entorno.llamadas('/Captura/Cancelar/6').length, 1);

    entorno.handler('#tblCapturas tbody', 'click', '.btn-reintentar').call(elemento('7'));
    await flush();
    assert.equal(entorno.llamadas('/Captura/Reintentar/7').length, 1);
  });

  it('construirBorradorEditado conserva base, parsea números y limpia campos del otro tipo', () => {
    const entorno = crearEntorno();
    const api = entorno.ventana.CapturaView;
    entorno.state.valores['#editTipo'] = 'Gasto';
    entorno.state.valores['#editTipoGasto'] = 'Combustible';
    entorno.state.valores['#editTipoLabor'] = 'Pulverizacion';
    entorno.state.valores['#editFecha'] = '';
    entorno.state.valores['#editLote'] = '  ';
    entorno.state.valores['#editCultivo'] = ' Soja ';
    entorno.state.valores['#editProducto'] = ' Glifosato ';
    entorno.state.valores['#editDosis'] = '1,5';
    entorno.state.valores['#editUnidad'] = ' lt/ha ';
    entorno.state.valores['#editCosto'] = 'abc';
    entorno.state.valores['#editObservacion'] = ' obs ';

    const borrador = api.construirBorradorEditado({ tipo: 'Labor', tipoLabor: 'Siembra', idLote: 3, extra: 'x' });
    assert.equal(borrador.tipo, 'Gasto');
    assert.equal(borrador.tipoLabor, null);
    assert.equal(borrador.tipoGasto, 'Combustible');
    assert.equal(borrador.fecha, null);
    assert.equal(borrador.lote, null);
    assert.equal(borrador.cultivo, 'Soja');
    assert.equal(borrador.producto, 'Glifosato');
    assert.equal(borrador.dosis, 1.5);
    assert.equal(borrador.unidad, 'lt/ha');
    assert.equal(borrador.costo, null);
    assert.equal(borrador.observacion, 'obs');
    assert.equal(borrador.idLote, 3);
    assert.equal(borrador.extra, 'x');
    assert.ok(!Object.prototype.hasOwnProperty.call(borrador, 'constructor'));

    entorno.state.valores['#editTipo'] = 'Labor';
    entorno.state.valores['#editTipoLabor'] = '';
    entorno.state.valores['#editTipoGasto'] = 'Otros';
    const labor = api.construirBorradorEditado(null);
    assert.equal(labor.tipo, 'Labor');
    assert.equal(labor.tipoLabor, null);
    assert.equal(labor.tipoGasto, null);
    assert.equal(labor.dosis, 1.5);
  });
});

describe('captura.js: editar, confirmar, cancelar y reintentar', () => {
  it('guardarCambios requiere id, envía PUT con CSRF y maneja respuestas', () => {
    const entorno = crearEntorno();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Obtener')) return { ok: { success: true, object: capturaDto() } };
      if (opciones.url.startsWith('/Captura/Editar')) {
        if (modo === 'negocio') return { ok: { success: false, message: 'Borrador inválido' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Error red' } } };
        if (modo === 'sin-object') return { ok: { success: true, message: 'Guardado' } };
        return { ok: { success: true, message: 'Editado', object: capturaDto({ id: 5, texto: 'Nuevo' }) } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.CapturaView.guardarCambios();
    assert.equal(entorno.state.errores[0], 'No hay una captura seleccionada.');
    assert.equal(entorno.llamadas('/Captura/Editar/5').length, 0);

    entorno.ventana.CapturaView.abrirDetalle('5');
    entorno.state.valores['#editLote'] = 'Lote 3';
    entorno.ventana.CapturaView.guardarCambios();
    const llamada = entorno.llamadas('/Captura/Editar/5')[0];
    assert.equal(llamada.type, 'PUT');
    assert.equal(llamada.contentType, 'application/json');
    assert.deepEqual(plain(llamada.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(JSON.parse(llamada.data).lote, 'Lote 3');
    assert.equal(entorno.state.textos['#detalleTexto'], 'Nuevo');
    assert.ok(entorno.state.exitos.includes('Editado'));
    assert.equal(entorno.state.reloads, 1);

    modo = 'negocio';
    entorno.ventana.CapturaView.guardarCambios();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Borrador inválido');

    modo = 'red';
    entorno.ventana.CapturaView.guardarCambios();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error red');

    modo = 'sin-object';
    entorno.ventana.CapturaView.guardarCambios();
    assert.ok(entorno.state.exitos.includes('Guardado'));
  });

  it('confirmar y cancelar piden confirmación, envían POST y cierran modal', async () => {
    const entorno = crearEntorno();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Confirmar')) {
        if (modo === 'negocio') return { ok: { success: false, message: 'No confirmable' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Error red' } } };
        return { ok: { success: true, message: 'Confirmada' } };
      }
      if (opciones.url.startsWith('/Captura/Cancelar')) {
        if (modo === 'negocio') return { ok: { success: false, message: 'No cancelable' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Error red' } } };
        return { ok: { success: true, message: 'Cancelada' } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.CapturaView.confirmarCaptura('');
    assert.equal(entorno.state.errores[0], 'No hay una captura seleccionada.');

    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.CapturaView.confirmarCaptura('5');
    await flush();
    assert.equal(entorno.llamadas('/Captura/Confirmar/5').length, 0);

    entorno.state.confirmResultado = { isConfirmed: true };
    entorno.ventana.CapturaView.confirmarCaptura('5');
    await flush();
    const conf = entorno.llamadas('/Captura/Confirmar/5')[0];
    assert.equal(conf.type, 'POST');
    assert.deepEqual(plain(conf.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.ok(entorno.state.exitos.includes('Confirmada'));
    assert.equal(entorno.state.modalHide, 1);
    assert.equal(entorno.state.reloads, 1);

    entorno.ventana.CapturaView.cancelarCaptura('6');
    await flush();
    const canc = entorno.llamadas('/Captura/Cancelar/6')[0];
    assert.equal(canc.type, 'POST');
    assert.ok(entorno.state.exitos.includes('Cancelada'));
    assert.equal(entorno.state.modalHide, 2);

    modo = 'negocio';
    entorno.ventana.CapturaView.confirmarCaptura('5');
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No confirmable');

    entorno.ventana.CapturaView.cancelarCaptura('6');
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No cancelable');

    modo = 'red';
    entorno.ventana.CapturaView.confirmarCaptura('5');
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error red');

    entorno.ventana.CapturaView.cancelarCaptura('6');
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error red');

    // Sin mostrarConfirmacion no envía.
    const sinConfirm = crearEntorno();
    sinConfirm.ejecutarReady();
    delete sinConfirm.ventana.mostrarConfirmacion;
    sinConfirm.ventana.CapturaView.confirmarCaptura('5');
    await flush();
    assert.equal(sinConfirm.llamadas('/Captura/Confirmar/5').length, 0);
  });

  it('reintentar envía POST, actualiza detalle y maneja errores', () => {
    const entorno = crearEntorno();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Reintentar')) {
        if (modo === 'negocio') return { ok: { success: false, message: 'Sin datos' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Error red' } } };
        if (modo === 'sin-object') return { ok: { success: true, message: 'Reintentado' } };
        return { ok: { success: true, message: 'Listo', object: capturaDto({ id: 5, estado: 'PendienteConfirmacion' }) } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.CapturaView.reintentarCaptura('');
    assert.equal(entorno.state.errores[0], 'No hay una captura seleccionada.');

    entorno.ventana.CapturaView.reintentarCaptura('5');
    const llamada = entorno.llamadas('/Captura/Reintentar/5')[0];
    assert.equal(llamada.type, 'POST');
    assert.deepEqual(plain(llamada.headers), { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.textos['#detalleEstado'], 'PendienteConfirmacion');
    assert.ok(entorno.state.exitos.includes('Listo'));
    assert.equal(entorno.state.reloads, 1);

    modo = 'negocio';
    entorno.ventana.CapturaView.reintentarCaptura('5');
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Sin datos');

    modo = 'red';
    entorno.ventana.CapturaView.reintentarCaptura('5');
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Error red');

    modo = 'sin-object';
    entorno.ventana.CapturaView.reintentarCaptura('5');
    assert.ok(entorno.state.exitos.includes('Reintentado'));
  });

  it('botones del modal disparan las acciones usando #capturaId', async () => {
    const entorno = crearEntorno();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.startsWith('/Captura/Editar')) {
        return { ok: { success: true, object: capturaDto() } };
      }
      return { ok: { success: true, message: 'Ok' } };
    };
    entorno.ejecutarReady();
    entorno.state.valores['#capturaId'] = '5';

    entorno.handler('#btnGuardarBorrador', 'click')();
    assert.equal(entorno.llamadas('/Captura/Editar/5').length, 1);

    entorno.handler('#btnConfirmarCaptura', 'click')();
    await flush();
    assert.equal(entorno.llamadas('/Captura/Confirmar/5').length, 1);

    entorno.handler('#btnCancelarCaptura', 'click')();
    await flush();
    assert.equal(entorno.llamadas('/Captura/Cancelar/5').length, 1);

    entorno.handler('#btnReintentarCaptura', 'click')();
    assert.equal(entorno.llamadas('/Captura/Reintentar/5').length, 1);
  });

  it('mensajeDeError extrae message y usa fallback', () => {
    const entorno = crearEntorno();
    const api = entorno.ventana.CapturaView;
    assert.equal(api.mensajeDeError(null, 'Fallback'), 'Fallback');
    assert.equal(api.mensajeDeError({}, 'Fallback'), 'Fallback');
    assert.equal(api.mensajeDeError({ responseJSON: { message: '' } }, 'Error al procesar la captura.'), 'Error al procesar la captura.');
    assert.equal(api.mensajeDeError({ responseJSON: { message: 'X' } }), 'X');
  });
});

describe('guardas estáticas Captura', () => {
  test('la vista usa layout, antiforgery, data-* y script versionado', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Capturas entrantes"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/views\/captura\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /data-listar-url="\/Captura\/Listar"/);
    assert.match(fuenteVista, /data-obtener-url="\/Captura\/Obtener"/);
    assert.match(fuenteVista, /data-confirmar-url="\/Captura\/Confirmar"/);
    assert.match(fuenteVista, /data-editar-url="\/Captura\/Editar"/);
    assert.match(fuenteVista, /data-cancelar-url="\/Captura\/Cancelar"/);
    assert.match(fuenteVista, /data-reintentar-url="\/Captura\/Reintentar"/);
    assert.match(fuenteVista, /id="tblCapturas"/);
    assert.match(fuenteVista, /id="filtroEstado"/);
    assert.match(fuenteVista, /id="filtroTipo"/);
    assert.match(fuenteVista, /id="modalCaptura"/);
    assert.match(fuenteVista, /id="btnConfirmarCaptura"/);
    assert.match(fuenteVista, /id="btnCancelarCaptura"/);
    assert.match(fuenteVista, /id="btnReintentarCaptura"/);
    assert.match(fuenteVista, /id="btnGuardarBorrador"/);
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

  test('captura.js usa $.ajax, escapa XSS y no usa fetch/innerHTML', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteJs, /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /window\.CapturaView/);
    assert.match(fuenteJs, /'X-CSRF-TOKEN'/);
    assert.match(fuenteJs, /escapar\(/);
    assert.match(fuenteJs, /\.text\(/);
  });
});
