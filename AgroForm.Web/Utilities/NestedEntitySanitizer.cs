using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AgroForm.Model;
using AgroForm.Model.Tenancy;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Limpia metadatos controlados por el servidor en entidades anidadas que
    /// llegan mapeadas desde un DTO (por ejemplo Lotes dentro de CampoVM o
    /// CampaniaVM). El write guard y la auditoría del AppDbContext siguen siendo
    /// la garantía principal; esta limpieza evita que un payload anidado fije
    /// identidad, IdLicencia o campos de auditoría antes de llegar al servicio.
    /// </summary>
    public static class NestedEntitySanitizer
    {
        public const int MaxDepth = 8;
        public const int MaxNodes = 500;

        public static void Sanitize(object? root)
        {
            if (root == null)
                return;

            var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var nodes = 0;
            SanitizarEntidad(root, visited, esRaiz: true, depth: 0, ref nodes);
        }

        private static void SanitizarEntidad(
            object entity,
            HashSet<object> visited,
            bool esRaiz,
            int depth,
            ref int nodes)
        {
            if (depth > MaxDepth)
                throw new InvalidOperationException(
                    $"El payload supera la profundidad máxima permitida ({MaxDepth}).");

            if (!visited.Add(entity))
                return;

            nodes++;
            if (nodes > MaxNodes)
                throw new InvalidOperationException(
                    $"El payload supera la cantidad máxima de entidades anidadas ({MaxNodes}).");

            if (!esRaiz)
            {
                LimpiarEntero(entity, nameof(EntityBase.Id));
                LimpiarEnteroNullable(entity, nameof(ITenantEntity.IdLicencia));
                LimpiarEntero(entity, nameof(IEntityBaseWithCampania.IdCampania));
                LimpiarFecha(entity, nameof(EntityBase.RegistrationDate));
                LimpiarTexto(entity, nameof(EntityBase.RegistrationUser));
                LimpiarFecha(entity, nameof(EntityBase.ModificationDate));
                LimpiarTexto(entity, nameof(EntityBase.ModificationUser));
            }

            foreach (var property in entity.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0)
                    continue;

                if (!EsNavegacionDeModelo(property.PropertyType))
                    continue;

                object? value;
                try
                {
                    value = property.GetValue(entity);
                }
                catch
                {
                    continue;
                }

                if (value == null)
                    continue;

                if (value is IEnumerable enumerable && value is not string)
                {
                    foreach (var item in enumerable)
                    {
                        if (item != null)
                            SanitizarEntidad(item, visited, esRaiz: false, depth + 1, ref nodes);
                    }
                }
                else
                {
                    SanitizarEntidad(value, visited, esRaiz: false, depth + 1, ref nodes);
                }
            }
        }

        private static bool EsNavegacionDeModelo(Type type)
        {
            if (type == typeof(string) || type.IsPrimitive || type.IsEnum || type == typeof(byte[]))
                return false;

            if (type.Namespace != null && type.Namespace.StartsWith("AgroForm.Model", StringComparison.Ordinal))
                return true;

            if (!type.IsGenericType)
                return false;

            var argumentos = type.GetGenericArguments();
            return argumentos.Length > 0
                && argumentos[0].Namespace != null
                && argumentos[0].Namespace.StartsWith("AgroForm.Model", StringComparison.Ordinal);
        }

        private static void LimpiarEntero(object entity, string propertyName)
        {
            var property = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property != null
                && property.CanWrite
                && property.PropertyType == typeof(int)
                && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(entity, 0);
            }
        }

        private static void LimpiarEnteroNullable(object entity, string propertyName)
        {
            var property = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property != null
                && property.CanWrite
                && property.PropertyType == typeof(int?)
                && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(entity, null);
            }
        }

        private static void LimpiarFecha(object entity, string propertyName)
        {
            var property = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property != null
                && property.CanWrite
                && property.PropertyType == typeof(DateTime?)
                && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(entity, null);
            }
        }

        private static void LimpiarTexto(object entity, string propertyName)
        {
            var property = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property != null
                && property.CanWrite
                && property.PropertyType == typeof(string)
                && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(entity, null);
            }
        }
    }
}
