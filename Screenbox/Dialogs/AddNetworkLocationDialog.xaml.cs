using System;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Dialogs;

public sealed partial class AddNetworkLocationDialog : ContentDialog
{
    private Func<NetworkSourceInput, Task<NetworkSource>>? _saveCallback;
    private NetworkSource? _savedResult;
    private bool _displayNameEdited;

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    public AddNetworkLocationDialog()
    {
        this.DefaultStyleKey = typeof(ContentDialog);
        this.InitializeComponent();
        FlowDirection = GlobalizationHelper.GetFlowDirection();
        RequestedTheme = ((FrameworkElement)Window.Current.Content).RequestedTheme;
        FocusRetentionHelper.Attach(this, HostBox);
    }

    public static async Task<NetworkSource?> ShowAndSaveAsync(Func<NetworkSourceInput, Task<NetworkSource>> saveAsync)
    {
        ArgumentNullException.ThrowIfNull(saveAsync);
        var dialog = new AddNetworkLocationDialog
        {
            _saveCallback = saveAsync
        };

        ContentDialogResult result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? dialog._savedResult : null;
    }

    [DynamicWindowsRuntimeCast(typeof(ComboBoxItem))]
    private NetworkProtocol GetSelectedProtocol()
    {
        string? tag = (ProtocolBox.SelectedItem as ComboBoxItem)?.Tag as string;
        return tag switch
        {
            "Http" => NetworkProtocol.Http,
            "Https" => NetworkProtocol.Https,
            "Ftp" => NetworkProtocol.Ftp,
            "WebDav" => NetworkProtocol.WebDav,
            _ => NetworkProtocol.Smb
        };
    }

    private void ProtocolBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PortBox is null)
        {
            return;
        }

        int? defaultPort = NetworkSource.GetDefaultPort(GetSelectedProtocol());
        PortBox.PlaceholderText = defaultPort?.ToString() ?? string.Empty;
        UpdatePrimaryButtonState();
    }

    private void DisplayNameBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (DisplayNameBox.FocusState != FocusState.Unfocused)
        {
            _displayNameEdited = !string.IsNullOrWhiteSpace(DisplayNameBox.Text);
        }

        UpdatePrimaryButtonState();
    }

    private void InputField_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_displayNameEdited && ReferenceEquals(sender, HostBox))
        {
            DisplayNameBox.Text = HostBox.Text.Trim();
        }

        ErrorInfoBar.IsOpen = false;
        UpdatePrimaryButtonState();
    }

    private void UpdatePrimaryButtonState()
    {
        if (HostBox is null || PortBox is null)
        {
            return;
        }

        bool hasHost = !string.IsNullOrWhiteSpace(HostBox.Text);
        bool validPort = string.IsNullOrWhiteSpace(PortBox.Text) ||
                         (int.TryParse(PortBox.Text.Trim(), out int parsedPort) && parsedPort is >= 1 and <= 65535);
        IsPrimaryButtonEnabled = hasHost && validPort;
    }

    private async void ContentDialog_OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        try
        {
            string host = HostBox.Text.Trim();
            string name = string.IsNullOrWhiteSpace(DisplayNameBox.Text) ? host : DisplayNameBox.Text.Trim();

            int? port = null;
            if (!string.IsNullOrWhiteSpace(PortBox.Text))
            {
                if (!int.TryParse(PortBox.Text.Trim(), out int parsed) || parsed is < 1 or > 65535)
                {
                    ShowInlineError(Strings.Resources.NetworkInvalidInputError);
                    args.Cancel = true;
                    return;
                }

                port = parsed;
            }

            var input = new NetworkSourceInput(
                null,
                name,
                GetSelectedProtocol(),
                host,
                ShareBox.Text.Trim(),
                port,
                string.IsNullOrWhiteSpace(UsernameBox.Text) ? null : UsernameBox.Text.Trim(),
                string.IsNullOrEmpty(PasswordBox.Password) ? null : PasswordBox.Password,
                PinToHomeCheckBox.IsChecked == true);

            if (_saveCallback is not null)
            {
                _savedResult = await _saveCallback(input);
            }
        }
        catch (InvalidOperationException)
        {
            ShowInlineError(Strings.Resources.NetworkDuplicateSourceError);
            args.Cancel = true;
        }
        catch (ArgumentException)
        {
            ShowInlineError(Strings.Resources.NetworkInvalidInputError);
            args.Cancel = true;
        }
        catch (Exception ex)
        {
            ShowInlineError(ex.Message);
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void ShowInlineError(string message)
    {
        ErrorInfoBar.Message = message;
        ErrorInfoBar.IsOpen = true;
    }
}
