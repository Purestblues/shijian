using System;
using System.Net.Http;
using Jab;
using ShiJian.Client.Events;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Servicers;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Servicers.Updater;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.ViewModels;
using ShiJian.Client.Views;

namespace ShiJian.Client;

[ServiceProvider]
[Singleton(typeof(HttpClient), Factory = nameof(CreateHttpClient))]
[Singleton(typeof(IShiJianApiClient), typeof(ShiJianApiClient))]
[Singleton(typeof(IData), typeof(ApiData))]
[Singleton(typeof(IWebData), typeof(ApiWebData))]
[Singleton(typeof(IAppData), typeof(ApiAppData))]
[Singleton(typeof(IWebSiteData), typeof(ApiWebSiteData))]
[Singleton(typeof(ICategorys), typeof(ApiCategorys))]
[Singleton(typeof(ICategorySummaryData), typeof(ApiCategorySummaryData))]
[Singleton(typeof(IEntityData), typeof(ApiEntityData))]
[Singleton(typeof(IAppConfig), typeof(ApiAppConfig))]
[Singleton(typeof(IWindowStateService), typeof(WindowStateService))]
[Singleton(typeof(WindowStateTracker))]
[Singleton(typeof(IUIServicer), typeof(UIServicer))]
[Singleton(typeof(IDialogService), Factory = nameof(CreateDialogService))]
[Singleton(typeof(IClipboardService), typeof(ClipboardService))]
[Singleton(typeof(IProcessService), typeof(ProcessService))]
[Singleton(typeof(IContextMenuServicer), typeof(ContextMenuServicer))]
[Singleton(typeof(IAppEventService), typeof(AppEventService))]
[Singleton(typeof(IAppMergeService), typeof(AppMergeService))]
[Singleton(typeof(IAppUpdateService), typeof(AppUpdateService))]
[Singleton(typeof(IThemeServicer), typeof(ThemeServicer))]
[Singleton(typeof(IMotionServicer), typeof(MotionServicer))]
[Singleton(typeof(IMainServicer), typeof(MainServicer))]
[Singleton(typeof(IShutdownService), typeof(ShutdownService))]
[Singleton(typeof(IStateService), typeof(StateService))]
[Singleton(typeof(ISearchService), typeof(SearchService))]
[Singleton(typeof(IShortcutService), typeof(ShortcutService))]
[Singleton(typeof(MainViewModel))]
[Singleton(typeof(INavigationService), Factory = nameof(CreateNavigationService))]
[Singleton(typeof(INavigationDataService), Factory = nameof(CreateNavigationDataService))]
[Singleton(typeof(IToastService), Factory = nameof(CreateToastService))]
[Singleton(typeof(ICredentialStore), typeof(OsCredentialStore))]
[Singleton(typeof(IAcpAgentDetector), typeof(AcpAgentDetector))]
[Singleton(typeof(IAiReviewService), typeof(AiReviewService))]
[Singleton(typeof(IAiInsightScheduler), typeof(AiInsightScheduler))]
[Transient(typeof(UpdateCheckerService))]
[Transient(typeof(IndexPage))]
[Transient(typeof(IndexPageViewModel))]
[Transient(typeof(ActivityReviewPage))]
[Transient(typeof(ActivityReviewViewModel))]
[Transient(typeof(DataPage))]
[Transient(typeof(DataPageViewModel))]
[Transient(typeof(SettingPage))]
[Transient(typeof(SettingPageViewModel))]
[Transient(typeof(DetailPage))]
[Transient(typeof(DetailPageViewModel))]
[Transient(typeof(CategoryPage))]
[Transient(typeof(CategoryPageViewModel))]
[Transient(typeof(CategoryMembersPage))]
[Transient(typeof(CategoryMembersPageViewModel))]
[Transient(typeof(CategoryAppListPage))]
[Transient(typeof(CategoryAppListPageViewModel))]
[Transient(typeof(CategoryWebSiteListPage))]
[Transient(typeof(CategoryWebSiteListPageViewModel))]
[Transient(typeof(ChartPage))]
[Transient(typeof(ChartPageViewModel))]
[Transient(typeof(WebSiteDetailPage))]
[Transient(typeof(WebSiteDetailPageViewModel))]
[Transient(typeof(CategorySummaryPage))]
[Transient(typeof(CategorySummaryPageViewModel))]
[Transient(typeof(UsageRankingPage))]
[Transient(typeof(UsageRankingPageViewModel))]
[Transient(typeof(SearchPaletteViewModel))]
internal partial class AppServiceProvider
{
    public HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        client.BaseAddress = new Uri(ServerEndpoints.ServerUrl);
        client.Timeout = TimeSpan.FromSeconds(120);
        return client;
    }

    public static IDialogService CreateDialogService(IUIServicer ui) => ui as IDialogService;
    public static INavigationService CreateNavigationService(MainViewModel vm) => vm;
    public static INavigationDataService CreateNavigationDataService(MainViewModel vm) => vm;
    public static IToastService CreateToastService(MainViewModel vm) => vm;
}
