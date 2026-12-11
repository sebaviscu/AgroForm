// Configuración global de CSRF para AJAX
function getCsrfToken() {
    // El token de request viaja en el input oculto que genera
    // @Html.AntiForgeryToken(). La cookie de antiforgery es HttpOnly, así que
    // no se puede leer desde document.cookie.
    var input = document.querySelector('input[name="__RequestVerificationToken"]');
    if (input && input.value) return input.value;

    var name = 'X-CSRF-TOKEN';
    var value = '; ' + document.cookie;
    var parts = value.split('; ' + name + '=');
    if (parts.length === 2) return parts.pop().split(';').shift();
    return '';
}

$.ajaxPrefilter(function (options, originalOptions, jqXHR) {
    var csrfToken = getCsrfToken();
    if (csrfToken) {
        options.headers = options.headers || {};
        if (!options.headers['X-CSRF-TOKEN']) {
            options.headers['X-CSRF-TOKEN'] = csrfToken;
        }
    }
});

$(document).ready(function () {
    const $sidebar = $('#sidebar');
    const $content = $('#content');
    const $sidebarCollapse = $('#sidebarCollapse');
    const $sidebarCollapseMobile = $('#sidebarCollapseMobile');
    const $sidebarLogoText = $('.sidebar-logo-text');
    const $sidebarLogoIcon = $('.sidebar-logo-icon');
    const $sidebarOverlay = $('#sidebarOverlay');


    // Estado inicial - verificar si está en móvil
    function checkMobile() {
        return window.innerWidth < 992;
    }

    // Inicializar sidebar
    function initializeSidebar() {
        if (checkMobile()) {
            // En móvil: empezar cerrado
            $sidebar.removeClass('active mobile-active');
            $content.removeClass('active');
            $sidebarOverlay.removeClass('active');
            // Asegurar que el logo se vea
            $sidebarLogoText.show();
            $sidebarLogoIcon.show();
        } else {
            // En desktop: empezar abierto
            $sidebar.removeClass('mobile-active');
            $content.removeClass('active');
            $sidebarOverlay.removeClass('active');
            $sidebarLogoText.show();
            $sidebarLogoIcon.show();
        }
    }

    // Toggle sidebar for desktop
    $sidebarCollapse.on('click', function (e) {
        e.stopPropagation();
        if (!checkMobile()) {
            toggleSidebar();
        }
    });

    // Toggle sidebar for mobile
    $sidebarCollapseMobile.on('click', function (e) {
        e.stopPropagation();
        if (checkMobile()) {
            toggleMobileSidebar();
        } else {
            toggleSidebar();
        }
    });

    // Overlay click para móvil
    $sidebarOverlay.on('click', function () {
        if (checkMobile()) {
            closeMobileSidebar();
        }
    });

    // Close button en móvil
    $('#sidebarClose').on('click', function () {
        if (checkMobile()) {
            closeMobileSidebar();
        }
    });

    function toggleSidebar() {
        console.log('Toggling desktop sidebar');
        $sidebar.toggleClass('active');
        $content.toggleClass('active');

        // Ocultar/mostrar solo texto del logo cuando está colapsado
        if ($sidebar.hasClass('active')) {
            $sidebarLogoText.hide();
            // NO ocultar el icono del logo
        } else {
            $sidebarLogoText.show();
        }
    }

    function toggleMobileSidebar() {
        console.log('Toggling mobile sidebar');
        if ($sidebar.hasClass('mobile-active')) {
            closeMobileSidebar();
        } else {
            openMobileSidebar();
        }
    }

    function openMobileSidebar() {
        $sidebar.addClass('mobile-active');
        $sidebarOverlay.addClass('active');
        $('body').addClass('sidebar-open');
        // Asegurar que el logo se vea en móvil
        $sidebarLogoText.show();
        $sidebarLogoIcon.show();
    }

    function closeMobileSidebar() {
        $sidebar.removeClass('mobile-active');
        $sidebarOverlay.removeClass('active');
        $('body').removeClass('sidebar-open');
    }

    // Close sidebar when clicking outside on mobile
    $(document).on('click', function (event) {
        if (!checkMobile()) return;

        const isClickInsideSidebar = $sidebar.has(event.target).length > 0 || $sidebar.is(event.target);
        const isClickInsideToggle = $sidebarCollapseMobile.has(event.target).length > 0 || $sidebarCollapseMobile.is(event.target);
        const isClickInsideClose = $('#sidebarClose').has(event.target).length > 0 || $('#sidebarClose').is(event.target);

        if (!isClickInsideSidebar && !isClickInsideToggle && !isClickInsideClose && $sidebar.hasClass('mobile-active')) {
            closeMobileSidebar();
        }
    });

    // Close mobile sidebar when clicking on a link
    $sidebar.on('click', 'a', function (event) {
        if (checkMobile()) {
            // Si el enlace abre un submenu, no cerrar el sidebar
            if ($(this).hasClass('dropdown-toggle')) {
                event.stopPropagation();
                return;
            }
            closeMobileSidebar();
        }
    });


    // Handle window resize
    $(window).on('resize', function () {
        if (window.innerWidth >= 992) {
            // En desktop: cerrar modo móvil si está activo
            closeMobileSidebar();

            // Restaurar estado normal en desktop
            if (!$sidebar.hasClass('active')) {
                $sidebarLogoText.show();
                $sidebarLogoIcon.show();
            }
        } else {
            // En móvil: cerrar modo desktop si está activo
            $sidebar.removeClass('active');
            $content.removeClass('active');
            $sidebarLogoText.show();
            $sidebarLogoIcon.show();
        }
    });

    // Cerrar con ESC key
    $(document).on('keydown', function (e) {
        if (e.key === 'Escape' && checkMobile() && $sidebar.hasClass('mobile-active')) {
            closeMobileSidebar();
        }
    });

    // Inicializar estado al cargar
    initializeSidebar();
});

// ========== FUNCIONES DE UTILIDAD (se mantienen igual) ==========

/**
 * Escapa un valor dinámico antes de interpolarlo en HTML.
 * Convierte &, <, >, ", ' y ` a entidades para evitar XSS almacenado.
 * No usar con fragmentos de HTML estático de la UI.
 */
function escapeHtml(valor) {
    if (valor === null || valor === undefined) return '';
    return String(valor)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;')
        .replace(/`/g, '&#96;');
}

/**
 * Devuelve el color solo si es un hexadecimal válido (#rgb, #rgba, #rrggbb,
 * #rrggbbaa); si no, el valor por defecto. Se usa para interpolar colores en
 * atributos style, donde escapeHtml no alcanza.
 */
function colorHexSeguro(valor, porDefecto) {
    return /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/.test(valor || '')
        ? valor
        : (porDefecto === undefined ? '#6c757d' : porDefecto);
}

/**
 * Normaliza un nombre de icono Phosphor para interpolarlo en un atributo
 * class. Devuelve un icono válido (prefijo ph-) o el valor por defecto.
 */
function iconoPhSeguro(valor, porDefecto) {
    var icono = String(valor || '');
    if (icono.indexOf('ph-') !== 0) {
        icono = 'ph-' + icono;
    }
    return /^ph-[a-z0-9-]+$/i.test(icono) ? icono : (porDefecto || 'ph-info');
}

function mostrarConfirmacion(mensaje, titulo = 'Confirmar') {
    return Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'question',
        showCancelButton: true,
        confirmButtonColor: '#d33',
        cancelButtonColor: '#6c757d',
        confirmButtonText: '<i class="ph ph-check-circle me-1"></i> Sí, confirmar',
        cancelButtonText: '<i class="ph ph-x-circle me-1"></i> Cancelar',
        reverseButtons: true,
        customClass: {
            confirmButton: 'btn btn-danger',
            cancelButton: 'btn btn-secondary'
        }
    });
}

function mostrarExito(mensaje, titulo = 'Éxito') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'success',
        confirmButtonColor: '#198754',
        confirmButtonText: '<i class="ph ph-check-circle me-1"></i> Aceptar',
        timer: 2000,
        timerProgressBar: true
    });
}

function mostrarError(mensaje, titulo = 'Error') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'error',
        confirmButtonColor: '#dc3545',
        confirmButtonText: '<i class="ph ph-warning me-1"></i> Entendido'
    });
}

function mostrarInfo(mensaje, titulo = 'Información') {
    Swal.fire({
        title: escapeHtml(titulo),
        text: mensaje,
        icon: 'info',
        confirmButtonColor: '#0dcaf0',
        confirmButtonText: '<i class="ph ph-info me-1"></i> Entendido'
    });
}

function mostrarLoading(mensaje = 'Procesando...') {
    Swal.fire({
        title: escapeHtml(mensaje),
        allowOutsideClick: false,
        allowEscapeKey: false,
        allowEnterKey: false,
        didOpen: () => {
            Swal.showLoading();
        }
    });
}

function cerrarAlertas() {
    Swal.close();
}

function mostrarMensaje(mensaje, tipo) {
    // toastr interpreta el mensaje como HTML: se escapa para mostrar texto.
    var texto = escapeHtml(mensaje);
    if (tipo === 'success') {
        toastr.success(texto);
    } else {
        toastr.error(texto);
    }
}


function setSelectWhenReady(elementId, value) {

    const cleanId = elementId.replace(/^#/, '');
    const el = document.getElementById(cleanId);
    if (!el) return console.warn(`Elemento ${cleanId} no encontrado`);

    const instance = el._choicesInstance || el.choices; // fallback
    if (instance) {
        instance.removeActiveItems(); // limpia selección previa
        instance.setChoiceByValue(String(value));
    }
}

