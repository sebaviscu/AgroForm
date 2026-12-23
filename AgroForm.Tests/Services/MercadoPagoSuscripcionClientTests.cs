using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.MercadoPago;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class MercadoPagoSuscripcionClientTests
    {
        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            {
                _responder = responder;
            }

            public List<HttpRequestMessage> Requests { get; } = new();
            public List<string?> Bodies { get; } = new();

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Requests.Add(request);
                Bodies.Add(request.Content == null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken));
                return await _responder(request, cancellationToken);
            }
        }

        private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK)
            => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        private static StubHandler Handler(string json, HttpStatusCode status = HttpStatusCode.OK)
            => new((_, _) => Task.FromResult(JsonResponse(json, status)));

        private static MercadoPagoSuscripcionClient Crear(
            StubHandler handler,
            Dictionary<string, string?>? config = null)
        {
            var settings = new Dictionary<string, string?>
            {
                ["MercadoPago:AccessToken"] = "token-de-prueba"
            };
            if (config != null)
            {
                foreach (var item in config)
                    settings[item.Key] = item.Value;
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();
            var httpClient = new HttpClient(handler);
            return new MercadoPagoSuscripcionClient(
                httpClient,
                configuration,
                NullLogger<MercadoPagoSuscripcionClient>.Instance);
        }

        private const string PreapprovalJson = """
        {
          "id": 123456789,
          "status": "authorized",
          "reason": "Plan Premium",
          "external_reference": "licencia-1-abc",
          "preapproval_plan_id": "plan-1",
          "payer_email": "pagador@test.local",
          "init_point": "https://mp.test/init",
          "sandbox_init_point": "https://sandbox.mp.test/init",
          "back_url": "https://app.test/Suscripcion/Estado",
          "next_payment_date": "2027-01-23T10:00:00.000-03:00",
          "date_created": "2026-12-23T09:00:00.000-03:00",
          "status_detail": "accredited",
          "auto_recurring": {
            "frequency": 1,
            "frequency_type": "months",
            "transaction_amount": 29900.50,
            "currency_id": "ars",
            "start_date": "2026-12-23T10:00:00.000-03:00",
            "end_date": "2027-12-23T10:00:00.000-03:00"
          }
        }
        """;

        private const string PlanJson = """
        {
          "id": "plan-123",
          "status": "active",
          "init_point": "https://mp.test/plan-init",
          "back_url": "https://app.test/Suscripcion/Estado",
          "reason": "Plan Anual",
          "date_created": "2026-12-23T09:00:00.000-03:00",
          "auto_recurring": {
            "frequency": 3,
            "frequency_type": "months",
            "transaction_amount": "59900.00",
            "currency_id": "ars",
            "repetitions": 4,
            "free_trial": { "frequency": 30, "frequency_type": "days" }
          }
        }
        """;

        private const string PagoAutorizadoJson = """
        {
          "id": 555,
          "preapproval_id": "pre-1",
          "external_reference": "licencia-1-abc",
          "status": "processed",
          "status_detail": "processed",
          "transaction_amount": 29900,
          "currency_id": "ars",
          "date_approved": "2027-01-23T10:00:00.000-03:00",
          "period_start": "2027-01-23T00:00:00.000-03:00",
          "period_end": "2027-02-23T00:00:00.000-03:00",
          "next_payment_date": "2027-02-23T00:00:00.000-03:00",
          "payment": {
            "id": 987654321,
            "status": "approved",
            "status_detail": "accredited_payment",
            "transaction_amount": 29900,
            "currency_id": "ars",
            "date_approved": "2027-01-23T10:05:00.000-03:00",
            "money_release_date": "2027-01-25T10:00:00.000-03:00",
            "transaction_details": { "net_received_amount": 28255.50 }
          }
        }
        """;

        private const string PagoJson = """
        {
          "id": 987654321,
          "preapproval_id": "pre-1",
          "external_reference": "licencia-1-abc",
          "status": "approved",
          "status_detail": "accredited_payment",
          "transaction_amount": 29900,
          "currency_id": "ars",
          "date_approved": "2027-01-23T10:05:00.000-03:00",
          "money_release_date": "2027-01-25T10:00:00.000-03:00",
          "transaction_details": { "net_received_amount": 28255.50 }
        }
        """;

        // ============================================================
        // Configuración y token
        // ============================================================

        [Fact]
        public async Task SinAccessToken_LanzaErrorDeConfiguracion()
        {
            var handler = Handler("{}");
            var client = Crear(handler, new Dictionary<string, string?> { ["MercadoPago:AccessToken"] = "" });

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() =>
                client.CrearPreapprovalAsync(new MercadoPagoPreapprovalRequest()));

            Assert.Equal("CONFIGURATION_ERROR", ex.ErrorCode);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task BaseUrlYTimeoutConfigurados_SeAplicanAlRequest()
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler, new Dictionary<string, string?>
            {
                ["MercadoPago:BaseUrl"] = "https://mp.test/",
                ["MercadoPago:TimeoutSeconds"] = "abc"
            });

            await client.ObtenerPreapprovalAsync("123");

            var request = Assert.Single(handler.Requests);
            Assert.Equal("https://mp.test/preapproval/123", request.RequestUri!.ToString());
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal("token-de-prueba", request.Headers.Authorization.Parameter);
        }

        [Fact]
        public async Task BaseUrlVacioYTimeoutCero_UsaDefaults()
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler, new Dictionary<string, string?>
            {
                ["MercadoPago:BaseUrl"] = " ",
                ["MercadoPago:TimeoutSeconds"] = "0"
            });

            await client.ObtenerPreapprovalAsync("123");

            var request = Assert.Single(handler.Requests);
            Assert.Equal("https://api.mercadopago.com/preapproval/123", request.RequestUri!.ToString());
        }

        // ============================================================
        // Crear preapproval
        // ============================================================

        [Fact]
        public async Task CrearPreapproval_ConTodosLosCampos_ArmaBodyYHeaders()
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler);

            var result = await client.CrearPreapprovalAsync(new MercadoPagoPreapprovalRequest
            {
                Reason = "Plan Premium",
                ExternalReference = "licencia-1-abc",
                BackUrl = "https://app.test/Suscripcion/Estado",
                PayerEmail = "pagador@test.local",
                Status = "pending",
                Monto = 29900.50m,
                Moneda = "ars",
                FrecuenciaMeses = 1,
                FrequencyType = "months",
                FechaInicio = new DateTime(2026, 12, 23, 10, 0, 0),
                FechaFin = new DateTime(2027, 12, 23, 10, 0, 0),
                PreapprovalPlanId = "plan-1"
            });

            Assert.Equal("123456789", result.Id);
            Assert.Equal("authorized", result.Estado);
            Assert.Equal(29900.50m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);
            Assert.Equal("pagador@test.local", result.PayerEmail);
            Assert.Equal("https://mp.test/init", result.InitPoint);
            Assert.Equal("https://sandbox.mp.test/init", result.SandboxInitPoint);
            Assert.Equal(new DateTime(2027, 1, 23, 10, 0, 0), result.FechaProximoPago);
            Assert.Equal(new DateTime(2026, 12, 23, 9, 0, 0), result.FechaCreacion);
            Assert.Equal(new DateTime(2026, 12, 23, 10, 0, 0), result.FechaInicio);
            Assert.Equal(new DateTime(2027, 12, 23, 10, 0, 0), result.FechaFin);

            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.mercadopago.com/preapproval", request.RequestUri!.ToString());
            Assert.Equal(new MediaTypeWithQualityHeaderValue("application/json"), request.Headers.Accept.Single());

            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            var root = body.RootElement;
            Assert.Equal("Plan Premium", root.GetProperty("reason").GetString());
            Assert.Equal("licencia-1-abc", root.GetProperty("external_reference").GetString());
            Assert.Equal("https://app.test/Suscripcion/Estado", root.GetProperty("back_url").GetString());
            Assert.Equal("pending", root.GetProperty("status").GetString());
            Assert.Equal("pagador@test.local", root.GetProperty("payer_email").GetString());
            Assert.Equal("plan-1", root.GetProperty("preapproval_plan_id").GetString());

            var auto = root.GetProperty("auto_recurring");
            Assert.Equal(1, auto.GetProperty("frequency").GetInt32());
            Assert.Equal("months", auto.GetProperty("frequency_type").GetString());
            Assert.Equal(29900.50m, auto.GetProperty("transaction_amount").GetDecimal());
            Assert.Equal("ars", auto.GetProperty("currency_id").GetString());
            Assert.Equal("2026-12-23T10:00:00.000-03:00", auto.GetProperty("start_date").GetString());
            Assert.Equal("2027-12-23T10:00:00.000-03:00", auto.GetProperty("end_date").GetString());
        }

        [Fact]
        public async Task CrearPreapproval_Minimal_UsaDefaultsYOrmiteOpcionales()
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler);

            await client.CrearPreapprovalAsync(new MercadoPagoPreapprovalRequest
            {
                Reason = "Plan",
                ExternalReference = "ref-1",
                BackUrl = "https://app.test/back",
                Status = "",
                Monto = 100m,
                Moneda = "",
                FrecuenciaMeses = 1,
                FrequencyType = ""
            });

            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            var root = body.RootElement;
            Assert.Equal("pending", root.GetProperty("status").GetString());
            Assert.False(root.TryGetProperty("payer_email", out _));
            Assert.False(root.TryGetProperty("preapproval_plan_id", out _));
            var auto = root.GetProperty("auto_recurring");
            Assert.Equal("months", auto.GetProperty("frequency_type").GetString());
            Assert.Equal("ARS", auto.GetProperty("currency_id").GetString());
            Assert.False(auto.TryGetProperty("start_date", out _));
            Assert.False(auto.TryGetProperty("end_date", out _));
        }

        [Fact]
        public async Task ParseoPreapproval_ToleraCamposFaltantesYValoresPorDefecto()
        {
            var json = """
            {
              "id": 123,
              "status": "",
              "payer": { "email": "payer@test.local" },
              "auto_recurring": {
                "frequency": 0,
                "transaction_amount": "abc",
                "currency_id": ""
              }
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPreapprovalAsync("123");

            Assert.Equal("123", result.Id);
            Assert.Equal("pending", result.Estado);
            Assert.Equal("payer@test.local", result.PayerEmail);
            Assert.Equal(0m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);
            Assert.Null(result.FechaInicio);
            Assert.Null(result.FechaProximoPago);
        }

        [Fact]
        public async Task ParseoPreapproval_SinAutoRecurringYConPayerNoObjeto()
        {
            var json = """{ "id": 123, "status": "pending", "payer": "no-objeto" }""";
            var client = Crear(Handler(json));

            var result = await client.ObtenerPreapprovalAsync("123");

            Assert.Equal(0m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Null(result.PayerEmail);
        }

        [Fact]
        public async Task ParseoPreapproval_FechasSinOffsetEInvalidas()
        {
            var json = """
            {
              "id": 123,
              "status": "pending",
              "next_payment_date": "2027-01-23T10:00:00",
              "date_created": "no-es-fecha",
              "status_detail": null,
              "auto_recurring": {
                "frequency": 99999999999,
                "transaction_amount": 100,
                "currency_id": "ARS",
                "start_date": 123
              }
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPreapprovalAsync("123");

            Assert.Equal(new DateTime(2027, 1, 23, 10, 0, 0), result.FechaProximoPago);
            Assert.Null(result.FechaCreacion);
            Assert.Null(result.StatusDetail);
            Assert.Equal(1, result.FrecuenciaMeses);
            Assert.Null(result.FechaInicio);
        }

        [Theory]
        [InlineData("no-json")]
        [InlineData("[]")]
        [InlineData("""{ "status": "pending" }""")]
        public async Task ParseoPreapproval_Invalido_LanzaExcepcionTipada(string json)
        {
            var client = Crear(Handler(json));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPreapprovalAsync("123"));

            Assert.Equal("MERCADO_PAGO_INVALID_RESPONSE", ex.ErrorCode);
        }

        [Fact]
        public async Task Constructor_ConfiguracionNulaOSinToken_LanzaConfigurationError()
        {
            var handler = Handler(PreapprovalJson);
            var sinConfig = new MercadoPagoSuscripcionClient(
                new HttpClient(handler),
                null!,
                NullLogger<MercadoPagoSuscripcionClient>.Instance);

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => sinConfig.ObtenerPreapprovalAsync("123"));
            Assert.Equal("CONFIGURATION_ERROR", ex.ErrorCode);

            var configSinToken = new ConfigurationBuilder().Build();
            var sinToken = new MercadoPagoSuscripcionClient(
                new HttpClient(handler),
                configSinToken,
                NullLogger<MercadoPagoSuscripcionClient>.Instance);
            var ex2 = await Assert.ThrowsAsync<MercadoPagoException>(() => sinToken.ObtenerPreapprovalAsync("123"));
            Assert.Equal("CONFIGURATION_ERROR", ex2.ErrorCode);
        }

        [Fact]
        public async Task ParseoPreapproval_AutoRecurringNoObjetoValoresNulosYFechaZ()
        {
            var json = """
            {
              "id": "p",
              "status": null,
              "next_payment_date": "2026-12-23T13:00:00Z",
              "auto_recurring": {
                "transaction_amount": null,
                "currency_id": null,
                "frequency": -99999999999
              }
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPreapprovalAsync("p");

            Assert.Equal("pending", result.Estado);
            Assert.Equal(new DateTime(2026, 12, 23, 10, 0, 0), result.FechaProximoPago);
            Assert.Equal(0m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);

            var noObjeto = Crear(Handler("""{ "id": "p", "auto_recurring": "no-objeto" }"""));
            var resultadoNoObjeto = await noObjeto.ObtenerPreapprovalAsync("p");
            Assert.Equal(0m, resultadoNoObjeto.Monto);
            Assert.Equal("ARS", resultadoNoObjeto.Moneda);
            Assert.Equal(1, resultadoNoObjeto.FrecuenciaMeses);

            var sinFrecuencia = Crear(Handler("""{ "id": "p", "auto_recurring": { "transaction_amount": true } }"""));
            var resultadoSinFrecuencia = await sinFrecuencia.ObtenerPreapprovalAsync("p");
            Assert.Equal(0m, resultadoSinFrecuencia.Monto);
            Assert.Equal(1, resultadoSinFrecuencia.FrecuenciaMeses);

            var fechaConOffsetInvalido = Crear(Handler("""
            { "id": "p", "next_payment_date": "2027-01-23T10:00:00+99:99" }
            """));
            var resultadoFechaInvalida = await fechaConOffsetInvalido.ObtenerPreapprovalAsync("p");
            Assert.Null(resultadoFechaInvalida.FechaProximoPago);
        }

        // ============================================================
        // Obtener / actualizar / buscar
        // ============================================================

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ObtenerPreapproval_IdInvalido_LanzaExcepcion(string id)
        {
            var client = Crear(Handler(PreapprovalJson));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPreapprovalAsync(id));

            Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
        }

        [Fact]
        public async Task ActualizarPreapproval_ConTodosLosCampos_EnviaPutYBodyCompleto()
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler);

            var result = await client.ActualizarPreapprovalAsync("id con espacio", new MercadoPagoPreapprovalUpdateRequest
            {
                Status = "paused",
                Reason = "Pausa",
                Monto = 1500m,
                Moneda = "ARS"
            });

            Assert.Equal("123456789", result.Id);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("https://api.mercadopago.com/preapproval/id%20con%20espacio", request.RequestUri!.AbsoluteUri);
            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            Assert.Equal("paused", body.RootElement.GetProperty("status").GetString());
            Assert.Equal("Pausa", body.RootElement.GetProperty("reason").GetString());
            Assert.Equal(1500m, body.RootElement.GetProperty("auto_recurring").GetProperty("transaction_amount").GetDecimal());
            Assert.Equal("ARS", body.RootElement.GetProperty("auto_recurring").GetProperty("currency_id").GetString());
        }

        [Theory]
        [InlineData("paused", null, null, null)]
        [InlineData(null, null, 100d, null)]
        [InlineData(null, null, null, "USD")]
        [InlineData(null, null, null, null)]
        public async Task ActualizarPreapproval_BodyMinimo_OrmiteCampos(
            string? status,
            string? reason,
            double? monto,
            string? moneda)
        {
            var handler = Handler(PreapprovalJson);
            var client = Crear(handler);

            await client.ActualizarPreapprovalAsync("123", new MercadoPagoPreapprovalUpdateRequest
            {
                Status = status,
                Reason = reason,
                Monto = (decimal?)monto,
                Moneda = moneda
            });

            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            var root = body.RootElement;
            Assert.Equal(status != null, root.TryGetProperty("status", out _));
            Assert.Equal(reason != null, root.TryGetProperty("reason", out _));
            Assert.Equal(monto.HasValue || moneda != null, root.TryGetProperty("auto_recurring", out _));
            if (root.TryGetProperty("auto_recurring", out var auto))
            {
                Assert.Equal(monto.HasValue, auto.TryGetProperty("transaction_amount", out _));
                Assert.Equal(moneda != null, auto.TryGetProperty("currency_id", out _));
            }
        }

        [Fact]
        public async Task BuscarPreapprovals_SinFiltrosYConFiltros_ArmaQueryYLista()
        {
            var searchJson = $$"""{ "results": [{{PreapprovalJson}}, {{PreapprovalJson}}] }""";
            var handler = Handler(searchJson);
            var client = Crear(handler);

            var sinFiltros = await client.BuscarPreapprovalsAsync();
            var conFiltros = await client.BuscarPreapprovalsAsync("licencia-1 abc", "plan/1");

            Assert.Equal(2, sinFiltros.Count);
            Assert.Equal(2, conFiltros.Count);
            Assert.Equal("https://api.mercadopago.com/preapproval/search", handler.Requests[0].RequestUri!.AbsoluteUri);
            Assert.Equal(
                "https://api.mercadopago.com/preapproval/search?external_reference=licencia-1%20abc&preapproval_plan_id=plan%2F1",
                handler.Requests[1].RequestUri!.AbsoluteUri);
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("""{ "results": null }""")]
        [InlineData("""{ "results": "no-array" }""")]
        [InlineData("""{ "results": [ "no-objeto" ] }""")]
        [InlineData("""{ "results": [ { "status": "pending" } ] }""")]
        public async Task BuscarPreapprovals_RespuestaInvalida_LanzaExcepcion(string json)
        {
            var client = Crear(Handler(json));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.BuscarPreapprovalsAsync());

            Assert.Equal("MERCADO_PAGO_INVALID_RESPONSE", ex.ErrorCode);
        }

        // ============================================================
        // Planes
        // ============================================================

        [Fact]
        public async Task CrearPlan_CompletoYParseo()
        {
            var handler = Handler(PlanJson);
            var client = Crear(handler);

            var result = await client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest
            {
                Reason = "Plan Anual",
                BackUrl = "https://app.test/Suscripcion/Estado",
                Monto = 59900m,
                Moneda = "ars",
                FrecuenciaMeses = 3,
                FrequencyType = "months",
                Repetitions = 4,
                FreeTrialDias = 30
            });

            Assert.Equal("plan-123", result.Id);
            Assert.Equal("active", result.Estado);
            Assert.Equal(59900m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(3, result.FrecuenciaMeses);
            Assert.Equal(4, result.Repetitions);
            Assert.Equal(30, result.FreeTrialDias);
            Assert.Equal("https://mp.test/plan-init", result.InitPoint);
            Assert.Equal(new DateTime(2026, 12, 23, 9, 0, 0), result.FechaCreacion);

            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.mercadopago.com/preapproval_plan", request.RequestUri!.ToString());
            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            var auto = body.RootElement.GetProperty("auto_recurring");
            Assert.Equal(3, auto.GetProperty("frequency").GetInt32());
            Assert.Equal("months", auto.GetProperty("frequency_type").GetString());
            Assert.Equal(59900m, auto.GetProperty("transaction_amount").GetDecimal());
            Assert.Equal("ars", auto.GetProperty("currency_id").GetString());
            Assert.Equal(4, auto.GetProperty("repetitions").GetInt32());
            Assert.Equal(30, auto.GetProperty("free_trial").GetProperty("frequency").GetInt32());
            Assert.Equal("days", auto.GetProperty("free_trial").GetProperty("frequency_type").GetString());
        }

        [Fact]
        public async Task CrearPlan_MinimalYDefault()
        {
            var handler = Handler("""{ "id": "plan-1" }""");
            var client = Crear(handler);

            var result = await client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest
            {
                Reason = "Plan",
                BackUrl = "https://app.test/back",
                Monto = 100m,
                Moneda = "",
                FrecuenciaMeses = 1,
                FrequencyType = "",
                FreeTrialDias = 0
            });

            Assert.Equal("plan-1", result.Id);
            Assert.Equal("pending", result.Estado);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);
            Assert.Null(result.FreeTrialDias);
            using var body = JsonDocument.Parse(handler.Bodies[0]!);
            var auto = body.RootElement.GetProperty("auto_recurring");
            Assert.Equal("months", auto.GetProperty("frequency_type").GetString());
            Assert.Equal("ARS", auto.GetProperty("currency_id").GetString());
            Assert.False(auto.TryGetProperty("repetitions", out _));
            Assert.False(auto.TryGetProperty("free_trial", out _));
        }

        [Fact]
        public async Task ActualizarPlan_EnviaPutYParseo()
        {
            var handler = Handler(PlanJson);
            var client = Crear(handler);

            var result = await client.ActualizarPreapprovalPlanAsync("plan-123", new MercadoPagoPreapprovalPlanRequest
            {
                Reason = "Plan Anual",
                BackUrl = "https://app.test/back",
                Monto = 59900m
            });

            Assert.Equal("plan-123", result.Id);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("https://api.mercadopago.com/preapproval_plan/plan-123", request.RequestUri!.ToString());
        }

        [Fact]
        public async Task ParseoPlan_AutoRecurringNoObjetoYDefaults()
        {
            var json = """{ "id": "plan-1", "auto_recurring": "no-objeto" }""";
            var client = Crear(Handler(json));

            var result = await client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest());

            Assert.Equal(0m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);

            var sinFreeTrial = Crear(Handler("""{ "id": "plan-2", "auto_recurring": { "frequency": 1 } }"""));
            var resultadoSinFreeTrial = await sinFreeTrial.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest());
            Assert.Equal(1, resultadoSinFreeTrial.FrecuenciaMeses);
            Assert.Null(resultadoSinFreeTrial.FreeTrialDias);
        }

        [Fact]
        public async Task ParseoPlan_AutoRecurringIncompletoYDefaults()
        {
            var json = """
            {
              "id": "plan-1",
              "auto_recurring": {
                "frequency": 0,
                "transaction_amount": 100,
                "currency_id": "",
                "free_trial": "no-objeto"
              }
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest());

            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);
            Assert.Null(result.FreeTrialDias);
            Assert.Null(result.Repetitions);
        }

        [Fact]
        public async Task ParseoPlan_SinAutoRecurring()
        {
            var client = Crear(Handler("""{ "id": "plan-1" }"""));

            var result = await client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest());

            Assert.Equal(0m, result.Monto);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(1, result.FrecuenciaMeses);
        }

        [Theory]
        [InlineData("no-json")]
        [InlineData("[]")]
        [InlineData("""{ "status": "active" }""")]
        public async Task ParseoPlan_Invalido_LanzaExcepcion(string json)
        {
            var client = Crear(Handler(json));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.CrearPreapprovalPlanAsync(new MercadoPagoPreapprovalPlanRequest()));

            Assert.Equal("MERCADO_PAGO_INVALID_RESPONSE", ex.ErrorCode);
        }

        [Fact]
        public async Task ActualizarPlan_IdInvalido_LanzaExcepcion()
        {
            var client = Crear(Handler(PlanJson));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() =>
                client.ActualizarPreapprovalPlanAsync("", new MercadoPagoPreapprovalPlanRequest()));

            Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
        }

        // ============================================================
        // Pagos
        // ============================================================

        [Fact]
        public async Task ObtenerPagoAutorizado_MapeaPaymentAnidadoYComision()
        {
            var handler = Handler(PagoAutorizadoJson);
            var client = Crear(handler);

            var result = await client.ObtenerPagoAutorizadoAsync("555");

            Assert.Equal("987654321", result.Id);
            Assert.Equal("555", result.AuthorizedPaymentId);
            Assert.Equal("pre-1", result.PreapprovalId);
            Assert.Equal("licencia-1-abc", result.ExternalReference);
            Assert.Equal("approved", result.Estado);
            Assert.Equal(29900m, result.Importe);
            Assert.Equal(28255.50m, result.Neto);
            Assert.Equal(1644.50m, result.Comision);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(new DateTime(2027, 1, 23, 10, 0, 0), result.FechaPago);
            Assert.Equal(new DateTime(2027, 1, 25, 10, 0, 0), result.FechaAcreditacion);
            Assert.Equal(new DateTime(2027, 1, 23, 0, 0, 0), result.PeriodoDesde);
            Assert.Equal(new DateTime(2027, 2, 23, 0, 0, 0), result.PeriodoHasta);
            Assert.Equal(new DateTime(2027, 2, 23, 0, 0, 0), result.ProximoPago);
            Assert.Equal("accredited_payment", result.Motivo);
            Assert.Equal("https://api.mercadopago.com/authorized_payments/555", Assert.Single(handler.Requests).RequestUri!.ToString());
        }

        [Fact]
        public async Task ObtenerPagoAutorizado_ProcesadoConPaymentRechazado_MapeaRejected()
        {
            var json = """
            {
              "id": 556,
              "preapproval_id": "pre-1",
              "external_reference": "licencia-1-abc",
              "status": "processed",
              "status_detail": "processed",
              "transaction_amount": 29900,
              "currency_id": "ars",
              "period_start": "2027-01-23T00:00:00.000-03:00",
              "period_end": "2027-02-23T00:00:00.000-03:00",
              "payment": {
                "id": 987654322,
                "status": "rejected",
                "status_detail": "cc_rejected_insufficient_amount",
                "transaction_amount": 29900,
                "currency_id": "ars"
              }
            }
            """;

            var result = await Crear(Handler(json)).ObtenerPagoAutorizadoAsync("556");

            Assert.Equal("rejected", result.Estado);
            Assert.Equal("cc_rejected_insufficient_amount", result.Motivo);
            Assert.Equal("987654322", result.Id);
        }

        [Theory]
        [InlineData("scheduled", "pending")]
        [InlineData("recycling", "pending")]
        [InlineData("processed", "pending")]
        [InlineData("cancelled", "cancelled")]
        [InlineData("canceled", "cancelled")]
        [InlineData("approved", "approved")]
        public async Task ObtenerPagoAutorizado_SinPayment_NormalizaEstadoCargo(string estadoCargo, string esperado)
        {
            var json = $$"""
            {
              "id": 557,
              "preapproval_id": "pre-1",
              "status": "{{estadoCargo}}",
              "status_detail": "detalle-cargo",
              "transaction_amount": 100,
              "currency_id": "ars"
            }
            """;

            var result = await Crear(Handler(json)).ObtenerPagoAutorizadoAsync("557");

            Assert.Equal(esperado, result.Estado);
            Assert.Equal("detalle-cargo", result.Motivo);
        }

        [Fact]
        public async Task ObtenerPagoAutorizado_SinPayment_UsaIdAutorizadoYDefaults()
        {
            var json = """
            {
              "id": 555,
              "status": "",
              "transaction_amount": 100,
              "currency_id": "ars"
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPagoAutorizadoAsync("555");

            Assert.Equal("555", result.Id);
            Assert.Equal("pending", result.Estado);
            Assert.Equal(100m, result.Importe);
            Assert.Null(result.Neto);
            Assert.Null(result.Comision);
            Assert.Equal("ARS", result.Moneda);
            Assert.Null(result.FechaPago);
            Assert.Null(result.FechaAcreditacion);
            Assert.Null(result.PreapprovalId);
            Assert.Null(result.ExternalReference);
            Assert.Null(result.Motivo);
        }

        [Fact]
        public async Task ObtenerPagoAutorizado_SoloIdYPaymentSinIdNiMoneda()
        {
            var soloId = Crear(Handler("""{ "id": "auth-only" }"""));
            var resultadoSoloId = await soloId.ObtenerPagoAutorizadoAsync("auth-only");
            Assert.Equal("auth-only", resultadoSoloId.Id);
            Assert.Equal(0m, resultadoSoloId.Importe);
            Assert.Equal("ARS", resultadoSoloId.Moneda);
            Assert.Null(resultadoSoloId.FechaPago);

            var json = """
            {
              "id": "auth-2",
              "money_release_date": "2027-01-25T10:00:00",
              "payment": {
                "transaction_amount": 50
              }
            }
            """;
            var client = Crear(Handler(json));
            var resultado = await client.ObtenerPagoAutorizadoAsync("auth-2");

            Assert.Equal("auth-2", resultado.Id);
            Assert.Equal(50m, resultado.Importe);
            Assert.Equal("ARS", resultado.Moneda);
            Assert.Equal(new DateTime(2027, 1, 25, 10, 0, 0), resultado.FechaAcreditacion);
            Assert.Null(resultado.FechaPago);
            Assert.Equal("pending", resultado.Estado);

            var vacio = Crear(Handler("""{ "id": "auth-3", "payment": { } }"""));
            var resultadoVacio = await vacio.ObtenerPagoAutorizadoAsync("auth-3");
            Assert.Equal("auth-3", resultadoVacio.Id);
            Assert.Equal(0m, resultadoVacio.Importe);
            Assert.Equal("ARS", resultadoVacio.Moneda);
            Assert.Null(resultadoVacio.FechaPago);

            var anidado = Crear(Handler("""
            {
              "id": "auth-4",
              "payment": {
                "id": "pay-4",
                "preapproval_id": "pre-4",
                "external_reference": "ref-4",
                "status": "approved",
                "transaction_amount": 10,
                "currency_id": "USD",
                "date_approved": "2027-01-23T10:00:00",
                "money_release_date": "2027-01-25T10:00:00"
              }
            }
            """));
            var resultadoAnidado = await anidado.ObtenerPagoAutorizadoAsync("auth-4");
            Assert.Equal("pay-4", resultadoAnidado.Id);
            Assert.Equal("pre-4", resultadoAnidado.PreapprovalId);
            Assert.Equal("ref-4", resultadoAnidado.ExternalReference);
            Assert.Equal("approved", resultadoAnidado.Estado);
            Assert.Equal("USD", resultadoAnidado.Moneda);
            Assert.Equal(10m, resultadoAnidado.Importe);
            Assert.Equal(new DateTime(2027, 1, 23, 10, 0, 0), resultadoAnidado.FechaPago);
            Assert.Equal(new DateTime(2027, 1, 25, 10, 0, 0), resultadoAnidado.FechaAcreditacion);
        }

        [Fact]
        public async Task ObtenerPagoAutorizado_PaymentParcialConFallbacksYNetoMayorAlImporte()
        {
            var json = """
            {
              "id": "auth-1",
              "currency_id": "",
              "payment": {
                "id": "pay-1",
                "transaction_amount": 100,
                "status": "approved",
                "currency_id": "USD",
                "date_approved": "2027-01-23T10:00:00",
                "net_received_amount": 150,
                "transaction_details": { "otro": 1 },
                "status_detail": "detail"
              }
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPagoAutorizadoAsync("auth-1");

            Assert.Equal("pay-1", result.Id);
            Assert.Equal("approved", result.Estado);
            Assert.Equal(100m, result.Importe);
            Assert.Equal(150m, result.Neto);
            Assert.Null(result.Comision);
            Assert.Equal("USD", result.Moneda);
            Assert.Equal(new DateTime(2027, 1, 23, 10, 0, 0), result.FechaPago);
            Assert.Equal("detail", result.Motivo);
        }

        [Theory]
        [InlineData("no-json")]
        [InlineData("[]")]
        [InlineData("""{ "status": "approved" }""")]
        public async Task ObtenerPagoAutorizado_Invalido_LanzaExcepcion(string json)
        {
            var client = Crear(Handler(json));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPagoAutorizadoAsync("1"));

            Assert.Equal("MERCADO_PAGO_INVALID_RESPONSE", ex.ErrorCode);
        }

        [Fact]
        public async Task ObtenerPago_MapeaPaymentDirecto()
        {
            var handler = Handler(PagoJson);
            var client = Crear(handler);

            var result = await client.ObtenerPagoAsync("987654321");

            Assert.Equal("987654321", result.Id);
            Assert.Equal("pre-1", result.PreapprovalId);
            Assert.Equal("licencia-1-abc", result.ExternalReference);
            Assert.Equal("approved", result.Estado);
            Assert.Equal(29900m, result.Importe);
            Assert.Equal(28255.50m, result.Neto);
            Assert.Equal(1644.50m, result.Comision);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(new DateTime(2027, 1, 23, 10, 5, 0), result.FechaPago);
            Assert.Equal(new DateTime(2027, 1, 25, 10, 0, 0), result.FechaAcreditacion);
            Assert.Equal("accredited_payment", result.Motivo);
            Assert.Equal("https://api.mercadopago.com/v1/payments/987654321", Assert.Single(handler.Requests).RequestUri!.ToString());
        }

        [Fact]
        public async Task ObtenerPago_MetadataYFallbacks()
        {
            var json = """
            {
              "id": 10,
              "metadata": { "preapproval_id": "pre-meta" },
              "status": "",
              "transaction_amount": 50,
              "currency_id": "",
              "date_created": "2027-01-01T00:00:00",
              "net_received_amount": 45
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPagoAsync("10");

            Assert.Equal("pre-meta", result.PreapprovalId);
            Assert.Equal("pending", result.Estado);
            Assert.Equal("ARS", result.Moneda);
            Assert.Equal(45m, result.Neto);
            Assert.Equal(5m, result.Comision);
            Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0), result.FechaPago);
        }

        [Fact]
        public async Task ObtenerPago_SinMetadataObjetoNiTransactionDetails()
        {
            var json = """
            {
              "id": 10,
              "metadata": "no-objeto",
              "transaction_details": "no-objeto",
              "transaction_amount": 50,
              "net_received_amount": 60
            }
            """;
            var client = Crear(Handler(json));

            var result = await client.ObtenerPagoAsync("10");

            Assert.Null(result.PreapprovalId);
            Assert.Equal(60m, result.Neto);
            Assert.Null(result.Comision);
        }

        [Fact]
        public async Task ObtenerPago_SinNetoNiMeta()
        {
            var json = """{ "id": 10, "transaction_amount": 50 }""";
            var client = Crear(Handler(json));

            var result = await client.ObtenerPagoAsync("10");

            Assert.Null(result.PreapprovalId);
            Assert.Null(result.Neto);
            Assert.Null(result.Comision);
            Assert.Equal(0m, result.Neto ?? 0m);
        }

        [Theory]
        [InlineData("no-json")]
        [InlineData("[]")]
        [InlineData("""{ "status": "approved" }""")]
        public async Task ObtenerPago_Invalido_LanzaExcepcion(string json)
        {
            var client = Crear(Handler(json));

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPagoAsync("1"));

            Assert.Equal("MERCADO_PAGO_INVALID_RESPONSE", ex.ErrorCode);
        }

        // ============================================================
        // Errores HTTP / red / timeout
        // ============================================================

        [Fact]
        public async Task RespuestaHttpNoExitosa_LanzaExcepcionConStatus()
        {
            var handler = Handler("""{ "message": "error" }""", HttpStatusCode.BadRequest);
            var client = Crear(handler);

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPreapprovalAsync("123"));

            Assert.Equal("MERCADO_PAGO_HTTP_ERROR", ex.ErrorCode);
            Assert.Equal(400, ex.StatusCode);
            Assert.Contains("400", ex.Message);
        }

        [Fact]
        public async Task ErrorDeRed_SeTraduceAExcepcionTipada()
        {
            var handler = new StubHandler((_, _) => throw new HttpRequestException("sin red"));
            var client = Crear(handler);

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPreapprovalAsync("123"));

            Assert.Equal("MERCADO_PAGO_CONNECTION_ERROR", ex.ErrorCode);
            Assert.NotNull(ex.InnerException);
        }

        [Fact]
        public async Task Timeout_SeTraduceAExcepcionTipada()
        {
            var handler = new StubHandler((_, _) =>
                Task.FromException<HttpResponseMessage>(new OperationCanceledException()));
            var client = Crear(handler, new Dictionary<string, string?> { ["MercadoPago:TimeoutSeconds"] = "1" });

            var ex = await Assert.ThrowsAsync<MercadoPagoException>(() => client.ObtenerPreapprovalAsync("123"));

            Assert.Equal("MERCADO_PAGO_TIMEOUT", ex.ErrorCode);
        }

        [Fact]
        public async Task CancelacionDelCaller_SePropaga()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var handler = new StubHandler((_, ct) => Task.FromCanceled<HttpResponseMessage>(ct));
            var client = Crear(handler);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                client.ObtenerPreapprovalAsync("123", cts.Token));
        }
    }
}
