// SimpleHitmanLauncher.cs
//
// Single-file system tray launcher for HITMAN 3 + Peacock.
// Replaces: SimpleHitmanLauncher.bat, HideLauncher.vbs, HideIsGameRunning.vbs, IsGameRunning.bat
//
// Build (uses the .NET Framework C# compiler built into Windows, no extra tools needed):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /optimize+
//       /out:"Simple Hitman Launcher\SimpleHitmanLauncher.exe"
//       /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll
//       "Simple Hitman Launcher\SimpleHitmanLauncher.cs"
//
// Behaviour:
//   - Tray icon (SimpleHitmanLauncher.ico next to the exe; falls back to the game's Launcher.exe icon),
//     right-click menu: Launch / Open Config.ini / Exit.
//   - If Config.ini is missing, a commented template is generated next to the exe and opened
//     in Notepad; the tray stays alive so the player can save the file and then Launch.
//   - Before launching, Launcher.exe / PeacockPatcher.exe / nodedist\node.exe are verified
//     with File.Exists() and the exact missing file + offending config value is reported in
//     a MessageBox (errors never rely on tray balloons alone, which Focus Assist can swallow).
//   - Launch starts the game, PeacockPatcher.exe and the Peacock server (node.exe chunk0.js).
//   - When HidePeacockPatcher=true, the PeacockPatcher.exe window is force-hidden at the
//     Win32 level (EnumWindows + ShowWindow(SW_HIDE)); process startup window styles alone
//     do not suppress GUI windows the patcher creates itself. The hider thread stops when
//     the session ends (manual Exit or auto-shutdown).
//   - "Game running" detection matches the game's Launcher.exe by full path (MainModule.FileName
//     under GameDirectory), so an unrelated game's launcher named Launcher.exe cannot cause
//     false "already running" / blocked auto-shutdown.
//   - When AutomaticallyShutDown=true, a background thread checks every 10 seconds for
//     HITMAN3.exe and the game's own Launcher.exe; only when BOTH are gone does it stop the
//     Peacock processes and close the launcher itself (tray icon removed cleanly).
//   - Exit asks whether to also close the Peacock Patcher/Server started by this launcher,
//     then removes the tray icon immediately (no ghost icon) before Application.Exit().

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();

        bool createdNew;
        using (new Mutex(true, "SimpleHitmanLauncher.SingleInstance", out createdNew))
        {
            if (!createdNew)
            {
                MessageBox.Show("Simple Hitman Launcher is already running.",
                    "Simple Hitman Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Hidden message-pump form: keeps WinForms alive without any visible window.
            Form pump = new Form();
            pump.ShowInTaskbar = false;
            pump.FormBorderStyle = FormBorderStyle.None;
            pump.WindowState = FormWindowState.Minimized;
            pump.StartPosition = FormStartPosition.Manual;
            pump.Location = new Point(-32000, -32000);

            using (new TrayApplicationContext(pump))
            {
                Application.Run(pump);
            }
        }
    }
}

internal static class NativeMethods
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int ExtractIconEx(string szFileName, int nIconIndex,
        IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

    internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    internal static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr hWnd);
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private const string ConfigFileName = "Config.ini";
    private const string AppTitle = "Simple Hitman Launcher";

    private readonly Form pumpForm;
    private readonly NotifyIcon trayIcon;
    private readonly ContextMenuStrip menu;
    private Dictionary<string, string> config;   // re-read on demand if the file was missing at startup
    private readonly List<int> peacockPids = new List<int>();
    private volatile bool sessionEnded;
    private volatile bool autoShutdown;           // true only when the monitor itself stopped everything
    private string gameDirectory = "";           // set in Launch(); used for process identity checks

    public TrayApplicationContext(Form pumpForm)
    {
        this.pumpForm = pumpForm;

        string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName);
        config = LoadConfig(configPath);

        menu = new ContextMenuStrip();

        ToolStripMenuItem launchItem = new ToolStripMenuItem("Launch");
        launchItem.Click += delegate { Launch(); };

        ToolStripMenuItem configItem = new ToolStripMenuItem("Open Config.ini");
        configItem.Click += delegate { OpenConfigFile(); };

        ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += delegate { CleanupAndExit(true); };

        menu.Items.Add(launchItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(configItem);
        menu.Items.Add(exitItem);

        trayIcon = new NotifyIcon();
        trayIcon.Icon = LoadTrayIcon();
        trayIcon.Text = AppTitle;
        trayIcon.ContextMenuStrip = menu;
        trayIcon.Visible = true;
        trayIcon.DoubleClick += delegate { Launch(); };

        if (config == null)
        {
            HandleMissingConfig(configPath);
        }
        else
        {
            // Same behaviour as double-clicking the old shortcut: start everything.
            Launch();
        }
    }

    // ---- config ----

    private void HandleMissingConfig(string configPath)
    {
        if (!File.Exists(configPath))
        {
            try
            {
                GenerateConfigTemplate(configPath);

                try
                {
                    ProcessStartInfo notepadPsi = new ProcessStartInfo();
                    notepadPsi.FileName = "notepad.exe";
                    notepadPsi.Arguments = "\"" + configPath + "\"";
                    notepadPsi.UseShellExecute = true;
                    Process.Start(notepadPsi);
                }
                catch (Exception)
                {
                    // Notepad could not be opened - the MessageBox below still explains what to do.
                }

                ShowError("Config.ini was not found.\r\n\r\n" +
                    "A template has been created and opened in Notepad:\r\n" + configPath +
                    "\r\n\r\nPlease fill in your directory paths, save the file, " +
                    "then use the tray menu \"Launch\" (or double-click the tray icon).");
            }
            catch (Exception ex)
            {
                ShowError("Config.ini was not found and could not be created automatically.\r\n\r\n" +
                    ex.Message + "\r\n\r\nPlease create it manually at:\r\n" + configPath);
            }
        }
        else
        {
            ShowError("Config.ini exists but could not be read.\r\n\r\n" +
                "Please check that the file is not locked and that you have permission to read it:\r\n" +
                configPath);
        }
    }

    private static void GenerateConfigTemplate(string path)
    {
        string[] lines = new string[]
        {
            "; ============================================",
            ";  Simple Hitman Launcher - configuration file",
            "; ============================================",
            ";",
            "; Fill in the paths below, save this file, then use the tray menu",
            "; \"Launch\" (or double-click the tray icon) to start everything.",
            ";",
            "; Note: do not wrap paths in quotation marks - they will break the launcher.",
            "",
            "[Directory]",
            "; Full path to your HITMAN 3 installation folder",
            "; (the folder that contains Launcher.exe and HITMAN3.exe).",
            "GameDirectory=D:\\SteamLibrary\\steamapps\\common\\HITMAN 3",
            "",
            "; Full path to your Peacock folder",
            "; (the folder that contains PeacockPatcher.exe and the nodedist subfolder).",
            "PeacockDirectory=D:\\SteamLibrary\\steamapps\\common\\HITMAN 3\\Peacock",
            "",
            "[Config]",
            "; true  = when HITMAN3.exe and the game's own Launcher.exe have both exited,",
            ";         the Peacock Patcher/Server are stopped and this launcher closes itself.",
            "; false = Peacock keeps running; close it via Task Manager.",
            "AutomaticallyShutDown=true",
            "",
            "; true  = the PeacockPatcher.exe window is force-hidden while it runs.",
            "HidePeacockPatcher=true",
        };
        File.WriteAllLines(path, lines);
    }

    private static Dictionary<string, string> LoadConfig(string path)
    {
        try
        {
            Dictionary<string, string> result =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith(";")) continue;
                if (line.StartsWith("[")) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim().Trim('"');
                result[key] = value;
            }

            return result;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string GetConfig(string key)
    {
        string value;
        if (config != null && config.TryGetValue(key, out value)) return value;
        return null;
    }

    // ---- tray icon ----

    private Icon LoadTrayIcon()
    {
        // Preferred: SimpleHitmanLauncher.ico sitting next to the exe.
        try
        {
            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SimpleHitmanLauncher.ico");
            if (File.Exists(icoPath))
            {
                return new Icon(icoPath);
            }
        }
        catch (Exception)
        {
        }

        // Fallback: the game's own Launcher.exe icon.
        try
        {
            string gameDir = GetConfig("GameDirectory");
            if (!string.IsNullOrEmpty(gameDir))
            {
                string launcherExe = Path.Combine(gameDir, "Launcher.exe");
                if (File.Exists(launcherExe))
                {
                    IntPtr[] large = new IntPtr[1];
                    int count = NativeMethods.ExtractIconEx(launcherExe, 0, large, null, 1);
                    if (count > 0 && large[0] != IntPtr.Zero)
                    {
                        return Icon.FromHandle(large[0]);
                    }
                }
            }
        }
        catch (Exception)
        {
        }

        return SystemIcons.Application;
    }

    // ---- launch ----

    private void Launch()
    {
        if (config == null)
        {
            // The file may have been created/edited since startup (e.g. via Notepad):
            // try a fresh read before giving up.
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName);
            config = LoadConfig(configPath);
            if (config == null)
            {
                HandleMissingConfig(configPath);
                return;
            }
        }

        string gameDir = GetConfig("GameDirectory");
        string peacockDir = GetConfig("PeacockDirectory");
        if (string.IsNullOrEmpty(gameDir) || string.IsNullOrEmpty(peacockDir))
        {
            ShowError("Config.ini is missing GameDirectory or PeacockDirectory.\r\n\r\n" +
                "Please open Config.ini (tray menu \"Open Config.ini\") and set both paths.");
            return;
        }

        string missingFiles = CheckRequiredFiles(gameDir, peacockDir);
        if (missingFiles != null)
        {
            ShowError(missingFiles);
            return;
        }

        string autoShutdownCfg = GetConfig("AutomaticallyShutDown");
        bool shutDown = autoShutdownCfg != null &&
            autoShutdownCfg.Trim().ToLowerInvariant() == "true";

        string hidePatcherCfg = GetConfig("HidePeacockPatcher");
        bool hidePatcher = hidePatcherCfg != null &&
            hidePatcherCfg.Trim().ToLowerInvariant() == "true";

        gameDirectory = gameDir;

        if (IsGameRunning())
        {
            ShowWarning("HITMAN 3 is already running.\r\n\r\n" +
                "Close it first, or exit this launcher via the tray menu.");
            return;
        }

        try
        {
            // 1) The game itself (its own window, same as the old batch file).
            ProcessStartInfo gamePsi = new ProcessStartInfo();
            gamePsi.FileName = Path.Combine(gameDir, "Launcher.exe");
            gamePsi.WorkingDirectory = gameDir;
            Process.Start(gamePsi);

            // 2) Peacock Patcher - window force-hidden when HidePeacockPatcher=true.
            ProcessStartInfo patcherPsi = new ProcessStartInfo();
            patcherPsi.FileName = Path.Combine(peacockDir, "PeacockPatcher.exe");
            patcherPsi.WorkingDirectory = peacockDir;
            if (hidePatcher)
            {
                patcherPsi.UseShellExecute = false;
                patcherPsi.CreateNoWindow = true;
                patcherPsi.WindowStyle = ProcessWindowStyle.Hidden;
            }
            Process patcher = Process.Start(patcherPsi);
            if (hidePatcher) StartWindowHider(patcher);
            Track(patcher);

            // 3) Peacock server - node.exe started directly, so no console window at all.
            ProcessStartInfo nodePsi = HiddenStartInfo(
                Path.Combine(peacockDir, "nodedist", "node.exe"), peacockDir);
            nodePsi.Arguments = "chunk0.js";
            nodePsi.EnvironmentVariables["LOG_LEVEL_CONSOLE"] = "info";
            nodePsi.EnvironmentVariables["LOG_CATEGORY_DISABLED"] = "";
            nodePsi.EnvironmentVariables["LOG_MAX_FILES"] = "14d";
            Process node = Process.Start(nodePsi);
            Track(node);

            ShowBalloon("Launching HITMAN 3...", ToolTipIcon.Info);

            if (shutDown)
            {
                Thread monitor = new Thread(new ThreadStart(MonitorLoop));
                monitor.IsBackground = true;
                monitor.Start();
            }
        }
        catch (Exception ex)
        {
            ShowError("Launch failed: " + ex.Message);
        }
    }

    // Returns null when everything is present, otherwise a ready-to-show error message
    // listing each missing file and the config value that controls its folder.
    private static string CheckRequiredFiles(string gameDir, string peacockDir)
    {
        List<string> missing = new List<string>();

        string gameLauncher = Path.Combine(gameDir, "Launcher.exe");
        if (!File.Exists(gameLauncher))
        {
            missing.Add("Launcher.exe is missing from your HITMAN 3 folder.\r\n" +
                "    -> Check \"GameDirectory\" in Config.ini (currently: " + gameDir + ")");
        }

        string patcher = Path.Combine(peacockDir, "PeacockPatcher.exe");
        if (!File.Exists(patcher))
        {
            missing.Add("PeacockPatcher.exe is missing from your Peacock folder.\r\n" +
                "    -> Check \"PeacockDirectory\" in Config.ini (currently: " + peacockDir + ")");
        }

        string node = Path.Combine(peacockDir, "nodedist", "node.exe");
        if (!File.Exists(node))
        {
            missing.Add("nodedist\\node.exe is missing from your Peacock folder.\r\n" +
                "    -> Check \"PeacockDirectory\" in Config.ini (currently: " + peacockDir + ")");
        }

        if (missing.Count == 0) return null;

        return "Required files were not found:\r\n\r\n" +
            "  " + string.Join("\r\n\r\n  ", missing.ToArray()) +
            "\r\n\r\nPlease check the paths in Config.ini and try again.";
    }

    private static ProcessStartInfo HiddenStartInfo(string fileName, string workingDir)
    {
        ProcessStartInfo psi = new ProcessStartInfo();
        psi.FileName = fileName;
        psi.WorkingDirectory = workingDir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        return psi;
    }

    // ---- hiding the PeacockPatcher window (Win32 level) ----

    private const int SW_HIDE = 0;

    private static void HideWindowsOfProcess(int pid)
    {
        try
        {
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint windowPid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out windowPid);
                if (windowPid == (uint)pid && NativeMethods.IsWindowVisible(hWnd))
                {
                    NativeMethods.ShowWindow(hWnd, SW_HIDE);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception)
        {
        }
    }

    private void StartWindowHider(Process process)
    {
        if (process == null) return;

        Thread hider = new Thread(new ThreadStart(delegate
        {
            int pid = process.Id;
            int sweeps = 0;
            // Stops when the patcher exits, when the session ends (Exit / auto-shutdown),
            // or when this process goes away (background thread).
            while (!sessionEnded)
            {
                try
                {
                    if (process.HasExited) break;
                }
                catch (Exception)
                {
                    break;
                }

                HideWindowsOfProcess(pid);
                // Fast sweeps right after launch to minimise the window flash,
                // then a slower background sweep for windows that appear later.
                Thread.Sleep(sweeps < 30 ? 100 : 400);
                sweeps++;
            }
        }));
        hider.IsBackground = true;
        hider.Start();
    }

    // ---- process checks ----

    private void Track(Process process)
    {
        if (process != null)
        {
            lock (peacockPids)
            {
                peacockPids.Add(process.Id);
            }
        }
    }

    private static bool AnyProcess(string name)
    {
        try
        {
            return Process.GetProcessesByName(name).Length > 0;
        }
        catch (Exception)
        {
            // On a transient error, assume it is running: never clean up by mistake.
            return true;
        }
    }

    // Processes named "name" whose executable actually lives under "directory".
    // Many unrelated games ship a "Launcher.exe"; matching by full path avoids
    // mistaking them for the HITMAN 3 launcher.
    private static bool AnyProcessFromDirectory(string name, string directory)
    {
        try
        {
            foreach (Process proc in Process.GetProcessesByName(name))
            {
                using (proc)
                {
                    try
                    {
                        if (IsUnderDirectory(proc.MainModule.FileName, directory))
                            return true;
                    }
                    catch (Exception)
                    {
                        // Cannot inspect this process (access denied, etc.):
                        // an unverifiable match is not proof, so do not count it.
                    }
                }
            }
        }
        catch (Exception)
        {
            // On a transient error, assume it is running: never clean up by mistake.
            return true;
        }
        return false;
    }

    private static bool IsUnderDirectory(string filePath, string directory)
    {
        if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(directory))
            return false;
        try
        {
            string fullFile = Path.GetFullPath(filePath);
            string fullDir = Path.GetFullPath(directory);
            if (!fullDir.EndsWith("\\")) fullDir += "\\";
            return fullFile.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool IsGameRunning()
    {
        return AnyProcess("HITMAN3") || AnyProcessFromDirectory("Launcher", gameDirectory);
    }

    // ---- monitoring ----

    private void MonitorLoop()
    {
        // Same initial delay as the old batch file.
        Thread.Sleep(10000);

        while (!sessionEnded)
        {
            bool gameRunning = AnyProcess("HITMAN3");
            bool launcherRunning = AnyProcessFromDirectory("Launcher", gameDirectory);

            if (!gameRunning && !launcherRunning)
            {
                autoShutdown = true;
                sessionEnded = true;
                break;
            }

            Thread.Sleep(10000);
        }

        if (autoShutdown)
        {
            KillTrackedProcesses();
            ShowBalloon("HITMAN 3 closed - Peacock Patcher and Server stopped.", ToolTipIcon.Info);

            // Let the balloon render before the process goes away.
            Thread.Sleep(3000);

            // Clean shutdown on the UI thread so the tray icon is removed properly.
            try
            {
                if (pumpForm.IsHandleCreated)
                    pumpForm.BeginInvoke(new Action(delegate { CleanupAndExit(false); }));
                else
                    Environment.Exit(0);
            }
            catch (Exception)
            {
                Environment.Exit(0);
            }
        }
        // else: the user exited manually - CleanupAndExit() already handled everything.
    }

    private void KillTrackedProcesses()
    {
        lock (peacockPids)
        {
            foreach (int pid in peacockPids)
            {
                try
                {
                    Process process = Process.GetProcessById(pid);
                    process.Kill();
                }
                catch (Exception)
                {
                    // Already gone - nothing to do.
                }
            }

            peacockPids.Clear();
        }
    }

    // ---- exit ----

    private void CleanupAndExit(bool askAboutPeacock)
    {
        sessionEnded = true;   // stops the window-hider threads and the monitor loop

        bool killPeacock = true;
        if (askAboutPeacock)
        {
            DialogResult answer = MessageBox.Show(
                "Exit Simple Hitman Launcher?\r\n\r\n" +
                "Also close the Peacock Patcher and Peacock Server that this launcher started?\r\n\r\n" +
                "Yes = stop them now (frees the Peacock port).\r\n" +
                "No  = leave them running.",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            killPeacock = (answer == DialogResult.Yes);
        }

        if (killPeacock)
        {
            KillTrackedProcesses();
        }

        // Remove the tray icon immediately (no ghost icon until hover).
        try { trayIcon.Visible = false; } catch (Exception) { }
        try { trayIcon.Dispose(); } catch (Exception) { }

        Application.Exit();
    }

    // ---- misc ----

    private void OpenConfigFile()
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName);
            if (!File.Exists(path))
            {
                GenerateConfigTemplate(path);
            }
            Process.Start(path);
        }
        catch (Exception ex)
        {
            ShowError("Could not open Config.ini: " + ex.Message);
        }
    }

    private void ShowBalloon(string text, ToolTipIcon icon)
    {
        try
        {
            trayIcon.ShowBalloonTip(3000, AppTitle, text, icon);
        }
        catch (Exception)
        {
        }
    }

    private static void ShowError(string text)
    {
        MessageBox.Show(text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static void ShowWarning(string text)
    {
        MessageBox.Show(text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}