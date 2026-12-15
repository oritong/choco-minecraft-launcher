using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ChocoMochaLauncher.Services;

namespace ChocoMochaLauncher.Controls;

public static class ScrollFactories
{
    public static ScrollViewer ChocoPage(UIElement content)
    {
        var viewer = Create(content);
        viewer.Focusable = false;
        viewer.IsTabStop = false;
        if (Application.Current.TryFindResource("ChocoPageScrollViewer") is Style style)
        {
            viewer.Style = style;
        }
        return viewer;
    }

    public static ScrollViewer ChocoNested(UIElement content, double maxHeight, int tabIndex)
    {
        var viewer = Create(content);
        viewer.MaxHeight = maxHeight;
        viewer.Focusable = true;
        viewer.IsTabStop = true;
        KeyboardNavigation.SetTabIndex(viewer, tabIndex);
        return viewer;
    }

    private static ScrollViewer Create(UIElement content)
    {
        var viewer = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false,
            Focusable = false,
            IsTabStop = false
        };
        ChocoScrollBehavior.SetWheelStep(viewer, ChocoScrollBehavior.DefaultWheelStep);
        return viewer;
    }
}
