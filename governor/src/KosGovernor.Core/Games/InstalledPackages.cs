using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>What Windows itself says about packages (its plain package functions, no COM): the registry copy the shell keeps can be written by any program of the user.</summary>
static class InstalledPackages
{
    /// <summary>The package's folder; null when it isn't installed for this user.</summary>
    internal static string? Folder(string fullName)
    {
        uint length = 0;
        if (GetPackagePathByFullName(fullName, ref length, null) != InsufficientBuffer || length is 0 or > 32768) return null;
        var path = new char[length];
        return GetPackagePathByFullName(fullName, ref length, path) == 0 && length > 1 ? new string(path, 0, (int)length - 1) : null;
    }

    /// <summary>Whether this user has a package of the family.</summary>
    internal static bool Has(string family)
    {
        uint count = 0, length = 0;
        return GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref length, IntPtr.Zero) is 0 or InsufficientBuffer && count > 0;
    }

    const int InsufficientBuffer = 122;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagePathByFullName(string fullName, ref uint length, [Out] char[]? path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint length, IntPtr buffer);
}
