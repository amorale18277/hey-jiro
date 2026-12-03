import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { spawn, spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { z } from "zod";

const APP_DIR =
  process.env.HEY_JIRO_APP_DIR ||
  join(homedir(), ".gemini", "antigravity", "plugin_data", "hey-jiro", "app");
const PYDEPS_DIR = process.env.HEY_JIRO_PYDEPS || join(APP_DIR, "pydeps");
const PYTHON_EXE = process.env.HEY_JIRO_PYTHON || "python";
const PYTHON_ARGS = JSON.parse(process.env.HEY_JIRO_PYTHON_ARGS || "[]");

const CONFIG_PATH = join(APP_DIR, "config.json");
const LOG_PATH = join(APP_DIR, "hey_jiro.log");
const TRAY_EXE = join(APP_DIR, "HeyJiro.exe");
const CLI_EXE = join(APP_DIR, "HeyJiroCLI.exe");

let readyLock = null;

function runSync(command, args, options = {}) {
  return spawnSync(command, args, {
    encoding: "utf8",
    windowsHide: true,
    ...options,
  });
}

function getStartupShortcutPath() {
  const appData = process.env.APPDATA || join(homedir(), "AppData", "Roaming");
  return join(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "HeyJiro.lnk");
}

function isHeyJiroRunning() {
  const res = runSync("powershell.exe", [
    "-NoLogo",
    "-NoProfile",
    "-Command",
    "if (Get-Process -Name HeyJiro -ErrorAction SilentlyContinue) { 'RUNNING' } else { 'STOPPED' }",
  ]);
  return (res.stdout || "").trim().includes("RUNNING");
}

async function ensureReady() {
  if (readyLock) {
    return readyLock;
  }

  readyLock = (async () => {
    mkdirSync(APP_DIR, { recursive: true });
    mkdirSync(PYDEPS_DIR, { recursive: true });

    if (!existsSync(TRAY_EXE) || !existsSync(CLI_EXE)) {
      console.error("[hey-jiro-control] Compilando HeyJiro.exe y HeyJiroCLI.exe en", APP_DIR);
      const compRes = runSync(
        "powershell.exe",
        ["-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", join(APP_DIR, "compilar.ps1")],
        { cwd: APP_DIR }
      );
      if (compRes.status !== 0) {
        throw new Error(
          `Error compilando HeyJiro.cs: ${(compRes.stderr || compRes.stdout || "").trim()}`
        );
      }
    }

    const depsMarker = join(PYDEPS_DIR, ".deps_ok_v1");
    if (!existsSync(depsMarker)) {
      const pyEnv = {
        ...process.env,
        PYTHONPATH: process.env.PYTHONPATH ? `${PYDEPS_DIR};${process.env.PYTHONPATH}` : PYDEPS_DIR,
      };
      const checkPy = runSync(
        PYTHON_EXE,
        [...PYTHON_ARGS, "-c", "import numpy, sounddevice, speech_recognition"],
        { env: pyEnv }
      );
      if (checkPy.status !== 0) {
        console.error("[hey-jiro-control] Instalando paquetes de audio Python en", PYDEPS_DIR);
        const pipRes = runSync(PYTHON_EXE, [
          ...PYTHON_ARGS,
          "-m",
          "pip",
          "install",
          "--disable-pip-version-check",
          "--no-warn-script-location",
          "--target",
          PYDEPS_DIR,
          "SpeechRecognition",
          "sounddevice",
          "numpy",
        ]);
        if (pipRes.status !== 0) {
          throw new Error(
            `Error instalando dependencias de voz en Python (${PYTHON_EXE}): ${(
              pipRes.stderr ||
              pipRes.stdout ||
              ""
            ).trim()}`
          );
        }
      }
      writeFileSync(depsMarker, "ok\n", "utf8");
    }
  })();

  try {
    await readyLock;
  } finally {
    readyLock = null;
  }
}

function readConfigSafe() {
  if (!existsSync(CONFIG_PATH)) return {};
  try {
    return JSON.parse(readFileSync(CONFIG_PATH, "utf8"));
  } catch {
    return {};
  }
}

function readLogTail(maxLines = 15) {
  if (!existsSync(LOG_PATH)) return [];
  try {
    const lines = readFileSync(LOG_PATH, "utf8")
      .split(/\r?\n/)
      .filter((l) => l.trim().length > 0);
    return lines.slice(-maxLines);
  } catch {
    return [];
  }
}

function stopHeyJiroProcess() {
  const res = runSync("powershell.exe", [
    "-NoLogo",
    "-NoProfile",
    "-Command",
    "Stop-Process -Name HeyJiro -Force -ErrorAction SilentlyContinue",
  ]);
  return res.status === 0;
}

function launchHeyJiroDetached() {
  const child = spawn(TRAY_EXE, [], {
    cwd: APP_DIR,
    detached: true,
    stdio: "ignore",
    windowsHide: true,
    env: {
      ...process.env,
      HEY_JIRO_PYTHON: PYTHON_EXE,
      HEY_JIRO_PYDEPS: PYDEPS_DIR,
    },
  });
  child.unref();
}

const server = new McpServer({
  name: "hey-jiro-control",
  version: "1.0.0",
});

function toTextResult(obj) {
  return {
    content: [{ type: "text", text: JSON.stringify(obj, null, 2) }],
  };
}

function toErrorResult(err) {
  return {
    isError: true,
    content: [{ type: "text", text: `Error: ${err instanceof Error ? err.message : String(err)}` }],
  };
}

server.registerTool(
  "hey_jiro_status",
  {
    description:
      "Devuelve el estado actual de Hey Jiro: si está ejecutándose, si tiene inicio automático con Windows, la configuración activa y las últimas líneas del registro.",
    inputSchema: {},
    annotations: {
      readOnlyHint: true,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async () => {
    try {
      const startupShortcut = getStartupShortcutPath();
      return toTextResult({
        running: isHeyJiroRunning(),
        compiled: existsSync(TRAY_EXE) && existsSync(CLI_EXE),
        autostartEnabled: existsSync(startupShortcut),
        appDir: APP_DIR,
        config: readConfigSafe(),
        recentLog: readLogTail(15),
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

server.registerTool(
  "hey_jiro_start",
  {
    description:
      "Prepara (compila HeyJiro.exe e instala dependencias Python si faltan) e inicia el activador por voz Hey Jiro en segundo plano en la bandeja del sistema.",
    inputSchema: {},
    annotations: {
      readOnlyHint: false,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async () => {
    try {
      await ensureReady();
      if (isHeyJiroRunning()) {
        return toTextResult({
          ok: true,
          alreadyRunning: true,
          message: "Hey Jiro ya se encuentra activo en la bandeja del sistema.",
        });
      }
      launchHeyJiroDetached();
      await new Promise((r) => setTimeout(r, 900));
      return toTextResult({
        ok: true,
        alreadyRunning: false,
        running: isHeyJiroRunning(),
        toggleListenHotkey: readConfigSafe().toggleListenHotkey || "Alt+F5",
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

server.registerTool(
  "hey_jiro_stop",
  {
    description: "Detiene el proceso de Hey Jiro en ejecución y libera el micrófono por completo.",
    inputSchema: {},
    annotations: {
      readOnlyHint: false,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async () => {
    try {
      const wasRunning = isHeyJiroRunning();
      stopHeyJiroProcess();
      await new Promise((r) => setTimeout(r, 300));
      return toTextResult({
        ok: true,
        wasRunning,
        running: isHeyJiroRunning(),
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

server.registerTool(
  "hey_jiro_configure",
  {
    description:
      "Actualiza la configuración de Hey Jiro (frases de activación, atajo global, idioma, modo de activación, cooldown, sonido) y reinicia HeyJiro.exe si estaba activo.",
    inputSchema: {
      wakePhrases: z.array(z.string()).optional().describe("Lista de frases de activación reconocidas."),
      toggleListenHotkey: z
        .string()
        .optional()
        .describe("Atajo global de Windows para pausar/reanudar escucha (ej. 'Alt+F5')."),
      hotkey: z.string().optional().describe("Atajo SendKeys de modo voz en Antigravity (ej. '^m')."),
      language: z.string().optional().describe("Código de idioma para el reconocedor (ej. 'es-ES', 'en-US')."),
      activationMode: z
        .enum(["auto", "ui", "hotkey"])
        .optional()
        .describe("Modo de activación: 'auto' (UIA + atajo), 'ui' o 'hotkey'."),
      cooldownSeconds: z.number().int().min(1).max(120).optional().describe("Segundos mínimos entre disparos."),
      startListeningOnLaunch: z.boolean().optional().describe("Si debe iniciar escuchando al arrancar."),
      playSound: z.boolean().optional().describe("Si reproduce un sonido suave al detectar 'Hey Jiro'."),
    },
    annotations: {
      readOnlyHint: false,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async (params) => {
    try {
      const cfg = readConfigSafe();
      const updatableKeys = [
        "wakePhrases",
        "toggleListenHotkey",
        "hotkey",
        "language",
        "activationMode",
        "cooldownSeconds",
        "startListeningOnLaunch",
        "playSound",
      ];
      for (const k of updatableKeys) {
        if (params[k] !== undefined) {
          cfg[k] = params[k];
        }
      }
      writeFileSync(CONFIG_PATH, JSON.stringify(cfg, null, 2) + "\n", "utf8");

      const wasRunning = isHeyJiroRunning();
      if (wasRunning) {
        stopHeyJiroProcess();
        await new Promise((r) => setTimeout(r, 400));
        await ensureReady();
        launchHeyJiroDetached();
        await new Promise((r) => setTimeout(r, 800));
      }

      return toTextResult({
        ok: true,
        restarted: wasRunning,
        running: isHeyJiroRunning(),
        config: cfg,
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

server.registerTool(
  "hey_jiro_autostart",
  {
    description: "Activa o desactiva el inicio automático de Hey Jiro al encender Windows.",
    inputSchema: {
      enabled: z.boolean().describe("true para instalar inicio automático; false para desinstalarlo."),
    },
    annotations: {
      readOnlyHint: false,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async ({ enabled }) => {
    try {
      if (enabled) {
        await ensureReady();
      }
      const scriptPath = join(APP_DIR, "instalar_inicio_automatico.ps1");
      const psArgs = ["-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath];
      if (!enabled) {
        psArgs.push("-Desinstalar");
      }
      const res = runSync("powershell.exe", psArgs, { cwd: APP_DIR });
      if (res.status !== 0) {
        throw new Error((res.stderr || res.stdout || "").trim() || "Error configurando inicio automático");
      }
      return toTextResult({
        ok: true,
        autostartEnabled: existsSync(getStartupShortcutPath()),
        output: (res.stdout || "").trim(),
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

server.registerTool(
  "hey_jiro_diagnostics",
  {
    description:
      "Ejecuta diagnósticos de HeyJiroCLI.exe: 'self-test' (motor de voz y micrófono), 'inspect-ui' (botones visibles en Antigravity) o 'test-trigger' (probar enfoque y activación).",
    inputSchema: {
      mode: z
        .enum(["self-test", "inspect-ui", "test-trigger"])
        .describe("Modo de diagnóstico a ejecutar."),
    },
    annotations: {
      readOnlyHint: false,
      destructiveHint: false,
      openWorldHint: false,
    },
  },
  async ({ mode }) => {
    try {
      await ensureReady();
      const res = runSync(CLI_EXE, [`--${mode}`], {
        cwd: APP_DIR,
        env: {
          ...process.env,
          HEY_JIRO_PYTHON: PYTHON_EXE,
          HEY_JIRO_PYDEPS: PYDEPS_DIR,
        },
      });
      return toTextResult({
        ok: res.status === 0,
        exitCode: res.status,
        mode,
        output: ((res.stdout || "") + "\n" + (res.stderr || "")).trim(),
      });
    } catch (err) {
      return toErrorResult(err);
    }
  }
);

process.stdin.on("close", () => process.exit(0));
process.on("SIGINT", () => process.exit(0));
process.on("SIGTERM", () => process.exit(0));

const transport = new StdioServerTransport();
await server.connect(transport);
console.error("[hey-jiro-control] Servidor MCP conectado por stdio.");
