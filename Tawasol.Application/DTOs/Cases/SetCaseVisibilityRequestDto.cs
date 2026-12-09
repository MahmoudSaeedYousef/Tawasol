namespace Tawasol.Application.DTOs.Cases;

// جسم طلب لوحة «اللي يظهر للناس» عند الحكيم.
public record SetCaseVisibilityRequestDto(bool HideName, bool HideContact);
