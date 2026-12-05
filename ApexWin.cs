// ============================================================================
//  ApexWin Optimizer & Launcher  -  suite portátil todo-en-uno para Windows
//  Un solo archivo, C# 5 (compatible con csc.exe de .NET Framework 4.x)
//  Compilar con Compilar_ApexWin.bat
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("ApexWin Optimizer & Launcher")]
[assembly: AssemblyProduct("ApexWin")]
[assembly: AssemblyVersion("1.6.0.0")]

namespace ApexWin
{
    // ========================================================================
    //  P/Invoke
    // ========================================================================
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength; public uint dwMemoryLoad;
            public ulong ullTotalPhys; public ulong ullAvailPhys;
            public ulong ullTotalPageFile; public ulong ullAvailPageFile;
            public ulong ullTotalVirtual; public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct TOKEN_PRIVILEGES { public int Count; public long Luid; public int Attr; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        public static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("ntdll.dll")]
        public static extern int NtSetSystemInformation(int infoClass, IntPtr info, int length);
        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool LookupPrivilegeValue(string system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, int len, IntPtr prev, IntPtr ret);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    }

    // ========================================================================
    //  Utilidades generales
    // ========================================================================
    static class U
    {
        public static string Fmt(long bytes)
        {
            if (bytes < 0) return "n/d";
            if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("0.00") + " GB";
            return (bytes / 1048576.0).ToString("0.0") + " MB";
        }

        public static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static string Run(string file, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            StringBuilder sb = new StringBuilder();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        exitCode = -2;
                    }
                    else
                    {
                        p.WaitForExit();
                        exitCode = p.ExitCode;
                    }
                }
            }
            catch (Exception ex) { lock (sb) sb.AppendLine(ex.Message); }
            lock (sb) return sb.ToString();
        }

        public static bool RunOk(string file, string args, int timeoutMs)
        {
            int ec;
            Run(file, args, timeoutMs, out ec);
            return ec == 0;
        }

        public static string RegStr(string subKey, string name)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(subKey))
                {
                    if (k == null) return "";
                    object o = k.GetValue(name);
                    return o == null ? "" : Convert.ToString(o);
                }
            }
            catch { return ""; }
        }

        public static bool HklmKeyExists(string subKey)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(subKey))
                    return k != null;
            }
            catch { return false; }
        }
    }

    // ========================================================================
    //  Auto-Updater desde GitHub Releases (HTTPS + verificación SHA256)
    // ========================================================================
    class UpdateInfo
    {
        public string LatestTag = "";
        public string DownloadUrl = "";
        public string Sha256Url = "";
        public bool HasUpdate;
    }

    static class Updater
    {
        public const string CurrentVersion = "1.6.0";
        const string ApiUrl = "https://api.github.com/repos/doncufa/ApexWin-Optimizer/releases/latest";

        public static bool IsAllowedUrl(string url)
        {
            Uri uri;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "github.com" || host == "objects.githubusercontent.com";
        }

        static string ComputeSha256(string filePath)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static UpdateInfo Check()
        {
            UpdateInfo info = new UpdateInfo();
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiUrl);
                req.UserAgent = "ApexWin-Updater";
                req.Timeout = 7000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    Match mUrl = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.exe)\"", RegexOptions.IgnoreCase);
                    Match mSha = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.sha256)\"", RegexOptions.IgnoreCase);
                    if (mTag.Success && mUrl.Success)
                    {
                        string tag = mTag.Groups[1].Value.Trim();
                        string dlUrl = mUrl.Groups[1].Value.Trim();
                        string shaUrl = mSha.Success ? mSha.Groups[1].Value.Trim() : "";
                        if (!IsAllowedUrl(dlUrl)) return info;
                        if (shaUrl.Length > 0 && !IsAllowedUrl(shaUrl)) shaUrl = "";

                        info.LatestTag = tag;
                        info.DownloadUrl = dlUrl;
                        info.Sha256Url = shaUrl;
                        string cleanRemote = tag.TrimStart('v', 'V');
                        Version vRemote, vLocal;
                        if (Version.TryParse(cleanRemote, out vRemote) && Version.TryParse(CurrentVersion, out vLocal))
                            info.HasUpdate = (vRemote > vLocal);
                    }
                }
            }
            catch { }
            return info;
        }

        public static void DownloadAndRestart(string downloadUrl, string sha256Url)
        {
            if (!IsAllowedUrl(downloadUrl))
                throw new Exception("URL de descarga no permitida. Solo se aceptan enlaces HTTPS de GitHub.");
            if (!IsAllowedUrl(sha256Url))
                throw new Exception("El release no incluye un archivo .sha256 válido en GitHub. Actualización abortada por seguridad.");

            Directory.CreateDirectory(Journal.Dir);
            string tempExe = Path.Combine(Journal.Dir, "ApexWin_update.exe");
            if (File.Exists(tempExe)) File.Delete(tempExe);

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string expectedHash;
            using (WebClient wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "ApexWin-Updater");
                string shaText = wc.DownloadString(sha256Url);
                Match mh = Regex.Match(shaText ?? "", "\\b([0-9a-fA-F]{64})\\b");
                if (!mh.Success)
                    throw new Exception("No se encontró un hash SHA256 válido en el archivo .sha256 del release.");
                expectedHash = mh.Groups[1].Value.ToLowerInvariant();
                wc.DownloadFile(downloadUrl, tempExe);
            }

            if (!File.Exists(tempExe) || new FileInfo(tempExe).Length < 30000)
            {
                try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
                throw new Exception("El archivo descargado está incompleto o corrupto.");
            }

            string actualHash = ComputeSha256(tempExe);
            if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(tempExe); } catch { }
                throw new Exception("Verificación SHA256 fallida: el archivo descargado no coincide con el hash del release. Actualización abortada.");
            }

            string currentExe = Application.ExecutablePath;
            string batFile = Path.Combine(Journal.Dir, "apply_update.cmd");
            int pid = Process.GetCurrentProcess().Id;

            string[] script = {
                "@echo off",
                "timeout /t 1 /nobreak >nul",
                "taskkill /F /PID " + pid + " >nul 2>&1",
                "timeout /t 1 /nobreak >nul",
                "copy /Y \"" + tempExe + "\" \"" + currentExe + "\" >nul",
                "del /F /Q \"" + tempExe + "\" >nul 2>&1",
                "start \"\" \"" + currentExe + "\"",
                "del /F /Q \"%~f0\" >nul 2>&1"
            };
            File.WriteAllLines(batFile, script, Encoding.Default);

            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + batFile + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            Process.Start(psi);
            Environment.Exit(0);
        }
    }

    // ========================================================================
    //  Diario de cambios (para "Revertir Cambios") y registro de Windows
    // ========================================================================
    static class Journal
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ApexWin");
        static readonly object Lk = new object();
        public static string PathFile { get { return Path.Combine(Dir, "revert.journal"); } }

        public static void Append(string line)
        {
            lock (Lk)
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(PathFile, line + Environment.NewLine, Encoding.UTF8);
            }
        }

        public static bool Exists()
        {
            try { return File.Exists(PathFile) && new FileInfo(PathFile).Length > 0; } catch { return false; }
        }
    }

    static class RegTool
    {
        static RegistryKey Base(string hive)
        {
            return RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        }

        static string Encode(object o, RegistryValueKind kind)
        {
            if (kind == RegistryValueKind.DWord) return Convert.ToInt32(o).ToString(CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.QWord) return Convert.ToInt64(o).ToString(CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.Binary) return Convert.ToBase64String((byte[])o);
            if (kind == RegistryValueKind.MultiString)
            {
                string[] arr = o as string[] ?? new string[0];
                return Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\0", arr)));
            }
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Convert.ToString(o)));
        }

        static object Decode(string s, RegistryValueKind kind)
        {
            if (kind == RegistryValueKind.DWord) return int.Parse(s, CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.QWord) return long.Parse(s, CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.Binary) return Convert.FromBase64String(s);
            if (kind == RegistryValueKind.MultiString)
            {
                string joined = Encoding.UTF8.GetString(Convert.FromBase64String(s));
                return joined.Length == 0 ? new string[0] : joined.Split('\0');
            }
            return Encoding.UTF8.GetString(Convert.FromBase64String(s));
        }

        public static void Set(string hive, string sub, string name, object value, RegistryValueKind kind)
        {
            using (RegistryKey b = Base(hive))
            {
                string enc = "";
                bool existed = false;
                RegistryValueKind oldKind = RegistryValueKind.DWord;
                using (RegistryKey k = b.OpenSubKey(sub, false))
                {
                    if (k != null)
                    {
                        object o = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (o != null)
                        {
                            existed = true;
                            oldKind = k.GetValueKind(name);
                            enc = Encode(o, oldKind);
                        }
                    }
                }
                Journal.Append(string.Join("\t", new string[] { "V", hive, sub, name, oldKind.ToString(), existed ? "1" : "0", enc }));
                using (RegistryKey k = b.CreateSubKey(sub))
                    k.SetValue(name, value, kind);
            }
        }

        public static void Dword(string hive, string sub, string name, int v) { Set(hive, sub, name, v, RegistryValueKind.DWord); }
        public static void Str(string hive, string sub, string name, string v) { Set(hive, sub, name, v, RegistryValueKind.String); }

        public static int ReadDword(string hive, string sub, string name, int def)
        {
            try
            {
                using (RegistryKey b = Base(hive))
                using (RegistryKey k = b.OpenSubKey(sub))
                {
                    if (k == null) return def;
                    object o = k.GetValue(name);
                    return o == null ? def : Convert.ToInt32(o);
                }
            }
            catch { return def; }
        }

        public static string ReadStr(string hive, string sub, string name, string def)
        {
            try
            {
                using (RegistryKey b = Base(hive))
                using (RegistryKey k = b.OpenSubKey(sub))
                {
                    if (k == null) return def;
                    object o = k.GetValue(name);
                    return o == null ? def : Convert.ToString(o);
                }
            }
            catch { return def; }
        }

        public static void Restore(string hive, string sub, string name, string kindStr, bool existed, string enc)
        {
            using (RegistryKey b = Base(hive))
            {
                if (!existed)
                {
                    using (RegistryKey k = b.OpenSubKey(sub, true))
                    {
                        if (k != null) k.DeleteValue(name, false);
                    }
                }
                else
                {
                    RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kindStr);
                    using (RegistryKey k = b.CreateSubKey(sub))
                        k.SetValue(name, Decode(enc, kind), kind);
                }
            }
        }
    }

    // ========================================================================
    //  Servicios y tareas programadas
    // ========================================================================
    static class Svc
    {
        static readonly string[] ProtectedNames = {
            "windefend", "wdnissvc", "wdfilter", "wdboot", "sense", "securityhealthservice", "wscsvc",
            "tpm", "tbs", "vgc", "vgk", "mpssvc", "bfe", "eventlog", "rpcss", "dcomlaunch", "rpceptmapper",
            "lsm", "samss", "trustedinstaller", "wuauserv", "bits", "cryptsvc", "gamingservices",
            "gamingservicesnet", "winmgmt", "profsvc", "schedule", "power", "plugplay", "audiosrv",
            "audioendpointbuilder", "dhcp", "dnscache", "nsi", "netlogon", "lanmanserver", "lanmanworkstation"
        };

        public static bool IsProtected(string name)
        {
            string n = name.ToLowerInvariant();
            foreach (string p in ProtectedNames) if (n == p) return true;
            return n.StartsWith("faceit") || n.StartsWith("easyanticheat") || n.StartsWith("beservice") ||
                   n.StartsWith("vanguard") || n.StartsWith("tpm") || n.StartsWith("vg") || n.StartsWith("windefend") ||
                   n.StartsWith("sgrmbroker");
        }

        public static string GetStart(string name)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name))
                {
                    if (k == null) return null;
                    object s = k.GetValue("Start");
                    if (s == null) return null;
                    int st = Convert.ToInt32(s);
                    if (st == 2)
                    {
                        object d = k.GetValue("DelayedAutostart");
                        if (d != null && Convert.ToInt32(d) == 1) return "delayed-auto";
                        return "auto";
                    }
                    if (st == 3) return "demand";
                    if (st == 4) return "disabled";
                    return "other";
                }
            }
            catch { return null; }
        }

        public static bool SetStart(string name, string mode)
        {
            return U.RunOk("sc.exe", "config \"" + name + "\" start= " + mode, 15000);
        }

        public static void Apply(string name, string mode, Action<string> log)
        {
            string old = GetStart(name);
            if (old == null) return;
            if (IsProtected(name)) { log("   (protegido, no se toca) " + name); return; }
            if (old == "other" || old == mode) return;
            if (mode == "demand" && old != "auto" && old != "delayed-auto") return;
            Journal.Append("S\t" + name + "\t" + old);
            if (SetStart(name, mode)) log("   servicio " + name + ": " + old + " -> " + mode);
            else log("   no se pudo cambiar " + name);
        }
    }

    static class Tasks
    {
        public static void Disable(string taskPath, Action<string> log)
        {
            int ec;
            string xml = U.Run("schtasks.exe", "/Query /TN \"" + taskPath + "\" /XML", 15000, out ec);
            if (ec != 0) return;
            bool wasEnabled = xml.IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) < 0;
            if (!wasEnabled) return;
            Journal.Append("T\t" + taskPath + "\t1");
            if (U.RunOk("schtasks.exe", "/Change /TN \"" + taskPath + "\" /Disable", 15000))
                log("   tarea desactivada: " + taskPath);
        }
    }

    // ========================================================================
    //  Detección de hardware y tipo de Windows
    // ========================================================================
    class HardwareInfo
    {
        public string Cpu = "Detectando...";
        public string Gpu = "Detectando...";
        public string Os = "Windows";
        public string ModName = "";
        public double RamGb;
        public bool Notebook, HasNvidia, HasAmd, Ready;
        public bool Modded { get { return ModName.Length > 0; } }

        public string Summary()
        {
            if (!Ready) return "Detectando hardware...";
            string eq = Notebook ? "Notebook" : "Escritorio";
            string sys = Modded ? Os + "  (MODIFICADO: " + ModName + ")" : Os + "  (estándar)";
            return "CPU: " + Cpu + "   |   GPU: " + Gpu + "   |   RAM: " + RamGb.ToString("0.#") + " GB   |   Equipo: " + eq + "   |   Sistema: " + sys;
        }
    }

    class AuditItem
    {
        public string Title;
        public string Status;
        public string Detail;
        public bool IsWarning;
    }

    static class Hw
    {
        public static HardwareInfo Detect()
        {
            HardwareInfo h = new HardwareInfo();

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
                    foreach (ManagementObject o in s.Get())
                    {
                        h.Cpu = Regex.Replace(Convert.ToString(o["Name"]).Trim(), "\\s+", " ");
                        break;
                    }
            }
            catch { h.Cpu = "Desconocido"; }

            try
            {
                List<string> gpus = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = Convert.ToString(o["Name"]).Trim();
                        string l = n.ToLowerInvariant();
                        if (l.Contains("microsoft basic") || l.Contains("remote") || l.Contains("virtual") || l.Contains("parsec")) continue;
                        gpus.Add(n);
                        if (l.Contains("nvidia") || l.Contains("geforce") || l.Contains("quadro")) h.HasNvidia = true;
                        if (l.Contains("amd") || l.Contains("radeon")) h.HasAmd = true;
                    }
                h.Gpu = gpus.Count > 0 ? string.Join(" + ", gpus.ToArray()) : "Desconocida";
            }
            catch { h.Gpu = "Desconocida"; }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                    foreach (ManagementObject o in s.Get())
                    {
                        h.RamGb = Math.Round(Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0, 1);
                        break;
                    }
            }
            catch { }

            h.Notebook = DetectNotebook();

            string prod = U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string ver = U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            int build;
            int.TryParse(U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild"), out build);
            if (prod.Length == 0) prod = "Windows";
            if (build >= 22000 && prod.Contains("Windows 10")) prod = prod.Replace("Windows 10", "Windows 11");
            h.Os = prod + (ver.Length > 0 ? " " + ver : "") + (build > 0 ? " (build " + build + ")" : "");

            h.ModName = DetectMod();
            h.Ready = true;
            return h;
        }

        public static List<AuditItem> RunHardwareAudit(HardwareInfo hw)
        {
            List<AuditItem> list = new List<AuditItem>();

            // 1. Auditoría de RAM (Velocidad XMP/DOCP y Cantidad de Módulos / Dual Channel)
            try
            {
                int stickCount = 0;
                uint minClock = 99999;
                List<string> sticksDesc = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Capacity, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        stickCount++;
                        ulong cap = Convert.ToUInt64(o["Capacity"]);
                        uint spd = 0;
                        try { spd = Convert.ToUInt32(o["ConfiguredClockSpeed"]); } catch { }
                        if (spd == 0) { try { spd = Convert.ToUInt32(o["Speed"]); } catch { } }
                        if (spd > 0 && spd < minClock) minClock = spd;
                        double gb = Math.Round(cap / 1073741824.0, 1);
                        sticksDesc.Add(gb + " GB @ " + spd + " MHz");
                    }
                }

                AuditItem ramCh = new AuditItem();
                ramCh.Title = "Configuración de Canales de Memoria RAM";
                if (stickCount == 1)
                {
                    ramCh.IsWarning = true;
                    ramCh.Status = "⚠ SINGLE CHANNEL (1 solo módulo detectado)";
                    ramCh.Detail = "Tienes instalado 1 único módulo (" + sticksDesc[0] + "). El modo Single Channel reduce hasta un 20-30% los 1% Lows en juegos competitivos como CS2 o Valorant. Si agregas otro módulo idéntico activarás Dual Channel.";
                }
                else
                {
                    ramCh.IsWarning = false;
                    ramCh.Status = "✔ MULTI-MÓDULO (" + stickCount + " módulos detectados)";
                    ramCh.Detail = "Módulos instalados: " + string.Join(" + ", sticksDesc.ToArray()) + ". Asegúrate de que estén colocados en los slots A2 y B2 (slots 2 y 4 desde el CPU) para aprovechar Dual Channel.";
                }
                list.Add(ramCh);

                AuditItem ramSpd = new AuditItem();
                ramSpd.Title = "Velocidad de Reloj de RAM (Perfil XMP / DOCP)";
                if (minClock == 2133 || minClock == 2400 || minClock == 2666)
                {
                    ramSpd.IsWarning = true;
                    ramSpd.Status = "⚠ POSIBLE XMP / DOCP DESACTIVADO (" + minClock + " MHz)";
                    ramSpd.Detail = "Tus memorias están corriendo a " + minClock + " MHz (frecuencia base JEDEC). Si tus memorias son de 3000/3200/3600 MHz, entra a la BIOS y activa el perfil XMP / D.O.C.P. (y fija el FCLK a la mitad en procesadores Ryzen).";
                }
                else
                {
                    ramSpd.IsWarning = false;
                    ramSpd.Status = "✔ FRECUENCIA ACTIVA (" + (minClock < 99999 ? minClock + " MHz" : "OK") + ")";
                    ramSpd.Detail = "Las memorias están operando por encima de la velocidad base JEDEC. En procesadores Ryzen 3000/5000 verifica que el FCLK (Infinity Fabric) esté a la mitad exacta (" + (minClock / 2) + " MHz).";
                }
                list.Add(ramSpd);
            }
            catch { }

            // 2. Auditoría de Tasa de Refresco del Monitor (Hz)
            try
            {
                Native.DEVMODE dm = new Native.DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
                int hz = 60;
                int w = 0, h = 0;
                if (Native.EnumDisplaySettings(null, -1, ref dm))
                {
                    hz = dm.dmDisplayFrequency;
                    w = dm.dmPelsWidth;
                    h = dm.dmPelsHeight;
                }
                AuditItem mon = new AuditItem();
                mon.Title = "Tasa de Refresco del Monitor Principal (" + w + "x" + h + ")";
                if (hz <= 60)
                {
                    mon.IsWarning = true;
                    mon.Status = "⚠ MONITOR CONFIGURADO A " + hz + " Hz";
                    mon.Detail = "Windows está enviando señal a " + hz + " Hz. Si tu monitor es de 120Hz, 144Hz, 165Hz o 180Hz+, estás viendo solo 60 cuadros reales por segundo. Ve a Configuración > Pantalla > Pantalla avanzada y sube los Hz al máximo.";
                }
                else
                {
                    mon.IsWarning = false;
                    mon.Status = "✔ ALTA TASA DE REFRESCO ACTIVA (" + hz + " Hz)";
                    mon.Detail = "El escritorio y los juegos en modo ventana sin bordes están aprovechando los " + hz + " Hz reales de tu pantalla.";
                }
                list.Add(mon);
            }
            catch { }

            // 3. Auditoría de Plan de Energía Activo
            try
            {
                int ec;
                string plan = U.Run("powercfg.exe", "/getactivescheme", 6000, out ec).Trim();
                AuditItem pwr = new AuditItem();
                pwr.Title = "Plan de Energía de Windows";
                bool isSaver = plan.IndexOf("a1841308-3541-4fab-bc81-f71556f20b4a", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               plan.IndexOf("Economizador", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               plan.IndexOf("Power saver", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isSaver)
                {
                    pwr.IsWarning = true;
                    pwr.Status = "⚠ PLAN ECONOMIZADOR ACTIVO (Limita el CPU)";
                    pwr.Detail = "El plan Economizador recorta la frecuencia máxima del procesador y destruye los FPS. Cámbialo a Equilibrado (en Ryzen) o Alto Rendimiento.";
                }
                else
                {
                    pwr.IsWarning = false;
                    pwr.Status = "✔ PLAN DE ENERGÍA ADECUADO";
                    pwr.Detail = plan.Length > 0 ? plan : "Plan de energía correcto detectado.";
                }
                list.Add(pwr);
            }
            catch { }

            // 4. Auditoría de Virtualización / VBS (Memory Integrity)
            try
            {
                int hvci = RegTool.ReadDword("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
                AuditItem vbs = new AuditItem();
                vbs.Title = "Aislamiento de Núcleo / Integridad de Memoria (HVCI)";
                if (hvci == 1)
                {
                    vbs.IsWarning = true;
                    vbs.Status = "⚠ INTEGRIDAD DE MEMORIA (HVCI) ACTIVADA";
                    vbs.Detail = "La virtualización de seguridad de Windows (HVCI) está activa y puede restar rendimiento en juegos CPU-dependientes. Atención: desactivarla reduce protección del kernel y algunos anticheats pueden requerirla.";
                }
                else
                {
                    vbs.IsWarning = false;
                    vbs.Status = "✔ SIN PENALIZACIÓN POR HVCI";
                    vbs.Detail = "La integridad de memoria basada en hipervisor no está frenando las llamadas al kernel.";
                }
                list.Add(vbs);
            }
            catch { }

            return list;
        }

        static bool DetectNotebook()
        {
            int[] laptop = { 8, 9, 10, 11, 14, 30, 31, 32 };
            int[] desktop = { 3, 4, 5, 6, 7, 13, 15, 16, 17, 23, 24, 35, 36 };
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                    foreach (ManagementObject o in s.Get())
                    {
                        ushort[] ct = o["ChassisTypes"] as ushort[];
                        if (ct == null) continue;
                        foreach (ushort c in ct)
                        {
                            if (Array.IndexOf(laptop, (int)c) >= 0) return true;
                            if (Array.IndexOf(desktop, (int)c) >= 0) return false;
                        }
                    }
            }
            catch { }
            try { return SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.Unknown; }
            catch { return false; }
        }

        static string DetectMod()
        {
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string pf = Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files";

            string oem = (U.RegStr(@"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "Manufacturer") + " " +
                          U.RegStr(@"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "SupportURL") + " " +
                          U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOrganization") + " " +
                          U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOwner") + " " +
                          U.RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName")).ToLowerInvariant();

            if (Directory.Exists(Path.Combine(win, "AtlasModules")) || Directory.Exists(Path.Combine(win, "AtlasDesktop")) ||
                U.HklmKeyExists(@"SOFTWARE\AtlasOS") || oem.Contains("atlas"))
                return "AtlasOS";

            if (Directory.Exists(Path.Combine(win, "ReviOS")) || Directory.Exists(Path.Combine(pf, "Revision Tool")) ||
                U.HklmKeyExists(@"SOFTWARE\Revision") || U.HklmKeyExists(@"SOFTWARE\ReviOS") || oem.Contains("revios") || oem.Contains("revision"))
                return "ReviOS";

            if (Directory.Exists(Path.Combine(win, "WinterOS")) || U.HklmKeyExists(@"SOFTWARE\WinterOS") || oem.Contains("winteros"))
                return "WinterOS";

            if (Svc.GetStart("WinDefend") == null && Svc.GetStart("DiagTrack") == null)
                return "ISO recortada (posible)";

            return "";
        }
    }

    // ========================================================================
    //  Memoria / Standby List
    // ========================================================================
    static class Mem
    {
        public static void Get(out long total, out long avail, out long standby, out long free)
        {
            Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            total = 0; avail = 0; standby = -1; free = -1;
            if (Native.GlobalMemoryStatusEx(ref m)) { total = (long)m.ullTotalPhys; avail = (long)m.ullAvailPhys; }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT FreeAndZeroPageListBytes, StandbyCacheNormalPriorityBytes, StandbyCacheReserveBytes, StandbyCacheCoreBytes FROM Win32_PerfRawData_PerfOS_Memory"))
                    foreach (ManagementObject o in s.Get())
                    {
                        free = Convert.ToInt64(o["FreeAndZeroPageListBytes"]);
                        standby = Convert.ToInt64(o["StandbyCacheNormalPriorityBytes"]) +
                                  Convert.ToInt64(o["StandbyCacheReserveBytes"]) +
                                  Convert.ToInt64(o["StandbyCacheCoreBytes"]);
                        break;
                    }
            }
            catch { }
        }

        public static string Describe()
        {
            long t, a, s, f;
            Get(out t, out a, out s, out f);
            return "RAM libre: " + U.Fmt(f) + "  |  Standby: " + U.Fmt(s) + "  |  Disponible total: " + U.Fmt(a);
        }

        static bool EnablePrivilege(string name)
        {
            IntPtr tok;
            if (!Native.OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28, out tok)) return false;
            try
            {
                Native.TOKEN_PRIVILEGES tp = new Native.TOKEN_PRIVILEGES();
                tp.Count = 1;
                tp.Attr = 2;
                if (!Native.LookupPrivilegeValue(null, name, out tp.Luid)) return false;
                bool ok = Native.AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                return ok && Marshal.GetLastWin32Error() == 0;
            }
            finally { Native.CloseHandle(tok); }
        }

        public static bool PurgeStandby()
        {
            if (!EnablePrivilege("SeProfileSingleProcessPrivilege")) return false;
            IntPtr p = Marshal.AllocHGlobal(4);
            try
            {
                Marshal.WriteInt32(p, 4);
                return Native.NtSetSystemInformation(80, p, 4) == 0;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(p); }
        }
    }

    // ========================================================================
    //  Procesos
    // ========================================================================
    static class Procs
    {
        static readonly string[] Critical = {
            "explorer", "winlogon", "csrss", "wininit", "services", "lsass", "svchost", "smss", "system", "idle",
            "dwm", "apexwin", "conhost", "fontdrvhost", "sihost", "taskhostw", "ctfmon", "runtimebroker",
            "searchhost", "startmenuexperiencehost", "shellexperiencehost", "audiodg", "registry", "memory compression"
        };

        public static bool IsCritical(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.EndsWith(".exe")) n = n.Substring(0, n.Length - 4);
            return Array.IndexOf(Critical, n) >= 0;
        }

        public static bool MatchName(string procName, string pattern)
        {
            if (pattern.EndsWith("*"))
                return procName.StartsWith(pattern.TrimEnd('*'), StringComparison.OrdinalIgnoreCase);
            return procName.Equals(pattern, StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchProc(Process p, string procName, string pattern)
        {
            int at = pattern.IndexOf('@');
            if (at < 0) return MatchName(procName, pattern);
            string namePat = pattern.Substring(0, at);
            string pathSub = pattern.Substring(at + 1);
            if (!MatchName(procName, namePat)) return false;
            string exe = ExePath(p);
            return !string.IsNullOrEmpty(exe) && exe.IndexOf(pathSub, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static List<Process> Find(IEnumerable<string> patterns, IEnumerable<string> exclude)
        {
            List<Process> res = new List<Process>();
            int me = Process.GetCurrentProcess().Id;
            List<string> pats = new List<string>(patterns);
            List<string> excl = exclude == null ? new List<string>() : new List<string>(exclude);
            foreach (Process p in Process.GetProcesses())
            {
                bool keepProc = false;
                try
                {
                    if (p.Id == me) continue;
                    string n = p.ProcessName;
                    if (IsCritical(n)) continue;
                    bool hit = false, ex = false;
                    foreach (string pt in pats) if (MatchProc(p, n, pt)) { hit = true; break; }
                    if (!hit) continue;
                    foreach (string pt in excl) if (MatchProc(p, n, pt)) { ex = true; break; }
                    if (ex) continue;
                    res.Add(p);
                    keepProc = true;
                }
                catch { }
                finally
                {
                    if (!keepProc) { try { p.Dispose(); } catch { } }
                }
            }
            return res;
        }

        public static string ExePath(Process p)
        {
            try { return p.MainModule.FileName; } catch { return null; }
        }

        public static int CloseAll(List<Process> list, int graceMs)
        {
            foreach (Process p in list) { try { if (!p.HasExited) p.CloseMainWindow(); } catch { } }
            DateTime end = DateTime.Now.AddMilliseconds(graceMs);
            while (DateTime.Now < end)
            {
                bool any = false;
                foreach (Process p in list) { try { if (!p.HasExited) { any = true; break; } } catch { } }
                if (!any) break;
                Thread.Sleep(100);
            }
            foreach (Process p in list) { try { if (!p.HasExited) p.Kill(); } catch { } finally { try { p.Dispose(); } catch { } } }
            return list.Count;
        }

        public static void LaunchUnelevated(string target, string args)
        {
            try
            {
                string t = target;
                if (target.IndexOf("://", StringComparison.Ordinal) < 0 && File.Exists(target))
                {
                    Directory.CreateDirectory(Journal.Dir);
                    string safe = Path.GetFileNameWithoutExtension(target);
                    if (string.IsNullOrEmpty(safe)) safe = "app";
                    foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
                    string lnk = Path.Combine(Journal.Dir, "launch_" + safe + ".lnk");
                    Shortcuts.Create(lnk, target, args ?? "", Path.GetDirectoryName(target), target);
                    t = lnk;
                }
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + t + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                try
                {
                    // Fallback sin elevar: delegar directamente a explorer.exe (nunca lanzar el juego como Administrador)
                    if (!U.IsAdmin())
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(target, args ?? "");
                        if (target.IndexOf("://", StringComparison.Ordinal) < 0 && File.Exists(target))
                            psi.WorkingDirectory = Path.GetDirectoryName(target);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                    else
                    {
                        ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + target + "\"");
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                }
                catch { }
            }
        }
    }

    static class Shortcuts
    {
        public static void Create(string lnkPath, string target, string args, string workDir, string icon)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = null;
            try
            {
                lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { args ?? "" });
                if (!string.IsNullOrEmpty(workDir))
                    lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                if (!string.IsNullOrEmpty(icon))
                    lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { icon + ",0" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            finally
            {
                if (lnk != null) Marshal.ReleaseComObject(lnk);
                Marshal.ReleaseComObject(sh);
            }
        }
    }

    // ========================================================================
    //  Limpieza de archivos
    // ========================================================================
    static class Cleaner
    {
        public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static readonly string ProgData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static readonly string Win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
        public static string TempDir { get { return Path.GetTempPath().TrimEnd('\\'); } }

        static readonly string[] ProtectedContains = { "cookie", "session", "local storage", "indexeddb", "userdata", "autoexec", "login", "preferences", "local state" };
        static readonly string[] ProtectedExact = { "cfg", "network", "config" };

        static bool IsProtectedName(string name)
        {
            string n = name.ToLowerInvariant();
            foreach (string p in ProtectedContains) if (n.Contains(p)) return true;
            foreach (string p in ProtectedExact) if (n == p) return true;
            return false;
        }

        static bool SafeRoot(string path)
        {
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                if (full.Length < 12) return false;
                string l = full.ToLowerInvariant();
                if (l.EndsWith("\\userdata") || l.Contains("\\userdata\\")) return false;
                if (l.EndsWith("\\windows") || l.EndsWith("\\system32")) return false;
                return true;
            }
            catch { return false; }
        }

        public static long DeleteFile(string file)
        {
            try
            {
                FileInfo fi = new FileInfo(file);
                if (!fi.Exists) return 0;
                long len = fi.Length;
                if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes = FileAttributes.Normal;
                fi.Delete();
                return len;
            }
            catch { return 0; }
        }

        public static long CleanDir(string path, int olderThanDays, string pattern, bool recurse, bool protect)
        {
            long freed = 0;
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path) || !SafeRoot(path)) return 0;
            DateTime limit = DateTime.Now.AddDays(-olderThanDays);

            string[] files;
            try { files = Directory.GetFiles(path, pattern); } catch { files = new string[0]; }
            foreach (string f in files)
            {
                try
                {
                    if (protect && IsProtectedName(Path.GetFileName(f))) continue;
                    FileInfo fi = new FileInfo(f);
                    if (olderThanDays > 0 && fi.LastWriteTime > limit) continue;
                    long len = fi.Length;
                    if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    freed += len;
                }
                catch { }
            }

            if (recurse)
            {
                string[] dirs;
                try { dirs = Directory.GetDirectories(path); } catch { return freed; }
                foreach (string d in dirs)
                {
                    try
                    {
                        if (protect && IsProtectedName(Path.GetFileName(d))) continue;
                        DirectoryInfo di = new DirectoryInfo(d);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        freed += CleanDir(d, olderThanDays, pattern, true, protect);
                        if (pattern == "*" && olderThanDays == 0)
                        {
                            try { Directory.Delete(d, false); } catch { }
                        }
                    }
                    catch { }
                }
            }
            return freed;
        }
    }

    // ========================================================================
    //  Configuración y lista blanca (100 aplicaciones integradas)
    // ========================================================================
    class ProcEntry
    {
        public string Key;
        public string[] Patterns;
        public bool Keep;
        public bool Custom;
        public string Owner;

        public ProcEntry(string key, string[] patterns, bool keep, string owner)
        {
            Key = key; Patterns = patterns; Keep = keep; Owner = owner ?? "";
        }
        public override string ToString() { return Custom ? Key + "   (personalizado)" : Key; }
    }

    static class Config
    {
        static string CfgPath { get { return Path.Combine(Journal.Dir, "config.ini"); } }

        public static List<ProcEntry> Defaults()
        {
            List<ProcEntry> l = new List<ProcEntry>();

            // --- 1-5: CONSERVADAS POR DEFECTO (Tildadas en Lista Blanca) ---
            l.Add(new ProcEntry("Discord", new string[] { "Discord" }, true, ""));
            l.Add(new ProcEntry("AMD Radeon Software", new string[] { "RadeonSoftware", "AMDRSServ", "cncmd" }, true, ""));
            l.Add(new ProcEntry("NVIDIA Container / App", new string[] { "nvcontainer", "NVIDIA App", "NVIDIA Overlay" }, true, ""));
            l.Add(new ProcEntry("Equalizer APO / Peace", new string[] { "EqualizerAPO", "Peace" }, true, ""));
            l.Add(new ProcEntry("Process Lasso", new string[] { "ProcessLasso", "Governor" }, true, ""));

            // --- 6-15: NAVEGADORES WEB (10) ---
            l.Add(new ProcEntry("Google Chrome", new string[] { "chrome" }, false, ""));
            l.Add(new ProcEntry("Microsoft Edge", new string[] { "msedge" }, false, ""));
            l.Add(new ProcEntry("Brave", new string[] { "brave" }, false, ""));
            l.Add(new ProcEntry("Opera / Opera GX", new string[] { "opera", "opera_crashreporter" }, false, ""));
            l.Add(new ProcEntry("Mozilla Firefox", new string[] { "firefox" }, false, ""));
            l.Add(new ProcEntry("Vivaldi", new string[] { "vivaldi" }, false, ""));
            l.Add(new ProcEntry("Tor Browser", new string[] { "tor" }, false, ""));
            l.Add(new ProcEntry("DuckDuckGo Browser", new string[] { "DuckDuckGo" }, false, ""));
            l.Add(new ProcEntry("Arc Browser", new string[] { "Arc" }, false, ""));
            l.Add(new ProcEntry("LibreWolf / Waterfox", new string[] { "librewolf", "waterfox" }, false, ""));

            // --- 16-35: LAUNCHERS, TIENDAS Y PLATAFORMAS DE JUEGOS (20) ---
            l.Add(new ProcEntry("Epic Games Launcher", new string[] { "EpicGamesLauncher", "EpicWebHelper" }, false, "Epic"));
            l.Add(new ProcEntry("Riot Client", new string[] { "RiotClientServices", "RiotClientUx", "RiotClientUxRender", "RiotClientCrashHandler" }, false, "Riot"));
            l.Add(new ProcEntry("Battle.net", new string[] { "Battle.net", "Agent@Battle.net" }, false, "Battle.net"));
            l.Add(new ProcEntry("EA app / Origin", new string[] { "EADesktop", "EALauncher", "Origin", "EABackgroundService" }, false, "EA"));
            l.Add(new ProcEntry("Ubisoft Connect", new string[] { "UbisoftConnect", "upc", "UplayWebCore", "UbisoftGameLauncher" }, false, "Ubisoft"));
            l.Add(new ProcEntry("Rockstar Games Launcher", new string[] { "LauncherPatcher", "SocialClubHelper", "RockstarService" }, false, ""));
            l.Add(new ProcEntry("GOG Galaxy", new string[] { "GalaxyClient", "GalaxyClientService" }, false, "GOG"));
            l.Add(new ProcEntry("Amazon Games", new string[] { "Amazon Games", "AmazonGamesServices" }, false, ""));
            l.Add(new ProcEntry("Roblox Player / Studio", new string[] { "RobloxPlayerBeta", "RobloxStudioBeta" }, false, ""));
            l.Add(new ProcEntry("CurseForge", new string[] { "CurseForge" }, false, ""));
            l.Add(new ProcEntry("Modrinth App", new string[] { "Modrinth App" }, false, ""));
            l.Add(new ProcEntry("Minecraft Launcher", new string[] { "MinecraftLauncher" }, false, ""));
            l.Add(new ProcEntry("TLauncher / SKlauncher", new string[] { "TLauncher", "SKlauncher" }, false, ""));
            l.Add(new ProcEntry("Lunar Client / Badlion", new string[] { "Lunar Client", "Badlion Client" }, false, ""));
            l.Add(new ProcEntry("Itch.io App", new string[] { "itch" }, false, ""));
            l.Add(new ProcEntry("Playnite", new string[] { "Playnite.DesktopApp", "Playnite.FullscreenApp" }, false, ""));
            l.Add(new ProcEntry("WeMod / Cheat Engine", new string[] { "WeMod", "cheatengine*" }, false, ""));
            l.Add(new ProcEntry("BlueStacks / LDPlayer", new string[] { "HD-Player", "dnplayer" }, false, ""));
            l.Add(new ProcEntry("FACEIT Client", new string[] { "FACEIT" }, false, ""));
            l.Add(new ProcEntry("GamersClub / ESEA", new string[] { "GamersClub*", "ESEA*" }, false, ""));

            // --- 36-50: COMUNICACIÓN, MÚSICA Y REDES SOCIALES (15) ---
            l.Add(new ProcEntry("Spotify", new string[] { "Spotify" }, false, ""));
            l.Add(new ProcEntry("WhatsApp Desktop", new string[] { "WhatsApp" }, false, ""));
            l.Add(new ProcEntry("Telegram Desktop", new string[] { "Telegram" }, false, ""));
            l.Add(new ProcEntry("TeamSpeak 3 / 5", new string[] { "ts3client_win64", "ts5client" }, false, ""));
            l.Add(new ProcEntry("Zoom", new string[] { "Zoom" }, false, ""));
            l.Add(new ProcEntry("Microsoft Teams", new string[] { "ms-teams", "Teams" }, false, ""));
            l.Add(new ProcEntry("Slack", new string[] { "slack" }, false, ""));
            l.Add(new ProcEntry("Skype", new string[] { "Skype" }, false, ""));
            l.Add(new ProcEntry("Guilded", new string[] { "Guilded" }, false, ""));
            l.Add(new ProcEntry("Apple Music / iTunes", new string[] { "AppleMusic", "iTunes" }, false, ""));
            l.Add(new ProcEntry("Tidal / Deezer", new string[] { "TIDAL", "Deezer" }, false, ""));
            l.Add(new ProcEntry("YouTube Music Desktop", new string[] { "YouTube Music" }, false, ""));
            l.Add(new ProcEntry("VLC Media Player", new string[] { "vlc" }, false, ""));
            l.Add(new ProcEntry("MPC-HC / PotPlayer", new string[] { "mpc-hc64", "PotPlayerMini64" }, false, ""));
            l.Add(new ProcEntry("TikTok / Instagram Desktop", new string[] { "TikTok", "Instagram" }, false, ""));

            // --- 51-62: CLIPS, GRABACIÓN, STREAMING Y OVERLAYS (12) ---
            l.Add(new ProcEntry("Overwolf", new string[] { "Overwolf*" }, false, ""));
            l.Add(new ProcEntry("Medal.tv (Clips)", new string[] { "Medal", "MedalEncoder" }, false, ""));
            l.Add(new ProcEntry("Outplayed", new string[] { "Outplayed*" }, false, ""));
            l.Add(new ProcEntry("Insights.gg", new string[] { "Insights*" }, false, ""));
            l.Add(new ProcEntry("OBS Studio", new string[] { "obs64", "obs32" }, false, ""));
            l.Add(new ProcEntry("Streamlabs Desktop", new string[] { "Streamlabs OBS" }, false, ""));
            l.Add(new ProcEntry("SteelSeries GG / Sonar / Moments", new string[] { "SteelSeriesGG", "SteelSeriesSonar", "SteelSeriesMoments" }, false, ""));
            l.Add(new ProcEntry("Twitch Studio", new string[] { "TwitchStudio" }, false, ""));
            l.Add(new ProcEntry("Action! / Bandicam / Fraps", new string[] { "Action_x64", "Action_x86", "bdcam", "fraps" }, false, ""));
            l.Add(new ProcEntry("Elgato Stream Deck / 4K Capture", new string[] { "StreamDeck", "4KCaptureUtility" }, false, ""));
            l.Add(new ProcEntry("Voicemeeter", new string[] { "voicemeeter*" }, false, ""));
            l.Add(new ProcEntry("Nvidia Broadcast / RTX Voice", new string[] { "NVIDIA Broadcast", "NVIDIA RTX Voice" }, false, ""));

            // --- 63-80: PERIFÉRICOS, RGB Y MONITOREO DE HARDWARE (18) ---
            l.Add(new ProcEntry("Logitech G HUB", new string[] { "lghub*" }, false, ""));
            l.Add(new ProcEntry("Logitech Options+", new string[] { "logioptionsplus*" }, false, ""));
            l.Add(new ProcEntry("ASUS Armoury Crate", new string[] { "ArmouryCrate*", "AcPowerNotification" }, false, ""));
            l.Add(new ProcEntry("ASUS GPU Tweak III", new string[] { "GPUTweakIII" }, false, ""));
            l.Add(new ProcEntry("Razer Synapse / Cortex", new string[] { "RazerSynapse*", "Razer Synapse*", "RazerCentral*", "Razer Central*", "RazerCortex*" }, false, ""));
            l.Add(new ProcEntry("Corsair iCUE", new string[] { "iCUE*", "Corsair*" }, false, ""));
            l.Add(new ProcEntry("HyperX NGENUITY", new string[] { "NGENUITY*" }, false, ""));
            l.Add(new ProcEntry("MSI Center / Dragon Center", new string[] { "MSI.CentralServer*", "DCv2*" }, false, ""));
            l.Add(new ProcEntry("MSI Afterburner / RivaTuner", new string[] { "MSIAfterburner", "RTSS", "EncoderServer" }, false, ""));
            l.Add(new ProcEntry("NZXT CAM", new string[] { "NZXT CAM*" }, false, ""));
            l.Add(new ProcEntry("Gigabyte Control Center / RGB Fusion", new string[] { "GCC", "RGBFusion" }, false, ""));
            l.Add(new ProcEntry("ASRock Polychrome RGB", new string[] { "AsrPolychromeRGB" }, false, ""));
            l.Add(new ProcEntry("OpenRGB / SignalRGB", new string[] { "OpenRGB", "SignalRgb" }, false, ""));
            l.Add(new ProcEntry("Cooler Master MasterPlus", new string[] { "MasterPlus*" }, false, ""));
            l.Add(new ProcEntry("Redragon / Glorious Core", new string[] { "Glorious Core", "Redragon*" }, false, ""));
            l.Add(new ProcEntry("HWiNFO64 / HWiNFO32", new string[] { "HWiNFO64", "HWiNFO32" }, false, ""));
            l.Add(new ProcEntry("CPU-Z / GPU-Z / Core Temp", new string[] { "cpuz", "GPU-Z", "Core Temp" }, false, ""));
            l.Add(new ProcEntry("FanControl / SpeedFan", new string[] { "FanControl", "speedfan" }, false, ""));

            // --- 81-100: PERSONALIZACIÓN, NUBE, EDICIÓN, OFFICE Y UTILIDADES (20) ---
            l.Add(new ProcEntry("Wallpaper Engine", new string[] { "wallpaper64", "wallpaper32" }, false, ""));
            l.Add(new ProcEntry("Lively Wallpaper", new string[] { "Lively" }, false, ""));
            l.Add(new ProcEntry("TranslucentTB / Rainmeter", new string[] { "TranslucentTB", "Rainmeter" }, false, ""));
            l.Add(new ProcEntry("Microsoft OneDrive", new string[] { "OneDrive" }, false, ""));
            l.Add(new ProcEntry("Google Drive Desktop", new string[] { "GoogleDriveFS" }, false, ""));
            l.Add(new ProcEntry("Dropbox / MEGA", new string[] { "Dropbox", "MEGAsync" }, false, ""));
            l.Add(new ProcEntry("qBittorrent", new string[] { "qbittorrent" }, false, ""));
            l.Add(new ProcEntry("uTorrent / BitTorrent", new string[] { "uTorrent", "BitTorrent" }, false, ""));
            l.Add(new ProcEntry("JDownloader 2", new string[] { "JDownloader2" }, false, ""));
            l.Add(new ProcEntry("Adobe Creative Cloud / CCX", new string[] { "Creative Cloud", "CCXProcess", "AdobeIPCBroker" }, false, ""));
            l.Add(new ProcEntry("Adobe Photoshop / Premiere / AE", new string[] { "Photoshop", "Adobe Premiere Pro", "AfterFX" }, false, ""));
            l.Add(new ProcEntry("Sony Vegas / CapCut Desktop", new string[] { "vegas*", "CapCut" }, false, ""));
            l.Add(new ProcEntry("Microsoft Word / Excel / PowerPoint", new string[] { "WINWORD", "EXCEL", "POWERPNT" }, false, ""));
            l.Add(new ProcEntry("Notion / Obsidian", new string[] { "Notion", "Obsidian" }, false, ""));
            l.Add(new ProcEntry("Visual Studio Code / Visual Studio", new string[] { "Code", "devenv" }, false, ""));
            l.Add(new ProcEntry("CCleaner / Wise Care / Glary", new string[] { "CCleaner64", "CCleaner", "WiseCare365", "GlaryUtilities" }, false, ""));
            l.Add(new ProcEntry("Hamachi / Radmin VPN / ZeroTier", new string[] { "hamachi-2-ui", "RvControlSvc", "zerotier*" }, false, ""));
            l.Add(new ProcEntry("ExitLag / NoPing / GearUP", new string[] { "ExitLag", "NoPing", "GearUP*" }, false, ""));
            l.Add(new ProcEntry("Lightshot / ShareX / Greenshot", new string[] { "Lightshot", "ShareX", "Greenshot" }, false, ""));
            l.Add(new ProcEntry("7-Zip / WinRAR (ventanas abiertas)", new string[] { "7zFM", "WinRAR" }, false, ""));

            return l;
        }

        public static List<ProcEntry> Load()
        {
            List<ProcEntry> list = Defaults();
            try
            {
                if (File.Exists(CfgPath))
                {
                    foreach (string line in File.ReadAllLines(CfgPath, Encoding.UTF8))
                    {
                        int i = line.IndexOf(':');
                        if (i < 0) continue;
                        string kind = line.Substring(0, i);
                        string val = line.Substring(i + 1).Trim();
                        if (val.Length == 0) continue;
                        if (kind == "keep" || kind == "kill")
                        {
                            foreach (ProcEntry e in list) if (e.Key == val) e.Keep = (kind == "keep");
                        }
                        else if (kind == "custom" || kind == "customkeep")
                        {
                            bool exists = false;
                            foreach (ProcEntry e in list) if (e.Key.Equals(val, StringComparison.OrdinalIgnoreCase)) exists = true;
                            if (!exists)
                            {
                                ProcEntry ne = new ProcEntry(val, new string[] { val }, kind == "customkeep", "");
                                ne.Custom = true;
                                list.Add(ne);
                            }
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static void Save(List<ProcEntry> list)
        {
            try
            {
                Directory.CreateDirectory(Journal.Dir);
                List<string> lines = new List<string>();
                foreach (ProcEntry e in list)
                {
                    string kind = e.Custom ? (e.Keep ? "customkeep" : "custom") : (e.Keep ? "keep" : "kill");
                    lines.Add(kind + ":" + e.Key);
                }
                File.WriteAllLines(CfgPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    // ========================================================================
    //  Detección de juegos (Steam, Epic, Riot + Manuales)
    // ========================================================================
    class GameInfo
    {
        public string Name = "";
        public string Launcher = "";
        public string Target = "";
        public string Args = "";
        public bool IsCustom;
    }

    static class Games
    {
        static string CustomPath { get { return Path.Combine(Journal.Dir, "custom_games.txt"); } }

        public static List<GameInfo> LoadCustom()
        {
            List<GameInfo> list = new List<GameInfo>();
            try
            {
                if (!File.Exists(CustomPath)) return list;
                foreach (string line in File.ReadAllLines(CustomPath, Encoding.UTF8))
                {
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    string nm = p[0].Trim();
                    string tg = p[1].Trim();
                    string ar = p.Length > 2 ? p[2].Trim() : "";
                    if (nm.Length == 0 || tg.Length == 0) continue;
                    GameInfo g = new GameInfo();
                    g.Name = nm; g.Launcher = "Manual"; g.Target = tg; g.Args = ar; g.IsCustom = true;
                    list.Add(g);
                }
            }
            catch { }
            return list;
        }

        static void SaveCustom(List<GameInfo> list)
        {
            try
            {
                Directory.CreateDirectory(Journal.Dir);
                List<string> lines = new List<string>();
                foreach (GameInfo g in list)
                    lines.Add(g.Name.Replace("\t", " ") + "\t" + g.Target.Replace("\t", " ") + "\t" + (g.Args ?? "").Replace("\t", " "));
                File.WriteAllLines(CustomPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static void AddCustom(GameInfo g)
        {
            List<GameInfo> list = LoadCustom();
            list.RemoveAll(delegate(GameInfo x) { return x.Target.Equals(g.Target, StringComparison.OrdinalIgnoreCase); });
            g.Launcher = "Manual";
            g.IsCustom = true;
            list.Add(g);
            SaveCustom(list);
        }

        public static void RemoveCustom(GameInfo g)
        {
            List<GameInfo> list = LoadCustom();
            list.RemoveAll(delegate(GameInfo x)
            {
                return x.Target.Equals(g.Target, StringComparison.OrdinalIgnoreCase) &&
                       x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase);
            });
            SaveCustom(list);
        }

        public static string SteamPath()
        {
            string[] tries = { @"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath" };
            foreach (string t in tries)
            {
                try
                {
                    string[] p = t.Split('|');
                    object v = Registry.GetValue(p[0], p[1], null);
                    if (v != null)
                    {
                        string path = Path.GetFullPath(Convert.ToString(v));
                        if (Directory.Exists(path)) return path;
                    }
                }
                catch { }
            }
            return null;
        }

        static string Un(string s) { return s.Replace("\\\\", "\\"); }

        public static List<GameInfo> Scan()
        {
            List<GameInfo> all = new List<GameInfo>();
            try { ScanSteam(all); } catch { }
            try { ScanEpic(all); } catch { }
            try { ScanRiot(all); } catch { }
            try { ScanEA(all); } catch { }
            try { ScanUbisoft(all); } catch { }
            try { ScanBattleNet(all); } catch { }
            try { ScanGog(all); } catch { }
            try { all.AddRange(LoadCustom()); } catch { }
            all.Sort(delegate(GameInfo a, GameInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return all;
        }

        static void ScanSteam(List<GameInfo> all)
        {
            string steam = SteamPath();
            if (steam == null) return;
            List<string> libs = new List<string>();
            libs.Add(steam);
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                string text = File.ReadAllText(vdf);
                foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(Un(m.Groups[1].Value));
                foreach (Match m in Regex.Matches(text, "^\\s*\"\\d+\"\\s+\"([^\"]+)\"", RegexOptions.Multiline))
                    libs.Add(Un(m.Groups[1].Value));
            }
            List<string> done = new List<string>();
            foreach (string lib in libs)
            {
                string apps = Path.Combine(lib, "steamapps");
                string key = apps.ToLowerInvariant();
                if (done.Contains(key) || !Directory.Exists(apps)) continue;
                done.Add(key);
                foreach (string acf in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    try
                    {
                        string t = File.ReadAllText(acf);
                        Match id = Regex.Match(t, "\"appid\"\\s+\"(\\d+)\"");
                        Match nm = Regex.Match(t, "\"name\"\\s+\"([^\"]*)\"");
                        Match st = Regex.Match(t, "\"StateFlags\"\\s+\"(\\d+)\"");
                        if (!id.Success || !nm.Success) continue;
                        if (st.Success && (int.Parse(st.Groups[1].Value) & 4) != 4) continue;
                        string appId = id.Groups[1].Value;
                        string name = nm.Groups[1].Value;
                        if (appId == "431960" || appId == "993090" || appId == "250820" || appId == "228980" ||
                            appId == "431730" || appId == "365670" || appId == "223850" ||
                            name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("SteamVR", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Source SDK", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Wallpaper Engine", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Lossless Scaling", StringComparison.OrdinalIgnoreCase)) continue;
                        GameInfo g = new GameInfo();
                        g.Name = name; g.Launcher = "Steam";
                        g.Target = "steam://rungameid/" + appId;
                        all.Add(g);
                    }
                    catch { }
                }
            }
        }

        static string Json(string text, string field)
        {
            Match m = Regex.Match(text, "\"" + field + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
        }

        static void ScanEpic(List<GameInfo> all)
        {
            string dir = Path.Combine(Cleaner.ProgData, @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.item"))
            {
                try
                {
                    string t = File.ReadAllText(f);
                    string name = Json(t, "DisplayName");
                    string app = Json(t, "AppName");
                    string ns = Json(t, "CatalogNamespace");
                    string cat = Json(t, "CatalogItemId");
                    string main = Json(t, "MainGameAppName");
                    if (name == null || app == null || ns == null || cat == null) continue;
                    if (main != null && main != app) continue;
                    GameInfo g = new GameInfo();
                    g.Name = name; g.Launcher = "Epic";
                    g.Target = "com.epicgames.launcher://apps/" + ns + "%3A" + cat + "%3A" + app + "?action=launch&silent=true";
                    all.Add(g);
                }
                catch { }
            }
        }

        static void ScanRiot(List<GameInfo> all)
        {
            string riotRoot = Path.Combine(Cleaner.ProgData, "Riot Games");
            string rc = null;
            string inst = Path.Combine(riotRoot, "RiotClientInstalls.json");
            if (File.Exists(inst))
            {
                string t = File.ReadAllText(inst);
                rc = Json(t, "rc_default") ?? Json(t, "rc_live");
            }
            if (rc == null || !File.Exists(rc)) return;
            if (Directory.Exists(Path.Combine(riotRoot, @"Metadata\valorant.live")))
            {
                GameInfo g = new GameInfo();
                g.Name = "VALORANT"; g.Launcher = "Riot"; g.Target = rc;
                g.Args = "--launch-product=valorant --launch-patchline=live";
                all.Add(g);
            }
            if (Directory.Exists(Path.Combine(riotRoot, @"Metadata\league_of_legends.live")))
            {
                GameInfo g = new GameInfo();
                g.Name = "League of Legends"; g.Launcher = "Riot"; g.Target = rc;
                g.Args = "--launch-product=league_of_legends --launch-patchline=live";
                all.Add(g);
            }
        }

        static bool HasGame(List<GameInfo> all, string name, string launcher)
        {
            foreach (GameInfo g in all)
                if (g.Launcher == launcher && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string FindEaExe(string dir)
        {
            string xml = Path.Combine(dir, @"__Installer\installerdata.xml");
            if (File.Exists(xml))
            {
                try
                {
                    string txt = File.ReadAllText(xml, Encoding.UTF8);
                    Match m = Regex.Match(txt, @"<filePath>\s*(?:\[Install Dir\]|\\)?([^<]+\.exe)\s*</filePath>", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string rel = m.Groups[1].Value.Trim().TrimStart('\\', '/');
                        string p = Path.Combine(dir, rel);
                        if (File.Exists(p)) return p;
                    }
                }
                catch { }
            }
            try
            {
                string best = null;
                long bestSize = -1;
                foreach (string f in Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly))
                {
                    string fn = Path.GetFileName(f).ToLowerInvariant();
                    if (fn.Contains("cleanup") || fn.Contains("touchup") || fn.Contains("unins") ||
                        fn.Contains("activation") || fn.Contains("vcredist") || fn.Contains("dxsetup") || fn.Contains("crash")) continue;
                    long sz = new FileInfo(f).Length;
                    if (sz > bestSize) { bestSize = sz; best = f; }
                }
                return best;
            }
            catch { return null; }
        }

        static void ScanEA(List<GameInfo> all)
        {
            string[] roots = { @"SOFTWARE\EA Games", @"SOFTWARE\WOW6432Node\EA Games", @"SOFTWARE\Origin Games", @"SOFTWARE\WOW6432Node\Origin Games" };
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                foreach (string r in roots)
                {
                    using (RegistryKey k = b.OpenSubKey(r))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey gk = k.OpenSubKey(sub))
                                {
                                    if (gk == null) continue;
                                    string dir = Convert.ToString(gk.GetValue("Install Dir") ?? gk.GetValue("InstallDir") ?? "").Trim();
                                    if (dir.Length == 0 || !Directory.Exists(dir)) continue;
                                    string name = Convert.ToString(gk.GetValue("DisplayName") ?? sub).Trim();
                                    if (name.Length == 0 || HasGame(all, name, "EA")) continue;
                                    string exe = FindEaExe(dir);
                                    if (string.IsNullOrEmpty(exe)) continue;
                                    GameInfo g = new GameInfo();
                                    g.Name = name; g.Launcher = "EA"; g.Target = exe;
                                    all.Add(g);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
        }

        static void ScanUbisoft(List<GameInfo> all)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
            {
                if (k == null) return;
                foreach (string id in k.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey gk = k.OpenSubKey(id))
                        {
                            if (gk == null) continue;
                            string dir = Convert.ToString(gk.GetValue("InstallDir") ?? "").Trim();
                            if (dir.Length == 0 || !Directory.Exists(dir)) continue;
                            string name = "";
                            using (RegistryKey uk = b.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install " + id))
                            {
                                if (uk != null) name = Convert.ToString(uk.GetValue("DisplayName") ?? "").Trim();
                            }
                            if (name.Length == 0) name = Path.GetFileName(dir.TrimEnd('\\', '/'));
                            if (name.Length == 0 || HasGame(all, name, "Ubisoft")) continue;
                            GameInfo g = new GameInfo();
                            g.Name = name; g.Launcher = "Ubisoft";
                            g.Target = "uplay://launch/" + id + "/0";
                            all.Add(g);
                        }
                    }
                    catch { }
                }
            }
        }

        static void ScanBattleNet(List<GameInfo> all)
        {
            string[,] bnetCodes = {
                { "Overwatch", "Pro" }, { "Diablo IV", "Fen" }, { "Diablo III", "D3" },
                { "Diablo II: Resurrected", "OSI" }, { "World of Warcraft", "WoW" },
                { "Hearthstone", "WTCG" }, { "StarCraft II", "S2" }, { "StarCraft", "S1" },
                { "Heroes of the Storm", "Hero" }, { "Warcraft III", "W3" }, { "Call of Duty", "AUKS" }
            };
            string[] uninst = { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" };
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                foreach (string u in uninst)
                {
                    using (RegistryKey k = b.OpenSubKey(u))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey gk = k.OpenSubKey(sub))
                                {
                                    if (gk == null) continue;
                                    string pub = Convert.ToString(gk.GetValue("Publisher") ?? "").Trim();
                                    string name = Convert.ToString(gk.GetValue("DisplayName") ?? "").Trim();
                                    string loc = Convert.ToString(gk.GetValue("InstallLocation") ?? "").Trim();
                                    if (name.Length == 0 || name.Equals("Battle.net", StringComparison.OrdinalIgnoreCase)) continue;
                                    if (pub.IndexOf("Blizzard", StringComparison.OrdinalIgnoreCase) < 0 &&
                                        Convert.ToString(gk.GetValue("UninstallString") ?? "").IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                    if (loc.Length == 0 || !Directory.Exists(loc) || HasGame(all, name, "Battle.net")) continue;

                                    string target = null;
                                    for (int i = 0; i < bnetCodes.GetLength(0); i++)
                                    {
                                        if (name.IndexOf(bnetCodes[i, 0], StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            target = "battlenet://" + bnetCodes[i, 1];
                                            break;
                                        }
                                    }
                                    if (target == null)
                                    {
                                        string icon = Convert.ToString(gk.GetValue("DisplayIcon") ?? "").Trim().Trim('"');
                                        int comma = icon.IndexOf(',');
                                        if (comma > 0) icon = icon.Substring(0, comma);
                                        if (File.Exists(icon) && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) target = icon;
                                    }
                                    if (string.IsNullOrEmpty(target)) continue;
                                    GameInfo g = new GameInfo();
                                    g.Name = name; g.Launcher = "Battle.net"; g.Target = target;
                                    all.Add(g);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
        }

        static void ScanGog(List<GameInfo> all)
        {
            string[] roots = { @"SOFTWARE\WOW6432Node\GOG.com\Games", @"SOFTWARE\GOG.com\Games" };
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                foreach (string r in roots)
                {
                    using (RegistryKey k = b.OpenSubKey(r))
                    {
                        if (k == null) continue;
                        foreach (string id in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey gk = k.OpenSubKey(id))
                                {
                                    if (gk == null) continue;
                                    string name = Convert.ToString(gk.GetValue("gameName") ?? "").Trim();
                                    string exe = Convert.ToString(gk.GetValue("exe") ?? "").Trim();
                                    if (name.Length == 0 || exe.Length == 0 || !File.Exists(exe) || HasGame(all, name, "GOG")) continue;
                                    GameInfo g = new GameInfo();
                                    g.Name = name; g.Launcher = "GOG"; g.Target = exe;
                                    g.Args = Convert.ToString(gk.GetValue("launchParam") ?? "").Trim();
                                    all.Add(g);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
        }

        public static string CreateDesktopShortcut(GameInfo g)
        {
            Directory.CreateDirectory(Journal.Dir);
            string id = DateTime.Now.Ticks.ToString();
            string profileFile = Path.Combine(Journal.Dir, "shortcut_" + id + ".cfg");
            string[] lines = {
                g.Launcher ?? "",
                g.Target ?? "",
                g.Args ?? "",
                g.Name ?? "Juego"
            };
            File.WriteAllLines(profileFile, lines, Encoding.UTF8);

            string name = "Jugar " + g.Name + " - Modo Limpio";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
            string exe = Application.ExecutablePath;
            string args = "/playcfg \"" + profileFile + "\"";
            string icon = (g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(g.Target)) ? g.Target : exe;
            Shortcuts.Create(lnk, exe, args, Path.GetDirectoryName(exe), icon);
            return lnk;
        }
    }

    // ========================================================================
    //  MODO 2: One-Shot (cierra apps + otros juegos abiertos, limpia y lanza)
    // ========================================================================
    static class OneShot
    {
        static readonly string[] KnownGames = {
            "cs2", "csgo", "VALORANT-Win64-Shipping", "League of Legends",
            "FortniteClient-Win64-Shipping", "cod", "ModernWarfare", "r5apex",
            "GTA5", "RDR2", "RocketLeague", "Overwatch", "RainbowSix", "RainbowSix_Vulkan",
            "PUBG-Win64-Shipping", "TslGame", "RustClient", "DayZ_x64", "EscapeFromTarkov",
            "dota2", "eldenring", "Cyberpunk2077", "witcher3", "Minecraft.Windows",
            "FC24", "FC25", "FC26", "FIFA23", "eafc24", "hl2", "left4dead2", "terraria", "Brawlhalla"
        };

        static readonly string[,] GameProcMap = {
            { "Counter-Strike", "cs2" }, { "CS2", "cs2" }, { "VALORANT", "VALORANT-Win64-Shipping" },
            { "League of Legends", "League of Legends" }, { "Fortnite", "FortniteClient-Win64-Shipping" },
            { "Apex Legends", "r5apex" }, { "Grand Theft Auto V", "GTA5" }, { "Red Dead Redemption 2", "RDR2" },
            { "Rocket League", "RocketLeague" }, { "Overwatch", "Overwatch" }, { "Rainbow Six", "RainbowSix" },
            { "PUBG", "TslGame" }, { "Rust", "RustClient" }, { "Dota 2", "dota2" },
            { "ELDEN RING", "eldenring" }, { "Cyberpunk 2077", "Cyberpunk2077" },
            { "FC 24", "FC24" }, { "FC 25", "FC25" }, { "FC 26", "FC26" }, { "FC™ 26", "FC26" },
            { "Minecraft", "javaw" }, { "Left 4 Dead 2", "left4dead2" }, { "Terraria", "terraria" }
        };

        public static void Run(GameInfo g, List<ProcEntry> entries, Action<string> log)
        {
            Stopwatch sw = Stopwatch.StartNew();
            List<string> kill = new List<string>();
            List<string> keep = new List<string>();
            foreach (ProcEntry e in entries)
            {
                if (e.Keep) { keep.AddRange(e.Patterns); continue; }
                if (e.Owner.Length > 0 && e.Owner == g.Launcher)
                {
                    keep.AddRange(e.Patterns);
                    log("Se conserva el launcher del juego: " + e.Key);
                    continue;
                }
                kill.AddRange(e.Patterns);
            }

            kill.AddRange(KnownGames);

            if (g.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                string targetExe = Path.GetFileNameWithoutExtension(g.Target);
                if (!string.IsNullOrEmpty(targetExe)) keep.Add(targetExe);
            }
            for (int i = 0; i < GameProcMap.GetLength(0); i++)
            {
                if (g.Name.IndexOf(GameProcMap[i, 0], StringComparison.OrdinalIgnoreCase) >= 0)
                    keep.Add(GameProcMap[i, 1]);
            }

            List<Process> procs = Procs.Find(kill, keep);
            log("Cerrando " + procs.Count + " proceso(s) / juegos en segundo plano...");
            Procs.CloseAll(procs, 1500);

            // Si Wallpaper Engine está en la Lista Blanca y sigue abierto, pausarlo para 0% uso de GPU
            List<Process> wpe = Procs.Find(new string[] { "wallpaper64", "wallpaper32" }, null);
            if (wpe.Count > 0)
            {
                string wpExe = Procs.ExePath(wpe[0]);
                foreach (Process p in wpe) { try { p.Dispose(); } catch { } }
                if (!string.IsNullOrEmpty(wpExe) && File.Exists(wpExe))
                {
                    U.RunOk(wpExe, "-control pause", 5000);
                    log("Wallpaper Engine pausado (-control pause). Al terminar de jugar, reanudalo desde su ícono en la bandeja.");
                }
            }

            long f = Cleaner.CleanDir(Cleaner.TempDir, 0, "*", true, false);
            log("%TEMP% vaciado: " + U.Fmt(f) + " liberados (archivos en uso ignorados)");

            log(Mem.Describe() + "   [antes]");
            log(Mem.PurgeStandby() ? "Standby List purgada" : (U.IsAdmin() ? "No se pudo purgar la Standby List" : "Standby List omitida (requiere Administrador)"));
            log(Mem.Describe() + "   [después]");

            int ec;
            U.Run("ipconfig.exe", "/flushdns", 8000, out ec);
            log(ec == 0 ? "Caché DNS vaciada" : "Caché DNS omitida (servicio inactivo)");

            log("Lanzando: " + g.Name);
            Procs.LaunchUnelevated(g.Target, g.Args);
            log("Listo en " + sw.ElapsedMilliseconds + " ms. ApexWin se cierra ahora.");
        }
    }

    static class Headless
    {
        public static void PlayFromCfg(string cfgFile)
        {
            if (!U.IsAdmin())
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, "/playcfg \"" + cfgFile + "\"");
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    Environment.Exit(0);
                    return;
                }
                catch { }
            }

            StringBuilder sb = new StringBuilder();
            Action<string> log = delegate(string s) { sb.AppendLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); };
            try
            {
                if (File.Exists(cfgFile))
                {
                    string[] lines = File.ReadAllLines(cfgFile, Encoding.UTF8);
                    GameInfo g = new GameInfo();
                    g.Launcher = lines.Length > 0 ? lines[0].Trim() : "";
                    g.Target   = lines.Length > 1 ? lines[1].Trim() : "";
                    g.Args     = lines.Length > 2 ? lines[2].Trim() : "";
                    g.Name     = lines.Length > 3 ? lines[3].Trim() : "Juego";
                    OneShot.Run(g, Config.Load(), log);
                }
                else
                {
                    log("ERROR: No se encontró el perfil del acceso directo.");
                }
            }
            catch (Exception ex) { log("ERROR: " + ex.Message); }
            try
            {
                Directory.CreateDirectory(Journal.Dir);
                File.WriteAllText(Path.Combine(Journal.Dir, "last_play.log"), sb.ToString(), Encoding.UTF8);
            }
            catch { }
            Environment.Exit(0);
        }
    }

    // ========================================================================
    //  MODO 3: Mantenimiento profundo
    // ========================================================================
    class MaintOptions
    {
        public bool Close, Temp, Shaders, Web, Ram, Net, Relaunch;
    }

    static class Maint
    {
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "opera", "firefox" };
        static readonly string[] RelaunchNames = { "chrome", "msedge", "brave", "opera", "firefox", "Discord", "lghub" };

        static long Do(Action<string> log, string label, string path, int days, string pat, bool rec, bool prot)
        {
            long f = Cleaner.CleanDir(path, days, pat, rec, prot);
            log("   " + label + ": " + U.Fmt(f));
            return f;
        }

        public static long Run(MaintOptions o, Action<string> log, HardwareInfo hw)
        {
            long total = 0;
            string local = Cleaner.Local, roaming = Cleaner.Roaming, win = Cleaner.Win, pd = Cleaner.ProgData;
            List<string> relaunch = new List<string>();
            string steamPath = Games.SteamPath();

            if (o.Close)
            {
                log("[1] Cerrando procesos que bloquean cachés...");
                List<Process> steamProcs = Procs.Find(new string[] { "steam" }, null);
                if (steamProcs.Count > 0 && steamPath != null)
                {
                    string exe = Path.Combine(steamPath, "steam.exe");
                    if (File.Exists(exe))
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(exe, "-shutdown");
                            psi.UseShellExecute = false;
                            Process.Start(psi);
                        }
                        catch { }
                        for (int i = 0; i < 80; i++)
                        {
                            if (Procs.Find(new string[] { "steam" }, null).Count == 0) break;
                            Thread.Sleep(250);
                        }
                        Procs.CloseAll(Procs.Find(new string[] { "steam", "steamwebhelper", "gameoverlayui" }, null), 500);
                        relaunch.Add(exe);
                        log("   Steam cerrado de forma ordenada (-shutdown)");
                    }
                }

                List<string> pats = new List<string>(Browsers);
                pats.Add("Discord");
                pats.Add("lghub*");
                List<Process> others = Procs.Find(pats, null);
                foreach (Process p in others)
                {
                    try
                    {
                        string n = p.ProcessName;
                        bool rl = false;
                        foreach (string r in RelaunchNames) if (n.Equals(r, StringComparison.OrdinalIgnoreCase)) rl = true;
                        if (!rl) continue;
                        string path = Procs.ExePath(p);
                        if (path != null && !relaunch.Contains(path)) relaunch.Add(path);
                    }
                    catch { }
                }
                Procs.CloseAll(others, 3000);
                log("   " + others.Count + " proceso(s) de Discord / navegadores / G HUB cerrados");
                Thread.Sleep(500);
            }

            if (o.Temp)
            {
                log("[2] Limpieza profunda de temporales...");
                long s = 0;
                s += Do(log, "%TEMP%", Cleaner.TempDir, 0, "*", true, false);
                s += Do(log, @"C:\Windows\Temp", Path.Combine(win, "Temp"), 0, "*", true, false);
                s += Do(log, "CrashDumps", Path.Combine(local, "CrashDumps"), 0, "*", true, false);
                s += Do(log, "Minidump", Path.Combine(win, "Minidump"), 0, "*", true, false);
                long md = Cleaner.DeleteFile(Path.Combine(win, "MEMORY.DMP"));
                log("   MEMORY.DMP: " + U.Fmt(md)); s += md;
                s += Do(log, "LiveKernelReports (*.dmp)", Path.Combine(win, "LiveKernelReports"), 0, "*.dmp", true, false);
                s += Do(log, "WER (sistema)", Path.Combine(pd, @"Microsoft\Windows\WER"), 0, "*", true, false);
                s += Do(log, "WER (usuario)", Path.Combine(local, @"Microsoft\Windows\WER"), 0, "*", true, false);
                s += Do(log, "Logs >7 días (*.log)", Path.Combine(win, "Logs"), 7, "*.log", true, false);
                s += Do(log, "Logs >7 días (*.etl)", Path.Combine(win, "Logs"), 7, "*.etl", true, false);
                s += Do(log, @"SoftwareDistribution\Download", Path.Combine(win, @"SoftwareDistribution\Download"), 0, "*", true, false);
                log("   Subtotal temporales: " + U.Fmt(s));
                total += s;
            }

            if (o.Shaders)
            {
                log("[3] Limpieza de caché de shaders...");
                long s = 0;
                string localLow = Path.Combine(Path.GetDirectoryName(local) ?? local, "LocalLow");
                s += Do(log, "D3DSCache", Path.Combine(local, "D3DSCache"), 0, "*", true, false);
                if (hw.HasAmd || !hw.Ready)
                {
                    foreach (string d in new string[] { "DxCache", "DxcCache", "GLCache", "OglCache", "VkCache" })
                        s += Do(log, "AMD\\" + d, Path.Combine(local, @"AMD\" + d), 0, "*", true, false);
                }
                if (hw.HasNvidia || !hw.Ready)
                {
                    s += Do(log, @"NVIDIA\DXCache", Path.Combine(local, @"NVIDIA\DXCache"), 0, "*", true, false);
                    s += Do(log, @"NVIDIA\GLCache", Path.Combine(local, @"NVIDIA\GLCache"), 0, "*", true, false);
                    s += Do(log, @"LocalLow\NVIDIA\DXCache", Path.Combine(localLow, @"NVIDIA\PerDriverVersion\DXCache"), 0, "*", true, false);
                    s += Do(log, @"LocalLow\NVIDIA\GLCache", Path.Combine(localLow, @"NVIDIA\PerDriverVersion\GLCache"), 0, "*", true, false);
                }
                if (!hw.HasAmd && !hw.HasNvidia || hw.Gpu.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    s += Do(log, @"LocalLow\Intel\ShaderCache", Path.Combine(localLow, @"Intel\ShaderCache"), 0, "*", true, false);
                }
                log("   GPU detectada: " + hw.Gpu);
                log("   Subtotal shaders: " + U.Fmt(s));
                total += s;
            }

            if (o.Web)
            {
                log("[4] Limpieza de caché web de Steam y Discord (se protege userdata, cfg, cookies y sesiones)...");
                long s = 0;
                s += Do(log, "Steam htmlcache", Path.Combine(local, @"Steam\htmlcache"), 0, "*", true, true);
                if (steamPath != null)
                {
                    s += Do(log, @"Steam appcache\httpcache", Path.Combine(steamPath, @"appcache\httpcache"), 0, "*", true, true);
                    s += Do(log, "Steam htmlcache (instalación)", Path.Combine(steamPath, "htmlcache"), 0, "*", true, true);
                }
                foreach (string variant in new string[] { "discord", "discordptb", "discordcanary" })
                    foreach (string c in new string[] { "Cache", "Code Cache", "GPUCache" })
                        s += Do(log, variant + "\\" + c, Path.Combine(roaming, variant + "\\" + c), 0, "*", true, true);
                log("   Subtotal caché web: " + U.Fmt(s));
                total += s;
            }

            if (o.Ram)
            {
                log("[5] Standby List de RAM y Papelera de reciclaje...");
                log("   Antes:   " + Mem.Describe());
                bool ok = Mem.PurgeStandby();
                Thread.Sleep(400);
                log("   Después: " + Mem.Describe() + (ok ? "" : (U.IsAdmin() ? "   (la purga falló)" : "   (requiere Administrador)")));
                long rb = 0;
                try
                {
                    Native.SHQUERYRBINFO info = new Native.SHQUERYRBINFO();
                    info.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
                    if (Native.SHQueryRecycleBin(null, ref info) == 0) rb = info.i64Size;
                    Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                }
                catch { }
                log("   Papelera vaciada: " + U.Fmt(rb));
                total += rb;
            }

            if (o.Net)
            {
                log("[6] Red: DNS, ARP y test de ping...");
                int ec;
                U.Run("ipconfig.exe", "/flushdns", 8000, out ec);
                log("   ipconfig /flushdns: " + (ec == 0 ? "OK" : "omitido (servicio DNS inactivo)"));
                U.Run("arp.exe", "-d *", 8000, out ec);
                log("   arp -d *: " + (ec == 0 ? "OK" : (U.IsAdmin() ? "omitido (sin entradas o adaptador sin cambios)" : "omitido (requiere Administrador)")));
                try
                {
                    long sum = 0; int okc = 0;
                    using (Ping p = new Ping())
                        for (int i = 0; i < 4; i++)
                        {
                            PingReply r = p.Send("1.1.1.1", 1500);
                            if (r != null && r.Status == IPStatus.Success) { sum += r.RoundtripTime; okc++; }
                        }
                    log(okc > 0 ? "   Ping 1.1.1.1: " + (sum / okc) + " ms promedio (" + okc + "/4)" : "   Ping 1.1.1.1: sin respuesta");
                }
                catch (Exception ex) { log("   Ping 1.1.1.1 falló: " + ex.Message); }
            }

            if (o.Relaunch && relaunch.Count > 0)
            {
                log("Relanzando aplicaciones sin privilegios de administrador...");
                foreach (string path in relaunch)
                {
                    Procs.LaunchUnelevated(path, "");
                    log("   " + Path.GetFileName(path));
                    Thread.Sleep(800);
                }
            }

            log("==================================================");
            log("TOTAL LIBERADO: " + U.Fmt(total));
            return total;
        }
    }

    // ========================================================================
    //  MODO 1: Optimizaciones de Windows (con diario para revertir)
    // ========================================================================
    class Tweak
    {
        public int Num;
        public string Title, Tip;
        public Action<Action<string>> Run;
        public Func<bool> Check;
        public bool BlockModded, BlockNotebook, DefaultOn, Applied;
        public CheckBox Box;
    }

    static class BaseOpt
    {
        const string HKLM = "HKLM", HKCU = "HKCU";
        const string GuidRx = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

        public static List<Tweak> Build()
        {
            List<Tweak> l = new List<Tweak>();
            l.Add(T(2, "Desactivar Telemetría de Windows y tareas de diagnóstico", "Directivas de telemetría, DiagTrack, CEIP, Compatibility Appraiser...", Telemetry,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", -1) == 0; }, true, false, true));
            l.Add(T(3, "Desactivar Xbox Game Bar, Game DVR y capturas en segundo plano", "No afecta a los juegos ni a Xbox/Game Pass.", GameBar,
                delegate { return RegTool.ReadDword(HKCU, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0 && RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 1) == 0; }, false, false, true));
            l.Add(T(4, "Desactivar Widgets, Copilot, Bing en Inicio y sugerencias/anuncios", "Directivas de usuario; reversible.", Widgets,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 1) == 0 && RegTool.ReadDword(HKCU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 0) == 1; }, false, false, true));
            l.Add(T(5, "Servicios no esenciales en modo Manual (sin tocar Defender / TPM / VBS / anticheats)", "Solo pasa de Automático a Manual; nunca borra ni deshabilita críticos.", Services,
                CheckServices, true, false, true));
            l.Add(T(6, "Efectos visuales para máximo rendimiento (manteniendo fuentes legibles)", "Mantiene el suavizado ClearType y las miniaturas.", Visual,
                delegate { return RegTool.ReadDword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 0) == 3 && RegTool.ReadDword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) == 0; }, false, false, true));
            l.Add(T(7, "Modo de Juego nativo + Network Throttling + Prioridad MMCSS para juegos", "AutoGameMode activo, NetworkThrottlingIndex = FFFFFFFF, SystemResponsiveness = 10 y prioridad High para Games.", GameMode,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", 0) == -1 && RegTool.ReadDword(HKLM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 0) == 8; }, false, false, true));
            l.Add(T(8, "Desactivar Delivery Optimization P2P (evita subir updates al jugar)", "Directiva DODownloadMode = 0 (descarga solo desde Microsoft, sin P2P).", DeliveryOpt,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", -1) == 0; }, true, false, true));
            l.Add(T(9, "(Opcional) Desactivar apps en segundo plano (puede afectar notificaciones Store)", "GlobalUserDisabled = 1 y directiva AppPrivacy LetAppsRunInBackground = 2.", BackgroundApps,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 0) == 2; }, true, false, false));
            l.Add(T(10, "(Opcional) Mouse sin aceleración (precisión 1:1 — requiere cerrar sesión)", "MouseSpeed, MouseThreshold1 y MouseThreshold2 = \"0\" (REG_SZ). Reversible.", MouseNoAccel,
                delegate { return RegTool.ReadStr(HKCU, @"Control Panel\Mouse", "MouseSpeed", "1") == "0"; }, false, false, false));
            l.Add(T(11, "(Opcional) Desactivar Power Throttling (solo PC de escritorio)", "Evita que Windows limite la frecuencia de CPU. Bloqueado en notebooks y mods.", PowerThrottling,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0) == 1; }, true, true, false));
            l.Add(T(12, "(Opcional) Plan de energía Ultimate Performance", "Bloqueado en notebooks y en Windows modificados.", Ultimate,
                delegate { int ec; string cur = U.Run("powercfg.exe", "/getactivescheme", 5000, out ec); return cur.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0 || cur.IndexOf("Máximo", StringComparison.OrdinalIgnoreCase) >= 0; }, true, true, false));
            l.Add(T(13, "(Opcional) Desactivar hibernación e Inicio rápido", "Bloqueado en notebooks y en Windows modificados.", Hibernate,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) == 0; }, true, true, false));
            l.Add(T(14, "(Opcional) Win32PrioritySeparation = 0x26 (prioridad a app en primer plano)", "Ajuste del planificador de CPU para dar prioridad a la ventana activa.", Win32Priority,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2) == 0x26; }, true, false, false));
            l.Add(T(15, "(Opcional) Activar HAGS (HwSchMode = 2 — requiere GPU compatible y reinicio)", "Programación de GPU acelerada por hardware. Conviene probar antes/después en juegos reales.", Hags,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2; }, true, false, false));
            l.Add(T(16, "Desactivar segundo plano en Chrome / Edge / Brave (directivas)", "Evita que Chrome, Edge (incluido Startup Boost) y Brave sigan activos tras cerrarlos. Reversible.", BrowserBackground,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", -1) == 0 && RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", -1) == 0; }, false, false, true));
            l.Add(T(17, "Desactivar aceleración GPU web en Steam (reduce consumo en segundo plano)", "H264HWAccel, GPUAccelWebViewsV3 y SmoothScrollWebViews = 0 en HKCU\\Software\\Valve\\Steam. Reversible.", SteamGpuAccel,
                delegate { return RegTool.ReadDword(HKCU, @"Software\Valve\Steam", "GPUAccelWebViewsV3", 1) == 0 && RegTool.ReadDword(HKCU, @"Software\Valve\Steam", "H264HWAccel", 1) == 0; }, false, false, true));
            l.Add(T(18, "(Opcional) Desactivar MPO (Multi-Plane Overlay — Dwm\\OverlayTestMode = 5)", "Puede eliminar parpadeos o micro-tirones al hacer Alt+Tab. Requiere reinicio; reversible.", DisableMpo,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 0) == 5; }, false, false, false));
            return l;
        }

        static Tweak T(int n, string title, string tip, Action<Action<string>> run, Func<bool> check, bool blockMod, bool blockNb, bool on)
        {
            Tweak t = new Tweak();
            t.Num = n; t.Title = title; t.Tip = tip; t.Run = run; t.Check = check; t.DefaultOn = on;
            t.BlockModded = blockMod;
            t.BlockNotebook = blockNb;
            return t;
        }

        static void Telemetry(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0);
            Svc.Apply("DiagTrack", "disabled", log);
            Svc.Apply("dmwappushservice", "disabled", log);
            string[] tasks = {
                @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
                @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
                @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
                @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
                @"\Microsoft\Windows\Autochk\Proxy",
                @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector",
                @"\Microsoft\Windows\Feedback\Siuf\DmClient",
                @"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload",
                @"\Microsoft\Windows\Windows Error Reporting\QueueReporting"
            };
            foreach (string t in tasks) Tasks.Disable(t, log);
        }

        static void GameBar(Action<string> log)
        {
            RegTool.Dword(HKCU, @"System\GameConfigStore", "GameDVR_Enabled", 0);
            RegTool.Dword(HKCU, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2);
            RegTool.Dword(HKCU, @"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\GameBar", "ShowStartupPanel", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
        }

        static void Widgets(Action<string> log)
        {
            string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            string[] tryKeys = { "TaskbarDa", "ShowCopilotButton", "Start_IrisRecommendations", "Start_AccountNotifications", "ShowSyncProviderNotifications" };
            foreach (string k in tryKeys)
            {
                try { RegTool.Dword(HKCU, adv, k, 0); }
                catch { log("   (Windows protege " + k + ", se aplica por directiva)"); }
            }
            try { RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0); } catch { log("   (Windows protege AllowNewsAndInterests)"); }
            try { RegTool.Dword(HKCU, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1); } catch { }
            try { RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1); } catch { }
            try { RegTool.Dword(HKCU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1); } catch { }
            try { RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0); } catch { }
            try { RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", 0); } catch { }
            try { RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 0); } catch { }
            string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
            string[] cd = {
                "SubscribedContent-338387Enabled", "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled",
                "SubscribedContent-338393Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled",
                "SubscribedContent-310093Enabled", "SubscribedContent-314563Enabled", "SystemPaneSuggestionsEnabled",
                "SoftLandingEnabled", "RotatingLockScreenOverlayEnabled", "OemPreInstalledAppsEnabled",
                "PreInstalledAppsEnabled", "SilentInstalledAppsEnabled", "ContentDeliveryAllowed"
            };
            foreach (string k in cd) RegTool.Dword(HKCU, cdm, k, 0);
        }

        static readonly string[] NonEssentialServices = {
            "MapsBroker", "lfsvc", "Fax", "RetailDemo", "WMPNetworkSvc", "XblAuthManager", "XblGameSave",
            "XboxNetApiSvc", "XboxGipSvc", "PhoneSvc", "TrkWks", "WerSvc", "WpcMonSvc", "icssvc", "stisvc",
            "diagnosticshub.standardcollector.service"
        };

        static bool CheckServices()
        {
            int found = 0;
            foreach (string name in NonEssentialServices)
            {
                string s = Svc.GetStart(name);
                if (s == null) continue;
                found++;
                if (s != "demand" && s != "disabled") return false;
            }
            return found > 0;
        }

        static void Services(Action<string> log)
        {
            foreach (string s in NonEssentialServices) Svc.Apply(s, "demand", log);
        }

        static void Visual(Action<string> log)
        {
            string ex = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
            RegTool.Dword(HKCU, ex + @"\VisualEffects", "VisualFXSetting", 3);
            RegTool.Dword(HKCU, ex + @"\Advanced", "TaskbarAnimations", 0);
            RegTool.Dword(HKCU, ex + @"\Advanced", "ListviewAlphaSelect", 0);
            RegTool.Dword(HKCU, ex + @"\Advanced", "ListviewShadow", 0);
            RegTool.Dword(HKCU, ex + @"\Advanced", "IconsOnly", 0);
            RegTool.Str(HKCU, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0");
            RegTool.Str(HKCU, @"Control Panel\Desktop", "MenuShowDelay", "0");
            RegTool.Str(HKCU, @"Control Panel\Desktop", "DragFullWindows", "1");
            RegTool.Str(HKCU, @"Control Panel\Desktop", "FontSmoothing", "2");
            RegTool.Dword(HKCU, @"Control Panel\Desktop", "FontSmoothingType", 2);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\DWM", "AlwaysHibernateThumbnails", 0);
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
            log("   Cierra sesión (o reinicia) para ver todos los cambios visuales.");
        }

        static void GameMode(Action<string> log)
        {
            RegTool.Dword(HKCU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
            RegTool.Dword(HKCU, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1);
            string mm = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
            RegTool.Dword(HKLM, mm, "NetworkThrottlingIndex", -1);
            RegTool.Dword(HKLM, mm, "SystemResponsiveness", 10);
            string games = mm + @"\Tasks\Games";
            RegTool.Dword(HKLM, games, "GPU Priority", 8);
            RegTool.Dword(HKLM, games, "Priority", 6);
            RegTool.Str(HKLM, games, "Scheduling Category", "High");
            log("   Game Mode + MMCSS (Games: GPU=8, Priority=6, High) aplicados");
        }

        static void DeliveryOpt(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0);
            log("   Delivery Optimization P2P desactivado (DODownloadMode = 0)");
        }

        static void BackgroundApps(Action<string> log)
        {
            RegTool.Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2);
            log("   Aplicaciones en segundo plano desactivadas");
        }

        static void MouseNoAccel(Action<string> log)
        {
            string m = @"Control Panel\Mouse";
            RegTool.Str(HKCU, m, "MouseSpeed", "0");
            RegTool.Str(HKCU, m, "MouseThreshold1", "0");
            RegTool.Str(HKCU, m, "MouseThreshold2", "0");
            log("   Aceleración del mouse desactivada (cierra sesión o reinicia para aplicar)");
        }

        static void PowerThrottling(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1);
            log("   Power Throttling desactivado");
        }

        static void Win32Priority(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26);
            log("   Win32PrioritySeparation = 0x26 aplicado");
        }

        static void Hags(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2);
            log("   HAGS (HwSchMode = 2) configurado. Reinicia el equipo para probarlo.");
        }

        static void BrowserBackground(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\BraveSoftware\Brave", "BackgroundModeEnabled", 0);
            log("   Políticas de cierre real en segundo plano aplicadas a Chrome / Edge / Brave.");
        }

        static void SteamGpuAccel(Action<string> log)
        {
            RegTool.Dword(HKCU, @"Software\Valve\Steam", "H264HWAccel", 0);
            RegTool.Dword(HKCU, @"Software\Valve\Steam", "GPUAccelWebViewsV3", 0);
            RegTool.Dword(HKCU, @"Software\Valve\Steam", "SmoothScrollWebViews", 0);
            log("   Aceleración GPU web de Steam desactivada (reinicia Steam para aplicar).");
        }

        static void DisableMpo(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
            log("   MPO (Multi-Plane Overlay) desactivado (OverlayTestMode = 5). Reinicia para aplicar.");
        }

        static void Ultimate(Action<string> log)
        {
            int ec;
            string cur = U.Run("powercfg.exe", "/getactivescheme", 10000, out ec);
            Match m = Regex.Match(cur, GuidRx);
            if (m.Success) Journal.Append("P\t" + m.Value);
            string o = U.Run("powercfg.exe", "-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", 10000, out ec);
            Match n = Regex.Match(o, GuidRx);
            if (!n.Success) throw new Exception("Este equipo no permite crear el plan Ultimate Performance.");
            Journal.Append("U\t" + n.Value);
            if (U.RunOk("powercfg.exe", "/setactive " + n.Value, 10000))
                log("   Plan Ultimate Performance activado");
            else
                log("   ERROR: No se pudo activar Ultimate Performance (¿permisos de Administrador?)");
        }

        static void Hibernate(Action<string> log)
        {
            int en = RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1);
            Journal.Append("H\t" + (en != 0 ? "1" : "0"));
            if (U.RunOk("powercfg.exe", "/hibernate off", 15000))
                log("   Hibernación e Inicio rápido desactivados");
            else
                log("   ERROR: No se pudo desactivar la hibernación (requiere Administrador)");
        }

        public static bool CreateRestorePoint(Action<string> log)
        {
            string dir = Path.Combine(Journal.Dir, @"Backups\" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            log("Exportando backup del registro a: " + dir);
            string[] keys = {
                @"HKLM\SOFTWARE\Policies",
                @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile",
                @"HKLM\SOFTWARE\Microsoft\Windows\Dwm",
                @"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling",
                @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl",
                @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
                @"HKCU\Software\Valve\Steam",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Search",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications",
                @"HKCU\Software\Microsoft\GameBar",
                @"HKCU\System\GameConfigStore",
                @"HKCU\Control Panel\Desktop",
                @"HKCU\Control Panel\Mouse",
                @"HKCU\Software\Policies"
            };
            int i = 0;
            foreach (string k in keys)
            {
                i++;
                int ec;
                U.Run("reg.exe", "export \"" + k + "\" \"" + Path.Combine(dir, "backup" + i + ".reg") + "\" /y", 60000, out ec);
            }

            const string srKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
            int oldFreq = RegTool.ReadDword(HKLM, srKey, "SystemRestorePointCreationFrequency", -999);
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.CreateSubKey(srKey))
                    k.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
            }
            catch { }

            log("Creando punto de restauración (puede tardar unos segundos)...");
            string ps = "try { Enable-ComputerRestore -Drive ($env:SystemDrive + '\\') -ErrorAction Stop; " +
                        "Checkpoint-Computer -Description 'ApexWin Optimizer - antes de optimizar' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop; " +
                        "Write-Output 'OK'; exit 0 } catch { Write-Output $_.Exception.Message; exit 1 }";
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
            int code;
            string outp = U.Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + enc, 180000, out code);

            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(srKey, true))
                {
                    if (k != null)
                    {
                        if (oldFreq == -999) k.DeleteValue("SystemRestorePointCreationFrequency", false);
                        else k.SetValue("SystemRestorePointCreationFrequency", oldFreq, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }

            if (code == 0) { log("✔ Punto de restauración creado correctamente."); return true; }
            log("✖ No se pudo crear el punto de restauración: " + outp.Trim());
            return false;
        }

        public static void RevertAll(Action<string> log)
        {
            string jp = Journal.PathFile;
            if (!File.Exists(jp)) { log("No hay cambios registrados para revertir."); return; }
            string[] lines = File.ReadAllLines(jp, Encoding.UTF8);
            List<string> schemes = new List<string>();
            int ok = 0, fail = 0;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                if (lines[i].Trim().Length == 0) continue;
                string[] p = lines[i].Split('\t');
                try
                {
                    switch (p[0])
                    {
                        case "V":
                            RegTool.Restore(p[1], p[2], p[3], p[4], p[5] == "1", p.Length > 6 ? p[6] : "");
                            break;
                        case "S":
                            Svc.SetStart(p[1], p[2]);
                            break;
                        case "T":
                            if (p[2] == "1") U.RunOk("schtasks.exe", "/Change /TN \"" + p[1] + "\" /Enable", 15000);
                            break;
                        case "P":
                            U.RunOk("powercfg.exe", "/setactive " + p[1], 10000);
                            break;
                        case "U":
                            schemes.Add(p[1]);
                            break;
                        case "H":
                            if (p[1] == "1") U.RunOk("powercfg.exe", "/hibernate on", 15000);
                            break;
                    }
                    ok++;
                }
                catch (Exception ex) { fail++; log("   error revirtiendo: " + ex.Message); }
            }
            foreach (string g in schemes) U.RunOk("powercfg.exe", "/delete " + g, 10000);
            try { File.Move(jp, Path.Combine(Journal.Dir, "revert_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".done")); } catch { }
            log("Reversión completada: " + ok + " cambio(s) restaurados, " + fail + " con error. Reinicia el equipo para terminar.");
        }
    }

    // ========================================================================
    //  MODO 4: Mini-Test de Rendimiento (Persistente entre reinicios)
    // ========================================================================
    class BenchResult
    {
        public string Label = "";
        public string Timestamp = "";
        public int DurationSec;
        public double AvgFps;
        public double P1Fps;
        public double AvgFrameMs;
        public int CpuScore;
        public int ProcCount;
        public long FreeRamBytes;

        static string BeforeFile { get { return Path.Combine(Journal.Dir, "bench_before.ini"); } }

        public void SaveAsBefore()
        {
            try
            {
                Directory.CreateDirectory(Journal.Dir);
                string[] lines = {
                    Timestamp,
                    DurationSec.ToString(CultureInfo.InvariantCulture),
                    AvgFps.ToString(CultureInfo.InvariantCulture),
                    P1Fps.ToString(CultureInfo.InvariantCulture),
                    AvgFrameMs.ToString(CultureInfo.InvariantCulture),
                    CpuScore.ToString(CultureInfo.InvariantCulture),
                    ProcCount.ToString(CultureInfo.InvariantCulture),
                    FreeRamBytes.ToString(CultureInfo.InvariantCulture)
                };
                File.WriteAllLines(BeforeFile, lines, Encoding.UTF8);
            }
            catch { }
        }

        public static BenchResult LoadBefore()
        {
            try
            {
                if (!File.Exists(BeforeFile)) return null;
                string[] lines = File.ReadAllLines(BeforeFile, Encoding.UTF8);
                if (lines.Length < 8) return null;
                BenchResult r = new BenchResult();
                r.Label = "ANTES";
                r.Timestamp   = lines[0];
                r.DurationSec = int.Parse(lines[1], CultureInfo.InvariantCulture);
                r.AvgFps      = double.Parse(lines[2], CultureInfo.InvariantCulture);
                r.P1Fps       = double.Parse(lines[3], CultureInfo.InvariantCulture);
                r.AvgFrameMs  = double.Parse(lines[4], CultureInfo.InvariantCulture);
                r.CpuScore    = int.Parse(lines[5], CultureInfo.InvariantCulture);
                r.ProcCount   = int.Parse(lines[6], CultureInfo.InvariantCulture);
                r.FreeRamBytes= long.Parse(lines[7], CultureInfo.InvariantCulture);
                return r;
            }
            catch { return null; }
        }

        public static void ClearSaved()
        {
            try { if (File.Exists(BeforeFile)) File.Delete(BeforeFile); } catch { }
        }
    }

    class RenderCanvas : Panel
    {
        public RenderCanvas()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    // ========================================================================
    //  Interfaz gráfica (tema oscuro)
    // ========================================================================
    static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(20, 20, 24);
        public static readonly Color Panel = Color.FromArgb(30, 30, 36);
        public static readonly Color Card = Color.FromArgb(40, 40, 48);
        public static readonly Color Accent = Color.FromArgb(0, 132, 255);
        public static readonly Color Green = Color.FromArgb(34, 168, 98);
        public static readonly Color Orange = Color.FromArgb(214, 120, 24);
        public static readonly Color Txt = Color.FromArgb(235, 235, 240);
        public static readonly Color Muted = Color.FromArgb(150, 152, 165);
        public static readonly Color Warn = Color.FromArgb(255, 188, 56);

        public static Button Btn(string text, Color back, int w)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
            b.BackColor = back; b.ForeColor = Color.White; b.Width = w; b.Height = 38;
            b.Cursor = Cursors.Hand; b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            b.Margin = new Padding(0, 0, 10, 0); b.UseVisualStyleBackColor = false;
            return b;
        }

        public static CheckBox Chk(string text, bool on)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Checked = on; c.AutoSize = true; c.ForeColor = Txt;
            c.Font = new Font("Segoe UI", 10f); c.Margin = new Padding(6, 7, 6, 7);
            return c;
        }

        public static Label Lbl(string text, float size, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = color; l.BackColor = Color.Transparent;
            l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            return l;
        }

        public static RichTextBox LogBox()
        {
            RichTextBox r = new RichTextBox();
            r.ReadOnly = true; r.BackColor = Color.FromArgb(13, 13, 17); r.ForeColor = Color.FromArgb(185, 200, 215);
            r.Font = new Font("Consolas", 9f); r.BorderStyle = BorderStyle.None; r.Dock = DockStyle.Fill;
            r.Margin = new Padding(0, 8, 0, 0); r.DetectUrls = false;
            return r;
        }

        public static TableLayoutPanel Grid(params RowStyle[] rows)
        {
            TableLayoutPanel g = new TableLayoutPanel();
            g.Dock = DockStyle.Fill; g.ColumnCount = 1;
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.RowCount = rows.Length;
            foreach (RowStyle r in rows) g.RowStyles.Add(r);
            g.BackColor = Bg; g.Padding = new Padding(14, 8, 14, 10);
            return g;
        }

        public static FlowLayoutPanel Row()
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.Dock = DockStyle.Fill; f.WrapContents = false; f.FlowDirection = FlowDirection.LeftToRight;
            f.BackColor = Bg; f.Padding = new Padding(0, 6, 0, 0);
            return f;
        }

        public static void Append(RichTextBox box, string s)
        {
            if (box.IsDisposed) return;
            if (box.InvokeRequired)
            {
                try { box.BeginInvoke((Action)delegate { Append(box, s); }); } catch { }
                return;
            }
            box.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\n");
            box.ScrollToCaret();
        }

        public static string Prompt(Form owner, string title, string label, string defVal)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false; f.MinimizeBox = false;
                f.ClientSize = new Size(420, 145);
                f.BackColor = Bg; f.ForeColor = Txt;
                f.Font = new Font("Segoe UI", 9.5f);
                f.HandleCreated += delegate
                {
                    try
                    {
                        int v = 1;
                        Native.DwmSetWindowAttribute(f.Handle, 20, ref v, 4);
                        Native.DwmSetWindowAttribute(f.Handle, 19, ref v, 4);
                    }
                    catch { }
                };

                Label l = Lbl(label, 9.5f, Txt, false);
                l.SetBounds(14, 14, 392, 24);
                TextBox tb = new TextBox();
                tb.Text = defVal ?? "";
                tb.SetBounds(14, 44, 392, 26);
                tb.BackColor = Card; tb.ForeColor = Txt; tb.BorderStyle = BorderStyle.FixedSingle;

                Button ok = Btn("Guardar", Green, 110);
                ok.SetBounds(184, 90, 110, 34);
                ok.DialogResult = DialogResult.OK;
                Button cancel = Btn("Cancelar", Card, 102);
                cancel.SetBounds(304, 90, 102, 34);
                cancel.DialogResult = DialogResult.Cancel;

                f.Controls.AddRange(new Control[] { l, tb, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog(owner) == DialogResult.OK)
                    return tb.Text.Trim();
                return null;
            }
        }
    }

    // ========================================================================
    //  Gestor de programas de inicio (compatible con Task Manager / StartupApproved)
    // ========================================================================
    class StartupItem
    {
        public string Name;
        public string Command;
        public string Scope;        // "HKCU", "HKLM", "HKLM32", "Carpeta Usuario", "Carpeta Común"
        public string Hive;         // "HKCU" o "HKLM"
        public string ApprovedKey;
        public string ValueName;
        public bool Enabled;
    }

    static class StartupMgr
    {
        const string RunSub = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32Sub = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string AppRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string AppRun32 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        const string AppFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        public static bool IsProtected(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("securityhealth") || n.Contains("windowsdefender") || n.Contains("windefend");
        }

        static bool ReadApproved(RegistryKey baseKey, string approvedSub, string valName)
        {
            try
            {
                using (RegistryKey ak = baseKey.OpenSubKey(approvedSub, false))
                {
                    if (ak == null) return true;
                    byte[] data = ak.GetValue(valName) as byte[];
                    if (data == null || data.Length < 1) return true;
                    // En StartupApproved: 0x02 / 0x06 = habilitado, 0x03 / 0x07 / impar = deshabilitado
                    return (data[0] & 1) == 0;
                }
            }
            catch { return true; }
        }

        static void ScanReg(List<StartupItem> list, string hive, string runSub, string approvedSub, string scope)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey rk = b.OpenSubKey(runSub, false))
                {
                    if (rk == null) return;
                    foreach (string name in rk.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        string cmd = Convert.ToString(rk.GetValue(name) ?? "").Trim();
                        StartupItem it = new StartupItem();
                        it.Name = name;
                        it.Command = cmd;
                        it.Scope = scope;
                        it.Hive = hive;
                        it.ApprovedKey = approvedSub;
                        it.ValueName = name;
                        it.Enabled = ReadApproved(b, approvedSub, name);
                        list.Add(it);
                    }
                }
            }
            catch { }
        }

        static void ScanFolder(List<StartupItem> list, Environment.SpecialFolder folder, string hive, string scope)
        {
            try
            {
                string dir = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                using (RegistryKey b = RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64))
                {
                    foreach (string f in Directory.GetFiles(dir))
                    {
                        string fn = Path.GetFileName(f);
                        if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        StartupItem it = new StartupItem();
                        it.Name = Path.GetFileNameWithoutExtension(f);
                        it.Command = f;
                        it.Scope = scope;
                        it.Hive = hive;
                        it.ApprovedKey = AppFolder;
                        it.ValueName = fn;
                        it.Enabled = ReadApproved(b, AppFolder, fn);
                        list.Add(it);
                    }
                }
            }
            catch { }
        }

        public static List<StartupItem> Scan()
        {
            List<StartupItem> list = new List<StartupItem>();
            ScanReg(list, "HKCU", RunSub, AppRun, "HKCU (Usuario)");
            ScanReg(list, "HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "HKLM (Sistema 64)");
            ScanReg(list, "HKLM", Run32Sub, AppRun32, "HKLM (Sistema 32)");
            ScanFolder(list, Environment.SpecialFolder.Startup, "HKCU", "Carpeta Inicio (Usuario)");
            ScanFolder(list, Environment.SpecialFolder.CommonStartup, "HKLM", "Carpeta Inicio (Común)");
            list.Sort(delegate(StartupItem a, StartupItem b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        public static bool SetEnabled(StartupItem it, bool enable, out string err)
        {
            err = "";
            if (!enable && IsProtected(it.Name))
            {
                err = "Elemento protegido del sistema (Windows Security).";
                return false;
            }
            try
            {
                byte[] val = new byte[12];
                if (enable)
                {
                    val[0] = 2;
                }
                else
                {
                    val[0] = 3;
                    byte[] ft = BitConverter.GetBytes(DateTime.Now.ToFileTime());
                    Array.Copy(ft, 0, val, 4, 8);
                }
                using (RegistryKey b = RegistryKey.OpenBaseKey(it.Hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey ak = b.CreateSubKey(it.ApprovedKey))
                {
                    ak.SetValue(it.ValueName, val, RegistryValueKind.Binary);
                }
                it.Enabled = enable;
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }
    }

    class StartupDialog : Form
    {
        ListView lv;
        Button btnEn, btnDis, btnRef, btnClose;
        Label info;
        Action<string> logCb;

        public StartupDialog(Action<string> log)
        {
            logCb = log;
            Text = "ApexWin · Gestor de Programas de Inicio";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(860, 500);
            MinimumSize = new Size(720, 420);
            BackColor = Ui.Bg; ForeColor = Ui.Txt;
            Font = new Font("Segoe UI", 9.5f);

            TableLayoutPanel root = Ui.Grid(
                new RowStyle(SizeType.Absolute, 36),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 50)
            );

            info = Ui.Lbl("Desactivar entradas usa StartupApproved de Windows (compatible con el Administrador de tareas y 100% reversible).", 9.2f, Ui.Muted, false);
            info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(info, 0, 0);

            lv = new ListView();
            lv.Dock = DockStyle.Fill; lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false;
            lv.MultiSelect = false; lv.BackColor = Ui.Panel; lv.ForeColor = Ui.Txt; lv.BorderStyle = BorderStyle.None;
            lv.Font = new Font("Segoe UI", 9.5f); lv.OwnerDraw = true;
            lv.Columns.Add("Programa", 190);
            lv.Columns.Add("Estado", 95);
            lv.Columns.Add("Ubicación", 160);
            lv.Columns.Add("Comando / Ruta", 380);
            lv.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (SolidBrush bg = new SolidBrush(Ui.Card)) e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen border = new Pen(Ui.Bg)) e.Graphics.DrawLine(border, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, new Font("Segoe UI", 9f, FontStyle.Bold),
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    Ui.Txt, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            lv.DrawItem += delegate { };
            lv.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                bool sel = e.Item.Selected;
                using (SolidBrush bg = new SolidBrush(sel ? Ui.Accent : Ui.Panel)) e.Graphics.FillRectangle(bg, e.Bounds);
                StartupItem it = e.Item.Tag as StartupItem;
                Color fg = Ui.Txt;
                if (sel) fg = Color.White;
                else if (e.ColumnIndex == 1 && it != null) fg = it.Enabled ? Color.FromArgb(90, 210, 140) : Ui.Warn;
                else if (e.ColumnIndex >= 2) fg = Ui.Muted;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lv.SizeChanged += delegate
            {
                if (lv.Columns.Count >= 4 && lv.ClientSize.Width > 500)
                {
                    int fixedW = lv.Columns[0].Width + lv.Columns[1].Width + lv.Columns[2].Width;
                    lv.Columns[3].Width = Math.Max(180, lv.ClientSize.Width - fixedW);
                }
            };
            root.Controls.Add(lv, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnEn = Ui.Btn("✔ Activar", Ui.Green, 130);
            btnDis = Ui.Btn("✖ Desactivar", Ui.Orange, 140);
            btnRef = Ui.Btn("Actualizar", Ui.Card, 120);
            btnClose = Ui.Btn("Cerrar", Ui.Card, 110);
            row.Controls.Add(btnEn); row.Controls.Add(btnDis); row.Controls.Add(btnRef); row.Controls.Add(btnClose);
            root.Controls.Add(row, 0, 2);
            Controls.Add(root);

            btnEn.Click += delegate { Toggle(true); };
            btnDis.Click += delegate { Toggle(false); };
            btnRef.Click += delegate { Reload(); };
            btnClose.Click += delegate { Close(); };
            Reload();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int v = 1;
                Native.DwmSetWindowAttribute(Handle, 20, ref v, 4);
                Native.DwmSetWindowAttribute(Handle, 19, ref v, 4);
            }
            catch { }
        }

        void Reload()
        {
            lv.Items.Clear();
            foreach (StartupItem it in StartupMgr.Scan())
            {
                ListViewItem lvi = new ListViewItem(new string[] { it.Name, it.Enabled ? "Activo" : "Desactivado", it.Scope, it.Command });
                lvi.Tag = it;
                lv.Items.Add(lvi);
            }
        }

        void Toggle(bool enable)
        {
            if (lv.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Selecciona una entrada de la lista.", "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            StartupItem it = lv.SelectedItems[0].Tag as StartupItem;
            if (it == null) return;
            string err;
            if (!StartupMgr.SetEnabled(it, enable, out err))
            {
                MessageBox.Show(this, "No se pudo modificar «" + it.Name + "»:\n" + err, "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            lv.SelectedItems[0].SubItems[1].Text = it.Enabled ? "Activo" : "Desactivado";
            lv.Invalidate();
            if (logCb != null) logCb("Inicio [" + it.Name + "]: " + (enable ? "Activado" : "Desactivado"));
        }
    }

    class MainForm : Form
    {
        HardwareInfo hw = new HardwareInfo();
        List<ProcEntry> entries = Config.Load();
        List<Tweak> tweaks = BaseOpt.Build();

        Control[] pages = new Control[5];
        Button[] nav = new Button[5];
        Label status, banner, lblRestore, lblReport;
        RichTextBox log1, log2, log3, log4;
        Button btnUpdate;
        UpdateInfo updateInfo;
        Button btnRestore, btnApply, btnRevert, btnAll;
        Button btnScan, btnBrowseGame, btnDelGame, btnShortcut, btnPlay, btnAdd, btnDelProc;
        Button btnDaily, btnMonthly, btnRun, btnTrim, btnStartup;
        Button btnBenchBefore, btnBenchAfter, btnBenchStop, btnBenchCsv, btnBenchReset;
        Button btnReAudit;
        FlowLayoutPanel auditPanel;
        ComboBox cmbBenchSec;
        Label lblBeforeStats, lblAfterStats, lblDiffStats;
        RenderCanvas benchCanvas;
        BenchResult resBefore, resAfter;
        readonly object benchLock = new object();
        float[] partX, partY, partVx, partVy;
        Color[] partCol;
        SolidBrush[] partBrushes;
        Pen[] partPens;
        double liveFps;
        int benchPhase, benchSecLeft;
        volatile bool benchCancel, benchRunning;

        ListView gameList;
        CheckedListBox wl;
        TextBox txtAdd;
        CheckBox[] ph = new CheckBox[6];
        CheckBox chkRelaunch;
        ToolTip tip = new ToolTip();
        bool busy, restoreOk, warnShown, scanned, loadingList, audited;
        int current = 0;

        public MainForm()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "ApexWin Optimizer & Launcher v" + Updater.CurrentVersion;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1080, 760);
            MinimumSize = new Size(960, 680);
            BackColor = Ui.Bg; ForeColor = Ui.Txt;
            Font = new Font("Segoe UI", 9.5f);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill; root.ColumnCount = 1; root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.BackColor = Ui.Bg;

            TableLayoutPanel head = new TableLayoutPanel();
            head.Dock = DockStyle.Fill; head.ColumnCount = 3; head.RowCount = 1; head.BackColor = Ui.Bg;
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
            Label title = Ui.Lbl("APEXWIN  ·  Optimizer & Launcher  v" + Updater.CurrentVersion, 14.5f, Ui.Txt, true);
            title.UseMnemonic = false;
            title.Dock = DockStyle.Fill; title.TextAlign = ContentAlignment.MiddleLeft; title.Padding = new Padding(14, 0, 0, 0);

            btnUpdate = Ui.Btn("⬇ Actualizar", Ui.Green, 195);
            btnUpdate.Height = 32;
            btnUpdate.Visible = false;
            btnUpdate.Margin = new Padding(0, 8, 8, 8);
            btnUpdate.Click += delegate { PerformUpdate(); };

            bool admin = U.IsAdmin();
            head.Controls.Add(title, 0, 0);
            head.Controls.Add(btnUpdate, 1, 0);
            if (admin)
            {
                Label adm = Ui.Lbl("✔ Ejecutando como Administrador", 9f, Color.FromArgb(90, 210, 140), true);
                adm.Dock = DockStyle.Fill; adm.TextAlign = ContentAlignment.MiddleRight; adm.Padding = new Padding(0, 0, 14, 0);
                head.Controls.Add(adm, 2, 0);
            }
            else
            {
                Button btnElev = Ui.Btn("✖ Sin Admin — Reiniciar como Admin", Color.FromArgb(180, 50, 50), 245);
                btnElev.Height = 30;
                btnElev.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                btnElev.Margin = new Padding(0, 9, 14, 0);
                btnElev.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                btnElev.Click += delegate
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                        psi.Verb = "runas";
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        Application.Exit();
                    }
                    catch { }
                };
                head.Controls.Add(btnElev, 2, 0);
            }
            root.Controls.Add(head, 0, 0);

            TableLayoutPanel navPanel = new TableLayoutPanel();
            navPanel.Dock = DockStyle.Fill; navPanel.ColumnCount = 5; navPanel.RowCount = 1; navPanel.BackColor = Ui.Bg;
            navPanel.Padding = new Padding(14, 0, 14, 4);
            for (int i = 0; i < 5; i++) navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            string[] navText = {
                "1 · Optimización Base",
                "2 · Lanzador One-Shot",
                "3 · Mantenimiento",
                "4 · Mini-Test FPS",
                "5 · Auditoría HW"
            };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = navText[i]; b.Dock = DockStyle.Fill; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
                b.ForeColor = Color.White; b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold); b.Cursor = Cursors.Hand;
                b.Margin = new Padding(0, 0, 6, 0); b.UseVisualStyleBackColor = false;
                b.Click += delegate { ShowPage(idx); };
                nav[i] = b;
                navPanel.Controls.Add(b, i, 0);
            }
            root.Controls.Add(navPanel, 0, 1);

            Panel content = new Panel();
            content.Dock = DockStyle.Fill; content.BackColor = Ui.Bg;
            pages[0] = BuildPage1(); pages[1] = BuildPage2(); pages[2] = BuildPage3(); pages[3] = BuildPage4(); pages[4] = BuildPage5();
            foreach (Control c in pages) content.Controls.Add(c);
            root.Controls.Add(content, 0, 2);

            status = new Label();
            status.Dock = DockStyle.Fill; status.BackColor = Ui.Panel; status.ForeColor = Ui.Muted;
            status.TextAlign = ContentAlignment.MiddleLeft; status.Padding = new Padding(14, 0, 14, 0);
            status.AutoEllipsis = true; status.Font = new Font("Segoe UI", 9f);
            status.Text = hw.Summary();
            root.Controls.Add(status, 0, 3);

            Controls.Add(root);
            LoadSavedBench();
            ShowPage(0);
            RefreshButtons();

            Shown += delegate { StartDetect(); CheckUpdatesAsync(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (benchRunning) { benchCancel = true; return; }
                if (busy)
                {
                    if (MessageBox.Show(this, "Hay una operación en curso. ¿Seguro que quieres cerrar ApexWin ahora?",
                        "ApexWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        e.Cancel = true;
                }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int v = 1;
                Native.DwmSetWindowAttribute(Handle, 20, ref v, 4);
                Native.DwmSetWindowAttribute(Handle, 19, ref v, 4);
            }
            catch { }
        }

        void CheckUpdatesAsync()
        {
            Thread t = new Thread(delegate()
            {
                UpdateInfo inf = Updater.Check();
                if (inf != null && inf.HasUpdate)
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            updateInfo = inf;
                            btnUpdate.Text = "⬇ Actualizar a " + inf.LatestTag;
                            btnUpdate.Visible = true;
                        });
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void PerformUpdate()
        {
            if (updateInfo == null || !updateInfo.HasUpdate || busy) return;
            if (MessageBox.Show(this, "Se descargará la versión " + updateInfo.LatestTag + " desde GitHub, se verificará su SHA256 y ApexWin se reiniciará automáticamente.\n\n¿Actualizar ahora?",
                "Actualización disponible", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            btnUpdate.Enabled = false;
            btnUpdate.Text = "Descargando...";
            Thread t = new Thread(delegate()
            {
                try { Updater.DownloadAndRestart(updateInfo.DownloadUrl, updateInfo.Sha256Url); }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            btnUpdate.Enabled = true;
                            btnUpdate.Text = "⬇ Actualizar a " + updateInfo.LatestTag;
                            MessageBox.Show(this, "No se pudo actualizar: " + ex.Message, "Error de actualización", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ShowPage(int i)
        {
            current = i;
            for (int k = 0; k < 5; k++)
            {
                pages[k].Visible = (k == i);
                nav[k].BackColor = (k == i) ? Ui.Accent : Ui.Card;
            }
            if (i == 0) MaybeWarn();
            if (i == 1 && !scanned) StartScan();
            if (i == 4 && !audited) RunAuditAsync();
        }

        void StartDetect()
        {
            Thread t = new Thread(delegate()
            {
                HardwareInfo h = Hw.Detect();
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        hw = h;
                        status.Text = hw.Summary();
                        ApplyProtections();
                        if (current == 0) MaybeWarn();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        bool IsBlocked(Tweak t)
        {
            return hw.Ready && ((hw.Modded && t.BlockModded) || (hw.Notebook && t.BlockNotebook));
        }

        void ApplyProtections()
        {
            string msg;
            Color col;
            if (hw.Modded && hw.Notebook)
            {
                msg = "⚠  Windows MODIFICADO (" + hw.ModName + ") en una NOTEBOOK con batería. Ya está optimizado: telemetría, servicios, plan Ultimate Performance e hibernación están BLOQUEADOS para evitar conflictos.";
                col = Ui.Warn;
            }
            else if (hw.Modded)
            {
                msg = "⚠  Windows MODIFICADO detectado (" + hw.ModName + "). Este sistema ya está optimizado: los ajustes de telemetría, servicios, plan de energía e hibernación están BLOQUEADOS para no romperlo.";
                col = Ui.Warn;
            }
            else if (hw.Notebook)
            {
                msg = "⚠  NOTEBOOK con batería detectada: el plan Ultimate Performance y la desactivación de hibernación están BLOQUEADOS (reducen la autonomía y pueden recalentar el equipo).";
                col = Ui.Warn;
            }
            else
            {
                msg = "✔  Windows estándar en equipo de escritorio: todos los ajustes están disponibles. Crea primero el punto de restauración.";
                col = Color.FromArgb(90, 210, 140);
            }
            banner.Text = msg; banner.ForeColor = col;

            foreach (Tweak t in tweaks)
            {
                if (IsBlocked(t))
                {
                    t.Box.Checked = false; t.Box.Enabled = false;
                    t.Box.Text = t.Num + ".  " + t.Title + "   [BLOQUEADO]";
                    t.Box.ForeColor = Ui.Muted;
                }
            }
            RefreshTweakStates();
        }

        void RefreshTweakStates()
        {
            foreach (Tweak t in tweaks)
            {
                if (t.Box == null || IsBlocked(t)) continue;
                bool applied = false;
                try { if (t.Check != null) applied = t.Check(); } catch { }
                t.Applied = applied;
                t.Box.Text = t.Num + ".  " + t.Title + (applied ? "   [✔ Aplicado]" : "   [Pendiente]");
                t.Box.ForeColor = applied ? Color.FromArgb(110, 215, 150) : Ui.Txt;
                if (applied) t.Box.Checked = false;
            }
        }

        void MaybeWarn()
        {
            if (warnShown || !hw.Ready) return;
            if (hw.Modded || hw.Notebook)
            {
                warnShown = true;
                MessageBox.Show(this, banner.Text + "\n\nLos ajustes peligrosos se han bloqueado automáticamente.",
                    "ApexWin - Protección inteligente", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void RefreshButtons()
        {
            if (btnRestore == null) return;
            btnRestore.Enabled = !busy;
            btnApply.Enabled = !busy && restoreOk;
            btnRevert.Enabled = !busy && Journal.Exists();
            btnAll.Enabled = !busy;
            btnScan.Enabled = !busy;
            btnBrowseGame.Enabled = !busy;
            btnDelGame.Enabled = !busy;
            btnShortcut.Enabled = !busy;
            btnPlay.Enabled = !busy;
            btnAdd.Enabled = !busy;
            if (btnDelProc != null) btnDelProc.Enabled = !busy;
            btnDaily.Enabled = !busy;
            btnMonthly.Enabled = !busy;
            btnRun.Enabled = !busy;
            if (btnTrim != null) btnTrim.Enabled = !busy;
            if (btnStartup != null) btnStartup.Enabled = !busy;
            if (btnBenchBefore != null) btnBenchBefore.Enabled = !busy;
            if (btnBenchAfter != null) btnBenchAfter.Enabled = !busy;
            if (btnBenchStop != null) btnBenchStop.Enabled = benchRunning;
            if (btnBenchCsv != null) btnBenchCsv.Enabled = !busy && (resBefore != null || resAfter != null);
            if (btnBenchReset != null) btnBenchReset.Enabled = !busy;
            if (cmbBenchSec != null) cmbBenchSec.Enabled = !busy;
            foreach (Button b in new Button[] { btnRestore, btnApply, btnRevert, btnAll, btnScan, btnBrowseGame, btnDelGame, btnShortcut, btnPlay, btnAdd, btnDelProc, btnDaily, btnMonthly, btnRun, btnTrim, btnStartup, btnBenchBefore, btnBenchAfter, btnBenchStop, btnBenchCsv, btnBenchReset })
                if (b != null) b.Cursor = b.Enabled ? Cursors.Hand : Cursors.Default;
        }

        void RunAsync(RichTextBox box, Action<Action<string>> work, Action done)
        {
            if (busy) return;
            busy = true;
            RefreshButtons();
            Action<string> log = delegate(string s) { Ui.Append(box, s); };
            Thread t = new Thread(delegate()
            {
                try { work(log); }
                catch (Exception ex) { log("ERROR: " + ex.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        busy = false;
                        RefreshButtons();
                        if (done != null) done();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------
        //  PÁGINA 1: Optimización base
        // ------------------------------------------------------------------
        Control BuildPage1()
        {
            TableLayoutPanel g = Ui.Grid(new RowStyle(SizeType.Absolute, 54), new RowStyle(SizeType.Percent, 100),
                                         new RowStyle(SizeType.Absolute, 50), new RowStyle(SizeType.Absolute, 135));
            banner = new Label();
            banner.Dock = DockStyle.Fill; banner.BackColor = Ui.Card; banner.ForeColor = Ui.Muted;
            banner.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold); banner.Padding = new Padding(12, 6, 12, 6);
            banner.TextAlign = ContentAlignment.MiddleLeft;
            banner.Text = "Analizando el sistema...";
            g.Controls.Add(banner, 0, 0);

            FlowLayoutPanel list = new FlowLayoutPanel();
            list.Dock = DockStyle.Fill; list.FlowDirection = FlowDirection.TopDown; list.WrapContents = false;
            list.AutoScroll = true; list.BackColor = Ui.Panel; list.Margin = new Padding(0, 8, 0, 0); list.Padding = new Padding(8);

            lblRestore = Ui.Lbl("1.  Punto de restauración + backup del registro  —  OBLIGATORIO antes de aplicar (botón de abajo)   [pendiente]", 10f, Ui.Warn, true);
            lblRestore.AutoSize = true; lblRestore.Margin = new Padding(6, 8, 6, 8);
            list.Controls.Add(lblRestore);

            foreach (Tweak t in tweaks)
            {
                CheckBox c = Ui.Chk(t.Num + ".  " + t.Title, t.DefaultOn);
                c.Margin = new Padding(6, 4, 6, 4);
                tip.SetToolTip(c, t.Tip);
                t.Box = c;
                list.Controls.Add(c);
            }
            g.Controls.Add(list, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnRestore = Ui.Btn("Crear Punto de Restauración", Ui.Accent, 230);
            btnApply = Ui.Btn("Aplicar seleccionados", Ui.Green, 190);
            btnRevert = Ui.Btn("Revertir Cambios", Ui.Orange, 160);
            btnAll = Ui.Btn("Marcar / desmarcar todo", Ui.Card, 190);
            row.Controls.Add(btnRestore); row.Controls.Add(btnApply); row.Controls.Add(btnRevert); row.Controls.Add(btnAll);
            g.Controls.Add(row, 0, 2);

            log1 = Ui.LogBox();
            g.Controls.Add(log1, 0, 3);

            btnRestore.Click += delegate
            {
                RunAsync(log1, delegate(Action<string> log) { restoreOk = BaseOpt.CreateRestorePoint(log); },
                    delegate
                    {
                        lblRestore.Text = restoreOk ? "1.  Punto de restauración + backup del registro   [✔ CREADO - ya puedes aplicar]" : "1.  Punto de restauración + backup del registro  —  OBLIGATORIO antes de aplicar   [falló, reintenta]";
                        lblRestore.ForeColor = restoreOk ? Color.FromArgb(90, 210, 140) : Ui.Warn;
                        RefreshButtons();
                    });
            };
            btnApply.Click += delegate { OnApply(); };
            btnRevert.Click += delegate
            {
                if (MessageBox.Show(this, "Se revertirán TODOS los cambios hechos por ApexWin (registro, servicios, tareas, energía).\n\n¿Continuar?",
                    "Revertir cambios", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                RunAsync(log1, delegate(Action<string> log) { BaseOpt.RevertAll(log); }, delegate { RefreshTweakStates(); });
            };
            btnAll.Click += delegate
            {
                bool anyOff = false;
                foreach (Tweak t in tweaks) if (t.Box.Enabled && !t.Applied && !t.Box.Checked) anyOff = true;
                foreach (Tweak t in tweaks) if (t.Box.Enabled && !t.Applied) t.Box.Checked = anyOff;
            };
            return g;
        }

        void OnApply()
        {
            if (!restoreOk)
            {
                MessageBox.Show(this, "Primero debes crear el Punto de Restauración.", "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<Tweak> sel = new List<Tweak>();
            foreach (Tweak t in tweaks) if (t.Box.Checked && !IsBlocked(t)) sel.Add(t);
            if (sel.Count == 0) { MessageBox.Show(this, "No hay ajustes seleccionados.", "ApexWin"); return; }
            if (MessageBox.Show(this, "Se aplicarán " + sel.Count + " ajuste(s). Podrás deshacerlos con «Revertir Cambios».\n\n¿Continuar?",
                "Aplicar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            RunAsync(log1, delegate(Action<string> log)
            {
                foreach (Tweak t in sel)
                {
                    log("Aplicando " + t.Num + ": " + t.Title);
                    try { t.Run(log); }
                    catch (Exception ex) { log("   ERROR: " + ex.Message); }
                }
                log("Listo. Reinicia el equipo para aplicar todos los cambios.");
            }, delegate { RefreshTweakStates(); });
        }

        // ------------------------------------------------------------------
        //  PÁGINA 2: Lanzador One-Shot
        // ------------------------------------------------------------------
        Control BuildPage2()
        {
            TableLayoutPanel g = Ui.Grid(new RowStyle(SizeType.Absolute, 46), new RowStyle(SizeType.Percent, 100),
                                         new RowStyle(SizeType.Absolute, 52), new RowStyle(SizeType.Absolute, 150));
            Label d = Ui.Lbl("Elige un juego (o agrega cualquier .exe manualmente) y pulsa «Limpiar y Jugar»: cierra 100+ apps y otros juegos abiertos, limpia %TEMP%, Standby List y DNS, abre el juego y ApexWin se autocierra.", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            TableLayoutPanel center = new TableLayoutPanel();
            center.Dock = DockStyle.Fill; center.ColumnCount = 2; center.RowCount = 1; center.BackColor = Ui.Bg;
            center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

            gameList = new ListView();
            gameList.Dock = DockStyle.Fill; gameList.View = View.Details; gameList.FullRowSelect = true; gameList.HideSelection = false;
            gameList.MultiSelect = false; gameList.BackColor = Ui.Panel; gameList.ForeColor = Ui.Txt; gameList.BorderStyle = BorderStyle.None;
            gameList.Font = new Font("Segoe UI", 10f); gameList.Margin = new Padding(0, 0, 8, 0);
            gameList.OwnerDraw = true;
            gameList.Columns.Add("Juego", 360);
            gameList.Columns.Add("Origen", 100);
            gameList.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (SolidBrush bg = new SolidBrush(Ui.Card)) e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen border = new Pen(Ui.Bg)) e.Graphics.DrawLine(border, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    Ui.Txt, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            gameList.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { };
            gameList.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                bool sel = e.Item.Selected;
                using (SolidBrush bg = new SolidBrush(sel ? Ui.Accent : Ui.Panel)) e.Graphics.FillRectangle(bg, e.Bounds);
                Color fg = sel ? Color.White : (e.ColumnIndex == 1 ? Ui.Muted : Ui.Txt);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, gameList.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            gameList.SizeChanged += delegate
            {
                if (gameList.Columns.Count >= 2 && gameList.ClientSize.Width > 180)
                {
                    int wOrig = 100;
                    gameList.Columns[1].Width = wOrig;
                    gameList.Columns[0].Width = Math.Max(150, gameList.ClientSize.Width - wOrig);
                }
            };
            center.Controls.Add(gameList, 0, 0);

            TableLayoutPanel right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill; right.ColumnCount = 1; right.RowCount = 3; right.BackColor = Ui.Bg;
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            Label wlh = Ui.Lbl("Lista Blanca  (tildado = se conserva abierto; destildado = se cierra al jugar)", 9f, Ui.Muted, true);
            wlh.Dock = DockStyle.Fill; wlh.TextAlign = ContentAlignment.MiddleLeft;
            right.Controls.Add(wlh, 0, 0);

            wl = new CheckedListBox();
            wl.Dock = DockStyle.Fill; wl.BackColor = Ui.Panel; wl.ForeColor = Ui.Txt; wl.BorderStyle = BorderStyle.None;
            wl.CheckOnClick = true; wl.Font = new Font("Segoe UI", 10f);
            wl.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (loadingList) return;
                ProcEntry pe = wl.Items[e.Index] as ProcEntry;
                if (pe == null) return;
                pe.Keep = (e.NewValue == CheckState.Checked);
                Config.Save(entries);
            };
            right.Controls.Add(wl, 0, 1);

            TableLayoutPanel add = new TableLayoutPanel();
            add.Dock = DockStyle.Fill; add.ColumnCount = 3; add.RowCount = 1; add.BackColor = Ui.Bg;
            add.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            add.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            add.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            txtAdd = new TextBox();
            txtAdd.Dock = DockStyle.Fill; txtAdd.BackColor = Ui.Card; txtAdd.ForeColor = Ui.Txt; txtAdd.BorderStyle = BorderStyle.FixedSingle;
            txtAdd.Font = new Font("Segoe UI", 10f); txtAdd.Margin = new Padding(0, 6, 6, 0);
            tip.SetToolTip(txtAdd, "Nombre del proceso (sin .exe) a cerrar durante el modo limpio");
            btnAdd = Ui.Btn("+ Añadir", Ui.Card, 90);
            btnAdd.Margin = new Padding(0, 4, 6, 0);
            btnDelProc = Ui.Btn("Quitar", Ui.Card, 82);
            btnDelProc.Margin = new Padding(0, 4, 0, 0);
            tip.SetToolTip(btnDelProc, "Quita un proceso personalizado seleccionado en la lista");
            add.Controls.Add(txtAdd, 0, 0); add.Controls.Add(btnAdd, 1, 0); add.Controls.Add(btnDelProc, 2, 0);
            right.Controls.Add(add, 0, 2);
            center.Controls.Add(right, 1, 0);
            g.Controls.Add(center, 0, 1);
            ReloadWhitelist();

            FlowLayoutPanel row = Ui.Row();
            btnScan = Ui.Btn("Escanear", Ui.Card, 105);
            btnBrowseGame = Ui.Btn("+ Agregar .exe", Ui.Card, 145);
            btnDelGame = Ui.Btn("Quitar manual", Ui.Card, 130);
            btnShortcut = Ui.Btn("Crear Acceso Directo", Ui.Accent, 195);
            btnPlay = Ui.Btn("▶  Limpiar y Jugar", Ui.Green, 175);
            row.Controls.Add(btnScan);
            row.Controls.Add(btnBrowseGame);
            row.Controls.Add(btnDelGame);
            row.Controls.Add(btnShortcut);
            row.Controls.Add(btnPlay);
            g.Controls.Add(row, 0, 2);

            log2 = Ui.LogBox();
            g.Controls.Add(log2, 0, 3);

            btnScan.Click += delegate { StartScan(); };
            btnBrowseGame.Click += delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Seleccionar ejecutable del juego (.exe)";
                    ofd.Filter = "Ejecutables (*.exe)|*.exe";
                    ofd.CheckFileExists = true;
                    if (ofd.ShowDialog(this) != DialogResult.OK) return;
                    string defName = Path.GetFileNameWithoutExtension(ofd.FileName);
                    string name = Ui.Prompt(this, "Agregar juego manualmente", "Nombre del juego para la lista y acceso directo:", defName);
                    if (string.IsNullOrEmpty(name)) return;
                    GameInfo gi = new GameInfo();
                    gi.Name = name;
                    gi.Launcher = "Manual";
                    gi.Target = ofd.FileName;
                    gi.Args = "";
                    gi.IsCustom = true;
                    Games.AddCustom(gi);
                    Ui.Append(log2, "Juego manual agregado: " + gi.Name + " (" + gi.Target + ")");
                    StartScan();
                }
            };
            btnDelGame.Click += delegate
            {
                GameInfo gi = SelectedGame();
                if (gi == null) return;
                if (!gi.IsCustom)
                {
                    MessageBox.Show(this, "Solo puedes quitar juegos agregados manualmente (los de Steam/Epic/Riot se detectan de forma automática).",
                        "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Games.RemoveCustom(gi);
                Ui.Append(log2, "Juego manual quitado: " + gi.Name);
                StartScan();
            };
            btnAdd.Click += delegate
            {
                string n = txtAdd.Text.Trim();
                if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                if (n.Length == 0) return;
                if (Procs.IsCritical(n)) { MessageBox.Show(this, "«" + n + "» es un proceso crítico del sistema y no se puede añadir.", "ApexWin"); return; }
                foreach (ProcEntry e in entries) if (e.Key.Equals(n, StringComparison.OrdinalIgnoreCase)) { txtAdd.Clear(); return; }
                ProcEntry ne = new ProcEntry(n, new string[] { n }, false, "");
                ne.Custom = true;
                entries.Add(ne);
                Config.Save(entries);
                ReloadWhitelist();
                txtAdd.Clear();
            };
            btnDelProc.Click += delegate
            {
                ProcEntry sel = wl.SelectedItem as ProcEntry;
                if (sel == null || !sel.Custom)
                {
                    MessageBox.Show(this, "Selecciona un proceso «(personalizado)» de la Lista Blanca para quitarlo.",
                        "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                entries.Remove(sel);
                Config.Save(entries);
                ReloadWhitelist();
            };
            btnShortcut.Click += delegate
            {
                GameInfo gi = SelectedGame();
                if (gi == null) return;
                try
                {
                    string p = Games.CreateDesktopShortcut(gi);
                    Ui.Append(log2, "Acceso directo creado: " + p);
                    Ui.Append(log2, "Al abrirlo se limpia la PC, cierra apps/juegos de fondo, abre «" + gi.Name + "» y ApexWin se cierra solo.");
                }
                catch (Exception ex) { Ui.Append(log2, "ERROR creando acceso directo: " + ex.Message); }
            };
            btnPlay.Click += delegate
            {
                GameInfo gi = SelectedGame();
                if (gi == null) return;
                if (MessageBox.Show(this, "Se cerrarán navegadores, launchers secundarios, otros juegos abiertos y apps pesadas (salvo la Lista Blanca).\nGuarda tu trabajo antes de continuar.\n\n¿Limpiar y lanzar «" + gi.Name + "»?",
                    "Limpiar y Jugar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                List<ProcEntry> snap = new List<ProcEntry>(entries);
                RunAsync(log2, delegate(Action<string> log)
                {
                    OneShot.Run(gi, snap, log);
                    Thread.Sleep(600);
                    Environment.Exit(0);
                }, null);
            };
            return g;
        }

        GameInfo SelectedGame()
        {
            if (gameList.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Selecciona un juego de la lista.", "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            return gameList.SelectedItems[0].Tag as GameInfo;
        }

        void ReloadWhitelist()
        {
            loadingList = true;
            wl.Items.Clear();
            foreach (ProcEntry e in entries) wl.Items.Add(e, e.Keep);
            loadingList = false;
        }

        void StartScan()
        {
            if (busy) return;
            scanned = true;
            if (log2 != null) Ui.Append(log2, "Escaneando Steam, Epic, Riot, EA, Ubisoft, Battle.net, GOG y juegos manuales...");
            Thread t = new Thread(delegate()
            {
                List<GameInfo> found = Games.Scan();
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        gameList.Items.Clear();
                        foreach (GameInfo gi in found)
                        {
                            ListViewItem it = new ListViewItem(new string[] { gi.Name, gi.Launcher });
                            it.Tag = gi;
                            gameList.Items.Add(it);
                        }
                        Ui.Append(log2, found.Count + " juego(s) listo(s).");
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------
        //  PÁGINA 3: Mantenimiento profundo
        // ------------------------------------------------------------------
        Control BuildPage3()
        {
            TableLayoutPanel g = Ui.Grid(new RowStyle(SizeType.Absolute, 46), new RowStyle(SizeType.Percent, 100),
                                         new RowStyle(SizeType.Absolute, 52), new RowStyle(SizeType.Absolute, 220));
            Label d = Ui.Lbl("Limpieza segura: NO toca servicios, registro, BCDEDIT, mitigaciones, planes de energía, DISM ni SFC (compatible con ReviOS, AtlasOS y Windows estándar).", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            FlowLayoutPanel list = new FlowLayoutPanel();
            list.Dock = DockStyle.Fill; list.FlowDirection = FlowDirection.TopDown; list.WrapContents = false;
            list.AutoScroll = true; list.BackColor = Ui.Panel; list.Margin = new Padding(0, 8, 0, 0); list.Padding = new Padding(8);
            string[] txt = {
                "1.  Cerrar procesos que bloquean cachés (Steam con -shutdown, Discord, navegadores, G HUB)",
                "2.  Limpieza profunda de temporales (Temp, dumps, WER, logs >7 días, SoftwareDistribution\\Download)",
                "3.  Caché de Shaders (D3DSCache, AMD, NVIDIA)  —  solo Limpieza Mensual",
                "4.  Caché web de Steam y Discord (protege userdata, cfg, autoexec, cookies y sesiones)",
                "5.  Purga de Standby List de RAM (antes/después) + vaciar Papelera de reciclaje",
                "6.  Caché DNS + tabla ARP + test de ping a 1.1.1.1"
            };
            for (int i = 0; i < 6; i++)
            {
                ph[i] = Ui.Chk(txt[i], i != 2);
                list.Controls.Add(ph[i]);
            }
            chkRelaunch = Ui.Chk("Relanzar las aplicaciones cerradas al terminar (sin privilegios de administrador)", true);
            list.Controls.Add(chkRelaunch);
            g.Controls.Add(list, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnDaily = Ui.Btn("Limpieza Diaria", Ui.Accent, 142);
            btnMonthly = Ui.Btn("Limpieza Mensual (+Shaders)", Ui.Orange, 215);
            btnRun = Ui.Btn("Ejecutar marcadas", Ui.Card, 145);
            btnTrim = Ui.Btn("Chequear TRIM SSD", Ui.Card, 148);
            btnStartup = Ui.Btn("Programas de Inicio", Ui.Card, 155);
            lblReport = Ui.Lbl("", 10f, Color.FromArgb(90, 210, 140), true);
            lblReport.AutoSize = true; lblReport.Margin = new Padding(6, 9, 0, 0);
            row.Controls.Add(btnDaily); row.Controls.Add(btnMonthly); row.Controls.Add(btnRun); row.Controls.Add(btnTrim); row.Controls.Add(btnStartup); row.Controls.Add(lblReport);
            g.Controls.Add(row, 0, 2);

            log3 = Ui.LogBox();
            g.Controls.Add(log3, 0, 3);

            btnDaily.Click += delegate
            {
                for (int i = 0; i < 6; i++) ph[i].Checked = (i != 2);
                chkRelaunch.Checked = true;
                RunMaint();
            };
            btnMonthly.Click += delegate
            {
                for (int i = 0; i < 6; i++) ph[i].Checked = true;
                chkRelaunch.Checked = true;
                RunMaint();
            };
            btnRun.Click += delegate { RunMaint(); };
            btnTrim.Click += delegate
            {
                RunAsync(log3, delegate(Action<string> log)
                {
                    log("Consultando estado de TRIM del SSD (solo lectura)...");
                    int ec;
                    string outp = U.Run("fsutil.exe", "behavior query DisableDeleteNotify", 8000, out ec);
                    if (ec != 0)
                    {
                        log("No se pudo consultar fsutil" + (U.IsAdmin() ? "." : " (requiere Administrador)."));
                        return;
                    }
                    foreach (string line in outp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string t = line.Trim();
                        if (t.IndexOf("= 0", StringComparison.Ordinal) >= 0)
                            log("   ✔ " + t + "  -> TRIM ACTIVO (óptimo para SSD)");
                        else if (t.IndexOf("= 1", StringComparison.Ordinal) >= 0)
                            log("   ⚠ " + t + "  -> TRIM DESACTIVADO (puedes activarlo con: fsutil behavior set DisableDeleteNotify 0)");
                        else
                            log("   " + t);
                    }
                }, null);
            };
            btnStartup.Click += delegate
            {
                using (StartupDialog dlg = new StartupDialog(delegate(string s) { Ui.Append(log3, s); }))
                    dlg.ShowDialog(this);
            };
            return g;
        }

        void RunMaint()
        {
            MaintOptions o = new MaintOptions();
            o.Close = ph[0].Checked; o.Temp = ph[1].Checked; o.Shaders = ph[2].Checked;
            o.Web = ph[3].Checked; o.Ram = ph[4].Checked; o.Net = ph[5].Checked;
            o.Relaunch = chkRelaunch.Checked;
            if (!(o.Close || o.Temp || o.Shaders || o.Web || o.Ram || o.Net))
            {
                MessageBox.Show(this, "Marca al menos una fase.", "ApexWin");
                return;
            }
            if (o.Close && MessageBox.Show(this, "Se cerrarán Steam, Discord, navegadores y G HUB para liberar sus cachés.\nGuarda tu trabajo antes de continuar.\n\n¿Continuar?",
                "Mantenimiento", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            lblReport.Text = "Ejecutando...";
            HardwareInfo snapshot = hw;
            RunAsync(log3, delegate(Action<string> log)
            {
                long total = Maint.Run(o, log, snapshot);
                try { BeginInvoke((Action)delegate { lblReport.Text = "Total liberado: " + U.Fmt(total); }); } catch { }
            }, null);
        }

        // ------------------------------------------------------------------
        //  PÁGINA 4: Mini-Test FPS & Rendimiento (Persistente entre reinicios)
        // ------------------------------------------------------------------
        void LoadSavedBench()
        {
            BenchResult saved = BenchResult.LoadBefore();
            if (saved != null)
            {
                resBefore = saved;
                lblBeforeStats.Text = string.Format(
                    "1 · LÍNEA BASE GUARDADA ({0} · {1}s)\nFPS Promedio: {2:0.0} FPS   |   1% Low (P1): {3:0.0} FPS\nCPU Score: {4} pts   |   Procesos: {5}   |   RAM Disp: {6}",
                    saved.Timestamp, saved.DurationSec, saved.AvgFps, saved.P1Fps, saved.CpuScore, saved.ProcCount, U.Fmt(saved.FreeRamBytes));
                lblBeforeStats.ForeColor = Ui.Txt;
            }
        }

        Control BuildPage4()
        {
            TableLayoutPanel g = Ui.Grid(
                new RowStyle(SizeType.Absolute, 42),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 52),
                new RowStyle(SizeType.Absolute, 130)
            );

            Label d = Ui.Lbl("Ejecuta primero «Test ANTES» (se guarda en disco para sobrevivir reinicios). Luego optimiza, reinicia si hace falta, y ejecuta «Test DESPUÉS» con la misma duración.", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            TableLayoutPanel mid = new TableLayoutPanel();
            mid.Dock = DockStyle.Fill; mid.ColumnCount = 2; mid.RowCount = 1; mid.BackColor = Ui.Bg;
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

            benchCanvas = new RenderCanvas();
            benchCanvas.Dock = DockStyle.Fill;
            benchCanvas.BackColor = Color.FromArgb(12, 14, 18);
            benchCanvas.Margin = new Padding(0, 4, 10, 4);
            benchCanvas.Paint += BenchCanvas_Paint;
            mid.Controls.Add(benchCanvas, 0, 0);

            TableLayoutPanel cards = new TableLayoutPanel();
            cards.Dock = DockStyle.Fill; cards.ColumnCount = 1; cards.RowCount = 3; cards.BackColor = Ui.Bg;
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));

            lblBeforeStats = MakeStatCard("1 · LÍNEA BASE (ANTES)\nSin ejecutar todavía. Pulsa «▶ Test ANTES».", Ui.Card, Ui.Muted);
            lblAfterStats  = MakeStatCard("2 · POST-OPTIMIZACIÓN (DESPUÉS)\nSin ejecutar todavía. Pulsa «▶ Test DESPUÉS».", Ui.Card, Ui.Muted);
            lblDiffStats   = MakeStatCard("3 · RESULTADO COMPARATIVO\nEjecuta ambos tests para ver el % de mejora en FPS, P1 y RAM.", Ui.Panel, Ui.Txt);

            cards.Controls.Add(lblBeforeStats, 0, 0);
            cards.Controls.Add(lblAfterStats, 0, 1);
            cards.Controls.Add(lblDiffStats, 0, 2);
            mid.Controls.Add(cards, 1, 0);
            g.Controls.Add(mid, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            Label lblDur = Ui.Lbl("Duración:", 9.5f, Ui.Txt, true);
            lblDur.AutoSize = true;
            lblDur.Margin = new Padding(0, 9, 6, 0);

            cmbBenchSec = new ComboBox();
            cmbBenchSec.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBenchSec.BackColor = Ui.Card;
            cmbBenchSec.ForeColor = Ui.Txt;
            cmbBenchSec.FlatStyle = FlatStyle.Flat;
            cmbBenchSec.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            cmbBenchSec.Width = 185;
            cmbBenchSec.Margin = new Padding(0, 6, 12, 0);
            cmbBenchSec.Items.AddRange(new object[] {
                "15 segundos (Rec.)",
                "30 segundos (Largo)",
                "60 segundos (Estrés)",
                "6 segundos (Rápido)"
            });
            cmbBenchSec.SelectedIndex = 0;

            btnBenchBefore = Ui.Btn("▶  Test ANTES", Ui.Accent, 138);
            btnBenchAfter  = Ui.Btn("▶  Test DESPUÉS", Ui.Green, 148);
            btnBenchStop   = Ui.Btn("■  Detener", Color.FromArgb(180, 50, 50), 102);
            btnBenchCsv    = Ui.Btn("Exportar CSV", Ui.Card, 120);
            btnBenchReset  = Ui.Btn("Borrar historial", Ui.Card, 125);

            row.Controls.Add(lblDur);
            row.Controls.Add(cmbBenchSec);
            row.Controls.Add(btnBenchBefore);
            row.Controls.Add(btnBenchAfter);
            row.Controls.Add(btnBenchStop);
            row.Controls.Add(btnBenchCsv);
            row.Controls.Add(btnBenchReset);
            g.Controls.Add(row, 0, 2);

            log4 = Ui.LogBox();
            g.Controls.Add(log4, 0, 3);

            btnBenchBefore.Click += delegate { StartMiniBench(true); };
            btnBenchAfter.Click  += delegate { StartMiniBench(false); };
            btnBenchStop.Click   += delegate { benchCancel = true; };
            btnBenchCsv.Click    += delegate { ExportBenchCsv(); };
            btnBenchReset.Click  += delegate
            {
                BenchResult.ClearSaved();
                resBefore = null; resAfter = null; liveFps = 0; benchPhase = 0;
                lblBeforeStats.Text = "1 · LÍNEA BASE (ANTES)\nSin ejecutar todavía. Pulsa «▶ Test ANTES».";
                lblBeforeStats.ForeColor = Ui.Muted;
                lblAfterStats.Text = "2 · POST-OPTIMIZACIÓN (DESPUÉS)\nSin ejecutar todavía. Pulsa «▶ Test DESPUÉS».";
                lblAfterStats.ForeColor = Ui.Muted;
                lblDiffStats.Text = "3 · RESULTADO COMPARATIVO\nEjecuta ambos tests para ver el % de mejora en FPS, P1 y RAM.";
                lblDiffStats.ForeColor = Ui.Txt;
                benchCanvas.Invalidate();
                RefreshButtons();
                Ui.Append(log4, "Historial del Mini-Test eliminado.");
            };

            return g;
        }

        void ExportBenchCsv()
        {
            if (resBefore == null && resAfter == null)
            {
                MessageBox.Show(this, "Ejecuta al menos un Mini-Test antes de exportar.", "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "Exportar resultados del Mini-Test a CSV";
                sfd.Filter = "Archivo CSV (*.csv)|*.csv";
                sfd.FileName = "ApexWin_MiniTest_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    List<string> lines = new List<string>();
                    lines.Add("Etiqueta,Fecha,Duracion_s,FPS_Promedio,P1_Low_FPS,Frametime_ms,CPU_Score,Procesos,RAM_Disponible_MB");
                    BenchResult[] arr = { resBefore, resAfter };
                    foreach (BenchResult r in arr)
                    {
                        if (r == null) continue;
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.00},{4:0.00},{5:0.00},{6},{7},{8:0.0}",
                            r.Label, r.Timestamp, r.DurationSec, r.AvgFps, r.P1Fps, r.AvgFrameMs, r.CpuScore, r.ProcCount, r.FreeRamBytes / 1048576.0));
                    }
                    File.WriteAllLines(sfd.FileName, lines.ToArray(), Encoding.UTF8);
                    Ui.Append(log4, "✔ Resultados exportados a: " + sfd.FileName);
                }
                catch (Exception ex) { Ui.Append(log4, "ERROR exportando CSV: " + ex.Message); }
            }
        }

        int SelectedBenchSeconds()
        {
            if (cmbBenchSec == null) return 15;
            switch (cmbBenchSec.SelectedIndex)
            {
                case 0: return 15;
                case 1: return 30;
                case 2: return 60;
                case 3: return 6;
                default: return 15;
            }
        }

        Label MakeStatCard(string text, Color back, Color fore)
        {
            Label l = new Label();
            l.Dock = DockStyle.Fill; l.BackColor = back; l.ForeColor = fore;
            l.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            l.Padding = new Padding(12, 8, 12, 8);
            l.Margin = new Padding(0, 4, 0, 4);
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Text = text;
            return l;
        }

        void BenchCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = benchCanvas.Width;
            int h = benchCanvas.Height;
            if (w <= 0 || h <= 0) return;

            lock (benchLock)
            {
                if (partX != null && partBrushes != null && benchPhase == 2)
                {
                    for (int i = 0; i < partX.Length; i++)
                    {
                        g.FillEllipse(partBrushes[i], partX[i], partY[i], 7, 7);
                        if (i > 0 && i % 4 == 0 && partPens != null)
                            g.DrawLine(partPens[i], partX[i], partY[i], partX[i - 1], partY[i - 1]);
                    }
                    using (Font fBig = new Font("Consolas", 13.5f, FontStyle.Bold))
                    using (SolidBrush brTxt = new SolidBrush(Color.FromArgb(90, 230, 150)))
                        g.DrawString(string.Format("FPS EN VIVO: {0:0.0} FPS   |   Restante: {1}s", liveFps, benchSecLeft), fBig, brTxt, 14, 14);
                    return;
                }
            }

            string title = benchPhase == 1
                ? "MIDIENDO RENDIMIENTO DE CPU MULTI-NÚCLEO..."
                : "VISOR DE ESTRÉS DE CUADROS (2D / FRAMETIME)\n\nElige duración (6s / 15s / 30s / 60s) y pulsa «Test ANTES» o «Test DESPUÉS»";
            using (Font f = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (SolidBrush br = new SolidBrush(Ui.Muted))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(title, f, br, new RectangleF(10, 10, w - 20, h - 20), sf);
            }
        }

        void DisposeBenchGdi()
        {
            lock (benchLock)
            {
                if (partBrushes != null)
                {
                    foreach (SolidBrush b in partBrushes) if (b != null) b.Dispose();
                    partBrushes = null;
                }
                if (partPens != null)
                {
                    foreach (Pen p in partPens) if (p != null) p.Dispose();
                    partPens = null;
                }
            }
        }

        void StartMiniBench(bool isBefore)
        {
            if (busy) return;
            string label = isBefore ? "ANTES" : "DESPUÉS";
            int renderSec = SelectedBenchSeconds();
            benchCancel = false;
            benchRunning = true;

            RunAsync(log4, delegate(Action<string> log)
            {
                try
                {
                    log("Iniciando Mini-Test [" + label + "] (" + renderSec + " segundos de renderizado)...");

                    int procCount = Process.GetProcesses().Length;
                    long totRam, availRam, stRam, freeRam;
                    Mem.Get(out totRam, out availRam, out stRam, out freeRam);
                    log("   Procesos activos: " + procCount + "  |  RAM disponible: " + U.Fmt(availRam));

                    benchPhase = 1;
                    try { BeginInvoke((Action)delegate { if (!IsDisposed) benchCanvas.Invalidate(); }); } catch { }
                    log("   Ejecutando prueba de estrés de CPU (3.0 s)...");
                    long cpuOps = 0;
                    Stopwatch swCpu = Stopwatch.StartNew();
                    Parallel.For(0, Environment.ProcessorCount, delegate(int core)
                    {
                        long localOps = 0;
                        double acc = 1.0001 + core;
                        while (swCpu.ElapsedMilliseconds < 3000 && !benchCancel)
                        {
                            for (int k = 0; k < 5000; k++)
                            {
                                acc = Math.Sqrt(acc * 1.000001 + 0.5);
                                if (acc > 10000.0) acc = 1.0001;
                            }
                            localOps += 5000;
                        }
                        Interlocked.Add(ref cpuOps, localOps);
                    });
                    if (benchCancel) { log("Mini-Test cancelado por el usuario."); return; }

                    int cpuScore = (int)(cpuOps / 100000L);
                    log("   Puntaje CPU: " + cpuScore + " pts");

                    int count = 650;
                    Random rnd = new Random(42);
                    int cw = Math.Max(300, benchCanvas.Width);
                    int ch = Math.Max(200, benchCanvas.Height);

                    lock (benchLock)
                    {
                        partX = new float[count];
                        partY = new float[count];
                        partVx = new float[count];
                        partVy = new float[count];
                        partCol = new Color[count];
                        partBrushes = new SolidBrush[count];
                        partPens = new Pen[count];
                        for (int i = 0; i < count; i++)
                        {
                            partX[i] = rnd.Next(10, cw - 20);
                            partY[i] = rnd.Next(10, ch - 20);
                            partVx[i] = (float)(rnd.NextDouble() * 6.0 - 3.0);
                            partVy[i] = (float)(rnd.NextDouble() * 6.0 - 3.0);
                            partCol[i] = Color.FromArgb(200, rnd.Next(60, 255), rnd.Next(120, 255), 255);
                            partBrushes[i] = new SolidBrush(partCol[i]);
                            if (i > 0 && i % 4 == 0) partPens[i] = new Pen(Color.FromArgb(45, partCol[i]), 1f);
                        }
                        benchPhase = 2;
                        benchSecLeft = renderSec;
                    }

                    log("   Ejecutando prueba de renderizado y frametime (" + renderSec + " s)...");
                    long targetMs = renderSec * 1000L;
                    List<double> frameTimesMs = new List<double>(renderSec * 500);
                    Stopwatch swRender = Stopwatch.StartNew();
                    Stopwatch swFrame = Stopwatch.StartNew();
                    long lastUi = 0;

                    while (swRender.ElapsedMilliseconds < targetMs && !benchCancel)
                    {
                        if (IsDisposed || !IsHandleCreated) break;
                        swFrame.Restart();
                        int w = Math.Max(100, benchCanvas.Width);
                        int h = Math.Max(100, benchCanvas.Height);

                        lock (benchLock)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                partX[i] += partVx[i];
                                partY[i] += partVy[i];
                                if (partX[i] < 4 || partX[i] > w - 12) partVx[i] = -partVx[i];
                                if (partY[i] < 4 || partY[i] > h - 12) partVy[i] = -partVy[i];
                            }
                        }

                        try
                        {
                            IAsyncResult ar = BeginInvoke((Action)delegate
                            {
                                if (!benchCanvas.IsDisposed)
                                {
                                    benchCanvas.Invalidate();
                                    benchCanvas.Update();
                                }
                            });
                            while (!ar.IsCompleted && !benchCancel && !IsDisposed)
                                ar.AsyncWaitHandle.WaitOne(20);
                        }
                        catch { break; }

                        double dt = swFrame.Elapsed.TotalMilliseconds;
                        if (dt < 0.05) dt = 0.05;
                        frameTimesMs.Add(dt);

                        if (swRender.ElapsedMilliseconds - lastUi >= 200)
                        {
                            liveFps = 1000.0 / dt;
                            benchSecLeft = Math.Max(0, (int)((targetMs - swRender.ElapsedMilliseconds) / 1000L));
                            lastUi = swRender.ElapsedMilliseconds;
                        }
                    }

                    if (benchCancel) { log("Mini-Test cancelado por el usuario."); return; }

                    double avgMs = 0;
                    foreach (double d in frameTimesMs) avgMs += d;
                    avgMs = frameTimesMs.Count > 0 ? (avgMs / frameTimesMs.Count) : 16.6;
                    double avgFps = 1000.0 / avgMs;

                    frameTimesMs.Sort();
                    int p1Idx = Math.Max(0, (int)(frameTimesMs.Count * 0.99) - 1);
                    double p1Ms = frameTimesMs.Count > 0 ? frameTimesMs[p1Idx] : avgMs;
                    double p1Fps = 1000.0 / p1Ms;

                    BenchResult res = new BenchResult();
                    res.Label = label;
                    res.Timestamp = DateTime.Now.ToString("dd/MM HH:mm");
                    res.DurationSec = renderSec;
                    res.AvgFps = avgFps;
                    res.P1Fps = p1Fps;
                    res.AvgFrameMs = avgMs;
                    res.CpuScore = cpuScore;
                    res.ProcCount = procCount;
                    res.FreeRamBytes = availRam;

                    if (isBefore)
                    {
                        res.SaveAsBefore();
                        log("✔ Línea base ANTES guardada en disco (puedes reiniciar la PC sin perderla).");
                    }

                    log(string.Format("✔ Resultado [{0}]: {1:0.0} FPS prom | P1: {2:0.0} FPS | Frametime: {3:0.00} ms | CPU: {4} pts",
                        label, res.AvgFps, res.P1Fps, res.AvgFrameMs, res.CpuScore));

                    BeginInvoke((Action)delegate
                    {
                        if (isBefore)
                        {
                            resBefore = res;
                            lblBeforeStats.Text = string.Format("1 · LÍNEA BASE GUARDADA ({0} · {1}s)\nFPS Promedio: {2:0.0} FPS   |   1% Low (P1): {3:0.0} FPS\nCPU Score: {4} pts   |   Procesos: {5}   |   RAM Disp: {6}",
                                res.Timestamp, res.DurationSec, res.AvgFps, res.P1Fps, res.CpuScore, res.ProcCount, U.Fmt(res.FreeRamBytes));
                            lblBeforeStats.ForeColor = Ui.Txt;
                        }
                        else
                        {
                            resAfter = res;
                            lblAfterStats.Text = string.Format("2 · POST-OPTIMIZACIÓN ({0} · {1}s)\nFPS Promedio: {2:0.0} FPS   |   1% Low (P1): {3:0.0} FPS\nCPU Score: {4} pts   |   Procesos: {5}   |   RAM Disp: {6}",
                                res.Timestamp, res.DurationSec, res.AvgFps, res.P1Fps, res.CpuScore, res.ProcCount, U.Fmt(res.FreeRamBytes));
                            lblAfterStats.ForeColor = Color.FromArgb(90, 210, 140);
                        }
                        UpdateBenchComparison();
                    });
                }
                finally
                {
                    benchPhase = 0;
                    benchRunning = false;
                    DisposeBenchGdi();
                    try { BeginInvoke((Action)delegate { if (!IsDisposed) { benchCanvas.Invalidate(); RefreshButtons(); } }); } catch { }
                }
            }, null);
        }

        void UpdateBenchComparison()
        {
            if (resBefore == null || resAfter == null) return;

            double diffFpsPct = ((resAfter.AvgFps - resBefore.AvgFps) / Math.Max(1.0, resBefore.AvgFps)) * 100.0;
            double diffP1Pct  = ((resAfter.P1Fps - resBefore.P1Fps) / Math.Max(1.0, resBefore.P1Fps)) * 100.0;
            int diffProcs     = resAfter.ProcCount - resBefore.ProcCount;
            long diffRam      = resAfter.FreeRamBytes - resBefore.FreeRamBytes;

            string signFps = diffFpsPct >= 0 ? "+" : "";
            string signP1  = diffP1Pct >= 0 ? "+" : "";
            string signRam = diffRam >= 0 ? "+" : "-";
            string warnDur = (resBefore.DurationSec != resAfter.DurationSec)
                ? string.Format("  [Aviso: {0}s vs {1}s]", resBefore.DurationSec, resAfter.DurationSec)
                : "";

            lblDiffStats.Text = string.Format(
                "3 · RESULTADO COMPARATIVO (ANTES vs DESPUÉS){9}\nFPS Promedio: {0}{1:0.0}% ({2:0.0} -> {3:0.0})   |   1% Low (P1): {4}{5:0.0}%\nProcesos: {6:+#;-#;0}   |   RAM Disponible: {7}{8}",
                signFps, diffFpsPct, resBefore.AvgFps, resAfter.AvgFps,
                signP1, diffP1Pct,
                diffProcs,
                signRam, U.Fmt(Math.Abs(diffRam)),
                warnDur
            );
            lblDiffStats.ForeColor = diffFpsPct >= 0 ? Color.FromArgb(90, 225, 145) : Ui.Warn;
        }

        // ------------------------------------------------------------------
        //  PÁGINA 5: Auditoría Real de Cuellos de Botella de Hardware
        // ------------------------------------------------------------------
        Control BuildPage5()
        {
            TableLayoutPanel g = Ui.Grid(
                new RowStyle(SizeType.Absolute, 44),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 52)
            );

            Label d = Ui.Lbl("Diagnóstico físico y de sistema: detecta fallas reales de configuración que limitan tus FPS (RAM sin XMP/DOCP, Single Channel, monitor clavado a 60Hz, plan de energía o HVCI activo).", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            auditPanel = new FlowLayoutPanel();
            auditPanel.Dock = DockStyle.Fill;
            auditPanel.FlowDirection = FlowDirection.TopDown;
            auditPanel.WrapContents = false;
            auditPanel.AutoScroll = true;
            auditPanel.BackColor = Ui.Panel;
            auditPanel.Margin = new Padding(0, 6, 0, 0);
            auditPanel.Padding = new Padding(10);
            g.Controls.Add(auditPanel, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnReAudit = Ui.Btn("Volver a analizar Hardware", Ui.Accent, 230);
            btnReAudit.Click += delegate { RunAuditAsync(); };
            row.Controls.Add(btnReAudit);
            g.Controls.Add(row, 0, 2);

            return g;
        }

        void RunAuditAsync()
        {
            audited = true;
            auditPanel.Controls.Clear();
            Label loading = Ui.Lbl("Analizando memorias físicas, frecuencia de monitor, plan de energía y kernel...", 10f, Ui.Muted, true);
            loading.AutoSize = true;
            auditPanel.Controls.Add(loading);

            Thread t = new Thread(delegate()
            {
                List<AuditItem> items = Hw.RunHardwareAudit(hw);
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        auditPanel.Controls.Clear();
                        foreach (AuditItem it in items)
                        {
                            Panel card = new Panel();
                            card.Width = Math.Max(700, auditPanel.ClientSize.Width - 40);
                            card.Height = 92;
                            card.BackColor = Ui.Card;
                            card.Margin = new Padding(0, 0, 0, 10);
                            card.Padding = new Padding(12, 8, 12, 8);

                            Label lTitle = Ui.Lbl(it.Title + "   —   " + it.Status, 10f, it.IsWarning ? Ui.Warn : Color.FromArgb(90, 220, 145), true);
                            lTitle.UseMnemonic = false;
                            lTitle.Dock = DockStyle.Top;
                            lTitle.Height = 24;

                            Label lDet = Ui.Lbl(it.Detail, 9f, Ui.Txt, false);
                            lDet.UseMnemonic = false;
                            lDet.Dock = DockStyle.Fill;

                            card.Controls.Add(lDet);
                            card.Controls.Add(lTitle);
                            auditPanel.Controls.Add(card);
                        }
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    // ========================================================================
    //  Punto de entrada
    // ========================================================================
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0].Equals("/playcfg", StringComparison.OrdinalIgnoreCase))
            {
                Headless.PlayFromCfg(args[1]);
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
