$(document).ready(function() {
        // Inicializar popovers automáticamente
        var popoverTriggerList = [].slice.call(document.querySelectorAll('[data-bs-toggle="popover"]'));
        var popoverList = popoverTriggerList.map(function (popoverTriggerEl) {
            return new bootstrap.Popover(popoverTriggerEl);
        });

        $('#btnObtenerCotizacion').on('click', function () {
            $('#loadingCotizacion').show();
            $('#divCotizaciones').hide();

            $.ajax({
                url: '/Moneda/ActualizarCotizacion/',
                type: 'POST',
                success: function (response) {

                    $('#loadingCotizacion').hide();
                    $('#divCotizaciones').show();

                    if (response.success) {
                        $('#txtNombreCotizacion').text('COTIZACIÓN ' + response.object.nombreUpper);
                        $('#txtCotizacion').text('$ '+ response.object.tipoCambioReferencia);
                        $('#txtFechaCorizacion').text(response.object.fechaActualizadfo);
                    }
                },
                error: function (error) {
                    mostrarMensaje('Error al conectar con el servidor', 'error');
                }
            });
        });

                cargarCampos();

        function cargarCampos() {
            $.ajax({
                url: '/Campo/GetByCampania',
                type: 'GET',
                success: function(result) {
                    if (result.success && result.listObject) {
                        var menu = $('#filtroCampoMenu');
                        menu.find('.filtro-campo:not([data-campo-id="0"])').remove();

                        var menuActividad = $('#filtroCampoActividadMenu');
                        menuActividad.find('.filtro-campo-actividad:not([data-campo-id="0"])').remove();

                        result.listObject.forEach(function(campo) {
                            var $link = $('<a>', {
                                class: 'dropdown-item filtro-campo',
                                href: '#',
                                text: campo.nombre || ''
                            }).attr('data-campo-id', campo.id);

                            var $linkActividad = $('<a>', {
                                class: 'dropdown-item filtro-campo-actividad',
                                href: '#',
                                text: campo.nombre || ''
                            }).attr('data-campo-id', campo.id);

                            menu.append($('<li>').append($link));
                            menuActividad.append($('<li>').append($linkActividad));
                        });
                    }
                },
                error: function(error) {
                    console.error('Error al cargar campos:', error);
                }
            });
        }
    });
