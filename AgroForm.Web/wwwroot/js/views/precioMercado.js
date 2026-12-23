/*
 * Vista "Precios de mercado": pizarra granos.ar, histórico con mínimo/máximo,
 * dólar de referencia y FAS teórico. Todas las consultas pasan por el backend
 * (nunca se llama a granos.ar desde el navegador) y toleran errores/desactualización.
 */
(function (window, document, $) {
    'use strict';

    // ===== Helpers puros (testeables en Node) =====
    var ATRIBUCION_POR_DEFECTO = 'Datos de mercado: granos.ar · Verificar en fuente original. No es asesoramiento financiero.';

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

    function formatearMonto(valor) {
        var numero = parsearNumero(valor);
        if (numero === null) return '-';
        var redondeado = Math.round(Math.abs(numero) * 100) / 100;
        var partes = redondeado.toFixed(2).split('.');
        var entero = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        var signo = numero < 0 && redondeado !== 0 ? '-' : '';
        return signo + entero + ',' + partes[1];
    }

    function formatearARS(valor) {
        var numero = parsearNumero(valor);
        return numero === null ? '-' : '$ ' + formatearMonto(numero);
    }

    function formatearUSD(valor) {
        var numero = parsearNumero(valor);
        return numero === null ? '-' : 'US$ ' + formatearMonto(numero);
    }

    function formatearPorcentaje(valor) {
        var numero = parsearNumero(valor);
        if (numero === null) return '-';
        var signo = numero > 0 ? '+' : '';
        return signo + formatearMonto(numero) + ' %';
    }

    function formatearFecha(valor) {
        if (!valor) return '-';
        var texto = String(valor).slice(0, 10);
        var partes = texto.split('-');
        if (partes.length !== 3 || !/^\d{4}$/.test(partes[0]) || !/^\d{2}$/.test(partes[1]) || !/^\d{2}$/.test(partes[2])) {
            return texto;
        }
        return partes[2] + '/' + partes[1] + '/' + partes[0];
    }

    function formatearFechaHora(valor) {
        if (!valor) return '-';
        var texto = String(valor);
        var coincidencia = /^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})/.exec(texto);
        if (coincidencia) {
            return coincidencia[3] + '/' + coincidencia[2] + '/' + coincidencia[1] + ' ' + coincidencia[4] + ':' + coincidencia[5];
        }
        return formatearFecha(texto);
    }

    function normalizarCultivo(valor) {
        return limpiarTexto(valor).toLowerCase()
            .replace(/á/g, 'a').replace(/é/g, 'e').replace(/í/g, 'i')
            .replace(/ó/g, 'o').replace(/ú/g, 'u').replace(/ü/g, 'u');
    }

    function nombreCultivo(codigo) {
        var normalizado = normalizarCultivo(codigo);
        switch (normalizado) {
            case 'soja': return 'Soja';
            case 'maiz': return 'Maíz';
            case 'trigo': return 'Trigo';
            case 'sorgo': return 'Sorgo';
            case 'girasol': return 'Girasol';
            default:
                if (!normalizado) return '-';
                return normalizado.charAt(0).toUpperCase() + normalizado.slice(1);
        }
    }

    function variacionClase(valor) {
        var numero = parsearNumero(valor);
        if (numero === null || numero === 0) return 'text-muted';
        return numero > 0 ? 'text-success' : 'text-danger';
    }

    function resumenSerie(serie, cultivo) {
        var codigo = normalizarCultivo(cultivo);
        var puntos = [];
        if (Array.isArray(serie)) {
            serie.forEach(function (item) {
                if (!item || !item.preciosArsTn || typeof item.preciosArsTn !== 'object') return;
                var valores = item.preciosArsTn;
                var clave = null;
                if (Object.prototype.hasOwnProperty.call(valores, codigo)) {
                    clave = codigo;
                } else {
                    var claves = Object.keys(valores);
                    for (var i = 0; i < claves.length; i++) {
                        if (normalizarCultivo(claves[i]) === codigo) {
                            clave = claves[i];
                            break;
                        }
                    }
                }
                if (clave === null) return;
                var valor = parsearNumero(valores[clave]);
                if (valor === null || valor <= 0) return;
                puntos.push({ fecha: String(item.fecha || '').slice(0, 10), valor: valor });
            });
        }
        puntos.sort(function (a, b) {
            if (a.fecha === b.fecha) return 0;
            return a.fecha < b.fecha ? -1 : 1;
        });
        if (puntos.length === 0) {
            return { cantidad: 0, minimo: null, maximo: null, promedio: null, ultimo: null, fechaUltimo: null, puntos: [] };
        }
        var suma = 0;
        var minimo = puntos[0].valor;
        var maximo = puntos[0].valor;
        puntos.forEach(function (punto) {
            suma += punto.valor;
            if (punto.valor < minimo) minimo = punto.valor;
            if (punto.valor > maximo) maximo = punto.valor;
        });
        var ultimo = puntos[puntos.length - 1];
        return {
            cantidad: puntos.length,
            minimo: minimo,
            maximo: maximo,
            promedio: Math.round((suma / puntos.length) * 100) / 100,
            ultimo: ultimo.valor,
            fechaUltimo: ultimo.fecha,
            puntos: puntos
        };
    }

    function extraerMensajeError(xhr, porDefecto) {
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.message === 'string' && xhr.responseJSON.message.trim()) {
            return xhr.responseJSON.message;
        }
        if (xhr && xhr.responseJSON && typeof xhr.responseJSON.Message === 'string' && xhr.responseJSON.Message.trim()) {
            return xhr.responseJSON.Message;
        }
        return porDefecto;
    }

    function esRolAdmin(rol) {
        var texto = String(rol === null || rol === undefined ? '' : rol);
        return texto === '0' || texto === '2';
    }

    var core = {
        ATRIBUCION_POR_DEFECTO: ATRIBUCION_POR_DEFECTO,
        parsearNumero: parsearNumero,
        formatearMonto: formatearMonto,
        formatearARS: formatearARS,
        formatearUSD: formatearUSD,
        formatearPorcentaje: formatearPorcentaje,
        formatearFecha: formatearFecha,
        formatearFechaHora: formatearFechaHora,
        normalizarCultivo: normalizarCultivo,
        nombreCultivo: nombreCultivo,
        variacionClase: variacionClase,
        resumenSerie: resumenSerie,
        extraerMensajeError: extraerMensajeError,
        esRolAdmin: esRolAdmin
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = core;
        return;
    }

    if (!$) return;

    // ===== Código de vista =====
    var ORDEN_CULTIVOS = ['soja', 'maiz', 'trigo', 'sorgo', 'girasol'];
    var pizarraRenderizada = false;

    function mostrarErrorInline(selector, mensaje) {
        var $el = $(selector);
        if (!$el.length) return;
        if (mensaje) $el.text(mensaje).removeClass('d-none');
        else $el.addClass('d-none').text('');
    }

    function mostrarCargando(selector, visible) {
        $(selector).toggleClass('d-none', !visible);
    }

    function ponerAvisoDesactualizado(selector, desactualizado, mensajeError, textoDefecto) {
        var $el = $(selector);
        if (!$el.length) return;
        if (desactualizado) {
            $el.text((textoDefecto || 'Datos desactualizados.') + (mensajeError ? ' Detalle: ' + mensajeError : ' Se muestra el último dato disponible.'))
                .removeClass('d-none');
        } else {
            $el.addClass('d-none').text('');
        }
    }

    function ordenarCultivos(claves) {
        var restantes = claves.slice().sort();
        var ordenadas = [];
        ORDEN_CULTIVOS.forEach(function (cultivo) {
            var indice = restantes.indexOf(cultivo);
            if (indice !== -1) {
                ordenadas.push(cultivo);
                restantes.splice(indice, 1);
            }
        });
        return ordenadas.concat(restantes);
    }

    function filaVacia($tbody, colspan, texto) {
        $tbody.empty();
        $tbody.append($('<tr>').append($('<td colspan="' + colspan + '" class="text-center text-muted">').text(texto)));
    }

    function renderPizarra(dto) {
        var datos = dto && typeof dto === 'object' ? dto : {};
        $('#pizarraFecha').text('Fecha del dato: ' + formatearFecha(datos.fecha));
        $('#pizarraActualizado').text(datos.fetchedAt ? 'Consultado: ' + formatearFechaHora(datos.fetchedAt) : '');
        $('#pizarraAtribucion').text(datos.atribucion || ATRIBUCION_POR_DEFECTO);
        ponerAvisoDesactualizado('#avisoDesactualizado', !!datos.desactualizado, datos.mensajeError, 'Los precios de pizarra pueden estar desactualizados.');

        var $tbody = $('#tbodyPizarra');
        var granos = datos.granos && typeof datos.granos === 'object' ? datos.granos : {};
        var claves = ordenarCultivos(Object.keys(granos));
        if (claves.length === 0) {
            filaVacia($tbody, 4, 'Sin datos de pizarra disponibles.');
            pizarraRenderizada = true;
            return;
        }

        $tbody.empty();
        claves.forEach(function (clave) {
            var grano = granos[clave] || {};
            var $tr = $('<tr>');
            $tr.append($('<td>').text(nombreCultivo(clave)));
            $tr.append($('<td class="text-end">').text(formatearARS(grano.arsTn)));
            $tr.append($('<td class="text-end">').text(formatearUSD(grano.usdTn)));
            var $tdVar = $('<td class="text-end">');
            var $span = $('<span>').addClass(variacionClase(grano.variacionPct)).text(formatearPorcentaje(grano.variacionPct));
            $tdVar.append($span);
            $tr.append($tdVar);
            $tbody.append($tr);
        });
        pizarraRenderizada = true;
    }

    function cargarPizarra() {
        mostrarCargando('#pizarraLoading', true);
        mostrarErrorInline('#pizarraError', '');
        $.ajax({
            url: '/PrecioMercado/Pizarra',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderPizarra(response.object);
                } else {
                    var mensaje = (response && response.message) || 'No se pudieron obtener los precios de pizarra.';
                    mostrarErrorInline('#pizarraError', mensaje);
                    if (!pizarraRenderizada) filaVacia($('#tbodyPizarra'), 4, 'No hay datos de pizarra disponibles.');
                }
            },
            error: function (xhr) {
                var mensaje = extraerMensajeError(xhr, 'No se pudieron obtener los precios de pizarra.');
                mostrarErrorInline('#pizarraError', mensaje);
                if (!pizarraRenderizada) filaVacia($('#tbodyPizarra'), 4, 'No hay datos de pizarra disponibles.');
            },
            complete: function () {
                mostrarCargando('#pizarraLoading', false);
            }
        });
    }

    function renderDolar(dto) {
        var datos = dto && typeof dto === 'object' ? dto : {};
        var filas = [
            ['Dólar oficial compra', formatearARS(datos.oficialCompra)],
            ['Dólar oficial venta', formatearARS(datos.oficialVenta)],
            ['Dólar blue venta', formatearARS(datos.blueVenta)],
            ['BNA divisas mayorista', formatearARS(datos.bnaDivisasMayorista)],
            ['Brecha oficial/blue', formatearPorcentaje(datos.brechaPct)]
        ];
        var $tbody = $('#tbodyDolar').empty();
        filas.forEach(function (fila) {
            var $tr = $('<tr>');
            $tr.append($('<td>').text(fila[0]));
            $tr.append($('<td class="text-end fw-semibold">').text(fila[1]));
            $tbody.append($tr);
        });
        $('#dolarAtribucion').text(datos.atribucion || ATRIBUCION_POR_DEFECTO);
        $('#dolarActualizado').text(datos.fetchedAt ? 'Consultado: ' + formatearFechaHora(datos.fetchedAt) : '');
        ponerAvisoDesactualizado('#dolarAviso', !!datos.desactualizado, datos.mensajeError, 'La cotización del dólar puede estar desactualizada.');
    }

    function cargarDolar() {
        mostrarCargando('#dolarLoading', true);
        mostrarErrorInline('#dolarError', '');
        $.ajax({
            url: '/PrecioMercado/Dolar',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderDolar(response.object);
                } else {
                    var mensaje = (response && response.message) || 'No se pudo obtener la cotización del dólar.';
                    mostrarErrorInline('#dolarError', mensaje);
                    filaVacia($('#tbodyDolar'), 2, 'Sin datos de dólar.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#dolarError', extraerMensajeError(xhr, 'No se pudo obtener la cotización del dólar.'));
                filaVacia($('#tbodyDolar'), 2, 'Sin datos de dólar.');
            },
            complete: function () {
                mostrarCargando('#dolarLoading', false);
            }
        });
    }

    function renderFas(dto) {
        var datos = dto && typeof dto === 'object' ? dto : {};
        $('#fasFecha').text(datos.fecha ? 'Fecha del dato: ' + formatearFecha(datos.fecha) : '');
        var $tbody = $('#tbodyFas');
        var granos = datos.granos && typeof datos.granos === 'object' ? datos.granos : {};
        var claves = ordenarCultivos(Object.keys(granos));
        if (claves.length === 0) {
            filaVacia($tbody, 5, 'Sin datos de FAS teórico.');
        } else {
            $tbody.empty();
            claves.forEach(function (clave) {
                var grano = granos[clave] || {};
                var $tr = $('<tr>');
                $tr.append($('<td>').text(nombreCultivo(clave)));
                $tr.append($('<td class="text-end">').text(formatearUSD(grano.fobUsd)));
                $tr.append($('<td class="text-end">').text(formatearARS(grano.fasArs)));
                $tr.append($('<td class="text-end">').text(grano.fobVar || '-'));
                $tr.append($('<td class="text-end">').text(grano.fasVar || '-'));
                $tbody.append($tr);
            });
        }
        $('#fasAtribucion').text(datos.atribucion || ATRIBUCION_POR_DEFECTO);
        $('#fasActualizado').text(datos.fetchedAt ? 'Consultado: ' + formatearFechaHora(datos.fetchedAt) : '');
        ponerAvisoDesactualizado('#fasAviso', !!datos.desactualizado, datos.mensajeError, 'El FAS teórico puede estar desactualizado.');
    }

    function cargarFas() {
        mostrarCargando('#fasLoading', true);
        mostrarErrorInline('#fasError', '');
        $.ajax({
            url: '/PrecioMercado/FasTeorico',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (response && response.success && response.object) {
                    renderFas(response.object);
                } else {
                    var mensaje = (response && response.message) || 'No se pudo obtener el FAS teórico.';
                    mostrarErrorInline('#fasError', mensaje);
                    filaVacia($('#tbodyFas'), 5, 'Sin datos de FAS teórico.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#fasError', extraerMensajeError(xhr, 'No se pudo obtener el FAS teórico.'));
                filaVacia($('#tbodyFas'), 5, 'Sin datos de FAS teórico.');
            },
            complete: function () {
                mostrarCargando('#fasLoading', false);
            }
        });
    }

    function renderHistorico(dto, cultivoSeleccionado) {
        var datos = dto && typeof dto === 'object' ? dto : {};
        var codigo = datos.cultivo || cultivoSeleccionado;
        var resumen = resumenSerie(datos.serie, codigo);
        $('#historicoMin').text(formatearARS(resumen.minimo));
        $('#historicoMax').text(formatearARS(resumen.maximo));
        $('#historicoPromedio').text(formatearARS(resumen.promedio));
        $('#historicoUltimo').text(formatearARS(resumen.ultimo));
        $('#historicoCantidad').text(String(resumen.cantidad));

        var $tbody = $('#tbodyHistorico');
        if (resumen.puntos.length === 0) {
            filaVacia($tbody, 2, 'Sin datos históricos para el período seleccionado.');
        } else {
            $tbody.empty();
            resumen.puntos.slice().reverse().forEach(function (punto) {
                var $tr = $('<tr>');
                $tr.append($('<td>').text(formatearFecha(punto.fecha)));
                $tr.append($('<td class="text-end">').text(formatearARS(punto.valor)));
                $tbody.append($tr);
            });
        }
        $('#historicoAtribucion').text(datos.atribucion || ATRIBUCION_POR_DEFECTO);
        $('#historicoActualizado').text(datos.fetchedAt ? 'Consultado: ' + formatearFechaHora(datos.fetchedAt) : '');
        ponerAvisoDesactualizado('#historicoAviso', !!datos.desactualizado, datos.mensajeError, 'El histórico puede estar desactualizado.');
    }

    function limpiarResumenHistorico() {
        $('#historicoMin').text('-');
        $('#historicoMax').text('-');
        $('#historicoPromedio').text('-');
        $('#historicoUltimo').text('-');
        $('#historicoCantidad').text('0');
    }

    function cargarHistorico() {
        var cultivo = String($('#historicoCultivo').val() || 'soja');
        var dias = String($('#historicoDias').val() || '90');
        var $btn = $('#btnConsultarHistorico');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        mostrarCargando('#historicoLoading', true);
        mostrarErrorInline('#historicoError', '');

        $.ajax({
            url: '/PrecioMercado/Historico',
            type: 'GET',
            dataType: 'json',
            data: { dias: dias, cultivo: cultivo },
            success: function (response) {
                if (response && response.success && response.object) {
                    renderHistorico(response.object, cultivo);
                } else {
                    mostrarErrorInline('#historicoError', (response && response.message) || 'No se pudo obtener el histórico de precios.');
                    limpiarResumenHistorico();
                    filaVacia($('#tbodyHistorico'), 2, 'Sin datos históricos.');
                }
            },
            error: function (xhr) {
                mostrarErrorInline('#historicoError', extraerMensajeError(xhr, 'No se pudo obtener el histórico de precios.'));
                limpiarResumenHistorico();
                filaVacia($('#tbodyHistorico'), 2, 'Sin datos históricos.');
            },
            complete: function () {
                $btn.prop('disabled', false);
                mostrarCargando('#historicoLoading', false);
            }
        });
    }

    function actualizarPrecios() {
        var rol = String($('#precioMercadoApp').attr('data-role') || '');
        if (!esRolAdmin(rol)) {
            mostrarError('Se requiere rol Administrador o SuperAdmin para actualizar los precios de mercado.');
            return;
        }
        var $btn = $('#btnActualizarPrecios');
        if ($btn.prop('disabled')) return;
        $btn.prop('disabled', true);
        $('#btnActualizarPreciosTexto').text('Actualizando...');
        mostrarLoading('Actualizando precios de mercado...');

        $.ajax({
            url: '/PrecioMercado/Actualizar',
            type: 'POST',
            dataType: 'json',
            success: function (response) {
                cerrarAlertas();
                if (response && response.success) {
                    if (response.object) renderPizarra(response.object);
                    mostrarErrorInline('#pizarraError', '');
                    mostrarExito(response.message || 'Precios de mercado actualizados correctamente.');
                } else {
                    var mensaje = (response && response.message) || 'No se pudieron actualizar los precios de mercado.';
                    mostrarErrorInline('#pizarraError', mensaje);
                    mostrarError(mensaje);
                }
            },
            error: function (xhr) {
                cerrarAlertas();
                var mensaje = extraerMensajeError(xhr, 'No se pudieron actualizar los precios de mercado.');
                mostrarErrorInline('#pizarraError', mensaje);
                mostrarError(mensaje);
            },
            complete: function () {
                $btn.prop('disabled', false);
                $('#btnActualizarPreciosTexto').text('Actualizar');
            }
        });
    }

    function recargarTodo() {
        cargarPizarra();
        cargarDolar();
        cargarFas();
        cargarHistorico();
    }

    $(document).ready(function () {
        var rol = String($('#precioMercadoApp').attr('data-role') || '');
        if (esRolAdmin(rol)) {
            $('#btnActualizarPrecios').removeClass('d-none');
        } else {
            $('#btnActualizarPrecios').addClass('d-none');
        }

        cargarPizarra();
        cargarDolar();
        cargarFas();
        cargarHistorico();

        $('#btnRecargarPrecios').on('click', recargarTodo);
        $('#btnActualizarPrecios').on('click', actualizarPrecios);
        $('#btnConsultarHistorico').on('click', cargarHistorico);
    });
})(typeof window !== 'undefined' ? window : this, typeof document !== 'undefined' ? document : null, typeof jQuery !== 'undefined' ? jQuery : null);
