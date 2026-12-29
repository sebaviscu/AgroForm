using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2ClienteAsesorTests : ServiceTestBase
    {
        private readonly IClienteAsesorService _service;

        public Fase2ClienteAsesorTests()
        {
            _service = CrearService();
        }

        private IClienteAsesorService CrearService()
        {
            return new ClienteAsesorService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<ClienteAsesor>>.Instance,
                GetService<IUserContext>());
        }

        private static ClienteAsesor CrearCliente(
            int id,
            string nombre,
            int idLicencia = 1,
            bool activo = true)
            => new()
            {
                Id = id,
                IdLicencia = idLicencia,
                Nombre = nombre,
                Activo = activo,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };

        private static Campo CrearCampo(
            int id,
            string nombre,
            int idLicencia = 1,
            decimal? superficie = null,
            int? idClienteAsesor = null)
            => new()
            {
                Id = id,
                IdLicencia = idLicencia,
                Nombre = nombre,
                Ubicacion = "Ubicación " + id,
                SuperficieHectareas = superficie,
                IdClienteAsesor = idClienteAsesor,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };

        // ============================================================
        // Alta y validaciones
        // ============================================================

        [Fact]
        public async Task CreateAsync_DatosValidos_TrimeaCompletaLicenciaYAuditoria()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "  Establecimiento La Esperanza  ",
                CUIT = " 20-12345678-9 ",
                Contacto = "  Juan Pérez  ",
                Email = "  juan@campo.com  ",
                Telefono = " +54 11 5555-5555 ",
                Observacion = "  Cliente principal  "
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Establecimiento La Esperanza", result.Data!.Nombre);
            Assert.Equal("20-12345678-9", result.Data.CUIT);
            Assert.Equal("Juan Pérez", result.Data.Contacto);
            Assert.Equal("juan@campo.com", result.Data.Email);
            Assert.Equal("+54 11 5555-5555", result.Data.Telefono);
            Assert.Equal("Cliente principal", result.Data.Observacion);
            Assert.True(result.Data.Activo);

            DbContext.ChangeTracker.Clear();
            var entity = await DbContext.ClientesAsesor.AsNoTracking().SingleAsync();
            Assert.Equal(1, entity.IdLicencia);
            Assert.Equal("testuser", entity.RegistrationUser);
            Assert.NotNull(entity.RegistrationDate);
            Assert.True(entity.Activo);
        }

        [Fact]
        public async Task CreateAsync_OpcionalesVacios_SeGuardanComoNull()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente solo nombre",
                CUIT = "   ",
                Contacto = "",
                Email = " ",
                Telefono = " ",
                Observacion = " "
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.CUIT);
            Assert.Null(result.Data.Contacto);
            Assert.Null(result.Data.Email);
            Assert.Null(result.Data.Telefono);
            Assert.Null(result.Data.Observacion);
        }

        [Fact]
        public async Task CreateAsync_EntidadNula_DevuelveValidationError()
        {
            var result = await _service.CreateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidateAsync_EntidadNulaYValida_DevuelveResultadoEsperado()
        {
            var nula = await _service.ValidateAsync(null!);
            var valida = await _service.ValidateAsync(new ClienteAsesor { Nombre = "Cliente" });

            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);
            Assert.True(valida.Success, valida.ErrorMessage);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Nombre\ncon control")]
        public async Task CreateAsync_NombreInvalido_DevuelveValidationError(string? nombre)
        {
            var result = await _service.CreateAsync(new ClienteAsesor { Nombre = nombre! });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("nombre", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_NombreDemasiadoLargo_DevuelveValidationError()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = new string('a', ClienteAsesorService.MaxNombre + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("superar", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("20.12345678.9")]
        [InlineData("20-ABC-9")]
        [InlineData("20 12345678 9")]
        public async Task CreateAsync_CuitInvalido_DevuelveValidationError(string cuit)
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                CUIT = cuit
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("CUIT", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_CuitDemasiadoLargo_DevuelveValidationError()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                CUIT = new string('1', ClienteAsesorService.MaxCUIT + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("CUIT", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_ContactoInvalido_DevuelveValidationError()
        {
            var largo = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Contacto = new string('c', ClienteAsesorService.MaxContacto + 1)
            });
            var control = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Contacto = "Juan\nPérez"
            });

            Assert.False(largo.Success);
            Assert.Equal("VALIDATION_ERROR", largo.ErrorCode);
            Assert.False(control.Success);
            Assert.Equal("VALIDATION_ERROR", control.ErrorCode);
        }

        [Theory]
        [InlineData("sin-arroba")]
        [InlineData("con espacio@test.com")]
        [InlineData("a@b")]
        public async Task CreateAsync_EmailInvalido_DevuelveValidationError(string email)
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Email = email
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("email", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateAsync_EmailDemasiadoLargo_DevuelveValidationError()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Email = new string('a', 195) + "@b.com"
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_TelefonoInvalido_DevuelveValidationError()
        {
            var largo = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Telefono = new string('9', ClienteAsesorService.MaxTelefono + 1)
            });
            var control = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Telefono = "123\n456"
            });

            Assert.False(largo.Success);
            Assert.Equal("VALIDATION_ERROR", largo.ErrorCode);
            Assert.False(control.Success);
            Assert.Equal("VALIDATION_ERROR", control.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ObservacionDemasiadoLarga_DevuelveValidationError()
        {
            var result = await _service.CreateAsync(new ClienteAsesor
            {
                Nombre = "Cliente",
                Observacion = new string('o', ClienteAsesorService.MaxObservacion + 1)
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("observación", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        // ============================================================
        // Duplicados activos por nombre
        // ============================================================

        [Fact]
        public async Task CreateAsync_NombreActivoDuplicado_DevuelveValidationError()
        {
            await AddTestDataAsync(CrearCliente(1, "La Esperanza"));

            var result = await _service.CreateAsync(new ClienteAsesor { Nombre = "  la esperanza " });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("activo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.ClientesAsesor.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_NombreDuplicadoDeClienteInactivo_EsValido()
        {
            await AddTestDataAsync(CrearCliente(1, "La Esperanza", activo: false));

            var result = await _service.CreateAsync(new ClienteAsesor { Nombre = "La Esperanza" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal("La Esperanza", result.Data.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
            var guardado = await DbContext.ClientesAsesor.AsNoTracking().SingleAsync(c => c.Id == result.Data.Id);
            Assert.True(guardado.Activo);
        }

        [Fact]
        public async Task CreateAsync_ClienteInactivoConNombreDuplicado_EsValido()
        {
            await AddTestDataAsync(CrearCliente(1, "La Esperanza"));

            var result = await _service.CreateAsync(new ClienteAsesor { Nombre = "La Esperanza", Activo = false });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.Activo);
        }

        [Fact]
        public async Task CreateAsync_MismoNombreEnOtraLicencia_EsValido()
        {
            await AddTestDataAsync(CrearCliente(1, "La Esperanza", idLicencia: 2));

            var result = await _service.CreateAsync(new ClienteAsesor { Nombre = "La Esperanza" });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("La Esperanza", result.Data!.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
            using (TenantAccessor.BeginSystemScope("verificar clientes de ambas licencias"))
            {
                var enOtraLicencia = await DbContext.ClientesAsesor.AsNoTracking()
                    .Where(c => c.Nombre == "La Esperanza")
                    .Select(c => c.IdLicencia)
                    .ToListAsync();
                Assert.Contains(2, enOtraLicencia);
                Assert.Contains(1, enOtraLicencia);
            }
        }

        // ============================================================
        // Listado, resumen y aislamiento
        // ============================================================

        [Fact]
        public async Task ListarAsync_DevuelveResumenDeCamposDeLaLicenciaActual()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente B"));
            await AddTestDataAsync(CrearCliente(2, "Cliente A", activo: false));
            await AddTestDataAsync(CrearCliente(3, "Cliente Otra Licencia", idLicencia: 2));

            await AddTestDataAsync(CrearCampo(10, "Campo 2", idLicencia: 1, superficie: 5m, idClienteAsesor: 1));
            await AddTestDataAsync(CrearCampo(11, "Campo 1", idLicencia: 1, superficie: 10.5m, idClienteAsesor: 1));
            await AddTestDataAsync(CrearCampo(12, "Campo sin superficie", idLicencia: 1, superficie: null, idClienteAsesor: 1));
            await AddTestDataAsync(CrearCampo(13, "Campo de inactivo", idLicencia: 1, superficie: null, idClienteAsesor: 2));
            await AddTestDataAsync(CrearCampo(14, "Campo ajeno", idLicencia: 2, superficie: 99m, idClienteAsesor: 1));

            var result = await _service.ListarAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Count);
            Assert.Equal(new[] { "Cliente A", "Cliente B" }, result.Data.Select(c => c.Nombre).ToArray());

            var clienteB = result.Data.Single(c => c.Id == 1);
            Assert.Equal(3, clienteB.CantidadCampos);
            Assert.Equal(15.5m, clienteB.SuperficieTotalHectareas);
            Assert.Equal(new[] { "Campo 1", "Campo 2", "Campo sin superficie" }, clienteB.Campos.Select(c => c.Nombre).ToArray());

            var clienteA = result.Data.Single(c => c.Id == 2);
            Assert.Equal(1, clienteA.CantidadCampos);
            Assert.Null(clienteA.SuperficieTotalHectareas);
        }

        [Fact]
        public async Task ListarAsync_FiltraPorActivo()
        {
            await AddTestDataAsync(CrearCliente(1, "Activo", activo: true));
            await AddTestDataAsync(CrearCliente(2, "Inactivo", activo: false));

            var activos = await _service.ListarAsync(true);
            var inactivos = await _service.ListarAsync(false);

            Assert.True(activos.Success);
            Assert.Single(activos.Data!);
            Assert.Equal("Activo", activos.Data![0].Nombre);
            Assert.True(inactivos.Success);
            Assert.Single(inactivos.Data!);
            Assert.Equal("Inactivo", inactivos.Data![0].Nombre);
        }

        [Fact]
        public async Task ListarAsync_ConOtraLicencia_SoloDevuelveSusClientes()
        {
            await AddTestDataAsync(CrearCliente(1, "Propio", idLicencia: 1));
            await AddTestDataAsync(CrearCliente(2, "Ajeno", idLicencia: 2));

            TenantAccessor.Default = new AgroForm.Model.Tenancy.TenantScope(2, 2, 2, "otro", esSuperAdmin: false);

            var result = await _service.ListarAsync();

            Assert.True(result.Success);
            Assert.Single(result.Data!);
            Assert.Equal("Ajeno", result.Data![0].Nombre);
        }

        [Fact]
        public async Task ListarAsync_SinScopeActivo_NoDevuelveFilas()
        {
            await AddTestDataAsync(CrearCliente(1, "Propio", idLicencia: 1));

            TenantAccessor.Default = null;
            DbContext.ChangeTracker.Clear();

            var result = await _service.ListarAsync();

            Assert.True(result.Success);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task ObtenerAsync_DevuelveClienteConCampos()
        {
            await AddTestDataAsync(CrearCliente(1, "Propio"));
            await AddTestDataAsync(CrearCampo(10, "Campo", idLicencia: 1, superficie: 8m, idClienteAsesor: 1));

            var result = await _service.ObtenerAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Propio", result.Data!.Nombre);
            Assert.Equal(1, result.Data.CantidadCampos);
            Assert.Equal(8m, result.Data.SuperficieTotalHectareas);
            Assert.Equal("Campo", result.Data.Campos[0].Nombre);
        }

        [Fact]
        public async Task ObtenerAsync_InexistenteOOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCliente(1, "Ajeno", idLicencia: 2));

            var result = await _service.ObtenerAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        // ============================================================
        // Actualización
        // ============================================================

        [Fact]
        public async Task UpdateAsync_ActualizaYNoCambiaLicenciaNiAuditoria()
        {
            await AddTestDataAsync(CrearCliente(1, "Nombre viejo"));

            var result = await _service.UpdateAsync(new ClienteAsesor
            {
                Id = 1,
                IdLicencia = 2,
                Nombre = "  Nombre nuevo  ",
                Email = "  nuevo@campo.com ",
                Activo = true,
                RegistrationUser = "otro"
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Nombre nuevo", result.Data!.Nombre);
            Assert.Equal("nuevo@campo.com", result.Data.Email);

            DbContext.ChangeTracker.Clear();
            var entity = await DbContext.ClientesAsesor.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(1, entity.IdLicencia);
            Assert.Equal("testuser", entity.RegistrationUser);
            Assert.Equal("Nombre nuevo", entity.Nombre);
        }

        [Fact]
        public async Task UpdateAsync_EntidadNula_DevuelveValidationError()
        {
            var result = await _service.UpdateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_DatosInvalidos_DevuelveValidationError()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));

            var result = await _service.UpdateAsync(new ClienteAsesor
            {
                Id = 1,
                Nombre = "Cliente",
                Email = "invalido"
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_InexistenteOOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCliente(1, "Ajeno", idLicencia: 2));

            var result = await _service.UpdateAsync(new ClienteAsesor { Id = 1, Nombre = "Cambio" });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);

            DbContext.ChangeTracker.Clear();
            var ajeno = await DbContext.ClientesAsesor.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Ajeno", ajeno.Nombre);
        }

        [Fact]
        public async Task UpdateAsync_MismoNombrePropio_EsValido()
        {
            await AddTestDataAsync(CrearCliente(1, "La Esperanza"));

            var result = await _service.UpdateAsync(new ClienteAsesor
            {
                Id = 1,
                Nombre = "La Esperanza",
                Contacto = "Nuevo contacto",
                Activo = true
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Nuevo contacto", result.Data!.Contacto);
        }

        [Fact]
        public async Task UpdateAsync_NombreDeOtroClienteActivo_DevuelveValidationError()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente Uno"));
            await AddTestDataAsync(CrearCliente(2, "Cliente Dos"));

            var result = await _service.UpdateAsync(new ClienteAsesor
            {
                Id = 2,
                Nombre = "Cliente Uno",
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("activo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task UpdateAsync_ReactivarConNombreDuplicadoActivo_DevuelveValidationError()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente Uno", activo: true));
            await AddTestDataAsync(CrearCliente(2, "Cliente Uno", activo: false));

            var result = await _service.UpdateAsync(new ClienteAsesor
            {
                Id = 2,
                Nombre = "Cliente Uno",
                Activo = true
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Baja lógica
        // ============================================================

        [Fact]
        public async Task DeleteAsync_Activo_RealizaBajaLogica()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var entity = await DbContext.ClientesAsesor.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.False(entity.Activo);
        }

        [Fact]
        public async Task DeleteAsync_YaInactivo_EsIdempotente()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente", activo: false));

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            Assert.False((await DbContext.ClientesAsesor.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task DeleteAsync_InexistenteOOtraLicencia_DevuelveNotFoundYNoTocaLaFilaAjena()
        {
            await AddTestDataAsync(CrearCliente(1, "Ajeno", idLicencia: 2));

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var ajeno = await DbContext.ClientesAsesor.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.True(ajeno.Activo);
        }

        // ============================================================
        // Asignar y quitar campos
        // ============================================================

        [Fact]
        public async Task AsignarCampoAsync_CampoPropio_AsignaSinTocarOtrosDatos()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Uno", idLicencia: 1, superficie: 12m));

            var result = await _service.AsignarCampoAsync(1, 10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.CantidadCampos);
            Assert.Equal(12m, result.Data.SuperficieTotalHectareas);
            Assert.Equal("Campo Uno", result.Data.Campos[0].Nombre);

            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 10);
            Assert.Equal(1, campo.IdClienteAsesor);
            Assert.Equal("Campo Uno", campo.Nombre);
            Assert.Equal("Ubicación 10", campo.Ubicacion);
            Assert.Equal(12m, campo.SuperficieHectareas);
        }

        [Fact]
        public async Task AsignarCampoAsync_YaAsignadoAlMismoCliente_EsIdempotente()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Uno", idLicencia: 1, idClienteAsesor: 1));

            var result = await _service.AsignarCampoAsync(1, 10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.CantidadCampos);
        }

        [Fact]
        public async Task AsignarCampoAsync_ReasignaDentroDeLaMismaLicencia()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente Uno"));
            await AddTestDataAsync(CrearCliente(2, "Cliente Dos"));
            await AddTestDataAsync(CrearCampo(10, "Campo", idLicencia: 1, idClienteAsesor: 1));

            var result = await _service.AsignarCampoAsync(2, 10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Id);
            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 10);
            Assert.Equal(2, campo.IdClienteAsesor);
        }

        [Fact]
        public async Task AsignarCampoAsync_CampoDeOtraLicencia_DevuelveNotFoundYNoAsigna()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Ajeno", idLicencia: 2));

            var result = await _service.AsignarCampoAsync(1, 10);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 10);
            Assert.Null(campo.IdClienteAsesor);
        }

        [Fact]
        public async Task AsignarCampoAsync_ClienteDeOtraLicenciaONoEncontrado_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCliente(1, "Ajeno", idLicencia: 2));
            await AddTestDataAsync(CrearCampo(10, "Campo Propio", idLicencia: 1));

            var ajeno = await _service.AsignarCampoAsync(1, 10);
            var inexistente = await _service.AsignarCampoAsync(99, 10);

            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task AsignarCampoAsync_CampoInexistente_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));

            var result = await _service.AsignarCampoAsync(1, 999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 0)]
        [InlineData(-1, 1)]
        [InlineData(1, -1)]
        public async Task AsignarCampoAsync_IdsInvalidos_DevuelveValidationError(int idCliente, int idCampo)
        {
            var result = await _service.AsignarCampoAsync(idCliente, idCampo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task QuitarCampoAsync_CampoAsignado_DejaIdClienteAsesorNull()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Uno", idLicencia: 1, superficie: 12m, idClienteAsesor: 1));

            var result = await _service.QuitarCampoAsync(1, 10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0, result.Data!.CantidadCampos);
            Assert.Null(result.Data.SuperficieTotalHectareas);
            Assert.Empty(result.Data.Campos);

            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 10);
            Assert.Null(campo.IdClienteAsesor);
            Assert.Equal("Campo Uno", campo.Nombre);
            Assert.Equal("Ubicación 10", campo.Ubicacion);
            Assert.Equal(12m, campo.SuperficieHectareas);
        }

        [Fact]
        public async Task QuitarCampoAsync_CampoYaSinAsignar_EsIdempotente()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Uno", idLicencia: 1));

            var result = await _service.QuitarCampoAsync(1, 10);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0, result.Data!.CantidadCampos);
        }

        [Fact]
        public async Task QuitarCampoAsync_CampoDeOtroCliente_DevuelveValidationErrorYNoQuita()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente Uno"));
            await AddTestDataAsync(CrearCliente(2, "Cliente Dos"));
            await AddTestDataAsync(CrearCampo(10, "Campo", idLicencia: 1, idClienteAsesor: 1));

            var result = await _service.QuitarCampoAsync(2, 10);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, (await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 10)).IdClienteAsesor);
        }

        [Fact]
        public async Task QuitarCampoAsync_CampoDeOtraLicenciaOClienteInexistente_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCliente(1, "Cliente"));
            await AddTestDataAsync(CrearCampo(10, "Campo Ajeno", idLicencia: 2, idClienteAsesor: 1));

            var ajeno = await _service.QuitarCampoAsync(1, 10);
            var clienteInexistente = await _service.QuitarCampoAsync(99, 10);
            var campoInexistente = await _service.QuitarCampoAsync(1, 999);

            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(clienteInexistente.Success);
            Assert.Equal("NOT_FOUND", clienteInexistente.ErrorCode);
            Assert.False(campoInexistente.Success);
            Assert.Equal("NOT_FOUND", campoInexistente.ErrorCode);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 0)]
        [InlineData(-1, 1)]
        [InlineData(1, -1)]
        public async Task QuitarCampoAsync_IdsInvalidos_DevuelveValidationError(int idCliente, int idCampo)
        {
            var result = await _service.QuitarCampoAsync(idCliente, idCampo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerCamposDisponiblesAsync_DevuelveSoloCamposDeLaLicenciaOrdenados()
        {
            await AddTestDataAsync(CrearCampo(10, "Campo B", idLicencia: 1, superficie: 5m));
            await AddTestDataAsync(CrearCampo(11, "Campo A", idLicencia: 1, superficie: null));
            await AddTestDataAsync(CrearCampo(12, "Campo Ajeno", idLicencia: 2));

            var result = await _service.ObtenerCamposDisponiblesAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new[] { "Campo A", "Campo B" }, result.Data!.Select(c => c.Nombre).ToArray());
            Assert.Null(result.Data![0].SuperficieHectareas);
            Assert.Equal(5m, result.Data![1].SuperficieHectareas);
        }

        // ============================================================
        // Errores de base de datos
        // ============================================================

        [Fact]
        public async Task Metodos_CuandoFallaLaBase_DevuelvenErrorControlado()
        {
            DbContext.Dispose();

            var listar = await _service.ListarAsync();
            var obtener = await _service.ObtenerAsync(1);
            var campos = await _service.ObtenerCamposDisponiblesAsync();
            var asignar = await _service.AsignarCampoAsync(1, 1);
            var quitar = await _service.QuitarCampoAsync(1, 1);
            var crear = await _service.CreateAsync(new ClienteAsesor { Nombre = "Cliente" });
            var actualizar = await _service.UpdateAsync(new ClienteAsesor { Id = 1, Nombre = "Cliente" });
            var eliminar = await _service.DeleteAsync(1);

            Assert.Equal("DATABASE_ERROR", listar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", obtener.ErrorCode);
            Assert.Equal("DATABASE_ERROR", campos.ErrorCode);
            Assert.Equal("DATABASE_ERROR", asignar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", quitar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", crear.ErrorCode);
            Assert.Equal("DATABASE_ERROR", actualizar.ErrorCode);
            Assert.Equal("DATABASE_ERROR", eliminar.ErrorCode);
        }
    }
}
