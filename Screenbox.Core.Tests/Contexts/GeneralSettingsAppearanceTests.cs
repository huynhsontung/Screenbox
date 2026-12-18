using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Services;
using Windows.Foundation.Collections;
using Windows.UI;

namespace Screenbox.Core.Tests.Contexts;

/// <summary>Runs the real settings storage over an in-memory store, as LocalSettings needs a packaged app.</summary>
public sealed class GeneralSettingsAppearanceTests
{
    [Test]
    public async Task Defaults_AreTheLookTheAppHasAlwaysHad()
    {
        GeneralSettingsContext settings = new(new SettingsStorage(new PropertySet()));

        await Assert.That(settings.ColourTheme).IsEqualTo(ColourThemeOption.Ember);
        await Assert.That(settings.AccentMode).IsEqualTo(AccentOption.Theme);
        await Assert.That(settings.CustomAccent).IsEqualTo(string.Empty);
        await Assert.That(settings.TileSize).IsEqualTo(TileSizeOption.Medium);
        await Assert.That(settings.BackgroundGlow).IsTrue();
        await Assert.That(settings.ButtonShape).IsEqualTo(ButtonShapeOption.Standard);
        await Assert.That(settings.PlayBarStyle).IsEqualTo(PlayBarStyle.Standard);
        await Assert.That(settings.PlayBarSize).IsEqualTo(PlayBarSizeOption.Default);
        await Assert.That(settings.FollowWindowsMotion).IsTrue();
        await Assert.That(settings.ReduceMotion).IsFalse();
    }

    /// <summary>Settings are stored by number, so these numbers must never move.</summary>
    [Test]
    [Arguments(0, PlayBarSizeOption.Smallest)]
    [Arguments(1, PlayBarSizeOption.Small)]
    [Arguments(2, PlayBarSizeOption.Default)]
    [Arguments(3, PlayBarSizeOption.Large)]
    public async Task StoredPlayBarSize_KeepsItsMeaning(int stored, PlayBarSizeOption expected)
    {
        GeneralSettingsContext settings = new(new SettingsStorage(new PropertySet { ["Appearance/PlayBarSize"] = stored }));

        await Assert.That(settings.PlayBarSize).IsEqualTo(expected);
    }

    /// <summary>Settings are stored by number, so these numbers must never move.</summary>
    [Test]
    [Arguments(0, AccentOption.Ember)]
    [Arguments(1, AccentOption.Windows)]
    [Arguments(2, AccentOption.Custom)]
    [Arguments(3, AccentOption.Theme)]
    public async Task StoredAccentMode_KeepsItsMeaning(int stored, AccentOption expected)
    {
        PropertySet storage = new() { ["Appearance/AccentMode"] = stored };

        await Assert.That(new GeneralSettingsContext(new SettingsStorage(storage)).AccentMode).IsEqualTo(expected);
    }

    [Test]
    [Arguments(true, false, true, true)]
    [Arguments(true, false, false, false)]
    [Arguments(true, true, true, true)]
    [Arguments(false, false, false, true)]
    [Arguments(false, true, true, false)]
    public async Task Motion_FollowsWindowsUntilTheUserTakesOver(bool follow, bool reduce, bool windowsAllows, bool expected)
    {
        GeneralSettingsContext settings = new(new SettingsStorage(new PropertySet()))
        {
            FollowWindowsMotion = follow,
            ReduceMotion = reduce,
        };

        await Assert.That(settings.IsMotionAllowed(windowsAllows)).IsEqualTo(expected);
    }

    [Test]
    public async Task Defaults_KeepWhatTheUserAlreadyChose()
    {
        PropertySet storage = new()
        {
            ["Appearance/AccentMode"] = (int)AccentOption.Custom,
            ["Appearance/CustomAccent"] = "#2FC47E",
            ["Appearance/TileSize"] = (int)TileSizeOption.Large,
            ["Appearance/BackgroundGlow"] = false,
        };

        GeneralSettingsContext settings = new(new SettingsStorage(storage));

        await Assert.That(settings.AccentMode).IsEqualTo(AccentOption.Custom);
        await Assert.That(settings.CustomAccent).IsEqualTo("#2FC47E");
        await Assert.That(settings.TileSize).IsEqualTo(TileSizeOption.Large);
        await Assert.That(settings.BackgroundGlow).IsFalse();
    }

    [Test]
    [Arguments("not a colour")]
    [Arguments("#2FC47")]
    [Arguments("#2FC47G")]
    [Arguments("2FC47E")]
    [Arguments("")]
    public async Task CorruptCustomColour_FallsBackToEmber(string stored)
    {
        PropertySet storage = new()
        {
            ["Appearance/AccentMode"] = (int)AccentOption.Custom,
            ["Appearance/CustomAccent"] = stored,
        };

        GeneralSettingsContext settings = new(new SettingsStorage(storage));

        await Assert.That(AccentPalette.Resolve(settings.AccentMode, settings.CustomAccent, default)).IsEqualTo(AccentPalette.Ember);
    }

    [Test]
    public async Task CustomColourOfTheWrongType_FallsBackToEmber()
    {
        PropertySet storage = new()
        {
            ["Appearance/AccentMode"] = (int)AccentOption.Custom,
            ["Appearance/CustomAccent"] = 42,
        };

        GeneralSettingsContext settings = new(new SettingsStorage(storage));

        await Assert.That(settings.CustomAccent).IsEqualTo(string.Empty);
        await Assert.That(AccentPalette.Resolve(settings.AccentMode, settings.CustomAccent, default)).IsEqualTo(AccentPalette.Ember);
    }

    [Test]
    public async Task CustomColour_RoundTripsThroughTheStore()
    {
        GeneralSettingsContext settings = new(new SettingsStorage(new PropertySet()))
        {
            AccentMode = AccentOption.Custom,
            CustomAccent = AccentPalette.ToHex(new Color { A = 255, R = 0x2F, G = 0xC4, B = 0x7E }),
        };

        await Assert.That(settings.CustomAccent).IsEqualTo("#2FC47E");
        await Assert.That(AccentPalette.Resolve(settings.AccentMode, settings.CustomAccent, default))
            .IsEqualTo(new Color { A = 255, R = 0x2F, G = 0xC4, B = 0x7E });
    }

    [Test]
    public async Task Resolve_WindowsModeUsesTheWindowsAccentOpaque()
    {
        Color windows = new() { A = 0x80, R = 0x00, G = 0x78, B = 0xD4 };

        await Assert.That(AccentPalette.Resolve(AccentOption.Windows, "#2FC47E", windows))
            .IsEqualTo(new Color { A = 255, R = 0x00, G = 0x78, B = 0xD4 });
    }

    [Test]
    public async Task Resolve_EmberModeIgnoresAStoredCustomColour()
    {
        await Assert.That(AccentPalette.Resolve(AccentOption.Ember, "#2FC47E", default)).IsEqualTo(AccentPalette.Ember);
    }

    [Test]
    public async Task Resolve_AnUnknownModeFallsBackToEmber()
    {
        await Assert.That(AccentPalette.Resolve((AccentOption)7, "#2FC47E", default)).IsEqualTo(AccentPalette.Ember);
    }

    [Test]
    public async Task DiscordDefaults_AreOffWithArtworkAndEpisodeTitlesOn()
    {
        GeneralSettingsContext settings = new(new SettingsStorage(new PropertySet()));

        await Assert.That(settings.DiscordEnabled).IsFalse();
        await Assert.That(settings.DiscordShowArtwork).IsTrue();
        await Assert.That(settings.DiscordShowEpisodeTitle).IsTrue();
    }
}
