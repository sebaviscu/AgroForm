import { expect, test } from '@playwright/test';
import * as path from 'node:path';

// Tests autocontenidos de la lógica pura de avisos de lluvia: no dependen de
// que la app esté corriendo ni de credenciales. El HTML mínimo se carga con
// page.setContent y el script se inyecta desde el repositorio.
const RAIZ_REPO = path.resolve(__dirname, '..', '..');
const RUTA_CORE = path.join(
  RAIZ_REPO,
  'AgroForm.Web',
  'wwwroot',
  'js',
  'notificaciones-core.js'
);
const RUTA_NOTIFICACIONES = path.join(
  RAIZ_REPO,
  'AgroForm.Web',
  'wwwroot',
  'js',
  'notificaciones.js'
);

const HTML_NOTIFICACIONES = `<!doctype html>
<html lang="es">
<head><meta charset="utf-8"><title>Avisos de lluvia</title></head>
<body>
  <button id="btnNotificaciones" type="button"></button>
  <span id="notificacionesBadge" class="d-none"></span>
  <div id="listaNotificaciones"></div>
  <div id="modalAvisoLluvia">
    <h5 id="modalAvisoLluviaLabel"></h5>
    <p id="avisoLluviaMensaje"></p>
    <table><tbody id="tblAvisoLluviaBody"></tbody></table>
    <button id="btnConfirmarAvisoLluvia" type="button"><span>Confirmar</span></button>
  </div>
</body>
</html>`;

// Stub mínimo de jQuery, Bootstrap Modal y helpers de site.js para ejercitar
// notificaciones.js sobre el DOM real de Chromium sin levantar la app.
const STUB_JQUERY_BOOTSTRAP = `
(function () {
  window.__calls = [];
  window.__errores = [];
  window.__exitos = [];
  window.__confirmaciones = [];
  window.__respuestaAjax = function (opciones) {
    if (opciones.url === '/Notificacion/GetPendientes') {
      return { ok: { success: true, listObject: [] } };
    }
    if (opciones.url === '/Notificacion/GetAvisoLluvia/5') {
      return {
        ok: {
          success: true,
          object: {
            id: 5,
            idNotificacion: 77,
            fechaReferencia: '2026-01-15',
            mensaje: '<b>Lluvia</b>',
            items: [
              {
                campoNombre: 'Campo 1',
                fecha: '2026-01-14',
                idRegistroClima: 11,
                milimetros: '2.34',
                huboGranizo: false
              }
            ]
          }
        }
      };
    }
    if (opciones.url === '/Notificacion/ConfirmarLluvia') {
      return { ok: { success: true, message: 'Lluvia confirmada' } };
    }
    return { ok: { success: false } };
  };
  window.mostrarError = function (mensaje) { window.__errores.push(mensaje); };
  window.mostrarExito = function (mensaje) { window.__exitos.push(mensaje); };
  window.mostrarConfirmacion = function (mensaje, titulo) {
    window.__confirmaciones.push({ mensaje: mensaje, titulo: titulo });
    return Promise.resolve({ isConfirmed: true });
  };
  window.setInterval = function (funcion, milisegundos) {
    window.__intervalo = { funcion: funcion, milisegundos: milisegundos };
    return 1;
  };
  window.bootstrap = {
    Modal: {
      getOrCreateInstance: function (elemento) {
        if (!elemento.__modal) {
          elemento.__modal = {
            show: function () {
              elemento.setAttribute('data-abierto', 'true');
            },
            hide: function () {
              elemento.dispatchEvent(new Event('hide.bs.modal'));
              elemento.setAttribute('data-abierto', 'false');
              elemento.dispatchEvent(new Event('hidden.bs.modal'));
            }
          };
        }
        return elemento.__modal;
      }
    },
    Dropdown: {
      getInstance: function () {
        return null;
      }
    }
  };

  function W(nodos) {
    this.nodes = Array.prototype.slice.call(nodos || []);
    this.length = this.nodes.length;
  }

  W.prototype.each = function (funcion) {
    for (var i = 0; i < this.nodes.length; i++) {
      if (funcion.call(this.nodes[i], i, this.nodes[i]) === false) break;
    }
    return this;
  };
  W.prototype.empty = function () {
    this.nodes.forEach(function (nodo) { nodo.textContent = ''; });
    return this;
  };
  W.prototype.append = function () {
    var argumentos = Array.prototype.slice.call(arguments);
    this.nodes.forEach(function (nodo) {
      argumentos.forEach(function (argumento) {
        if (argumento && argumento._isJq) {
          argumento.nodes.forEach(function (hijo) { nodo.appendChild(hijo); });
        } else if (argumento && argumento.nodeType) {
          nodo.appendChild(argumento);
        } else if (argumento !== undefined && argumento !== null) {
          nodo.appendChild(document.createTextNode(String(argumento)));
        }
      });
    });
    return this;
  };
  W.prototype.text = function (valor) {
    if (arguments.length === 0) {
      return this.nodes.map(function (nodo) { return nodo.textContent || ''; }).join('');
    }
    this.nodes.forEach(function (nodo) { nodo.textContent = String(valor); });
    return this;
  };
  W.prototype.html = function (valor) {
    if (arguments.length === 0) {
      return this.nodes.length ? this.nodes[0].innerHTML : '';
    }
    this.nodes.forEach(function (nodo) { nodo.innerHTML = String(valor); });
    return this;
  };
  W.prototype.attr = function (nombre, valor) {
    if (arguments.length === 1) {
      return this.nodes.length ? this.nodes[0].getAttribute(nombre) : undefined;
    }
    this.nodes.forEach(function (nodo) { nodo.setAttribute(nombre, String(valor)); });
    return this;
  };
  W.prototype.prop = function (nombre, valor) {
    if (arguments.length === 1) {
      return this.nodes.length ? this.nodes[0][nombre] : undefined;
    }
    this.nodes.forEach(function (nodo) { nodo[nombre] = valor; });
    return this;
  };
  W.prototype.val = function (valor) {
    if (arguments.length === 0) {
      return this.nodes.length ? this.nodes[0].value : undefined;
    }
    this.nodes.forEach(function (nodo) {
      nodo.value = valor === undefined || valor === null ? '' : String(valor);
    });
    return this;
  };
  W.prototype.addClass = function (clases) {
    this.nodes.forEach(function (nodo) {
      String(clases).split(/\\s+/).filter(Boolean).forEach(function (clase) {
        nodo.classList.add(clase);
      });
    });
    return this;
  };
  W.prototype.removeClass = function (clases) {
    this.nodes.forEach(function (nodo) {
      String(clases).split(/\\s+/).filter(Boolean).forEach(function (clase) {
        nodo.classList.remove(clase);
      });
    });
    return this;
  };
  W.prototype.find = function (selector) {
    var encontrados = [];
    this.nodes.forEach(function (nodo) {
      if (nodo.querySelectorAll) {
        encontrados = encontrados.concat(
          Array.prototype.slice.call(nodo.querySelectorAll(selector))
        );
      }
    });
    return crearWrapper(encontrados);
  };
  W.prototype.on = function (evento, selectorOHandler, handler) {
    var selector = null;
    var funcion = selectorOHandler;
    if (typeof selectorOHandler === 'string') {
      selector = selectorOHandler;
      funcion = handler;
    }
    this.nodes.forEach(function (nodo) {
      if (nodo.addEventListener) {
        (nodo.__jqEventos = nodo.__jqEventos || []).push({
          evento: evento,
          selector: selector,
          handler: funcion
        });
      }
    });
    return this;
  };
  W.prototype.ready = function (funcion) {
    if (typeof funcion === 'function') funcion.call(document, jq);
    return this;
  };

  function crearWrapper(nodos) {
    var wrapper = new W(nodos);
    wrapper._isJq = true;
    return wrapper;
  }

  function crearNodos(selector, props) {
    if (selector === document) return [document];
    if (selector && selector._isJq) return selector.nodes.slice();
    if (selector && selector.nodeType) return [selector];
    if (typeof selector !== 'string') return [];

    var limpio = selector.trim();
    if (limpio.charAt(0) === '<') {
      var match = /^<\\s*([a-zA-Z0-9-]+)/.exec(limpio);
      var nodo = document.createElement(match ? match[1] : 'div');
      if (props) {
        Object.keys(props).forEach(function (clave) {
          var valor = props[clave];
          if (valor === undefined || valor === null) return;
          if (clave === 'text') {
            nodo.textContent = String(valor);
          } else if (clave === 'checked' || clave === 'disabled' || clave === 'value') {
            nodo[clave] = valor;
          } else {
            nodo.setAttribute(clave, String(valor));
          }
        });
      }
      return [nodo];
    }

    return Array.prototype.slice.call(document.querySelectorAll(limpio));
  }

  function jq(selector, props) {
    return crearWrapper(crearNodos(selector, props));
  }

  jq.each = function (coleccion, funcion) {
    if (!coleccion) return;
    if (Array.isArray(coleccion)) {
      for (var i = 0; i < coleccion.length; i++) {
        if (funcion.call(coleccion[i], i, coleccion[i]) === false) break;
      }
      return;
    }
    Object.keys(coleccion).forEach(function (clave) {
      funcion.call(coleccion[clave], clave, coleccion[clave]);
    });
  };

  jq.ajax = function (opciones) {
    window.__calls.push({
      url: opciones.url,
      type: opciones.type,
      contentType: opciones.contentType,
      data: opciones.data
    });
    var resultado = window.__respuestaAjax(opciones) || { ok: {} };
    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
    if (typeof opciones.complete === 'function') opciones.complete({}, 'success');
  };

  window.jQuery = jq;
  window.$ = jq;
})();
`;

type ItemNormalizado = {
  idRegistroClima: number;
  milimetros: number;
  huboGranizo: boolean;
};

type ApiCore = {
  normalizarMilimetros(valor: unknown): number | null;
  validarItemsConfirmacion(items: unknown): {
    valido: boolean;
    errores: string[];
    items: ItemNormalizado[];
  };
  construirPayloadConfirmacion(
    idNotificacion: unknown,
    items: unknown
  ): {
    valido: boolean;
    payload: { idNotificacion: number; items: ItemNormalizado[] } | null;
    errores: string[];
  };
  formatearFechaCorta(valor: unknown): string;
  textoBadge(cantidadPendientes: unknown): string;
};

declare global {
  interface Window {
    NotificacionesLluviaCore?: ApiCore;
  }
}

test.beforeEach(async ({ page }) => {
  await page.setContent(
    '<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Avisos de lluvia</title></head><body></body></html>'
  );
  await page.addScriptTag({ path: RUTA_CORE });
});

test('expone la API UMD de notificaciones de lluvia en Chromium sin levantar la app', async ({
  page,
}) => {
  const resultado = await page.evaluate(() => {
    const core = window.NotificacionesLluviaCore;
    return {
      existe: Boolean(core),
      funciones: core ? Object.keys(core).sort() : [],
      sonFunciones: core
        ? Object.keys(core)
            .sort()
            .every((nombre) => typeof (core as unknown as Record<string, unknown>)[nombre] === 'function')
        : false,
    };
  });

  expect(resultado).toEqual({
    existe: true,
    funciones: [
      'construirPayloadConfirmacion',
      'formatearFechaCorta',
      'normalizarMilimetros',
      'textoBadge',
      'validarItemsConfirmacion',
    ],
    sonFunciones: true,
  });
});

test('normaliza milímetros, valida items y arma el payload de confirmación', async ({
  page,
}) => {
  const resultado = await page.evaluate(() => {
    const core = window.NotificacionesLluviaCore!;
    const items = [
      { idRegistroClima: '11', milimetros: ' 2.34 ', huboGranizo: false },
      { idRegistroClima: 12, milimetros: 0.1, huboGranizo: true },
    ];

    return {
      milimetros: [
        core.normalizarMilimetros(1.05),
        core.normalizarMilimetros('999.9'),
        core.normalizarMilimetros('1,5'),
        core.normalizarMilimetros(0.05),
        core.normalizarMilimetros(999.91),
        core.normalizarMilimetros(NaN),
        core.normalizarMilimetros(Infinity),
        core.normalizarMilimetros(null),
      ],
      validacion: core.validarItemsConfirmacion(items),
      invalida: core.validarItemsConfirmacion([
        { idRegistroClima: 0, milimetros: '1,5', huboGranizo: 'no' },
      ]),
      payload: core.construirPayloadConfirmacion(' 42 ', items),
      payloadInvalido: core.construirPayloadConfirmacion(0, items),
      badges: [
        core.textoBadge(0),
        core.textoBadge(1),
        core.textoBadge(9),
        core.textoBadge(10),
        core.textoBadge(null),
        core.textoBadge(undefined),
      ],
    };
  });

  expect(resultado.milimetros).toEqual([
    1.1,
    999.9,
    null,
    null,
    null,
    null,
    null,
    null,
  ]);
  expect(resultado.validacion).toEqual({
    valido: true,
    errores: [],
    items: [
      { idRegistroClima: 11, milimetros: 2.3, huboGranizo: false },
      { idRegistroClima: 12, milimetros: 0.1, huboGranizo: true },
    ],
  });
  expect(resultado.invalida).toEqual({
    valido: false,
    errores: [
      'El identificador del registro de la fila 1 es inválido.',
      'La lluvia de la fila 1 debe ser un número entre 0.1 y 999.9 mm.',
      'El valor de granizo de la fila 1 debe ser verdadero o falso.',
    ],
    items: [],
  });
  expect(resultado.payload).toEqual({
    valido: true,
    payload: {
      idNotificacion: 42,
      items: [
        { idRegistroClima: 11, milimetros: 2.3, huboGranizo: false },
        { idRegistroClima: 12, milimetros: 0.1, huboGranizo: true },
      ],
    },
    errores: [],
  });
  expect(resultado.payloadInvalido).toEqual({
    valido: false,
    payload: null,
    errores: ['El identificador del aviso es inválido.'],
  });
  expect(resultado.badges).toEqual(['', '1', '9', '9+', '', '']);
});

test('formatea fechas sin corrimiento por UTC en la zona configurada', async ({
  page,
}) => {
  const resultado = await page.evaluate(() => {
    const core = window.NotificacionesLluviaCore!;
    const fechaLocal = new Date(2026, 0, 15, 23, 30, 0);

    return {
      isoUtc: fechaLocal.toISOString(),
      offsetMinutos: fechaLocal.getTimezoneOffset(),
      fechaLocal: core.formatearFechaCorta(fechaLocal),
      isoDia: core.formatearFechaCorta('2026-01-15'),
      isoConHoraUtc: core.formatearFechaCorta('2026-01-15T02:30:00Z'),
      isoConHoraLocal: core.formatearFechaCorta('2026-01-15T23:30:00-03:00'),
      corta: core.formatearFechaCorta('15/01/2026'),
      fallback: core.formatearFechaCorta('2026/01/15'),
      invalida: core.formatearFechaCorta(new Date(NaN)),
      vacia: core.formatearFechaCorta(null),
    };
  });

  // playwright.config.ts fija timezoneId America/Argentina/Buenos_Aires (UTC-3):
  // las 23:30 locales del 15 ya son el día 16 en UTC, pero debe mostrarse el 15.
  expect(resultado.offsetMinutos).toBe(180);
  expect(resultado.isoUtc).toBe('2026-01-16T02:30:00.000Z');
  expect(resultado).toMatchObject({
    fechaLocal: '15/01/2026',
    isoDia: '15/01/2026',
    isoConHoraUtc: '15/01/2026',
    isoConHoraLocal: '15/01/2026',
    corta: '15/01/2026',
    fallback: '15/01/2026',
    invalida: '',
    vacia: '',
  });
});

test('notificaciones.js inicializa, renderiza sin HTML crudo y confirma con stubs en Chromium', async ({
  page,
}) => {
  await page.setContent(HTML_NOTIFICACIONES);
  await page.addScriptTag({ path: RUTA_CORE });
  await page.addScriptTag({ content: STUB_JQUERY_BOOTSTRAP });
  await page.addScriptTag({ path: RUTA_NOTIFICACIONES });

  const resultado = await page.evaluate(() => {
    interface Llamada {
      url: string;
      type?: string;
      contentType?: string;
      data?: string;
    }
    interface ApiNotificaciones {
      abrirAviso(id: unknown): void;
      confirmarAviso(): void;
      esModalVisible(): boolean;
      obtenerAvisoActual(): unknown;
    }
    const win = window as unknown as {
      NotificacionesLluvia: ApiNotificaciones;
      __calls: Llamada[];
      __exitos: string[];
      __errores: string[];
    };
    const api = win.NotificacionesLluvia;
    const boton = document.getElementById('btnConfirmarAvisoLluvia') as HTMLButtonElement;
    const label = document.getElementById('modalAvisoLluviaLabel')!;
    const mensaje = document.getElementById('avisoLluviaMensaje')!;

    const inicial = {
      apiExpuesta: Boolean(api),
      llamadas: win.__calls.map((llamada) => llamada.url),
      badgeOculto: document
        .getElementById('notificacionesBadge')!
        .classList.contains('d-none'),
      listaTexto: document.getElementById('listaNotificaciones')!.textContent!.trim(),
    };

    api.abrirAviso('5');

    const inputMilimetros = document.querySelector(
      '#tblAvisoLluviaBody .aviso-lluvia-mm'
    ) as HTMLInputElement;
    const checkboxGranizo = document.querySelector(
      '#tblAvisoLluviaBody .aviso-lluvia-granizo'
    ) as HTMLInputElement;

    const abierto = {
      modalVisible: api.esModalVisible(),
      titulo: label.textContent,
      mensaje: mensaje.textContent,
      mensajeHijos: mensaje.children.length,
      filas: document.querySelectorAll('#tblAvisoLluviaBody tr').length,
      campo: document.querySelector('#tblAvisoLluviaBody tr td')!.textContent,
      milimetros: inputMilimetros.value,
      idRegistro: inputMilimetros.getAttribute('data-id-registro'),
      granizo: checkboxGranizo.checked,
    };

    api.confirmarAviso();

    const post = win.__calls.find(
      (llamada) => llamada.url === '/Notificacion/ConfirmarLluvia'
    );

    return {
      inicial,
      abierto,
      confirmacion: {
        post: post
          ? {
              type: post.type,
              contentType: post.contentType,
              payload: post.data ? JSON.parse(post.data) : null,
            }
          : null,
        modalVisible: api.esModalVisible(),
        avisoActual: api.obtenerAvisoActual(),
        exitos: win.__exitos.slice(),
        errores: win.__errores.slice(),
        llamadas: win.__calls.map((llamada) => llamada.url),
        botonDeshabilitado: boton.disabled,
        botonHtml: boton.innerHTML,
      },
    };
  });

  expect(resultado.inicial).toEqual({
    apiExpuesta: true,
    llamadas: ['/Notificacion/GetPendientes'],
    badgeOculto: true,
    listaTexto: 'No tenés avisos pendientes.',
  });
  expect(resultado.abierto).toEqual({
    modalVisible: true,
    titulo: 'Lluvia registrada automáticamente — 15/01/2026',
    mensaje: '<b>Lluvia</b>',
    mensajeHijos: 0,
    filas: 1,
    campo: 'Campo 1',
    milimetros: '2.34',
    idRegistro: '11',
    granizo: false,
  });
  expect(resultado.confirmacion).toEqual({
    post: {
      type: 'POST',
      contentType: 'application/json',
      payload: {
        idNotificacion: 77,
        items: [
          { idRegistroClima: 11, milimetros: 2.3, huboGranizo: false },
        ],
      },
    },
    modalVisible: false,
    avisoActual: null,
    exitos: ['Lluvia confirmada'],
    errores: [],
    llamadas: [
      '/Notificacion/GetPendientes',
      '/Notificacion/GetAvisoLluvia/5',
      '/Notificacion/ConfirmarLluvia',
      '/Notificacion/GetPendientes',
    ],
    botonDeshabilitado: false,
    botonHtml: '<span>Confirmar</span>',
  });
});
