using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ImportacionMapaTests : ServiceTestBase
    {
        private sealed class UnitOfWorkQueFalla : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly HashSet<int> _fallas;
            private int _llamadas;

            public UnitOfWorkQueFalla(IUnitOfWork inner, params int[] fallas)
            {
                _inner = inner;
                _fallas = new HashSet<int>(fallas);
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_fallas.Contains(_llamadas))
                    throw new InvalidOperationException("Falla simulada de guardado.");

                return _inner.SaveAsync();
            }
        }

        private static IConfiguration CrearConfig(Dictionary<string, string?>? valores = null)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores ?? new Dictionary<string, string?>())
                .Build();
        }

        private ImportacionMapaService CrearServicio(
            IUserContext? user = null,
            IConfiguration? config = null,
            IUnitOfWork? unitOfWork = null)
        {
            return new ImportacionMapaService(
                unitOfWork ?? GetService<IUnitOfWork>(),
                user ?? GetService<IUserContext>(),
                config ?? CrearConfig(),
                NullLogger<ImportacionMapaService>.Instance);
        }

        private static IUserContext CrearUser(
            int? licencia = 1,
            int? campania = 1,
            int idUsuario = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IdUsuario).Returns(idUsuario);
            mock.SetupGet(u => u.UserName).Returns("importador");
            return mock.Object;
        }

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                Nombre = "Otra",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });

            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });

            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote Ajeno", IdCampo = 2, IdCampania = 2, IdLicencia = 2 });
            await AddTestDataAsync(new Lote { Id = 4, Nombre = "Lote Otra Campaña", IdCampo = 1, IdCampania = 3, IdLicencia = 1 });
        }

        [Fact]
        public void Configuracion_LeeLimitesYUsaDefaults()
        {
            var defaults = CrearServicio();
            Assert.Equal(2 * 1024 * 1024, defaults.MaxBytes);
            Assert.Equal(5000, defaults.MaxFilas);

            var configurado = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxBytes"] = "2048",
                ["ImportacionMapa:MaxFilas"] = "10"
            }));
            Assert.Equal(2048, configurado.MaxBytes);
            Assert.Equal(10, configurado.MaxFilas);

            foreach (var (bytes, filas) in new[]
            {
                ("abc", "xyz"), ("100", "0"), ("999999999", "999999999"), ("-5", "-1")
            })
            {
                var invalido = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
                {
                    ["ImportacionMapa:MaxBytes"] = bytes,
                    ["ImportacionMapa:MaxFilas"] = filas
                }));
                Assert.Equal(2 * 1024 * 1024, invalido.MaxBytes);
                Assert.Equal(5000, invalido.MaxFilas);
            }
        }

        [Fact]
        public async Task ProcesarCsvAsync_SinLicenciaOSinCampania_DevuelveError()
        {
            await SembrarBaseAsync();

            var sinLicencia = await CrearServicio(user: CrearUser(licencia: null, campania: 1))
                .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(sinLicencia.Success);
            Assert.Equal("NO_LICENSE", sinLicencia.ErrorCode);

            var sinCampania = await CrearServicio(user: CrearUser(licencia: 1, campania: null))
                .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(sinCampania.Success);
            Assert.Equal("NO_CAMPAIGN", sinCampania.ErrorCode);

            var campaniaInexistente = await CrearServicio(user: CrearUser(licencia: 1, campania: 99))
                .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(campaniaInexistente.Success);
            Assert.Equal("NO_CAMPAIGN", campaniaInexistente.ErrorCode);

            var campaniaAjena = await CrearServicio(user: CrearUser(licencia: 1, campania: 2))
                .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(campaniaAjena.Success);
            Assert.Equal("NO_CAMPAIGN", campaniaAjena.ErrorCode);
            Assert.Equal(0, await DbContext.ImportacionesMapa.CountAsync());
        }

        [Fact]
        public async Task ProcesarCsvAsync_ValidacionesPrevias_PersistenError()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var extension = await service.ProcesarCsvAsync("mapa.xlsx", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(extension.Success);
            Assert.Equal("FORMATO_NO_SOPORTADO", extension.ErrorCode);

            var vacio = await service.ProcesarCsvAsync("mapa.csv", Array.Empty<byte>());
            Assert.False(vacio.Success);
            Assert.Equal("ARCHIVO_VACIO", vacio.ErrorCode);

            var limite = await CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxBytes"] = "1024"
            })).ProcesarCsvAsync("mapa.csv", new byte[1025]);
            Assert.False(limite.Success);
            Assert.Equal("LIMITE_EXCEDIDO", limite.ErrorCode);

            var errores = await DbContext.ImportacionesMapa.AsNoTracking().OrderBy(i => i.Id).ToListAsync();
            Assert.Equal(3, errores.Count);
            Assert.All(errores, e =>
            {
                Assert.Equal("Error", e.Estado);
                Assert.Equal("CSV", e.Formato);
                Assert.Equal(1, e.IdCampania);
                Assert.Equal(1, e.IdUsuario);
            });
            Assert.Contains("Formato no soportado", errores[0].MensajeError);
            Assert.Contains("vacío", errores[1].MensajeError);
            Assert.Contains("tamaño máximo", errores[2].MensajeError);
        }

        [Fact]
        public async Task ProcesarCsvAsync_LimiteFilasYErroresDeFormato()
        {
            await SembrarBaseAsync();
            var serviceLimite = CrearServicio(config: CrearConfig(new Dictionary<string, string?>
            {
                ["ImportacionMapa:MaxFilas"] = "2"
            }));

            var limite = await serviceLimite.ProcesarCsvAsync(
                "mapa.csv",
                Utf8("lote;rendimiento\nLote 1;8\nLote 2;7\nLote 1;6"));
            Assert.False(limite.Success);
            Assert.Equal("LIMITE_FILAS", limite.ErrorCode);

            var service = CrearServicio();
            var encabezadoSinLote = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("rendimiento;superficie\n8;10"));
            Assert.False(encabezadoSinLote.Success);
            Assert.Equal("ENCABEZADO_INVALIDO", encabezadoSinLote.ErrorCode);

            var encabezadoRepetido = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;lote\nLote 1;8"));
            Assert.False(encabezadoRepetido.Success);
            Assert.Equal("ENCABEZADO_INVALIDO", encabezadoRepetido.ErrorCode);

            var comillas = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;rendimiento\n\"Lote 1;8"));
            Assert.False(comillas.Success);
            Assert.Equal("FORMATO_INVALIDO", comillas.ErrorCode);

            var soloEncabezado = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;rendimiento\n\n"));
            Assert.False(soloEncabezado.Success);
            Assert.Equal("ARCHIVO_VACIO", soloEncabezado.ErrorCode);

            var soloBlancos = await service.ProcesarCsvAsync("mapa.csv", Utf8("\r\n \r\n"));
            Assert.False(soloBlancos.Success);
            Assert.Equal("ARCHIVO_VACIO", soloBlancos.ErrorCode);

            var columnas = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8(string.Join(";", Enumerable.Repeat("x", 40)) + "\n" + "Lote 1;8"));
            Assert.False(columnas.Success);
            Assert.Equal("FORMATO_INVALIDO", columnas.ErrorCode);
        }

        [Fact]
        public async Task ProcesarCsvAsync_ConEncabezadoYComillas_ImportaYPersiste()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var csv = "lote;rendimiento;superficie;cultivo;fecha;observacion\r\n" +
                      "Lote 1;8,5;12,5;Soja;20/12/2026;\"Obs; con \"\"comillas\"\"\"\r\n" +
                      "2;7.25;10;Maíz;2026-12-21;ok\r\n" +
                      "\r\n";

            var result = await service.ProcesarCsvAsync("mapa.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var resumen = result.Data!;
            Assert.Equal("Listo", resumen.Estado);
            Assert.Equal(2, resumen.FilasProcesadas);
            Assert.Equal(2, resumen.Importadas);
            Assert.Equal(0, resumen.Omitidas);
            Assert.Equal(0, resumen.Errores);
            Assert.Equal(2, resumen.Resumenes.Count);
            Assert.Equal("Lote 1", resumen.Resumenes[0].Lote);
            Assert.Equal(8.5m, resumen.Resumenes[0].RendimientoPorHa);
            Assert.Equal(12.5m, resumen.Resumenes[0].Superficie);
            Assert.Equal("Soja", resumen.Resumenes[0].Cultivo);
            Assert.Equal(new DateOnly(2026, 12, 20), resumen.Resumenes[0].Fecha);
            Assert.Equal("Obs; con \"comillas\"", resumen.Resumenes[0].Observacion);
            Assert.Equal("Lote 2", resumen.Resumenes[1].Lote);
            Assert.Equal(new DateOnly(2026, 12, 21), resumen.Resumenes[1].Fecha);

            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal(1, importacion.IdLicencia);
            Assert.Equal(1, importacion.IdCampania);
            Assert.Equal("CSV", importacion.Formato);
            Assert.Equal("Listo", importacion.Estado);
            Assert.Null(importacion.MensajeError);
            Assert.Equal(2, importacion.FilasProcesadas);
            Assert.Equal(1, importacion.IdUsuario);

            var resumenes = await DbContext.MapasLoteResumen.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, resumenes.Count);
            Assert.All(resumenes, r => Assert.Equal(1, r.IdLicencia));
            Assert.Equal(1, resumenes[0].IdLote);
            Assert.Equal(2, resumenes[1].IdLote);

            var listado = await service.ListarAsync(1);
            Assert.True(listado.Success);
            var item = Assert.Single(listado.Data!);
            Assert.Equal(importacion.Id, item.Id);
            Assert.Equal("mapa.csv", item.NombreArchivo);
            Assert.Equal(2, item.Resumenes.Count);
            Assert.Equal("Lote 1", item.Resumenes[0].Lote);

            var obtenido = await service.ObtenerAsync(importacion.Id);
            Assert.True(obtenido.Success);
            Assert.Equal(2, obtenido.Data!.Resumenes.Count);
        }

        [Fact]
        public async Task ProcesarCsvAsync_SinEncabezadoYSeparadorComa_Importa()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var csv = "Lote 1,8.5,12.5,Soja,20/12/2026,obs\n" +
                      "Lote 2,7,10,Maíz,2026/12/21,\n" +
                      "Lote 1,\"1.234,56\",56,Soja,20/12/2026,\n" +
                      "Lote 2,\"1,234.56\",56,Soja,20/12/2026,\n" +
                      "Lote 1,1,2,Soja,20/12/2026,\n" +
                      "Lote 1,\"1,2,3\",2,Soja,20/12/2026,\n";

            var result = await service.ProcesarCsvAsync("mapa.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(5, result.Data!.Importadas);
            Assert.Equal(1, result.Data.Errores);
            Assert.Equal("Listo", result.Data.Estado);
            Assert.Equal(1234.56m, result.Data.Resumenes[2].RendimientoPorHa);
            Assert.Equal(1234.56m, result.Data.Resumenes[3].RendimientoPorHa);
        }

        [Fact]
        public async Task ProcesarCsvAsync_FilasValidasInvalidasYOmitidas_DevuelveResumen()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var cultivoLargo = new string('C', 101);
            var observacionLarga = new string('O', 501);
            var csv = "lote;rinde;sup;cultivo;fecha;obs\n" +
                      "Lote 1;8,5;12;Soja;20/12/2026;ok\n" +
                      "Lote 1;-1;10;Soja;20/12/2026;negativo\n" +
                      ";8;10;Soja;;falta lote\n" +
                      "Lote 1;abc;10;Soja;20/12/2026;rendimiento invalido\n" +
                      "Lote 1;8;xyz;Soja;20/12/2026;superficie invalida\n" +
                      "Lote 1;8;-2;Soja;;superficie negativa\n" +
                      "Lote 1;8;10;Soja;31/02/2026;fecha invalida\n" +
                      $"Lote 1;8;10;{cultivoLargo};;cultivo largo\n" +
                      $"Lote 1;8;10;Soja;;{observacionLarga}\n" +
                      "NoExiste;8;10;Soja;;lote inexistente\n" +
                      "3;8;10;Soja;;lote de otra licencia\n" +
                      "4;8;10;Soja;;lote de otra campania\n";

            var result = await service.ProcesarCsvAsync("mapa.csv", Utf8(csv));

            Assert.True(result.Success, result.ErrorMessage);
            var resumen = result.Data!;
            Assert.Equal("Listo", resumen.Estado);
            Assert.Equal(12, resumen.FilasProcesadas);
            Assert.Equal(1, resumen.Importadas);
            Assert.Equal(3, resumen.Omitidas);
            Assert.Equal(8, resumen.Errores);
            Assert.Equal(12, resumen.Filas.Count);
            Assert.Contains(resumen.Filas, f => f.Estado == "Omitida" && f.Mensaje!.Contains("campaña"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("rendimiento no puede ser negativo"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("superficie no puede ser negativa"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("fecha no es válida"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("lote es obligatorio"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("100 caracteres"));
            Assert.Contains(resumen.Filas, f => f.Estado == "Error" && f.Mensaje!.Contains("500 caracteres"));
            Assert.Equal(1, await DbContext.MapasLoteResumen.CountAsync());
        }

        [Fact]
        public async Task ProcesarCsvAsync_TodasInvalidas_PersisteEstadoError()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();

            var invalidas = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;rendimiento\nLote 1;-5"));
            Assert.True(invalidas.Success, invalidas.ErrorMessage);
            Assert.Equal("Error", invalidas.Data!.Estado);
            Assert.Equal(0, invalidas.Data.Importadas);
            Assert.Equal(1, invalidas.Data.Errores);
            Assert.Contains("No se importaron filas válidas", invalidas.Data.MensajeError);

            var omitidas = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;rendimiento\nInexistente;5"));
            Assert.True(omitidas.Success);
            Assert.Equal("Error", omitidas.Data!.Estado);
            Assert.Equal(1, omitidas.Data.Omitidas);
            Assert.Contains("Omitidas: 1", omitidas.Data.MensajeError);

            var importaciones = await DbContext.ImportacionesMapa.AsNoTracking().OrderBy(i => i.Id).ToListAsync();
            Assert.Equal(2, importaciones.Count);
            Assert.All(importaciones, i => Assert.Equal("Error", i.Estado));
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
        }

        [Fact]
        public async Task ProcesarCsvAsync_FallaDeGuardado_RevierteSinPersistir()
        {
            await SembrarBaseAsync();
            var unitOfWork = new UnitOfWorkQueFalla(GetService<IUnitOfWork>(), 1);
            var service = CrearServicio(unitOfWork: unitOfWork);

            var result = await service.ProcesarCsvAsync(
                "mapa.csv", Utf8("lote;rendimiento\nLote 1;8,5"));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.ImportacionesMapa.CountAsync());
            Assert.Equal(0, await DbContext.MapasLoteResumen.CountAsync());
        }

        [Fact]
        public async Task ProcesarCsvAsync_FallaAlRegistrarError_DevuelveErrorOriginal()
        {
            await SembrarBaseAsync();
            var unitOfWork = new UnitOfWorkQueFalla(GetService<IUnitOfWork>(), 1);
            var service = CrearServicio(unitOfWork: unitOfWork);

            var result = await service.ProcesarCsvAsync("mapa.csv", Array.Empty<byte>());

            Assert.False(result.Success);
            Assert.Equal("ARCHIVO_VACIO", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.ImportacionesMapa.CountAsync());
        }

        [Fact]
        public async Task ProcesarCsvAsync_ExcepcionYControl_DevuelveDatabaseErrorYRespetaCancelacion()
        {
            var repoCampania = new Mock<IUnitOfWork>();
            repoCampania.Setup(u => u.Repository<Campania>())
                .Throws(new InvalidOperationException("boom"));
            var conError = await CrearServicio(user: CrearUser(), unitOfWork: repoCampania.Object)
                .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8"));
            Assert.False(conError.Success);
            Assert.Equal("DATABASE_ERROR", conError.ErrorCode);

            var cancelado = new Mock<IUnitOfWork>();
            cancelado.Setup(u => u.Repository<Campania>())
                .Throws(new OperationCanceledException());
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CrearServicio(user: CrearUser(), unitOfWork: cancelado.Object)
                    .ProcesarCsvAsync("mapa.csv", Utf8("lote;rendimiento\nLote 1;8")));
        }

        [Fact]
        public async Task ProcesarCsvAsync_NombreLargo_SeTruncaAlPersistir()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            var nombreLargo = new string('a', 400) + ".csv";

            var result = await service.ProcesarCsvAsync(
                nombreLargo, Utf8("lote;rendimiento\nLote 1;-1"));

            Assert.True(result.Success);
            var importacion = await DbContext.ImportacionesMapa.AsNoTracking().SingleAsync();
            Assert.Equal(300, importacion.NombreArchivo.Length);

            var sinNombre = await service.ProcesarCsvAsync("", Utf8("lote;rendimiento\nLote 1;-1"));
            Assert.True(sinNombre.Success);
            Assert.Equal("mapa.csv", sinNombre.Data!.NombreArchivo);
        }

        [Fact]
        public async Task ListarYObtener_AislanPorLicenciaYCampania()
        {
            await SembrarBaseAsync();
            var service = CrearServicio();
            await AddTestDataAsync(new ImportacionMapa
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                NombreArchivo = "propia.csv",
                Formato = "CSV",
                Estado = "Listo",
                IdUsuario = 1,
                FilasProcesadas = 1,
                Resumenes = new List<MapaLoteResumen>
                {
                    new() { Id = 11, IdLicencia = 1, IdLote = 1, RendimientoPorHa = 8m }
                }
            });
            await AddTestDataAsync(new ImportacionMapa
            {
                Id = 20,
                IdLicencia = 1,
                IdCampania = 3,
                NombreArchivo = "otra-campania.csv",
                Formato = "CSV",
                Estado = "Error",
                MensajeError = "Error",
                IdUsuario = 1,
                FilasProcesadas = 0
            });
            await AddTestDataAsync(new ImportacionMapa
            {
                Id = 30,
                IdLicencia = 2,
                IdCampania = 2,
                NombreArchivo = "ajena.csv",
                Formato = "CSV",
                Estado = "Listo",
                IdUsuario = 2,
                FilasProcesadas = 1
            });

            var activa = await service.ListarAsync();
            Assert.True(activa.Success);
            Assert.Single(activa.Data!);
            Assert.Equal("propia.csv", activa.Data![0].NombreArchivo);
            Assert.Equal("Lote 1", activa.Data![0].Resumenes[0].Lote);

            var todas = await CrearServicio(user: CrearUser(licencia: 1, campania: null)).ListarAsync();
            Assert.True(todas.Success);
            Assert.Equal(2, todas.Data!.Count);

            var porCampania = await service.ListarAsync(3);
            Assert.True(porCampania.Success);
            Assert.Single(porCampania.Data!);
            Assert.Equal("otra-campania.csv", porCampania.Data![0].NombreArchivo);

            var invalida = await service.ListarAsync(0);
            Assert.False(invalida.Success);
            Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);

            var ajena = await service.ListarAsync(2);
            Assert.False(ajena.Success);
            Assert.Equal("NOT_FOUND", ajena.ErrorCode);

            var sinLicencia = await CrearServicio(user: CrearUser(licencia: null))
                .ListarAsync();
            Assert.Equal("NO_LICENSE", sinLicencia.ErrorCode);

            var obtenido = await service.ObtenerAsync(10);
            Assert.True(obtenido.Success);
            Assert.Equal("propia.csv", obtenido.Data!.NombreArchivo);

            var obtenidoAjeno = await service.ObtenerAsync(30);
            Assert.False(obtenidoAjeno.Success);
            Assert.Equal("NOT_FOUND", obtenidoAjeno.ErrorCode);

            var obtenidoSinLicencia = await CrearServicio(user: CrearUser(licencia: null))
                .ObtenerAsync(10);
            Assert.Equal("NO_LICENSE", obtenidoSinLicencia.ErrorCode);
        }

        [Fact]
        public async Task ListarYObtener_ConLoteInexistenteEnResumen_UsaNombreNulo()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new ImportacionMapa
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                NombreArchivo = "propia.csv",
                Formato = "CSV",
                Estado = "Listo",
                IdUsuario = 1,
                FilasProcesadas = 1,
                Resumenes = new List<MapaLoteResumen>
                {
                    new() { Id = 11, IdLicencia = 1, IdLote = 999, RendimientoPorHa = 8m }
                }
            });
            var service = CrearServicio();

            var listado = await service.ListarAsync(1);

            Assert.True(listado.Success);
            Assert.Null(listado.Data![0].Resumenes[0].Lote);
        }

        [Fact]
        public async Task ListarYObtener_ErroresDeBaseYControl()
        {
            var errorRepo = new Mock<IUnitOfWork>();
            errorRepo.Setup(u => u.Repository<Campania>()).Throws(new InvalidOperationException("boom"));
            var serviceError = CrearServicio(user: CrearUser(), unitOfWork: errorRepo.Object);

            var listarError = await serviceError.ListarAsync(1);
            Assert.False(listarError.Success);
            Assert.Equal("DATABASE_ERROR", listarError.ErrorCode);

            var errorObtener = new Mock<IUnitOfWork>();
            errorObtener.Setup(u => u.Repository<ImportacionMapa>())
                .Throws(new InvalidOperationException("boom"));
            var obtenerError = await CrearServicio(user: CrearUser(), unitOfWork: errorObtener.Object)
                .ObtenerAsync(1);
            Assert.False(obtenerError.Success);
            Assert.Equal("DATABASE_ERROR", obtenerError.ErrorCode);

            var cancelado = new Mock<IUnitOfWork>();
            cancelado.Setup(u => u.Repository<Campania>()).Throws(new OperationCanceledException());
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CrearServicio(user: CrearUser(), unitOfWork: cancelado.Object).ListarAsync(1));

            var canceladoObtener = new Mock<IUnitOfWork>();
            canceladoObtener.Setup(u => u.Repository<ImportacionMapa>()).Throws(new OperationCanceledException());
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CrearServicio(user: CrearUser(), unitOfWork: canceladoObtener.Object).ObtenerAsync(1));
        }
    }
}
