'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'MailsEnviados', 'Index.cshtml');
const RUTA_ADMIN = path.join(RAIZ_WEB, 'Views', 'Administrador', 'Index.cshtml');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'mailsEnviados.js');

const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuenteAdmin = fs.readFileSync(RUTA_ADMIN, 'utf8');
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');

const IDS_DETALLE = [
  'detalleMailError',
  'detalleMailFecha',
  'detalleMailTipo',
  'detalleMailDestinatarios',
  'detalleMailAsunto',
  'detalleMailEstado',
  'detalleMailEmisor',
  'detalleMailReferencia',
  'detalleMailErrorFilaEtiqueta',
  'detalleMailErrorFila',
  'frameDetalleMail'
];

function crearEntorno(opciones = {}) {
  const state = {
    readyCallbacks: [],
    ajaxCalls: [],
    errores: [],
    modalVisible: false,
    modalMostrado: 0,
    innerHtmlWrites: [],
    onAjax: opciones.onAjax || (() => ({ ok: { success: true, object: null } }))
  };
  const elements = {};

  function crearNodo(id) {
    const attrs = {};
    const clases = new Set();
    const listeners = [];
    let texto = '';
    let html = '';

    function sincronizarClases() {
      if (clases.size > 0) {
        attrs.class = Array.from(clases).join(' ');
      } else {
        delete attrs.class;
      }
    }

    return {
      _isNodo: true,
      id,
      get textContent() {
        return texto;
      },
      set textContent(valor) {
        texto = valor === null || valor === undefined ? '' : String(valor);
      },
      get innerHTML() {
        return html;
      },
      set innerHTML(valor) {
        html = valor === null || valor === undefined ? '' : String(valor);
        state.innerHtmlWrites.push({ id, valor: html });
      },
      getAttribute(nombre) {
        return Object.prototype.hasOwnProperty.call(attrs, nombre) ? attrs[nombre] : null;
      },
      setAttribute(nombre, valor) {
        const v = valor === undefined || valor === null ? '' : String(valor);
        attrs[nombre] = v;
        if (nombre === 'class') {
          clases.clear();
          v.split(/\s+/)
            .filter(Boolean)
            .forEach((clase) => clases.add(clase));
        }
      },
      classList: {
        add(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.add(item);
          sincronizarClases();
        },
        remove(clase) {
          for (const item of String(clase).split(/\s+/).filter(Boolean)) clases.delete(item);
          sincronizarClases();
        },
        contains(clase) {
          return clases.has(clase);
        }
      },
      _listeners: listeners
    };
  }

  function crearWrapper(nodos) {
    const wrapper = {
      length: nodos.length,
      text(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => nodo.textContent).join('');
        }
        for (const nodo of nodos) nodo.textContent = valor;
        return wrapper;
      },
      attr(nombre, valor) {
        if (arguments.length === 1) {
          return nodos.length > 0 ? nodos[0].getAttribute(nombre) : undefined;
        }
        for (const nodo of nodos) nodo.setAttribute(nombre, valor);
        return wrapper;
      },
      addClass(clase) {
        for (const nodo of nodos) nodo.classList.add(clase);
        return wrapper;
      },
      removeClass(clase) {
        for (const nodo of nodos) nodo.classList.remove(clase);
        return wrapper;
      },
      html(valor) {
        if (arguments.length === 0) {
          return nodos.map((nodo) => nodo.innerHTML).join('');
        }
        for (const nodo of nodos) nodo.innerHTML = valor;
        return wrapper;
      },
      on(evento, selector, handler) {
        let selectorDelegado = null;
        let funcion = selector;
        if (typeof selector === 'string') {
          selectorDelegado = selector;
          funcion = handler;
        }
        for (const nodo of nodos) {
          nodo._listeners.push({ evento, selector: selectorDelegado, handler: funcion });
        }
        return wrapper;
      }
    };
    return wrapper;
  }

  function fakeJQuery(selector) {
    if (selector === document) {
      return {
        length: 1,
        ready(funcion) {
          state.readyCallbacks.push(funcion);
          return this;
        }
      };
    }
    if (selector && selector._isNodo) {
      return crearWrapper([selector]);
    }
    if (typeof selector === 'string') {
      const limpio = selector.trim();
      if (limpio.startsWith('#')) {
        const nodo = elements[limpio.slice(1)];
        return crearWrapper(nodo ? [nodo] : []);
      }
    }
    return crearWrapper([]);
  }

  fakeJQuery.ajax = function (opciones) {
    state.ajaxCalls.push({
      url: opciones.url,
      type: opciones.type,
      dataType: opciones.dataType,
      data: opciones.data,
      headers: opciones.headers
    });

    let resultado;
    try {
      resultado = state.onAjax(opciones, state) || { ok: {} };
    } catch (error) {
      resultado = { error: { responseJSON: { message: error.message } } };
    }

    if (resultado.error !== undefined) {
      if (typeof opciones.error === 'function') opciones.error(resultado.error);
    } else if (typeof opciones.success === 'function') {
      opciones.success(resultado.ok);
    }
    if (typeof opciones.complete === 'function') opciones.complete({}, 'success');
  };

  const document = {
    readyState: 'complete',
    getElementById(id) {
      return elements[id] || null;
    },
    addEventListener() {}
  };

  const windowObj = {};
  if (opciones.bootstrap !== false) {
    windowObj.bootstrap = {
      Modal: {
        getOrCreateInstance(elemento) {
          state.modalElemento = elemento;
          if (!elemento._modalInstance) {
            elemento._modalInstance = {
              show() {
                state.modalVisible = true;
                state.modalMostrado += 1;
              },
              hide() {
                state.modalVisible = false;
              }
            };
          }
          return elemento._modalInstance;
        }
      }
    };
  }

  const sandbox = {
    window: windowObj,
    document,
    jQuery: fakeJQuery,
    $: fakeJQuery
  };
  if (opciones.incluirMostrarError !== false) {
    sandbox.mostrarError = function (mensaje) {
      state.errores.push(mensaje);
    };
  }

  vm.runInContext(fuenteJs, vm.createContext(sandbox), { filename: RUTA_JS });

  return {
    state,
    api: windowObj.MailsEnviados,
    window: windowObj,
    document,
    registrarElemento(id, nodo) {
      const creado = nodo || crearNodo(id);
      if (creado.id === undefined) creado.id = id;
      elements[id] = creado;
      return creado;
    },
    elemento(id) {
      return elements[id];
    },
    ejecutarReady() {
      for (const callback of state.readyCallbacks.slice()) callback();
    }
  };
}

function registrarElementosDetalle(entorno) {
  entorno.registrarElemento('modalDetalleMail');
  for (const id of IDS_DETALLE) {
    entorno.registrarElemento(id);
  }
}

function crearCuerpoExitoso(overrides = {}) {
  return {
    id: 7,
    fecha: '2026-12-21T09:05:00',
    tipo: 'ActivacionCuenta',
    destinatarios: 'ana@example.com; <b>otro@example.com</b>',
    asunto: '<img src=x onerror=alert(1)> Activá tu cuenta',
    cuerpoHtml: '<p>Hola <strong>Ana</strong></p><script>window.parent.alert(1)</script>',
    estado: 'Enviado',
    error: null,
    emisor: 'RindeCampo',
    referencia: 'Licencia 12',
    ...overrides
  };
}

test('la vista usa el modelo, el layout por defecto y el script versionado', () => {
  assert.match(fuenteVista, /@using\s+AgroForm\.Model\.Auditoria/);
  assert.match(fuenteVista, /@model\s+AgroForm\.Web\.Models\.MailsEnviadosVM/);
  assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Mails enviados"/);
  assert.doesNotMatch(fuenteVista, /\bLayout\s*=/);
  assert.match(fuenteVista, /@section\s+Scripts/);
  assert.match(
    fuenteVista,
    /<script\s+src="~\/js\/views\/mailsEnviados\.js"\s+asp-append-version="true"><\/script>/
  );
});

test('la vista expone filtros GET, KPIs, error y estado vacío', () => {
  assert.match(fuenteVista, /<form[^>]*method="get"[^>]*action="\/MailsEnviados\/Index"/);
  for (const campo of ['Desde', 'Hasta', 'Tipo', 'Estado', 'Texto']) {
    assert.match(fuenteVista, new RegExp(`name="${campo}"`), `falta name="${campo}"`);
  }
  assert.match(fuenteVista, /type="date"[^>]*id="filtroDesde"/);
  assert.match(fuenteVista, /type="date"[^>]*id="filtroHasta"/);
  assert.match(fuenteVista, /Model\.Filtro\.Desde\?\.ToString\("yyyy-MM-dd"\)/);
  assert.match(fuenteVista, /Model\.Filtro\.Hasta\?\.ToString\("yyyy-MM-dd"\)/);
  assert.match(fuenteVista, /Model\.Filtro\.Tipo/);
  assert.match(fuenteVista, /Model\.Filtro\.Estado/);
  assert.match(fuenteVista, /Model\.Filtro\.Texto/);
  assert.match(fuenteVista, /TipoEmail\.Etiqueta\(/);
  assert.match(fuenteVista, /href="\/MailsEnviados\/Index"/);
  assert.match(fuenteVista, /alert alert-danger/);
  assert.match(fuenteVista, /@Model\.Error/);
  for (const kpi of ['Model.Total', 'Model.Enviados', 'Model.ConError', 'Model.Omitidos']) {
    assert.ok(fuenteVista.includes(`@${kpi}`), `falta @${kpi}`);
  }
  assert.match(fuenteVista, /No hay mails enviados para los filtros seleccionados\./);
});

test('la vista agrupa por día, abre los 5 grupos más recientes y muestra badges', () => {
  assert.match(fuenteVista, /GroupBy\(m => m\.Fecha\.Date\)/);
  assert.match(fuenteVista, /OrderByDescending\(g => g\.Key\)/);
  assert.match(fuenteVista, /var abierto = i < 5;/);
  assert.match(fuenteVista, /class="accordion"/);
  assert.match(fuenteVista, /class="accordion-button /);
  assert.match(fuenteVista, /accordion-collapse collapse/);
  assert.match(fuenteVista, /@mailsDia\.Count mails · @enviadosDia enviados · @erroresDia errores/);
  assert.match(fuenteVista, /bg-success/);
  assert.match(fuenteVista, /bg-danger/);
  assert.match(fuenteVista, /bg-secondary/);
  assert.match(fuenteVista, /btn-ver-mail/);
  assert.match(fuenteVista, /data-id="@mail\.Id"/);
  assert.match(fuenteVista, /@TipoEmail\.Etiqueta\(mail\.Tipo\)/);
  assert.match(fuenteVista, /@mail\.Fecha\.ToString\("dd\/MM\/yyyy HH:mm"\)/);
});

test('el modal usa Bootstrap 5 y el iframe es sandbox sin allow-scripts ni HTML del server', () => {
  assert.match(fuenteVista, /id="modalDetalleMail"/);
  assert.match(fuenteVista, /modal-dialog modal-lg/);
  assert.match(fuenteVista, /data-bs-dismiss="modal"/);
  assert.match(fuenteVista, /btn-close/);
  assert.doesNotMatch(fuenteVista, /\bdata-dismiss=/);
  assert.doesNotMatch(fuenteVista, /\.modal\(/);

  const tagIframe = /<iframe[^>]*id="frameDetalleMail"[^>]*>/.exec(fuenteVista);
  assert.ok(tagIframe, 'debe existir el iframe de detalle');
  assert.match(tagIframe[0], /\bsandbox=""/);
  assert.doesNotMatch(tagIframe[0], /allow-scripts/i);
  assert.doesNotMatch(fuenteVista, /allow-scripts/i);
  assert.doesNotMatch(fuenteVista, /cuerpoHtml|CuerpoHtml/);
  assert.doesNotMatch(fuenteVista, /Html\.Raw/);
});

test('Administrador/Index.cshtml muestra un acceso visible a Mails enviados', () => {
  assert.match(fuenteAdmin, /href="\/MailsEnviados\/Index"/);
  assert.ok(fuenteAdmin.includes('Mails enviados'));
});

test('mailsEnviados.js usa $.ajax, no fetch/innerHTML/.html y abre el modal con Bootstrap 5', () => {
  assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
  assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
  assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
  assert.doesNotMatch(fuenteJs, /\.modal\s*\(/);
  assert.match(fuenteJs, /\$\.ajax\s*\(/);
  assert.match(fuenteJs, /bootstrap\.Modal\.getOrCreateInstance/);
  assert.match(fuenteJs, /attr\('srcdoc'/);
  assert.match(fuenteJs, /mostrarError/);
});

test('construirUrlDetalle valida el id y arma la URL codificada', () => {
  const entorno = crearEntorno();
  const api = entorno.api;

  assert.equal(api.construirUrlDetalle(5), '/MailsEnviados/GetMailEnviado/5');
  assert.equal(api.construirUrlDetalle('42'), '/MailsEnviados/GetMailEnviado/42');
  assert.equal(api.construirUrlDetalle(' 7 '), '/MailsEnviados/GetMailEnviado/7');

  const invalidos = [
    '',
    '   ',
    'abc',
    '0',
    '-1',
    '1.5',
    '1/../2',
    '5?x=1',
    '<script>',
    '001',
    0,
    -5,
    1.5,
    NaN,
    Infinity,
    null,
    undefined,
    {},
    '9007199254740993'
  ];
  for (const invalido of invalidos) {
    assert.equal(
      api.construirUrlDetalle(invalido),
      null,
      `id inválido debe devolver null: ${String(invalido)}`
    );
  }
});

test('construirDocumentoSrcdoc arma un documento HTML completo', () => {
  const entorno = crearEntorno();
  const cuerpo = '<div><h1>Hola</h1><script>alert(1)</script></div>';
  const doc = entorno.api.construirDocumentoSrcdoc(cuerpo);

  assert.match(doc, /^<!DOCTYPE html>/);
  assert.match(doc, /<meta charset="utf-8">/);
  assert.ok(doc.includes(cuerpo));
  assert.ok(doc.endsWith('</body></html>'));
  assert.ok(entorno.api.construirDocumentoSrcdoc(null).includes('<body></body>'));
  assert.ok(entorno.api.construirDocumentoSrcdoc(undefined).includes('<body></body>'));
});

test('formatea fechas, etiquetas de tipo/estado y clases de badge', () => {
  const api = crearEntorno().api;

  assert.equal(api.formatearFechaHora('2026-12-21T09:05:33'), '21/12/2026 09:05');
  assert.equal(api.formatearFechaHora('2026-12-21 09:05:00'), '21/12/2026 09:05');
  assert.equal(api.formatearFechaHora(''), '');
  assert.equal(api.formatearFechaHora(null), '');
  assert.equal(api.formatearFechaHora('texto-invalido'), 'texto-invalido');
  assert.match(
    api.formatearFechaHora('December 21, 2026 09:05:00'),
    /^\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}$/
  );

  assert.equal(api.etiquetaTipo('ActivacionCuenta'), 'Activación de cuenta');
  assert.equal(api.etiquetaTipo('OtroTipo'), 'OtroTipo');
  assert.equal(api.etiquetaTipo(''), 'Sin tipo');

  assert.equal(api.etiquetaEstado('Enviado'), 'Enviado');
  assert.equal(api.etiquetaEstado(''), 'Desconocido');

  assert.equal(api.claseBadgeEstado('Enviado'), 'bg-success');
  assert.equal(api.claseBadgeEstado('Error'), 'bg-danger');
  assert.equal(api.claseBadgeEstado('Omitido'), 'bg-secondary');
  assert.equal(api.claseBadgeEstado('Otro'), 'bg-light text-dark');
});

test('abrirDetalleMail exitoso carga metadatos con text y el HTML en srcdoc', () => {
  const objeto = crearCuerpoExitoso();
  const entorno = crearEntorno({
    onAjax() {
      return { ok: { success: true, message: 'ok', object: objeto } };
    }
  });
  registrarElementosDetalle(entorno);

  entorno.api.abrirDetalleMail(7);

  assert.equal(entorno.state.ajaxCalls.length, 1);
  const llamada = entorno.state.ajaxCalls[0];
  assert.equal(llamada.url, '/MailsEnviados/GetMailEnviado/7');
  assert.equal(llamada.type, 'GET');
  assert.equal(llamada.dataType, 'json');
  assert.equal(llamada.headers, undefined);

  assert.equal(entorno.state.modalVisible, true);
  assert.equal(entorno.state.modalMostrado, 1);

  assert.equal(entorno.elemento('detalleMailFecha').textContent, '21/12/2026 09:05');
  assert.equal(entorno.elemento('detalleMailTipo').textContent, 'Activación de cuenta');
  assert.equal(
    entorno.elemento('detalleMailDestinatarios').textContent,
    'ana@example.com; <b>otro@example.com</b>'
  );
  assert.equal(
    entorno.elemento('detalleMailAsunto').textContent,
    '<img src=x onerror=alert(1)> Activá tu cuenta'
  );
  assert.equal(entorno.elemento('detalleMailEstado').textContent, 'Enviado');
  assert.equal(entorno.elemento('detalleMailEstado').getAttribute('class'), 'badge bg-success');
  assert.equal(entorno.elemento('detalleMailEmisor').textContent, 'RindeCampo');
  assert.equal(entorno.elemento('detalleMailReferencia').textContent, 'Licencia 12');
  assert.equal(entorno.elemento('detalleMailErrorFilaEtiqueta').classList.contains('d-none'), true);
  assert.equal(entorno.elemento('detalleMailErrorFila').classList.contains('d-none'), true);
  assert.equal(entorno.elemento('detalleMailError').classList.contains('d-none'), true);

  const srcdoc = entorno.elemento('frameDetalleMail').getAttribute('srcdoc');
  assert.equal(srcdoc, entorno.api.construirDocumentoSrcdoc(objeto.cuerpoHtml));
  assert.ok(srcdoc.includes(objeto.cuerpoHtml));
  assert.equal(entorno.state.innerHtmlWrites.length, 0);
  assert.equal(entorno.state.errores.length, 0);
});

test('abrirDetalleMail muestra el error del mail y el badge Error', () => {
  const entorno = crearEntorno({
    onAjax() {
      return {
        ok: {
          success: true,
          object: crearCuerpoExitoso({
            id: 8,
            fecha: '2026-12-20T18:30:00',
            estado: 'Error',
            error: 'SMTP caído <b>500</b>',
            emisor: null,
            referencia: null
          })
        }
      };
    }
  });
  registrarElementosDetalle(entorno);

  entorno.api.abrirDetalleMail('8');

  assert.equal(entorno.elemento('detalleMailEstado').textContent, 'Error');
  assert.equal(entorno.elemento('detalleMailEstado').getAttribute('class'), 'badge bg-danger');
  assert.equal(entorno.elemento('detalleMailErrorFilaEtiqueta').classList.contains('d-none'), false);
  assert.equal(entorno.elemento('detalleMailErrorFila').classList.contains('d-none'), false);
  assert.equal(entorno.elemento('detalleMailErrorFila').textContent, 'SMTP caído <b>500</b>');
  assert.equal(entorno.elemento('detalleMailEmisor').textContent, '-');
  assert.equal(entorno.elemento('detalleMailReferencia').textContent, '-');
  assert.equal(entorno.state.innerHtmlWrites.length, 0);
});

test('abrirDetalleMail informa error HTTP con mostrarError y alerta del modal', () => {
  const entorno = crearEntorno({
    onAjax() {
      return { error: { responseJSON: { message: 'Error de red <script>' } } };
    }
  });
  registrarElementosDetalle(entorno);

  assert.doesNotThrow(() => entorno.api.abrirDetalleMail(9));

  assert.equal(entorno.state.modalVisible, true);
  assert.deepEqual(entorno.state.errores, ['Error de red <script>']);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'Error de red <script>');
  assert.equal(entorno.elemento('detalleMailError').classList.contains('d-none'), false);
  assert.equal(entorno.elemento('frameDetalleMail').getAttribute('srcdoc'), '');
  assert.equal(entorno.state.innerHtmlWrites.length, 0);
});

test('abrirDetalleMail informa success:false y errores sin mensaje', () => {
  let respuesta = { ok: { success: false, message: 'Mail no encontrado' } };
  const entorno = crearEntorno({
    onAjax() {
      return respuesta;
    }
  });
  registrarElementosDetalle(entorno);

  entorno.api.abrirDetalleMail(10);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'Mail no encontrado');
  assert.equal(entorno.elemento('detalleMailError').classList.contains('d-none'), false);
  assert.deepEqual(entorno.state.errores, ['Mail no encontrado']);

  respuesta = { ok: { success: false } };
  entorno.api.abrirDetalleMail(11);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'No se pudo cargar el mail.');
  assert.deepEqual(entorno.state.errores, ['Mail no encontrado', 'No se pudo cargar el mail.']);

  respuesta = { ok: { success: true } };
  entorno.api.abrirDetalleMail(12);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'No se pudo cargar el mail.');

  respuesta = { error: {} };
  entorno.api.abrirDetalleMail(13);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'No se pudo cargar el mail.');
  assert.deepEqual(entorno.state.errores, [
    'Mail no encontrado',
    'No se pudo cargar el mail.',
    'No se pudo cargar el mail.',
    'No se pudo cargar el mail.'
  ]);
});

test('abrirDetalleMail con id inválido no llama a $.ajax y notifica el error', () => {
  const entorno = crearEntorno();
  registrarElementosDetalle(entorno);
  const invalidos = ['abc', '', 0, -1, 1.5, NaN, Infinity, null, undefined, '1/../2'];

  for (const id of invalidos) {
    entorno.api.abrirDetalleMail(id);
  }

  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(entorno.state.modalVisible, false);
  assert.equal(entorno.state.errores.length, invalidos.length);
  for (const mensaje of entorno.state.errores) {
    assert.equal(mensaje, 'El identificador del mail es inválido.');
  }
});

test('sin helper mostrarError muestra el error en el modal sin romper', () => {
  const entorno = crearEntorno({
    incluirMostrarError: false,
    onAjax() {
      return { error: {} };
    }
  });
  registrarElementosDetalle(entorno);

  assert.doesNotThrow(() => entorno.api.abrirDetalleMail(5));
  assert.equal(entorno.state.modalVisible, true);
  assert.equal(entorno.elemento('detalleMailError').textContent, 'No se pudo cargar el mail.');
  assert.equal(entorno.elemento('detalleMailError').classList.contains('d-none'), false);
});

test('informa error usando window.mostrarError si el helper global no existe', () => {
  const entorno = crearEntorno({ incluirMostrarError: false });
  registrarElementosDetalle(entorno);
  const mensajes = [];
  entorno.window.mostrarError = function (mensaje) {
    mensajes.push(mensaje);
  };

  entorno.api.abrirDetalleMail('abc');

  assert.deepEqual(mensajes, ['El identificador del mail es inválido.']);
  assert.equal(entorno.state.ajaxCalls.length, 0);
});

test('sin Bootstrap disponible no rompe y renderiza el detalle igualmente', () => {
  const objeto = crearCuerpoExitoso({ cuerpoHtml: '<p>Sin modal</p>' });
  const entorno = crearEntorno({
    bootstrap: false,
    onAjax() {
      return { ok: { success: true, message: 'ok', object: objeto } };
    }
  });
  registrarElementosDetalle(entorno);

  assert.doesNotThrow(() => entorno.api.abrirDetalleMail(7));
  assert.equal(entorno.state.modalMostrado, 0);
  assert.equal(entorno.elemento('detalleMailDestinatarios').textContent, objeto.destinatarios);
  assert.ok(entorno.elemento('frameDetalleMail').getAttribute('srcdoc').includes('<p>Sin modal</p>'));
});

test('al cargar registra ready, inicializa una sola vez y delega el click de Ver', () => {
  const entorno = crearEntorno({
    onAjax() {
      return {
        ok: {
          success: true,
          object: crearCuerpoExitoso({
            id: 5,
            estado: 'Omitido',
            cuerpoHtml: '<p>ok</p>'
          })
        }
      };
    }
  });
  registrarElementosDetalle(entorno);
  const acordeon = entorno.registrarElemento('acordeonMails');

  assert.equal(entorno.state.readyCallbacks.length, 1);
  entorno.ejecutarReady();

  assert.equal(entorno.state.ajaxCalls.length, 0);
  assert.equal(acordeon._listeners.length, 1);
  assert.equal(acordeon._listeners[0].evento, 'click');
  assert.equal(acordeon._listeners[0].selector, '.btn-ver-mail');

  entorno.api.inicializar();
  assert.equal(acordeon._listeners.length, 1);

  const boton = {
    _isNodo: true,
    getAttribute(nombre) {
      return nombre === 'data-id' ? '5' : null;
    }
  };
  let preventDefaultLlamado = false;
  acordeon._listeners[0].handler.call(boton, {
    preventDefault() {
      preventDefaultLlamado = true;
    }
  });

  assert.equal(preventDefaultLlamado, true);
  assert.equal(entorno.state.ajaxCalls.length, 1);
  assert.equal(entorno.state.ajaxCalls[0].url, '/MailsEnviados/GetMailEnviado/5');
  assert.equal(entorno.elemento('detalleMailEstado').textContent, 'Omitido');
  assert.equal(entorno.elemento('detalleMailEstado').getAttribute('class'), 'badge bg-secondary');
});
