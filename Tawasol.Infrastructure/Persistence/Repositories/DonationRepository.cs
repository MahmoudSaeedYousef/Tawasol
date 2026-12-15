using MediatR;
using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class DonationRepository(AppDbContext context) :BaseRepository<Donation>(context), IDonationRepository
{
    public async Task AddAsync(Donation donation, CancellationToken ct = default)
    {
        await context.Donations.AddAsync(donation, ct);
    }

    // قفل صف على التبرع: SQL Server مفيهوش FOR UPDATE، فالمكافئ هو تلميح
    // UPDLOCK مع ROWLOCK على القراءة جوه الترانزاكشن. القفل بيفضل لحد الـ commit،
    // فأي اعتماد تاني لنفس التبرع بيستنى وبعدين يقرا الحالة الجديدة.
    public Task<Donation?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        context.Donations.AsNoTracking().FirstOrDefaultAsync(d => d.IdempotencyKey == key, ct);

    public async Task<Donation?> GetByIdForUpdateAsync(Guid donationId, CancellationToken ct = default)
    {
        return await context.Donations
            .FromSqlInterpolated($"SELECT * FROM Donations WITH (UPDLOCK, ROWLOCK) WHERE Id = {donationId}")
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<Donation>> GetByDonorIdAsync(Guid donationId, CancellationToken ct)
    {
        return await context.Donations.Where(d => d.DonorId == donationId).ToListAsync(cancellationToken: ct);
    }

    public async Task<List<Donation>> GetByStatusAsync(DonationStatus status, CancellationToken ct = default)
    {
        return await context.Donations
            .Where(d => d.Status == status)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<List<Donation>> GetAllFinancialAsync(CancellationToken ct = default)
    {
        return await context.Donations
            .AsNoTracking()
            .Where(d => d.Type == DonationType.Financial)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);
    }

    public Task<bool> ReferenceCodeExistsAsync(string referenceCode, CancellationToken ct = default)
    {
        return context.Donations.AnyAsync(d => d.ReferenceCode == referenceCode, ct);
    }

    public async Task<Tawasol.Domain.ValueObjects.GuestDonationRow?> GetByReferenceCodeAsync(
        string referenceCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(referenceCode))
            return null;

        var row = await context.Donations
            .AsNoTracking()
            .Where(d => d.ReferenceCode == referenceCode)
            .Select(d => new
            {
                Donation = d,
                CaseTitle = d.CaseId == null
                    ? null
                    : context.Cases.Where(c => c.Id == d.CaseId).Select(c => c.Title).FirstOrDefault(),
                SurplusIntendedCaseTitle = d.SurplusIntendedCaseId == null
                    ? null
                    : context.Cases.Where(c => c.Id == d.SurplusIntendedCaseId).Select(c => c.Title).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : new Tawasol.Domain.ValueObjects.GuestDonationRow(
                row.Donation, row.CaseTitle, row.SurplusIntendedCaseTitle);
    }

    public async Task<Donation?> GetTrackedByReferenceCodeAsync(
        string referenceCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(referenceCode))
            return null;

        // من غير AsNoTracking: المسار ده بيعدّل الإيصال ويحفظ
        return await context.Donations
            .FirstOrDefaultAsync(d => d.ReferenceCode == referenceCode, ct);
    }

    public async Task<Donation?> GetByReferenceCodeForUpdateAsync(
        string referenceCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(referenceCode))
            return null;

        return await context.Donations
            .FromSqlInterpolated($"SELECT * FROM Donations WITH (UPDLOCK, ROWLOCK) WHERE ReferenceCode = {referenceCode}")
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<Tawasol.Domain.ValueObjects.GuestDonationRow>> GetGuestHistoryAsync(
        string? deviceHash, string? fingerprint, int take, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(deviceHash) && string.IsNullOrWhiteSpace(fingerprint))
            return new List<Tawasol.Domain.ValueObjects.GuestDonationRow>();

        var hasDevice = !string.IsNullOrWhiteSpace(deviceHash);
        var hasFingerprint = !string.IsNullOrWhiteSpace(fingerprint);

        var rows = await context.Donations
            .AsNoTracking()
            .Where(d => d.IsGuestDonation
                        && ((hasDevice && d.GuestDeviceHash == deviceHash)
                            || (hasFingerprint && d.GuestFingerprint == fingerprint)))
            .OrderByDescending(d => d.CreatedAt)
            .Take(take)
            .Select(d => new
            {
                Donation = d,
                CaseTitle = d.CaseId == null
                    ? null
                    : context.Cases.Where(c => c.Id == d.CaseId).Select(c => c.Title).FirstOrDefault()
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new Tawasol.Domain.ValueObjects.GuestDonationRow(r.Donation, r.CaseTitle))
            .ToList();
    }

    public Task<int> CountGuestDonationsAsync(string fingerprint, DateTime sinceUtc, CancellationToken ct = default)
    {
        return context.Donations
            .CountAsync(d => d.GuestFingerprint == fingerprint && d.CreatedAt >= sinceUtc, ct);
    }

    public Task<DateTime?> GetGuestDonationCreatedAtAsync(
        string fingerprint, DateTime sinceUtc, int skip, CancellationToken ct = default)
    {
        // نفس شرط العدّ بالحرف (كل السجلات بتتحسب، بما فيها الفائض)،
        // مرتب من الأقدم عشان اللي هيخرج من النافذة الأول هو الأقدم.
        return context.Donations
            .Where(d => d.GuestFingerprint == fingerprint && d.CreatedAt >= sinceUtc)
            .OrderBy(d => d.CreatedAt)
            .Skip(skip)
            .Select(d => (DateTime?)d.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public Task<decimal> SumPendingByCaseAsync(Guid caseId, CancellationToken ct = default)
    {
        return context.Donations
            .Where(d => d.CaseId == caseId
                        && d.Type == DonationType.Financial
                        && d.Status == DonationStatus.Pending)
            .SumAsync(d => d.Amount ?? 0, ct);
    }

    public Task<int> CountPendingByCaseAsync(Guid caseId, CancellationToken ct = default)
    {
        return context.Donations.CountAsync(
            d => d.CaseId == caseId
                 && d.Type == DonationType.Financial
                 && d.Status == DonationStatus.Pending,
            ct);
    }

    public void Delete(Donation donation)
    {
        context.Donations.Remove(donation);
    }

}