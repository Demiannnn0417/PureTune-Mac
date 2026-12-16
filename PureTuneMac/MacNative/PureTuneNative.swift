import Foundation
import AppKit
import MediaPlayer
import Carbon.HIToolbox
import CoreAudio

// PureTune native macOS bridge: Now Playing / Control Center / media keys,
// Carbon global hotkeys, and Dock/reopen activation notifications.

public typealias PTMediaCallback = @convention(c) (Int32) -> Void
public typealias PTActionCallback = @convention(c) (Int32) -> Void
public typealias PTVoidCallback = @convention(c) () -> Void

private var mediaCallback: PTMediaCallback?
private var hotkeyCallback: PTActionCallback?
private var activateCallback: PTVoidCallback?
private var mediaInitialized = false
private var currentArtworkPath: String = ""
private var hotkeyRefs: [EventHotKeyRef] = []
private var hotkeyHandler: EventHandlerRef?

// MARK: - Now Playing

@_cdecl("pt_media_init")
public func pt_media_init(_ callback: PTMediaCallback?) {
    mediaCallback = callback
    guard !mediaInitialized else { return }
    mediaInitialized = true
    let center = MPRemoteCommandCenter.shared()
    center.playCommand.isEnabled = true
    center.pauseCommand.isEnabled = true
    center.togglePlayPauseCommand.isEnabled = true
    center.nextTrackCommand.isEnabled = true
    center.previousTrackCommand.isEnabled = true
    center.playCommand.addTarget { _ in
        mediaCallback?(1)
        return .success
    }
    center.pauseCommand.addTarget { _ in
        mediaCallback?(2)
        return .success
    }
    center.togglePlayPauseCommand.addTarget { _ in
        mediaCallback?(3)
        return .success
    }
    center.nextTrackCommand.addTarget { _ in
        mediaCallback?(4)
        return .success
    }
    center.previousTrackCommand.addTarget { _ in
        mediaCallback?(5)
        return .success
    }
}

@_cdecl("pt_media_update")
public func pt_media_update(
    _ title: UnsafePointer<CChar>?,
    _ artist: UnsafePointer<CChar>?,
    _ album: UnsafePointer<CChar>?,
    _ duration: Double,
    _ elapsed: Double,
    _ playing: Int32,
    _ artworkPath: UnsafePointer<CChar>?
) {
    let titleText = title.map { String(cString: $0) } ?? ""
    let artistText = artist.map { String(cString: $0) } ?? ""
    let albumText = album.map { String(cString: $0) } ?? ""
    let artwork = artworkPath.map { String(cString: $0) } ?? ""
    let dur = max(0, duration)
    let pos = max(0, min(elapsed, dur > 0 ? dur : elapsed))
    let isPlaying = playing != 0

    let apply: () -> Void = {
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: titleText,
            MPMediaItemPropertyArtist: artistText,
            MPMediaItemPropertyAlbumTitle: albumText,
            MPMediaItemPropertyPlaybackDuration: NSNumber(value: dur),
            MPNowPlayingInfoPropertyElapsedPlaybackTime: NSNumber(value: pos),
            MPNowPlayingInfoPropertyPlaybackRate: NSNumber(value: isPlaying ? 1.0 : 0.0),
            MPNowPlayingInfoPropertyDefaultPlaybackRate: NSNumber(value: 1.0)
        ]
        if !artwork.isEmpty && artwork != currentArtworkPath {
            if let image = NSImage(contentsOfFile: artwork), image.size.width > 0 {
                currentArtworkPath = artwork
                let artworkObj = MPMediaItemArtwork(boundsSize: image.size) { _ in image }
                info[MPMediaItemPropertyArtwork] = artworkObj
            }
        } else if let existing = MPNowPlayingInfoCenter.default().nowPlayingInfo?[MPMediaItemPropertyArtwork] {
            info[MPMediaItemPropertyArtwork] = existing
        }
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info
        if #available(macOS 10.12.2, *) {
            MPNowPlayingInfoCenter.default().playbackState = isPlaying ? .playing : .paused
        }
    }
    if Thread.isMainThread { apply() } else { DispatchQueue.main.async(execute: apply) }
}

// MARK: - App activation (Dock icon click / Cmd-Tab)

@_cdecl("pt_observe_activate")
public func pt_observe_activate(_ callback: PTVoidCallback?) {
    activateCallback = callback
    NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { _ in
        activateCallback?()
    }
}

@_cdecl("pt_set_dock_icon")
public func pt_set_dock_icon(_ path: UnsafePointer<CChar>?) {
    guard let path else { return }
    let file = String(cString: path)
    guard let image = NSImage(contentsOfFile: file) else { return }
    let apply: () -> Void = { NSApplication.shared.applicationIconImage = image }
    if Thread.isMainThread { apply() } else { DispatchQueue.main.async(execute: apply) }
}

// MARK: - Global Hotkeys (Carbon)

private let hotKeySignature: OSType = 0x5054554E // 'PTUN'

private func hotKeyHandlerProc(_ nextHandler: EventHandlerCallRef?, _ event: EventRef?, _ userData: UnsafeMutableRawPointer?) -> OSStatus {
    guard let event else { return noErr }
    var hotKeyID = EventHotKeyID()
    let status = GetEventParameter(
        event,
        EventParamName(kEventParamDirectObject),
        EventParamType(typeEventHotKeyID),
        nil,
        MemoryLayout<EventHotKeyID>.size,
        nil,
        &hotKeyID
    )
    if status == noErr && hotKeyID.signature == hotKeySignature {
        hotkeyCallback?(Int32(hotKeyID.id))
    }
    return noErr
}

func unregisterAllHotkeys() {
    for ref in hotkeyRefs {
        UnregisterEventHotKey(ref)
    }
    hotkeyRefs.removeAll()
}

@_cdecl("pt_hotkeys_register")
public func pt_hotkeys_register(
    _ count: Int32,
    _ keyCodes: UnsafePointer<UInt32>?,
    _ modifiers: UnsafePointer<UInt32>?,
    _ ids: UnsafePointer<UInt32>?,
    _ callback: PTActionCallback?
) -> Int32 {
    hotkeyCallback = callback
    unregisterAllHotkeys()
    guard count > 0, let keyCodes, let modifiers, let ids else { return 0 }

    if hotkeyHandler == nil {
        var eventType = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), hotKeyHandlerProc, 1, &eventType, nil, &hotkeyHandler)
    }

    var registered: Int32 = 0
    for index in 0..<Int(count) {
        var ref: EventHotKeyRef?
        let hotKeyID = EventHotKeyID(signature: hotKeySignature, id: ids[index])
        let status = RegisterEventHotKey(keyCodes[index], modifiers[index], hotKeyID, GetApplicationEventTarget(), 0, &ref)
        if status == noErr, let ref {
            hotkeyRefs.append(ref)
            registered += 1
        }
    }
    return registered
}

@_cdecl("pt_hotkeys_clear")
public func pt_hotkeys_clear() {
    unregisterAllHotkeys()
    hotkeyCallback = nil
}

@_cdecl("pt_test_media_state")
public func pt_test_media_state() -> Int32 {
    if #available(macOS 10.12.2, *) {
        return Int32(MPNowPlayingInfoCenter.default().playbackState.rawValue)
    }
    return -1
}

@_cdecl("pt_media_has_info")
public func pt_media_has_info() -> Int32 {
    return MPNowPlayingInfoCenter.default().nowPlayingInfo != nil ? 1 : 0
}

@_cdecl("pt_hide_app")
public func pt_hide_app() {
    let apply: () -> Void = { NSApplication.shared.hide(nil) }
    if Thread.isMainThread { apply() } else { DispatchQueue.main.async(execute: apply) }
}

@_cdecl("pt_show_app")
public func pt_show_app() {
    let apply: () -> Void = {
        NSApplication.shared.unhide(nil)
        NSApplication.shared.activate(ignoringOtherApps: true)
    }
    if Thread.isMainThread { apply() } else { DispatchQueue.main.async(execute: apply) }
}

// MARK: - Desktop lyrics click-through

@_cdecl("pt_set_click_through")
public func pt_set_click_through(_ handle: UnsafeMutableRawPointer?, _ enabled: Int32) {
    guard let handle else { return }
    let obj = Unmanaged<AnyObject>.fromOpaque(handle).takeUnretainedValue()
    let apply: () -> Void = {
        var target: NSWindow?
        if let window = obj as? NSWindow {
            target = window
        } else if let view = obj as? NSView {
            target = view.window
        } else if obj.responds(to: Selector(("window"))) {
            target = obj.value(forKey: "window") as? NSWindow
        }
        target?.ignoresMouseEvents = enabled != 0
    }
    if Thread.isMainThread { apply() } else { DispatchQueue.main.async(execute: apply) }
}

@_cdecl("pt_describe_platform_handle")
public func pt_describe_platform_handle(_ handle: UnsafeMutableRawPointer?) -> Int32 {
    guard let handle else { return 0 }
    let obj = Unmanaged<AnyObject>.fromOpaque(handle).takeUnretainedValue()
    if obj is NSWindow { return 1 }
    if obj is NSView { return 2 }
    return 3
}

// MARK: - Dock menu (right-click / long-click on the Dock icon)

private var dockMenuCallback: PTActionCallback?
private var dockMenuInstalled = false

private final class PTDockMenuTarget: NSObject {
    @objc func showApp() { dockMenuCallback?(1) }
    @objc func togglePlay() { dockMenuCallback?(2) }
    @objc func nextTrack() { dockMenuCallback?(3) }
    @objc func prevTrack() { dockMenuCallback?(4) }
    @objc func toggleDesktopLyrics() { dockMenuCallback?(5) }
    @objc func openSettings() { dockMenuCallback?(6) }
}

private let dockMenuTarget = PTDockMenuTarget()

private func buildPureTuneDockMenu() -> NSMenu {
    let menu = NSMenu(title: "PureTune")
    func add(_ title: String, _ action: Selector) {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = dockMenuTarget
        menu.addItem(item)
    }
    add("显示 PureTune", #selector(PTDockMenuTarget.showApp))
    menu.addItem(NSMenuItem.separator())
    add("播放 / 暂停", #selector(PTDockMenuTarget.togglePlay))
    add("上一首", #selector(PTDockMenuTarget.prevTrack))
    add("下一首", #selector(PTDockMenuTarget.nextTrack))
    menu.addItem(NSMenuItem.separator())
    add("显示 / 隐藏桌面歌词", #selector(PTDockMenuTarget.toggleDesktopLyrics))
    add("设置…", #selector(PTDockMenuTarget.openSettings))
    return menu
}

@_cdecl("pt_install_dock_menu")
public func pt_install_dock_menu(_ callback: PTActionCallback?) -> Int32 {
    dockMenuCallback = callback
    let install: () -> Int32 = {
        if dockMenuInstalled { return 1 }
        guard let delegate = NSApplication.shared.delegate else { return 0 }
        let cls: AnyClass = object_getClass(delegate as AnyObject)!
        let sel = Selector(("applicationDockMenu:"))
        let block: @convention(block) (AnyObject, NSApplication) -> NSMenu? = { _, _ in buildPureTuneDockMenu() }
        let imp = imp_implementationWithBlock(block)
        if let method = class_getInstanceMethod(cls, sel) {
            method_setImplementation(method, imp)
        } else {
            class_addMethod(cls, sel, imp, "@@:@")
        }
        dockMenuInstalled = true
        return 1
    }
    if Thread.isMainThread { return install() }
    var result: Int32 = 0
    DispatchQueue.main.sync { result = install() }
    return result
}

@_cdecl("pt_dock_menu_item_count")
public func pt_dock_menu_item_count() -> Int32 {
    return Int32(buildPureTuneDockMenu().items.count)
}

// MARK: - CoreAudio exclusive output (Hog Mode)

private var hogDeviceID: AudioDeviceID = kAudioObjectUnknown

private func ptWriteCString(_ text: String, _ buffer: UnsafeMutablePointer<CChar>?, _ length: Int32) {
    guard let buffer, length > 0 else { return }
    let bytes = Array(text.utf8.prefix(Int(length) - 1)) + [0]
    bytes.withUnsafeBufferPointer { ptr in
        if let base = ptr.baseAddress { memcpy(buffer, base, bytes.count) }
    }
}

private func audioDeviceName(_ device: AudioObjectID) -> String? {
    var address = AudioObjectPropertyAddress(mSelector: kAudioObjectPropertyName,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var value: Unmanaged<CFString>?
    var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
    let status = AudioObjectGetPropertyData(device, &address, 0, nil, &size, &value)
    guard status == noErr, let cf = value?.takeRetainedValue() else { return nil }
    return cf as String
}

private func audioDeviceUID(_ device: AudioObjectID) -> String? {
    var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyDeviceUID,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var value: Unmanaged<CFString>?
    var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
    let status = AudioObjectGetPropertyData(device, &address, 0, nil, &size, &value)
    guard status == noErr, let cf = value?.takeRetainedValue() else { return nil }
    return cf as String
}

private func audioDeviceHasOutput(_ device: AudioObjectID) -> Bool {
    var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyStreams,
                                             mScope: kAudioDevicePropertyScopeOutput,
                                             mElement: kAudioObjectPropertyElementMain)
    var size: UInt32 = 0
    let status = AudioObjectGetPropertyDataSize(device, &address, 0, nil, &size)
    return status == noErr && size > 0
}

private func defaultOutputDevice() -> AudioDeviceID {
    var device = AudioDeviceID(kAudioObjectUnknown)
    var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultOutputDevice,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var size = UInt32(MemoryLayout<AudioDeviceID>.size)
    let status = AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device)
    return status == noErr ? device : AudioDeviceID(kAudioObjectUnknown)
}

private func findOutputDevice(named requested: String) -> AudioDeviceID {
    let trimmed = requested.trimmingCharacters(in: .whitespacesAndNewlines)
    if trimmed.isEmpty || trimmed.lowercased() == "default" || trimmed == "系统默认输出设备" {
        return defaultOutputDevice()
    }
    var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDevices,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var size: UInt32 = 0
    guard AudioObjectGetPropertyDataSize(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size) == noErr else {
        return defaultOutputDevice()
    }
    let count = Int(size) / MemoryLayout<AudioDeviceID>.size
    var devices = [AudioDeviceID](repeating: 0, count: max(1, count))
    guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &devices) == noErr else {
        return defaultOutputDevice()
    }
    for device in devices where device != kAudioObjectUnknown && audioDeviceHasOutput(device) {
        let name = audioDeviceName(device) ?? ""
        let uid = audioDeviceUID(device) ?? ""
        if name.caseInsensitiveCompare(trimmed) == .orderedSame || uid.caseInsensitiveCompare(trimmed) == .orderedSame {
            return device
        }
    }
    // Substring fallback helps with localized device names that differ only in whitespace/suffixes.
    for device in devices where device != kAudioObjectUnknown && audioDeviceHasOutput(device) {
        let name = audioDeviceName(device) ?? ""
        if !name.isEmpty && (trimmed.localizedCaseInsensitiveContains(name) || name.localizedCaseInsensitiveContains(trimmed)) {
            return device
        }
    }
    return defaultOutputDevice()
}

@_cdecl("pt_audio_hog_acquire")
public func pt_audio_hog_acquire(
    _ deviceName: UnsafePointer<CChar>?,
    _ pid: Int32,
    _ messageBuffer: UnsafeMutablePointer<CChar>?,
    _ messageLength: Int32
) -> Int32 {
    let requested = deviceName.map { String(cString: $0) } ?? ""
    let device = findOutputDevice(named: requested)
    guard device != AudioDeviceID(kAudioObjectUnknown) else {
        ptWriteCString("未找到可用的 CoreAudio 输出设备", messageBuffer, messageLength)
        return -1
    }
    if hogDeviceID != kAudioObjectUnknown && hogDeviceID != device {
        pt_audio_hog_release()
    }
    var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyHogMode,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var current = pid_t(-1)
    var size = UInt32(MemoryLayout<pid_t>.size)
    let readStatus = AudioObjectGetPropertyData(device, &address, 0, nil, &size, &current)
    if readStatus == noErr && current == pid_t(pid) {
        hogDeviceID = device
        let name = audioDeviceName(device) ?? (requested.isEmpty ? "系统默认输出" : requested)
        ptWriteCString("独占输出已启用：\(name)", messageBuffer, messageLength)
        return 1
    }
    if readStatus == noErr && current > 0 && current != pid_t(pid) {
        ptWriteCString("输出设备正被其他进程独占（pid \(current)）", messageBuffer, messageLength)
        return -2
    }
    var hog = pid_t(pid)
    let status = AudioObjectSetPropertyData(device, &address, 0, nil, UInt32(MemoryLayout<pid_t>.size), &hog)
    guard status == noErr else {
        ptWriteCString("无法获取 Hog Mode（OSStatus \(status)），设备可能已被占用", messageBuffer, messageLength)
        return -3
    }
    var verify = pid_t(-1)
    var verifySize = UInt32(MemoryLayout<pid_t>.size)
    let verifyStatus = AudioObjectGetPropertyData(device, &address, 0, nil, &verifySize, &verify)
    guard verifyStatus == noErr && verify == pid_t(pid) else {
        ptWriteCString("Hog Mode 验证失败", messageBuffer, messageLength)
        return -4
    }
    hogDeviceID = device
    let name = audioDeviceName(device) ?? (requested.isEmpty ? "系统默认输出" : requested)
    ptWriteCString("独占输出已启用：\(name)", messageBuffer, messageLength)
    return 1
}

@_cdecl("pt_audio_hog_release")
public func pt_audio_hog_release() {
    guard hogDeviceID != kAudioObjectUnknown else { return }
    var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyHogMode,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var release = pid_t(-1)
    _ = AudioObjectSetPropertyData(hogDeviceID, &address, 0, nil, UInt32(MemoryLayout<pid_t>.size), &release)
    hogDeviceID = kAudioObjectUnknown
}

@_cdecl("pt_audio_hog_active")
public func pt_audio_hog_active() -> Int32 {
    guard hogDeviceID != kAudioObjectUnknown else { return 0 }
    var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyHogMode,
                                             mScope: kAudioObjectPropertyScopeGlobal,
                                             mElement: kAudioObjectPropertyElementMain)
    var current = pid_t(-1)
    var size = UInt32(MemoryLayout<pid_t>.size)
    let status = AudioObjectGetPropertyData(hogDeviceID, &address, 0, nil, &size, &current)
    return status == noErr && current == getpid() ? 1 : 0
}

@_cdecl("pt_audio_hog_device_name")
public func pt_audio_hog_device_name(_ buffer: UnsafeMutablePointer<CChar>?, _ length: Int32) -> Int32 {
    guard hogDeviceID != kAudioObjectUnknown else { return 0 }
    let name = audioDeviceName(hogDeviceID) ?? "CoreAudio 输出设备"
    ptWriteCString(name, buffer, length)
    return 1
}
