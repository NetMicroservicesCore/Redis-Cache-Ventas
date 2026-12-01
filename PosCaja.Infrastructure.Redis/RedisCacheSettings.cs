using Microsoft.Extensions.Options;
using StackExchange.Redis;
namespace PosCaja.Infrastructure.Redis
{
    /// <summary>Opciones Redis enlazadas por el host; caché deshabilitada por defecto y TTL absoluto en segundos.</summary>
    /// <remarks>Con Enabled=false no debe resolverse el transporte Redis. No registrar User/Password.</remarks>
    public sealed class RedisCacheSettings
    {
        public const string SectionName = "Redis";

        public bool Enabled { get; set; } = false;

        public string Host { get; set; } = string.Empty;

        public int Port { get; set; } = 6379;

        public int Database { get; set; } = 0;

        public string? User { get; set; }

        public string? Password { get; set; }

        public bool Ssl { get; set; } = true;

        public string? SslHost { get; set; }

        public string KeyPrefix { get; set; } = string.Empty;

        public int TtlSeconds { get; set; } = 60;

        public int ConnectTimeoutMilliseconds { get; set; } = 1000;

        public int AsyncTimeoutMilliseconds { get; set; } = 1000;

        /// <summary>Valida y construye opciones del cliente sin abrir la conexión.</summary>
        /// <remarks>FailFast evita acumular comandos desconectados; no garantiza un tiempo total máximo para el endpoint.</remarks>
        public ConfigurationOptions BuildConfigurationOptions()
        {
            if (!Enabled)
            {
                throw new InvalidOperationException(
                    "Redis está desactivado; no se debe construir su conexión.");
            }
            var validator = new RedisCacheSettingsValidator();
            var validation = validator.Validate(Options.DefaultName,this);

            if (validation.Failed)
            {
                throw new OptionsValidationException(
                    Options.DefaultName,
                    typeof(RedisCacheSettings),
                    validation.Failures);
            }

            var configuration = new ConfigurationOptions
            {
                DefaultDatabase = Database,
                Ssl = Ssl,
                ConnectTimeout = ConnectTimeoutMilliseconds,
                AsyncTimeout = AsyncTimeoutMilliseconds,
                ConnectRetry = 0,
                AbortOnConnectFail = false,
                BacklogPolicy = BacklogPolicy.FailFast
            };
            configuration.EndPoints.Add(Host, Port);
            if (!string.IsNullOrEmpty(User))
            {
                configuration.User = User;
            }

            if (!string.IsNullOrEmpty(Password))
            {
                configuration.Password = Password;
            }

            if (!string.IsNullOrWhiteSpace(SslHost))
            {
                configuration.SslHost = SslHost;
            }

            return configuration;

        }

    }
}
