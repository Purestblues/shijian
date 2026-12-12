using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Shared.Models.Entity;

namespace ShiJian.Client.Servicers.Interfaces;

public sealed record AiInsightEnsureResult(
    AiBehaviorFeaturePackModel Features,
    AiInsightReportDataModel? Report,
    bool GeneratedFresh,
    string? ErrorMessage);

public interface IAiInsightScheduler
{
    event EventHandler<AiInsightReportDataModel>? ReportUpdated;

    void Start();
    void Stop();

    Task<AiInsightEnsureResult> EnsureDailyReportAsync(
        DateTime date,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    Task<AiInsightEnsureResult> EnsureWeeklyReportAsync(
        DateTime endDate,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    Task<List<AiInsightReportDataModel>> ListReportsAsync(
        string? kind = null,
        int limit = 20,
        CancellationToken cancellationToken = default);
}
