using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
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
        public void AppSettingsExample_NoContieneCredencialesReales()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var ruta = Path.Combine(raiz, "AgroForm.Web", "appsettings.example.json");
            Assert.True(File.Exists(ruta), "No se encontró appsettings.example.json");

            using var documento = JsonDocument.Parse(
                File.ReadAllText(ruta),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

            var infracciones = new List<string>();
            BuscarCredencialesNoVacias(documento.RootElement, string.Empty, infracciones);

            Assert.True(infracciones.Count == 0,
                "appsettings.example.json no debe contener credenciales reales: " + string.Join(", ", infracciones));
        }

        [Fact]
        public void AppSettingsReales_EstanEnGitignore()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var gitignore = File.ReadAllText(Path.Combine(raiz, ".gitignore"));

            Assert.Contains("/AgroForm.Web/appsettings*.json", gitignore, StringComparison.Ordinal);
            Assert.Contains("!/AgroForm.Web/appsettings.example.json", gitignore, StringComparison.Ordinal);
        }

        private static void BuscarCredencialesNoVacias(
            JsonElement elemento,
            string ruta,
            List<string> infracciones)
        {
            switch (elemento.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var propiedad in elemento.EnumerateObject())
                    {
                        var rutaActual = string.IsNullOrEmpty(ruta)
                            ? propiedad.Name
                            : ruta + ":" + propiedad.Name;

                        var esSensible = propiedad.Name.Equals("ClientSecret", StringComparison.OrdinalIgnoreCase)
                            || propiedad.Name.Equals("ApiKey", StringComparison.OrdinalIgnoreCase)
                            || propiedad.Name.Equals("ResendKey", StringComparison.OrdinalIgnoreCase)
                            || rutaActual.StartsWith("ConnectionStrings:", StringComparison.OrdinalIgnoreCase)
                            || rutaActual.StartsWith("DataProtection:KeysPath", StringComparison.OrdinalIgnoreCase);

                        if (esSensible
                            && propiedad.Value.ValueKind == JsonValueKind.String
                            && !string.IsNullOrWhiteSpace(propiedad.Value.GetString()))
                        {
                            infracciones.Add(rutaActual);
                        }

                        BuscarCredencialesNoVacias(propiedad.Value, rutaActual, infracciones);
                    }
                    break;

                case JsonValueKind.Array:
                    var indice = 0;
                    foreach (var item in elemento.EnumerateArray())
                    {
                        BuscarCredencialesNoVacias(item, $"{ruta}[{indice}]", infracciones);
                        indice++;
                    }
                    break;
            }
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
            var carpeta = Path.Combine(raiz, "AgroForm.Web", "Properties", "PublishProfiles");
            if (!Directory.Exists(carpeta))
            {
                // Los *.pubxml locales están ignorados por Git; en un checkout limpio no existen.
                return;
            }

            var perfiles = Directory.GetFiles(carpeta, "*.pubxml");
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

        /// <summary>
        /// GO cierra el batch: un bloque que crea un login vuelve a declarar
        /// la clave y debe validarla en ese mismo batch. Si la validación
        /// quedara solo en el bloque 0, reemplazar ese bloque alcanzaría
        /// para crear el login con el placeholder.
        /// </summary>
        [Fact]
        public void RlsScript_ValidaLasClavesAntesDeCadaCreateLogin()
        {
            var script = File.ReadAllText(BuscarArchivo("Script SQL", "rls_multitenancy.sql"));
            const string marcaCreateLogin = "N'CREATE LOGIN ";
            var batches = Regex.Split(script, @"(?im)^[ \t]*GO[ \t]*\r?$")
                .Where(b => b.Contains(marcaCreateLogin, StringComparison.Ordinal))
                .ToList();

            Assert.True(batches.Count >= 2,
                "Se esperaban los batches de CREATE LOGIN de agroform_app y agroform_system.");

            foreach (var batch in batches)
            {
                var crear = batch.IndexOf(marcaCreateLogin, StringComparison.Ordinal);
                var guardaPlaceholder = Regex.Match(
                    batch, @"CHARINDEX\(N'CAMBIAR_ESTA_CLAVE',\s*@(\w+)\)\s*>\s*0");
                Assert.True(guardaPlaceholder.Success,
                    "El batch que crea un login debe rechazar el placeholder de la clave.");

                var variable = guardaPlaceholder.Groups[1].Value;
                var guardaLongitud = Regex.Match(batch, $@"LEN\(@{variable}\)\s*<\s*12");
                Assert.True(guardaLongitud.Success && guardaLongitud.Index < crear,
                    $"El batch del login debe exigir 12+ caracteres en @{variable} antes de usarla.");

                var aborta = Regex.Match(batch, @";THROW\s+\d+");
                Assert.True(aborta.Success
                            && aborta.Index > guardaPlaceholder.Index
                            && aborta.Index < crear,
                    "La validación debe abortar con THROW antes del CREATE LOGIN.");
            }
        }

        /// <summary>
        /// El runbook de despliegue reemplaza los placeholders de forma global
        /// sobre una copia del script. Todas las menciones al valor de ejemplo
        /// deben ser la misma cadena literal, incluidas las repeticiones por
        /// batch, o quedan logins con claves de ejemplo. El prefijo
        /// CAMBIAR_ESTA_CLAVE de los CHARINDEX se conserva a propósito: es la
        /// detección, no una credencial.
        /// </summary>
        [Fact]
        public void RlsScript_ReemplazoGlobalDePlaceholders_NoDejaPlaceholders()
        {
            var script = File.ReadAllText(BuscarArchivo("Script SQL", "rls_multitenancy.sql"));

            var reemplazado = script
                .Replace("CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR", "ClaveDePrueba_App_123!", StringComparison.Ordinal)
                .Replace("CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR", "ClaveDePrueba_Sys_123!", StringComparison.Ordinal);

            Assert.DoesNotContain("CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR", reemplazado, StringComparison.Ordinal);
            Assert.DoesNotContain("CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR", reemplazado, StringComparison.Ordinal);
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
            var archivos = new[] { "AgroForm.Business", "AgroForm.Data", "AgroForm.Web" }
                .SelectMany(carpeta => Directory.GetFiles(
                    Path.Combine(raiz, carpeta), "*.cs", SearchOption.AllDirectories))
                .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                         && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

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
