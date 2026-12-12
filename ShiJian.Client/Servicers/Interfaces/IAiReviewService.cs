using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Shared.Models.Config;

namespace ShiJian.Client.Servicers.Interfaces;

public interface IAiReviewService
{
    Task<string> GenerateSummaryAsync(
        AiReviewModel config,
        string sanitizedPayload,
        CancellationToken cancellationToken = default);
}
