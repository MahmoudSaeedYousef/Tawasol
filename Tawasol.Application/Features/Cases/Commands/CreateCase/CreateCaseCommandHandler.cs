using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

public class CreateCaseCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IMapper mapper,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IUserRepository userRepository)
    : IRequestHandler<CreateCaseCommand, Result<CaseResponseDto>>
{
    // كود خطأ ثابت، عشان الـendpoint يحوّله لـ403 برسالة واضحة للموبايل
    public const string IdentityNotVerified = "IDENTITY_NOT_VERIFIED";
    public const string RequesterNotFound = "REQUESTER_NOT_FOUND";

    public async Task<Result<CaseResponseDto>> Handle(CreateCaseCommand request, CancellationToken ct)
    {
        // بوابة الهوية: إرسال حالة جديدة محتاج هوية مؤكدة من الحكيم.
        // الحكيم مستثنى لأنه هو المراجع نفسه.
        var requester = await userRepository.GetByIdAsync(request.CreatedBy, ct);
        if (requester is null)
            return Result<CaseResponseDto>.Failure(RequesterNotFound, "المستخدم مش موجود.");

        var requesterRoles = await userRepository.GetRolesAsync(request.CreatedBy, ct);
        var isHakim = requesterRoles.Contains(CaseAccess.HakimRole);

        if (!isHakim && !requester.IsIdentityVerified)
            return Result<CaseResponseDto>.Failure(IdentityNotVerified,
                "لازم تأكيد هويتك بصورة البطاقة قبل إرسال أول حالة.");

        Location? location = null;
        if (request.Latitude != 0 || request.Longitude != 0)
        {
            location = new Location(request.Latitude, request.Longitude);
        }

        var @case = new Case(
                request.Title,
                request.Description,
                0, // CollectedAmount يبدأ بصفر
                request.TargetAmount,
                request.CaseType,
                request.CreatedBy, 
                location,
                request.ExtraDetails);
        
        // 1. إضافة البنود العينية بالكميات الجديدة
        foreach (var item in request.CaseItems)
        {
            // 🚀 التعديل الإستراتيجي 2: تمرير الـ item.TargetAmount (الكمية الإلزامية للـ Domain)
            // تأكد إن ميثود AddItem جوه الـ Case Entity مصلحة لتستقبل الـ int وتمرره للـ Constructor
            @case.AddItem(
                name: item.Name, 
                description: "Item Description", 
                type: request.CaseType, 
                targetAmount: item.TargetAmount, // 👈 باصي الكمية هنا بالملي
                estimatedCost: item.EstimatedCost
            );
        }

        // 2. معالجة وحفظ المرفقات والصور
        if (request.Attachments != null && request.Attachments.Any())
        {
            foreach (var file in request.Attachments)
            {
                var relativePath = await fileService.SaveFileAsync(file, "cases");

                @case.AddAttachment(
                    fileName: file.FileName,
                    filePath: relativePath, 
                    fileType: file.ContentType
                );
            }
        }
        
        await caseRepository.AddAsync(@case, ct);
        
        // حفظ كل شيء في سياق AppDbContext الموحد والنظيف 💎
        await unitOfWork.SaveChangesAsync(ct);

        // بث بعد الحفظ فقط
        await caseUpdateService.NotifyCaseCreatedAsync(
            @case.Id, @case.Title, @case.Status.ToString(), @case.CaseType.ToString(), @case.CreatedBy);
        
        var response = mapper.Map<CaseResponseDto>(@case);
        return Result<CaseResponseDto>.Success(response);
    }
}