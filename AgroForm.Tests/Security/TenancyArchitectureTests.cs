using System.Reflection;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Evita que una entidad nueva quede fuera del modelo de tenancy.
    /// </summary>
    public class TenancyArchitectureTests
    {
        /// <summary>
        /// Tipos que no son entidades persistidas aunque tengan IdLicencia.
        /// </summary>
        private static readonly Type[] Exclusiones =
        {
            typeof(UserAuth),
            typeof(TenantScope)
        };

        private static AppDbContext CreateModelContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new AppDbContext(
                options,
                NullLogger<AppDbContext>.Instance,
                new TenantScopeAccessor());
        }

        private static bool EsEntidadPersistida(IReadOnlyEntityType tipo)
        {
            return !tipo.IsOwned()
                && tipo.FindPrimaryKey() != null
                && tipo.ClrType.IsClass
                && !tipo.ClrType.IsAbstract
                && !Exclusiones.Contains(tipo.ClrType);
        }

        private static bool TieneCategoriaDeTenancy(Type clrType)
        {
            return typeof(ITenantEntity).IsAssignableFrom(clrType)
                || typeof(IOptionalTenantEntity).IsAssignableFrom(clrType)
                || typeof(IGlobalEntity).IsAssignableFrom(clrType)
                || typeof(ILicenciaVisibility).IsAssignableFrom(clrType);
        }

        [Fact]
        public void TodaEntidadDelModelo_DebeDeclararUnaCategoriaDeTenancy()
        {
            using var context = CreateModelContext();

            var sinCategoria = context.Model.GetEntityTypes()
                .Where(EsEntidadPersistida)
                .Where(t => !TieneCategoriaDeTenancy(t.ClrType))
                .Select(t => t.ClrType.FullName)
                .OrderBy(n => n)
                .ToList();

            Assert.True(sinCategoria.Count == 0,
                "Estas entidades persistidas no declaran categoría de tenancy: "
                + string.Join(", ", sinCategoria));
        }

        [Fact]
        public void TodaEntidadDeTenant_DebeTenerElQueryFilter()
        {
            using var context = CreateModelContext();

            var sinFiltro = context.Model.GetEntityTypes()
                .Where(EsEntidadPersistida)
                .Where(t => typeof(ITenantEntity).IsAssignableFrom(t.ClrType)
                         || typeof(IOptionalTenantEntity).IsAssignableFrom(t.ClrType)
                         || typeof(ILicenciaVisibility).IsAssignableFrom(t.ClrType))
                .Where(t => !t.GetDeclaredQueryFilters().Any(f => f.Key == "TenantFilter"))
                .Select(t => t.ClrType.FullName)
                .OrderBy(n => n)
                .ToList();

            Assert.True(sinFiltro.Count == 0,
                "Estas entidades de tenant no tienen el query filter \"TenantFilter\": "
                + string.Join(", ", sinFiltro));
        }

        [Fact]
        public void AppSettings_NoContienenCredenciales()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var archivos = Directory.GetFiles(
                Path.Combine(raiz, "AgroForm.Web"), "appsettings*.json");

            var infractores = archivos
                .Where(a =>
                {
                    var contenido = File.ReadAllText(a);
                    return contenido.Contains("ClientSecret", StringComparison.OrdinalIgnoreCase)
                        || contenido.Contains("Password=", StringComparison.OrdinalIgnoreCase);
                })
                .Select(a => Path.GetRelativePath(raiz, a))
                .ToList();

            Assert.True(infractores.Count == 0,
                "Los appsettings no deben contener credenciales: " + string.Join(", ", infractores));
        }

        [Fact]
        public void KeyRing_EstaIgnoradoPorGit()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var gitignore = File.ReadAllText(Path.Combine(raiz, ".gitignore"));

            Assert.Contains("AgroForm.Web/keys/", gitignore, StringComparison.Ordinal);
        }

        [Fact]
        public void PublishProfiles_UsanNet10()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var perfiles = Directory.GetFiles(
                Path.Combine(raiz, "AgroForm.Web", "Properties", "PublishProfiles"),
                "*.pubxml");

            Assert.NotEmpty(perfiles);
            foreach (var perfil in perfiles)
            {
                Assert.Contains(
                    "<TargetFramework>net10.0</TargetFramework>",
                    File.ReadAllText(perfil),
                    StringComparison.Ordinal);
            }
        }

        [Fact]
        public void RlsScript_CubreTodasLasTablasDeTenant()
        {
            var scriptPath = BuscarArchivo("Script SQL", "rls_multitenancy.sql");
            var script = File.ReadAllText(scriptPath);

            using var context = CreateModelContext();

            var tablas = context.Model.GetEntityTypes()
                .Where(EsEntidadPersistida)
                .Where(t => typeof(ITenantEntity).IsAssignableFrom(t.ClrType)
                         || typeof(IOptionalTenantEntity).IsAssignableFrom(t.ClrType)
                         || typeof(ILicenciaVisibility).IsAssignableFrom(t.ClrType))
                .Select(t => t.GetTableName())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct()
                .OrderBy(t => t)
                .ToList();

            var faltantes = tablas
                .Where(t => !script.Contains($"dbo.{t}", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.True(faltantes.Count == 0,
                "El script de RLS no menciona estas tablas de tenant: " + string.Join(", ", faltantes));
        }

        private static string BuscarArchivo(params string[] partes)
        {
            var actual = new DirectoryInfo(AppContext.BaseDirectory);
            while (actual != null)
            {
                var candidato = Path.Combine(new[] { actual.FullName }.Concat(partes).ToArray());
                if (File.Exists(candidato))
                    return candidato;

                actual = actual.Parent;
            }

            throw new FileNotFoundException("No se encontró el archivo esperado: " + string.Join("/", partes));
        }

        [Fact]
        public void Produccion_NoUsaIgnoreQueryFilters()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var archivos = new[] { "AgroForm.Business", "AgroForm.Data" }
                .SelectMany(carpeta => Directory.GetFiles(
                    Path.Combine(raiz, carpeta), "*.cs", SearchOption.AllDirectories));

            var infractores = archivos
                .Where(a => File.ReadAllText(a).Contains("IgnoreQueryFilters", StringComparison.Ordinal))
                .Select(a => Path.GetRelativePath(raiz, a))
                .OrderBy(a => a)
                .ToList();

            Assert.True(infractores.Count == 0,
                "No se debe usar IgnoreQueryFilters en producción; usá un scope de sistema: "
                + string.Join(", ", infractores));
        }

        [Fact]
        public void TodaEntidadConIdLicencia_DebeImplementarUnContratoDeTenancy()
        {
            var tipos = typeof(EntityBase).Assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract)
                .Where(t => !Exclusiones.Contains(t))
                .Where(t => t.GetProperty("IdLicencia", BindingFlags.Public | BindingFlags.Instance) != null)
                .Where(t => !typeof(ITenantEntity).IsAssignableFrom(t)
                         && !typeof(IOptionalTenantEntity).IsAssignableFrom(t)
                         && !typeof(ILicenciaVisibility).IsAssignableFrom(t))
                .Select(t => t.FullName)
                .OrderBy(n => n)
                .ToList();

            Assert.True(tipos.Count == 0,
                "Estas entidades declaran IdLicencia pero no implementan ITenantEntity, IOptionalTenantEntity ni ILicenciaVisibility: "
                + string.Join(", ", tipos));
        }

        [Fact]
        public void LasCategoriasDeTenancy_SonMutuamenteExcluyentes()
        {
            var tipos = typeof(EntityBase).Assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract)
                .Where(t => typeof(ITenantEntity).IsAssignableFrom(t)
                         && typeof(IOptionalTenantEntity).IsAssignableFrom(t))
                .Select(t => t.FullName)
                .ToList();

            Assert.True(tipos.Count == 0,
                "Una entidad no puede ser estricta y opcional a la vez: " + string.Join(", ", tipos));
        }
    }
}
