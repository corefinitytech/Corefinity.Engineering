using Autodesk.Revit.DB;

using Corefinity.Contracts.Revit;
using Corefinity.Revit.Addin.Logging;
using Corefinity.Revit.Addin.ModelReading;

namespace Corefinity.Revit.Addin.Operations;

/// <summary>
/// Applies an approved operation package (master specification §12): check every precondition on the live model,
/// change nothing unless all pass, apply all changes in one transaction, check the outcome, then read every value back.
/// Runs on the Revit API thread only (from an ExternalEvent handler or an external command).
/// </summary>
internal static class OperationExecutor
{
    public const string TransactionName = "Corefinity: apply approved parameter changes";

    public static (PackageOutcome Outcome, string Message, IReadOnlyList<OperationResult> Results) Execute(Document document, OperationPackage package)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(package);

        if (document.IsReadOnly)
        {
            return Reject(package, OperationOutcome.Blocked, "The model is open read-only.");
        }

        if (document.IsModifiable)
        {
            // IsModifiable is true only while a transaction is already open (for example inside another command).
            return Reject(package, OperationOutcome.Blocked, "Another transaction is open in this model. Try again when Revit is idle.");
        }

        // 1. Preconditions, every operation, before any change.
        var checks = new List<(ParameterOperation Operation, Parameter? Parameter, string? Before, (OperationOutcome Outcome, string Reason)? Failure)>();
        foreach (var operation in package.Operations)
        {
            var element = document.GetElement(operation.ElementUniqueId);
            var parameters = element?.GetParameters(operation.ParameterName) ?? [];
            var parameter = parameters.Count == 1 ? parameters[0] : null;
            var observed = new ObservedTarget(
                element is not null,
                element?.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
                parameters.Count > 0,
                parameters.Count,
                parameter is null ? ParameterStorage.None : SnapshotReader.Map(parameter.StorageType),
                parameter?.IsReadOnly ?? false,
                parameter is not null && SnapshotReader.IsBuiltIn(parameter),
                parameter is null ? null : SnapshotReader.ReadValue(parameter),
                element is null || !document.IsWorkshared || WorksharingUtils.GetCheckoutStatus(document, element.Id) != CheckoutStatus.OwnedByOtherUser);
            checks.Add((operation, parameter, observed.Value, OperationPreconditions.Check(operation, observed)));
        }

        if (checks.Any(c => c.Failure is not null))
        {
            var results = checks.Select(c => c.Failure is { } failure
                    ? new OperationResult(c.Operation.OperationId, failure.Outcome, c.Before, c.Before, failure.Reason)
                    : new OperationResult(c.Operation.OperationId, OperationOutcome.NotAttempted, c.Before, c.Before, "Not attempted: another operation in the package failed its preconditions."))
                .ToList();
            return (PackageOutcome.Rejected, "Preconditions failed; the model was not changed.", results);
        }

        // 2. One transaction for the whole package.
        var failures = new FailureCollector();
        using (var transaction = new Transaction(document, TransactionName))
        {
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(failures);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);

            if (transaction.Start() != TransactionStatus.Started)
            {
                return Reject(package, OperationOutcome.Failed, "Revit did not start the transaction; the model was not changed.", PackageOutcome.Failed, checks.Select(c => c.Before).ToList());
            }

            foreach (var check in checks)
            {
                if (!check.Parameter!.Set(check.Operation.NewValue))
                {
                    transaction.RollBack();
                    return Reject(package, OperationOutcome.Failed,
                        $"Revit refused to set '{check.Operation.ParameterName}' on {check.Operation.ElementUniqueId}; the transaction was rolled back.",
                        PackageOutcome.Failed, checks.Select(c => c.Before).ToList());
                }
            }

            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                var detail = failures.Messages.Count > 0 ? " " + string.Join(" ", failures.Messages) : string.Empty;
                return Reject(package, OperationOutcome.Failed, $"The transaction ended as {status}; the model was not changed.{detail}",
                    PackageOutcome.Failed, checks.Select(c => c.Before).ToList());
            }
        }

        // 3. Read back. Success is what the model says, not what was sent.
        var readBack = new List<OperationResult>();
        foreach (var check in checks)
        {
            var element = document.GetElement(check.Operation.ElementUniqueId);
            var parameters = element?.GetParameters(check.Operation.ParameterName) ?? [];
            var after = parameters.Count == 1 ? SnapshotReader.ReadValue(parameters[0]) : null;
            readBack.Add(string.Equals(OperationPreconditions.Empty(after), check.Operation.NewValue, StringComparison.Ordinal)
                ? new OperationResult(check.Operation.OperationId, OperationOutcome.Completed, check.Before, after, "Applied and read back.")
                : new OperationResult(check.Operation.OperationId, OperationOutcome.Failed, check.Before, after, $"Read back '{after}' instead of '{check.Operation.NewValue}'."));
        }

        var warnings = failures.Messages.Count > 0 ? $" Revit warnings: {string.Join(" ", failures.Messages)}" : string.Empty;
        return readBack.All(r => r.Outcome == OperationOutcome.Completed)
            ? (PackageOutcome.Completed, $"Committed and verified {readBack.Count} change(s).{warnings}", readBack)
            : (PackageOutcome.PartiallyCompleted, $"Committed, but some values read back differently.{warnings}", readBack);
    }

    private static (PackageOutcome, string, IReadOnlyList<OperationResult>) Reject(
        OperationPackage package, OperationOutcome outcome, string message, PackageOutcome packageOutcome = PackageOutcome.Rejected, List<string?>? before = null)
    {
        AddinLog.Warning(message);
        return (packageOutcome, message,
            [.. package.Operations.Select((o, i) => new OperationResult(o.OperationId, outcome, before?[i], before?[i], message))]);
    }

    /// <summary>
    /// Records failure messages. Warnings are removed (and reported in the result) so no modal dialog appears during
    /// an external event; any error rolls the transaction back.
    /// </summary>
    internal sealed class FailureCollector : IFailuresPreprocessor
    {
        public List<string> Messages { get; } = [];

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            var hasError = false;
            foreach (var failure in failuresAccessor.GetFailureMessages())
            {
                Messages.Add(failure.GetDescriptionText());
                if (failure.GetSeverity() == FailureSeverity.Warning)
                {
                    failuresAccessor.DeleteWarning(failure);
                }
                else
                {
                    hasError = true;
                }
            }

            return hasError ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }
}
