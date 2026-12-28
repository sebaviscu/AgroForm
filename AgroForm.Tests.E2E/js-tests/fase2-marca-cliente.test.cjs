'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'marcaAsesor-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'clienteAsesor.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'ClienteAsesor', 'Index.cshtml');

const core = require(RUTA_CORE);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

function FakeFormData() {
  this.entries = [];
  FakeFormData.instancias.push(this);
}
FakeFormData.instancias = [];
FakeFormData.prototype.append = function (clave, valor) {
  this.entries.push([clave, valor]);
};

function crearEntorno(opciones = {}) {
  const state = {
    ready: [],
    handlers: [],
    ajax: [],
    pendientes: [],
    valores: {},
    checked: {},
    textos: {},
    htmls: {},
    clases: {},
    attrs: {
      '#clienteAsesorApp': { 'data-es-admin': opciones.esAdmin === false ? 'false' : 'true' }
    },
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
    formReseteado: 0,
    archivoFiles: [],
    sincrono: true,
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
    if (!state.sincrono) {
      state.pendientes.push(opciones);
      return;
    }
    const resultado = state.onAjax ? state.onAjax(opciones, state) : { ok: { success: true } };
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
  };

  const documento = {
    getElementById(id) {
      if (id === 'formClienteAsesor' || id === 'formMarcaCliente') {
        return {
          checkValidity: () => state.formValido,
          reset() {
            state.formReseteado += 1;
          },
          classList: {
            add(clase) {
              state.formClasses.add(clase);
            }
          }
        };
      }
      if (id === 'archivoLogoCliente') {
        return {
          get files() {
            return state.archivoFiles;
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
    MarcaAsesorCore: core,
    FormData: FakeFormData,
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
    },
    llamadasInicio(prefijo) {
      return state.ajax.filter((c) => c.url.indexOf(prefijo) === 0);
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
    observacion: '',
    cantidadCampos: 0,
    superficieTotalHectareas: null,
    campos: [],
    ...overrides
  };
}

function marcaRespuesta(overrides = {}) {
  return {
    success: true,
    message: 'OK',
    object: {
      idClienteAsesor: 1,
      nombreComercial: 'Campo SA',
      emailContacto: 'info@campo.com',
      telefonoContacto: '+54 11 5555-5555',
      colorPrimario: '#0D6EFD',
      colorSecundario: '#6C757D',
      textoPie: 'Pie del informe',
      tieneLogo: true,
      logoVersion: '7',
      ...overrides
    }
  };
}

let apiCache = null;
function cargarApi() {
  if (!apiCache) {
    const entorno = crearEntorno();
    apiCache = entorno.ventana.ClienteAsesor;
  }
  return apiCache;
}

function crearEntornoMarca(opciones = {}) {
  const entorno = crearEntorno(opciones);
  entorno.state.onAjax = (opcionesAjax) => {
    if (opcionesAjax.url.indexOf('/ClienteAsesor/Listar') === 0) {
      return {
        ok: {
          success: true,
          listObject: [clienteRespuesta({ id: 1, nombre: '<b>Cliente</b> <img src=x onerror=alert(1)>' })]
        }
      };
    }
    if (opcionesAjax.url.indexOf('/MarcaAsesor/Get?idClienteAsesor=') === 0) {
      return { ok: marcaRespuesta() };
    }
    if (opcionesAjax.url.indexOf('/MarcaAsesor/Guardar?idClienteAsesor=') === 0) {
      return {
        ok: {
          success: true,
          message: 'Marca del cliente guardada',
          object: marcaRespuesta({
            nombreComercial: 'Nuevo SA',
            colorPrimario: '#AABBCC'
          }).object
        }
      };
    }
    if (opcionesAjax.url.indexOf('/MarcaAsesor/SubirLogo?idClienteAsesor=') === 0) {
      return {
        ok: {
          success: true,
          message: 'Logo actualizado',
          object: marcaRespuesta({ tieneLogo: true, logoVersion: '8' }).object
        }
      };
    }
    if (opcionesAjax.url.indexOf('/MarcaAsesor/EliminarLogo?idClienteAsesor=') === 0) {
      return {
        ok: {
          success: true,
          message: 'Logo eliminado',
          object: marcaRespuesta({ tieneLogo: false, logoVersion: '' }).object
        }
      };
    }
    return { ok: { success: true } };
  };
  return entorno;
}

describe('marca por cliente: lógica pura', () => {
  it('exporta las funciones nuevas y valida ids en las URLs con idClienteAsesor', () => {
    const api = cargarApi();
    for (const nombre of [
      'abrirMarca', 'cargarMarcaCliente', 'guardarMarcaCliente', 'subirLogoCliente',
      'quitarLogoCliente', 'limpiarEstadoMarcaCliente', 'validarMarcaCliente',
      'construirPayloadMarcaCliente', 'normalizarColorHexMarcaCliente',
      'construirUrlMarcaCliente', 'construirUrlLogoMarcaCliente',
      'construirSolicitudObtenerMarcaCliente', 'construirSolicitudGuardarMarcaCliente',
      'construirSolicitudSubirLogoMarcaCliente', 'construirSolicitudEliminarLogoMarcaCliente',
      'normalizarMarcaCliente', 'interpretarMarcaCliente'
    ]) {
      assert.equal(typeof api[nombre], 'function', `${nombre} debe ser una función`);
    }

    assert.equal(api.construirUrlMarcaCliente(5), '/MarcaAsesor/Get?idClienteAsesor=5');
    assert.equal(api.construirUrlMarcaCliente(' 5 '), '/MarcaAsesor/Get?idClienteAsesor=5');

    for (const id of [0, '0', -1, '-1', 1.5, '1.5', 'abc', '', '   ', null, undefined, {}, [], true]) {
      assert.equal(api.construirUrlMarcaCliente(id), null, `Debía rechazar id ${JSON.stringify(id)}`);
      const solicitud = api.construirSolicitudObtenerMarcaCliente(id);
      assert.equal(solicitud.valido, false);
      assert.equal(solicitud.solicitud, null);
      assert.deepEqual(solicitud.errores, ['El identificador del cliente es inválido.']);
    }

    const obtener = api.construirSolicitudObtenerMarcaCliente('3');
    assert.equal(obtener.valido, true);
    assert.deepEqual(obtener.solicitud, {
      url: '/MarcaAsesor/Get?idClienteAsesor=3',
      type: 'GET',
      dataType: 'json'
    });
  });

  it('valida color, email, longitudes y caracteres de control reutilizando MarcaAsesorCore', () => {
    const api = cargarApi();

    assert.equal(api.normalizarColorHexMarcaCliente('#abc'), '#AABBCC');
    assert.equal(api.normalizarColorHexMarcaCliente(' #0d6efd '), '#0D6EFD');
    assert.equal(api.normalizarColorHexMarcaCliente(''), '');
    assert.equal(api.normalizarColorHexMarcaCliente('red'), null);
    assert.equal(api.normalizarColorHexMarcaCliente('#12345'), null);

    assert.equal(api.validarMarcaCliente({ nombreComercial: 'Campo', colorPrimario: '#abc' }).valido, true);
    assert.equal(api.validarMarcaCliente({ nombreComercial: 'Campo', colorSecundario: '#000' }).valido, true);

    const sinNombre = api.validarMarcaCliente({ nombreComercial: '   ' });
    assert.equal(sinNombre.valido, false);
    assert.ok(sinNombre.errores.includes('Ingresá el nombre comercial de la marca.'));

    const largo = api.validarMarcaCliente({ nombreComercial: 'x'.repeat(151) });
    assert.equal(largo.valido, false);
    assert.ok(largo.errores.includes('El nombre comercial no puede superar los 150 caracteres.'));

    const emailMalo = api.validarMarcaCliente({ nombreComercial: 'Campo', emailContacto: 'invalido' });
    assert.equal(emailMalo.valido, false);
    assert.ok(emailMalo.errores.includes('Ingresá un email de contacto válido.'));

    const emailLargo = api.validarMarcaCliente({ nombreComercial: 'Campo', emailContacto: 'a'.repeat(251) + '@b.com' });
    assert.equal(emailLargo.valido, false);

    const telMalo = api.validarMarcaCliente({ nombreComercial: 'Campo', telefonoContacto: 'abc' });
    assert.equal(telMalo.valido, false);
    assert.ok(telMalo.errores.some((e) => e.indexOf('teléfono de contacto válido') !== -1));

    const telLargo = api.validarMarcaCliente({ nombreComercial: 'Campo', telefonoContacto: '1'.repeat(51) });
    assert.equal(telLargo.valido, false);

    const colores = api.validarMarcaCliente({ nombreComercial: 'Campo', colorPrimario: 'red', colorSecundario: '#12345' });
    assert.equal(colores.valido, false);
    assert.ok(colores.errores.includes('El color primario debe ser un color hexadecimal válido (#RGB o #RRGGBB).'));
    assert.ok(colores.errores.includes('El color secundario debe ser un color hexadecimal válido (#RGB o #RRGGBB).'));

    assert.equal(api.validarMarcaCliente({ nombreComercial: 'Campo', textoPie: 'x'.repeat(500) }).valido, true);
    const pieLargo = api.validarMarcaCliente({ nombreComercial: 'Campo', textoPie: 'x'.repeat(501) });
    assert.equal(pieLargo.valido, false);
    assert.ok(pieLargo.errores.includes('El texto del pie no puede superar los 500 caracteres.'));

    const pieControl = api.validarMarcaCliente({ nombreComercial: 'Campo', textoPie: 'Pie\nlinea' });
    assert.equal(pieControl.valido, false);
    assert.ok(pieControl.errores.includes('El texto del pie contiene caracteres inválidos.'));
  });

  it('construirSolicitudGuardarMarcaCliente envía solo los campos de marca al cliente con CSRF', () => {
    const api = cargarApi();
    const resultado = api.construirSolicitudGuardarMarcaCliente(5, {
      nombreComercial: '  Campo SA  ',
      emailContacto: ' info@campo.com ',
      telefonoContacto: ' +54 11 5555-5555 ',
      colorPrimario: ' #abc ',
      colorSecundario: '#0d6efd',
      textoPie: ' Pie ',
      idLicencia: 9,
      idCampania: 9,
      idClienteAsesor: 999
    }, ' token ');

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.errores, []);
    assert.equal(resultado.solicitud.url, '/MarcaAsesor/Guardar?idClienteAsesor=5');
    assert.equal(resultado.solicitud.type, 'POST');
    assert.equal(resultado.solicitud.contentType, 'application/json');
    assert.equal(resultado.solicitud.dataType, 'json');
    assert.deepEqual(resultado.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });
    assert.deepEqual(JSON.parse(resultado.solicitud.data), {
      nombreComercial: 'Campo SA',
      emailContacto: 'info@campo.com',
      telefonoContacto: '+54 11 5555-5555',
      colorPrimario: '#AABBCC',
      colorSecundario: '#0D6EFD',
      textoPie: 'Pie'
    });

    const idInvalido = api.construirSolicitudGuardarMarcaCliente(0, { nombreComercial: 'Campo' }, 'token');
    assert.equal(idInvalido.valido, false);
    assert.deepEqual(idInvalido.errores, ['El identificador del cliente es inválido.']);

    const datosInvalidos = api.construirSolicitudGuardarMarcaCliente(5, { nombreComercial: 'Campo', colorPrimario: 'red' }, 'token');
    assert.equal(datosInvalidos.valido, false);
    assert.equal(datosInvalidos.solicitud, null);
  });

  it('arma las solicitudes de logo (subir multipart y eliminar) con idClienteAsesor validado', () => {
    const api = cargarApi();
    FakeFormData.instancias = [];
    const archivo = { name: 'logo.png', size: 1024, type: 'image/png' };

    const subir = api.construirSolicitudSubirLogoMarcaCliente('5', archivo, ' token ', FakeFormData);
    assert.equal(subir.valido, true);
    assert.equal(subir.solicitud.url, '/MarcaAsesor/SubirLogo?idClienteAsesor=5');
    assert.equal(subir.solicitud.type, 'POST');
    assert.equal(subir.solicitud.processData, false);
    assert.equal(subir.solicitud.contentType, false);
    assert.equal(subir.solicitud.dataType, 'json');
    assert.deepEqual(subir.solicitud.headers, { 'X-CSRF-TOKEN': 'token' });
    assert.deepEqual(subir.solicitud.data.entries, [['logo', archivo]]);

    assert.equal(api.construirSolicitudSubirLogoMarcaCliente(0, archivo, 'tok', FakeFormData).valido, false);
    assert.equal(api.construirSolicitudSubirLogoMarcaCliente(-1, archivo, 'tok', FakeFormData).valido, false);
    assert.equal(api.construirSolicitudSubirLogoMarcaCliente('abc', archivo, 'tok', FakeFormData).valido, false);

    const formatoInvalido = api.construirSolicitudSubirLogoMarcaCliente(5, { name: 'logo.gif', size: 10, type: 'image/gif' }, 'tok', FakeFormData);
    assert.equal(formatoInvalido.valido, false);
    assert.ok(formatoInvalido.errores.some((e) => e.indexOf('Formato no soportado') !== -1));

    const grande = api.construirSolicitudSubirLogoMarcaCliente(5, { name: 'logo.jpg', size: 512 * 1024 + 1, type: 'image/jpeg' }, 'tok', FakeFormData);
    assert.equal(grande.valido, false);
    assert.ok(grande.errores.some((e) => e.indexOf('512 KB') !== -1));

    const sinArchivo = api.construirSolicitudSubirLogoMarcaCliente(5, null, 'tok', FakeFormData);
    assert.equal(sinArchivo.valido, false);

    const eliminar = api.construirSolicitudEliminarLogoMarcaCliente('5', ' token ');
    assert.equal(eliminar.valido, true);
    assert.deepEqual(eliminar.solicitud, {
      url: '/MarcaAsesor/EliminarLogo?idClienteAsesor=5',
      type: 'DELETE',
      dataType: 'json',
      headers: { 'X-CSRF-TOKEN': 'token' }
    });
    assert.equal(api.construirSolicitudEliminarLogoMarcaCliente('0', 'tok').valido, false);

    assert.equal(api.construirUrlLogoMarcaCliente(5, true, '7'), '/MarcaAsesor/Logo?idClienteAsesor=5&v=7');
    assert.equal(api.construirUrlLogoMarcaCliente(5, true, ''), '/MarcaAsesor/Logo?idClienteAsesor=5');
    assert.equal(api.construirUrlLogoMarcaCliente(5, false, '7'), '');
    assert.equal(api.construirUrlLogoMarcaCliente(0, true, '7'), '');
  });

  it('normaliza e interpreta la marca del cliente con tolerancia a entradas inválidas', () => {
    const api = cargarApi();

    const normalizada = api.normalizarMarcaCliente({
      idClienteAsesor: '4',
      nombreComercial: 'Campo',
      emailContacto: 'a@b.com',
      telefonoContacto: '123',
      colorPrimario: '#ABC',
      colorSecundario: '#000000',
      textoPie: '<b>Pie</b>',
      tieneLogo: true,
      logoVersion: 3
    });
    assert.deepEqual(normalizada, {
      nombreComercial: 'Campo',
      emailContacto: 'a@b.com',
      telefonoContacto: '123',
      colorPrimario: '#ABC',
      colorSecundario: '#000000',
      textoPie: '<b>Pie</b>',
      tieneLogo: true,
      logoVersion: '3',
      idClienteAsesor: 4
    });

    const vacia = api.normalizarMarcaCliente(null);
    assert.equal(vacia.idClienteAsesor, 0);
    assert.equal(vacia.tieneLogo, false);

    assert.deepEqual(api.interpretarMarcaCliente(null), {
      ok: false,
      mensaje: 'No se pudo procesar la marca del cliente.',
      marca: null
    });
    assert.deepEqual(api.interpretarMarcaCliente({ success: false, message: 'El plan no permite marca por cliente' }), {
      ok: false,
      mensaje: 'El plan no permite marca por cliente',
      marca: null
    });
    assert.deepEqual(api.interpretarMarcaCliente({ success: true }), {
      ok: true,
      mensaje: '',
      marca: null
    });

    const interpretada = api.interpretarMarcaCliente({
      success: true,
      message: 'Marca encontrada',
      object: { idClienteAsesor: 4, nombreComercial: 'Campo', tieneLogo: true, logoVersion: '2' }
    });
    assert.equal(interpretada.ok, true);
    assert.equal(interpretada.mensaje, 'Marca encontrada');
    assert.equal(interpretada.marca.idClienteAsesor, 4);
    assert.equal(interpretada.marca.nombreComercial, 'Campo');
    assert.equal(interpretada.marca.tieneLogo, true);
  });
});

describe('clienteAsesor.js: modal de marca del cliente', () => {
  it('muestra el botón Marca solo para Administrador y escapa el nombre en data-nombre', () => {
    const admin = crearEntornoMarca();
    admin.ejecutarReady();
    const htmlAdmin = admin.state.htmls['#tblClientesAsesorBody'];
    assert.ok(htmlAdmin.includes('btn-marca-cliente'));
    assert.ok(htmlAdmin.includes('data-id="1"'));
    assert.ok(htmlAdmin.includes('data-nombre="&lt;b&gt;Cliente&lt;/b&gt; &lt;img src=x onerror=alert(1)&gt;"'));
    assert.ok(!htmlAdmin.includes('<b>Cliente</b>'));
    assert.ok(htmlAdmin.includes('btn-editar-cliente'));
    assert.ok(htmlAdmin.includes('btn-campos-cliente'));
    assert.ok(htmlAdmin.includes('btn-eliminar-cliente'));

    const operador = crearEntornoMarca({ esAdmin: false });
    operador.ejecutarReady();
    assert.ok(!operador.state.htmls['#tblClientesAsesorBody'].includes('btn-marca-cliente'));
    const total = operador.state.ajax.length;
    operador.ventana.ClienteAsesor.abrirMarca(1);
    assert.equal(operador.state.ajax.length, total);
    assert.equal(operador.state.modalShow.length, 0);
  });

  it('abrirMarca carga GET con idClienteAsesor, llena el formulario y el logo', () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();

    entorno.ventana.ClienteAsesor.abrirMarca(1);

    assert.deepEqual(entorno.state.modalShow, ['modalMarcaCliente']);
    assert.equal(entorno.state.valores['#idClienteMarca'], '1');
    assert.equal(entorno.state.textos['#nombreClienteMarca'], '<b>Cliente</b> <img src=x onerror=alert(1)>');

    const llamada = entorno.llamadas('/MarcaAsesor/Get?idClienteAsesor=1')[0];
    assert.ok(llamada);
    assert.equal(llamada.type, 'GET');
    assert.equal(llamada.dataType, 'json');

    assert.equal(entorno.state.valores['#nombreComercialCliente'], 'Campo SA');
    assert.equal(entorno.state.valores['#emailContactoCliente'], 'info@campo.com');
    assert.equal(entorno.state.valores['#telefonoContactoCliente'], '+54 11 5555-5555');
    assert.equal(entorno.state.valores['#colorPrimarioCliente'], '#0D6EFD');
    assert.equal(entorno.state.valores['#colorSecundarioCliente'], '#6C757D');
    assert.equal(entorno.state.valores['#textoPieCliente'], 'Pie del informe');
    assert.equal(entorno.state.valores['#colorPrimarioClientePicker'], '#0d6efd');
    assert.equal(entorno.state.valores['#colorSecundarioClientePicker'], '#6c757d');
    assert.equal(entorno.state.attrs['#marcaClienteLogoPreview'].src, '/MarcaAsesor/Logo?idClienteAsesor=1&v=7');
    assert.equal(entorno.state.clases['#marcaClienteLogoPreview'].has('d-none'), false);
    assert.equal(entorno.state.clases['#marcaClienteLogoVacio'].has('d-none'), true);
    assert.equal(entorno.state.clases['#btnEliminarLogoCliente'].has('d-none'), false);
  });

  it('abrirMarca rechaza ids inválidos o clientes inexistentes sin abrir el modal', () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();

    entorno.ventana.ClienteAsesor.abrirMarca(0);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El identificador del cliente es inválido.');
    entorno.ventana.ClienteAsesor.abrirMarca('abc');
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El identificador del cliente es inválido.');
    entorno.ventana.ClienteAsesor.abrirMarca(999);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se encontró el cliente seleccionado.');
    assert.equal(entorno.state.modalShow.length, 0);
    assert.equal(entorno.llamadasInicio('/MarcaAsesor/Get?idClienteAsesor=').length, 0);
  });

  it('guardarMarcaCliente valida, envía los campos al cliente con CSRF y evita doble submit', () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirMarca(1);

    // Formulario HTML inválido.
    entorno.state.formValido = false;
    const antes = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.guardarMarcaCliente();
    assert.equal(entorno.state.ajax.length, antes);
    assert.equal(entorno.state.formClasses.has('was-validated'), true);

    // Validación de lógica.
    entorno.state.formValido = true;
    entorno.state.valores['#nombreComercialCliente'] = '   ';
    entorno.ventana.ClienteAsesor.guardarMarcaCliente();
    assert.equal(entorno.state.ajax.length, antes);
    assert.match(entorno.state.errores[entorno.state.errores.length - 1], /nombre comercial/);

    // Datos válidos: payload con los campos de marca.
    entorno.state.valores['#nombreComercialCliente'] = '  Nuevo SA  ';
    entorno.state.valores['#emailContactoCliente'] = ' nuevo@campo.com ';
    entorno.state.valores['#telefonoContactoCliente'] = ' +54 11 4444-4444 ';
    entorno.state.valores['#colorPrimarioCliente'] = ' #abc ';
    entorno.state.valores['#colorSecundarioCliente'] = '#0d6efd';
    entorno.state.valores['#textoPieCliente'] = ' Pie nuevo ';
    entorno.ventana.ClienteAsesor.guardarMarcaCliente();

    const guardar = entorno.llamadas('/MarcaAsesor/Guardar?idClienteAsesor=1')[0];
    assert.ok(guardar);
    assert.equal(guardar.type, 'POST');
    assert.equal(guardar.contentType, 'application/json');
    assert.equal(guardar.dataType, 'json');
    assert.deepEqual(guardar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.deepEqual(JSON.parse(guardar.data), {
      nombreComercial: 'Nuevo SA',
      emailContacto: 'nuevo@campo.com',
      telefonoContacto: '+54 11 4444-4444',
      colorPrimario: '#AABBCC',
      colorSecundario: '#0D6EFD',
      textoPie: 'Pie nuevo'
    });
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Marca del cliente guardada');
    assert.equal(entorno.state.textos['#marcaClienteAlerta'], 'Marca del cliente guardada');

    // Doble submit con la primera solicitud pendiente.
    const asyncEntorno = crearEntornoMarca();
    asyncEntorno.ejecutarReady();
    asyncEntorno.ventana.ClienteAsesor.abrirMarca(1);
    asyncEntorno.state.valores['#nombreComercialCliente'] = 'Nuevo SA';
    asyncEntorno.state.sincrono = false;
    asyncEntorno.ventana.ClienteAsesor.guardarMarcaCliente();
    asyncEntorno.ventana.ClienteAsesor.guardarMarcaCliente();
    assert.equal(
      asyncEntorno.state.pendientes.filter((c) => c.url.indexOf('/MarcaAsesor/Guardar?idClienteAsesor=') === 0).length,
      1
    );
  });

  it('maneja errores de negocio y de red al cargar y guardar la marca', () => {
    const entorno = crearEntornoMarca();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (modo === 'negocio') return { ok: { success: false, message: 'El plan no permite marca por cliente' } };
      if (modo === 'red') return { error: { responseJSON: { message: 'Servidor caído' } } };
      if (modo === 'red-sin-json') return { error: {} };
      return { ok: marcaRespuesta() };
    };
    entorno.ejecutarReady();

    modo = 'negocio';
    entorno.ventana.ClienteAsesor.abrirMarca(1);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El plan no permite marca por cliente');
    assert.equal(entorno.state.textos['#marcaClienteAlerta'], 'El plan no permite marca por cliente');

    modo = 'red';
    entorno.ventana.ClienteAsesor.abrirMarca(1);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');

    modo = 'red-sin-json';
    entorno.ventana.ClienteAsesor.abrirMarca(1);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'No se pudo cargar la marca del cliente.');

    modo = 'ok';
    entorno.ventana.ClienteAsesor.abrirMarca(1);
    modo = 'negocio';
    entorno.ventana.ClienteAsesor.guardarMarcaCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'El plan no permite marca por cliente');

    modo = 'red';
    entorno.ventana.ClienteAsesor.guardarMarcaCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Servidor caído');
  });

  it('sube y quita el logo del cliente con multipart, CSRF y confirmación', async () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirMarca(1);

    // Sin archivo no llama al backend.
    entorno.state.archivoFiles = [];
    const antes = entorno.state.ajax.length;
    entorno.ventana.ClienteAsesor.subirLogoCliente();
    assert.equal(entorno.state.ajax.length, antes);
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Seleccioná una imagen para el logo.');

    // Archivo inválido: aviso en el modal.
    entorno.state.archivoFiles = [{ name: 'logo.gif', size: 100, type: 'image/gif' }];
    entorno.handler('#archivoLogoCliente', 'change')();
    assert.match(entorno.state.textos['#marcaClienteAlerta'], /Formato no soportado/);

    // Archivo válido: nombre visible y subida multipart.
    const archivo = { name: 'logo.png', size: 1024, type: 'image/png' };
    entorno.state.archivoFiles = [archivo];
    entorno.handler('#archivoLogoCliente', 'change')();
    assert.equal(entorno.state.textos['#nombreArchivoLogoCliente'], 'logo.png');
    FakeFormData.instancias = [];
    entorno.ventana.ClienteAsesor.subirLogoCliente();

    const subir = entorno.llamadas('/MarcaAsesor/SubirLogo?idClienteAsesor=1')[0];
    assert.ok(subir);
    assert.equal(subir.type, 'POST');
    assert.equal(subir.processData, false);
    assert.equal(subir.contentType, false);
    assert.equal(subir.dataType, 'json');
    assert.deepEqual(subir.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.deepEqual(subir.data.entries, [['logo', archivo]]);
    assert.equal(entorno.state.valores['#archivoLogoCliente'], '');
    assert.equal(entorno.state.textos['#nombreArchivoLogoCliente'], '');
    assert.equal(entorno.state.attrs['#marcaClienteLogoPreview'].src, '/MarcaAsesor/Logo?idClienteAsesor=1&v=8');
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Logo actualizado');

    // Quitar logo: cancelar no envía DELETE.
    entorno.state.confirmResultado = { isConfirmed: false };
    entorno.ventana.ClienteAsesor.quitarLogoCliente();
    await flush();
    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.llamadasInicio('/MarcaAsesor/EliminarLogo?idClienteAsesor=').length, 0);

    // Confirmar envía DELETE y oculta el logo.
    entorno.state.confirmResultado = { isConfirmed: true };
    entorno.ventana.ClienteAsesor.quitarLogoCliente();
    await flush();
    const eliminar = entorno.llamadas('/MarcaAsesor/EliminarLogo?idClienteAsesor=1')[0];
    assert.ok(eliminar);
    assert.equal(eliminar.type, 'DELETE');
    assert.equal(eliminar.dataType, 'json');
    assert.deepEqual(eliminar.headers, { 'X-CSRF-TOKEN': 'token-csrf' });
    assert.equal(entorno.state.attrs['#marcaClienteLogoPreview'].src, undefined);
    assert.equal(entorno.state.clases['#marcaClienteLogoPreview'].has('d-none'), true);
    assert.equal(entorno.state.clases['#btnEliminarLogoCliente'].has('d-none'), true);
    assert.equal(entorno.state.exitos[entorno.state.exitos.length - 1], 'Logo eliminado');
  });

  it('maneja errores al subir y quitar el logo', async () => {
    const entorno = crearEntornoMarca();
    let modo = 'ok';
    entorno.state.onAjax = (opciones) => {
      if (opciones.url.indexOf('/ClienteAsesor/Listar') === 0) {
        return { ok: { success: true, listObject: [clienteRespuesta()] } };
      }
      if (opciones.url.indexOf('/MarcaAsesor/Get?idClienteAsesor=') === 0) return { ok: marcaRespuesta() };
      if (modo === 'negocio') return { ok: { success: false, message: 'Logo rechazado' } };
      if (modo === 'red') return { error: { responseJSON: { message: 'Red caída' } } };
      return { ok: marcaRespuesta() };
    };
    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirMarca(1);
    const archivo = { name: 'logo.webp', size: 100, type: 'image/webp' };
    entorno.state.archivoFiles = [archivo];

    modo = 'negocio';
    entorno.ventana.ClienteAsesor.subirLogoCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Logo rechazado');

    modo = 'red';
    entorno.ventana.ClienteAsesor.subirLogoCliente();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red caída');

    modo = 'negocio';
    entorno.ventana.ClienteAsesor.quitarLogoCliente();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Logo rechazado');

    modo = 'red';
    entorno.ventana.ClienteAsesor.quitarLogoCliente();
    await flush();
    assert.equal(entorno.state.errores[entorno.state.errores.length - 1], 'Red caída');
  });

  it('sincroniza selectores de color y limpia el estado al cerrar el modal', () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();
    entorno.ventana.ClienteAsesor.abrirMarca(1);

    entorno.state.valores['#colorPrimarioClientePicker'] = '#aabbcc';
    entorno.handler('#colorPrimarioClientePicker', 'input')();
    assert.equal(entorno.state.valores['#colorPrimarioCliente'], '#AABBCC');

    entorno.state.valores['#colorPrimarioCliente'] = '#123';
    entorno.handler('#colorPrimarioCliente', 'input')();
    assert.equal(entorno.state.valores['#colorPrimarioClientePicker'], '#112233');

    entorno.state.valores['#colorSecundarioClientePicker'] = '#000000';
    entorno.handler('#colorSecundarioClientePicker', 'input')();
    assert.equal(entorno.state.valores['#colorSecundarioCliente'], '#000000');

    entorno.state.valores['#colorSecundarioCliente'] = '#fff';
    entorno.handler('#colorSecundarioCliente', 'change')();
    assert.equal(entorno.state.valores['#colorSecundarioClientePicker'], '#ffffff');

    entorno.handler('#btnLimpiarColorPrimarioCliente', 'click')();
    assert.equal(entorno.state.valores['#colorPrimarioCliente'], '');
    entorno.handler('#btnLimpiarColorSecundarioCliente', 'click')();
    assert.equal(entorno.state.valores['#colorSecundarioCliente'], '');

    // Cierre del modal: limpia campos, logo, alerta y estado.
    entorno.handler('#modalMarcaCliente', 'hidden.bs.modal')();
    assert.equal(entorno.state.valores['#idClienteMarca'], '');
    assert.equal(entorno.state.textos['#nombreClienteMarca'], '');
    assert.equal(entorno.state.valores['#nombreComercialCliente'], '');
    assert.equal(entorno.state.valores['#emailContactoCliente'], '');
    assert.equal(entorno.state.valores['#telefonoContactoCliente'], '');
    assert.equal(entorno.state.valores['#colorPrimarioCliente'], '');
    assert.equal(entorno.state.valores['#colorSecundarioCliente'], '');
    assert.equal(entorno.state.valores['#textoPieCliente'], '');
    assert.equal(entorno.state.valores['#archivoLogoCliente'], '');
    assert.equal(entorno.state.attrs['#marcaClienteLogoPreview'].src, undefined);
    assert.equal(entorno.state.clases['#marcaClienteLogoPreview'].has('d-none'), true);
    assert.equal(entorno.state.clases['#btnEliminarLogoCliente'].has('d-none'), true);

    // Respuesta vieja de carga después de cerrar: no vuelve a llenar el formulario.
    const asyncEntorno = crearEntornoMarca();
    asyncEntorno.ejecutarReady();
    asyncEntorno.state.sincrono = false;
    asyncEntorno.ventana.ClienteAsesor.abrirMarca(1);
    const pendienteGet = asyncEntorno.state.pendientes.find(
      (c) => c.url.indexOf('/MarcaAsesor/Get?idClienteAsesor=') === 0
    );
    assert.ok(pendienteGet);
    asyncEntorno.handler('#modalMarcaCliente', 'hidden.bs.modal')();
    pendienteGet.success(marcaRespuesta());
    assert.equal(asyncEntorno.state.valores['#nombreComercialCliente'], '');
  });

  it('los handlers delegados y el submit del formulario disparan el flujo de marca', () => {
    const entorno = crearEntornoMarca();
    entorno.ejecutarReady();

    entorno.state.attrs['#node'] = { 'data-id': '1' };
    entorno.handler('#tblClientesAsesorBody', 'click', '.btn-marca-cliente')();
    assert.ok(entorno.state.modalShow.includes('modalMarcaCliente'));
    assert.ok(entorno.llamadas('/MarcaAsesor/Get?idClienteAsesor=1').length === 1);

    entorno.state.valores['#nombreComercialCliente'] = 'Otro SA';
    entorno.handler('#formMarcaCliente', 'submit')({ preventDefault() {} });
    assert.ok(entorno.llamadas('/MarcaAsesor/Guardar?idClienteAsesor=1').length === 1);
  });
});

describe('guardas estáticas de vista y script de marca por cliente', () => {
  test('la vista agrega modal, campos, logo, antiforgery y carga core antes del script', () => {
    assert.match(fuenteVista, /id="modalMarcaCliente"/);
    assert.match(fuenteVista, /id="formMarcaCliente"/);
    assert.match(fuenteVista, /id="idClienteMarca"/);
    assert.match(fuenteVista, /id="nombreComercialCliente"[^>]*maxlength="150"/);
    assert.match(fuenteVista, /id="emailContactoCliente"[^>]*maxlength="256"/);
    assert.match(fuenteVista, /id="telefonoContactoCliente"[^>]*maxlength="50"/);
    assert.match(fuenteVista, /id="colorPrimarioCliente"/);
    assert.match(fuenteVista, /id="colorSecundarioCliente"/);
    assert.match(fuenteVista, /id="textoPieCliente"[^>]*maxlength="500"/);
    assert.match(fuenteVista, /id="archivoLogoCliente"[^>]*accept="image\/png,image\/jpeg,image\/webp"/);
    assert.match(fuenteVista, /id="btnSubirLogoCliente"/);
    assert.match(fuenteVista, /id="btnEliminarLogoCliente"/);
    assert.match(fuenteVista, /id="btnGuardarMarcaCliente"/);
    assert.match(fuenteVista, /PermiteMarcaAsesor/);
    assert.match(fuenteVista, /RindeCampo/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(
      fuenteVista,
      /<script\s+src="~\/js\/views\/marcaAsesor-core\.js"[^>]*><\/script>\s*<script\s+src="~\/js\/views\/clienteAsesor\.js"[^>]*><\/script>/
    );
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<style\b/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /javascript:/i);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('el JS usa endpoints con idClienteAsesor, escapeHtml y CSRF sin fetch ni innerHTML', () => {
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /RequestVerificationToken['"]\s*:/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|idLicencia|IdCampania|idCampania|IdUsuario|idUsuario/);
    assert.match(fuenteJs, /function escapeHtml\(valor\)/);
    assert.match(fuenteJs, /data-nombre="'\s*\+\s*escapeHtml\(cliente\.nombre\)/);
    assert.match(fuenteJs, /urlMarcaCliente\('Get'/);
    assert.match(fuenteJs, /urlMarcaCliente\('Guardar'/);
    assert.match(fuenteJs, /urlMarcaCliente\('Logo'/);
    assert.match(fuenteJs, /urlMarcaCliente\('SubirLogo'/);
    assert.match(fuenteJs, /urlMarcaCliente\('EliminarLogo'/);
    assert.match(fuenteJs, /'\/MarcaAsesor\/' \+ recurso \+ '\?idClienteAsesor='/);
    assert.match(fuenteJs, /processData:\s*armado\.solicitud\.processData/);
    assert.match(fuenteJs, /contentType:\s*armado\.solicitud\.contentType/);
    assert.match(fuenteJs, /'X-CSRF-TOKEN'/);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /window\.mostrarConfirmacion\(/);
    assert.match(fuenteJs, /window\.mostrarError\(/);
    assert.match(fuenteJs, /window\.mostrarExito\(/);
    assert.match(fuenteJs, /window\.mostrarLoading\(/);
  });
});
