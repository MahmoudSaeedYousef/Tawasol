namespace Tawasol.Domain.Entities;

// لقطة حالة طريقة تحويل في لحظة معينة، عشان سجل التغييرات يقارن قبل وبعد.
public readonly record struct TransferMethodState(
    string Kind,
    string Number,
    string? RecipientName,
    string? NoteInstruction,
    bool IsEnabled,
    int DisplayOrder,
    string? PaymentLink = null)
{
    public static TransferMethodState Capture(TransferMethod method) => new(
        method.Kind, method.Number, method.RecipientName,
        method.NoteInstruction, method.IsEnabled, method.DisplayOrder,
        method.PaymentLink);
}

public static class TransferMethodChangeActions
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Enabled = "Enabled";
    public const string Disabled = "Disabled";
}

// سجل تغييرات طرق التحويل: كل إضافة/تعديل/تفعيل/إيقاف بيتسجل بمين عمله
// وامتى، وبالحالة قبل وبعد كاملة (النوع والرقم/اليوزرنيم واسم المستلم
// وكلمة الملاحظة ورابط الدفع والحالة والترتيب)، عشان أي تغيير في أرقام التحويل يبقى
// ليه أثر واضح الحكيم يقدر يراجعه. السجل بيتكتب في نفس حفظ التغيير نفسه.
public class TransferMethodChangeLog
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid TransferMethodId { get; private set; }

    // Created / Updated / Enabled / Disabled
    public string Action { get; private set; } = string.Empty;

    // مين عمل التغيير (الحكيم). null = تغيير من غير فاعل معروف (seed مثلاً).
    public Guid? ActorId { get; private set; }
    public DateTime ChangedAt { get; private set; } = DateTime.UtcNow;

    // الحالة قبل التغيير. كلها null في الإضافة (مكنش فيه قبل).
    public string? OldKind { get; private set; }
    public string? OldNumber { get; private set; }
    public string? OldRecipientName { get; private set; }
    public string? OldNoteInstruction { get; private set; }
    public string? OldPaymentLink { get; private set; }
    public bool? OldIsEnabled { get; private set; }
    public int? OldDisplayOrder { get; private set; }

    // الحالة بعد التغيير، كاملة دايماً.
    public string NewKind { get; private set; } = string.Empty;
    public string NewNumber { get; private set; } = string.Empty;
    public string? NewRecipientName { get; private set; }
    public string? NewNoteInstruction { get; private set; }
    public string? NewPaymentLink { get; private set; }
    public bool NewIsEnabled { get; private set; }
    public int NewDisplayOrder { get; private set; }

    private TransferMethodChangeLog() { }

    public TransferMethodChangeLog(
        TransferMethod method, string action, Guid? actorId, TransferMethodState? before)
    {
        TransferMethodId = method.Id;
        Action = action;
        ActorId = actorId;
        ChangedAt = DateTime.UtcNow;

        if (before is { } old)
        {
            OldKind = old.Kind;
            OldNumber = old.Number;
            OldRecipientName = old.RecipientName;
            OldNoteInstruction = old.NoteInstruction;
            OldPaymentLink = old.PaymentLink;
            OldIsEnabled = old.IsEnabled;
            OldDisplayOrder = old.DisplayOrder;
        }

        var after = TransferMethodState.Capture(method);
        NewKind = after.Kind;
        NewNumber = after.Number;
        NewRecipientName = after.RecipientName;
        NewNoteInstruction = after.NoteInstruction;
        NewPaymentLink = after.PaymentLink;
        NewIsEnabled = after.IsEnabled;
        NewDisplayOrder = after.DisplayOrder;
    }
}
