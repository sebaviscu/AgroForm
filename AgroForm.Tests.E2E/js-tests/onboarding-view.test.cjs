'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_HOME = path.join(RAIZ_WEB, 'Views', 'Home', 'Index.cshtml');
const RUTA_PARCIAL = path.join(RAIZ_WEB, 'Views', 'Home', '_Onboarding.cshtml');
const RUTA_CSS = path.join(RAIZ_WEB, 'wwwroot', 'css', 'onboarding.css');

const fuenteHome = fs.readFileSync(RUTA_HOME, 'utf8');
const fuenteParcial = fs.readFileSync(RUTA_PARCIAL, 'utf8');
const fuenteCss = fs.existsSync(RUTA_CSS) ? fs.readFileSync(RUTA_CSS, 'utf8') : '';

function sinComentarios(fuente) {
  return fuente
    .replace(/@\*[\s\S]*?\*@/g, '')
    .replace(/<!--[\s\S]*?-->/g, '');
}

const PROPIEDADES_ONBOARDING = [
  'EsPlanGratuito',
  'TieneCampo',
  'TieneLote',
  'TieneCampania',
  'TieneLabor',
  'TieneCierreCampania',
  'PasosCompletados',
  'TotalPasos',
  'Porcentaje',
  'Completado',
  'MaxCampos',
  'MaxLotes',
  'MaxHectareas',
  'MaxUsuarios',
  'MaxPdfPorCampania',
  'CamposActuales',
  'LotesActuales',
  'HectareasActuales',
  'UsuariosActuales'
];

function extraerBloqueOnboarding(fuente) {
  const inicio = fuente.indexOf('@if (Model.Onboarding != null)');
  assert.ok(inicio >= 0, 'falta el guard @if (Model.Onboarding != null) en Home');
  const llave = fuente.indexOf('{', inicio);
  assert.ok(llave >= 0, 'falta el bloque del guard de onboarding');
  let nivel = 0;
  for (let i = llave; i < fuente.length; i++) {
    if (fuente[i] === '{') nivel++;
    else if (fuente[i] === '}') {
      nivel--;
      if (nivel === 0) return fuente.slice(inicio, i + 1);
    }
  }
  assert.fail('bloque @if (Model.Onboarding != null) sin cerrar');
}

describe('onboarding: integración en Home', () => {
  it('con onboarding: Home incluye el parcial dentro del guard Model.Onboarding', () => {
    assert.match(fuenteHome, /@using\s+AgroForm\.Web\.Models\.IndexVM/);
    assert.match(fuenteHome, /@model\s+HomeIndexVM/);
    assert.match(fuenteHome, /@if\s*\(\s*Model\.Onboarding\s*!=\s*null\s*\)/);

    const bloque = extraerBloqueOnboarding(fuenteHome);
    assert.match(
      bloque,
      /@await\s+Html\.PartialAsync\(\s*"_Onboarding"\s*,\s*Model\.Onboarding\s*\)/
    );
  });

  it('sin onboarding: Home no renderiza tarjeta vacía ni invoca el parcial fuera del guard', () => {
    const bloque = extraerBloqueOnboarding(fuenteHome);
    const fueraDelGuard = fuenteHome.replace(bloque, '');

    assert.doesNotMatch(fueraDelGuard, /_Onboarding/);
    assert.doesNotMatch(fueraDelGuard, /Model\.Onboarding/);
    assert.doesNotMatch(fueraDelGuard, /onboardingCard/);
    assert.doesNotMatch(fuenteHome, /id="onboardingCard"/);
    assert.equal((fuenteHome.match(/_Onboarding/g) || []).length, 1);
    assert.equal((fuenteHome.match(/Html\.PartialAsync\(\s*"_Onboarding"/g) || []).length, 1);
  });

  it('Home conserva KPIs y componentes existentes', () => {
    assert.match(fuenteHome, /ViewData\["Title"\]\s*=\s*"Inicio"/);
    assert.match(fuenteHome, /Component\.InvokeAsync\("CamposActividades"\)/);
    assert.match(fuenteHome, /Component\.InvokeAsync\("TablaGastos"\)/);
    assert.match(fuenteHome, /Component\.InvokeAsync\("Lluvia"\)/);
    assert.match(fuenteHome, /Model\.CotizacionDolar/);
    assert.match(fuenteHome, /Model\.NombreCorizacion/);
    assert.match(fuenteHome, /Model\.HaSembradas/);
    assert.match(fuenteHome, /Model\.TotalAcopioTn/);
    assert.match(fuenteHome, /id="btnObtenerCotizacion"/);
    assert.match(fuenteHome, /id="txtGastos"/);
    assert.match(
      fuenteHome,
      /<script\s+src="~\/js\/views\/home\.js"\s+asp-append-version="true"><\/script>/
    );
  });

  it('Home referencia onboarding.css versionado', () => {
    assert.match(
      fuenteHome,
      /<link\s+rel="stylesheet"\s+href="~\/css\/onboarding\.css"\s+asp-append-version="true"\s*\/>/
    );
  });
});

describe('onboarding: parcial _Onboarding.cshtml', () => {
  it('está tipado con OnboardingVM y usa todas las propiedades del contrato', () => {
    assert.match(
      fuenteParcial,
      /@model\s+AgroForm\.Web\.Models\.IndexVM\.OnboardingVM/
    );
    for (const propiedad of PROPIEDADES_ONBOARDING) {
      assert.match(
        fuenteParcial,
        new RegExp(`Model\\.${propiedad}\\b`),
        `falta Model.${propiedad} en _Onboarding.cshtml`
      );
    }
  });

  it('muestra el título y los 5 pasos con sus rutas existentes', () => {
    assert.match(fuenteParcial, /Primeros pasos en RindeCampo/);
    assert.match(fuenteParcial, /Titulo\s*=\s*"Crear tu campo"/);
    assert.match(fuenteParcial, /Titulo\s*=\s*"Cargar lotes en la campaña"/);
    assert.match(fuenteParcial, /Titulo\s*=\s*"Crear una campaña"/);
    assert.match(fuenteParcial, /Titulo\s*=\s*"Cargar tu primera labor"/);
    assert.match(fuenteParcial, /Titulo\s*=\s*"Generar el cierre de campaña \(PDF\)"/);

    const pasos = fuenteParcial.match(/new\s*\{\s*Numero\s*=/g) || [];
    assert.equal(pasos.length, 5, 'el parcial debe definir exactamente 5 pasos');

    // Campo -> /Campo/Index; Lotes, Campaña y Cierre -> /Campania/Index; Labor -> /Actividad/Index
    assert.equal((fuenteParcial.match(/Url\s*=\s*"\/Campo\/Index"/g) || []).length, 1);
    assert.equal((fuenteParcial.match(/Url\s*=\s*"\/Campania\/Index"/g) || []).length, 3);
    assert.equal((fuenteParcial.match(/Url\s*=\s*"\/Actividad\/Index"/g) || []).length, 1);
    assert.match(
      fuenteParcial,
      /Titulo\s*=\s*"Cargar lotes en la campaña"[^\n]*Url\s*=\s*"\/Campania\/Index"/
    );

    // Cada paso se renderiza como enlace a la ruta correspondiente.
    assert.match(fuenteParcial, /<a\s[^>]*href="@paso\.Url"/);
    assert.match(fuenteParcial, /@foreach\s*\(\s*var\s+paso\s+in\s+pasos\s*\)/);
  });

  it('muestra barra de progreso, porcentaje, estado de cada paso y mensaje de completado', () => {
    assert.match(fuenteParcial, /<progress\s+class="onboarding-progress"\s+value="@Model\.Porcentaje"\s+max="100"/);
    assert.match(fuenteParcial, /@\(Model\.Porcentaje\)%/);
    assert.match(fuenteParcial, /@Model\.PasosCompletados/);
    assert.match(fuenteParcial, /@Model\.TotalPasos/);
    assert.match(fuenteParcial, /onboarding-step-badge--done/);
    assert.match(fuenteParcial, /onboarding-step-badge--pending/);
    assert.match(fuenteParcial, /@\(paso\.Hecho\s*\?\s*"Listo"\s*:\s*"Pendiente"\)/);
    assert.match(fuenteParcial, /¡Listo! Ya generaste tu primer cierre de campaña\./);
    assert.match(fuenteParcial, /@if\s*\(\s*Model\.Completado\s*\)/);
    assert.match(fuenteParcial, /data-bs-toggle="collapse"/);
    assert.match(fuenteParcial, /data-bs-target="#onboardingPasos"/);
    assert.match(fuenteParcial, /aria-controls="onboardingPasos"/);
  });

  it('muestra el Plan Gratuito con límites, uso actual y CTA de upgrade', () => {
    assert.match(fuenteParcial, /@if\s*\(\s*Model\.EsPlanGratuito\s*\)/);
    assert.match(fuenteParcial, /Plan Gratuito:/);
    assert.match(fuenteParcial, /@Model\.MaxCampos/);
    assert.match(fuenteParcial, /@Model\.MaxHectareas\.ToString\("N0"\)/);
    assert.match(fuenteParcial, /@Model\.MaxLotes/);
    assert.match(fuenteParcial, /@Model\.MaxUsuarios/);
    assert.match(
      fuenteParcial,
      /Model\.MaxPdfPorCampania\s*>\s*0\s*\?\s*Model\.MaxPdfPorCampania\s*:\s*1/
    );
    assert.match(fuenteParcial, /maxPdfPorCampania/);
    assert.match(fuenteParcial, /PDF de cierre por campaña/);
    assert.match(fuenteParcial, /sin marca propia/);
    assert.match(fuenteParcial, /href="\/Plan\/MiPlan"/);
    assert.match(fuenteParcial, /href="\/Plan\/MiPlan"/);
    assert.match(fuenteParcial, /Ver planes y suscripciones/);
    assert.match(fuenteParcial, /Gestion.*plan y el estado de la suscripci.*n desde la app\./);

    const usos = [
      ['CamposActuales', 'MaxCampos'],
      ['LotesActuales', 'MaxLotes'],
      ['HectareasActuales', 'MaxHectareas'],
      ['UsuariosActuales', 'MaxUsuarios']
    ];
    for (const [actual, maximo] of usos) {
      assert.match(
        fuenteParcial,
        new RegExp(`Model\\.${actual}[\\s\\S]{0,120}Model\\.${maximo}`),
        `falta el uso ${actual}/${maximo}`
      );
    }
  });

  it('es compatible con CSP: sin scripts inline, on*, style inline, CDN, @Html.Raw ni Bootstrap 4', () => {
    const contenido = sinComentarios(fuenteParcial);
    assert.doesNotMatch(contenido, /<script\b/i);
    assert.doesNotMatch(contenido, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(contenido, /\sstyle\s*=\s*["']/i);
    assert.doesNotMatch(contenido, /<style\b/i);
    assert.doesNotMatch(contenido, /@Html\.Raw/);
    assert.doesNotMatch(contenido, /https?:\/\//i);
    assert.doesNotMatch(
      contenido,
      /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
    assert.doesNotMatch(contenido, /data-bs-html="true"/);
    assert.doesNotMatch(contenido, /\b(form-group|data-dismiss|input-group-addon)\b/);
  });

  it('Home no agrega scripts inline, on*, CDN ni @Html.Raw', () => {
    const contenido = sinComentarios(fuenteHome);
    assert.doesNotMatch(contenido, /@Html\.Raw/);
    assert.doesNotMatch(contenido, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
    assert.doesNotMatch(contenido, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
    assert.doesNotMatch(contenido, /\son[a-z]+\s*=\s*["']/i);
    assert.doesNotMatch(
      contenido,
      /(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i
    );
  });
});

describe('onboarding: hoja de estilos', () => {
  it('onboarding.css existe, tiene contenido y define los estilos del onboarding', () => {
    assert.ok(fs.existsSync(RUTA_CSS), 'falta wwwroot/css/onboarding.css');
    assert.ok(fuenteCss.trim().length > 0, 'onboarding.css está vacío');
    assert.match(fuenteCss, /\.onboarding-progress\b/);
    assert.match(fuenteCss, /\.onboarding-step-link\b/);
    assert.match(fuenteCss, /\.onboarding-step-badge\b/);
    assert.match(fuenteCss, /\.onboarding-usage\b/);
    assert.match(fuenteCss, /\.onboarding-toggle\b/);
    // Sin CDNs ni imports remotos en la hoja local.
    assert.doesNotMatch(fuenteCss, /@import\s+url\(\s*["']?https?:/i);
    assert.doesNotMatch(fuenteCss, /url\(\s*["']?https?:/i);
  });
});
