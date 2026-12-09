<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import * as cajaApi from '../api/cajaApi'
import type { CierreCajaHistorialItem, CierreCajaResumen } from '../api/cajaApi'

const props = defineProps<{
  initialSummary?: CierreCajaResumen | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'closed', summary: CierreCajaResumen): void
}>()

const cierre = ref<CierreCajaResumen | null>(props.initialSummary ?? null)
const historialCierres = ref<CierreCajaHistorialItem[]>([])
const isCargando = ref(false)
const isConfirmando = ref(false)
const observaciones = ref('')
const errorMsg = ref('')

const yaCerrado = computed(() => cierre.value?.estadoSesion === 'CLOSED')

const recibosPagados = computed(() =>
  (cierre.value?.recibos ?? []).filter(r => r.estado === 'REGISTRADO')
)

const recibosCancelados = computed(() =>
  (cierre.value?.recibos ?? []).filter(r => r.estado === 'CANCELADO')
)

const fechaHoraMostrar = computed(() => {
  const raw = cierre.value?.fechaCierre || new Date().toISOString()
  const dt = new Date(raw)
  return {
    fecha: dt.toLocaleDateString('es-MX', { year: 'numeric', month: '2-digit', day: '2-digit' }),
    hora: dt.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', second: '2-digit' }),
  }
})

function formatMoney(val: number): string {
  return Number(val || 0).toLocaleString('es-MX', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })
}

async function cargarHistorial(): Promise<void> {
  try {
    historialCierres.value = await cajaApi.getHistorialCierres(10)
  } catch {
    historialCierres.value = []
  }
}

async function cargarResumen(silent = false): Promise<void> {
  if (!silent) {
    isCargando.value = true
  }
  errorMsg.value = ''
  try {
    cierre.value = await cajaApi.getCierreActual()
  } catch (err: any) {
    if (!cierre.value) {
      errorMsg.value = err?.response?.data?.message || 'No se pudo cargar el resumen de cierre de caja.'
    }
  } finally {
    if (!silent) {
      isCargando.value = false
    }
  }
}

async function confirmarCierre(): Promise<void> {
  if (!cierre.value || yaCerrado.value) return
  isConfirmando.value = true
  errorMsg.value = ''
  try {
    const cerrado = await cajaApi.realizarCierreCaja({
      montoContado: cierre.value.totalCorte,
      observaciones: observaciones.value.trim() || undefined,
    })
    cierre.value = cerrado
    await cargarHistorial()
    emit('closed', cerrado)
  } catch (err: any) {
    errorMsg.value = err?.response?.data?.message || 'Error al registrar el cierre de caja.'
  } finally {
    isConfirmando.value = false
  }
}

function formatFechaHoraCierre(iso: string): string {
  const dt = new Date(iso)
  if (Number.isNaN(dt.getTime())) return iso
  return `${dt.toLocaleDateString('es-MX', { year: 'numeric', month: '2-digit', day: '2-digit' })} ${dt.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' })}`
}

function exportarCSV(): void {
  if (!cierre.value) return
  const c = cierre.value
  const fh = fechaHoraMostrar.value
  const lines: string[] = [
    'TECNM CAMPUS MONCLOVA - CIERRE DE CAJA',
    `Cajero,"${c.cajeroNombre} (${c.cajeroUsuario})"`,
    `Fecha,${fh.fecha}`,
    `Hora,${fh.hora}`,
    `Estado,${c.estadoSesion === 'CLOSED' ? 'CERRADO' : 'VISTA PREVIA'}`,
    '',
    'RESUMEN DE INGRESOS (SOLO RECIBOS REGISTRADOS)',
    `Recibos Pagados (REGISTRADO),${c.totalRegistrados}`,
    `Cobrado en Efectivo,${c.montoRegistradoEfectivo.toFixed(2)}`,
    `Cobrado en Banco / Transferencia,${c.montoRegistradoBanco.toFixed(2)}`,
    `TOTAL CORTE DE CAJA,${c.totalCorte.toFixed(2)}`,
    '',
    'APARTADO DE RECIBOS CANCELADOS (NO SUMADOS AL CORTE)',
    `Recibos Cancelados,${c.totalCancelados}`,
    `Monto Cancelado,${c.montoCancelado.toFixed(2)}`,
    '',
    'DESGLOSE POR CONCEPTO',
    'Concepto,Cantidad,Total Recaudado',
  ]

  for (const item of c.conceptos) {
    const safeName = item.concepto.replace(/"/g, '""')
    lines.push(`"${safeName}",${item.cantidad},${item.totalRecaudado.toFixed(2)}`)
  }

  lines.push('')
  lines.push('RECIBOS PAGADOS (REGISTRADO)')
  lines.push('No Recibo,Folio,Matricula,Alumno,Metodo,Total')
  for (const r of recibosPagados.value) {
    lines.push(`${r.numeroRecibo},"${r.folioAdministrativo}","${r.alumnoMatricula}","${r.alumnoNombre.replace(/"/g, '""')}","${r.metodoPago}",${r.total.toFixed(2)}`)
  }

  lines.push('')
  lines.push('RECIBOS CANCELADOS (NO SUMADOS AL CORTE)')
  lines.push('No Recibo,Folio,Matricula,Alumno,Total')
  for (const r of recibosCancelados.value) {
    lines.push(`${r.numeroRecibo},"${r.folioAdministrativo}","${r.alumnoMatricula}","${r.alumnoNombre.replace(/"/g, '""')}",${r.total.toFixed(2)}`)
  }

  const csvContent = '\uFEFF' + lines.join('\n')
  const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = `cierre_caja_${fh.fecha.replace(/\//g, '-')}.csv`
  link.click()
  URL.revokeObjectURL(url)
}

function exportarPDF(): void {
  if (!cierre.value) return
  const c = cierre.value
  const fh = fechaHoraMostrar.value
  const conceptosRows = c.conceptos.length > 0
    ? c.conceptos.map(item => `
      <tr>
        <td>${item.concepto}</td>
        <td style="text-align:center;">${item.cantidad}</td>
        <td style="text-align:right;">$${formatMoney(item.totalRecaudado)}</td>
      </tr>
    `).join('')
    : '<tr><td colspan="3" style="text-align:center;color:#64748b;">Sin conceptos pagados en este turno</td></tr>'

  const win = window.open('', '_blank', 'width=860,height=720')
  if (!win) return

  win.document.write(`
    <!doctype html>
    <html lang="es">
    <head>
      <meta charset="utf-8" />
      <title>Cierre de Caja - TecNM Campus Monclova</title>
      <style>
        body { font-family: Arial, sans-serif; color: #0f172a; margin: 28px; font-size: 13px; }
        h1 { font-size: 18px; color: #1b396a; margin: 0 0 4px; }
        .sub { color: #475569; margin-bottom: 16px; }
        .meta { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; background: #f8fafc; border: 1px solid #cbd5e1; padding: 12px; border-radius: 6px; margin-bottom: 16px; }
        .meta strong { display: block; font-size: 11px; color: #475569; text-transform: uppercase; }
        .cards { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; margin-bottom: 16px; }
        .card { border: 1px solid #cbd5e1; border-radius: 6px; padding: 10px; }
        .card.cancel { background: #fef2f2; border-color: #fecaca; }
        .card.total { background: #eff6ff; border-color: #93c5fd; }
        .card small { display: block; color: #475569; font-size: 11px; }
        .card b { font-size: 17px; color: #1b396a; }
        .card.cancel b { color: #b91c1c; }
        table { width: 100%; border-collapse: collapse; margin-top: 8px; }
        th, td { border: 1px solid #cbd5e1; padding: 8px; text-align: left; }
        th { background: #1b396a; color: #fff; font-size: 12px; }
        .foot { margin-top: 28px; display: flex; justify-content: space-between; font-size: 12px; color: #475569; }
      </style>
    </head>
    <body>
      <h1>TECNOLÓGICO NACIONAL DE MÉXICO - CAMPUS MONCLOVA</h1>
      <div class="sub">Comprobante de Cierre y Corte de Caja (${c.estadoSesion === 'CLOSED' ? 'CIERRE OFICIAL' : 'VISTA PREVIA'})</div>
      <div class="meta">
        <div><strong>Cajero responsable</strong>${c.cajeroNombre} (${c.cajeroUsuario})</div>
        <div><strong>Fecha de corte</strong>${fh.fecha}</div>
        <div><strong>Hora de corte</strong>${fh.hora}</div>
      </div>
      <div class="cards">
        <div class="card">
          <small>Recibos Pagados (REGISTRADO)</small>
          <b>${c.totalRegistrados} recibos</b>
          <small>Efectivo: $${formatMoney(c.montoRegistradoEfectivo)} | Banco: $${formatMoney(c.montoRegistradoBanco)}</small>
        </div>
        <div class="card total">
          <small>Total Exacto Corte de Caja</small>
          <b>$${formatMoney(c.totalCorte)} MXN</b>
          <small>Solo recibos con estatus REGISTRADO</small>
        </div>
        <div class="card cancel">
          <small>Recibos Cancelados (NO sumados)</small>
          <b>${c.totalCancelados} ($${formatMoney(c.montoCancelado)})</b>
          <small>Excluidos del corte de caja</small>
        </div>
      </div>
      <h3>Desglose de Recibos por Concepto</h3>
      <table>
        <thead>
          <tr>
            <th>Concepto</th>
            <th style="text-align:center;">Cantidad</th>
            <th style="text-align:right;">Total Recaudado</th>
          </tr>
        </thead>
        <tbody>${conceptosRows}</tbody>
      </table>
      <div class="foot">
        <span>Firma del Cajero: ___________________________</span>
        <span>Vo. Bo. Tesorería: ___________________________</span>
      </div>
      <script>window.onload = () => { window.print(); }<\/script>
    </body>
    </html>
  `)
  win.document.close()
}

onMounted(() => {
  void cargarResumen(Boolean(cierre.value))
  void cargarHistorial()
})
</script>

<template>
  <div class="cierre-overlay" @click.self="emit('close')">
    <div class="cierre-modal" role="dialog" aria-modal="true" aria-label="Cierre de Caja">
      <header class="cierre-header">
        <div>
          <h2>Cierre de Caja - Turno Actual</h2>
          <p class="cierre-subtitle">
            Corte exacto de recibos pagados (<strong>REGISTRADO</strong>) con desglose por concepto
          </p>
        </div>
        <button type="button" class="cierre-close-btn" @click="emit('close')">×</button>
      </header>

      <div v-if="isCargando" class="cierre-loading">
        Calculando corte de caja...
      </div>

      <div v-else-if="cierre" class="cierre-body">
        <div v-if="errorMsg" class="cierre-error">{{ errorMsg }}</div>

        <div class="cierre-meta-grid">
          <div class="meta-box">
            <span class="meta-label">Cajero responsable</span>
            <strong>{{ cierre.cajeroNombre }}</strong>
            <small>{{ cierre.cajeroUsuario }}</small>
          </div>
          <div class="meta-box">
            <span class="meta-label">Fecha de corte</span>
            <strong>{{ fechaHoraMostrar.fecha }}</strong>
            <small>{{ yaCerrado ? 'Corte confirmado' : 'Fecha actual' }}</small>
          </div>
          <div class="meta-box">
            <span class="meta-label">Hora de corte</span>
            <strong>{{ fechaHoraMostrar.hora }}</strong>
            <small>{{ yaCerrado ? 'CERRADO' : 'TURNO ABIERTO' }}</small>
          </div>
        </div>

        <div class="cierre-kpi-grid">
          <div class="kpi-card">
            <span class="kpi-label">Recibos Pagados (REGISTRADO)</span>
            <strong class="kpi-value">{{ cierre.totalRegistrados }}</strong>
            <small>Efectivo: ${{ formatMoney(cierre.montoRegistradoEfectivo) }} · Banco: ${{ formatMoney(cierre.montoRegistradoBanco) }}</small>
          </div>
          <div class="kpi-card kpi-total">
            <span class="kpi-label">Total Corte de Caja</span>
            <strong class="kpi-value">${{ formatMoney(cierre.totalCorte) }}</strong>
            <small>Suma exacta de recibos pagados</small>
          </div>
          <div class="kpi-card kpi-cancelled">
            <span class="kpi-label">Recibos Cancelados (Apartado)</span>
            <strong class="kpi-value">{{ cierre.totalCancelados }} · ${{ formatMoney(cierre.montoCancelado) }}</strong>
            <small>No se suma al total del corte</small>
          </div>
        </div>

        <div class="cierre-section">
          <h3>Total de Recibos por Concepto</h3>
          <div class="cierre-table-wrap">
            <table class="cierre-table">
              <thead>
                <tr>
                  <th>Concepto Cobrado</th>
                  <th class="col-center">Cantidad</th>
                  <th class="col-right">Total Recaudado</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="cierre.conceptos.length === 0">
                  <td colspan="3" class="empty-cell">No hay recibos pagados registrados en este turno.</td>
                </tr>
                <tr v-for="item in cierre.conceptos" :key="item.concepto">
                  <td>{{ item.concepto }}</td>
                  <td class="col-center"><strong>{{ item.cantidad }}</strong></td>
                  <td class="col-right">${{ formatMoney(item.totalRecaudado) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>

        <div class="cierre-section">
          <h3>Recibos Emitidos Pagados ({{ recibosPagados.length }})</h3>
          <div class="cierre-table-wrap">
            <table class="cierre-table">
              <thead>
                <tr>
                  <th># Recibo</th>
                  <th>Matrícula / Alumno</th>
                  <th>Método</th>
                  <th class="col-right">Total</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="recibosPagados.length === 0">
                  <td colspan="4" class="empty-cell">No hay recibos pagados en este turno.</td>
                </tr>
                <tr v-for="r in recibosPagados" :key="r.id">
                  <td><strong>#{{ r.numeroRecibo }}</strong></td>
                  <td>{{ r.alumnoMatricula }} · {{ r.alumnoNombre }}</td>
                  <td>{{ r.metodoPago }}</td>
                  <td class="col-right">${{ formatMoney(r.total) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>

        <div class="cierre-section">
          <h3>Recibos Cancelados — Apartado (NO sumados al corte: {{ recibosCancelados.length }})</h3>
          <div class="cierre-table-wrap">
            <table class="cierre-table">
              <thead>
                <tr>
                  <th># Recibo</th>
                  <th>Matrícula / Alumno</th>
                  <th class="col-right">Monto Cancelado</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="recibosCancelados.length === 0">
                  <td colspan="3" class="empty-cell">Sin recibos cancelados en este turno.</td>
                </tr>
                <tr v-for="r in recibosCancelados" :key="r.id">
                  <td><strong>#{{ r.numeroRecibo }}</strong></td>
                  <td>{{ r.alumnoMatricula }} · {{ r.alumnoNombre }}</td>
                  <td class="col-right">${{ formatMoney(r.total) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>

        <div v-if="!yaCerrado" class="cierre-notes">
          <label for="obs-cierre">Observaciones del cierre (opcional):</label>
          <input
            id="obs-cierre"
            v-model="observaciones"
            type="text"
            placeholder="Ej. Corte de turno matutino sin novedades"
          />
        </div>

        <div v-if="yaCerrado" class="cierre-success-banner">
          Cierre de caja registrado correctamente en PostgreSQL. El turno actual quedó reiniciado en $0.00 para los próximos cobros.
        </div>

        <div class="cierre-section">
          <h3>Historial de Cortes Guardados ({{ historialCierres.length }})</h3>
          <div class="cierre-table-wrap">
            <table class="cierre-table">
              <thead>
                <tr>
                  <th>Cajero</th>
                  <th>Fecha y Hora</th>
                  <th class="col-center">Pagados</th>
                  <th class="col-center">Cancelados</th>
                  <th class="col-right">Total Corte</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="historialCierres.length === 0">
                  <td colspan="5" class="empty-cell">Aún no se ha registrado ningún corte de caja en la base de datos.</td>
                </tr>
                <tr v-for="h in historialCierres" :key="h.id">
                  <td><strong>{{ h.cajeroNombre }}</strong></td>
                  <td>{{ formatFechaHoraCierre(h.horaCorte) }}</td>
                  <td class="col-center">{{ h.totalRegistrados }}</td>
                  <td class="col-center">{{ h.totalCancelados }}</td>
                  <td class="col-right"><strong>${{ formatMoney(h.totalCorte) }}</strong></td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <footer class="cierre-footer">
        <div class="export-actions">
          <button type="button" class="btn-outline" :disabled="!cierre" @click="exportarPDF">
            Exportar PDF / Imprimir
          </button>
          <button type="button" class="btn-outline" :disabled="!cierre" @click="exportarCSV">
            Exportar Excel (.csv)
          </button>
        </div>
        <div class="main-actions">
          <button type="button" class="btn-secondary" @click="emit('close')">
            Cerrar
          </button>
          <button
            v-if="!yaCerrado"
            type="button"
            class="btn-primary"
            :disabled="isConfirmando || isCargando || !cierre"
            @click="confirmarCierre"
          >
            {{ isConfirmando ? 'Cerrando caja...' : 'Confirmar Cierre de Caja' }}
          </button>
        </div>
      </footer>
    </div>
  </div>
</template>

<style scoped>
.cierre-overlay {
  position: fixed;
  inset: 0;
  background: rgba(15, 23, 42, 0.58);
  display: flex;
  align-items: center;
  justify-content: center;
  z-index: 1200;
  padding: 16px;
}
.cierre-modal {
  background: #ffffff;
  color: #0f172a;
  width: 100%;
  max-width: 820px;
  border-radius: 12px;
  box-shadow: 0 20px 50px rgba(15, 23, 42, 0.28);
  overflow: hidden;
  display: flex;
  flex-direction: column;
  max-height: 90vh;
}
.cierre-header {
  background: #1b396a;
  color: #ffffff;
  padding: 14px 20px;
  display: flex;
  justify-content: space-between;
  align-items: center;
}
.cierre-header h2 {
  margin: 0;
  font-size: 17px;
}
.cierre-subtitle {
  margin: 2px 0 0;
  font-size: 12px;
  color: #dbeafe;
}
.cierre-close-btn {
  background: transparent;
  border: none;
  color: #ffffff;
  font-size: 24px;
  cursor: pointer;
  line-height: 1;
}
.cierre-body {
  padding: 18px 20px;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 14px;
}
.cierre-loading {
  padding: 36px;
  text-align: center;
  color: #475569;
}
.cierre-error {
  background: #fef2f2;
  color: #b91c1c;
  border: 1px solid #fecaca;
  padding: 10px 12px;
  border-radius: 8px;
  font-size: 13px;
}
.cierre-meta-grid,
.cierre-kpi-grid {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 10px;
}
.meta-box,
.kpi-card {
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  padding: 10px 12px;
  background: #f8fafc;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.meta-label,
.kpi-label {
  font-size: 11px;
  text-transform: uppercase;
  color: #64748b;
  font-weight: 600;
}
.kpi-value {
  font-size: 19px;
  color: #1b396a;
}
.kpi-total {
  background: #eff6ff;
  border-color: #93c5fd;
}
.kpi-cancelled {
  background: #fef2f2;
  border-color: #fecaca;
}
.kpi-cancelled .kpi-value {
  color: #b91c1c;
}
.cierre-section h3 {
  margin: 0 0 8px;
  font-size: 14px;
  color: #1b396a;
}
.cierre-table-wrap {
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  overflow: hidden;
  max-height: 220px;
  overflow-y: auto;
}
.cierre-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 13px;
}
.cierre-table th {
  background: #1b396a;
  color: #ffffff;
  padding: 8px 10px;
  text-align: left;
  font-size: 12px;
}
.cierre-table td {
  padding: 8px 10px;
  border-top: 1px solid #e2e8f0;
}
.col-center {
  text-align: center !important;
}
.col-right {
  text-align: right !important;
}
.empty-cell {
  text-align: center;
  color: #64748b;
  padding: 18px;
}
.cierre-notes {
  display: flex;
  flex-direction: column;
  gap: 4px;
  font-size: 12px;
  color: #475569;
}
.cierre-notes input {
  border: 1px solid #cbd5e1;
  border-radius: 6px;
  padding: 8px 10px;
  font-size: 13px;
}
.cierre-success-banner {
  background: #ecfdf5;
  border: 1px solid #a7f3d0;
  color: #065f46;
  padding: 10px 12px;
  border-radius: 8px;
  font-size: 13px;
  font-weight: 600;
}
.cierre-footer {
  padding: 12px 20px;
  border-top: 1px solid #e2e8f0;
  background: #f8fafc;
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}
.export-actions,
.main-actions {
  display: flex;
  gap: 8px;
}
.btn-outline,
.btn-secondary,
.btn-primary {
  padding: 8px 14px;
  border-radius: 6px;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
  border: 1px solid transparent;
}
.btn-outline {
  background: #ffffff;
  border-color: #1b396a;
  color: #1b396a;
}
.btn-secondary {
  background: #ffffff;
  border-color: #cbd5e1;
  color: #334155;
}
.btn-primary {
  background: #1b396a;
  color: #ffffff;
}
.btn-primary:disabled,
.btn-outline:disabled {
  opacity: 0.55;
  cursor: not-allowed;
}
</style>
