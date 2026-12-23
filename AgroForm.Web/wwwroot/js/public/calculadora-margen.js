(function (root, factory) {
  'use strict';

  var api = factory();

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  }

  if (root && root.document) {
    if (root.document.readyState === 'loading') {
      root.document.addEventListener('DOMContentLoaded', function () {
        initCalculadora(root.document, api);
      });
    } else {
      initCalculadora(root.document, api);
    }
  }
})(typeof window !== 'undefined' ? window : null, function () {
  'use strict';

  function parsearNumero(texto) {
    if (typeof texto === 'number') {
      return Number.isFinite(texto) ? texto : NaN;
    }
    if (typeof texto !== 'string') {
      return NaN;
    }

    var limpio = texto.trim().replace(/\s+/g, '').replace(/\$/g, '');
    if (!limpio) {
      return NaN;
    }

    var signo = 1;
    if (limpio.charAt(0) === '-') {
      signo = -1;
      limpio = limpio.slice(1);
    } else if (limpio.charAt(0) === '+') {
      limpio = limpio.slice(1);
    }
    if (!limpio) {
      return NaN;
    }

    var ultimaComa = limpio.lastIndexOf(',');
    var ultimoPunto = limpio.lastIndexOf('.');

    if (ultimaComa !== -1 && ultimoPunto !== -1) {
      if (ultimaComa > ultimoPunto) {
        // Formato es-AR: 1.234.567,89
        limpio = limpio.replace(/\./g, '').replace(',', '.');
      } else {
        // Formato con coma de miles: 1,234,567.89
        limpio = limpio.replace(/,/g, '');
      }
    } else if (ultimaComa !== -1) {
      if ((limpio.match(/,/g) || []).length > 1) {
        return NaN;
      }
      // Coma decimal: 3,5
      limpio = limpio.replace(',', '.');
    } else if (ultimoPunto !== -1) {
      // En es-AR los puntos en grupos de 3 pueden ser separadores de miles: 1.200.000
      if (/^\d{1,3}(\.\d{3})+$/.test(limpio)) {
        limpio = limpio.replace(/\./g, '');
      }
    }

    if (!/^\d+(\.\d+)?$/.test(limpio)) {
      return NaN;
    }

    var numero = Number(limpio);
    if (!Number.isFinite(numero)) {
      return NaN;
    }
    return numero * signo;
  }

  function calcularMargen(datos) {
    var entrada = datos || {};
    var superficie = entrada.superficieHa;
    var rinde = entrada.rindeTnHa;
    var precio = entrada.precioTn;
    var costo = entrada.costoTotal;
    var errores = [];

    if (!Number.isFinite(superficie) || superficie <= 0) {
      errores.push('Ingresá una superficie mayor a 0.');
    }
    if (!Number.isFinite(rinde) || rinde < 0) {
      errores.push('Ingresá un rinde válido (0 o mayor).');
    }
    if (!Number.isFinite(precio) || precio < 0) {
      errores.push('Ingresá un precio de grano válido (0 o mayor).');
    }
    if (!Number.isFinite(costo) || costo < 0) {
      errores.push('Ingresá un costo total válido (0 o mayor).');
    }

    if (errores.length > 0) {
      return { success: false, errores: errores };
    }

    var produccionTn = superficie * rinde;
    var ingreso = produccionTn * precio;
    var costoPorHa = costo / superficie;
    var costoPorTn = produccionTn > 0 ? costo / produccionTn : null;
    var margen = ingreso - costo;
    var margenPorHa = margen / superficie;
    var margenPct = ingreso > 0 ? (margen / ingreso) * 100 : null;

    return {
      success: true,
      produccionTn: produccionTn,
      ingreso: ingreso,
      costoPorHa: costoPorHa,
      costoPorTn: costoPorTn,
      margen: margen,
      margenPorHa: margenPorHa,
      margenPct: margenPct
    };
  }

  function formatearNumero(valor, decimales) {
    if (valor === null || valor === undefined || !Number.isFinite(valor)) {
      return '—';
    }
    var minimo = typeof decimales === 'number' ? decimales : 0;
    var maximo = typeof decimales === 'number' ? decimales : 2;
    try {
      return new Intl.NumberFormat('es-AR', {
        minimumFractionDigits: minimo,
        maximumFractionDigits: maximo
      }).format(valor);
    } catch (error) {
      return String(valor);
    }
  }

  function formatearMoneda(valor) {
    if (valor === null || valor === undefined || !Number.isFinite(valor)) {
      return '—';
    }
    var prefijo = valor < 0 ? '-$ ' : '$ ';
    return prefijo + formatearNumero(Math.abs(valor), 0);
  }

  function initCalculadora(doc, api) {
    var form = doc.getElementById('calculadoraMargenForm');
    if (!form) {
      return;
    }

    var errorBox = doc.getElementById('calcError');
    var results = doc.getElementById('calcResults');
    var superficie = doc.getElementById('calcSuperficie');
    var rinde = doc.getElementById('calcRinde');
    var precio = doc.getElementById('calcPrecio');
    var costo = doc.getElementById('calcCosto');

    if (!errorBox || !results || !superficie || !rinde || !precio || !costo) {
      return;
    }

    function setText(id, texto) {
      var elemento = doc.getElementById(id);
      if (elemento) {
        elemento.textContent = texto;
      }
    }

    form.addEventListener('submit', function (event) {
      event.preventDefault();

      var resultado = api.calcularMargen({
        superficieHa: api.parsearNumero(superficie.value),
        rindeTnHa: api.parsearNumero(rinde.value),
        precioTn: api.parsearNumero(precio.value),
        costoTotal: api.parsearNumero(costo.value)
      });

      if (!resultado.success) {
        results.hidden = true;
        errorBox.hidden = false;
        errorBox.textContent = resultado.errores.join(' ');
        return;
      }

      errorBox.hidden = true;
      errorBox.textContent = '';
      setText('calcProduccion', api.formatearNumero(resultado.produccionTn, 2));
      setText('calcIngreso', api.formatearMoneda(resultado.ingreso));
      setText('calcCostoHa', api.formatearMoneda(resultado.costoPorHa));
      setText('calcCostoTn', api.formatearMoneda(resultado.costoPorTn));
      setText('calcMargen', api.formatearMoneda(resultado.margen));
      setText('calcMargenHa', api.formatearMoneda(resultado.margenPorHa));
      setText('calcMargenPct', resultado.margenPct === null ? '—' : api.formatearNumero(resultado.margenPct, 1));
      results.hidden = false;
    });

    form.addEventListener('reset', function () {
      results.hidden = true;
      errorBox.hidden = true;
      errorBox.textContent = '';
    });
  }

  return {
    parsearNumero: parsearNumero,
    calcularMargen: calcularMargen,
    formatearNumero: formatearNumero,
    formatearMoneda: formatearMoneda
  };
});
