using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class EmailAuditoriaServiceTests : ServiceTestBase
    {
        private readonly EmailAuditoriaService _service;

        private static IUserContext CrearUserContext(bool superAdmin)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            return userContext.Object;
        }

        public EmailAuditoriaServiceTests()
        {
            _service = new EmailAuditoriaService(
                GetService<IUnitOfWork>(),
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: true),
                TenantAccessor);
        }

        private static EmailEnviado CrearMail(string tipo, string estado, string destinatario, string asunto,
            DateTime fecha, string? referencia = null) => new()
        {
            Fecha = fecha,
            Tipo = tipo,
            Estado = estado,
            Destinatarios = destinatario,
            Asunto = asunto,
            CuerpoHtml = "<p>cuerpo</p>",
            Emisor = "RindeCampo",
            Referencia = referencia,
            Error = estado == EstadoEmailEnviado.Error ? "boom" : null
        };

        [Fact]
        public async Task RegistrarAsync_InsertaEnTablaGlobalSinScopeDeTenant()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var mail = CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                "juan@example.com", "Activá tu cuenta", ahora, "Licencia:1;Usuario:2");

            await _service.RegistrarAsync(mail);

            var guardado = await DbContext.EmailsEnviados.AsNoTracking().SingleAsync();
            Assert.Equal(TipoEmail.ActivacionCuenta, guardado.Tipo);
            Assert.Equal(EstadoEmailEnviado.Enviado, guardado.Estado);
            Assert.Equal("juan@example.com", guardado.Destinatarios);
            Assert.Equal("<p>cuerpo</p>", guardado.CuerpoHtml);
            Assert.Equal("RindeCampo", guardado.Emisor);
            Assert.Equal("Licencia:1;Usuario:2", guardado.Referencia);
        }

        [Fact]
        public async Task ListarAsync_FiltraYOrdenaSinIncluirCuerpo()
        {
            var baseFecha = new DateTime(2026, 12, 20, 10, 0, 0);
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                "uno@example.com", "Asunto uno", baseFecha, "Licencia:1"));
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Error,
                "dos@example.com", "Asunto dos", baseFecha.AddHours(1), "Licencia:2"));
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Omitido,
                "tres@example.com", "Asunto tres", baseFecha.AddDays(1), "Licencia:3"));

            var todos = await _service.ListarAsync(new EmailEnviadoFiltro());
            Assert.Equal(3, todos.Count);
            Assert.Equal("tres@example.com", todos[0].Destinatarios);

            var conError = await _service.ListarAsync(new EmailEnviadoFiltro { Estado = EstadoEmailEnviado.Error });
            Assert.Single(conError);
            Assert.Equal("dos@example.com", conError[0].Destinatarios);

            var porTexto = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "tres@" });
            Assert.Single(porTexto);

            var porRango = await _service.ListarAsync(new EmailEnviadoFiltro
            {
                Desde = baseFecha.Date,
                Hasta = baseFecha.Date
            });
            Assert.Equal(2, porRango.Count);
        }

        [Fact]
        public async Task ListarAsync_FiltraPorTipoYTextoEnAsuntoYReferencia()
        {
            var baseFecha = new DateTime(2026, 12, 20, 10, 0, 0);
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                "uno@example.com", "Activá tu cuenta", baseFecha, "Licencia:1"));
            await _service.RegistrarAsync(CrearMail("OtroTipo", EstadoEmailEnviado.Enviado,
                "dos@example.com", "Bienvenida", baseFecha.AddHours(1), "Licencia:2"));

            var porTipo = await _service.ListarAsync(new EmailEnviadoFiltro { Tipo = TipoEmail.ActivacionCuenta });
            Assert.Single(porTipo);
            Assert.Equal("uno@example.com", porTipo[0].Destinatarios);

            var porAsunto = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "Bienvenida" });
            Assert.Single(porAsunto);
            Assert.Equal("dos@example.com", porAsunto[0].Destinatarios);

            var porReferencia = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "Licencia:1" });
            Assert.Single(porReferencia);
            Assert.Equal("uno@example.com", porReferencia[0].Destinatarios);
        }

        [Fact]
        public async Task ListarAsync_Tope_LimitaCantidadYDevuelveLosMasRecientes()
        {
            var baseFecha = new DateTime(2026, 12, 20, 10, 0, 0);
            for (var i = 0; i < 4; i++)
            {
                await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                    $"mail{i}@example.com", $"Asunto {i}", baseFecha.AddMinutes(i), $"Licencia:{i}"));
            }

            var resultado = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = 2 });

            Assert.Equal(2, resultado.Count);
            Assert.Equal("mail3@example.com", resultado[0].Destinatarios);
            Assert.Equal("mail2@example.com", resultado[1].Destinatarios);
        }

        [Fact]
        public async Task ListarAsync_TopeMayorA5000_SeClampeaRealmenteA5000()
        {
            var baseFecha = new DateTime(2026, 12, 20, 10, 0, 0);
            var filas = Enumerable.Range(0, 5001).Select(i => CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Enviado,
                $"mail{i}@example.com",
                $"Asunto {i}",
                baseFecha.AddSeconds(i))).ToList();

            DbContext.EmailsEnviados.AddRange(filas);
            await DbContext.SaveChangesAsync();

            var resultado = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = 99999 });

            Assert.Equal(5000, resultado.Count);
            Assert.Equal("mail5000@example.com", resultado[0].Destinatarios);
        }

        [Fact]
        public async Task ListarAsync_HastaFechaMaxima_NoDesbordaYDevuelveResultados()
        {
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                "max@example.com", "Asunto", new DateTime(2026, 12, 20, 10, 0, 0)));

            var resultado = await _service.ListarAsync(new EmailEnviadoFiltro
            {
                Hasta = DateTime.MaxValue
            });

            var unico = Assert.Single(resultado);
            Assert.Equal("max@example.com", unico.Destinatarios);
        }

        [Fact]
        public async Task ObtenerAsync_DevuelveCuerpoCompleto()
        {
            await _service.RegistrarAsync(CrearMail(TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado,
                "juan@example.com", "Activá tu cuenta", TimeHelper.GetArgentinaTime()));
            var id = await DbContext.EmailsEnviados.Select(e => e.Id).SingleAsync();

            var mail = await _service.ObtenerAsync(id);

            Assert.NotNull(mail);
            Assert.Equal("<p>cuerpo</p>", mail!.CuerpoHtml);
        }

        [Fact]
        public async Task RegistrarAsync_AbreSystemScopeAcotadoAlGuardar()
        {
            var unitOfWork = new ScopeRecordingUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = new EmailAuditoriaService(
                unitOfWork,
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: false),
                TenantAccessor);

            await service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Omitido,
                "scope@example.com",
                "Asunto scope",
                TimeHelper.GetArgentinaTime()));

            Assert.True(unitOfWork.ScopeEsSistemaAlGuardar);
            Assert.Null(TenantAccessor.CurrentSystemScopeId);
        }

        [Fact]
        public async Task ListarAsync_NoSuperAdmin_DevuelveVacioYNoConsulta()
        {
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Enviado,
                "visible@example.com",
                "Asunto",
                TimeHelper.GetArgentinaTime()));

            var service = new EmailAuditoriaService(
                GetService<IUnitOfWork>(),
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: false),
                TenantAccessor);

            var resultado = await service.ListarAsync(new EmailEnviadoFiltro());

            Assert.Empty(resultado);
        }

        [Fact]
        public async Task ObtenerAsync_NoSuperAdmin_DevuelveNull()
        {
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Enviado,
                "privado@example.com",
                "Asunto",
                TimeHelper.GetArgentinaTime()));
            var id = await DbContext.EmailsEnviados.Select(e => e.Id).SingleAsync();

            var service = new EmailAuditoriaService(
                GetService<IUnitOfWork>(),
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: false),
                TenantAccessor);

            var mail = await service.ObtenerAsync(id);

            Assert.Null(mail);
        }

        [Fact]
        public async Task ListarAsync_SuperAdmin_AbreSystemScopeAcotadoAlConsultar()
        {
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Enviado,
                "scope-listar@example.com",
                "Asunto",
                TimeHelper.GetArgentinaTime()));

            var uow = new ScopeRecordingQueryUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = new EmailAuditoriaService(
                uow,
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: true),
                TenantAccessor);

            var resultado = await service.ListarAsync(new EmailEnviadoFiltro());

            Assert.True(uow.ScopeEsSistemaAlConsultar);
            Assert.Single(resultado);
            Assert.Null(TenantAccessor.CurrentSystemScopeId);
        }

        [Fact]
        public async Task ObtenerAsync_SuperAdmin_AbreSystemScopeAcotadoAlConsultar()
        {
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta,
                EstadoEmailEnviado.Enviado,
                "scope-obtener@example.com",
                "Asunto",
                TimeHelper.GetArgentinaTime()));
            var id = await DbContext.EmailsEnviados.Select(e => e.Id).SingleAsync();

            var uow = new ScopeRecordingQueryUnitOfWork(GetService<IUnitOfWork>(), TenantAccessor);
            var service = new EmailAuditoriaService(
                uow,
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: true),
                TenantAccessor);

            var mail = await service.ObtenerAsync(id);

            Assert.True(uow.ScopeEsSistemaAlConsultar);
            Assert.NotNull(mail);
            Assert.Null(TenantAccessor.CurrentSystemScopeId);
        }

        [Fact]
        public async Task ListarYObtener_NoSuperAdmin_NoAbrenSystemScopeNiConsultan()
        {
            var accessor = new Mock<ITenantScopeAccessor>();
            var uow = new EmailQueryFallaUnitOfWork(GetService<IUnitOfWork>());
            var service = new EmailAuditoriaService(
                uow,
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContext(superAdmin: false),
                accessor.Object);

            Assert.Empty(await service.ListarAsync(new EmailEnviadoFiltro()));
            Assert.Null(await service.ObtenerAsync(1));

            Assert.Equal(0, uow.ConsultasEmailEnviado);
            accessor.Verify(a => a.BeginSystemScope(It.IsAny<string>()), Times.Never);
            accessor.Verify(a => a.BeginScope(It.IsAny<ITenantScope>()), Times.Never);
        }

        private sealed class EmailQueryFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            public EmailQueryFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;
            public int ConsultasEmailEnviado { get; private set; }
            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(EmailEnviado))
                {
                    ConsultasEmailEnviado++;
                    throw new InvalidOperationException("No debía consultar EmailEnviado sin ser SuperAdmin.");
                }
                return _inner.Repository<T>();
            }
            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class ScopeRecordingQueryUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly ITenantScopeAccessor _accessor;

            public ScopeRecordingQueryUnitOfWork(IUnitOfWork inner, ITenantScopeAccessor accessor)
            {
                _inner = inner;
                _accessor = accessor;
            }

            public bool ScopeEsSistemaAlConsultar { get; private set; }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(EmailEnviado))
                    ScopeEsSistemaAlConsultar = _accessor.Current?.EsScopeSistema == true;

                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class ScopeRecordingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly ITenantScopeAccessor _accessor;

            public ScopeRecordingUnitOfWork(IUnitOfWork inner, ITenantScopeAccessor accessor)
            {
                _inner = inner;
                _accessor = accessor;
            }

            public bool ScopeEsSistemaAlGuardar { get; private set; }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
                => _inner.Repository<T>();

            public async Task<int> SaveAsync()
            {
                ScopeEsSistemaAlGuardar = _accessor.Current?.EsScopeSistema == true;
                return await _inner.SaveAsync();
            }
        }
    }
}
