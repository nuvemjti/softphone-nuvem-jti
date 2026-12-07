import AVFoundation
import CallKit
import Foundation

@MainActor
final class IncomingCallProvider: NSObject, CXProviderDelegate {
    private let provider: CXProvider
    private let controller = CXCallController()
    private let answer: (Bool) -> Bool
    private let start: (String) -> Bool
    private let end: () -> Bool
    private let audioSessionChanged: (Bool) -> Void
    private var callID: UUID?
    private var outgoing = false
    private var outgoingConnected = false

    init(answer: @escaping (Bool) -> Bool, start: @escaping (String) -> Bool, end: @escaping () -> Bool,
         audioSessionChanged: @escaping (Bool) -> Void) {
        let configuration = CXProviderConfiguration()
        configuration.supportsVideo = false
        configuration.supportedHandleTypes = [.generic, .phoneNumber]
        configuration.maximumCallGroups = 1
        configuration.maximumCallsPerCallGroup = 1
        provider = CXProvider(configuration: configuration)
        self.answer = answer
        self.start = start
        self.end = end
        self.audioSessionChanged = audioSessionChanged
        super.init()
        provider.setDelegate(self, queue: .main)
    }

    func requestStart(number: String, onFailure: @escaping @MainActor () -> Void) -> Bool {
        guard callID == nil else { return false }
        let id = UUID()
        callID = id
        outgoing = true
        let action = CXStartCallAction(call: id, handle: CXHandle(type: .phoneNumber, value: number))
        controller.request(CXTransaction(action: action)) { [weak self] error in
            guard error != nil else { return }
            Task { @MainActor in
                guard let self, self.callID == id else { return }
                self.clearCall()
                onFailure()
            }
        }
        return true
    }

    func connected() {
        guard let id = callID, outgoing, !outgoingConnected else { return }
        outgoingConnected = true
        provider.reportOutgoingCall(with: id, connectedAt: nil)
    }

    private func clearCall() {
        callID = nil
        outgoing = false
        outgoingConnected = false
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
                    if self?.answer(false) == true { self?.clearCall() }
                }
            }
        }
        return true
    }

    func remoteEnded() {
        guard let id = callID else { return }
        clearCall()
        provider.reportCall(with: id, endedAt: nil, reason: .remoteEnded)
    }

    nonisolated func providerDidReset(_ provider: CXProvider) {
        Task { @MainActor in
            self.clearCall()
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

    nonisolated func provider(_ provider: CXProvider, perform action: CXStartCallAction) {
        Task { @MainActor in
            guard self.callID == action.callUUID, self.outgoing else { action.fail(); return }
            if self.start(action.handle.value) {
                self.provider.reportOutgoingCall(with: action.callUUID, startedConnectingAt: nil)
                action.fulfill()
            } else {
                self.clearCall()
                action.fail()
            }
        }
    }

    nonisolated func provider(_ provider: CXProvider, perform action: CXAnswerCallAction) {
        Task { @MainActor in
            if self.callID == action.callUUID && self.answer(true) { action.fulfill() }
            else { action.fail() }
        }
    }

    nonisolated func provider(_ provider: CXProvider, perform action: CXEndCallAction) {
        Task { @MainActor in
            if self.callID == action.callUUID && self.end() {
                self.clearCall()
                action.fulfill()
            } else { action.fail() }
        }
    }
}
