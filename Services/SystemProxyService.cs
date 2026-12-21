using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CsXray.Services
{
    public class SystemProxyService
    {
        private TcpListener? _pacListener;
        private volatile bool _isPacRunning = false;
        private int _currentPacPort = 0;
        private int _currentSocksPort = 1080;
        private int _currentHttpPort = 1082;
        private bool _currentAllowLan = false;
        private readonly object _pacLock = new();

        public event Action<string>? LogReceived;

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;
        private const int INTERNET_OPTION_PER_CONNECTION_OPTION = 75;

        private const int INTERNET_PER_CONN_FLAGS = 1;
        private const int INTERNET_PER_CONN_PROXY_SERVER = 2;
        private const int INTERNET_PER_CONN_PROXY_BYPASS = 3;
        private const int INTERNET_PER_CONN_AUTOCONFIG_URL = 4;

        private const int PROXY_TYPE_DIRECT = 0x00000001;
        private const int PROXY_TYPE_PROXY = 0x00000002;
        private const int PROXY_TYPE_AUTO_PROXY_URL = 0x00000004;

        private const string DefaultBypass = "localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*;<local>";

        public void SetMode(string mode, int httpPort = 1082, int socksPort = 1080, int pacPort = 1083, bool allowLan = false)
        {
            _currentHttpPort = httpPort;
            _currentSocksPort = socksPort;

            switch (mode.ToLowerInvariant())
            {
                case "proxy":
                case "global":
                    StopPacServer();
                    ApplyWinInetProxy(
                        PROXY_TYPE_DIRECT | PROXY_TYPE_PROXY,
                        $"127.0.0.1:{httpPort}",
                        DefaultBypass,
                        "");
                    LogReceived?.Invoke($"[系统代理] 已切换为全局代理 (127.0.0.1:{httpPort})");
                    break;

                case "pac":
                    bool pacOk = StartPacServer(pacPort, socksPort, httpPort, allowLan);
                    string pacUrl = $"http://127.0.0.1:{pacPort}/pac.txt?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    ApplyWinInetProxy(
                        PROXY_TYPE_DIRECT | PROXY_TYPE_AUTO_PROXY_URL,
                        "",
                        "",
                        pacUrl);
                    LogReceived?.Invoke(pacOk
                        ? $"[系统代理] 已切换为 PAC 自动代理 ({pacUrl})"
                        : $"[系统代理] 已写入 PAC 地址 ({pacUrl})，但本地 PAC 服务端口 {pacPort} 启动失败");
                    break;

                case "direct":
                default:
                    StopPacServer();
                    ApplyWinInetProxy(PROXY_TYPE_DIRECT, "", "", "");
                    LogReceived?.Invoke("[系统代理] 已切换为不使用代理 (直连模式)");
                    break;
            }
        }

        public void ResetOnExit()
        {
            try
            {
                StopPacServer();
                ApplyWinInetProxy(PROXY_TYPE_DIRECT, "", "", "");
            }
            catch { }
        }

        private bool StartPacServer(int pacPort, int socksPort, int httpPort, bool allowLan)
        {
            lock (_pacLock)
            {
                _currentSocksPort = socksPort;
                _currentHttpPort = httpPort;

                if (_isPacRunning && _currentPacPort == pacPort && _currentAllowLan == allowLan)
                {
                    return true;
                }

                StopPacServerInternal();

                try
                {
                    IPAddress bindIp = allowLan ? IPAddress.Any : IPAddress.Loopback;
                    _pacListener = new TcpListener(bindIp, pacPort);
                    _pacListener.Start();
                    _isPacRunning = true;
                    _currentPacPort = pacPort;
                    _currentAllowLan = allowLan;

                    var listener = _pacListener;
                    Task.Run(() => AcceptLoopAsync(listener));
                    return true;
                }
                catch (Exception ex)
                {
                    LogReceived?.Invoke($"[PAC] 启动本地 PAC 服务失败 (端口 {pacPort}): {ex.Message}");
                    StopPacServerInternal();
                    return false;
                }
            }
        }

        private async Task AcceptLoopAsync(TcpListener listener)
        {
            while (_isPacRunning)
            {
                TcpClient? client = null;
                try
                {
                    client = await listener.AcceptTcpClientAsync();
                    _ = Task.Run(() => HandleClientAsync(client));
                }
                catch
                {
                    client?.Dispose();
                    if (!_isPacRunning) break;
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 5000;
                    using var stream = client.GetStream();

                    // Read HTTP request header (consume until \r\n\r\n or first chunk)
                    byte[] reqBuf = new byte[4096];
                    int read = await stream.ReadAsync(reqBuf, 0, reqBuf.Length);
                    string reqText = read > 0 ? Encoding.ASCII.GetString(reqBuf, 0, read) : "";

                    // Detect Host header so LAN clients get the LAN IP in PAC return value
                    string proxyHost = "127.0.0.1";
                    var hostMatch = Regex.Match(reqText, @"^Host:\s*([^\r\n:]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                    if (hostMatch.Success)
                    {
                        string h = hostMatch.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(h)) proxyHost = h;
                    }

                    string pacBody = BuildPacContent(proxyHost, _currentSocksPort, _currentHttpPort);
                    byte[] bodyBytes = Encoding.UTF8.GetBytes(pacBody);

                    string headers =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/x-ns-proxy-autoconfig; charset=utf-8\r\n" +
                        "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                        $"Content-Length: {bodyBytes.Length}\r\n" +
                        "Connection: close\r\n\r\n";

                    byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
                    await stream.WriteAsync(headerBytes, 0, headerBytes.Length);
                    await stream.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                    await stream.FlushAsync();
                }
                catch { }
            }
        }

        private static string BuildPacContent(string host, int socksPort, int httpPort)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string pacPath = Path.Combine(baseDir, "pac.txt");
            string proxyValue = $"SOCKS5 {host}:{socksPort}; SOCKS {host}:{socksPort}; PROXY {host}:{httpPort}; DIRECT";

            if (!File.Exists(pacPath))
            {
                return $"function FindProxyForURL(url, host) {{ return \"{proxyValue}\"; }}";
            }

            string template = File.ReadAllText(pacPath, Encoding.UTF8);

            if (template.Contains("__PROXY__"))
            {
                return template.Replace("__PROXY__", proxyValue);
            }

            // Replace WinXray-style: var proxy = '...';
            string replaced = Regex.Replace(
                template,
                @"var\s+proxy\s*=\s*['""][^'""]*['""]\s*;",
                $"var proxy = '{proxyValue}';",
                RegexOptions.IgnoreCase);

            return replaced;
        }

        private void StopPacServer()
        {
            lock (_pacLock)
            {
                StopPacServerInternal();
            }
        }

        private void StopPacServerInternal()
        {
            _isPacRunning = false;
            _currentPacPort = 0;
            try
            {
                _pacListener?.Stop();
            }
            catch { }
            _pacListener = null;
        }

        private void ApplyWinInetProxy(int flags, string proxyServer, string proxyBypass, string autoConfigUrl)
        {
            IntPtr optionsPtr = IntPtr.Zero;
            IntPtr listPtr = IntPtr.Zero;
            IntPtr strProxyPtr = IntPtr.Zero;
            IntPtr strBypassPtr = IntPtr.Zero;
            IntPtr strPacPtr = IntPtr.Zero;

            try
            {
                strProxyPtr = Marshal.StringToHGlobalUni(proxyServer ?? "");
                strBypassPtr = Marshal.StringToHGlobalUni(proxyBypass ?? "");
                strPacPtr = Marshal.StringToHGlobalUni(autoConfigUrl ?? "");

                var options = new INTERNET_PER_CONN_OPTION[4];
                options[0] = new INTERNET_PER_CONN_OPTION
                {
                    dwOption = INTERNET_PER_CONN_FLAGS,
                    Value = new INTERNET_PER_CONN_OPTION_UNION { dwValue = flags }
                };
                options[1] = new INTERNET_PER_CONN_OPTION
                {
                    dwOption = INTERNET_PER_CONN_PROXY_SERVER,
                    Value = new INTERNET_PER_CONN_OPTION_UNION { pszValue = strProxyPtr }
                };
                options[2] = new INTERNET_PER_CONN_OPTION
                {
                    dwOption = INTERNET_PER_CONN_PROXY_BYPASS,
                    Value = new INTERNET_PER_CONN_OPTION_UNION { pszValue = strBypassPtr }
                };
                options[3] = new INTERNET_PER_CONN_OPTION
                {
                    dwOption = INTERNET_PER_CONN_AUTOCONFIG_URL,
                    Value = new INTERNET_PER_CONN_OPTION_UNION { pszValue = strPacPtr }
                };

                int optSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION));
                optionsPtr = Marshal.AllocCoTaskMem(optSize * options.Length);
                for (int i = 0; i < options.Length; i++)
                {
                    IntPtr itemPtr = IntPtr.Add(optionsPtr, i * optSize);
                    Marshal.StructureToPtr(options[i], itemPtr, false);
                }

                var list = new INTERNET_PER_CONN_OPTION_LIST
                {
                    dwSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION_LIST)),
                    pszConnection = IntPtr.Zero, // Default LAN connection
                    dwOptionCount = options.Length,
                    dwOptionError = 0,
                    pOptions = optionsPtr
                };

                listPtr = Marshal.AllocCoTaskMem(list.dwSize);
                Marshal.StructureToPtr(list, listPtr, false);

                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, listPtr, list.dwSize);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch (Exception ex)
            {
                LogReceived?.Invoke($"[系统代理] 设置 WinINet 系统代理异常: {ex.Message}");
            }
            finally
            {
                if (listPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(listPtr);
                if (optionsPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(optionsPtr);
                if (strProxyPtr != IntPtr.Zero) Marshal.FreeHGlobal(strProxyPtr);
                if (strBypassPtr != IntPtr.Zero) Marshal.FreeHGlobal(strBypassPtr);
                if (strPacPtr != IntPtr.Zero) Marshal.FreeHGlobal(strPacPtr);
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INTERNET_PER_CONN_OPTION_UNION
        {
            [FieldOffset(0)]
            public int dwValue;
            [FieldOffset(0)]
            public IntPtr pszValue;
            [FieldOffset(0)]
            public System.Runtime.InteropServices.ComTypes.FILETIME ftValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INTERNET_PER_CONN_OPTION
        {
            public int dwOption;
            public INTERNET_PER_CONN_OPTION_UNION Value;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct INTERNET_PER_CONN_OPTION_LIST
        {
            public int dwSize;
            public IntPtr pszConnection;
            public int dwOptionCount;
            public int dwOptionError;
            public IntPtr pOptions;
        }

        [DllImport("wininet.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);
    }
}
