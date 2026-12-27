using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Model
{
    public class EnumClass
    {
        public enum Roles
        {
            Administrador,
            Operador,
            SuperAdmin,
            [Display(Name = "Productor")]
            Productor,
            [Display(Name = "Lectura")]
            Lectura,
            [Display(Name = "Contador")]
            Contador
        }

        public enum Monedas
        {
            Peso = 1,
            DolarOficial = 2
        }

        public enum EstadosCamapaña
        {
            Planificada,
            [Display(Name = "En Curso")]
            EnCurso,
            [Display(Name = "Finalizada")]
            Finalizada,
            [Display(Name = "Cancelada")]
            Cancelada
        }

        public enum TipoClima
        {
            Lluvia,
            Granizo
        }

        public enum OrigenRegistroClima
        {
            Manual = 0,
            Automatico = 1
        }

        public enum TipoNotificacion
        {
            LluviaAutomatica = 1,
            Suscripcion = 2,
            Alerta = 3,
            Captura = 4
        }

        public enum TipoActividadEnum
        {
            [Display(Name = "Analisis de suelo")]
            AnalisisSuelo = 1,
            Siembra = 2,
            Pulverizacion = 3,
            Fertilizado = 4,
            Riego = 5,
            Monitoreo = 6,
            Cosecha = 7,
            [Display(Name = "Otras Labores")]
            OtrasLabores = 8,
            [Display(Name = "Acopio")]
            Acopio = 9
        }

        public enum TipoCatalogoEnum
        {
            // Monitoreo
            Plaga = 10,
            Maleza = 11,
            Enfermedad = 12,

            // Fertilización y productos
            TipoFertilizante = 20,
            Nutriente = 21,
            ProductoAgroquimico = 22,

            // Actividades y operaciones
            MetodoSiembra = 30,
            MetodoRiego = 31,
            MetodoAplicacion = 32,

            // Infraestructura y personas
            Maquinaria = 40,
            FuenteAgua = 41,

            // Otros
            Laboratorio = 50,
            Otro = 99
        }

        public enum IdMonitoreoEnum
        {
            Plaga = 10,
            Maleza = 11,
            Enfermedad = 12,
            Otro = 99
        }
        public enum TipoPagoLicenciaEnum
        {
            Mantenimiento
        }

        public enum TipoLicenciaEnum
        {
            Basica,
            Premium
        }

        public enum TipoGastoEnum
        {
            Sueldo,
            Combustible,
            Mantenimiento,
            Impuestos,
            Otros,
            Insumos
        }

        public enum TipoAcopio
        {
            [Display(Name = "Silo Bolsa")]
            SiloBolsa = 1,
            [Display(Name = "Silo")]
            Silo = 2,
            [Display(Name = "Planta Externa")]
            PlantaExterna = 3,
            [Display(Name = "Otro")]
            Otro = 99
        }

        public enum EpocaSiembra
        {
            [Display(Name = "1ra")]
            primera,
            [Display(Name = "2da")]
            segunda,
            [Display(Name = "3ra")]
            tercera
        }
    }

    public static class EnumExtensions
    {
        public static string GetDisplayName(this Enum enumValue)
        {
            var field = enumValue.GetType().GetField(enumValue.ToString());
            var attribute = field?.GetCustomAttribute<DisplayAttribute>();
            return attribute?.Name ?? enumValue.ToString();
        }
    }
}
