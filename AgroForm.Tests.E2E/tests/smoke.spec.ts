import {
  expect,
  test,
  type APIRequestContext,
  type BrowserContext,
  type Page,
  type Response,
} from '@playwright/test';

const BASE_URL = process.env.AGROFORM_E2E_BASE_URL ?? 'https://localhost:7001';

const EMAIL = process.env.AGROFORM_E2E_EMAIL?.trim();
const PASSWORD = process.env.AGROFORM_E2E_PASSWORD;
const SUPERADMIN_EMAIL = process.env.AGROFORM_E2E_SUPERADMIN_EMAIL?.trim();
const SUPERADMIN_PASSWORD = process.env.AGROFORM_E2E_SUPERADMIN_PASSWORD;

const ANTIFORGERY_FIELD = '__RequestVerificationToken';
const ANTIFORGERY_HEADER = 'X-CSRF-TOKEN';
// El FormTagHelper agrega el token al <form method="post"> del login. Si una
// vista no lo renderizara, /Access/AccessDenied es anónima y usa el layout
// compartido, que incluye @Html.AntiForgeryToken(). Así se obtiene un request
// token válido sin modificar la app.
const ANTIFORGERY_BOOTSTRAP_PATH = '/Access/AccessDenied';

let appReachable: boolean | undefined;

async function isAppReachable(request: APIRequestContext): Promise<boolean> {
  if (appReachable !== undefined) return appReachable;

  try {
    const response = await request.get('/Access/Login', {
      failOnStatusCode: false,
      timeout: 10_000,
    });
    appReachable = response.status() === 200;
  } catch {
    appReachable = false;
  }

  return appReachable;
}

test.beforeEach(async ({ request }) => {
  const reachable = await isAppReachable(request);
  test.skip(
    !reachable,
    `La aplicación no responde en ${BASE_URL}. Iniciá Kestrel y revisá AGROFORM_E2E_BASE_URL.`
  );
});

async function getAntiforgeryToken(
  context: BrowserContext,
  page?: Page
): Promise<string | null> {
  if (page) {
    const input = page.locator(`input[name="${ANTIFORGERY_FIELD}"]`).first();
    if ((await input.count()) > 0) {
      const value = await input.inputValue();
      if (value) return value;
    }
  }

  const response = await context.request.get(ANTIFORGERY_BOOTSTRAP_PATH, {
    failOnStatusCode: false,
    timeout: 15_000,
  });
  if (!response.ok()) return null;

  const html = await response.text();
  const match = html.match(
    /<input[^>]*name="__RequestVerificationToken"[^>]*value="([^"]+)"/i
  );
  return match?.[1] ?? null;
}

async function injectAntiforgeryToken(page: Page, token: string): Promise<void> {
  await page.locator('form').first().evaluate(
    (form, { name, value }) => {
      form.querySelectorAll(`input[name="${name}"]`).forEach((input) => input.remove());

      const input = form.ownerDocument.createElement('input');
      input.type = 'hidden';
      input.name = name;
      input.value = value;
      form.appendChild(input);
    },
    { name: ANTIFORGERY_FIELD, value: token }
  );
}

async function submitLogin(
  page: Page,
  context: BrowserContext,
  email: string,
  password: string
): Promise<Response> {
  await page.goto('/Access/Login');
  await expect(page.locator('input[name="email"]')).toBeVisible();

  const token = await getAntiforgeryToken(context, page);
  if (!token) {
    throw new Error(
      `No se pudo obtener un token antiforgery de la página ni desde ${ANTIFORGERY_BOOTSTRAP_PATH}.`
    );
  }

  // No reemplazar el token que ya generó el FormTagHelper: el form nativo
  // funciona tal cual. Solo se inyecta si la vista no lo incluyera.
  if ((await page.locator(`input[name="${ANTIFORGERY_FIELD}"]`).count()) === 0) {
    await injectAntiforgeryToken(page, token);
  }

  await page.locator('input[name="email"]').fill(email);
  await page.locator('input[name="password"]').fill(password);

  const responsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === 'POST' &&
      new URL(response.url()).pathname.toLowerCase() === '/access/login',
    { timeout: 20_000 }
  );

  await page.getByRole('button', { name: /iniciar sesión/i }).click();
  const response = await responsePromise;
  await page.waitForLoadState('domcontentloaded');

  return response;
}

async function loginAs(
  page: Page,
  context: BrowserContext,
  email: string,
  password: string
): Promise<void> {
  const response = await submitLogin(page, context, email, password);

  if (response.status() === 400) {
    throw new Error(
      'El POST de login fue rechazado con 400 (antiforgery). ' +
        'Revisá el input __RequestVerificationToken del formulario y la cookie X-CSRF-TOKEN.'
    );
  }

  if (new URL(page.url()).pathname.toLowerCase() === '/access/login') {
    const alert = page.locator('.alert-danger');
    const alertText = (await alert.count())
      ? (await alert.innerText()).trim()
      : '(sin mensaje visible)';
    throw new Error(`El login no redirigió (HTTP ${response.status()}): ${alertText}`);
  }

  const authCookie = (await context.cookies()).find(
    (cookie) => cookie.name === 'AgroFormAuth'
  );
  expect(authCookie?.value, 'La cookie AgroFormAuth debe existir tras el login').toBeTruthy();
}

function authHeaders(extra: Record<string, string> = {}): Record<string, string> {
  return {
    Accept: 'application/json',
    'X-Requested-With': 'XMLHttpRequest',
    ...extra,
  };
}

test('muestra el login y rechaza credenciales inválidas', async ({ page, context }) => {
  await page.goto('/Access/Login');
  await expect(page.getByRole('heading', { name: 'RindeCampo' })).toBeVisible();
  await expect(page.getByText('Ingresa a tu cuenta')).toBeVisible();
  await expect(page.locator('input[name="email"]')).toBeVisible();
  await expect(page.locator('input[name="password"]')).toBeVisible();
  await expect(page.getByRole('button', { name: /iniciar sesión/i })).toBeVisible();

  // Email único para no bloquear una cuenta real por reintentos.
  const invalidEmail = `e2e-invalido-${Date.now()}@example.invalid`;
  const response = await submitLogin(
    page,
    context,
    invalidEmail,
    'ClaveIncorrecta-123!'
  );

  expect(response.status(), 'Credenciales inválidas deben responder 200 con el form').toBe(200);
  await expect(page).toHaveURL(/\/Access\/Login\/?$/i);
  await expect(page.locator('.alert-danger')).toContainText(
    /email o contraseña incorrectos/i
  );
});

test('inicia sesión con credenciales válidas', async ({ page, context }) => {
  test.skip(
    !EMAIL || !PASSWORD,
    'Definí AGROFORM_E2E_EMAIL y AGROFORM_E2E_PASSWORD para ejecutar este escenario.'
  );

  await loginAs(page, context, EMAIL!, PASSWORD!);

  await expect(page).not.toHaveURL(/\/Access\/Login/i);
  const cookies = await context.cookies();
  expect(cookies.some((cookie) => cookie.name === 'AgroFormAuth' && cookie.value)).toBe(true);
});

test('navega autenticado a Home', async ({ page, context }) => {
  test.skip(
    !EMAIL || !PASSWORD,
    'Definí AGROFORM_E2E_EMAIL y AGROFORM_E2E_PASSWORD para ejecutar este escenario.'
  );

  await loginAs(page, context, EMAIL!, PASSWORD!);

  const pathAfterLogin = new URL(page.url()).pathname.toLowerCase();
  test.skip(
    pathAfterLogin.startsWith('/administrador'),
    'AGROFORM_E2E_EMAIL corresponde a un SuperAdmin; usá un usuario de licencia para validar Home.'
  );

  await page.goto('/Home/Index');
  await expect(page).toHaveURL(/\/Home\/Index\/?$/i);
  await expect(page.locator('#sidebar')).toBeVisible();
  await expect(page.getByText('Dashboard', { exact: true })).toBeVisible();
  await expect(page.locator('#content')).toBeVisible();
});

test('rechaza un POST AJAX sin token CSRF y lo acepta con token', async ({
  page,
  context,
}) => {
  test.skip(
    !EMAIL || !PASSWORD,
    'Definí AGROFORM_E2E_EMAIL y AGROFORM_E2E_PASSWORD para ejecutar este escenario.'
  );

  await loginAs(page, context, EMAIL!, PASSWORD!);

  const token = await getAntiforgeryToken(context, page);
  expect(
    token,
    'La página autenticada debe incluir el input __RequestVerificationToken del layout'
  ).toBeTruthy();

  const endpoint = '/Simulacion/DetenerSimulacion';

  const withoutToken = await context.request.post(endpoint, {
    headers: authHeaders(),
    failOnStatusCode: false,
  });
  expect(
    withoutToken.status(),
    'Sin header X-CSRF-TOKEN el POST debe ser rechazado por antiforgery'
  ).toBe(400);

  const withToken = await context.request.post(endpoint, {
    headers: authHeaders({ [ANTIFORGERY_HEADER]: token! }),
    failOnStatusCode: false,
  });
  expect(
    withToken.status(),
    'Con header X-CSRF-TOKEN el POST debe pasar la validación antiforgery'
  ).toBe(200);

  const payload = (await withToken.json()) as { success?: boolean };
  expect(payload).toHaveProperty('success');
  expect(typeof payload.success).toBe('boolean');
});

test('simula y detiene una licencia como SuperAdmin', async ({ page, context }) => {
  test.skip(
    !SUPERADMIN_EMAIL || !SUPERADMIN_PASSWORD,
    'Definí AGROFORM_E2E_SUPERADMIN_EMAIL y AGROFORM_E2E_SUPERADMIN_PASSWORD para ejecutar este escenario.'
  );

  await loginAs(page, context, SUPERADMIN_EMAIL!, SUPERADMIN_PASSWORD!);

  const token = await getAntiforgeryToken(context, page);
  expect(token, 'La consola de administración debe incluir el token antiforgery').toBeTruthy();

  const licensesResponse = await context.request.get('/Administrador/GetAll', {
    headers: authHeaders(),
    failOnStatusCode: false,
  });
  expect(licensesResponse.status(), 'GET /Administrador/GetAll debe responder 200').toBe(200);

  const licensesPayload = (await licensesResponse.json()) as {
    listObject?: Array<{ id?: number }>;
  };
  const licenses = (licensesPayload.listObject ?? []).filter(
    (license): license is { id: number } => typeof license.id === 'number'
  );
  test.skip(licenses.length === 0, 'No hay licencias disponibles para simular.');

  const licenciaId = licenses[0].id;
  let simulationStarted = false;

  try {
    const simulationResponse = await context.request.post('/Simulacion/SimularLicencia', {
      headers: authHeaders({
        'Content-Type': 'application/json',
        [ANTIFORGERY_HEADER]: token!,
      }),
      data: licenciaId,
      failOnStatusCode: false,
    });
    expect(simulationResponse.status(), 'SimularLicencia debe responder 200').toBe(200);

    const simulation = (await simulationResponse.json()) as {
      success?: boolean;
      isSimulating?: boolean;
      licenciaId?: number;
    };
    expect(simulation.success).toBe(true);
    expect(simulation.isSimulating).toBe(true);
    expect(simulation.licenciaId).toBe(licenciaId);
    simulationStarted = true;

    const stateResponse = await context.request.get('/Simulacion/GetEstadoSimulacion', {
      headers: authHeaders(),
      failOnStatusCode: false,
    });
    expect(stateResponse.status()).toBe(200);
    const state = (await stateResponse.json()) as {
      isSimulating?: boolean;
      licenciaActual?: number | null;
    };
    expect(state.isSimulating).toBe(true);
    expect(state.licenciaActual).toBe(licenciaId);

    // La licencia simulada ya tiene licencia: Home deja de redirigir a /Administrador
    // y layout.js muestra el banner de simulación.
    await page.goto('/Home/Index');
    await expect(page.locator('#sidebar')).toBeVisible();
    await expect(page.locator('#bannerSimulacionContainer')).not.toHaveClass(/d-none/, {
      timeout: 10_000,
    });
    await expect(page.locator('#licenciaSimulada')).toHaveText(String(licenciaId));
  } finally {
    if (simulationStarted) {
      try {
        const cleanupToken = await getAntiforgeryToken(context, page);
        if (cleanupToken) {
          await context.request.post('/Simulacion/DetenerSimulacion', {
            headers: authHeaders({ [ANTIFORGERY_HEADER]: cleanupToken }),
            failOnStatusCode: false,
          });
        }
      } catch {
        // La cookie/sesión del test se descarta al cerrar el contexto.
      }
    }
  }
});
