---
name: hey-jiro
description: Configura, inicia, detiene, diagnostica y gestiona el activador de modo voz en segundo plano "Hey Jiro" / "Oye Jiro" para Windows. Úsalo cuando el usuario pida activar el comando de voz manos libres, cambiar frases de activación, pausar el micrófono o configurar el inicio automático con Windows.
---

# Hey Jiro — Control de Activación por Voz en Windows

Usa las herramientas del servidor MCP `hey-jiro-control` para administrar la aplicación de bandeja **Hey Jiro** sin que el usuario tenga que compilar ni editar archivos manualmente.

## Herramientas disponibles (`hey-jiro-control`)

- `hey_jiro_status`: consulta si `HeyJiro.exe` está ejecutándose, si el inicio automático con Windows está activado, la configuración actual (`config.json`) y las últimas líneas de `hey_jiro.log`.
- `hey_jiro_start`: compila automáticamente `HeyJiro.exe` / `HeyJiroCLI.exe` e instala las dependencias de audio Python (`SpeechRecognition`, `sounddevice`, `numpy`) si faltan, y arranca **Hey Jiro** en segundo plano en la bandeja del sistema.
- `hey_jiro_stop`: detiene el proceso `HeyJiro` y libera el micrófono por completo.
- `hey_jiro_configure`: actualiza frases de activación (`wakePhrases`), atajo global de pausa/reanudación (`toggleListenHotkey`, por defecto `"Alt+F5"`), atajo del modo voz (`hotkey`, por defecto `"^m"`), idioma (`language`), modo de activación (`"auto"`, `"ui"`, `"hotkey"`), `cooldownSeconds`, `startListeningOnLaunch` o `playSound`. Reinicia `HeyJiro.exe` automáticamente si estaba activo.
- `hey_jiro_autostart`: activa (`enabled: true`) o desactiva (`enabled: false`) el inicio automático al encender Windows mediante `Startup\HeyJiro.lnk`.
- `hey_jiro_diagnostics`: ejecuta `HeyJiroCLI.exe` en modo `--self-test`, `--inspect-ui` o `--test-trigger` y devuelve la salida completa.

## Flujo recomendado

1. Empieza llamando a `hey_jiro_status` para conocer el estado actual.
2. Si el usuario quiere usar *"Hey Jiro"* / *"Oye Jiro"*, llama a `hey_jiro_start` y recuérdale que puede pausar o reanudar la escucha y liberar el micrófono en cualquier momento pulsando **`Alt + F5`** (o desde el ícono de micrófono en la bandeja del sistema).
3. Si desea cambiar frases o idioma de reconocimiento, usa `hey_jiro_configure`.
4. Si algo no activa el modo voz, ejecuta `hey_jiro_diagnostics` con `mode: "self-test"` o `mode: "inspect-ui"`.
