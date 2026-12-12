using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Shared.Models.Config;

namespace ShiJian.Client.Servicers.Interfaces;

public enum AiTaskKind
{
    DailySummary,
    DeepReport,
    ConnectionTest
}

public sealed record AiGenerationResult(
    string Content,
    string EngineId,
    string EngineName,
    string EngineKind,
    bool UsedFallback);

public sealed record AiConnectionTestResult(
    bool Success,
    string Message,
    long LatencyMs);

public interface IAiReviewService
{
    IReadOnlyList<AiEngineProfileModel> ResolveEngineChain(AiReviewModel config, AiTaskKind taskKind);

    Task<AiGenerationResult> GenerateAsync(
        AiReviewModel config,
        AiTaskKind taskKind,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default);

    Task<AiConnectionTestResult> TestEngineAsync(
        AiEngineProfileModel engine,
        string? overrideApiKey = null,
        CancellationToken cancellationToken = default);

    Task<string> GenerateSummaryAsync(
        AiReviewModel config,
        string sanitizedPayload,
        CancellationToken cancellationToken = default);
}
