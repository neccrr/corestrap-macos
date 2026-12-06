// Corestrap.app launcher.
//
// macOS delivers roblox-player:// links to an app as an Apple Event, not as argv, so the bundle's
// main executable has to be a Cocoa app. This launcher receives the link, runs the .NET engine
// (Contents/MacOS/corestrap-<arch>) with it, and shows a small progress window while Roblox is
// updated. The engine reports progress on stdout with the line protocol in MachineUserInterface.cs.
//
// TODO(macos): replaced by the Avalonia UI in phase 2, which will handle URL events itself.

import AppKit

final class LauncherDelegate: NSObject, NSApplicationDelegate {
    private var pendingURLs: [String] = []
    private var receivedURLEvent = false
    private var running: Process?
    private var errors: [String] = []

    private var window: NSWindow!
    private let statusLabel = NSTextField(labelWithString: "Starting…")
    private let progress = NSProgressIndicator()
    private let cancelButton = NSButton(title: "Cancel", target: nil, action: nil)

    // MARK: - lifecycle

    func applicationWillFinishLaunching(_ notification: Notification) {
        NSAppleEventManager.shared().setEventHandler(
            self,
            andSelector: #selector(handleGetURL(_:withReply:)),
            forEventClass: AEEventClass(kInternetEventClass),
            andEventID: AEEventID(kAEGetURL))
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        buildWindow()

        // a URL event normally arrives right after launch; give it a moment before
        // treating this as a plain double-click (which just launches Roblox)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in
            guard let self else { return }
            if !self.receivedURLEvent && self.pendingURLs.isEmpty {
                self.pendingURLs.append("")
            }
            self.runNext()
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    func applicationWillTerminate(_ notification: Notification) {
        running?.terminate() // SIGTERM: the engine cancels cleanly
    }

    @objc private func handleGetURL(_ event: NSAppleEventDescriptor, withReply reply: NSAppleEventDescriptor) {
        guard let url = event.paramDescriptor(forKeyword: keyDirectObject)?.stringValue else { return }
        receivedURLEvent = true
        pendingURLs.append(url)
        if running == nil && window != nil { runNext() }
    }

    // MARK: - engine

    private var engineURL: URL? {
        #if arch(arm64)
        let name = "corestrap-arm64"
        #else
        let name = "corestrap-x86_64"
        #endif
        return Bundle.main.url(forAuxiliaryExecutable: name)
    }

    private func runNext() {
        guard running == nil else { return }
        guard !pendingURLs.isEmpty else {
            NSApp.terminate(nil)
            return
        }

        let url = pendingURLs.removeFirst()

        guard let engine = engineURL else {
            showAlert(title: "Corestrap is damaged", text: "The Corestrap engine is missing from the app bundle. Download Corestrap again.")
            NSApp.terminate(nil)
            return
        }

        errors.removeAll()
        statusLabel.stringValue = "Starting…"
        progress.isIndeterminate = true
        progress.startAnimation(nil)
        window.center()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)

        let process = Process()
        process.executableURL = engine
        process.arguments = ["play", "--launcher"] + (url.isEmpty ? [] : [url])

        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice

        var buffer = Data()
        pipe.fileHandleForReading.readabilityHandler = { [weak self] handle in
            let chunk = handle.availableData
            guard !chunk.isEmpty else { return }
            buffer.append(chunk)
            while let newline = buffer.firstIndex(of: 0x0A) {
                let lineData = buffer.subdata(in: buffer.startIndex..<newline)
                buffer.removeSubrange(buffer.startIndex...newline)
                if let line = String(data: lineData, encoding: .utf8) {
                    DispatchQueue.main.async { self?.handle(line: line) }
                }
            }
        }

        process.terminationHandler = { [weak self] proc in
            pipe.fileHandleForReading.readabilityHandler = nil
            DispatchQueue.main.async { self?.finished(status: proc.terminationStatus) }
        }

        do {
            try process.run()
            running = process
        } catch {
            showAlert(title: "Corestrap could not start", text: error.localizedDescription)
            NSApp.terminate(nil)
        }
    }

    private func handle(line: String) {
        func unescape(_ s: Substring) -> String {
            s.replacingOccurrences(of: "\\n", with: "\n").replacingOccurrences(of: "\\\\", with: "\\")
        }

        if line.hasPrefix("@status ") {
            statusLabel.stringValue = unescape(line.dropFirst(8))
        } else if line.hasPrefix("@progress ") {
            let value = line.dropFirst(10)
            if let pct = Double(value) {
                progress.isIndeterminate = false
                progress.doubleValue = pct
            } else {
                progress.isIndeterminate = true
                progress.startAnimation(nil)
            }
        } else if line.hasPrefix("@message ") {
            let rest = line.dropFirst(9)
            guard let space = rest.firstIndex(of: " ") else { return }
            let kind = rest[..<space]
            let text = unescape(rest[rest.index(after: space)...])
            if kind == "Error" {
                errors.append(text)
            } else {
                statusLabel.stringValue = text
            }
        }
    }

    private func finished(status: Int32) {
        running = nil

        if status != 0 && status != 130 {
            let text = errors.isEmpty ? "Corestrap exited with code \(status). See ~/Library/Logs/corestrap for details." : errors.joined(separator: "\n\n")
            window.orderOut(nil)
            showAlert(title: "Corestrap ran into a problem", text: text)
        }

        if pendingURLs.isEmpty {
            NSApp.terminate(nil)
        } else {
            runNext()
        }
    }

    @objc private func cancel() {
        statusLabel.stringValue = "Cancelling…"
        running?.terminate()
        pendingURLs.removeAll()
    }

    // MARK: - UI

    private func buildWindow() {
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 420, height: 120),
            styleMask: [.titled],
            backing: .buffered,
            defer: false)
        window.title = "Corestrap"
        window.isReleasedWhenClosed = false

        progress.style = .bar
        progress.minValue = 0
        progress.maxValue = 100
        progress.isIndeterminate = true

        statusLabel.lineBreakMode = .byTruncatingTail

        cancelButton.target = self
        cancelButton.action = #selector(cancel)
        cancelButton.bezelStyle = .rounded
        cancelButton.keyEquivalent = "\u{1b}"

        let stack = NSStackView(views: [statusLabel, progress, cancelButton])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 16, right: 20)
        stack.translatesAutoresizingMaskIntoConstraints = false

        let content = NSView()
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor),
            stack.topAnchor.constraint(equalTo: content.topAnchor),
            stack.bottomAnchor.constraint(equalTo: content.bottomAnchor),
            progress.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -40),
        ])
        window.contentView = content
    }

    private func showAlert(title: String, text: String) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.alertStyle = .warning
        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
    }
}

let app = NSApplication.shared
let delegate = LauncherDelegate()
app.delegate = delegate
app.setActivationPolicy(.regular)
app.run()
