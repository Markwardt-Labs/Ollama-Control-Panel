namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Asks the user questions.</summary>
internal interface IDialogService
{
    /// <summary>Asks the user to confirm an action.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">What will happen.</param>
    /// <param name="cancellation">Closes the dialog, which counts as declining.</param>
    /// <returns>Whether the user confirmed.</returns>
    Task<bool> Confirm(string title, string message, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IDialogService"/>
/// <param name="owner">The window the dialogs belong to.</param>
internal sealed class DialogService(Func<Window> owner) : IDialogService
{
    /// <inheritdoc />
    public async Task<bool> Confirm(string title, string message, CancellationToken cancellation = default)
    {
        ConfirmDialog dialog = new() { Title = title, Message = message };
        using CancellationTokenRegistration registration = cancellation.Register(() => Dispatcher.UIThread.Post(() => dialog.Close(false)));
        return await dialog.ShowDialog<bool>(owner());
    }
}
