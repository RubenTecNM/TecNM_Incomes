namespace TecNM.Api.Core.Entities;

public sealed class SesionCaja
{
    public Guid SessionId { get; set; } = Guid.NewGuid();
    public required string CashierUsername { get; set; }
    public required string CashierName { get; set; }
    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;
    public decimal InitialCash { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public decimal SystemTotal { get; set; }
    public decimal? CountedTotal { get; set; }
    public decimal? Difference { get; set; }
    public string Status { get; set; } = "OPEN";
    public string? Notes { get; set; }
}
