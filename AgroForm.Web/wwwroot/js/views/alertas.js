/*
 * Vista "Alertas": reglas configurables, preferencias por canal, historial y
 * evaluación manual. La lógica pura (validación/armado de payloads) se exporta
 * para tests en Node; el glue usa jQuery $.ajax y CSRF global de site.js.
 */
(function (window, document, $) {
    'use strict';

    var TIPOS_ALERTA = [
        { valor: 1, nombre: 'Helada' },
        { valor: 2, nombre: 'Lluvia' },
        { valor: 3, nombre: 'Ventana de aplicación' },
        { valor: 4, nombre: 'Recordatorio' },
        { valor: 5, nombre: 'Stock mínimo' }
    ];
    var CANALES = ['app', 'email', 'push', 'whatsapp'];

    function limpiarTexto(valor) {
        if (valor === null || valor === undefined) return '';
        return String(valor).trim();
    }

    function parsearNumero(valor) {
        if (typeof valor === 'number') return isFinite(valor) ? valor : null;
        if (valor === null || valor === undefined) return null;
        var texto = String(valor).trim();
        if (!texto) return null;
        if (texto.indexOf(',') !== -1) {
            if (/^-?\d{1,3}(\.\d{3})+(,\d+)?$/.test(texto)) {
                texto = texto.replace(/\./g, '');
            }
            texto = texto.replace(',', '.');
        }
        if (!/^-?\d+(\.\d+)?$/.test(texto)) return null;
        var numero = Number(texto);
        return isFinite(numero) ? numero : null;
    }

    function parsearIdOpcional(valor) {
        if (valor === null || valor === undefined) return { ok: true, valor: null };
        var texto = String(valor).trim();
        if (!texto) return { ok: true, valor: null };
        if (!/^\d+$/.test(texto)) return { ok: false, valor: null };
        var numero = parseInt(texto, 10);
        if (!Number.isSafeInteger(numero) || numero <= 0) return { ok: false, valor: null };
        return { ok: true, valor: numero };
    }

    function parsearTipo(valor) {
        var numero = parsearNumero(valor);
        for (var i = 0; i < TIPOS_ALERTA.length; i++) {
            if (TIPOS_ALERTA[i].valor === numero) return numero;
        }
        return null;
    }

    function normalizarCanales(valor) {
        var lista;
        if (Array.isArray(valor)) {
            lista = valor;
        } else {
            lista = limpiarTexto(valor).split(',');
        }
        var resultado = [];
        for (var i = 0; i < lista.length; i++) {
            var canal = limpiarTexto(lista[i]).toLowerCase();
            if (!canal) continue;
            if (CANALES.indexOf(canal) === -1) {
                return { ok: false, canales: [], invalido: canal };
            }
            if (resultado.indexOf(canal) === -1) resultado.push(canal);
        }
        if (resultado.length === 0) return { ok: false, canales: [], invalido: '' };
        return { ok: true, canales: resultado, invalido: '' };
    }

    function construirParametrosRegla(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var tipo = parsearTipo(entrada.tipo);
        var errores = [];
        var parametros = null;

        if (tipo === null) {
            return { valido: false, errores: ['Seleccioná un tipo de alerta válido.'], parametrosJson: null, parametros: null };
        }

        if (tipo === 1) {
            var tmin = parsearNumero(entrada.temperaturaMinimaC);
            if (tmin === null || tmin < -60 || tmin > 50) {
                errores.push('La temperatura mínima debe estar entre -60 y 50 °C.');
            } else {
                parametros = { TemperaturaMinimaC: tmin };
            }
        } else if (tipo === 2) {
            var mm = null;
            if (limpiarTexto(entrada.lluviaAcumuladaMm) !== '') {
                mm = parsearNumero(entrada.lluviaAcumuladaMm);
                if (mm === null || mm < 0 || mm > 500) {
                    errores.push('La lluvia acumulada debe estar entre 0 y 500 mm.');
                    mm = null;
                }
            }
            var prob = null;
            if (limpiarTexto(entrada.probabilidadMinima) !== '') {
                prob = parsearNumero(entrada.probabilidadMinima);
                if (prob === null || prob < 0 || prob > 100) {
                    errores.push('La probabilidad mínima debe estar entre 0 y 100 %.');
                    prob = null;
                }
            }
            if (limpiarTexto(entrada.lluviaAcumuladaMm) === '' && limpiarTexto(entrada.probabilidadMinima) === '') {
                errores.push('Indicá la lluvia acumulada o la probabilidad mínima.');
            }
            if (errores.length === 0) {
                parametros = {};
                if (mm !== null) parametros.LluviaAcumuladaMm = mm;
                if (prob !== null) parametros.ProbabilidadMinima = prob;
            }
        } else if (tipo === 3) {
            var viento = parsearNumero(entrada.vientoMaxKmH);
            var deltaMin = parsearNumero(entrada.deltaTMin);
            var deltaMax = parsearNumero(entrada.deltaTMax);
            var lluviaMax = parsearNumero(entrada.lluviaMaxMm);
            if (viento === null || viento < 0 || viento > 200) errores.push('El viento máximo debe estar entre 0 y 200 km/h.');
            if (deltaMin === null || deltaMin < -10 || deltaMin > 30) errores.push('El ΔT mínimo debe estar entre -10 y 30 °C.');
            if (deltaMax === null || deltaMax < -10 || deltaMax > 30) errores.push('El ΔT máximo debe estar entre -10 y 30 °C.');
            if (deltaMin !== null && deltaMax !== null && deltaMin > deltaMax) errores.push('El ΔT mínimo no puede superar al máximo.');
            if (lluviaMax === null || lluviaMax < 0 || lluviaMax > 200) errores.push('La lluvia máxima debe estar entre 0 y 200 mm.');
            if (errores.length === 0) {
                parametros = {
                    VientoMaxKmH: viento,
                    DeltaTMin: deltaMin,
                    DeltaTMax: deltaMax,
                    LluviaMaxMm: lluviaMax
                };
            }
        } else if (tipo === 4) {
            var fechaHora = limpiarTexto(entrada.fechaHora);
            var mensaje = limpiarTexto(entrada.mensaje);
            if (!fechaHora) errores.push('La fecha y hora del recordatorio es obligatoria.');
            if (!mensaje) errores.push('El mensaje del recordatorio es obligatorio.');
            else if (mensaje.length > 300) errores.push('El mensaje no puede superar los 300 caracteres.');
            if (errores.length === 0) {
                parametros = { FechaHora: fechaHora, Mensaje: mensaje };
            }
        } else if (tipo === 5) {
            var producto = parsearIdOpcional(entrada.idProducto);
            var umbral = parsearNumero(entrada.umbral);
            var deposito = parsearIdOpcional(entrada.idDeposito);
            if (!producto.ok || producto.valor === null) errores.push('Seleccioná un producto válido.');
            if (umbral === null || umbral < 0) errores.push('El umbral debe ser un número mayor o igual a cero.');
            if (!deposito.ok) errores.push('El depósito seleccionado es inválido.');
            if (errores.length === 0) {
                parametros = { IdProducto: producto.valor, Umbral: umbral };
                if (deposito.valor !== null) parametros.IdDeposito = deposito.valor;
            }
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, parametrosJson: null, parametros: null };
        }
        return {
            valido: true,
            errores: [],
            parametrosJson: JSON.stringify(parametros),
            parametros: parametros
        };
    }

    function construirPayloadRegla(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];
        var idTexto = limpiarTexto(entrada.id);
        var id = 0;
        if (idTexto) {
            if (!/^\d+$/.test(idTexto)) errores.push('El identificador de la regla es inválido.');
            else id = parseInt(idTexto, 10);
        }

        var descripcion = limpiarTexto(entrada.descripcion);
        if (descripcion.length > 300) errores.push('La descripción no puede superar los 300 caracteres.');

        var campo = parsearIdOpcional(entrada.idCampo);
        if (!campo.ok) errores.push('El campo seleccionado es inválido.');
        var lote = parsearIdOpcional(entrada.idLote);
        if (!lote.ok) errores.push('El lote seleccionado es inválido.');

        var canales = normalizarCanales(entrada.canales);
        if (!canales.ok) {
            errores.push(canales.invalido
                ? 'Canal inválido: ' + canales.invalido + '.'
                : 'Seleccioná al menos un canal de notificación.');
        }

        var parametros = construirParametrosRegla(entrada);
        if (!parametros.valido) {
            for (var i = 0; i < parametros.errores.length; i++) errores.push(parametros.errores[i]);
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }

        return {
            valido: true,
            errores: [],
            payload: {
                id: id,
                idCampo: campo.valor,
                idLote: lote.valor,
                tipo: parsearTipo(entrada.tipo),
                parametrosJson: parametros.parametrosJson,
                canales: canales.canales.join(','),
                activa: entrada.activa !== false,
                descripcion: descripcion || null
            }
        };
    }

    function construirPayloadPreferencia(datos) {
        var entrada = datos && typeof datos === 'object' ? datos : {};
        var errores = [];
        var canal = limpiarTexto(entrada.canal).toLowerCase();
        if (CANALES.indexOf(canal) === -1) errores.push('Canal inválido.');

        var desde = limpiarTexto(entrada.horaSilencioDesde);
        var hasta = limpiarTexto(entrada.horaSilencioHasta);
        var horas = [];
        if ((desde === '') !== (hasta === '')) errores.push('Indicá ambas horas del horario silencioso o ninguna.');
        if (desde !== '' && hasta !== '') {
            var nDesde = parsearNumero(desde);
            var nHasta = parsearNumero(hasta);
            if (nDesde === null || nDesde < 0 || nDesde > 23 || Math.floor(nDesde) !== nDesde
                || nHasta === null || nHasta < 0 || nHasta > 23 || Math.floor(nHasta) !== nHasta) {
                errores.push('Las horas de silencio deben ser enteros entre 0 y 23.');
            } else {
                horas = [nDesde, nHasta];
            }
        }

        if (errores.length > 0) {
            return { valido: false, errores: errores, payload: null };
        }
        return {
            valido: true,
            errores: [],
            payload: {
                canal: canal,
                activo: entrada.activo !== false,
                horaSilencioDesde: horas.length ? horas[0] : null,
                horaSilencioHasta: horas.length ? horas[1] : null
            }
        };
    }

    function formatearTipo(valor) {
        var tipo = parsearTipo(valor);
        for (var i = 0; i < TIPOS_ALERTA.length; i++) {
            if (TIPOS_ALERTA[i].valor === tipo) return TIPOS_ALERTA[i].nombre;
        }
        return '-';
    }

    function formatearCanales(valor) {
        var texto = limpiarTexto(valor);
        if (!texto) return '-';
        var partes = texto.split(',');
        var nombres = { app: 'App', email: 'Email', push: 'Push', whatsapp: 'WhatsApp' };
        var salida = [];
        for (var i = 0; i < partes.length; i++) {
            var clave = limpiarTexto(partes[i]).toLowerCase();
            if (clave) salida.push(nombres[clave] || clave);
        }
        return salida.length ? salida.join(', ') : '-';
    }

    function formatearEstado(valor) {
        var numero = parsearNumero(valor);
        if (numero === 1) return 'Enviada';
        if (numero === 2) return 'Error';
        if (numero === 3) return 'Omitida';
        return '-';
    }

    function nombreCampoLote(regla, opciones) {
        var campo = null;
        var lote = null;
        var campos = opciones && Array.isArray(opciones.campos) ? opciones.campos : [];
        var lotes = opciones && Array.isArray(opciones.lotes) ? opciones.lotes : [];
        for (var i = 0; i < campos.length; i++) {
            if (String(campos[i].id) === String(regla.idCampo)) { campo = campos[i]; break; }
        }
        for (var j = 0; j < lotes.length; j++) {
            if (String(lotes[j].id) === String(regla.idLote)) { lote = lotes[j]; break; }
        }
        if (campo && lote) return campo.nombre + ' / ' + lote.nombre;
        if (campo) return campo.nombre;
        if (lote) return lote.nombre;
        return 'Toda la licencia';
    }

    function construirFilaRegla(regla, opciones) {
        var r = regla || {};
        var id = parseInt(r.id, 10) || 0;
        var activa = r.activa !== false;
        var ubicacion = nombreCampoLote(r, opciones || {});
        var botones = '<button type="button" class="btn btn-outline-secondary btn-sm btn-editar-regla" data-id="' + id + '" title="Editar"><i class="ph ph-pencil"></i></button>'
            + ' <button type="button" class="btn btn-outline-danger btn-sm btn-eliminar-regla" data-id="' + id + '" title="Eliminar"><i class="ph ph-trash"></i></button>';
        return '<tr>'
            + '<td>' + escapeHtml(r.descripcion || ('Regla #' + id)) + '</td>'
            + '<td>' + escapeHtml(formatearTipo(r.tipo)) + '</td>'
            + '<td>' + escapeHtml(ubicacion) + '</td>'
            + '<td>' + escapeHtml(formatearCanales(r.canales)) + '</td>'
            + '<td class="text-center">' + (activa
                ? '<span class="badge bg-success">Activa</span>'
                : '<span class="badge bg-secondary">Inactiva</span>') + '</td>'
            + '<td class="text-center">' + botones + '</td>'
            + '</tr>';
    }

    function construirFilaHistorial(alerta) {
        var a = alerta || {};
        var fecha = limpiarTexto(a.fecha || a.fechaEvento).replace('T', ' ');
        if (fecha.length > 16) fecha = fecha.substring(0, 16);
        var detalle = limpiarTexto(a.mensaje);
        if (limpiarTexto(a.error)) {
            detalle += (detalle ? ' — ' : '') + limpiarTexto(a.error);
        }
        var estado = parsearNumero(a.estado);
        var clase = estado === 1 ? 'bg-success' : (estado === 2 ? 'bg-danger' : 'bg-warning text-dark');
        return '<tr>'
            + '<td>' + escapeHtml(fecha || '-') + '</td>'
            + '<td>' + escapeHtml(formatearTipo(a.tipo)) + '</td>'
            + '<td>' + escapeHtml(a.canal || '-') + '</td>'
            + '<td><span class="badge ' + clase + '">' + escapeHtml(formatearEstado(a.estado)) + '</span></td>'
            + '<td>' + escapeHtml(detalle || '-') + '</td>'
            + '</tr>';
    }

    function obtenerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
            return xhr.responseJSON.message.trim();
        }
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
            return xhr.responseJSON.Message.trim();
        }
        return porDefecto;
    }

    var core = {
        TIPOS_ALERTA: TIPOS_ALERTA,
        CANALES: CANALES,
        parsearNumero: parsearNumero,
        parsearIdOpcional: parsearIdOpcional,
        normalizarCanales: normalizarCanales,
        construirParametrosRegla: construirParametrosRegla,
        construirPayloadRegla: construirPayloadRegla,
        construirPayloadPreferencia: construirPayloadPreferencia,
        formatearTipo: formatearTipo,
        formatearCanales: formatearCanales,
        formatearEstado: formatearEstado,
        nombreCampoLote: nombreCampoLote,
        construirFilaRegla: construirFilaRegla,
        construirFilaHistorial: construirFilaHistorial,
        obtenerMensajeError: obtenerMensajeError
    };

    if (typeof module !== 'undefined' && module && module.exports) {
        module.exports = core;
    }
    if (typeof window !== 'undefined' && window) {
        window.AlertasCore = core;
    }
    if (!$) return;

    var opcionesActuales = { campos: [], lotes: [], productos: [], depositos: [] };
    var reglasActuales = [];
    var puedeAdministrar = false;

    function mostrarAlerta(texto, tipo) {
        var $box = $('#alertasMensaje');
        if (!$box.length) return;
        $box.removeClass('d-none alert-success alert-danger alert-warning alert-info')
            .addClass('alert-' + (tipo || 'info'))
            .text(texto);
    }

    function modalRegla() {
        var el = document.getElementById('modalRegla');
        if (!el || !window.bootstrap || !window.bootstrap.Modal) return null;
        return window.bootstrap.Modal.getOrCreateInstance(el);
    }

    function cargarOpciones() {
        return $.ajax({ url: '/Alertas/GetOpciones', type: 'GET', dataType: 'json' })
            .done(function (resp) {
                if (!resp || !resp.success || !resp.object) return;
                opcionesActuales = resp.object;
                llenarSelect('#reglaCampo', opcionesActuales.campos || [], 'Todos / sin campo');
                llenarSelect('#paramProducto', opcionesActuales.productos || [], 'Seleccioná un producto');
                llenarSelect('#paramDeposito', opcionesActuales.depositos || [], 'Todos');
                refrescarLotesSeleccionados();
            })
            .fail(function (xhr) {
                mostrarAlerta(obtenerMensajeError(xhr, 'No se pudieron cargar las opciones.'), 'warning');
            });
    }

    function llenarSelect(selector, items, textoVacio) {
        var $select = $(selector);
        if (!$select.length) return;
        $select.empty();
        $select.append($('<option>').val('').text(textoVacio));
        for (var i = 0; i < items.length; i++) {
            $select.append($('<option>').val(items[i].id).text(items[i].nombre));
        }
    }

    function refrescarLotesSeleccionados() {
        var idCampo = $('#reglaCampo').val();
        var $lote = $('#reglaLote');
        if (!$lote.length) return;
        $lote.empty();
        $lote.append($('<option>').val('').text('Sin lote'));
        var lotes = opcionesActuales.lotes || [];
        for (var i = 0; i < lotes.length; i++) {
            if (!idCampo || String(lotes[i].idCampo) === String(idCampo)) {
                $lote.append($('<option>').val(lotes[i].id).text(lotes[i].nombre));
            }
        }
    }

    function cargarReglas() {
        return $.ajax({ url: '/Alertas/GetReglas', type: 'GET', dataType: 'json' })
            .done(function (resp) {
                reglasActuales = (resp && resp.success && Array.isArray(resp.listObject)) ? resp.listObject : [];
                var filas = [];
                for (var i = 0; i < reglasActuales.length; i++) {
                    filas.push(construirFilaRegla(reglasActuales[i], opcionesActuales));
                }
                $('#tblReglas tbody').empty().append(filas.join(''));
                if (reglasActuales.length === 0) {
                    $('#tblReglas tbody').append('<tr><td colspan="6" class="text-center text-muted">No hay reglas configuradas.</td></tr>');
                }
            })
            .fail(function (xhr) {
                mostrarAlerta(obtenerMensajeError(xhr, 'No se pudieron cargar las reglas.'), 'danger');
            });
    }

    function cargarPreferencias() {
        return $.ajax({ url: '/Alertas/GetPreferencias', type: 'GET', dataType: 'json' })
            .done(function (resp) {
                var prefs = (resp && resp.success && Array.isArray(resp.listObject)) ? resp.listObject : [];
                var mapa = {};
                for (var i = 0; i < prefs.length; i++) mapa[prefs[i].canal] = prefs[i];
                aplicarPreferencia('#prefAppActivo', mapa.app);
                aplicarPreferencia('#prefEmailActivo', mapa.email);
                aplicarPreferencia('#prefPushActivo', mapa.push);
                aplicarPreferencia('#prefWhatsappActivo', mapa.whatsapp);
                var conHorario = null;
                for (var j = 0; j < prefs.length; j++) {
                    if (prefs[j].horaSilencioDesde !== null && prefs[j].horaSilencioDesde !== undefined) {
                        conHorario = prefs[j];
                        break;
                    }
                }
                if (conHorario) {
                    $('#prefHoraDesde').val(conHorario.horaSilencioDesde);
                    $('#prefHoraHasta').val(conHorario.horaSilencioHasta);
                }
            })
            .fail(function (xhr) {
                mostrarAlerta(obtenerMensajeError(xhr, 'No se pudieron cargar las preferencias.'), 'warning');
            });
    }

    function aplicarPreferencia(selector, pref) {
        var $check = $(selector);
        if (!$check.length) return;
        $check.prop('checked', !pref || pref.activo !== false);
    }

    function cargarHistorial() {
        return $.ajax({ url: '/Alertas/GetHistorial', type: 'GET', dataType: 'json' })
            .done(function (resp) {
                var alertas = (resp && resp.success && Array.isArray(resp.listObject)) ? resp.listObject : [];
                var filas = [];
                for (var i = 0; i < alertas.length; i++) filas.push(construirFilaHistorial(alertas[i]));
                $('#tblHistorial tbody').empty().append(filas.join(''));
                if (alertas.length === 0) {
                    $('#tblHistorial tbody').append('<tr><td colspan="5" class="text-center text-muted">Sin alertas enviadas todavía.</td></tr>');
                }
            })
            .fail(function (xhr) {
                mostrarAlerta(obtenerMensajeError(xhr, 'No se pudo cargar el historial.'), 'warning');
            });
    }

    function mostrarParametrosTipo(tipo) {
        $('.parametros-regla').addClass('d-none');
        $('.parametros-regla[data-tipo-param="' + tipo + '"]').removeClass('d-none');
    }

    function leerEnteroSelect(selector) {
        var valor = limpiarTexto($(selector).val());
        if (!valor) return null;
        var n = parseInt(valor, 10);
        return isNaN(n) || n <= 0 ? null : n;
    }

    function leerDatosFormulario() {
        var canales = [];
        $('.canal-regla:checked').each(function () { canales.push($(this).val()); });
        return {
            id: limpiarTexto($('#reglaId').val()),
            descripcion: $('#reglaDescripcion').val(),
            tipo: $('#reglaTipo').val(),
            activa: $('#reglaActiva').is(':checked'),
            idCampo: leerEnteroSelect('#reglaCampo'),
            idLote: leerEnteroSelect('#reglaLote'),
            canales: canales,
            temperaturaMinimaC: $('#paramHeladaTemp').val(),
            lluviaAcumuladaMm: $('#paramLluviaMm').val(),
            probabilidadMinima: $('#paramLluviaProb').val(),
            vientoMaxKmH: $('#paramViento').val(),
            deltaTMin: $('#paramDeltaMin').val(),
            deltaTMax: $('#paramDeltaMax').val(),
            lluviaMaxMm: $('#paramLluviaMax').val(),
            fechaHora: $('#paramFechaHora').val(),
            mensaje: $('#paramMensaje').val(),
            idProducto: $('#paramProducto').val(),
            idDeposito: $('#paramDeposito').val(),
            umbral: $('#paramUmbral').val()
        };
    }

    function abrirModalRegla(regla) {
        var r = regla || {};
        $('#reglaId').val(r.id || '');
        $('#reglaDescripcion').val(r.descripcion || '');
        $('#reglaTipo').val(r.tipo || 1).trigger('change');
        $('#reglaActiva').prop('checked', r.activa !== false);
        $('#reglaCampo').val(r.idCampo || '');
        refrescarLotesSeleccionados();
        $('#reglaLote').val(r.idLote || '');
        var canales = normalizarCanales(r.canales || 'app').canales;
        $('.canal-regla').each(function () {
            $(this).prop('checked', canales.indexOf($(this).val()) !== -1);
        });
        $('#paramHeladaTemp').val('');
        $('#paramLluviaMm').val('');
        $('#paramLluviaProb').val('');
        $('#paramViento').val('');
        $('#paramDeltaMin').val('');
        $('#paramDeltaMax').val('');
        $('#paramLluviaMax').val('');
        $('#paramFechaHora').val('');
        $('#paramMensaje').val('');
        $('#paramProducto').val('');
        $('#paramDeposito').val('');
        $('#paramUmbral').val('');
        if (r.parametrosJson) {
            try {
                var p = JSON.parse(r.parametrosJson);
                $('#paramHeladaTemp').val(p.TemperaturaMinimaC !== undefined ? p.TemperaturaMinimaC : '');
                $('#paramLluviaMm').val(p.LluviaAcumuladaMm !== undefined ? p.LluviaAcumuladaMm : '');
                $('#paramLluviaProb').val(p.ProbabilidadMinima !== undefined ? p.ProbabilidadMinima : '');
                $('#paramViento').val(p.VientoMaxKmH !== undefined ? p.VientoMaxKmH : '');
                $('#paramDeltaMin').val(p.DeltaTMin !== undefined ? p.DeltaTMin : '');
                $('#paramDeltaMax').val(p.DeltaTMax !== undefined ? p.DeltaTMax : '');
                $('#paramLluviaMax').val(p.LluviaMaxMm !== undefined ? p.LluviaMaxMm : '');
                $('#paramFechaHora').val(p.FechaHora !== undefined ? p.FechaHora : '');
                $('#paramMensaje').val(p.Mensaje !== undefined ? p.Mensaje : '');
                $('#paramProducto').val(p.IdProducto !== undefined ? p.IdProducto : '');
                $('#paramDeposito').val(p.IdDeposito !== undefined ? p.IdDeposito : '');
                $('#paramUmbral').val(p.Umbral !== undefined ? p.Umbral : '');
            } catch (e) {
                mostrarAlerta('Los parámetros de la regla no se pudieron interpretar.', 'warning');
            }
        }
        mostrarParametrosTipo(parsearTipo(r.tipo || 1));
        var modal = modalRegla();
        if (modal) modal.show();
    }

    function guardarRegla(event) {
        if (event && event.preventDefault) event.preventDefault();
        var datos = leerDatosFormulario();
        var armado = construirPayloadRegla(datos);
        if (!armado.valido) {
            mostrarError(armado.errores.join(' '));
            return;
        }
        return $.ajax({
            url: '/Alertas/GuardarRegla',
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(armado.payload)
        }).done(function (resp) {
            if (resp && resp.success) {
                var modal = modalRegla();
                if (modal) modal.hide();
                mostrarExito(resp.message || 'Regla guardada correctamente.');
                cargarReglas();
            } else {
                mostrarError((resp && resp.message) || 'No se pudo guardar la regla.');
            }
        }).fail(function (xhr) {
            mostrarError(obtenerMensajeError(xhr, 'No se pudo guardar la regla.'));
        });
    }

    function eliminarRegla(id) {
        mostrarConfirmacion('¿Eliminar la regla de alerta seleccionada?').then(function (resultado) {
            if (!resultado || !resultado.isConfirmed) return;
            $.ajax({ url: '/Alertas/EliminarRegla/' + id, type: 'DELETE', dataType: 'json' })
                .done(function (resp) {
                    if (resp && resp.success) {
                        mostrarExito(resp.message || 'Regla eliminada.');
                        cargarReglas();
                    } else {
                        mostrarError((resp && resp.message) || 'No se pudo eliminar la regla.');
                    }
                })
                .fail(function (xhr) {
                    mostrarError(obtenerMensajeError(xhr, 'No se pudo eliminar la regla.'));
                });
        });
    }

    function guardarPreferencias(event) {
        if (event && event.preventDefault) event.preventDefault();
        var desde = $('#prefHoraDesde').val();
        var hasta = $('#prefHoraHasta').val();
        var canales = [
            ['#prefAppActivo', 'app'],
            ['#prefEmailActivo', 'email'],
            ['#prefPushActivo', 'push'],
            ['#prefWhatsappActivo', 'whatsapp']
        ];
        var pendientes = [];
        var errores = [];
        for (var i = 0; i < canales.length; i++) {
            var armado = construirPayloadPreferencia({
                canal: canales[i][1],
                activo: $(canales[i][0]).is(':checked'),
                horaSilencioDesde: desde,
                horaSilencioHasta: hasta
            });
            if (!armado.valido) errores.push(armado.errores.join(' '));
            else pendientes.push(armado.payload);
        }
        if (errores.length > 0) {
            mostrarError(errores[0]);
            return;
        }
        var cadena = Promise.resolve();
        for (var j = 0; j < pendientes.length; j++) {
            (function (payload) {
                cadena = cadena.then(function () {
                    return $.ajax({
                        url: '/Alertas/GuardarPreferencia',
                        type: 'POST',
                        contentType: 'application/json',
                        dataType: 'json',
                        data: JSON.stringify(payload)
                    });
                });
            })(pendientes[j]);
        }
        cadena.then(function () {
            mostrarExito('Preferencias de alertas guardadas correctamente.');
            cargarPreferencias();
        }).catch(function (xhr) {
            mostrarError(obtenerMensajeError(xhr, 'No se pudieron guardar las preferencias.'));
        });
    }

    function evaluarAhora() {
        $.ajax({ url: '/Alertas/EvaluarAhora', type: 'POST', dataType: 'json' })
            .done(function (resp) {
                if (resp && resp.success) {
                    mostrarExito(resp.message || 'Evaluación completada.');
                    cargarHistorial();
                } else {
                    mostrarError((resp && resp.message) || 'No se pudo evaluar las alertas.');
                }
            })
            .fail(function (xhr) {
                mostrarError(obtenerMensajeError(xhr, 'No se pudo evaluar las alertas.'));
            });
    }

    if ($) {
        $(document).ready(function () {
            var $app = $('#alertasApp');
            if (!$app.length) return;
            puedeAdministrar = $app.attr('data-puede-administrar') === 'true';

            $('#reglaTipo').on('change', function () {
                mostrarParametrosTipo(parsearTipo($(this).val()));
            });
            $('#reglaCampo').on('change', refrescarLotesSeleccionados);
            $('#btnNuevaRegla').on('click', function () { abrirModalRegla(null); });
            $('#formRegla').on('submit', guardarRegla);
            $('#formPreferencias').on('submit', guardarPreferencias);
            $('#btnEvaluarAhora').on('click', evaluarAhora);
            $('#btnRefrescarReglas').on('click', cargarReglas);
            $('#btnRefrescarHistorial').on('click', cargarHistorial);
            $('#tblReglas').on('click', '.btn-editar-regla', function () {
                var id = $(this).attr('data-id');
                for (var i = 0; i < reglasActuales.length; i++) {
                    if (String(reglasActuales[i].id) === String(id)) {
                        abrirModalRegla(reglasActuales[i]);
                        return;
                    }
                }
            });
            $('#tblReglas').on('click', '.btn-eliminar-regla', function () {
                if (!puedeAdministrar) return;
                eliminarRegla($(this).attr('data-id'));
            });

            cargarOpciones().always(function () {
                cargarReglas();
            });
            cargarPreferencias();
            cargarHistorial();
        });
    }
})(typeof window !== 'undefined' ? window : null,
   typeof document !== 'undefined' ? document : null,
   typeof jQuery !== 'undefined' ? jQuery : null);
