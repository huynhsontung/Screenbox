using System;
using System.Collections.Generic;
using System.Numerics;
using CommunityToolkit.WinUI;
using Screenbox.Core.Models;
using Screenbox.Helpers;
using Screenbox.Pages;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;

namespace Screenbox.Controls;

/// <summary>What a <see cref="LoadingSkeleton"/> stands in for.</summary>
public enum SkeletonTileKind
{
    /// <summary>The wide tiles of videos and folders.</summary>
    Wide,

    /// <summary>The square tiles of albums.</summary>
    Square,

    /// <summary>The round tiles of artists, with their names centred.</summary>
    Round,

    /// <summary>The rows of a list.</summary>
    Row,
}

/// <summary>A heading that is itself still unknown, so it is drawn as a block.</summary>
public enum SkeletonHeading
{
    /// <summary>No heading.</summary>
    None,

    /// <summary>A shelf's title.</summary>
    Title,

    /// <summary>The bar over a group, such as the songs under one letter.</summary>
    Group,
}

/// <summary>
/// Draws placeholder tiles where a page's own will appear, at the current tile size and corner radius. They show once
/// the wait has lasted 0.15 seconds. The headings of <see cref="Categories"/> are known, so they are real and show at once.
/// </summary>
/// <remarks>
/// One soft band of light passes over the whole group, which says that the page is working and has not stopped. With
/// motion off, and in High Contrast, the blocks are still.
/// </remarks>
public sealed partial class LoadingSkeleton : UserControl
{
    private const double BandWidth = 520;

    /// <summary>The container margin around every tile in a grid, on its right and bottom.</summary>
    private const double TileMargin = 4;

    /// <summary>How tall a tile is below its art: the text, and the padding above and below.</summary>
    private const double TileTextHeight = 75;

    private static readonly TimeSpan ShowDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan PassTime = TimeSpan.FromMilliseconds(1800);
    private static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(500);

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(LoadingSkeleton), new PropertyMetadata(false, static (d, _) => ((LoadingSkeleton)d).OnIsActiveChanged()));

    /// <summary>Gets or sets whether the page is waiting with nothing to show.</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>Gets or sets what the blocks stand in for.</summary>
    public SkeletonTileKind TileKind { get; set; }

    /// <summary>Gets or sets the heading drawn as a block above the tiles.</summary>
    public SkeletonHeading Heading { get; set; }

    /// <summary>Gets or sets whether the tiles are one row that runs off the side, as on a Home shelf.</summary>
    public bool IsShelf { get; set; }

    /// <summary>Gets or sets a library's categories, each drawn as its own section.</summary>
    public IReadOnlyList<FolderCategoryDto>? Categories
    {
        get => _categories;
        set
        {
            _categories = value;
            if (IsActive) Build();
        }
    }

    private readonly DispatcherTimer _delay = new() { Interval = ShowDelay };
    private readonly List<(Border Area, ContainerVisual Visual)> _drawn = [];
    private IReadOnlyList<FolderCategoryDto>? _categories;
    private CompositionPropertySet? _band;
    private bool _isDue;

    private readonly record struct Block(double X, double Y, double Width, double Height, double Radius);

    public LoadingSkeleton()
    {
        this.InitializeComponent();
        Visual visual = ElementCompositionPreview.GetElementVisual(this);
        visual.Clip = visual.Compositor.CreateInsetClip();
        _delay.Tick += Delay_OnTick;
        SizeChanged += (_, _) => Build();
        ActualThemeChanged += (_, _) => Build();
        MotionHelper.FollowMotion(this, Build);
        Unloaded += (_, _) => Stop();
        RegisterPropertyChangedCallback(PaddingProperty, (_, _) => Build());
    }

    /// <summary>For a page whose list is still being read and has nothing in it yet.</summary>
    public static bool IsWaiting(bool isLoading, int count) => isLoading && count == 0;

    /// <summary>For the loading line over a list that is still growing, once the blocks have gone.</summary>
    public static Visibility ShowWhileGrowing(bool isLoading, int count) => isLoading && count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnIsActiveChanged()
    {
        Visibility = IsActive ? Visibility.Visible : Visibility.Collapsed;
        _isDue = false;
        if (IsActive)
        {
            Build();
        }
        else
        {
            Stop();
        }
    }

    private void Delay_OnTick(object? sender, object e)
    {
        _delay.Stop();
        if (!IsActive) return;
        _isDue = true;
        Build();

        // From the page, because a screen reader is not told of this control.
        if (this.FindAscendant<Page>() is { } page) AnnouncementHelper.Announce(page, Strings.Resources.Loading);
    }

    private void Stop()
    {
        _delay.Stop();
        Clear();
    }

    private void Clear()
    {
        foreach ((Border area, ContainerVisual visual) in _drawn)
        {
            ElementCompositionPreview.SetElementChildVisual(area, null);
            visual.Dispose();
        }

        _drawn.Clear();
        _band?.StopAnimation("X");
        _band?.Dispose();
        _band = null;
        Sections.Children.Clear();
    }

    private void Build()
    {
        Clear();
        double width = ActualWidth - Padding.Left - Padding.Right;
        if (!IsActive || width <= 0) return;

        // Stopped when the control was taken off the page, which can be before it was due.
        if (!_isDue) _delay.Start();

        Sections.Margin = new Thickness(Padding.Left, 0, 0, 0);
        Sections.Width = width;
        if (_categories is { Count: > 0 } categories)
        {
            for (int i = 0; i < categories.Count && GetSectionsHeight() < ActualHeight; i++)
            {
                Sections.Children.Add(CreateCategoryHeading(categories[i], isFirst: i == 0));
                if (!categories[i].IsCollapsed && categories[i].FolderPaths.Count > 0) AddTiles(width, categories[i].FolderPaths.Count);
            }
        }
        else
        {
            AddHeadingBlock(width);
            AddTiles(width, int.MaxValue);
        }

        // Everywhere else the page gives the control its height. A shelf sits in a scrolling page, so it sets its own.
        if (IsShelf) Height = GetSectionsHeight();
    }

    private double GetSectionsHeight()
    {
        Sections.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Sections.DesiredSize.Height;
    }

    /// <summary>The same heading the page shows once it has loaded, without its count and buttons.</summary>
    [DynamicWindowsRuntimeCast(typeof(Style))]
    private static StackPanel CreateCategoryHeading(FolderCategoryDto category, bool isFirst)
    {
        Thickness margin = FolderViewPage.GetCategoryHeaderMargin(isFirst);
        var chevron = new FontIcon
        {
            FontSize = 16,
            Glyph = FolderViewPage.GetChevronGlyph(category.IsCollapsed),
            MirroredWhenRightToLeft = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        var name = new TextBlock { Style = (Style)Application.Current.Resources["SectionHeaderTextBlockStyle"], Text = category.Name };
        AutomationProperties.SetAccessibilityView(chevron, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(name, AccessibilityView.Raw);

        // 4, 2 and the 1 px edge are the heading button's own.
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(5, margin.Top + 1, 0, margin.Bottom + 3),
            Children = { chevron, name }
        };
    }

    [DynamicWindowsRuntimeCast(typeof(double))]
    private void AddHeadingBlock(double width)
    {
        switch (Heading)
        {
            case SkeletonHeading.Title:
                // As tall as a section title's line, with the 16 px a shelf leaves under it.
                AddArea(width, 60, [new Block(4, 10, 220, 24, 4)]);
                break;
            case SkeletonHeading.Group:
                double height = (double)Application.Current.Resources["GridViewHeaderItemMinHeight"];
                AddArea(width, height + TileMargin, [new Block(4, 0, width - 8, height, 4)]);
                break;
        }
    }

    private void AddTiles(double width, int count)
    {
        if (TileKind == SkeletonTileKind.Row)
        {
            const double rowHeight = 48;
            int rows = GetRowCount(rowHeight);
            List<Block> bars = [];
            for (int i = 0; i < rows; i++)
            {
                double y = i * rowHeight;
                bars.Add(new Block(20, y + 16, 16, 16, 4));
                bars.Add(new Block(56, y + 18, Math.Min(i % 3 == 1 ? 180 : 240, width / 2), 12, 4));
                bars.Add(new Block(width - 64, y + 19, 44, 10, 4));
            }

            AddArea(width, rows * rowHeight, bars);
            return;
        }

        string size = TileKind == SkeletonTileKind.Wide ? "WideGridViewItem" : "CommonGridViewItem";
        double tileWidth = AppearanceResources.TileSize(size + "Width");
        double artWidth = tileWidth - 8;
        double artHeight = AppearanceResources.TileSize(size + "ThumbnailHeight");
        double pitchX = tileWidth + TileMargin;
        double pitchY = artHeight + TileTextHeight + TileMargin;
        bool isRound = TileKind == SkeletonTileKind.Round;

        int columns = Math.Max(1, (int)(IsShelf ? Math.Ceiling(width / pitchX) : Math.Floor(width / pitchX)));
        int tiles = IsShelf ? columns : (int)Math.Min(count, (long)columns * GetRowCount(pitchY));
        List<Block> blocks = [];
        for (int i = 0; i < tiles; i++)
        {
            double x = i % columns * pitchX + 4;
            double y = i / columns * pitchY;
            double titleWidth = artWidth * 0.59;
            double captionWidth = artWidth * 0.82;
            blocks.Add(new Block(x, y + 4, artWidth, artHeight, isRound ? Math.Min(artWidth, artHeight) / 2 : AppearanceResources.TileRadius));
            blocks.Add(new Block(isRound ? x + (artWidth - titleWidth) / 2 : x, y + artHeight + 13, titleWidth, 12, 4));

            // An artist's tile has a name and nothing under it.
            if (!isRound) blocks.Add(new Block(x, y + artHeight + 34, captionWidth, 9, 4));
        }

        AddArea(width, (tiles + columns - 1) / columns * pitchY, blocks);
    }

    /// <summary>How many rows reach the bottom of the page from here.</summary>
    private int GetRowCount(double rowHeight) => Math.Max(1, (int)Math.Ceiling((ActualHeight - GetSectionsHeight()) / rowHeight));

    private void AddArea(double width, double height, List<Block> blocks)
    {
        var area = new Border { Height = height };
        Sections.Children.Add(area);
        if (_isDue) Draw(area, width, blocks);
    }

    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    private void Draw(Border area, double width, List<Block> blocks)
    {
        Compositor compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        bool isHighContrast = new AccessibilitySettings().HighContrast;

        // High Contrast's hover colour is its selection colour, which would make every block look chosen.
        Color colour = isHighContrast
            ? new UISettings().UIElementColor(UIElementType.GrayText)
            : ((SolidColorBrush)BlockColour.Background).Color;
        CompositionColorBrush fill = compositor.CreateColorBrush(colour);
        CompositionLinearGradientBrush? light = null;
        if (MotionHelper.IsMotionAllowed && !isHighContrast)
        {
            light = compositor.CreateLinearGradientBrush();
            light.EndPoint = Vector2.UnitX;
            light.ColorStops.Add(compositor.CreateColorGradientStop(0, colour));
            light.ColorStops.Add(compositor.CreateColorGradientStop(0.5f, ((SolidColorBrush)BandColour.Background).Color));
            light.ColorStops.Add(compositor.CreateColorGradientStop(1, colour));
            _band ??= StartBand(compositor, width);
        }

        ContainerVisual group = compositor.CreateContainerVisual();
        foreach (Block block in blocks)
        {
            SpriteVisual visual = compositor.CreateSpriteVisual();
            visual.Brush = fill;
            visual.Offset = new Vector3((float)block.X, (float)block.Y, 0);
            visual.Size = new Vector2((float)block.Width, (float)block.Height);
            CompositionRoundedRectangleGeometry shape = compositor.CreateRoundedRectangleGeometry();
            shape.Size = visual.Size;
            shape.CornerRadius = new Vector2((float)block.Radius);
            visual.Clip = compositor.CreateGeometricClip(shape);
            if (light is not null && _band is not null)
            {
                // Each block shows the part of the one band that is over it.
                SpriteVisual band = compositor.CreateSpriteVisual();
                band.Brush = light;
                band.Size = new Vector2((float)BandWidth, (float)block.Height);
                ExpressionAnimation follow = compositor.CreateExpressionAnimation("band.X - left");
                follow.SetReferenceParameter("band", _band);
                follow.SetScalarParameter("left", (float)block.X);
                band.StartAnimation("Offset.X", follow);
                visual.Children.InsertAtTop(band);
            }

            group.Children.InsertAtTop(visual);
        }

        ElementCompositionPreview.SetElementChildVisual(area, group);
        _drawn.Add((area, group));
    }

    /// <summary>Moves one band across the whole group: 1.8 seconds a pass, then half a second of rest.</summary>
    private static CompositionPropertySet StartBand(Compositor compositor, double width)
    {
        CompositionPropertySet band = compositor.CreatePropertySet();
        band.InsertScalar("X", -(float)BandWidth);
        ScalarKeyFrameAnimation pass = compositor.CreateScalarKeyFrameAnimation();
        pass.Duration = PassTime + RestTime;
        pass.IterationBehavior = AnimationIterationBehavior.Forever;
        pass.InsertKeyFrame(0, -(float)BandWidth);
        pass.InsertKeyFrame((float)(PassTime / pass.Duration), (float)width, compositor.CreateLinearEasingFunction());
        pass.InsertKeyFrame(1, (float)width);
        band.StartAnimation("X", pass);
        return band;
    }
}
