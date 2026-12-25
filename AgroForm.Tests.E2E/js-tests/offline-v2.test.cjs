'use strict';

const { describe, it, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const RAIZ_WEB = path.resolve(__dirname, '..', '..', 'AgroForm.Web');
const RUTA_CORE = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline-core.js');
const RUTA_JS = path.join(RAIZ_WEB, 'wwwroot', 'js', 'views', 'offline.js');
const RUTA_VISTA = path.join(RAIZ_WEB, 'Views', 'Offline', 'Index.cshtml');
const sourceCore = fs.readFileSync(RUTA_CORE, 'utf8');
const core = require(RUTA_CORE);

function bootstrapBase(overrides = {}) {
  return {
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    campania: { id: 3, nombre: '2026/27', estado: 'EnCurso' },
    lotes: [
      { id: 10, nombre: 'Lote 1', campoNombre: 'Campo A', idCicloActivo: 44, idCultivoActivo: 7 },
      { id: 11, nombre: 'Lote 2', campoNombre: 'Campo A', idCicloActivo: null, idCultivoActivo: null }
    ],
    cultivos: [
      { id: 7, nombre: 'Soja' },
      { id: 8, nombre: 'Maíz' }
    ],
    operaciones: {
      siembra: {
        idTipoActividad: 2,
        metodosSiembra: [
          { id: 1, nombre: 'Directa' },
          { id: 2, nombre: 'Convencional' }
        ]
      },
      pulverizacion: {
        idTipoActividad: 3,
        productos: [
          { id: 20, nombre: 'Glifosato' },
          { id: 21, nombre: 'Atrazina' }
        ]
      },
      fertilizacion: {
        idTipoActividad: 4,
        nutrientes: [
          { id: 30, nombre: 'Nitrógeno' },
          { id: 31, nombre: 'Fósforo' }
        ],
        tiposFertilizante: [
          { id: 40, nombre: 'Urea' },
          { id: 41, nombre: 'Fosfato' }
        ],
        metodosAplicacion: [
          { id: 50, nombre: 'Voleo' },
          { id: 51, nombre: 'Incorporado' }
        ]
      },
      cosecha: { idTipoActividad: 7 },
      gasto: {
        tiposGasto: [
          { id: 0, nombre: 'Sueldo' },
          { id: 1, nombre: 'Combustible' },
          { id: 4, nombre: 'Otros' }
        ]
      }
    },
    unidades: {
      superficie: { id: 6, nombre: 'Hectárea', sigla: 'Ha' },
      densidad: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      volumen: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisPulverizacion: { id: 3, nombre: 'Litro por Hectárea', sigla: 'Lt/Ha' },
      dosisFertilizacion: { id: 1, nombre: 'Kilogramo por Hectárea', sigla: 'Kg/Ha' },
      cantidad: { id: 2, nombre: 'Kilogramo', sigla: 'Kg' },
      rendimiento: { id: 7, nombre: 'Tonelada por Hectárea', sigla: 'Tn/Ha' },
      superficieCosechada: { id: 6, nombre: 'Hectárea', sigla: 'Ha' }
    },
    fechaServidor: '2026-12-22',
    esDolarDefault: false,
    ...overrides
  };
}

function itemCrear(overrides = {}) {
  return {
    claveIdempotencia: 'clave-1',
    accion: 'crear',
    tipo: 'siembra',
    idEntidad: null,
    idTipoActividad: 2,
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    fecha: '2026-12-22',
    payload: {
      claveIdempotencia: 'clave-1',
      fecha: '2026-12-22',
      lotesIds: [10],
      tipoIdActividad: 2,
      observacion: '',
      datosEspecificos: { costo: 0, esDolar: false, idCultivo: 7 }
    },
    idLicencia: 5,
    idUsuario: 9,
    idCampania: 3,
    estado: 'pendiente',
    error: '',
    adjunto: null,
    ...overrides
  };
}

function itemActualizar(overrides = {}) {
  return itemCrear({
    claveIdempotencia: 'up-1',
    accion: 'actualizar',
    idEntidad: 77,
    etiqueta: 'Siembra · Lote 1 · 2026-12-23',
    fecha: '2026-12-23',
    payload: {
      idLabor: 77,
      idLote: 10,
      lotesIds: [10],
      fecha: '2026-12-23',
      tipoIdActividad: 2,
      observacion: 'Corregida',
      idCicloCultivo: 44,
      claveIdempotencia: 'up-1',
      datosEspecificos: { costo: 1200, esDolar: false, idCultivo: 7 }
    },
    ...overrides
  });
}

function itemEliminar(overrides = {}) {
  return itemCrear({
    claveIdempotencia: 'del-1',
    accion: 'eliminar',
    tipo: 'siembra',
    idEntidad: 77,
    idTipoActividad: 2,
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    payload: {},
    ...overrides
  });
}

function itemGasto(overrides = {}) {
  return itemCrear({
    claveIdempotencia: 'g-1',
    accion: 'crear',
    tipo: 'gasto',
    idTipoActividad: null,
    etiqueta: 'Gasto · Combustible · 2026-12-22',
    payload: {
      claveIdempotencia: 'g-1',
      tipoGasto: 1,
      observacion: '',
      fecha: '2026-12-22',
      costo: 50,
      esDolar: false
    },
    ...overrides
  });
}

function adjuntoBase(overrides = {}) {
  return { nombreArchivo: 'foto.jpg', contentType: 'image/jpeg', tamanoBytes: 12345, ...overrides };
}

function recienteBase(overrides = {}) {
  return {
    tipo: 'siembra',
    id: 77,
    idTipoActividad: 2,
    etiqueta: 'Siembra · Lote 1 · 2026-12-22',
    fecha: '2026-12-22',
    costo: 100,
    esDolar: false,
    observacion: 'Ok',
    idLote: 10,
    idCultivo: 7,
    idCicloCultivo: 44,
    tipoGasto: null,
    idAdjunto: 500,
    datosEspecificos: {
      costo: 100,
      esDolar: false,
      idCultivo: 7,
      superficie: 12,
      idUnidadSuperficie: 6
    },
    ...overrides
  };
}

const CONTEXTO = { idLicencia: 5, idUsuario: 9, idCampania: 3 };

describe('normalización v1 -> v2 de la cola', () => {
  it('migra items v1 sin accion a crear conservando campos y adjunto nulo', () => {
    const v1 = {
      claveIdempotencia: 'v1',
      tipo: 'siembra',
      etiqueta: 'Siembra',
      fecha: '2026-12-22',
      payload: { claveIdempotencia: 'v1', tipoIdActividad: 2 },
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      estado: 'pendiente',
      error: ''
    };
    const normalizado = core.normalizarItemCola(v1);
    assert.deepEqual(normalizado, {
      claveIdempotencia: 'v1',
      accion: 'crear',
      tipo: 'siembra',
      idEntidad: null,
      idTipoActividad: 2,
      etiqueta: 'Siembra',
      fecha: '2026-12-22',
      payload: v1.payload,
      idLicencia: 5,
      idUsuario: 9,
      idCampania: 3,
      estado: 'pendiente',
      error: '',
      adjunto: null
    });
    assert.deepEqual(core.normalizarCola([v1]), [normalizado]);
  });

  it('rechaza acciones inválidas y actualizar/eliminar sin identidad o tipo', () => {
    assert.equal(core.normalizarItemCola(itemCrear({ accion: 'editar' })), null);
    assert.equal(core.normalizarItemCola(itemActualizar({ idEntidad: null })), null);
    assert.equal(core.normalizarItemCola(itemActualizar({ idEntidad: 0 })), null);
    assert.equal(core.normalizarItemCola(itemEliminar({ idEntidad: null })), null);
    assert.equal(core.normalizarItemCola(itemEliminar({ idTipoActividad: null })), null);
    const conPayloadSinTipo = itemActualizar();
    conPayloadSinTipo.idTipoActividad = null;
    delete conPayloadSinTipo.payload.tipoIdActividad;
    assert.equal(core.normalizarItemCola(conPayloadSinTipo), null);
    assert.equal(core.normalizarItemCola(itemActualizar({ tipo: 'gasto', idTipoActividad: 5 })).idTipoActividad, null);
    assert.equal(core.normalizarItemCola(itemEliminar({ adjunto: adjuntoBase() })).adjunto, null);
    assert.deepEqual(core.normalizarItemCola(itemEliminar({ payload: null })).payload, {});
  });

  it('normaliza metadata de adjunto fail-closed', () => {
    assert.deepEqual(core.normalizarAdjunto(adjuntoBase({ contentType: 'image/jpg' })), adjuntoBase());
    for (const invalido of [
      null,
      undefined,
      'x',
      [],
      {},
      adjuntoBase({ nombreArchivo: '   ' }),
      adjuntoBase({ nombreArchivo: '../foto.jpg' }),
      adjuntoBase({ nombreArchivo: 'a/b.jpg' }),
      adjuntoBase({ nombreArchivo: 'a\\b.jpg' }),
      adjuntoBase({ nombreArchivo: 'a'.repeat(201) + '.jpg' }),
      adjuntoBase({ contentType: 'image/png' }),
      adjuntoBase({ tamanoBytes: 0 }),
      adjuntoBase({ tamanoBytes: 307201 }),
      adjuntoBase({ tamanoBytes: 12.5 })
    ]) {
      assert.equal(core.normalizarAdjunto(invalido), null, JSON.stringify(invalido));
    }
  });

  it('normaliza operaciones recientes descartando inválidas, duplicadas y exceso por tipo', () => {
    const validas = [
      recienteBase(),
      recienteBase({ id: 78, fecha: '2026-12-23' }),
      recienteBase({ tipo: 'gasto', id: 55, idTipoActividad: null, idLote: null, idCultivo: null, idCicloCultivo: null, tipoGasto: 0, idAdjunto: null, datosEspecificos: {} }),
      { tipo: 'siembra', id: 77, idTipoActividad: 2, fecha: '2026-12-22' },
      recienteBase({ id: 0 }),
      recienteBase({ id: 'x' }),
      recienteBase({ fecha: '2026-02-30' }),
      recienteBase({ fecha: '2026-12-22T00:00:00' }),
      recienteBase({ idTipoActividad: null }),
      recienteBase({ idLote: null }),
      recienteBase({ tipo: 'gasto', id: 56, idTipoActividad: null, tipoGasto: null }),
      null,
      'x',
      []
    ];
    const recents = core.normalizarOperacionesRecientes(validas);
    assert.deepEqual(recents.map((r) => [r.tipo, r.id]), [['siembra', 77], ['siembra', 78], ['gasto', 55]]);
    assert.equal(recents[2].tipoGasto, 0);
    assert.equal(recents[2].idAdjunto, null);
    assert.equal(recents[0].datosEspecificos.superficie, 12);
    assert.equal(recents[0].datosEspecificos.condicionesClimaticas, null);
    assert.equal(core.normalizarOperacionesRecientes(null).length, 0);

    const muchos = [];
    for (let i = 1; i <= 55; i++) {
      muchos.push(recienteBase({ id: i }));
    }
    const limitados = core.normalizarOperacionesRecientes(muchos);
    assert.equal(limitados.length, 50);
    assert.equal(limitados[0].id, 1);
    assert.equal(limitados[49].id, 50);
  });

  it('conserva los campos de consumo de stock en datos específicos y payloads de labores', () => {
    const normalizados = core.normalizarDatosEspecificos({
      idProductoStock: ' 7 ',
      cantidadProductoStock: '12.5',
      idDepositoStock: 3
    });
    assert.equal(normalizados.idProductoStock, 7);
    assert.equal(normalizados.cantidadProductoStock, 12.5);
    assert.equal(normalizados.idDepositoStock, 3);

    const reciente = core.normalizarOperacionReciente(recienteBase({
      datosEspecificos: {
        ...recienteBase().datosEspecificos,
        idProductoStock: 7,
        cantidadProductoStock: 12.5,
        idDepositoStock: 3
      }
    }));
    assert.equal(reciente.datosEspecificos.idProductoStock, 7);
    assert.equal(reciente.datosEspecificos.cantidadProductoStock, 12.5);
    assert.equal(reciente.datosEspecificos.idDepositoStock, 3);

    const casos = [
      ['siembra', { idLote: 10, idCultivo: 7 }],
      ['pulverizacion', { idLote: 10 }],
      ['fertilizacion', { idLote: 10 }]
    ];
    for (const [tipo, base] of casos) {
      const armado = core.construirPayloadOperacion(
        tipo,
        {
          fecha: '2026-12-22',
          ...base,
          costo: '100',
          idProductoStock: '7',
          cantidadProductoStock: '12.5',
          idDepositoStock: '3'
        },
        'k-stock',
        bootstrapBase()
      );
      assert.equal(armado.valido, true, tipo);
      assert.deepEqual(
        {
          idProductoStock: armado.payload.datosEspecificos.idProductoStock,
          cantidadProductoStock: armado.payload.datosEspecificos.cantidadProductoStock,
          idDepositoStock: armado.payload.datosEspecificos.idDepositoStock
        },
        { idProductoStock: 7, cantidadProductoStock: 12.5, idDepositoStock: 3 },
        tipo
      );

      const sinStock = core.construirPayloadOperacion(
        tipo,
        { fecha: '2026-12-22', ...base },
        'k-sin-stock',
        bootstrapBase()
      );
      assert.equal(sinStock.valido, true, tipo);
      assert.equal('idProductoStock' in sinStock.payload.datosEspecificos, false, tipo);
      assert.equal('cantidadProductoStock' in sinStock.payload.datosEspecificos, false, tipo);
      assert.equal('idDepositoStock' in sinStock.payload.datosEspecificos, false, tipo);

      const invalido = core.construirPayloadOperacion(
        tipo,
        {
          fecha: '2026-12-22',
          ...base,
          idProductoStock: '0',
          cantidadProductoStock: '-2',
          idDepositoStock: 'abc'
        },
        'k-malo',
        bootstrapBase()
      );
      assert.equal(invalido.valido, false, tipo);
      assert.ok(invalido.errores.includes('El producto de stock es inválido.'), tipo);
      assert.ok(invalido.errores.includes('La cantidad de producto de stock no puede ser negativo.'), tipo);
      assert.ok(invalido.errores.includes('El depósito de stock es inválido.'), tipo);
    }

    const stockCero = core.normalizarFormulario('siembra', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 7,
      idProductoStock: 7,
      cantidadProductoStock: 0,
      idDepositoStock: 3
    });
    assert.equal(stockCero.valido, true);
    assert.equal(stockCero.datos.cantidadProductoStock, 0);
    const sinStock = core.normalizarFormulario('siembra', {
      fecha: '2026-12-22',
      idLote: 10,
      idCultivo: 7,
      idProductoStock: '',
      cantidadProductoStock: null,
      idDepositoStock: undefined
    });
    assert.equal(sinStock.valido, true);
    assert.equal('idProductoStock' in sinStock.datos, false);
    assert.equal('cantidadProductoStock' in sinStock.datos, false);
    assert.equal('idDepositoStock' in sinStock.datos, false);

    // Cosecha y gasto no aceptan/copian estos campos de consumo de stock.
    const cosecha = core.construirPayloadOperacion(
      'cosecha',
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7, idProductoStock: 7, cantidadProductoStock: 12, idDepositoStock: 3 },
      'k-cosecha',
      bootstrapBase()
    );
    assert.equal(cosecha.valido, true);
    assert.equal('idProductoStock' in cosecha.payload.datosEspecificos, false);
    const cosechaInvalida = core.normalizarFormulario('cosecha', {
      fecha: '2026-12-22', idLote: 10, idCultivo: 7, idProductoStock: 'x'
    });
    assert.equal(cosechaInvalida.valido, true);
  });

  it('incluye el consumo de stock al construir una actualización desde un reciente', () => {
    const reciente = core.normalizarOperacionReciente(recienteBase({
      datosEspecificos: {
        ...recienteBase().datosEspecificos,
        idProductoStock: 7,
        cantidadProductoStock: 12.5,
        idDepositoStock: 3
      }
    }));
    const datosFormulario = {
      fecha: reciente.fecha,
      idLote: reciente.idLote,
      idCultivo: reciente.idCultivo,
      costo: reciente.costo,
      esDolar: reciente.esDolar,
      observacion: 'Cambiada',
      superficie: reciente.datosEspecificos.superficie,
      idUnidadSuperficie: reciente.datosEspecificos.idUnidadSuperficie,
      densidad: reciente.datosEspecificos.densidad,
      idUnidadDensidad: reciente.datosEspecificos.idUnidadDensidad,
      idProductoStock: reciente.datosEspecificos.idProductoStock,
      cantidadProductoStock: reciente.datosEspecificos.cantidadProductoStock,
      idDepositoStock: reciente.datosEspecificos.idDepositoStock
    };
    const armado = core.construirItemActualizar(
      'siembra',
      reciente,
      datosFormulario,
      bootstrapBase(),
      { claveIdempotencia: 'k-up-stock' }
    );
    assert.equal(armado.valido, true);
    assert.equal(armado.item.payload.datosEspecificos.idProductoStock, 7);
    assert.equal(armado.item.payload.datosEspecificos.cantidadProductoStock, 12.5);
    assert.equal(armado.item.payload.datosEspecificos.idDepositoStock, 3);
    assert.equal(armado.item.payload.observacion, 'Cambiada');
  });

  it('expone operacionesRecientes normalizadas en el bootstrap y falla cerrado sin identidad', () => {
    const bootstrap = core.normalizarBootstrap(bootstrapBase({
      operacionesRecientes: [recienteBase(), recienteBase({ id: 0 })]
    }));
    assert.equal(bootstrap.operacionesRecientes.length, 1);
    assert.equal(bootstrap.operacionesRecientes[0].id, 77);
    assert.deepEqual(core.normalizarBootstrap(bootstrap), bootstrap);
    assert.equal(core.normalizarBootstrap({ operacionesRecientes: [recienteBase()] }), null);
    assert.equal(core.normalizarBootstrap(bootstrapBase({ operacionesRecientes: 'x' })).operacionesRecientes.length, 0);
  });
});

describe('construcción de acciones actualizar/eliminar y edición local', () => {
  it('arma actualizar de labor con payload exacto de EditarLabor', () => {
    const armado = core.construirItemActualizar(
      'pulverizacion',
      { tipo: 'pulverizacion', id: 77, idTipoActividad: 3, idCicloCultivo: 44 },
      {
        fecha: '2026-12-23',
        idLote: '10',
        costo: '1500.5',
        esDolar: true,
        volumen: '8.5',
        dosis: '2',
        idUnidadVolumen: 5,
        idUnidadDosis: 6,
        idProductoAgroquimico: 20,
        condicionesClimaticas: '  viento leve  ',
        observacion: '  Nota  '
      },
      bootstrapBase(),
      { claveIdempotencia: 'k-up' }
    );
    assert.equal(armado.valido, true);
    assert.equal(armado.item.accion, 'actualizar');
    assert.equal(armado.item.tipo, 'pulverizacion');
    assert.equal(armado.item.idEntidad, 77);
    assert.equal(armado.item.idTipoActividad, 3);
    assert.equal(armado.item.etiqueta, 'Pulverización · Lote 1 · 2026-12-23');
    assert.deepEqual(armado.item.payload, {
      idLabor: 77,
      idLote: 10,
      lotesIds: [10],
      fecha: '2026-12-23',
      tipoIdActividad: 3,
      observacion: 'Nota',
      idCicloCultivo: 44,
      claveIdempotencia: 'k-up',
      datosEspecificos: {
        costo: 1500.5,
        esDolar: true,
        volumen: 8.5,
        dosis: 2,
        idUnidadVolumen: 5,
        idUnidadDosis: 6,
        idProductoAgroquimico: 20,
        condicionesClimaticas: 'viento leve'
      }
    });
  });

  it('completa idCicloCultivo de Siembra desde el lote activo del bootstrap y respeta null si no hay ciclo', () => {
    const datos = { fecha: '2026-12-22', idLote: 10, idCultivo: 7, costo: '100' };
    const conCiclo = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra', id: 77, idTipoActividad: 2 },
      datos,
      bootstrapBase(),
      { claveIdempotencia: 'k-siembra' }
    );
    assert.equal(conCiclo.valido, true);
    assert.equal(conCiclo.item.payload.idCicloCultivo, 44);

    const bootstrapCiclo10 = bootstrapBase({
      lotes: [{ id: 10, nombre: 'Lote 1', campoNombre: 'Campo A', idCicloActivo: 10, idCultivoActivo: 7 }]
    });
    const ciclo10 = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra', id: 77, idTipoActividad: 2 },
      datos,
      bootstrapCiclo10,
      { claveIdempotencia: 'k-siembra-10' }
    );
    assert.equal(ciclo10.valido, true);
    assert.equal(ciclo10.item.payload.idCicloCultivo, 10);

    const explicito = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra', id: 77, idTipoActividad: 2, idCicloCultivo: 55 },
      datos,
      bootstrapCiclo10,
      { claveIdempotencia: 'k-siembra-55' }
    );
    assert.equal(explicito.valido, true);
    assert.equal(explicito.item.payload.idCicloCultivo, 55);

    const bootstrapSinCiclo = bootstrapBase({
      lotes: [{ id: 10, nombre: 'Lote 1', campoNombre: 'Campo A', idCicloActivo: null, idCultivoActivo: 7 }]
    });
    const sinCiclo = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra', id: 77, idTipoActividad: 2 },
      datos,
      bootstrapSinCiclo,
      { claveIdempotencia: 'k-siembra-sin' }
    );
    assert.equal(sinCiclo.valido, true);
    assert.equal(sinCiclo.item.payload.idCicloCultivo, null);
  });

  it('arma actualizar de gasto con payload exacto de Gasto/Update', () => {
    const armado = core.construirItemActualizar(
      'gasto',
      { tipo: 'gasto', id: 55, tipoGasto: 1 },
      { fecha: '2026-12-23', tipoGasto: '4', costo: '99.9', esDolar: false, observacion: '  x  ' },
      bootstrapBase(),
      { claveIdempotencia: 'k-g' }
    );
    assert.equal(armado.valido, true);
    assert.equal(armado.item.idTipoActividad, null);
    assert.equal(armado.item.etiqueta, 'Gasto · Otros · 2026-12-23');
    assert.deepEqual(armado.item.payload, {
      id: 55,
      tipoGasto: 4,
      observacion: 'x',
      fecha: '2026-12-23',
      costo: 99.9,
      esDolar: false,
      claveIdempotencia: 'k-g'
    });
    assert.equal('lotesIds' in armado.item.payload, false);
  });

  it('valida operación, tipo y formulario al armar actualizar', () => {
    const errores = core.construirItemActualizar('x', {}, {}, null);
    assert.equal(errores.valido, false);
    assert.ok(errores.errores.includes('Tipo de operación inválido.'));

    const faltantes = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra' },
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
      bootstrapBase()
    );
    assert.equal(faltantes.valido, false);
    assert.ok(faltantes.errores.includes('Falta el identificador de la operación a actualizar.'));
    assert.ok(faltantes.errores.includes('Falta el tipo de actividad de la operación a actualizar.'));

    const distinto = core.construirItemActualizar(
      'siembra',
      { tipo: 'gasto', id: 4, idTipoActividad: 2 },
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
      bootstrapBase()
    );
    assert.equal(distinto.valido, false);
    assert.ok(distinto.errores.includes('La operación no corresponde al tipo seleccionado.'));

    const actividad = core.construirItemActualizar(
      'siembra',
      { tipo: 'siembra', id: 4, idTipoActividad: 999 },
      { fecha: '2026-12-22', idLote: 10, idCultivo: 7 },
      bootstrapBase()
    );
    assert.equal(actividad.valido, false);
    assert.ok(actividad.errores.includes('El tipo de actividad no coincide con la operación a actualizar.'));
  });

  it('arma eliminar de labor y gasto con idTipoActividad y payload vacío', () => {
    const labor = core.construirItemEliminar(
      recienteBase({ etiqueta: '  Siembra especial  ' }),
      bootstrapBase(),
      { claveIdempotencia: 'del-lab' }
    );
    assert.equal(labor.valido, true);
    assert.equal(labor.item.accion, 'eliminar');
    assert.equal(labor.item.idEntidad, 77);
    assert.equal(labor.item.idTipoActividad, 2);
    assert.equal(labor.item.etiqueta, 'Siembra especial');
    assert.deepEqual(labor.item.payload, {});
    assert.equal(labor.item.adjunto, null);
    assert.equal(labor.item.claveIdempotencia, 'del-lab');

    const gasto = core.construirItemEliminar(
      {
        tipo: 'gasto',
        id: 55,
        fecha: '2026-12-22',
        tipoGasto: 1,
        etiqueta: '',
        idTipoActividad: 99
      },
      bootstrapBase()
    );
    assert.equal(gasto.valido, true);
    assert.equal(gasto.item.idTipoActividad, null);
    assert.equal(gasto.item.etiqueta, 'Gasto · Combustible · 2026-12-22');
    assert.match(gasto.item.claveIdempotencia, /^[0-9a-f-]{36}$/);

    const invalido = core.construirItemEliminar({ tipo: 'x', id: 0, fecha: 'mala' }, null);
    assert.equal(invalido.valido, false);
    assert.ok(invalido.errores.includes('Los datos offline no están disponibles.'));
    assert.ok(invalido.errores.includes('Tipo de operación inválido.'));
    assert.ok(invalido.errores.includes('Falta el identificador de la operación a eliminar.'));
    assert.ok(invalido.errores.includes('La fecha de la operación no es válida.'));
  });

  it('edita un item crear pendiente conservando clave, identidad y adjunto', () => {
    const cola = [itemCrear({ claveIdempotencia: 'local-1', adjunto: adjuntoBase() })];
    const resultado = core.actualizarItemCrearEnCola(
      cola,
      'local-1',
      'siembra',
      { fecha: '2026-12-24', idLote: 10, idCultivo: 7, costo: '200', observacion: 'Cambiada' },
      bootstrapBase()
    );
    assert.equal(resultado.valido, true);
    assert.equal(resultado.item.claveIdempotencia, 'local-1');
    assert.equal(resultado.item.estado, 'pendiente');
    assert.equal(resultado.item.payload.observacion, 'Cambiada');
    assert.equal(resultado.item.payload.datosEspecificos.costo, 200);
    assert.equal(resultado.item.etiqueta, 'Siembra · Lote 1 · 2026-12-24');
    assert.deepEqual(resultado.item.adjunto, adjuntoBase());
    assert.equal(resultado.cola.length, 1);

    const conId = core.actualizarItemCrearEnCola(
      [itemCrear({ claveIdempotencia: 'local-2', idEntidad: 88 })],
      'local-2',
      'siembra',
      { fecha: '2026-12-24', idLote: 10, idCultivo: 7 },
      bootstrapBase()
    );
    assert.equal(conId.valido, true);
    assert.equal(conId.item.idEntidad, 88);

    const sinAdjunto = core.actualizarItemCrearEnCola(
      resultado.cola,
      'local-1',
      'siembra',
      { fecha: '2026-12-24', idLote: 10, idCultivo: 7 },
      bootstrapBase(),
      { adjunto: null }
    );
    assert.equal(sinAdjunto.valido, true);
    assert.equal(sinAdjunto.item.adjunto, null);

    const ajena = core.actualizarItemCrearEnCola(cola, 'local-1', 'siembra',
      { fecha: '2026-12-24', idLote: 10, idCultivo: 7 },
      bootstrapBase({ idUsuario: 10 }));
    assert.equal(ajena.valido, false);
    assert.match(ajena.errores[0], /otra licencia/);

    const inexistente = core.actualizarItemCrearEnCola(cola, 'no-existe', 'siembra', {}, bootstrapBase());
    assert.equal(inexistente.valido, false);
    const noCrear = core.actualizarItemCrearEnCola([itemActualizar()], 'up-1', 'siembra', {}, bootstrapBase());
    assert.equal(noCrear.valido, false);
    assert.match(noCrear.errores[0], /alta pendientes/);
  });

  it('reemplaza y deduplica acciones por entidad evitando duplicados', () => {
    const crear = itemCrear({ claveIdempotencia: 'a' });
    assert.equal(core.agregarItemCola([crear], itemCrear({ claveIdempotencia: 'b' })).agregado, true);

    const up1 = itemActualizar({ claveIdempotencia: 'up-1' });
    const up2 = itemActualizar({ claveIdempotencia: 'up-2', payload: { ...up1.payload, claveIdempotencia: 'up-2' } });
    const conUp = core.agregarItemCola([crear], up1);
    assert.equal(conUp.agregado, true);
    const reemplazada = core.agregarItemCola(conUp.cola, up2);
    assert.equal(reemplazada.agregado, true);
    assert.deepEqual(reemplazada.cola.map((i) => i.claveIdempotencia), ['a', 'up-2']);

    const del1 = itemEliminar({ claveIdempotencia: 'del-1' });
    const conDel = core.agregarItemCola(reemplazada.cola, del1);
    assert.equal(conDel.agregado, true);
    assert.deepEqual(conDel.cola.map((i) => i.claveIdempotencia), ['a', 'del-1']);
    assert.equal(core.agregarItemCola(conDel.cola, itemEliminar({ claveIdempotencia: 'del-2' })).agregado, false);
    assert.equal(core.agregarItemCola(conDel.cola, itemActualizar({ claveIdempotencia: 'up-3' })).agregado, false);

    const reemplazo = core.reemplazarItemCola([crear, up1], 'up-1', up2);
    assert.equal(reemplazo.actualizado, true);
    assert.deepEqual(reemplazo.cola.map((i) => i.claveIdempotencia), ['a', 'up-2']);
    assert.equal(core.reemplazarItemCola([crear], 'no', up1).actualizado, false);
    assert.equal(core.reemplazarItemCola([crear, itemCrear({ claveIdempotencia: 'otra' })], 'a', itemCrear({ claveIdempotencia: 'otra' })).actualizado, false);
    assert.equal(core.buscarAccionPendienteCola([crear, up1], 'siembra', 77).claveIdempotencia, 'up-1');
    assert.equal(core.buscarAccionPendienteCola([crear], 'siembra', 77), null);
    assert.equal(core.etiquetaAccionItem('actualizar'), 'Edición');
    assert.equal(core.etiquetaAccionItem('eliminar'), 'Eliminación');
    assert.equal(core.etiquetaAccionItem('crear'), 'Alta');
  });
});

describe('dimensiones, solicitudes v2 y extracción de id', () => {
  it('calcula dimensiones de foto respetando lado mayor y valida entradas', () => {
    assert.deepEqual(core.calcularDimensionesFoto(4000, 3000, 1280), { ancho: 1280, alto: 960 });
    assert.deepEqual(core.calcularDimensionesFoto(3000, 4000, 1280), { ancho: 960, alto: 1280 });
    assert.deepEqual(core.calcularDimensionesFoto(800, 600, 1280), { ancho: 800, alto: 600 });
    assert.deepEqual(core.calcularDimensionesFoto(1000, 1000), { ancho: 1000, alto: 1000 });
    assert.deepEqual(core.calcularDimensionesFoto(5000, 5000, 1280), { ancho: 1280, alto: 1280 });
    assert.deepEqual(core.calcularDimensionesFoto(1, 100), { ancho: 1, alto: 100 });
    assert.equal(core.calcularDimensionesFoto(0, 100, 1280), null);
    assert.equal(core.calcularDimensionesFoto('x', 100, 1280), null);
    assert.equal(core.calcularDimensionesFoto(100, 100, -5).ancho, 100);
    assert.equal(core.claveAdjunto('  k1 '), 'agroform-offline.adjunto.k1');
    assert.equal(core.claveAdjunto('  '), null);
  });

  it('arma solicitudes de actualizar/eliminar con método, URL y CSRF correctos', () => {
    const labor = core.construirSolicitudSync(itemActualizar(), 'tok');
    assert.equal(labor.url, '/Actividad/EditarLabor');
    assert.equal(labor.type, 'POST');
    assert.equal(labor.contentType, 'application/json');
    assert.deepEqual(labor.headers, { 'X-CSRF-TOKEN': 'tok' });
    assert.equal(JSON.parse(labor.data).idLabor, 77);

    const gasto = core.construirSolicitudSync(
      itemActualizar({ tipo: 'gasto', idTipoActividad: null, payload: { id: 55, tipoGasto: 1, claveIdempotencia: 'up-g' } }),
      'tok'
    );
    assert.equal(gasto.url, '/Gasto/Update');
    assert.equal(gasto.type, 'PUT');
    assert.equal(JSON.parse(gasto.data).id, 55);

    const delLabor = core.construirSolicitudSync(itemEliminar({ claveIdempotencia: 'a b' }), 'tok');
    assert.equal(delLabor.url, '/Actividad/Delete?id=77&idTipoActividad=2&claveIdempotencia=a%20b');
    assert.equal(delLabor.type, 'DELETE');
    assert.equal('contentType' in delLabor, false);
    assert.equal('data' in delLabor, false);
    assert.deepEqual(delLabor.headers, { 'X-CSRF-TOKEN': 'tok' });

    const delGasto = core.construirSolicitudSync(
      itemEliminar({ tipo: 'gasto', idTipoActividad: null, idEntidad: 55, claveIdempotencia: 'g/1' }),
      ''
    );
    assert.equal(delGasto.url, '/Gasto/Delete/55?claveIdempotencia=g%2F1');
    assert.deepEqual(delGasto.headers, {});
  });

  it('arma descriptor de subida de foto con FormData y CSRF', () => {
    const blob = { size: 1234, type: 'image/jpeg' };
    const item = itemGasto({ adjunto: adjuntoBase() });
    const solicitud = core.construirSolicitudAdjunto(item, 321, blob, 'tok');
    assert.deepEqual(solicitud, {
      url: '/Adjunto/Subir',
      type: 'POST',
      dataType: 'json',
      contentType: false,
      processData: false,
      headers: { 'X-CSRF-TOKEN': 'tok' },
      formData: {
        archivo: blob,
        archivoNombre: 'foto.jpg',
        tipo: 'gasto',
        idEntidad: 321
      }
    });
    assert.equal(core.construirSolicitudAdjunto(item, 0, blob, 'tok'), null);
    assert.equal(core.construirSolicitudAdjunto(item, 321, null, 'tok'), null);
    assert.equal(core.construirSolicitudAdjunto(itemCrear(), 321, blob, 'tok'), null);
  });

  it('extrae ids de respuesta de creación con números y objetos', () => {
    assert.equal(core.extraerIdRespuesta({ success: true, object: 12 }), 12);
    assert.equal(core.extraerIdRespuesta({ success: true, object: ' 13 ' }), 13);
    assert.equal(core.extraerIdRespuesta({ success: true, object: { id: 21 } }), 21);
    assert.equal(core.extraerIdRespuesta({ success: true, object: { idLabor: '22' } }), 22);
    assert.equal(core.extraerIdRespuesta({ success: true, object: { id: 0 } }), null);
    assert.equal(core.extraerIdRespuesta({ success: true, object: null }), null);
    assert.equal(core.extraerIdRespuesta({ success: false, object: 12 }), null);
    assert.equal(core.extraerIdRespuesta(null), null);
  });
});

describe('sincronizarCola v2: orden, conflictos y sesión', () => {
  it('respeta el orden de la cola y mezcla crear/actualizar/eliminar', async () => {
    const cola = [
      itemCrear({ claveIdempotencia: 'a' }),
      itemActualizar({ claveIdempotencia: 'b' }),
      itemEliminar({ claveIdempotencia: 'c' })
    ];
    const llamadas = [];
    const acciones = [];
    const resultado = await core.sincronizarCola({
      cola,
      ...CONTEXTO,
      transporter: null,
      transporte: async (solicitud) => {
        llamadas.push({ url: solicitud.url, type: solicitud.type, data: solicitud.data });
        return { status: 200, response: { success: true, message: 'OK' } };
      },
      persistir: (accion) => acciones.push(accion)
    });
    assert.equal(resultado.ok, true);
    assert.equal(resultado.exitosos, 3);
    assert.equal(resultado.procesados, 3);
    assert.deepEqual(resultado.cola, []);
    assert.deepEqual(llamadas.map((l) => [l.type, l.url]), [
      ['POST', '/Actividad/CrearLabor'],
      ['POST', '/Actividad/EditarLabor'],
      ['DELETE', '/Actividad/Delete?id=77&idTipoActividad=2&claveIdempotencia=c']
    ]);
    assert.deepEqual(acciones, [
      { tipo: 'eliminar', clave: 'a' },
      { tipo: 'eliminar', clave: 'b' },
      { tipo: 'eliminar', clave: 'c' }
    ]);
  });

  it('trata 404 de eliminar como éxito idempotente y otros 4xx como error', async () => {
    const acciones = [];
    const resultado = await core.sincronizarCola({
      cola: [
        itemEliminar({ claveIdempotencia: 'd404', idEntidad: 77 }),
        itemEliminar({ claveIdempotencia: 'd400', idEntidad: 78, tipo: 'gasto', idTipoActividad: null })
      ],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        if (solicitud.url.includes('77')) {
          return { status: 404, response: { success: false, message: 'No encontrada' } };
        }
        return { status: 400, response: { success: false, message: 'No se puede eliminar' } };
      },
      persistir: (accion) => acciones.push(accion),
      eliminarAdjunto: (clave) => { acciones.push({ tipo: 'adjunto', clave }); }
    });
    assert.equal(resultado.exitosos, 1);
    assert.equal(resultado.errores, 1);
    assert.equal(resultado.detenidoPorRed, false);
    assert.equal(resultado.cola.length, 1);
    assert.equal(resultado.cola[0].claveIdempotencia, 'd400');
    assert.equal(resultado.cola[0].estado, 'error');
    assert.equal(resultado.cola[0].error, 'No se puede eliminar');
    assert.deepEqual(acciones, [
      { tipo: 'adjunto', clave: 'd404' },
      { tipo: 'eliminar', clave: 'd404' },
      { tipo: 'marcarError', clave: 'd400', mensaje: 'No se puede eliminar' }
    ]);
  });

  it('marca error claro en 404/409 al actualizar, y usa mensaje del servidor en 400', async () => {
    const cola = [
      itemActualizar({ claveIdempotencia: 'u404' }),
      itemActualizar({ claveIdempotencia: 'u409' }),
      itemActualizar({ claveIdempotencia: 'u400' })
    ];
    const respuestas = [
      { status: 404, response: { success: false, message: 'No encontrada' } },
      { status: 409, response: { success: false, message: 'Cambió' } },
      { status: 400, response: { success: false, message: 'La campaña está finalizada.' } }
    ];
    let indice = 0;
    const resultado = await core.sincronizarCola({
      cola,
      ...CONTEXTO,
      transporte: async () => respuestas[indice++]
    });
    assert.equal(resultado.errores, 3);
    assert.equal(resultado.exitosos, 0);
    const porClave = Object.fromEntries(resultado.cola.map((i) => [i.claveIdempotencia, i]));
    assert.match(porClave.u404.error, /ya no existe/);
    assert.match(porClave.u409.error, /conflicto/);
    assert.equal(porClave.u400.error, 'La campaña está finalizada.');
  });

  it('detiene ante 401/403/419 sin marcar error y ante red/5xx/408/429 reintenta luego', async () => {
    for (const status of [401, 403, 419]) {
      const resultado = await core.sincronizarCola({
        cola: [itemActualizar({ claveIdempotencia: 'u' }), itemEliminar({ claveIdempotencia: 'd' })],
        ...CONTEXTO,
        transporte: async () => ({ status, response: { success: false, message: 'No autorizado' } })
      });
      assert.equal(resultado.requiereSesion, true, String(status));
      assert.equal(resultado.errores, 0);
      assert.equal(resultado.exitosos, 0);
      assert.equal(resultado.procesados, 1);
      assert.equal(resultado.cola.every((i) => i.estado === 'pendiente'), true);
    }

    for (const respuesta of [
      { status: 0, response: null },
      { status: 408, response: null },
      { status: 429, response: null },
      { status: 500, response: null },
      { status: 503, response: { success: false, message: 'down' } }
    ]) {
      let llamadas = 0;
      const resultado = await core.sincronizarCola({
        cola: [itemActualizar({ claveIdempotencia: 'u' }), itemEliminar({ claveIdempotencia: 'd' })],
        ...CONTEXTO,
        transporte: async () => {
          llamadas += 1;
          return respuesta;
        }
      });
      assert.equal(resultado.detenidoPorRed, true, JSON.stringify(respuesta));
      assert.equal(resultado.errores, 0);
      assert.equal(resultado.exitosos, 0);
      assert.equal(resultado.procesados, 1);
      assert.equal(llamadas, 1);
      assert.equal(resultado.cola.every((i) => i.estado === 'pendiente'), true);
    }
  });

  it('bloquea actualizar/eliminar de otra licencia sin enviarlos', async () => {
    let llamadas = 0;
    const resultado = await core.sincronizarCola({
      cola: [itemActualizar({ idLicencia: 6 }), itemEliminar({ idCampania: 4 })],
      ...CONTEXTO,
      transporte: async () => {
        llamadas += 1;
        return { status: 200, response: { success: true } };
      }
    });
    assert.equal(llamadas, 0);
    assert.equal(resultado.errores, 2);
    assert.equal(resultado.cola.every((i) => i.estado === 'error'), true);
  });
});

describe('sincronizarCola v2: foto opcional', () => {
  it('sube la foto después de crear usando el id de la respuesta y limpia al finalizar', async () => {
    const blob = { size: 5000, type: 'image/jpeg' };
    const item = itemGasto({
      claveIdempotencia: 'con-foto',
      adjunto: adjuntoBase({ nombreArchivo: 'combustible.jpg', tamanoBytes: 5000 })
    });
    const llamadas = [];
    const acciones = [];
    const adjuntosObtenidos = [];
    const eliminados = [];
    const resultado = await core.sincronizarCola({
      cola: [item],
      ...CONTEXTO,
      tokenCsrf: 'tok-foto',
      transporte: async (solicitud) => {
        llamadas.push(solicitud);
        if (solicitud.url === '/Gasto/Create') {
          return { status: 201, response: { success: true, object: { id: 321 } } };
        }
        return { status: 200, response: { success: true, object: { id: 9 } } };
      },
      obtenerAdjunto: async (i) => {
        adjuntosObtenidos.push(i.claveIdempotencia);
        return blob;
      },
      eliminarAdjunto: (clave) => eliminados.push(clave),
      persistir: (accion) => acciones.push(accion)
    });

    assert.equal(resultado.exitosos, 1);
    assert.equal(resultado.errores, 0);
    assert.deepEqual(resultado.cola, []);
    assert.deepEqual(adjuntosObtenidos, ['con-foto']);
    assert.deepEqual(eliminados, ['con-foto']);
    assert.equal(llamadas.length, 2);
    assert.equal(llamadas[0].url, '/Gasto/Create');
    assert.equal(llamadas[1].url, '/Adjunto/Subir');
    assert.equal(llamadas[1].type, 'POST');
    assert.deepEqual(llamadas[1].headers, { 'X-CSRF-TOKEN': 'tok-foto' });
    assert.equal(llamadas[1].formData.archivo, blob);
    assert.equal(llamadas[1].formData.archivoNombre, 'combustible.jpg');
    assert.equal(llamadas[1].formData.tipo, 'gasto');
    assert.equal(llamadas[1].formData.idEntidad, 321);
    assert.equal(llamadas[1].contentType, false);
    assert.equal(llamadas[1].processData, false);
    assert.equal(acciones[0].tipo, 'actualizarItem');
    assert.equal(acciones[0].item.idEntidad, 321);
    assert.deepEqual(acciones[1], { tipo: 'eliminar', clave: 'con-foto' });
  });

  it('acepta id numérico en crear labor y fallback a idEntidad en duplicado', async () => {
    const item = itemCrear({
      claveIdempotencia: 'lab-foto',
      idEntidad: 88,
      adjunto: adjuntoBase()
    });
    const llamadas = [];
    const resultado = await core.sincronizarCola({
      cola: [item],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud);
        if (solicitud.url === '/Actividad/CrearLabor') {
          return { status: 200, response: { success: true, object: null } };
        }
        return { status: 200, response: { success: true, object: { id: 1 } } };
      },
      obtenerAdjunto: async () => ({ size: 100, type: 'image/jpeg' })
    });
    assert.equal(resultado.exitosos, 1);
    assert.equal(llamadas[1].formData.idEntidad, 88);

    const laborNueva = itemCrear({
      claveIdempotencia: 'lab-foto-2',
      adjunto: adjuntoBase()
    });
    const acciones = [];
    const llamadas2 = [];
    const segundo = await core.sincronizarCola({
      cola: [laborNueva],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas2.push(solicitud);
        if (solicitud.url === '/Actividad/CrearLabor') {
          return { status: 200, response: { success: true, object: 88 } };
        }
        return { status: 200, response: { success: true, object: { id: 1 } } };
      },
      obtenerAdjunto: async () => ({ size: 100, type: 'image/jpeg' }),
      persistir: (accion) => acciones.push(accion)
    });
    assert.equal(segundo.exitosos, 1);
    assert.equal(llamadas2[1].formData.idEntidad, 88);
    assert.equal(acciones[0].item.idEntidad, 88);
  });

  it('si falla la foto por red conserva el item con id, no duplica create y reintenta solo la foto', async () => {
    const blob = { size: 5000, type: 'image/jpeg' };
    const item = itemGasto({
      claveIdempotencia: 'retry-foto',
      adjunto: adjuntoBase()
    });
    const acciones = [];
    let llamadas = [];
    const primera = await core.sincronizarCola({
      cola: [item],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud.url);
        if (solicitud.url === '/Gasto/Create') {
          return { status: 200, response: { success: true, object: { id: 321 } } };
        }
        return { status: 500, response: { success: false, message: 'Error temporal' } };
      },
      obtenerAdjunto: async () => blob,
      persistir: (accion) => acciones.push(accion)
    });
    assert.equal(primera.detenidoPorRed, true);
    assert.equal(primera.exitosos, 0);
    assert.equal(primera.errores, 0);
    assert.deepEqual(llamadas, ['/Gasto/Create', '/Adjunto/Subir']);
    assert.equal(primera.cola.length, 1);
    assert.equal(primera.cola[0].estado, 'pendiente');
    assert.equal(primera.cola[0].idEntidad, 321);
    assert.deepEqual(primera.cola[0].adjunto, adjuntoBase());
    assert.equal(acciones.length, 1);
    assert.equal(acciones[0].tipo, 'actualizarItem');
    assert.equal(acciones[0].item.idEntidad, 321);

    llamadas = [];
    const segunda = await core.sincronizarCola({
      cola: primera.cola,
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud.url);
        if (solicitud.url === '/Gasto/Create') {
          return { status: 200, response: { success: true, message: 'Operación ya sincronizada.', object: { id: 321 } } };
        }
        return { status: 200, response: { success: true, object: { id: 2 } } };
      },
      obtenerAdjunto: async () => blob
    });
    assert.equal(segunda.exitosos, 1);
    assert.deepEqual(segunda.cola, []);
    assert.deepEqual(llamadas, ['/Gasto/Create', '/Adjunto/Subir']);
  });

  it('si la foto falla por 4xx marca error claro y no duplica create', async () => {
    const item = itemGasto({ claveIdempotencia: 'foto-400', adjunto: adjuntoBase() });
    const acciones = [];
    let eliminados = 0;
    const resultado = await core.sincronizarCola({
      cola: [item],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        if (solicitud.url === '/Gasto/Create') {
          return { status: 200, response: { success: true, object: { id: 321 } } };
        }
        return { status: 400, response: { success: false, message: 'La foto supera el límite permitido.' } };
      },
      obtenerAdjunto: async () => ({ size: 1000, type: 'image/jpeg' }),
      eliminarAdjunto: () => { eliminados += 1; },
      persistir: (accion) => acciones.push(accion)
    });
    assert.equal(resultado.detenidoPorRed, false);
    assert.equal(resultado.errores, 1);
    assert.equal(resultado.exitosos, 0);
    assert.equal(eliminados, 0);
    assert.equal(resultado.cola.length, 1);
    assert.equal(resultado.cola[0].estado, 'error');
    assert.equal(resultado.cola[0].error, 'La foto supera el límite permitido.');
    assert.equal(resultado.cola[0].idEntidad, 321);
    assert.equal(acciones[0].tipo, 'actualizarItem');
    assert.equal(acciones[1].tipo, 'marcarError');
  });

  it('si la foto falla por 401/403/419 pide sesión sin marcar error y conserva el id', async () => {
    for (const status of [401, 403, 419]) {
      const item = itemCrear({ claveIdempotencia: 'foto-sesion', adjunto: adjuntoBase() });
      const resultado = await core.sincronizarCola({
        cola: [item],
        ...CONTEXTO,
        transporte: async (solicitud) => {
          if (solicitud.url === '/Actividad/CrearLabor') {
            return { status: 200, response: { success: true, object: 88 } };
          }
          return { status, response: { success: false, message: 'Sin sesión' } };
        },
        obtenerAdjunto: async () => ({ size: 1000, type: 'image/jpeg' })
      });
      assert.equal(resultado.requiereSesion, true, String(status));
      assert.equal(resultado.errores, 0);
      assert.equal(resultado.cola.length, 1);
      assert.equal(resultado.cola[0].estado, 'pendiente');
      assert.equal(resultado.cola[0].idEntidad, 88);
    }
  });

  it('marca error si falta el blob o no hay id para subir la foto', async () => {
    const sinBlob = await core.sincronizarCola({
      cola: [itemGasto({ claveIdempotencia: 'sin-blob', adjunto: adjuntoBase() })],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        if (solicitud.url === '/Gasto/Create') {
          return { status: 200, response: { success: true, object: { id: 321 } } };
        }
        throw new Error('no debería subir sin blob');
      },
      obtenerAdjunto: async () => null
    });
    assert.equal(sinBlob.errores, 1);
    assert.equal(sinBlob.cola[0].estado, 'error');
    assert.match(sinBlob.cola[0].error, /foto adjunta/);

    const sinId = await core.sincronizarCola({
      cola: [itemGasto({ claveIdempotencia: 'sin-id', adjunto: adjuntoBase() })],
      ...CONTEXTO,
      transporte: async () => ({ status: 200, response: { success: true, object: { id: 0 } } }),
      obtenerAdjunto: async () => ({ size: 1000, type: 'image/jpeg' })
    });
    assert.equal(sinId.errores, 1);
    assert.match(sinId.cola[0].error, /identificador/);
  });

  it('sube foto también luego de actualizar y exige id de la operación', async () => {
    const item = itemActualizar({
      claveIdempotencia: 'up-foto',
      adjunto: adjuntoBase()
    });
    const llamadas = [];
    const resultado = await core.sincronizarCola({
      cola: [item],
      ...CONTEXTO,
      transporte: async (solicitud) => {
        llamadas.push(solicitud);
        if (solicitud.url === '/Actividad/EditarLabor') {
          return { status: 200, response: { success: true, message: 'Actualizada' } };
        }
        return { status: 200, response: { success: true, object: { id: 3 } } };
      },
      obtenerAdjunto: async () => ({ size: 1000, type: 'image/jpeg' })
    });
    assert.equal(resultado.exitosos, 1);
    assert.deepEqual(resultado.cola, []);
    assert.deepEqual(llamadas.map((l) => l.url), ['/Actividad/EditarLabor', '/Adjunto/Subir']);
    assert.equal(llamadas[1].formData.idEntidad, 77);
  });
});

describe('guardas estáticas v2', () => {
  test('core y offline.js no usan fetch/innerHTML y exponen XHR/FormData/CSRF', () => {
    assert.doesNotMatch(sourceCore, /\bfetch\s*\(/);
    assert.doesNotMatch(sourceCore, /\binnerHTML\b/);
    assert.doesNotMatch(sourceCore, /jQuery\s*\(|\$\(/);
    assert.match(sourceCore, /'\/Actividad\/EditarLabor'/);
    assert.match(sourceCore, /'\/Gasto\/Update'/);
    assert.match(sourceCore, /'\/Adjunto\/Subir'/);

    const sourceJs = fs.readFileSync(RUTA_JS, 'utf8');
    assert.doesNotMatch(sourceJs, /\bfetch\s*\(/);
    assert.doesNotMatch(sourceJs, /\binnerHTML\b/);
    assert.doesNotMatch(sourceJs, /\.html\s*\(/);
    assert.match(sourceJs, /XMLHttpRequest/);
    assert.match(sourceJs, /new window\.FormData\(\)/);
    assert.match(sourceJs, /X-CSRF-TOKEN|headers/);
    assert.match(sourceJs, /formData/);
    assert.match(sourceCore, /'\/Adjunto\/Subir'/);

    const vista = fs.readFileSync(RUTA_VISTA, 'utf8');
    assert.match(vista, /id="offlineFoto"[^>]*accept="image\/\*"[^>]*capture="environment"/);
    assert.match(vista, /id="offlineRecientesBody"/);
    assert.match(vista, /id="btnOfflineCancelarEdicion"/);
    assert.match(vista, /id="offlineFotoPreview"/);
    assert.match(vista, /id="offlineIdProductoStock"/);
    assert.match(vista, /id="offlineCantidadProductoStock"/);
    assert.match(vista, /id="offlineIdDepositoStock"/);
  });
});
