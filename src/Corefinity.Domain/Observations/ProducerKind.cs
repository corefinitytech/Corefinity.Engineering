namespace Corefinity.Domain.Observations;

/// <summary>Who or what produced a claim about a source. Never implies the claim is correct.</summary>
public enum ProducerKind
{
    /// <summary>An AI model, through a manually exchanged contract package.</summary>
    Ai = 1,

    /// <summary>A deterministic, configured rule.</summary>
    Rule = 2,

    /// <summary>A person typing the package by hand.</summary>
    Manual = 3,
}
