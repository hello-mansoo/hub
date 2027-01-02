// Made by scripts/shared.py from shared/*.json. Change it there.
import CrewKit

public enum Shared {
    public static let version = "1.0.1"
    public static let page = "https://github.com/hello-mansoo/maccrew"
    public static let contact = "contact@teddy-kim.com"
    /// Which app this is, for crewkit
    public static let crew = Crew(name: "MacCrew", id: "com.mansoo.hub", version: version, page: page, contact: contact)

    static let caches: [CacheRule] = [
        CacheRule(id: "chrome", title: Words("Chrome 캐시", "Chrome cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Google/Chrome", "Library/Caches/Google/Chrome-headless"], close: ["com.google.Chrome"], pinned: false),
        CacheRule(id: "edge", title: Words("Microsoft Edge 캐시", "Microsoft Edge cache"), why: Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), after: Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
                  paths: ["Library/Caches/Microsoft Edge"], close: ["com.microsoft.edgemac"], pinned: false),
        CacheRule(id: "editors", title: Words("JetBrains·Android Studio 캐시", "JetBrains and Android Studio caches"), why: Words("프로젝트 색인. 코드 수정 이력과, 그 이력이 기대는 caches 폴더는 남깁니다", "Project indexes. Your edit history stays, and so does the caches folder it depends on"), after: Words("다음에 열 때 색인을 다시 만듭니다", "Indexed again the next time you open a project"),
                  paths: ["Library/Caches/JetBrains/*/index", "Library/Caches/Google/AndroidStudio*/index"], close: ["com.jetbrains.intellij", "com.jetbrains.intellij.ce", "com.jetbrains.datagrip", "com.jetbrains.WebStorm", "com.jetbrains.pycharm", "com.google.android.studio"], pinned: false),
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
