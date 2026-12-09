import { spawn } from 'node:child_process';
import { createRequire } from 'node:module';
import process from 'node:process';

const require = createRequire(import.meta.url);
const playwrightCli = require.resolve('@playwright/test/cli');
const baseURL = process.env.AGROFORM_E2E_BASE_URL || 'https://localhost:7001';

// Ejecuta el CLI con el mismo Node y sin shell: evita EINVAL con npx.cmd en
// Windows y no interpreta metacaracteres de la URL.
const child = spawn(process.execPath, [playwrightCli, 'codegen', baseURL], {
  stdio: 'inherit',
});

child.on('exit', (code) => process.exit(code ?? 0));
child.on('error', (error) => {
  console.error(`No se pudo iniciar Playwright codegen: ${error.message}`);
  process.exit(1);
});
