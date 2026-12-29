using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Los DTOs con colecciones anidadas (CampoVM.Lotes, CampaniaVM.Lotes) no
    /// pueden imponer IdLicencia ni auditoría en las entidades hijas. El write
    /// guard sigue siendo la garantía final; esta capa evita que el payload
    /// llegue con metadatos de otra licencia o de auditoría falsificada.
    /// </summary>
    public class NestedMassAssignmentTests
    {
        private static readonly DateTime FechaPayload = new(2001, 2, 3);

        private static void Configurar(Controller controller)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Admin"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth"));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Campo_Create_LimpiaIdLicenciaYAuditoriaDeLotesAnidados()
        {
            Campo? capturado = null;
            var service = new Mock<ICampoService>(MockBehavior.Strict);
            service.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .Callback<Campo>(e => capturado = e)
                .ReturnsAsync((Campo e) => OperationResult<Campo>.SuccessResult(e));

            var controller = new CampoController(
                Mock.Of<ILogger<CampoController>>(),
                service.Object,
                new Mock<IActividadService>(MockBehavior.Strict).Object,
                Mock.Of<IUserContext>());
            Configurar(controller);

            var resultado = await controller.Create(new CampoVM
            {
                Id = 999,
                IdLicencia = 77,
                Nombre = "Campo",
                RegistrationDate = FechaPayload,
                RegistrationUser = "atacante",
                Lotes = new List<LoteVM>
                {
                    new()
                    {
                        Id = 10,
                        IdLicencia = 88,
                        Nombre = "Lote anidado",
                        IdCampo = 1,
                        IdCampania = 5,
                        RegistrationDate = FechaPayload,
                        RegistrationUser = "atacante",
                        ModificationDate = FechaPayload,
                        ModificationUser = "atacante"
                    }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(0, response.Object!.Id);
            Assert.Equal("Campo", response.Object.Nombre);

            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Single(capturado.Lotes);

            var lote = capturado.Lotes[0];
            Assert.Equal(0, lote.Id);
            Assert.Equal("Lote anidado", lote.Nombre);
            Assert.Equal(0, lote.IdCampania);
            Assert.Null(lote.IdLicencia);
            Assert.Null(lote.RegistrationDate);
            Assert.Null(lote.RegistrationUser);
            Assert.Null(lote.ModificationDate);
            Assert.Null(lote.ModificationUser);

            service.Verify(s => s.CreateAsync(It.IsAny<Campo>()), Times.Once);
        }

        [Fact]
        public async Task Campania_Update_LimpiaIdLicenciaYAuditoriaDeLotesAnidados()
        {
            Campania? capturada = null;
            List<Lote>? lotesCreados = null;
            var service = new Mock<ICampaniaService>(MockBehavior.Strict);
            service.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 5,
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Planificada
                }));
            service.Setup(s => s.ActualizarConLotesAsync(
                    5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, e, lotes) =>
                {
                    capturada = e;
                    lotesCreados = lotes?.ToList();
                })
                .ReturnsAsync((int id, Campania e, IReadOnlyCollection<Lote>? lotes) =>
                    OperationResult<Campania>.SuccessResult(e));

            var loteService = new Mock<ILoteService>(MockBehavior.Strict);

            var planLicenciaService = new Mock<IPlanLicenciaService>();
            planLicenciaService
                .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            planLicenciaService
                .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                service.Object,
                loteService.Object,
                new Mock<ICierreCampaniaService>(MockBehavior.Strict).Object,
                new Mock<IUserContext>(MockBehavior.Strict).Object,
                planLicenciaService.Object);
            Configurar(controller);

            var resultado = await controller.Update(new CampaniaVM
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Campaña",
                Lotes = new List<LoteVM>
                {
                    new()
                    {
                        Id = 11,
                        IdLicencia = 88,
                        Nombre = "Lote",
                        IdCampo = 2,
                        IdCampania = 3,
                        RegistrationDate = FechaPayload,
                        RegistrationUser = "atacante",
                        ModificationDate = FechaPayload,
                        ModificationUser = "atacante"
                    }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(resultado);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Campaña", response.Object.Nombre);

            Assert.NotNull(capturada);
            Assert.NotNull(lotesCreados);
            Assert.Single(lotesCreados!);

            var lote = lotesCreados![0];
            Assert.Equal(0, lote.Id);
            Assert.Equal(5, lote.IdCampania);
            Assert.Equal("Lote", lote.Nombre);
            Assert.Null(lote.IdLicencia);
            Assert.Null(lote.RegistrationDate);
            Assert.Null(lote.RegistrationUser);
            Assert.Null(lote.ModificationDate);
            Assert.Null(lote.ModificationUser);

            service.Verify(s => s.GetByIdAsync(5), Times.Once);
            service.Verify(s => s.ActualizarConLotesAsync(
                5, It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
        }

        [Fact]
        public void Sanitizer_RootNulo_NoFalla()
        {
            NestedEntitySanitizer.Sanitize(null);
        }

        [Fact]
        public void Sanitizer_RecorreCiclosYNoLimpiaElRoot()
        {
            var campo = new Campo
            {
                IdLicencia = 1,
                RegistrationUser = "root",
                Lotes = new List<Lote>
                {
                    new()
                    {
                        IdLicencia = 99,
                        RegistrationUser = "atacante",
                        ModificationUser = "atacante"
                    }
                }
            };
            campo.Lotes[0].Campo = campo;

            NestedEntitySanitizer.Sanitize(campo);

            // El root ya lo limpia MapEntradaSegura; el sanitizer solo anida.
            Assert.Equal(1, campo.IdLicencia);
            Assert.Equal("root", campo.RegistrationUser);
            Assert.Null(campo.Lotes[0].IdLicencia);
            Assert.Null(campo.Lotes[0].RegistrationUser);
            Assert.Null(campo.Lotes[0].ModificationUser);
        }

        [Fact]
        public void Sanitizer_EntidadAnidadaSinMetadatos_SigueRecorriendoHijos()
        {
            var campo = new Campo
            {
                IdLicencia = 1,
                Lotes = new List<Lote>
                {
                    new()
                    {
                        IdLicencia = null,
                        Siembras = null!
                    }
                }
            };

            NestedEntitySanitizer.Sanitize(campo);

            Assert.Single(campo.Lotes);
            Assert.Null(campo.Lotes[0].IdLicencia);
        }

        [Fact]
        public void Sanitizer_RecorreColeccionConItemNuloYSigueConLosDemas()
        {
            var campo = new Campo
            {
                Lotes = new List<Lote>
                {
                    null!,
                    new() { IdLicencia = 9, RegistrationUser = "atacante" }
                }
            };

            NestedEntitySanitizer.Sanitize(campo);

            Assert.Equal(2, campo.Lotes.Count);
            Assert.Null(campo.Lotes.ElementAt(1).IdLicencia);
            Assert.Null(campo.Lotes.ElementAt(1).RegistrationUser);
        }

        [Fact]
        public void Sanitizer_IgnoraIndexadoresYPropiedadesDeSoloEscritura()
        {
            var raiz = new RaizConIndicadorYSoloEscritura
            {
                SoloEscritura = new Lote { IdLicencia = 50 }
            };

            NestedEntitySanitizer.Sanitize(raiz);
        }

        [Fact]
        public void Sanitizer_SiUnGetterLanza_ContinuaConLasDemasPropiedades()
        {
            var raiz = new RaizConGetterQueExplota();

            NestedEntitySanitizer.Sanitize(raiz);

            Assert.Null(raiz.Lote.IdLicencia);
            Assert.Null(raiz.Lote.RegistrationUser);
        }

        [Fact]
        public void Sanitizer_ProfundidadExcesiva_LanzaInvalidOperationException()
        {
            Campo? actual = new Campo { IdLicencia = 1 };
            for (var i = 0; i < 6; i++)
            {
                var lote = new Lote { IdLicencia = 1, Campo = actual };
                actual = new Campo
                {
                    IdLicencia = 1,
                    Lotes = new List<Lote> { lote }
                };
            }

            Assert.Throws<InvalidOperationException>(() => NestedEntitySanitizer.Sanitize(actual));
        }

        [Fact]
        public void Sanitizer_CantidadExcesivaDeNodos_LanzaInvalidOperationException()
        {
            var campo = new Campo
            {
                IdLicencia = 1,
                Lotes = Enumerable.Range(0, NestedEntitySanitizer.MaxNodes)
                    .Select(_ => new Lote { IdLicencia = 1 })
                    .ToList()
            };

            Assert.Throws<InvalidOperationException>(() => NestedEntitySanitizer.Sanitize(campo));
        }

        private sealed class RaizConIndicadorYSoloEscritura
        {
            public Lote? this[int index] => null;

            public Lote? SoloEscritura
            {
                set { }
            }
        }

        private sealed class RaizConGetterQueExplota
        {
            public Lote? Explota => throw new InvalidOperationException("getter roto");

            public Lote Lote { get; } = new()
            {
                IdLicencia = 7,
                RegistrationUser = "atacante"
            };
        }
    }
}
