using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Cashier;

/// <summary>
/// Legacy Cashier service retaining only daily summary and modal report queries
/// (all other domain workflows have been decoupled to dedicated modules).
/// </summary>
public sealed class CajaService(TecNMDbContext dbContext)
{
    public async Task<CorteCajaResponse> GetCorteDiarioAsync(
        DateOnly? fecha,
        string? cajeroUsuario,
        CancellationToken cancellationToken)
    {
        var filterDate = fecha ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var startOfDay = new DateTimeOffset(filterDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var endOfDay = new DateTimeOffset(filterDate.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        try
        {
            var query = dbContext.Recibos
                .Include(r => r.Movimientos)
                .Where(r => r.FechaOperacion >= startOfDay && r.FechaOperacion <= endOfDay);

            if (!string.IsNullOrWhiteSpace(cajeroUsuario))
            {
                query = query.Where(r => r.CajeroUsuario == cajeroUsuario);
            }

            var receipts = await query.ToListAsync(cancellationToken);

            var totalCash = receipts
                .Where(r => r.Estado != "CANCELADO" && r.MetodoPago == "EFECTIVO")
                .Sum(r => r.Total);

            var totalBank = receipts
                .Where(r => r.Estado != "CANCELADO" && r.MetodoPago != "EFECTIVO")
                .Sum(r => r.Total);

            return new CorteCajaResponse(
                filterDate,
                totalCash,
                totalBank,
                totalCash + totalBank,
                receipts.Count,
                receipts.Count(r => r.Estado == "CANCELADO"));
        }
        catch
        {
            return new CorteCajaResponse(filterDate, 0, 0, 0, 0, 0);
        }
    }

    public async Task<ReporteIngresoResumenDTO> GetReporteIngresosAsync(string? fechaStr, CancellationToken cancellationToken)
    {
        DateOnly date = DateOnly.FromDateTime(DateTime.UtcNow);
        if (!string.IsNullOrWhiteSpace(fechaStr) && DateOnly.TryParse(fechaStr, out var parsed))
        {
            date = parsed;
        }

        var startOfDay = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var endOfDay = new DateTimeOffset(date.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        try
        {
            var receipts = await dbContext.Recibos
                .Include(r => r.Detalles)
                .Where(r => r.FechaOperacion >= startOfDay && r.FechaOperacion <= endOfDay)
                .OrderBy(r => r.NumeroRecibo)
                .ToListAsync(cancellationToken);

            var rows = receipts.Select(r => new ReporteIngresoFilaDTO(
                r.FolioAdministrativo,
                r.Detalles.FirstOrDefault()?.Descripcion ?? "Pago de Servicios",
                r.AlumnoNombre,
                r.Total,
                r.Estado)).ToList();

            var grandTotal = rows.Where(f => f.Estatus != "CANCELADO").Sum(f => f.Total);
            return new ReporteIngresoResumenDTO(date.ToString("yyyy-MM-dd"), grandTotal, rows);
        }
        catch
        {
            return new ReporteIngresoResumenDTO(date.ToString("yyyy-MM-dd"), 0, []);
        }
    }

    public async Task<ReporteVeranoResumenDTO> GetReporteVeranoAsync(
        string? inicioStr,
        string? finStr,
        string? concepto,
        CancellationToken cancellationToken)
    {
        var conceptFilter = concepto?.Trim().ToLower() ?? "verano";

        try
        {
            var query = dbContext.DetallesRecibo
                .Include(d => d.Recibo)
                .Where(d => d.Recibo != null && (d.Descripcion.ToLower().Contains("verano") || d.Descripcion.ToLower().Contains(conceptFilter)));

            if (DateTimeOffset.TryParse(inicioStr, out var startDate))
            {
                query = query.Where(d => d.Recibo!.FechaOperacion >= startDate);
            }

            if (DateTimeOffset.TryParse(finStr, out var endDate))
            {
                query = query.Where(d => d.Recibo!.FechaOperacion <= endDate);
            }

            var lineItems = await query
                .OrderBy(d => d.Recibo!.NumeroRecibo)
                .ToListAsync(cancellationToken);

            var records = lineItems.Select(d => new ReporteVeranoItemDTO(
                d.Recibo!.FolioAdministrativo,
                d.Recibo!.AlumnoMatricula,
                d.Recibo!.AlumnoNombre,
                d.Descripcion,
                d.ImporteTotal,
                d.Recibo!.FechaOperacion.ToString("yyyy-MM-dd"))).ToList();

            var unitFee = lineItems.FirstOrDefault()?.CuotaUnitario ?? 1200.00m;
            var totalCollected = records.Sum(r => r.Cuota);

            return new ReporteVeranoResumenDTO(
                inicioStr ?? "",
                finStr ?? "",
                concepto ?? "Curso de Verano",
                unitFee,
                records.Count,
                totalCollected,
                records);
        }
        catch
        {
            return new ReporteVeranoResumenDTO(inicioStr ?? "", finStr ?? "", concepto ?? "Curso de Verano", 1200, 0, 0, []);
        }
    }

    public async Task<CierreCajaResponseDTO> GetCierreActualAsync(
        string? usuario,
        string? nombreCompleto,
        CancellationToken cancellationToken)
    {
        var userKey = string.IsNullOrWhiteSpace(usuario) ? "cajero" : usuario.Trim();
        var displayName = string.IsNullOrWhiteSpace(nombreCompleto) ? userKey : nombreCompleto.Trim();
        var session = await GetOrOpenSessionAsync(userKey, displayName, cancellationToken);
        return await BuildCierreDTOAsync(session, userKey, displayName, cancellationToken);
    }

    public async Task<CierreCajaResponseDTO> RealizarCierreCajaAsync(
        string? usuario,
        string? nombreCompleto,
        RealizarCierreCajaRequest? request,
        CancellationToken cancellationToken)
    {
        var userKey = string.IsNullOrWhiteSpace(usuario) ? "cajero" : usuario.Trim();
        var displayName = string.IsNullOrWhiteSpace(nombreCompleto) ? userKey : nombreCompleto.Trim();
        var session = await GetOrOpenSessionAsync(userKey, displayName, cancellationToken);
        var resumen = await BuildCierreDTOAsync(session, userKey, displayName, cancellationToken);

        var closedAt = DateTimeOffset.UtcNow;
        var counted = request?.MontoContado ?? resumen.TotalCorte;

        session.Status = "CLOSED";
        session.ClosedAt = closedAt;
        session.SystemTotal = resumen.TotalCorte;
        session.CountedTotal = counted;
        session.Difference = counted - resumen.TotalCorte;
        session.Notes = string.IsNullOrWhiteSpace(request?.Observaciones)
            ? $"[USER:{userKey}] Cierre de caja ({resumen.TotalRegistrados} pagados, {resumen.TotalCancelados} cancelados)"
            : $"[USER:{userKey}] {request.Observaciones.Trim()}";

        await dbContext.SaveChangesAsync(cancellationToken);

        await EnsureCierreTableAndInsertAsync(
            session.SessionId,
            userKey,
            displayName,
            closedAt,
            resumen,
            request?.Observaciones,
            cancellationToken);

        return resumen with
        {
            FechaCierre = closedAt,
            EstadoSesion = "CLOSED"
        };
    }

    private async Task EnsureCierreTableExistsAsync(CancellationToken cancellationToken)
    {
        const string createSql = """
            CREATE TABLE IF NOT EXISTS cierres_caja (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                session_id UUID,
                cajero_usuario VARCHAR(100) NOT NULL,
                cajero_nombre VARCHAR(160) NOT NULL,
                fecha_corte DATE NOT NULL,
                hora_corte TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
                total_recibos_registrados INT NOT NULL DEFAULT 0,
                total_recibos_cancelados INT NOT NULL DEFAULT 0,
                monto_efectivo NUMERIC(12, 4) NOT NULL DEFAULT 0.00,
                monto_banco NUMERIC(12, 4) NOT NULL DEFAULT 0.00,
                monto_total_corte NUMERIC(12, 4) NOT NULL DEFAULT 0.00,
                monto_cancelado NUMERIC(12, 4) NOT NULL DEFAULT 0.00,
                detalle_conceptos TEXT,
                recibos_incluidos TEXT,
                observaciones TEXT,
                created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
            );
            """;
        await dbContext.Database.ExecuteSqlRawAsync(createSql, cancellationToken);
    }

    private async Task EnsureCierreTableAndInsertAsync(
        Guid sessionId,
        string cajeroUsuario,
        string cajeroNombre,
        DateTimeOffset horaCorte,
        CierreCajaResponseDTO resumen,
        string? observaciones,
        CancellationToken cancellationToken)
    {
        await EnsureCierreTableExistsAsync(cancellationToken);

        var conceptosJson = JsonSerializer.Serialize(resumen.Conceptos);
        var recibosJson = JsonSerializer.Serialize(resumen.Recibos);
        var fechaCorte = DateOnly.FromDateTime(horaCorte.ToOffset(TimeSpan.FromHours(-6)).DateTime);
        var obs = string.IsNullOrWhiteSpace(observaciones) ? "Cierre de caja de turno" : observaciones.Trim();

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO cierres_caja (
                id, session_id, cajero_usuario, cajero_nombre, fecha_corte, hora_corte,
                total_recibos_registrados, total_recibos_cancelados,
                monto_efectivo, monto_banco, monto_total_corte, monto_cancelado,
                detalle_conceptos, recibos_incluidos, observaciones
            ) VALUES (
                {Guid.NewGuid()}, {sessionId}, {cajeroUsuario}, {cajeroNombre}, {fechaCorte}, {horaCorte},
                {resumen.TotalRegistrados}, {resumen.TotalCancelados},
                {resumen.MontoRegistradoEfectivo}, {resumen.MontoRegistradoBanco}, {resumen.TotalCorte}, {resumen.MontoCancelado},
                {conceptosJson}, {recibosJson}, {obs}
            );
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<CierreCajaHistorialItemDTO>> GetHistorialCierresAsync(
        int limit,
        string? cajeroUsuario,
        CancellationToken cancellationToken)
    {
        await EnsureCierreTableExistsAsync(cancellationToken);

        var safeLimit = Math.Clamp(limit, 1, 100);
        var filterUser = string.IsNullOrWhiteSpace(cajeroUsuario) ? null : cajeroUsuario.Trim().ToLowerInvariant();
        var items = new List<CierreCajaHistorialItemDTO>();
        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            if (filterUser is not null)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = "@cajero";
                p.Value = filterUser;
                cmd.Parameters.Add(p);
                cmd.CommandText = $"""
                    SELECT id, session_id, cajero_usuario, cajero_nombre, fecha_corte, hora_corte,
                           total_recibos_registrados, total_recibos_cancelados,
                           monto_efectivo, monto_banco, monto_total_corte, monto_cancelado, observaciones
                    FROM cierres_caja
                    WHERE LOWER(cajero_usuario) = @cajero
                    ORDER BY hora_corte DESC
                    LIMIT {safeLimit};
                    """;
            }
            else
            {
                cmd.CommandText = $"""
                    SELECT id, session_id, cajero_usuario, cajero_nombre, fecha_corte, hora_corte,
                           total_recibos_registrados, total_recibos_cancelados,
                           monto_efectivo, monto_banco, monto_total_corte, monto_cancelado, observaciones
                    FROM cierres_caja
                    ORDER BY hora_corte DESC
                    LIMIT {safeLimit};
                    """;
            }

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var rawFecha = reader.GetValue(4);
                var fechaCorte = rawFecha switch
                {
                    DateOnly d => d,
                    DateTime dt => DateOnly.FromDateTime(dt),
                    _ => DateOnly.FromDateTime(DateTime.UtcNow)
                };

                var rawHora = reader.GetValue(5);
                var horaCorte = rawHora switch
                {
                    DateTimeOffset dto => dto,
                    DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
                    _ => DateTimeOffset.UtcNow
                };

                items.Add(new CierreCajaHistorialItemDTO(
                    Id: reader.GetGuid(0),
                    SessionId: reader.IsDBNull(1) ? null : reader.GetGuid(1),
                    CajeroUsuario: reader.GetString(2),
                    CajeroNombre: reader.GetString(3),
                    FechaCorte: fechaCorte,
                    HoraCorte: horaCorte,
                    TotalRegistrados: reader.GetInt32(6),
                    TotalCancelados: reader.GetInt32(7),
                    MontoEfectivo: reader.GetDecimal(8),
                    MontoBanco: reader.GetDecimal(9),
                    TotalCorte: reader.GetDecimal(10),
                    MontoCancelado: reader.GetDecimal(11),
                    Observaciones: reader.IsDBNull(12) ? null : reader.GetString(12)));
            }
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }

        return items;
    }

    private async Task<SesionCaja> GetOrOpenSessionAsync(
        string userKey,
        string displayName,
        CancellationToken cancellationToken)
    {
        var userKeyLower = userKey.Trim().ToLowerInvariant();
        var displayNameLower = displayName.Trim().ToLowerInvariant();
        var marker = $"[USER:{userKey}]";
        var markerLower = $"[user:{userKeyLower}]";

        var existing = await dbContext.SesionesCaja
            .Where(s => s.Status == "OPEN" &&
                        ((s.Notes != null && s.Notes.ToLower().Contains(markerLower)) ||
                         ((s.Notes == null || !s.Notes.ToLower().Contains("[user:")) &&
                          (s.CashierUsername.ToLower() == userKeyLower ||
                           s.CashierName.ToLower() == displayNameLower))))
            .OrderByDescending(s => s.OpenedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var lastClosedAt = await dbContext.SesionesCaja
            .Where(s => s.Status == "CLOSED" &&
                        s.ClosedAt != null &&
                        ((s.Notes != null && s.Notes.ToLower().Contains(markerLower)) ||
                         ((s.Notes == null || !s.Notes.ToLower().Contains("[user:")) &&
                          (s.CashierUsername.ToLower() == userKeyLower ||
                           s.CashierName.ToLower() == displayNameLower))))
            .OrderByDescending(s => s.ClosedAt)
            .Select(s => s.ClosedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var openedAt = lastClosedAt.HasValue
            ? lastClosedAt.Value.AddMilliseconds(1)
            : DateTimeOffset.UtcNow;

        var fkUsername = await dbContext.Users
            .Where(u => u.Username.ToLower() == userKeyLower || u.Email.ToLower() == userKeyLower)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken)
            ?? await dbContext.Users
                .OrderBy(u => u.CreatedAt)
                .Select(u => u.Username)
                .FirstAsync(cancellationToken);

        var newSession = new SesionCaja
        {
            SessionId = Guid.NewGuid(),
            CashierUsername = fkUsername,
            CashierName = displayName,
            OpenedAt = openedAt,
            InitialCash = 0m,
            SystemTotal = 0m,
            Difference = 0m,
            Status = "OPEN",
            Notes = marker
        };

        dbContext.SesionesCaja.Add(newSession);
        await dbContext.SaveChangesAsync(cancellationToken);
        return newSession;
    }

    private async Task<CierreCajaResponseDTO> BuildCierreDTOAsync(
        SesionCaja session,
        string userKey,
        string displayName,
        CancellationToken cancellationToken)
    {
        var userKeyLower = userKey.Trim().ToLowerInvariant();
        var displayNameLower = displayName.Trim().ToLowerInvariant();

        var receipts = await dbContext.Recibos
            .AsNoTracking()
            .Include(r => r.Detalles)
            .Where(r => r.FechaOperacion >= session.OpenedAt &&
                        (r.CajeroUsuario.ToLower() == userKeyLower ||
                         r.CajeroNombre.ToLower() == displayNameLower))
            .OrderByDescending(r => r.NumeroRecibo)
            .ToListAsync(cancellationToken);

        var paidReceipts = receipts
            .Where(r => string.Equals(r.Estado, "REGISTRADO", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var cancelledReceipts = receipts
            .Where(r => string.Equals(r.Estado, "CANCELADO", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var previousReceiptsCount = receipts.Count(r =>
            string.Equals(r.Estado, "PREVIO", StringComparison.OrdinalIgnoreCase));

        var totalCash = paidReceipts
            .Where(r => string.Equals(r.MetodoPago, "EFECTIVO", StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.Total);

        var totalBank = paidReceipts
            .Where(r => !string.Equals(r.MetodoPago, "EFECTIVO", StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.Total);

        var totalCancelledAmount = cancelledReceipts.Sum(r => r.Total);

        var conceptos = paidReceipts
            .SelectMany(r => r.Detalles)
            .GroupBy(d => (d.Descripcion ?? "CONCEPTO").Trim().ToUpperInvariant())
            .Select(g => new CierreConceptoResumenDTO(
                Concepto: g.Key,
                Cantidad: g.Sum(d => d.Cantidad),
                TotalRecaudado: g.Sum(d => d.ImporteTotal)))
            .OrderByDescending(c => c.TotalRecaudado)
            .ThenBy(c => c.Concepto)
            .ToList();

        var items = receipts
            .Select(r => new CierreReciboItemDTO(
                Id: r.Id,
                NumeroRecibo: r.NumeroRecibo,
                FolioAdministrativo: r.FolioAdministrativo,
                FechaOperacion: r.FechaOperacion,
                AlumnoMatricula: r.AlumnoMatricula,
                AlumnoNombre: r.AlumnoNombre,
                MetodoPago: r.MetodoPago,
                Total: r.Total,
                Estado: r.Estado))
            .ToList();

        return new CierreCajaResponseDTO(
            SessionId: session.SessionId,
            CajeroUsuario: userKey,
            CajeroNombre: displayName,
            FechaApertura: session.OpenedAt,
            FechaCierre: session.ClosedAt,
            EstadoSesion: session.Status,
            TotalRegistrados: paidReceipts.Count,
            TotalCancelados: cancelledReceipts.Count,
            TotalPrevios: previousReceiptsCount,
            MontoRegistradoEfectivo: totalCash,
            MontoRegistradoBanco: totalBank,
            TotalCorte: totalCash + totalBank,
            MontoCancelado: totalCancelledAmount,
            Conceptos: conceptos,
            Recibos: items);
    }
}
