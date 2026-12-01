namespace PosCaja.Application;

/// <summary>Entrada de aplicación para consultas de solo lectura y validación de paginación.</summary>
public interface IVentaService
{
    /// <summary>Consulta una venta por clave compuesta; null representa ausencia, no un fallo de SQL.</summary>
    Task<VentaDto?> ObtenerPorIdAsync(Guid idVenta, int idPos, CancellationToken cancellationToken = default);
    /// <summary>Valida página desde 1, tamaño entre 1 y 100 y desplazamiento dentro de Int32.</summary>
    /// <exception cref="PaginacionInvalidaException">Algún parámetro excede los límites admitidos.</exception>
    Task<PaginaResultado<VentaDto>> ObtenerPaginaAsync(int pagina = 1, int tamanoPagina = 50, CancellationToken cancellationToken = default);
}
