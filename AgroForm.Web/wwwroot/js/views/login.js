$(function () {
    var $form = $('#loginForm');
    var $btn = $form.find('button[type="submit"]');

    $form.on('submit', function () {
        $btn.prop('disabled', true);
        $btn.html('<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span> Iniciando...');
    });

    if ($('.alert-danger').length > 0) {
        $btn.prop('disabled', false);
        $btn.html('<i class="ph ph-sign-in me-2"></i> Iniciar Sesión');
    }
});
