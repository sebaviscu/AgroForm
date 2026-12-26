'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'clienteAsesor.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'ClienteAsesor', 'Index.cshtml');

const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function crearEntornoVista(opciones = {}) {
  const state = {
    ready: [],
    handlers: [],
    ajax: [],
    valores: {},
    checked: {},
    textos: {},
    htmls: {},
    clases: {},
    attrs: { '#clienteAsesorApp': { 'data-es-admin': opciones.esAdmin === false ? 'false' : 'true' } },
    errores: [],
    exitos: [],
    cargas: [],
    cierres: 0,
    swalClose: 0,
    modalShow: [],
    modalHide: [],
    confirmaciones: [],
    confirmResultado: { isConfirmed: true },
    formValido: true,
    formClasses: new Set(),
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
      on(eventos, delegadoOHandler, handlerOpcional) {
        let delegado = null;
        let handler = delegadoOHandler;
        if (arguments.length === 3) {
          delegado = delegadoOHandler;
          handler = handlerOpcional;
        }
        state.handlers.push({ selector, eventos: String(eventos), delegado, handler });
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
      prop(nombre, valor) {
        if (arguments.length === 1) {
          if (nombre === 'checked') return Boolean(state.checked[selector]);
          return undefined;
        }
        if (nombre === 'checked') {
          state.checked[selector] = Boolean(valor);
        }
        return wrapper;
      },
      is(expr) {
        if (expr === ':checked') return Boolean(state.checked[selector]);
        return false;
      },
      text(valor) {
        if (arguments.length === 0) return state.textos[selector] || '';
        state.textos[selector] = valor;
        return wrapper;
      },
      html(valor) {
        if (arguments.length === 0) return state.htmls[selector] || '';
        state.htmls[selector] = valor;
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
    const resultado = state.onAjax ? state.onAjax(opciones, state) : { ok: { success: true } };
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (resultado.ok !== undefined && typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
  };

  const documento = {
    getElementById(id) {
      if (id === 'formClienteAsesor') {
        return {
          checkValidity: () => state.formValido,
          reset() {
            state.formReseteado = (state.formReseteado || 0) + 1;
          },
          classList: {
            add(clase) {
              state.formClasses.add(clase);
            }
          }
        };
      }
      if (String(id).startsWith('modal')) {
        return { id };
      }
      return null;
    }
  };

  const ventana = {
    bootstrap: {
      Modal: {
        getOrCreateInstance(elemento) {
          return {
            show() {
              state.modalShow.push(elemento.id);
            },
            hide() {
              state.modalHide.push(elemento.id);
            }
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

  // Se ejecuta en el mismo realm para que los objetos devueltos por la API
  // pura puedan compararse con assert.deepEqual (strict) sin problemas de prototipos.
  const ejecutarJs = new Function('window', 'document', 'jQuery', fuenteJs);
  ejecutarJs(ventana, documento, fakeJQuery);

  return {
    state,
    ventana,
    ejecutarReady() {
      state.ready.forEach((fn) => fn());
    },
    handler(selector, evento, delegado) {
      const registro = state.handlers.find(
        (h) => h.selector === selector
          && h.eventos.includes(evento)
          && (delegado === undefined || h.delegado === delegado)
      );
      return registro ? registro.handler : null;
    },
    llamadas(url) {
      return state.ajax.filter((c) => c.url === url);
    }
  };
}

function clienteRespuesta(overrides = {}) {
  return {
    id: 1,
    nombre: 'Establecimiento La Esperanza',
    cuit: '20-12345678-9',
    contacto: 'Juan Pérez',
    email: 'juan@campo.com',
    telefono: '+54 11 5555-5555',
    activo: true,
    observacion: 'Observación',
    cantidadCampos: 2,
    superficieTotalHectareas: 15.5,
    campos: [
      { id: 10, nombre: 'Campo Uno', superficieHectareas: 10.5 },
      { id: 11, nombre: 'Campo Dos', superficieHectareas: 5 }
    ],
    ...overrides
  };
}

let jsCore = null;
function cargarCore() {
  if (!jsCore) {
    const entorno = crearEntornoVista();
    jsCore = entorno.ventana.ClienteAsesor;
  }
  return jsCore;
}

describe('clienteAsesor: lógica pura', () => {
  it('exporta las funciones esperadas', () => {
    const core = cargarCore();
    for (const nombre of [
      'validarCliente', 'construirPayloadCliente', 'construirSolicitudGuardar',
      'construirSolicitudEliminar', 'construirSolicitudListar', 'construirSolicitudObtenerCampos',
      'construirSolicitudAsignarCampo', 'construirSolicitudQuitarCampo', 'interpretarCliente',
      'interpretarLista', 'interpretarCampos', 'normalizarCliente', 'normalizarCampo',
      'formatearHectareas', 'escapeHtml', 'obtenerMensajeError'
    ]) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser una función`);
    }
  });

  it('validarCliente rechaza entradas que no son objetos', () => {
    const core = cargarCore();
    for (const entrada of [null, undefined, [], 'texto', 123, true]) {
      const resultado = core.validarCliente(entrada);
      assert.equal(resultado.valido, false);
      assert.deepEqual(resultado.errores, ['Los datos del cliente son inválidos.']);
      assert.equal(resultado.id, null);
      assert.equal(resultado.activo, true);
    }
  });

  it('validarCliente acepta y normaliza datos válidos', () => {
    const core = cargarCore();
    const resultado = core.validarCliente({
      id: ' 5 ',
      nombre: '  Establecimiento La Esperanza  ',
      cuit: ' 20-12345678-9 ',
      contacto: ' Juan ',
      email: ' juan@campo.com ',
      telefono: ' +54 11 5555-5555 ',
      observacion: ' Nota ',
      activo: false
    });

    assert.deepEqual(resultado, {
      valido: true,
      id: 5,
      nombre: 'Establecimiento La Esperanza',
      cuit: '20-12345678-9',
      contacto: 'Juan',
      email: 'juan@campo.com',
      telefono: '+54 11 5555-5555',
      observacion: 'Nota',
      activo: false,
      errores: []
    });

    const minimo = core.validarCliente({ nombre: 'Cliente' });
    assert.equal(minimo.valido, true);
    assert.equal(minimo.id, 0);
    assert.equal(minimo.activo, true);
  });

  it('validarCliente acumula errores de nombre, CUIT, contacto, email, teléfono y observación', () => {
    const core = cargarCore();
    const resultado = core.validarCliente({
      id: 'abc',
      nombre: 'x'.repeat(201),
      cuit: '20.123',
      contacto: 'x'.repeat(201),
      email: 'invalido',
      telefono: 'x'.repeat(51),
      observacion: 'x'.repeat(1001)
    });

    assert.equal(resultado.valido, false);
    assert.equal(resultado.id, 0);
    assert.equal(resultado.errores.length, 7);
    assert.deepEqual(resultado.errores, [
      'El identificador del cliente es inválido.',
      'El nombre del cliente no puede superar los 200 caracteres.',
      'El CUIT solo puede contener números y guiones.',
      'El contacto no puede superar los 200 caracteres.',
      'Ingresá un email válido.',
      'El teléfono no es válido (máximo 50 caracteres).',
      'La observación no puede superar los 1000 caracteres.'
    ]);

    for (const nombre of ['', '   ', 'Nombre\ncontrol']) {
      const r = core.validarCliente({ nombre });
      assert.equal(r.valido, false);
      assert.ok(r.errores.some((e) => e.includes('nombre')));
    }
    assert.equal(core.validarCliente({ nombre: 'Cliente', cuit: '1'.repeat(21) }).valido, false);
    assert.equal(core.validarCliente({ nombre: 'Cliente', contacto: 'a\nb' }).valido, false);
    assert.equal(core.validarCliente({ nombre: 'Cliente', email: 'a'.repeat(195) + '@b.com' }).valido, false);
    assert.equal(core.validarCliente({ nombre: 'Cliente', telefono: '1\n2' }).valido, false);
    assert.equal(core.validarCliente({ nombre: 'Cliente', cuit: null, contacto: '', email: '  ', telefono: '', observacion: '' }).valido, true);
    assert.equal(core.validarCliente({ nombre: 'Cliente', id: -1 }).valido, false);
  });

  it('construirPayloadCliente solo incluye campos permitidos y sin datos de tenant', () => {
    const core = cargarCore();
    const resultado = core.construirPayloadCliente({
      id: '0',
      nombre: '  Cliente <script>alert(1)</script>  ',
      cuit: '',
      idLicencia: 9,
      idCampania: 9,
      cantidadCampos: 99
    });

    assert.equal(resultado.valido, true);
    assert.deepEqual(Object.keys(resultado.payload), [
      'id', 'nombre', 'cuit', 'contacto', 'email', 'telefono', 'activo', 'observacion'
    ]);
    assert.equal(resultado.payload.nombre, 'Cliente <script>alert(1)</script>');
    assert.equal(resultado.payload.idLicencia, undefined);

    const invalido = core.construirPayloadCliente({ nombre: '   ' });
    assert.equal(invalido.valido, false);
    assert.equal(invalido.payload, null);
  });

  it('construirHeaders omite tokens inválidos y usa X-CSRF-TOKEN', () => {
    const core = cargarCore();
    assert.deepEqual(core.construirHeaders('  tok '), { 'X-CSRF-TOKEN': 'tok' });
    for (const token of [undefined, null, '', '   ', 123, {}, false]) {
      assert.deepEqual(core.construirHeaders(token), {});
    }
  });

  it('construirSolicitudGuardar usa Create/PUT según el id y envía CSRF', () => {
    const core = cargarCore();
    const alta = core.construirSolicitudGuardar({ nombre: 'Cliente' }, ' token ');
    assert.equal(alta.valido, true);
    assert.equal(alta.solicitud.url, '/ClienteAsesor/Create');
    assert.equal(alta.solicitud.type, 'POST');
    assert.equal(alta.solicitud.contentType, 'application/json');
    assert.equal(alta.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(alta.solicitud.data), {
      id: 0,
      nombre: 'Cliente',
      cuit: '',
      contacto: '',
      email: '',
      telefono: '',
      activo: true,
      observacion: ''
    });
    assert.deepEqual(alta.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });

    const edicion = core.construirSolicitudGuardar({ id: '5', nombre: 'Cliente' }, undefined);
    assert.equal(edicion.solicitud.url, '/ClienteAsesor/Update');
    assert.equal(edicion.solicitud.type, 'PUT');
    assert.deepEqual(edicion.solicitud.headers, {});

    const invalido = core.construirSolicitudGuardar({ nombre: '' }, 'token');
    assert.equal(invalido.valido, false);
    assert.equal(invalido.solicitud, null);
  });

  it('construirSolicitudListar arma la URL con filtro opcional', () => {
    const core = cargarCore();
    assert.equal(core.construirSolicitudListar(undefined).url, '/ClienteAsesor/Listar');
    assert.equal(core.construirSolicitudListar(null).url, '/ClienteAsesor/Listar');
    assert.equal(core.construirSolicitudListar('').url, '/ClienteAsesor/Listar');
    assert.equal(core.construirSolicitudListar(true).url, '/ClienteAsesor/Listar?activo=true');
    assert.equal(core.construirSolicitudListar('true').url, '/ClienteAsesor/Listar?activo=true');
    assert.equal(core.construirSolicitudListar(false).url, '/ClienteAsesor/Listar?activo=false');
    assert.equal(core.construirSolicitudListar('false').url, '/ClienteAsesor/Listar?activo=false');
    assert.deepEqual(core.construirSolicitudObtenerCampos(), {
      url: '/ClienteAsesor/ObtenerCampos',
      type: 'GET',
      dataType: 'json'
    });
  });

  it('construirSolicitudEliminar valida el id y usa DELETE con CSRF', () => {
    const core = cargarCore();
    for (const id of [5, '5', ' 5 ']) {
      const resultado = core.construirSolicitudEliminar(id, ' token ');
      assert.equal(resultado.valido, true);
      assert.equal(resultado.solicitud.url, '/ClienteAsesor/Delete/5');
      assert.equal(resultado.solicitud.type, 'DELETE');
      assert.equal(resultado.solicitud.dataType, 'json');
      assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });
    }
    assert.deepEqual(core.construirSolicitudEliminar(5, undefined).solicitud.headers, {});

    for (const id of [0, '0', -1, 1.5, '1.5', 'abc', '1/../2', null, undefined, {}, [], true]) {
      assert.deepEqual(core.construirSolicitudEliminar(id, 'token'), {
        valido: false,
        solicitud: null,
        errores: ['El identificador del cliente es inválido.']
      });
    }
  });

  it('construirSolicitudAsignarCampo y QuitarCampo validan ids y envían JSON con CSRF', () => {
    const core = cargarCore();
    const asignar = core.construirSolicitudAsignarCampo('1', '10', ' token ');
    assert.equal(asignar.valido, true);
    assert.equal(asignar.solicitud.url, '/ClienteAsesor/AsignarCampo');
    assert.equal(asignar.solicitud.type, 'POST');
    assert.equal(asignar.solicitud.contentType, 'application/json');
    assert.equal(asignar.solicitud.dataType, 'json');
    assert.deepEqual(JSON.parse(asignar.solicitud.data), { idCliente: 1, idCampo: 10 });
    assert.deepEqual(asignar.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });

    const quitar = core.construirSolicitudQuitarCampo(1, '10', undefined);
    assert.equal(quitar.solicitud.url, '/ClienteAsesor/QuitarCampo');
    assert.deepEqual(JSON.parse(quitar.solicitud.data), { idCliente: 1, idCampo: 10 });
    assert.deepEqual(quitar.solicitud.headers, {});

    for (const [idCliente, idCampo] of [[0, 1], [1, 0], ['', '1'], ['1', ''], ['x', '1']]) {
      assert.deepEqual(core.construirSolicitudAsignarCampo(idCliente, idCampo, 'tok'), {
        valido: false,
        solicitud: null,
        errores: ['El cliente y el campo son obligatorios.']
      });
    }
  });

  it('normaliza e interpreta clientes, campos y decimales con tolerancia a entradas inválidas', () => {
    const core = cargarCore();

    assert.deepEqual(core.normalizarCampo(null), { id: 0, nombre: '', superficieHectareas: null });
    assert.deepEqual(core.normalizarCampo({ id: '3', nombre: 'Campo', superficieHectareas: '12,5' }), {
      id: 3, nombre: 'Campo', superficieHectareas: null
    });
    assert.deepEqual(core.normalizarCampo({ id: '3', nombre: 'Campo', superficieHectareas: '12.5' }), {
      id: 3, nombre: 'Campo', superficieHectareas: 12.5
    });

    const vacio = core.normalizarCliente(null);
    assert.equal(vacio.id, 0);
    assert.equal(vacio.activo, false);
    assert.deepEqual(vacio.campos, []);

    const normalizado = core.normalizarCliente({
      id: '7',
      nombre: 'Cliente',
      activo: true,
      campos: [{ id: 1, nombre: 'Campo' }, { id: 0 }, null]
    });
    assert.equal(normalizado.id, 7);
    assert.equal(normalizado.cantidadCampos, 1);
    assert.equal(normalizado.campos.length, 1);

    assert.equal(core.formatearHectareas(null), '-');
    assert.equal(core.formatearHectareas('abc'), '-');
    assert.equal(core.formatearHectareas(0), '0,00 ha');
    assert.equal(core.formatearHectareas(12.5), '12,50 ha');

    assert.deepEqual(core.interpretarCliente(null), {
      ok: false, mensaje: 'No se pudo procesar el cliente.', cliente: null
    });
    assert.deepEqual(core.interpretarCliente({ success: false, message: 'Sin permiso' }), {
      ok: false, mensaje: 'Sin permiso', cliente: null
    });
    assert.deepEqual(core.interpretarCliente({ success: true }), { ok: true, mensaje: '', cliente: null });
    assert.deepEqual(core.interpretarCliente({ success: true, object: [] }), { ok: true, mensaje: '', cliente: null });
    assert.equal(core.interpretarCliente({ success: true, object: { id: 1, nombre: 'Cliente' } }).cliente.id, 1);

    assert.deepEqual(core.interpretarLista(null), {
      ok: false, mensaje: 'No se pudieron obtener los clientes.', clientes: []
    });
    assert.deepEqual(core.interpretarLista({ success: false, message: 'Error' }), {
      ok: false, mensaje: 'Error', clientes: []
    });
    assert.deepEqual(core.interpretarLista({ success: true, listObject: 'x' }), {
      ok: true, mensaje: '', clientes: []
    });
    assert.equal(core.interpretarLista({ success: true, listObject: [{ id: 1, nombre: 'A' }, { id: 0 }] }).clientes.length, 1);

    assert.deepEqual(core.interpretarCampos(null), {
      ok: false, mensaje: 'No se pudieron obtener los campos.', campos: []
    });
    assert.deepEqual(core.interpretarCampos({ success: false, message: 'Error' }), {
      ok: false, mensaje: 'Error', campos: []
    });
    assert.deepEqual(core.interpretarCampos({ success: true, listObject: [{ id: 1, nombre: 'Campo' }, { id: 0 }] }).campos, [
      { id: 1, nombre: 'Campo', superficieHectareas: null }
    ]);

    assert.equal(core.obtenerMensajeError(null), 'Error al conectar con el servidor.');
    assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error del servidor' } }), 'Error del servidor');
    assert.equal(core.escapeHtml('<img src=x onerror="alert(1)">&\'`'), '&lt;img src=x onerror=&quot;alert(1)&quot;&gt;&amp;&#39;&#96;');
    assert.equal(core.escapeHtml(null), '');
  });
});

describe('clienteAsesor.js: listado, alta, edición, campos y CSRF', () => {
  it('al iniciar lista clientes, escapa XSS y muestra resumen y acciones de admin', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return {
          ok: {
            success: true,
            listObject: [
              clienteRespuesta({ id: 1, nombre: '<img src=x onerror=alert(1)>', cantidadCampos: 2, superficieTotalHectareas: 15.5 }),
              clienteRespuesta({ id: 2, nombre: 'Inactivo SA', activo: false, cantidadCampos: 0, superficieTotalHectareas: null, campos: [] })
            ]
          }
        };
      }
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();

    assert.equal(entorno.state.ajax[0].url, '/ClienteAsesor/Listar');
    assert.equal(entorno.state.ajax[0].type, 'GET');
    const html = entorno.state.htmls['#tblClientesAsesorBody'];
    assert.ok(html.includes('&lt;img src=x onerror=alert(1)&gt;'));
    assert.ok(!html.includes('<img src=x'));
    assert.ok(html.includes('Activo'));
    assert.ok(html.includes('Inactivo'));
    assert.ok(html.includes('15,50 ha'));
    assert.ok(html.includes('btn-editar-cliente'));
    assert.ok(html.includes('btn-campos-cliente'));
    assert.ok(html.includes('btn-eliminar-cliente'));
    assert.equal(entorno.state.clases['#btnNuevoClienteAsesor'] === undefined, true);

    entorno.state.valores['#filtroEstado'] = 'false';
    entorno.handler('#filtroEstado', 'change')();
    assert.equal(entorno.state.ajax[entorno.state.ajax.length - 1].url, '/ClienteAsesor/Listar?activo=false');
  });

  it('lista vacía, error de negocio y error de red', () => {
    const entorno = crearEntornoVista();
    let modo = 'vacio';
    entorno.state.onAjax = () => {
      if (modo === 'vacio') return { ok: { success: true, listObject: [] } };
      if (modo === 'error') return { ok: { success: false, message: 'Sin permiso' } };
      return { error: { responseJSON: { message: 'Servidor caído' } } };
    };

    entorno.ejecutarReady();
    assert.match(entorno.state.htmls['#tblClientesAsesorBody'], /No hay clientes cargados/);

    modo = 'error';
    entorno.ventana.ClienteAsesor.cargarClientes();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Sin permiso');

    modo = 'red';
    entorno.ventana.ClienteAsesor.cargarClientes();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');
  });

  it('para Operador no muestra acciones de escritura y bloquea escrituras', () => {
    const entorno = crearEntornoVista({ esAdmin: false });
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      return { ok: { success: true, listObject: [] } };
    };

    entorno.ejecutarReady();

    assert.equal(entorno.state.clases['#btnNuevoClienteAsesor'].has('d-none'), true);
    assert.ok(!entorno.state.htmls['#tblClientesAsesorBody'].includes('btn-editar-cliente'));

    const total = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.abrirAlta();
    entorno.ventana.ClienteAsesor.guardarCliente();
    entorno.ventana.ClienteAsesor.eliminarCliente(1);
    entorno.ventana.ClienteAsesor.asignarCampo();
    entorno.ventana.ClienteAsesor.quitarCampo(10);
    assert.equal(entorno.state.ajax.length, total);
    assert.equal(entorno.state.modalShow.length, 0);
  });

  it('abre alta, guarda usando Create con CSRF y recarga', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (opciones.url === '/ClienteAsesor/Create') {
        return { ok: { success: true, message: 'Cliente creado', object: clienteRespuesta({ id: 9 }) } };
      }
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirAlta();

    assert.deepEqual(entorno.state.modalShow, ['modalClienteAsesor']);
    assert.equal(entorno.state.valores['#idClienteAsesor'], '');
    assert.equal(entorno.state.valores['#nombreClienteAsesor'], '');
    assert.equal(entorno.state.checked['#activoClienteAsesor'], true);
    assert.equal(entorno.state.textos['#modalClienteAsesorLabel'], 'Nuevo cliente');

    entorno.state.valores['#nombreClienteAsesor'] = '  Nuevo Cliente  ';
    entorno.state.valores['#cuitClienteAsesor'] = ' 20-12345678-9 ';
    entorno.state.valores['#contactoClienteAsesor'] = ' Ana ';
    entorno.state.valores['#emailClienteAsesor'] = ' ana@campo.com ';
    entorno.state.valores['#telefonoClienteAsesor'] = ' 123 ';
    entorno.state.valores['#observacionClienteAsesor'] = ' Nota ';
    entorno.state.checked['#activoClienteAsesor'] = false;

    const antesListar = entorno.llamadas('/ClienteAsesor/Listar').length;
    entorno.ventana.ClienteAsesor.guardarCliente();

    const guardar = entorno.llamadas('/ClienteAsesor/Create')[0];
    assert.ok(guardar);
    assert.equal(guardar.type, 'POST');
    assert.equal(guardar.contentType, 'application/json');
    assert.equal(guardar.dataType, 'json');
    assert.deepEqual(JSON.parse(guardar.data), {
      id: 0,
      nombre: 'Nuevo Cliente',
      cuit: '20-12345678-9',
      contacto: 'Ana',
      email: 'ana@campo.com',
      telefono: '123',
      activo: false,
      observacion: 'Nota'
    });
    assert.deepEqual(guardar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.ok(entorno.state.modalHide.includes('modalClienteAsesor'));
    assert.deepEqual(entorno.state.exitos, ['Cliente creado']);
    assert.equal(entorno.llamadas('/ClienteAsesor/Listar').length, antesListar + 1);
  });

  it('valida antes de guardar y maneja errores de backend, red y fallback de carga', async () => {
    const entorno = crearEntornoVista();
    let modo = 'negocio';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (modo === 'negocio') return { ok: { success: false, message: 'Nombre duplicado' } };
      if (modo === 'red') return { error: { responseJSON: { message: 'Servidor caído' } } };
      return { ok: { success: true, message: 'Guardado sin objeto' } };
    };

    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirAlta();

    // Formulario HTML inválido.
    entorno.state.formValido = false;
    const total = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.guardarCliente();
    assert.equal(entorno.state.ajax.length, total);
    assert.equal(entorno.state.formClasses.has('was-validated'), true);

    // Datos inválidos para la lógica cliente.
    entorno.state.formValido = true;
    entorno.state.valores['#nombreClienteAsesor'] = '   ';
    entorno.ventana.ClienteAsesor.guardarCliente();
    assert.equal(entorno.state.ajax.length, total);
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /nombre del cliente/);

    // Error de negocio.
    entorno.state.valores['#nombreClienteAsesor'] = 'Cliente';
    entorno.ventana.ClienteAsesor.guardarCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Nombre duplicado');

    // Error de red y fallback de Swal al ocultar carga.
    delete entorno.ventana.cerrarAlertas;
    entorno.ventana.Swal = {
      close() {
        entorno.state.swalClose += 1;
      }
    };
    modo = 'red';
    entorno.ventana.ClienteAsesor.guardarCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');
    assert.equal(entorno.state.swalClose, 1);

    // Respuesta sin object igualmente cierra y recarga.
    modo = 'sin-object';
    const antesListar = entorno.llamadas('/ClienteAsesor/Listar').length;
    entorno.ventana.ClienteAsesor.guardarCliente();
    assert.equal(entorno.llamadas('/ClienteAsesor/Listar').length, antesListar + 1);
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Guardado sin objeto');
  });

  it('abre edición con los datos del cliente y guarda con PUT', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (opciones.url === '/ClienteAsesor/Update') {
        return { ok: { success: true, message: 'Cliente actualizado', object: clienteRespuesta() } };
      }
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirEdicion(1);

    assert.deepEqual(entorno.state.modalShow, ['modalClienteAsesor']);
    assert.equal(entorno.state.valores['#idClienteAsesor'], '1');
    assert.equal(entorno.state.valores['#nombreClienteAsesor'], 'Establecimiento La Esperanza');
    assert.equal(entorno.state.valores['#cuitClienteAsesor'], '20-12345678-9');
    assert.equal(entorno.state.valores['#contactoClienteAsesor'], 'Juan Pérez');
    assert.equal(entorno.state.valores['#emailClienteAsesor'], 'juan@campo.com');
    assert.equal(entorno.state.valores['#telefonoClienteAsesor'], '+54 11 5555-5555');
    assert.equal(entorno.state.valores['#observacionClienteAsesor'], 'Observación');
    assert.equal(entorno.state.checked['#activoClienteAsesor'], true);
    assert.equal(entorno.state.textos['#modalClienteAsesorLabel'], 'Editar cliente');

    entorno.state.valores['#contactoClienteAsesor'] = 'Nuevo contacto';
    entorno.ventana.ClienteAsesor.guardarCliente();

    const actualizar = entorno.llamadas('/ClienteAsesor/Update')[0];
    assert.ok(actualizar);
    assert.equal(actualizar.type, 'PUT');
    assert.equal(JSON.parse(actualizar.data).id, 1);
    assert.equal(JSON.parse(actualizar.data).contacto, 'Nuevo contacto');
    assert.deepEqual(actualizar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
  });

  it('abrirEdicion y abrirCampos con id desconocido muestran error sin modal', () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    entorno.ventana.ClienteAsesor.abrirEdicion(999);
    entorno.ventana.ClienteAsesor.abrirCampos(999);
    entorno.ventana.ClienteAsesor.eliminarCliente(999);

    assert.equal(entorno.state.modalShow.length, 0);
    assert.equal(entorno.state.errores.length, 3);
    assert.equal(entorno.state.errores[0], 'No se encontró el cliente seleccionado.');
  });

  it('eliminarCliente confirma, usa DELETE con CSRF y maneja cancelación/errores', async () => {
    const entorno = crearEntornoVista();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (opciones.url.indexOf('/ClienteAsesor/Delete/') === 0) {
        if (modo === 'error') return { error: { responseJSON: { message: 'No se pudo borrar' } } };
        if (modo === 'negocio') return { ok: { success: false, message: 'Bloqueado' } };
        return { ok: { success: true, message: 'Cliente dado de baja' } };
      }
      return { ok: { success: true } };
    };
    entorno.ejecutarReady();

    // Cancelar no envía el DELETE.
    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.ClienteAsesor.eliminarCliente(1);
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.llamadas('/ClienteAsesor/Delete/1').length, 0);

    // Confirmar envía DELETE con CSRF y recarga.
    entorno.state.confirmResultado = { isConfirmed: true };
    const antesListar = entorno.llamadas('/ClienteAsesor/Listar').length;
    entorno.ventana.ClienteAsesor.eliminarCliente(1);
    await flush();
    const eliminar = entorno.llamadas('/ClienteAsesor/Delete/1')[0];
    assert.ok(eliminar);
    assert.equal(eliminar.type, 'DELETE');
    assert.equal(eliminar.dataType, 'json');
    assert.deepEqual(eliminar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.llamadas('/ClienteAsesor/Listar').length, antesListar + 1);
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Cliente dado de baja');

    // Error de negocio y de red.
    modo = 'negocio';
    entorno.ventana.ClienteAsesor.eliminarCliente(1);
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Bloqueado');

    modo = 'error';
    entorno.ventana.ClienteAsesor.eliminarCliente(1);
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se pudo borrar');

    // Sin función de confirmación disponible no envía nada.
    const sinConfirmacion = crearEntornoVista();
    sinConfirmacion.state.onAjax = () => ({ ok: { success: true, listObject: [clienteRespuesta()] } });
    sinConfirmacion.ejecutarReady();
    delete sinConfirmacion.ventana.mostrarConfirmacion;
    sinConfirmacion.ventana.ClienteAsesor.eliminarCliente(1);
    await flush();
    assert.equal(sinConfirmacion.llamadas('/ClienteAsesor/Delete/1').length, 0);
  });

  it('abre campos, lista asignados, asigna y quita campos con CSRF y render escapado', () => {
    const entorno = crearEntornoVista();
    let clienteActual = clienteRespuesta({
      id: 1,
      campos: [
        { id: 10, nombre: 'Campo <b>Uno</b>', superficieHectareas: 10.5 },
        { id: 11, nombre: 'Campo Dos', superficieHectareas: null }
      ],
      cantidadCampos: 2,
      superficieTotalHectareas: 10.5
    });
    const todosCampos = [
      { id: 10, nombre: 'Campo <b>Uno</b>', superficieHectareas: 10.5 },
      { id: 11, nombre: 'Campo Dos', superficieHectareas: null },
      { id: 12, nombre: 'Campo Tres', superficieHectareas: 5.5 }
    ];
    let modo = 'ok';

    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteActual] } };
      }
      if (opciones.url === '/ClienteAsesor/ObtenerCampos') {
        return { ok: { success: true, listObject: todosCampos } };
      }
      if (opciones.url === '/ClienteAsesor/AsignarCampo') {
        if (modo === 'negocio') return { ok: { success: false, message: 'No asignable' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Red caída' } } };
        clienteActual = { ...clienteActual, campos: [...clienteActual.campos, todosCampos[2]], cantidadCampos: 3, superficieTotalHectareas: 16 };
        return { ok: { success: true, message: 'Campo asignado', object: clienteActual } };
      }
      if (opciones.url === '/ClienteAsesor/QuitarCampo') {
        if (modo === 'negocio') return { ok: { success: false, message: 'No se puede quitar' } };
        if (modo === 'red') return { error: { responseJSON: { message: 'Red caída' } } };
        clienteActual = { ...clienteActual, campos: clienteActual.campos.filter((c) => c.id !== 11), cantidadCampos: 2, superficieTotalHectareas: 16 };
        return { ok: { success: true, message: 'Campo quitado', object: clienteActual } };
      }
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirCampos(1);

    assert.deepEqual(entorno.state.modalShow, ['modalCamposCliente']);
    assert.equal(entorno.state.valores['#idClienteCampos'], '1');
    assert.equal(entorno.state.textos['#nombreClienteCampos'], 'Establecimiento La Esperanza');
    assert.equal(entorno.state.textos['#conteoCamposCliente'], '2');
    assert.equal(entorno.llamadas('/ClienteAsesor/ObtenerCampos').length, 1);

    const asignadosHtml = entorno.state.htmls['#listaCamposAsignados'];
    assert.ok(asignadosHtml.includes('Campo &lt;b&gt;Uno&lt;/b&gt;'));
    assert.ok(!asignadosHtml.includes('<b>Uno</b>'));
    assert.ok(asignadosHtml.includes('10,50 ha'));
    assert.ok(asignadosHtml.includes('btn-quitar-campo'));

    const selectHtml = entorno.state.htmls['#selectCampoDisponible'];
    assert.ok(selectHtml.includes('Campo Tres (5,50 ha)'));
    assert.ok(!selectHtml.includes('Campo &lt;b&gt;Uno'));

    // Asignar campo.
    entorno.state.valores['#selectCampoDisponible'] = '12';
    entorno.ventana.ClienteAsesor.asignarCampo();
    const asignar = entorno.llamadas('/ClienteAsesor/AsignarCampo')[0];
    assert.ok(asignar);
    assert.equal(asignar.type, 'POST');
    assert.equal(asignar.contentType, 'application/json');
    assert.deepEqual(JSON.parse(asignar.data), { idCliente: 1, idCampo: 12 });
    assert.deepEqual(asignar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.textos['#conteoCamposCliente'], '3');
    assert.ok(entorno.state.htmls['#listaCamposAsignados'].includes('Campo Tres'));
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Campo asignado');

    // Quitar campo.
    entorno.state.valores['#selectCampoDisponible'] = '';
    entorno.ventana.ClienteAsesor.quitarCampo(11);
    const quitar = entorno.llamadas('/ClienteAsesor/QuitarCampo')[0];
    assert.ok(quitar);
    assert.deepEqual(JSON.parse(quitar.data), { idCliente: 1, idCampo: 11 });
    assert.deepEqual(quitar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.textos['#conteoCamposCliente'], '2');
    assert.ok(!entorno.state.htmls['#listaCamposAsignados'].includes('Campo Dos'));
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Campo quitado');

    // Validación: sin campo seleccionado no llama al backend.
    const antes = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.asignarCampo();
    assert.equal(entorno.state.ajax.length, antes);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El cliente y el campo son obligatorios.');

    entorno.ventana.ClienteAsesor.quitarCampo('');
    assert.equal(entorno.state.ajax.length, antes);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El cliente y el campo son obligatorios.');

    // Errores de negocio y red en asignar.
    modo = 'negocio';
    entorno.state.valores['#selectCampoDisponible'] = '12';
    entorno.ventana.ClienteAsesor.asignarCampo();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No asignable');

    modo = 'red';
    entorno.ventana.ClienteAsesor.asignarCampo();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red caída');

    // Errores de negocio y red en quitar.
    modo = 'negocio';
    entorno.ventana.ClienteAsesor.quitarCampo(11);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se puede quitar');

    modo = 'red';
    entorno.ventana.ClienteAsesor.quitarCampo(11);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red caída');
  });

  it('maneja errores de carga de campos y respuestas exitosas sin cliente', () => {
    const entorno = crearEntornoVista();
    let modoCampos = 'error';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta({ campos: [], cantidadCampos: 0 })] } };
      }
      if (opciones.url === '/ClienteAsesor/ObtenerCampos') {
        if (modoCampos === 'error') return { ok: { success: false, message: 'Campos bloqueados' } };
        if (modoCampos === 'red') return { error: { responseJSON: { message: 'Red campos' } } };
        return { ok: { success: true, listObject: [] } };
      }
      if (opciones.url === '/ClienteAsesor/QuitarCampo') {
        return { ok: { success: true, message: 'Sin objeto' } };
      }
      return { ok: { success: true } };
    };

    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirCampos(1);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Campos bloqueados');

    modoCampos = 'red';
    entorno.ventana.ClienteAsesor.cargarCamposDisponibles();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red campos');

    modoCampos = 'vacio';
    entorno.ventana.ClienteAsesor.cargarCamposDisponibles();
    assert.match(entorno.state.htmls['#selectCampoDisponible'], /Seleccioná un campo/);

    // Respuesta exitosa sin objeto en quitar: no actualiza cache pero confirma.
    entorno.state.valores['#idClienteCampos'] = '1';
    entorno.ventana.ClienteAsesor.quitarCampo(11);
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Sin objeto');

    // Quitar sin campos asignados renderiza el mensaje de lista vacía.
    entorno.state.htmls['#listaCamposAsignados'] = '';
    entorno.ventana.ClienteAsesor.abrirCampos(1);
    assert.match(entorno.state.htmls['#listaCamposAsignados'], /Sin campos asignados/);
  });

  it('los handlers delegados disparan edición, campos, eliminación y quitar campo', async () => {
    const entorno = crearEntornoVista();
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (opciones.url === '/ClienteAsesor/ObtenerCampos') {
        return { ok: { success: true, listObject: [{ id: 10, nombre: 'Campo Uno' }, { id: 11, nombre: 'Campo Dos' }] } };
      }
      if (opciones.url === '/ClienteAsesor/QuitarCampo') {
        return { ok: { success: true, message: 'Quitado', object: clienteRespuesta({ campos: [], cantidadCampos: 0 }) } };
      }
      return { ok: { success: true, success: true, listObject: [] } };
    };
    entorno.ejecutarReady();

    entorno.state.attrs['#node'] = { 'data-id': '1' };
    entorno.handler('#tblClientesAsesorBody', 'click', '.btn-editar-cliente')();
    assert.deepEqual(entorno.state.modalShow, ['modalClienteAsesor']);

    entorno.state.attrs['#node'] = { 'data-id': '1' };
    entorno.handler('#tblClientesAsesorBody', 'click', '.btn-campos-cliente')();
    assert.deepEqual(entorno.state.modalShow, ['modalClienteAsesor', 'modalCamposCliente']);

    entorno.state.attrs['#node'] = { 'data-id': '1' };
    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.handler('#tblClientesAsesorBody', 'click', '.btn-eliminar-cliente')();
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 1);

    entorno.state.attrs['#node'] = { 'data-campo-id': '11' };
    entorno.handler('#listaCamposAsignados', 'click', '.btn-quitar-campo')();
    assert.equal(entorno.llamadas('/ClienteAsesor/QuitarCampo').length, 1);
    assert.deepEqual(JSON.parse(entorno.llamadas('/ClienteAsesor/QuitarCampo')[0].data), { idCliente: 1, idCampo: 11 });

    // Nueva inicialización no repite la carga.
    const antes = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.inicializar();
    assert.equal(entorno.state.ajax.length, antes);
  });

  it('inicializa sin bootstrap disponible sin romper', () => {
    const entorno = crearEntornoVista();
    delete entorno.ventana.bootstrap;
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      return { ok: { success: true, listObject: [] } };
    };
    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirAlta();
    entorno.ventana.ClienteAsesor.abrirCampos(1);
    assert.equal(entorno.state.modalShow.length, 0);
  });
});

describe('guardas estáticas de la vista y script de cartera', () => {
  test('la vista usa el layout, antiforgery, data-es-admin y scripts versionados', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Clientes del asesor"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script\s+src="~\/js\/views\/clienteAsesor\.js"\s+asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /id="clienteAsesorApp"[^>]*data-es-admin="@\(esAdmin \? "true" : "false"\)"/);
    assert.match(fuenteVista, /id="tblClientesAsesorBody"/);
    assert.match(fuenteVista, /id="modalClienteAsesor"/);
    assert.match(fuenteVista, /id="modalCamposCliente"/);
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

  test('clienteAsesor.js usa $.ajax, escapeHtml y CSRF; sin fetch, innerHTML ni fetch de tenant', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|idLicencia|IdCampania|idCampania|IdUsuario|idUsuario/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /'X-CSRF-TOKEN'/);
    assert.match(fuenteJs, /function escapeHtml\(valor\)/);
    assert.match(fuenteJs, /\/ClienteAsesor\/Create/);
    assert.match(fuenteJs, /\/ClienteAsesor\/Update/);
    assert.match(fuenteJs, /\/ClienteAsesor\/Delete\//);
    assert.match(fuenteJs, /\/ClienteAsesor\/AsignarCampo/);
    assert.match(fuenteJs, /\/ClienteAsesor\/QuitarCampo/);
    assert.match(fuenteJs, /\/ClienteAsesor\/ObtenerCampos/);
    assert.match(fuenteJs, /window\.mostrarConfirmacion\(/);
    assert.match(fuenteJs, /window\.mostrarError\(/);
    assert.match(fuenteJs, /window\.mostrarExito\(/);
    assert.match(fuenteJs, /window\.mostrarLoading\(/);
    assert.match(fuenteJs, /\.text\(/);
  });
});
