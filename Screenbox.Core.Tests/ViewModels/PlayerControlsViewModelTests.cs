using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Collects one settings context's subtitle size messages for as long as it is registered.</summary>
internal sealed class SubtitleScaleMessageLog : IRecipient<SettingChangedMessage<PlayerSettingsContext, int>>, IDisposable
{
    private readonly PlayerSettingsContext _settings;

    public List<SettingChangedMessage<PlayerSettingsContext, int>> Messages { get; } = [];

    public SubtitleScaleMessageLog(PlayerSettingsContext settings)
    {
        _settings = settings;
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<PlayerSettingsContext, int>>(this);
    }

    public void Receive(SettingChangedMessage<PlayerSettingsContext, int> message)
    {
        // Other tests' contexts send on the same messenger.
        if (ReferenceEquals(message.Context, _settings) && message.PropertyName == nameof(PlayerSettingsContext.SubtitleScale))
        {
            Messages.Add(message);
        }
    }

    public void Dispose() => WeakReferenceMessenger.Default.UnregisterAll(this);
}

/// <summary>
/// Covers the subtitle size slider's property. These send real settings messages on the shared
/// messenger, so they must not run alongside each other.
/// </summary>
[NotInParallel(nameof(PlayerControlsViewModelTests))]
public sealed class PlayerControlsViewModelTests
{
    private sealed class IdlePlayQueueCoordinator : IPlayQueueCoordinator
    {
        public event EventHandler? CanNavigateChanged { add { } remove { } }
        public bool CanNext() => false;
        public bool CanPrevious() => false;
        public Task NextAsync() => Task.CompletedTask;
        public Task PreviousAsync() => Task.CompletedTask;
        public void Clear() { }
        public Task EnqueueAsync(IReadOnlyList<IStorageItem> files, int insertIndex = -1) => Task.CompletedTask;
        public Task PlayAsync(QueueItemViewModel item) => Task.CompletedTask;
        public void Enqueue(IReadOnlyList<QueueItemViewModel> items, int insertIndex = -1) { }
        public void Remove(QueueItemViewModel item) { }
        public void InsertNext(MediaViewModel item) { }
        public void ResetCurrentItem() { }
    }

    private static PlayerSettingsContext Settings(int? subtitleScale = null)
    {
        PlayerSettingsContext settings = new(new MemorySettingsStorage());
        if (subtitleScale is { } scale) settings.SubtitleScale = scale;
        return settings;
    }

    // The window and files services are only stored by the constructor, and these tests never reach
    // a command that would use them.
    private static PlayerControlsViewModel CreateViewModel(PlayerSettingsContext settings, GeneralSettingsContext? general = null) =>
        new(new PlayQueueContext(), null!, new IdlePlayQueueCoordinator(), settings,
            general ?? new GeneralSettingsContext(new MemorySettingsStorage()), null!, new PlayerContext());

    [Test]
    public async Task BarLayout_FollowsThePlayBarSettingAndTheWidth()
    {
        GeneralSettingsContext general = new(new MemorySettingsStorage());
        PlayerControlsViewModel viewModel = CreateViewModel(Settings(), general);
        viewModel.IsMinimal = false;
        viewModel.BarWidth = 1600;
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Standard);

        general.PlayBarStyle = PlayBarStyle.Expressive;
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Wide);

        viewModel.BarWidth = 500;
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Tiny);

        general.PlayBarStyle = PlayBarStyle.Standard;
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Standard);
    }

    [Test]
    public async Task BarSize_FollowsTheSettingAndMovesTheLayoutsSteps()
    {
        GeneralSettingsContext general = new(new MemorySettingsStorage());
        general.PlayBarStyle = PlayBarStyle.Expressive;
        PlayerControlsViewModel viewModel = CreateViewModel(Settings(), general);
        viewModel.IsMinimal = false;
        viewModel.BarWidth = 900;
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Narrow);

        general.PlayBarSize = PlayBarSizeOption.Smallest;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Smallest);
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Wide);

        viewModel.IsCompact = true;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Default);
        viewModel.IsCompact = false;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Smallest);

        viewModel.IsMinimal = true;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Default);

        viewModel.IsMinimal = false;
        general.PlayBarSize = PlayBarSizeOption.Large;
        viewModel.BarWidth = 750;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Large);
        viewModel.BarWidth = 749;
        await Assert.That(viewModel.BarSize).IsEqualTo(PlayBarSizeOption.Default);
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Small);
    }

    [Test]
    [Arguments(nameof(PlayerControlsViewModel.IsCompact))]
    [Arguments(nameof(PlayerControlsViewModel.IsMinimal))]
    public async Task BarLayout_IsStandardBeforeASmallPlayerStartsAndUntilItEnds(string mode)
    {
        GeneralSettingsContext general = new(new MemorySettingsStorage());
        general.PlayBarStyle = PlayBarStyle.Expressive;
        PlayerControlsViewModel viewModel = CreateViewModel(Settings(), general);
        viewModel.IsMinimal = false;
        viewModel.BarWidth = 1600;
        List<PlayBarLayout> seen = [];
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == mode) seen.Add(viewModel.BarLayout);
        };

        foreach (bool isOn in new[] { true, false })
        {
            if (mode == nameof(PlayerControlsViewModel.IsCompact)) viewModel.IsCompact = isOn;
            else viewModel.IsMinimal = isOn;
        }

        await Assert.That(seen.SequenceEqual([PlayBarLayout.Standard, PlayBarLayout.Standard])).IsTrue();
        await Assert.That(viewModel.BarLayout).IsEqualTo(PlayBarLayout.Wide);
    }

    [Test]
    public async Task SubtitleScale_StartsFromTheSetting()
    {
        PlayerControlsViewModel viewModel = CreateViewModel(Settings(180));

        await Assert.That(viewModel.SubtitleScale).IsEqualTo(180d);
    }

    [Test]
    public async Task SubtitleScale_WritesTheSettingAndTellsOthers()
    {
        PlayerSettingsContext settings = Settings();
        PlayerControlsViewModel viewModel = CreateViewModel(settings);
        using SubtitleScaleMessageLog log = new(settings);

        viewModel.SubtitleScale = 150;

        await Assert.That(settings.SubtitleScale).IsEqualTo(150);
        await Assert.That(log.Messages.Count).IsEqualTo(1);
        await Assert.That(log.Messages[0].NewValue).IsEqualTo(150);
    }

    [Test]
    public async Task SubtitleScale_LoadingTheCurrentValueSendsNothing()
    {
        PlayerSettingsContext settings = Settings(180);
        using SubtitleScaleMessageLog log = new(settings);

        CreateViewModel(settings);

        await Assert.That(log.Messages.Count).IsEqualTo(0);
    }

    [Test]
    public async Task SubtitleScale_FollowsAChangeMadeElsewhere()
    {
        PlayerSettingsContext settings = Settings();
        PlayerControlsViewModel viewModel = CreateViewModel(settings);
        using SubtitleScaleMessageLog log = new(settings);

        settings.SubtitleScale = 220;

        await Assert.That(viewModel.SubtitleScale).IsEqualTo(220d);

        // Following the change must not announce it a second time.
        await Assert.That(log.Messages.Count).IsEqualTo(1);
    }

    [Test]
    public async Task SubtitleScale_IgnoresAnotherContextsChange()
    {
        PlayerSettingsContext settings = Settings(180);
        PlayerControlsViewModel viewModel = CreateViewModel(settings);

        Settings().SubtitleScale = 220;

        await Assert.That(viewModel.SubtitleScale).IsEqualTo(180d);
        await Assert.That(settings.SubtitleScale).IsEqualTo(180);
    }

    [Test]
    public async Task SubtitleScale_WritesAWholeNumberInRange()
    {
        PlayerSettingsContext settings = Settings();
        PlayerControlsViewModel viewModel = CreateViewModel(settings);

        viewModel.SubtitleScale = 149.6;
        await Assert.That(settings.SubtitleScale).IsEqualTo(150);

        viewModel.SubtitleScale = 900;
        await Assert.That(settings.SubtitleScale).IsEqualTo(250);
    }
}
