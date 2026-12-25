using ShiJian.Client.Platform.Abstractions.Primitives;

namespace ShiJian.Client.Shared.Models.Config;

/// <summary>
/// 常规
/// </summary>
public class GeneralModel
{
    [Config(Options = "跟随系统|浅色|深色|蔚蓝", Name = "主题模式", Description = "设置界面的显示主题", Group = "外观",
        CultureCode = CultureCode.ZhCn)]
    [Config(Options = "Follow System|Light|Dark|Azure", Name = "Theme Mode",
        Description = "Set the interface theme", Group = "Appearance", CultureCode = CultureCode.EnUs)]
    public int Theme { get; set; } = 0;


    [Config(Name = "主题颜色", Description = "", Group = "外观", CultureCode = CultureCode.ZhCn)]
    [Config(Name = "Theme Color", Description = "", Group = "Appearance", CultureCode = CultureCode.EnUs)]
    public string ThemeColor { get; set; } = "#527CE6";

    /// <summary>
    /// 界面字体：0 内置现代字体（Inter + 思源黑体）、1 跟随系统、2 本机现代字体优先。
    /// </summary>
    [Config(Options = "内置现代字体|跟随系统|本机现代优先", Name = "界面字体",
        Description = "内置现代字体为 Inter + 思源黑体，切换后页面与全部图表立即生效", Group = "外观", CultureCode = CultureCode.ZhCn)]
    [Config(Options = "Built-in Modern|System Default|Local Modern", Name = "Interface Font",
        Description = "Built-in Modern uses Inter + Noto Sans SC; applies immediately to all pages and charts", Group = "Appearance",
        CultureCode = CultureCode.EnUs)]
    public int FontPreset { get; set; } = 0;

    [Config(Options = "自动|中|English", Name = "语言", Description = "设置程序首选的显示语言", Group = "基础",
        OptionsChangedRefresh = true, CultureCode = CultureCode.ZhCn)]
    [Config(Options = "Auto|中|English", Name = "Language",
        Description = "Set the preferred display language for the program", Group = "Basics",
        OptionsChangedRefresh = true, CultureCode = CultureCode.EnUs)]
    public int Language { get; set; }


    [Config(Options = "概览|统计|详细|分类", Name = "启动页", Description = "设置打开主界面时显示的页面", Group = "基础",
        CultureCode = CultureCode.ZhCn)]
    [Config(Options = "Overview|Charts|Details|Category", Name = "Start Page",
        Description = "Set the page displayed when the main interface opens", Group = "Basics",
        CultureCode = CultureCode.EnUs)]
    public int StartPage { get; set; } = 0;

    [Config(Name = "自动检测更新", Description = "", Group = "基础", CultureCode = CultureCode.ZhCn)]
    [Config(Name = "Automatic Update Detection", Description = "", Group = "Basics", ToggleFalseText = "Off",
        ToggleTrueText = "On", CultureCode = CultureCode.EnUs)]

    public bool IsAutoUpdate { get; set; } = true;


    [Config(Options = "1|2|3|4|5|6|7|8|9|10", Name = "最为频繁显示条数", Description = "", Group = "概览页",
        CultureCode = CultureCode.ZhCn)]
    [Config(Options = "1|2|3|4|5|6|7|8|9|10", Name = "Frequent Use Number", Description = "", Group = "Overview",
        CultureCode = CultureCode.EnUs)]
    public int IndexPageFrequentUseNum { get; set; } = 2;


    [Config(Options = "1|2|3|4|5|6|7|8|9|10|11|12|13|14|15|16|17|18|19|20", Name = "更多显示条数", Description = "",
        Group = "概览页", CultureCode = CultureCode.ZhCn)]
    [Config(Options = "1|2|3|4|5|6|7|8|9|10|11|12|13|14|15|16|17|18|19|20", Name = "More Number", Description = "",
        Group = "Overview", CultureCode = CultureCode.EnUs)]
    public int IndexPageMoreNum { get; set; } = 11;


    [Config(Name = "网站浏览统计",
        Description = "统计浏览器的网站访问数据，支持 Chrome、Edge、Brave、Firefox 等浏览器。请在下方的「浏览器扩展」卡片查看安装引导。",
        Group = "采集与统计", CultureCode = CultureCode.ZhCn)]
    [Config(Name = "Web Browsing Statistics",
        Description =
            "Track website visits across Chrome, Edge, Brave, Firefox, and other supported browsers. See the Browser Extension card below for setup steps.",
        Group = "Tracking", ToggleFalseText = "Off", ToggleTrueText = "On", CultureCode = CultureCode.EnUs)]
    public bool IsWebEnabled { get; set; } = false;

    /// <summary>网站统计 WebSocket 监听端口（默认 8908，需与浏览器扩展弹窗内设置一致）。</summary>
    public int WebSocketPort { get; set; } = 8908;

    [Config(Name = "系统托盘", Description = "修改后需重启 shijian-shell 进程生效", Group = "基础", CultureCode = CultureCode.ZhCn)]
    [Config(Name = "System Tray", Description = "Requires restarting shijian-shell process to take effect", Group = "Basics", ToggleFalseText = "Off", ToggleTrueText = "On", CultureCode = CultureCode.EnUs)]
    public bool IsEnableTray { get; set; } = true;

    [Config(Name = "保存窗口大小", Description = "重启软件时恢复上次窗口尺寸", Group = "概览页", CultureCode = CultureCode.ZhCn)]
    [Config(Name = "Save Window Size", Description = "Restore the last window size when restarting", Group = "Overview", ToggleFalseText = "Off", ToggleTrueText = "On", CultureCode = CultureCode.EnUs)]
    public bool IsSaveWindowSize { get; set; } = false;

    /// <summary>
    /// 动效：0 跟随系统（系统开了「减少动画」就关掉）、1 始终开启、2 始终关闭。
    /// </summary>
    [Config(Options = "跟随系统|始终开启|始终关闭", Name = "界面动效",
        Description = "关闭后页面进场、图表生长、悬停过渡等动效不再播放", Group = "外观", CultureCode = CultureCode.ZhCn)]
    [Config(Options = "Follow System|Always On|Always Off", Name = "Interface Motion",
        Description = "When off, page transitions, chart growth and hover transitions are disabled", Group = "Appearance",
        CultureCode = CultureCode.EnUs)]
    public int MotionMode { get; set; } = 0;

    public int DataRetentionDays { get; set; } = 31;

    /// <summary>保留字段以维持配置兼容，N14 起窗口采用无渐变平铺表面。</summary>
    public int WindowGradientScheme { get; set; } = 0;

    public string SyncUrl { get; set; } = string.Empty;

    /// <summary>
    /// 网站是否并入浏览器（N2 视图开关）：开启后站点行消失，浏览器行拿回完整活跃时长。
    /// 只影响概览页的实体列表，不改任何原始数据。
    /// </summary>
    public bool WebBrowserMerged { get; set; }

    /// <summary>
    /// 默认浏览器（chrome / firefox / safari / …）。
    /// 早期扩展上报的站点记录没有浏览器标识，统一归给它；空串表示未设置。
    /// </summary>
    public string DefaultBrowser { get; set; } = string.Empty;
}
