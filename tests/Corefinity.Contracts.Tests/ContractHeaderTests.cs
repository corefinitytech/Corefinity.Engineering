using System.Text.Json;

using Corefinity.Contracts.Common;

namespace Corefinity.Contracts.Tests;

public class ContractHeaderTests
{
    private const string ContractType = "corefinity.test-package";
    private static readonly ContractSchemaVersion Supported = new(1, 0);

    private static ContractHeader ValidHeader() => new(
        ContractType,
        new ContractSchemaVersion(1, 0),
        Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"),
        Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7"),
        new DateTimeOffset(2026, 12, 15, 14, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Validate_ValidHeader_IsValid()
    {
        Assert.True(ContractHeaderValidator.Validate(ValidHeader(), ContractType, Supported).IsValid);
    }

    [Fact]
    public void Validate_NullHeader_ReportsMissing()
    {
        var result = ContractHeaderValidator.Validate(null, ContractType, Supported);

        var error = Assert.Single(result.Errors);
        Assert.Equal(ContractErrorCodes.Missing, error.Code);
    }

    [Fact]
    public void Validate_WrongContractType_IsRejected()
    {
        var header = ValidHeader() with { ContractType = "corefinity.other" };

        var error = Assert.Single(ContractHeaderValidator.Validate(header, ContractType, Supported).Errors);
        Assert.Equal(ContractErrorCodes.UnexpectedContractType, error.Code);
    }

    [Theory]
    [InlineData("Corefinity.Test")]
    [InlineData("corefinity test")]
    [InlineData("corefinity..test")]
    public void Validate_MalformedContractType_IsRejected(string contractType)
    {
        var header = ValidHeader() with { ContractType = contractType };

        var error = Assert.Single(ContractHeaderValidator.Validate(header, ContractType, Supported).Errors);
        Assert.Equal(ContractErrorCodes.InvalidFormat, error.Code);
    }

    [Fact]
    public void Validate_NewerMinorVersion_IsRejected()
    {
        var header = ValidHeader() with { SchemaVersion = new ContractSchemaVersion(1, 1) };

        var error = Assert.Single(ContractHeaderValidator.Validate(header, ContractType, Supported).Errors);
        Assert.Equal(ContractErrorCodes.UnsupportedSchemaVersion, error.Code);
    }

    [Fact]
    public void Validate_EmptyIdsAndNonUtcTimestamp_ReportsEachProblem()
    {
        var header = ValidHeader() with
        {
            PackageId = Guid.Empty,
            ProjectId = Guid.Empty,
            CreatedAtUtc = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.FromHours(3)),
        };

        var paths = ContractHeaderValidator.Validate(header, ContractType, Supported).Errors.Select(e => e.Path).ToArray();

        Assert.Equal(["header.packageId", "header.projectId", "header.createdAtUtc"], paths);
    }

    [Fact]
    public void Json_RoundTrip_PreservesHeader()
    {
        var header = ValidHeader();

        var json = JsonSerializer.Serialize(header, ContractJson.Options);
        var restored = JsonSerializer.Deserialize<ContractHeader>(json, ContractJson.Options);

        Assert.Equal(header, restored);
        Assert.Contains("\"schemaVersion\": \"1.0\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_UnknownMember_IsRejected()
    {
        var json = JsonSerializer.Serialize(ValidHeader(), ContractJson.Options).Replace(
            "\"contractType\"", "\"unexpected\": 1, \"contractType\"", StringComparison.Ordinal);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContractHeader>(json, ContractJson.Options));
    }

    [Fact]
    public void Json_MissingRequiredMember_IsRejected()
    {
        const string json = """{ "contractType": "corefinity.test-package", "schemaVersion": "1.0" }""";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContractHeader>(json, ContractJson.Options));
    }

    [Fact]
    public void Json_NullForNonNullableMember_IsRejected()
    {
        var json = JsonSerializer.Serialize(ValidHeader(), ContractJson.Options).Replace(
            "\"contractType\": \"corefinity.test-package\"", "\"contractType\": null", StringComparison.Ordinal);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContractHeader>(json, ContractJson.Options));
    }

    [Fact]
    public void Options_AreReadOnly()
    {
        Assert.True(ContractJson.Options.IsReadOnly);
    }
}
