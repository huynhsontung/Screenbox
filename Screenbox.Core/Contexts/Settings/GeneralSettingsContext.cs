using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Windows.UI.Xaml;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Observable state holder for general application settings, shell appearance, history,
/// instance lifecycle, and catch-all preferences that do not belong to a more specific domain.
/// </summary>
public sealed partial class GeneralSettingsContext : SettingsContextBase<GeneralSettingsContext>
{
    private const string ThemeKey = "General/Theme";
    private const string LanguageKey = "General/Language";
    private const string ShowRecentKey = "General/ShowRecent";
    private const string EnqueueAllInFolderKey = "General/EnqueueAllInFolder";
    private const string MultipleInstancesKey = "Advanced/MultipleInstances";
    private const string UseTenFootUiKey = "General/UseTenFootUi";

    private readonly bool _defaultUseTenFootUi;

    public ElementTheme Theme
    {
        get => Get(ThemeKey, ElementTheme.Default);
        set => Set(ThemeKey, value);
    }

    public string Language
    {
        get => Get(LanguageKey, string.Empty);
        set => Set(LanguageKey, value);
    }

    public bool ShowRecent
    {
        get => Get(ShowRecentKey, true);
        set => Set(ShowRecentKey, value);
    }

    public bool EnqueueAllFilesInFolder
    {
        get => Get(EnqueueAllInFolderKey, false);
        set => Set(EnqueueAllInFolderKey, value);
    }

    public bool UseMultipleInstances
    {
        get => Get(MultipleInstancesKey, false);
        set => Set(MultipleInstancesKey, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the 10-foot / TV-optimized UI mode is active.
    /// Defaults to <see langword="true"/> on Xbox devices and <see langword="false"/> on desktop.
    /// </summary>
    public bool UseTenFootUi
    {
        get => Get(UseTenFootUiKey, _defaultUseTenFootUi);
        set
        {
            if (Set(UseTenFootUiKey, value, _defaultUseTenFootUi))
            {
                Messenger.Send(new TenFootModeChangedMessage(value));
            }
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GeneralSettingsContext"/> class.
    /// </summary>
    /// <param name="storage">The settings storage backend.</param>
    /// <param name="platformInfo">The host platform identification service.</param>
    /// <param name="messenger">Optional messenger instance for broadcasting setting changes.</param>
    public GeneralSettingsContext(ISettingsStorage storage, IPlatformInfoService platformInfo, IMessenger? messenger = null)
        : base(storage, messenger)
    {
        _defaultUseTenFootUi = platformInfo.IsXbox;
    }
}
