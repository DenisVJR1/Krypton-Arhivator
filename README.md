# 🔒 Krypton Archiver Studio Pro

A sleek, lightweight, and highly secure archiving solution built in C# using Windows Forms, crafted with modern design principles inspired by **Windows 11 Hello UI, Google Material You, and Liquid Glass (Glassmorphism)** aesthetics. 

Krypton Archiver introduces a custom **`.kpak`** file structure designed to secure your data using advanced metadata obfuscation and instant key validation, accessible via both an interactive Graphical User Interface (GUI) and a Command Line Interface (CLI).

---

## ✨ Features

*   **🛡️ Secure Hardened XOR Validation:** Metadata (including file names, absolute paths, and headers) is completely obfuscated using a cyclic XOR matrix. Access to the archive is strictly validated against an encrypted header marker—incorrect keys lock execution immediately before any file table parsing.
*   **📂 Integrated Virtual File System:** The dual-pane explorer matches the native Windows 11 design language. The left side features a reactive TreeView rendering physical system drives alongside the internal virtual folder layout of your loaded encrypted archive.
*   **⚡ High-Speed Seek Parsing:** View archive entries instantly! The engine utilizes structural byte-offset indicators, allowing `Stream.Seek` operations to parse the entire file table map in microseconds without heavy disk overhead or full extractions.
*   **📉 Stream-Based Compression:** Combines secure obfuscation with standard `DeflateStream` compression pipelines to minimize file storage footprints.
*   **🔍 SHA-256 Integrity Seals:** Every single asset gets hashed prior to archiving. Upon extraction, cryptographically isolated loops compute real-time hashes to guarantee files haven't been altered, injected, or corrupted.
*   **🧹 Volatile Clean Extraction:** Double-clicking any asset inside the encrypted `.kpak` sandbox seamlessly pipe-decodes it into a randomized `Temp` cache directory for quick runtime previews, ensuring total cleanup upon app closure.
*   **🌓 Native Dark Mode Adaptation:** Monitors Windows registry triggers (`AppsUseLightTheme`) in real-time, executing smooth canvas palette swaps between polished Fluent Mica Dark and Clean Light themes.

---

## 🚀 How to Compile

The architecture is written with strict backwards compatibility for standard **.NET Framework 4.0 (`csc.exe`)** environments. No heavy IDE dependencies required!

### Windows Quick Build
1. Clone or download the repository source files into your project folder.
2. Place your target Google Material icon named `app_icon.ico` directly into the project root directory.
3. Execute the provided `compile.bat` script or drop this native command straight into your **PowerShell** prompt:

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /target:winexe /win32icon:app_icon.ico /out:KryptonArchiver.exe /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll Program.cs KryptonPack.cs KryptonArchiveMetadata.cs
💻 CLI Automation & Scripting
Integrate Krypton pipelines into automated scripts or terminal workflows using clean argument passing:

Pack a directory:
KryptonArchiver.exe -p <Source_Folder_Path> <Target_Archive.kpak> <Hex_or_Dec_XOR_Key>
    ```
*   **Extract an archive:**
```bash
    KryptonArchiver.exe -u <Source_Archive.kpak> <Destination_Folder_Path> <Hex_or_Dec_XOR_Key>
    ```

*Example:* `KryptonArchiver.exe -p "C:\MyProject" "C:\Backups\SecureCode.kpak" 0xDEADC0DE`

---

## 🎨 UI & Aesthetics Specifications

The visual layout abandons clunky old-school WinForms controls in favor of custom-drawn UI sub-items powered by Microsoft's latest **Segoe Fluent Icons** glyph sets. Borders are minimal, background hues rely on Windows 11 element-nesting standards, and deep list item selections leverage hardware-accelerated anti-aliased font rendering layouts.
```</Hex_or_Dec_XOR_Key></Destination_Folder_Path></Source_Archive.kpak></Hex_or_Dec_XOR_Key></Target_Archive.kpak></Source_Folder_Path>
