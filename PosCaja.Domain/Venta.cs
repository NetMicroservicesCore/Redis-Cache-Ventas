namespace PosCaja.Domain;

/// <summary>Entidad de dbo.venta, identificada por IdVenta e IdPos; no contiene dependencias de persistencia.</summary>
/// <remarks>Supervisor es opcional. Las precisiones SQL y nombres de columnas se definen en VentaConfiguration.</remarks>
public sealed class Venta
{
    public Guid IdVenta { get; init; }
    public int IdPos { get; init; }
    public required string Vendedor { get; init; }
    public long Folio { get; init; }
    public DateTime FechaVenta { get; init; }
    public decimal TotalVendido { get; init; }
    public decimal PagoEfectivo { get; init; }
    public decimal PagoCheque { get; init; }
    public decimal PagoVales { get; init; }
    public decimal PagoTc { get; init; }
    public string? Supervisor { get; init; }
    public bool Upload { get; init; }
    public short NumRegistros { get; init; }
}
