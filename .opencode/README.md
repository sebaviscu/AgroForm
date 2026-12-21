# OpenCode en AgroForm

Las skills y agentes de este directorio se descubren automáticamente al abrir OpenCode en la raíz del repo. No hace falta `opencode.json`.

## Skills

| Skill | Cuándo usarla |
| --- | --- |
| `agroform-backend-flow` | Endpoint CRUD, entidad, service, controller, consulta de negocio. |
| `agroform-razor-view` | Vista Razor, modal, tabla, formulario, layout. |
| `agroform-ajax-handler` | Endpoint AJAX y su JS con jQuery/DataTables/CSRF. |
| `agroform-tenancy-security` | Entidad/consulta/endpoint que toca licencia, campaña, auth o RLS. |
| `agroform-tests` | Tests unitarios, integración SQL/RLS o smoke E2E. |
| `agroform-sql-script` | Cambio de esquema, FK, índice, SP o RLS. |
| `agroform-debugging` | Bug, test rojo, 400/401/403/500, lista vacía o fuga de datos. |
| `agroform-code-review` | Revisión de un diff o cierre de una funcionalidad. |
| `agroform-release` | Cierre de release, `version.md`, publicación y despliegue. |

Se cargan solas cuando la tarea coincide; también podés pedir una explícitamente con `@agroform-backend-flow`.

## Agentes

| Agente | Modo | Uso |
| --- | --- | --- |
| `agroform-backend` | primario/subagente | Implementa backend multi-tenant. |
| `agroform-frontend` | primario/subagente | Implementa vistas Razor y JS. |
| `agroform-reviewer` | subagente | Revisa el diff sin editar, priorizando tenancy y seguridad. |
| `agroform-verifier` | subagente | Corre build/tests y reporta evidencia sin editar. |

Ejemplos:

```text
Usá agroform-backend para agregar el CRUD de X.
Usá agroform-frontend para la vista y el JS de X.
Usá agroform-reviewer para revisar el diff actual.
Usá agroform-verifier para correr build y los tests de X.
```

Los agentes heredan el modelo de la sesión. `agroform-reviewer` y `agroform-verifier` no pueden editar archivos.

## Reglas que aplican a todos

- `AGENTS.md` es el contrato del proyecto.
- No commitear, desplegar ni ejecutar DDL sobre bases existentes sin pedido explícito.
- Verificar con build y tests enfocados antes de declarar terminado.
- Reportar archivos tocados y comandos ejecutados.
- Al finalizar cada tarea, agregar la entrada correspondiente al log de cambios en `version.md`.
