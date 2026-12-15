using System.Windows;
using System.Windows.Controls;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Controls;

public sealed class ResourceRowPresenter : ContentControl
{
    public ResourceRowPresenter()
    {
        DataContextChanged += (_, _) => RefreshRow();
    }

    public Func<InstanceResourceItem, UIElement>? RowFactory { get; set; }

    public void RefreshRow()
    {
        Content = DataContext is InstanceResourceItem item ? RowFactory?.Invoke(item) : null;
    }
}
