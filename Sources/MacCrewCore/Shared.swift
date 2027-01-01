// Made by scripts/shared.py from shared/*.json. Change it there.

public enum Shared {
    public static let version = "1.0.0"
    public static let page = "https://github.com/hello-mansoo/maccrew"
    public static let contact = "contact@teddy-kim.com"

    /// Light, dark
    public enum Colour {
        public static let bg: (UInt32, UInt32) = (0xf6f8fb, 0x0f1217)
        public static let surface: (UInt32, UInt32) = (0xffffff, 0x161a21)
        public static let soft: (UInt32, UInt32) = (0xf1f5f9, 0x1e242d)
        public static let text: (UInt32, UInt32) = (0x111827, 0xe8ecf2)
        public static let muted: (UInt32, UInt32) = (0x5f6b7a, 0x9ba7b6)
        public static let border: (UInt32, UInt32) = (0xdbe3ee, 0x2a323d)
        public static let borderStrong: (UInt32, UInt32) = (0xb8c6d8, 0x465263)
        public static let dots: (UInt32, UInt32) = (0xd5dfec, 0x262e39)
        public static let accent: (UInt32, UInt32) = (0x3182f6, 0x5b9dff)
        public static let accentSoft: (UInt32, UInt32) = (0xe9f0ff, 0x1b2b47)
        public static let accentText: (UInt32, UInt32) = (0x1d5fd1, 0x8dbbff)
        public static let onAccent: (UInt32, UInt32) = (0xffffff, 0x0f1217)
        public static let red: (UInt32, UInt32) = (0xc81e3a, 0xff8c9c)
        public static let orange: (UInt32, UInt32) = (0xb45309, 0xf5ab62)
        public static let green: (UInt32, UInt32) = (0x0f766e, 0x5fcfbf)
        public static let thumb: (UInt32, UInt32) = (0xffffff, 0xe8ecf2)
        public static let tintOrange: (UInt32, UInt32) = (0xfff1e3, 0x33241a)
        public static let tintGreen: (UInt32, UInt32) = (0xe7f7ef, 0x16302a)
    }

    static let caches: [CacheRule] = [
        CacheRule(id: "chrome", title: Words("Chrome 캐시", "Chrome cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Google/Chrome", "Library/Caches/Google/Chrome-headless"], close: ["com.google.Chrome"], pinned: false),
        CacheRule(id: "edge", title: Words("Microsoft Edge 캐시", "Microsoft Edge cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Microsoft Edge"], close: ["com.microsoft.edgemac"], pinned: false),
        CacheRule(id: "editors", title: Words("JetBrains·Android Studio 캐시", "JetBrains and Android Studio caches"), why: Words("프로젝트 색인. 코드 수정 이력(LocalHistory)은 남깁니다", "Project indexes. Your edit history (LocalHistory) stays"), after: Words("다음에 열 때 색인을 다시 만듭니다", "Indexed again the next time you open a project"),
                  paths: ["Library/Caches/JetBrains/*/*", "Library/Caches/Google/AndroidStudio*/*"], close: ["com.jetbrains.intellij", "com.jetbrains.intellij.ce", "com.jetbrains.datagrip", "com.jetbrains.WebStorm", "com.jetbrains.pycharm", "com.google.android.studio"], pinned: false),
        CacheRule(id: "gradle", title: Words("Gradle 캐시", "Gradle cache"), why: Words("안드로이드·자바 빌드가 내려받은 파일", "Files an Android or Java build downloaded"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: [".gradle/caches", ".gradle/wrapper", ".gradle/daemon"], close: [], pinned: false),
        CacheRule(id: "xcode", title: Words("Xcode 빌드 결과", "Xcode build output"), why: Words("앱을 빌드하고 남은 중간 파일", "Left over from building apps"), after: Words("다음 빌드 때 다시 만듭니다", "Made again by the next build"),
                  paths: ["Library/Developer/Xcode/DerivedData", "Library/Developer/CoreSimulator/Caches"], close: ["com.apple.dt.Xcode"], pinned: false),
        CacheRule(id: "packages", title: Words("pnpm·yarn·node-gyp 캐시", "pnpm, yarn and node-gyp caches"), why: Words("설치할 때 내려받은 사본", "Copies of downloaded packages"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: ["Library/Caches/pnpm", "Library/Caches/Yarn", "Library/Caches/node-gyp", ".yarn/berry/cache"], close: [], pinned: false),
        CacheRule(id: "npm", title: Words("npm 캐시", "npm cache"), why: Words("설치할 때 내려받은 패키지 사본", "Copies of downloaded packages"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: [".npm/_cacache"], close: [], pinned: true),
        CacheRule(id: "pip", title: Words("pip 캐시", "pip cache"), why: Words("파이썬 패키지 사본", "Copies of Python packages"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: ["Library/Caches/pip"], close: [], pinned: true),
        CacheRule(id: "homebrew", title: Words("Homebrew 캐시", "Homebrew cache"), why: Words("설치하고 남은 내려받은 파일", "Downloads left after installing"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: ["Library/Caches/Homebrew"], close: [], pinned: true),
        CacheRule(id: "typescript", title: Words("TypeScript 캐시", "TypeScript cache"), why: Words("편집기가 받은 타입 정의", "Type definitions your editor downloaded"), after: Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
                  paths: ["Library/Caches/typescript"], close: [], pinned: true),
    ]
}
