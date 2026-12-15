using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ChocoMochaLauncher.Services;

/// <summary>Applies a stable pixel based wheel step to all launcher scroll surfaces.</summary>
public static class ChocoScrollBehavior
{
    public const double DefaultWheelStep = 48d;

    public static readonly DependencyProperty WheelStepProperty = DependencyProperty.RegisterAttached(
        "WheelStep", typeof(double), typeof(ChocoScrollBehavior),
        new PropertyMetadata(DefaultWheelStep, OnWheelStepChanged));

    static ChocoScrollBehavior()
    {
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnAnyPreviewMouseWheel), true);
    }

    public static void EnsureInitialized() { }

    public static void SetWheelStep(DependencyObject element, double value) => element.SetValue(WheelStepProperty, value);
    public static double GetWheelStep(DependencyObject element) => (double)element.GetValue(WheelStepProperty);

    private static void OnWheelStepChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not ScrollViewer viewer) return;
        viewer.PreviewMouseWheel -= OnPreviewMouseWheel;
        if (args.NewValue is double step && step > 0)
            viewer.PreviewMouseWheel += OnPreviewMouseWheel;
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs args)
    {
        if (sender is ScrollViewer viewer) ScrollFromSource(viewer, args);
    }

    private static void OnAnyPreviewMouseWheel(object sender, MouseWheelEventArgs args)
    {
        if (sender is not ScrollViewer current) return;
        ScrollFromSource(current, args);
    }

    private static void ScrollFromSource(ScrollViewer routeViewer, MouseWheelEventArgs args)
    {
        if (args.Handled) return;
        var delta = -args.Delta / 120d * DefaultWheelStep;
        if (Math.Abs(delta) < 0.01) return;

        var nearest = FindNearestScrollViewer(args.OriginalSource as DependencyObject) ?? routeViewer;
        var candidate = nearest;
        while (candidate is not null)
        {
            var next = Math.Clamp(candidate.VerticalOffset + delta, 0, candidate.ScrollableHeight);
            if (candidate.ScrollableHeight > 0 && Math.Abs(next - candidate.VerticalOffset) >= 0.5)
            {
                candidate.ScrollToVerticalOffset(next);
                args.Handled = true;
                return;
            }
            if (ReferenceEquals(candidate, routeViewer)) break;
            candidate = FindParentScrollViewer(candidate);
        }
    }

    private static ScrollViewer? FindNearestScrollViewer(DependencyObject? source)
    {
        for (var current = source; current is not null; current = GetParent(current))
            if (current is ScrollViewer viewer) return viewer;
        return null;
    }

    private static ScrollViewer? FindParentScrollViewer(DependencyObject source)
    {
        for (var current = GetParent(source); current is not null; current = GetParent(current))
            if (current is ScrollViewer viewer) return viewer;
        return null;
    }

    private static DependencyObject? GetParent(DependencyObject element)
    {
        if (element is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var visualParent = VisualTreeHelper.GetParent(element);
            if (visualParent is not null) return visualParent;
        }
        return element is FrameworkElement frameworkElement ? frameworkElement.Parent : null;
    }
}
