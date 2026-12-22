let monedaActual = 'ARS';
    let datosGastosIndex = [];

    $(document).ready(function () {
        cargarDatosGastosIndex();
    });

    function cargarDatosGastosIndex() {
        $('#loadingTablaGastos').show();

        $.ajax({
            url: '/Gasto/GetGatosIndex',
            type: 'GET',
            dataType: 'json',
            success: function (response) {
                $('#loadingTablaGastos').hide();
                if (response.success) {
                    datosGastosIndex = response.listObject;

                    actualizarTablaResumen()
                }
            },
            error: function () {
                $('#loadingTablaGastos').hide();
                console.error('Error al cargar datos de gastos para índices');
            }
        });
    }
    function actualizarTablaResumen() {
        const tbody = $('#tbodyResumenGastos');
        tbody.empty();

        if (!datosGastosIndex || datosGastosIndex.length === 0) {
            tbody.append('<tr><td colspan="2" class="text-center text-muted">No hay datos</td></tr>');
            return;
        }

        const gastosAgrupados = {};

        datosGastosIndex.forEach(gasto => {
            const descripcion = gasto.descripcion || 'Sin descripción';
            const costo = monedaActual === 'ARS' ? (gasto.costoARS || 0) : (gasto.costoUSD || 0);

            if (!gastosAgrupados[descripcion]) {
                gastosAgrupados[descripcion] = 0;
            }
            gastosAgrupados[descripcion] += costo;
        });

        // Ordenar por monto descendente
        const gastosOrdenados = Object.entries(gastosAgrupados)
            .sort(([, a], [, b]) => b - a);

        // Agregar total general
        const totalGeneral = gastosOrdenados.reduce((sum, [, monto]) => sum + monto, 0);
        var totalGastos = formatearMoneda(totalGeneral, monedaActual);

        $("#txtGastos").text(totalGastos);

        // Llenar tabla
        gastosOrdenados.forEach(([descripcion, total]) => {
            const fila = $('<tr>');
            fila.append($('<td>', {
                class: 'small',
                text: descripcion
            }));
            fila.append($('<td>', {
                class: 'text-end fw-semibold small',
                text: formatearMoneda(total, monedaActual)
            }));
            tbody.append(fila);
        });

    }

    function formatearMoneda(monto, moneda) {
        if (!monto) return '0';

        const opciones = {
            minimumFractionDigits: 0,
            maximumFractionDigits: 0
        };

        const simbolo = moneda === 'ARS' ? '$' : 'US$';
        return simbolo + ' ' + monto.toLocaleString('es-AR', opciones);
    }

    function cambiarMoneda() {
        const selector = document.getElementById('selectorMoneda');
        monedaActual = selector.value;

        // Actualizar tabla principal
        document.querySelectorAll('.valor-ars').forEach(el => {
            el.style.display = monedaActual === 'ARS' ? 'inline' : 'none';
        });

        document.querySelectorAll('.valor-usd').forEach(el => {
            el.style.display = monedaActual === 'USD' ? 'inline' : 'none';
        });

        // Actualizar estadísticas y gráficos (usando datos de GetGatosIndex)
        actualizarTablaResumen();
    }
