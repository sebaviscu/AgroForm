---
name: AgroForm AJAX Handler
description: Crear o modificar un endpoint AJAX en AgroForm y su JavaScript con jQuery, DataTables, Bootstrap 5, GenericResponse y token antiforgery.
---

# AgroForm AJAX Handler

## Rol

Desarrollador full-stack del stack MVC de AgroForm, especializado en endpoints JSON y JavaScript con jQuery.

## Cuándo usar

- Nuevo endpoint AJAX (`GetAllDataTable`, `GetById`, `Create`, `Update`, `Delete`, acción custom).
- Nuevo JavaScript de vista que consume esos endpoints.
- Modificar un flujo AJAX existente.

## Cuándo NO usar

- Solo estructura Razor sin AJAX → `agroform-razor-view`.
- Lógica de negocio nueva → `agroform-backend-flow` primero.
- Cambios de autorización/tenancy → `agroform-tenancy-security`.

## Contrato de respuesta

Todos los endpoints de negocio devuelven `GenericResponse<T>`:

```csharp
public class GenericResponse<TObject>
{
    public bool Success { get; set; }
    public string? Message { get; set; }
    public TObject? Object { get; set; }
    public List<TObject>? ListObject { get; set; }
}
```

- Éxito con un registro: `Object`.
- Éxito con lista: `ListObject`.
- Error: `Success = false` + `Message`.
- DataTables espera `{ success: true, data: [...] }`; el genérico `GetAllDataTable` ya lo devuelve así.
- El JSON sale camelCase. En JS se lee `response.success`, `response.object`, `response.listObject`.

## Endpoint: GET para DataTables

```csharp
[HttpGet]
public virtual async Task<IActionResult> GetAllDataTable()
{
    var result = await _service.GetAllAsync();
    if (!result.Success)
        return BadRequest(result.ErrorMessage);

    var dataVM = Map<List<Cultivo>, List<CultivoVM>>(result.Data);

    return Json(new
    {
        success = true,
        data = dataVM
    });
}
```

## Endpoint: GET por id

```csharp
[HttpGet("{id}")]
public virtual async Task<IActionResult> GetById(int id)
{
    ValidarAutorizacion();

    var result = await _service.GetByIdAsync(id);
    if (!result.Success)
    {
        gResponse.Success = false;
        gResponse.Message = result.ErrorMessage;
        return NotFound(gResponse);
    }

    gResponse.Success = true;
    gResponse.Object = Map<Cultivo, CultivoVM>(result.Data!);
    gResponse.Message = "Registro encontrado";
    return Ok(gResponse);
}
```

## Endpoint: Create

```csharp
[HttpPost]
[ValidateAntiForgeryToken]
public virtual async Task<IActionResult> Create([FromBody] CultivoVM dto)
{
    var entity = Map<CultivoVM, Cultivo>(dto);
    var result = await _service.CreateAsync(entity);

    if (!result.Success)
    {
        gResponse.Success = false;
        gResponse.Message = result.ErrorMessage;
        return BadRequest(gResponse);
    }

    gResponse.Success = true;
    gResponse.Object = Map<Cultivo, CultivoVM>(result.Data!);
    gResponse.Message = "Registro creado correctamente";
    return Ok(gResponse);
}
```

Para `Update` usá `[HttpPut]` y `[ValidateAntiForgeryToken]`; para `Delete`, `[HttpDelete("{id}")]` y `[ValidateAntiForgeryToken]`.

## Reglas del endpoint

- Autorización: `[Authorize(AuthenticationSchemes = "AgroFormAuth")]` en el controller.
- Acciones sensibles: `ValidarAutorizacion(new[] { Roles.Administrador })`.
- Errores de negocio: `BadRequest(gResponse)`; no encontrado: `NotFound(gResponse)`; inesperado: `HandleException(ex, "mensaje", "Endpoint")`.
- No devuelvas `Exception.Message` crudo al cliente en endpoints nuevos; logueá el detalle y devolvé un mensaje claro.
- No aceptes `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el body.
- El service aplica el filtro de licencia. Si el endpoint usa una consulta directa, usá `GetQuery()`.
- `Create`/`Update` mapean con Mapster; no escribas mapeos manuales propiedad por propiedad salvo que haya una razón.

## JavaScript: estructura

Ubicación: `AgroForm.Web/wwwroot/js/views/<vista>.js`.

```javascript
var table;

$(document).ready(function () {
    inicializarDataTable();
    configurarEventos();
});

function inicializarDataTable() {
    table = $('#tblCultivos').DataTable({
        language: { url: '//cdn.datatables.net/plug-ins/2.2.2/i18n/es-ES.json' },
        ajax: {
            url: '/Cultivo/GetAllDataTable',
            type: 'GET',
            dataType: 'json',
            dataSrc: function (response) {
                return response.success ? response.data : [];
            }
        },
        columns: [
            { data: 'nombre' },
            { data: 'superficieHectareas', className: 'text-end' },
            {
                data: 'id',
                orderable: false,
                className: 'text-center',
                render: function (data) {
                    return `
                        <button type="button" class="btn btn-outline-primary btn-sm btn-edit" data-id="${data}">
                            <i class="ph ph-pencil"></i>
                        </button>
                        <button type="button" class="btn btn-outline-danger btn-sm btn-delete" data-id="${data}">
                            <i class="ph ph-trash"></i>
                        </button>`;
                }
            }
        ],
        order: [[0, 'asc']],
        pageLength: 25,
        responsive: true
    });
}
```

## JavaScript: guardar con antiforgery

`site.js` ya agrega `X-CSRF-TOKEN` a todos los `$.ajax` leyendo el input `__RequestVerificationToken` del layout. No agregues headers manuales salvo que tengas una razón; si lo hacés, el nombre correcto es `X-CSRF-TOKEN` (nunca `RequestVerificationToken`).

```javascript
function guardarCultivo() {
    var form = $('#formCultivo')[0];
    if (!form.checkValidity()) {
        form.classList.add('was-validated');
        return;
    }

    var datos = {
        id: $('#idCultivo').val() ? parseInt($('#idCultivo').val()) : 0,
        nombre: $('#nombre').val().trim(),
        superficieHectareas: $('#superficieHectareas').val()
            ? parseFloat($('#superficieHectareas').val())
            : null
    };

    var esEdicion = datos.id > 0;

    $.ajax({
        url: esEdicion ? '/Cultivo/Update' : '/Cultivo/Create',
        type: esEdicion ? 'PUT' : 'POST',
        contentType: 'application/json',
        data: JSON.stringify(datos),
        success: function (response) {
            if (response.success) {
                mostrarExito(response.message || 'Guardado correctamente');
                bootstrap.Modal.getOrCreateInstance(document.getElementById('modalCultivo')).hide();
                table.ajax.reload();
            } else {
                mostrarError(response.message || 'No se pudo guardar');
            }
        },
        error: function (xhr) {
            mostrarError(xhr.responseJSON?.message || 'Error al conectar con el servidor');
        }
    });
}
```

## JavaScript: eliminar

```javascript
function eliminarCultivo(id) {
    mostrarConfirmacion('¿Está seguro de que desea eliminar este registro?', 'Eliminar')
        .then(function (result) {
            if (!result.isConfirmed) return;

            $.ajax({
                url: '/Cultivo/Delete/' + id,
                type: 'DELETE',
                success: function (response) {
                    if (response.success) {
                        mostrarExito(response.message || 'Eliminado correctamente');
                        table.ajax.reload();
                    } else {
                        mostrarError(response.message || 'No se pudo eliminar');
                    }
                },
                error: function (xhr) {
                    mostrarError(xhr.responseJSON?.message || 'Error al conectar con el servidor');
                }
            });
        });
}
```

## Helpers globales

`wwwroot/js/site.js` expone:

- `mostrarConfirmacion(mensaje, titulo)`
- `mostrarExito(mensaje, titulo)`
- `mostrarError(mensaje, titulo)`
- `mostrarInfo(mensaje, titulo)`
- `mostrarLoading(mensaje)`
- `mostrarMensaje(mensaje, tipo)`

No dupliques estos helpers en la vista si ya existen. Si la vista ya define una versión local (por ejemplo `reporteCampos.js`), seguí la convención de esa vista.

## CSRF

- El layout incluye `@Html.AntiForgeryToken()` fuera de los formularios; `site.js` lo lee del input y lo envía en `X-CSRF-TOKEN`.
- La cookie de antiforgery es HttpOnly: no intentes leerla desde JavaScript.
- En formularios nativos, `asp-antiforgery="true"` o `@Html.AntiForgeryToken()`.
- Un `400` por antiforgery suele significar token ausente, vencido, cookie de sesión perdida o header con el nombre equivocado.

## Números

- El backend usa cultura `es-AR` (coma decimal). En `type="number"` el DOM usa punto; no parsees texto formateado con coma.
- Para mostrar importes usá `toLocaleString('es-AR')`.

## Checklist de salida

- [ ] El endpoint devuelve `GenericResponse` o el shape de DataTables.
- [ ] El controller tiene autorización y `[ValidateAntiForgeryToken]` en escrituras.
- [ ] El JS usa `$.ajax` (no `fetch` en código nuevo).
- [ ] El token se envía en `POST`/`PUT`/`DELETE` (por `site.js` o con `X-CSRF-TOKEN`).
- [ ] Los errores se muestran con los helpers existentes.
- [ ] La tabla se recarga después de guardar/eliminar.
- [ ] No se envían IDs de tenant desde el cliente.
- [ ] El build compila y el flujo se probó en el navegador o con un test.
