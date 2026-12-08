using Microsoft.AspNetCore.Identity;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

public class User : IdentityUser<Guid>
{
    public string FullName { get; private set; } = string.Empty;
    public int Points { get; private set; }
    public int VerifiedDeliveriesCount { get; private set; }
    public string? DeviceToken { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private User() : base() { }

    public User(string fullName, string phoneNumber) : base()
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("Full name is required.");
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new DomainException("Phone number is required.");

        Id = Guid.NewGuid();
        FullName = fullName;

        // Identity يعتمد على UserName وPhoneNumber: رقم الهاتف هو اسم المستخدم للدخول
        PhoneNumber = phoneNumber;
        UserName = phoneNumber;

        Points = 0;
        VerifiedDeliveriesCount = 0;
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
    }

    public void UpdateDeviceToken(string token)
    {
        DeviceToken = token;
    }

    // تعديل بيانات الحساب من لوحة الحكيم. رقم الموبايل هو اسم الدخول، فبيتغير معاه.
    public void UpdateProfile(string fullName, string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("Full name is required.");
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new DomainException("Phone number is required.");

        FullName = fullName.Trim();
        PhoneNumber = phoneNumber.Trim();
        UserName = phoneNumber.Trim();
    }

    public string GetTitle()
    {
        return Points switch
        {
            <= 100 => "جار الخير",
            <= 500 => "سند القرية",
            _ => "كريم القرية"
        };
    }

    public void AddPoints(int amount)
    {
        if (amount < 0) throw new DomainException("Points cannot be negative.");
        Points += amount;
    }

    public void IncrementVerifiedDeliveries()
    {
        VerifiedDeliveriesCount++;
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    public void Activate()
    {
        IsActive = true;
    }
}
