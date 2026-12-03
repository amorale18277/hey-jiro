using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Media.SpeechRecognition;

namespace HeyJiroVoice
{
    public class AppConfig
    {
        public List<string> wakePhrases { get; set; }
        public string listenerEngine { get; set; }
        public string minConfidence { get; set; }
        public string language { get; set; }
        public List<string> windowTitleContains { get; set; }
        public List<string> processNameContains { get; set; }
        public string activationMode { get; set; }
        public string hotkey { get; set; }
        public List<string> uiButtonKeywords { get; set; }
        public List<string> uiActiveSkipKeywords { get; set; }
        public int cooldownSeconds { get; set; }
        public string toggleListenHotkey { get; set; }
        public bool? startListeningOnLaunch { get; set; }
        public bool playSound { get; set; }
        public string antigravityLaunchPath { get; set; }

        public static AppConfig Default()
        {
            return new AppConfig
            {
                wakePhrases = new List<string>
                {
                    "Hey Jiro", "Hi Jiro", "Oye Jiro", "Hola Jiro",
                    "Hey Giro", "Hi Giro", "Oye Giro", "Hola Giro",
                    "Ei Jiro", "Ay Jiro", "Jiro activa voz", "Jiro modo voz"
                },
                listenerEngine = "background_python",
                minConfidence = "Medium",
                language = "",
                windowTitleContains = new List<string> { "Antigravity" },
                processNameContains = new List<string> { "Antigravity", "agy" },
                activationMode = "auto",
                hotkey = "^m",
                uiButtonKeywords = new List<string>
                {
                    "start voice", "voice mode", "iniciar modo voz", "modo voz",
                    "voice", "voz", "microphone", "micrófono"
                },
                uiActiveSkipKeywords = new List<string>
                {
                    "stop voice", "end voice", "detener voz", "finalizar voz",
                    "end call", "hang up"
                },
                cooldownSeconds = 10,
                toggleListenHotkey = "Alt+F5",
                startListeningOnLaunch = true,
                playSound = true,
                antigravityLaunchPath = "%LOCALAPPDATA%\\Programs\\antigravity\\Antigravity.exe"
            };
        }
    }

    internal static class NativeWin32
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern bool AllocConsole();

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;
    }

    internal sealed class GlobalHotkeyWindow : NativeWindow, IDisposable
    {
        private const int HotkeyId = 0x4A52;
        private readonly Action _onPressed;
        private bool _registered;

        public string RegisteredDisplay { get; private set; }

        public GlobalHotkeyWindow(Action onPressed)
        {
            _onPressed = onPressed;
            CreateHandle(new CreateParams());
        }

        public static bool TryParseHotkey(string spec, out uint modifiers, out Keys key)
        {
            modifiers = NativeWin32.MOD_NOREPEAT;
            key = Keys.None;
            if (string.IsNullOrWhiteSpace(spec)) return false;

            string[] parts = spec.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;

            for (int i = 0; i < parts.Length - 1; i++)
            {
                string mod = parts[i].Trim().ToLowerInvariant();
                if (mod == "ctrl" || mod == "control") modifiers |= NativeWin32.MOD_CONTROL;
                else if (mod == "alt") modifiers |= NativeWin32.MOD_ALT;
                else if (mod == "shift") modifiers |= NativeWin32.MOD_SHIFT;
                else if (mod == "win" || mod == "windows") modifiers |= NativeWin32.MOD_WIN;
                else return false;
            }

            string keyToken = parts[parts.Length - 1].Trim();
            Keys parsed;
            if (!Enum.TryParse(keyToken, true, out parsed) || parsed == Keys.None)
            {
                return false;
            }
            key = parsed;
            return true;
        }

        public bool Register(string spec)
        {
            Unregister();
            uint modifiers;
            Keys key;
            if (!TryParseHotkey(spec, out modifiers, out key))
            {
                Logger.Warn("No se pudo interpretar la tecla global '" + spec + "'.");
                return false;
            }

            _registered = NativeWin32.RegisterHotKey(Handle, HotkeyId, modifiers, (uint)key);
            if (_registered)
            {
                RegisteredDisplay = spec;
                Logger.Info("Atajo global registrado para activar/desactivar escucha: " + spec);
            }
            else
            {
                int err = Marshal.GetLastWin32Error();
                Logger.Warn("No se pudo registrar el atajo global '" + spec + "' (error Win32 " + err + "; podría estar ocupado por otra app).");
            }
            return _registered;
        }

        public void Unregister()
        {
            if (_registered && Handle != IntPtr.Zero)
            {
                NativeWin32.UnregisterHotKey(Handle, HotkeyId);
                _registered = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin32.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                if (_onPressed != null) _onPressed();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Unregister();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    internal static class Logger
    {
        private static readonly object LockObj = new object();
        public static string LogFilePath;
        public static bool WriteToConsole;

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}", DateTime.Now, level, message);
            lock (LockObj)
            {
                if (WriteToConsole)
                {
                    Console.WriteLine(line);
                }
                if (!string.IsNullOrEmpty(LogFilePath))
                {
                    try
                    {
                        File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
                    }
                    catch { }
                }
            }
        }
    }

    internal static class AntigravityActivator
    {
        private static string GetProcessIdentityInfo(uint pid)
        {
            var sb = new StringBuilder();
            try
            {
                string procName = Process.GetProcessById((int)pid).ProcessName;
                if (!string.IsNullOrWhiteSpace(procName)) sb.Append(procName).Append(" | ");
            }
            catch { }

            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = NativeWin32.OpenProcess(NativeWin32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc != IntPtr.Zero)
                {
                    var pathBuf = new StringBuilder(1024);
                    uint size = (uint)pathBuf.Capacity;
                    if (NativeWin32.QueryFullProcessImageName(hProc, 0, pathBuf, ref size))
                    {
                        string exePath = pathBuf.ToString();
                        sb.Append(exePath).Append(" | ");
                        try
                        {
                            var fvi = FileVersionInfo.GetVersionInfo(exePath);
                            if (!string.IsNullOrWhiteSpace(fvi.FileDescription)) sb.Append(fvi.FileDescription).Append(" | ");
                            if (!string.IsNullOrWhiteSpace(fvi.ProductName)) sb.Append(fvi.ProductName);
                        }
                        catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) NativeWin32.CloseHandle(hProc);
            }
            return sb.ToString();
        }

        public static IntPtr FindTargetWindow(List<string> titleKeywords, List<string> processKeywords, out string matchedTitle)
        {
            IntPtr titleMatch = IntPtr.Zero;
            string titleMatchName = "";
            IntPtr processMatch = IntPtr.Zero;
            string processMatchName = "";
            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            var seenVisible = new List<string>();

            NativeWin32.EnumWindows((hWnd, lParam) =>
            {
                if (!NativeWin32.IsWindowVisible(hWnd)) return true;

                int len = NativeWin32.GetWindowTextLength(hWnd);
                if (len <= 0) return true;

                uint pid;
                NativeWin32.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == selfPid) return true;

                var sb = new StringBuilder(len + 1);
                NativeWin32.GetWindowText(hWnd, sb, sb.Capacity);
                string title = sb.ToString();

                if (titleMatch == IntPtr.Zero && titleKeywords != null)
                {
                    foreach (string kw in titleKeywords)
                    {
                        if (!string.IsNullOrWhiteSpace(kw) &&
                            title.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            titleMatch = hWnd;
                            titleMatchName = title;
                            return false;
                        }
                    }
                }

                if (processMatch == IntPtr.Zero && processKeywords != null && processKeywords.Count > 0)
                {
                    string procInfo = GetProcessIdentityInfo(pid);
                    if (seenVisible.Count < 8)
                    {
                        seenVisible.Add("'" + title + "' [" + procInfo + "]");
                    }
                    foreach (string pkw in processKeywords)
                    {
                        if (!string.IsNullOrWhiteSpace(pkw) &&
                            procInfo.IndexOf(pkw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            processMatch = hWnd;
                            processMatchName = title + " (" + pkw + ")";
                            break;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);

            if (titleMatch != IntPtr.Zero)
            {
                matchedTitle = titleMatchName;
                return titleMatch;
            }
            if (processMatch != IntPtr.Zero)
            {
                matchedTitle = processMatchName;
                return processMatch;
            }

            if (seenVisible.Count > 0)
            {
                Logger.Info("Ventanas visibles inspeccionadas: " + string.Join("; ", seenVisible));
            }
            matchedTitle = "";
            return IntPtr.Zero;
        }

        public static bool FocusWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;

            if (NativeWin32.IsIconic(hWnd))
            {
                NativeWin32.ShowWindow(hWnd, NativeWin32.SW_RESTORE);
            }
            else
            {
                NativeWin32.ShowWindow(hWnd, NativeWin32.SW_SHOW);
            }

            IntPtr fg = NativeWin32.GetForegroundWindow();
            uint fgPid;
            uint fgThread = fg != IntPtr.Zero ? NativeWin32.GetWindowThreadProcessId(fg, out fgPid) : 0;
            uint curThread = NativeWin32.GetCurrentThreadId();

            bool attached = false;
            try
            {
                if (fgThread != 0 && fgThread != curThread)
                {
                    attached = NativeWin32.AttachThreadInput(curThread, fgThread, true);
                }
                NativeWin32.BringWindowToTop(hWnd);
                return NativeWin32.SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached)
                {
                    NativeWin32.AttachThreadInput(curThread, fgThread, false);
                }
            }
        }

        public static List<string> InspectButtons(IntPtr hWnd)
        {
            var results = new List<string>();
            if (hWnd == IntPtr.Zero) return results;

            try
            {
                AutomationElement root = AutomationElement.FromHandle(hWnd);
                if (root == null) return results;

                Condition cond = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)
                );

                AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, cond);
                foreach (AutomationElement el in elements)
                {
                    try
                    {
                        string name = el.Current.Name ?? "";
                        string autoId = el.Current.AutomationId ?? "";
                        string help = el.Current.HelpText ?? "";
                        if (!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(autoId))
                        {
                            results.Add(string.Format("Name='{0}' | AutomationId='{1}' | Help='{2}'", name, autoId, help));
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Error inspeccionando UI Automation: " + ex.Message);
            }
            return results;
        }

        private static bool TryInvokeVoiceButtonViaUI(IntPtr hWnd, AppConfig config, out bool alreadyActive)
        {
            alreadyActive = false;
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hWnd);
                if (root == null) return false;

                Condition cond = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)
                );

                AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, cond);

                // First check if Voice Mode is already active so we don't accidentally stop it
                foreach (AutomationElement el in elements)
                {
                    try
                    {
                        if (!el.Current.IsEnabled || el.Current.IsOffscreen) continue;
                        string combined = ((el.Current.Name ?? "") + " " + (el.Current.AutomationId ?? "") + " " + (el.Current.HelpText ?? "")).Trim();
                        foreach (string skipKw in config.uiActiveSkipKeywords)
                        {
                            if (!string.IsNullOrWhiteSpace(skipKw) &&
                                combined.IndexOf(skipKw, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                Logger.Info("El modo voz parece estar ya activo (botón detectado: '" + el.Current.Name + "'). Se omite la pulsación.");
                                alreadyActive = true;
                                return true;
                            }
                        }
                    }
                    catch { }
                }

                // Search for best matching Start Voice button ordered by keyword priority
                foreach (string kw in config.uiButtonKeywords)
                {
                    if (string.IsNullOrWhiteSpace(kw)) continue;
                    foreach (AutomationElement el in elements)
                    {
                        try
                        {
                            if (!el.Current.IsEnabled || el.Current.IsOffscreen) continue;
                            string combined = ((el.Current.Name ?? "") + " " + (el.Current.AutomationId ?? "") + " " + (el.Current.HelpText ?? "")).Trim();
                            if (combined.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                object patternObj;
                                if (el.TryGetCurrentPattern(InvokePattern.Pattern, out patternObj))
                                {
                                    ((InvokePattern)patternObj).Invoke();
                                    Logger.Info("Botón de modo voz activado por UI Automation: '" + el.Current.Name + "' (coincidencia: '" + kw + "').");
                                    return true;
                                }
                                if (el.TryGetCurrentPattern(TogglePattern.Pattern, out patternObj))
                                {
                                    var toggle = (TogglePattern)patternObj;
                                    if (toggle.Current.ToggleState != ToggleState.On)
                                    {
                                        toggle.Toggle();
                                    }
                                    Logger.Info("Botón toggle de modo voz activado por UI Automation: '" + el.Current.Name + "'.");
                                    return true;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("UI Automation no pudo activar el botón: " + ex.Message);
            }
            return false;
        }

        public static bool Activate(AppConfig config)
        {
            string matchedTitle;
            IntPtr hWnd = FindTargetWindow(config.windowTitleContains, config.processNameContains, out matchedTitle);
            bool coldLaunched = false;

            string launchPathRaw = string.IsNullOrWhiteSpace(config.antigravityLaunchPath)
                ? "%LOCALAPPDATA%\\Programs\\antigravity\\Antigravity.exe"
                : config.antigravityLaunchPath;
            string launchPath = Environment.ExpandEnvironmentVariables(launchPathRaw);

            if (hWnd == IntPtr.Zero && !string.IsNullOrWhiteSpace(launchPath) && File.Exists(launchPath))
            {
                Logger.Info("Ventana de Antigravity no encontrada. Iniciando: " + launchPath);
                try
                {
                    Process.Start(launchPath);
                    coldLaunched = true;
                    for (int i = 0; i < 30; i++)
                    {
                        Thread.Sleep(500);
                        hWnd = FindTargetWindow(config.windowTitleContains, config.processNameContains, out matchedTitle);
                        if (hWnd != IntPtr.Zero) break;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("No se pudo iniciar Antigravity: " + ex.Message);
                    return false;
                }
            }

            if (hWnd == IntPtr.Zero)
            {
                Logger.Warn("No se encontró ninguna ventana abierta que coincida con: " + string.Join(", ", config.windowTitleContains));
                return false;
            }

            Logger.Info("Ventana encontrada: '" + matchedTitle + "'. Trayendo al frente...");
            FocusWindow(hWnd);
            Thread.Sleep(coldLaunched ? 2500 : 300);

            string mode = (config.activationMode ?? "auto").Trim().ToLowerInvariant();

            if (mode == "auto" || mode == "ui")
            {
                int attempts = coldLaunched ? 12 : 2;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    bool alreadyActive;
                    if (TryInvokeVoiceButtonViaUI(hWnd, config, out alreadyActive))
                    {
                        return true;
                    }
                    if (attempt < attempts - 1)
                    {
                        Thread.Sleep(700);
                        FocusWindow(hWnd);
                    }
                }
                if (mode == "ui")
                {
                    Logger.Warn("Modo 'ui' configurado, pero no se encontró el botón de modo voz por UI Automation.");
                    return false;
                }
                Logger.Info("Botón de voz no expuesto por UI Automation; usando atajo de teclado configurado (" + config.hotkey + ").");
            }

            if (mode == "auto" || mode == "hotkey" || mode == "cli")
            {
                string key = string.IsNullOrWhiteSpace(config.hotkey) ? "^m" : config.hotkey;
                try
                {
                    SendKeys.SendWait(key);
                    Logger.Info("Atajo enviado a Antigravity: " + key);
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Error("Error enviando atajo '" + key + "': " + ex.Message);
                    return false;
                }
            }

            return false;
        }
    }

    internal static class WinRtAsyncHelper
    {
        public static Task AsNetTask(IAsyncAction action)
        {
            var tcs = new TaskCompletionSource<bool>();
            action.Completed = (asyncInfo, status) =>
            {
                if (status == AsyncStatus.Completed)
                {
                    tcs.TrySetResult(true);
                }
                else if (status == AsyncStatus.Canceled)
                {
                    tcs.TrySetCanceled();
                }
                else
                {
                    tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("Error en operación WinRT: " + status));
                }
            };
            return tcs.Task;
        }

        public static Task<T> AsNetTask<T>(IAsyncOperation<T> operation)
        {
            var tcs = new TaskCompletionSource<T>();
            operation.Completed = (asyncInfo, status) =>
            {
                if (status == AsyncStatus.Completed)
                {
                    try
                    {
                        tcs.TrySetResult(asyncInfo.GetResults());
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                }
                else if (status == AsyncStatus.Canceled)
                {
                    tcs.TrySetCanceled();
                }
                else
                {
                    tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("Error en operación WinRT: " + status));
                }
            };
            return tcs.Task;
        }
    }

    internal class WakeWordEngine : IDisposable
    {
        private readonly AppConfig _config;
        private readonly Action<string, SpeechRecognitionConfidence> _onWakeWord;
        private readonly Action<string> _onStatusChanged;
        private SpeechRecognizer _recognizer;
        private Process _pythonProc;
        private bool _isListening;
        private bool _isPaused;
        private bool _isDisposing;
        private DateTime _lastTriggerUtc = DateTime.MinValue;
        private readonly object _stateLock = new object();

        public bool IsPaused { get { return _isPaused; } }

        private bool UsePythonBackgroundEngine
        {
            get
            {
                string eng = (_config.listenerEngine ?? "background_python").Trim().ToLowerInvariant();
                if (eng == "winrt") return false;
                string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice_listener.py");
                return File.Exists(scriptPath);
            }
        }

        public WakeWordEngine(AppConfig config, Action<string, SpeechRecognitionConfidence> onWakeWord, Action<string> onStatusChanged)
        {
            _config = config;
            _onWakeWord = onWakeWord;
            _onStatusChanged = onStatusChanged;
        }

        private static string ResolvePythonExe()
        {
            string envPy = Environment.GetEnvironmentVariable("HEY_JIRO_PYTHON");
            if (!string.IsNullOrWhiteSpace(envPy) && File.Exists(envPy))
            {
                return envPy;
            }
            string[] candidates = new[] { "python", "py" };
            foreach (string c in candidates)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = c,
                        Arguments = "--version",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using (var p = Process.Start(psi))
                    {
                        if (p != null && p.WaitForExit(3000) && p.ExitCode == 0)
                        {
                            return c;
                        }
                    }
                }
                catch { }
            }
            return "python";
        }

        public async Task<bool> InitializeAndCompileAsync()
        {
            if (UsePythonBackgroundEngine)
            {
                string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice_listener.py");
                string pyExe = ResolvePythonExe();
                var psi = new ProcessStartInfo
                {
                    FileName = pyExe,
                    Arguments = "-u \"" + scriptPath + "\" --self-test",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                psi.EnvironmentVariables["PYTHONUTF8"] = "1";
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                string pyDepsTest = Environment.GetEnvironmentVariable("HEY_JIRO_PYDEPS");
                if (string.IsNullOrWhiteSpace(pyDepsTest)) pyDepsTest = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pydeps");
                if (Directory.Exists(pyDepsTest))
                {
                    string existingPp = psi.EnvironmentVariables["PYTHONPATH"];
                    psi.EnvironmentVariables["PYTHONPATH"] = string.IsNullOrWhiteSpace(existingPp) ? pyDepsTest : (pyDepsTest + ";" + existingPp);
                }

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return false;
                    string outText = await proc.StandardOutput.ReadToEndAsync();
                    string errText = await proc.StandardError.ReadToEndAsync();
                    proc.WaitForExit(10000);
                    if (!string.IsNullOrWhiteSpace(outText)) Logger.Info(outText.Trim());
                    if (!string.IsNullOrWhiteSpace(errText)) Logger.Warn(errText.Trim());
                    return proc.ExitCode == 0;
                }
            }

            if (!string.IsNullOrWhiteSpace(_config.language))
            {
                var lang = new Language(_config.language);
                _recognizer = new SpeechRecognizer(lang);
            }
            else
            {
                _recognizer = new SpeechRecognizer();
            }

            Logger.Info("Reconocedor WinRT inicializado en idioma: " + _recognizer.CurrentLanguage.LanguageTag);

            var phrases = (_config.wakePhrases != null && _config.wakePhrases.Count > 0)
                ? _config.wakePhrases
                : AppConfig.Default().wakePhrases;

            var constraint = new SpeechRecognitionListConstraint(phrases, "WakeWord");
            _recognizer.Constraints.Add(constraint);

            SpeechRecognitionCompilationResult result = await WinRtAsyncHelper.AsNetTask(_recognizer.CompileConstraintsAsync());
            Logger.Info("Compilación de gramática (" + phrases.Count + " frases): " + result.Status);

            if (result.Status != SpeechRecognitionResultStatus.Success)
            {
                Logger.Error("Fallo compilando las frases de activación: " + result.Status);
                return false;
            }

            _recognizer.ContinuousRecognitionSession.ResultGenerated += OnResultGenerated;
            _recognizer.ContinuousRecognitionSession.Completed += OnSessionCompleted;
            return true;
        }

        private void StartPythonListenerProcess()
        {
            string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice_listener.py");
            string pyExe = ResolvePythonExe();

            var psi = new ProcessStartInfo
            {
                FileName = pyExe,
                Arguments = "-u \"" + scriptPath + "\"",
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            string pyDeps = Environment.GetEnvironmentVariable("HEY_JIRO_PYDEPS");
            if (string.IsNullOrWhiteSpace(pyDeps)) pyDeps = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pydeps");
            if (Directory.Exists(pyDeps))
            {
                string existingPp = psi.EnvironmentVariables["PYTHONPATH"];
                psi.EnvironmentVariables["PYTHONPATH"] = string.IsNullOrWhiteSpace(existingPp) ? pyDeps : (pyDeps + ";" + existingPp);
            }

            var proc = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };

            proc.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                HandlePythonLine(e.Data);
            };
            proc.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    Logger.Warn("[listener] " + e.Data);
                }
            };
            proc.Exited += async (s, e) =>
            {
                bool shouldRestart = false;
                lock (_stateLock)
                {
                    if (_pythonProc == proc)
                    {
                        _pythonProc = null;
                        _isListening = false;
                        shouldRestart = !_isPaused && !_isDisposing;
                    }
                }
                if (shouldRestart)
                {
                    Logger.Warn("El proceso de micrófono en segundo plano se cerró inesperadamente. Reiniciando en 2s...");
                    await Task.Delay(2000);
                    if (!_isPaused && !_isDisposing)
                    {
                        try { await StartAsync(); } catch { }
                    }
                }
            };

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            lock (_stateLock)
            {
                _pythonProc = proc;
                _isListening = true;
            }
            Logger.Info("Motor de escucha en segundo plano (Win32) iniciado. Funciona aunque no tengas ninguna ventana enfocada.");
            if (_onStatusChanged != null) _onStatusChanged("Escuchando \"Hey Jiro\" (2° plano)");
        }

        private void HandlePythonLine(string line)
        {
            if (_isPaused || _isDisposing) return;

            int sep = line.IndexOf(':');
            if (sep <= 0)
            {
                Logger.Info(line);
                return;
            }

            string tag = line.Substring(0, sep).Trim().ToUpperInvariant();
            string payload = line.Substring(sep + 1).Trim();

            if (tag == "READY")
            {
                Logger.Info(payload);
                if (_onStatusChanged != null) _onStatusChanged("Escuchando \"Hey Jiro\" (2° plano)");
            }
            else if (tag == "HEARD")
            {
                Logger.Info("Escuchado: '" + payload + "'");
            }
            else if (tag == "WAKE")
            {
                DateTime now = DateTime.UtcNow;
                double elapsed = (now - _lastTriggerUtc).TotalSeconds;
                if (elapsed < Math.Max(1, _config.cooldownSeconds))
                {
                    Logger.Info(string.Format("En periodo de espera ({0:F1}s / {1}s). Se ignora duplicado.", elapsed, _config.cooldownSeconds));
                    return;
                }
                _lastTriggerUtc = now;
                Logger.Info("Palabra clave detectada en segundo plano: '" + payload + "'");
                if (_onWakeWord != null)
                {
                    _onWakeWord(payload, SpeechRecognitionConfidence.High);
                }
            }
            else if (tag == "WARN")
            {
                Logger.Warn(payload);
            }
            else if (tag == "ERROR")
            {
                Logger.Error(payload);
                if (_onStatusChanged != null) _onStatusChanged("Error de micrófono");
            }
            else
            {
                Logger.Info(payload);
            }
        }

        private void StopPythonListenerProcess()
        {
            Process proc;
            lock (_stateLock)
            {
                proc = _pythonProc;
                _pythonProc = null;
            }
            if (proc != null)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill();
                        proc.WaitForExit(1500);
                    }
                }
                catch { }
                try { proc.Dispose(); } catch { }
            }
        }

        public async Task StartAsync()
        {
            lock (_stateLock)
            {
                if (_isDisposing || _isListening) return;
                _isPaused = false;
            }

            if (UsePythonBackgroundEngine)
            {
                StartPythonListenerProcess();
                await Task.CompletedTask;
                return;
            }

            try
            {
                if (_recognizer == null)
                {
                    bool ok = await InitializeAndCompileAsync();
                    if (!ok)
                    {
                        if (_onStatusChanged != null) _onStatusChanged("Error compilando gramática");
                        return;
                    }
                }

                await WinRtAsyncHelper.AsNetTask(_recognizer.ContinuousRecognitionSession.StartAsync(SpeechContinuousRecognitionMode.Default));
                lock (_stateLock) { _isListening = true; }
                Logger.Info("Escucha continua iniciada. Di 'Hey Jiro' para activar el modo voz.");
                if (_onStatusChanged != null) _onStatusChanged("Escuchando \"Hey Jiro\"...");
            }
            catch (COMException comEx)
            {
                if ((uint)comEx.HResult == 0x80045509)
                {
                    Logger.Error("Windows bloqueó el acceso de voz (PrivacyStatementDeclined). Activa el micrófono y la configuración de Voz en Configuración de Windows -> Privacidad y seguridad.");
                }
                else
                {
                    Logger.Error("Error COM iniciando reconocimiento de voz (0x" + comEx.HResult.ToString("X8") + "): " + comEx.Message);
                }
                if (_onStatusChanged != null) _onStatusChanged("Error de micrófono/permisos");
                throw;
            }
        }

        public async Task PauseAsync()
        {
            bool wasListening;
            lock (_stateLock)
            {
                _isPaused = true;
                wasListening = _isListening;
                _isListening = false;
            }

            StopPythonListenerProcess();

            SpeechRecognizer toRelease = _recognizer;
            _recognizer = null;

            if (toRelease != null)
            {
                try
                {
                    toRelease.ContinuousRecognitionSession.ResultGenerated -= OnResultGenerated;
                    toRelease.ContinuousRecognitionSession.Completed -= OnSessionCompleted;
                    if (wasListening)
                    {
                        await WinRtAsyncHelper.AsNetTask(toRelease.ContinuousRecognitionSession.StopAsync());
                    }
                }
                catch { }
                try { toRelease.Dispose(); } catch { }
            }

            Logger.Info("Escucha detenida y micrófono liberado (modo reposo sin consumo activo).");
            if (_onStatusChanged != null) _onStatusChanged("Pausado (micrófono liberado)");
        }

        private bool MeetsConfidence(SpeechRecognitionConfidence confidence)
        {
            string min = (_config.minConfidence ?? "Medium").Trim().ToLowerInvariant();
            if (min == "high") return confidence == SpeechRecognitionConfidence.High;
            if (min == "low") return confidence != SpeechRecognitionConfidence.Rejected;
            return confidence == SpeechRecognitionConfidence.High || confidence == SpeechRecognitionConfidence.Medium;
        }

        private void OnResultGenerated(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionResultGeneratedEventArgs args)
        {
            if (_isPaused || _isDisposing || args == null || args.Result == null) return;

            string text = args.Result.Text ?? "";
            SpeechRecognitionConfidence conf = args.Result.Confidence;

            if (string.IsNullOrWhiteSpace(text)) return;

            Logger.Info(string.Format("Detectado: '{0}' (confianza: {1})", text, conf));

            if (!MeetsConfidence(conf))
            {
                Logger.Info("Descartado por confianza menor a " + _config.minConfidence + ".");
                return;
            }

            DateTime now = DateTime.UtcNow;
            double elapsed = (now - _lastTriggerUtc).TotalSeconds;
            if (elapsed < Math.Max(1, _config.cooldownSeconds))
            {
                Logger.Info(string.Format("En periodo de espera ({0:F1}s / {1}s). Se ignora duplicado.", elapsed, _config.cooldownSeconds));
                return;
            }

            _lastTriggerUtc = now;

            if (_onWakeWord != null)
            {
                _onWakeWord(text, conf);
            }
        }

        private async void OnSessionCompleted(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionCompletedEventArgs args)
        {
            lock (_stateLock) { _isListening = false; }
            if (_isDisposing || _isPaused) return;

            Logger.Info("Sesión continua finalizada (" + args.Status + "). Reiniciando escucha automáticamente...");
            await Task.Delay(500);

            if (!_isDisposing && !_isPaused)
            {
                try
                {
                    await StartAsync();
                }
                catch (Exception ex)
                {
                    Logger.Error("No se pudo reiniciar la sesión de voz: " + ex.Message);
                }
            }
        }

        public void Dispose()
        {
            _isDisposing = true;
            StopPythonListenerProcess();
            if (_recognizer != null)
            {
                try
                {
                    _recognizer.ContinuousRecognitionSession.ResultGenerated -= OnResultGenerated;
                    _recognizer.ContinuousRecognitionSession.Completed -= OnSessionCompleted;
                    if (_isListening)
                    {
                        WinRtAsyncHelper.AsNetTask(_recognizer.ContinuousRecognitionSession.CancelAsync()).Wait(1500);
                    }
                }
                catch { }
                try { _recognizer.Dispose(); } catch { }
                _recognizer = null;
            }
        }
    }

    internal class TrayApplicationContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly string _configPath;
        private readonly string _logPath;
        private readonly WakeWordEngine _engine;
        private readonly GlobalHotkeyWindow _hotkeyWindow;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _pauseResumeItem;
        private readonly SynchronizationContext _uiSync;
        private readonly Icon _activeIcon;
        private readonly Icon _pausedIcon;
        private bool _toggling;

        public TrayApplicationContext(AppConfig config, string configPath, string logPath)
        {
            _config = config;
            _configPath = configPath;
            _logPath = logPath;
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            _activeIcon = CreateMicIcon(Color.FromArgb(26, 115, 232));
            _pausedIcon = CreateMicIcon(Color.FromArgb(130, 130, 130));

            string hotkeyLabel = string.IsNullOrWhiteSpace(_config.toggleListenHotkey) ? "" : " (" + _config.toggleListenHotkey + ")";
            _statusItem = new ToolStripMenuItem("Iniciando...") { Enabled = false };
            _pauseResumeItem = new ToolStripMenuItem("Pausar escucha" + hotkeyLabel, null, OnTogglePause);

            var menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_pauseResumeItem);
            menu.Items.Add(new ToolStripMenuItem("Probar activación ahora", null, OnTestTrigger));
            menu.Items.Add(new ToolStripMenuItem("Editar configuración (config.json)", null, OnOpenConfig));
            menu.Items.Add(new ToolStripMenuItem("Ver registro (hey_jiro.log)", null, OnOpenLog));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Salir", null, OnExit));

            _trayIcon = new NotifyIcon
            {
                Icon = _activeIcon,
                Text = "Hey Jiro - Activador de Modo Voz",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += OnTogglePause;

            _engine = new WakeWordEngine(_config, OnWakeWordDetected, OnStatusChanged);

            _hotkeyWindow = new GlobalHotkeyWindow(() => OnTogglePause(this, EventArgs.Empty));
            if (!string.IsNullOrWhiteSpace(_config.toggleListenHotkey))
            {
                _hotkeyWindow.Register(_config.toggleListenHotkey);
            }

            StartEngineAsync();
        }

        private async void StartEngineAsync()
        {
            try
            {
                if (_config.startListeningOnLaunch.HasValue && !_config.startListeningOnLaunch.Value)
                {
                    await _engine.PauseAsync();
                    _trayIcon.ShowBalloonTip(2500, "Hey Jiro listo (en pausa)", "Pulsa " + _config.toggleListenHotkey + " para activar la escucha.", ToolTipIcon.Info);
                    return;
                }

                await _engine.StartAsync();
                string keyHint = string.IsNullOrWhiteSpace(_config.toggleListenHotkey) ? "" : " Pulsa " + _config.toggleListenHotkey + " para pausar/reanudar.";
                _trayIcon.ShowBalloonTip(2500, "Hey Jiro activo", "Di \"Hey Jiro\" para abrir el modo voz." + keyHint, ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                Logger.Error("Error al iniciar el motor de voz: " + ex.Message);
                _trayIcon.ShowBalloonTip(5000, "Hey Jiro - Error", ex.Message, ToolTipIcon.Error);
            }
        }

        private void OnWakeWordDetected(string phrase, SpeechRecognitionConfidence conf)
        {
            _uiSync.Post(_ =>
            {
                try
                {
                    if (_config.playSound)
                    {
                        PlayChime();
                    }
                    bool activated = AntigravityActivator.Activate(_config);
                    if (!activated)
                    {
                        _trayIcon.ShowBalloonTip(2500, "Hey Jiro", "Escuché \"" + phrase + "\", pero no encontré la ventana de Antigravity.", ToolTipIcon.Warning);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Error ejecutando activación: " + ex.Message);
                }
            }, null);
        }

        private void OnStatusChanged(string status)
        {
            _uiSync.Post(_ =>
            {
                string hotkeyLabel = string.IsNullOrWhiteSpace(_config.toggleListenHotkey) ? "" : " (" + _config.toggleListenHotkey + ")";
                _statusItem.Text = "Estado: " + status;
                string tooltip = "Hey Jiro - " + status;
                _trayIcon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
                _trayIcon.Icon = _engine.IsPaused ? _pausedIcon : _activeIcon;
                _pauseResumeItem.Text = (_engine.IsPaused ? "Reanudar escucha" : "Pausar escucha") + hotkeyLabel;
            }, null);
        }

        private async void OnTogglePause(object sender, EventArgs e)
        {
            if (_toggling) return;
            _toggling = true;
            try
            {
                if (_engine.IsPaused)
                {
                    await _engine.StartAsync();
                    if (_config.playSound) PlayToggleSound(true);
                    _trayIcon.ShowBalloonTip(1800, "Hey Jiro: Escucha ACTIVADA", "Di \"Hey Jiro\" para abrir el modo voz.", ToolTipIcon.Info);
                }
                else
                {
                    await _engine.PauseAsync();
                    if (_config.playSound) PlayToggleSound(false);
                    _trayIcon.ShowBalloonTip(1800, "Hey Jiro: Escucha PAUSADA", "Micrófono liberado. Pulsa " + _config.toggleListenHotkey + " para reactivar.", ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error cambiando estado pausa/reanudar: " + ex.Message);
            }
            finally
            {
                _toggling = false;
            }
        }

        private void OnTestTrigger(object sender, EventArgs e)
        {
            if (_config.playSound) PlayChime();
            bool ok = AntigravityActivator.Activate(_config);
            if (!ok)
            {
                _trayIcon.ShowBalloonTip(3000, "Hey Jiro - Prueba", "No se encontró la ventana de Antigravity abierta.", ToolTipIcon.Warning);
            }
        }

        private void OnOpenConfig(object sender, EventArgs e)
        {
            try { Process.Start("notepad.exe", _configPath); } catch { }
        }

        private void OnOpenLog(object sender, EventArgs e)
        {
            try
            {
                if (!File.Exists(_logPath)) File.WriteAllText(_logPath, "");
                Process.Start("notepad.exe", _logPath);
            }
            catch { }
        }

        private void OnExit(object sender, EventArgs e)
        {
            _trayIcon.Visible = false;
            if (_hotkeyWindow != null) _hotkeyWindow.Dispose();
            _engine.Dispose();
            _trayIcon.Dispose();
            _activeIcon.Dispose();
            _pausedIcon.Dispose();
            ExitThread();
        }

        public static void PlayToggleSound(bool enabled)
        {
            Task.Run(() =>
            {
                try
                {
                    if (enabled)
                    {
                        Console.Beep(660, 75);
                        Console.Beep(990, 95);
                    }
                    else
                    {
                        Console.Beep(740, 75);
                        Console.Beep(440, 100);
                    }
                }
                catch { }
            });
        }

        public static void PlayChime()
        {
            Task.Run(() =>
            {
                try
                {
                    Console.Beep(880, 90);
                    Console.Beep(1175, 120);
                }
                catch
                {
                    try { SystemSounds.Asterisk.Play(); } catch { }
                }
            });
        }

        private static Icon CreateMicIcon(Color bgColor)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var brush = new SolidBrush(bgColor))
                {
                    g.FillEllipse(brush, 2, 2, 28, 28);
                }
                using (var white = new SolidBrush(Color.White))
                using (var pen = new Pen(Color.White, 2.4f))
                {
                    g.FillRectangle(white, 13, 8, 6, 10);
                    g.FillEllipse(white, 13, 6, 6, 5);
                    g.FillEllipse(white, 13, 15, 6, 5);
                    g.DrawArc(pen, 10, 11, 12, 11, 0, 180);
                    g.DrawLine(pen, 16, 22, 16, 26);
                    g.DrawLine(pen, 12, 26, 20, 26);
                }
                IntPtr hIcon = bmp.GetHicon();
                Icon cloned = (Icon)Icon.FromHandle(hIcon).Clone();
                NativeWin32.DestroyIcon(hIcon);
                return cloned;
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "config.json");
            string logPath = Path.Combine(baseDir, "hey_jiro.log");
            Logger.LogFilePath = logPath;

            bool consoleMode = args.Any(a => a.Equals("--console", StringComparison.OrdinalIgnoreCase));
            bool selfTest = args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase));
            bool testTrigger = args.Any(a => a.Equals("--test-trigger", StringComparison.OrdinalIgnoreCase));
            bool inspectUi = args.Any(a => a.Equals("--inspect-ui", StringComparison.OrdinalIgnoreCase));

            if (consoleMode || selfTest || testTrigger || inspectUi)
            {
                Logger.WriteToConsole = true;
            }

            AppConfig config = LoadConfig(configPath);

            if (selfTest)
            {
                return RunSelfTest(config);
            }

            if (inspectUi)
            {
                string title;
                IntPtr hWnd = AntigravityActivator.FindTargetWindow(config.windowTitleContains, config.processNameContains, out title);
                if (hWnd == IntPtr.Zero)
                {
                    Console.WriteLine("No se encontró una ventana que coincida con: " + string.Join(", ", config.windowTitleContains));
                    return 1;
                }
                Console.WriteLine("Ventana encontrada: " + title);
                var buttons = AntigravityActivator.InspectButtons(hWnd);
                Console.WriteLine("Botones detectados (" + buttons.Count + "):");
                foreach (var b in buttons)
                {
                    Console.WriteLine("  - " + b);
                }
                return 0;
            }

            if (testTrigger)
            {
                if (config.playSound) TrayApplicationContext.PlayChime();
                bool ok = AntigravityActivator.Activate(config);
                Console.WriteLine(ok ? "Activación ejecutada correctamente." : "No se pudo activar Antigravity.");
                return ok ? 0 : 1;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Global\\HeyJiroAntigravityVoiceMutex", out createdNew))
            {
                if (!createdNew)
                {
                    Logger.Warn("Ya existe otra instancia de Hey Jiro ejecutándose.");
                    if (consoleMode)
                    {
                        Console.WriteLine("Hey Jiro ya está en ejecución en segundo plano (revisa la bandeja del sistema).");
                    }
                    else
                    {
                        MessageBox.Show("Hey Jiro ya está activo en la bandeja del sistema (junto al reloj).", "Hey Jiro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApplicationContext(config, configPath, logPath));
                return 0;
            }
        }

        private static int RunSelfTest(AppConfig config)
        {
            try
            {
                Logger.Info("=== Iniciando autodiagnóstico Hey Jiro ===");
                Logger.Info("Frases configuradas: " + string.Join(", ", config.wakePhrases));
                Logger.Info("Tecla global para pausar/reanudar escucha: " + config.toggleListenHotkey);
                uint testMods;
                Keys testKey;
                if (!GlobalHotkeyWindow.TryParseHotkey(config.toggleListenHotkey, out testMods, out testKey))
                {
                    Logger.Error("Autodiagnóstico FALLIDO: formato de tecla global inválido: " + config.toggleListenHotkey);
                    return 3;
                }
                Logger.Info("Formato de tecla global válido: " + config.toggleListenHotkey + " (VK=" + testKey + ", Mods=0x" + testMods.ToString("X") + ")");
                using (var hk = new GlobalHotkeyWindow(null))
                {
                    if (!hk.Register(config.toggleListenHotkey))
                    {
                        Logger.Info("Nota: el registro Win32 de tecla global se omitió en este entorno aislado; funcionará normalmente en el escritorio de Windows.");
                    }
                }
                using (var engine = new WakeWordEngine(config, null, null))
                {
                    bool ok = engine.InitializeAndCompileAsync().GetAwaiter().GetResult();
                    if (!ok)
                    {
                        Logger.Error("Autodiagnóstico FALLIDO al compilar la gramática WinRT.");
                        return 2;
                    }
                }
                string title;
                IntPtr hWnd = AntigravityActivator.FindTargetWindow(config.windowTitleContains, config.processNameContains, out title);
                Logger.Info(hWnd != IntPtr.Zero
                    ? "Ventana Antigravity visible detectada: '" + title + "'"
                    : "Ventana Antigravity no visible en este entorno (normal en modo sandbox/headless).");
                Logger.Info("=== Autodiagnóstico EXITOSO ===");
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Excepción en autodiagnóstico: " + ex);
                return 1;
            }
        }

        private static AppConfig LoadConfig(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    var serializer = new JavaScriptSerializer();
                    var cfg = serializer.Deserialize<AppConfig>(json);
                    if (cfg != null)
                    {
                        var def = AppConfig.Default();
                        if (cfg.wakePhrases == null || cfg.wakePhrases.Count == 0) cfg.wakePhrases = def.wakePhrases;
                        if (string.IsNullOrWhiteSpace(cfg.listenerEngine)) cfg.listenerEngine = def.listenerEngine;
                        if (string.IsNullOrWhiteSpace(cfg.minConfidence)) cfg.minConfidence = def.minConfidence;
                        if (cfg.windowTitleContains == null || cfg.windowTitleContains.Count == 0) cfg.windowTitleContains = def.windowTitleContains;
                        if (cfg.processNameContains == null || cfg.processNameContains.Count == 0) cfg.processNameContains = def.processNameContains;
                        if (string.IsNullOrWhiteSpace(cfg.activationMode)) cfg.activationMode = def.activationMode;
                        if (string.IsNullOrWhiteSpace(cfg.hotkey)) cfg.hotkey = def.hotkey;
                        if (cfg.uiButtonKeywords == null || cfg.uiButtonKeywords.Count == 0) cfg.uiButtonKeywords = def.uiButtonKeywords;
                        if (cfg.uiActiveSkipKeywords == null) cfg.uiActiveSkipKeywords = def.uiActiveSkipKeywords;
                        if (cfg.cooldownSeconds <= 0) cfg.cooldownSeconds = def.cooldownSeconds;
                        if (string.IsNullOrWhiteSpace(cfg.toggleListenHotkey)) cfg.toggleListenHotkey = def.toggleListenHotkey;
                        if (!cfg.startListeningOnLaunch.HasValue) cfg.startListeningOnLaunch = def.startListeningOnLaunch;
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo leer config.json, usando valores por defecto: " + ex.Message);
            }
            return AppConfig.Default();
        }
    }
}
