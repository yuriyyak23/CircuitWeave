using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Cli;

/// <summary>
/// Reads token facts from the process executing the producer. These facts alone
/// do not establish job limits, inherited handles, filesystem grants or network isolation.
/// </summary>
internal static class CSharpHlsCurrentProcessIsolationV1
{
    private const uint TokenQuery = 0x0008;
    private const int TokenIsAppContainer = 29;
    private const int TokenCapabilities = 30;

    internal sealed record Evidence(bool IsWindows, bool IsAppContainer,
        int? CapabilityCount, string Status);

    internal static Evidence Inspect()
    {
        if (!OperatingSystem.IsWindows())
            return new(false, false, null, "NotEstablished");

        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), TokenQuery, out SafeFileHandle token))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the current process token.");
        using (token)
        {
            int isAppContainer = ReadInt32(token, TokenIsAppContainer);
            int capabilityCount = ReadGroupCount(token, TokenCapabilities);
            bool isolated = isAppContainer == 1 && capabilityCount == 0;
            return new(true, isAppContainer == 1, capabilityCount,
                isolated ? "AppContainerCapabilityFree" : "NotEstablished");
        }
    }

    internal static bool IsCapabilityFreeAppContainer(bool isAppContainer, int capabilityCount) =>
        isAppContainer && capabilityCount == 0;

    private static int ReadInt32(SafeFileHandle token, int informationClass)
    {
        byte[] buffer = ReadTokenInformation(token, informationClass);
        if (buffer.Length < sizeof(int)) throw new InvalidDataException("Token information was truncated.");
        return BitConverter.ToInt32(buffer, 0);
    }

    private static int ReadGroupCount(SafeFileHandle token, int informationClass)
    {
        byte[] buffer = ReadTokenInformation(token, informationClass);
        if (buffer.Length < sizeof(uint)) throw new InvalidDataException("Token group information was truncated.");
        uint count = BitConverter.ToUInt32(buffer, 0);
        if (count > int.MaxValue) throw new InvalidDataException("Token capability count is out of range.");
        int offset = IntPtr.Size == 8 ? 8 : 4;
        int entrySize = IntPtr.Size == 8 ? 16 : 8;
        if (count > (buffer.Length - offset) / entrySize)
            throw new InvalidDataException("Token capability group list is truncated.");
        return (int)count;
    }

    private static byte[] ReadTokenInformation(SafeFileHandle token, int informationClass)
    {
        _ = Native.GetTokenInformation(token, informationClass, IntPtr.Zero, 0, out int required);
        int error = Marshal.GetLastWin32Error();
        if (required <= 0 || error != 122) // ERROR_INSUFFICIENT_BUFFER
            throw new Win32Exception(error, "Could not size current process token information.");
        IntPtr buffer = Marshal.AllocHGlobal(required);
        try
        {
            if (!Native.GetTokenInformation(token, informationClass, buffer, required, out int returned))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read current process token information.");
            if (returned < 0 || returned > required) throw new InvalidDataException("Token information size is invalid.");
            byte[] result = new byte[returned];
            Marshal.Copy(buffer, result, 0, returned);
            return result;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static class Native
    {
        [DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(IntPtr process, uint desiredAccess, out SafeFileHandle token);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(SafeFileHandle token, int informationClass,
            IntPtr tokenInformation, int tokenInformationLength, out int returnLength);
    }
}
