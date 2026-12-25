'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'reporteCampos.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Reporte', 'Campo.cshtml');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const MENSAJE = 'Las capas satelitales no están disponibles en tu plan actual. Actualizá tu plan para acceder.';

function crearEstadoElemento(id, attrs = {}, clases = []) {
  return {
    _estado: true,
    id,
    attrs: { ...attrs },
    props: { disabled: false },
    clases: new Set(clases),
    texto: '',
    html: '',
    handlers: {},
    hijos: []
  };
}

function crearWrapper(estado) {
  const wrapper = {
    _estado: estado,
    attr(nombre, valor) {
      if (arguments.length === 1) return estado.attrs[nombre];
      estado.attrs[nombre] = valor;
      return wrapper;
    },
    prop(nombre, valor) {
      if (arguments.length === 1) return estado.props[nombre];
      estado.props[nombre] = valor;
      return wrapper;
    },
    addClass(clases) {
      for (const c of String(clases || '').split(/\s+/).filter(Boolean)) estado.clases.add(c);
      return wrapper;
    },
    removeClass(clases) {
      for (const c of String(clases || '').split(/\s+/).filter(Boolean)) estado.clases.delete(c);
      return wrapper;
    },
    hasClass(clase) {
      return estado.clases.has(clase);
    },
    text(valor) {
      if (arguments.length === 0) return estado.texto;
      estado.texto = String(valor);
      return wrapper;
    },
    html(valor) {
      if (arguments.length === 0) return estado.html;
      estado.html = String(valor);
      return wrapper;
    },
    empty() {
      estado.texto = '';
      estado.html = '';
      estado.hijos = [];
      return wrapper;
    },
    append() { return wrapper; },
    show() { return wrapper; },
    hide() { return wrapper; },
    val(valor) {
      if (arguments.length === 0) return estado.props.value || '';
      estado.props.value = valor;
      return wrapper;
    },
    find() { return wrapper; },
    trigger() { return wrapper; },
    on(evento, selectorOFn, fnPosible) {
      const fn = typeof selectorOFn === 'function' ? selectorOFn : fnPosible;
      estado.handlers[evento] = fn;
      return wrapper;
    },
    off(evento) {
      if (evento) delete estado.handlers[evento];
      return wrapper;
    },
    ready() { return wrapper; }
  };
  return wrapper;
}

function crearEntornoReporte(opciones = {}) {
  const state = {
    ready: [],
    timers: [],
    ajax: []
  };
  const elementos = new Map();
  function elemento(id, attrs, clases) {
    const key = id.startsWith('#') ? id : '#' + id;
    if (!elementos.has(key)) {
      elementos.set(key, crearEstadoElemento(key, attrs || {}, clases || []));
    }
    return elementos.get(key);
  }

  const attrsMapa = opciones.attrsMapa !== undefined ? opciones.attrsMapa : {};
  elemento('reportMapContainer', attrsMapa);
  elemento('reporteSateliteControles');
  elemento('btnToggleNDVI', {}, opciones.clasesNdvi || []);
  elemento('btnToggleNDWI');
  elemento('reporteSateliteAviso', {}, ['d-none']);
  elemento('reportContent', opciones.attrsReportContent || {});
  elemento('reportData', opciones.attrsReportData || {});
  elemento('resumenEjecutivoContent');

  const documento = {
    getElementById(id) {
      return elementos.get('#' + id) || null;
    },
    querySelectorAll: () => [],
    querySelector: () => null,
    body: {}
  };

  function $(arg) {
    if (arg === documento) {
      return {
        ready(fn) { state.ready.push(fn); return this; },
        on() { return this; }
      };
    }
    if (typeof arg === 'function') {
      return { ready(fn) { state.ready.push(fn); return this; } };
    }
    if (arg && arg._estado === true) return crearWrapper(arg);
    if (arg && arg._estado && arg._estado._estado === true) return crearWrapper(arg._estado);
    if (typeof arg === 'string') {
      if (arg.startsWith('#')) {
        return crearWrapper(elemento(arg.slice(1)));
      }
      return crearWrapper(crearEstadoElemento(arg));
    }
    return crearWrapper(crearEstadoElemento('#otro'));
  }
  $.ajax = function (op) { state.ajax.push(op); return {}; };
  $.each = function (lista, fn) {
    if (Array.isArray(lista)) lista.forEach((valor, indice) => fn(indice, valor));
    return lista;
  };

  const tileLayers = [];
  const maps = [];
  const controls = [];
  const markers = [];
  const L = {
    map(elementoMapa, opcionesMapa) {
      const map = {
        elemento: elementoMapa,
        opciones: opcionesMapa,
        capas: [],
        removed: false,
        setView(centro, zoom) { this.centro = centro; this.zoom = zoom; return this; },
        remove() { this.removed = true; },
        addLayer(layer) {
          if (this.capas.indexOf(layer) === -1) this.capas.push(layer);
          return this;
        },
        removeLayer(layer) {
          this.capas = this.capas.filter((l) => l !== layer);
          return this;
        },
        fitBounds() { return this; }
      };
      maps.push(map);
      return map;
    },
    tileLayer(url, opcionesLayer) {
      const layer = {
        url,
        opciones: opcionesLayer,
        addTo(map) {
          if (map && typeof map.addLayer === 'function') map.addLayer(layer);
          return layer;
        }
      };
      tileLayers.push(layer);
      return layer;
    },
    control: {
      layers(baseMaps, overlays, opcionesControl) {
        const control = {
          baseMaps,
          overlays,
          opciones: opcionesControl,
          addTo(map) {
            map.controlCapas = control;
            return control;
          }
        };
        controls.push(control);
        return control;
      }
    },
    polygon(coords, opcionesPoligono) {
      return {
        coords,
        opciones: opcionesPoligono,
        addTo() {
          return { getBounds() { return {}; } };
        }
      };
    },
    marker(latlng) {
      const marker = {
        latlng,
        addTo() {
          return { bindPopup() { return this; } };
        }
      };
      markers.push(marker);
      return marker;
    }
  };

  const contexto = vm.createContext({
    window: { location: { search: '' } },
    document: documento,
    $,
    jQuery: $,
    L,
    console,
    URLSearchParams,
    Promise,
    JSON,
    Math,
    Date,
    Number,
    String,
    Array,
    Object,
    setTimeout(fn) { state.timers.push(fn); return state.timers.length; },
    clearTimeout() {},
    setInterval() { return 0; },
    clearInterval() {},
    escapeHtml: (valor) => String(valor === null || valor === undefined ? '' : valor)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;')
      .replace(/`/g, '&#96;'),
    Chart: function () {}
  });
  vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

  return {
    state,
    contexto,
    documento,
    elementos,
    tileLayers,
    maps,
    controls,
    markers,
    estado(selector) {
      return elementos.get(selector);
    },
    ejecutarTimers() {
      while (state.timers.length) {
        const fn = state.timers.shift();
        fn();
      }
    }
  };
}

function reporteBase(overrides = {}) {
  return {
    campo: 'Campo Sur',
    latitud: -34.1,
    longitud: -64.2,
    coordenadasPoligono: '[]',
    superficieHa: 100,
    cultivos: [],
    ...overrides
  };
}

function capasSatelite(entorno) {
  return entorno.tileLayers.filter((l) => String(l.url).indexOf('/satelite/tiles/') === 0);
}

describe('reporteCampos.js: gating de capas satelitales por plan', () => {
  it('con data-permite-satelite="true" crea NDVI/NDWI, activa NDVI y registra botones', () => {
    const entorno = crearEntornoReporte({ attrsMapa: { 'data-permite-satelite': 'true' } });
    entorno.estado('#btnToggleNDVI').clases.add('active');

    entorno.contexto.renderizarMapa(reporteBase());

    const satelite = capasSatelite(entorno);
    assert.equal(satelite.length, 2);
    assert.match(satelite[0].url, /indice=NDVI/);
    assert.match(satelite[1].url, /indice=NDWI/);
    const map = entorno.maps[0];
    assert.equal(map.capas.includes(satelite[0]), true);
    assert.equal(map.capas.includes(satelite[1]), false);
    assert.equal(entorno.controls.length, 1);
    assert.equal(entorno.markers.length, 1);

    const controles = entorno.estado('#reporteSateliteControles');
    const btnNdvi = entorno.estado('#btnToggleNDVI');
    const btnNdwi = entorno.estado('#btnToggleNDWI');
    const aviso = entorno.estado('#reporteSateliteAviso');
    assert.equal(controles.clases.has('d-none'), false);
    assert.equal(btnNdvi.props.disabled, false);
    assert.equal(btnNdwi.props.disabled, false);
    assert.equal(btnNdvi.clases.has('active'), true);
    assert.equal(aviso.clases.has('d-none'), true);
    assert.equal(typeof btnNdvi.handlers.click, 'function');
    assert.equal(typeof btnNdwi.handlers.click, 'function');

    // Toggle NDWI: agrega NDWI, quita NDVI y alterna clases active.
    btnNdwi.props.disabled = false;
    btnNdwi.handlers.click.call(crearWrapper(btnNdwi));
    const ndwi = satelite[1];
    const ndvi = satelite[0];
    assert.equal(map.capas.includes(ndwi), true);
    assert.equal(map.capas.includes(ndvi), false);
    assert.equal(btnNdwi.clases.has('active'), true);
    assert.equal(btnNdvi.clases.has('active'), false);
  });

  it('con "false", ausente o inválido falla cerrado: sin capas NDVI/NDWI, controles ocultos y aviso', () => {
    const variantes = [
      { 'data-permite-satelite': 'false' },
      {},
      { 'data-permite-satelite': '1' },
      { 'data-permite-satelite': 'TRUE' },
      { 'data-permite-satelite': '' },
      { 'data-permite-satelite': 'true ' }
    ];
    for (const attrsMapa of variantes) {
      const entorno = crearEntornoReporte({ attrsMapa });
      entorno.contexto.renderizarMapa(reporteBase());
      const etiqueta = JSON.stringify(attrsMapa);

      assert.equal(capasSatelite(entorno).length, 0, etiqueta);
      assert.equal(entorno.tileLayers.length, 2, etiqueta);
      const map = entorno.maps[0];
      assert.equal(map.opciones !== undefined, true, etiqueta);
      assert.equal(map.capas.length, 1, etiqueta);
      assert.match(map.capas[0].url, /openstreetmap/, etiqueta);
      assert.equal(entorno.controls.length, 1, etiqueta);
      assert.equal(entorno.markers.length, 1, etiqueta);

      const controles = entorno.estado('#reporteSateliteControles');
      const btnNdvi = entorno.estado('#btnToggleNDVI');
      const btnNdwi = entorno.estado('#btnToggleNDWI');
      const aviso = entorno.estado('#reporteSateliteAviso');
      assert.equal(controles.clases.has('d-none'), true, etiqueta);
      assert.equal(btnNdvi.props.disabled, true, etiqueta);
      assert.equal(btnNdwi.props.disabled, true, etiqueta);
      assert.equal(btnNdvi.clases.has('d-none'), true, etiqueta);
      assert.equal(btnNdwi.clases.has('d-none'), true, etiqueta);
      assert.equal(btnNdvi.clases.has('active'), false, etiqueta);
      assert.equal(btnNdvi.handlers.click, undefined, etiqueta);
      assert.equal(btnNdwi.handlers.click, undefined, etiqueta);
      assert.equal(aviso.clases.has('d-none'), false, etiqueta);
      assert.equal(aviso.texto, MENSAJE, etiqueta);
      assert.equal(aviso.html, '', etiqueta);
    }
  });

  it('un atributo explícito false en el mapa no se habilita por un true en el contenedor raíz', () => {
    const entorno = crearEntornoReporte({
      attrsMapa: { 'data-permite-satelite': 'false' },
      attrsReportContent: { 'data-permite-satelite': 'true' }
    });
    entorno.contexto.renderizarMapa(reporteBase());
    assert.equal(capasSatelite(entorno).length, 0);
    assert.equal(entorno.estado('#btnToggleNDVI').props.disabled, true);
    assert.equal(entorno.estado('#reporteSateliteAviso').texto, MENSAJE);
  });

  it('renderizarResumenEjecutivo propaga el permiso de la vista al contenedor y controles', () => {
    const permitido = crearEntornoReporte({
      attrsReportContent: { 'data-permite-satelite': 'true' }
    });
    vm.runInContext('reporteData = { nombreCampaniaSeleccionada: "2026/27", esCampaniaActual: true };', permitido.contexto);
    permitido.contexto.renderizarResumenEjecutivo(reporteBase());
    const htmlPermitido = permitido.estado('#resumenEjecutivoContent').html;
    assert.match(htmlPermitido, /id="reportMapContainer"[^>]*data-permite-satelite="true"/);
    assert.match(htmlPermitido, /id="btnToggleNDVI"[^>]*class="btn btn-outline-success active"/);
    assert.doesNotMatch(htmlPermitido, /id="btnToggleNDVI"[^>]*disabled/);
    assert.equal(permitido.estado('#reporteSateliteAviso').clases.has('d-none'), true);

    const denegado = crearEntornoReporte({
      attrsReportContent: { 'data-permite-satelite': 'false' }
    });
    vm.runInContext('reporteData = { nombreCampaniaSeleccionada: "2026/27", esCampaniaActual: true };', denegado.contexto);
    denegado.contexto.renderizarResumenEjecutivo(reporteBase());
    const htmlDenegado = denegado.estado('#resumenEjecutivoContent').html;
    assert.match(htmlDenegado, /id="reportMapContainer"[^>]*data-permite-satelite="false"/);
    assert.match(htmlDenegado, /class="btn-group btn-group-sm d-none"[^>]*id="reporteSateliteControles"/);
    assert.match(htmlDenegado, /id="btnToggleNDVI"[^>]*disabled/);
    assert.equal(denegado.estado('#reporteSateliteAviso').clases.has('d-none'), false);
    assert.equal(denegado.estado('#reporteSateliteAviso').texto, MENSAJE);
    assert.equal(denegado.estado('#reporteSateliteAviso').html, '');

    // Al ejecutarse el timer tampoco se crean capas satelitales.
    denegado.ejecutarTimers();
    assert.equal(capasSatelite(denegado).length, 0);
    assert.equal(denegado.maps.length, 1);
  });

  it('sin atributo en ninguno de los contenedores falla cerrado', () => {
    const entorno = crearEntornoReporte();
    entorno.contexto.renderizarMapa(reporteBase());
    assert.equal(capasSatelite(entorno).length, 0);
    assert.equal(entorno.estado('#btnToggleNDVI').props.disabled, true);
    assert.equal(entorno.estado('#reporteSateliteAviso').texto, MENSAJE);
    assert.equal(entorno.maps.length, 1);
  });

  it('tolera ausencia del contenedor de mapa sin romper', () => {
    const entorno = crearEntornoReporte();
    const documento = entorno.documento;
    documento.getElementById = () => null;
    assert.doesNotThrow(() => entorno.contexto.renderizarMapa(reporteBase()));
    assert.equal(entorno.maps.length, 0);
  });

  it('helpers puros de permiso son estrictos y fail-closed', () => {
    const entorno = crearEntornoReporte();
    assert.equal(entorno.contexto.parsearBooleanoEstricto('true'), true);
    assert.equal(entorno.contexto.parsearBooleanoEstricto(true), true);
    for (const valor of ['false', 'TRUE', '1', '', ' true ', null, undefined, 1, true.toString().toUpperCase()]) {
      if (valor === 'true') continue;
      assert.equal(entorno.contexto.parsearBooleanoEstricto(valor), false, String(valor));
    }
    assert.equal(entorno.contexto.satelitePermitido({ attr: () => 'true' }), true);
    assert.equal(entorno.contexto.satelitePermitido({ attr: () => 'false' }), false);
    assert.equal(entorno.contexto.satelitePermitido({ getAttribute: () => 'true' }), true);
    assert.equal(entorno.contexto.satelitePermitido(null), false);
    assert.equal(entorno.contexto.satelitePermitido({}), false);
  });
});

describe('guardas estáticas de la vista y script de satélite', () => {
  test('la vista pasa ViewBag.PermiteSatelite por data-* y mantiene CSP/scripts versionados', () => {
    assert.match(
      fuenteVista,
      /data-permite-satelite="@\(ViewBag\.PermiteSatelite == true \? "true" : "false"\)"/
    );
    assert.match(fuenteVista, /id="reporteSateliteAviso"/);
    assert.match(fuenteVista, /src="~\/js\/views\/reporteCampos\.js"\s+asp-append-version="true"/);
    assert.doesNotMatch(fuenteVista, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
  });

  test('el script usa data-permite-satelite, fail-closed y .text() para el aviso sin fetch', () => {
    assert.match(fuenteJs, /data-permite-satelite/);
    assert.match(fuenteJs, /parsearBooleanoEstricto/);
    assert.match(fuenteJs, /satelitePermitido/);
    assert.match(fuenteJs, /permisoSateliteMapa/);
    assert.match(fuenteJs, /MENSAJE_SATELITE_NO_DISPONIBLE/);
    assert.match(fuenteJs, /\.text\(MENSAJE_SATELITE_NO_DISPONIBLE\)/);
    assert.match(fuenteJs, /if \(permiteSatelite\) \{/);
    const bloqueAviso = fuenteJs.slice(
      fuenteJs.indexOf('function mostrarAvisoSateliteNoDisponible'),
      fuenteJs.indexOf('function actualizarControlesSatelite')
    );
    assert.doesNotMatch(bloqueAviso, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(
      fuenteJs,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});
