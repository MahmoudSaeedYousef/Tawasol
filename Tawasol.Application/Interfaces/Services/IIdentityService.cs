using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Interfaces.Services;

public interface IIdentityService
{
    Task<Result<AuthResponseDto>> RegisterAsync(
        string fullName, string phoneNumber, string password,
        string? governorate = null, string? village = null, string? deviceId = null);
    Task<Result<AuthResponseDto>> LoginAsync(string phoneNumber, string password, string? deviceId = null);
    Task<Result<AuthResponseDto>> RefreshTokenAsync(string? expiredToken, string refreshToken, string? deviceId = null);
    Task<Result<bool>> LogoutAsync(Guid? userId, string refreshToken, string? deviceToken = null, string? deviceId = null);
    Task<Result<bool>> ChangeRoleAsync(Guid userId, string role);
    Task<Result<AuthResponseDto>> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, string refreshToken, string? deviceId = null);
}
