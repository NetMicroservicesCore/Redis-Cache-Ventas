using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using PosCaja.Application;

namespace PosCaja.Infrastructure.Redis
{
    /// <summary>Compone el cliente Redis y el decorador sin introducir Redis en Application.</summary>
    public static class DependencyInjection
    {
        /// <summary>Registra opciones con validación al arrancar y el proveedor IDistributedCache de StackExchangeRedis.</summary>
        /// <remarks>Registrar el proveedor no abre la conexión: se utiliza al ejecutar operaciones de caché.</remarks>
        public static IServiceCollection AddPosCajaRedis(this IServiceCollection services, Action<RedisCacheSettings> configure)
        {
            ArgumentNullException.ThrowIfNull(configure);
            services
            .AddOptions<RedisCacheSettings>()
            .Configure(configure)
            .ValidateOnStart();

            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<
                    IValidateOptions<RedisCacheSettings>,
                    RedisCacheSettingsValidator>());

            services.AddStackExchangeRedisCache(_ => { });

            services
                .AddOptions<RedisCacheOptions>()
                .Configure<IOptions<RedisCacheSettings>>(
                    (redisOptions, settingsAccessor) =>
                    {
                        var settings = settingsAccessor.Value;

                        redisOptions.ConfigurationOptions =
                            settings.BuildConfigurationOptions();
                    });

            return services;
        }

        /// <summary>
        /// Reemplaza IVentaRepository por un decorador por solicitud, o devuelve SQL si Redis está deshabilitado.
        /// </summary>
        /// <param name="services">Contenedor donde ya se registró SQL y la configuración Redis.</param>
        /// <param name="innerFactory">Resuelve SQL por su clave sql; no debe resolver IVentaRepository sin clave.</param>
        /// <returns>El contenedor para continuar la composición.</returns>
        public static IServiceCollection AddCachedVentaRepository(this IServiceCollection services,Func<IServiceProvider,
            IVentaRepository> innerFactory)
        {
            // La fábrica explícita evita una dependencia circular al construir el decorador.
            ArgumentNullException.ThrowIfNull(innerFactory);
            //registramos el repositorio de cache, para que pueda ser utilizado en el repositorio de ventas.
            services.TryAddSingleton<RedisJsonCache>();
            services.Replace(ServiceDescriptor.Scoped<IVentaRepository>(provider =>{
                    var options = provider
                        .GetRequiredService<IOptions<RedisCacheSettings>>();
                    var settings = options.Value;
                    var inner = innerFactory(provider);
                //obtenemos la configuracion de cache, si no esta habilitada, regresamos el repositorio interno.
                if (!settings.Enabled)
                    {
                        return inner;
                    }
                //obtenemos el cache y el logger, para poder crear el repositorio de cache.
                var cache = provider.GetRequiredService<RedisJsonCache>();
                    var logger = provider.GetRequiredService<ILogger<CachedVentaRepository>>();
                    return new CachedVentaRepository(inner,cache,options,logger);
                }));

            return services;
        }


    }
}
