using System.Runtime.InteropServices;

namespace Skocko;

// Every Win32 function, struct and COM interface the app uses. Handles (HWND, HANDLE, HHOOK)
// are plain nint, BOOL results are int (0 = false).

struct POINT { public int X, Y; }
struct RECT { public int Left, Top, Right, Bottom; }

struct MSG
{
    public nint Hwnd;
    public uint Message;
    public nuint WParam;
    public nint LParam;
    public uint Time;
    public POINT Pt;
}

struct KBDLLHOOKSTRUCT
{
    public uint VkCode, ScanCode, Flags, Time;
    public nuint ExtraInfo;
}

struct WINDOWPLACEMENT
{
    public uint Length, Flags, ShowCmd;
    public POINT Min, Max;
    public RECT Normal;
}

struct MOUSEINPUT
{
    public int Dx, Dy;
    public uint MouseData, Flags, Time;
    public nuint ExtraInfo;
}

struct KEYBDINPUT
{
    public ushort Vk, Scan;
    public uint Flags, Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Explicit)]
struct INPUTUNION
{
    [FieldOffset(0)] public MOUSEINPUT Mouse;
    [FieldOffset(0)] public KEYBDINPUT Keyboard;
}

struct INPUT
{
    public uint Type; // 0 = mouse, 1 = keyboard
    public INPUTUNION U;
}

struct PROPERTYKEY
{
    public Guid FmtId;
    public uint Pid;
}

struct STARTUPINFOW
{
    public uint Size;
    public nint Reserved, Desktop, Title;
    public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
    public ushort ShowWindow, Reserved2Size;
    public nint Reserved2, StdInput, StdOutput, StdError;
}

struct PROCESS_INFORMATION
{
    public nint Process, Thread;
    public uint ProcessId, ThreadId;
}

struct WIN32_FILE_ATTRIBUTE_DATA
{
    public uint Attributes;
    public long CreationTime, LastAccessTime, LastWriteTime; // FILETIMEs
    public uint FileSizeHigh, FileSizeLow;
}

struct PROPVARIANT
{
    public ushort Vt, Reserved1, Reserved2, Reserved3;
    public nint Value, Value2;
}

static unsafe partial class Native
{
    public const uint WM_QUIT = 0x0012, WM_APP = 0x8000;

    public static readonly Guid CLSID_VirtualDesktopManager = new("aa509086-5ca9-4c25-8f95-589d3c07b48a");
    public static readonly Guid IID_IVirtualDesktopManager = new("a5cd92ff-29be-454c-8d04-d82879fb3f1b");
    public static readonly Guid IID_IPropertyStore = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
    public static readonly PROPERTYKEY PKEY_AppUserModel_ID =
        new() { FmtId = new("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), Pid = 5 };

    // COM without the runtime's interop layer, which costs a few hundred KB. A COM object is a
    // pointer to a pointer to a table of functions, the first three being IUnknown's. These call
    // the few we need by their position in that table.
    static void** VTable(nint obj) => *(void***)obj;

    public static void Release(nint obj) => ((delegate* unmanaged[Stdcall]<nint, uint>)VTable(obj)[2])(obj);

    /// IVirtualDesktopManager::GetWindowDesktopId
    public static int GetWindowDesktopId(nint manager, nint hwnd, out Guid desktop)
    {
        desktop = default;
        fixed (Guid* p = &desktop)
            return ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)VTable(manager)[4])(manager, hwnd, p);
    }

    /// IVirtualDesktopManager::MoveWindowToDesktop
    public static int MoveWindowToDesktop(nint manager, nint hwnd, in Guid desktop)
    {
        fixed (Guid* p = &desktop)
            return ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)VTable(manager)[5])(manager, hwnd, p);
    }

    /// IPropertyStore::GetValue
    public static int GetPropertyValue(nint store, in PROPERTYKEY key, out PROPVARIANT value)
    {
        value = default;
        fixed (PROPERTYKEY* k = &key)
        fixed (PROPVARIANT* v = &value)
            return ((delegate* unmanaged[Stdcall]<nint, PROPERTYKEY*, PROPVARIANT*, int>)VTable(store)[5])(store, k, v);
    }

    // Files, the registry and processes straight from Win32: the .NET classes for them (File,
    // Registry, Process, WaitHandle) would each add tens of KB to the exe.

    const uint InvalidAttributes = 0xffffffff, Directory = 0x10;
    public static readonly nint HKCU = unchecked((nint)0x80000001);

    public static bool FileExists(string path) =>
        GetFileAttributesW(path) is var a && a != InvalidAttributes && (a & Directory) == 0;

    public static bool DirectoryExists(string path) =>
        GetFileAttributesW(path) is var a && a != InvalidAttributes && (a & Directory) != 0;

    /// When a file was last written, as a FILETIME. 0 if there is no such file.
    public static long LastWriteTime(string path) =>
        GetFileAttributesExW(path, 0, out WIN32_FILE_ATTRIBUTE_DATA data) != 0 ? data.LastWriteTime : 0;

    /// The contents of a file, null if it can't be read.
    public static byte[]? ReadFile(string path)
    {
        nint file = CreateFileW(path, 0x80000000 /* GENERIC_READ */, 7 /* share all */, 0, 3 /* OPEN_EXISTING */, 0, 0);
        if (file == -1) return null;
        byte[]? bytes = null;
        if (GetFileSizeEx(file, out long size) != 0 && size <= int.MaxValue)
        {
            bytes = new byte[size];
            fixed (byte* p = bytes)
                if (size > 0 && (ReadFile(file, p, (uint)size, out uint read, 0) == 0 || read != size)) bytes = null;
        }
        CloseHandle(file);
        return bytes;
    }

    /// Creates or replaces a file.
    public static bool WriteFile(string path, ReadOnlySpan<byte> bytes)
    {
        nint file = CreateFileW(path, 0x40000000 /* GENERIC_WRITE */, 0, 0, 2 /* CREATE_ALWAYS */, 0, 0);
        if (file == -1) return false;
        bool ok;
        fixed (byte* p = bytes)
            ok = WriteFile(file, p, (uint)bytes.Length, out uint written, 0) != 0 && written == bytes.Length;
        CloseHandle(file);
        return ok;
    }

    /// Reads a value under HKEY_CURRENT_USER into `data`. Returns its size in bytes, -1 if it
    /// doesn't exist or doesn't fit.
    public static int RegRead(string subKey, string name, Span<byte> data)
    {
        uint size = (uint)data.Length;
        fixed (byte* p = data)
            return RegGetValueW(HKCU, subKey, name, 0xffff /* RRF_RT_ANY */, 0, p, ref size) == 0 ? (int)size : -1;
    }

    /// Starts a program. With `wait`, it gets no console window and its exit code is returned.
    /// Returns -1 if it can't be started.
    public static int Run(string commandLine, bool wait)
    {
        char* command = stackalloc char[commandLine.Length + 1]; // CreateProcessW may write to it
        commandLine.CopyTo(new Span<char>(command, commandLine.Length));
        command[commandLine.Length] = '\0';
        var startup = new STARTUPINFOW { Size = (uint)sizeof(STARTUPINFOW) };
        if (CreateProcessW(0, command, 0, 0, 0, wait ? 0x08000000u /* CREATE_NO_WINDOW */ : 0, 0, 0,
                &startup, out PROCESS_INFORMATION process) == 0)
            return -1;
        uint exitCode = 0;
        if (wait)
        {
            WaitForSingleObject(process.Process, 0xffffffff);
            GetExitCodeProcess(process.Process, out exitCode);
        }
        CloseHandle(process.Thread);
        CloseHandle(process.Process);
        return (int)exitCode;
    }

    /// The SID of the user we run as, e.g. "S-1-5-21-...".
    public static string CurrentUserSid()
    {
        byte* user = stackalloc byte[256]; // TOKEN_USER, starts with a pointer to a SID
        string sid = "";
        if (OpenProcessToken(GetCurrentProcess(), 8 /* TOKEN_QUERY */, out nint token) == 0) return sid;
        if (GetTokenInformation(token, 1 /* TokenUser */, user, 256, out _) != 0
            && ConvertSidToStringSidW(*(nint*)user, out nint text) != 0)
        {
            sid = Marshal.PtrToStringUni(text) ?? "";
            LocalFree(text);
        }
        CloseHandle(token);
        return sid;
    }

    public static void Alert(string text) => MessageBoxW(0, text, "Skocko Error", 0x10);

    // user32: hooks and messages
    [LibraryImport("user32")]
    public static partial nint SetWindowsHookExW(int id, delegate* unmanaged[Stdcall]<int, nuint, nint, nint> proc, nint module, uint threadId);
    [LibraryImport("user32")]
    public static partial int UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32")]
    public static partial nint CallNextHookEx(nint hook, int code, nuint wParam, nint lParam);
    [LibraryImport("user32")]
    public static partial nint SetWinEventHook(uint eventMin, uint eventMax, nint module, delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void> proc, uint processId, uint threadId, uint flags);
    [LibraryImport("user32")]
    public static partial int UnhookWinEvent(nint hook);
    [LibraryImport("user32")]
    public static partial int GetMessageW(out MSG msg, nint hwnd, uint filterMin, uint filterMax);
    [LibraryImport("user32")]
    public static partial nint DispatchMessageW(in MSG msg);
    [LibraryImport("user32")]
    public static partial int PostThreadMessageW(uint threadId, uint msg, nuint wParam, nint lParam);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBoxW(nint hwnd, string text, string caption, uint type);

    // user32: windows
    [LibraryImport("user32")]
    public static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> proc, nint lParam);
    [LibraryImport("user32")]
    public static partial nint GetWindowLongPtrW(nint hwnd, int index);
    [LibraryImport("user32")]
    public static partial int GetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT placement);
    [LibraryImport("user32")]
    public static partial int GetWindowTextW(nint hwnd, char* text, int maxCount);
    [LibraryImport("user32")]
    public static partial nint GetWindow(nint hwnd, uint command);
    [LibraryImport("user32")]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [LibraryImport("user32")]
    public static partial int IsIconic(nint hwnd);
    [LibraryImport("user32")]
    public static partial int IsWindow(nint hwnd);
    [LibraryImport("user32")]
    public static partial int ShowWindow(nint hwnd, int command);
    [LibraryImport("user32")]
    public static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")]
    public static partial nint GetForegroundWindow();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")]
    public static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32")]
    public static partial nuint SetTimer(nint hwnd, nuint id, uint elapseMs, delegate* unmanaged[Stdcall]<nint, uint, nuint, uint, void> proc);
    [LibraryImport("user32")]
    public static partial int SetLayeredWindowAttributes(nint hwnd, uint colorKey, byte alpha, uint flags);

    // user32: input
    [LibraryImport("user32")]
    public static partial uint SendInput(uint count, INPUT* inputs, int size);
    [LibraryImport("user32")]
    public static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("kernel32")]
    public static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32")]
    public static partial nint GetModuleHandleW(nint moduleName);
    [LibraryImport("kernel32")]
    public static partial nint GetCurrentProcess();
    [LibraryImport("kernel32")]
    public static partial nint OpenProcess(uint access, int inheritHandle, uint processId);
    [LibraryImport("kernel32")]
    public static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32")]
    public static partial int QueryFullProcessImageNameW(nint process, uint flags, char* exeName, ref uint size);

    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetFileAttributesW(string path);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetFileAttributesExW(string path, int level, out WIN32_FILE_ATTRIBUTE_DATA data);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFileW(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32")]
    public static partial int GetFileSizeEx(nint file, out long size);
    [LibraryImport("kernel32")]
    public static partial int ReadFile(nint file, byte* buffer, uint count, out uint read, nint overlapped);
    [LibraryImport("kernel32")]
    public static partial int WriteFile(nint file, byte* buffer, uint count, out uint written, nint overlapped);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CopyFileW(string from, string to, int failIfExists);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DeleteFileW(string path);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CreateDirectoryW(string path, nint security);
    [LibraryImport("kernel32")]
    public static partial int CreateProcessW(nint application, char* commandLine, nint processSecurity, nint threadSecurity, int inheritHandles, uint flags, nint environment, nint directory, STARTUPINFOW* startup, out PROCESS_INFORMATION process);
    [LibraryImport("kernel32")]
    public static partial int GetExitCodeProcess(nint process, out uint exitCode);
    [LibraryImport("kernel32")]
    public static partial nint LocalFree(nint memory);

    // kernel32: named objects shared between instances
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial nint CreateMutexW(nint security, int initialOwner, string name);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateEventW(nint security, int manualReset, int initialState, string name);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint OpenEventW(uint access, int inheritHandle, string name);
    [LibraryImport("kernel32")]
    public static partial int SetEvent(nint handle);
    [LibraryImport("kernel32")]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);
    [LibraryImport("kernel32")]
    public static partial uint WaitForMultipleObjects(uint count, nint* handles, int waitAll, uint milliseconds);

    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegGetValueW(nint key, string subKey, string name, uint flags, nint type, void* data, ref uint size);
    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegSetKeyValueW(nint key, string subKey, string name, uint type, void* data, uint size);
    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegDeleteKeyValueW(nint key, string subKey, string name);
    [LibraryImport("advapi32")]
    public static partial int ConvertSidToStringSidW(nint sid, out nint text);
    [LibraryImport("advapi32")]
    public static partial int OpenProcessToken(nint process, uint access, out nint token);
    [LibraryImport("advapi32")]
    public static partial int GetTokenInformation(nint token, int infoClass, void* info, uint length, out uint returnLength);
    [LibraryImport("advapi32")]
    public static partial byte* GetSidSubAuthorityCount(nint sid);
    [LibraryImport("advapi32")]
    public static partial uint* GetSidSubAuthority(nint sid, uint index);

    [LibraryImport("dwmapi")]
    public static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, out uint value, uint size);

    [LibraryImport("shell32")]
    public static partial int SHGetPropertyStoreForWindow(nint hwnd, in Guid iid, out nint store);

    [LibraryImport("ole32")]
    public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
    [LibraryImport("ole32")]
    public static partial int PropVariantClear(ref PROPVARIANT value);
}
