#!/usr/bin/env node
'use strict';

/**
 * Genera de forma determinística los precios, límites y prueba publicados en la
 * landing a partir de la fuente única `AgroForm.Web/wwwroot/pricing.json`.
 *
 * Uso:
 *   node scripts/generate-landing-pricing.cjs            # actualiza los archivos
 *   node scripts/generate-landing-pricing.cjs --check    # verifica que no haya diferencias
 *   node scripts/generate-landing-pricing.cjs --root DIR # trabaja sobre otra raíz wwwroot (tests)
 */

const fs = require('node:fs');
const path = require('node:path');

const BASE = 'https://www.rindecampo.com.ar';
const WWWROOT_DEFAULT = path.resolve(__dirname, '..', '..', 'AgroForm.Web', 'wwwroot');

function parseArgs(argv) {
  let check = false;
  let root = process.env.AGROFORM_WEB_ROOT ? path.resolve(process.env.AGROFORM_WEB_ROOT) : WWWROOT_DEFAULT;

  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--check') {
      check = true;
    } else if (arg === '--root') {
      const value = argv[i + 1];
      if (!value) throw new Error('Falta el valor de --root');
      root = path.resolve(value);
      i += 1;
    } else if (arg.startsWith('--root=')) {
      root = path.resolve(arg.slice('--root='.length));
    } else {
      throw new Error(`Argumento desconocido: ${arg}`);
    }
  }

  return { check, root };
}

function escaparHtml(valor) {
  return String(valor)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

function formatearMiles(valor) {
  return String(valor).replace(/\B(?=(\d{3})+(?!\d))/g, '.');
}

function precioTexto(plan) {
  if (Number(plan.monthlyPrice) === 0) {
    return `${plan.currency} 0`;
  }
  return `${plan.currency} ${formatearMiles(plan.monthlyPrice)}/mes`;
}

function planPorId(pricing, id) {
  const plan = pricing.plans.find((p) => p.id === id);
  if (!plan) throw new Error(`pricing.json: falta el plan "${id}"`);
  return plan;
}

function planGratuito(pricing) {
  return planPorId(pricing, 'gratuito');
}

function planPremium(pricing) {
  return planPorId(pricing, 'premium');
}

function planAsesor(pricing) {
  return planPorId(pricing, 'asesor-empresa');
}

function esGratuito(plan) {
  return Number(plan.monthlyPrice) === 0;
}

function diasPrueba(pricing, plan) {
  if (plan.trialDays !== undefined && plan.trialDays !== null) return plan.trialDays;
  return pricing.billing.trialDays;
}

function limiteCampo(plan) {
  const l = plan.limits || {};
  if (l.campos === null || l.campos === undefined) {
    return 'Sin límite de campos configurado';
  }
  let texto = `${l.campos} campo${Number(l.campos) === 1 ? '' : 's'}`;
  const extras = [];
  if (l.hectareasPorCampo !== null && l.hectareasPorCampo !== undefined) {
    extras.push(`hasta ${l.hectareasPorCampo} ha`);
  }
  if (l.lotes !== null && l.lotes !== undefined) {
    extras.push(`${l.lotes} lotes`);
  }
  if (extras.length > 0) texto += ` (${extras.join(' y ')})`;
  return texto;
}

function limiteUsuarios(plan) {
  const l = plan.limits || {};
  if (l.usuarios === null || l.usuarios === undefined) {
    return 'Usuarios según plan';
  }
  const partes = [`${l.usuarios} usuario${Number(l.usuarios) === 1 ? '' : 's'}`];
  if (l.campanias !== null && l.campanias !== undefined) {
    partes.push(`${l.campanias} campaña${Number(l.campanias) === 1 ? '' : 's'}`);
  }
  return partes.join(' y ');
}

function limitePdf(plan) {
  const l = plan.limits || {};
  if (l.pdfCierrePorCampania === null || l.pdfCierrePorCampania === undefined) {
    return 'PDF de cierre según uso razonable configurable';
  }
  return `${l.pdfCierrePorCampania} PDF de cierre por campaña (límite vigente configurable)`;
}

function textoMarca(plan) {
  const l = plan.limits || {};
  return l.marcaAsesor ? 'Con marca propia del asesor' : 'Sin marca propia del asesor';
}

function estadoPlan(plan) {
  return esGratuito(plan) ? 'Beta gratuita' : 'En preparación / beta';
}

function textoCobroCorto(pricing) {
  if (pricing.billing.automaticChargingActive) return 'Cobro automático activo';
  return 'Suscripciones con Mercado Pago implementadas; cobro automático pendiente de credenciales/activación (sin cobro automático activo)';
}

function textoCobroTabla(pricing, plan) {
  if (esGratuito(plan)) return 'No aplica';
  if (pricing.billing.automaticChargingActive) return 'Activo';
  return 'En preparación (integración con Mercado Pago implementada; cobro automático pendiente de credenciales/activación)';
}

function notaPlan(plan) {
  if (esGratuito(plan)) return 'Sin tarjeta. Precio de referencia en beta.';
  return 'Precio de referencia configurable. Plan en preparación/beta; suscripciones con Mercado Pago implementadas y cobro automático pendiente de credenciales/activación.';
}

function caracteristicasPlan(pricing, plan) {
  const l = plan.limits || {};
  if (esGratuito(plan)) {
    const items = [
      limiteCampo(plan),
      limiteUsuarios(plan),
      'Labores, gastos, cosecha y cierre en PDF',
      limitePdf(plan),
      'Carga offline (PWA) en beta',
      l.marcaAsesor ? 'Con marca propia del asesor' : 'Sin marca propia del asesor'
    ];
    return items;
  }

  const items = [];
  if (l.campos === null || l.campos === undefined) {
    items.push('Sin los límites del plan Gratuito (uso razonable configurable)');
  }
  if (l.marcaAsesor) {
    items.push(plan.id === 'asesor-empresa'
      ? 'Marca del asesor en informes y resúmenes'
      : 'Marca del asesor en PDF y resumen compartido');
  }
  items.push('Cierre compartible con link de solo lectura');
  if (plan.id === 'premium') {
    items.push(`Prueba de ${diasPrueba(pricing, plan)} días configurable (en preparación)`);
  } else {
    items.push('Gestión multi-cliente y multi-licencia');
    items.push('Acompañamiento y onboarding asistido');
    items.push('Condiciones y límites a definir con el equipo');
  }
  return items;
}

function renderPlanCards(pricing, variante) {
  const lines = [];

  for (const plan of pricing.plans) {
    const free = esGratuito(plan);
    const corto = plan.shortName && plan.shortName !== plan.name
      ? ` <span class="fs-6 fw-normal text-muted">(${escaparHtml(plan.shortName)})</span>`
      : '';
    const cardClass = free ? 'border-success' : 'border-0 shadow-sm';
    const badgeClass = free ? 'bg-success' : 'bg-secondary';
    const priceClass = free ? 'plan-price mb-1' : 'plan-price plan-price-muted mb-1';
    const botonClass = free ? 'btn btn-success' : 'btn btn-outline-success';
    const botonHref = variante === 'precios' ? '/Access/Registro' : `/precios/#${plan.id}`;
    const botonTexto = variante === 'precios'
      ? (free ? 'Probar gratis' : 'Anotarme en la beta')
      : 'Ver detalle del plan';
    const idAttr = variante === 'precios' ? ` id="${escaparHtml(plan.id)}"` : '';

    lines.push(`<div class="col-md-6 col-lg-4" data-plan-id="${escaparHtml(plan.id)}">`);
    lines.push(`  <div class="card plan-card h-100 ${cardClass}"${idAttr}>`);
    lines.push('    <div class="card-body d-flex flex-column">');
    lines.push(`      <span class="badge ${badgeClass} align-self-start mb-2">${escaparHtml(estadoPlan(plan))}</span>`);
    lines.push(`      <h3 class="h4 fw-bold">${escaparHtml(plan.name)}${corto}</h3>`);
    lines.push(`      <div class="${priceClass}">${escaparHtml(precioTexto(plan))}</div>`);
    lines.push(`      <p class="small text-muted">${escaparHtml(notaPlan(plan))}</p>`);
    lines.push('      <ul class="list-unstyled plan-features mb-4">');
    for (const item of caracteristicasPlan(pricing, plan)) {
      lines.push(`        <li><i class="ph ph-check-circle me-2"></i>${escaparHtml(item)}</li>`);
    }
    lines.push('      </ul>');
    lines.push(`      <a href="${botonHref}" class="${botonClass} rounded-pill mt-auto fw-semibold">${botonTexto}</a>`);
    lines.push('    </div>');
    lines.push('  </div>');
    lines.push('</div>');
  }

  return lines.join('\n');
}

function renderPreciosTabla(pricing) {
  const g = planGratuito(pricing);
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  const planes = [g, p, a];
  const l = g.limits || {};

  const filas = [
    ['Precio de referencia', planes.map((plan) => precioTexto(plan))],
    ['Estado', planes.map((plan) => estadoPlan(plan))],
    ['Campos y superficie', planes.map((plan) => {
      if (plan.id === g.id) {
        const ha = l.hectareasPorCampo !== null && l.hectareasPorCampo !== undefined ? `, hasta ${l.hectareasPorCampo} ha` : '';
        return `${loteCampoSimple(plan)}${ha}`;
      }
      if (plan.id === a.id) return 'Multi-cliente y multi-licencia';
      return 'Sin los límites del Gratuito (uso razonable configurable)';
    })],
    ['Lotes y usuarios', planes.map((plan) => {
      if (plan.id === g.id) {
        const partes = [];
        if (l.lotes !== null && l.lotes !== undefined) partes.push(`${l.lotes} lotes`);
        if (l.usuarios !== null && l.usuarios !== undefined) partes.push(`${l.usuarios} usuario${Number(l.usuarios) === 1 ? '' : 's'}`);
        return partes.join(', ');
      }
      return plan.id === a.id ? 'Configurable según equipo' : 'Configurable según uso razonable';
    })],
    ['Campañas', planes.map((plan) => {
      if (plan.id === g.id) {
        return l.campanias !== null && l.campanias !== undefined
          ? `${l.campanias} campaña${Number(l.campanias) === 1 ? '' : 's'}`
          : 'Según plan';
      }
      return 'Sin el límite del Gratuito';
    })],
    ['PDF de cierre', planes.map((plan) => {
      if (plan.id === g.id) return limitePdf(plan);
      return 'Según uso razonable configurable';
    })],
    ['Marca del asesor', planes.map((plan) => {
      if (plan.id === g.id) return l.marcaAsesor ? 'Incluida' : 'No incluida (sin marca propia)';
      return (plan.limits || {}).marcaAsesor ? 'Sí, en planes habilitados' : 'No incluida';
    })],
    ['Cierre compartible', planes.map((plan) => {
      if (plan.id === g.id) return 'Sí, con expiración y revocación';
      return (plan.limits || {}).marcaAsesor ? 'Sí, con marca del asesor' : 'Sí, con expiración y revocación';
    })],
    ['Prueba de Premium', planes.map((plan) => {
      if (plan.id === g.id) return '—';
      if (plan.id === p.id) return `${diasPrueba(pricing, plan)} días configurables (previsto, según disponibilidad de beta)`;
      return 'A definir con el equipo';
    })],
    ['Cobro automático', planes.map((plan) => textoCobroTabla(pricing, plan))]
  ];

  const lines = [];
  for (const [label, celdas] of filas) {
    lines.push('<tr>');
    lines.push(`  <th scope="row">${escaparHtml(label)}</th>`);
    for (const celda of celdas) {
      lines.push(`  <td>${escaparHtml(celda)}</td>`);
    }
    lines.push('</tr>');
  }
  return lines.join('\n');
}

function loteCampoSimple(plan) {
  const l = plan.limits || {};
  if (l.campos === null || l.campos === undefined) return 'Sin límite de campos';
  return `${l.campos} campo${Number(l.campos) === 1 ? '' : 's'}`;
}

function respuestaFaqGratuito(pricing) {
  const g = planGratuito(pricing);
  const l = g.limits || {};
  const marca = l.marcaAsesor ? 'Incluye marca propia del asesor.' : 'No incluye marca propia del asesor.';
  return `El plan ${g.name} (${g.shortName || 'Campo Único'}) en beta cuesta ${precioTexto(g)} e incluye ${limiteCampo(g)}; ${limiteUsuarios(g)}; y ${limitePdf(g)}. ${marca}`;
}

function respuestaFaqPremium(pricing) {
  const p = planPremium(pricing);
  return `${p.name} está en preparación/beta con un precio de referencia configurable de ${precioTexto(p)}. Agrega la marca del asesor en PDF y resumen compartido y quita los límites del plan Gratuito (con uso razonable configurable). La prueba prevista es de ${diasPrueba(pricing, p)} días configurables.`;
}

function respuestaFaqAsesor(pricing) {
  const a = planAsesor(pricing);
  return `Para asesores, agronomías, cooperativas o equipos que gestionan varios clientes o establecimientos. Su precio de referencia configurable es ${precioTexto(a)}; las condiciones y límites se definen con el equipo durante la beta.`;
}

function respuestaFaqMercadoPago(pricing) {
  if (pricing.billing.automaticChargingActive) {
    return 'Sí. La integración de suscripciones con Mercado Pago está activa y el cobro automático puede gestionarse desde la app.';
  }
  return 'No hay cobro automático activo todavía. La integración de suscripciones con Mercado Pago (preapproval, webhook, conciliación y estados con gracia) está implementada en la app; el cobro automático queda pendiente de que el owner cargue credenciales y valide sandbox. Los planes pagos siguen en preparación/beta y siguen sin cobro automático activo; si querés participar de la beta, escribinos a hola@rindecampo.com.ar.';
}

function metaDescripcionPrecios(pricing) {
  const g = planGratuito(pricing);
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  const cierre = pricing.billing.automaticChargingActive ? 'Cobro automático activo.' : 'Sin cobro automático activo.';
  return `Planes de RindeCampo: ${g.name} ${precioTexto(g)}, ${p.name} ${precioTexto(p)} y ${a.name} ${precioTexto(a)}, de referencia configurables. ${cierre}`;
}

function renderPreciosMetaTag(pricing, tipo) {
  const descripcion = escaparHtml(metaDescripcionPrecios(pricing));
  if (tipo === 'descripcion') return `<meta name="description" content="${descripcion}" />`;
  if (tipo === 'og') return `<meta property="og:description" content="${descripcion}" />`;
  if (tipo === 'twitter') return `<meta name="twitter:description" content="${descripcion}" />`;
  throw new Error(`Tipo de meta desconocido: ${tipo}`);
}

function renderIaPlan(pricing) {
  const g = planGratuito(pricing);
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  const l = g.limits || {};
  const lineas = [
    '<span class="section-kicker">Plan gratuito</span>',
    `<h2 class="h4 fw-bold">${escaparHtml(g.name)} (${escaparHtml(g.shortName || 'Campo Único')})</h2>`,
    '<p class="text-muted small">Beta sin tarjeta para probar el flujo completo con un campo.</p>',
    '<ul class="list-unstyled plan-features mb-3">',
    `  <li><i class="ph ph-check-circle me-2"></i>${escaparHtml(precioTexto(g))}</li>`,
    `  <li><i class="ph ph-check-circle me-2"></i>${escaparHtml(limiteCampo(g))}</li>`,
    `  <li><i class="ph ph-check-circle me-2"></i>${escaparHtml(limiteUsuarios(g))}</li>`,
    `  <li><i class="ph ph-check-circle me-2"></i>${escaparHtml(limitePdf(g))}</li>`,
    `  <li><i class="ph ph-x-circle me-2"></i>${l.marcaAsesor ? 'Con marca propia' : 'Sin marca propia'}</li>`,
    '</ul>',
    '<p class="small text-muted mb-0">',
    `  Los planes <strong>${escaparHtml(p.name)}</strong> (${escaparHtml(precioTexto(p))}) y <strong>${escaparHtml(a.name)}</strong> (${escaparHtml(precioTexto(a))}) están en preparación/beta con precios de referencia configurables y sin cobro automático activo. La integración de suscripciones con Mercado Pago está implementada en la app; el cobro automático sigue pendiente de credenciales y activación. La prueba prevista de Premium es de ${diasPrueba(pricing, p)} días configurables.`,
    '</p>'
  ];
  return lineas.join('\n');
}

function renderLlmsRespuestaPagos(pricing) {
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  if (pricing.billing.automaticChargingActive) {
    return `- **¿Los planes pagos ya se cobran?** Sí. ${p.name} (${precioTexto(p)}) y ${a.name} (${precioTexto(a)}) tienen cobro automático activo con precio de referencia configurable.`;
  }
  return `- **¿Los planes pagos ya se cobran?** No hay cobro automático activo. ${p.name} (${precioTexto(p)}) y ${a.name} (${precioTexto(a)}) están en preparación/beta con precios de referencia configurables y siguen sin cobro automático activo. La integración de suscripciones con Mercado Pago está implementada en la app, pero el cobro automático sigue pendiente de credenciales y activación.`;
}

function renderLlmsPlanes(pricing) {
  const lines = [];
  for (const plan of pricing.plans) {
    if (esGratuito(plan)) {
      const l = plan.limits || {};
      const marca = l.marcaAsesor ? 'con marca propia' : 'sin marca propia';
      lines.push(`- **${plan.name} (${plan.shortName || 'Campo Único'}):** ${precioTexto(plan)} en beta; ${limiteCampo(plan)}, ${limiteUsuarios(plan)}, ${limitePdf(plan)}; ${marca}; sin tarjeta.`);
    } else {
      const trial = plan.trialDays !== undefined && plan.trialDays !== null
        ? `, prueba prevista de ${plan.trialDays} días configurable`
        : '';
      const descripcion = plan.id === 'premium'
        ? 'sin los límites del plan Gratuito (uso razonable configurable), marca del asesor en PDF y resumen'
        : 'para asesores, agronomías, cooperativas y equipos con varios clientes o establecimientos; condiciones y límites a definir con el equipo';
      const cobro = pricing.billing.automaticChargingActive ? 'cobro automático activo' : 'sin cobro automático activo';
      lines.push(`- **${plan.name}:** ${precioTexto(plan)} (precio de referencia configurable); en preparación/beta; ${descripcion}${trial}; ${cobro}.`);
    }
  }
  return lines.join('\n');
}

function renderLlmsNotaGratuito(pricing) {
  const g = planGratuito(pricing);
  const l = g.limits || {};
  const marca = l.marcaAsesor ? 'con marca propia' : 'sin marca propia';
  return `- El plan gratuito "${g.shortName || 'Campo Único'}" tiene límites: ${limiteCampo(g)}; ${limiteUsuarios(g)}; y ${limitePdf(g)}, ${marca}.`;
}

function renderLlmsFullResumen(pricing) {
  const g = planGratuito(pricing);
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  return `RindeCampo está en beta abierta. El plan Gratuito (Campo Único) cuesta ${precioTexto(g)} y permite probar el flujo con un campo. Los planes ${p.name} y ${a.name} están en preparación/beta con precios de referencia configurables (placeholder) y sin cobro automático activo.`;
}

function renderLlmsFullBilling(pricing) {
  if (pricing.billing.automaticChargingActive) {
    return 'La integración de suscripciones con Mercado Pago está activa: el cobro automático puede gestionarse desde la app.';
  }
  return 'La integración de suscripciones con Mercado Pago (preapproval, webhook, conciliación y estados con gracia) está implementada en la app. El cobro automático no está activo en beta: queda pendiente de que el owner cargue credenciales y valide sandbox. No hay cobro automático disponible hoy.';
}

function renderLlmsFullFaqPlanes(pricing) {
  const g = planGratuito(pricing);
  const p = planPremium(pricing);
  const a = planAsesor(pricing);
  return `${g.name} ${precioTexto(g)}, ${p.name} ${precioTexto(p)} y ${a.name} ${precioTexto(a)}. Los importes son precios de referencia configurables; los planes pagos están en preparación/beta y no hay cobro automático activo.`;
}

function buildOfertas(pricing) {
  return pricing.plans.map((plan) => {
    const free = esGratuito(plan);
    const cobro = pricing.billing.automaticChargingActive
      ? 'cobro automático activo'
      : 'suscripciones con Mercado Pago implementadas; cobro automático pendiente de credenciales/activación, sin cobro automático activo';
    return {
      '@type': 'Offer',
      name: `Plan ${plan.name}`,
      url: `${BASE}/precios/#${plan.id}`,
      price: String(plan.monthlyPrice),
      priceCurrency: plan.currency,
      availability: free || pricing.billing.automaticChargingActive
        ? 'https://schema.org/InStock'
        : 'https://schema.org/PreOrder',
      description: `${precioTexto(plan)} — precio de referencia configurable; ${free ? 'plan gratuito en beta' : 'plan pago en preparación/beta'}; ${cobro}.`
    };
  });
}

function nodoGrafo(data, tipo) {
  return data['@graph'].find((nodo) => nodo['@type'] === tipo);
}

function actualizarJsonLd(html, archivo, actualizador) {
  const regex = /(<script\s+type="application\/ld\+json">)([\s\S]*?)(<\/script>)/i;
  const match = html.match(regex);
  if (!match) throw new Error(`${archivo}: no se encontró JSON-LD`);
  let data;
  try {
    data = JSON.parse(match[2]);
  } catch (error) {
    throw new Error(`${archivo}: JSON-LD inválido (${error.message})`);
  }
  if (!Array.isArray(data['@graph'])) {
    throw new Error(`${archivo}: JSON-LD sin @graph array`);
  }
  actualizador(data);
  const reemplazo = `${match[1]}\n${JSON.stringify(data, null, 2)}\n${match[3]}`;
  return html.replace(regex, () => reemplazo);
}

function actualizarOfertas(data, pricing) {
  const software = nodoGrafo(data, 'SoftwareApplication');
  if (!software) throw new Error('JSON-LD sin SoftwareApplication');
  software.offers = buildOfertas(pricing);
}

function actualizarDescripcionWebPage(data, descripcion) {
  const pagina = nodoGrafo(data, 'WebPage');
  if (pagina) pagina.description = descripcion;
}

function actualizarRespuestasFaq(data, respuestas) {
  const faq = nodoGrafo(data, 'FAQPage');
  if (!faq || !Array.isArray(faq.mainEntity)) throw new Error('JSON-LD sin FAQPage');
  for (const [pregunta, respuesta] of Object.entries(respuestas)) {
    const item = faq.mainEntity.find((entrada) => entrada.name === pregunta);
    if (!item) throw new Error(`No se encontró la pregunta FAQ: ${pregunta}`);
    item.acceptedAnswer.text = respuesta;
  }
}

function reemplazarBloque(contenido, nombre, nuevoContenido, archivo) {
  const inicio = `<!-- pricing:inicio:${nombre} -->`;
  const fin = `<!-- pricing:fin:${nombre} -->`;
  const indiceInicio = contenido.indexOf(inicio);
  if (indiceInicio === -1) throw new Error(`${archivo}: falta el marcador ${inicio}`);
  if (contenido.indexOf(inicio, indiceInicio + inicio.length) !== -1) {
    throw new Error(`${archivo}: marcador duplicado ${inicio}`);
  }
  const indiceFin = contenido.indexOf(fin, indiceInicio + inicio.length);
  if (indiceFin === -1) throw new Error(`${archivo}: falta el marcador ${fin}`);

  const eol = contenido.includes('\r\n') ? '\r\n' : '\n';
  const prefijo = contenido.slice(0, indiceInicio);
  const coincidenciaIndentacion = prefijo.match(/([ \t]*)$/);
  const indentacion = coincidenciaIndentacion ? coincidenciaIndentacion[1] : '';

  const lineas = String(nuevoContenido).replace(/\r\n/g, '\n').split('\n');
  const cuerpo = lineas
    .map((linea) => (linea.length > 0 ? `${indentacion}${linea}` : ''))
    .join(eol);

  const desde = indiceInicio + inicio.length;
  const antes = contenido.slice(0, desde);
  const despues = contenido.slice(indiceFin);
  return `${antes}${eol}${cuerpo}${eol}${indentacion}${despues}`;
}

function generar(pricing, contenido, archivo) {
  let salida = contenido;

  if (archivo === 'index.html') {
    salida = reemplazarBloque(salida, 'index-planes', renderPlanCards(pricing, 'index'), archivo);
    salida = actualizarJsonLd(salida, archivo, (data) => {
      actualizarOfertas(data, pricing);
    });
  } else if (archivo === 'precios/index.html') {
    salida = reemplazarBloque(salida, 'precios-meta-descripcion', renderPreciosMetaTag(pricing, 'descripcion'), archivo);
    salida = reemplazarBloque(salida, 'precios-meta-og', renderPreciosMetaTag(pricing, 'og'), archivo);
    salida = reemplazarBloque(salida, 'precios-meta-twitter', renderPreciosMetaTag(pricing, 'twitter'), archivo);
    salida = reemplazarBloque(salida, 'precios-planes', renderPlanCards(pricing, 'precios'), archivo);
    salida = reemplazarBloque(salida, 'precios-tabla', renderPreciosTabla(pricing), archivo);
    const respuestas = {
      '¿Qué incluye el plan Gratuito?': respuestaFaqGratuito(pricing),
      '¿Qué agrega el plan Premium?': respuestaFaqPremium(pricing),
      '¿Para quién es el plan Asesor/Empresa?': respuestaFaqAsesor(pricing),
      '¿Ya hay cobro automático con Mercado Pago?': respuestaFaqMercadoPago(pricing)
    };
    salida = reemplazarBloque(salida, 'precios-faq-gratuito', respuestas['¿Qué incluye el plan Gratuito?'], archivo);
    salida = reemplazarBloque(salida, 'precios-faq-premium', respuestas['¿Qué agrega el plan Premium?'], archivo);
    salida = reemplazarBloque(salida, 'precios-faq-asesor', respuestas['¿Para quién es el plan Asesor/Empresa?'], archivo);
    salida = reemplazarBloque(salida, 'precios-faq-mp', respuestas['¿Ya hay cobro automático con Mercado Pago?'], archivo);
    salida = actualizarJsonLd(salida, archivo, (data) => {
      actualizarOfertas(data, pricing);
      actualizarDescripcionWebPage(data, metaDescripcionPrecios(pricing));
      actualizarRespuestasFaq(data, respuestas);
    });
  } else if (archivo === 'ia/index.html') {
    salida = reemplazarBloque(salida, 'ia-plan', renderIaPlan(pricing), archivo);
    const respuestas = {
      '¿Qué incluye el plan gratuito?': respuestaFaqGratuito(pricing),
      '¿Ya se puede pagar con Mercado Pago?': respuestaFaqMercadoPago(pricing)
    };
    salida = reemplazarBloque(salida, 'ia-faq-gratuito', respuestas['¿Qué incluye el plan gratuito?'], archivo);
    salida = reemplazarBloque(salida, 'ia-faq-pagos', respuestas['¿Ya se puede pagar con Mercado Pago?'], archivo);
    salida = actualizarJsonLd(salida, archivo, (data) => {
      actualizarOfertas(data, pricing);
      actualizarRespuestasFaq(data, respuestas);
    });
  } else if (archivo === 'llms.txt') {
    salida = reemplazarBloque(salida, 'llms-respuesta-pagos', renderLlmsRespuestaPagos(pricing), archivo);
    salida = reemplazarBloque(salida, 'llms-planes', renderLlmsPlanes(pricing), archivo);
    salida = reemplazarBloque(salida, 'llms-nota-gratuito', renderLlmsNotaGratuito(pricing), archivo);
  } else if (archivo === 'llms-full.txt') {
    salida = reemplazarBloque(salida, 'llms-full-resumen', renderLlmsFullResumen(pricing), archivo);
    salida = reemplazarBloque(salida, 'llms-full-planes', renderLlmsPlanes(pricing), archivo);
    salida = reemplazarBloque(salida, 'llms-full-billing', renderLlmsFullBilling(pricing), archivo);
    salida = reemplazarBloque(salida, 'llms-full-faq-planes', renderLlmsFullFaqPlanes(pricing), archivo);
  }

  return salida;
}

function ejecutar() {
  const { check, root } = parseArgs(process.argv.slice(2));
  const rutaPricing = path.join(root, 'pricing.json');
  if (!fs.existsSync(rutaPricing)) {
    throw new Error(`No existe ${rutaPricing}`);
  }
  const pricing = JSON.parse(fs.readFileSync(rutaPricing, 'utf8'));
  if (pricing.schema !== 'rindecampo-pricing-v1') {
    throw new Error(`pricing.json: schema inesperado "${pricing.schema}"`);
  }
  if (!Array.isArray(pricing.plans) || pricing.plans.length === 0) {
    throw new Error('pricing.json: plans vacío');
  }

  const archivos = [
    'index.html',
    'precios/index.html',
    'ia/index.html',
    'llms.txt',
    'llms-full.txt'
  ];

  const diferencias = [];
  for (const archivo of archivos) {
    const ruta = path.join(root, ...archivo.split('/'));
    if (!fs.existsSync(ruta)) throw new Error(`No existe ${ruta}`);
    const actual = fs.readFileSync(ruta, 'utf8');
    const esperado = generar(pricing, actual, archivo);
    if (esperado !== actual) {
      diferencias.push(archivo);
      if (!check) fs.writeFileSync(ruta, esperado, 'utf8');
    }
  }

  if (check) {
    if (diferencias.length > 0) {
      console.error(`Precios desactualizados respecto de pricing.json: ${diferencias.join(', ')}`);
      process.exit(1);
    }
    console.log(`OK: ${archivos.length} archivos consistentes con pricing.json`);
    return;
  }

  if (diferencias.length > 0) {
    console.log(`Actualizados con pricing.json: ${diferencias.join(', ')}`);
  } else {
    console.log('Sin cambios: los archivos ya estaban consistentes con pricing.json');
  }
}

if (require.main === module) {
  try {
    ejecutar();
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}

module.exports = {
  precioTexto,
  metaDescripcionPrecios,
  renderPlanCards,
  renderPreciosTabla,
  renderIaPlan,
  renderLlmsPlanes,
  buildOfertas,
  generar,
  parseArgs,
  reemplazarBloque
};
