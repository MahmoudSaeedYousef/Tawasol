namespace Tawasol.Application.DTOs.Settings;

// إعداد زي ما لوحة الحكيم بتشوفه: القيمة والنوع والمجموعة والوصف، ومين عدّله
// وامتى.
public record AppSettingDto(
    string Key,
    string Value,
    string Type,
    string Group,
    string? Description,
    DateTime UpdatedAt,
    Guid? UpdatedBy);
