using System.Collections;
using System.Data;
using System.Data.Common;
using AgroForm.Data.Security;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AgroForm.Tests.Security
{
    public class TenantScopeLifecycleTests
    {
        private const string AppConnectionString = "Server=app;Database=agroform;";
        private const string SystemConnectionString = "Server=system;Database=agroform;";

        [Fact]
        public void BeginSystemScope_AlAbrirCambiaLaCadenaYAlDisposeLaRestaura_CuandoLaConexionEstaCerrada()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("consulta administrativa"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);

                Assert.Equal(SystemConnectionString, conexion.ConnectionString);
                Assert.NotNull(accessor.CurrentSystemScopeId);
            }

            Assert.Null(accessor.CurrentSystemScopeId);
            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ScopesDeSistemaAnidados_MantienenLaCadenaDeSistemaHastaElUltimoDispose()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexionExterna = new FakeDbConnection(AppConnectionString);
            var conexionInterna = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("scope externo"))
            {
                var scopeIdExterno = accessor.CurrentSystemScopeId;
                Assert.NotNull(scopeIdExterno);

                interceptor.ConnectionOpening(conexionExterna, null!, default);
                Assert.Equal(SystemConnectionString, conexionExterna.ConnectionString);

                using (accessor.BeginSystemScope("scope interno"))
                {
                    Assert.Equal(scopeIdExterno, accessor.CurrentSystemScopeId);

                    interceptor.ConnectionOpening(conexionInterna, null!, default);
                    Assert.Equal(SystemConnectionString, conexionInterna.ConnectionString);
                }

                Assert.True(accessor.Current?.EsScopeSistema);
                Assert.Equal(scopeIdExterno, accessor.CurrentSystemScopeId);
                Assert.Equal(SystemConnectionString, conexionExterna.ConnectionString);
                Assert.Equal(SystemConnectionString, conexionInterna.ConnectionString);
            }

            Assert.False(accessor.Current?.EsScopeSistema ?? false);
            Assert.Null(accessor.CurrentSystemScopeId);
            Assert.Equal(AppConnectionString, conexionExterna.ConnectionString);
            Assert.Equal(AppConnectionString, conexionInterna.ConnectionString);
        }

        [Fact]
        public void SystemScopeEnded_NotificaSoloAlCerrarElUltimoScopeDeSistema()
        {
            var accessor = new TenantScopeAccessor();
            var eventos = new List<TenantSystemScopeEndedEventArgs>();
            accessor.SystemScopeEnded += (_, e) => eventos.Add(e);

            using (accessor.BeginSystemScope("scope externo"))
            {
                using (accessor.BeginSystemScope("scope interno"))
                {
                }

                Assert.Empty(eventos);
            }

            var evento = Assert.Single(eventos);
            Assert.Equal("scope externo", evento.Motivo);
        }

        [Fact]
        public void ConexionAbiertaAlFinalizarScope_NoModificaCadenaAbiertaYRestableceSessionContext()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginScope(new TenantScope(2, 2, 2, "user", esSuperAdmin: false)))
            {
                using (accessor.BeginSystemScope("lectura de sistema"))
                {
                    interceptor.ConnectionOpening(conexion, null!, default);
                    conexion.Open();
                    interceptor.ConnectionOpened(conexion, null!);

                    Assert.Equal(SystemConnectionString, conexion.ConnectionString);
                    var comandoSistema = conexion.Comandos.Last();
                    Assert.Equal(1, comandoSistema.GetInt("@EsSistema"));
                    Assert.Equal(2, comandoSistema.GetInt("@IdLicencia"));
                }

                // La conexión sigue abierta: no se asigna ConnectionString (el
                // fake lanza si se intenta con la conexión abierta) y se
                // restablece SESSION_CONTEXT al scope anterior.
                Assert.Equal(SystemConnectionString, conexion.ConnectionString);
                var comandoRestaurado = conexion.Comandos.Last();
                Assert.Equal(0, comandoRestaurado.GetInt("@EsSistema"));
                Assert.Equal(2, comandoRestaurado.GetInt("@IdLicencia"));
            }
        }

        [Fact]
        public void ConexionAbiertaAlFinalizarScope_SeRestauraAlCerrar()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("scope"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                interceptor.ConnectionOpened(conexion, null!);
            }

            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            conexion.Close();
            interceptor.ConnectionClosed(conexion, null!);

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public void ConexionAbiertaAlFinalizarScope_SeRestauraAntesDeLaProximaApertura()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexion = new FakeDbConnection(AppConnectionString);

            using (accessor.BeginSystemScope("scope"))
            {
                interceptor.ConnectionOpening(conexion, null!, default);
                conexion.Open();
                interceptor.ConnectionOpened(conexion, null!);
            }

            Assert.Equal(SystemConnectionString, conexion.ConnectionString);

            // Simula un cierre no notificado a EF: la próxima apertura fuera de
            // scope igualmente restaura la cadena original antes de abrir.
            conexion.Close();
            interceptor.ConnectionOpening(conexion, null!, default);

            Assert.Equal(AppConnectionString, conexion.ConnectionString);
        }

        [Fact]
        public async Task SinScope_AlAbrirPublicaSessionContextFailClosed()
        {
            var accessor = new TenantScopeAccessor();
            var interceptor = new TenantSessionContextInterceptor(accessor, SystemConnectionString);
            var conexion = new FakeDbConnection(AppConnectionString);

            interceptor.ConnectionOpening(conexion, null!, default);
            conexion.Open();
            await interceptor.ConnectionOpenedAsync(conexion, null!);

            var comando = Assert.Single(conexion.Comandos);
            Assert.Equal(0, comando.GetInt("@EsSistema"));
            Assert.Null(comando.GetInt("@IdLicencia"));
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

                    _connectionString = value ?? string.Empty;
                }
            }

            public override string Database => "Fake";
            public override string DataSource => "Fake";
            public override string ServerVersion => "1.0";
            public override ConnectionState State => _state;

            public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
            public override void Close() => _state = ConnectionState.Closed;
            public override void Open() => _state = ConnectionState.Open;

            protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
                throw new NotSupportedException();

            protected override DbCommand CreateDbCommand() => new FakeDbCommand(this);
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
                var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (DbParameter parameter in _parameters)
                {
                    values[parameter.ParameterName] =
                        parameter.Value == DBNull.Value ? null : parameter.Value;
                }

                _connection.Comandos.Add(new RecordedCommand(_commandText, values));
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

            protected override void SetParameter(int index, DbParameter value) =>
                _items[index] = value;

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

            public int? GetInt(string parameterName)
            {
                if (!Parameters.TryGetValue(parameterName, out var value) || value == null)
                    return null;

                return Convert.ToInt32(value);
            }
        }
    }
}
