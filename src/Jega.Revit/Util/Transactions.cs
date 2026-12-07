using Autodesk.Revit.DB;

namespace Jega.Revit;

// Jega's changes to the model, each in a transaction of its own: one Undo.
internal static class Transactions
{
    // $body in a transaction named $undo, committed after it: true when Revit committed it, false when Revit stopped it
    // (it showed why in its own warning just before). An exception out of $body goes on to the caller, the transaction
    // rolled back as it is disposed. $warnings takes Revit's warnings instead of its dialog.
    public static bool InTransaction(Document doc, string undo, Action body, IFailuresPreprocessor? warnings = null) =>
        InTransaction(doc, undo, () =>
        {
            body();
            return true;
        }, warnings);

    // As above; $body returning false rolls the transaction back, and gives false too. $quiet: what Revit rolls back as
    // it commits (RollBackOnErrors) is not shown to the user.
    public static bool InTransaction(Document doc, string undo, Func<bool> body, IFailuresPreprocessor? warnings = null, bool quiet = false)
    {
        using var t = new Transaction(doc, undo);
        if (warnings is not null)
        {
            var options = t.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(warnings);
            options.SetClearAfterRollback(quiet);
            t.SetFailureHandlingOptions(options);
        }
        t.Start();
        if (!body())
        {
            t.RollBack();
            return false;
        }
        return t.Commit() == TransactionStatus.Committed;
    }
}

// Revit's warnings to $warnings; an error rolls the transaction back as it commits ($Error says which) instead of
// leaving it to Revit's dialog: for a step that may be given up on its own.
internal sealed class RollBackOnErrors(IFailuresPreprocessor? warnings) : IFailuresPreprocessor
{
    public string? Error { get; private set; }

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
    {
        warnings?.PreprocessFailures(failures);
        if (failures.GetFailureMessages().FirstOrDefault(f => f.GetSeverity() == FailureSeverity.Error) is { } error)
        {
            Error = error.GetDescriptionText();
            return FailureProcessingResult.ProceedWithRollBack;
        }
        return FailureProcessingResult.Continue;
    }
}
