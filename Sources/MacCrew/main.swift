import AppKit
import MacCrewCore

Tools.through = Bundle.main.executablePath
if CommandLineMode.run(CommandLine.arguments) { exit(0) }
MainActor.assumeIsolated {
    let app = NSApplication.shared, args = CommandLine.arguments
    if let i = args.firstIndex(of: "--film"), i + 1 < args.count {
        Film.run(args[i + 1], dark: args.contains("--dark"), english: !args.contains("--korean"))
        exit(0)
    }
    let delegate = AppDelegate(model: Model(demo: args.contains("--demo") || args.contains("--try")))
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    withExtendedLifetime(delegate) { app.run() }
}
