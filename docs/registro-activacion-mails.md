# Registro público, activación de cuentas y mails enviados

- **Fecha:** diciembre 2026
- **Alcance:** registro autoservicio, activación por token, envío de mails con Resend, auditoría `EmailEnviado` y visor SuperAdmin.
- **Referencias:** `plans/plan-registro-activacion-mails.md`, `docs/produccion/runbook-rotacion-secretos.md`, `docs/adr/0001-multitenancy-por-licencia.md`.

---

## 1. Resumen y decisiones

Un usuario puede crear su cuenta desde la web pública. El alta le provisiona una licencia
gratuita y un usuario Administrador sin confirmar; recibe un mail de activación con un enlace
de un solo uso y, al activar la cuenta, puede iniciar sesión. Cada intento de envío de mail
queda registrado en la tabla global `EmailEnviado`.

| Decisión | Implementación | Motivo |
|---|---|---|
| Licencia gratuita **sin vencimiento por ahora** | `Activo = true`, `TipoLicencia = Basica`, `EsPrueba = false`, `FechaFinPrueba = null` | Los límites del plan gratuito se definirán más adelante. |
| Envío con **Resend por SMTP** | `smtp.resend.com:587`, usuario `resend`, SSL, contraseña = `Email:ResendKey`, `SmtpClient` de .NET | Replica el mecanismo probado de PointOfSale; no agrega paquetes. |
| **Auditoría con HTML completo** | `EmailEnviado.CuerpoHtml` guarda el HTML tal cual se envió, incluido el link con token | Igual que PointOfSale; se mitiga con vencimiento corto, un solo uso y acceso exclusivo SuperAdmin. |
| **Activación por botón (POST)** | `GET /Access/Activar?token=...` muestra la pantalla; `POST` con antiforgery consume el token | Evita que escáneres de links (p. ej. Outlook Safe Links) quemen el token con un GET automático. |
| **Redirección al login** | Tras activar: `302` a `/Access/Login?activada=1`; sin auto-login | El usuario inicia sesión explícitamente con sus credenciales. |
| **Multi-tenant** | `TokensUsuario` es entidad estricta de licencia con RLS; `EmailEnviado` es global de plataforma sin RLS | El registro y la activación son anónimos y abren `BeginSystemScope` acotado. |
| **Sin outbox ni worker** | Envío directo y auditado; si falla, queda `Estado = Error` y el alta se mantiene | El usuario puede pedir reenvío; un outbox con reintento garantizado queda como evolución futura. |
| **Token hasheado** | 32 bytes aleatorios Base64Url; en base solo SHA-256 hexadecimal (64 caracteres) | Si se filtra la tabla no se obtienen tokens utilizables. |

---

## 2. Arquitectura y componentes

La funcionalidad respeta el flujo `Web -> Business -> Data -> Model` y los services se
auto-registran por convención (`*Service` / `I*Service`).

| Archivo | Responsabilidad |
|---|---|
| `AgroForm.Model/TokenUsuario.cs` | Entidad `TokenUsuario : EntityBaseWithLicencia` (tenancy estricta) y constantes `TipoTokenUsuario` (`ActivacionCuenta`). |
| `AgroForm.Model/Auditoria/EmailEnviado.cs` | Entidad global `EmailEnviado : IGlobalEntity`, constantes `TipoEmail` (`ActivacionCuenta`, `Todos`, `Etiqueta`) y `EstadoEmailEnviado` (`Enviado`, `Error`, `Omitido`). |
| `AgroForm.Model/Auditoria/EmailEnviadoDtos.cs` | `EmailEnviadoFiltro` (filtros y `Tope`), `EmailEnviadoResumen` (sin `CuerpoHtml`). |
| `AgroForm.Data/DBContext/AppDbContext.cs` | `DbSet<TokenUsuario> TokensUsuario`, `DbSet<EmailEnviado> EmailsEnviados`, mapeos, índices y FKs. |
| `AgroForm.Business/Contracts/IRegistroService.cs` | Contrato y DTO `RegistroUsuarioRequest` para alta, activación y reenvío. |
| `AgroForm.Business/Services/RegistroService.cs` | Alta transaccional, activación por token y reenvío; normalización, hashing y apertura de system scope. |
| `AgroForm.Business/Services/LicenciaProvisioningHelper.cs` | Helper interno compartido con el alta administrativa: siembra `LicenciasCultivos` y `LicenciasCatalogos` a partir de los registros globales. |
| `AgroForm.Business/Contracts/IEmailService.cs` | Contrato de envío tipado (`EnviarActivacionCuentaAsync`). |
| `AgroForm.Business/Utilities/EmailService.cs` | SMTP Resend, modo omitido, plantilla HTML de activación, layout, versión texto plano y auditoría de los tres desenlaces. |
| `AgroForm.Business/Contracts/IEmailAuditoriaService.cs` | Contrato de auditoría: `RegistrarAsync`, `ListarAsync`, `ObtenerAsync`. |
| `AgroForm.Business/Services/EmailAuditoriaService.cs` | Persistencia best-effort en `EmailEnviado` y consultas del visor (resumen sin cuerpo y detalle con cuerpo). |
| `AgroForm.Web/Controllers/RegistroController.cs` | Endpoints públicos `/Access/Registro`, `/Access/Activar`, `/Access/ReenviarActivacion`; mensajes genéricos, rate limits y cooldown de reenvío. |
| `AgroForm.Web/Controllers/AccessController.cs` | Login: normaliza email, bloquea cuentas con `EmailConfirmed = false` (salvo SuperAdmin) y muestra mensajes de activación/reenvío. |
| `AgroForm.Web/Models/RegistroVM.cs` | Validaciones del formulario de registro (DataAnnotations). |
| `AgroForm.Web/Views/Registro/Registro.cshtml` | Formulario público de alta (Razor standalone). |
| `AgroForm.Web/Views/Registro/RegistroEnviado.cshtml` | Pantalla genérica "Revisá tu correo" (éxito o email duplicado). |
| `AgroForm.Web/Views/Registro/Activar.cshtml` | Pantalla de confirmación con botón `POST` y token oculto. |
| `AgroForm.Web/Views/Registro/ReenviarActivacion.cshtml` | Formulario de reenvío de activación. |
| `AgroForm.Web/Views/Access/Login.cshtml` | Enlaces a registro y reenvío; botón de reenvío cuando el login detecta cuenta sin confirmar. |
| `AgroForm.Web/Program.cs` | Políticas de rate limit `registro`, `activacion` y `reenvio` (además de `login`). |
| `AgroForm.Web/appsettings.Development.json` | `App:PublicBaseUrl`, `Email:OmitirEnvios = true`, `Email:FromName = RindeCampo`. |
| `AgroForm.Web/Controllers/MailsEnviadosController.cs` | Visor SuperAdmin de mails: `Index` y `GetMailEnviado`, con autorización `AgroFormAuth` y verificación de rol SuperAdmin. |
| `AgroForm.Web/Models/MailsEnviadosVM.cs` | ViewModel del visor: filtro, filas, tipos, estados, error funcional y KPIs `Total`, `Enviados`, `ConError`, `Omitidos`. |
| `AgroForm.Web/Views/MailsEnviados/Index.cshtml` | Vista del visor: filtros, KPIs, acordeón por día, aviso de tope y modal de detalle. |
| `AgroForm.Web/wwwroot/js/views/mailsEnviados.js` | Lógica cliente del visor: consulta por AJAX, render escapado y detalle en iframe `sandbox`. |

---

## 3. Flujo de registro y activación

### 3.1 Secuencia principal

```mermaid
sequenceDiagram
    autonumber
    actor U as Usuario
    participant RC as RegistroController
    participant RS as RegistroService
    participant DB as SQL Server
    participant ES as EmailService
    participant AU as EmailAuditoriaService
    participant SMTP as Resend SMTP
    participant AC as AccessController
    participant US as UsuarioService

    U->>RC: POST /Access/Registro (antiforgery, rate limit "registro")
    RC->>RC: Valida ModelState (RegistroVM)
    RC->>RS: RegistrarAsync(RegistroUsuarioRequest)
    RS->>RS: Normaliza email (Trim + ToLowerInvariant) y valida datos
    RS->>RS: BeginSystemScope("registro público de cuenta") acotado
    RS->>DB: Busca Usuario por email
    alt Email ya existe
        RS-->>RC: Failure EMAIL_ALREADY_EXISTS
        RC-->>U: Vista RegistroEnviado genérica (mismo mensaje que alta nueva)
    else Email nuevo
        RS->>DB: BEGIN TRANSACTION (solo si IsRelational)
        RS->>DB: Crea Licencia gratuita (Basica, Activo, sin vencimiento)
        RS->>DB: Crea Usuario Administrador (Activo, EmailConfirmed=false)
        RS->>DB: Siembra LicenciasCultivos y LicenciasCatalogos
        RS->>DB: Guarda TokenUsuario con hash SHA-256 y vencimiento
        RS->>DB: COMMIT
        RS->>ES: EnviarActivacionCuentaAsync(email, nombre, url, horas, referencia)
        alt Email:OmitirEnvios = true
            ES->>AU: RegistrarEstado(Omitido, sin abrir SMTP)
        else Envío SMTP
            ES->>SMTP: SendMailAsync (timeout 30 s con CancellationToken)
            SMTP-->>ES: OK o excepción
            ES->>AU: RegistrarEstado(Enviado o Error)
        end
        ES-->>RS: OK o excepción (se captura y loguea; el alta ya está commiteada)
        RS-->>RC: Success
        RC-->>U: Vista RegistroEnviado genérica
    end

    U->>RC: GET /Access/Activar?token=...
    RC-->>U: Vista Activar con botón (no consume el token)

    U->>RC: POST /Access/Activar (antiforgery, token oculto)
    RC->>RS: ActivarCuentaAsync(token)
    RS->>RS: SHA-256 del token y BeginSystemScope("activación de cuenta")
    RS->>DB: Busca TokensUsuario por hash y Tipo = ActivacionCuenta
    alt Token inexistente, usado o sin usuario
        RS-->>RC: Failure INVALID_TOKEN
    else Token vencido
        RS-->>RC: Failure EXPIRED_TOKEN
    else Usuario ya confirmado
        RS-->>RC: Failure ALREADY_CONFIRMED
    else Token válido
        RS->>DB: BEGIN TRANSACTION
        RS->>DB: Marca FechaUso del token y EmailConfirmed = true
        RS->>DB: Invalida otros tokens ActivacionCuenta pendientes del usuario
        RS->>DB: COMMIT
        RS-->>RC: Success
        RC-->>U: Redirect /Access/Login?activada=1
    end

    U->>AC: GET /Access/Login?activada=1
    AC-->>U: Login con mensaje "¡Cuenta activada! Ya podés iniciar sesión."

    U->>AC: POST Login (email, password)
    AC->>US: GetUserByEmailAsync y ValidateUserAsync
    US-->>AC: Usuario y contraseña válidos
    alt EmailConfirmed = false y no es SuperAdmin
        AC-->>U: Error "Tu cuenta aún no está activada..." + botón Reenviar
    else Confirmada o SuperAdmin
        AC-->>U: Crea cookie AgroFormAuth y redirige
    end
```

### 3.2 Alta pública

- **Ruta y vista:** `GET /Access/Registro` devuelve el formulario; si el usuario ya está
  autenticado redirige a `Home/Index`. `POST /Access/Registro` tiene
  `[EnableRateLimiting("registro")]` y `[ValidateAntiForgeryToken]` (además del antiforgery
  global).
- **Campos:** nombre y apellido (obligatorio, hasta 150), email (obligatorio, hasta 256),
  nombre del campo o empresa (obligatorio, hasta 200), teléfono (opcional, hasta 50),
  contraseña (8–128) + confirmación (`Compare`), aceptación de términos obligatoria.
- **Validación en servicio:** repite las reglas de longitud y formato; el email se valida con
  `MailAddress.TryCreate` y debe coincidir exactamente con la dirección normalizada.
- **Anti-enumeración:** tanto un email existente detectado antes de la transacción como una
  carrera contra el índice único `IX_Usuarios_Email` (`DbUpdateException`) devuelven el mismo
  resultado `EMAIL_ALREADY_EXISTS`; el controller responde siempre con la vista genérica
  `RegistroEnviado` y el mensaje "Te enviamos un correo para activar tu cuenta...". El alta
  nueva también muestra esa pantalla.
- **Transacción:** en SQL Server (`Database.IsRelational()`), licencia, usuario, siembra de
  catálogos/cultivos y token se graban dentro de una única transacción. Si algo falla, no
  quedan datos parciales y se devuelve error genérico (`DATABASE_ERROR`).
- **Datos creados:**
  - `Licencia`: `RazonSocial`, `NombreContacto`, `NumeroContacto`, `TipoLicencia = Basica`,
    `Activo = true`, `EsPrueba = false`, `FechaFinPrueba = null`, auditoría `registro-web`.
  - `Usuario`: `IdLicencia` de la licencia nueva, `Rol = Administrador`, `Activo = true`,
    `EmailConfirmed = false`, `SuperAdmin = false`, `PasswordHash` PBKDF2
    (`UsuarioService.HashPassword`), `PasswordSalt = []`, moneda `DolarOficial`, auditoría
    `registro-web`.
  - Siembra de `LicenciasCultivos` y `LicenciasCatalogos` desde los registros globales
    mediante `LicenciaProvisioningHelper.SembrarCatalogosYCultivosAsync` (mismo helper del
    alta administrativa).
  - `TokenUsuario` con `IdLicencia` de la licencia, `IdUsuario` del admin, `Tipo =
    ActivacionCuenta`, `TokenHash` SHA-256 del token crudo, `FechaCreacion`, `FechaExpiracion`
    y `FechaUso = null`.
- **Envío posterior al commit:** el mail se envía recién después de confirmar la transacción y
  de cerrar el system scope (el scope solo cubre la parte de base, no la llamada SMTP). Si falla
  SMTP, `EmailService` audita `Error`, `RegistroService` loguea el fallo y la respuesta al
  usuario sigue siendo la genérica de éxito: el alta ya existe y el usuario puede pedir reenvío.
- **Transacciones con retry:** como `AppDbContext` usa `EnableRetryOnFailure`, las transacciones
  manuales de `RegistroService` y `LicenciaService` se ejecutan dentro de
  `Database.CreateExecutionStrategy().ExecuteAsync(...)`, de modo que EF Core no rechace
  `BeginTransactionAsync` + `SaveChangesAsync` en SQL Server. Al confirmar el commit se limpia el
  change tracker y se cierra la conexión dentro del scope para que el interceptor restaure la
  cadena de aplicación antes del envío del mail.

### 3.3 Token y activación

- **Generación:** 32 bytes con `RandomNumberGenerator.GetBytes`, convertidos a Base64Url sin
  padding (`+` → `-`, `/` → `_`, sin `=`). En base se guarda únicamente
  `Convert.ToHexString(SHA256.HashData(UTF8(token))).ToLowerInvariant()`.
- **Vencimiento:** `Registro:TokenHorasVigencia`; se acepta un entero entre 1 y 168; si falta o
  es inválido se usa 24 horas.
- **Link:** `{App:PublicBaseUrl}/Access/Activar?token={Uri.EscapeDataString(token)}`; si
  `App:PublicBaseUrl` está vacío en Development/tests se usa `https://localhost:7001`, pero en
  producción el arranque falla si falta o no es una URL HTTPS absoluta. Nunca se arma con el
  `Host` del request.
- **GET `/Access/Activar`:** solo muestra la pantalla con el botón (o el aviso de enlace
  incompleto). No consulta ni consume el token, por lo que un escáner de links no lo gasta.
  Tiene rate limit `"activacion"`.
- **POST `/Access/Activar` (acción `ConfirmarActivacion`):** con antiforgery y rate limit
  `"activacion"`. Hashea el token recibido, abre system scope, busca por hash y tipo, y valida
  en este orden:
  1. token inexistente o con `FechaUso` no nula → `INVALID_TOKEN`;
  2. `FechaExpiracion <= ahora` (hora argentina) → `EXPIRED_TOKEN`;
  3. usuario inexistente, inactivo, sin licencia o con licencia inactiva → `INVALID_TOKEN` sin
     consumir el token;
  4. `EmailConfirmed == true` → `ALREADY_CONFIRMED`.
  Si es válido, en transacción marca `FechaUso`, `EmailConfirmed = true` y la auditoría de
  modificación en usuario/token, e invalida (`FechaUso`) todos los demás tokens de activación
  pendientes del mismo usuario. En SQL Server la marca de uso es una actualización condicional
  (`WHERE Id = @id AND FechaUso IS NULL`) que verifica una fila afectada, por lo que dos POST
  concurrentes con el mismo token no pueden ganar ambos. Redirige a `/Access/Login?activada=1`.
  Ante error muestra la vista `Activar` con el mensaje correspondiente.
- **Reenvío:** `GET/POST /Access/ReenviarActivacion`, rate limit `"reenvio"` solo en el POST y
  antiforgery en el POST (el GET no consume cupo). El controller normaliza el email y aplica
  un cooldown de 2 minutos por email en `IMemoryCache` (`ReenvioActivacion_{email}`): dentro de
  la ventana no llama al servicio pero igual muestra el mensaje genérico. El servicio, dentro
  de system scope y transacción:
  - devuelve éxito sin enviar si el usuario no existe, no está activo, ya está confirmado, no
    tiene licencia o la licencia está inactiva;
  - si está pendiente, crea un token nuevo (sin invalidar aún los anteriores) y, tras el
    commit, envía el mail;
  - si el envío del mail falla, el token anterior sigue vigente para no dejar al usuario sin
    enlace (el token nuevo queda pendiente pero no llegó por correo);
  - recién cuando el mail nuevo se envía con éxito invalida los tokens de activación anteriores
    en una segunda fase acotada con system scope.
  Si el servicio devuelve `VALIDATION_ERROR` o error técnico, el controller muestra el error
  correspondiente y no activa el cooldown; los casos “no existe/confirmado/inactivo” siguen
  siendo éxito genérico. La vista responde "Si el correo está registrado y pendiente de
  activación, te enviamos un nuevo enlace."
- **Login con `EmailConfirmed`:** el login normaliza el email (`Trim().ToLowerInvariant()`) y
  primero valida existencia, `Activo`, contraseña y lockout. Recién después, si el rol no es
  `SuperAdmin` y `EmailConfirmed == false`, muestra "Tu cuenta aún no está activada. Revisá tu
  correo o pedí un nuevo enlace de activación." sin crear cookie, con `MostrarReenviar = true`
  y el email para el botón de reenvío. SuperAdmin queda exento del flujo de activación.
- **Usuarios del panel:** `Usuario.EmailConfirmed` está marcado `[NonUpdatable]` para que un
  `Update` no lo pise ni permita mass assignment; el alta administrativa
  (`UsuarioService.CreateAsync` y `LicenciaService.CreateLicenseWithAdminAsync`) lo deja en
  `true` y normaliza el email. La pantalla posterior al registro no fija horas: indica que el
  enlace vence en el plazo comunicado en el correo.

---

## 4. Envío de mails con Resend

### 4.1 Configuración

| Clave | Uso | Valor/estado |
|---|---|---|
| `Email:ResendKey` | API key de Resend usada como contraseña SMTP | **Secreto**: user-secrets en Development, `Email__ResendKey` en producción. Pendiente de alta. |
| `Email:FromAddress` | Dirección remitente verificada | Pendiente de dominio verificado (p. ej. `no-reply@rindecampo.com.ar`). |
| `Email:FromName` | Marca visible del remitente | En Development: `RindeCampo`. El `From` sale como `{FromName} {origen}` (p. ej. `RindeCampo Activación`). |
| `Email:ReplyTo` | Buzón de respuesta (`Reply-To`) | Opcional. |
| `Email:ListUnsubscribe` | Buzón de baja | Opcional; se agrega como header `List-Unsubscribe: <mailto:{valor}?subject=Unsubscribe>`. |
| `Email:OmitirEnvios` | Si es `true`, no abre SMTP y audita `Omitido` | `true` en `appsettings.Development.json` (dev/demo/tests). |
| `Email:SmtpHost` / `Email:SmtpPort` / `Email:SmtpEnableSsl` | Override opcional del servidor SMTP | Por defecto `smtp.resend.com`, `587`, SSL `true`. Sirven para un SMTP local/fake en tests o Mailpit; no son necesarios en producción con Resend. |
| `App:PublicBaseUrl` | URL canónica para links e imágenes de los mails | Development: `https://localhost:7001`. En producción es **obligatoria**: el arranque falla si falta o no es una URL `https://` absoluta válida (`App__PublicBaseUrl`). |
| `Registro:TokenHorasVigencia` | Vigencia del token de activación | Entero 1–168; por defecto 24. |

Los secretos (`Email:ResendKey` y cualquier credencial) no se guardan en `appsettings*.json`.
En Development se cargan con `dotnet user-secrets` en el proyecto `AgroForm.Web`; en producción
por variables de entorno o bóveda (`Email__ResendKey`, `Email__FromAddress`). El runbook
`docs/produccion/runbook-rotacion-secretos.md` documenta `Email:ResendKey` en el inventario,
con rotación propuesta cada 180 días o ante sospecha.

### 4.2 Comportamiento del `EmailService`

- **SMTP:** `smtp.resend.com`, puerto `587`, `EnableSsl = true`, usuario `resend`, contraseña
  `Email:ResendKey`. Timeout real de 30 s con `CancellationTokenSource` +
  `SendMailAsync(mail, ct)` (se asigna además `SmtpClient.Timeout = 30000`, aunque el envío
  async se controla con el token).
- **Formato:** `MailMessage` con `From = new MailAddress(FromAddress, "{FromName} Activación")`,
  asunto "Activá tu cuenta en RindeCampo", cuerpo `text/plain` generado por `HtmlToPlainText` y
  vista alternativa `text/html` (`AlternateView`), UTF-8.
- **Headers:** `Reply-To` si `Email:ReplyTo` está configurado, `List-Unsubscribe` si
  `Email:ListUnsubscribe` está configurado y `X-Entity-Ref-ID` con un `Guid.NewGuid()`.
- **Plantilla de activación:** métodos estáticos puros `ActivacionCuentaBody` y `LayoutEmail`
  (testeables sin SMTP). El HTML es autocontenido, con estilos inline, colores verdes
  (`#198754`, `#20c997`/`#e8f5ec`), logo en `{App:PublicBaseUrl}/images/logo.png` (la URL del
  logo se escapa con `WebUtility.HtmlEncode`), botón "Activar mi cuenta", link de respaldo,
  aviso de vigencia/uso único y pie "correo automático, no responder". El nombre del usuario y
  la URL también se escapan con `WebUtility.HtmlEncode`.
- **Modo omitido (`Email:OmitirEnvios=true`):** no valida destinatarios ni claves SMTP, no abre
  conexión y audita `Estado = Omitido`, `Error = "Envío omitido por configuración."`, con el
  HTML generado.
- **Envío real y errores:** si no hay destinatarios, falta `Email:ResendKey` o falta
  `Email:FromAddress`, se lanza excepción, se audita `Estado = Error` con el mensaje y se
  relanza `Exception("Error al enviar el correo: ...", ex)`. Si SMTP falla, igual se audita
  `Error` y se relanza. Los flujos de registro/reenvío capturan la excepción.
- **Auditoría best-effort:** `EmailService` envuelve el registro de auditoría en try/catch con
  warning de log; `EmailAuditoriaService.RegistrarAsync` además captura cualquier error de
  persistencia, desacopla la entidad del change tracker si queda `Added` y nunca propaga. Un
  fallo al auditar no rompe el envío ni la operación.

### 4.3 Pasos pendientes para habilitar Resend en producción

1. Crear la cuenta y la API key en Resend; cargarla como `Email__ResendKey` en la bóveda o
   variables de entorno (nunca en Git).
2. Dar de alta el dominio de envío en Resend y configurar los registros DNS que indique el
   proveedor, incluidos **SPF y DKIM**; esperar la verificación del dominio.
3. Configurar `Email__FromAddress` con una dirección del dominio verificado y
   `Email__FromName` (por ejemplo `RindeCampo`).
4. Configurar `App__PublicBaseUrl` con la URL HTTPS pública real (afecta links de activación y
   logo de los mails).
5. Configurar `Email__OmitirEnvios=false` en producción (en Development debe permanecer
   `true`).
6. Opcional: definir `Email__ReplyTo`, `Email__ListUnsubscribe` y
   `Registro__TokenHorasVigencia` (24–48 h).
7. Enviar un alta de prueba y verificar en el visor de mails (`EmailEnviado`) que el estado sea
   `Enviado`, que el link apunte al dominio público y que la entrega llegue con SPF/DKIM
   válidos.

---

## 5. Auditoría `EmailEnviado` y visor SuperAdmin

### 5.1 Tabla y entidad

`EmailEnviado` es una entidad global de plataforma (`IGlobalEntity`), sin `EntityBase`, sin
`IdLicencia`, sin query filter de tenant y sin RLS. No se expone en controllers de licencia.

| Columna | Tipo SQL | Contenido |
|---|---|---|
| `Id` | `BIGINT IDENTITY` PK | Identificador. |
| `Fecha` | `DATETIME2 NOT NULL` | Hora argentina (`TimeHelper.GetArgentinaTime()`). |
| `Tipo` | `NVARCHAR(50) NOT NULL` | `ActivacionCuenta` (constantes en `TipoEmail`). |
| `Destinatarios` | `NVARCHAR(500) NOT NULL` | Direcciones separadas por `"; "`. |
| `Asunto` | `NVARCHAR(300) NOT NULL` | Asunto del mail. |
| `CuerpoHtml` | `NVARCHAR(MAX) NOT NULL` | HTML final tal cual se envió; **incluye el link con el token**. |
| `Estado` | `NVARCHAR(20) NOT NULL` | `Enviado`, `Error` u `Omitido`. |
| `Error` | `NVARCHAR(MAX) NULL` | Detalle de la excepción o motivo de omisión. |
| `Emisor` | `NVARCHAR(150) NULL` | Marca configurada (p. ej. `RindeCampo`). |
| `Referencia` | `NVARCHAR(100) NULL` | Contexto del envío; en activación: `Licencia:{id};Usuario:{id}`. |

Índice: `IX_EmailEnviado_Fecha` sobre `Fecha`.

### 5.2 Servicio de auditoría

`EmailAuditoriaService` no hereda de `ServiceBase` (la entidad es global):

- `RegistrarAsync`: completa `Fecha` si viene vacía, inserta y guarda; nunca lanza.
- `ListarAsync(EmailEnviadoFiltro)`: `AsNoTracking()`. Filtra `Desde` (inclusivo desde el inicio
  del día), `Hasta` (inclusivo: `< Hasta.Date.AddDays(1)`), `Tipo` exacto, `Estado` exacto y
  `Texto` por `Contains` en `Destinatarios`, `Asunto` o `Referencia`. Ordena por `Fecha`
  descendente y `Id` descendente. Aplica `Tope` (por defecto 2000, acotado a 1–5000). Proyecta
  a `EmailEnviadoResumen`, **sin `CuerpoHtml`**.
- `ObtenerAsync(id)`: devuelve `EmailEnviado` completo (incluye `CuerpoHtml`) o `null`.

### 5.3 Visor SuperAdmin

El visor replica el patrón de PointOfSale en el panel SuperAdmin de AgroForm. Es de solo
lectura y exclusivo para SuperAdmin; un usuario de licencia no puede acceder.

- **Controlador (`MailsEnviadosController`):** clase con
  `[Authorize(AuthenticationSchemes = "AgroFormAuth")]` y `[Route("[controller]/[action]")]`.
  Cada acción verifica además que el rol del claim sea `Roles.SuperAdmin`; si no lo es (o falta
  el rol) responde `403 Forbidden` con `GenericResponse` y mensaje funcional, sin consultar el
  servicio ni redirigir.
- **`GET /MailsEnviados/Index`:** recibe `EmailEnviadoFiltro` por query (`Desde`, `Hasta`,
  `Tipo`, `Estado`, `Texto`, `Tope`). Si no vienen fechas, aplica por defecto los últimos 30
  días calendario inclusivos en hora argentina (desde `hoy - 29` hasta `hoy`, 30 fechas) y, si
  `Tope <= 0`, usa `2000`; si `Tope > 5000`, lo limita a `5000` para que el aviso de
  truncamiento de la vista sea consistente. Carga el `MailsEnviadosVM` con el filtro, los tipos
  (`TipoEmail.Todos`), los estados (`Enviado`, `Error`, `Omitido`), las filas del `ListarAsync`
  y los KPIs calculados sobre las filas devueltas (`Total`, `Enviados`, `ConError`,
  `Omitidos`). Si el servicio falla, loguea el error y devuelve la vista con
  `VM.Error = "No se pudieron cargar los mails enviados."` sin propagar el detalle técnico.
  Sin paginación y con tope duro de filas (el servicio acota a 1–5000, por defecto 2000).
- **`GET /MailsEnviados/GetMailEnviado/{id}` (ruta `[HttpGet("{id:long}")]`):** solo
  SuperAdmin. Devuelve `200 OK` con `GenericResponse<EmailEnviado>` (`success = true`,
  `object` = mail completo con `CuerpoHtml`, mensaje "Mail obtenido correctamente"). Si no
  existe responde `404 NotFound` con `"No se encontró el mail."`; si ocurre una excepción,
  loguea y responde `500` con `"No se pudo obtener el mail enviado."` sin exponer el detalle.
- **Contrato de UI/JS:** filtros por fecha/tipo/estado/texto, KPIs, acordeón agrupado por día y
  modal de detalle con el HTML dentro de un `<iframe sandbox>` aislado (sin ejecutar scripts
  del contenido). Los metadatos se renderizan con texto escapado
  (`textContent`/`.text()`), **sin `innerHTML`** en el código nuevo. Usa jQuery `$.ajax` con
  GET (no requiere token CSRF; el proyecto lo exige para POST y lo envía por `X-CSRF-TOKEN`) y
  las convenciones del proyecto (JSON camelCase: `success`, `object`, etc.). Si el listado llega
  al tope de filas, la vista muestra un aviso de truncamiento para que el operador acote los
  filtros.
- **Archivos del visor:** `AgroForm.Web/Controllers/MailsEnviadosController.cs`,
  `AgroForm.Web/Models/MailsEnviadosVM.cs`, `AgroForm.Web/Views/MailsEnviados/Index.cshtml`,
  `AgroForm.Web/wwwroot/js/views/mailsEnviados.js`,
  `AgroForm.Tests/Services/MailsEnviadosControllerTests.cs` y
  `AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`. El acceso se habilita también para el
  SuperAdmin global sin licencia en el middleware de `Program.cs` (`esRutaAdmin` incluye
  `/MailsEnviados`).

---

## 6. Esquema SQL y RLS

No hay migraciones EF. El esquema se versiona en `Script SQL/` y las entidades tienen su
configuración espejo en `AppDbContext`.

### 6.1 `TokensUsuario`

```text
Id (INT IDENTITY PK)
IdLicencia (INT NOT NULL) -> FK Licencias(Id) ON DELETE NO ACTION
IdUsuario (INT NOT NULL)  -> FK Usuarios(Id) ON DELETE CASCADE
Tipo NVARCHAR(50) NOT NULL
TokenHash NVARCHAR(64) NOT NULL
FechaCreacion DATETIME2 NOT NULL
FechaExpiracion DATETIME2 NOT NULL
FechaUso DATETIME2 NULL
RegistrationDate / RegistrationUser / ModificationDate / ModificationUser
```

- **Índices:** único `IX_TokensUsuario_TokenHash` (`TokenHash`), `IX_TokensUsuario_IdUsuario`,
  `IX_TokensUsuario_IdLicencia`.
- **Tenancy:** `TokenUsuario : EntityBaseWithLicencia` (contrato `ITenantEntity` estricto).
  `IdLicencia` se copia del usuario.
- **RLS:** está en `rls_multitenancy.sql` con `FILTER PREDICATE
  dbo.fn_TenantStrictPredicate(IdLicencia)` y `BLOCK PREDICATE
  dbo.fn_TenantWritePredicate(IdLicencia)` para `AFTER INSERT`, `AFTER UPDATE` y `BEFORE
  DELETE`. El login de aplicación sin contexto ve 0 filas; en scopes de sistema
  (`agroform_system`) se opera normalmente.

### 6.2 `EmailEnviado`

`Id BIGINT IDENTITY PK`, columnas descriptas en §5.1 e índice `IX_EmailEnviado_Fecha`.
No tiene RLS ni FK a licencia: es una tabla global de plataforma. El login de aplicación
(`agroform_app`) puede insertar y leerla en cualquier contexto de licencia; el único punto de
escritura es `EmailAuditoriaService` y el de lectura masiva, el visor SuperAdmin.

### 6.3 Backfill de `EmailConfirmed`

`migracion_2026_12.sql` crea `TokensUsuario` y `EmailEnviado` solo si no existen. La creación
de `TokensUsuario`, sus índices y el `UPDATE dbo.Usuarios SET EmailConfirmed = 1 WHERE
EmailConfirmed = 0 OR EmailConfirmed IS NULL` están dentro de una única transacción con
`XACT_ABORT ON` y `TRY/CATCH`, además de estar **dentro** del bloque `IF OBJECT_ID('dbo.TokensUsuario',
'U') IS NULL`: si falla cualquier paso se revierte también la creación de la tabla y la
re-ejecución vuelve a intentar el backfill; corre una sola vez al aplicarse con éxito, de modo
que los usuarios previos no quedan bloqueados y las re-ejecuciones no confirman cuentas nuevas
creadas después por el registro público. `base_datos.sql` ya trae `EmailConfirmed BIT DEFAULT
0` en `Usuarios`, ambas tablas y las FKs de `TokensUsuario` con los mismos nombres que la
migración (`FK_TokensUsuario_Licencias`, `FK_TokensUsuario_Usuarios`). La misma migración
amplía `dbo.Licencias.NombreContacto` a `NVARCHAR(150)` de forma idempotente (`COL_LENGTH <
300`) para alinearla con el límite de `Usuario.Nombre` que acepta el registro. `Program.cs`
también exige `App:PublicBaseUrl` HTTPS absoluta al arrancar fuera de Development.

### 6.4 Cómo aplicar los scripts

> No ejecutar DDL en esta documentación. Los comandos son orientativos y requieren cuenta
> administradora y backup previo en bases existentes.

- **Base nueva:** `Script SQL/base_datos.sql` (hace `DROP DATABASE`; nunca sobre una base
  existente), luego `fks_compuestas.sql`, `IX_indices.sql`, `sp_labores.sql` y
  `rls_multitenancy.sql` con cuenta administradora. `rls_multitenancy.sql` crea los logins
  `agroform_app`/`agroform_system` y las políticas de ambas tablas nuevas.
- **Base existente:** primero `migracion_2026_12.sql` (tablas + backfill único + ampliación de
  `NombreContacto`, dentro de transacciones idempotentes), después `IX_indices.sql` (crea los
  índices de forma idempotente con `IF NOT EXISTS`), `fks_compuestas.sql`, `sp_labores.sql` y
  por último `rls_multitenancy.sql` con cuenta administradora para actualizar las políticas
  RLS. Verificar orden y dependencias en `runbook-despliegue.md` antes de aplicar en
  producción.

---

## 7. Seguridad

| Control | Implementación |
|---|---|
| **Anti-enumeración** | Registro y reenvío responden mensajes genéricos idénticos exista o no la cuenta; la carrera de email duplicado también devuelve la pantalla genérica. |
| **Tokens** | 256 bits aleatorios (CSPRNG), solo hash SHA-256 en base, índice único, un solo uso, vencimiento configurable (1–168 h, default 24 h), invalidación de tokens previos al activar y, en el reenvío, recién después de que el mail nuevo se envía con éxito (si falla SMTP, el enlace anterior sigue vigente). El consumo usa actualización condicional en SQL (`FechaUso IS NULL`) para que dos POST concurrentes no puedan ganar ambos. El token nunca se loguea. |
| **Activación segura contra escáneres** | El GET no consume el token; el consumo requiere `POST` con antiforgery. |
| **Rate limiting** | `registro`: 10 POST por IP cada 1 h. `activacion`: 30 requests por IP cada 15 min (GET y POST). `reenvio`: 5 POST por IP cada 15 min (el GET no consume cupo). Login: 10 requests por IP por minuto, ventana adicional de 10 solicitudes por cuenta por minuto y lockout de 15 min tras 3 fallos. Reenvío adicionalmente con cooldown de 2 min por email en `IMemoryCache`. |
| **Residual anti-enumeración temporal** | Las respuestas de registro y reenvío son genéricas en contenido, pero el alta nueva/reenvío pendiente ejecuta SMTP en el request y puede demorar más que un email ya existente/confirmado; el rate limit por IP reduce pero no elimina la enumeración por latencia. Se acepta en esta etapa; un outbox/cola asíncrona lo eliminaría en una iteración futura. |
| **Antiforgery / CSRF** | `AutoValidateAntiforgeryToken` global y `[ValidateAntiForgeryToken]` explícito en los POST de registro, activación y reenvío; el visor solo hace GET por AJAX (no requiere token). Para futuros POST AJAX, `site.js` agrega el token del layout vía `X-CSRF-TOKEN`. |
| **Normalización de email** | `Trim().ToLowerInvariant()` en registro, reenvío, login y en todas las escrituras de usuario (alta/edición de panel, perfil y alta administrativa de licencia); validación con `MailAddress.TryCreate` y límite de 256; unicidad global con `IX_Usuarios_Email`. El alta administrativa deja `EmailConfirmed = true` y el campo es `[NonUpdatable]` en `Usuario`. |
| **Contraseñas** | Mínimo 8 y máximo 128 caracteres, confirmación con `Compare`, hash PBKDF2 (`PasswordHasher`); nunca viaja en URL, logs ni respuestas. |
| **Host canónico** | Los links se arman con `App:PublicBaseUrl` y `Uri.EscapeDataString`, nunca con `Request.Host`; evita host header injection. El fallback `https://localhost:7001` aplica solo en Development/tests: en producción el arranque exige una `App:PublicBaseUrl` HTTPS absoluta. |
| **XSS en mail y visor** | Los datos del usuario, la URL y la URL del logo se escapan con `WebUtility.HtmlEncode` en la plantilla; el visor renderiza el cuerpo en `<iframe sandbox>` y los textos con escape, sin `innerHTML` en el código nuevo. |
| **Aislamiento multi-tenant** | Los flujos anónimos abren `BeginSystemScope` acotado con `using` (registro, activación, reenvío) y consultan siempre por los query filters; no se usa `IgnoreQueryFilters()`. `TokensUsuario` tiene RLS estricta (FILTER y BLOCK); `EmailEnviado` es global sin RLS. |
| **Acceso al visor** | Solo SuperAdmin (incluido el SuperAdmin global sin licencia vía `StartupPolicy.EsRutaAdminPermitida`), solo lectura; no hay endpoints de tenant para `EmailEnviado`. |
| **Datos sensibles en auditoría** | `CuerpoHtml` incluye el link con token por decisión confirmada. Se compensa con vencimiento corto, un solo uso, invalidación al reenviar y acceso SuperAdmin; la base y sus backups deben tratarse como información sensible. |
| **Logs y errores** | No se loguean tokens, links de activación ni cuerpos de mail. Los errores al cliente son genéricos; el detalle SMTP queda en `EmailEnviado.Error` y en logs de servidor. |
| **Modo desarrollo** | `Email:OmitirEnvios=true` evita envíos reales desde Development/E2E y deja `Omitido` en la auditoría. |

---

## 8. Tests

Se buscó cobertura de las ramas del flujo nuevo (alta, duplicados, validaciones, activación,
vencimiento, reenvío, modo omitido, error SMTP, auditoría y RLS). Cobertura medida con
`coverlet.collector` combinando unitarios + integración para el filtro de la funcionalidad:
**100% de líneas** en todos los archivos nuevos (`EmailService` 203/203, `RegistroService`
437/437, `EmailAuditoriaService` 84/84, `RegistroController` 100/100, `MailsEnviadosController`
73/73, `LicenciaProvisioningHelper` 31/31, `StartupPolicy` 13/13, modelos/DTOs/contratos 100%).
En ramas, `EmailService`, `EmailAuditoriaService`, controllers, `StartupPolicy` y modelos
quedan al 100%; `RegistroService` tiene ramas relacionales cubiertas por integración y ramas
generadas por el state machine/guardas defensivas que `coverlet` reporta por separado y no
mergea entre proyectos.

### 8.1 Unitarios (`AgroForm.Tests`)

```powershell
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~RegistroService|FullyQualifiedName~EmailService|FullyQualifiedName~EmailAuditoriaService|FullyQualifiedName~RegistroController|FullyQualifiedName~MailsEnviados|FullyQualifiedName~UsuarioEmailConfirmationTests|FullyQualifiedName~AccessControllerLoginTests"
```

| Suite | Archivo | Qué cubre |
|---|---|---|
| `RegistroServiceTests` | `AgroForm.Tests/Services/RegistroServiceTests.cs` | Alta válida crea licencia gratuita sin vencimiento, admin sin confirmar, token hasheado, siembra de cultivos/catálogos y envía mail con URL canónica; email duplicado no crea datos ni envía; validaciones de datos inválidos; activación con token válido y segundo intento rechazado; token vencido no activa; token inexistente; reenvío invalida token anterior y envía uno nuevo; reenvío de email inexistente o ya confirmado devuelve éxito genérico sin enviar. |
| `EmailServiceTests` | `AgroForm.Tests/Services/EmailServiceTests.cs` | `ActivacionCuentaBody` escapa HTML del nombre e incluye link, logo y vigencia; `HtmlToPlainText`; modo `OmitirEnvios` audita `Omitido` sin SMTP; falta de `ResendKey` audita `Error` y relanza; fallo de auditoría no rompe el flujo. |
| `EmailAuditoriaServiceTests` | `AgroForm.Tests/Services/EmailAuditoriaServiceTests.cs` | Inserta en tabla global sin scope de tenant; `ListarAsync` filtra por estado, texto y rango de fechas inclusivo, ordena descendente y no trae cuerpo; `ObtenerAsync` devuelve el `CuerpoHtml` completo. |
| `RegistroControllerTests` | `AgroForm.Tests/Services/RegistroControllerTests.cs` | Email duplicado y alta exitosa muestran la misma vista genérica; error de validación en el formulario; activación exitosa redirige a `Login` con `activada=1`; fallo de activación muestra `Activar` con error; reenvío muestra mensaje genérico y respeta el cooldown (servicio llamado una sola vez); email vacío muestra error sin llamar al servicio. |
| `AccessControllerLoginTests` | `AgroForm.Tests/Services/AccessControllerLoginTests.cs` | Login con contraseña incorrecta/inactivo, licencia inactiva o vencida, SuperAdmin exento, usuario con licencia activa; usuario con `EmailConfirmed = false` bloqueado con `MostrarReenviar` y `EmailNoConfirmado`; lockout, expiración y limpieza de intentos. |
| `RegistroServiceCoverageTests`, `RegistroServiceEdgeTests` | `AgroForm.Tests/Services/` | Cobertura de todas las validaciones, duplicado por casing/espacios, fallo del mail con alta persistida, configuración de vigencia/URL, tokens vencidos/usados/sin usuario/usuario inactivo/licencia inactiva, invalidación de tokens previos propios sin tocar ajenos, reenvío genérico y conservación del token anterior si falla el mail, fallo al invalidar tokens previos, system scope cerrado antes de SMTP, rama de carrera `DbUpdateException` por `IX_Usuarios_Email` (con y sin `InnerException`) y errores de base. |
| `EmailServiceCoverageTests`, `EmailSmtpAndAuditoriaEdgeTests` | `AgroForm.Tests/Services/` | Ramas de plantillas/escapado (incluido logo nulo), `HtmlToPlainText`, modo omitido, faltantes/invalidaciones de configuración, fallo de auditoría, envío SMTP exitoso contra un servidor SMTP fake local (con y sin headers opcionales: `Reply-To`/`List-Unsubscribe`/`X-Entity-Ref-ID`, multipart texto+HTML y auditoría `Enviado`), fallo de conexión SMTP y `FromAddress` inválida auditando `Error`, defaults/overrides de `SmtpHost`/`SmtpPort`/`SmtpSsl`, fechas por defecto y desacople de entidad al fallar el guardado. |
| `RegistroControllerCoverageTests`, `RegistroControllerEdgeCoverageTests` | `AgroForm.Tests/Services/` | GET anónimo/autenticado/sin identidad, ModelState inválido, éxito/duplicado/validación/error/excepción, GET/POST de activación y reenvío con cooldown normalizado, errores de validación/base sin cooldown, ausencia de rate limit en GET de reenvío, DataAnnotations de `RegistroVM`, mensajes de login por query string. |
| `UsuarioEmailConfirmationTests` | `AgroForm.Tests/Services/UsuarioEmailConfirmationTests.cs` | Alta administrativa deja `EmailConfirmed = true` y normaliza email; `UpdateAsync` no pisa `EmailConfirmed` ni permite confirmarlo por payload; perfil normaliza email; alta de licencia normaliza y confirma al admin; el usuario creado puede autenticarse. |
| `MailsEnviadosRouteTests` | `AgroForm.Tests/Security/MailsEnviadosRouteTests.cs` | Prueba real de `StartupPolicy.EsRutaAdminPermitida` (incluye `/MailsEnviados` y no otras rutas), `StartupPolicy.ValidarPublicBaseUrl` (rechaza vacío/http/relativa, acepta https) y que `Program.cs` usa ambos helpers y define las políticas `registro`/`activacion`/`reenvio`. |

### 8.2 Integración SQL/RLS (`AgroForm.Tests.Integration`)

```powershell
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo --filter "FullyQualifiedName~RegistroMailsIntegrationTests|FullyQualifiedName~RegistroFlujoIntegrationTests|FullyQualifiedName~RegistroRetryYMigrationIntegrationTests|FullyQualifiedName~RegistroActivacionConcurrenteIntegrationTests"
```

| Suite | Archivo | Qué cubre |
|---|---|---|
| `RegistroMailsIntegrationTests` | `AgroForm.Tests.Integration/RegistroMailsIntegrationTests.cs` | Con SQL Server real: `TokensUsuario` tiene RLS estricta (licencia 1 solo ve sus tokens, intento de insertar fila de licencia 2 falla, sin contexto ve 0, UPDATE/DELETE cruzados no afectan filas ajenas, mover `IdLicencia` a otra licencia se bloquea por RLS, UPDATE/DELETE propios permitidos); `EmailEnviado` es global sin RLS (inserción con login de aplicación visible desde otra licencia); `EmailService` con `OmitirEnvios` audita en `EmailEnviado` real y `ListarAsync`/`ObtenerAsync` recuperan estado `Omitido` y el cuerpo con el token. |
| `RegistroFlujoIntegrationTests` | `AgroForm.Tests.Integration/RegistroFlujoIntegrationTests.cs` | Flujo completo contra SQL/RLS: alta, verificación de licencia/usuario/token/visibilidades/auditoría con system scope, RLS oculta las filas a otra licencia, activación real y segundo uso rechazado; duplicado real contra el índice único sin segunda licencia. |
| `RegistroRetryYMigrationIntegrationTests` | `AgroForm.Tests.Integration/RegistroRetryYMigrationIntegrationTests.cs` | Con `EnableRetryOnFailure` activo: registro, reenvío y activación con transacciones manuales funcionan contra SQL real (incluye nombre de 120 caracteres y auditoría); reintentos transitorios simulados verifican que `RegistroService` y `LicenciaService` no duplican datos tras rollback; la migración incremental crea `TokensUsuario`/`EmailEnviado`, hace backfill de `EmailConfirmed` (incluidos `NULL`) solo en la primera aplicación, amplía `NombreContacto` desde `NVARCHAR(100)` y es idempotente en re-ejecuciones. |
| `RegistroActivacionConcurrenteIntegrationTests` | `AgroForm.Tests.Integration/RegistroActivacionConcurrenteIntegrationTests.cs` | Consumo concurrente determinístico: si otro request usa el token antes del `UPDATE` condicional, el update afecta 0 filas, devuelve `INVALID_TOKEN` y no confirma el usuario. |

La suite de integración usa LocalDB `(localdb)\MSSQLLocalDB` o `AGROFORM_SQL_ADMIN_CONNECTION`,
crea una base descartable y aplica los scripts reales de `Script SQL/`.

### 8.3 Visor de mails (unitarios y JS)

Tests unitarios del controller del visor (existentes):

```powershell
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --filter "FullyQualifiedName~MailsEnviadosControllerTests"
```

| Suite | Archivo | Qué cubre |
|---|---|---|
| `MailsEnviadosControllerTests` | `AgroForm.Tests/Services/MailsEnviadosControllerTests.cs` | `Index` con filtros explícitos y KPIs; rango por defecto de últimos 30 días y tope 2000; `403` para no SuperAdmin o sin rol sin consultar el servicio; error del servicio devuelve vista con mensaje funcional sin filtrar el detalle técnico; `GetMailEnviado` con mail existente (`200` + `object`), inexistente (`404`) y excepción (`500` funcional); `403` para no SuperAdmin; atributos `Authorize("AgroFormAuth")`, `Route("[controller]/[action]")` y `HttpGet("{id:long}")`. |

Tests JS (`node:test`): el visor se cubre en
`AgroForm.Tests.E2E/js-tests/mailsEnviados.test.cjs`. Se ejecuta con:

```powershell
cd AgroForm.Tests.E2E
npm run test:js
# o solo el archivo del visor:
node --test js-tests/mailsEnviados.test.cjs
```

Cubre la lógica de filtros/presentación, apertura del detalle con iframe `sandbox`, escapado
seguro (sin `innerHTML`), manejo de errores/HTTP y el contrato descrito en §5.3. La suite JS
completa se ejecuta con `npm run test:js`.

---

## 9. Estado de implementación y pendientes

### Implementado

- Entidades `TokenUsuario` (`ITenantEntity` estricta) y `EmailEnviado` (`IGlobalEntity`) con
  mapeo EF (índices, longitudes, FKs y cascadas).
- Scripts SQL: `base_datos.sql`, `migracion_2026_12.sql` (tablas + backfill único de
  `EmailConfirmed`), `IX_indices.sql` y `rls_multitenancy.sql` (`TokensUsuario` con
  FILTER/BLOCK; `EmailEnviado` global sin RLS).
- `EmailService` (Resend SMTP + modo omitido), plantilla/layout de activación,
  `EmailAuditoriaService` (registro best-effort, listado y detalle).
- `RegistroService`: alta transaccional, activación con token SHA-256 de un solo uso y
  reenvío con invalidación del token anterior.
- `RegistroController` y vistas standalone `/Access/Registro`, `/Access/Activar`,
  `/Access/ReenviarActivacion`; enlaces y flujo de reenvío en `Login.cshtml`.
- Login bloquea cuentas sin `EmailConfirmed` (SuperAdmin exento) y muestra mensaje de éxito al
  volver de la activación.
- Rate limits `registro`, `activacion` y `reenvio` en `Program.cs` y cooldown de reenvío por
  email en `IMemoryCache`.
- Runbook de rotación de secretos actualizado con `Email:ResendKey`.
- Tests unitarios del flujo, cobertura de ramas/errores, integración SQL/RLS y JS
  (`node:test`).
- **Visor SuperAdmin "Mails enviados":** `MailsEnviadosController`, `MailsEnviadosVM`,
  `Views/MailsEnviados/Index.cshtml`, `wwwroot/js/views/mailsEnviados.js` y
  `js-tests/mailsEnviados.test.cjs` implementados y testeados (`GET /MailsEnviados/Index` con
  filtros, KPIs y rango por defecto de 30 días; `GET /MailsEnviados/GetMailEnviado/{id}`; solo
  SuperAdmin con `403` para el resto; acordeón por día, modal con iframe `sandbox`, sin
  `innerHTML`; aviso cuando se alcanza el tope de filas). El middleware permite la ruta al
  SuperAdmin global sin licencia.
- **Correcciones de revisión (primera ronda):** transacciones dentro de
  `CreateExecutionStrategy` para `EnableRetryOnFailure`; `Usuario.EmailConfirmed`
  `[NonUpdatable]` y alta administrativa confirmada; normalización de email en todas las
  escrituras; `Licencias.NombreContacto` ampliada a 150 en `base_datos.sql` y migración;
  activación con actualización condicional; `App:PublicBaseUrl` obligatoria en producción;
  `LayoutEmail` escapa la URL del logo; textos de `RegistroEnviado` sin horas fijas.
- **Correcciones de revisión externa (segunda ronda):** el reenvío conserva el token anterior
  si falla el envío del mail nuevo y solo invalida los previos después del envío exitoso;
  activación valida usuario/licencia activos y reenvío valida licencia activa; el GET de
  reenvío ya no consume el rate limit; el controller muestra errores de validación/DB y no
  activa cooldown en fallos; `EmailAuditoriaService` maneja `Hasta = 9999-12-31`; la
  migración de backfill es atómica (`XACT_ABORT` + transacción + `TRY/CATCH`) y cubre
  `EmailConfirmed IS NULL`; FKs de `TokensUsuario` con nombres consistentes en base y
  migración; el visor usa 30 fechas calendario inclusivas y clampa `Tope` a 5000; reglas de
  `Program.cs` extraídas a `StartupPolicy` testeable; `EmailService` sin ramas muertas y con
  configuración SMTP testeable; tests nuevos de reintento transitorio real, carrera de email
  duplicado en SQL, activación concurrente determinística, RLS UPDATE/DELETE y movimiento de
  licencia, migración desde `NombreContacto(100)`/`EmailEnviado` faltante/`NULL`, SMTP fake
  con y sin headers, fallos SMTP/config, DataAnnotations y fallbacks JS.

### Pendiente / próximo

- **Resend real:** crear cuenta/dominio y API key en Resend, verificar SPF/DKIM, cargar
  `Email__ResendKey` y `Email__FromAddress` por secreto/variable de entorno, configurar
  `App__PublicBaseUrl` público y desactivar `Email:OmitirEnvios` en producción (en Development
  queda `true`).
- **Recuperación de contraseña:** el enlace "¿Contraseña olvidada?" de `Login.cshtml` sigue
  siendo placeholder; se reutilizarán `TokensUsuario` (nuevo tipo) e `IEmailService`
  (`EnviarRecuperacionPassword`) con el mismo patrón de hash, un solo uso y vencimiento.
- **Avisos de vencimiento de prueba / bienvenida:** métodos tipados futuros en
  `IEmailService` (`EnviarAvisoFinPrueba`, `EnviarBienvenida`).
- **Outbox con reintento garantizado:** solo si se necesita; hoy el fallo queda auditado como
  `Error` y el usuario puede pedir reenvío.
- **Límites del plan gratuito:** la licencia gratuita no vence por ahora; definir límites y
  cupos cuando producto lo determine.
- **KPIs del visor:** se calculan sobre las filas devueltas (tope 2000 por defecto); la vista
  avisa cuando se alcanza el tope. Si se necesita el total exacto con rangos muy amplios, se
  puede agregar una consulta agregada separada en una iteración futura.
