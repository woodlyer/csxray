using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using CsXray.Models;

namespace CsXray.Services
{
    public class PingService
    {
        public async Task<int> TestNodeLatencyAsync(NodeConfig node, int timeoutMs = 2500)
        {
            if (string.IsNullOrWhiteSpace(node.Address) || node.Port <= 0)
            {
                node.Delay = -1;
                return -1;
            }

            var sw = Stopwatch.StartNew();

            try
            {
                using var client = new TcpClient();
                var connectTask = client.ConnectAsync(node.Address, node.Port);
                var completed = await Task.WhenAny(connectTask, Task.Delay(timeoutMs));
                if (completed != connectTask)
                {
                    throw new TimeoutException();
                }
                await connectTask;
                sw.Stop();
                int ms = (int)sw.ElapsedMilliseconds;
                node.Delay = ms;
                return ms;
            }
            catch
            {
                sw.Stop();
                node.Delay = -1;
                return -1;
            }
        }

        public async Task TestAllNodesAsync(IEnumerable<NodeConfig> nodes, int maxConcurrency = 20, Action<NodeConfig>? onNodeTested = null)
        {
            if (maxConcurrency < 1) maxConcurrency = 1;
            if (maxConcurrency > 100) maxConcurrency = 100;
            using var semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
            var tasks = new List<Task>();

            foreach (var node in nodes)
            {
                tasks.Add(Task.Run(async () =>
                {
                    await semaphore.WaitAsync();
                    try
                    {
                        await TestNodeLatencyAsync(node);
                        onNodeTested?.Invoke(node);
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }));
            }

            await Task.WhenAll(tasks);
        }
    }
}
