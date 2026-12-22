if ('serviceWorker' in navigator) {
    window.addEventListener('load', function () {
        navigator.serviceWorker.register('/sw.js')
            .then(function (registration) {
                console.log('ServiceWorker registrado con éxito: ', registration.scope);
            })
            .catch(function (error) {
                console.log('Error registrando ServiceWorker: ', error);
            });
    });
}
