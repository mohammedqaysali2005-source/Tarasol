using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Api.Middleware;

/// <summary>
/// معالج الاستثناءات الموحّد لإرجاع استجابات ProblemDetails باللغة العربية دون تسريب تفاصيل تقنية في الإنتاج.
/// </summary>
public sealed class GlobalExceptionHandler(
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail, extensions) = MapException(exception);

        if (statusCode >= 500)
        {
            logger.LogError(exception, "Unhandled server exception at {Path}", httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning("Handled business/request exception ({StatusCode}) at {Path}: {Message}",
                statusCode, httpContext.Request.Path, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        if (extensions is not null)
        {
            foreach (var kvp in extensions)
            {
                problem.Extensions[kvp.Key] = kvp.Value;
            }
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    private (int StatusCode, string Title, string Detail, Dictionary<string, object?>? Extensions) MapException(Exception exception)
    {
        switch (exception)
        {
            case DomainRuleException domainEx:
                return (
                    StatusCodes.Status422UnprocessableEntity,
                    "مخالفة قاعدة عمل مؤسسية",
                    domainEx.Message,
                    new Dictionary<string, object?> { ["ruleCode"] = domainEx.RuleCode }
                );

            case ValidationException validationEx:
                var errors = validationEx.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
                return (
                    StatusCodes.Status400BadRequest,
                    "بيانات الإدخال غير صالحة",
                    "يرجى مراجعة الحقول المحددة وتصحيح الأخطاء.",
                    new Dictionary<string, object?> { ["errors"] = errors }
                );

            case UnauthorizedAccessException unauthEx:
                return (
                    StatusCodes.Status401Unauthorized,
                    "غير مصرح",
                    !string.IsNullOrWhiteSpace(unauthEx.Message) && unauthEx.Message.Contains("الجلسة", StringComparison.Ordinal)
                        ? unauthEx.Message
                        : "بيانات الدخول غير صحيحة",
                    null
                );

            case ForbiddenAccessException forbiddenEx:
                return (
                    StatusCodes.Status403Forbidden,
                    "ممنوع الوصول",
                    forbiddenEx.Message,
                    new Dictionary<string, object?> { ["ruleCode"] = forbiddenEx.RuleCode }
                );

            case AccountLockedException lockedEx:
                return (
                    StatusCodes.Status423Locked,
                    "الحساب مقفل مؤقتاً",
                    lockedEx.Message,
                    new Dictionary<string, object?> { ["retryAfterSeconds"] = lockedEx.RetryAfterSeconds }
                );

            case ConcurrencyConflictException:
            case Exception ex when ex.GetType().FullName == "Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException":
                return (
                    StatusCodes.Status409Conflict,
                    "تعارض في التحديث المتزامن",
                    "تم تعديل السجل من مستخدم آخر؛ يرجى تحديث البيانات وإعادة المحاولة.",
                    null
                );

            case NotFoundException notFoundEx:
                return (
                    StatusCodes.Status404NotFound,
                    "العنصر غير موجود",
                    notFoundEx.Message,
                    null
                );

            default:
                var detail = environment.IsDevelopment()
                    ? exception.Message
                    : "حدث خطأ غير متوقع أثناء معالجة الطلب.";
                return (
                    StatusCodes.Status500InternalServerError,
                    "خطأ داخلي في الخادم",
                    detail,
                    null
                );
        }
    }
}
