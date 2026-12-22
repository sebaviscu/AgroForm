import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import * as fs from 'node:fs';

const BASE_URL = process.env.AGROFORM_E2E_BASE_URL ?? 'https://localhost:7001';

interface CspViolation {
  directive: string;
  blocked: string;
  sample: string;
}

const LIBRARY_SCRIPTS = [
  '/lib/bootstrap/5.3.9/bootstrap.bundle.min.js',
  '/lib/jquery/4.1.0/jquery.min.js',
  '/lib/turf/7.5.1/turf.min.js',
  '/lib/jszip/3.10.2/jszip.min.js',
  '/lib/pdfmake/0.3.16/pdfmake.min.js',
  '/lib/pdfmake/0.3.16/vfs_fonts.js',
  '/lib/sweetalert2/11.26.28/sweetalert2.all.min.js',
  '/lib/select2/4.2.0/select2.min.js',
  '/lib/datatables/3.1.8/dataTables.min.js',
  '/lib/datatables/3.1.8/dataTables.bootstrap5.min.js',
  '/lib/datatables-buttons/4.1.4/dataTables.buttons.min.js',
  '/lib/datatables-buttons/4.1.4/buttons.bootstrap5.min.js',
  '/lib/datatables-buttons/4.1.4/buttons.html5.min.js',
  '/lib/datatables-buttons/4.1.4/buttons.print.min.js',
  '/lib/chart.js/4.6.3/chart.umd.min.js',
  '/lib/chartjs-plugin-datalabels/2.2.0/chartjs-plugin-datalabels.min.js',
  '/lib/xlsx/0.20.3/xlsx.full.min.js',
  '/lib/html2canvas/1.4.1/html2canvas.min.js',
  '/lib/jspdf/4.2.1/jspdf.umd.min.js',
  '/lib/apexcharts/8.10.1/apexcharts.min.js',
  '/lib/choices.js/11.2.4/choices.min.js',
  '/lib/toastr/2.1.4/toastr.min.js',
  '/lib/jquery-validation/1.22.1/jquery.validate.min.js',
  '/lib/jquery-validation-unobtrusive/4.0.0/jquery.validate.unobtrusive.min.js',
  '/lib/leaflet/1.9.4/leaflet.js'
];

async function isAppReachable(request: APIRequestContext): Promise<boolean> {
  try {
    const response = await request.get('/Access/Login', {
      failOnStatusCode: false,
      timeout: 10_000
    });
    return response.status() === 200;
  } catch {
    return false;
  }
}

test.beforeEach(async ({ request }) => {
  const reachable = await isAppReachable(request);
  test.skip(
    !reachable,
    `La aplicación no responde en ${BASE_URL}. Iniciá AgroForm.Web y revisá AGROFORM_E2E_BASE_URL.`
  );
});

async function preparePage(page: Page): Promise<{ errors: string[] }> {
  const errors: string[] = [];

  page.on('console', (message) => {
    if (message.type() === 'error') {
      errors.push(`console: ${message.text().slice(0, 300)}`);
    }
  });
  page.on('pageerror', (error) => {
    errors.push(`pageerror: ${String(error).slice(0, 300)}`);
  });
  page.on('requestfailed', (request) => {
    const failure = request.failure()?.errorText ?? '';
    if (failure !== 'net::ERR_ABORTED') {
      errors.push(`requestfailed: ${request.method()} ${request.url()} (${failure})`);
    }
  });
  page.on('response', (response) => {
    if (response.status() >= 400) {
      errors.push(`http ${response.status()}: ${response.url()}`);
    }
  });

  await page.addInitScript(() => {
    const target = window as unknown as { __cspViolations?: CspViolation[] };
    target.__cspViolations = [];
    const record = (event: SecurityPolicyViolationEvent) => {
      target.__cspViolations!.push({
        directive: event.effectiveDirective,
        blocked: event.blockedURI,
        sample: (event.sample || '').slice(0, 160)
      });
    };
    window.addEventListener('securitypolicyviolation', record, true);
    document.addEventListener('securitypolicyviolation', record, true);
  });

  return { errors };
}

async function getCspViolations(page: Page): Promise<CspViolation[]> {
  return page.evaluate(() => {
    const target = window as unknown as { __cspViolations?: CspViolation[] };
    return target.__cspViolations ?? [];
  });
}

function expectEnforcedCsp(headers: Record<string, string>, label: string): void {
  const csp = headers['content-security-policy'] ?? '';
  expect(csp, `${label}: falta Content-Security-Policy`).not.toBe('');
  expect(
    headers['content-security-policy-report-only'],
    `${label}: no debe enviarse Content-Security-Policy-Report-Only`
  ).toBeUndefined();

  const directives = csp.split(';').map((directive) => directive.trim()).filter(Boolean);
  const getDirective = (name: string) =>
    directives.find((directive) => directive === name || directive.startsWith(`${name} `));

  expect(getDirective('default-src')).toBe("default-src 'self'");
  expect(getDirective('script-src')).toBe("script-src 'self'");
  expect(getDirective('script-src-attr')).toBe("script-src-attr 'none'");
  expect(getDirective('object-src')).toBe("object-src 'none'");
  expect(getDirective('frame-ancestors')).toBe("frame-ancestors 'none'");
  expect(getDirective('base-uri')).toBe("base-uri 'self'");
  expect(getDirective('style-src')).toBe("style-src 'self' 'unsafe-inline'");
}

async function injectScripts(page: Page, sources: string[]): Promise<string[]> {
  return page.evaluate(async (urls) => {
    const failed: string[] = [];
    for (const src of urls) {
      await new Promise<void>((resolve) => {
        const script = document.createElement('script');
        script.src = src;
        script.onload = () => resolve();
        script.onerror = () => {
          failed.push(src);
          resolve();
        };
        document.head.appendChild(script);
      });
    }
    return failed;
  }, sources);
}

async function triggerDownload(
  page: Page,
  action: () => Promise<unknown>
): Promise<{ filename: string; bytes: Buffer }> {
  const [download] = await Promise.all([
    page.waitForEvent('download', { timeout: 20_000 }),
    action()
  ]);
  const filePath = await download.path();
  expect(filePath, `No se descargó ${download.suggestedFilename()}`).not.toBeNull();
  return {
    filename: download.suggestedFilename(),
    bytes: fs.readFileSync(filePath!)
  };
}

test('health responde Healthy rápido y sin autenticación', async ({ request }) => {
  const inicio = Date.now();
  const response = await request.get('/health', { timeout: 6_000 });
  const duracionMs = Date.now() - inicio;

  expect(response.status()).toBe(200);
  expect((await response.text()).trim()).toBe('Healthy');
  expect(
    duracionMs,
    `/health tardó ${duracionMs} ms; debe responder con timeout acotado`
  ).toBeLessThan(5_000);
});

test('páginas públicas: CSP enforced, sin errores y fuentes/íconos locales', async ({ page }) => {
  const { errors } = await preparePage(page);
  const paths = ['/', '/privacidad.html', '/Access/Login', '/Access/Registro', '/Access/ReenviarActivacion'];
  const pagesInfo: Record<string, { title: string; bootstrap: string; jquery: string | null; loginForm: boolean }> = {};

  for (const path of paths) {
    const response = await page.goto(path, { waitUntil: 'networkidle' });
    expect(response, `Sin respuesta en ${path}`).not.toBeNull();
    expect(response!.status(), `HTTP en ${path}`).toBe(200);
    expectEnforcedCsp(response!.headers(), path);

    pagesInfo[path] = await page.evaluate(async () => {
      await document.fonts.ready;
      const target = window as unknown as {
        bootstrap?: unknown;
        jQuery?: { fn?: { jquery?: string } };
      };
      return {
        title: document.title,
        bootstrap: typeof target.bootstrap,
        jquery: target.jQuery?.fn?.jquery ?? null,
        loginForm: Boolean(document.getElementById('loginForm'))
      };
    });

    expect(await getCspViolations(page), `Violaciones CSP en ${path}`).toEqual([]);
  }

  expect(pagesInfo['/'].title).toContain('RindeCampo');
  expect(pagesInfo['/'].bootstrap).toBe('object');
  expect(pagesInfo['/Access/Login'].title).toContain('Login');
  expect(pagesInfo['/Access/Login'].jquery).toBe('4.1.0');
  expect(pagesInfo['/Access/Login'].bootstrap).toBe('object');
  expect(pagesInfo['/Access/Login'].loginForm).toBe(true);
  expect(pagesInfo['/Access/Registro'].title).toContain('Crear cuenta');

  // Verifica que los assets de fuentes/íconos self-host referenciados por los CSS existan.
  const assetStatuses = await page.evaluate(async () => {
    const assets = [
      '/lib/bootstrap-icons/1.13.2/fonts/bootstrap-icons.woff2',
      '/lib/phosphor-icons/2.1.2/Phosphor.woff2',
      '/lib/leaflet/1.9.4/images/marker-icon.png'
    ];
    return Promise.all(assets.map(async (asset) => ({ asset, status: (await fetch(asset)).status })));
  });
  for (const { asset, status } of assetStatuses) {
    expect(status, `Asset local ${asset}`).toBe(200);
  }

  expect(await getCspViolations(page)).toEqual([]);
  expect(errors).toEqual([]);
});

test('librerías self-host funcionan bajo CSP (smoke runtime)', async ({ page }) => {
  const { errors } = await preparePage(page);
  const response = await page.goto('/privacidad.html', { waitUntil: 'networkidle' });
  expect(response!.status()).toBe(200);
  expectEnforcedCsp(response!.headers(), '/privacidad.html');

  expect(await injectScripts(page, LIBRARY_SCRIPTS), 'Scripts que no cargaron').toEqual([]);
  await page.addStyleTag({ url: '/lib/leaflet/1.9.4/leaflet.css' });

  const result = (await page.evaluate(async () => {
    const w = window as any;
    const out: Record<string, any> = {};

    // Turf
    const polygon = w.turf.polygon([[[0, 0], [0, 0.01], [0.01, 0.01], [0.01, 0], [0, 0]]]);
    out.turf = {
      area: w.turf.area(polygon),
      length: w.turf.length(w.turf.lineString([[0, 0], [0, 0.01]]), { units: 'meters' })
    };

    // Leaflet: mapa + marcador para validar también las imágenes relativas del CSS.
    const mapElement = document.createElement('div');
    mapElement.style.cssText = 'width:120px;height:120px;';
    document.body.appendChild(mapElement);
    const map = w.L.map(mapElement, { zoomControl: false, attributionControl: false }).setView([0, 0], 1);
    w.L.marker([0, 0]).addTo(map);
    await new Promise((resolve) => setTimeout(resolve, 150));
    out.leaflet = { version: w.L.version, hasMap: Boolean(map) };
    map.remove();
    mapElement.remove();

    // JSZip
    const zipBytes = await new w.JSZip().file('a.txt', 'hola').generateAsync({ type: 'uint8array' });
    out.jszip = zipBytes.length;

    // pdfmake
    const pdfBlob = await w.pdfMake.createPdf({ content: ['hola'] }).getBlob();
    out.pdfmake = pdfBlob.size;

    // SweetAlert2
    const swalPromise = w.Swal.fire({
      title: 'Prueba CSP',
      text: 'ok',
      showConfirmButton: false,
      timer: 100
    });
    await new Promise((resolve) => setTimeout(resolve, 150));
    w.Swal.close();
    out.sweetalert2 = Boolean(swalPromise && typeof swalPromise.then === 'function');

    // Select2
    const select2Element = document.createElement('select');
    select2Element.id = 'smokeSelect2';
    select2Element.innerHTML = '<option value="1">Uno</option>';
    document.body.appendChild(select2Element);
    w.jQuery(select2Element).select2({ data: [{ id: '1', text: 'Uno' }] });
    out.select2 = Boolean(document.querySelector('.select2-container'));
    w.jQuery(select2Element).select2('destroy');
    select2Element.remove();

    // DataTables + i18n local
    const tableContainer = document.createElement('div');
    tableContainer.innerHTML = '<table id="smokeDataTable"><thead><tr><th>A</th></tr></thead><tbody><tr><td>1</td></tr></tbody></table>';
    document.body.appendChild(tableContainer);
    const dataTable = w.jQuery('#smokeDataTable').DataTable({
      language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' }
    });
    for (let i = 0; i < 40; i++) {
      if ((w.jQuery('#smokeDataTable_info').text() || '').trim().length > 0) break;
      await new Promise((resolve) => setTimeout(resolve, 100));
    }
    out.datatable = {
      rows: dataTable.rows().count(),
      info: (w.jQuery('#smokeDataTable_info').text() || '').trim()
    };
    dataTable.destroy();
    tableContainer.remove();

    // Chart.js + datalabels
    const chartCanvas = document.createElement('canvas');
    chartCanvas.width = 200;
    chartCanvas.height = 100;
    document.body.appendChild(chartCanvas);
    const chart = new w.Chart(chartCanvas, {
      type: 'bar',
      data: { labels: ['a'], datasets: [{ data: [1] }] },
      plugins: [w.ChartDataLabels],
      options: { animation: false, plugins: { datalabels: { display: true, color: '#000' } } }
    });
    out.chartjs = Boolean(chart) && typeof w.ChartDataLabels === 'object';
    chart.destroy();
    chartCanvas.remove();

    // ApexCharts (bar + pie, updateOptions/updateSeries)
    const apexBarElement = document.createElement('div');
    apexBarElement.style.cssText = 'width:200px;height:100px;';
    document.body.appendChild(apexBarElement);
    const apexBar = new w.ApexCharts(apexBarElement, {
      chart: { type: 'bar', height: 100 },
      series: [{ name: 'x', data: [1, 2] }],
      xaxis: { categories: ['a', 'b'] }
    });
    await apexBar.render();
    const apexBarOk = Boolean(apexBarElement.querySelector('svg'));
    await apexBar.updateSeries([{ name: 'x', data: [2, 3] }]);
    await apexBar.destroy();
    apexBarElement.remove();

    const apexPieElement = document.createElement('div');
    apexPieElement.style.cssText = 'width:200px;height:160px;';
    document.body.appendChild(apexPieElement);
    const apexPie = new w.ApexCharts(apexPieElement, {
      series: [],
      chart: { type: 'pie', height: 160 },
      labels: []
    });
    await apexPie.render();
    await apexPie.updateOptions({
      series: [10, 20],
      labels: ['A', 'B'],
      tooltip: { y: { formatter: (value: number) => String(value) } }
    });
    const apexPieOk = Boolean(apexPieElement.querySelector('svg'));
    await apexPie.destroy();
    apexPieElement.remove();
    out.apexcharts = apexBarOk && apexPieOk;

    // Choices.js
    const choicesElement = document.createElement('select');
    choicesElement.id = 'smokeChoices';
    choicesElement.innerHTML = '<option value="1">Uno</option>';
    document.body.appendChild(choicesElement);
    const choices = new w.Choices(choicesElement, { searchEnabled: false });
    out.choices = Boolean(document.querySelector('.choices'));
    choices.destroy();
    choicesElement.remove();

    // SheetJS (XLSX)
    const workbook = w.XLSX.utils.book_new();
    const worksheet = w.XLSX.utils.json_to_sheet([
      { Nombre: 'Lote Ñandú', Superficie: 12.5 },
      { Nombre: 'Lote 2', Superficie: 8.25 }
    ]);
    w.XLSX.utils.book_append_sheet(workbook, worksheet, 'Datos');
    const xlsxBytes = w.XLSX.write(workbook, { bookType: 'xlsx', type: 'array' });
    const readWorkbook = w.XLSX.read(xlsxBytes, { type: 'array' });
    out.xlsx = {
      bytes: xlsxBytes.byteLength,
      sheet: readWorkbook.SheetNames[0],
      cell: readWorkbook.Sheets.Datos?.A2?.v
    };

    // html2canvas
    const captureElement = document.createElement('div');
    captureElement.textContent = 'hola';
    captureElement.style.cssText = 'width:40px;height:20px;background:#fff;color:#000;';
    document.body.appendChild(captureElement);
    const captured = await w.html2canvas(captureElement);
    out.html2canvas = captured.width > 0;
    captureElement.remove();

    // jsPDF (texto + imagen + página)
    const { jsPDF } = w.jspdf;
    const jsPdf = new jsPDF('landscape', 'mm', 'a4');
    jsPdf.text('Prueba jsPDF', 10, 10);
    const logoCanvas = document.createElement('canvas');
    logoCanvas.width = 20;
    logoCanvas.height = 10;
    const logoContext = logoCanvas.getContext('2d');
    if (!logoContext) throw new Error('No se pudo obtener el contexto 2D');
    logoContext.fillStyle = '#198754';
    logoContext.fillRect(0, 0, 20, 10);
    jsPdf.addImage(logoCanvas.toDataURL('image/png'), 'PNG', 10, 20, 20, 10);
    jsPdf.addPage();
    const jsPdfBlob = jsPdf.output('blob');
    out.jspdf = { size: jsPdfBlob.size, pages: jsPdf.getNumberOfPages() };

    // jQuery Validation
    const form = document.createElement('form');
    form.id = 'smokeValidation';
    form.innerHTML = '<input name="campo" required>';
    document.body.appendChild(form);
    const validator = w.jQuery(form).validate({ rules: { campo: { required: true } } });
    out.validation = validator.form() === false;
    w.jQuery(form).remove();

    // Toastr
    w.toastr.success('Prueba toastr');
    out.toastr = Boolean(document.querySelector('.toast'));
    w.jQuery('.toast').remove();

    return out;
  })) as Record<string, any>;

  expect(result.turf.area).toBeGreaterThan(0);
  expect(result.turf.length).toBeGreaterThan(0);
  expect(result.leaflet).toEqual({ version: '1.9.4', hasMap: true });
  expect(result.jszip).toBeGreaterThan(0);
  expect(result.pdfmake).toBeGreaterThan(0);
  expect(result.sweetalert2).toBe(true);
  expect(result.select2).toBe(true);
  expect(result.datatable).toEqual({ rows: 1, info: 'Mostrando 1 a 1 de 1 registros' });
  expect(result.chartjs).toBe(true);
  expect(result.apexcharts).toBe(true);
  expect(result.choices).toBe(true);
  expect(result.xlsx).toEqual({ bytes: expect.any(Number), sheet: 'Datos', cell: 'Lote Ñandú' });
  expect(result.xlsx.bytes).toBeGreaterThan(0);
  expect(result.html2canvas).toBe(true);
  expect(result.jspdf.pages).toBe(2);
  expect(result.jspdf.size).toBeGreaterThan(0);
  expect(result.validation).toBe(true);
  expect(result.toastr).toBe(true);

  expect(await getCspViolations(page)).toEqual([]);
  expect(errors).toEqual([]);
});

test('exportaciones PDF/XLSX por botones y descarga directa funcionan bajo CSP', async ({ page }) => {
  const { errors } = await preparePage(page);
  const response = await page.goto('/privacidad.html', { waitUntil: 'networkidle' });
  expect(response!.status()).toBe(200);
  expectEnforcedCsp(response!.headers(), '/privacidad.html');

  const exportScripts = [
    '/lib/jquery/4.1.0/jquery.min.js',
    '/lib/datatables/3.1.8/dataTables.min.js',
    '/lib/datatables/3.1.8/dataTables.bootstrap5.min.js',
    '/lib/datatables-buttons/4.1.4/dataTables.buttons.min.js',
    '/lib/datatables-buttons/4.1.4/buttons.bootstrap5.min.js',
    '/lib/datatables-buttons/4.1.4/buttons.html5.min.js',
    '/lib/datatables-buttons/4.1.4/buttons.print.min.js',
    '/lib/jszip/3.10.2/jszip.min.js',
    '/lib/pdfmake/0.3.16/pdfmake.min.js',
    '/lib/pdfmake/0.3.16/vfs_fonts.js',
    '/lib/xlsx/0.20.3/xlsx.full.min.js',
    '/lib/jspdf/4.2.1/jspdf.umd.min.js'
  ];
  expect(await injectScripts(page, exportScripts), 'Scripts que no cargaron').toEqual([]);

  const setup = await page.evaluate(async () => {
    const w = window as any;
    const container = document.createElement('div');
    container.innerHTML = '<table id="runtimeExportTable"><thead><tr><th>Nombre</th><th>Valor</th></tr></thead><tbody><tr><td>Uno</td><td>10</td></tr><tr><td>Dos</td><td>20</td></tr></tbody></table>';
    document.body.appendChild(container);
    const table = w.jQuery('#runtimeExportTable').DataTable({
      dom: 'Bfrtip',
      language: { url: '/lib/datatables/3.1.8/i18n/es-ES.json' },
      buttons: [
        { extend: 'excel', text: 'Excel', title: 'Prueba' },
        { extend: 'pdf', text: 'PDF', title: 'Prueba' }
      ]
    });
    for (let i = 0; i < 40; i++) {
      if (table.rows().count() === 2 && (w.jQuery('#runtimeExportTable_info').text() || '').trim().length > 0) break;
      await new Promise((resolve) => setTimeout(resolve, 100));
    }
    const workbook = w.XLSX.utils.book_new();
    w.XLSX.utils.book_append_sheet(workbook, w.XLSX.utils.aoa_to_sheet([['A'], [1]]), 'Datos');
    w.__runtimeWorkbook = workbook;
    return { rows: table.rows().count() };
  });
  expect(setup).toEqual({ rows: 2 });

  await page.waitForSelector('.buttons-excel');
  await page.waitForSelector('.buttons-pdf');

  const excel = await triggerDownload(page, () => page.click('.buttons-excel'));
  expect(excel.filename).toMatch(/\.xlsx$/i);
  expect(excel.bytes.length).toBeGreaterThan(100);
  expect(excel.bytes.subarray(0, 2).toString('latin1')).toBe('PK');

  const pdf = await triggerDownload(page, () => page.click('.buttons-pdf'));
  expect(pdf.filename).toMatch(/\.pdf$/i);
  expect(pdf.bytes.subarray(0, 5).toString('latin1')).toBe('%PDF-');

  const sheet = await triggerDownload(page, () =>
    page.evaluate(() => {
      const w = window as any;
      w.XLSX.writeFile(w.__runtimeWorkbook, 'runtime-xlsx.xlsx');
    })
  );
  expect(sheet.filename).toBe('runtime-xlsx.xlsx');
  expect(sheet.bytes.subarray(0, 2).toString('latin1')).toBe('PK');

  const jsPdf = await triggerDownload(page, () =>
    page.evaluate(() => {
      const w = window as any;
      const { jsPDF } = w.jspdf;
      const doc = new jsPDF();
      doc.text('Prueba', 10, 10);
      doc.save('runtime-jspdf.pdf');
    })
  );
  expect(jsPdf.filename).toBe('runtime-jspdf.pdf');
  expect(jsPdf.bytes.subarray(0, 5).toString('latin1')).toBe('%PDF-');

  expect(await getCspViolations(page)).toEqual([]);
  expect(errors).toEqual([]);
});
