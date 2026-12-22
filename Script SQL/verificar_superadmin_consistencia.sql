-- AgroForm - verificacion de consistencia SuperAdmin (solo lectura)
-- La fuente de verdad del rol privilegiado es Usuarios.Rol = 2 (Roles.SuperAdmin).
-- El flag historico Usuarios.SuperAdmin no debe habilitar privilegios por si solo.
--
-- Ejecutar con backup reciente y cuenta de solo lectura/administrativa segun corresponda.
-- Resultado esperado: 0 filas. Cualquier fila requiere revision manual antes de corregir
-- datos; no ejecutar UPDATE masivo sin backup y aprobacion (ver docs/seguridad/implementacion-2026-12-21.md).

SET NOCOUNT ON;

SELECT
    u.Id,
    u.Email,
    u.Rol,
    u.SuperAdmin,
    u.Activo,
    u.IdLicencia,
    CASE
        WHEN u.SuperAdmin = 1 AND u.Rol <> 2 THEN 'FlagSuperAdminConRolNoSuperAdmin'
        WHEN u.SuperAdmin = 0 AND u.Rol = 2 THEN 'RolSuperAdminSinFlag'
    END AS Inconsistencia
FROM dbo.Usuarios AS u
WHERE (u.SuperAdmin = 1 AND u.Rol <> 2)
   OR (u.SuperAdmin = 0 AND u.Rol = 2)
ORDER BY u.Id;

-- Remediacion manual sugerida (NO activa; ejecutar solo tras backup, revision y aprobacion):
-- La regla es alinear el flag con el rol (Rol es la fuente de verdad) o corregir el rol
-- si el usuario realmente debe ser SuperAdmin:
--
-- BEGIN TRAN;
-- UPDATE dbo.Usuarios
-- SET SuperAdmin = CASE WHEN Rol = 2 THEN 1 ELSE 0 END
-- WHERE (SuperAdmin = 1 AND Rol <> 2) OR (SuperAdmin = 0 AND Rol = 2);
-- SELECT @@ROWCOUNT AS FilasAlineadas;
-- COMMIT TRAN;
