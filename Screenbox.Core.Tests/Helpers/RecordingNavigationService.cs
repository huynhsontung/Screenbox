using System;
using System.Collections.Generic;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class RecordingNavigationService : INavigationService
{
    public event EventHandler? Navigated;

    public Dictionary<Type, Type> PageMappings { get; } = [];
    public List<(Type ViewModelType, object? Parameter)> NavigateCalls { get; } = [];
    public List<(Type ParentVmType, Type TargetVmType, object? Parameter)> NavigateChildCalls { get; } = [];
    public List<(Type ViewModelType, object? Parameter)> NavigateExistingCalls { get; } = [];

    public void Navigate(Type vmType, object? parameter = null)
    {
        NavigateCalls.Add((vmType, parameter));
    }

    public void NavigateChild(Type parentVmType, Type targetVmType, object? parameter = null)
    {
        NavigateChildCalls.Add((parentVmType, targetVmType, parameter));
    }

    public void NavigateExisting(Type vmType, object? parameter = null)
    {
        NavigateExistingCalls.Add((vmType, parameter));
    }

    public bool TryGetPageType(Type vmType, out Type pageType)
    {
        if (PageMappings.TryGetValue(vmType, out Type? mapped))
        {
            pageType = mapped;
            return true;
        }

        pageType = typeof(object);
        return false;
    }

    public void RaiseNavigated() => Navigated?.Invoke(this, EventArgs.Empty);
}
