namespace Markwardt.OllamaControlPanel.Views;

/// <summary>Window behavior that a title bar would otherwise provide.</summary>
internal static class WindowExtensions
{
    extension(Window window)
    {
        /// <summary>Maximizes the window, or restores it if it is maximized.</summary>
        public void ToggleMaximized()
            => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
