namespace Tarasol.Application.Common.Exceptions;

public sealed class NotFoundException(string entityName, object key)
    : Exception($"العنصر المطلوب ({entityName}: {key}) غير موجود.");

public sealed class ForbiddenAccessException(string ruleCode, string message)
    : Exception(message)
{
    public string RuleCode { get; } = ruleCode;
}

public sealed class AccountLockedException(int retryAfterSeconds, string message = "تم قفل الحساب مؤقتاً بعد 5 محاولات دخول غير صحيحة.")
    : Exception(message)
{
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
}

public sealed class ConcurrencyConflictException(string message = "تم تعديل السجل من مستخدم آخر؛ يرجى تحديث البيانات وإعادة المحاولة.")
    : Exception(message);
