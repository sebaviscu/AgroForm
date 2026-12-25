using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public abstract class SuscripcionMercadoPagoTestBase : ServiceTestBase
    {
        protected readonly Mock<IMercadoPagoSuscripcionClient> MpClient = new();

        protected SuscripcionMercadoPagoService CrearServicio(
            IUserContext? userContext = null,
            IConfiguration? configuration = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new SuscripcionMercadoPagoService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                userContext ?? GetService<IUserContext>(),
                TenantAccessor,
                MpClient.Object,
                configuration ?? CrearConfig());
        }

        protected static IUserContext CrearUserContext(
            int? idLicencia,
            bool superAdmin = false,
            string userName = "tester")
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdCampaña).Returns(1);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns(userName);
            mock.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            return mock.Object;
        }

        protected void ConfigurarTenant(int? idLicencia, bool superAdmin = false)
        {
            TenantAccessor.Default = new TenantScope(
                idLicencia, 1, 1, "tester", superAdmin);
        }

        protected static IConfiguration CrearConfig(
            bool? useSandbox = null,
            int? graciaDias = null,
            string? backUrl = null,
            string? publicBaseUrl = null,
            int? timeoutSeconds = null)
        {
            var settings = new Dictionary<string, string?>();
            if (useSandbox.HasValue)
                settings["MercadoPago:UseSandbox"] = useSandbox.Value ? "true" : "false";
            if (graciaDias.HasValue)
                settings["MercadoPago:GraciaDias"] = graciaDias.Value.ToString(CultureInfo.InvariantCulture);
            if (backUrl != null)
                settings["MercadoPago:BackUrl"] = backUrl;
            if (publicBaseUrl != null)
                settings["App:PublicBaseUrl"] = publicBaseUrl;
            if (timeoutSeconds.HasValue)
                settings["MercadoPago:TimeoutSeconds"] = timeoutSeconds.Value.ToString(CultureInfo.InvariantCulture);

            return new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();
        }

        protected Task AgregarPlanAsync(
            int id,
            string codigo,
            string nombre,
            decimal precio,
            int periodicidad = 1,
            bool activo = true,
            int orden = 1,
            string? mpPlanId = null,
            int? maxCampos = null,
            bool permiteSatelite = false,
            bool permiteIA = false)
        {
            return AddTestDataAsync(new PlanLicencia
            {
                Id = id,
                Codigo = codigo,
                Nombre = nombre,
                Descripcion = $"Plan {nombre}",
                PrecioMensual = precio,
                PeriodicidadMeses = periodicidad,
                DiasPrueba = 30,
                MaxCampos = maxCampos,
                MaxHectareas = null,
                MaxLotes = null,
                MaxUsuarios = null,
                MaxCampanias = null,
                MaxPdfPorCampania = null,
                PermiteMarcaAsesor = true,
                PermiteSatelite = permiteSatelite,
                PermiteIA = permiteIA,
                Activo = activo,
                Orden = orden,
                MercadoPagoPreapprovalPlanId = mpPlanId,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "seed"
            });
        }

        protected Task AgregarLicenciaAsync(
            int id = 1,
            bool activo = true,
            bool esPlanGratuito = false,
            int? idPlan = null)
        {
            return AddTestDataAsync(new Licencia
            {
                Id = id,
                RazonSocial = $"Licencia {id}",
                Activo = activo,
                EsPlanGratuito = esPlanGratuito,
                IdPlan = idPlan,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "seed"
            });
        }

        protected Task AgregarSuscripcionAsync(SuscripcionMercadoPago suscripcion)
        {
            suscripcion.RegistrationDate ??= TimeHelper.GetArgentinaTime();
            suscripcion.RegistrationUser ??= "seed";
            return AddTestDataAsync(suscripcion);
        }

        protected Task AgregarPagoAsync(PagoSuscripcion pago)
        {
            pago.RegistrationDate ??= TimeHelper.GetArgentinaTime();
            pago.RegistrationUser ??= "seed";
            return AddTestDataAsync(pago);
        }

        protected static SuscripcionMercadoPago NuevaSuscripcion(
            int id = 0,
            int? idLicencia = null,
            int? idPlan = null,
            string preapprovalId = "pre-1",
            string externalReference = "licencia-1-abc",
            string estado = "pending",
            decimal monto = 29900m,
            int frecuencia = 1,
            DateTime? fechaFinPeriodo = null)
        {
            return new SuscripcionMercadoPago
            {
                Id = id,
                IdLicencia = idLicencia,
                IdPlan = idPlan,
                PreapprovalId = preapprovalId,
                ExternalReference = externalReference,
                Estado = estado,
                Monto = monto,
                Moneda = "ARS",
                FrecuenciaMeses = frecuencia,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                FechaFinPeriodo = fechaFinPeriodo
            };
        }

        protected sealed class InterceptingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<Type, bool> _lanzarEnRepositorio;
            private readonly bool _lanzarAlGuardar;

            public InterceptingUnitOfWork(
                IUnitOfWork inner,
                Func<Type, bool>? lanzarEnRepositorio = null,
                bool lanzarAlGuardar = false)
            {
                _inner = inner;
                _lanzarEnRepositorio = lanzarEnRepositorio ?? (_ => false);
                _lanzarAlGuardar = lanzarAlGuardar;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (_lanzarEnRepositorio(typeof(T)))
                    throw new InvalidOperationException("Fallo de repositorio simulado.");
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync()
            {
                if (_lanzarAlGuardar)
                    throw new InvalidOperationException("Fallo de guardado simulado.");
                return _inner.SaveAsync();
            }
        }
    }
}
