using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.ConfirmDelivery;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.DonateToFund;
using Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Features.Donations.Queries.GetDonorHistory;
using Tawasol.Application.Features.Donations.Queries.GetMyPledges;
using Tawasol.Domain.Enums;

namespace Tawasol.API.Endpoints;

public static class DonationEndpoints
{
    public static void MapDonationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/donations");

        // Existing Financial Donation
        group.MapPost("/", [Authorize] async (IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var amount = decimal.Parse(form["amount"]!);
            var caseIdStr = form["caseId"].ToString();
            Guid? caseId = string.IsNullOrEmpty(caseIdStr) ? null : Guid.Parse(caseIdStr);
            
            var file = form.Files.GetFile("proofImage");
            if (file == null) return Results.BadRequest("Proof image is required.");

            var fileModel = new FileModel(file.OpenReadStream(), file.FileName, file.ContentType);
            var command = new DonateCommand(donorId, amount, caseId, fileModel);
            
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .DisableAntiforgery();

        // In-Kind Pledge
        group.MapPost("/pledge", [Authorize] async ([FromBody] PledgeRequestDto request, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var command = new PledgeInKindDonationCommand(donorId, request.CaseId, request.CaseItemId,request.Quantity, request.Condition, request.EvidencePhotoUrl);
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .WithName("PledgeInKind");
        
        group.MapPost("/cancel-pledge", async ([FromBody] CancelPledgeInKindDonationCommand command, ClaimsPrincipal user, ISender mediator) =>
            {
                // if (!user.IsInRole("Hakim") && !user.IsInRole("Researcher") && !user.IsInRole("Admin"))
                //     return Results.Forbid();

                var result = await mediator.Send(command);
                return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
            })
            .RequireAuthorization();

        // Donate to General Fund
        group.MapPost("/fund", [Authorize] async (IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var amount = decimal.Parse(form["amount"]!);
            var isCaseId = Guid.TryParse(form["caseId"], out var caseId);
            var category = Enum.Parse<WalletCategory>(form["category"]!);
            
            var file = form.Files.GetFile("proofImage");
            if (file == null) return Results.BadRequest("Proof image is required.");

            var fileModel = new FileModel(file.OpenReadStream(), file.FileName, file.ContentType);
            var command = new DonateToFundCommand(donorId,caseId, amount, category, fileModel);
            
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithName("DonateToFund");

        // Confirm Delivery (Hakim/Researcher)
        group.MapPatch("/{caseItemId:guid}/confirm-delivery", [Authorize(Roles = "Hakim,Researcher")] async (Guid caseItemId, IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var lat = double.Parse(form["latitude"]!);
            var lon = double.Parse(form["longitude"]!);
            var deliveredQuantity = int.Parse(form["deliveredQuantity"]!);
            var proofFile = form.Files.GetFile("deliveryPhoto");

            if (proofFile == null) return Results.BadRequest("Delivery photo is required.");

            var fileModel = new FileModel(proofFile.OpenReadStream(), proofFile.FileName, proofFile.ContentType);
            var confirmedByUserId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var command = new ConfirmDeliveryCommand
            {
                CaseItemId = caseItemId,
                DeliveredQuantity = deliveredQuantity,
                Latitude = lat,
                Longitude = lon,
                DeliveryPhoto = fileModel,
                ConfirmedByUserId = confirmedByUserId
            };
            
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithName("ConfirmDelivery");

        group.MapPatch("/{id:guid}/verify", [Authorize(Roles = "Hakim")] async (Guid id, ISender mediator) =>
        {
            var result = await mediator.Send(new VerifyDonationCommand(id));
            return Results.Ok(result);
        })
        .WithName("VerifyDonation");

        group.MapPatch("/{id:guid}/reject", [Authorize(Roles = "Hakim")] async (Guid id, ISender mediator) =>
        {
            var result = await mediator.Send(new RejectDonationCommand(id));
            return Results.Ok(result);
        })
        .WithName("RejectDonation");

        group.MapGet("/my-history", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetDonorHistoryQuery(donorId));
            return Results.Ok(result);
        })
        .WithName("GetMyDonationHistory");
        
        group.MapGet("/my-pledges", [Authorize] async (ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            
            if (string.IsNullOrEmpty(userIdClaim))
                return Results.Unauthorized();

            var userId = Guid.Parse(userIdClaim);
            
            var result = await mediator.Send(new GetMyPledgesQuery(userId), ct);
            
            return Results.Ok(result);
        });
    }
}
