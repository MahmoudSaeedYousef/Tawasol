using AutoMapper;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Mappings;

public class CaseMappingProfile : Profile
{
    public CaseMappingProfile()
    {
        CreateMap<Donation, DonationDto>();
        CreateMap<VerificationReport, ResearcherReportDto>();
        
        CreateMap<CaseAttachment, CaseAttachmentDto>()
            .ForMember(dest => dest.Url, opt => opt.MapFrom(src => src.FilePath))
            .ForMember(dest => dest.ContentType, opt => opt.MapFrom(src => src.FileType))
            .ForMember(dest => dest.HasOriginal, opt => opt.MapFrom(src => src.HasOriginal))
            .ForMember(dest => dest.IsDefault, opt => opt.MapFrom(src => src.IsDefault))
            .ForMember(dest => dest.Kind, opt => opt.MapFrom(src => src.Kind.ToString()));

        CreateMap<CaseItem, CaseItemDto>()
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => src.Status.ToString()))
            .ForMember(dest => dest.Type, opt => opt.MapFrom(src => src.Type.ToString()));

        // ⚡ مابينج واحد متكامل ومقفل بالمسطرة
        CreateMap<Case, CaseResponseDto>()
            // روابط صور العرض بس (مستندات الإثبات ما تدخلش هنا لأي
            // مشاهد)، بترتيب الحكيم. المستندات في Attachments مع
            // تصنيفها، وCaseVisibility بيشيلها لغير المختصين.
            .ForMember(dest => dest.AttachmentUrls, opt =>
                opt.MapFrom(src => src.Attachments
                    .Where(a => a.IsDisplay)
                    .OrderBy(a => a.SortOrder).ThenBy(a => a.UploadDate)
                    .Select(a => a.FilePath).ToList()))
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom(src => src.Attachments
                .OrderBy(a => a.SortOrder).ThenBy(a => a.UploadDate)))
            .ForMember(dest => dest.DefaultImageUrl, opt => opt.MapFrom(src => src.ResolveDefaultAttachment() == null
                ? null
                : src.ResolveDefaultAttachment()!.FilePath))
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => src.Status.ToString()))
            // Priority بيتعمل بالاسم، وIsUrgent محسوب من نفس النطاق اللي الفلتر بيقراه.
            .ForMember(dest => dest.IsUrgent, opt => opt.MapFrom(src => src.Priority > 0 && src.Priority < 5))
            .ForMember(dest => dest.ExtraDetails, opt => opt.MapFrom(src => src.ExtraDetails))
            // المتعهد بيه والمتبقي وإعلان انتظار التأكيد: كلهم محسوبين في الدومين
            .ForMember(dest => dest.PledgedAmount, opt => opt.MapFrom(src => src.PledgedAmount))
            .ForMember(dest => dest.RemainingToPledge, opt => opt.MapFrom(src => src.RemainingToPledge))
            .ForMember(dest => dest.IsAwaitingConfirmation, opt => opt.MapFrom(src => src.IsAwaitingConfirmation))
            .ForMember(dest => dest.CreatedBy, opt => opt.MapFrom(src => src.CreatedBy))
            .ForMember(dest => dest.ApprovedBy, opt => opt.MapFrom(src => src.ApprovedBy))
            .ForMember(dest => dest.ApprovedAt, opt => opt.MapFrom(src => src.ApprovedAt))
            .ForMember(dest => dest.RejectedBy, opt => opt.MapFrom(src => src.RejectedBy))
            .ForMember(dest => dest.RejectedAt, opt => opt.MapFrom(src => src.RejectedAt))
            .ForMember(dest => dest.ClosedBy, opt => opt.MapFrom(src => src.ClosedBy))
            .ForMember(dest => dest.ClosedAt, opt => opt.MapFrom(src => src.ClosedAt))
            .ForMember(dest => dest.FulfilledAt, opt => opt.MapFrom(src => src.FulfilledAt))
            .ForMember(dest => dest.IsPublished, opt => opt.MapFrom(src => src.IsPublished))
            .ForMember(dest => dest.IsAwaitingIdentity, opt => opt.MapFrom(src => src.IsAwaitingIdentity))
            .ForMember(dest => dest.DonorsCount, opt => opt.Ignore())
            .ForMember(dest => dest.Items, opt => opt.MapFrom(src => src.Items))
            // مجاميع تقدم البنود على مستوى الحالة، من نفس أرقام البنود
            .ForMember(dest => dest.ItemsTargetAmount, opt => opt.MapFrom(src => src.Items.Sum(i => i.TargetAmount)))
            .ForMember(dest => dest.ItemsReservedAmount, opt => opt.MapFrom(src => src.Items.Sum(i => i.ReservedAmount)))
            .ForMember(dest => dest.ItemsFulfilledAmount, opt => opt.MapFrom(src => src.Items.Sum(i => i.FulfilledAmount)))
            .ForMember(dest => dest.ItemsRemainingAmount, opt => opt.MapFrom(src => src.Items.Sum(i => i.RemainingAmount)))
            .ForMember(dest => dest.Donations, opt => opt.MapFrom(src => src.Donations.OrderByDescending(d => d.CreatedAt)))
            .ForMember(dest => dest.VerificationReports, opt => opt.MapFrom(src => src.VerificationReports.OrderByDescending(r => r.CreatedAt)));
        
        CreateMap<VerificationReport, ResearcherReportDto>()
            .ForMember(dest => dest.AttachmentUrls, opt => 
                opt.MapFrom(src => src.Attachments.Select(a => a.FilePath).ToList()));
        
        // CreateMap<InKindDonation, MyPledgeDto>()
        //     .ForMember(dest => dest.CaseId, opt => opt.MapFrom(src => src.CaseItem.CaseId))
        //     .ForMember(dest => dest.CaseTitle, opt => opt.MapFrom(src => src.CaseItem.Case.Title))
        //     .ForMember(dest => dest.ItemName, opt => opt.MapFrom(src => src.CaseItem.Name))
        //     .ForMember(dest => dest.Status, opt => opt.MapFrom(src => src.Status.ToString()));
        //
        
        
    }
}