using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CsXray.Models;
using CsXray.Services;
using CsXray.ViewModels;
using WinForms = System.Windows.Forms;

namespace CsXray.Views
{
    public partial class MainWindow : Window
    {
        private MainViewModel Vm => (MainViewModel)DataContext;
        private WinForms.NotifyIcon? _trayIcon;
        private bool _forceExit = false;

        public MainWindow()
        {
            InitializeComponent();
            InitSystemTray();
        }

        private void InitSystemTray()
        {
            try
            {
                Icon? appIcon = null;
                var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
                if (streamInfo != null)
                {
                    appIcon = new Icon(streamInfo.Stream);
                }

                var menu = new WinForms.ContextMenuStrip();
                menu.Items.Add("显示主窗口", null, (s, e) => RestoreFromTray());
                menu.Items.Add(new WinForms.ToolStripSeparator());
                menu.Items.Add("不使用代理 (直连)", null, (s, e) => Dispatcher.Invoke(() => Vm.ProxyMode = "direct"));
                menu.Items.Add("全局代理", null, (s, e) => Dispatcher.Invoke(() => Vm.ProxyMode = "proxy"));
                menu.Items.Add("PAC 代理", null, (s, e) => Dispatcher.Invoke(() => Vm.ProxyMode = "pac"));
                menu.Items.Add(new WinForms.ToolStripSeparator());
                menu.Items.Add("启动 / 停止服务", null, (s, e) => Dispatcher.Invoke(() => Vm.ToggleService()));
                menu.Items.Add(new WinForms.ToolStripSeparator());
                menu.Items.Add("退出 CsXray", null, (s, e) => Dispatcher.Invoke(ExitApplication));

                _trayIcon = new WinForms.NotifyIcon
                {
                    Icon = appIcon ?? SystemIcons.Application,
                    Text = "CsXray 0.1",
                    Visible = true,
                    ContextMenuStrip = menu
                };
                _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(RestoreFromTray);
            }
            catch { }
        }

        private void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
        }

        private void ExitApplication()
        {
            _forceExit = true;
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            Vm.OnExit();
            Close();
            Application.Current.Shutdown();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_forceExit && _trayIcon != null)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            Vm.OnExit();
            base.OnClosing(e);
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                RootBorder.Margin = new Thickness(7);
                RootBorder.BorderThickness = new Thickness(0);
            }
            else
            {
                RootBorder.Margin = new Thickness(0);
                RootBorder.BorderThickness = new Thickness(1);
            }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

        private void BtnExit_Click(object sender, RoutedEventArgs e) => ExitApplication();

        private void NavTab_Checked(object sender, RoutedEventArgs e)
        {
            if (PanelHome == null || PanelConfig == null || PanelTools == null ||
                NavHome == null || NavConfig == null || NavTools == null) return;

            PanelHome.Visibility = NavHome.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelConfig.Visibility = NavConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelTools.Visibility = NavTools.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            if (NavConfig.IsChecked == true && DataContext is MainViewModel vm)
            {
                vm.RefreshOutboundsJsonText();
                vm.RefreshCoreConfigJsonText();
            }
        }

        private void ConfigSubTab_Checked(object sender, RoutedEventArgs e)
        {
            if (SubPanelAdvanced == null || SubPanelSubscription == null || SubPanelOutbounds == null || SubPanelCoreConfig == null ||
                SubTabAdvanced == null || SubTabSubscription == null || SubTabOutbounds == null || SubTabCoreConfig == null ||
                BtnConfigApply == null) return;

            SubPanelAdvanced.Visibility = SubTabAdvanced.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            SubPanelSubscription.Visibility = SubTabSubscription.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            SubPanelOutbounds.Visibility = SubTabOutbounds.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            SubPanelCoreConfig.Visibility = SubTabCoreConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            if (SubTabOutbounds.IsChecked == true)
            {
                if (DataContext is MainViewModel vm) vm.RefreshOutboundsJsonText();
                BtnConfigApply.Content = "更新服务器配置";
                BtnConfigApply.Visibility = Visibility.Visible;
            }
            else if (SubTabCoreConfig.IsChecked == true)
            {
                if (DataContext is MainViewModel vm) vm.RefreshCoreConfigJsonText();
                BtnConfigApply.Content = "更新内核配置";
                BtnConfigApply.Visibility = Visibility.Visible;
            }
            else
            {
                BtnConfigApply.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnConfigApply_Click(object sender, RoutedEventArgs e)
        {
            if (SubTabOutbounds.IsChecked == true)
            {
                var res = Vm.ApplyOutboundsJsonText();
                MessageBox.Show(res.message, res.ok ? "成功" : "错误", MessageBoxButton.OK, res.ok ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
            else if (SubTabCoreConfig.IsChecked == true)
            {
                var res = Vm.ApplyCoreConfigJson();
                MessageBox.Show(res.message, res.ok ? "成功" : "错误", MessageBoxButton.OK, res.ok ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
        }

        private void BtnSaveAdvanced_Click(object sender, RoutedEventArgs e)
        {
            var res = Vm.SaveAdvancedSettings();
            MessageBox.Show(res.message, res.ok ? "保存成功" : "参数错误", MessageBoxButton.OK, res.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnCopyLocalPac_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(Vm.LocalPacUrl);
            MessageBox.Show($"已复制本机 PAC 地址:\n{Vm.LocalPacUrl}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnCopyLanPac_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(Vm.LanPacUrl);
            MessageBox.Show($"已复制局域网 PAC 地址:\n{Vm.LanPacUrl}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnAddSub_Click(object sender, RoutedEventArgs e)
        {
            string url = TxtSubUrl.Text.Trim();
            if (string.IsNullOrEmpty(url) || (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("请输入以 http:// 或 https:// 开头的有效订阅地址！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Vm.AddSubscription(TxtSubPs.Text, url);
            TxtSubPs.Text = "";
            TxtSubUrl.Text = "";
        }

        private void BtnRemoveSub_Click(object sender, RoutedEventArgs e) => Vm.RemoveSelectedSubscription();

        private void ChkAllSubs_Click(object sender, RoutedEventArgs e) => Vm.SetAllSubscriptionsEnabled(ChkAllSubs.IsChecked == true);

        private async void BtnUpdateSubs_Click(object sender, RoutedEventArgs e) => await Vm.UpdateAllSubscriptionsAsync();

        private void BtnRefreshOutboundsJson_Click(object sender, RoutedEventArgs e) => Vm.RefreshOutboundsJsonText();

        private void BtnResetCoreConfig_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("确定要重置为默认防泄漏 Core 内核配置吗？", "确认重置", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Vm.ResetCoreConfigToDefault();
            }
        }

        private void BtnTestCoreConfig_Click(object sender, RoutedEventArgs e)
        {
            var res = Vm.TestCoreConfigJson();
            MessageBox.Show(res.message, res.ok ? "配置检验通过" : "配置检验失败", MessageBoxButton.OK, res.ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        }

        private void DataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.SetAsActive(node);
        }

        private void BtnToggleService_Click(object sender, RoutedEventArgs e) => Vm.ToggleService();

        private void BtnEditPac_Click(object sender, RoutedEventArgs e) => Vm.OpenPacFile();

        private async void BtnFastest_Click(object sender, RoutedEventArgs e) => await Vm.TestAndConnectFastestAsync();

        private async void BtnTestAll_Click(object sender, RoutedEventArgs e)
        {
            NavHome.IsChecked = true;
            await Vm.TestAllSpeedsAsync();
        }

        private async void BtnTestCurrentProxy_Click(object sender, RoutedEventArgs e) => await Vm.TestCurrentProxyAsync();

        private void BtnFlushDns_Click(object sender, RoutedEventArgs e)
        {
            bool ok = SystemToolsService.FlushDnsCache();
            Vm.AppendLog(ok ? "[工具] 已成功清空系统 DNS 缓存。" : "[工具] 清空系统 DNS 缓存失败。");
            MessageBox.Show(ok ? "已成功清空 Windows 系统 DNS 缓存！" : "清空 DNS 缓存失败。", "DNS 缓存", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnDnsLeakTest_Click(object sender, RoutedEventArgs e) => Vm.OpenUrl("https://who.1ms.dog/zh-cn/");

        private void BtnGenUuidTool_Click(object sender, RoutedEventArgs e)
        {
            string uuid = Guid.NewGuid().ToString("D");
            TxtGeneratedUuid.Text = uuid;
            Clipboard.SetText(uuid);
            Vm.AppendLog($"[工具] 已生成并复制 UUID: {uuid}");
        }

        private void BtnCreateShortcut_Click(object sender, RoutedEventArgs e)
        {
            var res = SystemToolsService.CreateDesktopShortcut();
            MessageBox.Show(res.message, res.ok ? "成功" : "失败", MessageBoxButton.OK, res.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnOpenConfigDir_Click(object sender, RoutedEventArgs e) => Vm.OpenConfigFolder();

        private void BtnOpenCoreDir_Click(object sender, RoutedEventArgs e) => Vm.OpenCoreFolder();

        private void BtnImport_Click(object sender, RoutedEventArgs e) => Vm.ImportFromClipboard();

        private void BtnAddNode_Click(object sender, RoutedEventArgs e) => ShowNodeEdit(null);

        private void MenuSetActive_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.SetAsActive(node);
        }

        private void MenuEditNode_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) ShowNodeEdit(node);
            else MessageBox.Show("请先选择一个要修改的服务器节点！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void MenuAddNode_Click(object sender, RoutedEventArgs e) => ShowNodeEdit(null);

        private void ShowNodeEdit(NodeConfig? node)
        {
            var win = new NodeEditWindow(node) { Owner = this };
            if (win.ShowDialog() == true)
            {
                if (node == null)
                {
                    Vm.Nodes.Add(win.Node);
                    Vm.AppendLog($"[添加] 成功添加服务器节点: {win.Node.Ps} ({win.Node.Address}:{win.Node.Port})");
                }
                else
                {
                    int idx = Vm.Nodes.IndexOf(node);
                    if (idx >= 0)
                    {
                        Vm.Nodes[idx] = win.Node;
                        Vm.SelectedNode = win.Node;
                        if (Vm.ActiveNode?.Id == win.Node.Id)
                        {
                            Vm.ActiveNode = win.Node;
                            if (Vm.IsRunning) Vm.StartService(win.Node);
                        }
                    }
                    Vm.AppendLog($"[修改] 成功更新服务器节点: {win.Node.Ps}");
                }
                Vm.SaveData();
                Vm.RefreshOutboundsJsonText();
            }
        }

        private void MenuCopyLink_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.CopyShareLink(node);
        }

        private async void MenuPing_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node)
            {
                Vm.AppendLog($"[测速] 正在检测节点: {node.Ps} ({node.Address}:{node.Port})...");
                var ping = new PingService();
                int ms = await ping.TestNodeLatencyAsync(node);
                Vm.AppendLog(ms > 0 ? $"[测速] 节点: {node.Ps} 响应速度: {ms / 1000.0:0.00}秒" : $"[测速] 节点: {node.Ps} 不可用！");
            }
        }

        private void MenuMoveUp_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.MoveUp(node);
        }

        private void MenuMoveDown_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.MoveDown(node);
        }

        private void MenuMoveTop_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.MoveToTop(node);
        }

        private void MenuMoveBottom_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node) Vm.MoveToBottom(node);
        }

        private void MenuSortBySpeed_Click(object sender, RoutedEventArgs e) => Vm.SortBySpeed();

        private void MenuImport_Click(object sender, RoutedEventArgs e) => Vm.ImportFromClipboard();

        private void MenuDeleteNode_Click(object sender, RoutedEventArgs e)
        {
            if (ServerDataGrid.SelectedItem is NodeConfig node)
            {
                if (MessageBox.Show($"确定要删除节点 [{node.Ps}] 吗？", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    Vm.DeleteNode(node);
                }
            }
        }

        private void MenuClearNodes_Click(object sender, RoutedEventArgs e) => Vm.ClearNodes();

        private void MenuCopyLog_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(Vm.LogText)) Clipboard.SetText(Vm.LogText);
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e) => Vm.ClearLog();

        private void TxtLog_TextChanged(object sender, TextChangedEventArgs e) => TxtLog.ScrollToEnd();
    }
}
