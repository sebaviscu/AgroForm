'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_VISTA = path.join(
  RAIZ_WEB,
  'Views',
  'Shared',
  'Components',
  'ActividadRapida',
  'Default.cshtml'
);
const RUTA_ACTIVIDAD_RAPIDA = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'actividadRapida.js');
const RUTA_ACTIVIDAD = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'actividad.js');

const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuenteActividadRapida = fs.readFileSync(RUTA_ACTIVIDAD_RAPIDA, 'utf8');
const fuenteActividad = fs.readFileSync(RUTA_ACTIVIDAD, 'utf8');

const CDN_REGEX = /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i;

function entre(texto, desde, hasta) {
  const inicio = texto.indexOf(desde);
  assert.ok(inicio >= 0, `No se encontró el marcador ${desde}`);
  const fin = texto.indexOf(hasta, inicio + desde.length);
  assert.ok(fin > inicio, `No se encontró el marcador ${hasta} después de ${desde}`);
  return texto.slice(inicio, fin);
}

function bloqueCaso(texto, numero) {
  const regex = new RegExp('case\\s+' + numero + '\\s*:[\\s\\S]*?break;');
  const match = regex.exec(texto);
  return match ? match[0] : '';
}

function crearEntornoActividadRapida() {
  function wrapper() {
    const w = {
      _isJQuery: true,
      length: 0,
      ready() { return w; },
      on() { return w; },
      off() { return w; },
      find() { return w; },
      filter() { return w; },
      each() { return w; },
      val() { return ''; },
      text() { return w; },
      html() { return w; },
      attr() { return w; },
      prop() { return w; },
      addClass() { return w; },
      removeClass() { return w; }
    };
    return w;
  }

  const documento = {
    getElementById() { return null; },
    querySelector() { return null; }
  };

  function fakeJQuery(selector) {
    if (selector === documento) {
      return {
        _isJQuery: true,
        ready() { return this; },
        on() { return this; }
      };
    }
    return wrapper();
  }
  fakeJQuery.ajax = function () {};
  fakeJQuery.each = function () {};

  const contexto = vm.createContext({
    window: { location: { search: '', reload() {} } },
    document: documento,
    $: fakeJQuery,
    jQuery: fakeJQuery,
    console,
    setTimeout,
    clearTimeout,
    setInterval,
    clearInterval
  });
  vm.runInContext(fuenteActividadRapida, contexto, { filename: RUTA_ACTIVIDAD_RAPIDA });
  return contexto;
}

function crearEntornoActividad() {
  const state = {
    readyCallbacks: [],
    triggers: [],
    timeouts: []
  };
  const elementos = {};

  function crearSelect(id, valores) {
    return {
      id,
      value: '',
      options: valores.map((valor) => ({ value: String(valor) }))
    };
  }

  function crearInput(id) {
    return { id, value: '' };
  }

  function wrapperPara(elemento) {
    return {
      _isJQuery: true,
      length: elemento ? 1 : 0,
      val(valor) {
        if (arguments.length === 0) return elemento ? elemento.value : '';
        if (elemento) {
          elemento.value = valor === null || valor === undefined ? '' : String(valor);
        }
        return this;
      },
      trigger(evento) {
        state.triggers.push({ id: elemento ? elemento.id : null, evento });
        return this;
      },
      on() { return this; },
      off() { return this; },
      prop() { return this; },
      addClass() { return this; },
      removeClass() { return this; },
      closest() { return wrapperPara(null); },
      find() { return wrapperPara(null); }
    };
  }

  const documento = {
    querySelector(selector) {
      const match = /^#camposEspecificos #(.+)$/.exec(selector);
      return match ? (elementos[match[1]] || null) : null;
    },
    getElementById(id) {
      return elementos[id] || null;
    },
    querySelectorAll() {
      return [];
    }
  };

  function fakeJQuery(argumento) {
    if (argumento === documento) {
      return {
        _isJQuery: true,
        ready(funcion) {
          state.readyCallbacks.push(funcion);
          return this;
        },
        on() { return this; }
      };
    }
    if (argumento && typeof argumento === 'object' && argumento.id) {
      return wrapperPara(argumento);
    }
    if (typeof argumento === 'string' && argumento.startsWith('#')) {
      return wrapperPara(elementos[argumento.slice(1)] || null);
    }
    return wrapperPara(null);
  }
  fakeJQuery.each = function () {};
  fakeJQuery.ajax = function () {};

  const contexto = vm.createContext({
    window: {},
    document: documento,
    $: fakeJQuery,
    jQuery: fakeJQuery,
    console,
    setTimeout(funcion) {
      state.timeouts.push(funcion);
      return state.timeouts.length;
    },
    clearTimeout() {},
    setInterval,
    clearInterval
  });
  vm.runInContext(fuenteActividad, contexto, { filename: RUTA_ACTIVIDAD });

  return {
    state,
    contexto,
    registrarStock(opciones = {}) {
      elementos.idProductoStock = crearSelect(
        'idProductoStock',
        opciones.productos || ['', '7', '9']
      );
      elementos.idDepositoStock = crearSelect(
        'idDepositoStock',
        opciones.depositos || ['', '3', '4']
      );
      elementos.cantidadProductoStock = crearInput('cantidadProductoStock');
      elementos.idCultivo = crearSelect('idCultivo', ['', '1']);
    },
    elemento(id) {
      return elementos[id];
    },
    ejecutarTimeouts() {
      let vueltas = 0;
      while (state.timeouts.length > 0 && vueltas < 20) {
        const pendiente = state.timeouts.shift();
        pendiente();
        vueltas += 1;
      }
    }
  };
}

describe('Consumo de stock en labores: vista Razor', () => {
  const plantillas = {
    Siembra: entre(fuenteVista, 'id="templateSiembra"', 'id="templateRiego"'),
    Fertilizado: entre(fuenteVista, 'id="templateFertilizado"', 'id="templatePulverizacion"'),
    Pulverizacion: entre(fuenteVista, 'id="templatePulverizacion"', 'id="templateOtrasLabores"')
  };

  for (const [nombre, plantilla] of Object.entries(plantillas)) {
    it(`${nombre}: incluye sección opcional con producto, depósito, cantidad e indicador`, () => {
      assert.ok(plantilla.includes('Consumo de stock (opcional)'));
      assert.ok(plantilla.includes('Sin consumo de stock'));
      assert.ok(plantilla.includes('Depósito predeterminado'));
      assert.match(plantilla, /id="idProductoStock"/);
      assert.match(plantilla, /id="idDepositoStock"/);
      assert.match(plantilla, /id="cantidadProductoStock"/);
      assert.match(plantilla, /type="number"[^>]*id="cantidadProductoStock"|id="cantidadProductoStock"[^>]*type="number"/);
      assert.match(plantilla, /min="0\.01"/);
      assert.match(plantilla, /step="0\.01"/);
      assert.match(plantilla, /id="stockIndicadorConsumo"/);
      assert.match(plantilla, /id="stockIndicadorBadge"/);
      assert.match(plantilla, /id="stockAdvertenciaConsumo"/);
      assert.match(plantilla, /name="IdProductoStock"/);
      assert.match(plantilla, /name="IdDepositoStock"/);
      assert.match(plantilla, /name="CantidadProductoStock"/);
    });
  }

  it('respeta CSP: sin nuevo <style>, scripts inline, on* inline, CDN ni Html.Raw', () => {
    const estilos = fuenteVista.match(/<style\b/gi) || [];
    assert.equal(estilos.length, 1, 'la vista debe conservar un único bloque <style> existente');
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, CDN_REGEX);
    assert.ok(
      fuenteVista.includes('<script src="~/js/views/actividadRapida.js" asp-append-version="true"></script>')
    );
  });
});

describe('Consumo de stock en actividadRapida.js', () => {
  const contexto = crearEntornoActividadRapida();

  it('carga catálogos con $.ajax, muestra indicador y advierte stock negativo sin bloquear', () => {
    assert.match(fuenteActividadRapida, /\$\.ajax\s*\(/);
    assert.match(fuenteActividadRapida, /escapeHtml\(/);
    assert.ok(fuenteActividadRapida.includes("'/Producto/GetActivos'"));
    assert.ok(fuenteActividadRapida.includes("'/Deposito/GetActivos'"));
    assert.ok(fuenteActividadRapida.includes("'/MovimientoStock/GetStock'"));
    assert.ok(fuenteActividadRapida.includes('Sin consumo de stock'));
    assert.ok(fuenteActividadRapida.includes('Depósito predeterminado'));
    assert.ok(fuenteActividadRapida.includes('Stock negativo'));
    assert.ok(fuenteActividadRapida.includes('El stock quedará negativo'));
    assert.doesNotMatch(fuenteActividadRapida, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteActividadRapida, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteActividadRapida, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteActividadRapida, CDN_REGEX);
  });

  it('excluye los selects de producto y depósito de Choices.js', () => {
    const inicio = fuenteActividadRapida.indexOf("$('.form-select', camposEspecificosContainer)");
    assert.ok(inicio >= 0);
    const bloque = fuenteActividadRapida.slice(inicio, inicio + 900);
    assert.match(bloque, /element\.id === 'idProductoStock'/);
    assert.match(bloque, /element\.id === 'idDepositoStock'/);
  });

  it('arma el payload de consumo y lo incluye en los casos 2, 4 y 3', () => {
    const inicio = fuenteActividadRapida.indexOf('function obtenerDatosEspecificos');
    const fin = fuenteActividadRapida.indexOf('function mostrarMensaje', inicio);
    const bloque = fuenteActividadRapida.slice(inicio, fin);
    for (const numero of [2, 4, 3]) {
      const caso = bloqueCaso(bloque, numero);
      assert.ok(caso, `falta el caso ${numero} en obtenerDatosEspecificos`);
      assert.match(caso, /IdProductoStock:\s*consumo\.IdProductoStock/);
      assert.match(caso, /CantidadProductoStock:\s*consumo\.CantidadProductoStock/);
      assert.match(caso, /IdDepositoStock:\s*consumo\.IdDepositoStock/);
    }

    assert.deepEqual(
      JSON.parse(JSON.stringify(contexto.construirConsumoStock('5', '10,5', '2'))),
      {
        valido: true,
        error: '',
        IdProductoStock: 5,
        CantidadProductoStock: 10.5,
        IdDepositoStock: 2
      }
    );
    assert.deepEqual(
      JSON.parse(JSON.stringify(contexto.construirConsumoStock('', '', ''))),
      {
        valido: true,
        error: '',
        IdProductoStock: null,
        CantidadProductoStock: null,
        IdDepositoStock: null
      }
    );
    const soloProducto = JSON.parse(JSON.stringify(contexto.construirConsumoStock('5', '2.5', '')));
    assert.equal(soloProducto.valido, true);
    assert.equal(soloProducto.CantidadProductoStock, 2.5);
    assert.equal(soloProducto.IdDepositoStock, null);
  });

  it('valida producto/cantidad en forma mutua y muestra error sin enviar', () => {
    const sinProductoConCantidad = JSON.parse(JSON.stringify(contexto.construirConsumoStock('', '10', '')));
    assert.equal(sinProductoConCantidad.valido, false);
    assert.match(sinProductoConCantidad.error, /producto/i);
    assert.equal(sinProductoConCantidad.IdProductoStock, null);
    assert.equal(sinProductoConCantidad.CantidadProductoStock, null);

    const productoSinCantidad = JSON.parse(JSON.stringify(contexto.construirConsumoStock('5', '', '')));
    assert.equal(productoSinCantidad.valido, false);
    assert.match(productoSinCantidad.error, /cantidad/i);

    const cantidadCero = JSON.parse(JSON.stringify(contexto.construirConsumoStock('5', '0', '')));
    assert.equal(cantidadCero.valido, false);

    const inicio = fuenteActividadRapida.indexOf('function validarCamposEspecificos');
    const fin = fuenteActividadRapida.indexOf("$('#modalActividadRapida').on('show.bs.modal'", inicio);
    const validacion = fuenteActividadRapida.slice(inicio, fin);
    assert.match(validacion, /construirConsumoStock\(/);
    assert.match(validacion, /mostrarMensaje\(errorMessage/);
    assert.doesNotMatch(validacion, /evaluarStockConsumo|dejaraNegativo|mostrarNegativo|stockActual/);
  });

  it('evalúa el stock actual y advierte si queda negativo, sin bloquear el guardado', () => {
    const normal = JSON.parse(JSON.stringify(contexto.evaluarStockConsumo(10, '2,5')));
    assert.equal(normal.stockActual, 10);
    assert.equal(normal.cantidad, 2.5);
    assert.equal(normal.stockResultante, 7.5);
    assert.equal(normal.mostrarNegativo, false);
    assert.equal(normal.etiquetaBadge, 'Stock actual');
    assert.equal(normal.mensajeAdvertencia, '');

    const quedaraNegativo = JSON.parse(JSON.stringify(contexto.evaluarStockConsumo(2, '5')));
    assert.equal(quedaraNegativo.dejaraNegativo, true);
    assert.equal(quedaraNegativo.mostrarNegativo, true);
    assert.equal(quedaraNegativo.etiquetaBadge, 'Stock negativo');
    assert.equal(quedaraNegativo.mensajeAdvertencia, 'El stock quedará negativo');
    assert.equal(quedaraNegativo.bloquea, false);

    const yaNegativo = JSON.parse(JSON.stringify(contexto.evaluarStockConsumo(-1, '')));
    assert.equal(yaNegativo.actualNegativo, true);
    assert.equal(yaNegativo.mostrarNegativo, true);
    assert.equal(yaNegativo.etiquetaBadge, 'Stock negativo');
    assert.equal(yaNegativo.mensajeAdvertencia, 'El stock actual es negativo');
    assert.equal(yaNegativo.bloquea, false);
  });

  it('extrae stock de GetStock por producto/depósito y formatea cantidades', () => {
    const filas = [
      { idProducto: 5, idDeposito: 2, cantidad: '10,5' },
      { idProducto: 5, idDeposito: 3, cantidad: 1 },
      { idProducto: 9, idDeposito: 2, cantidad: 99 }
    ];
    assert.equal(contexto.extraerStockConsumo(filas, '5', '2').cantidad, 10.5);
    assert.equal(contexto.extraerStockConsumo(filas, '5', '9').cantidad, 0);
    assert.equal(contexto.extraerStockConsumo(filas, '5', '').cantidad, 11.5);
    assert.equal(contexto.extraerStockConsumo([], '5', '2').encontrado, false);
    assert.equal(contexto.formatearCantidadConsumoStock(1234.5), '1.234,50');
    assert.equal(contexto.formatearCantidadConsumoStock(-2.5), '-2,50');
  });

  it('reconoce tipos con consumo y depósito predeterminado', () => {
    assert.equal(contexto.esTipoConConsumoStock('Siembra'), true);
    assert.equal(contexto.esTipoConConsumoStock('Fertilizado'), true);
    assert.equal(contexto.esTipoConConsumoStock('Pulverizacion'), true);
    assert.equal(contexto.esTipoConConsumoStock('Cosecha'), false);
    assert.equal(
      contexto.obtenerDepositoPredeterminadoId([
        { id: 4, esPredeterminado: false },
        { id: 3, esPredeterminado: true }
      ]),
      3
    );
    assert.equal(
      contexto.obtenerDepositoPredeterminadoId([{ id: 8, esPredeterminado: false }]),
      8
    );
    assert.equal(contexto.obtenerDepositoPredeterminadoId([]), null);
  });
});

describe('Consumo de stock en actividad.js (edición)', () => {
  it('preserva idProductoStock, idDepositoStock y cantidadProductoStock en casos 2, 4 y 3', () => {
    const inicio = fuenteActividad.indexOf('function cargarDatosEspecificosEditar');
    const fin = fuenteActividad.indexOf('function obtenerElementoConsumoStockEdicion', inicio);
    const bloque = fuenteActividad.slice(inicio, fin);
    for (const numero of [2, 4, 3]) {
      const caso = bloqueCaso(bloque, numero);
      assert.ok(caso, `falta el caso ${numero} en cargarDatosEspecificosEditar`);
      assert.match(caso, /cargarConsumoStockEditar\(datosEspecificos\)/);
    }

    const helperInicio = fuenteActividad.indexOf('function cargarConsumoStockEditar');
    const helperFin = fuenteActividad.indexOf('function setUnidadSelectorValue', helperInicio);
    const helper = fuenteActividad.slice(helperInicio, helperFin);
    assert.match(helper, /datosEspecificos\.idProductoStock/);
    assert.match(helper, /datosEspecificos\.idDepositoStock/);
    assert.match(helper, /datosEspecificos\.cantidadProductoStock/);
    assert.match(fuenteActividad, /\.trigger\('change'\)/);
  });

  for (const tipo of [2, 4, 3]) {
    it(`caso ${tipo}: setea los campos de consumo al abrir la edición y dispara el indicador`, () => {
      const entorno = crearEntornoActividad();
      entorno.registrarStock();
      entorno.contexto.cargarDatosEspecificosEditar(
        {
          idProductoStock: 7,
          idDepositoStock: 3,
          cantidadProductoStock: 12.5
        },
        tipo
      );

      assert.equal(entorno.elemento('idProductoStock').value, '7');
      assert.equal(entorno.elemento('idDepositoStock').value, '3');
      assert.equal(entorno.elemento('cantidadProductoStock').value, '12.5');
      assert.ok(
        entorno.state.triggers.some(
          (item) => item.id === 'idProductoStock' && item.evento === 'change'
        ),
        'debe disparar change en idProductoStock para actualizar el indicador de stock'
      );
      assert.equal(entorno.state.timeouts.length, 0);
    });
  }

  it('espera/retry si las opciones se cargan después y no envía null en edición', () => {
    const entorno = crearEntornoActividad();
    entorno.registrarStock({ productos: [''], depositos: [''] });
    entorno.contexto.cargarDatosEspecificosEditar(
      {
        idProductoStock: 7,
        idDepositoStock: 3,
        cantidadProductoStock: 4
      },
      4
    );

    assert.equal(entorno.elemento('idProductoStock').value, '');
    assert.equal(entorno.state.timeouts.length, 1);

    entorno.elemento('idProductoStock').options.push({ value: '7' });
    entorno.elemento('idDepositoStock').options.push({ value: '3' });
    entorno.ejecutarTimeouts();

    assert.equal(entorno.elemento('idProductoStock').value, '7');
    assert.equal(entorno.elemento('idDepositoStock').value, '3');
    assert.equal(entorno.elemento('cantidadProductoStock').value, '4');
    assert.ok(
      entorno.state.triggers.some(
        (item) => item.id === 'idProductoStock' && item.evento === 'change'
      )
    );
  });

  it('sin consumo en edición deja los campos vacíos', () => {
    const entorno = crearEntornoActividad();
    entorno.registrarStock();
    entorno.elemento('idProductoStock').value = '7';
    entorno.elemento('idDepositoStock').value = '3';
    entorno.elemento('cantidadProductoStock').value = '9';

    entorno.contexto.cargarDatosEspecificosEditar(
      {
        idProductoStock: null,
        idDepositoStock: null,
        cantidadProductoStock: null
      },
      2
    );

    assert.equal(entorno.elemento('idProductoStock').value, '');
    assert.equal(entorno.elemento('idDepositoStock').value, '');
    assert.equal(entorno.elemento('cantidadProductoStock').value, '');
  });

  it('no usa fetch, innerHTML, on* inline ni CDN', () => {
    assert.doesNotMatch(fuenteActividad, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteActividad, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteActividad, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteActividad, CDN_REGEX);
  });
});
