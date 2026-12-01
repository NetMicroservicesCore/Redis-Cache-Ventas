namespace PosCaja.Application;

/// <summary>Página de resultados; Items puede estar vacío y TotalRegistros cuenta toda la consulta.</summary>
/// <remarks>El total usa long. En SQL, conteo y página se obtienen mediante consultas separadas.</remarks>
public sealed record PaginaResultado<T>(IReadOnlyList<T> Items, int Pagina, int TamanoPagina, long TotalRegistros);
