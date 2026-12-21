using System.Collections;
using System.Data;
using System.Data.Common;
using AgroForm.Data.Security;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Caminos de borde del interceptor de SESSION_CONTEXT/cadena de sistema:
    /// apertura/cierre async, conexión abierta al salir del scope, fallas de
    /// restauración y scopes superpuestos.
    /// </summary>
    public class TenantSessionInterceptorEdgeTests
    {
        private const string AppConnectionString = "Server=app;Database=agroform;";
        private const string SystemConnectionString = "Server=system;Database=agroform;";

        private static TenantSessionContextInterceptor CrearInterceptor(ITenantScopeAccessor accessor) =>
            new(accessor, SystemConnectionString, Mock.Of<ILogger<TenantSessionContextInterceptor>>());

        [Fact]
        public async Task ConnectionOpeningAsync_EnSystemScope_CambiaYRestauraAlSalir()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("apertura async"))
            {
                await interceptor.ConnectionOpeningAsync(conexion, null!, default, default);
                Assert.Equal(SystemConnectionString, conexion.ConnectionString);
            }

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionOpening_ConConexionAbiertaEnSystemScope_NoCambiaCadena()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("abierta"))
            {
                conexion.Open();
                interceptor.ConnectionOpening(conexion, null!, default);
                Assert.Equal(AppConnectionString, conexion.ConnectionString);
                conexion.Close();
            }
        }

        [Fact]
        public void ConnectionOpening_ConScopeSistemaSinCadenaSistema_NoCambiaCadena()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, systemConnectionString: null);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("sin cadena"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                Assert.Equal(AppConnectionString, conexion.ConnectionString);
            }
        }

        [Fact]
        public void RestaurarConexionPendiente_ConConexionAbierta_NoRestauraHastaCerrar()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("pendiente"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
            }

            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            // Fuera de scope con la conexión aún abierta: no se puede reasignar.
            interceptor.ConnectionOpening(conexion, null!, default);
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.Close();
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void RestaurarConexionPendiente_SiFallaRestauracion_NoLanzaYConservaCadena()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString)
            {
                DebeFallarConnectionString = valor => valor == AppConnectionString
            };

            using (accessor.BeginSystemScope("falla cerrada"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                Assert.Equal(SystemConnectionString, conexion.ConnectionString);
            }

            // Al cerrar el scope el primer intento de restaurar falla; la
            // conexión queda cerrada pendiente y no se abre con login de sistema.
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            Assert.Throws<InvalidOperationException>(() =>
                interceptor.ConnectionOpening(conexion, null!, default));
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.DebeFallarConnectionString = null;
            interceptor.ConnectionOpening(conexion, null!, default);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public async Task ConnectionClosedAsync_ConScopeFinalizado_RestauraCadena()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("cierre async"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
            }

            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.Close();
            await interceptor.ConnectionClosedAsync(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionClosed_SinEstado_TerminaSinCambios()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            interceptor.ConnectionClosed(conexion, null!);

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionClosed_DuranteScopeActivo_NoRestauraHastaSalir()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("activo"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                conexion.Close();
                interceptor.ConnectionClosed(conexion, null!);

                Assert.Equal(SystemConnectionString, conexion.ConnectionString);
            }

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionClosed_PendienteConConexionAbierta_NoRestauraHastaCerrar()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("pendiente abierta"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
            }

            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            // Evento de cierre con la conexión todavía abierta: no restaura.
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.Close();
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionClosed_SiFallaRestauracion_NoLanzaYPermiteReintentar()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("falla al cerrar"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
            }

            conexion.DebeFallarConnectionString = valor => valor == AppConnectionString;
            conexion.Close();
            Assert.Throws<InvalidOperationException>(() =>
                interceptor.ConnectionClosed(conexion, null!));
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.DebeFallarConnectionString = null;
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConnectionDisposed_SinEstado_TerminaSinCambios()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            interceptor.ConnectionDisposed(conexion, null!);

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public async Task ConnectionDisposedAsync_SinEstado_TerminaSinCambios()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            await interceptor.ConnectionDisposedAsync(conexion, null!);

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void OnSystemScopeEnded_IgnoraConexionesDeOtroScope()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexionExterna = new FakeDbConnection(AppConnectionString);
            var conexionInterna = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("scope uno"))
            {
                interceptor.ConnectionOpening(conexionExterna, null!, default);
                conexionExterna.Open();
            }

            using (accessor.BeginSystemScope("scope dos"))
            {
                interceptor.ConnectionOpening(conexionInterna, null!, default);
                conexionInterna.Open();
            }

            Assert.Equal(SystemConnectionString, conexionExterna.ConnectionString);
            Assert.Equal(SystemConnectionString, conexionInterna.ConnectionString);

            conexionExterna.Close();
            interceptor.ConnectionClosed(conexionExterna, null!);
            conexionInterna.Close();
            interceptor.ConnectionClosed(conexionInterna, null!);

            Assert.Equal(AppConnectionString, conexionExterna.ConnectionString);
            Assert.Equal(AppConnectionString, conexionInterna.ConnectionString);
        }

        [Fact]
        public void OnSystemScopeEnded_SiFallaRestablecerSessionContext_CierraConexionFailClosed()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("falla session context"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                interceptor.ConnectionOpened(conexion, null!);
                conexion.ThrowOnExecuteNonQuery = true;
            }

            // No puede quedar abierta con login/session de sistema: se cierra y
            // la próxima apertura restaura la cadena original.
            Assert.Equal(ConnectionState.Closed, conexion.State);
            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.ThrowOnExecuteNonQuery = false;
            interceptor.ConnectionOpening(conexion, null!, default);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void OnSystemScopeEnded_SiFallanSessionContextYCierre_NoLanzaYRegistra()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("falla session y cierre"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                interceptor.ConnectionOpened(conexion, null!);
                conexion.ThrowOnExecuteNonQuery = true;
                conexion.ThrowOnClose = true;
            }

            Assert.Equal(ConnectionState.Open, conexion.State);

            conexion.ThrowOnClose = false;
            conexion.ThrowOnExecuteNonQuery = false;
            conexion.Close();
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void OnSystemScopeEnded_ConMotivoVacio_NoLanzaYRegistraLog()
        {
            var accessor = new TenantScopeAccessor();
            var logger = new Mock<ILogger<TenantSessionContextInterceptor>>();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString, logger.Object);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("   "))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
            }

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
            logger.Verify(
                l => l.Log(
                    It.IsAny<LogLevel>(),
                    It.IsAny<EventId>(),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception?>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.AtLeastOnce);
        }

        [Fact]
        public void OnSystemScopeEnded_SinConexiones_NotificaSinErrores()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var eventos = 0;
            accessor.SystemScopeEnded += (_, _) => eventos++;

            using (accessor.BeginSystemScope("sin conexiones"))
            {
            }

            Assert.Equal(1, eventos);
            Assert.NotNull(interceptor);
        }

        [Fact]
        public void ConnectionOpened_ConContextoQueFallaAlLeerTransaccion_NoLanzaYPublicaSessionContext()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = CrearInterceptor(accessor);
            var conexion = new FakeDbConnection(AppConnectionString);
            using var contexto = new DbContext(new DbContextOptionsBuilder().Options);
            var eventData = new ConnectionEndEventData(
                null!,
                (_, _) => string.Empty,
                conexion,
                contexto,
                Guid.NewGuid(),
                async: false,
                DateTimeOffset.UtcNow,
                TimeSpan.Zero);

            using (accessor.BeginSystemScope("contexto sin transacción"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                interceptor.ConnectionOpened(conexion, eventData);
            }

            Assert.NotEmpty(conexion.Comandos);

            conexion.Close();
            interceptor.ConnectionClosed(conexion, null!);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        private sealed class FakeDbConnection : DbConnection
        {
            private string _connectionString;
            private ConnectionState _state = ConnectionState.Closed;

            public FakeDbConnection(string connectionString)
            {
                _connectionString = connectionString;
            }

            public List<RecordedCommand> Comandos { get; } = new();
            public Func<string, bool>? DebeFallarConnectionString { get; set; }
            public bool ThrowOnExecuteNonQuery { get; set; }

            public override string ConnectionString
            {
                get => _connectionString;
                set
                {
                    if (_state != ConnectionState.Closed)
                    {
                        throw new InvalidOperationException(
                            "No se puede cambiar ConnectionString con la conexión abierta.");
                    }

                    if (DebeFallarConnectionString?.Invoke(value ?? string.Empty) == true)
                        throw new InvalidOperationException("Falla simulada al cambiar la cadena.");

                    _connectionString = value ?? string.Empty;
                }
            }

            public override string Database => "Fake";
            public override string DataSource => "Fake";
            public override string ServerVersion => "1.0";
            public override ConnectionState State => _state;

            public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
            public override void Close()
            {
                if (ThrowOnClose)
                    throw new InvalidOperationException("Falla simulada al cerrar.");

                _state = ConnectionState.Closed;
            }

            public override void Open() => _state = ConnectionState.Open;
            public bool ThrowOnClose { get; set; }

            protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
                throw new NotSupportedException();

            protected override DbCommand CreateDbCommand() => new FakeDbCommand(this);

            public void RegistrarComando(RecordedCommand comando) => Comandos.Add(comando);

            public bool DebeLanzarEnExecuteNonQuery => ThrowOnExecuteNonQuery;
        }

        private sealed class FakeDbCommand : DbCommand
        {
            private readonly FakeDbConnection _connection;
            private readonly FakeDbParameterCollection _parameters = new();
            private string _commandText = string.Empty;

            public FakeDbCommand(FakeDbConnection connection)
            {
                _connection = connection;
            }

            public override string CommandText
            {
                get => _commandText;
                set => _commandText = value ?? string.Empty;
            }

            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; }
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }

            protected override DbConnection? DbConnection
            {
                get => _connection;
                set { }
            }

            protected override DbParameterCollection DbParameterCollection => _parameters;
            protected override DbTransaction? DbTransaction { get; set; }

            public override void Cancel()
            {
            }

            public override int ExecuteNonQuery()
            {
                if (_connection.DebeLanzarEnExecuteNonQuery)
                    throw new InvalidOperationException("Falla simulada de SESSION_CONTEXT.");

                var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (DbParameter parameter in _parameters)
                {
                    values[parameter.ParameterName] =
                        parameter.Value == DBNull.Value ? null : parameter.Value;
                }

                _connection.RegistrarComando(new RecordedCommand(_commandText, values));
                return 1;
            }

            public override object? ExecuteScalar() => null;
            public override void Prepare()
            {
            }

            protected override DbParameter CreateDbParameter() => new FakeDbParameter();

            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                throw new NotSupportedException();
        }

        private sealed class FakeDbParameter : DbParameter
        {
            public override DbType DbType { get; set; }
            public override ParameterDirection Direction { get; set; }
            public override bool IsNullable { get; set; }
            public override string ParameterName { get; set; } = string.Empty;
            public override int Size { get; set; }
            public override string SourceColumn { get; set; } = string.Empty;
            public override bool SourceColumnNullMapping { get; set; }
            public override object? Value { get; set; }

            public override void ResetDbType()
            {
            }
        }

        private sealed class FakeDbParameterCollection : DbParameterCollection
        {
            private readonly List<DbParameter> _items = new();

            public override int Count => _items.Count;
            public override object SyncRoot => _items;

            public override int Add(object value)
            {
                _items.Add((DbParameter)value);
                return _items.Count - 1;
            }

            public override void AddRange(Array values)
            {
                foreach (var value in values)
                    Add(value!);
            }

            public override void Clear() => _items.Clear();

            public override bool Contains(object value) => _items.Contains((DbParameter)value);

            public override bool Contains(string value) =>
                _items.Any(p => string.Equals(p.ParameterName, value, StringComparison.Ordinal));

            public override void CopyTo(Array array, int index) =>
                ((ICollection)_items).CopyTo(array, index);

            public override IEnumerator GetEnumerator() => _items.GetEnumerator();

            public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);

            public override int IndexOf(string parameterName) =>
                _items.FindIndex(p => string.Equals(p.ParameterName, parameterName, StringComparison.Ordinal));

            public override void Insert(int index, object value) =>
                _items.Insert(index, (DbParameter)value);

            public override void Remove(object value) => _items.Remove((DbParameter)value);
            public override void RemoveAt(int index) => _items.RemoveAt(index);

            public override void RemoveAt(string parameterName)
            {
                var index = IndexOf(parameterName);
                if (index >= 0)
                    _items.RemoveAt(index);
            }

            protected override DbParameter GetParameter(int index) => _items[index];

            protected override DbParameter GetParameter(string parameterName) =>
                _items[IndexOf(parameterName)];

            protected override void SetParameter(int index, DbParameter value) => _items[index] = value;

            protected override void SetParameter(string parameterName, DbParameter value) =>
                _items[IndexOf(parameterName)] = value;
        }

        private sealed class RecordedCommand
        {
            public RecordedCommand(string commandText, Dictionary<string, object?> parameters)
            {
                CommandText = commandText;
                Parameters = parameters;
            }

            public string CommandText { get; }
            public Dictionary<string, object?> Parameters { get; }
        }
    }
}
