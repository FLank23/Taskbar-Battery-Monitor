# Taskbar Battery Monitor for KRUX Drox & Wireless Peripherals (Windows 11 / 10)

Lightweight, native Windows taskbar battery indicator with circular ring icons, multi-monitor support, mouse DPI/Hz readout, battery drain estimation, and a Windows 11 Fluent Dark popup UI.

Built primarily to show the **exact battery percentage of the KRUX Drox mechanical keyboard** (which normally only shows a rough 3-bar icon on its built-in screen) and expanded into a universal, zero-dependency monitor for wireless keyboards, mice, headsets, and gamepads.

> **Wersja polska poniżej / Polish description below** 👇

### Popup (Device List & Battery Details)
![Popup Preview](docs/popup_preview.png)

### Settings Window — 6 Battery Icon Styles, Device Auto-Detect & GitHub Updates
![Settings Appearance Preview](docs/settings_preview.png)

![Settings General & Updates Preview](docs/settings_general_preview.png)

![Settings Devices & Auto-Detect Preview](docs/settings_devices_preview.png)

![HID Scanner & Passive Listener Preview](docs/hid_scanner_preview.png)

![Settings About & GitHub Releases Updater](docs/settings_about_preview.png)

### All 6 Battery Icon Styles & Dark Context Menu
![Taskbar Battery Icon Styles](docs/icons_preview.png)

![Dark Context Menu](docs/menu_preview.png)

---

## Features

- **Native taskbar ring icons** embedded directly in the Windows 11 / 10 taskbar — automatically hidden during fullscreen games and videos.
- **Multi-monitor support** — choose which monitor's taskbar displays the icons (Monitor 1, Monitor 2, Monitor 3, or All monitors) and drag each icon horizontally to place it anywhere along the taskbar.
- **6 battery icon styles & 3 sizes** (with live taskbar preview in Settings): *Ring + Device symbol*, *Ring + %*, *Device + Bar*, *Percent + Bar*, *Horizontal Battery*, and *260° Gauge Arc + Device*, in Small / Normal / Large sizes.
- **Full Windows 11 Fluent Dark Settings window & dark monochrome context menu** — right-click any taskbar icon and choose **Settings...** to configure *General* (language, autostart, polling interval, monitor selection), *Devices* (per-device visibility toggles, clear history), *Appearance* (6 icon styles, 3 sizes, DPI/Hz hover toggle, live preview), *Notifications* (custom 20%/10%/5% thresholds, optional alert sound, test notification), and *About*.
- **Multi-language UI (13 languages + Auto)** — automatically matches your Windows display language, or choose manually in *Settings → General*: **English, Polski, Deutsch, Español, Français, Português, Italiano, Türkçe, Українська, Русский, 简体中文, 日本語, 한국어**.
- **Windows 11 Fluent Dark popup** — click any taskbar icon to open detailed battery stats for that device:
  - Estimated remaining runtime (learns your real drain rate in `%/hour` over time and stores local history in `%LOCALAPPDATA%\TaskbarBatteryMonitor\history.csv`),
  - Battery history graph,
  - Mouse **DPI**, **Polling Rate (Hz)**, and **Battery Voltage** (also shown on hover tooltip for supported mice),
  - Overview list of all connected devices (`← Wszystkie`).
- **Automatic USB / 2.4 GHz switching** — listens for Windows HID/USB device events (`WM_DEVICECHANGE`) and power resume events.
- **Low battery notifications** at 20%, 10%, and 5%.
- **One-Click Device Detector (Safe Read-Only HID Scanner)** — open *Settings → Devices → Detect device...* to scan unknown 2.4 GHz / USB receivers passively (read-only, zero firmware writes), save detected devices permanently, or copy an anonymous `VID:PID` diagnostic report in one click.
- **Optional GitHub Auto-Updates** — choose **Manual** (default — 100% offline), **Notify** (alerts when a new GitHub Release is available), or **Auto** (downloads, verifies PE header, installs, and restarts automatically) in *Settings → General*, or click **Check updates** anytime in *Settings → About*.
- **Tiny & private** — single C# file, ~220 KB compiled executable, zero external dependencies, **zero telemetry** (network is used only if you enable GitHub update checks).

---

## Supported Devices

### Tested on Real Hardware
| Device | Category | Connection | Battery % | Charging | Extra |
| --- | --- | --- | :---: | :---: | --- |
| **KRUX Drox** (`VID 0x3299`, `PID 0x2731` / `0x2736`) | Keyboard | USB-C & 2.4 GHz | ✅ | ✅ | Auto USB ↔ 2.4G switch |
| **Logitech G PRO Wireless** (`VID 0x046D`, `PID 0xC539`) | Mouse | LIGHTSPEED 2.4 GHz & USB | ✅ | ✅ | DPI, Polling Rate (Hz), Voltage |
| **ENDORFY Viro Wireless** (`VID 0x3738`, `PID 0x0072`) | Headset | 2.4 GHz dongle | ✅ | — *(hardware limit)* | Airoha RACE over HID |
| **HyperX Cloud Wireless** (`VID 0x03F0` / `0x0951`) | Headset | 2.4 GHz dongle | ✅ | ✅ | Verified on real hardware |

### Supported Protocols (Plug & Play)
- **KRUX / SPC Gear / compatible `0xFF60` keyboards** (`VID 0x3299`, `0x36B0`, `0x36B1`) — wired USB and 2.4 GHz receivers.
- **Logitech HID++ 2.0 (`VID 0x046D`)** — wireless mice, keyboards, and headsets via LIGHTSPEED, Unifying, Logi Bolt, or USB cable (Unified Battery `0x1004`, Battery Status `0x1000`, Battery Voltage `0x1001`, plus DPI `0x2201` and Report Rate `0x8060`/`0x8061`).
- **Airoha RACE 2.4 GHz headsets (`UsagePage 0xFF13`, Reports `0x06`/`0x07`)** — ENDORFY Viro Wireless, HyperX Cloud III Wireless, Audeze Maxwell, Skullcandy PLYR, Alienware AW920H, and compatible Airoha dongles.
- **HyperX Wireless headsets (`VID 0x03F0` / `0x0951`)** — Cloud III Wireless, Cloud III S Wireless, Cloud Alpha Wireless, Cloud II Wireless (HP & Kingston revisions), Cloud Flight.
- **Razer Wireless mice & keyboards (`VID 0x1532`)** — 90-byte Razer HID feature protocol (battery, charging, DPI, polling rate).
- **Redragon & CompX/Areson/Telink 2.4 GHz / 8K mice & keyboards (`VID 0x25A7` / `0x3554` / `0x373B` / `0x248A`)** — overlapped 17-byte `GetPower` (`0x08`/`0x09`) protocol (e.g., Redragon M998-ULT, M916 Pro, M915, M913, M693, M811, AULA, Attack Shark, VGN/VXE).
- **Universal USB HID Battery (`UsagePage 0x0085` & `0x0006` Usage `0x20`)** — automatic read-only support for any standards-compliant wireless HID mouse, keyboard, headset, or gamepad.
- **Custom Learned HID Devices** — one-time detection saved locally via *Settings → Devices → Detect device...*.
- **Bluetooth LE & Classic devices (Windows PnP Battery)** — any Bluetooth headphones, speakers, mice, keyboards, and gamepads (e.g., Xbox Wireless Controller, Sony, JBL, Soundcore, Redragon BT keyboards/mice) that report battery to Windows.

> **Note:** Devices are discovered automatically. Protocols other than the three tested models above are implemented from public protocol documentation and may vary across firmware revisions — feel free to open an Issue or PR if your model needs an adjustment.

---

## Download or Build From Source

### Option 1: Download Prebuilt Binary
Download `TaskbarBatteryMonitor.exe` from the **[Releases](../../releases)** page and run it.

*(Because the binary is unsigned, Windows SmartScreen may show a warning on first launch. You can inspect the single source file and compile it yourself in 2 seconds using Option 2.)*

### Option 2: Build Yourself (No Visual Studio Needed)
Requires only Windows 10 or Windows 11 (uses the built-in .NET Framework 4 C# compiler `csc.exe`):

1. Clone or download this repository.
2. Double-click **`build.bat`** (or run it from Command Prompt).
3. Run the generated **`TaskbarBatteryMonitor.exe`**.

### Quick CLI Diagnostic Test
To test device detection in a terminal, compile with `/target:exe` and run:
```bat
TaskbarBatteryMonitor.exe --test
```

---

## Usage

- **Left-click** any taskbar icon → opens the detailed battery card (remaining time, drain rate, DPI/Hz, battery history chart). Click **`← Wszystkie`** for the full device list.
- **Right-click** any taskbar icon → opens the dark monochrome menu to launch **Settings...** (full Windows 11 Fluent Settings window), refresh immediately, switch taskbar monitors, or exit.
- **Drag** any icon left or right along the taskbar (with left mouse button) to customize its exact position per monitor.

---

## Opis po polsku 🇵🇱

Lekka aplikacja na pasek zadań Windows 11 / 10 pokazująca dokładny procent baterii klawiatury **KRUX Drox** (po kablu USB i przez odbiornik 2.4 GHz) oraz innych bezprzewodowych urządzeń — m.in. myszek **Logitech** (wraz z **DPI i Hz** po najechaniu), słuchawek **ENDORFY Viro Wireless**, **HyperX** (Cloud Alpha / Cloud II / Cloud III / Cloud Flight), urządzeń **Razer**, **Redragon** oraz praktycznie każdego sprzętu **Bluetooth** (słuchawki, myszki, klawiatury, pady Xbox).

### Najważniejsze funkcje:
- **Dokładny procent baterii KRUX Drox** na pasku zadań (zamiast 3-stopniowej ikonki na ekranie klawiatury) z automatycznym przełączaniem między kablem USB a trybem 2.4 GHz.
- **Wybór dowolnego monitora** (prawy przycisk myszy → *Monitor (pasek zadań)*) oraz możliwość przeciągania ikon myszką wzdłuż paska zadań.
- **Nowoczesne okno w stylu Windows 11 (tryb ciemny)** — kliknięcie ikony pokazuje szacowany czas pracy baterii, tempo zużycia (`%/godz.`), wykres historii baterii oraz parametry myszki (DPI, Hz, napięcie).
- **Ciemne menu kontekstowe i pełne okno Ustawień** — kliknięcie prawym przyciskiem otwiera minimalistyczne czarno-białe menu z dostępem do okna ustawień (*Ogólne*, *Urządzenia*, *Wygląd* z wyborem 6 stylów i 3 rozmiarów ikon, *Powiadomienia*, *O aplikacji*).
- **Wybór języka (13 języków + Auto)** — aplikacja automatycznie wykrywa język Windows lub pozwala ręcznie przełączyć interfejs (*Polski, English, Deutsch, Español, Français, Português, Italiano, Türkçe, Українська, Русский, 简体中文, 日本語, 한국어*).
- **Jednorazowy Skaner HID („Wykryj urządzenie…”):** w *Ustawienia → Urządzenia* możesz bezpiecznie przeskanować nieznane odbiorniki 2.4 GHz / USB w trybie tylko do odczytu, zapisać profil na stałe lub skopiować anonimowy raport `VID:PID`.
- **Opcjonalne aktualizacje z GitHuba:** w *Ustawienia → Ogólne* wybierz tryb **Ręcznie** (domyślnie bez połączenia z siecią), **Powiadom** lub **Auto** — program sam pobierze nowe wydania z GitHub Releases.
- **Własna kompilacja w 2 sekundy:** wystarczy uruchomić `build.bat` (nie wymaga instalowania Visual Studio ani żadnych bibliotek).
- **Pełna prywatność:** zero telemetrii; internet jest używany wyłącznie wtedy, gdy sam włączysz sprawdzanie aktualizacji na GitHubie.

---

## Credits & Protocol References

Protocol support was built using open documentation and community research, including:
- Logitech HID++ 2.0 specification
- Airoha RACE over HID specification
- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (HyperX headset HID protocols)
- [open-battery](https://github.com/wachi35676/open-battery) (ENDORFY Viro Wireless / Airoha & Logitech voltage curves)

---

## Disclaimer & Legal Notice

- This is an **independent, unofficial open-source project**. It is **not** affiliated with, endorsed by, or sponsored by KRUX, ENDORFY / Cooling.pl, Logitech, HyperX / HP, Razer, Redragon, or any other hardware manufacturer.
- All product names, trademarks, and registered trademarks are the property of their respective owners and are used strictly for identification and compatibility purposes.
- This software only performs read-only HID/PnP battery queries — it does **not** flash firmware or modify device settings. Provided "AS IS" under the [MIT License](LICENSE).
