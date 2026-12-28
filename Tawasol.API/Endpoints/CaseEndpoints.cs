using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Cases.Commands.AddCaseNote;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Features.Cases.Commands.ChangeCaseStatus;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Features.Cases.Commands.DeleteCase;
using Tawasol.Application.Features.Cases.Commands.RejectCase;
using Tawasol.Application.Features.Cases.Commands.RemoveCaseAttachment;
using Tawasol.Application.Features.Cases.Commands.ReorderCaseAttachments;
using Tawasol.Application.Features.Cases.Commands.SetDefaultCaseAttachment;
using Tawasol.Application.Features.Cases.Commands.ReplaceCaseAttachmentImage;
using Tawasol.Application.Features.Cases.Commands.RequestResearchCase;
using Tawasol.Application.Features.Cases.Commands.SetCasePublish;
using Tawasol.Application.Features.Cases.Commands.SetCaseUrgency;
using Tawasol.Application.Features.Cases.Commands.SetCaseAttachmentKind;
using Tawasol.Application.Features.Cases.Commands.SetCaseVisibility;
using Tawasol.Application.Features.Cases.Commands.SubmitFieldReport;
using Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;
using Tawasol.Application.Features.Cases.Queries.GetCaseById;
using Tawasol.Application.Features.Cases.Queries.GetCaseTimeline;
using Tawasol.Application.Features.Cases.Queries.GetCases;
using Tawasol.Application.Features.Cases.Queries.GetResearcherTasks;
using Tawasol.Application.Features.Cases.Queries.GetVillageStats;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Services;

namespace Tawasol.API.Endpoints;

public static class CaseEndpoints
{
    public static void MapCaseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases");

        // Get all cases with optional status filter and pagination
        group.MapGet("/", async (
                [FromQuery] string? statuses,
                [FromQuery] string? searchTerm,
                [FromQuery] string? categoryFilter,
                [FromQuery] bool? isUrgent,
                [FromQuery] string? sortBy,
                // فلتر المكان (اختياري): محافظة و/أو قرية، بيشتغل مع باقي الفلاتر
                [FromQuery] string? governorate,
                [FromQuery] string? village,
                // حالاتي: الحالات اللي صاحبها المستخدم الحالي بس (افتراضي: مش مفعّل).
                // string? عن قصد: bool بيرفض القيمة الفاضية والغياب بـ400 في
                // الـbinding، وهنا الفاضي والمش معروف بيتقروا false عادي.
                [FromQuery] string? onlyMine,
                ISender mediator,
                ClaimsPrincipal user,
                [FromQuery] int pageNumber = 1,
                [FromQuery] int pageSize = 10) =>
            {
                var caseStatuses = new List<CaseStatus>();
                if (!string.IsNullOrEmpty(statuses))
                {
                    var statusList = statuses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    foreach (var status in statusList)
                    {
                        if (Enum.TryParse(status, true, out CaseStatus parsedStatus))
                        {
                            caseStatuses.Add(parsedStatus);
                        }
                    }
                }
                var viewerIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
                Guid? viewerId = Guid.TryParse(viewerIdClaim, out var parsedViewerId) ? parsedViewerId : null;
                var viewerRole = user.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole
                    : user.IsInRole(CaseAccess.ResearcherRole) ? CaseAccess.ResearcherRole
                    : null;

                // الفاضي أو المش معروف = مش مفعّل، بدل ما الطلب يترفض
                var onlyMineFlag = bool.TryParse(onlyMine, out var onlyMineValue) && onlyMineValue;

                // onlyMine من غير تسجيل دخول: مفيش «حالاتي» أصلاً، فبترجع صفحة
                // فاضية بدل 401، عشان وضع الزائر في الموبايل مايتعاملش معاها
                // كجلسة منتهية. والفلتر مابيغيّرش أي حاجة لما يبقى false.
                if (onlyMineFlag && viewerId is null)
                {
                    return Results.Ok(PagedResult<CasePublicDto>.Success(
                        Enumerable.Empty<CasePublicDto>(), 0, pageNumber, pageSize));
                }

                var query = new GetCasesQuery(caseStatuses, searchTerm, categoryFilter, isUrgent,
                    new PaginationParams(pageNumber, pageSize), viewerId, viewerRole,
                    onlyMineFlag ? viewerId : null, sortBy,
                    governorate, village);
                var result = await mediator.Send(query);

                // طلب حالات مش من ضمن صلاحياته: 403 صريح
                if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                    return Results.Forbid();

                // الزائر غير المسجل: بيانات عامة فقط، ونفس شكل الرد بالظبط
                if (user.Identity?.IsAuthenticated != true)
                {
                    return Results.Ok(PagedResult<CasePublicDto>.Success(
                        result.Data?.Select(c => ToPublic(c).WithGuestView(c)) ?? Enumerable.Empty<CasePublicDto>(),
                        result.TotalCount,
                        result.PageNumber,
                        result.PageSize));
                }

                return Results.Ok(result);
            })
            // المسار ده عام (الزائر بيقرأ منه)، فمحدود بمعدل طلبات لكل عميل
            .RequireRateLimiting("public-read")
            .WithName("GetCases");
        
        // حالات المستخدم اللي أنشأها بنفسه، بأي status، بنفس شكل قائمة الحالات والباجينيشن
        group.MapGet("/mine", [Authorize] async (
                [FromQuery] string? statuses,
                [FromQuery] string? searchTerm,
                [FromQuery] string? categoryFilter,
                [FromQuery] bool? isUrgent,
                [FromQuery] string? sortBy,
                ISender mediator,
                ClaimsPrincipal user,
                [FromQuery] int pageNumber = 1,
                [FromQuery] int pageSize = 10) =>
            {
                var caseStatuses = new List<CaseStatus>();
                if (!string.IsNullOrEmpty(statuses))
                {
                    var statusList = statuses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    foreach (var status in statusList)
                    {
                        if (Enum.TryParse(status, true, out CaseStatus parsedStatus))
                        {
                            caseStatuses.Add(parsedStatus);
                        }
                    }
                }

                var viewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var viewerRole = user.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole
                    : user.IsInRole(CaseAccess.ResearcherRole) ? CaseAccess.ResearcherRole
                    : null;

                var query = new GetCasesQuery(caseStatuses, searchTerm, categoryFilter, isUrgent,
                    new PaginationParams(pageNumber, pageSize), viewerId, viewerRole, viewerId, sortBy);

                var result = await mediator.Send(query);
                return Results.Ok(result);
            })
            .WithName("GetMyCases");

        group.MapGet("/village-stats", async (ISender mediator) =>
            {
                var result = await mediator.Send(new GetVillageStatsQuery());
                return Results.Ok(result);
            })
            .WithName("GetVillageStats");

        group.MapPost("/", async (HttpRequest request, [FromForm] CreateCaseCommand command, ClaimsPrincipal user, ISender mediator) =>
            {
                var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userIdClaim)) return Results.Unauthorized();

                // الملفات بأسماء حقولها الصريحة: صور عرض ومستندات
                // إثبات منفصلة. الاسم القديم attachments للتوافق وبيتصنف
                // بالحذر في الـhandler. أي ملف باسم تاني بيتجاهل.
                if (request.HasFormContentType)
                {
                    command.DisplayImages = request.Form.Files.GetFiles("displayImages").ToList();
                    command.EvidenceDocuments = request.Form.Files.GetFiles("evidenceDocuments").ToList();
                    command.Attachments = request.Form.Files.GetFiles("attachments").ToList();
                }

                command.CreatedBy = Guid.Parse(userIdClaim);
                command.IdempotencyKey = request.Headers["Idempotency-Key"].FirstOrDefault();

                var result = await mediator.Send(command);

                // بوابة المرحلة الأولى: الإنشاء لفريق اللجنة بس،
                // 403 بالرسالة العربية بدل 200 برسالة فشل
                if (!result.IsSuccess && result.Errors?.Contains(PhaseOneCaseCreationPolicy.Code) == true)
                    return Results.Json(result, statusCode: StatusCodes.Status403Forbidden);

                // بوابة الهوية: 403 بكود واضح بدل 200 برسالة فشل
                if (!result.IsSuccess && result.Errors?.Contains(CreateCaseCommandHandler.IdentityRejected) == true)
                    return Results.Json(result, statusCode: StatusCodes.Status403Forbidden);

                // أي رفض تاني (حد الحالات المفتوحة مثلاً) 400 برسالة
                // عربية وكود ثابت، مش 200 شايل فشل.
                if (!result.IsSuccess)
                    return Results.Json(result, statusCode: StatusCodes.Status400BadRequest);

                return Results.Ok(result);
            })
            // المرحلة الأولى: الإنشاء فعلياً للباحث والحكيم بس،
            // والفرض في الـhandler (PhaseOneCaseCreationPolicy).
            // GeneralUser باقي في القائمة عن قصد عشان المستخدم
            // العادي يوصله 403 بالرسالة العربية، مش 403 فاضي من
            // الـframework. الزائر من غير دخول بياخد 401 زي ما هو.
            .RequireAuthorization(policy => policy.RequireRole("Researcher", "Hakim", "GeneralUser"))
            .RequireRateLimiting("case-create")
            .DisableAntiforgery()
            .WithName("CreateCase");

        group.MapGet("/{id:guid}", async (Guid id, ISender mediator, ClaimsPrincipal user) =>
            {
                var viewerIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
                Guid? viewerId = Guid.TryParse(viewerIdClaim, out var parsedViewerId) ? parsedViewerId : null;
                var viewerRole = user.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole
                    : user.IsInRole(CaseAccess.ResearcherRole) ? CaseAccess.ResearcherRole
                    : null;

                var result = await mediator.Send(new GetCaseByIdQuery(id, viewerId, viewerRole));

                // الحالة غير المنشورة ومش من حقه يشوفها
                if (!result.IsSuccess)
                    return Results.Forbid();

                var data = result.Data;

                // الزائر غير المسجل: بيانات عامة فقط
                if (user.Identity?.IsAuthenticated != true && data is not null)
                {
                    return Results.Ok(Result<CasePublicDto>.Success(ToPublic(data).WithGuestView(data)));
                }

                return Results.Ok(result);
            })
            .RequireRateLimiting("public-read")
            .WithName("GetCaseById");

        group.MapPost("/{id:guid}/attachments", [Authorize(Roles = "Hakim")]
                async (Guid id, IFormFileCollection files, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var fileModels = files.Select(f => new FileModel(f.OpenReadStream(), f.FileName, f.ContentType))
                        .ToList();
                    var result = await mediator.Send(new AddCaseAttachmentsCommand(id, fileModels, actorId));
                    return Results.Ok(result);
                })
            .DisableAntiforgery()
            .WithName("AddCaseAttachments");

        group.MapDelete("/{id:guid}/attachments/{attachmentId:guid}", [Authorize(Roles = "Hakim")]
                async (Guid id, Guid attachmentId, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new RemoveCaseAttachmentCommand(id, attachmentId, actorId));
                    return Results.Ok(result);
                })
            .WithName("RemoveCaseAttachment");

        // حذف نهائي لأي حالة مع تبرعاتها وتعهداتها ومرفقاتها: للحكيم فقط،
        // ومقفول افتراضياً في الإنتاج بإعداد DangerousOperations:CaseDeletion:Enabled
        group.MapDelete("/{id:guid}", [Authorize(Roles = "Hakim")] async (Guid id, ISender mediator) =>
            {
                var result = await mediator.Send(new DeleteCaseCommand(id));
                return Results.Ok(result);
            })
            .WithName("DeleteCase");

        // سجل أحداث الحالة بالترتيب (الأحدث الأول): للحكيم فقط
        group.MapGet("/{id:guid}/timeline", [Authorize(Roles = "Hakim")]
                async (Guid id, int? page, int? pageSize, ISender mediator) =>
                {
                    var result = await mediator.Send(new GetCaseTimelineQuery(
                        id,
                        new PaginationParams(page ?? 1, pageSize ?? 50)));
                    return Results.Ok(result);
                })
            .WithName("GetCaseTimeline");

        // ملاحظة على الحالة: بتتسجل في سجل الأحداث بنصها وصاحبها ووقتها — الحكيم بس.
        // سبب أي إجراء عمله (صورة اتضافت، نشر اتوقف، إلخ).
        group.MapPost("/{id:guid}/notes", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] AddCaseNoteRequestDto body, ISender mediator, CancellationToken ct) =>
                {
                    var result = await mediator.Send(new AddCaseNoteCommand(id, body.Note), ct);

                    if (result.IsSuccess) return Results.Ok(result);

                    return result.Errors?.FirstOrDefault() switch
                    {
                        AddCaseNoteCommandHandler.CaseNotFound
                            => Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                        _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                    };
                })
            .WithName("AddCaseNote");

        // Researcher Endpoints
        group.MapGet("/tasks", [Authorize(Roles = "Researcher")] async (ISender mediator) =>
            {
                var result = await mediator.Send(new GetResearcherTasksQuery());
                return Results.Ok(result);
            })
            .WithName("GetResearcherTasks");

        // group.MapPost("/{id:guid}/report", [Authorize(Roles = "Researcher")]
        //         async (Guid id, [FromBody] SubmitFieldReportRequestDto request, ClaimsPrincipal user,
        //             ISender mediator) =>
        //         {
        //             var researcherId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        //             var command = new SubmitFieldReportCommand(id, researcherId, request.FieldNotes, request.IsUrgent);
        //             var result = await mediator.Send(command);
        //             return Results.Ok(result);
        //         })
        //     .WithName("SubmitFieldReport");
        
        group.MapPost("/{id:guid}/report", [Authorize(Roles = "Researcher")]
                async (
                    Guid id, 
                    [FromForm] string fieldNotes,       
                    [FromForm] bool isUrgent,          // ⚡ لقط الـ Urgent من الموبايل
                    IFormFileCollection? photos,       // ⚡ لقط لستة الصور
                    ClaimsPrincipal user,
                    ISender mediator) =>
                {
                    var researcherId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            
                    // 🚀 باصينا الـ photos للـ Command
                    var command = new SubmitFieldReportCommand(id,researcherId, fieldNotes, isUrgent, photos);
                    var result = await mediator.Send(command);

                    if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                        return Results.Forbid();
            
                    return Results.Ok(result);
                })
            .WithName("SubmitFieldReport").DisableAntiforgery();

        // Hakim Endpoints
        group.MapPatch("/{id:guid}/approve", [Authorize(Roles = "Hakim")]
                async (Guid id, ClaimsPrincipal user, ISender mediator) =>
                {
                    var approvedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new ApproveCaseCommand(id, approvedBy));
                    return Results.Ok(result);
                })
            .WithName("ApproveCase");

        group.MapPatch("/{id:guid}/reject", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] RejectCaseRequestDto request, ClaimsPrincipal user, ISender mediator) =>
                {
                    var rejectedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new RejectCaseCommand(id, request.Reason, rejectedBy));
                    return Results.Ok(result);
                })
            .WithName("RejectCase");

        group.MapPatch("/{id:guid}/status", [Authorize(Roles = "Hakim,Researcher")]
                async (Guid id,[FromQuery]string status,[FromQuery]string researcherReport, ClaimsPrincipal user, ISender mediator) =>
                {
                    var changedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    if (!Enum.TryParse<CaseStatus>(status, true, out var parsedStatus))
                    {
                        return Results.BadRequest(new { Message = $"حالة الطلب المرسلة غير صحيحة: {status}" });
                    }

                    // الدور بيتمرر للـ handler، وهو اللي بيحدد الانتقالات المسموحة
                    var actorRole = user.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole : CaseAccess.ResearcherRole;
                    var result = await mediator.Send(new ChangeCaseStatusCommand(id,parsedStatus, changedBy, researcherReport, actorRole));

                    // انتقال مش مسموح للدور: 403
                    if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                        return Results.Forbid();

                    if(result.IsSuccess && !string.IsNullOrEmpty(researcherReport) && parsedStatus != CaseStatus.UnableToResearch)
                        await mediator.Send(new SubmitFieldReportCommand(id,changedBy, researcherReport, false, null));

                    return Results.Ok(result);
                })
            .WithName("ChangeCaseStatus");
        
        group.MapPatch("/{id:guid}", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] UpdateCaseRequestDto body, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new UpdateCaseDetailsCommand(id, body.Title, body.Description, actorId));
                    return Results.Ok(result);
                })
            .WithName("UpdateCaseDetails");

        group.MapPatch("/{id:guid}/requestFieldResearch", [Authorize(Roles = "Hakim")]
                async (Guid id, ClaimsPrincipal user, ISender mediator) =>
                {
                    var closedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new RequestResearchCaseCommand(id, closedBy));
                    return Results.Ok(result);
                })
            .WithName("RequestFieldResearchCase");

        // استعجال الحالة أو إلغاؤه من شاشة التفاصيل — الحكيم بس.
        group.MapPatch("/{id:guid}/urgency", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] SetCaseUrgencyRequestDto body, ClaimsPrincipal user, ISender mediator) =>
                {
                    var updatedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new SetCaseUrgencyCommand(id, body.IsUrgent, updatedBy));
                    return Results.Ok(result);
                })
            .WithName("SetCaseUrgency");

        // إيقاف نشر الحالة أو إرجاعه — الحكيم بس. الحالة بتفضل Published،
        // والعمود IsPublished هو اللي بيخليها تختفي من القوايم العامة.
        group.MapPatch("/{id:guid}/publish", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] SetCasePublishRequestDto body, ClaimsPrincipal user, ISender mediator) =>
                {
                    var updatedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new SetCasePublishCommand(id, body.IsPublished, updatedBy));
                    return Results.Ok(result);
                })
            .WithName("SetCasePublish");

        // لوحة «اللي يظهر للناس»: حجب اسم المستفيد و/أو بيانات التواصل — الحكيم بس.
        group.MapPatch("/{id:guid}/visibility", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] SetCaseVisibilityRequestDto body, ClaimsPrincipal user, ISender mediator) =>
                {
                    var updatedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(
                        new SetCaseVisibilityCommand(id, body.HideName, body.HideContact, updatedBy));
                    return Results.Ok(result);
                })
            .WithName("SetCaseVisibility");

        // استبدال صورة الحالة بالنسخة المطموسة: بيحفظ ملف جديد باسم جديد،
        // بيمسح الأصل من التخزين، وبيرجّع الرابط الجديد — الحكيم بس.
        group.MapPost("/{id:guid}/attachments/{attachmentId:guid}/replace", [Authorize(Roles = "Hakim")]
                async (Guid id, Guid attachmentId, IFormFile file, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var fileModel = new FileModel(file.OpenReadStream(), file.FileName, file.ContentType);
                    var result = await mediator.Send(
                        new ReplaceCaseAttachmentImageCommand(id, attachmentId, fileModel, actorId));
                    return Results.Ok(result);
                })
            .DisableAntiforgery()
            .WithName("ReplaceCaseAttachmentImage");

        // الصورة الأصلية قبل الطمس — الحكيم بس. الملف بيتقدّم كـ stream من نفس
        // التخزين، والمسار مبيطلعش في أي رد، فمفيش رابط للأصل يتنقل لحد تاني.
        group.MapGet("/{id:guid}/attachments/{attachmentId:guid}/original", [Authorize(Roles = "Hakim")]
                async (Guid id, Guid attachmentId, ICaseRepository caseRepository, IConfiguration config,
                    IWebHostEnvironment env, CancellationToken ct) =>
                {
                    var @case = await caseRepository.GetByIdAsync(id, ct);
                    var attachment = @case?.Attachments.FirstOrDefault(a => a.Id == attachmentId);

                    if (attachment == null || !attachment.HasOriginal)
                        return Results.NotFound();

                    var relative = attachment.OriginalFilePath!.TrimStart('/');
                    if (relative.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
                        relative = relative.Substring("uploads/".Length);

                    var root = UploadStorage.GetRoot(config, env.ContentRootPath);
                    var fullPath = UploadStorage.Resolve(root, relative);

                    if (fullPath == null || !File.Exists(fullPath))
                        return Results.NotFound();

                    var contentType = OriginalContentTypes.GetValueOrDefault(
                        Path.GetExtension(fullPath), "application/octet-stream");

                    return Results.File(fullPath, contentType, attachment.OriginalFileName, enableRangeProcessing: true);
                })
            .WithName("GetCaseOriginalAttachment");

        // ترتيب صور الحالة بالترتيب اللي الحكيم عايزه — الحكيم بس.
        // بياخد كل معرّفات الصور بالترتيب الجديد، والترتيب بيتحفظ على الصور نفسها.
        group.MapPut("/{id:guid}/attachments/order", [Authorize(Roles = "Hakim")]
                async (Guid id, [FromBody] ReorderCaseAttachmentsRequestDto body, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(
                        new ReorderCaseAttachmentsCommand(id, body.AttachmentIds, actorId));
                    return Results.Ok(result);
                })
            .WithName("ReorderCaseAttachments");

        // تعيين الصورة الافتراضية اللي بتظهر للحالة من برا (الكروت والقوايم) — الحكيم بس.
        // مستند الإثبات مرفوض كغلاف في الدومين نفسه.
        group.MapPatch("/{id:guid}/attachments/{attachmentId:guid}/default", [Authorize(Roles = "Hakim")]
                async (Guid id, Guid attachmentId, ClaimsPrincipal user, ISender mediator) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(
                        new SetDefaultCaseAttachmentCommand(id, attachmentId, actorId));
                    return result.IsSuccess
                        ? Results.Ok(result)
                        : Results.Json(result, statusCode: StatusCodes.Status400BadRequest);
                })
            .WithName("SetDefaultCaseAttachment");

        // إعادة تصنيف مرفق: صورة عرض (Display) أو مستند إثبات
        // (Evidence) — الحكيم بس، وبيصلح تصنيف المرفقات القديمة.
        group.MapPatch("/{id:guid}/attachments/{attachmentId:guid}/kind", [Authorize(Roles = "Hakim")]
                async (Guid id, Guid attachmentId, [FromBody] SetCaseAttachmentKindRequestDto body,
                    ClaimsPrincipal user, ISender mediator) =>
                {
                    if (!Enum.TryParse<CaseAttachmentKind>(body.Kind, true, out var kind)
                        || !Enum.IsDefined(kind))
                    {
                        return Results.Json(
                            Result.Failure("تصنيف المرفق لازم يكون Display أو Evidence."),
                            statusCode: StatusCodes.Status400BadRequest);
                    }

                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(
                        new SetCaseAttachmentKindCommand(id, attachmentId, kind, actorId));
                    return result.IsSuccess
                        ? Results.Ok(result)
                        : Results.Json(result, statusCode: StatusCodes.Status400BadRequest);
                })
            .WithName("SetCaseAttachmentKind");
    }

    // أنواع الملفات اللي ممكن يكون فيها الأصل المحفوظ
    private static readonly Dictionary<string, string> OriginalContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".pdf"] = "application/pdf"
    };

    // تحويل القضية للشكل العام: الحقول المسموح بها للزائر بس.
    // صاحب الحالة (createdBy) مابيتحطش هنا عن قصد: الرد ده للزائر، فبيرجع null.
    private static CasePublicDto ToPublic(CaseResponseDto c) => new(
        c.Id,
        c.Title,
        c.Description,
        c.TargetAmount,
        c.CollectedAmount,
        c.Status,
        c.CaseType,
        c.CreatedAt,
        c.LastModifiedAt,
        c.AttachmentUrls.ToList(),
        c.Items.Select(i => new CasePublicItemDto(
            i.Name, i.Description, i.Type,
            i.TargetAmount, i.PledgedAmount, i.FulfilledAmount, i.Status,
            i.ReservedAmount, i.RemainingAmount)).ToList(),
        c.Deadline,
        c.HideName,
        c.HideContact,
        c.FulfilledAt,
        DefaultImageUrl: c.DefaultImageUrl,
        Governorate: c.Governorate,
        Village: c.Village);
}
