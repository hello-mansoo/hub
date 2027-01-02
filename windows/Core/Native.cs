using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Crew;

/// <summary>Every call into Windows, in one place. All of them are documented by Microsoft, but for the two marked "undocumented".</summary>
public static unsafe class Native
{
    // ------------------------------------------------------------ files

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32", SetLastError = true)] public static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int kind, byte* buffer, int size);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint size, uint flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetFileAttributes(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetFileAttributes(string path, uint a);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool DeleteFile(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool RemoveDirectory(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool MoveFileEx(string from, string to, uint flags);
    [DllImport("kernel32", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, uint* input, int inSize, uint* output, int outSize, out int got, IntPtr overlapped);

    public const uint ShareAll = 7, OpenExisting = 3, Backup = 0x02000000, OpenLink = 0x00200000, ListFolder = 1, Delete = 0x10000, ReadAttributes = 0x80, WriteData = 2;
    public const uint NoFile = 0xFFFFFFFF, IsFolder = 0x10, IsLink = 0x400, IsReadOnly = 1, RecallOnOpen = 0x40000;

    public static SafeFileHandle OpenFolder(string path, uint access = ListFolder, uint flags = 0) => CreateFile(Paths.Long(path), access, ShareAll, IntPtr.Zero, OpenExisting, Backup | flags, IntPtr.Zero);

    /// <summary>Where a path really leads, every link and short name on the way resolved. null when it cannot be opened.</summary>
    public static string? RealPath(string path)
    {
        using var h = OpenFolder(path, ReadAttributes);
        if (h.IsInvalid) return null;
        var s = new StringBuilder(33000);
        uint n = GetFinalPathNameByHandle(h, s, (uint)s.Capacity, 0);
        if (n == 0 || n >= s.Capacity) return null;
        string p = s.ToString();
        return p.StartsWith(@"\\?\") ? p.Substring(4) : p;
    }

    /// <summary>Somebody's current folder is this one: Windows then refuses the right to delete it. Only asks, changes nothing.</summary>
    public static bool Held(string folder)
    {
        using var h = OpenFolder(folder, Delete, OpenLink);
        return h.IsInvalid && Marshal.GetLastWin32Error() == 32;  // ERROR_SHARING_VIOLATION
    }

    public static bool SeekPenalty(string drive)
    {
        using var h = CreateFile(@"\\.\" + drive, 0, ShareAll, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (h.IsInvalid) return false;
        uint* ask = stackalloc uint[3]; ask[0] = 7; ask[1] = 0; ask[2] = 0;  // StorageDeviceSeekPenaltyProperty
        uint* answer = stackalloc uint[3];
        return DeviceIoControl(h, 0x2D1400, ask, 12, answer, 12, out int got, IntPtr.Zero) && got >= 9 && (answer[2] & 0xFF) != 0;
    }

    // ------------------------------------------------------------ the Recycle Bin and the folders of a person

    [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int Size; public long Bytes, Count; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BinInfo info);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr window, string root, uint flags);
    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    public static (long Bytes, long Count) RecycleBin(string root)
    {
        // On 32-bit Windows the structure is packed: 4 + 8 + 8 bytes
        if (IntPtr.Size == 4) { byte* b = stackalloc byte[20]; *(int*)b = 20; return SHQueryRecycleBin32(root, b) == 0 ? (*(long*)(b + 4), *(long*)(b + 12)) : (0, 0); }
        var i = new BinInfo { Size = sizeof(BinInfo) };
        return SHQueryRecycleBin(root, ref i) == 0 ? (i.Bytes, i.Count) : (0, 0);
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int SHQueryRecycleBin32(string root, byte* info);
    public static bool EmptyRecycleBin(string root) => SHEmptyRecycleBin(IntPtr.Zero, root, 1 | 2 | 4) == 0;

    /// <summary>To the Recycle Bin, or not at all. Windows itself is asked about each thing just before: one that would be deleted for good instead,
    /// because the bin is switched off or too small for it, stays where it is.</summary>
    /// <returns>null when it is in the bin, otherwise why it stayed</returns>
    public static Words? Recycle(string path)
    {
        // Too large for the bin: nothing to ask about. Where its size is not written down, Windows asks.
        // A bin that overflows loses what was thrown away first, now and then at once: seen with three files that went there together.
        if (BinHolds(path) is { } most && Gone.Size(path) is var size && size + RecycleBin(System.IO.Path.GetPathRoot(path)).Bytes > most) return size > most ? NoBin : NoRoom;
        // The shell wants a thread of this kind
        Words? said = null;
        var t = new System.Threading.Thread(() => { try { said = ToBin(path); } catch (Exception x) { Problems.Note("bin", x.Message); said = NotMoved; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
        return said;
    }
    /// <summary>How many bytes the bin of that disk takes, as set in its properties</summary>
    static long? BinHolds(string path)
    {
        var name = new StringBuilder(80); if (!GetVolumeNameForVolumeMountPoint(System.IO.Path.GetPathRoot(path), name, 80)) return null;
        string id = name.ToString(); int at = id.IndexOf('{'); if (at < 0) return null;
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id.Substring(at).TrimEnd('\\'));
        return k?.GetValue("MaxCapacity") is int mb ? (long)(uint)mb << 20 : null;
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPoint(string at, StringBuilder name, int size);
    static Words? ToBin(string path)
    {
        var id = typeof(IShellItem).GUID; int r = SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var item);
        if (r != 0) return NotMoved;
        var go = (IFileOperation)new FileOperation(); var ask = new Recycling();
        // With WANTNUKEWARNING Windows itself asks before it deletes something too large for the bin. Without it, that is silently gone.
        go.SetOperationFlags(0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000 | 0x00080000);  // ALLOWUNDO, NOCONFIRMATION, SILENT, NOERRORUI, WANTNUKEWARNING, RECYCLEONDELETE
        go.DeleteItem(item, ask);
        r = go.PerformOperations(); go.GetAnyOperationsAborted(out bool stopped);
        return ask.Refused ? NoBin : r != 0 || stopped ? NotMoved : ask.ForGood ? ForGood : null;
    }
    public static readonly Words NotMoved = new("옮기지 못했습니다"), NoBin = new("휴지통이 꺼져 있거나 너무 작아서 그대로 두었습니다. 옮기면 되돌릴 수 없게 지워집니다", "Left where it is: the Recycle Bin is switched off or too small, so it would be deleted for good");

    /// <summary>Windows asked whether to delete it for good, and the person said yes. It did not stay.</summary>
    public static readonly Words ForGood = new("답하신 대로 완전히 지웠습니다", "Deleted for good, as you answered");

    public static readonly Words NoRoom = new("휴지통에 자리가 모자라 그대로 두었습니다. 더 넣으면 먼저 버린 것이 사라집니다. 휴지통을 비우고 다시 하세요", "Left where it is: the Recycle Bin is nearly full, and what you threw away first would be gone. Empty it, then try again");

    /// <summary>Says no as soon as Windows is about to delete something for good</summary>
    sealed class Recycling : IFileOperationProgressSink
    {
        public bool Refused, ForGood;
        int IFileOperationProgressSink.PreDeleteItem(uint how, IntPtr item) { if ((how & 0x80) != 0) return 0; Refused = true; return unchecked((int)0x80004004); }  // TSF_DELETE_RECYCLE_IF_POSSIBLE, E_ABORT
        int IFileOperationProgressSink.StartOperations() => 0; int IFileOperationProgressSink.FinishOperations(int r) => 0;
        int IFileOperationProgressSink.PreRenameItem(uint f, IntPtr i, IntPtr n) => 0; int IFileOperationProgressSink.PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr c) => 0;
        int IFileOperationProgressSink.PreMoveItem(uint f, IntPtr i, IntPtr to, IntPtr n) => 0; int IFileOperationProgressSink.PostMoveItem(uint f, IntPtr i, IntPtr to, IntPtr n, int r, IntPtr c) => 0;
        int IFileOperationProgressSink.PreCopyItem(uint f, IntPtr i, IntPtr to, IntPtr n) => 0; int IFileOperationProgressSink.PostCopyItem(uint f, IntPtr i, IntPtr to, IntPtr n, int r, IntPtr c) => 0;
        int IFileOperationProgressSink.PostDeleteItem(uint f, IntPtr i, int r, IntPtr inBin) { if (r >= 0 && inBin == IntPtr.Zero) ForGood = true; return 0; }
        int IFileOperationProgressSink.PreNewItem(uint f, IntPtr to, IntPtr n) => 0; int IFileOperationProgressSink.PostNewItem(uint f, IntPtr to, IntPtr n, IntPtr t, uint a, int r, IntPtr c) => 0;
        int IFileOperationProgressSink.UpdateProgress(uint all, uint done) => 0; int IFileOperationProgressSink.ResetTimer() => 0; int IFileOperationProgressSink.PauseTimer() => 0; int IFileOperationProgressSink.ResumeTimer() => 0;
    }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { }
    [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] class FileOperation { }
    // The order is that of the Windows headers; what WinCrew does not call only keeps its place
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(IFileOperationProgressSink s, out uint cookie); void Unadvise(uint cookie); void SetOperationFlags(uint flags); void SetProgressMessage(IntPtr m); void SetProgressDialog(IntPtr d); void SetProperties(IntPtr p); void SetOwnerWindow(IntPtr w);
        void ApplyPropertiesToItem(IntPtr i); void ApplyPropertiesToItems(IntPtr i); void RenameItem(IntPtr i, IntPtr n, IntPtr s); void RenameItems(IntPtr i, IntPtr n); void MoveItem(IntPtr i, IntPtr to, IntPtr n, IntPtr s); void MoveItems(IntPtr i, IntPtr to);
        void CopyItem(IntPtr i, IntPtr to, IntPtr n, IntPtr s); void CopyItems(IntPtr i, IntPtr to); void DeleteItem(IShellItem item, IFileOperationProgressSink s); void DeleteItems(IntPtr i); void NewItem(IntPtr to, uint a, IntPtr n, IntPtr t, IntPtr s);
        [PreserveSig] int PerformOperations(); void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool stopped);
    }
    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations(); [PreserveSig] int FinishOperations(int r); [PreserveSig] int PreRenameItem(uint f, IntPtr i, IntPtr n); [PreserveSig] int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr c);
        [PreserveSig] int PreMoveItem(uint f, IntPtr i, IntPtr to, IntPtr n); [PreserveSig] int PostMoveItem(uint f, IntPtr i, IntPtr to, IntPtr n, int r, IntPtr c); [PreserveSig] int PreCopyItem(uint f, IntPtr i, IntPtr to, IntPtr n); [PreserveSig] int PostCopyItem(uint f, IntPtr i, IntPtr to, IntPtr n, int r, IntPtr c);
        [PreserveSig] int PreDeleteItem(uint how, IntPtr item); [PreserveSig] int PostDeleteItem(uint f, IntPtr i, int r, IntPtr c); [PreserveSig] int PreNewItem(uint f, IntPtr to, IntPtr n); [PreserveSig] int PostNewItem(uint f, IntPtr to, IntPtr n, IntPtr t, uint a, int r, IntPtr c);
        [PreserveSig] int UpdateProgress(uint all, uint done); [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
    }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr x, ref Guid id, out IShellItem item);

    public static string? KnownFolder(string id)
    {
        var g = new Guid(id);
        int r = SHGetKnownFolderPath(ref g, 0x4000, IntPtr.Zero, out IntPtr p);  // KF_FLAG_DONT_VERIFY
        try { return r == 0 ? Marshal.PtrToStringUni(p).TrimEnd('\\') : null; } finally { Marshal.FreeCoTaskMem(p); }
    }

    // ------------------------------------------------------------ programs

    [StructLayout(LayoutKind.Sequential)] public struct Text { public ushort Bytes, Room; public char* At; }
    /// <summary>SYSTEM_PROCESS_INFORMATION. The times in it are undocumented, but the same since Windows NT; Task Manager reads them too.</summary>
    [StructLayout(LayoutKind.Sequential)] public struct ProcessInfo { public uint Next, Threads; public long A; public uint B, C; public ulong D; public long Created, User, Kernel; public Text Name; public int Priority; public IntPtr Id, Parent; public uint Handles, Session; }
    [StructLayout(LayoutKind.Sequential)] struct ProcessImage { public IntPtr Id; public Text Name; }
    [DllImport("ntdll")] public static extern int NtQuerySystemInformation(int kind, byte* buffer, int size, out int needed);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint QueryDosDevice(string drive, StringBuilder target, int size);
    [DllImport("kernel32", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32", SetLastError = true)] public static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] public static extern uint GetCurrentProcessId();
    public const uint Terminate = 1;
    [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    /// <summary>The account a program runs as, as S-1-…; null when Windows does not say</summary>
    public static string? OwnerOf(int pid)
    {
        IntPtr p = OpenProcess(0x1000, false, pid), token = IntPtr.Zero; if (p == IntPtr.Zero) return null;  // QUERY_LIMITED_INFORMATION
        try { if (!OpenProcessToken(p, 8, out token)) return null; using var who = new System.Security.Principal.WindowsIdentity(token); return who.User?.Value; }  // TOKEN_QUERY
        catch (Exception x) when (x is ArgumentException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        finally { if (token != IntPtr.Zero) CloseHandle(token); CloseHandle(p); }
    }

    /// <summary>The program file of any process, also of services, without being administrator (undocumented: SystemProcessIdInformation)</summary>
    public static string ImageOf(IntPtr id)
    {
        char* name = stackalloc char[1024];
        var i = new ProcessImage { Id = id, Name = new Text { Room = 2048, At = name } };
        if (NtQuerySystemInformation(88, (byte*)&i, sizeof(ProcessImage), out _) < 0) return "";
        return DosPath(new string(name, 0, i.Name.Bytes / 2));
    }

    static readonly Dictionary<string, string> devices = new();
    /// <summary>\Device\HarddiskVolume3\Windows → C:\Windows</summary>
    public static string DosPath(string path)
    {
        lock (devices)
        {
            if (devices.Count == 0)
                for (char c = 'A'; c <= 'Z'; c++) { var s = new StringBuilder(500); if (QueryDosDevice(c + ":", s, 500) > 0) devices[s + @"\"] = c + @":\"; }
            foreach (var d in devices) if (path.StartsWith(d.Key, StringComparison.OrdinalIgnoreCase)) return d.Value + path.Substring(d.Key.Length);
        }
        return path;
    }

    public delegate bool EachWindow(IntPtr window, IntPtr x);
    [DllImport("user32")] static extern bool EnumWindows(EachWindow f, IntPtr x);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr w, uint what);
    [DllImport("user32")] static extern int GetWindowTextLength(IntPtr w);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr w, int what, out int value, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessage(IntPtr w, uint message, IntPtr a, IntPtr b);

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVirtualDesktopManager { [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr w, [MarshalAs(UnmanagedType.Bool)] out bool here); }
    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")] class VirtualDesktopManager { }
    /// <summary>On another desktop. When Windows does not say, it counts as open: then the program is asked, not ended.</summary>
    static bool Elsewhere(IntPtr w) { try { return ((IVirtualDesktopManager)new VirtualDesktopManager()).IsWindowOnCurrentVirtualDesktop(w, out bool here) != 0 || !here; } catch (Exception) { return true; } }

    /// <summary>The windows a person has open, on every desktop, by process</summary>
    public static Dictionary<int, List<IntPtr>> OpenWindows()
    {
        var all = new Dictionary<int, List<IntPtr>>();
        EnumWindows((w, _) =>
        {
            // Windows hides the window of an app that only rests in the background, and every window on another desktop (Win+Tab). Those a person has open.
            if (IsWindowVisible(w) && GetWindow(w, 4) == IntPtr.Zero && GetWindowTextLength(w) > 0 && !(DwmGetWindowAttribute(w, 14, out int hidden, 4) == 0 && hidden != 0 && !Elsewhere(w)))
            {
                GetWindowThreadProcessId(w, out int id);
                if (!all.TryGetValue(id, out var list)) all[id] = list = new();
                list.Add(w);
            }
            return true;
        }, IntPtr.Zero);
        return all;
    }

    // ------------------------------------------------------------ being a good neighbour

    [DllImport("kernel32")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern bool SetThreadPriority(IntPtr t, int p);
    [DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr p, int kind, uint* value, int size);
    [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr least, IntPtr most);

    /// <summary>This thread gives way to everything else: processor, disk and memory (THREAD_MODE_BACKGROUND_BEGIN), or only the processor</summary>
    public static void GiveWay(bool disk) { if (!disk || !SetThreadPriority(GetCurrentThread(), 0x10000)) SetThreadPriority(GetCurrentThread(), -2); }

    /// <summary>Efficiency mode, as Task Manager calls it: slow cores and low clock. Windows without it just says no.</summary>
    public static void Efficient(bool on)
    {
        uint* s = stackalloc uint[3]; s[0] = 1; s[1] = 1; s[2] = on ? 1u : 0u;
        SetProcessInformation(GetCurrentProcess(), 4, s, 12);
    }
    /// <summary>Hands memory nobody looks at back to Windows</summary>
    public static void Trim() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); }

    // ------------------------------------------------------------ power

    [StructLayout(LayoutKind.Sequential)] public struct PowerStatus { public byte Plug, Battery, Percent, Saver; public int Left, Full; }
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out PowerStatus s);
    [DllImport("powrprof")] static extern byte GetPwrCapabilities(byte* c);
    [DllImport("powrprof")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof")] public static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr p);

    public static Guid? ActiveScheme() { if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr p) != 0) return null; var g = *(Guid*)p; LocalFree(p); return g; }
    public static uint? ReadPower(Guid scheme, Guid group, Guid setting, bool plugged) => (plugged ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, out uint v) : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, out v)) == 0 ? v : null;
    public static bool WritePower(Guid scheme, Guid group, Guid setting, bool plugged, uint value) => (plugged ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, value) : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, value)) == 0;

    /// <summary>SYSTEM_POWER_CAPABILITIES: is there a lid, and does the PC sleep the new way ("Modern Standby", where an idle screen means sleep)</summary>
    public static (bool Lid, bool Modern) PowerCapabilities() { byte* c = stackalloc byte[256]; return GetPwrCapabilities(c) != 0 ? (c[2] != 0, c[20] != 0) : (false, false); }

    [DllImport("kernel32")] static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
    public static long MemoryGB => GetPhysicallyInstalledSystemMemory(out long k) ? k >> 20 : 0;
    [DllImport("powrprof")] static extern byte SetSuspendState(byte hibernate, byte force, byte noWake);
    /// <summary>What closing the lid would have done, for a lid that is closed already</summary>
    public static void Rest(bool hibernate)
    {
        if (PowerCapabilities().Modern) SendMessageTimeout((IntPtr)0xFFFF, 0x112, (IntPtr)0xF170, (IntPtr)2, 2, 500, out _);  // such a PC sleeps with its screen
        else SetSuspendState((byte)(hibernate ? 1 : 0), 0, 0);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Reason { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Text; public IntPtr A, B, C; }
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref Reason r);
    [DllImport("kernel32", SetLastError = true)] public static extern bool PowerSetRequest(IntPtr r, int kind);
    [DllImport("kernel32", SetLastError = true)] public static extern bool PowerClearRequest(IntPtr r, int kind);
    public static IntPtr PowerRequest(string why) { var r = new Reason { Flags = 1, Text = why }; return PowerCreateRequest(ref r); }
    [DllImport("user32", SetLastError = true)] public static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, uint flags);
    [DllImport("user32")] public static extern IntPtr SendMessageTimeout(IntPtr w, uint message, IntPtr a, IntPtr b, uint flags, uint ms, out IntPtr result);

    // ------------------------------------------------------------ the notification area and windows

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NotifyIcon
    {
        public int Size; public IntPtr Window; public uint Id, Flags, Message; public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags; public Guid Guid; public IntPtr BalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)] public struct NotifyIconId { public int Size; public IntPtr Window; public uint Id; public Guid Guid; }
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Spot { public int X, Y; }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")] public static extern bool Shell_NotifyIcon(uint what, ref NotifyIcon i);
    [DllImport("shell32")] public static extern int Shell_NotifyIconGetRect(ref NotifyIconId id, out Box box);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", SetLastError = true)] public static extern IntPtr CreateIconFromResourceEx(byte[] bits, int size, bool icon, uint version, int w, int h, uint flags);
    [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(Spot p, uint flags);
    [StructLayout(LayoutKind.Sequential)] public struct MonitorInfo { public int Size; public Box All, Work; public uint Flags; }
    [DllImport("user32")] public static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo i);
    [DllImport("user32")] public static extern bool GetCursorPos(out Spot p);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr w, out Box box);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int process);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int value, int size);
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("kernel32")] public static extern bool AttachConsole(int process);

    /// <summary>A program file's small picture, as Explorer shows it</summary>
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern IntPtr ExtractAssociatedIcon(IntPtr instance, StringBuilder path, ref ushort index);
}
