namespace Tawasol.Application.Interfaces.Services;

// المستخدم اللي بينفّذ الطلب الحالي، مقروء من التوكن.
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Role { get; }
}
