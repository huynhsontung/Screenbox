using System;

namespace Screenbox.Core;

/// <summary>
/// Carries the root navigation ViewModel type and optional navigation parameter for nested page routing.
/// </summary>
public sealed class NavigationMetadata
{
    /// <summary>
    /// Gets the ViewModel type of the root navigation shell item associated with the target page.
    /// </summary>
    public Type RootViewModelType { get; }

    /// <summary>
    /// Gets the optional navigation parameter passed to the destination page.
    /// </summary>
    public object? Parameter { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="NavigationMetadata"/> class.
    /// </summary>
    /// <param name="rootViewModelType">The ViewModel type of the root navigation item.</param>
    /// <param name="parameter">The optional navigation parameter.</param>
    public NavigationMetadata(Type rootViewModelType, object? parameter)
    {
        RootViewModelType = rootViewModelType;
        Parameter = parameter;
    }
}
