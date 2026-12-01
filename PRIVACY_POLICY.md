# Privacy Policy for Quick Audio Switcher

**Last updated:** December 1, 2026

Quick Audio Switcher ("the app") is developed by **MTD Studio** ("we", "us"). This policy explains what the app does and does not do with your data. Some features described below are optional or require Pro.

## 1. Data we collect

**The app does not send your personal information to us, and we do not sell it.** The app has no analytics, telemetry, advertising or third-party tracking SDKs, and no account system of its own.

## 2. What the app processes on your device

To work, the app uses Windows APIs and tools on your PC:

- **Audio devices and sessions:** names, state, volume and signal level of your speakers, headphones and microphones, and the names of apps that are playing or capturing audio. This is used to switch devices, control per-app volume, route audio and draw level meters.
- **Microphone:** whether it is muted, its level, and which apps are using it (from Windows audio sessions and the Windows microphone usage records on your PC). **The app does not record, store or send microphone audio.**
- **Apps and windows:** the process of the active window, used for your auto-switch rules, focused-app shortcuts and hiding overlays in fullscreen. Features in which you pick an app or game window also read the names of running apps or windows.
- **Keyboard and mouse input:** the app watches for the shortcuts and gestures you configure. It does not log or store what you type.
- **Bluetooth:** the battery level of connected audio devices, when Windows exposes it.
- **Wi-Fi and Bluetooth controls (Dynamic Island):** the app reads the on/off state, the name of the connected Wi-Fi network and the names of nearby networks, to show them on screen. When you ask it to, it turns Wi-Fi or Bluetooth on or off, or connects to a network that Windows already knows. The app does not read Wi-Fi passwords.
- **System status (Dynamic Island):** processor and memory usage, shown on screen.
- **Currently playing media (Dynamic Island):** the title, artist, cover art and playback position from the Windows media session, to show them and control playback. This information is not saved by the app.
- **Activity list (Dynamic Island):** a short list of recent app notices, such as device changes. It is kept in memory only.
- **Calendar notes (Dynamic Island):** notes you type into the app's calendar are saved in the app's settings on your PC. The app does not read your Windows, Outlook or online calendars.
- **Clipboard:** the app writes to the clipboard when you use a copy button, for example to copy the local API address or token.
- **Trial and offer dates:** dates stored on your PC to know whether Pro features are available.

## 3. What is stored on your PC

- **Settings:** your preferences, hotkeys, profiles, rules, device lists and custom names, calendar notes, theme, language, trial dates and, for the local API, its port and access token.
- **Diagnostic log:** a size-limited log used for troubleshooting. It can contain technical details such as device identifiers or names, app names, file paths and error messages. It is not sent automatically.

Settings and logs are stored in the app's local data folder under `%LOCALAPPDATA%`. When you install the app from Microsoft Store, Windows normally removes that data when you uninstall it. For some features the app also changes settings in Windows, such as its link handler (`qas://`), startup option or audio settings.

**Backup files:** if you export your settings, the app creates a file where you choose. It can contain your device names, rules, calendar notes and the local API access token. License information is not included. The file is not removed when you uninstall the app, so keep it private and delete it when you no longer need it.

## 4. Local connections

These connections stay on your PC (`127.0.0.1`) and are not reachable from other computers:

- **Local API and Stream Deck (optional, Pro, off by default):** when you turn it on, the app runs a local server protected by an access token. Programs on your PC that have the token can read information such as audio device names, volume, battery level, audio apps and the active profile, and can change audio settings. How another program uses that information is governed by its own privacy policy. Treat the token like a password, and generate a new one if it has been exposed.
- **OBS Studio setup (optional):** when you choose to create an audio scene, the app connects to OBS Studio on your PC through the OBS WebSocket server and sends the game window and microphone you selected. The OBS password you enter is used for that connection and is not saved by the app. OBS Studio handles any capture, recording or streaming.

## 5. Internet connections

We do not operate a server that the app sends your data to. The following involve online services:

- **Microsoft Store**, through services provided by Windows: checking and buying the **Pro** upgrade, app updates, and rating the app. These are handled by Microsoft under the [Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement). We receive no payment card details. Microsoft provides developers with sales and usage reports.
- **External links you choose to open**, such as the Microsoft Store page, YouTube, YouTube Music, Spotify, or the optional PayPal page for voluntary tips. They open in your browser or the related app, and that provider's privacy policy applies. If you send a tip through PayPal, PayPal may share your transaction details, such as your name or email address, with us. Tips do not unlock Pro features.

## 6. Children

The app is not directed at children, and we do not knowingly collect personal information from them.

## 7. Changes

If this policy changes, we will update this page and the "Last updated" date.

## 8. Contact

Questions about this policy: **MTD Studio**, via the support contact listed on the app's Microsoft Store page.
