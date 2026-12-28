'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

function leer(rutaRelativa) {
  return fs.readFileSync(path.join(RAIZ_WEB, rutaRelativa), 'utf8');
}

const vistaIndex = leer(path.join('Views', 'OrdenTrabajo', 'Index.cshtml'));
const vistaVer = leer(path.join('Views', 'OrdenTrabajo', 'Ver.cshtml'));
const jsIndex = leer(path.join('wwwroot', 'js', 'views', 'ordenTrabajo.js'));
const jsPublico = leer(path.join('wwwroot', 'js', 'views', 'ordenTrabajoPublico.js'));

const core = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'ordenTrabajo.js'));
const corePublico = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'ordenTrabajoPublico.js'));

describe('Órdenes de trabajo: contrato Razor, CSP y seguridad de scripts', () => {
  it('Index usa layout existente, antiforgery, script local versionado y modales de compartir', () => {
    assert.match(vistaIndex, /ViewData\["Title"\]\s*=/);
    assert.doesNotMatch(vistaIndex, /\bLayout\s*=|@section\s+Layout/);
    assert.match(vistaIndex, /@section\s+Scripts/);
    assert.match(vistaIndex, /@Html\.AntiForgeryToken\(\)/);
    assert.ok(vistaIndex.includes('<script src="~/js/views/ordenTrabajo.js" asp-append-version="true"></script>'));
    assert.match(vistaIndex, /id="modalOrden"/);
    assert.match(vistaIndex, /id="modalCompartirOrden"/);
    assert.match(vistaIndex, /btnExportarTrazabilidad/);
    assert.match(vistaIndex, /btnCopiarLinkOrden/);
    assert.match(vistaIndex, /btnCompartirWhatsAppOrden/);
    assert.match(vistaIndex, /btnCompartirEmailOrden/);
    assert.match(vistaIndex, /id="modalAdjuntosOrden"/);
    assert.match(vistaIndex, /id="formAdjuntoOrden"/);
    assert.match(vistaIndex, /id="adjuntoTipo"/);
    assert.match(vistaIndex, /id="adjuntoArchivo"/);
    assert.match(vistaIndex, /id="btnSubirAdjuntoOrden"/);
    assert.match(vistaIndex, /id="adjuntosOrdenBody"/);
    assert.match(vistaIndex, /type="file"/);
    assert.doesNotMatch(vistaIndex, /\son[a-z]+\s*=/i);
  });

  it('Ver es pública, noindex/no-store, antiforgery y script local versionado', () => {
    assert.match(vistaVer, /@model\s+AgroForm\.Business\.Contracts\.OrdenTrabajoPublicoDto/);
    assert.match(vistaVer, /Layout\s*=\s*null/);
    assert.match(vistaVer, /name="robots"\s+content="noindex, nofollow"/);
    assert.match(vistaVer, /name="referrer"\s+content="no-referrer"/);
    assert.match(vistaVer, /@Html\.AntiForgeryToken\(\)/);
    assert.ok(vistaVer.includes('<script src="~/js/views/ordenTrabajoPublico.js" asp-append-version="true"></script>'));
    assert.match(vistaVer, /id="formConfirmarOrden"/);
    assert.match(vistaVer, /data-token="@Model\.Token"/);
  });

  it('Las vistas no tienen scripts inline, on* inline, Html.Raw ni CDNs', () => {
    for (const vista of [vistaIndex, vistaVer]) {
      assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
      assert.doesNotMatch(vista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
      assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
      assert.doesNotMatch(vista, /@Html\.Raw/);
      assert.doesNotMatch(vista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    }
  });

  it('Los scripts usan $.ajax, escapan datos y no usan fetch/innerHTML/.html()', () => {
    assert.match(jsIndex, /\$\.ajax\s*\(/);
    assert.match(jsIndex, /escapeHtml\(/);
    assert.match(jsIndex, /mostrarExito\(/);
    assert.match(jsIndex, /mostrarError\(/);
    assert.match(jsIndex, /mostrarConfirmacion\(/);
    assert.match(jsIndex, /\/OrdenTrabajo\/Pdf\//);
    assert.match(jsIndex, /\/OrdenTrabajo\/ListarAdjuntos\//);
    assert.match(jsIndex, /\/OrdenTrabajo\/DescargarAdjunto\//);
    assert.match(jsIndex, /\/OrdenTrabajo\/SubirAdjunto/);
    assert.match(jsIndex, /\/OrdenTrabajo\/EliminarAdjunto\//);
    assert.match(jsIndex, /new FormData\(\)/);
    assert.match(jsIndex, /processData:\s*false/);
    assert.match(jsIndex, /contentType:\s*false/);
    assert.match(jsPublico, /\$\.ajax\s*\(/);
    assert.match(jsPublico, /X-CSRF-TOKEN/);
    for (const js of [jsIndex, jsPublico]) {
      assert.doesNotMatch(js, /\bfetch\s*\(/);
      assert.doesNotMatch(js, /\binnerHTML\b/);
      assert.doesNotMatch(js, /\.html\s*\(/);
      assert.doesNotMatch(js, /\son[a-z]+\s*=\s*["']/i);
      assert.doesNotMatch(js, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
      assert.doesNotMatch(js, /console\.log\s*\(/);
    }
  });

  it('Los scripts no exponen el token en logs ni interpolan datos del servidor sin escapar', () => {
    assert.doesNotMatch(jsIndex, /console\.(log|error|warn)\s*\([^)]*token/i);
    assert.doesNotMatch(jsPublico, /console\.(log|error|warn)\s*\(/);
    assert.doesNotMatch(jsIndex, /\$\{[^}]*\.nombre\s*\}/);
  });
});

describe('ordenTrabajo.js: lógica pura', () => {
  it('construye payload de orden válido con trim y sin campos de tenancy', () => {
    const resultado = core.construirPayloadOrden({
      id: '  ',
      idCampo: '4',
      idLote: '9',
      tipoLabor: '3',
      fechaPlanificada: '2026-12-26',
      observaciones: '  Aplicar temprano  ',
      condicionesTecnicas: '  Viento < 10 km/h  ',
      idLicencia: 77,
      idCampania: 88,
      idUsuarioResponsable: 99,
      detalles: [
        {
          idProducto: '5',
          productoTexto: '  ',
          dosis: '2,5',
          unidad: ' l/ha ',
          idDeposito: '3',
          observacion: '  '
        },
        {
          idProducto: '',
          productoTexto: '  Coadyuvante  ',
          dosis: '',
          unidad: '',
          idDeposito: '',
          observacion: '  Usar agua limpia  '
        }
      ]
    });

    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      id: 0,
      idCampo: 4,
      idLote: 9,
      tipoLabor: 3,
      fechaPlanificada: '2026-12-26',
      observaciones: 'Aplicar temprano',
      condicionesTecnicas: 'Viento < 10 km/h',
      detalles: [
        { idProducto: 5, productoTexto: null, dosis: 2.5, unidad: 'l/ha', idDeposito: 3, observacion: null },
        { idProducto: null, productoTexto: 'Coadyuvante', dosis: null, unidad: null, idDeposito: null, observacion: 'Usar agua limpia' }
      ]
    });
    assert.equal(resultado.payload.idLicencia, undefined);
    assert.equal(resultado.payload.idCampania, undefined);
    assert.equal(resultado.payload.idUsuarioResponsable, undefined);
  });

  it('rechaza orden con campaña faltante, tipo inválido, fecha inválida y detalle vacío', () => {
    const resultado = core.construirPayloadOrden({
      id: 'abc',
      idCampo: '',
      idLote: 'no',
      tipoLabor: 77,
      fechaPlanificada: '2026-02-30',
      observaciones: 'x'.repeat(2001),
      condicionesTecnicas: 'y'.repeat(1001),
      detalles: [
        null,
        { idProducto: 'no', productoTexto: '', dosis: 0, unidad: 'u'.repeat(31), idDeposito: '0', observacion: 'o'.repeat(501) }
      ]
    });

    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    const unido = resultado.errores.join(' | ');
    assert.ok(unido.includes('identificador'));
    assert.ok(unido.includes('campo'));
    assert.ok(unido.includes('lote'));
    assert.ok(unido.includes('tipo de labor'));
    assert.ok(unido.includes('fecha planificada'));
    assert.ok(unido.includes('observaciones'));
    assert.ok(unido.includes('condiciones técnicas'));
    assert.ok(unido.includes('línea 1'));
    assert.ok(unido.includes('línea 2'));
  });

  it('rechaza dosis negativa y producto texto largo', () => {
    const resultado = core.construirPayloadOrden({
      idCampo: 1,
      tipoLabor: 3,
      fechaPlanificada: '2026-12-26',
      detalles: [{ idProducto: null, productoTexto: 'p'.repeat(201), dosis: '-1' }]
    });
    assert.equal(resultado.valido, false);
    assert.ok(resultado.errores.some((e) => e.includes('dosis')));
    assert.ok(resultado.errores.some((e) => e.includes('200 caracteres')));
  });

  it('construye payload de enlace con vigencia opcional y rechaza rangos inválidos', () => {
    const valido = core.construirPayloadEnlace({ idOrdenTrabajo: '3', permiteConfirmar: true, diasVigencia: '' });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, { idOrdenTrabajo: 3, permiteConfirmar: true, diasVigencia: null });

    const conDias = core.construirPayloadEnlace({ idOrdenTrabajo: 3, permiteConfirmar: false, diasVigencia: '7' });
    assert.deepEqual(conDias.payload, { idOrdenTrabajo: 3, permiteConfirmar: false, diasVigencia: 7 });

    const invalido = core.construirPayloadEnlace({ idOrdenTrabajo: 0, permiteConfirmar: 'si', diasVigencia: '366' });
    assert.equal(invalido.valido, false);
    assert.ok(invalido.errores.some((e) => e.includes('orden')));
    assert.ok(invalido.errores.some((e) => e.includes('confirmar')));
    assert.ok(invalido.errores.some((e) => e.includes('365')));

    const noNumero = core.construirPayloadEnlace({ idOrdenTrabajo: 1, permiteConfirmar: true, diasVigencia: 'x' });
    assert.equal(noNumero.valido, false);
  });

  it('formatea fechas, tipos de labor y estados', () => {
    assert.equal(core.formatearFecha('2026-12-26'), '26/12/2026');
    assert.equal(core.formatearFecha(''), '-');
    assert.equal(core.formatearFecha('texto'), 'texto');
    assert.equal(core.nombreTipoLabor(3), 'Pulverizacion');
    assert.equal(core.nombreTipoLabor(99), 'Otras Labores');
    assert.equal(core.estadoInfo(1).nombre, 'Borrador');
    assert.equal(core.estadoInfo(3).clase, 'bg-success');
    assert.equal(core.estadoInfo(99).nombre, 'Desconocido');
  });

  it('extrae mensajes de error de respuestas JSON', () => {
    assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error de validación' } }, 'x'), 'Error de validación');
    assert.equal(core.obtenerMensajeError({ responseJSON: { Message: 'Mayúscula' } }, 'x'), 'Mayúscula');
    assert.equal(core.obtenerMensajeError({}, 'por defecto'), 'por defecto');
    assert.equal(core.obtenerMensajeError(null, 'por defecto'), 'por defecto');
  });

  it('formatea tamaños, tipos de adjunto y valida el payload de adjunto', () => {
    assert.equal(core.formatearBytes(0), '0 B');
    assert.equal(core.formatearBytes(1024), '1,0 KB');
    assert.equal(core.formatearBytes(2097152), '2,00 MB');
    assert.equal(core.formatearBytes(null), '-');
    assert.equal(core.nombreTipoAdjunto('croquis'), 'Croquis');
    assert.equal(core.nombreTipoAdjunto('desconocido'), 'desconocido');
    assert.equal(core.nombreTipoAdjunto(''), 'Otro');

    const valido = core.validarAdjunto({
      idOrdenTrabajo: '5',
      tipo: ' Croquis ',
      nombreArchivo: '  croquis.png  ',
      tamanoBytes: '2048',
      maxBytes: 2097152
    });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, {
      idOrdenTrabajo: 5,
      tipo: 'croquis',
      nombreArchivo: 'croquis.png',
      tamanoBytes: 2048
    });

    const invalido = core.validarAdjunto({
      idOrdenTrabajo: '0',
      tipo: 'exe',
      nombreArchivo: '',
      tamanoBytes: 0,
      maxBytes: 100
    });
    assert.equal(invalido.valido, false);
    assert.ok(invalido.errores.some((e) => e.includes('orden')));
    assert.ok(invalido.errores.some((e) => e.includes('tipo de adjunto')));
    assert.ok(invalido.errores.some((e) => e.includes('archivo')));

    const grande = core.validarAdjunto({
      idOrdenTrabajo: 5,
      tipo: 'foto',
      nombreArchivo: 'foto.jpg',
      tamanoBytes: 200,
      maxBytes: 100
    });
    assert.equal(grande.valido, false);
    assert.ok(grande.errores.some((e) => e.includes('tamaño máximo')));
  });
});

describe('ordenTrabajoPublico.js: lógica pura', () => {
  it('construye payload de confirmación válido y rechaza fecha u observaciones inválidas', () => {
    const valido = corePublico.construirPayloadConfirmacion({
      fechaReal: '2026-12-26',
      observaciones: '  Aplicado completo  '
    });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, { fechaReal: '2026-12-26', observaciones: 'Aplicado completo' });

    const sinObs = corePublico.construirPayloadConfirmacion({ fechaReal: '2026-12-26', observaciones: '  ' });
    assert.deepEqual(sinObs.payload, { fechaReal: '2026-12-26', observaciones: null });

    const invalido = corePublico.construirPayloadConfirmacion({
      fechaReal: '2026-02-30',
      observaciones: 'o'.repeat(1001)
    });
    assert.equal(invalido.valido, false);
    assert.ok(invalido.errores.some((e) => e.includes('fecha real')));
    assert.ok(invalido.errores.some((e) => e.includes('1000')));
  });

  it('interpreta respuestas de confirmación exitosas, idempotentes y con error', () => {
    const ok = corePublico.interpretarRespuestaConfirmar({
      success: true,
      message: 'Orden confirmada',
      object: { yaConfirmada: false, idLaborGenerada: 15, estadoNombre: 'Confirmada' }
    });
    assert.equal(ok.ok, true);
    assert.equal(ok.yaConfirmada, false);
    assert.equal(ok.idLaborGenerada, 15);
    assert.equal(ok.estadoNombre, 'Confirmada');

    const idempotente = corePublico.interpretarRespuestaConfirmar({
      success: true,
      object: { yaConfirmada: true, mensaje: 'Ya confirmada' }
    });
    assert.equal(idempotente.ok, true);
    assert.equal(idempotente.yaConfirmada, true);
    assert.equal(idempotente.mensaje, 'Ya confirmada');

    const error = corePublico.interpretarRespuestaConfirmar({ success: false, message: 'Campaña cerrada' });
    assert.equal(error.ok, false);
    assert.equal(error.mensaje, 'Campaña cerrada');

    const errorSinMensaje = corePublico.interpretarRespuestaConfirmar(null);
    assert.equal(errorSinMensaje.ok, false);
    assert.ok(errorSinMensaje.mensaje.includes('No se pudo confirmar'));
  });

  it('devuelve mensaje genérico para 404 y mensajes controlados para 400', () => {
    assert.equal(
      corePublico.obtenerMensajeError({ status: 404 }, 'x'),
      'El enlace no existe o ya no está disponible.'
    );
    assert.equal(
      corePublico.obtenerMensajeError({ status: 400, responseJSON: { message: 'Enlace sin permiso' } }, 'x'),
      'Enlace sin permiso'
    );
    assert.equal(corePublico.obtenerMensajeError({ status: 500 }, 'No se pudo confirmar'), 'No se pudo confirmar');
  });
});
