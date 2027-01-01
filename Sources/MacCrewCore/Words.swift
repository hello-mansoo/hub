import Foundation

/// The same sentence in Korean and English. Both are kept, so a list made earlier follows a change of language.
public struct Words: Codable, Equatable, Hashable {
    public var ko: String
    public var en: String
    public init(_ ko: String, _ en: String) { self.ko = ko; self.en = en }
    /// A name that is the same in both, such as a file name
    public init(_ same: String) { ko = same; en = same }

    public nonisolated(unsafe) static var english = !(Locale.preferredLanguages.first ?? "ko").hasPrefix("ko")
    public var text: String { Words.english ? en : ko }
    static func + (a: Words, b: Words) -> Words { Words(a.ko + b.ko, a.en + b.en) }
    static func + (a: Words, b: String) -> Words { Words(a.ko + b, a.en + b) }
}

/// Short form for a screen: the sentence in the language in use now
public func t(_ ko: String, _ en: String) -> String { Words.english ? en : ko }
