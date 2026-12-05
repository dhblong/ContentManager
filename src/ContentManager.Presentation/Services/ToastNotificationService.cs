using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;

namespace ContentManager.Presentation.Services;

public sealed record ToastNotification(string Message, bool IsError);

public sealed class ToastNotificationService
{
    private static readonly TimeSpan DisplayDuration = TimeSpan.FromSeconds(5);

    public ObservableCollection<ToastNotification> Notifications { get; } = [];

    public void Show(string message, bool isError)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => Show(message, isError));
            return;
        }

        var notification = new ToastNotification(message, isError);
        Notifications.Insert(0, notification);
        var timer = new DispatcherTimer
        {
            Interval = DisplayDuration
        };
        EventHandler onTick = (_, _) => { };
        onTick = (_, _) =>
        {
            timer.Stop();
            timer.Tick -= onTick;
            Notifications.Remove(notification);
        };
        timer.Tick += onTick;
        timer.Start();
    }
}
