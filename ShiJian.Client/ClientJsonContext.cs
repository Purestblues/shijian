using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using ShiJian.Client.Servicers.Updater;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Servicers.Instances;

namespace ShiJian.Client;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ConfigModel))]
[JsonSerializable(typeof(GeneralModel))]
[JsonSerializable(typeof(BehaviorModel))]
[JsonSerializable(typeof(ShortcutModel))]
[JsonSerializable(typeof(WebDavModel))]
[JsonSerializable(typeof(McpModel))]
[JsonSerializable(typeof(WindowTitleModel))]
[JsonSerializable(typeof(AiReviewModel))]
[JsonSerializable(typeof(AiEngineProfileModel))]
[JsonSerializable(typeof(List<AiEngineProfileModel>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(ObservableCollection<string>))]
[JsonSerializable(typeof(GithubRelease.GithubModel))]
[JsonSerializable(typeof(GithubRelease.GithubAssetsModel))]
[JsonSerializable(typeof(DailyLogExportRow))]
[JsonSerializable(typeof(List<DailyLogExportRow>))]
[JsonSerializable(typeof(AppSummaryExportRow))]
[JsonSerializable(typeof(List<AppSummaryExportRow>))]
[JsonSerializable(typeof(DailySummaryExportRow))]
[JsonSerializable(typeof(List<DailySummaryExportRow>))]
[JsonSerializable(typeof(WebLogExportRow))]
[JsonSerializable(typeof(List<WebLogExportRow>))]
[JsonSerializable(typeof(WindowStateModel))]
public partial class ClientJsonContext : JsonSerializerContext { }
