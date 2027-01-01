using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Crew;

/// <summary>What the system says now</summary>
public struct PowerState
{
    /// <summary>A desktop PC has neither</summary>
    public bool HasLid, HasBattery;
    public bool LidClosed, OnBattery;
    public int? Percent;

    public static PowerState Read(bool lidClosed = false)
    {
        Native.GetSystemPowerStatus(out var s);
        bool battery = (s.Battery & 128) == 0 && s.Battery != 255 && s.Percent <= 100;
        return new PowerState { HasLid = Native.PowerCapabilities().Lid, HasBattery = battery, LidClosed = lidClosed, OnBattery = s.Plug == 0, Percent = battery ? s.Percent : null };
    }
}

/// <summary>Keeps the PC running with the lid closed, and while nobody is there.
///
/// What closing the lid does is a setting of the power plan, which every person may change. WinCrew writes down what was there, sets it to
/// "do nothing", and puts it back when it is turned off, when the time is up, when the battery is low, or when WinCrew is gone for any reason:
/// a second WinCrew waits for the end of the first one (it sleeps until then), and Windows runs --restore at the next sign-in after a power cut.</summary>
public static class LidAwake
{
    public sealed class Saved { public Guid Group { get; set; } public Guid Setting { get; set; } public bool Plugged { get; set; } public uint Was { get; set; } }
    public sealed class Record
    {
        public Guid Scheme { get; set; }
        public List<Saved> Values { get; set; } = new();
        public int Pid { get; set; }
        public long Started { get; set; }
        public DateTime? Until { get; set; }
    }

    static readonly Guid buttons = new("4f971e89-eebd-4455-a8de-9e59040e7347"), lid = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    // Newer PCs end every request to stay awake five minutes after this time when they run on battery, so the time itself has to go too
    static readonly Guid sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), idle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"), hibernate = new("9d7815a6-7ee4-497e-8888-515a05f02364");

    public static string File => Paths.Support + @"\awake.json";
    public static Record? Current => Json.Read<Record>(File);

    public static uint? LidAction(bool plugged) => Native.ActiveScheme() is { } s ? Native.ReadPower(s, buttons, lid, plugged) : null;

    static IntPtr request;
    static void Ask(bool on)
    {
        if (on && request == IntPtr.Zero) request = Native.PowerRequest(Shared.Name);
        foreach (int kind in new[] { 1, 3 }) _ = on ? Native.PowerSetRequest(request, kind) : Native.PowerClearRequest(request, kind);  // PowerRequestSystemRequired, PowerRequestExecutionRequired
    }

    /// <summary>null when it is on</summary>
    public static Words? TurnOn(DateTime? until, string self, int? pid = null)
    {
        if (!Restore()) return new Words("지난 설정을 아직 되돌리지 못했습니다", "The setting from last time is not back yet");
        if (Native.ActiveScheme() is not { } scheme) return new Words("윈도우의 전원 설정을 읽지 못했습니다", "The power settings of Windows cannot be read");
        using var owner = Process.GetProcessById(pid ?? (int)Native.GetCurrentProcessId());
        var r = new Record { Scheme = scheme, Pid = owner.Id, Started = owner.StartTime.ToFileTimeUtc(), Until = until };
        foreach (var (group, setting) in new[] { (buttons, lid), (sleep, idle), (sleep, hibernate) })
            foreach (bool plugged in new[] { true, false })
                if (Native.ReadPower(scheme, group, setting, plugged) is { } was and not 0) r.Values.Add(new Saved { Group = group, Setting = setting, Plugged = plugged, Was = was });
        // Written down first: whatever happens from here on, the way back is known
        Json.Write(File, r);
        Startup.OnceAtLogin($"\"{self}\" --restore");
        bool ok = r.Values.All(v => Native.WritePower(scheme, v.Group, v.Setting, v.Plugged, 0));
        Native.PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        if (!ok || LidAction(true) is not (null or 0) || LidAction(false) is not (null or 0)) { Restore(); return new Words("윈도우가 설정을 바꾸지 못하게 합니다. 회사에서 관리하는 PC면 그럴 수 있습니다", "Windows does not let the setting change. A PC managed by a company may do that"); }
        Ask(true);
        // Nobody would put it back after a crash without the second WinCrew, so without it there is no staying awake
        try { Process.Start(new ProcessStartInfo(self, $"--guard {r.Pid}") { UseShellExecute = false, CreateNoWindow = true })!.Dispose(); return null; }
        catch (Exception x) { Restore(); return new Words(x.Message); }
    }

    public static void Change(DateTime? until) { if (Current is { } r) { r.Until = until; try { Json.Write(File, r); } catch (Exception x) { Problems.Note("awake", x.Message); } } }

    /// <summary>Everything back as it was. What somebody changed in the meantime stays as they left it.</summary>
    /// <returns>false when Windows refused, or when another program holds the record. What was there stays written down then, for the next try.</returns>
    public static bool Restore()
    {
        if (request != IntPtr.Zero) Ask(false);
        if (!Json.Load<Record>(File, 40, out var r)) return false;
        bool all = true;
        if (r != null)
        {
            foreach (var v in r.Values) if (Native.ReadPower(r.Scheme, v.Group, v.Setting, v.Plugged) == 0) all &= Native.WritePower(r.Scheme, v.Group, v.Setting, v.Plugged, v.Was);
            if (Native.ActiveScheme() == r.Scheme) { var s = r.Scheme; Native.PowerSetActiveScheme(IntPtr.Zero, ref s); }
        }
        if (!all) return false;
        for (int i = 1; System.IO.File.Exists(File); i++) try { System.IO.File.Delete(File); } catch (Exception) { if (i >= 40) return false; Thread.Sleep(50); }
        Startup.OnceAtLogin(null);
        return true;
    }

    /// <summary>A record whose WinCrew is gone</summary>
    public static bool Orphaned => Current is { } r && !Alive(r);
    static bool Alive(Record r) { try { using var p = Process.GetProcessById(r.Pid); return !p.HasExited && p.StartTime.ToFileTimeUtc() == r.Started; } catch (Exception) { return false; } }

    /// <summary>What the second WinCrew does: sleeps until the first one is gone, then puts everything back</summary>
    public static void Guard(int pid)
    {
        Native.Efficient(true); Native.Trim();
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(); } catch (Exception) { }
        PutBack();
    }

    /// <summary>The setting of a WinCrew that is gone. Whoever holds the record, or refuses, may let go a little later: again for some minutes, then it ends.</summary>
    public static void PutBack()
    {
        for (int i = 0; i < 40; i++)
        {
            if (Json.Load<Record>(File, 40, out var r) && (r == null || Alive(r) || Restore())) return;
            Thread.Sleep(i < 10 ? 1000 : 10_000);
        }
    }
}

/// <summary>Keeps the screen on while the lid is open. Ends with WinCrew.</summary>
public sealed class ScreenAwake
{
    IntPtr request;
    public bool On { get; private set; }
    public void Set(bool on)
    {
        if (on == On) return;
        if (request == IntPtr.Zero) request = Native.PowerRequest(Shared.Name);
        bool done = on ? Native.PowerSetRequest(request, 0) : Native.PowerClearRequest(request, 0);  // PowerRequestDisplayRequired
        if (done) On = on;
    }
}
