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

        /// <summary>
        /// Identificador de la cadena de scopes de sistema activa en el flujo
        /// actual. Los scopes de sistema anidados comparten el mismo valor.
        /// </summary>
        long? CurrentSystemScopeId { get; }

        /// <summary>
        /// Se dispara cuando finaliza el scope de sistema raíz de una cadena,
        /// es decir, al salir del último scope de sistema activo del flujo.
        /// </summary>
        event EventHandler<TenantSystemScopeEndedEventArgs>? SystemScopeEnded;
    }

    /// <summary>
    /// Datos del fin de un scope de sistema. El motivo es el texto interno
    /// declarado en <see cref="ITenantScopeAccessor.BeginSystemScope"/> y no
    /// debe contener datos sensibles.
    /// </summary>
    public sealed class TenantSystemScopeEndedEventArgs : EventArgs
    {
        public TenantSystemScopeEndedEventArgs(long scopeId, string? motivo)
        {
            ScopeId = scopeId;
            Motivo = motivo;
        }

        public long ScopeId { get; }
        public string? Motivo { get; }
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
        private static readonly AsyncLocal<SystemScopeState?> AmbientSystemScope = new();
        private static long _nextSystemScopeId;
        private ITenantScope? _default;

        public event EventHandler<TenantSystemScopeEndedEventArgs>? SystemScopeEnded;

        public ITenantScope? Default
        {
            get => _default;
            set
            {
                _default = value;
                // Compatibilidad con tests/servicios que fijan el tenant por
                // defecto sin abrir un scope explícito.
                Ambient.Value = value;
                AmbientSystemScope.Value = value?.EsScopeSistema == true
                    ? new SystemScopeState(NextSystemScopeId(), motivo: null)
                    : null;
            }
        }

        public ITenantScope? Current => Ambient.Value ?? _default;

        public long? CurrentSystemScopeId =>
            Current?.EsScopeSistema == true ? AmbientSystemScope.Value?.Id : null;

        /// <summary>
        /// Scope ambiental puro, sin el fallback de <see cref="Default"/>. Los
        /// query filters lo usan para que un contexto creado con otro accessor
        /// no herede un Default de test.
        /// </summary>
        public static ITenantScope AmbientCurrent => Ambient.Value ?? TenantScope.SinScope;

        public IDisposable BeginScope(ITenantScope scope)
        {
            var previousAmbient = Ambient.Value;
            var previousSystemScope = AmbientSystemScope.Value;
            SystemScopeState? enteredSystemScope = null;

            if (scope?.EsScopeSistema == true)
            {
                enteredSystemScope = previousAmbient?.EsScopeSistema == true && previousSystemScope != null
                    ? previousSystemScope
                    : new SystemScopeState(NextSystemScopeId(), motivo: null);
                AmbientSystemScope.Value = enteredSystemScope;
            }
            else
            {
                AmbientSystemScope.Value = null;
            }

            Ambient.Value = scope;
            return new ScopeRestorer(this, previousAmbient, previousSystemScope, enteredSystemScope);
        }

        public IDisposable BeginSystemScope(string motivo)
        {
            var current = Current;
            var previousSystemScope = AmbientSystemScope.Value;
            var systemScope = current?.EsScopeSistema == true && previousSystemScope != null
                ? previousSystemScope
                : new SystemScopeState(NextSystemScopeId(), motivo);

            Ambient.Value = new TenantScope(
                current?.IdLicencia,
                current?.IdCampania,
                current?.IdUsuario ?? 0,
                current?.UserName ?? "sistema",
                current?.EsSuperAdmin ?? false,
                esScopeSistema: true);
            AmbientSystemScope.Value = systemScope;
            // Se conserva la semántica histórica: BeginSystemScope restaura el
            // scope resuelto (Current), no el Ambient crudo.
            return new ScopeRestorer(this, current, previousSystemScope, systemScope);
        }

        private static long NextSystemScopeId() => Interlocked.Increment(ref _nextSystemScopeId);

        private void NotifySystemScopeEnded(long scopeId, string? motivo)
        {
            var handler = SystemScopeEnded;
            handler?.Invoke(this, new TenantSystemScopeEndedEventArgs(scopeId, motivo));
        }

        private sealed class SystemScopeState
        {
            public SystemScopeState(long id, string? motivo)
            {
                Id = id;
                Motivo = motivo;
            }

            public long Id { get; }
            public string? Motivo { get; }
        }

        private sealed class ScopeRestorer : IDisposable
        {
            private readonly TenantScopeAccessor _owner;
            private readonly ITenantScope? _previousAmbient;
            private readonly SystemScopeState? _previousSystemScope;
            private readonly SystemScopeState? _enteredSystemScope;
            private bool _disposed;

            public ScopeRestorer(
                TenantScopeAccessor owner,
                ITenantScope? previousAmbient,
                SystemScopeState? previousSystemScope,
                SystemScopeState? enteredSystemScope)
            {
                _owner = owner;
                _previousAmbient = previousAmbient;
                _previousSystemScope = previousSystemScope;
                _enteredSystemScope = enteredSystemScope;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                Ambient.Value = _previousAmbient;
                AmbientSystemScope.Value = _previousSystemScope;

                if (_enteredSystemScope == null)
                    return;

                // Si el scope restaurado sigue siendo de sistema (scope anidado),
                // no se notifica el fin: la cadena sigue activa.
                var restored = Ambient.Value ?? _owner._default;
                if (restored?.EsScopeSistema == true)
                    return;

                _owner.NotifySystemScopeEnded(_enteredSystemScope.Id, _enteredSystemScope.Motivo);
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
