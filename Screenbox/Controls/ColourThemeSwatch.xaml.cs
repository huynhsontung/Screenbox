using System;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

using RadialGradientBrush = Microsoft.UI.Xaml.Media.RadialGradientBrush;

namespace Screenbox.Controls;

/// <summary>A small drawn window in the colours of one colour theme, for its card in Settings.</summary>
public sealed partial class ColourThemeSwatch : UserControl
{
    public ColourThemeSwatch()
    {
        this.InitializeComponent();
    }

    /// <summary>Draws the theme as it would look on a dark, Ultra dark or light page, in its own accent.</summary>
    internal void Show(ColourThemeOption option, bool isDarkTheme, bool isUltraDark)
    {
        ColourTheme theme = ColourThemes.Get(option);
        ThemeColours colours = ColourThemes.GetColours(option, isDarkTheme, isUltraDark);

        PageTopStop.Color = colours.PageTop;
        PageStop.Color = colours.Page;
        PaneBrush.Color = colours.PageTop;
        PaneEdgeBrush.Color = colours.StrokeSubtle;
        PipBrush.Color = colours.Accent;
        TitleBrush.Color = colours.Text;
        FirstTileBrush.Color = colours.SurfacePressed;
        FirstTileEdgeBrush.Color = colours.StrokeSubtle;
        SecondTileBrush.Color = colours.SurfaceHover;
        SecondTileEdgeBrush.Color = colours.StrokeSubtle;
        ButtonBrush.Color = colours.Accent;

        var tileCorners = new CornerRadius(theme.TileRadius / 2);
        FirstTile.CornerRadius = tileCorners;
        SecondTile.CornerRadius = tileCorners;

        Color glow = ColourThemes.GetGlowColour(option, AccentOption.Theme, colours.Accent, isDarkTheme);
        Glow.Background = CreateGlow(theme.Glow[0], glow, isDarkTheme);
        SecondGlow.Background = theme.Glow.Count > 1 ? CreateGlow(theme.Glow[1], glow, isDarkTheme) : null;
    }

    private static RadialGradientBrush CreateGlow(GlowPatch patch, Color colour, bool isDarkTheme)
    {
        Point centre = new(patch.CenterX, patch.CenterY);
        var brush = new RadialGradientBrush
        {
            Center = centre,
            GradientOrigin = centre,
            RadiusX = patch.RadiusX,
            RadiusY = patch.RadiusY,
        };
        byte alpha = (byte)Math.Round((isDarkTheme ? patch.DarkOpacity : patch.LightOpacity) * 255);
        brush.GradientStops.Add(new GradientStop { Offset = 0, Color = Color.FromArgb(alpha, colour.R, colour.G, colour.B) });
        brush.GradientStops.Add(new GradientStop { Offset = patch.EndStop, Color = Color.FromArgb(0, colour.R, colour.G, colour.B) });
        return brush;
    }
}
