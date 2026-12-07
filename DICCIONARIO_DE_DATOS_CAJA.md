# Diccionario de Datos Oficial: `cajadb` (Sistema de Control de Caja Universitaria)

**Institución:** Tecnológico Nacional de México — Campus Monclova  
**Proyecto:** Plataforma Web Modular Institucional — Módulo de Ingresos y Caja (`TecNM_Incomes`)  
**Asignatura Base:** Tópicos de Base de Datos (`IFF-1026`), Fundamentos de Gestión de Servicios de TI (`IFE-1014`), Administración de Servidores (`IFH-1002`)  
**Motor Objetivo:** PostgreSQL 17 (compatible con PostgreSQL 18 / Debian 13)  
**Script Maestro DDL:** [`setup_cajadb_master.sql`](./setup_cajadb_master.sql)

---

## 1. Arquitectura General y Cumplimiento de Especificaciones

### 1.1. Principios de Diseño de la Base de Datos
1. **Esquema Físico Canónico en Inglés (3FN):** Las **16 tablas físicas**, columnas, restricciones, secuencias, triggers y vistas analíticas utilizan nomenclatura estándar en inglés.
2. **Datos Institucionales en Español (UI):** Los catálogos oficiales (`careers`, `payment_concepts`, `academic_terms`) y descripciones visibles para cajeros y alumnos conservan texto institucional en español.
3. **Normalización 3FN y Desnormalización Histórica Controlada:**
   - Todas las relaciones operan en **Tercera Forma Normal** evitando dependencias transitivas (ej. títulos oficiales en `careers`, cuotas vigentes en `payment_concepts`, partidas en `receipt_items` separadas de `receipts`).
   - Como excepción contable intencional (**snapshot histórico**), `receipts` fija `student_name`, `student_career`, `student_semester` y `student_shift` en el instante del cobro para garantizar que cambios académicos futuros de un alumno no alteren comprobantes pasados.
4. **Desacoplamiento Multibase e Identificadores Institucionales (`TecNM_LoginControl`):**
   - El número de control (`students.student_id`) funciona como identificador institucional único para validación interdepartamental.
   - `cashier_username` en `receipts`, `revenue_policies` y `payment_transactions` se implementa como **llave foránea lógica** (`VARCHAR(64)` sin `FOREIGN KEY` hacia `users`) para permitir la transición hacia la identidad federada centralizada sin romper históricos.
   - La tabla `users` permanece como soporte operativo temporal mientras se completa la migración total de sesiones y roles administrativos desde `TecNM_LoginControl`.

### 1.2. Configuración de Conexión y Scripts de Inicialización

| Parámetro | Valor de Desarrollo Local (`docker-compose.yml` / `.env`) |
| :--- | :--- |
| **Base de Datos** | `cajadb` |
| **Usuario / Puerto** | `postgres` / `5432` *(en producción solo red interna `app-network`, sin exposición pública)* |
| **Variables de Entorno** | Definidas en [`.env.example`](./.env.example) y [`backend/.env.example`](./backend/.env.example); nunca exponer secretos productivos en el repositorio. |

**Orden de ejecución de scripts SQL:**
1. [`setup_cajadb_master.sql`](./setup_cajadb_master.sql) — Estructura completa (16 tablas, 29 índices, 2 funciones, 5 triggers, 6 vistas analíticas, 15 vistas de compatibilidad y catálogos base: 8 carreras, 7 ciclos, 4 usuarios, 62 conceptos oficiales).
2. [`scripts/seed_students_registry.sql`](./scripts/seed_students_registry.sql) — Carga consolidada del padrón estudiantil (`6,540` alumnos únicos).
3. [`scripts/seed_previous_receipts.sql`](./scripts/seed_previous_receipts.sql) — Carga histórica de recibos previos (`1,000` recibos, `1,078` partidas, `997` movimientos de pago) y sincronización de `receipt_number_seq`.
4. [`scripts/seed_receipts_2012.sql`](./scripts/seed_receipts_2012.sql) — Carga histórica del ciclo `2012-1` (`965` recibos, `1,999` partidas).

> **Cuentas demo de desarrollo** definidas en `setup_cajadb_master.sql` (solo para entorno de pruebas local; contraseña de referencia `Password123!` con hash ASP.NET Identity): `admin` (`Admin`), `cajero1` (`Cajero`), `cajero2` (`Cajero`), `usuario` (`User`).

---

## 2. Resumen de las 16 Tablas Físicas

| # | Dominio | Tabla Física | Vista de Compatibilidad | Clave Primaria | Descripción |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 1 | Catálogos | `careers` | `carreras` | `career_id` (`INT`) | Catálogo de 8 carreras oficiales TecNM Monclova. |
| 2 | Catálogos | `academic_terms` | `periodos_academicos` | `term_id` (`SERIAL`) | Ciclos escolares (`2012-1` a `2026-1`). |
| 3 | Identidad | `users` | *(directo `users`)* | `id` (`UUID`) | Cuentas locales de soporte/cajeros (temporal hasta federación completa). |
| 4 | Catálogos | `payment_concepts` | `conceptos_cobro` | `id` (`UUID`) | Aranceles, cuotas, recargos y cuentas contables. |
| 5 | Padrón | `students` | `alumnos` | `student_id` (`VARCHAR(20)`) | Padrón maestro de alumnos (número de control). |
| 6 | Padrón | `student_enrollment_history` | `alumno_matriculas_historial` | `history_id` (`BIGINT`) | Historial de cambios de matrícula previa → definitiva. |
| 7 | Finanzas | `scholarships` | `becas_descuentos` | `scholarship_id` (`BIGINT`) | Becas porcentuales o fijas asignadas por periodo. |
| 8 | Finanzas | `student_debts` | `adeudos` | `debt_id` (`BIGINT`) | Adeudos pendientes, parciales, liquidados o condonados. |
| 9 | Caja | `cashier_sessions` | `sesiones_caja` | `session_id` (`UUID`) | Cortes/turnos de ventanilla (apertura, arqueo, cierre). |
| 10 | Caja | `receipt_folios` | `folios` | `folio_number` (`BIGINT`) | Control de folios talonarios emitidos (Serie A). |
| 11 | Contabilidad | `revenue_policies` | `polizas_ingreso` | `policy_id` (`BIGINT`) | Pólizas diarias de concentración contable. |
| 12 | Caja | `receipts` | `recibos` | `id` (`UUID`) | Cabecera de recibos emitidos (definitivos y previos). |
| 13 | Caja | `receipt_items` | `detalles_recibo` | `id` (`UUID`) | Partidas desglosadas por concepto dentro de cada recibo. |
| 14 | Caja | `payment_transactions` | `movimientos_pago` | `transaction_id` (`BIGINT`) | Movimientos financieros por método de pago y referencia. |
| 15 | Calidad | `migration_issues` | `migracion_incidencias` | `id` (`BIGINT`) | Bitácora de inconsistencias detectadas en migración de Excel. |
| 16 | Auditoría | `audit_logs` | `bitacora_auditoria` | `id` (`BIGINT`) | Bitácora inmutable de auditoría activa por triggers (`JSONB`). |

---

## 3. Especificación Detallada de Tablas y Columnas

### 3.1. Dominio: Catálogos e Identidad

#### 1. `careers`
Catálogo de carreras profesionales oficiales del TecNM Campus Monclova.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `career_id` | `INT` | `NOT NULL` | `PK` | Clave numérica oficial institucional (`64, 65, 67, 68, 69, 70, 71, 74`). |
| `career_name` | `VARCHAR(50)` | `NOT NULL` | — | Abreviatura oficial mostrada en pantalla (ej. `Ing. Industrial`). |
| `full_name` | `VARCHAR(150)` | `NOT NULL` | — | Denominación oficial completa de la carrera. |
| `degree_title` | `VARCHAR(150)` | `NULL` | — | Título profesional que otorga. |
| `is_active` | `BOOLEAN` | `NOT NULL DEFAULT TRUE` | — | Indica si la carrera está vigente en oferta académica. |

#### 2. `academic_terms`
Ciclos o periodos académicos para asociar adeudos, becas y vigencias.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `term_id` | `SERIAL` | `NOT NULL` | `PK` | Identificador autoincrementable del periodo. |
| `code` | `VARCHAR(30)` | `NOT NULL` | `UNIQUE` | Código institucional del ciclo (ej. `2012-1`, `2026-1`). |
| `description` | `VARCHAR(150)` | `NULL` | — | Descripción legible (ej. `SEMESTRE ENERO-JUNIO 2026`). |
| `year` | `SMALLINT` | `NOT NULL` | — | Año calendario al que pertenece el ciclo. |
| `cycle` | `VARCHAR(20)` | `NOT NULL` | `CHECK (cycle IN ('PRIMAVERA', 'OTONO', 'VERANO', 'VERANILLO'))` | Clasificación del periodo escolar. |
| `start_date` | `DATE` | `NULL` | — | Fecha de inicio del periodo. |
| `end_date` | `DATE` | `NULL` | — | Fecha de cierre del periodo. |
| `is_active` | `BOOLEAN` | `NOT NULL DEFAULT TRUE` | — | Indica si es el periodo operativo activo. |

#### 3. `users`
Cuentas operativas de personal de caja, administración y auditoría (soporte local temporal para roles y sesiones de caja mientras opera el puente con `TecNM_LoginControl`).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `UUID` | `NOT NULL DEFAULT gen_random_uuid()` | `PK` | Identificador único universal del usuario. |
| `username` | `VARCHAR(64)` | `NOT NULL` | `UNIQUE` | Nombre de usuario operativo (ej. `admin`, `cajero1`). |
| `email` | `VARCHAR(254)` | `NOT NULL` | `UNIQUE` | Correo electrónico institucional. |
| `password` | `VARCHAR(512)` | `NOT NULL` | — | Hash criptográfico ASP.NET Core Identity. |
| `name` | `VARCHAR(160)` | `NOT NULL` | — | Nombre completo del empleado o cajero. |
| `role` | `VARCHAR(20)` | `NOT NULL DEFAULT 'Cajero'` | `CHECK (role IN ('Admin', 'User', 'Cajero', 'Auditor'))` | Rol de autorización del módulo. |
| `is_active` | `BOOLEAN` | `NOT NULL DEFAULT TRUE` | — | Bandera de cuenta habilitada. |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha de registro de la cuenta. |

#### 4. `payment_concepts` *(Auditada por `trg_audit_payment_concepts`)*
Catálogo institucional de conceptos de cobro, cuotas base y cuentas contables.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `UUID` | `NOT NULL DEFAULT gen_random_uuid()` | `PK` | Identificador único del concepto. |
| `code` | `VARCHAR(30)` | `NOT NULL` | `UNIQUE` | Clave contable oficial (ej. `5400-001-002-0037`, `INSC-VIG`, `KARD`). |
| `description` | `VARCHAR(200)` | `NOT NULL` | — | Nombre del trámite o cuota mostrado en recibos. |
| `base_fee` | `NUMERIC(12, 4)` | `NOT NULL` | `CHECK (base_fee >= 0)` | Cuota unitaria base en pesos mexicanos. |
| `display_order` | `INT` | `DEFAULT 0` | — | Prioridad de ordenamiento en el catálogo de caja. |
| `ledger_account_code` | `VARCHAR(30)` | `NULL` | — | Cuenta contable superior (ej. `5200`, `5400`). |
| `allows_scholarship` | `BOOLEAN` | `NOT NULL DEFAULT FALSE` | — | Define si admite cálculo automático de descuento por beca. |
| `category` | `VARCHAR(50)` | `NOT NULL DEFAULT 'Inscripción'` | — | Clasificación operativa (`Inscripción`, `Recargos`, `Constancias`, `Titulación`, `Cursos`, `Trámites`, `Becas`, `Descuentos`). |
| `is_active` | `BOOLEAN` | `NOT NULL DEFAULT TRUE` | — | Permite borrado lógico (*soft-delete*) sin romper historial de recibos. |

---

### 3.2. Dominio: Padrón Estudiantil, Becas y Adeudos

#### 5. `students`
Padrón maestro de estudiantes del TecNM Campus Monclova.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `student_id` | `VARCHAR(20)` | `NOT NULL` | `PK` | Matrícula / número de control institucional único (llave de interoperabilidad). |
| `full_name` | `VARCHAR(160)` | `NOT NULL` | — | Nombre completo indexado para autocompletado rápido en ventanilla. |
| `first_name` | `VARCHAR(100)` | `NULL` | — | Nombres del estudiante. |
| `last_name` | `VARCHAR(100)` | `NULL` | — | Apellidos del estudiante. |
| `gender` | `CHAR(1)` | `NULL` | `CHECK (gender IN ('M', 'F') OR gender IS NULL)` | Sexo administrativo. |
| `career_id` | `INT` | `NULL` | `FK -> careers(career_id) ON DELETE SET NULL` | Relación con catálogo de carreras. |
| `career_name` | `VARCHAR(150)` | `NOT NULL DEFAULT 'Sin Asignar'` | — | Nombre de carrera desnormalizado para consulta directa en ventanilla. |
| `semester` | `INTEGER` | `NOT NULL DEFAULT 1` | `CHECK (semester >= 1 AND semester <= 35)` | Semestre actual cursado. |
| `shift` | `VARCHAR(20)` | `NOT NULL DEFAULT 'Matutino'` | `CHECK (shift IN ('Matutino', 'Nocturno', 'Vespertino', 'Sabatino'))` | Turno escolar asignado. |
| `admission_ticket_number` | `VARCHAR(30)` | `NULL` | — | Número de ficha de aspirante / nuevo ingreso. |
| `internal_account_number` | `INT` | `NULL` | — | Cuenta interna de 5 dígitos (`cuentaA`) usada en conciliación bancaria `5+5`. |
| `academic_status` | `VARCHAR(30)` | `NOT NULL DEFAULT 'Inscrito'` | `CHECK (academic_status IN ('Inscrito', 'No Inscrito', 'Baja Temporal', 'Baja Definitiva', 'Egresado'))` | Situación académica actual. |
| `has_scholarship` | `BOOLEAN` | `NOT NULL DEFAULT FALSE` | — | Indica si el alumno cuenta con descuento activo. |
| `scholarship_percentage` | `NUMERIC(5, 2)` | `NOT NULL DEFAULT 0.00` | `CHECK (scholarship_percentage >= 0 AND scholarship_percentage <= 100)` | Porcentaje predeterminado de beca aplicable. |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora de alta en el padrón. |

#### 6. `student_enrollment_history`
Trazabilidad de cambios de matrícula (por ejemplo, transición de número de ficha a matrícula definitiva).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `history_id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Identificador único del movimiento de historial. |
| `student_id` | `VARCHAR(20)` | `NOT NULL` | `FK -> students(student_id) ON DELETE CASCADE` | Matrícula vigente actual. |
| `previous_student_id` | `VARCHAR(30)` | `NOT NULL` | — | Matrícula o ficha anterior. |
| `term_id` | `INT` | `NULL` | `FK -> academic_terms(term_id) ON DELETE RESTRICT` | Periodo en el que ocurrió el cambio. |
| `registered_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Marca de tiempo del cambio. |
| `change_reason` | `TEXT` | `NULL` | — | Justificación administrativa del cambio de matrícula. |

#### 7. `scholarships`
Becas y descuentos económicos otorgados por periodo escolar.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `scholarship_id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Identificador único de la beca. |
| `student_id` | `VARCHAR(20)` | `NOT NULL` | `FK -> students(student_id) ON DELETE CASCADE` | Estudiante beneficiario. |
| `term_id` | `INT` | `NOT NULL` | `FK -> academic_terms(term_id) ON DELETE RESTRICT` | Ciclo académico de vigencia. |
| `scholarship_type` | `VARCHAR(50)` | `NOT NULL DEFAULT 'ACADEMICA'` | — | Modalidad de apoyo (`ACADEMICA`, `DEPORTIVA`, `CONVENIO`, etc.). |
| `percentage` | `NUMERIC(5, 2)` | `DEFAULT 0.00` | `CHECK (percentage BETWEEN 0 AND 100)` | Descuento porcentual. |
| `fixed_amount` | `NUMERIC(12, 4)` | `DEFAULT 0.00` | `CHECK (fixed_amount >= 0)` | Descuento por monto fijo. |
| `reason` | `VARCHAR(250)` | `NULL` | — | Motivo o acuerdo de autorización. |
| `is_active` | `BOOLEAN` | `NOT NULL DEFAULT TRUE` | — | Vigencia de la beca. |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha de asignación. |

#### 8. `student_debts` *(Auditada por `trg_audit_student_debts` y actualizada por `trg_reverse_debt_cancellation`)*
Control de adeudos y saldos pendientes por alumno y periodo académico.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `debt_id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Identificador único del adeudo. |
| `student_id` | `VARCHAR(20)` | `NOT NULL` | `FK -> students(student_id) ON DELETE RESTRICT` | Alumno deudor. |
| `concept_name` | `VARCHAR(100)` | `NOT NULL` | — | Nombre del concepto adeudado. |
| `term_id` | `INT` | `NOT NULL` | `FK -> academic_terms(term_id) ON DELETE RESTRICT` | Periodo al que corresponde el adeudo. |
| `original_amount` | `NUMERIC(12, 4)` | `NOT NULL` | `CHECK (original_amount >= 0)` | Importe original del cargo. |
| `pending_balance` | `NUMERIC(12, 4)` | `NOT NULL` | `CHECK (pending_balance >= 0)` | Saldo insoluto restante tras abonos parciales. |
| `due_date` | `DATE` | `NULL` | — | Fecha límite de pago antes de vencimiento. |
| `status` | `VARCHAR(20)` | `NOT NULL DEFAULT 'PENDING'` | `CHECK (status IN ('PENDING', 'PARTIAL', 'SETTLED', 'CONDONED'))` | Estado del adeudo en DDL. *(Nota técnica de integración: `AdeudosService.cs` y `RecibosService.cs` manejan etiquetas `'PENDIENTE'`, `'PARCIAL'` y `'LIQUIDADO'`; al habilitar cobro/alta de adeudos en vivo debe alinearse el `CHECK` o los literales).* |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha de registro del adeudo. |

---

### 3.3. Dominio: Operación de Caja, Recibos y Contabilidad

#### 9. `cashier_sessions`
Control operativo de apertura, arqueo y cierre de turnos de ventanilla.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `session_id` | `UUID` | `NOT NULL DEFAULT gen_random_uuid()` | `PK` | Identificador único de sesión de caja. |
| `cashier_username` | `VARCHAR(64)` | `NOT NULL` | `FK -> users(username) ON DELETE RESTRICT` | Usuario del cajero que abre turno. |
| `cashier_name` | `VARCHAR(160)` | `NOT NULL` | — | Nombre del cajero en el turno. |
| `opened_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora de apertura. |
| `initial_cash` | `NUMERIC(12, 4)` | `NOT NULL DEFAULT 0.00` | — | Fondo inicial de caja. |
| `closed_at` | `TIMESTAMPTZ` | `NULL` | — | Fecha y hora de cierre. |
| `system_total` | `NUMERIC(12, 4)` | `NOT NULL DEFAULT 0.00` | — | Total calculado por el sistema. |
| `counted_total` | `NUMERIC(12, 4)` | `NULL` | — | Monto físico contado en arqueo. |
| `difference` | `NUMERIC(12, 4)` | `DEFAULT 0.00` | — | Diferencia entre arqueo físico y sistema. |
| `status` | `VARCHAR(20)` | `NOT NULL DEFAULT 'OPEN'` | `CHECK (status IN ('OPEN', 'CLOSED', 'AUDITED'))` | Estado operativo del corte. |
| `notes` | `TEXT` | `NULL` | — | Observaciones de cierre o auditoría. |

#### 10. `receipt_folios`
Registro maestro de folios numéricos asignados consecutivamente.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `folio_number` | `BIGINT` | `NOT NULL` | `PK` | Número consecutivo de folio emitido. |
| `series` | `VARCHAR(10)` | `NOT NULL DEFAULT 'A'` | — | Serie de talonario / ventanilla (`A`). |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha de asignación del folio. |
| `notes` | `TEXT` | `NULL` | — | Observaciones de generación automática. |

#### 11. `revenue_policies`
Pólizas diarias de ingresos que consolidan recibos para contabilidad institucional.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `policy_id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Identificador interno de póliza. |
| `policy_number` | `VARCHAR(50)` | `NOT NULL` | `UNIQUE` | Código administrativo de la póliza. |
| `policy_date` | `DATE` | `NOT NULL DEFAULT CURRENT_DATE` | — | Fecha contable de la póliza. |
| `total_collected` | `NUMERIC(12, 4)` | `NOT NULL DEFAULT 0.00` | — | Importe neto consolidado. |
| `cashier_username` | `VARCHAR(64)` | `NOT NULL` | *(FK lógica -> `users.username`)* | Usuario responsable del corte/póliza. |
| `status` | `VARCHAR(20)` | `NOT NULL DEFAULT 'OPEN'` | `CHECK (status IN ('OPEN', 'CONSOLIDATED', 'CANCELLED'))` | Estado contable de la póliza. |
| `created_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Marca de creación. |

#### 12. `receipts` *(Auditada por `trg_audit_receipts` y `trg_reverse_debt_cancellation`)*
Entidad transaccional central que registra cada comprobante oficial o previo emitido en ventanilla. Usa la secuencia **`receipt_number_seq`** (`START WITH 128450`).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `UUID` | `NOT NULL DEFAULT gen_random_uuid()` | `PK` | Identificador único universal del recibo. |
| `receipt_number` | `BIGINT` | `NOT NULL DEFAULT nextval('receipt_number_seq')` | `UNIQUE` | Número consecutivo visible en ticket/PDF. |
| `folio_number` | `VARCHAR(50)` | `NOT NULL` | *(Ref. lógica `FOL-YYYY-MM-N`)* | Folio administrativo asignado. |
| `issued_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora de emisión del recibo. |
| `effective_payment_date` | `TIMESTAMPTZ` | `DEFAULT CURRENT_TIMESTAMP` | — | Fecha efectiva del pago (ventanilla o ficha bancaria). |
| `student_id` | `VARCHAR(20)` | `NOT NULL` | `FK -> students(student_id) ON DELETE RESTRICT` | Matrícula del estudiante que paga. |
| `student_name` | `VARCHAR(160)` | `NOT NULL` | — | *Snapshot* histórico del nombre al momento del cobro. |
| `student_career` | `VARCHAR(150)` | `NOT NULL` | — | *Snapshot* histórico de la carrera al momento del cobro. |
| `student_semester` | `INTEGER` | `NOT NULL` | — | *Snapshot* histórico del semestre al momento del cobro. |
| `student_shift` | `VARCHAR(20)` | `NOT NULL` | — | *Snapshot* histórico del turno al momento del cobro. |
| `payment_method` | `VARCHAR(30)` | `NOT NULL` | — | Modalidad (`EFECTIVO`, `DEPOSITO_BANCARIO`, `TRANSFERENCIA`, `TARJETA_DEBITO`, `TARJETA_CREDITO`). |
| `bank_reference` | `VARCHAR(50)` | `NULL` | — | Referencia bancaria (10 dígitos `5+5` cuando aplica depósito/transferencia). |
| `bank_account` | `VARCHAR(50)` | `NULL` | — | Cuenta bancaria receptora. |
| `bank_transaction_date` | `TIMESTAMPTZ` | `NULL` | — | Fecha de operación bancaria. |
| `subtotal` | `NUMERIC(12, 4)` | `NOT NULL` | — | Suma bruta de las partidas antes de becas. |
| `discount_total` | `NUMERIC(12, 4)` | `NOT NULL DEFAULT 0.00` | — | Monto total descontado por becas o ajustes. |
| `total` | `NUMERIC(12, 4)` | `NOT NULL` | — | Importe neto cobrado. |
| `status_code` | `SMALLINT` | `NOT NULL DEFAULT 1` | — | Código numérico rápido (`1` = activo/vigente, `0` = cancelado). |
| `status` | `VARCHAR(20)` | `NOT NULL DEFAULT 'REGISTRADO'` | — | Estado operativo (`REGISTRADO`, `PREVIO`, `CANCELADO` / `CANCELLED`). |
| `receipt_type` | `VARCHAR(20)` | `NOT NULL DEFAULT 'DEFINITIVO'` | — | Clasificación del comprobante (`DEFINITIVO` vs `PREVIO`). |
| `is_locked` | `BOOLEAN` | `NOT NULL DEFAULT FALSE` | — | Bandera de bloqueo administrativo/contable. |
| `session_id` | `UUID` | `NULL` | `FK -> cashier_sessions(session_id) ON DELETE SET NULL` | Turno de caja asociado. |
| `policy_id` | `BIGINT` | `NULL` | `FK -> revenue_policies(policy_id) ON DELETE SET NULL` | Póliza contable en la que consolida. |
| `cancellation_reason` | `VARCHAR(500)` | `NULL` | — | Justificación obligatoria cuando el recibo es cancelado (o justificación de fecha). |
| `cancelled_at` | `TIMESTAMPTZ` | `NULL` | — | Fecha y hora exacta de cancelación. |
| `cashier_username` | `VARCHAR(64)` | `NOT NULL` | *(FK lógica -> `users.username`)* | Identificador del cajero que emitió el recibo. |
| `cashier_name` | `VARCHAR(160)` | `NOT NULL` | — | Nombre del cajero impreso en el comprobante. |

#### 13. `receipt_items`
Partidas o conceptos individuales facturados dentro de un recibo (relación `1:N` con `receipts`).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `UUID` | `NOT NULL DEFAULT gen_random_uuid()` | `PK` | Identificador único de la partida. |
| `receipt_id` | `UUID` | `NOT NULL` | `FK -> receipts(id) ON DELETE CASCADE` | Recibo al que pertenece la partida. |
| `concept_id` | `UUID` | `NULL` | `FK -> payment_concepts(id) ON DELETE SET NULL` | Referencia al catálogo de conceptos. |
| `description` | `VARCHAR(200)` | `NOT NULL` | — | Descripción exacta impresa en el recibo. |
| `quantity` | `INTEGER` | `NOT NULL` | `CHECK (quantity > 0)` | Cantidad de unidades cobradas. |
| `unit_price` | `NUMERIC(12, 4)` | `NOT NULL` | — | Cuota unitaria aplicada. |
| `scholarship_discount` | `NUMERIC(12, 4)` | `NOT NULL DEFAULT 0.00` | — | Descuento monetario aplicado en esta partida. |
| `total_amount` | `NUMERIC(12, 4)` | `NOT NULL` | — | Importe neto de la partida. |
| `academic_term` | `VARCHAR(20)` | `NULL` | — | Código del periodo escolar al que aplica (`2012-1`, `2026-1`, etc.). |

#### 14. `payment_transactions` *(Auditada por `trg_audit_payment_transactions`)*
Movimientos reales de ingreso de fondos asociados a cada recibo emitido.

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `transaction_id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Identificador único del movimiento financiero. |
| `receipt_id` | `UUID` | `NOT NULL` | `FK -> receipts(id) ON DELETE CASCADE` | Recibo que ampara el movimiento. |
| `payment_method` | `VARCHAR(30)` | `NOT NULL` | — | Forma de pago (`EFECTIVO`, `DEPOSITO_BANCARIO`, `TRANSFERENCIA`, `TARJETA_DEBITO`, `TARJETA_CREDITO`). |
| `reference_number` | `VARCHAR(100)` | `NULL` | — | Número de comprobante bancario o autorización (`'0'` en efectivo). |
| `amount` | `NUMERIC(12, 4)` | `NOT NULL` | `CHECK (amount > 0)` | Monto monetario positivo ingresado en caja. |
| `transaction_date` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora del movimiento. |
| `cashier_username` | `VARCHAR(64)` | `NOT NULL` | *(FK lógica -> `users.username`)* | Usuario de caja que recibió los fondos. |

---

### 3.4. Dominio: Calidad de Datos y Auditoría Activa

#### 15. `migration_issues`
Bitácora de control de calidad para registrar anomalías detectadas durante la migración de datos históricos (hojas Excel 2012/2016 hacia PostgreSQL).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Consecutivo de incidencia. |
| `source_table` | `VARCHAR(50)` | `NOT NULL` | — | Origen de la migración donde se detectó el problema. |
| `record_identifier` | `VARCHAR(100)` | `NULL` | — | Matrícula, folio o clave del registro afectado. |
| `detected_issue` | `TEXT` | `NOT NULL` | — | Descripción técnica de la inconsistencia detectada. |
| `logged_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora del hallazgo. |
| `is_resolved` | `BOOLEAN` | `NOT NULL DEFAULT FALSE` | — | Estado de atención de la incidencia. |
| `resolution_notes` | `TEXT` | `NULL` | — | Explicación de la normalización o corrección aplicada. |

#### 16. `audit_logs`
Bitácora inmutable de auditoría transaccional poblada automáticamente por los 4 triggers activos (`fn_audit_trail_logger()`).

| Columna | Tipo | Nulabilidad / Default | Clave / Restricciones | Descripción |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `BIGINT` | `GENERATED ALWAYS AS IDENTITY` | `PK` | Consecutivo cronológico de auditoría. |
| `table_name` | `VARCHAR(50)` | `NOT NULL` | — | Nombre de la tabla auditada (`receipts`, `student_debts`, `payment_concepts`, `payment_transactions`). |
| `operation` | `VARCHAR(10)` | `NOT NULL` | `CHECK (operation IN ('INSERT', 'UPDATE', 'DELETE'))` | Tipo de operación DML ejecutada. |
| `record_id` | `VARCHAR(100)` | `NULL` | — | Identificador del registro afectado convertido a texto. |
| `performed_by` | `VARCHAR(50)` | `NOT NULL DEFAULT CURRENT_USER` | — | Usuario resuelto por prioridad: `app.current_user` → `cashier_username` (en `receipts`) → `CURRENT_USER`. |
| `performed_at` | `TIMESTAMPTZ` | `NOT NULL DEFAULT CURRENT_TIMESTAMP` | — | Fecha y hora exacta del evento. |
| `client_ip` | `INET` | `NULL` | — | Dirección IP de red obtenida con `inet_client_addr()`. |
| `old_values` | `JSONB` | `NULL` | — | Estado anterior completo del registro (`UPDATE` y `DELETE`). |
| `new_values` | `JSONB` | `NULL` | — | Estado nuevo completo del registro (`INSERT` y `UPDATE`). |
| `changed_fields` | `TEXT[]` | `NULL` | — | Arreglo con los nombres exactos de columnas modificadas en operaciones `UPDATE`. |

---

## 4. Catálogo Completo de los 29 Índices de Rendimiento

Además de las claves primarias y restricciones `UNIQUE` (`academic_terms.code`, `users.username`, `users.email`, `payment_concepts.code`, `revenue_policies.policy_number`, `receipts.receipt_number`), se definieron **29 índices explícitos (`CREATE INDEX`)**:

| Tabla | Nombre del Índice | Columna(s) Indexada(s) | Objetivo de Consulta |
| :--- | :--- | :--- | :--- |
| `students` | `idx_students_name` | `full_name` | Autocompletado predictivo en ventanilla (`< 300 ms`). |
| `students` | `idx_students_career` | `career_id` | Filtrado de padrón por carrera. |
| `students` | `idx_students_status` | `academic_status` | Validación de alumnos inscritos vs bajas/egresados. |
| `students` | `idx_students_account` | `internal_account_number` | Conciliación de cuenta interna (`5+5`). |
| `student_enrollment_history` | `idx_hist_student_id` | `student_id` | Consulta rápida de historial por matrícula actual. |
| `student_enrollment_history` | `idx_hist_prev_id` | `previous_student_id` | Rastro por matrícula o ficha previa. |
| `scholarships` | `idx_scholarships_student` | `student_id` | Verificación de becas activas al cobrar. |
| `student_debts` | `idx_debts_student` | `student_id` | Alerta inmediata de adeudos en caja. |
| `student_debts` | `idx_debts_term` | `term_id` | Reportes de cartera vencida por ciclo escolar. |
| `student_debts` | `idx_debts_status` | `status` | Filtrado por adeudos pendientes / parciales / liquidados. |
| `payment_concepts` | `idx_concepts_code` | `code` | Búsqueda exacta por clave contable. |
| `payment_concepts` | `idx_concepts_category` | `category` | Agrupación en catálogos y reportes. |
| `payment_concepts` | `idx_concepts_active` | `is_active` | Listado de conceptos vigentes en caja. |
| `cashier_sessions` | `idx_sessions_cashier` | `cashier_username` | Consulta de turnos por cajero. |
| `cashier_sessions` | `idx_sessions_status` | `status` | Detección de cajas abiertas (`OPEN`). |
| `revenue_policies` | `idx_policies_date` | `policy_date` | Consulta de pólizas contables por fecha. |
| `receipts` | `idx_receipts_number` | `receipt_number` | Búsqueda directa por número consecutivo impreso. |
| `receipts` | `idx_receipts_folio` | `folio_number` | Localización por folio administrativo. |
| `receipts` | `idx_receipts_student` | `student_id` | Generación del kardex financiero del estudiante. |
| `receipts` | `idx_receipts_reference` | `bank_reference` | Detección y conciliación de referencias bancarias. |
| `receipts` | `idx_receipts_date` | `issued_at` | Cortes diarios, tendencias semanales y rangos de reporte. |
| `receipts` | `idx_receipts_status` | `status` | Exclusión rápida de recibos cancelados en sumatorias. |
| `receipt_items` | `idx_items_receipt` | `receipt_id` | Recuperación de partidas por recibo. |
| `receipt_items` | `idx_items_concept` | `concept_id` | Agrupación de recaudación por concepto de cobro. |
| `payment_transactions` | `idx_transactions_receipt` | `receipt_id` | Trazabilidad de pagos por recibo. |
| `payment_transactions` | `idx_transactions_method` | `payment_method` | Desglose del corte por efectivo, tarjeta o transferencia. |
| `audit_logs` | `idx_audit_table_op` | `(table_name, operation)` | Filtrado de auditoría por entidad y tipo DML. |
| `audit_logs` | `idx_audit_record_id` | `record_id` | Rastreo completo de cambios de un registro específico. |
| `audit_logs` | `idx_audit_performed_at` | `performed_at DESC` | Consulta cronológica inversa de eventos recientes. |

---

## 5. Reglas de Negocio Automatizadas (2 Funciones y 5 Triggers)

| Trigger | Tabla / Evento | Función Asociada | Comportamiento Exacto |
| :--- | :--- | :--- | :--- |
| `trg_reverse_debt_cancellation` | `receipts` (`AFTER UPDATE OF status`) | `fn_reverse_debt_on_cancellation()` | Si un recibo cambia a `'CANCELLED'` o `'CANCELADO'`, localiza en `student_debts` los adeudos ligados al alumno y a los conceptos de `receipt_items` que estuvieran `'SETTLED'`, `'PARTIAL'` o `'LIQUIDADO'`, restaurándolos con `pending_balance = original_amount`. |
| `trg_audit_receipts` | `receipts` (`AFTER INSERT OR UPDATE OR DELETE`) | `fn_audit_trail_logger()` | Registra en `audit_logs` toda emisión, actualización o cancelación de recibos con IP, usuario y diff `JSONB`. |
| `trg_audit_student_debts` | `student_debts` (`AFTER INSERT OR UPDATE OR DELETE`) | `fn_audit_trail_logger()` | Audita creación, abono, liquidación o condonación de adeudos. |
| `trg_audit_payment_concepts` | `payment_concepts` (`AFTER INSERT OR UPDATE OR DELETE`) | `fn_audit_trail_logger()` | Audita cambios de tarifa, cuenta contable o activación/desactivación de conceptos. |
| `trg_audit_payment_transactions` | `payment_transactions` (`AFTER INSERT OR UPDATE OR DELETE`) | `fn_audit_trail_logger()` | Audita todo movimiento monetario ingresado o modificado en caja. |

---

## 6. Catálogo de Vistas (21 Vistas en Total)

### 6.1. Vistas Analíticas en Inglés (`6` Vistas para Auditoría y Reportes)

| # | Vista Analítica | Tablas Base | Propósito |
| :-: | :--- | :--- | :--- |
| 1 | `vw_daily_cash_cut` | `receipts`, `payment_transactions` | Corte diario agrupado por fecha (`cut_date`), cajero y método de pago, diferenciando recibos emitidos, cancelados y `total_collected`. |
| 2 | `vw_receipt_details_report` | `receipts`, `receipt_items` | Reporte plano desglosado por partida, descuento de beca, motivo y fecha de cancelación para exportación (PDF/Excel/Word). |
| 3 | `vw_student_debts` | `student_debts`, `students`, `academic_terms` | Cartera de adeudos enriquecida con carrera, semestre, turno, código y año/ciclo escolar. |
| 4 | `vw_bank_deposits_reconciliation` | `receipts`, `students` | Conciliación exclusiva de `DEPOSITO_BANCARIO` y `TRANSFERENCIA`, descomponiendo `bank_reference` bajo el formato institucional **5+5** (`student_account_prefix` = caracteres 1–5, `concept_code_suffix` = caracteres 6–10). |
| 5 | `vw_revenue_policies_summary` | `revenue_policies`, `receipts` | Resumen de pólizas de ingreso con conteo de recibos asociados (`associated_receipts_count`). |
| 6 | `vw_student_financial_kardex` | `receipts`, `receipt_items` | Kardex histórico de pagos del estudiante (folio, concepto, cantidad, cuota, beca, método y estado). |

### 6.2. Vistas de Compatibilidad (`15` Vistas 1:1 Actualizables)

Mantienen compatibilidad total con las entidades mapeadas en [`backend/Data/TecNMDbContext.cs`](./backend/Data/TecNMDbContext.cs) sin duplicar datos físicos:

| Tabla Física (Inglés) | Vista Puente (Español) | Uso en Backend / Sistema |
| :--- | :--- | :--- |
| `careers` | `carreras` | EF Core `DbSet<Carrera>` |
| `academic_terms` | `periodos_academicos` | EF Core `DbSet<PeriodoAcademico>` |
| `students` | `alumnos` | EF Core `DbSet<Alumno>` |
| `student_enrollment_history` | `alumno_matriculas_historial` | EF Core `DbSet<AlumnoMatriculaHistorial>` |
| `scholarships` | `becas_descuentos` | EF Core `DbSet<BecaDescuento>` |
| `student_debts` | `adeudos` | EF Core `DbSet<Adeudo>` |
| `payment_concepts` | `conceptos_cobro` | EF Core `DbSet<ConceptoCobro>` |
| `cashier_sessions` | `sesiones_caja` | Interfaz de compatibilidad de sesiones |
| `receipt_folios` | `folios` | EF Core `DbSet<Folio>` |
| `revenue_policies` | `polizas_ingreso` | EF Core `DbSet<PolizaIngreso>` |
| `receipts` | `recibos` | EF Core `DbSet<Recibo>` |
| `receipt_items` | `detalles_recibo` | EF Core `DbSet<DetalleRecibo>` |
| `payment_transactions` | `movimientos_pago` | EF Core `DbSet<MovimientoPago>` |
| `migration_issues` | `migracion_incidencias` | Consulta de incidencias de migración |
| `audit_logs` | `bitacora_auditoria` | Consulta de auditoría en español |

---

## 7. Continuidad de Datos, Respaldos y Escalabilidad Futura

### 7.1. Política de Respaldos y Disaster Recovery (DRP)
Documentada formalmente en [`docs/DISASTER_RECOVERY.md`](./docs/DISASTER_RECOVERY.md):

| Tipo / Procedimiento | Script Windows | Script Linux/Docker | Frecuencia y Alcance |
| :--- | :--- | :--- | :--- |
| **Full Backup** | [`backup_full.bat`](./scripts/backup/backup_full.bat) | [`backup_full.sh`](./scripts/backup/backup_full.sh) | Diario (23:00 hrs): `pg_dump` binario comprimido (`.dump`) + volcado plano `.sql` en `backups/full/`. |
| **Incremental / Delta** | [`backup_incremental.bat`](./scripts/backup/backup_incremental.bat) | [`backup_incremental.sh`](./scripts/backup/backup_incremental.sh) | Cada 4 horas en horario de caja: exportación CSV de las últimas 24 h de `receipts`, `audit_logs` y `payment_transactions` en `backups/incremental/`. |
| **Restauración Automática** | [`restore.bat`](./scripts/backup/restore.bat) | [`restore.sh`](./scripts/backup/restore.sh) | A demanda ante incidentes: detección automática `.dump` (`pg_restore --clean --if-exists`) o `.sql` (`psql`). |

**Objetivos SLA Comprometidos:** Disponibilidad **≥ 99.0%**, **RPO < 15 minutos**, **RTO < 20 minutos** (y latencia transaccional ≤ 2.0 s).

### 7.2. Arquitectura Preparada para Escalabilidad Futura (`IFF-1026`)
1. **Esquema Maestro–Esclavo (*Streaming Replication* WAL):** Las 6 vistas `vw_*` aíslan todas las consultas analíticas pesadas para redirigirlas en una siguiente fase hacia una instancia `db-replica` (*Hot Standby* en solo lectura con `wal_level = replica` y `pg_basebackup -R`) sin degradar los cobros de ventanilla en el nodo Maestro.
2. **Particionamiento por Rango (`PARTITION BY RANGE`):** `audit_logs` (sin llaves foráneas entrantes y con índice `idx_audit_performed_at`) y `receipts` (indexada en `issued_at`) están diseñadas para particionarse anualmente conforme crezca el volumen histórico institucional.
3. **Despliegue Nativo en Debian 13:** Todos los scripts SQL en UTF-8 y el uso de `host.docker.internal` / red interna permiten operar con PostgreSQL nativo en el sistema operativo host Debian 13 mientras la aplicación web corre contenerizada.
