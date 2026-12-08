import AVFoundation
import SwiftUI
import UIKit
import linphonesw

@main
struct NuvemJTiSoftphoneApp: App {
    var body: some Scene { WindowGroup { PhoneView() } }
}

@MainActor
final class PhoneModel: ObservableObject {
    private var core: Core?
    private var account: Account?
    private var profile: SIPProfile?
    private var started = false
    @Published var status = "Ramal não configurado"
    @Published var number = ""
    @Published var ready = false
    @Published var state = Call.State.Idle
    @Published var muted = false
    @Published var alert = ""
    @Published var transferNumber = ""
    @Published var transferMessage = ""
    @Published var consulting = false
    @Published var canComplete = false
    @Published var canCancel = false
    @Published var speakerGain = 0.0
    @Published var microphoneGain = 0.0
    @Published var contacts: [ContactRow] = []
    @Published private(set) var personalContacts = (try? JSONDecoder().decode([ContactRow].self,
        from: UserDefaults.standard.data(forKey: "personal-contacts") ?? Data())) ?? []
    @Published var callerName = ""
    @Published var callerNumber = ""
    @Published var duration = 0
    @Published var speakerphone = false
    @Published private(set) var audioRoute = ""
    @Published private(set) var cameraOn = false
    @Published private(set) var remoteVideo = false
    @Published private(set) var remoteVideoReady = false
    @Published private(set) var testingMicrophone = false
    @Published private(set) var testingCamera = false
    @Published var media = PhoneMedia()
    @Published var applyingMedia = false
    private var original: Call?
    private var consultation: Call?
    private var cameraCall: Call?
    private var videoProbeCall: Call?
    private var videoProbeAttempts = 0
    private var nextVideoProbe: TimeInterval = 0
    private weak var videoView: UIView?
    private weak var callPreviewView: UIView?
    private weak var cameraTestView: UIView?
    private var speakerTest: AVAudioEngine?
    private var testTimer: Task<Void, Never>?
    private lazy var decodedVideoEvents = CallDelegateStub(onNextVideoFrameDecoded: { [weak self] call in
        guard let self, self.videoProbeCall === call else { return }
        self.remoteVideoReady = true
    })
    private lazy var videoEvents = CoreDelegateStub(onCallStateChanged: { [weak self] engine, incoming, state, _ in
        guard let self, engine === self.core else { return }
        if incoming === self.cameraCall && (state == .End || state == .Released || state == .Error) { self.stopCamera() }
        else if incoming !== self.cameraCall && (state == .IncomingReceived || state == .IncomingEarlyMedia
                || state == .OutgoingInit || state == .Connected) {
            incoming.cameraEnabled = false
        }
        if state == .UpdatedByRemote { self.acceptVideoUpdate(incoming) }
        if state == .StreamsRunning && incoming === self.call {
            self.resetRemoteVideo(self.receivesVideo(incoming) ? incoming : nil)
        }
        if incoming === self.videoProbeCall && (state == .End || state == .Released || state == .Error) {
            self.resetRemoteVideo(nil)
        }
        if state == .IncomingReceived || state == .IncomingEarlyMedia {
            self.presentSystemCall(incoming)
        }
        if (state == .End || state == .Released || state == .Error) && incoming === self.systemCall {
            self.finishSystemCall()
        }
    })
    private var consultationDestination = ""
    private var transferDeadline = Date.distantPast
    private var finishing = false
    private var cancelling = false
    private var transferFailed = false
    private var systemCall: Call?
    private var outgoingSystemCall: Call?
    private var localCallAudio = false
    private var loadingContacts = false
    private var nextContactsRefresh = Date.distantPast
    private lazy var systemCalls = IncomingCallProvider(
        answer: { [weak self] in self?.answerSIP(systemAudio: $0) ?? false },
        start: { [weak self] number in self?.startCall(number, systemAudio: true) ?? false },
        end: { [weak self] in self?.endSIP(self?.systemCall) ?? false },
        audioSessionChanged: { [weak self] active in self?.core?.activateAudioSession(activated: active) })

    var canAnswer: Bool { state == .IncomingReceived || state == .IncomingEarlyMedia }
    var callVisible: Bool { state != .Idle || consulting }

    private var call: Call? { core?.currentCall ?? core?.calls.first }

    func start() {
        guard !started else { return }
        started = true
        #if targetEnvironment(simulator)
        if ProcessInfo.processInfo.environment["SOFTPHONE_CAPTURE_SCREENSHOT"] == "1" { return }
        #endif
        do { if let saved = try AccountKeychain.load() { try connect(saved) } }
        catch { alert = "Não foi possível carregar o ramal." }
    }

    func connect(_ profile: SIPProfile, options: PhoneMedia? = nil) throws {
        try profile.validate()
        let configured = options ?? PhoneMedia.load(profile)
        guard configured.valid else { throw EnrollmentError.invalidProfile }
        let factory = Factory.Instance
        let engine = try factory.createCore(configPath: nil, factoryConfigPath: nil, systemContext: nil)
        if profile.server.lowercased() == "new-pabx.nuvemjti.com.br" {
            let nat = try engine.createNatPolicy()
            nat.iceEnabled = true
            engine.natPolicy = nat
        }
        let params = try engine.createAccountParams()
        let identity = try factory.createAddress(addr: "sip:\(profile.username)@\(profile.server)")
        let proxy = try factory.createAddress(addr: "sip:" + configured.uri(profile))
        try params.setIdentityaddress(newValue: identity)
        try params.setServeraddress(newValue: proxy)
        params.registerEnabled = true
        let credentials = try factory.createAuthInfo(username: profile.username, userid: nil, passwd: profile.password,
            ha1: nil, realm: nil, domain: profile.server)
        engine.addAuthInfo(info: credentials)
        let nextAccount = try engine.createAccount(params: params)
        try engine.addAccount(account: nextAccount)
        engine.defaultAccount = nextAccount
        stopMediaTests()
        core?.stop()
        try engine.start()
        try configured.apply(engine, transport: configured.selectedTransport(profile))
        engine.videoCaptureEnabled = true
        engine.videoDisplayEnabled = true
        engine.videoPreviewEnabled = false
        engine.selfViewEnabled = false
        engine.usePreviewWindow(yesno: true)
        if let cameraOff = Bundle.main.path(forResource: "camera-off", ofType: "jpg", inDirectory: "assets") {
            try? engine.setStaticpicture(newValue: cameraOff)
        }
        let videoPolicy = try factory.createVideoActivationPolicy()
        videoPolicy.automaticallyInitiate = false
        videoPolicy.automaticallyAccept = true
        videoPolicy.automaticallyAcceptDirection = engine.natPolicy?.iceEnabled == true ? .RecvOnly : .SendRecv
        engine.videoActivationPolicy = videoPolicy
        engine.addDelegate(delegate: videoEvents)
        core = engine
        account = nextAccount
        self.profile = profile
        media = configured
        muted = false
        contacts = []
        setGains()
        refresh()
    }

    func activate(_ activation: Activation) async {
        guard call == nil, !applyingMedia else { alert = "Aguarde o ramal ficar livre para trocar de conta."; return }
        do {
            let (profile, data) = try await activation.redeem()
            try connect(profile)
            try AccountKeychain.save(data)
        } catch { alert = "Confira o acesso ao painel e gere outro código para ativar o ramal." }
    }

    func remove() {
        guard call == nil else { alert = "Conclua a chamada antes de remover o ramal."; return }
        do {
            try AccountKeychain.clear()
            core?.stop()
            core = nil
            account = nil
            profile = nil
            contacts = []
            refresh()
        } catch { alert = "Não foi possível remover a conta." }
    }

    func refresh() {
        updateConsultation()
        let current = call
        state = live(current) ? current?.state ?? .Idle : .Idle
        refreshAudioRoute()
        if let outgoingSystemCall {
            if !live(outgoingSystemCall), !consulting {
                self.outgoingSystemCall = nil
                systemCalls.remoteEnded()
            } else if outgoingSystemCall.state == .Connected || outgoingSystemCall.state == .StreamsRunning {
                systemCalls.connected()
            }
        }
        if state == .Idle && localCallAudio {
            localCallAudio = false
            try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
        }
        if state != .Idle { stopMediaTests() }
        ready = account?.state == .Ok && !applyingMedia
        let receiving = state != .Idle && !canAnswer && receivesVideo(current)
        if remoteVideo != receiving { remoteVideo = receiving }
        if let current, receiving && state == .StreamsRunning && videoView?.window != nil {
            recoverRemoteVideo(current)
        }
        callerNumber = current?.remoteAddress?.username ?? ""
        let name = current?.remoteAddress?.displayName ?? ""
        callerName = name.isEmpty ? (callerNumber.isEmpty ? "Número desconhecido" : callerNumber) : name
        duration = max(0, Int(current?.duration ?? 0))
        if canAnswer, let current {
            presentSystemCall(current)
        } else if state == .Idle && systemCall != nil {
            finishSystemCall()
        }
        switch state {
        case .IncomingReceived, .IncomingEarlyMedia:
            status = "Chamada de " + (current?.remoteAddress?.username ?? "número desconhecido")
        case .Connected, .StreamsRunning: status = "Em chamada com " + (current?.remoteAddress?.username ?? "ramal")
        case .Paused: status = "Em espera"
        case .Idle:
            status = profile.map { "Ramal \($0.number) · " + (ready ? "Disponível" : account?.state == .Failed ? "Falha no registro" : "Registrando") }
                ?? "Ramal não configurado"
        default: status = "Conectando chamada"
        }
    }

    private func presentSystemCall(_ incoming: Call) {
        guard systemCall == nil else { return }
        systemCall = incoming
        let number = incoming.remoteAddress?.username ?? ""
        let name = incoming.remoteAddress?.displayName ?? ""
        systemCalls.report(name: name.isEmpty ? (number.isEmpty ? "Número desconhecido" : number) : name, number: number)
    }

    private func finishSystemCall() {
        systemCall = nil
        systemCalls.remoteEnded()
        speakerphone = false
    }

    private func receivesVideo(_ current: Call?) -> Bool {
        guard let params = current?.currentParams, params.videoEnabled else { return false }
        return params.videoDirection == .RecvOnly || params.videoDirection == .SendRecv
    }

    private func destination(_ value: String) throws -> String {
        guard let profile, value.range(of: #"^\+?[0-9*#]{1,32}$"#, options: .regularExpression) != nil else {
            throw EnrollmentError.invalidProfile
        }
        return "sip:\(value.replacingOccurrences(of: "#", with: "%23"))@" + media.uri(profile)
    }

    private func audio() throws {
        core?.callkitEnabled = false
        let session = AVAudioSession.sharedInstance()
        try session.setCategory(.playAndRecord, mode: .voiceChat, options: [.allowBluetoothHFP])
        try session.setActive(true)
    }

    private func configureCallKitAudio(_ core: Core) {
        core.callkitEnabled = true
        core.configureAudioSession()
        let session = AVAudioSession.sharedInstance()
        try? session.setCategory(.playAndRecord, mode: .voiceChat,
            options: session.categoryOptions.union(.allowBluetoothHFP))
    }

    func dial() {
        guard ready, call == nil else { return }
        let dialed = number
        guard (try? destination(dialed)) != nil else { alert = "Confira o número de destino."; return }
        _ = systemCalls.requestStart(number: dialed) { [weak self] in
            _ = self?.startCall(dialed, systemAudio: false)
        }
    }

    private func startCall(_ number: String, systemAudio: Bool) -> Bool {
        guard let core, call == nil else { return false }
        stopMediaTests()
        do {
            if systemAudio {
                configureCallKitAudio(core)
            } else {
                try audio()
                localCallAudio = true
            }
            guard let outgoing = core.invite(url: try destination(number)) else { throw EnrollmentError.invalidProfile }
            if systemAudio { outgoingSystemCall = outgoing }
            return true
        } catch {
            if localCallAudio {
                localCallAudio = false
                try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
            }
            alert = "Confira o número e as permissões de áudio."
            return false
        }
    }
    func answer() {
        if !systemCalls.requestAnswer() && !answerSIP(systemAudio: false) {
            alert = "Não foi possível atender a chamada."
        }
    }
    private func answerSIP(systemAudio: Bool) -> Bool {
        let incoming = systemAudio ? systemCall : call
        guard let call = incoming, call.state == .IncomingReceived || call.state == .IncomingEarlyMedia,
              let core else { return false }
        do {
            if systemAudio {
                configureCallKitAudio(core)
            } else { try audio(); localCallAudio = true }
            try call.accept()
            return true
        } catch { return false }
    }
    func hangup() {
        if endSIP() { systemCalls.remoteEnded() }
        else { alert = "Não foi possível desligar." }
    }

    func setVideoView(_ view: UIView?, replacing oldView: UIView? = nil) {
        if let oldView, videoView !== oldView { return }
        if videoView === view { return }
        videoView = view
        core?.nativeVideoWindow = view
        if view != nil, let current = call, receivesVideo(current) { resetRemoteVideo(current) }
    }

    func setCallPreviewView(_ view: UIView?, replacing oldView: UIView? = nil) {
        if let oldView, callPreviewView !== oldView { return }
        if callPreviewView === view { return }
        guard view == nil || call != nil else { return }
        callPreviewView = view
        core?.nativePreviewWindow = view
    }

    private func resetRemoteVideo(_ call: Call?) {
        if videoProbeCall !== call {
            videoProbeCall?.removeDelegate(delegate: decodedVideoEvents)
            call?.addDelegate(delegate: decodedVideoEvents)
            videoProbeCall = call
        }
        if remoteVideoReady { remoteVideoReady = false }
        videoProbeAttempts = 0
        nextVideoProbe = 0
    }

    private func recoverRemoteVideo(_ call: Call) {
        if videoProbeCall !== call { resetRemoteVideo(call) }
        let now = ProcessInfo.processInfo.systemUptime
        guard !remoteVideoReady, videoProbeAttempts < 4, now >= nextVideoProbe else { return }
        videoProbeAttempts += 1
        nextVideoProbe = now + (videoProbeAttempts < 3 ? 0.65 : 1.5)
        call.requestNotifyNextVideoFrameDecoded()
        call.sendVfuRequest()
    }

    func stopCamera() {
        guard let activeCamera = cameraCall else { return }
        cameraCall = nil
        activeCamera.cameraEnabled = false
        cameraOn = false
    }

    private func acceptVideoUpdate(_ call: Call) {
        guard let core, call.remoteParams?.videoEnabled == true, let answer = try? core.createCallParams(call: call) else { return }
        let sending = cameraCall === call
        call.cameraEnabled = sending
        answer.videoEnabled = true
        answer.videoDirection = sending || core.natPolicy?.iceEnabled != true ? .SendRecv : .RecvOnly
        try? call.acceptUpdate(params: answer)
    }

    private func chooseCamera(_ core: Core) -> Bool {
        let cameras = core.videoDevicesList.filter { name in
            let normalized = name.lowercased().replacingOccurrences(of: " ", with: "")
            return !normalized.contains("staticimage") && !normalized.contains("staticpicture") && !normalized.isEmpty
        }
        for camera in cameras.sorted(by: { first, second in
            first.localizedCaseInsensitiveContains("front") && !second.localizedCaseInsensitiveContains("front")
        }) {
            do { try core.setVideodevice(newValue: camera); return true } catch { continue }
        }
        return false
    }

    func toggleCamera() async {
        guard let core, let call, call.state == .StreamsRunning, !consulting else { return }
        let enable = cameraCall !== call
        if enable {
            let granted = await AVCaptureDevice.requestAccess(for: .video)
            guard granted else { alert = "Autorize a câmera para enviar vídeo. A chamada continua por voz."; return }
            guard self.call === call, call.state == .StreamsRunning, !consulting,
                  UIApplication.shared.applicationState == .active else { return }
            guard chooseCamera(core) else { alert = "Nenhuma câmera disponível. A chamada continua por voz."; return }
        }
        do {
            let params = try core.createCallParams(call: call)
            stopMediaTests()
            stopCamera()
            if enable {
                cameraCall = call
                call.cameraEnabled = true
                cameraOn = true
            }
            params.videoEnabled = enable || remoteVideo
            params.videoDirection = enable || core.natPolicy?.iceEnabled != true ? .SendRecv : .RecvOnly
            try call.update(params: params)
        } catch {
            stopCamera()
            alert = "Não foi possível mudar o vídeo. A chamada continua por voz."
        }
    }

    func testPlayback() {
        guard canConfigureMedia else { return }
        stopMediaTests()
        let engine = AVAudioEngine()
        let player = AVAudioPlayerNode()
        let count: AVAudioFrameCount = 16000
        guard let format = AVAudioFormat(standardFormatWithSampleRate: 32000, channels: 1),
              let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: count),
              let samples = buffer.floatChannelData?[0] else { return }
        buffer.frameLength = count
        for i in 0..<Int(count) {
            let fade = min(1.0, Double(min(i, Int(count) - 1 - i)) / 400)
            samples[i] = Float(0.18 * fade * sin(2 * Double.pi * 520 * Double(i) / 32000))
        }
        do {
            try audio()
            engine.attach(player)
            engine.connect(player, to: engine.mainMixerNode, format: format)
            player.scheduleBuffer(buffer)
            try engine.start()
            speakerTest = engine
            player.play()
            limitMediaTest(seconds: 1)
        } catch {
            try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
            alert = "Não foi possível reproduzir o som de teste."
        }
    }

    func toggleMicrophoneTest() async {
        if testingMicrophone { stopMediaTests(); return }
        guard canConfigureMedia, let core else { return }
        guard await AVAudioApplication.requestRecordPermission(), canConfigureMedia else {
            alert = "Autorize o microfone para fazer o teste."
            return
        }
        stopMediaTests()
        do {
            try audio()
            try core.startEchoTester(rate: 16000)
            testingMicrophone = true
            limitMediaTest(seconds: 20)
        } catch {
            try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
            alert = "Não foi possível iniciar o teste do microfone."
        }
    }

    func requestCameraTest() async {
        guard canConfigureMedia, let core else { return }
        guard await AVCaptureDevice.requestAccess(for: .video), canConfigureMedia else {
            alert = "Autorize a câmera para fazer o teste."
            return
        }
        guard chooseCamera(core) else { alert = "Nenhuma câmera disponível para teste."; return }
        stopMediaTests()
        testingCamera = true
        limitMediaTest(seconds: 20)
    }

    func setCameraTestView(_ view: UIView?, replacing oldView: UIView? = nil) {
        if let oldView, cameraTestView !== oldView { return }
        cameraTestView = view
        core?.nativePreviewWindow = view
        core?.videoPreviewEnabled = view != nil
    }

    func stopMediaTests() {
        testTimer?.cancel()
        testTimer = nil
        if testingCamera {
            setCameraTestView(nil)
            testingCamera = false
        }
        let usedAudio = testingMicrophone || speakerTest != nil
        if testingMicrophone { try? core?.stopEchoTester(); testingMicrophone = false }
        speakerTest?.stop()
        speakerTest = nil
        if usedAudio && call == nil {
            try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
        }
    }

    private func limitMediaTest(seconds: UInt64) {
        testTimer = Task { [weak self] in
            do { try await Task.sleep(nanoseconds: seconds * 1_000_000_000) }
            catch { return }
            self?.stopMediaTests()
        }
    }
    private func endSIP(_ target: Call? = nil) -> Bool {
        guard let call = target ?? call else { return false }
        do { try call.terminate(); return true }
        catch { return false }
    }
    func toggleSpeaker() {
        do {
            try AVAudioSession.sharedInstance().overrideOutputAudioPort(speakerphone ? .none : .speaker)
            refreshAudioRoute()
        } catch { alert = "Não foi possível trocar a saída de áudio." }
    }

    var callAudioInputs: [AVAudioSessionPortDescription] {
        AVAudioSession.sharedInstance().availableInputs ?? []
    }

    func setCallAudioInput(_ input: AVAudioSessionPortDescription?) {
        let session = AVAudioSession.sharedInstance()
        do {
            try session.overrideOutputAudioPort(.none)
            try session.setPreferredInput(input)
            refreshAudioRoute()
        } catch { alert = "Não foi possível trocar a saída de áudio." }
    }

    private func refreshAudioRoute() {
        let output = state == .Idle ? nil : AVAudioSession.sharedInstance().currentRoute.outputs.first
        let name = output?.portName ?? ""
        if name != audioRoute { audioRoute = name }
        let speaker = output?.portType == .builtInSpeaker
        if speaker != speakerphone { speakerphone = speaker }
    }
    func hold() {
        do {
            if state == .Paused { try call?.resume() } else { try call?.pause() }
        } catch { alert = "Não foi possível alterar a espera." }
    }
    func toggleMute() { muted.toggle(); core?.micEnabled = !muted }
    func key(_ value: String) {
        if state == .StreamsRunning, let digit = value.utf8.first {
            try? call?.sendDtmf(dtmf: CChar(digit))
        } else if number.count < 32 { number += value }
    }
    func transfer() {
        do {
            let address = try Factory.Instance.createAddress(addr: destination(transferNumber))
            try call?.transferTo(referTo: address)
        } catch { alert = "Confira o destino da transferência." }
    }

    func setGains() {
        core?.playbackGainDb = Float(speakerGain)
        core?.micGainDb = Float(microphoneGain)
    }

    var canConfigureMedia: Bool { profile != nil && !applyingMedia && call == nil && !consulting }

    func mediaDevices(capture: Bool) -> [AudioDevice] {
        (core?.extendedAudioDevices ?? []).filter { PhoneMedia.supports($0, capture: capture) }
    }

    func applyMedia(_ next: PhoneMedia) async {
        guard let profile, canConfigureMedia, next.valid else {
            alert = "Confira a porta SIP e aguarde o ramal ficar livre."
            return
        }
        let previous = media
        applyingMedia = true
        defer { applyingMedia = false; refresh() }
        do {
            try connect(profile, options: next)
            for _ in 0..<50 {
                if account?.state == .Ok { try next.save(profile); return }
                if account?.state == .Failed { break }
                try await Task.sleep(for: .milliseconds(250))
            }
            throw EnrollmentError.unavailable
        } catch {
            do {
                try connect(profile, options: previous)
                alert = "Registro SIP indisponível. Opções anteriores restauradas."
            } catch { alert = "Registro indisponível. Reative o ramal para recuperar a configuração." }
        }
    }

    func loadContacts(force: Bool = false) async {
        guard !loadingContacts, force || Date() >= nextContactsRefresh,
              let profile, let token = profile.directory_token else { return }
        loadingContacts = true
        nextContactsRefresh = Date().addingTimeInterval(60)
        defer { loadingContacts = false }
        do {
            let rows = try await profile.contacts()
            if self.profile?.directory_token == token { contacts = rows }
        } catch { if force { alert = "Não foi possível atualizar os contatos do PABX." } }
    }

    func savePersonal(name: String, number: String, replacing previous: String?) -> Bool {
        let label = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let digits = number.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !label.isEmpty, label.count <= 100,
              digits.range(of: #"^\+?[0-9*#]{1,32}$"#, options: .regularExpression) != nil else { return false }
        personalContacts.removeAll { $0.number == digits || $0.number == previous }
        personalContacts.append(ContactRow(number: digits, name: label, type: "Pessoal"))
        persistPersonalContacts()
        return true
    }

    func removePersonal(number: String) {
        personalContacts.removeAll { $0.number == number }
        persistPersonalContacts()
    }

    private func persistPersonalContacts() {
        UserDefaults.standard.set(try? JSONEncoder().encode(personalContacts), forKey: "personal-contacts")
    }

    var history: [ContactRow] {
        guard let profile else { return [] }
        return (core?.callLogs ?? []).compactMap { log in
            guard log.localAddress?.username == profile.username,
                  log.localAddress?.domain?.lowercased() == profile.server.lowercased(),
                  let number = log.remoteAddress?.username else { return nil }
            let date = Date(timeIntervalSince1970: TimeInterval(log.startDate))
            return ContactRow(number: number, name: date.formatted(date: .numeric, time: .shortened),
                              type: log.dir == .Outgoing ? "Saída" : log.duration > 0 ? "Recebida" : "Não atendida")
        }
    }

    private func live(_ call: Call?) -> Bool {
        guard let state = call?.state else { return false }
        return state != .End && state != .Error && state != .Released
    }

    func consult() {
        guard !consulting, let call, call.state == .StreamsRunning else { return }
        do {
            consultationDestination = try destination(transferNumber)
            try call.pause()
            original = call
            consulting = true
            canCancel = true
            transferDeadline = Date().addingTimeInterval(12)
            transferMessage = "Colocando a chamada original em espera…"
        } catch { alert = "Não foi possível iniciar a consulta." }
    }

    func completeConsultation() {
        guard canComplete, let original, let consultation else { return }
        do {
            try original.transferToAnother(dest: consultation)
            finishing = true
            canComplete = false
            canCancel = false
            transferDeadline = Date().addingTimeInterval(25)
            transferMessage = "Aguardando confirmação da transferência…"
        } catch { alert = "O motor SIP recusou o pedido de transferência." }
    }

    func cancelConsultation() {
        guard canCancel else { return }
        if live(consultation) { try? consultation?.terminate() }
        cancelling = true
        canCancel = false
        canComplete = false
    }

    private func updateConsultation() {
        guard let original else { return }
        let expired = Date() > transferDeadline
        if finishing {
            if original.transferState == .Connected || original.transferState == .StreamsRunning {
                resetConsultation("Transferência concluída.")
            } else if original.transferState == .Error || expired {
                finishing = false
                transferFailed = true
                canCancel = true
                transferMessage = "Transferência sem confirmação. Você pode cancelar a consulta."
            }
        } else if !live(original) {
            if live(consultation) { try? consultation?.terminate() }
            resetConsultation("A chamada original encerrou.")
        } else if cancelling || (consultation != nil && !live(consultation)) || (consultation == nil && expired) {
            if original.state == .Pausing { cancelling = true; return }
            do {
                if original.state == .Paused { try original.resume() }
                resetConsultation("Consulta encerrada.")
            } catch { resetConsultation("A chamada segue em espera. Use Retomar.") }
        } else if consultation == nil && original.state == .Paused {
            consultation = core?.invite(url: consultationDestination)
            if consultation == nil { cancelling = true }
            else { transferMessage = "Chamando o destino da consulta…" }
        } else {
            canComplete = !transferFailed && original.state == .Paused && consultation?.state == .StreamsRunning
            if canComplete && transferMessage.hasPrefix("Chamando") { transferMessage = "Consulta atendida. Conclua ou cancele." }
        }
    }

    private func resetConsultation(_ message: String) {
        original = nil
        consultation = nil
        consulting = false
        canCancel = false
        canComplete = false
        finishing = false
        cancelling = false
        transferFailed = false
        transferMessage = message
    }
}

struct PhoneView: View {
    @Environment(\.scenePhase) private var scenePhase
    @StateObject private var phone = PhoneModel()
    @State private var pending: Activation?
    @State private var confirm = false
    @State private var remove = false
    @State private var list = ""
    @State private var showList = false
    @State private var search = ""
    @AppStorage("softphone-dark-theme") private var dark = false
    @State private var showMedia = false
    private let keys = Array("123456789*0#").map(String.init)
    private let timer = Timer.publish(every: 0.2, on: .main, in: .common).autoconnect()

    var body: some View {
        ScrollView {
            if phone.callVisible {
                callScreen
            } else {
                idleScreen
            }
        }
        .background(phone.callVisible ? Color(red: 0.14, green: 0.09, blue: 0.22) : Color(uiColor: .systemGroupedBackground))
        .tint(Color(red: 0.54, green: 0.09, blue: 0.70))
            .preferredColorScheme(dark ? .dark : .light)
            .onAppear(perform: phone.start)
            .onChange(of: scenePhase) { _, phase in
                if phase == .background { phone.stopCamera(); phone.stopMediaTests() }
            }
            .onReceive(timer) { _ in
                phone.refresh()
                if !phone.callVisible { callPanel = "" }
            }
            .onChange(of: phone.speakerGain) { _, _ in phone.setGains() }
            .onChange(of: phone.microphoneGain) { _, _ in phone.setGains() }
            .sheet(isPresented: $showMedia) {
                MediaForm(phone: phone, draft: phone.media)
            }
            .sheet(isPresented: $showList) {
                let rows = (list == "Contatos" ? phone.contacts + phone.personalContacts : phone.history).filter {
                    search.isEmpty || $0.name.localizedCaseInsensitiveContains(search) || $0.number.contains(search)
                }
                NavigationStack {
                    List(Array(rows.enumerated()), id: \.offset) { item in
                        VStack(alignment: .leading) {
                            Text(item.element.name)
                            Text("\(item.element.number) · \(item.element.type)").font(.caption)
                            HStack {
                                Button("Discador") { phone.number = item.element.number; showList = false }
                                Button("Transferência") { phone.transferNumber = item.element.number; showList = false }
                            }.buttonStyle(.borderless)
                        }.swipeActions {
                            if item.element.type == "Pessoal" {
                                Button("Editar") { openPersonal(item.element) }.tint(.purple)
                            }
                        }
                    }.navigationTitle(list).searchable(text: $search)
                        .toolbar {
                            if list == "Contatos" { Button("Novo contato") { openPersonal(nil) } }
                        }
                        .task {
                            guard list == "Contatos" else { return }
                            while !Task.isCancelled {
                                try? await Task.sleep(for: .seconds(60))
                                if !Task.isCancelled { await phone.loadContacts() }
                            }
                        }
                        .alert(previousPersonalNumber == nil ? "Novo contato pessoal" : "Editar contato pessoal",
                               isPresented: $showPersonalEditor) {
                            TextField("Nome", text: $personalName)
                            TextField("Número", text: $personalNumber).keyboardType(.phonePad)
                            Button("Salvar") {
                                if !phone.savePersonal(name: personalName, number: personalNumber, replacing: previousPersonalNumber) {
                                    phone.alert = "Informe um nome e um número válido."
                                }
                            }
                            if let previousPersonalNumber {
                                Button("Excluir", role: .destructive) { phone.removePersonal(number: previousPersonalNumber) }
                            }
                            Button("Cancelar", role: .cancel) { }
                        }
                }
            }
            .onOpenURL { url in
                do { pending = try Activation(url); confirm = true }
                catch { phone.alert = "Este link de ativação é inválido." }
            }
            .confirmationDialog("Ativar ramal de " + (pending?.host ?? ""), isPresented: $confirm, titleVisibility: .visible) {
                Button("Ativar") { if let pending { Task { await phone.activate(pending) } } }
            }
            .confirmationDialog("Remover o ramal deste iPhone?", isPresented: $remove, titleVisibility: .visible) {
                Button("Remover", role: .destructive, action: phone.remove)
            }
            .alert("Softphone Nuvem JTi", isPresented: Binding(
                get: { !phone.alert.isEmpty }, set: { if !$0 { phone.alert = "" } }
            )) { Button("OK") { phone.alert = "" } } message: { Text(phone.alert) }
    }

    @State private var callPanel = ""
    @State private var showPersonalEditor = false
    @State private var personalName = ""
    @State private var personalNumber = ""
    @State private var previousPersonalNumber: String?
    private let lime = Color(red: 0.79, green: 0.86, blue: 0.34)

    private var idleScreen: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                BrandLogo(dark: dark)
                Text("Softphone").font(.title2.bold())
                Spacer()
                Button { dark.toggle() } label: {
                    Image(systemName: dark ? "sun.max" : "moon")
                        .frame(width: 42, height: 42)
                }.accessibilityLabel(dark ? "Tema claro" : "Tema escuro")
            }
            HStack {
                Label("Discador", systemImage: "phone")
                Spacer(minLength: 2)
                Button("Contatos") {
                    list = "Contatos"; search = ""; showList = true
                    Task { await phone.loadContacts(force: true) }
                }
                Button("Histórico") { list = "Histórico"; search = ""; showList = true }
                Button("Ajustes") { showMedia = true }.disabled(!phone.canConfigureMedia)
            }.font(.subheadline).buttonStyle(.borderless)
            Text(phone.status).font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity, alignment: .leading)
                .padding(12).background(.purple.opacity(dark ? 0.25 : 0.10), in: RoundedRectangle(cornerRadius: 12))
            VStack(alignment: .leading, spacing: 10) {
                Text("Número ou ramal").font(.subheadline)
                HStack {
                    TextField("Digite para ligar", text: $phone.number)
                        .textContentType(.telephoneNumber).keyboardType(.phonePad).textFieldStyle(.roundedBorder)
                    Button { if !phone.number.isEmpty { phone.number.removeLast() } } label: {
                        Image(systemName: "delete.left").frame(width: 42, height: 44)
                    }.accessibilityLabel("Apagar último dígito")
                }
                keypad(inCall: false)
                Button(action: phone.dial) {
                    Label("Ligar", systemImage: "phone.fill").frame(maxWidth: .infinity, minHeight: 44)
                        .foregroundStyle(Color.black)
                }.buttonStyle(.borderedProminent).tint(lime).disabled(!phone.ready)
            }.padding(14).background(Color(uiColor: .secondarySystemGroupedBackground), in: RoundedRectangle(cornerRadius: 18))
            Button("Remover conta", role: .destructive) { remove = true }
                .font(.footnote)
        }.padding(16)
    }

    private var callScreen: some View {
        VStack(spacing: 14) {
            let initials = phone.callerName.split(separator: " ").prefix(2).compactMap(\.first)
            Text(initials.isEmpty ? "☎" : String(initials).uppercased())
                .font(.title.bold()).frame(width: 78, height: 78)
                .background(.purple.opacity(0.45), in: Circle()).foregroundStyle(lime)
            Text(phone.callerName).font(.title2.bold()).multilineTextAlignment(.center)
            if phone.callerNumber != phone.callerName && !phone.callerNumber.isEmpty {
                Text(phone.callerNumber).foregroundStyle(.white.opacity(0.8))
            }
            Text(phone.canAnswer ? "Chamada recebida" : phone.state == .Paused ? "Em espera"
                 : phone.state == .StreamsRunning ? "Em chamada" : "Conectando…")
                .font(.subheadline).foregroundStyle(.white.opacity(0.8))
            if phone.state == .StreamsRunning || phone.duration > 0 {
                Text(String(format: "%02d:%02d", phone.duration / 60, phone.duration % 60))
                    .monospacedDigit().foregroundStyle(lime)
            }
            ZStack(alignment: .bottomTrailing) {
                Color.black
                PhoneVideoView(phone: phone)
                    .overlay {
                        if phone.remoteVideo && !phone.remoteVideoReady {
                            Text("Aguardando imagem da outra pessoa").font(.footnote).foregroundStyle(.white)
                        }
                    }
                    .opacity(phone.remoteVideo ? 1 : 0)
                    .accessibilityLabel("Vídeo da outra pessoa")
                    .accessibilityHidden(!phone.remoteVideo)
                PhoneVideoView(phone: phone, callPreview: true)
                    .frame(width: 112, height: 84)
                    .clipShape(RoundedRectangle(cornerRadius: 8))
                    .padding(8)
                    .opacity(phone.cameraOn ? 1 : 0)
                    .accessibilityLabel("Minha câmera")
                    .accessibilityHidden(!phone.cameraOn)
            }
            .frame(height: phone.remoteVideo || phone.cameraOn ? 220 : 1)
            .clipShape(RoundedRectangle(cornerRadius: 12))
            if !phone.canAnswer {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) {
                    callAction("Mudo", phone.muted ? "mic.slash.fill" : "mic.fill", action: phone.toggleMute)
                        .disabled(phone.state != .StreamsRunning)
                    callAction("Teclado", "circle.grid.3x3.fill") { selectPanel("teclado") }.disabled(phone.state != .StreamsRunning)
                    callAction("Viva-voz", phone.speakerphone ? "speaker.wave.3.fill" : "speaker.wave.2") { phone.toggleSpeaker() }
                        .disabled(phone.state != .StreamsRunning)
                    callAction(phone.state == .Paused ? "Retomar" : "Espera", "pause.fill", action: phone.hold)
                        .disabled(phone.consulting || (phone.state != .Paused && phone.state != .StreamsRunning))
                    callAction("Transferir", "arrowshape.turn.up.right") { selectPanel("transferir") }
                        .disabled(phone.state != .StreamsRunning && !phone.consulting)
                    callAction("Áudio", "slider.horizontal.3") { selectPanel("audio") }
                    callAction(phone.cameraOn ? "Desligar câmera" : "Ligar câmera", phone.cameraOn ? "video.fill" : "video") {
                        Task { await phone.toggleCamera() }
                    }.disabled(phone.consulting || phone.state != .StreamsRunning)
                }
                if callPanel == "teclado" { keypad(inCall: true) }
                if callPanel == "transferir" {
                    VStack(spacing: 9) {
                        TextField("Destino da transferência", text: $phone.transferNumber)
                            .keyboardType(.phonePad).textFieldStyle(.roundedBorder)
                        HStack {
                            Button("Transferir direto", action: phone.transfer).disabled(phone.consulting || phone.state != .StreamsRunning)
                            Button("Consultar", action: phone.consult).disabled(phone.consulting || phone.state != .StreamsRunning)
                        }.buttonStyle(.bordered)
                        if phone.consulting {
                            HStack {
                                Button("Concluir", action: phone.completeConsultation).disabled(!phone.canComplete)
                                Button("Cancelar", action: phone.cancelConsultation).disabled(!phone.canCancel)
                            }.buttonStyle(.bordered)
                        }
                        if !phone.transferMessage.isEmpty { Text(phone.transferMessage).font(.footnote) }
                    }
                }
                if callPanel == "audio" {
                    Menu {
                        Button("Padrão do sistema") { phone.setCallAudioInput(nil) }
                        ForEach(phone.callAudioInputs, id: \.uid) { input in
                            Button(input.portName) { phone.setCallAudioInput(input) }
                        }
                    } label: {
                        Label(phone.audioRoute.isEmpty ? "Saída de áudio" : phone.audioRoute, systemImage: "speaker.wave.2")
                    }.disabled(phone.state != .StreamsRunning)
                    gain("Volume de quem eu ouço", $phone.speakerGain)
                    gain("Volume do meu microfone", $phone.microphoneGain)
                }
            }
            HStack(spacing: 8) {
                if phone.canAnswer {
                    Button(action: phone.answer) {
                        Label("Atender", systemImage: "phone.fill").frame(maxWidth: .infinity, minHeight: 46)
                    }.buttonStyle(.borderedProminent).tint(lime).foregroundStyle(.black)
                }
                Button(action: phone.hangup) {
                    Label(phone.canAnswer ? "Recusar" : "Desligar", systemImage: "phone.down.fill")
                        .frame(maxWidth: .infinity, minHeight: 46)
                }.buttonStyle(.borderedProminent).tint(Color(red: 0.70, green: 0.19, blue: 0.30)).disabled(phone.consulting)
            }.padding(.top, 8)
        }.foregroundStyle(.white).padding(.horizontal, 18).padding(.vertical, 26)
    }

    private func selectPanel(_ panel: String) { callPanel = callPanel == panel ? "" : panel }

    private func keypad(inCall: Bool) -> some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 7), count: 3), spacing: 7) {
            ForEach(keys, id: \.self) { key in
                if inCall {
                    Button(key) { if phone.state == .StreamsRunning { phone.key(key) } }
                        .frame(maxWidth: .infinity, minHeight: 43)
                        .background(.white.opacity(0.15), in: RoundedRectangle(cornerRadius: 10))
                } else {
                    Button { phone.key(key) } label: {
                        Text(key).font(.title3.weight(.semibold)).frame(maxWidth: .infinity, minHeight: 42)
                    }.buttonStyle(.bordered)
                }
            }
        }
    }

    private func callAction(_ title: String, _ symbol: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            VStack(spacing: 5) {
                Image(systemName: symbol).font(.title3)
                Text(title).font(.caption).lineLimit(1)
            }.frame(maxWidth: .infinity, minHeight: 61)
                .background(.purple.opacity(0.38), in: RoundedRectangle(cornerRadius: 13))
        }.buttonStyle(.plain)
    }

    private func openPersonal(_ row: ContactRow?) {
        previousPersonalNumber = row?.number
        personalName = row?.name ?? ""
        personalNumber = row?.number ?? ""
        showPersonalEditor = true
    }

    private func gain(_ label: String, _ value: Binding<Double>) -> some View {
        VStack(alignment: .leading) {
            Text("\(label) · \(Int(value.wrappedValue)) dB")
            HStack {
                Slider(value: value, in: -20...10, step: 1).accessibilityLabel(label)
                Button("Restaurar") { value.wrappedValue = 0 }
            }
        }
    }
}

private struct PhoneVideoView: UIViewRepresentable {
    let phone: PhoneModel
    var preview = false
    var callPreview = false

    func makeCoordinator() -> Self { self }

    func makeUIView(context: Context) -> UIView {
        let view = UIView()
        view.backgroundColor = .black
        if preview { phone.setCameraTestView(view) }
        return view
    }

    func updateUIView(_ view: UIView, context: Context) {
        guard !preview else { return }
        DispatchQueue.main.async { [weak view, weak phone, callPreview] in
            guard let view, view.window != nil, !view.bounds.isEmpty else { return }
            if callPreview { phone?.setCallPreviewView(view) }
            else { phone?.setVideoView(view) }
        }
    }

    static func dismantleUIView(_ view: UIView, coordinator: Self) {
        if coordinator.preview { coordinator.phone.setCameraTestView(nil, replacing: view) }
        else if coordinator.callPreview { coordinator.phone.setCallPreviewView(nil, replacing: view) }
        else { coordinator.phone.setVideoView(nil, replacing: view) }
    }
}

private struct BrandLogo: View {
    let dark: Bool
    var body: some View {
        let name = dark ? "logo-dark" : "logo-light"
        if let file = Bundle.main.path(forResource: name, ofType: "png", inDirectory: "assets"),
           let image = UIImage(contentsOfFile: file) {
            Image(uiImage: image).resizable().scaledToFit().frame(width: 58, height: 38).accessibilityLabel("Nuvem JTi")
        } else {
            Text("Nuvem JTi").font(.headline)
        }
    }
}

private struct MediaForm: View {
    @ObservedObject var phone: PhoneModel
    @State var draft: PhoneMedia
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "—"
                    let build = Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "—"
                    LabeledContent("Versão", value: "\(version) (\(build))")
                }
                Section("Áudio") {
                    device("Microfone", $draft.input, capture: true)
                    device("Alto-falante", $draft.output, capture: false)
                    device("Dispositivo de toque", $draft.ringing, capture: false)
                    Button("Testar alto-falante") { phone.testPlayback() }
                    Button(phone.testingMicrophone ? "Encerrar teste do microfone" : "Testar microfone") {
                        Task { await phone.toggleMicrophoneTest() }
                    }
                    if phone.testingMicrophone {
                        Text("Fale normalmente e ouça sua voz. Use fones ou reduza o volume.")
                            .font(.footnote)
                    }
                    Button(phone.testingCamera ? "Encerrar teste da câmera" : "Testar câmera") {
                        if phone.testingCamera { phone.stopMediaTests() }
                        else { Task { await phone.requestCameraTest() } }
                    }
                    if phone.testingCamera {
                        PhoneVideoView(phone: phone, preview: true).frame(minHeight: 220)
                            .accessibilityLabel("Prévia local da câmera")
                    }
                }
                Section("Telefonia e rede") {
                    options("Transporte SIP", $draft.transport, PhoneMedia.protocolLabels)
                    if draft.transport != 0 {
                        TextField("Porta do servidor SIP", value: $draft.port, format: .number.grouping(.never)).keyboardType(.numberPad)
                    }
                    options("Perfil de codecs", $draft.codec, PhoneMedia.codecLabels)
                    options("Método DTMF", $draft.dtmf, PhoneMedia.dtmfLabels)
                }
                Section("Sobre") {
                    Link("Política de privacidade", destination: URL(string: "https://new-pabx.nuvemjti.com.br/privacidade-softphone.html")!)
                }
            }.navigationTitle("Configurações").onDisappear { phone.stopMediaTests() }
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) { Button("Cancelar") { dismiss() } }
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Aplicar") { dismiss(); Task { await phone.applyMedia(draft) } }.disabled(!draft.valid)
                    }
                }
        }
    }

    private func device(_ title: String, _ choice: Binding<String>, capture: Bool) -> some View {
        Picker(title, selection: choice) {
            Text("Padrão do sistema").tag("")
            ForEach(phone.mediaDevices(capture: capture), id: \.id) { item in
                Text(item.deviceName).tag(item.id)
            }
        }
    }
    private func options(_ title: String, _ value: Binding<Int>, _ labels: [String]) -> some View {
        Picker(title, selection: value) {
            ForEach(labels.indices, id: \.self) { index in Text(labels[index]).tag(index) }
        }
    }
}
