using System.Runtime.CompilerServices;
using AgroForm.Web.Utilities;

namespace AgroForm.Tests
{
    /// <summary>
    /// Configura Mapster una sola vez al cargar el ensamblado de tests. Antes
    /// cada clase llamaba a MapsterConfig.Configure() en su constructor o en un
    /// test, mutando TypeAdapterConfig.GlobalSettings mientras otras clases de
    /// xUnit mapeaban en paralelo (carrera no determinista).
    /// </summary>
    internal static class TestMapsterSetup
    {
        [ModuleInitializer]
        internal static void Inicializar()
        {
            MapsterConfig.Configure();
        }
    }
}
