import { expect, test } from '@playwright/test';
import * as fs from 'node:fs';
import * as path from 'node:path';

// Tests estáticos de regresión (T1.6 del plan de seguridad): leen archivos del
// repositorio y no usan `page` ni `request`, así corren sin la aplicación
// levantada.
const RAIZ_REPO = path.resolve(__dirname, '..', '..');
const WEB_ROOT = path.join(RAIZ_REPO, 'AgroForm.Web');

function leerArchivo(...partes: string[]): string {
  return fs.readFileSync(path.join(...partes), 'utf8');
}

test('layout.js construye la opción de moneda sin interpolar HTML crudo', () => {
  const layoutJs = leerArchivo(WEB_ROOT, 'wwwroot', 'js', 'layout.js');

  expect(layoutJs).not.toContain('${moneda.nombre}');
  // Tampoco debe volver un .append con un template HTML que incluya datos de
  // la moneda (nombre o id) sin escapar.
  expect(layoutJs).not.toMatch(/\.append\(\s*`[^`]*moneda\./s);

  // La opción se arma con jQuery/DOM (.text) o se escapa con escapeHtml.
  expect(layoutJs).toMatch(
    /\$\(['"]<option>['"]\)\s*\.val\(moneda\.id\)\s*\.text\(moneda\.nombre\)/
  );
});

test('layout.js muestra mensajes del servidor sin interpretarlos como HTML', () => {
  const layoutJs = leerArchivo(WEB_ROOT, 'wwwroot', 'js', 'layout.js');

  // toastr interpreta su argumento como HTML: los mensajes del servidor deben
  // pasar por mostrarMensaje/escapeHtml en lugar de llamar toastr directo.
  expect(layoutJs).not.toMatch(/toastr\.(success|error|info|warning)\(\s*response\.message/);
  expect(layoutJs).not.toMatch(/toastr\.(success|error|info|warning)\([^\n;]*responseJSON/);

  expect(layoutJs).toContain("mostrarMensaje(response.message, 'success')");
  expect(layoutJs).toContain("mostrarMensaje(response.message, 'error')");
  expect(layoutJs).toContain("mostrarMensaje('Error al detener simulación: '");
});

test('site.js define escapeHtml para los caracteres peligrosos', () => {
  const siteJs = leerArchivo(WEB_ROOT, 'wwwroot', 'js', 'site.js');

  expect(siteJs).toContain('function escapeHtml(valor)');
  for (const entidad of ['&amp;', '&lt;', '&gt;', '&quot;', '&#39;', '&#96;']) {
    expect(siteJs).toContain(entidad);
  }
  expect(siteJs).toContain('escapeHtml(mensaje)');
});

test('los scripts locales ~/js/ del layout usan asp-append-version', () => {
  const layout = leerArchivo(WEB_ROOT, 'Views', 'Shared', '_Layout.cshtml');
  const lineas = layout.split(/\r?\n/);
  const infractores: string[] = [];

  lineas.forEach((linea, indice) => {
    if (/src="~\/js\/[^"]+\.js"/.test(linea) && !linea.includes('asp-append-version="true"')) {
      infractores.push(`_Layout.cshtml:${indice + 1}`);
    }
  });

  // Evita que el test pase por vacío si cambia la referencia al layout.js.
  expect(layout).toMatch(/src="~\/js\/layout\.js"/);
  expect(infractores).toEqual([]);
});

function listarArchivos(dir: string, extensiones: string[]): string[] {
  if (!fs.existsSync(dir)) return [];
  const resultado: string[] = [];
  for (const entrada of fs.readdirSync(dir, { withFileTypes: true })) {
    const ruta = path.join(dir, entrada.name);
    if (entrada.isDirectory()) {
      if (['node_modules', 'bin', 'obj', 'lib'].includes(entrada.name)) continue;
      resultado.push(...listarArchivos(ruta, extensiones));
    } else if (extensiones.some((ext) => entrada.name.endsWith(ext))) {
      resultado.push(ruta);
    }
  }
  return resultado;
}

test('CSP self-host: vistas, HTML y JS propios no usan CDNs ni handlers inline', () => {
  const archivosMarcado = [
    ...listarArchivos(path.join(WEB_ROOT, 'Views'), ['.cshtml']),
    ...listarArchivos(path.join(WEB_ROOT, 'wwwroot'), ['.html']),
  ];
  const archivosJs = listarArchivos(path.join(WEB_ROOT, 'wwwroot', 'js'), ['.js']);
  const infracciones: string[] = [];

  for (const archivo of archivosMarcado) {
    const contenido = fs.readFileSync(archivo, 'utf8');
    const relativo = path.relative(RAIZ_REPO, archivo);

    if (/<script\b(?![^>]*\bsrc\s*=)(?![^>]*\btype\s*=\s*["']application\/ld\+json["'])[^>]*>/i.test(contenido)) {
      infracciones.push(`${relativo}: script inline ejecutable`);
    }
    if (/<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i.test(contenido)) {
      infracciones.push(`${relativo}: <script> externo`);
    }
    for (const etiqueta of contenido.match(/<link\b[^>]*>/gi) ?? []) {
      if (/rel\s*=\s*["']stylesheet["']/i.test(etiqueta) && /href\s*=\s*["']https?:\/\//i.test(etiqueta)) {
        infracciones.push(`${relativo}: <link rel="stylesheet"> externo`);
      }
    }
    if (/\son[a-z]+\s*=\s*["']/i.test(contenido)) {
      infracciones.push(`${relativo}: atributo on* inline`);
    }
    if (/(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i.test(contenido)) {
      infracciones.push(`${relativo}: referencia a CDN externa`);
    }
  }

  for (const archivo of archivosJs) {
    const contenido = fs.readFileSync(archivo, 'utf8');
    const relativo = path.relative(RAIZ_REPO, archivo);
    if (/\son[a-z]+\s*=\s*["']/i.test(contenido)) {
      infracciones.push(`${relativo}: handler on* generado dinámicamente`);
    }
    if (/(?:https?:)?\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i.test(contenido)) {
      infracciones.push(`${relativo}: referencia a CDN externa`);
    }
  }

  expect(infracciones).toEqual([]);
});

test('CSP self-host: assets locales referenciados existen y están versionados', () => {
  const vistas = listarArchivos(path.join(WEB_ROOT, 'Views'), ['.cshtml']);
  const estaticos = listarArchivos(path.join(WEB_ROOT, 'wwwroot'), ['.html']);
  const faltantes: string[] = [];
  const sinVersion: string[] = [];

  for (const archivo of [...vistas, ...estaticos]) {
    const contenido = fs.readFileSync(archivo, 'utf8');
    const relativo = path.relative(RAIZ_REPO, archivo);

    for (const referencia of contenido.match(/(?:~\/|\/)(?:lib|js)\/[^"']+/g) ?? []) {
      const rutaWeb = referencia.replace(/^~/, '').replace(/^\//, '').split('?')[0];
      const rutaFisica = path.join(WEB_ROOT, 'wwwroot', ...rutaWeb.split('/'));
      if (!fs.existsSync(rutaFisica)) {
        faltantes.push(`${relativo}: ${referencia}`);
      }
    }

    if (archivo.endsWith('.cshtml')) {
      for (const linea of contenido.split(/\r?\n/)) {
        if (/(?:src|href)="~\/(?:lib|js)\/[^"]+"/.test(linea) && !linea.includes('asp-append-version="true"')) {
          sinVersion.push(`${relativo}: ${linea.trim()}`);
        }
      }
    }
  }

  expect(faltantes).toEqual([]);
  expect(sinVersion).toEqual([]);
  expect(fs.existsSync(path.join(WEB_ROOT, 'wwwroot', 'lib', 'README.md'))).toBe(true);
});
