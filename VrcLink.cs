using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using VRC.OSCQuery;

namespace PoiLiveText
{
    public sealed class VrcLink : IDisposable
    {
        public event Action<string> Chatbox;
        public event Action<int> HeartRate;
        public event Action Changed;

        public volatile bool Connected;
        public volatile bool RelayToChatbox = true;
        public volatile string HeartParameter = "HR";
        public volatile string Preferred = "PoiText";
        public volatile string RelayProblem;
        public volatile Layout Found;
        public IPEndPoint Target = new IPEndPoint(IPAddress.Loopback, 9000);

        public readonly ConcurrentDictionary<string, object> Values = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);

        readonly UdpClient sender = new UdpClient(AddressFamily.InterNetwork);
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        readonly object gate = new object();
        UdpClient relay, listener;
        OSCQueryService service;
        OSCQueryServiceProfile vrchat;
        string sentTo, shownSent, usedSent;
        int[] sent;

        public void SetTarget(string address, int port)
        {
            if (!IPAddress.TryParse(address, out var ip)) ip = IPAddress.Loopback;
            Target = new IPEndPoint(ip, Math.Clamp(port, 1, 65535));
        }

        void Send(OscMessage message)
        {
            var data = Osc.Write(message);
            try { sender.Send(data, data.Length, Target); }
            catch { }
        }

        // Only changed letters are sent, plus a full resend now and then in case the avatar reloaded.
        public void SendFrame(Layout layout, int[] frame, bool all)
        {
            lock (gate)
            {
                if (sentTo != layout.Parameter || sent == null || sent.Length != frame.Length) { sent = null; sentTo = layout.Parameter; }
                for (int i = 0; i < frame.Length; i++)
                    if (all || sent == null || sent[i] != frame[i]) Send(new OscMessage("/avatar/parameters/" + layout.Parameter + i, frame[i]));
                sent = (int[])frame.Clone();
            }
        }

        public void SendShown(Layout layout, bool shown, bool all)
        {
            string state = layout.Parameter + (shown ? " 1" : " 0");
            lock (gate)
            {
                if (all || shownSent != state) Send(new OscMessage("/avatar/parameters/" + layout.Parameter + "Shown", shown));
                shownSent = state;
            }
        }

        public void SendUsed(Layout layout, int used, bool all)
        {
            string state = layout.Parameter + " " + used;
            lock (gate)
            {
                if (all || usedSent != state) Send(new OscMessage("/avatar/parameters/" + layout.Parameter + "Used", used));
                usedSent = state;
            }
        }

        public void SendChatbox(string text) => Send(new OscMessage("/chatbox/input", text, true, false));

        public void StartRelay(int port)
        {
            StopRelay();
            try
            {
                var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                relay = socket;
                RelayProblem = null;
                Task.Run(() => Receive(socket, true));
            }
            catch (SocketException) { RelayProblem = "Port " + port + " is already used by another app."; }
        }

        public void StopRelay()
        {
            relay?.Dispose();
            relay = null;
            RelayProblem = null;
        }

        async Task Receive(UdpClient socket, bool forward)
        {
            while (!closing.IsCancellationRequested)
            {
                UdpReceiveResult packet;
                try { packet = await socket.ReceiveAsync(closing.Token); }
                catch (SocketException) { continue; }
                catch { return; }
                var messages = Osc.Read(packet.Buffer, packet.Buffer.Length);
                bool onlyChat = messages.Count > 0;
                foreach (var message in messages)
                {
                    if (forward && message.Address == "/chatbox/input") Chatbox?.Invoke(message.Arguments.FirstOrDefault() as string ?? "");
                    else
                    {
                        onlyChat = false;
                        if (message.Address == "/avatar/change") _ = Task.Delay(1500).ContinueWith(_ => ReadAvatar());
                        else
                        {
                            Heart(message);
                            if (message.Arguments.Count > 0 && message.Address.StartsWith("/avatar/parameters/", StringComparison.Ordinal)) Values[message.Address.Substring(19)] = message.Arguments[0];
                        }
                    }
                }
                if (forward && (!onlyChat || RelayToChatbox))
                {
                    try { sender.Send(packet.Buffer, packet.Buffer.Length, Target); }
                    catch { }
                }
            }
        }

        void Heart(OscMessage message)
        {
            if (message.Arguments.Count == 0 || message.Address != "/avatar/parameters/" + HeartParameter) return;
            object value = message.Arguments[0];
            int beats = value is int whole ? whole : value is float real && real > 1 ? (int)Math.Round(real) : 0;
            if (beats > 0) HeartRate?.Invoke(beats);
        }

        public void StartFinding()
        {
            if (service != null) return;
            try
            {
                int tcp = Extensions.GetAvailableTcpPort(), udp = Extensions.GetAvailableUdpPort();
                listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, udp));
                var socket = listener;
                Task.Run(() => Receive(socket, false));
                service = new OSCQueryServiceBuilder().WithServiceName("Poi Live Text").WithTcpPort(tcp).WithUdpPort(udp).WithDefaults().Build();
                service.AddEndpoint<string>("/avatar/change", Attributes.AccessValues.WriteOnly);
                service.OnOscQueryServiceAdded += Seen;
                foreach (var known in service.GetOSCQueryServices()) Seen(known);
                Task.Run(Watch);
            }
            catch { service = null; }
        }

        void Seen(OSCQueryServiceProfile profile)
        {
            if (profile?.name == null || !profile.name.StartsWith("VRChat-Client", StringComparison.OrdinalIgnoreCase)) return;
            vrchat = profile;
            Task.Run(ReadAvatar);
        }

        async Task Watch()
        {
            while (!closing.IsCancellationRequested)
            {
                try { await Task.Delay(Connected ? 10000 : 3000, closing.Token); }
                catch { return; }
                if (vrchat == null) { try { service?.RefreshServices(); } catch { } }
                else await ReadAvatar();
            }
        }

        async Task ReadAvatar()
        {
            var profile = vrchat;
            if (profile == null) return;
            try
            {
                var host = await Extensions.GetHostInfo(profile.address, profile.port);
                if (host != null && host.oscPort > 0) SetTarget(string.IsNullOrEmpty(host.oscIP) ? profile.address.ToString() : host.oscIP, host.oscPort);
                var tree = await Extensions.GetOSCTree(profile.address, profile.port);
                var values = new Dictionary<string, object>();
                Collect(tree?.GetNodeWithPath("/avatar/parameters"), "", values);
                var layout = Detect(values, Preferred);
                bool changed = !Connected || (layout == null) != (Found == null) || layout != null && !layout.Same(Found);
                Connected = true;
                Found = layout;
                if (changed)
                {
                    lock (gate) sent = null;
                    Changed?.Invoke();
                }
            }
            catch
            {
                if (!Connected) return;
                Connected = false;
                Found = null;
                vrchat = null;
                Changed?.Invoke();
            }
        }

        static void Collect(OSCQueryNode node, string path, Dictionary<string, object> values)
        {
            if (node?.Contents == null) return;
            foreach (var child in node.Contents)
            {
                string name = path.Length > 0 ? path + "/" + child.Key : child.Key;
                if (child.Value.Contents != null && child.Value.Contents.Count > 0) Collect(child.Value, name, values);
                else values[name] = child.Value.Value != null && child.Value.Value.Length > 0 ? child.Value.Value[0] : null;
            }
        }

        public static Layout Detect(Dictionary<string, object> values, string preferred)
        {
            var names = values.Keys.Where(key => key.EndsWith("Line0", StringComparison.Ordinal) && key.Length > 5)
                .Select(key => key.Substring(0, key.Length - 5)).Where(name => values.ContainsKey(name + "0")).OrderBy(name => name, StringComparer.Ordinal).ToList();
            string parameter = names.Contains(preferred) ? preferred : names.FirstOrDefault();
            if (parameter != null)
            {
                var lines = new List<int>();
                for (int line = 0; line < 4 && values.TryGetValue(parameter + "Line" + line, out object letters); line++)
                {
                    int count = 0;
                    try { count = Convert.ToInt32(letters); } catch { }
                    if (count > 0) lines.Add(count);
                }
                if (lines.Count > 0) return new Layout { Parameter = parameter, Lines = lines.ToArray(), Slots = Numbered(values, parameter + "Sync"), Found = true };
            }
            // Older set-ups have no Line parameters, so their numbered letters are read as one line.
            foreach (string name in new[] { preferred, "PoiText" })
            {
                int count = string.IsNullOrEmpty(name) ? 0 : Numbered(values, name);
                if (count > 1) return new Layout { Parameter = name, Lines = new[] { Math.Min(count, 128) }, Slots = Numbered(values, name + "Sync"), Found = true };
            }
            return null;
        }

        static int Numbered(Dictionary<string, object> values, string prefix)
        {
            int count = 0;
            while (values.ContainsKey(prefix + count)) count++;
            return count;
        }

        public void StopFinding()
        {
            try { service?.Dispose(); } catch { }
            service = null;
            listener?.Dispose();
            listener = null;
            vrchat = null;
            Connected = false;
            Found = null;
        }

        public void Dispose()
        {
            closing.Cancel();
            StopRelay();
            StopFinding();
            sender.Dispose();
        }
    }
}
