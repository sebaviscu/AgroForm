# ADR 0002 — Cartera de clientes del asesor y white label (Fase 2)

- **Fecha:** 26 de diciembre de 2026
- **Estado:** Aceptado para el MVP de Fase 2.
- **Contexto:** la licencia es el tenant con RLS en SQL Server (`IdLicencia`). El plan Asesor/Empresa necesita gestionar varios clientes/productores y branding propio sin debilitar el aislamiento multi-licencia.

## Decisión

1. **Cartera dentro de la licencia Asesor/Empresa:** se incorpora `ClienteAsesor` como entidad `ITenantEntity` (`dbo.ClientesAsesor`) y `Campo.IdClienteAsesor` (opcional, `[NonUpdatable]` en la edición normal de Campo) para asignar campos a un cliente de la cartera.
2. **Aislamiento:** todas las operaciones de cartera usan los query filters y el write guard existentes; nunca se acepta `IdLicencia` ni `IdClienteAsesor` ajeno desde el cliente. La asignación de campo valida que cliente y campo pertenezcan a la licencia activa. Los endpoints genéricos heredados de `BaseController` en `ClienteAsesorController` se restringen a Administrador.
3. **White label ampliado:** `MarcaAsesor` incorpora `ColorPrimario` y `ColorSecundario` (hex `#RGB`/`#RRGGBB` normalizados) y `TextoPie` (≤500, sin caracteres de control), manteniendo la regla de plan `PermiteMarcaAsesor` fail-closed. El MVP persiste y valida estos datos; aplicar colores/texto en `PdfService` y vistas de portal queda como incremento pendiente.
4. **Roles avanzados y portal autenticado del productor:** no se implementan en este incremento. Quedan pendientes para el cierre de Ola 6 (matriz de permisos `Productor`/`Lectura`/`Contador`, alcance por `ClienteAsesor`, acceso autenticado de solo lectura y branding por cliente). No se agregaron roles nuevos para no romper la autorización existente sin esa matriz y sus pruebas.

## Consecuencias

- La cartera es metadato de licencia y no crea sub-licencias ni tablas de visibilidad cross-license; el RLS sigue siendo por `IdLicencia`.
- Los tests de aislamiento (`Fase2CarteraIntegrationTests`, `Fase2ClienteAsesorTests`) cubren cliente/campo ajenos.
- Antes de habilitar roles nuevos se debe implementar el filtro por `ClienteAsesor` en servicios, reportes y portal, y pruebas IDOR por endpoint.
