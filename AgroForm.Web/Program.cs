using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Web.Utilities;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.GranosAr;
using AgroForm.Business.Externos.MercadoPago;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Polly;
using Serilog;
using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Mapster;

public class Program
{
    public static void Main(string[] args)
    {
        try
        {
            // Default seguro: si falta ASPNETCORE_ENVIRONMENT/DOTNET_ENVIRONMENT
            // la app no debe arrancar como Development (UseDeveloperExceptionPage,
            // sin HSTS, detalles de excepción expuestos).
            var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? "Production";
            Log.Information("- Environment: {Environment}", environment);

            var configuration = new ConfigurationBuilder()
                    .AddJsonFile("appsettings.json")
                    .AddJsonFile($"appsettings.{environment}.json", optional: true)
                    .Build();

            var builder = WebApplication.CreateBuilder(args);

            // En producción no se acepta wildcard de hosts: un Host header
            // arbitrario puede envenenar enlaces/redirects. Configurar
            // AllowedHosts con los dominios reales (separados por ';').
            var allowedHostsConfig = builder.Configuration["AllowedHosts"];
            if (!builder.Environment.IsDevelopment()
                && (string.IsNullOrWhiteSpace(allowedHostsConfig)
                    || allowedHostsConfig.Contains('*', StringComparison.Ordinal)))
            {
                throw new InvalidOperationException(
                    "AllowedHosts debe configurarse con dominios explícitos en producción; no se permite '*'.");
            }

            // Configuración de Serilog
            var logsDirectory = Path.Combine(builder.Environment.ContentRootPath, "logs");
            if (!Directory.Exists(logsDirectory))
            {
                Directory.CreateDirectory(logsDirectory);
            }

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Warning()
                // Auditoría del fin de los scopes de sistema (motivo/ScopeId):
                // se permite Information solo para esta categoría; el resto
                // del logging sigue en Warning o superior.
                .MinimumLevel.Override(
                    "AgroForm.Data.Security.TenantSessionContextInterceptor",
                    Serilog.Events.LogEventLevel.Information)
                // Auditoría de creación/validación/rotación de API keys: sólo
                // prefijo e IdLicencia, nunca el valor de la clave.
                .MinimumLevel.Override(
                    "AgroForm.Business.Services.ApiKeyService",
                    Serilog.Events.LogEventLevel.Information)
                // Auditoría de invocaciones de /api/automation/*: sólo idLicencia,
                // nunca Automation:ApiKey ni el payload.
                .MinimumLevel.Override(
                    "AgroForm.Web.Controllers.AutomationController",
                    Serilog.Events.LogEventLevel.Information)
                .Enrich.FromLogContext()
                .Filter.ByExcluding(logEvent =>
                    logEvent.Exception is UnauthorizedAccessException)
                .WriteTo.File(
                    Path.Combine(logsDirectory, "logfile.txt"),
                    rollingInterval: RollingInterval.Month,
                    retainedFileCountLimit: 3,
                    restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information
                )
                .WriteTo.Console()
                .CreateLogger();

            builder.Host.UseSerilog();

            // ==========================================
            // Forwarded headers (IP real y esquema detrás de proxy)
            // ==========================================
            // Se procesan X-Forwarded-For/X-Forwarded-Proto SOLO cuando la
            // conexión viene de un proxy conocido. Por defecto el framework
            // confía únicamente en loopback (127.0.0.0/8 y ::1), que cubre el
            // caso de IIS/Nginx en la misma máquina. Si el proxy está en otra
            // IP, configurar sus direcciones (nunca limpiar KnownProxies ni
            // KnownNetworks: eso permitiría que cualquier cliente falsifique
            // X-Forwarded-For y evada el rate limit del login).
            //   "ForwardedHeaders": { "KnownProxies": [ "10.0.0.10" ] }
            // ForwardLimit = 1: se confía en el último salto agregado por el
            // proxy conocido; no se aceptan cadenas largas de proxies.
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;

                var knownProxies = builder.Configuration
                    .GetSection("ForwardedHeaders:KnownProxies")
                    .Get<string[]>() ?? Array.Empty<string>();

                foreach (var proxy in knownProxies)
                {
                    if (IPAddress.TryParse(proxy, out var ip))
                        options.KnownProxies.Add(ip);
                }
            });

            builder.Services.AddAuthentication("AgroFormAuth")
                .AddCookie("AgroFormAuth", options =>
                {
                    options.Cookie.Name = "AgroFormAuth";
                    options.LoginPath = "/Access/Login";
                    options.LogoutPath = "/Access/Logout";
                    options.AccessDeniedPath = "/Access/AccessDenied";
                    options.SlidingExpiration = true;
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(180);
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.Cookie.SameSite = SameSiteMode.Lax;

                    // Revocación de sesión: la cookie no basta por sí sola.
                    // En cada request (con caché de 1 minuto) se revalida que
                    // el usuario siga activo, que su rol no haya cambiado y,
                    // salvo SuperAdmin, que su licencia siga vigente. Si algo
                    // falla se rechaza el principal y se cierra la sesión.
                    options.Events = new CookieAuthenticationEvents
                    {
                        OnValidatePrincipal = async cookieContext =>
                        {
                            var httpContext = cookieContext.HttpContext;
                            var services = httpContext.RequestServices;
                            var logger = services.GetRequiredService<ILogger<Program>>();

                            bool sesionValida;
                            var usuarioAnterior = httpContext.User;
                            try
                            {
                                // OnValidatePrincipal corre antes de que el
                                // middleware de autenticación asigne el
                                // principal al HttpContext; IUserContext (lo usa
                                // UsuarioService, por ejemplo para detectar un
                                // SuperAdmin global) necesita ver los claims de
                                // la cookie durante la validación.
                                httpContext.User = cookieContext.Principal ?? usuarioAnterior;

                                // Scope propio: la validación abre un system scope
                                // (login de sistema) y no debe dejar el DbContext
                                // del request apuntando a esa conexión.
                                using var validationScope = services
                                    .GetRequiredService<IServiceScopeFactory>()
                                    .CreateScope();
                                var validationServices = validationScope.ServiceProvider;

                                sesionValida = await UtilidadService.ValidarSesionAsync(
                                    cookieContext.Principal,
                                    validationServices.GetRequiredService<IUsuarioService>(),
                                    validationServices.GetRequiredService<ILicenciaService>(),
                                    services.GetRequiredService<ITenantScopeAccessor>(),
                                    services.GetRequiredService<IMemoryCache>(),
                                    logger,
                                    suscripcionVigenciaService: validationServices.GetRequiredService<ISuscripcionVigenciaService>());
                            }
                            catch (Exception ex)
                            {
                                // Fail-closed: cualquier error inesperado obliga a loguearse de nuevo.
                                logger.LogError(ex, "No se pudo revalidar la sesión; se rechaza el principal");
                                sesionValida = false;
                            }
                            finally
                            {
                                // El middleware asignará HttpContext.User recién
                                // con el resultado final de la autenticación.
                                httpContext.User = usuarioAnterior;
                            }

                            if (sesionValida)
                                return;

                            cookieContext.RejectPrincipal();
                            await httpContext.SignOutAsync("AgroFormAuth");
                        }
                    };
                });

            builder.Services.AddHttpClient();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSignalR();
            builder.Services.AddControllersWithViews(options =>
            {
                options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
                options.Filters.Add<AgroForm.Web.Filters.SoloLecturaAcotadaFilter>();
            });
            builder.Services.AddRazorPages();
            builder.Services.AddControllers().AddJsonOptions(x =>
                x.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);

            // Session (usada para simulación de licencia y otros estados)
            builder.Services.AddDistributedMemoryCache();
            // Caché en proceso compartida por los requests: lockout de login por
            // cuenta y revalidación de sesión (no depende de la cookie/sesión).
            builder.Services.AddMemoryCache();
            builder.Services.AddSession(options =>
            {
                options.Cookie.Name = ".AgroForm.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.IdleTimeout = TimeSpan.FromHours(3);
            });

            var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
            builder.Services.AddCors(_ =>
            {
                _.AddPolicy("NuevaPolitica", app =>
                {
                    if (allowedOrigins.Length > 0)
                    {
                        app.WithOrigins(allowedOrigins)
                            .AllowAnyHeader()
                            .AllowAnyMethod();
                    }
                    else if (builder.Environment.IsDevelopment())
                    {
                        // Solo en desarrollo se permite el fallback a localhost;
                        // en producción sin orígenes configurados CORS queda cerrado.
                        app.WithOrigins()
                            .AllowAnyHeader()
                            .AllowAnyMethod()
                            .SetIsOriginAllowed(origin => new Uri(origin).Host == "localhost");
                    }
                });
            });

            builder.Services.AddSingleton<ITenantScopeAccessor, TenantScopeAccessor>();
            var systemConnectionString = builder.Configuration.GetConnectionString("SQLSystem");
            if (string.IsNullOrWhiteSpace(systemConnectionString))
            {
                throw new InvalidOperationException(
                    "Falta ConnectionStrings:SQLSystem. Es el login de sistema (agroform_system) usado en scopes administrativos; configuralo por secreto/entorno.");
            }

            builder.Services.AddSingleton(sp => new TenantSessionContextInterceptor(
                sp.GetRequiredService<ITenantScopeAccessor>(),
                systemConnectionString,
                sp.GetService<ILogger<TenantSessionContextInterceptor>>()));

            var connectionString = builder.Configuration.GetConnectionString("SQL");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Falta ConnectionStrings:SQL. En Development usá user-secrets; en producción definí la variable ConnectionStrings__SQL.");
            }

            // URL pública usada en los links de activación y en las imágenes de los mails.
            // En producción no debe caer silenciosamente a localhost.
            if (!builder.Environment.IsDevelopment())
                StartupPolicy.ValidarPublicBaseUrl(builder.Configuration["App:PublicBaseUrl"]);

            builder.Services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.CommandTimeout(60);
                    sqlOptions.EnableRetryOnFailure(5, TimeSpan.FromSeconds(30), null)
                              .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                });

                options.AddInterceptors(sp.GetRequiredService<TenantSessionContextInterceptor>());
            });

            builder.Services.AddSingleton<ISqlTenantIsolationProbe, SqlClientTenantIsolationProbe>();
            builder.Services.AddSingleton<SqlTenantIsolationGuard>();

            // DefaultHealthCheckService ejecuta los checks registrados en
            // paralelo: /health queda acotado por el timeout de ~5 s del probe
            // más lento (cada uno tiene su OverallTimeoutSeconds = 5), no por
            // la suma de ambos.
            builder.Services.AddHealthChecks()
                .AddCheck<SqlConnectivityHealthCheck>("sql")
                .AddCheck<SqlTenantSecurityHealthCheck>("sql-tenant-isolation");

            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy("login", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "anon",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));

                // Registro público: límite por IP para frenar altas masivas.
                options.AddPolicy("registro", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "anon",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromHours(1),
                            QueueLimit = 0
                        }));

                // Activación (GET/POST) y reenvío de mail: límites por IP más amplios,
                // complementados por el rate limit por cuenta del login y el cooldown
                // de reenvío en IMemoryCache.
                options.AddPolicy("activacion", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "anon",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 30,
                            Window = TimeSpan.FromMinutes(15),
                            QueueLimit = 0
                        }));

                options.AddPolicy("reenvio", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "anon",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(15),
                            QueueLimit = 0
                        }));

                // Endpoints costosos: reportes/satélite por usuario (fallback IP)
                // y automatización por huella de API key válida o IP si es inválida.
                options.AddPolicy(RateLimitPolicies.Reportes, RateLimitPolicies.PartitionReportes);
                options.AddPolicy(RateLimitPolicies.Satelite, RateLimitPolicies.PartitionSatelite);
                options.AddPolicy(RateLimitPolicies.SateliteHealth, RateLimitPolicies.PartitionSateliteHealth);
                options.AddPolicy(RateLimitPolicies.Automatizacion, RateLimitPolicies.PartitionAutomatizacion);
                options.AddPolicy(RateLimitPolicies.Portal, RateLimitPolicies.PartitionPortal);

                // Webhook público de Mercado Pago: límite por IP complementado
                // por la firma HMAC obligatoria y la idempotencia por EventKey.
                options.AddPolicy("webhook", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "anon",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 120,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
            });

            // Servicios de aplicación
            // Configuración de Mapster
            builder.Services.AddMapster();
            MapsterConfig.Configure();
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
            builder.Services.AddHostedService<SuscripcionVigenciaBackgroundService>();
            builder.Services.AddHostedService<AlertasBackgroundService>();
            builder.Services.AddHostedService<WhatsAppWebhookBackgroundService>();
            builder.Services.AddScoped<IUserContext, UserContext>();
            builder.Services.AddTransient(typeof(IGenericRepository<>), typeof(GenericRepository<>));
            builder.Services.AddApplicationServices(builder.Configuration);

            // Cliente HTTP de WhatsApp Business Cloud API (Fase 2; config server-side).
            builder.Services.AddHttpClient<IWhatsAppCloudClient, WhatsAppCloudClient>();
            builder.Services.AddScoped<IAlertaWhatsAppSender, AlertaWhatsAppSenderService>();

            // Web Push: sin redirecciones automáticas para evitar bypass de validación SSRF.
            builder.Services.AddHttpClient("WebPush", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false
            });

            // Cliente HTTP de Mercado Pago Suscripciones (typed HttpClient; la
            // clase no termina en Service para no colisionar con la convención).
            var mercadoPagoBaseUrl = builder.Configuration["MercadoPago:BaseUrl"];
            var mercadoPagoTimeout = 15;
            if (int.TryParse(builder.Configuration["MercadoPago:TimeoutSeconds"], out var timeoutMercadoPago)
                && timeoutMercadoPago > 0)
                mercadoPagoTimeout = timeoutMercadoPago;

            builder.Services.AddHttpClient<IMercadoPagoSuscripcionClient, MercadoPagoSuscripcionClient>(client =>
            {
                client.BaseAddress = new Uri(
                    string.IsNullOrWhiteSpace(mercadoPagoBaseUrl)
                        ? "https://api.mercadopago.com"
                        : mercadoPagoBaseUrl.Trim().TrimEnd('/'));
                client.Timeout = TimeSpan.FromSeconds(mercadoPagoTimeout);
            });

            // Cliente HTTP de la API pública de granos.ar (typed HttpClient; se
            // consulta sólo desde el backend y se cachea en PrecioMercadoService).
            var granosArBaseUrl = builder.Configuration["GranosAr:BaseUrl"];
            var granosArTimeout = 10;
            if (int.TryParse(builder.Configuration["GranosAr:TimeoutSeconds"], out var timeoutGranosAr)
                && timeoutGranosAr > 0)
                granosArTimeout = timeoutGranosAr;

            builder.Services.AddHttpClient<IGranosArClient, GranosArClient>(client =>
            {
                client.BaseAddress = new Uri(
                    string.IsNullOrWhiteSpace(granosArBaseUrl)
                        ? "https://granosar.lfcaucino.workers.dev/api/v1/"
                        : granosArBaseUrl.Trim().TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(granosArTimeout);
            });

            // ==========================================
            // Configuración de Copernicus Data Space Ecosystem (FASE 0)
            // ==========================================
            builder.Services.Configure<CopernicusConfig>(
                builder.Configuration.GetSection("Copernicus"));

            // HttpClient resiliente para Copernicus con Polly
            // La Processing API puede tomar más tiempo que WMTS (hasta 60s)
            // Estrategia: retry (3 intentos, backoff 2s/4s/8s) + circuit breaker (5 fallos, 30s)
            builder.Services.AddHttpClient("Copernicus", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
            })
            .AddTransientHttpErrorPolicy(p => p
                .WaitAndRetryAsync(3, retryAttempt =>
                    TimeSpan.FromSeconds(Math.Pow(2, retryAttempt))))
            .AddTransientHttpErrorPolicy(p => p
                .CircuitBreakerAsync(5, TimeSpan.FromSeconds(30)));

            // Asegurar que el directorio de caché de tiles existe
            var tilesCachePath = builder.Configuration.GetValue<string>("Copernicus:TileCacheRoot") ?? "satelite-tiles";
            if (!Directory.Exists(tilesCachePath))
            {
                Directory.CreateDirectory(tilesCachePath);
            }

            // Configuración cultural
            var cultureInfo = new CultureInfo("es-AR");
            cultureInfo.NumberFormat.NumberDecimalSeparator = ",";
            cultureInfo.NumberFormat.NumberGroupSeparator = ".";
            cultureInfo.NumberFormat.CurrencyDecimalSeparator = ",";
            cultureInfo.NumberFormat.CurrencyGroupSeparator = ".";
            CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
            CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;

            builder.Services.AddAntiforgery(options =>
            {
                options.Cookie.Name = "X-CSRF-TOKEN";
                options.HeaderName = "X-CSRF-TOKEN";
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            });

            builder.Services.AddResponseCaching(); // Requerido por [ResponseCache] con VaryByQueryKeys (tiles satelitales)

            builder.Services.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
            });

            // Configuración HTTPS para desarrollo
            if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddHttpsRedirection(options =>
                {
                    options.RedirectStatusCode = StatusCodes.Status307TemporaryRedirect;
                    options.HttpsPort = 7001; // ← Puerto de desarrollo (launchSettings)
                });
            }
            else
            {
                builder.Services.AddHttpsRedirection(options =>
                {
                    options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
                    options.HttpsPort = 443; // ← Puerto producción
                });
            }

            // DataProtection: en producción el key ring debe estar fuera del
            // artefacto, en ruta absoluta y escribible; si no, el arranque falla
            // cerrado (no se generan claves efímeras silenciosamente).
            var keysPath = DataProtectionKeyRingPolicy.ResolveKeysPath(
                builder.Configuration,
                builder.Environment.IsDevelopment(),
                builder.Environment.ContentRootPath);

            builder.Services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
                .SetApplicationName("AgroForm")
                .SetDefaultKeyLifetime(TimeSpan.FromDays(90));

            builder.Services.AddHsts(options =>
            {
                options.MaxAge = TimeSpan.FromDays(180);
                options.IncludeSubDomains = true;
                options.Preload = false;
            });

            var app = builder.Build();

            // Guardia runtime fail-closed de aislamiento SQL/RLS: valida antes
            // de exponer la aplicación que el login de app no evade RLS y que
            // TenantPolicy está habilitada. En Production/Staging aborta el
            // arranque si falla; el bypass explícito sólo aplica a
            // Development/Testing.
            SqlTenantIsolationStartupPolicy.ValidarAsync(
                builder.Configuration,
                app.Environment,
                app.Services.GetRequiredService<SqlTenantIsolationGuard>(),
                app.Services.GetRequiredService<ILogger<Program>>())
                .GetAwaiter().GetResult();

            // 0. Debe ir antes de HttpsRedirection, del rate limiter y de
            // cualquier lectura de RemoteIpAddress: reemplaza la IP/esquema
            // por los de X-Forwarded-For/Proto solo si el salto inmediato es
            // un proxy conocido (loopback por defecto + ForwardedHeaders:KnownProxies).
            app.UseForwardedHeaders();

            // 1. Middlewares de configuración inicial
            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                app.UseHsts();
            }

            // ✅ ORDEN CORRECTO: HttpsRedirection ANTES de StaticFiles
            app.UseHttpsRedirection();
            app.UseCors("NuevaPolitica");
            app.UseResponseCaching(); // Requerido por [ResponseCache] con VaryByQueryKeys
            app.UseResponseCompression();

            // ❌ ELIMINAR middleware de redirección a www (causa problemas con SSL)
            /*
            app.Use(async (context, next) =>
            {
                var host = context.Request.Host.Value.ToLower();
                if (!host.StartsWith("www."))
                {
                    var newUrl = $"{context.Request.Scheme}://www.{host}{context.Request.Path}{context.Request.QueryString}";
                    context.Response.Redirect(newUrl, permanent: true);
                    return;
                }
                await next();
            });
            */

            // Manejo de errores centralizado
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler(errorApp =>
                {
                    errorApp.Run(async context =>
                    {
                        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
                        var esAjax = context.Request.Headers["X-Requested-With"] == "XMLHttpRequest"
                            || context.Request.Headers.Accept.ToString().Contains("application/json");

                        if (exception is UnauthorizedAccessException)
                        {
                            if (esAjax)
                            {
                                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                                context.Response.ContentType = "application/json";
                                await context.Response.WriteAsync("{\"success\":false,\"message\":\"La sesión no está autenticada.\"}");
                                return;
                            }

                            context.Response.Redirect("/Access/Login");
                            return;
                        }

                        if (exception is AccessViolationException)
                        {
                            Log.Warning(exception, "Acceso denegado");
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            if (esAjax)
                            {
                                context.Response.ContentType = "application/json";
                                await context.Response.WriteAsync("{\"success\":false,\"message\":\"No tiene permisos para realizar esta acción.\"}");
                            }
                            else
                            {
                                context.Response.ContentType = "text/plain; charset=utf-8";
                                await context.Response.WriteAsync("No tiene permisos para realizar esta acción.");
                            }
                            return;
                        }

                        Log.Error(exception, "Error no manejado");

                        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                        context.Response.ContentType = "text/html";
                        await context.Response.WriteAsync(@"
                            <html>
                                <head><title>Error</title></head>
                                <body>
                                    <h1>Ocurrió un error en el servidor.</h1>
                                    <p>Por favor, intente nuevamente más tarde.</p>
                                </body>
                            </html>");
                    });
                });
            }

            app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

            // 3. Middlewares de rutas estáticas
            app.Use(async (context, next) =>
            {
                SecurityHeadersPolicy.Apply(context.Response.Headers);
                await next();
            });

            // La raíz / sirve siempre la landing page pública (wwwroot/index.html),
            // también en Development. El login queda en /Access/Login.
            app.UseDefaultFiles();
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    ctx.Context.Response.Headers["Cache-Control"] =
                        SecurityHeadersPolicy.CacheControlFor(ctx.File.Name);
                    ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                }
            });

            // 4. Middlewares de seguridad y autenticación
            app.UseRouting();
            app.UseSession();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();

            // Resuelve el tenant del request una vez y lo deja disponible para
            // los query filters de EF Core (ITenantScopeAccessor).
            app.Use(async (context, next) =>
            {
                var accessor = context.RequestServices.GetRequiredService<ITenantScopeAccessor>();
                var userContext = context.RequestServices.GetRequiredService<IUserContext>();

                // Un usuario normal sin licencia no puede operar; un SuperAdmin
                // sin licencia simulada solo puede usar la consola de admin.
                // Los endpoints [AllowAnonymous] (p. ej. cierre compartido) no se
                // redirigen aunque haya una sesión sin licencia.
                var endpointActual = context.GetEndpoint();
                var esEndpointAnonimo = endpointActual?.Metadata.GetMetadata<IAllowAnonymous>() != null;
                if (!esEndpointAnonimo && userContext.IsAuthenticated && !userContext.IdLicencia.HasValue)
                {
                    var path = context.Request.Path;
                    var esRutaAdmin = StartupPolicy.EsRutaAdminPermitida(path);

                    if (!userContext.IsSuperAdmin)
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsync("No hay una licencia activa para operar.");
                        return;
                    }

                    if (!esRutaAdmin)
                    {
                        context.Response.Redirect("/Administrador/Index");
                        return;
                    }
                }

                var scope = new TenantScope(
                    userContext.IdLicencia,
                    userContext.IdCampaña,
                    userContext.IdUsuario,
                    userContext.UserName,
                    userContext.IsSuperAdmin);

                using (accessor.BeginScope(scope))
                {
                    await next();
                }
            });

            app.UseStatusCodePagesWithReExecute("/404");

            // 5. Endpoints
            app.MapHealthChecks("/health").AllowAnonymous();

            app.MapControllerRoute(
                name: "404",
                pattern: "404",
                defaults: new { controller = "Home", action = "Error404" }
            );

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Access}/{action=Login}/{id?}"
            );

            app.MapRazorPages();

            app.Run();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Error crítico durante el inicio de la aplicación");
            throw;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}