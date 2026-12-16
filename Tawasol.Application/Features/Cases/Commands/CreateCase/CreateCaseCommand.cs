using MediatR;
using Microsoft.AspNetCore.Http;
using System.Text.Json;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Commands.CreateCase;

// عقد إنشاء الحالة (multipart/form-data) — قرارات 2026-12-16:
// - displayImages: صور عرض عامة (اختيارية، صور JPG/PNG بس).
// - evidenceDocuments: مستندات إثبات حساسة (إلزامية للطبية والغارمات،
//   صور أو PDF)، لا تصل للزائر/المتبرع ولا تبقى غلافاً.
// - beneficiaryContact وbeneficiaryAddress: إجباريان، محجوبان عن العامة.
// - consentAcknowledged: إقرار موافقة المستفيد، إجباري true.
// - attachments: اسم قديم للتوافق فقط؛ ملفاته بتتصنف بالحذر حسب النوع
//   (طبية/غارمات = مستندات إثبات، غيرها = صور عرض) زي المرفقات القديمة.
// إجمالي الملفات بكل الأسماء أقصاه 10.
public class CreateCaseCommand : IRequest<Result<CaseResponseDto>>
{
    public string Title { get; set; } = default!;
    public string Description { get; set; } = default!;
    public decimal TargetAmount { get; set; } // للحالات المادية
    public CaseItemType CaseType { get; set; } = default!;

    public string? ExtraDetailsJson { get; set; }
    public string? CaseItemsJson { get; set; }

    public List<IFormFile>? DisplayImages { get; set; }
    public List<IFormFile>? EvidenceDocuments { get; set; }

    // الاسم القديم قبل تصنيف المرفقات: بيتصنف بالحذر في الـhandler.
    public List<IFormFile>? Attachments { get; set; }

    public string? BeneficiaryContact { get; set; }
    public string? BeneficiaryAddress { get; set; }
    public bool ConsentAcknowledged { get; set; }

    public Guid CreatedBy { get; set; }
    public string? IdempotencyKey { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    // مكان الحالة (اختياري): أي طلب قديم من غير الحقلين بيعمل حالة عادية
    public string? Governorate { get; set; }
    public string? Village { get; set; }

    // كل ملفات الطلب بكل الأسماء، لحد العدد الإجمالي وفحص الفراغ.
    public IReadOnlyList<IFormFile> AllFiles =>
        (DisplayImages ?? [])
            .Concat(EvidenceDocuments ?? [])
            .Concat(Attachments ?? [])
            .ToList();

    // مستندات الإثبات الفعلية: الصريحة، والقديمة في الطبية والغارمات
    // (هي الإلزامية هناك فتصنيفها الآمن مستندات).
    public IReadOnlyList<IFormFile> EffectiveEvidenceDocuments =>
        (EvidenceDocuments ?? [])
            .Concat(CaseType is CaseItemType.HospitalityType or CaseItemType.DebtType
                ? Attachments ?? []
                : [])
            .ToList();

    private Dictionary<string, string>? _extraDetails;
    private bool? _extraDetailsParsed;

    // فك ExtraDetails من غير ما يرمي: JSON غلط الشكل بيرجع false
    // والـvalidator بيحوّله 400 برسالة عربية بدل 500.
    public bool TryGetExtraDetails(out Dictionary<string, string> details)
    {
        if (_extraDetailsParsed is null)
        {
            try
            {
                _extraDetails = string.IsNullOrWhiteSpace(ExtraDetailsJson)
                    ? new Dictionary<string, string>()
                    : JsonSerializer.Deserialize<Dictionary<string, string>>(
                        ExtraDetailsJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                _extraDetailsParsed = _extraDetails is not null;
            }
            catch (JsonException)
            {
                _extraDetails = null;
                _extraDetailsParsed = false;
            }
        }

        details = _extraDetails ?? new Dictionary<string, string>();
        return _extraDetailsParsed.Value;
    }

    public Dictionary<string, string> ExtraDetails =>
        TryGetExtraDetails(out var details) ? details : new Dictionary<string, string>();

    private List<CaseItemRequest>? _caseItems;
    private bool? _caseItemsParsed;

    public bool TryGetCaseItems(out List<CaseItemRequest> items)
    {
        if (_caseItemsParsed is null)
        {
            try
            {
                _caseItems = string.IsNullOrWhiteSpace(CaseItemsJson)
                    ? new List<CaseItemRequest>()
                    : JsonSerializer.Deserialize<List<CaseItemRequest>>(
                        CaseItemsJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                _caseItemsParsed = _caseItems is not null;
            }
            catch (JsonException)
            {
                _caseItems = null;
                _caseItemsParsed = false;
            }
        }

        items = _caseItems ?? new List<CaseItemRequest>();
        return _caseItemsParsed.Value;
    }

    public List<CaseItemRequest> CaseItems =>
        TryGetCaseItems(out var items) ? items : new List<CaseItemRequest>();
}

// 🚀 التعديل الإستراتيجي 1: تطابق الاسم والنوع بالملي مع الفلاتر والداتابيز
public record CaseItemRequest(string Name, int TargetAmount, decimal EstimatedCost);
