'use strict';

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const WWWROOT = path.join(RAIZ_WEB, 'wwwroot');
const RUTA_JS = path.join(WWWROOT, 'js', 'public', 'calculadora-margen.js');
const RUTA_HTML = path.join(WWWROOT, 'recursos', 'calculadora-margen', 'index.html');

const calculadora = require(RUTA_JS);

describe('calculadora de margen: lógica local', () => {
  test('parsea números en formato es-AR y formatos simples', () => {
    assert.equal(calculadora.parsearNumero('1.234,56'), 1234.56);
    assert.equal(calculadora.parsearNumero('1.200.000'), 1200000);
    assert.equal(calculadora.parsearNumero('3,5'), 3.5);
    assert.equal(calculadora.parsearNumero('3.5'), 3.5);
    assert.equal(calculadora.parsearNumero('350000'), 350000);
    assert.equal(calculadora.parsearNumero(' 120.000 '), 120000);
    assert.equal(calculadora.parsearNumero('$ 1.234,5'), 1234.5);
    assert.equal(calculadora.parsearNumero('-5,5'), -5.5);
    assert.ok(Number.isNaN(calculadora.parsearNumero('')));
    assert.ok(Number.isNaN(calculadora.parsearNumero('abc')));
    assert.ok(Number.isNaN(calculadora.parsearNumero('1,2,3')));
    assert.ok(Number.isNaN(calculadora.parsearNumero(null)));
  });

  test('calcula producción, ingreso, costos y margen con el ejemplo base', () => {
    const resultado = calculadora.calcularMargen({
      superficieHa: 100,
      rindeTnHa: 4,
      precioTn: 350000,
      costoTotal: 120000000
    });

    assert.equal(resultado.success, true);
    assert.equal(resultado.produccionTn, 400);
    assert.equal(resultado.ingreso, 140000000);
    assert.equal(resultado.costoPorHa, 1200000);
    assert.equal(resultado.costoPorTn, 300000);
    assert.equal(resultado.margen, 20000000);
    assert.equal(resultado.margenPorHa, 200000);
    assert.ok(Math.abs(resultado.margenPct - 14.2857142857) < 0.0001);
  });

  test('rechaza datos inválidos y maneja producción cero', () => {
    const invalido = calculadora.calcularMargen({
      superficieHa: 0,
      rindeTnHa: 4,
      precioTn: 350000,
      costoTotal: 120000000
    });
    assert.equal(invalido.success, false);
    assert.ok(Array.isArray(invalido.errores));
    assert.ok(invalido.errores.length >= 1);
    assert.match(invalido.errores.join(' '), /superficie/i);

    const sinDatos = calculadora.calcularMargen({});
    assert.equal(sinDatos.success, false);
    assert.equal(sinDatos.errores.length, 4);

    const rindeCero = calculadora.calcularMargen({
      superficieHa: 10,
      rindeTnHa: 0,
      precioTn: 100,
      costoTotal: 500
    });
    assert.equal(rindeCero.success, true);
    assert.equal(rindeCero.produccionTn, 0);
    assert.equal(rindeCero.ingreso, 0);
    assert.equal(rindeCero.costoPorTn, null);
    assert.equal(rindeCero.margenPct, null);
    assert.equal(rindeCero.margen, -500);
  });

  test('formatea números y moneda en es-AR sin red', () => {
    assert.equal(calculadora.formatearNumero(1234.5, 1), '1.234,5');
    assert.equal(calculadora.formatearMoneda(1234567), '$ 1.234.567');
    assert.equal(calculadora.formatearMoneda(-1500), '-$ 1.500');
    assert.equal(calculadora.formatearMoneda(null), '—');
  });

  test('el HTML de la calculadora es autocontenido, local y sin red', () => {
    const html = fs.readFileSync(RUTA_HTML, 'utf8');
    assert.match(html, /Calculadora de margen y costo por hectárea/i);
    assert.match(html, /Cálculo local/i);
    assert.match(html, /no se envían/i);
    assert.match(html, /aria-live="polite"/);
    assert.match(html, /<script src="\/js\/public\/calculadora-margen\.js\?v=2026-12-23" defer><\/script>/);
    assert.match(html, /No incluye impuestos, retenciones, fletes, comercialización/i);

    const js = fs.readFileSync(RUTA_JS, 'utf8');
    assert.doesNotMatch(js, /\bfetch\s*\(|XMLHttpRequest|sendBeacon|WebSocket|EventSource/i);
    assert.doesNotMatch(js, /https?:\/\//i);
    assert.doesNotMatch(js, /innerHTML|outerHTML|document\.write/i);
    assert.doesNotMatch(js, /eval\s*\(|new Function/i);
    assert.doesNotMatch(js, /\son[a-z]+\s*=\s*["']/i);
  });
});
