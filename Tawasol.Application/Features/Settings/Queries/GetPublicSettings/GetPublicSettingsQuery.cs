using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Settings.Queries.GetPublicSettings;

// التواصل والأسماء اللي التطبيق بيقراها. بلا auth: مفيش فيها أي بيانات مستخدم.
public record GetPublicSettingsQuery : IRequest<Result<PublicSettingsDto>>;
