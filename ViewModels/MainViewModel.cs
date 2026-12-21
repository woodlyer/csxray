using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using CsXray.Models;
using CsXray.Services;

namespace CsXray.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        private readonly StorageService _storageService;
        private readonly CoreProcessManager _coreManager;
        private readonly SystemProxyService _proxyService;
        private readonly PingService _pingService;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _watchdogTimer;

        private AppSettings _settings;
        private NodeConfig? _selectedNode;
        private NodeConfig? _activeNode;
        private SubscriptionItem? _selectedSubscription;
        private string _proxyMode = "pac";
        private bool _isRunning = false;
        private bool _userStopped = true;
        private readonly StringBuilder _logBuilder = new();
        private string _logText = "";
        private bool _isTestingSpeed = false;
        private bool _isUpdatingSubscriptions = false;
        private string _outboundsJsonText = "";
        private string _coreConfigJsonText = "";
        private string _lanIp = "127.0.0.1";
        private string _proxyTestResult = "";

        public ObservableCollection<NodeConfig> Nodes { get; } = new();
        public ObservableCollection<SubscriptionItem> Subscriptions { get; } = new();

        public NodeConfig? SelectedNode
        {
            get => _selectedNode;
            set => SetField(ref _selectedNode, value);
        }

        public SubscriptionItem? SelectedSubscription
        {
            get => _selectedSubscription;
            set => SetField(ref _selectedSubscription, value);
        }

        public NodeConfig? ActiveNode
        {
            get => _activeNode;
            set
            {
                if (_activeNode != null)
                {
                    _activeNode.IsActive = false;
                    _activeNode.Status = "";
                }
                _activeNode = value;
                if (_activeNode != null)
                {
                    _activeNode.IsActive = true;
                    _activeNode.Status = _isRunning ? "活动服务器：正常" : "";
                }
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
            }
        }

        public string ProxyMode
        {
            get => _proxyMode;
            set
            {
                if (SetField(ref _proxyMode, value))
                {
                    _settings.ProxyMode = value;
                    _proxyService.SetMode(value, _settings.HttpPort, _settings.SocksPort, _settings.PacPort, _settings.AllowLan);
                    _storageService.Save(_settings);
                    OnPropertyChanged(nameof(IsDirectMode));
                    OnPropertyChanged(nameof(IsProxyMode));
                    OnPropertyChanged(nameof(IsPacMode));
                }
            }
        }

        public bool IsDirectMode
        {
            get => _proxyMode == "direct";
            set { if (value) ProxyMode = "direct"; }
        }

        public bool IsProxyMode
        {
            get => _proxyMode == "proxy";
            set { if (value) ProxyMode = "proxy"; }
        }

        public bool IsPacMode
        {
            get => _proxyMode == "pac";
            set { if (value) ProxyMode = "pac"; }
        }

        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                if (SetField(ref _isRunning, value))
                {
                    if (_activeNode != null)
                    {
                        _activeNode.Status = _isRunning ? "活动服务器：正常" : "";
                    }
                    OnPropertyChanged(nameof(ToggleServiceButtonText));
                    OnPropertyChanged(nameof(StatusText));
                }
            }
        }

        public string ToggleServiceButtonText => _isRunning ? "停止服务" : "启动服务";

        public string StatusText
        {
            get
            {
                if (!_isRunning) return "服务未启动";
                if (_activeNode != null) return $"活动服务器: {_activeNode.Ps} ({_activeNode.Address}:{_activeNode.Port})";
                return "服务运行中 (未选定服务器)";
            }
        }

        public bool AutoReconnect
        {
            get => _settings.AutoReconnect;
            set
            {
                if (_settings.AutoReconnect != value)
                {
                    _settings.AutoReconnect = value;
                    _storageService.Save(_settings);
                    OnPropertyChanged();
                }
            }
        }

        public int SocksPort
        {
            get => _settings.SocksPort;
            set
            {
                if (_settings.SocksPort != value)
                {
                    _settings.SocksPort = value;
                    OnPropertyChanged();
                }
            }
        }

        public int HttpPort
        {
            get => _settings.HttpPort;
            set
            {
                if (_settings.HttpPort != value)
                {
                    _settings.HttpPort = value;
                    OnPropertyChanged();
                }
            }
        }

        public int PacPort
        {
            get => _settings.PacPort;
            set
            {
                if (_settings.PacPort != value)
                {
                    _settings.PacPort = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(LocalPacUrl));
                    OnPropertyChanged(nameof(LanPacUrl));
                }
            }
        }

        public string LocalPacUrl => $"http://127.0.0.1:{PacPort}/pac.txt";
        public string LanPacUrl => $"http://{_lanIp}:{PacPort}/pac.txt";

        public bool AllowLan
        {
            get => _settings.AllowLan;
            set
            {
                if (_settings.AllowLan != value)
                {
                    _settings.AllowLan = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool AutoStart
        {
            get => _settings.AutoStart;
            set
            {
                if (_settings.AutoStart != value)
                {
                    _settings.AutoStart = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool EnableGitGithubProxy
        {
            get => _settings.EnableGitGithubProxy;
            set
            {
                if (_settings.EnableGitGithubProxy != value)
                {
                    _settings.EnableGitGithubProxy = value;
                    OnPropertyChanged();
                }
            }
        }

        public int TestIntervalSeconds
        {
            get => _settings.TestIntervalSeconds;
            set
            {
                if (_settings.TestIntervalSeconds != value)
                {
                    _settings.TestIntervalSeconds = Math.Max(5, value);
                    _watchdogTimer.Interval = TimeSpan.FromSeconds(_settings.TestIntervalSeconds);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TestIntervalDisplay));
                }
            }
        }

        public string TestIntervalDisplay => $"{TestIntervalSeconds} 秒";

        public int MaxTestConcurrency
        {
            get => _settings.MaxTestConcurrency;
            set
            {
                if (_settings.MaxTestConcurrency != value)
                {
                    _settings.MaxTestConcurrency = Math.Max(1, value);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(MaxTestConcurrencyDisplay));
                }
            }
        }

        public string MaxTestConcurrencyDisplay => $"{MaxTestConcurrency} 并发";

        public bool AutoRefreshSubscription
        {
            get => _settings.AutoRefreshSubscription;
            set
            {
                if (_settings.AutoRefreshSubscription != value)
                {
                    _settings.AutoRefreshSubscription = value;
                    _storageService.Save(_settings);
                    OnPropertyChanged();
                }
            }
        }

        public string OutboundsJsonText
        {
            get => _outboundsJsonText;
            set => SetField(ref _outboundsJsonText, value);
        }

        public string CoreConfigJsonText
        {
            get => _coreConfigJsonText;
            set => SetField(ref _coreConfigJsonText, value);
        }

        public string ProxyTestResult
        {
            get => _proxyTestResult;
            set => SetField(ref _proxyTestResult, value);
        }

        public string LogText
        {
            get => _logText;
            set => SetField(ref _logText, value);
        }

        public bool IsTestingSpeed
        {
            get => _isTestingSpeed;
            set => SetField(ref _isTestingSpeed, value);
        }

        public bool IsUpdatingSubscriptions
        {
            get => _isUpdatingSubscriptions;
            set => SetField(ref _isUpdatingSubscriptions, value);
        }

        public MainViewModel()
        {
            _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            _storageService = new StorageService();
            _coreManager = new CoreProcessManager();
            _proxyService = new SystemProxyService();
            _pingService = new PingService();
            _lanIp = SystemToolsService.GetLanIpAddress();

            _settings = _storageService.Load();
            _settings.AutoStart = SystemToolsService.GetAutoStartEnabled();
            _proxyMode = _settings.ProxyMode;

            _coreManager.LogReceived += AppendLog;
            _proxyService.LogReceived += AppendLog;
            _coreManager.StatusChanged += running =>
            {
                _dispatcher.Invoke(() =>
                {
                    IsRunning = running;
                    if (!running && !_userStopped)
                    {
                        _proxyService.SetMode("direct", _settings.HttpPort, _settings.SocksPort, _settings.PacPort);
                    }
                });
            };

            foreach (var node in _settings.Nodes)
            {
                Nodes.Add(node);
            }

            if (_settings.Subscriptions != null)
            {
                foreach (var sub in _settings.Subscriptions)
                {
                    Subscriptions.Add(sub);
                }
            }

            if (!string.IsNullOrEmpty(_settings.ActiveNodeId))
            {
                var found = Nodes.FirstOrDefault(n => n.Id == _settings.ActiveNodeId);
                if (found != null) ActiveNode = found;
            }

            if (ActiveNode == null && Nodes.Count > 0)
            {
                ActiveNode = Nodes[0];
            }

            RefreshOutboundsJsonText();
            RefreshCoreConfigJsonText();

            _watchdogTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Max(5, _settings.TestIntervalSeconds))
            };
            _watchdogTimer.Tick += async (s, e) => await WatchdogTickAsync();
            _watchdogTimer.Start();
        }

        private async Task WatchdogTickAsync()
        {
            if (_userStopped || !AutoReconnect || IsTestingSpeed) return;

            if (!_coreManager.IsRunning && Nodes.Count > 0)
            {
                AppendLog("[自动重连] 检测到核心进程异常退出，正在重新检测并连接最快服务器...");
                await TestAndConnectFastestAsync();
            }
        }

        public void AppendLog(string message)
        {
            _dispatcher.Invoke(() =>
            {
                string time = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss");
                _logBuilder.AppendLine($"{time} {message}");
                if (_logBuilder.Length > 50000)
                {
                    _logBuilder.Remove(0, 10000);
                }
                LogText = _logBuilder.ToString();
            });
        }

        public void ClearLog()
        {
            _logBuilder.Clear();
            LogText = "";
        }

        public void ToggleService()
        {
            if (_isRunning)
            {
                _userStopped = true;
                _coreManager.Stop();
                _proxyService.SetMode("direct", _settings.HttpPort, _settings.SocksPort, _settings.PacPort);
            }
            else
            {
                if (ActiveNode == null)
                {
                    if (Nodes.Count > 0) ActiveNode = Nodes[0];
                    else
                    {
                        MessageBox.Show("请先添加或导入代理服务器节点！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                }
                StartService(ActiveNode!);
            }
        }

        public void StartService(NodeConfig node)
        {
            _userStopped = false;
            ActiveNode = node;
            _settings.ActiveNodeId = node.Id;
            SaveData();

            bool ok = _coreManager.Start(node, _settings);
            if (ok)
            {
                _proxyService.SetMode(_proxyMode, _settings.HttpPort, _settings.SocksPort, _settings.PacPort, _settings.AllowLan);
            }
            else
            {
                _proxyService.SetMode("direct", _settings.HttpPort, _settings.SocksPort, _settings.PacPort, _settings.AllowLan);
            }
        }

        public void SetAsActive(NodeConfig node)
        {
            StartService(node);
        }

        public async Task TestAllSpeedsAsync()
        {
            if (IsTestingSpeed) return;
            IsTestingSpeed = true;
            AppendLog($"[测速] 开始并发检测所有服务器延迟 (并发数: {MaxTestConcurrency})...");

            try
            {
                await _pingService.TestAllNodesAsync(Nodes.ToList(), MaxTestConcurrency);
                AppendLog("[测速] 所有服务器延迟检测完成！");
            }
            finally
            {
                IsTestingSpeed = false;
            }
        }

        public async Task TestAndConnectFastestAsync()
        {
            if (Nodes.Count == 0)
            {
                MessageBox.Show("当前列表无服务器节点，无法检测！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            AppendLog("[自动选择] 开始检测所有节点并切换到最快服务器...");
            await TestAllSpeedsAsync();

            var fastest = Nodes
                .Where(n => n.AutoConnect && n.Delay > 0)
                .OrderBy(n => n.Delay)
                .FirstOrDefault();

            if (fastest != null)
            {
                AppendLog($"[自动选择] 最快节点: {fastest.Ps} (响应速度: {fastest.DelayText})，正在自动连接...");
                StartService(fastest);
            }
            else
            {
                AppendLog("[自动选择] 未检测到任何可用服务器！");
            }
        }

        public void ImportFromClipboard()
        {
            try
            {
                string text = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(text))
                {
                    MessageBox.Show("剪贴板内容为空！请先复制节点分享链接或订阅地址。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                text = text.Trim();

                if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[订阅] 检测到订阅链接: {text}，正在下载更新...");
                    Task.Run(async () =>
                    {
                        var fetched = await LinkParser.FetchSubscriptionAsync(text);
                        _dispatcher.Invoke(() =>
                        {
                            if (fetched.Count > 0)
                            {
                                foreach (var f in fetched) Nodes.Add(f);
                                if (!Subscriptions.Any(s => string.Equals(s.Url, text, StringComparison.OrdinalIgnoreCase)))
                                {
                                    Subscriptions.Add(new SubscriptionItem
                                    {
                                        Enabled = true,
                                        Ps = "剪贴板导入订阅",
                                        Url = text,
                                        Status = $"已导入 {fetched.Count} 个"
                                    });
                                }
                                SaveData();
                                RefreshOutboundsJsonText();
                                AppendLog($"[订阅] 成功导入 {fetched.Count} 个服务器节点！");
                                MessageBox.Show($"已成功从订阅导入 {fetched.Count} 个服务器！", "导入成功", MessageBoxButton.OK, MessageBoxImage.Information);
                            }
                            else
                            {
                                AppendLog("[订阅] 无法获取订阅内容或未解析出有效节点！");
                                MessageBox.Show("无法从订阅链接解析出有效节点，请检查网络或链接是否有效。", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                            }
                        });
                    });
                    return;
                }

                var nodes = LinkParser.ImportFromText(text);
                if (nodes.Count > 0)
                {
                    foreach (var n in nodes) Nodes.Add(n);
                    SaveData();
                    RefreshOutboundsJsonText();
                    AppendLog($"[导入] 成功导入 {nodes.Count} 个服务器节点！");
                    MessageBox.Show($"已成功导入 {nodes.Count} 个节点！", "导入成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show("剪贴板中未识别出有效节点链接或订阅配置！\n支持: vmess://, vless://, trojan://, ss://, hysteria2://, tuic:// 及通用 JSON 数组。", "未识别", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导入失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void AddSubscription(string ps, string url)
        {
            var item = new SubscriptionItem
            {
                Enabled = true,
                Ps = string.IsNullOrWhiteSpace(ps) ? "新订阅" : ps.Trim(),
                Url = url.Trim(),
                Status = "待更新"
            };
            Subscriptions.Add(item);
            SelectedSubscription = item;
            SaveData();
        }

        public void RemoveSelectedSubscription()
        {
            if (SelectedSubscription == null) return;
            Subscriptions.Remove(SelectedSubscription);
            SelectedSubscription = null;
            SaveData();
        }

        public void SetAllSubscriptionsEnabled(bool enabled)
        {
            foreach (var sub in Subscriptions)
            {
                sub.Enabled = enabled;
            }
            SaveData();
        }

        public async Task UpdateAllSubscriptionsAsync()
        {
            if (IsUpdatingSubscriptions) return;
            var targets = Subscriptions.Where(s => s.Enabled && !string.IsNullOrWhiteSpace(s.Url)).ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show("请先添加并勾选至少一个有效的订阅地址！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            IsUpdatingSubscriptions = true;
            int totalAdded = 0;
            try
            {
                foreach (var sub in targets)
                {
                    sub.Status = "更新中...";
                    AppendLog($"[订阅] 正在更新订阅 [{sub.Ps}]: {sub.Url}");
                    var fetched = await LinkParser.FetchSubscriptionAsync(sub.Url);
                    if (fetched.Count > 0)
                    {
                        // 移除该订阅原有的旧节点，再写入新节点
                        var oldNodes = Nodes.Where(n => string.Equals(n.SubscribeUrl, sub.Url, StringComparison.OrdinalIgnoreCase)).ToList();
                        foreach (var old in oldNodes) Nodes.Remove(old);
                        foreach (var f in fetched) Nodes.Add(f);
                        sub.Status = $"成功 ({fetched.Count})";
                        totalAdded += fetched.Count;
                        AppendLog($"[订阅] [{sub.Ps}] 更新成功，共 {fetched.Count} 个节点。");
                    }
                    else
                    {
                        sub.Status = "更新失败";
                        AppendLog($"[订阅] [{sub.Ps}] 更新失败，未获取到有效节点。");
                    }
                }
                SaveData();
                RefreshOutboundsJsonText();
                MessageBox.Show($"订阅更新完成，共获取 {totalAdded} 个有效节点。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally
            {
                IsUpdatingSubscriptions = false;
            }
        }

        public void RefreshOutboundsJsonText()
        {
            OutboundsJsonText = JsonHelper.SerializeIndented(Nodes.ToList());
        }

        public (bool ok, string message) ApplyOutboundsJsonText()
        {
            string raw = OutboundsJsonText?.Trim() ?? "";
            if (string.IsNullOrEmpty(raw))
            {
                return (false, "内容不能为空！");
            }

            try
            {
                var imported = LinkParser.ImportFromText(raw);
                if (imported.Count == 0)
                {
                    // 尝试直接反序列化为 CsXray 的 NodeConfig 列表
                    var direct = JsonHelper.Deserialize<List<NodeConfig>>(raw);
                    if (direct != null && direct.Count > 0)
                    {
                        imported = direct;
                    }
                }

                if (imported.Count == 0)
                {
                    return (false, "未解析出任何有效的服务器节点，请检查 JSON 或分享链接格式。");
                }

                Nodes.Clear();
                foreach (var n in imported)
                {
                    if (string.IsNullOrEmpty(n.Id)) n.Id = Guid.NewGuid().ToString("N");
                    Nodes.Add(n);
                }

                if (Nodes.Count > 0 && (ActiveNode == null || !Nodes.Any(n => n.Id == ActiveNode.Id)))
                {
                    ActiveNode = Nodes[0];
                }

                SaveData();
                RefreshOutboundsJsonText();
                AppendLog($"[服务器配置] 已更新服务器列表，共 {Nodes.Count} 个节点。");
                return (true, $"已成功更新 {Nodes.Count} 个服务器节点！");
            }
            catch (Exception ex)
            {
                return (false, $"解析失败: {ex.Message}");
            }
        }

        public void RefreshCoreConfigJsonText()
        {
            CoreConfigJsonText = !string.IsNullOrWhiteSpace(_settings.CustomCoreTemplateJson)
                ? _settings.CustomCoreTemplateJson!
                : ConfigGenerator.GetDefaultCoreTemplateJson(_settings);
        }

        public void ResetCoreConfigToDefault()
        {
            _settings.CustomCoreTemplateJson = null;
            CoreConfigJsonText = ConfigGenerator.GetDefaultCoreTemplateJson(_settings);
            SaveData();
            AppendLog("[Core配置] 已重置为默认内核配置（AsIs 防泄漏 + 国内外智能 DNS 分流）。");
        }

        public (bool ok, string message) ApplyCoreConfigJson()
        {
            string raw = CoreConfigJsonText?.Trim() ?? "";
            if (string.IsNullOrEmpty(raw))
            {
                ResetCoreConfigToDefault();
                return (true, "已恢复为默认 Core 内核配置。");
            }

            try
            {
                if (JsonHelper.DeserializeObject(raw) is not Dictionary<string, object> parsed)
                {
                    return (false, "Core 配置必须是有效的 JSON 对象（以 { 开头 } 结尾）。");
                }

                if (!parsed.ContainsKey("inbounds") || !parsed.ContainsKey("outbounds"))
                {
                    return (false, "Core 配置必须包含 inbounds 和 outbounds 字段。");
                }

                _settings.CustomCoreTemplateJson = JsonHelper.FormatJson(raw);
                CoreConfigJsonText = _settings.CustomCoreTemplateJson;
                SaveData();
                AppendLog("[Core配置] 已保存自定义内核配置。");

                if (_isRunning && _activeNode != null)
                {
                    StartService(_activeNode);
                }

                return (true, "内核配置已更新并保存！");
            }
            catch (Exception ex)
            {
                return (false, $"JSON 语法错误: {ex.Message}");
            }
        }

        public (bool ok, string message) TestCoreConfigJson()
        {
            var testNode = ActiveNode ?? Nodes.FirstOrDefault() ?? new NodeConfig
            {
                Protocol = "socks",
                Address = "127.0.0.1",
                Port = 1080
            };

            var tempSettings = new AppSettings
            {
                SocksPort = SocksPort,
                HttpPort = HttpPort,
                AllowLan = AllowLan,
                CustomCoreTemplateJson = CoreConfigJsonText
            };

            try
            {
                string fullJson = ConfigGenerator.Generate(testNode, tempSettings);
                return SystemToolsService.TestXrayConfig(fullJson);
            }
            catch (Exception ex)
            {
                return (false, $"生成配置失败: {ex.Message}");
            }
        }

        public (bool ok, string message) SaveAdvancedSettings()
        {
            if (SocksPort <= 0 || SocksPort > 65535 || HttpPort <= 0 || HttpPort > 65535 || PacPort <= 0 || PacPort > 65535)
            {
                return (false, "端口号必须在 1 ~ 65535 之间！");
            }

            if (SocksPort == HttpPort || SocksPort == PacPort || HttpPort == PacPort)
            {
                return (false, "SOCKS、HTTP、PAC 三个端口不能相同！");
            }

            SystemToolsService.SetAutoStart(AutoStart);

            string gitMsg = "";
            var gitRes = SystemToolsService.SetGitGithubProxy(EnableGitGithubProxy, HttpPort);
            if (!gitRes.ok && EnableGitGithubProxy)
            {
                gitMsg = $"\n（Git 代理设置提示: {gitRes.message}）";
            }

            SaveData();
            RefreshCoreConfigJsonText();
            AppendLog($"[高级配置] 已保存: SOCKS={SocksPort}, HTTP={HttpPort}, PAC={PacPort}, 局域网={(AllowLan ? "允许" : "禁止")}, 开机启动={(AutoStart ? "是" : "否")}");

            if (_isRunning && _activeNode != null)
            {
                StartService(_activeNode);
            }
            else
            {
                _proxyService.SetMode(_proxyMode, HttpPort, SocksPort, PacPort, AllowLan);
            }

            return (true, "高级配置已保存并生效！" + gitMsg);
        }

        public async Task TestCurrentProxyAsync()
        {
            if (!_isRunning)
            {
                ProxyTestResult = "请先在首页启动代理服务后再测速。";
                return;
            }
            ProxyTestResult = "正在通过本地代理访问 Google 204 检测...";
            var res = await SystemToolsService.TestProxyConnectivityAsync(HttpPort);
            ProxyTestResult = res.message;
            AppendLog($"[连通性检测] {res.message}");
        }

        public void CopyShareLink(NodeConfig node)
        {
            try
            {
                string link = LinkParser.ExportLink(node);
                Clipboard.SetText(link);
                AppendLog($"[复制] 已复制节点链接: {link}");
                MessageBox.Show("节点分享链接已复制到剪贴板！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"生成分享链接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void DeleteNode(NodeConfig node)
        {
            int idx = Nodes.IndexOf(node);
            Nodes.Remove(node);
            if (ActiveNode == node)
            {
                if (Nodes.Count > 0)
                {
                    var next = Nodes[Math.Min(idx, Nodes.Count - 1)];
                    if (_isRunning) StartService(next);
                    else ActiveNode = next;
                }
                else
                {
                    ActiveNode = null;
                    if (_isRunning) _coreManager.Stop();
                }
            }
            SaveData();
            RefreshOutboundsJsonText();
        }

        public void ClearNodes()
        {
            if (MessageBox.Show("确定要清空所有服务器列表吗？", "警告", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Nodes.Clear();
                ActiveNode = null;
                if (_isRunning) _coreManager.Stop();
                SaveData();
                RefreshOutboundsJsonText();
            }
        }

        public void MoveUp(NodeConfig node)
        {
            int idx = Nodes.IndexOf(node);
            if (idx > 0)
            {
                Nodes.Move(idx, idx - 1);
                SelectedNode = node;
                SaveData();
                RefreshOutboundsJsonText();
            }
        }

        public void MoveDown(NodeConfig node)
        {
            int idx = Nodes.IndexOf(node);
            if (idx >= 0 && idx < Nodes.Count - 1)
            {
                Nodes.Move(idx, idx + 1);
                SelectedNode = node;
                SaveData();
                RefreshOutboundsJsonText();
            }
        }

        public void MoveToTop(NodeConfig node)
        {
            int idx = Nodes.IndexOf(node);
            if (idx > 0)
            {
                Nodes.Move(idx, 0);
                SelectedNode = node;
                SaveData();
                RefreshOutboundsJsonText();
            }
        }

        public void MoveToBottom(NodeConfig node)
        {
            int idx = Nodes.IndexOf(node);
            if (idx >= 0 && idx < Nodes.Count - 1)
            {
                Nodes.Move(idx, Nodes.Count - 1);
                SelectedNode = node;
                SaveData();
                RefreshOutboundsJsonText();
            }
        }

        public void SortBySpeed()
        {
            var sorted = Nodes
                .OrderBy(n => n.Delay <= 0 ? int.MaxValue : n.Delay)
                .ToList();

            Nodes.Clear();
            foreach (var s in sorted) Nodes.Add(s);
            SaveData();
            RefreshOutboundsJsonText();
        }

        public void SaveData()
        {
            _settings.Nodes = Nodes.ToList();
            _settings.Subscriptions = Subscriptions.ToList();
            _settings.SubscribeUrls = Subscriptions.Select(s => s.Url).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
            _settings.ActiveNodeId = ActiveNode?.Id;
            _storageService.Save(_settings);
        }

        public void OpenPacFile()
        {
            try
            {
                string pacPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pac.txt");
                if (!File.Exists(pacPath))
                {
                    File.WriteAllText(pacPath, "// PAC 规则文件\r\n");
                }
                Process.Start(new ProcessStartInfo
                {
                    FileName = "notepad.exe",
                    Arguments = $"\"{pacPath}\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开 PAC 文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenConfigFolder()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{dir}\"", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开配置目录失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenCoreFolder()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "xray-core");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{dir}\"", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开内核目录失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开链接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OnExit()
        {
            _watchdogTimer.Stop();
            _userStopped = true;
            _coreManager.Stop();
            _proxyService.ResetOnExit();
            SaveData();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
