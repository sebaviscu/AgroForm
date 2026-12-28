'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'importacionMapa.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'ImportacionMapa', 'Index.cshtml');

const core = require(RUTA_JS);
const fuenteJs = fs.readFileSync(RUTA_JS, 'utf8');
const fuenteVista = fs.readFileSync(RUTA_VISTA, 'utf8');

function FakeFormData() {
    this.entries = [];
    FakeFormData.instancias.push(this);
}
FakeFormData.instancias = [];
FakeFormData.prototype.append = function (clave, valor) {
    this.entries.push([clave, valor]);
};

describe('ImportacionMapa: lógica pura', () => {
    it('normaliza extensión y MIME', () => {
        assert.equal(core.normalizarExtension('mapa.CSV'), '.csv');
        assert.equal(core.normalizarExtension('  mi.mapa.csv  '), '.csv');
        assert.equal(core.normalizarExtension('sin_extension'), '');
        assert.equal(core.normalizarExtension(null), '');
        assert.equal(core.normalizarTipoMime('Text/CSV; charset=utf-8'), 'text/csv');
        assert.equal(core.normalizarTipoMime(null), '');
        assert.equal(core.normalizarTipoMime('  application/csv ; q=1 '), 'application/csv');
    });

    it('validarArchivo cubre archivo válido, inválido, tamaño y MIME', () => {
        assert.deepEqual(core.validarArchivo(null), {
            valido: false,
            errores: ['Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.']
        });

        assert.deepEqual(core.validarArchivo({ name: 'mapa.csv', size: 100, type: 'text/csv' }), {
            valido: true,
            errores: []
        });
        assert.deepEqual(core.validarArchivo({ nombre: 'mapa.csv', tamano: 100, tipo: 'application/octet-stream' }), {
            valido: true,
            errores: []
        });
        assert.deepEqual(core.validarArchivo({ name: 'mapa.csv', size: 100 }), {
            valido: true,
            errores: []
        });

        assert.deepEqual(core.validarArchivo({ name: '', size: 0, type: 'image/png' }), {
            valido: false,
            errores: [
                'El archivo debe tener un nombre.',
                'El archivo está vacío.',
                'El tipo de archivo no es válido para la extensión.'
            ]
        });
        assert.deepEqual(core.validarArchivo({ name: 'mapa.xlsx', size: 10, type: 'text/csv' }), {
            valido: false,
            errores: ['Formato no soportado. Usá un archivo CSV, XML (ISOXML) o ZIP (Shapefile).']
        });
        assert.deepEqual(core.validarArchivo({ name: 'mapa.csv', size: 101 }, { maxBytes: 100 }), {
            valido: false,
            errores: ['El archivo supera el tamaño máximo permitido.']
        });
        assert.equal(core.validarArchivo({ name: 'mapa.csv', size: 100 }, { maxBytes: 'x' }).valido, true);
        assert.equal(
            core.validarArchivo({ name: 'mapa.csv', size: core.MAX_BYTES_POR_DEFECTO + 1 }).valido,
            false
        );
    });

    it('validarTexto exige contenido y respeta límite', () => {
        assert.equal(core.validarTexto('', {}).valido, false);
        assert.equal(core.validarTexto('   ', {}).valido, false);
        assert.deepEqual(core.validarTexto('', {}).errores, ['Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.']);
        assert.deepEqual(core.validarTexto('lote;rendimiento\nLote 1;8', { maxBytes: 100 }), {
            valido: true,
            errores: []
        });
        assert.deepEqual(core.validarTexto('abc', { maxBytes: 2 }), {
            valido: false,
            errores: ['El contenido supera el tamaño máximo permitido.']
        });
        assert.equal(core.validarTexto('abc', null).valido, true);
    });

    it('construirFormData arma archivo o texto sin ids de tenant', () => {
        FakeFormData.instancias.length = 0;
        const archivo = { name: 'mapa.csv', size: 10 };
        const r1 = core.construirFormData(archivo, '', '  mi.csv ', FakeFormData);
        assert.equal(r1.valido, true);
        assert.deepEqual(r1.errores, []);
        assert.deepEqual(r1.formData.entries, [
            ['archivo', archivo],
            ['nombreArchivo', 'mi.csv']
        ]);

        const r2 = core.construirFormData(null, 'lote;rendimiento', '  ', FakeFormData);
        assert.equal(r2.valido, true);
        assert.deepEqual(r2.formData.entries, [
            ['contenidoCsv', 'lote;rendimiento'],
            ['nombreArchivo', 'mapa_pegado.csv']
        ]);

        const r3 = core.construirFormData(archivo, '', '', FakeFormData);
        assert.equal(r3.valido, true);
        assert.deepEqual(r3.formData.entries, [['archivo', archivo]]);

        const sinDatos = core.construirFormData(null, '   ', '', FakeFormData);
        assert.deepEqual(sinDatos, {
            valido: false,
            formData: null,
            errores: ['Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.']
        });

        const largo = core.construirFormData(archivo, '', 'x'.repeat(301), FakeFormData);
        assert.equal(largo.valido, false);
        assert.deepEqual(largo.errores, ['El nombre del mapa no puede superar los 300 caracteres.']);

        const sinFormData = core.construirFormData(archivo, '', '', null);
        assert.equal(sinFormData.valido, false);
        assert.deepEqual(sinFormData.errores, ['No se pudo preparar la importación.']);
    });

    it('interpretarRespuesta normaliza éxito, error y defaults', () => {
        const vacio = core.interpretarRespuesta(null);
        assert.equal(vacio.ok, false);
        assert.equal(vacio.mensaje, 'No se pudo procesar la importación de mapas.');

        assert.equal(core.interpretarRespuesta({ success: false, message: 'Error' }).mensaje, 'Error');
        assert.equal(core.interpretarRespuesta({ success: false }).ok, false);

        const ok = core.interpretarRespuesta({
            success: true,
            message: 'Listo',
            object: {
                estado: 'Listo',
                idImportacionMapa: 5,
                filasProcesadas: '3',
                importadas: 2,
                omitidas: 1,
                errores: 0,
                filas: [
                    { numeroFila: '2', lote: 'Lote 1', estado: 'Importada', mensaje: 'ok' },
                    null
                ],
                resumenes: [
                    { id: 1, idLote: 2, lote: 'Lote 2', rendimientoPorHa: 8.5, superficie: 10, cultivo: 'Soja', fecha: '2026-12-20', observacion: 'obs' }
                ]
            }
        });
        assert.equal(ok.ok, true);
        assert.equal(ok.estado, 'Listo');
        assert.equal(ok.filasProcesadas, 3);
        assert.equal(ok.filas[0].numeroFila, 2);
        assert.equal(ok.filas[1].estado, '');
        assert.equal(ok.resumenes[0].lote, 'Lote 2');
        assert.equal(ok.resumenes[0].rendimientoPorHa, 8.5);

        const conObjectInvalido = core.interpretarRespuesta({ success: true, object: 'x' });
        assert.equal(conObjectInvalido.ok, true);
        assert.deepEqual(conObjectInvalido.filas, []);
        assert.deepEqual(conObjectInvalido.resumenes, []);
    });

    it('interpretarListado normaliza importaciones', () => {
        assert.deepEqual(core.interpretarListado(null), []);
        assert.deepEqual(core.interpretarListado({ success: false }), []);
        assert.deepEqual(core.interpretarListado({ success: true, listObject: 'x' }), []);
        const lista = core.interpretarListado({
            success: true,
            listObject: [
                {
                    id: 3,
                    idCampania: 1,
                    nombreArchivo: 'mapa.csv',
                    formato: 'CSV',
                    estado: 'Listo',
                    filasProcesadas: '2',
                    fecha: '2026-12-20T10:00:00',
                    resumenes: [{ id: 1 }, { id: 2 }]
                },
                null
            ]
        });
        assert.equal(lista.length, 2);
        assert.equal(lista[0].estado, 'Listo');
        assert.equal(lista[0].filasProcesadas, 2);
        assert.equal(lista[0].resumenes, 2);
        assert.equal(lista[1].nombreArchivo, '');
    });

    it('helpers de estado, errores, resumen y fechas', () => {
        assert.equal(core.claseBadgeEstado('Listo'), 'bg-success');
        assert.equal(core.claseBadgeEstado('Importada'), 'bg-success');
        assert.equal(core.claseBadgeEstado('Omitida'), 'bg-warning text-dark');
        assert.equal(core.claseBadgeEstado('Error'), 'bg-danger');
        assert.equal(core.claseBadgeEstado('Otro'), 'bg-secondary');
        assert.equal(core.etiquetaEstado(''), 'Sin estado');
        assert.equal(core.etiquetaEstado('Listo'), 'Listo');

        assert.equal(core.obtenerMensajeError(null), 'No se pudo procesar la importación de mapas.');
        assert.equal(core.obtenerMensajeError({ responseJSON: { message: 'Error' } }), 'Error');
        assert.equal(core.obtenerMensajeError({ responseJSON: { Message: 'Mayus' } }), 'Mayus');
        assert.equal(core.obtenerMensajeError({ responseJSON: {} }, 'Fallback'), 'Fallback');

        assert.equal(
            core.resumirResultado({ filasProcesadas: 3, importadas: 2, omitidas: 1, errores: 0 }),
            '3 filas procesadas: 2 importadas, 1 omitidas, 0 con error.'
        );
        assert.equal(core.resumirResultado(null), '0 filas procesadas: 0 importadas, 0 omitidas, 0 con error.');
        assert.equal(core.formatearFecha('2026-12-20T10:00:00'), '20/12/2026');
        assert.equal(core.formatearFecha('texto'), 'texto');
        assert.equal(core.formatearFecha(''), '-');
    });
});

describe('importacionMapa.js: DOM y AJAX', () => {
    function crearEntorno(opciones = {}) {
        const state = {
            ready: [],
            handlers: [],
            ajax: [],
            errors: [],
            success: [],
            infos: [],
            texts: {},
            classes: {},
            props: {},
            values: {
                '#contenidoCsv': 'lote;rendimiento\nLote 1;8,5',
                '#nombreArchivoMapa': ''
            },
            attrValues: {
                '#formImportacionMapa': { 'data-max-bytes': '2048', 'data-max-filas': '10' }
            },
            fileInput: opciones.archivo === undefined ? { files: [] } : { files: [opciones.archivo] }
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
                    const attrs = state.attrValues[sel] || {};
                    return attrs[nombre];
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
                empty() {
                    state.texts[sel] = '';
                    return w;
                },
                append(hijo) {
                    if (hijo && hijo._selector) {
                        const lista = state.appended[sel] || (state.appended[sel] = []);
                        lista.push(hijo._selector);
                    }
                    return w;
                }
            };
            return w;
        }
        state.appended = {};

        function fakeJQuery(selector) {
            if (selector === document) return { ready(fn) { state.ready.push(fn); return this; } };
            if (selector && selector._isWrapper) return selector;
            const w = wrapper(typeof selector === 'string' ? selector : '<elem>');
            w._isWrapper = true;
            w._selector = typeof selector === 'string' ? selector : '<elem>';
            return w;
        }
        fakeJQuery.ajax = function (op) {
            state.ajax.push(op);
            const respuesta = state.onAjax(op, state) || { ok: { success: true, listObject: [] } };
            if (respuesta.error !== undefined) {
                if (typeof op.error === 'function') op.error(respuesta.error);
            } else if (typeof op.success === 'function') {
                op.success(respuesta.ok);
            }
            return { done() { return this; }, fail() { return this; }, always() { return this; } };
        };

        const document = {
            getElementById(id) {
                if (id === 'archivoMapa') return state.fileInput;
                return null;
            }
        };

        const ventana = {
            FormData: FakeFormData,
            mostrarError(m) { state.errors.push(m); },
            mostrarExito(m) { state.success.push(m); },
            mostrarInfo(m) { state.infos.push(m); },
            mostrarLoading() {},
            cerrarAlertas() {}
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

    it('procesar texto envía FormData por AJAX, renderiza resultado y refresca historial', () => {
        FakeFormData.instancias.length = 0;
        const entorno = crearEntorno();
        entorno.state.onAjax = (op) => {
            if (op.url === '/ImportacionMapa/Procesar') {
                return {
                    ok: {
                        success: true,
                        message: 'Listo',
                        object: {
                            estado: 'Listo',
                            importadas: 1,
                            omitidas: 0,
                            errores: 0,
                            filasProcesadas: 1,
                            filas: [{ numeroFila: 2, lote: 'Lote 1', estado: 'Importada', mensaje: 'ok' }]
                        }
                    }
                };
            }
            if (op.url === '/ImportacionMapa/Listar') {
                return {
                    ok: {
                        success: true,
                        listObject: [{ id: 1, nombreArchivo: 'mapa.csv', estado: 'Listo', filasProcesadas: 1, resumenes: [] }]
                    }
                };
            }
            return {};
        };
        entorno.ejecutarReady();

        const submit = entorno.handler('#formImportacionMapa', 'submit');
        assert.equal(typeof submit, 'function');
        submit({ preventDefault() {} });

        assert.equal(entorno.state.ajax.length, 2);
        const procesar = entorno.state.ajax[0];
        assert.equal(procesar.url, '/ImportacionMapa/Procesar');
        assert.equal(procesar.type, 'POST');
        assert.equal(procesar.processData, false);
        assert.equal(procesar.contentType, false);
        assert.equal(procesar.dataType, 'json');
        assert.ok(procesar.data instanceof FakeFormData);
        assert.deepEqual(procesar.data.entries, [
            ['contenidoCsv', 'lote;rendimiento\nLote 1;8,5'],
            ['nombreArchivo', 'mapa_pegado.csv']
        ]);
        assert.equal(entorno.state.texts['#resultadoMapaImportadas'], 1);
        assert.equal(entorno.state.texts['#resultadoMapaOmitidas'], 0);
        assert.equal(entorno.state.texts['#resultadoMapaResumen'], '1 filas procesadas: 1 importadas, 0 omitidas, 0 con error.');
        assert.equal(entorno.state.ajax[1].url, '/ImportacionMapa/Listar');
        assert.equal(entorno.state.success.length, 1);
    });

    it('procesar archivo inválido no llama AJAX y notifica error', () => {
        FakeFormData.instancias.length = 0;
        const entorno = crearEntorno({ archivo: { name: 'mapa.pdf', size: 10, type: 'text/csv' } });
        entorno.state.onAjax = () => ({});
        entorno.ejecutarReady();

        const submit = entorno.handler('#formImportacionMapa', 'submit');
        submit({ preventDefault() {} });

        assert.equal(entorno.state.ajax.length, 0);
        assert.equal(entorno.state.errors.length, 1);
        assert.match(entorno.state.errors[0], /Formato no soportado/);
    });

    it('error de servidor muestra mensaje y no revienta', () => {
        const entorno = crearEntorno();
        entorno.state.onAjax = (op) => {
            if (op.url === '/ImportacionMapa/Procesar') {
                return { error: { responseJSON: { message: 'CSV inválido' } } };
            }
            return {};
        };
        entorno.ejecutarReady();

        entorno.ventana.ImportacionMapa.procesarImportacion();

        assert.equal(entorno.state.errors.length, 1);
        assert.equal(entorno.state.errors[0], 'CSV inválido');
    });

    it('cambiar archivo actualiza nombre y valida', () => {
        const entorno = crearEntorno({ archivo: { name: 'mapa.csv', size: 100, type: 'text/csv' } });
        entorno.ejecutarReady();

        const change = entorno.handler('#archivoMapa', 'change');
        assert.equal(typeof change, 'function');
        change();

        assert.equal(entorno.state.texts['#nombreArchivoMapaSeleccionado'], 'mapa.csv');
        assert.deepEqual(entorno.state.errors, []);
    });
});

describe('ImportacionMapa: guardas estáticas', () => {
    test('la vista usa layout, antiforgery, multipart y script versionado', () => {
        assert.match(fuenteVista, /@model\s+AgroForm\.Business\.Contracts\.ImportacionMapaIndexDto/);
        assert.match(fuenteVista, /ViewData\["Title"\]\s*=\s*"Importar mapas \(CSV, ISOXML o Shapefile\)"/);
        assert.doesNotMatch(fuenteVista, /\bLayout\s*=/);
        assert.match(fuenteVista, /@section\s+Scripts/);
        assert.match(fuenteVista, /@Html\.AntiForgeryToken\(\)/);
        assert.match(fuenteVista, /enctype="multipart\/form-data"/);
        assert.match(fuenteVista, /id="archivoMapa"/);
        assert.match(fuenteVista, /id="contenidoCsv"/);
        assert.match(fuenteVista, /id="btnProcesarMapa"/);
        assert.match(fuenteVista, /href="\/ImportacionMapa\/DescargarPlantilla"/);
        assert.match(fuenteVista, /id="tblImportacionesMapa"/);
        assert.match(
            fuenteVista,
            /<script\s+src="~\/js\/views\/importacionMapa\.js"\s+asp-append-version="true"><\/script>/
        );
        assert.doesNotMatch(fuenteVista, /idLicencia|IdLicencia|idCampania|IdCampania|idUsuario|IdUsuario|idRol|IdRol/);
    });

    test('vista y JS son CSP-safe, sin XSS, sin fetch ni ids de tenant', () => {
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
        assert.doesNotMatch(fuenteJs, /'RequestVerificationToken':/);
        assert.doesNotMatch(fuenteJs, /IdLicencia|IdCampania|idLicencia|idCampania/);
        assert.match(fuenteJs, /\$\.ajax\s*\(/);
        assert.match(fuenteJs, /processData:\s*false/);
        assert.match(fuenteJs, /contentType:\s*false/);
        assert.match(fuenteJs, /dataType:\s*'json'/);
        assert.match(fuenteJs, /mostrarExito/);
        assert.match(fuenteJs, /mostrarError/);
        assert.match(fuenteJs, /mostrarLoading/);
        assert.match(fuenteJs, /\.text\(/);
        assert.doesNotMatch(fuenteJs, /document\.write\s*\(/);
        assert.doesNotMatch(fuenteJs, /\beval\s*\(/);
    });
});
