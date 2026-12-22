# Librerías front-end self-host

Archivos fijados para evitar CDNs externas y permitir una CSP estricta (`script-src 'self'`).
Descargados desde las URLs exactas indicadas el 22/12/2026. Se conservan las licencias originales de cada paquete.

| Paquete | Versión | Licencia | Origen |
|---|---:|---|---|
| Bootstrap | 5.3.9 | MIT | `https://cdn.jsdelivr.net/npm/bootstrap@5.3.9/` |
| Bootstrap Icons | 1.13.2 | MIT | `https://cdn.jsdelivr.net/npm/bootstrap-icons@1.13.2/` |
| jQuery | 4.1.0 | MIT | `https://cdn.jsdelivr.net/npm/jquery@4.1.0/dist/jquery.min.js` |
| jQuery Validation | 1.22.1 | MIT | `https://cdn.jsdelivr.net/npm/jquery-validation@1.22.1/` |
| jQuery Validation Unobtrusive | 4.0.0 | MIT | `https://cdn.jsdelivr.net/npm/jquery-validation-unobtrusive@4.0.0/` |
| Toastr | 2.1.4 | MIT | `https://cdn.jsdelivr.net/npm/toastr@2.1.4/` |
| DataTables | 3.1.8 | MIT | `https://cdn.jsdelivr.net/npm/datatables.net@3.1.8/` + `datatables.net-bs5@3.1.8` |
| DataTables Buttons | 4.1.4 | MIT | `https://cdn.jsdelivr.net/npm/datatables.net-buttons@4.1.4/` + `datatables.net-buttons-bs5@4.1.4` |
| JSZip | 3.10.2 | MIT/GPLv3 | `https://cdn.jsdelivr.net/npm/jszip@3.10.2/` |
| pdfmake | 0.3.16 | MIT | `https://cdn.jsdelivr.net/npm/pdfmake@0.3.16/build/` |
| SweetAlert2 | 11.26.28 | MIT | `https://cdn.jsdelivr.net/npm/sweetalert2@11.26.28/` |
| Select2 | 4.2.0 | MIT | `https://cdn.jsdelivr.net/npm/select2@4.2.0/` |
| Choices.js | 11.2.4 | MIT | `https://cdn.jsdelivr.net/npm/choices.js@11.2.4/` |
| Phosphor Icons | 2.1.2 | MIT | `https://cdn.jsdelivr.net/npm/@phosphor-icons/web@2.1.2/src/regular/` |
| Leaflet | 1.9.4 | BSD-2-Clause | `https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/` |
| Turf | 7.5.1 | MIT | `https://cdn.jsdelivr.net/npm/@turf/turf@7.5.1/` |
| ApexCharts | 8.10.1 | MIT | `https://cdn.jsdelivr.net/npm/apexcharts@8.10.1/` |
| Chart.js | 4.6.3 | MIT | `https://cdn.jsdelivr.net/npm/chart.js@4.6.3/` |
| chartjs-plugin-datalabels | 2.2.0 | MIT | `https://cdn.jsdelivr.net/npm/chartjs-plugin-datalabels@2.2.0/` |
| SheetJS (xlsx) | 0.20.3 | Apache-2.0 | `https://cdn.sheetjs.com/xlsx-0.20.3/package/` (oficial; npm quedó en 0.18.5) |
| html2canvas | 1.4.1 | MIT | `https://cdn.jsdelivr.net/npm/html2canvas@1.4.1/` |
| jsPDF | 4.2.1 | MIT | `https://cdn.jsdelivr.net/npm/jspdf@4.2.1/` |

Notas:
- Phosphor Icons se limita al peso `regular` (`style.css` + fuentes `Phosphor.*`), que es el único usado por las vistas (`.ph`).
- Leaflet conserva `images/` junto a `leaflet.css` para sus controles y marcadores.
- Bootstrap Icons conserva `fonts/` junto a `bootstrap-icons.min.css`.

- DataTables incluye la traducción i18n/es-ES.json (descargada de https://cdn.datatables.net/plug-ins/2.2.2/i18n/es-ES.json).

- Turf se actualizó de 6.5.0 a 7.5.1 y pdfmake de 0.1.53 a 0.3.16 porque las versiones anteriores ejecutaban `new Function` al inicializarse y quedaban bloqueadas por CSP `script-src 'self'` (sin `unsafe-eval`).

- SHA256 xlsx.full.min.js 0.20.3: `CC015130AA8521E7F088F88898EBA949CCDCBFB38DF0BD129B44B7273C3A6F41`; SHA256 jspdf.umd.min.js 4.2.1: `E6551FCDC32F09D6853B2C5126D18D01D9447E0DA618A41A11EBEEE0F6C20D54`.
