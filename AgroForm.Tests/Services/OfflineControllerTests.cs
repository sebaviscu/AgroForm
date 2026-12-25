using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class OfflineControllerTests
    {
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICicloCultivoService> _cicloCultivoService = new();
        private readonly Mock<ICultivoService> _cultivoService = new();
        private readonly Mock<ICatalogoService> _catalogoService = new();
        private readonly Mock<IUnidadMedidaService> _unidadMedidaService = new();
        private readonly Mock<IAntiforgery> _antiforgery = new();
        private readonly Mock<IOfflineRecentService> _offlineRecentService = new();
        private readonly Mock<ILogger<OfflineController>> _logger = new();

        public OfflineControllerTests()
        {
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync(It.IsAny<int>()))
                .ReturnsAsync(new List<CampoUnidadConfigDto>());
            _antiforgery
                .Setup(a => a.GetAndStoreTokens(It.IsAny<HttpContext>()))
                .Returns(new AntiforgeryTokenSet("token-csrf", "cookie-csrf", "__RequestVerificationToken", "X-CSRF-TOKEN"));
            _offlineRecentService
                .Setup(s => s.ObtenerRecientesAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OperacionRecienteOfflineDto>>.SuccessResult(
                    new List<OperacionRecienteOfflineDto>()));
        }

        private OfflineController CrearController(
            Roles? rol = Roles.Administrador,
            string? licenciaClaim = "1",
            string? monedaClaim = "2",
            bool autenticado = true,
            string? rolClaim = null)
        {
            var controller = new OfflineController(
                _logger.Object,
                _campaniaService.Object,
                _loteService.Object,
                _cicloCultivoService.Object,
                _cultivoService.Object,
                _catalogoService.Object,
                _unidadMedidaService.Object,
                _antiforgery.Object,
                _offlineRecentService.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "2"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                if (licenciaClaim != null)
                    claims.Add(new Claim("Licencia", licenciaClaim));
                claims.Add(new Claim("Campania", "1"));
                if (monedaClaim != null)
                    claims.Add(new Claim("Moneda", monedaClaim));

                var claimRol = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (claimRol != null)
                    claims.Add(new Claim(ClaimTypes.Role, claimRol));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identidad)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(OfflineController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static Catalogo CatalogoItem(int id, string nombre, bool activo = true)
            => new() { Id = id, Nombre = nombre, Activo = activo };

        private static UnidadPermitidaDto UnidadItem(int id, string nombre, string sigla)
            => new() { Id = id, Nombre = nombre, Sigla = sigla };

        private void ConfigurarCampaniaOk(EstadosCamapaña estado = EstadosCamapaña.EnCurso)
        {
            _campaniaService
                .Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    EstadosCampania = estado
                }));
        }

        private void ConfigurarCatalogosOk()
        {
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.MetodoSiembra))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CatalogoItem(1, "Directa"),
                    CatalogoItem(2, "Inactiva", activo: false)
                }));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.ProductoAgroquimico))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CatalogoItem(4, "Glifosato")
                }));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.Nutriente))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CatalogoItem(21, "Nitrógeno")
                }));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.TipoFertilizante))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CatalogoItem(20, "Granulado")
                }));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.MetodoAplicacion))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>
                {
                    CatalogoItem(32, "Terrestre")
                }));
        }

        private void ConfigurarDatosBasicos()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>()));
            _cultivoService
                .Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>()));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(It.IsAny<TipoCatalogoEnum>()))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));
        }

        private static GenericResponse<T> LeerRespuesta<T>(IActionResult result, int statusEsperado)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(statusEsperado, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        // ============================================================
        // Atributos / autorización / Index
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeYRoute()
        {
            var tipo = typeof(OfflineController);

            var authorize = tipo.GetCustomAttribute<AuthorizeAttribute>(inherit: true);
            Assert.NotNull(authorize);
            Assert.Equal("AgroFormAuth", authorize!.AuthenticationSchemes);

            var route = tipo.GetCustomAttribute<RouteAttribute>(inherit: true);
            Assert.NotNull(route);
            Assert.Equal("[controller]/[action]", route!.Template);

            Assert.NotNull(typeof(OfflineController).GetMethod(nameof(OfflineController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(OfflineController).GetMethod(nameof(OfflineController.Datos))!
                .GetCustomAttribute<HttpGetAttribute>());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_ConRolAutorizado_DevuelveVista(Roles rol)
        {
            var controller = CrearController(rol);

            var result = controller.Index();

            Assert.IsType<ViewResult>(result);
            var setCookie = controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=1.2.1", setCookie);
        }

        [Fact]
        public void Index_ConIUserContextEfectivo_EscribeCookieConIdentidadEfectiva()
        {
            var controller = CrearController(Roles.Administrador);
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(9);
            userContext.SetupGet(u => u.IdUsuario).Returns(8);
            userContext.SetupGet(u => u.IdCampaña).Returns(7);
            var services = new ServiceCollection();
            services.AddSingleton<IUserContext>(userContext.Object);
            services.AddLogging();
            services.AddMvc();
            services.AddSingleton<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory, Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionaryFactory>();
            controller.ControllerContext.HttpContext.RequestServices = services.BuildServiceProvider();

            var result = controller.Index();

            Assert.IsType<ViewResult>(result);
            var setCookie = controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=9.8.7", setCookie);
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public void Index_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            var controller = CrearController(rol);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public void Index_SinRolValido_EsRechazado()
        {
            var sinRol = CrearController(rol: null, autenticado: true, rolClaim: null);
            Assert.Throws<AccessViolationException>(() => sinRol.Index());

            var rolInvalido = CrearController(rol: null, autenticado: true, rolClaim: "NoExiste");
            Assert.Throws<AccessViolationException>(() => rolInvalido.Index());
        }

        [Fact]
        public void Index_SinAutenticacion_EsRechazado()
        {
            var sinAutenticar = CrearController(autenticado: false);
            Assert.Throws<UnauthorizedAccessException>(() => sinAutenticar.Index());

            var sinIdentidad = new OfflineController(
                _logger.Object,
                _campaniaService.Object,
                _loteService.Object,
                _cicloCultivoService.Object,
                _cultivoService.Object,
                _catalogoService.Object,
                _unidadMedidaService.Object,
                _antiforgery.Object,
                _offlineRecentService.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() },
                    ActionDescriptor = new ControllerActionDescriptor
                    {
                        ControllerName = nameof(OfflineController),
                        ActionName = "Test"
                    }
                }
            };
            Assert.Throws<UnauthorizedAccessException>(() => sinIdentidad.Index());
        }

        [Fact]
        public void Index_SinClaimDeNombre_DevuelveVista()
        {
            var controller = new OfflineController(
                _logger.Object,
                _campaniaService.Object,
                _loteService.Object,
                _cicloCultivoService.Object,
                _cultivoService.Object,
                _catalogoService.Object,
                _unidadMedidaService.Object,
                _antiforgery.Object,
                _offlineRecentService.Object);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "1"),
                        new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                        new Claim("Licencia", "1")
                    }, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(OfflineController),
                    ActionName = "Test"
                }
            };

            Assert.IsType<ViewResult>(controller.Index());
        }

        [Fact]
        public void Index_ConUsuarioNulo_EsRechazado()
        {
            var contexto = new Mock<HttpContext>();
            contexto.SetupGet(h => h.User).Returns((ClaimsPrincipal)null!);
            var controller = new OfflineController(
                _logger.Object,
                _campaniaService.Object,
                _loteService.Object,
                _cicloCultivoService.Object,
                _cultivoService.Object,
                _catalogoService.Object,
                _unidadMedidaService.Object,
                _antiforgery.Object,
                _offlineRecentService.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = contexto.Object,
                    ActionDescriptor = new ControllerActionDescriptor
                    {
                        ControllerName = nameof(OfflineController),
                        ActionName = "Test"
                    }
                }
            };

            Assert.Throws<UnauthorizedAccessException>(() => controller.Index());
        }

        [Fact]
        public void Index_SinHttpContext_EsRechazado()
        {
            var controller = new OfflineController(
                _logger.Object,
                _campaniaService.Object,
                _loteService.Object,
                _cicloCultivoService.Object,
                _cultivoService.Object,
                _catalogoService.Object,
                _unidadMedidaService.Object,
                _antiforgery.Object,
                _offlineRecentService.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = null!,
                    ActionDescriptor = new ControllerActionDescriptor
                    {
                        ControllerName = nameof(OfflineController),
                        ActionName = "Test"
                    }
                }
            };

            Assert.Throws<UnauthorizedAccessException>(() => controller.Index());
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Datos_SinRolAdministrador_EsRechazado(Roles? rol)
        {
            var controller = CrearController(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Datos());
        }

        [Fact]
        public async Task Datos_SinAutenticacion_EsRechazado()
        {
            var controller = CrearController(autenticado: false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.Datos());
        }

        // ============================================================
        // Datos: camino feliz y contrato JSON
        // ============================================================

        [Fact]
        public async Task Datos_ConDatosCompletos_DevuelveContratoEsperado()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new()
                    {
                        Id = 10,
                        Nombre = "Lote 1",
                        Campo = new Campo { Nombre = "Campo A" }
                    },
                    new()
                    {
                        Id = 11,
                        Nombre = "Lote 2",
                        Campo = null!
                    }
                }));
            _cicloCultivoService
                .Setup(s => s.ObtenerCiclosActivosAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo>
                {
                    new()
                    {
                        Id = 5,
                        IdLote = 10,
                        IdCultivo = 2
                    }
                }));
            _cultivoService
                .Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 2, Nombre = "Soja" }
                }));
            ConfigurarCatalogosOk();
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Siembra))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Superficie",
                        NombrePropiedad = "Superficie",
                        IdUnidadPredeterminada = 24,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(24, "Acre", "ac") }
                    },
                    new() { NombreCampo = "Densidad", NombrePropiedad = "Densidad", IdUnidadPredeterminada = null }
                });
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Pulverizacion))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Volumen",
                        NombrePropiedad = "Volumen",
                        IdUnidadPredeterminada = 23,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(23, "Metro cúbico por Hectárea", "m³/Ha") }
                    },
                    new() { NombreCampo = "Dosis", NombrePropiedad = "Dosis", IdUnidadPredeterminada = null }
                });
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Fertilizado))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Dosis",
                        NombrePropiedad = "Dosis",
                        IdUnidadPredeterminada = 1,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(1, "Kilogramo por Hectárea", "Kg/Ha") }
                    },
                    new()
                    {
                        NombreCampo = "Cantidad",
                        NombrePropiedad = "Cantidad",
                        IdUnidadPredeterminada = 2,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(2, "Kilogramo", "Kg") }
                    }
                });
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Cosecha))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Rendimiento",
                        NombrePropiedad = "Rendimiento",
                        IdUnidadPredeterminada = 7,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(7, "Tonelada por Hectárea", "Tn/Ha") }
                    },
                    new()
                    {
                        NombreCampo = "Superficie",
                        NombrePropiedad = "SuperficieCosechada",
                        IdUnidadPredeterminada = 6,
                        Unidades = new List<UnidadPermitidaDto> { UnidadItem(6, "Hectárea", "Ha") }
                    }
                });

            var controller = CrearController(rol: Roles.Administrador, monedaClaim: ((int)Monedas.DolarOficial).ToString());
            var fechaEsperada = TimeHelper.GetArgentinaTime()
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var result = await controller.Datos();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<OfflineDatosVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos sin conexión obtenidos correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal("token-csrf", response.Object.CsrfToken);
            Assert.Equal("no-store", controller.ControllerContext.HttpContext.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("no-cache", controller.ControllerContext.HttpContext.Response.Headers["Pragma"].ToString());

            var jsonTexto = JsonSerializer.Serialize(response.Object, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            using var documento = JsonDocument.Parse(jsonTexto);
            var root = documento.RootElement;

            Assert.Equal(1, root.GetProperty("idLicencia").GetInt32());
            Assert.Equal(2, root.GetProperty("idUsuario").GetInt32());
            Assert.Equal(fechaEsperada, root.GetProperty("fechaServidor").GetString());
            Assert.True(root.GetProperty("esDolarDefault").GetBoolean());
            Assert.Equal("token-csrf", root.GetProperty("csrfToken").GetString());
            var setCookie = controller.ControllerContext.HttpContext.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=1.2.1", setCookie);

            var campania = root.GetProperty("campania");
            Assert.Equal(1, campania.GetProperty("id").GetInt32());
            Assert.Equal("2026/27", campania.GetProperty("nombre").GetString());
            Assert.Equal("En Curso", campania.GetProperty("estado").GetString());

            var lotes = root.GetProperty("lotes");
            Assert.Equal(2, lotes.GetArrayLength());
            Assert.Equal(10, lotes[0].GetProperty("id").GetInt32());
            Assert.Equal("Lote 1", lotes[0].GetProperty("nombre").GetString());
            Assert.Equal("Campo A", lotes[0].GetProperty("campoNombre").GetString());
            Assert.Equal(5, lotes[0].GetProperty("idCicloActivo").GetInt32());
            Assert.Equal(2, lotes[0].GetProperty("idCultivoActivo").GetInt32());
            Assert.Equal(11, lotes[1].GetProperty("id").GetInt32());
            Assert.Equal(string.Empty, lotes[1].GetProperty("campoNombre").GetString());
            Assert.Equal(JsonValueKind.Null, lotes[1].GetProperty("idCicloActivo").ValueKind);
            Assert.Equal(JsonValueKind.Null, lotes[1].GetProperty("idCultivoActivo").ValueKind);

            var cultivos = root.GetProperty("cultivos");
            Assert.Equal(1, cultivos.GetArrayLength());
            Assert.Equal(2, cultivos[0].GetProperty("id").GetInt32());
            Assert.Equal("Soja", cultivos[0].GetProperty("nombre").GetString());

            var unidades = root.GetProperty("unidades");
            Assert.Equal(24, unidades.GetProperty("superficie").GetProperty("id").GetInt32());
            Assert.Equal("Acre", unidades.GetProperty("superficie").GetProperty("nombre").GetString());
            Assert.Equal("ac", unidades.GetProperty("superficie").GetProperty("sigla").GetString());
            Assert.Equal(1, unidades.GetProperty("densidad").GetProperty("id").GetInt32());
            Assert.Equal("Kilogramo por Hectárea", unidades.GetProperty("densidad").GetProperty("nombre").GetString());
            Assert.Equal("Kg/Ha", unidades.GetProperty("densidad").GetProperty("sigla").GetString());
            Assert.Equal(23, unidades.GetProperty("volumen").GetProperty("id").GetInt32());
            Assert.Equal("Metro cúbico por Hectárea", unidades.GetProperty("volumen").GetProperty("nombre").GetString());
            Assert.Equal("m³/Ha", unidades.GetProperty("volumen").GetProperty("sigla").GetString());
            Assert.Equal(3, unidades.GetProperty("dosisPulverizacion").GetProperty("id").GetInt32());
            Assert.Equal("Litro por Hectárea", unidades.GetProperty("dosisPulverizacion").GetProperty("nombre").GetString());
            Assert.Equal("Lt/Ha", unidades.GetProperty("dosisPulverizacion").GetProperty("sigla").GetString());
            Assert.Equal(1, unidades.GetProperty("dosisFertilizacion").GetProperty("id").GetInt32());
            Assert.Equal("Kilogramo por Hectárea", unidades.GetProperty("dosisFertilizacion").GetProperty("nombre").GetString());
            Assert.Equal("Kg/Ha", unidades.GetProperty("dosisFertilizacion").GetProperty("sigla").GetString());
            Assert.Equal(2, unidades.GetProperty("cantidad").GetProperty("id").GetInt32());
            Assert.Equal("Kilogramo", unidades.GetProperty("cantidad").GetProperty("nombre").GetString());
            Assert.Equal("Kg", unidades.GetProperty("cantidad").GetProperty("sigla").GetString());
            Assert.Equal(7, unidades.GetProperty("rendimiento").GetProperty("id").GetInt32());
            Assert.Equal("Tonelada por Hectárea", unidades.GetProperty("rendimiento").GetProperty("nombre").GetString());
            Assert.Equal("Tn/Ha", unidades.GetProperty("rendimiento").GetProperty("sigla").GetString());
            Assert.Equal(6, unidades.GetProperty("superficieCosechada").GetProperty("id").GetInt32());
            Assert.Equal("Hectárea", unidades.GetProperty("superficieCosechada").GetProperty("nombre").GetString());
            Assert.Equal("Ha", unidades.GetProperty("superficieCosechada").GetProperty("sigla").GetString());

            var operaciones = root.GetProperty("operaciones");
            var siembra = operaciones.GetProperty("siembra");
            Assert.Equal((int)TipoActividadEnum.Siembra, siembra.GetProperty("idTipoActividad").GetInt32());
            Assert.Equal(1, siembra.GetProperty("metodosSiembra").GetArrayLength());
            Assert.Equal(1, siembra.GetProperty("metodosSiembra")[0].GetProperty("id").GetInt32());
            Assert.Equal("Directa", siembra.GetProperty("metodosSiembra")[0].GetProperty("nombre").GetString());

            var pulverizacion = operaciones.GetProperty("pulverizacion");
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, pulverizacion.GetProperty("idTipoActividad").GetInt32());
            Assert.Equal("Glifosato", pulverizacion.GetProperty("productos")[0].GetProperty("nombre").GetString());

            var fertilizacion = operaciones.GetProperty("fertilizacion");
            Assert.Equal((int)TipoActividadEnum.Fertilizado, fertilizacion.GetProperty("idTipoActividad").GetInt32());
            Assert.Equal("Nitrógeno", fertilizacion.GetProperty("nutrientes")[0].GetProperty("nombre").GetString());
            Assert.Equal("Granulado", fertilizacion.GetProperty("tiposFertilizante")[0].GetProperty("nombre").GetString());
            Assert.Equal("Terrestre", fertilizacion.GetProperty("metodosAplicacion")[0].GetProperty("nombre").GetString());

            var cosecha = operaciones.GetProperty("cosecha");
            Assert.Equal((int)TipoActividadEnum.Cosecha, cosecha.GetProperty("idTipoActividad").GetInt32());

            var tiposGasto = operaciones.GetProperty("gasto").GetProperty("tiposGasto");
            Assert.Equal(6, tiposGasto.GetArrayLength());
            Assert.Equal(0, tiposGasto[0].GetProperty("id").GetInt32());
            Assert.Equal("Sueldo", tiposGasto[0].GetProperty("nombre").GetString());
            Assert.Equal((int)TipoGastoEnum.Otros, tiposGasto[4].GetProperty("id").GetInt32());
            Assert.Equal("Otros", tiposGasto[4].GetProperty("nombre").GetString());
            Assert.Equal((int)TipoGastoEnum.Insumos, tiposGasto[5].GetProperty("id").GetInt32());
            Assert.Equal("Insumos", tiposGasto[5].GetProperty("nombre").GetString());

            Assert.Equal(0, root.GetProperty("operacionesRecientes").GetArrayLength());
        }

        [Fact]
        public async Task Datos_ConMonedaPeso_EsDolarDefaultFalse()
        {
            ConfigurarDatosBasicos();
            var controller = CrearController(monedaClaim: ((int)Monedas.Peso).ToString());

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            Assert.False(response.Object!.EsDolarDefault);
            Assert.Empty(response.Object.Lotes);
            Assert.Empty(response.Object.Cultivos);

            var unidades = response.Object.Unidades;
            AssertUnidad(unidades.Superficie, 6, "Hectárea", "Ha");
            AssertUnidad(unidades.Densidad, 1, "Kilogramo por Hectárea", "Kg/Ha");
            AssertUnidad(unidades.Volumen, 3, "Litro por Hectárea", "Lt/Ha");
            AssertUnidad(unidades.DosisPulverizacion, 3, "Litro por Hectárea", "Lt/Ha");
            AssertUnidad(unidades.DosisFertilizacion, 1, "Kilogramo por Hectárea", "Kg/Ha");
            AssertUnidad(unidades.Cantidad, 2, "Kilogramo", "Kg");
            AssertUnidad(unidades.Rendimiento, 7, "Tonelada por Hectárea", "Tn/Ha");
            AssertUnidad(unidades.SuperficieCosechada, 6, "Hectárea", "Ha");
        }

        private static void AssertUnidad(UnidadOfflineDto unidad, int id, string nombre, string sigla)
        {
            Assert.Equal(id, unidad.Id);
            Assert.Equal(nombre, unidad.Nombre);
            Assert.Equal(sigla, unidad.Sigla);
        }

        [Fact]
        public async Task Datos_SinTokenAntiforgery_DevuelveCsrfVacio()
        {
            ConfigurarDatosBasicos();
            _antiforgery
                .Setup(a => a.GetAndStoreTokens(It.IsAny<HttpContext>()))
                .Returns(new AntiforgeryTokenSet(null, null, "__RequestVerificationToken", "X-CSRF-TOKEN"));
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            Assert.Equal(string.Empty, response.Object!.CsrfToken);
        }

        [Fact]
        public async Task Datos_ConConfiguracionDeUnidadesNula_UsaFallbacks()
        {
            ConfigurarDatosBasicos();
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync(It.IsAny<int>()))
                .ReturnsAsync((List<CampoUnidadConfigDto>)null!);
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            AssertFallbackUnidades(response.Object!.Unidades);
        }

        [Fact]
        public async Task Datos_UnidadConfiguradaSinUnidadPermitida_UsaFallback()
        {
            ConfigurarDatosBasicos();
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Siembra))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Superficie",
                        NombrePropiedad = "Superficie",
                        IdUnidadPredeterminada = 99,
                        Unidades = new List<UnidadPermitidaDto>()
                    }
                });
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            AssertFallbackUnidades(response.Object!.Unidades);
        }

        private static void AssertFallbackUnidades(UnidadesOfflineDto unidades)
        {
            AssertUnidad(unidades.Superficie, 6, "Hectárea", "Ha");
            AssertUnidad(unidades.Densidad, 1, "Kilogramo por Hectárea", "Kg/Ha");
            AssertUnidad(unidades.Volumen, 3, "Litro por Hectárea", "Lt/Ha");
            AssertUnidad(unidades.DosisPulverizacion, 3, "Litro por Hectárea", "Lt/Ha");
            AssertUnidad(unidades.DosisFertilizacion, 1, "Kilogramo por Hectárea", "Kg/Ha");
            AssertUnidad(unidades.Cantidad, 2, "Kilogramo", "Kg");
            AssertUnidad(unidades.Rendimiento, 7, "Tonelada por Hectárea", "Tn/Ha");
            AssertUnidad(unidades.SuperficieCosechada, 6, "Hectárea", "Ha");
        }

        [Theory]
        [InlineData(EstadosCamapaña.Finalizada)]
        [InlineData(EstadosCamapaña.Cancelada)]
        public async Task Datos_CampaniaFinalizadaOCancelada_DevuelveBadRequest(EstadosCamapaña estado)
        {
            ConfigurarCampaniaOk(estado);
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Contains("finalizada o cancelada", response.Message);
            Assert.Equal("no-store", controller.ControllerContext.HttpContext.Response.Headers["Cache-Control"].ToString());
            _loteService.Verify(s => s.GetAllWithDetailsAsync(), Times.Never);
        }

        // ============================================================
        // Datos: errores funcionales y de servicios
        // ============================================================

        [Fact]
        public async Task Datos_SinLicenciaActiva_DevuelveBadRequest()
        {
            var controller = CrearController(licenciaClaim: null);

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Contains("licencia activa", response.Message);
            _campaniaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Datos_SinCampaniaActiva_DevuelveBadRequest()
        {
            _campaniaService
                .Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.Failure("No existe una Campaña en curso", "NOT_FOUND"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Contains("Campaña en curso", response.Message);
        }

        [Fact]
        public async Task Datos_LotesFalla_DevuelveBadRequest()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.Failure("No se pudieron leer los lotes", "DATABASE_ERROR"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Equal("No se pudieron leer los lotes", response.Message);
        }

        [Fact]
        public async Task Datos_CiclosActivosFalla_DevuelveBadRequest()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 10, Nombre = "Lote 1", Campo = new Campo { Nombre = "Campo A" } }
                }));
            _cicloCultivoService
                .Setup(s => s.ObtenerCiclosActivosAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.Failure("Error al obtener ciclo", "DATABASE_ERROR"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener ciclo", response.Message);
        }

        [Fact]
        public async Task Datos_ConVariosCiclosActivosPorLote_UsaElPrimeroDeCadaLote()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 10, Nombre = "Lote 1", Campo = new Campo { Nombre = "Campo A" } },
                    new() { Id = 11, Nombre = "Lote 2", Campo = new Campo { Nombre = "Campo B" } }
                }));
            _cicloCultivoService
                .Setup(s => s.ObtenerCiclosActivosAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo>
                {
                    new() { Id = 5, IdLote = 10, IdCultivo = 2 },
                    new() { Id = 6, IdLote = 10, IdCultivo = 3 },
                    new() { Id = 7, IdLote = 11, IdCultivo = 4 }
                }));
            _cultivoService
                .Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>()));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(It.IsAny<TipoCatalogoEnum>()))
                .ReturnsAsync(OperationResult<List<Catalogo>>.SuccessResult(new List<Catalogo>()));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.Equal(5, response.Object!.Lotes.Single(l => l.Id == 10).IdCicloActivo);
            Assert.Equal(2, response.Object.Lotes.Single(l => l.Id == 10).IdCultivoActivo);
            Assert.Equal(7, response.Object.Lotes.Single(l => l.Id == 11).IdCicloActivo);
            Assert.Equal(4, response.Object.Lotes.Single(l => l.Id == 11).IdCultivoActivo);
        }

        [Fact]
        public async Task Datos_CultivosFalla_DevuelveBadRequest()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>()));
            _cultivoService
                .Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.Failure("Error al obtener cultivos", "DATABASE_ERROR"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener cultivos", response.Message);
        }

        [Fact]
        public async Task Datos_CatalogoFalla_DevuelveBadRequest()
        {
            ConfigurarCampaniaOk();
            _loteService
                .Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>()));
            _cultivoService
                .Setup(s => s.GetVisibleByLicenseAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>()));
            _catalogoService
                .Setup(s => s.GetByTipoForLicenseAsync(TipoCatalogoEnum.MetodoSiembra))
                .ReturnsAsync(OperationResult<List<Catalogo>>.Failure("Error de catálogo", "DATABASE_ERROR"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Equal("Error de catálogo", response.Message);
        }

        [Fact]
        public async Task Datos_ServicioLanzaExcepcionInesperada_Devuelve500SinDetalle()
        {
            _campaniaService
                .Setup(s => s.GetCurrent())
                .ThrowsAsync(new InvalidOperationException("detalle interno secreto"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(response.Success);
            Assert.Equal("No se pudieron obtener los datos sin conexión.", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
        }

        [Fact]
        public async Task Datos_ServicioLanzaUnauthorized_RedirigeAlLogin()
        {
            _campaniaService
                .Setup(s => s.GetCurrent())
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));

            var controller = CrearController();
            var result = await controller.Datos();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }

        [Fact]
        public async Task Datos_ServicioLanzaAccessViolation_Devuelve403()
        {
            _campaniaService
                .Setup(s => s.GetCurrent())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            var controller = CrearController();
            var result = await controller.Datos();

            var response = LeerRespuesta<object>(result, StatusCodes.Status403Forbidden);
            Assert.False(response.Success);
        }

        // ============================================================
        // Datos: operaciones recientes (caché editable offline)
        // ============================================================

        [Fact]
        public async Task Datos_ConOperacionesRecientes_AsignaListaYContratoJson()
        {
            ConfigurarDatosBasicos();
            _offlineRecentService
                .Setup(s => s.ObtenerRecientesAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OperacionRecienteOfflineDto>>.SuccessResult(
                    new List<OperacionRecienteOfflineDto>
                    {
                        new()
                        {
                            Tipo = "siembra",
                            Id = 10,
                            IdTipoActividad = (int)TipoActividadEnum.Siembra,
                            Etiqueta = "Siembra · Lote 1 · 2026-12-24",
                            Fecha = "2026-12-24",
                            Costo = 100m,
                            EsDolar = true,
                            Observacion = "Obs",
                            IdLote = 10,
                            IdCultivo = 2,
                            IdCicloCultivo = 5,
                            IdAdjunto = 7,
                            DatosEspecificos = new DatosEspecificosOfflineDto
                            {
                                Costo = 100m,
                                EsDolar = true,
                                IdCultivo = 2,
                                Superficie = 12.5m,
                                IdUnidadSuperficie = 6
                            }
                        }
                    }));
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            var reciente = Assert.Single(response.Object!.OperacionesRecientes);
            Assert.Equal(10, reciente.Id);
            _offlineRecentService.Verify(
                s => s.ObtenerRecientesAsync(1, It.IsAny<CancellationToken>()), Times.Once);

            var json = JsonSerializer.Serialize(response.Object, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            using var documento = JsonDocument.Parse(json);
            var item = documento.RootElement.GetProperty("operacionesRecientes")[0];
            Assert.Equal("siembra", item.GetProperty("tipo").GetString());
            Assert.Equal(10, item.GetProperty("id").GetInt32());
            Assert.Equal(7, item.GetProperty("idAdjunto").GetInt32());
            Assert.Equal(12.5m, item.GetProperty("datosEspecificos").GetProperty("superficie").GetDecimal());
        }

        [Fact]
        public async Task Datos_CuandoServicioRecientesFalla_DevuelveBadRequest()
        {
            ConfigurarDatosBasicos();
            _offlineRecentService
                .Setup(s => s.ObtenerRecientesAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OperacionRecienteOfflineDto>>.Failure(
                    "No se pudieron cargar las operaciones recientes.", "DATABASE_ERROR"));
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Equal("No se pudieron cargar las operaciones recientes.", response.Message);
        }

        [Fact]
        public async Task Datos_CuandoServicioRecientesDevuelveNull_UsaListaVacia()
        {
            ConfigurarDatosBasicos();
            _offlineRecentService
                .Setup(s => s.ObtenerRecientesAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OperacionRecienteOfflineDto>>.SuccessResult(null!));
            var controller = CrearController();

            var result = await controller.Datos();

            var response = LeerRespuesta<OfflineDatosVM>(result, StatusCodes.Status200OK);
            Assert.True(response.Success);
            Assert.NotNull(response.Object!.OperacionesRecientes);
            Assert.Empty(response.Object.OperacionesRecientes);
        }
    }
}
