using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    // ConfirmarAsync comparte el lock/estado estático por licencia:campaña con
    // ImportacionServiceTests/ImportacionAtomicidadTests; debe serializarse.
    [Collection("ImportacionServiceSerial")]
    public class ImportacionParserGeometriaTests : ServiceTestBase
    {
        private ImportacionService CrearServicio()
        {
            return new ImportacionService(
                GetService<IUnitOfWork>(),
                GetService<ICampoService>(),
                GetService<ILoteService>(),
                GetService<IPlanLicenciaService>(),
                GetService<IUserContext>(),
                GetService<IConfiguration>(),
                NullLogger<ImportacionService>.Instance);
        }

        private async Task SeedCampaniaAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 1",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-10),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private static byte[] Utf8(string texto) => Encoding.UTF8.GetBytes(texto);

        private const string KmlMultiYHuecos =
            """
            <kml xmlns="http://www.opengis.net/kml/2.2">
              <Document>
                <name>Campo Multi</name>
                <Placemark>
                  <name>Multi</name>
                  <MultiGeometry>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>
                        -58.4,-34.6 -58.38,-34.6 -58.38,-34.58 -58.4,-34.58 -58.4,-34.6
                      </coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>
                        -58.37,-34.6 -58.365,-34.6 -58.365,-34.58 -58.37,-34.58
                      </coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                  </MultiGeometry>
                </Placemark>
                <Placemark>
                  <name>Hueco</name>
                  <Polygon>
                    <outerBoundaryIs><LinearRing><coordinates>
                      -58.4,-34.6 -58.38,-34.6 -58.38,-34.58 -58.4,-34.58 -58.4,-34.6
                    </coordinates></LinearRing></outerBoundaryIs>
                    <innerBoundaryIs><LinearRing><coordinates>
                      -58.395,-34.595 -58.385,-34.595 -58.385,-34.585 -58.395,-34.585 -58.395,-34.595
                    </coordinates></LinearRing></innerBoundaryIs>
                  </Polygon>
                </Placemark>
                <Placemark>
                  <name>DosDirectos</name>
                  <Polygon>
                    <outerBoundaryIs><LinearRing><coordinates>
                      -58.4,-34.6 -58.39,-34.6 -58.39,-34.59 -58.4,-34.59
                    </coordinates></LinearRing></outerBoundaryIs>
                  </Polygon>
                  <Polygon>
                    <outerBoundaryIs><LinearRing><coordinates>
                      -58.38,-34.6 -58.37,-34.6 -58.37,-34.59 -58.38,-34.59
                    </coordinates></LinearRing></outerBoundaryIs>
                  </Polygon>
                </Placemark>
              </Document>
            </kml>
            """;

        [Fact]
        public async Task PrevisualizarYConfirmar_KmlMultiGeometryYHuecos_CalculaAreaNetaYGuardaGeometria()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var preview = await servicio.PrevisualizarAsync("lotes.kml", Utf8(KmlMultiYHuecos));

            Assert.True(preview.Success, preview.ErrorMessage);
            var filas = preview.Data!.Filas;
            Assert.Equal(3, filas.Count);
            Assert.All(filas, f => Assert.Equal("Valida", f.Estado));
            Assert.All(filas, f => Assert.True(f.TienePoligono));
            Assert.Equal("Campo Multi", filas[0].CampoNombre);
            Assert.Equal("Multi", filas[0].LoteNombre);
            Assert.Equal("Hueco", filas[1].LoteNombre);
            Assert.Equal("DosDirectos", filas[2].LoteNombre);

            var multiArea = filas[0].SuperficieHectareas!.Value;
            var huecoArea = filas[1].SuperficieHectareas!.Value;
            Assert.True(multiArea > 0);
            Assert.True(huecoArea > 0);
            Assert.Equal(1.25 / 0.75, (double)(multiArea / huecoArea), 2);
            Assert.Equal(-34.59, filas[0].Latitud!.Value, 4);
            Assert.Equal(-58.37875, filas[0].Longitud!.Value, 4);

            var confirm = await servicio.ConfirmarAsync("lotes.kml", Utf8(KmlMultiYHuecos));
            Assert.True(confirm.Success, confirm.ErrorMessage);
            Assert.Equal(1, confirm.Data!.CamposCreados);
            Assert.Equal(3, confirm.Data.LotesCreados);
            Assert.Equal(0, confirm.Data.Errores);

            DbContext.ChangeTracker.Clear();
            var campo = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Nombre == "Campo Multi");
            Assert.Equal(-34.59, campo.Latitud!.Value, 4);
            Assert.Equal(-58.37875, campo.Longitud!.Value, 4);
            using (var coordsCampo = JsonDocument.Parse(campo.CoordenadasPoligono!))
            {
                Assert.Equal(JsonValueKind.Array, coordsCampo.RootElement.ValueKind);
                Assert.Equal(4, coordsCampo.RootElement.GetArrayLength());
                Assert.Equal(-34.6, coordsCampo.RootElement[0].GetProperty("lat").GetDouble(), 6);
                Assert.Equal(-58.4, coordsCampo.RootElement[0].GetProperty("lng").GetDouble(), 6);
            }

            var lotes = await DbContext.Lotes.AsNoTracking().ToListAsync();
            var geometrias = await DbContext.LotesGeometria.AsNoTracking().ToListAsync();

            var loteMulti = lotes.Single(l => l.Nombre == "Multi");
            var geoMulti = geometrias.Single(g => g.IdLote == loteMulti.Id);
            Assert.Contains("\"type\":\"MultiPolygon\"", geoMulti.GeometriaOriginal);
            Assert.Equal(geoMulti.GeometriaOriginal, geoMulti.GeometriaSimplificada);
            using (var doc = JsonDocument.Parse(geoMulti.GeometriaOriginal))
            {
                Assert.Equal("MultiPolygon", doc.RootElement.GetProperty("type").GetString());
                var poligonos = doc.RootElement.GetProperty("coordinates");
                Assert.Equal(2, poligonos.GetArrayLength());
                foreach (var poligono in poligonos.EnumerateArray())
                {
                    var anillo = poligono[0];
                    Assert.Equal(5, anillo.GetArrayLength());
                    Assert.Equal(anillo[0].GetRawText(), anillo[anillo.GetArrayLength() - 1].GetRawText());
                }
            }

            var loteHueco = lotes.Single(l => l.Nombre == "Hueco");
            var geoHueco = geometrias.Single(g => g.IdLote == loteHueco.Id);
            Assert.Contains("\"type\":\"Polygon\"", geoHueco.GeometriaOriginal);
            using (var doc = JsonDocument.Parse(geoHueco.GeometriaOriginal))
            {
                var anillos = doc.RootElement.GetProperty("coordinates");
                Assert.Equal(2, anillos.GetArrayLength());
                foreach (var anillo in anillos.EnumerateArray())
                {
                    Assert.Equal(5, anillo.GetArrayLength());
                    Assert.Equal(anillo[0].GetRawText(), anillo[anillo.GetArrayLength() - 1].GetRawText());
                }
            }

            Assert.Equal(Math.Round(geoMulti.AreaHa!.Value, 2, MidpointRounding.AwayFromZero), loteMulti.SuperficieHectareas);
            Assert.True(geoHueco.AreaHa < geoMulti.AreaHa);

            var loteDos = lotes.Single(l => l.Nombre == "DosDirectos");
            var geoDos = geometrias.Single(g => g.IdLote == loteDos.Id);
            Assert.Contains("\"type\":\"MultiPolygon\"", geoDos.GeometriaOriginal);
        }

        private const string GeoJsonMultiYHuecos =
            """
            {
              "type": "FeatureCollection",
              "features": [
                {
                  "type": "Feature",
                  "properties": { "nombre": "Lote Multi", "campo": "Campo Geo Multi" },
                  "geometry": {
                    "type": "MultiPolygon",
                    "coordinates": [
                      [
                        [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]],
                        [[-58.387,-34.587],[-58.383,-34.587],[-58.383,-34.583],[-58.387,-34.583],[-58.387,-34.587]]
                      ],
                      [
                        [[-58.37,-34.6],[-58.365,-34.6],[-58.365,-34.58],[-58.37,-34.58]]
                      ]
                    ]
                  }
                },
                {
                  "type": "Feature",
                  "properties": { "nombre": "Lote Hueco", "campo": "Campo Geo Hueco" },
                  "geometry": {
                    "type": "Polygon",
                    "coordinates": [
                      [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]],
                      [[-58.387,-34.587],[-58.383,-34.587],[-58.383,-34.583],[-58.387,-34.583],[-58.387,-34.587]]
                    ]
                  }
                },
                {
                  "type": "Feature",
                  "properties": { "nombre": "Lote Simple", "campo": "Campo Geo Simple" },
                  "geometry": {
                    "type": "Polygon",
                    "coordinates": [
                      [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]]
                    ]
                  }
                }
              ]
            }
            """;

        [Fact]
        public async Task PrevisualizarYConfirmar_GeoJsonMultiPolygonYHuecos_CalculaAreaNetaYGuardaGeometriaCanonica()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            var preview = await servicio.PrevisualizarAsync("lotes.geojson", Utf8(GeoJsonMultiYHuecos));

            Assert.True(preview.Success, preview.ErrorMessage);
            var filas = preview.Data!.Filas;
            Assert.Equal(3, filas.Count);
            Assert.All(filas, f => Assert.Equal("Valida", f.Estado));
            Assert.All(filas, f => Assert.True(f.TienePoligono));

            var simpleArea = filas[2].SuperficieHectareas!.Value;
            var huecoArea = filas[1].SuperficieHectareas!.Value;
            var multiArea = filas[0].SuperficieHectareas!.Value;
            Assert.True(simpleArea > 0);
            Assert.InRange((double)(huecoArea / simpleArea), 0.95, 0.97);
            Assert.InRange((double)(multiArea / simpleArea), 1.20, 1.22);
            Assert.Equal(-34.59, filas[0].Latitud!.Value, 3);
            Assert.Equal(-58.37875, filas[0].Longitud!.Value, 4);

            var confirm = await servicio.ConfirmarAsync("lotes.geojson", Utf8(GeoJsonMultiYHuecos));
            Assert.True(confirm.Success, confirm.ErrorMessage);
            Assert.Equal(3, confirm.Data!.CamposCreados);
            Assert.Equal(3, confirm.Data.LotesCreados);
            Assert.Equal(0, confirm.Data.Errores);

            DbContext.ChangeTracker.Clear();
            var campoMulti = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Nombre == "Campo Geo Multi");
            using (var coordsCampo = JsonDocument.Parse(campoMulti.CoordenadasPoligono!))
            {
                Assert.Equal(4, coordsCampo.RootElement.GetArrayLength());
                Assert.Equal(-34.6, coordsCampo.RootElement[0].GetProperty("lat").GetDouble(), 6);
                Assert.Equal(-58.4, coordsCampo.RootElement[0].GetProperty("lng").GetDouble(), 6);
            }

            var lotes = await DbContext.Lotes.AsNoTracking().ToListAsync();
            var geometrias = await DbContext.LotesGeometria.AsNoTracking().ToListAsync();

            var loteMulti = lotes.Single(l => l.Nombre == "Lote Multi");
            var geoMulti = geometrias.Single(g => g.IdLote == loteMulti.Id);
            Assert.Contains("\"type\":\"MultiPolygon\"", geoMulti.GeometriaOriginal);
            Assert.Equal(geoMulti.GeometriaOriginal, geoMulti.GeometriaSimplificada);
            using (var doc = JsonDocument.Parse(geoMulti.GeometriaOriginal))
            {
                var poligonos = doc.RootElement.GetProperty("coordinates");
                Assert.Equal(2, poligonos.GetArrayLength());
                Assert.Equal(2, poligonos[0].GetArrayLength());
                Assert.Equal(1, poligonos[1].GetArrayLength());
                foreach (var poligono in poligonos.EnumerateArray())
                {
                    foreach (var anillo in poligono.EnumerateArray())
                    {
                        Assert.Equal(anillo[0].GetRawText(), anillo[anillo.GetArrayLength() - 1].GetRawText());
                    }
                }
            }

            var loteHueco = lotes.Single(l => l.Nombre == "Lote Hueco");
            var geoHueco = geometrias.Single(g => g.IdLote == loteHueco.Id);
            Assert.Contains("\"type\":\"Polygon\"", geoHueco.GeometriaOriginal);
            using (var doc = JsonDocument.Parse(geoHueco.GeometriaOriginal))
            {
                var anillos = doc.RootElement.GetProperty("coordinates");
                Assert.Equal(2, anillos.GetArrayLength());
                foreach (var anillo in anillos.EnumerateArray())
                {
                    Assert.Equal(anillo[0].GetRawText(), anillo[anillo.GetArrayLength() - 1].GetRawText());
                }
            }

            var loteSimple = lotes.Single(l => l.Nombre == "Lote Simple");
            var geoSimple = geometrias.Single(g => g.IdLote == loteSimple.Id);
            Assert.Contains("\"type\":\"Polygon\"", geoSimple.GeometriaOriginal);

            Assert.True(geoHueco.AreaHa < geoSimple.AreaHa);
            Assert.True(geoMulti.AreaHa > geoSimple.AreaHa);
            Assert.Equal(Math.Round(geoMulti.AreaHa!.Value, 2, MidpointRounding.AwayFromZero), loteMulti.SuperficieHectareas);
            Assert.Equal(Math.Round(geoHueco.AreaHa!.Value, 2, MidpointRounding.AwayFromZero), loteHueco.SuperficieHectareas);
        }

        [Fact]
        public async Task PrevisualizarAsync_KmlHuecosYAnillosInvalidos_MarcaErroresClaros()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string kml =
                """
                <kml>
                  <Placemark>
                    <name>Hueco sin coordinates</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Hueco token malo</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>0.5,abc 0.6,0.5 0.6,0.6</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Hueco fuera de rango</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>-181,0 0.5,1 1,1</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Hueco colineal</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>0.5,0.5 0.6,0.5 0.7,0.5</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Hueco grande</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Puntos repetidos</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,0 0,1 0,0</coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Multi con poligono invalido</name>
                    <MultiGeometry>
                      <Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0,1 1,1</coordinates></LinearRing></outerBoundaryIs></Polygon>
                      <Polygon><outerBoundaryIs><LinearRing><coordinates>   </coordinates></LinearRing></outerBoundaryIs></Polygon>
                    </MultiGeometry>
                  </Placemark>
                  <Placemark>
                    <name>Hueco chico neto cero</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,0.000006 0.000006,0.000006 0.000006,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>0.0000015,0.0000015 0.0000015,0.0000045 0.0000045,0.0000045 0.0000045,0.0000015 0.0000015,0.0000015</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Poligono colineal</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,1 0,2</coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Poligono chico</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0.000001,0 0,0.000001</coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Poligono grande</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Sin poligono</name>
                  </Placemark>
                  <Placemark>
                    <name>Hueco token corto</name>
                    <Polygon>
                      <outerBoundaryIs><LinearRing><coordinates>0,0 0,2 2,2 2,0 0,0</coordinates></LinearRing></outerBoundaryIs>
                      <innerBoundaryIs><LinearRing><coordinates>0.5 0.6,0.5 0.6,0.6</coordinates></LinearRing></innerBoundaryIs>
                    </Polygon>
                  </Placemark>
                  <Placemark>
                    <name>Outer sin coordinates</name>
                    <Polygon><outerBoundaryIs></outerBoundaryIs></Polygon>
                  </Placemark>
                </kml>
                """;

            var result = await servicio.PrevisualizarAsync("errores.kml", Utf8(kml), "Campo KML Error");

            Assert.True(result.Success, result.ErrorMessage);
            var filas = result.Data!.Filas;
            Assert.Equal(14, filas.Count);
            Assert.All(filas, f => Assert.Equal("Error", f.Estado));
            Assert.Contains("hueco no tiene coordenadas", filas[0].Mensaje);
            Assert.Contains("coordenadas del hueco no son válidas", filas[1].Mensaje);
            Assert.Contains("coordenadas del hueco están fuera de rango", filas[2].Mensaje);
            Assert.Contains("hueco no tiene una superficie válida", filas[3].Mensaje);
            Assert.Contains("hueco no puede superar la superficie", filas[4].Mensaje);
            Assert.Contains("al menos 3 puntos", filas[5].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[6].Mensaje);
            Assert.Contains("polígono con huecos no tiene una superficie válida", filas[7].Mensaje);
            Assert.Contains("superficie válida", filas[8].Mensaje);
            Assert.Contains("superficie válida", filas[9].Mensaje);
            Assert.Contains("superficie máxima", filas[10].Mensaje);
            Assert.Contains("no tiene un polígono", filas[11].Mensaje);
            Assert.Contains("coordenadas del hueco no son válidas", filas[12].Mensaje);
            Assert.Contains("no tiene coordenadas", filas[13].Mensaje);
        }

        [Fact]
        public async Task PrevisualizarAsync_GeoJsonHuecosYAnillosInvalidos_MarcaErroresClaros()
        {
            await SeedCampaniaAsync();
            var servicio = CrearServicio();

            const string geojson =
                """
                {
                  "type": "FeatureCollection",
                  "features": [
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco no array" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          {}
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco punto corto" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          [[0.5,0.5],[0.5]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco fuera de rango" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          [[0.5,0.5],[181,0.5],[0.5,1],[0.5,0.5]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco colineal" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          [[0.5,0.5],[0.6,0.5],[0.7,0.5]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco grande" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          [[0,0],[0,2],[2,2],[2,0],[0,0]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Puntos repetidos" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [[[0,0],[0,0],[0,1],[0,0]]]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Multi elemento invalido" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [
                          [[[0,0],[0,1],[1,1]]],
                          []
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Multi hueco invalido" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [
                          [
                            [[0,0],[0,2],[2,2],[2,0],[0,0]],
                            [[0.5,0.5],[0.5,0.6]]
                          ]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco chico neto cero" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,0.000006],[0.000006,0.000006],[0.000006,0],[0,0]],
                          [[0.0000015,0.0000015],[0.0000015,0.0000045],[0.0000045,0.0000045],[0.0000045,0.0000015],[0.0000015,0.0000015]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Multi sobre maximo" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [
                          [[[0,0],[0,2],[2,2],[2,0],[0,0]]],
                          [[[10,10],[10,12],[12,12],[12,10],[10,10]]]
                        ]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Multi anillo invalido" },
                      "geometry": {
                        "type": "MultiPolygon",
                        "coordinates": [[{}]]
                      }
                    },
                    {
                      "type": "Feature",
                      "properties": { "nombre": "Hueco punto no numero" },
                      "geometry": {
                        "type": "Polygon",
                        "coordinates": [
                          [[0,0],[0,2],[2,2],[2,0],[0,0]],
                          [["a",0.5],[0.5,1],[1,1]]
                        ]
                      }
                    }
                  ]
                }
                """;

            var result = await servicio.PrevisualizarAsync("errores.geojson", Utf8(geojson), "Campo Geo Error");

            Assert.True(result.Success, result.ErrorMessage);
            var filas = result.Data!.Filas;
            Assert.Equal(12, filas.Count);
            Assert.All(filas, f => Assert.Equal("Error", f.Estado));
            Assert.Contains("coordenadas del hueco no son válidas", filas[0].Mensaje);
            Assert.Contains("coordenadas del hueco no son válidas", filas[1].Mensaje);
            Assert.Contains("coordenadas del hueco están fuera de rango", filas[2].Mensaje);
            Assert.Contains("hueco no tiene una superficie válida", filas[3].Mensaje);
            Assert.Contains("hueco no puede superar la superficie", filas[4].Mensaje);
            Assert.Contains("al menos 3 puntos", filas[5].Mensaje);
            Assert.Contains("coordenadas del polígono no son válidas", filas[6].Mensaje);
            Assert.Contains("al menos 3 puntos", filas[7].Mensaje);
            Assert.Contains("polígono con huecos no tiene una superficie válida", filas[8].Mensaje);
            Assert.Contains("superficie máxima", filas[9].Mensaje);
            Assert.Contains("coordenadas del polígono no son válidas", filas[10].Mensaje);
            Assert.Contains("coordenadas del hueco no son válidas", filas[11].Mensaje);
        }
    }
}
