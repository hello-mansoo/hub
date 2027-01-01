// Made by scripts/shared.py from shared/*.json. Change it there.
using System.Reflection;
[assembly: AssemblyTitle("WinCrew")]
[assembly: AssemblyProduct("WinCrew")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Crew;

public static class Shared
{
    public const string Name = "WinCrew";
    public const string Version = "1.0.0";
    public const string Page = "https://github.com/hello-mansoo/maccrew";
    public const string Contact = "contact@teddy-kim.com";
    /// <summary>The public half of the key that releases are signed with</summary>
    public const string UpdateKey = "o4VRbaIcDUCTazZ3/wUguiI2S8vY56vLxs4008mFLpOw1QMac5oxFUsSB89DLHHx5U3L7SE1/R83e0XqLH6znWjUusWAX+UlsoTmGBU2OBJsiI+yhVY0d/jVFWfjsg1jnkxJYT5RnokCqkGIrmB5WXe4Zp4AvfMAjicpQtOYX8fzB+Uk7t2ykTU8/G9Zl+BUBdj0XUl++4rviCF+lNhOusuLbbry6qyZofdsh1xt+7nY0e9VSAu5mOY+JVPloyRXnVKwo00O4EWDLMNKmClE9HHxOvB/2RlAiAFShAaKzgu5OGAXNU8BBtQdD8GjUe0rsg14w0j4B6b/06+5MW7YFBOZNZctypzX2+yTFh9W/ZLYlzYedKTb7wzmIgKdNa7bQyrUVggt2WDD201Jbgk/hQlVtLZQ6mhTCtm5ZIzNpA/2fdZJfRhuDLAG4g7H7bu461O+bXNoZTZrtDyVVjeVTJD89K9CWm4G2nFlJiGBCt/XIkLiQpT7+akuJbKGoEVH";

    /// <summary>Light, dark</summary>
    public static readonly (string Name, uint Light, uint Dark)[] Colours =
    {
        ("bg", 0xf6f8fb, 0x0f1217),
        ("surface", 0xffffff, 0x161a21),
        ("soft", 0xf1f5f9, 0x1e242d),
        ("text", 0x111827, 0xe8ecf2),
        ("muted", 0x5f6b7a, 0x9ba7b6),
        ("border", 0xdbe3ee, 0x2a323d),
        ("borderStrong", 0xb8c6d8, 0x465263),
        ("dots", 0xd5dfec, 0x262e39),
        ("accent", 0x3182f6, 0x5b9dff),
        ("accentSoft", 0xe9f0ff, 0x1b2b47),
        ("accentText", 0x1d5fd1, 0x8dbbff),
        ("onAccent", 0xffffff, 0x0f1217),
        ("red", 0xc81e3a, 0xff8c9c),
        ("orange", 0xb45309, 0xf5ab62),
        ("green", 0x0f766e, 0x5fcfbf),
        ("thumb", 0xffffff, 0xe8ecf2),
        ("tintOrange", 0xfff1e3, 0x33241a),
        ("tintGreen", 0xe7f7ef, 0x16302a),
    };

    public static readonly CacheRule[] Caches =
    {
        new CacheRule("chrome", new Words("Chrome 캐시", "Chrome cache"), new Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), new Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
            new string[] { "AppData/Local/Google/Chrome/User Data/*/Cache", "AppData/Local/Google/Chrome/User Data/*/Code Cache", "AppData/Local/Google/Chrome/User Data/*/GPUCache" }, new string[] { "chrome.exe" }, false),
        new CacheRule("edge", new Words("Microsoft Edge 캐시", "Microsoft Edge cache"), new Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), new Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
            new string[] { "AppData/Local/Microsoft/Edge/User Data/*/Cache", "AppData/Local/Microsoft/Edge/User Data/*/Code Cache", "AppData/Local/Microsoft/Edge/User Data/*/GPUCache" }, new string[] { "msedge.exe" }, false),
        new CacheRule("whale", new Words("네이버 웨일 캐시", "Naver Whale cache"), new Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), new Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
            new string[] { "AppData/Local/Naver/Naver Whale/User Data/*/Cache", "AppData/Local/Naver/Naver Whale/User Data/*/Code Cache", "AppData/Local/Naver/Naver Whale/User Data/*/GPUCache" }, new string[] { "whale.exe" }, false),
        new CacheRule("firefox", new Words("Firefox 캐시", "Firefox cache"), new Words("웹 페이지를 빨리 열려고 쌓아 둔 사본", "Copies of pages, kept to open them faster"), new Words("로그인과 방문 기록은 그대로입니다. 처음 한 번만 조금 느립니다", "Sign-ins and history stay. Pages open a little slower once"),
            new string[] { "AppData/Local/Mozilla/Firefox/Profiles/*/cache2" }, new string[] { "firefox.exe" }, false),
        new CacheRule("editors", new Words("JetBrains·Android Studio 캐시", "JetBrains and Android Studio caches"), new Words("프로젝트 색인. 코드 수정 이력(LocalHistory)은 남깁니다", "Project indexes. Your edit history (LocalHistory) stays"), new Words("다음에 열 때 색인을 다시 만듭니다", "Indexed again the next time you open a project"),
            new string[] { "AppData/Local/JetBrains/*/caches", "AppData/Local/JetBrains/*/index", "AppData/Local/JetBrains/*/log", "AppData/Local/Google/AndroidStudio*/caches", "AppData/Local/Google/AndroidStudio*/index" }, new string[] { "idea64.exe", "webstorm64.exe", "pycharm64.exe", "datagrip64.exe", "rider64.exe", "clion64.exe", "goland64.exe", "phpstorm64.exe", "studio64.exe" }, false),
        new CacheRule("gradle", new Words("Gradle 캐시", "Gradle cache"), new Words("안드로이드·자바 빌드가 내려받은 파일", "Files an Android or Java build downloaded"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { ".gradle/caches", ".gradle/wrapper", ".gradle/daemon" }, new string[] {  }, false),
        new CacheRule("nuget", new Words("NuGet 캐시", "NuGet cache"), new Words("Visual Studio와 .NET 빌드가 내려받은 파일", "Files a Visual Studio or .NET build downloaded"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { ".nuget/packages", "AppData/Local/NuGet/v3-cache" }, new string[] { "devenv.exe" }, false),
        new CacheRule("packages", new Words("pnpm·yarn·node-gyp 캐시", "pnpm, yarn and node-gyp caches"), new Words("설치할 때 내려받은 사본", "Copies of downloaded packages"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { "AppData/Local/pnpm-cache", "AppData/Local/Yarn/Cache", "AppData/Local/Yarn/Berry/cache", "AppData/Local/node-gyp/Cache" }, new string[] {  }, false),
        new CacheRule("dumps", new Words("앱 오류 기록", "Crash dumps"), new Words("앱이 멈췄을 때 윈도우가 남긴 메모리 사본", "Copies of memory Windows kept when an app crashed"), new Words("보내 달라는 곳이 없으면 필요 없습니다", "Not needed unless somebody asked for them"),
            new string[] { "AppData/Local/CrashDumps" }, new string[] {  }, false),
        new CacheRule("npm", new Words("npm 캐시", "npm cache"), new Words("설치할 때 내려받은 패키지 사본", "Copies of downloaded packages"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { "AppData/Local/npm-cache/_cacache" }, new string[] {  }, true),
        new CacheRule("pip", new Words("pip 캐시", "pip cache"), new Words("파이썬 패키지 사본", "Copies of Python packages"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { "AppData/Local/pip/cache" }, new string[] {  }, true),
        new CacheRule("typescript", new Words("TypeScript 캐시", "TypeScript cache"), new Words("편집기가 받은 타입 정의", "Type definitions your editor downloaded"), new Words("필요할 때 다시 받습니다", "Downloaded again when needed"),
            new string[] { "AppData/Local/Microsoft/TypeScript" }, new string[] {  }, true),
    };
}
