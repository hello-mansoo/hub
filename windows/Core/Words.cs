global using static Crew.Say;
using System;
using System.Globalization;

namespace Crew;

/// <summary>The same sentence in Korean and English. Both are kept, so a list made earlier follows a change of language.</summary>
public sealed class Words : IEquatable<Words>
{
    public string Ko { get; set; } = "";
    public string En { get; set; } = "";
    public Words() { }
    public Words(string ko, string en) { Ko = ko; En = en; }
    /// <summary>A name that is the same in both, such as a file name</summary>
    public Words(string same) { Ko = En = same; }

    public static bool English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ko";
    public string Text => English ? En : Ko;
    public static Words operator +(Words a, Words b) => new(a.Ko + b.Ko, a.En + b.En);
    public static Words operator +(Words a, string b) => new(a.Ko + b, a.En + b);
    public bool Equals(Words? o) => o != null && o.Ko == Ko && o.En == En;
    public override bool Equals(object? o) => Equals(o as Words);
    public override int GetHashCode() => Ko.GetHashCode() ^ En.GetHashCode();
    public override string ToString() => Text;
}

public static class Say
{
    /// <summary>Short form for a screen: the sentence in the language in use now</summary>
    public static string T(string ko, string en) => Words.English ? en : ko;
}
