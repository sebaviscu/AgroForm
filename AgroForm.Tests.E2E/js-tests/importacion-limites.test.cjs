'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacion-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacion.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Importacion', 'Index.cshtml');

const core = require(RUTA_CORE);
const fuenteCore = fs.readFileSync(RUTA_CORE, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function usoProyectadoVacio() {
  return {
    camposActuales: 0,
    camposNuevos: 0,
    camposProyectados: 0,
    maxCampos: null,
    lotesActuales: 0,
    lotesNuevos: 0,
    lotesProyectados: 0,
    maxLotes: null,
    hectareasActuales: 0,
    hectareasNuevas: 0,
    hectareasProyectadas: 0,
    maxHectareas: null,
    esPlanGratuito: false,
    planNombre: ''
  };
}

describe('interpretarPreview: límites de plan', () => {
  it('normaliza excedeLimites, advertencia, plan y uso proyectado completo', () => {
    const resultado = core.interpretarPreview({
      success: true,
      message: 'OK',
      object: {
        formato: 'KML',
        totalFilas: 5,
        filasValidas: 3,
        filasOmitidas: 2,
        filasConError: 0,
        filas: [],
        excedeLimites: true,
        advertenciaPlan: '  Excede el límite de lotes del plan.  ',
        planCodigo: '  GRATUITO  ',
        usoProyectado: {
          camposActuales: 0,
          camposNuevos: 1,
          camposProyectados: 1,
          maxCampos: 1,
          lotesActuales: 10,
          lotesNuevos: 2,
          lotesProyectados: 12,
          maxLotes: 10,
          hectareasActuales: 150.5,
          hectareasNuevas: 60.25,
          hectareasProyectadas: 210.75,
          maxHectareas: 200,
          esPlanGratuito: true,
          planNombre: '  Gratuito  '
        }
      }
    });

    assert.equal(resultado.ok, true);
    assert.equal(resultado.excedeLimites, true);
    assert.equal(resultado.advertenciaPlan, 'Excede el límite de lotes del plan.');
    assert.equal(resultado.planCodigo, 'GRATUITO');
    assert.deepEqual(resultado.usoProyectado, {
      camposActuales: 0,
      camposNuevos: 1,
      camposProyectados: 1,
      maxCampos: 1,
      lotesActuales: 10,
      lotesNuevos: 2,
      lotesProyectados: 12,
      maxLotes: 10,
      hectareasActuales: 150.5,
      hectareasNuevas: 60.25,
      hectareasProyectadas: 210.75,
      maxHectareas: 200,
      esPlanGratuito: true,
      planNombre: 'Gratuito'
    });
  });

  it('usa defaults seguros con campos faltantes o inválidos', () => {
    const faltantes = core.interpretarPreview({ success: true, object: { filas: [] } });
    assert.equal(faltantes.excedeLimites, false);
    assert.equal(faltantes.advertenciaPlan, '');
    assert.equal(faltantes.planCodigo, '');
    assert.deepEqual(faltantes.usoProyectado, usoProyectadoVacio());

    const invalidos = core.interpretarPreview({
      success: true,
      object: {
        excedeLimites: 'true',
        advertenciaPlan: 123,
        planCodigo: { x: 1 },
        usoProyectado: {
          camposActuales: -5,
          camposNuevos: 'abc',
          camposProyectados: Infinity,
          maxCampos: -1,
          lotesActuales: true,
          lotesNuevos: '',
          lotesProyectados: null,
          maxLotes: ' 12 ',
          hectareasActuales: {},
          hectareasNuevas: NaN,
          hectareasProyectadas: '210.5',
          maxHectareas: 'x',
          esPlanGratuito: 'true',
          planNombre: 42
        }
      }
    });

    assert.equal(invalidos.excedeLimites, false);
    assert.equal(invalidos.advertenciaPlan, '');
    assert.equal(invalidos.planCodigo, '');
    assert.deepEqual(invalidos.usoProyectado, {
      camposActuales: 0,
      camposNuevos: 0,
      camposProyectados: 0,
      maxCampos: null,
      lotesActuales: 0,
      lotesNuevos: 0,
      lotesProyectados: 0,
      maxLotes: 12,
      hectareasActuales: 0,
      hectareasNuevas: 0,
      hectareasProyectadas: 210.5,
      maxHectareas: null,
      esPlanGratuito: false,
      planNombre: ''
    });
  });

  it('normalizarUsoProyectado tolera null y no-objetos', () => {
    for (const entrada of [null, undefined, 'x', 5, true]) {
      assert.deepEqual(core.normalizarUsoProyectado(entrada), usoProyectadoVacio());
    }
  });
});

describe('resumirUsoProyectado y mensajeAdvertenciaPlan', () => {
  it('resume campos, lotes y superficie en es-AR con máximos', () => {
    assert.equal(
      core.resumirUsoProyectado({
        camposActuales: 2,
        camposNuevos: 1,
        camposProyectados: 3,
        maxCampos: 10,
        lotesActuales: 10,
        lotesNuevos: 2,
        lotesProyectados: 12,
        maxLotes: 10,
        hectareasActuales: 150.5,
        hectareasNuevas: 60.25,
        hectareasProyectadas: 210.75,
        maxHectareas: 200
      }),
      'Campos: 3 de 10 (actuales 2, nuevos 1) · Lotes: 12 de 10 (actuales 10, nuevos 2) · Superficie: 210,75 ha de 200 ha (actuales 150,5 ha, nuevas 60,25 ha)'
    );
  });

  it('omite máximos ausentes y segmentos sin datos', () => {
    assert.equal(
      core.resumirUsoProyectado({ lotesActuales: 1, lotesNuevos: 2, lotesProyectados: 3 }),
      'Lotes: 3 (actuales 1, nuevos 2)'
    );
    assert.equal(
      core.resumirUsoProyectado({ maxHectareas: 50 }),
      'Superficie: 0 ha de 50 ha (actuales 0 ha, nuevas 0 ha)'
    );
    for (const entrada of [null, undefined, 'x', 1000, {}, usoProyectadoVacio()]) {
      assert.equal(core.resumirUsoProyectado(entrada), '');
    }
  });

  it('mensajeAdvertenciaPlan usa el mensaje del backend o fallback', () => {
    assert.equal(core.mensajeAdvertenciaPlan(null), '');
    assert.equal(core.mensajeAdvertenciaPlan({}), '');
    assert.equal(core.mensajeAdvertenciaPlan({ excedeLimites: 'true' }), '');
    assert.equal(core.mensajeAdvertenciaPlan({ excedeLimites: false, advertenciaPlan: 'Aviso' }), 'Aviso');
    assert.equal(core.mensajeAdvertenciaPlan({ excedeLimites: true, advertenciaPlan: '  Aviso  ' }), 'Aviso');
    assert.equal(
      core.mensajeAdvertenciaPlan({ excedeLimites: true, advertenciaPlan: '' }),
      core.MENSAJE_EXCEDE_LIMITES
    );
    assert.match(core.MENSAJE_EXCEDE_LIMITES, /excede los límites/);
  });
});

function FakeFormData() {
  this.entries = [];
}
FakeFormData.prototype.append = function (clave, valor) {
  this.entries.push([clave, valor]);
};

function respuestaPreview(overrides = {}) {
  return {
    success: true,
    message: 'Vista previa OK',
    object: {
      formato: 'KML',
      totalFilas: 3,
      filasValidas: 2,
      filasOmitidas: 1,
      filasConError: 0,
      filas: [{
        numeroFila: 2,
        campoNombre: 'Campo A',
        loteNombre: 'Lote 1',
        superficieHectareas: 10.5,
        latitud: -34,
        longitud: -58,
        ubicacion: 'Ruta',
        tienePoligono: true,
        estado: 'Valida',
        mensaje: 'Se creará el campo y el lote.'
      }],
      ...overrides
    }
  };
}

function usoCompleto() {
  return {
    camposActuales: 2,
    camposNuevos: 1,
    camposProyectados: 3,
    maxCampos: 10,
    lotesActuales: 10,
    lotesNuevos: 2,
    lotesProyectados: 12,
    maxLotes: 10,
    hectareasActuales: 150.5,
    hectareasNuevas: 60.25,
    hectareasProyectadas: 210.75,
    maxHectareas: 200,
    esPlanGratuito: true,
    planNombre: 'Gratuito'
  };
}

function crearEntornoVista(opciones = {}) {
  const state = {
    ready: [],
    handlers: [],
    ajax: [],
    errors: [],
    infos: [],
    success: [],
    confirmaciones: [],
    texts: {},
    props: {},
    classes: {},
    valores: { '#campoPorDefecto': 'Campo A' },
    input: { files: [{ name: 'lotes.kml', size: 100, type: 'application/vnd.google-earth.kml+xml' }] },
    respuestasPreview: opciones.respuestasPreview || [respuestaPreview()],
    previewIndex: 0,
    respuestaConfirmar: opciones.respuestaConfirmar || {
      success: true,
      message: 'Importación finalizada',
      object: {
        formato: 'KML',
        totalFilas: 3,
        camposCreados: 1,
        lotesCreados: 2,
        omitidos: 1,
        errores: 0,
        filas: []
      }
    },
    confirmarResultado: opciones.confirmarResultado === true
  };

  function clasesDe(selector) {
    if (!state.classes[selector]) state.classes[selector] = new Set();
    return state.classes[selector];
  }

  function propsDe(selector) {
    if (!state.props[selector]) state.props[selector] = {};
    return state.props[selector];
  }

  function crearWrapper(selector) {
    const wrapper = {
      on(eventos, handler) {
        state.handlers.push({ selector, eventos, handler });
        return wrapper;
      },
      prop(nombre, valor) {
        if (arguments.length === 1) return propsDe(selector)[nombre];
        propsDe(selector)[nombre] = valor;
        return wrapper;
      },
      attr(nombre) {
        if (nombre === 'data-max-bytes') return '2097152';
        return null;
      },
      text(valor) {
        if (arguments.length === 0) return state.texts[selector] || '';
        state.texts[selector] = String(valor);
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
      empty() {
        return wrapper;
      },
      append() {
        return wrapper;
      },
      val(valor) {
        if (arguments.length === 0) return state.valores[selector] || '';
        state.valores[selector] = valor;
        return wrapper;
      }
    };
    return wrapper;
  }

  function fakeJQuery(selector) {
    if (selector === document) {
      return {
        ready(fn) {
          state.ready.push(fn);
          return this;
        }
      };
    }
    if (selector && selector._isWrapper) return selector;
    return crearWrapper(typeof selector === 'string' ? selector : '#node');
  }

  fakeJQuery.ajax = function (opciones) {
    state.ajax.push(opciones);
    if (opciones.url === '/Importacion/Previsualizar') {
      const lista = state.respuestasPreview;
      const indice = Math.min(state.previewIndex, lista.length - 1);
      state.previewIndex += 1;
      const respuesta = lista[indice];
      if (typeof opciones.success === 'function') opciones.success(respuesta);
      return;
    }
    if (opciones.url === '/Importacion/Confirmar') {
      if (typeof opciones.success === 'function') opciones.success(state.respuestaConfirmar);
    }
  };

  const document = {
    getElementById(id) {
      return id === 'archivoImportacion' ? state.input : null;
    }
  };

  const ventana = {
    ImportacionCore: core,
    FormData: FakeFormData,
    mostrarError(mensaje) {
      state.errors.push(mensaje);
    },
    mostrarExito(mensaje) {
      state.success.push(mensaje);
    },
    mostrarInfo(mensaje) {
      state.infos.push(mensaje);
    },
    mostrarLoading() {},
    cerrarAlertas() {},
    mostrarConfirmacion(mensaje, titulo) {
      state.confirmaciones.push({ mensaje, titulo });
      return Promise.resolve({ isConfirmed: state.confirmarResultado });
    }
  };

  const contexto = vm.createContext({
    window: ventana,
    document,
    jQuery: fakeJQuery,
    $: fakeJQuery,
    console
  });
  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return {
    state,
    ventana,
    ejecutarReady() {
      state.ready.forEach((fn) => fn());
    },
    handlerDe(selector, evento) {
      const registro = state.handlers.find(
        (h) => h.selector === selector && h.eventos.includes(evento)
      );
      return registro ? registro.handler : null;
    }
  };
}

describe('importacion.js: banner de límites de plan', () => {
  it('muestra advertencia y uso proyectado con .text() sin bloquear Confirmar', () => {
    const entorno = crearEntornoVista({
      respuestasPreview: [respuestaPreview({
        excedeLimites: true,
        advertenciaPlan: '<img src=x onerror=alert(1)> Excede el plan',
        planCodigo: 'GRATUITO',
        usoProyectado: usoCompleto()
      })]
    });
    entorno.ejecutarReady();

    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.classes['#seccionPreview'].has('d-none'), false);
    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), false);
    assert.equal(
      entorno.state.texts['#previewAdvertenciaPlan'],
      '<img src=x onerror=alert(1)> Excede el plan'
    );
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), false);
    assert.equal(
      entorno.state.texts['#previewUsoProyectado'],
      'Campos: 3 de 10 (actuales 2, nuevos 1) · Lotes: 12 de 10 (actuales 10, nuevos 2) · Superficie: 210,75 ha de 200 ha (actuales 150,5 ha, nuevas 60,25 ha)'
    );
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, false);
    assert.equal(entorno.state.errors.length, 0);
  });

  it('oculta los contenedores cuando no hay advertencia ni uso proyectado', () => {
    const entorno = crearEntornoVista();
    entorno.ejecutarReady();

    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewAdvertenciaPlan'], '');
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewUsoProyectado'], '');
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, false);
  });

  it('muestra advertencia del backend aunque excedeLimites sea false y usa fallback si falta mensaje', () => {
    const conAviso = crearEntornoVista({
      respuestasPreview: [respuestaPreview({ excedeLimites: false, advertenciaPlan: 'Aviso preventivo' })]
    });
    conAviso.ejecutarReady();
    conAviso.ventana.Importacion.previsualizarArchivo();
    assert.equal(conAviso.state.classes['#previewAdvertenciaPlan'].has('d-none'), false);
    assert.equal(conAviso.state.texts['#previewAdvertenciaPlan'], 'Aviso preventivo');

    const sinMensaje = crearEntornoVista({
      respuestasPreview: [respuestaPreview({ excedeLimites: true })]
    });
    sinMensaje.ejecutarReady();
    sinMensaje.ventana.Importacion.previsualizarArchivo();
    assert.equal(sinMensaje.state.classes['#previewAdvertenciaPlan'].has('d-none'), false);
    assert.equal(
      sinMensaje.state.texts['#previewAdvertenciaPlan'],
      core.MENSAJE_EXCEDE_LIMITES
    );
    assert.equal(sinMensaje.state.props['#btnConfirmar'].disabled, false);
  });

  it('limpia banner y uso al cambiar campo destino y al re-previsualizar', () => {
    const entorno = crearEntornoVista({
      respuestasPreview: [
        respuestaPreview({
          excedeLimites: true,
          advertenciaPlan: 'Excede el plan',
          usoProyectado: usoCompleto()
        }),
        respuestaPreview({ excedeLimites: false })
      ]
    });
    entorno.ejecutarReady();
    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), false);
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), false);

    const handlerCampo = entorno.handlerDe('#campoPorDefecto', 'input');
    assert.equal(typeof handlerCampo, 'function');
    handlerCampo();

    assert.equal(entorno.state.classes['#seccionPreview'].has('d-none'), true);
    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewAdvertenciaPlan'], '');
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewUsoProyectado'], '');
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, true);

    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewAdvertenciaPlan'], '');
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewUsoProyectado'], '');
    assert.equal(entorno.state.props['#btnConfirmar'].disabled, false);
  });

  it('limpia el banner si la nueva vista previa falla', () => {
    const entorno = crearEntornoVista({
      respuestasPreview: [
        respuestaPreview({
          excedeLimites: true,
          advertenciaPlan: 'Excede el plan',
          usoProyectado: usoCompleto()
        }),
        { success: false, message: 'Formato inválido' }
      ]
    });
    entorno.ejecutarReady();
    entorno.ventana.Importacion.previsualizarArchivo();
    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), false);

    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.classes['#seccionPreview'].has('d-none'), true);
    assert.equal(entorno.state.classes['#previewAdvertenciaPlan'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewAdvertenciaPlan'], '');
    assert.equal(entorno.state.classes['#previewUsoProyectado'].has('d-none'), true);
    assert.equal(entorno.state.texts['#previewUsoProyectado'], '');
  });

  it('confirma aunque exceda los límites e incluye la nota en la confirmación', async () => {
    const entorno = crearEntornoVista({
      respuestasPreview: [respuestaPreview({
        excedeLimites: true,
        advertenciaPlan: 'Excede el plan',
        usoProyectado: usoCompleto()
      })],
      confirmarResultado: true
    });
    entorno.ejecutarReady();
    entorno.ventana.Importacion.previsualizarArchivo();

    assert.equal(entorno.state.props['#btnConfirmar'].disabled, false);
    entorno.ventana.Importacion.confirmarImportacion();

    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.equal(entorno.state.confirmaciones[0].titulo, 'Confirmar importación');
    assert.match(entorno.state.confirmaciones[0].mensaje, /excede los límites de tu plan/i);
    assert.match(entorno.state.confirmaciones[0].mensaje, /2 filas válidas de 3 totales/);

    await new Promise((resolve) => setImmediate(resolve));

    assert.equal(entorno.state.ajax.length, 2);
    assert.equal(entorno.state.ajax[1].url, '/Importacion/Confirmar');
    assert.equal(entorno.state.classes['#seccionResultado'].has('d-none'), false);
    assert.equal(entorno.state.errors.length, 0);
  });

  it('sin exceder límites la confirmación no agrega la nota', async () => {
    const entorno = crearEntornoVista({
      respuestasPreview: [respuestaPreview({ excedeLimites: false })],
      confirmarResultado: false
    });
    entorno.ejecutarReady();
    entorno.ventana.Importacion.previsualizarArchivo();
    entorno.ventana.Importacion.confirmarImportacion();

    assert.equal(entorno.state.confirmaciones.length, 1);
    assert.doesNotMatch(entorno.state.confirmaciones[0].mensaje, /excede los límites/i);
    assert.match(entorno.state.confirmaciones[0].mensaje, /2 filas válidas de 3 totales/);

    await new Promise((resolve) => setImmediate(resolve));
    assert.equal(entorno.state.ajax.length, 1);
  });
});

describe('guardas estáticas de límites de plan', () => {
  it('la vista ubica banner y uso dentro de seccionPreview y documenta el parser actualizado', () => {
    assert.match(fuenteVista, /id="previewAdvertenciaPlan"/);
    assert.match(fuenteVista, /class="alert alert-warning d-none[^"]*"/);
    assert.match(fuenteVista, /id="previewUsoProyectado"/);
    assert.match(fuenteVista, /role="alert"/);
    assert.match(fuenteVista, /role="status"/);

    const indiceSeccion = fuenteVista.indexOf('id="seccionPreview"');
    const indiceAdvertencia = fuenteVista.indexOf('id="previewAdvertenciaPlan"');
    const indiceUso = fuenteVista.indexOf('id="previewUsoProyectado"');
    const indiceTabla = fuenteVista.indexOf('id="tblPreview"');
    assert.ok(indiceSeccion >= 0 && indiceAdvertencia > indiceSeccion);
    assert.ok(indiceUso > indiceAdvertencia);
    assert.ok(indiceTabla > indiceUso);

    assert.match(fuenteVista, /multipolígonos/i);
    assert.match(fuenteVista, /huecos/i);
    assert.match(fuenteVista, /anillos exteriores/i);
    assert.match(fuenteVista, /primera hoja visible/i);
    assert.match(fuenteVista, /fechas con formato de Excel/i);
    assert.match(fuenteVista, /valores cacheados/i);
    assert.match(fuenteVista, /fórmula sin valor cacheado/i);
    assert.doesNotMatch(fuenteVista, /polígono simple/i);
  });

  it('mantiene CSP y XSS-safe en vista, JS y core', () => {
    for (const [nombre, fuente] of [
      ['vista', fuenteVista],
      ['importacion.js', fuenteJs],
      ['importacion-core.js', fuenteCore]
    ]) {
      assert.doesNotMatch(fuente, /\bfetch\s*\(/, `${nombre} no debe usar fetch`);
      assert.doesNotMatch(fuente, /\binnerHTML\b/, `${nombre} no debe usar innerHTML`);
      assert.doesNotMatch(fuente, /\.html\s*\(/, `${nombre} no debe usar .html()`);
      assert.doesNotMatch(fuente, /\.outerHTML\b/, `${nombre} no debe usar outerHTML`);
      assert.doesNotMatch(fuente, /document\.write\s*\(/, `${nombre} no debe usar document.write`);
      assert.doesNotMatch(fuente, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i, `${nombre} sin CDN`);
    }

    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /'RequestVerificationToken':/);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteCore, /\bdocument\.|window\.document|jQuery\s*\(|\$\(/);
  });

  it('importacion.js usa los helpers de límites y renderiza con .text()', () => {
    assert.match(fuenteJs, /limpiarAdvertenciaPlan/);
    assert.match(fuenteJs, /previewAdvertenciaPlan/);
    assert.match(fuenteJs, /previewUsoProyectado/);
    assert.match(fuenteJs, /api\.mensajeAdvertenciaPlan\(/);
    assert.match(fuenteJs, /api\.resumirUsoProyectado\(/);
    assert.match(fuenteJs, /api\.MENSAJE_EXCEDE_LIMITES/);
    assert.match(fuenteJs, /\.text\(/);
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
  });
});
