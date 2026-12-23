using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ProductoServiceTests : ServiceTestBase
    {
        private readonly IProductoService _service;

        public ProductoServiceTests()
        {
            _service = GetService<IProductoService>();
        }

        private async Task SembrarCatalogosAsync()
        {
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 1,
                Nombre = "Kilogramo",
                Sigla = "Kg",
                Categoria = CategoriaUnidad.Peso,
                DimensionBase = DimensionBase.Masa,
                FactorConversion = 1,
                Activo = true
            });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 2,
                Nombre = "Inactiva",
                Sigla = "In",
                Categoria = CategoriaUnidad.Peso,
                DimensionBase = DimensionBase.Masa,
                FactorConversion = 1,
                Activo = false
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 1,
                Tipo = TipoCatalogoEnum.Nutriente,
                Nombre = "Global",
                Activo = true
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 2,
                Tipo = TipoCatalogoEnum.Nutriente,
                Nombre = "Propio",
                Activo = true,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 3,
                Tipo = TipoCatalogoEnum.Nutriente,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });
        }

        private static Producto CrearProducto(int id = 0, string nombre = "Urea")
            => new()
            {
                Id = id,
                Nombre = nombre,
                Tipo = TipoProductoStockEnum.Fertilizante,
                StockMinimo = 10m,
                CostoReferencia = 1000m,
                Activo = true
            };

        [Fact]
        public async Task CreateAsync_Valido_AsignaLicenciaAuditoriaYValidaReferencias()
        {
            await SembrarCatalogosAsync();

            var producto = CrearProducto();
            producto.IdUnidadMedida = 1;
            producto.IdCatalogo = 2;
            producto.RegistrationUser = "atacante";

            var result = await _service.CreateAsync(producto);

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task CreateAsync_Nulo_DevuelveValidacion()
        {
            var result = await _service.CreateAsync(null!);

            Assert.False(result.Success);
            Assert.Contains("inválido", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_NombreEnBlanco_DevuelveValidacion()
        {
            var result = await _service.CreateAsync(CrearProducto(0, " "));

            Assert.False(result.Success);
            Assert.Contains("nombre", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_NombreLargo_DevuelveValidacion()
        {
            var result = await _service.CreateAsync(CrearProducto(0, new string('p', 151)));

            Assert.False(result.Success);
            Assert.Contains("150", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_Logic_ValorNoPositivo_DevuelveValidacion()
        {
            await SembrarCatalogosAsync();

            var producto = CrearProducto();
            producto.StockMinimo = -1;

            var result = await _service.CreateAsync(producto);

            Assert.False(result.Success);
            Assert.Contains("stock mínimo", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_Valido_ConObservacionYSinMinimos()
        {
            await SembrarCatalogosAsync();
            var producto = CrearProducto();
            producto.StockMinimo = null;
            producto.CostoReferencia = null;
            producto.Observacion = "Observación corta";

            var result = await _service.CreateAsync(producto);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task ValidateAsync_TipoInvalido_DevuelveValidacion()
        {
            var producto = CrearProducto();
            producto.Tipo = (TipoProductoStockEnum)999;

            var result = await _service.CreateAsync(producto);

            Assert.False(result.Success);
            Assert.Contains("tipo", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_StockMinimoNegativo_DevuelveValidacion()
        {
            var producto = CrearProducto();
            producto.StockMinimo = -1;

            var result = await _service.CreateAsync(producto);

            Assert.False(result.Success);
            Assert.Contains("stock mínimo", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_CostoReferenciaNegativo_DevuelveValidacion()
        {
            var producto = CrearProducto();
            producto.CostoReferencia = -1;

            var result = await _service.CreateAsync(producto);

            Assert.False(result.Success);
            Assert.Contains("costo de referencia", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_ObservacionLarga_DevuelveValidacion()
        {
            var producto = CrearProducto();
            producto.Observacion = new string('o', 501);

            var result = await _service.CreateAsync(producto);

            Assert.False(result.Success);
            Assert.Contains("observación", result.ErrorMessage);
        }

        [Fact]
        public async Task ValidateAsync_UnidadInexistenteOInactiva_DevuelveValidacion()
        {
            await SembrarCatalogosAsync();

            foreach (var idUnidad in new[] { 0, 99, 2 })
            {
                var producto = CrearProducto();
                producto.IdUnidadMedida = idUnidad;

                var result = await _service.CreateAsync(producto);

                Assert.False(result.Success);
                Assert.Contains("unidad de medida", result.ErrorMessage);
            }
        }

        [Fact]
        public async Task ValidateAsync_CatalogoInexistenteOAjeno_DevuelveValidacion()
        {
            await SembrarCatalogosAsync();

            foreach (var idCatalogo in new[] { 0, 99, 3 })
            {
                var producto = CrearProducto();
                producto.IdCatalogo = idCatalogo;

                var result = await _service.CreateAsync(producto);

                Assert.False(result.Success);
                Assert.Contains("catálogo", result.ErrorMessage);
            }
        }

        [Fact]
        public async Task ValidateAsync_CatalogoGlobal_EsValido()
        {
            await SembrarCatalogosAsync();
            var producto = CrearProducto();
            producto.IdCatalogo = 1;

            var result = await _service.CreateAsync(producto);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task GetAllAsync_OrdenaIncluyeNombresYAislaPorLicencia()
        {
            await SembrarCatalogosAsync();
            var propio = CrearProducto(1, "Zinc");
            propio.IdUnidadMedida = 1;
            propio.IdCatalogo = 1;
            await AddTestDataAsync(propio);
            await AddTestDataAsync(CrearProducto(2, "Boro"));
            await AddTestDataAsync(new Producto
            {
                Id = 3,
                Nombre = "Ajeno",
                Tipo = TipoProductoStockEnum.Otro,
                IdLicencia = 2
            });

            var result = await _service.GetAllAsync();

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.Count);
            Assert.Equal("Boro", result.Data[0].Nombre);
            Assert.Equal("Zinc", result.Data[1].Nombre);
            Assert.Equal("Kilogramo", result.Data[1].UnidadMedida?.Nombre);
            Assert.Equal("Global", result.Data[1].Catalogo?.Nombre);
        }

        [Fact]
        public async Task GetAllAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_Propio_IncluyeNavegaciones()
        {
            await SembrarCatalogosAsync();
            var producto = CrearProducto(1, "Zinc");
            producto.IdUnidadMedida = 1;
            producto.IdCatalogo = 1;
            await AddTestDataAsync(producto);

            var result = await _service.GetByIdAsync(1);

            Assert.True(result.Success);
            Assert.Equal("Zinc", result.Data!.Nombre);
            Assert.Equal("Kilogramo", result.Data.UnidadMedida?.Nombre);
            Assert.Equal("Global", result.Data.Catalogo?.Nombre);
        }

        [Fact]
        public async Task GetByIdAsync_InexistenteOAjeno_DevuelveNotFound()
        {
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                Nombre = "Ajeno",
                Tipo = TipoProductoStockEnum.Otro,
                IdLicencia = 2
            });

            var inexistente = await _service.GetByIdAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var ajeno = await _service.GetByIdAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_ActualizaSoloCamposMutablesYConservaLicencia()
        {
            var original = CrearProducto(1, "Original");
            original.IdLicencia = 1;
            original.RegistrationUser = "creador";
            original.RegistrationDate = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(original);

            var cambios = CrearProducto(1, "Actualizado");
            cambios.CostoReferencia = 2000m;
            cambios.IdLicencia = 2;
            cambios.RegistrationUser = "atacante";
            cambios.IdCatalogo = null;

            var result = await _service.UpdateAsync(cambios);

            Assert.True(result.Success);
            Assert.Equal("Actualizado", result.Data!.Nombre);
            Assert.Equal(2000m, result.Data.CostoReferencia);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal("creador", result.Data.RegistrationUser);
            Assert.Equal(TestUserAuth.UserName, result.Data.ModificationUser);
        }

        [Fact]
        public async Task UpdateAsync_InexistenteOAjeno_DevuelveNotFound()
        {
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                Nombre = "Ajeno",
                Tipo = TipoProductoStockEnum.Otro,
                IdLicencia = 2
            });

            var inexistente = await _service.UpdateAsync(CrearProducto(999, "X"));
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var ajeno = await _service.UpdateAsync(CrearProducto(2, "X"));
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_SinHistorial_BorraFisicamente()
        {
            await AddTestDataAsync(CrearProducto(1));

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.Productos.CountAsync());
        }

        [Fact]
        public async Task DeleteAsync_ConMovimiento_DesactivaLogicamente()
        {
            await AddTestDataAsync(CrearProducto(1));
            await AddTestDataAsync(new MovimientoStock
            {
                Id = 1,
                IdLicencia = 1,
                IdProducto = 1,
                IdDeposito = 1,
                Tipo = TipoMovimientoStockEnum.Ajuste,
                Cantidad = 1,
                IdMoneda = 1,
                IdCampania = 1,
                Fecha = new DateOnly(2026, 12, 23)
            });

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            var producto = await DbContext.Productos.FirstAsync(p => p.Id == 1);
            Assert.False(producto.Activo);
        }

        [Fact]
        public async Task DeleteAsync_ConStock_DesactivaLogicamente()
        {
            await AddTestDataAsync(CrearProducto(1));
            await AddTestDataAsync(new StockProductoDeposito
            {
                Id = 1,
                IdLicencia = 1,
                IdProducto = 1,
                IdDeposito = 1,
                Cantidad = 0
            });

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            Assert.False((await DbContext.Productos.FirstAsync(p => p.Id == 1)).Activo);
        }

        [Fact]
        public async Task DeleteAsync_ConDetalleDeCompra_DesactivaLogicamente()
        {
            await AddTestDataAsync(CrearProducto(1));
            await AddTestDataAsync(new CompraProductoDetalle
            {
                Id = 1,
                IdLicencia = 1,
                IdCompraProducto = 1,
                IdProducto = 1,
                Cantidad = 1,
                PrecioUnitario = 10,
                Subtotal = 10
            });

            var result = await _service.DeleteAsync(1);

            Assert.True(result.Success);
            Assert.False((await DbContext.Productos.FirstAsync(p => p.Id == 1)).Activo);
        }

        [Fact]
        public async Task DeleteAsync_InexistenteOAjeno_DevuelveNotFound()
        {
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                Nombre = "Ajeno",
                Tipo = TipoProductoStockEnum.Otro,
                IdLicencia = 2
            });

            var inexistente = await _service.DeleteAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);

            var ajeno = await _service.DeleteAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar producto ajeno"))
            {
                Assert.Equal(1, await DbContext.Productos.CountAsync());
            }
        }

        [Fact]
        public async Task DeleteAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
