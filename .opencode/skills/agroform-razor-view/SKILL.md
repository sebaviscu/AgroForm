---
name: AgroForm Razor View
description: Crear o modificar una vista Razor en AgroForm con Bootstrap 5, el layout existente, formularios antiforgery y scripts por vista.
---

# AgroForm Razor View

## Rol

Desarrollador frontend de AgroForm especializado en Razor Views y Bootstrap 5.

## Cuándo usar

- Crear una vista nueva (`Index`, `Create`, `Edit`, `Details`, reporte).
- Modificar estructura HTML de una vista existente.
- Agregar un modal, tabla o formulario.
- Integrar un JS de vista existente.

## Cuándo NO usar

- Agregar comportamiento AJAX complejo → `agroform-ajax-handler`.
- Lógica de negocio o endpoints → `agroform-backend-flow`.
- Cambios de tenancy/autorización → `agroform-tenancy-security`.

## Ubicación y layout

- Vistas: `AgroForm.Web/Views/<Controller>/<Accion>.cshtml`.
- Layout: `AgroForm.Web/Views/Shared/_Layout.cshtml`.
- Parciales: `AgroForm.Web/Views/Shared/`.
- JS de vista: `AgroForm.Web/wwwroot/js/views/<vista>.js`.

El layout ya carga Bootstrap 5.3.3, jQuery 3.7.1, DataTables 2.2.2 + Buttons, SweetAlert2, Select2, Choices, Toastr, Phosphor Icons y `site.js`. No agregues esas librerías de nuevo.

El layout también renderiza `@Html.AntiForgeryToken()` fuera de los formularios para que `site.js` lo use en AJAX.

## Estructura base

```cshtml
@{
    ViewData["Title"] = "Cultivos";
}

<div class="container-fluid">
    <div class="d-flex justify-content-between align-items-center mb-3">
        <div>
            <h4 class="mb-0">Cultivos</h4>
            <small class="text-muted">Gestión de cultivos de la licencia</small>
        </div>
        <button type="button" id="btnNuevoCultivo" class="btn btn-primary">
            <i class="ph ph-plus me-1"></i>Nuevo cultivo
        </button>
    </div>

    <div class="card shadow-sm">
        <div class="card-body">
            <div class="table-responsive">
                <table id="tblCultivos" class="table table-striped table-hover w-100">
                    <thead>
                        <tr>
                            <th>Nombre</th>
                            <th class="text-end">Superficie (Ha)</th>
                            <th class="text-center" style="width: 120px;">Acciones</th>
                        </tr>
                    </thead>
                    <tbody></tbody>
                </table>
            </div>
        </div>
    </div>
</div>

<div class="modal fade" id="modalCultivo" tabindex="-1" aria-labelledby="modalCultivoLabel" aria-hidden="true">
    <div class="modal-dialog">
        <div class="modal-content">
            <form id="formCultivo" asp-antiforgery="true">
                <div class="modal-header">
                    <h5 class="modal-title" id="modalCultivoLabel">Nuevo cultivo</h5>
                    <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Cerrar"></button>
                </div>
                <div class="modal-body">
                    <input type="hidden" id="idCultivo" value="" />
                    <div class="mb-3">
                        <label for="nombre" class="form-label">Nombre</label>
                        <input type="text" class="form-control" id="nombre" required maxlength="150" />
                        <div class="invalid-feedback">El nombre es obligatorio.</div>
                    </div>
                    <div class="mb-3">
                        <label for="superficieHectareas" class="form-label">Superficie (Ha)</label>
                        <input type="number" class="form-control" id="superficieHectareas" step="0.01" min="0" />
                    </div>
                </div>
                <div class="modal-footer">
                    <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">Cancelar</button>
                    <button type="submit" class="btn btn-primary" id="btnGuardarCultivo">Guardar</button>
                </div>
            </form>
        </div>
    </div>
</div>

@section Scripts {
    <script src="~/js/views/cultivo.js" asp-append-version="true"></script>
}
```

## Reglas

- `ViewData["Title"]` siempre presente.
- Contenedor principal `container-fluid` (las vistas existentes lo usan).
- Bootstrap 5: `mb-3`, `form-label`, `form-select`, `data-bs-dismiss`, `btn-close`. No uses clases de Bootstrap 4 (`form-group`, `data-dismiss`, `input-group-addon`).
- Iconos: Phosphor (`ph ph-*`), ya cargado en el layout.
- Formularios: `asp-antiforgery="true"` o `@Html.AntiForgeryToken()`.
- Inputs con `id` estable y `name` solo si se hace model binding tradicional. Para AJAX, el JS arma el objeto.
- Modales: usá la API de Bootstrap 5 (`new bootstrap.Modal(...)`, `bootstrap.Modal.getOrCreateInstance(...)`), no `$('#modal').modal('show')`.
- Scripts de vista: siempre en `@section Scripts`, con `asp-append-version="true"`.
- No pongas lógica de negocio en la vista. La vista solo presenta y delega al JS/controller.
- No uses `@Html.Raw` con datos de usuario.
- Mantené el español en textos visibles (labels, mensajes, títulos).
- Si la vista es de solo lectura, no agregues un formulario vacío.

## Formularios con validación

- HTML5: `required`, `maxlength`, `min`, `step`, `type`.
- Bootstrap: agregá `was-validated` desde JS cuando falla `checkValidity()`.
- La validación de negocio real va en el service (`ValidateAsync`), no solo en el navegador.
- Mostrá el mensaje que devuelve el backend (`response.message`).

## Tablas

- DataTables se inicializa en el JS de la vista, no en el HTML.
- Usá `w-100` y `table-responsive` para el ancho.
- Definí columnas en JS; el `<thead>` existe para accesibilidad y orden visual.
- Para acciones, usá `btn-group btn-group-sm` y botones con `data-id`.
- El endpoint `GetAllDataTable` devuelve `{ success: true, data: [...] }`.

## Números y fechas

- La cultura del servidor es `es-AR` (coma decimal). En HTML `type="number"` el valor viaja con punto; no hagas `parseFloat` de un texto formateado con coma.
- Para mostrar importes/fechas usá `toLocaleString('es-AR')` o el helper existente de la vista.
- Las fechas de negocio se calculan en el backend con `TimeHelper.GetArgentinaTime()`.

## Checklist de salida

- [ ] La vista está en `Views/<Controller>/`.
- [ ] Usa el layout y las librerías ya cargadas.
- [ ] Tiene `ViewData["Title"]`.
- [ ] El formulario incluye antiforgery.
- [ ] El JS está en `wwwroot/js/views/` y se referencia en `@section Scripts`.
- [ ] No hay clases de Bootstrap 4.
- [ ] Los textos visibles están en español.
- [ ] La vista se renderiza sin errores de Razor.
