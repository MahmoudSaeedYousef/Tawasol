using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

// استثناءات التجربة المعتمدة من الحكيم (أجهزة وحسابات).
public interface ITestExemptionRepository
{
    Task<List<TestExemption>> GetAllAsync(CancellationToken ct = default);
    Task<TestExemption?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<TestExemption?> GetByDeviceHashAsync(string deviceFingerprintHash, CancellationToken ct = default);
    Task<TestExemption?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task AddAsync(TestExemption exemption, CancellationToken ct = default);
    void Remove(TestExemption exemption);
}
