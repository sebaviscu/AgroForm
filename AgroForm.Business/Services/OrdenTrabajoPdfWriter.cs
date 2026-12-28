using System.Globalization;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Xobject;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;

namespace AgroForm.Business.Services
{
    internal sealed class OrdenTrabajoPdfData
    {
        public int Id { get; set; }
        public string EstadoNombre { get; set; } = string.Empty;
        public string CampaniaNombre { get; set; } = string.Empty;
        public string CampoNombre { get; set; } = string.Empty;
        public string? LoteNombre { get; set; }
        public string TipoLaborNombre { get; set; } = string.Empty;
        public DateOnly FechaPlanificada { get; set; }
        public string? CondicionesTecnicas { get; set; }
        public string? Observaciones { get; set; }
        public DateTime? FechaConfirmacion { get; set; }
        public string? ObservacionesConfirmacion { get; set; }
        public int? IdLaborGenerada { get; set; }
        public string? CoordenadasPoligono { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public byte[]? CroquisContenido { get; set; }
        public string? CroquisContentType { get; set; }
        public List<OrdenTrabajoPdfAdjunto> Adjuntos { get; set; } = new();
        public List<OrdenTrabajoPdfDetalle> Detalles { get; set; } = new();
    }

    internal sealed class OrdenTrabajoPdfDetalle
    {
        public string? Producto { get; set; }
        public string? RegistroSENASA { get; set; }
        public string? PrincipioActivo { get; set; }
        public int? CarenciaDias { get; set; }
        public int? PeriodoReingresoHoras { get; set; }
        public decimal? Dosis { get; set; }
        public string? Unidad { get; set; }
        public string? Deposito { get; set; }
        public string? Observacion { get; set; }
    }

    internal sealed class OrdenTrabajoPdfAdjunto
    {
        public int Id { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string NombreArchivo { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
    }

    /// <summary>
    /// Genera el PDF de una orden de trabajo con iText7: encabezado con marca
    /// efectiva (cliente → licencia → fallback RindeCampo), datos de la orden,
    /// productos con datos SENASA, confirmación, adjuntos y croquis/mapa
    /// (imagen adjunta, polígono esquemático o coordenadas).
    /// </summary>
    internal static class OrdenTrabajoPdfWriter
    {
        internal const int MaxPuntosPoligono = 2000;

        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");
        private static readonly Color ColorPrimarioDefecto = new DeviceRgb(44, 62, 80);
        private static readonly Color ColorSecundarioDefecto = new DeviceRgb(52, 73, 94);
        private static readonly Color ColorBorde = new DeviceRgb(189, 195, 199);
        private static readonly Color ColorTextoContraste = new DeviceRgb(255, 255, 255);

        public static byte[] Generar(OrdenTrabajoPdfData data, MarcaAsesor? marca)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            var marcaPublica = MarcaAsesorResolucion.MapearMarcaPublica(marca);
            var colorPrimario = PdfService.ParsearColorHex(marcaPublica.ColorPrimario) ?? ColorPrimarioDefecto;
            var colorSecundario = PdfService.ParsearColorHex(marcaPublica.ColorSecundario) ?? ColorSecundarioDefecto;

            using var memoryStream = new MemoryStream();
            var writer = new PdfWriter(memoryStream);
            var pdf = new PdfDocument(writer);
            var document = new Document(pdf, PageSize.A4);
            document.SetMargins(25, 25, 28, 25);

            AgregarEncabezado(document, data, marcaPublica, colorPrimario, colorSecundario);
            AgregarDatosOrden(document, data, colorPrimario, colorSecundario);
            AgregarDetalles(document, data, colorPrimario, colorSecundario);
            AgregarConfirmacion(document, data, colorPrimario, colorSecundario);
            AgregarAdjuntos(document, data, colorPrimario, colorSecundario);
            AgregarCroquis(document, data, colorPrimario, colorSecundario, pdf);
            AgregarFooter(document, marcaPublica, colorSecundario);

            document.Close();
            return memoryStream.ToArray();
        }

        private static void AgregarEncabezado(
            Document document,
            OrdenTrabajoPdfData data,
            MarcaAsesorPublicaDto marcaPublica,
            Color colorPrimario,
            Color colorSecundario)
        {
            AgregarMarca(document, marcaPublica, colorPrimario, colorSecundario);

            document.Add(new Paragraph(Sanitizar($"Orden de trabajo #{data.Id}"))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(16)
                .SetFontColor(colorPrimario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginBottom(2));

            document.Add(new Paragraph(Sanitizar($"Estado: {data.EstadoNombre}"))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                .SetFontSize(10)
                .SetFontColor(colorSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginBottom(8));
        }

        private static void AgregarMarca(
            Document document,
            MarcaAsesorPublicaDto marcaPublica,
            Color colorPrimario,
            Color colorSecundario)
        {
            var nombre = string.IsNullOrWhiteSpace(marcaPublica.NombreComercial)
                ? null
                : marcaPublica.NombreComercial.Trim();
            var contacto = string.Join(" · ", new[] { marcaPublica.EmailContacto, marcaPublica.TelefonoContacto }
                .Where(valor => !string.IsNullOrWhiteSpace(valor))
                .Select(valor => valor!.Trim()));
            var logo = CrearImagenLogo(marcaPublica);

            var hayTexto = nombre != null || contacto.Length > 0;
            if (!hayTexto && logo == null)
                return;

            var columnas = logo != null && hayTexto ? 2 : 1;
            var marcaTable = new Table(columnas)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(8);

            if (logo != null)
            {
                marcaTable.AddCell(new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                    .SetPaddingRight(12)
                    .Add(logo));
            }

            if (hayTexto)
            {
                var textoCell = new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetVerticalAlignment(VerticalAlignment.MIDDLE);

                if (nombre != null)
                {
                    textoCell.Add(new Paragraph(Sanitizar(nombre))
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                        .SetFontSize(13)
                        .SetFontColor(colorPrimario)
                        .SetMarginBottom(0));
                }

                if (contacto.Length > 0)
                {
                    textoCell.Add(new Paragraph(Sanitizar(contacto))
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                        .SetFontSize(9)
                        .SetFontColor(colorSecundario));
                }

                marcaTable.AddCell(textoCell);
            }

            document.Add(marcaTable);
        }

        private static Image? CrearImagenLogo(MarcaAsesorPublicaDto marcaPublica)
        {
            var dataUri = marcaPublica.LogoDataUri;
            if (string.IsNullOrWhiteSpace(dataUri)
                || !dataUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var coma = dataUri.IndexOf(',');
            if (coma < 0 || coma >= dataUri.Length - 1)
                return null;

            try
            {
                var contenido = Convert.FromBase64String(dataUri[(coma + 1)..]);
                if (!MarcaAsesorService.TryDetectarFormatoImagen(contenido, out var contentType, out _)
                    || !ImagenDimensionValidator.TryValidarDimensiones(
                        contenido,
                        contentType,
                        MarcaAsesorService.MaxDimensionLogoLado,
                        out _,
                        out _))
                {
                    return null;
                }

                var imageData = ImageDataFactory.Create(contenido);
                return new Image(imageData).SetWidth(70).SetAutoScale(true);
            }
            catch (Exception)
            {
                // Un logo inválido nunca debe impedir generar el PDF.
                return null;
            }
        }

        private static void AgregarDatosOrden(
            Document document,
            OrdenTrabajoPdfData data,
            Color colorPrimario,
            Color colorSecundario)
        {
            document.Add(CrearTituloSeccion("Datos de la orden", colorPrimario));

            var tabla = new Table(2)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarFilaDato(tabla, "Campaña", data.CampaniaNombre, colorSecundario);
            AgregarFilaDato(tabla, "Campo", data.CampoNombre, colorSecundario);
            AgregarFilaDato(tabla, "Lote", data.LoteNombre ?? "-", colorSecundario);
            AgregarFilaDato(tabla, "Tipo de labor", data.TipoLaborNombre, colorSecundario);
            AgregarFilaDato(tabla, "Fecha planificada",
                data.FechaPlanificada.ToString("dd/MM/yyyy", Cultura), colorSecundario);

            if (!string.IsNullOrWhiteSpace(data.CondicionesTecnicas))
                AgregarFilaDato(tabla, "Condiciones técnicas", data.CondicionesTecnicas, colorSecundario);

            if (!string.IsNullOrWhiteSpace(data.Observaciones))
                AgregarFilaDato(tabla, "Observaciones", data.Observaciones, colorSecundario);

            document.Add(tabla);
        }

        private static void AgregarDetalles(
            Document document,
            OrdenTrabajoPdfData data,
            Color colorPrimario,
            Color colorSecundario)
        {
            document.Add(CrearTituloSeccion("Productos e insumos", colorPrimario));

            if (data.Detalles.Count == 0)
            {
                document.Add(new Paragraph("Sin productos detallados.")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                    .SetFontSize(9)
                    .SetFontColor(colorSecundario));
                return;
            }

            var tabla = new Table(new float[] { 2.2f, 1.4f, 1.8f, 0.9f, 0.9f, 0.9f, 0.8f, 1.4f, 1.8f })
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarCeldaHeader(tabla, "Producto", colorPrimario);
            AgregarCeldaHeader(tabla, "Registro SENASA", colorPrimario);
            AgregarCeldaHeader(tabla, "Principio activo", colorPrimario);
            AgregarCeldaHeader(tabla, "Carencia (d)", colorPrimario);
            AgregarCeldaHeader(tabla, "Reingreso (h)", colorPrimario);
            AgregarCeldaHeader(tabla, "Dosis", colorPrimario);
            AgregarCeldaHeader(tabla, "Unidad", colorPrimario);
            AgregarCeldaHeader(tabla, "Depósito", colorPrimario);
            AgregarCeldaHeader(tabla, "Observación", colorPrimario);

            foreach (var detalle in data.Detalles)
            {
                AgregarCeldaDatos(tabla, detalle.Producto ?? "-", TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, detalle.RegistroSENASA ?? "-", TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, detalle.PrincipioActivo ?? "-", TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla,
                    detalle.CarenciaDias.HasValue
                        ? detalle.CarenciaDias.Value.ToString(Cultura)
                        : "-",
                    TextAlignment.RIGHT,
                    colorPrimario);
                AgregarCeldaDatos(tabla,
                    detalle.PeriodoReingresoHoras.HasValue
                        ? detalle.PeriodoReingresoHoras.Value.ToString(Cultura)
                        : "-",
                    TextAlignment.RIGHT,
                    colorPrimario);
                AgregarCeldaDatos(tabla,
                    detalle.Dosis.HasValue
                        ? detalle.Dosis.Value.ToString("0.####", Cultura)
                        : "-",
                    TextAlignment.RIGHT,
                    colorPrimario);
                AgregarCeldaDatos(tabla, detalle.Unidad ?? "-", TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, detalle.Deposito ?? "-", TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, detalle.Observacion ?? "-", TextAlignment.LEFT, colorPrimario);
            }

            document.Add(tabla);
        }

        private static void AgregarConfirmacion(
            Document document,
            OrdenTrabajoPdfData data,
            Color colorPrimario,
            Color colorSecundario)
        {
            var hayConfirmacion = data.FechaConfirmacion.HasValue
                || data.IdLaborGenerada.HasValue
                || !string.IsNullOrWhiteSpace(data.ObservacionesConfirmacion);
            if (!hayConfirmacion)
                return;

            document.Add(CrearTituloSeccion("Confirmación", colorPrimario));

            var tabla = new Table(2)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            if (data.FechaConfirmacion.HasValue)
            {
                AgregarFilaDato(tabla, "Fecha de confirmación",
                    data.FechaConfirmacion.Value.ToString("dd/MM/yyyy HH:mm", Cultura), colorSecundario);
            }

            if (data.IdLaborGenerada.HasValue)
            {
                AgregarFilaDato(tabla, "Labor generada",
                    $"#{data.IdLaborGenerada.Value}", colorSecundario);
            }

            if (!string.IsNullOrWhiteSpace(data.ObservacionesConfirmacion))
            {
                AgregarFilaDato(tabla, "Observaciones",
                    data.ObservacionesConfirmacion, colorSecundario);
            }

            document.Add(tabla);
        }

        private static void AgregarAdjuntos(
            Document document,
            OrdenTrabajoPdfData data,
            Color colorPrimario,
            Color colorSecundario)
        {
            document.Add(CrearTituloSeccion("Adjuntos", colorPrimario));

            if (data.Adjuntos.Count == 0)
            {
                document.Add(new Paragraph("Sin adjuntos.")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                    .SetFontSize(9)
                    .SetFontColor(colorSecundario));
                return;
            }

            var tabla = new Table(new float[] { 1.2f, 3f, 1f })
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarCeldaHeader(tabla, "Tipo", colorPrimario);
            AgregarCeldaHeader(tabla, "Nombre de archivo", colorPrimario);
            AgregarCeldaHeader(tabla, "Tamaño", colorPrimario);

            foreach (var adjunto in data.Adjuntos)
            {
                AgregarCeldaDatos(tabla, adjunto.Tipo, TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, adjunto.NombreArchivo, TextAlignment.LEFT, colorPrimario);
                AgregarCeldaDatos(tabla, FormatearBytes(adjunto.TamanoBytes), TextAlignment.RIGHT, colorPrimario);
            }

            document.Add(tabla);
        }

        private static void AgregarCroquis(
            Document document,
            OrdenTrabajoPdfData data,
            Color colorPrimario,
            Color colorSecundario,
            PdfDocument pdf)
        {
            document.Add(CrearTituloSeccion("Croquis / mapa", colorPrimario));

            if (TryCrearImagenCroquis(data.CroquisContenido, data.CroquisContentType, out var imagen))
            {
                document.Add(imagen!);
                return;
            }

            var puntos = ParsearPoligono(data.CoordenadasPoligono);
            if (puntos != null && puntos.Count >= 3)
            {
                var formulario = CrearFormularioPoligono(puntos, pdf, colorPrimario);
                if (formulario != null)
                {
                    document.Add(new Image(formulario)
                        .SetWidth(360)
                        .SetHeight(180)
                        .SetHorizontalAlignment(HorizontalAlignment.LEFT));
                    document.Add(new Paragraph(Sanitizar("Croquis del campo (esquemático)"))
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                        .SetFontSize(8)
                        .SetFontColor(colorSecundario)
                        .SetMarginTop(2));
                    return;
                }
            }

            if (data.Latitud.HasValue && data.Longitud.HasValue)
            {
                var latitud = data.Latitud.Value.ToString("0.######", CultureInfo.InvariantCulture);
                var longitud = data.Longitud.Value.ToString("0.######", CultureInfo.InvariantCulture);
                document.Add(new Paragraph(Sanitizar($"Ubicación: latitud {latitud}, longitud {longitud}"))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(colorSecundario));
                return;
            }

            document.Add(new Paragraph("Sin croquis.")
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                .SetFontSize(9)
                .SetFontColor(colorSecundario));
        }

        private static bool TryCrearImagenCroquis(
            byte[]? contenido,
            string? contentType,
            out Image? imagen)
        {
            imagen = null;
            if (contenido == null || contenido.Length == 0)
                return false;

            var tipo = (contentType ?? string.Empty)
                .Split(';')[0]
                .Trim()
                .ToLowerInvariant();
            if (tipo != "image/png" && tipo != "image/jpeg")
                return false;

            if (!MarcaAsesorService.TryDetectarFormatoImagen(contenido, out var detectado, out _)
                || !string.Equals(detectado, tipo, StringComparison.Ordinal)
                || !ImagenDimensionValidator.TryValidarDimensiones(
                    contenido,
                    detectado,
                    ImagenDimensionValidator.MaxDimensionConfigurable,
                    out _,
                    out _))
            {
                return false;
            }

            try
            {
                var imageData = ImageDataFactory.Create(contenido);
                imagen = new Image(imageData).SetWidth(450).SetAutoScale(true);
                return true;
            }
            catch (Exception)
            {
                imagen = null;
                return false;
            }
        }

        internal static List<(double Lat, double Lng)>? ParsearPoligono(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                using var documento = JsonDocument.Parse(json);
                if (documento.RootElement.ValueKind != JsonValueKind.Array)
                    return null;

                if (documento.RootElement.GetArrayLength() > MaxPuntosPoligono)
                    return null;

                var puntos = new List<(double Lat, double Lng)>();
                foreach (var elemento in documento.RootElement.EnumerateArray())
                {
                    if (elemento.ValueKind != JsonValueKind.Object)
                        return null;

                    if (!TryLeerNumero(elemento, "lat", out var lat)
                        || !TryLeerNumero(elemento, "lng", out var lng))
                    {
                        return null;
                    }

                    if (!double.IsFinite(lat) || !double.IsFinite(lng)
                        || lat < -90d || lat > 90d
                        || lng < -180d || lng > 180d)
                    {
                        return null;
                    }

                    puntos.Add((lat, lng));
                }

                return puntos.Count >= 3 ? puntos : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool TryLeerNumero(JsonElement objeto, string nombre, out double valor)
        {
            foreach (var propiedad in objeto.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase)
                    && propiedad.Value.ValueKind == JsonValueKind.Number
                    && propiedad.Value.TryGetDouble(out valor))
                {
                    return true;
                }
            }

            valor = 0;
            return false;
        }

        private static PdfFormXObject? CrearFormularioPoligono(
            List<(double Lat, double Lng)> puntos,
            PdfDocument pdf,
            Color color)
        {
            var minLat = puntos.Min(p => p.Lat);
            var maxLat = puntos.Max(p => p.Lat);
            var minLng = puntos.Min(p => p.Lng);
            var maxLng = puntos.Max(p => p.Lng);
            var rangoLat = maxLat - minLat;
            var rangoLng = maxLng - minLng;
            if (rangoLat <= 0 && rangoLng <= 0)
                return null;

            const float ancho = 360f;
            const float alto = 180f;
            const float margen = 12f;
            var utilAncho = ancho - 2 * margen;
            var utilAlto = alto - 2 * margen;

            double escala = double.MaxValue;
            if (rangoLng > 0)
                escala = Math.Min(escala, utilAncho / rangoLng);
            if (rangoLat > 0)
                escala = Math.Min(escala, utilAlto / rangoLat);

            if (!double.IsFinite(escala) || escala <= 0 || escala == double.MaxValue)
                return null;

            var anchoDibujo = rangoLng * escala;
            var altoDibujo = rangoLat * escala;
            var offsetX = margen + (utilAncho - (float)anchoDibujo) / 2f;
            var offsetY = margen + (utilAlto - (float)altoDibujo) / 2f;

            var formulario = new PdfFormXObject(new Rectangle(0, 0, ancho, alto));
            var canvas = new PdfCanvas(formulario, pdf);
            canvas.SetStrokeColor(color);
            canvas.SetLineWidth(1.5f);

            for (var i = 0; i < puntos.Count; i++)
            {
                var x = offsetX + (float)((puntos[i].Lng - minLng) * escala);
                var y = offsetY + (float)((puntos[i].Lat - minLat) * escala);
                if (i == 0)
                    canvas.MoveTo(x, y);
                else
                    canvas.LineTo(x, y);
            }

            canvas.ClosePath();
            canvas.Stroke();
            return formulario;
        }

        private static void AgregarFooter(
            Document document,
            MarcaAsesorPublicaDto marcaPublica,
            Color colorSecundario)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var textoGenerado = $"Generado por el Sistema de Gestión RindeCampo el {ahora.ToString("dd/MM/yyyy", Cultura)} a las {ahora.ToString("HH:mm", Cultura)}";
            var textoPie = string.IsNullOrWhiteSpace(marcaPublica.TextoPie)
                ? null
                : marcaPublica.TextoPie.Trim();
            var contenido = textoPie != null ? $"{textoPie} - {textoGenerado}" : textoGenerado;

            document.Add(new Paragraph(Sanitizar(contenido))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                .SetFontSize(8)
                .SetFontColor(colorSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginTop(20)
                .SetPaddingTop(8)
                .SetBorderTop(new SolidBorder(ColorBorde, 0.5f)));
        }

        private static Paragraph CrearTituloSeccion(string titulo, Color colorPrimario)
        {
            return new Paragraph(Sanitizar(titulo))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(11)
                .SetFontColor(colorPrimario)
                .SetMarginTop(12)
                .SetMarginBottom(4)
                .SetBorderBottom(new SolidBorder(colorPrimario, 1))
                .SetPaddingBottom(3);
        }

        private static void AgregarFilaDato(
            Table tabla,
            string etiqueta,
            string? valor,
            Color colorSecundario)
        {
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(etiqueta))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(8)
                    .SetFontColor(colorSecundario))
                .SetBackgroundColor(new DeviceRgb(248, 249, 250))
                .SetPadding(4)
                .SetBorder(new SolidBorder(ColorBorde, 0.5f)));
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(valor))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(new DeviceRgb(44, 62, 80)))
                .SetPadding(4)
                .SetBorder(new SolidBorder(ColorBorde, 0.5f)));
        }

        private static void AgregarCeldaHeader(Table tabla, string texto, Color colorPrimario)
        {
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(texto))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(7)
                    .SetFontColor(ColorTextoContraste))
                .SetBackgroundColor(colorPrimario)
                .SetPadding(4)
                .SetTextAlignment(TextAlignment.CENTER));
        }

        private static void AgregarCeldaDatos(
            Table tabla,
            string? texto,
            TextAlignment alineacion,
            Color colorPrimario)
        {
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(texto))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(7)
                    .SetFontColor(colorPrimario))
                .SetPadding(4)
                .SetBorderBottom(new SolidBorder(ColorBorde, 0.5f))
                .SetTextAlignment(alineacion));
        }

        private static string FormatearBytes(int bytes)
        {
            if (bytes >= 1024 * 1024)
                return (bytes / (1024d * 1024d)).ToString("0.##", Cultura) + " MB";
            if (bytes >= 1024)
                return (bytes / 1024d).ToString("0.#", Cultura) + " KB";
            return bytes.ToString(Cultura) + " b";
        }

        internal static string Sanitizar(string? valor)
            => ExportContablePdfWriter.Sanitizar(valor);
    }
}
