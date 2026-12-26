'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'documentoExtraido.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'DocumentoExtraido', 'Index.cshtml');

const core = require(RUTA_JS);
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

function documentoBase(overrides = {}) {
  return {
    id: 7,
    nombreArchivo: 'analisis.txt',
    tipoDocumento: 'AnalisisSuelo',
    estado: 'Procesado',
    error: '',
    idEntidadResultado: null,
    fechaCreacion: '2026-12-10T10:00:00',
    borrador: {
      tipoDocumento: 'AnalisisSuelo',
      fecha: '2026-12-01',
      idLote: null,
      loteNombre: 'Lote 3',
      ph: 6.5,
      materiaOrganica: 2.1,
      textura: 'Franco',
      laboratorio: 'Lab Norte',
      confianza: 0.9
    },
    ...overrides
  };
}

describe('documentoExtraido.js: core puro', () => {
  it('expone constantes y funciones públicas', () => {
    assert.equal(core.MAX_BYTES_POR_DEFECTO, 5 * 1024 * 1024);
    assert.equal(core.MIME_GENERICO, 'application/octet-stream');
    assert.deepEqual(core.EXTENSIONES_PERMITIDAS, ['.pdf', '.png', '.jpg', '.jpeg', '.webp', '.txt', '.csv']);
    assert.deepEqual(core.TIPOS_DOCUMENTO, ['AnalisisSuelo', 'Remito']);
    for (const nombre of [
      'normalizarExtension', 'normalizarTipoMime', 'validarArchivoDocumento',
      'construirFormDataDocumento', 'parsearNumero', 'parsearEnteroPositivo',
      'fechaIsoValida', 'construirPayloadConfirmacion', 'etiquetaEstado',
      'claseBadgeEstado', 'interpretarDocumento', 'interpretarLista',
      'interpretarConfirmacion', 'obtenerMensajeError'
    ]) {
      assert.equal(typeof core[nombre], 'function', `${nombre} debe ser función`);
    }
  });

  it('normaliza extensiones y MIME', () => {
    assert.equal(core.normalizarExtension('Archivo.PDF'), '.pdf');
    assert.equal(core.normalizarExtension('  foto.JPEG  '), '.jpeg');
    assert.equal(core.normalizarExtension('a.b.csv'), '.csv');
    assert.equal(core.normalizarExtension('sin_extension'), '');
    assert.equal(core.normalizarExtension(''), '');
    assert.equal(core.normalizarExtension(null), '');
    assert.equal(core.normalizarExtension(123), '');
    assert.equal(core.normalizarTipoMime('text/csv; charset=utf-8'), 'text/csv');
    assert.equal(core.normalizarTipoMime(' Image/PNG ; q=1'), 'image/png');
    assert.equal(core.normalizarTipoMime(null), '');
    assert.equal(core.normalizarTipoMime(undefined), '');
  });

  it('valida archivos: nombre, extensión, MIME y tamaño', () => {
    assert.deepEqual(core.validarArchivoDocumento(null), { valido: false, errores: ['Seleccioná un archivo para subir.'] });
    assert.deepEqual(core.validarArchivoDocumento('x'), { valido: false, errores: ['Seleccioná un archivo para subir.'] });

    assert.deepEqual(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 10 }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.CSV', size: 10, type: 'text/csv' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.pdf', size: 10, type: 'application/pdf' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.png', size: 10, type: 'image/png' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.jpg', size: 10, type: 'image/jpeg' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.webp', size: 10, type: 'image/webp' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.csv', size: 10, type: 'application/octet-stream' }), { valido: true, errores: [] });
    assert.deepEqual(core.validarArchivoDocumento({ name: 'a.csv', size: 10, type: '' }), { valido: true, errores: [] });

    assert.deepEqual(core.validarArchivoDocumento({ nombre: '   ', tamano: 10 }), { valido: false, errores: ['Seleccioná un archivo para subir.'] });
    assert.deepEqual(core.validarArchivoDocumento({ nombre: 'a.exe', tamano: 10 }), {
      valido: false,
      errores: ['Formato no soportado. Usá PDF, PNG, JPG, WEBP, TXT o CSV.']
    });
    assert.deepEqual(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 10, tipo: 'image/png' }), {
      valido: false,
      errores: ['El tipo de archivo no es válido para la extensión.']
    });
    for (const tamano of [0, -1, 'abc', undefined, NaN]) {
      assert.deepEqual(core.validarArchivoDocumento({ nombre: 'a.txt', tamano }), {
        valido: false,
        errores: ['El archivo está vacío.']
      });
    }
    assert.equal(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 100 }, { maxBytes: 100 }).valido, true);
    assert.deepEqual(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 101 }, { maxBytes: 100 }), {
      valido: false,
      errores: ['El archivo supera el tamaño máximo permitido.']
    });
    assert.equal(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 5 * 1024 * 1024 }).valido, true);
    assert.equal(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 5 * 1024 * 1024 + 1 }).valido, false);
    for (const opciones of [null, 'x', { maxBytes: 'abc' }, { maxBytes: 0 }, { maxBytes: -1 }]) {
      assert.equal(core.validarArchivoDocumento({ nombre: 'a.txt', tamano: 100 }, opciones).valido, true);
    }
    assert.deepEqual(core.validarArchivoDocumento({ nombre: '', tamano: 0, tipo: 'x/y' }), {
      valido: false,
      errores: [
        'Seleccioná un archivo para subir.',
        'El archivo está vacío.'
      ]
    });
  });

  it('construye FormData con archivo y tipo opcional', () => {
    FakeFormData.instancias.length = 0;
    const archivo = { name: 'a.txt', size: 10, type: 'text/plain' };
    const ok = core.construirFormDataDocumento(archivo, 'Remito', FakeFormData);
    assert.equal(ok.valido, true);
    assert.deepEqual(ok.formData.entries, [['archivo', archivo], ['tipoDocumento', 'Remito']]);

    const auto = core.construirFormDataDocumento(archivo, 'auto', FakeFormData);
    assert.equal(auto.valido, true);
    assert.deepEqual(auto.formData.entries, [['archivo', archivo]]);

    const vacio = core.construirFormDataDocumento(archivo, '', FakeFormData);
    assert.deepEqual(vacio.formData.entries, [['archivo', archivo]]);

    const tipoMalo = core.construirFormDataDocumento(archivo, 'Otro', FakeFormData);
    assert.equal(tipoMalo.valido, false);
    assert.equal(tipoMalo.formData, null);
    assert.deepEqual(tipoMalo.errores, ['El tipo de documento seleccionado no es válido.']);

    const sinFormData = core.construirFormDataDocumento(archivo, 'Remito', null);
    assert.equal(sinFormData.valido, false);
    assert.deepEqual(sinFormData.errores, ['No se pudo preparar el archivo para enviar.']);

    const todoMalo = core.construirFormDataDocumento(null, 'Otro', 'nope');
    assert.equal(todoMalo.valido, false);
    assert.deepEqual(todoMalo.errores, [
      'Seleccioná un archivo para subir.',
      'El tipo de documento seleccionado no es válido.',
      'No se pudo preparar el archivo para enviar.'
    ]);
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
  });

  it('parsea números, enteros y fechas', () => {
    assert.equal(core.parsearNumero('12,5'), 12.5);
    assert.equal(core.parsearNumero('1.234,56'), 1234.56);
    assert.equal(core.parsearNumero('12.5'), 12.5);
    assert.equal(core.parsearNumero(7), 7);
    assert.equal(core.parsearNumero(''), null);
    assert.equal(core.parsearNumero(null), null);
    assert.equal(core.parsearNumero('abc'), null);
    assert.equal(core.parsearNumero(NaN), null);

    assert.equal(core.parsearEnteroPositivo('7'), 7);
    assert.equal(core.parsearEnteroPositivo(7), 7);
    assert.equal(core.parsearEnteroPositivo('0'), null);
    assert.equal(core.parsearEnteroPositivo('-1'), null);
    assert.equal(core.parsearEnteroPositivo('abc'), null);
    assert.equal(core.parsearEnteroPositivo(''), null);

    assert.equal(core.fechaIsoValida('2026-12-10'), true);
    assert.equal(core.fechaIsoValida('2026-02-30'), false);
    assert.equal(core.fechaIsoValida('10/12/2026'), false);
    assert.equal(core.fechaIsoValida(''), false);
  });

  it('construye payload de confirmación de análisis de suelo', () => {
    const ok = core.construirPayloadConfirmacion({
      tipoDocumento: 'AnalisisSuelo',
      fecha: '2026-12-01',
      idLote: '3',
      loteNombre: ' Lote 3 ',
      ph: '6,8',
      materiaOrganica: '2,1',
      nitrogeno: '12',
      fosforo: '',
      potasio: '120',
      conductividadElectrica: '0,8',
      cic: '18',
      profundidadCm: '20',
      textura: 'Franco',
      laboratorio: 'Lab Norte',
      observacion: ' Obs '
    });
    assert.equal(ok.valido, true, JSON.stringify(ok.errores));
    assert.equal(ok.payload.tipoDocumento, 'AnalisisSuelo');
    assert.equal(ok.payload.fecha, '2026-12-01');
    assert.equal(ok.payload.idLote, 3);
    assert.equal(ok.payload.loteNombre, 'Lote 3');
    assert.equal(ok.payload.ph, 6.8);
    assert.equal(ok.payload.materiaOrganica, 2.1);
    assert.equal(ok.payload.nitrogeno, 12);
    assert.equal(ok.payload.fosforo, null);
    assert.equal(ok.payload.potasio, 120);
    assert.equal(ok.payload.conductividadElectrica, 0.8);
    assert.equal(ok.payload.cic, 18);
    assert.equal(ok.payload.profundidadCm, 20);
    assert.equal(ok.payload.textura, 'Franco');
    assert.equal(ok.payload.laboratorio, 'Lab Norte');
    assert.equal(ok.payload.observacion, 'Obs');

    const soloTextura = core.construirPayloadConfirmacion({ tipoDocumento: 'AnalisisSuelo', textura: 'Franco' });
    assert.equal(soloTextura.valido, true);
    const soloLote = core.construirPayloadConfirmacion({ tipoDocumento: 'AnalisisSuelo', loteNombre: 'Lote 1' });
    assert.equal(soloLote.valido, true);

    const tipoMalo = core.construirPayloadConfirmacion({ tipoDocumento: 'Otro' });
    assert.equal(tipoMalo.valido, false);
    assert.equal(tipoMalo.payload, null);
    assert.deepEqual(tipoMalo.errores, ['El tipo de documento es inválido.']);

    const errores = core.construirPayloadConfirmacion({
      tipoDocumento: 'AnalisisSuelo',
      fecha: '2026-99-99',
      idLote: 'abc',
      ph: '15',
      materiaOrganica: '-1',
      nitrogeno: 'abc',
      textura: 'x'.repeat(51)
    });
    assert.equal(errores.valido, false);
    assert.ok(errores.errores.some((e) => e.includes('fecha')));
    assert.ok(errores.errores.some((e) => e.includes('ID de lote')));
    assert.ok(errores.errores.some((e) => e.includes('pH')));
    assert.ok(errores.errores.some((e) => e.includes('negativos')));
    assert.ok(errores.errores.some((e) => e.includes('nitrógeno')));
    assert.ok(errores.errores.some((e) => e.includes('textura')));

    const sinDatos = core.construirPayloadConfirmacion({ tipoDocumento: 'AnalisisSuelo' });
    assert.equal(sinDatos.valido, false);
    assert.deepEqual(sinDatos.errores, ['Cargá al menos un parámetro del análisis (pH, materia orgánica, textura, etc.).']);

    const fechaMala = core.construirPayloadConfirmacion({ tipoDocumento: 'AnalisisSuelo', ph: '6', fecha: 'x' });
    assert.equal(fechaMala.valido, false);
    assert.equal(fechaMala.payload, null);
    assert.ok(fechaMala.errores.some((e) => e.includes('fecha')));
    const nulo = core.construirPayloadConfirmacion(null);
    assert.equal(nulo.valido, false);
  });

  it('construye payload de confirmación de remito', () => {
    const ok = core.construirPayloadConfirmacion({
      tipoDocumento: 'Remito',
      fecha: '2026-12-10',
      proveedor: ' Agro ',
      numeroRemito: 'R-1',
      numeroComprobante: 'C-1',
      productoTexto: 'Glifosato',
      idProducto: '1',
      idDeposito: '2',
      cantidad: '10',
      precioUnitario: '100,5',
      total: '1005',
      moneda: 'usd',
      observacion: 'Obs'
    });
    assert.equal(ok.valido, true, JSON.stringify(ok.errores));
    assert.equal(ok.payload.tipoDocumento, 'Remito');
    assert.equal(ok.payload.fecha, '2026-12-10');
    assert.equal(ok.payload.proveedor, 'Agro');
    assert.equal(ok.payload.numeroRemito, 'R-1');
    assert.equal(ok.payload.numeroComprobante, 'C-1');
    assert.equal(ok.payload.productoTexto, 'Glifosato');
    assert.equal(ok.payload.idProducto, 1);
    assert.equal(ok.payload.idDeposito, 2);
    assert.equal(ok.payload.cantidad, 10);
    assert.equal(ok.payload.precioUnitario, 100.5);
    assert.equal(ok.payload.total, 1005);
    assert.equal(ok.payload.moneda, 'USD');

    const sinPrecioConTotal = core.construirPayloadConfirmacion({
      tipoDocumento: 'Remito',
      productoTexto: 'Glifosato',
      cantidad: '10',
      total: '1000'
    });
    assert.equal(sinPrecioConTotal.valido, true);
    assert.equal(sinPrecioConTotal.payload.precioUnitario, null);
    assert.equal(sinPrecioConTotal.payload.moneda, 'ARS');
    assert.equal(sinPrecioConTotal.payload.fecha, null);

    const soloIdProducto = core.construirPayloadConfirmacion({
      tipoDocumento: 'Remito',
      idProducto: 5,
      cantidad: 1,
      precioUnitario: 10
    });
    assert.equal(soloIdProducto.valido, true);
    assert.equal(soloIdProducto.payload.productoTexto, null);

    const errores = core.construirPayloadConfirmacion({
      tipoDocumento: 'Remito',
      idProducto: 'abc',
      idDeposito: '0',
      proveedor: 'p'.repeat(201),
      numeroRemito: 'r'.repeat(101),
      numeroComprobante: 'c'.repeat(101),
      cantidad: '0',
      precioUnitario: '0',
      total: '-1',
      moneda: 'EUR'
    });
    assert.equal(errores.valido, false);
    assert.ok(errores.errores.some((e) => e.includes('ID de producto')));
    assert.ok(errores.errores.some((e) => e.includes('ID de depósito')));
    assert.ok(errores.errores.some((e) => e.includes('proveedor')));
    assert.ok(errores.errores.some((e) => e.includes('remito')));
    assert.ok(errores.errores.some((e) => e.includes('comprobante')));
    assert.ok(errores.errores.some((e) => e.includes('cantidad')));
    assert.ok(errores.errores.some((e) => e.includes('precio unitario')));
    assert.ok(errores.errores.some((e) => e.includes('total')));
    assert.ok(errores.errores.some((e) => e.includes('moneda')));
    assert.ok(errores.errores.some((e) => e.includes('producto')));

    const sinPrecio = core.construirPayloadConfirmacion({
      tipoDocumento: 'Remito', idProducto: 1, cantidad: 1
    });
    assert.equal(sinPrecio.valido, false);
    assert.ok(sinPrecio.errores.some((e) => e.includes('precio unitario o el total')));
  });

  it('normaliza e interpreta respuestas de documentos', () => {
    assert.equal(core.etiquetaEstado('Pendiente'), 'Pendiente');
    assert.equal(core.etiquetaEstado('Procesado'), 'Procesado');
    assert.equal(core.etiquetaEstado('Confirmado'), 'Confirmado');
    assert.equal(core.etiquetaEstado('Cancelado'), 'Cancelado');
    assert.equal(core.etiquetaEstado('Error'), 'Error');
    assert.equal(core.etiquetaEstado('Otro'), 'Otro');
    assert.equal(core.etiquetaEstado(''), 'Sin estado');
    assert.equal(core.claseBadgeEstado('Confirmado'), 'bg-success');
    assert.equal(core.claseBadgeEstado('Procesado'), 'bg-primary');
    assert.equal(core.claseBadgeEstado('Error'), 'bg-danger');
    assert.equal(core.claseBadgeEstado('Cancelado'), 'bg-secondary');
    assert.equal(core.claseBadgeEstado('Pendiente'), 'bg-warning text-dark');
    assert.equal(core.claseBadgeEstado('Otro'), 'bg-light text-dark');

    const vacioDoc = core.interpretarDocumento(null);
    assert.equal(vacioDoc.ok, false);
    assert.equal(vacioDoc.documento, null);
    assert.equal(core.interpretarDocumento({ success: false }).ok, false);
    assert.equal(core.interpretarDocumento({ success: false, message: 'Fallo' }).mensaje, 'Fallo');
    const okDoc = core.interpretarDocumento({ success: true, message: 'OK', object: documentoBase() });
    assert.equal(okDoc.ok, true);
    assert.equal(okDoc.documento.id, 7);
    assert.equal(okDoc.documento.borrador.ph, 6.5);
    assert.equal(okDoc.documento.advertencias, undefined);
    const sinBorrador = core.interpretarDocumento({ success: true, object: { id: 'x', nombreArchivo: null } });
    assert.equal(sinBorrador.documento.id, 0);
    assert.equal(sinBorrador.documento.borrador, null);

    assert.deepEqual(core.interpretarLista(null), { ok: false, mensaje: '', documentos: [] });
    assert.deepEqual(core.interpretarLista({ success: false, message: 'err' }), { ok: false, mensaje: 'err', documentos: [] });
    const lista = core.interpretarLista({ success: true, listObject: [documentoBase(), null, 'x'] });
    assert.equal(lista.ok, true);
    assert.equal(lista.documentos.length, 1);

    assert.equal(core.interpretarConfirmacion(null).ok, false);
    assert.equal(core.interpretarConfirmacion({ success: false, message: 'Fallo' }).mensaje, 'Fallo');
    assert.equal(core.interpretarConfirmacion({ success: false }).mensaje, 'No se pudo confirmar el documento.');
    const conf = core.interpretarConfirmacion({
      success: true,
      message: 'Listo',
      object: { idDocumento: '7', estado: 'Confirmado', idEntidadResultado: 33, idGasto: 44 }
    });
    assert.deepEqual(conf, {
      ok: true,
      mensaje: 'Listo',
      idDocumento: 7,
      estado: 'Confirmado',
      idEntidadResultado: 33,
      idGasto: 44
    });
    const confDefault = core.interpretarConfirmacion({ success: true, object: {} });
    assert.equal(confDefault.mensaje, 'Documento confirmado correctamente.');
    assert.equal(confDefault.idDocumento, 0);
    assert.equal(confDefault.idEntidadResultado, null);
    assert.equal(confDefault.idGasto, null);
  });

  it('obtiene mensajes de error de xhr', () => {
    assert.equal(core.obtenerMensajeError(null), 'No se pudo completar la operación.');
    assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error' } }), 'Error');
    assert.equal(core.obtenerMensajeError({ responseJSON: { Message: 'Error2' } }), 'Error2');
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: '' } }, 'Fallback'), 'Fallback');
  });
});

describe('documentoExtraido.js: flujo de vista con jQuery simulado', () => {
  function escapeHtmlFake(valor) {
    return String(valor)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  function crearEntorno(onAjax) {
    const state = {
      ready: [],
      handlers: [],
      ajax: [],
      errors: [],
      success: [],
      loading: [],
      cerrado: 0,
      confirmaciones: [],
      confirmResult: { isConfirmed: true },
      fileInput: null,
      wrappers: {}
    };

    function crearWrapper(sel, tag) {
      const obj = {
        _selector: sel,
        _tag: tag,
        _isWrapper: true,
        length: 1,
        _text: '',
        _attrs: {},
        _classes: new Set(),
        _props: {},
        _value: '',
        _children: [],
        on(eventos, sub, handler) {
          if (typeof sub === 'function') handler = sub;
          state.handlers.push({ selector: sel, eventos, sub: typeof sub === 'string' ? sub : null, handler });
          return obj;
        },
        prop(nombre, valor) {
          obj._props[nombre] = valor;
          return obj;
        },
        attr(nombre, valor) {
          if (arguments.length === 1) return obj._attrs[nombre];
          obj._attrs[nombre] = valor;
          return obj;
        },
        text(valor) {
          if (arguments.length === 0) return obj._text;
          obj._text = valor;
          return obj;
        },
        val(valor) {
          if (arguments.length === 0) return obj._value;
          obj._value = valor;
          return obj;
        },
        addClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) obj._classes.add(item);
          return obj;
        },
        removeClass(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) obj._classes.delete(item);
          return obj;
        },
        hasClass(clase) {
          return obj._classes.has(clase);
        },
        empty() {
          obj._children = [];
          return obj;
        },
        append(child) {
          obj._children.push(child);
          return obj;
        }
      };
      return obj;
    }

    function $(selector) {
      if (selector === document) {
        return {
          ready(fn) { state.ready.push(fn); return this; },
          on(eventos, sub, handler) {
            state.handlers.push({ selector: 'document', eventos, sub, handler });
            return this;
          }
        };
      }
      if (selector && selector._isWrapper) return selector;
      if (typeof selector === 'string' && selector.startsWith('<')) {
        return crearWrapper(selector, selector.slice(1, -1));
      }
      const key = typeof selector === 'string' ? selector : '#node';
      if (!state.wrappers[key]) state.wrappers[key] = crearWrapper(key, null);
      return state.wrappers[key];
    }
    $.fn = {};

    $.ajax = function (opciones) {
      state.ajax.push(opciones);
      const result = onAjax(opciones, state) || { ok: {} };
      if (result.error !== undefined) {
        if (typeof opciones.error === 'function') opciones.error(result.error);
      } else if (typeof opciones.success === 'function') {
        opciones.success(result.ok);
      }
      if (typeof opciones.complete === 'function') opciones.complete({}, 'success');
    };

    const document = {
      getElementById(id) {
        return id === 'archivoDocumento' ? state.fileInput : null;
      }
    };

    const ventana = {
      escapeHtml: escapeHtmlFake,
      FormData: FakeFormData,
      mostrarError(m) { state.errors.push(m); },
      mostrarExito(m) { state.success.push(m); },
      mostrarInfo() {},
      mostrarLoading(m) { state.loading.push(m); },
      cerrarAlertas() { state.cerrado++; },
      mostrarConfirmacion(mensaje, titulo) {
        state.confirmaciones.push({ mensaje, titulo });
        return Promise.resolve(state.confirmResult);
      }
    };

    const contexto = vm.createContext({
      window: ventana,
      document,
      jQuery: $,
      $: $,
      console
    });
    vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

    const env = {
      state,
      ventana,
      $(sel) {
        return $(sel);
      },
      ejecutarReady() { state.ready.forEach((fn) => fn()); },
      handler(selector, evento, sub) {
        const reg = state.handlers.find((h) => h.selector === selector && h.eventos === evento
          && (sub === undefined || h.sub === sub));
        return reg ? reg.handler : null;
      },
      setDefaultAppAttrs(attrs) {
        Object.assign($('#documentoExtraidoApp')._attrs, attrs);
      },
      setListarRespuesta(documentos) {
        const vacio = state.wrappers['#tblDocumentos tbody'];
        if (vacio) vacio._children = [];
        state.listarDocs = documentos;
      }
    };
    return env;
  }

  function crearEntornoConListado(documentos, handlerExtra) {
    Fabrica.formDataLimpiar();
    const env = crearEntorno((opciones, state) => {
      if (opciones.url === '/DocumentoExtraido/Listar') {
        return { ok: { success: true, listObject: state.listarDocs || [] } };
      }
      if (handlerExtra) {
        const extra = handlerExtra(opciones, state);
        if (extra) return extra;
      }
      return { ok: { success: false, message: 'No manejado' } };
    });
    env.state.listarDocs = documentos;
    return env;
  }

  const Fabrica = {
    formDataLimpiar() {
      FakeFormData.instancias.length = 0;
    }
  };

  it('iniciliaza, lista documentos y renderiza filas escapadas sin DataTable', () => {
    const docs = [
      documentoBase(),
      documentoBase({
        id: 9,
        nombreArchivo: '<img src=x onerror=alert(1)>',
        estado: 'Error',
        error: '<b>falló</b>',
        idEntidadResultado: 33
      })
    ];
    const env = crearEntornoConListado(docs);
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();

    assert.equal(env.state.ajax[0].url, '/DocumentoExtraido/Listar');
    assert.equal(env.state.ajax[0].type, 'GET');
    const tbody = env.$('#tblDocumentos tbody');
    assert.equal(tbody._children.length, 2);
    const filaMala = tbody._children[1];
    assert.equal(filaMala._tag, 'tr');
    // La celda de archivo usa .text(): guarda el string crudo, nunca HTML interpretado.
    assert.equal(filaMala._children[1]._text, '<img src=x onerror=alert(1)>');
    assert.equal(filaMala._children[4]._text, '<b>falló</b>');
    // La fila de error incluye al menos el botón Revisar en el render de respaldo.
    assert.ok(filaMala._children[5]._children.length >= 1);
    assert.equal(env.$('#btnConfirmarBorrador')._props.disabled, false);
  });

  it('sube un archivo válido, muestra loading y abre el borrador procesado', () => {
    const env = crearEntornoConListado([], (opciones) => {
      if (opciones.url === '/DocumentoExtraido/Subir') {
        return {
          ok: {
            success: true,
            message: 'Documento procesado correctamente.',
            object: documentoBase()
          }
        };
      }
      return null;
    });
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.$('#btnConfirmarBorrador').prop('disabled', false);
    env.ejecutarReady();
    env.state.ajax.length = 0;

    const archivo = { name: 'analisis.txt', size: 10, type: 'text/plain' };
    env.state.fileInput = { files: [archivo] };
    env.$('#tipoDocumento').val('AnalisisSuelo');

    env.ventana.DocumentoExtraido.subirDocumento();

    const subida = env.state.ajax.find((o) => o.url === '/DocumentoExtraido/Subir');
    assert.ok(subida);
    assert.equal(subida.type, 'POST');
    assert.equal(subida.processData, false);
    assert.equal(subida.contentType, false);
    assert.equal(subida.dataType, 'json');
    assert.ok(subida.data instanceof FakeFormData);
    assert.deepEqual(subida.data.entries, [['archivo', archivo], ['tipoDocumento', 'AnalisisSuelo']]);
    assert.ok(env.state.loading.length >= 1);
    assert.ok(env.state.cerrado >= 1);
    assert.equal(env.state.errors.length, 0);
    assert.equal(env.state.success[0], 'Documento procesado correctamente.');
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), false);
    assert.equal(env.$('#borradorPH').val(), 6.5);
    assert.equal(env.$('#borradorLoteNombre').val(), 'Lote 3');
    assert.equal(env.$('#borradorTitulo').text(), 'analisis.txt - Procesado');
    assert.equal(env.$('#camposRemito').hasClass('d-none'), true);
    assert.equal(env.$('#camposAnalisis').hasClass('d-none'), false);
    // Cargó el listado luego de subir.
    assert.ok(env.state.ajax.some((o) => o.url === '/DocumentoExtraido/Listar'));
  });

  it('subida inválida, error de estado, error de ajax y tipo auto', () => {
    const env = crearEntornoConListado([], (opciones) => {
      if (opciones.url === '/DocumentoExtraido/Subir') {
        if (env.state.fileInput && env.state.fileInput.files[0].name === 'error-estado.txt') {
          return {
            ok: {
              success: true,
              message: 'El documento se guardó con error de extracción.',
              object: documentoBase({ estado: 'Error', error: 'Proveedor caído', borrador: null })
            }
          };
        }
        if (env.state.fileInput && env.state.fileInput.files[0].name === 'error-http.txt') {
          return { error: { responseJSON: { message: 'Formato no soportado' } } };
        }
        return { ok: { success: true, message: 'OK', object: documentoBase({ estado: 'Pendiente' }) } };
      }
      return null;
    });
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.$('#seccionBorrador').addClass('d-none');
    env.ejecutarReady();
    env.state.ajax.length = 0;

    // Archivo vacío: validación local, sin ajax.
    env.state.fileInput = null;
    env.ventana.DocumentoExtraido.subirDocumento();
    assert.equal(env.state.ajax.length, 0);
    assert.equal(env.state.errors[0], 'Seleccioná un archivo para subir.');

    // Archivo demasiado grande según data-max-bytes.
    env.$('#documentoExtraidoApp').attr('data-max-bytes', '10');
    env.state.fileInput = { files: [{ name: 'grande.txt', size: 100, type: 'text/plain' }] };
    env.$('#tipoDocumento').val('auto');
    env.ventana.DocumentoExtraido.subirDocumento();
    assert.equal(env.state.ajax.length, 0);
    assert.equal(env.state.errors[1], 'El archivo supera el tamaño máximo permitido.');
    env.$('#documentoExtraidoApp').attr('data-max-bytes', '5242880');

    // Error de estado del documento (proveedor).
    env.state.fileInput = { files: [{ name: 'error-estado.txt', size: 10, type: 'text/plain' }] };
    env.ventana.DocumentoExtraido.subirDocumento();
    assert.equal(env.state.errors[2], 'Proveedor caído');

    // Error HTTP del servidor.
    env.state.fileInput = { files: [{ name: 'error-http.txt', size: 10, type: 'text/plain' }] };
    env.ventana.DocumentoExtraido.subirDocumento();
    assert.equal(env.state.errors[3], 'Formato no soportado');

    // Pendiente no abre borrador; tipo auto no envía tipoDocumento.
    env.state.fileInput = { files: [{ name: 'ok.txt', size: 10, type: 'text/plain' }] };
    env.$('#tipoDocumento').val('auto');
    env.ventana.DocumentoExtraido.subirDocumento();
    const subida = env.state.ajax.filter((o) => o.url === '/DocumentoExtraido/Subir').pop();
    assert.deepEqual(subida.data.entries, [['archivo', env.state.fileInput.files[0]]]);
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), true);
  });

  it('confirma el borrador editado con payload JSON y muestra confirmación SweetAlert', async () => {
    const payloads = [];
    const env = crearEntornoConListado([], (opciones) => {
      if (opciones.url.startsWith('/DocumentoExtraido/Confirmar')) {
        payloads.push(JSON.parse(opciones.data));
        return {
          ok: {
            success: true,
            message: 'Documento confirmado correctamente.',
            object: { idDocumento: 7, estado: 'Confirmado', idEntidadResultado: 33 }
          }
        };
      }
      return null;
    });
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();
    env.state.ajax.length = 0;

    env.ventana.DocumentoExtraido.abrirBorrador(documentoBase({
      borrador: {
        ...documentoBase().borrador,
        advertencias: ['No se detectó lote.', '  ']
      }
    }));
    assert.equal(env.$('#borradorAdvertencias').text(), 'No se detectó lote.');
    assert.equal(env.$('#borradorAdvertencias').hasClass('d-none'), false);
    env.$('#borradorPH').val('6,8');
    env.$('#borradorLoteId').val('');
    env.$('#borradorLoteNombre').val('Lote 3');
    env.$('#borradorFecha').val('2026-12-01');

    env.ventana.DocumentoExtraido.confirmarBorrador();
    await flush();

    const confirmacion = env.state.ajax.find((o) => o.url.startsWith('/DocumentoExtraido/Confirmar'));
    assert.ok(confirmacion);
    assert.equal(confirmacion.url, '/DocumentoExtraido/Confirmar?id=7');
    assert.equal(confirmacion.type, 'POST');
    assert.equal(confirmacion.contentType, 'application/json');
    assert.equal(payloads.length, 1);
    assert.equal(payloads[0].tipoDocumento, 'AnalisisSuelo');
    assert.equal(payloads[0].ph, 6.8);
    assert.equal(payloads[0].loteNombre, 'Lote 3');
    assert.equal(payloads[0].fecha, '2026-12-01');
    assert.equal(env.state.confirmaciones.length, 1);
    assert.match(env.state.confirmaciones[0].mensaje, /Se creará el registro/);
    assert.equal(env.state.success[0], 'Documento confirmado correctamente.');
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), true);

    // Validación local: pH fuera de rango no ejecuta ajax.
    env.state.ajax.length = 0;
    env.ventana.DocumentoExtraido.abrirBorrador(documentoBase());
    env.$('#borradorPH').val('20');
    env.ventana.DocumentoExtraido.confirmarBorrador();
    await flush();
    assert.equal(env.state.ajax.length, 0);
    assert.match(env.state.errors[0], /pH/);

    // Operador sin permiso de confirmar.
    env.$('#documentoExtraidoApp').attr('data-puede-confirmar', 'false');
    env.$('#borradorPH').val('6,5');
    env.ventana.DocumentoExtraido.confirmarBorrador();
    await flush();
    assert.equal(env.state.ajax.length, 0);
    assert.match(env.state.errors[1], /permisos/);

    // Sin documento actual.
    env.$('#documentoExtraidoApp').attr('data-puede-confirmar', 'true');
    env.ventana.DocumentoExtraido.core;
    assert.equal(env.ventana.DocumentoExtraidoCore.MAX_BYTES_POR_DEFECTO, 5 * 1024 * 1024);
  });

  it('confirma sin SweetAlert cuando no hay mostrarConfirmacion y confirma remito', async () => {
    const payloads = [];
    const env = crearEntornoConListado([], (opciones) => {
      if (opciones.url.startsWith('/DocumentoExtraido/Confirmar')) {
        payloads.push(JSON.parse(opciones.data));
        return { ok: { success: true, message: 'OK', object: { idDocumento: 8, estado: 'Confirmado' } } };
      }
      return null;
    });
    delete env.ventana.mostrarConfirmacion;
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();
    env.state.ajax.length = 0;

    const docRemito = documentoBase({
      id: 8,
      tipoDocumento: 'Remito',
      borrador: {
        tipoDocumento: 'Remito',
        proveedor: 'Agro',
        numeroRemito: 'R-1',
        productoTexto: 'Glifosato',
        idProducto: 1,
        idDeposito: 1,
        cantidad: 10,
        precioUnitario: 100,
        moneda: 'ARS',
        fecha: '2026-12-10'
      }
    });
    env.ventana.DocumentoExtraido.abrirBorrador(docRemito);
    assert.equal(env.$('#camposRemito').hasClass('d-none'), false);
    assert.equal(env.$('#camposAnalisis').hasClass('d-none'), true);
    assert.equal(env.$('#borradorProveedor').val(), 'Agro');
    assert.equal(env.$('#borradorCantidad').val(), 10);

    env.ventana.DocumentoExtraido.confirmarBorrador();
    await flush();
    assert.equal(payloads.length, 1);
    assert.equal(payloads[0].tipoDocumento, 'Remito');
    assert.equal(payloads[0].proveedor, 'Agro');
    assert.equal(payloads[0].cantidad, 10);
    assert.equal(payloads[0].precioUnitario, 100);
    assert.equal(env.state.errors.length, 0);
  });

  it('cancela con confirmación, reintenta y revisa documentos', async () => {
    const llamadas = [];
    const env = crearEntornoConListado([], (opciones) => {
      llamadas.push(opciones);
      const id = opciones.data ? opciones.data.id : null;
      if (opciones.url === '/DocumentoExtraido/Cancelar' && id === 7) {
        return { ok: { success: true, message: 'Cancelado', object: documentoBase({ estado: 'Cancelado' }) } };
      }
      if (opciones.url === '/DocumentoExtraido/Reintentar' && id === 9) {
        return { ok: { success: true, message: 'OK', object: documentoBase({ estado: 'Procesado' }) } };
      }
      if (opciones.url === '/DocumentoExtraido/Obtener' && id === 7) {
        return { ok: { success: true, message: 'OK', object: documentoBase() } };
      }
      return { error: { responseJSON: { message: 'Error de servidor' } } };
    });
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();
    env.state.ajax.length = 0;

    env.ventana.DocumentoExtraido.abrirBorrador(documentoBase());
    env.ventana.DocumentoExtraido.cancelarDocumento();
    await flush();
    const cancelar = env.state.ajax.find((o) => o.url === '/DocumentoExtraido/Cancelar');
    assert.ok(cancelar);
    assert.equal(cancelar.data.id, 7);
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), true);
    assert.equal(env.state.confirmaciones.length, 1);
    assert.equal(env.state.success[0], 'Documento cancelado correctamente.');

    // Sin borrador abierto ni id en el formulario, cancelar muestra error.
    env.state.errors.length = 0;
    env.$('#borradorDocumentoId').val('');
    env.ventana.DocumentoExtraido.cancelarDocumento();
    assert.match(env.state.errors[0], /Seleccioná un documento/);

    // Reintentar: éxito reabre borrador.
    env.ventana.DocumentoExtraido.reintentarDocumento(9);
    const reintentar = env.state.ajax.find((o) => o.url === '/DocumentoExtraido/Reintentar');
    assert.ok(reintentar);
    assert.equal(reintentar.data.id, 9);
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), false);

    // Reintentar con error del servidor.
    env.state.errors.length = 0;
    env.ventana.DocumentoExtraido.reintentarDocumento(10);
    assert.equal(env.state.errors[0], 'Error de servidor');

    // Revisar: Obtener y abrir borrador.
    env.ventana.DocumentoExtraido.revisarDocumento(7);
    const obtener = env.state.ajax.find((o) => o.url === '/DocumentoExtraido/Obtener');
    assert.ok(obtener);
    assert.equal(obtener.data.id, 7);
    assert.equal(env.$('#seccionBorrador').hasClass('d-none'), false);

    // Errores de cancelar/reintentar/revisar/confirmar usan mensaje del xhr.
    env.state.errors.length = 0;
    env.ventana.DocumentoExtraido.revisarDocumento(999);
    env.ventana.DocumentoExtraido.reintentarDocumento(999);
    env.ventana.DocumentoExtraido.abrirBorrador(documentoBase({ id: 998 }));
    env.ventana.DocumentoExtraido.cancelarDocumento();
    await flush();
    env.ventana.DocumentoExtraido.abrirBorrador(documentoBase({ id: 998 }));
    env.ventana.DocumentoExtraido.confirmarBorrador();
    await flush();
    assert.ok(env.state.errors.length >= 4);
    assert.ok(env.state.errors.every((e) => e === 'Error de servidor'));
  });

  it('acción delegada de la tabla revisa, reintenta o cancela', async () => {
    const env = crearEntornoConListado([], (opciones) => {
      if (opciones.url === '/DocumentoExtraido/Obtener') {
        return { ok: { success: true, object: documentoBase() } };
      }
      if (opciones.url === '/DocumentoExtraido/Reintentar') {
        return { ok: { success: true, object: documentoBase() } };
      }
      if (opciones.url === '/DocumentoExtraido/Cancelar') {
        return { ok: { success: true, object: documentoBase({ estado: 'Cancelado' }) } };
      }
      return null;
    });
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();
    env.state.ajax.length = 0;

    const accion = env.handler('document', 'click', '.btn-documento-accion');
    assert.equal(typeof accion, 'function');

    accion.call({ _attrs: { 'data-accion': 'revisar', 'data-id': '7' } });
    // El fake $(this) no es el mismo objeto; usamos wrappers con attr.
    env.$('#revisar').attr('data-accion', 'revisar').attr('data-id', '7');
    const wrapper = env.$('#revisar');
    accion.call(wrapper);
    assert.ok(env.state.ajax.some((o) => o.url === '/DocumentoExtraido/Obtener'));

    const rWrapper = env.$('#reintentar').attr('data-accion', 'reintentar').attr('data-id', '9');
    accion.call(rWrapper);
    assert.ok(env.state.ajax.some((o) => o.url === '/DocumentoExtraido/Reintentar'));

    const cWrapper = env.$('#cancelar').attr('data-accion', 'cancelar').attr('data-id', '8');
    accion.call(cWrapper);
    await flush();
    assert.ok(env.state.ajax.some((o) => o.url === '/DocumentoExtraido/Cancelar'));

    // Acción desconocida o id inválido no ejecuta nada.
    const antes = env.state.ajax.length;
    const invalido = env.$('#invalido').attr('data-accion', 'revisar').attr('data-id', 'x');
    accion.call(invalido);
    const desconocida = env.$('#desconocida').attr('data-accion', 'otra').attr('data-id', '1');
    accion.call(desconocida);
    assert.equal(env.state.ajax.length, antes);
  });

  it('la lista con error del servidor muestra error', () => {
    const env = crearEntorno(() => ({ error: { responseJSON: { message: 'Lista falló' } } }));
    env.setDefaultAppAttrs({ 'data-puede-confirmar': 'true', 'data-max-bytes': '5242880' });
    env.ejecutarReady();
    assert.equal(env.state.errors[0], 'Lista falló');
  });
});

describe('vista y JS de documentos: CSP, CSRF, escape y XSS', () => {
  test('la vista usa layout existente, antiforgery, data-* y script versionado', () => {
    assert.match(fuenteVista, /@model\s+AgroForm\.Business\.Contracts\.DocumentoIAIndexDto/);
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Lectura de documentos"/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /<script src="~\/js\/views\/documentoExtraido\.js" asp-append-version="true"><\/script>/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(fuenteVista, /enctype="multipart\/form-data"/);
    assert.match(fuenteVista, /accept="@Model\.AcceptArchivo"/);
    assert.match(fuenteVista, /data-max-bytes="@Model\.MaxBytes"/);
    assert.match(fuenteVista, /data-puede-confirmar="@\(Model\.PuedeConfirmar/);
    assert.match(fuenteVista, /id="archivoDocumento"/);
    assert.match(fuenteVista, /id="tipoDocumento"/);
    assert.match(fuenteVista, /id="btnSubirDocumento"/);
    assert.match(fuenteVista, /id="tblDocumentos"/);
    assert.match(fuenteVista, /id="seccionBorrador"/);
    assert.match(fuenteVista, /id="btnConfirmarBorrador"/);
    assert.match(fuenteVista, /id="btnCancelarDocumento"/);
    assert.match(fuenteVista, /id="borradorPH"/);
    assert.match(fuenteVista, /id="borradorProductoTexto"/);
  });

  test('la vista y el JS no usan inline, on*, CDN, @Html.Raw, innerHTML, fetch ni .html()', () => {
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
    assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  test('el JS usa $.ajax, FormData, DataTables, helpers globales y escapeHtml', () => {
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Subir/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Listar/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Obtener/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Confirmar/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Cancelar/);
    assert.match(fuenteJs, /\/DocumentoExtraido\/Reintentar/);
    assert.match(fuenteJs, /processData:\s*false/);
    assert.match(fuenteJs, /contentType:\s*false/);
    assert.match(fuenteJs, /dataType:\s*'json'/);
    assert.match(fuenteJs, /DataTable/);
    assert.match(fuenteJs, /escapeHtml\(/);
    assert.match(fuenteJs, /mostrarConfirmacion\(/);
    assert.match(fuenteJs, /mostrarError\(/);
    assert.match(fuenteJs, /mostrarExito\(/);
    assert.match(fuenteJs, /mostrarLoading\(/);
    assert.match(fuenteJs, /cerrarAlertas\(/);
    assert.match(fuenteJs, /\.text\(/);
  });
});
