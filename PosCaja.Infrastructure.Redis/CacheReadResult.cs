namespace PosCaja.Infrastructure.Redis
{
    /// <summary>Resultado de deserialización; Found=false permite recurrir a SQL sin confundirlo con una venta inexistente.</summary>
    public sealed record CacheReadResult<T>(bool Found,T? Value) where T : class;
}
