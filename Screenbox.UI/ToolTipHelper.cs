using System.Globalization;
using Windows.Devices.Input;
using Windows.UI.Xaml.Input;

namespace Screenbox.UI;

/// <summary>
/// Provides <see langword="static"/> helper methods for formatting tooltip content.
/// </summary>
public static class ToolTipHelper
{
    private static readonly KeyboardCapabilities _keyboardCapabilities = new();

    private static readonly bool _isHebrewCulture =
        CultureInfo.CurrentCulture.TwoLetterISOLanguageName is "he";

    /// <summary>
    /// Appends a keyboard accelerator to the provided tooltip text.
    /// </summary>
    /// <example>
    /// In this example, we specify the ToolTip for a Button. The tooltip
    /// includes information about the keyboard accelerator, displayed as
    /// "Create a new document (Ctrl+Alt+N)".
    /// <code lang="xml"><![CDATA[
    /// <Button x:Name="NewButton"
    ///         Content="New"
    ///         ToolTipService.ToolTip="{x:Bind local:ToolTipHelper.AppendKeyboardAccelerator('Create a new document', NewButton.KeyboardAccelerators[0])}">
    ///     <Button.KeyboardAccelerators>
    ///         <KeyboardAccelerator Key="N" Modifiers="Control,Menu" />
    ///     </Button.KeyboardAccelerators>
    /// </Button>
    /// ]]></code>
    /// <code lang="C#">
    /// var accelerator = new KeyboardAccelerator()
    /// {
    ///     Key = VirtualKey.N,
    ///     Modifiers = VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu
    /// };
    /// var toolTipContent = ToolTipHelper.AppendKeyboardAccelerator("Create a new document", accelerator);
    /// var button = new Button() { Content = "New" };
    /// button.KeyboardAccelerators.Add(accelerator);
    /// ToolTipService.SetToolTip(button, toolTipContent);
    /// </code>
    /// </example>
    /// <param name="toolTipText">The text of the tooltip.</param>
    /// <param name="accelerator">The keyboard accelerator to accompany the text of the tooltip.</param>
    /// <returns>The tooltip text with information about the keyboard accelerator.</returns>
    public static string AppendKeyboardAccelerator(string toolTipText, KeyboardAccelerator? accelerator)
    {
        if (accelerator is null || !accelerator.IsEnabled || _keyboardCapabilities.KeyboardPresent == 0)
        {
            return toolTipText;
        }

        return FormatToolTipText(toolTipText, KeyboardAcceleratorHelper.ToDisplayName(accelerator));
    }

    private static string FormatToolTipText(string toolTipText, string acceleratorText)
    {
        if (string.IsNullOrEmpty(acceleratorText))
        {
            return toolTipText;
        }

        if (string.IsNullOrEmpty(toolTipText))
        {
            return acceleratorText;
        }

        // For Hebrew, we enclose the accelerator text in left-to-right (LTR) embedding marks
        // to ensure modifiers appear before any translated key.
        // Example: הסר+Ctrl+Alt ["Clear"+Ctrl+Alt] becomes Ctrl+Alt+הסר [Ctrl+Alt+"Clear"]
        return _isHebrewCulture
            ? $"{toolTipText} \u202A({acceleratorText})\u202C"
            : $"{toolTipText} ({acceleratorText})";
    }
}
