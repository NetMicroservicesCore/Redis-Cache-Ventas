using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace PosCaja.Infrastructure.Redis
{
    /// <summary>Adapta IDistributedCache a objetos JSON UTF-8; degrada fallos esperados de Redis a ausencia o escritura omitida.</summary>
    /// <remarks>Propaga cancelaciones y errores no contemplados. No registra contenido, credenciales ni excepciones completas.</remarks>
    public sealed class RedisJsonCache
    {
        private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

        private readonly IDistributedCache cache;
        private readonly ILogger<RedisJsonCache> logger;

        public RedisJsonCache(IDistributedCache cache,ILogger<RedisJsonCache> logger)
        {
            this.cache = cache;
            this.logger = logger;
        }

        /// <summary>Devuelve Found=false si no hay bytes, el JSON es inválido/null o Redis falla.</summary>
        /// <remarks>Found=true indica deserialización; el repositorio verifica la identidad y los metadatos del resultado.</remarks>
        public async Task<CacheReadResult<T>> TryGetAsync<T>(string key,CancellationToken cancellationToken = default)where T : class
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            cancellationToken.ThrowIfCancellationRequested();
            byte[]? bytes;
            try
            {
                bytes = await cache.GetAsync(key, cancellationToken);
            }
            catch (Exception exception) when (exception is RedisException or RedisTimeoutException)
            {
                cancellationToken.ThrowIfCancellationRequested();

                logger.LogWarning(
                    "Falló la lectura de caché para {DataType}. Tipo: {ErrorType}.",
                    typeof(T).Name,
                    exception.GetType().Name);

                return new CacheReadResult<T>(false, null);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes is null)
            {
                logger.LogDebug(
                    "Entrada de caché ausente para {DataType}.",
                    typeof(T).Name);

                return new CacheReadResult<T>(false, null);
            }
            T? value;
            try
            {
                value = JsonSerializer.Deserialize<T>(
                    bytes,
                    JsonOptions);
            }
            catch (JsonException)
            {
                logger.LogWarning(
                    "JSON inválido en caché para {DataType}.",
                    typeof(T).Name);

                return new CacheReadResult<T>(false, null);
            }
            if (value is null)
            {
                logger.LogWarning(
                    "La entrada de caché contiene null para {DataType}.",
                    typeof(T).Name);

                return new CacheReadResult<T>(false, null);
            }
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogDebug(
                "Lectura de caché satisfactoria para {DataType}.",
                typeof(T).Name);

            return new CacheReadResult<T>(true, value);
        }


        /// <summary>Serializa y trata de guardar con expiración absoluta positiva, sin renovación por lectura.</summary>
        /// <remarks>Completar no garantiza persistencia: errores Redis y JsonException se registran y se omiten.</remarks>
        public async Task TrySetAsync<T>(string key,T value,TimeSpan timeToLive, CancellationToken cancellationToken = default) where T : class
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            ArgumentNullException.ThrowIfNull(value);

            if (timeToLive <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeToLive),"La duración de la caché debe ser mayor que cero.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes;
            try
            {
                bytes = JsonSerializer.SerializeToUtf8Bytes(value,JsonOptions);
            }
            catch (JsonException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.LogWarning("No fue posible serializar el resultado para {DataType}.",typeof(T).Name);
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var entryOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = timeToLive
            };
            try
            {
                //se guarda la entrada en caché con la clave y el valor serializado
                await cache.SetAsync(key,bytes,entryOptions,cancellationToken);
            }
            catch (Exception exception)when (exception is RedisException or RedisTimeoutException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.LogWarning("Falló la escritura de caché para {DataType}. Tipo: {ErrorType}.", typeof(T).Name,exception.GetType().Name);
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogDebug("Escritura de caché satisfactoria para {DataType}.",typeof(T).Name);
        }

    }
}
