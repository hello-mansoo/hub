using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace Crew;

/// <summary>A small program WinCrew looks after. Any script or app can join by putting a JSON file into the tools folder (docs/ADD_A_TOOL.md);
/// WinCrew itself does not have to be built again.</summary>
[DataContract]
public sealed class Tool
{
    [DataMember(Name = "id")] public string Id = "";
    [DataMember(Name = "name")] public string Name = "";
    [DataMember(Name = "summary")] public string Summary = "";
    /// <summary>Programs with their arguments. No shell reads them.</summary>
    [DataMember(Name = "start")] public List<string>? Start;
    [DataMember(Name = "stop")] public List<string>? Stop;
    /// <summary>Answers 0 while the tool is on</summary>
    [DataMember(Name = "status")] public List<string>? Status;
    /// <summary>A page, a file or an app to open</summary>
    [DataMember(Name = "open")] public string? Open;
    [DataMember(Name = "log")] public string? Log;

    public string? Problem
    {
        get
        {
            if (string.IsNullOrEmpty(Id) || Id.IndexOfAny(new[] { '/', '\\' }) >= 0) return T("id가 올바르지 않습니다", "the id is not valid");
            foreach (var (name, command) in new[] { ("start", Start), ("stop", Stop), ("status", Status) })
                if (command != null && (command.Count == 0 || !Full(command[0]))) return T($"{name}은 전체 경로로 시작해야 합니다", $"{name} must start with a full path");
            if (Start == null != (Stop == null) || Start != null && Status == null) return T("start, stop, status는 함께 있어야 합니다", "start, stop and status belong together");
            return null;
        }
    }
    static bool Full(string s) => s.StartsWith("~") || s.Length > 2 && s[1] == ':' || s.StartsWith("%");
    public static string Expand(string s) => s.StartsWith(@"~\") || s.StartsWith("~/") ? Paths.Home + s.Substring(1).Replace('/', '\\') : Environment.ExpandEnvironmentVariables(s);
}

public static class Tools
{
    public static string Folder { get { string p = Paths.Support + @"\tools"; Directory.CreateDirectory(p); return p; } }

    public static (List<Tool> Tools, List<string> Problems) Read(string? folder = null)
    {
        var tools = new List<Tool>(); var problems = new List<string>();
        foreach (string file in Directory.GetFiles(folder ?? Folder, "*.json").OrderBy(f => f))
        {
            var tool = Json.Read<Tool>(file); string name = Paths.Name(file);
            if (tool == null) problems.Add(name + ": " + T("읽을 수 없습니다", "cannot be read"));
            else if (tool.Problem is { } p) problems.Add($"{name}: {p}");
            else tools.Add(tool);
        }
        return (tools, problems);
    }
    public static RunResult Go(List<string> command, double timeout = 15) => Run.Program(Tool.Expand(command[0]), command.Skip(1).Select(Tool.Expand), timeout);
    public static bool? IsOn(Tool t) => t.Status == null ? null : Go(t.Status, 5).Ok;
}
