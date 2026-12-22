$(document).ready(function() {

        cargarCamposYLotes();

        $(document).on('click', '.filtro-campo-actividad', function(e) {
            e.preventDefault();
            campoActual = $(this).data('campo-id');
            $('#filtroCampoActividadText').text($(this).text());

             filtrarPorCampo(campoActual);
        });


    });


    // Función para cargar campos, lotes y actividades
    function cargarCamposYLotes() {
        $.ajax({
            url: '/Campo/GetCamposConLotesYActividades',
            type: 'GET',
            success: function(result) {
                    $('#loadingCamposActividades').hide();
                if (result.success && result.listObject) {
                    renderizarCamposYLotes(result.listObject);
                    inicializarPopovers();
                } else {
                    $('#camposLotesList').html('<div class="alert alert-warning">No se pudieron cargar los datos</div>');
                }
            },
            error: function(xhr, status, error) {
                    $('#loadingCamposActividades').hide();
                console.error('Error cargando campos y lotes:', error);
                $('#camposLotesList').html('<div class="alert alert-danger">Error al cargar los datos</div>');
            }
        });
    }

    // Función para renderizar campos y lotes
    function renderizarCamposYLotes(campos) {
        var $tbody = $('#camposLotesBody');
        $tbody.empty();

        if (!campos || campos.length === 0) {
            $tbody.append('<tr><td colspan="2" class="text-center text-muted">No hay datos</td></tr>');
            return;
        }

        $.each(campos, function(index, campo) {
            var $campoElement = crearCampoElement(campo);
            $tbody.append($campoElement);
        });

    }

    // Función para crear elemento de campo
    function crearCampoElement(campo) {
        var $campoDiv = $('<div>', {
            class: 'campo-section mb-3',
            'data-campo-id': campo.id
        });

        var $header = $('<div>', {
            class: 'campo-header d-flex align-items-center pb-1 mb-2'
        });

        $header.append($('<h5>', {
            class: 'mb-0 fw-semibold'
        }).text(campo.nombre || ''));

        if (campo.ubicacion) {
            $header.append($('<small>', {
                class: 'text-muted ms-2'
            }).text(campo.ubicacion));
        }

        var $lotesList = $('<div>', {
            class: 'lotes-list'
        });

        if (campo.lotes && campo.lotes.length > 0) {
            $.each(campo.lotes, function(index, lote) {
                var $loteElement = crearLoteElement(lote);
                $lotesList.append($loteElement);
            });
        } else {
            $lotesList.append(
                $('<p>', {
                    class: 'text-muted text-center mb-0',
                    text: 'No hay lotes en este campo'
                })
            );
        }

        $campoDiv.append($header, $lotesList);
        return $campoDiv;
    }

    // Función para crear elemento de lote
    function crearLoteElement(lote) {
        var $loteDiv = $('<div>', {
            class: 'lote-item border rounded p-2 mb-2'
        });

        var $loteHeader = $('<div>', {
            class: 'd-flex justify-content-between align-items-center mb-2'
        });

        var $loteTitulo = $('<h6>', {
            class: 'mb-0'
        }).text(lote.nombre || '');

        if (lote.superficieHectareas) {
            $loteTitulo.append(' ', $('<small>', {
                class: 'text-muted'
            }).text('(' + lote.superficieHectareas + ' ha)'));
        }

        $loteHeader.append(
            $loteTitulo,
            $('<span>', {
                class: 'badge bg-info',
                text: (lote.actividades ? lote.actividades.length : 0) + ' actividades'
            })
        );

        $loteDiv.append($loteHeader);

        if (lote.actividades && lote.actividades.length > 0) {
            // Agrupar actividades por ciclo de cultivo
            var ciclosMap = {};
            $.each(lote.actividades, function (index, actividad) {
                var cicloId = actividad.idCicloCultivo || 0;
                if (!ciclosMap[cicloId]) {
                    ciclosMap[cicloId] = {
                        id: cicloId,
                        nombre: actividad.cicloCultivoNombre || 'Sin ciclo',
                        actividades: []
                    };
                }
                ciclosMap[cicloId].actividades.push(actividad);
            });

            // Ordenar ciclos alfabéticamente
            var ciclosOrdenados = Object.values(ciclosMap).sort(function (a, b) {
                return a.nombre.localeCompare(b.nombre) || a.id - b.id;
            });

            $.each(ciclosOrdenados, function (index, ciclo) {
                var isCerrado = ciclo.estaCerrado || false;
                var displayNombre = ciclo.nombre;

                var $cicloDiv = $('<div>', {
                    class: 'ciclo-group mb-2'
                });

                var $cicloHeader = $('<div>', {
                    class: 'ciclo-header d-flex align-items-center py-1 px-2 mb-1 rounded'
                });

                $cicloHeader.append($('<small>', {
                    class: 'fw-semibold me-2'
                }).text(displayNombre));

                $cicloHeader.append($('<span>', {
                    class: isCerrado ? 'badge bg-secondary' : 'badge bg-success',
                    style: 'font-size:0.65rem;',
                    text: isCerrado ? 'Finalizado' : 'Activo'
                }));

                $cicloDiv.append($cicloHeader);

                // Ordenar actividades del ciclo por fecha (más reciente primero)
                var actividadesOrdenadas = ciclo.actividades.sort(function (a, b) {
                    return new Date(b.fecha) - new Date(a.fecha);
                });

                $.each(actividadesOrdenadas, function (index, actividad) {
                    var $actividadElement = crearActividadElement(actividad);
                    $cicloDiv.append($actividadElement);
                });

                $loteDiv.append($cicloDiv);
            });
        } else {
            $loteDiv.append(
                $('<p>', {
                    class: 'text-muted mb-0',
                    text: 'No hay actividades registradas'
                })
            );
        }

        return $loteDiv;
    }


    function inicializarPopovers() {
        $('[data-bs-toggle="popover"]').each(function() {
            var existing = bootstrap.Popover.getInstance(this);
            if (existing) existing.dispose();
            new bootstrap.Popover(this, {
                container: 'body',
                trigger: $(this).data('bs-trigger') || 'focus',
                html: $(this).data('bs-html') === true || $(this).data('bs-html') === 'true'
            });
        });

        // Initialize Bootstrap tooltips for dynamically added elements
        $('[data-bs-toggle="tooltip"]').each(function() {
            var existing = bootstrap.Tooltip.getInstance(this);
            if (existing) existing.dispose();
            new bootstrap.Tooltip(this);
        });
    }


    // Helper: calculate days elapsed from a date
    function diasDesde(dateStr) {
        if (!dateStr) return null;
        var d = new Date(dateStr);
        if (isNaN(d.getTime())) return null;
        var now = new Date();
        var dDate = new Date(d.getFullYear(), d.getMonth(), d.getDate());
        var nowDate = new Date(now.getFullYear(), now.getMonth(), now.getDate());
        var diffMs = nowDate - dDate;
        return Math.floor(diffMs / (1000 * 60 * 60 * 24));
    }

    // Función para crear elemento de actividad
    function crearActividadElement(actividad) {
        var fecha = new Date(actividad.fecha).toLocaleDateString();
        var icono = iconoPhSeguro(actividad.iconoTipoActividad, 'ph-activity');
        var colorIcono = colorHexSeguro(actividad.iconoColorTipoActividad, '#6c757d');

        // Calculate days elapsed for tooltip
        var days = diasDesde(actividad.fecha);
        var tooltipTitle = '';
        if (days !== null) {
            if (days === 0) {
                tooltipTitle = 'Hoy';
            } else if (days === 1) {
                tooltipTitle = 'Ayer';
            } else {
                tooltipTitle = 'Hace ' + days + ' días';
            }
        }

        var $actividadDiv = $('<div>', {
            class: 'actividad-item border-start border-3 border-primary ps-2 py-1 mb-2'
        });

        var $flexContainer = $('<div>', {
            class: 'd-flex align-items-start'
        });

        // Icono
        var $iconContainer = $('<div>', {
            class: 'me-2 flex-shrink-0'
        });

        var $iconoDiv = $('<div>', {
            class: 'actividad-icono me-2 flex-shrink-0'
        });

        $iconoDiv.append($('<i>', {
            class: 'ph ' + icono
        }).css('color', colorIcono));

        $iconContainer.append($iconoDiv);

        // Contenedor principal del contenido
        var $contentContainer = $('<div>', {
            class: 'flex-grow-1'
        });

        // Fila 1: Tipo de actividad + Insumo
        var $fila1 = $('<div>', {
            class: 'd-flex align-items-baseline'
        });

        $fila1.append($('<strong>', {
            class: 'text-dark me-2'
        }).text(actividad.tipoActividad || 'Actividad'));

        // El popover usa texto plano (sin data-bs-html) para que Bootstrap lo escape.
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

        $fila1.append($insumo);
        $contentContainer.append($fila1);

        var $fechaContainer = $('<div>', {
            class: 'actividad-fecha flex-shrink-0 ms-2 small text-muted',
            'data-bs-toggle': tooltipTitle ? 'tooltip' : undefined,
            'data-bs-placement': 'left',
            title: tooltipTitle || undefined
        }).text(fecha);

        $flexContainer.append($iconContainer, $contentContainer, $fechaContainer);
        $actividadDiv.append($flexContainer);

        return $actividadDiv;
    }


    // Función para filtrar por campo
    function filtrarPorCampo(campoId) {
        $('.campo-section').each(function() {
            var $campo = $(this);
            if (!campoId || $campo.data('campo-id') == campoId) {
                $campo.show();
            } else {
                $campo.hide();
            }
        });
    }
