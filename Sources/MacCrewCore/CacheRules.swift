import Foundation

/// A cache MacCrew knows by name. To teach it another one, add a line: the list, the last check before deleting
/// and the test that compares the two all read this table.
public struct CacheRule {
    public var id: String
    public var title: Words, why: Words, after: Words
    /// Below the home folder. `*` stands for one folder name.
    public var paths: [String]
    /// Apps that must be closed first
    public var close: [String] = []
    /// Left alone until the owner lets it go (the pin on the row)
    public var pinned = false

    static let again = Words("필요할 때 다시 받습니다", "Downloaded again when needed")

    public static let all: [CacheRule] = [
        CacheRule(id: "chrome", title: Words("Chrome 캐시", "Chrome cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"),
                  after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Google/Chrome", "Library/Caches/Google/Chrome-headless"], close: ["com.google.Chrome"]),
        CacheRule(id: "edge", title: Words("Microsoft Edge 캐시", "Microsoft Edge cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"),
                  after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Microsoft Edge"], close: ["com.microsoft.edgemac"]),
        CacheRule(id: "editors", title: Words("JetBrains·Android Studio 캐시", "JetBrains and Android Studio caches"), why: Words("프로젝트 색인. 코드 수정 이력(LocalHistory)은 남깁니다", "Project indexes. Your edit history (LocalHistory) stays"),
                  after: Words("다음에 열 때 색인을 다시 만듭니다", "Indexed again the next time you open a project"),
                  paths: ["Library/Caches/JetBrains/*/*", "Library/Caches/Google/AndroidStudio*/*"],
                  close: ["com.jetbrains.intellij", "com.jetbrains.intellij.ce", "com.jetbrains.datagrip", "com.jetbrains.WebStorm", "com.jetbrains.pycharm", "com.google.android.studio"]),
        CacheRule(id: "gradle", title: Words("Gradle 캐시", "Gradle cache"), why: Words("안드로이드·자바 빌드가 내려받은 파일", "Files an Android or Java build downloaded"), after: again, paths: [".gradle/caches", ".gradle/wrapper", ".gradle/daemon"]),
        CacheRule(id: "xcode", title: Words("Xcode 빌드 결과", "Xcode build output"), why: Words("앱을 빌드하고 남은 중간 파일", "Left over from building apps"), after: Words("다음 빌드 때 다시 만듭니다", "Made again by the next build"),
                  paths: ["Library/Developer/Xcode/DerivedData", "Library/Developer/CoreSimulator/Caches"], close: ["com.apple.dt.Xcode"]),
        CacheRule(id: "packages", title: Words("pnpm·yarn·node-gyp 캐시", "pnpm, yarn and node-gyp caches"), why: Words("설치할 때 내려받은 사본", "Copies of downloaded packages"), after: again,
                  paths: ["Library/Caches/pnpm", "Library/Caches/Yarn", "Library/Caches/node-gyp", ".yarn/berry/cache"]),
        CacheRule(id: "npm", title: Words("npm 캐시", "npm cache"), why: Words("설치할 때 내려받은 패키지 사본", "Copies of downloaded packages"), after: again, paths: [".npm/_cacache"], pinned: true),
        CacheRule(id: "pip", title: Words("pip 캐시", "pip cache"), why: Words("파이썬 패키지 사본", "Copies of Python packages"), after: again, paths: ["Library/Caches/pip"], pinned: true),
        CacheRule(id: "homebrew", title: Words("Homebrew 캐시", "Homebrew cache"), why: Words("설치하고 남은 내려받은 파일", "Downloads left after installing"), after: again, paths: ["Library/Caches/Homebrew"], pinned: true),
        CacheRule(id: "typescript", title: Words("TypeScript 캐시", "TypeScript cache"), why: Words("편집기가 받은 타입 정의", "Type definitions your editor downloaded"), after: again, paths: ["Library/Caches/typescript"], pinned: true),
    ]

    /// Folders with the same four caches inside every Electron app
    static let electron: Set<String> = ["Cache", "Code Cache", "GPUCache", "CachedData"]

    /// Where Sparkle, the updater inside many Mac apps, keeps the new versions it downloaded
    static let sparkle = "org.sparkle-project.Sparkle"
    /// Whole cache folders that hold nothing but updates (Squirrel, electron-updater)
    static func onlyUpdates(_ folder: String) -> Bool { folder.hasSuffix(".ShipIt") || folder.hasSuffix("-updater") }

    static func matches(_ pattern: String, _ path: String) -> Bool {
        let p = pattern.split(separator: "/"), q = path.split(separator: "/")
        return p.count == q.count && zip(p, q).allSatisfy { a, b in a.hasSuffix("*") ? b.hasPrefix(a.dropLast()) : a == b }
    }
}
