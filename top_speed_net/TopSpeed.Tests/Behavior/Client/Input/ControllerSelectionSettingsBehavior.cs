using System;
using System.IO;
using System.Text.Json.Nodes;
using TopSpeed.Core.Settings;
using TopSpeed.Input;
using Xunit;

namespace TopSpeed.Tests;

[Trait("Category", "Behavior")]
public sealed class ControllerSelectionSettingsBehaviorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "TopSpeedTests", Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public ControllerSelectionSettingsBehaviorTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SaveAndLoad_PreservesSelectionMode(int value)
    {
        var mode = (ControllerSelectionMode)value;
        var manager = new SettingsManager(SettingsPath);
        var settings = new DriveSettings { ControllerSelectionMode = mode, DeviceMode = InputDeviceMode.Both };
        manager.Save(settings);

        var loaded = manager.Load();

        loaded.Settings.ControllerSelectionMode.Should().Be(mode);
        loaded.Settings.DeviceMode.Should().Be(InputDeviceMode.Both);
        loaded.Issues.Should().BeEmpty();
    }

    [Fact]
    public void Load_OldSettingsWithoutSelectionMode_UsesManualSelection()
    {
        var manager = new SettingsManager(SettingsPath);
        manager.Save(new DriveSettings { ControllerSelectionMode = ControllerSelectionMode.FirstAvailable });
        var document = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        document["input"]!.AsObject().Remove("controllerSelectionMode");
        File.WriteAllText(SettingsPath, document.ToJsonString());

        var loaded = manager.Load();

        loaded.Settings.ControllerSelectionMode.Should().Be(ControllerSelectionMode.Manual);
        loaded.Issues.Should().BeEmpty();
    }

    [Fact]
    public void Load_InvalidSelectionMode_UsesManualSelectionAndReportsIssue()
    {
        var manager = new SettingsManager(SettingsPath);
        manager.Save(new DriveSettings());
        var document = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        document["input"]!["controllerSelectionMode"] = 999;
        File.WriteAllText(SettingsPath, document.ToJsonString());

        var loaded = manager.Load();

        loaded.Settings.ControllerSelectionMode.Should().Be(ControllerSelectionMode.Manual);
        loaded.Issues.Should().Contain(issue => issue.Field == "input.controllerSelectionMode");
    }

    [Fact]
    public void RestoreDefaults_RestoresManualSelection()
    {
        var settings = new DriveSettings { ControllerSelectionMode = ControllerSelectionMode.FirstAvailable };

        settings.RestoreDefaults();

        settings.ControllerSelectionMode.Should().Be(ControllerSelectionMode.Manual);
    }

    [Fact]
    public void SaveAndLoad_PreservesTiltOptInAndDefaultsToOff()
    {
        var manager = new SettingsManager(SettingsPath);
        var settings = new DriveSettings { ControllerTiltSteering = true };
        manager.Save(settings);

        manager.Load().Settings.ControllerTiltSteering.Should().BeTrue();

        settings.RestoreDefaults();
        manager.Save(settings);

        manager.Load().Settings.ControllerTiltSteering.Should().BeFalse();
    }

    [Fact]
    public void SaveAndLoad_PreservesTrackpadSelectionAndDefaultsToBoth()
    {
        var manager = new SettingsManager(SettingsPath);
        var settings = new DriveSettings { ControllerTrackpadMode = ControllerTrackpadMode.Off };
        manager.Save(settings);

        manager.Load().Settings.ControllerTrackpadMode.Should().Be(ControllerTrackpadMode.Off);

        settings.RestoreDefaults();
        manager.Save(settings);

        manager.Load().Settings.ControllerTrackpadMode.Should().Be(ControllerTrackpadMode.Both);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
