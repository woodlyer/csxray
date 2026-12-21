using System;
using System.Collections.Generic;
using CsXray.Models;

namespace CsXray.Services
{
    public static class ConfigGenerator
    {
        public static Dictionary<string, object> BuildDefaultCoreTemplate(AppSettings settings)
        {
            string listenAddr = settings.AllowLan ? "0.0.0.0" : "127.0.0.1";
            var config = new Dictionary<string, object>();

            // 1. Inbounds
            config["inbounds"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["tag"] = "socks",
                    ["port"] = settings.SocksPort,
                    ["listen"] = listenAddr,
                    ["protocol"] = "socks",
                    ["sniffing"] = new Dictionary<string, object>
                    {
                        ["enabled"] = true,
                        ["destOverride"] = new[] { "http", "tls" },
                        ["routeOnly"] = true
                    },
                    ["settings"] = new Dictionary<string, object>
                    {
                        ["auth"] = "noauth",
                        ["udp"] = true
                    }
                },
                new Dictionary<string, object>
                {
                    ["tag"] = "http",
                    ["port"] = settings.HttpPort,
                    ["listen"] = listenAddr,
                    ["protocol"] = "http",
                    ["sniffing"] = new Dictionary<string, object>
                    {
                        ["enabled"] = true,
                        ["destOverride"] = new[] { "http", "tls" },
                        ["routeOnly"] = true
                    },
                    ["settings"] = new Dictionary<string, object>()
                }
            };

            // 2. Outbounds placeholder
            config["outbounds"] = new List<object>
            {
                new Dictionary<string, object> { ["tag"] = "proxy" },
                new Dictionary<string, object>
                {
                    ["tag"] = "direct",
                    ["protocol"] = "freedom",
                    ["settings"] = new Dictionary<string, object>()
                },
                new Dictionary<string, object>
                {
                    ["tag"] = "block",
                    ["protocol"] = "blackhole",
                    ["settings"] = new Dictionary<string, object>
                    {
                        ["response"] = new Dictionary<string, string> { ["type"] = "http" }
                    }
                }
            };

            // 3. DNS (防泄漏 + 国内外智能分流)
            config["dns"] = new Dictionary<string, object>
            {
                ["queryStrategy"] = "UseIPv4",
                ["servers"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["address"] = "https+local://223.5.5.5/dns-query",
                        ["domains"] = new[] { "geosite:cn" },
                        ["expectIPs"] = new[] { "geoip:cn" }
                    },
                    new Dictionary<string, object>
                    {
                        ["address"] = "223.5.5.5",
                        ["port"] = 53,
                        ["domains"] = new[] { "geosite:cn" },
                        ["expectIPs"] = new[] { "geoip:cn" }
                    },
                    new Dictionary<string, object>
                    {
                        ["address"] = "https://1.1.1.1/dns-query",
                        ["domains"] = new[] { "geosite:geolocation-!cn" }
                    },
                    "https://1.1.1.1/dns-query",
                    "tcp://8.8.8.8:53",
                    "223.5.5.5"
                }
            };

            // 4. Routing
            config["routing"] = new Dictionary<string, object>
            {
                ["domainStrategy"] = "AsIs",
                ["rules"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "field",
                        ["outboundTag"] = "direct",
                        ["domain"] = new[] { "geosite:cn" }
                    },
                    new Dictionary<string, object>
                    {
                        ["type"] = "field",
                        ["outboundTag"] = "direct",
                        ["ip"] = new[] { "geoip:cn", "geoip:private" }
                    }
                }
            };

            // 5. Log
            config["log"] = new Dictionary<string, string>
            {
                ["loglevel"] = "warning"
            };

            return config;
        }

        public static string GetDefaultCoreTemplateJson(AppSettings settings)
        {
            return JsonHelper.SerializeIndented(BuildDefaultCoreTemplate(settings));
        }

        public static string Generate(NodeConfig node, AppSettings settings)
        {
            string listenAddr = settings.AllowLan ? "0.0.0.0" : "127.0.0.1";
            Dictionary<string, object>? config = null;

            if (!string.IsNullOrWhiteSpace(settings.CustomCoreTemplateJson))
            {
                try
                {
                    config = JsonHelper.DeserializeObject(settings.CustomCoreTemplateJson!) as Dictionary<string, object>;
                }
                catch
                {
                    config = null;
                }
            }

            if (config == null)
            {
                config = BuildDefaultCoreTemplate(settings);
            }

            // Update inbound ports & listen address
            if (config.TryGetValue("inbounds", out var inbObj) && inbObj is System.Collections.IEnumerable inbEnum)
            {
                foreach (var item in inbEnum)
                {
                    if (item is Dictionary<string, object> ib)
                    {
                        string tag = ib.TryGetValue("tag", out var t) ? t?.ToString() ?? "" : "";
                        string protoIn = ib.TryGetValue("protocol", out var p) ? p?.ToString() ?? "" : "";
                        if (tag == "socks" || tag == "proxy" || protoIn == "socks")
                        {
                            ib["port"] = settings.SocksPort;
                            ib["listen"] = listenAddr;
                        }
                        else if (tag == "http" || tag == "http_proxy" || protoIn == "http")
                        {
                            ib["port"] = settings.HttpPort;
                            ib["listen"] = listenAddr;
                        }
                    }
                }
            }

            var proxyOutbound = BuildProxyOutbound(node);

            if (config.TryGetValue("outbounds", out var outObj) && outObj is System.Collections.IEnumerable outEnum)
            {
                var updatedOutbounds = new List<object>();
                bool replaced = false;
                foreach (var item in outEnum)
                {
                    if (item is Dictionary<string, object> ob &&
                        ob.TryGetValue("tag", out var tagVal) &&
                        string.Equals(tagVal?.ToString(), "proxy", StringComparison.OrdinalIgnoreCase))
                    {
                        updatedOutbounds.Add(proxyOutbound);
                        replaced = true;
                    }
                    else
                    {
                        updatedOutbounds.Add(item);
                    }
                }
                if (!replaced)
                {
                    updatedOutbounds.Insert(0, proxyOutbound);
                }
                config["outbounds"] = updatedOutbounds;
            }
            else
            {
                config["outbounds"] = new List<object> { proxyOutbound };
            }

            return JsonHelper.SerializeIndented(config);
        }

        private static Dictionary<string, object> BuildProxyOutbound(NodeConfig node)
        {
            var proxyOutbound = new Dictionary<string, object>
            {
                ["tag"] = "proxy"
            };

            string proto = node.Protocol.ToLowerInvariant();
            switch (proto)
            {
                case "vmess":
                    proxyOutbound["protocol"] = "vmess";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["vnext"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port,
                                ["users"] = new[]
                                {
                                    new Dictionary<string, object>
                                    {
                                        ["id"] = node.UserId,
                                        ["alterId"] = 0,
                                        ["security"] = string.IsNullOrEmpty(node.Security) ? "auto" : node.Security,
                                        ["level"] = 8
                                    }
                                }
                            }
                        }
                    };
                    break;

                case "vless":
                    proxyOutbound["protocol"] = "vless";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["vnext"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port,
                                ["users"] = new[]
                                {
                                    new Dictionary<string, object>
                                    {
                                        ["id"] = node.UserId,
                                        ["encryption"] = "none",
                                        ["level"] = 8
                                    }
                                }
                            }
                        }
                    };
                    break;

                case "trojan":
                    proxyOutbound["protocol"] = "trojan";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["servers"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port,
                                ["password"] = node.UserId,
                                ["level"] = 8
                            }
                        }
                    };
                    break;

                case "shadowsocks":
                    proxyOutbound["protocol"] = "shadowsocks";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["servers"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port,
                                ["method"] = string.IsNullOrEmpty(node.Security) ? "aes-128-gcm" : node.Security,
                                ["password"] = node.UserId,
                                ["level"] = 8
                            }
                        }
                    };
                    break;

                case "socks":
                    proxyOutbound["protocol"] = "socks";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["servers"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port
                            }
                        }
                    };
                    break;

                case "http":
                    proxyOutbound["protocol"] = "http";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["servers"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port
                            }
                        }
                    };
                    break;

                default:
                    proxyOutbound["protocol"] = "socks";
                    proxyOutbound["settings"] = new Dictionary<string, object>
                    {
                        ["servers"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["address"] = node.Address,
                                ["port"] = node.Port
                            }
                        }
                    };
                    break;
            }

            // StreamSettings
            var stream = new Dictionary<string, object>
            {
                ["network"] = string.IsNullOrEmpty(node.Network) ? "tcp" : node.Network.ToLowerInvariant()
            };

            string tlsMode = string.IsNullOrEmpty(node.Tls) ? "none" : node.Tls.ToLowerInvariant();
            if (tlsMode == "tls")
            {
                stream["security"] = "tls";
                var tlsSettings = new Dictionary<string, object>
                {
                    ["allowInsecure"] = true
                };
                if (!string.IsNullOrEmpty(node.Host))
                {
                    tlsSettings["serverName"] = node.Host;
                }
                stream["tlsSettings"] = tlsSettings;
            }
            else if (tlsMode == "reality")
            {
                stream["security"] = "reality";
                var realitySettings = new Dictionary<string, object>
                {
                    ["show"] = false,
                    ["fingerprint"] = string.IsNullOrEmpty(node.Fingerprint) ? "chrome" : node.Fingerprint,
                    ["serverName"] = string.IsNullOrEmpty(node.Host) ? node.Address : node.Host,
                    ["publicKey"] = node.PublicKey,
                    ["shortId"] = node.ShortId,
                    ["spiderX"] = ""
                };
                stream["realitySettings"] = realitySettings;
            }
            else
            {
                stream["security"] = "none";
            }

            // Transport details
            if (node.Network.Equals("ws", StringComparison.OrdinalIgnoreCase))
            {
                var ws = new Dictionary<string, object>
                {
                    ["path"] = string.IsNullOrEmpty(node.Path) ? "/" : node.Path
                };
                if (!string.IsNullOrEmpty(node.Host))
                {
                    ws["headers"] = new Dictionary<string, string> { ["Host"] = node.Host };
                }
                stream["wsSettings"] = ws;
            }
            else if (node.Network.Equals("grpc", StringComparison.OrdinalIgnoreCase))
            {
                stream["grpcSettings"] = new Dictionary<string, object>
                {
                    ["serviceName"] = node.Path ?? "",
                    ["multiMode"] = true
                };
            }
            else if (node.Network.Equals("httpupgrade", StringComparison.OrdinalIgnoreCase))
            {
                var hu = new Dictionary<string, object>
                {
                    ["path"] = string.IsNullOrEmpty(node.Path) ? "/" : node.Path
                };
                if (!string.IsNullOrEmpty(node.Host))
                {
                    hu["host"] = node.Host;
                }
                stream["httpupgradeSettings"] = hu;
            }

            proxyOutbound["streamSettings"] = stream;
            return proxyOutbound;
        }
    }
}
