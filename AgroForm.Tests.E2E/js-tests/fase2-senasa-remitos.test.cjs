'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');

function leer(rutaRelativa) {
  return fs.readFileSync(path.join(RAIZ_WEB, rutaRelativa), 'utf8');
}

const vistaProducto = leer(path.join('Views', 'Producto', 'Index.cshtml'));
const vistaCompra = leer(path.join('Views', 'CompraProducto', 'Index.cshtml'));
const jsProducto = leer(path.join('wwwroot', 'js', 'views', 'producto.js'));
const jsCompra = leer(path.join('wwwroot', 'js', 'views', 'compraProducto.js'));

const productoCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'producto.js'));
const compraCore = require(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'compraProducto.js'));

describe('SENASA en Producto: vista y lógica pura', () => {
  it('la vista expone los campos SENASA con longitudes y no negativos', () => {
    for (const id of ['productoRegistroSENASA', 'productoPrincipioActivo', 'productoCarenciaDias', 'productoPeriodoReingresoHoras']) {
      assert.ok(vistaProducto.includes(`id="${id}"`), `falta ${id}`);
    }
    assert.match(vistaProducto, /id="productoRegistroSENASA"[^>]*maxlength="50"/);
    assert.match(vistaProducto, /id="productoPrincipioActivo"[^>]*maxlength="200"/);
    assert.match(vistaProducto, /id="productoCarenciaDias"[^>]*min="0"/);
    assert.match(vistaProducto, /id="productoPeriodoReingresoHoras"[^>]*min="0"/);
  });

  it('el payload de producto incluye los campos SENASA normalizados y sin tenancy', () => {
    const resultado = productoCore.construirPayloadProducto({
      id: '2',
      nombre: ' Glifosato ',
      tipo: '1',
      stockMinimo: '',
      costoReferencia: '',
      observacion: '',
      registroSENASA: ' 12345-AB ',
      principioActivo: '  Glifosato sal potásico  ',
      carenciaDias: ' 14 ',
      periodoReingresoHoras: '24',
      activo: true,
      idLicencia: 9
    });

    assert.equal(resultado.valido, true);
    assert.equal(resultado.payload.registroSENASA, '12345-AB');
    assert.equal(resultado.payload.principioActivo, 'Glifosato sal potásico');
    assert.equal(resultado.payload.carenciaDias, 14);
    assert.equal(resultado.payload.periodoReingresoHoras, 24);
    assert.equal(resultado.payload.idLicencia, undefined);
  });

  it('acepta carencia y reingreso en cero o vacíos', () => {
    const cero = productoCore.construirPayloadProducto({
      nombre: 'Urea', tipo: 2, carenciaDias: '0', periodoReingresoHoras: '0'
    });
    assert.equal(cero.valido, true);
    assert.equal(cero.payload.carenciaDias, 0);
    assert.equal(cero.payload.periodoReingresoHoras, 0);

    const vacios = productoCore.construirPayloadProducto({ nombre: 'Urea', tipo: 2 });
    assert.equal(vacios.valido, true);
    assert.equal(vacios.payload.carenciaDias, null);
    assert.equal(vacios.payload.periodoReingresoHoras, null);
  });

  it('rechaza SENASA con longitudes excedidas y valores negativos o no enteros', () => {
    const resultado = productoCore.construirPayloadProducto({
      nombre: 'Glifosato',
      tipo: 1,
      registroSENASA: 'r'.repeat(51),
      principioActivo: 'p'.repeat(201),
      carenciaDias: '-1',
      periodoReingresoHoras: '1.5'
    });
    assert.equal(resultado.valido, false);
    const unido = resultado.errores.join(' | ');
    assert.ok(unido.includes('registro SENASA'));
    assert.ok(unido.includes('principio activo'));
    assert.ok(unido.includes('carencia'));
    assert.ok(unido.includes('reingreso'));
  });

  it('la vista y JS renderizan y leen los campos nuevos', () => {
    assert.match(vistaProducto, /<th>Registro SENASA<\/th>/);
    assert.match(vistaProducto, /<th>Principio activo<\/th>/);
    assert.match(jsProducto, /registroSENASA: \$\('#productoRegistroSENASA'\)\.val\(\)/);
    assert.match(jsProducto, /principioActivo: \$\('#productoPrincipioActivo'\)\.val\(\)/);
    assert.match(jsProducto, /carenciaDias: \$\('#productoCarenciaDias'\)\.val\(\)/);
    assert.match(jsProducto, /periodoReingresoHoras: \$\('#productoPeriodoReingresoHoras'\)\.val\(\)/);
  });
});

describe('Remitos en CompraProducto: vista y lógica pura', () => {
  it('la vista expone número y fecha de remito en alta y detalle', () => {
    assert.ok(vistaCompra.includes('id="compraNumeroRemito"'));
    assert.ok(vistaCompra.includes('id="compraFechaRemito"'));
    assert.ok(vistaCompra.includes('id="detalleCompraRemito"'));
    assert.ok(vistaCompra.includes('id="detalleCompraFechaRemito"'));
    assert.match(vistaCompra, /id="compraNumeroRemito"[^>]*maxlength="100"/);
  });

  it('el payload de compra incluye remito normalizado sin romper comprobante/proveedor', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-12-22',
      proveedor: ' Agro SRL ',
      numeroComprobante: ' A-001 ',
      numeroRemito: ' R-0001 ',
      fechaRemito: '2026-12-21',
      observacion: '',
      idDeposito: '2',
      esDolar: false,
      detalles: [{ idProducto: '5', cantidad: '2', precioUnitario: '100' }]
    });

    assert.equal(resultado.valido, true);
    assert.equal(resultado.payload.proveedor, 'Agro SRL');
    assert.equal(resultado.payload.numeroComprobante, 'A-001');
    assert.equal(resultado.payload.numeroRemito, 'R-0001');
    assert.equal(resultado.payload.fechaRemito, '2026-12-21');
    assert.equal(resultado.payload.detalles.length, 1);
  });

  it('normaliza remito vacío a null', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-12-22',
      idDeposito: 1,
      esDolar: true,
      numeroRemito: '   ',
      fechaRemito: '',
      detalles: [{ idProducto: 5, cantidad: 1, precioUnitario: 10 }]
    });
    assert.equal(resultado.valido, true);
    assert.equal(resultado.payload.numeroRemito, null);
    assert.equal(resultado.payload.fechaRemito, null);
  });

  it('rechaza remito largo o fecha de remito inválida', () => {
    const resultado = compraCore.construirPayloadCompra({
      fecha: '2026-12-22',
      idDeposito: 1,
      esDolar: false,
      numeroRemito: 'r'.repeat(101),
      fechaRemito: '2026-02-30',
      detalles: [{ idProducto: 5, cantidad: 1, precioUnitario: 10 }]
    });
    assert.equal(resultado.valido, false);
    const unido = resultado.errores.join(' | ');
    assert.ok(unido.includes('número de remito'));
    assert.ok(unido.includes('fecha de remito'));
  });

  it('el JS de compras lee, guarda y muestra los campos de remito', () => {
    assert.match(jsCompra, /numeroRemito: \$\('#compraNumeroRemito'\)\.val\(\)/);
    assert.match(jsCompra, /fechaRemito: \$\('#compraFechaRemito'\)\.val\(\)/);
    assert.match(jsCompra, /\$\('#detalleCompraRemito'\)\.text/);
    assert.match(jsCompra, /\$\('#detalleCompraFechaRemito'\)\.text/);
  });
});
