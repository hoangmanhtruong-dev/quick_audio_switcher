using System.Windows;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Drop-in replacement for <see cref="MessageBox"/> that shows the app's own Fluent dialog.
    /// Same argument order and the same <see cref="MessageBoxResult"/>, so call sites only change the class name.
    /// Must be called on the UI thread.
    /// </summary>
    public static class AppDialog
    {
        public static MessageBoxResult Show(string message, string title,
            MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage image = MessageBoxImage.Information,
            Window? owner = null)
            => Show(new DialogOptions { Title = title, Message = message, Buttons = buttons, Image = image }, owner);

        public static MessageBoxResult Show(DialogOptions options, Window? owner = null)
        {
            var dialog = new NoticeDialog(options);
            if (owner is { IsLoaded: true, IsVisible: true })
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.Topmost = true; // without an owner it must not hide behind the window the user is working in
            }
            dialog.ShowDialog();
            return dialog.Result;
        }
    }
}
