# Diagrama Entidad-Relación Completo (`cajadb` — 16 Tablas Físicas)

**Sistema:** Control de Caja Universitaria e Ingresos Propios (`TecNM_Incomes`)  
**Institución:** Tecnológico Nacional de México — Campus Monclova  
**Motor:** PostgreSQL 17 (compatible con PostgreSQL 18 / Debian 13)  
**Fuente Canónica:** [`setup_cajadb_master.sql`](./setup_cajadb_master.sql)

---

## 1. Resumen de Arquitectura del Modelo

El esquema físico de `cajadb` está normalizado en **Tercera Forma Normal (3FN)** con nombres canónicos en **inglés**, organizado en 4 dominios y complementado con reglas automatizadas en base de datos:

| Componente | Cantidad | Descripción |
| :--- | :---: | :--- |
| **Tablas físicas (3FN)** | **16** | Esquema relacional maestro (`careers`, `academic_terms`, `users`, `students`, `student_enrollment_history`, `scholarships`, `student_debts`, `payment_concepts`, `cashier_sessions`, `receipt_folios`, `revenue_policies`, `receipts`, `receipt_items`, `payment_transactions`, `migration_issues`, `audit_logs`). |
| **Índices explícitos** | **29** | Índices B-Tree para búsqueda predictiva en ventanilla, trazabilidad bancaria, auditoría y reportes. |
| **Vistas analíticas (`vw_*`)** | **6** | Consultas administrativas y contables de solo lectura en inglés (`vw_daily_cash_cut`, `vw_receipt_details_report`, `vw_student_debts`, `vw_bank_deposits_reconciliation`, `vw_revenue_policies_summary`, `vw_student_financial_kardex`). |
| **Vistas de compatibilidad** | **15** | Vistas 1:1 actualizables en español que enlazan sin fricción con `TecNMDbContext.cs` (.NET 10 / EF Core). |
| **Funciones y Triggers** | **2 / 5** | `fn_reverse_debt_on_cancellation()` (1 trigger contable) y `fn_audit_trail_logger()` (4 triggers de auditoría activa). |

> **Convención visual del diagrama:**
> - **Líneas sólidas (`||--o{`, `||--|{`):** Llaves foráneas físicas (`FOREIGN KEY`) garantizadas por integridad referencial.
> - **Líneas punteadas (`||..o{`):** Referencias lógicas (desacoplamiento multibase hacia `TecNM_LoginControl` / folios administrativos) y triggers de auditoría hacia `audit_logs`.

---

## 2. Diagrama Entidad-Relación Completo (16 Tablas)

```mermaid
erDiagram
    careers {
        int career_id PK
        varchar_50 career_name
        varchar_150 full_name
        varchar_150 degree_title
        boolean is_active
    }

    academic_terms {
        serial term_id PK
        varchar_30 code UK
        varchar_150 description
        smallint year
        varchar_20 cycle
        date start_date
        date end_date
        boolean is_active
    }

    users {
        uuid id PK
        varchar_64 username UK
        varchar_254 email UK
        varchar_512 password
        varchar_160 name
        varchar_20 role
        boolean is_active
        timestamptz created_at
    }

    students {
        varchar_20 student_id PK
        varchar_160 full_name
        varchar_100 first_name
        varchar_100 last_name
        char_1 gender
        int career_id FK
        varchar_150 career_name
        int semester
        varchar_20 shift
        varchar_30 admission_ticket_number
        int internal_account_number
        varchar_30 academic_status
        boolean has_scholarship
        numeric_5_2 scholarship_percentage
        timestamptz created_at
    }

    student_enrollment_history {
        bigint history_id PK
        varchar_20 student_id FK
        varchar_30 previous_student_id
        int term_id FK
        timestamptz registered_at
        text change_reason
    }

    scholarships {
        bigint scholarship_id PK
        varchar_20 student_id FK
        int term_id FK
        varchar_50 scholarship_type
        numeric_5_2 percentage
        numeric_12_4 fixed_amount
        varchar_250 reason
        boolean is_active
        timestamptz created_at
    }

    student_debts {
        bigint debt_id PK
        varchar_20 student_id FK
        varchar_100 concept_name
        int term_id FK
        numeric_12_4 original_amount
        numeric_12_4 pending_balance
        date due_date
        varchar_20 status
        timestamptz created_at
    }

    payment_concepts {
        uuid id PK
        varchar_30 code UK
        varchar_200 description
        numeric_12_4 base_fee
        int display_order
        varchar_30 ledger_account_code
        boolean allows_scholarship
        varchar_50 category
        boolean is_active
    }

    cashier_sessions {
        uuid session_id PK
        varchar_64 cashier_username FK
        varchar_160 cashier_name
        timestamptz opened_at
        numeric_12_4 initial_cash
        timestamptz closed_at
        numeric_12_4 system_total
        numeric_12_4 counted_total
        numeric_12_4 difference
        varchar_20 status
        text notes
    }

    receipt_folios {
        bigint folio_number PK
        varchar_10 series
        timestamptz created_at
        text notes
    }

    revenue_policies {
        bigint policy_id PK
        varchar_50 policy_number UK
        date policy_date
        numeric_12_4 total_collected
        varchar_64 cashier_username
        varchar_20 status
        timestamptz created_at
    }

    receipts {
        uuid id PK
        bigint receipt_number UK
        varchar_50 folio_number
        timestamptz issued_at
        timestamptz effective_payment_date
        varchar_20 student_id FK
        varchar_160 student_name
        varchar_150 student_career
        int student_semester
        varchar_20 student_shift
        varchar_30 payment_method
        varchar_50 bank_reference
        varchar_50 bank_account
        timestamptz bank_transaction_date
        numeric_12_4 subtotal
        numeric_12_4 discount_total
        numeric_12_4 total
        smallint status_code
        varchar_20 status
        varchar_20 receipt_type
        boolean is_locked
        uuid session_id FK
        bigint policy_id FK
        varchar_500 cancellation_reason
        timestamptz cancelled_at
        varchar_64 cashier_username
        varchar_160 cashier_name
    }

    receipt_items {
        uuid id PK
        uuid receipt_id FK
        uuid concept_id FK
        varchar_200 description
        int quantity
        numeric_12_4 unit_price
        numeric_12_4 scholarship_discount
        numeric_12_4 total_amount
        varchar_20 academic_term
    }

    payment_transactions {
        bigint transaction_id PK
        uuid receipt_id FK
        varchar_30 payment_method
        varchar_100 reference_number
        numeric_12_4 amount
        timestamptz transaction_date
        varchar_64 cashier_username
    }

    migration_issues {
        bigint id PK
        varchar_50 source_table
        varchar_100 record_identifier
        text detected_issue
        timestamptz logged_at
        boolean is_resolved
        text resolution_notes
    }

    audit_logs {
        bigint id PK
        varchar_50 table_name
        varchar_10 operation
        varchar_100 record_id
        varchar_50 performed_by
        timestamptz performed_at
        inet client_ip
        jsonb old_values
        jsonb new_values
        text_array changed_fields
    }

    %% Physical Foreign Keys
    careers ||--o{ students : "enrolls"
    students ||--o{ student_enrollment_history : "tracks_id_changes"
    academic_terms ||--o{ student_enrollment_history : "recorded_in"
    students ||--o{ scholarships : "receives"
    academic_terms ||--o{ scholarships : "valid_during"
    students ||--o{ student_debts : "owes"
    academic_terms ||--o{ student_debts : "accrued_in"

    users ||--o{ cashier_sessions : "opens"
    cashier_sessions ||--o{ receipts : "groups_shift"
    revenue_policies ||--o{ receipts : "consolidates"
    students ||--o{ receipts : "billed_to"

    receipts ||--|{ receipt_items : "itemizes"
    payment_concepts ||--o{ receipt_items : "classifies"
    receipts ||--o{ payment_transactions : "settled_by"

    %% Logical References & Active Triggers
    receipt_folios ||..o{ receipts : "logical_folio"
    users ||..o{ receipts : "logical_cashier_username"
    users ||..o{ revenue_policies : "logical_cashier_username"
    users ||..o{ payment_transactions : "logical_cashier_username"

    receipts ||..o{ audit_logs : "trg_audit_receipts"
    student_debts ||..o{ audit_logs : "trg_audit_student_debts"
    payment_concepts ||..o{ audit_logs : "trg_audit_payment_concepts"
    payment_transactions ||..o{ audit_logs : "trg_audit_payment_transactions"
```

---

## 3. Matriz de Relaciones e Integridad Referencial

### 3.1. Llaves Foráneas Físicas (`FOREIGN KEY`)

| Tabla Padre | Tabla Hija | Columna FK | Política `ON DELETE` | Propósito |
| :--- | :--- | :--- | :--- | :--- |
| `careers` | `students` | `career_id` | `SET NULL` | Conserva el expediente del alumno aunque se depreque o ajuste una carrera. |
| `students` | `student_enrollment_history` | `student_id` | `CASCADE` | Vincula matrículas anteriores al alumno actual. |
| `academic_terms` | `student_enrollment_history` | `term_id` | `RESTRICT` | Impide borrar ciclos escolares con historial de matrícula. |
| `students` | `scholarships` | `student_id` | `CASCADE` | Asocia becas vigentes o históricas por alumno. |
| `academic_terms` | `scholarships` | `term_id` | `RESTRICT` | Preserva el ciclo escolar en que se otorgó la beca. |
| `students` | `student_debts` | `student_id` | `RESTRICT` | Protege adeudos financieros contra borrado accidental de alumnos. |
| `academic_terms` | `student_debts` | `term_id` | `RESTRICT` | Garantiza trazabilidad del ciclo adeudado. |
| `users` | `cashier_sessions` | `cashier_username` | `RESTRICT` | Vincula cada apertura/cierre de caja al usuario responsable. |
| `students` | `receipts` | `student_id` | `RESTRICT` | Impide eliminar alumnos que ya tienen comprobantes fiscales emitidos. |
| `cashier_sessions` | `receipts` | `session_id` | `SET NULL` | Relaciona recibos con el corte de turno de ventanilla. |
| `revenue_policies` | `receipts` | `policy_id` | `SET NULL` | Agrupa recibos dentro de la póliza diaria de ingresos. |
| `receipts` | `receipt_items` | `receipt_id` | `CASCADE` | Elimina renglones solo si se elimina la cabecera del recibo. |
| `payment_concepts` | `receipt_items` | `concept_id` | `SET NULL` | Mantiene intacta la descripción histórica si el concepto se modifica. |
| `receipts` | `payment_transactions` | `receipt_id` | `CASCADE` | Respalda cada cobro con uno o varios movimientos de pago. |

### 3.2. Llaves Foráneas Lógicas y Desacoplamiento Multibase (`TecNM_LoginControl`)

Para cumplir con la arquitectura desacoplada especificada en el proyecto integrador:
1. **`students.student_id`** actúa como identificador institucional único (número de control) compartido entre Control Escolar, Becas y Caja sin acoplamiento físico a otra base de datos.
2. **`cashier_username`** en `receipts`, `revenue_policies` y `payment_transactions` (así como **`performed_by`** en `audit_logs`) se modela como **referencia lógica (`VARCHAR`) sin llave foránea física hacia `users`**. Esto permite operar con identidad federada desde **`TecNM_LoginControl`** y retirar en el futuro la tabla local `users` sin alterar las transacciones históricas.
3. **`receipts.folio_number`** (`VARCHAR(50)`) referencia de forma lógica el control de folios administrativos (`FOL-YYYY-MM-<num>` / `receipt_folios`), admitiendo flexibilidad para recibos previos y migrados.

---

## 4. Flujo de Capas: Tablas Físicas, Triggers y Vistas

```mermaid
flowchart LR
    subgraph App [".NET 10 / EF Core (TecNMDbContext)"]
        EF["Entidades C#"]
    end

    subgraph Bridge ["15 Vistas de Compatibilidad (1:1 Actualizables)"]
        VComp["carreras, alumnos, recibos, detalles_recibo, adeudos, conceptos_cobro, movimientos_pago..."]
    end

    subgraph Physical ["16 Tablas Físicas Canónicas en Inglés (cajadb)"]
        Core["receipts, receipt_items, payment_transactions, student_debts, payment_concepts, students..."]
        Audit["audit_logs"]
    end

    subgraph Triggers ["5 Triggers PL/pgSQL"]
        T1["trg_reverse_debt_cancellation"]
        T2["4 Triggers de Auditoría (fn_audit_trail_logger)"]
    end

    subgraph Reports ["6 Vistas Analíticas (Lectura / Futura Réplica)"]
        VAn["vw_daily_cash_cut, vw_receipt_details_report, vw_student_debts, vw_bank_deposits_reconciliation, vw_revenue_policies_summary, vw_student_financial_kardex"]
    end

    EF -->|"CRUD Transparente"| VComp
    VComp -->|"Pass-through SQL"| Core
    Core -->|"AFTER UPDATE status"| T1
    T1 -->|"Restaura adeudo"| Core
    Core -->|"INSERT / UPDATE / DELETE"| T2
    T2 -->|"JSONB old/new + IP + changed_fields"| Audit
    Core -->|"JOINs & Agregaciones"| VAn
```
