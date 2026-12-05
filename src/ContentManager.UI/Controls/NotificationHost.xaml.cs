using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace ContentManager.UI.Controls;

public partial class NotificationHost : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource),
        typeof(IEnumerable),
        typeof(NotificationHost),
        new PropertyMetadata(null));

    public NotificationHost()
    {
        InitializeComponent();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }
}
