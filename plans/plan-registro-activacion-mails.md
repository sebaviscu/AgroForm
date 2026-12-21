# Plan: registro público, activación de cuenta y envío de mails

- **Fecha:** diciembre 2026
- **Estado:** implementado por fases, revisado y verificado
- **Alcance:** `AgroForm.Model`, `AgroForm.Data`, `AgroForm.Business`, `AgroForm.Web`, `Script SQL/`
- **Referencia de envío de mails:** proyecto `PointOfSale` (`D:\Repositorios\PointOfSale`), que ya resuelve Resend + auditoría de mails enviados.

## 1. Resumen

Un usuario se registra solo desde la web, se le crea una licencia gratuita y un usuario
Administrador sin confirmar, recibe un mail de activación y, al confirmar el email, puede
iniciar sesión. Todo mail enviado queda guardado en una tabla de auditoría `EmailEnviado`,
igual que en PointOfSale.

Decisiones principales:

1. **Resend por SMTP**, replicando el mecanismo probado de PointOfSale:
   `smtp.resend.com`, usuario `resend`, puerto 587 con SSL y API key como contraseña.
   No se agrega MailKit ni otro paquete: se usa `System.Net.Mail.SmtpClient` con el mismo
   patrón de timeout por `CancellationToken` que PointOfSale.
2. **`IEmailService` / `EmailService`** en `AgroForm.Business`, con un `SendEmail` común,
   plantillas HTML como métodos estáticos puros (testeables sin SMTP), layout común,
   versión texto plano + HTML (multipart/alternative), headers de Resend/entregabilidad,
   y auditoría en cada intento.
3. **Guardar los mails enviados en `EmailEnviado`**: misma estructura de columnas que
   PointOfSale (`Fecha`, `Tipo`, `Destinatarios`, `Asunto`, `CuerpoHtml`, `Estado`, `Error`,
   `Emisor`, `Referencia`) e índice por `Fecha`. Estados: `Enviado`, `Error`, `Omitido`.
4. **Sin outbox ni worker en esta etapa.** Se sigue el patrón de PointOfSale: envío directo
   y auditado; si Resend falla, queda `Error` en `EmailEnviado`, el registro no se cae y el
   usuario puede pedir reenvío. Si más adelante hace falta reintento garantizado, se puede
   sumar un outbox como evolución.
5. **Dos tablas nuevas**: `TokensUsuario` (tokens de activación, estricta de tenant y con
   RLS) y `EmailEnviado` (auditoría global de plataforma, sin RLS). Scripts SQL manuales,
   sin migraciones EF.

## 2. Punto de partida en AgroForm

- `Usuario` ya tiene `EmailConfirmed` (hoy no se valida en el login), `Activo`, `Rol` y
  `SuperAdmin`; el hash es PBKDF2 (`PasswordHasher`).
- `Licencia` ya tiene `EsPrueba` y `FechaFinPrueba`; `AccessController.Login` ya bloquea
  licencias inactivas o pruebas vencidas.
- `LicenciaService.CreateLicenseWithAdminAsync` ya crea licencia + admin + siembra
  `LicenciasCultivos` y `LicenciasCatalogos` (hoy solo desde el panel SuperAdmin).
- No hay registro público ni envío de mails. `Login.cshtml` tiene placeholders para
  "Contraseña olvidada" y "Contacta al administrador".
- Aislamiento fail-closed: los flujos anónimos (registro, activación) necesitan un
  `BeginSystemScope` acotado, como ya hace `UsuarioService.GetUserByEmailAsync`.
- Sin migraciones EF: los cambios de esquema van en `Script SQL/`; las entidades nuevas
  deben declarar contrato de tenancy y actualizar `rls_multitenancy.sql` cuando corresponde.

## 3. Qué se reutiliza de PointOfSale

| Pieza en PointOfSale | Adaptación en AgroForm |
| --- | --- |
| `PointOfSale.Business/Utilities/EmailService.cs` | `AgroForm.Business/Utilities/EmailService.cs`: `SendEmail` común, builders HTML estáticos, `LayoutEmail`, `HtmlToPlainText`, timeout 30 s con `CancellationToken`, headers, auditoría. |
| `Contracts/IEmailService.cs` | `AgroForm.Business/Contracts/IEmailService.cs` con métodos tipados: `EnviarActivacionCuenta`, `EnviarReenvioActivacion` (o mismo método), y a futuro `EnviarRecuperacionPassword`, `EnviarBienvenida`, etc. |
| `PointOfSale.Model/Auditoria/EmailEnviado.cs` | `AgroForm.Model/Auditoria/EmailEnviado.cs` con las mismas columnas y constantes de tipo/estado. Entidad `IGlobalEntity`. |
| `PointOfSale.Data/Auditoria/EmailAuditoriaRepository.cs` (ADO.NET, DB compartida) | `EmailAuditoriaService` en Business usando `IGenericRepository<EmailEnviado>` / `IUnitOfWork` (AgroForm no crea repositorios específicos). |
| `PointOfSale/Views/Tenants/MailsEnviados.cshtml` + `mailsEnviados.js` | Visor SuperAdmin "Mails enviados" en AgroForm (filtros por fecha/tipo/estado/texto, KPIs, detalle HTML en iframe `sandbox`). Implementado. |
| `SecuritySettings:ResendKey` | `Email:ResendKey` en AgroForm (secreto por user-secrets / `Email__ResendKey`). |
| `EntornoDemo:Activo` | `Email:OmitirEnvios` (o `Email:Deshabilitado`) para dev/pruebas: no abre SMTP y audita `Omitido`. |
| From hardcodeado `no-reply@integralshop.com.ar` | Configurable: `Email:FromAddress` y `Email:FromName` (dominio verificado en Resend). |
| Auditoría solo cuando se pasa `auditoriaTipo` | En AgroForm todos los envíos se auditan (los métodos tipados siempre pasan `Tipo`). |

Diferencias de contexto: PointOfSale usa DB compartida + DB por tenant y un repo ADO.NET;
AgroForm usa una sola base con RLS y EF. Por eso `EmailEnviado` es una tabla global de
plataforma (sin filtro de licencia ni RLS), accesible solo desde el panel SuperAdmin; no
se expone por controllers de tenant.

## 4. Registro público

**Página** `/Access/Registro` (Razor standalone, estilo `Login.cshtml`), enlazada desde la
landing y el login. Campos: nombre y apellido, email, contraseña + confirmación, razón
social / nombre del campo, teléfono (opcional), aceptación de términos.

**Backend** (`RegistroController` + `RegistroService` en Business, auto-registrado por la
convención `*Service`/`I*Service`), en una transacción y un `BeginSystemScope` acotado:

1. Normalizar email (`Trim().ToLowerInvariant()`). Normalizar también en el login.
2. Verificar email existente. Si existe o hay carrera contra `IX_Usuarios_Email`, responder
   siempre el mismo mensaje genérico (anti-enumeración).
3. Crear `Licencia` gratuita **sin vencimiento por ahora**: `Activo = true`,
   `TipoLicencia = Basica`, `EsPrueba = false`, `FechaFinPrueba = null`, `RazonSocial`,
   contacto. Los límites del plan gratuito se definirán más adelante.
4. Crear `Usuario` Administrador: `IdLicencia`, `Rol = Administrador`, `Activo = true`,
   `EmailConfirmed = false`, moneda `DolarOficial`.
5. Sembrar `LicenciasCultivos` y `LicenciasCatalogos`: extraer la lógica existente de
   `LicenciaService.CreateLicenseWithAdminAsync` a un helper compartido.
6. Generar token de activación (se guarda solo el hash) y confirmar transacción.
7. Después del commit, enviar el mail de activación con `IEmailService`. Si falla, se
   audita `Error`, se loguea y se responde igual el mensaje genérico: el alta ya quedó
   hecha y el usuario puede pedir reenvío.

**Respuesta:** "Revisá tu correo: te enviamos un enlace para activar tu cuenta". Sin
auto-login. Rate limit nuevo `"registro"` por IP en `Program.cs` y antiforgery global.

## 5. Token, activación y login

**Tabla `TokensUsuario`** (entidad `ITenantEntity` estricta, `IdLicencia` copiado del
usuario; RLS aplica FILTER/BLOCK/DELETE):

- `Id`, `IdLicencia`, `IdUsuario`, `Tipo`, `TokenHash`, `FechaCreacion`,
  `FechaExpiracion`, `FechaUso`.

**Token:** 32 bytes aleatorios con `RandomNumberGenerator`, Base64Url; en base solo SHA-256;
un solo uso; vencimiento configurable 1–168 h (default 24 h); tipo `ActivacionCuenta` (la misma
tabla sirve a futuro para `ResetPassword`).

**Link:** `App:PublicBaseUrl` + `/Access/Activar?token=...` (nunca el `Host` del request).

**Flujo:**

- `GET /Access/Activar?token=...` muestra una pantalla "Activar mi cuenta" con botón.
- `POST` (antiforgery) valida hash, vigencia, no usado y usuario sin confirmar; en una
  transacción marca `FechaUso`, `EmailConfirmed = true` e invalida otros tokens de
  activación pendientes. Redirige al login con mensaje de éxito.
- Consumir en POST evita que escáneres de links (Outlook Safe Links) quemen el token con
  un GET automático. Si se prefiere simplicidad, consumir en GET es aceptable pero tiene
  ese riesgo.

**Login** (`AccessController.Login`): tras validar contraseña, si `EmailConfirmed == false`
mostrar "Activá tu cuenta. Revisá tu correo o pedí un reenvío" sin crear cookie. Mantener
`Activo = true` y usar `EmailConfirmed` como compuerta separada.

**Reenvío:** `POST /Access/ReenviarActivacion` con rate limit por IP + cooldown por email
en `IMemoryCache` (mismo patrón que lockout del login), respuesta genérica, invalida token
anterior y envía un mail nuevo auditado.

**Cuerpo auditado (decisión confirmada):** `EmailEnviado.CuerpoHtml` guarda el HTML tal
cual se envió, igual que PointOfSale; por lo tanto el link con el token queda en la tabla
de auditoría. Se mitiga con vencimiento corto, un solo uso y acceso exclusivo SuperAdmin.
La activación se confirma con botón (POST) y luego se redirige al login.

## 6. Envío de mails con Resend + auditoría

### 6.1 `EmailService`

Implementación concreta en `AgroForm.Business/Utilities/EmailService.cs`:

- **SMTP Resend:** `smtp.resend.com`, puerto `587`, `EnableSsl = true`, usuario `resend`,
  contraseña `Email:ResendKey`. Timeout de 30 s con `CancellationTokenSource` +
  `SendMailAsync(mail, ct)` (el `SmtpClient.Timeout` no aplica al envío async).
- **Remitente:** `Email:FromAddress` con nombre visible `"AgroLab {origen}"`
  (p. ej. `AgroLab Activación`), configurable.
- **Multipart/alternative:** texto plano (`HtmlToPlainText`) + HTML (`AlternateViews`), como
  PointOfSale.
- **Headers:** `Reply-To` (`Email:ReplyTo`), `List-Unsubscribe` (`Email:ListUnsubscribe`,
  opcional), `X-Entity-Ref-ID = Guid.NewGuid()`.
- **Modo omitido:** si `Email:OmitirEnvios = true`, no abre SMTP y audita `Omitido` con
  motivo; útil para desarrollo, demo y tests.
- **Templates:** métodos estáticos puros (`ActivacionCuentaBody(...)`, `LayoutEmail(...)`)
  con HTML encoding de datos del usuario, botón principal, URL de respaldo, aviso de
  vencimiento y "si no fuiste vos, ignorá este mail".
- **Layout:** HTML autocontenido con estilos inline, colores AgroLab (`#198754` /
  `#20c997`), logo desde URL pública absoluta (`App:PublicBaseUrl/images/logo.png`), pie
  "correo automático, no responder".
- **Auditoría:** `SendEmail` llama a `EmailAuditoriaService.RegistrarAsync` en los tres
  desenlaces (`Enviado`, `Error`, `Omitido`). Si falla la escritura de auditoría, se
  loguea warning y no se rompe el envío. En `Error` se guarda el mensaje de excepción.
- **Errores:** el envío propaga la excepción al llamador (como PointOfSale); cada flujo
  decide si la captura (registro/reenvío: sí, respuesta genérica) o la propaga.

`IEmailService` expone métodos tipados por caso de uso, no un `SendEmail` genérico:

- `EnviarActivacionCuenta(string emailDestino, string nombre, string urlActivacion, int horasVigencia, string? referencia)`
- A futuro: `EnviarRecuperacionPassword`, `EnviarBienvenida`, `EnviarAvisoFinPrueba`.

### 6.2 Tabla `EmailEnviado`

Misma estructura que PointOfSale (script manual en `Script SQL/`):

| Columna | Tipo | Notas |
| --- | --- | --- |
| `Id` | `BIGINT IDENTITY` | PK |
| `Fecha` | `DATETIME2` | Hora argentina (`TimeHelper.GetArgentinaTime()`) |
| `Tipo` | `NVARCHAR(50)` | `ActivacionCuenta`, etc. (`TipoEmail`) |
| `Destinatarios` | `NVARCHAR(500)` | Separados por `; ` |
| `Asunto` | `NVARCHAR(300)` | |
| `CuerpoHtml` | `NVARCHAR(MAX)` | HTML final tal cual se envió |
| `Estado` | `NVARCHAR(20)` | `Enviado` / `Error` / `Omitido` |
| `Error` | `NVARCHAR(MAX) NULL` | Mensaje cuando falla |
| `Emisor` | `NVARCHAR(150) NULL` | Marca (`AgroLab`) |
| `Referencia` | `NVARCHAR(100) NULL` | Ids de licencia/usuario o flujo |

Índice `IX_EmailEnviado_Fecha` (y opcional `IX_EmailEnviado_Tipo_Estado`).

Entidad `EmailEnviado : IGlobalEntity` en `AgroForm.Model/Auditoria/`, con constantes
`TipoEmail` (`Todos`, `Etiqueta`) y `EstadoEmailEnviado`. Servicio
`EmailAuditoriaService` con `RegistrarAsync`, `ListarAsync(filtro)` (sin cuerpo) y
`ObtenerAsync(id)` (con cuerpo). No lleva RLS ni filtro de licencia.

### 6.3 Configuración y secretos

| Clave | Uso |
| --- | --- |
| `Email:ResendKey` | API key de Resend (secreto: user-secrets / `Email__ResendKey`). Pendiente de crear en Resend. |
| `Email:FromAddress` | Remitente verificado (p. ej. `no-reply@agrolab.com.ar`). Pendiente de dominio. |
| `Email:FromName` | Nombre visible base (`AgroLab`) |
| `Email:ReplyTo` | Buzón monitoreado (opcional) |
| `Email:ListUnsubscribe` | Mailto de baja (opcional) |
| `Email:OmitirEnvios` | `true` en dev/tests: no envía, audita `Omitido` |
| `App:PublicBaseUrl` | URL canónica para links e imágenes de los mails |
| `Registro:TokenHorasVigencia` | Vigencia del token (1–168 h, default 24 h) |

En Resend hay que verificar el dominio de envío con SPF/DKIM. Actualizar
`docs/produccion/runbook-rotacion-secretos.md` con `Email:ResendKey`.

### 6.4 Visor de mails enviados (SuperAdmin)

Implementado replicando el patrón de PointOfSale: `MailsEnviadosController` +
`MailsEnviadosVM` + `Views/MailsEnviados/Index.cshtml` + `mailsEnviados.js`. Listado por GET
con filtros de fecha, tipo, estado y texto; KPIs (total, enviados, con error, omitidos);
acordeón por día; detalle con el HTML en iframe `sandbox`; sin paginación, tope duro de filas
con aviso de truncamiento. Solo SuperAdmin (el middleware habilita `/MailsEnviados` también
para el SuperAdmin global sin licencia), solo lectura. Cubierto por tests unitarios del
controller y tests JS con `node:test`.

## 7. Cambios SQL y tenancy

- Nuevo script manual (p. ej. `Script SQL/migracion_2026_12_registro_mails.sql` o
  ampliación de `migracion_2026_12.sql`) y actualización de `base_datos.sql`:
  `TokensUsuario` (FK `Usuarios`/`Licencias`, índice único `TokenHash`, índice por
  `IdUsuario`) y `EmailEnviado` (+ índices).
- Actualizar `Script SQL/rls_multitenancy.sql`: `TokensUsuario` es tabla tenant estricta,
  va en FILTER/BLOCK/DELETE. `EmailEnviado` no lleva RLS.
- `AgroForm.Tests/Security/TenancyArchitectureTests`: registrar las entidades nuevas con
  sus contratos (`ITenantEntity` para `TokensUsuario`, `IGlobalEntity` para
  `EmailEnviado`).
- Registro, activación y reenvío usan `BeginSystemScope` explícito y acotado; nunca
  `IgnoreQueryFilters()`. El resto sigue con filtros de licencia normales.

## 8. Seguridad

- Respuestas genéricas en registro y reenvío (anti-enumeración de emails).
- Token aleatorio, hasheado en base, un solo uso, vencimiento corto, invalidación al
  reenviar.
- Rate limit por IP en registro, activación y reenvío + cooldown por email; políticas
  nuevas en `Program.cs` junto a `"login"`.
- Normalización de email y límites de longitud alineados al esquema SQL.
- Password mínimo 8 (idealmente 10) + confirmación; nunca en URL ni logs.
- HTML de plantillas con encoding de datos del usuario y URL canónica (evita host header
  injection).
- No loguear tokens, links de activación ni cuerpos de mail; `HandleException` no expone
  detalles del proveedor.
- `EmailEnviado` solo accesible desde consola SuperAdmin; el cuerpo puede contener el
  link de activación (ver nota §5).
- `Email:OmitirEnvios` para no mandar mails reales desde dev/E2E.

## 9. Tests

- **Unitarios:** `EmailService` (builders HTML, escapado, layout, `HtmlToPlainText`,
  modo omitido audita `Omitido` sin tocar SMTP, error audita `Error`, fallo de auditoría
  no rompe el envío); `EmailAuditoriaService` (registro/listado/detalle con filtros).
- **RegistroService:** email duplicado genérico, creación de licencia + admin +
  catálogos + token, rollback ante error, normalización de email.
- **Tokens/activación:** token válido, vencido, usado, tipo incorrecto, usuario ya
  confirmado, invalidación de tokens previos; login bloquea `EmailConfirmed = false`.
- **Controllers:** registro, activación, reenvío y login (unitarios con Moq).
- **Arquitectura/tenancy:** entidades nuevas con contrato correcto.
- **Integración SQL/RLS:** `TokensUsuario` aislado por licencia y RLS; inserción y
  listado de `EmailEnviado` (sin RLS); el flujo de activación funciona con system scope.
- **E2E:** registro con `Email:OmitirEnvios=true` (o fake de `IEmailService`) y
  activación; el mail queda en `EmailEnviado`.

## 10. Fases de implementación

1. SQL: `TokensUsuario` + `EmailEnviado`, índices, RLS, `base_datos.sql`; entidades y
   tests de arquitectura.
2. `IEmailService` / `EmailService` con Resend SMTP + modo omitido + plantilla de
   activación + `EmailAuditoriaService` + configuración/secretos.
3. `RegistroService` + provisioning de licencia (extraer helper de `LicenciaService`) +
   `RegistroController`/vista + rate limit; mail de activación auditado.
4. Activación + `EmailConfirmed` en login + reenvío + vistas.
5. Visor SuperAdmin de mails enviados + runbook de secretos.
6. Futuro: recuperación de contraseña reutilizando `TokensUsuario` e `IEmailService`;
   avisos de fin de prueba; outbox si se necesita reintento garantizado.

## 11. Decisiones confirmadas

1. **Plan gratis:** licencia gratuita **sin vencimiento por ahora** (`EsPrueba = false`,
   `FechaFinPrueba = null`, `Activo = true`, `TipoLicencia = Basica`). Los límites se
   definirán después.
2. **Resend:** todavía no hay dominio ni API key. Se implementa con la configuración
   `Email:*` y `Email:OmitirEnvios` para desarrollo; en producción se carga
   `Email:ResendKey` por secreto/entorno y `Email:FromAddress` con el dominio verificado.
3. **Cuerpo auditado:** igual que PointOfSale: se guarda el HTML completo enviado en
   `EmailEnviado.CuerpoHtml` (incluye el link con token). Acceso al visor solo SuperAdmin.
4. **Activación:** pantalla con botón (confirmación por POST con antiforgery).
5. **Post-activación:** redirigir al login con mensaje de éxito, sin auto-login.

## 12. Estado de implementación

Implementado:

- Entidades `TokenUsuario` (`ITenantEntity`) y `EmailEnviado` (`IGlobalEntity`) + configuración EF.
- Scripts SQL: `base_datos.sql`, `migracion_2026_12.sql` (crea tablas y hace backfill único de
  `EmailConfirmed` para usuarios previos), `IX_indices.sql` y `rls_multitenancy.sql`
  (`TokensUsuario` con FILTER/BLOCK/DELETE; `EmailEnviado` global sin RLS).
- `EmailService` (Resend SMTP + modo `Email:OmitirEnvios`), plantillas de activación,
  `EmailAuditoriaService` (registro/listado/detalle, escritura best-effort).
- `RegistroService`: alta transaccional (licencia gratuita sin vencimiento, admin sin
  confirmar, siembra de cultivos/catálogos, token hasheado), activación por token,
  reenvío con invalidación del token anterior.
- `RegistroController` + vistas standalone (`/Access/Registro`, `/Access/Activar`,
  `/Access/ReenviarActivacion`), formulario de reenvío y enlaces en `Login.cshtml`.
- Login bloquea cuentas sin `EmailConfirmed` (SuperAdmin exento) y muestra mensaje de éxito
  al volver de la activación.
- Rate limits `registro`, `activacion` y `reenvio` en `Program.cs`; cooldown de reenvío por
  email en `IMemoryCache`.
- Tests unitarios (`RegistroServiceTests`, `RegistroServiceCoverageTests`,
  `RegistroServiceEdgeTests`, `EmailServiceTests`, `EmailServiceCoverageTests`,
  `EmailSmtpAndAuditoriaEdgeTests`, `EmailAuditoriaServiceTests`, `RegistroControllerTests`,
  `RegistroControllerCoverageTests`, `UsuarioEmailConfirmationTests`,
  `AccessControllerLoginTests`, `MailsEnviadosControllerTests`,
  `MailsEnviadosRouteTests`), integración SQL/RLS (`RegistroMailsIntegrationTests`,
  `RegistroFlujoIntegrationTests`, `RegistroRetryYMigrationIntegrationTests`) y JS
  (`AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`).
- Visor SuperAdmin "Mails enviados" (fase 5) implementado con controller, VM, vista Razor, JS,
  enlace en Administrador y tests JS.
- Runbook de secretos y runbook de despliegue actualizados; documentación técnica en
  `docs/registro-activacion-mails.md`.
- Correcciones de la revisión: transacciones con `CreateExecutionStrategy` para
  `EnableRetryOnFailure` (registro y alta de licencia), `Usuario.EmailConfirmed`
  `[NonUpdatable]` y alta administrativa confirmada, normalización de email en escrituras,
  `Licencias.NombreContacto` a 150 en base y migración, ruta `/MailsEnviados` para SuperAdmin
  global, `App:PublicBaseUrl` obligatoria en producción, logo escapado en `LayoutEmail`,
  activación con actualización condicional y texto de vigencia sin horas fijas.

Pendiente / próximo:

- Crear cuenta/dominio en Resend, cargar `Email:ResendKey` y `Email:FromAddress` por secreto y
  desactivar `Email:OmitirEnvios` en producción. En Development queda omitido.
- Recuperación de contraseña y avisos de vencimiento reutilizando `TokenUsuario`/`EmailService`.
