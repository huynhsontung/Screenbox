using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Enums;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class MediaListViewItem : UserControl, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public static readonly DependencyProperty PlayCommandProperty = DependencyProperty.Register(
        nameof(PlayCommand), typeof(ICommand), typeof(MediaListViewItem), new PropertyMetadata(default(ICommand)));

    public ICommand PlayCommand
    {
        get => (ICommand)GetValue(PlayCommandProperty);
        set => SetValue(PlayCommandProperty, value);
    }

    public bool IsTrackNumberVisible { get; set; }

    public bool IsAlbumColumnVisible { get; set; } = true;

    public bool IsIconVisible { get; set; }

    private const double StillIndicatorProgress = 0.5;

    private bool _firstPlay = true;

    private CommonViewModel Common { get; }

    private MediaViewModel? ViewModel => DataContext switch
    {
        MediaViewModel media => media,
        IMediaContainer container => container.Media,
        _ => null
    };

    private IMediaPlaybackState? PlaybackState => DataContext switch
    {
        IMediaPlaybackState state => state,
        IMediaContainer container => container.Media,
        _ => null
    };

    private object? CommandItem => DataContext;

    public MediaListViewItem()
    {
        this.InitializeComponent();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        PlayingStates.CurrentStateChanged += PlayingStatesOnCurrentStateChanged;
        MotionHelper.FollowMotion(this, OnMotionChanged);
    }

    private GridLength BoolToGridLength(bool visibility) =>
        visibility ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ViewModel)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlaybackState)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommandItem)));

        _firstPlay = true;
        AdaptiveLayoutBehavior.Override = ViewModel?.MediaType != MediaPlaybackType.Music ? 0 : -1;
    }

    private async void PlayingStatesOnCurrentStateChanged(object sender, VisualStateChangedEventArgs e)
    {
        bool isPlaying = e.NewState?.Name == nameof(Playing);
        if (_firstPlay && isPlaying)
        {
            await StartPlayingIndicatorAsync();
        }
    }

    private async Task StartPlayingIndicatorAsync()
    {
        if (!MotionHelper.IsMotionAllowed)
        {
            // Part-way through the loop, where the bars stand at different heights and still read as playing.
            PlayingIndicator.SetProgress(StillIndicatorProgress);
            return;
        }

        _firstPlay = false;
        await PlayingIndicator.PlayAsync(0, 1, true);
    }

    private async void OnMotionChanged()
    {
        if (PlayingStates.CurrentState?.Name != nameof(Playing)) return;

        if (MotionHelper.IsMotionAllowed)
        {
            if (_firstPlay) await StartPlayingIndicatorAsync();
            return;
        }

        PlayingIndicator.Stop();
        PlayingIndicator.SetProgress(StillIndicatorProgress);
        _firstPlay = true;
    }
}
