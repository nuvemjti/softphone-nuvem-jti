import Foundation
import linphonesw

struct PhoneMedia: Codable {
    static let protocols = ["", "udp", "tcp", "tls"]
    static let protocolLabels = ["Do perfil do PABX", "UDP", "TCP", "TLS"]
    static let codecLabels = ["Padrão", "G.711 A-law, μ-law", "Opus, G.711 A-law, μ-law"]
    static let dtmfLabels = ["Padrão", "RFC 4733 · RTP", "SIP INFO", "RTP com fallback SIP INFO"]
    var transport = 0
    var port = 5060
    var codec = 0
    var dtmf = 0
    var input = ""
    var output = ""
    var ringing = ""

    private static func key(_ account: SIPProfile) -> String {
        "phone-media-" + Data("\(account.username)@\(account.server):\(account.port)".utf8).base64EncodedString()
    }

    static func load(_ account: SIPProfile) -> PhoneMedia {
        guard let data = UserDefaults.standard.data(forKey: key(account)),
              let value = try? JSONDecoder().decode(Self.self, from: data), value.valid else {
            var defaults = Self()
            defaults.port = account.port
            return defaults
        }
        return value
    }

    func save(_ account: SIPProfile) throws {
        UserDefaults.standard.set(try JSONEncoder().encode(self), forKey: Self.key(account))
    }

    var valid: Bool {
        Self.protocols.indices.contains(transport) && Self.codecLabels.indices.contains(codec)
            && Self.dtmfLabels.indices.contains(dtmf) && (1...65535).contains(port)
    }

    func selectedTransport(_ account: SIPProfile) -> String {
        transport == 0 ? account.transport : Self.protocols[transport]
    }

    func uri(_ account: SIPProfile) -> String {
        "\(account.server):\(transport == 0 ? account.port : port);transport=\(selectedTransport(account))"
    }

    static func supports(_ device: AudioDevice, capture: Bool) -> Bool {
        device.capabilities.rawValue & (capture ? 1 : 2) != 0
    }

    func apply(_ engine: Core, transport: String) throws {
        guard valid else { throw EnrollmentError.invalidProfile }
        if dtmf != 0 {
            engine.useRfc2833ForDtmf = dtmf != 2
            engine.useInfoForDtmf = dtmf != 1
        }
        if codec != 0 || transport == "udp" {
            let priority = codec == 2 ? ["OPUS", "PCMA", "PCMU"] : ["PCMA", "PCMU"]
            func rank(_ value: PayloadType) -> Int { priority.firstIndex(of: value.mimeType.uppercased()) ?? priority.count }
            let supported = engine.audioPayloadTypes
            let sorted = supported.enumerated().sorted {
                let lhs = rank($0.element), rhs = rank($1.element)
                return lhs == rhs ? $0.offset < $1.offset : lhs < rhs
            }.map(\.element)
            guard let first = sorted.first, rank(first) < priority.count else { throw EnrollmentError.unavailable }
            for value in sorted { _ = value.enable(enabled: rank(value) < priority.count) }
            engine.audioPayloadTypes = sorted
        }
        let devices = engine.extendedAudioDevices
        if let capture = devices.first(where: { $0.id == input }) { engine.defaultInputAudioDevice = capture }
        if let playback = devices.first(where: { $0.id == output }) { engine.defaultOutputAudioDevice = playback }
        if !ringing.isEmpty && devices.contains(where: { $0.id == ringing && Self.supports($0, capture: false) }) {
            for device in devices where Self.supports(device, capture: false) {
                device.useForRinging = device.id == ringing
            }
        }
    }
}
