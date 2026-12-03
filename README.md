# Hey Jiro Voice Wake (`hey-jiro`)

Hands-free background wake-word activator (**"Hey Jiro"** / **"Oye Jiro"**) for Windows 10/11 and **Google Antigravity** plugin. Listens continuously in the background via Win32 microphone capture, focuses Antigravity, and starts Voice Mode automatically—with instant microphone release via `Alt + F5`.

---

## English

### Features

- **Real Background Listening**: Uses direct Win32 microphone capture (`sounddevice` + `SpeechRecognition` in `app/voice_listener.py`) so it keeps listening even when Antigravity is minimized, unfocused, or closed.
- **Zero-Waste Pause (`Alt + F5`)**: Pressing `Alt + F5` (or double-clicking the system tray icon) stops the microphone listener completely (0% CPU, microphone released) and toggles back on when pressed again.
- **Smart Activation (UI Automation + Hotkey Fallback)**:
  1. Finds and brings Antigravity to the foreground (or launches `%LOCALAPPDATA%\Programs\antigravity\Antigravity.exe` if closed).
  2. Clicks the Start Voice Mode button via Windows UI Automation (skipping if Voice Mode is already active).
  3. Falls back to the configured shortcut (`Ctrl + M` by default) if needed.
- **Dual Distribution**: Works both as a full **Antigravity Plugin** (skill + MCP server `hey-jiro-control`) and as a standalone **Windows Tray App** (`app/iniciar_hey_jiro.bat`).

### Requirements

- Windows 10 or Windows 11 (.NET Framework 4.x included in Windows)
- [Node.js](https://nodejs.org/) 20+ (when used as an Antigravity MCP plugin)
- [Python](https://www.python.org/) 3.9+

### Installation

#### As an Antigravity Plugin (Recommended)

```bash
agy plugin install amorale18277/hey-jiro
```

Or open from the Antigravity Marketplace once listed:

<a href="antigravity://customizations/marketplaces/antigravity-plugins-partners/plugins/hey-jiro">
  Open in Antigravity
</a>

#### As a Standalone Windows App

```powershell
git clone https://github.com/amorale18277/hey-jiro.git
cd hey-jiro\app
pip install SpeechRecognition sounddevice numpy
.\iniciar_hey_jiro.bat
```

### MCP Tools (`hey-jiro-control`)

| Tool | Description |
| --- | --- |
| `hey_jiro_status` | Check whether `HeyJiro.exe` is running, autostart status, active `config.json`, and recent log entries. |
| `hey_jiro_start` | Compile `HeyJiro.exe` / `HeyJiroCLI.exe` if needed, install audio dependencies into `${PLUGIN_DATA}`, and launch in the system tray. |
| `hey_jiro_stop` | Stop the running `HeyJiro` process and release the microphone. |
| `hey_jiro_configure` | Update `wakePhrases`, `toggleListenHotkey`, `hotkey`, `language`, `activationMode`, `cooldownSeconds`, `startListeningOnLaunch`, or `playSound`. |
| `hey_jiro_autostart` | Enable or disable automatic launch on Windows startup (`Startup\HeyJiro.lnk`). |
| `hey_jiro_diagnostics` | Run `--self-test`, `--inspect-ui`, or `--test-trigger` diagnostics via `HeyJiroCLI.exe`. |

---

## Español

### Características

- **Escucha real en segundo plano**: captura de micrófono Win32 directa (`sounddevice` + `SpeechRecognition`) que funciona aunque estés en el navegador, en otra app o con Antigravity minimizado/cerrado.
- **Control total del micrófono (`Alt + F5`)**: pulsa `Alt + F5` (o haz doble clic en el ícono de la bandeja del sistema) para detener por completo la escucha y liberar el micrófono, y vuelve a pulsarlo para reactivarla al instante.
- **Activación inteligente (UI Automation + Atajo)**:
  1. Trae al frente la ventana de **Antigravity** (o la abre automáticamente si estaba cerrada).
  2. Pulsa el botón de modo voz mediante **Windows UI Automation** (evitando apagarlo si ya está activo).
  3. Si no está expuesto por accesibilidad, envía el atajo configurado (`Ctrl + M` por defecto).

### Instalación rápida

#### Como Plugin de Antigravity

```bash
agy plugin install amorale18277/hey-jiro
```

#### Como aplicación independiente en Windows

```powershell
git clone https://github.com/amorale18277/hey-jiro.git
cd hey-jiro\app
pip install SpeechRecognition sounddevice numpy
.\iniciar_hey_jiro.bat
```

### Inicio automático con Windows

Desde `app\` (o usando la herramienta MCP `hey_jiro_autostart`):

```powershell
powershell -ExecutionPolicy Bypass -File .\instalar_inicio_automatico.ps1
```

## License

[MIT](./LICENSE)
