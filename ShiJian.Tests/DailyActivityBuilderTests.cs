using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Models;
using Xunit;

namespace ShiJian.Tests;

public class DailyActivityBuilderTests
{
    private static readonly DateTime Day = new(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Build_GroupsMatchingCategoriesAndPreservesApplicationAndSessionLevels()
    {
        var development = new CategoryModel { ID = 1, Name = "Development" };
        var editor = App(1, "Editor", development);
        var terminal = App(2, "Terminal", development);
        var sessions = new[]
        {
            Session(1, editor, 0, 120),
            Session(2, terminal, 180, 120),
            Session(3, editor, 360, 180)
        };

        var result = DailyActivityBuilder.Build(sessions);

        var group = Assert.Single(result);
        Assert.Equal("Development", group.Name);
        Assert.Equal(420, group.ActiveSeconds);
        Assert.Equal(120, group.GapSeconds);
        Assert.Equal(3, group.SessionCount);
        Assert.Equal(3, group.Children.Count);
        Assert.Single(group.Children[0].Sessions);
        Assert.Single(group.Children[1].Sessions);
        Assert.Single(group.Children[2].Sessions);
    }

    [Fact]
    public void Build_DoesNotMergeAcrossCategoriesLongGapsOrUnclassifiedApps()
    {
        var development = new CategoryModel { ID = 1, Name = "Development" };
        var office = new CategoryModel { ID = 2, Name = "Office" };
        var firstEditor = App(1, "Editor", development);
        var secondEditor = App(1, "Editor", development);
        var word = App(2, "Word", office);
        var unknownOne = App(3, "Unknown one", null);
        var unknownTwo = App(4, "Unknown two", null);
        var sessions = new[]
        {
            Session(1, firstEditor, 0, 60),
            Session(2, word, 61, 60),
            Session(3, secondEditor, 20 * 60, 60),
            Session(4, unknownOne, 21 * 60, 60),
            Session(5, unknownTwo, 22 * 60, 60)
        };

        var result = DailyActivityBuilder.Build(sessions);

        Assert.Equal(5, result.Count);
    }

    [Fact]
    public void Build_KeepsTheMainActivityAcrossShortCategoryInterruptions()
    {
        var development = new CategoryModel { ID = 1, Name = "Development" };
        var entertainment = new CategoryModel { ID = 2, Name = "Entertainment" };
        var sessions = new[]
        {
            Session(1, App(1, "Editor", development), 0, 120),
            Session(2, App(2, "Player", entertainment), 128, 300),
            Session(3, App(3, "Browser", development), 436, 120)
        };

        var result = DailyActivityBuilder.Build(sessions);

        var group = Assert.Single(result);
        Assert.Equal("Development", group.Name);
        Assert.Equal(540, group.ActiveSeconds);
        Assert.Equal(3, group.SessionCount);
        Assert.Equal(3, group.Children.Count);
    }

    [Fact]
    public void Build_SortsSourcesAndSkipsInvalidIntervals()
    {
        var category = new CategoryModel { ID = 1, Name = "Development" };
        var editor = App(1, "Editor", category);
        var sessions = new[]
        {
            Session(2, editor, 180, 120),
            Session(3, editor, 600, 0),
            Session(1, editor, 0, 120)
        };

        var result = DailyActivityBuilder.Build(sessions);

        var group = Assert.Single(result);
        Assert.Equal(240, group.ActiveSeconds);
        Assert.Equal(2, group.SessionCount);
    }

    private static AppModel App(int id, string name, CategoryModel? category) => new()
    {
        ID = id,
        Name = name,
        CategoryID = category?.ID ?? 0,
        Category = category
    };

    private static AppSessionModel Session(int id, AppModel app, int offsetSeconds, int durationSeconds)
    {
        var start = Day.AddSeconds(offsetSeconds);
        return new AppSessionModel
        {
            ID = id,
            AppModelID = app.ID,
            StartTime = start,
            EndTime = start.AddSeconds(durationSeconds),
            Duration = durationSeconds,
            AppModel = app
        };
    }
}
