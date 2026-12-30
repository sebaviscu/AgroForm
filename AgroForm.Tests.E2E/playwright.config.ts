import { defineConfig, devices } from '@playwright/test';

const baseURL = process.env.AGROFORM_E2E_BASE_URL ?? 'https://localhost:7001';
const isCI = Boolean(process.env.CI);

export default defineConfig({
  testDir: './tests',
  outputDir: './test-results',

  // La app comparte sesión/simulación en el servidor: un worker evita
  // carreras entre escenarios y mantiene el smoke determinista.
  fullyParallel: false,
  workers: 1,

  forbidOnly: isCI,
  retries: isCI ? 1 : 0,
  timeout: 30_000,
  expect: { timeout: 7_000 },

  reporter: [
    ['list'],
    ['html', { open: 'never', outputFolder: 'playwright-report' }],
  ],

  use: {
    baseURL,
    // Kestrel local usa certificado de desarrollo.
    ignoreHTTPSErrors: true,
    locale: 'es-AR',
    timezoneId: 'America/Argentina/Buenos_Aires',
    // LocalDB con autenticación SQL puede tardar en el primer login frío;
    // se deja margen sin ocultar fallos (cada test sigue con timeout de 30 s).
    actionTimeout: 20_000,
    navigationTimeout: 20_000,
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
    video: 'retain-on-failure',
  },

  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
});
