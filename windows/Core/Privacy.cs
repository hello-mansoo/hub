using System.Collections.Generic;
using System.Linq;

namespace Crew;

/// <summary>WinCrew needs only sizes. So the places that hold secrets or private talk are never entered, though Windows would allow it.
/// They end up in "not measured" as one number.
///
/// Three layers, each enough by itself:
/// 1. WinCrew runs as the person and never asks for an administrator to read: Windows keeps the system and other accounts shut.
/// 2. This list. To shut one more place, add a line.
/// 3. WinCrew reads names, sizes and dates of files. No code in it opens a file it measures.</summary>
public static class Privacy
{
    /// <summary>Below the home folder</summary>
    public static readonly string[] Never =
    {
        @"AppData\Roaming\Microsoft\Credentials", @"AppData\Local\Microsoft\Credentials", @"AppData\Local\Microsoft\Vault", @"AppData\Roaming\Microsoft\Vault",  // passwords
        @"AppData\Roaming\Microsoft\Protect", @"AppData\Roaming\Microsoft\Crypto", @"AppData\Roaming\Microsoft\SystemCertificates",                             // keys
        @"AppData\Local\Microsoft\Outlook", @"AppData\Local\Comms", @"AppData\Roaming\Thunderbird",                                                            // mail
        @"AppData\Roaming\Microsoft\Windows\Recent", @"AppData\Local\ConnectedDevicesPlatform",                                                                 // what a person did when
        ".ssh", ".gnupg", ".aws",
    };
    public static HashSet<string> Places(string home) => new(Never.Select(n => home + @"\" + n), System.StringComparer.OrdinalIgnoreCase);
}
