using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Category;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;

namespace ShiJian.Client.Librarys.Api;

public interface IShiJianApiClient
{
    // AppTimer
    Task UpdateAppDurationAsync(string processName, int duration, DateTime startDateTime);

    // AppData
    Task<List<AppModel>> GetAllAppsAsync();
    Task<AppModel?> GetAppAsync(int id);
    Task<AppModel?> GetAppByNameAsync(string name);
    Task<AppModel> CreateAppAsync(AppModel app);
    Task UpdateAppAsync(AppModel app);
    Task<List<AppModel>> GetAppsByCategoryAsync(int categoryId);

    // Category
    Task<List<CategoryModel>> GetCategoriesAsync(CancellationToken cancellationToken = default);
    Task<CategoryModel?> GetCategoryAsync(int id, CancellationToken cancellationToken = default);
    Task<CategoryModel> CreateCategoryAsync(CategoryModel category);
    Task UpdateCategoryAsync(CategoryModel category);
    Task<CategoryModel> RestoreSystemCategoryAsync(int id);
    Task DeleteCategoryAsync(int id);
    Task<int> ApplyDirectoryMatchAsync(string[]? patterns = null);
    Task<int> ApplyAutoClassifyAsync();

    // CategorySummary
    Task<CategorySummaryModel> GetCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default);
    Task<CategorySummaryModel> GetAppCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default);
    Task<CategorySummaryModel> GetWebCategorySummaryAsync(int categoryId, DateTime start, DateTime end, DateTime? prevStart = null, DateTime? prevEnd = null, CancellationToken cancellationToken = default);
    Task<List<CategoryMemberModel>> GetCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<CategoryMemberModel>> GetAppCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<CategoryMemberModel>> GetWebCategoryMembersAsync(int categoryId, DateTime start, DateTime end, CancellationToken cancellationToken = default);

    // Data
    Task<List<DailyLogModel>> GetDateRangeLogListAsync(DateTime start, DateTime end, int take = -1, int skip = -1, CancellationToken cancellationToken = default);
    Task<List<DailyLogModel>> GetProcessMonthLogListAsync(int appId, DateTime month, CancellationToken cancellationToken = default);
    Task ClearAppDataAsync(int appId, DateTime? month = null);
    Task ClearRangeAsync(DateTime start, DateTime end);
    Task<List<HoursLogModel>> GetTimeRangeLogListAsync(DateTime time, CancellationToken cancellationToken = default);
    Task<List<HoursLogModel>> GetHoursRangeLogListAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<AppSessionModel>> GetAppSessionsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<ActivityDayDataModel> GetActivityDayAsync(DateTime date, CancellationToken cancellationToken = default);
    Task<ActivityEditsStateDataModel> SaveActivityEditsAsync(DateTime date, long expectedRevision, List<ActivityEditGroupDataModel> groups, CancellationToken cancellationToken = default);
    Task<ActivityEditsStateDataModel> UndoActivityEditsAsync(DateTime date, long expectedRevision, CancellationToken cancellationToken = default);
    Task<ActivityEditsStateDataModel> ResetActivityEditsAsync(DateTime date, long expectedRevision, CancellationToken cancellationToken = default);
    Task<List<WindowTitleSegmentDataModel>> GetActivityTitlesAsync(DateTime date, CancellationToken cancellationToken = default);
    Task<WindowTitlePreviewResponse> PreviewWindowTitleRedactionAsync(WindowTitlePreviewRequest request, CancellationToken cancellationToken = default);
    Task<ClearWindowTitlesResponse> ClearWindowTitlesAsync(DateTime? start = null, DateTime? end = null, CancellationToken cancellationToken = default);
    Task<ActivityInsightsDataModel> GetActivityInsightsAsync(DateTime endDate, int days = 7, CancellationToken cancellationToken = default);
    Task<AiBehaviorFeaturePackModel> GetAiFeaturePackAsync(string kind, DateTime date, int days = 7, CancellationToken cancellationToken = default);
    Task<AiInsightReportDataModel?> GetAiReportAsync(string reportKey, CancellationToken cancellationToken = default);
    Task<List<AiInsightReportDataModel>> ListAiReportsAsync(string? kind = null, int limit = 20, CancellationToken cancellationToken = default);
    Task<AiInsightReportDataModel> SaveAiReportAsync(SaveAiInsightReportRequest request, CancellationToken cancellationToken = default);
    Task<double[]> GetRangeTotalDataAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<double[]> GetMonthTotalDataAsync(DateTime year, CancellationToken cancellationToken = default);
    Task<int> GetDateRangeAppCountAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetCategoryHoursDataAsync(DateTime date, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetCategoryRangeDataAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetCategoryYearDataAsync(DateTime date, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetAppDayDataAsync(int appId, DateTime date, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetAppRangeDataAsync(int appId, DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetAppYearDataAsync(int appId, DateTime date, CancellationToken cancellationToken = default);
    Task<ExportDataResult> GetExportDataAsync(DateTime start, DateTime end);

    // HealthCheck
    Task<bool> HealthCheckAsync();

    // WebData
    Task AddUrlBrowseTimeAsync(string url, string? title, int duration, DateTime? dateTime = null);
    Task<List<WebSiteModel>> GetWebSitesAsync(int? categoryId = null, CancellationToken cancellationToken = default);
    Task<List<WebSiteCategoryModel>> GetWebSiteCategoriesAsync(CancellationToken cancellationToken = default);
    Task<WebSiteCategoryModel> CreateWebSiteCategoryAsync(WebSiteCategoryModel data);
    Task UpdateWebSiteCategoryAsync(WebSiteCategoryModel data);
    Task DeleteWebSiteCategoryAsync(int id);
    Task<WebSiteModel?> GetWebSiteAsync(int id);
    Task<WebSiteModel?> GetWebSiteByDomainAsync(string domain);
    Task<WebSiteModel?> UpdateWebSiteAsync(WebSiteModel website);
    Task UpdateWebSitesCategoryAsync(int[] siteIds, int categoryId);
    Task<List<WebSiteModel>> GetUnSetCategoryWebSitesAsync(CancellationToken cancellationToken = default);
    Task ClearWebDataAsync(DateTime? start = null, DateTime? end = null, int? siteId = null);
    Task<List<WebSiteModel>> GetDateRangeWebSiteListAsync(DateTime start, DateTime end, int take = 0, int skip = -1, bool isTime = false, CancellationToken cancellationToken = default);
    Task<int> GetWebSitesCountAsync(int categoryId);
    Task<List<InfrastructureDataModel>> GetCategoriesStatisticsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<InfrastructureDataModel>> GetBrowseDataStatisticsAsync(DateTime start, DateTime end, int siteId = 0, CancellationToken cancellationToken = default);
    Task<List<ColumnDataModel>> GetBrowseDataByCategoryStatisticsAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<int> GetBrowseDurationTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<int> GetBrowseSitesTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<int> GetBrowsePagesTotalAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<List<WebBrowseLogModel>> GetBrowseLogListAsync(DateTime start, DateTime end, int siteId = 0, CancellationToken cancellationToken = default);
    Task<List<WebSiteModel>> GetWebSiteLogListAsync(DateTime start, DateTime end, CancellationToken cancellationToken = default);
    Task<WebExportDataResult> GetWebExportDataAsync(DateTime start, DateTime end);
    Task<int> ApplyUrlMatchAsync(string[]? patterns = null);

    // Entity（N2 统一实体表）
    Task<EntityListModel> GetEntityListAsync(DateTime start, DateTime end, bool browserMerged, CancellationToken cancellationToken = default);
    Task<EntityHoursModel> GetEntityHoursAsync(DateTime start, DateTime end, string buckets, bool browserMerged, CancellationToken cancellationToken = default);
    Task<EntitySummaryModel> GetEntitySummaryAsync(DateTime start, DateTime end, bool browserMerged, CancellationToken cancellationToken = default);
    Task<List<BrowserOptionModel>> GetEntityBrowsersAsync(CancellationToken cancellationToken = default);
    Task<MergeGroupListModel> GetEntityMergeGroupsAsync(CancellationToken cancellationToken = default);
    Task<MergeGroupModel> CreateEntityMergeGroupAsync(string name, string primaryRef, IReadOnlyList<string> members);
    Task<MergeGroupModel> UpdateEntityMergeGroupAsync(int groupId, string? name = null, string? primaryRef = null, IReadOnlyList<string>? members = null);
    Task DissolveEntityMergeGroupAsync(int groupId);
    Task RenameEntityMergeGroupAsync(int groupId, string name);
    Task RestoreEntityMergeGroupsAsync();

    // Backup & WebDAV（N15）
    Task<(byte[] Data, string SuggestedFileName)> ExportBackupAsync(bool includeIcons = true, string? appVersion = null);
    Task<BackupInspectResult> InspectBackupAsync(byte[] archiveBytes);
    Task<BackupImportResult> ImportBackupAsync(byte[] archiveBytes, string mode = "merge");
    Task<List<RollbackItem>> GetBackupRollbacksAsync();
    Task<BackupImportResult> RollbackBackupAsync(string fileName);
    Task<WebDavTestResult> TestWebDavAsync(WebDavTestRequest request);
    Task<WebDavSyncResult> SyncWebDavAsync(bool? mergeOnSync = null, string? appVersion = null);
    Task<List<RemoteBackupItem>> GetWebDavBackupsAsync();
    Task<BackupImportResult> RestoreWebDavBackupAsync(string fileName, string mode = "merge");
}
