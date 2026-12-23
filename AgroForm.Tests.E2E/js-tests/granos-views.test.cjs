'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

function leerVista(carpeta) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'Views', carpeta, 'Index.cshtml'), 'utf8');
}

function leerJs(archivo) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', archivo), 'utf8');
}

const ventaCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'ventaGrano.js'));
const precioCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'precioMercado.js'));

describe('Vista VentaGrano: Razor, CSP y JS', () => {
  const vista = leerVista('VentaGrano');
  const js = leerJs('ventaGrano.js');

  it('carga el JS local versionado y usa antiforgery/layout existente', () => {
    assert.match(vista, /ViewData\["Title"\]\s*=\s*"Ventas de grano"/);
    assert.doesNotMatch(vista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(vista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(vista, /@section\s+Scripts/);
    assert.ok(vista.includes('<script src="~/js/views/ventaGrano.js" asp-append-version="true"></script>'));
  });

  it('cumple CSP: sin scripts inline, on*, CDN ni Html.Raw', () => {
    assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vista, /@Html\.Raw/);
    assert.doesNotMatch(vista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  it('incluye resumen, catálogo, precio de mercado y anulación con motivo', () => {
    assert.ok(vista.includes('/PrecioMercado/Index'));
    assert.ok(vista.includes('Usar precio de mercado'));
    assert.match(vista, /modalAnularVenta/);
    assert.match(vista, /motivo/i);
    assert.match(vista, /tbodyResumenCultivo/);
    assert.match(vista, /tbodyResumenLote/);
  });

  it('el JS usa $.ajax, endpoints correctos, escapeHtml y helpers, sin fetch/innerHTML', () => {
    assert.match(js, /\$\.ajax\s*\(/);
    assert.match(js, /escapeHtml\(/);
    assert.match(js, /mostrarExito\(/);
    assert.match(js, /mostrarError\(/);
    assert.doesNotMatch(js, /\bfetch\s*\(/);
    assert.doesNotMatch(js, /\binnerHTML\b/);
    assert.doesNotMatch(js, /\.html\s*\(/);
    assert.doesNotMatch(js, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.ok(js.includes('/VentaGrano/GetAll'));
    assert.ok(js.includes('/VentaGrano/Create'));
    assert.ok(js.includes('/VentaGrano/Update'));
    assert.ok(js.includes('/VentaGrano/Anular'));
    assert.ok(js.includes('/VentaGrano/Resumen'));
    assert.ok(js.includes('/PrecioMercado/Referencia'));
    assert.ok(js.includes('/Cultivo/GetVisible'));
    assert.ok(js.includes('/Lote/GetAll'));
    assert.ok(js.includes('Usar precio de mercado'));
  });

  it('no llama directo a granos.ar desde el navegador', () => {
    assert.doesNotMatch(js, /https?:\/\/[^'"\s]*granos\.ar/i);
    assert.doesNotMatch(js, /workers\.dev/i);
    assert.doesNotMatch(js, /granosar\.lfcaucino/i);
  });
});

describe('VentaGrano: lógica pura', () => {
  it('calcula total en toneladas y kilogramos', () => {
    assert.equal(ventaCore.calcularTotalVenta(10, 1, 300000), 3000000);
    assert.equal(ventaCore.calcularTotalVenta('500', '2', '300'), 150);
    assert.equal(ventaCore.calcularTotalVenta('0', 1, 100), null);
    assert.equal(ventaCore.calcularTotalVenta(10, 9, 100), null);
  });

  it('formatea cantidades de venta con unidad', () => {
    assert.equal(ventaCore.formatearCantidadVenta(10, 1), '10,00 tn');
    assert.equal(ventaCore.formatearCantidadVenta(500, 2), '500,00 kg (0,50 tn)');
    assert.equal(ventaCore.formatearCantidadVenta(null, 1), '-');
  });

  it('valida venta y arma payload permitido sin campos de tenancy', () => {
    const resultado = ventaCore.validarVenta({
      id: '0',
      fecha: '2026-12-22',
      idCultivo: '3',
      idLote: '8',
      cantidad: '10,5',
      unidad: '1',
      precioTonelada: '300000',
      esDolar: false,
      comprador: '  Molino Sur ',
      observacion: ' ',
      idCampania: 44,
      idLicencia: 55,
      totalARS: 1
    });
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      id: 0,
      fecha: '2026-12-22',
      idCultivo: 3,
      idLote: 8,
      cantidad: 10.5,
      unidad: 1,
      precioTonelada: 300000,
      esDolar: false,
      comprador: 'Molino Sur',
      observacion: null
    });
    assert.equal(resultado.payload.idCampania, undefined);
    assert.equal(resultado.payload.idLicencia, undefined);
  });

  it('rechaza venta con fecha inválida, cultivo faltante, lote inválido o sin moneda booleana', () => {
    const resultado = ventaCore.validarVenta({
      fecha: '2026-02-30',
      idCultivo: '',
      idLote: 'x',
      cantidad: '0',
      unidad: '5',
      precioTonelada: '-1',
      esDolar: 'no'
    });
    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.ok(resultado.errores.some((e) => e.includes('fecha')));
    assert.ok(resultado.errores.some((e) => e.includes('cultivo')));
    assert.ok(resultado.errores.some((e) => e.includes('lote')));
    assert.ok(resultado.errores.some((e) => e.includes('cantidad')));
    assert.ok(resultado.errores.some((e) => e.includes('unidad')));
    assert.ok(resultado.errores.some((e) => e.includes('precio')));
    assert.ok(resultado.errores.some((e) => e.includes('moneda')));
  });

  it('valida anulación con motivo obligatorio y longitud máxima', () => {
    const valida = ventaCore.validarAnulacion({ id: '5', motivo: '  Error de carga  ' });
    assert.deepEqual(valida, { valido: true, errores: [], payload: { id: 5, motivo: 'Error de carga' } });

    const sinMotivo = ventaCore.validarAnulacion({ id: 5, motivo: '   ' });
    assert.equal(sinMotivo.valido, false);
    assert.ok(sinMotivo.errores.some((e) => e.includes('motivo')));

    const larga = ventaCore.validarAnulacion({ id: 5, motivo: 'x'.repeat(301) });
    assert.equal(larga.valido, false);
  });
});

describe('Vista PrecioMercado: Razor, CSP, atribución y botón Actualizar por rol', () => {
  const vista = leerVista('PrecioMercado');
  const js = leerJs('precioMercado.js');

  it('carga el JS local versionado y usa antiforgery/layout existente', () => {
    assert.match(vista, /ViewData\["Title"\]\s*=\s*"Precios de mercado"/);
    assert.doesNotMatch(vista, /\bLayout\s*=|@section\s+Layout/);
    assert.match(vista, /@Html\.AntiForgeryToken\(\)/);
    assert.match(vista, /@section\s+Scripts/);
    assert.ok(vista.includes('<script src="~/js/views/precioMercado.js" asp-append-version="true"></script>'));
  });

  it('cumple CSP: sin scripts inline, on*, CDN ni Html.Raw', () => {
    assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(vista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vista, /@Html\.Raw/);
    assert.doesNotMatch(vista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
  });

  it('muestra atribución visible de granos.ar y disclaimer financiero', () => {
    assert.match(vista, /Datos de mercado: granos\.ar/);
    assert.match(vista, /No es asesoramiento financiero/);
    assert.match(vista, /Verificar en fuente original/i);
    assert.match(vista, /https:\/\/granos\.ar/);
    assert.match(vista, /rel="noopener noreferrer"/);
  });

  it('incluye pizarra, histórico, dólar, FAS y botón Actualizar con data-role', () => {
    assert.match(vista, /data-role="@rol"/);
    assert.match(vista, /id="btnActualizarPrecios"/);
    assert.match(vista, /btnActualizarPrecios[^>]*d-none/);
    assert.match(vista, /id="tblPizarra"/);
    assert.match(vista, /id="tblDolar"/);
    assert.match(vista, /id="tblFas"/);
    assert.match(vista, /id="tblHistorico"/);
    assert.match(vista, /id="historicoCultivo"/);
    assert.match(vista, /id="btnConsultarHistorico"/);
  });

  it('el JS consulta solo endpoints del backend, usa $.ajax y helpers, sin fetch/innerHTML', () => {
    assert.match(js, /\$\.ajax\s*\(/);
    assert.match(js, /mostrarExito\(/);
    assert.match(js, /mostrarError\(/);
    assert.match(js, /\.text\(/);
    assert.doesNotMatch(js, /\bfetch\s*\(/);
    assert.doesNotMatch(js, /\binnerHTML\b/);
    assert.doesNotMatch(js, /\.html\s*\(/);
    assert.doesNotMatch(js, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    assert.doesNotMatch(js, /\bfetch\s*\(\s*['"]https?:\/\//);
    assert.doesNotMatch(js, /https:\/\/granos\.ar/);
    assert.ok(js.includes('/PrecioMercado/Pizarra'));
    assert.ok(js.includes('/PrecioMercado/Historico'));
    assert.ok(js.includes('/PrecioMercado/Dolar'));
    assert.ok(js.includes('/PrecioMercado/FasTeorico'));
    assert.ok(js.includes('/PrecioMercado/Actualizar'));
    assert.match(js, /type:\s*'POST'/);
    assert.match(js, /data-role/);
    assert.match(js, /esRolAdmin/);
    assert.match(js, /d-none/);
  });

  it('maneja desactualizado, error controlado y min/máx del histórico', () => {
    assert.match(js, /desactualizado/);
    assert.match(js, /mensajeError/);
    assert.match(js, /resumenSerie/);
    assert.match(js, /historicoMin/);
    assert.match(js, /historicoMax/);
    assert.match(js, /avisoDesactualizado/);
  });
});

describe('PrecioMercado: lógica pura', () => {
  it('formatea ARS/USD/porcentaje y fechas', () => {
    assert.equal(precioCore.formatearARS(1234.5), '$ 1.234,50');
    assert.equal(precioCore.formatearUSD(356.39), 'US$ 356,39');
    assert.equal(precioCore.formatearPorcentaje(-0.52), '-0,52 %');
    assert.equal(precioCore.formatearPorcentaje(1.2), '+1,20 %');
    assert.equal(precioCore.formatearFecha('2026-12-22'), '22/12/2026');
    assert.equal(precioCore.formatearFechaHora('2026-12-22T09:05:00'), '22/12/2026 09:05');
  });

  it('normaliza y nombra cultivos', () => {
    assert.equal(precioCore.normalizarCultivo(' Maíz '), 'maiz');
    assert.equal(precioCore.nombreCultivo('maiz'), 'Maíz');
    assert.equal(precioCore.nombreCultivo('soja'), 'Soja');
    assert.equal(precioCore.nombreCultivo('trigo'), 'Trigo');
    assert.equal(precioCore.nombreCultivo('girasol'), 'Girasol');
    assert.equal(precioCore.nombreCultivo(''), '-');
    assert.equal(precioCore.nombreCultivo('arroz'), 'Arroz');
  });

  it('calcula min/max/promedio/último del histórico ignorando nulos y ordenando fechas', () => {
    const serie = [
      { fecha: '2026-12-20', preciosArsTn: { soja: 580000, maiz: 500000 } },
      { fecha: '2026-12-18', preciosArsTn: { soja: null, maiz: 490000 } },
      { fecha: '2026-12-19', preciosArsTn: { soja: '570000', maiz: 'x' } },
      { fecha: '2026-12-21', preciosArsTn: { soja: 590000.5 } },
      null,
      { fecha: '2026-12-22', preciosArsTn: {} }
    ];
    const resumen = precioCore.resumenSerie(serie, 'Soja');
    assert.equal(resumen.cantidad, 3);
    assert.equal(resumen.minimo, 570000);
    assert.equal(resumen.maximo, 590000.5);
    assert.equal(resumen.promedio, 580000.17);
    assert.equal(resumen.ultimo, 590000.5);
    assert.equal(resumen.fechaUltimo, '2026-12-21');

    const vacio = precioCore.resumenSerie([], 'soja');
    assert.equal(vacio.cantidad, 0);
    assert.equal(vacio.minimo, null);
    assert.equal(vacio.maximo, null);
    assert.equal(vacio.promedio, null);
    assert.equal(vacio.ultimo, null);
    assert.deepEqual(vacio.puntos, []);
  });

  it('clasifica variación y determina rol admin', () => {
    assert.equal(precioCore.variacionClase(1), 'text-success');
    assert.equal(precioCore.variacionClase(-1), 'text-danger');
    assert.equal(precioCore.variacionClase(0), 'text-muted');
    assert.equal(precioCore.variacionClase(null), 'text-muted');

    assert.equal(precioCore.esRolAdmin('0'), true);
    assert.equal(precioCore.esRolAdmin('2'), true);
    assert.equal(precioCore.esRolAdmin('1'), false);
    assert.equal(precioCore.esRolAdmin(''), false);
    assert.equal(precioCore.esRolAdmin(undefined), false);
  });

  it('extrae mensajes de error de respuestas JSON', () => {
    assert.equal(precioCore.extraerMensajeError({ responseJSON: { message: 'Fallo de API' } }, 'Defecto'), 'Fallo de API');
    assert.equal(precioCore.extraerMensajeError({ responseJSON: {} }, 'Defecto'), 'Defecto');
    assert.equal(precioCore.extraerMensajeError(null, 'Defecto'), 'Defecto');
  });
});
