using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Threading.RateLimiting;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Los endpoints costosos tienen rate limit nombrado y los parámetros
    /// acotados para evitar abuso de CPU/consultas desde el cliente.
    /// </summary>
    public class RateLimitAndInputTests
    {
        private static RegistroClimaController CrearController(IRegistroClimaService service)
        {
            var controller = new RegistroClimaController(
                Mock.Of<ILogger<RegistroClimaController>>(),
                service,
                Mock.Of<ILoteService>(),
                Mock.Of<ICampoService>());

            var httpContext = new DefaultHttpContext();
            httpContext.User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(new[]
                {
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "1"),
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "Admin"),
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                    new System.Security.Claims.Claim("Licencia", "1")
                }, "AgroFormAuth"));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(RegistroClimaController),
                    ActionName = nameof(RegistroClimaController.GetDatosLluvia)
                }
            };

            return controller;
        }

        private static string? PolicyName(MemberInfo member)
        {
            return member.GetCustomAttribute<EnableRateLimitingAttribute>(inherit: false)?.PolicyName;
        }

        [Fact]
        public void EndpointsCostosos_TienenPoliticaDeRateLimit()
        {
            Assert.Equal("reportes", PolicyName(typeof(ReporteController)));
            Assert.Equal("satelite", PolicyName(typeof(SateliteController)));
            Assert.Equal("automation", PolicyName(typeof(AutomationController)));
            Assert.Equal("reportes", PolicyName(typeof(RegistroClimaController).GetMethod(nameof(RegistroClimaController.GetDatosLluvia))!));
        }

        [Fact]
        public async Task GetDatosLluvia_MesesExcesivosYCampoNegativo_SeAcotan()
        {
            var service = new Mock<IRegistroClimaService>();
            service.Setup(s => s.GetRegistroClimasAsync(120, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));
            service.Setup(s => s.GetRegistroClimasHistoricoAsync(120, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var resultado = await CrearController(service.Object).GetDatosLluvia(999999, -7);

            Assert.IsType<JsonResult>(resultado);
            service.Verify(s => s.GetRegistroClimasAsync(120, 0), Times.Once);
            service.Verify(s => s.GetRegistroClimasHistoricoAsync(120, 0), Times.Once);
        }

        [Fact]
        public async Task GetDatosLluvia_MesesCero_SeLimitaAlMinimo()
        {
            var service = new Mock<IRegistroClimaService>();
            service.Setup(s => s.GetRegistroClimasAsync(1, 5))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));
            service.Setup(s => s.GetRegistroClimasHistoricoAsync(1, 5))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var resultado = await CrearController(service.Object).GetDatosLluvia(0, 5);

            Assert.IsType<JsonResult>(resultado);
            service.Verify(s => s.GetRegistroClimasAsync(1, 5), Times.Once);
        }

        [Fact]
        public void Politicas_ConstantesCoincidenConNombresDeAtributos()
        {
            Assert.Equal("reportes", RateLimitPolicies.Reportes);
            Assert.Equal("satelite", RateLimitPolicies.Satelite);
            Assert.Equal("automation", RateLimitPolicies.Automatizacion);
            Assert.Equal(RateLimitPolicies.Reportes, PolicyName(typeof(ReporteController)));
            Assert.Equal(RateLimitPolicies.Satelite, PolicyName(typeof(SateliteController)));
            Assert.Equal(RateLimitPolicies.Automatizacion, PolicyName(typeof(AutomationController)));
        }

        [Fact]
        public void RateLimitPolicies_ReportesParticionaPorUsuarioOFallbackIp()
        {
            var conUsuario = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "77"),
                    new Claim("Licencia", "1")
                }, "AgroFormAuth"))
            };
            Assert.Equal("reportes:77", RateLimitPolicies.PartitionReportes(conUsuario).PartitionKey);

            var conIp = new DefaultHttpContext();
            conIp.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
            Assert.Equal("reportes:10.1.2.3", RateLimitPolicies.PartitionReportes(conIp).PartitionKey);

            var sinUsuarioNiIp = new DefaultHttpContext();
            Assert.Equal("reportes:anon", RateLimitPolicies.PartitionReportes(sinUsuarioNiIp).PartitionKey);
        }

        [Fact]
        public void RateLimitPolicies_AutomationConKeyValidaParticionaPorHuellaSinExponerla()
        {
            const string clave = "clave-segura-de-prueba-0123456789";
            var contexto = CrearContextoConConfig(clave);
            contexto.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.9");
            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] = clave;

            var particion = RateLimitPolicies.PartitionAutomatizacion(contexto);

            Assert.StartsWith("automation:key:", particion.PartitionKey);
            Assert.DoesNotContain(clave, particion.PartitionKey);
            Assert.Equal("automation:key:" + ApiKeyComparer.Fingerprint(clave), particion.PartitionKey);
            Assert.Equal(particion.PartitionKey, RateLimitPolicies.PartitionAutomatizacion(contexto).PartitionKey);
        }

        [Fact]
        public void RateLimitPolicies_AutomationConKeyInvalidaOVaciaParticionaPorIp()
        {
            const string clave = "clave-segura-de-prueba-0123456789";
            var contexto = CrearContextoConConfig(clave);
            contexto.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.9");

            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] = "clave-incorrecta";
            Assert.Equal("automation:ip:10.0.0.9", RateLimitPolicies.PartitionAutomatizacion(contexto).PartitionKey);

            contexto.Request.Headers.Remove(RateLimitPolicies.ApiKeyHeader);
            Assert.Equal("automation:ip:10.0.0.9", RateLimitPolicies.PartitionAutomatizacion(contexto).PartitionKey);

            var sinConfiguracion = new DefaultHttpContext();
            Assert.Equal("automation:ip:anon", RateLimitPolicies.PartitionAutomatizacion(sinConfiguracion).PartitionKey);
        }

        [Fact]
        public void RateLimitPolicies_VentanaFijaAgotaPermisosYRechazaExceso()
        {
            var contexto = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "77")
                }, "AgroFormAuth"))
            };
            var particion = RateLimitPolicies.PartitionSatelite(contexto);

            using var limiter = particion.Factory(particion.PartitionKey);
            var leases = new List<RateLimitLease>();
            for (var i = 0; i < RateLimitPolicies.SatelitePermitLimit; i++)
            {
                var lease = limiter.AttemptAcquire(1);
                Assert.True(lease.IsAcquired, $"debería permitir el intento {i + 1}");
                leases.Add(lease);
            }

            using var excedido = limiter.AttemptAcquire(1);
            Assert.False(excedido.IsAcquired);

            foreach (var lease in leases)
                lease.Dispose();
        }

        [Fact]
        public void RateLimitPolicies_PortalParticionaPorIpYTokenSinExponerToken()
        {
            var conToken = new DefaultHttpContext();
            conToken.Connection.RemoteIpAddress = IPAddress.Parse("10.2.3.4");
            conToken.Request.RouteValues["token"] = "token-super-secreto";
            var particion = RateLimitPolicies.PartitionPortal(conToken);
            Assert.StartsWith("portal:10.2.3.4:", particion.PartitionKey);
            Assert.DoesNotContain("token-super-secreto", particion.PartitionKey);

            var sinDatos = new DefaultHttpContext();
            Assert.Equal("portal:anon:sin-token", RateLimitPolicies.PartitionPortal(sinDatos).PartitionKey);
        }

        private static DefaultHttpContext CrearContextoConConfig(string? apiKey)
        {
            var valores = new Dictionary<string, string?>();
            if (apiKey != null)
                valores["Automation:ApiKey"] = apiKey;

            var configuracion = new ConfigurationBuilder()
                .AddInMemoryCollection(valores)
                .Build();
            var provider = new ServiceCollection()
                .AddSingleton<IConfiguration>(configuracion)
                .BuildServiceProvider();

            return new DefaultHttpContext { RequestServices = provider };
        }
    }
}
