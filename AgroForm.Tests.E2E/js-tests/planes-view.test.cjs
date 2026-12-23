'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const leer = (...partes) => fs.readFileSync(path.join(RAIZ_WEB, ...partes), 'utf8');

const vistaAdmin = leer('Views', 'Plan', 'Index.cshtml');
const vistaMiPlan = leer('Views', 'Plan', 'MiPlan.cshtml');
const jsAdmin = leer('wwwroot', 'js', 'views', 'planAdmin.js');
const jsMiPlan = leer('wwwroot', 'js', 'views', 'miPlan.js');

describe('planes: vistas y scripts self-host/CSP', () => {
  it('las vistas cargan sus scripts versionados y no usan inline/on*/CDN', () => {
    assert.match(vistaAdmin, /<script src="~\/js\/views\/planAdmin\.js" asp-append-version="true"><\/script>/);
    assert.match(vistaMiPlan, /<script src="~\/js\/views\/miPlan\.js" asp-append-version="true"><\/script>/);
    for (const vista of [vistaAdmin, vistaMiPlan]) {
      assert.doesNotMatch(vista, /<script(?![^>]*\bsrc=)[^>]*>/i);
      assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
      assert.doesNotMatch(vista, /https?:\/\//i);
    }
  });

  it('los scripts usan jQuery $.ajax, escapeHtml y no fetch/innerHTML/CDN', () => {
    for (const fuente of [jsAdmin, jsMiPlan]) {
      assert.match(fuente, /\$\.ajax\(/);
      assert.doesNotMatch(fuente, /\bfetch\s*\(/);
      assert.doesNotMatch(fuente, /\.innerHTML\s*=/);
      assert.doesNotMatch(fuente, /https?:\/\//i);
      assert.doesNotMatch(fuente, /\son[a-z]+\s*=\s*["']/i);
    }
  });

  it('planAdmin.js usa los endpoints de catálogo y cambia/desactiva planes', () => {
    assert.match(jsAdmin, /url:\s*'\/Plan\/GetAll'/);
    assert.match(jsAdmin, /url:\s*'\/Plan\/GetById\/'/);
    assert.match(jsAdmin, /url:\s*esEdicion \? '\/Plan\/Update' : '\/Plan\/Create'/);
    assert.match(jsAdmin, /'\/Plan\/Deactivate\?id='/);
    assert.match(jsAdmin, /escapeHtml\(/);
    assert.match(jsAdmin, /mostrarConfirmacion\(/);
    assert.match(jsAdmin, /mostrarExito\(/);
    assert.match(jsAdmin, /mostrarError\(/);
  });

  it('miPlan.js consulta estado, crea checkout y gestiona pausa/cancelación', () => {
    assert.match(jsMiPlan, /url:\s*'\/Suscripcion\/Estado'/);
    assert.match(jsMiPlan, /url:\s*'\/Suscripcion\/CrearCheckout'/);
    assert.match(jsMiPlan, /'\/Suscripcion\/Pausar'/);
    assert.match(jsMiPlan, /'\/Suscripcion\/Cancelar'/);
    assert.match(jsMiPlan, /\/\^https\?:\\\/\\\/\/i/);
    assert.match(jsMiPlan, /escapeHtml\(/);
    assert.match(jsMiPlan, /mostrarConfirmacion\(/);
  });

  it('las vistas exponen los IDs esperados por los scripts', () => {
    for (const id of ['btnNuevoPlan', 'tblPlanes', 'modalPlan', 'formPlan', 'idPlan', 'codigoPlan', 'nombrePlan', 'precioMensualPlan']) {
      assert.match(vistaAdmin, new RegExp(`id="${id}"`));
    }
    for (const id of ['miPlanLoading', 'miPlanContenido', 'miPlanNombre', 'miPlanPrecio', 'miPlanEstado', 'miPlanPlanes', 'btnPausarSuscripcion', 'btnCancelarSuscripcion']) {
      assert.match(vistaMiPlan, new RegExp(`id="${id}"`));
    }
  });
});
