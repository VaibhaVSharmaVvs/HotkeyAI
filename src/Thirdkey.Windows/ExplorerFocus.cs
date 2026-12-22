using System.Runtime.InteropServices;
using System.Windows.Automation;
using Thirdkey.Core.Policy;

namespace Thirdkey.Windows;

/// <summary>Whether the cursor is in File Explorer's address bar.</summary>
internal static class ExplorerFocus
{
    /// <summary>How far up to look. The address bar is at most six levels above its text box.</summary>
    private const int Levels = 8;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    /// <param name="focus">The control with the focus, or 0.</param>
    /// <param name="processId">File Explorer's process.</param>
    /// <remarks>
    /// The address bar was a window of its own until Windows 11 version 22H2 or so, and is now drawn
    /// inside one large window, where only UI Automation can see it. UI Automation is asked only when
    /// the focus is not in the file list, the folder tree or an ordinary text box, so renaming a file
    /// never depends on it.
    /// <para>
    /// No answer counts as "not the address bar". This runs before every key press in File Explorer,
    /// and a slow or broken UI Automation should not stop hotkeys working there.
    /// </para>
    /// </remarks>
    internal static bool IsAddressBar(nint focus, uint processId)
    {
        if (focus == 0)
        {
            return false;
        }

        if (CommandBox.IsAddressBar(ClassesAround(focus)))
        {
            return true;
        }

        var className = Native.GetWindowClass(focus);

        if (WindowsInput.IsEditControl(className) || className is "DirectUIHWND" or "SysListView32" or "SysTreeView32")
        {
            return false;
        }

        // On a pool thread: these calls wait for File Explorer, which may not answer.
        var asked = Task.Run(() => CommandBox.IsAddressBar(FocusedIds(processId)));

        return asked.Wait(Patience) && asked.Result;
    }

    /// <summary>The classes of a control and the windows it sits in.</summary>
    internal static IReadOnlyList<string> ClassesAround(nint control)
    {
        var classes = new List<string>();

        for (var window = control; window != 0 && classes.Count < Levels;
             window = Native.GetAncestor(window, Native.GA_PARENT))
        {
            classes.Add(Native.GetWindowClass(window));
        }

        return classes;
    }

    private static IReadOnlyList<string> FocusedIds(uint processId)
    {
        try
        {
            var focused = AutomationElement.FocusedElement;

            return focused is null || focused.Current.ProcessId != processId ? [] : IdsAround(focused);
        }
        catch (Exception problem) when (problem is ElementNotAvailableException or COMException
            or InvalidOperationException or TimeoutException)
        {
            // The focus moved or File Explorer did not answer. See the remarks above.
            return [];
        }
    }

    /// <summary>The automation ids of an element and the ones it sits in.</summary>
    internal static IReadOnlyList<string> IdsAround(AutomationElement element)
    {
        var ids = new List<string>();

        for (var at = element; at is not null && ids.Count < Levels; at = TreeWalker.RawViewWalker.GetParent(at))
        {
            ids.Add(at.Current.AutomationId);
        }

        return ids;
    }
}
