'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'alertas.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Alertas', 'Index.cshtml');
const RUTA_PUSH_VISTA = path.join(RAIZ_WEB, 'Views', 'Alertas', 'Index.cshtml');

globalThis.escapeHtml = function escapeHtml(valor) {
  if (valor === null || valor === undefined) return '';
  return String(valor)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
    .replace(/`/g, '&#96;');
};

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');
const fuentePushVista = fs.readFileSync(RUTA_PUSH_VISTA, 'utf8');

describe('Alertas: contrato Razor, CSP y seguridad', () => {
  it('la vista usa layout existente, antiforgery, scripts locales versionados y data-*', () => {
    assert.match(fuenteVista, /ViewData\["Title"\]\s*=/);
    assert.doesNotMatch(fuenteVista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(fuenteVista, /@section\s+Scripts/);
    assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
    assert.ok(fuenteVista.includes('<script src="~/js/views/alertas.js" asp-append-version="true"></script>'));
    assert.ok(fuenteVista.includes('<script src="~/js/views/push.js" asp-append-version="true"></script>'));
    assert.match(fuenteVista, /data-role="@rol"/);
    assert.match(fuenteVista, /data-puede-administrar=/);
    assert.match(fuenteVista, /data-vapid-public-key="@vapidPublicKey"/);
  });

  it('la vista no tiene scripts inline, on* inline, CDN ni Html.Raw', () => {
    assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
    assert.doesNotMatch(fuenteVista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  it('alertas.js usa $.ajax, escapeHtml, helpers globales y no fetch/innerHTML/.html()', () => {
    assert.match(fuenteJs, /\$\.ajax\s*\(/);
    assert.match(fuenteJs, /escapeHtml\(/);
    assert.match(fuenteJs, /mostrarExito\(/);
    assert.match(fuenteJs, /mostrarError\(/);
    assert.match(fuenteJs, /mostrarConfirmacion\(/);
    assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
    assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
    assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
    assert.doesNotMatch(fuenteJs, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(fuenteJs, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  it('los payloads no envían IdLicencia/IdUsuario desde el cliente y usan endpoints esperados', () => {
    const armado = core.construirPayloadRegla({
      id: '4',
      descripcion: 'Helada',
      tipo: 1,
      idCampo: 1,
      idLote: 2,
      canales: ['app', 'email'],
      activa: true,
      temperaturaMinimaC: '0',
      idLicencia: 99,
      idUsuario: 77,
      idUsuarioCreador: 55
    });
    assert.equal(armado.valido, true);
    assert.equal(armado.payload.idLicencia, undefined);
    assert.equal(armado.payload.idUsuario, undefined);
    assert.equal(armado.payload.idUsuarioCreador, undefined);
    assert.equal(armado.payload.canales, 'app,email');
    assert.equal(armado.payload.tipo, 1);
    assert.equal(armado.payload.parametrosJson, '{"TemperaturaMinimaC":0}');

    const pref = core.construirPayloadPreferencia({
      canal: 'email',
      activo: false,
      horaSilencioDesde: '22',
      horaSilencioHasta: '7',
      idUsuario: 9,
      idLicencia: 2
    });
    assert.equal(pref.valido, true);
    assert.deepEqual(pref.payload, {
      canal: 'email',
      activo: false,
      horaSilencioDesde: 22,
      horaSilencioHasta: 7
    });

    for (const endpoint of [
      '/Alertas/GetReglas',
      '/Alertas/GetOpciones',
      '/Alertas/GuardarRegla',
      '/Alertas/EliminarRegla/',
      '/Alertas/GetPreferencias',
      '/Alertas/GuardarPreferencia',
      '/Alertas/GetHistorial',
      '/Alertas/EvaluarAhora'
    ]) {
      assert.ok(fuenteJs.includes(endpoint), `falta endpoint ${endpoint}`);
    }
    assert.match(fuenteJs, /btn-editar-regla/);
    assert.match(fuenteJs, /abrirModalRegla/);
  });
});

describe('Alertas: armado y validación de reglas', () => {
  it('parsea números es-AR e ids opcionales', () => {
    assert.equal(core.parsearNumero('1.234,5'), 1234.5);
    assert.equal(core.parsearNumero('12,25'), 12.25);
    assert.equal(core.parsearNumero(' 8 '), 8);
    assert.equal(core.parsearNumero('abc'), null);
    assert.equal(core.parsearNumero(''), null);
    assert.equal(core.parsearNumero(null), null);
    assert.deepEqual(core.parsearIdOpcional(''), { ok: true, valor: null });
    assert.deepEqual(core.parsearIdOpcional('12'), { ok: true, valor: 12 });
    assert.deepEqual(core.parsearIdOpcional('0'), { ok: false, valor: null });
    assert.deepEqual(core.parsearIdOpcional('x'), { ok: false, valor: null });
  });

  it('normaliza y valida canales', () => {
    assert.deepEqual(core.normalizarCanales('app, EMAIL,app'), { ok: true, canales: ['app', 'email'], invalido: '' });
    assert.deepEqual(core.normalizarCanales(['push']), { ok: true, canales: ['push'], invalido: '' });
    assert.deepEqual(core.normalizarCanales(''), { ok: false, canales: [], invalido: '' });
    assert.deepEqual(core.normalizarCanales('app,sms'), { ok: false, canales: [], invalido: 'sms' });
  });

  it('valida parámetros por tipo y bordes', () => {
    assert.deepEqual(core.construirParametrosRegla({ tipo: 1, temperaturaMinimaC: '-2,5' }).parametros, { TemperaturaMinimaC: -2.5 });
    assert.equal(core.construirParametrosRegla({ tipo: 1, temperaturaMinimaC: '51' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 99 }).valido, false);

    const lluvia = core.construirParametrosRegla({ tipo: 2, lluviaAcumuladaMm: '20', probabilidadMinima: '70' });
    assert.equal(lluvia.valido, true);
    assert.deepEqual(lluvia.parametros, { LluviaAcumuladaMm: 20, ProbabilidadMinima: 70 });
    assert.equal(core.construirParametrosRegla({ tipo: 2 }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 2, lluviaAcumuladaMm: '-1' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 2, probabilidadMinima: '101' }).valido, false);

    const ventana = core.construirParametrosRegla({
      tipo: 3,
      vientoMaxKmH: '15',
      deltaTMin: '2',
      deltaTMax: '8',
      lluviaMaxMm: '0,5'
    });
    assert.equal(ventana.valido, true);
    assert.deepEqual(ventana.parametros, { VientoMaxKmH: 15, DeltaTMin: 2, DeltaTMax: 8, LluviaMaxMm: 0.5 });
    assert.equal(core.construirParametrosRegla({ tipo: 3, vientoMaxKmH: '201', deltaTMin: '0', deltaTMax: '3', lluviaMaxMm: '1' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 3, vientoMaxKmH: '10', deltaTMin: '5', deltaTMax: '3', lluviaMaxMm: '1' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 3, vientoMaxKmH: '10', deltaTMin: '0', deltaTMax: '3' }).valido, false);

    const recordatorio = core.construirParametrosRegla({
      tipo: 4,
      fechaHora: '2026-07-10T09:00',
      mensaje: ' Aplicar '
    });
    assert.equal(recordatorio.valido, true);
    assert.deepEqual(recordatorio.parametros, { FechaHora: '2026-07-10T09:00', Mensaje: 'Aplicar' });
    assert.equal(core.construirParametrosRegla({ tipo: 4, fechaHora: '2026-07-10T09:00', mensaje: '' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 4, fechaHora: '', mensaje: 'x' }).valido, false);

    const stock = core.construirParametrosRegla({ tipo: 5, idProducto: '7', umbral: '10,5', idDeposito: '3' });
    assert.equal(stock.valido, true);
    assert.deepEqual(stock.parametros, { IdProducto: 7, Umbral: 10.5, IdDeposito: 3 });
    const stockSinDep = core.construirParametrosRegla({ tipo: 5, idProducto: '7', umbral: '0' });
    assert.deepEqual(stockSinDep.parametros, { IdProducto: 7, Umbral: 0 });
    assert.equal(core.construirParametrosRegla({ tipo: 5, idProducto: '0', umbral: '4' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 5, idProducto: '7', umbral: '-1' }).valido, false);
    assert.equal(core.construirParametrosRegla({ tipo: 5, idProducto: '7', umbral: '1', idDeposito: 'x' }).valido, false);
  });

  it('construye payload de regla y rechaza errores de entrada', () => {
    const valido = core.construirPayloadRegla({
      id: '',
      descripcion: ' x ',
      tipo: 2,
      idCampo: '',
      idLote: '',
      canales: ['app'],
      lluviaAcumuladaMm: '10',
      activa: false
    });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, {
      id: 0,
      idCampo: null,
      idLote: null,
      tipo: 2,
      parametrosJson: '{"LluviaAcumuladaMm":10}',
      canales: 'app',
      activa: false,
      descripcion: 'x'
    });

    const invalido = core.construirPayloadRegla({
      id: 'abc',
      descripcion: 'x'.repeat(301),
      tipo: 1,
      idCampo: '0',
      idLote: 'x',
      canales: ['app', 'sms'],
      temperaturaMinimaC: ''
    });
    assert.equal(invalido.valido, false);
    assert.ok(invalido.errores.length >= 5);
    assert.equal(invalido.payload, null);
  });

  it('valida preferencias de canal y horario silencioso', () => {
    assert.equal(core.construirPayloadPreferencia({ canal: 'sms' }).valido, false);
    assert.equal(core.construirPayloadPreferencia({ canal: 'app', horaSilencioDesde: '22' }).valido, false);
    assert.equal(core.construirPayloadPreferencia({ canal: 'app', horaSilencioDesde: '24', horaSilencioHasta: '7' }).valido, false);
    assert.equal(core.construirPayloadPreferencia({ canal: 'app', horaSilencioDesde: '7,5', horaSilencioHasta: '9' }).valido, false);
    const sinHorario = core.construirPayloadPreferencia({ canal: 'push', activo: true });
    assert.deepEqual(sinHorario.payload, { canal: 'push', activo: true, horaSilencioDesde: null, horaSilencioHasta: null });
  });
});

describe('Alertas: render escapado y helpers', () => {
  it('escapa descripción, nombres y mensajes en filas de reglas e historial', () => {
    const fila = core.construirFilaRegla({
      id: 3,
      descripcion: '<img src=x onerror=alert(1)>',
      tipo: 1,
      canales: 'app,email',
      idCampo: 1,
      idLote: 2,
      activa: true
    }, {
      campos: [{ id: 1, nombre: '<b>Campo</b>' }],
      lotes: [{ id: 2, nombre: 'Lote "1"' }]
    });
    assert.equal(fila.includes('<img'), false);
    assert.ok(fila.includes('&lt;img src=x onerror=alert(1)&gt;'));
    assert.ok(fila.includes('&lt;b&gt;Campo&lt;/b&gt;'));
    assert.ok(fila.includes('Lote &quot;1&quot;'));
    assert.ok(fila.includes('Helada'));
    assert.ok(fila.includes('App, Email'));
    assert.ok(fila.includes('data-id="3"'));

    const historial = core.construirFilaHistorial({
      id: 1,
      tipo: 2,
      canal: 'push',
      estado: 1,
      mensaje: '<script>alert(1)</script>',
      error: 'x & y',
      fecha: '2026-07-10T07:00:00'
    });
    assert.equal(historial.includes('<script>'), false);
    assert.ok(historial.includes('&lt;script&gt;alert(1)&lt;/script&gt;'));
    assert.ok(historial.includes('x &amp; y'));
    assert.ok(historial.includes('Enviada'));
    assert.ok(historial.includes('2026-07-10 07:00'));
  });

  it('formatea tipo, canales, estados y ubicación', () => {
    assert.equal(core.formatearTipo(1), 'Helada');
    assert.equal(core.formatearTipo(5), 'Stock mínimo');
    assert.equal(core.formatearTipo(99), '-');
    assert.equal(core.formatearCanales('app, push, whatsapp'), 'App, Push, WhatsApp');
    assert.equal(core.formatearCanales(''), '-');
    assert.equal(core.formatearEstado(1), 'Enviada');
    assert.equal(core.formatearEstado(2), 'Error');
    assert.equal(core.formatearEstado(3), 'Omitida');
    assert.equal(core.formatearEstado(9), '-');
    assert.equal(core.nombreCampoLote({ idCampo: 1, idLote: 2 }, { campos: [{ id: 1, nombre: 'A' }], lotes: [{ id: 2, nombre: 'L' }] }), 'A / L');
    assert.equal(core.nombreCampoLote({ idCampo: 1 }, { campos: [{ id: 1, nombre: 'A' }], lotes: [] }), 'A');
    assert.equal(core.nombreCampoLote({ idLote: 2 }, { campos: [], lotes: [{ id: 2, nombre: 'L' }] }), 'L');
    assert.equal(core.nombreCampoLote({}, {}), 'Toda la licencia');
  });

  it('obtiene mensaje de error de respuesta o default', () => {
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: ' falla ' } }, 'x'), 'falla');
    assert.equal(core.obtenerMensajeError({ responseJSON: { Message: ' Falla ' } }, 'x'), 'Falla');
    assert.equal(core.obtenerMensajeError({ responseJSON: {} }, 'default'), 'default');
    assert.equal(core.obtenerMensajeError(null, 'default'), 'default');
  });

  it('la vista y el JS de push compartidos existen y push.js se carga en Alertas', () => {
    assert.ok(fuentePushVista.includes('~/js/views/push.js'));
    assert.ok(fuenteVista.includes('id="pushEstado"'));
    assert.ok(fuenteVista.includes('id="btnActivarPush"'));
    assert.ok(fuenteVista.includes('id="btnDesactivarPush"'));
  });
});
