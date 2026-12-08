using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Cashier;

[ApiController]
[Route("api/caja")]
public sealed class CajaController(CajaService cajaService) : ControllerBase
{
    // =========================================================================
    // 1. Students and Academic Records -> Decoupled to AlumnosController
    // 2. Debts and Scholarships -> Decoupled to AdeudosController
    // =========================================================================

    // =========================================================================
    // 3. Employees and Cashiers -> Decoupled to TecNM.Api.Modules.Employees.EmpleadosController
    // =========================================================================

    // =========================================================================
    // 4. Academic Catalogs (Degree Programs -> AlumnosController, Periods, and Concepts)
    // =========================================================================

    // Academic Periods -> Decoupled to TecNM.Api.Modules.AcademicPeriods.PeriodosController (/api/caja/periodos)

    // Billing Concepts -> Decoupled to TecNM.Api.Modules.BillingConcepts.ConceptoCobroController (/api/caja/conceptos)

    // =========================================================================
    // 5. Bank Reference Analysis and Breakdown (5+5) -> Decoupled to TecNM.Api.Modules.Deposits.DepositosController (/api/caja/referencias/desglosar)
    // =========================================================================

    // =========================================================================
    // 7. Daily Closing, Ledgers, and Reports (For Frontend Modals)
    // =========================================================================

    [HttpGet("corte")]
    public async Task<ActionResult<CorteCajaResponse>> GetCorteDiario(
        [FromQuery] DateOnly? fecha,
        CancellationToken cancellationToken)
    {
        var corte = await cajaService.GetCorteDiarioAsync(fecha, null, cancellationToken);
        return Ok(corte);
    }

    [HttpGet("cierre/actual")]
    public async Task<ActionResult<CierreCajaResponseDTO>> GetCierreActual(CancellationToken cancellationToken)
    {
        var (usuario, nombre) = ResolveCurrentUser();
        var cierre = await cajaService.GetCierreActualAsync(usuario, nombre, cancellationToken);
        return Ok(cierre);
    }

    [HttpPost("cierre")]
    public async Task<ActionResult<CierreCajaResponseDTO>> RealizarCierreCaja(
        [FromBody] RealizarCierreCajaRequest? request,
        CancellationToken cancellationToken)
    {
        var (usuario, nombre) = ResolveCurrentUser();
        var cierre = await cajaService.RealizarCierreCajaAsync(usuario, nombre, request, cancellationToken);
        return Ok(cierre);
    }

    [HttpPost("cierre/cerrar-sesion")]
    public async Task<IActionResult> CerrarSesionCaja(CancellationToken cancellationToken)
    {
        var (usuario, nombre) = ResolveCurrentUser();
        await cajaService.CerrarSesionActivaPorLogoutAsync(usuario, nombre, cancellationToken);
        return NoContent();
    }

    private (string Usuario, string Nombre) ResolveCurrentUser()
    {
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("username")
            ?? User.Identity?.Name
            ?? "cajero";
        var nombre = User.FindFirstValue("name")
            ?? User.FindFirstValue(ClaimTypes.GivenName)
            ?? User.Identity?.Name
            ?? usuario;
        return (usuario, nombre);
    }

    // =========================================================================
    // 7. Ledgers and Detailed Accounting -> Decoupled to PolizasController
    // =========================================================================

    [HttpGet("reportes/ingresos")]
    public async Task<ActionResult<ReporteIngresoResumenDTO>> GetReporteIngresos(
        [FromQuery] string? fecha,
        CancellationToken cancellationToken)
    {
        var reporte = await cajaService.GetReporteIngresosAsync(fecha, cancellationToken);
        return Ok(reporte);
    }

    [HttpGet("reportes/verano")]
    public async Task<ActionResult<ReporteVeranoResumenDTO>> GetReporteVerano(
        [FromQuery] string? inicio,
        [FromQuery] string? fin,
        [FromQuery] string? concepto,
        CancellationToken cancellationToken)
    {
        var reporte = await cajaService.GetReporteVeranoAsync(inicio, fin, concepto, cancellationToken);
        return Ok(reporte);
    }
}
