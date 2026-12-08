namespace Bunny.Core;

public sealed record EditableFieldFacts(bool Enabled, bool Focused, bool Password, bool OwnProcess,
    bool HasValuePattern, bool ValueReadOnly, bool EditOrDocument, bool HasTextPattern, bool? TextReadOnly);

public enum FieldCheckStatus { Unavailable, Editable, Password }

public static class EditableFieldPolicy
{
    public static bool CanDictate(EditableFieldFacts facts) => Classify(facts) == FieldCheckStatus.Editable;

    public static FieldCheckStatus Classify(EditableFieldFacts facts)
    {
        if (!facts.Enabled || !facts.Focused || facts.OwnProcess)
            return FieldCheckStatus.Unavailable;
        if (facts.Password)
            return FieldCheckStatus.Password;
        if (facts.HasValuePattern)
            return facts.ValueReadOnly ? FieldCheckStatus.Unavailable : FieldCheckStatus.Editable;
        return facts.EditOrDocument && facts.HasTextPattern && facts.TextReadOnly == false
            ? FieldCheckStatus.Editable : FieldCheckStatus.Unavailable;
    }

    public static string? RejectionMessage(FieldCheckStatus status) => status == FieldCheckStatus.Password
        ? "For your privacy, Bunny does not work in password fields."
        : null;
}
