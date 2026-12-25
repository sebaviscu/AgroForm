'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const vista = fs.readFileSync(path.join(RAIZ_WEB, 'Views', 'Plan', 'Index.cshtml'), 'utf8');
const js = fs.readFileSync(path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'planAdmin.js'), 'utf8');

describe('Plan/Index y planAdmin.js: flags satélite e IA', () => {
  it('expone switches accesibles para satélite e IA con rótulo reservado Fase 2', () => {
    for (const id of ['permiteSatelitePlan', 'permiteIAPlan']) {
      assert.match(vista, new RegExp(`<input[^>]*type="checkbox"[^>]*id="${id}"`));
      assert.match(vista, new RegExp(`<label[^>]*for="${id}"`));
    }
    assert.match(vista, /for="permiteSatelitePlan">[^<]*Satélite/i);
    assert.match(vista, /for="permiteIAPlan">[^<]*IA \(reservado Fase 2\)/);
    assert.match(vista, /<th[^>]*>Satélite<\/th>/);
    assert.match(vista, /<th[^>]*>IA \(Fase 2\)<\/th>/);
  });

  it('mantiene CSP self-host y sin scripts inline/on*/CDN en la vista', () => {
    assert.doesNotMatch(vista, /<script(?![^>]*\bsrc=)[^>]*>/i);
    assert.doesNotMatch(vista, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(vista, /https?:\/\//i);
    assert.match(vista, /@Html\.AntiForgeryToken\(\)/);
  });

  it('envía permiteSatelite/permiteIA y respeta booleanos false al cargar edición', () => {
    assert.match(js, /permiteSatelite:\s*\$\('#permiteSatelitePlan'\)\.is\(':checked'\)/);
    assert.match(js, /permiteIA:\s*\$\('#permiteIAPlan'\)\.is\(':checked'\)/);
    assert.match(js, /\$\('#permiteSatelitePlan'\)\.prop\('checked',\s*plan\.permiteSatelite === true\)/);
    assert.match(js, /\$\('#permiteIAPlan'\)\.prop\('checked',\s*plan\.permiteIA === true\)/);
    assert.doesNotMatch(js, /permiteSatelite\s*\|\|/);
    assert.doesNotMatch(js, /permiteIA\s*\|\|/);
    assert.doesNotMatch(js, /\bfetch\s*\(/);
    assert.doesNotMatch(js, /\.innerHTML\s*=/);
  });
});
