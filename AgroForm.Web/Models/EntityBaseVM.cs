using AgroForm.Model;
using AgroForm.Model.Configuracion;

namespace AgroForm.Web.Models
{
    public abstract class EntityBaseVM
    {
        public int Id { get; set; }
        [NonUpdatable]
        public DateTime? RegistrationDate { get; set; }
        [NonUpdatable]
        public string? RegistrationUser { get; set; }
        public DateTime? ModificationDate { get; set; }
        public string? ModificationUser { get; set; }
    }

    public abstract class EntityBaseWithLicenciaVM : EntityBaseVM
    {
        /// <summary>
        /// Solo informativo para la vista: el valor que envíe el cliente se
        /// descarta al mapear el DTO a la entidad. La licencia la asigna el
        /// servidor (claims + write guard de AppDbContext), nunca el payload.
        /// </summary>
        public int? IdLicencia { get; set; }
    }
}

