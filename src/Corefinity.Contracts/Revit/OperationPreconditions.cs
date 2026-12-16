namespace Corefinity.Contracts.Revit;

/// <summary>What the add-in observed about an operation's target, read on the Revit API thread just before execution.</summary>
public sealed record ObservedTarget(
    bool ElementExists,
    string? Mark,
    bool ParameterExists,
    int ParameterCount,
    ParameterStorage Storage,
    bool IsReadOnly,
    bool IsBuiltIn,
    string? Value,
    bool EditableByCurrentUser = true);

/// <summary>
/// The precondition rules of master specification §12, kept free of the Revit API so they are unit-tested and
/// identical wherever they run. The add-in gathers an <see cref="ObservedTarget"/>; this decides.
/// </summary>
public static class OperationPreconditions
{
    public const int MaxValueLength = 1000;

    /// <summary>Returns null when the operation may run, otherwise the outcome (Blocked or Stale) and the reason.</summary>
    public static (OperationOutcome Outcome, string Reason)? Check(ParameterOperation operation, ObservedTarget target)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(target);

        if (!target.ElementExists)
        {
            return (OperationOutcome.Blocked, $"Element {operation.ElementUniqueId} no longer exists in the model.");
        }

        if (operation.ExpectedMark is not null && !string.Equals(Normalize(target.Mark), Normalize(operation.ExpectedMark), StringComparison.Ordinal))
        {
            return (OperationOutcome.Blocked, $"Element identity changed: Mark is '{target.Mark}', expected '{operation.ExpectedMark}'.");
        }

        if (!target.EditableByCurrentUser)
        {
            return (OperationOutcome.Blocked, "The element is borrowed by another user in this workshared model.");
        }

        if (!target.ParameterExists)
        {
            return (OperationOutcome.Blocked, $"Parameter '{operation.ParameterName}' does not exist on the element.");
        }

        if (target.ParameterCount > 1)
        {
            return (OperationOutcome.Blocked, $"More than one parameter is named '{operation.ParameterName}'; the target is ambiguous.");
        }

        if (target.IsBuiltIn)
        {
            return (OperationOutcome.Blocked, $"'{operation.ParameterName}' is a built-in parameter; only project or shared parameters may be changed.");
        }

        if (target.Storage != ParameterStorage.Text)
        {
            return (OperationOutcome.Blocked, $"'{operation.ParameterName}' is not a text parameter.");
        }

        if (target.IsReadOnly)
        {
            return (OperationOutcome.Blocked, $"'{operation.ParameterName}' is read-only.");
        }

        if (operation.NewValue.Length > MaxValueLength)
        {
            return (OperationOutcome.Blocked, $"The new value is longer than {MaxValueLength} characters.");
        }

        if (!string.Equals(Empty(target.Value), Empty(operation.ExpectedValue), StringComparison.Ordinal))
        {
            return (OperationOutcome.Stale, $"'{operation.ParameterName}' is now '{target.Value}', but '{operation.ExpectedValue}' was expected. The model changed after the operation was prepared.");
        }

        return null;
    }

    /// <summary>Revit returns null or "" for an empty text parameter; both mean empty.</summary>
    public static string Empty(string? value) => value ?? string.Empty;

    private static string Normalize(string? mark) => (mark ?? string.Empty).Trim().ToUpperInvariant();
}
