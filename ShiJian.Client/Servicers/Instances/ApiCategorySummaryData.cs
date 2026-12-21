using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Category;
using ShiJian.Client.Shared.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

public class ApiCategorySummaryData : ICategorySummaryData
{
    private readonly IShiJianApiClient _apiClient;

    public ApiCategorySummaryData(IShiJianApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<CategorySummaryModel> GetSummaryAsync(
        CategorySummaryKind kind,
        int categoryId,
        DateTime start,
        DateTime end,
        DateTime? prevStart = null,
        DateTime? prevEnd = null,
        CancellationToken cancellationToken = default)
    {
        return kind switch
        {
            CategorySummaryKind.App => _apiClient.GetAppCategorySummaryAsync(categoryId, start, end, prevStart, prevEnd, cancellationToken),
            CategorySummaryKind.Web => _apiClient.GetWebCategorySummaryAsync(categoryId, start, end, prevStart, prevEnd, cancellationToken),
            CategorySummaryKind.Unified => _apiClient.GetCategorySummaryAsync(categoryId, start, end, prevStart, prevEnd, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    public Task<List<CategoryMemberModel>> GetMembersAsync(
        CategorySummaryKind kind,
        int categoryId,
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken = default)
    {
        return kind switch
        {
            CategorySummaryKind.App => _apiClient.GetAppCategoryMembersAsync(categoryId, start, end, cancellationToken),
            CategorySummaryKind.Web => _apiClient.GetWebCategoryMembersAsync(categoryId, start, end, cancellationToken),
            CategorySummaryKind.Unified => _apiClient.GetCategoryMembersAsync(categoryId, start, end, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    public Task<EntityLifetimeStatsModel?> GetLifetimeStatsAsync(
        CategorySummaryKind kind,
        int categoryId,
        CancellationToken cancellationToken = default)
    {
        return kind switch
        {
            CategorySummaryKind.App => _apiClient.GetAppCategoryLifetimeStatsAsync(categoryId, cancellationToken),
            CategorySummaryKind.Web => _apiClient.GetWebCategoryLifetimeStatsAsync(categoryId, cancellationToken),
            CategorySummaryKind.Unified => _apiClient.GetCategoryLifetimeStatsAsync(categoryId, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}
