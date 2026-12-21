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
