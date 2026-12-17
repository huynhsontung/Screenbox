using System;
using System.Diagnostics;
using System.Numerics;
using System.Windows.Input;
using Screenbox.Helpers;
using Windows.Foundation;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class CommonGridViewItem : UserControl
{
    private const float HoverArtScale = 1.03f;
    private const float PressedArtScale = 1.01f;

    /// <summary>Tiles narrower than this have no room for the word on the Watched chip, so it shrinks to the tick.</summary>
    private const double WatchedChipWordMinWidth = 200;

    /// <summary>How far the two rings sit outside the art, used to keep their corners concentric with it.</summary>
    private const double InnerRingOffset = 2;
    private const double OuterRingOffset = 4;

    public static readonly DependencyProperty ThumbnailHeightProperty = DependencyProperty.Register(
        nameof(ThumbnailHeight), typeof(double), typeof(CommonGridViewItem), new PropertyMetadata(double.NaN));

    public static readonly DependencyProperty PlayCommandProperty = DependencyProperty.Register(
        nameof(PlayCommand), typeof(ICommand), typeof(CommonGridViewItem), new PropertyMetadata(default(ICommand)));

    public static readonly DependencyProperty PlayCommandParameterProperty = DependencyProperty.Register(
        nameof(PlayCommandParameter), typeof(object), typeof(CommonGridViewItem), new PropertyMetadata(default(object)));

    public static readonly DependencyProperty HorizontalTextAlignmentProperty = DependencyProperty.Register(
        nameof(HorizontalTextAlignment), typeof(TextAlignment), typeof(CommonGridViewItem), new PropertyMetadata(TextAlignment.Left));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CaptionDetailProperty = DependencyProperty.Register(
        nameof(CaptionDetail), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty EpisodeNumberProperty = DependencyProperty.Register(
        nameof(EpisodeNumber), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PlaceholderIconSourceProperty = DependencyProperty.Register(
        nameof(PlaceholderIconSource), typeof(IconSource), typeof(CommonGridViewItem), new PropertyMetadata(default(IconSource)));

    public static readonly DependencyProperty ThumbnailSourceProperty = DependencyProperty.Register(
        nameof(ThumbnailSource), typeof(ImageSource), typeof(CommonGridViewItem), new PropertyMetadata(default(ImageSource)));

    public static readonly DependencyProperty CanPlayProperty = DependencyProperty.Register(
        nameof(CanPlay), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(true));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(default(bool)));

    public static readonly DependencyProperty IsWatchedProperty = DependencyProperty.Register(
        nameof(IsWatched), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(default(bool)));

    public static readonly DependencyProperty WatchProgressProperty = DependencyProperty.Register(
        nameof(WatchProgress), typeof(double), typeof(CommonGridViewItem), new PropertyMetadata(default(double)));

    public static readonly DependencyProperty ShouldShowProgressProperty = DependencyProperty.Register(
        nameof(ShouldShowProgress), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(default(bool)));

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool IsWatched
    {
        get => (bool)GetValue(IsWatchedProperty);
        set => SetValue(IsWatchedProperty, value);
    }

    public double WatchProgress
    {
        get => (double)GetValue(WatchProgressProperty);
        set => SetValue(WatchProgressProperty, value);
    }

    public bool ShouldShowProgress
    {
        get => (bool)GetValue(ShouldShowProgressProperty);
        set => SetValue(ShouldShowProgressProperty, value);
    }

    public bool CanPlay
    {
        get => (bool)GetValue(CanPlayProperty);
        set => SetValue(CanPlayProperty, value);
    }

    public ImageSource? ThumbnailSource
    {
        [DynamicWindowsRuntimeCast(typeof(ImageSource))]
        get => (ImageSource?)GetValue(ThumbnailSourceProperty);
        set => SetValue(ThumbnailSourceProperty, value);
    }

    public IconSource? PlaceholderIconSource
    {
        [DynamicWindowsRuntimeCast(typeof(IconSource))]
        get => (IconSource?)GetValue(PlaceholderIconSourceProperty);
        set => SetValue(PlaceholderIconSourceProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <summary>
    /// Gets or sets a second fact for the caption line, such as the time left, shown after <see cref="Caption"/>.
    /// </summary>
    public string CaptionDetail
    {
        get => (string)GetValue(CaptionDetailProperty);
        set => SetValue(CaptionDetailProperty, value);
    }

    /// <summary>
    /// Gets or sets the episode number shown large in the caption. An empty string leaves it out.
    /// </summary>
    public string EpisodeNumber
    {
        get => (string)GetValue(EpisodeNumberProperty);
        set => SetValue(EpisodeNumberProperty, value);
    }

    public TextAlignment HorizontalTextAlignment
    {
        [DynamicWindowsRuntimeCast(typeof(TextAlignment))]
        get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty);
        set => SetValue(HorizontalTextAlignmentProperty, value);
    }

    public ICommand? PlayCommand
    {
        get => (ICommand?)GetValue(PlayCommandProperty);
        set => SetValue(PlayCommandProperty, value);
    }

    public object? PlayCommandParameter
    {
        get => GetValue(PlayCommandParameterProperty);
        set => SetValue(PlayCommandParameterProperty, value);
    }

    public double ThumbnailHeight
    {
        get => (double)GetValue(ThumbnailHeightProperty);
        set => SetValue(ThumbnailHeightProperty, value);
    }

    /// <summary>Gets the tile's artwork, for an animation that carries it to another page.</summary>
    internal UIElement Art => ArtClip;

    private CompositionRoundedRectangleGeometry? _artClipGeometry;

    public CommonGridViewItem()
    {
        this.InitializeComponent();
        CornerRadius = AppearanceResources.TileCornerRadius;
        SizeChanged += OnSizeChanged;
    }

    /// <summary>
    /// Scales the art to match the state <see cref="Behaviors.MediaListViewItemBehavior"/> has just moved this tile to.
    /// </summary>
    /// <remarks>
    /// This reads the Windows animation setting each time rather than once at startup, because the user can change it
    /// while the app is open. With animations off the art stays at its normal size: the outline and the play button
    /// still say which tile is under the pointer.
    /// </remarks>
    /// <param name="stateName">The name of the visual state the tile is now in.</param>
    internal void UpdateArtScale(string stateName)
    {
        float scale = stateName switch
        {
            "PointerOver" => HoverArtScale,
            "Pressed" => PressedArtScale,
            _ => 1f
        };

        if (scale != 1f && !MotionHelper.IsMotionAllowed)
        {
            scale = 1f;
        }

        ArtImage.CenterPoint = new Vector3((float)ArtImage.ActualWidth / 2, (float)ArtImage.ActualHeight / 2, 0);
        ArtImage.Scale = new Vector3(scale, scale, 1);
    }

    /// <summary>
    /// Holds the tile in its hover look without a pointer, for the Appearance preview in Settings. Its play button
    /// does nothing there, so it leaves the tab order.
    /// </summary>
    internal void ShowAsPreview()
    {
        VisualStateManager.GoToState(this, "PointerOver", false);
        PlayButton.IsTabStop = false;
    }

    /// <summary>Redraws the tile with another corner radius, for the same preview. Tiles in the library take theirs once.</summary>
    internal void SetPreviewCorners(double radius)
    {
        CornerRadius = new CornerRadius(radius);
        Bindings.Update();
        UpdateArtClip(new Size(ArtClip.ActualWidth, ArtClip.ActualHeight));
    }

    /// <summary>An episode's title stays on one line beside its number, with the full title in the tile's name.</summary>
    private int GetTitleMaxLines(string episodeNumber) => string.IsNullOrEmpty(episodeNumber) ? 2 : 1;

    private string JoinCaption(string caption, string detail)
    {
        if (string.IsNullOrEmpty(detail)) return caption;
        return string.IsNullOrEmpty(caption) ? detail : $"{caption}, {detail}";
    }

    private CornerRadius GetOutlineCornerRadius(CornerRadius artRadius) => Grow(artRadius, OuterRingOffset);

    private CornerRadius GetInnerRingCornerRadius(CornerRadius artRadius) => Grow(artRadius, InnerRingOffset);

    /// <summary>A square tile keeps square rings.</summary>
    private static CornerRadius Grow(CornerRadius radius, double by) =>
        radius.TopLeft == 0 ? radius : new(radius.TopLeft + by, radius.TopRight + by, radius.BottomRight + by, radius.BottomLeft + by);

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool showWord = e.NewSize.Width >= WatchedChipWordMinWidth;
        WatchedChipText.Visibility = showWord ? Visibility.Visible : Visibility.Collapsed;
        WatchedChip.Padding = showWord ? new Thickness(8, 0, 8, 0) : new Thickness(5, 0, 5, 0);
    }

    private void ArtClip_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateArtClip(e.NewSize);
    }

    /// <summary>
    /// Rounds the art's corners and holds its 3% growth inside them. This is a composition clip because a panel's
    /// corner radius is only known to round its own background, and the art has to grow without its edges or the
    /// outline around it moving. Failing here costs only the rounded corners, so it must not take the page down.
    /// </summary>
    private void UpdateArtClip(Size size)
    {
        try
        {
            if (_artClipGeometry is null)
            {
                Visual visual = ElementCompositionPreview.GetElementVisual(ArtClip);
                Compositor compositor = visual.Compositor;
                _artClipGeometry = compositor.CreateRoundedRectangleGeometry();
                visual.Clip = compositor.CreateGeometricClip(_artClipGeometry);
            }

            // A circular tile asks for a radius far larger than itself. Composition does not clamp it the way XAML does.
            float radius = (float)Math.Min(CornerRadius.TopLeft, Math.Min(size.Width, size.Height) / 2);
            _artClipGeometry.Size = new Vector2((float)size.Width, (float)size.Height);
            _artClipGeometry.CornerRadius = new Vector2(radius, radius);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Could not clip tile art: {e}");
        }
    }
}
