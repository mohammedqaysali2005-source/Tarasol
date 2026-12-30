namespace Tarasol.Application.Common.Interfaces;

public interface IFiscalSequenceManager
{
    Task EnsureYearSequencesAsync(short hijriYear, CancellationToken cancellationToken = default);
}
