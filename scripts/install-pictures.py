#!/usr/bin/env python3
"""Draws the install steps at the top of the README: scripts/install-pictures.py
The windows of macOS and Windows are drawn, not photographed, so that they stay sharp and hold no one's data. The words on the buttons are the real ones."""
import html, os, re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
W, H, GAP = 300, 236, 16
KOREAN = {
    "Install MacCrew: drag it into Applications, open it, press Open Anyway once, done": "MacCrew 설치: 응용 프로그램 폴더로 끌어다 놓고, 열고, ‘그래도 열기’를 한 번 누르면 끝",
    "Drag it into Applications": "응용 프로그램으로 끌어다 놓기",
    "Applications": "응용 프로그램",
    "Open it, then press Done": "열어 보고, 완료 누르기",
    "“MacCrew” Not Opened": "‘MacCrew’을(를) 열지 않음",
    "Apple could not verify “MacCrew”": "Apple은 ‘MacCrew’에 … 악성 코드가",
    "is free of malware that may harm": "없음을 확인할 수 없습니다.",
    "your Mac …": "",
    "Move to Trash": "휴지통으로 이동",
    "Done": "완료",
    "Press Open Anyway, once": "‘그래도 열기’ 한 번 누르기",
    "System Settings  ›  Privacy & Security": "시스템 설정  ›  개인정보 보호 및 보안",
    "Security": "보안",
    "“MacCrew” was blocked": "Mac을 보호하기 위해",
    "to protect your Mac.": "‘MacCrew’을(를) 차단 …",
    "Open Anyway": "그래도 열기",
    "It lives in the menu bar": "메뉴 막대에 있습니다",
    "Fri 9:41": "금 9:41",
    "Install WinCrew: open the download, press More info and Run anyway once, press Install, done": "WinCrew 설치: 받은 파일을 열고, 추가 정보와 실행을 한 번 누르고, 설치를 누르면 끝",
    "Open WinCrew.exe": "WinCrew.exe 열기",
    "Downloads": "다운로드",
    "0.5 MB · just now": "0.5 MB · 방금",
    "No setup program, nothing else": "이 파일 하나면 됩니다.",
    "to download.": "더 받을 것은 없습니다.",
    "More info, then Run anyway": "추가 정보, 그다음 실행",
    "Windows protected your PC": "Windows의 PC 보호",
    "Microsoft Defender SmartScreen prevented an": "Microsoft Defender SmartScreen에서",
    "unrecognized app from starting. …": "인식할 수 없는 앱의 시작을 차단했습니다. …",
    "More info": "추가 정보",
    "Run anyway": "실행",
    "Don’t run": "실행 안 함",
    "Press Install": "설치 누르기",
    "Install WinCrew?": "WinCrew를 설치할까요?",
    "No administrator needed.": "관리자 권한은 필요 없습니다.",
    "Install": "설치",
    "It lives in the taskbar": "작업 표시줄에 있습니다",
    "9:41 AM": "오전 9:41",
    "Not there? It is behind the ^": "안 보이면 ^ 안에 있습니다",
}
korean = False
INK, MUTED, BLUE, LINE, SOFT = "#111827", "#5f6b7a", "#3182f6", "#dbe3ee", "#f1f5f9"


def art(name, x, y, w):
    """One of the drawings of the app, put in whole"""
    s = open(os.path.join(ROOT, "Resources", name + ".svg"), encoding="utf-8").read()
    box = re.search(r'viewBox="([^"]+)"', s).group(1)
    vw, vh = map(float, box.split()[2:])
    inner = s[s.index(">", s.index("<svg")) + 1:s.rindex("</svg>")]
    return f'<svg x="{x}" y="{y}" width="{w}" height="{w * vh / vw:.1f}" viewBox="{box}">{inner}</svg>'


def say(s):
    return KOREAN.get(s, s) if korean else s


def text(s, x, y, size=12, weight=400, colour=INK, anchor="start"):
    s = say(s)
    return f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{weight}" fill="{colour}" text-anchor="{anchor}">{html.escape(s)}</text>'


def box(x, y, w, h, fill="#fff", r=10, stroke=LINE, extra=""):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}" stroke="{stroke}" {extra}/>'


def button(s, x, y, w, on=False, h=24):
    return box(x, y, w, h, BLUE if on else "#fff", 6, BLUE if on else "#b8c6d8") + text(s, x + w / 2, y + h / 2 + 4, 11.5, 600, "#fff" if on else INK, "middle")


def hand(x, y):
    """Where to press"""
    return f'<path d="M0 0v17l4.4-4 3 7 3.2-1.4-3-6.8 6-.3z" transform="translate({x} {y})" fill="{INK}" stroke="#fff" stroke-width="1.5" stroke-linejoin="round"/>'


def steps(file, title, cards):
    n = len(cards)
    w = n * W + (n - 1) * GAP + 2
    out = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {H + 2}" width="{w}" height="{H + 2}" font-family="-apple-system, \'Segoe UI\', \'Malgun Gothic\', Helvetica, Arial, sans-serif" role="img" aria-label="{html.escape(say(title))}">']
    for i, (name, inside) in enumerate(cards):
        out.append(f'<g transform="translate({1 + i * (W + GAP)} 1)">' + box(0, 0, W, H, "#f6f8fb", 16)
                   + f'<circle cx="24" cy="25" r="11" fill="{BLUE}"/>' + text(str(i + 1), 24, 29.5, 13, 700, "#fff", "middle") + text(name, 43, 30, 14, 700) + inside + "</g>")
    file = file.replace(".svg", "-ko.svg") if korean else file
    with open(os.path.join(ROOT, "docs/images", file), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>", ""]))
    print("wrote docs/images/" + file)


def mac_window(x, y, w, h, inside):
    dots = "".join(f'<circle cx="{x + 14 + 13 * i}" cy="{y + 12}" r="4" fill="{c}"/>' for i, c in enumerate(["#ff5f57", "#febc2e", "#28c840"]))
    return box(x, y, w, h) + dots + inside


FOLDER = '<path d="M{0} {1}h18l6 7h32v34a5 5 0 0 1-5 5h-46a5 5 0 0 1-5-5z" fill="#7db4f5"/><path d="M{0} {2}h56v28a5 5 0 0 1-5 5h-46a5 5 0 0 1-5-5z" fill="#a5cdfb"/>'

for korean in (False, True):
    steps("install-mac.svg", "Install MacCrew: drag it into Applications, open it, press Open Anyway once, done", [
        ("Drag it into Applications", mac_window(20, 52, 260, 162,
            art("icon", 46, 92, 64) + text("MacCrew", 78, 178, 11.5, 600, INK, "middle") + FOLDER.format(190, 100, 113) + text("Applications", 218, 178, 11.5, 600, INK, "middle")
            + f'<path d="M126 126h42m-12-12 13 12-13 12" fill="none" stroke="{BLUE}" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/>') ),
        ("Open it, then press Done", box(50, 50, 200, 170, "#fff", 14) + art("icon", 132, 62, 36) + text("“MacCrew” Not Opened", 150, 118, 12, 700, INK, "middle")
            + text("Apple could not verify “MacCrew”", 150, 136, 9.5, 400, MUTED, "middle") + text("is free of malware that may harm", 150, 148, 9.5, 400, MUTED, "middle") + text("your Mac …", 150, 160, 9.5, 400, MUTED, "middle")
            + button("Move to Trash", 62, 180, 90) + button("Done", 158, 180, 80, True) + hand(206, 194)),
        ("Press Open Anyway, once", mac_window(20, 52, 260, 162,
            text("System Settings  ›  Privacy & Security", 34, 92, 11, 600, MUTED) + text("Security", 34, 122, 12.5, 700)
            + box(32, 132, 236, 66, SOFT, 8) + text("“MacCrew” was blocked", 44, 156, 10.5) + text("to protect your Mac.", 44, 171, 10.5) + button("Open Anyway", 168, 152, 90) + hand(226, 168))),
        ("It lives in the menu bar", f'<rect x="20" y="52" width="260" height="26" rx="8" fill="#1c1c1e"/>' + art("menu-on", 104, 56, 18).replace("#000", "#fff").replace("black", "#fff") + text("38GB", 126, 69.5, 11.5, 600, "#fff") + text("Fri 9:41", 228, 69.5, 11, 500, "#fff")
            + f'<path d="M113 94v-9m-5 5 5-5 5 5" fill="none" stroke="{BLUE}" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"/>' + art("broom", 92, 96, 116) + ""),
    ])


    def win_icon(x, y):
        return art("icon", x, y, 30)


    steps("install-windows.svg", "Install WinCrew: open the download, press More info and Run anyway once, press Install, done", [
        ("Open WinCrew.exe", box(20, 52, 260, 162) + text("Downloads", 36, 76, 12.5, 700) + f'<path d="M20 88h260" stroke="{LINE}"/>' + box(30, 98, 240, 44, "#e9f0ff", 6, "#b9d2fb") + win_icon(40, 105) + text("WinCrew.exe", 80, 118, 12, 600) + text("0.5 MB · just now", 80, 133, 10.5, 400, MUTED) + hand(178, 122)
            + text("No setup program, nothing else", 150, 176, 11, 400, MUTED, "middle") + text("to download.", 150, 191, 11, 400, MUTED, "middle")),
        ("More info, then Run anyway", '<rect x="20" y="52" width="260" height="162" rx="4" fill="#0067c0"/>' + text("Windows protected your PC", 36, 82, 15, 600, "#fff") + text("Microsoft Defender SmartScreen prevented an", 36, 104, 10, 400, "#fff") + text("unrecognized app from starting. …", 36, 117, 10, 400, "#fff")
            + '<text x="36" y="138" font-size="11" fill="#fff" text-decoration="underline">' + say("More info") + "</text>" + hand(84, 131)
            + '<rect x="98" y="174" width="82" height="25" fill="#fff"/>' + text("Run anyway", 139, 190.5, 11, 600, INK, "middle") + '<rect x="188" y="174" width="78" height="25" fill="none" stroke="#fff"/>' + text("Don’t run", 227, 190.5, 11, 600, "#fff", "middle") + hand(160, 189)),
        ("Press Install", box(60, 48, 180, 174, "#fff", 12) + art("broom", 112, 54, 76) + text("Install WinCrew?", 150, 144, 14, 700, INK, "middle") + text("No administrator needed.", 150, 160, 10, 400, MUTED, "middle") + button("Install", 78, 172, 144, True, 28) + hand(176, 190)),
        ("It lives in the taskbar", '<rect x="20" y="188" width="260" height="30" rx="6" fill="#1f1f1f"/>' + text("^", 150, 208, 13, 600, "#fff", "middle") + art("menu-on", 168, 194, 18).replace("#000", "#fff").replace("black", "#fff") + text("9:41 AM", 264, 207, 10.5, 400, "#fff", "end")
            + f'<path d="M177 172v9m-5-5 5 5 5-5" fill="none" stroke="{BLUE}" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"/>' + art("broom", 96, 46, 108) + ""
            + text("Not there? It is behind the ^", 20 + 130, 166, 11, 400, MUTED, "middle")),
    ])
