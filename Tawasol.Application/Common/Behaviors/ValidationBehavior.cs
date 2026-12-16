using FluentValidation;
using MediatR;
using Tawasol.Application.Common.Exceptions;

namespace Tawasol.Application.Common.Behaviors;

public class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (validators.Any())
        {
            var context = new ValidationContext<TRequest>(request);

            var validationResults = await Task.WhenAll(
                validators.Select(v => v.ValidateAsync(context, cancellationToken)));

            var failures = validationResults
                .Where(r => r.Errors.Any())
                .SelectMany(r => r.Errors)
                .ToList();

            if (failures.Any())
            {
                // استثناء التطبيق نفسه، وهو اللي ExceptionHandlingMiddleware
                // بيمسكه وبيحوّله 400 بالرسائل العربية. قبل كده كان بيترمي
                // FluentValidation.ValidationException فبيعدي من الـmiddleware
                // وبيطلع 500 والمستخدم ما يشوفش سبب الرفض.
                throw new ValidationException(failures);
            }
        }

        return await next();
    }
}
