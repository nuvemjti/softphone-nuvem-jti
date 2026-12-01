import Foundation
import Security

enum EnrollmentError: Error {
    case invalidLink, invalidProfile, unavailable, storage
}

struct SIPProfile: Decodable {
    let number: String
    let username: String
    let password: String
    let server: String
    let port: Int
    let transport: String
    let directory_url: URL?
    let directory_token: String?

    func contacts() async throws -> [ContactRow] {
        guard let url = directory_url, let token = directory_token,
              url.scheme == "https", url.user == nil, url.query == "softphone=directory",
              token.range(of: #"^[a-f0-9]{64}$"#, options: .regularExpression) != nil else {
            throw EnrollmentError.invalidProfile
        }
        var request = URLRequest(url: url, timeoutInterval: 15)
        request.setValue(token, forHTTPHeaderField: "X-Softphone-Token")
        let session = URLSession(configuration: .ephemeral, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }
        let (data, response) = try await session.data(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200, data.count <= 1048576 else {
            throw EnrollmentError.unavailable
        }
        return try JSONDecoder().decode([ContactRow].self, from: data)
    }

    func validate() throws {
        guard number.range(of: #"^[0-9]{1,16}$"#, options: .regularExpression) != nil,
              username.range(of: #"^[A-Za-z0-9_.-]{1,64}$"#, options: .regularExpression) != nil,
              server.range(of: #"^[A-Za-z0-9][A-Za-z0-9.-]{0,252}$"#, options: .regularExpression) != nil,
              !password.isEmpty, !password.contains("\0"),
              (1...65535).contains(port), ["udp", "tcp", "tls"].contains(transport) else {
            throw EnrollmentError.invalidProfile
        }
    }
}

struct ContactRow: Codable {
    let number: String
    let name: String
    let type: String
}

struct Activation {
    let endpoint: URL
    let host: String
    private let code: String

    init(_ link: URL) throws {
        guard let input = URLComponents(url: link, resolvingAgainstBaseURL: false),
              input.scheme == "nuvemjti", input.host == "activate",
              let code = input.queryItems?.first(where: { $0.name == "code" })?.value,
              code.range(of: #"^[a-f0-9]{64}$"#, options: .regularExpression) != nil,
              let address = input.queryItems?.first(where: { $0.name == "panel" })?.value,
              var panel = URLComponents(string: address), panel.scheme == "https",
              let host = panel.host, panel.user == nil, panel.password == nil,
              panel.query == nil, panel.fragment == nil,
              panel.percentEncodedPath.range(of: #"^(?:/[a-zA-Z0-9_-]+)*/$"#, options: .regularExpression) != nil else {
            throw EnrollmentError.invalidLink
        }
        panel.queryItems = [URLQueryItem(name: "softphone", value: "redeem")]
        guard let endpoint = panel.url else { throw EnrollmentError.invalidLink }
        self.endpoint = endpoint
        self.host = host
        self.code = code
    }

    func redeem() async throws -> (SIPProfile, Data) {
        var request = URLRequest(url: endpoint, timeoutInterval: 15)
        request.httpMethod = "POST"
        request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        request.httpBody = Data("code=\(code)".utf8)
        let session = URLSession(configuration: .ephemeral, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }
        let (data, response) = try await session.data(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200, data.count <= 16384 else {
            throw EnrollmentError.unavailable
        }
        let profile = try JSONDecoder().decode(SIPProfile.self, from: data)
        try profile.validate()
        if let target = profile.directory_url {
            var panel = URLComponents(url: endpoint, resolvingAgainstBaseURL: false)
            panel?.query = "softphone=directory"
            guard panel?.url == target else { throw EnrollmentError.invalidProfile }
        }
        return (profile, data)
    }
}

private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum AccountKeychain {
    private static let item: [String: Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: "br.com.nuvemjti.softphone",
        kSecAttrAccount as String: "sip"
    ]

    static func save(_ data: Data) throws {
        let updated = SecItemUpdate(item as CFDictionary, [kSecValueData as String: data] as CFDictionary)
        if updated == errSecSuccess { return }
        guard updated == errSecItemNotFound else { throw EnrollmentError.storage }
        var entry = item
        entry[kSecValueData as String] = data
        entry[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        guard SecItemAdd(entry as CFDictionary, nil) == errSecSuccess else { throw EnrollmentError.storage }
    }

    static func load() throws -> SIPProfile? {
        var query = item
        query[kSecReturnData as String] = true
        query[kSecMatchLimit as String] = kSecMatchLimitOne
        var result: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let data = result as? Data else { throw EnrollmentError.storage }
        return try JSONDecoder().decode(SIPProfile.self, from: data)
    }

    static func clear() throws {
        let result = SecItemDelete(item as CFDictionary)
        guard [errSecSuccess, errSecItemNotFound].contains(result) else { throw EnrollmentError.storage }
    }
}
