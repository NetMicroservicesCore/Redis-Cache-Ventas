using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PosCaja.Application;

namespace PosCaja.Infrastructure.SqlServer;

/// <summary>Registra las dependencias SQL sin acoplar infraestructura a la configuración del host.</summary>
public static class DependencyInjection
{
    /// <summary>Registra opciones validadas al arrancar, DbContext y repositorio SQL por solicitud.</summary>
    /// <remarks>La clave de servicio sql permite decorar IVentaRepository sin resolverlo recursivamente.</remarks>
    public static IServiceCollection AddPosCajaSqlServer(this IServiceCollection services, Action<SqlServerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<SqlServerOptions>().Configure(configure).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SqlServerOptions>, SqlServerOptionsValidator>());
        services.AddDbContext<PosCajaDbContext>((provider, options) =>
            options.UseSqlServer(provider.GetRequiredService<IOptions<SqlServerOptions>>().Value.BuildConnectionString()));
        // Register the VentaRepository with a key for keyed service resolution
        services.AddKeyedScoped<IVentaRepository, VentaRepository>("sql");

        services.AddScoped<IVentaRepository>(provider =>
            provider.GetRequiredKeyedService<IVentaRepository>("sql"));
        return services;
    }
}
