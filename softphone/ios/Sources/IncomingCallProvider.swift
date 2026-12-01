import AVFoundation
import CallKit
import Foundation

@MainActor
final class IncomingCallProvider: NSObject, CXProviderDelegate {
    private let provider: CXProvider
    private let controller = CXCallController()
    private let answer: () -> Bool
    private let end: () -> Bool
    private let audioSessionChanged: (Bool) -> Void
    private var callID: UUID?

    init(answer: @escaping () -> Bool, end: @escaping () -> Bool,
         audioSessionChanged: @escaping (Bool) -> Void) {
        let configuration = CXProviderConfiguration()
        configuration.supportsVideo = false
        configuration.supportedHandleTypes = [.generic, .phoneNumber]
        configuration.maximumCallGroups = 1
        configuration.maximumCallsPerCallGroup = 1
        provider = CXProvider(configuration: configuration)
        self.answer = answer
        self.end = end
        self.audioSessionChanged = audioSessionChanged
        super.init()
        provider.setDelegate(self, queue: .main)
    }

    func report(name: String, number: String) {
        guard callID == nil else { return }
        let id = UUID()
        callID = id
        let update = CXCallUpdate()
        update.remoteHandle = CXHandle(type: .generic, value: number.isEmpty ? name : number)
        update.localizedCallerName = name
        update.supportsGrouping = false
        update.supportsUngrouping = false
        provider.reportNewIncomingCall(with: id, update: update) { [weak self] error in
            if error != nil {
                Task { @MainActor in
                    if self?.callID == id { self?.callID = nil }
                }
            }
        }
    }

    func requestAnswer() -> Bool {
        guard let id = callID else { return false }
        controller.request(CXTransaction(action: CXAnswerCallAction(call: id))) { [weak self] error in
            if error != nil {
                Task { @MainActor in
                    guard self?.callID == id else { return }
                    if self?.answer() == true { self?.callID = nil }
                }
            }
        }
        return true
    }

    func remoteEnded() {
        guard let id = callID else { return }
        callID = nil
        provider.reportCall(with: id, endedAt: nil, reason: .remoteEnded)
    }

    nonisolated func providerDidReset(_ provider: CXProvider) {
        Task { @MainActor in
            self.callID = nil
            _ = self.end()
            self.audioSessionChanged(false)
        }
    }

    nonisolated func provider(_ provider: CXProvider, didActivate audioSession: AVAudioSession) {
        Task { @MainActor in self.audioSessionChanged(true) }
    }

    nonisolated func provider(_ provider: CXProvider, didDeactivate audioSession: AVAudioSession) {
        Task { @MainActor in self.audioSessionChanged(false) }
    }

    nonisolated func provider(_ provider: CXProvider, perform action: CXAnswerCallAction) {
        Task { @MainActor in
            if self.callID == action.callUUID && self.answer() { action.fulfill() }
            else { action.fail() }
        }
    }

    nonisolated func provider(_ provider: CXProvider, perform action: CXEndCallAction) {
        Task { @MainActor in
            if self.callID == action.callUUID && self.end() {
                self.callID = nil
                action.fulfill()
            } else { action.fail() }
        }
    }
}
