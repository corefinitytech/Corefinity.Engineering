namespace Corefinity.Domain.EngineeringEntities;

/// <summary>The data type of an attribute value. Each kind is stored in its own typed column.</summary>
public enum AttributeValueKind
{
    Text = 1,
    Number = 2,
    Boolean = 3,
}
