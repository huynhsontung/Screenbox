using System;
using System.Diagnostics;
using Windows.UI.Xaml.Media;

namespace Screenbox.Helpers;

/// <summary>
/// Moves a number to a new value over 0.2 s, for things a storyboard cannot reach, such as a corner radius or a shape.
/// With motion off it changes at once.
/// </summary>
/// <param name="apply">Called on the UI thread with each value.</param>
internal sealed class ValueTween(Action<double> apply)
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(200);

    private readonly Stopwatch _clock = new();
    private double _from;
    private double _to = double.NaN;

    /// <summary>Gets the value now.</summary>
    public double Value { get; private set; }

    public void MoveTo(double value, bool animate)
    {
        animate &= MotionHelper.IsMotionAllowed;
        if (value == _to && (animate || Value == _to)) return;

        CompositionTarget.Rendering -= OnRendering;
        _from = Value;
        _to = value;
        if (animate)
        {
            _clock.Restart();
            CompositionTarget.Rendering += OnRendering;
        }
        else
        {
            Value = value;
            apply(value);
        }
    }

    private void OnRendering(object? sender, object e)
    {
        double progress = Math.Min(1, _clock.Elapsed / Duration);
        if (progress >= 1) CompositionTarget.Rendering -= OnRendering;

        Value = progress >= 1 ? _to : _from + ((_to - _from) * (1 - Math.Pow(1 - progress, 3)));
        apply(Value);
    }
}
