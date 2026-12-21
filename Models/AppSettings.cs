using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CsXray.Models
{
    public class SubscriptionItem : INotifyPropertyChanged
    {
        private bool _enabled = true;
        private string _ps = "新订阅";
        private string _url = "";
        private string _status = "未更新";

        public bool Enabled
        {
            get => _enabled;
            set => SetField(ref _enabled, value);
        }

        public string Ps
        {
            get => _ps;
            set => SetField(ref _ps, value);
        }

        public string Url
        {
            get => _url;
            set => SetField(ref _url, value);
        }

        public string Status
        {
            get => _status;
            set => SetField(ref _status, value);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return true;
        }
    }

    public class AppSettings
    {
        public string ProxyMode { get; set; } = "pac"; // direct, proxy, pac
        public int SocksPort { get; set; } = 1080;
        public int HttpPort { get; set; } = 1082;
        public int PacPort { get; set; } = 1083;
        public bool AllowLan { get; set; } = false;
        public bool AutoStart { get; set; } = false;
        public bool EnableGitGithubProxy { get; set; } = false;
        public int TestIntervalSeconds { get; set; } = 15;
        public int MaxTestConcurrency { get; set; } = 20;
        public bool AutoRefreshSubscription { get; set; } = false;
        public string? ActiveNodeId { get; set; }
        public bool AutoTestOnStart { get; set; } = true;
        public bool AutoReconnect { get; set; } = true;
        public string? CustomCoreTemplateJson { get; set; }
        public List<NodeConfig> Nodes { get; set; } = new();
        public List<string> SubscribeUrls { get; set; } = new();
        public List<SubscriptionItem> Subscriptions { get; set; } = new();
    }
}
