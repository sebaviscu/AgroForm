using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Configuración de la marca blanca del asesor por licencia: nombre
    /// comercial, contacto opcional y logo opcional validado por magic bytes.
    /// </summary>
    public class MarcaAsesorService : ServiceBase<MarcaAsesor>, IMarcaAsesorService
    {
        public const int TamanoMaximoLogoBytes = 512 * 1024;
        public const int MaxNombreComercial = 150;
        public const int MaxEmailContacto = 256;
        public const int MaxTelefonoContacto = 50;
        public const int MaxColorHex = 7;
        public const int MaxTextoPie = 500;
        public const int MaxDimensionLogoLado = 2048;
        public const string MensajePlanGratuito = "La marca propia no está disponible en tu plan actual. Actualizá tu plan para configurarla.";
        private const string MensajeClienteInvalido = "El cliente seleccionado no es válido.";
        private const string MensajeClienteNoEncontrado = "El cliente no existe o no pertenece a su licencia.";

        private static readonly byte[] FirmaPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] FirmaJpeg = { 0xFF, 0xD8, 0xFF };
        private static readonly byte[] FirmaRiff = { 0x52, 0x49, 0x46, 0x46 };
        private static readonly byte[] FirmaWebp = { 0x57, 0x45, 0x42, 0x50 };

        public MarcaAsesorService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<MarcaAsesor>> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public async Task<OperationResult<MarcaAsesorDto>> ObtenerMarcaAsync(int? idClienteAsesor = null)
        {
            try
            {
                if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                    return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteInvalido, "VALIDATION_ERROR");

                if (idClienteAsesor.HasValue && !await ClienteAsesorExisteAsync(idClienteAsesor.Value))
                    return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteNoEncontrado, "NOT_FOUND");

                // En el Plan Gratuito la marca propia no está disponible: la
                // lectura devuelve una marca vacía y las escrituras/uso se bloquean.
                if (await EsPlanGratuitoAsync())
                    return OperationResult<MarcaAsesorDto>.SuccessResult(new MarcaAsesorDto { IdClienteAsesor = idClienteAsesor });

                if (idClienteAsesor.HasValue)
                {
                    var marcaCliente = await _unitOfWork.Repository<MarcaClienteAsesor>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(m => m.IdClienteAsesor == idClienteAsesor.Value);
                    return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(marcaCliente, idClienteAsesor));
                }

                var marca = await GetQuery().AsNoTracking().FirstOrDefaultAsync();
                return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(marca));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la marca del asesor");
                return OperationResult<MarcaAsesorDto>.Failure("No se pudo obtener la marca del asesor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<MarcaAsesorDto>> GuardarAsync(MarcaAsesorDto? dto, int? idClienteAsesor = null)
        {
            if (dto == null)
                return OperationResult<MarcaAsesorDto>.Failure("Los datos de la marca son inválidos.", "VALIDATION_ERROR");

            if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteInvalido, "VALIDATION_ERROR");

            var nombre = (dto.NombreComercial ?? string.Empty).Trim();
            var email = string.IsNullOrWhiteSpace(dto.EmailContacto) ? null : dto.EmailContacto.Trim();
            var telefono = string.IsNullOrWhiteSpace(dto.TelefonoContacto) ? null : dto.TelefonoContacto.Trim();
            var textoPie = string.IsNullOrWhiteSpace(dto.TextoPie) ? null : dto.TextoPie.Trim();

            if (nombre.Length == 0)
                return OperationResult<MarcaAsesorDto>.Failure("El nombre comercial es obligatorio.", "VALIDATION_ERROR");

            if (nombre.Length > MaxNombreComercial)
                return OperationResult<MarcaAsesorDto>.Failure($"El nombre comercial no puede superar los {MaxNombreComercial} caracteres.", "VALIDATION_ERROR");

            if (email != null && (email.Length > MaxEmailContacto || !EsEmailValido(email)))
                return OperationResult<MarcaAsesorDto>.Failure("Ingresá un email de contacto válido.", "VALIDATION_ERROR");

            if (telefono != null && (telefono.Length > MaxTelefonoContacto || telefono.Any(char.IsControl)))
                return OperationResult<MarcaAsesorDto>.Failure($"El teléfono de contacto no es válido (máximo {MaxTelefonoContacto} caracteres).", "VALIDATION_ERROR");

            var colorPrimario = NormalizarColorHex(dto.ColorPrimario, out var colorPrimarioValido);
            if (!colorPrimarioValido)
                return OperationResult<MarcaAsesorDto>.Failure("El color primario debe ser un color hexadecimal válido (#RGB o #RRGGBB).", "VALIDATION_ERROR");

            var colorSecundario = NormalizarColorHex(dto.ColorSecundario, out var colorSecundarioValido);
            if (!colorSecundarioValido)
                return OperationResult<MarcaAsesorDto>.Failure("El color secundario debe ser un color hexadecimal válido (#RGB o #RRGGBB).", "VALIDATION_ERROR");

            if (textoPie != null)
            {
                if (textoPie.Length > MaxTextoPie)
                    return OperationResult<MarcaAsesorDto>.Failure($"El texto del pie no puede superar los {MaxTextoPie} caracteres.", "VALIDATION_ERROR");

                if (textoPie.Any(char.IsControl))
                    return OperationResult<MarcaAsesorDto>.Failure("El texto del pie contiene caracteres inválidos.", "VALIDATION_ERROR");
            }

            try
            {
                if (idClienteAsesor.HasValue && !await ClienteAsesorExisteAsync(idClienteAsesor.Value))
                    return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteNoEncontrado, "NOT_FOUND");

                if (await EsPlanGratuitoAsync())
                    return OperationResult<MarcaAsesorDto>.Failure(
                        MensajePlanGratuito, PlanLicenciaService.CodigoLimitePlan);

                if (idClienteAsesor.HasValue)
                {
                    var repoCliente = _unitOfWork.Repository<MarcaClienteAsesor>();
                    var marcaCliente = await repoCliente.Query()
                        .FirstOrDefaultAsync(m => m.IdClienteAsesor == idClienteAsesor.Value);
                    if (marcaCliente == null)
                    {
                        marcaCliente = new MarcaClienteAsesor { IdClienteAsesor = idClienteAsesor.Value };
                        await repoCliente.AddAsync(marcaCliente);
                    }

                    marcaCliente.NombreComercial = nombre;
                    marcaCliente.EmailContacto = email;
                    marcaCliente.TelefonoContacto = telefono;
                    marcaCliente.ColorPrimario = colorPrimario;
                    marcaCliente.ColorSecundario = colorSecundario;
                    marcaCliente.TextoPie = textoPie;

                    await _unitOfWork.SaveAsync();
                    return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(marcaCliente, idClienteAsesor));
                }

                var entity = await GetQuery().FirstOrDefaultAsync();
                if (entity == null)
                {
                    entity = new MarcaAsesor();
                    await _repository.AddAsync(entity);
                }

                entity.NombreComercial = nombre;
                entity.EmailContacto = email;
                entity.TelefonoContacto = telefono;
                entity.ColorPrimario = colorPrimario;
                entity.ColorSecundario = colorSecundario;
                entity.TextoPie = textoPie;

                await _unitOfWork.SaveAsync();
                return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar la marca del asesor");
                return OperationResult<MarcaAsesorDto>.Failure("No se pudo guardar la marca del asesor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<MarcaAsesorDto>> GuardarLogoAsync(byte[]? contenido, string? contentType, string? nombreArchivo, int? idClienteAsesor = null)
        {
            if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteInvalido, "VALIDATION_ERROR");

            if (contenido == null || contenido.Length == 0)
                return OperationResult<MarcaAsesorDto>.Failure("El logo está vacío.", "VALIDATION_ERROR");

            if (contenido.Length > TamanoMaximoLogoBytes)
                return OperationResult<MarcaAsesorDto>.Failure(
                    $"El logo no puede superar los {TamanoMaximoLogoBytes / 1024} KB.", "VALIDATION_ERROR");

            if (!TryDetectarFormatoImagen(contenido, out var contentTypeDetectado, out var extensiones))
                return OperationResult<MarcaAsesorDto>.Failure("El logo debe ser una imagen PNG, JPG o WebP válida.", "VALIDATION_ERROR");

            var nombre = (nombreArchivo ?? string.Empty).Trim();
            var punto = nombre.LastIndexOf('.');
            var extension = punto >= 0 ? nombre[punto..].ToLowerInvariant() : string.Empty;
            if (!extensiones.Contains(extension, StringComparer.Ordinal))
                return OperationResult<MarcaAsesorDto>.Failure("La extensión del logo no es válida (PNG, JPG o WebP).", "VALIDATION_ERROR");

            var tipo = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
            var tipoValido = string.Equals(tipo, contentTypeDetectado, StringComparison.Ordinal)
                || (string.Equals(contentTypeDetectado, "image/jpeg", StringComparison.Ordinal)
                    && string.Equals(tipo, "image/jpg", StringComparison.Ordinal));
            if (!tipoValido)
                return OperationResult<MarcaAsesorDto>.Failure("El tipo de archivo del logo no es válido.", "VALIDATION_ERROR");

            if (!ImagenDimensionValidator.TryValidarDimensiones(
                    contenido,
                    contentTypeDetectado,
                    MaxDimensionLogoLado,
                    out _,
                    out _))
            {
                return OperationResult<MarcaAsesorDto>.Failure(
                    $"Las dimensiones del logo no son válidas o superan el máximo permitido ({MaxDimensionLogoLado} px por lado).",
                    "VALIDATION_ERROR");
            }

            try
            {
                if (idClienteAsesor.HasValue && !await ClienteAsesorExisteAsync(idClienteAsesor.Value))
                    return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteNoEncontrado, "NOT_FOUND");

                if (await EsPlanGratuitoAsync())
                    return OperationResult<MarcaAsesorDto>.Failure(
                        MensajePlanGratuito, PlanLicenciaService.CodigoLimitePlan);

                var version = Convert.ToHexString(SHA256.HashData(contenido)).ToLowerInvariant();
                if (idClienteAsesor.HasValue)
                {
                    var repoCliente = _unitOfWork.Repository<MarcaClienteAsesor>();
                    var marcaCliente = await repoCliente.Query()
                        .FirstOrDefaultAsync(m => m.IdClienteAsesor == idClienteAsesor.Value);
                    if (marcaCliente == null)
                    {
                        marcaCliente = new MarcaClienteAsesor { IdClienteAsesor = idClienteAsesor.Value };
                        await repoCliente.AddAsync(marcaCliente);
                    }

                    marcaCliente.LogoContenido = contenido;
                    marcaCliente.LogoContentType = contentTypeDetectado;
                    marcaCliente.LogoVersion = version;

                    await _unitOfWork.SaveAsync();
                    return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(marcaCliente, idClienteAsesor));
                }

                var entity = await GetQuery().FirstOrDefaultAsync();
                if (entity == null)
                {
                    entity = new MarcaAsesor();
                    await _repository.AddAsync(entity);
                }

                entity.LogoContenido = contenido;
                entity.LogoContentType = contentTypeDetectado;
                entity.LogoVersion = version;

                await _unitOfWork.SaveAsync();
                return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar el logo del asesor");
                return OperationResult<MarcaAsesorDto>.Failure("No se pudo guardar el logo del asesor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<MarcaAsesorDto>> EliminarLogoAsync(int? idClienteAsesor = null)
        {
            if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteInvalido, "VALIDATION_ERROR");

            try
            {
                if (idClienteAsesor.HasValue && !await ClienteAsesorExisteAsync(idClienteAsesor.Value))
                    return OperationResult<MarcaAsesorDto>.Failure(MensajeClienteNoEncontrado, "NOT_FOUND");

                if (await EsPlanGratuitoAsync())
                    return OperationResult<MarcaAsesorDto>.Failure(
                        MensajePlanGratuito, PlanLicenciaService.CodigoLimitePlan);

                if (idClienteAsesor.HasValue)
                {
                    var marcaCliente = await _unitOfWork.Repository<MarcaClienteAsesor>().Query()
                        .FirstOrDefaultAsync(m => m.IdClienteAsesor == idClienteAsesor.Value);
                    if (marcaCliente == null)
                        return OperationResult<MarcaAsesorDto>.SuccessResult(new MarcaAsesorDto { IdClienteAsesor = idClienteAsesor });

                    marcaCliente.LogoContenido = null;
                    marcaCliente.LogoContentType = null;
                    marcaCliente.LogoVersion = null;

                    await _unitOfWork.SaveAsync();
                    return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(marcaCliente, idClienteAsesor));
                }

                var entity = await GetQuery().FirstOrDefaultAsync();
                if (entity == null)
                    return OperationResult<MarcaAsesorDto>.SuccessResult(new MarcaAsesorDto());

                entity.LogoContenido = null;
                entity.LogoContentType = null;
                entity.LogoVersion = null;

                await _unitOfWork.SaveAsync();
                return OperationResult<MarcaAsesorDto>.SuccessResult(MapearDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el logo del asesor");
                return OperationResult<MarcaAsesorDto>.Failure("No se pudo eliminar el logo del asesor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<MarcaAsesorLogoDto>> ObtenerLogoAsync(int? idClienteAsesor = null)
        {
            if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                return OperationResult<MarcaAsesorLogoDto>.Failure(MensajeClienteInvalido, "VALIDATION_ERROR");

            try
            {
                if (idClienteAsesor.HasValue && !await ClienteAsesorExisteAsync(idClienteAsesor.Value))
                    return OperationResult<MarcaAsesorLogoDto>.Failure(MensajeClienteNoEncontrado, "NOT_FOUND");

                if (await EsPlanGratuitoAsync())
                    return OperationResult<MarcaAsesorLogoDto>.Failure("No hay un logo configurado.", "NOT_FOUND");

                byte[]? contenido;
                if (idClienteAsesor.HasValue)
                {
                    var marcaCliente = await _unitOfWork.Repository<MarcaClienteAsesor>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(m => m.IdClienteAsesor == idClienteAsesor.Value);
                    contenido = marcaCliente?.LogoContenido;
                }
                else
                {
                    var entity = await GetQuery().AsNoTracking().FirstOrDefaultAsync();
                    contenido = entity?.LogoContenido;
                }

                if (contenido is not { Length: > 0 })
                    return OperationResult<MarcaAsesorLogoDto>.Failure("No hay un logo configurado.", "NOT_FOUND");

                if (!TryDetectarFormatoImagen(contenido, out var contentType, out _))
                    return OperationResult<MarcaAsesorLogoDto>.Failure("No hay un logo configurado.", "NOT_FOUND");

                return OperationResult<MarcaAsesorLogoDto>.SuccessResult(new MarcaAsesorLogoDto
                {
                    Contenido = contenido,
                    ContentType = contentType
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el logo del asesor");
                return OperationResult<MarcaAsesorLogoDto>.Failure("No se pudo obtener el logo del asesor.", "DATABASE_ERROR");
            }
        }

        private async Task<bool> ClienteAsesorExisteAsync(int idClienteAsesor)
        {
            if (idClienteAsesor <= 0)
                return false;

            var query = _unitOfWork.Repository<ClienteAsesor>().Query();
            var idLicencia = _userContext.IdLicencia;
            if (idLicencia.HasValue)
                query = query.Where(c => c.IdLicencia == idLicencia.Value);

            return await query.AnyAsync(c => c.Id == idClienteAsesor);
        }

        private async Task<bool> EsPlanGratuitoAsync()
        {
            var idLicencia = _userContext.IdLicencia;
            if (!idLicencia.HasValue)
                return false;

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == idLicencia.Value);

            // Si la licencia del contexto no existe, fallar cerrado (tratar como sin capacidad).
            if (licencia == null)
                return true;

            return !await PlanCapacidades.PermiteMarcaAsesorAsync(_unitOfWork, licencia);
        }

        private static MarcaAsesorDto MapearDto(MarcaAsesor? entity)
        {
            if (entity == null)
                return new MarcaAsesorDto();

            var tieneLogo = entity.LogoContenido is { Length: > 0 };
            return new MarcaAsesorDto
            {
                NombreComercial = entity.NombreComercial,
                EmailContacto = entity.EmailContacto,
                TelefonoContacto = entity.TelefonoContacto,
                ColorPrimario = entity.ColorPrimario,
                ColorSecundario = entity.ColorSecundario,
                TextoPie = entity.TextoPie,
                TieneLogo = tieneLogo,
                LogoVersion = tieneLogo ? entity.LogoVersion : null
            };
        }

        private static MarcaAsesorDto MapearDto(MarcaClienteAsesor? entity, int? idClienteAsesor)
        {
            if (entity == null)
                return new MarcaAsesorDto { IdClienteAsesor = idClienteAsesor };

            var tieneLogo = entity.LogoContenido is { Length: > 0 };
            return new MarcaAsesorDto
            {
                IdClienteAsesor = entity.IdClienteAsesor,
                NombreComercial = entity.NombreComercial,
                EmailContacto = entity.EmailContacto,
                TelefonoContacto = entity.TelefonoContacto,
                ColorPrimario = entity.ColorPrimario,
                ColorSecundario = entity.ColorSecundario,
                TextoPie = entity.TextoPie,
                TieneLogo = tieneLogo,
                LogoVersion = tieneLogo ? entity.LogoVersion : null
            };
        }

        /// <summary>
        /// Normaliza un color hexadecimal opcional: vacío/null queda null, #RGB se
        /// expande a #RRGGBB y se pasa a mayúsculas. Cualquier otro formato es inválido.
        /// </summary>
        internal static string? NormalizarColorHex(string? valor, out bool valido)
        {
            valido = true;

            if (string.IsNullOrWhiteSpace(valor))
                return null;

            var texto = valor.Trim();
            if (texto.Length == 4 && texto[0] == '#' && EsHex(texto.AsSpan(1)))
            {
                var r = texto[1];
                var g = texto[2];
                var b = texto[3];
                return $"#{r}{r}{g}{g}{b}{b}".ToUpperInvariant();
            }

            if (texto.Length == 7 && texto[0] == '#' && EsHex(texto.AsSpan(1)))
                return texto.ToUpperInvariant();

            valido = false;
            return null;
        }

        private static bool EsHex(ReadOnlySpan<char> valor)
        {
            if (valor.Length == 0)
                return false;

            foreach (var caracter in valor)
            {
                var esHex = (caracter >= '0' && caracter <= '9')
                    || (caracter >= 'a' && caracter <= 'f')
                    || (caracter >= 'A' && caracter <= 'F');
                if (!esHex)
                    return false;
            }

            return true;
        }

        private static bool EsEmailValido(string email)
            => !email.Any(char.IsWhiteSpace)
               && MailAddress.TryCreate(email, out var direccion)
               && string.Equals(direccion.Address, email, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Detecta el formato real por magic bytes. Devuelve el content type
        /// canónico y las extensiones aceptadas para ese formato.
        /// </summary>
        internal static bool TryDetectarFormatoImagen(byte[]? contenido, out string contentType, out string[] extensiones)
        {
            contentType = string.Empty;
            extensiones = Array.Empty<string>();

            if (contenido == null)
                return false;

            if (contenido.Length >= FirmaPng.Length && contenido.AsSpan(0, FirmaPng.Length).SequenceEqual(FirmaPng))
            {
                contentType = "image/png";
                extensiones = new[] { ".png" };
                return true;
            }

            if (contenido.Length >= FirmaJpeg.Length && contenido.AsSpan(0, FirmaJpeg.Length).SequenceEqual(FirmaJpeg))
            {
                contentType = "image/jpeg";
                extensiones = new[] { ".jpg", ".jpeg" };
                return true;
            }

            if (contenido.Length >= 12
                && contenido.AsSpan(0, FirmaRiff.Length).SequenceEqual(FirmaRiff)
                && contenido.AsSpan(8, FirmaWebp.Length).SequenceEqual(FirmaWebp))
            {
                contentType = "image/webp";
                extensiones = new[] { ".webp" };
                return true;
            }

            return false;
        }
    }
}
