using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

public static class PasswordComplexityPolicy
{
    public const int DefaultMinLength = 6;
    public const int HistoryRetentionCount = 5;

    public static void EnsureValid(string password, int minLength = DefaultMinLength)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < minLength)
        {
            throw new DomainRuleException("BR-PWD-LEN", $"يجب أن لا تقل كلمة المرور عن {minLength} خانات.");
        }
    }
}
