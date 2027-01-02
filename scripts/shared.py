#!/usr/bin/env python3
"""Keeps the Mac and the Windows app together.

  scripts/shared.py                 writes what both apps read, from shared/*.json
  scripts/shared.py --follow        carries sentences changed in the Mac app since the last commit over to Windows
  scripts/shared.py --check [base]  fails when the two have drifted apart (GitHub runs this on every pull request)

Shared by hand-off, not by luck:
1. Version, colours and caches live in shared/*.json. Both apps get them as code. The Mac app draws with the colours of crewkit, the package it
   stands on, so there shared/theme.json becomes a test that the two are the same.
2. Every sentence of the Mac app must exist in the Windows app, with the words of shared/parity.json exchanged (Finder -> Explorer).
   One that only makes sense on a Mac is listed there under "macOnly".
3. When the files of a feature change on one side only, the check fails. Say "[mac only]" or "[windows only]" in the commit message if that is meant.
   Where the Mac half of a feature is in crewkit, that half is Package.swift: asking for a newer crewkit there counts as a change of it.
"""
import difflib, json, os, re, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NOTE = "Made by scripts/shared.py from shared/*.json. Change it there."
MAC = ["Sources/MacCrew", "Sources/MacCrewCore"]
WIN = ["windows/App", "windows/Core"]


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf-8") as f:
        return f.read()


def load(name):
    return json.loads(read("shared/" + name + ".json"))


def git(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, encoding="utf-8").stdout


# 1. ---------------------------------------------------------------- what both read

def quoted(s):
    return json.dumps(s, ensure_ascii=False)


def swift():
    p, out = load("product"), ["// " + NOTE, "import CrewKit", "", "public enum Shared {"]
    me = re.search(r"<key>CFBundleIdentifier</key><string>([^<]*)", read("Resources/Info.plist"))[1]
    out += [f"    public static let version = {quoted(p['version'])}", f"    public static let page = {quoted(p['page'])}", f"    public static let contact = {quoted(p['contact'])}"]
    out += ["    /// Which app this is, for crewkit", f"    public static let crew = Crew(name: {quoted(p['mac'])}, id: {quoted(me)}, version: version, page: page, contact: contact)", "", "    static let caches: [CacheRule] = ["]
    for r in load("caches")["rules"]:
        if not r.get("mac"):
            continue
        words = ", ".join(f"{k}: Words({quoted(r[k][0])}, {quoted(r[k][1])})" for k in ("title", "why", "after"))
        out.append(f"        CacheRule(id: {quoted(r['id'])}, {words},\n                  paths: [{', '.join(map(quoted, r['mac']))}], close: [{', '.join(map(quoted, r.get('macClose', [])))}], pinned: {str(r.get('pinned', False)).lower()}),")
    return "\n".join(out + ["    ]", "}", ""])


def colours():
    rows = [f"            ({quoted(k)}, Colours.{k}, (0x{v[0]}, 0x{v[1]}))," for k, v in load("theme").items() if k != "//"]
    return "\n".join(["// " + NOTE, "import CrewKit", "import Testing", "", "@Suite struct ColourTests {", "    /// The Mac app has its colours from crewkit, WinCrew from shared/theme.json", "    @Test func bothAppsHaveTheSameColours() {",
                      "        let all: [(String, (UInt32, UInt32), (UInt32, UInt32))] = [", *rows, "        ]", '        for (name, mac, shared) in all { #expect(mac == shared, "\\(name)") }', "    }", "}", ""])


def csharp():
    p, v = load("product"), load("product")["version"]
    out = ["// " + NOTE, "using System.Reflection;", f"[assembly: AssemblyTitle({quoted(p['windows'])})]", f"[assembly: AssemblyProduct({quoted(p['windows'])})]", f"[assembly: AssemblyVersion(\"{v}.0\")]", f"[assembly: AssemblyFileVersion(\"{v}.0\")]", "",
           "namespace Crew;", "", "public static class Shared", "{", f"    public const string Name = {quoted(p['windows'])};", f"    public const string Version = {quoted(v)};", f"    public const string Page = {quoted(p['page'])};", f"    public const string Contact = {quoted(p['contact'])};",
           "    /// <summary>The public half of the key that releases are signed with</summary>", f"    public const string UpdateKey = {quoted(p['updateKey'])};", "",
           "    /// <summary>Light, dark</summary>", "    public static readonly (string Name, uint Light, uint Dark)[] Colours =", "    {"]
    out += [f"        ({quoted(k)}, 0x{c[0]}, 0x{c[1]})," for k, c in load("theme").items() if k != "//"] + ["    };", "", "    public static readonly CacheRule[] Caches =", "    {"]
    for r in load("caches")["rules"]:
        if not r.get("windows"):
            continue
        words = ", ".join(f"new Words({quoted(r[k][0])}, {quoted(r[k][1])})" for k in ("title", "why", "after"))
        lists = ", ".join("new string[] { " + ", ".join(map(quoted, xs)) + " }" for xs in (r["windows"], r.get("windowsClose", [])))
        out.append(f"        new CacheRule({quoted(r['id'])}, {words},\n            {lists}, {str(r.get('pinned', False)).lower()}),")
    return "\n".join(out + ["    };", "}", ""])


def plist():
    v = load("product")["version"]
    number = lambda s, key, value: re.sub(rf"(<key>{key}</key><string>)[^<]*", rf"\g<1>{value}", s)
    a, b, c = map(int, v.split("."))
    return number(number(read("Resources/Info.plist"), "CFBundleShortVersionString", v), "CFBundleVersion", a * 10000 + b * 100 + c)


MADE = {"Sources/MacCrewCore/Shared.swift": swift, "Tests/MacCrewCoreTests/ColourTests.swift": colours, "windows/Core/Shared.cs": csharp, "Resources/Info.plist": plist}


# 2. ---------------------------------------------------------------- sentences

def literal(s, i, lang):
    """Reads the string that starts at s[i]. Gives its text with {} for every inserted value, those values, and where it ends."""
    dollar = lang == "cs" and s[i] == "$"
    i += 2 if dollar else 1
    text, values = "", []
    while s[i] != '"':
        if lang == "swift" and s.startswith("\\(", i) or dollar and s[i] == "{" and s[i + 1] != "{":
            start = i = i + (2 if lang == "swift" else 1)
            depth, pair = 1, "()" if lang == "swift" else "{}"
            while True:
                if s[i] == '"' or lang == "cs" and s.startswith('$"', i):
                    i = literal(s, i, lang)[2]
                    continue
                depth += (s[i] == pair[0]) - (s[i] == pair[1])
                if depth == 0:
                    break
                i += 1
            values.append(s[start:i])
            text += "{}"
            i += 1
        elif s[i] == "\\":
            text += s[i:i + 2]
            i += 2
        else:
            text += s[i]
            i += 1
    return text, values, i + 1


def sentences(source, lang):
    """Every pair of Korean and English in a source file"""
    call = re.compile(r'(?<![\w.])(?:t|Words)\(\s*(?=")' if lang == "swift" else r'(?<![\w.])(?:T|new Words)\(\s*(?=\$?")')
    found = []
    for m in call.finditer(source):
        ko, kv, i = literal(source, m.end(), lang)
        gap = re.match(r'\s*,\s*(?=\$?")', source[i:])
        if gap:
            at = i + gap.end()
            en, ev, end = literal(source, at, lang)
            found.append({"ko": ko, "en": en, "kv": kv, "ev": ev, "from": m.end(), "koEnd": i, "enFrom": at, "to": end})
    return found


def sources(folders, suffix, rev=None):
    if rev:
        names = [n for n in git("ls-tree", "-r", "--name-only", rev, *folders).split("\n") if n.endswith(suffix)]
        return {n: git("show", f"{rev}:{n}") for n in names}
    return {f"{d}/{n}": read(f"{d}/{n}") for d in folders if os.path.isdir(os.path.join(ROOT, d)) for n in sorted(os.listdir(os.path.join(ROOT, d))) if n.endswith(suffix)}


def exchange(pair, parity):
    ko, en = pair
    for a, b in parity["words"]["ko"]:
        ko = ko.replace(a, b)
    for a, b in parity["words"]["en"]:
        en = en.replace(a, b)
    return ko, en


def all_pairs(files, lang):
    return {(x["ko"], x["en"]): n for n, s in files.items() for x in sentences(s, lang) if x["ko"] and re.search("[가-힣]", x["ko"])}


def sentence_drift():
    parity, problems = load("parity"), []
    mac = all_pairs({n: s for n, s in sources(MAC, ".swift").items() if not n.endswith(("Shared.swift", "Demo.swift"))}, "swift")
    win = all_pairs(sources(WIN, ".cs"), "cs")
    only = set(parity["macOnly"])
    for pair, name in mac.items():
        want = exchange(pair, parity)
        if pair[0] in only or want in win:
            continue
        near = difflib.get_close_matches(want[0], [k for k, _ in win], 1, 0.75)
        problems.append(f"{name}: Windows does not say “{want[0]}” / “{want[1]}”" + (f"\n      it says “{near[0]}”" if near else ""))
    problems += [f"shared/parity.json: the Mac app no longer says “{s}”" for s in only - {k for k, _ in mac}]
    return problems


def follow(base):
    """A sentence reworded on the Mac is reworded on Windows too, with the values of the Windows code left as they are"""
    parity, old, new = load("parity"), sources(MAC, ".swift", base), sources(MAC, ".swift")
    change = {}
    for name in old.keys() & new.keys():
        a, b = [[(x["ko"], x["en"]) for x in sentences(s, "swift")] for s in (old[name], new[name])]
        for kind, a1, a2, b1, b2 in difflib.SequenceMatcher(None, a, b, autojunk=False).get_opcodes():
            if kind == "replace" and a2 - a1 == b2 - b1:
                change.update({exchange(x, parity): exchange(y, parity) for x, y in zip(a[a1:a2], b[b1:b2])})
    done = 0
    for name, source in sources(WIN, ".cs").items():
        for x in reversed(sentences(source, "cs")):
            y = change.get((x["ko"], x["en"]))
            if not y or y[0].count("{}") != len(x["kv"]) or y[1].count("{}") != len(x["ev"]):
                continue
            fill = lambda text, values: ("$" if values else "") + '"' + "".join(p + ("{" + values[i] + "}" if i < len(values) else "") for i, p in enumerate(text.split("{}"))) + '"'
            source = source[:x["from"]] + fill(y[0], x["kv"]) + source[x["koEnd"]:x["enFrom"]] + fill(y[1], x["ev"]) + source[x["to"]:]
            done += 1
            print(f"{name}: “{x['ko']}” → “{y[0]}”")
        with open(os.path.join(ROOT, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(source)
    print(f"{done} sentences carried over")


# 3. ---------------------------------------------------------------- features

def feature_drift(base):
    changed = set(git("diff", "--name-only", base, "HEAD").split("\n"))
    said = git("log", "--format=%B", f"{base}..HEAD").lower()
    # A feature that is new here has nothing to drift from yet
    before = git("show", f"{base}:shared/parity.json")
    old = {f["name"] for f in json.loads(before)["features"]} if before else set()
    problems = []
    for f in load("parity")["features"]:
        if f["name"] not in old:
            continue
        mac, win = changed & set(f["mac"]), changed & set(f["windows"])
        if mac and not win and "[mac only]" not in said:
            problems.append(f"{f['name']}: changed on the Mac ({', '.join(sorted(mac))}), not on Windows ({', '.join(f['windows'])})")
        if win and not mac and "[windows only]" not in said:
            problems.append(f"{f['name']}: changed on Windows ({', '.join(sorted(win))}), not on the Mac ({', '.join(f['mac'])})")
    return problems


def listed():
    known = {p for f in load("parity")["features"] for p in f["mac"] + f["windows"]} | set(load("parity")["own"])
    here = {n for n in [*sources(MAC, ".swift"), *sources(WIN, ".cs")] if n not in MADE} | {"Package.swift"}
    return [f"shared/parity.json: {n} belongs to no feature" for n in sorted(here - known)] + [f"shared/parity.json: {n} does not exist" for n in sorted(known - here)]


def main():
    args = sys.argv[1:]
    if "--check" in args:
        base = args[args.index("--check") + 1] if len(args) > args.index("--check") + 1 else ""
        problems = [f"{p} is out of date: run scripts/shared.py" for p, make in MADE.items() if not os.path.exists(os.path.join(ROOT, p)) or read(p) != make()]
        problems += listed() + sentence_drift()
        if base.strip("0") and git("rev-parse", "--verify", "--quiet", base + "^{commit}"):
            problems += feature_drift(base)
        for p in problems:
            print("✘", p)
        if problems:
            sys.exit(1)
        print("✔ The Mac and the Windows app agree")
        return
    for path, make in MADE.items():
        made = make()
        if not os.path.exists(os.path.join(ROOT, path)) or read(path) != made:
            with open(os.path.join(ROOT, path), "w", encoding="utf-8", newline="\n") as f:
                f.write(made)
            print("wrote", path)
    if "--follow" in args:
        follow(next((a for a in args if not a.startswith("--")), "HEAD"))


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    main()
