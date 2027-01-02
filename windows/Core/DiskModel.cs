using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Crew;

/// <summary>What may be done with something on the disk. The screen shows them in this order.</summary>
public enum Tier
{
    /// <summary>Comes back by itself or with a download: may be deleted for good</summary>
    Safe,
    /// <summary>A person's own file or a result nobody can make again: goes to the Recycle Bin, never straight away</summary>
    Review,
    /// <summary>Kept on purpose, by rule or because the owner said so</summary>
    Keep,
}

public enum Act
{
    None,
    /// <summary>Deleted for good. Every path passes DeleteRules again just before.</summary>
    Remove,
    Recycle,
    EmptyBin,
    DockerBuildCache,
    DockerDanglingImages,
}

/// <summary>One of several things inside an item, such as one project. A person can leave it out of the delete.</summary>
public sealed class Piece
{
    /// <summary>Where it is, not what is in it now: a person's choice to keep it must survive when a part of it is gone</summary>
    public string Id => Place + @"\" + Name;
    public string Name { get; set; } = "";
    /// <summary>The folder it is in</summary>
    public string Place { get; set; } = "";
    public List<string> Paths { get; set; } = new();
    public long Bytes { get; set; }
    public DateTime? Changed { get; set; }
}

public sealed class DiskItem
{
    public string Id { get; set; } = "";
    public Tier Tier { get; set; }
    public Words Title { get; set; } = new();
    /// <summary>What it is and why it may go, in one line</summary>
    public Words Why { get; set; } = new();
    /// <summary>What happens afterwards</summary>
    public Words After { get; set; } = new();
    public long Bytes { get; set; }
    /// <summary>Where it is, for Explorer</summary>
    public List<string> Places { get; set; } = new();
    public Act Act { get; set; }
    /// <summary>What Remove and Recycle work on</summary>
    public List<string> Paths { get; set; } = new();
    /// <summary>Program files that must be closed first</summary>
    public List<string> CloseFirst { get; set; } = new();
    /// <summary>Why it cannot go now, if something is using it</summary>
    public Words? Busy { get; set; }
    public DateTime? Changed { get; set; }
    /// <summary>A person's own file in the OneDrive folder (OneDrive, or OneDrive - Company): what goes from there goes from every device</summary>
    public bool InCloud() => Act == Act.Recycle && Paths.Any(Cloud);
    public static bool Cloud(string path) => Crew.Paths.Rest(path, Crew.Paths.Home) is { } r && r[0].StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase);
    /// <summary>Ticked when the list first appears. Only for things WinCrew knows by name.</summary>
    public bool Ticked { get; set; } = true;
    /// <summary>What it consists of. Empty when there is nothing to choose from; otherwise together exactly Paths.</summary>
    public List<Piece> Pieces { get; set; } = new();
    /// <summary>A page of Windows that takes care of it (ms-settings:…)</summary>
    public string? Page { get; set; }

    /// <summary>WinCrew deletes or moves its Paths itself. Otherwise Docker or Windows does it.</summary>
    public bool ByPath => Act is Act.Remove or Act.Recycle;

    /// <summary>The same without the pieces a person wants to keep. It only ever gets smaller: no path is added.</summary>
    public DiskItem? Without(ICollection<string> kept)
    {
        var left = Pieces.Where(p => kept.Contains(p.Id)).ToList();
        if (left.Count == 0) return this;
        if (Act != Act.Remove && Act != Act.Recycle) return this;
        var gone = new HashSet<string>(left.SelectMany(p => p.Paths), StringComparer.OrdinalIgnoreCase);
        var i = (DiskItem)MemberwiseClone();
        i.Paths = Paths.Where(p => !gone.Contains(p)).ToList();
        i.Places = Places.Where(p => !gone.Contains(p)).ToList();
        i.Pieces = Pieces.Where(p => !kept.Contains(p.Id)).ToList();
        i.Bytes -= left.Sum(p => p.Bytes);
        return i.Pieces.Count == 0 ? null : i;
    }
}

public sealed class DiskPart
{
    public sealed class Child { public string Path { get; set; } = ""; public long Bytes { get; set; } }
    public string Id { get; set; } = "";
    public Words Name { get; set; } = new();
    public Words Note { get; set; } = new();
    public long Bytes { get; set; }
    public List<Child> Children { get; set; } = new();
    /// <summary>The folders it counts. Empty in a result of an older version.</summary>
    public List<string> Roots { get; set; } = new();
}

public sealed class DiskReport
{
    public DateTime At { get; set; }
    public double Seconds { get; set; }
    public long Total { get; set; }
    public long Free { get; set; }
    public List<DiskItem> Items { get; set; } = new();
    public List<DiskPart> Parts { get; set; } = new();
    /// <summary>Folders Windows did not let us open</summary>
    public int Denied { get; set; }
    /// <summary>Only the caches: the rest is still being measured</summary>
    public bool Partial { get; set; }
    public long Used => Total - Free;

    /// <summary>The pins of now, on a result that may be older than they are</summary>
    public void Pin(ICollection<string> kept) { foreach (var i in Items) if (i.Tier != Tier.Review && i.Act != Act.None) i.Tier = kept.Contains(i.Id) ? Tier.Keep : Tier.Safe; }
    /// <summary>What is ticked in a new result. What was there before stays as it was; something new follows its rule, unless the person once unticked it.</summary>
    public HashSet<string> Ticks(DiskReport? before, ICollection<string> ticked, ICollection<string> unticked)
    {
        var known = new HashSet<string>(before?.Items.Select(i => i.Id) ?? Array.Empty<string>());
        return new(Items.Where(i => i.Tier != Tier.Keep && (known.Contains(i.Id) ? ticked.Contains(i.Id) : i.Ticked && !unticked.Contains(i.Id))).Select(i => i.Id));
    }
    /// <summary>What is still ticked after a delete: nothing that is gone, and no bin that has just got something new. Nobody has said yes to that.</summary>
    public HashSet<string> TicksAfter(ICollection<string> ticked, bool filled) => new(Items.Where(i => ticked.Contains(i.Id) && !(filled && i.Id == "trash")).Select(i => i.Id));

    public List<DiskItem> Of(Tier tier) => Items.Where(i => i.Tier == tier).OrderByDescending(i => i.Bytes).ToList();
}

public static class Volume
{
    /// <summary>Total and free bytes of the disk the home folder is on</summary>
    public static (long Total, long Free) Now(string? path = null)
    {
        try { var d = new DriveInfo(Path.GetPathRoot(path ?? Paths.Home)); return (d.TotalSize, d.AvailableFreeSpace); } catch (Exception) { return (0, 0); }
    }

    static bool? turning;
    /// <summary>A disk with moving parts: many readers at once make it slower, and everything else with it</summary>
    public static bool Turning => turning ??= Native.SeekPenalty(Path.GetPathRoot(Paths.Home).TrimEnd('\\'));
}
