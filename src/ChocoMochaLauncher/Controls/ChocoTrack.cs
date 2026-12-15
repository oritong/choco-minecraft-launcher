using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ChocoMochaLauncher.Controls;

/// <summary>
/// Custom ScrollBar Track that preserves WPF Track's visibility and binding lifecycle
/// via base.ArrangeOverride while enforcing a minimum thumb length (DIPs) and 1:1
/// drag/point conversion math.
/// </summary>
public sealed class ChocoTrack : Track
{
    public static readonly DependencyProperty MinThumbLengthProperty = DependencyProperty.Register(
        nameof(MinThumbLength),
        typeof(double),
        typeof(ChocoTrack),
        new FrameworkPropertyMetadata(36.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    private double _lastTrackLength;
    private double _lastThumbLength;
    private double _lastRange;

    public double MinThumbLength
    {
        get => (double)GetValue(MinThumbLengthProperty);
        set => SetValue(MinThumbLengthProperty, value);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var baseResult = base.ArrangeOverride(arrangeSize);

        var range = Maximum - Minimum;
        var viewport = ViewportSize;
        var isVertical = Orientation == Orientation.Vertical;
        var trackLength = isVertical ? arrangeSize.Height : arrangeSize.Width;

        if (Thumb is null || double.IsNaN(viewport) || viewport <= 0 || range <= 0 || trackLength <= 0)
        {
            _lastTrackLength = trackLength;
            _lastThumbLength = 0;
            _lastRange = 0;
            return baseResult;
        }

        if (Thumb.Visibility != Visibility.Visible)
        {
            Thumb.Visibility = Visibility.Visible;
        }

        var totalExtent = range + viewport;
        var proportion = totalExtent > 0 ? Math.Clamp(viewport / totalExtent, 0.0, 1.0) : 1.0;
        var floor = Math.Max(0.0, MinThumbLength);
        var thumbLength = Math.Clamp(Math.Max(trackLength * proportion, Math.Min(floor, trackLength)), 0.0, trackLength);
        var remainingTrack = Math.Max(0.0, trackLength - thumbLength);
        var normalized = Math.Clamp((Value - Minimum) / range, 0.0, 1.0);

        var fromStart = isVertical
            ? (IsDirectionReversed ? normalized : 1.0 - normalized)
            : (IsDirectionReversed ? 1.0 - normalized : normalized);
        var thumbStart = remainingTrack * fromStart;
        var beforeLength = Math.Max(0.0, thumbStart);
        var afterStart = Math.Min(trackLength, thumbStart + thumbLength);
        var afterLength = Math.Max(0.0, trackLength - afterStart);

        var firstButton = isVertical
            ? (IsDirectionReversed ? DecreaseRepeatButton : IncreaseRepeatButton)
            : (IsDirectionReversed ? IncreaseRepeatButton : DecreaseRepeatButton);
        var secondButton = isVertical
            ? (IsDirectionReversed ? IncreaseRepeatButton : DecreaseRepeatButton)
            : (IsDirectionReversed ? DecreaseRepeatButton : IncreaseRepeatButton);

        if (isVertical)
        {
            firstButton?.Arrange(new Rect(0, 0, arrangeSize.Width, beforeLength));
            Thumb.Arrange(new Rect(0, thumbStart, arrangeSize.Width, thumbLength));
            secondButton?.Arrange(new Rect(0, afterStart, arrangeSize.Width, afterLength));
        }
        else
        {
            firstButton?.Arrange(new Rect(0, 0, beforeLength, arrangeSize.Height));
            Thumb.Arrange(new Rect(thumbStart, 0, thumbLength, arrangeSize.Height));
            secondButton?.Arrange(new Rect(afterStart, 0, afterLength, arrangeSize.Height));
        }

        _lastTrackLength = trackLength;
        _lastThumbLength = thumbLength;
        _lastRange = range;
        return arrangeSize;
    }

    public override double ValueFromDistance(double horizontal, double vertical)
    {
        var remaining = _lastTrackLength - _lastThumbLength;
        if (remaining <= 0 || _lastRange <= 0)
            return base.ValueFromDistance(horizontal, vertical);

        var scale = _lastRange / remaining;
        return Orientation == Orientation.Vertical
            ? (IsDirectionReversed ? vertical : -vertical) * scale
            : (IsDirectionReversed ? -horizontal : horizontal) * scale;
    }

    public override double ValueFromPoint(Point pt)
    {
        var remaining = _lastTrackLength - _lastThumbLength;
        if (remaining <= 0 || _lastRange <= 0)
            return base.ValueFromPoint(pt);

        var isVertical = Orientation == Orientation.Vertical;
        var coord = isVertical ? pt.Y : pt.X;
        var centered = Math.Clamp(coord - _lastThumbLength * 0.5, 0.0, remaining);
        var ratio = centered / remaining;
        var normalized = isVertical ? (IsDirectionReversed ? ratio : 1.0 - ratio) : (IsDirectionReversed ? 1.0 - ratio : ratio);
        return Minimum + normalized * _lastRange;
    }
}
