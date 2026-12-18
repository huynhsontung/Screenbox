using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Controls;

/// <summary>A still picture of the play bar in either style, for the Appearance preview in Settings.</summary>
public sealed partial class PlayBarPreview : UserControl
{
    public static readonly DependencyProperty IsExpressiveProperty = DependencyProperty.Register(
        nameof(IsExpressive), typeof(bool), typeof(PlayBarPreview), new PropertyMetadata(false));

    public bool IsExpressive
    {
        get => (bool)GetValue(IsExpressiveProperty);
        set => SetValue(IsExpressiveProperty, value);
    }

    public static readonly DependencyProperty BarScaleProperty = DependencyProperty.Register(
        nameof(BarScale), typeof(double), typeof(PlayBarPreview), new PropertyMetadata(1d));

    /// <summary>The Bar size setting's scale, which the row of buttons follows. The seek line keeps its size.</summary>
    public double BarScale
    {
        get => (double)GetValue(BarScaleProperty);
        set => SetValue(BarScaleProperty, value);
    }

    public PlayBarPreview()
    {
        this.InitializeComponent();
    }

    private Visibility GetVisibility(bool isExpressive, bool showWhen) => isExpressive == showWhen ? Visibility.Visible : Visibility.Collapsed;
}
