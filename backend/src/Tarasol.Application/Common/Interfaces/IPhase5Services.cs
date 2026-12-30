using Tarasol.Domain.Enums;

namespace Tarasol.Application.Common.Interfaces;

public interface ISequenceNumberGenerator
{
    Task<(int SequenceNumber, string RegistryNumber)> NextRegistryNumberAsync(
        short hijriYear,
        CorrespondenceDirection direction,
        SecrecyLevel secrecyLevel,
        CancellationToken cancellationToken = default);
}

public interface IHijriClockService
{
    Task<(short ActiveHijriYear, string TodayHijriIso, DateTimeOffset ServerUtcNow, IReadOnlySet<DateOnly> Holidays)> GetCalendarContextAsync(
        CancellationToken cancellationToken = default);

    Task<string> ToHijriIsoAsync(DateTimeOffset utcTime, CancellationToken cancellationToken = default);
}
