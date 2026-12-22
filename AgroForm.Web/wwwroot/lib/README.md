# Librerías front-end self-host

Archivos fijados para evitar CDNs externas y permitir una CSP estricta (`script-src 'self'`).
Descargados desde las URLs exactas indicadas el 22/12/2026. Se conservan las licencias originales de cada paquete.

| Paquete | Versión | Licencia | Origen |
|---|---:|---|---|
| Bootstrap | 5.3.3 | MIT | `https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/` |
| Bootstrap Icons | 1.11.1 | MIT | `https://cdn.jsdelivr.net/npm/bootstrap-icons@1.11.1/` |
| jQuery | 3.7.1 | MIT | `https://code.jquery.com/jquery-3.7.1.min.js` |
| jQuery Validation | 1.21.0 | MIT | `https://cdn.jsdelivr.net/npm/jquery-validation@1.21.0/` |
| jQuery Validation Unobtrusive | 4.0.0 | MIT | `https://cdn.jsdelivr.net/npm/jquery-validation-unobtrusive@4.0.0/` |
| Toastr | 2.1.4 | MIT | `https://cdn.jsdelivr.net/npm/toastr@2.1.4/` |
| DataTables | 2.2.2 | MIT | `https://cdn.datatables.net/2.2.2/` |
| DataTables Buttons | 3.2.1 | MIT | `https://cdn.datatables.net/buttons/3.2.1/` |
| JSZip | 3.10.1 | MIT/GPLv3 | `https://cdnjs.cloudflare.com/ajax/libs/jszip/3.10.1/` |
| pdfmake | 0.3.16 | MIT | `https://cdn.jsdelivr.net/npm/pdfmake@0.3.16/build/` |
| SweetAlert2 | 11.26.28 | MIT | `https://cdn.jsdelivr.net/npm/sweetalert2@11.26.28/` |
| Select2 | 4.0.13 | MIT | `https://cdnjs.cloudflare.com/ajax/libs/select2/4.0.13/` |
| Choices.js | 11.2.4 | MIT | `https://cdn.jsdelivr.net/npm/choices.js@11.2.4/` |
| Phosphor Icons | 2.1.2 | MIT | `https://cdn.jsdelivr.net/npm/@phosphor-icons/web@2.1.2/src/regular/` |
| Leaflet | 1.9.4 | BSD-2-Clause | `https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/` |
| Terraformer | 1.0.9 | MIT | `https://unpkg.com/terraformer@1.0.9/` |
| Terraformer WKT Parser | 1.2.1 | MIT | `https://unpkg.com/terraformer-wkt-parser@1.2.1/` |
| Turf | 7.5.1 | MIT | `https://cdn.jsdelivr.net/npm/@turf/turf@7.5.1/` |
| ApexCharts | 3.35.0 | MIT | `https://cdn.jsdelivr.net/npm/apexcharts@3.35.0/` |
| Chart.js | 4.4.0 | MIT | `https://cdn.jsdelivr.net/npm/chart.js@4.4.0/` |
| chartjs-plugin-datalabels | 2.2.0 | MIT | `https://cdn.jsdelivr.net/npm/chartjs-plugin-datalabels@2.2.0/` |
| SheetJS (xlsx) | 0.18.5 | Apache-2.0 | `https://cdn.jsdelivr.net/npm/xlsx@0.18.5/` |
| html2canvas | 1.4.1 | MIT | `https://cdn.jsdelivr.net/npm/html2canvas@1.4.1/` |
| jsPDF | 2.5.1 | MIT | `https://cdn.jsdelivr.net/npm/jspdf@2.5.1/` |

Notas:
- Phosphor Icons se limita al peso `regular` (`style.css` + fuentes `Phosphor.*`), que es el único usado por las vistas (`.ph`).
- Leaflet conserva `images/` junto a `leaflet.css` para sus controles y marcadores.
- Bootstrap Icons conserva `fonts/` junto a `bootstrap-icons.min.css`.

- DataTables incluye la traducción i18n/es-ES.json (descargada de https://cdn.datatables.net/plug-ins/2.2.2/i18n/es-ES.json).

- Turf se actualizó de 6.5.0 a 7.5.1 y pdfmake de 0.1.53 a 0.3.16 porque las versiones anteriores ejecutaban `new Function` al inicializarse y quedaban bloqueadas por CSP `script-src 'self'` (sin `unsafe-eval`).
