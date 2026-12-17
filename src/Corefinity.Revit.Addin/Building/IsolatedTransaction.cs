using Autodesk.Revit.DB;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Runs one connection in its own transaction (inside the build's transaction group). Revit reports some connection
/// errors only when a transaction ends, so a connection it rejects is rolled back alone and the rest of the build stays.
/// API thread only, outside a transaction.
/// </summary>
internal static class IsolatedTransaction
{
    /// <summary>Runs <paramref name="body"/>; returns null when committed, otherwise the reason it was rolled back.</summary>
    public static string? Run(Document document, string name, Action body)
    {
        var failures = new Operations.OperationExecutor.FailureCollector();
        using var transaction = new Transaction(document, name);
        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(failures);
        options.SetClearAfterRollback(true);
        transaction.SetFailureHandlingOptions(options);
        if (transaction.Start() != TransactionStatus.Started)
        {
            return "Revit did not start the transaction";
        }

        try
        {
            body();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            transaction.RollBack();
            return ex.Message;
        }
        catch (InvalidOperationException ex)
        {
            transaction.RollBack();
            return ex.Message;
        }

        return transaction.Commit() == TransactionStatus.Committed
            ? null
            : failures.Messages.Count > 0 ? string.Join(" ", failures.Messages.Distinct(StringComparer.Ordinal).Take(2)) : "Revit rolled it back";
    }
}
