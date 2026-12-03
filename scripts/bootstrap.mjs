import { spawnSync } from "node:child_process";
import {
  copyFileSync,
  existsSync,
  mkdirSync,
  readdirSync,
  readFileSync,
  writeFileSync,
} from "node:fs";
import { homedir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const __dirname = dirname(fileURLToPath(import.meta.url));
const pluginRoot = dirname(__dirname);
const runtimeDir =
  process.env.PLUGIN_DATA ||
  join(homedir(), ".gemini", "antigravity", "plugin_data", "hey-jiro");
const appRuntimeDir = join(runtimeDir, "app");
const pydepsDir = join(appRuntimeDir, "pydeps");

mkdirSync(runtimeDir, { recursive: true });
mkdirSync(appRuntimeDir, { recursive: true });
mkdirSync(pydepsDir, { recursive: true });

const runtimePkgPath = join(runtimeDir, "package.json");
const desiredPkg = JSON.stringify(
  {
    name: "hey-jiro-mcp-runtime",
    version: "1.0.0",
    private: true,
    type: "module",
    dependencies: {
      "@modelcontextprotocol/sdk": "^1.32.2",
      zod: "^3.25.0",
    },
  },
  null,
  2
);

if (!existsSync(runtimePkgPath) || readFileSync(runtimePkgPath, "utf8") !== desiredPkg) {
  writeFileSync(runtimePkgPath, desiredPkg, "utf8");
}

const sdkPkgCheck = join(runtimeDir, "node_modules", "@modelcontextprotocol", "sdk", "package.json");
const zodPkgCheck = join(runtimeDir, "node_modules", "zod", "package.json");

if (!existsSync(sdkPkgCheck) || !existsSync(zodPkgCheck)) {
  console.error("[hey-jiro-control] Instalando dependencias Node.js en", runtimeDir);
  const npmRes = spawnSync("npm", ["install", "--no-audit", "--no-fund", "--loglevel=error"], {
    cwd: runtimeDir,
    stdio: ["ignore", process.stderr, process.stderr],
    shell: process.platform === "win32",
    windowsHide: true,
  });
  if (npmRes.status !== 0) {
    console.error("[hey-jiro-control] Error ejecutando npm install:", npmRes.error || npmRes.status);
    process.exit(1);
  }
}

copyFileSync(join(__dirname, "hey-jiro-mcp.mjs"), join(runtimeDir, "hey-jiro-mcp.mjs"));

const sourceAppDir = join(pluginRoot, "app");
const syncFiles = [
  "HeyJiro.cs",
  "voice_listener.py",
  "compilar.ps1",
  "instalar_inicio_automatico.ps1",
  "iniciar_hey_jiro.bat",
  "iniciar_hey_jiro_consola.bat",
];
for (const file of syncFiles) {
  const srcFile = join(sourceAppDir, file);
  if (existsSync(srcFile)) {
    copyFileSync(srcFile, join(appRuntimeDir, file));
  }
}

const targetConfig = join(appRuntimeDir, "config.json");
const sourceConfig = join(sourceAppDir, "config.json");
if (!existsSync(targetConfig) && existsSync(sourceConfig)) {
  copyFileSync(sourceConfig, targetConfig);
}

function collectPythonCandidates() {
  const candidates = [];
  if (process.env.HEY_JIRO_PYTHON) {
    candidates.push([process.env.HEY_JIRO_PYTHON, []]);
  }
  candidates.push(["python", []]);
  candidates.push(["py", ["-3"]]);

  const searchBases = [
    join(process.env.LOCALAPPDATA || "", "Programs", "Python"),
    "C:\\",
    process.env.ProgramFiles || "C:\\Program Files",
  ];

  for (const base of searchBases) {
    if (!base || !existsSync(base)) continue;
    try {
      const dirs = readdirSync(base, { withFileTypes: true })
        .filter((d) => d.isDirectory() && /^Python\d+/i.test(d.name))
        .map((d) => d.name)
        .sort()
        .reverse();
      for (const dirName of dirs) {
        const exe = join(base, dirName, "python.exe");
        if (existsSync(exe)) {
          candidates.push([exe, []]);
        }
      }
    } catch {
      // Ignorar directorios sin permisos
    }
  }
  return candidates;
}

function findWorkingPython() {
  for (const [exe, prefixArgs] of collectPythonCandidates()) {
    try {
      const res = spawnSync(
        exe,
        [
          ...prefixArgs,
          "-c",
          "import sys; raise SystemExit(0 if sys.version_info >= (3, 9) else 1); ",
        ],
        { stdio: "ignore", windowsHide: true }
      );
      if (res.status === 0) {
        const pathRes = spawnSync(
          exe,
          [...prefixArgs, "-c", "import sys; print(sys.executable)"],
          { encoding: "utf8", windowsHide: true }
        );
        const resolvedExe = (pathRes.stdout || "").trim() || exe;
        return { exe: resolvedExe, prefixArgs: [] };
      }
    } catch {
      // Probar siguiente candidato
    }
  }
  return null;
}

const py = findWorkingPython();
if (py) {
  process.env.HEY_JIRO_PYTHON = py.exe;
  process.env.HEY_JIRO_PYTHON_ARGS = JSON.stringify(py.prefixArgs);
} else {
  process.env.HEY_JIRO_PYTHON = "python";
  process.env.HEY_JIRO_PYTHON_ARGS = "[]";
}
process.env.HEY_JIRO_APP_DIR = appRuntimeDir;
process.env.HEY_JIRO_PYDEPS = pydepsDir;

await import(pathToFileURL(join(runtimeDir, "hey-jiro-mcp.mjs")).href);
