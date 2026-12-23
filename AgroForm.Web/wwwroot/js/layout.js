// ===== FUNCIONES GLOBALES DEL LAYOUT =====

// Inicialización de configuración de moneda para la vista de usuario
$(document).ready(function () {
    // El manejo del tema ahora está centralizado en dark-theme.js (DarkTheme)
    // Cargar configuración de moneda al abrir el modal
    $('#configModal').on('show.bs.modal', function () {
        cargarConfiguracionMonedaModal();
    });
});

// Función para cargar configuración de moneda en el modal
function cargarConfiguracionMonedaModal() {
    $.ajax({
        url: '/Usuario/GetConfiguracionMoneda',
        type: 'GET',
        success: function(response) {
            if (response.success) {
                // Cargar dropdown de tipos de dólar
                var select = $('#tipoDolarModal');
                select.empty();
                select.append($('<option>').val('').text('Seleccione un tipo de dólar'));

                response.object.monedasDisponibles.forEach(function(moneda) {
                    // Construir la opción con DOM/jQuery para no interpretar el
                    // nombre de la moneda como HTML.
                    var $opcion = $('<option>').val(moneda.id).text(moneda.nombre);
                    if (moneda.id === response.object.idMonedaReferencia) {
                        $opcion.prop('selected', true);
                    }
                    select.append($opcion);
                });
            } else {
                mostrarMensaje(response.message || 'Error al cargar configuración', 'error');
            }
        },
        error: function() {
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}

// Función para guardar configuración de moneda desde el modal
function guardarConfiguracionMoneda() {
    var idMoneda = $('#tipoDolarModal').val();
    
    if (!idMoneda) {
        mostrarMensaje('Por favor seleccione un tipo de dólar', 'error');
        return;
    }

    mostrarLoading('Actualizando configuración...');

    $.ajax({
        url: '/Usuario/ActualizarMonedaReferencia',
        type: 'PUT',
        contentType: 'application/json',
        data: JSON.stringify(parseInt(idMoneda)),
        success: function(response) {
            cerrarAlertas();
            if (response.success) {
                mostrarMensaje(response.message, 'success');
                // Cerrar el modal
                const modal = bootstrap.Modal.getInstance(document.getElementById('configModal'));
                modal.hide();
                
                // Recargar la página después de un breve delay para actualizar el dashboard
                setTimeout(function() {
                    location.reload();
                }, 1000);
            } else {
                mostrarMensaje(response.message || 'Error al actualizar configuración', 'error');
            }
        },
        error: function() {
            cerrarAlertas();
            mostrarMensaje('Error al conectar con el servidor', 'error');
        }
    });
}

// Función para abrir modal de configuración
function abrirModalConfiguracion(event) {
    event.preventDefault();
    const modal = new bootstrap.Modal(document.getElementById('configModal'));
    modal.show();
}

// ===== FUNCIONES DE SIMULACIÓN =====

// Función para detener simulación
function detenerSimulacion() {
    mostrarConfirmacion(
        '¿Está seguro de que desea detener la simulación? Volverá a tener vista de Super Admin.',
        'Detener Simulación'
    ).then((result) => {
        if (result.isConfirmed) {
            $.ajax({
                url: '/Simulacion/DetenerSimulacion',
                type: 'POST',
                headers: {
                    'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    if (response.success) {
                        mostrarMensaje(response.message, 'success');
                        actualizarEstadoSimulacion();
                        // Volver a la vista de administrador
                        setTimeout(() => {
                            window.location.href = response.redirectUrl || '/Administrador/Index';
                        }, 800);
                    } else {
                        mostrarMensaje(response.message, 'error');
                    }
                },
                error: function (xhr, status, error) {
                    mostrarMensaje('Error al detener simulación: ' + (xhr.responseJSON?.message || error), 'error');
                }
            });
        }
    });
}

// Función para actualizar estado de simulación
function actualizarEstadoSimulacion() {
    $.ajax({
        url: '/Simulacion/GetEstadoSimulacion',
        type: 'GET',
        success: function (response) {
            if (response.isSimulating) {
                // Mostrar banner de simulación
                $('#bannerSimulacionContainer').removeClass('d-none');
                $('#licenciaSimulada').text(response.licenciaActual);
                $('#sidebar').addClass('simulating');
            } else {
                // Ocultar banner de simulación
                $('#bannerSimulacionContainer').addClass('d-none');
                $('#sidebar').removeClass('simulating');
            }
        },
        error: function () {
            console.error('Error al obtener estado de simulación');
        }
    });
}

// Verificar estado de simulación al cargar la página
$(document).ready(function() {
    actualizarEstadoSimulacion();
});

// ===== FUNCIONES DEL PERFIL =====

// Función para abrir el modal de perfil
function abrirModalPerfil(event) {
    event.preventDefault();

    const userId = document.body.dataset.userId || '';
    if (userId) {
        fetch(`/Access/GetUserProfile/${userId}`)
            .then(response => response.json())
            .then(data => {
                if (data.success) {
                    document.getElementById('usuarioId').value = data.data.id;
                    document.getElementById('nombre').value = data.data.nombre;
                    document.getElementById('email').value = data.data.email;
                    document.getElementById('phoneNumber').value = data.data.phoneNumber || '';

                    const modal = new bootstrap.Modal(document.getElementById('perfilModal'));
                    modal.show();
                } else {
                    toastr.error('Error al cargar el perfil del usuario');
                }
            })
            .catch(error => {
                console.error('Error:', error);
                toastr.error('Error al cargar el perfil del usuario');
            });
    }
}

// Función para guardar el perfil
function guardarPerfil() {
    const form = document.getElementById('perfilForm');

    if (!form.checkValidity()) {
        form.reportValidity();
        return;
    }

    const userId = document.getElementById('usuarioId').value;
    const perfilData = {
        id: parseInt(userId),
        nombre: document.getElementById('nombre').value,
        email: document.getElementById('email').value,
        phoneNumber: document.getElementById('phoneNumber').value
    };

    fetch('/Access/UpdateUserProfile', {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json',
            // El header configurado en Program.cs es X-CSRF-TOKEN, no
            // RequestVerificationToken.
            'X-CSRF-TOKEN': getCsrfToken()
        },
        body: JSON.stringify(perfilData)
    })
    .then(response => response.json())
    .then(data => {
        if (data.success) {
            toastr.success('Perfil actualizado correctamente');

            const modal = bootstrap.Modal.getInstance(document.getElementById('perfilModal'));
            modal.hide();

            setTimeout(() => {
                location.reload();
            }, 1000);
        } else {
            toastr.error(data.message || 'Error al actualizar el perfil');
        }
    })
    .catch(error => {
        console.error('Error:', error);
        toastr.error('Error al actualizar el perfil');
    });
}

// ===== BINDINGS DE LAYOUT =====
$(document).ready(function () {
    $('#btnGuardarPerfil').on('click', guardarPerfil);
    $('#btnGuardarConfiguracionMoneda').on('click', guardarConfiguracionMoneda);
    $('#btnDetenerSimulacion').on('click', function (e) {
        e.preventDefault();
        detenerSimulacion();
    });
    $('#linkAbrirPerfil').on('click', abrirModalPerfil);
    $('#linkAbrirConfiguracion').on('click', abrirModalConfiguracion);
    $(document).on('change', '#selectorMoneda', function () {
        if (typeof window.cambiarMoneda === 'function') {
            window.cambiarMoneda();
        }
    });

    // Trial License Banner
    $.ajax({
        url: '/Access/GetTrialLicenseInfo',
        type: 'GET',
        success: function (response) {
            var $banner = $('#trialBanner');
            if (response.success && response.esPrueba) {
                var $bannerText = $('#trialBannerText');
                var $bannerSubText = $('#trialBannerSubText');
                if (response.expirada) {
                    $bannerText.text('Licencia de prueba expirada');
                    $banner.addClass('trial-banner-expired');
                } else {
                    var dias = response.diasRestantes;
                    $bannerText.text('Licencia de prueba');
                    var subTexto = dias + ' d\u00eda' + (dias !== 1 ? 's' : '') + ' restante' + (dias !== 1 ? 's' : '');
                    $bannerSubText.text(subTexto);
                    $banner.removeClass('trial-banner-expired');
                }
                $banner.show();
            } else {
                $banner.hide();
            }
        },
        error: function () { }
    });
});

// ===== IDENTIDAD OFFLINE Y LIMPIEZA DE DATOS AL CERRAR SESIÓN =====

var NOMBRE_COOKIE_IDENTIDAD_OFFLINE = 'rindecampo_offline_identity';
var CLAVE_IDENTIDAD_OFFLINE = 'agroform-offline.identidad.v1';

function parsearEnteroPositivo(valor) {
    if (typeof valor === 'number') {
        return Number.isSafeInteger(valor) && valor > 0 ? valor : null;
    }
    if (typeof valor === 'string') {
        var texto = valor.trim();
        if (!/^[1-9]\d*$/.test(texto)) {
            return null;
        }
        var numero = Number(texto);
        return Number.isSafeInteger(numero) ? numero : null;
    }
    return null;
}

function leerIdentidadActualLayout() {
    try {
        if (!document.body || typeof document.body.getAttribute !== 'function') {
            return null;
        }
        var idLicencia = parsearEnteroPositivo(document.body.getAttribute('data-licencia-id'));
        var idUsuario = parsearEnteroPositivo(document.body.getAttribute('data-user-id'));
        var idCampania = parsearEnteroPositivo(document.body.getAttribute('data-campania-id'));
        if (idLicencia === null || idUsuario === null || idCampania === null) {
            return null;
        }
        return { idLicencia: idLicencia, idUsuario: idUsuario, idCampania: idCampania };
    } catch (error) {
        return null;
    }
}

function leerIdentidadOfflineLocal() {
    try {
        if (!window.localStorage) {
            return null;
        }
        var crudo = window.localStorage.getItem(CLAVE_IDENTIDAD_OFFLINE);
        if (!crudo) {
            return null;
        }
        var valor = JSON.parse(crudo);
        if (!valor || typeof valor !== 'object') {
            return null;
        }
        var idLicencia = parsearEnteroPositivo(valor.idLicencia);
        var idUsuario = parsearEnteroPositivo(valor.idUsuario);
        var idCampania = parsearEnteroPositivo(valor.idCampania);
        if (idLicencia === null || idUsuario === null || idCampania === null) {
            return null;
        }
        return { idLicencia: idLicencia, idUsuario: idUsuario, idCampania: idCampania };
    } catch (error) {
        return null;
    }
}

function escribirCookieIdentidadOffline(identidad) {
    try {
        var valor = identidad.idLicencia + '.' + identidad.idUsuario + '.' + identidad.idCampania;
        var seguro = window.location && window.location.protocol === 'https:' ? '; Secure' : '';
        document.cookie = NOMBRE_COOKIE_IDENTIDAD_OFFLINE + '=' + valor
            + '; Path=/; Max-Age=2592000; SameSite=Lax' + seguro;
    } catch (error) {
        // Sin cookies disponibles: la vista offline no podrá validar la identidad actual (fail-closed).
    }
}

function sincronizarIdentidadOfflineLayout() {
    var actual = leerIdentidadActualLayout();
    if (!actual) {
        // Identidad efectiva incompleta (p. ej. SuperAdmin sin licencia o campaña):
        // no se toca cookie/datos; login y /Offline/Index/Datos los actualizan.
        return;
    }
    escribirCookieIdentidadOffline(actual);
    var almacenada = leerIdentidadOfflineLocal();
    if (!almacenada) {
        return;
    }
    if (almacenada.idLicencia !== actual.idLicencia
        || almacenada.idUsuario !== actual.idUsuario
        || almacenada.idCampania !== actual.idCampania) {
        limpiarDatosOfflineLogout();
    }
}

function limpiarDatosOfflineLogout() {
    var tareas = [];
    try {
        var almacenLocal = window.localStorage;
        if (almacenLocal) {
            var claves = [];
            for (var i = 0; i < almacenLocal.length; i++) {
                var clave = almacenLocal.key(i);
                if (clave && clave.indexOf('agroform-offline') === 0) {
                    claves.push(clave);
                }
            }
            for (var j = 0; j < claves.length; j++) {
                almacenLocal.removeItem(claves[j]);
            }
        }
    } catch (error) {
        // Sin localStorage disponible: sigue con caches e IndexedDB.
    }

    if (window.caches && typeof window.caches.keys === 'function') {
        try {
            tareas.push(window.caches.keys().then(function (nombres) {
                return Promise.all(nombres
                    .filter(function (nombre) { return String(nombre).indexOf('agroform-offline-') === 0; })
                    .map(function (nombre) { return window.caches.delete(nombre); }));
            }).catch(function () {
                return null;
            }));
        } catch (error) {
            // Sin Cache Storage disponible: sigue con IndexedDB.
        }
    }

    if (window.indexedDB && typeof window.indexedDB.deleteDatabase === 'function') {
        tareas.push(new Promise(function (resolve) {
            var terminado = false;
            var temporizador = null;
            function finalizar() {
                if (terminado) {
                    return;
                }
                terminado = true;
                if (temporizador !== null && typeof clearTimeout === 'function') {
                    clearTimeout(temporizador);
                }
                resolve();
            }
            temporizador = setTimeout(finalizar, 1500);
            try {
                var solicitud = window.indexedDB.deleteDatabase('agroform-offline');
                solicitud.onsuccess = finalizar;
                solicitud.onerror = finalizar;
                solicitud.onblocked = finalizar;
            } catch (error) {
                finalizar();
            }
        }));
    }

    if (window.navigator && window.navigator.serviceWorker && window.navigator.serviceWorker.controller
        && typeof window.navigator.serviceWorker.controller.postMessage === 'function') {
        try {
            window.navigator.serviceWorker.controller.postMessage({ tipo: 'LIMPIAR_CACHE_OFFLINE' });
        } catch (error) {
            // El service worker puede no estar controlando la página.
        }
    }

    return Promise.all(tareas);
}

function obtenerFormulariosLogout() {
    var formularios = [];
    if (document.querySelectorAll) {
        var encontrados = document.querySelectorAll('form[action*="/Access/Logout"]');
        for (var i = 0; i < encontrados.length; i++) {
            if (formularios.indexOf(encontrados[i]) === -1) {
                formularios.push(encontrados[i]);
            }
        }
    }
    var porId = document.getElementById ? document.getElementById('logoutForm') : null;
    if (porId && formularios.indexOf(porId) === -1) {
        formularios.push(porId);
    }
    return formularios;
}

function interceptarLogoutOffline() {
    var formularios = obtenerFormulariosLogout();
    for (var i = 0; i < formularios.length; i++) {
        (function (formulario) {
            if (!formulario || !formulario.addEventListener) {
                return;
            }
            formulario.addEventListener('submit', function (evento) {
                evento.preventDefault();
                limpiarDatosOfflineLogout().then(function () {
                    formulario.submit();
                }, function () {
                    formulario.submit();
                });
            });
        })(formularios[i]);
    }
}

$(document).ready(function () {
    interceptarLogoutOffline();
    sincronizarIdentidadOfflineLayout();
});
