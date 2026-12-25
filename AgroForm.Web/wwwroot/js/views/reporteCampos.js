// ============================================================
// reporteCampos.js - Informe Integral del Campo
// ============================================================

let reporteData = null;
let charts = {};
let currentCampoId = 0;

var MENSAJE_SATELITE_NO_DISPONIBLE = 'Las capas satelitales no están disponibles en tu plan actual. Actualizá tu plan para acceder.';

function parsearBooleanoEstricto(valor) {
    return valor === true || valor === 'true';
}

function atributoSatelite(origen) {
    if (!origen) {
        return undefined;
    }
    if (typeof origen.attr === 'function') {
        var valor = origen.attr('data-permite-satelite');
        if (typeof valor === 'string' || typeof valor === 'boolean' || typeof valor === 'number') {
            return valor;
        }
        return undefined;
    }
    if (typeof origen.getAttribute === 'function') {
        var valorDom = origen.getAttribute('data-permite-satelite');
        return valorDom === null || valorDom === undefined ? undefined : valorDom;
    }
    return undefined;
}

function satelitePermitido(origen) {
    return parsearBooleanoEstricto(atributoSatelite(origen));
}

function permisoSateliteVista() {
    var valor = atributoSatelite($('#reportContent'));
    if (valor === undefined) {
        valor = atributoSatelite($('#reportData'));
    }
    return parsearBooleanoEstricto(valor);
}

function permisoSateliteMapa(mapEl) {
    var valor = atributoSatelite($(mapEl));
    if (valor === undefined && mapEl && typeof mapEl.getAttribute === 'function') {
        valor = atributoSatelite(mapEl);
    }
    if (valor === undefined) {
        valor = atributoSatelite($('#reportMapContainer'));
    }
    if (valor === undefined) {
        valor = atributoSatelite($('#reportContent'));
    }
    if (valor === undefined) {
        valor = atributoSatelite($('#reportData'));
    }
    return parsearBooleanoEstricto(valor);
}

function mostrarAvisoSateliteNoDisponible(mostrar) {
    var $aviso = $('#reporteSateliteAviso');
    if (mostrar === true) {
        $aviso.text(MENSAJE_SATELITE_NO_DISPONIBLE).removeClass('d-none');
    } else {
        $aviso.addClass('d-none').text('');
    }
}

function actualizarControlesSatelite(permiteSatelite) {
    var permitido = permiteSatelite === true;
    var $controles = $('#reporteSateliteControles');
    var $btnNdvi = $('#btnToggleNDVI');
    var $btnNdwi = $('#btnToggleNDWI');
    if (permitido) {
        $controles.removeClass('d-none');
        $btnNdvi.prop('disabled', false).removeClass('d-none');
        $btnNdwi.prop('disabled', false).removeClass('d-none');
        mostrarAvisoSateliteNoDisponible(false);
    } else {
        $controles.addClass('d-none');
        $btnNdvi.prop('disabled', true).addClass('d-none').removeClass('active');
        $btnNdwi.prop('disabled', true).addClass('d-none').removeClass('active');
        mostrarAvisoSateliteNoDisponible(true);
    }
}

$(document).ready(function () {
    cargarCampos();
    $('#btnAyudaReporteCampo').on('click', mostrarAyudaReporte);
    $('#btnExportarPdfCampo').on('click', exportarPDF);
    $(document).on('click', '[data-action="reintentar-reporte"]', function (e) {
        e.preventDefault();
        generarReporte();
    });
    $(document).on('click', '[data-action="toggle-historial"]', function () {
        toggleHistorial(this);
    });
    var tooltipTriggerList = [].slice.call(document.querySelectorAll('[data-bs-toggle="tooltip"]'));
    tooltipTriggerList.map(function (el) { return new bootstrap.Tooltip(el); });

    // Event: Select campo
    $('#selectCampos').on('change', function () {
        var id = parseInt($(this).val());
        if (id) {
            currentCampoId = id;
            cargarCampanias(id);
            $('#btnGenerarReporte').prop('disabled', false);
        } else {
            $('#btnGenerarReporte').prop('disabled', true);
        }
    });

    // Event: Generate report
    $('#btnGenerarReporte').on('click', function () {
        generarReporte();
    });

    // Event: Select campania -> auto-generate report when changed
    // $('#selectCampania').on('change', function () {
    //     if (currentCampoId > 0) {
    //         generarReporte();
    //     }
    // });
});

// Handle idCampo from URL query param (e.g., from "Ver Informe" button in Campos table)
function autoCargarCampo(idCampo) {
    currentCampoId = idCampo;
    var attempts = 0;
    var maxAttempts = 20; // 20 * 300ms = 6 seconds max wait
    
    // Wait for campos to load, then select
    var checkInterval = setInterval(function () {
        attempts++;
        var select = $('#selectCampos');
        
        if (select.find('option[value="' + idCampo + '"]').length > 0) {
            clearInterval(checkInterval);
            select.val(idCampo).trigger('change');
            setTimeout(function () {
                generarReporte();
            }, 500);
        } else if (attempts >= maxAttempts) {
            // Timeout: campo not found after max attempts
            clearInterval(checkInterval);
            // Hide spinner and show error message
            $('#reportLoading').html(`
                <i class="ph ph-warning-circle display-1 text-warning mb-3"></i>
                <h5 class="text-muted">Campo no encontrado</h5>
                <p class="text-muted">El campo con ID ${idCampo} no existe o no está disponible.</p>
                <a class="btn btn-primary" href="/Reporte/Campo">
                    <i class="ph ph-house me-1"></i> Volver al Reporte
                </a>
            `);
        }
    }, 300);
}

// Check URL for idCampo query param
(function () {
    var params = new URLSearchParams(window.location.search);
    var idCampo = params.get('idCampo');
    if (idCampo) {
        // Wait for DOM ready then auto-load
        $(function () {
            setTimeout(function () {
                autoCargarCampo(parseInt(idCampo));
            }, 1000);
        });
    }
})();

// ============================================================
// DATA LOADING
// ============================================================

function cargarCampos() {
    $.ajax({
        url: '/Campo/GetAll',
        type: 'GET',
        success: function (result) {
            if (result.success) {
                var select = $('#selectCampos');
                select.empty().append('<option value="" selected disabled>Seleccione un campo...</option>');
                $.each(result.listObject, function (index, campo) {
                    select.append($('<option>', {
                        value: campo.id,
                        text: campo.nombre
                    }));
                });
            } else {
                mostrarMensaje('Error al cargar los campos', 'error');
            }
        },
        error: function () {
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}

function cargarCampanias(idCampo) {
    $.ajax({
        url: '/Reporte/GetCampaniasByCampo/' + idCampo,
        type: 'GET',
        success: function (result) {
            var select = $('#selectCampania');
            select.empty().append('<option value="">Todas las campañas</option>');
            if (result.success && result.data) {
                $.each(result.data, function (index, camp) {
                    select.append($('<option>', {
                        value: camp.id,
                        text: camp.nombre
                    }));
                });
                select.prop('disabled', false);
            }
        },
        error: function () {
            $('#selectCampania').prop('disabled', true);
        }
    });
}

function generarReporte() {
    var idCampo = parseInt($('#selectCampos').val());
    var idCampania = parseInt($('#selectCampania').val()) || null;

    if (!idCampo) {
        mostrarMensaje('Seleccione un campo', 'warning');
        return;
    }

    // Show loading
    $('#reportLoading').html(`
        <div class="spinner-border text-primary mb-3" role="status" style="width: 3rem; height: 3rem;">
            <span class="visually-hidden">Cargando...</span>
        </div>
        <h5 class="text-muted">Generando informe integral...</h5>
        <p class="text-muted">Procesando datos agronómicos, climáticos y de costos.</p>
    `).show();
    $('#reportData').hide();

    $.ajax({
        url: '/Reporte/GetReporteCampoIntegral',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify({
            idCampo: idCampo,
            idCampania: idCampania
        }),
        success: function (result) {
            if (result.success && result.object) {
                reporteData = result.object;
                renderizarReporte();
            } else {
                mostrarError(result.message || 'Error al generar el reporte');
            }
        },
        error: function (xhr) {
            var msg = 'Error al conectar con el servidor';
            try {
                var resp = JSON.parse(xhr.responseText);
                msg = resp.message || msg;
            } catch (e) { }
            mostrarError(msg);
        }
    });
}

function mostrarError(msg) {
    $('#reportLoading').html(`
        <i class="ph ph-warning-circle display-1 text-danger mb-3"></i>
        <h5 class="text-muted">Error al generar el informe</h5>
        <p class="text-danger">${escapeHtml(msg)}</p>
        <button class="btn btn-primary" data-action="reintentar-reporte">
            <i class="ph ph-arrow-clockwise me-1"></i> Reintentar
        </button>
    `);
}

// ============================================================
// RENDER ALL SECTIONS
// ============================================================

function renderizarReporte() {
    var data = reporteData;
    if (!data) return;

    $('#reportLoading').hide();
    $('#reportData').show();

    renderizarResumenEjecutivo(data.resumenEjecutivo);
    renderizarTimeline(data.timeline);
    renderizarEvolucion(data.evolucionCultivo);
    renderizarClima(data.analisisClimatico);
    renderizarSuelo(data.analisisSuelo);
    renderizarCostos(data.costosRentabilidad);
    renderizarRendimiento(data.rendimientoCosecha);
    renderizarAlertas(data.alertas);
    renderizarHistorial(data.historialMultiCampania);

    // Load campos for comparativa dropdown
    cargarCamposComparativa(data.resumenEjecutivo ? data.resumenEjecutivo.campo : null);

    // Activate first tab
    $('#reporteTabs button:first').tab('show');

    // Setup comparativa tab listener (render on first click)
    $('#comparativa-tab').off('click.comparativa').on('click.comparativa', function () {
        renderizarComparativa();
    });
}

// ============================================================
// 1. RESUMEN EJECUTIVO
// ============================================================

function renderizarResumenEjecutivo(r) {
    if (!r) return;

    // Build multi-crop display with active/inactive visual hint
    var cultivosHtml = '';
    if (r.cultivos && r.cultivos.length > 0) {
        cultivosHtml = '<div class="d-flex flex-wrap gap-1 mt-1">';
        $.each(r.cultivos, function (i, c) {
            var isActive = c.isActivo === true;
            var bgClass = isActive ? 'bg-success' : 'bg-secondary';
            var textClass = isActive ? 'text-success' : 'text-secondary';
            cultivosHtml += `<span class="badge ${bgClass} bg-opacity-10 border ${bgClass} border-opacity-25 ${textClass} px-2 py-1 d-inline-flex align-items-center gap-1" style="font-size:0.75rem;white-space:nowrap;">
                ${escapeHtml(c.nombre)}
                ${isActive ? '<span class="badge bg-success text-white ms-1" style="font-size:0.55rem;">Activo</span>' : ''}
                <small class="text-muted" style="font-size:0.65rem;">${formatNum(c.superficieHa, 1)} ha</small>
            </span>`;
        });
        cultivosHtml += '</div>';
    } else {
        cultivosHtml = '<span class="text-muted">Sin cultivos registrados</span>';
    }

    var hasMapData = (r.coordenadasPoligono && r.coordenadasPoligono !== '[]') || (r.latitud && r.longitud);
    var permiteSateliteVista = permisoSateliteVista();
    var claseControlesSatelite = permiteSateliteVista ? '' : ' d-none';
    var atributoDisabledSatelite = permiteSateliteVista ? '' : ' disabled';
    var claseNdviActiva = permiteSateliteVista ? ' active' : '';

    var html = `
        <div class="row g-3">
            <!-- Scores del Lote - 2x2 grid -->
            <div class="col-lg-3">
                <div class="card border h-100">
                    <div class="card-body text-center d-flex flex-column">
                        <h6 class="fw-semibold mb-3">Scores del Lote</h6>
                        <div class="row g-2 flex-grow-1 align-items-center">
                            <div class="col-6">
                                ${renderScoreRing(r.scoreProductividad, 'Productividad')}
                            </div>
                            <div class="col-6">
                                ${renderScoreRing(r.scoreSaludCultivo, 'Salud')}
                            </div>
                            <div class="col-6">
                                ${renderScoreRing(r.scoreHumedad, 'Humedad')}
                            </div>
                            <div class="col-6">
                                ${renderScoreRing(r.scoreHidrico != null ? r.scoreHidrico : 50, 'Hídrico', '#0d6efd')}
                            </div>
                        </div>
                    </div>
                </div>
            </div>
            <!-- KPIs - 2x2 grid (4 KPIs) -->
            <div class="col-lg-5">
                <div class="row g-3">
                    <div class="col-md-6 col-6">
                        <div class="card-kpi bg-primary bg-opacity-10 border border-primary border-opacity-25 h-100">
                            <div class="d-flex align-items-center gap-3">
                                <div class="kpi-icon bg-primary text-white">
                                    <i class="ph ph-tree"></i>
                                </div>
                                <div>
                                    <small class="text-muted text-uppercase fw-semibold">Cultivos</small>
                                    <h5 class="mb-0 fw-bold">${r.cultivos && r.cultivos.length > 0 ? r.cultivos.length : 'N/A'} <small>cultivo${r.cultivos && r.cultivos.length !== 1 ? 's' : ''}</small></h5>
                                    ${cultivosHtml}
                                </div>
                            </div>
                        </div>
                    </div>
                    <div class="col-md-6 col-6">
                        <div class="card-kpi bg-success bg-opacity-10 border border-success border-opacity-25 h-100">
                            <div class="d-flex align-items-center gap-3">
                                <div class="kpi-icon bg-success text-white">
                                    <i class="ph ph-ruler"></i>
                                </div>
                                <div>
                                    <small class="text-muted text-uppercase fw-semibold">Superficie</small>
                                    <h5 class="mb-0 fw-bold">${formatNum(r.superficieHa, 1)} <small>ha</small></h5>
                                    <small class="text-muted">
                                        ${escapeHtml(reporteData.nombreCampaniaSeleccionada || r.campania || '')}
                                        ${reporteData.esCampaniaActual === false
                                            ? '<span class="badge bg-warning text-dark ms-1" style="font-size:0.6rem;">Histórica</span>'
                                            : '<span class="badge bg-success ms-1" style="font-size:0.6rem;">Actual</span>'}
                                    </small>
                                </div>
                            </div>
                        </div>
                    </div>
                    <div class="col-md-6 col-6">
                        <div class="card-kpi bg-info bg-opacity-10 border border-info border-opacity-25 h-100">
                            <div class="d-flex align-items-center gap-3">
                                <div class="kpi-icon bg-info text-white">
                                    <i class="ph ph-calendar"></i>
                                </div>
                                <div>
                                    <small class="text-muted text-uppercase fw-semibold">Días desde siembra</small>
                                    <h5 class="mb-0 fw-bold">${escapeHtml(r.diasDesdeSiembra || '-')} <small>días</small></h5>
                                    <small class="text-muted">${escapeHtml(formatDate(r.fechaSiembra))}</small>
                                </div>
                            </div>
                        </div>
                    </div>
                    <div class="col-md-6 col-6">
                        <div class="card-kpi bg-warning bg-opacity-10 border border-warning border-opacity-25 h-100">
                            <div class="d-flex align-items-center gap-3">
                                <div class="kpi-icon bg-warning text-white">
                                    <i class="ph ph-cloud-rain"></i>
                                </div>
                                <div>
                                    <small class="text-muted text-uppercase fw-semibold">Última lluvia</small>
                                    <h5 class="mb-0 fw-bold">${escapeHtml(r.ultimaLluvia || 'Sin datos')}</h5>
                                    <small class="text-muted">NDVI: ${escapeHtml(r.ndviPromedio != null ? r.ndviPromedio : '-')}</small>
                                </div>
                            </div>
                        </div>
                    </div>
                </div>
            </div>
            <!-- Map -->
            <div class="col-lg-4">
                ${hasMapData ? `
                    <div class="card border h-100">
                        <div class="card-header bg-transparent border-bottom d-flex align-items-center justify-content-between p-2">
                            <h6 class="mb-0 ms-1 fw-semibold fs-sm">Capas Satelitales</h6>
                            <div class="btn-group btn-group-sm${claseControlesSatelite}" role="group" id="reporteSateliteControles">
                                <button type="button" id="btnToggleNDVI" class="btn btn-outline-success${claseNdviActiva}" title="Vigor vegetal"${atributoDisabledSatelite}>NDVI</button>
                                <button type="button" id="btnToggleNDWI" class="btn btn-outline-primary" title="Estrés hídrico"${atributoDisabledSatelite}>NDWI</button>
                            </div>
                        </div>
                        <div class="card-body p-0">
                            <div id="reportMapContainer" class="report-map-container" data-permite-satelite="${permiteSateliteVista ? 'true' : 'false'}" style="height:100%; min-height:280px; position:relative; z-index:1;"></div>
                        </div>
                    </div>
                ` : '<div class="card border h-100 d-flex align-items-center justify-content-center"><div class="card-body text-center text-muted"><i class="ph ph-map-pin display-4 mb-2 d-block"></i>Sin datos de ubicación</div></div>'}
            </div>
        </div>
    `;

    $('#resumenEjecutivoContent').html(html);
    mostrarAvisoSateliteNoDisponible(hasMapData && !permiteSateliteVista);

    // Renderizar mapa si hay datos
    if (hasMapData) {
        setTimeout(function () {
            renderizarMapa(r);
        }, 100);
    }
}

function renderScoreRing(score, label, customColor) {
    score = score || 0;
    var pct = Math.min(score, 100);
    var cls = customColor ? 'score-custom' : (pct >= 80 ? 'score-excellent' : pct >= 60 ? 'score-good' : pct >= 40 ? 'score-regular' : 'score-critical');
    var style = customColor ? `background: conic-gradient(${customColor} var(--pct), var(--border) var(--pct));` : '';
    return `
        <div class="text-center">
            <div class="score-ring ${cls} mx-auto" style="--pct: ${pct}%;${style}">
                <div class="score-ring-inner">
                    <span class="fw-bold" style="font-size: 14px;">${pct}</span>
                </div>
            </div>
            <small class="text-muted mt-1 d-block" style="font-size:0.7rem;">${label}</small>
        </div>
    `;
}

function renderizarMapa(r) {
    try {
        var mapEl = document.getElementById('reportMapContainer');
        if (!mapEl) return;

        var permiteSatelite = permisoSateliteMapa(mapEl);
        actualizarControlesSatelite(permiteSatelite);

        // Destroy previous map if exists
        if (mapEl._leaflet_map) {
            mapEl._leaflet_map.remove();
            mapEl._leaflet_map = null;
        }

        var lat = r.latitud ? parseFloat(r.latitud) : null;
        var lng = r.longitud ? parseFloat(r.longitud) : null;

        var defaultCenter = lat && lng ? [lat, lng] : [-34.0, -64.0];
        var map = L.map(mapEl, { zoomControl: true, attributionControl: false }).setView(defaultCenter, lat && lng ? 15 : 5);
        mapEl._leaflet_map = map;

        // --- Layer 1: OpenStreetMap ---
        var osmLayer = L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://openstreetmap.org">OpenStreetMap</a>'
        });

        // --- Layer 2: Esri Satellite ---
        var satelliteLayer = L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://esri.com">Esri</a>'
        });

        // Add OSM as default
        osmLayer.addTo(map);

        // Grupo de capas base (cambiar entre callejero y satelital)
        var baseMaps = {
            '<span style="color:#666">●</span> Callejero': osmLayer,
            '<span style="color:#333">●</span> Satelital': satelliteLayer
        };

        // --- Control de capas Leaflet (solo base map switcher) ---
        L.control.layers(baseMaps, null, { position: 'topright' }).addTo(map);

        // ==========================================
        // FASE 0: Capas satelitales NDVI / NDWI
        // ==========================================
        // Usan el proxy de tiles de Sentinel Hub a través del backend
        // Formato: /satelite/tiles/{z}/{x}/{y}.png?indice=NDVI&fecha=YYYY-MM-DD
        // Solo se crean si el plan del usuario permite satélite (fail-closed).
        // ==========================================

        if (permiteSatelite) {
            var sateliteFecha = obtenerFechaSateliteDefecto();

            // Capa NDVI (índice de vegetación)
            var ndviLayer = L.tileLayer('/satelite/tiles/{z}/{x}/{y}.png?indice=NDVI&fecha=' + sateliteFecha, {
                maxZoom: 18,
                opacity: 0.7,
                attribution: 'NDVI &copy; <a href="https://dataspace.copernicus.eu">Copernicus EU</a>'
            });

            // Capa NDWI (índice de agua / estrés hídrico)
            var ndwiLayer = L.tileLayer('/satelite/tiles/{z}/{x}/{y}.png?indice=NDWI&fecha=' + sateliteFecha, {
                maxZoom: 18,
                opacity: 0.7,
                attribution: 'NDWI &copy; <a href="https://dataspace.copernicus.eu">Copernicus EU</a>'
            });

            // --- Control personalizado de botones externos ---
            // Por defecto activamos NDVI
            ndviLayer.addTo(map);

            $('#btnToggleNDVI').off('click').on('click', function() {
                if ($(this).hasClass('active')) {
                    map.removeLayer(ndviLayer);
                    $(this).removeClass('active');
                } else {
                    map.addLayer(ndviLayer);
                    map.removeLayer(ndwiLayer); // mutually exclusive
                    $(this).addClass('active');
                    $('#btnToggleNDWI').removeClass('active');
                }
            });

            $('#btnToggleNDWI').off('click').on('click', function() {
                if ($(this).hasClass('active')) {
                    map.removeLayer(ndwiLayer);
                    $(this).removeClass('active');
                } else {
                    map.addLayer(ndwiLayer);
                    map.removeLayer(ndviLayer); // mutually exclusive
                    $(this).addClass('active');
                    $('#btnToggleNDVI').removeClass('active');
                }
            });
        }

        // --- Field polygon ---
        var polygonAdded = false;
        if (r.coordenadasPoligono && r.coordenadasPoligono !== '[]') {
            try {
                var coords = JSON.parse(r.coordenadasPoligono);
                if (coords && coords.length > 0) {
                    var polygon = L.polygon(coords, {
                        color: '#198754',
                        weight: 2,
                        fillColor: '#198754',
                        fillOpacity: 0.15
                    }).addTo(map);
                    map.fitBounds(polygon.getBounds(), { padding: [20, 20] });
                    polygonAdded = true;
                }
            } catch (e) {
                console.warn('Error parsing polygon coords:', e);
            }
        }

        // Fallback: add marker at lat/lng
        if (!polygonAdded && lat && lng) {
            L.marker([lat, lng]).addTo(map)
                .bindPopup('<strong>' + escapeHtml(r.campo || 'Campo') + '</strong><br>Lat: ' + lat.toFixed(4) + '<br>Lng: ' + lng.toFixed(4));
        }
    } catch (e) {
        console.error('Error rendering map:', e);
    }
}

// ============================================================
// 2. TIMELINE AGRONÓMICO (Phosphor icons from backend DTO)
// ============================================================

function renderizarTimeline(timeline) {
    if (!timeline || timeline.length === 0) {
        $('#timelineContent').html('<p class="text-muted text-center py-4">No hay actividades registradas.</p>');
        return;
    }

    var html = '<div class="timeline">';
    $.each(timeline, function (i, evt) {
        var iconClass = iconoPhSeguro(evt.icono, 'ph-activity');
        var colorEvento = colorHexSeguro(evt.color, '#6c757d');
        html += `
            <div class="timeline-item">
                <div class="timeline-icon" style="background: ${colorEvento};">
                    <i class="ph ${iconClass}"></i>
                </div>
                <div class="timeline-content">
                    <div class="d-flex justify-content-between align-items-start">
                        <div>
                            <strong>${escapeHtml(evt.tipoActividad)}</strong>
                            <p class="mb-0 text-muted small">${escapeHtml(evt.descripcion)}</p>
                        </div>
                        <small class="text-muted text-nowrap ms-2">${escapeHtml(formatDate(evt.fecha))}</small>
                    </div>
                    ${evt.responsable ? `<small class="text-muted"><i class="ph ph-user-circle me-1"></i>${escapeHtml(evt.responsable)}</small>` : ''}
                    ${evt.lote ? `<small class="text-muted ms-2"><i class="ph ph-map-pin me-1"></i>${escapeHtml(evt.lote)}</small>` : ''}
                    ${evt.cicloCultivo ? `<small class="text-muted ms-2"><i class="ph ph-arrows-clockwise me-1"></i>${escapeHtml(evt.cicloCultivo)}</small>` : ''}
                </div>
            </div>
        `;
    });
    html += '</div>';

    $('#timelineContent').html(html);
}

// ============================================================
// 3. EVOLUCIÓN DEL CULTIVO (NDVI curve)
// ============================================================

function renderizarEvolucion(evo) {
    if (!evo) {
        $('#evolucionContent').html('<p class="text-muted text-center py-4">Sin datos de evolución.</p>');
        return;
    }

    var html = '';

    // Compute NDVI stats from the evolution data
    var ndviPromedio = null;
    var ndviMaximo = null;
    var ndviMinimo = null;
    if (evo.evolucion && evo.evolucion.length > 0) {
        var valoresNdvi = evo.evolucion
            .map(function (d) { return d.ndvi; })
            .filter(function (v) { return v != null; });
        if (valoresNdvi.length > 0) {
            ndviPromedio = valoresNdvi.reduce(function (a, b) { return a + b; }, 0) / valoresNdvi.length;
            ndviMaximo = Math.max.apply(null, valoresNdvi);
            ndviMinimo = Math.min.apply(null, valoresNdvi);
        }
    }

    // NDVI Summary Cards
    var ndviColor = '#28a745';
    if (ndviPromedio != null) {
        if (ndviPromedio < 0.3) ndviColor = '#dc3545';
        else if (ndviPromedio < 0.5) ndviColor = '#ffc107';
        else if (ndviPromedio < 0.7) ndviColor = '#17a2b8';
    }

    var estadoVegetativo = ndviPromedio != null
        ? (ndviPromedio >= 0.7 ? '🌿 Vigoroso'
            : ndviPromedio >= 0.5 ? '🌱 Normal'
            : ndviPromedio >= 0.3 ? '🍂 Moderado'
            : '⚠️ Débil')
        : 'Sin datos';

    html += `
        <div class="row g-3 mb-4">
            <div class="col-md-3 col-6">
                <div class="card text-center h-100" style="border-color: ${ndviColor}40; background: ${ndviColor}10;">
                    <div class="card-body">
                        <small class="text-muted text-uppercase fw-semibold">NDVI Promedio</small>
                        <h4 class="fw-bold mt-1" style="color: ${ndviColor}">${ndviPromedio != null ? ndviPromedio.toFixed(3) : '-'}</h4>
                        <div class="ndvi-bar">
                            <div class="ndvi-bar-fill" style="width: ${ndviPromedio != null ? (ndviPromedio * 100).toFixed(0) : 0}%; background: ${ndviColor};"></div>
                        </div>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-info bg-opacity-10 border-info border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted text-uppercase fw-semibold">NDVI Máximo</small>
                        <h4 class="fw-bold text-info mt-1">${ndviMaximo != null ? ndviMaximo.toFixed(3) : '-'}</h4>
                        <small class="text-muted">Pico vegetativo</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-warning bg-opacity-10 border-warning border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted text-uppercase fw-semibold">NDVI Mínimo</small>
                        <h4 class="fw-bold text-warning mt-1">${ndviMinimo != null ? ndviMinimo.toFixed(3) : '-'}</h4>
                        <small class="text-muted">Valor más bajo</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card text-center h-100" style="border-color: ${ndviColor}40; background: ${ndviColor}10;">
                    <div class="card-body">
                        <small class="text-muted text-uppercase fw-semibold">Estado Vegetativo</small>
                        <h5 class="fw-bold mt-1" style="color: ${ndviColor}">${estadoVegetativo}</h5>
                        <small class="text-muted">Basado en NDVI prom.</small>
                    </div>
                </div>
            </div>
        </div>
    `;

    // Comparativa between campaigns
    if (evo.comparativa) {
        var cmp = evo.comparativa;
        html += `
            <div class="row g-3 mb-4">
                <div class="col-md-6">
                    <div class="card bg-success bg-opacity-10 border-success border-opacity-25 h-100">
                        <div class="card-body text-center">
                            <h6 class="fw-semibold">${escapeHtml(reporteData.nombreCampaniaSeleccionada || 'Campaña Actual')}</h6>
                            <h3 class="fw-bold text-success">${formatNum(cmp.rendimientoActual, 2) || '-'} <small>tn/ha</small></h3>
                            <small class="text-muted">NDVI Prom: ${formatNum(cmp.ndviPromedioActual, 2) || '-'}</small>
                        </div>
                    </div>
                </div>
                <div class="col-md-6">
                    <div class="card bg-info bg-opacity-10 border-info border-opacity-25 h-100">
                        <div class="card-body text-center">
                            <h6 class="fw-semibold">${escapeHtml(cmp.campaniaAnterior || 'Anterior')}</h6>
                            <h3 class="fw-bold text-info">${formatNum(cmp.rendimientoAnterior, 2) || '-'} <small>tn/ha</small></h3>
                            <small class="text-muted">NDVI Prom: ${formatNum(cmp.ndviPromedioAnterior, 2) || '-'}</small>
                        </div>
                    </div>
                </div>
            </div>
        `;
    }

    html += '<div class="row"><div class="col-12"><div class="chart-container"><canvas id="chartEvolucion"></canvas></div></div></div>';
    $('#evolucionContent').html(html);

    // Render NDVI chart
    renderEvolucionChart(evo.evolucion);
}

function renderEvolucionChart(datos) {
    if (!datos || datos.length === 0) return;

    var ctx = document.getElementById('chartEvolucion');
    if (!ctx) return;
    if (charts.evolucion) charts.evolucion.destroy();

    var labels = datos.map(function (d) { return formatDate(d.fecha); });
    var ndvi = datos.map(function (d) { return d.ndvi != null ? d.ndvi : null; });

    charts.evolucion = new Chart(ctx, {
        type: 'line',
        data: {
            labels: labels,
            datasets: [
                {
                    label: 'NDVI',
                    data: ndvi,
                    borderColor: 'rgba(40, 167, 69, 1)',
                    backgroundColor: 'rgba(40, 167, 69, 0.1)',
                    fill: true,
                    tension: 0.4,
                    pointRadius: 4,
                    pointBackgroundColor: 'rgba(40, 167, 69, 1)',
                    yAxisID: 'y'
                },
            ]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            interaction: {
                mode: 'index',
                intersect: false
            },
            plugins: {
                legend: { position: 'top' },
                tooltip: {
                    callbacks: {
                        label: function (ctx) {
                            return 'NDVI: ' + (ctx.parsed.y != null ? ctx.parsed.y.toFixed(3) : '-');
                        }
                    }
                }
            },
            scales: {
                y: {
                    beginAtZero: true,
                    max: 1,
                    title: { display: true, text: 'NDVI' },
                    ticks: {
                        callback: function (value) { return value.toFixed(2); }
                    }
                },
            }
        }
    });
}

// ============================================================
// 4. ANÁLISIS CLIMÁTICO
// ============================================================

function renderizarClima(clima) {
    if (!clima) {
        $('#climaContent').html('<p class="text-muted text-center py-4">Sin datos climáticos.</p>');
        return;
    }

    var balanceColor = clima.balanceHidrico === 'Normal' ? '#28a745'
        : clima.balanceHidrico === 'Moderado' || clima.balanceHidrico === 'Déficit hídrico' ? '#ffc107'
        : '#dc3545';

    var hasCurrentConditions = clima.tempPromedio != null;

    var html = '';

    // Open-Meteo: Current Conditions Card
    if (hasCurrentConditions) {
        var icono = iconoPhSeguro(clima.iconoClima, 'ph-thermometer');
        var descripcion = clima.descripcionClima || 'Datos actuales';
        html += `
            <div class="clima-current-card mb-4">
                <div class="d-flex align-items-center gap-4">
                    <div class="text-center" style="min-width: 100px;">
                        <i class="ph ${icono} display-4 text-primary"></i>
                        <div class="fw-semibold text-muted small mt-1">${escapeHtml(descripcion)}</div>
                    </div>
                    <div class="flex-grow-1">
                        <div class="h2 fw-bold mb-0">${formatNum(clima.tempPromedio, 1)}°C</div>
                        <small class="text-muted">Temperatura actual</small>
                        <div class="d-flex gap-4 mt-2">
                            <div class="clima-mini-stat">
                                <i class="ph ph-drop text-info"></i>
                                <span>${clima.humedadRelativa != null ? formatNum(clima.humedadRelativa, 0) + '%' : '-'}</span>
                                <small class="text-muted d-block">Humedad</small>
                            </div>
                            <div class="clima-mini-stat">
                                <i class="ph ph-thermometer text-warning"></i>
                                <span>${clima.sensacionTermica != null ? formatNum(clima.sensacionTermica, 1) + '°' : '-'}</span>
                                <small class="text-muted d-block">Sensación térm.</small>
                            </div>
                            <div class="clima-mini-stat">
                                <i class="ph ph-arrow-up text-danger"></i>
                                <span>${formatNum(clima.tempMaxima, 1) || '-'}°</span>
                                <small class="text-muted d-block">Máx.</small>
                            </div>
                            <div class="clima-mini-stat">
                                <i class="ph ph-arrow-down text-info"></i>
                                <span>${formatNum(clima.tempMinima, 1) || '-'}°</span>
                                <small class="text-muted d-block">Mín.</small>
                            </div>
                            <div class="clima-mini-stat">
                                <i class="ph ph-cloud-rain text-warning"></i>
                                <span>${clima.probabilidadLluvia != null ? formatNum(clima.probabilidadLluvia, 0) + '%' : '-'}</span>
                                <small class="text-muted d-block">Prob. Lluvia (24h)</small>
                            </div>
                            <div class="clima-mini-stat">
                                <i class="ph ph-drop" style="color: ${balanceColor}"></i>
                                <span style="color: ${balanceColor}">${escapeHtml(clima.balanceHidrico)}</span>
                                <small class="text-muted d-block">Balance Hídrico</small>
                            </div>
                        </div>
                    </div>
                </div>
            </div>
        `;
    }

    // Historical campaign warning
    if (clima.esHistorico) {
        var campaniaNombre = reporteData.nombreCampaniaSeleccionada || 'esta campaña';
        html += `
        <div class="alert alert-info d-flex align-items-center gap-2 mb-4">
            <i class="ph ph-clock-counter-clockwise fs-5"></i>
            <span>
                <strong>Datos climáticos históricos.</strong> Las condiciones meteorológicas actuales (Open-Meteo) corresponden al día de hoy y no a ${escapeHtml(campaniaNombre)}.
                Las precipitaciones y heladas mostradas corresponden al período de la campaña seleccionada.
            </span>
        </div>`;
    }

    html += `
        ${clima.cantidadHeladas > 0 ? `
        <div class="alert alert-danger d-flex align-items-center gap-2">
            <i class="ph ph-snowflake fs-5"></i>
            <span>Se registraron <strong>${clima.cantidadHeladas}</strong> eventos de granizo/helada.</span>
        </div>` : ''}
        <div class="mt-3">
            <h6 class="fw-semibold mb-2">Registros Climáticos</h6>
            <div class="table-responsive">
                <table class="table table-sm table-hover">
                    <thead>
                        <tr>
                            <th>Fecha</th>
                            <th>Precipitación (mm)</th>
                            <th>Tipo</th>
                        </tr>
                    </thead>
                    <tbody>
                        ${(clima.registros || []).slice(0, 30).map(function (r) {
                            return `<tr>
                                <td>${escapeHtml(formatDate(r.fecha))}</td>
                                <td>${formatNum(r.precipitacion, 1) || '-'}</td>
                                <td>${escapeHtml(r.tipoClima || '-')}</td>
                            </tr>`;
                        }).join('')}
                    </tbody>
                </table>
            </div>
        </div>
        <div class="text-end mb-3">
            <small class="text-muted"><i class="ph ph-cloud me-1"></i>Datos meteorológicos: <a href="https://open-meteo.com/" target="_blank" rel="noopener noreferrer">Open-Meteo</a> (CC BY 4.0)</small>
        </div>
    `;

    $('#climaContent').html(html);
}

// ============================================================
// 5. ANÁLISIS DE SUELO (with advertencia instead of recomendacion)
// ============================================================

function renderizarSuelo(suelo) {
    if (!suelo || !suelo.ph) {
        $('#sueloContent').html('<p class="text-muted text-center py-4">No hay análisis de suelo disponibles.</p>');
        return;
    }

    var params = [
        { label: 'pH', data: suelo.ph, maxVal: 14 },
        { label: 'Materia Orgánica (%)', data: suelo.materiaOrganica, maxVal: 10 },
        { label: 'Nitrógeno (ppm)', data: suelo.nitrogeno, maxVal: 50 },
        { label: 'Fósforo (ppm)', data: suelo.fosforo, maxVal: 40 },
        { label: 'Potasio (meq/100g)', data: suelo.potasio, maxVal: 1.5 },
        { label: 'Conductividad Eléctrica (dS/m)', data: suelo.conductividadElectrica, maxVal: 3 },
        { label: 'CIC (meq/100g)', data: suelo.cic, maxVal: 40 }
    ];

    var html = '';
    if (suelo.fechaAnalisis) {
        html += `<div class="mb-3"><strong>Fecha del análisis:</strong> ${escapeHtml(formatDate(suelo.fechaAnalisis))}</div>`;
    }
    if (suelo.profundidadCm) {
        html += `<div class="mb-3"><strong>Profundidad:</strong> ${escapeHtml(suelo.profundidadCm)} cm</div>`;
    }
    if (suelo.textura) {
        html += `<div class="mb-3"><strong>Textura:</strong> ${escapeHtml(suelo.textura)}</div>`;
    }

    html += '<div class="table-responsive"><table class="table table-hover"><thead><tr><th>Parámetro</th><th>Valor</th><th>Nivel</th><th>Interpretación</th></tr></thead><tbody>';
    $.each(params, function (i, p) {
        if (!p.data) return;
        var nivelClass = p.data.nivel === 'Óptimo' || p.data.nivel === 'Optimo' ? 'success'
            : p.data.nivel === 'Bajo' ? 'danger'
            : p.data.nivel === 'Alto' ? 'warning'
            : 'secondary';
        var pct = p.data.valor != null ? Math.min((p.data.valor / p.maxVal) * 100, 100) : 0;
        var advertencia = p.data.advertencia || '';
        html += `
            <tr>
                <td><strong>${p.label}</strong></td>
                <td>${formatNum(p.data.valor, 2) || '-'} ${escapeHtml(p.data.unidad || '')}</td>
                <td><span class="badge bg-${nivelClass}">${escapeHtml(p.data.nivel || 'N/A')}</span></td>
                <td>
                    <div class="d-flex align-items-center gap-2">
                        <div class="soil-bar flex-grow-1">
                            <div class="soil-bar-fill soil-${nivelClass === 'success' ? 'optimum' : nivelClass === 'danger' ? 'low' : nivelClass === 'warning' ? 'high' : 'medium'}" style="width: ${pct}%;"></div>
                        </div>
                        <small class="text-muted" style="min-width: 30px;">${pct.toFixed(0)}%</small>
                    </div>
                    <small class="text-muted d-block mt-1">${escapeHtml(p.data.interpretacion || '')}</small>
                    ${advertencia ? `<small class="d-block mt-1 text-warning"><i class="ph ph-warning me-1"></i>${escapeHtml(advertencia)}</small>` : ''}
                </td>
            </tr>
        `;
    });
    html += '</tbody></table></div>';

    // Advertencias (warnings) instead of recomendaciones
    if (suelo.recomendaciones && suelo.recomendaciones.length > 0) {
        html += `
            <div class="mt-3">
                <h6 class="fw-semibold mb-2"><i class="ph ph-warning-circle text-warning me-1"></i> Advertencias</h6>
                <ul class="list-group">
                    ${suelo.recomendaciones.map(function (r) {
                        return `<li class="list-group-item border-0 ps-0"><i class="ph ph-arrow-right text-warning me-1"></i>${escapeHtml(r)}</li>`;
                    }).join('')}
                </ul>
            </div>
        `;
    }

    $('#sueloContent').html(html);
}

// ============================================================
// 6. COSTOS Y RENTABILIDAD
// ============================================================

function renderizarCostos(costos) {
    if (!costos) {
        $('#costosContent').html('<p class="text-muted text-center py-4">Sin datos de costos.</p>');
        return;
    }

    var d = costos.desglose || {};
    var items = [
        { label: 'Siembra', ars: d.siembraARS || 0, usd: d.siembraUSD || 0, color: '#28a745' },
        { label: 'Fertilización', ars: d.fertilizacionARS || 0, usd: d.fertilizacionUSD || 0, color: '#17a2b8' },
        { label: 'Pulverización', ars: d.pulverizacionARS || 0, usd: d.pulverizacionUSD || 0, color: '#6f42c1' },
        { label: 'Riego', ars: d.riegoARS || 0, usd: d.riegoUSD || 0, color: '#007bff' },
        { label: 'Cosecha', ars: d.cosechaARS || 0, usd: d.cosechaUSD || 0, color: '#fd7e14' },
        { label: 'Monitoreo', ars: d.monitoreoARS || 0, usd: d.monitoreoUSD || 0, color: '#ffc107' },
        { label: 'Análisis de Suelo', ars: d.analisisSueloARS || 0, usd: d.analisisSueloUSD || 0, color: '#20c997' },
        { label: 'Otras Labores', ars: d.otrasLaboresARS || 0, usd: d.otrasLaboresUSD || 0, color: '#6c757d' }
    ];

    var margenDisponible = costos.margenDisponible === true;
    var margenARS = margenDisponible
        ? (costos.margenEstimadoARS != null ? formatMoney(costos.margenEstimadoARS) : 'No calculable')
        : 'Sin precio';
    var margenUSD = margenDisponible
        ? (costos.margenEstimadoUSD != null ? formatMoneyUSD(costos.margenEstimadoUSD) + ' USD' : 'No calculable')
        : 'Sin precio';
    var rentabilidad = margenDisponible
        ? (costos.rentabilidadProyectada != null ? costos.rentabilidadProyectada + '%' : 'No calculable')
        : 'Sin precio';
    var mensajeMargen = costos.mensajeMargen
        ? `<div class="alert alert-info small mt-3 mb-0" role="alert"><i class="ph ph-info me-1"></i>${escapeHtml(costos.mensajeMargen)}</div>`
        : '';

    var ventasDisponibles = costos.ventasDisponibles === true;
    var htmlVentasReales = '';
    if (ventasDisponibles) {
        var cantidadVentas = formatNum(costos.cantidadVentas != null ? costos.cantidadVentas : 0, 0);
        var toneladasVendidas = formatNum(costos.toneladasVendidas != null ? costos.toneladasVendidas : 0, 2);
        var ingresoRealARS = costos.ingresoRealARS != null ? formatMoney(costos.ingresoRealARS) : 'No calculable';
        var ingresoRealUSD = costos.ingresoRealUSD != null ? formatMoneyUSD(costos.ingresoRealUSD) : 'No calculable';
        var margenRealARS = costos.margenRealARS != null ? formatMoney(costos.margenRealARS) : 'No calculable';
        var margenRealUSD = costos.margenRealUSD != null ? formatMoneyUSD(costos.margenRealUSD) : 'No calculable';
        var rentabilidadReal = costos.rentabilidadReal != null
            ? escapeHtml(formatNum(costos.rentabilidadReal, 1)) + '%'
            : 'No calculable';
        htmlVentasReales = `
            <h6 class="fw-semibold mt-4 mb-3"><i class="ph ph-receipt me-1"></i> Ingresos reales por ventas</h6>
            <div class="row g-3 mb-4">
                <div class="col-md-3 col-6">
                    <div class="card bg-success bg-opacity-10 border-success border-opacity-25 text-center h-100">
                        <div class="card-body">
                            <small class="text-muted">Ventas registradas</small>
                            <h4 class="fw-bold text-success">${escapeHtml(cantidadVentas)}</h4>
                            <small class="text-muted">Toneladas vendidas: ${escapeHtml(toneladasVendidas)} tn</small>
                        </div>
                    </div>
                </div>
                <div class="col-md-3 col-6">
                    <div class="card bg-primary bg-opacity-10 border-primary border-opacity-25 text-center h-100">
                        <div class="card-body">
                            <small class="text-muted">Ingreso real ARS</small>
                            <h4 class="fw-bold text-primary">${escapeHtml(ingresoRealARS)}</h4>
                            <small class="text-muted">Ingreso real USD: ${escapeHtml(ingresoRealUSD)}</small>
                        </div>
                    </div>
                </div>
                <div class="col-md-3 col-6">
                    <div class="card bg-info bg-opacity-10 border-info border-opacity-25 text-center h-100">
                        <div class="card-body">
                            <small class="text-muted">Margen real ARS</small>
                            <h4 class="fw-bold text-info">${escapeHtml(margenRealARS)}</h4>
                            <small class="text-muted">Margen real USD: ${escapeHtml(margenRealUSD)}</small>
                        </div>
                    </div>
                </div>
                <div class="col-md-3 col-6">
                    <div class="card bg-warning bg-opacity-10 border-warning border-opacity-25 text-center h-100">
                        <div class="card-body">
                            <small class="text-muted">Rentabilidad real</small>
                            <h4 class="fw-bold text-warning">${rentabilidadReal}</h4>
                            <small class="text-muted">Sobre costos reales</small>
                        </div>
                    </div>
                </div>
            </div>
        `;
    } else {
        htmlVentasReales = `
            <div class="alert alert-secondary small mt-3 mb-4" role="status">
                <i class="ph ph-receipt me-1"></i> Sin ventas registradas: no hay ingresos reales ni margen real para mostrar.
            </div>
        `;
    }

    var html = `
        <div class="row g-3 mb-4">
            <div class="col-md-3 col-6">
                <div class="card bg-success bg-opacity-10 border-success border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted">Costo Total</small>
                        <h4 class="fw-bold text-success">${formatMoney(costos.costoTotalARS)}</h4>
                        <small class="text-muted">${formatMoneyUSD(costos.costoTotalUSD)} USD</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-info bg-opacity-10 border-info border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted">Costo por Hectárea</small>
                        <h4 class="fw-bold text-info">${formatMoney(costos.costoPorHaARS)}</h4>
                        <small class="text-muted">${formatMoneyUSD(costos.costoPorHaUSD)} USD/ha</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-primary bg-opacity-10 border-primary border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted">Margen Estimado</small>
                        <h4 class="fw-bold text-primary">${margenARS}</h4>
                        <small class="text-muted">${margenUSD}</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-warning bg-opacity-10 border-warning border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <small class="text-muted">Rentabilidad Proyectada</small>
                        <h4 class="fw-bold text-warning">${rentabilidad}</h4>
                        <small class="text-muted">Retorno estimado</small>
                    </div>
                </div>
            </div>
        </div>
        ${mensajeMargen}
        ${htmlVentasReales}
        <div class="row">
            <div class="col-md-6">
                <h6 class="fw-semibold mb-3">Desglose de Costos (ARS)</h6>
                <div class="card border">
                    <div class="card-body py-2">
                        ${items.map(function (item) {
                            return `<div class="cost-item">
                                <span><span class="badge me-2" style="background: ${item.color};">&nbsp;</span> ${item.label}</span>
                                <span class="fw-semibold">${formatMoney(item.ars)}</span>
                            </div>`;
                        }).join('')}
                    </div>
                </div>
            </div>
            <div class="col-md-6">
                <h6 class="fw-semibold mb-3">Distribución</h6>
                <div class="chart-container"><canvas id="chartCostos"></canvas></div>
            </div>
        </div>
    `;

    $('#costosContent').html(html);
    renderCostosChart(items);
}

function renderCostosChart(items) {
    var ctx = document.getElementById('chartCostos');
    if (!ctx) return;
    if (charts.costos) charts.costos.destroy();

    var hasValues = items.some(function (i) { return i.ars > 0; });
    if (!hasValues) return;

    charts.costos = new Chart(ctx, {
        type: 'doughnut',
        data: {
            labels: items.map(function (i) { return i.label; }),
            datasets: [{
                data: items.map(function (i) { return i.ars; }),
                backgroundColor: items.map(function (i) { return i.color; }),
                borderWidth: 2
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            plugins: {
                legend: {
                    position: 'bottom',
                    labels: { boxWidth: 12, padding: 12 }
                },
                tooltip: {
                    callbacks: {
                        label: function (ctx) {
                            var total = ctx.dataset.data.reduce(function (a, b) { return a + b; }, 0);
                            var pct = total > 0 ? ((ctx.parsed / total) * 100).toFixed(1) : 0;
                            return ctx.label + ': ' + formatMoney(ctx.parsed) + ' (' + pct + '%)';
                        }
                    }
                }
            }
        }
    });
}

// ============================================================
// 7. RENDIMIENTO Y COSECHA
// ============================================================

function renderizarRendimiento(rend) {
    if (!rend) {
        $('#rendimientoContent').html('<p class="text-muted text-center py-4">Sin datos de rendimiento.</p>');
        return;
    }

    var html = `
        <div class="row g-3 mb-4">
            <div class="col-md-3 col-6">
                <div class="card bg-success bg-opacity-10 border-success border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <i class="ph ph-trend-up display-6 text-success"></i>
                        <h4 class="fw-bold mt-2">${formatNum(rend.rendimientoTonHa, 2) || '-'}</h4>
                        <small class="text-muted">Rendimiento (tn/ha)</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-primary bg-opacity-10 border-primary border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <i class="ph ph-cube display-6 text-primary"></i>
                        <h4 class="fw-bold mt-2">${formatNum(rend.produccionTotalTon, 2) || '-'}</h4>
                        <small class="text-muted">Producción Total (tn)</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-info bg-opacity-10 border-info border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <i class="ph ph-drops display-6 text-info"></i>
                        <h4 class="fw-bold mt-2">${formatNum(rend.humedadCosecha, 1) || '-'}%</h4>
                        <small class="text-muted">Humedad de Cosecha</small>
                    </div>
                </div>
            </div>
            <div class="col-md-3 col-6">
                <div class="card bg-warning bg-opacity-10 border-warning border-opacity-25 text-center h-100">
                    <div class="card-body">
                        <i class="ph ph-calendar-check display-6 text-warning"></i>
                        <h4 class="fw-bold mt-2">${escapeHtml(formatDate(rend.fechaCosecha) || '-')}</h4>
                        <small class="text-muted">Fecha de Cosecha</small>
                    </div>
                </div>
            </div>
        </div>
    `;

    if (rend.historico && rend.historico.length > 0) {
        html += `
            <h6 class="fw-semibold mb-3">Comparativa Histórica de Rendimiento</h6>
            <div class="row">
                <div class="col-md-8">
                    <div class="chart-container"><canvas id="chartRendimiento"></canvas></div>
                </div>
                <div class="col-md-4">
                    <div class="table-responsive">
                        <table class="table table-sm table-hover">
                            <thead>
                                <tr><th>Campaña</th><th>Cultivo</th><th>tn/ha</th></tr>
                            </thead>
                            <tbody>
                                ${rend.historico.map(function (h) {
                                    return `<tr>
                                        <td>${escapeHtml(h.campania)}</td>
                                        <td>${escapeHtml(h.cultivo || '-')}</td>
                                        <td class="fw-semibold">${formatNum(h.rendimientoTonHa, 2) || '-'}</td>
                                    </tr>`;
                                }).join('')}
                            </tbody>
                        </table>
                    </div>
                </div>
            </div>
        `;
    }

    $('#rendimientoContent').html(html);
    renderRendimientoChart(rend.historico);
}

function renderRendimientoChart(historico) {
    if (!historico || historico.length === 0) return;
    var ctx = document.getElementById('chartRendimiento');
    if (!ctx) return;
    if (charts.rendimiento) charts.rendimiento.destroy();

    charts.rendimiento = new Chart(ctx, {
        type: 'bar',
        data: {
            labels: historico.map(function (h) { return h.campania; }),
            datasets: [{
                label: 'Rendimiento (tn/ha)',
                data: historico.map(function (h) { return h.rendimientoTonHa || 0; }),
                backgroundColor: 'rgba(40, 167, 69, 0.6)',
                borderColor: 'rgba(40, 167, 69, 1)',
                borderWidth: 1,
                borderRadius: 4
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            plugins: {
                legend: { display: false },
                tooltip: {
                    callbacks: {
                        label: function (ctx) {
                            return ctx.parsed.y.toFixed(2) + ' tn/ha';
                        }
                    }
                }
            },
            scales: {
                y: {
                    beginAtZero: true,
                    title: { display: true, text: 'tn/ha' }
                }
            }
        }
    });
}

// ============================================================
// 8. ALERTAS INTELIGENTES
// ============================================================

function renderizarAlertas(alertas) {
    if (!alertas || alertas.length === 0) {
        $('#alertasContent').html(`
            <div class="text-center py-5">
                <i class="ph ph-check-circle display-3 text-success mb-3"></i>
                <h5 class="text-muted">No hay alertas activas</h5>
                <p class="text-muted">El campo se encuentra en condiciones normales.</p>
            </div>
        `);
        return;
    }

    var html = '<div class="row"><div class="col-12">';
    $.each(alertas, function (i, a) {
        var sevClass = a.severidad === 'Alta' ? 'alta' : a.severidad === 'Media' ? 'media' : 'baja';
        var sevIcon = iconoPhSeguro(a.icono,
            a.severidad === 'Alta' ? 'ph-warning-circle' : a.severidad === 'Media' ? 'ph-warning' : 'ph-info');
        html += `
            <div class="alert-card alert-severity-${sevClass}">
                <div class="d-flex gap-3">
                    <div class="flex-shrink-0">
                        <i class="ph ${sevIcon} fs-3 ${a.severidad === 'Alta' ? 'text-danger' : a.severidad === 'Media' ? 'text-warning' : 'text-info'}"></i>
                    </div>
                    <div class="flex-grow-1">
                        <div class="d-flex justify-content-between">
                            <h6 class="fw-semibold mb-1">${escapeHtml(a.tipo)}</h6>
                            <span class="badge bg-${a.severidad === 'Alta' ? 'danger' : a.severidad === 'Media' ? 'warning' : 'info'}">${escapeHtml(a.severidad || 'Info')}</span>
                        </div>
                        <p class="mb-1">${escapeHtml(a.mensaje)}</p>
                        ${a.recomendacion ? `<small class="text-muted"><i class="ph ph-lightbulb me-1"></i> ${escapeHtml(a.recomendacion)}</small>` : ''}
                    </div>
                </div>
            </div>
        `;
    });
    html += '</div></div>';

    $('#alertasContent').html(html);
}

// ============================================================
// 9. HISTORIAL MULTI-CAMPAÑA
// ============================================================

function renderizarHistorial(historial) {
    if (!historial || historial.length === 0) {
        $('#historialContent').html('<p class="text-muted text-center py-4">Sin historial multi-campaña disponible.</p>');
        return;
    }

    var html = '';
    $.each(historial, function (i, h) {
        var expanded = i === 0 ? 'show' : '';
        html += `
            <div class="history-campaign">
                <div class="history-campaign-header" data-action="toggle-historial">
                    <div class="d-flex align-items-center gap-3">
                        <i class="ph ph-caret-right fs-5 transition-rotate"></i>
                        <div>
                            <h6 class="fw-semibold mb-0">${escapeHtml(h.campania)}</h6>
                            <small class="text-muted">${escapeHtml(h.cultivo || 'Sin cultivo')} · ${escapeHtml(h.cantidadLabores)} labores</small>
                        </div>
                    </div>
                    <div class="text-end">
                        <small class="text-muted d-block">Rend: ${formatNum(h.rendimientoTonHa, 2) || '-'} tn/ha</small>
                        <small class="text-muted">Costo: ${formatMoney(h.costoTotalARS)}</small>
                    </div>
                </div>
                <div class="history-campaign-body" style="display: ${expanded ? 'block' : 'none'};">
                    <div class="row g-2">
                        <div class="col-md-6">
                            <strong>Labores:</strong> ${h.cantidadLabores}
                        </div>
                        <div class="col-md-3">
                            <strong>Rendimiento:</strong> ${formatNum(h.rendimientoTonHa, 2) || '-'} tn/ha
                        </div>
                        <div class="col-md-3">
                            <strong>Costo Total:</strong> ${formatMoney(h.costoTotalARS)}
                        </div>
                    </div>
                </div>
            </div>
        `;
    });

    $('#historialContent').html(html);
}

function toggleHistorial(el) {
    var body = $(el).next('.history-campaign-body');
    var icon = $(el).find('.ph-caret-right');
    body.slideToggle(200);
    icon.toggleClass('rotate-90');
}

// ============================================================
// 10. COMPARATIVA ENTRE CAMPOS
// ============================================================

function cargarCamposComparativa(campoActualNombre) {
    $.ajax({
        url: '/Campo/GetAll',
        type: 'GET',
        success: function (result) {
            if (result.success) {
                var select = $('#selectCampoComparativa');
                select.empty().append('<option value="">Seleccione un campo...</option>');
                $.each(result.listObject, function (index, campo) {
                    // Skip the current campo (same as principal)
                    if (campoActualNombre && campo.nombre === campoActualNombre) return;
                    select.append($('<option>', {
                        value: campo.id,
                        text: campo.nombre
                    }));
                });
                select.prop('disabled', false);
            }
        }
    });
}

function renderizarComparativa() {
    if (!reporteData) {
        $('#comparativaContent').html('<p class="text-muted text-center py-4">Primero genere el reporte principal.</p>');
        return;
    }

    var campoPrincipal = reporteData.resumenEjecutivo ? reporteData.resumenEjecutivo.campo : 'Campo actual';

    var html = `
        <div class="mb-4">
            <div class="row g-3 align-items-end">
                <div class="col-md-6">
                    <label class="form-label fw-semibold">
                        <i class="ph ph-map-pin me-1"></i> Campo Actual
                    </label>
                    <input type="text" class="form-control" value="${escapeHtml(campoPrincipal)}" readonly disabled>
                </div>
                <div class="col-md-6">
                    <label for="selectCampoComparativa" class="form-label fw-semibold">
                        <i class="ph ph-arrows-left-right me-1"></i> Campo a Comparar
                    </label>
                    <select class="form-select" id="selectCampoComparativa" disabled>
                        <option value="">Seleccione un campo...</option>
                    </select>
                </div>
            </div>
        </div>
        <div id="comparativaResult">
            <p class="text-muted text-center py-4">
                <i class="ph ph-arrows-left-right display-6 d-block mb-2"></i>
                Seleccione un segundo campo para comparar sus KPIs.
            </p>
        </div>
    `;

    $('#comparativaContent').html(html);

    // Load campos
    cargarCamposComparativa(campoPrincipal);

    // Event: change comparativa campo
    $('#selectCampoComparativa').on('change', function () {
        var idCampoSecundario = parseInt($(this).val());
        if (idCampoSecundario) {
            cargarComparativa(idCampoSecundario);
        } else {
            $('#comparativaResult').html(`
                <p class="text-muted text-center py-4">
                    <i class="ph ph-arrows-left-right display-6 d-block mb-2"></i>
                    Seleccione un segundo campo para comparar sus KPIs.
                </p>
            `);
        }
    });
}

function cargarComparativa(idCampoSecundario) {
    var idCampoPrincipal = currentCampoId;
    var idCampania = parseInt($('#selectCampania').val()) || null;

    $('#comparativaResult').html(`
        <div class="text-center py-4">
            <div class="spinner-border text-primary mb-3" role="status">
                <span class="visually-hidden">Cargando...</span>
            </div>
            <p class="text-muted">Cargando datos comparativos...</p>
        </div>
    `);

    $.ajax({
        url: '/Reporte/GetComparativa',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify({
            idCampoPrincipal: idCampoPrincipal,
            idCampoSecundario: idCampoSecundario,
            idCampania: idCampania
        }),
        success: function (result) {
            if (result.success && result.object) {
                renderizarComparativaResult(result.object);
            } else {
                $('#comparativaResult').html(`
                    <div class="alert alert-warning">
                        <i class="ph ph-warning me-1"></i> ${escapeHtml(result.message || 'Error al cargar la comparativa')}
                    </div>
                `);
            }
        },
        error: function () {
            $('#comparativaResult').html(`
                <div class="alert alert-danger">
                    <i class="ph ph-warning-circle me-1"></i> Error al conectar con el servidor
                </div>
            `);
        }
    });
}

function renderizarComparativaResult(comp) {
    if (!comp || !comp.campoPrincipal) {
        $('#comparativaResult').html('<p class="text-muted text-center py-4">Sin datos de comparativa.</p>');
        return;
    }

    var p = comp.campoPrincipal;
    var s = comp.campoSecundario;
    var hasSecundario = s && s.nombre;

    var html = '';

    // KPI Comparison Cards
    var kpis = [
        { label: 'Superficie (ha)', icon: 'ph-ruler', pVal: formatNum(p.superficieHa, 1), sVal: hasSecundario ? formatNum(s.superficieHa, 1) : '-',
          pWinner: hasSecundario && p.superficieHa > s.superficieHa, sWinner: hasSecundario && s.superficieHa > p.superficieHa },
        { label: 'Cultivo Principal', icon: 'ph-tree', pVal: p.cultivoPrincipal || 'N/A', sVal: hasSecundario ? (s.cultivoPrincipal || 'N/A') : '-',
          pWinner: false, sWinner: false },
        { label: 'Costo Total (ARS)', icon: 'ph-coins', pVal: formatMoney(p.costoTotalARS), sVal: hasSecundario ? formatMoney(s.costoTotalARS) : '-',
          pWinner: hasSecundario && p.costoTotalARS < s.costoTotalARS, sWinner: hasSecundario && s.costoTotalARS < p.costoTotalARS },
        { label: 'Costo x Ha (ARS)', icon: 'ph-currency-dollar', pVal: formatMoney(p.costoPorHaARS), sVal: hasSecundario ? formatMoney(s.costoPorHaARS) : '-',
          pWinner: hasSecundario && p.costoPorHaARS < s.costoPorHaARS, sWinner: hasSecundario && s.costoPorHaARS < p.costoPorHaARS },
        { label: 'Rendimiento (tn/ha)', icon: 'ph-trend-up', pVal: formatNum(p.rendimientoTonHa, 2) || '-', sVal: hasSecundario ? (formatNum(s.rendimientoTonHa, 2) || '-') : '-',
          pWinner: hasSecundario && (p.rendimientoTonHa || 0) > (s.rendimientoTonHa || 0), sWinner: hasSecundario && (s.rendimientoTonHa || 0) > (p.rendimientoTonHa || 0) },
        { label: 'Rentabilidad (%)', icon: 'ph-percent', pVal: p.rentabilidadProyectada != null ? p.rentabilidadProyectada + '%' : '-', sVal: hasSecundario ? (s.rentabilidadProyectada != null ? s.rentabilidadProyectada + '%' : '-') : '-',
          pWinner: hasSecundario && (p.rentabilidadProyectada || 0) > (s.rentabilidadProyectada || 0), sWinner: hasSecundario && (s.rentabilidadProyectada || 0) > (p.rentabilidadProyectada || 0) },
        { label: 'Labores', icon: 'ph-list-bullets', pVal: p.cantidadLabores, sVal: hasSecundario ? s.cantidadLabores : '-',
          pWinner: false, sWinner: false },
        { label: 'Alertas', icon: 'ph-warning-circle', pVal: p.cantidadAlertas, sVal: hasSecundario ? s.cantidadAlertas : '-',
          pWinner: hasSecundario && p.cantidadAlertas < s.cantidadAlertas, sWinner: hasSecundario && s.cantidadAlertas < p.cantidadAlertas }
    ];

    // Estado general colors
    var pEstadoColor = p.estadoGeneral === 'Excelente' ? '#28a745' : p.estadoGeneral === 'Bueno' ? '#17a2b8' : p.estadoGeneral === 'Regular' ? '#ffc107' : '#dc3545';
    var sEstadoColor = s && s.estadoGeneral === 'Excelente' ? '#28a745' : s && s.estadoGeneral === 'Bueno' ? '#17a2b8' : s && s.estadoGeneral === 'Regular' ? '#ffc107' : '#dc3545';

    html += `
        <div class="d-flex align-items-center gap-2 mb-3">
            <span class="badge bg-primary">${escapeHtml(p.nombre)}</span>
            <i class="ph ph-arrows-left-right text-muted"></i>
            ${hasSecundario ? `<span class="badge bg-secondary">${escapeHtml(s.nombre)}</span>` : '<span class="text-muted">(sin comparación)</span>'}
        </div>

        <div class="table-responsive">
            <table class="table table-hover table-bordered">
                <thead class="table-light">
                    <tr>
                        <th style="width: 30%;">Métrica</th>
                        <th style="width: 35%;" class="text-center text-primary">${escapeHtml(p.nombre)}</th>
                        ${hasSecundario ? `<th style="width: 35%;" class="text-center text-secondary">${escapeHtml(s.nombre)}</th>` : ''}
                    </tr>
                </thead>
                <tbody>
                    ${kpis.map(function (k) {
                        var pClass = k.pWinner ? 'comparativa-ganador' : '';
                        var sClass = k.sWinner ? 'comparativa-ganador' : '';
                        return `<tr>
                            <td><i class="ph ${k.icon} me-2 text-muted"></i>${k.label}</td>
                            <td class="text-center fw-semibold ${pClass}">${escapeHtml(k.pVal)}</td>
                            ${hasSecundario ? `<td class="text-center fw-semibold ${sClass}">${escapeHtml(k.sVal)}</td>` : ''}
                        </tr>`;
                    }).join('')}
                    <tr>
                        <td><i class="ph ph-shield-check me-2 text-muted"></i>Estado General</td>
                        <td class="text-center fw-semibold"><span class="badge" style="background: ${pEstadoColor};">${escapeHtml(p.estadoGeneral || 'N/A')}</span></td>
                        ${hasSecundario ? `<td class="text-center fw-semibold"><span class="badge" style="background: ${sEstadoColor};">${escapeHtml(s.estadoGeneral || 'N/A')}</span></td>` : ''}
                    </tr>
                </tbody>
            </table>
        </div>
    `;

    // Cost breakdown comparison
    if (hasSecundario) {
        var costItems = [
            { label: 'Siembra', pVal: p.desgloseCostos ? p.desgloseCostos.siembraARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.siembraARS : 0 },
            { label: 'Fertilización', pVal: p.desgloseCostos ? p.desgloseCostos.fertilizacionARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.fertilizacionARS : 0 },
            { label: 'Pulverización', pVal: p.desgloseCostos ? p.desgloseCostos.pulverizacionARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.pulverizacionARS : 0 },
            { label: 'Riego', pVal: p.desgloseCostos ? p.desgloseCostos.riegoARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.riegoARS : 0 },
            { label: 'Cosecha', pVal: p.desgloseCostos ? p.desgloseCostos.cosechaARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.cosechaARS : 0 },
            { label: 'Monitoreo', pVal: p.desgloseCostos ? p.desgloseCostos.monitoreoARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.monitoreoARS : 0 },
            { label: 'Análisis Suelo', pVal: p.desgloseCostos ? p.desgloseCostos.analisisSueloARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.analisisSueloARS : 0 },
            { label: 'Otras Labores', pVal: p.desgloseCostos ? p.desgloseCostos.otrasLaboresARS : 0, sVal: s.desgloseCostos ? s.desgloseCostos.otrasLaboresARS : 0 }
        ];

        html += `
            <h6 class="fw-semibold mt-4 mb-3"><i class="ph ph-coins me-1"></i> Comparativa de Costos (ARS)</h6>
            <div class="table-responsive">
                <table class="table table-sm table-hover">
                    <thead class="table-light">
                        <tr>
                            <th>Rubro</th>
                            <th class="text-end text-primary">${escapeHtml(p.nombre)}</th>
                            <th class="text-end text-secondary">${escapeHtml(s.nombre)}</th>
                            <th class="text-end">Diferencia</th>
                        </tr>
                    </thead>
                    <tbody>
                        ${costItems.map(function (item) {
                            var diff = item.pVal - item.sVal;
                            var diffCls = diff > 0 ? 'text-danger' : diff < 0 ? 'text-success' : '';
                            var diffStr = diff === 0 ? '-' : (diff > 0 ? '+' : '') + formatMoney(diff);
                            var pWinner = item.pVal < item.sVal;
                            var sWinner = item.sVal < item.pVal;
                            return `<tr>
                                <td>${item.label}</td>
                                <td class="text-end ${pWinner ? 'comparativa-ganador' : ''}">${formatMoney(item.pVal)}</td>
                                <td class="text-end ${sWinner ? 'comparativa-ganador' : ''}">${formatMoney(item.sVal)}</td>
                                <td class="text-end fw-semibold ${diffCls}">${diffStr}</td>
                            </tr>`;
                        }).join('')}
                    </tbody>
                </table>
            </div>
        `;

        // Rendimiento histórico comparison
        if ((p.rendimientoHistorico && p.rendimientoHistorico.length > 0) ||
            (s.rendimientoHistorico && s.rendimientoHistorico.length > 0)) {
            html += `
                <h6 class="fw-semibold mt-4 mb-3"><i class="ph ph-trend-up me-1"></i> Comparativa de Rendimiento Histórico</h6>
                <div class="row">
                    <div class="col-12">
                        <div class="chart-container"><canvas id="chartComparativaRendimiento" height="250"></canvas></div>
                    </div>
                </div>
            `;
        }
    }

    $('#comparativaResult').html(html);

    // Render rendimiento histórico chart if both have data
    if (hasSecundario && s && s.rendimientoHistorico && s.rendimientoHistorico.length > 0) {
        renderComparativaRendimientoChart(p, s);
    }
}

function renderComparativaRendimientoChart(p, s) {
    var ctx = document.getElementById('chartComparativaRendimiento');
    if (!ctx) return;

    // Merge all campaign labels from both campos
    var allCampanias = [];
    var pData = {};
    var sData = {};

    if (p.rendimientoHistorico) {
        $.each(p.rendimientoHistorico, function (i, r) {
            if (allCampanias.indexOf(r.campania) === -1) allCampanias.push(r.campania);
            pData[r.campania] = r.rendimientoTonHa || 0;
        });
    }
    if (s.rendimientoHistorico) {
        $.each(s.rendimientoHistorico, function (i, r) {
            if (allCampanias.indexOf(r.campania) === -1) allCampanias.push(r.campania);
            sData[r.campania] = r.rendimientoTonHa || 0;
        });
    }

    allCampanias.sort();

    if (charts.comparativaRendimiento) charts.comparativaRendimiento.destroy();

    charts.comparativaRendimiento = new Chart(ctx, {
        type: 'bar',
        data: {
            labels: allCampanias,
            datasets: [
                {
                    label: p.nombre,
                    data: allCampanias.map(function (c) { return pData[c] || 0; }),
                    backgroundColor: 'rgba(13, 110, 253, 0.6)',
                    borderColor: 'rgba(13, 110, 253, 1)',
                    borderWidth: 1,
                    borderRadius: 4
                },
                {
                    label: s.nombre,
                    data: allCampanias.map(function (c) { return sData[c] || 0; }),
                    backgroundColor: 'rgba(108, 117, 125, 0.6)',
                    borderColor: 'rgba(108, 117, 125, 1)',
                    borderWidth: 1,
                    borderRadius: 4
                }
            ]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            plugins: {
                legend: { position: 'top' },
                tooltip: {
                    callbacks: {
                        label: function (ctx) {
                            return ctx.dataset.label + ': ' + ctx.parsed.y.toFixed(2) + ' tn/ha';
                        }
                    }
                }
            },
            scales: {
                y: {
                    beginAtZero: true,
                    title: { display: true, text: 'tn/ha' }
                }
            }
        }
    });
}

// ============================================================
// HELP MODAL
// ============================================================

function mostrarAyudaReporte() {
    var modal = new bootstrap.Modal(document.getElementById('ayudaModal'));
    modal.show();
}

// ============================================================
// EXPORT PDF (all tabs using html2canvas + jsPDF)
// ============================================================

function exportarPDF() {
    if (!reporteData) {
        mostrarMensaje('Primero genere el reporte', 'warning');
        return;
    }

    // Show a loading message
    var btn = document.getElementById('btnExportarPdfCampo');
    var originalHtml = btn.innerHTML;
    btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span> Generando PDF...';
    btn.disabled = true;

    // Ensure all tabs are rendered (briefly show each to trigger any chart renders)
    var tabs = document.querySelectorAll('#reporteTabs button');
    var currentActive = document.querySelector('#reporteTabs button.active');

    // We need html2canvas and jsPDF - check they're loaded
    if (typeof html2canvas === 'undefined' || typeof jspdf === 'undefined') {
        mostrarMensaje('Error al cargar las librerías de PDF. Intente nuevamente.', 'error');
        btn.innerHTML = originalHtml;
        btn.disabled = false;
        return;
    }

    // Helper to get a Promise that resolves with a canvas of an element
    function captureElement(element) {
        return html2canvas(element, {
            scale: 2,
            useCORS: true,
            logging: false,
            backgroundColor: '#ffffff',
            windowHeight: element.scrollHeight,
            windowWidth: element.scrollWidth
        });
    }

    // Build PDF: capture the header + each section
    var { jsPDF } = jspdf;
    var pdf = new jsPDF('p', 'mm', 'a4');
    var pageWidth = pdf.internal.pageSize.getWidth();
    var pageHeight = pdf.internal.pageSize.getHeight();

    var yPos = 10;

    // Add title
    pdf.setFontSize(16);
    pdf.setTextColor(0, 102, 204);
    pdf.text('Informe Integral del Campo', pageWidth / 2, yPos, { align: 'center' });
    yPos += 8;

    pdf.setFontSize(10);
    pdf.setTextColor(100);
    pdf.text('Campo: ' + (reporteData.resumenEjecutivo ? reporteData.resumenEjecutivo.campo : ''), pageWidth / 2, yPos, { align: 'center' });
    yPos += 6;

    // 1. Capture Resumen Ejecutivo (always visible)
    var resumenEl = document.getElementById('resumenEjecutivoContent');

    if (!resumenEl) {
        pdf.save('Informe_Campo.pdf');
        btn.innerHTML = originalHtml;
        btn.disabled = false;
        return;
    }

    captureElement(resumenEl).then(function (rCanvas) {
        var rImgData = rCanvas.toDataURL('image/png');
        var rImgWidth = pageWidth - 20;
        var rImgHeight = (rCanvas.height * rImgWidth) / rCanvas.width;

        if (rImgHeight + yPos > pageHeight - 10) {
            pdf.addPage();
            yPos = 10;
        }

        pdf.addImage(rImgData, 'PNG', 10, yPos, rImgWidth, rImgHeight);
        yPos += rImgHeight + 10;

        // 2. Temporarily show all hidden tab-panes for capture, then restore
        var tabContents = document.querySelectorAll('.tab-pane');
        var hiddenStates = [];

        tabContents.forEach(function (tab) {
            var isHidden = tab.classList.contains('fade') && !tab.classList.contains('show') && tab.style.display !== 'block';
            hiddenStates.push({
                element: tab,
                originalDisplay: tab.style.display,
                originalPosition: tab.style.position,
                originalLeft: tab.style.left,
                originalVisibility: tab.style.visibility,
                wasHidden: isHidden
            });
            if (isHidden) {
                tab.style.display = 'block';
                tab.style.position = 'absolute';
                tab.style.left = '-9999px';
                tab.style.visibility = 'hidden';
            }
        });

        // Force layout recalc and wait for charts
        document.body.offsetHeight;
        var waitTime = tabContents.length > 0 ? 300 : 0;

        setTimeout(function () {
            // Now capture each tab content
            var tabPromises = [];
            var tabNames = [];

            tabContents.forEach(function (tab) {
                var tabId = tab.id;
                var tabName = tabId.replace('-content', '').replace('-', ' ');
                tabName = tabName.charAt(0).toUpperCase() + tabName.slice(1);
                tabNames.push(tabName);
                tabPromises.push(captureElement(tab));
            });

            // Restore hidden states immediately after starting captures
            hiddenStates.forEach(function (state) {
                state.element.style.display = state.originalDisplay || '';
                state.element.style.position = state.originalPosition || '';
                state.element.style.left = state.originalLeft || '';
                state.element.style.visibility = state.originalVisibility || '';
            });

            Promise.all(tabPromises).then(function (tabCanvases) {
                for (var i = 0; i < tabCanvases.length; i++) {
                    var tCanvas = tabCanvases[i];
                    var tImgData = tCanvas.toDataURL('image/png');
                    var tImgWidth = pageWidth - 20;
                    var tImgHeight = (tCanvas.height * tImgWidth) / tCanvas.width;

                    // Add page for each tab
                    pdf.addPage();
                    yPos = 10;

                    // Tab title
                    pdf.setFontSize(14);
                    pdf.setTextColor(0, 102, 204);
                    pdf.text(tabNames[i], pageWidth / 2, yPos, { align: 'center' });
                    yPos += 8;

                    // Limit image height per page, split if needed
                    var maxImgHeight = pageHeight - yPos - 10;
                    if (tImgHeight > maxImgHeight) {
                        var scale = maxImgHeight / tImgHeight;
                        tImgWidth = tImgWidth * scale;
                        tImgHeight = tImgHeight * scale;
                    }

                    pdf.addImage(tImgData, 'PNG', 10, yPos, tImgWidth, tImgHeight);
                }

                // Save the PDF
                pdf.save('Informe_Campo_' + (reporteData.resumenEjecutivo ? reporteData.resumenEjecutivo.campo.replace(/\s+/g, '_') : 'reporte') + '.pdf');
                btn.innerHTML = originalHtml;
                btn.disabled = false;
                mostrarMensaje('PDF generado correctamente', 'success');
            }).catch(function (err) {
                console.error('Error capturing tab contents:', err);
                mostrarMensaje('Error al generar el PDF: ' + err.message, 'error');
                btn.innerHTML = originalHtml;
                btn.disabled = false;
            });
        }, waitTime);
    }).catch(function (err) {
        console.error('Error generating PDF:', err);
        mostrarMensaje('Error al generar el PDF: ' + err.message, 'error');
        btn.innerHTML = originalHtml;
        btn.disabled = false;
    });
}

// ============================================================
// UTILITY FUNCTIONS
// ============================================================

function formatNum(val, decimals) {
    if (val == null || isNaN(val)) return '-';
    decimals = decimals || 0;
    return Number(val).toLocaleString('es-AR', {
        minimumFractionDigits: decimals,
        maximumFractionDigits: decimals
    });
}

function formatMoney(val) {
    if (val == null || isNaN(val)) return '-';
    return '$ ' + Number(val).toLocaleString('es-AR', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
}

function formatMoneyUSD(val) {
    if (val == null || isNaN(val)) return '-';
    return 'USD ' + Number(val).toLocaleString('es-AR', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
}

function formatDate(dateStr) {
    if (!dateStr) return '-';
    var d = new Date(dateStr);
    if (isNaN(d.getTime())) return dateStr;
    var day = String(d.getDate()).padStart(2, '0');
    var month = String(d.getMonth() + 1).padStart(2, '0');
    var year = d.getFullYear();
    return day + '/' + month + '/' + year;
}


function mostrarMensaje(mensaje, tipo) {
    if (typeof toastr !== 'undefined') {
        var texto = escapeHtml(mensaje);
        if (tipo === 'error') toastr.error(texto);
        else if (tipo === 'warning') toastr.warning(texto);
        else toastr.info(texto);
    } else {
        alert(mensaje);
    }
}

// ============================================================
// Helper: Fecha por defecto para capas satelitales (FASE 0)
// ============================================================
// Devuelve la fecha actual en formato YYYY-MM-DD.
// El frontend SIEMPRE debe pasar una fecha explícita al proxy.
// Nunca se usa "latest" o valores dinámicos para asegurar
// caché determinístico en disco y browser.
// ============================================================
function obtenerFechaSateliteDefecto() {
    var hoy = new Date();
    var year = hoy.getFullYear();
    var month = String(hoy.getMonth() + 1).padStart(2, '0');
    var day = String(hoy.getDate()).padStart(2, '0');
    return year + '-' + month + '-' + day;
}
