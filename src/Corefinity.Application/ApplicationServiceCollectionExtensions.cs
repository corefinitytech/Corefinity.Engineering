using Corefinity.Application.Common.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Corefinity.Application;

/// <summary>Registers application-layer services. Infrastructure is registered separately by the host.</summary>
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddCorefinityApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IApplicationEnvironmentService, ApplicationEnvironmentService>();
        return services;
    }
}
