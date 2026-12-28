'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacionMapa.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'ImportacionMapa', 'Index.cshtml');

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

describe('ImportacionMapa: formatos XML/ISOXML y Shapefile (ZIP)', () => {
    it('acepta .csv, .xml, .zip y .shp con sus MIME', () => {
        assert.equal(core.validarArchivo({ name: 'mapa.csv', size: 10, type: 'text/csv' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.xml', size: 10, type: 'text/xml' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.xml', size: 10, type: 'application/xml' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.zip', size: 10, type: 'application/zip' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.zip', size: 10, type: 'application/x-zip-compressed' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.shp', size: 10, type: 'application/octet-stream' }).valido, true);
        assert.equal(core.validarArchivo({ name: 'mapa.ZIP', size: 10 }).valido, true);
    });

    it('rechaza extensiones y MIME que no corresponden', () => {
        const extension = core.validarArchivo({ name: 'mapa.xlsx', size: 10, type: 'application/octet-stream' });
        assert.equal(extension.valido, false);
        assert.deepEqual(extension.errores, ['Formato no soportado. Usá un archivo CSV, XML (ISOXML) o ZIP (Shapefile).']);

        const mimeXml = core.validarArchivo({ name: 'mapa.xml', size: 10, type: 'image/png' });
        assert.equal(mimeXml.valido, false);
        assert.deepEqual(mimeXml.errores, ['El tipo de archivo no es válido para la extensión.']);

        const mimeZip = core.validarArchivo({ name: 'mapa.zip', size: 10, type: 'text/csv' });
        assert.equal(mimeZip.valido, false);
        assert.deepEqual(mimeZip.errores, ['El tipo de archivo no es válido para la extensión.']);

        const mimeShp = core.validarArchivo({ name: 'mapa.shp', size: 10, type: 'text/csv' });
        assert.equal(mimeShp.valido, false);
        assert.deepEqual(mimeShp.errores, ['El tipo de archivo no es válido para la extensión.']);
    });

    it('respeta el límite de tamaño para nuevos formatos', () => {
        const grande = core.validarArchivo({ name: 'mapa.zip', size: 101, type: 'application/zip' }, { maxBytes: 100 });
        assert.equal(grande.valido, false);
        assert.deepEqual(grande.errores, ['El archivo supera el tamaño máximo permitido.']);

        const vacio = core.validarArchivo({ name: 'mapa.xml', size: 0, type: 'text/xml' });
        assert.equal(vacio.valido, false);
        assert.deepEqual(vacio.errores, ['El archivo está vacío.']);
    });

    it('construirFormData envía el archivo ZIP/XML como archivo', () => {
        function FakeFormData() {
            this.entries = [];
        }
        FakeFormData.prototype.append = function (clave, valor) {
            this.entries.push([clave, valor]);
        };

        const archivo = { name: 'mapa.zip', size: 10 };
        const armado = core.construirFormData(archivo, '', 'mapa', FakeFormData);
        assert.equal(armado.valido, true);
        assert.deepEqual(armado.formData.entries, [
            ['archivo', archivo],
            ['nombreArchivo', 'mapa']
        ]);
    });
});

describe('ImportacionMapa: vista y JS para nuevos formatos', () => {
    it('la vista anuncia CSV, ISOXML y Shapefile y mantiene CSP/antiforgery', () => {
        assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Importar mapas \(CSV, ISOXML o Shapefile\)"/);
        assert.match(fuenteVista, /accept="\.csv,\.xml,\.zip,\.shp/);
        assert.match(fuenteVista, /ISOXML/);
        assert.match(fuenteVista, /Shapefile/);
        assert.match(fuenteVista, /TASKDATA\.XML/);
        assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
        assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
        assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
        assert.doesNotMatch(fuenteVista, /\son[a-z]+\s*=\s*["']/i);
        assert.doesNotMatch(fuenteVista, /IdLicencia|IdCampania|IdUsuario|IdRol/);
    });

    it('el JS valida los nuevos formatos sin introducir fetch, innerHTML ni inline handlers', () => {
        assert.match(fuenteJs, /'\.xml'/);
        assert.match(fuenteJs, /'\.zip'/);
        assert.match(fuenteJs, /'\.shp'/);
        assert.match(fuenteJs, /application\/zip/);
        assert.match(fuenteJs, /text\/xml/);
        assert.doesNotMatch(fuenteJs, /\bfetch\s*\(/);
        assert.doesNotMatch(fuenteJs, /\binnerHTML\b/);
        assert.doesNotMatch(fuenteJs, /\.html\s*\(/);
        assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
    });
});
