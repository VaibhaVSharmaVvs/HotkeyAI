namespace Thirdkey.Ui;

/// <summary>Tells someone that the hotkey they just pressed did not do its job.</summary>
public static class RunNotice
{
    /// <summary>Show it in the corner of the screen. Returns at once, from any thread.</summary>
    /// <param name="title">What happened.</param>
    /// <param name="message">Why.</param>
    /// <param name="actionText">The button's label, or null for no button.</param>
    /// <param name="action">What the button does.</param>
    public static void Show(string title, string message, string? actionText = null, Action? action = null) =>
        UiThread.Shared.Post(() => ToastWindow.PostNotice(title, message, actionText, action));
}
