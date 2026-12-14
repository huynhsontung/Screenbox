using System;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubPlayerFocusService : IPlayerFocusService
{
    private bool _isInputPaneOpen;

    public event EventHandler? FocusChanged;

    public event EventHandler<bool>? InputPaneVisibilityChanged;

    public bool IsInputPaneOpen => _isInputPaneOpen;

    public bool HasBlockingPopupOrEngagedSlider { get; set; }

    public bool IsFocusOnHiddenTarget { get; set; }

    public void RaiseFocusChanged()
    {
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetInputPaneOpen(bool isOpen)
    {
        if (_isInputPaneOpen == isOpen)
        {
            return;
        }

        _isInputPaneOpen = isOpen;
        InputPaneVisibilityChanged?.Invoke(this, isOpen);
    }
}
