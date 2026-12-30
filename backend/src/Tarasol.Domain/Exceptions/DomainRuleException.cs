namespace Tarasol.Domain.Exceptions;

/// <summary>
/// استثناء قاعدة عمل مؤسسية ملزمة (BR-01..BR-11).
/// </summary>
public class DomainRuleException : Exception
{
    public string RuleCode { get; }

    public DomainRuleException(string ruleCode, string message) : base(message)
    {
        RuleCode = ruleCode;
    }
}
