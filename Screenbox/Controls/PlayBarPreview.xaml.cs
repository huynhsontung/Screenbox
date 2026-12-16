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

    public PlayBarPreview()
    {
        this.InitializeComponent();
    }

    private Visibility GetVisibility(bool isExpressive, bool showWhen) => isExpressive == showWhen ? Visibility.Visible : Visibility.Collapsed;
}
