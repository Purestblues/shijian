using System;
using System.IO;
using System.Text.Json;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Shared.Models.Config;
using Xunit;

namespace ShiJian.Tests;

public class BrowserExtensionTests
{
    [Fact]
    public void GeneralModel_WebSocketPort_DefaultsTo8908_AndRoundTripsJson()
    {
        var model = new GeneralModel();
        Assert.Equal(8908, model.WebSocketPort);

        model.WebSocketPort = 9123;
        var json = JsonSerializer.Serialize(model, ShiJianApiJsonContext.Default.GeneralModel);
        var restored = JsonSerializer.Deserialize(json, ShiJianApiJsonContext.Default.GeneralModel);
        Assert.NotNull(restored);
        Assert.Equal(9123, restored!.WebSocketPort);
    }

    [Fact]
    public void ApiAppConfig_Diff_ReportsWebSocketPortChange()
    {
        var oldCfg = new ConfigModel();
        var nextCfg = new ConfigModel();
        nextCfg.General.WebSocketPort = 9001;

        var diff = ApiAppConfig.DetectChanges(oldCfg, nextCfg);
        Assert.Contains("General.WebSocketPort", diff);
    }

    [Fact]
    public void BrowserExtensionLocator_PrefersPackagedDirectory_AndDetectsSignedFirefoxXpi()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shijian_ext_test_{Guid.NewGuid():N}");
        try
        {
            var chromeDir = Path.Combine(tempRoot, "browser-extension", "chrome");
            var firefoxDir = Path.Combine(tempRoot, "browser-extension", "firefox");
            Directory.CreateDirectory(chromeDir);
            Directory.CreateDirectory(firefoxDir);
            File.WriteAllText(Path.Combine(chromeDir, "manifest.json"), "{}");

            Assert.Equal(Path.GetFullPath(chromeDir), BrowserExtensionLocator.ResolveChromeExtensionDirectory(tempRoot));
            Assert.True(BrowserExtensionLocator.HasChromeExtensionDirectory(tempRoot));
            Assert.False(BrowserExtensionLocator.HasSignedFirefoxExtension(tempRoot));

            File.WriteAllBytes(Path.Combine(firefoxDir, "shijian-web-sentry.xpi"), [1, 2, 3]);
            Assert.True(BrowserExtensionLocator.HasSignedFirefoxExtension(tempRoot));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
