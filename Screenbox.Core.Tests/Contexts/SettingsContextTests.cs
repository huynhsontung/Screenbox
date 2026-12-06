using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.UI.Xaml;

namespace Screenbox.Core.Tests.Contexts;

[NotInParallel("DefaultMessenger")]
public partial class SettingsContextTests
{
    [Test]
    public async Task PlayerSettingsContext_WhenPropertyChanged_UpdatesStorageAndNotifies()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);

        int changeCount = 0;
        string? changedProperty = null;
        context.PropertyChanged += (s, e) =>
        {
            changeCount++;
            changedProperty = e.PropertyName;
        };

        context.RewindStep = 15;
        context.RewindStep = 15;

        await Assert.That(context.RewindStep).IsEqualTo(15);
        await Assert.That(storage.GetValue("Player/RewindStep", 0)).IsEqualTo(15);
        await Assert.That(changedProperty).IsEqualTo(nameof(PlayerSettingsContext.RewindStep));
        await Assert.That(changeCount).IsEqualTo(1);
    }

    [Test]
    public async Task GeneralSettingsContext_WhenThemeChanged_UpdatesStorageAndBroadcastsMessage()
    {
        var storage = new MemorySettingsStorage();
        var context = new GeneralSettingsContext(storage, new StubPlatformInfoService());

        PropertyChangedMessage<ElementTheme>? receivedMessage = null;
        SettingChangedMessage<GeneralSettingsContext, ElementTheme>? receivedDomainMessage = null;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PropertyChangedMessage<ElementTheme>>(
            recipient,
            (r, m) =>
            {
                if (ReferenceEquals(m.Sender, context))
                {
                    receivedMessage = m;
                }
            });
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<GeneralSettingsContext, ElementTheme>>(
            recipient,
            (r, m) =>
            {
                if (ReferenceEquals(m.Context, context))
                {
                    receivedDomainMessage = m;
                }
            });

        try
        {
            context.Theme = ElementTheme.Dark;

            await Assert.That(context.Theme).IsEqualTo(ElementTheme.Dark);
            await Assert.That(storage.GetValue("General/Theme", (int)ElementTheme.Default)).IsEqualTo((int)ElementTheme.Dark);
            await Assert.That(receivedMessage).IsNotNull();
            await Assert.That(receivedMessage!.NewValue).IsEqualTo(ElementTheme.Dark);
            await Assert.That(receivedDomainMessage).IsNotNull();
            await Assert.That(receivedDomainMessage!.NewValue).IsEqualTo(ElementTheme.Dark);
            await Assert.That(receivedDomainMessage!.PropertyName).IsEqualTo(nameof(GeneralSettingsContext.Theme));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task SettingChangedMessage_RoutesExclusivelyToMatchingContextDomain()
    {
        var storage = new MemorySettingsStorage();
        var playerContext = new PlayerSettingsContext(storage);
        var generalContext = new GeneralSettingsContext(storage, new StubPlatformInfoService());

        int playerCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<PlayerSettingsContext, bool>>(
            recipient,
            (r, m) => playerCount++);

        try
        {
            generalContext.ShowRecent = false;
            await Assert.That(playerCount).IsEqualTo(0);

            playerContext.AdvancedMode = true;
            await Assert.That(playerCount).IsEqualTo(1);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task PlaybackSettingsContext_WhenPositionTrackingChanged_UpdatesStorage()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlaybackSettingsContext(storage);

        context.PersistPlaybackPosition = false;
        context.RestorePlaybackPosition = true;

        await Assert.That(context.PersistPlaybackPosition).IsFalse();
        await Assert.That(context.RestorePlaybackPosition).IsTrue();
        await Assert.That(storage.GetValue("Privacy/PersistPlaybackPosition", true)).IsFalse();
        await Assert.That(storage.GetValue("General/RestorePlaybackPosition", false)).IsTrue();
    }

    [Test]
    public async Task PlayerSettingsContext_GlobalArguments_PersistsValue()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);

        context.GlobalArguments = "-v --network-caching=1000";

        await Assert.That(context.GlobalArguments).IsEqualTo("-v --network-caching=1000");
        await Assert.That(storage.GetValue("Values/GlobalArguments", string.Empty)).IsEqualTo("-v --network-caching=1000");
    }

    private sealed partial class DummySettingsContext : SettingsContextBase<DummySettingsContext>
    {
        public DummySettingsContext(ISettingsStorage storage) : base(storage)
        {
        }

        public double Scale
        {
            get => Get("Dummy/Scale", 1.0);
            set => Set("Dummy/Scale", value);
        }
    }

    [Test]
    public async Task SettingsContextBase_DoubleOverload_PersistsAndNotifies()
    {
        var storage = new MemorySettingsStorage();
        var context = new DummySettingsContext(storage);

        context.Scale = 1.5;

        await Assert.That(context.Scale).IsEqualTo(1.5);
        await Assert.That(storage.GetValue("Dummy/Scale", 0.0)).IsEqualTo(1.5);
    }

    [Test]
    public async Task SettingsContextBase_MismatchedTypeAndMissingKey_ReturnsTypedDefault()
    {
        var storage = new MemorySettingsStorage();
        storage.SetValue("Player/RewindStep", "not-an-integer");
        storage.SetValue("General/ShowRecent", 12345);

        var playerContext = new PlayerSettingsContext(storage);
        var generalContext = new GeneralSettingsContext(storage, new StubPlatformInfoService());

        await Assert.That(playerContext.RewindStep).IsEqualTo(5);
        await Assert.That(playerContext.FastForwardStep).IsEqualTo(5);
        await Assert.That(generalContext.ShowRecent).IsTrue();
        await Assert.That(generalContext.Language).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task PlayerSettingsContext_DefaultGesturesAndVideoUpscale_MatchPlatformAndPersistOverrides()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);
        bool isXbox = SystemInformation.IsXbox;

        await Assert.That(context.GestureTap).IsEqualTo(isXbox ? PlaybackActionKind.None : PlaybackActionKind.PlayPause);
        await Assert.That(context.GestureSwipeUp).IsEqualTo(isXbox ? PlaybackActionKind.None : PlaybackActionKind.IncreaseVolume);
        await Assert.That(context.GestureSwipeDown).IsEqualTo(isXbox ? PlaybackActionKind.None : PlaybackActionKind.DecreaseVolume);
        await Assert.That(context.GestureSwipeLeft).IsEqualTo(isXbox ? PlaybackActionKind.None : PlaybackActionKind.Rewind);
        await Assert.That(context.GestureSwipeRight).IsEqualTo(isXbox ? PlaybackActionKind.None : PlaybackActionKind.FastForward);
        await Assert.That(context.GestureSlideVertical).IsEqualTo(!isXbox);
        await Assert.That(context.GestureSlideHorizontal).IsEqualTo(!isXbox);
        await Assert.That(context.GesturePressAndHold).IsEqualTo(!isXbox);
        await Assert.That(context.VideoUpscale).IsEqualTo(VideoUpscaleOption.Linear);

        context.GestureTap = PlaybackActionKind.None;
        context.GestureSlideVertical = false;
        context.VideoUpscale = VideoUpscaleOption.Super;

        var reloaded = new PlayerSettingsContext(storage);
        await Assert.That(reloaded.GestureTap).IsEqualTo(PlaybackActionKind.None);
        await Assert.That(reloaded.GestureSlideVertical).IsFalse();
        await Assert.That(reloaded.VideoUpscale).IsEqualTo(VideoUpscaleOption.Super);
    }

    [Test]
    public async Task GeneralSettingsContext_DefaultValuesAndPersistence_RoundTrip()
    {
        var storage = new MemorySettingsStorage();
        var context = new GeneralSettingsContext(storage, new StubPlatformInfoService());

        await Assert.That(context.Theme).IsEqualTo(ElementTheme.Default);
        await Assert.That(context.Language).IsEqualTo(string.Empty);
        await Assert.That(context.ShowRecent).IsTrue();
        await Assert.That(context.EnqueueAllFilesInFolder).IsFalse();
        await Assert.That(context.UseMultipleInstances).IsFalse();

        context.Theme = ElementTheme.Light;
        context.Language = "en-US";
        context.ShowRecent = false;
        context.EnqueueAllFilesInFolder = true;
        context.UseMultipleInstances = true;

        var reloaded = new GeneralSettingsContext(storage, new StubPlatformInfoService());
        await Assert.That(reloaded.Theme).IsEqualTo(ElementTheme.Light);
        await Assert.That(reloaded.Language).IsEqualTo("en-US");
        await Assert.That(reloaded.ShowRecent).IsFalse();
        await Assert.That(reloaded.EnqueueAllFilesInFolder).IsTrue();
        await Assert.That(reloaded.UseMultipleInstances).IsTrue();
    }

    [Test]
    public async Task GeneralSettingsContext_UseTenFootUi_UsesPlatformDefaultAndPersistsChanges()
    {
        var xboxStorage = new MemorySettingsStorage();
        var xboxContext = new GeneralSettingsContext(xboxStorage, new StubPlatformInfoService(isXbox: true));
        await Assert.That(xboxContext.UseTenFootUi).IsTrue();

        var desktopStorage = new MemorySettingsStorage();
        var desktopContext = new GeneralSettingsContext(desktopStorage, new StubPlatformInfoService(isXbox: false));
        await Assert.That(desktopContext.UseTenFootUi).IsFalse();

        var uncachedXboxContext = new GeneralSettingsContext(new MemorySettingsStorage(), new StubPlatformInfoService(isXbox: true));
        int uncachedNotifications = 0;
        uncachedXboxContext.PropertyChanged += (_, _) => uncachedNotifications++;
        uncachedXboxContext.UseTenFootUi = true;
        await Assert.That(uncachedNotifications).IsEqualTo(0);

        SettingChangedMessage<GeneralSettingsContext, bool>? settingMessage = null;
        TenFootModeChangedMessage? tenFootMessage = null;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<GeneralSettingsContext, bool>>(
            recipient,
            (_, m) =>
            {
                if (ReferenceEquals(m.Context, desktopContext))
                {
                    settingMessage = m;
                }
            });
        WeakReferenceMessenger.Default.Register<TenFootModeChangedMessage>(
            recipient,
            (_, m) => tenFootMessage = m);

        try
        {
            desktopContext.UseTenFootUi = true;

            await Assert.That(desktopContext.UseTenFootUi).IsTrue();
            await Assert.That(desktopStorage.GetValue("General/UseTenFootUi", false)).IsTrue();
            await Assert.That(settingMessage).IsNotNull();
            await Assert.That(settingMessage!.OldValue).IsFalse();
            await Assert.That(settingMessage!.NewValue).IsTrue();
            await Assert.That(tenFootMessage).IsNotNull();
            await Assert.That(tenFootMessage!.IsTenFootEnabled).IsTrue();

            var reloadedContext = new GeneralSettingsContext(desktopStorage, new StubPlatformInfoService(isXbox: false));
            await Assert.That(reloadedContext.UseTenFootUi).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task GeneralSettingsContext_RapidUseTenFootUiToggling_EmitsExactNotificationsWithoutDuplicates()
    {
        var storage = new MemorySettingsStorage();
        var context = new GeneralSettingsContext(storage, new StubPlatformInfoService(isXbox: false));

        int tenFootMessageCount = 0;
        bool lastTenFootState = false;
        int propertyChangedCount = 0;
        object recipient = new();

        context.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettingsContext.UseTenFootUi))
            {
                propertyChangedCount++;
            }
        };

        WeakReferenceMessenger.Default.Register<TenFootModeChangedMessage>(
            recipient,
            (_, m) =>
            {
                tenFootMessageCount++;
                lastTenFootState = m.IsTenFootEnabled;
            });

        try
        {
            context.UseTenFootUi = true;
            context.UseTenFootUi = true;
            context.UseTenFootUi = false;
            context.UseTenFootUi = true;
            context.UseTenFootUi = false;

            await Assert.That(tenFootMessageCount).IsEqualTo(4);
            await Assert.That(propertyChangedCount).IsEqualTo(4);
            await Assert.That(lastTenFootState).IsFalse();
            await Assert.That(context.UseTenFootUi).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
