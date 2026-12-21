using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Tests.Services
{
    public class WriteGuardUnchangedTests : ServiceTestBase
    {
        [Fact]
        public async Task GuardarEntidadGlobal_ConEntidadDeTenantTrackeadaUnchangedYSinScope_NoLanza()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Trackeado",
                Email = "trackeado@example.com",
                Activo = true,
                EmailConfirmed = true
            });

            DbContext.ChangeTracker.Clear();
            var usuario = await DbContext.Usuarios.FirstAsync(u => u.Id == 1);
            Assert.Equal(EntityState.Unchanged, DbContext.Entry(usuario).State);

            // Fuera de todo scope de licencia (fail-closed para entidades de tenant).
            TenantAccessor.Default = null;

            DbContext.EmailsEnviados.Add(new EmailEnviado
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                Tipo = TipoEmail.ActivacionCuenta,
                Destinatarios = "global@example.com",
                Asunto = "Global",
                CuerpoHtml = "<p>ok</p>",
                Estado = EstadoEmailEnviado.Omitido,
                Emisor = "RindeCampo"
            });

            await DbContext.SaveChangesAsync();

            Assert.Equal(1, await DbContext.EmailsEnviados.CountAsync());
            Assert.Equal(EntityState.Unchanged, DbContext.Entry(usuario).State);
        }
    }
}
