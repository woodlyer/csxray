using System;
using System.IO;
using CsXray.Models;

namespace CsXray.Services
{
    public class StorageService
    {
        private readonly string _configDir;
        private readonly string _settingsFile;

        public StorageService()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configDir = Path.Combine(baseDir, "config");
            _settingsFile = Path.Combine(_configDir, "settings.json");

            if (!Directory.Exists(_configDir))
            {
                Directory.CreateDirectory(_configDir);
            }
        }

        public AppSettings Load()
        {
            try
            {
                if (File.Exists(_settingsFile))
                {
                    string json = File.ReadAllText(_settingsFile);
                    var settings = JsonHelper.Deserialize<AppSettings>(json);
                    if (settings != null)
                    {
                        bool migrated = false;
                        if (settings.SocksPort == 10808 || settings.SocksPort <= 0) { settings.SocksPort = 1080; migrated = true; }
                        if (settings.HttpPort == 10809 || settings.HttpPort <= 0) { settings.HttpPort = 1082; migrated = true; }
                        if (settings.PacPort == 10807 || settings.PacPort <= 0) { settings.PacPort = 1083; migrated = true; }
                        if (settings.TestIntervalSeconds < 5) { settings.TestIntervalSeconds = 15; migrated = true; }
                        if (settings.MaxTestConcurrency < 1) { settings.MaxTestConcurrency = 20; migrated = true; }
                        if (settings.Subscriptions.Count == 0 && settings.SubscribeUrls.Count > 0)
                        {
                            foreach (var u in settings.SubscribeUrls)
                            {
                                settings.Subscriptions.Add(new SubscriptionItem { Enabled = true, Ps = "已迁移订阅", Url = u, Status = "已加载" });
                            }
                            migrated = true;
                        }
                        if (migrated) Save(settings);
                        return settings;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Load settings failed: {ex.Message}");
            }

            var defaultSettings = new AppSettings();

            // Try load default servers from default-servers.json if first run
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string defFile = Path.Combine(baseDir, "default-servers.json");
                if (File.Exists(defFile))
                {
                    string content = File.ReadAllText(defFile);
                    var imported = LinkParser.ImportFromText(content);
                    if (imported.Count > 0)
                    {
                        defaultSettings.Nodes.AddRange(imported);
                        defaultSettings.ActiveNodeId = imported[0].Id;
                    }
                }
            }
            catch { }

            return defaultSettings;
        }

        public void Save(AppSettings settings)
        {
            try
            {
                string json = JsonHelper.SerializeIndented(settings);
                File.WriteAllText(_settingsFile, json, new System.Text.UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Save settings failed: {ex.Message}");
            }
        }
    }
}
