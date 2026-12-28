using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2OrdenTrabajoTests : ServiceTestBase
    {
        private static readonly byte[] PngValido = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

        private OrdenTrabajoService CrearServicio(
            IConfiguration? configuration = null,
            IActividadService? actividadService = null,
            IUserContext? userContext = null,
            IUnitOfWork? unitOfWork = null)
        {
            configuration ??= CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "15"));
            return new OrdenTrabajoService(
                unitOfWork ?? new UnitOfWork(DbContext),
                NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                userContext ?? GetService<IUserContext>(),
                TenantAccessor,
                configuration,
                actividadService ?? GetService<IActividadService>());
        }

        private static IConfiguration CrearConfig(params (string Key, string? Value)[] valores)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
                .Build();

        private static string HashToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private async Task SembrarBaseAsync(bool esPlanGratuito = false)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2,
                RazonSocial = "Licencia 2",
                Activo = true,
                EsPlanGratuito = true
            });
            await AddTestDataAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1000m });
            await AddTestDataAsync(new Moneda { Id = 2, Codigo = "USD", Nombre = "Dólar", TipoCambioReferencia = 1000m });

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Campaña ajena",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 7, 1)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = "Campaña vieja",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2025, 7, 1)
            });

            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Campo Norte" });
            await AddTestDataAsync(new Campo { Id = 2, IdLicencia = 2, Nombre = "Campo Ajeno" });

            await AddTestDataAsync(new Lote
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                SuperficieHectareas = 100m
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Lote Ajeno",
                IdCampo = 2,
                IdCampania = 2
            });
            await AddTestDataAsync(new Lote
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = "Lote otra campaña",
                IdCampo = 1,
                IdCampania = 3
            });

            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maíz", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new Catalogo { Id = 1, Tipo = TipoCatalogoEnum.Plaga, Nombre = "Plaga", IdLicencia = null, Activo = true });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 1,
                Nombre = "Litro",
                Sigla = "L",
                Categoria = CategoriaUnidad.Volumen,
                DimensionBase = DimensionBase.Volumen,
                FactorConversion = 1m,
                Activo = true
            });

            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = new DateTime(2026, 10, 1)
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2,
                IdLicencia = 2,
                IdLote = 2,
                IdCultivo = 2,
                IdCampania = 2
            });

            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
                RegistroSENASA = "SENASA-123",
                PrincipioActivo = "Glifosato sal potásica",
                CarenciaDias = 14,
                PeriodoReingresoHoras = 24,
                Activo = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Producto ajeno",
                Tipo = TipoProductoStockEnum.Agroquimico,
                Activo = true
            });

            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Depósito principal",
                Activo = true,
                EsPredeterminado = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Depósito ajeno",
                Activo = true,
                EsPredeterminado = true
            });

            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Test",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
        }

        private async Task SembrarMarcaAsync()
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = 1,
                NombreComercial = "Asesor Agro",
                EmailContacto = "asesor@test.local",
                TelefonoContacto = "+54 11 5555-1234",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v1"
            });
        }

        private async Task SembrarExtrasMultiProductoAsync()
        {
            await AddTestDataAsync(new Producto
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = "Atrazina",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 150m,
                RegistroSENASA = "SENASA-456",
                PrincipioActivo = "Atrazina",
                CarenciaDias = 7,
                PeriodoReingresoHoras = 12,
                Activo = true
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 3,
                IdLicencia = 1,
                Nombre = "Depósito secundario",
                Activo = true,
                EsPredeterminado = false
            });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 2,
                Nombre = "Kilogramo por hectárea",
                Sigla = "kg/ha",
                Categoria = CategoriaUnidad.PesoPorSuperficie,
                DimensionBase = DimensionBase.MasaPorArea,
                FactorConversion = 1m,
                Activo = true
            });
        }

        private static OrdenTrabajoInputDto CrearDto(
            int? id = null,
            int idCampo = 1,
            int? idLote = 1,
            TipoActividadEnum tipoLabor = TipoActividadEnum.Pulverizacion,
            DateOnly? fecha = null,
            string? observaciones = "Aplicar temprano",
            string? condiciones = "Viento < 10 km/h",
            params OrdenTrabajoDetalleDto[] detalles)
        {
            return new OrdenTrabajoInputDto
            {
                Id = id ?? 0,
                IdCampo = idCampo,
                IdLote = idLote,
                TipoLabor = tipoLabor,
                FechaPlanificada = fecha ?? new DateOnly(2026, 12, 26),
                Observaciones = observaciones,
                CondicionesTecnicas = condiciones,
                Detalles = detalles.Length > 0
                    ? detalles.ToList()
                    : new List<OrdenTrabajoDetalleDto>
                    {
                        new()
                        {
                            IdProducto = 1,
                            Dosis = 2.5m,
                            Unidad = "L",
                            IdDeposito = 1,
                            Observacion = "Detalle"
                        }
                    }
            };
        }

        private async Task<OrdenTrabajoDto> CrearOrdenAsync(
            OrdenTrabajoService servicio,
            OrdenTrabajoInputDto? dto = null)
        {
            var resultado = await servicio.CrearAsync(dto ?? CrearDto());
            Assert.True(resultado.Success, resultado.ErrorMessage);
            return resultado.Data!;
        }

        private async Task<(OrdenTrabajoDto Orden, string Token, CrearEnlaceOrdenTrabajoDto Enlace)> CrearOrdenConEnlaceAsync(
            OrdenTrabajoService servicio,
            bool permiteConfirmar = true,
            OrdenTrabajoInputDto? dto = null)
        {
            var orden = await CrearOrdenAsync(servicio, dto);
            var enlace = await servicio.CrearEnlaceAsync(orden.Id, permiteConfirmar, 10);
            Assert.True(enlace.Success, enlace.ErrorMessage);
            return (orden, enlace.Data!.Token, enlace.Data);
        }

        // ============================================================
        // CRUD y validaciones
        // ============================================================

        [Fact]
        public async Task CrearAsync_Valido_CreaOrdenEnBorradorConDetallesYAuditoria()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var resultado = await servicio.CrearAsync(CrearDto());

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var orden = resultado.Data!;
            Assert.True(orden.Id > 0);
            Assert.Equal(1, orden.IdCampania);
            Assert.Equal("Campaña 2026/27", orden.CampaniaNombre);
            Assert.Equal(1, orden.IdCampo);
            Assert.Equal("Campo Norte", orden.CampoNombre);
            Assert.Equal(1, orden.IdLote);
            Assert.Equal("Lote 1", orden.LoteNombre);
            Assert.Equal(TipoActividadEnum.Pulverizacion, orden.TipoLabor);
            Assert.Equal("Pulverizacion", orden.TipoLaborNombre);
            Assert.Equal(EstadoOrdenTrabajo.Borrador, orden.Estado);
            Assert.Equal("Borrador", orden.EstadoNombre);
            Assert.Equal(new DateOnly(2026, 12, 26), orden.FechaPlanificada);
            Assert.Equal("Aplicar temprano", orden.Observaciones);
            Assert.Equal("Viento < 10 km/h", orden.CondicionesTecnicas);
            Assert.Equal(1, orden.IdUsuarioResponsable);
            Assert.Single(orden.Detalles);
            Assert.Equal(1, orden.Detalles[0].IdProducto);
            Assert.Equal(2.5m, orden.Detalles[0].Dosis);
            Assert.Equal("L", orden.Detalles[0].Unidad);
            Assert.Equal(1, orden.Detalles[0].IdDeposito);

            var entidad = await DbContext.OrdenesTrabajo.AsNoTracking().SingleAsync();
            Assert.Equal(1, entidad.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, entidad.RegistrationUser);
            Assert.NotNull(entidad.RegistrationDate);
            var detalle = await DbContext.OrdenesTrabajoDetalle.AsNoTracking().SingleAsync();
            Assert.Equal(1, detalle.IdLicencia);
            Assert.Equal(entidad.Id, detalle.IdOrdenTrabajo);
            Assert.Equal(TestUserAuth.UserName, detalle.RegistrationUser);
        }

        [Fact]
        public async Task CrearAsync_SinCampaniaActiva_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns((int?)null);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("testuser");
            userContext.SetupGet(u => u.User).Returns(TestUserAuth);
            var servicio = CrearServicio(userContext: userContext.Object);

            var resultado = await servicio.CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campaña activa", resultado.ErrorMessage);
        }

        [Theory]
        [InlineData(EstadosCamapaña.Finalizada)]
        [InlineData(EstadosCamapaña.Cancelada)]
        public async Task CrearAsync_CampaniaCerrada_DevuelveValidacion(EstadosCamapaña estado)
        {
            await SembrarBaseAsync();
            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = estado;
            await DbContext.SaveChangesAsync();

            var resultado = await CrearServicio().CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("finalizada o cancelada", resultado.ErrorMessage);
        }

        [Fact]
        public async Task CrearAsync_Nulo_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var resultado = await CrearServicio().CrearAsync(null!);
            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task CrearAsync_CamposEscalaresInvalidos_DevuelvenValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var tipo = await servicio.CrearAsync(CrearDto(tipoLabor: (TipoActividadEnum)99));
            Assert.False(tipo.Success);
            Assert.Contains("tipo de labor", tipo.ErrorMessage);

            var fecha = await servicio.CrearAsync(CrearDto(fecha: DateOnly.MinValue));
            Assert.False(fecha.Success);
            Assert.Contains("fecha planificada", fecha.ErrorMessage);

            var obs = await servicio.CrearAsync(CrearDto(observaciones: new string('o', 2001)));
            Assert.False(obs.Success);
            Assert.Contains("observaciones", obs.ErrorMessage);

            var cond = await servicio.CrearAsync(CrearDto(condiciones: new string('c', 1001)));
            Assert.False(cond.Success);
            Assert.Contains("condiciones técnicas", cond.ErrorMessage);

            var campo = await servicio.CrearAsync(CrearDto(idCampo: 2, idLote: null));
            Assert.False(campo.Success);
            Assert.Contains("campo", campo.ErrorMessage);

            var loteCero = await servicio.CrearAsync(CrearDto(idLote: 0));
            Assert.False(loteCero.Success);
            Assert.Contains("lote", loteCero.ErrorMessage);

            var loteAjeno = await servicio.CrearAsync(CrearDto(idCampo: 1, idLote: 2));
            Assert.False(loteAjeno.Success);
            Assert.Contains("lote", loteAjeno.ErrorMessage);

            var loteOtraCampania = await servicio.CrearAsync(CrearDto(idCampo: 1, idLote: 3));
            Assert.False(loteOtraCampania.Success);
            Assert.Contains("lote", loteOtraCampania.ErrorMessage);
        }

        [Fact]
        public async Task CrearAsync_DetallesInvalidosYReferenciasAjenas_DevuelvenValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var sinDetalle = CrearDto();
            sinDetalle.Detalles = new List<OrdenTrabajoDetalleDto> { null! };
            var rNulo = await servicio.CrearAsync(sinDetalle);
            Assert.False(rNulo.Success);
            Assert.Contains("detalle", rNulo.ErrorMessage);

            var prodAjeno = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 2,
                Dosis = 1m
            }));
            Assert.False(prodAjeno.Success);
            Assert.Contains("producto", prodAjeno.ErrorMessage);

            var prodCero = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 0,
                Dosis = 1m
            }));
            Assert.False(prodCero.Success);
            Assert.Contains("producto", prodCero.ErrorMessage);

            var sinProductoNiTexto = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                Dosis = 1m
            }));
            Assert.False(sinProductoNiTexto.Success);
            Assert.Contains("producto o un texto", sinProductoNiTexto.ErrorMessage);

            var textoLargo = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                ProductoTexto = new string('p', 201)
            }));
            Assert.False(textoLargo.Success);
            Assert.Contains("200", textoLargo.ErrorMessage);

            var dosisCero = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 0m
            }));
            Assert.False(dosisCero.Success);
            Assert.Contains("dosis", dosisCero.ErrorMessage);

            var unidadLarga = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Unidad = new string('u', 31)
            }));
            Assert.False(unidadLarga.Success);
            Assert.Contains("unidad", unidadLarga.ErrorMessage);

            var depositoAjeno = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                IdDeposito = 2
            }));
            Assert.False(depositoAjeno.Success);
            Assert.Contains("depósito", depositoAjeno.ErrorMessage);

            var depositoCero = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                IdDeposito = 0
            }));
            Assert.False(depositoCero.Success);
            Assert.Contains("depósito", depositoCero.ErrorMessage);

            var obsLarga = await servicio.CrearAsync(CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Observacion = new string('o', 501)
            }));
            Assert.False(obsLarga.Success);
            Assert.Contains("observación del detalle", obsLarga.ErrorMessage);
        }

        [Fact]
        public async Task CrearAsync_SinCampaniaEnBase_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            await EliminarAsync(DbContext.Campanias.Where(c => c.Id == 1));

            var resultado = await CrearServicio().CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Contains("campaña activa", resultado.ErrorMessage);
        }

        [Fact]
        public async Task CrearAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.CrearAsync(CrearDto());

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ListarAsync_FiltraCampaniaYAislaPorLicencia()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            await CrearOrdenAsync(servicio, CrearDto(fecha: new DateOnly(2026, 12, 20)));
            await CrearOrdenAsync(servicio, CrearDto(fecha: new DateOnly(2026, 12, 22)));

            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 50,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                IdLote = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 51,
                IdLicencia = 1,
                IdCampania = 3,
                IdCampo = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });

            var resultado = await servicio.ListarAsync();

            Assert.True(resultado.Success);
            Assert.Equal(2, resultado.Data.Count);
            Assert.Equal(new DateOnly(2026, 12, 22), resultado.Data[0].FechaPlanificada);
            Assert.Equal(new DateOnly(2026, 12, 20), resultado.Data[1].FechaPlanificada);
            Assert.All(resultado.Data, o => Assert.Equal(1, o.IdCampania));
        }

        [Fact]
        public async Task ListarAsync_SinCampaniaActiva_DevuelveVacio()
        {
            await SembrarBaseAsync();
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns((int?)null);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("testuser");
            userContext.SetupGet(u => u.User).Returns(TestUserAuth);

            var resultado = await CrearServicio(userContext: userContext.Object).ListarAsync();

            Assert.True(resultado.Success);
            Assert.Empty(resultado.Data);
        }

        [Fact]
        public async Task ListarAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.ListarAsync();

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ObtenerAsync_PropiaYAjenaONoEncontrada()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 60,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                IdLote = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });

            var propia = await servicio.ObtenerAsync(orden.Id);
            Assert.True(propia.Success);
            Assert.Equal(orden.Id, propia.Data!.Id);
            Assert.Single(propia.Data.Detalles);

            var ajena = await servicio.ObtenerAsync(60);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var inexistente = await servicio.ObtenerAsync(9999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task ObtenerAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.ObtenerAsync(1);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task EditarAsync_ReemplazaDetallesEnBorradorYEnviadaPeroNoConfirmada()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);

            var edicion = await servicio.EditarAsync(CrearDto(
                id: orden.Id,
                observaciones: "Editada",
                condiciones: "Nuevas condiciones",
                detalles: new[]
                {
                    new OrdenTrabajoDetalleDto { ProductoTexto = "Coadyuvante", Dosis = 1m, Unidad = "L" },
                    new OrdenTrabajoDetalleDto { IdProducto = 1, Dosis = 3m, IdDeposito = 1 }
                }));

            Assert.True(edicion.Success, edicion.ErrorMessage);
            Assert.Equal("Editada", edicion.Data!.Observaciones);
            Assert.Equal("Nuevas condiciones", edicion.Data.CondicionesTecnicas);
            Assert.Equal(2, edicion.Data.Detalles.Count);
            Assert.Equal(2, await DbContext.OrdenesTrabajoDetalle.CountAsync());

            Assert.True((await servicio.EnviarAsync(orden.Id)).Success);
            var edicionEnviada = await servicio.EditarAsync(CrearDto(id: orden.Id, observaciones: "Enviada editada"));
            Assert.True(edicionEnviada.Success);
            Assert.Equal("Enviada editada", edicionEnviada.Data!.Observaciones);

            DbContext.ChangeTracker.Clear();
            var entidad = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == orden.Id);
            entidad.Estado = EstadoOrdenTrabajo.Confirmada;
            await DbContext.SaveChangesAsync();

            var confirmada = await servicio.EditarAsync(CrearDto(id: orden.Id));
            Assert.False(confirmada.Success);
            Assert.Contains("Borrador o Enviada", confirmada.ErrorMessage);
        }

        [Fact]
        public async Task EditarAsync_Invalida_DevuelveValidacionONotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);

            var nula = await servicio.EditarAsync(null!);
            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);

            var sinId = await servicio.EditarAsync(CrearDto(id: 0));
            Assert.False(sinId.Success);

            var inexistente = await servicio.EditarAsync(CrearDto(id: 999));
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 61,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                IdLote = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });
            var ajena = await servicio.EditarAsync(CrearDto(id: 61));
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var invalida = await servicio.EditarAsync(CrearDto(id: orden.Id, idCampo: 2, idLote: null));
            Assert.False(invalida.Success);
            Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);

            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            await DbContext.SaveChangesAsync();
            var cerrada = await servicio.EditarAsync(CrearDto(id: orden.Id));
            Assert.False(cerrada.Success);
            Assert.Contains("finalizada o cancelada", cerrada.ErrorMessage);
        }

        [Fact]
        public async Task EditarAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.EditarAsync(CrearDto(id: 1));

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task TransicionesDeEstado_ValidasEInvalidas()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var o1 = await CrearOrdenAsync(servicio);
            var enviada = await servicio.EnviarAsync(o1.Id);
            Assert.True(enviada.Success);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, enviada.Data!.Estado);

            var reenviar = await servicio.EnviarAsync(o1.Id);
            Assert.False(reenviar.Success);
            Assert.Contains("Borrador", reenviar.ErrorMessage);

            var cancelada = await servicio.CancelarAsync(o1.Id);
            Assert.True(cancelada.Success);
            Assert.Equal(EstadoOrdenTrabajo.Cancelada, cancelada.Data!.Estado);

            var recancelar = await servicio.CancelarAsync(o1.Id);
            Assert.False(recancelar.Success);

            var o2 = await CrearOrdenAsync(servicio);
            Assert.True((await servicio.EnviarAsync(o2.Id)).Success);
            var vencida = await servicio.VencerAsync(o2.Id);
            Assert.True(vencida.Success);
            Assert.Equal(EstadoOrdenTrabajo.Vencida, vencida.Data!.Estado);
            Assert.False((await servicio.VencerAsync(o2.Id)).Success);
            Assert.False((await servicio.EnviarAsync(o2.Id)).Success);

            var o3 = await CrearOrdenAsync(servicio);
            Assert.True((await servicio.CancelarAsync(o3.Id)).Success);
            var vencerBorrador = await servicio.VencerAsync(o3.Id);
            Assert.False(vencerBorrador.Success);

            foreach (var inexistente in new[]
                     {
                         await servicio.EnviarAsync(999),
                         await servicio.CancelarAsync(999),
                         await servicio.VencerAsync(999)
                     })
            {
                Assert.False(inexistente.Success);
                Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            }
        }

        [Fact]
        public async Task EnviarAsync_CampaniaCerradaOInexistente_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);
            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Cancelada;
            await DbContext.SaveChangesAsync();

            var resultado = await servicio.EnviarAsync(orden.Id);
            Assert.False(resultado.Success);
            Assert.Contains("finalizada o cancelada", resultado.ErrorMessage);

            await EliminarAsync(DbContext.Campanias.Where(c => c.Id == 1));
            var sinCampania = await servicio.EnviarAsync(orden.Id);
            Assert.False(sinCampania.Success);
        }

        [Fact]
        public async Task EnviarCancelarVencer_CuandoFallaBase_DevuelvenDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            Assert.Equal("DATABASE_ERROR", (await servicio.EnviarAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.CancelarAsync(1)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.VencerAsync(1)).ErrorCode);
        }

        // ============================================================
        // Enlaces públicos
        // ============================================================

        [Fact]
        public async Task CrearEnlace_GeneraTokenHashSha256UrlYExpiraConfigurada()
        {
            await SembrarBaseAsync();
            var config = CrearConfig(
                ("App:PublicBaseUrl", "https://app.test/"),
                ("OrdenTrabajo:ExpiracionDias", "10"));
            var servicio = CrearServicio(configuration: config);
            var orden = await CrearOrdenAsync(servicio);

            var antes = TimeHelper.GetArgentinaTime();
            var resultado = await servicio.CrearEnlaceAsync(orden.Id, permiteConfirmar: true, diasVigencia: null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var enlace = resultado.Data!;
            Assert.Equal(10, enlace.DiasVigencia);
            Assert.True(enlace.PermiteConfirmar);
            Assert.Equal($"https://app.test/OrdenTrabajo/Ver/{enlace.Token}", enlace.Url);
            Assert.Matches("^[A-Za-z0-9_-]{43}$", enlace.Token);
            Assert.InRange(enlace.FechaExpiracion, antes.AddDays(10).AddSeconds(-5), antes.AddDays(10).AddSeconds(60));

            var entidad = await DbContext.EnlacesOrdenTrabajo.AsNoTracking().SingleAsync();
            Assert.Equal(1, entidad.IdLicencia);
            Assert.Equal(orden.Id, entidad.IdOrdenTrabajo);
            Assert.Equal(HashToken(enlace.Token), entidad.TokenHash);
            Assert.NotEqual(enlace.Token, entidad.TokenHash);
            Assert.Equal(64, entidad.TokenHash.Length);
            Assert.True(entidad.PermiteConfirmar);
            Assert.False(entidad.Revocado);
            Assert.Equal(TestUserAuth.UserName, entidad.RegistrationUser);

            var ordenRecargada = await servicio.ObtenerAsync(orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, ordenRecargada.Data!.Estado);
        }

        [Fact]
        public async Task CrearEnlace_ConfigDefaultEInvalidaUsa15DiasEInvalidaDiasExplicitos()
        {
            await SembrarBaseAsync();
            var orden = await CrearOrdenAsync(CrearServicio());

            var sinConfig = CrearServicio(CrearConfig(("App:PublicBaseUrl", "https://app.test")));
            var r1 = await sinConfig.CrearEnlaceAsync(orden.Id, true, null);
            Assert.True(r1.Success);
            Assert.Equal(15, r1.Data!.DiasVigencia);

            var configInvalida = CrearServicio(CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "400")));
            var r2 = await configInvalida.CrearEnlaceAsync(orden.Id, true, null);
            Assert.True(r2.Success);
            Assert.Equal(15, r2.Data!.DiasVigencia);

            var configTexto = CrearServicio(CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "abc")));
            var r3 = await configTexto.CrearEnlaceAsync(orden.Id, true, null);
            Assert.True(r3.Success);
            Assert.Equal(15, r3.Data!.DiasVigencia);

            foreach (var dias in new[] { 0, 366 })
            {
                var invalido = await sinConfig.CrearEnlaceAsync(orden.Id, true, dias);
                Assert.False(invalido.Success);
                Assert.Contains("entre 1 y 365", invalido.ErrorMessage);
            }
        }

        [Fact]
        public async Task CrearEnlace_SinBaseUrlDevuelveConfiguracionYValidaOrdenYCampania()
        {
            await SembrarBaseAsync();
            var orden = await CrearOrdenAsync(CrearServicio());

            var sinUrl = CrearServicio(CrearConfig(("App:PublicBaseUrl", "no-es-url")));
            var rUrl = await sinUrl.CrearEnlaceAsync(orden.Id, true, 5);
            Assert.False(rUrl.Success);
            Assert.Equal("CONFIGURATION_ERROR", rUrl.ErrorCode);

            var servicio = CrearServicio();
            var inexistente = await servicio.CrearEnlaceAsync(999, true, 5);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 70,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                IdLote = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });
            Assert.Equal("NOT_FOUND", (await servicio.CrearEnlaceAsync(70, true, 5)).ErrorCode);

            var cancelada = await CrearOrdenAsync(servicio);
            Assert.True((await servicio.CancelarAsync(cancelada.Id)).Success);
            var rCancelada = await servicio.CrearEnlaceAsync(cancelada.Id, true, 5);
            Assert.False(rCancelada.Success);
            Assert.Contains("cancelada", rCancelada.ErrorMessage);

            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            await DbContext.SaveChangesAsync();
            var rCampania = await servicio.CrearEnlaceAsync(orden.Id, true, 5);
            Assert.False(rCampania.Success);
            Assert.Contains("finalizada o cancelada", rCampania.ErrorMessage);
        }

        [Fact]
        public async Task CrearEnlace_CuandoFallaBase_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.CrearEnlaceAsync(1, true, 5);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ListarEnlacesYRevocar_EstadosYAislamiento()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);

            var activo = await servicio.CrearEnlaceAsync(orden.Id, true, 15);
            var expirado = await servicio.CrearEnlaceAsync(orden.Id, false, 15);
            var revocado = await servicio.CrearEnlaceAsync(orden.Id, true, 15);
            Assert.True(activo.Success && expirado.Success && revocado.Success);

            var enlaceExpirado = await DbContext.EnlacesOrdenTrabajo.FirstAsync(e => e.Id == expirado.Data!.Id);
            enlaceExpirado.FechaExpiracion = TimeHelper.GetArgentinaTime().AddDays(-1);
            await DbContext.SaveChangesAsync();

            var enlaceRevocado = await DbContext.EnlacesOrdenTrabajo.FirstAsync(e => e.Id == revocado.Data!.Id);
            enlaceRevocado.Revocado = true;
            await DbContext.SaveChangesAsync();

            var lista = await servicio.ListarEnlacesAsync(orden.Id);
            Assert.True(lista.Success);
            Assert.Equal(3, lista.Data!.Count);
            Assert.Contains(lista.Data, e => e.Estado == "Activo" && e.PermiteConfirmar);
            Assert.Contains(lista.Data, e => e.Estado == "Expirado" && !e.PermiteConfirmar);
            Assert.Contains(lista.Data, e => e.Estado == "Revocado");

            var ordenInexistente = await servicio.ListarEnlacesAsync(999);
            Assert.False(ordenInexistente.Success);
            Assert.Equal("NOT_FOUND", ordenInexistente.ErrorCode);

            var revocar = await servicio.RevocarEnlaceAsync(activo.Data!.Id);
            Assert.True(revocar.Success);
            var revocarDeNuevo = await servicio.RevocarEnlaceAsync(activo.Data!.Id);
            Assert.True(revocarDeNuevo.Success);

            var enlace = await DbContext.EnlacesOrdenTrabajo.AsNoTracking().FirstAsync(e => e.Id == activo.Data!.Id);
            Assert.True(enlace.Revocado);

            var revocarInexistente = await servicio.RevocarEnlaceAsync(999);
            Assert.False(revocarInexistente.Success);
            Assert.Equal("NOT_FOUND", revocarInexistente.ErrorCode);
        }

        [Fact]
        public async Task ListarEnlacesYRevocar_CuandoFallaBase_DevuelvenDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var orden = await CrearOrdenAsync(servicio);
            await servicio.CrearEnlaceAsync(orden.Id, true, 5);
            DbContext.Dispose();

            Assert.Equal("DATABASE_ERROR", (await servicio.ListarEnlacesAsync(orden.Id)).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await servicio.RevocarEnlaceAsync(1)).ErrorCode);
        }

        [Fact]
        public async Task ObtenerPublico_ValidoConMarcaYDetallesSENASA()
        {
            await SembrarBaseAsync();
            await SembrarMarcaAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ObtenerPublicoAsync("  " + token + "  ");

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var dto = resultado.Data!;
            Assert.Equal(token, dto.Token);
            Assert.Equal(orden.Id, dto.IdOrdenTrabajo);
            Assert.Equal(1, dto.IdCampania);
            Assert.Equal("Campaña 2026/27", dto.NombreCampania);
            Assert.Equal("Campo Norte", dto.NombreCampo);
            Assert.Equal("Lote 1", dto.NombreLote);
            Assert.Equal(TipoActividadEnum.Pulverizacion, dto.TipoLabor);
            Assert.Equal("Pulverizacion", dto.TipoLaborNombre);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, dto.Estado);
            Assert.True(dto.PermiteConfirmar);
            Assert.True(dto.PuedeConfirmar);
            Assert.False(dto.Confirmada);
            Assert.False(dto.Cancelada);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), dto.FechaActual);
            Assert.Equal("Asesor Agro", dto.Marca.NombreComercial);
            Assert.Equal("asesor@test.local", dto.Marca.EmailContacto);
            Assert.Equal("+54 11 5555-1234", dto.Marca.TelefonoContacto);
            Assert.StartsWith("data:image/png;base64,", dto.Marca.LogoDataUri);
            var detalle = Assert.Single(dto.Detalles);
            Assert.Equal("Glifosato", detalle.Producto);
            Assert.Equal(2.5m, detalle.Dosis);
            Assert.Equal("L", detalle.Unidad);
            Assert.Equal("SENASA-123", detalle.RegistroSENASA);
            Assert.Equal("Glifosato sal potásica", detalle.PrincipioActivo);
            Assert.Equal(14, detalle.CarenciaDias);
            Assert.Equal(24, detalle.PeriodoReingresoHoras);

            var enlace = await DbContext.EnlacesOrdenTrabajo.AsNoTracking().SingleAsync();
            Assert.NotNull(enlace.UltimoAcceso);
        }

        [Fact]
        public async Task ObtenerPublico_PlanGratuitoOSinMarcaNoDevuelveMarca()
        {
            await SembrarBaseAsync(esPlanGratuito: true);
            await SembrarMarcaAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ObtenerPublicoAsync(token);

            Assert.True(resultado.Success);
            Assert.Null(resultado.Data!.Marca.NombreComercial);
            Assert.Null(resultado.Data.Marca.LogoDataUri);
        }

        [Fact]
        public async Task ObtenerPublico_SoloVerYEstadosConfirmadaCancelada()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio, permiteConfirmar: false);

            var soloVer = await servicio.ObtenerPublicoAsync(token);
            Assert.True(soloVer.Success);
            Assert.False(soloVer.Data!.PermiteConfirmar);
            Assert.False(soloVer.Data.PuedeConfirmar);

            var entidad = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == orden.Id);
            entidad.Estado = EstadoOrdenTrabajo.Confirmada;
            entidad.FechaConfirmacion = TimeHelper.GetArgentinaTime();
            entidad.ObservacionesConfirmacion = "Listo";
            await DbContext.SaveChangesAsync();

            var confirmada = await servicio.ObtenerPublicoAsync(token);
            Assert.True(confirmada.Success);
            Assert.True(confirmada.Data!.Confirmada);
            Assert.False(confirmada.Data.PuedeConfirmar);
            Assert.Equal("Listo", confirmada.Data.ObservacionesConfirmacion);

            var ordenCancelada = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == orden.Id);
            ordenCancelada.Estado = EstadoOrdenTrabajo.Cancelada;
            await DbContext.SaveChangesAsync();
            var cancelada = await servicio.ObtenerPublicoAsync(token);
            Assert.True(cancelada.Success);
            Assert.True(cancelada.Data!.Cancelada);

            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            ordenCancelada.Estado = EstadoOrdenTrabajo.Enviada;
            await DbContext.SaveChangesAsync();
            var campaniaCerrada = await servicio.ObtenerPublicoAsync(token);
            Assert.True(campaniaCerrada.Success);
            Assert.False(campaniaCerrada.Data!.PuedeConfirmar);
        }

        [Fact]
        public async Task ObtenerPublico_TokenInvalidoExpiradoORevocado_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            foreach (var invalido in new[] { null, "", "   ", "token-inexistente" })
            {
                var r = await servicio.ObtenerPublicoAsync(invalido);
                Assert.False(r.Success);
                Assert.Equal("NOT_FOUND", r.ErrorCode);
                Assert.Equal("El enlace no existe o ya no está disponible.", r.ErrorMessage);
            }

            var enlace = await DbContext.EnlacesOrdenTrabajo.FirstAsync();
            enlace.Revocado = true;
            await DbContext.SaveChangesAsync();
            Assert.Equal("NOT_FOUND", (await servicio.ObtenerPublicoAsync(token)).ErrorCode);

            enlace.Revocado = false;
            enlace.FechaExpiracion = TimeHelper.GetArgentinaTime().AddSeconds(-1);
            await DbContext.SaveChangesAsync();
            Assert.Equal("NOT_FOUND", (await servicio.ObtenerPublicoAsync(token)).ErrorCode);
        }

        [Fact]
        public async Task ObtenerPublico_CuandoFallaBase_DevuelveErrorGenerico()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.ObtenerPublicoAsync("algo");

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
            Assert.Equal("El enlace no existe o ya no está disponible.", resultado.ErrorMessage);
        }

        // ============================================================
        // Confirmación y generación de labor
        // ============================================================

        [Fact]
        public async Task ConfirmarAsync_GeneraLaborConsumoStockYEsIdempotente()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                FechaReal = new DateOnly(2026, 12, 27),
                Observaciones = "  Ejecutado completo  "
            });

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.False(resultado.Data!.YaConfirmada);
            Assert.Equal(EstadoOrdenTrabajo.Confirmada, resultado.Data.Estado);
            Assert.True(resultado.Data.IdLaborGenerada > 0);
            Assert.NotNull(resultado.Data.FechaConfirmacion);
            Assert.Equal("Ejecutado completo", resultado.Data.ObservacionesConfirmacion);

            var ordenEntidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Confirmada, ordenEntidad.Estado);
            Assert.Equal(resultado.Data.IdLaborGenerada, ordenEntidad.IdLaborGenerada);
            Assert.Equal("Ejecutado completo", ordenEntidad.ObservacionesConfirmacion);
            Assert.NotNull(ordenEntidad.FechaConfirmacion);

            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Equal(resultado.Data.IdLaborGenerada, labor.Id);
            Assert.Equal(1, labor.IdLicencia);
            Assert.Equal(1, labor.IdCampania);
            Assert.Equal(1, labor.IdLote);
            Assert.Equal(1, labor.IdCicloCultivo);
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, labor.IdTipoActividad);
            Assert.Equal(2.5m, labor.Dosis);
            Assert.Equal(1, labor.IdUnidadDosis);
            Assert.Equal(1, labor.IdProductoStock);
            Assert.Equal(2.5m, labor.CantidadProductoStock);
            Assert.Equal(1, labor.IdDepositoStock);
            Assert.Equal(1, labor.IdUsuario);
            Assert.Equal((int)Monedas.Peso, labor.IdMoneda);
            Assert.Equal("Admin Test", labor.RegistrationUser);
            Assert.Contains("Ejecutado completo", labor.Observacion);
            Assert.Equal(new DateTime(2026, 12, 27), labor.Fecha);

            var movimiento = await DbContext.MovimientosStock.AsNoTracking().SingleAsync();
            Assert.Equal(TipoMovimientoStockEnum.Consumo, movimiento.Tipo);
            Assert.Equal(-2.5m, movimiento.Cantidad);
            Assert.Equal(labor.Id, movimiento.IdLabor);
            Assert.Equal((int)TipoActividadEnum.Pulverizacion, movimiento.IdTipoActividad);
            Assert.Equal(1, movimiento.IdLicencia);
            Assert.Equal((int)Monedas.Peso, movimiento.IdMoneda);
            Assert.Equal(new DateOnly(2026, 12, 27), movimiento.Fecha);

            var stock = await DbContext.StocksProductoDeposito.AsNoTracking().SingleAsync();
            Assert.Equal(-2.5m, stock.Cantidad);
            Assert.Equal(1, stock.IdLicencia);

            var enlace = await DbContext.EnlacesOrdenTrabajo.AsNoTracking().SingleAsync();
            Assert.NotNull(enlace.UltimoAcceso);

            // Reintento idempotente: no duplica labor ni movimiento.
            var reintento = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                FechaReal = new DateOnly(2026, 12, 28),
                Observaciones = "Otra observación"
            });

            Assert.True(reintento.Success);
            Assert.True(reintento.Data!.YaConfirmada);
            Assert.Equal(resultado.Data.IdLaborGenerada, reintento.Data.IdLaborGenerada);
            Assert.Equal("Ejecutado completo", reintento.Data.ObservacionesConfirmacion);
            Assert.Contains("ya estaba confirmada", reintento.Data.Mensaje, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(1, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_SinDepositoExplicitoUsaDepositoPredeterminado()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 3m,
                Unidad = "L"
            });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Equal(1, labor.IdDepositoStock);
            Assert.Equal(3m, labor.CantidadProductoStock);
        }

        [Fact]
        public async Task ConfirmarAsync_ConDetalleSinProductoNoConsumeStock()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(
                observaciones: null,
                detalles: new OrdenTrabajoDetalleDto
                {
                    ProductoTexto = "Coadyuvante",
                    Observacion = "Sin stock"
                });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Null(labor.IdProductoStock);
            Assert.Null(labor.CantidadProductoStock);
            Assert.Null(labor.IdDepositoStock);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            Assert.Contains("Orden de trabajo #", labor.Observacion);
            Assert.Contains("Coadyuvante", labor.Observacion);
        }

        [Fact]
        public async Task ConfirmarAsync_DosProductosConsumibles_GeneraDosLaboresYDosMovimientos()
        {
            await SembrarBaseAsync();
            await SembrarExtrasMultiProductoAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(
                observaciones: "Aplicación múltiple",
                detalles: new[]
                {
                    new OrdenTrabajoDetalleDto
                    {
                        IdProducto = 1,
                        Dosis = 2.5m,
                        Unidad = "L",
                        IdDeposito = 1,
                        Observacion = "Primero"
                    },
                    new OrdenTrabajoDetalleDto
                    {
                        IdProducto = 3,
                        Dosis = 2m,
                        Unidad = "kg/ha",
                        IdDeposito = 3,
                        Observacion = "Segundo"
                    }
                });
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                FechaReal = new DateOnly(2026, 12, 27),
                Observaciones = "Dos productos"
            });

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(EstadoOrdenTrabajo.Confirmada, resultado.Data!.Estado);

            var labores = await DbContext.Pulverizaciones.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
            Assert.Equal(2, labores.Count);
            Assert.Equal(resultado.Data.IdLaborGenerada, labores[0].Id);
            Assert.All(labores, l =>
            {
                Assert.Equal(1, l.IdLicencia);
                Assert.Equal(1, l.IdCampania);
                Assert.Equal(1, l.IdLote);
                Assert.Equal(1, l.IdCicloCultivo);
                Assert.Equal(new DateTime(2026, 12, 27), l.Fecha);
            });

            Assert.Equal(1, labores[0].IdProductoStock);
            Assert.Equal(2.5m, labores[0].CantidadProductoStock);
            Assert.Equal(1, labores[0].IdDepositoStock);
            Assert.Contains("Glifosato", labores[0].Observacion);
            Assert.Contains("Dos productos", labores[0].Observacion);

            Assert.Equal(3, labores[1].IdProductoStock);
            Assert.Equal(200m, labores[1].CantidadProductoStock);
            Assert.Equal(3, labores[1].IdDepositoStock);
            Assert.Equal(2, labores[1].IdUnidadDosis);
            Assert.Contains("Atrazina", labores[1].Observacion);
            Assert.Contains("Dos productos", labores[1].Observacion);

            var movimientos = await DbContext.MovimientosStock.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Contains(movimientos, m => m.IdProducto == 1
                && m.IdDeposito == 1
                && m.Cantidad == -2.5m
                && m.IdLabor == labores[0].Id
                && m.Tipo == TipoMovimientoStockEnum.Consumo);
            Assert.Contains(movimientos, m => m.IdProducto == 3
                && m.IdDeposito == 3
                && m.Cantidad == -200m
                && m.IdLabor == labores[1].Id
                && m.Tipo == TipoMovimientoStockEnum.Consumo);

            var entidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(labores[0].Id, entidad.IdLaborGenerada);
        }

        [Fact]
        public async Task ConfirmarAsync_SegundoProductoInexistente_NoGeneraLaboresNiConfirma()
        {
            await SembrarBaseAsync();
            await SembrarExtrasMultiProductoAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new[]
            {
                new OrdenTrabajoDetalleDto { IdProducto = 1, Dosis = 2.5m, Unidad = "L", IdDeposito = 1 },
                new OrdenTrabajoDetalleDto { IdProducto = 3, Dosis = 2m, Unidad = "L", IdDeposito = 3 }
            });
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);
            await EliminarAsync(DbContext.Productos.Where(p => p.Id == 3));

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("producto", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            var entidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, entidad.Estado);
            Assert.Null(entidad.IdLaborGenerada);
        }

        [Fact]
        public async Task ConfirmarAsync_SegundoDepositoInexistente_NoGeneraLaboresNiConfirma()
        {
            await SembrarBaseAsync();
            await SembrarExtrasMultiProductoAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new[]
            {
                new OrdenTrabajoDetalleDto { IdProducto = 1, Dosis = 2.5m, Unidad = "L", IdDeposito = 1 },
                new OrdenTrabajoDetalleDto { IdProducto = 3, Dosis = 2m, Unidad = "L", IdDeposito = 3 }
            });
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);
            await EliminarAsync(DbContext.Depositos.Where(d => d.Id == 3));

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("depósito", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            var entidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, entidad.Estado);
            Assert.Null(entidad.IdLaborGenerada);
        }

        [Fact]
        public async Task ConfirmarAsync_ProductoDuplicado_GeneraDosLaboresYDosMovimientos()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new[]
            {
                new OrdenTrabajoDetalleDto { IdProducto = 1, Dosis = 1m, Unidad = "L", IdDeposito = 1 },
                new OrdenTrabajoDetalleDto { IdProducto = 1, Dosis = 2m, Unidad = "L", IdDeposito = 1 }
            });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labores = await DbContext.Pulverizaciones.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
            Assert.Equal(2, labores.Count);
            Assert.All(labores, l => Assert.Equal(1, l.IdProductoStock));
            var movimientos = await DbContext.MovimientosStock.AsNoTracking().ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Contains(movimientos, m => m.Cantidad == -1m);
            Assert.Contains(movimientos, m => m.Cantidad == -2m);
            var stock = await DbContext.StocksProductoDeposito.AsNoTracking().SingleAsync();
            Assert.Equal(-3m, stock.Cantidad);
        }

        [Fact]
        public async Task ConfirmarAsync_ProductoSinDosis_NoConsumeStock()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(observaciones: null, detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = null
            });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Null(labor.IdProductoStock);
            Assert.Null(labor.CantidadProductoStock);
            Assert.Null(labor.IdDepositoStock);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            Assert.Contains("Orden de trabajo #", labor.Observacion);
            Assert.Contains("Glifosato", labor.Observacion);
        }

        [Fact]
        public async Task ConfirmarAsync_ProductoConIdYDosisCero_QuedaEnObservacionSinConsumirStock()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(observaciones: null, detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 1m,
                Unidad = "L",
                IdDeposito = 1
            });
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);
            var detalle = await DbContext.OrdenesTrabajoDetalle.FirstAsync(d => d.IdOrdenTrabajo == orden.Id);
            detalle.Dosis = 0m;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync();
            Assert.Null(labor.IdProductoStock);
            Assert.Null(labor.CantidadProductoStock);
            Assert.Null(labor.IdDepositoStock);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            Assert.Contains("Glifosato", labor.Observacion);
            Assert.Contains("Producto: Glifosato", labor.Observacion);
        }

        [Theory]
        [InlineData(TipoActividadEnum.Cosecha)]
        [InlineData(TipoActividadEnum.Monitoreo)]
        public async Task ConfirmarAsync_TipoSinConsumoConDosProductos_GeneraUnaLaborSinStockConAmbosEnObservacion(
            TipoActividadEnum tipo)
        {
            await SembrarBaseAsync();
            await SembrarExtrasMultiProductoAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(
                tipoLabor: tipo,
                observaciones: "Informe de campo",
                detalles: new[]
                {
                    new OrdenTrabajoDetalleDto
                    {
                        IdProducto = 1,
                        Dosis = 2.5m,
                        Unidad = "L",
                        IdDeposito = 1
                    },
                    new OrdenTrabajoDetalleDto
                    {
                        IdProducto = 3,
                        Dosis = 2m,
                        Unidad = "kg/ha",
                        IdDeposito = 3
                    }
                });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.True(resultado.Data!.IdLaborGenerada > 0);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            Assert.Equal(0, await DbContext.StocksProductoDeposito.CountAsync());

            ILabor labor;
            if (tipo == TipoActividadEnum.Cosecha)
            {
                Assert.Equal(1, await DbContext.Cosechas.CountAsync());
                labor = await DbContext.Cosechas.AsNoTracking().SingleAsync();
            }
            else
            {
                Assert.Equal(1, await DbContext.Monitoreos.CountAsync());
                labor = await DbContext.Monitoreos.AsNoTracking().SingleAsync();
            }

            Assert.Contains("Informe de campo", labor.Observacion);
            Assert.Contains("Glifosato", labor.Observacion);
            Assert.Contains("Atrazina", labor.Observacion);
        }

        [Fact]
        public async Task CrearYEditarAsync_MasDeMaxDetallesPorOrden_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var detalles = Enumerable.Range(1, OrdenTrabajoService.MaxDetallesPorOrden + 1)
                .Select(i => new OrdenTrabajoDetalleDto { ProductoTexto = $"Detalle {i}" })
                .ToList();
            var demasiados = detalles.ToArray();

            var crear = await servicio.CrearAsync(CrearDto(detalles: demasiados));
            Assert.False(crear.Success);
            Assert.Equal("VALIDATION_ERROR", crear.ErrorCode);
            Assert.Contains(OrdenTrabajoService.MaxDetallesPorOrden.ToString(), crear.ErrorMessage);

            var orden = await CrearOrdenAsync(servicio);
            var editar = await servicio.EditarAsync(new OrdenTrabajoInputDto
            {
                Id = orden.Id,
                IdCampo = 1,
                IdLote = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Detalles = demasiados.ToList()
            });
            Assert.False(editar.Success);
            Assert.Equal("VALIDATION_ERROR", editar.ErrorCode);
            Assert.Contains(OrdenTrabajoService.MaxDetallesPorOrden.ToString(), editar.ErrorMessage);

            var exacto = detalles.Take(OrdenTrabajoService.MaxDetallesPorOrden).ToArray();
            var ok = await servicio.CrearAsync(CrearDto(detalles: exacto));
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal(OrdenTrabajoService.MaxDetallesPorOrden, ok.Data!.Detalles.Count);
        }

        [Fact]
        public async Task ObtenerPublico_ConCampoExclusivoDeCliente_UsaMarcaClienteYRespetaPlan()
        {
            await SembrarBaseAsync();
            await SembrarMarcaAsync();
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Cliente Exclusivo",
                Activo = true
            });
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 1,
                IdLicencia = 1,
                IdClienteAsesor = 10,
                NombreComercial = "Marca Cliente",
                EmailContacto = "cliente@test.local",
                TelefonoContacto = "+54 11 4444-0000",
                ColorPrimario = "#0D6EFD",
                ColorSecundario = "#198754",
                TextoPie = "Pie cliente",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v1"
            });
            var campo = await DbContext.Campos.FirstAsync(c => c.Id == 1);
            campo.IdClienteAsesor = 10;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ObtenerPublicoAsync(token);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("Marca Cliente", resultado.Data!.Marca.NombreComercial);
            Assert.Equal("cliente@test.local", resultado.Data.Marca.EmailContacto);
            Assert.Equal("+54 11 4444-0000", resultado.Data.Marca.TelefonoContacto);
            Assert.Equal("#0D6EFD", resultado.Data.Marca.ColorPrimario);
            Assert.Equal("#198754", resultado.Data.Marca.ColorSecundario);
            Assert.Equal("Pie cliente", resultado.Data.Marca.TextoPie);
            Assert.StartsWith("data:image/png;base64,", resultado.Data.Marca.LogoDataUri);

            // Campo sin cliente exclusivo (campaña compartida): fallback marca de licencia.
            campo = await DbContext.Campos.FirstAsync(c => c.Id == 1);
            campo.IdClienteAsesor = null;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var fallbackLicencia = await servicio.ObtenerPublicoAsync(token);
            Assert.True(fallbackLicencia.Success);
            Assert.Equal("Asesor Agro", fallbackLicencia.Data!.Marca.NombreComercial);
            Assert.Null(fallbackLicencia.Data.Marca.ColorPrimario);
        }

        [Fact]
        public async Task ObtenerPublico_ConMarcaClienteYPlanGratuito_NoExponeMarca()
        {
            await SembrarBaseAsync(esPlanGratuito: true);
            await SembrarMarcaAsync();
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Cliente Exclusivo",
                Activo = true
            });
            await AddTestDataAsync(new MarcaClienteAsesor
            {
                Id = 1,
                IdLicencia = 1,
                IdClienteAsesor = 10,
                NombreComercial = "Marca Cliente",
                ColorPrimario = "#0D6EFD",
                ColorSecundario = "#198754",
                TextoPie = "Pie cliente",
                LogoContenido = PngValido,
                LogoContentType = "image/png",
                LogoVersion = "v1"
            });
            var campo = await DbContext.Campos.FirstAsync(c => c.Id == 1);
            campo.IdClienteAsesor = 10;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ObtenerPublicoAsync(token);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Null(resultado.Data!.Marca.NombreComercial);
            Assert.Null(resultado.Data.Marca.LogoDataUri);
            Assert.Null(resultado.Data.Marca.ColorPrimario);
            Assert.Null(resultado.Data.Marca.TextoPie);
        }

        [Theory]
        [InlineData(TipoActividadEnum.AnalisisSuelo)]
        [InlineData(TipoActividadEnum.Siembra)]
        [InlineData(TipoActividadEnum.Pulverizacion)]
        [InlineData(TipoActividadEnum.Fertilizado)]
        [InlineData(TipoActividadEnum.Riego)]
        [InlineData(TipoActividadEnum.Monitoreo)]
        [InlineData(TipoActividadEnum.Cosecha)]
        [InlineData(TipoActividadEnum.OtrasLabores)]
        [InlineData(TipoActividadEnum.Acopio)]
        public async Task ConfirmarAsync_CreaLaLaborSegunTipoDeTrabajo(TipoActividadEnum tipo)
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(tipoLabor: tipo);
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);

            var resultado = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                Observaciones = "Ok"
            });

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.True(resultado.Data!.IdLaborGenerada > 0);

            var total = tipo switch
            {
                TipoActividadEnum.AnalisisSuelo => await DbContext.AnalisisSuelos.CountAsync(),
                TipoActividadEnum.Siembra => await DbContext.Siembras.CountAsync(),
                TipoActividadEnum.Pulverizacion => await DbContext.Pulverizaciones.CountAsync(),
                TipoActividadEnum.Fertilizado => await DbContext.Fertilizaciones.CountAsync(),
                TipoActividadEnum.Riego => await DbContext.Riegos.CountAsync(),
                TipoActividadEnum.Monitoreo => await DbContext.Monitoreos.CountAsync(),
                TipoActividadEnum.Cosecha => await DbContext.Cosechas.CountAsync(),
                TipoActividadEnum.OtrasLabores => await DbContext.OtrasLabores.CountAsync(),
                _ => await DbContext.Acopios.CountAsync()
            };
            Assert.Equal(1, total);

            var esperaConsumo = tipo is TipoActividadEnum.Siembra
                or TipoActividadEnum.Pulverizacion
                or TipoActividadEnum.Fertilizado;
            Assert.Equal(esperaConsumo ? 1 : 0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_MonitoreoSinCatalogo_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: CrearDto(tipoLabor: TipoActividadEnum.Monitoreo));
            await EliminarAsync(DbContext.Catalogos.AsQueryable());

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Contains("catálogo", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_SinPermisoDeConfirmar_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, permiteConfirmar: false);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("no permite confirmar", resultado.ErrorMessage);
            Assert.Equal(EstadoOrdenTrabajo.Enviada,
                (await DbContext.OrdenesTrabajo.AsNoTracking().SingleAsync()).Estado);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_TokenInvalidoExpiradoORevocado_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            foreach (var invalido in new[] { null, "", " ", "invalido" })
            {
                var r = await servicio.ConfirmarAsync(invalido, null);
                Assert.False(r.Success);
                Assert.Equal("NOT_FOUND", r.ErrorCode);
            }

            var enlace = await DbContext.EnlacesOrdenTrabajo.FirstAsync();
            enlace.Revocado = true;
            await DbContext.SaveChangesAsync();
            Assert.Equal("NOT_FOUND", (await servicio.ConfirmarAsync(token, null)).ErrorCode);

            enlace.Revocado = false;
            enlace.FechaExpiracion = TimeHelper.GetArgentinaTime().AddMinutes(-1);
            await DbContext.SaveChangesAsync();
            Assert.Equal("NOT_FOUND", (await servicio.ConfirmarAsync(token, null)).ErrorCode);
        }

        [Fact]
        public async Task ConfirmarAsync_ObservacionesLargas_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
            {
                Observaciones = new string('o', 1001)
            });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("1000", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_EstadosNoConfirmables_DevuelvenValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            foreach (var estado in new[]
                     {
                         EstadoOrdenTrabajo.Cancelada,
                         EstadoOrdenTrabajo.Vencida,
                         EstadoOrdenTrabajo.Borrador
                     })
            {
                await DbContext.OrdenesOrdenTrabajoSetEstadoAsync(orden.Id, estado);
                var resultado = await servicio.ConfirmarAsync(token, null);
                Assert.False(resultado.Success);
                Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            }
        }

        [Fact]
        public async Task ConfirmarAsync_CampaniaCerrada_NoGeneraLabor()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            await DbContext.SaveChangesAsync();

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("finalizada o cancelada", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(EstadoOrdenTrabajo.Enviada,
                (await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id)).Estado);
        }

        [Fact]
        public async Task ConfirmarAsync_OrdenSinLoteSinCiclo_DevuelvenValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var sinLote = await CrearOrdenConEnlaceAsync(servicio, dto: CrearDto(idLote: null));
            var rSinLote = await servicio.ConfirmarAsync(sinLote.Token, null);
            Assert.False(rSinLote.Success);
            Assert.Contains("lote", rSinLote.ErrorMessage);

            var sinCiclo = await CrearOrdenConEnlaceAsync(CrearServicio());
            await EliminarAsync(DbContext.CicloCultivos.AsQueryable());
            var rSinCiclo = await SinCicloConfirmarAsync(servicio, sinCiclo.Token);
            Assert.False(rSinCiclo.Success);
            Assert.Contains("ciclo de cultivo", rSinCiclo.ErrorMessage);
        }

        private async Task<OperationResult<ConfirmarOrdenTrabajoDto>> SinCicloConfirmarAsync(
            OrdenTrabajoService servicio,
            string token)
        {
            return await servicio.ConfirmarAsync(token, null);
        }

        private async Task EliminarAsync<T>(IQueryable<T> query) where T : class
        {
            DbContext.ChangeTracker.Clear();
            using var _ = TenantAccessor.BeginSystemScope("limpieza de test");
            var items = await query.ToListAsync();
            DbContext.RemoveRange(items);
            await DbContext.SaveChangesAsync();
        }

        [Fact]
        public async Task ConfirmarAsync_LoteNoCoincideConOrden_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);
            var lote = await DbContext.Lotes.FirstAsync(l => l.Id == 1);
            lote.IdCampo = 99;
            await DbContext.SaveChangesAsync();

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Contains("lote", resultado.ErrorMessage);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_ProductoInexistente_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var ordenProducto = await CrearOrdenConEnlaceAsync(servicio);
            await EliminarAsync(DbContext.Productos.Where(p => p.Id == 1));
            var rProducto = await servicio.ConfirmarAsync(ordenProducto.Token, null);
            Assert.False(rProducto.Success);
            Assert.Contains("producto", rProducto.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_DepositoInexistente_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();

            var ordenDeposito = await CrearOrdenConEnlaceAsync(servicio);
            await EliminarAsync(DbContext.Depositos.Where(d => d.Id == 1));
            var rDeposito = await servicio.ConfirmarAsync(ordenDeposito.Token, null);
            Assert.False(rDeposito.Success);
            Assert.Contains("depósito", rDeposito.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_SinDepositoDisponible_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 1m
            });
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio, dto: dto);
            await EliminarAsync(DbContext.Depositos.AsQueryable());

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Contains("depósito", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_SiActividadFalla_RollbackYNoConfirma()
        {
            await SembrarBaseAsync();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("Fallo stock", "DATABASE_ERROR"));
            var servicio = CrearServicio(actividadService: actividad.Object);
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("Fallo stock", resultado.ErrorMessage);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);

            var ordenEntidad = await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id);
            Assert.Equal(EstadoOrdenTrabajo.Enviada, ordenEntidad.Estado);
            Assert.Null(ordenEntidad.IdLaborGenerada);
            Assert.Null(ordenEntidad.FechaConfirmacion);
            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task ConfirmarAsync_SiActividadDevuelveSinId_DevuelveSaveFailed()
        {
            await SembrarBaseAsync();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var servicio = CrearServicio(actividadService: actividad.Object);
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
            Assert.Equal(EstadoOrdenTrabajo.Enviada,
                (await DbContext.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == orden.Id)).Estado);
        }

        [Fact]
        public async Task ConfirmarAsync_ConActividadMockYErrorSinCodigo_UsaValidacion()
        {
            await SembrarBaseAsync();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("", ""));
            var servicio = CrearServicio(actividadService: actividad.Object);
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("No se pudo generar la labor", resultado.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.ConfirmarAsync("token", null);

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarAsync_ResponsableInexistente_UsaAuditoriaGenerica()
        {
            await SembrarBaseAsync();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l => l[0].Id = 321)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var servicio = CrearServicio(actividadService: actividad.Object);
            var (orden, token, _) = await CrearOrdenConEnlaceAsync(servicio);
            var entidad = await DbContext.OrdenesTrabajo.FirstAsync(o => o.Id == orden.Id);
            entidad.IdUsuarioResponsable = 999;
            await DbContext.SaveChangesAsync();

            var resultado = await servicio.ConfirmarAsync(token, null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(321, resultado.Data!.IdLaborGenerada);
        }

        [Fact]
        public async Task ConfirmarAsync_EnParalelo_EsIdempotenteYNoDuplicaLabor()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var (_, token, _) = await CrearOrdenConEnlaceAsync(servicio);

            var laborId = 700;
            var llamadas = 0;
            var actividad = new Mock<IActividadService>();
            actividad.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l =>
                {
                    Interlocked.Increment(ref llamadas);
                    l[0].Id = laborId;
                })
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var factory = GetService<IDbContextFactory<AppDbContext>>();
            var config = CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "15"));
            async Task<OperationResult<ConfirmarOrdenTrabajoDto>> EjecutarAsync()
            {
                await using var contexto = await factory.CreateDbContextAsync();
                var servicioParalelo = new OrdenTrabajoService(
                    new UnitOfWork(contexto),
                    NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                    GetService<IUserContext>(),
                    TenantAccessor,
                    config,
                    actividad.Object);
                return await servicioParalelo.ConfirmarAsync(token, null);
            }

            var resultados = await Task.WhenAll(EjecutarAsync(), EjecutarAsync());

            Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));
            Assert.Equal(1, llamadas);
            Assert.Equal(1, resultados.Count(r => !r.Data!.YaConfirmada));
            Assert.Equal(1, resultados.Count(r => r.Data!.YaConfirmada));
            Assert.All(resultados, r => Assert.Equal(laborId, r.Data!.IdLaborGenerada));
        }

        // ============================================================
        // Export CSV
        // ============================================================

        [Fact]
        public async Task ExportarTrazabilidadCsv_IncluyeSENASAEscapaYFiltraCampaniaYLicencia()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            var dto = CrearDto(observaciones: "Orden; \"especial\"", detalles: new OrdenTrabajoDetalleDto
            {
                IdProducto = 1,
                Dosis = 2.5m,
                Unidad = "L",
                IdDeposito = 1,
                Observacion = "Usar; con \"cuidado\""
            });
            var orden = await CrearOrdenAsync(servicio, dto);

            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 80,
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                IdLote = 2,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });
            await AddTestDataAsync(new OrdenTrabajo
            {
                Id = 81,
                IdLicencia = 1,
                IdCampania = 3,
                IdCampo = 1,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 25),
                Estado = EstadoOrdenTrabajo.Borrador,
                IdUsuarioResponsable = 1
            });

            var resultado = await servicio.ExportarTrazabilidadCsvAsync();

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var lineas = resultado.Data!.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.TrimEnd('\r'))
                .ToList();
            Assert.Equal(2, lineas.Count);
            Assert.StartsWith("Campania;Campo;Lote;FechaPlanificada;FechaConfirmacion;Estado;TipoLabor;Producto;RegistroSENASA", lineas[0]);
            var fila = lineas[1];
            Assert.Contains("Campaña 2026/27;Campo Norte;Lote 1;2026-12-26;;Borrador;Pulverizacion;Glifosato", fila);
            Assert.Contains("SENASA-123;Glifosato sal potásica;14;24;2.5;L;\"Usar; con \"\"cuidado\"\"\";", fila);
            Assert.DoesNotContain("Campaña ajena", resultado.Data);
            Assert.DoesNotContain("Campaña vieja", resultado.Data);
        }

        [Fact]
        public async Task ExportarTrazabilidadCsv_SinCampaniaActivaExportaTodasLasOrdenesDeLaLicencia()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            await CrearOrdenAsync(servicio, CrearDto());
            await CrearOrdenAsync(servicio, CrearDto(detalles: new OrdenTrabajoDetalleDto
            {
                ProductoTexto = "Sin detalle de catálogo"
            }));

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns((int?)null);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("testuser");
            userContext.SetupGet(u => u.User).Returns(TestUserAuth);

            var resultado = await CrearServicio(userContext: userContext.Object).ExportarTrazabilidadCsvAsync();

            Assert.True(resultado.Success);
            Assert.Equal(3, resultado.Data!.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
            Assert.Contains("Sin detalle de catálogo", resultado.Data);
        }

        [Fact]
        public async Task ExportarTrazabilidadCsv_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio();
            DbContext.Dispose();

            var resultado = await servicio.ExportarTrazabilidadCsvAsync();

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ObtenerDiasVigenciaConfigurados_ConValorValidoLoUsa()
        {
            await SembrarBaseAsync();
            var servicio = CrearServicio(CrearConfig(
                ("App:PublicBaseUrl", "https://app.test"),
                ("OrdenTrabajo:ExpiracionDias", "1")));
            var orden = await CrearOrdenAsync(servicio);

            var enlace = await servicio.CrearEnlaceAsync(orden.Id, true, null);

            Assert.True(enlace.Success);
            Assert.Equal(1, enlace.Data!.DiasVigencia);
        }
    }

    internal static class Fase2OrdenTrabajoTestExtensions
    {
        public static async Task OrdenesOrdenTrabajoSetEstadoAsync(
            this AppDbContext context,
            int id,
            EstadoOrdenTrabajo estado)
        {
            var entidad = await context.OrdenesTrabajo.FirstOrDefaultAsync(o => o.Id == id);
            if (entidad != null)
            {
                entidad.Estado = estado;
                await context.SaveChangesAsync();
            }
        }
    }
}
