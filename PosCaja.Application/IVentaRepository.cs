namespace PosCaja.Application;

/// <summary>Consultas de ventas independientes del almacenamiento; no expone IQueryable.</summary>
public interface IVentaRepository
{
    /// <summary>Busca por ambos componentes de la clave; devuelve null cuando no existe.</summary>
    Task<VentaDto?> ObtenerPorIdAsync(Guid idVenta, int idPos, CancellationToken cancellationToken = default);
    /// <summary>Devuelve una página ordenada por IdVenta e IdPos y el conteo total.</summary>
    /// <remarks>El servicio valida los límites antes de invocar el repositorio. Propagar la cancelación.</remarks>
    Task<PaginaResultado<VentaDto>> ObtenerPaginaAsync(int pagina = 1, int tamanoPagina = 50, CancellationToken cancellationToken = default);
}
