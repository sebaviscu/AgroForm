'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_DARK_THEME = path.join(RAIZ_WEB, 'wwwroot', 'js', 'dark-theme.js');
const RUTA_THEME_INIT = path.join(RAIZ_WEB, 'wwwroot', 'js', 'theme-init.js');
const RUTA_LAYOUT = path.join(RAIZ_WEB, 'Views', 'Shared', '_Layout.cshtml');
const RUTA_ADMIN_VISTA = path.join(RAIZ_WEB, 'Views', 'Administrador', 'Index.cshtml');

const fuenteDarkTheme = fs.readFileSync(RUTA_DARK_THEME, 'utf8');
const fuenteThemeInit = fs.readFileSync(RUTA_THEME_INIT, 'utf8');
const fuenteLayout = fs.readFileSync(RUTA_LAYOUT, 'utf8');
const fuenteAdminVista = fs.readFileSync(RUTA_ADMIN_VISTA, 'utf8');

function crearAlmacenamiento(inicial = {}) {
  const datos = new Map(Object.entries(inicial));
  return {
    datos,
    getItem(clave) {
      return datos.has(clave) ? datos.get(clave) : null;
    },
    setItem(clave, valor) {
      datos.set(clave, String(valor));
    },
    removeItem(clave) {
      datos.delete(clave);
    }
  };
}

function crearElementoTema() {
  return {
    atributos: {},
    checked: false,
    listeners: {},
    setAttribute(nombre, valor) {
      this.atributos[nombre] = String(valor);
    },
    removeAttribute(nombre) {
      delete this.atributos[nombre];
    },
    addEventListener(tipo, fn) {
      this.listeners[tipo] = fn;
    }
  };
}

function crearEntornoDarkTheme(opciones = {}) {
  const state = {
    storage: crearAlmacenamiento(
      opciones.guardado === undefined ? {} : { theme: opciones.guardado }
    ),
    body: crearElementoTema(),
    documentElement: crearElementoTema(),
    documentoListeners: {},
    ventanaListeners: {},
    eventos: [],
    switches: {},
    drawn: 0,
    tablesOpts: null,
    iteratorName: null,
    chartsDefaults: null
  };

  const switchesConfig = opciones.switches || {};
  state.switches.themeSwitchUser = switchesConfig.themeSwitchUser
    ? crearElementoTema()
    : null;
  state.switches.themeSwitch = switchesConfig.themeSwitch
    ? crearElementoTema()
    : null;

  class CustomEventFake {
    constructor(type, init) {
      this.type = type;
      this.detail = init ? init.detail : undefined;
    }
  }

  const tablaFake = { draw() { state.drawn += 1; } };
  function $(arg) {
    return { length: 0 };
  }
  $.fn = {};
  if (opciones.conDataTables) {
    $.fn.DataTable = function () {};
    $.fn.dataTable = {
      tables(opts) {
        state.tablesOpts = opts;
        return {
          iterator(nombre, fn) {
            state.iteratorName = nombre;
            fn.call(tablaFake);
          }
        };
      }
    };
  }

  const contexto = {
    localStorage: state.storage,
    document: {
      body: state.body,
      documentElement: state.documentElement,
      readyState: opciones.readyState || 'complete',
      addEventListener(tipo, fn) {
        state.documentoListeners[tipo] = fn;
      },
      dispatchEvent(evento) {
        state.eventos.push(evento);
      },
      getElementById(id) {
        return state.switches[id] || null;
      }
    },
    CustomEvent: CustomEventFake,
    console: { log() {}, error() {} },
    $,
    window: null,
    addEventListener(tipo, fn) {
      state.ventanaListeners[tipo] = fn;
    }
  };
  contexto.window = contexto;

  if (opciones.chart) {
    contexto.Chart = opciones.chart;
  }

  vm.runInContext(fuenteDarkTheme, vm.createContext(contexto), {
    filename: RUTA_DARK_THEME
  });

  return {
    contexto,
    state,
    theme: contexto.DarkTheme
  };
}

function crearEntornoThemeInit(guardado) {
  const state = {
    documentElement: crearElementoTema()
  };
  const contexto = {
    localStorage: crearAlmacenamiento(guardado === undefined ? {} : { theme: guardado }),
    document: { documentElement: state.documentElement }
  };
  vm.runInContext(fuenteThemeInit, vm.createContext(contexto), {
    filename: RUTA_THEME_INIT
  });
  return state;
}

describe('theme-init.js: evita parpadeo de tema', () => {
  it('aplica data-theme="dark" en documentElement solo cuando el tema guardado es dark', () => {
    const oscuro = crearEntornoThemeInit('dark');
    assert.equal(oscuro.documentElement.atributos['data-theme'], 'dark');

    const claro = crearEntornoThemeInit('light');
    assert.deepEqual(claro.documentElement.atributos, {});

    const sinGuardado = crearEntornoThemeInit(undefined);
    assert.deepEqual(sinGuardado.documentElement.atributos, {});
  });
});

describe('dark-theme.js: API DarkTheme', () => {
  it('init con tema oscuro aplica atributos, persiste, notifica y marca el switch', () => {
    const env = crearEntornoDarkTheme({ guardado: 'dark', switches: { themeSwitchUser: true } });
    assert.equal(env.state.documentElement.atributos['data-theme'], 'dark');
    assert.equal(env.state.body.atributos['data-theme'], 'dark');
    assert.equal(env.state.storage.getItem('theme'), 'dark');
    assert.equal(env.theme.getTheme(), 'dark');
    assert.equal(env.state.switches.themeSwitchUser.checked, true);

    const evento = env.state.eventos.at(-1);
    assert.equal(evento.type, 'themeChanged');
    assert.equal(evento.detail.theme, 'dark');
  });

  it('sin tema guardado inicializa en claro y limpia data-theme del body', () => {
    const env = crearEntornoDarkTheme({});
    assert.equal(env.theme.getTheme(), 'light');
    assert.equal(env.state.body.atributos['data-theme'], undefined);
    assert.equal(env.state.storage.getItem('theme'), 'light');
    assert.equal(env.state.documentElement.atributos['data-theme'], undefined);
    const evento = env.state.eventos.at(-1);
    assert.equal(evento.type, 'themeChanged');
    assert.equal(evento.detail.theme, 'light');
  });

  it('toggleTheme alterna dark/light y setTheme actúa como alias de applyTheme', () => {
    const env = crearEntornoDarkTheme({ guardado: 'light' });
    env.theme.toggleTheme();
    assert.equal(env.theme.getTheme(), 'dark');
    assert.equal(env.state.body.atributos['data-theme'], 'dark');
    assert.equal(env.state.storage.getItem('theme'), 'dark');

    env.theme.toggleTheme();
    assert.equal(env.theme.getTheme(), 'light');
    assert.equal(env.state.body.atributos['data-theme'], undefined);
    assert.equal(env.state.storage.getItem('theme'), 'light');

    env.theme.setTheme('dark');
    assert.equal(env.theme.getTheme(), 'dark');
    assert.equal(env.state.body.atributos['data-theme'], 'dark');
    assert.equal(env.state.eventos.length, 4);
  });

  it('applyChartDefaults actualiza Chart.defaults y no falla si Chart no existe', () => {
    const chart = { defaults: { color: null, borderColor: null } };
    const env = crearEntornoDarkTheme({ guardado: 'dark', chart });
    assert.equal(chart.defaults.color, '#adb5bd');
    assert.equal(chart.defaults.borderColor, 'rgba(255,255,255,0.08)');

    env.theme.applyTheme('light');
    assert.equal(chart.defaults.color, '#666');
    assert.equal(chart.defaults.borderColor, 'rgba(0,0,0,0.1)');

    const sinChart = crearEntornoDarkTheme({ guardado: 'dark' });
    assert.doesNotThrow(() => sinChart.theme.applyTheme('dark'));
  });

  it('refreshDataTables redibuja las tablas con API y es seguro sin DataTable', () => {
    const env = crearEntornoDarkTheme({ conDataTables: true });
    env.theme.refreshDataTables();
    assert.equal(env.state.drawn, 1);
    assert.equal(env.state.tablesOpts.api, true);
    assert.equal(env.state.iteratorName, 'table');

    const sinTablas = crearEntornoDarkTheme({});
    assert.doesNotThrow(() => sinTablas.theme.refreshDataTables());
  });

  it('los switches de usuario y admin cambian tema y refrescan tablas', () => {
    const env = crearEntornoDarkTheme({
      guardado: 'light',
      switches: { themeSwitchUser: true, themeSwitch: true },
      conDataTables: true
    });

    const userSwitch = env.state.switches.themeSwitchUser;
    userSwitch.checked = true;
    userSwitch.listeners.change.call(userSwitch);
    assert.equal(env.theme.getTheme(), 'dark');
    assert.equal(env.state.storage.getItem('theme'), 'dark');
    assert.equal(env.state.drawn, 1);

    const adminSwitch = env.state.switches.themeSwitch;
    adminSwitch.checked = false;
    adminSwitch.listeners.change.call(adminSwitch);
    assert.equal(env.theme.getTheme(), 'light');
    assert.equal(env.state.drawn, 2);
  });

  it('sincroniza el tema entre pestañas con el evento storage e ignora cambios ajenos', () => {
    const env = crearEntornoDarkTheme({ guardado: 'light' });
    const listener = env.state.ventanaListeners.storage;
    assert.equal(typeof listener, 'function');

    listener({ key: 'otra', newValue: 'dark' });
    assert.equal(env.theme.getTheme(), 'light');

    listener({ key: 'theme', newValue: 'dark' });
    assert.equal(env.theme.getTheme(), 'dark');
    assert.equal(env.state.body.atributos['data-theme'], 'dark');

    const eventosAntes = env.state.eventos.length;
    listener({ key: 'theme', newValue: 'dark' });
    assert.equal(env.state.eventos.length, eventosAntes, 'no reaplica si no cambió');

    listener({ key: 'theme', newValue: null });
    assert.equal(env.theme.getTheme(), 'light');
    assert.equal(env.state.body.atributos['data-theme'], undefined);
  });

  it('con readyState loading espera DOMContentLoaded para inicializar switches', () => {
    const env = crearEntornoDarkTheme({
      guardado: 'dark',
      readyState: 'loading',
      switches: { themeSwitchUser: true }
    });
    assert.equal(env.state.switches.themeSwitchUser.checked, false);
    assert.equal(typeof env.state.documentoListeners.DOMContentLoaded, 'function');

    env.state.documentoListeners.DOMContentLoaded();
    assert.equal(env.state.switches.themeSwitchUser.checked, true);
    assert.equal(env.theme.getTheme(), 'dark');
  });
});

describe('Scripts globales de tema: contrato CSP y layout', () => {
  it('theme-init.js y dark-theme.js no usan fetch, innerHTML, CDN ni eval', () => {
    for (const [nombre, fuente] of [
      ['theme-init.js', fuenteThemeInit],
      ['dark-theme.js', fuenteDarkTheme]
    ]) {
      assert.doesNotMatch(fuente, /\bfetch\s*\(/, `${nombre} usa fetch`);
      assert.doesNotMatch(fuente, /\binnerHTML\b/, `${nombre} usa innerHTML`);
      assert.doesNotMatch(fuente, /\beval\s*\(/, `${nombre} usa eval`);
      assert.doesNotMatch(
        fuente,
        /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
        `${nombre} referencia CDN`
      );
      assert.doesNotMatch(fuente, /console\.log\s*\(/, `${nombre} loguea datos`);
    }
  });

  it('_Layout carga theme-init antes del body y dark-theme después de site.js, sin scripts inline', () => {
    const posInit = fuenteLayout.indexOf('<script src="~/js/theme-init.js" asp-append-version="true"></script>');
    const posBody = fuenteLayout.indexOf('<body');
    const posSite = fuenteLayout.indexOf('<script src="~/js/site.js" asp-append-version="true"></script>');
    const posDark = fuenteLayout.indexOf('<script src="~/js/dark-theme.js" asp-append-version="true"></script>');

    assert.ok(posInit > -1, 'falta theme-init.js en _Layout');
    assert.ok(posDark > -1, 'falta dark-theme.js en _Layout');
    assert.ok(posInit < posBody, 'theme-init.js debe cargarse antes del body');
    assert.ok(posSite > -1 && posDark > posSite, 'dark-theme.js debe cargarse después de site.js');
    assert.match(fuenteLayout, /href="~\/css\/dark-theme\.css"/);
    assert.match(fuenteLayout, /id="themeSwitchUser"/);
    assert.doesNotMatch(fuenteLayout, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteLayout, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteLayout, /@Html\.Raw/);
  });

  it('la vista Administrador (Layout=null) carga dark-theme.js y su switch sin CDN ni inline', () => {
    assert.match(fuenteAdminVista, /<script src="~\/js\/dark-theme\.js" asp-append-version="true"><\/script>/);
    assert.match(fuenteAdminVista, /id="themeSwitch"/);
    assert.match(fuenteAdminVista, /href="~\/css\/dark-theme\.css"/);
    assert.doesNotMatch(fuenteAdminVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteAdminVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteAdminVista, /@Html\.Raw/);
    assert.doesNotMatch(
      fuenteAdminVista,
      /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});
