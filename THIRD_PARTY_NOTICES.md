# Third-Party Notices

PureTune's own source code (including the macOS adaptation in `PureTune.Core/` and `PureTune.Mac/`) is licensed under the MIT License in `LICENSE` (Copyright © 2026 i-han9). The following third-party components are used under their own terms.

## BASS / BASSmix / BASSFLAC
- **Copyright**: © Un4seen Developments Ltd. (https://www.un4seen.com/)
- **Files**: `PureTune.Mac/Native/libbass.dylib`, `libbassmix.dylib`, `libbassflac.dylib` (official macOS dynamic libraries) and the upstream Windows DLLs under `CloudLitePlayer/Native/`.
- **Notice**: BASS is free for non-commercial use only. The MIT License does **not** grant commercial rights to the BASS native libraries. For any commercial use you must obtain a separate license directly from Un4seen Developments Ltd.
- Downloaded from: https://www.un4seen.com/files/bass24-osx.zip, https://www.un4seen.com/files/bassmix24-osx.zip, https://www.un4seen.com/files/bassflac24-osx.zip

## Avalonia
- **License**: MIT
- **Usage**: Cross-platform XAML layout, Skia rendering and native macOS window / menu / tray integration in `PureTune.Mac`.
- https://avaloniaui.net/

## ManagedBass / ManagedBass.Mix
- **License**: MIT
- **Usage**: .NET bindings for the BASS and BASSmix native libraries.
- https://github.com/ManagedBass/ManagedBass

## QRCoder
- **License**: MIT
- **Usage**: QR code PNG generation for the NetEase Cloud Music QR login flow (via the dependency-free `PngByteQRCode` renderer).
- https://github.com/codebude/QRCoder

## .NET 10
- **License**: MIT
- **Usage**: Runtime and SDK used to build and run `PureTune.Core`, `PureTune.Mac` and the cross-platform checks.
- https://dotnet.microsoft.com/

## Apple frameworks
- **AppKit / MediaPlayer / Carbon** (macOS system frameworks) are linked by the small Swift bridge `PureTune.Mac/MacNative/PureTuneNative.swift` for Now Playing, Control Center / media-key commands, Dock activation and click-through support. They are part of macOS and are not redistributed by this project.

## Upstream project
- PureTune by i-han9: https://github.com/i-han9/PureTune (MIT License). The original WPF implementation remains in `CloudLitePlayer/` for reference.
