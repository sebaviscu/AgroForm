'use strict';

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const WWWROOT = path.join(RAIZ_WEB, 'wwwroot');
const BASE = 'https://www.rindecampo.com.ar';
const FECHA = '2026-12-23';

const PAGINAS = [
  {
    ruta: '/',
    archivo: 'index.html',
    tipos: ['Organization', 'WebSite', 'SoftwareApplication', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/precios/',
    archivo: 'precios/index.html',
    tipos: ['BreadcrumbList', 'SoftwareApplication', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/',
    archivo: 'funcionalidades/index.html',
    tipos: ['BreadcrumbList', 'CollectionPage']
  },
  {
    ruta: '/funcionalidades/cierre-de-campana/',
    archivo: 'funcionalidades/cierre-de-campana/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/precio-grano/',
    archivo: 'funcionalidades/precio-grano/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/importacion-campos/',
    archivo: 'funcionalidades/importacion-campos/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/carga-offline/',
    archivo: 'funcionalidades/carga-offline/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/stock/',
    archivo: 'funcionalidades/stock/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/granos/',
    archivo: 'funcionalidades/granos/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/portal/',
    archivo: 'funcionalidades/portal/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/funcionalidades/superadmin/',
    archivo: 'funcionalidades/superadmin/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/casos/',
    archivo: 'casos/index.html',
    tipos: ['BreadcrumbList', 'CollectionPage']
  },
  {
    ruta: '/casos/asesores/',
    archivo: 'casos/asesores/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/casos/agronomias/',
    archivo: 'casos/agronomias/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/casos/productores/',
    archivo: 'casos/productores/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/casos/contratistas/',
    archivo: 'casos/contratistas/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/comparativas/',
    archivo: 'comparativas/index.html',
    tipos: ['BreadcrumbList', 'CollectionPage']
  },
  {
    ruta: '/comparativas/excel/',
    archivo: 'comparativas/excel/index.html',
    tipos: ['BreadcrumbList', 'Article', 'FAQPage'],
    faq: true,
    articulo: true
  },
  {
    ruta: '/comparativas/software-generico/',
    archivo: 'comparativas/software-generico/index.html',
    tipos: ['BreadcrumbList', 'Article', 'FAQPage'],
    faq: true,
    articulo: true
  },
  {
    ruta: '/recursos/',
    archivo: 'recursos/index.html',
    tipos: ['BreadcrumbList', 'CollectionPage']
  },
  {
    ruta: '/recursos/calculadora-margen/',
    archivo: 'recursos/calculadora-margen/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/guias/',
    archivo: 'guias/index.html',
    tipos: ['BreadcrumbList', 'CollectionPage']
  },
  {
    ruta: '/guias/cierre-de-campana/',
    archivo: 'guias/cierre-de-campana/index.html',
    tipos: ['BreadcrumbList', 'Article', 'FAQPage'],
    faq: true,
    articulo: true
  },
  {
    ruta: '/guias/costo-por-hectarea/',
    archivo: 'guias/costo-por-hectarea/index.html',
    tipos: ['BreadcrumbList', 'Article', 'FAQPage'],
    faq: true,
    articulo: true
  },
  {
    ruta: '/guias/precio-de-grano-y-margen/',
    archivo: 'guias/precio-de-grano-y-margen/index.html',
    tipos: ['BreadcrumbList', 'Article', 'FAQPage'],
    faq: true,
    articulo: true
  },
  {
    ruta: '/glosario/',
    archivo: 'glosario/index.html',
    tipos: ['BreadcrumbList', 'WebPage', 'DefinedTermSet']
  },
  {
    ruta: '/blog/',
    archivo: 'blog/index.html',
    tipos: ['BreadcrumbList', 'Blog']
  },
  {
    ruta: '/blog/como-calcular-costo-por-hectarea/',
    archivo: 'blog/como-calcular-costo-por-hectarea/index.html',
    tipos: ['BreadcrumbList', 'BlogPosting'],
    articulo: true,
    blog: true
  },
  {
    ruta: '/blog/precio-de-grano-y-margen/',
    archivo: 'blog/precio-de-grano-y-margen/index.html',
    tipos: ['BreadcrumbList', 'BlogPosting'],
    articulo: true,
    blog: true
  },
  {
    ruta: '/ia/',
    archivo: 'ia/index.html',
    tipos: ['Organization', 'WebSite', 'BreadcrumbList', 'SoftwareApplication', 'WebPage', 'FAQPage'],
    faq: true
  },
  {
    ruta: '/privacidad.html',
    archivo: 'privacidad.html',
    tipos: ['BreadcrumbList', 'WebPage']
  }
];

function leer(rutaRelativa) {
  return fs.readFileSync(path.join(WWWROOT, ...rutaRelativa.split('/')), 'utf8');
}

const paginasLeidas = PAGINAS.map((pagina) => ({
  ...pagina,
  html: leer(pagina.archivo)
}));

const htmlPorArchivo = new Map(paginasLeidas.map((p) => [p.archivo, p.html]));
const fuenteIndex = htmlPorArchivo.get('index.html');
const fuentePrecios = htmlPorArchivo.get('precios/index.html');
const fuenteIa = htmlPorArchivo.get('ia/index.html');
const fuenteLlms = leer('llms.txt');
const fuenteLlmsFull = leer('llms-full.txt');
const fuenteSitemap = leer('sitemap.xml');
const fuenteRobots = leer('robots.txt');
const pricing = JSON.parse(leer('pricing.json'));

function extraerJsonLd(html) {
  const coincidencias = [...html.matchAll(/<script\s+type="application\/ld\+json">([\s\S]*?)<\/script>/gi)];
  return coincidencias.map((m) => JSON.parse(m[1]));
}

function quitarJsonLd(html) {
  return html.replace(/<script\s+type="application\/ld\+json">[\s\S]*?<\/script>/gi, '');
}

function nodosGraph(html) {
  const bloques = extraerJsonLd(html);
  assert.equal(bloques.length, 1, 'debe haber exactamente un bloque JSON-LD');
  const grafo = bloques[0]['@graph'];
  assert.ok(Array.isArray(grafo), 'JSON-LD debe tener @graph array');
  return grafo;
}

function nodoPorTipo(html, tipo) {
  return nodosGraph(html).find((nodo) => nodo['@type'] === tipo);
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
  assert.doesNotMatch(html, /<style\b/i, `${nombre}: <style> inline`);
  assert.doesNotMatch(html, /\sstyle\s*=\s*["']/i, `${nombre}: atributo style inline`);
}

function seccionLlms(texto, titulo) {
  const inicio = texto.indexOf('## ' + titulo);
  assert.ok(inicio >= 0, `falta la sección ## ${titulo}`);
  const resto = texto.slice(inicio + 3 + titulo.length);
  const siguiente = resto.indexOf('\n## ');
  return siguiente >= 0 ? resto.slice(0, siguiente) : resto;
}

function resolverRutaInterna(href) {
  if (!href) return null;
  const limpio = href.trim();
  if (!limpio || limpio.startsWith('#') || limpio.startsWith('mailto:') || limpio.startsWith('tel:')) return null;
  if (/^https?:\/\//i.test(limpio) || limpio.startsWith('//')) return null;
  const sinQuery = limpio.split('#')[0].split('?')[0];
  if (!sinQuery) return null;
  if (!sinQuery.startsWith('/')) {
    return { tipo: 'relativa', valor: sinQuery };
  }
  if (sinQuery.startsWith('/Access/')) {
    return { tipo: 'dinamica', valor: sinQuery };
  }
  let relativa = sinQuery.replace(/^\//, '');
  if (relativa.endsWith('/')) {
    relativa = relativa + 'index.html';
  }
  const fisica = path.join(WWWROOT, ...relativa.split('/'));
  return { tipo: 'archivo', valor: sinQuery, fisica };
}

describe('landing y SEO/GEO', () => {
  test('todas las páginas públicas existen y tienen metadata SEO válida', () => {
    const titulos = new Map();
    const descripciones = new Map();

    for (const pagina of paginasLeidas) {
      const nombre = pagina.archivo;
      assert.ok(fs.existsSync(path.join(WWWROOT, ...nombre.split('/'))), `falta ${pagina.archivo}`);
      assert.match(pagina.html, /<html lang="es-AR">/i, `${nombre}: lang es-AR`);
      assert.match(pagina.html, /<meta name="viewport"/i, `${nombre}: viewport`);

      const titleMatch = pagina.html.match(/<title>([^<]+)<\/title>/i);
      assert.ok(titleMatch, `${nombre}: falta <title>`);
      const title = titleMatch[1].trim();
      assert.ok(title.length >= 30 && title.length <= 60, `${nombre}: title ${title.length} car. (${title})`);

      const descMatch = pagina.html.match(/<meta name="description" content="([^"]+)"/i);
      assert.ok(descMatch, `${nombre}: falta meta description`);
      const desc = descMatch[1];
      assert.ok(desc.length >= 70 && desc.length <= 160, `${nombre}: description ${desc.length} car.`);

      assert.match(pagina.html, /<meta name="robots" content="index, follow"/i, `${nombre}: robots index, follow`);

      const canonical = `${BASE}${pagina.ruta}`;
      assert.ok(
        pagina.html.includes(`<link rel="canonical" href="${canonical}" />`),
        `${nombre}: canonical esperado ${canonical}`
      );
      assert.ok(pagina.html.includes(`<meta property="og:url" content="${canonical}" />`), `${nombre}: og:url`);
      assert.match(pagina.html, /<meta property="og:locale" content="es_AR"/i, `${nombre}: og:locale`);
      assert.match(pagina.html, /<meta property="og:site_name" content="RindeCampo"/i, `${nombre}: og:site_name`);
      assert.match(pagina.html, /<meta property="og:title" content="[^"]+"/i, `${nombre}: og:title`);
      assert.match(pagina.html, /<meta property="og:description" content="[^"]+"/i, `${nombre}: og:description`);
      assert.match(pagina.html, /<meta property="og:image" content="https:\/\/www\.rindecampo\.com\.ar\/images\/logo\.png"/i, `${nombre}: og:image`);
      assert.match(pagina.html, /<meta name="twitter:card" content="summary_large_image"/i, `${nombre}: twitter card`);
      assert.match(pagina.html, /<meta name="twitter:title" content="[^"]+"/i, `${nombre}: twitter title`);
      assert.match(pagina.html, /<meta name="twitter:description" content="[^"]+"/i, `${nombre}: twitter description`);
      assert.match(pagina.html, /<meta name="twitter:image" content="https:\/\/www\.rindecampo\.com\.ar\/images\/logo\.png"/i, `${nombre}: twitter image`);
      assert.match(pagina.html, /<link rel="icon" href="\/images\/favicon\.ico"/i, `${nombre}: favicon`);

      assert.ok(!titulos.has(title), `${nombre}: title duplicado con ${titulos.get(title)}`);
      assert.ok(!descripciones.has(desc), `${nombre}: description duplicada con ${descripciones.get(desc)}`);
      titulos.set(title, nombre);
      descripciones.set(desc, nombre);

      assert.equal((pagina.html.match(/<h1[\s>]/gi) || []).length, 1, `${nombre}: debe tener un solo h1`);
      assert.match(pagina.html, /<main[\s>]/i, `${nombre}: falta <main>`);

      const niveles = [...pagina.html.matchAll(/<h([1-6])[\s>]/gi)].map((m) => Number(m[1]));
      for (let i = 1; i < niveles.length; i++) {
        assert.ok(
          niveles[i] - niveles[i - 1] <= 1,
          `${nombre}: salto de heading h${niveles[i - 1]} -> h${niveles[i]} en posición ${i}`
        );
      }

      for (const img of pagina.html.match(/<img\b[^>]*>/gi) || []) {
        assert.match(img, /\balt\s*=\s*["'][^"']+["']/i, `${nombre}: imagen sin alt (${img})`);
      }

      assertCspSelfHost(pagina.html, nombre);
      assert.doesNotMatch(pagina.html, /Ã|â€|ï¿½/, `${nombre}: mojibake`);
    }
  });

  test('cada página tiene JSON-LD parseable y los tipos esperados', () => {
    for (const pagina of paginasLeidas) {
      const nombre = pagina.archivo;
      const grafo = nodosGraph(pagina.html);
      const tipos = grafo.map((nodo) => nodo['@type']);

      for (const tipo of pagina.tipos) {
        assert.ok(tipos.includes(tipo), `${nombre}: falta ${tipo} en JSON-LD (tiene ${tipos.join(', ')})`);
      }

      if (pagina.faq) {
        const faq = nodoPorTipo(pagina.html, 'FAQPage');
        assert.ok(Array.isArray(faq.mainEntity) && faq.mainEntity.length >= 3, `${nombre}: FAQPage sin preguntas`);
        const visible = quitarJsonLd(pagina.html);
        for (const item of faq.mainEntity) {
          assert.ok(item.name && item.acceptedAnswer && item.acceptedAnswer.text, `${nombre}: FAQ incompleta`);
          assert.ok(visible.includes(item.name), `${nombre}: la pregunta FAQ no está visible: ${item.name}`);
        }
      }

      if (pagina.articulo) {
        const nodo = grafo.find((n) => n['@type'] === 'Article' || n['@type'] === 'BlogPosting');
        assert.ok(nodo, `${nombre}: falta Article/BlogPosting`);
        assert.equal(nodo.datePublished, FECHA, `${nombre}: datePublished`);
        assert.equal(nodo.dateModified, FECHA, `${nombre}: dateModified`);
        assert.ok(nodo.headline && nodo.description, `${nombre}: headline/description en artículo`);
        assert.equal(nodo.author['@id'], `${BASE}/#organizacion`);
        assert.equal(nodo.publisher['@id'], `${BASE}/#organizacion`);
      }

      if (pagina.blog) {
        const nodo = nodoPorTipo(pagina.html, 'BlogPosting');
        assert.equal(nodo['@type'], 'BlogPosting');
      }
    }

    const home = paginasLeidas.find((p) => p.ruta === '/').html;
    const organizacion = nodoPorTipo(home, 'Organization');
    assert.equal(organizacion.name, 'RindeCampo');
    assert.equal(organizacion.email, 'hola@rindecampo.com.ar');
    assert.equal(organizacion.areaServed, 'AR');

    const website = nodoPorTipo(home, 'WebSite');
    assert.equal(website.inLanguage, 'es-AR');
    assert.equal(website.name, 'RindeCampo');

    const software = nodoPorTipo(home, 'SoftwareApplication');
    assert.ok(Array.isArray(software.featureList));
    assert.ok(software.featureList.some((f) => /offline/i.test(f)));
    assert.ok(software.featureList.some((f) => /precio de grano/i.test(f)));
    assert.ok(software.featureList.some((f) => /compartible/i.test(f)));
    assert.ok(software.featureList.some((f) => /marca del asesor/i.test(f)));
    assert.ok(software.featureList.some((f) => /importación/i.test(f)));
    assert.ok(Array.isArray(software.offers));
    assert.deepEqual(
      [...new Set(software.offers.map((o) => o.price))].sort(),
      ['0', '29900', '59900']
    );

    const glosario = nodoPorTipo(htmlPorArchivo.get('glosario/index.html'), 'DefinedTermSet');
    assert.ok(Array.isArray(glosario.hasDefinedTerm) && glosario.hasDefinedTerm.length >= 8);
    const glosarioVisible = quitarJsonLd(htmlPorArchivo.get('glosario/index.html'));
    for (const termino of glosario.hasDefinedTerm) {
      assert.ok(glosarioVisible.includes(termino.name), `término no visible en glosario: ${termino.name}`);
    }

    const blogIndex = nodoPorTipo(htmlPorArchivo.get('blog/index.html'), 'Blog');
    assert.ok(Array.isArray(blogIndex.blogPost) && blogIndex.blogPost.length === 2);
  });

  test('home refleja disponibilidad, hoja de ruta, precios y enlaces internos', () => {
    assert.doesNotMatch(fuenteIndex, /rentabilidad/i);
    assert.match(fuenteIndex, /Carga móvil\/offline \(PWA\)/i);
    assert.match(fuenteIndex, /precio de grano/i);
    assert.match(fuenteIndex, /link público de solo lectura/i);
    assert.match(fuenteIndex, /marca del asesor/i);
    assert.match(fuenteIndex, /href="\/ia\/"/);
    assert.match(fuenteIndex, /href="\/funcionalidades\/"/);
    assert.match(fuenteIndex, /href="\/precios\/"/);
    assert.match(fuenteIndex, /href="\/recursos\/"/);
    assert.match(fuenteIndex, /href="\/guias\/"/);
    assert.match(fuenteIndex, /href="\/glosario\/"/);
    assert.match(fuenteIndex, /href="\/privacidad\.html"/);
    assert.match(fuenteIndex, /href="\/Access\/Registro"/);
    assert.match(fuenteIndex, /href="\/Access\/Login"/);
    assert.match(fuenteIndex, /¿RindeCampo funciona sin conexión\?/);
    assert.match(fuenteIndex, /¿Puedo compartir el cierre de campaña\?/);
    assert.match(fuenteIndex, /¿Cómo se calcula el margen con el precio de grano\?/);
    assert.match(fuenteIndex, /en preparación/i);
    assert.match(fuenteIndex, /no disponibles todavía/i);
    assert.doesNotMatch(fuenteIndex, /A confirmar/i);
    assert.match(fuenteIndex, /stock de insumos/i);
    assert.match(fuenteIndex, /ventas de granos/i);
    assert.match(fuenteIndex, /granos\.ar/i);
    assert.match(fuenteIndex, /portal público de solo lectura/i);
    assert.match(fuenteIndex, /SuperAdmin/i);
    assert.match(fuenteIndex, /cobro automático/i);
    assert.match(fuenteIndex, /no hay cobro automático activo|cobro automático no está activo|sin cobro automático activo/i);
    assert.match(fuenteIndex, /ARS 0/);
    assert.match(fuenteIndex, /ARS 29\.900\/mes/);
    assert.match(fuenteIndex, /ARS 59\.900\/mes/);
  });

  test('pricing.json es la fuente de precios y es consistente con páginas, JSON-LD y llms', () => {
    assert.equal(pricing.schema, 'rindecampo-pricing-v1');
    assert.equal(pricing.updatedAt, FECHA);
    assert.equal(pricing.currency, 'ARS');
    assert.equal(pricing.billing.automaticChargingActive, false);
    assert.equal(pricing.billing.trialDays, 30);
    assert.match(pricing.billing.status, /preparaci/i);
    assert.match(pricing.billing.status, /suscripciones implementada/i);
    assert.match(pricing.billing.status, /pendiente de credenciales/i);
    assert.match(pricing.note, /referencia/i);
    assert.match(pricing.note, /configurables/i);
    assert.match(pricing.note, /Mercado Pago/i);
    assert.match(pricing.note, /preparaci/i);

    assert.equal(pricing.plans.length, 3);
    const porId = Object.fromEntries(pricing.plans.map((p) => [p.id, p]));
    assert.equal(porId.gratuito.monthlyPrice, 0);
    assert.equal(porId.gratuito.priceDisplay, 'ARS 0');
    assert.equal(porId.gratuito.billingActive, false);
    assert.deepEqual(porId.gratuito.limits, {
      campos: 1,
      hectareasPorCampo: 200,
      lotes: 10,
      usuarios: 1,
      campanias: 1,
      pdfCierrePorCampania: 1,
      marcaAsesor: false
    });
    assert.equal(porId.premium.monthlyPrice, 29900);
    assert.equal(porId.premium.priceDisplay, 'ARS 29.900/mes');
    assert.equal(porId.premium.billingActive, false);
    assert.equal(porId.premium.trialDays, 30);
    assert.equal(porId.premium.limits.marcaAsesor, true);
    assert.equal(porId['asesor-empresa'].monthlyPrice, 59900);
    assert.equal(porId['asesor-empresa'].priceDisplay, 'ARS 59.900/mes');
    assert.equal(porId['asesor-empresa'].billingActive, false);

    for (const plan of pricing.plans) {
      assert.equal(plan.currency, 'ARS');
      assert.match(plan.status, /beta/i);
      assert.equal(plan.billingActive, false);
    }

    for (const html of [fuentePrecios, fuenteIndex, fuenteIa]) {
      assert.match(html, /ARS 0/);
      assert.match(html, /ARS 29\.900\/mes/);
      assert.match(html, /ARS 59\.900\/mes/);
    }

    assert.match(fuentePrecios, /referencia/i);
    assert.match(fuentePrecios, /configurable/i);
    assert.match(fuentePrecios, /en preparación/i);
    assert.match(fuentePrecios, /sin cobro automático/i);
    assert.match(fuentePrecios, /1 campo/i);
    assert.match(fuentePrecios, /200 ha/i);
    assert.match(fuentePrecios, /10 lotes/i);
    assert.match(fuentePrecios, /1 usuario/i);
    assert.match(fuentePrecios, /1 campaña/i);
    assert.match(fuentePrecios, /1 PDF de cierre por campaña/i);
    assert.match(fuentePrecios, /sin marca propia/i);
    assert.match(fuentePrecios, /30 días/i);
    assert.doesNotMatch(fuentePrecios, /A confirmar/i);

    const offers = nodoPorTipo(fuentePrecios, 'SoftwareApplication').offers;
    assert.deepEqual(
      offers.map((o) => o.price),
      ['0', '29900', '59900']
    );
    for (const oferta of offers) {
      assert.equal(oferta.priceCurrency, 'ARS');
      assert.match(oferta.description, /referencia configurable/i);
    }

    for (const texto of [fuenteLlms, fuenteLlmsFull]) {
      assert.match(texto, /ARS 0/);
      assert.match(texto, /ARS 29\.900\/mes/);
      assert.match(texto, /ARS 59\.900\/mes/);
      assert.match(texto, /200 ha/);
      assert.match(texto, /10 lotes/);
      assert.match(texto, /1 PDF de cierre por campaña/i);
      assert.match(texto, /sin marca propia/i);
      assert.match(texto, /30 días/i);
      assert.match(texto, /cobro automático/i);
    }
  });

  test('pricing.json es la fuente única: páginas, JSON-LD y llms coinciden con el catálogo', () => {
    const planes = pricing.plans;
    const gratuito = planes.find((p) => p.id === 'gratuito');
    const limiteCampo = `${gratuito.limits.campos} campo (hasta ${gratuito.limits.hectareasPorCampo} ha y ${gratuito.limits.lotes} lotes)`;
    const limiteUsuarios = `${gratuito.limits.usuarios} usuario y ${gratuito.limits.campanias} campaña`;
    const limitePdf = `${gratuito.limits.pdfCierrePorCampania} PDF de cierre por campaña`;
    const diasPrueba = planes.find((p) => p.id === 'premium').trialDays;

    for (const html of [fuenteIndex, fuentePrecios, fuenteIa]) {
      for (const plan of planes) {
        assert.ok(html.includes(plan.priceDisplay), `${plan.id}: falta ${plan.priceDisplay}`);
      }
      assert.ok(html.includes(limiteCampo), 'falta límite de campo desde pricing.json');
      assert.ok(html.includes(limiteUsuarios), 'falta límite de usuarios/campañas desde pricing.json');
      assert.ok(html.includes(limitePdf), 'falta límite de PDF desde pricing.json');
      assert.ok(html.includes(`${diasPrueba} días`), 'falta días de prueba desde pricing.json');
      assert.match(html, /sin marca propia/i);
    }

    for (const texto of [fuenteLlms, fuenteLlmsFull]) {
      for (const plan of planes) {
        assert.ok(texto.includes(plan.priceDisplay), `llms: falta ${plan.priceDisplay}`);
      }
      assert.ok(texto.includes(limiteCampo), 'llms: falta límite de campo');
      assert.ok(texto.includes(limiteUsuarios), 'llms: falta límite de usuarios/campañas');
      assert.ok(texto.includes(limitePdf), 'llms: falta límite de PDF');
      assert.ok(texto.includes(`${diasPrueba} días`), 'llms: falta días de prueba');
      assert.match(texto, /sin marca propia/i);
    }

    for (const html of [fuenteIndex, fuentePrecios, fuenteIa]) {
      const offers = nodoPorTipo(html, 'SoftwareApplication').offers;
      assert.equal(offers.length, planes.length, 'ofertas JSON-LD deben coincidir con pricing.json');
      for (const plan of planes) {
        const oferta = offers.find((o) => o.url.endsWith(`#${plan.id}`));
        assert.ok(oferta, `falta oferta para ${plan.id}`);
        assert.equal(oferta.name, `Plan ${plan.name}`);
        assert.equal(oferta.price, String(plan.monthlyPrice));
        assert.equal(oferta.priceCurrency, plan.currency);
        assert.ok(oferta.description.includes(plan.priceDisplay), `oferta ${plan.id} sin precio visible`);
        assert.match(oferta.description, /referencia configurable/i);
        assert.match(oferta.description, /cobro automático/i);
      }
    }
  });

  test('generador de precios es idempotente y actualiza todos los archivos sobre una copia', () => {
    const script = path.resolve(__dirname, '..', 'scripts', 'generate-landing-pricing.cjs');

    const check = spawnSync(process.execPath, [script, '--check'], { encoding: 'utf8' });
    assert.equal(check.status, 0, `--check falló: ${check.stdout}\n${check.stderr}`);

    const tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'rindecampo-pricing-'));
    const archivos = ['pricing.json', 'index.html', 'precios/index.html', 'ia/index.html', 'llms.txt', 'llms-full.txt'];

    try {
      for (const archivo of archivos) {
        const origen = path.join(WWWROOT, ...archivo.split('/'));
        const destino = path.join(tempRoot, ...archivo.split('/'));
        fs.mkdirSync(path.dirname(destino), { recursive: true });
        fs.copyFileSync(origen, destino);
      }

      const rutaPricing = path.join(tempRoot, 'pricing.json');
      const modificado = JSON.parse(fs.readFileSync(rutaPricing, 'utf8'));
      const premium = modificado.plans.find((p) => p.id === 'premium');
      premium.monthlyPrice = 31500;
      premium.priceDisplay = 'ARS 31.500/mes';
      premium.trialDays = 15;
      modificado.billing.trialDays = 15;
      const gratuito = modificado.plans.find((p) => p.id === 'gratuito');
      gratuito.limits.hectareasPorCampo = 250;
      gratuito.limits.lotes = 12;
      fs.writeFileSync(rutaPricing, `${JSON.stringify(modificado, null, 2)}\n`, 'utf8');

      const ejecucion = spawnSync(process.execPath, [script, '--root', tempRoot], { encoding: 'utf8' });
      assert.equal(ejecucion.status, 0, `generador falló: ${ejecucion.stdout}\n${ejecucion.stderr}`);

      for (const archivo of archivos.slice(1)) {
        const contenido = fs.readFileSync(path.join(tempRoot, ...archivo.split('/')), 'utf8');
        assert.ok(contenido.includes('ARS 31.500/mes'), `${archivo}: no actualizó el precio de Premium`);
        assert.ok(contenido.includes('hasta 250 ha'), `${archivo}: no actualizó las hectáreas del Gratuito`);
        assert.ok(contenido.includes('12 lotes'), `${archivo}: no actualizó los lotes del Gratuito`);
        assert.ok(contenido.includes('15 días'), `${archivo}: no actualizó la prueba de Premium`);
      }

      for (const archivo of ['index.html', 'precios/index.html', 'ia/index.html']) {
        const html = fs.readFileSync(path.join(tempRoot, ...archivo.split('/')), 'utf8');
        const offers = nodoPorTipo(html, 'SoftwareApplication').offers;
        const ofertaPremium = offers.find((o) => o.url.endsWith('#premium'));
        assert.equal(ofertaPremium.price, '31500', `${archivo}: JSON-LD sin precio actualizado`);
        assert.ok(ofertaPremium.description.includes('ARS 31.500/mes'), `${archivo}: descripción de oferta sin actualizar`);
      }

      const segunda = spawnSync(process.execPath, [script, '--check', '--root', tempRoot], { encoding: 'utf8' });
      assert.equal(segunda.status, 0, `el generador no es idempotente: ${segunda.stdout}\n${segunda.stderr}`);
    } finally {
      fs.rmSync(tempRoot, { recursive: true, force: true });
    }
  });

  test('llms.txt y llms-full.txt describen disponibilidad, hoja de ruta, fecha y contacto', () => {
    for (const texto of [fuenteLlms, fuenteLlmsFull]) {
      assert.match(texto, /2026-12-23/);
      assert.match(texto, /hola@rindecampo\.com\.ar/);
      assert.match(texto, /RindeCampo/);
      assert.match(texto, /offline/i);
    }

    const disponibles = seccionLlms(fuenteLlms, 'Funcionalidades disponibles en beta');
    assert.match(disponibles, /carga móvil\/offline \(PWA\)/i);
    assert.match(disponibles, /precio de grano configurable/i);
    assert.match(disponibles, /margen/i);
    assert.match(disponibles, /cierre compartible/i);
    assert.match(disponibles, /marca del asesor/i);
    assert.match(disponibles, /importación/i);
    assert.match(disponibles, /clima/i);
    assert.match(disponibles, /seguimiento satelital/i);
    assert.match(disponibles, /stock/i);
    assert.match(disponibles, /granos\.ar/i);
    assert.match(disponibles, /ventas de granos/i);
    assert.match(disponibles, /portal público/i);
    assert.match(disponibles, /SuperAdmin/i);
    assert.match(disponibles, /Mercado Pago/i);
    assert.match(disponibles, /cobro automático no está activo/i);

    const hojaDeRuta = seccionLlms(fuenteLlms, 'Funcionalidades en hoja de ruta (no disponibles)');
    assert.doesNotMatch(hojaDeRuta, /offline/i);
    assert.doesNotMatch(hojaDeRuta, /precio de grano/i);
    assert.doesNotMatch(hojaDeRuta, /margen/i);
    assert.doesNotMatch(hojaDeRuta, /stock/i);
    assert.doesNotMatch(hojaDeRuta, /granos\.ar/i);
    assert.doesNotMatch(hojaDeRuta, /Mercado Pago/i);
    assert.doesNotMatch(hojaDeRuta, /SuperAdmin/i);
    assert.doesNotMatch(hojaDeRuta, /portal público/i);
    assert.match(hojaDeRuta, /WhatsApp/i);
    assert.match(hojaDeRuta, /\bIA\b/);
    assert.match(hojaDeRuta, /ARCA/i);
    assert.match(hojaDeRuta, /ganadería/i);
    assert.match(hojaDeRuta, /maquinaria/i);
    assert.match(hojaDeRuta, /benchmark anónimo/i);
    assert.match(hojaDeRuta, /white label/i);

    const planes = seccionLlms(fuenteLlms, 'Planes (beta, precios de referencia configurables)');
    assert.match(planes, /Gratuito \(Campo Único\)/);
    assert.match(planes, /ARS 0/);
    assert.match(planes, /ARS 29\.900\/mes/);
    assert.match(planes, /ARS 59\.900\/mes/);
    assert.match(planes, /1 campo/);
    assert.match(planes, /200 ha/);
    assert.match(planes, /10 lotes/);
    assert.match(planes, /1 usuario/);
    assert.match(planes, /1 campaña/);
    assert.match(planes, /1 PDF de cierre por campaña/);
    assert.match(planes, /sin marca propia/i);
    assert.match(planes, /sin cobro automático/i);

    assert.match(fuenteLlms, /No afirmar que RindeCampo tiene WhatsApp, IA, facturación ARCA, ganadería/i);
    assert.match(fuenteLlms, /Tampoco afirmar cobro automático activo de Mercado Pago/i);
    assert.match(fuenteLlmsFull, /No disponible/i);
    assert.match(fuenteLlmsFull, /Calculadora de margen/i);
    assert.match(fuenteLlmsFull, /stock/i);
    assert.match(fuenteLlmsFull, /granos\.ar/i);
    assert.match(fuenteLlmsFull, /portal público/i);
    assert.match(fuenteLlmsFull, /no constituyen asesoramiento financiero/i);
    assert.ok(fuenteLlmsFull.length > fuenteLlms.length, 'llms-full.txt debe ampliar llms.txt');

    for (const pagina of PAGINAS) {
      assert.ok(
        fuenteLlms.includes(`${BASE}${pagina.ruta}`),
        `llms.txt no enlaza ${pagina.ruta}`
      );
      assert.ok(
        fuenteLlmsFull.includes(`${BASE}${pagina.ruta}`),
        `llms-full.txt no enlaza ${pagina.ruta}`
      );
    }
  });

  test('sitemap, robots y navegación interna son consistentes y sin enlaces rotos', () => {
    const locs = [...fuenteSitemap.matchAll(/<loc>([^<]+)<\/loc>/g)].map((m) => m[1]);
    const lastmods = [...fuenteSitemap.matchAll(/<lastmod>([^<]+)<\/lastmod>/g)].map((m) => m[1]);

    assert.ok(locs.length >= PAGINAS.length + 1);
    assert.equal(new Set(locs).size, locs.length, 'sitemap con URLs duplicadas');
    assert.ok(lastmods.length >= locs.length);
    assert.ok(lastmods.every((f) => f === FECHA), 'lastmod debe ser 2026-12-23');

    for (const pagina of PAGINAS) {
      const url = `${BASE}${pagina.ruta}`;
      assert.ok(locs.includes(url), `sitemap no incluye ${url}`);
    }
    assert.ok(locs.includes(`${BASE}/Access/Registro`), 'sitemap debe incluir el registro');
    assert.match(fuenteRobots, /User-agent: \*/);
    assert.match(fuenteRobots, /Allow: \//);
    assert.match(fuenteRobots, new RegExp(`Sitemap: ${BASE.replace(/\./g, '\\.')}/sitemap\\.xml`));

    for (const loc of locs) {
      if (loc === `${BASE}/Access/Registro`) continue;
      assert.ok(loc.startsWith(BASE + '/'), `loc fuera del dominio: ${loc}`);
      const rel = loc.slice(BASE.length + 1);
      const fisica = rel === '' || rel.endsWith('/')
        ? path.join(WWWROOT, ...rel.split('/'), 'index.html')
        : path.join(WWWROOT, ...rel.split('/'));
      assert.ok(fs.existsSync(fisica), `URL del sitemap sin archivo: ${loc}`);
    }

    const enlacesEsperados = [
      '/',
      '/funcionalidades/',
      '/precios/',
      '/recursos/',
      '/guias/',
      '/glosario/',
      '/blog/',
      '/ia/',
      '/Access/Registro',
      '/Access/Login',
      '/privacidad.html',
      'mailto:hola@rindecampo.com.ar'
    ];

    for (const pagina of paginasLeidas) {
      for (const esperado of enlacesEsperados) {
        assert.ok(
          pagina.html.includes(`href="${esperado}"`),
          `${pagina.archivo}: falta enlace de navegación ${esperado}`
        );
      }

      const hrefs = [...pagina.html.matchAll(/\bhref="([^"]+)"/g)].map((m) => m[1]);
      for (const href of hrefs) {
        assert.ok(!/index\.html(?:[#?]|$)/i.test(href), `${pagina.archivo}: enlace interno a index.html (${href})`);
        const destino = resolverRutaInterna(href);
        if (!destino || destino.tipo === 'relativa') continue;
        if (destino.tipo === 'dinamica') {
          assert.ok(
            destino.valor === '/Access/Registro' || destino.valor === '/Access/Login',
            `${pagina.archivo}: enlace a ruta dinámica inesperada ${href}`
          );
          continue;
        }
        assert.ok(fs.existsSync(destino.fisica), `${pagina.archivo}: enlace interno roto ${href}`);
        const hash = href.includes('#') ? href.slice(href.indexOf('#') + 1) : '';
        if (hash) {
          const destinoHtml = fs.readFileSync(destino.fisica, 'utf8');
          assert.ok(
            destinoHtml.includes(`id="${hash}"`),
            `${pagina.archivo}: ancla ${href} sin destino en ${destino.valor}`
          );
        }
      }
    }
  });

  test('/ia/ actualizada: assets self-host, fecha, límites, hoja de ruta y enlaces', () => {
    assert.match(fuenteIa, /<title>[^<]*RindeCampo[^<]*IA[^<]*<\/title>/i);
    assert.match(fuenteIa, /<link rel="canonical" href="https:\/\/www\.rindecampo\.com\.ar\/ia\/"/);
    assert.match(fuenteIa, /carga móvil\/offline \(PWA\)/i);
    assert.match(fuenteIa, /precio de grano configurable/i);
    assert.match(fuenteIa, /margen/i);
    assert.match(fuenteIa, /cierre compartible/i);
    assert.match(fuenteIa, /marca del asesor/i);
    assert.match(fuenteIa, /1 campo/);
    assert.match(fuenteIa, /200 ha/);
    assert.match(fuenteIa, /10 lotes/);
    assert.match(fuenteIa, /1 usuario/);
    assert.match(fuenteIa, /1 campaña/);
    assert.match(fuenteIa, /1 PDF de cierre por campaña/);
    assert.match(fuenteIa, /sin marca propia/i);
    assert.match(fuenteIa, /hola@rindecampo\.com\.ar/);
    assert.match(fuenteIa, /2026-12-23/);
    assert.match(fuenteIa, /23 de diciembre de 2026/);
    assert.match(fuenteIa, /No disponible todavía/i);
    assert.match(fuenteIa, /WhatsApp/i);
    assert.match(fuenteIa, /granos\.ar/i);
    assert.match(fuenteIa, /stock de insumos/i);
    assert.match(fuenteIa, /portal público/i);
    assert.match(fuenteIa, /SuperAdmin/i);
    assert.match(fuenteIa, /Mercado Pago/i);
    const inicioHojaIa = fuenteIa.indexOf('id="hoja-de-ruta"');
    const hojaIa = fuenteIa.slice(inicioHojaIa, fuenteIa.indexOf('</section>', inicioHojaIa));
    assert.doesNotMatch(hojaIa, /stock/i);
    assert.doesNotMatch(hojaIa, /granos\.ar/i);
    assert.doesNotMatch(hojaIa, /portal público/i);
    assert.doesNotMatch(hojaIa, /SuperAdmin/i);
    assert.doesNotMatch(hojaIa, /Mercado Pago/i);
    assert.match(hojaIa, /WhatsApp/i);
    assert.match(hojaIa, /ARCA/i);
    assert.match(hojaIa, /ganadería/i);
    assert.match(fuenteIa, /href="\/precios\/"/);
    assert.match(fuenteIa, /href="\/funcionalidades\/"/);
    assert.match(fuenteIa, /href="\/guias\/cierre-de-campana\/"/);
    assert.match(fuenteIa, /href="\/recursos\/calculadora-margen\/"/);
    assert.match(fuenteIa, /href="\/llms\.txt"/);
    assert.match(fuenteIa, /href="\/llms-full\.txt"/);
    assert.match(fuenteIa, /href="\/pricing\.json"/);
    assert.match(fuenteIa, /href="\/privacidad\.html"/);

    assert.match(fuenteIa, /href="\/lib\/bootstrap\/5\.3\.9\/bootstrap\.min\.css"/);
    assert.match(fuenteIa, /href="\/lib\/phosphor-icons\/2\.1\.2\/style\.css"/);
    assert.match(fuenteIa, /href="\/css\/landing\.css\?v=2026-12-23"/);
    assert.ok(fs.existsSync(path.join(WWWROOT, 'lib', 'bootstrap', '5.3.9', 'bootstrap.min.css')));
    assert.ok(fs.existsSync(path.join(WWWROOT, 'lib', 'phosphor-icons', '2.1.2', 'style.css')));
    assert.ok(fs.existsSync(path.join(WWWROOT, 'css', 'landing.css')));
    assert.ok(fs.existsSync(path.join(WWWROOT, 'lib', 'bootstrap', '5.3.9', 'bootstrap.bundle.min.js')));
  });

  test('comparativa, guía y blog tienen fecha visible y enlazado interno', () => {
    const comparativa = htmlPorArchivo.get('comparativas/excel/index.html');
    assert.match(comparativa, /RindeCampo vs Excel/);
    assert.match(comparativa, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(comparativa, /Cuándo conviene Excel o cuaderno/i);
    assert.match(comparativa, /En hoja de ruta: todavía no disponible/i);

    const guia = htmlPorArchivo.get('guias/cierre-de-campana/index.html');
    assert.match(guia, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(guia, /href="\/funcionalidades\/precio-grano\/"/);
    assert.match(guia, /href="\/funcionalidades\/cierre-de-campana\/"/);

    const blogCosto = htmlPorArchivo.get('blog/como-calcular-costo-por-hectarea/index.html');
    assert.match(blogCosto, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(blogCosto, /Ejemplo ilustrativo/i);
    assert.match(blogCosto, /href="\/recursos\/calculadora-margen\/"/);

    const blogMargen = htmlPorArchivo.get('blog/precio-de-grano-y-margen/index.html');
    assert.match(blogMargen, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(blogMargen, /Los valores del ejemplo son ficticios/i);
    assert.match(blogMargen, /granos\.ar/i);
    assert.match(blogMargen, /no constituyen asesoramiento financiero/i);
    assert.match(blogMargen, /ventas de granos/i);
  });

  test('perfiles, comparativa nueva y guías nuevas están completos y enlazados', () => {
    const perfiles = ['casos/asesores/index.html', 'casos/agronomias/index.html', 'casos/productores/index.html', 'casos/contratistas/index.html'];
    assert.ok(perfiles.length >= 3);
    for (const archivo of perfiles) {
      assert.ok(htmlPorArchivo.has(archivo), `falta perfil ${archivo}`);
      assert.match(htmlPorArchivo.get(archivo), /Sin casos de éxito inventados/i, `${archivo}: debe aclarar que no hay testimonios inventados`);
    }
    assert.match(htmlPorArchivo.get('casos/index.html'), /RindeCampo según tu perfil de uso/);
    assert.match(htmlPorArchivo.get('casos/index.html'), /href="\/casos\/agronomias\/"/);
    assert.match(htmlPorArchivo.get('casos/index.html'), /href="\/casos\/contratistas\/"/);

    const comparativa = htmlPorArchivo.get('comparativas/software-generico/index.html');
    assert.match(comparativa, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(comparativa, /RindeCampo vs software agrícola genérico o ERP/i);
    assert.match(comparativa, /En hoja de ruta: todavía no disponible/i);
    assert.match(comparativa, /granos\.ar/i);
    assert.match(htmlPorArchivo.get('comparativas/index.html'), /href="\/comparativas\/software-generico\/"/);

    const guiaCosto = htmlPorArchivo.get('guias/costo-por-hectarea/index.html');
    assert.match(guiaCosto, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(guiaCosto, /Ejemplo ilustrativo/i);
    assert.match(guiaCosto, /href="\/recursos\/calculadora-margen\/"/);
    assert.match(guiaCosto, /href="\/funcionalidades\/stock\/"/);

    const guiaMargen = htmlPorArchivo.get('guias/precio-de-grano-y-margen/index.html');
    assert.match(guiaMargen, /<time datetime="2026-12-23">23 de diciembre de 2026<\/time>/);
    assert.match(guiaMargen, /Los valores del ejemplo son ficticios/i);
    assert.match(guiaMargen, /no constituyen asesoramiento financiero/i);
    assert.match(guiaMargen, /href="\/funcionalidades\/granos\/"/);

    assert.match(htmlPorArchivo.get('guias/index.html'), /href="\/guias\/costo-por-hectarea\/"/);
    assert.match(htmlPorArchivo.get('guias/index.html'), /href="\/guias\/precio-de-grano-y-margen\/"/);
    assert.match(htmlPorArchivo.get('recursos/index.html'), /href="\/guias\/costo-por-hectarea\/"/);
    assert.match(htmlPorArchivo.get('recursos/index.html'), /href="\/comparativas\/software-generico\/"/);

    const stock = htmlPorArchivo.get('funcionalidades/stock/index.html');
    assert.match(stock, /stock negativo/i);
    assert.match(stock, /sin doble conteo/i);
    assert.match(stock, /Siembra, Pulverización y Fertilización/);

    const granos = htmlPorArchivo.get('funcionalidades/granos/index.html');
    assert.match(granos, /granos\.ar/i);
    assert.match(granos, /pizarra, histórico, dólar y FAS teórico/i);
    assert.match(granos, /no constituyen asesoramiento financiero/i);
    assert.match(granos, /margen real/i);

    const portal = htmlPorArchivo.get('funcionalidades/portal/index.html');
    assert.match(portal, /SHA-256/);
    assert.match(portal, /noindex/i);
    assert.match(portal, /rate limit/i);
    assert.match(portal, /PDF de cierre/i);

    const superadmin = htmlPorArchivo.get('funcionalidades/superadmin/index.html');
    assert.match(superadmin, /KPIs/i);
    assert.match(superadmin, /exportación CSV/i);
    assert.match(superadmin, /conciliación/i);
    assert.match(superadmin, /webhook/i);
    assert.match(superadmin, /cobro automático/i);
  });

  test('calculadora está enlazada, es local y declara el cálculo sin red', () => {
    const html = htmlPorArchivo.get('recursos/calculadora-margen/index.html');
    assert.match(html, /id="calculadoraMargenForm"/);
    assert.match(html, /id="calcSuperficie"/);
    assert.match(html, /id="calcRinde"/);
    assert.match(html, /id="calcPrecio"/);
    assert.match(html, /id="calcCosto"/);
    assert.match(html, /id="calcError"/);
    assert.match(html, /id="calcResults"/);
    assert.match(html, /src="\/js\/public\/calculadora-margen\.js\?v=2026-12-23"/);
    assert.match(html, /Cálculo local/i);
    assert.match(html, /no se envían/i);
    assert.ok(fs.existsSync(path.join(WWWROOT, 'js', 'public', 'calculadora-margen.js')));

    const js = leer('js/public/calculadora-margen.js');
    assert.doesNotMatch(js, /\bfetch\s*\(|XMLHttpRequest|sendBeacon|WebSocket|EventSource/i);
    assert.doesNotMatch(js, /innerHTML|outerHTML|document\.write/i);
    assert.doesNotMatch(js, /https?:\/\//i);
  });
});

describe('MenuLateral y onboarding', () => {
  const rutaMenu = path.join(RAIZ_WEB, 'Views', 'Shared', 'Components', 'MenuLateral', 'Default.cshtml');
  const rutaOnboarding = path.join(RAIZ_WEB, 'Views', 'Home', '_Onboarding.cshtml');
  const fuenteMenu = fs.readFileSync(rutaMenu, 'utf8');
  const fuenteOnboarding = fs.readFileSync(rutaOnboarding, 'utf8');

  test('MenuLateral mantiene Carga offline y Marca del asesor condicionadas al rol', () => {
    assert.match(fuenteMenu, /puedeCargaOffline/);
    assert.equal((fuenteMenu.match(/href="\/Offline\/Index"/g) || []).length, 1);
    assert.equal((fuenteMenu.match(/href="\/MarcaAsesor\/Index"/g) || []).length, 1);
  });

  test('_Onboarding indica que el Plan Gratuito no incluye marca propia', () => {
    assert.match(fuenteOnboarding, /Plan Gratuito:/);
    assert.match(fuenteOnboarding, /sin marca propia/);
  });
});
