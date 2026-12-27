using System;
using System.Collections.Generic;
using ShiJian.Client.Shared.Librarys;

namespace ShiJian.Client.Models;

/// <summary>
/// 「应用」独立一级页的长矩形档案卡片模型：
/// 左侧展示基本档案、轻量分类标签、历史累计总时长与今日时长；
/// 右侧展示过去 7 天使用时长折线图（颜色通过语义色解析口注入）。
/// </summary>
public class AppsLibraryItem : ModelBase
{
    private int _categoryId;
    private string _categoryName = string.Empty;
    private string _categoryColor = "#8A8A8A";
    private string? _categoryIcon;
    private bool _isUncategorized;
    private string _seriesColorHex = "#5E81AC";

    public bool IsSite { get; init; }

    public int PrimaryId { get; init; }

    public string Key { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Subtitle { get; init; } = string.Empty;

    public string? Icon { get; init; }

    public string FallbackText => IsSite && !string.IsNullOrWhiteSpace(Subtitle) ? Subtitle : Name;

    public string KindLabel => IsSite ? ResourceStrings.MergeCandidateSite : ResourceStrings.MergeCandidateApp;

    public int MemberCount { get; init; } = 1;

    public string? MemberTooltip { get; init; }

    public bool IsMerged => MemberCount > 1;

    public string MergedText => IsMerged ? string.Format(ResourceStrings.MergedItems, MemberCount) : string.Empty;

    public string MetaSummary
    {
        get
        {
            if (IsMerged)
            {
                return string.IsNullOrWhiteSpace(Subtitle)
                    ? $"{KindLabel} · {MergedText}"
                    : $"{KindLabel} · {MergedText} · {Subtitle}";
            }
            return string.IsNullOrWhiteSpace(Subtitle) ? KindLabel : $"{KindLabel} · {Subtitle}";
        }
    }

    public double TotalSeconds { get; init; }

    public double TodaySeconds { get; init; }

    /// <summary>近 3 日加权排序分数：今日*0.6 + 昨日*0.25 + 前天*0.15</summary>
    public double Weighted3DayScore { get; init; }

    public double[] Past7DaysSeconds { get; init; } = new double[7];

    public string[] Past7DaysLabels { get; init; } = new string[7];

    public double Past7DaysTotalSeconds { get; init; }

    public string TotalText => TotalSeconds > 0 ? Time.ToString((int)Math.Round(TotalSeconds)) : "0s";

    public string TodayText => TodaySeconds > 0 ? Time.ToString((int)Math.Round(TodaySeconds)) : "0s";

    public string Past7DaysTotalText => Past7DaysTotalSeconds > 0
        ? Time.ToString((int)Math.Round(Past7DaysTotalSeconds))
        : "0s";

    public string SparkStartLabel => Past7DaysLabels.Length > 0 ? Past7DaysLabels[0] : string.Empty;

    public string SparkMidLabel => Past7DaysLabels.Length > 3 ? Past7DaysLabels[3] : string.Empty;

    public string SparkEndLabel => Past7DaysLabels.Length > 0 ? ResourceStrings.Today : string.Empty;

    public int CategoryId
    {
        get => _categoryId;
        set
        {
            if (_categoryId == value) return;
            _categoryId = value;
            OnPropertyChanged();
        }
    }

    public string CategoryName
    {
        get => _categoryName;
        set
        {
            if (_categoryName == value) return;
            _categoryName = value;
            OnPropertyChanged();
        }
    }

    public string CategoryColor
    {
        get => _categoryColor;
        set
        {
            if (_categoryColor == value) return;
            _categoryColor = value;
            OnPropertyChanged();
        }
    }

    public string? CategoryIcon
    {
        get => _categoryIcon;
        set
        {
            if (_categoryIcon == value) return;
            _categoryIcon = value;
            OnPropertyChanged();
        }
    }

    public bool IsUncategorized
    {
        get => _isUncategorized;
        set
        {
            if (_isUncategorized == value) return;
            _isUncategorized = value;
            OnPropertyChanged();
        }
    }

    /// <summary>过去 7 天折线图语义色，统一由 EntityColorResolver 解析</summary>
    public string SeriesColorHex
    {
        get => _seriesColorHex;
        set
        {
            if (_seriesColorHex == value) return;
            _seriesColorHex = value;
            OnPropertyChanged();
        }
    }
}
