let loteChoicesInstance = null;
let idCultivoSembrado = null;
let cicloSeleccionadoCultivoId = null;

function obtenerModalBootstrap(idModal) {
    var elemento = document.getElementById(idModal);
    if (!elemento || typeof bootstrap === 'undefined' || !bootstrap.Modal) {
        return null;
    }
    return bootstrap.Modal.getOrCreateInstance(elemento);
}

function mostrarModalBootstrap(idModal) {
    var modal = obtenerModalBootstrap(idModal);
    if (modal) {
        modal.show();
    }
}

function ocultarModalBootstrap(idModal) {
    var modal = obtenerModalBootstrap(idModal);
    if (modal) {
        modal.hide();
    }
}

// ===== Helpers puros de consumo de stock (testeables en Node) =====

function parsearNumeroConsumoStock(valor) {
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

function formatearCantidadConsumoStock(valor) {
    var numero = parsearNumeroConsumoStock(valor);
    if (numero === null) return '-';
    var redondeado = Math.round(Math.abs(numero) * 100) / 100;
    var partes = redondeado.toFixed(2).split('.');
    var entero = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
    var signo = numero < 0 && redondeado !== 0 ? '-' : '';
    return signo + entero + ',' + partes[1];
}

function esTipoConConsumoStock(tipoActividadNombre) {
    return tipoActividadNombre === 'Siembra'
        || tipoActividadNombre === 'Fertilizado'
        || tipoActividadNombre === 'Pulverizacion';
}

function construirConsumoStock(productoId, cantidad, depositoId) {
    var productoTexto = productoId === null || productoId === undefined ? '' : String(productoId).trim();
    var cantidadTexto = cantidad === null || cantidad === undefined ? '' : String(cantidad).trim();
    var depositoTexto = depositoId === null || depositoId === undefined ? '' : String(depositoId).trim();

    if (!productoTexto) {
        if (cantidadTexto !== '') {
            return {
                valido: false,
                error: 'Seleccioná un producto de stock o quitá la cantidad a consumir.',
                IdProductoStock: null,
                CantidadProductoStock: null,
                IdDepositoStock: null
            };
        }
        return {
            valido: true,
            error: '',
            IdProductoStock: null,
            CantidadProductoStock: null,
            IdDepositoStock: null
        };
    }

    if (!/^\d+$/.test(productoTexto)) {
        return {
            valido: false,
            error: 'Seleccioná un producto de stock válido.',
            IdProductoStock: null,
            CantidadProductoStock: null,
            IdDepositoStock: null
        };
    }

    var idProducto = parseInt(productoTexto, 10);
    if (!(idProducto > 0)) {
        return {
            valido: false,
            error: 'Seleccioná un producto de stock válido.',
            IdProductoStock: null,
            CantidadProductoStock: null,
            IdDepositoStock: null
        };
    }

    var cantidadNumero = parsearNumeroConsumoStock(cantidadTexto);
    if (cantidadNumero === null || cantidadNumero <= 0) {
        return {
            valido: false,
            error: 'La cantidad a consumir debe ser mayor a cero.',
            IdProductoStock: null,
            CantidadProductoStock: null,
            IdDepositoStock: null
        };
    }

    var idDeposito = null;
    if (depositoTexto) {
        if (!/^\d+$/.test(depositoTexto)) {
            return {
                valido: false,
                error: 'Seleccioná un depósito válido.',
                IdProductoStock: null,
                CantidadProductoStock: null,
                IdDepositoStock: null
            };
        }
        idDeposito = parseInt(depositoTexto, 10);
        if (!(idDeposito > 0)) {
            return {
                valido: false,
                error: 'Seleccioná un depósito válido.',
                IdProductoStock: null,
                CantidadProductoStock: null,
                IdDepositoStock: null
            };
        }
    }

    // El stock insuficiente o negativo nunca bloquea el guardado: solo se
    // informa en el indicador visual.
    return {
        valido: true,
        error: '',
        IdProductoStock: idProducto,
        CantidadProductoStock: cantidadNumero,
        IdDepositoStock: idDeposito
    };
}

function evaluarStockConsumo(stockActual, cantidadConsumo) {
    var actual = parsearNumeroConsumoStock(stockActual);
    if (actual === null) actual = 0;
    var cantidad = parsearNumeroConsumoStock(cantidadConsumo);
    var cantidadValida = cantidad !== null && cantidad > 0 ? cantidad : null;
    var resultante = cantidadValida !== null ? actual - cantidadValida : actual;
    var actualNegativo = actual < 0;
    var dejaraNegativo = cantidadValida !== null && resultante < 0;
    var mostrarNegativo = actualNegativo || dejaraNegativo;
    var mensajeAdvertencia = '';
    if (dejaraNegativo) {
        mensajeAdvertencia = 'El stock quedará negativo';
    } else if (actualNegativo) {
        mensajeAdvertencia = 'El stock actual es negativo';
    }
    return {
        stockActual: actual,
        cantidad: cantidadValida,
        stockResultante: resultante,
        actualNegativo: actualNegativo,
        dejaraNegativo: dejaraNegativo,
        mostrarNegativo: mostrarNegativo,
        mensajeAdvertencia: mensajeAdvertencia,
        etiquetaBadge: mostrarNegativo ? 'Stock negativo' : 'Stock actual',
        bloquea: false
    };
}

function extraerStockConsumo(filas, idProducto, idDeposito) {
    if (!Array.isArray(filas)) return { encontrado: false, cantidad: 0 };
    var total = 0;
    var encontrado = false;
    var productoBuscado = idProducto === null || idProducto === undefined || idProducto === '' ? null : String(idProducto);
    var depositoBuscado = idDeposito === null || idDeposito === undefined || idDeposito === '' ? null : String(idDeposito);
    filas.forEach(function (fila) {
        if (!fila) return;
        if (productoBuscado !== null && String(fila.idProducto) !== productoBuscado) return;
        if (depositoBuscado !== null && String(fila.idDeposito) !== depositoBuscado) return;
        var cantidad = parsearNumeroConsumoStock(fila.cantidad);
        if (cantidad === null) return;
        total += cantidad;
        encontrado = true;
    });
    return { encontrado: encontrado, cantidad: encontrado ? total : 0 };
}

function obtenerDepositoPredeterminadoId(depositos) {
    if (!Array.isArray(depositos) || depositos.length === 0) return null;
    for (var i = 0; i < depositos.length; i++) {
        var deposito = depositos[i];
        if (deposito && deposito.esPredeterminado) {
            var id = parseInt(deposito.id, 10);
            if (id > 0 && String(id) === String(deposito.id)) return id;
        }
    }
    var primero = parseInt(depositos[0] && depositos[0].id, 10);
    return primero > 0 && String(primero) === String(depositos[0].id) ? primero : null;
}

$(document).ready(function () {
    var form = $('#formActividadRapida');
    var cantidadInput = $('#cantidad');
    var unidadMedidaText = $('#unidadMedidaText');
    var loteSelect = $('#IdLote');
    var tipoActividadSelect = $('#tipoidActividad');
    var camposEspecificosContainer = $('#camposEspecificos');

    var consumoStock = {
        productos: [],
        depositos: [],
        cargando: false,
        cargado: false,
        depositoPredeterminadoId: null,
        stockActual: null,
        consultaClave: null,
        consultaSeq: 0,
        epoch: 0
    };

    // Mapeo de tipos de actividad a sus templates
    var tipoActividadTemplates = {
        'Siembra': '#templateSiembra',
        'Riego': '#templateRiego',
        'Fertilizado': '#templateFertilizado',
        'Pulverizacion': '#templatePulverizacion',
        'Monitoreo': '#templateMonitoreo',
        'Analisis de suelo': '#templateAnalisisSuelo',
        'Otras labores': '#templateOtrasLabores',
        'Cosecha': '#templateCosecha',
        'Acopio': '#templateAcopio'
    };

    // FUNCIÓN: Cargar campos específicos según tipo de actividad
    function cargarCamposEspecificos(tipoActividadNombre) {
        camposEspecificosContainer.empty();

        var templateId = tipoActividadTemplates[tipoActividadNombre];
        if (templateId) {
            var template = $(templateId).html();
            camposEspecificosContainer.html(template);

            $('.form-select', camposEspecificosContainer).each(function () {
                const element = this;
                // Los selects de cultivo y de consumo de stock se manejan manualmente
                // (carga por AJAX), no deben tener Choices.js porque interfiere con la
                // recarga de opciones y con la selección en edición.
                if (element.id === 'idCultivo' || element.id === 'idCultivoCosecha' || element.id === 'idCultivoAcopio'
                    || element.id === 'idProductoStock' || element.id === 'idDepositoStock') return;
                if (element._choicesInstance) {
                    element._choicesInstance.destroy();
                }
                const instance = new Choices(element, {
                    searchEnabled: false,
                    placeholder: true,
                    shouldSort: false,
                    placeholderValue: 'Seleccione una opción...',
                    itemSelectText: '',
                    removeItemButton: true
                });
                element._choicesInstance = instance;
            });

            if (esTipoConConsumoStock(tipoActividadNombre)) {
                reiniciarIndicadorStockConsumo();
            }

            // Si hay un ciclo seleccionado con cultivo, auto-completar en Siembra o Cosecha
            autoCompletarCultivoDesdeCiclo(tipoActividadNombre);

            // Configurar límites basados en superficie sembrada para Cosecha y Acopio
            configurarLimitesPorSuperficieSembrada(tipoActividadNombre);

            // Inicializar selectores de unidad de medida según tipo de actividad
            var selectedOption = tipoActividadSelect.find('option:selected');
            var idTipoActividad = selectedOption.data('id-tipo-actividad');
            if (idTipoActividad) {
                inicializarSelectoresUnidad(idTipoActividad);
            }
        }
    }

    function actualizarTooltipUnidad(element) {
        var select = $(element);
        var selectedOption = select.find('option:selected');
        var nombre = selectedOption.data('nombre');
        if (nombre) {
            // Set tooltip on the Choices.js container (the outer .choices div)
            var choicesContainer = element.closest('.choices');
            if (choicesContainer) {
                choicesContainer.title = nombre;
            }
        }
    }

    function inicializarSelectoresUnidad(tipoActividadId) {
        var allConfigsStr = $('#templates').attr('data-unidades-config');
        if (!allConfigsStr || allConfigsStr === '') return;

        var allConfigs = JSON.parse(allConfigsStr);
        var configs = allConfigs[tipoActividadId.toString()];
        if (!configs) return;

        configs.forEach(function (config) {
            var select = $('.unidad-selector[data-nombre-propiedad="' + config.nombrePropiedad + '"]');
            if (select.length === 0) return;

            // Destroy existing Choices instance before modifying the select
            var element = select[0];
            if (element._choicesInstance) {
                element._choicesInstance.destroy();
                delete element._choicesInstance;
            }

            // Save current value if selecting again (e.g., switching tipos)
            var currentVal = select.val();

            select.empty();
            config.unidades.forEach(function (unidad) {
                // Show only the abbreviation (sigla) in the dropdown
                // Store the full name as data-nombre for tooltip
                select.append($('<option>', {
                    value: unidad.id,
                    text: unidad.sigla,
                    selected: unidad.esPredeterminado,
                    'data-nombre': unidad.nombre || unidad.sigla
                }));
            });

            // Set default: prefer current value, then predeterminada, then first option
            if (currentVal && currentVal !== '' && select.find('option[value="' + currentVal + '"]').length) {
                select.val(currentVal);
            } else if (config.idUnidadPredeterminada) {
                select.val(config.idUnidadPredeterminada);
            }

            // Initialize Choices.js without remove button (required field)
            if (typeof Choices !== 'undefined') {
                const instance = new Choices(element, {
                    searchEnabled: false,
                    placeholder: true,
                    shouldSort: false,
                    placeholderValue: 'Seleccione...',
                    itemSelectText: '',
                    removeItemButton: false
                });
                element._choicesInstance = instance;
            }

            // Set tooltip with the full unit name on the Choices container
            actualizarTooltipUnidad(select);

            // Update tooltip when selection changes (Choices fires 'change' on the native select)
            select.off('change.actualizarTooltip').on('change.actualizarTooltip', function () {
                actualizarTooltipUnidad(select);
            });
        });
    }

    function cargarSwitchMoneda(idSwitch, idLabel) {
        $("#" + idSwitch).on("change", function () {
            const esUSD = $(this).is(":checked");
            $("#" + idLabel).text(esUSD ? "US$" : "$");
            $(this).next("label").text(esUSD ? "USD" : "ARS");
        });
    }

    // ===== Consumo de stock opcional (Siembra / Fertilizado / Pulverización) =====

    function obtenerSelectStock(idElemento) {
        return camposEspecificosContainer.find('#' + idElemento);
    }

    function obtenerProductoStockSeleccionado() {
        var $select = obtenerSelectStock('idProductoStock');
        if (!$select.length) return '';
        return String($select.val() || '').trim();
    }

    function obtenerDepositoStockSeleccionado() {
        var $select = obtenerSelectStock('idDepositoStock');
        if (!$select.length) return '';
        return String($select.val() || '').trim();
    }

    function obtenerCantidadStockIngresada() {
        var $input = obtenerSelectStock('cantidadProductoStock');
        if (!$input.length) return '';
        return String($input.val() || '').trim();
    }

    function tieneOpcionSelect($select, valor) {
        var buscado = String(valor);
        var existe = false;
        $select.find('option').each(function () {
            if (String($(this).val()) === buscado) {
                existe = true;
            }
        });
        return existe;
    }

    function poblarSelectProductoStock() {
        var $select = obtenerSelectStock('idProductoStock');
        if (!$select.length) return;
        var seleccionado = $select.val();
        $select.empty();
        $select.append($('<option>', {
            value: '',
            text: 'Sin consumo de stock'
        }));
        $.each(consumoStock.productos, function (indice, producto) {
            if (!producto || producto.id === null || producto.id === undefined) return;
            var etiqueta = String(producto.nombre || '').trim();
            if (producto.unidadMedidaNombre) {
                etiqueta += ' (' + producto.unidadMedidaNombre + ')';
            }
            $select.append($('<option>', {
                value: String(producto.id),
                text: etiqueta
            }));
        });
        if (seleccionado && tieneOpcionSelect($select, seleccionado)) {
            $select.val(String(seleccionado));
        } else {
            $select.val('');
        }
    }

    function poblarSelectDepositoStock() {
        var $select = obtenerSelectStock('idDepositoStock');
        if (!$select.length) return;
        var seleccionado = $select.val();
        $select.empty();
        $select.append($('<option>', {
            value: '',
            text: 'Depósito predeterminado'
        }));
        $.each(consumoStock.depositos, function (indice, deposito) {
            if (!deposito || deposito.id === null || deposito.id === undefined) return;
            var etiqueta = String(deposito.nombre || '').trim();
            if (deposito.esPredeterminado) {
                etiqueta += ' (predeterminado)';
            }
            $select.append($('<option>', {
                value: String(deposito.id),
                text: etiqueta
            }));
        });
        if (seleccionado && tieneOpcionSelect($select, seleccionado)) {
            $select.val(String(seleccionado));
        } else {
            $select.val('');
        }
    }

    function poblarSelectsConsumoStock() {
        poblarSelectProductoStock();
        poblarSelectDepositoStock();
    }

    function cargarCatalogosConsumoStock() {
        if (!obtenerSelectStock('idProductoStock').length && !obtenerSelectStock('idDepositoStock').length) {
            return;
        }
        if (consumoStock.cargado) {
            poblarSelectsConsumoStock();
            actualizarIndicadorStockConsumo();
            return;
        }
        if (consumoStock.cargando) return;

        consumoStock.cargando = true;
        var epoch = consumoStock.epoch;
        var pendientes = 2;
        var productosOk = false;
        var depositosOk = false;

        function finalizar() {
            if (epoch !== consumoStock.epoch) return;
            pendientes -= 1;
            if (pendientes > 0) return;
            consumoStock.cargando = false;
            consumoStock.cargado = productosOk && depositosOk;
            poblarSelectsConsumoStock();
            actualizarIndicadorStockConsumo();
        }

        $.ajax({
            url: '/Producto/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (epoch !== consumoStock.epoch) return;
                if (response && response.success && Array.isArray(response.listObject)) {
                    consumoStock.productos = response.listObject;
                    productosOk = true;
                }
            },
            error: function () {
                console.error('Error cargando productos para consumo de stock');
            },
            complete: finalizar
        });

        $.ajax({
            url: '/Deposito/GetActivos',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                if (epoch !== consumoStock.epoch) return;
                if (response && response.success && Array.isArray(response.listObject)) {
                    consumoStock.depositos = response.listObject;
                    consumoStock.depositoPredeterminadoId = obtenerDepositoPredeterminadoId(response.listObject);
                    depositosOk = true;
                }
            },
            error: function () {
                console.error('Error cargando depósitos para consumo de stock');
            },
            complete: finalizar
        });
    }

    function obtenerClaveStockConsumo(productoId, idDepositoConsulta) {
        return String(productoId) + '|' + String(idDepositoConsulta || '');
    }

    function obtenerIdDepositoConsultaStock(depositoSeleccionado) {
        if (depositoSeleccionado) return String(depositoSeleccionado);
        if (consumoStock.depositoPredeterminadoId) return String(consumoStock.depositoPredeterminadoId);
        return '';
    }

    function reiniciarIndicadorStockConsumo() {
        consumoStock.consultaSeq += 1;
        consumoStock.consultaClave = null;
        consumoStock.stockActual = null;
        var $indicador = camposEspecificosContainer.find('#stockIndicadorConsumo');
        if ($indicador.length) {
            $indicador.addClass('d-none').removeClass('alert-warning alert-danger').addClass('alert-light');
            camposEspecificosContainer.find('#stockIndicadorBadge').addClass('d-none').text('');
            camposEspecificosContainer.find('#stockIndicadorTexto').text('');
            camposEspecificosContainer.find('#stockAdvertenciaConsumo').addClass('d-none').text('');
        }
    }

    function mostrarIndicadorStockCargando() {
        var $indicador = camposEspecificosContainer.find('#stockIndicadorConsumo');
        if (!$indicador.length) return;
        $indicador.removeClass('d-none alert-warning alert-danger').addClass('alert-light');
        camposEspecificosContainer.find('#stockIndicadorBadge').addClass('d-none').text('');
        camposEspecificosContainer.find('#stockIndicadorTexto').text('Consultando stock actual...');
        camposEspecificosContainer.find('#stockAdvertenciaConsumo').addClass('d-none').text('');
    }

    function actualizarIndicadorStockConsumo() {
        var $indicador = camposEspecificosContainer.find('#stockIndicadorConsumo');
        if (!$indicador.length) return;

        var productoId = obtenerProductoStockSeleccionado();
        if (!productoId) {
            reiniciarIndicadorStockConsumo();
            return;
        }

        var depositoSeleccionado = obtenerDepositoStockSeleccionado();
        var idDepositoConsulta = obtenerIdDepositoConsultaStock(depositoSeleccionado);
        var clave = obtenerClaveStockConsumo(productoId, idDepositoConsulta);

        if (consumoStock.stockActual && consumoStock.stockActual.clave === clave) {
            renderizarIndicadorStockConsumo();
            return;
        }
        if (consumoStock.consultaClave === clave) {
            return;
        }

        var secuencia = ++consumoStock.consultaSeq;
        consumoStock.consultaClave = clave;
        consumoStock.stockActual = null;
        mostrarIndicadorStockCargando();

        var parametros = { idProducto: productoId };
        if (idDepositoConsulta) {
            parametros.idDeposito = idDepositoConsulta;
        }

        $.ajax({
            url: '/MovimientoStock/GetStock',
            type: 'GET',
            dataType: 'json',
            data: parametros,
            success: function (response) {
                if (secuencia !== consumoStock.consultaSeq) return;
                consumoStock.consultaClave = null;
                if (response && response.success) {
                    var stock = extraerStockConsumo(response.listObject, productoId, idDepositoConsulta);
                    consumoStock.stockActual = { clave: clave, cantidad: stock.cantidad, error: '' };
                } else {
                    consumoStock.stockActual = {
                        clave: clave,
                        cantidad: 0,
                        error: (response && response.message) || 'No se pudo consultar el stock actual.'
                    };
                }
                renderizarIndicadorStockConsumo();
            },
            error: function () {
                if (secuencia !== consumoStock.consultaSeq) return;
                consumoStock.consultaClave = null;
                consumoStock.stockActual = {
                    clave: clave,
                    cantidad: 0,
                    error: 'No se pudo consultar el stock actual.'
                };
                renderizarIndicadorStockConsumo();
            }
        });
    }

    function renderizarIndicadorStockConsumo() {
        var $indicador = camposEspecificosContainer.find('#stockIndicadorConsumo');
        if (!$indicador.length) return;

        var productoId = obtenerProductoStockSeleccionado();
        if (!productoId) {
            reiniciarIndicadorStockConsumo();
            return;
        }

        var depositoSeleccionado = obtenerDepositoStockSeleccionado();
        var idDepositoConsulta = obtenerIdDepositoConsultaStock(depositoSeleccionado);
        var clave = obtenerClaveStockConsumo(productoId, idDepositoConsulta);
        var stock = consumoStock.stockActual;
        if (!stock || stock.clave !== clave) {
            mostrarIndicadorStockCargando();
            return;
        }

        var $badge = camposEspecificosContainer.find('#stockIndicadorBadge');
        var $texto = camposEspecificosContainer.find('#stockIndicadorTexto');
        var $advertencia = camposEspecificosContainer.find('#stockAdvertenciaConsumo');

        if (stock.error) {
            $indicador.removeClass('d-none alert-light alert-danger').addClass('alert-warning');
            $badge.addClass('d-none').text('');
            $texto.text(stock.error);
            $advertencia.addClass('d-none').text('');
            return;
        }

        var evaluacion = evaluarStockConsumo(stock.cantidad, obtenerCantidadStockIngresada());
        $badge
            .removeClass('d-none bg-secondary bg-danger')
            .addClass(evaluacion.mostrarNegativo ? 'bg-danger' : 'bg-secondary')
            .text(evaluacion.etiquetaBadge);

        var texto = 'Stock actual: ' + formatearCantidadConsumoStock(evaluacion.stockActual);
        if (evaluacion.cantidad !== null) {
            texto += ' · Consumo: ' + formatearCantidadConsumoStock(evaluacion.cantidad) +
                ' · Resultante: ' + formatearCantidadConsumoStock(evaluacion.stockResultante);
        }
        $texto.text(texto);

        if (evaluacion.mensajeAdvertencia) {
            $advertencia.removeClass('d-none').text(evaluacion.mensajeAdvertencia);
            $indicador.removeClass('d-none alert-light alert-danger').addClass('alert-warning');
        } else {
            $advertencia.addClass('d-none').text('');
            $indicador.removeClass('d-none alert-warning alert-danger').addClass('alert-light');
        }
    }

    function reiniciarEstadoConsumoStock() {
        consumoStock.epoch += 1;
        consumoStock.productos = [];
        consumoStock.depositos = [];
        consumoStock.cargando = false;
        consumoStock.cargado = false;
        consumoStock.depositoPredeterminadoId = null;
        consumoStock.consultaClave = null;
        consumoStock.stockActual = null;
        consumoStock.consultaSeq += 1;
    }

    // El indicador nunca bloquea el guardado: solo refleja el stock actual y
    // advierte si queda negativo.
    camposEspecificosContainer.on('change.consumoStock', '#idProductoStock', function () {
        var productoId = String($(this).val() || '').trim();
        if (!productoId) {
            camposEspecificosContainer.find('#cantidadProductoStock').val('').removeClass('is-invalid');
        }
        actualizarIndicadorStockConsumo();
    });

    camposEspecificosContainer.on('change.consumoStock', '#idDepositoStock', function () {
        actualizarIndicadorStockConsumo();
    });

    camposEspecificosContainer.on('input.consumoStock change.consumoStock', '#cantidadProductoStock', function () {
        if (String($(this).val() || '').trim() !== '') {
            $(this).removeClass('is-invalid');
        }
        actualizarIndicadorStockConsumo();
    });

    // FUNCIÓN: Configurar límites basados en superficie sembrada para Cosecha y Acopio
    function configurarLimitesPorSuperficieSembrada(tipoActividadNombre) {
        const selectedValue = loteChoicesInstance.getValue(true);
        if (!selectedValue) return;

        const selectElement = document.getElementById('IdLote');
        const selectedOption = selectElement.options[selectElement.selectedIndex];
        const superficieSembrada = parseFloat(selectedOption.getAttribute('data-superficie-sembrada')) || 0;

        if (superficieSembrada <= 0) return;

        switch (tipoActividadNombre) {
            case 'Cosecha':
                const inputSuperficieCosechada = $('#superficieCosechadaHa');
                inputSuperficieCosechada.attr('max', superficieSembrada);
                inputSuperficieCosechada.attr('placeholder', `Máximo: ${superficieSembrada} ha`);
                inputSuperficieCosechada.attr('title', `Superficie máxima permitida: ${superficieSembrada} ha (basado en superficie sembrada)`);
                // Auto-completar con la superficie sembrada
                inputSuperficieCosechada.val(superficieSembrada);
                break;

            case 'Acopio':
                const inputCapacidadTotal = $('#capacidadTotalTn');
                // Para Acopio, usamos la superficie sembrada como referencia de capacidad máxima
                inputCapacidadTotal.attr('max', superficieSembrada * 2);
                inputCapacidadTotal.attr('placeholder', `Máximo: ${superficieSembrada} Tn`);
                inputCapacidadTotal.attr('title', `Capacidad máxima permitida: ${superficieSembrada} Tn (basado en superficie sembrada)`);
                // Auto-completar Capacidad Total y Cantidad Actual con la superficie sembrada
                inputCapacidadTotal.val(superficieSembrada);
                $('#cantidadActualTn').val(superficieSembrada);
                break;
        }
    }

    // Auto-completar cultivo desde ciclo seleccionado
    function autoCompletarCultivoDesdeCiclo(tipoActividadNombre) {
        if (!cicloSeleccionadoCultivoId) return;

        if (tipoActividadNombre === 'Siembra') {
            var $cultivoSelect = $('#idCultivo');
            if ($cultivoSelect.length && $cultivoSelect.find('option[value="' + cicloSeleccionadoCultivoId + '"]').length) {
                $cultivoSelect.val(cicloSeleccionadoCultivoId).trigger('change');
                $cultivoSelect.prop('disabled', true);
                // Mostrar hint de que el cultivo viene del ciclo
                if ($('#hintCultivoCiclo').length === 0) {
                    $('<small id="hintCultivoCiclo" class="text-success d-block mt-1">' +
                        '<i class="ph ph-seedling me-1"></i>Cultivo del ciclo activo</small>')
                        .insertAfter($cultivoSelect.closest('.mb-3'));
                }
            }
        } else if (tipoActividadNombre === 'Cosecha') {
            var $cultivoCosechaSelect = $('#idCultivoCosecha');
            if ($cultivoCosechaSelect.length && $cultivoCosechaSelect.find('option[value="' + cicloSeleccionadoCultivoId + '"]').length) {
                $cultivoCosechaSelect.val(cicloSeleccionadoCultivoId).trigger('change');
            }
        } else if (tipoActividadNombre === 'Acopio') {
            var $cultivoAcopioSelect = $('#idCultivoAcopio');
            if ($cultivoAcopioSelect.length && $cultivoAcopioSelect.find('option[value="' + cicloSeleccionadoCultivoId + '"]').length) {
                $cultivoAcopioSelect.val(cicloSeleccionadoCultivoId).trigger('change');
                $cultivoAcopioSelect.prop('disabled', true);
                // Mostrar hint de que el cultivo viene del ciclo
                if ($('#hintCultivoCicloAcopio').length === 0) {
                    $('<small id="hintCultivoCicloAcopio" class="text-success d-block mt-1">' +
                        '<i class="ph ph-seedling me-1"></i>Cultivo del ciclo activo</small>')
                        .insertAfter($cultivoAcopioSelect.closest('.mb-3'));
                }
            }
        }
    }

    // FUNCIÓN: Cargar datos para selects específicos
    async function cargarDatosParaSelects(tipoActividadNombre) {
        switch (tipoActividadNombre) {
            case 'Siembra':
                cargarSwitchMoneda("switchMonedaCostoSiembra", "labelMonedaCostoSiembra");
                cargarCultivos('Siembra');
                cargarCatalogosConsumoStock();
                break;
            case 'Cosecha':
                cargarSwitchMoneda("switchMonedaCostoCosecha", "labelMonedaCostoCosecha");
                cargarCultivos('Cosecha');
                break;
            case 'Riego':
                cargarSwitchMoneda("switchMonedaCostoRiego", "labelMonedaCostoRiego");
                break;
            case 'Fertilizado':
                cargarSwitchMoneda("switchMonedaCostoFertilizado", "labelMonedaCostoFertilizado");
                cargarCatalogosConsumoStock();
                break;
            case 'Pulverizacion':
                cargarSwitchMoneda("switchMonedaCostoPulverizacion", "labelMonedaCostoPulverizacion");
                cargarCatalogosConsumoStock();
                break;
            case 'Monitoreo':
                cargarEstadosFenologicos();
                cargarSwitchMoneda("switchMonedaCostoMonitoreo", "labelMonedaCostoMonitoreo");
                break;
            case 'Analisis de suelo':
                cargarSwitchMoneda("switchMonedaCostoAnalisisSuelo", "labelMonedaCostoAnalisisSuelo");
                break;
            case 'Otras labores':
                cargarSwitchMoneda("switchMonedaCostoOtraLabor", "labelMonedaCostoOtraLabor");
                break;
            case 'Acopio':
                cargarSwitchMoneda("switchMonedaCostoAcopio", "labelMonedaCostoAcopio");
                // Inicializar selector de TipoAcopio
                inicializarTipoAcopio();
                // Cargar cultivos y auto-asignar desde ciclo activo (como Cosecha)
                cargarCultivos('Acopio');
                break;
        }
    }

    // FUNCIÓN: Cargar cultivos en todos los selectores de cultivo
    function cargarCultivos(tipoActividadOrigen) {
        $.ajax({
            url: '/Cultivo/GetVisible',
            type: 'GET',
            success: function (result) {
                if (result.success && result.listObject) {
                    var selectCultivo = $('#idCultivo, #idCultivoCosecha, #idCultivoAcopio, #nuevoCicloIdCultivo');
                    selectCultivo.empty();
                    selectCultivo.append($('<option>', {
                        value: '',
                        text: 'Seleccione un cultivo'
                    }));
                    $.each(result.listObject, function (index, cultivo) {
                        selectCultivo.append($('<option>', {
                            value: cultivo.id,
                            text: cultivo.nombre
                        }));
                    });

                    // Si ya hay un ciclo seleccionado con cultivo, auto-completar sin reseteo intermedio
                    // Esto evita el parpadeo "vacío → lleno" y el retraso del setTimeout previo
                    if (tipoActividadOrigen && cicloSeleccionadoCultivoId) {
                        autoCompletarCultivoDesdeCiclo(tipoActividadOrigen);
                    } else {
                        selectCultivo.val('').trigger('change');
                        if (tipoActividadOrigen) {
                            autoCompletarCultivoDesdeCiclo(tipoActividadOrigen);
                        }
                    }
                }
            },
            error: function (error) {
                console.error('Error cargando cultivos:', error);
            }
        });
    }

    function cargarTodosCatalogos() {
        $.ajax({
            url: '/Catalogo/GetAllActive',
            type: 'GET',
            success: function (result) {
                if (result.success && result.listObject) {
                    cargarDatosSelect2(result.listObject);
                }
            },
            error: function (error) {
                console.error('Error cargando catálogos:', error);
            }
        });
    }

    async function cargarDatosSelect2(todosCatalogos) {
        if (!todosCatalogos) return;
        cargarCultivos();
        llenarSelectConCatalogo(30, 'MetodoSiembra', todosCatalogos);
        cargarSwitchMoneda("switchMonedaCostoCosecha", "labelMonedaCostoCosecha");
        llenarSelectConCatalogo(31, 'MetodoRiego', todosCatalogos);
        llenarSelectConCatalogo(41, 'FuenteAgua', todosCatalogos);
        llenarSelectConCatalogo(21, 'Nutriente', todosCatalogos);
        llenarSelectConCatalogo(20, 'TipoFertilizante', todosCatalogos);
        llenarSelectConCatalogo(32, 'MetodoAplicacion', todosCatalogos);
        llenarSelectConCatalogo(22, 'ProductoAgroquimico', todosCatalogos);
        cargarEstadosFenologicos();
        llenarSelectConCatalogo(50, 'Laboratorio', todosCatalogos);
    }

    function llenarSelectConCatalogo(tipoCatalogo, idSelect2, todosCatalogos) {
        if (!todosCatalogos) return;
        const catalogosFiltrados = todosCatalogos.filter(catalogo => catalogo.tipo === tipoCatalogo);
        var selectId = 'id' + idSelect2;
        var $select = $('#' + selectId);
        $select.empty();
        $select.append($('<option>', { value: '', text: 'Seleccione una opción' }));
        $.each(catalogosFiltrados, function (index, catalogo) {
            $select.append($('<option>', {
                value: catalogo.id,
                text: catalogo.nombre
            }));
        });
        $select.val('').trigger('change');
    }

    // FUNCIÓN: Cargar estados fenológicos basados en el cultivo del ciclo activo
    function cargarEstadosFenologicos() {
        var cultivoId = cicloSeleccionadoCultivoId;
        if (cultivoId === null) return;

        $.ajax({
            url: '/EstadoFenologico/GetByCultivo/' + cultivoId,
            type: 'GET',
            success: function (result) {
                var selectElement = document.getElementById("idEstadoFenologico");
                if (selectElement && selectElement._choicesInstance) {
                    selectElement._choicesInstance.clearChoices();
                    selectElement._choicesInstance.removeActiveItems();
                    var choicesArray = result.listObject.map(function (catalogo) {
                        return {
                            value: catalogo.id.toString(),
                            label: catalogo.nombre + " (" + catalogo.codigo + ")",
                            selected: false,
                            disabled: false
                        };
                    });
                    try {
                        selectElement._choicesInstance.setChoices(choicesArray, 'value', 'label', false);
                        selectElement._choicesInstance.removeActiveItems();
                    } catch (error) {
                        console.error('Error actualizando Choices:', error);
                    }
                }
            },
            error: function (error) {
                console.error('Error cargando estados fenológicos:', error);
            }
        });
    }


    $(document).on('change', '#idMonitoreo', function () {
        var idTipoCatalogo = $(this).val();
        if (idTipoCatalogo) {
            cargarCatalogos(idTipoCatalogo, 'idTipoMonitoreo');
        } else {
            $('#idTipoMonitoreo').empty().val(null).trigger('change');
        }
    });

    function cargarCatalogos(tipoCatalogo, idSelect) {
        $.ajax({
            url: '/Catalogo/GetByTipo',
            type: 'GET',
            data: { tipo: tipoCatalogo },
            success: function (result) {
                if (result.success && result.listObject) {
                    var selectElement = document.getElementById(idSelect);
                    if (selectElement && selectElement._choicesInstance) {
                        selectElement._choicesInstance.clearChoices();
                        selectElement._choicesInstance.removeActiveItems();
                        var choicesArray = result.listObject.map(function (catalogo) {
                            return {
                                value: catalogo.id.toString(),
                                label: catalogo.nombre,
                                selected: false,
                                disabled: false
                            };
                        });
                        try {
                            selectElement._choicesInstance.setChoices(choicesArray, 'value', 'label', false);
                            selectElement._choicesInstance.removeActiveItems();
                        } catch (error) {
                            console.error('Error actualizando Choices:', error);
                        }
                    }
                }
            },
            error: function (error) {
                console.error('Error cargando catálogos:', error);
            }
        });
    }

    // Inicializar Select2 para tipo de actividad
    function inicializarSelectConIconos() {
        var tipoActividadSelect = $('#tipoidActividad');
        if (!tipoActividadSelect.hasClass('select2-hidden-accessible')) {
            tipoActividadSelect.select2({
                minimumResultsForSearch: Infinity,
                dropdownParent: $('#modalActividadRapida'),
                templateResult: function (option) {
                    if (!option.id) return $('<span>').text(option.text);
                    var icono = $(option.element).data('icono');
                    var iconoColor = $(option.element).data('icono-color') || '#000';
                    if (icono) {
                        var $span = $('<span></span>');
                        $span.append($('<i></i>', {
                            class: 'ph ' + iconoPhSeguro(icono, 'ph-info') + ' me-2',
                            style: 'color: ' + colorHexSeguro(iconoColor, '#000')
                        }));
                        $span.append(option.text);
                        return $span;
                    }
                    return $('<span>').text(option.text);
                },
                templateSelection: function (option) {
                    var icono = $(option.element).data('icono');
                    var iconoColor = $(option.element).data('icono-color') || '#000';
                    if (icono && option.id) {
                        var $span = $('<span></span>');
                        $span.append($('<i></i>', {
                            class: 'ph ' + iconoPhSeguro(icono, 'ph-info') + ' me-2',
                            style: 'color: ' + colorHexSeguro(iconoColor, '#000')
                        }));
                        $span.append(option.text);
                        return $span;
                    }
                    return $('<span>').text(option.text);
                },
                escapeMarkup: function (markup) { return markup; },
                width: '100%',
                placeholder: 'Seleccione un tipo...',
                allowClear: false
            });

            tipoActividadSelect.off('change.selectActividad').on('change.selectActividad', function () {
                var selectedOption = $(this).find('option:selected');
                var tipoActividadNombre = selectedOption.data('tipo-actividad');
                if (tipoActividadNombre) {
                    cargarCamposEspecificos(tipoActividadNombre);
                    cargarDatosParaSelects(tipoActividadNombre);
                    $('#observacionesContainer').removeClass('d-none');
                } else {
                    camposEspecificosContainer.empty();
                    $('#observacionesContainer').addClass('d-none');
                }
            });
        }
        tipoActividadSelect.show();
    }

    function inicializarSelectLotes() {
        if (loteChoicesInstance) {
            loteChoicesInstance.destroy();
        }
        const loteSelectElement = document.getElementById('IdLote');
        loteChoicesInstance = new Choices(loteSelectElement, {
            searchEnabled: false,
            placeholder: true,
            placeholderValue: 'Seleccione un lote...',
            removeItemButton: true,
            shouldSort: false,
            searchPlaceholder: 'Buscar lote...',
            itemSelectText: '',
            allowHTML: false,
            position: 'auto',
            renderSelectedChoices: 'always',
            callbackOnInit: function () {
                this.removeActiveItems();
                this.setChoiceByValue('');
                camposEspecificosContainer.empty();
            }
        });

        loteSelectElement.addEventListener('change', function () { handleLoteChange(); }, false);
        loteSelectElement.addEventListener('choice', function () { handleLoteChange(); }, false);
        loteChoicesInstance.enable();

        function handleLoteChange() {
            camposEspecificosContainer.empty();
            cicloSeleccionadoCultivoId = null;

            const selectedValue = loteChoicesInstance.getValue(true);
            const selectElement = document.getElementById('IdLote');
            const selectedOption = selectElement.options[selectElement.selectedIndex];

            if (selectedValue) {
                // Deshabilitar selector de ciclo mientras carga
                var cicloSelect = $('#idCicloCultivo');
                cicloSelect.empty().append($('<option>', { value: '', text: 'Cargando...' }));
                cicloSelect.prop('disabled', true);
                $('#btnNuevoCiclo').prop('disabled', true);
                $('#btnCerrarCiclo').prop('disabled', true);
                // Mostrar spinner junto al label "Ciclo de Cultivo" (siempre visible)
                var label = $('label[for="idCicloCultivo"]');
                if (!label.find('#cicloLoadingSpinner').length) {
                    label.append(
                        '<span id="cicloLoadingSpinner" class="ms-2" style="color:#0d6efd;">' +
                            '<span class="spinner-border spinner-border-sm" style="color:#0d6efd;" role="status"></span>' +
                            ' <small style="font-weight:500;">Cargando...</small>' +
                        '</span>'
                    );
                }
                cargarCiclosPorLote(parseInt(selectedValue));
            } else {
                var cicloSelect = $('#idCicloCultivo');
                cicloSelect.empty().append($('<option>', { value: '', text: 'Seleccione un ciclo...' }));
                actualizarBotonesCiclo(false);
            }

            if (!selectedOption) {
                $('#tipoidActividad').prop('disabled', true);
                $('#idCicloCultivo').prop('disabled', true);
                $('#btnNuevoCiclo').prop('disabled', true);
                $('#btnCerrarCiclo').prop('disabled', true);
                return;
            }

            // Obtener superficie disponible para sembrar
            const superficieParaSembrar = parseFloat(selectedOption.getAttribute('data-superficie-para-sembrar'));
            const siembraACosechar = selectedOption.getAttribute('data-siembra-a-cosechar');
            const superficieSembrada = parseFloat(selectedOption.getAttribute('data-superficie-sembrada'));

            // Mostrar info de superficie sembrada (si aplica)
            if (siembraACosechar && superficieSembrada > 0) {
                $('#info-cosecha').text(`Sembrado: ${siembraACosechar} ${superficieSembrada} Ha.`);
            } else {
                $('#info-cosecha').text("");
            }

            // Configurar límite de superficie para siembra
            if (superficieParaSembrar > 0) {
                const inputSuperficieMaxima = $('#superficieHa');
                inputSuperficieMaxima.attr('max', superficieParaSembrar);
                inputSuperficieMaxima.attr('placeholder', `Máximo: ${superficieParaSembrar} ha`);
                inputSuperficieMaxima.attr('title', `Superficie máxima permitida: ${superficieParaSembrar} ha`);
            }

            // Habilitar selects de actividad y ciclo
            $('#tipoidActividad').prop('disabled', false);
            $('#idCicloCultivo').prop('disabled', false);
            $('#btnNuevoCiclo').prop('disabled', false);
            $('#btnCerrarCiclo').prop('disabled', false);
            $(selectElement).trigger('change');
        }
    }

    // Evento para abrir el modal
    $('#btnAddActividad').on('click', function () {
        mostrarModalBootstrap('modalActividadRapida');
    });

    // Inicializar cuando el modal se muestra
    $('#modalActividadRapida').on('shown.bs.modal', function () {
        $('#modalActividadRapidaLabel').html('<i class="ph ph-tractor me-2"></i>Crear Labor');
        $('#btnGuardarLabor').html('<i class="ph ph-check-circle me-1"></i>Guardar Labor');
        inicializarSelectConIconos();
        inicializarSelectLotes();
        cargarTodosCatalogos();
        $('#tipoidActividad').prop('disabled', true);
        $('#idCicloCultivo').prop('disabled', true);
        $('#btnNuevoCiclo').prop('disabled', true);
        $('#btnCerrarCiclo').prop('disabled', true);
        $('#IdLote').prop('disabled', false);
        $('#observacionesContainer').addClass('d-none');
        $('#tipoidActividad').trigger('change.select2');
        
        // Inicialmente deshabilitar botón guardar hasta que se completen los campos requeridos
        $('#btnGuardarLabor').prop('disabled', true);
    });

    // Eventos para validar campos en tiempo real
    $('#fecha').on('change', function() {
        validarCamposRequeridos();
    });

    $('#IdLote').on('change', function() {
        validarCamposRequeridos();
    });

    $('#tipoidActividad').on('change', function() {
        validarCamposRequeridos();
    });

    $('#idCicloCultivo').on('change', function() {
        validarCamposRequeridos();
    });

    // Función para validar campos requeridos y habilitar/deshabilitar botón guardar
    function validarCamposRequeridos() {
        var fechaVal = $('#fecha').val();
        var lotesVal = loteSelect.val();
        var tipoActividadVal = tipoActividadSelect.val();
        var cicloVal = $('#idCicloCultivo').val();
        
        var isValid = true;
        
        // Validar fecha
        if (!fechaVal) {
            $('#fecha').addClass('is-invalid');
            isValid = false;
        } else {
            $('#fecha').removeClass('is-invalid');
        }
        
        // Validar lote
        if (!lotesVal || lotesVal.length === 0) {
            loteSelect.next('.select2-container').find('.select2-selection').addClass('is-invalid');
            isValid = false;
        } else {
            loteSelect.next('.select2-container').find('.select2-selection').removeClass('is-invalid');
        }
        
        // Validar tipo de actividad
        if (!tipoActividadVal) {
            tipoActividadSelect.next('.select2-container').find('.select2-selection').addClass('is-invalid');
            isValid = false;
        } else {
            tipoActividadSelect.next('.select2-container').find('.select2-selection').removeClass('is-invalid');
        }
        
        // Validar ciclo (si es requerido para el tipo de actividad)
        if (cicloVal === null || cicloVal === '') {
            $('#idCicloCultivo').addClass('is-invalid');
            isValid = false;
        } else {
            $('#idCicloCultivo').removeClass('is-invalid');
        }
        
        // Habilitar/deshabilitar botón guardar
        $('#btnGuardarLabor').prop('disabled', !isValid);
        
        return isValid;
    }

    // Validación del formulario
    form.on('submit', function (e) {
        e.preventDefault();

        // Validar campos requeridos antes de enviar
        if (!validarCamposRequeridos()) {
            mostrarMensaje('Complete todos los campos requeridos antes de guardar', 'error');
            return;
        }

        var tipoActividadNombre = tipoActividadSelect.find('option:selected').data('tipo-actividad');
        if (!validarCamposEspecificos(tipoActividadNombre)) {
            return;
        }

        guardarActividad();
    });

    // Validar campos específicos
    function validarCamposEspecificos(tipoActividadNombre) {
        var isValid = true;
        var errorMessage = '';

        switch (tipoActividadNombre) {
            case 'Siembra':
                if (!$('#idCultivo').val()) {
                    errorMessage = 'Debe seleccionar un cultivo';
                    isValid = false;
                }
                var superficieMaxString = $('#superficieHa').attr('max');
                var superficieValString = $('#superficieHa').val();
                if (superficieMaxString && superficieValString) {
                    var superficieMax = parseFloat(superficieMaxString);
                    var superficieVal = parseFloat(superficieValString);
                    if (superficieVal > superficieMax) {
                        $('#superficieHa').addClass('is-invalid');
                        mostrarMensaje(`La superficie no puede superar ${superficieMax}`, 'error');
                        return;
                    } else {
                        $('#superficieHa').removeClass('is-invalid');
                    }
                }
                break;

            case 'Cosecha':
                if (!$('#idCultivoCosecha').val()) {
                    errorMessage = 'Debe seleccionar un cultivo';
                    isValid = false;
                }
                var superficieMaxString = $('#superficieCosechadaHa').attr('max');
                var superficieValString = $('#superficieCosechadaHa').val();
                if (superficieMaxString && superficieValString) {
                    var superficieMax = parseFloat(superficieMaxString);
                    var superficieVal = parseFloat(superficieValString);
                    if (superficieVal > superficieMax) {
                        $('#superficieCosechadaHa').addClass('is-invalid');
                        mostrarMensaje(`La superficie no puede superar ${superficieMax}`, 'error');
                        return;
                    } else {
                        $('#superficieCosechadaHa').removeClass('is-invalid');
                    }
                }
                break;

            case 'Monitoreo':
                if (!$('#idTipoMonitoreo').val()) {
                    errorMessage = 'Debe seleccionar un tipo de monitoreo';
                    isValid = false;
                }
                break;

            case 'Analisis de suelo':
                var phValue = parseFloat($('#ph').val());
                if ($('#ph').val() && (phValue < 3.5 || phValue > 9.5)) {
                    $('#ph').addClass('is-invalid');
                    errorMessage = 'El pH debe estar entre 3.5 y 9.5 (valores realistas para suelos agrícolas)';
                    isValid = false;
                } else {
                    $('#ph').removeClass('is-invalid');
                }
                break;

            case 'Cosecha':
                if (!$('#idCultivoCosecha').val()) {
                    errorMessage = 'Debe seleccionar un cultivo';
                    isValid = false;
                }
                
                // Validar superficie cosechada no exceda superficie sembrada
                var superficieMaxString = $('#superficieCosechadaHa').attr('max');
                var superficieValString = $('#superficieCosechadaHa').val();
                if (superficieMaxString && superficieValString) {
                    var superficieMax = parseFloat(superficieMaxString);
                    var superficieVal = parseFloat(superficieValString);
                    if (superficieVal > superficieMax) {
                        $('#superficieCosechadaHa').addClass('is-invalid');
                        mostrarMensaje(`La superficie cosechada no puede superar la superficie sembrada (${superficieMax} Ha)`, 'error');
                        return;
                    } else {
                        $('#superficieCosechadaHa').removeClass('is-invalid');
                    }
                }
                break;

            case 'Acopio':
                // Validar Cantidad Actual (Tn) es obligatoria
                var cantidadActual = $('#cantidadActualTn').val();
                if (!cantidadActual || parseFloat(cantidadActual) <= 0) {
                    $('#cantidadActualTn').addClass('is-invalid');
                    errorMessage = 'La Cantidad Actual (Tn) es obligatoria y debe ser mayor a 0';
                    isValid = false;
                } else {
                    $('#cantidadActualTn').removeClass('is-invalid');
                }

                // Validar capacidad total no exceda límite estimado
                var capacidadMaxString = $('#capacidadTotalTn').attr('max');
                var capacidadValString = $('#capacidadTotalTn').val();
                if (capacidadMaxString && capacidadValString) {
                    var capacidadMax = parseFloat(capacidadMaxString);
                    var capacidadVal = parseFloat(capacidadValString);
                    if (capacidadVal > capacidadMax) {
                        $('#capacidadTotalTn').addClass('is-invalid');
                        mostrarMensaje(`La capacidad total no puede superar el límite estimado (${capacidadMax} Tn) basado en la superficie sembrada`, 'error');
                        return;
                    } else {
                        $('#capacidadTotalTn').removeClass('is-invalid');
                    }
                }
                break;
        }

        if (esTipoConConsumoStock(tipoActividadNombre)) {
            var validacionConsumo = construirConsumoStock(
                obtenerProductoStockSeleccionado(),
                obtenerCantidadStockIngresada(),
                obtenerDepositoStockSeleccionado()
            );
            var $cantidadStock = camposEspecificosContainer.find('#cantidadProductoStock');
            if (!validacionConsumo.valido) {
                $cantidadStock.addClass('is-invalid');
                if (!errorMessage) {
                    errorMessage = validacionConsumo.error;
                }
                isValid = false;
            } else {
                $cantidadStock.removeClass('is-invalid');
            }
        }

        if (!isValid)
            mostrarMensaje(errorMessage,'error');
        return isValid;
    }

    $('#modalActividadRapida').on('show.bs.modal', function () {
        $('#tipoidActividad').val('').trigger('change');
        camposEspecificosContainer.empty();
        $('#nuevoCicloInline').addClass('d-none');
        $('#observacionesContainer').addClass('d-none');
        reiniciarEstadoConsumoStock();
    });

    $('#modalActividadRapida').on('hidden.bs.modal', function () {
        $('#actividadId').val(null);
        form[0].reset();
        cantidadInput.prop('disabled', true);
        unidadMedidaText.text('-').addClass('text-muted');
        camposEspecificosContainer.empty();
        cicloSeleccionadoCultivoId = null;
        $('#observacionesContainer').addClass('d-none');
        reiniciarEstadoConsumoStock();

        // Limpiar estado de validación
        $('#fecha').removeClass('is-invalid');
        $('#IdLote').next('.select2-container').find('.select2-selection').removeClass('is-invalid');
        $('#tipoidActividad').next('.select2-container').find('.select2-selection').removeClass('is-invalid');
        $('#idCicloCultivo').removeClass('is-invalid');
        
        // Limpiar completamente el elemento info-cosecha para evitar datos residuales
        $('#info-cosecha').text('');
        
        // Resetear botón guardar a estado deshabilitado
        $('#btnGuardarLabor').prop('disabled', true);

        if (tipoActividadSelect.hasClass('select2-hidden-accessible')) {
            tipoActividadSelect.select2('destroy');
        }
        if (loteSelect.hasClass('select2-hidden-accessible')) {
            loteSelect.select2('destroy');
        }
        $('#fecha').val(new Date().toISOString().slice(0, 10));
    });

    // Guardar actividad
    function guardarActividad() {
        var tipoActividadNombre = tipoActividadSelect.find('option:selected').data('tipo-actividad');
        var idTipoActividadNombre = tipoActividadSelect.find('option:selected').data('id-tipo-actividad');
        var dataEspecifica = obtenerDatosEspecificos(idTipoActividadNombre);

        var actividadId = $('#actividadId').val();
        var esEdicion = actividadId && actividadId > 0;
        const loteId = parseInt(loteSelect.val());
        const loteArray = [loteId];
        var idCiclo = parseInt($('#idCicloCultivo').val());

        var data = {
            fecha: $('#fecha').val(),
            lotesIds: loteArray,
            tipoidActividad: idTipoActividadNombre,
            observacion: $('#observacion').val(),
            tipoActividad: tipoActividadNombre,
            datosEspecificos: dataEspecifica,
            idLabor: esEdicion ? parseInt(actividadId) : null,
            idLote: esEdicion ? parseInt($('#IdLote').val()[0]) : null,
            idCicloCultivo: idCiclo > 0 ? idCiclo : null
        };

        var submitBtn = form.find('button[type="submit"]');
        var originalText = submitBtn.html();
        submitBtn.html('<i class="ph ph-hourglass me-1"></i>' + (esEdicion ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);
        var url = esEdicion ? '/Actividad/EditarLabor' : '/Actividad/CrearLabor';
        var mensajeExito = esEdicion ? 'Actividad actualizada correctamente' : 'Actividad creada correctamente';

        $.ajax({
            url: url,
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(data),
            headers: {
                'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
            },
            success: function (result) {
                if (result.success) {
                    ocultarModalBootstrap('modalActividadRapida');
                    mostrarExito(mensajeExito);
                    setTimeout(function () { window.location.reload(); }, 500);
                } else {
                    mostrarError(result.message || (esEdicion ? 'Error al actualizar actividad' : 'Error al crear actividad'));
                    submitBtn.html(originalText).prop('disabled', false);
                }
            },
            error: function () {
                mostrarMensaje('Error al conectar con el servidor', 'error');
                submitBtn.html(originalText).prop('disabled', false);
            }
        });
    }

    // Obtener datos específicos según tipo de actividad
    function obtenerValorUnidadSelector(inputId) {
        var selector = $('#' + inputId).closest('.input-group').find('.unidad-selector');
        var val = selector.val();
        return val ? parseInt(val) : null;
    }

    function obtenerDatosEspecificos(tipoActividadNombre) {
        var datos = {};
        var consumo = construirConsumoStock(
            obtenerProductoStockSeleccionado(),
            obtenerCantidadStockIngresada(),
            obtenerDepositoStockSeleccionado()
        );
        switch (tipoActividadNombre) {
            case 2: // Siembra
                datos = {
                    Superficie: parseFloat($('#superficieHa').val()) || null,
                    IdUnidadSuperficie: obtenerValorUnidadSelector('superficieHa'),
                    Densidad: parseFloat($('#densidadSemillaKgHa').val()) || null,
                    IdUnidadDensidad: obtenerValorUnidadSelector('densidadSemillaKgHa'),
                    Costo: parseFloat($('#costoSiembra').val()) || 0,
                    IdCultivo: parseInt($('#idCultivo').val()),
                    IdMetodoSiembra: parseInt($('#idMetodoSiembra').val()),
                    EsDolar: $('#switchMonedaCostoSiembra').is(':checked'),
                    IdProductoStock: consumo.IdProductoStock,
                    CantidadProductoStock: consumo.CantidadProductoStock,
                    IdDepositoStock: consumo.IdDepositoStock
                };
                break;
            case 5: // Riego
                datos = {
                    HorasRiego: parseFloat($('#horasRiego').val()) || 0,
                    VolumenAgua: parseFloat($('#volumenAguaM3').val()) || null,
                    IdUnidadVolumenAgua: obtenerValorUnidadSelector('volumenAguaM3'),
                    IdMetodoRiego: parseInt($('#idMetodoRiego').val()),
                    IdFuenteAgua: $('#idFuenteAgua').val() ? parseInt($('#idFuenteAgua').val()) : null,
                    Costo: parseFloat($('#costoRiegoTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoRiego').is(':checked')
                };
                break;
            case 4: // Fertilizado
                datos = {
                    Cantidad: parseFloat($('#cantidadKgHa').val()) || null,
                    IdUnidadCantidad: obtenerValorUnidadSelector('cantidadKgHa'),
                    Dosis: parseFloat($('#dosisKgHa').val()) || null,
                    IdUnidadDosis: obtenerValorUnidadSelector('dosisKgHa'),
                    Costo: parseFloat($('#costoFertilizado').val()) || 0,
                    IdNutriente: parseInt($('#idNutriente').val()),
                    IdTipoFertilizante: parseInt($('#idTipoFertilizante').val()),
                    IdMetodoAplicacion: parseInt($('#idMetodoAplicacion').val()),
                    EsDolar: $('#switchMonedaCostoFertilizacion').is(':checked'),
                    IdProductoStock: consumo.IdProductoStock,
                    CantidadProductoStock: consumo.CantidadProductoStock,
                    IdDepositoStock: consumo.IdDepositoStock
                };
                break;
            case 3: // Pulverizacion
                datos = {
                    Volumen: parseFloat($('#volumenLitrosHa').val()) || null,
                    IdUnidadVolumen: obtenerValorUnidadSelector('volumenLitrosHa'),
                    Dosis: parseFloat($('#dosisPulverizacion').val()) || null,
                    IdUnidadDosis: obtenerValorUnidadSelector('dosisPulverizacion'),
                    CondicionesClimaticas: $('#condicionesClimaticas').val() || '',
                    IdProductoAgroquimico: parseInt($('#idProductoAgroquimico').val()),
                    Costo: parseFloat($('#costoPulverizacionTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoPulverizacion').is(':checked'),
                    IdProductoStock: consumo.IdProductoStock,
                    CantidadProductoStock: consumo.CantidadProductoStock,
                    IdDepositoStock: consumo.IdDepositoStock
                };
                break;
            case 6: // Monitoreo
                datos = {
                    IdTipoMonitoreo: parseInt($('#idTipoMonitoreo').val()),
                    IdMonitoreo: parseInt($('#idMonitoreo').val()),
                    IdEstadoFenologico: $('#idEstadoFenologico').val() ? parseInt($('#idEstadoFenologico').val()) : null,
                    Costo: parseFloat($('#costoMonitoreoTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoMonitoreo').is(':checked')
                };
                break;
            case 1: // AnalisisSuelo
                datos = {
                    ProfundidadCm: $('#profundidadCm').val() ? parseFloat($('#profundidadCm').val()) : null,
                    PH: $('#ph').val() ? parseFloat($('#ph').val()) : null,
                    MateriaOrganica: $('#materiaOrganica').val() ? parseFloat($('#materiaOrganica').val()) : null,
                    Nitrogeno: $('#nitrogeno').val() ? parseFloat($('#nitrogeno').val()) : null,
                    Fosforo: $('#fosforo').val() ? parseFloat($('#fosforo').val()) : null,
                    Potasio: $('#potasio').val() ? parseFloat($('#potasio').val()) : null,
                    ConductividadElectrica: $('#conductividadElectrica').val() ? parseFloat($('#conductividadElectrica').val()) : null,
                    CIC: $('#cic').val() ? parseFloat($('#cic').val()) : null,
                    Textura: $('#textura').val() || '',
                    IdLaboratorio: $('#idLaboratorio').val() ? parseInt($('#idLaboratorio').val()) : null,
                    Costo: parseFloat($('#costoAnalisisSueloTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoAnalisisSuelo').is(':checked')
                };
                break;
            case 7: // Cosecha
                datos = {
                    Rendimiento: parseFloat($('#rendimientoTonHa').val()) || null,
                    IdUnidadRendimiento: obtenerValorUnidadSelector('rendimientoTonHa'),
                    HumedadGrano: parseFloat($('#humedadGrano').val()) || 0,
                    SuperficieCosechada: parseFloat($('#superficieCosechadaHa').val()) || null,
                    IdUnidadSuperficieCosechada: obtenerValorUnidadSelector('superficieCosechadaHa'),
                    IdCultivo: parseInt($('#idCultivoCosecha').val()),
                    Costo: parseFloat($('#costoCosechaTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoCosecha').is(':checked')
                };
                break;
            case 8: // OtraLabor
                datos = {
                    Costo: parseFloat($('#costoOtraLaborTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoOtraLabor').is(':checked')
                };
                break;
            case 9: // Acopio
                datos = {
                    TipoAcopio: parseInt($('#tipoAcopio').val()) || 1,
                    Codigo: $('#codigoAcopio').val() || '',
                    FechaIngreso: $('#fechaIngresoAcopio').val() || null,
                    IdCultivo: parseInt($('#idCultivoAcopio').val()) || 0,
                    CantidadActualTn: parseFloat($('#cantidadActualTn').val()) || null,
                    CapacidadTotalTn: parseFloat($('#capacidadTotalTn').val()) || null,
                    HumedadGrano: parseFloat($('#humedadGrano').val()) || null,
                    Estado: $('#estadoAcopio').val() || '',
                    Ubicacion: $('#ubicacionAcopio').val() || '',
                    Longitud: parseFloat($('#longitudAcopio').val()) || null,
                    Diametro: parseFloat($('#diametroAcopio').val()) || null,
                    FechaEmbolsado: $('#fechaEmbolsadoAcopio').val() || null,
                    TipoSilo: $('#tipoSiloAcopio').val() || '',
                    Aireacion: $('#aireacionAcopio').is(':checked'),
                    TemperaturaGrano: parseFloat($('#temperaturaGranoAcopio').val()) || null,
                    Empresa: $('#empresaAcopio').val() || '',
                    NumeroContrato: $('#numeroContratoAcopio').val() || '',
                    TarifaAlmacenaje: parseFloat($('#tarifaAlmacenajeAcopio').val()) || null,
                    Costo: parseFloat($('#costoAcopioTotal').val()) || 0,
                    EsDolar: $('#switchMonedaCostoAcopio').is(':checked')
                };
                break;
        }
        return datos;
    }

    function mostrarMensaje(mensaje, tipo) {
        if (typeof toastr !== 'undefined') {
            var texto = escapeHtml(mensaje);
            if (tipo === 'success') {
                toastr.success(texto);
            } else {
                toastr.error(texto);
            }
        } else {
            alert(mensaje);
        }
    }

    // CÓDIGO EXISTENTE PARA GASTOS
    $('#btnGasto').on('click', function () {
        mostrarModalBootstrap('modalGasto');
        $('#modalGastoLabel').html('<i class="ph ph-receipt me-2"></i>Crear Gasto');
        $('#btnGuardarLabor').html('<i class="ph ph-check-circle me-1"></i>Guardar');
        cargarSwitchMoneda("switchMonedaCostoGasto", "labelMonedaCostoGasto");
    });

    $('#formGasto').on('submit', function (e) {
        e.preventDefault();
        var gastoId = $('#gastoId').val();
        var esEdicion = gastoId && gastoId > 0;
        var data = {
            id: esEdicion ? parseInt(gastoId) : 0,
            tipoGasto: parseInt($('#tipoGasto').val()),
            fecha: $('#fechaGasto').val(),
            observacion: $('#observacionesGasto').val(),
            costo: parseFloat($('#costoGasto').val()) || 0,
            esDolar: $('#switchMonedaCostoGasto').is(':checked')
        };
        $('#gastoId').val(null);
        var submitBtn = $('#formGasto').find('button[type="submit"]');
        var originalText = submitBtn.html();
        submitBtn.html('<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>' + (esEdicion ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);
        var url = esEdicion ? '/Gasto/Update' : '/Gasto/Create';
        var mensajeExito = esEdicion ? 'Gasto actualizado correctamente' : 'Gasto creado correctamente';
        $.ajax({
            url: url,
            type: esEdicion ? 'PUT' : 'POST',
            contentType: 'application/json',
            data: JSON.stringify(data),
            headers: { 'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val() },
            success: function (result) {
                if (result.success) {
                    mostrarMensaje(mensajeExito, 'success');
                    ocultarModalBootstrap('modalGasto');
                    setTimeout(function () { window.location.reload(); }, 500);
                } else {
                    mostrarMensaje(result.message || 'Error al guardar gasto', 'error');
                }
            },
            error: function () { mostrarMensaje('Error al conectar con el servidor', 'error'); },
            complete: function () { submitBtn.html(originalText).prop('disabled', false); }
        });
    });

    $('#modalGasto').on('hidden.bs.modal', function () { $('#formGasto')[0].reset(); });

    // --- GESTIÓN DE CICLOS ---

    // Botón: Nuevo ciclo inline (sin modal)
    $('#btnNuevoCiclo').on('click', function () {
        var loteId = parseInt($('#IdLote').val());
        if (!loteId) {
            mostrarMensaje('Debe seleccionar un lote primero', 'error');
            return;
        }
        // Ocultar el botón + y mostrar el inline
        $(this).hide();
        $('#nuevoCicloInline').removeClass('d-none');
        // Cargar cultivos en el select inline si no tiene opciones
        var $selectCultivo = $('#nuevoCicloIdCultivo');
        if ($selectCultivo.find('option').length <= 1) {
            cargarCultivos();
        }
    });

    // Cargar variedades cuando cambia el cultivo en el inline
    
    
    // Botón: Guardar ciclo inline
    $('#btnGuardarNuevoCicloInline').on('click', function () {
        var loteId = parseInt($('#IdLote').val());
        var cultivoId = parseInt($('#nuevoCicloIdCultivo').val());
        if (!cultivoId) {
            mostrarMensaje('Debe seleccionar un cultivo', 'error');
            return;
        }
        var data = {
            idLote: loteId,
            idCultivo: cultivoId,
            epoca: $('#nuevoCicloEpoca').val() ? parseInt($('#nuevoCicloEpoca').val()) : null
        };

        var btn = $(this);
        var originalText = btn.html();
        btn.html('<span class="spinner-border spinner-border-sm me-1"></span>Creando...').prop('disabled', true);

        $.ajax({
            url: '/CicloCultivo/Crear',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(data),
            headers: { 'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val() },
            success: function (result) {
                if (result.success && result.object) {
                    mostrarMensaje('Ciclo creado correctamente', 'success');
                    // Restaurar botón
                    btn.html(originalText).prop('disabled', false);
                    // Ocultar inline y mostrar botón +
                    $('#nuevoCicloInline').addClass('d-none');
                    $('#btnNuevoCiclo').show();
                    // Recargar ciclos y seleccionar el nuevo
                    cargarCiclosPorLote(loteId, result.object.id);
                } else {
                    mostrarError(result.message || 'Error al crear ciclo');
                    btn.html(originalText).prop('disabled', false);
                }
            },
            error: function () {
                mostrarError('Error al conectar con el servidor');
                btn.html(originalText).prop('disabled', false);
            }
        });
    });

    // Botón: Cerrar ciclo
    $('#btnCerrarCiclo').on('click', function () {
        var cicloId = parseInt($('#idCicloCultivo').val());
        if (!cicloId) {
            mostrarMensaje('Debe seleccionar un ciclo activo para cerrar', 'error');
            return;
        }
        mostrarConfirmacion('¿Está seguro de cerrar este ciclo de cultivo?', 'Cerrar Ciclo')
            .then(function (result) {
                if (result.isConfirmed) {
                    cerrarCiclo(cicloId);
                }
            });
    });

    // Evento: cambio en el selector de ciclo
    $('#idCicloCultivo').on('change', function () {
        var selectedOption = $(this).find('option:selected');
        var idCultivo = parseInt(selectedOption.data('id-cultivo'));
        var esActivo = selectedOption.data('activo') === true || selectedOption.data('activo') === 'true';
        var tieneCicloValido = $(this).val() && $(this).val() !== '';

        cicloSeleccionadoCultivoId = idCultivo > 0 ? idCultivo : null;

        // Actualizar badge de ciclo activo
        if (esActivo && idCultivo > 0) {
            $('#cicloActivoBadge').removeClass('d-none');
        } else {
            $('#cicloActivoBadge').addClass('d-none');
        }

        // Actualizar botones
        actualizarBotonesCiclo(tieneCicloValido);

        // Si no hay ciclo seleccionado, deshabilitar selector de labor
        if (!tieneCicloValido) {
            $('#tipoidActividad').prop('disabled', true);
        } else if ($('#IdLote').val()) {
            // Si hay ciclo y hay lote, habilitar labor
            $('#tipoidActividad').prop('disabled', false);
        }

        // Si hay un template visible de Siembra o Cosecha, actualizar el cultivo
        var tipoActividadNombre = tipoActividadSelect.find('option:selected').data('tipo-actividad');
        if (tipoActividadNombre && cicloSeleccionadoCultivoId) {
            if (tipoActividadNombre === 'Siembra') {
                var $cultivoSelect = $('#idCultivo');
                if ($cultivoSelect.length && !$cultivoSelect.prop('disabled')) {
                    $cultivoSelect.val(cicloSeleccionadoCultivoId).trigger('change');
                    $cultivoSelect.prop('disabled', true);
                    // Mostrar hint
                    if ($('#hintCultivoCiclo').length === 0) {
                        $('<small id="hintCultivoCiclo" class="text-success d-block mt-1">' +
                            '<i class="ph ph-seedling me-1"></i>Cultivo del ciclo activo</small>')
                            .insertAfter($cultivoSelect.closest('.mb-3'));
                    }
                }
            } else if (tipoActividadNombre === 'Cosecha') {
                var $cultivoCosechaSelect = $('#idCultivoCosecha');
                if ($cultivoCosechaSelect.length) {
                    $cultivoCosechaSelect.val(cicloSeleccionadoCultivoId).trigger('change');
                }
            } else if (tipoActividadNombre === 'Acopio') {
                var $cultivoAcopioSelect = $('#idCultivoAcopio');
                if ($cultivoAcopioSelect.length && !$cultivoAcopioSelect.prop('disabled')) {
                    $cultivoAcopioSelect.val(cicloSeleccionadoCultivoId).trigger('change');
                    $cultivoAcopioSelect.prop('disabled', true);
                    // Mostrar hint
                    if ($('#hintCultivoCicloAcopio').length === 0) {
                        $('<small id="hintCultivoCicloAcopio" class="text-success d-block mt-1">' +
                            '<i class="ph ph-seedling me-1"></i>Cultivo del ciclo activo</small>')
                            .insertAfter($cultivoAcopioSelect.closest('.mb-3'));
                    }
                }
            } else if (tipoActividadNombre === 'Monitoreo') {
                cargarEstadosFenologicos();
            }
        }
    });
});

// Función para actualizar botones de ciclo según estado
function actualizarBotonesCiclo(hayCicloSeleccionado) {
    if (hayCicloSeleccionado) {
        $('#btnNuevoCiclo').hide();
        $('#btnCerrarCiclo').prop('disabled', false);
    } else {
        $('#btnNuevoCiclo').show();
        $('#btnCerrarCiclo').prop('disabled', true);
    }
}

// FUNCIONES PARA GESTIÓN DE CICLOS DE CULTIVO
function cargarCiclosPorLote(idLote, seleccionarId) {
    // Quitar spinner de carga si existe (por si se llama múltiples veces)
    $('#cicloLoadingSpinner').remove();

    $.ajax({
        url: '/CicloCultivo/GetByLote?idLote=' + idLote,
        type: 'GET',
        success: function (result) {
            var select = $('#idCicloCultivo');
            // Quitar spinner de carga
            $('#cicloLoadingSpinner').remove();
            select.empty();
            select.append($('<option>', { value: '', text: 'Seleccione un ciclo...' }));

            var tieneActivo = false;

            if (result.success && result.listObject && result.listObject.length > 0) {
                $.each(result.listObject, function (i, ciclo) {
                    var label = ciclo.cultivoConEpoca;
                    if (ciclo.estaActivo) {
                        label += ' [Activo]';
                        tieneActivo = true;
                    } else {
                        label += ' [Finalizado]';
                    }
                    select.append($('<option>', {
                        value: ciclo.id,
                        text: label,
                        'data-activo': ciclo.estaActivo,
                        'data-id-cultivo': ciclo.idCultivo || 0,
                        disabled: !ciclo.estaActivo
                    }));
                });
            } else {
                select.append($('<option>', {
                    value: '',
                    text: 'Sin ciclos - Use + para crear',
                    disabled: true
                }));
            }

            // Si hay un ID para seleccionar, seleccionarlo
            if (seleccionarId) {
                select.val(seleccionarId).trigger('change');
            } else if (tieneActivo) {
                // Seleccionar el primer ciclo activo
                var optionActivo = select.find('option[data-activo="true"]').first();
                if (optionActivo.length) {
                    select.val(optionActivo.val()).trigger('change');
                } else {
                    select.val('').trigger('change');
                }
            } else {
                select.val('').trigger('change');
            }

            // Actualizar botones según si hay ciclo seleccionado/activo
            var selectedVal = select.val();
            actualizarBotonesCiclo(selectedVal && selectedVal !== '');
        },
        error: function () {
            // Quitar spinner de carga en caso de error
            $('#cicloLoadingSpinner').remove();
            var select = $('#idCicloCultivo');
            select.empty().append($('<option>', {
                value: '',
                text: 'Error al cargar - Seleccione un ciclo...'
            }));
            mostrarMensaje('Error al cargar ciclos de cultivo', 'error');
        }
    });
}

function cerrarCiclo(idCicloCultivo) {
    var data = { idCicloCultivo: idCicloCultivo };
    $.ajax({
        url: '/CicloCultivo/Cerrar',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify(data),
        headers: { 'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val() },
        success: function (result) {
            if (result.success) {
                mostrarMensaje('Ciclo cerrado correctamente', 'success');
                var loteId = parseInt($('#IdLote').val());
                if (loteId) {
                    cargarCiclosPorLote(loteId);
                }
            } else {
                mostrarError(result.message || 'Error al cerrar ciclo');
            }
        },
        error: function () {
            mostrarError('Error al conectar con el servidor');
        }
    });
}

// CÓDIGO EXISTENTE PARA CLIMA (sin cambios)
// Nombre propio para no pisar cargarCamposParaClima() de registroClima.js
function cargarCamposParaClimaActividadRapida() {
    $.ajax({
        url: '/Campo/GetAll',
        type: 'GET',
        success: function (result) {
            if (result.success) {
                var select = $('#campoClima');
                select.empty().append('<option value="" selected disabled>Seleccione un campo...</option>');
                $.each(result.listObject, function (index, lote) {
                    select.append($('<option>', {
                        value: lote.id,
                        text: lote.nombre
                    }));
                });
            } else {
                mostrarMensaje('Error al cargar los campos', 'error');
            }
        },
        error: function (error) {
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}

$('#btnClima').on('click', function () {
    cargarCamposParaClimaActividadRapida();
    mostrarModalBootstrap('modalClima');
    $('#modalClimaLabel').html('<i class="ph ph-cloud-rain me-2"></i>Crear Registro de Clima');
    $('#btnGuardarClima').html('<i class="ph ph-check-circle me-1"></i>Guardar');
});

$('#tipoClima').on('change', function () {
    var tipo = $(this).val();
    if (tipo == "1") {
        $('#milimetros').val('').prop('disabled', true);
    } else {
        $('#milimetros').prop('disabled', false);
    }
});

$('#formClima').on('submit', function (e) {
    e.preventDefault();
    if (!$('#campoClima').val()) {
        $('#campoClima').addClass('is-invalid');
        return;
    } else {
        $('#campoClima').removeClass('is-invalid');
    }
    var tipo = $('#tipoClima').val();
    var milimetros = parseFloat($('#milimetros').val());
    if (tipo == "0" && (isNaN(milimetros) || milimetros <= 0)) {
        e.preventDefault();
        $('#milimetros').addClass('is-invalid');
        return;
    } else {
        $('#milimetros').removeClass('is-invalid');
    }
    var registroClimaId = $('#registroClimaId').val();
    var esEdicion = registroClimaId && registroClimaId > 0;
    var data = {
        IdCampo: parseInt($('#campoClima').val()),
        TipoClima: parseInt($('#tipoClima').val()),
        Milimetros: $('#milimetros').val() ? parseFloat($('#milimetros').val()) : 0,
        Fecha: $('#fechaClima').val(),
        Observaciones: $('#observacionesClima').val(),
        id: esEdicion ? parseInt(registroClimaId) : 0,
    };
    var submitBtn = $('#formClima').find('button[type="submit"]');
    var originalText = submitBtn.html();
    submitBtn.html('<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>' + (esEdicion ? 'Actualizando...' : 'Guardando...')).prop('disabled', true);
    var url = esEdicion ? '/RegistroClima/Update' : '/RegistroClima/Create';
    var mensajeExito = esEdicion ? 'Registro de Clima actualizado correctamente' : 'Registro de Clima creado correctamente';
    $.ajax({
        url: url,
        type: esEdicion ? 'PUT' : 'POST',
        contentType: 'application/json',
        data: JSON.stringify(data),
        headers: { 'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val() },
        success: function (result) {
            if (result.success) {
                mostrarMensaje(mensajeExito, 'success');
                ocultarModalBootstrap('modalClima');
                setTimeout(function () { window.location.reload(); }, 500);
            } else {
                mostrarMensaje(result.message || 'Error al guardar el registro de clima', 'error');
            }
        },
        error: function () { mostrarMensaje('Error al conectar con el servidor', 'error'); },
        complete: function () { submitBtn.html(originalText).prop('disabled', false); }
    });
});

$('#modalClima').on('hidden.bs.modal', function () {
    $('#formClima')[0].reset();
    $('#campoClima').removeClass('is-invalid');
});

// FUNCIONES PARA ACOPIO
function inicializarTipoAcopio() {
    $('#tipoAcopio').on('change', function () {
        var valor = parseInt($(this).val());
        // Ocultar todas las secciones específicas
        $('.acopio-seccion').hide();
        // Mostrar la sección correspondiente
        if (valor === 1) { // Silo Bolsa
            $('#seccionSiloBolsa').show();
        } else if (valor === 2) { // Silo
            $('#seccionSilo').show();
        } else if (valor === 3) { // Planta Externa
            $('#seccionPlantaExterna').show();
        }
        // Para 'Otro' (99), no mostrar ninguna sección específica
    });

    // Auto-calcular Capacidad Total (Tn) y Cantidad Actual (Tn)
    // desde las dimensiones de Silo Bolsa (Longitud y Diámetro)
    function calcularCapacidadSiloBolsa() {
        var tipo = parseInt($('#tipoAcopio').val());
        if (tipo !== 1) return; // Solo para Silo Bolsa

        var longitud = parseFloat($('#longitudAcopio').val());
        var diametro = parseFloat($('#diametroAcopio').val());

        if (longitud > 0 && diametro > 0) {
            // Fórmula: Volumen = π * (diam/2)² * longitud
            // Densidad de grano aprox: 0.75 Tn/m³
            var radio = diametro / 2;
            var capacidadEstimada = Math.PI * Math.pow(radio, 2) * longitud * 0.75;
            capacidadEstimada = Math.round(capacidadEstimada * 100) / 100; // 2 decimales

            $('#capacidadTotalTn').val(capacidadEstimada);
            // Auto-cargar también Cantidad Actual con el mismo valor (asume lleno)
            if (!$('#cantidadActualTn').val() || parseFloat($('#cantidadActualTn').val()) <= 0) {
                $('#cantidadActualTn').val(capacidadEstimada);
            }
        }
    }

    // Vincular eventos a los campos de dimensión
    $('#longitudAcopio, #diametroAcopio').on('input', function () {
        calcularCapacidadSiloBolsa();
    });
}

function cargarCultivosAcopio() {
    $.ajax({
        url: '/Cultivo/GetAll',
        type: 'GET',
        success: function (result) {
            var select = $('#idCultivoAcopio');
            select.empty();
            select.append($('<option>', { value: '', text: 'Seleccionar cultivo...' }));
            if (result.success && result.listObject && result.listObject.length > 0) {
                $.each(result.listObject, function (i, cultivo) {
                    select.append($('<option>', {
                        value: cultivo.id,
                        text: cultivo.nombre
                    }));
                });
            }
        },
        error: function () {
            console.error('Error al cargar cultivos para Acopio');
        }
    });
}

