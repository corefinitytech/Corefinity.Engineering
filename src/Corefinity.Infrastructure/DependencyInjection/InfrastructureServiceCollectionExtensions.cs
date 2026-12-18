using Corefinity.Application.Common.Abstractions;
using Corefinity.Infrastructure.Contracts;
using Corefinity.Infrastructure.FileStorage;
using Corefinity.Infrastructure.Identity;
using Corefinity.Infrastructure.Integrations;
using Corefinity.Infrastructure.Persistence;
using Corefinity.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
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

        services.AddOptions<PersistenceOptions>().Bind(configuration.GetSection(PersistenceOptions.SectionName));
        services.AddDbContext<CorefinityDbContext>((provider, options) =>
        {
            var connectionString = SqliteConnectionStrings.Resolve(
                provider.GetRequiredService<IOptions<PersistenceOptions>>().Value,
                provider.GetRequiredService<ILocalDataLocation>());
            options.UseSqlite(connectionString);
        });
        services.TryAddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.TryAddScoped<IUnitOfWork, UnitOfWork>();
        services.TryAddScoped<IProjectRepository, ProjectRepository>();
        services.TryAddScoped<IDocumentRepository, DocumentRepository>();
        services.TryAddScoped<IAuditLog, AuditLog>();
        services.TryAddScoped<ISourceReferenceRepository, SourceReferenceRepository>();
        services.TryAddScoped<IContractImportRepository, ContractImportRepository>();
        services.TryAddScoped<IObservationRepository, ObservationRepository>();
        services.TryAddScoped<IInterpretationRepository, InterpretationRepository>();
        services.TryAddScoped<IConflictRepository, ConflictRepository>();
        services.TryAddScoped<IEngineeringEntityRepository, EngineeringEntityRepository>();
        services.TryAddScoped<IRevitModelRepository, RevitModelRepository>();
        services.TryAddScoped<IModelSnapshotRepository, ModelSnapshotRepository>();
        services.TryAddScoped<IModelReferenceRepository, ModelReferenceRepository>();
        services.TryAddScoped<IParameterMappingRepository, ParameterMappingRepository>();
        services.TryAddScoped<IReviewMarkRepository, ReviewMarkRepository>();
        services.TryAddScoped<IBuildRuleRepository, BuildRuleRepository>();
        services.TryAddScoped<IBuildPlanRepository, BuildPlanRepository>();
        services.TryAddScoped<IModelCatalogRepository, ModelCatalogRepository>();
        services.TryAddScoped<IDesignBasisRepository, DesignBasisRepository>();
        services.TryAddScoped<IModelOperationRepository, ModelOperationRepository>();
        services.TryAddScoped<IExecutionRecordRepository, ExecutionRecordRepository>();

        services.AddOptions<RevitExchangeOptions>().Bind(configuration.GetSection(RevitExchangeOptions.SectionName));
        services.TryAddSingleton<IRevitExchange, RevitExchangeFolderClient>();

        services.TryAddSingleton<IDocumentFileStore, LocalDocumentFileStore>();
        services.TryAddSingleton<ICurrentUser, WindowsCurrentUser>();
        services.TryAddSingleton<IJsonSchemaValidator, JsonSchemaValidator>();

        return services;
    }
}
