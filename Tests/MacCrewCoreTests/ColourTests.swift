// Made by scripts/shared.py from shared/*.json. Change it there.
import CrewKit
import Testing

@Suite struct ColourTests {
    /// The Mac app has its colours from crewkit, WinCrew from shared/theme.json
    @Test func bothAppsHaveTheSameColours() {
        let all: [(String, (UInt32, UInt32), (UInt32, UInt32))] = [
            ("bg", Colours.bg, (0xf6f8fb, 0x0f1217)),
            ("surface", Colours.surface, (0xffffff, 0x161a21)),
            ("soft", Colours.soft, (0xf1f5f9, 0x1e242d)),
            ("text", Colours.text, (0x111827, 0xe8ecf2)),
            ("muted", Colours.muted, (0x5f6b7a, 0x9ba7b6)),
            ("border", Colours.border, (0xdbe3ee, 0x2a323d)),
            ("borderStrong", Colours.borderStrong, (0xb8c6d8, 0x465263)),
            ("dots", Colours.dots, (0xd5dfec, 0x262e39)),
            ("accent", Colours.accent, (0x3182f6, 0x5b9dff)),
            ("accentSoft", Colours.accentSoft, (0xe9f0ff, 0x1b2b47)),
            ("accentText", Colours.accentText, (0x1d5fd1, 0x8dbbff)),
            ("onAccent", Colours.onAccent, (0xffffff, 0x0f1217)),
            ("red", Colours.red, (0xc81e3a, 0xff8c9c)),
            ("orange", Colours.orange, (0xb45309, 0xf5ab62)),
            ("green", Colours.green, (0x0f766e, 0x5fcfbf)),
            ("thumb", Colours.thumb, (0xffffff, 0xe8ecf2)),
            ("tintOrange", Colours.tintOrange, (0xfff1e3, 0x33241a)),
            ("tintGreen", Colours.tintGreen, (0xe7f7ef, 0x16302a)),
        ]
        for (name, mac, shared) in all { #expect(mac == shared, "\(name)") }
    }
}
