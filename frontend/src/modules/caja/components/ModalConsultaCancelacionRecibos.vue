<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useTheme } from '../../../shared/composables/useTheme'
import * as cajaApi from '../api/cajaApi'
import type { AlumnoCaja, ReciboCaja } from '../types/caja'
import ReceiptSearchDropdown from './ReceiptSearchDropdown.vue'
import StudentSearchDropdown from './StudentSearchDropdown.vue'
import UiPagination from '../../../shared/components/UiPagination.vue'

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'recibo-cancelado', payload: { id: string; numeroRecibo: number; motivo: string }): void
}>()

const { dark } = useTheme()

function obtenerFechaHoy(): string {
  const hoy = new Date()
  const dia = String(hoy.getDate()).padStart(2, '0')
  const mes = String(hoy.getMonth() + 1).padStart(2, '0')
  const anio = hoy.getFullYear()
  return `${dia}/${mes}/${anio}`
}

function formatearFechaIsoAHoy(fechaIsoStr?: string): string {
  if (!fechaIsoStr) return obtenerFechaHoy()
  try {
    const d = new Date(fechaIsoStr)
    if (isNaN(d.getTime())) {
      const partes = fechaIsoStr.split('T')[0].split('-')
      if (partes.length === 3) return `${partes[2]}/${partes[1]}/${partes[0]}`
      return fechaIsoStr
    }
    const dia = String(d.getDate()).padStart(2, '0')
    const mes = String(d.getMonth() + 1).padStart(2, '0')
    const anio = d.getFullYear()
    return `${dia}/${mes}/${anio}`
  } catch {
    return fechaIsoStr
  }
}

// ==========================================
// Búsqueda de Recibo (Conectada al Backend)
// ==========================================
const numeroReciboBusqueda = ref('')
const isBuscandoRecibo = ref(false)
const reciboCargado = ref<ReciboCaja | null>(null)
const errorBusqueda = ref('')
const mensajeExito = ref('')

const sugerenciasRecibos = ref<ReciboCaja[]>([])
const mostrarSugerenciasRecibos = ref(false)
let debounceReciboTimeout: ReturnType<typeof setTimeout> | null = null

async function onInputNumeroRecibo(val: string): Promise<void> {
  numeroReciboBusqueda.value = val
  if (debounceReciboTimeout) clearTimeout(debounceReciboTimeout)

  const q = val.trim()
  if (!q) {
    sugerenciasRecibos.value = []
    mostrarSugerenciasRecibos.value = false
    return
  }

  mostrarSugerenciasRecibos.value = true
  debounceReciboTimeout = setTimeout(async () => {
    try {
      const resultados = await cajaApi.buscarRecibos(q, 10)
      sugerenciasRecibos.value = resultados
    } catch {
      sugerenciasRecibos.value = []
    }
  }, 180)
}

function seleccionarReciboSugerido(rec: ReciboCaja): void {
  numeroReciboBusqueda.value = rec.numeroRecibo.toString()
  cargarReciboEnFormulario(rec)
  sugerenciasRecibos.value = []
  mostrarSugerenciasRecibos.value = false
}

// ==========================================
// Búsqueda de Alumno con Componente Compartido (StudentSearchDropdown)
// ==========================================
const sugerenciasAlumnos = ref<AlumnoCaja[]>([])
const mostrarSugerenciasAlumnos = ref(false)
let debounceAlumnoTimeout: ReturnType<typeof setTimeout> | null = null

function onInputAlumno(val: string, campo: 'matricula' | 'nombre'): void {
  if (campo === 'matricula') matricula.value = val
  else nombre.value = val

  if (debounceAlumnoTimeout) clearTimeout(debounceAlumnoTimeout)
  const q = val.trim()
  if (q.length < 2) {
    sugerenciasAlumnos.value = []
    mostrarSugerenciasAlumnos.value = false
    return
  }

  mostrarSugerenciasAlumnos.value = true
  debounceAlumnoTimeout = setTimeout(async () => {
    try {
      sugerenciasAlumnos.value = await cajaApi.buscarAlumnos(q)
    } catch {
      sugerenciasAlumnos.value = []
    }
  }, 180)
}

async function seleccionarAlumnoSugerido(al: AlumnoCaja): Promise<void> {
  matricula.value = al.matricula
  nombre.value = al.nombreCompleto
  semestre.value = al.semestre
  carrera.value = al.carrera
  turno.value = al.turno || 'Matutino'
  mostrarSugerenciasAlumnos.value = false
  sugerenciasAlumnos.value = []
  errorBusqueda.value = ''

  isBuscandoRecibo.value = true
  try {
    const recibosAlumno = await cajaApi.buscarRecibos(al.matricula, 15)
    if (recibosAlumno.length === 1) {
      numeroReciboBusqueda.value = recibosAlumno[0].numeroRecibo.toString()
      cargarReciboEnFormulario(recibosAlumno[0])
    } else if (recibosAlumno.length > 1) {
      sugerenciasRecibos.value = recibosAlumno
      mostrarSugerenciasRecibos.value = true
    } else {
      reciboCargado.value = null
      partidas.value = []
      errorBusqueda.value = `El alumno ${al.nombreCompleto} (${al.matricula}) no tiene recibos registrados.`
    }
  } catch {
    errorBusqueda.value = 'Error al consultar los recibos del estudiante en el servidor.'
  } finally {
    isBuscandoRecibo.value = false
  }
}

// ==========================================
// Campos del Formulario
// ==========================================
const fecha = ref(obtenerFechaHoy())
const matricula = ref('')
const nombre = ref('')
const semestre = ref<number | ''>('')
const carrera = ref('')
const turno = ref('')
const motivoCancelacion = ref('')

interface PartidaItem {
  id: string
  concepto: string
  cantidad: number
  cuota: number
  adeudo: number
  importe: number
}

const partidas = ref<PartidaItem[]>([])
const paginaActual = ref(1)
const itemsPorPagina = 5
const partidasPaginadas = computed(() => {
  const inicio = (paginaActual.value - 1) * itemsPorPagina
  return partidas.value.slice(inicio, inicio + itemsPorPagina)
})

const pickerFechaRef = ref<HTMLInputElement | null>(null)
function abrirCalendario(): void {
  if (pickerFechaRef.value) {
    if (typeof pickerFechaRef.value.showPicker === 'function') {
      pickerFechaRef.value.showPicker()
    } else {
      pickerFechaRef.value.focus()
    }
  }
}

function onFechaSeleccionada(event: Event): void {
  const target = event.target as HTMLInputElement
  if (target?.value) {
    const partes = target.value.split('-')
    fecha.value = partes.length === 3 ? `${partes[2]}/${partes[1]}/${partes[0]}` : target.value
  }
}

async function buscarRecibo(): Promise<void> {
  const query = numeroReciboBusqueda.value.trim()
  if (!query) {
    errorBusqueda.value = 'Ingresa un número de recibo, folio o matrícula para consultar.'
    return
  }

  isBuscandoRecibo.value = true
  errorBusqueda.value = ''
  mensajeExito.value = ''
  mostrarSugerenciasRecibos.value = false

  try {
    const num = parseInt(query, 10)
    if (!isNaN(num) && String(num) === query) {
      try {
        const recibo = await cajaApi.getReciboPorNumero(num)
        if (recibo) {
          cargarReciboEnFormulario(recibo)
          return
        }
      } catch {
        // Continuar a búsqueda general si no coincide exacto
      }
    }

    const resultados = await cajaApi.buscarRecibos(query, 15)
    if (resultados.length === 1) {
      numeroReciboBusqueda.value = resultados[0].numeroRecibo.toString()
      cargarReciboEnFormulario(resultados[0])
    } else if (resultados.length > 1) {
      sugerenciasRecibos.value = resultados
      mostrarSugerenciasRecibos.value = true
    } else {
      errorBusqueda.value = `No se encontró ningún recibo para "${query}".`
      limpiarFormulario(false)
    }
  } catch {
    errorBusqueda.value = `Error al consultar "${query}" en el servidor.`
  } finally {
    isBuscandoRecibo.value = false
  }
}

function cargarReciboEnFormulario(recibo: ReciboCaja): void {
  reciboCargado.value = recibo
  fecha.value = formatearFechaIsoAHoy(recibo.fechaOperacion)
  matricula.value = recibo.alumno?.matricula || ''
  nombre.value = recibo.alumno?.nombreCompleto || ''
  semestre.value = recibo.alumno?.semestre || ''
  carrera.value = recibo.alumno?.carrera || ''
  turno.value = recibo.alumno?.turno || 'Matutino'
  motivoCancelacion.value = recibo.motivoCancelacion || ''
  paginaActual.value = 1

  partidas.value = (recibo.detalles || []).map((d) => ({
    id: d.id,
    concepto: d.descripcion,
    cantidad: d.cantidad,
    cuota: d.cuotaUnitario,
    adeudo: 0,
    importe: d.importeTotal,
  }))
}

const granTotal = computed(() => {
  if (reciboCargado.value && typeof (reciboCargado.value as any).total === 'number') {
    return (reciboCargado.value as any).total
  }
  return partidas.value.reduce((acc, p) => acc + p.importe, 0)
})

const estaCancelado = computed(() => {
  return (
    reciboCargado.value?.estado === 'CANCELADO' ||
    Boolean(reciboCargado.value?.fechaCancelacion)
  )
})

function formatearMoneda(valor: number): string {
  return valor.toLocaleString('es-MX', { style: 'currency', currency: 'MXN' })
}

// ==========================================
// Cancelación de Recibo
// ==========================================
const isCancelando = ref(false)
const confirmacionPendiente = ref(false)

function solicitarCancelar(): void {
  if (!reciboCargado.value) {
    errorBusqueda.value = 'Primero consulta un recibo para poder cancelarlo.'
    return
  }
  if (estaCancelado.value) {
    errorBusqueda.value = 'Este recibo ya se encuentra cancelado.'
    return
  }
  if (motivoCancelacion.value.trim().length < 5) {
    motivoCancelacion.value = 'Cancelación solicitada en ventanilla de caja'
  }
  confirmacionPendiente.value = true
}

async function ejecutarCancelacion(): Promise<void> {
  if (!reciboCargado.value) return

  isCancelando.value = true
  confirmacionPendiente.value = false
  errorBusqueda.value = ''

  const motivo = motivoCancelacion.value.trim() || 'Cancelación solicitada en ventanilla de caja'

  try {
    const actualizado = await cajaApi.cancelarRecibo(reciboCargado.value.id, motivo)
    reciboCargado.value = actualizado
    mensajeExito.value = `El recibo No. ${reciboCargado.value.numeroRecibo} ha sido cancelado satisfactoriamente.`
    emit('recibo-cancelado', {
      id: reciboCargado.value.id,
      numeroRecibo: reciboCargado.value.numeroRecibo,
      motivo,
    })
  } catch (err: any) {
    errorBusqueda.value = err?.response?.data?.message || 'Error al procesar la cancelación del recibo en el servidor.'
  } finally {
    isCancelando.value = false
  }
}

function cancelarConfirmacion(): void {
  confirmacionPendiente.value = false
}

function limpiarFormulario(limpiarBusqueda = true): void {
  if (limpiarBusqueda) numeroReciboBusqueda.value = ''
  reciboCargado.value = null
  fecha.value = obtenerFechaHoy()
  matricula.value = ''
  nombre.value = ''
  semestre.value = ''
  carrera.value = ''
  turno.value = ''
  motivoCancelacion.value = ''
  partidas.value = []
  errorBusqueda.value = ''
  mensajeExito.value = ''
  confirmacionPendiente.value = false
  sugerenciasRecibos.value = []
  mostrarSugerenciasRecibos.value = false
  sugerenciasAlumnos.value = []
  mostrarSugerenciasAlumnos.value = false
}

function cerrar(): void {
  emit('close')
}

function handleKeydown(e: KeyboardEvent): void {
  if (e.key === 'Escape') {
    if (confirmacionPendiente.value) confirmacionPendiente.value = false
    else cerrar()
  }
}

onMounted(async () => {
  window.addEventListener('keydown', handleKeydown)
  try {
    const recientes = await cajaApi.getRecibosRecientes(8)
    sugerenciasRecibos.value = recientes
  } catch {
    // ignore
  }
})

onUnmounted(() => {
  window.removeEventListener('keydown', handleKeydown)
})
</script>

<template>
  <div class="modal-backdrop" :class="{ 'dark-theme': dark }" @click.self="cerrar">
    <div class="tecnm-window" role="dialog" aria-modal="true" aria-labelledby="consulta-cancelar-recibo-title">
      <!-- HEADER INSTITUCIONAL MODERNO -->
      <header class="window-title-bar">
        <div class="window-title-left">
          <div class="window-icon-box">
            <svg class="window-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/>
              <polyline points="14 2 14 8 20 8"/>
              <line x1="9" y1="15" x2="15" y2="9"/>
              <line x1="15" y1="15" x2="9" y2="9"/>
            </svg>
          </div>
          <div class="title-text-group">
            <div class="title-row">
              <span id="consulta-cancelar-recibo-title" class="window-title-text">
                Consulta y Cancelación de Recibos
              </span>
              <span class="badge-modulo-gold">CONTROL DE CAJA</span>
            </div>
            <span class="window-subtitle-text">
              Búsqueda por número de recibo, folio, matrícula o nombre del estudiante
            </span>
          </div>
        </div>
        <button type="button" class="window-btn-close" title="Cerrar ventana" @click="cerrar">&times;</button>
      </header>

      <section class="window-content-panel">
        <!-- ALERTAS -->
        <div v-if="mensajeExito" class="alert-banner alert-success">
          <span>{{ mensajeExito }}</span>
          <button type="button" class="alert-close" @click="mensajeExito = ''">&times;</button>
        </div>

        <div v-if="errorBusqueda" class="alert-banner alert-danger">
          <span>{{ errorBusqueda }}</span>
          <button type="button" class="alert-close" @click="errorBusqueda = ''">&times;</button>
        </div>

        <div v-if="reciboCargado && estaCancelado" class="alert-banner alert-warning">
          <span>
            <strong>RECIBO CANCELADO</strong>
            <span v-if="reciboCargado.motivoCancelacion"> — Motivo: {{ reciboCargado.motivoCancelacion }}</span>
          </span>
        </div>

        <!-- TARJETA DE BÚSQUEDA (MISMO DISEÑO QUE DEPÓSITOS BANCARIOS) -->
        <div class="config-tools-card">
          <div class="config-fields-row">
            <div class="config-field config-field-grow" style="position: relative;">
              <label for="input-canc-recibo-no" class="field-label-sm">Recibo No / Folio / Matrícula</label>
              <div class="search-combo">
                <input
                  id="input-canc-recibo-no"
                  :value="numeroReciboBusqueda"
                  type="text"
                  class="tecnm-input-modern font-mono font-bold"
                  placeholder="Ej. 128660, FOL-2026... o matrícula"
                  @input="onInputNumeroRecibo(($event.target as HTMLInputElement).value)"
                  @focus="mostrarSugerenciasRecibos = sugerenciasRecibos.length > 0"
                  @keyup.enter="buscarRecibo"
                />
                <button
                  type="button"
                  class="btn-search-recibo"
                  :disabled="isBuscandoRecibo"
                  title="Buscar recibo"
                  @click="buscarRecibo"
                >
                  {{ isBuscandoRecibo ? '...' : 'Buscar' }}
                </button>
              </div>
              <ReceiptSearchDropdown
                :sugerencias="sugerenciasRecibos"
                :visible="mostrarSugerenciasRecibos"
                @select="seleccionarReciboSugerido"
              />
            </div>

            <div class="config-field">
              <label for="input-canc-fecha" class="field-label-sm">Fecha de Operación</label>
              <div class="input-date-wrapper">
                <input
                  id="input-canc-fecha"
                  v-model="fecha"
                  type="text"
                  class="tecnm-input-modern font-mono text-center"
                  placeholder="DD/MM/AAAA"
                />
                <input ref="pickerFechaRef" type="date" class="hidden-date-picker" tabindex="-1" @change="onFechaSeleccionada" />
                <button type="button" class="btn-calendar-icon" title="Elegir fecha" @click="abrirCalendario">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" class="icon-sm">
                    <rect x="3" y="4" width="18" height="18" rx="2" ry="2"/>
                    <line x1="16" y1="2" x2="16" y2="6"/>
                    <line x1="8" y1="2" x2="8" y2="6"/>
                    <line x1="3" y1="10" x2="21" y2="10"/>
                  </svg>
                </button>
              </div>
            </div>
          </div>
        </div>

        <!-- TARJETA DE BÚSQUEDA Y DATOS DEL ESTUDIANTE (MISMO COMPONENTE DE BÚSQUEDA) -->
        <div class="capture-card" style="position: relative;">
          <div class="capture-header">
            <span class="dot-gold"></span>
            <span class="capture-title">PADRÓN DE ESTUDIANTE</span>
            <span class="capture-hint">Escribe matrícula o nombre para consultar los recibos del alumno</span>
          </div>

          <div class="student-grid">
            <div class="config-field">
              <label for="input-canc-matricula" class="field-label-sm">Matrícula</label>
              <input
                id="input-canc-matricula"
                :value="matricula"
                type="text"
                class="tecnm-input-modern font-mono"
                placeholder="Ej. 23050243"
                @input="onInputAlumno(($event.target as HTMLInputElement).value, 'matricula')"
                @focus="mostrarSugerenciasAlumnos = sugerenciasAlumnos.length > 0"
              />
            </div>

            <div class="config-field config-field-grow">
              <label for="input-canc-nombre" class="field-label-sm">Nombre del Estudiante</label>
              <input
                id="input-canc-nombre"
                :value="nombre"
                type="text"
                class="tecnm-input-modern"
                placeholder="Buscar por nombre completo..."
                @input="onInputAlumno(($event.target as HTMLInputElement).value, 'nombre')"
                @focus="mostrarSugerenciasAlumnos = sugerenciasAlumnos.length > 0"
              />
            </div>

            <div class="config-field" style="width: 90px;">
              <label class="field-label-sm">Semestre</label>
              <input v-model="semestre" type="text" class="tecnm-input-modern text-center font-mono" placeholder="—" readonly />
            </div>

            <div class="config-field" style="min-width: 190px;">
              <label class="field-label-sm">Carrera</label>
              <input v-model="carrera" type="text" class="tecnm-input-modern" placeholder="Carrera académica" readonly />
            </div>

            <div class="config-field" style="width: 120px;">
              <label class="field-label-sm">Turno</label>
              <input v-model="turno" type="text" class="tecnm-input-modern" placeholder="Turno" readonly />
            </div>
          </div>

          <StudentSearchDropdown
            :sugerencias="sugerenciasAlumnos"
            :visible="mostrarSugerenciasAlumnos"
            @select="seleccionarAlumnoSugerido"
          />
        </div>

        <!-- 3 TARJETAS KPI (IGUAL A DEPÓSITOS BANCARIOS) -->
        <div class="kpi-row">
          <div class="kpi-card">
            <div class="kpi-label">RECIBO / FOLIO</div>
            <div class="kpi-value font-mono">
              {{ reciboCargado ? `#${reciboCargado.numeroRecibo}` : '—' }}
            </div>
            <div class="kpi-sub">
              {{ reciboCargado ? (reciboCargado.folioAdministrativo || reciboCargado.estado) : 'Sin recibo seleccionado' }}
            </div>
          </div>

          <div class="kpi-card">
            <div class="kpi-label">CONCEPTOS EN RECIBO</div>
            <div class="kpi-value">{{ partidas.length }}</div>
            <div class="kpi-sub">Estado: {{ reciboCargado ? reciboCargado.estado : 'EN ESPERA' }}</div>
          </div>

          <div class="kpi-card kpi-card-gold">
            <div class="kpi-label">TOTAL DEL RECIBO</div>
            <div class="kpi-value kpi-value-gold">{{ formatearMoneda(granTotal) }}</div>
            <div class="kpi-sub">Método: {{ reciboCargado?.metodoPago || '—' }}</div>
          </div>
        </div>

        <!-- TABLA MODERNA DE PARTIDAS -->
        <div class="table-modern-container">
          <table class="modern-table">
            <thead>
              <tr>
                <th>CONCEPTO</th>
                <th class="text-center">CANTIDAD</th>
                <th class="text-right">CUOTA UNITARIA</th>
                <th class="text-right">IMPORTE</th>
              </tr>
            </thead>
            <tbody>
              <tr v-if="partidas.length === 0">
                <td colspan="4" class="empty-row">
                  Busca por número de recibo, folio o selecciona un estudiante arriba para ver sus conceptos.
                </td>
              </tr>
              <tr v-for="item in partidasPaginadas" :key="item.id">
                <td class="font-semibold">{{ item.concepto }}</td>
                <td class="text-center font-mono">{{ item.cantidad }}</td>
                <td class="text-right font-mono">{{ formatearMoneda(item.cuota) }}</td>
                <td class="text-right font-mono font-bold">{{ formatearMoneda(item.importe) }}</td>
              </tr>
            </tbody>
          </table>
          <UiPagination
            v-if="partidas.length > itemsPorPagina"
            v-model:current-page="paginaActual"
            :total-items="partidas.length"
            :items-per-page="itemsPorPagina"
          />
        </div>

        <!-- MOTIVO DE CANCELACIÓN -->
        <div class="motivo-box">
          <label for="input-canc-motivo" class="field-label-sm">Motivo de Cancelación / Observaciones (Mínimo 5 caracteres)</label>
          <textarea
            id="input-canc-motivo"
            v-model="motivoCancelacion"
            rows="2"
            class="tecnm-textarea-modern"
            placeholder="Indica el motivo formal por el cual se cancela este recibo..."
            :disabled="estaCancelado"
          />
        </div>

        <!-- CONFIRMACIÓN DE CANCELACIÓN -->
        <div v-if="confirmacionPendiente" class="confirm-bar">
          <span>¿Confirmas cancelar definitivamente el recibo <strong>#{{ reciboCargado?.numeroRecibo }}</strong>?</span>
          <div class="confirm-actions">
            <button type="button" class="btn-danger-solid" :disabled="isCancelando" @click="ejecutarCancelacion">
              {{ isCancelando ? 'Cancelando...' : 'Sí, Cancelar Recibo' }}
            </button>
            <button type="button" class="btn-outline" @click="cancelarConfirmacion">No, volver</button>
          </div>
        </div>
      </section>

      <!-- BARRA INFERIOR -->
      <footer class="window-footer">
        <div class="footer-meta">
          {{ reciboCargado ? `Recibo #${reciboCargado.numeroRecibo} · ${reciboCargado.estado}` : 'Listo para consultar' }}
        </div>
        <div class="footer-actions">
          <button type="button" class="btn-outline" @click="limpiarFormulario(true)">Limpiar</button>
          <button type="button" class="btn-outline-danger" @click="cerrar">Salir</button>
          <button
            type="button"
            class="btn-danger-solid"
            :disabled="!reciboCargado || estaCancelado || isCancelando"
            @click="solicitarCancelar"
          >
            Cancelar Recibo
          </button>
        </div>
      </footer>
    </div>
  </div>
</template>

<style scoped>
.modal-backdrop {
  position: fixed;
  inset: 0;
  background: rgba(15, 23, 42, 0.65);
  backdrop-filter: blur(4px);
  display: grid;
  place-items: center;
  z-index: 1100;
  padding: 16px;
}

.tecnm-window {
  width: min(1040px, 100%);
  max-height: 92vh;
  background: #f8fafc;
  border-radius: 14px;
  overflow: hidden;
  display: flex;
  flex-direction: column;
  box-shadow: 0 25px 60px rgba(15, 23, 42, 0.35);
}

.window-title-bar {
  background: #1b396a;
  color: #ffffff;
  padding: 14px 20px;
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.window-title-left {
  display: flex;
  align-items: center;
  gap: 12px;
}

.window-icon-box {
  width: 36px;
  height: 36px;
  border-radius: 8px;
  background: rgba(255, 255, 255, 0.14);
  display: grid;
  place-items: center;
}

.window-icon {
  width: 20px;
  height: 20px;
  color: #fbbf24;
}

.title-row {
  display: flex;
  align-items: center;
  gap: 10px;
}

.window-title-text {
  font-size: 16px;
  font-weight: 700;
}

.badge-modulo-gold {
  background: rgba(245, 158, 11, 0.22);
  border: 1px solid rgba(251, 191, 36, 0.5);
  color: #fcd34d;
  font-size: 11px;
  font-weight: 700;
  padding: 2px 8px;
  border-radius: 999px;
}

.window-subtitle-text {
  font-size: 12px;
  color: #cbd5e1;
}

.window-btn-close {
  background: transparent;
  border: none;
  color: #e2e8f0;
  font-size: 24px;
  cursor: pointer;
  line-height: 1;
}

.window-content-panel {
  padding: 16px 20px;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.alert-banner {
  padding: 10px 14px;
  border-radius: 8px;
  font-size: 13px;
  display: flex;
  justify-content: space-between;
  align-items: center;
}
.alert-success { background: #dcfce7; color: #166534; border: 1px solid #86efac; }
.alert-danger { background: #fee2e2; color: #991b1b; border: 1px solid #fca5a5; }
.alert-warning { background: #fef3c7; color: #92400e; border: 1px solid #fcd34d; }
.alert-close { background: none; border: none; font-size: 18px; cursor: pointer; color: inherit; }

.config-tools-card, .capture-card {
  background: #ffffff;
  border: 1px solid #e2e8f0;
  border-radius: 10px;
  padding: 12px 14px;
}

.config-fields-row, .student-grid {
  display: flex;
  gap: 12px;
  flex-wrap: wrap;
  align-items: flex-end;
}

.config-field {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.config-field-grow { flex: 1; min-width: 220px; }

.field-label-sm {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
}

.search-combo, .input-date-wrapper {
  display: flex;
  gap: 6px;
  align-items: center;
  position: relative;
}

.tecnm-input-modern, .tecnm-textarea-modern {
  width: 100%;
  border: 1px solid #cbd5e1;
  border-radius: 8px;
  padding: 8px 10px;
  font-size: 13px;
  background: #ffffff;
  color: #0f172a;
}

.tecnm-input-modern:focus, .tecnm-textarea-modern:focus {
  outline: none;
  border-color: #1b396a;
  box-shadow: 0 0 0 2px rgba(27, 57, 106, 0.14);
}

.btn-search-recibo {
  background: #1b396a;
  color: #ffffff;
  border: none;
  border-radius: 8px;
  padding: 8px 14px;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
}

.btn-calendar-icon {
  background: #f1f5f9;
  border: 1px solid #cbd5e1;
  border-radius: 8px;
  padding: 7px 9px;
  cursor: pointer;
}
.icon-sm { width: 16px; height: 16px; color: #334155; }
.hidden-date-picker { position: absolute; opacity: 0; width: 0; height: 0; pointer-events: none; }

.capture-header {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
}
.dot-gold { width: 8px; height: 8px; border-radius: 50%; background: #d97706; }
.capture-title { font-size: 12px; font-weight: 700; color: #1e293b; }
.capture-hint { font-size: 12px; color: #64748b; }

.kpi-row {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 12px;
}

.kpi-card {
  background: #ffffff;
  border: 1px solid #e2e8f0;
  border-radius: 10px;
  padding: 12px 16px;
}
.kpi-card-gold {
  background: #fffbeb;
  border-color: #fcd34d;
}
.kpi-label { font-size: 11px; font-weight: 700; color: #64748b; }
.kpi-value { font-size: 20px; font-weight: 800; color: #0f294a; margin-top: 2px; }
.kpi-value-gold { color: #b45309; }
.kpi-sub { font-size: 11px; color: #64748b; margin-top: 2px; }

.table-modern-container {
  background: #ffffff;
  border: 1px solid #e2e8f0;
  border-radius: 10px;
  overflow: hidden;
}

.modern-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 13px;
}

.modern-table thead {
  background: #1b396a;
  color: #ffffff;
}
.modern-table th {
  padding: 10px 12px;
  text-align: left;
  font-size: 11px;
  font-weight: 700;
  letter-spacing: 0.04em;
}
.modern-table td {
  padding: 10px 12px;
  border-top: 1px solid #f1f5f9;
  color: #1e293b;
}
.empty-row {
  text-align: center;
  color: #64748b;
  padding: 20px !important;
}

.motivo-box {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.confirm-bar {
  background: #fef2f2;
  border: 1px solid #fca5a5;
  border-radius: 10px;
  padding: 10px 14px;
  display: flex;
  justify-content: space-between;
  align-items: center;
  font-size: 13px;
  color: #991b1b;
}
.confirm-actions { display: flex; gap: 8px; }

.window-footer {
  background: #ffffff;
  border-top: 1px solid #e2e8f0;
  padding: 12px 20px;
  display: flex;
  justify-content: space-between;
  align-items: center;
}
.footer-meta { font-size: 12px; color: #64748b; font-weight: 600; }
.footer-actions { display: flex; gap: 8px; }

.btn-outline {
  background: #ffffff;
  border: 1px solid #cbd5e1;
  color: #334155;
  border-radius: 8px;
  padding: 8px 14px;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
}
.btn-outline-danger {
  background: #ffffff;
  border: 1px solid #fca5a5;
  color: #dc2626;
  border-radius: 8px;
  padding: 8px 14px;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
}
.btn-danger-solid {
  background: #dc2626;
  border: none;
  color: #ffffff;
  border-radius: 8px;
  padding: 8px 16px;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
}
.btn-danger-solid:disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

.text-center { text-align: center; }
.text-right { text-align: right; }
.font-mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
.font-semibold { font-weight: 600; }
.font-bold { font-weight: 700; }
</style>
