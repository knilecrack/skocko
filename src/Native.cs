using System.Runtime.InteropServices;

namespace Skok;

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

    public static void Alert(string text) => MessageBoxW(0, text, "Skok Error", 0x10);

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
