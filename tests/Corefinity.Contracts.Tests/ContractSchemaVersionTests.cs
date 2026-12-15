using System.Text.Json;

using Corefinity.Contracts.Common;

namespace Corefinity.Contracts.Tests;

public class ContractSchemaVersionTests
{
    [Theory]
    [InlineData("1.0", 1, 0)]
    [InlineData("2.13", 2, 13)]
    public void Parse_ValidText_ReturnsVersion(string text, int major, int minor)
    {
        var version = ContractSchemaVersion.Parse(text);

        Assert.Equal(new ContractSchemaVersion(major, minor), version);
        Assert.Equal(text, version.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1.0.0")]
    [InlineData("0.1")]
    [InlineData("01.0")]
    [InlineData("1.-1")]
    [InlineData(" 1.0")]
    [InlineData("v1.0")]
    public void TryParse_InvalidText_ReturnsFalse(string text)
    {
        Assert.False(ContractSchemaVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("1.0", "1.0", true)]
    [InlineData("1.0", "1.3", true)]
    [InlineData("1.4", "1.3", false)]
    [InlineData("2.0", "1.9", false)]
    [InlineData("1.0", "2.0", false)]
    public void IsReadableBy_FollowsMajorMinorRules(string payload, string supported, bool expected)
    {
        Assert.Equal(expected, ContractSchemaVersion.Parse(payload).IsReadableBy(ContractSchemaVersion.Parse(supported)));
    }

    [Fact]
    public void Json_RoundTripsAsString()
    {
        var json = JsonSerializer.Serialize(new ContractSchemaVersion(1, 2), ContractJson.Options);

        Assert.Equal("\"1.2\"", json);
        Assert.Equal(new ContractSchemaVersion(1, 2), JsonSerializer.Deserialize<ContractSchemaVersion>(json, ContractJson.Options));
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("\"1\"")]
    public void Json_RejectsNonStringOrMalformedValue(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContractSchemaVersion>(json, ContractJson.Options));
    }
}
