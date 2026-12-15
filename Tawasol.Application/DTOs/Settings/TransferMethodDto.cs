namespace Tawasol.Application.DTOs.Settings;

// طريقة تحويل زي ما التطبيق بيستقبلها. النوع نص (VodafoneCash / InstaPay / Wallet)
// والرقم نص، والاتنين جزء من العقد مع الموبايل.
public record TransferMethodDto(
    Guid Id,
    string Kind,
    string Number,
    string? RecipientName,
    int DisplayOrder,
    bool IsEnabled);
