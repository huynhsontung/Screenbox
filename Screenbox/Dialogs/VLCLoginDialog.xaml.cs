using System;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The Content Dialog item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Dialogs;

/// <summary>
/// Represents credentials submitted from <see cref="VLCLoginDialog"/>.
/// </summary>
public readonly record struct VlcLoginCredentials(string? Username, string Password, bool StoreCredential);

public sealed partial class VLCLoginDialog : ContentDialog, IVlcLoginDialog
{
    public static readonly DependencyProperty UsernameProperty = DependencyProperty.Register(
        nameof(Username),
        typeof(string),
        typeof(VLCLoginDialog),
        new PropertyMetadata(null));

    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(
        nameof(Password),
        typeof(string),
        typeof(VLCLoginDialog),
        new PropertyMetadata(null));

    public string? Text { get; set; }

    public string? Username
    {
        get => (string?)GetValue(UsernameProperty);
        set => SetValue(UsernameProperty, value);
    }

    public string Password
    {
        get => (string)GetValue(PasswordProperty);
        set => SetValue(PasswordProperty, value);
    }

    public bool StoreCredential { get; set; }

    public bool AskStoreCredential { get; set; }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    public VLCLoginDialog()
    {
        this.InitializeComponent();
        FlowDirection = GlobalizationHelper.GetFlowDirection();
        RequestedTheme = ((FrameworkElement)Window.Current.Content).RequestedTheme;
    }

    /// <summary>
    /// Displays the login dialog on the current UI thread and returns the entered credentials,
    /// or <see langword="null"/> if the dialog was dismissed.
    /// </summary>
    public static async Task<VlcLoginCredentials?> GetCredentialsAsync(
        string? title,
        string? text,
        string? defaultUsername,
        bool askStoreCredential,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        VLCLoginDialog dialog = new()
        {
            Title = title ?? string.Empty,
            Text = text,
            Username = defaultUsername,
            AskStoreCredential = askStoreCredential,
            DefaultButton = ContentDialogButton.Primary
        };

        ContentDialogResult result = await dialog.ShowAsync().AsTask(cancellationToken);
        return result == ContentDialogResult.Primary
            ? new VlcLoginCredentials(dialog.Username, dialog.Password, dialog.StoreCredential)
            : null;
    }
}
