// Uniwersalny monitor baterii na pasku zadan Windows (wiele monitorow, wiele marek):
//   - Bluetooth LE / Classic (Windows PnP DEVPKEY_Bluetooth_Battery — sluchawki, myszki, klawiatury, pady)
//   - Logitech HID++ 2.0 (wszystkie myszki, klawiatury, sluchawki: Unifying / Bolt / LIGHTSPEED / USB + DPI i Hz)
//   - KRUX / SPC Gear / ODM 0xFF60 (m.in. KRUX Drox USB & 2.4G)
//   - Airoha RACE 0xFF13 (m.in. ENDORFY Viro Wireless, Audeze Maxwell, Skullcandy PLYR, HyperX Cloud III itp.)
//   - Razer HID Feature Report (bezprzewodowe myszki i klawiatury Razer + DPI i Hz)
//   - SteelSeries HID (sluchawki Arctis Nova / Arctis 7)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: System.Reflection.AssemblyTitle("Taskbar Battery Monitor")]
[assembly: System.Reflection.AssemblyVersion("3.4.0.0")]

namespace TaskbarBatteryMonitor
{
    internal enum DeviceKind
    {
        Keyboard = 0,
        Mouse = 1,
        Headset = 2,
        Gamepad = 3
    }

    internal enum IconStyle
    {
        RingDevice = 0,
        RingPercent = 1,
        DeviceBar = 2,
        PercentBar = 3,
        BatteryHorizontal = 4,
        GaugeArc = 5
    }

    internal sealed class LangOption
    {
        public readonly string Code;
        public readonly string DisplayName;
        public LangOption(string code, string name) { Code = code; DisplayName = name; }
    }

    internal static class L10n
    {
        public static readonly LangOption[] Options =
        {
            new LangOption("auto", "Auto (Windows)"),
            new LangOption("en", "English"),
            new LangOption("pl", "Polski"),
            new LangOption("de", "Deutsch"),
            new LangOption("es", "Español"),
            new LangOption("fr", "Français"),
            new LangOption("pt", "Português"),
            new LangOption("it", "Italiano"),
            new LangOption("tr", "Türkçe"),
            new LangOption("uk", "Українська"),
            new LangOption("ru", "Русский"),
            new LangOption("zh", "简体中文"),
            new LangOption("ja", "日本語"),
            new LangOption("ko", "한국어")
        };

        static readonly Dictionary<string, Dictionary<string, string>> Dict = BuildDictionaries();
        public static string SelectedCode { get; private set; }
        public static string ActiveCode { get; private set; }

        static L10n()
        {
            SetLanguage("auto");
        }

        public static void SetLanguage(string code)
        {
            if (string.IsNullOrEmpty(code)) code = "auto";
            code = code.ToLowerInvariant();
            SelectedCode = code;
            if (code == "auto")
            {
                string sys = "en";
                try { sys = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant(); } catch { }
                ActiveCode = Dict.ContainsKey(sys) ? sys : "en";
            }
            else
            {
                ActiveCode = Dict.ContainsKey(code) ? code : "en";
            }
        }

        public static string GetDisplayName(string code)
        {
            foreach (var o in Options)
                if (string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase)) return o.DisplayName;
            return "Auto (Windows)";
        }

        public static string T(string key)
        {
            Dictionary<string, string> lang;
            string val;
            if (Dict.TryGetValue(ActiveCode, out lang) && lang.TryGetValue(key, out val)) return val;
            if (Dict["en"].TryGetValue(key, out val)) return val;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            try
            {
                var ci = (ActiveCode == "en" || ActiveCode == "zh" || ActiveCode == "ja" || ActiveCode == "ko")
                    ? System.Globalization.CultureInfo.InvariantCulture
                    : System.Globalization.CultureInfo.CurrentCulture;
                return string.Format(ci, T(key), args);
            }
            catch { return T(key); }
        }

        static Dictionary<string, Dictionary<string, string>> BuildDictionaries()
        {
            var all = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            all["en"] = new Dictionary<string, string>
            {
                { "checking", "checking..." },
                { "tray_checking", "Device batteries: checking..." },
                { "sleeping_off", "Sleeping / off" },
                { "last_read", "Last reading: {0:HH:mm}" },
                { "usb_cable", "USB cable" },
                { "mode_24g", "2.4 GHz mode" },
                { "charging_dot", " • charging" },
                { "charging", "Charging" },
                { "battery", "Battery" },
                { "connected_power", "Connected to power" },
                { "battery_power", "On battery power" },
                { "disconnected", "Disconnected" },
                { "turn_on_headset", "Turn on headset" },
                { "check_conn", "Check connection" },
                { "no_data", "No data" },
                { "no_reading", "No reading" },
                { "full", "Full" },
                { "fully_charged", "Fully charged" },
                { "connected_charger", "Connected to charger" },
                { "to_100", "{0} to 100%" },
                { "rate_chg_meas", "Charging: +{0:0.0}% / h" },
                { "rate_chg_est", "Charge estimate • learning rate" },
                { "rate_drain_meas", "Drain: -{0:0.0}% / h" },
                { "rate_drain_est", "Est. -{0:0.0}% / h (learning)" },
                { "under_5m", "under 5 min" },
                { "u_min", "min" },
                { "u_hr", "h" },
                { "u_day", "d" },
                { "mon_fmt", "Monitor {0} ({1}{2}, {3}×{4})" },
                { "mon_primary", "primary" },
                { "mon_left", "left" },
                { "mon_right", "right" },
                { "mon_top", "top" },
                { "mon_bottom", "bottom" },
                { "mon_portrait", ", portrait" },
                { "popup_title", "Device battery" },
                { "no_devices", "No devices detected" },
                { "sleeping_low", "sleeping" },
                { "sleeping_cap", "Sleeping" },
                { "sleeping_last", "Sleeping • last {0:HH:mm}" },
                { "popup_footer", "Click a device to view usage & runtime" },
                { "back_all", "←  All" },
                { "lbl_poll", "Polling rate" },
                { "lbl_volt", "Voltage" },
                { "lbl_conn", "Connection" },
                { "lbl_power", "Power" },
                { "lbl_read", "Reading" },
                { "hist_title", "Battery level history" },
                { "hist_session", "current session" },
                { "hist_hrs", "last {0:0} h" },
                { "hist_min", "last {0:0} min" },
                { "on", "On" },
                { "off", "Off" },
                { "preview_lbl", "Taskbar preview:" },
                { "win_title", "Taskbar Battery Monitor — Settings" },
                { "ver_prefix", "Version " },
                { "nav_general", "General" },
                { "nav_devices", "Devices" },
                { "nav_appearance", "Appearance" },
                { "nav_notifications", "Notifications" },
                { "nav_about", "About" },
                { "gen_sub", "App behavior, language, startup and taskbar selection" },
                { "lang_title", "Language" },
                { "lang_sub", "Interface language (Auto follows Windows)" },
                { "auto_title", "Start with Windows" },
                { "auto_sub", "Automatically run the monitor in the background at sign-in" },
                { "poll_title", "Refresh interval" },
                { "poll_sub", "How often to poll devices for battery status" },
                { "click_title", "Taskbar icon click" },
                { "click_sub", "Open device details directly or show all devices" },
                { "click_detail", "Details" },
                { "click_list", "List" },
                { "tray_title", "Show system tray icon" },
                { "tray_sub", "Extra icon next to the clock in the notification area" },
                { "mon_card", "Taskbar monitor" },
                { "all_monitors", "All monitors" },
                { "drag_hint", "Tip: drag icons horizontally along the taskbar." },
                { "reset_pos", "Reset positions" },
                { "dev_sub", "Manage detected devices shown on the taskbar" },
                { "btn_refresh_dev", "Refresh devices" },
                { "btn_clear_hist", "Clear battery history" },
                { "hist_cleared", "History cleared" },
                { "empty_dev_title", "No active wireless devices detected" },
                { "empty_dev_sub", "Turn on your device or plug in the 2.4 GHz / Bluetooth receiver and click Refresh." },
                { "app_sub", "Choose the style and size of battery icons on the taskbar" },
                { "style_title", "Battery icon style" },
                { "style_sub", "Click any style — taskbar icons update immediately" },
                { "st_ring_dev", "Ring + symbol" },
                { "st_ring_pct", "Ring + %" },
                { "st_dev_bar", "Symbol + bar" },
                { "st_pct_bar", "Percent + bar" },
                { "st_batt_h", "Horizontal battery" },
                { "st_gauge", "Gauge arc" },
                { "size_title", "Icon size" },
                { "size_sub", "Size of battery icons drawn on the taskbar" },
                { "sz_small", "Small" },
                { "sz_normal", "Normal" },
                { "sz_large", "Large" },
                { "dpihz_title", "DPI & Hz on mouse hover" },
                { "dpihz_sub", "Show live DPI and polling rate (Hz) in mouse tooltip" },
                { "not_sub", "Windows system alerts when battery runs low" },
                { "not_en_title", "Low battery notifications" },
                { "not_en_sub", "Show a Windows warning when a device needs charging" },
                { "thr_title", "Warning thresholds" },
                { "thr_20", "Warn at 20% battery (low)" },
                { "thr_10", "Warn at 10% battery (very low)" },
                { "thr_5", "Warn at 5% battery (critical)" },
                { "snd_title", "Notification sound" },
                { "snd_sub", "Play a short system chime with the alert" },
                { "test_title", "Test notification" },
                { "test_sub", "Preview how a Windows alert looks" },
                { "btn_send_test", "Send test" },
                { "about_sub", "App info, supported protocols and license" },
                { "about_meta", "Version {0}  •  Author: FLank23  •  MIT License" },
                { "about_tag", "Lightweight wireless device battery monitor for the Windows taskbar." },
                { "proto_title", "Supported brands & protocols" },
                { "proto_1", "•  KRUX / SPC Gear (0xFF60) — e.g. KRUX Drox (USB & 2.4 GHz)" },
                { "proto_2", "•  Logitech HID++ 2.0 — LIGHTSPEED, Bolt, Unifying + live DPI & Hz" },
                { "proto_3", "•  ENDORFY / Airoha RACE (0xFF13) — e.g. Viro Wireless, Cloud III" },
                { "proto_4", "•  HyperX Wireless, Razer (HID + DPI/Hz), Redragon / CompX" },
                { "proto_5", "•  Windows Bluetooth — headsets, mice, keyboards & gamepads" },
                { "priv_title", "Privacy & optimization" },
                { "priv_body", "Runs 100% locally with zero internet access and zero telemetry. Battery history is stored only locally on your PC." },
                { "menu_settings", "Settings..." },
                { "menu_refresh", "Refresh now" },
                { "menu_monitor", "Monitor (taskbar)" },
                { "menu_reset", "Reset taskbar positions" },
                { "menu_exit", "Exit" },
                { "menu_chg", " (charging)" },
                { "menu_slp", " (sleeping)" },
                { "menu_noresp", "no response" },
                { "tip_slp", "{0}: {1}% (sleeping, last {2:HH:mm})" },
                { "tip_off", "{0}: off / no response" },
                { "tip_live", "{0}: {1}%{2} ({3})" },
                { "tip_chg", " - charging" },
                { "warn_title", "{0} - low battery" },
                { "warn_body", "{0}% remaining. Connect charger." },
                { "warn_test", "Low battery notifications are working properly." }
            };

            all["pl"] = new Dictionary<string, string>
            {
                { "checking", "sprawdzam..." },
                { "tray_checking", "Baterie urządzeń: sprawdzam..." },
                { "sleeping_off", "Uśpione / wyłączone" },
                { "last_read", "Ostatni odczyt: {0:HH:mm}" },
                { "usb_cable", "Kabel USB" },
                { "mode_24g", "Tryb 2.4 GHz" },
                { "charging_dot", " • ładowanie" },
                { "charging", "Ładowanie" },
                { "battery", "Bateria" },
                { "connected_power", "Podłączone do zasilania" },
                { "battery_power", "Zasilanie bateryjne" },
                { "disconnected", "Brak połączenia" },
                { "turn_on_headset", "Włącz słuchawki" },
                { "check_conn", "Sprawdź połączenie" },
                { "no_data", "Brak danych" },
                { "no_reading", "Brak odczytu" },
                { "full", "Pełna" },
                { "fully_charged", "W pełni naładowana" },
                { "connected_charger", "Podłączona do ładowania" },
                { "to_100", "{0} do 100%" },
                { "rate_chg_meas", "Ładowanie: +{0:0.0}% / godz." },
                { "rate_chg_est", "Szacunek ładowania • uczy się tempa" },
                { "rate_drain_meas", "Zużycie: -{0:0.0}% / godz." },
                { "rate_drain_est", "Szac. -{0:0.0}% / godz. (uczy się zużycia)" },
                { "under_5m", "poniżej 5 min" },
                { "u_min", "min" },
                { "u_hr", "godz." },
                { "u_day", "dni" },
                { "mon_fmt", "Monitor {0} ({1}{2}, {3}×{4})" },
                { "mon_primary", "główny" },
                { "mon_left", "lewy" },
                { "mon_right", "prawy" },
                { "mon_top", "górny" },
                { "mon_bottom", "dolny" },
                { "mon_portrait", ", pionowy" },
                { "popup_title", "Bateria urządzeń" },
                { "no_devices", "Brak wykrytych urządzeń" },
                { "sleeping_low", "uśpione" },
                { "sleeping_cap", "Uśpione" },
                { "sleeping_last", "Uśpione • ost. {0:HH:mm}" },
                { "popup_footer", "Kliknij urządzenie, aby zobaczyć zużycie i czas pracy" },
                { "back_all", "←  Wszystkie" },
                { "lbl_poll", "Odświeżanie" },
                { "lbl_volt", "Napięcie" },
                { "lbl_conn", "Połączenie" },
                { "lbl_power", "Zasilanie" },
                { "lbl_read", "Odczyt" },
                { "hist_title", "Historia poziomu baterii" },
                { "hist_session", "bieżąca sesja" },
                { "hist_hrs", "ostatnie {0:0} godz." },
                { "hist_min", "ostatnie {0:0} min" },
                { "on", "Wł." },
                { "off", "Wył." },
                { "preview_lbl", "Podgląd paska zadań:" },
                { "win_title", "Taskbar Battery Monitor — Ustawienia" },
                { "ver_prefix", "Wersja " },
                { "nav_general", "Ogólne" },
                { "nav_devices", "Urządzenia" },
                { "nav_appearance", "Wygląd" },
                { "nav_notifications", "Powiadomienia" },
                { "nav_about", "O aplikacji" },
                { "gen_sub", "Zachowanie aplikacji, język, uruchamianie i wybór paska zadań" },
                { "lang_title", "Język aplikacji" },
                { "lang_sub", "Język interfejsu (Auto wykrywa język Windows)" },
                { "auto_title", "Uruchamiaj razem z Windows" },
                { "auto_sub", "Automatycznie startuj monitor w tle po zalogowaniu" },
                { "poll_title", "Częstotliwość odświeżania" },
                { "poll_sub", "Co ile sekund sprawdzać poziom baterii urządzeń" },
                { "click_title", "Kliknięcie ikony na pasku" },
                { "click_sub", "Otwieraj od razu szczegóły urządzenia lub listę wszystkich" },
                { "click_detail", "Szczegóły" },
                { "click_list", "Lista" },
                { "tray_title", "Pokaż ikonę w zasobniku (tray)" },
                { "tray_sub", "Dodatkowa ikona obok zegara w obszarze powiadomień" },
                { "mon_card", "Monitor paska zadań" },
                { "all_monitors", "Wszystkie monitory" },
                { "drag_hint", "Wskazówka: ikony można przesuwać myszką wzdłuż paska." },
                { "reset_pos", "Resetuj pozycje" },
                { "dev_sub", "Zarządzaj wykrytym sprzętem widocznym na pasku zadań" },
                { "btn_refresh_dev", "Odśwież urządzenia" },
                { "btn_clear_hist", "Wyczyść historię baterii" },
                { "hist_cleared", "Historia wyczyszczona" },
                { "empty_dev_title", "Nie wykryto aktywnych urządzeń bezprzewodowych" },
                { "empty_dev_sub", "Włącz urządzenie lub podłącz odbiornik 2.4 GHz / Bluetooth i kliknij Odśwież." },
                { "app_sub", "Wybierz styl i rozmiar ikon baterii na pasku zadań" },
                { "style_title", "Styl ikony poziomu baterii" },
                { "style_sub", "Kliknij dowolny wariant — ikony na pasku zmienią się natychmiast" },
                { "st_ring_dev", "Pierścień + symbol" },
                { "st_ring_pct", "Pierścień + %" },
                { "st_dev_bar", "Symbol + pasek" },
                { "st_pct_bar", "Procent + pasek" },
                { "st_batt_h", "Bateria pozioma" },
                { "st_gauge", "Łuk + symbol" },
                { "size_title", "Rozmiar ikony" },
                { "size_sub", "Wielkość ikon baterii rysowanych na pasku zadań" },
                { "sz_small", "Mały" },
                { "sz_normal", "Normalny" },
                { "sz_large", "Duży" },
                { "dpihz_title", "DPI i Hz po najechaniu myszką" },
                { "dpihz_sub", "Wyświetla aktywne DPI oraz odświeżanie (Hz) w dymku myszki" },
                { "not_sub", "Alerty systemowe Windows przy niskim poziomie baterii" },
                { "not_en_title", "Powiadomienia o niskim stanie baterii" },
                { "not_en_sub", "Pokazuj ostrzeżenie Windows, gdy bateria wymaga ładowania" },
                { "thr_title", "Progi ostrzegawcze" },
                { "thr_20", "Ostrzegaj przy 20% baterii (niski poziom)" },
                { "thr_10", "Ostrzegaj przy 10% baterii (bardzo niski)" },
                { "thr_5", "Ostrzegaj przy 5% baterii (krytyczny)" },
                { "snd_title", "Sygnał dźwiękowy alertu" },
                { "snd_sub", "Odtwórz krótki dźwięk systemowy razem z powiadomieniem" },
                { "test_title", "Test powiadomienia" },
                { "test_sub", "Wyświetl przykładowy komunikat w systemie Windows" },
                { "btn_send_test", "Wyślij test" },
                { "about_sub", "Informacje o programie, obsługiwanych protokołach i licencji" },
                { "about_meta", "Wersja {0}  •  Autor: FLank23  •  Licencja MIT" },
                { "about_tag", "Lekki monitor baterii urządzeń bezprzewodowych na pasek zadań Windows." },
                { "proto_title", "Obsługiwane marki i protokoły" },
                { "proto_1", "•  KRUX / SPC Gear (0xFF60) — m.in. KRUX Drox (USB i 2.4 GHz)" },
                { "proto_2", "•  Logitech HID++ 2.0 — LIGHTSPEED, Bolt, Unifying + live DPI i Hz" },
                { "proto_3", "•  ENDORFY / Airoha RACE (0xFF13) — m.in. Viro Wireless, Cloud III" },
                { "proto_4", "•  HyperX Wireless, Razer (HID + DPI/Hz), Redragon / CompX" },
                { "proto_5", "•  Windows Bluetooth — słuchawki, myszki, klawiatury i pady" },
                { "priv_title", "Prywatność i optymalizacja" },
                { "priv_body", "Program działa w 100% lokalnie bez połączenia z siecią i bez telemetrii. Historia baterii jest przechowywana wyłącznie lokalnie na Twoim komputerze." },
                { "menu_settings", "Ustawienia..." },
                { "menu_refresh", "Odśwież teraz" },
                { "menu_monitor", "Monitor (pasek zadań)" },
                { "menu_reset", "Resetuj pozycje na pasku" },
                { "menu_exit", "Zamknij" },
                { "menu_chg", " (ładowanie)" },
                { "menu_slp", " (uśpione)" },
                { "menu_noresp", "brak odpowiedzi" },
                { "tip_slp", "{0}: {1}% (uśpione, ost. {2:HH:mm})" },
                { "tip_off", "{0}: wyłączone / brak odpowiedzi" },
                { "tip_live", "{0}: {1}%{2} ({3})" },
                { "tip_chg", " - ładowanie" },
                { "warn_title", "{0} - niski poziom baterii" },
                { "warn_body", "Zostało {0}%. Podłącz ładowanie." },
                { "warn_test", "Powiadomienia o niskim stanie baterii działają prawidłowo." }
            };

            all["de"] = new Dictionary<string, string>
            {
                { "checking", "prüfe..." }, { "tray_checking", "Geräteakkus: prüfe..." }, { "sleeping_off", "Ruhezustand / Aus" },
                { "last_read", "Letzter Wert: {0:HH:mm}" }, { "usb_cable", "USB-Kabel" }, { "mode_24g", "2,4-GHz-Modus" },
                { "charging_dot", " • lädt" }, { "charging", "Lädt" }, { "battery", "Akku" }, { "connected_power", "Am Ladegerät" },
                { "battery_power", "Akkubetrieb" }, { "disconnected", "Getrennt" }, { "turn_on_headset", "Headset einschalten" },
                { "check_conn", "Verbindung prüfen" }, { "no_data", "Keine Daten" }, { "no_reading", "Kein Messwert" },
                { "full", "Voll" }, { "fully_charged", "Vollständig geladen" }, { "connected_charger", "Wird geladen" },
                { "to_100", "{0} bis 100%" }, { "rate_chg_meas", "Laden: +{0:0.0}% / Std." }, { "rate_chg_est", "Ladeschätzung • lernt Rate" },
                { "rate_drain_meas", "Verbrauch: -{0:0.0}% / Std." }, { "rate_drain_est", "Gesch. -{0:0.0}% / Std. (lernt)" },
                { "under_5m", "unter 5 Min." }, { "u_min", "Min." }, { "u_hr", "Std." }, { "u_day", "T." },
                { "mon_primary", "primär" }, { "mon_left", "links" }, { "mon_right", "rechts" }, { "mon_top", "oben" }, { "mon_bottom", "unten" }, { "mon_portrait", ", Hochformat" },
                { "popup_title", "Geräteakkus" }, { "no_devices", "Keine Geräte erkannt" }, { "sleeping_low", "Ruhezustand" }, { "sleeping_cap", "Ruhezustand" },
                { "sleeping_last", "Ruhezustand • {0:HH:mm}" }, { "popup_footer", "Gerät anklicken für Verbrauch & Laufzeit" }, { "back_all", "←  Alle" },
                { "lbl_poll", "Abfragerate" }, { "lbl_volt", "Spannung" }, { "lbl_conn", "Verbindung" }, { "lbl_power", "Strom" }, { "lbl_read", "Messung" },
                { "hist_title", "Akkustand-Verlauf" }, { "hist_session", "aktuelle Sitzung" }, { "hist_hrs", "letzte {0:0} Std." }, { "hist_min", "letzte {0:0} Min." },
                { "on", "Ein" }, { "off", "Aus" }, { "preview_lbl", "Taskleisten-Vorschau:" }, { "win_title", "Taskbar Battery Monitor — Einstellungen" }, { "ver_prefix", "Version " },
                { "nav_general", "Allgemein" }, { "nav_devices", "Geräte" }, { "nav_appearance", "Darstellung" }, { "nav_notifications", "Meldungen" }, { "nav_about", "Info" },
                { "gen_sub", "Verhalten, Sprache, Autostart und Taskleiste" }, { "lang_title", "Sprache" }, { "lang_sub", "Anzeigesprache (Auto nutzt Windows-Sprache)" },
                { "auto_title", "Mit Windows starten" }, { "auto_sub", "Monitor beim Anmelden automatisch im Hintergrund starten" },
                { "poll_title", "Aktualisierungsintervall" }, { "poll_sub", "Wie oft der Akkustand abgefragt wird" },
                { "click_title", "Klick auf Taskleisten-Symbol" }, { "click_sub", "Direkt Details öffnen oder alle Geräte anzeigen" }, { "click_detail", "Details" }, { "click_list", "Liste" },
                { "tray_title", "Infobereich-Symbol anzeigen" }, { "tray_sub", "Zusätzliches Symbol neben der Uhr" },
                { "mon_card", "Taskleisten-Monitor" }, { "all_monitors", "Alle Monitore" }, { "drag_hint", "Tipp: Symbole lassen sich auf der Taskleiste verschieben." }, { "reset_pos", "Positionen zurücksetzen" },
                { "dev_sub", "Erkannte Geräte auf der Taskleiste verwalten" }, { "btn_refresh_dev", "Geräte aktualisieren" }, { "btn_clear_hist", "Verlauf löschen" }, { "hist_cleared", "Verlauf gelöscht" },
                { "empty_dev_title", "Keine aktiven kabellosen Geräte erkannt" }, { "empty_dev_sub", "Gerät einschalten oder Empfänger anschließen und aktualisieren." },
                { "app_sub", "Stil und Größe der Akkusymbole anpassen" }, { "style_title", "Akkusymbol-Stil" }, { "style_sub", "Variante anklicken — Taskleiste wird sofort aktualisiert" },
                { "st_ring_dev", "Ring + Symbol" }, { "st_ring_pct", "Ring + %" }, { "st_dev_bar", "Symbol + Balken" }, { "st_pct_bar", "Prozent + Balken" }, { "st_batt_h", "Batterie horizontal" }, { "st_gauge", "Bogen + Symbol" },
                { "size_title", "Symbolgröße" }, { "size_sub", "Größe der Akkusymbole auf der Taskleiste" }, { "sz_small", "Klein" }, { "sz_normal", "Normal" }, { "sz_large", "Groß" },
                { "dpihz_title", "DPI & Hz beim Überfahren" }, { "dpihz_sub", "Zeigt DPI und Abtastrate (Hz) im Maus-Tooltip" },
                { "not_sub", "Windows-Warnungen bei niedrigem Akkustand" }, { "not_en_title", "Akkuwarnungen" }, { "not_en_sub", "Warnung anzeigen, wenn ein Gerät geladen werden muss" },
                { "thr_title", "Warnschwellen" }, { "thr_20", "Warnung bei 20% Akku (niedrig)" }, { "thr_10", "Warnung bei 10% Akku (sehr niedrig)" }, { "thr_5", "Warnung bei 5% Akku (kritisch)" },
                { "snd_title", "Warnton" }, { "snd_sub", "Kurzen Systemton bei Warnung abspielen" }, { "test_title", "Testbenachrichtigung" }, { "test_sub", "Vorschau einer Windows-Warnmeldung" }, { "btn_send_test", "Test senden" },
                { "about_sub", "Programminfos, unterstützte Protokolle und Lizenz" }, { "about_meta", "Version {0}  •  Autor: FLank23  •  MIT-Lizenz" },
                { "about_tag", "Schlanker Akkumonitor für kabellose Geräte in der Windows-Taskleiste." }, { "proto_title", "Unterstützte Marken & Protokolle" },
                { "priv_title", "Datenschutz & Leistung" }, { "priv_body", "Läuft zu 100% lokal ohne Internetzugang und ohne Telemetrie. Der Akkuverlauf wird nur lokal gespeichert." },
                { "menu_settings", "Einstellungen..." }, { "menu_refresh", "Jetzt aktualisieren" }, { "menu_monitor", "Monitor (Taskleiste)" }, { "menu_reset", "Positionen zurücksetzen" }, { "menu_exit", "Beenden" },
                { "menu_chg", " (lädt)" }, { "menu_slp", " (Ruhezustand)" }, { "menu_noresp", "keine Antwort" },
                { "tip_slp", "{0}: {1}% (Ruhezustand, {2:HH:mm})" }, { "tip_off", "{0}: aus / keine Antwort" }, { "tip_chg", " - lädt" },
                { "warn_title", "{0} - schwacher Akku" }, { "warn_body", "Noch {0}%. Bitte Ladegerät anschließen." }, { "warn_test", "Akkuwarnungen funktionieren einwandfrei." }
            };

            all["es"] = new Dictionary<string, string>
            {
                { "checking", "comprobando..." }, { "tray_checking", "Baterías: comprobando..." }, { "sleeping_off", "En reposo / apagado" },
                { "last_read", "Última lectura: {0:HH:mm}" }, { "usb_cable", "Cable USB" }, { "mode_24g", "Modo 2.4 GHz" },
                { "charging_dot", " • cargando" }, { "charging", "Cargando" }, { "battery", "Batería" }, { "connected_power", "Conectado a corriente" },
                { "battery_power", "Con batería" }, { "disconnected", "Desconectado" }, { "turn_on_headset", "Enciende los auriculares" },
                { "check_conn", "Comprueba la conexión" }, { "no_data", "Sin datos" }, { "no_reading", "Sin lectura" },
                { "full", "Llena" }, { "fully_charged", "Carga completa" }, { "connected_charger", "Conectado al cargador" },
                { "to_100", "{0} hasta 100%" }, { "rate_chg_meas", "Carga: +{0:0.0}% / h" }, { "rate_chg_est", "Estimación de carga • aprendiendo" },
                { "rate_drain_meas", "Consumo: -{0:0.0}% / h" }, { "rate_drain_est", "Est. -{0:0.0}% / h (aprendiendo)" },
                { "under_5m", "menos de 5 min" }, { "u_min", "min" }, { "u_hr", "h" }, { "u_day", "d" },
                { "mon_primary", "principal" }, { "mon_left", "izquierdo" }, { "mon_right", "derecho" }, { "mon_top", "superior" }, { "mon_bottom", "inferior" }, { "mon_portrait", ", vertical" },
                { "popup_title", "Batería de dispositivos" }, { "no_devices", "No se detectaron dispositivos" }, { "sleeping_low", "reposo" }, { "sleeping_cap", "En reposo" },
                { "sleeping_last", "En reposo • {0:HH:mm}" }, { "popup_footer", "Haz clic en un dispositivo para ver detalles" }, { "back_all", "←  Todos" },
                { "lbl_poll", "Frecuencia" }, { "lbl_volt", "Voltaje" }, { "lbl_conn", "Conexión" }, { "lbl_power", "Energía" }, { "lbl_read", "Lectura" },
                { "hist_title", "Historial de batería" }, { "hist_session", "sesión actual" }, { "hist_hrs", "últimas {0:0} h" }, { "hist_min", "últimos {0:0} min" },
                { "on", "Sí" }, { "off", "No" }, { "preview_lbl", "Vista previa:" }, { "win_title", "Taskbar Battery Monitor — Ajustes" }, { "ver_prefix", "Versión " },
                { "nav_general", "General" }, { "nav_devices", "Dispositivos" }, { "nav_appearance", "Apariencia" }, { "nav_notifications", "Alertas" }, { "nav_about", "Acerca de" },
                { "gen_sub", "Idioma, inicio automático y barra de tareas" }, { "lang_title", "Idioma" }, { "lang_sub", "Idioma de la interfaz (Auto usa Windows)" },
                { "auto_title", "Iniciar con Windows" }, { "auto_sub", "Ejecutar automáticamente al iniciar sesión" },
                { "poll_title", "Intervalo de actualización" }, { "poll_sub", "Cada cuántos segundos consultar la batería" },
                { "click_title", "Clic en icono de la barra" }, { "click_sub", "Abrir detalles del dispositivo o lista completa" }, { "click_detail", "Detalles" }, { "click_list", "Lista" },
                { "tray_title", "Mostrar icono en la bandeja" }, { "tray_sub", "Icono adicional junto al reloj" },
                { "mon_card", "Monitor de barra de tareas" }, { "all_monitors", "Todos los monitores" }, { "drag_hint", "Consejo: arrastra los iconos a lo largo de la barra." }, { "reset_pos", "Restablecer" },
                { "dev_sub", "Gestiona los dispositivos mostrados en la barra" }, { "btn_refresh_dev", "Actualizar" }, { "btn_clear_hist", "Borrar historial" }, { "hist_cleared", "Historial borrado" },
                { "empty_dev_title", "No hay dispositivos inalámbricos activos" }, { "empty_dev_sub", "Enciende tu dispositivo o conecta el receptor y pulsa Actualizar." },
                { "app_sub", "Elige el estilo y tamaño de los iconos de batería" }, { "style_title", "Estilo del icono de batería" }, { "style_sub", "Haz clic en un estilo — se aplica al instante" },
                { "st_ring_dev", "Anillo + icono" }, { "st_ring_pct", "Anillo + %" }, { "st_dev_bar", "Icono + barra" }, { "st_pct_bar", "Porcentaje + barra" }, { "st_batt_h", "Batería horizontal" }, { "st_gauge", "Arco + icono" },
                { "size_title", "Tamaño del icono" }, { "size_sub", "Tamaño de los iconos en la barra de tareas" }, { "sz_small", "Pequeño" }, { "sz_normal", "Normal" }, { "sz_large", "Grande" },
                { "dpihz_title", "DPI y Hz al pasar el ratón" }, { "dpihz_sub", "Muestra DPI y Hz en la etiqueta del ratón" },
                { "not_sub", "Notificaciones de Windows por batería baja" }, { "not_en_title", "Alertas de batería baja" }, { "not_en_sub", "Mostrar aviso cuando quede poca batería" },
                { "thr_title", "Umbrales de aviso" }, { "thr_20", "Avisar al 20% (baja)" }, { "thr_10", "Avisar al 10% (muy baja)" }, { "thr_5", "Avisar al 5% (crítica)" },
                { "snd_title", "Sonido de alerta" }, { "snd_sub", "Reproducir sonido del sistema con el aviso" }, { "test_title", "Probar notificación" }, { "test_sub", "Ver un aviso de ejemplo en Windows" }, { "btn_send_test", "Enviar prueba" },
                { "about_sub", "Información, protocolos compatibles y licencia" }, { "about_meta", "Versión {0}  •  Autor: FLank23  •  Licencia MIT" },
                { "about_tag", "Monitor ligero de batería de dispositivos inalámbricos para Windows." }, { "proto_title", "Marcas y protocolos compatibles" },
                { "priv_title", "Privacidad y rendimiento" }, { "priv_body", "Funciona 100% en local sin internet ni telemetría. El historial se guarda solo en tu PC." },
                { "menu_settings", "Ajustes..." }, { "menu_refresh", "Actualizar ahora" }, { "menu_monitor", "Monitor (barra)" }, { "menu_reset", "Restablecer posiciones" }, { "menu_exit", "Salir" },
                { "menu_chg", " (cargando)" }, { "menu_slp", " (reposo)" }, { "menu_noresp", "sin respuesta" },
                { "tip_slp", "{0}: {1}% (reposo, {2:HH:mm})" }, { "tip_off", "{0}: apagado / sin respuesta" }, { "tip_chg", " - cargando" },
                { "warn_title", "{0} - batería baja" }, { "warn_body", "Queda {0}%. Conecta el cargador." }, { "warn_test", "Las notificaciones de batería funcionan correctamente." }
            };

            all["fr"] = new Dictionary<string, string>
            {
                { "checking", "vérification..." }, { "tray_checking", "Batteries : vérification..." }, { "sleeping_off", "Veille / éteint" },
                { "last_read", "Dernière lecture : {0:HH:mm}" }, { "usb_cable", "Câble USB" }, { "mode_24g", "Mode 2,4 GHz" },
                { "charging_dot", " • en charge" }, { "charging", "En charge" }, { "battery", "Batterie" }, { "connected_power", "Branché sur secteur" },
                { "battery_power", "Sur batterie" }, { "disconnected", "Déconnecté" }, { "turn_on_headset", "Allumez le casque" },
                { "check_conn", "Vérifiez la connexion" }, { "no_data", "Aucune donnée" }, { "no_reading", "Aucune lecture" },
                { "full", "Pleine" }, { "fully_charged", "Complètement chargée" }, { "connected_charger", "En charge" },
                { "to_100", "{0} jusqu'à 100%" }, { "rate_chg_meas", "Charge : +{0:0.0}% / h" }, { "rate_chg_est", "Estimation • apprentissage" },
                { "rate_drain_meas", "Conso : -{0:0.0}% / h" }, { "rate_drain_est", "Est. -{0:0.0}% / h (apprentissage)" },
                { "under_5m", "moins de 5 min" }, { "u_min", "min" }, { "u_hr", "h" }, { "u_day", "j" },
                { "mon_primary", "principal" }, { "mon_left", "gauche" }, { "mon_right", "droit" }, { "mon_top", "haut" }, { "mon_bottom", "bas" }, { "mon_portrait", ", portrait" },
                { "popup_title", "Batterie des appareils" }, { "no_devices", "Aucun appareil détecté" }, { "sleeping_low", "veille" }, { "sleeping_cap", "En veille" },
                { "sleeping_last", "En veille • {0:HH:mm}" }, { "popup_footer", "Cliquez sur un appareil pour voir l'autonomie" }, { "back_all", "←  Tous" },
                { "lbl_poll", "Fréquence" }, { "lbl_volt", "Tension" }, { "lbl_conn", "Connexion" }, { "lbl_power", "Alimentation" }, { "lbl_read", "Lecture" },
                { "hist_title", "Historique de batterie" }, { "hist_session", "session actuelle" }, { "hist_hrs", "{0:0} dernières h" }, { "hist_min", "{0:0} dernières min" },
                { "on", "Oui" }, { "off", "Non" }, { "preview_lbl", "Aperçu barre des tâches :" }, { "win_title", "Taskbar Battery Monitor — Paramètres" }, { "ver_prefix", "Version " },
                { "nav_general", "Général" }, { "nav_devices", "Appareils" }, { "nav_appearance", "Apparence" }, { "nav_notifications", "Alertes" }, { "nav_about", "À propos" },
                { "gen_sub", "Langue, démarrage et barre des tâches" }, { "lang_title", "Langue" }, { "lang_sub", "Langue de l'interface (Auto suit Windows)" },
                { "auto_title", "Démarrer avec Windows" }, { "auto_sub", "Lancer automatiquement à la connexion" },
                { "poll_title", "Intervalle d'actualisation" }, { "poll_sub", "Fréquence de lecture du niveau de batterie" },
                { "click_title", "Clic sur l'icône" }, { "click_sub", "Ouvrir les détails ou la liste complète" }, { "click_detail", "Détails" }, { "click_list", "Liste" },
                { "tray_title", "Icône dans la zone de notif." }, { "tray_sub", "Icône supplémentaire près de l'horloge" },
                { "mon_card", "Écran de la barre des tâches" }, { "all_monitors", "Tous les écrans" }, { "drag_hint", "Astuce : glissez les icônes sur la barre." }, { "reset_pos", "Réinitialiser" },
                { "dev_sub", "Gérer les périphériques affichés sur la barre" }, { "btn_refresh_dev", "Actualiser" }, { "btn_clear_hist", "Effacer l'historique" }, { "hist_cleared", "Historique effacé" },
                { "empty_dev_title", "Aucun appareil sans fil actif détecté" }, { "empty_dev_sub", "Allumez l'appareil ou branchez le récepteur puis actualisez." },
                { "app_sub", "Style et taille des icônes de batterie" }, { "style_title", "Style de l'icône de batterie" }, { "style_sub", "Cliquez sur un style — mise à jour immédiate" },
                { "st_ring_dev", "Anneau + icône" }, { "st_ring_pct", "Anneau + %" }, { "st_dev_bar", "Icône + barre" }, { "st_pct_bar", "Pourcent + barre" }, { "st_batt_h", "Batterie horiz." }, { "st_gauge", "Arc + icône" },
                { "size_title", "Taille de l'icône" }, { "size_sub", "Taille des icônes sur la barre des tâches" }, { "sz_small", "Petit" }, { "sz_normal", "Normal" }, { "sz_large", "Grand" },
                { "dpihz_title", "DPI et Hz au survol" }, { "dpihz_sub", "Afficher DPI et Hz dans l'infobulle de la souris" },
                { "not_sub", "Alertes Windows en cas de batterie faible" }, { "not_en_title", "Alertes batterie faible" }, { "not_en_sub", "Afficher une alerte lorsqu'une charge est nécessaire" },
                { "thr_title", "Seuils d'alerte" }, { "thr_20", "Alerter à 20% (faible)" }, { "thr_10", "Alerter à 10% (très faible)" }, { "thr_5", "Alerter à 5% (critique)" },
                { "snd_title", "Son d'alerte" }, { "snd_sub", "Jouer un son système lors de l'alerte" }, { "test_title", "Tester l'alerte" }, { "test_sub", "Afficher un exemple d'alerte Windows" }, { "btn_send_test", "Tester" },
                { "about_sub", "Informations, protocoles pris en charge et licence" }, { "about_meta", "Version {0}  •  Auteur : FLank23  •  Licence MIT" },
                { "about_tag", "Moniteur de batterie léger pour périphériques sans fil sur Windows." }, { "proto_title", "Marques et protocoles pris en charge" },
                { "priv_title", "Confidentialité" }, { "priv_body", "Fonctionne 100% hors ligne sans télémétrie. L'historique reste stocké uniquement sur votre PC." },
                { "menu_settings", "Paramètres..." }, { "menu_refresh", "Actualiser" }, { "menu_monitor", "Écran (barre)" }, { "menu_reset", "Réinitialiser les positions" }, { "menu_exit", "Quitter" },
                { "menu_chg", " (en charge)" }, { "menu_slp", " (veille)" }, { "menu_noresp", "aucune réponse" },
                { "tip_slp", "{0} : {1}% (veille, {2:HH:mm})" }, { "tip_off", "{0} : éteint / sans réponse" }, { "tip_chg", " - en charge" },
                { "warn_title", "{0} - batterie faible" }, { "warn_body", "{0}% restant. Branchez le chargeur." }, { "warn_test", "Les alertes de batterie fonctionnent correctement." }
            };

            all["pt"] = new Dictionary<string, string>
            {
                { "checking", "verificando..." }, { "tray_checking", "Baterias: verificando..." }, { "sleeping_off", "Suspenso / desligado" },
                { "last_read", "Última leitura: {0:HH:mm}" }, { "usb_cable", "Cabo USB" }, { "mode_24g", "Modo 2.4 GHz" },
                { "charging_dot", " • carregando" }, { "charging", "Carregando" }, { "battery", "Bateria" }, { "connected_power", "Na tomada" },
                { "battery_power", "Na bateria" }, { "disconnected", "Desconectado" }, { "no_data", "Sem dados" }, { "no_reading", "Sem leitura" },
                { "full", "Cheia" }, { "fully_charged", "Totalmente carregada" }, { "to_100", "{0} até 100%" },
                { "rate_chg_meas", "Carga: +{0:0.0}% / h" }, { "rate_drain_meas", "Consumo: -{0:0.0}% / h" }, { "rate_drain_est", "Est. -{0:0.0}% / h (aprendendo)" },
                { "popup_title", "Bateria dos dispositivos" }, { "no_devices", "Nenhum dispositivo detectado" }, { "sleeping_low", "suspenso" }, { "sleeping_cap", "Suspenso" },
                { "popup_footer", "Clique em um dispositivo para ver o consumo" }, { "back_all", "←  Todos" }, { "hist_title", "Histórico de bateria" },
                { "on", "Sim" }, { "off", "Não" }, { "preview_lbl", "Prévia da barra:" }, { "win_title", "Taskbar Battery Monitor — Configurações" }, { "ver_prefix", "Versão " },
                { "nav_general", "Geral" }, { "nav_devices", "Dispositivos" }, { "nav_appearance", "Aparência" }, { "nav_notifications", "Alertas" }, { "nav_about", "Sobre" },
                { "gen_sub", "Idioma, inicialização e barra de tarefas" }, { "lang_title", "Idioma" }, { "lang_sub", "Idioma da interface (Auto usa o Windows)" },
                { "auto_title", "Iniciar com o Windows" }, { "auto_sub", "Executar automaticamente ao entrar" }, { "poll_title", "Intervalo de atualização" }, { "poll_sub", "Com que frequência verificar a bateria" },
                { "click_title", "Clique no ícone" }, { "click_detail", "Detalhes" }, { "click_list", "Lista" }, { "tray_title", "Mostrar ícone na bandeja" },
                { "mon_card", "Monitor da barra de tarefas" }, { "all_monitors", "Todos os monitores" }, { "reset_pos", "Redefinir" },
                { "btn_refresh_dev", "Atualizar" }, { "btn_clear_hist", "Limpar histórico" }, { "hist_cleared", "Histórico limpo" },
                { "style_title", "Estilo do ícone de bateria" }, { "st_ring_dev", "Anel + ícone" }, { "st_ring_pct", "Anel + %" }, { "st_dev_bar", "Ícone + barra" }, { "st_pct_bar", "Porcento + barra" }, { "st_batt_h", "Bateria horiz." }, { "st_gauge", "Arco + ícone" },
                { "size_title", "Tamanho do ícone" }, { "sz_small", "Pequeno" }, { "sz_normal", "Normal" }, { "sz_large", "Grande" },
                { "not_en_title", "Alertas de bateria fraca" }, { "thr_title", "Níveis de alerta" }, { "snd_title", "Som de alerta" }, { "btn_send_test", "Testar" },
                { "menu_settings", "Configurações..." }, { "menu_refresh", "Atualizar agora" }, { "menu_monitor", "Monitor (barra)" }, { "menu_exit", "Sair" }
            };

            all["it"] = new Dictionary<string, string>
            {
                { "checking", "controllo..." }, { "sleeping_off", "Inattivo / spento" }, { "usb_cable", "Cavo USB" }, { "mode_24g", "Modalità 2.4 GHz" },
                { "charging_dot", " • in carica" }, { "charging", "In carica" }, { "battery", "Batteria" }, { "disconnected", "Disconnesso" },
                { "full", "Piena" }, { "fully_charged", "Carica completa" }, { "to_100", "{0} al 100%" },
                { "popup_title", "Batteria dispositivi" }, { "no_devices", "Nessun dispositivo rilevato" }, { "back_all", "←  Tutti" }, { "hist_title", "Cronologia batteria" },
                { "on", "On" }, { "off", "Off" }, { "preview_lbl", "Anteprima barra:" }, { "win_title", "Taskbar Battery Monitor — Impostazioni" }, { "ver_prefix", "Versione " },
                { "nav_general", "Generali" }, { "nav_devices", "Dispositivi" }, { "nav_appearance", "Aspetto" }, { "nav_notifications", "Notifiche" }, { "nav_about", "Info" },
                { "lang_title", "Lingua" }, { "lang_sub", "Lingua dell'interfaccia (Auto segue Windows)" }, { "auto_title", "Avvia con Windows" },
                { "poll_title", "Intervallo di aggiornamento" }, { "click_title", "Clic sull'icona" }, { "click_detail", "Dettagli" }, { "click_list", "Lista" },
                { "mon_card", "Monitor barra delle applicazioni" }, { "all_monitors", "Tutti i monitor" }, { "reset_pos", "Reimposta" },
                { "btn_refresh_dev", "Aggiorna" }, { "btn_clear_hist", "Cancella cronologia" }, { "style_title", "Stile icona batteria" },
                { "st_ring_dev", "Anello + icona" }, { "st_ring_pct", "Anello + %" }, { "st_dev_bar", "Icona + barra" }, { "st_pct_bar", "Percento + barra" }, { "st_batt_h", "Batteria orizz." }, { "st_gauge", "Arco + icona" },
                { "size_title", "Dimensione icona" }, { "sz_small", "Piccola" }, { "sz_normal", "Normale" }, { "sz_large", "Grande" },
                { "menu_settings", "Impostazioni..." }, { "menu_refresh", "Aggiorna ora" }, { "menu_monitor", "Monitor (barra)" }, { "menu_exit", "Esci" }
            };

            all["tr"] = new Dictionary<string, string>
            {
                { "checking", "kontrol ediliyor..." }, { "sleeping_off", "Uyku / kapalı" }, { "usb_cable", "USB kablo" }, { "mode_24g", "2.4 GHz modu" },
                { "charging_dot", " • şarj oluyor" }, { "charging", "Şarj oluyor" }, { "battery", "Pil" }, { "disconnected", "Bağlı değil" },
                { "full", "Dolu" }, { "fully_charged", "Tam dolu" }, { "to_100", "%100'e {0}" },
                { "popup_title", "Cihaz pilleri" }, { "no_devices", "Cihaz algılanmadı" }, { "back_all", "←  Tümü" }, { "hist_title", "Pil seviyesi geçmişi" },
                { "on", "Açık" }, { "off", "Kapalı" }, { "preview_lbl", "Görev çubuğu önizleme:" }, { "win_title", "Taskbar Battery Monitor — Ayarlar" }, { "ver_prefix", "Sürüm " },
                { "nav_general", "Genel" }, { "nav_devices", "Cihazlar" }, { "nav_appearance", "Görünüm" }, { "nav_notifications", "Bildirimler" }, { "nav_about", "Hakkında" },
                { "lang_title", "Dil" }, { "lang_sub", "Arayüz dili (Auto Windows dilini kullanır)" }, { "auto_title", "Windows ile başlat" },
                { "poll_title", "Yenileme aralığı" }, { "click_detail", "Detaylar" }, { "click_list", "Liste" }, { "mon_card", "Görev çubuğu ekranı" }, { "all_monitors", "Tüm ekranlar" }, { "reset_pos", "Sıfırla" },
                { "btn_refresh_dev", "Yenile" }, { "btn_clear_hist", "Geçmişi temizle" }, { "style_title", "Pil simgesi stili" },
                { "st_ring_dev", "Halka + simge" }, { "st_ring_pct", "Halka + %" }, { "st_dev_bar", "Simge + çubuk" }, { "st_pct_bar", "Yüzde + çubuk" }, { "st_batt_h", "Yatay pil" }, { "st_gauge", "Yay + simge" },
                { "size_title", "Simge boyutu" }, { "sz_small", "Küçük" }, { "sz_normal", "Normal" }, { "sz_large", "Büyük" },
                { "menu_settings", "Ayarlar..." }, { "menu_refresh", "Şimdi yenile" }, { "menu_monitor", "Ekran (görev çubuğu)" }, { "menu_exit", "Çıkış" }
            };

            all["uk"] = new Dictionary<string, string>
            {
                { "checking", "перевірка..." }, { "sleeping_off", "Спить / вимкнено" }, { "usb_cable", "Кабель USB" }, { "mode_24g", "Режим 2.4 ГГц" },
                { "charging_dot", " • заряджається" }, { "charging", "Заряджається" }, { "battery", "Батарея" }, { "disconnected", "Не підключено" },
                { "full", "Повна" }, { "fully_charged", "Повністю заряджено" }, { "to_100", "{0} до 100%" },
                { "popup_title", "Заряд пристроїв" }, { "no_devices", "Пристроїв не знайдено" }, { "back_all", "←  Усі" }, { "hist_title", "Історія заряду" },
                { "on", "Увімк." }, { "off", "Вимк." }, { "preview_lbl", "Попередній перегляд:" }, { "win_title", "Taskbar Battery Monitor — Налаштування" }, { "ver_prefix", "Версія " },
                { "nav_general", "Загальні" }, { "nav_devices", "Пристрої" }, { "nav_appearance", "Вигляд" }, { "nav_notifications", "Сповіщення" }, { "nav_about", "Про програму" },
                { "lang_title", "Мова" }, { "lang_sub", "Мова інтерфейсу (Auto — мова Windows)" }, { "auto_title", "Запускати з Windows" },
                { "poll_title", "Інтервал оновлення" }, { "click_detail", "Деталі" }, { "click_list", "Список" }, { "mon_card", "Монітор панелі завдань" }, { "all_monitors", "Усі монітори" }, { "reset_pos", "Скинути" },
                { "btn_refresh_dev", "Оновити" }, { "btn_clear_hist", "Очистити історію" }, { "style_title", "Стиль іконки батареї" },
                { "st_ring_dev", "Кільце + символ" }, { "st_ring_pct", "Кільце + %" }, { "st_dev_bar", "Символ + шкала" }, { "st_pct_bar", "Відсоток + шкала" }, { "st_batt_h", "Батарея гориз." }, { "st_gauge", "Дуга + символ" },
                { "size_title", "Розмір іконки" }, { "sz_small", "Малий" }, { "sz_normal", "Середній" }, { "sz_large", "Великий" },
                { "menu_settings", "Налаштування..." }, { "menu_refresh", "Оновити зараз" }, { "menu_monitor", "Монітор (панель)" }, { "menu_exit", "Вихід" }
            };

            all["ru"] = new Dictionary<string, string>
            {
                { "checking", "проверка..." }, { "sleeping_off", "Спит / выключено" }, { "usb_cable", "Кабель USB" }, { "mode_24g", "Режим 2.4 ГГц" },
                { "charging_dot", " • зарядка" }, { "charging", "Зарядка" }, { "battery", "Батарея" }, { "disconnected", "Отключено" },
                { "full", "Полная" }, { "fully_charged", "Полностью заряжено" }, { "to_100", "{0} до 100%" },
                { "popup_title", "Заряд устройств" }, { "no_devices", "Устройства не найдены" }, { "back_all", "←  Все" }, { "hist_title", "История заряда" },
                { "on", "Вкл." }, { "off", "Выкл." }, { "preview_lbl", "Предпросмотр:" }, { "win_title", "Taskbar Battery Monitor — Настройки" }, { "ver_prefix", "Версия " },
                { "nav_general", "Общие" }, { "nav_devices", "Устройства" }, { "nav_appearance", "Внешний вид" }, { "nav_notifications", "Уведомления" }, { "nav_about", "О программе" },
                { "lang_title", "Язык" }, { "lang_sub", "Язык интерфейса (Auto — язык Windows)" }, { "auto_title", "Запускать с Windows" },
                { "poll_title", "Интервал обновления" }, { "click_detail", "Детали" }, { "click_list", "Список" }, { "mon_card", "Монитор панели задач" }, { "all_monitors", "Все мониторы" }, { "reset_pos", "Сбросить" },
                { "btn_refresh_dev", "Обновить" }, { "btn_clear_hist", "Очистить историю" }, { "style_title", "Стиль иконки батареи" },
                { "st_ring_dev", "Кольцо + символ" }, { "st_ring_pct", "Кольцо + %" }, { "st_dev_bar", "Символ + шкала" }, { "st_pct_bar", "Процент + шкала" }, { "st_batt_h", "Батарея гориз." }, { "st_gauge", "Дуга + символ" },
                { "size_title", "Размер иконки" }, { "sz_small", "Малый" }, { "sz_normal", "Обычный" }, { "sz_large", "Большой" },
                { "menu_settings", "Настройки..." }, { "menu_refresh", "Обновить сейчас" }, { "menu_monitor", "Монитор (панель)" }, { "menu_exit", "Выход" }
            };

            all["zh"] = new Dictionary<string, string>
            {
                { "checking", "检测中..." }, { "sleeping_off", "休眠 / 已关闭" }, { "usb_cable", "USB 有线" }, { "mode_24g", "2.4 GHz 无线" },
                { "charging_dot", " • 充电中" }, { "charging", "充电中" }, { "battery", "电池" }, { "disconnected", "未连接" },
                { "full", "已满" }, { "fully_charged", "已充满" }, { "to_100", "距充满 {0}" },
                { "popup_title", "设备电量" }, { "no_devices", "未检测到设备" }, { "back_all", "←  全部" }, { "hist_title", "电量历史记录" },
                { "on", "开" }, { "off", "关" }, { "preview_lbl", "任务栏预览：" }, { "win_title", "Taskbar Battery Monitor — 设置" }, { "ver_prefix", "版本 " },
                { "nav_general", "常规" }, { "nav_devices", "设备" }, { "nav_appearance", "外观" }, { "nav_notifications", "通知" }, { "nav_about", "关于" },
                { "lang_title", "语言" }, { "lang_sub", "界面语言（Auto 跟随 Windows）" }, { "auto_title", "开机自动启动" },
                { "poll_title", "刷新频率" }, { "click_detail", "详情" }, { "click_list", "列表" }, { "mon_card", "任务栏显示器" }, { "all_monitors", "所有显示器" }, { "reset_pos", "重置位置" },
                { "btn_refresh_dev", "刷新设备" }, { "btn_clear_hist", "清除历史记录" }, { "style_title", "电量图标样式" },
                { "st_ring_dev", "圆环 + 图标" }, { "st_ring_pct", "圆环 + 百分比" }, { "st_dev_bar", "图标 + 进度条" }, { "st_pct_bar", "数字 + 进度条" }, { "st_batt_h", "横向电池" }, { "st_gauge", "弧形仪表" },
                { "size_title", "图标大小" }, { "sz_small", "小" }, { "sz_normal", "标准" }, { "sz_large", "大" },
                { "menu_settings", "设置..." }, { "menu_refresh", "立即刷新" }, { "menu_monitor", "显示器（任务栏）" }, { "menu_exit", "退出" }
            };

            all["ja"] = new Dictionary<string, string>
            {
                { "checking", "確認中..." }, { "sleeping_off", "スリープ / オフ" }, { "usb_cable", "USBケーブル" }, { "mode_24g", "2.4 GHz モード" },
                { "charging_dot", " • 充電中" }, { "charging", "充電中" }, { "battery", "バッテリー" }, { "disconnected", "未接続" },
                { "full", "満充電" }, { "fully_charged", "充電完了" }, { "to_100", "満充電まで {0}" },
                { "popup_title", "デバイスバッテリー" }, { "no_devices", "デバイスが見つかりません" }, { "back_all", "←  すべて" }, { "hist_title", "バッテリー履歴" },
                { "on", "オン" }, { "off", "オフ" }, { "preview_lbl", "タスクバープレビュー:" }, { "win_title", "Taskbar Battery Monitor — 設定" }, { "ver_prefix", "バージョン " },
                { "nav_general", "一般" }, { "nav_devices", "デバイス" }, { "nav_appearance", "外観" }, { "nav_notifications", "通知" }, { "nav_about", "アプリ情報" },
                { "lang_title", "言語" }, { "lang_sub", "表示言語（Auto は Windows に追従）" }, { "auto_title", "Windows 起動時に実行" },
                { "poll_title", "更新間隔" }, { "click_detail", "詳細" }, { "click_list", "一覧" }, { "mon_card", "表示モニター" }, { "all_monitors", "すべてのモニター" }, { "reset_pos", "位置をリセット" },
                { "btn_refresh_dev", "再スキャン" }, { "btn_clear_hist", "履歴を消去" }, { "style_title", "アイコンスタイル" },
                { "st_ring_dev", "リング + アイコン" }, { "st_ring_pct", "リング + %" }, { "st_dev_bar", "アイコン + バー" }, { "st_pct_bar", "数値 + バー" }, { "st_batt_h", "横型バッテリー" }, { "st_gauge", "アーク + アイコン" },
                { "size_title", "アイコンサイズ" }, { "sz_small", "小" }, { "sz_normal", "標準" }, { "sz_large", "大" },
                { "menu_settings", "設定..." }, { "menu_refresh", "今すぐ更新" }, { "menu_monitor", "モニター (タスクバー)" }, { "menu_exit", "終了" }
            };

            all["ko"] = new Dictionary<string, string>
            {
                { "checking", "확인 중..." }, { "sleeping_off", "절전 / 꺼짐" }, { "usb_cable", "USB 케이블" }, { "mode_24g", "2.4 GHz 모드" },
                { "charging_dot", " • 충전 중" }, { "charging", "충전 중" }, { "battery", "배터리" }, { "disconnected", "연결 끊김" },
                { "full", "완충" }, { "fully_charged", "완전 충전됨" }, { "to_100", "완충까지 {0}" },
                { "popup_title", "장치 배터리" }, { "no_devices", "감지된 장치 없음" }, { "back_all", "←  전체" }, { "hist_title", "배터리 기록" },
                { "on", "켬" }, { "off", "끔" }, { "preview_lbl", "작업 표시줄 미리보기:" }, { "win_title", "Taskbar Battery Monitor — 설정" }, { "ver_prefix", "버전 " },
                { "nav_general", "일반" }, { "nav_devices", "장치" }, { "nav_appearance", "모양" }, { "nav_notifications", "알림" }, { "nav_about", "정보" },
                { "lang_title", "언어" }, { "lang_sub", "인터페이스 언어 (Auto는 Windows 따름)" }, { "auto_title", "Windows 시작 시 실행" },
                { "poll_title", "새로 고침 간격" }, { "click_detail", "상세" }, { "click_list", "목록" }, { "mon_card", "작업 표시줄 모니터" }, { "all_monitors", "모든 모니터" }, { "reset_pos", "위치 초기화" },
                { "btn_refresh_dev", "장치 새로 고침" }, { "btn_clear_hist", "기록 지우기" }, { "style_title", "배터리 아이콘 스타일" },
                { "st_ring_dev", "링 + 아이콘" }, { "st_ring_pct", "링 + %" }, { "st_dev_bar", "아이콘 + 바" }, { "st_pct_bar", "숫자 + 바" }, { "st_batt_h", "가로 배터리" }, { "st_gauge", "아크 + 아이콘" },
                { "size_title", "아이콘 크기" }, { "sz_small", "작게" }, { "sz_normal", "보통" }, { "sz_large", "크게" },
                { "menu_settings", "설정..." }, { "menu_refresh", "지금 새로 고침" }, { "menu_monitor", "모니터 (작업 표시줄)" }, { "menu_exit", "종료" }
            };

            return all;
        }
    }

    internal sealed class DiscoveredReading
    {
        public string Key;          // stabilny identyfikator (do zapisu pozycji i widocznosci)
        public string Name;         // czytelna nazwa urzadzenia
        public DeviceKind Kind;
        public int Percent;         // 0..100, albo -1 jesli odbiornik jest podlaczony ale urzadzenie spi/off
        public bool Charging;
        public string Mode;         // "USB", "2.4G", "Bluetooth"
        public string Detail;       // np. "3,77 V"
        public int Dpi;
        public int PollingHz;
        public bool PresentOnly;    // true = odbiornik podlaczony, ale brak aktualnej odpowiedzi
    }

    internal sealed class DeviceState
    {
        public readonly string Key;
        public string Name;
        public DeviceKind Kind;
        public bool Enabled = true;
        public bool Active = true;
        public DiscoveredReading LastGood;
        public DateTime LastGoodAt;
        public bool HasLiveData;
        public bool IsSleeping;
        public int LastWarned = 101;
        public string TipText;

        public DeviceState(string key, string name, DeviceKind kind)
        {
            Key = key;
            Name = name;
            Kind = kind;
            TipText = name + ": " + L10n.T("checking");
        }

        public void GetDisplayState(out int pct, out bool charging, out bool sleeping)
        {
            if (HasLiveData && LastGood != null)
            {
                pct = LastGood.Percent;
                charging = LastGood.Charging;
                sleeping = false;
            }
            else if (IsSleeping && LastGood != null)
            {
                pct = LastGood.Percent;
                charging = false;
                sleeping = true;
            }
            else
            {
                pct = -1;
                charging = false;
                sleeping = false;
            }
        }

        public void GetCardTexts(out int pct, out bool charging, out bool sleeping, out string mode, out string sub)
        {
            if (LastGood != null && (HasLiveData || IsSleeping))
            {
                pct = LastGood.Percent;
                charging = LastGood.Charging && !IsSleeping;
                sleeping = IsSleeping;
                if (IsSleeping)
                {
                    mode = L10n.T("sleeping_off");
                    sub = L10n.F("last_read", LastGoodAt);
                }
                else
                {
                    string via = LastGood.Mode == "USB" ? L10n.T("usb_cable")
                               : LastGood.Mode == "Bluetooth" ? "Bluetooth"
                               : L10n.T("mode_24g");
                    mode = via + (LastGood.Charging ? L10n.T("charging_dot") : "");
                    if (LastGood.Dpi > 0 || LastGood.PollingHz > 0)
                    {
                        var parts = new List<string>();
                        if (LastGood.Dpi > 0) parts.Add(LastGood.Dpi + " DPI");
                        if (LastGood.PollingHz > 0) parts.Add(LastGood.PollingHz + " Hz");
                        if (!string.IsNullOrEmpty(LastGood.Detail)) parts.Add(LastGood.Detail);
                        sub = string.Join(" • ", parts.ToArray());
                    }
                    else if (!string.IsNullOrEmpty(LastGood.Detail))
                        sub = (LastGood.Charging ? L10n.T("charging") : L10n.T("battery")) + " (" + LastGood.Detail + ")";
                    else
                        sub = LastGood.Charging ? L10n.T("connected_power") : L10n.T("battery_power");
                }
            }
            else
            {
                pct = -1;
                charging = false;
                sleeping = false;
                mode = L10n.T("disconnected");
                sub = Kind == DeviceKind.Headset ? L10n.T("turn_on_headset") : L10n.T("check_conn");
            }
        }
    }

    internal sealed class HistorySample
    {
        public DateTime Utc;
        public int Percent;
        public bool Charging;
    }

    internal sealed class BatteryEstimate
    {
        public string ShortTime;    // np. "~16 godz."
        public string FullTime;     // np. "~16 godz. 20 min"
        public string RateText;     // np. "Zużycie: -2,1% / godz."
        public bool IsMeasured;
    }

    internal static class BatteryHistory
    {
        static readonly object Sync = new object();
        static readonly Dictionary<string, List<HistorySample>> Data = new Dictionary<string, List<HistorySample>>(StringComparer.OrdinalIgnoreCase);
        static bool loaded;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarBatteryMonitor");
                return Path.Combine(dir, "history.csv");
            }
        }

        public static void Load()
        {
            lock (Sync)
            {
                if (loaded) return;
                loaded = true;
                try
                {
                    string fp = FilePath;
                    if (!File.Exists(fp)) return;
                    DateTime cutoff = DateTime.UtcNow.AddHours(-48);
                    foreach (var line in File.ReadAllLines(fp))
                    {
                        var parts = line.Split(';');
                        if (parts.Length < 4) continue;
                        long ticks; int pct; int chg;
                        if (!long.TryParse(parts[1], out ticks) || !int.TryParse(parts[2], out pct) || !int.TryParse(parts[3], out chg)) continue;
                        var dt = new DateTime(ticks, DateTimeKind.Utc);
                        if (dt < cutoff || pct < 0 || pct > 100) continue;
                        List<HistorySample> list;
                        if (!Data.TryGetValue(parts[0], out list)) { list = new List<HistorySample>(); Data[parts[0]] = list; }
                        list.Add(new HistorySample { Utc = dt, Percent = pct, Charging = chg != 0 });
                    }
                }
                catch { }
            }
        }

        public static void Record(string key, int percent, bool charging)
        {
            if (string.IsNullOrEmpty(key) || percent < 0 || percent > 100) return;
            lock (Sync)
            {
                Load();
                List<HistorySample> list;
                if (!Data.TryGetValue(key, out list)) { list = new List<HistorySample>(); Data[key] = list; }
                DateTime now = DateTime.UtcNow;
                bool shouldStore = list.Count == 0;
                if (!shouldStore)
                {
                    var last = list[list.Count - 1];
                    if (last.Percent != percent || last.Charging != charging || (now - last.Utc).TotalMinutes >= 5)
                        shouldStore = true;
                }
                if (!shouldStore) return;

                list.Add(new HistorySample { Utc = now, Percent = percent, Charging = charging });
                DateTime cutoff = now.AddHours(-48);
                while (list.Count > 400 || (list.Count > 2 && list[0].Utc < cutoff))
                    list.RemoveAt(0);

                try
                {
                    string fp = FilePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(fp));
                    File.AppendAllText(fp, string.Format("{0};{1};{2};{3}\r\n", key, now.Ticks, percent, charging ? 1 : 0));
                }
                catch { }
            }
        }

        public static List<HistorySample> GetSamples(string key)
        {
            lock (Sync)
            {
                Load();
                List<HistorySample> list;
                if (!Data.TryGetValue(key, out list)) return new List<HistorySample>();
                return new List<HistorySample>(list);
            }
        }

        public static void ClearAll()
        {
            lock (Sync)
            {
                Data.Clear();
                loaded = true;
                try
                {
                    string fp = FilePath;
                    if (File.Exists(fp)) File.Delete(fp);
                }
                catch { }
            }
        }

        // Domyslny realistyczny czas pracy na pelnej baterii (100% -> 0%), uzywany zanim zbierze sie historia
        static double BaselineFullHours(DeviceState d)
        {
            string n = (d.Name ?? "").ToLowerInvariant();
            if (n.Contains("g pro wireless") || n.Contains("superlight")) return 48.0;
            if (n.Contains("drox")) return 32.0;
            if (n.Contains("viro")) return 24.0;
            if (n.Contains("cloud alpha")) return 250.0;
            if (n.Contains("cloud iii") || n.Contains("cloud 3")) return 100.0;
            if (n.Contains("cloud ii") || n.Contains("cloud flight")) return 30.0;
            if (d.Kind == DeviceKind.Mouse) return 45.0;
            if (d.Kind == DeviceKind.Keyboard) return 36.0;
            if (d.Kind == DeviceKind.Gamepad) return 30.0;
            return 25.0;
        }

        public static BatteryEstimate Estimate(DeviceState d)
        {
            var est = new BatteryEstimate { ShortTime = "", FullTime = L10n.T("no_data"), RateText = L10n.T("no_reading"), IsMeasured = false };
            int pct; bool chg, slp;
            d.GetDisplayState(out pct, out chg, out slp);
            if (pct < 0) return est;

            var samples = GetSamples(d.Key);

            if (chg)
            {
                if (pct >= 100)
                {
                    est.ShortTime = L10n.T("full");
                    est.FullTime = L10n.T("fully_charged");
                    est.RateText = L10n.T("connected_charger");
                    return est;
                }
                double rateCharge = 0;
                // Szukamy ostatniego ciaglego segmentu ladowania
                int idx = samples.Count - 1;
                while (idx > 0 && samples[idx - 1].Charging && samples[idx - 1].Percent <= samples[idx].Percent) idx--;
                if (idx < samples.Count - 1)
                {
                    double hrs = (samples[samples.Count - 1].Utc - samples[idx].Utc).TotalHours;
                    int gain = samples[samples.Count - 1].Percent - samples[idx].Percent;
                    if (hrs >= 0.08 && gain >= 2)
                    {
                        double r = gain / hrs;
                        if (r >= 5.0 && r <= 200.0) { rateCharge = r; est.IsMeasured = true; }
                    }
                }
                if (rateCharge <= 0) rateCharge = 55.0; // ~1h 50m od 0 do 100%
                double hrsToFull = (100 - pct) / rateCharge;
                est.ShortTime = L10n.T("charging");
                est.FullTime = L10n.F("to_100", FormatDuration(hrsToFull));
                est.RateText = est.IsMeasured
                    ? L10n.F("rate_chg_meas", rateCharge)
                    : L10n.T("rate_chg_est");
                return est;
            }

            // Rozladowywanie — szukamy realnego tempa z ostatniego ciaglego segmentu bez ladowania (max 24h)
            double drainPerHour = 0;
            if (samples.Count >= 2)
            {
                DateTime limit = DateTime.UtcNow.AddHours(-24);
                int end = samples.Count - 1;
                while (end >= 0 && samples[end].Charging) end--;
                if (end >= 1)
                {
                    int start = end;
                    while (start > 0 && !samples[start - 1].Charging && samples[start - 1].Utc >= limit &&
                           samples[start - 1].Percent >= samples[start].Percent - 2)
                        start--;

                    double hrs = (samples[end].Utc - samples[start].Utc).TotalHours;
                    int drop = samples[start].Percent - samples[end].Percent;
                    if (hrs >= 0.15 && drop >= 2)
                    {
                        double r = drop / hrs;
                        if (r >= 0.2 && r <= 35.0)
                        {
                            drainPerHour = r;
                            est.IsMeasured = true;
                        }
                    }
                }
            }

            if (drainPerHour <= 0)
            {
                drainPerHour = 100.0 / BaselineFullHours(d);
                est.IsMeasured = false;
            }

            double hrsLeft = pct / drainPerHour;
            est.ShortTime = "~" + FormatShortDuration(hrsLeft);
            est.FullTime = "~" + FormatDuration(hrsLeft);
            est.RateText = est.IsMeasured
                ? L10n.F("rate_drain_meas", drainPerHour)
                : L10n.F("rate_drain_est", drainPerHour);
            return est;
        }

        static string FormatShortDuration(double hours)
        {
            string uMin = L10n.T("u_min"), uHr = L10n.T("u_hr"), uDay = L10n.T("u_day");
            if (hours < 0.05) return "< 5 " + uMin;
            if (hours < 1.0) return string.Format("{0} {1}", Math.Max(1, (int)Math.Round(hours * 60)), uMin);
            if (hours < 48.0) return string.Format("{0} {1}", (int)Math.Round(hours), uHr);
            return string.Format("{0:0.0} {1}", hours / 24.0, uDay);
        }

        static string FormatDuration(double hours)
        {
            string uMin = L10n.T("u_min"), uHr = L10n.T("u_hr"), uDay = L10n.T("u_day");
            if (hours < 0.05) return L10n.T("under_5m");
            int totalMin = Math.Max(1, (int)Math.Round(hours * 60));
            int h = totalMin / 60;
            int m = totalMin % 60;
            if (h == 0) return m + " " + uMin;
            if (h >= 72) return string.Format("{0} {2} {1} {3}", h / 24, h % 24, uDay, uHr);
            if (m < 5) return h + " " + uHr;
            return string.Format("{0} {2} {1} {3}", h, m, uHr, uMin);
        }
    }

    internal static class HidCommon
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort n1, n2, n3, n4, n5, n6, n7, n8, n9, n10;
        }

        public sealed class HidEntry
        {
            public string Path;
            public ushort Vid, Pid;
            public ushort UsagePage, Usage;
            public ushort InLen, OutLen, FeatLen;
            public string ProductName;
        }

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS c);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder buf, int bytes);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("setupapi.dll", SetLastError = true)] public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hw, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA di);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA di, IntPtr det, int size, out int req, IntPtr dev);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);

        public static List<HidEntry> EnumVendorInterfaces()
        {
            var list = new List<HidEntry>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
            try
            {
                for (int i = 0; ; i++)
                {
                    var di = new SP_DEVICE_INTERFACE_DATA(); di.cbSize = Marshal.SizeOf(di);
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref di)) break;
                    int req; SetupDiGetDeviceInterfaceDetail(set, ref di, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 0) continue;
                    string path = null;
                    IntPtr buf = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref di, buf, req, out req, IntPtr.Zero))
                            path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (string.IsNullOrEmpty(path)) continue;

                    using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                        if (!HidD_GetAttributes(h, ref attr)) continue;
                        IntPtr pre;
                        if (!HidD_GetPreparsedData(h, out pre)) continue;
                        var caps = new HIDP_CAPS();
                        HidP_GetCaps(pre, ref caps);
                        HidD_FreePreparsedData(pre);

                        // Interesuja nas strony vendor (>= 0xFF00), HyperX (0x01C0), lub Battery System (0x0085)
                        bool keep = caps.UsagePage >= 0xFF00 || caps.UsagePage == 0x0085 ||
                                    (caps.UsagePage == 0x01C0 && attr.VendorID == 0x03F0);
                        if (!keep) continue;

                        var sb = new StringBuilder(128);
                        string pname = HidD_GetProductString(h, sb, 256) ? sb.ToString().Trim() : "";

                        list.Add(new HidEntry
                        {
                            Path = path,
                            Vid = attr.VendorID,
                            Pid = attr.ProductID,
                            UsagePage = caps.UsagePage,
                            Usage = caps.Usage,
                            InLen = caps.InputReportByteLength,
                            OutLen = caps.OutputReportByteLength,
                            FeatLen = caps.FeatureReportByteLength,
                            ProductName = pname
                        });
                    }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        public static DeviceKind GuessKindFromName(string name, DeviceKind fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            string n = name.ToLowerInvariant();
            if (n.Contains("xbox") || n.Contains("controller") || n.Contains("gamepad") || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("joy-con"))
                return DeviceKind.Gamepad;
            if (n.Contains("headset") || n.Contains("headphone") || n.Contains("earbud") || n.Contains("airpod") || n.Contains("buds") ||
                n.Contains("arctis") || n.Contains("viro") || n.Contains("cloud") || n.Contains("soundcore") || n.Contains("wh-1000") ||
                n.Contains("wf-1000") || n.Contains("jbl") || n.Contains("bose") || n.Contains("marshall") || n.Contains("maxwell") ||
                n.Contains("plyr") || n.Contains("barracuda") || n.Contains("blackshark") || n.Contains("kraken") || n.Contains("słuchaw") || n.Contains("audio") || n.Contains("g733") || n.Contains("g535") || n.Contains("g435"))
                return DeviceKind.Headset;
            if (n.Contains("keyboard") || n.Contains("klawiat") || n.Contains("keychron") || n.Contains("drox") || n.Contains("blackwidow") ||
                n.Contains("huntsman") || n.Contains("deathstalker") || n.Contains("apex") || n.Contains("g915") || n.Contains("mx keys") || n.Contains("k380") || n.Contains("aula") || n.Contains("akko"))
                return DeviceKind.Keyboard;
            if (n.Contains("mouse") || n.Contains("mysz") || n.Contains("deathadder") || n.Contains("viper") || n.Contains("basilisk") ||
                n.Contains("naga") || n.Contains("superlight") || n.Contains("pro wireless") || n.Contains("mx master") || n.Contains("mx anywhere") ||
                n.Contains("aerox") || n.Contains("rival") || n.Contains("g502") || n.Contains("g305") || n.Contains("g703") || n.Contains("g903") || n.Contains("lamzu") || n.Contains("pulsar"))
                return DeviceKind.Mouse;
            return fallback;
        }
    }

    // 1) Klawiatury KRUX / SPC Gear / ODM na protokole 0xFF60 (0xAA 0x10 -> 0x30 -> 0x11)
    internal static class KruxProtocolReader
    {
        const byte REPORT = 0xAA;
        const byte CMD_START_COMM = 0x10;
        const byte CMD_STOP_COMM = 0x11;
        const byte CMD_BATTERY = 0x30;
        const byte CMD_GET_KEYBOARD = 0xD0;
        const byte STATUS_OK = 0x55;

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var candidates = new List<HidCommon.HidEntry>();
            foreach (var e in entries)
            {
                if (e.UsagePage != 0xFF60 || e.Usage != 0x0061 || e.OutLen < 33 || e.InLen < 33) continue;
                if (e.Vid != 0x3299 && e.Vid != 0x36B0 && e.Vid != 0x36B1) continue;
                candidates.Add(e);
            }
            if (candidates.Count == 0) return;

            // Kabel (65 B) sprawdzamy przed odbiornikiem 2.4G (33 B)
            candidates.Sort(delegate (HidCommon.HidEntry a, HidCommon.HidEntry b) { return b.OutLen.CompareTo(a.OutLen); });

            var foundByVendor = new HashSet<ushort>();
            var dongleOnlyByVendor = new Dictionary<ushort, HidCommon.HidEntry>();

            foreach (var e in candidates)
            {
                if (foundByVendor.Contains(e.Vid)) continue;
                bool isDongle = e.OutLen == 33 || e.Pid == 0x2736 || e.Pid == 0x3002;
                var r = TryRead(e, isDongle);
                if (r != null)
                {
                    foundByVendor.Add(e.Vid);
                    results.Add(r);
                }
                else if (isDongle && !dongleOnlyByVendor.ContainsKey(e.Vid))
                {
                    dongleOnlyByVendor[e.Vid] = e;
                }
            }

            foreach (var kv in dongleOnlyByVendor)
            {
                if (foundByVendor.Contains(kv.Key)) continue;
                string name = CleanName(kv.Value.ProductName, "KRUX Keyboard");
                results.Add(new DiscoveredReading
                {
                    Key = string.Format("krux:{0:x4}", kv.Key),
                    Name = name,
                    Kind = DeviceKind.Keyboard,
                    Percent = -1,
                    PresentOnly = true
                });
            }
        }

        static string CleanName(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string s = raw.Replace(" 2.4", "").Trim();
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        static byte[] Transact(FileStream fs, int len, byte cmd)
        {
            var outb = new byte[len];
            outb[0] = 0; outb[1] = REPORT; outb[2] = cmd;
            if (!fs.WriteAsync(outb, 0, len).Wait(900)) return null;
            for (int k = 0; k < 8; k++)
            {
                var inb = new byte[len];
                var t = fs.ReadAsync(inb, 0, len);
                if (!t.Wait(550)) return null;
                if (t.Result >= 11 && inb[1] == REPORT && inb[2] == cmd) return inb;
            }
            return null;
        }

        static DiscoveredReading TryRead(HidCommon.HidEntry e, bool dongle)
        {
            FileStream fs = null;
            bool commStarted = false;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.OutLen, true);

                if (dongle)
                {
                    var st = Transact(fs, e.OutLen, CMD_GET_KEYBOARD);
                    if (st == null || st[14] != 4) return null;
                }

                var start = Transact(fs, e.OutLen, CMD_START_COMM);
                commStarted = start != null;

                int maxAttempts = dongle ? 3 : 2;
                for (int attempt = 0; attempt < maxAttempts; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(attempt * 200);
                    var resp = Transact(fs, e.OutLen, CMD_BATTERY);
                    if (resp == null || resp[8] != STATUS_OK) continue;
                    int pct = resp[9];
                    if (pct > 100) continue;
                    return new DiscoveredReading
                    {
                        Key = string.Format("krux:{0:x4}", e.Vid),
                        Name = CleanName(e.ProductName, "KRUX Keyboard"),
                        Kind = DeviceKind.Keyboard,
                        Percent = pct,
                        Charging = resp[10] != 0,
                        Mode = dongle ? "2.4G" : "USB"
                    };
                }
                return null;
            }
            catch { return null; }
            finally
            {
                if (fs != null)
                {
                    if (commStarted) { try { Transact(fs, e.OutLen, CMD_STOP_COMM); } catch { } }
                    fs.Dispose();
                }
            }
        }
    }

    // 2) Uniwersalny czytnik Logitech HID++ 2.0 (myszki, klawiatury, sluchawki + nazwa + DPI + Hz)
    internal static class LogitechReader
    {
        const ushort VID = 0x046D;
        const byte REPORT_LONG = 0x11;
        const byte SW_ID = 0x0B;

        static readonly int[] LiIonMv = { 4186, 4067, 3989, 3922, 3859, 3811, 3778, 3751, 3717, 3671, 3646, 3579, 3500 };
        static readonly int[] LiIonPct = { 100, 90, 80, 70, 60, 50, 40, 30, 20, 10, 5, 2, 0 };

        static int VoltageToPercent(int mv)
        {
            if (mv >= LiIonMv[0]) return 100;
            if (mv <= LiIonMv[LiIonMv.Length - 1]) return 0;
            for (int i = 0; i < LiIonMv.Length - 1; i++)
            {
                if (mv <= LiIonMv[i] && mv >= LiIonMv[i + 1])
                {
                    double frac = (double)(mv - LiIonMv[i + 1]) / (LiIonMv[i] - LiIonMv[i + 1]);
                    return (int)Math.Round(LiIonPct[i + 1] + frac * (LiIonPct[i] - LiIonPct[i + 1]));
                }
            }
            return 0;
        }

        static byte[] Call(FileStream fs, byte devIdx, byte featureIdx, byte fn, byte p0, byte p1, byte p2)
        {
            var req = new byte[20];
            req[0] = REPORT_LONG;
            req[1] = devIdx;
            req[2] = featureIdx;
            req[3] = (byte)((fn << 4) | SW_ID);
            req[4] = p0; req[5] = p1; req[6] = p2;
            if (!fs.WriteAsync(req, 0, 20).Wait(450)) return null;

            for (int k = 0; k < 20; k++)
            {
                var ib = new byte[20];
                var t = fs.ReadAsync(ib, 0, 20);
                if (!t.Wait(320)) return null;
                if (ib[0] != REPORT_LONG || ib[1] != devIdx) continue;
                if (ib[2] == 0xFF && ib[3] == featureIdx && (ib[4] & 0x0F) == SW_ID) return null;
                if (ib[2] == featureIdx && (ib[3] & 0x0F) == SW_ID) return ib;
            }
            return null;
        }

        static byte FindFeature(FileStream fs, byte devIdx, ushort featureId)
        {
            var r = Call(fs, devIdx, 0x00, 0x00, (byte)(featureId >> 8), (byte)(featureId & 0xFF), 0);
            return (r != null && r[4] != 0) ? r[4] : (byte)0;
        }

        static readonly object CacheLock = new object();
        static readonly Dictionary<string, string> CachedNames = new Dictionary<string, string>();
        static readonly Dictionary<string, DeviceKind> CachedKinds = new Dictionary<string, DeviceKind>();

        static bool ReadDeviceNameAndKind(FileStream fs, ushort pid, byte devIdx, string fallbackName, out string name, out DeviceKind kind)
        {
            string slotTag = string.Format("{0:X4}:{1:X2}", pid, devIdx);
            lock (CacheLock)
            {
                string cn;
                if (CachedNames.TryGetValue(slotTag, out cn))
                {
                    name = cn;
                    kind = CachedKinds[slotTag];
                    return true;
                }
            }

            name = null;
            kind = HidCommon.GuessKindFromName(fallbackName, DeviceKind.Mouse);

            for (int attempt = 0; attempt < 2 && string.IsNullOrEmpty(name); attempt++)
            {
                byte fName = FindFeature(fs, devIdx, 0x0005); // DEVICE_NAME
                if (fName == 0) continue;

                var rLen = Call(fs, devIdx, fName, 0x00, 0, 0, 0);
                if (rLen != null && rLen[4] > 0 && rLen[4] <= 64)
                {
                    int total = rLen[4];
                    var bytes = new List<byte>(total);
                    bool complete = true;
                    for (int off = 0; off < total; )
                    {
                        var chunk = Call(fs, devIdx, fName, 0x01, (byte)off, 0, 0);
                        if (chunk == null) { complete = false; break; }
                        int take = Math.Min(16, total - off);
                        for (int j = 0; j < take; j++) bytes.Add(chunk[4 + j]);
                        off += take;
                    }
                    if (complete && bytes.Count == total)
                    {
                        string s = Encoding.UTF8.GetString(bytes.ToArray()).Trim('\0', ' ');
                        if (!string.IsNullOrEmpty(s)) name = s;
                    }
                }

                var rType = Call(fs, devIdx, fName, 0x02, 0, 0, 0);
                if (rType != null)
                {
                    byte t = rType[4];
                    if (t == 0 || t == 2) kind = DeviceKind.Keyboard;
                    else if (t == 3 || t == 4 || t == 5) kind = DeviceKind.Mouse;
                    else if (t == 8) kind = DeviceKind.Headset;
                    else if (!string.IsNullOrEmpty(name)) kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                }
                else if (!string.IsNullOrEmpty(name))
                {
                    kind = HidCommon.GuessKindFromName(name, kind);
                }
            }

            if (string.IsNullOrEmpty(name))
            {
                if (!string.IsNullOrEmpty(fallbackName) &&
                    !fallbackName.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase) &&
                    !fallbackName.Equals("Logitech Device", StringComparison.OrdinalIgnoreCase))
                {
                    name = fallbackName;
                    kind = HidCommon.GuessKindFromName(name, kind);
                }
                else
                {
                    return false; // Nie twórz duplikatu "Logitech Device" przy chwilowym timoucie
                }
            }

            lock (CacheLock)
            {
                CachedNames[slotTag] = name;
                CachedKinds[slotTag] = kind;
            }
            return true;
        }

        static void ReadDpiAndHz(FileStream fs, byte devIdx, DiscoveredReading r)
        {
            byte fDpi = FindFeature(fs, devIdx, 0x2201);
            if (fDpi != 0)
            {
                var d = Call(fs, devIdx, fDpi, 0x02, 0, 0, 0);
                if (d != null)
                {
                    int dpi = (d[5] << 8) | d[6];
                    if (dpi >= 50 && dpi <= 50000) r.Dpi = dpi;
                }
            }
            byte fRr = FindFeature(fs, devIdx, 0x8060);
            if (fRr != 0)
            {
                var rr = Call(fs, devIdx, fRr, 0x01, 0, 0, 0);
                if (rr != null && rr[4] > 0 && rr[4] <= 20) r.PollingHz = 1000 / rr[4];
            }
            else
            {
                byte fErr = FindFeature(fs, devIdx, 0x8061);
                if (fErr != 0)
                {
                    var rr = Call(fs, devIdx, fErr, 0x02, 0, 0, 0);
                    int[] rates = { 125, 250, 500, 1000, 2000, 4000, 8000 };
                    if (rr != null && rr[4] < rates.Length) r.PollingHz = rates[rr[4]];
                }
            }
        }

        static bool IsReceiverPid(ushort pid)
        {
            return (pid >= 0xC52B && pid <= 0xC54D) || pid == 0xC539 || pid == 0xC547 || pid == 0xC548;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var logi = new List<HidCommon.HidEntry>();
            foreach (var e in entries)
            {
                if (e.Vid != VID || e.UsagePage != 0xFF00 || e.OutLen != 20 || e.InLen != 20) continue;
                if (e.Pid == 0xC232) continue;
                logi.Add(e);
            }
            if (logi.Count == 0) return;

            // Przewodowe przed odbiornikami
            logi.Sort(delegate (HidCommon.HidEntry a, HidCommon.HidEntry b) { return IsReceiverPid(a.Pid).CompareTo(IsReceiverPid(b.Pid)); });

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var e in logi)
            {
                FileStream fs = null;
                try
                {
                    var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                    if (h.IsInvalid) continue;
                    fs = new FileStream(h, FileAccess.ReadWrite, 20, true);

                    bool recv = IsReceiverPid(e.Pid);
                    byte[] indices = recv ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF, 1 };

                    foreach (byte devIdx in indices)
                    {
                        var ping = Call(fs, devIdx, 0x00, 0x01, 0, 0, 0xAA);
                        if (ping == null)
                        {
                            // Jesli nie ma urzadzenia na slocie 1 w jednoslotowym odbiorniku LIGHTSPEED, nie marnuj czasu na 3..6
                            if (recv && devIdx >= 2) break;
                            continue;
                        }

                        string fallback = string.IsNullOrEmpty(e.ProductName) || e.ProductName.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase)
                            ? "" : e.ProductName;
                        string name;
                        DeviceKind kind;
                        if (!ReadDeviceNameAndKind(fs, e.Pid, devIdx, fallback, out name, out kind)) continue;
                        string key = "logi:" + name.ToLowerInvariant().Replace(" ", "_");
                        if (seenKeys.Contains(key)) continue;

                        string mode = devIdx == 0xFF ? "USB" : "2.4G";
                        DiscoveredReading reading = null;

                        byte fUnified = FindFeature(fs, devIdx, 0x1004);
                        if (fUnified != 0)
                        {
                            var r = Call(fs, devIdx, fUnified, 0x01, 0, 0, 0);
                            if (r != null && r[4] <= 100)
                            {
                                byte st = r[6];
                                reading = new DiscoveredReading { Key = key, Name = name, Kind = kind, Percent = r[4], Charging = st == 1 || st == 2 || st == 3, Mode = mode };
                            }
                        }

                        if (reading == null)
                        {
                            byte fStatus = FindFeature(fs, devIdx, 0x1000);
                            if (fStatus != 0)
                            {
                                var r = Call(fs, devIdx, fStatus, 0x00, 0, 0, 0);
                                if (r != null && r[4] <= 100)
                                {
                                    byte st = r[6];
                                    reading = new DiscoveredReading { Key = key, Name = name, Kind = kind, Percent = r[4], Charging = st == 1 || st == 2 || st == 3, Mode = mode };
                                }
                            }
                        }

                        if (reading == null)
                        {
                            byte fVolt = FindFeature(fs, devIdx, 0x1001);
                            if (fVolt != 0)
                            {
                                var r = Call(fs, devIdx, fVolt, 0x00, 0, 0, 0);
                                if (r != null)
                                {
                                    int mv = (r[4] << 8) | r[5];
                                    if (mv >= 2500 && mv <= 4500)
                                    {
                                        reading = new DiscoveredReading
                                        {
                                            Key = key,
                                            Name = name,
                                            Kind = kind,
                                            Percent = VoltageToPercent(mv),
                                            Charging = (r[6] & 0x80) != 0,
                                            Mode = mode,
                                            Detail = string.Format("{0:0.00} V", mv / 1000.0)
                                        };
                                    }
                                }
                            }
                        }

                        if (reading != null)
                        {
                            if (kind == DeviceKind.Mouse) ReadDpiAndHz(fs, devIdx, reading);
                            seenKeys.Add(key);
                            results.Add(reading);
                        }
                    }
                }
                catch { }
                finally { if (fs != null) fs.Dispose(); }
            }
        }
    }

    // 3) Uniwersalny czytnik sluchawek Airoha RACE (ENDORFY Viro Wireless, Audeze Maxwell, Skullcandy PLYR, HyperX Cloud III itd.)
    internal static class AirohaHeadsetReader
    {
        const byte OUT_ID = 0x06;
        const byte IN_ID = 0x07;
        const int REPORT_LEN = 62;

        static int ParseRaceBattery(byte[] r)
        {
            if (r == null || r.Length < 10 || r[0] != IN_ID) return -1;
            int i = 3;
            while (i + 6 <= r.Length)
            {
                if (r[i] != 0x05) { i++; continue; }
                int len = r[i + 2] | (r[i + 3] << 8);
                if (len < 2 || i + 4 + len > r.Length) break;
                ushort op = (ushort)(r[i + 4] | (r[i + 5] << 8));
                if (r[i + 1] == 0x5D && op == 0x0CD6 && len >= 5 && r[i + 6] == 0 && r[i + 8] <= 100)
                    return r[i + 8];
                i += 4 + len;
            }
            return -1;
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.UsagePage != 0xFF13 || e.Usage != 0x0001 || e.InLen != REPORT_LEN || e.OutLen != REPORT_LEN) continue;
                string key = string.Format("airoha:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;
                seen.Add(key);

                string name = string.IsNullOrEmpty(e.ProductName) ? "Wireless Headset" : e.ProductName;
                if (e.Vid == 0x3738 && e.Pid == 0x0072 && name.Equals("Viro Wireless", StringComparison.OrdinalIgnoreCase))
                    name = "ENDORFY Viro Wireless";

                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    var before = new byte[REPORT_LEN];
                    before[0] = IN_ID;
                    bool hasBefore = HidCommon.HidD_GetInputReport(h, before, REPORT_LEN);

                    var req = new byte[REPORT_LEN];
                    byte[] ask = { OUT_ID, 0x07, 0x80, 0x05, 0x5A, 0x03, 0x00, 0xD6, 0x0C, 0x00 };
                    Array.Copy(ask, req, ask.Length);
                    if (!HidCommon.HidD_SetOutputReport(h, req, REPORT_LEN)) continue;

                    int found = -1;
                    const int tries = 10;
                    for (int k = 0; k < tries; k++)
                    {
                        Thread.Sleep(60);
                        var r = new byte[REPORT_LEN];
                        r[0] = IN_ID;
                        if (!HidCommon.HidD_GetInputReport(h, r, REPORT_LEN)) continue;
                        if (hasBefore && BytesEqual(r, before) && k + 1 < tries) continue;
                        int pct = ParseRaceBattery(r);
                        if (pct >= 0) { found = pct; break; }
                    }

                    if (found >= 0)
                        results.Add(new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = found, Charging = false, Mode = "2.4G" });
                    else
                        results.Add(new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 4) Razer bezprzewodowe myszki i klawiatury (VID 0x1532, 90B Feature Report)
    internal static class RazerReader
    {
        const ushort VID = 0x1532;

        static byte[] SendFeature(SafeFileHandle h, byte txId, byte cmdClass, byte cmdId, byte dataSize, byte arg0)
        {
            var buf = new byte[91]; // [0]=ReportID 0x00, [1..90]=Razer 90B packet
            buf[0] = 0x00;
            buf[1] = 0x00; // status
            buf[2] = txId;
            buf[6] = dataSize;
            buf[7] = cmdClass;
            buf[8] = cmdId;
            buf[9] = arg0;
            byte crc = 0;
            for (int i = 3; i <= 88; i++) crc ^= buf[i];
            buf[89] = crc;

            if (!HidCommon.HidD_SetFeature(h, buf, 91)) return null;
            Thread.Sleep(40);
            var resp = new byte[91];
            resp[0] = 0x00;
            if (!HidCommon.HidD_GetFeature(h, resp, 91)) return null;
            if (resp[1] != 0x02 || resp[7] != cmdClass || resp[8] != cmdId) return null;
            return resp;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<ushort>();
            foreach (var e in entries)
            {
                if (e.Vid != VID || e.FeatLen != 91 || seen.Contains(e.Pid)) continue;
                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    byte[] txIds = { 0x1F, 0x3F, 0xFF };
                    byte[] bat = null;
                    byte usedTx = 0x1F;
                    foreach (byte tx in txIds)
                    {
                        bat = SendFeature(h, tx, 0x07, 0x80, 0x02, 0x00);
                        if (bat != null) { usedTx = tx; break; }
                    }
                    if (bat == null) continue;

                    seen.Add(e.Pid);
                    int raw = bat[10]; // 0..255
                    int pct = Math.Max(0, Math.Min(100, (int)Math.Round(raw * 100.0 / 255.0)));
                    var chgResp = SendFeature(h, usedTx, 0x07, 0x84, 0x02, 0x00);
                    bool chg = chgResp != null && chgResp[10] != 0;

                    string name = string.IsNullOrEmpty(e.ProductName) ? string.Format("Razer {0:X4}", e.Pid) : e.ProductName;
                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                    var dr = new DiscoveredReading
                    {
                        Key = string.Format("razer:{0:x4}", e.Pid),
                        Name = name,
                        Kind = kind,
                        Percent = pct,
                        Charging = chg,
                        Mode = name.ToLowerInvariant().Contains("wired") ? "USB" : "2.4G"
                    };

                    if (kind == DeviceKind.Mouse)
                    {
                        var dpiR = SendFeature(h, usedTx, 0x04, 0x85, 0x07, 0x00);
                        if (dpiR != null)
                        {
                            int dpi = (dpiR[10] << 8) | dpiR[11];
                            if (dpi >= 50 && dpi <= 50000) dr.Dpi = dpi;
                        }
                        var pollR = SendFeature(h, usedTx, 0x00, 0x85, 0x01, 0x00);
                        if (pollR != null && pollR[9] > 0 && pollR[9] <= 16)
                            dr.PollingHz = 1000 / pollR[9];
                    }
                    results.Add(dr);
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 5) Sluchawki bezprzewodowe HyperX (Cloud Alpha, Cloud II HP/Kingston, Cloud III S, Cloud Flight;
    //    Cloud III Wireless 03F0:05B7 obsluguje juz AirohaHeadsetReader)
    internal static class HyperXHeadsetReader
    {
        const ushort VID_HP = 0x03F0;
        const ushort VID_KINGSTON = 0x0951;

        static byte[] WriteAndRead(FileStream fs, byte[] req, int readLen, int writeWaitMs, int readTimeoutMs)
        {
            if (!fs.WriteAsync(req, 0, req.Length).Wait(600)) return null;
            if (writeWaitMs > 0) Thread.Sleep(writeWaitMs);
            var ib = new byte[readLen];
            var t = fs.ReadAsync(ib, 0, readLen);
            if (!t.Wait(readTimeoutMs)) return null;
            return ib;
        }

        static int FlightVoltageToPercent(int mv)
        {
            if (mv <= 3648) return Math.Max(0, (int)Math.Round(0.00125 * mv));
            if (mv > 3975) return 100;
            double v = mv;
            double p = 0.00000002547505 * Math.Pow(v, 4) - 0.0003900299 * Math.Pow(v, 3)
                     + 2.238321 * Math.Pow(v, 2) - 5706.256 * v + 5452299.0;
            return Math.Max(0, Math.Min(100, (int)Math.Round(p)));
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.Vid != VID_HP && e.Vid != VID_KINGSTON) continue;
                string key = string.Format("hyperx:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;

                // Cloud III S Wireless (03F0:02CC, UP 0x01C0, 64B)
                if (e.Vid == VID_HP && e.Pid == 0x02CC && e.UsagePage == 0x01C0 && e.OutLen >= 64 && e.InLen >= 64)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud III S Wireless" : e.ProductName;
                    var dr = ReadCloud3S(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud Alpha Wireless (03F0:098D, 31B)
                if (e.Vid == VID_HP && e.Pid == 0x098D && e.OutLen >= 31 && e.InLen >= 31)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud Alpha Wireless" : e.ProductName;
                    var dr = ReadCloudAlpha(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud II Wireless HP (03F0:0696 / 03F0:018B, UP 0xFF90, 52B out / 20B in)
                if (e.Vid == VID_HP && (e.Pid == 0x0696 || e.Pid == 0x018B) && e.UsagePage == 0xFF90 && e.OutLen >= 52 && e.InLen >= 20)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud II Wireless" : e.ProductName;
                    var dr = ReadCloud2Hp(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud II Wireless Kingston (0951:1718, 62B out / 64B in)
                if (e.Vid == VID_KINGSTON && e.Pid == 0x1718 && e.OutLen >= 62 && e.InLen >= 64)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud II Wireless" : e.ProductName;
                    var dr = ReadCloud2Kingston(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud Flight (0951:16C4 / 0951:1723, 20B)
                if (e.Vid == VID_KINGSTON && (e.Pid == 0x16C4 || e.Pid == 0x1723) && e.OutLen >= 20 && e.InLen >= 20)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud Flight" : e.ProductName;
                    var dr = ReadCloudFlight(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                }
            }
        }

        static DiscoveredReading ReadCloud3S(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x0C; req[1] = 0x02; req[2] = 0x03; req[3] = 0x01; req[4] = 0x00; req[5] = 0x06;
                var rb = WriteAndRead(fs, req, e.InLen, 30, 800);
                if (rb == null || rb[0] != 0x0C || rb[5] != 0x06 || rb[6] > 100) return null;
                int pct = rb[6];
                int mv = (rb[7] << 8) | rb[8];

                req[5] = 0x48;
                var rc = WriteAndRead(fs, req, e.InLen, 30, 800);
                bool chg = rc != null && rc[0] == 0x0C && rc[5] == 0x48 && rc[6] == 1;
                return new DiscoveredReading
                {
                    Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G",
                    Detail = (mv >= 2500 && mv <= 4500) ? string.Format("{0:0.00} V", mv / 1000.0) : null
                };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloudAlpha(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x21; req[1] = 0xBB; req[2] = 0x03;
                var conn = WriteAndRead(fs, req, e.InLen, 20, 800);
                if (conn == null || conn[3] == 0x01) return null;

                req[2] = 0x0C;
                var rc = WriteAndRead(fs, req, e.InLen, 20, 800);
                bool chg = rc != null && rc[3] == 0x01;

                req[2] = 0x0B;
                var rb = WriteAndRead(fs, req, e.InLen, 20, 800);
                if (rb == null || rb[3] > 100) return null;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = rb[3], Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloud2Hp(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(e.InLen, e.OutLen), true);
                var req = new byte[e.OutLen];
                req[0] = 0x06; req[1] = 0xFF; req[2] = 0xBB; req[3] = 0x02;
                var rb = WriteAndRead(fs, req, e.InLen, 80, 800);
                if (rb == null || rb[0] != 0x06 || rb[1] != 0xFF || rb[2] != 0xBB || rb[3] != 0x02 || rb[7] > 100) return null;
                int pct = rb[7];

                req[3] = 0x03;
                var rc = WriteAndRead(fs, req, e.InLen, 80, 800);
                bool chg = rc != null && rc[3] == 0x03 && rc[4] == 1;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloud2Kingston(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(e.InLen, e.OutLen), true);
                byte[] hdr = { 0x06, 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB };
                var req = new byte[e.OutLen];
                Array.Copy(hdr, req, hdr.Length);
                req[15] = 0x02;
                var rb = WriteAndRead(fs, req, e.InLen, 80, 800);
                if (rb == null || rb[0] != 0x0B || rb[2] != 0xBB || rb[3] != 0x02 || rb[7] > 100) return null;
                int pct = rb[7];

                req[15] = 0x03;
                var rc = WriteAndRead(fs, req, e.InLen, 80, 800);
                bool chg = rc != null && rc[0] == 0x0B && rc[3] == 0x03 && rc[4] == 1;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloudFlight(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x21; req[1] = 0xFF; req[2] = 0x05;
                var rb = WriteAndRead(fs, req, e.InLen, 30, 1000);
                if (rb == null) return null;
                int mv = (rb[3] << 8) | rb[4];
                if (mv < 2500 || mv > 5000) return null;
                bool chg = mv > 0x100B;
                int pct = chg ? 100 : FlightVoltageToPercent(mv);
                return new DiscoveredReading
                {
                    Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G",
                    Detail = string.Format("{0:0.00} V", mv / 1000.0)
                };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }
    }

    // 6) Redragon i inne myszki 2.4G na ukladach CompX / Areson (VID 0x25A7 / 0x3554, 17B GetPower 0x08/0x04)
    internal static class CompXRedragonReader
    {
        const ushort VID_ARESON = 0x25A7;
        const ushort VID_COMPX = 0x3554;

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.Vid != VID_ARESON && e.Vid != VID_COMPX) continue;
                if (e.FeatLen != 17 && e.OutLen != 17) continue;
                string key = string.Format("compx:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;

                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    // 17-bajtowe zapytanie GetPower: [0]=0x08, [1]=0x04, [16]=0x49 (suma mod 256 == 0x55)
                    var req = new byte[17];
                    req[0] = 0x08; req[1] = 0x04; req[16] = 0x49;
                    bool sent = (e.FeatLen == 17) && HidCommon.HidD_SetFeature(h, req, 17);
                    if (!sent && e.OutLen == 17) sent = HidCommon.HidD_SetOutputReport(h, req, 17);
                    if (!sent) continue;

                    Thread.Sleep(50);
                    var resp = new byte[17];
                    resp[0] = 0x08;
                    bool got = (e.FeatLen == 17) && HidCommon.HidD_GetFeature(h, resp, 17);
                    if (!got || resp[1] != 0x04)
                    {
                        resp = new byte[17];
                        resp[0] = 0x09;
                        got = (e.InLen == 17) && HidCommon.HidD_GetInputReport(h, resp, 17);
                    }
                    if (!got || resp[1] != 0x04 || resp[2] != 0x00) continue;

                    int raw = resp[6];
                    if (raw == 0 || raw > 100) continue;
                    int pct = raw <= 10 ? raw * 10 : raw;
                    bool chg = resp[7] != 0;

                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "Redragon / CompX Mouse" : e.ProductName;
                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                    results.Add(new DiscoveredReading
                    {
                        Key = key, Name = name, Kind = kind, Percent = pct, Charging = chg, Mode = "2.4G"
                    });
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 7) Uniwersalny czytnik Bluetooth (Windows PnP DEVPKEY_Bluetooth_Battery — dowolne sluchawki, myszki, klawiatury, pady BT)
    internal static class BluetoothPnPReader
    {
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevs(IntPtr g, string enumerator, IntPtr hw, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint idx, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint propType, byte[] buf, int bufSize, out int reqSize, uint flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        static readonly DEVPROPKEY PKEY_NAME = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        static readonly DEVPROPKEY PKEY_DESC = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 2 };
        static readonly DEVPROPKEY PKEY_BATT = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        static readonly DEVPROPKEY PKEY_CONN = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

        static string GetStr(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY k)
        {
            uint t; int req; var b = new byte[512];
            if (!SetupDiGetDeviceProperty(set, ref d, ref k, out t, b, b.Length, out req, 0) || req < 2) return null;
            return Encoding.Unicode.GetString(b, 0, req).TrimEnd('\0').Trim();
        }

        static int GetByte(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY k)
        {
            uint t; int req; var b = new byte[16];
            if (!SetupDiGetDeviceProperty(set, ref d, ref k, out t, b, b.Length, out req, 0) || req < 1) return -1;
            return b[0];
        }

        public static void Poll(List<DiscoveredReading> results)
        {
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, 0x06); // DIGCF_ALLCLASSES | DIGCF_PRESENT
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return;
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                for (uint i = 0; ; i++)
                {
                    var d = new SP_DEVINFO_DATA(); d.cbSize = Marshal.SizeOf(d);
                    if (!SetupDiEnumDeviceInfo(set, i, ref d)) break;
                    int bat = GetByte(set, ref d, PKEY_BATT);
                    if (bat < 0 || bat > 100) continue;
                    int conn = GetByte(set, ref d, PKEY_CONN);
                    if (conn == 0) continue; // niepolaczone — nie zasmiecaj paska zadan

                    string name = GetStr(set, ref d, PKEY_NAME) ?? GetStr(set, ref d, PKEY_DESC);
                    if (string.IsNullOrEmpty(name)) continue;
                    // Usuwamy dopiski Windows typu " Hands-Free AG Audio"
                    int hf = name.IndexOf(" Hands-Free", StringComparison.OrdinalIgnoreCase);
                    if (hf > 0) name = name.Substring(0, hf).Trim();

                    if (seenNames.Contains(name)) continue;
                    seenNames.Add(name);

                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Headset);
                    results.Add(new DiscoveredReading
                    {
                        Key = "bt:" + name.ToLowerInvariant().Replace(" ", "_"),
                        Name = name,
                        Kind = kind,
                        Percent = bat,
                        Charging = false,
                        Mode = "Bluetooth"
                    });
                }
            }
            catch { }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }

    internal static class DeviceScanner
    {
        public static List<DiscoveredReading> ScanAll()
        {
            var hidEntries = HidCommon.EnumVendorInterfaces();
            var lKrux = new List<DiscoveredReading>();
            var lLogi = new List<DiscoveredReading>();
            var lAiroha = new List<DiscoveredReading>();
            var lRazer = new List<DiscoveredReading>();
            var lHyperX = new List<DiscoveredReading>();
            var lCompX = new List<DiscoveredReading>();
            var lBt = new List<DiscoveredReading>();

            using (var done = new CountdownEvent(7))
            {
                ThreadPool.QueueUserWorkItem(delegate { try { KruxProtocolReader.Poll(hidEntries, lKrux); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { LogitechReader.Poll(hidEntries, lLogi); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { AirohaHeadsetReader.Poll(hidEntries, lAiroha); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { RazerReader.Poll(hidEntries, lRazer); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { HyperXHeadsetReader.Poll(hidEntries, lHyperX); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { CompXRedragonReader.Poll(hidEntries, lCompX); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { BluetoothPnPReader.Poll(lBt); } catch { } done.Signal(); });
                done.Wait(5500);
            }

            var all = new List<DiscoveredReading>();
            all.AddRange(lKrux);
            all.AddRange(lLogi);
            all.AddRange(lRazer);
            all.AddRange(lCompX);
            all.AddRange(lAiroha);
            all.AddRange(lHyperX);
            all.AddRange(lBt);

            // Stabilne sortowanie: Klawiatura -> Myszka -> Sluchawki -> Pad, potem po nazwie
            all.Sort(delegate (DiscoveredReading a, DiscoveredReading b)
            {
                int c = a.Kind.CompareTo(b.Kind);
                return c != 0 ? c : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return all;
        }
    }

    internal static class TaskbarHelper
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr newParent);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        public sealed class TaskbarTarget
        {
            public Screen Screen;
            public IntPtr TaskbarHwnd;
            public Rectangle TaskbarRect;
            public int DefaultRightOffset;
        }

        public static List<TaskbarTarget> FindTaskbars()
        {
            var raw = new List<KeyValuePair<IntPtr, Rectangle>>();
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                var sb = new StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                string cls = sb.ToString();
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                {
                    RECT r;
                    if (GetWindowRect(h, out r) && r.Right > r.Left && r.Bottom > r.Top)
                        raw.Add(new KeyValuePair<IntPtr, Rectangle>(h, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
                }
                return true;
            }, IntPtr.Zero);

            var result = new List<TaskbarTarget>();
            foreach (var scr in Screen.AllScreens)
            {
                IntPtr bestHwnd = IntPtr.Zero;
                Rectangle bestRect = Rectangle.Empty;
                int bestOverlap = 0;

                foreach (var kv in raw)
                {
                    var inter = Rectangle.Intersect(scr.Bounds, kv.Value);
                    int area = inter.Width * inter.Height;
                    if (area > bestOverlap)
                    {
                        bestOverlap = area;
                        bestHwnd = kv.Key;
                        bestRect = kv.Value;
                    }
                }

                if (bestHwnd == IntPtr.Zero) continue;

                result.Add(new TaskbarTarget
                {
                    Screen = scr,
                    TaskbarHwnd = bestHwnd,
                    TaskbarRect = bestRect,
                    DefaultRightOffset = CalcDefaultRightOffset(bestHwnd, bestRect, scr.Primary)
                });
            }
            return result;
        }

        static int CalcDefaultRightOffset(IntPtr tbHwnd, Rectangle tbRect, bool isPrimary)
        {
            if (isPrimary)
            {
                int leftEdge = tbRect.Right - 220;
                bool foundTray = false;
                EnumChildWindows(tbHwnd, delegate (IntPtr ch, IntPtr l)
                {
                    var sb = new StringBuilder(64);
                    GetClassName(ch, sb, sb.Capacity);
                    string cls = sb.ToString();
                    if (cls == "TrayNotifyWnd" || cls == "HaloBattery.OneRing")
                    {
                        RECT r;
                        if (GetWindowRect(ch, out r) && r.Right > r.Left && r.Left >= tbRect.Left)
                        {
                            if (!foundTray || r.Left < leftEdge)
                            {
                                leftEdge = r.Left;
                                foundTray = true;
                            }
                        }
                    }
                    return true;
                }, IntPtr.Zero);

                if (foundTray)
                    return Math.Max(4, tbRect.Right - leftEdge + 2);
                return 260;
            }
            return 94;
        }

        public static string DescribeScreen(Screen scr, int index)
        {
            string pos = "";
            if (scr.Primary) pos = L10n.T("mon_primary");
            else if (scr.Bounds.X < 0) pos = L10n.T("mon_left");
            else if (scr.Bounds.X > 0) pos = L10n.T("mon_right");
            else if (scr.Bounds.Y < 0) pos = L10n.T("mon_top");
            else if (scr.Bounds.Y > 0) pos = L10n.T("mon_bottom");

            string orient = scr.Bounds.Height > scr.Bounds.Width ? L10n.T("mon_portrait") : "";
            return L10n.F("mon_fmt", index, pos, orient, scr.Bounds.Width, scr.Bounds.Height);
        }
    }

    internal static class GlyphRenderer
    {
        public static Bitmap RenderRingBitmap(int width, int height, int ringDiameter, DeviceKind kind, int percent, bool charging, bool sleeping, IconStyle iconStyle, bool lightTaskbar, bool hovered, bool clickableHitBg)
        {
            int scale = 2;
            int hw = width * scale;
            int hh = height * scale;
            int hd = ringDiameter * scale;

            using (var hiBmp = new Bitmap(hw, hh, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(hiBmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    g.Clear(clickableHitBg ? Color.FromArgb(1, 0, 0, 0) : Color.Transparent);

                    if (hovered)
                    {
                        Color hoverBg = lightTaskbar ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255);
                        int padH = 3 * scale, padV = 4 * scale;
                        using (var path = RoundRect(new RectangleF(padH, padV, hw - padH * 2, hh - padV * 2), 6 * scale))
                        using (var br = new SolidBrush(hoverBg))
                            g.FillPath(br, path);
                    }

                    Color fgBase = lightTaskbar ? Color.FromArgb(24, 24, 24) : Color.FromArgb(242, 242, 242);
                    Color trackColor = lightTaskbar ? Color.FromArgb(72, 0, 0, 0) : Color.FromArgb(78, 255, 255, 255);
                    Color fgIcon = (percent < 0 || sleeping) ? Color.FromArgb(145, fgBase) : fgBase;
                    Color arcColor = GetAccentColor(percent, charging, sleeping, fgBase);

                    float ox = (hw - hd) / 2f;
                    float oy = (hh - hd) / 2f;

                    if (iconStyle == IconStyle.RingDevice || iconStyle == IconStyle.RingPercent)
                    {
                        float stroke = hd * 0.082f;
                        float inset = stroke / 2f + 1f;
                        var ring = new RectangleF(ox + inset, oy + inset, hd - inset * 2, hd - inset * 2);

                        using (var pTrack = new Pen(trackColor, stroke))
                            g.DrawEllipse(pTrack, ring);

                        if (percent > 0)
                        {
                            using (var pArc = new Pen(arcColor, stroke))
                            {
                                pArc.StartCap = LineCap.Round;
                                pArc.EndCap = LineCap.Round;
                                float sweep = percent >= 100 ? 360f : Math.Max(8f, percent * 3.6f);
                                g.DrawArc(pArc, ring, -90f, sweep);
                            }
                        }

                        if (iconStyle == IconStyle.RingDevice)
                        {
                            DrawDeviceSymbol(g, kind, ox, oy, hd, fgIcon, percent < 0);
                            if (charging && percent >= 0 && !sleeping)
                                DrawChargingBolt(g, ox, oy, hd);
                        }
                        else
                        {
                            string txt = percent >= 0 ? percent.ToString() : "--";
                            float fSize = txt.Length >= 3 ? hd * 0.35f : hd * 0.46f;
                            using (var f = new Font("Segoe UI", fSize, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            using (var br = new SolidBrush(fgIcon))
                                g.DrawString(txt, f, br, new RectangleF(ox - 2, oy + 1, hd + 4, hd), sf);
                        }
                    }
                    else if (iconStyle == IconStyle.DeviceBar)
                    {
                        // Symbol urzadzenia u gory + poziomy pasek poziomu baterii na dole
                        float symSize = hd * 0.92f;
                        float symX = (hw - symSize) / 2f;
                        float symY = oy - hd * 0.13f;
                        DrawDeviceSymbol(g, kind, symX, symY, symSize, fgIcon, percent < 0);
                        if (charging && percent >= 0 && !sleeping)
                            DrawChargingBolt(g, symX + hd * 0.08f, symY, symSize * 0.92f);

                        float barW = hd * 0.92f;
                        float barH = Math.Max(4f, hd * 0.18f);
                        float barX = (hw - barW) / 2f;
                        float barY = oy + hd * 0.78f;
                        var trackRc = new RectangleF(barX, barY, barW, barH);
                        using (var tp = RoundRect(trackRc, barH / 2f))
                        using (var tb = new SolidBrush(trackColor))
                            g.FillPath(tb, tp);

                        if (percent > 0)
                        {
                            float fw = Math.Max(barH, barW * (Math.Min(100, percent) / 100f));
                            using (var fp = RoundRect(new RectangleF(barX, barY, fw, barH), barH / 2f))
                            using (var fb = new SolidBrush(arcColor))
                                g.FillPath(fb, fp);
                        }
                    }
                    else if (iconStyle == IconStyle.PercentBar)
                    {
                        // Wyrazna liczba procentow u gory + zaokraglony pasek postepu pod spodem
                        string txt = percent >= 0 ? percent.ToString() : "--";
                        float fSize = txt.Length >= 3 ? hd * 0.44f : hd * 0.56f;
                        using (var f = new Font("Segoe UI", fSize, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var br = new SolidBrush(fgIcon))
                            g.DrawString(txt, f, br, new RectangleF(ox - 6, oy - hd * 0.02f, hd + 12, hd * 0.74f), sf);

                        float barW = hd * 0.92f;
                        float barH = Math.Max(4f, hd * 0.18f);
                        float barX = (hw - barW) / 2f;
                        float barY = oy + hd * 0.78f;
                        using (var tp = RoundRect(new RectangleF(barX, barY, barW, barH), barH / 2f))
                        using (var tb = new SolidBrush(trackColor))
                            g.FillPath(tb, tp);

                        if (percent > 0)
                        {
                            float fw = Math.Max(barH, barW * (Math.Min(100, percent) / 100f));
                            using (var fp = RoundRect(new RectangleF(barX, barY, fw, barH), barH / 2f))
                            using (var fb = new SolidBrush(arcColor))
                                g.FillPath(fb, fp);
                        }
                    }
                    else if (iconStyle == IconStyle.BatteryHorizontal)
                    {
                        // Nowoczesna zaokraglona bateria pozioma z biegunem po prawej
                        float stroke = Math.Max(2.2f, hd * 0.072f);
                        float bw = hd * 0.86f;
                        float bh = hd * 0.56f;
                        float nubW = hd * 0.10f;
                        float nubH = bh * 0.42f;
                        float totalW = bw + nubW + hd * 0.04f;
                        float bx = (hw - totalW) / 2f;
                        float by = (hh - bh) / 2f;

                        using (var pBody = RoundRect(new RectangleF(bx, by, bw, bh), bh * 0.24f))
                        using (var pen = new Pen(fgIcon, stroke))
                            g.DrawPath(pen, pBody);

                        // Biegun baterii po prawej
                        float nx = bx + bw + hd * 0.045f;
                        float ny = by + (bh - nubH) / 2f;
                        using (var pNub = RoundRect(new RectangleF(nx, ny, nubW, nubH), nubW * 0.42f))
                        using (var nb = new SolidBrush(fgIcon))
                            g.FillPath(nb, pNub);

                        // Wypelnienie w srodku
                        float pad = stroke * 1.25f;
                        float innerW = bw - pad * 2f;
                        float innerH = bh - pad * 2f;
                        if (percent > 0 && innerW > 2f && innerH > 2f)
                        {
                            float fw = Math.Max(innerH * 0.5f, innerW * (Math.Min(100, percent) / 100f));
                            using (var pFill = RoundRect(new RectangleF(bx + pad, by + pad, fw, innerH), Math.Max(1.5f, innerH * 0.18f)))
                            using (var fb = new SolidBrush(arcColor))
                                g.FillPath(fb, pFill);
                        }
                        else if (percent < 0)
                        {
                            using (var br = new SolidBrush(fgIcon))
                                g.FillRectangle(br, bx + bw * 0.34f, by + bh * 0.45f, bw * 0.32f, stroke * 0.85f);
                        }

                        if (charging && percent >= 0 && !sleeping)
                        {
                            float cx = bx + bw * 0.50f;
                            float cy = by + bh * 0.50f;
                            float u = bh * 0.036f;
                            PointF[] bolt = {
                                new PointF(cx + 2.5f * u, cy - 11f * u),
                                new PointF(cx - 7.5f * u, cy + 1.5f * u),
                                new PointF(cx - 0.5f * u, cy + 1.5f * u),
                                new PointF(cx - 3.5f * u, cy + 11f * u),
                                new PointF(cx + 7.5f * u, cy - 1.5f * u),
                                new PointF(cx + 0.5f * u, cy - 1.5f * u)
                            };
                            using (var outline = new Pen(lightTaskbar ? Color.FromArgb(220, 240, 240, 240) : Color.FromArgb(220, 22, 22, 22), Math.Max(2.2f, stroke * 0.85f)))
                            {
                                outline.LineJoin = LineJoin.Round;
                                g.DrawPolygon(outline, bolt);
                            }
                            using (var yb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                                g.FillPolygon(yb, bolt);
                        }
                    }
                    else
                    {
                        // GaugeArc: otwarty u dolu luk 260 stopni (styl smartwatch / HUD) + symbol urzadzenia
                        float stroke = hd * 0.095f;
                        float inset = stroke / 2f + 1f;
                        var arcRc = new RectangleF(ox + inset, oy + inset, hd - inset * 2, hd - inset * 2);

                        using (var pTrack = new Pen(trackColor, stroke))
                        {
                            pTrack.StartCap = LineCap.Round;
                            pTrack.EndCap = LineCap.Round;
                            g.DrawArc(pTrack, arcRc, 140f, 260f);
                        }

                        if (percent > 0)
                        {
                            using (var pArc = new Pen(arcColor, stroke))
                            {
                                pArc.StartCap = LineCap.Round;
                                pArc.EndCap = LineCap.Round;
                                float sweep = Math.Max(8f, 260f * (Math.Min(100, percent) / 100f));
                                g.DrawArc(pArc, arcRc, 140f, sweep);
                            }
                        }

                        DrawDeviceSymbol(g, kind, ox + hd * 0.04f, oy + hd * 0.02f, hd * 0.92f, fgIcon, percent < 0);
                        if (charging && percent >= 0 && !sleeping)
                            DrawChargingBolt(g, ox, oy, hd);
                    }
                }

                var outBmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                using (var g2 = Graphics.FromImage(outBmp))
                {
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.SmoothingMode = SmoothingMode.HighQuality;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.DrawImage(hiBmp, 0, 0, width, height);
                }
                return outBmp;
            }
        }

        public static Color GetAccentColor(int percent, bool charging, bool sleeping, Color normalColor)
        {
            if (percent < 0 || sleeping) return Color.FromArgb(150, normalColor);
            if (charging) return Color.FromArgb(56, 189, 248);
            if (percent <= 15) return Color.FromArgb(239, 68, 68);
            if (percent <= 25) return Color.FromArgb(245, 158, 11);
            return normalColor;
        }

        public static void DrawDeviceSymbol(Graphics g, DeviceKind kind, float ox, float oy, float s, Color fg, bool disconnected)
        {
            if (kind == DeviceKind.Keyboard) DrawKeyboardGlyph(g, ox, oy, s, fg, disconnected);
            else if (kind == DeviceKind.Mouse) DrawMouseGlyph(g, ox, oy, s, fg, disconnected);
            else if (kind == DeviceKind.Gamepad) DrawGamepadGlyph(g, ox, oy, s, fg, disconnected);
            else DrawHeadsetGlyph(g, ox, oy, s, fg, disconnected);
        }

        static void DrawKeyboardGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float kw = s * 0.56f, kh = s * 0.38f;
            float kx = ox + (s - kw) / 2f, ky = oy + (s - kh) / 2f;
            using (var pen = new Pen(fg, s * 0.056f))
            using (var path = RoundRect(new RectangleF(kx, ky, kw, kh), s * 0.075f))
                g.DrawPath(pen, path);

            using (var br = new SolidBrush(fg))
            {
                if (disconnected)
                {
                    float lh = s * 0.055f;
                    g.FillRectangle(br, kx + kw * 0.28f, ky + (kh - lh) / 2f, kw * 0.44f, lh);
                    return;
                }
                float dotW = s * 0.066f, dotH = s * 0.058f, gap = s * 0.042f;
                float startX = ox + (s - (4 * dotW + 3 * gap)) / 2f;
                for (int i = 0; i < 4; i++)
                    g.FillRectangle(br, startX + i * (dotW + gap), ky + kh * 0.22f, dotW, dotH);
                float spW = kw * 0.50f;
                g.FillRectangle(br, ox + (s - spW) / 2f, ky + kh * 0.58f, spW, dotH);
            }
        }

        static void DrawMouseGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float mw = s * 0.35f, mh = s * 0.52f;
            float mx = ox + (s - mw) / 2f, my = oy + (s - mh) / 2f;
            using (var pen = new Pen(fg, s * 0.058f))
            using (var path = RoundRect(new RectangleF(mx, my, mw, mh), mw * 0.48f))
                g.DrawPath(pen, path);
            if (!disconnected)
            {
                float ww = s * 0.062f, wh = s * 0.125f;
                using (var br = new SolidBrush(fg))
                using (var wp = RoundRect(new RectangleF(ox + (s - ww) / 2f, my + mh * 0.17f, ww, wh), ww * 0.45f))
                    g.FillPath(br, wp);
            }
        }

        static void DrawHeadsetGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float u = s / 64f;
            float arcW = 32f * u, arcH = 30f * u;
            float ax = ox + (s - arcW) / 2f, ay = oy + 16f * u;
            using (var pen = new Pen(fg, 3.6f * u))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, ax, ay, arcW, arcH, 180f, 180f);
            }
            float cupW = 8.2f * u, cupH = 14.5f * u, cupY = oy + 30.5f * u;
            using (var br = new SolidBrush(fg))
            using (var leftCup = RoundRect(new RectangleF(ax - 1.5f * u, cupY, cupW, cupH), 3.4f * u))
            using (var rightCup = RoundRect(new RectangleF(ax + arcW - cupW + 1.5f * u, cupY, cupW, cupH), 3.4f * u))
            {
                g.FillPath(br, leftCup);
                g.FillPath(br, rightCup);
            }
            if (disconnected)
            {
                using (var br = new SolidBrush(fg))
                    g.FillRectangle(br, ox + 26f * u, oy + 36f * u, 12f * u, 3.2f * u);
            }
        }

        static void DrawGamepadGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float u = s / 64f;
            float gw = 36f * u, gh = 22f * u;
            float gx = ox + (s - gw) / 2f, gy = oy + (s - gh) / 2f;
            using (var pen = new Pen(fg, 3.4f * u))
            using (var path = RoundRect(new RectangleF(gx, gy, gw, gh), 9f * u))
                g.DrawPath(pen, path);

            if (!disconnected)
            {
                using (var br = new SolidBrush(fg))
                {
                    // Krzyzak po lewej
                    g.FillRectangle(br, gx + 7f * u, gy + 9.5f * u, 9f * u, 3f * u);
                    g.FillRectangle(br, gx + 10f * u, gy + 6.5f * u, 3f * u, 9f * u);
                    // Dwa przyciski po prawej
                    g.FillEllipse(br, gx + 23f * u, gy + 7f * u, 3.8f * u, 3.8f * u);
                    g.FillEllipse(br, gx + 27f * u, gy + 11f * u, 3.8f * u, 3.8f * u);
                }
            }
        }

        static void DrawChargingBolt(Graphics g, float ox, float oy, float s)
        {
            float u = s / 64f;
            PointF[] bolt = {
                new PointF(ox + 49f * u, oy + 9f * u),
                new PointF(ox + 40f * u, oy + 22f * u),
                new PointF(ox + 46f * u, oy + 22f * u),
                new PointF(ox + 42f * u, oy + 33f * u),
                new PointF(ox + 53f * u, oy + 19f * u),
                new PointF(ox + 47f * u, oy + 19f * u)
            };
            using (var yb = new SolidBrush(Color.FromArgb(56, 189, 248)))
                g.FillPolygon(yb, bolt);
        }

        public static GraphicsPath RoundRect(RectangleF rc, float r)
        {
            var p = new GraphicsPath();
            float d = Math.Min(r * 2, Math.Min(rc.Width, rc.Height));
            if (d <= 0.1f) { p.AddRectangle(rc); return p; }
            p.AddArc(rc.X, rc.Y, d, d, 180, 90);
            p.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
            p.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
            p.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal sealed class HoverTooltip : Form
    {
        string text = "";

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;
                return cp;
            }
        }

        public HoverTooltip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(36, 36, 36);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int r = 3; DwmSetWindowAttribute(Handle, 33, ref r, sizeof(int)); } catch { }
        }

        public void ShowAbove(Rectangle anchor, string tipText)
        {
            text = tipText ?? "";
            string[] lines = text.Split('\n');
            int maxW = 0, totalH = 0;
            using (var f = new Font("Segoe UI", 9f))
            {
                foreach (var ln in lines)
                {
                    var sz = TextRenderer.MeasureText(ln, f);
                    if (sz.Width > maxW) maxW = sz.Width;
                    totalH += sz.Height;
                }
            }
            Width = maxW + 18;
            Height = totalH + 12 + (lines.Length > 1 ? (lines.Length - 1) * 2 : 0);

            var scr = Screen.FromPoint(new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2));
            var wa = scr.WorkingArea;
            int x = Math.Max(wa.Left + 6, Math.Min(anchor.Left + (anchor.Width - Width) / 2, wa.Right - Width - 6));
            int y = anchor.Top - Height - 6;
            if (y < scr.Bounds.Top + 4) y = anchor.Bottom + 6;
            Location = new Point(x, y);

            Invalidate();
            ShowWindow(Handle, 4);
        }

        public void HideTip() { if (Visible) Hide(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var pen = new Pen(Color.FromArgb(72, 72, 72), 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            string[] lines = text.Split('\n');
            int y = 6;
            using (var f = new Font("Segoe UI", 9f))
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var sz = TextRenderer.MeasureText(lines[i], f);
                    Color col = i == 0 ? Color.FromArgb(242, 242, 242) : Color.FromArgb(160, 210, 255);
                    TextRenderer.DrawText(g, lines[i], f, new Rectangle(0, y, Width, sz.Height), col,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    y += sz.Height + 2;
                }
            }
        }
    }

    internal sealed class TaskbarRingWindow : NativeWindow, IDisposable
    {
        const int WS_POPUP = unchecked((int)0x80000000);
        const int WS_CHILD = 0x40000000;
        const int WS_VISIBLE = 0x10000000;
        const int WS_CLIPSIBLINGS = 0x04000000;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_NOPARENTNOTIFY = 0x00000004;
        const int GWL_STYLE = -16;

        const int WM_MOUSEMOVE = 0x0200;
        const int WM_MOUSELEAVE = 0x02A3;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_RBUTTONUP = 0x0205;

        const byte AC_SRC_OVER = 0;
        const byte AC_SRC_ALPHA = 1;
        const int ULW_ALPHA = 2;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize, dwFlags; public IntPtr hwndTrack; public int dwHoverTime; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
        [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out TaskbarHelper.RECT r);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);

        public readonly string DeviceKey;
        public readonly DeviceKind Kind;
        public readonly string MonitorName;
        public readonly IntPtr TaskbarHwnd;
        public Rectangle TaskbarRect { get; private set; }
        public int RightOffset { get; private set; }

        readonly int winW = 36;
        readonly int winH;
        int ringDia = 24;

        bool hovered;
        bool trackingMouse;
        bool mouseDown;
        bool dragging;
        int dragStartCursorX;
        int dragStartRightOffset;

        int lastPercent = -1;
        bool lastCharging;
        bool lastSleeping = true;
        IconStyle lastStyle = IconStyle.RingDevice;
        bool lastLight;

        public event Action<TaskbarRingWindow> LeftClicked;
        public event Action<TaskbarRingWindow, Point> RightClicked;
        public event Action<TaskbarRingWindow, bool> HoverChanged;
        public event Action<TaskbarRingWindow, int> OffsetCommitted;

        public TaskbarRingWindow(string deviceKey, DeviceKind kind, TaskbarHelper.TaskbarTarget target, int rightOffset)
        {
            DeviceKey = deviceKey;
            Kind = kind;
            MonitorName = target.Screen.DeviceName;
            TaskbarHwnd = target.TaskbarHwnd;
            TaskbarRect = target.TaskbarRect;
            winH = Math.Max(32, Math.Min(64, target.TaskbarRect.Height));
            RightOffset = ClampOffset(rightOffset);

            var cp = new CreateParams();
            cp.Caption = "TaskbarBatteryRing_" + deviceKey;
            cp.Style = WS_POPUP | WS_CLIPSIBLINGS;
            cp.ExStyle = WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOPARENTNOTIFY;
            cp.Parent = IntPtr.Zero;
            cp.X = target.TaskbarRect.Left + CalcLocalX();
            cp.Y = target.TaskbarRect.Top + Math.Max(0, (TaskbarRect.Height - winH) / 2);
            cp.Width = winW;
            cp.Height = winH;
            CreateHandle(cp);

            SetWindowLong(Handle, GWL_STYLE, WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS);
            TaskbarHelper.SetParent(Handle, TaskbarHwnd);
            BringToTop();
        }

        public void BringToTop()
        {
            if (Handle == IntPtr.Zero) return;
            int x = CalcLocalX();
            int y = Math.Max(0, (TaskbarRect.Height - winH) / 2);
            TaskbarHelper.SetWindowPos(Handle, IntPtr.Zero, x, y, winW, winH, 0x0070);
        }

        int ClampOffset(int off)
        {
            int max = Math.Max(0, TaskbarRect.Width - winW);
            return Math.Max(0, Math.Min(off, max));
        }

        int CalcLocalX() { return Math.Max(0, TaskbarRect.Width - RightOffset - winW); }

        public Rectangle GetScreenRect()
        {
            TaskbarHelper.RECT r;
            if (Handle != IntPtr.Zero && GetWindowRect(Handle, out r))
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return new Rectangle(TaskbarRect.Left + CalcLocalX(), TaskbarRect.Top, winW, winH);
        }

        public void Render(int percent, bool charging, bool sleeping, IconStyle style, bool lightTaskbar, int ringDiameter)
        {
            lastPercent = percent;
            lastCharging = charging;
            lastSleeping = sleeping;
            lastStyle = style;
            lastLight = lightTaskbar;
            ringDia = Math.Max(18, Math.Min(30, ringDiameter));
            Redraw();
        }

        void Redraw()
        {
            if (Handle == IntPtr.Zero) return;
            using (var bmp = GlyphRenderer.RenderRingBitmap(winW, winH, ringDia, Kind, lastPercent, lastCharging, lastSleeping, lastStyle, lastLight, hovered, true))
            {
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBmp = IntPtr.Zero;
                IntPtr oldObj = IntPtr.Zero;
                try
                {
                    hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                    oldObj = SelectObject(memDc, hBmp);
                    var size = new SIZE { cx = winW, cy = winH };
                    var srcPt = new POINT { X = 0, Y = 0 };
                    var dstPt = new POINT { X = CalcLocalX(), Y = Math.Max(0, (TaskbarRect.Height - winH) / 2) };
                    var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
                    UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
                }
                finally
                {
                    if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
                    if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEMOVE:
                    if (!trackingMouse)
                    {
                        trackingMouse = true;
                        var tme = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)), dwFlags = 2, hwndTrack = Handle };
                        TrackMouseEvent(ref tme);
                    }
                    if (!hovered)
                    {
                        hovered = true;
                        Redraw();
                        var hc = HoverChanged;
                        if (hc != null) hc(this, true);
                    }
                    if (mouseDown)
                    {
                        POINT pt;
                        if (GetCursorPos(out pt))
                        {
                            int dx = pt.X - dragStartCursorX;
                            if (!dragging && Math.Abs(dx) > 5)
                            {
                                dragging = true;
                                var hc2 = HoverChanged;
                                if (hc2 != null) hc2(this, false);
                            }
                            if (dragging)
                            {
                                RightOffset = ClampOffset(dragStartRightOffset - dx);
                                BringToTop();
                            }
                        }
                    }
                    return;

                case WM_MOUSELEAVE:
                    trackingMouse = false;
                    if (hovered)
                    {
                        hovered = false;
                        Redraw();
                        var hc = HoverChanged;
                        if (hc != null) hc(this, false);
                    }
                    return;

                case WM_LBUTTONDOWN:
                    POINT downPt;
                    GetCursorPos(out downPt);
                    mouseDown = true;
                    dragging = false;
                    dragStartCursorX = downPt.X;
                    dragStartRightOffset = RightOffset;
                    SetCapture(Handle);
                    return;

                case WM_LBUTTONUP:
                    if (mouseDown)
                    {
                        mouseDown = false;
                        ReleaseCapture();
                        if (dragging)
                        {
                            dragging = false;
                            var oc = OffsetCommitted;
                            if (oc != null) oc(this, RightOffset);
                        }
                        else
                        {
                            var lc = LeftClicked;
                            if (lc != null) lc(this);
                        }
                    }
                    return;

                case WM_RBUTTONUP:
                    POINT rpt;
                    GetCursorPos(out rpt);
                    var rc = RightClicked;
                    if (rc != null) rc(this, new Point(rpt.X, rpt.Y));
                    return;
            }
            base.WndProc(ref m);
        }

        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    internal sealed class PopupCard : Form
    {
        const int WM_DEVICECHANGE = 0x0219;
        const int DBT_DEVICEARRIVAL = 0x8000;
        const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        const int DBT_DEVNODES_CHANGED = 0x0007;
        const int DBT_DEVTYP_DEVICEINTERFACE = 5;

        [StructLayout(LayoutKind.Sequential)]
        struct DEV_BROADCAST_DEVICEINTERFACE
        {
            public int dbcc_size, dbcc_devicetype, dbcc_reserved;
            public Guid dbcc_classguid;
            public short dbcc_name;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterDeviceNotification(IntPtr recipient, IntPtr notificationFilter, int flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterDeviceNotification(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);

        readonly int wmTaskbarCreated;
        IntPtr devNotifyHandle = IntPtr.Zero;
        public event EventHandler DeviceChanged;
        public event EventHandler TaskbarRecreated;
        public event EventHandler RefreshRequested;
        public event EventHandler SettingsRequested;

        readonly List<DeviceState> rows = new List<DeviceState>();
        readonly List<Rectangle> rowRects = new List<Rectangle>();
        Rectangle anchorRect;
        Rectangle refreshBtnRect;
        Rectangle settingsBtnRect;
        Rectangle backBtnRect;

        string selectedKey; // null = widok listy, non-null = widok szczegolowy tego urzadzenia
        int hoverRow = -1;
        bool hoverRefresh;
        bool hoverSettings;
        bool hoverBack;

        const int CardWidth = 368;
        const int HeaderH = 44;
        const int FooterH = 26;
        const int RowH = 68;
        const int RowGap = 8;
        const int DetailHeight = 360;

        // Kolory Windows 11 Fluent Dark
        static readonly Color ColBg = Color.FromArgb(32, 32, 32);
        static readonly Color ColCard = Color.FromArgb(43, 43, 43);
        static readonly Color ColCardHover = Color.FromArgb(53, 53, 53);
        static readonly Color ColCardBorder = Color.FromArgb(58, 58, 58);
        static readonly Color ColText = Color.FromArgb(245, 245, 245);
        static readonly Color ColMuted = Color.FromArgb(166, 166, 166);
        static readonly Color ColSubtle = Color.FromArgb(128, 128, 128);
        static readonly Color ColAccentBlue = Color.FromArgb(96, 205, 255);
        static readonly Color ColAccentGreen = Color.FromArgb(108, 203, 95);

        public PopupCard()
        {
            wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(CardWidth, 240);
            DoubleBuffered = true;
            BackColor = ColBg;
            Deactivate += delegate { Hide(); };
            MouseMove += OnCardMouseMove;
            MouseLeave += delegate { hoverRow = -1; hoverRefresh = false; hoverSettings = false; hoverBack = false; Cursor = Cursors.Default; Invalidate(); };
            MouseClick += OnCardMouseClick;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20 /*DWMWA_USE_IMMERSIVE_DARK_MODE*/, ref dark, sizeof(int));
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref round, sizeof(int));
                int borderCol = 0x00464646; // COLORREF BGR
                DwmSetWindowAttribute(Handle, 34 /*DWMWA_BORDER_COLOR*/, ref borderCol, sizeof(int));
            }
            catch { }
            try
            {
                var dbi = new DEV_BROADCAST_DEVICEINTERFACE();
                dbi.dbcc_size = Marshal.SizeOf(dbi);
                dbi.dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE;
                dbi.dbcc_classguid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
                IntPtr buf = Marshal.AllocHGlobal(dbi.dbcc_size);
                try { Marshal.StructureToPtr(dbi, buf, false); devNotifyHandle = RegisterDeviceNotification(Handle, buf, 0); }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (devNotifyHandle != IntPtr.Zero) { UnregisterDeviceNotification(devNotifyHandle); devNotifyHandle = IntPtr.Zero; }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DEVICECHANGE)
            {
                int ev = m.WParam.ToInt32();
                if (ev == DBT_DEVICEARRIVAL || ev == DBT_DEVICEREMOVECOMPLETE || ev == DBT_DEVNODES_CHANGED)
                {
                    var h = DeviceChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
            else if (wmTaskbarCreated != 0 && m.Msg == wmTaskbarCreated)
            {
                var h = TaskbarRecreated;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        DeviceState FindSelected()
        {
            if (string.IsNullOrEmpty(selectedKey)) return null;
            foreach (var d in rows)
                if (string.Equals(d.Key, selectedKey, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }

        void RecalcLayoutAndBounds(bool reposition)
        {
            var sel = FindSelected();
            if (sel == null) selectedKey = null;

            int newH;
            if (sel != null)
            {
                newH = DetailHeight;
                rowRects.Clear();
            }
            else
            {
                int count = Math.Max(1, rows.Count);
                newH = HeaderH + count * RowH + (count - 1) * RowGap + 8 + FooterH;
                rowRects.Clear();
                for (int i = 0; i < rows.Count; i++)
                    rowRects.Add(new Rectangle(12, HeaderH + i * (RowH + RowGap), CardWidth - 24, RowH));
            }

            refreshBtnRect = new Rectangle(CardWidth - 40, 8, 28, 28);
            settingsBtnRect = new Rectangle(CardWidth - 72, 8, 28, 28);
            backBtnRect = new Rectangle(12, 8, 112, 28);

            if (Height != newH) Height = newH;

            if (reposition && !anchorRect.IsEmpty)
            {
                var center = new Point(anchorRect.Left + anchorRect.Width / 2, anchorRect.Top + anchorRect.Height / 2);
                var scr = Screen.FromPoint(center);
                var wa = scr.WorkingArea;
                int x = Math.Max(wa.Left + 8, Math.Min(center.X - Width / 2, wa.Right - Width - 8));
                int y = wa.Bottom - Height - 10;
                if (anchorRect.Top < scr.Bounds.Top + scr.Bounds.Height / 2) y = wa.Top + 10;
                Location = new Point(x, y);
            }
            Invalidate();
        }

        public void UpdateRows(List<DeviceState> devices)
        {
            rows.Clear();
            foreach (var d in devices) if (d.Active && d.Enabled) rows.Add(d);
            if (rows.Count == 0)
                foreach (var d in devices) if (d.Active) rows.Add(d);
            RecalcLayoutAndBounds(Visible);
        }

        public void ShowAbove(Rectangle anchor, List<DeviceState> devices, string focusDeviceKey)
        {
            anchorRect = anchor;
            selectedKey = focusDeviceKey;
            hoverRow = -1; hoverRefresh = false; hoverSettings = false; hoverBack = false;
            UpdateRows(devices);
            RecalcLayoutAndBounds(true);
            Show();
            Activate();
        }

        void OnCardMouseMove(object sender, MouseEventArgs e)
        {
            int newRow = -1;
            bool newRef = refreshBtnRect.Contains(e.Location);
            bool newSet = settingsBtnRect.Contains(e.Location);
            bool newBack = selectedKey != null && backBtnRect.Contains(e.Location);

            if (selectedKey == null)
            {
                for (int i = 0; i < rowRects.Count; i++)
                    if (rowRects[i].Contains(e.Location)) { newRow = i; break; }
            }

            if (newRow != hoverRow || newRef != hoverRefresh || newSet != hoverSettings || newBack != hoverBack)
            {
                hoverRow = newRow;
                hoverRefresh = newRef;
                hoverSettings = newSet;
                hoverBack = newBack;
                Cursor = (newRow >= 0 || newRef || newSet || newBack) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        void OnCardMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (refreshBtnRect.Contains(e.Location))
            {
                var h = RefreshRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (settingsBtnRect.Contains(e.Location))
            {
                Hide();
                var h = SettingsRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (selectedKey != null && backBtnRect.Contains(e.Location))
            {
                selectedKey = null;
                hoverBack = false;
                RecalcLayoutAndBounds(true);
                return;
            }
            if (selectedKey == null)
            {
                for (int i = 0; i < rowRects.Count; i++)
                {
                    if (rowRects[i].Contains(e.Location))
                    {
                        selectedKey = rows[i].Key;
                        hoverRow = -1;
                        RecalcLayoutAndBounds(true);
                        return;
                    }
                }
            }
        }

        static Color FluentAccent(int pct, bool chg, bool slp)
        {
            if (pct < 0 || slp) return Color.FromArgb(135, 135, 135);
            if (chg) return ColAccentBlue;
            if (pct <= 15) return Color.FromArgb(255, 107, 107);
            if (pct <= 25) return Color.FromArgb(252, 185, 45);
            return ColAccentGreen;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(ColBg);

            // Przycisk ustawien i odswiezania w prawym gornym rogu
            if (hoverSettings)
            {
                using (var p = GlyphRenderer.RoundRect(settingsBtnRect, 6))
                using (var b = new SolidBrush(ColCardHover))
                    g.FillPath(b, p);
            }
            FluentIcons.DrawGear(g, settingsBtnRect.X + 7, settingsBtnRect.Y + 7, 14, hoverSettings ? ColText : ColMuted);

            if (hoverRefresh)
            {
                using (var p = GlyphRenderer.RoundRect(refreshBtnRect, 6))
                using (var b = new SolidBrush(ColCardHover))
                    g.FillPath(b, p);
            }
            using (var fRef = new Font("Segoe UI Symbol", 11f, FontStyle.Regular))
                TextRenderer.DrawText(g, "↻", fRef, refreshBtnRect, hoverRefresh ? ColText : ColMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            var sel = FindSelected();
            if (sel != null)
                PaintDetailView(g, sel);
            else
                PaintListView(g);
        }

        void PaintListView(Graphics g)
        {
            using (var fHead = new Font("Segoe UI Semibold", 10.5f))
                TextRenderer.DrawText(g, L10n.T("popup_title"), fHead, new Rectangle(16, 11, CardWidth - 96, 24), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            if (rows.Count == 0)
            {
                using (var fEmpty = new Font("Segoe UI", 9.5f))
                    TextRenderer.DrawText(g, L10n.T("no_devices"), fEmpty, new Rectangle(16, HeaderH, CardWidth - 32, RowH), ColMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            using (var fName = new Font("Segoe UI Semibold", 9.8f))
            using (var fMeta = new Font("Segoe UI", 8.4f))
            using (var fPct = new Font("Segoe UI Semibold", 12f))
            using (var fTime = new Font("Segoe UI", 8.0f))
            using (var fChev = new Font("Segoe UI", 12f))
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var d = rows[i];
                    var rc = rowRects[i];
                    bool isHover = i == hoverRow;

                    using (var cardPath = GlyphRenderer.RoundRect(rc, 8))
                    using (var fill = new SolidBrush(isHover ? ColCardHover : ColCard))
                    using (var pen = new Pen(isHover ? Color.FromArgb(82, 82, 82) : ColCardBorder, 1f))
                    {
                        g.FillPath(fill, cardPath);
                        g.DrawPath(pen, cardPath);
                    }

                    int pct; bool chg, slp; string mode, sub;
                    d.GetCardTexts(out pct, out chg, out slp, out mode, out sub);
                    var est = BatteryHistory.Estimate(d);
                    Color acc = FluentAccent(pct, chg, slp);

                    // Pierscien z symbolem urzadzenia po lewej
                    int rSz = 42;
                    int rx = rc.Left + 12;
                    int ry = rc.Top + (rc.Height - rSz) / 2;
                    var ringRc = new RectangleF(rx, ry, rSz, rSz);
                    using (var tp = new Pen(Color.FromArgb(66, 255, 255, 255), 3.4f))
                        g.DrawEllipse(tp, ringRc);
                    if (pct > 0)
                    {
                        using (var ap = new Pen(acc, 3.4f))
                        {
                            ap.StartCap = LineCap.Round;
                            ap.EndCap = LineCap.Round;
                            g.DrawArc(ap, ringRc, -90f, Math.Max(6f, pct * 3.6f));
                        }
                    }
                    Color iconCol = (pct < 0 || slp) ? Color.FromArgb(145, 240, 240, 240) : Color.FromArgb(240, 240, 240);
                    GlyphRenderer.DrawDeviceSymbol(g, d.Kind, rx + 5, ry + 5, rSz - 10, iconCol, pct < 0);

                    // Prawa kolumna: procent + szacowany czas + strzalka
                    int rightColW = 72;
                    int chevW = 14;
                    int rightX = rc.Right - chevW - rightColW - 4;

                    string pctStr = pct >= 0 ? (pct + "%") : "--";
                    TextRenderer.DrawText(g, pctStr, fPct, new Rectangle(rightX, rc.Top + 12, rightColW, 24),
                        pct < 0 || slp ? ColMuted : ColText,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                    string shortT = slp ? L10n.T("sleeping_low") : est.ShortTime;
                    Color timeCol = chg ? ColAccentBlue : (pct >= 0 && pct <= 20 && !slp ? acc : ColMuted);
                    TextRenderer.DrawText(g, shortT, fTime, new Rectangle(rightX, rc.Top + 37, rightColW, 18), timeCol,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                    TextRenderer.DrawText(g, "›", fChev, new Rectangle(rc.Right - chevW - 4, rc.Top, chevW, rc.Height),
                        isHover ? ColText : ColSubtle,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                    // Srodkowa kolumna: nazwa + opis
                    int tx = rx + rSz + 12;
                    int tw = Math.Max(60, rightX - tx - 6);
                    TextRenderer.DrawText(g, d.Name, fName, new Rectangle(tx, rc.Top + 12, tw, 22), ColText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                    string line2;
                    if (slp) line2 = L10n.F("sleeping_last", d.LastGoodAt);
                    else if (d.LastGood != null && (d.LastGood.Dpi > 0 || d.LastGood.PollingHz > 0))
                        line2 = string.Format("{0} • {1} DPI • {2} Hz", d.LastGood.Mode == "USB" ? "USB" : "2.4 GHz", d.LastGood.Dpi, d.LastGood.PollingHz);
                    else
                        line2 = mode;

                    TextRenderer.DrawText(g, line2, fMeta, new Rectangle(tx, rc.Top + 36, tw, 18),
                        chg ? ColAccentBlue : ColMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }

            // Stopka
            using (var fFoot = new Font("Segoe UI", 8.0f))
                TextRenderer.DrawText(g, L10n.T("popup_footer"), fFoot,
                    new Rectangle(12, Height - FooterH, CardWidth - 24, FooterH - 4), ColSubtle,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void PaintDetailView(Graphics g, DeviceState d)
        {
            // Przycisk "<- Wszystkie"
            if (hoverBack)
            {
                using (var bp = GlyphRenderer.RoundRect(backBtnRect, 6))
                using (var bb = new SolidBrush(ColCardHover))
                    g.FillPath(bb, bp);
            }
            using (var fBack = new Font("Segoe UI Semibold", 9.2f))
                TextRenderer.DrawText(g, L10n.T("back_all"), fBack, backBtnRect, hoverBack ? ColText : ColMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.LeftAndRightPadding);

            int pct; bool chg, slp; string mode, sub;
            d.GetCardTexts(out pct, out chg, out slp, out mode, out sub);
            var est = BatteryHistory.Estimate(d);
            Color acc = FluentAccent(pct, chg, slp);

            // 1) Karta glowna (Hero)
            var heroRc = new Rectangle(12, HeaderH, CardWidth - 24, 108);
            using (var hp = GlyphRenderer.RoundRect(heroRc, 8))
            using (var hb = new SolidBrush(ColCard))
            using (var hpen = new Pen(ColCardBorder, 1f))
            {
                g.FillPath(hb, hp);
                g.DrawPath(hpen, hp);
            }

            int rSz = 72;
            int rx = heroRc.Left + 16;
            int ry = heroRc.Top + (heroRc.Height - rSz) / 2;
            var ringRc = new RectangleF(rx, ry, rSz, rSz);
            using (var tp = new Pen(Color.FromArgb(66, 255, 255, 255), 5.5f))
                g.DrawEllipse(tp, ringRc);
            if (pct > 0)
            {
                using (var ap = new Pen(acc, 5.5f))
                {
                    ap.StartCap = LineCap.Round;
                    ap.EndCap = LineCap.Round;
                    g.DrawArc(ap, ringRc, -90f, Math.Max(6f, pct * 3.6f));
                }
            }
            using (var fBigPct = new Font("Segoe UI Semibold", 15.5f))
                TextRenderer.DrawText(g, pct >= 0 ? (pct + "%") : "--", fBigPct,
                    new Rectangle(rx - 4, ry, rSz + 8, rSz), ColText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            int tx = rx + rSz + 16;
            int tw = heroRc.Right - tx - 12;
            using (var fTitle = new Font("Segoe UI Semibold", 10.5f))
            using (var fTimeVal = new Font("Segoe UI Semibold", 12.5f))
            using (var fSmall = new Font("Segoe UI", 8.3f))
            {
                TextRenderer.DrawText(g, d.Name, fTitle, new Rectangle(tx, heroRc.Top + 12, tw, 22), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, mode, fSmall, new Rectangle(tx, heroRc.Top + 34, tw, 17), acc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, slp ? L10n.T("sleeping_cap") : est.FullTime, fTimeVal, new Rectangle(tx, heroRc.Top + 55, tw, 24), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, est.RateText, fSmall, new Rectangle(tx, heroRc.Top + 80, tw, 17), ColMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            // 2) Rzad 3 kafelkow parametrow
            int tileY = heroRc.Bottom + 8;
            int tileH = 54;
            int gap = 8;
            int tileW = (CardWidth - 24 - gap * 2) / 3;

            string[] labels = new string[3];
            string[] values = new string[3];
            if (d.Kind == DeviceKind.Mouse && d.LastGood != null && (d.LastGood.Dpi > 0 || d.LastGood.PollingHz > 0))
            {
                labels[0] = "DPI";                values[0] = d.LastGood.Dpi > 0 ? d.LastGood.Dpi.ToString() : "—";
                labels[1] = L10n.T("lbl_poll");   values[1] = d.LastGood.PollingHz > 0 ? (d.LastGood.PollingHz + " Hz") : "—";
                labels[2] = L10n.T("lbl_volt");   values[2] = !string.IsNullOrEmpty(d.LastGood.Detail) ? d.LastGood.Detail : (d.LastGood.Mode ?? "—");
            }
            else
            {
                labels[0] = L10n.T("lbl_conn");
                values[0] = d.LastGood == null ? "—" : (d.LastGood.Mode == "USB" ? "USB" : d.LastGood.Mode == "Bluetooth" ? "Bluetooth" : "2.4 GHz");
                labels[1] = L10n.T("lbl_power");
                values[1] = chg ? L10n.T("charging") : (slp ? L10n.T("sleeping_cap") : L10n.T("battery"));
                labels[2] = !string.IsNullOrEmpty(d.LastGood != null ? d.LastGood.Detail : null) ? L10n.T("lbl_volt") : L10n.T("lbl_read");
                values[2] = !string.IsNullOrEmpty(d.LastGood != null ? d.LastGood.Detail : null)
                    ? d.LastGood.Detail
                    : (d.LastGoodAt != DateTime.MinValue ? d.LastGoodAt.ToString("HH:mm") : "—");
            }

            using (var fLbl = new Font("Segoe UI", 7.8f))
            using (var fVal = new Font("Segoe UI Semibold", 10f))
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = 12 + i * (tileW + gap);
                    int w = (i == 2) ? (CardWidth - 12 - x) : tileW;
                    var trc = new Rectangle(x, tileY, w, tileH);
                    using (var tp = GlyphRenderer.RoundRect(trc, 8))
                    using (var tb = new SolidBrush(ColCard))
                    using (var tpen = new Pen(ColCardBorder, 1f))
                    {
                        g.FillPath(tb, tp);
                        g.DrawPath(tpen, tp);
                    }
                    TextRenderer.DrawText(g, labels[i], fLbl, new Rectangle(x + 8, tileY + 7, w - 16, 16), ColMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(g, values[i], fVal, new Rectangle(x + 6, tileY + 25, w - 12, 22), ColText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }

            // 3) Karta wykresu historii baterii
            int chartY = tileY + tileH + 8;
            var chartCard = new Rectangle(12, chartY, CardWidth - 24, Height - chartY - 12);
            using (var cp = GlyphRenderer.RoundRect(chartCard, 8))
            using (var cb = new SolidBrush(ColCard))
            using (var cpen = new Pen(ColCardBorder, 1f))
            {
                g.FillPath(cb, cp);
                g.DrawPath(cpen, cp);
            }

            var samples = BatteryHistory.GetSamples(d.Key);
            string rangeLbl = L10n.T("hist_session");
            if (samples.Count >= 2)
            {
                double spanMin = (samples[samples.Count - 1].Utc - samples[0].Utc).TotalMinutes;
                if (spanMin >= 120) rangeLbl = L10n.F("hist_hrs", spanMin / 60.0);
                else if (spanMin >= 2) rangeLbl = L10n.F("hist_min", spanMin);
            }

            using (var fChTitle = new Font("Segoe UI Semibold", 8.6f))
            using (var fChSub = new Font("Segoe UI", 7.8f))
            {
                TextRenderer.DrawText(g, L10n.T("hist_title"), fChTitle,
                    new Rectangle(chartCard.Left + 12, chartCard.Top + 8, 180, 18), ColText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, rangeLbl, fChSub,
                    new Rectangle(chartCard.Right - 130, chartCard.Top + 8, 118, 18), ColSubtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }

            var plot = new Rectangle(chartCard.Left + 36, chartCard.Top + 36, chartCard.Width - 50, chartCard.Height - 48);
            // Linie siatki 100%, 50%, 0%
            using (var gridPen = new Pen(Color.FromArgb(56, 56, 56), 1f))
            using (var fAxis = new Font("Segoe UI", 7.2f))
            {
                int[] levels = { 100, 50, 0 };
                foreach (int lv in levels)
                {
                    int gy = plot.Bottom - (int)Math.Round(plot.Height * (lv / 100.0));
                    g.DrawLine(gridPen, plot.Left, gy, plot.Right, gy);
                    TextRenderer.DrawText(g, lv + "%", fAxis, new Rectangle(chartCard.Left + 2, gy - 8, 30, 16), ColSubtle,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            }

            if (samples.Count >= 2)
            {
                DateTime t0 = samples[0].Utc;
                double totalSec = Math.Max(1.0, (samples[samples.Count - 1].Utc - t0).TotalSeconds);
                var pts = new List<PointF>();
                foreach (var s in samples)
                {
                    float px = plot.Left + (float)((s.Utc - t0).TotalSeconds / totalSec) * plot.Width;
                    float py = plot.Bottom - (float)(s.Percent / 100.0) * plot.Height;
                    pts.Add(new PointF(px, py));
                }

                // Gradient pod linia wykresu
                using (var areaPath = new GraphicsPath())
                {
                    areaPath.AddLines(pts.ToArray());
                    areaPath.AddLine(pts[pts.Count - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    areaPath.CloseFigure();
                    using (var lgb = new LinearGradientBrush(plot, Color.FromArgb(95, acc), Color.FromArgb(5, acc), LinearGradientMode.Vertical))
                        g.FillPath(lgb, areaPath);
                }

                using (var linePen = new Pen(acc, 2.2f))
                {
                    linePen.LineJoin = LineJoin.Round;
                    g.DrawLines(linePen, pts.ToArray());
                }

                var lastPt = pts[pts.Count - 1];
                using (var dotB = new SolidBrush(acc))
                using (var dotRing = new Pen(ColCard, 2f))
                {
                    g.FillEllipse(dotB, lastPt.X - 4, lastPt.Y - 4, 8, 8);
                    g.DrawEllipse(dotRing, lastPt.X - 4, lastPt.Y - 4, 8, 8);
                }
            }
            else if (pct >= 0)
            {
                // Jeden punkt — narysuj pozioma linie biezacego poziomu
                float py = plot.Bottom - (float)(pct / 100.0) * plot.Height;
                using (var lp = new Pen(Color.FromArgb(140, acc), 1.8f))
                {
                    lp.DashStyle = DashStyle.Dash;
                    g.DrawLine(lp, plot.Left, py, plot.Right, py);
                }
                using (var dotB = new SolidBrush(acc))
                    g.FillEllipse(dotB, plot.Right - 4, py - 4, 8, 8);
            }
        }
    }

    internal sealed class AppSettings
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunName = "TaskbarBatteryMonitor";
        public const string AppKey = @"Software\TaskbarBatteryMonitor";
        public const string AppVersion = "3.4.0";
        public const string RepoUrl = "https://github.com/FLank23/Taskbar-Battery-Monitor";

        public string Language = "auto";
        public IconStyle Style = IconStyle.RingDevice;
        public string SelectedMonitor = "";
        public bool ShowTrayIcon = false;
        public int PollIntervalSec = 10;
        public int RingDiameter = 24;
        public bool ShowDpiHzTooltip = true;
        public bool ClickOpensDetail = true;
        public bool NotifyEnabled = true;
        public bool Notify20 = true;
        public bool Notify10 = true;
        public bool Notify5 = true;
        public bool NotifySound = false;

        public void Load()
        {
            SelectedMonitor = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.DeviceName : "";
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                {
                    if (k == null) return;
                    var lang = k.GetValue("Language") as string;
                    if (!string.IsNullOrEmpty(lang)) Language = lang;
                    int st = ReadInt(k, "IconStyle", 0);
                    if (st >= 0 && st <= 5) Style = (IconStyle)st;
                    var mon = k.GetValue("Monitor") as string;
                    if (!string.IsNullOrEmpty(mon)) SelectedMonitor = mon;
                    ShowTrayIcon = ReadBool(k, "ShowTray", false);
                    int poll = ReadInt(k, "PollIntervalSec", 10);
                    if (poll == 5 || poll == 10 || poll == 15 || poll == 30 || poll == 60) PollIntervalSec = poll;
                    int dia = ReadInt(k, "RingDiameter", 24);
                    if (dia == 20 || dia == 24 || dia == 28) RingDiameter = dia;
                    ShowDpiHzTooltip = ReadBool(k, "ShowDpiHzTooltip", true);
                    ClickOpensDetail = ReadBool(k, "ClickOpensDetail", true);
                    NotifyEnabled = ReadBool(k, "NotifyEnabled", true);
                    Notify20 = ReadBool(k, "Notify20", true);
                    Notify10 = ReadBool(k, "Notify10", true);
                    Notify5 = ReadBool(k, "Notify5", true);
                    NotifySound = ReadBool(k, "NotifySound", false);
                }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                {
                    k.SetValue("Language", Language ?? "auto", RegistryValueKind.String);
                    k.SetValue("IconStyle", (int)Style, RegistryValueKind.DWord);
                    k.SetValue("Monitor", SelectedMonitor ?? "", RegistryValueKind.String);
                    k.SetValue("ShowTray", ShowTrayIcon ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PollIntervalSec", PollIntervalSec, RegistryValueKind.DWord);
                    k.SetValue("RingDiameter", RingDiameter, RegistryValueKind.DWord);
                    k.SetValue("ShowDpiHzTooltip", ShowDpiHzTooltip ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ClickOpensDetail", ClickOpensDetail ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("NotifyEnabled", NotifyEnabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Notify20", Notify20 ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Notify10", Notify10 ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Notify5", Notify5 ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("NotifySound", NotifySound ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public int[] GetActiveThresholds()
        {
            var list = new List<int>();
            if (Notify20) list.Add(20);
            if (Notify10) list.Add(10);
            if (Notify5) list.Add(5);
            return list.ToArray();
        }

        static bool ReadBool(RegistryKey k, string name, bool fallback)
        {
            object v = k.GetValue(name);
            return v is int ? ((int)v != 0) : fallback;
        }

        static int ReadInt(RegistryKey k, string name, int fallback)
        {
            object v = k.GetValue(name);
            return v is int ? (int)v : fallback;
        }

        public static string SafeKey(string s)
        {
            return (s ?? "").Replace("\\", "_").Replace(".", "_").Replace(":", "_").Replace(" ", "_");
        }

        public static bool LoadDeviceEnabled(string devKey, bool fallback)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                    if (k != null && k.GetValue("En_" + SafeKey(devKey)) is int)
                        return (int)k.GetValue("En_" + SafeKey(devKey)) != 0;
            }
            catch { }
            return fallback;
        }

        public static void SaveDeviceEnabled(string devKey, bool v)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("En_" + SafeKey(devKey), v ? 1 : 0, RegistryValueKind.DWord); } catch { }
        }

        public static int LoadOffset(string devKey, string monitorDev, int fallback)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                {
                    string name = "Offset_" + SafeKey(devKey) + "_" + SafeKey(monitorDev);
                    if (k != null && k.GetValue(name) is int) return (int)k.GetValue(name);
                }
            }
            catch { }
            return fallback;
        }

        public static void SaveOffset(string devKey, string monitorDev, int off)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                    k.SetValue("Offset_" + SafeKey(devKey) + "_" + SafeKey(monitorDev), off, RegistryValueKind.DWord);
            }
            catch { }
        }

        public static void ClearOffsets()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                    foreach (var name in k.GetValueNames())
                        if (name.StartsWith("Offset_", StringComparison.OrdinalIgnoreCase))
                            k.DeleteValue(name, false);
            }
            catch { }
        }

        public static bool IsAutostart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        public static void SetAutostart(bool enabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }
    }

    internal static class FluentIcons
    {
        public static void DrawGear(Graphics g, float x, float y, float sz, Color col)
        {
            float cx = x + sz / 2f, cy = y + sz / 2f;
            float rOuter = sz * 0.44f, rMid = sz * 0.32f, rInner = sz * 0.16f;
            using (var pen = new Pen(col, Math.Max(1.3f, sz * 0.11f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, cx - rMid, cy - rMid, rMid * 2f, rMid * 2f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = cx + (float)Math.Cos(a) * (rMid - 0.5f);
                    float y1 = cy + (float)Math.Sin(a) * (rMid - 0.5f);
                    float x2 = cx + (float)Math.Cos(a) * rOuter;
                    float y2 = cy + (float)Math.Sin(a) * rOuter;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
            using (var b = new SolidBrush(col))
                g.FillEllipse(b, cx - rInner * 0.55f, cy - rInner * 0.55f, rInner * 1.1f, rInner * 1.1f);
        }

        public static void DrawSliders(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.4f * u))
            using (var br = new SolidBrush(col))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x + 2 * u, y + 4 * u, x + 14 * u, y + 4 * u);
                g.DrawLine(pen, x + 2 * u, y + 8 * u, x + 14 * u, y + 8 * u);
                g.DrawLine(pen, x + 2 * u, y + 12 * u, x + 14 * u, y + 12 * u);
                g.FillEllipse(br, x + 4.5f * u, y + 2.3f * u, 3.4f * u, 3.4f * u);
                g.FillEllipse(br, x + 9.2f * u, y + 6.3f * u, 3.4f * u, 3.4f * u);
                g.FillEllipse(br, x + 5.8f * u, y + 10.3f * u, 3.4f * u, 3.4f * u);
            }
        }

        public static void DrawDevices(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.35f * u))
            using (var kb = GlyphRenderer.RoundRect(new RectangleF(x + 1.5f * u, y + 3.5f * u, 9.5f * u, 6.8f * u), 1.6f * u))
            using (var ms = GlyphRenderer.RoundRect(new RectangleF(x + 10.2f * u, y + 6.5f * u, 4.4f * u, 6.8f * u), 2.1f * u))
            {
                g.DrawPath(pen, kb);
                using (var bg = new SolidBrush(Color.FromArgb(30, 30, 30))) g.FillPath(bg, ms);
                g.DrawPath(pen, ms);
                g.DrawLine(pen, x + 4 * u, y + 12.2f * u, x + 8.5f * u, y + 12.2f * u);
            }
        }

        public static void DrawAppearance(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.5f * u))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, x + 2 * u, y + 2 * u, 12 * u, 12 * u, -90, 270);
                using (var br = new SolidBrush(col))
                    g.FillEllipse(br, x + 6 * u, y + 6 * u, 4 * u, 4 * u);
            }
        }

        public static void DrawBell(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.35f * u))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, x + 4 * u, y + 2.5f * u, 8 * u, 8 * u, 180, 180);
                g.DrawLine(pen, x + 4 * u, y + 6.5f * u, x + 3 * u, y + 11.2f * u);
                g.DrawLine(pen, x + 12 * u, y + 6.5f * u, x + 13 * u, y + 11.2f * u);
                g.DrawLine(pen, x + 2.5f * u, y + 11.5f * u, x + 13.5f * u, y + 11.5f * u);
                g.DrawArc(pen, x + 6.5f * u, y + 11.5f * u, 3 * u, 2.5f * u, 0, 180);
            }
        }

        public static void DrawInfo(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.35f * u))
            using (var br = new SolidBrush(col))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, x + 2 * u, y + 2 * u, 12 * u, 12 * u);
                g.FillEllipse(br, x + 7.2f * u, y + 4.5f * u, 1.7f * u, 1.7f * u);
                g.DrawLine(pen, x + 8 * u, y + 7.5f * u, x + 8 * u, y + 11.5f * u);
            }
        }

        public static void DrawRefresh(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.4f * u))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, x + 2.5f * u, y + 2.5f * u, 11 * u, 11 * u, -45, 290);
                g.DrawLine(pen, x + 11.5f * u, y + 2.8f * u, x + 12.2f * u, y + 6.2f * u);
                g.DrawLine(pen, x + 12.2f * u, y + 6.2f * u, x + 8.8f * u, y + 5.7f * u);
            }
        }

        public static void DrawMonitor(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.35f * u))
            using (var rc = GlyphRenderer.RoundRect(new RectangleF(x + 2 * u, y + 2.5f * u, 12 * u, 8.2f * u), 1.4f * u))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawPath(pen, rc);
                g.DrawLine(pen, x + 8 * u, y + 10.7f * u, x + 8 * u, y + 13.2f * u);
                g.DrawLine(pen, x + 5 * u, y + 13.3f * u, x + 11 * u, y + 13.3f * u);
            }
        }

        public static void DrawExit(Graphics g, float x, float y, float sz, Color col)
        {
            float u = sz / 16f;
            using (var pen = new Pen(col, 1.4f * u))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x + 4 * u, y + 4 * u, x + 12 * u, y + 12 * u);
                g.DrawLine(pen, x + 12 * u, y + 4 * u, x + 4 * u, y + 12 * u);
            }
        }

        public static Bitmap RenderMenuIcon(Action<Graphics, float, float, float, Color> drawAction, Color col)
        {
            var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                drawAction(g, 1f, 1f, 14f, col);
            }
            return bmp;
        }
    }

    internal sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        static readonly Color Bg = Color.FromArgb(30, 30, 30);
        static readonly Color Border = Color.FromArgb(62, 62, 62);
        static readonly Color Hover = Color.FromArgb(52, 52, 52);

        public override Color ToolStripDropDownBackground { get { return Bg; } }
        public override Color ImageMarginGradientBegin { get { return Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Bg; } }
        public override Color ImageMarginGradientEnd { get { return Bg; } }
        public override Color MenuBorder { get { return Border; } }
        public override Color MenuItemBorder { get { return Hover; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return Hover; } }
        public override Color SeparatorDark { get { return Color.FromArgb(54, 54, 54); } }
        public override Color SeparatorLight { get { return Bg; } }
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        static readonly Color ColBg = Color.FromArgb(30, 30, 30);
        static readonly Color ColHover = Color.FromArgb(52, 52, 52);
        static readonly Color ColBorder = Color.FromArgb(64, 64, 64);
        static readonly Color ColText = Color.FromArgb(245, 245, 245);
        static readonly Color ColDisabled = Color.FromArgb(150, 150, 150);
        static readonly Color ColSep = Color.FromArgb(55, 55, 55);

        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(ColBg);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(ColBorder, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.HighQuality;
                var rc = new RectangleF(5, 2, e.Item.Width - 10, e.Item.Height - 4);
                using (var p = GlyphRenderer.RoundRect(rc, 5f))
                using (var b = new SolidBrush(ColHover))
                    g.FillPath(b, p);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? ColText : ColDisabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(ColSep, 1f))
                e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            var r = e.ImageRectangle;
            float cx = r.Left + r.Width / 2f;
            float cy = r.Top + r.Height / 2f;
            using (var pen = new Pen(Color.FromArgb(245, 245, 245), 1.8f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] {
                    new PointF(cx - 4.2f, cy + 0.2f),
                    new PointF(cx - 1.2f, cy + 3.4f),
                    new PointF(cx + 4.5f, cy - 3.2f)
                });
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item.Enabled ? Color.FromArgb(215, 215, 215) : ColDisabled;
            base.OnRenderArrow(e);
        }
    }

    internal sealed class DarkContextMenuStrip : ContextMenuStrip
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        public static readonly DarkMenuRenderer SharedRenderer = new DarkMenuRenderer();

        public DarkContextMenuStrip()
        {
            Renderer = SharedRenderer;
            BackColor = Color.FromArgb(30, 30, 30);
            ForeColor = Color.FromArgb(245, 245, 245);
            Font = new Font("Segoe UI", 9.3f);
            Padding = new Padding(2, 5, 2, 5);
            ShowImageMargin = true;
            ShowCheckMargin = false;
            DropShadowEnabled = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkDwm(Handle);
        }

        public static void ApplyDarkDwm(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
                int borderCol = 0x00404040;
                DwmSetWindowAttribute(hwnd, 34, ref borderCol, sizeof(int));
            }
            catch { }
        }

        public static void StyleSubMenu(ToolStripDropDown dropDown)
        {
            dropDown.Renderer = SharedRenderer;
            dropDown.BackColor = Color.FromArgb(30, 30, 30);
            dropDown.ForeColor = Color.FromArgb(245, 245, 245);
            dropDown.Font = new Font("Segoe UI", 9.2f);
            dropDown.Padding = new Padding(2, 5, 2, 5);
            dropDown.HandleCreated += delegate { ApplyDarkDwm(dropDown.Handle); };
        }
    }

    internal static class FluentColors
    {
        public static readonly Color SidebarBg = Color.FromArgb(28, 28, 28);
        public static readonly Color CanvasBg = Color.FromArgb(32, 32, 32);
        public static readonly Color CardBg = Color.FromArgb(43, 43, 43);
        public static readonly Color CardHover = Color.FromArgb(52, 52, 52);
        public static readonly Color CardBorder = Color.FromArgb(58, 58, 58);
        public static readonly Color Divider = Color.FromArgb(48, 48, 48);
        public static readonly Color Text = Color.FromArgb(245, 245, 245);
        public static readonly Color Muted = Color.FromArgb(164, 164, 164);
        public static readonly Color Subtle = Color.FromArgb(124, 124, 124);
        public static readonly Color Accent = Color.FromArgb(96, 205, 255);
        public static readonly Color AccentHover = Color.FromArgb(122, 215, 255);
        public static readonly Color ButtonBg = Color.FromArgb(54, 54, 54);
        public static readonly Color ButtonHover = Color.FromArgb(66, 66, 66);
        public static readonly Color ButtonBorder = Color.FromArgb(74, 74, 74);
    }

    internal sealed class FluentCard : Panel
    {
        public FluentCard()
        {
            DoubleBuffered = true;
            BackColor = FluentColors.CanvasBg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            var rc = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = GlyphRenderer.RoundRect(rc, 8f))
            using (var br = new SolidBrush(FluentColors.CardBg))
            using (var pen = new Pen(FluentColors.CardBorder, 1f))
            {
                g.FillPath(br, p);
                g.DrawPath(pen, p);
            }
        }
    }

    internal sealed class FluentToggle : Control
    {
        bool isChecked;
        bool hovered;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked; }
            set { if (isChecked != value) { isChecked = value; Invalidate(); } }
        }

        public bool ShowStateLabel { get; set; }

        public FluentToggle()
        {
            DoubleBuffered = true;
            ShowStateLabel = true;
            Size = new Size(76, 26);
            Cursor = Cursors.Hand;
            BackColor = FluentColors.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            isChecked = !isChecked;
            Invalidate();
            var h = CheckedChanged;
            if (h != null) h(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            int swW = 40, swH = 20;
            int swX = Width - swW - 1;
            int swY = (Height - swH) / 2;

            if (ShowStateLabel)
            {
                string lbl = isChecked ? L10n.T("on") : L10n.T("off");
                using (var f = new Font("Segoe UI", 8.5f))
                    TextRenderer.DrawText(g, lbl, f, new Rectangle(0, 0, swX - 8, Height),
                        Enabled ? (isChecked ? FluentColors.Text : FluentColors.Muted) : FluentColors.Subtle,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }

            var trackRc = new RectangleF(swX, swY, swW, swH);
            using (var p = GlyphRenderer.RoundRect(trackRc, swH / 2f))
            {
                if (isChecked)
                {
                    Color fill = !Enabled ? Color.FromArgb(70, 110, 130) : (hovered ? FluentColors.AccentHover : FluentColors.Accent);
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                }
                else
                {
                    Color fill = hovered && Enabled ? Color.FromArgb(52, 52, 52) : Color.FromArgb(35, 35, 35);
                    Color bord = !Enabled ? Color.FromArgb(80, 80, 80) : (hovered ? Color.FromArgb(180, 180, 180) : Color.FromArgb(142, 142, 142));
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                    using (var pen = new Pen(bord, 1.25f)) g.DrawPath(pen, p);
                }
            }

            float knobDia = hovered && Enabled ? 13f : 12f;
            float knobY = swY + (swH - knobDia) / 2f;
            float knobX = isChecked ? (swX + swW - knobDia - 4f) : (swX + 4f);
            Color knobCol = isChecked ? Color.FromArgb(20, 20, 20) : (Enabled ? Color.FromArgb(215, 215, 215) : Color.FromArgb(120, 120, 120));
            using (var kb = new SolidBrush(knobCol))
                g.FillEllipse(kb, knobX, knobY, knobDia, knobDia);
        }
    }

    internal sealed class FluentButton : Control
    {
        bool hovered;
        bool pressed;
        public bool Accent { get; set; }

        public FluentButton()
        {
            DoubleBuffered = true;
            Size = new Size(140, 32);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9f);
            BackColor = FluentColors.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var rc = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, border, fg;
            if (Accent)
            {
                fill = pressed ? Color.FromArgb(74, 185, 235) : (hovered ? FluentColors.AccentHover : FluentColors.Accent);
                border = fill;
                fg = Color.FromArgb(16, 16, 16);
            }
            else
            {
                fill = pressed ? Color.FromArgb(44, 44, 44) : (hovered ? FluentColors.ButtonHover : FluentColors.ButtonBg);
                border = hovered ? Color.FromArgb(95, 95, 95) : FluentColors.ButtonBorder;
                fg = Enabled ? FluentColors.Text : FluentColors.Subtle;
            }

            using (var p = GlyphRenderer.RoundRect(rc, 6f))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(border, 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }

            using (var f = new Font(Font.FontFamily, Font.Size, Accent ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class FluentSegment : Control
    {
        readonly string[] options;
        int selectedIndex;
        int hoverIndex = -1;
        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set { if (value >= 0 && value < options.Length && selectedIndex != value) { selectedIndex = value; Invalidate(); } }
        }

        public FluentSegment(string[] opts, int initialIndex)
        {
            options = opts;
            selectedIndex = Math.Max(0, Math.Min(initialIndex, opts.Length - 1));
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = FluentColors.CardBg;
            Height = 30;
            Font = new Font("Segoe UI", 8.6f);
        }

        int HitIndex(int x)
        {
            if (options.Length == 0) return -1;
            int idx = (x * options.Length) / Math.Max(1, Width);
            return Math.Max(0, Math.Min(options.Length - 1, idx));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitIndex(e.X);
            if (h != hoverIndex) { hoverIndex = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int idx = HitIndex(e.X);
            if (idx >= 0 && idx != selectedIndex)
            {
                selectedIndex = idx;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = GlyphRenderer.RoundRect(outer, 6f))
            using (var b = new SolidBrush(Color.FromArgb(30, 30, 30)))
            using (var pen = new Pen(FluentColors.CardBorder, 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }

            float segW = (Width - 4f) / Math.Max(1, options.Length);
            for (int i = 0; i < options.Length; i++)
            {
                var rc = new RectangleF(2f + i * segW, 2f, segW, Height - 4f);
                bool sel = i == selectedIndex;
                bool hov = i == hoverIndex;
                if (sel || hov)
                {
                    using (var sp = GlyphRenderer.RoundRect(rc, 4.5f))
                    using (var sb = new SolidBrush(sel ? Color.FromArgb(62, 62, 62) : Color.FromArgb(44, 44, 44)))
                        g.FillPath(sb, sp);
                }
                if (sel)
                {
                    float barW = Math.Min(22f, segW * 0.45f);
                    using (var ap = GlyphRenderer.RoundRect(new RectangleF(rc.X + (rc.Width - barW) / 2f, rc.Bottom - 2.6f, barW, 2.2f), 1.1f))
                    using (var ab = new SolidBrush(FluentColors.Accent))
                        g.FillPath(ab, ap);
                }
                using (var f = new Font("Segoe UI", 8.5f, sel ? FontStyle.Bold : FontStyle.Regular))
                    TextRenderer.DrawText(g, options[i], f, Rectangle.Round(rc),
                        sel ? FluentColors.Text : FluentColors.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class FluentRadioRow : Control
    {
        bool selected;
        bool hovered;
        public string Value { get; set; }

        public bool Selected
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        public FluentRadioRow(string label, string val, bool sel)
        {
            Text = label;
            Value = val;
            selected = sel;
            DoubleBuffered = true;
            Height = 36;
            Cursor = Cursors.Hand;
            BackColor = FluentColors.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            if (hovered || selected)
            {
                using (var p = GlyphRenderer.RoundRect(new RectangleF(0, 1, Width - 1, Height - 2), 6f))
                using (var b = new SolidBrush(hovered ? FluentColors.CardHover : Color.FromArgb(48, 48, 48)))
                    g.FillPath(b, p);
            }

            int r = 16;
            int rx = 10, ry = (Height - r) / 2;
            if (selected)
            {
                using (var b = new SolidBrush(FluentColors.Accent)) g.FillEllipse(b, rx, ry, r, r);
                using (var inner = new SolidBrush(Color.FromArgb(20, 20, 20))) g.FillEllipse(inner, rx + 4.5f, ry + 4.5f, r - 9f, r - 9f);
            }
            else
            {
                using (var pen = new Pen(hovered ? Color.FromArgb(190, 190, 190) : Color.FromArgb(135, 135, 135), 1.4f))
                    g.DrawEllipse(pen, rx + 0.5f, ry + 0.5f, r - 1f, r - 1f);
            }

            using (var f = new Font("Segoe UI", 9.1f, selected ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, Text, f, new Rectangle(rx + r + 10, 0, Width - rx - r - 14, Height),
                    selected ? FluentColors.Text : Color.FromArgb(220, 220, 220),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class FluentPreviewStrip : Control
    {
        public IconStyle PreviewStyle { get; set; }
        public int PreviewDiameter { get; set; }

        public FluentPreviewStrip()
        {
            DoubleBuffered = true;
            BackColor = FluentColors.CardBg;
            PreviewStyle = IconStyle.RingDevice;
            PreviewDiameter = 24;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            // Pasek symulujacy ciemny pasek zadan Windows 11
            var barRc = new RectangleF(0, 4, Width - 1, Height - 8);
            using (var p = GlyphRenderer.RoundRect(barRc, 7f))
            using (var b = new SolidBrush(Color.FromArgb(24, 24, 24)))
            using (var pen = new Pen(Color.FromArgb(54, 54, 54), 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }

            using (var fLbl = new Font("Segoe UI", 8.2f))
                TextRenderer.DrawText(g, L10n.T("preview_lbl"), fLbl, new Rectangle(14, 4, 158, Height - 8), FluentColors.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            var samples = new[]
            {
                new { Kind = DeviceKind.Headset, Pct = 67, Chg = false },
                new { Kind = DeviceKind.Mouse, Pct = 35, Chg = false },
                new { Kind = DeviceKind.Keyboard, Pct = 97, Chg = false },
                new { Kind = DeviceKind.Gamepad, Pct = 82, Chg = true }
            };

            int iconW = 36, iconH = 40;
            int rightClockW = 68;
            int startX = Width - rightClockW - samples.Length * (iconW + 2) - 8;
            int iy = (Height - iconH) / 2;

            for (int i = 0; i < samples.Length; i++)
            {
                var s = samples[i];
                using (var bmp = GlyphRenderer.RenderRingBitmap(iconW, iconH, PreviewDiameter, s.Kind, s.Pct, s.Chg, false, PreviewStyle, false, i == 2, false))
                    g.DrawImage(bmp, startX + i * (iconW + 2), iy);
            }

            // Zegar jak na pasku Windows 11
            using (var fClk = new Font("Segoe UI", 8.0f))
            {
                TextRenderer.DrawText(g, DateTime.Now.ToString("HH:mm"), fClk, new Rectangle(Width - rightClockW - 8, 9, rightClockW, 16), FluentColors.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, DateTime.Now.ToString("dd.MM.yyyy"), fClk, new Rectangle(Width - rightClockW - 8, 25, rightClockW, 16), FluentColors.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class FluentStyleTile : Control
    {
        public readonly IconStyle StyleValue;
        public readonly string Title;
        bool selected;
        bool hovered;

        public bool Selected
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        public FluentStyleTile(IconStyle st, string title, bool isSelected)
        {
            StyleValue = st;
            Title = title;
            selected = isSelected;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = FluentColors.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var rc = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            Color fill = selected ? Color.FromArgb(34, 44, 52) : (hovered ? Color.FromArgb(50, 50, 50) : Color.FromArgb(34, 34, 34));
            Color border = selected ? FluentColors.Accent : (hovered ? Color.FromArgb(90, 90, 90) : Color.FromArgb(58, 58, 58));

            using (var p = GlyphRenderer.RoundRect(rc, 7f))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(border, selected ? 1.6f : 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }

            // Dwie przykladowe ikony obok siebie (klawiatura 85% + myszka 38% lub ladowanie)
            int iw = 34, ih = 34, gap = 8;
            int sx = (Width - (iw * 2 + gap)) / 2;
            int sy = 10;
            using (var b1 = GlyphRenderer.RenderRingBitmap(iw, ih, 26, DeviceKind.Keyboard, 86, false, false, StyleValue, false, false, false))
            using (var b2 = GlyphRenderer.RenderRingBitmap(iw, ih, 26, DeviceKind.Mouse, 36, false, false, StyleValue, false, false, false))
            {
                g.DrawImage(b1, sx, sy);
                g.DrawImage(b2, sx + iw + gap, sy);
            }

            // Znacznik wyboru w prawym gornym rogu
            if (selected)
            {
                int dr = 14;
                int dx = Width - dr - 6, dy = 6;
                using (var ab = new SolidBrush(FluentColors.Accent))
                    g.FillEllipse(ab, dx, dy, dr, dr);
                using (var cp = new Pen(Color.FromArgb(18, 18, 18), 1.7f))
                {
                    cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                    g.DrawLines(cp, new[] {
                        new PointF(dx + 3.6f, dy + 7.2f),
                        new PointF(dx + 6.0f, dy + 9.6f),
                        new PointF(dx + 10.4f, dy + 4.8f)
                    });
                }
            }

            using (var f = new Font("Segoe UI", 8.3f, selected ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, Title, f, new Rectangle(4, Height - 26, Width - 8, 22),
                    selected ? FluentColors.Text : Color.FromArgb(205, 205, 205),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class FluentDropdown : Control
    {
        bool hovered;
        bool pressed;
        public string DisplayText { get; set; }

        public FluentDropdown(string text)
        {
            DisplayText = text;
            DoubleBuffered = true;
            Size = new Size(168, 32);
            Cursor = Cursors.Hand;
            BackColor = FluentColors.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var rc = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = pressed ? Color.FromArgb(44, 44, 44) : (hovered ? FluentColors.ButtonHover : FluentColors.ButtonBg);
            Color border = hovered ? Color.FromArgb(100, 100, 100) : FluentColors.ButtonBorder;

            using (var p = GlyphRenderer.RoundRect(rc, 6f))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(border, 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }

            using (var f = new Font("Segoe UI", 9.0f))
                TextRenderer.DrawText(g, DisplayText ?? "", f, new Rectangle(12, 0, Width - 34, Height),
                    FluentColors.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // Strzalka w dol po prawej
            float cx = Width - 16f, cy = Height / 2f;
            using (var pen = new Pen(FluentColors.Muted, 1.5f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] {
                    new PointF(cx - 4f, cy - 2f),
                    new PointF(cx, cy + 2.2f),
                    new PointF(cx + 4f, cy - 2f)
                });
            }
        }
    }

    internal sealed class SettingsForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string appName, string idList);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        readonly AppSettings settings;
        List<DeviceState> devices;
        readonly Action onSettingsChanged;
        readonly Action onRefreshRequested;
        readonly Action onResetOffsets;
        readonly Action onClearHistory;
        readonly Action onTestNotification;
        readonly Action<DeviceState, bool> onDeviceToggled;

        readonly Panel sidebarPanel = new Panel();
        readonly Panel contentPanel = new Panel();
        readonly Panel[] navButtons = new Panel[5];
        readonly string[] navKeys = { "nav_general", "nav_devices", "nav_appearance", "nav_notifications", "nav_about" };

        int activeTab = 0;
        int hoverNav = -1;
        Icon appIcon;
        FluentPreviewStrip previewStrip;
        Panel devicesListHost;

        const int SidebarW = 200;
        const int CardW = 498;
        const int CardX = 24;

        public SettingsForm(
            AppSettings appSettings,
            List<DeviceState> currentDevices,
            Action settingsChanged,
            Action refreshRequested,
            Action resetOffsets,
            Action clearHistory,
            Action testNotification,
            Action<DeviceState, bool> deviceToggled)
        {
            settings = appSettings;
            devices = currentDevices ?? new List<DeviceState>();
            onSettingsChanged = settingsChanged;
            onRefreshRequested = refreshRequested;
            onResetOffsets = resetOffsets;
            onClearHistory = clearHistory;
            onTestNotification = testNotification;
            onDeviceToggled = deviceToggled;

            Text = L10n.T("win_title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(760, 560);
            BackColor = FluentColors.CanvasBg;
            ForeColor = FluentColors.Text;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            try
            {
                using (var bmp = GlyphRenderer.RenderRingBitmap(32, 32, 28, DeviceKind.Keyboard, 92, false, false, IconStyle.RingDevice, false, false, false))
                {
                    IntPtr h = bmp.GetHicon();
                    using (var tmp = Icon.FromHandle(h)) appIcon = (Icon)tmp.Clone();
                    DestroyIcon(h);
                    Icon = appIcon;
                }
            }
            catch { }

            BuildLayout();
            SelectTab(0);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                int captionCol = 0x001C1C1C; // BGR = #1C1C1C (pasuje do paska bocznego)
                DwmSetWindowAttribute(Handle, 35, ref captionCol, sizeof(int));
                int round = 2;
                DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && appIcon != null) { appIcon.Dispose(); appIcon = null; }
            base.Dispose(disposing);
        }

        void BuildLayout()
        {
            sidebarPanel.SetBounds(0, 0, SidebarW, ClientSize.Height);
            sidebarPanel.BackColor = FluentColors.SidebarBg;
            sidebarPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            sidebarPanel.Paint += OnSidebarPaint;
            Controls.Add(sidebarPanel);

            for (int i = 0; i < navKeys.Length; i++)
            {
                int idx = i;
                var btn = new Panel();
                btn.SetBounds(10, 80 + i * 44, SidebarW - 20, 38);
                btn.BackColor = FluentColors.SidebarBg;
                btn.Cursor = Cursors.Hand;
                typeof(Panel).InvokeMember("DoubleBuffered",
                    System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null, btn, new object[] { true });

                btn.Paint += delegate (object s, PaintEventArgs pe) { PaintNavItem(pe.Graphics, btn.ClientRectangle, idx); };
                btn.MouseEnter += delegate { hoverNav = idx; btn.Invalidate(); };
                btn.MouseLeave += delegate { if (hoverNav == idx) { hoverNav = -1; btn.Invalidate(); } };
                btn.Click += delegate { SelectTab(idx); };
                navButtons[i] = btn;
                sidebarPanel.Controls.Add(btn);
            }

            contentPanel.SetBounds(SidebarW, 0, ClientSize.Width - SidebarW, ClientSize.Height);
            contentPanel.BackColor = FluentColors.CanvasBg;
            contentPanel.AutoScroll = true;
            contentPanel.HorizontalScroll.Enabled = false;
            contentPanel.HorizontalScroll.Visible = false;
            contentPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            contentPanel.HandleCreated += delegate
            {
                try { SetWindowTheme(contentPanel.Handle, "DarkMode_Explorer", null); } catch { }
            };
            Controls.Add(contentPanel);
        }

        void OnSidebarPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Naglowek aplikacji w lewym pasku
            using (var bmp = GlyphRenderer.RenderRingBitmap(32, 32, 26, DeviceKind.Keyboard, 95, false, false, IconStyle.RingDevice, false, false, false))
                g.DrawImage(bmp, 16, 18);

            using (var fApp = new Font("Segoe UI Semibold", 9.8f))
            using (var fVer = new Font("Segoe UI", 8.0f))
            {
                TextRenderer.DrawText(g, "Battery Monitor", fApp, new Rectangle(54, 17, 138, 19), FluentColors.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, L10n.T("ver_prefix") + AppSettings.AppVersion, fVer, new Rectangle(54, 35, 138, 16), FluentColors.Subtle, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }

            using (var pen = new Pen(FluentColors.Divider, 1f))
                g.DrawLine(pen, SidebarW - 1, 0, SidebarW - 1, sidebarPanel.Height);
        }

        void PaintNavItem(Graphics g, Rectangle rc, int idx)
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(FluentColors.SidebarBg);

            bool sel = idx == activeTab;
            bool hov = idx == hoverNav;
            if (sel || hov)
            {
                using (var p = GlyphRenderer.RoundRect(new RectangleF(0, 0, rc.Width - 1, rc.Height - 1), 6f))
                using (var b = new SolidBrush(sel ? Color.FromArgb(46, 46, 46) : Color.FromArgb(39, 39, 39)))
                    g.FillPath(b, p);
            }
            if (sel)
            {
                using (var ap = GlyphRenderer.RoundRect(new RectangleF(2, 10, 3, rc.Height - 20), 1.5f))
                using (var ab = new SolidBrush(FluentColors.Accent))
                    g.FillPath(ab, ap);
            }

            Color iconCol = sel ? FluentColors.Text : Color.FromArgb(196, 196, 196);
            float ix = 14, iy = (rc.Height - 16) / 2f;
            if (idx == 0) FluentIcons.DrawSliders(g, ix, iy, 16, iconCol);
            else if (idx == 1) FluentIcons.DrawDevices(g, ix, iy, 16, iconCol);
            else if (idx == 2) FluentIcons.DrawAppearance(g, ix, iy, 16, iconCol);
            else if (idx == 3) FluentIcons.DrawBell(g, ix, iy, 16, iconCol);
            else FluentIcons.DrawInfo(g, ix, iy, 16, iconCol);

            using (var f = new Font("Segoe UI", 9.5f, sel ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, L10n.T(navKeys[idx]), f, new Rectangle(40, 0, rc.Width - 46, rc.Height),
                    sel ? FluentColors.Text : Color.FromArgb(215, 215, 215),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        public void SelectTab(int index)
        {
            activeTab = Math.Max(0, Math.Min(navKeys.Length - 1, index));
            Text = L10n.T("win_title");
            sidebarPanel.Invalidate();
            foreach (var b in navButtons) if (b != null) b.Invalidate();

            contentPanel.SuspendLayout();
            contentPanel.Controls.Clear();
            contentPanel.AutoScrollPosition = new Point(0, 0);
            previewStrip = null;
            devicesListHost = null;

            if (activeTab == 0) BuildGeneralTab();
            else if (activeTab == 1) BuildDevicesTab();
            else if (activeTab == 2) BuildAppearanceTab();
            else if (activeTab == 3) BuildNotificationsTab();
            else BuildAboutTab();

            contentPanel.ResumeLayout(true);
        }

        public void RefreshDevices(List<DeviceState> latest)
        {
            devices = latest ?? new List<DeviceState>();
            if (activeTab == 1 && !IsDisposed)
                PopulateDevicesList();
        }

        void AddSectionHeader(string title, string subtitle)
        {
            var lblTitle = new Label
            {
                Text = title,
                Font = new Font("Segoe UI Semibold", 15.5f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CanvasBg,
                Location = new Point(CardX, 18),
                Size = new Size(CardW, 30)
            };
            var lblSub = new Label
            {
                Text = subtitle,
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = FluentColors.Muted,
                BackColor = FluentColors.CanvasBg,
                Location = new Point(CardX, 49),
                Size = new Size(CardW, 20)
            };
            contentPanel.Controls.Add(lblTitle);
            contentPanel.Controls.Add(lblSub);
        }

        FluentCard AddSettingRowCard(int y, string title, string subtitle, Control rightControl, int height)
        {
            var card = new FluentCard();
            card.SetBounds(CardX, y, CardW, height);

            int textW = CardW - rightControl.Width - 36;
            var lTitle = new Label
            {
                Text = title,
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 11),
                Size = new Size(textW, 20),
                AutoEllipsis = true
            };
            var lSub = new Label
            {
                Text = subtitle,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = FluentColors.Muted,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 32),
                Size = new Size(textW, 20),
                AutoEllipsis = true
            };
            rightControl.Location = new Point(CardW - rightControl.Width - 16, (height - rightControl.Height) / 2);

            card.Controls.Add(lTitle);
            card.Controls.Add(lSub);
            card.Controls.Add(rightControl);
            contentPanel.Controls.Add(card);
            return card;
        }

        void AddSpacer(int y)
        {
            var sp = new Panel { Location = new Point(0, y), Size = new Size(10, 18), BackColor = FluentColors.CanvasBg };
            contentPanel.Controls.Add(sp);
        }

        void NotifyChanged()
        {
            settings.Save();
            if (onSettingsChanged != null) onSettingsChanged();
        }

        void BuildGeneralTab()
        {
            AddSectionHeader(L10n.T("nav_general"), L10n.T("gen_sub"));
            int y = 80;

            var ddLang = new FluentDropdown(L10n.GetDisplayName(settings.Language)) { Width = 172 };
            ddLang.Click += delegate
            {
                var langMenu = new DarkContextMenuStrip();
                for (int i = 0; i < L10n.Options.Length; i++)
                {
                    if (i == 1) langMenu.Items.Add(new ToolStripSeparator());
                    var opt = L10n.Options[i];
                    var mi = new ToolStripMenuItem(opt.DisplayName);
                    mi.Checked = string.Equals(settings.Language, opt.Code, StringComparison.OrdinalIgnoreCase);
                    mi.Click += delegate
                    {
                        settings.Language = opt.Code;
                        L10n.SetLanguage(opt.Code);
                        NotifyChanged();
                        SelectTab(activeTab);
                    };
                    langMenu.Items.Add(mi);
                }
                langMenu.Closed += delegate { langMenu.Dispose(); };
                langMenu.Show(ddLang, new Point(0, ddLang.Height + 2));
            };
            AddSettingRowCard(y, L10n.T("lang_title"), L10n.T("lang_sub"), ddLang, 62);
            y += 70;

            var tAuto = new FluentToggle { Checked = AppSettings.IsAutostart() };
            tAuto.CheckedChanged += delegate { AppSettings.SetAutostart(tAuto.Checked); };
            AddSettingRowCard(y, L10n.T("auto_title"), L10n.T("auto_sub"), tAuto, 62);
            y += 70;

            int[] pollVals = { 5, 10, 15, 30, 60 };
            int pollIdx = Array.IndexOf(pollVals, settings.PollIntervalSec);
            if (pollIdx < 0) pollIdx = 1;
            var segPoll = new FluentSegment(new[] { "5 s", "10 s", "15 s", "30 s", "60 s" }, pollIdx) { Width = 205 };
            segPoll.SelectedIndexChanged += delegate
            {
                settings.PollIntervalSec = pollVals[segPoll.SelectedIndex];
                NotifyChanged();
            };
            AddSettingRowCard(y, L10n.T("poll_title"), L10n.T("poll_sub"), segPoll, 62);
            y += 70;

            var segClick = new FluentSegment(new[] { L10n.T("click_detail"), L10n.T("click_list") }, settings.ClickOpensDetail ? 0 : 1) { Width = 158 };
            segClick.SelectedIndexChanged += delegate
            {
                settings.ClickOpensDetail = (segClick.SelectedIndex == 0);
                NotifyChanged();
            };
            AddSettingRowCard(y, L10n.T("click_title"), L10n.T("click_sub"), segClick, 62);
            y += 70;

            var tTray = new FluentToggle { Checked = settings.ShowTrayIcon };
            tTray.CheckedChanged += delegate
            {
                settings.ShowTrayIcon = tTray.Checked;
                NotifyChanged();
            };
            AddSettingRowCard(y, L10n.T("tray_title"), L10n.T("tray_sub"), tTray, 62);
            y += 70;

            // Karta wyboru monitora
            var screens = Screen.AllScreens;
            int monCardH = 44 + (screens.Length + 1) * 38 + 54;
            var monCard = new FluentCard();
            monCard.SetBounds(CardX, y, CardW, monCardH);

            monCard.Controls.Add(new Label
            {
                Text = L10n.T("mon_card"),
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 12),
                Size = new Size(CardW - 32, 22)
            });

            var radios = new List<FluentRadioRow>();
            int ry = 40;
            for (int i = 0; i < screens.Length; i++)
            {
                var scr = screens[i];
                string dev = scr.DeviceName;
                bool isSel = string.Equals(settings.SelectedMonitor, dev, StringComparison.OrdinalIgnoreCase);
                var row = new FluentRadioRow(TaskbarHelper.DescribeScreen(scr, i + 1), dev, isSel);
                row.SetBounds(12, ry, CardW - 24, 34);
                radios.Add(row);
                monCard.Controls.Add(row);
                ry += 38;
            }
            var allRow = new FluentRadioRow(L10n.T("all_monitors"), "ALL", string.Equals(settings.SelectedMonitor, "ALL", StringComparison.OrdinalIgnoreCase));
            allRow.SetBounds(12, ry, CardW - 24, 34);
            radios.Add(allRow);
            monCard.Controls.Add(allRow);
            ry += 44;

            foreach (var r in radios)
            {
                var cur = r;
                cur.Click += delegate
                {
                    foreach (var other in radios) other.Selected = (other == cur);
                    settings.SelectedMonitor = cur.Value;
                    NotifyChanged();
                };
            }

            monCard.Controls.Add(new Label
            {
                Text = L10n.T("drag_hint"),
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = FluentColors.Subtle,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, ry + 7),
                Size = new Size(CardW - 180, 20)
            });

            var btnReset = new FluentButton { Text = L10n.T("reset_pos"), Size = new Size(132, 30), Location = new Point(CardW - 148, ry + 1) };
            btnReset.Click += delegate { if (onResetOffsets != null) onResetOffsets(); };
            monCard.Controls.Add(btnReset);

            contentPanel.Controls.Add(monCard);
            AddSpacer(y + monCardH);
        }

        void BuildDevicesTab()
        {
            AddSectionHeader(L10n.T("nav_devices"), L10n.T("dev_sub"));

            var topBar = new FluentCard();
            topBar.SetBounds(CardX, 80, CardW, 56);

            var btnRef = new FluentButton { Text = L10n.T("btn_refresh_dev"), Accent = true, Size = new Size(156, 32), Location = new Point(14, 12) };
            btnRef.Click += delegate { if (onRefreshRequested != null) onRefreshRequested(); };

            var btnClr = new FluentButton { Text = L10n.T("btn_clear_hist"), Size = new Size(168, 32), Location = new Point(CardW - 182, 12) };
            btnClr.Click += delegate
            {
                if (onClearHistory != null) onClearHistory();
                btnClr.Text = L10n.T("hist_cleared");
                var t = new System.Windows.Forms.Timer { Interval = 2200 };
                t.Tick += delegate { t.Stop(); t.Dispose(); if (!btnClr.IsDisposed) btnClr.Text = L10n.T("btn_clear_hist"); };
                t.Start();
            };

            topBar.Controls.Add(btnRef);
            topBar.Controls.Add(btnClr);
            contentPanel.Controls.Add(topBar);

            devicesListHost = new Panel
            {
                Location = new Point(CardX, 146),
                Width = CardW,
                Height = 200,
                BackColor = FluentColors.CanvasBg
            };
            contentPanel.Controls.Add(devicesListHost);
            PopulateDevicesList();
        }

        void PopulateDevicesList()
        {
            if (devicesListHost == null || devicesListHost.IsDisposed) return;
            devicesListHost.SuspendLayout();
            devicesListHost.Controls.Clear();

            int y = 0;
            int shown = 0;
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                shown++;
                var dev = d;
                var card = new FluentCard();
                card.SetBounds(0, y, CardW, 74);

                int pct; bool chg, slp; string mode, sub;
                dev.GetCardTexts(out pct, out chg, out slp, out mode, out sub);
                var est = BatteryHistory.Estimate(dev);

                var pic = new PictureBox
                {
                    Location = new Point(14, 15),
                    Size = new Size(44, 44),
                    BackColor = FluentColors.CardBg
                };
                pic.Image = GlyphRenderer.RenderRingBitmap(44, 44, 38, dev.Kind, pct, chg, slp, IconStyle.RingDevice, false, false, false);
                card.Controls.Add(pic);

                string pctTxt = pct >= 0 ? (pct + "%") : "--";
                string line2 = pctTxt + "  •  " + mode;
                if (!slp && chg && !string.IsNullOrEmpty(est.FullTime)) line2 += "  •  " + est.FullTime;
                else if (!slp && !chg && !string.IsNullOrEmpty(est.ShortTime)) line2 += "  •  " + est.ShortTime;
                if (dev.LastGood != null && (dev.LastGood.Dpi > 0 || dev.LastGood.PollingHz > 0))
                    line2 += string.Format("  •  {0} DPI / {1} Hz", dev.LastGood.Dpi, dev.LastGood.PollingHz);

                card.Controls.Add(new Label
                {
                    Text = dev.Name,
                    Font = new Font("Segoe UI Semibold", 9.8f),
                    ForeColor = FluentColors.Text,
                    BackColor = FluentColors.CardBg,
                    Location = new Point(68, 15),
                    Size = new Size(CardW - 165, 22),
                    AutoEllipsis = true
                });
                card.Controls.Add(new Label
                {
                    Text = line2,
                    Font = new Font("Segoe UI", 8.4f),
                    ForeColor = chg ? FluentColors.Accent : FluentColors.Muted,
                    BackColor = FluentColors.CardBg,
                    Location = new Point(68, 39),
                    Size = new Size(CardW - 165, 20),
                    AutoEllipsis = true
                });

                var tog = new FluentToggle { Checked = dev.Enabled, Location = new Point(CardW - 92, 24) };
                tog.CheckedChanged += delegate
                {
                    if (onDeviceToggled != null) onDeviceToggled(dev, tog.Checked);
                    tog.Checked = dev.Enabled;
                };
                card.Controls.Add(tog);

                devicesListHost.Controls.Add(card);
                y += 82;
            }

            if (shown == 0)
            {
                var empty = new FluentCard();
                empty.SetBounds(0, 0, CardW, 88);
                empty.Controls.Add(new Label
                {
                    Text = L10n.T("empty_dev_title"),
                    Font = new Font("Segoe UI Semibold", 9.8f),
                    ForeColor = FluentColors.Text,
                    BackColor = FluentColors.CardBg,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(16, 18),
                    Size = new Size(CardW - 32, 24)
                });
                empty.Controls.Add(new Label
                {
                    Text = L10n.T("empty_dev_sub"),
                    Font = new Font("Segoe UI", 8.5f),
                    ForeColor = FluentColors.Muted,
                    BackColor = FluentColors.CardBg,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(16, 44),
                    Size = new Size(CardW - 32, 22)
                });
                devicesListHost.Controls.Add(empty);
                y = 96;
            }

            devicesListHost.Height = y + 16;
            devicesListHost.ResumeLayout(true);
        }

        void BuildAppearanceTab()
        {
            AddSectionHeader(L10n.T("nav_appearance"), L10n.T("app_sub"));
            int y = 80;

            var prevCard = new FluentCard();
            prevCard.SetBounds(CardX, y, CardW, 74);
            previewStrip = new FluentPreviewStrip
            {
                Location = new Point(12, 11),
                Size = new Size(CardW - 24, 52),
                PreviewStyle = settings.Style,
                PreviewDiameter = settings.RingDiameter
            };
            prevCard.Controls.Add(previewStrip);
            contentPanel.Controls.Add(prevCard);
            y += 82;

            // Karta wyboru 6 stylów ikon baterii (siatka 3x2)
            var styleCard = new FluentCard();
            styleCard.SetBounds(CardX, y, CardW, 238);
            styleCard.Controls.Add(new Label
            {
                Text = L10n.T("style_title"),
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 12),
                Size = new Size(CardW - 32, 20)
            });
            styleCard.Controls.Add(new Label
            {
                Text = L10n.T("style_sub"),
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = FluentColors.Muted,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 32),
                Size = new Size(CardW - 32, 18)
            });

            var styleDefs = new[]
            {
                new { Style = IconStyle.RingDevice,        Name = L10n.T("st_ring_dev") },
                new { Style = IconStyle.RingPercent,       Name = L10n.T("st_ring_pct") },
                new { Style = IconStyle.DeviceBar,         Name = L10n.T("st_dev_bar") },
                new { Style = IconStyle.PercentBar,        Name = L10n.T("st_pct_bar") },
                new { Style = IconStyle.BatteryHorizontal, Name = L10n.T("st_batt_h") },
                new { Style = IconStyle.GaugeArc,          Name = L10n.T("st_gauge") }
            };

            var tiles = new List<FluentStyleTile>();
            int tileW = 148, tileH = 76, gapX = 11, gapY = 10;
            for (int i = 0; i < styleDefs.Length; i++)
            {
                var def = styleDefs[i];
                int col = i % 3;
                int row = i / 3;
                var tile = new FluentStyleTile(def.Style, def.Name, settings.Style == def.Style);
                tile.SetBounds(16 + col * (tileW + gapX), 58 + row * (tileH + gapY), tileW, tileH);
                tiles.Add(tile);
                styleCard.Controls.Add(tile);
            }

            foreach (var t in tiles)
            {
                var cur = t;
                cur.Click += delegate
                {
                    foreach (var other in tiles) other.Selected = (other == cur);
                    settings.Style = cur.StyleValue;
                    if (previewStrip != null) { previewStrip.PreviewStyle = settings.Style; previewStrip.Invalidate(); }
                    NotifyChanged();
                };
            }

            contentPanel.Controls.Add(styleCard);
            y += 246;

            int[] sizes = { 20, 24, 28 };
            int szIdx = Array.IndexOf(sizes, settings.RingDiameter);
            if (szIdx < 0) szIdx = 1;
            var segSize = new FluentSegment(new[] { L10n.T("sz_small"), L10n.T("sz_normal"), L10n.T("sz_large") }, szIdx) { Width = 198 };
            segSize.SelectedIndexChanged += delegate
            {
                settings.RingDiameter = sizes[segSize.SelectedIndex];
                if (previewStrip != null) { previewStrip.PreviewDiameter = settings.RingDiameter; previewStrip.Invalidate(); }
                NotifyChanged();
            };
            AddSettingRowCard(y, L10n.T("size_title"), L10n.T("size_sub"), segSize, 62);
            y += 70;

            var tDpi = new FluentToggle { Checked = settings.ShowDpiHzTooltip };
            tDpi.CheckedChanged += delegate
            {
                settings.ShowDpiHzTooltip = tDpi.Checked;
                NotifyChanged();
            };
            AddSettingRowCard(y, L10n.T("dpihz_title"), L10n.T("dpihz_sub"), tDpi, 62);
            y += 70;

            AddSpacer(y);
        }

        void BuildNotificationsTab()
        {
            AddSectionHeader(L10n.T("nav_notifications"), L10n.T("not_sub"));
            int y = 80;

            var tEn = new FluentToggle { Checked = settings.NotifyEnabled };
            AddSettingRowCard(y, L10n.T("not_en_title"), L10n.T("not_en_sub"), tEn, 62);
            y += 70;

            var t20 = new FluentToggle { Checked = settings.Notify20, Enabled = settings.NotifyEnabled };
            var t10 = new FluentToggle { Checked = settings.Notify10, Enabled = settings.NotifyEnabled };
            var t5 = new FluentToggle { Checked = settings.Notify5, Enabled = settings.NotifyEnabled };
            var tSnd = new FluentToggle { Checked = settings.NotifySound, Enabled = settings.NotifyEnabled };

            tEn.CheckedChanged += delegate
            {
                settings.NotifyEnabled = tEn.Checked;
                t20.Enabled = t10.Enabled = t5.Enabled = tSnd.Enabled = tEn.Checked;
                t20.Invalidate(); t10.Invalidate(); t5.Invalidate(); tSnd.Invalidate();
                NotifyChanged();
            };

            // Karta progow ostrzegawczych
            var thrCard = new FluentCard();
            thrCard.SetBounds(CardX, y, CardW, 148);
            thrCard.Controls.Add(new Label
            {
                Text = L10n.T("thr_title"),
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 12),
                Size = new Size(300, 20)
            });

            Action<string, FluentToggle, int, Action<bool>> addThr = delegate (string lbl, FluentToggle tog, int ry, Action<bool> setter)
            {
                thrCard.Controls.Add(new Label
                {
                    Text = lbl,
                    Font = new Font("Segoe UI", 9.0f),
                    ForeColor = Color.FromArgb(220, 220, 220),
                    BackColor = FluentColors.CardBg,
                    Location = new Point(16, ry + 3),
                    Size = new Size(320, 20)
                });
                tog.Location = new Point(CardW - tog.Width - 16, ry);
                tog.CheckedChanged += delegate { setter(tog.Checked); NotifyChanged(); };
                thrCard.Controls.Add(tog);
            };

            addThr(L10n.T("thr_20"), t20, 42, delegate (bool v) { settings.Notify20 = v; });
            addThr(L10n.T("thr_10"), t10, 76, delegate (bool v) { settings.Notify10 = v; });
            addThr(L10n.T("thr_5"), t5, 110, delegate (bool v) { settings.Notify5 = v; });

            contentPanel.Controls.Add(thrCard);
            y += 156;

            tSnd.CheckedChanged += delegate { settings.NotifySound = tSnd.Checked; NotifyChanged(); };
            AddSettingRowCard(y, L10n.T("snd_title"), L10n.T("snd_sub"), tSnd, 62);
            y += 70;

            var btnTest = new FluentButton { Text = L10n.T("btn_send_test"), Size = new Size(116, 30) };
            btnTest.Click += delegate { if (onTestNotification != null) onTestNotification(); };
            AddSettingRowCard(y, L10n.T("test_title"), L10n.T("test_sub"), btnTest, 62);
            y += 70;

            AddSpacer(y);
        }

        void BuildAboutTab()
        {
            AddSectionHeader(L10n.T("nav_about"), L10n.T("about_sub"));
            int y = 80;

            var hero = new FluentCard();
            hero.SetBounds(CardX, y, CardW, 108);

            var pic = new PictureBox { Location = new Point(18, 22), Size = new Size(64, 64), BackColor = FluentColors.CardBg };
            pic.Image = GlyphRenderer.RenderRingBitmap(64, 64, 56, DeviceKind.Keyboard, 94, false, false, IconStyle.RingDevice, false, false, false);
            hero.Controls.Add(pic);

            hero.Controls.Add(new Label
            {
                Text = "Taskbar Battery Monitor",
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(96, 18),
                Size = new Size(250, 26)
            });
            hero.Controls.Add(new Label
            {
                Text = L10n.F("about_meta", AppSettings.AppVersion),
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = FluentColors.Muted,
                BackColor = FluentColors.CardBg,
                Location = new Point(96, 46),
                Size = new Size(340, 20)
            });
            hero.Controls.Add(new Label
            {
                Text = L10n.T("about_tag"),
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = FluentColors.Subtle,
                BackColor = FluentColors.CardBg,
                Location = new Point(96, 68),
                Size = new Size(386, 20)
            });

            var btnGh = new FluentButton { Text = "GitHub", Accent = true, Size = new Size(92, 30), Location = new Point(CardW - 108, 20) };
            btnGh.Click += delegate
            {
                try { System.Diagnostics.Process.Start(AppSettings.RepoUrl); } catch { }
            };
            hero.Controls.Add(btnGh);
            contentPanel.Controls.Add(hero);
            y += 118;

            var protoCard = new FluentCard();
            protoCard.SetBounds(CardX, y, CardW, 178);
            protoCard.Controls.Add(new Label
            {
                Text = L10n.T("proto_title"),
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 12),
                Size = new Size(CardW - 32, 22)
            });

            string[] lines =
            {
                L10n.T("proto_1"),
                L10n.T("proto_2"),
                L10n.T("proto_3"),
                L10n.T("proto_4"),
                L10n.T("proto_5")
            };
            for (int i = 0; i < lines.Length; i++)
            {
                protoCard.Controls.Add(new Label
                {
                    Text = lines[i],
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 8.6f),
                    ForeColor = Color.FromArgb(215, 215, 215),
                    BackColor = FluentColors.CardBg,
                    Location = new Point(18, 42 + i * 25),
                    Size = new Size(CardW - 36, 22)
                });
            }
            contentPanel.Controls.Add(protoCard);
            y += 188;

            var privCard = new FluentCard();
            privCard.SetBounds(CardX, y, CardW, 82);
            privCard.Controls.Add(new Label
            {
                Text = L10n.T("priv_title"),
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = FluentColors.Text,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 12),
                Size = new Size(CardW - 32, 20)
            });
            privCard.Controls.Add(new Label
            {
                Text = L10n.T("priv_body"),
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = FluentColors.Muted,
                BackColor = FluentColors.CardBg,
                Location = new Point(16, 35),
                Size = new Size(CardW - 32, 36)
            });
            contentPanel.Controls.Add(privCard);
            AddSpacer(y + 82);
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        readonly AppSettings settings = new AppSettings();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly DarkContextMenuStrip menu = new DarkContextMenuStrip();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer burstTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer hoverTimer = new System.Windows.Forms.Timer();

        readonly List<DeviceState> devices = new List<DeviceState>();
        readonly Dictionary<string, DeviceState> deviceMap = new Dictionary<string, DeviceState>(StringComparer.OrdinalIgnoreCase);

        readonly PopupCard popup = new PopupCard();
        readonly HoverTooltip hoverTip = new HoverTooltip();
        readonly List<TaskbarRingWindow> ringWindows = new List<TaskbarRingWindow>();
        readonly SynchronizationContext ui;

        readonly Bitmap icoSettings;
        readonly Bitmap icoRefresh;
        readonly Bitmap icoMonitor;
        readonly Bitmap icoExit;

        SettingsForm settingsForm;
        Icon currentTrayIcon;
        TaskbarRingWindow hoveredWin;
        DateTime lastHoverRefresh = DateTime.MinValue;
        string lastLayoutSignature = "";

        int busy;
        int pendingRefresh;
        int burstStage;

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        public TrayApp()
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            settings.Load();
            L10n.SetLanguage(settings.Language);

            Color menuIcoCol = Color.FromArgb(230, 230, 230);
            icoSettings = FluentIcons.RenderMenuIcon(FluentIcons.DrawGear, menuIcoCol);
            icoRefresh = FluentIcons.RenderMenuIcon(FluentIcons.DrawRefresh, menuIcoCol);
            icoMonitor = FluentIcons.RenderMenuIcon(FluentIcons.DrawMonitor, menuIcoCol);
            icoExit = FluentIcons.RenderMenuIcon(FluentIcons.DrawExit, menuIcoCol);

            menu.Opening += delegate { BuildContextMenu(); };

            tray.ContextMenuStrip = menu;
            tray.Text = L10n.T("tray_checking");
            UpdateTrayIconBitmap();
            tray.Visible = settings.ShowTrayIcon;
            tray.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    var cur = Cursor.Position;
                    popup.ShowAbove(new Rectangle(cur.X - 16, cur.Y - 16, 32, 32), devices, null);
                    Refresh();
                }
            };

            IntPtr _ = popup.Handle;
            popup.DeviceChanged += delegate { ScheduleReconnectBurst(); };
            popup.TaskbarRecreated += delegate { ui.Post(delegate { RebuildTaskbarWindows(); }, null); };
            popup.RefreshRequested += delegate { Refresh(); };
            popup.SettingsRequested += delegate { OpenSettings(0); };
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            hoverTimer.Interval = 400;
            hoverTimer.Tick += delegate
            {
                hoverTimer.Stop();
                if (hoveredWin != null && !popup.Visible && !menu.Visible)
                {
                    DeviceState st;
                    if (deviceMap.TryGetValue(hoveredWin.DeviceKey, out st))
                        hoverTip.ShowAbove(hoveredWin.GetScreenRect(), st.TipText);
                }
            };

            burstTimer.Tick += OnBurstTick;

            timer.Interval = settings.PollIntervalSec * 1000;
            timer.Tick += delegate
            {
                EnsureTaskbarWindowsAlive();
                Refresh();
            };
            timer.Start();
            Refresh();
        }

        void OpenSettings(int tabIndex)
        {
            hoverTip.HideTip();
            if (popup.Visible) popup.Hide();

            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.SelectTab(tabIndex);
                if (settingsForm.WindowState == FormWindowState.Minimized)
                    settingsForm.WindowState = FormWindowState.Normal;
                settingsForm.BringToFront();
                settingsForm.Activate();
                return;
            }

            settingsForm = new SettingsForm(
                settings,
                devices,
                OnSettingsChangedFromWindow,
                Refresh,
                ResetOffsets,
                ClearBatteryHistory,
                ShowTestNotification,
                SetDeviceEnabledFromWindow);
            settingsForm.SelectTab(tabIndex);
            settingsForm.FormClosed += delegate { settingsForm = null; };
            settingsForm.Show();
            settingsForm.Activate();
        }

        void OnSettingsChangedFromWindow()
        {
            L10n.SetLanguage(settings.Language);
            timer.Interval = Math.Max(5000, settings.PollIntervalSec * 1000);
            tray.Visible = settings.ShowTrayIcon || ringWindows.Count == 0;
            UpdateAllTipTexts();
            if (popup.Visible) popup.UpdateRows(devices);
            if (ComputeLayoutSignature() != lastLayoutSignature)
                RebuildTaskbarWindows();
            else
                RedrawAllIcons();
        }

        void SetDeviceEnabledFromWindow(DeviceState dev, bool enabled)
        {
            if (dev == null || dev.Enabled == enabled) return;
            if (!enabled)
            {
                int visibleCount = 0;
                foreach (var d in devices) if (d.Active && d.Enabled) visibleCount++;
                if (visibleCount <= 1 && !settings.ShowTrayIcon) return;
            }
            dev.Enabled = enabled;
            AppSettings.SaveDeviceEnabled(dev.Key, dev.Enabled);
            RebuildTaskbarWindows();
        }

        void ClearBatteryHistory()
        {
            BatteryHistory.ClearAll();
            if (popup.Visible) popup.UpdateRows(devices);
        }

        void ShowTestNotification()
        {
            ShowLowBatteryWarning("Taskbar Battery Monitor (test)", 15, true);
        }

        void BuildContextMenu()
        {
            menu.Items.Clear();

            int activeShown = 0;
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                int pct; bool chg, slp;
                d.GetDisplayState(out pct, out chg, out slp);
                string status = pct >= 0 ? (pct + "%" + (chg ? L10n.T("menu_chg") : slp ? L10n.T("menu_slp") : "")) : L10n.T("menu_noresp");
                var hdr = new ToolStripMenuItem(d.Name + "  •  " + status) { Enabled = false };
                menu.Items.Add(hdr);
                activeShown++;
            }
            if (activeShown == 0)
                menu.Items.Add(new ToolStripMenuItem(L10n.T("no_devices")) { Enabled = false });

            menu.Items.Add(new ToolStripSeparator());

            var settingsItem = new ToolStripMenuItem(L10n.T("menu_settings"), icoSettings, delegate { OpenSettings(0); });
            settingsItem.Font = new Font("Segoe UI Semibold", 9.3f);
            menu.Items.Add(settingsItem);

            menu.Items.Add(new ToolStripMenuItem(L10n.T("menu_refresh"), icoRefresh, delegate { Refresh(); }));

            var monitorMenu = new ToolStripMenuItem(L10n.T("menu_monitor"), icoMonitor);
            DarkContextMenuStrip.StyleSubMenu(monitorMenu.DropDown);
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var scr = screens[i];
                string dev = scr.DeviceName;
                var item = new ToolStripMenuItem(TaskbarHelper.DescribeScreen(scr, i + 1), null, delegate { SelectMonitor(dev); });
                item.Checked = string.Equals(settings.SelectedMonitor, dev, StringComparison.OrdinalIgnoreCase);
                monitorMenu.DropDownItems.Add(item);
            }
            monitorMenu.DropDownItems.Add(new ToolStripSeparator());
            var allItem = new ToolStripMenuItem(L10n.T("all_monitors"), null, delegate { SelectMonitor("ALL"); });
            allItem.Checked = string.Equals(settings.SelectedMonitor, "ALL", StringComparison.OrdinalIgnoreCase);
            monitorMenu.DropDownItems.Add(allItem);
            monitorMenu.DropDownItems.Add(new ToolStripSeparator());
            monitorMenu.DropDownItems.Add(L10n.T("menu_reset"), null, delegate { ResetOffsets(); });
            menu.Items.Add(monitorMenu);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L10n.T("menu_exit"), icoExit, delegate { ExitThread(); }));
        }

        void SelectMonitor(string dev)
        {
            settings.SelectedMonitor = dev;
            settings.Save();
            RebuildTaskbarWindows();
        }

        void ResetOffsets()
        {
            AppSettings.ClearOffsets();
            RebuildTaskbarWindows();
        }

        string ComputeLayoutSignature()
        {
            var sb = new StringBuilder();
            sb.Append(settings.SelectedMonitor).Append('|');
            foreach (var d in devices)
                if (d.Active && d.Enabled)
                    sb.Append(d.Key).Append(':').Append((int)d.Kind).Append(',');
            return sb.ToString();
        }

        void RebuildTaskbarWindows()
        {
            hoverTip.HideTip();
            hoveredWin = null;
            foreach (var w in ringWindows) w.Dispose();
            ringWindows.Clear();

            lastLayoutSignature = ComputeLayoutSignature();
            var targets = TaskbarHelper.FindTaskbars();
            if (targets.Count == 0)
            {
                tray.Visible = true;
                return;
            }

            var chosen = new List<TaskbarHelper.TaskbarTarget>();
            if (string.Equals(settings.SelectedMonitor, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                chosen.AddRange(targets);
            }
            else
            {
                foreach (var t in targets)
                    if (string.Equals(t.Screen.DeviceName, settings.SelectedMonitor, StringComparison.OrdinalIgnoreCase))
                        chosen.Add(t);
                if (chosen.Count == 0)
                {
                    foreach (var t in targets) if (t.Screen.Primary) { chosen.Add(t); break; }
                    if (chosen.Count == 0) chosen.Add(targets[0]);
                }
            }

            foreach (var t in chosen)
            {
                int slot = 0;
                foreach (var d in devices)
                {
                    if (!d.Active || !d.Enabled) continue;
                    try
                    {
                        int defaultOff = t.DefaultRightOffset + slot * 38;
                        int off = AppSettings.LoadOffset(d.Key, t.Screen.DeviceName, defaultOff);
                        var win = new TaskbarRingWindow(d.Key, d.Kind, t, off);
                        win.LeftClicked += OnRingLeftClick;
                        win.RightClicked += OnRingRightClick;
                        win.HoverChanged += OnRingHoverChanged;
                        string kCopy = d.Key;
                        win.OffsetCommitted += delegate (TaskbarRingWindow w, int newOff) { AppSettings.SaveOffset(kCopy, w.MonitorName, newOff); };
                        ringWindows.Add(win);
                        slot++;
                    }
                    catch { }
                }
            }

            tray.Visible = settings.ShowTrayIcon || ringWindows.Count == 0;
            RedrawAllIcons();
        }

        void EnsureTaskbarWindowsAlive()
        {
            if (ringWindows.Count == 0)
            {
                if (devices.Count > 0) RebuildTaskbarWindows();
                return;
            }
            foreach (var w in ringWindows)
            {
                if (!TaskbarHelper.IsWindow(w.TaskbarHwnd) || !TaskbarHelper.IsWindow(w.Handle))
                {
                    RebuildTaskbarWindows();
                    return;
                }
                w.BringToTop();
            }
        }

        void OnRingLeftClick(TaskbarRingWindow win)
        {
            hoverTip.HideTip();
            string focusKey = settings.ClickOpensDetail ? win.DeviceKey : null;
            popup.ShowAbove(win.GetScreenRect(), devices, focusKey);
            Refresh();
        }

        void OnRingRightClick(TaskbarRingWindow win, Point pt)
        {
            hoverTip.HideTip();
            if (popup.Visible) popup.Hide();
            SetForegroundWindow(popup.Handle);
            menu.Show(pt);
        }

        void OnRingHoverChanged(TaskbarRingWindow win, bool entering)
        {
            hoverTimer.Stop();
            if (entering)
            {
                hoveredWin = win;
                hoverTimer.Start();
                if (win.Kind == DeviceKind.Mouse && (DateTime.Now - lastHoverRefresh).TotalSeconds >= 2)
                {
                    lastHoverRefresh = DateTime.Now;
                    Refresh();
                }
            }
            else
            {
                if (hoveredWin == win) hoveredWin = null;
                hoverTip.HideTip();
            }
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            ui.Post(delegate { RebuildTaskbarWindows(); }, null);
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                ui.Post(delegate { RebuildTaskbarWindows(); ScheduleReconnectBurst(); }, null);
        }

        void ScheduleReconnectBurst()
        {
            burstStage = 0;
            burstTimer.Stop();
            burstTimer.Interval = 700;
            burstTimer.Start();
        }

        void OnBurstTick(object sender, EventArgs e)
        {
            burstTimer.Stop();
            Refresh();
            burstStage++;
            if (burstStage == 1) { burstTimer.Interval = 1500; burstTimer.Start(); }
            else if (burstStage == 2) { burstTimer.Interval = 2500; burstTimer.Start(); }
        }

        void Refresh()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1)
            {
                Interlocked.Exchange(ref pendingRefresh, 1);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DiscoveredReading> scanned = null;
                try { scanned = DeviceScanner.ScanAll(); } catch { scanned = new List<DiscoveredReading>(); }
                ui.Post(delegate
                {
                    ApplyScan(scanned);
                    Interlocked.Exchange(ref busy, 0);
                    if (Interlocked.Exchange(ref pendingRefresh, 0) == 1) Refresh();
                }, null);
            });
        }

        void UpdateAllTipTexts()
        {
            foreach (var d in devices)
            {
                if (d.HasLiveData && d.LastGood != null)
                {
                    var r = d.LastGood;
                    string baseTip = L10n.F("tip_live", d.Name, r.Percent, r.Charging ? L10n.T("tip_chg") : "", r.Mode);
                    string extra = settings.ShowDpiHzTooltip ? FormatDpiHz(r) : "";
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                }
                else if (d.IsSleeping && d.LastGood != null)
                {
                    string baseTip = L10n.F("tip_slp", d.Name, d.LastGood.Percent, d.LastGoodAt);
                    string extra = settings.ShowDpiHzTooltip ? FormatDpiHz(d.LastGood) : "";
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                }
            }
        }

        void ApplyScan(List<DiscoveredReading> scanned)
        {
            var seenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in scanned)
            {
                seenNow.Add(r.Key);
                DeviceState d;
                if (!deviceMap.TryGetValue(r.Key, out d))
                {
                    d = new DeviceState(r.Key, r.Name, r.Kind);
                    d.Enabled = AppSettings.LoadDeviceEnabled(r.Key, true);
                    deviceMap[r.Key] = d;
                    devices.Add(d);
                }
                else
                {
                    d.Name = r.Name;
                    d.Kind = r.Kind;
                }
                d.Active = true;

                if (r.PresentOnly || r.Percent < 0)
                {
                    d.HasLiveData = false;
                    if (d.LastGood != null && (DateTime.Now - d.LastGoodAt).TotalMinutes < 60)
                    {
                        d.IsSleeping = true;
                        string baseTip = L10n.F("tip_slp", d.Name, d.LastGood.Percent, d.LastGoodAt);
                        string extra = settings.ShowDpiHzTooltip ? FormatDpiHz(d.LastGood) : "";
                        d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                    }
                    else
                    {
                        d.IsSleeping = false;
                        d.TipText = L10n.F("tip_off", d.Name);
                    }
                }
                else
                {
                    d.LastGood = r;
                    d.LastGoodAt = DateTime.Now;
                    d.HasLiveData = true;
                    d.IsSleeping = false;
                    BatteryHistory.Record(d.Key, r.Percent, r.Charging);
                    string baseTip = L10n.F("tip_live", d.Name, r.Percent, r.Charging ? L10n.T("tip_chg") : "", r.Mode);
                    string extra = settings.ShowDpiHzTooltip ? FormatDpiHz(r) : "";
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);

                    if (d.Enabled && settings.NotifyEnabled)
                    {
                        if (r.Charging || r.Percent > d.LastWarned + 5) d.LastWarned = 101;
                        else if (!r.Charging)
                        {
                            int[] levels = settings.GetActiveThresholds();
                            foreach (int lvl in levels)
                            {
                                if (r.Percent <= lvl && d.LastWarned > lvl)
                                {
                                    ShowLowBatteryWarning(d.Name, r.Percent, false);
                                    d.LastWarned = lvl;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            foreach (var d in devices)
            {
                if (seenNow.Contains(d.Key)) continue;
                d.HasLiveData = false;
                if (d.LastGood != null && d.LastGood.Mode != "Bluetooth" && (DateTime.Now - d.LastGoodAt).TotalMinutes < 30)
                {
                    d.IsSleeping = true;
                    d.Active = true;
                    string baseTip = L10n.F("tip_slp", d.Name, d.LastGood.Percent, d.LastGoodAt);
                    string extra = settings.ShowDpiHzTooltip ? FormatDpiHz(d.LastGood) : "";
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                }
                else
                {
                    d.IsSleeping = false;
                    d.Active = false;
                }
            }

            devices.Sort(delegate (DeviceState a, DeviceState b)
            {
                int c = a.Kind.CompareTo(b.Kind);
                return c != 0 ? c : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });

            if (ComputeLayoutSignature() != lastLayoutSignature)
                RebuildTaskbarWindows();
            else
                RedrawAllIcons();

            var tipParts = new List<string>();
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                int pct; bool chg, slp;
                d.GetDisplayState(out pct, out chg, out slp);
                tipParts.Add(string.Format("{0}: {1}", d.Name.Split(' ')[0], pct >= 0 ? (pct + "%" + (chg ? "+" : "")) : "--"));
            }
            string combined = tipParts.Count > 0 ? string.Join(" | ", tipParts.ToArray()) : L10n.T("no_devices");
            tray.Text = combined.Length > 63 ? combined.Substring(0, 63) : combined;

            if (popup.Visible) popup.UpdateRows(devices);
            if (settingsForm != null && !settingsForm.IsDisposed && settingsForm.Visible)
                settingsForm.RefreshDevices(devices);
            if (hoverTip.Visible && hoveredWin != null)
            {
                DeviceState st;
                if (deviceMap.TryGetValue(hoveredWin.DeviceKey, out st))
                    hoverTip.ShowAbove(hoveredWin.GetScreenRect(), st.TipText);
            }
        }

        static string FormatDpiHz(DiscoveredReading r)
        {
            if (r == null || (r.Dpi <= 0 && r.PollingHz <= 0)) return "";
            if (r.Dpi > 0 && r.PollingHz > 0) return string.Format("{0} DPI • {1} Hz", r.Dpi, r.PollingHz);
            if (r.Dpi > 0) return r.Dpi + " DPI";
            return r.PollingHz + " Hz";
        }

        void ShowLowBatteryWarning(string devName, int pct, bool isTest)
        {
            if (settings.NotifySound)
            {
                try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
            }
            bool wasVisible = tray.Visible;
            if (!wasVisible) tray.Visible = true;
            tray.ShowBalloonTip(5000, L10n.F("warn_title", devName),
                isTest ? L10n.T("warn_test") : L10n.F("warn_body", pct),
                ToolTipIcon.Warning);
            if (!wasVisible)
            {
                var hideTimer = new System.Windows.Forms.Timer { Interval = 6000 };
                hideTimer.Tick += delegate
                {
                    hideTimer.Stop();
                    hideTimer.Dispose();
                    if (!settings.ShowTrayIcon && ringWindows.Count > 0) tray.Visible = false;
                };
                hideTimer.Start();
            }
        }

        void RedrawAllIcons()
        {
            bool light = IsLightTaskbar();
            foreach (var w in ringWindows)
            {
                DeviceState d;
                if (!deviceMap.TryGetValue(w.DeviceKey, out d)) continue;
                int pct; bool chg, slp;
                d.GetDisplayState(out pct, out chg, out slp);
                w.Render(pct, chg, slp, settings.Style, light, settings.RingDiameter);
            }
            UpdateTrayIconBitmap();
        }

        void UpdateTrayIconBitmap()
        {
            DeviceState first = null;
            foreach (var d in devices) if (d.Active) { first = d; break; }
            int pct = -1; bool chg = false, slp = true;
            DeviceKind kind = DeviceKind.Keyboard;
            if (first != null) { first.GetDisplayState(out pct, out chg, out slp); kind = first.Kind; }

            int sz = Math.Max(32, SystemInformation.SmallIconSize.Width * 2);
            using (var bmp = GlyphRenderer.RenderRingBitmap(sz, sz, sz - 2, kind, pct, chg, slp, settings.Style, IsLightTaskbar(), false, false))
            {
                IntPtr h = bmp.GetHicon();
                using (var tmp = Icon.FromHandle(h))
                {
                    var copy = (Icon)tmp.Clone();
                    DestroyIcon(h);
                    var old = currentTrayIcon;
                    currentTrayIcon = copy;
                    tray.Icon = copy;
                    if (old != null) old.Dispose();
                }
            }
        }

        static bool IsLightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (k != null && k.GetValue("SystemUsesLightTheme") is int && (int)k.GetValue("SystemUsesLightTheme") == 1)
                        return true;
            }
            catch { }
            return false;
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            timer.Stop();
            burstTimer.Stop();
            hoverTimer.Stop();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            hoverTip.Dispose();
            foreach (var w in ringWindows) w.Dispose();
            ringWindows.Clear();
            popup.Dispose();
            tray.Visible = false;
            tray.Dispose();
            if (currentTrayIcon != null) currentTrayIcon.Dispose();
            if (icoSettings != null) icoSettings.Dispose();
            if (icoRefresh != null) icoRefresh.Dispose();
            if (icoMonitor != null) icoMonitor.Dispose();
            if (icoExit != null) icoExit.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--test")
            {
                var list = DeviceScanner.ScanAll();
                if (list.Count == 0) { Console.WriteLine("BRAK"); return; }
                foreach (var r in list)
                    Console.WriteLine(string.Format("[{0}] {1} ({2}) : {3} chg={4} mode={5} {6} {7} {8}",
                        r.Kind, r.Name, r.Key, r.Percent >= 0 ? (r.Percent + "%") : "present", r.Charging, r.Mode ?? "-",
                        r.Detail ?? "", r.Dpi > 0 ? (r.Dpi + "DPI") : "", r.PollingHz > 0 ? (r.PollingHz + "Hz") : "").Trim());
                return;
            }
            bool created;
            using (var m = new Mutex(true, "TaskbarBatteryMonitor_SingleInstance", out created))
            {
                if (!created) return;
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }
}
