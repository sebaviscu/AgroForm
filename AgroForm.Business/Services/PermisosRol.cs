using System;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Matriz de permisos por rol de AgroForm (Fase 2 - B2).
    ///
    /// | Rol           | Lectura | Operación | Administración | Exportación contable |
    /// |---------------|---------|-----------|----------------|----------------------|
    /// | SuperAdmin    | Sí      | Sí        | Sí (global)    | Sí                   |
    /// | Administrador | Sí      | Sí        | Sí (licencia)  | Sí                   |
    /// | Operador      | Sí      | Sí        | No             | No                   |
    /// | Productor     | Sí*     | No        | No             | No                   |
    /// | Lectura       | Sí*     | No        | No             | No                   |
    /// | Contador      | Sí      | No        | No             | Sí                   |
    ///
    /// * Productor y Lectura tienen lectura acotada: B3 agrega el filtro por
    ///   <c>ClienteAsesor</c> y B4 el portal autenticado del productor. Hasta
    ///   entonces no pueden escribir ni acceder a configuraciones administrativas.
    ///
    /// SuperAdmin conserva el bypass en <c>ValidarAutorizacion</c> (siempre pasa).
    /// Las escrituras genéricas de <c>BaseController</c> siguen siendo solo
    /// Administrador (<see cref="Administracion"/>).
    /// </summary>
    public static class PermisosRol
    {
        /// <summary>Roles habilitados para administrar la licencia (usuarios, configuración, catálogos).</summary>
        public static readonly Roles[] Administracion = { Roles.Administrador };

        /// <summary>Roles habilitados para la operación normal (escrituras operativas existentes).</summary>
        public static readonly Roles[] Operacion = { Roles.Administrador, Roles.Operador };

        /// <summary>Roles habilitados para lectura de datos de negocio (SuperAdmin pasa por bypass).</summary>
        public static readonly Roles[] Lectura =
        {
            Roles.Administrador,
            Roles.Operador,
            Roles.Productor,
            Roles.Lectura,
            Roles.Contador
        };

        /// <summary>
        /// Roles habilitados para la exportación contable. El controller de
        /// ExportContable aplica esta matriz; el Administrador conserva el
        /// acceso y el Contador obtiene lectura + exportación.
        /// </summary>
        public static readonly Roles[] ExportacionContable = { Roles.Administrador, Roles.Contador };

        /// <summary>Roles que un usuario de licencia puede asignar en la gestión de usuarios.</summary>
        public static readonly Roles[] AsignablesPorLicencia =
        {
            Roles.Administrador,
            Roles.Operador,
            Roles.Productor,
            Roles.Lectura,
            Roles.Contador
        };

        public static bool EsRolDefinido(Roles? rol)
            => rol.HasValue && Enum.IsDefined(typeof(Roles), rol.Value);

        public static bool EsRolAsignablePorLicencia(Roles rol)
            => EsRolDefinido(rol) && rol != Roles.SuperAdmin;

        /// <summary>Todos los roles válidos pueden leer; un rol ausente/inválido falla cerrado.</summary>
        public static bool PuedeLeer(Roles? rol)
            => EsRolDefinido(rol);

        /// <summary>Operación normal: Administrador, Operador y SuperAdmin.</summary>
        public static bool PuedeOperar(Roles? rol)
            => rol == Roles.SuperAdmin || (rol.HasValue && Array.IndexOf(Operacion, rol.Value) >= 0);

        /// <summary>Administración de licencia: Administrador y SuperAdmin.</summary>
        public static bool PuedeAdministrar(Roles? rol)
            => rol == Roles.SuperAdmin || rol == Roles.Administrador;

        /// <summary>Lectura + exportación contable: Administrador, Contador y SuperAdmin.</summary>
        public static bool PuedeExportarContable(Roles? rol)
            => rol == Roles.SuperAdmin
                || (rol.HasValue && Array.IndexOf(ExportacionContable, rol.Value) >= 0);

        /// <summary>Roles de solo lectura acotada (Productor/Lectura).</summary>
        public static bool EsSoloLectura(Roles? rol)
            => rol is Roles.Productor or Roles.Lectura;
    }
}
