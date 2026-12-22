$(document).ready(function() {

        cargarActividadesRecientes();

        // Manejar filtros
        $('[data-filter]').on('click', function() {
            var filtro = $(this).data('filter');

            // Actualizar botones activos
            $('[data-filter]').removeClass('active');
            $(this).addClass('active');

            // Aplicar filtro
            aplicarFiltro(filtro);
        });

        function cargarActividadesRecientes() {
            $.ajax({
                url: '/Actividad/GetRecent',
                type: 'GET',
                success: function(result) {
                    $('#loadingActividades').hide();

                    if (result.success && result.listObject.length > 0) {
                        mostrarActividades(result.listObject);
                        $('#listaActividades').show();
                        inicializarPopovers();
                    } else {
                        $('#sinActividades').show();
                    }
                },
                error: function(error) {
                    console.error('Error al cargar actividades:', error);
                    $('#loadingActividades').hide();
                    $('#sinActividades').show();
                    $('#sinActividades').html('<p class="text-danger">Error al cargar actividades</p>');
                }
            });
        }

        function mostrarActividades(actividades) {
            var lista = $('#listaActividades');
            lista.empty();

            actividades.forEach(function(actividad) {
                var item = crearItemActividad(actividad);
                lista.append(item);
            });
        }

            function crearItemActividad(actividad) {
        var $item = $('<div>', {
            class: 'list-group-item px-0 actividad-reciente-item',
            'data-filter': actividad.filtroTiempo || ''
        });

        var $row = $('<div>', {
            class: 'd-flex align-items-start ms-2 me-2'
        });

        var $iconContainer = $('<div>', {
            class: 'actividad-icono me-2 flex-shrink-0'
        });

        var icono = iconoPhSeguro(actividad.iconoTipoActividad, 'ph-activity');
        var colorIcono = colorHexSeguro(actividad.iconoColorTipoActividad, '#6c757d');

        $iconContainer.append($('<i>', {
            class: 'ph ' + icono
        }).css('color', colorIcono));

        var $contenido = $('<div>', {
            class: 'actividad-contenido flex-grow-1'
        });

        var $linea = $('<div>', {
            class: 'd-flex align-items-baseline'
        });

        var $texto = $('<div>', {
            class: 'actividad-texto fw-semibold me-2'
        });

        $texto.append($('<strong>', {
            class: 'text-dark',
            text: actividad.tipoActividad || 'Actividad'
        }));

        var textoDetalle;
        if (actividad.detalle) {
            textoDetalle = actividad.detalle +
                (actividad.observacion ? '\n\nObservacion: ' + actividad.observacion : '');
        } else if (actividad.observacion) {
            textoDetalle = 'Observacion: ' + actividad.observacion;
        } else {
            textoDetalle = 'Sin detalle disponible';
        }

        var $insumo = $('<div>', {
            class: 'actividad-insumo text-muted small'
        });

        $insumo.append($('<i>', {
            class: 'ph ph-eye ms-1',
            role: 'button',
            tabindex: 0,
            'data-bs-toggle': 'popover',
            'data-bs-trigger': 'focus',
            title: 'Detalle de la labor'
        }).attr('data-bs-content', textoDetalle));

        $linea.append($texto, $insumo);

        var $meta = $('<div>', {
            class: 'actividad-meta d-flex align-items-center'
        });

        $meta.append($('<span>', {
            class: 'text-primary',
            text: actividad.responsable || 'Sin responsable'
        }));
        $meta.append($('<span>', {
            class: 'text-muted mx-1',
            text: '•'
        }));
        $meta.append($('<span>', {
            text: actividad.lote || 'Sin lote'
        }));

        var $fecha = $('<div>', {
            class: 'actividad-fecha flex-shrink-0 small ms-2',
            text: actividad.fechaRelativa || ''
        });

        $contenido.append($linea, $meta);
        $row.append($iconContainer, $contenido, $fecha);
        $item.append($row);

        return $item;
    }


    function inicializarPopovers() {
        // Destruye popovers previos (si hay contenido dinámico)
        // $('[data-bs-toggle="popover"]').popover('dispose');

        // Inicializa todos los popovers nuevamente
        const popoverTriggerList = document.querySelectorAll('[data-bs-toggle="popover"]');
        [...popoverTriggerList].map(el => new bootstrap.Popover(el));
    }

    function aplicarFiltro(filtro) {
        $('.actividad-reciente-item').each(function() {
            var item = $(this);
            var itemFiltro = item.data('filter');

            switch(filtro) {
                case 'all':
                    item.show();
                    break;
                case 'today':
                    item.toggle(itemFiltro === 'today');
                    break;
                case 'week':
                    item.toggle(itemFiltro === 'today' || itemFiltro === 'week');
                    break;
                default:
                    item.show();
            }
        });
    }

        // Recargar actividades cada 2 minutos
        setInterval(function() {
            cargarActividadesRecientes();
        }, 120000);
    });
