# Runbook de onboarding de asesor y portal del productor

- **Objetivo:** dar de alta un cliente de la cartera de un asesor/empresa, asignarle campos y usuarios de solo lectura (`Productor`/`Lectura`), verificar el acceso al portal autenticado `/Portal/MiPortal`, gestionar descargas PDF y revocar o dejar expirar enlaces públicos.
- **Audiencia:** Administrador de la licencia, soporte/onboarding, SuperAdmin y operación.
- **Alcance:** cartera (`ClienteAsesor`), marca visual por licencia y por cliente, branding de emails transaccionales, roles `Productor`/`Lectura`/`Contador`, portal autenticado y portal público con token.
- **Documentos relacionados:** `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`, `docs/adr/0004-branding-por-cliente-y-emails.md`, `docs/produccion/runbook-despliegue.md`, `docs/producto/implementacion-fase-2-2026-12-26.md`.
- **Regla:** este runbook describe el comportamiento implementado. La marca por cliente (B5) y el branding de emails (B6) están implementados (ADR 0004); la validación real de envíos con Resend corresponde a D3/UAT. No promete facturación ARCA (ver ADR 0003).

> **Aislamiento:** todo ocurre dentro de la licencia (tenant). Un cliente, campo, lote, campaña, reporte o usuario de otra licencia no se ve ni se puede asignar. El alcance por cliente de un usuario `Productor`/`Lectura` sale del claim `ClienteAsesor` emitido por el servidor en el login, nunca de un parámetro del navegador.

---

## 1. Roles que intervienen

| Rol | Qué puede hacer en este flujo |
|---|---|
| **Administrador** | Configurar la marca de la licencia, crear/editar/dar de baja clientes de la cartera, asignar/quitar campos, crear/editar usuarios y asignarles cliente, crear/listar/revocar enlaces públicos, exportar contabilidad. |
| **SuperAdmin** | Igual que Administrador con bypass de autorización; habitualmente opera simulando una licencia. |
| **Operador** | Opera labores, gastos, stock, etc.; no administra cartera, marca, usuarios ni enlaces (los endpoints de escritura de cartera son sólo Administrador). |
| **Contador** | Lectura de datos de negocio y exportación contable (`/ExportContable/Index`); no administra cartera ni accede a `MiPortal`. |
| **Productor / Lectura** | Acceso de solo lectura acotado a su cliente. Al iniciar sesión, `Home/Index` lo redirige a `/Portal/MiPortal`. Sólo puede usar endpoints marcados `[PermiteLecturaAcotada]` (portal, lecturas acotadas de cartera/reportes y logout); el resto responde 403. |

Los roles de licencia asignables son `Administrador`, `Operador`, `Productor`, `Lectura` y `Contador`. `SuperAdmin` no se asigna desde una licencia.

---

## 2. Prerrequisitos

- [ ] Licencia activa (para el paquete comercial de asesor se recomienda plan **Asesor/Empresa**; el límite de usuarios del plan se aplica al crear usuarios).
- [ ] Un usuario **Administrador** de la licencia con el que operar.
- [ ] Campos cargados en la licencia y, para el portal, al menos un **lote** de ese campo en la **campaña** que se quiere consultar.
- [ ] Si se va a usar marca blanca: el plan debe permitir marca del asesor (`PermiteMarcaAsesor`). En Plan Gratuito la marca está bloqueada y se usa RindeCampo.
- [ ] `App:PublicBaseUrl` configurada con la URL pública HTTPS (por ejemplo `https://app.rindecampo...`) si se van a generar enlaces públicos.

---

## 3. Paso 1 — Configurar la marca visual de la licencia (opcional)

1. Ingresar como Administrador y abrir **Administración → Marca del asesor** (`/MarcaAsesor/Index`).
2. Completar:
   - **Nombre comercial** (obligatorio, hasta 150 caracteres).
   - **Email de contacto** y **teléfono** (opcionales, validados).
   - **Color primario / secundario** en formato `#RGB` o `#RRGGBB` (se normalizan a mayúsculas; los colores demasiado claros se descartan para uso visual).
   - **Texto de pie** (opcional, hasta 500 caracteres, sin caracteres de control).
   - **Logo** PNG, JPG/JPEG o WebP, hasta **512 KB**, validado por contenido (magic bytes) y extensión.
3. Guardar y verificar en el portal/PDF que se aplica la marca. Si no hay marca o el plan no la permite, se muestra el fallback de **RindeCampo**.

**Dónde se aplica:** PDF de cierre de campaña, PDF de orden de trabajo, `/Portal/Ver/{token}`, `/ReporteCompartido/Ver/{token}` y `/Portal/MiPortal` (colores como variables CSS seguras, logo y pie escapado). También se aplica a emails transaccionales de **alertas** y **avisos de suscripción**: nombre visible `"{asesor} vía RindeCampo"`, colores, logo y pie escapados, manteniendo el dominio verificado `Email:FromAddress`; la activación pública de cuenta usa la marca RindeCampo (ver ADR 0004).

---

## 4. Paso 2 — Alta y asignación de clientes de la cartera

1. Abrir **Administración → Clientes del asesor** (`/ClienteAsesor/Index`).
2. Clic en **Nuevo cliente** y completar:

| Campo | Regla |
|---|---|
| Nombre | Obligatorio; hasta 200 caracteres; único entre clientes **activos** de la licencia (sin distinguir mayúsculas). |
| CUIT | Opcional; sólo números y guiones; hasta 20 caracteres. |
| Contacto | Opcional; hasta 200 caracteres. |
| Email | Opcional; formato de email válido, hasta 200 caracteres. |
| Teléfono | Opcional; hasta 50 caracteres. |
| Activo | Por defecto sí. |
| Observaciones | Opcional; hasta 1000 caracteres. |

3. Guardar.
4. En la fila del cliente, abrir **Campos** (o el botón equivalente de la grilla) y asignar los campos de la licencia que corresponden a ese cliente:
   - **Asignar** vincula el campo seleccionado al cliente (`Campo.IdClienteAsesor`). Un campo pertenece a un solo cliente a la vez: si estaba asignado a otro cliente de la misma licencia, se reasigna.
   - **Quitar** desasigna el campo del cliente (queda sin cliente).
   - La grilla muestra la cantidad de campos y la superficie total asignada.
5. Repetir con un segundo cliente si se quiere validar aislamiento (por ejemplo, Cliente A con Campo A y Cliente B con Campo B).

6. **Marca propia del cliente (opcional, B5):** en la fila del cliente, clic en **Marca** (solo Administrador/SuperAdmin). Se configura nombre comercial, contacto, colores, texto de pie y logo con las mismas reglas de la marca de licencia. La marca del cliente se aplica **solo si el alcance es exclusivo de ese cliente** (campaña/campo exclusivo en portal público, MiPortal o PDF de cierre/orden); en campañas compartidas se usa la marca de la licencia y, si no hay, RindeCampo. Requiere `PermiteMarcaAsesor` (Plan Gratuito bloquea guardar y usar; fallback RindeCampo).

> **Baja lógica:** **Dar de baja** un cliente lo marca `Activo = false`; conserva historial, campos asignados y no borra datos. No permite asignarlo a usuarios nuevos. Para cortar el acceso de un usuario existente, ver sección 7.

---

## 5. Paso 3 — Crear el usuario y asignarle el cliente

El alta de usuarios de licencia se hace desde `/Usuario/Index` (pantalla de Administrador; también se llega por URL directa si el menú no muestra el acceso en el entorno).

1. Clic en **Nuevo Usuario** y completar:
   - Nombre y email (el email es único a nivel global; se normaliza a minúsculas).
   - Teléfono (opcional).
   - **Rol:** `Productor` o `Lectura` para acceso acotado al portal; `Contador` para lectura + exportación contable; `Administrador`/`Operador` para operación.
   - Estado activo.
   - **Contraseña** y confirmación (mínimo 8 caracteres según validación del alta).
2. Si el rol es `Productor` o `Lectura`, aparece el campo **Cliente del asesor** (obligatorio en la UI): seleccionar un cliente **activo** de la cartera. La lista se carga con los clientes activos de la licencia (`/ClienteAsesor/Listar?activo=true`).
3. Guardar. El alta respeta el límite de usuarios del plan contratado.
4. Para un usuario existente:
   - Al editar el usuario y elegir `Productor`/`Lectura`, seleccionar el cliente activo y guardar. Si se cambia el rol a uno no acotado, el cliente se limpia.
   - También existe el endpoint `POST /Usuario/AsignarClienteAsesor` (sólo Administrador) que exige un cliente activo y un usuario `Productor`/`Lectura`.
   - Un `Productor`/`Lectura` sin cliente asignado **falla cerrado**: sus consultas quedan vacías / `NOT_FOUND` y no debe usarse así en producción.
5. Todo cambio de rol, estado, email o cliente asignado invalida la sesión del usuario (`ISesionInvalidacionService`). La revalidación de la cookie está cacheada hasta 60 segundos; si el usuario sigue operando con la sesión anterior, pedirle cerrar sesión y volver a entrar o esperar ese margen.

---

## 6. Paso 4 — Acceso y uso de `/Portal/MiPortal`

1. El usuario `Productor`/`Lectura` inicia sesión en `/Access/Login` con su email y contraseña.
2. El login lo redirige a `Home/Index`, que para estos roles redirige a `/Portal/MiPortal`.
3. En `MiPortal`:
   - Se listan sólo las campañas que tienen lotes de campos asignados a **su** `ClienteAsesor`.
   - Puede cambiar de campaña con el selector (`?idCampania=...`); una campaña ajena o inexistente devuelve 404.
   - Ve de solo lectura: lotes/cultivos del cliente, labores, consumos, ventas, compras/gastos y cierre **según la regla de campaña compartida** (siguiente punto), con la marca del cliente si la campaña es exclusiva, o la marca de la licencia si es compartida, siempre que el plan permita `PermiteMarcaAsesor`.
   - El botón **Cerrar sesión** hace logout normal.
4. **Regla de campaña compartida:** si la campaña tiene lotes de otros clientes (no es exclusiva del cliente del usuario), `MiPortal` oculta gastos/compras/cierre de nivel campaña y muestra sólo lotes/labores/consumos/ventas del cliente. El PDF de cierre sólo está disponible si la campaña es **exclusiva** del cliente y existe reporte de cierre.
5. **Descarga PDF:** cuando `cierre.PdfDisponible` es verdadero aparece **Descargar PDF del cierre** (`GET /Portal/DescargarMiPortal/{idCampania}`). Genera el PDF con la marca del cliente (campaña exclusiva) o de la licencia, y el reporte de cierre existente. Si la campaña es compartida, no hay reporte o la campaña no pertenece al cliente, responde 404.
6. **Cabeceras y límites:** `MiPortal` y la descarga exigen sesión, aplican rate limit `Portal` y envían `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow`, `Referrer-Policy: no-referrer` y `X-Content-Type-Options: nosniff`.
7. **Alcance de lectura acotada:** el filtro global `SoloLecturaAcotadaFilter` bloquea estos roles en cualquier endpoint no marcado explícitamente; no pueden escribir ni abrir pantallas administrativas aunque conozcan la URL.

---

## 7. Paso 5 — Portal público por enlace (opcional)

El portal público es un enlace de solo lectura **sin login**, pensado para compartir con un productor que no tiene usuario. Lo administra sólo Administrador/SuperAdmin.

1. Abrir **Administración → Portal público** (`/Portal/Index`).
2. Completar:
   - **Campaña** (obligatoria).
   - **Campo** (opcional): si se elige, el portal muestra sólo ese campo (lotes, labores, consumos y ventas del campo). Si se elige campo, el enlace **no** permite descargar PDF (el PDF es de cierre de campaña).
   - **Vigencia en días:** entre 1 y 365; por defecto 30 o el valor de `PortalPublico:ExpiracionDias`.
3. Clic en **Generar enlace público** (`POST /Portal/Crear`). Se muestra la URL completa una sola vez:
   `https://<App:PublicBaseUrl>/Portal/Ver/<token>`
   - El token es aleatorio de 256 bits; en la base se guarda sólo su hash SHA-256. **No se puede recuperar después**; si se pierde, crear uno nuevo y revocar el anterior.
   - Si `App:PublicBaseUrl` no está configurada o no es válida, la creación falla con error de configuración (`503`).
4. El enlace público:
   - Se abre en `/Portal/Ver/{token}` con rate limit `Portal` y cabeceras `no-store`, `noindex`, `no-referrer`.
   - Muestra el resumen de la campaña (o del campo si se restringió) con la marca del cliente si toda la campaña o el campo pertenecen exclusivamente a un cliente de la cartera; en caso contrario, con la marca de la licencia (o RindeCampo).
   - Si el enlace es de campaña (sin campo), ofrece la descarga de PDF en `/Portal/Descargar/{token}` cuando existe reporte de cierre.
   - Actualiza `UltimoAcceso` al abrirse.
5. En la grilla **Enlaces generados** se ve estado (`Activo`, `Expirado`, `Revocado`), fechas y último acceso. Se puede filtrar por campaña y refrescar.

---

## 8. Revocación y expiración

### 8.1 Usuarios del portal autenticado

| Acción | Efecto |
|---|---|
| **Desactivar el usuario** (`Usuario/Update` con `Activo=false` o `Delete`) | Invalida la sesión y rechaza el login siguiente. Es la forma recomendada de revocar acceso. |
| **Cambiar el rol** (por ejemplo a `Lectura`/`Administrador`/`Contador`) o **cambiar el cliente asignado** | Invalida la sesión y ajusta el alcance. Si se cambia a un rol no acotado, deja de usar `MiPortal`. |
| **Dar de baja lógica al cliente** (`ClienteAsesor/Delete`) | Impide asignarlo a usuarios nuevos y conserva datos/historial, pero **por sí sola no invalida** las sesiones de usuarios ya asignados. Para revocar el acceso, desactivar o reasignar a los usuarios del cliente. |
| **Quitar todos los campos del cliente** | El usuario deja de ver campañas/lotes de esos campos; no reemplaza la desactivación del usuario si se busca cortar el acceso total. |

### 8.2 Enlaces públicos

- **Revocar:** en `/Portal/Index`, botón **Revocar** (`POST /Portal/Revocar`) sobre un enlace activo. Queda `Revocado=true` con fecha y el token deja de resolver de inmediato (`404` genérico).
- **Expirar:** al llegar `FechaExpiracion` (hora de Argentina) el enlace deja de funcionar y se muestra como `Expirado`. La vigencia por defecto se configura con `PortalPublico:ExpiracionDias` (1–365; valor por defecto 30) y se puede fijar por enlace al crearlo.
- **Rotación:** no se puede "renovar" el mismo token; crear un enlace nuevo y revocar el anterior.
- **Buenas prácticas:** usar la vigencia mínima necesaria, no publicar enlaces en canales abiertos, revocar cuando termina la relación o el productor obtiene acceso autenticado.

---

## 9. Checklist de verificación del onboarding

Con dos clientes de prueba (A y B) y campos separados:

- [ ] Cliente A creado y activo, con Campo A asignado; Cliente B creado y activo, con Campo B asignado.
- [ ] Usuario `Productor` de A creado con Cliente A asignado (y otro usuario de B si se prueba aislamiento).
- [ ] Al iniciar sesión, el usuario A llega a `/Portal/MiPortal` y ve sólo campañas/lotes de A; B no aparece ni por URL (`404` en campaña/lote ajeno).
- [ ] En `/ClienteAsesor/Index`, A y B no ven datos de otra licencia; los endpoints de escritura rechazan a roles no autorizados.
- [ ] La marca del asesor (si el plan la permite) aparece en `MiPortal` y en el PDF; en Plan Gratuito se bloquea y se usa RindeCampo.
- [ ] Marca del Cliente A configurada: en campaña exclusiva de A aparece en `MiPortal`, PDF y portal público; en campaña compartida con B se usa la marca de la licencia; un cliente de otra licencia no se puede leer ni modificar por URL (`404`/`400`).
- [ ] Emails de alerta/suscripción muestran nombre/pie del asesor con `vía RindeCampo` en el remitente visible; activación pública usa RindeCampo (validación real de envío en D3).
- [ ] El PDF de `MiPortal` se descarga sólo para campaña exclusiva del cliente y con reporte de cierre; en campaña compartida no se ofrece y el endpoint devuelve 404.
- [ ] Enlace público de campaña generado: abre sin login, muestra la marca (cliente si es exclusiva, licencia si es compartida), permite PDF de cierre y figura en la grilla.
- [ ] revocar el enlace hace que `/Portal/Ver/{token}` y `/Portal/Descargar/{token}` devuelvan 404.
- [ ] Desactivar el usuario invalida su sesión (tras el margen de caché/relogin) y bloquea el login.
- [ ] Cabeceras `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow` y `X-Content-Type-Options: nosniff` presentes en `/Portal/Ver`, `/Portal/MiPortal` y descargas.

---

## 10. Troubleshooting

| Síntoma | Causa probable | Qué revisar / hacer |
|---|---|---|
| El usuario `Productor`/`Lectura` entra y `MiPortal` dice "No hay campañas disponibles" | No tiene cliente asignado o su cliente no tiene campos/lotes en ninguna campaña. | Verificar rol y cliente en `/Usuario/Index`; verificar que haya lotes de los campos asignados en la campaña. Reasignar si falta y pedir relogin. |
| `MiPortal` devuelve 404 al cambiar de campaña o al descargar PDF | La campaña no pertenece al cliente, el campo no pertenece al cliente, o la campaña es compartida y no hay PDF exclusivo; también si no existe reporte de cierre. | Confirmar asignación de campo/cliente, que la campaña tenga lotes del cliente y que exista reporte de cierre para campaña exclusiva. |
| Error 403 en pantallas normales con usuario Productor/Lectura | El rol es de solo lectura acotada y el endpoint no está marcado `[PermiteLecturaAcotada]`. | Es el comportamiento esperado. Usar `MiPortal`; para operar usar Administrador/Operador según corresponda. |
| El usuario cambió de cliente/rol y sigue viendo lo anterior | La cookie/sesión anterior sigue vigente hasta que se revalida (caché de hasta 60 s) o el navegador conserva sesión. | Cerrar sesión y volver a entrar; confirmar que el cambio se guardó (`InvalidarUsuario`). |
| La marca no aparece en PDF/portal | Plan sin `PermiteMarcaAsesor` (Gratuito), marca vacía, colores demasiado claros descartados o logo inválido; o se esperaba marca de cliente en una campaña compartida (por diseño usa la de licencia). | Revisar `/MarcaAsesor/Index`, la acción **Marca** del cliente en `/ClienteAsesor/Index`, el plan de la licencia y si la campaña/campo es exclusivo del cliente. En Gratuito es esperado el fallback RindeCampo. |
| El email no muestra la marca del asesor | Plan sin `PermiteMarcaAsesor`, flujo de activación pública (usa RindeCampo por diseño) o `Email:FromName` vacío. | Revisar marca/plan y `Email:FromName`; validar en D3 con credenciales reales de Resend. El dominio `From` no cambia. |
| No se puede crear el enlace público | `App:PublicBaseUrl` ausente/inválida o el campo no pertenece a la campaña. | Configurar `App:PublicBaseUrl` absoluta; verificar que el campo tenga lotes en la campaña elegida. |
| El enlace público da 404 | Token incorrecto/incompleto, enlace expirado o revocado, o PDF pedido sobre enlace con campo. | Ver estado en `/Portal/Index`; generar uno nuevo si corresponde; para PDF usar enlace de campaña sin campo. |
| La baja de un cliente no corta el portal de un usuario | La baja lógica del cliente no invalida sesiones existentes por sí sola. | Desactivar al usuario o reasignarlo/cambiar rol; revisar sesiones. |
| El administrador no encuentra el menú de usuarios | El acceso está disponible por URL `/Usuario/Index` para Administrador; el menú puede no mostrarlo. | Ingresar por URL con sesión de Administrador. |

---

## 11. Referencias

- `docs/adr/0002-cartera-asesor-y-white-label-fase-2.md`
- `docs/adr/0004-branding-por-cliente-y-emails.md`
- `docs/adr/0003-arca-facturacion-electronica.md`
- `docs/produccion/runbook-despliegue.md`
- `docs/produccion/index.md`
- `docs/producto/implementacion-fase-2-2026-12-26.md`
