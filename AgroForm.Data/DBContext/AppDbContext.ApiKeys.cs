using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Data.DBContext
{
    public partial class AppDbContext
    {
        // Se declara en un partial para no mezclar este cambio con el
        // AppDbContext principal. El filtro de tenant se aplica igual que al
        // resto de las entidades estrictas (ITenantEntity).
        public DbSet<ApiKeyLicencia> ApiKeysLicencia { get; set; } = null!;
    }
}
