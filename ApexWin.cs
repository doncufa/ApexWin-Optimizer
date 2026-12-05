// ============================================================================
//  ApexWin Optimizer & Launcher  -  suite portátil todo-en-uno para Windows
//  Un solo archivo, C# 5 (compatible con csc.exe de .NET Framework 4.x)
//  Compilar con Compilar_ApexWin.bat
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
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
[assembly: AssemblyVersion("1.7.0.0")]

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
        [DllImport("kernel32.dll")]
        public static extern uint GetOEMCP();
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

        static Encoding oemEnc;

        // Code page OEM de la consola (ej. 850 en es-AR): las herramientas de consola
        // (powercfg, fsutil, schtasks...) escriben en OEM, no en ANSI ni UTF-8.
        public static Encoding OemEncoding
        {
            get
            {
                if (oemEnc != null) return oemEnc;
                Encoding e = null;
                try { e = Encoding.GetEncoding((int)Native.GetOEMCP()); }
                catch (Exception ex) { Debug.WriteLine("GetOEMCP: " + ex.Message); }
                if (e == null)
                {
                    try { e = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
                    catch (Exception ex) { Debug.WriteLine("OEMCodePage: " + ex.Message); }
                }
                oemEnc = e ?? Encoding.Default;
                return oemEnc;
            }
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
                psi.StandardOutputEncoding = OemEncoding;
                psi.StandardErrorEncoding = OemEncoding;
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

        // Ejecuta un proceso mostrando su salida línea a línea y permitiendo cancelarlo.
        // Devuelve el código de salida, o -3 si se canceló (se mata el árbol de procesos).
        public static int RunCancelable(string file, string args, Encoding enc, Func<bool> cancelled, Action<string> onLine)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = enc ?? OemEncoding;
            psi.StandardErrorEncoding = enc ?? OemEncoding;
            using (Process p = Process.Start(psi))
            {
                DataReceivedEventHandler h = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) onLine(e.Data); };
                p.OutputDataReceived += h;
                p.ErrorDataReceived += h;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                while (!p.WaitForExit(250))
                {
                    if (cancelled != null && cancelled())
                    {
                        int ec;
                        Run(SysExe("taskkill.exe"), "/T /F /PID " + p.Id, 15000, out ec);
                        p.WaitForExit(5000);
                        return -3;
                    }
                }
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        // Ruta a un ejecutable de System32 (usa Sysnative si el proceso fuera de 32 bits en un Windows de 64).
        public static string SysExe(string exe)
        {
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string dir = (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess) ? "Sysnative" : "System32";
            string full = Path.Combine(Path.Combine(win, dir), exe);
            return File.Exists(full) ? full : exe;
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
        public const string CurrentVersion = "1.7.0";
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

        // Marca el inicio de un tweak: "#\t<num>\t<fecha>\t<título>". RevertAll y el panel lo usan para agrupar.
        public static void Mark(int num, string title)
        {
            Append("#\t" + num + "\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\t" + (title ?? "").Replace("\t", " "));
        }

        public static string[] ReadAll()
        {
            lock (Lk)
            {
                return File.Exists(PathFile) ? File.ReadAllLines(PathFile, Encoding.UTF8) : new string[0];
            }
        }

        public static bool IsMarker(string line) { return line != null && line.StartsWith("#\t"); }

        // Quita líneas vacías y marcadores que ya no tienen cambios debajo.
        static List<string> CleanMarkers(IList<string> lines)
        {
            List<string> outL = new List<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                string l = lines[i];
                if (l.Trim().Length == 0) continue;
                if (IsMarker(l))
                {
                    bool hasContent = false;
                    for (int j = i + 1; j < lines.Count; j++)
                    {
                        if (lines[j].Trim().Length == 0) continue;
                        if (!IsMarker(lines[j])) hasContent = true;
                        break;
                    }
                    if (!hasContent) continue;
                }
                outL.Add(l);
            }
            return outL;
        }

        // Reescribe el diario de forma atómica (archivo temporal + reemplazo). Si no quedan cambios, lo borra.
        public static void Rewrite(IList<string> lines)
        {
            lock (Lk)
            {
                List<string> clean = CleanMarkers(lines);
                if (clean.Count == 0)
                {
                    if (File.Exists(PathFile)) File.Delete(PathFile);
                    return;
                }
                Directory.CreateDirectory(Dir);
                string tmp = PathFile + ".tmp";
                File.WriteAllLines(tmp, clean.ToArray(), Encoding.UTF8);
                if (File.Exists(PathFile))
                {
                    try { File.Replace(tmp, PathFile, null); }
                    catch (IOException ex)
                    {
                        Debug.WriteLine("Journal.Rewrite Replace: " + ex.Message);
                        File.Copy(tmp, PathFile, true);
                        File.Delete(tmp);
                    }
                }
                else File.Move(tmp, PathFile);
            }
        }

        // Quita del diario las líneas indicadas (índices sobre "snapshot"). Si el diario cambió, busca por texto.
        public static void RemoveLines(string[] snapshot, ICollection<int> indexes)
        {
            lock (Lk)
            {
                List<string> cur = new List<string>(ReadAll());
                bool same = cur.Count == snapshot.Length;
                for (int i = 0; same && i < cur.Count; i++) if (cur[i] != snapshot[i]) same = false;
                if (same)
                {
                    List<int> sorted = new List<int>(indexes);
                    sorted.Sort();
                    for (int k = sorted.Count - 1; k >= 0; k--) cur.RemoveAt(sorted[k]);
                }
                else
                {
                    foreach (int i in indexes)
                    {
                        int pos = cur.IndexOf(snapshot[i]);
                        if (pos >= 0) cur.RemoveAt(pos);
                    }
                }
                Rewrite(cur);
            }
        }

        // Conserva solo los últimos "keep" diarios ya revertidos (revert_*.done).
        public static void RotateDone(int keep, Action<string> log)
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                List<FileInfo> done = new List<FileInfo>();
                foreach (string f in Directory.GetFiles(Dir, "revert_*.done")) done.Add(new FileInfo(f));
                done.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
                for (int i = keep; i < done.Count; i++)
                {
                    try { done[i].Delete(); }
                    catch (Exception ex) { log("   no se pudo borrar el diario antiguo " + done[i].Name + ": " + ex.Message); }
                }
            }
            catch (Exception ex) { log("   rotación de diarios: " + ex.Message); }
        }

        // Si el diario supera 1 MB (muchas aplicaciones repetidas), lo compacta sin perder la capacidad de revertir:
        // por cada valor de registro / servicio / tarea / hibernación se conserva la PRIMERA línea (el valor original)
        // y, en el registro, se le actualiza el "valor esperado" con el de la última aplicación.
        // Antes se guarda una copia completa como revert_precompactado_*.done.
        public static void CompactIfLarge(Action<string> log)
        {
            const long MaxBytes = 1024 * 1024;
            lock (Lk)
            {
                try
                {
                    if (!File.Exists(PathFile) || new FileInfo(PathFile).Length < MaxBytes) return;
                    string[] lines = ReadAll();
                    File.Copy(PathFile, Path.Combine(Dir, "revert_precompactado_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".done"), true);

                    Dictionary<string, int> first = new Dictionary<string, int>();
                    List<string> outL = new List<string>();
                    foreach (string line in lines)
                    {
                        string[] p = line.Split('\t');
                        string key = null;
                        if (p[0] == "V" && p.Length >= 4) key = "V|" + p[1] + "|" + p[2].ToLowerInvariant() + "|" + p[3].ToLowerInvariant();
                        else if (p[0] == "S" && p.Length >= 2) key = "S|" + p[1].ToLowerInvariant();
                        else if (p[0] == "T" && p.Length >= 2) key = "T|" + p[1].ToLowerInvariant();
                        else if (p[0] == "H") key = "H";
                        else if (p[0] == "W" && p.Length >= 4) key = "W|" + p[1].ToLowerInvariant() + "|" + p[3].ToLowerInvariant();

                        if (key != null && first.ContainsKey(key))
                        {
                            if (p[0] == "V" && p.Length >= 9)
                            {
                                string[] f = outL[first[key]].Split('\t');
                                if (f.Length >= 7)
                                {
                                    string keyExisted = f.Length > 9 ? f[9] : "1";
                                    outL[first[key]] = string.Join("\t", new string[] { f[0], f[1], f[2], f[3], f[4], f[5], f[6], p[7], p[8], keyExisted });
                                }
                            }
                            continue;
                        }
                        if (key != null) first[key] = outL.Count;
                        outL.Add(line);
                    }
                    Rewrite(outL);
                    log("Diario de cambios compactado: " + lines.Length + " → " + outL.Count + " líneas (copia completa guardada).");
                    RotateDone(10, log);
                }
                catch (Exception ex) { log("   no se pudo compactar el diario: " + ex.Message); }
            }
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
                bool keyExisted = false;
                RegistryValueKind oldKind = RegistryValueKind.DWord;
                using (RegistryKey k = b.OpenSubKey(sub, false))
                {
                    if (k != null)
                    {
                        keyExisted = true;
                        object o = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (o != null)
                        {
                            existed = true;
                            oldKind = k.GetValueKind(name);
                            enc = Encode(o, oldKind);
                        }
                    }
                }
                // Campos 7-9 (desde v1.7): tipo nuevo, valor nuevo y si la clave ya existía. Las líneas viejas solo tienen 0-6.
                Journal.Append(string.Join("\t", new string[] { "V", hive, sub, name, oldKind.ToString(), existed ? "1" : "0", enc,
                                                                kind.ToString(), Encode(value, kind), keyExisted ? "1" : "0" }));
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

        // Lee un valor en el mismo formato codificado que usa el diario. Devuelve true si el valor existe.
        public static bool ReadEncoded(string hive, string sub, string name, out string kindStr, out string enc, out bool keyExists)
        {
            kindStr = ""; enc = ""; keyExists = false;
            using (RegistryKey b = Base(hive))
            using (RegistryKey k = b.OpenSubKey(sub, false))
            {
                if (k == null) return false;
                keyExists = true;
                object o = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (o == null) return false;
                RegistryValueKind kind = k.GetValueKind(name);
                kindStr = kind.ToString();
                enc = Encode(o, kind);
                return true;
            }
        }

        // Texto legible de un valor codificado del diario.
        public static string Pretty(string kindStr, string enc)
        {
            try
            {
                RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kindStr);
                object o = Decode(enc, kind);
                if (kind == RegistryValueKind.DWord) { int v = (int)o; return v + " (0x" + v.ToString("X8") + ")"; }
                if (kind == RegistryValueKind.QWord) return Convert.ToString(o);
                if (kind == RegistryValueKind.Binary)
                {
                    byte[] bytes = (byte[])o;
                    return BitConverter.ToString(bytes, 0, Math.Min(16, bytes.Length)) + (bytes.Length > 16 ? "…" : "");
                }
                if (kind == RegistryValueKind.MultiString) return string.Join(" | ", (string[])o);
                return "\"" + Convert.ToString(o) + "\"";
            }
            catch (Exception ex)
            {
                Debug.WriteLine("RegTool.Pretty: " + ex.Message);
                return "(ilegible)";
            }
        }

        // Borra la clave si quedó vacía (sin valores ni subclaves). Solo la hoja, nunca las claves padre.
        public static bool DeleteKeyIfEmpty(string hive, string sub)
        {
            int cut = sub.LastIndexOf('\\');
            if (cut <= 0) return false;
            using (RegistryKey b = Base(hive))
            {
                using (RegistryKey k = b.OpenSubKey(sub, false))
                {
                    if (k == null || k.ValueCount > 0 || k.SubKeyCount > 0) return false;
                }
                using (RegistryKey parent = b.OpenSubKey(sub.Substring(0, cut), true))
                {
                    if (parent == null) return false;
                    parent.DeleteSubKey(sub.Substring(cut + 1), false);
                    return true;
                }
            }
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
        public bool IsInfo;     // informativo (ni OK ni advertencia)

        public static AuditItem Make(string title, string status, string detail, bool warn, bool info)
        {
            AuditItem it = new AuditItem();
            it.Title = title; it.Status = status; it.Detail = detail; it.IsWarning = warn; it.IsInfo = info;
            return it;
        }
        public static AuditItem Ok(string title, string status, string detail) { return Make(title, "✔ " + status, detail, false, false); }
        public static AuditItem Warn(string title, string status, string detail) { return Make(title, "⚠ " + status, detail, true, false); }
        public static AuditItem Info(string title, string status, string detail) { return Make(title, "ℹ " + status, detail, false, true); }
    }

    // Un chequeo de auditoría: recibe "¿se canceló?" y un logger de errores.
    delegate List<AuditItem> AuditCheck(Func<bool> cancelled, Action<string> logErr);

    class AuditSection
    {
        public string Name;
        public AuditCheck Fn;
        public AuditSection(string name, AuditCheck fn) { Name = name; Fn = fn; }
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
                uint minConfigured = 0;   // ConfiguredClockSpeed: frecuencia a la que corre realmente
                uint minRated = 0;        // Speed: frecuencia nominal del módulo
                List<string> sticksDesc = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Capacity, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        stickCount++;
                        ulong cap = Convert.ToUInt64(o["Capacity"]);
                        uint conf = ReadUInt(o, "ConfiguredClockSpeed");
                        uint rated = ReadUInt(o, "Speed");
                        if (conf > 0 && (minConfigured == 0 || conf < minConfigured)) minConfigured = conf;
                        if (rated > 0 && (minRated == 0 || rated < minRated)) minRated = rated;
                        double gb = Math.Round(cap / 1073741824.0, 1);
                        if (conf > 0 && rated > 0 && conf != rated)
                            sticksDesc.Add(gb + " GB @ " + conf + " de " + rated + " MHz");
                        else
                            sticksDesc.Add(gb + " GB @ " + (conf > 0 ? conf : rated) + " MHz");
                    }
                }
                uint effective = minConfigured > 0 ? minConfigured : minRated;
                bool isAmd = hw.Cpu.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             hw.Cpu.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0;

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
                ramSpd.Title = "Velocidad de Reloj de RAM (Perfil XMP / DOCP / EXPO)";
                string fclkTip = isAmd && effective > 0
                    ? " En procesadores Ryzen verifica que el FCLK (Infinity Fabric) esté a la mitad exacta (" + (effective / 2) + " MHz)."
                    : "";
                if (minConfigured > 0 && minRated > 0 && minConfigured < minRated)
                {
                    ramSpd.IsWarning = true;
                    ramSpd.Status = "⚠ RAM LIMITADA POR PLACA/CPU (" + minConfigured + " MHz de " + minRated + ")";
                    ramSpd.Detail = "Los módulos admiten " + minRated + " MHz pero están corriendo a " + minConfigured + " MHz. Puede ser que el perfil XMP / D.O.C.P. / EXPO esté desactivado en la BIOS, o que la placa o el controlador de memoria del CPU no soporten esa frecuencia (habitual en chipsets económicos o con 4 módulos). Revisa la BIOS y la lista de compatibilidad de tu placa." + fclkTip;
                }
                else if (effective == 2133 || effective == 2400 || effective == 2666)
                {
                    ramSpd.IsWarning = true;
                    ramSpd.Status = "⚠ POSIBLE XMP / DOCP DESACTIVADO (" + effective + " MHz)";
                    ramSpd.Detail = "Tus memorias están corriendo a " + effective + " MHz (frecuencia base JEDEC). Si tus memorias son de 3000/3200/3600 MHz, entra a la BIOS y activa el perfil XMP / D.O.C.P. / EXPO." + fclkTip;
                }
                else
                {
                    ramSpd.IsWarning = false;
                    ramSpd.Status = "✔ FRECUENCIA DE RAM: " + (effective > 0 ? effective + " MHz" : "no informada");
                    ramSpd.Detail = (effective > 0
                        ? "Las memorias corren a la frecuencia que reportan los módulos (" + effective + " MHz)."
                        : "Windows no informa la frecuencia de los módulos.") + fclkTip;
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

            // 3b. HAGS (Programación de GPU acelerada por hardware): solo lectura + consejo según la GPU
            try
            {
                int mode = RegTool.ReadDword("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 0);
                string gpu = hw != null && hw.Gpu != null ? hw.Gpu : "";
                bool rtxFg = Regex.IsMatch(gpu, @"RTX\s*(40|50|60)\d\d", RegexOptions.IgnoreCase);
                string title = "Programación de GPU acelerada por hardware (HAGS)";
                string state = mode == 2 ? "ACTIVADA" : (mode == 1 ? "DESACTIVADA" : "LA DECIDE WINDOWS");
                string how = " Se cambia en Configuración > Sistema > Pantalla > Gráficos > Cambiar la configuración de gráficos predeterminada (requiere reiniciar). ApexWin no la modifica.";
                if (rtxFg && mode != 2)
                    list.Add(AuditItem.Make(title, "⚠ HAGS " + state + " EN UNA RTX 40 O POSTERIOR",
                        "Tu GPU (" + gpu + ") admite DLSS Frame Generation, que necesita HAGS activado. Si usas Frame Generation, actívalo." + how, true, false));
                else if (rtxFg)
                    list.Add(AuditItem.Make(title, "✔ HAGS ACTIVADA", "Correcto para tu GPU (" + gpu + "): DLSS Frame Generation puede funcionar." + how, false, false));
                else
                    list.Add(AuditItem.Info(title, "HAGS " + state,
                        "En tu GPU (" + (gpu.Length > 0 ? gpu : "desconocida") + ") HAGS no cambia los FPS de forma medible: lo mejor es dejar que Windows decida. Solo conviene activarlo si usas DLSS Frame Generation (NVIDIA RTX 40 o posterior)." + how));
            }
            catch (Exception ex) { list.Add(AuditItem.Info("Programación de GPU acelerada por hardware (HAGS)", "NO SE PUDO LEER", "Error: " + ex.Message)); }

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

        static uint ReadUInt(ManagementBaseObject o, string prop)
        {
            try
            {
                object v = o[prop];
                return v == null ? 0u : Convert.ToUInt32(v);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("WMI " + prop + ": " + ex.Message);
                return 0;
            }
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
    //  Diagnóstico del sistema (pestaña 6) - SOLO LECTURA
    // ========================================================================
    static class Diag
    {
        public static AuditItem Fail(string title, Exception ex, Action<string> logErr)
        {
            logErr(title + ": " + ex.Message);
            return AuditItem.Info(title, "NO SE PUDO VERIFICAR", "Error al consultar: " + ex.Message + ". Si no estás ejecutando como Administrador, reinicia ApexWin como Administrador y vuelve a analizar.");
        }

        static object Prop(ManagementBaseObject o, string name)
        {
            try { return o[name]; }
            catch (ManagementException) { return null; }   // la propiedad no existe en esta versión de Windows
        }

        static string Str(ManagementBaseObject o, string name)
        {
            object v = Prop(o, name);
            return v == null ? "" : Convert.ToString(v).Trim();
        }

        static long Num(ManagementBaseObject o, string name, long def)
        {
            object v = Prop(o, name);
            if (v == null) return def;
            try { return Convert.ToInt64(v); }
            catch (Exception) { return def; }
        }

        // ---------------- Espacio libre en la unidad del sistema ----------------
        public static List<AuditItem> FreeSpace(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Espacio libre en la unidad del sistema";
            try
            {
                string sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\') + "\\";
                DriveInfo d = new DriveInfo(sys);
                double pct = d.TotalSize > 0 ? d.AvailableFreeSpace * 100.0 / d.TotalSize : 0;
                string txt = U.Fmt(d.AvailableFreeSpace) + " libres de " + U.Fmt(d.TotalSize) + " (" + pct.ToString("0.0") + " %)";
                if (pct < 15)
                    l.Add(AuditItem.Warn(title + " (" + sys + ")", "POCO ESPACIO: " + pct.ToString("0") + " % LIBRE",
                        txt + ". Con menos del 15 % libre Windows Update, la memoria virtual y los juegos (shaders, parches) pueden fallar o ir más lentos. Usa la pestaña 3 (Mantenimiento) o el Liberador de espacio, y mueve juegos o archivos grandes a otro disco."));
                else
                    l.Add(AuditItem.Ok(title + " (" + sys + ")", pct.ToString("0") + " % LIBRE", txt + "."));
            }
            catch (Exception ex) { l.Add(Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Driver de video ----------------
        public static List<AuditItem> GpuDriver(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Driver de video";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Str(o, "Name");
                        string low = name.ToLowerInvariant();
                        if (low.Contains("remote") || low.Contains("parsec") || low.Contains("virtual") || low.Contains("mirage")) continue;
                        string ver = Str(o, "DriverVersion");
                        string rawDate = Str(o, "DriverDate");
                        DateTime date = DateTime.MinValue;
                        if (rawDate.Length > 0)
                        {
                            try { date = ManagementDateTimeConverter.ToDateTime(rawDate); }
                            catch (Exception ex) { logErr("Fecha de driver '" + rawDate + "': " + ex.Message); }
                        }
                        string t = title + " · " + name;
                        string info = "Versión " + (ver.Length > 0 ? ver : "n/d") + (date != DateTime.MinValue ? ", fecha " + date.ToString("dd/MM/yyyy") : "");

                        if (low.Contains("basic display") || low.Contains("básico") || low.Contains("basic render"))
                        {
                            l.Add(AuditItem.Warn(t, "SIN DRIVER DE LA GPU",
                                "Windows está usando el adaptador genérico de Microsoft: no hay aceleración 3D real y los juegos no funcionarán bien. Instala el driver desde la web de NVIDIA, AMD o Intel (o del fabricante de tu notebook)."));
                            continue;
                        }
                        if (date == DateTime.MinValue)
                        {
                            l.Add(AuditItem.Info(t, "FECHA DESCONOCIDA", info + ". Windows no informa la fecha del driver."));
                            continue;
                        }
                        int days = (int)(DateTime.Now - date).TotalDays;
                        if (days > 182)
                            l.Add(AuditItem.Warn(t, "DRIVER CON " + (days / 30) + " MESES",
                                info + ". Tiene más de 6 meses: los drivers nuevos suelen traer correcciones y optimizaciones para juegos recientes. Descarga el último desde la web del fabricante (o la app NVIDIA / AMD Adrenalin / Intel). Si este driver te funciona estable a propósito, puedes ignorar el aviso."));
                        else
                            l.Add(AuditItem.Ok(t, "DRIVER RECIENTE", info + " (" + days + " días)."));
                    }
                if (l.Count == 0) l.Add(AuditItem.Info(title, "SIN GPU DETECTADA", "WMI no devolvió adaptadores de video físicos."));
            }
            catch (Exception ex) { l.Add(Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Secure Boot, TPM, antivirus y firewall ----------------
        public static List<AuditItem> Platform(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();

            const string tSb = "Secure Boot (Arranque seguro)";
            try
            {
                int sb = RegTool.ReadDword("HKLM", @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", -1);
                if (sb == 1)
                    l.Add(AuditItem.Ok(tSb, "ACTIVADO", "El firmware UEFI solo carga cargadores de arranque firmados."));
                else if (sb == 0)
                    l.Add(AuditItem.Warn(tSb, "DESACTIVADO", "El equipo es UEFI pero Secure Boot está apagado. Algunos anticheats (por ejemplo Vanguard de Valorant o el de Battlefield 6) lo exigen. Se activa desde la BIOS/UEFI (sección Boot o Security). Si usas Linux en dual boot o drivers sin firmar, revísalo antes de activarlo."));
                else
                    l.Add(AuditItem.Info(tSb, "NO DISPONIBLE", "Windows no informa estado de Secure Boot: probablemente el sistema arranca en modo BIOS heredado (CSM/Legacy) en lugar de UEFI."));
            }
            catch (Exception ex) { l.Add(Fail(tSb, ex, logErr)); }

            const string tTpm = "Chip de seguridad TPM";
            try
            {
                ManagementScope sc = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftTpm");
                sc.Connect();
                bool found = false;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT * FROM Win32_Tpm")))
                    foreach (ManagementObject o in s.Get())
                    {
                        found = true;
                        string spec = Str(o, "SpecVersion");
                        string major = spec.Split(',')[0].Trim();
                        bool enabled = Num(o, "IsEnabled_InitialValue", 0) != 0;
                        bool active = Num(o, "IsActivated_InitialValue", 0) != 0;
                        string det = "Versión de especificación: " + (spec.Length > 0 ? spec : "n/d") + ". Habilitado: " + (enabled ? "sí" : "no") + ", activado: " + (active ? "sí" : "no") + ".";
                        if (major.StartsWith("2") && enabled && active)
                            l.Add(AuditItem.Ok(tTpm, "TPM " + major + " ACTIVO", det));
                        else if (!major.StartsWith("2"))
                            l.Add(AuditItem.Warn(tTpm, "TPM " + (major.Length > 0 ? major : "?") + " (NO ES 2.0)", det + " Windows 11 y algunos anticheats requieren TPM 2.0. En muchas placas se puede cambiar a fTPM (AMD) o PTT (Intel) desde la BIOS."));
                        else
                            l.Add(AuditItem.Warn(tTpm, "TPM 2.0 DESACTIVADO", det + " Actívalo desde la BIOS (fTPM en AMD, PTT en Intel)."));
                        break;
                    }
                if (!found)
                    l.Add(AuditItem.Warn(tTpm, "NO SE DETECTÓ TPM", "No hay TPM visible para Windows. Suele estar apagado en la BIOS: búscalo como fTPM (AMD), PTT (Intel) o \"Security Device Support\"."));
            }
            catch (Exception ex) { l.Add(Fail(tTpm, ex, logErr)); }

            // Antivirus registrados en el Centro de seguridad (incluye antivirus de terceros)
            List<string> thirdAv = new List<string>();
            List<string> thirdFw = new List<string>();
            try
            {
                ManagementScope sc2 = new ManagementScope(@"\\.\root\SecurityCenter2");
                sc2.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc2, new ObjectQuery("SELECT displayName, productState FROM AntiVirusProduct")))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = Str(o, "displayName");
                        long st = Num(o, "productState", 0);
                        bool on = ((st >> 12) & 0xF) == 1;
                        if (n.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0 && on) thirdAv.Add(n);
                    }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc2, new ObjectQuery("SELECT displayName, productState FROM FirewallProduct")))
                    foreach (ManagementObject o in s.Get())
                    {
                        long st = Num(o, "productState", 0);
                        if (((st >> 12) & 0xF) == 1) thirdFw.Add(Str(o, "displayName"));
                    }
            }
            catch (Exception ex) { logErr("SecurityCenter2: " + ex.Message); }

            const string tAv = "Antivirus (Microsoft Defender)";
            try
            {
                bool defOk = false; bool defFound = false;
                string det = "";
                try
                {
                    ManagementScope sc = new ManagementScope(@"\\.\root\Microsoft\Windows\Defender");
                    sc.Connect();
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT * FROM MSFT_MpComputerStatus")))
                        foreach (ManagementObject o in s.Get())
                        {
                            defFound = true;
                            bool av = Num(o, "AntivirusEnabled", 0) != 0;
                            bool rtp = Num(o, "RealTimeProtectionEnabled", 0) != 0;
                            bool tamper = Num(o, "IsTamperProtected", 0) != 0;
                            string sig = Str(o, "AntivirusSignatureLastUpdated");
                            string sigTxt = "n/d";
                            if (sig.Length > 0)
                            {
                                try { sigTxt = ManagementDateTimeConverter.ToDateTime(sig).ToString("dd/MM/yyyy"); }
                                catch (Exception ex) { logErr("Fecha de firmas Defender: " + ex.Message); }
                            }
                            defOk = av && rtp;
                            det = "Antivirus: " + (av ? "activo" : "inactivo") + ", protección en tiempo real: " + (rtp ? "activa" : "APAGADA") + ", protección contra alteraciones: " + (tamper ? "activa" : "apagada") + ", firmas actualizadas el " + sigTxt + ".";
                            break;
                        }
                }
                catch (ManagementException ex) { logErr("Defender WMI: " + ex.Message); }

                if (defOk)
                    l.Add(AuditItem.Ok(tAv, "PROTECCIÓN ACTIVA", det));
                else if (thirdAv.Count > 0)
                    l.Add(AuditItem.Info("Antivirus", "PROTEGIDO POR " + string.Join(", ", thirdAv.ToArray()).ToUpperInvariant(),
                        "Defender está en modo pasivo porque hay otro antivirus activo registrado en Windows. Es normal." + (det.Length > 0 ? " Estado de Defender: " + det : "")));
                else
                    l.Add(AuditItem.Warn(tAv, defFound ? "PROTECCIÓN EN TIEMPO REAL APAGADA" : "SIN ANTIVIRUS DETECTADO",
                        (det.Length > 0 ? det + " " : "") + "No se encontró ningún antivirus activo. Actívalo desde Seguridad de Windows > Protección antivirus y contra amenazas. Si lo desactivó una ISO modificada (AtlasOS, ReviOS...), es una decisión de esa ISO: tenlo en cuenta al descargar archivos."));
            }
            catch (Exception ex) { l.Add(Fail(tAv, ex, logErr)); }

            const string tFw = "Firewall de Windows";
            try
            {
                ManagementScope sc = new ManagementScope(@"\\.\root\StandardCimv2");
                sc.Connect();
                List<string> off = new List<string>(); List<string> on = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT Name, Enabled FROM MSFT_NetFirewallProfile")))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = Str(o, "Name");
                        if (Num(o, "Enabled", 1) == 0) off.Add(n); else on.Add(n);
                    }
                if (off.Count == 0)
                    l.Add(AuditItem.Ok(tFw, "ACTIVO EN TODOS LOS PERFILES", "Perfiles activos: " + string.Join(", ", on.ToArray()) + "."));
                else if (thirdFw.Count > 0)
                    l.Add(AuditItem.Info(tFw, "GESTIONADO POR " + string.Join(", ", thirdFw.ToArray()).ToUpperInvariant(),
                        "El firewall de Windows está apagado en: " + string.Join(", ", off.ToArray()) + ", pero hay otro firewall activo registrado. Es normal."));
                else
                    l.Add(AuditItem.Warn(tFw, "APAGADO EN: " + string.Join(", ", off.ToArray()).ToUpperInvariant(),
                        "Sin firewall, cualquier servicio que escuche en la red queda expuesto (sobre todo en redes públicas o Wi-Fi compartidas). Actívalo en Seguridad de Windows > Firewall y protección de red. Si un juego no conecta, es mejor crear una regla para ese juego que apagar el firewall."));
            }
            catch (Exception ex) { l.Add(Fail(tFw, ex, logErr)); }

            return l;
        }

        // ---------------- Dispositivos con error ----------------
        static string PnpCodeText(int c)
        {
            switch (c)
            {
                case 1: return "no está configurado correctamente";
                case 3: return "driver dañado o falta de memoria";
                case 10: return "el dispositivo no puede iniciar";
                case 12: return "no hay recursos libres suficientes";
                case 14: return "requiere reiniciar el equipo";
                case 18: return "hay que reinstalar los drivers";
                case 19: return "configuración del registro dañada";
                case 21: return "Windows lo está quitando";
                case 22: return "desactivado manualmente";
                case 24: return "no está presente o falta su driver";
                case 28: return "no tiene drivers instalados";
                case 29: return "desactivado por el firmware/BIOS";
                case 31: return "no funciona correctamente (driver no cargó)";
                case 32: return "el servicio del driver está desactivado";
                case 37: return "el driver falló al iniciar";
                case 39: return "driver dañado o ausente";
                case 43: return "Windows lo detuvo porque informó problemas";
                case 45: return "no está conectado actualmente";
                case 52: return "driver sin firma digital válida";
                default: return "código de error " + c;
            }
        }

        public static List<AuditItem> Devices(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Dispositivos con error (Administrador de dispositivos)";
            try
            {
                List<string> bad = new List<string>();
                List<string> benign = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                    foreach (ManagementObject o in s.Get())
                    {
                        if (cancelled()) break;
                        int code = (int)Num(o, "ConfigManagerErrorCode", 0);
                        string n = Str(o, "Name");
                        if (n.Length == 0) n = Str(o, "PNPDeviceID");
                        string line = "• " + n + " — " + PnpCodeText(code) + " (código " + code + ")";
                        if (code == 22 || code == 45) benign.Add(line); else bad.Add(line);
                    }
                if (bad.Count > 0)
                {
                    string det = string.Join("\n", bad.GetRange(0, Math.Min(12, bad.Count)).ToArray());
                    if (bad.Count > 12) det += "\n... y " + (bad.Count - 12) + " más.";
                    det += "\nQué hacer: abre el Administrador de dispositivos (Win+X), busca los marcados con ⚠ e instala o reinstala el driver del fabricante. Si es un periférico que ya no usas, puedes desinstalarlo.";
                    if (benign.Count > 0) det += "\nAdemás hay " + benign.Count + " dispositivo(s) desactivados o desconectados (normal).";
                    l.Add(AuditItem.Warn(title, bad.Count + " DISPOSITIVO(S) CON PROBLEMAS", det));
                }
                else if (benign.Count > 0)
                    l.Add(AuditItem.Info(title, "SIN ERRORES (" + benign.Count + " DESACTIVADO/S)", string.Join("\n", benign.GetRange(0, Math.Min(8, benign.Count)).ToArray()) + "\nSon dispositivos desactivados a mano o desconectados: no es un problema."));
                else
                    l.Add(AuditItem.Ok(title, "TODOS LOS DISPOSITIVOS FUNCIONAN", "Ningún dispositivo reporta errores de driver o de hardware."));
            }
            catch (Exception ex) { l.Add(Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Salud física de los discos ----------------
        public static List<AuditItem> Disks(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Salud del disco";
            try
            {
                ManagementScope sc = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                sc.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject d in s.Get())
                    {
                        if (cancelled()) break;
                        string name = Str(d, "FriendlyName");
                        long media = Num(d, "MediaType", 0);
                        long bus = Num(d, "BusType", 0);
                        long health = Num(d, "HealthStatus", 5);
                        long size = Num(d, "Size", -1);
                        string kind = bus == 17 ? "NVMe" : media == 4 ? "SSD" : media == 3 ? "HDD" : bus == 7 ? "USB" : "Disco";
                        bool hdd = media == 3;

                        long wear = -1, temp = -1, tempMax = -1, rdErr = -1, rdUnc = -1, wrErr = -1, wrUnc = -1, hours = -1;
                        try
                        {
                            foreach (ManagementObject r in d.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                wear = Num(r, "Wear", -1);
                                temp = Num(r, "Temperature", -1);
                                tempMax = Num(r, "TemperatureMax", -1);
                                rdErr = Num(r, "ReadErrorsTotal", -1);
                                rdUnc = Num(r, "ReadErrorsUncorrected", -1);
                                wrErr = Num(r, "WriteErrorsTotal", -1);
                                wrUnc = Num(r, "WriteErrorsUncorrected", -1);
                                hours = Num(r, "PowerOnHours", -1);
                                break;
                            }
                        }
                        catch (Exception ex) { logErr("Contadores de fiabilidad de " + name + ": " + ex.Message); }

                        List<string> problems = new List<string>();
                        if (health == 1) problems.Add("Windows marca el disco con ADVERTENCIA de salud");
                        if (health == 2) problems.Add("Windows marca el disco como NO SALUDABLE");
                        if (wear >= 80) problems.Add("desgaste del " + wear + " % de su vida útil");
                        if (temp > 0 && temp >= (hdd ? 50 : 60)) problems.Add("temperatura alta (" + temp + " °C)");
                        if (rdUnc > 0) problems.Add(rdUnc + " errores de lectura no corregidos");
                        if (wrUnc > 0) problems.Add(wrUnc + " errores de escritura no corregidos");

                        string det = kind + (size > 0 ? " de " + U.Fmt(size) : "") +
                            ". Salud: " + (health == 0 ? "correcta" : health == 1 ? "advertencia" : health == 2 ? "mala" : "desconocida") +
                            ". Desgaste: " + (wear >= 0 ? wear + " %" : "n/d") +
                            ". Temperatura: " + (temp > 0 ? temp + " °C" : "n/d") + (tempMax > 0 ? " (máx. registrada " + tempMax + " °C)" : "") +
                            ". Errores lectura/escritura: " + (rdErr >= 0 ? rdErr.ToString() : "n/d") + " / " + (wrErr >= 0 ? wrErr.ToString() : "n/d") +
                            " (no corregidos: " + (rdUnc >= 0 ? rdUnc.ToString() : "n/d") + " / " + (wrUnc >= 0 ? wrUnc.ToString() : "n/d") + ")" +
                            ". Horas encendido: " + (hours >= 0 ? hours.ToString("N0") : "n/d") + ".";
                        string t = title + " · " + name;
                        if (problems.Count > 0)
                            l.Add(AuditItem.Warn(t, string.Join(", ", problems.ToArray()).ToUpperInvariant(),
                                det + "\nQué hacer: haz copia de seguridad de lo importante cuanto antes. Si es temperatura, mejora el flujo de aire o pon un disipador al NVMe. Si son errores o desgaste, planifica reemplazar el disco y revisa cables SATA/USB."));
                        else
                            l.Add(AuditItem.Ok(t, "SIN PROBLEMAS DETECTADOS", det + (wear < 0 && temp < 0 ? " (El controlador no expone contadores de fiabilidad: es habitual en discos USB y algunos RAID.)" : "")));
                    }
                if (l.Count == 0) l.Add(AuditItem.Info(title, "SIN DISCOS", "Windows Storage no devolvió discos físicos."));
            }
            catch (Exception ex) { l.Add(Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Eventos críticos de los últimos 30 días ----------------
        const string Last30 = "TimeCreated[timediff(@SystemTime) <= 2592000000]";
        const int MaxEvents = 5000;

        static void CountEvents(string xpath, Func<bool> cancelled, out int count, out DateTime last)
        {
            count = 0;
            last = DateTime.MinValue;
            EventLogQuery q = new EventLogQuery("System", PathType.LogName, xpath);
            q.ReverseDirection = true;   // el primero es el más reciente
            using (EventLogReader r = new EventLogReader(q))
            {
                EventRecord rec;
                while ((rec = r.ReadEvent()) != null)
                {
                    using (rec)
                    {
                        if (count == 0 && rec.TimeCreated.HasValue) last = rec.TimeCreated.Value;
                    }
                    count++;
                    if (count >= MaxEvents) break;
                    if ((count & 63) == 0 && cancelled()) throw new OperationCanceledException();
                }
            }
        }

        public static List<AuditItem> Events(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            string[] titles = {
                "Apagados inesperados (Kernel-Power 41)",
                "Errores de hardware (WHEA-Logger)",
                "Reinicios del driver de video (Display 4101)",
                "Pantallazos azules (BugCheck 1001)",
                "Errores de disco (Disk 7 / 11 / 51 / 153)"
            };
            string[] queries = {
                "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) and " + Last30 + "]]",
                "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and " + Last30 + "]]",
                "*[System[Provider[@Name='Display'] and (EventID=4101) and " + Last30 + "]]",
                "*[System[(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] or Provider[@Name='BugCheck']) and (EventID=1001) and " + Last30 + "]]",
                "*[System[Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51 or EventID=153) and " + Last30 + "]]"
            };
            string[] advice = {
                "El equipo se apagó o reinició sin cerrar Windows. Si fueron cortes de luz o apagados con el botón, ignóralo. Si pasa jugando: suele ser la fuente (PSU) insuficiente, temperatura, o un overclock/undervolt inestable.",
                "El hardware informó errores (CPU, RAM, PCIe). Unos pocos \"corregidos\" pueden ser normales; muchos o \"fatales\" suelen indicar overclock / XMP / undervolt inestable o un componente fallando. Prueba volver la BIOS a valores por defecto y comparar.",
                "El driver de la GPU dejó de responder y Windows lo reinició (pantalla negra o tirón). Causas típicas: overclock de GPU, driver dañado (reinstálalo limpio con DDU) o temperatura alta.",
                "Windows tuvo pantallazos azules. Los minidumps están en C:\\Windows\\Minidump: analízalos con WhoCrashed o BlueScreenView ANTES de usar la limpieza de temporales de la pestaña 3, que los borra.",
                "El disco reportó errores de lectura, bloques dañados o reintentos de E/S. Haz copia de seguridad, revisa el cable SATA/USB y mira la sección \"Salud del disco\"."
            };

            for (int i = 0; i < titles.Length; i++)
            {
                if (cancelled())
                {
                    l.Add(AuditItem.Info(titles[i], "ANÁLISIS DETENIDO", "Se canceló antes de revisar este grupo de eventos."));
                    continue;
                }
                try
                {
                    int count; DateTime last;
                    CountEvents(queries[i], cancelled, out count, out last);
                    if (count == 0)
                        l.Add(AuditItem.Ok(titles[i], "SIN EVENTOS EN 30 DÍAS", "No se registraron eventos de este tipo en el último mes."));
                    else
                        l.Add(AuditItem.Warn(titles[i], (count >= MaxEvents ? MaxEvents + "+" : count.ToString()) + " EN 30 DÍAS · ÚLTIMO " + last.ToString("dd/MM/yyyy HH:mm"), advice[i]));
                }
                catch (OperationCanceledException)
                {
                    l.Add(AuditItem.Info(titles[i], "ANÁLISIS DETENIDO", "Se canceló mientras se contaban estos eventos."));
                }
                catch (Exception ex) { l.Add(Fail(titles[i], ex, logErr)); }
            }
            return l;
        }
    }

    // ========================================================================
    //  Auditoría de registro y persistencia (pestaña 7) - SOLO LECTURA
    // ========================================================================
    static class SecAudit
    {
        const string WhatToDoStartup = "Qué hacer: si no reconoces el programa, busca el archivo, analízalo con Defender (clic derecho > Examinar) o en virustotal.com y, si sobra, desactívalo desde «Programas de Inicio» en la pestaña 3. No borres entradas a ciegas.";

        static RegistryKey OpenKey(string hive, string sub)
        {
            RegistryKey b = RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
            try { return b.OpenSubKey(sub, false); }
            finally { b.Dispose(); }
        }

        static string RawStr(RegistryKey k, string name)
        {
            object o = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return o == null ? null : Convert.ToString(o);
        }

        static string Lower(string s) { return Environment.ExpandEnvironmentVariables(s ?? "").Trim().ToLowerInvariant(); }

        static string Dir(string p) { return (p ?? "").TrimEnd('\\').ToLowerInvariant() + "\\"; }

        static string UserProfile { get { return Dir(Environment.GetEnvironmentVariable("USERPROFILE")); } }

        // Extrae el ejecutable de una línea de comando ("C:\x\a.exe" -arg  /  C:\x\a.exe -arg)
        static string ExePart(string cmd)
        {
            string c = Environment.ExpandEnvironmentVariables(cmd ?? "").Trim();
            if (c.StartsWith("\""))
            {
                int q = c.IndexOf('"', 1);
                return q > 1 ? c.Substring(1, q - 1) : c.Trim('"');
            }
            Match m = Regex.Match(c, @"^(.+?\.(exe|com|bat|cmd|vbs|vbe|js|jse|wsf|ps1|scr|lnk))(\s|$)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            int sp = c.IndexOf(' ');
            return sp > 0 ? c.Substring(0, sp) : c;
        }

        // ---------------- Run / RunOnce ----------------
        public static List<AuditItem> RunKeys(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            string[,] locs = {
                { "HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run" },
                { "HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce" },
                { "HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" },
                { "HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce" },
                { "HKCU", @"Software\Microsoft\Windows\CurrentVersion\Run" },
                { "HKCU", @"Software\Microsoft\Windows\CurrentVersion\RunOnce" },
                { "HKCU", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" },
                { "HKCU", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce" }
            };
            string temp = Dir(Path.GetTempPath());
            string roaming = Dir(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            string downloads = UserProfile + "downloads\\";
            List<string> all = new List<string>();
            int warned = 0;

            for (int i = 0; i < locs.GetLength(0); i++)
            {
                if (cancelled()) break;
                string hive = locs[i, 0], sub = locs[i, 1];
                string where = hive + "\\" + sub.Replace(@"Microsoft\Windows\CurrentVersion\", "…\\");
                try
                {
                    using (RegistryKey k = OpenKey(hive, sub))
                    {
                        if (k == null) continue;
                        foreach (string name in k.GetValueNames())
                        {
                            string raw = RawStr(k, name) ?? "";
                            if (raw.Trim().Length == 0) continue;
                            string disp = name.Length > 0 ? name : "(predeterminado)";
                            all.Add("• " + disp + "  [" + where + "]");

                            string cmd = Lower(raw);
                            string exe = ExePart(raw);
                            List<string> reasons = new List<string>();
                            bool strong = false;
                            if (cmd.Contains(temp) || cmd.Contains("\\temp\\") || cmd.Contains("%temp%")) reasons.Add("se ejecuta desde una carpeta temporal");
                            if (cmd.Contains(roaming)) reasons.Add("se ejecuta desde %APPDATA% (Roaming)");
                            if (cmd.Contains(downloads) || cmd.Contains("\\downloads\\")) reasons.Add("se ejecuta desde la carpeta Descargas");
                            if (cmd.Contains("\\users\\public\\")) reasons.Add("se ejecuta desde C:\\Users\\Public");
                            if (Regex.IsMatch(cmd, @"\.(vbs|vbe|js|jse|wsf|wsh|ps1|bat|cmd)\b")) { reasons.Add("lanza un script (.vbs/.js/.ps1/.bat...)"); strong = true; }
                            if (Regex.IsMatch(cmd, @"\b(wscript|cscript|mshta)(\.exe)?\b")) { reasons.Add("usa un intérprete de scripts (wscript/cscript/mshta)"); strong = true; }
                            if (Regex.IsMatch(cmd, @"powershell(\.exe)?\b.*\s-(e|en|enc|encodedcommand)\s", RegexOptions.IgnoreCase)) { reasons.Add("ejecuta PowerShell con un comando codificado"); strong = true; }

                            string t = "Inicio automático · " + disp;
                            string detail = "Ubicación: " + hive + "\\" + sub + "\nComando: " + raw + "\n";
                            if (reasons.Count > 0)
                            {
                                warned++;
                                string meaning = strong
                                    ? "Qué significa: arrancar scripts al iniciar sesión es una técnica muy usada por malware, aunque algunas herramientas legítimas (scripts propios, utilidades de empresa) también lo hacen."
                                    : "Qué significa: es inusual, revísalo. Los programas instalados normalmente arrancan desde Program Files o %LOCALAPPDATA%; algunas apps portables o actualizadores legítimos sí usan estas carpetas.";
                                l.Add(AuditItem.Warn(t, (strong ? "SOSPECHOSO: " : "INUSUAL: ") + string.Join(", ", reasons.ToArray()).ToUpperInvariant(),
                                    detail + meaning + "\n" + WhatToDoStartup));
                            }
                            else if (exe.IndexOf('\\') >= 0 && !File.Exists(exe))
                            {
                                l.Add(AuditItem.Info(t, "APUNTA A UN ARCHIVO QUE NO EXISTE",
                                    detail + "Suele ser un resto de un programa desinstalado: no hace daño, solo falla en silencio al iniciar. Puedes desactivarlo desde «Programas de Inicio» en la pestaña 3."));
                            }
                        }
                    }
                }
                catch (Exception ex) { logErr("Run/RunOnce " + hive + "\\" + sub + ": " + ex.Message); }
            }

            string summary = all.Count == 0 ? "No hay entradas en Run ni RunOnce." :
                string.Join("\n", all.GetRange(0, Math.Min(25, all.Count)).ToArray()) + (all.Count > 25 ? "\n... y " + (all.Count - 25) + " más." : "");
            AuditItem head = warned == 0
                ? AuditItem.Ok("Programas de inicio en el registro (Run / RunOnce)", all.Count + " ENTRADA(S), NINGUNA SOSPECHOSA", summary)
                : AuditItem.Warn("Programas de inicio en el registro (Run / RunOnce)", all.Count + " ENTRADA(S), " + warned + " PARA REVISAR", summary);
            l.Insert(0, head);
            return l;
        }

        // ---------------- Winlogon ----------------
        public static List<AuditItem> Winlogon(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Winlogon (Shell y Userinit)";
            const string wl = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
            try
            {
                string win = Dir(Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows");
                List<string> probs = new List<string>();
                List<string> vals = new List<string>();

                string shell = null, userinit = null, userShell = null;
                using (RegistryKey k = OpenKey("HKLM", wl))
                    if (k != null) { shell = RawStr(k, "Shell"); userinit = RawStr(k, "Userinit"); }
                using (RegistryKey k = OpenKey("HKCU", wl))
                    if (k != null) userShell = RawStr(k, "Shell");

                vals.Add("HKLM Shell = " + (shell ?? "(no existe)"));
                vals.Add("HKLM Userinit = " + (userinit ?? "(no existe)"));
                if (userShell != null) vals.Add("HKCU Shell = " + userShell);

                string sh = Lower(shell);
                if (sh.Length > 0 && sh != "explorer.exe" && sh != win + "explorer.exe")
                    probs.Add("Shell no es explorer.exe");
                if (userShell != null)
                {
                    string us = Lower(userShell);
                    if (us.Length > 0 && us != "explorer.exe" && us != win + "explorer.exe")
                        probs.Add("hay un Shell distinto definido solo para tu usuario (HKCU)");
                }

                string ui = Lower(userinit);
                List<string> parts = new List<string>();
                foreach (string p in ui.Split(',')) if (p.Trim().Length > 0) parts.Add(p.Trim().Trim('"'));
                string expected = win + "system32\\userinit.exe";
                bool uiOk = parts.Count == 1 && (parts[0] == expected || parts[0] == "userinit.exe" || parts[0] == "userinit");
                if (ui.Length > 0 && !uiOk) probs.Add(parts.Count > 1 ? "Userinit ejecuta programas adicionales" : "Userinit no apunta a userinit.exe");

                string detail = string.Join("\n", vals.ToArray()) + "\n";
                if (probs.Count == 0)
                    l.Add(AuditItem.Ok(title, "VALORES CORRECTOS", detail + "Windows inicia el escritorio de la forma estándar."));
                else
                    l.Add(AuditItem.Warn(title, string.Join(", ", probs.ToArray()).ToUpperInvariant(),
                        detail + "Qué significa: Winlogon decide qué se ejecuta al iniciar sesión. Lo esperado es Shell = explorer.exe y Userinit = C:\\Windows\\system32\\userinit.exe, (con la coma). Un valor distinto puede ser un reemplazo de escritorio que instalaste a propósito (modo kiosco, shells alternativos) o una técnica de persistencia de malware.\nQué hacer: si no instalaste nada de eso, analiza el equipo con Defender (examen sin conexión) antes de corregir los valores a mano."));
            }
            catch (Exception ex) { l.Add(Diag.Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Image File Execution Options ----------------
        static readonly string[] KnownDebuggers = { "procexp", "systeminformer", "processhacker", "vsjitdebugger" };

        public static List<AuditItem> Ifeo(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Image File Execution Options (Debugger)";
            string[] roots = {
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Image File Execution Options"
            };
            int total = 0;
            try
            {
                foreach (string root in roots)
                {
                    using (RegistryKey k = OpenKey("HKLM", root))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            if (cancelled()) break;
                            try
                            {
                                using (RegistryKey s = k.OpenSubKey(sub, false))
                                {
                                    if (s == null) continue;
                                    string dbg = RawStr(s, "Debugger");
                                    if (string.IsNullOrEmpty(dbg)) continue;
                                    total++;
                                    string low = dbg.ToLowerInvariant();
                                    bool known = false;
                                    foreach (string kd in KnownDebuggers) if (low.Contains(kd)) known = true;
                                    string t = "IFEO · " + sub + (root.Contains("WOW6432Node") ? " (32 bits)" : "");
                                    string det = "Al abrir " + sub + ", Windows ejecuta en su lugar: " + dbg + "\n";
                                    if (known)
                                        l.Add(AuditItem.Info(t, "REEMPLAZO CONOCIDO",
                                            det + "Es lo que hacen Process Explorer, System Informer o Visual Studio cuando les pides reemplazar o depurar ese programa. Es normal si instalaste esa herramienta."));
                                    else
                                        l.Add(AuditItem.Warn(t, "DEBUGGER DESCONOCIDO",
                                            det + "Qué significa: esta clave hace que un programa se abra a través de otro. Se usa legítimamente para depurar, pero también la usa malware para activarse o para bloquear antivirus y herramientas (apuntando a un archivo que no existe).\nQué hacer: si no lo configuraste tú, analiza el equipo con Defender. Para quitarlo hay que borrar el valor «Debugger» de esa clave en regedit (ApexWin no lo modifica)."));
                                }
                            }
                            catch (Exception ex) { logErr("IFEO " + sub + ": " + ex.Message); }
                        }
                    }
                }
                if (total == 0)
                    l.Add(AuditItem.Ok(title, "SIN REDIRECCIONES", "Ningún programa está configurado para abrirse a través de otro."));
            }
            catch (Exception ex) { l.Add(Diag.Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- AppInit_DLLs ----------------
        public static List<AuditItem> AppInit(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            string[] roots = {
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Windows"
            };
            foreach (string root in roots)
            {
                string title = "AppInit_DLLs" + (root.Contains("WOW6432Node") ? " (32 bits)" : " (64 bits)");
                try
                {
                    using (RegistryKey k = OpenKey("HKLM", root))
                    {
                        if (k == null) continue;
                        string dlls = (RawStr(k, "AppInit_DLLs") ?? "").Trim();
                        object lo = k.GetValue("LoadAppInit_DLLs");
                        int load = lo == null ? 0 : Convert.ToInt32(lo);
                        string det = "AppInit_DLLs = " + (dlls.Length > 0 ? dlls : "(vacío)") + "\nLoadAppInit_DLLs = " + load + "\n";
                        if (dlls.Length == 0 && load != 1)
                            l.Add(AuditItem.Ok(title, "DESACTIVADO", det + "Ninguna DLL se inyecta automáticamente en los programas."));
                        else
                            l.Add(AuditItem.Warn(title, dlls.Length > 0 ? "HAY DLLs CONFIGURADAS" : "MECANISMO HABILITADO (SIN DLLs)",
                                det + "Qué significa: AppInit_DLLs carga esas DLL dentro de casi todos los programas con ventana. Es un mecanismo antiguo que hoy usan sobre todo malware y algunos programas viejos (ciertos antivirus o utilidades de teclado/ratón). Con Secure Boot activo, Windows lo ignora.\nQué hacer: si no reconoces la DLL, búscala y analízala con Defender o VirusTotal. ApexWin no modifica este valor."));
                    }
                }
                catch (Exception ex) { l.Add(Diag.Fail(title, ex, logErr)); }
            }
            return l;
        }

        // ---------------- Exclusiones de Defender ----------------
        static readonly string[] RiskyExt = { "exe", "dll", "ps1", "bat", "cmd", "vbs", "js", "scr", "com", "msi", "lnk", "hta" };
        static readonly string[] RiskyProc = { "powershell.exe", "pwsh.exe", "cmd.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "explorer.exe" };

        public static List<AuditItem> DefenderExclusions(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Exclusiones de Microsoft Defender";
            try
            {
                // Cada valor sale en Base64 (UTF-8) para no depender del code page de la consola
                string ps = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; try { $p = Get-MpPreference; " +
                            "function o($t,$v){ foreach($x in @($v)){ if($x){ Write-Output ($t + '|' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$x))) } } }; " +
                            "o 'P' $p.ExclusionPath; o 'E' $p.ExclusionExtension; o 'X' $p.ExclusionProcess; Write-Output 'OK|' } " +
                            "catch { Write-Output ('ERR|' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_.Exception.Message))) }";
                string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
                int ec;
                string outp = U.Run(U.SysExe(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, 60000, out ec);

                List<string> paths = new List<string>(), exts = new List<string>(), procs = new List<string>();
                string err = null; bool ok = false;
                foreach (string line in outp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int bar = line.IndexOf('|');
                    if (bar < 0) continue;
                    string tag = line.Substring(0, bar).Trim();
                    string val = "";
                    if (bar + 1 < line.Length)
                    {
                        try { val = Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(bar + 1).Trim())); }
                        catch (FormatException) { val = line.Substring(bar + 1).Trim(); }
                    }
                    if (tag == "P") paths.Add(val);
                    else if (tag == "E") exts.Add(val);
                    else if (tag == "X") procs.Add(val);
                    else if (tag == "OK") ok = true;
                    else if (tag == "ERR") err = val;
                }

                if (!ok)
                {
                    if (err == null) err = ec == -2 ? "PowerShell no respondió en 60 segundos" : outp.Trim();
                    logErr("Get-MpPreference: " + err);
                    l.Add(AuditItem.Info(title, "NO SE PUDO LEER",
                        "Defender no respondió (" + err + "). Es lo esperado si usas otro antivirus o si una ISO modificada quitó Defender: en ese caso las exclusiones se revisan en tu antivirus."));
                    return l;
                }

                bool adminMsg = false;
                foreach (List<string> lst in new List<string>[] { paths, exts, procs })
                    foreach (string v in lst) if (v.StartsWith("N/A", StringComparison.OrdinalIgnoreCase)) adminMsg = true;
                if (adminMsg)
                {
                    l.Add(AuditItem.Info(title, "REQUIERE ADMINISTRADOR", "Windows solo muestra las exclusiones a un Administrador. Reinicia ApexWin como Administrador y vuelve a analizar."));
                    return l;
                }

                string up = UserProfile;
                string win = Dir(Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows");
                string pf = Dir(Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files");
                List<string> risky = new List<string>();
                List<string> lines = new List<string>();

                foreach (string p in paths)
                {
                    string lp = Dir(Lower(p));
                    string why = null;
                    if (lp.Length <= 4 || lp == "*\\") why = "excluye una unidad entera";
                    else if (lp == win || lp == pf || lp == win + "system32\\") why = "excluye una carpeta del sistema completa";
                    else if (lp.Contains("\\downloads\\") || lp.Contains("\\descargas\\")) why = "excluye Descargas";
                    else if (lp.Contains("\\temp\\") || lp.Contains("\\tmp\\")) why = "excluye una carpeta temporal";
                    else if (lp.Contains("\\users\\public\\")) why = "excluye la carpeta Public";
                    else if (lp.StartsWith(up) || lp == up || lp.Contains("\\appdata\\")) why = "excluye una carpeta de tu perfil de usuario";
                    lines.Add("• Carpeta: " + p + (why != null ? "   ⚠ " + why : ""));
                    if (why != null) risky.Add(p + " (" + why + ")");
                }
                foreach (string e in exts)
                {
                    string le = e.Trim().TrimStart('*').TrimStart('.').ToLowerInvariant();
                    bool bad = Array.IndexOf(RiskyExt, le) >= 0;
                    lines.Add("• Extensión: " + e + (bad ? "   ⚠ tipo ejecutable" : ""));
                    if (bad) risky.Add("." + le + " (tipo de archivo ejecutable)");
                }
                foreach (string x in procs)
                {
                    string lx = Lower(x);
                    string why = null;
                    if (Array.IndexOf(RiskyProc, Path.GetFileName(lx)) >= 0) why = "proceso del sistema usado por scripts";
                    else if (lx.StartsWith(up) || lx.Contains("\\downloads\\") || lx.Contains("\\temp\\")) why = "proceso en carpeta de usuario";
                    lines.Add("• Proceso: " + x + (why != null ? "   ⚠ " + why : ""));
                    if (why != null) risky.Add(x + " (" + why + ")");
                }

                if (lines.Count == 0)
                    l.Add(AuditItem.Ok(title, "SIN EXCLUSIONES", "Defender analiza todas las carpetas, extensiones y procesos."));
                else if (risky.Count == 0)
                    l.Add(AuditItem.Info(title, lines.Count + " EXCLUSIÓN(ES), NINGUNA DE RIESGO",
                        string.Join("\n", lines.ToArray()) + "\nEs habitual excluir carpetas de juegos o de desarrollo para mejorar el rendimiento. Revisa que las reconozcas."));
                else
                    l.Add(AuditItem.Warn(title, risky.Count + " EXCLUSIÓN(ES) PARA REVISAR",
                        string.Join("\n", lines.ToArray()) + "\nQué significa: Defender no analiza lo excluido. Excluir Descargas, Temp, tu perfil o tipos ejecutables deja abierta justo la puerta por la que suele entrar el malware (y algunos malware se agregan exclusiones solos). Puede haberlo hecho un programa o tú mismo para evitar un falso positivo.\nQué hacer: si no recuerdas haberla agregado, quítala en Seguridad de Windows > Protección antivirus y contra amenazas > Administrar la configuración > Exclusiones."));
            }
            catch (Exception ex) { l.Add(Diag.Fail(title, ex, logErr)); }
            return l;
        }

        // ---------------- Archivo hosts ----------------
        static readonly string[] MsDomains = { "microsoft.com", "windowsupdate", "windows.com", "windows.net", "msftncsi", "msftconnecttest", "live.com", "office.com", "xboxlive" };
        static readonly string[] GameDomains = {
            "riotgames", "riotcdn", "leagueoflegends", "playvalorant",
            "steampowered", "steamcommunity", "steamstatic", "steamcontent", "steamserver", "valvesoftware"
        };
        static readonly string[] AvDomains = {
            "kaspersky", "eset.com", "avast", "avg.com", "bitdefender", "malwarebytes", "norton", "mcafee", "sophos",
            "trendmicro", "symantec", "f-secure", "avira", "virustotal", "emsisoft", "drweb", "pandasecurity"
        };

        // 0 = no crítico, 1 = Microsoft, 2 = juegos, 3 = antivirus
        static int DomainKind(string host)
        {
            foreach (string c in AvDomains) if (host.Contains(c)) return 3;
            foreach (string c in GameDomains) if (host.Contains(c)) return 2;
            foreach (string c in MsDomains) if (host.Contains(c)) return 1;
            return 0;
        }
        static readonly string[] UpdateOrAvMicrosoft = { "windowsupdate", "update.microsoft", "delivery.mp.microsoft", "wdcp", "wd.microsoft", "defender", "smartscreen", "msftncsi", "msftconnecttest" };

        public static List<AuditItem> Hosts(Func<bool> cancelled, Action<string> logErr)
        {
            List<AuditItem> l = new List<AuditItem>();
            const string title = "Archivo hosts";
            try
            {
                string path = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows", @"System32\drivers\etc\hosts");
                if (!File.Exists(path))
                {
                    l.Add(AuditItem.Info(title, "NO EXISTE", "No hay archivo hosts: Windows usa solo DNS. No es un problema."));
                    return l;
                }
                List<string> custom = new List<string>();
                List<string> critical = new List<string>();
                bool hitsUpdateOrAv = false, hitsGames = false;
                int n = 0;
                foreach (string rawLine in File.ReadAllLines(path, Encoding.Default))
                {
                    if ((++n & 1023) == 0 && cancelled()) break;
                    string line = rawLine;
                    int hash = line.IndexOf('#');
                    if (hash >= 0) line = line.Substring(0, hash);
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    string ip = parts[0];
                    bool onlyLocalhost = true;
                    for (int i = 1; i < parts.Length; i++) if (!parts[i].Equals("localhost", StringComparison.OrdinalIgnoreCase)) onlyLocalhost = false;
                    if (onlyLocalhost && (ip == "127.0.0.1" || ip == "::1")) continue;

                    custom.Add(line);
                    bool block = ip == "0.0.0.0" || ip.StartsWith("127.") || ip == "::1" || ip == "::";
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string h = parts[i].ToLowerInvariant();
                        int kind = DomainKind(h);
                        if (kind == 0) continue;
                        critical.Add("• " + h + " → " + ip + (block ? "  (BLOQUEADO)" : "  (REDIRIGIDO)"));
                        if (kind == 3) hitsUpdateOrAv = true;
                        if (kind == 2) hitsGames = true;
                        if (kind == 1) foreach (string u in UpdateOrAvMicrosoft) if (h.Contains(u)) hitsUpdateOrAv = true;
                    }
                }

                if (custom.Count == 0)
                {
                    l.Add(AuditItem.Ok(title, "SIN ENTRADAS PERSONALIZADAS", "El archivo hosts solo tiene comentarios o las entradas por defecto de localhost."));
                    return l;
                }

                string list = string.Join("\n", custom.GetRange(0, Math.Min(15, custom.Count)).ToArray()) + (custom.Count > 15 ? "\n... y " + (custom.Count - 15) + " línea(s) más." : "");
                if (critical.Count == 0)
                {
                    l.Add(AuditItem.Info(title, custom.Count + " ENTRADA(S) PERSONALIZADA(S)",
                        list + "\nNinguna afecta a Microsoft, juegos ni antivirus. Suelen ser bloqueadores de publicidad o entradas de desarrollo: revisa que las reconozcas."));
                    return l;
                }

                string crit = string.Join("\n", critical.GetRange(0, Math.Min(20, critical.Count)).ToArray()) + (critical.Count > 20 ? "\n... y " + (critical.Count - 20) + " más." : "");
                string meaning = "Qué significa: el archivo hosts tiene prioridad sobre el DNS. ";
                if (hitsUpdateOrAv) meaning += "Bloquear Windows Update, Defender o un antivirus impide recibir parches y firmas de seguridad, y es algo que hace el malware para protegerse. ";
                if (hitsGames) meaning += "Bloquear o redirigir Steam o Riot puede romper descargas, el inicio de sesión o el anticheat (Vanguard). ";
                meaning += "Si solo bloqueaste telemetría de Microsoft a propósito (herramientas de privacidad o ISOs modificadas) es esperable, aunque a veces rompe la Store o Xbox.";
                l.Add(AuditItem.Warn(title, critical.Count + " DOMINIO(S) CRÍTICO(S) " + (hitsUpdateOrAv ? "· INCLUYE ACTUALIZACIONES/ANTIVIRUS" : "AFECTADO(S)"),
                    crit + "\n" + meaning + "\nQué hacer: si no lo hiciste tú, abre el Bloc de notas como Administrador, edita " + path + " y borra esas líneas (ApexWin no modifica el archivo)."));
            }
            catch (Exception ex) { l.Add(Diag.Fail(title, ex, logErr)); }
            return l;
        }
    }

    // ========================================================================
    //  Ejecutor de auditorías por secciones (pestañas 6 y 7)
    // ========================================================================
    class AuditRunner
    {
        readonly Control owner;
        readonly FlowLayoutPanel panel;
        readonly RichTextBox log;
        readonly List<AuditSection> sections;
        volatile bool cancel;
        volatile bool running;
        public bool Started;
        public Action StateChanged;

        public AuditRunner(Control owner, FlowLayoutPanel panel, RichTextBox log, List<AuditSection> sections)
        {
            this.owner = owner; this.panel = panel; this.log = log; this.sections = sections;
        }

        public bool Running { get { return running; } }
        public void Cancel() { cancel = true; }

        void Post(Action a)
        {
            try { if (!owner.IsDisposed && owner.IsHandleCreated) owner.BeginInvoke(a); }
            catch (Exception ex) { Debug.WriteLine("AuditRunner.Post: " + ex.Message); }
        }

        void Notify() { if (StateChanged != null) StateChanged(); }

        public void Start()
        {
            if (running) return;
            Started = true;
            cancel = false;
            running = true;
            panel.Controls.Clear();
            Label[] holders = new Label[sections.Count];
            for (int i = 0; i < sections.Count; i++)
            {
                Label h = Ui.Lbl("⏳ Analizando: " + sections[i].Name + "...", 10f, Ui.Muted, true);
                h.AutoSize = true;
                h.Margin = new Padding(0, 0, 0, 10);
                panel.Controls.Add(h);
                holders[i] = h;
            }
            Notify();
            Ui.Append(log, "Análisis iniciado (" + sections.Count + " secciones).");

            Action<string> logErr = delegate(string s) { Ui.Append(log, "ERROR " + s); };
            Func<bool> isCancelled = delegate { return cancel; };

            Thread t = new Thread(delegate()
            {
                for (int i = 0; i < sections.Count; i++)
                {
                    AuditSection sec = sections[i];
                    List<AuditItem> items;
                    if (cancel)
                    {
                        items = new List<AuditItem>();
                        items.Add(AuditItem.Info(sec.Name, "ANÁLISIS DETENIDO", "Pulsa «Re-analizar» para revisar esta sección."));
                    }
                    else
                    {
                        try { items = sec.Fn(isCancelled, logErr); }
                        catch (Exception ex)
                        {
                            logErr(sec.Name + ": " + ex.Message);
                            items = new List<AuditItem>();
                            items.Add(AuditItem.Info(sec.Name, "NO SE PUDO VERIFICAR", ex.Message));
                        }
                    }
                    Label holder = holders[i];
                    List<AuditItem> res = items;
                    Post(delegate { Replace(holder, res); });
                }
                Post(delegate
                {
                    running = false;
                    Ui.Append(log, cancel ? "Análisis detenido por el usuario." : "Análisis completado.");
                    Notify();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void Replace(Label holder, List<AuditItem> items)
        {
            if (panel.IsDisposed) return;
            int pos = panel.Controls.GetChildIndex(holder, false);
            if (pos < 0) return;
            int w = Math.Max(700, panel.ClientSize.Width - 40);
            panel.SuspendLayout();
            panel.Controls.Remove(holder);
            holder.Dispose();
            foreach (AuditItem it in items)
            {
                Panel card = Ui.AuditCard(it, w);
                panel.Controls.Add(card);
                panel.Controls.SetChildIndex(card, pos++);
            }
            panel.ResumeLayout();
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
    //  MODO 2: One-Shot (cierra apps + otros juegos abiertos, pausa Wallpaper Engine y lanza)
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
        public bool Close, Temp, Web, DoCache, Recycle, Ping, Relaunch;
    }

    static class Maint
    {
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "opera", "firefox" };
        static readonly string[] RelaunchNames = { "chrome", "msedge", "brave", "opera", "firefox", "Discord", "lghub" };

        // Vacía la caché de Delivery Optimization solo con el cmdlet oficial; si falla, se informa y NO se borran carpetas a mano.
        static long CleanDeliveryOptimization(Action<string> log)
        {
            try
            {
                string ps = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; " +
                            "function sz { try { [int64](Get-DeliveryOptimizationPerfSnap).CacheSizeBytes } catch { -1 } }; " +
                            "try { $b = sz; Delete-DeliveryOptimizationCache -Force; $a = sz; Write-Output ('OK|' + $b + '|' + $a) } " +
                            "catch { Write-Output ('ERR|' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_.Exception.Message))) }";
                string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
                int ec;
                string outp = U.Run(U.SysExe(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, 120000, out ec);
                foreach (string line in outp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] p = line.Trim().Split('|');
                    if (p[0] == "OK" && p.Length >= 3)
                    {
                        long b, a;
                        long.TryParse(p[1], out b); long.TryParse(p[2], out a);
                        if (b >= 0 && a >= 0)
                        {
                            long freed = Math.Max(0, b - a);
                            log("   Caché de Delivery Optimization vaciada: " + U.Fmt(freed));
                            return freed;
                        }
                        log("   Caché de Delivery Optimization vaciada (Windows no informó el tamaño).");
                        return 0;
                    }
                    if (p[0] == "ERR" && p.Length >= 2)
                    {
                        string msg;
                        try { msg = Encoding.UTF8.GetString(Convert.FromBase64String(p[1])); }
                        catch (Exception dex) { msg = p[1] + " (" + dex.Message + ")"; }
                        log("   No se pudo vaciar la caché de Delivery Optimization: " + msg.Trim() + " (no se borró nada a mano)");
                        return 0;
                    }
                }
                log("   No se pudo vaciar la caché de Delivery Optimization (PowerShell código " + ec + "): " + outp.Trim() + " (no se borró nada a mano)");
            }
            catch (Exception ex) { log("   Error al vaciar la caché de Delivery Optimization: " + ex.Message + " (no se borró nada a mano)"); }
            return 0;
        }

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

            if (o.Web)
            {
                log("[3] Limpieza de caché web de Steam y Discord (se protege userdata, cfg, cookies y sesiones)...");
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

            if (o.DoCache)
            {
                log("[4] Caché de Delivery Optimization (Delete-DeliveryOptimizationCache -Force)...");
                total += CleanDeliveryOptimization(log);
            }

            if (o.Recycle)
            {
                log("[5] Vaciando la Papelera de reciclaje...");
                long rb = 0;
                try
                {
                    Native.SHQUERYRBINFO info = new Native.SHQUERYRBINFO();
                    info.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
                    if (Native.SHQueryRecycleBin(null, ref info) == 0) rb = info.i64Size;
                    Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                    log("   Papelera vaciada: " + U.Fmt(rb));
                    total += rb;
                }
                catch (Exception ex) { log("   No se pudo vaciar la Papelera: " + ex.Message); }
            }

            if (o.Ping)
            {
                log("[6] Test de conexión (ping a 1.1.1.1, solo diagnóstico)...");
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
            l.Add(T(2, "Desactivar Telemetría de Windows y tareas de diagnóstico", "Directivas de telemetría, DiagTrack, CEIP, Compatibility Appraiser... Efecto real: más privacidad y menos tareas en segundo plano. No sube los FPS.", Telemetry,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", -1) == 0; }, true, false, true));
            l.Add(T(3, "Desactivar Xbox Game Bar, Game DVR y capturas en segundo plano", "Apaga la grabación en segundo plano (que sí consume GPU y disco mientras juegas) y la Game Bar. No afecta a los juegos ni a Xbox/Game Pass.", GameBar,
                delegate { return RegTool.ReadDword(HKCU, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0 && RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 1) == 0; }, false, false, true));
            l.Add(T(4, "Desactivar Widgets, Copilot, Bing en Inicio y sugerencias/anuncios", "Menos procesos de fondo y nada de anuncios ni búsquedas web en Inicio. Directivas de usuario; reversible.", Widgets,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 1) == 0 && RegTool.ReadDword(HKCU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 0) == 1; }, false, false, true));
            l.Add(T(5, "(Opcional) Efectos visuales para máximo rendimiento (manteniendo fuentes legibles)", "Efecto real: quita animaciones, transparencias y sombras; la interfaz responde más rápido y el escritorio usa algo menos de GPU, sobre todo en equipos modestos. No sube los FPS dentro del juego. Contra: Windows se ve más simple. Mantiene ClearType y miniaturas.", Visual,
                delegate { return RegTool.ReadDword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 0) == 3 && RegTool.ReadDword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) == 0; }, false, false, false));
            l.Add(T(6, "Desactivar Delivery Optimization P2P (evita subir updates al jugar)", "Directiva DODownloadMode = 0: Windows deja de subir actualizaciones a otros equipos por tu conexión (sube latencia y ping). Descarga solo desde Microsoft.", DeliveryOpt,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", -1) == 0; }, true, false, true));
            l.Add(T(7, "(Opcional) Desactivar apps en segundo plano de la Store", "Efecto real: las apps de la Store (Teléfono, Correo, Xbox...) dejan de correr en segundo plano: menos procesos y algo menos de RAM/CPU en reposo. Contra: esas apps no muestran notificaciones ni sincronizan hasta que las abras.", BackgroundApps,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 0) == 2; }, true, false, false));
            l.Add(T(8, "(Opcional) Mouse sin aceleración (precisión 1:1 — requiere cerrar sesión)", "Desactiva \"Mejorar la precisión del puntero\": el mismo movimiento de mano siempre mueve lo mismo el cursor. MouseSpeed, MouseThreshold1 y MouseThreshold2 = \"0\". Reversible.", MouseNoAccel,
                delegate { return RegTool.ReadStr(HKCU, @"Control Panel\Mouse", "MouseSpeed", "1") == "0"; }, false, false, false));
            l.Add(T(9, "(Opcional) Desactivar Power Throttling (solo PC de escritorio)", "Efecto real: Windows deja de poner en modo ahorro (EcoQoS) a los programas en segundo plano; en CPUs híbridas (Intel 12.ª gen o posterior) no los manda a los núcleos de eficiencia. Contra: más consumo y temperatura; en CPUs sin núcleos E el efecto es mínimo. Bloqueado en notebooks y Windows modificados.", PowerThrottling,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0) == 1; }, true, true, false));
            l.Add(T(10, "(Opcional) Desactivar hibernación e Inicio rápido", "Libera el archivo hiberfil.sys (varios GB) y evita que el Inicio rápido arrastre problemas de drivers entre reinicios. Bloqueado en notebooks y en Windows modificados.", Hibernate,
                delegate { return RegTool.ReadDword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) == 0; }, true, true, false));
            l.Add(T(11, "Desactivar segundo plano en Chrome / Edge / Brave (directivas)", "Evita que Chrome, Edge (incluido Startup Boost) y Brave sigan consumiendo RAM y CPU después de cerrarlos. Reversible.", BrowserBackground,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", -1) == 0 && RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", -1) == 0; }, false, false, true));
            l.Add(T(12, "No instalar drivers automáticamente desde Windows Update", "Directiva ExcludeWUDriversInQualityUpdate = 1: Windows Update deja de reemplazar tus drivers de GPU/chipset por versiones genéricas o viejas. Los drivers se actualizan desde la web del fabricante. Reversible.", NoWuDrivers,
                delegate { return RegTool.ReadDword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 0) == 1; }, false, false, true));
            l.Add(T(13, "(Opcional) Desactivar la suspensión selectiva USB (solo PC de escritorio)", "En el plan de energía activo: Windows deja de suspender puertos USB inactivos, lo que corrige cortes o demoras de mouse, teclado, auriculares e interfaces de audio USB. Contra: sube un poco el consumo en reposo. Bloqueado en notebooks. Reversible.", UsbSuspend,
                CheckUsbSuspend, false, true, false));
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

        static void BrowserBackground(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\BraveSoftware\Brave", "BackgroundModeEnabled", 0);
            log("   Políticas de cierre real en segundo plano aplicadas a Chrome / Edge / Brave.");
        }

        static void NoWuDrivers(Action<string> log)
        {
            RegTool.Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1);
            log("   Windows Update ya no instalará drivers (ExcludeWUDriversInQualityUpdate = 1).");
        }

        // ---- Tweak 13: suspensión selectiva USB (powercfg, plan activo) ----
        // SubPcie/SetAspm se conservan solo para mostrar y revertir líneas "W" de la versión anterior.
        public const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3", SetUsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
        public const string SubPcie = "501a4d13-42af-4429-9fd1-a8218c268e20", SetAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";

        public static string PowerSettingName(string setting)
        {
            if (setting.Equals(SetUsbSuspend, StringComparison.OrdinalIgnoreCase)) return "Suspensión selectiva USB";
            if (setting.Equals(SetAspm, StringComparison.OrdinalIgnoreCase)) return "ASPM de PCIe (ahorro de energía del enlace)";
            return setting;
        }

        public static string ActiveScheme()
        {
            int ec;
            Match m = Regex.Match(U.Run("powercfg.exe", "/getactivescheme", 8000, out ec), GuidRx);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        // Lee los índices AC/DC de un ajuste. Los dos últimos "0x..." de la salida son AC y DC
        // (así no depende del idioma de Windows). Devuelve false si el plan o el ajuste no existen.
        public static bool QueryPower(string scheme, string sub, string setting, out int ac, out int dc)
        {
            ac = -1; dc = -1;
            int ec;
            string o = U.Run("powercfg.exe", "/query " + scheme + " " + sub + " " + setting, 8000, out ec);
            if (ec != 0) return false;
            MatchCollection m = Regex.Matches(o, "0x([0-9a-fA-F]{8})");
            if (m.Count < 2) return false;
            ac = Convert.ToInt32(m[m.Count - 2].Groups[1].Value, 16);
            dc = Convert.ToInt32(m[m.Count - 1].Groups[1].Value, 16);
            return true;
        }

        static bool CheckUsbSuspend()
        {
            string scheme = ActiveScheme();
            if (scheme == null) return false;
            int ac, dc;
            return QueryPower(scheme, SubUsb, SetUsbSuspend, out ac, out dc) && ac == 0;
        }

        static void UsbSuspend(Action<string> log)
        {
            string scheme = ActiveScheme();
            if (scheme == null) throw new Exception("No se pudo leer el plan de energía activo.");
            string name = PowerSettingName(SetUsbSuspend);
            int ac, dc;
            if (!QueryPower(scheme, SubUsb, SetUsbSuspend, out ac, out dc))
            {
                log("   " + name + ": no disponible en este equipo, no se cambia nada.");
                return;
            }
            if (ac == 0 && dc == 0) { log("   " + name + ": ya estaba desactivada."); return; }
            // Se guarda el valor anterior ANTES de cambiarlo (tipo de línea "W")
            Journal.Append("W\t" + scheme + "\t" + SubUsb + "\t" + SetUsbSuspend + "\t" + ac + "\t" + dc);
            bool okAc = U.RunOk("powercfg.exe", "/setacvalueindex " + scheme + " " + SubUsb + " " + SetUsbSuspend + " 0", 10000);
            bool okDc = U.RunOk("powercfg.exe", "/setdcvalueindex " + scheme + " " + SubUsb + " " + SetUsbSuspend + " 0", 10000);
            if (okAc && okDc) log("   " + name + ": desactivada (antes AC=" + ac + ", DC=" + dc + ").");
            else log("   ERROR: no se pudo cambiar " + name + " (¿permisos de Administrador?)");
            if (!U.RunOk("powercfg.exe", "/setactive " + scheme, 10000))
                log("   ERROR: no se pudo reactivar el plan para aplicar el cambio.");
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

        // Resultado de revertir una línea del diario
        public const int RvOk = 1, RvFail = 0, RvIgnored = -1, RvMarker = -2, RvDeferred = 2;

        // Revierte UNA línea del diario y verifica que haya quedado revertida.
        // Los planes "U" no se borran aquí: se agregan a "schemes" para borrarlos al final (después de reactivar el plan anterior).
        public static int RevertLine(string line, Action<string> log, List<string> schemes)
        {
            if (line == null || line.Trim().Length == 0) return RvMarker;
            string[] p = line.Split('\t');
            switch (p[0])
            {
                case "#":
                    return RvMarker;

                case "V":
                {
                    if (p.Length < 6) { log("   línea de registro incompleta, ignorada"); return RvIgnored; }
                    bool existed = p[5] == "1";
                    string enc = p.Length > 6 ? p[6] : "";
                    RegTool.Restore(p[1], p[2], p[3], p[4], existed, enc);
                    string k2, e2; bool keyEx;
                    bool valEx = RegTool.ReadEncoded(p[1], p[2], p[3], out k2, out e2, out keyEx);
                    bool ok = existed ? (valEx && e2 == enc && k2 == p[4]) : !valEx;
                    if (!ok) { log("   no se pudo restaurar " + p[1] + "\\" + p[2] + " → " + p[3]); return RvFail; }
                    if (!existed && p.Length > 9 && p[9] == "0")
                    {
                        try { if (RegTool.DeleteKeyIfEmpty(p[1], p[2])) log("   clave vacía eliminada: " + p[1] + "\\" + p[2]); }
                        catch (Exception ex) { log("   no se pudo borrar la clave vacía " + p[1] + "\\" + p[2] + ": " + ex.Message); }
                    }
                    return RvOk;
                }

                case "S":
                {
                    if (p.Length < 3) { log("   línea de servicio incompleta, ignorada"); return RvIgnored; }
                    Svc.SetStart(p[1], p[2]);
                    string now = Svc.GetStart(p[1]);
                    if (now == null) { log("   el servicio " + p[1] + " ya no existe"); return RvFail; }
                    if (now != p[2]) { log("   no se pudo restaurar el servicio " + p[1] + " (quedó en " + now + ")"); return RvFail; }
                    return RvOk;
                }

                case "T":
                    if (p.Length < 3) { log("   línea de tarea incompleta, ignorada"); return RvIgnored; }
                    if (p[2] != "1") return RvOk;
                    if (U.RunOk("schtasks.exe", "/Change /TN \"" + p[1] + "\" /Enable", 15000)) return RvOk;
                    log("   no se pudo reactivar la tarea " + p[1]);
                    return RvFail;

                case "P":
                    if (p.Length < 2) { log("   línea de plan incompleta, ignorada"); return RvIgnored; }
                    if (U.RunOk("powercfg.exe", "/setactive " + p[1], 10000)) return RvOk;
                    log("   no se pudo reactivar el plan de energía " + p[1]);
                    return RvFail;

                case "U":
                    if (p.Length < 2) { log("   línea de plan incompleta, ignorada"); return RvIgnored; }
                    schemes.Add(p[1]);
                    return RvDeferred;

                case "H":
                    if (p.Length < 2) { log("   línea de hibernación incompleta, ignorada"); return RvIgnored; }
                    if (p[1] != "1") return RvOk;
                    if (U.RunOk("powercfg.exe", "/hibernate on", 15000)) return RvOk;
                    log("   no se pudo reactivar la hibernación");
                    return RvFail;

                case "W":
                {
                    // W \t esquema \t subgrupo \t ajuste \t AC anterior \t DC anterior
                    if (p.Length < 6) { log("   línea de energía incompleta, ignorada"); return RvIgnored; }
                    int ac, dc;
                    if (!QueryPower(p[1], p[2], p[3], out ac, out dc))
                    {
                        log("   el plan " + p[1] + " ya no existe: nada que restaurar en " + PowerSettingName(p[3]));
                        return RvOk;
                    }
                    U.RunOk("powercfg.exe", "/setacvalueindex " + p[1] + " " + p[2] + " " + p[3] + " " + p[4], 10000);
                    U.RunOk("powercfg.exe", "/setdcvalueindex " + p[1] + " " + p[2] + " " + p[3] + " " + p[5], 10000);
                    string active = ActiveScheme();
                    if (active != null && active.Equals(p[1], StringComparison.OrdinalIgnoreCase))
                        U.RunOk("powercfg.exe", "/setactive " + p[1], 10000);
                    if (QueryPower(p[1], p[2], p[3], out ac, out dc) && ac.ToString() == p[4] && dc.ToString() == p[5]) return RvOk;
                    log("   no se pudo restaurar " + PowerSettingName(p[3]) + " en el plan " + p[1]);
                    return RvFail;
                }

                default:
                    log("   línea ignorada (tipo desconocido «" + p[0] + "»)");
                    return RvIgnored;
            }
        }

        // Borra los planes creados por ApexWin. Devuelve los GUID que no se pudieron borrar.
        public static List<string> DeleteSchemes(List<string> schemes, Action<string> log)
        {
            List<string> failed = new List<string>();
            foreach (string g in schemes)
            {
                if (!U.RunOk("powercfg.exe", "/delete " + g, 10000))
                {
                    log("   no se pudo borrar el plan de energía " + g + " (¿sigue activo?)");
                    failed.Add(g);
                }
            }
            return failed;
        }

        public static void RevertAll(Action<string> log)
        {
            string jp = Journal.PathFile;
            string[] lines = Journal.ReadAll();
            if (lines.Length == 0) { log("No hay cambios registrados para revertir."); return; }
            List<string> schemes = new List<string>();
            List<string> failedLines = new List<string>();
            int ok = 0, fail = 0, ignored = 0;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                int r;
                try { r = RevertLine(lines[i], log, schemes); }
                catch (Exception ex) { r = RvFail; log("   error revirtiendo: " + ex.Message); }
                if (r == RvOk) ok++;
                else if (r == RvFail) { fail++; failedLines.Insert(0, lines[i]); }
                else if (r == RvIgnored) ignored++;
            }
            List<string> notDeleted = DeleteSchemes(schemes, log);
            ok += schemes.Count - notDeleted.Count;
            fail += notDeleted.Count;
            foreach (string g in notDeleted) failedLines.Add("U\t" + g);

            try { File.Move(jp, Path.Combine(Journal.Dir, "revert_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".done")); }
            catch (Exception ex) { log("   no se pudo archivar el diario: " + ex.Message); }
            if (failedLines.Count > 0)
            {
                try
                {
                    Journal.Rewrite(failedLines);
                    log("Quedaron " + failedLines.Count + " cambio(s) sin revertir en el diario: puedes reintentarlos desde «Panel de cambios».");
                }
                catch (Exception ex) { log("   no se pudo guardar las líneas pendientes: " + ex.Message); }
            }
            Journal.RotateDone(10, log);
            log("Reversión completada: " + ok + " cambio(s) restaurados, " + fail + " con error" +
                (ignored > 0 ? ", " + ignored + " línea(s) ignorada(s)" : "") + ". Reinicia el equipo para terminar.");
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

        public static Panel AuditCard(AuditItem it, int width)
        {
            Panel card = new Panel();
            card.Width = width;
            card.BackColor = Card;
            card.Margin = new Padding(0, 0, 0, 10);
            card.Padding = new Padding(12, 8, 12, 8);

            Color tc = it.IsWarning ? Warn : (it.IsInfo ? Color.FromArgb(120, 180, 255) : Color.FromArgb(90, 220, 145));
            Label lTitle = Lbl(it.Title + "   —   " + it.Status, 10f, tc, true);
            lTitle.UseMnemonic = false;
            lTitle.AutoEllipsis = true;
            lTitle.Dock = DockStyle.Top;
            lTitle.Height = 24;

            Label lDet = Lbl(it.Detail ?? "", 9f, Txt, false);
            lDet.UseMnemonic = false;
            lDet.Dock = DockStyle.Fill;

            int textH = TextRenderer.MeasureText(lDet.Text, lDet.Font, new Size(Math.Max(100, width - 30), int.MaxValue),
                                                 TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            card.Height = Math.Max(92, 24 + textH + 16 + 8);

            card.Controls.Add(lDet);
            card.Controls.Add(lTitle);
            return card;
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

    // ========================================================================
    //  Panel de cambios: vista del diario de reversión
    // ========================================================================
    class ChangeEntry
    {
        public int Index;          // línea dentro del diario
        public string Line;
        public int GroupId;        // índice de la línea marcador, o -1 si es un diario anterior a v1.7
        public string Group = "", Type = "", Target = "", Old = "", Current = "", State = "";
        public bool CanRevert = true;
    }

    static class ChangeLog
    {
        public const string StApplied = "Aplicado", StReverted = "Revertido por Windows", StMissing = "No existe",
                            StOther = "Otro valor", StProbable = "Aplicado (probable)", StUnknown = "Desconocido";

        static string Hiber(string v) { return v == "1" ? "activada" : "desactivada"; }

        public static List<ChangeEntry> Load(string[] lines, Action<string> logErr)
        {
            List<ChangeEntry> list = new List<ChangeEntry>();
            string group = "(cambios de una versión anterior a 1.7)";
            int groupId = -1;
            string activeScheme = null, schemeList = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Trim().Length == 0) continue;
                string[] p = line.Split('\t');
                if (p[0] == "#")
                {
                    groupId = i;
                    group = "Tweak " + (p.Length > 1 ? p[1] : "?") + (p.Length > 3 ? " · " + p[3] : "") + (p.Length > 2 ? "  (" + p[2] + ")" : "");
                    continue;
                }
                ChangeEntry e = new ChangeEntry();
                e.Index = i; e.Line = line; e.GroupId = groupId; e.Group = group;
                try
                {
                    switch (p[0])
                    {
                        case "V":
                        {
                            e.Type = "Registro";
                            e.Target = p[1] + "\\" + p[2] + "  →  " + p[3];
                            bool existed = p[5] == "1";
                            string oldEnc = p.Length > 6 ? p[6] : "";
                            e.Old = existed ? RegTool.Pretty(p[4], oldEnc) : "(no existía)";
                            string k, enc; bool keyEx;
                            bool valEx = RegTool.ReadEncoded(p[1], p[2], p[3], out k, out enc, out keyEx);
                            e.Current = valEx ? RegTool.Pretty(k, enc) : (keyEx ? "(sin valor)" : "(sin clave)");
                            bool hasNew = p.Length > 8;
                            if (!valEx) e.State = existed ? StMissing : StReverted;
                            else if (hasNew && enc == p[8] && k == p[7]) e.State = StApplied;
                            else if (existed && enc == oldEnc && k == p[4]) e.State = StReverted;
                            else e.State = hasNew ? StOther : StProbable;
                            break;
                        }
                        case "S":
                        {
                            e.Type = "Servicio";
                            e.Target = p[1];
                            e.Old = p[2];
                            string now = Svc.GetStart(p[1]);
                            e.Current = now ?? "(no existe)";
                            e.State = now == null ? StMissing : now == p[2] ? StReverted : StApplied;
                            break;
                        }
                        case "T":
                        {
                            e.Type = "Tarea programada";
                            e.Target = p[1];
                            e.Old = p.Length > 2 && p[2] == "1" ? "habilitada" : "deshabilitada";
                            int ec;
                            string xml = U.Run("schtasks.exe", "/Query /TN \"" + p[1] + "\" /XML", 15000, out ec);
                            if (ec != 0) { e.Current = "(no existe)"; e.State = StMissing; }
                            else
                            {
                                bool disabled = xml.IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) >= 0;
                                e.Current = disabled ? "deshabilitada" : "habilitada";
                                e.State = disabled ? StApplied : StReverted;
                            }
                            break;
                        }
                        case "P":
                        case "U":
                        {
                            if (activeScheme == null)
                            {
                                int ec;
                                Match m = Regex.Match(U.Run("powercfg.exe", "/getactivescheme", 8000, out ec), "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                                activeScheme = m.Success ? m.Value.ToLowerInvariant() : "";
                                schemeList = U.Run("powercfg.exe", "/list", 8000, out ec).ToLowerInvariant();
                            }
                            string g = p.Length > 1 ? p[1].Trim().ToLowerInvariant() : "";
                            if (p[0] == "P")
                            {
                                e.Type = "Plan de energía";
                                e.Target = "Plan activo antes del cambio";
                                e.Old = g;
                                e.Current = activeScheme;
                                e.State = activeScheme == g ? StReverted : StApplied;
                            }
                            else
                            {
                                e.Type = "Plan creado";
                                e.Target = "Plan Ultimate Performance creado por ApexWin";
                                e.Old = "(no existía)";
                                bool exists = schemeList.Contains(g);
                                e.Current = exists ? g + (activeScheme == g ? " (activo)" : "") : "(borrado)";
                                e.State = exists ? StApplied : StMissing;
                            }
                            break;
                        }
                        case "H":
                        {
                            e.Type = "Hibernación";
                            e.Target = "Hibernación e Inicio rápido";
                            e.Old = Hiber(p.Length > 1 ? p[1] : "1");
                            int cur = RegTool.ReadDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1);
                            e.Current = cur != 0 ? "activada" : "desactivada";
                            e.State = cur == 0 ? StApplied : (p.Length > 1 && p[1] == "1" ? StReverted : StOther);
                            break;
                        }
                        case "W":
                        {
                            e.Type = "Energía (powercfg)";
                            e.Target = BaseOpt.PowerSettingName(p.Length > 3 ? p[3] : "?") + "  ·  plan " + (p.Length > 1 ? p[1] : "?");
                            e.Old = p.Length > 5 ? "AC " + p[4] + " / DC " + p[5] : "?";
                            int ac, dc;
                            if (p.Length < 6 || !BaseOpt.QueryPower(p[1], p[2], p[3], out ac, out dc))
                            {
                                e.Current = "(plan o ajuste inexistente)";
                                e.State = StMissing;
                            }
                            else
                            {
                                e.Current = "AC " + ac + " / DC " + dc;
                                if (ac == 0 && dc == 0) e.State = StApplied;
                                else if (ac.ToString() == p[4] && dc.ToString() == p[5]) e.State = StReverted;
                                else e.State = StOther;
                            }
                            break;
                        }
                        default:
                            e.Type = "Desconocido (" + p[0] + ")";
                            e.Target = line.Replace("\t", "  ");
                            e.State = StUnknown;
                            e.CanRevert = false;
                            break;
                    }
                }
                catch (Exception ex)
                {
                    logErr("Panel de cambios, línea " + (i + 1) + ": " + ex.Message);
                    e.State = StUnknown;
                    e.Current = "(error: " + ex.Message + ")";
                }
                list.Add(e);
            }
            return list;
        }

        static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }

        public static void ExportCsv(string path, List<ChangeEntry> entries)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Tweak;Tipo;Clave / elemento;Valor anterior;Valor actual;Estado");
            foreach (ChangeEntry e in entries)
                sb.AppendLine(string.Join(";", new string[] { Csv(e.Group), Csv(e.Type), Csv(e.Target), Csv(e.Old), Csv(e.Current), Csv(e.State) }));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }

    class ChangesDialog : Form
    {
        ListView lv;
        Label info;
        Button btnLine, btnGroup, btnCsv, btnRef, btnClose;
        Action<string> log;
        string[] snapshot = new string[0];
        List<ChangeEntry> entries = new List<ChangeEntry>();
        bool loading;

        public ChangesDialog(Action<string> logCb)
        {
            log = logCb;
            Text = "ApexWin · Panel de cambios";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1080, 540);
            MinimumSize = new Size(860, 420);
            BackColor = Ui.Bg; ForeColor = Ui.Txt;
            Font = new Font("Segoe UI", 9.5f);

            TableLayoutPanel root = Ui.Grid(
                new RowStyle(SizeType.Absolute, 36),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 50)
            );

            info = Ui.Lbl("Cargando el diario de cambios...", 9.2f, Ui.Muted, false);
            info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(info, 0, 0);

            lv = new ListView();
            lv.Dock = DockStyle.Fill; lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false;
            lv.MultiSelect = false; lv.BackColor = Ui.Panel; lv.ForeColor = Ui.Txt; lv.BorderStyle = BorderStyle.None;
            lv.Font = new Font("Segoe UI", 9f); lv.OwnerDraw = true;
            lv.Columns.Add("Tweak", 200);
            lv.Columns.Add("Tipo", 105);
            lv.Columns.Add("Clave / elemento", 330);
            lv.Columns.Add("Valor anterior", 135);
            lv.Columns.Add("Valor actual", 135);
            lv.Columns.Add("Estado", 140);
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
                ChangeEntry ce = e.Item.Tag as ChangeEntry;
                Color fg = Ui.Txt;
                if (sel) fg = Color.White;
                else if (e.ColumnIndex == 5 && ce != null)
                {
                    if (ce.State == ChangeLog.StApplied || ce.State == ChangeLog.StProbable) fg = Color.FromArgb(90, 210, 140);
                    else if (ce.State == ChangeLog.StReverted || ce.State == ChangeLog.StOther) fg = Ui.Warn;
                    else fg = Ui.Muted;
                }
                else if (e.ColumnIndex == 0 || e.ColumnIndex >= 3) fg = Ui.Muted;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lv.SelectedIndexChanged += delegate { RefreshButtons(); };
            root.Controls.Add(lv, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnLine = Ui.Btn("Revertir línea", Ui.Orange, 140);
            btnGroup = Ui.Btn("Revertir tweak completo", Ui.Orange, 200);
            btnCsv = Ui.Btn("Exportar CSV", Ui.Card, 130);
            btnRef = Ui.Btn("Actualizar", Ui.Card, 115);
            btnClose = Ui.Btn("Cerrar", Ui.Card, 100);
            row.Controls.Add(btnLine); row.Controls.Add(btnGroup); row.Controls.Add(btnCsv); row.Controls.Add(btnRef); row.Controls.Add(btnClose);
            root.Controls.Add(row, 0, 2);
            Controls.Add(root);

            btnLine.Click += delegate { RevertSelected(false); };
            btnGroup.Click += delegate { RevertSelected(true); };
            btnCsv.Click += delegate { Export(); };
            btnRef.Click += delegate { Reload(); };
            btnClose.Click += delegate { Close(); };
            Shown += delegate { Reload(); };
            RefreshButtons();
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
            catch (Exception ex) { Debug.WriteLine("ChangesDialog DWM: " + ex.Message); }
        }

        ChangeEntry Selected()
        {
            if (lv.SelectedItems.Count == 0) return null;
            return lv.SelectedItems[0].Tag as ChangeEntry;
        }

        void RefreshButtons()
        {
            ChangeEntry sel = Selected();
            btnLine.Enabled = !loading && sel != null && sel.CanRevert;
            btnGroup.Enabled = !loading && sel != null;
            btnCsv.Enabled = !loading && entries.Count > 0;
            btnRef.Enabled = !loading;
        }

        // El estado se calcula en segundo plano (consulta servicios, tareas y powercfg).
        void Reload()
        {
            if (loading) return;
            loading = true;
            lv.Items.Clear();
            info.Text = "Leyendo el diario y comprobando el estado actual de cada cambio...";
            RefreshButtons();
            Thread t = new Thread(delegate()
            {
                string[] lines;
                List<ChangeEntry> list;
                string err = null;
                try
                {
                    lines = Journal.ReadAll();
                    list = ChangeLog.Load(lines, delegate(string s) { log("ERROR " + s); });
                }
                catch (Exception ex)
                {
                    lines = new string[0];
                    list = new List<ChangeEntry>();
                    err = ex.Message;
                    log("ERROR Panel de cambios: " + ex.Message);
                }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        snapshot = lines;
                        entries = list;
                        lv.BeginUpdate();
                        foreach (ChangeEntry ce in list)
                        {
                            ListViewItem it = new ListViewItem(new string[] { ce.Group, ce.Type, ce.Target, ce.Old, ce.Current, ce.State });
                            it.Tag = ce;
                            lv.Items.Add(it);
                        }
                        lv.EndUpdate();
                        int applied = 0, reverted = 0;
                        foreach (ChangeEntry ce in list)
                        {
                            if (ce.State == ChangeLog.StApplied || ce.State == ChangeLog.StProbable) applied++;
                            else if (ce.State == ChangeLog.StReverted) reverted++;
                        }
                        info.Text = err != null ? "No se pudo leer el diario: " + err
                            : list.Count == 0 ? "No hay cambios registrados: el sistema está como antes de aplicar ApexWin (o ya se revirtió todo)."
                            : list.Count + " cambio(s) registrados · " + applied + " aplicados · " + reverted + " revertidos por Windows. Selecciona una línea para revertirla sola o con todo su tweak.";
                        loading = false;
                        RefreshButtons();
                    });
                }
                catch (Exception ex) { Debug.WriteLine("ChangesDialog.Reload: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Start();
        }

        void RevertSelected(bool wholeGroup)
        {
            ChangeEntry sel = Selected();
            if (sel == null) return;

            List<ChangeEntry> todo = new List<ChangeEntry>();
            if (wholeGroup) { foreach (ChangeEntry ce in entries) if (ce.GroupId == sel.GroupId && ce.CanRevert) todo.Add(ce); }
            else todo.Add(sel);
            if (todo.Count == 0) return;

            // Un plan creado no se puede borrar mientras está activo: hay que reactivar antes el plan anterior.
            if (!wholeGroup && sel.Line.StartsWith("U\t") && sel.Current.EndsWith("(activo)"))
            {
                MessageBox.Show(this, "Ese plan de energía está activo y Windows no permite borrarlo.\n\nRevierte primero la línea «Plan de energía» (el plan anterior) o usa «Revertir tweak completo».",
                    "Panel de cambios", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string what = wholeGroup ? "los " + todo.Count + " cambio(s) de «" + sel.Group + "»" : "este cambio:\n" + sel.Type + " · " + sel.Target;
            if (MessageBox.Show(this, "Se revertirá " + what + "\n\n¿Continuar?", "Panel de cambios",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            Cursor = Cursors.WaitCursor;
            try
            {
                log((wholeGroup ? "Revirtiendo " + sel.Group : "Revirtiendo línea: " + sel.Type + " · " + sel.Target) + "...");
                List<int> done = new List<int>();
                List<string> schemes = new List<string>();
                Dictionary<string, int> schemeLine = new Dictionary<string, int>();
                int ok = 0, fail = 0;
                for (int i = todo.Count - 1; i >= 0; i--)
                {
                    ChangeEntry ce = todo[i];
                    int r;
                    try { r = BaseOpt.RevertLine(ce.Line, log, schemes); }
                    catch (Exception ex) { r = BaseOpt.RvFail; log("   error revirtiendo: " + ex.Message); }
                    if (r == BaseOpt.RvOk) { ok++; done.Add(ce.Index); }
                    else if (r == BaseOpt.RvFail) fail++;
                    else if (r == BaseOpt.RvDeferred && schemes.Count > 0) schemeLine[schemes[schemes.Count - 1]] = ce.Index;
                }
                List<string> notDeleted = BaseOpt.DeleteSchemes(schemes, log);
                foreach (string g in schemes)
                {
                    if (notDeleted.Contains(g)) fail++;
                    else { ok++; if (schemeLine.ContainsKey(g)) done.Add(schemeLine[g]); }
                }
                if (done.Count > 0) Journal.RemoveLines(snapshot, done);
                log("   " + ok + " revertido(s), " + fail + " con error.");
            }
            catch (Exception ex) { log("ERROR Panel de cambios: " + ex.Message); }
            finally { Cursor = Cursors.Default; }
            Reload();
        }

        void Export()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "CSV (separado por punto y coma)|*.csv";
                d.FileName = "ApexWin_cambios_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ChangeLog.ExportCsv(d.FileName, entries);
                    log("Panel de cambios exportado a " + d.FileName);
                }
                catch (Exception ex)
                {
                    log("ERROR exportando CSV: " + ex.Message);
                    MessageBox.Show(this, "No se pudo exportar:\n" + ex.Message, "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    class MainForm : Form
    {
        HardwareInfo hw = new HardwareInfo();
        List<ProcEntry> entries = Config.Load();
        List<Tweak> tweaks = BaseOpt.Build();

        Control[] pages = new Control[6];
        Button[] nav = new Button[6];
        AuditRunner diagRunner, secRunner;
        Button btnReSec, btnStopSec;
        RichTextBox logDiag;
        Button btnReDiag, btnStopDiag, btnDismCheck, btnSfcVerify, btnChkdskScan;
        volatile bool toolCancel;
        bool toolRunning, closeAfterTool;
        Label status, banner, lblRestore, lblReport;
        RichTextBox log1, log2, log3;
        Button btnUpdate;
        UpdateInfo updateInfo;
        Button btnRestore, btnApply, btnRevert, btnAll, btnChanges;
        Button btnScan, btnBrowseGame, btnDelGame, btnShortcut, btnPlay, btnAdd, btnDelProc;
        Button btnDaily, btnMonthly, btnRun, btnTrim, btnStartup, btnDism, btnStopDism;
        volatile bool dismCancel;
        bool dismRunning;
        Button btnReAudit;
        FlowLayoutPanel auditPanel;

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
            navPanel.Dock = DockStyle.Fill; navPanel.ColumnCount = pages.Length; navPanel.RowCount = 1; navPanel.BackColor = Ui.Bg;
            navPanel.Padding = new Padding(14, 0, 14, 4);
            for (int i = 0; i < pages.Length; i++) navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / pages.Length));
            string[] navText = {
                "1 · Optimización Base",
                "2 · Lanzador One-Shot",
                "3 · Mantenimiento",
                "4 · Auditoría HW",
                "5 · Diagnóstico",
                "6 · Seguridad"
            };
            for (int i = 0; i < pages.Length; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = navText[i]; b.Dock = DockStyle.Fill; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
                b.ForeColor = Color.White; b.Font = new Font("Segoe UI", 9f, FontStyle.Bold); b.Cursor = Cursors.Hand;
                b.Margin = new Padding(0, 0, 6, 0); b.UseVisualStyleBackColor = false;
                b.Click += delegate { ShowPage(idx); };
                nav[i] = b;
                navPanel.Controls.Add(b, i, 0);
            }
            root.Controls.Add(navPanel, 0, 1);

            Panel content = new Panel();
            content.Dock = DockStyle.Fill; content.BackColor = Ui.Bg;
            pages[0] = BuildPage1(); pages[1] = BuildPage2(); pages[2] = BuildPage3(); pages[3] = BuildPageAudit(); pages[4] = BuildPageDiag(); pages[5] = BuildPageSec();
            foreach (Control c in pages) content.Controls.Add(c);
            root.Controls.Add(content, 0, 2);

            status = new Label();
            status.Dock = DockStyle.Fill; status.BackColor = Ui.Panel; status.ForeColor = Ui.Muted;
            status.TextAlign = ContentAlignment.MiddleLeft; status.Padding = new Padding(14, 0, 14, 0);
            status.AutoEllipsis = true; status.Font = new Font("Segoe UI", 9f);
            status.Text = hw.Summary();
            root.Controls.Add(status, 0, 3);

            Controls.Add(root);
            ShowPage(0);
            RefreshButtons();

            Shown += delegate { StartDetect(); CheckUpdatesAsync(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (diagRunner != null && diagRunner.Running) diagRunner.Cancel();
                if (secRunner != null && secRunner.Running) secRunner.Cancel();
                if (toolRunning || dismRunning)
                {
                    if (MessageBox.Show(this, "Hay un proceso del sistema (DISM / SFC / CHKDSK) en curso. ¿Detenerlo y cerrar ApexWin?",
                        "ApexWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        toolCancel = true;
                        dismCancel = true;
                        closeAfterTool = true;
                    }
                    e.Cancel = true;
                    return;
                }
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
            for (int k = 0; k < pages.Length; k++)
            {
                pages[k].Visible = (k == i);
                nav[k].BackColor = (k == i) ? Ui.Accent : Ui.Card;
            }
            if (i == 4 && !diagRunner.Started) diagRunner.Start();
            if (i == 5 && !secRunner.Started) secRunner.Start();
            if (i == 0) MaybeWarn();
            if (i == 1 && !scanned) StartScan();
            if (i == 3 && !audited) RunAuditAsync();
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
                msg = "⚠  Windows MODIFICADO (" + hw.ModName + ") en una NOTEBOOK con batería. Ya está optimizado: telemetría, Delivery Optimization, apps en segundo plano, Power Throttling, hibernación y suspensión USB están BLOQUEADOS para evitar conflictos.";
                col = Ui.Warn;
            }
            else if (hw.Modded)
            {
                msg = "⚠  Windows MODIFICADO detectado (" + hw.ModName + "). Este sistema ya está optimizado: los ajustes de telemetría, Delivery Optimization, apps en segundo plano, Power Throttling e hibernación están BLOQUEADOS para no romperlo.";
                col = Ui.Warn;
            }
            else if (hw.Notebook)
            {
                msg = "⚠  NOTEBOOK con batería detectada: Power Throttling, la desactivación de hibernación y la de suspensión USB están BLOQUEADOS (reducen la autonomía y pueden recalentar el equipo).";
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
            if (btnChanges != null) btnChanges.Enabled = !busy;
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
            if (btnDism != null) btnDism.Enabled = !busy && !dismRunning && !toolRunning;
            if (btnStopDism != null) btnStopDism.Enabled = dismRunning && !dismCancel;
            foreach (Button b in new Button[] { btnRestore, btnApply, btnRevert, btnAll, btnChanges, btnScan, btnBrowseGame, btnDelGame, btnShortcut, btnPlay, btnAdd, btnDelProc, btnDaily, btnMonthly, btnRun, btnTrim, btnStartup, btnDism, btnStopDism })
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
            btnChanges = Ui.Btn("Panel de cambios", Ui.Card, 150);
            row.Controls.Add(btnRestore); row.Controls.Add(btnApply); row.Controls.Add(btnRevert); row.Controls.Add(btnAll); row.Controls.Add(btnChanges);
            tip.SetToolTip(btnChanges, "Ver cada cambio hecho por ApexWin, su estado actual, revertir uno o un tweak entero y exportar a CSV.");
            btnChanges.Click += delegate
            {
                using (ChangesDialog dlg = new ChangesDialog(delegate(string s) { Ui.Append(log1, s); }))
                    dlg.ShowDialog(this);
                RefreshTweakStates();
                RefreshButtons();
            };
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
                Journal.CompactIfLarge(log);
                foreach (Tweak t in sel)
                {
                    log("Aplicando " + t.Num + ": " + t.Title);
                    try { Journal.Mark(t.Num, t.Title); }
                    catch (Exception ex) { log("   (no se pudo escribir el marcador del diario: " + ex.Message + ")"); }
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
            Label d = Ui.Lbl("Elige un juego (o agrega cualquier .exe manualmente) y pulsa «Cerrar apps y Jugar»: cierra 100+ apps y otros juegos abiertos (libera CPU, RAM y GPU), pausa Wallpaper Engine si está abierto, abre el juego y ApexWin se autocierra.", 9.5f, Ui.Muted, false);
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
            btnPlay = Ui.Btn("▶  Cerrar apps y Jugar", Ui.Green, 200);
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
                    Ui.Append(log2, "Al abrirlo se cierran las apps/juegos de fondo, se pausa Wallpaper Engine, abre «" + gi.Name + "» y ApexWin se cierra solo.");
                }
                catch (Exception ex) { Ui.Append(log2, "ERROR creando acceso directo: " + ex.Message); }
            };
            btnPlay.Click += delegate
            {
                GameInfo gi = SelectedGame();
                if (gi == null) return;
                if (MessageBox.Show(this, "Se cerrarán navegadores, launchers secundarios, otros juegos abiertos y apps pesadas (salvo la Lista Blanca).\nSi Wallpaper Engine está abierto, se pausa.\nGuarda tu trabajo antes de continuar.\n\n¿Cerrar las apps y lanzar «" + gi.Name + "»?",
                    "Cerrar apps y Jugar",MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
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
                                         new RowStyle(SizeType.Absolute, 52), new RowStyle(SizeType.Absolute, 52), new RowStyle(SizeType.Absolute, 200));
            Label d = Ui.Lbl("Limpieza segura de archivos que se regeneran solos. Diaria: cierra procesos que bloquean cachés y limpia temporales. Mensual: además la caché web de Steam/Discord y la de Delivery Optimization. La limpieza de componentes (DISM) es un botón aparte y opcional. NO toca servicios, registro, BCDEDIT, mitigaciones ni planes de energía.", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            FlowLayoutPanel list = new FlowLayoutPanel();
            list.Dock = DockStyle.Fill; list.FlowDirection = FlowDirection.TopDown; list.WrapContents = false;
            list.AutoScroll = true; list.BackColor = Ui.Panel; list.Margin = new Padding(0, 8, 0, 0); list.Padding = new Padding(8);
            string[] txt = {
                "1.  Cerrar procesos que bloquean cachés (Steam con -shutdown, Discord, navegadores, G HUB)",
                "2.  Limpieza profunda de temporales (Temp, dumps, WER, logs >7 días, SoftwareDistribution\\Download)",
                "3.  Caché web de Steam y Discord (protege userdata, cfg, autoexec, cookies y sesiones)  —  Limpieza Mensual",
                "4.  Caché de Delivery Optimization (actualizaciones ya instaladas; cmdlet oficial de Windows)  —  Limpieza Mensual",
                "5.  Vaciar la Papelera de reciclaje  —  solo manual",
                "6.  Test de conexión: ping a 1.1.1.1 (solo diagnóstico, no cambia nada)  —  solo manual"
            };
            for (int i = 0; i < ph.Length; i++)
            {
                ph[i] = Ui.Chk(txt[i], i <= 1);
                list.Controls.Add(ph[i]);
            }
            chkRelaunch = Ui.Chk("Relanzar las aplicaciones cerradas al terminar (sin privilegios de administrador)", true);
            list.Controls.Add(chkRelaunch);
            g.Controls.Add(list, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnDaily = Ui.Btn("Limpieza Diaria", Ui.Accent, 142);
            btnMonthly = Ui.Btn("Limpieza Mensual", Ui.Orange, 160);
            btnRun = Ui.Btn("Ejecutar marcadas", Ui.Card, 145);
            btnTrim = Ui.Btn("Chequear TRIM SSD", Ui.Card, 148);
            btnStartup = Ui.Btn("Programas de Inicio", Ui.Card, 155);
            lblReport = Ui.Lbl("", 10f, Color.FromArgb(90, 210, 140), true);
            lblReport.AutoSize = true; lblReport.Margin = new Padding(6, 9, 0, 0);
            row.Controls.Add(btnDaily); row.Controls.Add(btnMonthly); row.Controls.Add(btnRun); row.Controls.Add(btnTrim); row.Controls.Add(btnStartup); row.Controls.Add(lblReport);
            g.Controls.Add(row, 0, 2);

            FlowLayoutPanel row2 = Ui.Row();
            btnDism = Ui.Btn("Limpieza de componentes (DISM)", Ui.Card, 250);
            btnStopDism = Ui.Btn("Detener", Ui.Card, 100);
            row2.Controls.Add(btnDism); row2.Controls.Add(btnStopDism);
            g.Controls.Add(row2, 0, 3);

            log3 = Ui.LogBox();
            g.Controls.Add(log3, 0, 4);

            tip.SetToolTip(btnDaily, "Cierra los procesos que bloquean cachés y limpia temporales.");
            tip.SetToolTip(btnMonthly, "Lo de la diaria más la caché web de Steam/Discord y la caché de Delivery Optimization.");
            tip.SetToolTip(btnRun, "Ejecuta solo las casillas marcadas.");
            tip.SetToolTip(btnTrim, "Consulta si TRIM está activo en tus SSD (solo lectura).");
            tip.SetToolTip(btnStartup, "Revisa y desactiva programas que arrancan con Windows (reversible).");
            tip.SetToolTip(ph[3], "Borra copias de actualizaciones ya instaladas que Windows guarda para compartir. Usa el cmdlet oficial Delete-DeliveryOptimizationCache; si falla no se borra nada a mano.");
            tip.SetToolTip(btnDism, "DISM /Online /Cleanup-Image /StartComponentCleanup: borra versiones viejas de componentes que Windows Update ya reemplazó. Puede tardar varios minutos. Las actualizaciones ya instaladas no se pueden desinstalar después.");
            tip.SetToolTip(btnStopDism, "Detiene DISM. La limpieza queda incompleta, pero se puede volver a ejecutar sin problema.");
            btnDism.Click += delegate { RunDismCleanup(); };
            btnStopDism.Click += delegate
            {
                if (!dismRunning) return;
                dismCancel = true;
                btnStopDism.Enabled = false;
                Ui.Append(log3, "Deteniendo DISM...");
            };
            btnDaily.Click += delegate
            {
                for (int i = 0; i < ph.Length; i++) ph[i].Checked = (i <= 1);
                chkRelaunch.Checked = true;
                RunMaint();
            };
            btnMonthly.Click += delegate
            {
                for (int i = 0; i < ph.Length; i++) ph[i].Checked = (i <= 3);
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
            o.Close = ph[0].Checked; o.Temp = ph[1].Checked; o.Web = ph[2].Checked;
            o.DoCache = ph[3].Checked; o.Recycle = ph[4].Checked; o.Ping = ph[5].Checked;
            o.Relaunch = chkRelaunch.Checked;
            if (!(o.Close || o.Temp || o.Web || o.DoCache || o.Recycle || o.Ping))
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

        // Limpieza de componentes con DISM: cancelable, salida en vivo en log3.
        void RunDismCleanup()
        {
            if (dismRunning || busy) return;
            if (toolRunning)
            {
                MessageBox.Show(this, "Hay un análisis (DISM / SFC / CHKDSK) en curso en la pestaña 5. Espera a que termine.", "ApexWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!U.IsAdmin())
            {
                Ui.Append(log3, "La limpieza de componentes requiere ejecutar ApexWin como Administrador.");
                return;
            }
            if (MessageBox.Show(this, "Se ejecutará:\nDISM /Online /Cleanup-Image /StartComponentCleanup\n\n" +
                "Borra versiones viejas de componentes que Windows Update ya reemplazó y libera espacio en C:.\n" +
                "• Puede tardar VARIOS MINUTOS (a veces más de 10) y parecer detenido en algún porcentaje.\n" +
                "• Después no se podrán desinstalar las actualizaciones ya instaladas.\n" +
                "• Si lo detienes, la limpieza queda incompleta pero se puede repetir sin problema.\n\n¿Continuar?",
                "Limpieza de componentes (DISM)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            dismRunning = true;
            dismCancel = false;
            RefreshButtons();
            RefreshDiagButtons();
            Ui.Append(log3, "▶ Limpieza de componentes (DISM /Online /Cleanup-Image /StartComponentCleanup)...");

            object lk = new object();
            string lastLine = "";
            DateTime lastProgress = DateTime.MinValue;
            Action<string> onLine = delegate(string raw)
            {
                string l = (raw ?? "").Replace("\0", "").Trim();
                if (l.Length == 0) return;
                lock (lk)
                {
                    if (l == lastLine) return;
                    if (l.IndexOf('%') >= 0)
                    {
                        if ((DateTime.Now - lastProgress).TotalSeconds < 3) return;
                        lastProgress = DateTime.Now;
                    }
                    lastLine = l;
                }
                Ui.Append(log3, "   " + l);
            };

            Thread t = new Thread(delegate()
            {
                long before = -1, after = -1;
                try { before = new DriveInfo(Path.GetPathRoot(Cleaner.Win)).AvailableFreeSpace; }
                catch (Exception ex) { Ui.Append(log3, "   (no se pudo leer el espacio libre: " + ex.Message + ")"); }
                try
                {
                    int ec = U.RunCancelable(U.SysExe("dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup", null, delegate { return dismCancel; }, onLine);
                    if (ec == -3)
                    {
                        int kec;
                        U.Run(U.SysExe("taskkill.exe"), "/F /IM DismHost.exe", 15000, out kec);
                        Ui.Append(log3, "■ DISM detenido por el usuario. La limpieza quedó incompleta, pero Windows sigue funcionando normal y se puede volver a ejecutar sin problema.");
                    }
                    else
                    {
                        try { after = new DriveInfo(Path.GetPathRoot(Cleaner.Win)).AvailableFreeSpace; }
                        catch (Exception ex) { Ui.Append(log3, "   (no se pudo leer el espacio libre: " + ex.Message + ")"); }
                        string freed = (before >= 0 && after >= 0) ? "  Espacio recuperado en C: " + U.Fmt(Math.Max(0, after - before)) : "";
                        Ui.Append(log3, (ec == 0 ? "■ Limpieza de componentes terminada." : "■ DISM terminó con código " + ec + " (revisa los mensajes de arriba).") + freed);
                    }
                }
                catch (Exception ex) { Ui.Append(log3, "ERROR en la limpieza de componentes: " + ex.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        dismRunning = false;
                        RefreshButtons();
                        RefreshDiagButtons();
                        if (closeAfterTool && !toolRunning) Close();
                    });
                }
                catch (Exception ex) { Debug.WriteLine("RunDismCleanup: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------
        //  PÁGINA 4: Auditoría Real de Cuellos de Botella de Hardware
        // ------------------------------------------------------------------
        Control BuildPageAudit()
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
                        int w = Math.Max(700, auditPanel.ClientSize.Width - 40);
                        foreach (AuditItem it in items)
                            auditPanel.Controls.Add(Ui.AuditCard(it, w));
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------
        //  PÁGINA 5: Diagnóstico del sistema (solo lectura)
        // ------------------------------------------------------------------
        Control BuildPageDiag()
        {
            TableLayoutPanel g = Ui.Grid(
                new RowStyle(SizeType.Absolute, 44),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 52),
                new RowStyle(SizeType.Absolute, 120)
            );

            Label d = Ui.Lbl("Diagnóstico de solo lectura: eventos críticos del último mes, dispositivos con error, salud de discos, espacio libre, driver de video y seguridad de la plataforma. Nada de esta pestaña modifica el sistema.", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Dock = DockStyle.Fill;
            panel.FlowDirection = FlowDirection.TopDown;
            panel.WrapContents = false;
            panel.AutoScroll = true;
            panel.BackColor = Ui.Panel;
            panel.Margin = new Padding(0, 6, 0, 0);
            panel.Padding = new Padding(10);
            g.Controls.Add(panel, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnReDiag = Ui.Btn("Re-analizar", Ui.Accent, 130);
            btnStopDiag = Ui.Btn("Detener", Ui.Orange, 100);
            btnDismCheck = Ui.Btn("DISM CheckHealth", Ui.Card, 160);
            btnSfcVerify = Ui.Btn("SFC /verifyonly", Ui.Card, 145);
            btnChkdskScan = Ui.Btn("CHKDSK /scan", Ui.Card, 135);
            btnStopDiag.Margin = new Padding(0, 0, 30, 0);
            row.Controls.Add(btnReDiag); row.Controls.Add(btnStopDiag);
            row.Controls.Add(btnDismCheck); row.Controls.Add(btnSfcVerify); row.Controls.Add(btnChkdskScan);
            g.Controls.Add(row, 0, 2);

            logDiag = Ui.LogBox();
            g.Controls.Add(logDiag, 0, 3);

            tip.SetToolTip(btnDismCheck, "Comprueba si el almacén de componentes de Windows está marcado como dañado. Solo lectura, tarda segundos.");
            tip.SetToolTip(btnSfcVerify, "Verifica la integridad de los archivos de sistema SIN repararlos. Tarda varios minutos.");
            tip.SetToolTip(btnChkdskScan, "Analiza el sistema de archivos de la unidad del sistema en línea, sin reiniciar. Tarda varios minutos.");

            List<AuditSection> secs = new List<AuditSection>();
            secs.Add(new AuditSection("Espacio libre", Diag.FreeSpace));
            secs.Add(new AuditSection("Driver de video", Diag.GpuDriver));
            secs.Add(new AuditSection("Secure Boot, TPM, antivirus y firewall", Diag.Platform));
            secs.Add(new AuditSection("Dispositivos con error", Diag.Devices));
            secs.Add(new AuditSection("Salud de discos", Diag.Disks));
            secs.Add(new AuditSection("Eventos críticos de los últimos 30 días", Diag.Events));
            diagRunner = new AuditRunner(this, panel, logDiag, secs);
            diagRunner.StateChanged = RefreshDiagButtons;

            btnReDiag.Click += delegate { diagRunner.Start(); };
            btnStopDiag.Click += delegate
            {
                diagRunner.Cancel();
                if (toolRunning) toolCancel = true;
            };

            string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
            btnDismCheck.Click += delegate
            {
                RunDiagTool("DISM CheckHealth", U.SysExe("dism.exe"), "/Online /Cleanup-Image /CheckHealth", null,
                    "Se ejecutará DISM /Online /Cleanup-Image /CheckHealth.\n\nSolo consulta si la imagen de Windows está marcada como dañada; no repara ni modifica nada. Tarda unos segundos.");
            };
            btnSfcVerify.Click += delegate
            {
                // sfc.exe escribe su salida en UTF-16 cuando se redirige
                RunDiagTool("SFC /verifyonly", U.SysExe("sfc.exe"), "/verifyonly", Encoding.Unicode,
                    "Se ejecutará sfc /verifyonly.\n\nVerifica los archivos protegidos de Windows SIN repararlos. Puede tardar entre 5 y 15 minutos y usar bastante disco. Puedes detenerlo con «Detener».");
            };
            btnChkdskScan.Click += delegate
            {
                RunDiagTool("CHKDSK " + sysDrive + " /scan", U.SysExe("chkdsk.exe"), sysDrive + " /scan", null,
                    "Se ejecutará chkdsk " + sysDrive + " /scan.\n\nAnaliza el sistema de archivos en línea, sin reiniciar ni bloquear la unidad. Si encuentra errores te indicará cómo repararlos, pero no los repara por su cuenta. Puede tardar varios minutos. Puedes detenerlo con «Detener».");
            };

            RefreshDiagButtons();
            return g;
        }

        // ------------------------------------------------------------------
        //  PÁGINA 6: Auditoría de registro y persistencia (solo lectura)
        // ------------------------------------------------------------------
        Control BuildPageSec()
        {
            TableLayoutPanel g = Ui.Grid(
                new RowStyle(SizeType.Absolute, 44),
                new RowStyle(SizeType.Percent, 100),
                new RowStyle(SizeType.Absolute, 52),
                new RowStyle(SizeType.Absolute, 100)
            );

            Label d = Ui.Lbl("Revisa los lugares donde un programa puede quedarse arrancando con Windows o desactivar protecciones: Run/RunOnce, Winlogon, IFEO, AppInit_DLLs, exclusiones de Defender y archivo hosts. Solo lectura: ApexWin no borra ni cambia nada aquí.", 9.5f, Ui.Muted, false);
            d.Dock = DockStyle.Fill; d.TextAlign = ContentAlignment.MiddleLeft;
            g.Controls.Add(d, 0, 0);

            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Dock = DockStyle.Fill;
            panel.FlowDirection = FlowDirection.TopDown;
            panel.WrapContents = false;
            panel.AutoScroll = true;
            panel.BackColor = Ui.Panel;
            panel.Margin = new Padding(0, 6, 0, 0);
            panel.Padding = new Padding(10);
            g.Controls.Add(panel, 0, 1);

            FlowLayoutPanel row = Ui.Row();
            btnReSec = Ui.Btn("Re-analizar", Ui.Accent, 130);
            btnStopSec = Ui.Btn("Detener", Ui.Orange, 100);
            row.Controls.Add(btnReSec); row.Controls.Add(btnStopSec);
            g.Controls.Add(row, 0, 2);

            RichTextBox logSec = Ui.LogBox();
            g.Controls.Add(logSec, 0, 3);

            List<AuditSection> secs = new List<AuditSection>();
            secs.Add(new AuditSection("Programas de inicio (Run / RunOnce)", SecAudit.RunKeys));
            secs.Add(new AuditSection("Winlogon (Shell / Userinit)", SecAudit.Winlogon));
            secs.Add(new AuditSection("Image File Execution Options", SecAudit.Ifeo));
            secs.Add(new AuditSection("AppInit_DLLs", SecAudit.AppInit));
            secs.Add(new AuditSection("Exclusiones de Defender", SecAudit.DefenderExclusions));
            secs.Add(new AuditSection("Archivo hosts", SecAudit.Hosts));
            secRunner = new AuditRunner(this, panel, logSec, secs);
            secRunner.StateChanged = RefreshSecButtons;

            btnReSec.Click += delegate { secRunner.Start(); };
            btnStopSec.Click += delegate { secRunner.Cancel(); };
            RefreshSecButtons();
            return g;
        }

        void RefreshSecButtons()
        {
            if (btnReSec == null) return;
            bool r = secRunner != null && secRunner.Running;
            btnReSec.Enabled = !r;
            btnStopSec.Enabled = r;
            btnReSec.Cursor = btnReSec.Enabled ? Cursors.Hand : Cursors.Default;
            btnStopSec.Cursor = btnStopSec.Enabled ? Cursors.Hand : Cursors.Default;
        }

        void RefreshDiagButtons()
        {
            if (btnReDiag == null) return;
            bool analyzing = diagRunner != null && diagRunner.Running;
            btnReDiag.Enabled = !analyzing;
            btnStopDiag.Enabled = analyzing || toolRunning;
            btnDismCheck.Enabled = !toolRunning && !dismRunning;
            btnSfcVerify.Enabled = !toolRunning && !dismRunning;
            btnChkdskScan.Enabled = !toolRunning && !dismRunning;
            foreach (Button b in new Button[] { btnReDiag, btnStopDiag, btnDismCheck, btnSfcVerify, btnChkdskScan })
                b.Cursor = b.Enabled ? Cursors.Hand : Cursors.Default;
        }

        void RunDiagTool(string title, string file, string args, Encoding enc, string confirm)
        {
            if (toolRunning || dismRunning) return;
            if (MessageBox.Show(this, confirm + "\n\n¿Continuar?", title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            toolRunning = true;
            toolCancel = false;
            RefreshDiagButtons();
            Ui.Append(logDiag, "▶ " + title + "  (" + Path.GetFileName(file) + " " + args + ")");

            object lk = new object();
            string lastLine = "";
            DateTime lastProgress = DateTime.MinValue;
            Action<string> onLine = delegate(string raw)
            {
                string l = (raw ?? "").Replace("\0", "").Trim();
                if (l.Length == 0) return;
                lock (lk)
                {
                    if (l == lastLine) return;
                    // Las líneas de progreso (con %) se muestran como mucho cada 3 segundos
                    if (l.IndexOf('%') >= 0)
                    {
                        if ((DateTime.Now - lastProgress).TotalSeconds < 3) return;
                        lastProgress = DateTime.Now;
                    }
                    lastLine = l;
                }
                Ui.Append(logDiag, "   " + l);
            };

            Thread t = new Thread(delegate()
            {
                try
                {
                    int ec = U.RunCancelable(file, args, enc, delegate { return toolCancel; }, onLine);
                    if (ec == -3) Ui.Append(logDiag, "■ " + title + " detenido por el usuario (no se modificó nada).");
                    else Ui.Append(logDiag, "■ " + title + " terminó (código de salida " + ec + ").");
                }
                catch (Exception ex) { Ui.Append(logDiag, "ERROR " + title + ": " + ex.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        toolRunning = false;
                        RefreshDiagButtons();
                        RefreshButtons();
                        if (closeAfterTool && !dismRunning) Close();
                    });
                }
                catch (Exception ex) { Debug.WriteLine("RunDiagTool: " + ex.Message); }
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
