using Corefinity.Application.Common.Diagnostics;
using Corefinity.Application.Documents;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Extraction;
using Corefinity.Application.HvacBuild;
using Corefinity.Application.Integrations;
using Corefinity.Application.Operations;
using Corefinity.Application.Projects;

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

        // Use cases hold a unit of work: resolve them in a scope per user action.
        services.TryAddScoped<IProjectService, ProjectService>();
        services.TryAddScoped<IDocumentService, DocumentService>();
        services.TryAddScoped<IExtractionService, ExtractionService>();
        services.TryAddScoped<IObservationPackageService, ObservationPackageService>();
        services.TryAddScoped<InterpretationViewBuilder>();
        services.TryAddScoped<IReviewService, ReviewService>();
        services.TryAddScoped<IChangeReviewService, ChangeReviewService>();
        services.TryAddScoped<IRevitIntegrationService, RevitIntegrationService>();
        services.TryAddScoped<IOperationService, OperationService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRevitResponseHandler, ExecutionResultHandler>());
        services.TryAddScoped<IHvacBuilderService, HvacBuilderService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRevitResponseHandler, BuildResultHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRevitResponseHandler, ModelCatalogHandler>());
        return services;
    }
}
