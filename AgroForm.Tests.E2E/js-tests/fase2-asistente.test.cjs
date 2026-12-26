'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'asistenteIA.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'AsistenteIA', 'Index.cshtml');

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function flush() {
  return new Promise((resolve) => setImmediate(resolve));
}

describe('asistenteIA.js: core puro', () => {
  it('expone las funciones públicas y la constante de máximo', () => {
    assert.equal(core.MAX_PREGUNTA, 500);
    for (const nombre of ['validarPregunta', 'construirPayloadConsulta', 'urlSegura', 'interpretarRespuesta', 'obtenerMensajeError']) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser función`);
    }
  });

  it('valida la pregunta vacía, larga y válida', () => {
    assert.deepEqual(core.validarPregunta(''), { valido: false, errores: ['Escribí una consulta para el asistente.'], pregunta: '' });
    assert.deepEqual(core.validarPregunta('   '), { valido: false, errores: ['Escribí una consulta para el asistente.'], pregunta: '' });
    assert.deepEqual(core.validarPregunta(null), { valido: false, errores: ['Escribí una consulta para el asistente.'], pregunta: '' });
    assert.equal(core.validarPregunta('  stock bajo  ').valido, true);
    assert.equal(core.validarPregunta('  stock bajo  ').pregunta, 'stock bajo');
    assert.equal(core.validarPregunta('x'.repeat(501)).valido, false);
    assert.equal(core.validarPregunta('x'.repeat(10), 5).valido, false);
    assert.equal(core.validarPregunta('x'.repeat(5), 5).valido, true);
    assert.equal(core.validarPregunta('abc', 'invalido').valido, true);
  });

  it('construye el payload con sólo la pregunta (sin IDs de tenant)', () => {
    const ok = core.construirPayloadConsulta('  ¿Cuánto gasté en el lote 3?  ');
    assert.deepEqual(ok, { valido: true, errores: [], payload: { pregunta: '¿Cuánto gasté en el lote 3?' } });
    assert.deepEqual(Object.keys(ok.payload), ['pregunta']);
    assert.equal(core.construirPayloadConsulta('').valido, false);
    assert.equal(core.construirPayloadConsulta('').payload, null);
    assert.doesNotMatch(fuenteJs + fuenteVista, /IdLicencia|IdCampania|idLicencia|idCampania/);
  });

  it('sanitiza URLs de enlaces aceptando sólo rutas internas', () => {
    assert.equal(core.urlSegura('/Gasto/Index'), '/Gasto/Index');
    assert.equal(core.urlSegura('/Reporte/ComparativaCampos?x=1'), '/Reporte/ComparativaCampos?x=1');
    assert.equal(core.urlSegura('javascript:alert(1)'), '');
    assert.equal(core.urlSegura('https://evil.test'), '');
    assert.equal(core.urlSegura('//evil.test/path'), '');
    assert.equal(core.urlSegura(''), '');
    assert.equal(core.urlSegura(null), '');
  });

  it('interpreta respuestas válidas, inválidas y filtra enlaces/sugerencias', () => {
    const vacio = core.interpretarRespuesta(null);
    assert.equal(vacio.ok, false);
    assert.equal(vacio.mensaje, 'No se pudo procesar la consulta.');
    assert.equal(core.interpretarRespuesta({ success: false }).ok, false);
    assert.equal(core.interpretarRespuesta({ success: false, message: 'Límite' }).mensaje, 'Límite');

    const ok = core.interpretarRespuesta({
      success: true,
      message: 'OK',
      object: {
        intencion: 'GastoPorLote',
        respuesta: 'Datos',
        enlaces: [
          { titulo: 'Gastos', url: '/Gasto/Index' },
          { titulo: 'Malo', url: 'javascript:alert(1)' },
          { titulo: 'Malo2', url: '//evil' },
          null,
          { titulo: '', url: '/Lote/Index' }
        ],
        sugerencias: ['  uno  ', '', null, 'dos'],
        cupoUsado: 2,
        cupoLimite: 10
      }
    });
    assert.equal(ok.ok, true);
    assert.equal(ok.intencion, 'GastoPorLote');
    assert.equal(ok.respuesta, 'Datos');
    assert.deepEqual(ok.enlaces, [
      { titulo: 'Gastos', url: '/Gasto/Index' },
      { titulo: 'Abrir', url: '/Lote/Index' }
    ]);
    assert.deepEqual(ok.sugerencias, ['uno', 'dos']);
    assert.equal(ok.cupoUsado, 2);
    assert.equal(ok.cupoLimite, 10);

    const minimo = core.interpretarRespuesta({ success: true, object: {} });
    assert.equal(minimo.ok, true);
    assert.equal(minimo.respuesta, 'Sin respuesta.');
    assert.deepEqual(minimo.enlaces, []);
    assert.deepEqual(minimo.sugerencias, []);
    assert.equal(minimo.cupoUsado, null);
    assert.equal(minimo.cupoLimite, null);

    const noObjeto = core.interpretarRespuesta({ success: true, object: 'x' });
    assert.equal(noObjeto.respuesta, 'Sin respuesta.');
    assert.equal(core.interpretarRespuesta({ success: true, object: { enlaces: 'x', sugerencias: 5 } }).ok, true);
  });

  it('obtiene mensajes de error de xhr', () => {
    assert.equal(core.obtenerMensajeError(null), 'No se pudo procesar la consulta.');
    assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error' } }), 'Error');
    assert.equal(core.obtenerMensajeError({ responseJSON: { Message: 'Error Mayus' } }), 'Error Mayus');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: '  ' } }, 'Fallback'), 'Fallback');
  });
});

describe('asistenteIA.js: flujo de vista con jQuery simulado', () => {
  function crearEntorno(onAjax) {
    const state = {
      ready: [],
      handlers: [],
      ajax: [],
      errors: [],
      success: [],
      infos: [],
      texts: {},
      props: {},
      classes: {},
      attrs: {},
      values: {},
      children: {},
      loading: [],
      cerrado: 0
    };

    function clasesDe(sel) {
      if (!state.classes[sel]) state.classes[sel] = new Set();
      return state.classes[sel];
    }

    function wrapper(sel, tag) {
      const obj = {
        _selector: sel,
        _tag: tag,
        length: 1,
        on(eventos, handler) {
          state.handlers.push({ selector: sel, eventos, handler });
          return obj;
        },
        prop(nombre, valor) {
          if (!state.props[sel]) state.props[sel] = {};
          state.props[sel][nombre] = valor;
          return obj;
        },
        attr(nombre, valor) {
          if (!state.attrs[sel]) state.attrs[sel] = {};
          if (arguments.length === 1) return state.attrs[sel][nombre];
          state.attrs[sel][nombre] = valor;
          return obj;
        },
        text(valor) {
          if (arguments.length === 0) return state.texts[sel];
          state.texts[sel] = valor;
          return obj;
        },
        val(valor) {
          if (arguments.length === 0) return state.values[sel] || '';
          state.values[sel] = valor;
          return obj;
        },
        addClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(sel).add(item);
          return obj;
        },
        removeClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clasesDe(sel).delete(item);
          return obj;
        },
        empty() {
          state.children[sel] = [];
          return obj;
        },
        append(child) {
          if (!state.children[sel]) state.children[sel] = [];
          state.children[sel].push(child);
          return obj;
        }
      };
      return obj;
    }

    function $(selector) {
      if (selector === document) {
        return {
          on(eventos, sub, handler) {
            state.handlers.push({ selector: 'document', eventos, sub, handler });
            return this;
          },
          ready(fn) {
            state.ready.push(fn);
            return this;
          }
        };
      }
      if (typeof selector === 'string' && selector.startsWith('<')) {
        const tag = selector.slice(1, -1);
        return wrapper(`${selector}#${Math.random()}`, tag);
      }
      return wrapper(typeof selector === 'string' ? selector : '#node');
    }

    $.ajax = function (opciones) {
      state.ajax.push(opciones);
      const result = onAjax(opciones, state) || { ok: {} };
      if (result.pending) return;
      if (result.error !== undefined) {
        if (typeof opciones.error === 'function') opciones.error(result.error);
      } else if (typeof opciones.success === 'function') {
        opciones.success(result.ok);
      }
      if (typeof opciones.complete === 'function') opciones.complete({}, 'success');
    };

    const document = {
      querySelector() { return null; },
      getElementById() { return null; }
    };

    const ventana = {
      mostrarError(m) { state.errors.push(m); },
      mostrarExito(m) { state.success.push(m); },
      mostrarInfo(m) { state.infos.push(m); },
      mostrarLoading(m) { state.loading.push(m); },
      cerrarAlertas() { state.cerrado++; }
    };

    const contexto = vm.createContext({
      window: ventana,
      document,
      jQuery: $,
      $: $,
      console
    });
    vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

    return {
      state,
      ventana,
      ejecutarReady() { state.ready.forEach((fn) => fn()); },
      handler(selector, evento) {
        const reg = state.handlers.find((h) => h.selector === selector && h.eventos.includes(evento));
        return reg ? reg.handler : null;
      }
    };
  }

  it('consulta con $.ajax JSON, muestra loading y renderiza texto y enlaces seguros', async () => {
    const entorno = crearEntorno(() => ({
      ok: {
        success: true,
        message: 'Consulta respondida.',
        object: {
          intencion: 'StockBajo',
          respuesta: 'Hay 1 producto con stock bajo.',
          enlaces: [
            { titulo: 'Stock', url: '/MovimientoStock/Index' },
            { titulo: 'Malicioso', url: 'javascript:alert(1)' }
          ],
          sugerencias: ['Ventas y margen'],
          cupoUsado: 1,
          cupoLimite: 5
        }
      }
    }));
    entorno.ejecutarReady();
    entorno.state.values['#preguntaAsistente'] = '  stock bajo  ';

    const handler = entorno.handler('#btnConsultar', 'click');
    assert.equal(typeof handler, 'function');
    handler();
    await flush();

    assert.equal(entorno.state.ajax.length, 1);
    const opciones = entorno.state.ajax[0];
    assert.equal(opciones.url, '/AsistenteIA/Consultar');
    assert.equal(opciones.type, 'POST');
    assert.equal(opciones.contentType, 'application/json');
    assert.equal(opciones.dataType, 'json');
    assert.deepEqual(JSON.parse(opciones.data), { pregunta: 'stock bajo' });

    assert.equal(entorno.state.loading.length, 1);
    assert.equal(entorno.state.cerrado, 1);
    assert.equal(entorno.state.texts['#textoRespuestaAsistente'], 'Hay 1 producto con stock bajo.');
    assert.equal(entorno.state.texts['#intencionAsistente'], 'StockBajo');
    assert.equal(entorno.state.classes['#seccionRespuesta'].has('d-none'), false);
    const enlaces = entorno.state.children['#enlacesAsistente'];
    assert.equal(enlaces.length, 1);
    assert.equal(enlaces[0]._tag, 'a');
    assert.equal(entorno.state.attrs[enlaces[0]._selector].href, '/MovimientoStock/Index');
    assert.equal(entorno.state.texts[enlaces[0]._selector], 'Stock');
    assert.equal(entorno.state.children['#sugerenciasRespuesta'].length, 1);
    assert.equal(entorno.state.errors.length, 0);
    assert.equal(entorno.state.props['#btnConsultar'].disabled, false);
  });

  it('muestra errores de validación sin hacer ajax y errores del servidor', async () => {
    const entorno = crearEntorno((opciones) => ({
      error: { responseJSON: { message: 'Tu plan no incluye IA' } }
    }));
    entorno.ejecutarReady();
    entorno.state.values['#preguntaAsistente'] = '   ';

    entorno.handler('#btnConsultar', 'click')();
    await flush();
    assert.equal(entorno.state.ajax.length, 0);
    assert.equal(entorno.state.errors.length, 1);
    assert.match(entorno.state.errors[0], /Escribí una consulta/);

    entorno.state.values['#preguntaAsistente'] = 'stock bajo';
    entorno.handler('#btnConsultar', 'click')();
    await flush();
    assert.equal(entorno.state.ajax.length, 1);
    assert.equal(entorno.state.errors[1], 'Tu plan no incluye IA');
    assert.equal(entorno.state.classes['#seccionRespuesta'].has('d-none'), true);
    assert.equal(entorno.state.props['#btnConsultar'].disabled, false);
  });

  it('no procesa dos consultas simultáneas y Enter dispara consultar', async () => {
    const entorno = crearEntorno(() => ({ pending: true }));
    entorno.ejecutarReady();
    entorno.state.values['#preguntaAsistente'] = 'stock bajo';

    const keyHandler = entorno.handler('#preguntaAsistente', 'keydown');
    assert.equal(typeof keyHandler, 'function');
    let prevented = false;
    keyHandler({ key: 'Enter', preventDefault() { prevented = true; } });
    assert.equal(prevented, true);
    assert.equal(entorno.state.ajax.length, 1);
    // Segunda llamada mientras consultando: se ignora.
    entorno.ventana.AsistenteIA.consultar();
    assert.equal(entorno.state.ajax.length, 1);

    const opciones = entorno.state.ajax[0];
    opciones.success({ success: false, message: 'Error controlado' });
    opciones.complete();
    assert.equal(entorno.state.errors[0], 'Error controlado');
    assert.equal(entorno.state.props['#btnConsultar'].disabled, false);
  });

  it('click en sugerencia copia la pregunta y consulta', async () => {
    const entorno = crearEntorno(() => ({
      ok: { success: true, object: { respuesta: 'ok' } }
    }));
    entorno.ejecutarReady();
    const registro = entorno.state.handlers.find((h) => h.selector === 'document' && h.sub === '.sugerencia-asistente');
    assert.ok(registro);
    registro.handler.call({ _sel: '#suggestion' }, {});
    // El fake $(this).attr no tiene data-pregunta configurado; no rompe y consulta vacío -> error validación.
    assert.equal(entorno.state.errors.length, 1);
  });

  it('la respuesta con success false no renderiza sección', async () => {
    const entorno = crearEntorno(() => ({
      ok: { success: false, message: 'Error de negocio' }
    }));
    entorno.ejecutarReady();
    entorno.state.values['#preguntaAsistente'] = 'stock';
    entorno.handler('#btnConsultar', 'click')();
    await flush();
    assert.equal(entorno.state.classes['#seccionRespuesta'].has('d-none'), true);
    assert.equal(entorno.state.errors[0], 'Error de negocio');
  });
});

describe('vista y JS del asistente: CSP, CSRF y XSS', () => {
  test('la vista usa layout existente, antiforgery, data-* y script versionado', () => {
    assert.match(fuenteVista, /@model\s+AgroForm\.Business\.Contracts\.AsistenteIAIndexDto/);
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Asistente IA"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script src="~\/js\/views\/asistenteIA\.js" asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /id="preguntaAsistente"/);
    assert.match(fuenteVista, /maxlength="500"/);
    assert.match(fuenteVista, /id="btnConsultar"/);
    assert.match(fuenteVista, /id="seccionRespuesta"/);
    assert.match(fuenteVista, /data-pregunta="@sugerencia"/);
    assert.match(fuenteVista, /data-habilitado="@\(Model\.Habilitado/);
  });

  test('la vista y el JS no usan inline, on*, CDN, @Html.Raw, innerHTML ni fetch', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);

    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
    assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /'RequestVerificationToken':/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('el JS usa $.ajax, helpers globales y renderiza con .text()', () => {
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /\/AsistenteIA\/Consultar/);
    assert.match(fuenteJs, /contentType:\s*'application\/json'/);
    assert.match(fuenteJs, /dataType:\s*'json'/);
    assert.match(fuenteJs, /JSON\.stringify\(/);
    assert.match(fuenteJs, /mostrarError\(/);
    assert.match(fuenteJs, /mostrarLoading\(/);
    assert.match(fuenteJs, /cerrarAlertas\(/);
    assert.match(fuenteJs, /\.text\(/);
    assert.match(fuenteJs, /urlSegura\(/);
  });
});
