using Corefinity.Application.Common.Abstractions;
using Corefinity.Infrastructure.FileStorage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.DependencyInjection;

/// <summary>Registers infrastructure implementations of application abstractions.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddCorefinityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<LocalStorageOptions>()
            .Bind(configuration.GetSection(LocalStorageOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<LocalStorageOptions>, LocalStorageOptionsValidator>());

        services.TryAddSingleton<ILocalDataLocation, LocalDataLocation>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
