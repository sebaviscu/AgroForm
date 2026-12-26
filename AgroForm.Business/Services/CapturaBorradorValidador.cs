using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public sealed class ResultadoValidacionBorrador
    {
        public bool Valido { get; init; }
        public BorradorCapturaDto Borrador { get; init; } = new();
        public string? Mensaje { get; init; }
    }

    /// <summary>
    /// Valida el borrador contra el esquema permitido y lo resuelve contra los
    /// catálogos reales de la licencia. Nunca confía en IDs provistos por la
    /// IA: los resuelve por nombre/ID verificado. Si falta algo o hay
    /// ambigüedad, devuelve una pregunta de aclaración y nunca queda válido.
    /// </summary>
    public static class CapturaBorradorValidador
    {
        public static ResultadoValidacionBorrador Validar(
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot)
        {
            borrador ??= new BorradorCapturaDto();
            snapshot ??= new CatalogoLicenciaSnapshot();

            var faltantes = new List<string>();
            var ambiguedades = new List<string>();
            PreservarMensajesExistentes(borrador, faltantes, ambiguedades);

            borrador.Faltantes = faltantes;
            borrador.Ambiguedades = ambiguedades;

            var tipoDeclarado = CapturaTextoHelper.Normalizar(borrador.Tipo);
            var tipoLabor = NormalizarTipoLabor(borrador.TipoLabor);
            var tipoGasto = NormalizarTipoGasto(borrador.TipoGasto);

            if (tipoLabor == "?" )
            {
                AgregarAmbiguedad(ambiguedades, $"No reconocimos el tipo de labor '{borrador.TipoLabor}'.");
                AgregarFaltante(faltantes, "tipo de labor");
                tipoLabor = null;
            }

            if (tipoGasto == "?")
            {
                AgregarAmbiguedad(ambiguedades, $"No reconocimos el tipo de gasto '{borrador.TipoGasto}'.");
                AgregarFaltante(faltantes, "tipo de gasto");
                tipoGasto = null;
            }

            if (tipoLabor != null && tipoGasto != null)
            {
                AgregarAmbiguedad(ambiguedades, "El mensaje menciona una labor y un gasto a la vez.");
                AgregarFaltante(faltantes, "tipo");
                return Finalizar(borrador, faltantes, ambiguedades, snapshot);
            }

            var esGasto = tipoDeclarado == "gasto"
                || (tipoDeclarado != "labor" && tipoGasto != null && tipoLabor == null);
            var esLabor = !esGasto && (tipoDeclarado == "labor" || tipoLabor != null);

            if (!esGasto && !esLabor)
            {
                AgregarFaltante(faltantes, "tipo de labor o gasto");
                return Finalizar(borrador, faltantes, ambiguedades, snapshot);
            }

            if (esGasto)
            {
                borrador.Tipo = "Gasto";
                borrador.TipoLabor = null;
                ValidarGasto(borrador, tipoGasto, faltantes, ambiguedades);
            }
            else
            {
                borrador.Tipo = "Labor";
                borrador.TipoGasto = null;
                ValidarLabor(borrador, tipoLabor, snapshot, faltantes, ambiguedades);
            }

            return Finalizar(borrador, faltantes, ambiguedades, snapshot);
        }

        private static ResultadoValidacionBorrador Finalizar(
            BorradorCapturaDto borrador,
            List<string> faltantes,
            List<string> ambiguedades,
            CatalogoLicenciaSnapshot snapshot)
        {
            borrador.Faltantes = faltantes;
            borrador.Ambiguedades = ambiguedades;

            var valido = faltantes.Count == 0 && ambiguedades.Count == 0;
            if (!valido)
            {
                borrador.PreguntaAclaracion = ConstruirMensajeAclaracion(faltantes, ambiguedades);
                borrador.Resumen = null;
                return new ResultadoValidacionBorrador
                {
                    Valido = false,
                    Borrador = borrador,
                    Mensaje = borrador.PreguntaAclaracion
                };
            }

            borrador.PreguntaAclaracion = null;
            borrador.Resumen = ConstruirResumen(borrador, snapshot);
            return new ResultadoValidacionBorrador
            {
                Valido = true,
                Borrador = borrador
            };
        }

        private static void ValidarGasto(
            BorradorCapturaDto borrador,
            string? tipoGasto,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            borrador.TipoGasto = tipoGasto;
            if (tipoGasto == null)
                AgregarFaltante(faltantes, "tipo de gasto");

            if (borrador.Costo == null || borrador.Costo.Value <= 0)
            {
                AgregarFaltante(faltantes, "costo");
                if (borrador.Costo.HasValue && borrador.Costo.Value < 0)
                    AgregarAmbiguedad(ambiguedades, "El costo debe ser mayor a cero.");
            }

            NormalizarFecha(borrador, faltantes, ambiguedades);
            borrador.Observacion = CapturaTextoHelper.Truncar(
                string.IsNullOrWhiteSpace(borrador.Observacion) ? "Gasto capturado" : borrador.Observacion.Trim(),
                500);
        }

        private static void ValidarLabor(
            BorradorCapturaDto borrador,
            string? tipoLabor,
            CatalogoLicenciaSnapshot snapshot,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            borrador.TipoLabor = tipoLabor;
            if (tipoLabor == null)
                AgregarFaltante(faltantes, "tipo de labor");

            var lote = ResolverLote(borrador, snapshot, faltantes, ambiguedades);

            NormalizarFecha(borrador, faltantes, ambiguedades);

            borrador.IdProductoAgroquimico = null;
            borrador.IdNutriente = null;
            borrador.IdUnidadDosis = null;
            borrador.IdUnidadVolumen = null;
            borrador.IdUnidadCantidad = null;
            borrador.IdUnidadSuperficie = null;
            borrador.IdUnidadDensidad = null;
            borrador.IdCicloCultivo = null;

            if (tipoLabor == "Pulverizacion")
            {
                var producto = ResolverCatalogoPorNombre(
                    borrador.Producto,
                    borrador.IdProducto,
                    snapshot.ProductosAgroquimicos,
                    snapshot,
                    faltantes,
                    ambiguedades,
                    "producto");
                if (producto != null)
                {
                    borrador.IdProducto = producto.Id;
                    borrador.IdProductoAgroquimico = producto.Id;
                    borrador.Producto = producto.Nombre;
                }
                else
                {
                    borrador.IdProducto = null;
                }

                if (!borrador.Dosis.HasValue || borrador.Dosis.Value <= 0)
                    AgregarFaltante(faltantes, "dosis");

                ResolverUnidadesLabor(borrador, snapshot, CategoriaUnidad.VolumenPorSuperficie,
                    CategoriaUnidad.Volumen, ambiguedades);
            }
            else if (tipoLabor == "Fertilizacion")
            {
                var producto = ResolverCatalogoPorNombre(
                    borrador.Producto,
                    borrador.IdProducto,
                    snapshot.Nutrientes,
                    snapshot,
                    faltantes,
                    ambiguedades,
                    "producto");
                if (producto != null)
                {
                    borrador.IdProducto = producto.Id;
                    borrador.IdNutriente = producto.Id;
                    borrador.Producto = producto.Nombre;
                }
                else
                {
                    borrador.IdProducto = null;
                }

                if (!borrador.Dosis.HasValue || borrador.Dosis.Value <= 0)
                    AgregarFaltante(faltantes, "dosis");

                ResolverUnidadesLabor(borrador, snapshot, CategoriaUnidad.PesoPorSuperficie,
                    CategoriaUnidad.Peso, ambiguedades);
            }
            else if (tipoLabor == "Siembra")
            {
                ResolverCultivo(borrador, snapshot, faltantes, ambiguedades, requerido: true);
                ResolverUnidadesSiembra(borrador, snapshot, ambiguedades);
            }
            else if (tipoLabor == "OtrasLabores")
            {
                if (string.IsNullOrWhiteSpace(borrador.Observacion))
                    AgregarFaltante(faltantes, "descripción");
            }

            // Resolver ciclo de cultivo según lote y tipo de labor.
            if (lote != null)
            {
                var ciclos = snapshot.CiclosActivos.Where(c => c.IdLote == lote.Id).ToList();
                if (tipoLabor == "Siembra")
                {
                    if (ciclos.Count == 1)
                    {
                        borrador.IdCicloCultivo = ciclos[0].Id;
                    }
                    else if (borrador.IdCicloCultivo.HasValue
                             && ciclos.All(c => c.Id != borrador.IdCicloCultivo.Value))
                    {
                        borrador.IdCicloCultivo = null;
                    }
                    else if (ciclos.Count > 1 && !borrador.IdCicloCultivo.HasValue)
                    {
                        AgregarAmbiguedad(ambiguedades, "Hay más de un ciclo activo para el lote; indicá cuál.");
                        AgregarFaltante(faltantes, "ciclo");
                    }
                }
                else if (tipoLabor != null)
                {
                    if (ciclos.Count == 1)
                    {
                        borrador.IdCicloCultivo = ciclos[0].Id;
                    }
                    else if (ciclos.Count == 0)
                    {
                        AgregarFaltante(faltantes, "ciclo de cultivo activo");
                        AgregarAmbiguedad(ambiguedades,
                            $"No hay un ciclo de cultivo activo para el lote '{lote.Nombre}'; cargá una siembra primero.");
                    }
                    else
                    {
                        var elegido = borrador.IdCicloCultivo.HasValue
                            ? ciclos.FirstOrDefault(c => c.Id == borrador.IdCicloCultivo.Value)
                            : null;
                        if (elegido == null)
                        {
                            AgregarAmbiguedad(ambiguedades, "Hay más de un ciclo activo para el lote; indicá cuál.");
                            AgregarFaltante(faltantes, "ciclo");
                        }
                    }
                }
            }

            // Producto de stock opcional para pulverización/fertilización.
            if (tipoLabor is "Pulverizacion" or "Fertilizacion")
                ResolverStock(borrador, lote, snapshot, faltantes, ambiguedades);

            borrador.Observacion = CapturaTextoHelper.Truncar(borrador.Observacion, 500);
        }

        private static Lote? ResolverLote(
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            var token = CapturaTextoHelper.Normalizar(borrador.Lote);
            if (!string.IsNullOrWhiteSpace(token))
            {
                var tokenSinPrefijo = CapturaTextoHelper.QuitarPrefijoLote(token);
                var coincidencias = snapshot.Lotes
                    .Where(l =>
                    {
                        var nombre = CapturaTextoHelper.Normalizar(l.Nombre);
                        return nombre == token
                            || CapturaTextoHelper.QuitarPrefijoLote(nombre) == tokenSinPrefijo;
                    })
                    .ToList();

                if (coincidencias.Count == 1)
                {
                    borrador.IdLote = coincidencias[0].Id;
                    borrador.Lote = coincidencias[0].Nombre;
                    return coincidencias[0];
                }

                if (coincidencias.Count > 1)
                {
                    AgregarAmbiguedad(ambiguedades, $"Hay más de un lote que coincide con '{borrador.Lote}'.");
                    AgregarFaltante(faltantes, "lote");
                    borrador.IdLote = null;
                    return null;
                }

                AgregarAmbiguedad(ambiguedades, $"No encontramos el lote '{borrador.Lote}' en la campaña activa.");
                AgregarFaltante(faltantes, "lote");
                borrador.IdLote = null;
                return null;
            }

            if (borrador.IdLote.HasValue)
            {
                var porId = snapshot.Lotes.FirstOrDefault(l => l.Id == borrador.IdLote.Value);
                if (porId != null)
                {
                    borrador.Lote = porId.Nombre;
                    return porId;
                }
                AgregarAmbiguedad(ambiguedades, "El lote indicado no pertenece a la campaña activa.");
                AgregarFaltante(faltantes, "lote");
                borrador.IdLote = null;
                return null;
            }

            AgregarFaltante(faltantes, "lote");
            return null;
        }

        private static Cultivo? ResolverCultivo(
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot,
            List<string> faltantes,
            List<string> ambiguedades,
            bool requerido)
        {
            var token = CapturaTextoHelper.Normalizar(borrador.Cultivo);
            if (!string.IsNullOrWhiteSpace(token))
            {
                var coincidencias = snapshot.Cultivos
                    .Where(c => CapturaTextoHelper.Normalizar(c.Nombre) == token)
                    .ToList();

                if (coincidencias.Count == 1)
                {
                    borrador.IdCultivo = coincidencias[0].Id;
                    borrador.Cultivo = coincidencias[0].Nombre;
                    return coincidencias[0];
                }

                if (coincidencias.Count > 1)
                {
                    AgregarAmbiguedad(ambiguedades, $"Hay más de un cultivo que coincide con '{borrador.Cultivo}'.");
                    if (requerido)
                        AgregarFaltante(faltantes, "cultivo");
                    borrador.IdCultivo = null;
                    return null;
                }

                AgregarAmbiguedad(ambiguedades, $"No encontramos el cultivo '{borrador.Cultivo}'.");
                if (requerido)
                    AgregarFaltante(faltantes, "cultivo");
                borrador.IdCultivo = null;
                return null;
            }

            if (borrador.IdCultivo.HasValue)
            {
                var porId = snapshot.Cultivos.FirstOrDefault(c => c.Id == borrador.IdCultivo.Value);
                if (porId != null)
                {
                    borrador.Cultivo = porId.Nombre;
                    return porId;
                }
            }

            if (requerido)
                AgregarFaltante(faltantes, "cultivo");

            borrador.IdCultivo = null;
            return null;
        }

        private static Catalogo? ResolverCatalogoPorNombre(
            string? nombre,
            int? idCandidato,
            List<Catalogo> catalogo,
            CatalogoLicenciaSnapshot snapshot,
            List<string> faltantes,
            List<string> ambiguedades,
            string campoFaltante)
        {
            var token = CapturaTextoHelper.Normalizar(nombre);
            if (!string.IsNullOrWhiteSpace(token))
            {
                var exactos = catalogo
                    .Where(c => CapturaTextoHelper.Normalizar(c.Nombre) == token)
                    .ToList();
                if (exactos.Count == 1)
                    return exactos[0];
                if (exactos.Count > 1)
                {
                    AgregarAmbiguedad(ambiguedades, $"Hay más de un producto que coincide con '{nombre}'.");
                    AgregarFaltante(faltantes, campoFaltante);
                    return null;
                }

                var parciales = catalogo
                    .Where(c =>
                    {
                        var n = CapturaTextoHelper.Normalizar(c.Nombre);
                        return n.Contains(token, StringComparison.Ordinal)
                            || token.Contains(n, StringComparison.Ordinal);
                    })
                    .ToList();
                if (parciales.Count == 1)
                    return parciales[0];
                if (parciales.Count > 1)
                {
                    AgregarAmbiguedad(ambiguedades, $"Hay más de un producto que coincide con '{nombre}'.");
                    AgregarFaltante(faltantes, campoFaltante);
                    return null;
                }

                // Producto de stock vinculado a un catálogo de la licencia.
                var stock = snapshot.ProductosStock
                    .FirstOrDefault(p => CapturaTextoHelper.Normalizar(p.Nombre) == token && p.IdCatalogo.HasValue);
                if (stock != null)
                {
                    var porCatalogo = catalogo.FirstOrDefault(c => c.Id == stock.IdCatalogo!.Value);
                    if (porCatalogo != null)
                        return porCatalogo;
                }

                AgregarAmbiguedad(ambiguedades, $"No encontramos el producto '{nombre}' en los catálogos de la licencia.");
                AgregarFaltante(faltantes, campoFaltante);
                return null;
            }

            if (idCandidato.HasValue)
            {
                var porId = catalogo.FirstOrDefault(c => c.Id == idCandidato.Value);
                if (porId != null)
                    return porId;
            }

            AgregarFaltante(faltantes, campoFaltante);
            return null;
        }

        private static void ResolverUnidadesLabor(
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot,
            CategoriaUnidad categoriaDosis,
            CategoriaUnidad categoriaCantidad,
            List<string> ambiguedades)
        {
            UnidadMedida? unidadToken = null;
            if (!string.IsNullOrWhiteSpace(borrador.Unidad))
            {
                unidadToken = ResolverUnidad(borrador.Unidad, snapshot, categoriaDosis);
                if (unidadToken == null)
                    AgregarAmbiguedad(ambiguedades, $"No reconocimos la unidad '{borrador.Unidad}'.");
            }

            var unidadDosis = unidadToken ?? snapshot.Unidades
                .Where(u => u.Categoria == categoriaDosis)
                .OrderBy(u => u.Id)
                .FirstOrDefault();

            if (borrador.Dosis.HasValue && unidadDosis != null)
                borrador.IdUnidadDosis = unidadDosis.Id;

            if (borrador.Cantidad.HasValue)
            {
                var unidadCantidad = unidadToken != null && unidadToken.Categoria == categoriaCantidad
                    ? unidadToken
                    : snapshot.Unidades
                        .Where(u => u.Categoria == categoriaCantidad)
                        .OrderBy(u => u.Id)
                        .FirstOrDefault();
                borrador.IdUnidadCantidad = unidadCantidad?.Id;
            }

            if (borrador.Volumen.HasValue)
            {
                var unidadVolumen = unidadToken ?? snapshot.Unidades
                    .Where(u => u.Categoria == CategoriaUnidad.VolumenPorSuperficie)
                    .OrderBy(u => u.Id)
                    .FirstOrDefault();
                borrador.IdUnidadVolumen = unidadVolumen?.Id;
            }

            if (unidadToken != null)
                borrador.Unidad = unidadToken.Sigla;
        }

        private static void ResolverUnidadesSiembra(
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot,
            List<string> ambiguedades)
        {
            UnidadMedida? unidadToken = null;
            if (!string.IsNullOrWhiteSpace(borrador.Unidad))
            {
                unidadToken = ResolverUnidad(borrador.Unidad, snapshot, CategoriaUnidad.PesoPorSuperficie);
                if (unidadToken == null)
                    AgregarAmbiguedad(ambiguedades, $"No reconocimos la unidad '{borrador.Unidad}'.");
            }

            if (borrador.Densidad.HasValue)
            {
                var unidadDensidad = unidadToken != null
                    && unidadToken.Categoria == CategoriaUnidad.PesoPorSuperficie
                        ? unidadToken
                        : snapshot.Unidades
                            .Where(u => u.Categoria == CategoriaUnidad.PesoPorSuperficie)
                            .OrderBy(u => u.Id)
                            .FirstOrDefault();
                borrador.IdUnidadDensidad = unidadDensidad?.Id;
            }

            if (borrador.Superficie.HasValue)
            {
                var unidadSuperficie = unidadToken != null && unidadToken.Categoria == CategoriaUnidad.Superficie
                    ? unidadToken
                    : snapshot.Unidades
                        .Where(u => u.Categoria == CategoriaUnidad.Superficie)
                        .OrderBy(u => u.Id)
                        .FirstOrDefault();
                borrador.IdUnidadSuperficie = unidadSuperficie?.Id;
            }

            if (borrador.Cantidad.HasValue)
            {
                var unidadCantidad = unidadToken != null && unidadToken.Categoria == CategoriaUnidad.Peso
                    ? unidadToken
                    : snapshot.Unidades
                        .Where(u => u.Categoria == CategoriaUnidad.Peso)
                        .OrderBy(u => u.Id)
                        .FirstOrDefault();
                borrador.IdUnidadCantidad = unidadCantidad?.Id;
            }

            if (unidadToken != null)
                borrador.Unidad = unidadToken.Sigla;
        }

        private static UnidadMedida? ResolverUnidad(
            string? token,
            CatalogoLicenciaSnapshot snapshot,
            CategoriaUnidad? preferida)
        {
            var normalizado = CapturaTextoHelper.Normalizar(token).Replace(" ", string.Empty);
            if (!string.IsNullOrWhiteSpace(normalizado))
            {
                var exacta = snapshot.Unidades.FirstOrDefault(u =>
                    CapturaTextoHelper.Normalizar(u.Sigla).Replace(" ", string.Empty) == normalizado
                    || CapturaTextoHelper.Normalizar(u.Nombre).Replace(" ", string.Empty) == normalizado);
                if (exacta != null)
                    return exacta;

                var categoria = CategoriaPorTokenUnidad(normalizado);
                if (!categoria.HasValue)
                    return null;

                return snapshot.Unidades
                    .Where(u => u.Categoria == categoria.Value)
                    .OrderBy(u => u.Id)
                    .FirstOrDefault();
            }

            if (preferida.HasValue)
            {
                return snapshot.Unidades
                    .Where(u => u.Categoria == preferida.Value)
                    .OrderBy(u => u.Id)
                    .FirstOrDefault();
            }

            return null;
        }

        private static CategoriaUnidad? CategoriaPorTokenUnidad(string token)
        {
            var porArea = token.Contains("/ha", StringComparison.Ordinal);
            if (token.StartsWith("l/", StringComparison.Ordinal)
                || token.StartsWith("lt", StringComparison.Ordinal)
                || token.StartsWith("litro", StringComparison.Ordinal)
                || token.StartsWith("ml", StringComparison.Ordinal)
                || token.StartsWith("cc", StringComparison.Ordinal))
            {
                return porArea ? CategoriaUnidad.VolumenPorSuperficie : CategoriaUnidad.Volumen;
            }

            if (token.StartsWith("kg", StringComparison.Ordinal)
                || token.StartsWith("kilo", StringComparison.Ordinal)
                || token.StartsWith("g/", StringComparison.Ordinal)
                || token == "g")
            {
                return porArea ? CategoriaUnidad.PesoPorSuperficie : CategoriaUnidad.Peso;
            }

            if (token.StartsWith("ha", StringComparison.Ordinal)
                || token.StartsWith("hectarea", StringComparison.Ordinal))
            {
                return CategoriaUnidad.Superficie;
            }

            return null;
        }

        private static void ResolverStock(
            BorradorCapturaDto borrador,
            Lote? lote,
            CatalogoLicenciaSnapshot snapshot,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            if (borrador.IdProductoStock.HasValue)
            {
                var producto = snapshot.ProductosStock.FirstOrDefault(p => p.Id == borrador.IdProductoStock.Value);
                if (producto == null)
                {
                    AgregarAmbiguedad(ambiguedades, "El producto de stock indicado no existe en la licencia.");
                    AgregarFaltante(faltantes, "producto de stock");
                    borrador.IdProductoStock = null;
                }
                else
                {
                    borrador.IdProductoStock = producto.Id;
                }
            }
            else if (!string.IsNullOrWhiteSpace(borrador.Producto))
            {
                var token = CapturaTextoHelper.Normalizar(borrador.Producto);
                var coincidencias = snapshot.ProductosStock
                    .Where(p => CapturaTextoHelper.Normalizar(p.Nombre) == token)
                    .ToList();
                if (coincidencias.Count == 1)
                    borrador.IdProductoStock = coincidencias[0].Id;
            }

            if (!borrador.IdProductoStock.HasValue)
            {
                borrador.CantidadProductoStock = null;
                borrador.IdDepositoStock = null;
                return;
            }

            if (!borrador.CantidadProductoStock.HasValue || borrador.CantidadProductoStock.Value <= 0)
            {
                decimal? calculada = null;
                if (lote != null
                    && lote.SuperficieHectareas.HasValue
                    && lote.SuperficieHectareas.Value > 0
                    && borrador.Dosis.HasValue
                    && borrador.Dosis.Value > 0)
                {
                    var unidadDosis = borrador.IdUnidadDosis.HasValue
                        ? snapshot.Unidades.FirstOrDefault(u => u.Id == borrador.IdUnidadDosis.Value)
                        : null;
                    var esPorArea = unidadDosis != null
                        && (unidadDosis.Categoria == CategoriaUnidad.VolumenPorSuperficie
                            || unidadDosis.Categoria == CategoriaUnidad.PesoPorSuperficie);
                    if (esPorArea)
                        calculada = Math.Round(borrador.Dosis.Value * lote.SuperficieHectareas.Value, 4);
                }

                if (calculada.HasValue && calculada.Value > 0)
                    borrador.CantidadProductoStock = calculada;
                else
                    AgregarFaltante(faltantes, "cantidad de stock");
            }

            if (borrador.IdDepositoStock.HasValue)
            {
                var deposito = snapshot.Depositos.FirstOrDefault(d => d.Id == borrador.IdDepositoStock.Value);
                if (deposito == null)
                {
                    AgregarAmbiguedad(ambiguedades, "El depósito indicado no existe en la licencia.");
                    AgregarFaltante(faltantes, "depósito");
                    borrador.IdDepositoStock = null;
                }
            }

            if (!borrador.IdDepositoStock.HasValue)
            {
                var predeterminado = snapshot.Depositos.FirstOrDefault(d => d.EsPredeterminado)
                    ?? snapshot.Depositos.OrderBy(d => d.Id).FirstOrDefault();
                if (predeterminado != null)
                    borrador.IdDepositoStock = predeterminado.Id;
            }
        }

        private static void NormalizarFecha(
            BorradorCapturaDto borrador,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            if (!borrador.Fecha.HasValue)
            {
                borrador.Fecha = ahora.Date;
                return;
            }

            var fecha = borrador.Fecha.Value;
            if (fecha.Year < 2000 || fecha.Date > ahora.Date.AddDays(1))
            {
                AgregarAmbiguedad(ambiguedades, "La fecha indicada no parece válida.");
                AgregarFaltante(faltantes, "fecha");
                return;
            }

            borrador.Fecha = fecha.Date;
        }

        private static void PreservarMensajesExistentes(
            BorradorCapturaDto borrador,
            List<string> faltantes,
            List<string> ambiguedades)
        {
            if (borrador.Faltantes != null)
            {
                foreach (var item in borrador.Faltantes)
                    AgregarFaltante(faltantes, item);
            }

            if (borrador.Ambiguedades != null)
            {
                foreach (var item in borrador.Ambiguedades)
                    AgregarAmbiguedad(ambiguedades, item);
            }
        }

        private static void AgregarFaltante(List<string> lista, string? mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return;
            var limpio = mensaje.Trim();
            if (!lista.Contains(limpio, StringComparer.OrdinalIgnoreCase))
                lista.Add(limpio);
        }

        private static void AgregarAmbiguedad(List<string> lista, string? mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
                return;
            var limpio = mensaje.Trim();
            if (!lista.Contains(limpio, StringComparer.OrdinalIgnoreCase))
                lista.Add(limpio);
        }

        private static string? NormalizarTipoLabor(string? valor)
        {
            var n = CapturaTextoHelper.Normalizar(valor);
            if (string.IsNullOrWhiteSpace(n))
                return null;
            return n switch
            {
                "pulverizacion" or "pulverizado" or "pulverizar" => "Pulverizacion",
                "fertilizacion" or "fertilizado" or "fertilizar" => "Fertilizacion",
                "siembra" or "sembrado" or "sembrar" => "Siembra",
                "otraslabores" or "otras labores" or "otralabor" or "otra labor" => "OtrasLabores",
                _ => "?"
            };
        }

        private static string? NormalizarTipoGasto(string? valor)
        {
            var n = CapturaTextoHelper.Normalizar(valor);
            if (string.IsNullOrWhiteSpace(n))
                return null;
            return n switch
            {
                "sueldo" or "sueldos" => "Sueldo",
                "combustible" or "combustibles" => "Combustible",
                "mantenimiento" => "Mantenimiento",
                "impuesto" or "impuestos" => "Impuestos",
                "otros" or "otro" => "Otros",
                "insumo" or "insumos" => "Insumos",
                _ => "?"
            };
        }

        private static string ConstruirMensajeAclaracion(List<string> faltantes, List<string> ambiguedades)
        {
            var partes = new List<string>();
            if (faltantes.Count > 0)
                partes.Add("Necesito que me indiques: " + string.Join(", ", faltantes) + ".");
            partes.AddRange(ambiguedades);
            var mensaje = string.Join(" ", partes);
            return CapturaTextoHelper.Truncar(mensaje, 500) ?? string.Empty;
        }

        private static string ConstruirResumen(BorradorCapturaDto borrador, CatalogoLicenciaSnapshot snapshot)
        {
            var fecha = (borrador.Fecha ?? TimeHelper.GetArgentinaTime()).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            if (borrador.Tipo == "Gasto")
            {
                var monto = borrador.Costo.GetValueOrDefault().ToString("0.##", CultureInfo.InvariantCulture);
                var moneda = borrador.EsDolar ? "USD" : "ARS";
                return $"Gasto: {borrador.TipoGasto}, {monto} {moneda}, fecha {fecha}.";
            }

            var lote = borrador.Lote ?? "lote sin definir";
            switch (borrador.TipoLabor)
            {
                case "Pulverizacion":
                    return $"Pulverización en {lote}: {borrador.Producto}, dosis {FormatCantidad(borrador.Dosis)} {borrador.Unidad}, fecha {fecha}.";
                case "Fertilizacion":
                    return $"Fertilización en {lote}: {borrador.Producto}, dosis {FormatCantidad(borrador.Dosis)} {borrador.Unidad}, fecha {fecha}.";
                case "Siembra":
                    return $"Siembra en {lote}: {borrador.Cultivo}, fecha {fecha}.";
                default:
                    var detalle = string.IsNullOrWhiteSpace(borrador.Observacion) ? "labor" : borrador.Observacion;
                    return $"Labor en {lote}: {detalle}, fecha {fecha}.";
            }
        }

        private static string FormatCantidad(decimal? valor)
            => valor.HasValue ? valor.Value.ToString("0.##", CultureInfo.InvariantCulture) : "-";
    }
}
