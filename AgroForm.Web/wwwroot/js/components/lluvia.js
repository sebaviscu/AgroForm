// Variables globales
    let lluviaChart;
    let periodoActual = 6;
    let campoActual = 0;

    $(document).ready(function() {
        inicializarGrafico();
        cargarDatosLluvia();

        // Eventos de filtro
        $('.periodo-filter').on('click', function(e) {
            e.preventDefault();
            periodoActual = $(this).data('period');
            $('.periodo-filter').removeClass('active');
            $(this).addClass('active');
            cargarDatosLluvia();
        });

        $(document).on('click', '.filtro-campo', function(e) {
            e.preventDefault();
            campoActual = $(this).data('campo-id');
            $('#filtroCampoText').text($(this).text());
            cargarDatosLluvia();
        });
    });

    function inicializarGrafico() {
        var options = {
            series: [],
            chart: {
                type: 'bar',
                height: 300,
                toolbar: {
                    show: true,
                    tools: {
                        download: true,
                        selection: false,
                        zoom: false,
                        zoomin: false,
                        zoomout: false,
                        pan: false,
                        reset: false
                    }
                }
            },
            plotOptions: {
                bar: {
                    horizontal: false,
                    columnWidth: '70%',
                    borderRadius: 4
                }
            },
            dataLabels: {
                enabled: true,
                formatter: function(val, opts) {
                    if (val === 0) return '';
                    var seriesName = opts.w.config.series[opts.seriesIndex].name;
                    if (seriesName.includes('Granizo')) {
                        return val /* + ' evento' + (val !== 1 ? 's' : '') */;
                    } else {
                        return val + ' mm';
                    }
                },
                offsetY: -20,
                style: {
                    fontSize: '11px',
                    colors: ["#304758"]
                }
            },
            stroke: {
                show: true,
                width: 2,
                colors: ['transparent']
            },
            xaxis: {
                categories: [],
                labels: {
                    style: {
                        fontSize: '12px'
                    }
                }
            },
            yaxis: [
                {
                    seriesName: 'Lluvia',
                    title: {
                        text: 'Milímetros (mm)'
                    },
                    labels: {
                        formatter: function(val) {
                            return val.toFixed(0) + ' mm';
                        }
                    },
                    min: 0
                },
                {
                    seriesName: 'Granizo',
                    opposite: true,
                    title: {
                        text: 'Eventos de Granizo'
                    },
                    labels: {
                        formatter: function(val) {
                            return val.toFixed(0);
                        }
                    },
                    min: 0,
                    max: 10, // Límite máximo para que no se vea tan grande
                    tickAmount: 5 // Máximo 5 marcas en el eje
                }
            ],
            fill: {
                opacity: 1
            },
            tooltip: {
                shared: true,
                intersect: false,
                y: {
                    formatter: function(val, opts) {
                        var seriesName = opts.w.config.series[opts.seriesIndex].name;
                        if (seriesName.includes('Granizo')) {
                            return val + ' evento' + (val !== 1 ? 's' : '');
                        } else {
                            return val + ' mm';
                        }
                    }
                }
            },
            colors: ['#0dcaf0', '#90979e'], // Azul para lluvia, GRIS para granizo
            legend: {
                position: 'top',
                horizontalAlign: 'center'
            }
        };

        lluviaChart = new ApexCharts(document.querySelector("#lluviaChart"), options);
        lluviaChart.render();
    }

        function cargarDatosLluvia() {
        $.ajax({
            url: '/RegistroClima/GetDatosLluvia',
            type: 'GET',
            data: {
                meses: periodoActual,
                campoId: campoActual
            },
            success: function(result) {
                    $('#loadingClima').hide();
                if (result.success && result.data) {
                    actualizarGrafico(result.data);
                    actualizarEstadisticas(result.data, result.comparacionHistorica);
                }
            },
            error: function(error) {
                    $('#loadingClima').hide();
                console.error('Error al cargar datos de lluvia:', error);
            }
        });
    }

    function actualizarGrafico(datos) {
        var categorias = datos.map(item => item.mes);
        var seriesLluvia = datos.map(item => item.totalLluvia);
        var seriesGranizo = datos.map(item => item.cantidadGranizo);

        lluviaChart.updateOptions({
            xaxis: {
                categories: categorias
            }
        });

        lluviaChart.updateSeries([
            {
                name: 'Lluvia (mm)',
                data: seriesLluvia
            },
            {
                name: 'Eventos de Granizo',
                data: seriesGranizo
            }
        ]);
    }

    function actualizarEstadisticas(datos, comparacionHistorica) {
        var totalLluvia = datos.reduce((sum, item) => sum + item.totalLluvia, 0);
        var totalEventosGranizo = datos.reduce((sum, item) => sum + item.cantidadGranizo, 0);
        var promedioMensual = totalLluvia / datos.length;

        $('#totalLluvia').text(totalLluvia.toFixed(1) + ' mm');
        $('#totalGranizo').text(totalEventosGranizo);
        $('#promedioMensual').text(promedioMensual.toFixed(1) + ' mm');

        // Actualizar comparación histórica
        if (comparacionHistorica) {
            var variacion = comparacionHistorica.variacionPorcentaje;
            var tieneDatosHistoricos = comparacionHistorica.tieneDatosHistoricos;
            var $comparacionElement = $('#comparacionHistorica');
            
            // Quitar clases de color anteriores
            $comparacionElement.removeClass('text-success text-danger text-secondary');
            
            if (!tieneDatosHistoricos) {
                // No hay datos históricos
                $comparacionElement.addClass('text-secondary');
                $comparacionElement.text('Sin datos');
            } else if (variacion > 0) {
                $comparacionElement.addClass('text-success');
                $comparacionElement.text('+' + variacion.toFixed(1) + '%');
            } else if (variacion < 0) {
                $comparacionElement.addClass('text-danger');
                $comparacionElement.text(variacion.toFixed(1) + '%');
            } else {
                // Hay datos históricos pero la variación es cero
                $comparacionElement.addClass('text-secondary');
                $comparacionElement.text('0.0%');
            }
        }
    }
