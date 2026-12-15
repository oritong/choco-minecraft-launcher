using System.Windows;
using System.Windows.Controls;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Controls;

public sealed class InstanceRowPresenter : ContentControl
{
    public InstanceRowPresenter()
    {
        DataContextChanged += (_, _) => RefreshRow();
    }

    public Func<MinecraftInstance, UIElement>? RowFactory { get; set; }

    public void RefreshRow()
    {
        Content = DataContext is MinecraftInstance instance ? RowFactory?.Invoke(instance) : null;
    }

}
