'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'exportContable.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'ExportContable', 'Index.cshtml');

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

describe('ExportContable: lógica pura', () => {
    it('parsearEnteroPositivo y limpiarTexto', () => {
        assert.equal(core.limpiarTexto(null), '');
        assert.equal(core.limpiarTexto(undefined), '');
        assert.equal(core.limpiarTexto('  abc  '), 'abc');
        assert.equal(core.parsearEnteroPositivo(' 12 '), 12);
        assert.equal(core.parsearEnteroPositivo(5), 5);
        for (const invalido of [null, undefined, '', ' ', '0', '-1', '1.5', 'abc', 0, -2, NaN]) {
            assert.equal(core.parsearEnteroPositivo(invalido), null, `valor: ${String(invalido)}`);
        }
    });

    it('validarSeleccion valida campaña y filtros opcionales sin ids de tenant', () => {
        assert.deepEqual(core.validarSeleccion(null), {
            valido: false,
            errores: ['Seleccioná una campaña para exportar.'],
            datos: { idCampania: null, idCampo: null, idLote: null }
        });

        assert.deepEqual(core.validarSeleccion({ idCampania: '1', idCampo: '', idLote: '  ' }), {
            valido: true,
            errores: [],
            datos: { idCampania: 1, idCampo: null, idLote: null }
        });

        assert.deepEqual(core.validarSeleccion({ idCampania: 3, idCampo: '2', idLote: 4 }), {
            valido: true,
            errores: [],
            datos: { idCampania: 3, idCampo: 2, idLote: 4 }
        });

        assert.deepEqual(core.validarSeleccion({ idCampania: '1', idCampo: 'x', idLote: 'y' }), {
            valido: false,
            errores: ['El campo seleccionado no es válido.', 'El lote seleccionado no es válido.'],
            datos: { idCampania: 1, idCampo: null, idLote: null }
        });

        const conExtras = core.validarSeleccion({
            idCampania: '1',
            idLicencia: 99,
            IdLicencia: 99,
            idUsuario: 7,
            idRol: 0
        });
        assert.equal(conExtras.valido, true);
        assert.deepEqual(Object.keys(conExtras.datos).sort(), ['idCampania', 'idCampo', 'idLote']);
    });

    it('filtrarLotes acota por campaña y campo', () => {
        const lotes = [
            { id: 1, idCampania: 1, idCampo: 10 },
            { id: 2, idCampania: 1, idCampo: 11 },
            { id: 3, idCampania: 2, idCampo: 10 },
            null,
            'x'
        ];
        assert.deepEqual(core.filtrarLotes(lotes, '1', '').map((l) => l.id), [1, 2]);
        assert.deepEqual(core.filtrarLotes(lotes, 1, 10).map((l) => l.id), [1]);
        assert.deepEqual(core.filtrarLotes(lotes, 2, null).map((l) => l.id), [3]);
        assert.deepEqual(core.filtrarLotes(lotes, null, null).map((l) => l.id), [1, 2, 3]);
        assert.deepEqual(core.filtrarLotes(null, 1, 1), []);
        assert.deepEqual(core.filtrarLotes('no-array', 1, 1), []);
    });

    it('obtenerMensajeError lee message/Message y usa default', () => {
        assert.equal(core.obtenerMensajeError(null), 'No se pudo generar la exportación contable.');
        assert.equal(core.obtenerMensajeError({}, 'Fallback'), 'Fallback');
        assert.equal(core.obtenerMensajeError({ responseJSON: { message: '' } }, 'Fallback'), 'Fallback');
        assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error servidor' } }), 'Error servidor');
        assert.equal(core.obtenerMensajeError({ responseJSON: { Message: 'Mayus' } }), 'Mayus');
        assert.equal(core.obtenerMensajeError({ responseJSON: { message: 500 } }), '500');
    });

    it('accionParaFormato mapea CSV/XLSX/PDF y cae en CSV por defecto', () => {
        assert.equal(core.accionParaFormato('csv'), '/ExportContable/Descargar');
        assert.equal(core.accionParaFormato(' XLSX '), '/ExportContable/DescargarXlsx');
        assert.equal(core.accionParaFormato('pdf'), '/ExportContable/DescargarPdf');
        assert.equal(core.accionParaFormato('otro'), '/ExportContable/Descargar');
        assert.equal(core.accionParaFormato(null), '/ExportContable/Descargar');
    });
});

describe('exportContable.js: vista', () => {
    function crearEntorno() {
        const state = {
            ready: [],
            handlers: [],
            texts: {},
            classes: {},
            props: {},
            values: {
                '#exportCampania': '1',
                '#exportCampo': '',
                '#exportLote': ''
            },
            options: [
                { value: '', idCampania: null, idCampo: null },
                { value: '1', idCampania: '1', idCampo: '10' },
                { value: '2', idCampania: '1', idCampo: '11' },
                { value: '3', idCampania: '2', idCampo: '10' }
            ],
            errores: [],
            infos: [],
            formSubmitted: 0,
            atributosForm: {}
        };

        function clasesDe(sel) {
            if (!state.classes[sel]) state.classes[sel] = new Set();
            return state.classes[sel];
        }
        function propsDe(sel) {
            if (!state.props[sel]) state.props[sel] = {};
            return state.props[sel];
        }
        function wrapper(sel) {
            const w = {
                on(eventos, handler) {
                    state.handlers.push({ selector: sel, eventos, handler });
                    return w;
                },
                val(valor) {
                    if (arguments.length === 0) return state.values[sel] || '';
                    state.values[sel] = valor;
                    return w;
                },
                attr(nombre) {
                    if (sel === 'option') return this._option[nombre];
                    return null;
                },
                prop(nombre, valor) {
                    propsDe(sel)[nombre] = valor;
                    return w;
                },
                addClass(clase) {
                    for (const c of String(clase).split(/\s+/).filter(Boolean)) clasesDe(sel).add(c);
                    return w;
                },
                removeClass(clase) {
                    for (const c of String(clase).split(/\s+/).filter(Boolean)) clasesDe(sel).delete(c);
                    return w;
                },
                text(valor) {
                    state.texts[sel] = valor;
                    return w;
                },
                each(fn) {
                    if (sel !== '#exportLote option') return w;
                    state.options.forEach((opcion, i) => {
                        const opWrapper = wrapper('option');
                        opWrapper._isWrapper = true;
                        opWrapper._selector = 'option';
                        opWrapper._option = {
                            value: opcion.value,
                            'data-id-campania': opcion.idCampania,
                            'data-id-campo': opcion.idCampo
                        };
                        opWrapper._index = i;
                        fn.call(opWrapper, i, opWrapper);
                    });
                    return w;
                }
            };
            return w;
        }

        function fakeJQuery(selector) {
            if (selector === document) return { ready(fn) { state.ready.push(fn); return this; } };
            if (selector && selector._isWrapper) return selector;
            return wrapper(selector);
        }

        const document = {
            getElementById(id) {
                if (id === 'formExportContable') {
                    return {
                        submit() { state.formSubmitted++; },
                        setAttribute(nombre, valor) { state.atributosForm[nombre] = valor; }
                    };
                }
                return null;
            }
        };

        const ventana = {
            mostrarError(msg) { state.errores.push(msg); },
            mostrarInfo(msg) { state.infos.push(msg); }
        };

        const contexto = vm.createContext({
            window: ventana,
            document,
            jQuery: fakeJQuery,
            $: fakeJQuery,
            console
        });
        vm.runInContext(fuenteJs, contexto, { filename: RUTA_JS });

        return {
            state,
            ventana,
            ejecutarReady() { state.ready.forEach((fn) => fn()); },
            handler(selector, evento) {
                const registro = state.handlers.find(
                    (h) => h.selector === selector && h.eventos.includes(evento));
                return registro ? registro.handler : null;
            }
        };
    }

    it('al enviar con selección válida hace submit nativo y muestra info', () => {
        const entorno = crearEntorno();
        entorno.ejecutarReady();

        const handler = entorno.handler('#formExportContable', 'submit');
        assert.equal(typeof handler, 'function');
        let prevented = false;
        handler({ preventDefault() { prevented = true; } });

        assert.equal(prevented, true);
        assert.equal(entorno.state.formSubmitted, 1);
        assert.deepEqual(entorno.state.errores, []);
        assert.equal(entorno.state.texts['#exportContableAlerta'], 'Generando la exportación contable...');
    });

    it('al enviar sin campaña no hace submit y notifica error', () => {
        const entorno = crearEntorno();
        entorno.ejecutarReady();
        entorno.state.values['#exportCampania'] = '';

        const handler = entorno.handler('#formExportContable', 'submit');
        handler({ preventDefault() {} });

        assert.equal(entorno.state.formSubmitted, 0);
        assert.equal(entorno.state.errores.length, 1);
        assert.match(entorno.state.errores[0], /campaña/i);
    });

    it('al enviar con submitter XLSX/PDF cambia la acción del formulario', () => {
        const entorno = crearEntorno();
        entorno.ejecutarReady();
        const handler = entorno.handler('#formExportContable', 'submit');

        handler({
            preventDefault() {},
            submitter: { getAttribute: (nombre) => (nombre === 'data-formato' ? 'xlsx' : null) }
        });
        assert.equal(entorno.state.formSubmitted, 1);
        assert.equal(entorno.state.atributosForm.action, '/ExportContable/DescargarXlsx');

        handler({
            preventDefault() {},
            submitter: { getAttribute: (nombre) => (nombre === 'data-formato' ? 'pdf' : null) }
        });
        assert.equal(entorno.state.formSubmitted, 2);
        assert.equal(entorno.state.atributosForm.action, '/ExportContable/DescargarPdf');

        handler({
            preventDefault() {},
            submitter: { getAttribute: (nombre) => (nombre === 'data-formato' ? 'csv' : null) }
        });
        assert.equal(entorno.state.formSubmitted, 3);
        assert.equal(entorno.state.atributosForm.action, '/ExportContable/Descargar');
    });

    it('actualizarLotes oculta lotes de otra campaña y limpia selección inválida', () => {
        const entorno = crearEntorno();
        entorno.ejecutarReady();
        entorno.state.values['#exportCampania'] = '1';
        entorno.state.values['#exportCampo'] = '';
        entorno.state.values['#exportLote'] = '3';

        const handler = entorno.handler('#exportCampania', 'change');
        assert.equal(typeof handler, 'function');
        entorno.ventana.ExportContable.actualizarLotes();

        assert.equal(entorno.state.values['#exportLote'], '');
    });
});

describe('ExportContable: guardas estáticas', () => {
    test('la vista usa layout, antiforgery, formulario POST y script versionado', () => {
        assert.match(fuenteVista, /@model\s+AgroForm\.Business\.Contracts\.ExportContableIndexDto/);
        assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Exportación contable"/);
        assert.doesNotMatch(fuenteVista, /\bLayout\s*=/);
        assert.match(fuenteVista, /@section\s+Scripts/);
        assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
        assert.match(fuenteVista, /method="post"\s+action="\/ExportContable\/Descargar"/);
        assert.match(fuenteVista, /id="exportCampania"/);
        assert.match(fuenteVista, /id="exportCampo"/);
        assert.match(fuenteVista, /id="exportLote"/);
        assert.match(fuenteVista, /id="btnExportar"/);
        assert.match(fuenteVista, /id="btnExportarXlsx"/);
        assert.match(fuenteVista, /id="btnExportarPdf"/);
        assert.match(fuenteVista, /formaction="\/ExportContable\/DescargarXlsx"/);
        assert.match(fuenteVista, /formaction="\/ExportContable\/DescargarPdf"/);
        assert.match(fuenteVista, /data-formato="csv"/);
        assert.match(fuenteVista, /data-formato="xlsx"/);
        assert.match(fuenteVista, /data-formato="pdf"/);
        assert.match(
            fuenteVista,
            /<script\s+src="~\/js\/views\/exportContable\.js"\s+asp-append-version="true"><\/script>/
        );
        assert.doesNotMatch(fuenteVista, /idLicencia|IdLicencia|idUsuario|IdUsuario|idRol|IdRol/);
    });

    test('vista y JS son compatibles con CSP y no usan sinks peligrosos', () => {
        for (const fuente of [fuenteVista, fuenteJs]) {
            assert.doesNotMatch(fuente, /\son[a-z]+\s*=\s*["']/i);
            assert.doesNotMatch(fuente, /https?:\/\/(cdn\.jsdelivr\.net|unpkg\.com|code\.jquery\.com|cdnjs\.cloudflare\.com|cdn\.datatables\.net)/i);
            assert.doesNotMatch(fuente, /\bfetch\s*\(/);
            assert.doesNotMatch(fuente, /\binnerHTML\b/);
            assert.doesNotMatch(fuente, /\.html\s*\(/);
        }
        assert.doesNotMatch(fuenteVista, /<script\b(?![^>]*\bsrc\s*=)[^>]*>/i);
        assert.doesNotMatch(fuenteVista, /<script\b[^>]*\bsrc\s*=\s*["']https?:\/\//i);
        assert.doesNotMatch(fuenteVista, /@Html\.Raw/);
        assert.doesNotMatch(fuenteVista, /data-bs-html="true"/);
        assert.doesNotMatch(fuenteVista, /\bfetch\s*\(/);
        assert.doesNotMatch(fuenteVista, /\binnerHTML\b/);
        assert.doesNotMatch(fuenteJs, /'RequestVerificationToken':/);
        assert.match(fuenteJs, /\$\(/);
    });
});
