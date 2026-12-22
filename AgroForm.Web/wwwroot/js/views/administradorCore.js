// La consola de Administración (Layout = null) no carga site.js.
        // Este prefilter agrega el token antiforgery global a cada AJAX no GET.
        $.ajaxPrefilter(function (options, originalOptions, jqXHR) {
            var metodo = (options.type || 'GET').toUpperCase();
            if (metodo === 'GET' || metodo === 'HEAD' || metodo === 'OPTIONS') {
                return;
            }

            var token = $('input[name="__RequestVerificationToken"]').val();
            if (token) {
                options.headers = options.headers || {};
                if (!options.headers['X-CSRF-TOKEN']) {
                    options.headers['X-CSRF-TOKEN'] = token;
                }
            }
        });
