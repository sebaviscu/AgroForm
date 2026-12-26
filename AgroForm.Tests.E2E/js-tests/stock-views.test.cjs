'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

const VISTAS = [
  ['Deposito', 'deposito.js'],
  ['Producto', 'producto.js'],
  ['CompraProducto', 'compraProducto.js'],
  ['MovimientoStock', 'movimientoStock.js']
];

function leerVista(carpeta) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'Views', carpeta, 'Index.cshtml'), 'utf8');
}

function leerJs(archivo) {
  return fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', archivo), 'utf8');
}

const depositoCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'deposito.js'));
const productoCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'producto.js'));
const compraCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'compraProducto.js'));
const stockCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'movimientoStock.js'));

describe('Vistas de stock: contrato Razor, CSP y scripts', () => {
  for (const [carpeta, archivoJs] of VISTAS) {
    it(`${carpeta}: usa layout existente, Scripts versionados y antiforgery`, () => {
      const vista = leerVista(carpeta);
      assert.match(vista, /ViewData\["Title"\]\s*=/);
      assert.doesNotMatch(vista, /\bLayout\s*=|@section\s+Layout/);
      assert.match(vista, /@section\s+Scripts/);
      assert.match(vista, /@Html\.AntiForgeryToken\(\)/);
      assert.ok(
        vista.includes(`<script src="~/js/views/${archivoJs}" asp-append-version="true"></script>`),
        `${carpeta} debe cargar su JS local versionado`
      );
    });

    it(`${carpeta}: sin scripts inline, on* inline, CDN ni Html.Raw`, () => {
      const vista = leerVista(carpeta);
      assert.doesNotMatch(vista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
      assert.doesNotMatch(vista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
      assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
      assert.doesNotMatch(vista, /@Html\.Raw/);
      assert.doesNotMatch(vista, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    });

    it(`${archivoJs}: usa $.ajax, escapeHtml y helpers globales, sin fetch/innerHTML ni CDN`, () => {
      const js = leerJs(archivoJs);
      assert.match(js, /\$\.ajax\s*\(/);
      assert.match(js, /escapeHtml\(/);
      assert.match(js, /mostrarExito\(/);
      assert.match(js, /mostrarError\(/);
      assert.doesNotMatch(js, /\bfetch\s*\(/);
      assert.doesNotMatch(js, /\binnerHTML\b/);
      assert.doesNotMatch(js, /\.html\s*\(/);
      assert.doesNotMatch(js, /\son[a-z]+\s*=\s*["']/i);
      assert.doesNotMatch(js, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
    });
  }

  it('MovimientoStock: muestra el indicador visible Stock negativo y advierte stock <= mínimo', () => {
    const vista = leerVista('MovimientoStock');
    const js = leerJs('movimientoStock.js');
    assert.ok(vista.includes('Stock negativo'));
    assert.ok(js.includes('Stock negativo'));
    assert.match(js, /bg-danger/);
    assert.match(js, /Stock bajo mínimo/);
    assert.match(js, /clasificarStock/);
  });

  it('CompraProducto: advierte impacto en stock y gasto de campaña sin duplicar costos', () => {
    const vista = leerVista('CompraProducto');
    assert.match(vista, /stock del depósito/i);
    assert.match(vista, /gasto de campaña/i);
    assert.match(vista, /no se duplica el costo/i);
    assert.match(vista, /campaña activa/i);
    assert.match(vista, /modalDetalleCompra/);
    assert.match(vista, /detalleCompraBody/);
  });

  it('Producto: enlaza al stock por depósito y consulta /MovimientoStock/GetStock', () => {
    const vista = leerVista('Producto');
    const js = leerJs('producto.js');
    assert.ok(vista.includes('/MovimientoStock/Index'));
    assert.ok(js.includes('/MovimientoStock/GetStock'));
    assert.match(js, /calcularStockPorProducto/);
  });

  it('Deposito y Producto: eliminar/desactivar con confirmación', () => {
    const jsDeposito = leerJs('deposito.js');
    const jsProducto = leerJs('producto.js');
    assert.match(jsDeposito, /mostrarConfirmacion\(/);
    assert.match(jsProducto, /mostrarConfirmacion\(/);
    assert.match(jsDeposito, /\/Deposito\/Delete\//);
    assert.match(jsProducto, /\/Producto\/Delete\//);
  });

  it('MovimientoStock: formularios de Ajuste y Transferencia con motivo/validación', () => {
    const vista = leerVista('MovimientoStock');
    const js = leerJs('movimientoStock.js');
    assert.match(vista, /modalAjusteStock/);
    assert.match(vista, /modalTransferenciaStock/);
    assert.match(vista, /Cantidad firmada/);
    assert.match(vista, /Motivo/);
    assert.ok(js.includes('/MovimientoStock/Ajuste'));
    assert.ok(js.includes('/MovimientoStock/Transferencia'));
    assert.ok(js.includes('/MovimientoStock/Buscar'));
  });
});

describe('Deposito: lógica pura', () => {
  it('construye el payload con campos permitidos y trim', () => {
    const resultado = depositoCore.construirPayloadDeposito({
      id: ' 4 ',
      nombre: '  Sucursal norte  ',
      direccion: '  Ruta 9  ',
      observacion: '  ',
      activo: false,
      esPredeterminado: true,
      idLicencia: 99
    });
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      id: 4,
      nombre: 'Sucursal norte',
      direccion: 'Ruta 9',
      observacion: null,
      activo: false,
      esPredeterminado: true
    });
    assert.equal(resultado.payload.idLicencia, undefined);
  });

  it('rechaza nombre vacío e id inválido', () => {
    const resultado = depositoCore.construirPayloadDeposito({ id: 'abc', nombre: '   ' });
    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.equal(resultado.errores.length, 2);
  });
});

describe('Producto: lógica pura', () => {
  it('parsearNumero acepta coma decimal y entero con miles, rechaza basura', () => {
    assert.equal(productoCore.parsearNumero('1.234,56'), 1234.56);
    assert.equal(productoCore.parsearNumero(' 12,5 '), 12.5);
    assert.equal(productoCore.parsearNumero('12.5'), 12.5);
    assert.equal(productoCore.parsearNumero('abc'), null);
    assert.equal(productoCore.parsearNumero(''), null);
    assert.equal(productoCore.formatearMonto('1234,5'), '1.234,50');
    assert.equal(productoCore.formatearMonto(-0.001), '0,00');
  });

  it('suma stock por producto y clasifica negativo/bajo/normal', () => {
    const mapa = productoCore.calcularStockPorProducto([
      { idProducto: 1, cantidad: 10 },
      { idProducto: '1', cantidad: '-12,5' },
      { idProducto: 2, cantidad: 5 },
      { idProducto: 3, cantidad: null }
    ]);
    assert.deepEqual(mapa, { 1: -2.5, 2: 5 });
    assert.equal(productoCore.clasificarStock(-2.5, null), 'negativo');
    assert.equal(productoCore.clasificarStock(5, 5), 'bajo');
    assert.equal(productoCore.clasificarStock(5.01, 5), 'normal');
    assert.equal(productoCore.clasificarStock(5, null), 'normal');
  });

  it('construye payload de producto válido sin campos de tenancy', () => {
    const resultado = productoCore.construirPayloadProducto({
      id: '',
      nombre: ' Glifosato ',
      tipo: '1',
      idUnidadMedida: '3',
      idCatalogo: '',
      stockMinimo: '10,5',
      costoReferencia: '0',
      observacion: '  ',
      activo: true,
      idLicencia: 7
    });
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      id: 0,
      nombre: 'Glifosato',
      tipo: 1,
      idUnidadMedida: 3,
      idCatalogo: null,
      stockMinimo: 10.5,
      costoReferencia: 0,
      observacion: null,
      registroSENASA: null,
      principioActivo: null,
      carenciaDias: null,
      periodoReingresoHoras: null,
      activo: true
    });
    assert.equal(resultado.payload.idLicencia, undefined);
  });

  it('rechaza tipo inválido, stock mínimo negativo y costo no numérico', () => {
    const resultado = productoCore.construirPayloadProducto({
      id: 1,
      nombre: 'Urea',
      tipo: 77,
      stockMinimo: -1,
      costoReferencia: 'x'
    });
    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.ok(resultado.errores.some((e) => e.includes('tipo de producto')));
    assert.ok(resultado.errores.some((e) => e.includes('stock mínimo')));
    assert.ok(resultado.errores.some((e) => e.includes('costo de referencia')));
  });
});

describe('CompraProducto: lógica pura', () => {
  it('calcula subtotales y total aceptando coma decimal', () => {
    assert.equal(compraCore.calcularSubtotal('2,5', '100,50'), 251.25);
    assert.equal(compraCore.calcularSubtotal('0', 100), null);
    assert.equal(compraCore.calcularSubtotal('2', '-1'), null);
    assert.equal(compraCore.calcularTotalCompra([
      { cantidad: 2, precioUnitario: 100 },
      { cantidad: '1,5', precioUnitario: '10,10' },
      { cantidad: 'x', precioUnitario: 5 }
    ]), 215.15);
    assert.equal(compraCore.formatearARS(1234.5), '$ 1.234,50');
    assert.equal(compraCore.formatearUSD(-12.3), 'US$ -12,30');
  });

  it('arma payload de compra con fecha, depósito, moneda y detalles sin totales', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-12-22',
      proveedor: ' Agro SRL ',
      numeroComprobante: ' A-001 ',
      observacion: ' ',
      idDeposito: '2',
      esDolar: true,
      idCampania: 99,
      idLicencia: 88,
      total: 999999,
      detalles: [
        { idProducto: '5', cantidad: '2,5', precioUnitario: '100,50', subtotal: 1, idCompraProducto: 7 }
      ]
    });
    assert.equal(resultado.valido, true);
    assert.deepEqual(resultado.payload, {
      fecha: '2026-12-22',
      proveedor: 'Agro SRL',
      numeroComprobante: 'A-001',
      numeroRemito: null,
      fechaRemito: null,
      observacion: null,
      idDeposito: 2,
      esDolar: true,
      detalles: [{ idProducto: 5, cantidad: 2.5, precioUnitario: 100.5 }]
    });
    assert.equal(resultado.payload.idCampania, undefined);
    assert.equal(resultado.payload.detalles[0].subtotal, undefined);
  });

  it('rechaza compra sin detalles, fecha inválida o moneda no booleana', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-02-30',
      idDeposito: 0,
      esDolar: 'true',
      detalles: []
    });
    assert.equal(resultado.valido, false);
    assert.equal(resultado.payload, null);
    assert.ok(resultado.errores.some((e) => e.includes('fecha')));
    assert.ok(resultado.errores.some((e) => e.includes('depósito')));
    assert.ok(resultado.errores.some((e) => e.includes('moneda')));
    assert.ok(resultado.errores.some((e) => e.includes('línea de detalle')));
  });

  it('valida línea con producto faltante y precio cero', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-12-22',
      idDeposito: 1,
      esDolar: false,
      detalles: [{ idProducto: '', cantidad: 2, precioUnitario: 0 }]
    });
    assert.equal(resultado.valido, false);
    assert.ok(resultado.errores.some((e) => e.includes('Seleccioná un producto en la línea 1')));
    assert.ok(resultado.errores.some((e) => e.includes('precio unitario de la línea 1')));
  });
});

describe('MovimientoStock: lógica pura', () => {
  it('valida ajuste con cantidad firmada y motivo obligatorio', () => {
    const valido = stockCore.validarAjuste({
      idProducto: '2',
      idDeposito: '3',
      cantidad: '-12,5',
      observacion: '  Rotura  ',
      idCampania: 9
    });
    assert.equal(valido.valido, true);
    assert.deepEqual(valido.payload, {
      idProducto: 2,
      idDeposito: 3,
      cantidad: -12.5,
      observacion: 'Rotura'
    });
    assert.equal(valido.payload.idCampania, undefined);

    const cero = stockCore.validarAjuste({ idProducto: 2, idDeposito: 3, cantidad: '0', observacion: 'x' });
    assert.equal(cero.valido, false);
    assert.ok(cero.errores.some((e) => e.includes('distinta de cero')));

    const sinMotivo = stockCore.validarAjuste({ idProducto: 2, idDeposito: 3, cantidad: '5', observacion: '   ' });
    assert.equal(sinMotivo.valido, false);
    assert.ok(sinMotivo.errores.some((e) => e.includes('motivo')));
  });

  it('valida transferencia entre depósitos distintos y cantidad > 0', () => {
    const valida = stockCore.validarTransferencia({
      idProducto: '1',
      idDepositoOrigen: '2',
      idDepositoDestino: '3',
      cantidad: '4,25',
      observacion: ' '
    });
    assert.equal(valida.valido, true);
    assert.deepEqual(valida.payload, {
      idProducto: 1,
      idDepositoOrigen: 2,
      idDepositoDestino: 3,
      cantidad: 4.25,
      observacion: null
    });

    const mismoDeposito = stockCore.validarTransferencia({
      idProducto: 1,
      idDepositoOrigen: 2,
      idDepositoDestino: 2,
      cantidad: 1
    });
    assert.equal(mismoDeposito.valido, false);
    assert.ok(mismoDeposito.errores.some((e) => e.includes('distintos')));

    const negativa = stockCore.validarTransferencia({
      idProducto: 1,
      idDepositoOrigen: 2,
      idDepositoDestino: 3,
      cantidad: '-1'
    });
    assert.equal(negativa.valido, false);
    assert.ok(negativa.errores.some((e) => e.includes('mayor a cero')));
  });

  it('clasifica stock y formatea cantidades firmadas / tipos de movimiento', () => {
    assert.equal(stockCore.clasificarStock(-0.5, 10), 'negativo');
    assert.equal(stockCore.clasificarStock(10, 10), 'bajo');
    assert.equal(stockCore.clasificarStock(10.01, 10), 'normal');
    assert.equal(stockCore.formatearCantidadFirmada(5), '+5,00');
    assert.equal(stockCore.formatearCantidadFirmada(-2.5), '-2,50');
    assert.equal(stockCore.tipoMovimientoInfo(1).nombre, 'Compra');
    assert.equal(stockCore.tipoMovimientoInfo(4).nombre, 'Transferencia');
    assert.equal(stockCore.tipoMovimientoInfo(99).nombre, 'Desconocido');
  });
});
