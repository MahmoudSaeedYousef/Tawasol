namespace Tawasol.Application.DTOs.Cases;

public record UpdateCaseRequestDto(string Title, string? Description = null);
