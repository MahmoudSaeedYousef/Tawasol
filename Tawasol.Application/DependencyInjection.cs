using System.Reflection;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Tawasol.Application.Common.Behaviors;
using Tawasol.Application.Features.Notifications.ReviewQueue;

namespace Tawasol.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddAutoMapper(assembly);
        services.AddValidatorsFromAssembly(assembly);

        // إشعارات طوابير المراجعة المجمّعة للحكيم والباحث: الخدمة scoped
        // مع وحدة العمل، وذاكرة الـpush المجمّع singleton على مستوى التطبيق.
        services.AddScoped<IReviewQueueNotifier, ReviewQueueNotifier>();
        services.AddSingleton<ReviewQueuePushState>();
        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
