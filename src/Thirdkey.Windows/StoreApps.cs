using System.Runtime.InteropServices;
using Thirdkey.Core.Policy;

namespace Thirdkey.Windows;

/// <summary>Lists, looks up and starts packaged apps.</summary>
internal static class StoreApps
{
    private static readonly Guid AppsFolder = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
    private static readonly Guid EnumerateItems = new("94F60519-2850-4924-AA5A-D15E84868039");
    private static readonly Guid ActivationManager = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");

    private const uint DisplayName = 0;
    private const uint ParentRelativeParsing = 0x8001_8001;

    /// <summary>
    /// The packaged apps in Windows' Applications folder: display name and ID.
    /// </summary>
    /// <remarks>
    /// That folder holds desktop apps too, under IDs that say little about what they start. Those are
    /// read from their shortcuts instead, by <see cref="AppFinder"/>.
    /// </remarks>
    internal static List<(string Name, string Id)> List()
    {
        var found = new List<(string, string)>();
        var folderId = AppsFolder;
        var itemId = typeof(IShellItem).GUID;

        if (Native.SHGetKnownFolderItem(in folderId, 0, 0, in itemId, out var pointer) != 0)
        {
            return found;
        }

        IShellItem folder;
        try
        {
            folder = (IShellItem)Marshal.GetObjectForIUnknown(pointer);
        }
        finally
        {
            Marshal.Release(pointer);
        }

        var handler = EnumerateItems;
        var enumeratorId = typeof(IEnumShellItems).GUID;

        if (folder.BindToHandler(null, ref handler, ref enumeratorId, out var bound) != 0
            || bound is not IEnumShellItems items)
        {
            return found;
        }

        while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
        {
            if (Text(item, ParentRelativeParsing) is { } id
                && PickedAppRules.IsStoreId(id)
                && Text(item, DisplayName) is { Length: > 0 } name)
            {
                found.Add((name, id));
            }

            Marshal.ReleaseComObject(item);
        }

        return found;
    }

    /// <summary>Whether the package behind an ID is installed for this user.</summary>
    internal static bool IsInstalled(string id) => PackageOf(id) is not null;

    /// <summary>The process the app's windows belong to, or null when it cannot be told.</summary>
    internal static string? ProcessNameOf(string id)
    {
        try
        {
            return PackageOf(id) is { } package && FolderOf(package) is { } folder
                ? StoreManifest.ProcessNameOf(
                    File.ReadAllText(Path.Combine(folder, "AppxManifest.xml")), id[(id.IndexOf('!') + 1)..])
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Start a packaged app.</summary>
    /// <exception cref="InvalidOperationException">Windows refused, with a message for the user.</exception>
    internal static void Launch(string id)
    {
        var type = Type.GetTypeFromCLSID(ActivationManager, throwOnError: true)!;
        var manager = (IApplicationActivationManager)Activator.CreateInstance(type)!;

        // Passes on this process's right to come to the front, which it has because the user just
        // pressed a key it owns. Without it the app may only flash in the taskbar.
        var unknown = Marshal.GetIUnknownForObject(manager);
        try
        {
            _ = Native.CoAllowSetForegroundWindow(unknown, 0);
        }
        finally
        {
            Marshal.Release(unknown);
        }

        const int noErrorWindow = 2;
        var result = manager.ActivateApplication(id, null, noErrorWindow, out _);

        if (result < 0)
        {
            throw new InvalidOperationException(
                $"Windows could not open it: {Marshal.GetExceptionForHR(result)?.Message ?? $"error 0x{result:X8}"}");
        }
    }

    private static string? Text(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out var pointer) != 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(pointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static unsafe string? PackageOf(string id)
    {
        var family = id[..Math.Max(0, id.IndexOf('!'))];
        uint count = 0;
        uint length = 0;

        const uint insufficientBuffer = 122;
        if (family.Length == 0
            || Native.GetPackagesByPackageFamily(family, ref count, null, ref length, null) != insufficientBuffer
            || count == 0)
        {
            return null;
        }

        var names = new char*[count];
        var buffer = new char[length];

        fixed (char** namesPointer = names)
        fixed (char* bufferPointer = buffer)
        {
            return Native.GetPackagesByPackageFamily(
                    family, ref count, namesPointer, ref length, bufferPointer) == 0 && count > 0
                ? new string(namesPointer[0])
                : null;
        }
    }

    private static unsafe string? FolderOf(string package)
    {
        uint length = 1024;
        var buffer = new char[length];

        fixed (char* pointer = buffer)
        {
            return Native.GetPackagePathByFullName(package, ref length, pointer) == 0
                ? new string(pointer)
                : null;
        }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(
            [MarshalAs(UnmanagedType.IUnknown)] object? context,
            ref Guid handler,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.IUnknown)] out object? result);

        [PreserveSig]
        int GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint kind, out nint name);
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint count, out IShellItem item, out uint fetched);
    }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string id,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments,
            int options,
            out uint processId);
    }
}
