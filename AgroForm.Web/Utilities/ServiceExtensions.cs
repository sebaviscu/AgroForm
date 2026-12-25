using System.Globalization;
using System.Reflection;
using AgroForm.Business.Services;

namespace AgroForm.Web.Utilities
{
    public static class ServiceExtensions
    {
        public static void AddApplicationServices(
            this IServiceCollection services,
            IConfiguration? configuration = null)
        {
            int? timeoutMs = null;
            if (configuration != null
                && int.TryParse(
                    configuration["PlanLicencia:LockTimeoutMs"],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var configurado))
            {
                timeoutMs = configurado;
            }

            PlanLicenciaLock.ConfigurarTimeoutMs(timeoutMs);

            var assembly = Assembly.Load("AgroForm.Business");

            var types = assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Service"))
                .ToList();

            foreach (var implementationType in types)
            {
                var interfaceType = implementationType.GetInterfaces()
                    .FirstOrDefault(i => i.Name == $"I{implementationType.Name}");

                if (interfaceType != null)
                {
                    services.AddScoped(interfaceType, implementationType);
                }
            }
        }
    }
}
