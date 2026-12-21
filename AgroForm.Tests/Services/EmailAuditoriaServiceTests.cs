using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgroForm.Tests.Services
{
    public class EmailAuditoriaServiceTests : ServiceTestBase
    {
        private readonly EmailAuditoriaService _service;

        public EmailAuditoriaServiceTests()
        {
            _service = new EmailAuditoriaService(GetService<IUnitOfWork>(), NullLogger<EmailAuditoriaService>.Instance);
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
    }
}
