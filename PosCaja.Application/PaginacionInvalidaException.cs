namespace PosCaja.Application;

/// <summary>Error de validación de aplicación que la capa HTTP convierte en ProblemDetails con estado 400.</summary>
public sealed class PaginacionInvalidaException(string mensaje) : Exception(mensaje);
