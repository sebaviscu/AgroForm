using AgroForm.Business.Contracts;

namespace AgroForm.Web.Models
{
    public class PortalProductorVM
    {
        public List<PortalProductorCampaniaDto> Campanias { get; set; } = new();
        public int? IdCampaniaSeleccionada { get; set; }
        public int? IdCampoSeleccionado { get; set; }
        public PortalPublicoDto? Portal { get; set; }
    }
}
