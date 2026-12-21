using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace CsXray.Services
{
    public static class SystemToolsService
    {
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRunName = "CsXray";

        [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
        private static extern bool DnsFlushResolverCache();

        public static bool FlushDnsCache()
        {
            try
            {
                return DnsFlushResolverCache();
            }
            catch
            {
                return false;
            }
        }

        public static string GetLanIpAddress()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    var props = ni.GetIPProperties();
                    if (props.GatewayAddresses.Count == 0) continue;

                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        {
                            return ua.Address.ToString();
                        }
                    }
                }
            }
            catch { }

            return "127.0.0.1";
        }

        public static bool GetAutoStartEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunRegPath, false);
                var val = key?.GetValue(AppRunName) as string;
                return !string.IsNullOrEmpty(val);
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunRegPath, true);
                if (key == null) return;

                if (enable)
                {
                    string exePath = Process.GetCurrentProcess().MainModule?.FileName
                                     ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CsXray.exe");
                    key.SetValue(AppRunName, $"\"{exePath}\"");
                }
                else
                {
                    key.DeleteValue(AppRunName, false);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SetAutoStart error: {ex.Message}");
            }
        }

        public static (bool ok, string message) SetGitGithubProxy(bool enable, int httpPort)
        {
            try
            {
                string args = enable
                    ? $"config --global http.https://github.com.proxy http://127.0.0.1:{httpPort}"
                    : "config --global --unset http.https://github.com.proxy";

                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return (false, "无法启动 git 命令");
                proc.WaitForExit(3000);
                if (proc.ExitCode == 0 || (!enable && proc.ExitCode == 5))
                {
                    return (true, enable
                        ? $"已启用 GitHub Git 代理 (http://127.0.0.1:{httpPort})"
                        : "已关闭 GitHub Git 代理");
                }
                string err = proc.StandardError.ReadToEnd().Trim();
                return (false, string.IsNullOrEmpty(err) ? $"git 返回退出码 {proc.ExitCode}" : err);
            }
            catch (Exception ex)
            {
                return (false, $"未检测到 git 或执行失败: {ex.Message}");
            }
        }

        public static async Task<(bool ok, int ms, string message)> TestProxyConnectivityAsync(int httpPort)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var handler = new HttpClientHandler
                {
                    Proxy = new WebProxy($"http://127.0.0.1:{httpPort}"),
                    UseProxy = true
                };
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
                using var resp = await client.GetAsync("https://www.google.com/generate_204");
                sw.Stop();
                if ((int)resp.StatusCode == 204 || resp.IsSuccessStatusCode)
                {
                    return (true, (int)sw.ElapsedMilliseconds, $"代理连通正常！延迟: {sw.ElapsedMilliseconds} ms");
                }
                return (false, -1, $"代理返回异常状态码: {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                sw.Stop();
                return (false, -1, $"代理连通性测试失败: {ex.Message}");
            }
        }

        public static (bool ok, string output) TestXrayConfig(string jsonContent)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string coreDir = Path.Combine(baseDir, "xray-core");
            string exePath = Path.Combine(coreDir, "xray.exe");
            if (!File.Exists(exePath))
            {
                return (false, $"未找到核心程序: {exePath}");
            }

            string tempCfg = Path.Combine(coreDir, "_test_config.json");
            try
            {
                File.WriteAllText(tempCfg, jsonContent, new System.Text.UTF8Encoding(false));
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "run -test -c _test_config.json",
                    WorkingDirectory = coreDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                };

                using var p = Process.Start(psi);
                if (p == null) return (false, "无法启动 xray.exe");
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(5000);
                string combined = (stdout + "\n" + stderr).Trim();
                return (p.ExitCode == 0, combined);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
            finally
            {
                try { if (File.Exists(tempCfg)) File.Delete(tempCfg); } catch { }
            }
        }

        public static (bool ok, string message) CreateDesktopShortcut()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName
                                 ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CsXray.exe");
                string workDir = Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = Path.Combine(desktop, "CsXray.lnk");

                string script = $"$s=(New-Object -COM WScript.Shell).CreateShortcut('{lnkPath.Replace("'", "''")}');" +
                                $"$s.TargetPath='{exePath.Replace("'", "''")}';" +
                                $"$s.WorkingDirectory='{workDir.Replace("'", "''")}';" +
                                $"$s.IconLocation='{exePath.Replace("'", "''")},0';" +
                                "$s.Save()";

                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                proc?.WaitForExit(5000);
                return File.Exists(lnkPath)
                    ? (true, $"已在桌面创建快捷方式: {lnkPath}")
                    : (false, "未能创建桌面快捷方式");
            }
            catch (Exception ex)
            {
                return (false, $"创建桌面快捷方式失败: {ex.Message}");
            }
        }
    }
}
