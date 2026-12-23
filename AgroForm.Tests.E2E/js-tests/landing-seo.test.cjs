'use strict';

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const WWWROOT = path.join(RAIZ_WEB, 'wwwroot');

const RUTA_INDEX = path.join(WWWROOT, 'index.html');
const RUTA_IA = path.join(WWWROOT, 'ia', 'index.html');
const RUTA_LLMS = path.join(WWWROOT, 'llms.txt');
const RUTA_SITEMAP = path.join(WWWROOT, 'sitemap.xml');
const RUTA_ROBOTS = path.join(WWWROOT, 'robots.txt');
const RUTA_MENU = path.join(RAIZ_WEB, 'Views', 'Shared', 'Components', 'MenuLateral', 'Default.cshtml');
const RUTA_ONBOARDING = path.join(RAIZ_WEB, 'Views', 'Home', '_Onboarding.cshtml');

const fuenteIndex = fs.readFileSync(RUTA_INDEX, 'utf8');
const fuenteIa = fs.readFileSync(RUTA_IA, 'utf8');
const fuenteLlms = fs.readFileSync(RUTA_LLMS, 'utf8');
const fuenteSitemap = fs.readFileSync(RUTA_SITEMAP, 'utf8');
const fuenteRobots = fs.readFileSync(RUTA_ROBOTS, 'utf8');
const fuenteMenu = fs.readFileSync(RUTA_MENU, 'utf8');
const fuenteOnboarding = fs.readFileSync(RUTA_ONBOARDING, 'utf8');

function extraerJsonLd(html) {
  const coincidencias = [...html.matchAll(/<script\s+type="application\/ld\+json">([\s\S]*?)<\/script>/gi)];
  return coincidencias.map((m) => JSON.parse(m[1]));
}

function seccionLlms(titulo) {
  const inicio = fuenteLlms.indexOf('## ' + titulo);
  assert.ok(inicio >= 0, `falta la sección ## ${titulo} en llms.txt`);
  const resto = fuenteLlms.slice(inicio + 3 + titulo.length);
  const siguiente = resto.indexOf('\n## ');
  return siguiente >= 0 ? resto.slice(0, siguiente) : resto;
}

function assertCspSelfHost(html, nombre) {
  assert.doesNotMatch(
    html,
    /<script\b(?![^>]*\bsrc\s*=)(?![^>]*\btype\s*=\s*["']application\/ld\+json["'])[^>]*>/i,
    `${nombre}: script inline ejecutable`
  );
  assert.doesNotMatch(html, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i, `${nombre}: script externo`);
  for (const etiqueta of html.match(/<link\b[^>]*>/gi) || []) {
    if (/rel\s*=\s*["']stylesheet["']/i.test(etiqueta) && /href\s*=\s*["']https?:\/\//i.test(etiqueta)) {
      assert.fail(`${nombre}: stylesheet externo ${etiqueta}`);
    }
  }
  assert.doesNotMatch(html, /\son[a-z]+\s*=\s*["']/i, `${nombre}: atributo on* inline`);
  assert.doesNotMatch(
    html,
    /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i,
    `${nombre}: CDN externa`
  );
  assert.doesNotMatch(html, /@Html\.Raw/, `${nombre}: @Html.Raw`);
}

describe('landing y SEO/GEO', () => {
  test('index.html refleja offline, precio de grano, cierre compartible y marca del asesor', () => {
    assert.doesNotMatch(fuenteIndex, /rentabilidad/i);
    assert.match(fuenteIndex, /Carga móvil\/offline disponible en beta/);
    assert.match(fuenteIndex, /WhatsApp e IA en desarrollo/);
    assert.match(fuenteIndex, /carga móvil\/offline \(PWA\)/i);
    assert.match(fuenteIndex, /precio de grano/i);
    assert.match(fuenteIndex, /link público de solo lectura/i);
    assert.match(fuenteIndex, /marca del asesor/i);
    assert.match(fuenteIndex, /href="\/ia\/"/);
    assert.match(fuenteIndex, /¿RindeCampo funciona sin conexión\?/);
    assert.match(fuenteIndex, /¿Puedo compartir el cierre de campaña\?/);
    assert.match(fuenteIndex, /¿Cómo se calcula el margen con el precio de grano\?/);
    assertCspSelfHost(fuenteIndex, 'index.html');
  });

  test('index.html mantiene JSON-LD válido y coherente con las FAQ visibles', () => {
    const bloques = extraerJsonLd(fuenteIndex);
    assert.equal(bloques.length, 1);
    const graph = bloques[0]['@graph'];
    assert.ok(Array.isArray(graph));
    const tipos = graph.map((nodo) => nodo['@type']);
    assert.ok(tipos.includes('Organization'));
    assert.ok(tipos.includes('SoftwareApplication'));
    assert.ok(tipos.includes('FAQPage'));

    const software = graph.find((nodo) => nodo['@type'] === 'SoftwareApplication');
    assert.ok(Array.isArray(software.featureList));
    assert.ok(software.featureList.some((item) => /offline/i.test(item)));
    assert.ok(software.featureList.some((item) => /precio de grano/i.test(item)));
    assert.ok(software.featureList.some((item) => /compartible/i.test(item)));

    const faq = graph.find((nodo) => nodo['@type'] === 'FAQPage');
    const nombres = faq.mainEntity.map((pregunta) => pregunta.name);
    for (const nombre of [
      '¿RindeCampo funciona sin conexión?',
      '¿Puedo compartir el cierre de campaña?',
      '¿Cómo se calcula el margen con el precio de grano?'
    ]) {
      assert.ok(nombres.includes(nombre), `falta FAQ JSON-LD: ${nombre}`);
      assert.ok(fuenteIndex.includes(nombre), `falta FAQ visible: ${nombre}`);
    }
  });

  test('llms.txt actualiza disponibilidad, hoja de ruta, plan gratuito y fecha', () => {
    assert.match(fuenteLlms, /Última actualización: 2026-12-22\./);
    assert.match(fuenteLlms, /https:\/\/www\.rindecampo\.com\.ar\/ia\//);

    const disponibles = seccionLlms('Funcionalidades disponibles en beta');
    assert.match(disponibles, /carga móvil\/offline \(PWA\)/i);
    assert.match(disponibles, /precio de grano configurable/i);
    assert.match(disponibles, /margen/i);
    assert.match(disponibles, /cierre compartible/i);
    assert.match(disponibles, /marca del asesor/i);

    const hojaDeRuta = seccionLlms('Funcionalidades en hoja de ruta');
    assert.doesNotMatch(hojaDeRuta, /offline/i);
    assert.doesNotMatch(hojaDeRuta, /precio de grano/i);
    assert.doesNotMatch(hojaDeRuta, /margen/i);
    assert.match(hojaDeRuta, /WhatsApp/i);
    assert.match(hojaDeRuta, /IA/i);

    const planes = seccionLlms('Planes (beta)');
    assert.match(planes, /1 campo/);
    assert.match(planes, /200 ha o 10 lotes/);
    assert.match(planes, /1 usuario/);
    assert.match(planes, /1 PDF de cierre por campaña/);
    assert.match(planes, /sin marca propia/i);

    assert.doesNotMatch(fuenteLlms, /No afirmar que RindeCampo tiene app offline/i);
    assert.match(fuenteLlms, /No afirmar que RindeCampo tiene WhatsApp, IA, stock, facturación ARCA o ganadería/i);
  });

  test('sitemap.xml incluye la landing, el registro y /ia/ con fecha actualizada', () => {
    assert.match(fuenteSitemap, /<loc>https:\/\/www\.rindecampo\.com\.ar\/<\/loc>/);
    assert.match(fuenteSitemap, /<loc>https:\/\/www\.rindecampo\.com\.ar\/Access\/Registro<\/loc>/);
    assert.match(fuenteSitemap, /<loc>https:\/\/www\.rindecampo\.com\.ar\/ia\/<\/loc>/);
    assert.ok((fuenteSitemap.match(/<lastmod>2026-12-22<\/lastmod>/g) || []).length >= 3);
    assert.match(fuenteRobots, /Sitemap: https:\/\/www\.rindecampo\.com\.ar\/sitemap\.xml/);
  });
});

describe('página pública /ia/', () => {
  test('existe, es indexable y contiene el resumen verificable para asistentes', () => {
    assert.ok(fs.existsSync(RUTA_IA), 'falta wwwroot/ia/index.html');
    assert.match(fuenteIa, /<title>[^<]*RindeCampo[^<]*IA[^<]*<\/title>/i);
    assert.match(fuenteIa, /<meta name="robots" content="index, follow"/);
    assert.match(fuenteIa, /<link rel="canonical" href="https:\/\/www\.rindecampo\.com\.ar\/ia\/"/);
    assert.match(fuenteIa, /carga móvil\/offline \(PWA\)/i);
    assert.match(fuenteIa, /precio de grano configurable/i);
    assert.match(fuenteIa, /margen/i);
    assert.match(fuenteIa, /cierre compartible/i);
    assert.match(fuenteIa, /marca del asesor/i);
    assert.match(fuenteIa, /1 campo/);
    assert.match(fuenteIa, /200 ha o 10 lotes/);
    assert.match(fuenteIa, /1 usuario/);
    assert.match(fuenteIa, /1 PDF de cierre por campaña/);
    assert.match(fuenteIa, /sin marca propia/i);
    assert.match(fuenteIa, /hola@rindecampo\.com\.ar/);
    assert.match(fuenteIa, /2026-12-22/);
    assert.match(fuenteIa, /href="\/"/);
    assert.match(fuenteIa, /href="\/Access\/Registro"/);
    assert.match(fuenteIa, /href="\/Access\/Login"/);
    assert.match(fuenteIa, /href="\/privacidad\.html"/);
  });

  test('usa assets self-host existentes, CSP estricta y JSON-LD válido', () => {
    assertCspSelfHost(fuenteIa, 'ia/index.html');
    assert.doesNotMatch(fuenteIa, /<style\b/i);
    assert.doesNotMatch(fuenteIa, /\sstyle\s*=\s*["']/i);
    assert.match(fuenteIa, /href="\/lib\/bootstrap\/5\.3\.9\/bootstrap\.min\.css"/);
    assert.match(fuenteIa, /href="\/lib\/phosphor-icons\/2\.1\.2\/style\.css"/);
    assert.match(fuenteIa, /href="\/css\/landing\.css"/);
    assert.ok(fs.existsSync(path.join(WWWROOT, 'lib', 'bootstrap', '5.3.9', 'bootstrap.min.css')));
    assert.ok(fs.existsSync(path.join(WWWROOT, 'lib', 'phosphor-icons', '2.1.2', 'style.css')));
    assert.ok(fs.existsSync(path.join(WWWROOT, 'css', 'landing.css')));

    const bloques = extraerJsonLd(fuenteIa);
    assert.equal(bloques.length, 1);
    const graph = bloques[0]['@graph'];
    const tipos = graph.map((nodo) => nodo['@type']);
    assert.ok(tipos.includes('Organization'));
    assert.ok(tipos.includes('SoftwareApplication'));
    assert.ok(tipos.includes('FAQPage'));
  });
});

describe('MenuLateral y onboarding', () => {
  test('MenuLateral condiciona Marca del asesor a Administrador/SuperAdmin como Carga offline', () => {
    assert.match(
      fuenteMenu,
      /@if\s*\(\s*puedeCargaOffline\s*\)\s*\{\s*<li>\s*<a href="\/MarcaAsesor\/Index" class="sidebar-subitem">/
    );
    assert.equal((fuenteMenu.match(/href="\/MarcaAsesor\/Index"/g) || []).length, 1);
    assert.equal((fuenteMenu.match(/href="\/Offline\/Index"/g) || []).length, 1);
  });

  test('_Onboarding indica que el Plan Gratuito no incluye marca propia', () => {
    assert.match(fuenteOnboarding, /Plan Gratuito:/);
    assert.match(fuenteOnboarding, /sin marca propia/);
  });
});
