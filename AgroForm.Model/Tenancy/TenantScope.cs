using System;
using System.Threading;

namespace AgroForm.Model.Tenancy
{
    /// <summary>
    /// Contexto de tenant resuelto para el request actual. Es inmutable y nunca
    /// proviene del cliente: se construye desde claims + sesión en el servidor.
    /// </summary>
    public interface ITenantScope
    {
        int? IdLicencia { get; }
        int? IdCampania { get; }
        int IdUsuario { get; }
        string UserName { get; }
        bool EsSuperAdmin { get; }
        bool EsScopeSistema { get; }
    }

    /// <summary>
    /// Acceso ambiental (AsyncLocal) al tenant del request. Permite que
    /// <c>AppDbContext</c> aplique los query filters sin depender de la
    /// inyección de servicios scoped en fábricas de contexto.
    /// </summary>
    public interface ITenantScopeAccessor
    {
        ITenantScope? Current { get; }

        /// <summary>Scope de prueba/fallback. En producción queda en null.</summary>
        ITenantScope? Default { get; set; }

        IDisposable BeginScope(ITenantScope scope);

        /// <summary>
        /// Abre un scope de sistema explícito: única vía para leer/escribir sin
        /// filtro de licencia. Debe usarse solo en login, administración y jobs.
        /// </summary>
        IDisposable BeginSystemScope(string motivo);
    }

    public sealed class TenantScope : ITenantScope
    {
        /// <summary>
        /// Scope vacío y fail-closed para consultas sin tenant. Evita null checks
        /// dentro de los query filters.
        /// </summary>
        public static readonly ITenantScope SinScope =
            new TenantScope(null, null, 0, string.Empty, esSuperAdmin: false, esScopeSistema: false);

        public TenantScope(
            int? idLicencia,
            int? idCampania,
            int idUsuario,
            string userName,
            bool esSuperAdmin,
            bool esScopeSistema = false)
        {
            IdLicencia = idLicencia;
            IdCampania = idCampania;
            IdUsuario = idUsuario;
            UserName = userName ?? string.Empty;
            EsSuperAdmin = esSuperAdmin;
            EsScopeSistema = esScopeSistema;
        }

        public int? IdLicencia { get; }
        public int? IdCampania { get; }
        public int IdUsuario { get; }
        public string UserName { get; }
        public bool EsSuperAdmin { get; }
        public bool EsScopeSistema { get; }

        public TenantScope AsSystem() => new(
            IdLicencia, IdCampania, IdUsuario, UserName, EsSuperAdmin, esScopeSistema: true);
    }

    public sealed class TenantScopeAccessor : ITenantScopeAccessor
    {
        private static readonly AsyncLocal<ITenantScope?> Ambient = new();
        private ITenantScope? _default;

        public ITenantScope? Default
        {
            get => _default;
            set
            {
                _default = value;
                // Compatibilidad con tests/servicios que fijan el tenant por
                // defecto sin abrir un scope explícito.
                Ambient.Value = value;
            }
        }

        public ITenantScope? Current => Ambient.Value ?? _default;

        /// <summary>
        /// Scope ambiental puro, sin el fallback de <see cref="Default"/>. Los
        /// query filters lo usan para que un contexto creado con otro accessor
        /// no herede un Default de test.
        /// </summary>
        public static ITenantScope AmbientCurrent => Ambient.Value ?? TenantScope.SinScope;

        public IDisposable BeginScope(ITenantScope scope)
        {
            var previous = Ambient.Value;
            Ambient.Value = scope;
            return new ScopeRestorer(previous);
        }

        public IDisposable BeginSystemScope(string motivo)
        {
            var current = Current;
            Ambient.Value = new TenantScope(
                current?.IdLicencia,
                current?.IdCampania,
                current?.IdUsuario ?? 0,
                current?.UserName ?? "sistema",
                current?.EsSuperAdmin ?? false,
                esScopeSistema: true);
            return new ScopeRestorer(current);
        }

        private sealed class ScopeRestorer : IDisposable
        {
            private readonly ITenantScope? _previous;
            private bool _disposed;

            public ScopeRestorer(ITenantScope? previous) => _previous = previous;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                Ambient.Value = _previous;
            }
        }
    }

    /// <summary>
    /// Se lanza cuando una escritura intenta cruzar el límite de licencia.
    /// </summary>
    public sealed class TenantViolationException : Exception
    {
        public TenantViolationException(string message) : base(message)
        {
        }
    }
}
