using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using ShiJian.Client.Shared.Librarys;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Category;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;

namespace ShiJian.Client.Librarys.Api;

public class ShiJianApiClient : IShiJianApiClient
{
    private readonly HttpClient _httpClient;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = ShiJianApiJsonContext.Default
    };

    public ShiJianApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task<TResponse> GetAsync<TResponse>(string url, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var result = JsonSerializer.Deserialize<ApiResponse<TResponse>>(json, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
        return result.Data!;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task PostAsync<TRequest>(string url, TRequest request)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync(url, content);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task<TResponse> PostAsync<TResponse, TRequest>(string url, TRequest request)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync(url, content);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse<TResponse>>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
        return result.Data!;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task<TResponse> PostEmptyAsync<TResponse>(string url)
    {
        using var response = await _httpClient.PostAsync(url, null);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse<TResponse>>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
        return result.Data!;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task PutAsync<TRequest>(string url, TRequest request)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PutAsync(url, content);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task<TResponse> PutAsync<TResponse, TRequest>(string url, TRequest request)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PutAsync(url, content);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse<TResponse>>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
        return result.Data!;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private async Task DeleteAsync(string url)
    {
        using var response = await _httpClient.DeleteAsync(url);
        response.EnsureSuccessStatusCode();
        var responseJson = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<ApiResponse>(responseJson, JsonOptions);
        if (result == null) throw new InvalidOperationException("Empty response");
        if (result.Code != 0) throw new InvalidOperationException(result.Message);
    }


    public async Task<bool> HealthCheckAsync()
    {
        try
        {
            using var response = await _httpClient.GetAsync("api/health");
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    // AppTimer
    public async Task UpdateAppDurationAsync(string processName, int duration, DateTime startDateTime)
    {
        await PostAsync("api/apptimer/duration", new UpdateAppDurationRequest
        {
            ProcessName = processName,
            Duration = duration,
            StartDateTime = startDateTime.ToUniversalTime()
        });
    }

    // AppData
    public Task<List<AppModel>> GetAllAppsAsync() => GetAsync<List<AppModel>>("api/appdata");
    public Task<AppModel?> GetAppAsync(int id) => GetAsync<AppModel?>($"api/appdata/{id}");
    public Task<AppModel?> GetAppByNameAsync(string name) => GetAsync<AppModel?>($"api/appdata/by-name/{Uri.EscapeDataString(name)}");

    public async Task<AppModel> CreateAppAsync(AppModel app)
    {
        return await PostAsync<AppModel, CreateAppRequest>("api/appdata", new CreateAppRequest
        {
            Name = app.Name,
            Description = app.Description,
            File = app.File,
            IconFile = app.IconFile,
            CategoryID = app.CategoryID
        });
    }

    public async Task UpdateAppAsync(AppModel app)
    {
        await PutAsync<UpdateAppRequest>($"api/appdata/{app.ID}", new UpdateAppRequest
        {
            ID = app.ID,
            Name = app.Name,
            Alias = app.Alias,
            Description = app.Description,
            File = app.File,
            IconFile = app.IconFile,
            CategoryID = app.CategoryID,
            TotalTime = app.TotalTime
        });
    }

    public Task<List<AppModel>> GetAppsByCategoryAsync(int categoryId) =>
        GetAsync<List<AppModel>>($"api/appdata/by-category/{categoryId}");

    // Category
    public Task<List<CategoryModel>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<CategoryModel>>("api/category", cancellationToken);

    public Task<CategoryModel?> GetCategoryAsync(int id, CancellationToken cancellationToken = default) =>
        GetAsync<CategoryModel?>($"api/category/{id}", cancellationToken);

    public async Task<CategoryModel> CreateCategoryAsync(CategoryModel category)
    {
        return await PostAsync<CategoryModel, CreateCategoryRequest>("api/category", new CreateCategoryRequest
        {
            Name = category.Name,
            IconFile = category.IconFile,
            Color = category.Color,
            IsDirectoryMatch = category.IsDirectoryMatch,
            Directories = category.Directories,
            IsUrlMatch = category.IsUrlMatch,
            UrlPatterns = category.UrlPatterns
        });
    }

    public async Task UpdateCategoryAsync(CategoryModel category)
    {
        await PutAsync<UpdateCategoryRequest>($"api/category/{category.ID}", new UpdateCategoryRequest
        {
            ID = category.ID,
            Name = category.Name,
            IconFile = category.IconFile,
            Color = category.Color,
            IsDirectoryMatch = category.IsDirectoryMatch,
            Directories = category.Directories,
            IsUrlMatch = category.IsUrlMatch,
            UrlPatterns = category.UrlPatterns
        });
    }

    public Task<CategoryModel> RestoreSystemCategoryAsync(int id) =>
        PostEmptyAsync<CategoryModel>($"api/category/{id}/restore");

    public Task DeleteCategoryAsync(int id) => DeleteAsync($"api/category/{id}");

    public Task<int> ApplyDirectoryMatchAsync(string[]? patterns = null)
    {
        return PostAsync<int, ApplyMatchRequest>("api/category/apply-directory-match", new ApplyMatchRequest { Patterns = patterns });
    }

    public Task<int> ApplyAutoClassifyAsync() =>
        PostEmptyAsync<int>("api/category/apply-auto-classify");

    public Task<CategorySummaryModel> GetCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default) =>
        GetAsync<CategorySummaryModel>(
            TzQuery(SummaryQuery($"api/category/{categoryId}/summary", start, end, prevStart, prevEnd)),
            cancellationToken);

    public Task<CategorySummaryModel> GetAppCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default) =>
        GetAsync<CategorySummaryModel>(
            TzQuery(SummaryQuery($"api/category/app/{categoryId}/summary", start, end, prevStart, prevEnd)),
            cancellationToken);

    public Task<CategorySummaryModel> GetWebCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default) =>
        GetAsync<CategorySummaryModel>(
            TzQuery(SummaryQuery($"api/category/web/{categoryId}/summary", start, end, prevStart, prevEnd)),
            cancellationToken);

    private static string SummaryQuery(string basePath, DateTime start, DateTime end, DateTime? prevStart, DateTime? prevEnd)
    {
        var s = $"?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}";
        if (prevStart.HasValue && prevEnd.HasValue)
        {
            s += $"&prevStart={Uri.EscapeDataString(prevStart.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}&prevEnd={Uri.EscapeDataString(prevEnd.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}";
        }
        return basePath + s;
    }

    public Task<List<CategoryMemberModel>> GetCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<CategoryMemberModel>>(
            TzQuery(SummaryQuery($"api/category/{categoryId}/members", start, end, null, null)),
            cancellationToken);

    public Task<List<CategoryMemberModel>> GetAppCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<CategoryMemberModel>>(
            TzQuery(SummaryQuery($"api/category/app/{categoryId}/members", start, end, null, null)),
            cancellationToken);

    public Task<List<CategoryMemberModel>> GetWebCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<CategoryMemberModel>>(
            TzQuery(SummaryQuery($"api/category/web/{categoryId}/members", start, end, null, null)),
            cancellationToken);

    // Data
    private static string TzQuery(string url)
    {
        var sep = url.Contains('?') ? "&" : "?";
        return $"{url}{sep}timezone={Uri.EscapeDataString(TimeZoneHelper.GetIanaTimeZoneId())}";
    }

    public Task<List<DailyLogModel>> GetDateRangeLogListAsync(DateTime start, DateTime end, int take = -1, int skip = -1, CancellationToken cancellationToken = default) =>
        GetAsync<List<DailyLogModel>>(TzQuery($"api/data/range?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}&take={take}&skip={skip}"), cancellationToken);

    public Task<List<DailyLogModel>> GetProcessMonthLogListAsync(int appId, DateTime month, CancellationToken cancellationToken = default) =>
        GetAsync<List<DailyLogModel>>(TzQuery($"api/data/process-month?appId={appId}&month={Uri.EscapeDataString(month.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task ClearAppDataAsync(int appId, DateTime? month = null) =>
        DeleteAsync(month.HasValue
            ? TzQuery($"api/data/clear/{appId}?month={Uri.EscapeDataString(month.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}")
            : TzQuery($"api/data/clear/{appId}"));

    public Task ClearRangeAsync(DateTime start, DateTime end) =>
        DeleteAsync(TzQuery($"api/data/clear-range?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"));

    public Task<List<HoursLogModel>> GetTimeRangeLogListAsync(DateTime time, CancellationToken cancellationToken = default) =>
        GetAsync<List<HoursLogModel>>(TzQuery($"api/data/time-range?time={Uri.EscapeDataString(time.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<HoursLogModel>> GetHoursRangeLogListAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<HoursLogModel>>(TzQuery($"api/data/hours-range?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<AppSessionModel>> GetAppSessionsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<AppSessionModel>>(TzQuery($"api/data/sessions?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<ActivityDayDataModel> GetActivityDayAsync(DateTime date, CancellationToken cancellationToken = default) =>
        GetAsync<ActivityDayDataModel>(
            TzQuery($"api/activity/day?date={Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}"), cancellationToken);

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<ActivityEditsStateDataModel> SaveActivityEditsAsync(
        DateTime date,
        long expectedRevision,
        List<ActivityEditGroupDataModel> groups,
        CancellationToken cancellationToken = default)
    {
        var req = new SaveActivityEditsRequest
        {
            Timezone = TimeZoneHelper.GetIanaTimeZoneId(),
            ExpectedRevision = expectedRevision,
            Groups = groups
        };
        var json = JsonSerializer.Serialize(req, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PutAsync(
            $"api/activity/day/{Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}/edits",
            content,
            cancellationToken);
        return await ReadApiDataOrThrowAsync<ActivityEditsStateDataModel>(response);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<ActivityEditsStateDataModel> UndoActivityEditsAsync(
        DateTime date,
        long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        var req = new UndoActivityEditsRequest
        {
            Timezone = TimeZoneHelper.GetIanaTimeZoneId(),
            ExpectedRevision = expectedRevision
        };
        var json = JsonSerializer.Serialize(req, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync(
            $"api/activity/day/{Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}/edits/undo",
            content,
            cancellationToken);
        return await ReadApiDataOrThrowAsync<ActivityEditsStateDataModel>(response);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<ActivityEditsStateDataModel> ResetActivityEditsAsync(
        DateTime date,
        long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        var url = TzQuery(
            $"api/activity/day/{Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}/edits?expectedRevision={expectedRevision}");
        using var response = await _httpClient.DeleteAsync(url, cancellationToken);
        return await ReadApiDataOrThrowAsync<ActivityEditsStateDataModel>(response);
    }

    public Task<List<WindowTitleSegmentDataModel>> GetActivityTitlesAsync(
        DateTime date,
        CancellationToken cancellationToken = default) =>
        GetAsync<List<WindowTitleSegmentDataModel>>(
            TzQuery($"api/activity/titles?date={Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}"),
            cancellationToken);

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<WindowTitlePreviewResponse> PreviewWindowTitleRedactionAsync(
        WindowTitlePreviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync("api/activity/titles/preview", content, cancellationToken);
        return await ReadApiDataOrThrowAsync<WindowTitlePreviewResponse>(response);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<ClearWindowTitlesResponse> ClearWindowTitlesAsync(
        DateTime? start = null,
        DateTime? end = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = start.HasValue && end.HasValue
            ? TzQuery($"api/activity/titles?start={Uri.EscapeDataString(start.Value.ToString("yyyy-MM-dd"))}&end={Uri.EscapeDataString(end.Value.ToString("yyyy-MM-dd"))}")
            : "api/activity/titles";
        using var response = await _httpClient.DeleteAsync(baseUrl, cancellationToken);
        return await ReadApiDataOrThrowAsync<ClearWindowTitlesResponse>(response);
    }

    public Task<ActivityInsightsDataModel> GetActivityInsightsAsync(DateTime endDate, int days = 7, CancellationToken cancellationToken = default) =>
        GetAsync<ActivityInsightsDataModel>(
            TzQuery($"api/activity/insights?endDate={Uri.EscapeDataString(endDate.ToString("yyyy-MM-dd"))}&days={days}"), cancellationToken);

    public Task<AiBehaviorFeaturePackModel> GetAiFeaturePackAsync(
        string kind,
        DateTime date,
        int days = 7,
        CancellationToken cancellationToken = default) =>
        GetAsync<AiBehaviorFeaturePackModel>(
            TzQuery($"api/activity/ai/features?kind={Uri.EscapeDataString(kind)}&date={Uri.EscapeDataString(date.ToString("yyyy-MM-dd"))}&days={days}"),
            cancellationToken);

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<AiInsightReportDataModel?> GetAiReportAsync(
        string reportKey,
        CancellationToken cancellationToken = default)
    {
        var url = $"api/activity/ai/report?key={Uri.EscapeDataString(reportKey)}";
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        return await ReadApiDataOrThrowAsync<AiInsightReportDataModel?>(response);
    }

    public Task<List<AiInsightReportDataModel>> ListAiReportsAsync(
        string? kind = null,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var query = string.IsNullOrWhiteSpace(kind)
            ? $"api/activity/ai/reports?limit={limit}"
            : $"api/activity/ai/reports?kind={Uri.EscapeDataString(kind.Trim())}&limit={limit}";
        return GetAsync<List<AiInsightReportDataModel>>(query, cancellationToken);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    public async Task<AiInsightReportDataModel> SaveAiReportAsync(
        SaveAiInsightReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PutAsync("api/activity/ai/report", content, cancellationToken);
        return await ReadApiDataOrThrowAsync<AiInsightReportDataModel>(response);
    }

    public Task<double[]> GetRangeTotalDataAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<double[]>(TzQuery($"api/data/range-total?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<double[]> GetMonthTotalDataAsync(DateTime year, CancellationToken cancellationToken = default) =>
        GetAsync<double[]>(TzQuery($"api/data/month-total?year={Uri.EscapeDataString(year.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<int> GetDateRangeAppCountAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<int>(TzQuery($"api/data/range-app-count?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetCategoryHoursDataAsync(DateTime date, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/category-hours?date={Uri.EscapeDataString(date.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetCategoryRangeDataAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/category-range?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetCategoryYearDataAsync(DateTime date, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/category-year?date={Uri.EscapeDataString(date.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetAppDayDataAsync(int appId, DateTime date, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/app-day?appId={appId}&date={Uri.EscapeDataString(date.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetAppRangeDataAsync(int appId, DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/app-range?appId={appId}&start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetAppYearDataAsync(int appId, DateTime date, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/data/app-year?appId={appId}&date={Uri.EscapeDataString(date.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<ExportDataResult> GetExportDataAsync(DateTime start, DateTime end) =>
        GetAsync<ExportDataResult>(TzQuery($"api/data/export?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"));

    // WebData
    public async Task AddUrlBrowseTimeAsync(string url, string? title, int duration, DateTime? dateTime = null)
    {
        await PostAsync("api/webdata/browse-time", new AddUrlBrowseTimeRequest
        {
            Url = url,
            Title = title,
            Duration = duration,
            DateTime = dateTime?.ToUniversalTime()
        });
    }

    public Task<List<WebSiteModel>> GetWebSitesAsync(int? categoryId = null, CancellationToken cancellationToken = default) =>
        GetAsync<List<WebSiteModel>>(categoryId.HasValue ? $"api/webdata/sites?categoryId={categoryId}" : "api/webdata/sites", cancellationToken);

    public Task<List<WebSiteCategoryModel>> GetWebSiteCategoriesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<WebSiteCategoryModel>>("api/webdata/categories", cancellationToken);

    public Task<WebSiteCategoryModel> CreateWebSiteCategoryAsync(WebSiteCategoryModel data) =>
        PostAsync<WebSiteCategoryModel, WebSiteCategoryModel>("api/webdata/categories", data);

    public Task UpdateWebSiteCategoryAsync(WebSiteCategoryModel data) =>
        PutAsync<WebSiteCategoryModel>($"api/webdata/categories/{data.ID}", data);

    public Task DeleteWebSiteCategoryAsync(int id) =>
        DeleteAsync($"api/webdata/categories/{id}");

    public Task<WebSiteModel?> GetWebSiteAsync(int id) =>
        GetAsync<WebSiteModel?>($"api/webdata/sites/{id}");

    public Task<WebSiteModel?> GetWebSiteByDomainAsync(string domain) =>
        GetAsync<WebSiteModel?>($"api/webdata/site-by-domain?domain={HttpUtility.UrlEncode(domain)}");

    public Task<WebSiteModel?> UpdateWebSiteAsync(WebSiteModel website) =>
        PutAsync<WebSiteModel?, WebSiteModel>($"api/webdata/sites/{website.ID}", website);

    public Task UpdateWebSitesCategoryAsync(int[] siteIds, int categoryId) =>
        PostAsync<UpdateSitesCategoryRequest>("api/webdata/update-sites-category", new UpdateSitesCategoryRequest { SiteIds = siteIds, CategoryId = categoryId });

    public Task<List<WebSiteModel>> GetUnSetCategoryWebSitesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<WebSiteModel>>("api/webdata/unset-category-sites", cancellationToken);

    public Task ClearWebDataAsync(DateTime? start = null, DateTime? end = null, int? siteId = null)
    {
        var query = new List<string>();
        if (start.HasValue) query.Add($"start={Uri.EscapeDataString(start.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}");
        if (end.HasValue) query.Add($"end={Uri.EscapeDataString(end.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}");
        if (siteId.HasValue) query.Add($"siteId={siteId}");
        var qs = query.Count > 0 ? "?" + string.Join("&", query) : string.Empty;
        return DeleteAsync(TzQuery($"api/webdata/clear{qs}"));
    }

    public Task<List<WebSiteModel>> GetDateRangeWebSiteListAsync(DateTime start, DateTime end, int take = 0, int skip = -1, bool isTime = false, CancellationToken cancellationToken = default) =>
        GetAsync<List<WebSiteModel>>(TzQuery($"api/webdata/range?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}&take={take}&skip={skip}&isTime={isTime}"), cancellationToken);

    public Task<int> GetWebSitesCountAsync(int categoryId) =>
        GetAsync<int>($"api/webdata/sites-count?categoryId={categoryId}");

    public Task<List<InfrastructureDataModel>> GetCategoriesStatisticsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<InfrastructureDataModel>>(TzQuery($"api/webdata/categories-statistics?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<InfrastructureDataModel>> GetBrowseDataStatisticsAsync(DateTime start, DateTime end, int siteId = 0, CancellationToken cancellationToken = default) =>
        GetAsync<List<InfrastructureDataModel>>(TzQuery($"api/webdata/browse-statistics?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}&siteId={siteId}"), cancellationToken);

    public Task<List<ColumnDataModel>> GetBrowseDataByCategoryStatisticsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<ColumnDataModel>>(TzQuery($"api/webdata/browse-category-statistics?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<int> GetBrowseDurationTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<int>(TzQuery($"api/webdata/browse-duration-total?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<int> GetBrowseSitesTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<int>(TzQuery($"api/webdata/browse-sites-total?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<int> GetBrowsePagesTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<int>(TzQuery($"api/webdata/browse-pages-total?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<List<WebBrowseLogModel>> GetBrowseLogListAsync(DateTime start, DateTime end, int siteId = 0, CancellationToken cancellationToken = default) =>
        GetAsync<List<WebBrowseLogModel>>(TzQuery($"api/webdata/browse-log-list?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}&siteId={siteId}"), cancellationToken);

    public Task<List<WebSiteModel>> GetWebSiteLogListAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default) =>
        GetAsync<List<WebSiteModel>>(TzQuery($"api/webdata/site-log-list?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"), cancellationToken);

    public Task<WebExportDataResult> GetWebExportDataAsync(DateTime start, DateTime end) =>
        GetAsync<WebExportDataResult>(TzQuery($"api/webdata/export?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}"));

    public Task<int> ApplyUrlMatchAsync(string[]? patterns = null)
    {
        return PostAsync<int, ApplyMatchRequest>("api/webdata/apply-url-match", new ApplyMatchRequest { Patterns = patterns });
    }

    // ---------------------------------------------------------------- Entity（N2）

    public Task<EntityListModel> GetEntityListAsync(DateTime start, DateTime end, bool browserMerged, CancellationToken cancellationToken = default) =>
        GetAsync<EntityListModel>(
            TzQuery($"api/entity/list?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&browserMerged={(browserMerged ? "true" : "false")}"),
            cancellationToken);

    public Task<EntityHoursModel> GetEntityHoursAsync(DateTime start, DateTime end, string buckets, bool browserMerged, CancellationToken cancellationToken = default) =>
        GetAsync<EntityHoursModel>(
            TzQuery($"api/entity/hours?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&buckets={Uri.EscapeDataString(buckets)}" +
                    $"&browserMerged={(browserMerged ? "true" : "false")}"),
            cancellationToken);

    public Task<EntitySummaryModel> GetEntitySummaryAsync(DateTime start, DateTime end, bool browserMerged, CancellationToken cancellationToken = default) =>
        GetAsync<EntitySummaryModel>(
            TzQuery($"api/entity/summary?start={Uri.EscapeDataString(start.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&end={Uri.EscapeDataString(end.ToString("yyyy-MM-ddTHH:mm:ss"))}" +
                    $"&browserMerged={(browserMerged ? "true" : "false")}"),
            cancellationToken);

    public Task<List<BrowserOptionModel>> GetEntityBrowsersAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<BrowserOptionModel>>("api/entity/browsers", cancellationToken);

    public Task<MergeGroupListModel> GetEntityMergeGroupsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<MergeGroupListModel>("api/entity/merge-groups", cancellationToken);

    public Task<MergeGroupModel> CreateEntityMergeGroupAsync(string name, string primaryRef, IReadOnlyList<string> members) =>
        PostAsync<MergeGroupModel, EntityCreateGroupRequest>("api/entity/merge-groups/create",
            new EntityCreateGroupRequest
            {
                Name = name,
                PrimaryRef = primaryRef,
                Members = [.. members]
            });

    public Task<MergeGroupModel> UpdateEntityMergeGroupAsync(int groupId, string? name = null, string? primaryRef = null, IReadOnlyList<string>? members = null) =>
        PostAsync<MergeGroupModel, EntityUpdateGroupRequest>("api/entity/merge-groups/update",
            new EntityUpdateGroupRequest
            {
                GroupId = groupId,
                Name = name,
                PrimaryRef = primaryRef,
                Members = members != null ? [.. members] : null
            });

    public Task DissolveEntityMergeGroupAsync(int groupId) =>
        PostAsync<EntityGroupRequest>("api/entity/merge-groups/dissolve", new EntityGroupRequest { GroupId = groupId });

    public Task RenameEntityMergeGroupAsync(int groupId, string name) =>
        PostAsync<EntityRenameRequest>("api/entity/merge-groups/rename",
            new EntityRenameRequest { GroupId = groupId, Name = name });

    public Task RestoreEntityMergeGroupsAsync() =>
        PostAsync<EntityRestoreRequest>("api/entity/merge-groups/restore", new EntityRestoreRequest());

    // ---------------------------------------------------------------- Backup & WebDAV（N15）

    public async Task<(byte[] Data, string SuggestedFileName)> ExportBackupAsync(bool includeIcons = true, string? appVersion = null)
    {
        var ver = Uri.EscapeDataString(appVersion ?? AppVersionHelper.GetDisplayVersion());
        var url = $"api/data/backup/export?includeIcons={(includeIcons ? "true" : "false")}&appVersion={ver}";
        using var response = await _httpClient.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(await ReadErrorMessageAsync(response));
        }

        var bytes = await response.Content.ReadAsByteArrayAsync();
        var suggested = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? $"ShiJian_backup_{DateTime.Now:yyyyMMdd_HHmmss}.shijian-backup";
        return (bytes, suggested);
    }

    public async Task<BackupInspectResult> InspectBackupAsync(byte[] archiveBytes)
    {
        using var content = new ByteArrayContent(archiveBytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        using var response = await _httpClient.PostAsync("api/data/backup/inspect", content);
        return await ReadApiDataOrThrowAsync<BackupInspectResult>(response);
    }

    public async Task<BackupImportResult> ImportBackupAsync(byte[] archiveBytes, string mode = "merge")
    {
        using var content = new ByteArrayContent(archiveBytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        var url = $"api/data/backup/import?mode={Uri.EscapeDataString(mode)}";
        using var response = await _httpClient.PostAsync(url, content);
        return await ReadApiDataOrThrowAsync<BackupImportResult>(response);
    }

    public Task<List<RollbackItem>> GetBackupRollbacksAsync() =>
        GetAsync<List<RollbackItem>>("api/data/backup/rollbacks");

    public async Task<BackupImportResult> RollbackBackupAsync(string fileName)
    {
        var json = JsonSerializer.Serialize(new RollbackRequest { FileName = fileName }, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync("api/data/backup/rollback", content);
        return await ReadApiDataOrThrowAsync<BackupImportResult>(response);
    }

    public async Task<WebDavTestResult> TestWebDavAsync(WebDavTestRequest request)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync("api/webdav/test", content);
        return await ReadApiDataOrThrowAsync<WebDavTestResult>(response);
    }

    public async Task<WebDavSyncResult> SyncWebDavAsync(bool? mergeOnSync = null, string? appVersion = null)
    {
        var req = new WebDavSyncRequest
        {
            MergeOnSync = mergeOnSync,
            AppVersion = appVersion ?? AppVersionHelper.GetDisplayVersion()
        };
        var json = JsonSerializer.Serialize(req, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync("api/webdav/sync", content);
        return await ReadApiDataOrThrowAsync<WebDavSyncResult>(response);
    }

    public async Task<List<RemoteBackupItem>> GetWebDavBackupsAsync()
    {
        using var response = await _httpClient.GetAsync("api/webdav/backups");
        return await ReadApiDataOrThrowAsync<List<RemoteBackupItem>>(response);
    }

    public async Task<BackupImportResult> RestoreWebDavBackupAsync(string fileName, string mode = "merge")
    {
        var req = new WebDavRestoreRequest { FileName = fileName, Mode = mode };
        var json = JsonSerializer.Serialize(req, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync("api/webdav/restore", content);
        return await ReadApiDataOrThrowAsync<BackupImportResult>(response);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private static async Task<TResponse> ReadApiDataOrThrowAsync<TResponse>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ApiResponse<TResponse>>(json, JsonOptions);
                if (parsed != null)
                {
                    if (parsed.Code != 0)
                        throw new InvalidOperationException(string.IsNullOrWhiteSpace(parsed.Message) ? $"HTTP {(int)response.StatusCode}" : parsed.Message);
                    if (response.IsSuccessStatusCode)
                        return parsed.Data!;
                }
            }
            catch (JsonException)
            {
                // 非 JSON 错误体按 HTTP 状态回退
            }
        }

        response.EnsureSuccessStatusCode();
        throw new InvalidOperationException("Empty response");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("AOT", "IL3050")]
    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ApiResponse>(body, JsonOptions);
                if (!string.IsNullOrWhiteSpace(parsed?.Message))
                    return parsed.Message;
            }
            catch (JsonException)
            {
            }
        }
        return $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
    }

}
