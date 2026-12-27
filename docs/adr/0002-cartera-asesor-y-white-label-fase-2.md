# ADR 0002 — Cartera de clientes del asesor y white label (Fase 2)

- **Fecha:** 26 de diciembre de 2026 (actualizado 27/12/2026)
- **Estado:** Aceptado e implementado para B1–B4 (branding visual, roles, alcance por cliente y portal autenticado). Branding por cliente (B5) queda opcional/pendiente.
- **Contexto:** la licencia es el tenant con RLS en SQL Server (`IdLicencia`). El plan Asesor/Empresa necesita gestionar varios clientes/productores y branding propio sin debilitar el aislamiento multi-licencia.

## Decisión

1. **Cartera dentro de la licencia Asesor/Empresa:** se incorpora `ClienteAsesor` como entidad `ITenantEntity` (`dbo.ClientesAsesor`) y `Campo.IdClienteAsesor` (opcional, `[NonUpdatable]` en la edición normal de Campo) para asignar campos a un cliente de la cartera.
2. **Aislamiento:** todas las operaciones de cartera usan los query filters y el write guard existentes; nunca se acepta `IdLicencia` ni `IdClienteAsesor` ajeno desde el cliente. La asignación de campo valida que cliente y campo pertenezcan a la licencia activa. Los endpoints genéricos heredados de `BaseController` en `ClienteAsesorController` se restringen a Administrador/Operador y los de lectura habilitados para Productor/Lectura solo devuelven el cliente propio.
3. **White label ampliado:** `MarcaAsesor` incorpora `ColorPrimario` y `ColorSecundario` (hex `#RGB`/`#RRGGBB` normalizados) y `TextoPie` (≤500, sin caracteres de control), manteniendo la regla de plan `PermiteMarcaAsesor` fail-closed. Los colores validados con contraste mínimo y el texto de pie se aplican en `PdfService`, `Portal/Ver`, `ReporteCompartido/Ver` y `Portal/MiPortal`, con fallback visual de RindeCampo. El branding por cliente y el branding de emails transaccionales quedan como incremento pendiente.
4. **Roles y alcance por cliente:** se incorporan `Productor`, `Lectura` y `Contador` en `Roles` y la matriz `PermisosRol` (Administrador/Operador conservan operación; Productor/Lectura solo lectura acotada; Contador lectura + exportación). `Usuarios.IdClienteAsesor` (nullable, con FK simple y compuesta por licencia) y el claim `"ClienteAsesor"` emitido en el login definen el alcance. `AlcanceClienteAsesor` filtra campos, lotes, campañas, reportes, cierre, cartera y portal; si falta cliente el resultado es fail-closed. Un filtro global `SoloLecturaAcotadaFilter` bloquea a Productor/Lectura en cualquier endpoint no marcado explícitamente con `[PermiteLecturaAcotada]` (portal del productor, reportes, lecturas de cartera y logout).
5. **Portal autenticado del productor:** endpoints `/Portal/MiPortal` y `/Portal/DescargarMiPortal/{idCampania}` solo para Productor/Lectura (y SuperAdmin con bypass de autorización), con rate limit, `no-store`, `noindex`, `nosniff`, branding del asesor y datos acotados por cliente. El cierre/PDF solo se expone si la campaña es exclusiva del cliente; en campañas compartidas se ocultan gastos/compras/cierre de nivel campaña y se muestran solo lotes/labores/ventas del cliente.

## Consecuencias

- La cartera es metadato de licencia y no crea sub-licencias ni tablas de visibilidad cross-license; el RLS sigue siendo por `IdLicencia`.
- Los tests de aislamiento (`Fase2CarteraIntegrationTests`, `Fase2CierreIntegrationTests`, `Fase2AlcanceClienteAsesorTests`, `Fase2PortalProductorTests`) cubren cliente/campo ajenos, RLS y portal.
- Antes de habilitar nuevos roles o branding por cliente se deben mantener el filtro por `ClienteAsesor`, la matriz server-side y las pruebas IDOR por endpoint.
